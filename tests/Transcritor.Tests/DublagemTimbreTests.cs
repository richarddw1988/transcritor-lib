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
        Assert.True(double.IsNaN(original[4]) && double.IsNaN(original[5])); // acima de 4 kHz, a 8 kHz não se mede
        Assert.False(double.IsNaN(dublada[5]));

        Assert.Null(Timbre.Espectro(new short[100], 8000, [(0, 0.01)])); // sem quadro inteiro
    }

    /// <summary>WAV 16 bits com as amostras já intercaladas por canal.</summary>
    private static byte[] Wav(int taxa, int canais, short[] intercaladas)
    {
        var dados = intercaladas.Length * 2;
        var c = new byte[44 + dados];
        "RIFF"u8.CopyTo(c);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(c.AsSpan(4), 36 + dados);
        "WAVEfmt "u8.CopyTo(c.AsSpan(8));
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(c.AsSpan(16), 16);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(c.AsSpan(20), 1);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(c.AsSpan(22), (ushort)canais);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(c.AsSpan(24), taxa);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(c.AsSpan(28), taxa * canais * 2);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(c.AsSpan(32), (ushort)(canais * 2));
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(c.AsSpan(34), 16);
        "data"u8.CopyTo(c.AsSpan(36));
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(c.AsSpan(40), dados);
        Buffer.BlockCopy(intercaladas, 0, c, 44, dados);
        return c;
    }

    [Fact]
    public void Voz_original_e_a_mistura_menos_o_fundo()
    {
        // Voz (2 kHz) + música (100 Hz) nos dois canais; o fundo separado é só a música: sobra a voz.
        var voz = Senos(44100, 1, (2000, 3000));
        var musica = Senos(44100, 1, (100, 6000));
        var mistura = Wav(44100, 2, [.. voz.Zip(musica).SelectMany(p => new[] { (short)(p.First + p.Second), (short)(p.First + p.Second) })]);
        var fundo = Wav(44100, 2, [.. musica.SelectMany(m => new[] { m, m })]);

        var (amostras, taxa) = Timbre.Diferenca(mistura, fundo);

        Assert.Equal(44100, taxa);
        Assert.Equal(voz, amostras);
        var espectro = Timbre.Espectro(amostras, taxa, [(0, 1)])!;
        Assert.True(espectro[3] > -0.5); // quase toda a energia em 1–3 kHz
        Assert.Empty(Timbre.Diferenca(mistura, Wav(22050, 2, [0, 0])).Amostras); // taxa diferente: não compara
    }

    [Fact]
    public void Media_dos_espectros_e_pelas_proporcoes_de_energia()
    {
        var media = Timbre.Media([[-3.0103, -3.0103, -90, -90, double.NaN, double.NaN], [-90, -90, -3.0103, -3.0103, double.NaN, double.NaN]])!;

        Assert.All(media.Take(4), v => Assert.InRange(v, -6.1, -5.9)); // um quarto em cada banda
        Assert.True(double.IsNaN(media[5]));
        Assert.Null(Timbre.Media([]));
    }

    [Fact]
    public void Correcao_tira_o_grave_a_mais_e_devolve_a_presenca_sem_mudar_o_volume()
    {
        // Como no Malcolm: a dublada com 4 dB a mais no grave e 3,5 dB a menos de 1 a 3 kHz que a original.
        double[] original = [-12, -6.2, -3.6, -7.5, double.NaN, double.NaN];
        double[] dublada = [-8, -5.4, -4.6, -11, -14, -20];

        var ganhos = Timbre.Correcao(original, dublada);

        Assert.True(ganhos[0] < -3);
        Assert.True(ganhos[3] > 2.5);
        Assert.Equal(0, ganhos[4]); // a original (8 kHz) não mede acima de 4 kHz: sem correção
        Assert.Equal(0, ganhos[5]);
        var total = dublada.Take(4).Sum(d => Math.Pow(10, d / 10));
        var energia = ganhos.Take(4).Select((g, b) => Math.Pow(10, (dublada[b] + g) / 10)).Sum();
        Assert.Equal(1, energia / total, 1);
        Assert.All(
            Timbre.Correcao([-30, -1, -1, -1, -10, -10], [-1, -30, -1, -1, -5, -15]),
            g => Assert.InRange(g, -Timbre.CorrecaoMaxima, Timbre.CorrecaoMaxima));
    }

    [Fact]
    public void Filtro_do_ffmpeg_tem_o_ganho_constante_em_cada_banda()
    {
        var filtro = Timbre.Filtro([-4.2, -1, 0.3, 3.1, -2.5, -4]);

        Assert.Equal(
            "firequalizer=gain_entry='entry(0,-4.2);entry(149,-4.2);entry(150,-1);entry(299,-1);entry(300,0.3);entry(999,0.3);" +
            "entry(1000,3.1);entry(2999,3.1);entry(3000,-2.5);entry(5999,-2.5);entry(6000,-4);entry(9999,-4);entry(12000,0)'",
            filtro);
    }

    [Fact]
    public void PorPersonagem_corrige_so_o_que_difere_do_filme()
    {
        // Personagem 0 como a Kelly: a dublada com 10 dB a menos de grave; o 1 bate com a original; o 2 tem só 3 s de fala.
        double[] atriz = [-6, -8, -4, -6, -12, -18];
        double[] kelly = [-16, -18, -4, -6, -6, -18];
        double[] igual = [-10, -8, -4, -6, -10, -14];
        double[]?[] originais = [atriz, atriz, igual, igual, igual, igual, igual, igual, atriz];
        double[]?[] dubladas = [kelly, kelly, igual, igual, igual, igual, igual, igual, kelly];
        double[] duracoes = [3, 3, 4, 4, 4, 4, 4, 4, 3];
        int[] rotulos = [0, 0, 1, 1, 1, 1, 1, 1, 2];

        var ganhos = Timbre.PorPersonagem(originais, dubladas, duracoes, rotulos);

        Assert.Equal(2, ganhos.Count);
        Assert.True(ganhos[0][0] > 6 && ganhos[0][1] > 6); // grave de volta
        Assert.True(ganhos[0][4] < -3); // agudo a mais tirado
        Assert.True(ganhos[1][0] < 0 && ganhos[1][4] > 0); // o 1 desfaz a parte da Kelly que a equalização do filme leva a todos
        Assert.All(ganhos.Values, g => Assert.Equal(0, g[5])); // acima de 6 kHz fica com o filme
        Assert.All(ganhos.Values, g => Assert.InRange(Math.Abs(g[2]) + Math.Abs(g[3]), 0, 0.5)); // o meio é a referência
    }
}
