using System.Text.RegularExpressions;
using Transcritor.Core.Contratos;

namespace Transcritor.Core.Atuacao;

/// <summary>
/// Monta o mapa de atuação de uma fala (<see cref="AtuacaoFala"/>) a partir do que foi medido: quadros de tom e nível
/// (<see cref="QuadrosVoz"/>), as palavras com tempo e o normal do personagem. Só conta; não mede áudio nem chama
/// serviço. As mesmas contas dos scripts da skill transferir-prosodia (juiz.py, curvas.py), para a lib e os testes
/// darem os mesmos números.
/// </summary>
public static partial class MapaDeAtuacao
{
    /// <summary>Quadro abaixo de tanto da mediana da fala (dB) é silêncio (a voz separada tem chão de −25 a −35 dB do pico).</summary>
    public const double SilencioAbaixoMediana = 18;

    /// <summary>Quadro abaixo de tanto do pico (dB) é silêncio, de qualquer jeito.</summary>
    public const double SilencioAbaixoPico = 35;

    /// <summary>Menor pausa (quadros de 40 ms = 120 ms).</summary>
    public const int PausaMinimaQuadros = 3;

    /// <summary>Grito: volume e tom pelo menos isto acima do normal (dB, st).</summary>
    public const double GritoVolume = 6, GritoTom = 4;

    /// <summary>Sussurro: volume pelo menos isto abaixo do normal (dB) e menos da metade dos quadros com som vozeados.</summary>
    public const double SussurroVolume = -8;

    /// <summary>Tremido: mediana da diferença de tom entre quadros vizinhos acima disto (st), com voz quase contínua.</summary>
    public const double TremidoSalto = 1.2;

    /// <summary>
    /// Intenção: limites provisórios, a calibrar com as falas marcadas de ouvido pelo usuário (página de ironia). Não
    /// literal só com o texto apontando (chance ≥ <see cref="IntencaoTextoMinimo"/>) E a voz ou o descompasso confirmando;
    /// literal só com as pistas baixas; o resto fica indeterminado.
    /// </summary>
    public const double IntencaoTextoMinimo = 0.4, IntencaoNaoLiteral = 0.6, IntencaoLiteral = 0.25, IntencaoConfirmacao = 0.3;

