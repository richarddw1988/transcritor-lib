using Transcritor.Core.Legendas;
using Transcritor.Core.Modelos;
using Transcritor.Dublagem;

namespace Transcritor.Tests;

public class TraducaoLegendaTests
{
    private static Frase Fala(double inicio, double fim, string texto, string traducao)
    {
        var palavras = texto.Split(' ');
        var passo = (fim - inicio) / palavras.Length;
        return new Frase(inicio, fim, texto, traducao, [.. palavras.Select((p, i) => new Palavra(p, inicio + (i * passo), inicio + ((i + 1) * passo)))]);
    }

    private static ItemLegenda Legenda(double inicio, double fim, params string[] linhas) => new(1, inicio, fim, linhas);

    [Fact]
    public void ALegendaViraATraducaoDaFalaQueElaCobre()
    {
        var (frases, da, trocas, _) = TraducaoLegenda.Aplicar(
            [Legenda(127.5, 130, "-Você sabe que é bobagem.", "-Eu sei?"), Legenda(130.2, 133, "Justo o governo da Borávia", "é que diz isso?")],
            [
                Fala(127.6, 129.4, "Yes, but you know that's very silly.", "Sim, mas você sabe que isso é muito bobo."),
                Fala(129.5, 130, "I do.", "Eu acho."),
                Fala(130.1, 133, "The Baravian government of all people is saying this?", "O governo de todos os povos de Baravia está dizendo isso?"),
            ]);

        Assert.Equal(["Você sabe que é bobagem.", "Eu sei?", "Justo o governo da Borávia é que diz isso?"], frases.Select(f => f.Traducao));
        Assert.Equal([0, 1, 2], da.Order());
        Assert.Equal([1], trocas); // o travessão: "Eu sei?" é de outra pessoa
    }

    [Fact]
    public void FraseComDuasPessoasECortadaOndeALegendaMudaDePessoa()
    {
        var (frases, da, _, _) = TraducaoLegenda.Aplicar(
            [Legenda(73.6, 76.5, "Voei com ele para o deserto e eu…"), Legenda(76.8, 78, "E você, o quê?")],
            [Fala(73.6, 77.5, "I flew him out to the desert and I... And you?", "Eu o levei de avião para o deserto e eu... E você?")]);

        Assert.Equal(["I flew him out to the desert and I...", "And you?"], frases.Select(f => f.Texto));
        Assert.Equal(["Voei com ele para o deserto e eu...", "E você, o quê?"], frases.Select(f => f.Traducao));
        Assert.Equal(frases[0].Palavras[^1].Fim, frases[0].Fim);
        Assert.Equal(2, da.Count);
    }

    [Fact]
    public void DuasFalasDividemAFraseDaLegendaNaVirgula()
    {
        var (frases, da, _, _) = TraducaoLegenda.Aplicar(
            [Legenda(62.4, 66, "Depois que eu impedi a guerra,", "fui falar com o Ghurkos.")],
            [Fala(62.5, 64.5, "After I stopped the war...", "Depois que parei a guerra..."), Fala(65.2, 66.2, "I went to see Ghurkos.", "Fui ver Ghurkos.")]);

        Assert.Equal(["Depois que eu impedi a guerra,", "fui falar com o Ghurkos."], frases.Select(f => f.Traducao));
        Assert.Equal(2, da.Count);
    }

    [Fact]
    public void PalavraColadaNaFraseDaLegendaEUmaFalaSo()
    {
        var (frases, da, _, _) = TraducaoLegenda.Aplicar(
            [Legenda(88.2, 89.64, "Tá. Então, vamos.")],
            [Fala(88.42, 88.72, "Right.", "Certo."), Fala(88.97, 89.52, "Come on then.", "Então, vamos lá.")]);

        Assert.Equal(["Tá. Então, vamos."], frases.Select(f => f.Traducao));
        Assert.Equal((88.42, 89.52), (frases[0].Inicio, frases[0].Fim));
        Assert.Equal([0], da);
    }

    [Fact]
    public void PalavraRepetidaSemLegendaTemAMesmaTraducao() // Derry, 8:43
    {
        var (frases, _, _, _) = TraducaoLegenda.Aplicar(
            [Legenda(522.75, 523.45, "Come!"), Legenda(526.9, 528.1, "Precisamos de mais lenha.")],
            [Fala(522.77, 523.4, "Eat.", "Coma."), Fala(523.7, 524.1, "eat.", "comer."), Fala(527, 528, "We need more firewood.", "Precisamos de mais lenha."),
                Fala(530, 531, "eat.", "comer.")]);

        Assert.Equal(["Come!", "come.", "Precisamos de mais lenha.", "comer."], frases.Select(f => f.Traducao));
    }

