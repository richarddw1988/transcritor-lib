using Transcritor.Arquivo;
using Transcritor.Arquivo.Midia;
using Transcritor.Core.Legendas;
using Transcritor.Core.Modelos;

namespace Transcritor.Tests;

public sealed class LacunasLegendaTests
{
    private const string Srt = """
        1
        00:02:31,940 --> 00:02:34,450
        Towel! Towel! Towel!

        2
        00:02:37,320 --> 00:02:39,410
        <i>Okay, let's tidy up.</i>

        3
        00:05:47.850 --> 00:05:49.180
        - LOIS: Come quick.
        - [door slams]

        4
        00:06:03,000 --> 00:06:05,000
        ♪ Locked out of heaven ♪

        5
        00:07:32,490 --> 00:07:35,370
        That's it. Now stand up
        straight and smile.
        """;

    [Fact]
    public void Le_srt_com_virgula_ou_ponto_e_tira_formatacao()
    {
        var itens = LegendaSrt.Ler(Srt);

        Assert.Equal(5, itens.Count);
        Assert.Equal(151.94, itens[0].Inicio, 3);
        Assert.Equal(154.45, itens[0].Fim, 3);
        Assert.Equal(["Okay, let's tidy up."], itens[1].Linhas);
        Assert.Equal(347.85, itens[2].Inicio, 3);
    }

    [Theory]
    [InlineData(0, "Towel! Towel! Towel!")]
    [InlineData(2, "Come quick.")] // sem o nome de quem fala nem a descrição de som
    [InlineData(3, "")] // música
    [InlineData(4, "That's it. Now stand up straight and smile.")]
    public void Texto_falado_sem_som_musica_nem_nome(int indice, string esperado) =>
        Assert.Equal(esperado, LegendaSrt.TextoFalado(LegendaSrt.Ler(Srt)[indice]));

    [Fact]
    public void Acha_legenda_sem_palavra_e_a_coberta_pela_metade()
    {
        var itens = LegendaSrt.Ler(Srt);
        var palavras = new List<Palavra>
        {
            new(" Hey", 159.03, 159.40), // depois da legenda 2: não a cobre
            new(" That's", 452.43, 452.65), new(" it.", 452.65, 452.89), // só o começo da legenda 5 (8 palavras)
        };

        var lacunas = LacunasLegenda.Detectar(itens, palavras);

        Assert.Equal(4, lacunas.Count); // 1, 2, 3 inteiras; a 4 é música; a 5 parcial
        Assert.False(lacunas[0].Parcial);
        Assert.Equal("Come quick.", lacunas[2].Texto);
        var parcial = lacunas[3];
        Assert.True(parcial.Parcial);
        Assert.Equal(452.89, parcial.Inicio, 2); // o trecho sem palavra: do fim de "it." ao fim da legenda
        Assert.Equal(455.37, parcial.Fim, 2);
    }

    [Fact]
    public void Palavra_da_fala_seguinte_dentro_da_legenda_nao_conta_como_coberta()
    {
        // "Okay, let's tidy up." (157,32–159,41) sem nenhuma palavra; "Hey Dewey." da fala seguinte começa em 159,27.
        var itens = LegendaSrt.Ler(Srt);
        var palavras = new List<Palavra> { new(" Hey", 159.27, 159.50, 0.9), new(" Dewey.", 159.50, 159.85, 0.9) };

        var lacuna = Assert.Single(LacunasLegenda.Detectar([itens[1]], palavras));

        Assert.False(lacuna.Parcial);
        Assert.Equal(157.32, lacuna.Inicio, 2);
        Assert.Equal(159.27, lacuna.Fim, 2); // para antes de "Hey"
    }

    [Fact]
    public void Texto_da_legenda_fica_dentro_da_lacuna_mesmo_com_a_voz_vizinha_no_recorte()
    {
        var lacuna = new LacunasLegenda.Lacuna(352.73, 354.19, "Stand up straight.", false);

        // O recorte tem 0,3 s de folga e a voz achada vai até 354,6 s (começo da legenda seguinte).
        var aceita = LacunasLegenda.Aceitar(lacuna, null, 352.43, (352.6, 354.6));

        Assert.Equal(352.73, aceita!.Palavras[0].Inicio, 3);
        Assert.Equal(354.19, aceita.Palavras[^1].Fim, 3);
    }