    /// <summary>
    /// Monta o mapa. <paramref name="emocoes"/>: pontuações de um classificador de emoção pelo áudio, se houver;
    /// <paramref name="pistasTexto"/>: pistas do texto para a intenção (ironia, sarcasmo...), se houver.
    /// </summary>
    public static AtuacaoFala Construir(
        QuadrosVoz quadros, IReadOnlyList<PalavraTempo> palavras, NormalPersonagem normal,
        IReadOnlyDictionary<string, double>? emocoes = null, PistasIntencaoTexto? pistasTexto = null)
    {
        ArgumentNullException.ThrowIfNull(quadros);
        ArgumentNullException.ThrowIfNull(palavras);
        ArgumentNullException.ThrowIfNull(normal);
        var n = Math.Min(quadros.TomSemitons.Count, quadros.NivelDb.Count);
        var nivel = quadros.NivelDb.Take(n).ToArray();
        var tom = quadros.TomSemitons.Take(n).ToArray();
        var som = ComSom(nivel);
        var pausa = Pausas(som);
        var lista = palavras.Where(p => p.Fim > p.Inicio).ToList();

        var porPalavra = lista.Select(p => (p, q: QuadrosDe(p, n))).ToList();
        var palavrasAtuacao = new List<PalavraAtuacao>();
        foreach (var (p, q) in porPalavra)
        {
            var tons = q.Select(k => tom[k]).OfType<double>().ToArray();
            var niveis = q.Where(k => som[k]).Select(k => nivel[k]).ToArray();
            palavrasAtuacao.Add(new PalavraAtuacao(
                p.Texto, p.Inicio, p.Fim,
                tons.Length > 0 ? Arred(Mediana(tons) - normal.TomSemitons) : null,
                Arred((niveis.Length > 0 ? niveis.Average() : MediaComSom(nivel, som)) - normal.NivelDb) ?? 0,
                Arred((p.Fim - p.Inicio) / Silabas(p.Texto)) ?? 0, 0));
        }

        var destaque = Destaque(palavrasAtuacao);
        palavrasAtuacao = [.. palavrasAtuacao.Select((p, i) => p with { Destaque = Arred(destaque[i]) ?? 0 })];

        var t0 = lista.Count > 0 ? lista[0].Inicio : 0;
        var t1 = lista.Count > 0 ? lista[^1].Fim : n / (double)QuadrosVoz.PorSegundo;
        var duracao = Math.Max(t1 - t0, 1e-3);
        var pausas = ListaPausas(pausa, lista);
        var falado = Math.Max(duracao - pausas.Sum(p => p.Duracao), 0.1);
        var tonsFala = tom.OfType<double>().ToArray();
        var niveisFala = nivel.Where((_, k) => som[k]).ToArray();
        var medidas = new MedidasAtuacao(
            Arred(duracao) ?? 0,
            tonsFala.Length > 0 ? Arred(Mediana(tonsFala) - normal.TomSemitons) : null,
            Arred(MediaComSom(nivel, som) - normal.NivelDb) ?? 0,
            tonsFala.Length >= 5 ? Arred(Percentil(tonsFala, 90) - Percentil(tonsFala, 10)) : null,
            niveisFala.Length >= 5 ? Arred(Percentil(niveisFala, 90) - Percentil(niveisFala, 10)) ?? 0 : 0,
            Arred(lista.Sum(p => Silabas(p.Texto)) / falado) ?? 0,
            pausas);

        var interpretacao = Interpretar(medidas, tom, som, emocoes);
        int? enfase = palavrasAtuacao.Count >= 2 ? Array.IndexOf(destaque, destaque.Max()) : null;
        var instrucoes = new InstrucoesAtuacao(
            enfase,
            enfase is { } e ? palavrasAtuacao[e].Texto : null,
            enfase is { } e2 ? Arred(((lista[e2].Inicio + lista[e2].Fim) / 2 - t0) / duracao) ?? 0 : 0,
            [.. pausas.Select(p => Arred((p.Inicio + (p.Duracao / 2) - t0) / duracao) ?? 0)],
            Curva(tom, nivel, som, pausa, lista, normal));
        return new AtuacaoFala(medidas, palavrasAtuacao, interpretacao, instrucoes)
        {
            Intencao = Intencao(medidas, palavrasAtuacao, interpretacao, pistasTexto),
        };
    }

    /// <summary>
    /// Intenção pragmática pelas três pistas, nenhuma decide sozinha: o texto (<paramref name="texto"/>), a voz
    /// (destaque exagerado, palavra alongada, tom fora do normal) e o descompasso entre o sentimento literal e o da voz.
    /// </summary>
    public static IntencaoAtuacao Intencao(
        MedidasAtuacao medidas, IReadOnlyList<PalavraAtuacao> palavras, InterpretacaoAtuacao interpretacao, PistasIntencaoTexto? texto)
    {
        ArgumentNullException.ThrowIfNull(medidas);
        ArgumentNullException.ThrowIfNull(palavras);
        ArgumentNullException.ThrowIfNull(interpretacao);
        var pistas = new List<string>();
        double? vocal = null;
        if (palavras.Count >= 2)
        {
            var destaque = palavras.Max(p => p.Destaque);
            var porSilaba = palavras.Select(p => p.DuracaoPorSilaba).Order().ToArray();
            var alongada = porSilaba[^1] / Math.Max(porSilaba[porSilaba.Length / 2], 1e-3);
            var partes = new[]
            {
                Math.Clamp((destaque - 2) / 3, 0, 1),
                Math.Clamp((alongada - 1.5) / 2, 0, 1),
                Math.Clamp((Math.Abs(medidas.Tom ?? 0) - 1) / 4, 0, 1),
            };
            vocal = Arred(partes.Max());
            if (partes[0] > 0.3) { pistas.Add($"ênfase forte (destaque {destaque:0.0})"); }
            if (partes[1] > 0.3) { pistas.Add($"palavra alongada ({alongada:0.0}× a mediana)"); }
            if (partes[2] > 0.3) { pistas.Add($"tom {medidas.Tom:+0.0;-0.0} st do normal"); }
        }

        double? descompasso = texto?.ValenciaLiteral is { } vt && interpretacao.Valencia is { } vv ? Arred(Math.Abs(vt - vv) / 2) : null;
        if (descompasso > IntencaoConfirmacao) { pistas.Add("o sentimento do texto e o da voz não batem"); }
        if (texto is null)
        {
            return new IntencaoAtuacao(IntencaoPragmatica.Indeterminado, 0, vocal, descompasso, pistas);
        }

        pistas.Add($"texto: chance de não literal {texto.ChanceNaoLiteral:0.00}");
        var confirmacoes = new[] { vocal, descompasso }.OfType<double>().ToArray();
        var confirmacao = confirmacoes.Length > 0 ? confirmacoes.Max() : 0;
        var nota = confirmacoes.Length > 0 ? (0.5 * texto.ChanceNaoLiteral) + (0.5 * confirmacao) : 0.5 * texto.ChanceNaoLiteral;
        if (texto.ChanceNaoLiteral >= IntencaoTextoMinimo && confirmacao >= IntencaoConfirmacao && nota >= IntencaoNaoLiteral)
        {
            var tipo = texto.Sugerida is { } t && t is not (IntencaoPragmatica.Indeterminado or IntencaoPragmatica.Literal) ? t : IntencaoPragmatica.Ironia;
            return new IntencaoAtuacao(tipo, Arred(nota) ?? 0, vocal, descompasso, pistas);
        }

        if (texto.ChanceNaoLiteral <= IntencaoLiteral && confirmacao < IntencaoConfirmacao)
        {
            return new IntencaoAtuacao(IntencaoPragmatica.Literal, Arred(1 - Math.Max(texto.ChanceNaoLiteral, confirmacao)) ?? 0, vocal, descompasso, pistas);
        }

        return new IntencaoAtuacao(IntencaoPragmatica.Indeterminado, Arred(Math.Abs(nota - 0.5)) ?? 0, vocal, descompasso, pistas);
    }