    [Fact]
    public void PalavraRepetidaComAFalaAnteriorPostaNoSomDela() // Derry, 8:43: "Eat." em 522,77–522,85, "eat." em 523,7
    {
        var (frases, _, _, _) = TraducaoLegenda.Aplicar(
            [Legenda(522.6, 523.1, "Come!")],
            [Fala(522.77, 522.85, "Eat.", "Coma."), Fala(523.7, 523.9, "eat.", "comer.")]);

        Assert.Equal(["Come!", "come."], frases.Select(f => f.Traducao));
    }

    [Fact]
    public void VirgulaDaPropriaFalaNaoJuntaAAnterior() // Mortal Kombat 2, 58:50
    {
        var (frases, _, _, _) = TraducaoLegenda.Aplicar(
            [Legenda(3530.5, 3532, "Espera, Jade.")],
            [Fala(3529.9, 3530.5, "Chase it!", "Persiga!"), Fala(3530.81, 3531.6, "Wait, Jade.", "Espere, Jade.")]);

        Assert.Equal(["Persiga!", "Espera, Jade."], frases.Select(f => f.Traducao));
    }

    [Fact]
    public void VozesSeparadasPeloTravessaoDaLegenda()
    {
        Impressao Voz(double inicio) => new([1, 0], 120, inicio);
        int[] rotulos = [0, 1, 1, 1, 0];

        // "Eu sei?" (curta) é de outra pessoa que não a da fala anterior: vai para quem mais fala perto.
        Falantes.SepararPelaTroca([Voz(123), Voz(127), Voz(129), Voz(130), Voz(134)], rotulos, [4, 1.8, 0.4, 3, 1], [2, 4]);

        Assert.Equal([0, 1, 0, 1, 0], rotulos);
    }

    [Fact]
    public void FraseInterrompidaSegueSemAFalaDoOutro() // Superman, 3:04: as interrupções só estão na legenda
    {
        var resultado = TraducaoLegenda.Aplicar(
            [
                Legenda(184.06, 187.65, "É, mas o resultado das suas ações", "agindo como representante"),
                Legenda(187.73, 189.65, "-dos EUA causará…", "-Só representei…"),
                Legenda(189.73, 191.28, "-…problemas.", "-…a mim mesmo."),
                Legenda(191.36, 193.19, "Mais do que uma guerra que durou"),
                Legenda(193.28, 195.11, "-entre 12 e 24 horas…", "-E fiz o bem."),
                Legenda(195.2, 198.07, "…e que só substituiria", "um regime tirano por outro."),
                Legenda(198.16, 199.41, "É isso que você acha?"),
            ],
            [
                Fala(184.39, 197.94, "Yes, but the results of you seemingly acting as a representative of the United States will cause more problems around the world, more than a war that lasted between 12 and 24 hours and was just replacing one tyrannical regime with another.", "Sim, mas os resultados de você aparentemente atuar como representante dos Estados Unidos causarão mais problemas em todo o mundo, mais do que uma guerra que durou entre 12 e 24 horas e que estava apenas substituindo um regime tirânico por outro."),
                Fala(198.13, 199.37, "Is that really how you feel?", "É mesmo assim que você se sente?"),
            ]);
        var (frases, da, _, _) = resultado;

        Assert.Equal(
            [
                "É, mas o resultado das suas ações agindo como representante dos EUA causará problemas. Mais do que uma guerra que durou entre 12 e 24 horas e que só substituiria um regime tirano por outro.",
                "É isso que você acha?",
            ],
            frases.Select(f => f.Traducao));
        Assert.Equal([0, 1], da.Order());
        Assert.Equal(["Só representei a mim mesmo.", "E fiz o bem."], resultado.PorCima.Select(s => s.Texto));
        Assert.All(resultado.PorCima, s => Assert.InRange(s.Inicio, 187.7, 195.2));
    }

