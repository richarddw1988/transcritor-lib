using Transcritor.Dublagem;

namespace Transcritor.Tests;

public sealed class DublagemTimbreTests
{
    /// <summary>Soma de senos (frequência, amplitude) com <paramref name="segundos"/> de duração.</summary>
    private static short[] Senos(int taxa, double segundos, params (double F, double A)[] senos) =>
        [.. Enumerable.Range(0, (int)(taxa * segundos)).Select(i => (short)senos.Sum(s => s.A * Math.Sin(2 * Math.PI * s.F * i / taxa)))];

    [Fact]
    public void Espectro_mostra_onde_esta_a_energia_nas_duas_taxas()
    {
        // O mesmo som a 8 kHz (original da lib) e a 24 kHz (voz gerada): as bandas batem.
        var original = Timbre.Espectro(Senos(8000, 2, (100, 3000), (2000, 3000)), 8000, [(0, 2)])!;
        var dublada = Timbre.Espectro(Senos(24000, 2, (100, 3000), (2000, 3000)), 24000, [(0, 2)])!;

        Assert.Equal(Timbre.Bandas.Length, original.Length);
        Assert.InRange(original[0], -3.5, -2.5); // metade da energia em 60–150 Hz
        Assert.InRange(original[3], -3.5, -2.5); // e metade em 1–3 kHz
        Assert.InRange(dublada[0] - original[0], -0.5, 0.5);
        Assert.InRange(dublada[3] - original[3], -0.5, 0.5);

        Assert.Null(Timbre.Espectro(new short[100], 8000, [(0, 0.01)])); // sem quadro inteiro
    }

    [Fact]
    public void Correcao_tira_o_grave_a_mais_e_devolve_a_presenca_sem_mudar_o_volume()
    {
        // Como no Malcolm: a dublada com 4 dB a mais no grave e 3,5 dB a menos de 1 a 3 kHz que a original.
        double[] original = [-12, -6.2, -3.6, -7.5];
        double[] dublada = [-8, -5.4, -4.6, -11];

        var ganhos = Timbre.Correcao(original, dublada);

        Assert.True(ganhos[0] < -3);
        Assert.True(ganhos[3] > 2.5);
        var energia = ganhos.Select((g, b) => Math.Pow(10, (dublada[b] + g) / 10)).Sum();
        Assert.Equal(1, energia, 1);
        Assert.All(Timbre.Correcao([-30, -1, -1, -1], [-1, -30, -1, -1]), g => Assert.InRange(g, -Timbre.CorrecaoMaxima, Timbre.CorrecaoMaxima));
    }

    [Fact]
    public void Filtro_do_ffmpeg_tem_o_ganho_constante_em_cada_banda()
    {
        var filtro = Timbre.Filtro([-4.2, -1, 0.3, 3.1]);

        Assert.Equal(
            "firequalizer=gain_entry='entry(0,-4.2);entry(149,-4.2);entry(150,-1);entry(299,-1);entry(300,0.3);entry(999,0.3);entry(1000,3.1);entry(2999,3.1);entry(5000,0)'",
            filtro);
    }
}
