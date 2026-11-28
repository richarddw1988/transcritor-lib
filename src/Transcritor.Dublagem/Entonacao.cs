namespace Transcritor.Dublagem;

/// <summary>
/// Tom de cada fala e o deslocamento para a dublada seguir a entonação da original. No Malcolm S01E01 (10 min), o tom
/// de cada fala em relação ao normal do personagem, na dublagem profissional, acompanha o do ator original (correlação
/// 0,72, inclinação 0,62); na voz gerada, nenhuma (−0,06), e a variação entre falas era 2,0 semitons contra 4,9 no
/// original: o usuário ouvia "vozes sem expressão".
/// </summary>
internal static class Entonacao
{
    /// <summary>Taxa em que o tom é medido (Hz); o áudio de outra taxa é reduzido a ela pela média de amostras.</summary>
    internal const int Taxa = 8000;

    /// <summary>
    /// Tom mediano (semitons acima de 1 Hz) dos quadros vozeados de <paramref name="amostras"/>, por autocorrelação em
    /// quadros de 40 ms a cada 10 ms (70 a 450 Hz); nulo com menos de 10 quadros vozeados.
    /// </summary>
    internal static double? Tom(ReadOnlySpan<short> amostras, int taxa)
    {
        var passo = Math.Max(1, (int)Math.Round(taxa / (double)Taxa));
        var x = new double[amostras.Length / passo];
        for (var i = 0; i < x.Length; i++)
        {
            double s = 0;
            for (var k = 0; k < passo; k++)
            {
                s += amostras[(i * passo) + k];
            }

            x[i] = s / passo / 32768;
        }

        var sr = taxa / (double)passo;
        var quadro = (int)(0.04 * sr);
        var salto = (int)(0.01 * sr);
        var (menor, maior) = ((int)(sr / 450), (int)(sr / 70));
        var tons = new List<double>();
        for (var i = 0; i + quadro <= x.Length; i += salto)
        {
            var media = 0.0;
            for (var k = 0; k < quadro; k++)
            {
                media += x[i + k];
            }

            media /= quadro;
            double ac0 = 0;
            for (var k = 0; k < quadro; k++)
            {
                ac0 += (x[i + k] - media) * (x[i + k] - media);
            }

            if (ac0 / quadro < 1e-5)
            {
                continue;
            }

            var (melhor, lag) = (double.MinValue, 0);
            for (var l = menor; l < Math.Min(maior, quadro); l++)
            {
                double ac = 0;
                for (var k = 0; k + l < quadro; k++)
                {
                    ac += (x[i + k] - media) * (x[i + k + l] - media);
                }

                if (ac > melhor)
                {
                    (melhor, lag) = (ac, l);
                }
            }

            if (lag > 0 && melhor / ac0 > 0.5)
            {
                tons.Add(12 * Math.Log2(sr / lag));
            }
        }

        if (tons.Count < 10)
        {
            return null;
        }

        tons.Sort();
        return tons[tons.Count / 2];
    }

    /// <summary>
    /// Deslocamento (semitons) de cada fala dublada: o tom dela em relação ao normal do personagem vira
    /// <paramref name="proporcao"/> do tom da original em relação ao normal dele, limitado a ±<paramref name="maximo"/>.
    /// Menos de 0,5 semitom fica 0 (não vale mexer no áudio). Nulo onde falta tom em uma das duas.
    /// </summary>
    /// <param name="originais">Tom de cada fala original.</param>
    /// <param name="dubladas">Tom de cada fala dublada.</param>
    /// <param name="personagens">Personagem de cada fala (o mesmo para todas, sem personagens).</param>
    /// <param name="proporcao">Fração do tom relativo da original que a dublada segue.</param>
    /// <param name="maximo">Maior deslocamento (semitons).</param>
    internal static double?[] Deslocamentos(
        IReadOnlyList<double?> originais, IReadOnlyList<double?> dubladas, IReadOnlyList<int> personagens, double proporcao, double maximo)
    {
        var n = originais.Count;
        var saida = new double?[n];
        foreach (var grupo in Enumerable.Range(0, n).GroupBy(i => personagens[i]))
        {
            var validas = grupo.Where(i => originais[i] is not null && dubladas[i] is not null).ToList();
            if (validas.Count < 3)
            {
                continue;
            }

            var normalOriginal = Mediana(validas.Select(i => originais[i]!.Value));
            var normalDublada = Mediana(validas.Select(i => dubladas[i]!.Value));
            foreach (var i in validas)
            {
                var alvo = proporcao * (originais[i]!.Value - normalOriginal);
                var d = Math.Clamp(alvo - (dubladas[i]!.Value - normalDublada), -maximo, maximo);
                saida[i] = Math.Abs(d) < 0.5 ? 0 : Math.Round(d, 2);
            }
        }

        return saida;
    }

    private static double Mediana(IEnumerable<double> valores)
    {
        var v = valores.Order().ToList();
        return v.Count % 2 == 1 ? v[v.Count / 2] : (v[(v.Count / 2) - 1] + v[v.Count / 2]) / 2;
    }
}