    [Fact]
    public void QuemFalaPorCimaEAOutraPessoaDaConversa()
    {
        List<Dublador.Unidade> unidades = [new([0], 181.7, 184.2, "a", "a", null), new([1], 184.7, 187.8, "b", "b", null), new([1], 187.8, 191.3, "b", "b", null)];

        Assert.Equal(0, Dublador.QuemInterrompe(unidades, [1, 0, 0], 188.7));
        Assert.Null(Dublador.QuemInterrompe(unidades, [0, 0, 0], 188.7)); // ninguém mais falou
        Assert.Equal(0, Dublador.QuemInterrompe(unidades, [1, 0, 0], 196, (0, 190.3))); // já interrompeu há pouco
        Assert.Null(Dublador.QuemInterrompe(unidades, [1, 0, 0], 198)); // a outra pessoa falou há muito tempo

        short[] trilha = [10, 10, 32000];
        VozGerada.Somar(trilha, [5, 5000, 1], 1);
        Assert.Equal([10, 15, short.MaxValue], trilha);
    }

    [Fact]
    public void PalavraSoltaRepetidaFicaNaFalaSeguinte() // Superman, 3:55 e 5:48
    {
        var (frases, da, _, juntas) = TraducaoLegenda.Aplicar(
            [
                Legenda(235.32, 237.49, "Vai se referir a si mesmo", "na terceira pessoa?"),
                Legenda(237.57, 239.03, "Não, é só algo que pensei"),
                Legenda(239.11, 240.78, "em usar na próxima entrevista."),
                Legenda(348.02, 349.81, "Não é você pegando suas coisas"),
                Legenda(349.89, 351.35, "e fugindo de uma entrevista?"),
            ],
            [
                Fala(235.1, 235.4, "Hmm?", "Hm?"),
                Fala(235.49, 237.15, "You're referring to yourself in third person?", "Você está se referindo a si mesmo na terceira pessoa?"),
                Fala(237.21, 237.33, "No.", "Não."),
                Fala(237.5, 240.59, "No, it's just a thing I came up with that I thought I'd try to work into the next interview.", "Não, é só uma coisa que tive e achei que tentaria incorporar na próxima entrevista."),
                Fala(347.89, 348.04, "No?", "Não?"),
                Fala(348.19, 349.04, "No, that's not you?", "Não, não é você?"),
                Fala(349.14, 351.32, "Packing up your shit and walking out of an interview?", "Juntando suas merdas e saindo de uma entrevista?"),
            ]);

        Assert.Equal(
            ["Hm?", "Vai se referir a si mesmo na terceira pessoa?", "Não, é só algo que pensei em usar na próxima entrevista.", "Não é você", "pegando suas coisas e fugindo de uma entrevista?"],
            frases.Select(f => f.Traducao));
        Assert.Equal([1, 2, 3, 4], da.Order());
        Assert.Equal([4], juntas);
        Assert.Equal((237.21, 240.59), (frases[2].Inicio, frases[2].Fim));
    }

    [Fact]
    public void DuasPalavrasSoltasQueALegendaEscreveJuntasViramUmaFala()
    {
        var (frases, _, _, _) = TraducaoLegenda.Aplicar(
            [Legenda(289.62, 290.62, "Aqui onde?"), Legenda(290.75, 292.83, "Não vou dizer isso.")],
            [Fala(290.43, 290.6, "Here?", "Aqui?"), Fala(290.81, 291, "Where?", "Onde?"), Fala(291.01, 292, "I'm not gonna say that.", "Não vou dizer isso.")]);

        Assert.Equal(["Aqui onde?", "Não vou dizer isso."], frases.Select(f => f.Traducao));
        Assert.Equal((290.43, 291), (frases[0].Inicio, frases[0].Fim));
    }

    [Fact]
    public void FraseDaLegendaSeDivideComAFalaAnteriorSemPar()
    {
        var (frases, da, _, juntas) = TraducaoLegenda.Aplicar(
            [Legenda(584.5, 585.6, "Não podem ir lá fora."), Legenda(587.4, 590.2, "Ele vai levá-los da pior maneira", "que possam imaginar.")],
            [
                Fala(584.5, 585.6, "Well, you can't go out there.", "Bem, você não pode sair para lá."),
                Fala(585.7, 586.4, "It'll take you.", "Vai te levar."),
                Fala(587.6, 589.5, "In the worst way that you could imagine.", "Da pior maneira que você possa imaginar."),
            ]);

        Assert.Equal(["Não podem ir lá fora.", "Ele vai levá-los", "da pior maneira que possam imaginar."], frases.Select(f => f.Traducao));
        Assert.Equal([0, 1, 2], da.Order());
        Assert.Equal([2], juntas);
    }

