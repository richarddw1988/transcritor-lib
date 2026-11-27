using Transcritor.Core.Modelos;
using Transcritor.Dublagem;

namespace Transcritor.Tests;

public sealed class DublagemBocaTests
{
    /// <summary>Envelope de 10 s: −60 dB de fundo e −20 dB nos trechos de voz dados (segundos).</summary>
    private static BocaOriginal Envelope(params (double De, double Ate)[] voz)
    {
        var db = new float[1000];
        for (var q = 0; q < db.Length; q++)
        {
            var t = q / 100.0;
            db[q] = voz.Any(v => t >= v.De && t < v.Ate) ? -20 : -60;
        }

        return new BocaOriginal(db);
    }

    [Fact]
    public void Comeco_e_fim_vao_para_onde_a_voz_esta()
    {
        // O Whisper marcou 2,0–4,0 s; a voz está em 2,12–3,9 s.
        var (inicio, fim) = Envelope((2.12, 3.9)).Ajustar(2.0, 4.0, 0, 10);

        Assert.Equal(2.12, inicio, 2);
        Assert.Equal(3.9, fim, 2);
    }

    [Fact]
    public void Nao_passa_da_fala_vizinha_nem_muda_sem_voz_por_perto()
    {
        Assert.Equal((2.05, 3.9), Envelope((1.9, 3.9)).Ajustar(2.0, 4.0, 2.05, 10)); // a anterior terminou em 2,05
        Assert.Equal((2.0, 4.0), Envelope().Ajustar(2.0, 4.0, 0, 10)); // sem voz: fica o do Whisper
    }

    [Fact]
    public void Acha_a_pausa_da_boca_no_meio_da_fala_e_corta_nas_palavras_dela()
    {
        // Voz 1,0–2,5 e 2,9–4,5: pausa de 0,4 s no meio. As palavras do Whisper se esticam sobre a pausa.
        var boca = Envelope((1.0, 2.5), (2.9, 4.5));
        var pausas = boca.Pausas(1.0, 4.5, 0.3);
        var palavras = new List<Palavra>
        {
            new("I", 1.0, 1.5, 0.9), new("went", 1.5, 2.0, 0.9), new("home", 2.0, 2.7, 0.9),
            new("and", 2.7, 3.3, 0.9), new("slept", 3.3, 4.5, 0.9),
        };

        var (inicio, fim) = Assert.Single(pausas);
        Assert.Equal(2.5, inicio, 2);
        Assert.Equal(2.9, fim, 2);
        Assert.Equal([(0, 2), (3, 4)], DivisaoFrase.NasPausas(palavras, pausas));
    }

    [Fact]
    public void Pausa_curta_ou_perto_da_ponta_nao_divide()
    {
        Assert.Empty(Envelope((1.0, 2.5), (2.7, 4.5)).Pausas(1.0, 4.5, 0.3)); // 0,2 s
        Assert.Empty(Envelope((1.0, 1.4), (1.8, 4.5)).Pausas(1.0, 4.5, 0.3)); // sobraria 0,4 s antes da pausa
    }
}
