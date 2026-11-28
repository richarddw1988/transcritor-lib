using System.Buffers.Binary;
using Transcritor.Dublagem;

namespace Transcritor.Tests;

public sealed class DublagemVozGeradaTests
{
    private const int Taxa = 24000;

    /// <summary>WAV 16 bits mono: silêncio, tom de 220 Hz com a amplitude dada, silêncio.</summary>
    private static byte[] Wav(double antes, double som, double depois, double amplitude = 0.3)
    {
        var n = (int)((antes + som + depois) * Taxa);
        var c = new byte[44 + (n * 2)];
        "RIFF"u8.CopyTo(c);
        BinaryPrimitives.WriteInt32LittleEndian(c.AsSpan(4), 36 + (n * 2));
        "WAVEfmt "u8.CopyTo(c.AsSpan(8));
        BinaryPrimitives.WriteInt32LittleEndian(c.AsSpan(16), 16);
        BinaryPrimitives.WriteUInt16LittleEndian(c.AsSpan(20), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(c.AsSpan(22), 1);
        BinaryPrimitives.WriteInt32LittleEndian(c.AsSpan(24), Taxa);
        BinaryPrimitives.WriteInt32LittleEndian(c.AsSpan(28), Taxa * 2);
        BinaryPrimitives.WriteUInt16LittleEndian(c.AsSpan(32), 2);
        BinaryPrimitives.WriteUInt16LittleEndian(c.AsSpan(34), 16);
        "data"u8.CopyTo(c.AsSpan(36));
        BinaryPrimitives.WriteInt32LittleEndian(c.AsSpan(40), n * 2);
        for (var i = 0; i < n; i++)
        {
            var t = i / (double)Taxa;
            var v = t >= antes && t < antes + som ? amplitude * Math.Sin(2 * Math.PI * 220 * t) : 0;
            BinaryPrimitives.WriteInt16LittleEndian(c.AsSpan(44 + (i * 2)), (short)(v * 32767));
        }

        return c;
    }

    /// <summary>Junta os WAVs (mesmo formato) num só.</summary>
    private static byte[] Juntar(params byte[][] wavs)
    {
        var dados = wavs.SelectMany(w => w.Skip(44)).ToArray();
        var c = new byte[44 + dados.Length];
        wavs[0].AsSpan(0, 44).CopyTo(c);
        BinaryPrimitives.WriteInt32LittleEndian(c.AsSpan(4), 36 + dados.Length);
        BinaryPrimitives.WriteInt32LittleEndian(c.AsSpan(40), dados.Length);
        dados.CopyTo(c, 44);
        return c;
    }

    [Fact]
    public void Audio_vazio_ou_curto_demais_para_o_texto_nao_e_fala()
    {
        Assert.True(VozGerada.SemFala(Wav(0, 0, 0), "Minha vida é")); // 0 amostras, como o gerador devolveu no Malcolm
        Assert.True(VozGerada.SemFala(Wav(0, 0.06, 0), "Minha vida é")); // 10 letras em 0,06 s
        Assert.True(VozGerada.SemFala(Wav(0.1, 0.07, 0.1), "Minha vida é")); // 0,27 s de arquivo, só 0,07 s de som
        Assert.True(VozGerada.SemFala(Wav(0, 1.4, 0, 0.001), "Minha vida é")); // 1,4 s a −63 dBFS: duração de fala, sem voz
        Assert.False(VozGerada.SemFala(Wav(0, 0.9, 0), "Minha vida é"));
        Assert.False(VozGerada.SemFala(Wav(0, 0.2, 0), "Oi."));
    }

    [Fact]
    public void Pausa_longa_no_meio_da_voz_gerada_e_encurtada()
    {
        // 1 s de voz, 0,6 s de pausa (depois de um ponto), 1 s de voz: a pausa fica com 0,15 s.
        var comPausa = Juntar(Wav(0, 1, 0.6), Wav(0, 1, 0));

        Assert.Equal(2.15, TrilhaVoz.Duracao(VozGerada.EncurtarPausas(comPausa, 0.15)), 2);
        Assert.Same(comPausa, VozGerada.EncurtarPausas(comPausa, 0)); // desligado
        var curta = Juntar(Wav(0, 1, 0.12), Wav(0, 1, 0));
        Assert.Same(curta, VozGerada.EncurtarPausas(curta, 0.15)); // pausa que cabe fica como está
    }

    [Fact]
    public void Fala_fora_do_canal_central_usa_o_nivel_da_mistura()
    {
        // No centro: −20, −22, −21 e −40 dB (a 4ª é a TV da cena); na mistura, 3 dB acima nas três primeiras e −24 na 4ª.
        var niveis = Dublador.NivelComMistura([-20, -22, -21, -40], [-17, -19, -18, -24]);

        Assert.Equal([-20, -22, -21, -27], niveis.Select(n => n!.Value));
    }

    [Fact]
    public void Apara_o_silencio_das_pontas_e_deixa_a_margem()
    {
        var aparado = VozGerada.Aparar(Wav(0.2, 1.5, 0.19));

        Assert.Equal(1.5 + (2 * VozGerada.Margem), TrilhaVoz.Duracao(aparado), 2);
    }

    [Fact]
    public void Ataque_e_o_tempo_ate_a_voz_ser_ouvida()
    {
        Assert.Equal(0.12, VozGerada.Ataque(Wav(0.12, 1, 0)), 2);
        Assert.Equal(0, VozGerada.Ataque(Wav(0, 1, 0)), 2);
    }

    [Fact]
    public void Parte_audivel_nao_conta_o_comeco_e_o_fim_quase_mudos()
    {
        var (ataque, cauda) = VozGerada.Bordas(Wav(0.12, 1, 0.2));

        Assert.Equal(0.12, ataque, 2);
        Assert.Equal(0.2, cauda, 2);
        Assert.Equal(1, VozGerada.DuracaoAudivel(Wav(0.12, 1, 0.2)), 2);
    }

    [Fact]
    public void Sem_voz_nao_apara()
    {
        var silencio = Wav(1, 0, 0);

        Assert.Same(silencio, VozGerada.Aparar(silencio));
    }

    [Fact]
    public void Nivel_ignora_as_pausas_e_o_ganho_muda_o_nivel()
    {
        var curta = VozGerada.Nivel(Wav(0, 1, 0))!.Value;
        var comPausa = VozGerada.Nivel(Wav(0.4, 1, 0.4))!.Value;
        var maisAlta = VozGerada.Nivel(VozGerada.Ganho(Wav(0, 1, 0), 6))!.Value;

        Assert.Equal(20 * Math.Log10(0.3 / Math.Sqrt(2)), curta, 0.2);
        Assert.Equal(curta, comPausa, 0.2);
        Assert.Equal(curta + 6, maisAlta, 0.2);
    }

    [Fact]
    public void Ganho_nao_deixa_o_pico_passar_de_menos_1_dBFS()
    {
        var alto = VozGerada.Ganho(Wav(0, 1, 0, 0.5), 20);

        Assert.InRange(VozGerada.Nivel(alto)!.Value, -4.1, -3.9); // seno com pico 0,89: −1 dBFS de pico, −4 dB de média
    }

    [Theory]
    [InlineData(-20.0, -26.0, 6.0)] // original 6 dB acima da mediana: dublada sobe 6 dB
    [InlineData(-40.0, -26.0, -9.0)] // sussurro 20 dB abaixo: desce só até o limite de 9 dB
    [InlineData(-30.0, -20.0, -10.0)] // dublada já alta (-20 contra mediana -26): desce até 4 dB abaixo da mediana, como a original
    public void Ganho_segue_a_intensidade_da_original(double original, double dublada, double esperado) =>
        Assert.Equal(esperado, VozGerada.GanhoIntensidade(original, -26, dublada, -26, 9), 3);

    [Theory]
    [InlineData(-20.0, -26.0, 2.4)] // original 6 dB acima da mediana: com proporção 0,4, a dublada sobe 2,4 dB
    [InlineData(-36.0, -26.0, -4.0)] // 10 dB abaixo: desce 4 dB
    [InlineData(-30.0, -20.0, -7.6)] // dublada já alta: desce até 1,6 dB abaixo da mediana
    public void Ganho_segue_so_parte_da_variacao_como_a_dublagem_profissional(double original, double dublada, double esperado) =>
        Assert.Equal(esperado, VozGerada.GanhoIntensidade(original, -26, dublada, -26, 9, 0.4), 3);
    [Theory]
    // Malcolm, v15: voz dublada (mono) a −27 dB e voz original a −37,6 dB por canal (medidas do mesmo jeito): a trilha
    // desce 7,6 dB (a voz mono perde 3 dB em cada canal ao entrar na mistura estéreo).
    [InlineData(-37.6, -27.0, -7.6)]
    [InlineData(-20.0, -40.0, 6.0)] // voz original bem mais alta: sobe só até 6 dB
    public void A_voz_dublada_vai_para_o_volume_da_voz_original(double original, double dublada, double esperado) =>
        Assert.Equal(esperado, VozGerada.GanhoVolumeVoz(original, dublada));

    [Fact]
    public void A_voz_pode_ficar_acima_da_original() =>
        Assert.Equal(-3.6, VozGerada.GanhoVolumeVoz(-37.6, -27.0, 4));

    [Fact]
    public void Sem_um_dos_niveis_o_volume_da_voz_fica() =>
        Assert.Null(VozGerada.GanhoVolumeVoz(null, -27));

    [Fact]
    public void O_nivel_nos_trechos_conta_so_os_quadros_dentro_deles()
    {
        // 1 s de silêncio e 1 s de tom a 0,3 (−13,5 dBFS de média): a parte começa em 10 s da mídia e o trecho cobre o tom.
        var (amostras, taxa) = VozGerada.Amostras(Wav(1, 1, 0));
        var quadros = new List<double>();
        VozGerada.QuadrosNosTrechos(amostras, taxa, 10, [(11.0, 12.0)], quadros);

        Assert.Equal(50, quadros.Count);
        Assert.InRange(VozGerada.NivelDosQuadros(quadros)!.Value, -14, -13);
    }
}
