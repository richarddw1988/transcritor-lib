using Transcritor.Dublagem;

namespace Transcritor.Tests;

public sealed class DublagemSussurroTests
{
    /// <summary>Vogal sintética: pulsos a 120 Hz por duas ressonâncias (formantes de "a", 700 e 1200 Hz).</summary>
    private static short[] Vogal(int taxa, double segundos)
    {
        var x = new double[(int)(taxa * segundos)];
        for (var i = 0; i < x.Length; i += taxa / 120)
        {
            x[i] = 1;
        }

        foreach (var f in new[] { 700.0, 1200.0 })
        {
            var raio = Math.Exp(-Math.PI * 90 / taxa);
            double a1 = 2 * raio * Math.Cos(2 * Math.PI * f / taxa), a2 = -raio * raio;
            for (var i = 0; i < x.Length; i++)
            {
                x[i] += (i > 0 ? a1 * x[i - 1] : 0) + (i > 1 ? a2 * x[i - 2] : 0);
            }
        }

        var pico = x.Max(Math.Abs);
        return [.. x.Select(v => (short)(v / pico * 12000))];
    }

    private static double Energia(short[] x, int taxa, double hz)
    {
        // média por quadros: no ruído, um espectro só da fala inteira varia demais de uma frequência para a outra
        var n = taxa / 20;
        double total = 0;
        for (var i = 0; i + n <= x.Length; i += n)
        {
            double c = 0, s = 0;
            for (var k = 0; k < n; k++)
            {
                var f = 2 * Math.PI * hz * k / taxa;
                var w = 0.5 - (0.5 * Math.Cos(2 * Math.PI * k / n));
                c += x[i + k] * w * Math.Cos(f);
                s += x[i + k] * w * Math.Sin(f);
            }

            total += (c * c) + (s * s);
        }

        return 10 * Math.Log10(total);
    }

    [Fact]
    public void Sussurro_tira_o_tom_e_mantem_as_formantes()
    {
        var normal = Vogal(24000, 2);

        var sussurro = Sussurro.Converter(normal, 24000);

        Assert.InRange(sussurro.Length / (double)normal.Length, 0.88, 0.92); // compensa o sussurro gerado, que sai mais longo
        Assert.True(Entonacao.FracaoComTom(normal, 24000) > 0.9);
        Assert.True(Entonacao.FracaoComTom(sussurro, 24000) < 0.2);
        Assert.True(Energia(sussurro, 24000, 700) > Energia(sussurro, 24000, 2500) + 10);
        Assert.True(Energia(sussurro, 24000, 1200) > Energia(sussurro, 24000, 2500) + 10);
        Assert.Equal(sussurro, Sussurro.Converter(normal, 24000)); // o cache das vozes usa a referência na chave
    }

    [Fact]
    public void Referencia_completa_e_a_sussurrada_uma_pausa_e_a_interpretacao_no_mesmo_nivel()
    {
        var sussurrada = Sussurro.DaVoz(VozGerada.Escrever(Vogal(24000, 2), 24000));
        var (a, _) = VozGerada.Amostras(sussurrada);
        var alta = VozGerada.Escrever([.. Vogal(12000, 1).Select(v => (short)(v * 2))], 12000); // outra taxa e mais alta

        var (completa, taxa) = VozGerada.Amostras(Sussurro.ComInterpretacao(sussurrada, alta));

        Assert.Equal(24000, taxa);
        Assert.Equal(a.Length + 6000 + 24000, completa.Length);
        Assert.Equal(a, completa[..a.Length]);
        Assert.All(completa[a.Length..(a.Length + 6000)], v => Assert.Equal(0, v));
        Assert.Equal(Rms(a), Rms(completa[(a.Length + 6000)..]), 0.02 * Rms(a));
    }

    [Fact]
    public void Referencia_com_mais_ar_mantem_o_nivel_e_levanta_o_agudo()
    {
        var sussurrada = Sussurro.DaVoz(VozGerada.Escrever(Vogal(24000, 2), 24000));
        var (a, _) = VozGerada.Amostras(sussurrada);

        var (ar, _) = VozGerada.Amostras(Sussurro.ComMaisAr(sussurrada));

        Assert.Equal(Rms(a), Rms(ar), 0.02 * Rms(a));
        Assert.True(Energia(ar, 24000, 3000) - Energia(ar, 24000, 700) > Energia(a, 24000, 3000) - Energia(a, 24000, 700) + 1);
    }

    private static double Rms(short[] x) => Math.Sqrt(x.Average(v => (double)v * v));

    [Fact]
    public void Silencio_continua_silencio() => Assert.All(Sussurro.Converter(new short[24000], 24000), v => Assert.Equal(0, v));
}