    /// <summary>Curva para o dublador: tom acima do normal, volume relativo à média da fala, progresso do texto e pausa.</summary>
    internal static CurvaAtuacao Curva(double?[] tom, double[] nivel, bool[] som, bool[] pausa, IReadOnlyList<PalavraTempo> palavras, NormalPersonagem normal)
    {
        var media = MediaComSom(nivel, som);
        var tons = tom.Select(t => t is { } v ? Arred(v - normal.TomSemitons) : null).ToList();
        var volumes = nivel.Select((v, k) => som[k] ? Arred(v - media) : null).ToList();
        return new CurvaAtuacao(tons, volumes, Progresso(som, pausa, palavras), pausa);
    }

    /// <summary>
    /// Fração das letras já faladas em cada quadro: as letras de cada palavra são repartidas pelos quadros com som dentro
    /// dela (quadro de pausa não avança), no meio do quadro.
    /// </summary>
    internal static IReadOnlyList<double> Progresso(bool[] som, bool[] pausa, IReadOnlyList<PalavraTempo> palavras)
    {
        var n = som.Length;
        var passo = new double[n];
        if (palavras.Count == 0 || n == 0)
        {
            return passo;
        }

        var dono = new int[n];
        var meios = palavras.Select(p => (p.Inicio + p.Fim) / 2).ToArray();
        for (var k = 0; k < n; k++)
        {
            dono[k] = -1;
            if (!som[k] || pausa[k])
            {
                continue;
            }

            var c = (k + 0.5) / QuadrosVoz.PorSegundo;
            var dentro = Enumerable.Range(0, palavras.Count).FirstOrDefault(i => palavras[i].Inicio <= c && c < palavras[i].Fim, -1);
            dono[k] = dentro >= 0 ? dentro : Enumerable.Range(0, meios.Length).MinBy(i => Math.Abs(meios[i] - c));
        }

        for (var i = 0; i < palavras.Count; i++)
        {
            var quantos = dono.Count(d => d == i);
            if (quantos == 0)
            {
                continue;
            }

            var letras = Math.Max(1, palavras[i].Texto.Count(char.IsLetterOrDigit));
            for (var k = 0; k < n; k++)
            {
                if (dono[k] == i)
                {
                    passo[k] = letras / (double)quantos;
                }
            }
        }

        var total = passo.Sum();
        var saida = new double[n];
        var acumulado = 0.0;
        for (var k = 0; k < n; k++)
        {
            saida[k] = total > 0 ? Math.Round((acumulado + (passo[k] / 2)) / total, 3) : 0;
            acumulado += passo[k];
        }

        return saida;
    }

