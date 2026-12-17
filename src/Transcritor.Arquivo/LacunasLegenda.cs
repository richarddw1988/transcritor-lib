using Transcritor.Arquivo.Midia;
using Transcritor.Core;
using Transcritor.Core.Legendas;
using Transcritor.Core.Modelos;

namespace Transcritor.Arquivo;

/// <summary>
/// Falas que a legenda embutida no idioma falado tem e a transcrição não (<see cref="OpcoesArquivo.UsarLegenda"/>). No
/// Malcolm S01E01 (10 min, 172 falas na legenda), 6 falas sumiam: fora do canal central (a TV da cena, alguém fora de
/// quadro) ou curtas no meio de barulho ("Towel! Towel! Towel!"). Cada uma é transcrita de novo na faixa inteira
/// misturada; se o Whisper ouvir o que a legenda diz, ficam as palavras dele (com tempo de cada uma), senão o texto da
/// legenda, com o tempo tirado da energia da voz.
/// </summary>
internal static class LacunasLegenda
{
    /// <summary>Muda o resultado; entra na chave do cache.</summary>
    public const int Versao = 13;

    /// <summary>
    /// Palavra do Whisper que a legenda não tem, com confiança abaixo disto, é tirada: no Malcolm, "You" (confiança 0,02)
    /// antes de "Well," virou "Você: Bem," e 1,5 s de silêncio na dublagem.
    /// </summary>
    public const double ConfiancaInventada = 0.3;

    /// <summary>Confiança média abaixo da qual sai a frase de 3 palavras ou mais que nenhuma legenda tem.</summary>
    public const double ConfiancaFraseInventada = 0.65;

    /// <summary>Confiança de cada palavra abaixo da qual sai a frase que é cópia malfeita da legenda ao lado, já ouvida inteira.</summary>
    public const double ConfiancaCopia = 0.85;

    /// <summary>Maior número de palavras, de cada lado, em que a legenda troca o que o Whisper ouviu.</summary>
    public const int TrocaMaxima = 3;

    /// <summary>
    /// Maior troca, de cada lado, quando ela fica entre duas palavras que casam na mesma legenda e os dois lados têm quase o
    /// mesmo número de palavras: no Derry, "to meet dead. It's" (4 palavras) no lugar de "the meat that has" virou "Gosta de
    /// encontrar os mortos". Em 5 episódios e 1 filme (20.667 palavras) e no Derry de 10 min, 2026-12-13, mudou 6 trechos, os 6 para o que o ator
    /// diz ("can't give a foot to" → "gave you the food of", "come and walk around" → "cover more ground").
    /// </summary>
    public const int TrocaLongaMaxima = 6;

    /// <summary>Distância entre legendas (segundos) que separa os blocos alinhados um a um.</summary>
    public const double SeparacaoBlocos = 0.5;

    /// <summary>Folga em volta da legenda ao procurar palavras já transcritas e ao recortar o áudio (segundos).</summary>
    public const double Folga = 0.3;

    /// <summary>Menor trecho descoberto de uma legenda que vale transcrever de novo (segundos).</summary>
    public const double DescobertoMinimo = 0.6;

    /// <summary>Fração das palavras do Whisper que precisa estar na legenda para as palavras dele valerem.</summary>
    public const double Concordancia = 0.5;

    /// <summary>Uma lacuna: tempo a transcrever de novo e o que a legenda diz.</summary>
    /// <param name="Inicio">Começo (segundos).</param>
    /// <param name="Fim">Fim (segundos).</param>
    /// <param name="Texto">Texto falado da legenda.</param>
    /// <param name="Parcial">A transcrição já tem parte da legenda: só as palavras do Whisper entram, nunca o texto.</param>
    internal readonly record struct Lacuna(double Inicio, double Fim, string Texto, bool Parcial);

    /// <summary>Faixa de legenda no idioma falado: em texto, não forçada; a primeira que servir.</summary>
    public static FaixaLegenda? Escolher(IReadOnlyList<FaixaLegenda> legendas, string idioma) =>
        legendas.FirstOrDefault(l => l.Texto && !l.Forcada && l.Idioma.Length > 0 && Idiomas.Normalizar(l.Idioma) == Idiomas.Normalizar(idioma));

