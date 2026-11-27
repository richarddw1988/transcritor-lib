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
    public const int Versao = 4;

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

            var daLegenda = new HashSet<string>(Normalizar(texto), StringComparer.Ordinal);
            var dentro = palavras.Where(p => (p.Inicio + p.Fim) / 2 >= item.Inicio - 0.15 && (p.Inicio + p.Fim) / 2 <= item.Fim + 0.15).ToList();
            var casam = dentro.Where(p => Normalizar(p.Texto).Any(daLegenda.Contains)).ToList();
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
        var daLegenda = new HashSet<string>(Normalizar(lacuna.Texto), StringComparer.Ordinal);
        var naLegenda = doWhisper.Count(p => Normalizar(p.Texto).Any(daLegenda.Contains));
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

    private static int Contar(string texto) => texto.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;

    private static string[] Normalizar(string texto) =>
        new string(texto.ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) || c == '\'' ? c : ' ').ToArray())
            .Split(' ', StringSplitOptions.RemoveEmptyEntries);
}