    [Fact]
    public void Ponto_final_da_legenda_entra_na_palavra_sem_pontuacao()
    {
        var itens = LegendaSrt.Ler("""
            1
            00:02:20,474 --> 00:02:22,099
            <i>I'm not gonna make
            your anniversary party.</i>

            2
            00:02:22,100 --> 00:02:24,727
            I'm sad too, but you

            3
            00:02:24,728 --> 00:02:26,000
            can't say "no"?
            """);
        var palavras = new List<Palavra>
        {
            new(" anniversary", 141.21, 141.43, 0.9), new(" party", 141.43, 141.93, 0.9), new(" I'm", 141.93, 142.31, 0.9),
            new(" you", 143.03, 143.53, 0.9), new(" cannot", 143.53, 143.87, 0.9), new(" say", 145.0, 145.3, 0.9), new(" no", 145.3, 145.6, 0.9),
            new(" Next", 146.2, 146.5, 0.9),
        };

        var pontuadas = LacunasLegenda.Pontuar(itens, palavras);

        Assert.Equal(" party.", pontuadas[1].Texto); // a legenda 1 termina em ponto
        Assert.Equal(" you", pontuadas[3].Texto); // a 2 não termina sentença
        Assert.Equal(" no?", pontuadas[6].Texto); // a 3, com aspas no fim
        Assert.Equal(" Next", pontuadas[7].Texto);
        Assert.Equal(["I'm not gonna make your anniversary party.", "I'm"], MontarTextos(pontuadas.Take(3)));
    }

    [Fact]
    public void Sentenca_seguinte_em_minuscula_ganha_maiuscula_e_vira_outra_frase()
    {
        // "I fought tooth and nail for it." (ele) e "No problem, we are glad to have you." (ela): o Whisper deu "it."
        // seguido de "problem" em minúscula, e a frase das duas pessoas não era cortada.
        var itens = LegendaSrt.Ler("""
            1
            00:00:56,098 --> 00:00:57,640
            I fought tooth and nail for it.

            2
            00:00:57,641 --> 00:00:59,392
            No problem, we are glad to have you.
            """);
        var palavras = new List<Palavra>
        {
            new(" I", 56.17, 56.27, 0.9), new(" fought", 56.27, 56.39, 0.9), new(" for", 57.07, 57.23, 0.9), new(" it.", 57.23, 57.43, 0.9),
            new(" problem", 57.43, 57.65, 0.9), new(" We", 57.65, 58.15, 0.9), new(" have", 58.79, 58.93, 0.9), new(" you", 58.93, 59.11, 0.9),
            new(" so", 59.11, 59.69, 0.9),
        };

        var frases = MontadorFrasesDe([.. LacunasLegenda.Pontuar(itens, palavras)]).ToList();

        Assert.Equal(["I fought for it.", "Problem We have you.", "So"], frases);
    }

    [Fact]
    public void Virgula_onde_a_legenda_termina_a_sentenca_vira_ponto()
    {
        // "- Oh. - These things have lasted for six months." e "You know, I can call back later." (o homem no telefone):
        // o Whisper deu "months," e as duas falas ficavam numa frase, com a voz dela.
        var itens = LegendaSrt.Ler("""
            1
            00:02:03,580 --> 00:02:05,620
            - Oh. - These things have lasted for six months.

            2
            00:02:05,620 --> 00:02:07,170
            <i>You know, I can call back later.</i>
            """);
        var palavras = new List<Palavra>
        {
            new(" These", 123.85, 124.1, 0.9), new(" six", 124.9, 125.1, 0.9), new(" months,", 125.1, 125.5, 0.9),
            new(" You", 125.6, 125.8, 0.9), new(" know", 125.8, 126.0, 0.9), new(" later.", 126.5, 126.8, 0.9),
        };

        var frases = MontadorFrasesDe([.. LacunasLegenda.Pontuar(itens, palavras)]).ToList();

        Assert.Equal(["These six months.", "You know later."], frases);
    }