    /// <summary>
    /// Legendas com fala sem nenhuma palavra transcrita que esteja no texto delas (lacuna inteira), ou com menos da metade
    /// das palavras dela e um trecho de <see cref="DescobertoMinimo"/> ou mais sem palavra no começo ou no fim (lacuna
    /// parcial, só esse trecho). Só conta como coberta a palavra que está na legenda: a legenda sai um pouco depois da
    /// fala, e a 1ª palavra da fala seguinte ("Hey", depois de "Okay, let's tidy up.") caía dentro dela. A lacuna não
    /// passa por cima das palavras transcritas que não são dela.
    /// </summary>
    public static IReadOnlyList<Lacuna> Detectar(IReadOnlyList<ItemLegenda> itens, IReadOnlyList<Palavra> palavras)
    {
        ArgumentNullException.ThrowIfNull(itens);
        ArgumentNullException.ThrowIfNull(palavras);
        var lacunas = new List<Lacuna>();
        foreach (var item in itens)
        {
            var texto = LegendaSrt.TextoFalado(item);
            if (texto.Count(char.IsLetter) < 3)
            {
                continue;
            }

            var daLegenda = Chaves(texto);
            var dentro = palavras.Where(p => (p.Inicio + p.Fim) / 2 >= item.Inicio - 0.15 && (p.Inicio + p.Fim) / 2 <= item.Fim + 0.15).ToList();
            var casam = dentro.Where(p => Casa(p.Texto, daLegenda)).ToList();
            var outras = dentro.Except(casam).ToList();
            if (casam.Count == 0)
            {
                // O maior trecho da legenda sem palavra de outra fala.
                var cortes = new List<double> { item.Inicio };
                foreach (var p in outras.OrderBy(p => p.Inicio))
                {
                    cortes.Add(p.Inicio);
                    cortes.Add(p.Fim);
                }

                cortes.Add(item.Fim);
                var (de, ate) = (item.Inicio, item.Inicio);
                for (var k = 0; k + 1 < cortes.Count; k += 2)
                {
                    var (a, b) = (Math.Max(item.Inicio, cortes[k]), Math.Min(item.Fim, cortes[k + 1]));
                    if (b - a > ate - de)
                    {
                        (de, ate) = (a, b);
                    }
                }

                if (ate - de >= 0.4)
                {
                    lacunas.Add(new Lacuna(de, ate, texto, false));
                }

                continue;
            }

            if (casam.Count >= 0.5 * Contar(texto))
            {
                continue;
            }

            var antes = casam.Min(p => p.Inicio) - Math.Max(item.Inicio, outras.Where(p => p.Fim <= casam.Min(c => c.Inicio)).Select(p => p.Fim).DefaultIfEmpty(item.Inicio).Max());
            var depois = Math.Min(item.Fim, outras.Where(p => p.Inicio >= casam.Max(c => c.Fim)).Select(p => p.Inicio).DefaultIfEmpty(item.Fim).Min()) - casam.Max(p => p.Fim);
            if (Math.Max(antes, depois) >= DescobertoMinimo)
            {
                lacunas.Add(antes >= depois
                    ? new Lacuna(casam.Min(p => p.Inicio) - antes, casam.Min(p => p.Inicio), texto, true)
                    : new Lacuna(casam.Max(p => p.Fim), casam.Max(p => p.Fim) + depois, texto, true));
            }
        }

        return lacunas;
    }

    /// <summary>
    /// Põe na transcrição o fim de sentença que a legenda tem e o Whisper não: se uma legenda termina em ponto,
    /// interrogação ou exclamação e a última palavra transcrita dentro dela é a mesma palavra, sem pontuação, ela recebe a
    /// pontuação da legenda, e a palavra seguinte, maiúscula. No Malcolm, o Whisper juntou 9,7 s de conversa sem nenhum ponto ("…your anniversary party
    /// I'm sad too… Jamie gonna make it?"), o tradutor deixou de fora o último terço e a dublagem das partes ficou fora do
    /// lugar.
    /// </summary>
    public static IReadOnlyList<Palavra> Pontuar(IReadOnlyList<ItemLegenda> itens, IReadOnlyList<Palavra> palavras)
    {
        ArgumentNullException.ThrowIfNull(itens);
        ArgumentNullException.ThrowIfNull(palavras);
        var saida = palavras.ToList();
        foreach (var item in itens)
        {
            var texto = LegendaSrt.TextoFalado(item).TrimEnd('"', '\'', '”', '’', ' ');
            if (texto.Length == 0 || !".?!".Contains(texto[^1], StringComparison.Ordinal) || texto.EndsWith("...", StringComparison.Ordinal))
            {
                continue;
            }

            // A última palavra da legenda entre as 3 últimas transcritas dentro dela: a legenda sai um pouco depois da fala,
            // e a 1ª palavra da sentença seguinte ("I'm", depois de "…anniversary party.") costuma cair dentro.
            var ultimaDaLegenda = Normalizar(texto).LastOrDefault();
            var dentro = Enumerable.Range(0, saida.Count)
                .Where(i => (saida[i].Inicio + saida[i].Fim) / 2 >= item.Inicio - 0.15 && (saida[i].Inicio + saida[i].Fim) / 2 <= item.Fim + 0.15)
                .ToList();
            var k = dentro.TakeLast(3).Reverse().Where(i => Normalizar(saida[i].Texto).LastOrDefault() == ultimaDaLegenda).DefaultIfEmpty(-1).First();
            if (ultimaDaLegenda is null || k < 0 || k == saida.Count - 1)
            {
                continue;
            }

            var palavra = saida[k];
            var semEspaco = palavra.Texto.TrimEnd();
            if (semEspaco.Length == 0)
            {
                continue;
            }

            if (!char.IsPunctuation(semEspaco[^1]))
            {
                saida[k] = palavra with { Texto = semEspaco + texto[^1] + palavra.Texto[semEspaco.Length..] };
            }
            else if (semEspaco[^1] is ',' or ';' or ':')
            {
                // O Whisper pôs vírgula onde a legenda termina a sentença: "…six months, You know I can call back later."
                // (ela e o homem no telefone) ficava uma frase só, com a voz dela.
                saida[k] = palavra with { Texto = semEspaco[..^1] + texto[^1] + palavra.Texto[semEspaco.Length..] };
            }

            // A sentença seguinte começa com maiúscula, senão a montagem das frases não corta ("…for it. problem We are
            // glad to have you." ficava uma frase só, de duas pessoas, com a voz de uma).
            var seguinte = saida[k + 1];
            var inicio = seguinte.Texto.Length - seguinte.Texto.TrimStart().Length;
            if (inicio < seguinte.Texto.Length && char.IsLower(seguinte.Texto[inicio]))
            {
                saida[k + 1] = seguinte with
                {
                    Texto = string.Concat(seguinte.Texto.AsSpan(0, inicio), char.ToUpperInvariant(seguinte.Texto[inicio]).ToString(), seguinte.Texto.AsSpan(inicio + 1)),
                };
            }
        }

        return saida;
    }

