using Transcritor.Core.Contratos;
using Transcritor.Dublagem;

namespace Transcritor.Tests;

public sealed class DublagemCurvaAtorTests
{
    [Fact]
    public void Quadros_de_40_ms_tem_o_tom_onde_ha_voz_e_nulo_no_silencio()
    {
        // 0,4 s de 200 Hz, 0,4 s de silêncio e 0,4 s de 200 Hz, a 8 kHz.
        const int taxa = 8000;
        var voz = Enumerable.Range(0, 3200).Select(i => (short)(8000 * Math.Sin(2 * Math.PI * 200 * i / taxa)));
        short[] amostras = [.. voz, .. new short[3200], .. voz];

        var q = Entonacao.Quadros(amostras, taxa);

        Assert.Equal(30, q.TomSemitons.Count);
        Assert.Equal(30, q.NivelDb.Count);
        Assert.All(q.TomSemitons.Skip(2).Take(6), t => Assert.InRange(t!.Value, (12 * Math.Log2(200)) - 0.5, (12 * Math.Log2(200)) + 0.5));
        Assert.All(q.TomSemitons.Skip(12).Take(6), t => Assert.Null(t));
        Assert.True(q.NivelDb[5] > q.NivelDb[15] + 40);
    }

    [Fact]
    public void Pausa_do_ator_vai_para_o_limite_de_palavra_do_texto_traduzido()
    {
        // O ator pausa (4 quadros) com 45% das letras faladas: no texto, o limite mais perto é depois de "talvez" (14 de
        // 30 letras); "sei," tem vírgula, mas fica longe. Mesmo resultado do pausas_no_pt (gerar_com_juiz.py).
        double[] progresso = [.. Enumerable.Range(0, 10).Select(i => i / 20.0), .. Enumerable.Repeat(0.45, 4), .. Enumerable.Range(0, 10).Select(i => 0.5 + (i / 20.0))];
        bool[] pausa = [.. Enumerable.Repeat(false, 10), .. Enumerable.Repeat(true, 4), .. Enumerable.Repeat(false, 10)];

        var nova = CurvaAtor.PausasNoTexto(progresso, pausa, "Eu não sei, talvez amanhã a gente veja");

        Assert.Equal("000000000111100000000000", string.Concat(nova.Select(p => p ? '1' : '0')));
    }

    [Fact]
    public void Hesitacao_nao_cai_logo_depois_de_palavra_que_pede_a_seguinte()
    {
        // Superman, 1:12 (dub76): o ator hesita antes de "stuff" (88% das letras); no texto, o limite mais perto fica depois
        // de "outras" (44 de 50 letras) e a voz dizia "umas outras... coisas". "e" e "umas" também pedem a seguinte: a pausa
        // vai para depois de "aviões" (33 de 50), antes do grupo "e umas outras coisas".
        double[] progresso = [.. Enumerable.Range(0, 44).Select(i => (i + 1) / 50.0), .. Enumerable.Repeat(0.88, 4), .. Enumerable.Range(1, 6).Select(i => 0.88 + (i * 0.02))];
        bool[] pausa = [.. Enumerable.Repeat(false, 44), .. Enumerable.Repeat(true, 4), .. Enumerable.Repeat(false, 6)];

        var nova = CurvaAtor.PausasNoTexto(progresso, pausa, "E eu destruí uns tanques e tal, uns aviões e umas outras coisas.");

        Assert.Equal(33, nova.ToList().IndexOf(true));
        Assert.Equal(4, nova.Count(p => p));
    }

    [Fact]
    public void Pausa_feita_na_pontuacao_do_original_so_vai_para_pontuacao_do_texto()
    {
        // Superman, 4:43 (dub75): o ator para depois de "history," (32 de 41 letras). Sem pontuação perto no texto, a pausa ia
        // para antes de "história" e a voz partia a palavra ("his... tória").
        const string original = "Destroyed, along with all of my history, my parents.";
        double[] progresso = [.. Enumerable.Range(0, 20).Select(i => (i + 1) * 0.78 / 20), .. Enumerable.Repeat(0.78, 4), .. Enumerable.Range(1, 6).Select(i => 0.78 + (i * 0.22 / 6))];
        bool[] pausa = [.. Enumerable.Repeat(false, 20), .. Enumerable.Repeat(true, 4), .. Enumerable.Repeat(false, 6)];

        Assert.Contains(true, CurvaAtor.PausasNoTexto(progresso, pausa, "Destruído. Junto com toda minha história."));
        Assert.DoesNotContain(true, CurvaAtor.PausasNoTexto(progresso, pausa, "Destruído. Junto com toda minha história.", original));

        // Com vírgula perto no texto, a pausa vai para ela.
        var comVirgula = CurvaAtor.PausasNoTexto(progresso, pausa, "Destruído, junto com toda a minha história, meus pais.", original);
        Assert.Contains(true, comVirgula);
    }

    [Fact]
    public void Curva_para_o_texto_tira_o_progresso_e_sem_pausa_fica_como_esta()
    {
        var ator = new CurvaAtuacao([1, 2, 3], [0, -1, 0], [0.2, 0.5, 0.8], [false, false, false]);

        var c = CurvaAtor.ParaTexto(ator, "Olá, tudo bem");

        Assert.Empty(c.Progresso);
        Assert.Equal(ator.Pausa, c.Pausa);
        Assert.Equal(ator.Tom, c.Tom);
    }

