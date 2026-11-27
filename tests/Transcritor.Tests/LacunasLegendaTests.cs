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