    /// <summary>
    /// O que entra na transcrição para a lacuna: as palavras do Whisper que caem nela, se a maior parte delas está na
    /// legenda (<see cref="Concordancia"/>); senão, na lacuna inteira, o texto da legenda espalhado pelo trecho com voz
    /// (<paramref name="voz"/>, ou a própria legenda) na proporção das letras de cada palavra, sem confiança; na
    /// parcial, nada.
    /// </summary>
    /// <param name="lacuna">A lacuna.</param>
    /// <param name="nova">Transcrição do recorte (tempos a partir de <paramref name="inicioRecorte"/>); nula se não houve.</param>
    /// <param name="inicioRecorte">Onde o recorte começa no arquivo (segundos).</param>
    /// <param name="voz">Onde a voz está no recorte, no tempo do arquivo; nulo se não achou.</param>
    public static TranscricaoBruta? Aceitar(Lacuna lacuna, TranscricaoBruta? nova, double inicioRecorte, (double Inicio, double Fim)? voz)
    {
        // Só o que cai na própria lacuna: com folga maior, entravam palavras da legenda vizinha e as duas se misturavam
        // ("I am stood No, straight. no.").
        var doWhisper = (nova?.Palavras ?? [])
            .Select(p => p with { Inicio = Math.Round(inicioRecorte + p.Inicio, 3), Fim = Math.Round(inicioRecorte + p.Fim, 3) })
            .Where(p => (p.Inicio + p.Fim) / 2 >= lacuna.Inicio - 0.1 && (p.Inicio + p.Fim) / 2 <= lacuna.Fim + 0.1)
            .ToList();
        var daLegenda = Chaves(lacuna.Texto);
        var naLegenda = doWhisper.Count(p => Casa(p.Texto, daLegenda));
        if (doWhisper.Count > 0 && naLegenda >= Concordancia * doWhisper.Count)
        {
            var texto = string.Concat(doWhisper.Select(p => p.Texto.StartsWith(' ') ? p.Texto : " " + p.Texto)).Trim();
            return new TranscricaoBruta(
                nova!.Idioma, nova.Duracao, [new SegmentoBruto(doWhisper[0].Inicio, doWhisper[^1].Fim, " " + texto)], doWhisper);
        }

        if (lacuna.Parcial)
        {
            return null;
        }

        // A voz achada no recorte, sem sair da lacuna (o recorte tem folga e pode pegar a fala vizinha).
        var (de, ate) = voz is { } v && Math.Min(v.Fim, lacuna.Fim) - Math.Max(v.Inicio, lacuna.Inicio) >= 0.2
            ? (Math.Max(v.Inicio, lacuna.Inicio), Math.Min(v.Fim, lacuna.Fim))
            : (lacuna.Inicio, lacuna.Fim);
        var palavras = lacuna.Texto.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var pesos = palavras.Select(p => Math.Max(1, p.Count(char.IsLetterOrDigit)) + 1.0).ToArray();
        var total = pesos.Sum();
        var lista = new List<Palavra>(palavras.Length);
        var t = de;
        for (var i = 0; i < palavras.Length; i++)
        {
            var dur = (ate - de) * pesos[i] / total;
            lista.Add(new Palavra(" " + palavras[i], Math.Round(t, 3), Math.Round(t + dur, 3)));
            t += dur;
        }

        return new TranscricaoBruta(nova?.Idioma ?? string.Empty, ate - de, [new SegmentoBruto(de, ate, " " + lacuna.Texto)], lista);
    }

    /// <summary>
    /// Onde a voz está no recorte: do 1º ao último passo de 0,1 s acima do mais forte menos 25 dB, no tempo do arquivo;
    /// nulo se o recorte é mudo.
    /// </summary>
    public static (double Inicio, double Fim)? Voz(double[] energia, double inicioRecorte)
    {
        ArgumentNullException.ThrowIfNull(energia);
        if (energia.Length == 0 || energia.Max() <= 0)
        {
            return null;
        }

        var limiar = energia.Max() * Math.Pow(10, -2.5);
        var primeiro = Array.FindIndex(energia, e => e >= limiar);
        var ultimo = Array.FindLastIndex(energia, e => e >= limiar);
        return (Math.Round(inicioRecorte + (primeiro * PedacosAudio.PassoEnergia), 3), Math.Round(inicioRecorte + ((ultimo + 1) * PedacosAudio.PassoEnergia), 3));
    }