    [Fact]
    public void Palavra_colada_conta_como_a_legenda_separada()
    {
        // Legenda "Under growth."; o Whisper ouviu "Undergrowth": a legenda era tomada por lacuna e a fala saía duas vezes.
        var itens = LegendaSrt.Ler("""
            1
            00:02:13,300 --> 00:02:14,380
            Under growth.
            """);

        Assert.Empty(LacunasLegenda.Detectar(itens, [new Palavra(" Undergrowth", 133.51, 133.91, 0.9)]));
    }

    [Fact]
    public void Corrige_o_que_o_whisper_ouviu_pelo_que_a_legenda_diz()
    {
        var itens = LegendaSrt.Ler("""
            1
            00:00:57,641 --> 00:00:59,392
            No problem, we are glad to have you.

            2
            00:00:59,393 --> 00:01:01,310
            So, what do you guys do?

            3
            00:01:02,650 --> 00:01:04,900
            Well, we install computer systems

            4
            00:01:10,000 --> 00:01:12,000
            I really go there.
            """);
        var palavras = new List<Palavra>
        {
            new(" Problem", 57.43, 57.65, 0.9), new(" We", 57.65, 58.15, 0.9), new(" are", 58.15, 58.3, 0.9), new(" glad", 58.3, 58.6, 0.9),
            new(" to", 58.6, 58.79, 0.9), new(" have", 58.79, 58.93, 0.9), new(" you.", 58.93, 59.11, 0.9),
            new(" So", 59.54, 59.69, 0.71), new(" what", 59.69, 60.27, 0.92), new(" you", 60.27, 60.47, 0.56), new(" guys", 60.47, 60.65, 0.98),
            new(" do?", 60.65, 60.85, 0.99), new(" You", 60.85, 60.97, 0.022), new(" Well,", 62.45, 62.97, 0.86), new(" we", 62.97, 63.29, 0.99),
            new(" instal", 63.29, 63.79, 0.4), new(" computer", 63.79, 64.17, 0.99), new(" systems", 64.17, 64.75, 0.99),
            new(" I", 70.0, 70.2, 0.9), new(" really", 70.2, 70.5, 0.9), new(" really", 70.5, 70.8, 0.9), new(" go", 70.8, 71.0, 0.9),
            new(" there.", 71.0, 71.3, 0.9),
        };

        var corrigidas = LacunasLegenda.Corrigir(itens, palavras);
        var texto = string.Concat(corrigidas.Select(p => p.Texto));

        // "No" e "do" entram; "You" (0,02) sai; "instal" vira "install"; o 2º "really" (0,9) fica.
        Assert.Equal(
            " No problem We are glad to have you. So what do you guys do? Well, we install computer systems I really really go there.", texto);
        Assert.Equal("Problem", corrigidas[0].Ouvida);

        // "want to" na legenda é "wanna"; "that." seguido de "thing" só na legenda; apóstrofo curvo é o mesmo.
        var outra = LegendaSrt.Ler("""
            1
            00:01:40,000 --> 00:01:42,000
            You wanna know how? You do that thing. It’s fine.
            """);
        var ouvidas = new List<Palavra>
        {
            new(" You", 100.0, 100.2, 0.9), new(" want", 100.2, 100.5, 0.99), new(" to", 100.5, 100.7, 1), new(" know", 100.7, 100.9, 0.9),
            new(" how?", 100.9, 101.1, 0.9), new(" You", 101.1, 101.2, 0.9), new(" do", 101.2, 101.3, 0.9), new(" that.", 101.3, 101.5, 0.9),
            new(" It's", 101.6, 101.7, 0.9), new(" fine.", 101.7, 101.9, 0.9),
        };
        Assert.Equal(
            " You wanna know how? You do that thing. It's fine.", string.Concat(LacunasLegenda.Corrigir(outra, ouvidas).Select(p => p.Texto)));

        // Palavras com confiança que não soam como a legenda ficam (música repetida, alinhada fora de ordem).
        var musica = LegendaSrt.Ler("""
            1
            00:07:05,759 --> 00:07:08,927
            Takes me to para--
            """);
        var cantadas = new List<Palavra>
        {
            new(" takes", 426.0, 426.3, 0.99), new(" me", 426.3, 426.5, 0.99), new(" your", 426.5, 426.7, 0.99), new(" sex", 426.7, 427.0, 0.99),
            new(" sounds", 427.0, 427.3, 0.99),
        };
        Assert.Equal(5, LacunasLegenda.Corrigir(musica, cantadas).Count);
        Assert.Equal("instal", corrigidas.Single(p => p.Texto == " install").Ouvida);
        Assert.Equal(62.45, corrigidas.Single(p => p.Texto == " Well,").Inicio);
    }

