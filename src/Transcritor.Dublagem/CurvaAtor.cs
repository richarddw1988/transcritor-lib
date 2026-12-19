using System.Text.RegularExpressions;
using Transcritor.Core.Atuacao;
using Transcritor.Core.Contratos;

namespace Transcritor.Dublagem;

/// <summary>
/// Curva do ator original para o adaptador de voz treinado com ela (v17, <see cref="OpcoesDublagem.CurvaAtor"/>): tom
/// acima do normal do personagem e volume relativo à média da fala, por quadro de 40 ms, e as pausas do ator levadas
/// para o texto traduzido. É o que os testes do v17 mandavam (skill transferir-prosodia, gerar_com_juiz.py com
/// "curva" e "pausa"): sem o progresso quadro a quadro, que picotou o v13.
/// </summary>
internal static partial class CurvaAtor
{
    /// <summary>
    /// Mede a curva da fala original (<paramref name="amostras"/>, só a fala) com as palavras dela (tempos relativos ao
    /// começo). Nula com menos de 3 quadros ou menos de 5 com tom.
    /// </summary>
    internal static CurvaAtuacao? Medir(ReadOnlySpan<short> amostras, int taxa, IReadOnlyList<PalavraTempo> palavras, double tomNormal)
    {
        var quadros = Entonacao.Quadros(amostras, taxa, ateGrito: true);
        if (quadros.TomSemitons.Count < 3 || quadros.TomSemitons.Count(t => t is not null) < 5)
        {
            return null;
        }

        return MapaDeAtuacao.Construir(quadros, palavras, new NormalPersonagem(tomNormal, 0)).Instrucoes.Curva;
    }

    /// <summary>
    /// Nível do ator na escala da dublagem: no treino do v22 o nível das falas em português varia 2,87 dB (desvio) e o do
    /// ator em inglês, 4,17 dB.
    /// </summary>
    internal const double EscalaNivel = 0.69;

    /// <summary>Limite do nível da fala (dB), já na escala da dublagem; o treino quase não tem fala além disso.</summary>
    internal const double NivelMaximo = 9;

    /// <summary>Falas medidas do mesmo personagem, fora a própria, para ele ter um volume normal.</summary>
    internal const int MinimoFalasNivel = 3;

    /// <summary>
    /// Volume médio da fala (dBFS): quadros de 40 ms sem o silêncio das pontas, só os que ficam a até 35 dB do mais forte.
    /// Nulo com menos de 0,4 s ou sem voz. Mesma conta da medida do v22 (docs/treino.md).
    /// </summary>
    internal static double? VolumeMedio(ReadOnlySpan<short> amostras, int taxa)
    {
        var q = taxa / 25;
        var n = amostras.Length / q;
        if (n < 10)
        {
            return null;
        }

        var db = new double[n];
        for (var k = 0; k < n; k++)
        {
            var soma = 0.0;
            foreach (var a in amostras.Slice(k * q, q))
            {
                var x = a / 32768.0;
                soma += x * x;
            }

            db[k] = 20 * Math.Log10(Math.Sqrt(soma / q) + 1e-9);
        }

        var teto = db.Max();
        var ordem = db.Order().ToArray();
        var mediana = n % 2 == 1 ? ordem[n / 2] : (ordem[(n / 2) - 1] + ordem[n / 2]) / 2;
        bool ComVoz(double d) => d > teto - 35 && d > mediana - 18;
        if (teto < -60 || db.Count(ComVoz) < 5)
        {
            return null;
        }

        var de = Array.FindIndex(db, ComVoz);
        var ate = Array.FindLastIndex(db, ComVoz);
        return db[de..(ate + 1)].Where(d => d > teto - 35).Average();
    }