    /// <summary>
    /// Corrige a transcrição pela legenda: alinha as palavras do Whisper com as da legenda (maior sequência comum, por
    /// blocos de legendas separados por <see cref="SeparacaoBlocos"/>) e, entre duas palavras que casam, troca o que o
    /// Whisper ouviu pelo que a legenda diz (até <see cref="TrocaMaxima"/> palavras de cada lado; o tempo continua o do
    /// Whisper, e <see cref="Palavra.Ouvida"/> guarda o que ele ouviu), põe as palavras que só a legenda tem na palavra
    /// vizinha da mesma legenda ("problem" → "No problem,") e tira as que só o Whisper tem com confiança abaixo de
    /// <see cref="ConfiancaInventada"/>. Palavra que o Whisper ouviu com confiança e a legenda não tem fica (a legenda
    /// às vezes resume a fala).
    /// </summary>
    public static IReadOnlyList<Palavra> Corrigir(IReadOnlyList<ItemLegenda> itens, IReadOnlyList<Palavra> palavras)
    {
        ArgumentNullException.ThrowIfNull(itens);
        ArgumentNullException.ThrowIfNull(palavras);
        var ordenados = itens.Where(i => i.Fim > i.Inicio).OrderBy(i => i.Inicio).ToList();
        if (ordenados.Count == 0 || palavras.Count == 0)
        {
            return palavras;
        }

        // Blocos: legendas seguidas sem folga entre elas; cada palavra vai para o bloco do seu meio.
        var limites = new List<double>();
        for (var n = 0; n + 1 < ordenados.Count; n++)
        {
            if (ordenados[n + 1].Inicio - ordenados[n].Fim >= SeparacaoBlocos)
            {
                limites.Add((ordenados[n].Fim + ordenados[n + 1].Inicio) / 2);
            }
        }

        var legendaPorBloco = Enumerable.Range(0, limites.Count + 1).Select(_ => new List<PalavraLegenda>()).ToList();
        for (var n = 0; n < ordenados.Count; n++)
        {
            var bloco = Bloco(limites, (ordenados[n].Inicio + ordenados[n].Fim) / 2);
            foreach (var t in LegendaSrt.TextoFalado(ordenados[n]).Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                var chave = string.Concat(Normalizar(t));
                if (chave.Length > 0)
                {
                    legendaPorBloco[bloco].Add(new PalavraLegenda(t, chave, n));
                }
            }
        }

        var palavrasPorBloco = Enumerable.Range(0, limites.Count + 1).Select(_ => new List<int>()).ToList();
        for (var i = 0; i < palavras.Count; i++)
        {
            palavrasPorBloco[Bloco(limites, (palavras[i].Inicio + palavras[i].Fim) / 2)].Add(i);
        }

        var saida = palavras.Cast<Palavra?>().ToArray();
        TirarInventadas(palavras, ordenados, saida);
        if (TirarFrasesForaDaLegenda(palavras, ordenados) is { } semFrases && semFrases.Count < palavras.Count)
        {
            return Corrigir(itens, semFrases);
        }

        var ouvidas = new HashSet<string>(palavras.Select(p => string.Concat(Normalizar(p.Texto))), StringComparer.Ordinal);
        for (var b = 0; b < palavrasPorBloco.Count; b++)
        {
            CorrigirBloco(palavras, palavrasPorBloco[b], legendaPorBloco[b], saida, ouvidas);
        }

        return [.. saida.OfType<Palavra>()];
    }

    /// <summary>
    /// Frases que o Whisper inventa em trecho sem fala (música, silêncio), vindas das legendas de internet com que ele foi
    /// treinado. No Derry (2026-12-12), "Transcription by CastingWords" saiu no meio da música e foi dublado.
    /// </summary>
    private static readonly string[][] Inventadas =
    [
        ["transcription", "by", "castingwords"],
        ["thanks", "for", "watching"],
        ["thank", "you", "for", "watching"],
        ["please", "subscribe"],
    ];

    /// <summary>
    /// Tira as frases de <see cref="Inventadas"/> que nenhuma legenda por perto (com <see cref="Folga"/>) diz: a frase é
    /// do Whisper, não do filme.
    /// </summary>
    private static void TirarInventadas(IReadOnlyList<Palavra> palavras, List<ItemLegenda> itens, Palavra?[] saida)
    {
        var chaves = palavras.Select(p => string.Concat(Normalizar(p.Texto))).ToArray();
        foreach (var frase in Inventadas)
        {
            for (var i = 0; i + frase.Length <= palavras.Count; i++)
            {
                if (!frase.Select((f, k) => chaves[i + k] == f).All(x => x))
                {
                    continue;
                }

                // Legenda vizinha que só encosta no começo (no Derry, a anterior acaba 0,4 s depois do começo da frase) não
                // conta: só a legenda que diz a frase a salva.
                var (de, ate) = (palavras[i].Inicio - Folga, palavras[i + frase.Length - 1].Fim + Folga);
                if (!itens.Any(l => l.Inicio < ate && l.Fim > de && Normalizar(LegendaSrt.TextoFalado(l)).Contains(frase[^1], StringComparer.Ordinal)))
                {
                    for (var k = 0; k < frase.Length; k++)
                    {
                        saida[i + k] = null;
                    }
                }
            }
        }
    }

    private static bool FechaSentenca(string texto) => texto.TrimEnd().TrimEnd('"', '\'', '”', '’') is { Length: > 0 } t && ".?!…".Contains(t[^1], StringComparison.Ordinal);