    [Fact]
    public void Nome_que_o_Whisper_nao_escreveu_entra_no_lugar_das_palavras_comuns()
    {
        // Derry (2026-12-12): "Mitig, what were those things?" saiu "Let me take. What were those things?".
        var itens = LegendaSrt.Ler("""
            1
            00:04:26,000 --> 00:04:29,000
            Mitig, what were those things?
            """);
        var palavras = new List<Palavra>
        {
            new(" Let", 266.2, 266.4, 0.9), new(" me", 266.4, 266.5, 1.0), new(" take.", 266.5, 266.9, 0.75), new(" What", 267.0, 267.2, 0.9),
            new(" were", 267.2, 267.4, 0.9), new(" those", 267.4, 267.7, 0.9), new(" things?", 267.7, 268.1, 0.9),
        };

        var texto = string.Concat(LacunasLegenda.Corrigir(itens, palavras).Select(p => p.Texto));

        Assert.StartsWith(" Mitig, what were", texto, StringComparison.Ordinal);
        Assert.DoesNotContain("take", texto, StringComparison.Ordinal);
    }

    [Fact]
    public void Frase_inventada_pelo_Whisper_na_musica_sai_e_palavra_repetida_nao_entra()
    {
        // Derry: "Transcription by CastingWords" logo depois de uma legenda que acaba 0,4 s depois do começo da frase.
        var itens = LegendaSrt.Ler("""
            1
            00:05:27,000 --> 00:05:29,540
            We should go.

            2
            00:05:40,000 --> 00:05:41,000
            So what now?
            """);
        var palavras = new List<Palavra>
        {
            new(" We", 327.1, 327.3, 0.9), new(" should", 327.3, 327.6, 0.9), new(" go.", 327.6, 328.0, 0.9),
            new(" Transcription", 329.16, 329.5, 0.25), new(" by", 329.5, 329.6, 0.95), new(" CastingWords", 329.6, 329.98, 0.92),
            new(" So", 333.0, 333.2, 0.9), new(" what", 340.1, 340.3, 0.9), new(" now?", 340.3, 340.6, 0.9),
        };

        var texto = string.Concat(LacunasLegenda.Corrigir(itens, palavras).Select(p => p.Texto));

        Assert.DoesNotContain("CastingWords", texto, StringComparison.Ordinal);
        Assert.DoesNotContain("So So", texto, StringComparison.Ordinal);
    }

    [Fact]
    public void Troca_de_quatro_palavras_no_meio_da_legenda_fica_com_a_legenda()
    {
        // Derry, 4:57: o Whisper ouviu "meet dead" (dublado "Gosta de encontrar os mortos"). O "the" dele casa com o 2º da
        // legenda, colado em "biggest", e não com o 1º.
        var itens = LegendaSrt.Ler("""
            1
            00:04:57,047 --> 00:04:59,424
            It likes the meat
            that has the biggest dreams,
            """);
        var palavras = new List<Palavra>
        {
            new(" It", 296.9, 297.05, 0.95), new(" likes", 297.05, 297.31, 0.98), new(" to", 297.31, 297.47, 0.99),
            new(" meet", 297.47, 297.67, 0.95), new(" dead.", 297.67, 297.91, 0.51), new(" It's", 297.93, 298.07, 0.76),
            new(" the", 298.07, 298.19, 0.99), new(" biggest", 298.19, 298.49, 0.99), new(" dreams,", 298.49, 298.9, 0.9),
        };

        var corrigidas = LacunasLegenda.Corrigir(itens, palavras);

        Assert.Equal(" It likes the meat that has the biggest dreams,", string.Concat(corrigidas.Select(p => p.Texto)));
        Assert.Equal("dead.", corrigidas[4].Ouvida);

        // Sem palavra que casa depois, ou com tamanhos bem diferentes, fica o que o Whisper ouviu.
        Assert.Equal(palavras.Take(6), LacunasLegenda.Corrigir(itens, [.. palavras.Take(6)]));
    }