    /// <summary>
    /// Nível de cada fala para o dublador: o volume dela menos a mediana das outras falas do mesmo personagem, vezes
    /// <see cref="EscalaNivel"/> e até ±<see cref="NivelMaximo"/> dB. Nulo com menos de <see cref="MinimoFalasNivel"/> outras.
    /// </summary>
    internal static double?[] Niveis(IReadOnlyList<double?> volumes, IReadOnlyList<int> personagens)
    {
        ArgumentNullException.ThrowIfNull(volumes);
        ArgumentNullException.ThrowIfNull(personagens);
        var niveis = new double?[volumes.Count];
        for (var i = 0; i < volumes.Count; i++)
        {
            var outras = Enumerable.Range(0, volumes.Count).Where(k => k != i && personagens[k] == personagens[i])
                .Select(k => volumes[k]).OfType<double>().Order().ToList();
            if (volumes[i] is not { } v || outras.Count < MinimoFalasNivel)
            {
                continue;
            }

            var m = outras.Count / 2;
            var normal = outras.Count % 2 == 1 ? outras[m] : (outras[m - 1] + outras[m]) / 2;
            niveis[i] = Math.Round(Math.Clamp((v - normal) * EscalaNivel, -NivelMaximo, NivelMaximo), 2);
        }

        return niveis;
    }

    /// <summary>
    /// A curva com a qualidade da voz da fala (<paramref name="qualidade"/>) relativa ao normal do personagem
    /// (<paramref name="normal"/>, medianas das falas dele), como o treino do v18 (qualidade_en.py e treinar.py
    /// --qualidade). Medida que falta no normal fica nula.
    /// </summary>
    internal static CurvaAtuacao ComQualidade(CurvaAtuacao curva, QualidadeVoz qualidade, (double? Incl, double? Hnr, double? Trem) normal)
    {
        ArgumentNullException.ThrowIfNull(curva);
        ArgumentNullException.ThrowIfNull(qualidade);
        static IReadOnlyList<double?> Relativa(double?[] v, double? med) =>
            [.. v.Select(x => x is { } y && med is { } m ? Math.Round(y - m, 2) : (double?)null)];
        return curva with
        {
            Esforco = Relativa(qualidade.Incl, normal.Incl),
            Hnr = Relativa(qualidade.Hnr, normal.Hnr),
            Tremor = Relativa(qualidade.Trem, normal.Trem),
        };
    }

    /// <summary>
    /// A curva do ator pronta para a fala traduzida <paramref name="texto"/>: sem o progresso e com cada pausa do ator
    /// no limite de palavra do texto cuja fração de letras já faladas fica mais perto da do ator naquele ponto
    /// (pontuação no fim da palavra conta 0,05 a favor); a fala é tomada como letras por igual nos quadros sem pausa.
    /// Mesma conta de <c>pausas_no_pt</c> (gerar_com_juiz.py).
    /// </summary>
    internal static CurvaAtuacao ParaTexto(CurvaAtuacao ator, string texto, string? original = null)
    {
        ArgumentNullException.ThrowIfNull(ator);
        ArgumentNullException.ThrowIfNull(texto);
        return ator with { Progresso = [], Pausa = PausasNoTexto(ator.Progresso, ator.Pausa, texto, original) };
    }

    /// <summary>Distância (fração das letras) até a pontuação do original para a pausa do ator contar como dela.</summary>
    internal const double PausaNaPontuacao = 0.05;

    /// <summary>Até onde (fração das letras) a pausa feita na pontuação do original procura uma pontuação no texto traduzido.</summary>
    internal const double BuscaPontuacao = 0.2;