    /// <summary>
    /// Tira a frase inteira do Whisper que a legenda não tem: a inventada com pouca confiança ("They I don't want." no meio
    /// de "By one.", Derry, 6:29) e a cópia malfeita da fala ao lado, que a legenda só tem uma vez ("Like stringy bees. Just
    /// like stringing beads.", Derry, 6:48). Palavra repetida ("No. No. No.") fica: a legenda costuma resumir a repetição.
    /// </summary>
    private static List<Palavra> TirarFrasesForaDaLegenda(IReadOnlyList<Palavra> palavras, IReadOnlyList<ItemLegenda> itens)
    {
        var frases = new List<List<Palavra>> { new() };
        foreach (var p in palavras)
        {
            frases[^1].Add(p);
            if (FechaSentenca(p.Texto))
            {
                frases.Add([]);
            }
        }

        frases.RemoveAll(f => f.Count == 0);
        static string Chave(IEnumerable<Palavra> f) => string.Concat(Normalizar(string.Concat(f.Select(p => p.Texto))));
        var daLegenda = itens.Select(i => (i.Inicio, i.Fim, Palavras: Normalizar(LegendaSrt.TextoFalado(i)).ToList())).ToList();

        bool ForaDaLegenda(int k)
        {
            var f = frases[k];
            if (f.Count is < 3 or > TrocaLongaMaxima || f.Any(p => p.Confianca is null))
            {
                return false;
            }

            var chaves = f.SelectMany(p => Normalizar(p.Texto)).ToHashSet(StringComparer.Ordinal);
            var perto = daLegenda.Where(i => i.Inicio < f[^1].Fim + Folga && i.Fim > f[0].Inicio - Folga).SelectMany(i => i.Palavras);
            if (chaves.Count >= 3 && !perto.Any(chaves.Contains)
                && f.Any(p => p.Confianca < ConfiancaInventada) && f.Average(p => p.Confianca!.Value) < ConfiancaFraseInventada)
            {
                return true;
            }

            var chave = Chave(f);
            return f.All(p => p.Confianca < ConfiancaCopia)
                && new[] { k - 1, k + 1 }.Where(v => v >= 0 && v < frases.Count).Any(v => Chave(frases[v]) is var vizinha && vizinha != chave
                    && Parecidas(chave, vizinha)
                    && daLegenda.Any(i => i.Inicio < frases[v][^1].Fim + Folga && i.Fim > frases[v][0].Inicio - Folga && string.Concat(i.Palavras) == vizinha)
                    && !daLegenda.Any(i => i.Inicio < f[^1].Fim + Folga && i.Fim > f[0].Inicio - Folga && string.Concat(i.Palavras) != vizinha
                        && Parecidas(chave, string.Concat(i.Palavras))));
        }

        return [.. frases.Where((_, k) => !ForaDaLegenda(k)).SelectMany(f => f)];
    }

    private static readonly HashSet<string> SujeitoComVerbo = new(StringComparer.Ordinal) { "we're", "i'm", "it's", "you're", "he's", "she's", "they're", "that's", "there's" };

    private readonly record struct PalavraLegenda(string Texto, string Chave, int Item);

    private static int Bloco(List<double> limites, double tempo)
    {
        var b = 0;
        while (b < limites.Count && tempo >= limites[b])
        {
            b++;
        }

        return b;
    }