    [Fact]
    public void Virgula_so_do_Whisper_sai_e_a_da_legenda_fica()
    {
        // Derry, 9:21: com a vírgula virou "A raiz, ele tava fumando.".
        ItemLegenda[] itens = [new(1, 560.0, 562.4, ["What are you doing?", "The root he was smoking."]), new(2, 563.0, 565.0, ["Well, I know."])];
        Palavra[] palavras =
        [
            new(" What", 560.0, 560.2, 0.9), new(" are", 560.2, 560.3, 0.9), new(" you", 560.3, 560.4, 0.9), new(" doing?", 560.4, 560.8, 0.9),
            new(" The", 561.0, 561.1, 0.9), new(" root,", 561.1, 561.4, 0.48), new(" he", 561.4, 561.5, 0.9), new(" was", 561.5, 561.7, 0.9),
            new(" smoking.", 561.7, 562.2, 0.9), new(" Well,", 563.1, 563.4, 0.9), new(" I", 563.4, 563.5, 0.9), new(" know.", 563.5, 563.9, 0.9),
        ];

        Assert.Equal(
            " What are you doing? The root he was smoking. Well, I know.",
            string.Concat(LacunasLegenda.Corrigir(itens, palavras).Select(p => p.Texto)));
    }

    [Fact]
    public void Comeco_errado_de_fala_curta_fica_com_o_da_legenda()
    {
        ItemLegenda[] itens = [new(1, 74.908, 75.993, ["The Western Wood."])];
        Palavra[] palavras = [new(" It's", 74.9, 75.1, 0.565), new(" a", 75.1, 75.15, 0.927), new(" western", 75.15, 75.32, 0.609), new(" wood.", 75.32, 75.78, 0.984)];

        Assert.Equal(" The western wood.", string.Concat(LacunasLegenda.Corrigir(itens, palavras).Select(p => p.Texto)));

        // Ouvido com confiança: fica o do Whisper.
        Palavra[] certas = [new(" The", 60, 60.2, 0.95), new(" end.", 60.2, 60.5, 0.95), .. palavras.Select(p => p with { Confianca = 0.95 })];
        Assert.Equal(certas, LacunasLegenda.Corrigir(itens, certas));
    }

    [Fact]
    public void Sujeito_que_o_whisper_completou_no_comeco_da_fala_curta_sai()
    {
        // Derry, 1:23: virou "Nós somos só colonos.".
        Palavra[] palavras = [new(" No.", 82.9, 83.2, 0.9), new(" We're", 83.83, 84.08, 0.884), new(" just", 84.08, 84.2, 0.999), new(" settlers.", 84.2, 84.64, 0.971)];

        Assert.Equal(" No. Just settlers.", string.Concat(LacunasLegenda.Corrigir([new(1, 82.8, 85, ["No. Just settlers."])], palavras).Select(p => p.Texto)));

        // A legenda que também tem o sujeito, ou que resume o resto, não tira nada.
        Assert.Equal(palavras, LacunasLegenda.Corrigir([new(1, 82.8, 85, ["No. We're just settlers."])], palavras));
        Assert.Contains("We're", string.Concat(LacunasLegenda.Corrigir([new(1, 82.8, 85, ["No. Settlers."])], palavras).Select(p => p.Texto)), StringComparison.Ordinal);
    }