    /// <summary>
    /// As pausas do ator (linha do tempo dele) nos limites de palavra do texto traduzido. Com o <paramref name="original"/>,
    /// a pausa que o ator fez numa pontuação ("…all of my history, | my parents.") só vai para uma pontuação do texto
    /// traduzido perto dela (<see cref="BuscaPontuacao"/>); sem nenhuma, sai: "Destruído. Junto com toda minha história." ficava
    /// com a pausa antes de "história", e a voz, que põe a pausa um pouco depois do pedido, partia a palavra ("his... tória",
    /// Superman, 4:44). A hesitação fora da pontuação vai para o limite de palavra mais perto que não fica logo depois de
    /// artigo, preposição, possessivo, demonstrativo, "outro", "todo" ou "e"/"ou" (<see cref="PedeASeguinte"/>): o ator
    /// hesita antes de "stuff" e a voz dizia "umas outras... coisas" (Superman, 1:12).
    /// </summary>
    internal static IReadOnlyList<bool> PausasNoTexto(IReadOnlyList<double> progresso, IReadOnlyList<bool> pausa, string texto, string? original = null)
    {
        var n = pausa.Count;
        if (progresso.Count != n || !pausa.Any(p => p))
        {
            return pausa;
        }

        var corridas = new List<(double Fracao, int Quadros)>();
        for (var k = 0; k < n;)
        {
            if (!pausa[k])
            {
                k++;
                continue;
            }

            var j = k;
            while (j < n && pausa[j])
            {
                j++;
            }

            corridas.Add((k > 0 ? progresso[k - 1] : 0, j - k));
            k = j;
        }

        var limites = Limites(texto);
        var pontuadas = original is null ? [] : Limites(original).Where(l => l.Pontuacao).ToList();
        var fala = n - corridas.Sum(c => c.Quadros);
        var novas = new List<(double Fracao, int Quadros)>();
        foreach (var (f, d) in corridas)
        {
            if (limites.Count == 0 || f <= 0.03 || f >= 0.97)
            {
                continue;
            }

            if (pontuadas.Any(l => Math.Abs(l.Fracao - f) <= PausaNaPontuacao))
            {
                var perto = limites.Where(l => l.Pontuacao && Math.Abs(l.Fracao - f) <= BuscaPontuacao).ToList();
                if (perto.Count > 0)
                {
                    novas.Add((perto.MinBy(l => Math.Abs(l.Fracao - f)).Fracao, d));
                }

                continue;
            }

            var soltas = limites.Where(l => !l.Ligada).ToList();
            if (soltas.Count > 0)
            {
                novas.Add((soltas.MinBy(l => Math.Abs(l.Fracao - f) - (l.Pontuacao ? 0.05 : 0)).Fracao, d));
            }
        }

        var saida = new List<bool>(n);
        var feito = 0;
        foreach (var (fb, d) in novas.Order())
        {
            var alvo = (int)Math.Round(fb * fala);
            saida.AddRange(Enumerable.Repeat(false, Math.Max(0, alvo - feito)));
            saida.AddRange(Enumerable.Repeat(true, d));
            feito = Math.Max(feito, alvo);
        }

        saida.AddRange(Enumerable.Repeat(false, Math.Max(0, n - saida.Count)));
        return saida.Take(n).ToList();
    }

    /// <summary>
    /// Palavras que pedem a seguinte (artigo, preposição e contração, possessivo, demonstrativo, "outro", "todo", "e", "ou"):
    /// sem pontuação, a pausa logo depois delas parte o grupo ("umas outras... coisas").
    /// </summary>
    internal static readonly HashSet<string> PedeASeguinte = new(StringComparer.OrdinalIgnoreCase)
    {
        "o", "a", "os", "as", "um", "uma", "uns", "umas", "de", "do", "da", "dos", "das", "em", "no", "na", "nos", "nas",
        "num", "numa", "nuns", "numas", "dum", "duma", "pra", "pro", "pras", "pros", "para", "por", "pelo", "pela", "pelos",
        "pelas", "com", "sem", "ao", "aos", "à", "às", "meu", "minha", "meus", "minhas", "teu", "tua", "teus", "tuas", "seu",
        "sua", "seus", "suas", "nosso", "nossa", "nossos", "nossas", "esse", "essa", "esses", "essas", "este", "esta",
        "estes", "estas", "aquele", "aquela", "aqueles", "aquelas", "outro", "outra", "outros", "outras", "todo", "toda",
        "todos", "todas", "e", "ou",
    };

    /// <summary>
    /// Limites entre as palavras do texto: fração das letras já ditas, se a palavra antes termina em pontuação e se ela
    /// pede a seguinte (<see cref="PedeASeguinte"/>, só sem pontuação).
    /// </summary>
    private static List<(double Fracao, bool Pontuacao, bool Ligada)> Limites(string texto)
    {
        var palavras = texto.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var letras = palavras.Select(p => Math.Max(1, Letra().Count(p))).ToArray();
        var total = (double)letras.Sum();
        var limites = new List<(double Fracao, bool Pontuacao, bool Ligada)>();
        var acumulado = 0;
        for (var m = 0; m < palavras.Length - 1; m++)
        {
            acumulado += letras[m];
            var pontuacao = ",.;:?!".Contains(palavras[m][^1], StringComparison.Ordinal);
            limites.Add((acumulado / total, pontuacao, !pontuacao && PedeASeguinte.Contains(palavras[m])));
        }

        return limites;
    }

    [GeneratedRegex(@"\w")]
    private static partial Regex Letra();
}