    [Fact]
    public void Qualidade_separa_voz_limpa_de_voz_com_ar()
    {
        const int taxa = 8000;
        var rng = new Random(7);
        short[] Voz(double ruido) =>
        [
            .. Enumerable.Range(0, taxa).Select(i => (short)Math.Clamp(
                (6000 * Math.Sin(2 * Math.PI * 180 * i / taxa)) + (ruido * 6000 * ((rng.NextDouble() * 2) - 1)), -32768, 32767)),
        ];
        static double Mediana(IEnumerable<double?> v) => v.OfType<double>().Order().ElementAt(v.OfType<double>().Count() / 2);

        var limpa = Entonacao.Qualidade(Voz(0), taxa);
        var comAr = Entonacao.Qualidade(Voz(0.5), taxa);

        Assert.Equal(25, limpa.Hnr.Length);
        Assert.True(Mediana(limpa.Hnr) > Mediana(comAr.Hnr) + 5, $"HNR limpa {Mediana(limpa.Hnr)} × com ar {Mediana(comAr.Hnr)}");
        Assert.True(Mediana(comAr.Incl) > Mediana(limpa.Incl) + 10, "o ruído põe energia nos agudos");
        Assert.Null(Entonacao.Qualidade(new short[taxa], taxa).Hnr[10]); // silêncio: sem medida
    }

    [Fact]
    public void Qualidade_vai_relativa_ao_normal_e_some_sem_normal()
    {
        var curva = new CurvaAtuacao([0, 0], [0, 0], [], [false, false]);
        var q = new QualidadeVoz([-10, null], [12, 8], [0.1, 0.4]);

        var c = CurvaAtor.ComQualidade(curva, q, (-12, 10, null));

        Assert.Equal([2, null], c.Esforco!);
        Assert.Equal([2, -2], c.Hnr!);
        Assert.Equal([null, null], c.Tremor!);
    }

    [Fact]
    public void Volume_medio_acompanha_a_fala_e_ignora_o_silencio_das_pontas()
    {
        const int taxa = 8000;
        short[] Voz(double pico) => [.. Enumerable.Range(0, taxa).Select(i => (short)(pico * Math.Sin(2 * Math.PI * 200 * i / taxa)))];

        var normal = CurvaAtor.VolumeMedio(Voz(4000), taxa)!.Value;

        Assert.Equal(normal + 6.02, CurvaAtor.VolumeMedio(Voz(8000), taxa)!.Value, 0.1);
        Assert.Equal(normal, CurvaAtor.VolumeMedio([.. new short[3200], .. Voz(4000), .. new short[3200]], taxa)!.Value, 0.1);
        Assert.Null(CurvaAtor.VolumeMedio(new short[taxa], taxa));
        Assert.Null(CurvaAtor.VolumeMedio(Voz(4000).AsSpan(0, 2400), taxa)); // 0,3 s: curta demais
    }

    [Fact]
    public void Nivel_e_relativo_ao_proprio_personagem_na_escala_da_dublagem()
    {
        // Personagem 0: normal −30, uma fala 10 dB mais forte e um grito que passa do limite; personagem 1: só 2 falas, sem normal.
        double?[] volumes = [-30, -30, -30, -20, 0, null, -40, -10];
        int[] personagens = [0, 0, 0, 0, 0, 0, 1, 1];

        var n = CurvaAtor.Niveis(volumes, personagens);

        Assert.Equal(6.9, n[3]!.Value, 2);
        Assert.Equal(9, n[4]!.Value, 2);
        Assert.Null(n[5]);
        Assert.Null(n[6]);
        Assert.Null(n[7]);
    }

    [Fact]
    public void Nivel_muda_a_chave_do_cache_e_sem_ele_a_chave_e_a_de_antes()
    {
        var c = new CurvaAtuacao([1, 2, 3], [0, -1, 0], [], [false, false, false]);

        Assert.NotEqual(Dublador.MarcaCurva(c), Dublador.MarcaCurva(c with { Nivel = 3 }));
        Assert.NotEqual(Dublador.MarcaCurva(c with { Nivel = -3 }), Dublador.MarcaCurva(c with { Nivel = 3 }));
        Assert.Equal("#curva", Dublador.MarcaCurva(c)[..6]);
    }

    [Fact]
    public void Curva_medida_tem_o_tom_relativo_ao_normal_do_personagem()
    {
        const int taxa = 8000;
        short[] amostras = [.. Enumerable.Range(0, 8000).Select(i => (short)(8000 * Math.Sin(2 * Math.PI * 200 * i / taxa)))];
        var normal = 12 * Math.Log2(180);

        var c = CurvaAtor.Medir(amostras, taxa, [new PalavraTempo("hello", 0, 0.5), new PalavraTempo("there", 0.5, 1)], normal);

        Assert.NotNull(c);
        Assert.Equal(25, c!.Tom.Count);
        Assert.InRange(c.Tom[10]!.Value, (12 * Math.Log2(200.0 / 180)) - 0.5, (12 * Math.Log2(200.0 / 180)) + 0.5);
        Assert.Null(CurvaAtor.Medir(new short[8000], taxa, [], normal)); // silêncio: sem curva
    }
}
