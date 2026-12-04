using Transcritor.Dublagem;

namespace Transcritor.Tests;

public class RisadaTests
{
    /// <summary>
    /// "Ha" de 0,12 s separados por 0,1 s de silêncio: com tom (150 Hz e harmônicos) ou soprados (ruído), começando em
    /// <paramref name="antes"/> segundos.
    /// </summary>
    internal static short[] Has(int quantos, bool comTom, int taxa = 24000, double antes = 0.05, int semente = 1)
    {
        var r = new Random(semente);
        var x = new short[(int)((antes + (quantos * 0.22) + 0.1) * taxa)];
        for (var h = 0; h < quantos; h++)
        {
            var a = (int)((antes + (h * 0.22)) * taxa);
            for (var i = 0; i < 0.12 * taxa; i++)
            {
                var t = i / (double)taxa;
                var v = comTom
                    ? (Math.Sin(2 * Math.PI * 150 * t) + (0.5 * Math.Sin(2 * Math.PI * 300 * t)) + (0.3 * Math.Sin(2 * Math.PI * 450 * t))) / 1.8
                    : (r.NextDouble() * 2) - 1;
                x[a + i] = (short)(8000 * v);
            }
        }

        return x;
    }

    [Fact]
    public void Conta_os_ha_e_a_parte_com_tom()
    {
        var soprada = Risada.Medir(Has(3, comTom: false), 24000)!;
        var cantada = Risada.Medir(Has(3, comTom: true), 24000)!;

        Assert.Equal(3, soprada.Ha);
        Assert.Equal(3, cantada.Ha);
        Assert.InRange(soprada.TomParte, 0, 0.2);
        Assert.InRange(cantada.TomParte, 0.8, 1);
        Assert.InRange(soprada.Duracao, 0.3, 0.5); // 3 × 0,12 s ativos, mais as bordas das janelas
    }

    [Fact]
    public void A_mais_parecida_com_a_do_ator_tem_distancia_menor()
    {
        var ator = new Risada.Medida(0.74, 4, 0.34);

        // Os números das duas candidatas da risada de 1:22 do Malcolm (2026-12-02): a escolhida e a do timbre.
        Assert.True(Risada.Distancia(new Risada.Medida(0.28, 3, 0.36), ator) < Risada.Distancia(new Risada.Medida(0.46, 2, 0.80), ator));
        Assert.Equal(0, Risada.Distancia(ator, ator));
    }

    [Fact]
    public void Risadas_do_Malcolm_fora_das_falas_viram_candidatas()
    {
        // Nível (dB) da voz original separada do Malcolm S01E01 a cada 0,1 s (medido), de 80,3 a 84,0 s e de 97,3 a
        // 100,8 s; o resto, silêncio. As falas dubladas: "Maybe watch our video a few more times." (80,54–82,49),
        // "My life is fantastic now." (97,51–99,37) e "You wanna know how I did it?" (100,67–101,49). A legenda SDH marca
        // [chuckles] nas duas: risadas em 82,6–83,2 e 99,6–100,1.
        double[] a = [-71, -55, -35, -37, -39, -61, -46, -34, -41, -38, -41, -39, -37, -42, -51, -43, -43, -46, -43, -44, -40, -45, -42, -43,
            -39, -49, -43, -54, -52, -58, -67, -80, -82, -86, -88, -89, -92];
        double[] b = [-70, -39, -30, -31, -31, -33, -53, -72, -84, -73, -34, -45, -34, -37, -45, -32, -45, -52, -47, -50, -65, -78, -83, -54,
            -41, -59, -52, -55, -65, -74, -76, -76, -67, -37, -35];
        const int taxa = 16000;
        const double inicio = 79.0;
        var voz = new short[23 * taxa];
        void Por(double de, double[] niveis)
        {
            for (var k = 0; k < niveis.Length; k++)
            {
                var amplitude = Math.Pow(10, niveis[k] / 20) * 32767 * Math.Sqrt(2);
                var i0 = (int)Math.Round((de + (k * 0.1) - inicio) * taxa);
                for (var i = i0; i < i0 + (taxa / 10); i++)
                {
                    voz[i] = (short)Math.Round(amplitude * Math.Sin(2 * Math.PI * 200 * i / taxa));
                }
            }
        }

        Por(80.3, a);
        Por(97.3, b);
        (double, double)[] falas = [(80.54, 82.49), (97.51, 99.37), (100.67, 101.49)];

        var sons = Dublador.SonsDeVoz(voz, taxa, inicio, falas, falas, []);

        Assert.Equal(2, sons.Count);
        Assert.InRange(sons[0].Inicio, 82.55, 82.65);
        Assert.InRange(sons[0].Fim, 83.15, 83.25);
        Assert.InRange(sons[1].Inicio, 99.55, 99.65);
        Assert.InRange(sons[1].Fim, 100.05, 100.15);
        Assert.Empty(Dublador.SonsDeVoz(voz, taxa, inicio, falas, falas, [(82.0, 84.0), (99.4, 100.6)])); // canto da legenda fica

        // Só as que o detector diz que são risada, com o som e o nível de cada uma.
        var risadas = Dublador.RisadasNaParte(new DetectorFalso(t => t < 90 ? 0.9 : 0.2), voz, taxa, inicio, falas, falas, []);
        var r = Assert.Single(risadas);
        Assert.InRange(r.Inicio, 82.55, 82.65);
        Assert.Equal(0.9, r.Probabilidade);
        Assert.InRange(TrilhaVoz.Duracao(r.Wav), 0.55, 0.7);
        Assert.NotNull(r.Nivel);
    }

    /// <summary>Detector que responde pelo começo do trecho (segundos na parte + 79).</summary>
    internal sealed class DetectorFalso(Func<double, double> probabilidade, double limiar = 0.5) : IDetectorRisada
    {
        public double Limiar => limiar;

        public double Probabilidade(ReadOnlySpan<short> voz, int taxa, double inicio, double fim) => probabilidade(inicio + 79);
    }
}
