namespace Transcritor.Dublagem;

/// <summary>
/// Medidas de uma risada para escolher, entre as geradas, a mais parecida com a do ator: duração ativa (quadros a até
/// 20 dB do pico), número de "ha" (rajadas de energia) e parte com tom (quadros ativos com período claro na
/// autocorrelação). No Malcolm E01 (2026-12-02, 9 risadas) escolher a semente por elas, e não pelo timbre (ECAPA, que na
/// risada fica entre −0,14 e 0,22, sem sentido), baixou a distância média à risada do ator de 1,53 para 0,92; a risada
/// "cantada" (69–80% com tom contra 26–34% no original) foi a queixa da escuta.
/// </summary>
internal static class Risada
{
    /// <summary>Medida de uma risada: duração ativa (s), rajadas e parte dos quadros ativos com tom (0..1).</summary>
    internal sealed record Medida(double Duracao, int Ha, double TomParte);

    /// <summary>Gerações por risada (sementes 0..n−1) entre as quais se escolhe.</summary>
    internal const int Sementes = 8;

    /// <summary>Menor duração (s) pedida ao gerador: abaixo disso ele não ri.</summary>
    internal const double DuracaoMinima = 0.4;

    /// <summary>Medidas em quadros de 40 ms a cada 10 ms (tom de 70 a 500 Hz).</summary>
    internal static Medida? Medir(ReadOnlySpan<short> x, int taxa)
    {
        var h = Math.Max(1, taxa / 100);
        var fr = Math.Max(2, (int)(0.04 * taxa));
        int lo = taxa / 500, hi = taxa / 70;
        var db = new List<double>();
        var tom = new List<bool>();
        var q = new double[fr];
        for (var i = 0; i + fr < x.Length; i += h)
        {
            double soma = 0, media = 0;
            for (var n = 0; n < fr; n++)
            {
                q[n] = x[i + n] / 32768.0;
                soma += q[n] * q[n];
                media += q[n];
            }

            db.Add(20 * Math.Log10(Math.Sqrt(soma / fr) + 1e-9));
            media /= fr;
            double energia = 0;
            for (var n = 0; n < fr; n++)
            {
                q[n] -= media;
                energia += q[n] * q[n];
            }

            if (energia / fr < 1e-7)
            {
                tom.Add(false);
                continue;
            }

            double melhor = double.MinValue;
            for (var k = lo; k < Math.Min(hi, fr); k++)
            {
                double s = 0;
                for (var n = 0; n + k < fr; n++)
                {
                    s += q[n] * q[n + k];
                }

                melhor = Math.Max(melhor, s);
            }

            tom.Add(melhor / energia > 0.5);
        }

        if (db.Count == 0)
        {
            return null;
        }

        var topo = db.Max();
        int ativos = 0, comTom = 0;
        for (var i = 0; i < db.Count; i++)
        {
            if (db[i] > topo - 20)
            {
                ativos++;
                comTom += tom[i] ? 1 : 0;
            }
        }

        // "ha": a média de 5 quadros passa de 10 dB abaixo do pico e volta a cair 16 dB abaixo dele antes da próxima.
        var ha = 0;
        var embaixo = true;
        for (var i = 0; i < db.Count; i++)
        {
            int a = Math.Max(0, i - 2), b = Math.Min(db.Count - 1, i + 2);
            var v = 0.0;
            for (var k = a; k <= b; k++)
            {
                v += db[k];
            }

            v /= b - a + 1;
            if (embaixo && v > topo - 10)
            {
                ha++;
                embaixo = false;
            }
            else if (!embaixo && v < topo - 16)
            {
                embaixo = true;
            }
        }

        return new Medida(ativos * 0.01, ha, ativos == 0 ? 0 : comTom / (double)ativos);
    }

    /// <summary>Distância de uma risada gerada à do ator: erro relativo da duração e dos "ha" mais o erro da parte com tom.</summary>
    internal static double Distancia(Medida gerada, Medida original) =>
        (Math.Abs(gerada.Duracao - original.Duracao) / Math.Max(original.Duracao, 0.2))
        + (Math.Abs(gerada.Ha - original.Ha) / (double)Math.Max(original.Ha, 1))
        + Math.Abs(gerada.TomParte - original.TomParte);
}
