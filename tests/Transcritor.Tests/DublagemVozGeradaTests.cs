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

    [Fact]
    public void Chiado_do_fim_e_encurtado_e_a_vogal_fica()
    {
        // Vogal de 0,5 s e "s" de 0,3 s (amostras que trocam de sinal a cada passo: só agudo).
        var amostras = new short[(int)(0.8 * Taxa)];
        for (var i = 0; i < amostras.Length; i++)
        {
            amostras[i] = i < 0.5 * Taxa ? (short)(9000 * Math.Sin(2 * Math.PI * 220 * i / Taxa)) : (short)(i % 2 == 0 ? 3000 : -3000);
        }

        var wav = VozGerada.Escrever(amostras, Taxa);
        Assert.Equal(0.5 + VozGerada.ChiadoFinalMaximo, VozGerada.Ler(VozGerada.EncurtarChiadoFinal(wav)).Amostras.Length / (double)Taxa, 0.02);

        var curto = VozGerada.Escrever(amostras.AsSpan(0, (int)(0.6 * Taxa)), Taxa);
        Assert.Same(curto, VozGerada.EncurtarChiadoFinal(curto));
        var vogal = VozGerada.Escrever(amostras.AsSpan(0, (int)(0.5 * Taxa)), Taxa);
        Assert.Same(vogal, VozGerada.EncurtarChiadoFinal(vogal));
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

    [Theory]
    [InlineData(23.85, 24.05, 23.6, 24.3)] // "How?": a janela da transcrição caía no silêncio; cresce 0,25 s de cada lado
    [InlineData(0.1, 0.5, 0, 0.75)] // não passa do começo da mídia
    [InlineData(10, 12, 10, 12)] // fala longa: a janela é a dela
    public void Volume_da_fala_curta_e_medido_numa_janela_maior(double inicio, double fim, double de, double ate)
    {
        var (a, b) = Dublador.JanelaNivel(inicio, fim);

        Assert.Equal(de, a, 3);
        Assert.Equal(ate, b, 3);
    }

    [Fact]
    public void Apara_o_silencio_das_pontas_e_deixa_a_margem()
    {
        var aparado = VozGerada.Aparar(Wav(0.2, 1.5, 0.19));

        Assert.Equal(1.5 + (2 * VozGerada.Margem), TrilhaVoz.Duracao(aparado), 2);
    }

    [Theory]
    [InlineData(0.1, "E eu destruí uns tanques.", true)] // Superman, 0:31: saía "Se eu destruir"
    [InlineData(0.1, "Se eu destruir.", false)]
    [InlineData(0.1, "Está tudo registrado.", false)]
    [InlineData(0.02, "E eu destruí uns tanques.", false)]
    [InlineData(0.3, "E eu destruí uns tanques.", false)] // longo demais para chiado
    public void Chiado_colado_na_vogal_sai(double chiado, string texto, bool sai)
    {
        var agudo = new short[(int)(chiado * Taxa)];
        for (var i = 0; i < agudo.Length; i++)
        {
            agudo[i] = (short)(2000 * Math.Sin(2 * Math.PI * 0.3 * i));
        }

        var wav = Juntar(VozGerada.Escrever(agudo, Taxa), Wav(0, 1, 0));

        Assert.Equal(sai ? 1 : chiado + 1, TrilhaVoz.Duracao(VozGerada.Aparar(wav, texto)), 2);
    }

    [Theory]
    [InlineData(0.07, 0.06, "A Floresta Ocidental.", true)] // "A... a Floresta" (Derry, 1:15)
    [InlineData(0.07, 0.06, "A torre caiu.", false)] // o buraco é do "t"
    [InlineData(0.3, 0.06, "A Floresta Ocidental.", false)]
    public void Vogal_dita_duas_vezes_sai(double vogal, double buraco, string texto, bool sai)
    {
        var wav = Juntar(Wav(0, vogal, buraco), Wav(0, 1, 0));

        Assert.Equal(sai ? 1 : vogal + buraco + 1, TrilhaVoz.Duracao(VozGerada.Aparar(wav, texto)), 2);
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

    [Theory]
    [InlineData(0.08, 0.02, 0.1, "Não é seguro.", true)] // ruído baixo, pausa e a voz
    [InlineData(0.08, 0.02, 0.1, "Está tudo bem.", false)] // o chiado pode ser do "s" de "Está"
    [InlineData(0.08, 0.02, 0.03, "Não é seguro.", false)] // pausa curta: fechamento de consoante
    [InlineData(0.3, 0.02, 0.1, "Não é seguro.", false)] // longo demais para ruído
    [InlineData(0.12, 0.2, 0.1, "É, não é seguro.", false)] // forte e grave: é palavra
    public void Ruido_solto_antes_da_voz_sai(double ruido, double volume, double pausa, string texto, bool sai)
    {
        var wav = Juntar(Wav(0, ruido, pausa, volume), Wav(0, 1, 0));

        Assert.Equal(sai ? 1 + VozGerada.Margem : ruido + pausa + 1, TrilhaVoz.Duracao(VozGerada.Aparar(wav, texto)), 2);
        Assert.Equal(ruido + pausa + 1, TrilhaVoz.Duracao(VozGerada.Aparar(wav)), 2); // sem o texto, não mexe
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
    [Fact]
    public void A_pausa_da_boca_abre_na_pausa_da_voz_no_mesmo_ponto_da_fala()
    {
        // Malcolm, 1:29: "But hey" (0,3 s), 0,4 s de boca parada e "everything about me is different." (1,5 s). Voz
        // "Mas, ei," (0,3 s), pausa de 0,08 s e "tudo em mim mudou." (1 s): a pausa da voz fica a 23% da fala e a da boca
        // a 17%.
        var voz = Juntar(Wav(0, 0.3, 0.08), Wav(0, 1.0, 0));

        var comPausa = VozGerada.ComPausa(voz, 1.8, 0.3, 0.4);

        Assert.NotNull(comPausa);
        var (amostras, taxa) = VozGerada.Amostras(comPausa);

        // Voltam a falar juntas: a boca em 0,3 + 0,4 = 0,7 s; a voz parava de 0,3 a 0,38 s e ganha 0,32 s de silêncio.
        Assert.Equal(1.70, amostras.Length / (double)taxa, 2);
        var meio = amostras.AsSpan((int)(0.31 * taxa), (int)(0.38 * taxa)).ToArray();
        Assert.All(meio, a => Assert.Equal(0, a));
        Assert.NotEqual(0, amostras[(int)(0.71 * taxa)]);
    }

    [Fact]
    public void A_pausa_de_mas_ei_entra_mesmo_com_o_portugues_mais_longo_no_comeco()
    {
        // Medido na voz gerada da v19 do Malcolm: a pausa depois de "Mas, ei," fica a 37% da voz (0,56–0,71 s de 1,61 s)
        // e a de "But hey" a 14% da boca (0,22 s de 1,54 s de boca falando; pausa de 0,48 s).
        var voz = Juntar(Wav(0, 0.46, 0.15), Wav(0, 0.84, 0));

        Assert.NotNull(VozGerada.ComPausa(voz, 1.54, 0.22, 0.48));
    }

    [Fact]
    public void O_silencio_inserido_nao_passa_da_pausa_da_boca()
    {
        // Malcolm, 0:35: a voz chega à pausa bem antes da boca (2,46 s de boca antes da respiração de 0,3 s); a voz parava
        // de 1,2 a 1,28 s. Antes entrava 1,48 s de silêncio; agora no máximo os 0,3 s da pausa.
        var voz = Juntar(Wav(0, 1.2, 0.08), Wav(0, 2.0, 0));

        var comPausa = VozGerada.ComPausa(voz, 4.0, 2.46, 0.3);

        Assert.NotNull(comPausa);
        var (amostras, taxa) = VozGerada.Amostras(comPausa);
        Assert.Equal(3.58, amostras.Length / (double)taxa, 2);
    }

    [Theory]
    [InlineData("Mas, ei, tudo em mim mudou.", true)]
    [InlineData("Você vai colocar a mão dentro da mamãe e tirar esse bebê.", false)]
    [InlineData("Sério?!", false)]
    [InlineData("Não. Eu fico.", true)]
    public void A_pausa_so_entra_com_pontuacao_no_meio_da_traducao(string texto, bool esperado) =>
        Assert.Equal(esperado, Dublador.TemPontuacaoNoMeio(texto));

    [Fact]
    public void Sem_pausa_perto_do_ponto_da_boca_a_voz_fica_como_esta()
    {
        // Pausa da voz no fim (75% da fala) e a da boca no começo (17%).
        var voz = Juntar(Wav(0, 1.0, 0.08), Wav(0, 0.3, 0));

        Assert.Null(VozGerada.ComPausa(voz, 1.8, 0.3, 0.4));
    }

    [Fact]
    public void A_sala_tem_o_impulso_direto_e_a_cauda_16_dB_abaixo()
    {
        var (amostras, taxa) = VozGerada.Amostras(Sala.Resposta(Taxa));

        Assert.Equal(0.6, amostras.Length / (double)taxa, 2);
        Assert.Equal(32767, amostras[0]);
        Assert.All(amostras.AsSpan(1, (int)(Sala.Atraso * taxa) - 1).ToArray(), a => Assert.Equal(0, a));
        var cauda = amostras.Skip(1).Sum(a => (double)a * a) / (32767.0 * 32767.0);
        Assert.Equal(-16, 10 * Math.Log10(cauda), 0);
        var fim = amostras.Skip((int)(0.5 * taxa)).Max(a => Math.Abs((int)a));
        Assert.True(fim < 30, $"a cauda ainda soa no fim: {fim}");
    }

    [Fact]
    public void Sala_mais_forte_e_mais_longa_segue_as_opcoes()
    {
        var (amostras, taxa) = VozGerada.Amostras(Sala.Resposta(Taxa, 0.40, -13));

        var cauda = amostras.Skip(1).Sum(a => (double)a * a) / (32767.0 * 32767.0);
        Assert.Equal(-13, 10 * Math.Log10(cauda), 0);
        Assert.Throws<ArgumentOutOfRangeException>(() => Sala.Resposta(Taxa, 0));
    }

    [Fact]
    public void A_cauda_da_sala_tem_menos_agudo_que_medio()
    {
        // Ruído branco puro (autocorrelação ~0 entre amostras vizinhas) deixava o agudo da cauda no nível do médio
        // ("chiado" na v24); com o passa-baixas as vizinhas se parecem.
        const int taxa = 24000;
        var (amostras, _) = VozGerada.Amostras(Sala.Resposta(taxa));
        var cauda = amostras.Skip((int)(Sala.Atraso * taxa) + 1).Take(taxa / 10).Select(a => (double)a).ToArray();

        var vizinhas = cauda.Zip(cauda.Skip(1), (a, b) => a * b).Sum() / cauda.Sum(a => a * a);
        Assert.InRange(vizinhas, 0.2, 0.9);
    }

    [Fact]
    public void A_sala_com_reflexoes_tem_as_paredes_perto()
    {
        const int taxa = 24000;
        var (sem, _) = VozGerada.Amostras(Sala.Resposta(taxa));
        var (com, _) = VozGerada.Amostras(Sala.Resposta(taxa, reflexoes: true));

        foreach (var (atraso, db) in Sala.Reflexoes)
        {
            var k = (int)(atraso * taxa);
            Assert.Equal(Math.Pow(10, db / 20) * 32767, com[k] - sem[k], 2.0); // a mesma cauda, mais o impulso da parede
        }
    }

    [Fact]
    public void Ganho_so_no_trecho_com_rampa()
    {
        const int taxa = 1000;
        var wav = VozGerada.Escrever(Enumerable.Repeat((short)1000, 3 * taxa).ToArray(), taxa);

        var (a, _) = VozGerada.Amostras(VozGerada.GanhoNosTrechos(wav, [(1.0, 2.0, -6.0)]));

        Assert.Equal(1000, a[500]);
        Assert.Equal(501, a[1500], 2.0); // −6 dB no meio
        Assert.Equal(1000, a[2500]);
        Assert.InRange(a[1010], 600, 1000); // na rampa
    }
}