    /// <summary>Quadro com som: acima de <see cref="SilencioAbaixoPico"/> do pico e de <see cref="SilencioAbaixoMediana"/> da mediana.</summary>
    internal static bool[] ComSom(double[] nivel)
    {
        if (nivel.Length == 0)
        {
            return [];
        }

        var pico = nivel.Max();
        var mediana = Mediana(nivel);
        return [.. nivel.Select(v => v > pico - SilencioAbaixoPico && v > mediana - SilencioAbaixoMediana)];
    }

    /// <summary>Pausa: <see cref="PausaMinimaQuadros"/> ou mais quadros sem som entre o 1º e o último com som.</summary>
    internal static bool[] Pausas(bool[] som)
    {
        var pausa = new bool[som.Length];
        var primeiro = Array.IndexOf(som, true);
        var ultimo = Array.LastIndexOf(som, true);
        if (primeiro < 0)
        {
            return pausa;
        }

        var k = primeiro;
        while (k < ultimo)
        {
            if (som[k])
            {
                k++;
                continue;
            }

            var j = k;
            while (j < ultimo && !som[j])
            {
                j++;
            }

            if (j - k >= PausaMinimaQuadros)
            {
                Array.Fill(pausa, true, k, j - k);
            }

            k = j;
        }

        return pausa;
    }

    /// <summary>
    /// Emoções do emotion2vec (e parecidas) no plano valência × excitação (Russell): valores fixos de cada classe,
    /// ponderados pelas pontuações. "other"/"unknown" não entram.
    /// </summary>
    internal static readonly IReadOnlyDictionary<string, (double Valencia, double Excitacao)> Circumplexo =
        new Dictionary<string, (double, double)>(StringComparer.OrdinalIgnoreCase)
        {
            ["angry"] = (-0.6, 0.9), ["disgusted"] = (-0.7, 0.5), ["fearful"] = (-0.6, 0.8), ["happy"] = (0.8, 0.6),
            ["neutral"] = (0.0, 0.2), ["sad"] = (-0.7, 0.2), ["surprised"] = (0.3, 0.8),
        };

    internal static InterpretacaoAtuacao Interpretar(MedidasAtuacao m, double?[] tom, bool[] som, IReadOnlyDictionary<string, double>? emocoes)
    {
        double? valencia = null, excitacao = null;
        if (emocoes is not null)
        {
            var validas = emocoes.Where(e => Circumplexo.ContainsKey(e.Key) && e.Value > 0).ToList();
            var soma = validas.Sum(e => e.Value);
            if (soma > 0)
            {
                valencia = Arred(validas.Sum(e => Circumplexo[e.Key].Valencia * e.Value) / soma);
                excitacao = Arred(validas.Sum(e => Circumplexo[e.Key].Excitacao * e.Value) / soma);
            }
        }

        var comSom = som.Count(s => s);
        var vozeados = tom.Where((t, k) => som[k] && t is not null).Count();
        var (comportamento, confianca) = (ComportamentoVocal.Indeterminado, 0.0);
        if (comSom >= 5)
        {
            var dTom = m.Tom ?? 0;
            if (m.Volume >= GritoVolume && dTom >= GritoTom)
            {
                (comportamento, confianca) = (ComportamentoVocal.Grito, Math.Min(1, 0.5 + (Math.Min(m.Volume - GritoVolume, dTom - GritoTom) / 8)));
            }
            else if (m.Volume <= SussurroVolume && vozeados < comSom / 2.0)
            {
                (comportamento, confianca) = (ComportamentoVocal.Sussurro, Math.Min(1, 0.5 + ((SussurroVolume - m.Volume) / 8)));
            }
            else if (SaltoMedianoTom(tom) is { } salto && salto > TremidoSalto && vozeados >= comSom * 0.6)
            {
                (comportamento, confianca) = (ComportamentoVocal.Tremido, Math.Min(1, salto / (2 * TremidoSalto)));
            }
            else if (Math.Abs(m.Volume) < GritoVolume && Math.Abs(dTom) < GritoTom)
            {
                (comportamento, confianca) = (ComportamentoVocal.Normal, 0.6);
            }
        }

        var intensidade = Math.Clamp(((Math.Max(m.Volume, 0) / (2 * GritoVolume)) + (Math.Max(m.Tom ?? 0, 0) / (2 * GritoTom))) / 2 * 2, 0, 1);
        return new InterpretacaoAtuacao(emocoes, valencia, excitacao, comportamento, Arred(confianca) ?? 0, Arred(intensidade) ?? 0);
    }