    private static void CorrigirBloco(
        IReadOnlyList<Palavra> palavras, List<int> indices, List<PalavraLegenda> legenda, Palavra?[] saida, HashSet<string> ouvidas)
    {
        if (indices.Count == 0 || legenda.Count == 0)
        {
            return;
        }

        var chaves = indices.Select(i => string.Concat(Normalizar(palavras[i].Texto))).ToArray();
        var (n, m) = (chaves.Length, legenda.Count);

        // Maior sequência comum; entre as de mesmo tamanho, a de mais pares colados um no outro. No Derry, "meet dead. It's
        // the biggest dreams," contra "the meat that has the biggest dreams,": o "the" do Whisper casava com o 1º da legenda,
        // longe de "biggest", e a troca não era feita. Último índice: o par anterior acabou de casar.
        var valor = new int[n + 1, m + 1, 2];
        var porPar = n + m + 1;
        bool Casam(int i, int j) => chaves[i].Length > 0 && chaves[i] == legenda[j].Chave;
        int ComPar(int i, int j, int colado) => porPar + colado + valor[i + 1, j + 1, 1];
        for (var i = n - 1; i >= 0; i--)
        {
            for (var j = m - 1; j >= 0; j--)
            {
                var sem = Math.Max(valor[i + 1, j, 0], valor[i, j + 1, 0]);
                for (var colado = 0; colado < 2; colado++)
                {
                    valor[i, j, colado] = Casam(i, j) ? Math.Max(sem, ComPar(i, j, colado)) : sem;
                }
            }
        }

        // Pares que casam, em ordem; entre dois pares seguidos fica o que só um dos lados tem.
        var pares = new List<(int W, int L)>();
        for (int i = 0, j = 0, colado = 0; i < n && j < m;)
        {
            if (Casam(i, j) && valor[i, j, colado] == ComPar(i, j, colado))
            {
                pares.Add((i, j));
                i++;
                j++;
                colado = 1;
                continue;
            }

            colado = 0;
            if (valor[i + 1, j, 0] >= valor[i, j + 1, 0])
            {
                i++;
            }
            else
            {
                j++;
            }
        }

        if (pares.Count == 0)
        {
            return;
        }

        // Troca maior que TrocaMaxima: só no meio de uma legenda, com palavra que casa dos dois lados e quase o
        // mesmo número de palavras.
        bool TrocaLonga(List<int> soWhisper, List<int> soLegenda) =>
            Math.Max(soWhisper.Count, soLegenda.Count) is > TrocaMaxima and <= TrocaLongaMaxima
            && Math.Min(soWhisper.Count, soLegenda.Count) > 0 && soWhisper[0] > 0 && soWhisper[^1] < n - 1 && soLegenda[0] > 0 && soLegenda[^1] < m - 1
            && legenda[soLegenda[0] - 1].Item == legenda[soLegenda[^1] + 1].Item
            && Math.Abs(soWhisper.Count - soLegenda.Count) <= 1;

        // Começo errado de uma fala curta que a legenda tem inteira: "It's a western wood." no lugar de "The Western Wood."
        // (Derry, 1:14) virou "É uma madeira ocidental.".
        bool ComecoDaFala(List<int> soWhisper, List<int> soLegenda)
        {
            var item = legenda[soLegenda[0]].Item;
            var daLegenda = Enumerable.Range(0, m).Where(j => legenda[j].Item == item).ToList();
            var resto = daLegenda.Skip(soLegenda.Count).ToList();
            return daLegenda[0] == soLegenda[0] && soLegenda.All(j => legenda[j].Item == item) && resto.Count >= 2
                && resto.All(j => pares.Any(p => p.L == j))
                && (soWhisper[0] == 0 || FechaSentenca(palavras[indices[soWhisper[0] - 1]].Texto))
                && !soWhisper.Any(i => FechaSentenca(palavras[indices[i]].Texto))
                && soWhisper.Any(i => palavras[indices[i]].Confianca is < ConfiancaFraseInventada);
        }

        // Sujeito com verbo que o Whisper completou no começo de uma fala curta que a legenda tem inteira: "We're just settlers."
        // no lugar de "Just settlers." (Derry, 1:23) virou "Nós somos só colonos.". Em 4 episódios do Malcolm, no Derry e no
        // Mortal Kombat 2 só aparece mais uma vez, também com o resto igual ao da legenda.
        bool SujeitoAMais(int i, int l)
        {
            var sentenca = Enumerable.Range(l, m - l).TakeWhile(j => j == l || !FechaSentenca(legenda[j - 1].Texto)).ToList();
            return SujeitoComVerbo.Contains(chaves[i]) && char.IsUpper(legenda[l].Texto[0])
                && (l == 0 || legenda[l - 1].Item != legenda[l].Item || FechaSentenca(legenda[l - 1].Texto))
                && (i == 0 || FechaSentenca(palavras[indices[i - 1]].Texto)) && sentenca.Count is >= 2 and <= TrocaLongaMaxima
                && sentenca.Select((j, q) => pares.Any(p => p.L == j && p.W == i + 1 + q)).All(x => x);
        }

        // Vírgula que só o Whisper pôs no meio de palavras que a legenda escreve seguidas: "The root, he was smoking." no
        // lugar de "The root he was smoking." (Derry, 9:21) virou "A raiz, ele tava fumando.".
        for (var k = 0; k + 1 < pares.Count; k++)
        {
            var ((w, l), (wSeguinte, lSeguinte)) = (pares[k], pares[k + 1]);
            if (wSeguinte == w + 1 && lSeguinte == l + 1 && legenda[l].Item == legenda[lSeguinte].Item && char.IsLetterOrDigit(legenda[l].Texto[^1])
                && palavras[indices[w]] is var comVirgula && comVirgula.Texto.TrimEnd().EndsWith(','))
            {
                saida[indices[w]] = comVirgula with { Texto = comVirgula.Texto.TrimEnd()[..^1], Ouvida = comVirgula.Ouvida ?? comVirgula.Texto.Trim() };
            }
        }

        for (var k = 0; k <= pares.Count; k++)
        {
            var (w0, l0) = k == 0 ? (-1, -1) : pares[k - 1];
            var (w1, l1) = k == pares.Count ? (n, m) : pares[k];
            var soWhisper = Enumerable.Range(w0 + 1, w1 - w0 - 1).ToList();
            var soLegenda = Enumerable.Range(l0 + 1, l1 - l0 - 1).ToList();
            if (soWhisper.Count == 0 && soLegenda.Count is > 0 and <= TrocaMaxima)
            {
                Acrescentar(palavras, indices, legenda, saida, soLegenda, w0, l0, w1, l1, n);
            }
            else if (soLegenda.Count == 0 && soWhisper.Count == 1 && k < pares.Count && SujeitoAMais(soWhisper[0], l1))
            {
                saida[indices[soWhisper[0]]] = null;
                if (saida[indices[w1]] is { } primeira && primeira.Texto.TrimStart() is { Length: > 0 } inicio)
                {
                    saida[indices[w1]] = primeira with { Texto = " " + char.ToUpperInvariant(inicio[0]) + inicio[1..] };
                }
            }
            else if (soLegenda.Count == 0 && soWhisper.Count is > 0 and <= 2
                && soWhisper.All(i => palavras[indices[i]].Confianca is < ConfiancaInventada))
            {
                foreach (var i in soWhisper)
                {
                    saida[indices[i]] = null;
                }
            }
            else if ((soWhisper.Count is > 0 and <= TrocaMaxima && soLegenda.Count is > 0 and <= TrocaMaxima
                && (soLegenda.Count >= soWhisper.Count
                    || soWhisper.All(i => palavras[indices[i]].Confianca is < ConfiancaInventada)
                    || Parecidas(string.Concat(soWhisper.Select(i => chaves[i])), string.Concat(soLegenda.Select(j => legenda[j].Chave)))
                    || soLegenda.Any(j => NomeNaoOuvido(legenda[j], ouvidas))
                    || ComecoDaFala(soWhisper, soLegenda)))
                || TrocaLonga(soWhisper, soLegenda))
            {
                // Cada palavra do Whisper fica com a sua fatia das palavras da legenda; com menos palavras na legenda,
                // as primeiras ficam com uma cada e as que sobram saem ("want to" → "wanna", não "want wanna").
                for (var q = 0; q < soWhisper.Count; q++)
                {
                    var (de, ate) = soLegenda.Count >= soWhisper.Count
                        ? (q * soLegenda.Count / soWhisper.Count, (q + 1) * soLegenda.Count / soWhisper.Count)
                        : (q, Math.Min(q + 1, soLegenda.Count));
                    var original = palavras[indices[soWhisper[q]]];
                    saida[indices[soWhisper[q]]] = ate > de
                        ? original with
                        {
                            Texto = " " + string.Join(' ', soLegenda.Skip(de).Take(ate - de).Select(j => legenda[j].Texto)),
                            Ouvida = original.Ouvida ?? original.Texto.Trim(),
                        }
                        : null;
                }

                // A frase continua depois da troca ("Mitig, what were…"): a palavra seguinte fica com a minúscula da
                // legenda, senão a tradução lia duas frases ("Mitig, que era aquelas coisas?" no Derry).
                if (w1 < n && l1 < m && legenda[soLegenda[^1]].Texto.EndsWith(',') && char.IsLower(legenda[l1].Texto[0])
                    && saida[indices[w1]] is { } seguinte && seguinte.Texto.TrimStart() is { Length: > 0 } t && char.IsUpper(t[0]))
                {
                    saida[indices[w1]] = seguinte with { Texto = " " + char.ToLowerInvariant(t[0]) + t[1..] };
                }
            }
        }
    }