    [Fact]
    public void Frase_que_a_legenda_nao_tem_sai_se_e_inventada_ou_copia_da_vizinha()
    {
        // Derry, 6:29 e 6:48: "Eles, eu não quero." e "Como abelhas em fila." eram dublados.
        ItemLegenda[] itens =
        [
            new(1, 389.18, 390.181, ["By one."]), new(2, 391.308, 392.309, ["By one."]),
            new(3, 405.655, 407.657, ["pierced the men through their heads."]), new(4, 409.868, 411.369, ["Just like stringing beads."]),
        ];
        Palavra[] palavras =
        [
            new(" By", 389.13, 389.28, 0.989), new(" one.", 389.28, 389.6, 0.998),
            new(" They", 389.84, 390.06, 0.629), new(" I", 390.88, 391.38, 0.144), new(" don't", 391.38, 391.6, 0.755), new(" want.", 391.6, 391.7, 0.896),
            new(" By", 391.9, 392.0, 0.9), new(" one.", 392.0, 392.3, 0.9),
            new(" Like", 407.94, 408.19, 0.801), new(" stringy", 410.08, 410.68, 0.712), new(" bees.", 410.68, 410.8, 0.424),
            new(" Just", 410.84, 410.9, 0.9), new(" like", 410.9, 411.0, 0.9), new(" stringing", 411.0, 411.2, 0.9), new(" beads.", 411.2, 411.36, 0.9),
        ];

        Assert.Equal(" By one. By one. Just like stringing beads.", string.Concat(LacunasLegenda.Corrigir(itens, palavras).Select(p => p.Texto)));
    }

    [Fact]
    public void Palavra_repetida_que_a_legenda_resume_fica()
    {
        ItemLegenda[] itens = [new(1, 10, 11, ["Marry me?"]), new(2, 11.2, 12, ["No!"])];
        Palavra[] palavras =
        [
            new(" Marry", 10, 10.3, 0.9), new(" me?", 10.3, 10.6, 0.9), new(" No!", 11.2, 11.4, 0.9),
            new(" No.", 11.5, 11.7, 0.84), new(" No.", 11.8, 11.9, 0.35), new(" No.", 12.0, 12.2, 0.4),
        ];

        Assert.Equal(palavras, LacunasLegenda.Corrigir(itens, palavras));
    }

    [Fact]
    public void Palavra_solta_do_Whisper_longe_da_fala_da_lugar_a_da_legenda()
    {
        // Derry: "Hey," em 541,9 (canal central mudo) e "what's wrong?" em 545,0; a legenda põe "Hey, what's wrong?" em 544,9.
        var itens = LegendaSrt.Ler("""
            1
            00:08:59,000 --> 00:09:01,000
            Over here.

            2
            00:09:04,900 --> 00:09:06,500
            Hey, what's wrong?
            """);
        var palavras = new List<Palavra>
        {
            new(" Over", 539.2, 539.5, 0.9), new(" here.", 539.5, 539.9, 0.9), new(" Hey,", 541.9, 542.2, 0.6), new(" what's", 545.0, 545.3, 0.9), new(" wrong?", 545.3, 545.7, 0.9),
        };

        var corrigidas = LacunasLegenda.Corrigir(itens, palavras);

        Assert.Equal(" Over here. Hey, what's wrong?", string.Concat(corrigidas.Select(p => p.Texto)));
        Assert.Equal(545.0, corrigidas.Single(p => p.Texto.Contains("Hey", StringComparison.Ordinal)).Inicio);
    }

    private static List<string> MontarTextos(IEnumerable<Palavra> palavras) =>
        [.. MontadorFrasesDe([new Palavra(" I'm", 140.57, 140.67, 0.9), new Palavra(" not", 140.67, 140.77, 0.9), new Palavra(" gonna", 140.77, 140.91, 0.9),
            new Palavra(" make", 140.91, 141.09, 0.9), new Palavra(" your", 141.09, 141.21, 0.9), .. palavras])];

    private static IEnumerable<string> MontadorFrasesDe(List<Palavra> palavras) =>
        MontadorFrases.Montar(new TranscricaoBruta("en", 200, [], palavras)).Select(f => f.Texto);

    private static TranscricaoBruta Nova(params (string Texto, double Inicio, double Fim)[] palavras) =>
        new("en", 3, [new SegmentoBruto(0, 3, string.Concat(palavras.Select(p => " " + p.Texto)), 0.3)],
            palavras.Select(p => new Palavra(" " + p.Texto, p.Inicio, p.Fim, 0.8)).ToList());