    private static double? SaltoMedianoTom(double?[] tom)
    {
        var saltos = new List<double>();
        for (var k = 1; k < tom.Length; k++)
        {
            if (tom[k] is { } a && tom[k - 1] is { } b)
            {
                saltos.Add(Math.Abs(a - b));
            }
        }

        return saltos.Count >= 5 ? Mediana([.. saltos]) : null;
    }

    private static List<PausaAtuacao> ListaPausas(bool[] pausa, IReadOnlyList<PalavraTempo> palavras)
    {
        var saida = new List<PausaAtuacao>();
        var k = 0;
        while (k < pausa.Length)
        {
            if (!pausa[k])
            {
                k++;
                continue;
            }

            var j = k;
            while (j < pausa.Length && pausa[j])
            {
                j++;
            }

            var inicio = k / (double)QuadrosVoz.PorSegundo;
            var depois = palavras.Count(p => (p.Inicio + p.Fim) / 2 < inicio) - 1;
            saida.Add(new PausaAtuacao(Arred(inicio) ?? 0, Arred((j - k) / (double)QuadrosVoz.PorSegundo) ?? 0, Math.Max(depois, 0)));
            k = j;
        }

        return saida;
    }

    private static double[] Destaque(List<PalavraAtuacao> p)
    {
        var tons = Z(p.Select(x => x.Tom).ToArray());
        var vols = Z(p.Select(x => (double?)x.Volume).ToArray());
        var durs = Z(p.Select(x => (double?)x.DuracaoPorSilaba).ToArray());
        return [.. Enumerable.Range(0, p.Count).Select(i => tons[i] + vols[i] + durs[i])];
    }

    private static double[] Z(double?[] v)
    {
        var ok = v.OfType<double>().ToArray();
        if (ok.Length < 2)
        {
            return new double[v.Length];
        }

        var media = ok.Average();
        var desvio = Math.Sqrt(ok.Sum(x => (x - media) * (x - media)) / ok.Length);
        return [.. v.Select(x => x is { } a && desvio > 1e-9 ? (a - media) / desvio : 0)];
    }

    private static int[] QuadrosDe(PalavraTempo p, int n)
    {
        var a = (int)Math.Floor(p.Inicio * QuadrosVoz.PorSegundo);
        var b = (int)Math.Ceiling(p.Fim * QuadrosVoz.PorSegundo);
        return [.. Enumerable.Range(Math.Max(a, 0), Math.Max(Math.Min(b, n) - Math.Max(a, 0), 0))];
    }

    /// <summary>Sílabas de uma palavra em português ou inglês pelos grupos de vogais (no mínimo 1; aproximado).</summary>
    public static int Silabas(string palavra)
    {
        ArgumentNullException.ThrowIfNull(palavra);
        return Math.Max(1, GruposVogais().Count(palavra.ToLowerInvariant()));
    }

    private static double MediaComSom(double[] nivel, bool[] som)
    {
        var v = nivel.Where((_, k) => som[k]).ToArray();
        return v.Length > 0 ? v.Average() : nivel.DefaultIfEmpty(0).Average();
    }

    private static double Mediana(double[] v)
    {
        var o = v.Order().ToArray();
        return o.Length == 0 ? 0 : o.Length % 2 == 1 ? o[o.Length / 2] : (o[(o.Length / 2) - 1] + o[o.Length / 2]) / 2;
    }

    private static double Percentil(double[] v, double p)
    {
        var o = v.Order().ToArray();
        var pos = (o.Length - 1) * p / 100;
        var i = (int)Math.Floor(pos);
        return i + 1 < o.Length ? o[i] + ((o[i + 1] - o[i]) * (pos - i)) : o[i];
    }

    private static double? Arred(double? v) => v is { } x && double.IsFinite(x) ? Math.Round(x, 2) : null;

    [GeneratedRegex("[aeiouyáéíóúâêôãõàü]+")]
    private static partial Regex GruposVogais();
}