    [Fact]
    public void FalasDaMesmaLegendaSaoDaMesmaPessoa()
    {
        var (_, _, trocas, juntas) = TraducaoLegenda.Aplicar(
            [Legenda(4.2, 7.3, "Kino,", "nossa aldeia precisa de carne."), Legenda(332.7, 334.5, "Supermerda? Qual é!"), Legenda(340, 342, "E eu… E você?")],
            [
                Fala(4.3, 4.8, "Kino.", "Kino."), Fala(5.5, 7.2, "Our village needs meat.", "Nossa aldeia precisa de carne."),
                Fala(332.9, 333.6, "Super shit?", "Supermerda?"), Fala(333.7, 334.4, "Come on, Lois!", "Qual é, Lois!"),
                Fala(340, 340.9, "And I...", "E eu..."), Fala(341, 342, "And you?", "E você?"),
            ]);

        Assert.Equal([1, 3], juntas.Order()); // "E você?" depois da fala interrompida pode ser do outro
        Assert.Empty(trocas);
    }

    [Theory]
    [InlineData(0.01, 1)] // "Supermerda?" vai para quem disse "Qual é!"
    [InlineData(0.99, 0)] // voz claramente de mulher: fica como está
    public void FalaCurtaDaMesmaLegendaHerdaAVoz(double mulher, int esperado)
    {
        static Impressao Voz(float a, float b, double inicio, double mulher) => new([a, b], 110, inicio, new(mulher, 1 - mulher, 0));
        Impressao[] vozes = [Voz(0, 1, 0, 0.01), Voz(0.8f, 0.6f, 332, mulher), Voz(1, 0, 334, 0.01), Voz(1, 0, 340, 0.01)];
        int[] rotulos = [0, 0, 1, 1];

        Falantes.JuntarPelaLegenda(vozes, rotulos, [5, 0.7, 0.8, 3], [2]);

        Assert.Equal([0, esperado, 1, 1], rotulos);
    }

    [Fact]
    public void FalaDoOutroNaMesmaLegendaNaoEntra()
    {
        var (frases, _, _, _) = TraducaoLegenda.Aplicar(
            [Legenda(352.6, 353.6, "É isso que faz"), Legenda(353.7, 355.5, "-diante de conflitos.", "-Não fiz nada.")],
            [Fala(353, 355.4, "No, this is what you do every time you're faced with conflict.", "Não, é isso que você faz toda vez que se depara com um conflito.")]);

        Assert.Equal("É isso que faz diante de conflitos.", frases[0].Traducao);
    }

    [Fact]
    public void LegendaDeOutraVersaoDoVideoNaoServe()
    {
        Frase[] falas = [Fala(1, 2, "Where are you?", "Onde você está?"), Fala(3, 4, "Come here.", "Vem aqui."), Fala(5, 6, "Run!", "Corre!")];

        var (frases, da, _, _) = TraducaoLegenda.Aplicar([Legenda(50, 52, "Onde você está?"), Legenda(53, 54, "Vem aqui.")], falas);

        Assert.Same(falas, frases);
        Assert.Empty(da);
    }

    [Theory]
    [InlineData("And?", "E então?", "E?", null)] // a voz não fala uma vogal sozinha
    [InlineData("Superman.", "Superman.", "Um super…", null)] // a palavra dividida entre duas pessoas
    [InlineData("It's just, um...", "É só que, hm...", "É que…", "É que...")]
    [InlineData("Recently, you've come under a lot of fire.", "Recentemente, você tem sofrido muitas críticas.", "Recentemente, tem recebido muitas críticas…", "Recentemente, tem recebido muitas críticas.")]
    [InlineData("That was off the record.", "Isso foi em off.", "Isso foi \"em off\".", "Isso foi em off.")]
    [InlineData("Yes, but the results of you acting alone will cause more problems.", "Sim, mas os resultados de você agir sozinho causarão mais problemas.", "Só piora.", null)]
    public void AceitaSoALegendaQueDizAFalaInteira(string original, string automatica, string legenda, string? esperado) =>
        Assert.Equal(esperado, TraducaoLegenda.Aceitar(original, automatica, legenda));

    [Fact]
    public void AbreviacaoNaoAcabaAFraseEElaSegueNaLegendaSeguinte()
    {
        var frases = TraducaoLegenda.Sentencas([Legenda(0, 2, "Srta. Lane, você interagiu"), Legenda(2.1, 4, "com o presidente? -Sim.")]);

        Assert.Equal("Srta. Lane, você interagiu com o presidente?", frases[0].Texto);
    }
}
