using System.Globalization;
using System.Numerics;

namespace Transcritor.Dublagem;

/// <summary>
/// Iguala o timbre da voz dublada ao da voz original do filme: compara o espectro médio das falas nas duas, por bandas
/// até 3 kHz (o áudio original da lib fica em 8 kHz), e monta a equalização do ffmpeg. No Malcolm S01E01 (10 min, voz
/// separada pelo Demucs nas duas), a voz do OmniVoice tinha 3,9 dB a mais de 60 a 150 Hz e 3,6 dB a menos de 1 a 3 kHz
/// que a original, e o usuário ouviu como "falando no microfone, não natural".
/// </summary>
internal static class Timbre
{
    /// <summary>Bandas comparadas (Hz).</summary>
    internal static readonly (double De, double Ate)[] Bandas = [(60, 150), (150, 300), (300, 1000), (1000, 3000)];

    /// <summary>Maior correção por banda (dB).</summary>
    internal const double CorrecaoMaxima = 6;

    /// <summary>Quadro abaixo do 95º percentil menos isto (dB) não conta como fala.</summary>
    internal const double FaixaFala = 30;

    /// <summary>
    /// Energia relativa de cada banda (dB, em relação à soma das bandas) nos quadros falados dos trechos. Nulo sem
    /// quadros.
    /// </summary>
    internal static double[]? Espectro(short[] amostras, int taxa, IEnumerable<(double Inicio, double Fim)> trechos)
    {
        var tamanho = taxa <= 8000 ? 256 : taxa <= 16000 ? 512 : 1024;
        var quadros = new List<int>();
        foreach (var (inicio, fim) in trechos)
        {
            for (var i = (int)(Math.Max(0, inicio) * taxa); i + tamanho <= Math.Min(amostras.Length, (int)(fim * taxa)); i += tamanho)
            {
                quadros.Add(i);
            }
        }

        if (quadros.Count == 0)
        {
            return null;
        }

        var energias = quadros.Select(i => Energia(amostras, i, tamanho)).ToArray();
        var ordenadas = energias.Order().ToArray();
        var limiar = ordenadas[(int)(0.95 * (ordenadas.Length - 1))] * Math.Pow(10, -FaixaFala / 10);
        var janela = Enumerable.Range(0, tamanho).Select(k => 0.5 - (0.5 * Math.Cos(2 * Math.PI * k / tamanho))).ToArray();
        var soma = new double[Bandas.Length];
        var buffer = new Complex[tamanho];
        for (var q = 0; q < quadros.Count; q++)
        {
            if (energias[q] <= limiar || energias[q] <= 0)
            {
                continue;
            }

            for (var k = 0; k < tamanho; k++)
            {
                buffer[k] = new Complex(amostras[quadros[q] + k] * janela[k], 0);
            }

            Fft(buffer);
            var porBanda = new double[Bandas.Length];
            for (var k = 1; k < tamanho / 2; k++)
            {
                var f = k * (double)taxa / tamanho;
                for (var b = 0; b < Bandas.Length; b++)
                {
                    if (f >= Bandas[b].De && f < Bandas[b].Ate)
                    {
                        porBanda[b] += buffer[k].Magnitude * buffer[k].Magnitude;
                    }
                }
            }

            // Cada quadro pesa igual (sem o volume): conta a forma do espectro, não os gritos.
            var total = porBanda.Sum();
            for (var b = 0; total > 0 && b < Bandas.Length; b++)
            {
                soma[b] += porBanda[b] / total;
            }
        }

        var geral = soma.Sum();
        return geral <= 0 ? null : soma.Select(s => 10 * Math.Log10(Math.Max(s / geral, 1e-9))).ToArray();
    }

    /// <summary>
    /// Ganho de cada banda (dB) para a dublada ficar com o espectro da original, limitado a ±<see cref="CorrecaoMaxima"/>
    /// e acertado para não mudar a energia total da voz (de novo limitado, então nos extremos a energia muda um pouco).
    /// </summary>
    internal static double[] Correcao(double[] original, double[] dublada)
    {
        var ganhos = original.Zip(dublada, (o, d) => Math.Clamp(o - d, -CorrecaoMaxima, CorrecaoMaxima)).ToArray();
        var energia = ganhos.Select((g, b) => Math.Pow(10, (dublada[b] + g) / 10)).Sum();
        var ajuste = -10 * Math.Log10(energia);
        return [.. ganhos.Select(g => Math.Round(Math.Clamp(g + ajuste, -CorrecaoMaxima, CorrecaoMaxima), 1))];
    }

    /// <summary>
    /// Filtro <c>firequalizer</c> do ffmpeg com o ganho de cada banda constante dentro dela (com pontos só nos centros, a
    /// interpolação dava à banda de 1 a 3 kHz bem menos que o calculado) e voltando a 0 acima de 3 kHz.
    /// </summary>
    internal static string Filtro(double[] ganhos)
    {
        static string N(double v) => v.ToString("0.#", CultureInfo.InvariantCulture);
        var pontos = new List<(double F, double G)>();
        for (var b = 0; b < Bandas.Length; b++)
        {
            pontos.Add((b == 0 ? 0 : Bandas[b].De, ganhos[b]));
            pontos.Add((Bandas[b].Ate - 1, ganhos[b]));
        }

        pontos.Add((5000, 0));
        return "firequalizer=gain_entry='" + string.Join(';', pontos.Select(p => $"entry({N(p.F)},{N(p.G)})")) + "'";
    }

    private static double Energia(short[] amostras, int inicio, int tamanho)
    {
        double s = 0;
        for (var k = 0; k < tamanho; k++)
        {
            s += (double)amostras[inicio + k] * amostras[inicio + k];
        }

        return s / tamanho;
    }

    /// <summary>FFT radix-2 no lugar (tamanho potência de 2).</summary>
    private static void Fft(Complex[] x)
    {
        var n = x.Length;
        for (int i = 1, j = 0; i < n; i++)
        {
            var bit = n >> 1;
            for (; (j & bit) != 0; bit >>= 1)
            {
                j ^= bit;
            }

            j ^= bit;
            if (i < j)
            {
                (x[i], x[j]) = (x[j], x[i]);
            }
        }

        for (var len = 2; len <= n; len <<= 1)
        {
            var w = Complex.FromPolarCoordinates(1, -2 * Math.PI / len);
            for (var i = 0; i < n; i += len)
            {
                var wk = Complex.One;
                for (var k = 0; k < len / 2; k++)
                {
                    var u = x[i + k];
                    var v = x[i + k + (len / 2)] * wk;
                    x[i + k] = u + v;
                    x[i + k + (len / 2)] = u - v;
                    wk *= w;
                }
            }
        }
    }
}
