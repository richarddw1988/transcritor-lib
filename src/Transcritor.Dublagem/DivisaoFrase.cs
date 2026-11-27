using Transcritor.Core.Modelos;

namespace Transcritor.Dublagem;

/// <summary>
/// Onde cortar uma frase longa para a dublagem acompanhar o original por partes: só depois de pontuação (vírgula,
/// ponto e vírgula, dois-pontos, fim de oração) ou numa pausa de <see cref="PausaMinima"/> ou mais entre palavras.
/// Sem isso a voz dublada segue o próprio ritmo do começo ao fim da frase, e numa frase de 12 s chega a ficar mais de
/// 1 s adiantada ou atrasada no meio (medido no 1º minuto do curso: a 1ª frase terminou 1,4 s antes do original).
/// </summary>
internal static class DivisaoFrase
{
    /// <summary>Pausa entre palavras que já serve de corte, mesmo sem pontuação (segundos).</summary>
    internal const double PausaMinima = 0.3;

    /// <summary>Menor parte aceitável (segundos): menos que isso a voz fica picada.</summary>
    internal const double ParteMinima = 1.5;

    /// <summary>
    /// Partes da frase, como intervalos de índices de palavras (inclusive). Corta no primeiro ponto possível depois de
    /// <paramref name="alvo"/> segundos, desde que sobre pelo menos <see cref="ParteMinima"/>. Uma parte só = não divide.
    /// </summary>
    internal static IReadOnlyList<(int De, int Ate)> Partes(IReadOnlyList<Palavra> palavras, double alvo)
    {
        var partes = new List<(int, int)>();
        if (palavras.Count == 0)
        {
            return partes;
        }

        var inicio = 0;
        for (var i = 0; i < palavras.Count - 1; i++)
        {
            var duracao = palavras[i].Fim - palavras[inicio].Inicio;
            var resto = palavras[^1].Fim - palavras[i + 1].Inicio;
            if (duracao >= alvo && resto >= ParteMinima && Corte(palavras[i], palavras[i + 1]))
            {
                partes.Add((inicio, i));
                inicio = i + 1;
            }
        }

        partes.Add((inicio, palavras.Count - 1));
        return partes;
    }

    /// <summary>
    /// Partes cortadas onde a boca para (pausas achadas na energia do áudio): cada pausa corta entre as duas palavras
    /// cuja fronteira está mais perto do meio dela (até 0,5 s). Uma parte só = não divide.
    /// </summary>
    internal static IReadOnlyList<(int De, int Ate)> NasPausas(IReadOnlyList<Palavra> palavras, IReadOnlyList<(double Inicio, double Fim)> pausas)
    {
        var cortes = new SortedSet<int>();
        foreach (var (inicio, fim) in pausas)
        {
            var meio = (inicio + fim) / 2;
            var melhor = -1;
            var distancia = 0.5;
            for (var i = 0; i + 1 < palavras.Count; i++)
            {
                var d = Math.Abs(((palavras[i].Fim + palavras[i + 1].Inicio) / 2) - meio);
                if (d <= distancia)
                {
                    (melhor, distancia) = (i, d);
                }
            }

            if (melhor >= 0)
            {
                cortes.Add(melhor);
            }
        }

        var partes = new List<(int, int)>();
        var de = 0;
        foreach (var c in cortes)
        {
            partes.Add((de, c));
            de = c + 1;
        }

        if (palavras.Count > 0)
        {
            partes.Add((de, palavras.Count - 1));
        }

        return partes;
    }

    private static bool Corte(Palavra palavra, Palavra seguinte) =>
        palavra.Texto.TrimEnd().EndsWith(',') || palavra.Texto.TrimEnd().EndsWith(';') || palavra.Texto.TrimEnd().EndsWith(':')
        || palavra.Texto.TrimEnd().EndsWith('.') || palavra.Texto.TrimEnd().EndsWith('?') || palavra.Texto.TrimEnd().EndsWith('!')
        || seguinte.Inicio - palavra.Fim >= PausaMinima;

    /// <summary>As partes usam as mesmas palavras da tradução, na mesma ordem (o modelo só cortou, não reescreveu).</summary>
    internal static bool MesmasPalavras(string traducao, IReadOnlyList<string> partes) =>
        partes.All(p => !string.IsNullOrWhiteSpace(p))
        && RevisaoTraducao.Palavras(traducao).SequenceEqual(partes.SelectMany(RevisaoTraducao.Palavras));
}