    [Fact]
    public void Fica_o_que_o_whisper_ouviu_quando_bate_com_a_legenda()
    {
        var lacuna = new LacunasLegenda.Lacuna(151.94, 154.45, "Towel! Towel! Towel!", false);

        var aceita = LacunasLegenda.Aceitar(lacuna, Nova(("Towel.", 0.3, 0.8), ("Towel.", 1.2, 1.7), ("Towel.", 2.0, 2.4)), 151.64, null);

        Assert.NotNull(aceita);
        Assert.Equal([151.94, 152.84, 153.64], aceita.Palavras.Select(p => p.Inicio));
        Assert.All(aceita.Palavras, p => Assert.Equal(0.8, p.Confianca));
    }

    [Fact]
    public void Sem_o_whisper_ouvir_a_legenda_entra_o_texto_dela_no_tempo_da_voz()
    {
        var lacuna = new LacunasLegenda.Lacuna(157.32, 159.41, "Okay, let's tidy up.", false);

        // O Whisper inventou outra coisa no barulho; a voz está de 157,5 a 158,9 s.
        var aceita = LacunasLegenda.Aceitar(lacuna, Nova(("Thank", 0.4, 0.6), ("you.", 0.6, 0.8)), 157.02, (157.5, 158.9));

        Assert.NotNull(aceita);
        Assert.Equal(["Okay,", "let's", "tidy", "up."], aceita.Palavras.Select(p => p.Texto.Trim()));
        Assert.Equal(157.5, aceita.Palavras[0].Inicio, 3);
        Assert.Equal(158.9, aceita.Palavras[^1].Fim, 3);
        Assert.All(aceita.Palavras, p => Assert.Null(p.Confianca)); // não veio do reconhecimento
    }

    [Fact]
    public void Na_lacuna_parcial_so_entra_o_que_o_whisper_ouviu()
    {
        var lacuna = new LacunasLegenda.Lacuna(452.89, 455.37, "That's it. Now stand up straight and smile.", true);

        Assert.Null(LacunasLegenda.Aceitar(lacuna, Nova(("Thank", 0.4, 0.6), ("you.", 0.6, 0.8)), 452.59, (453, 455)));
        var aceita = LacunasLegenda.Aceitar(lacuna, Nova(("Stand", 0.6, 0.9), ("up", 0.9, 1.0), ("straight.", 1.0, 1.5)), 452.59, null);
        Assert.Equal(3, aceita!.Palavras.Count);
    }

    [Fact]
    public void Escolhe_a_legenda_em_texto_do_idioma_falado_e_nao_a_forcada()
    {
        FaixaLegenda[] legendas =
        [
            new(0, "pt", "PT-BR FULL", false, true), new(1, "en", "English Forced", true, true), new(2, "en", "English", false, false),
            new(3, "en", "English [SDH]", false, true),
        ];

        Assert.Equal(3, LacunasLegenda.Escolher(legendas, "en")?.Indice);
        Assert.Equal(0, LacunasLegenda.Escolher(legendas, "pt")?.Indice);
        Assert.Null(LacunasLegenda.Escolher(legendas, "fr"));
    }

    [Fact]
    public void Le_as_faixas_de_legenda_do_ffprobe()
    {
        const string json = """
            {"format":{"duration":"10.0","format_name":"matroska"},"streams":[
              {"codec_type":"video","codec_name":"h264"},
              {"codec_type":"audio","codec_name":"eac3","channel_layout":"5.1(side)","tags":{"language":"eng"}},
              {"codec_type":"subtitle","codec_name":"subrip","disposition":{"forced":0},"tags":{"language":"por","title":"PT-BR FORCED"}},
              {"codec_type":"subtitle","codec_name":"subrip","disposition":{"forced":0},"tags":{"language":"eng","title":"English [SDH]"}},
              {"codec_type":"subtitle","codec_name":"hdmv_pgs_subtitle","disposition":{"forced":1},"tags":{"language":"eng"}}
            ]}
            """;

        var info = ConversorFfmpeg.InterpretarFfprobe(json);

        Assert.Equal(1, info.FaixasAudio);
        Assert.Equal(
            [new FaixaLegenda(0, "pt", "PT-BR FORCED", true, true), new FaixaLegenda(1, "en", "English [SDH]", false, true), new FaixaLegenda(2, "en", "", true, false)],
            info.Legendas);
    }
}