    /// <summary>
    /// Distância (s) da palavra repetida do Whisper até a palavra que a legenda continua a partir da qual a do Whisper é
    /// tida como fora de lugar. No Derry: "Hey," 3,1 s, "What" 3,8 s e "So" 2,8 s antes; as coladas ("the only") ficam.
    /// </summary>
    public const double LongeDaSeguinte = 1.5;

    /// <summary>Índice da palavra mantida mais perto de <paramref name="i"/> na direção <paramref name="passo"/> (−1 se não houver).</summary>
    private static int IndiceVizinha(Palavra?[] saida, int i, int passo)
    {
        for (var k = i + passo; k >= 0 && k < saida.Length; k += passo)
        {
            if (saida[k] is not null)
            {
                return k;
            }
        }

        return -1;
    }

    /// <summary>Palavra mantida mais perto de <paramref name="i"/> na direção <paramref name="passo"/> (nula se não houver).</summary>
    private static Palavra? Vizinha(Palavra?[] saida, int i, int passo) => IndiceVizinha(saida, i, passo) is var k and >= 0 ? saida[k] : null;

    private static string UltimaChave(string texto) => Normalizar(texto).LastOrDefault() ?? string.Empty;

    private static string PrimeiraChave(string texto) => Normalizar(texto).FirstOrDefault() ?? string.Empty;

