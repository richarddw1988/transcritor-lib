using Transcritor.Dublagem;

namespace Transcritor.Tests;

public class DetectorRisadaTests
{
    /// <summary>O mesmo sinal de exportar.py: tom de 220 Hz pulsando a 4 Hz + ruído de um gerador congruencial.</summary>
    private static float[] SinalConferencia()
    {
        var n = (int)(DetectorRisada.Janela * DetectorRisada.Taxa);
        var x = new float[n];
        long s = 12345;
        for (var i = 0; i < n; i++)
        {
            s = ((1103515245 * s) + 12345) % (1L << 31);
            var t = i / (double)DetectorRisada.Taxa;
            x[i] = (float)((0.3 * Math.Sin(2 * Math.PI * 220 * t) * (0.5 + (0.5 * Math.Sin(2 * Math.PI * 4 * t)))) + (0.05 * ((s / (double)(1L << 31)) - 0.5)));
        }

        return x;
    }

    [Fact]
    public void Da_o_mesmo_logit_que_a_rede_em_pytorch()
    {
        // Logits impressos por scripts/treino/risada/exportar.py para os pesos embutidos (v4 e v5).
        Assert.Equal(2, DetectorRisada.Padrao.Redes);
        Assert.Equal(-8.69590, DetectorRisada.Padrao.Logit(SinalConferencia(), 0), 2);
        Assert.Equal(-10.86346, DetectorRisada.Padrao.Logit(SinalConferencia(), 1), 2);
    }

    [Fact]
    public void Le_o_limiar_dos_pesos_embutidos()
    {
        Assert.Equal(0.7, DetectorRisada.Padrao.Limiar, 3); // v4 e v5 concordando (docs/treino.md, seção 4b)
    }

    [Fact]
    public void Probabilidade_de_trecho_curto_e_longo_fica_entre_0_e_1()
    {
        var voz = new short[48000 * 4];
        var r = new Random(1);
        for (var i = 0; i < voz.Length; i++)
        {
            voz[i] = (short)r.Next(-3000, 3000);
        }

        Assert.InRange(DetectorRisada.Padrao.Probabilidade(voz, 48000, 1.0, 1.4), 0, 1);
        Assert.InRange(DetectorRisada.Padrao.Probabilidade(voz, 48000, 0.5, 3.5), 0, 1);
    }

    [Fact]
    public void Reamostrar_mantem_um_tom_abaixo_do_corte()
    {
        var x = new short[44100];
        for (var i = 0; i < x.Length; i++)
        {
            x[i] = (short)(10000 * Math.Sin(2 * Math.PI * 440 * i / 44100.0));
        }

        var y = DetectorRisada.Reamostrar(x, 44100, 16000);
        Assert.InRange(y.Length, 15999, 16000);
        var rms = Math.Sqrt(y.Skip(1000).Take(14000).Average(v => v * (double)v));
        Assert.Equal(10000 / 32768.0 / Math.Sqrt(2), rms, 2);
    }
}