    /// <summary>
    /// Palavras que só a legenda tem continuam a palavra anterior (da mesma legenda, sem fim de sentença na legenda depois
    /// dela: "do that" + "thing.") ou abrem a seguinte (da mesma legenda: "No" + "problem").
    /// </summary>
    private static void Acrescentar(
        IReadOnlyList<Palavra> palavras, List<int> indices, List<PalavraLegenda> legenda, Palavra?[] saida, List<int> soLegenda,
        int w0, int l0, int w1, int l1, int n)
    {
        // A palavra que a legenda acrescenta e o Whisper disse logo antes (ou logo depois, em outro bloco) não entra de
        // novo: no Derry (2026-12-12) saíam "So So what" e "to to survive".
        // Se a do Whisper ficou solta, longe (mais de LongeDaSeguinte) da palavra que a legenda continua, ela é a errada:
        // sai a dele e entra a da legenda ("Hey," 3 s antes de "what's wrong?" no Derry, com o canal central mudo).
        var iAnterior = w1 < n ? IndiceVizinha(saida, indices[w1], -1) : -1;
        var seguinteGlobal = w0 >= 0 ? Vizinha(saida, indices[w0], +1) : null;
        if (soLegenda.Count > 0 && iAnterior >= 0 && saida[iAnterior] is { } a && legenda[soLegenda[0]].Chave == UltimaChave(a.Texto)
            && (w0 < 0 || indices[w1] - 1 != indices[w0]))
        {
            if (palavras[indices[w1]].Inicio - a.Fim > LongeDaSeguinte && Normalizar(a.Texto).Length == 1)
            {
                saida[iAnterior] = null;
            }
            else
            {
                soLegenda = soLegenda.Skip(1).ToList();
            }
        }

        while (soLegenda.Count > 0 && seguinteGlobal is { } d && w0 >= 0 && legenda[soLegenda[^1]].Chave == PrimeiraChave(d.Texto)
            && (w1 >= n || indices[w0] + 1 != indices[w1]))
        {
            soLegenda = soLegenda.Take(soLegenda.Count - 1).ToList();
        }

        if (soLegenda.Count == 0)
        {
            return;
        }

        var texto = string.Join(' ', soLegenda.Select(j => legenda[j].Texto));
        var continua = w0 >= 0 && soLegenda.All(j => legenda[j].Item == legenda[l0].Item) && !".?!".Contains(legenda[l0].Texto[^1], StringComparison.Ordinal);
        if (!continua && w1 < n && soLegenda.All(j => legenda[j].Item == legenda[l1].Item))
        {
            var alvo = palavras[indices[w1]];
            var resto = alvo.Texto.Trim();
            if (resto.Length > 0 && char.IsUpper(resto[0]) && char.IsLower(legenda[l1].Texto[0]))
            {
                resto = char.ToLowerInvariant(resto[0]) + resto[1..];
            }

            saida[indices[w1]] = alvo with { Texto = " " + texto + " " + resto, Ouvida = alvo.Ouvida ?? alvo.Texto.Trim() };
        }
        else if (w0 >= 0 && soLegenda.All(j => legenda[j].Item == legenda[l0].Item) && saida[indices[w0]] is { } anterior)
        {
            // A pontuação que o Whisper (ou a legenda, por Pontuar) pôs na anterior sai se a legenda continua a frase
            // ("that." + "thing." → "that thing.", não "that. thing.").
            var antes = anterior.Texto.Trim();
            if (antes.Length > 1 && ".?!,".Contains(antes[^1], StringComparison.Ordinal) && !legenda[l0].Texto.EndsWith(antes[^1]))
            {
                antes = antes[..^1];
            }

            saida[indices[w0]] = anterior with
            {
                Texto = " " + antes + " " + texto,
                Ouvida = anterior.Ouvida ?? palavras[indices[w0]].Texto.Trim(),
            };
        }
    }

    /// <summary>
    /// Palavra da legenda com maiúscula que o Whisper não escreveu em nenhum ponto da transcrição: nome que ele não sabe
    /// escrever e trocou por palavras comuns. No Derry (2026-12-12), "Mitig, what were those things?" saiu "Let me take.
    /// What were those things?" (confiança 0,75 a 1,0), e a dublagem disse "Me deixa pegar".
    /// </summary>
    private static bool NomeNaoOuvido(PalavraLegenda p, HashSet<string> ouvidas) =>
        p.Texto.Length > 1 && char.IsUpper(p.Texto[0]) && p.Chave.Length >= 3 && !ouvidas.Contains(p.Chave);

    /// <summary>Semelhança mínima de letras para a legenda trocar mais palavras do Whisper por menos ("want to" → "wanna": 0,5).</summary>
    public const double SemelhancaTroca = 0.5;

    /// <summary>
    /// O que o Whisper ouviu e o que a legenda escreveu soam parecido (distância de edição sobre o tamanho maior): só
    /// então palavras do Whisper com confiança saem. Na música repetida do Malcolm ("your sex takes me to paradise" 5
    /// vezes), o alinhamento casava as repetições fora de ordem e duas linhas inteiras sumiam.
    /// </summary>
    private static bool Parecidas(string a, string b)
    {
        var anterior = Enumerable.Range(0, b.Length + 1).ToArray();
        for (var i = 1; i <= a.Length; i++)
        {
            var atual = new int[b.Length + 1];
            atual[0] = i;
            for (var j = 1; j <= b.Length; j++)
            {
                atual[j] = Math.Min(Math.Min(atual[j - 1] + 1, anterior[j] + 1), anterior[j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
            }

            anterior = atual;
        }

        return 1 - ((double)anterior[b.Length] / Math.Max(1, Math.Max(a.Length, b.Length))) >= SemelhancaTroca;
    }

    /// <summary>Palavras da legenda normalizadas e as juntadas de 2 e 3 seguidas ("Under growth" casa com "Undergrowth").</summary>
    private static HashSet<string> Chaves(string texto)
    {
        var t = Normalizar(texto);
        var chaves = new HashSet<string>(t, StringComparer.Ordinal);
        for (var i = 0; i + 1 < t.Length; i++)
        {
            chaves.Add(t[i] + t[i + 1]);
            if (i + 2 < t.Length)
            {
                chaves.Add(t[i] + t[i + 1] + t[i + 2]);
            }
        }

        return chaves;
    }

    private static bool Casa(string palavra, HashSet<string> chaves)
    {
        var t = Normalizar(palavra);
        return t.Any(chaves.Contains) || chaves.Contains(string.Concat(t));
    }

    private static int Contar(string texto) => texto.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;

    private static string[] Normalizar(string texto) =>
        new string(texto.ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) || c == '\'' ? c : c == '’' ? '\'' : ' ').ToArray())
            .Split(' ', StringSplitOptions.RemoveEmptyEntries);
}
