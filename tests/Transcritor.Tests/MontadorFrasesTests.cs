using Transcritor.Arquivo;
using Transcritor.Core.Modelos;

namespace Transcritor.Tests;

public class MontadorFrasesTests
{
    /// <summary>Palavras com 0,3 s cada, sem pausa, a partir de <paramref name="inicio"/>.</summary>
    private static List<Palavra> Palavras(double inicio, params string[] textos) =>
        textos.Select((t, i) => new Palavra(" " + t, inicio + (i * 0.3), inicio + (i * 0.3) + 0.3)).ToList();

    private static TranscricaoBruta Bruta(IEnumerable<Palavra> palavras, params SegmentoBruto[] segmentos) =>
        new("en", 100, segmentos, palavras.ToList());

    private static List<string> Textos(TranscricaoBruta bruta) => MontadorFrases.Montar(bruta).Select(f => f.Texto).ToList();

    [Fact]
    public void Texto_vindo_da_legenda_comeca_frase_nova()
    {
        // "leave" (do Whisper, sem pontuação) e "Towel!" (texto da legenda, sem confiança) 0,3 s depois.
        var bruta = Bruta([new Palavra(" for", 150.9, 151.1, 0.9), new Palavra(" a", 151.1, 151.2, 0.9), new Palavra(" leave", 151.2, 151.6, 0.9),
            new Palavra(" Towel!", 151.92, 152.19), new Palavra(" Towel!", 152.19, 152.47)]);

        Assert.Equal(["for a leave", "Towel!", "Towel!"], Textos(bruta));
    }

    [Fact]
    public void Junta_pedacos_de_segmentos_ate_o_fim_da_sentenca()
    {
        // O Whisper cortou a sentença em dois segmentos (caso real do audiolivro).
        var p = Palavras(0, "an", "enterprise", "which", "you", "have", "regarded.", "I", "arrived.");
        var bruta = Bruta(p, new SegmentoBruto(0, 0.6, " an enterprise"), new SegmentoBruto(0.6, 2.4, " which you have regarded. I arrived."));

        var frases = MontadorFrases.Montar(bruta);

        Assert.Equal(["an enterprise which you have regarded.", "I arrived."], frases.Select(f => f.Texto));
        Assert.Equal(6, frases[0].Palavras.Count);
        Assert.Equal(0.15, frases[0].Inicio, 3); // "an" de 0,3 s: começa no fim menos 0,05 + 2 × 0,05 (InicioFrase)
        Assert.Equal(1.8, frases[0].Fim);
        Assert.Equal(2.0, frases[1].Inicio, 3); // "I" de 0,3 s: fim (2,1) menos 0,05 + 1 × 0,05
        Assert.Null(frases[0].Traducao);
    }

    [Fact]
    public void Tira_espacos_das_palavras()
    {
        var frase = Assert.Single(MontadorFrases.Montar(Bruta(Palavras(12.4, "The", "mind", "behind", "Linux"))));

        Assert.Equal("The mind behind Linux", frase.Texto);
        Assert.Equal(["The", "mind", "behind", "Linux"], frase.Palavras.Select(p => p.Texto));
        Assert.Equal(12.5, frase.Inicio, 3); // "The" de 0,3 s: fim menos 0,05 + 3 × 0,05 (InicioFrase)
    }

    [Theory]
    [InlineData("To Mrs. Saville, England.")]
    [InlineData("St. Petersburg, December 11th.")]
    [InlineData("O Sr. Silva chegou.")]
    [InlineData("A Dra. Ana atendeu.")]
    [InlineData("J. R. R. Tolkien wrote it.")]
    [InlineData("Use tools, e.g. hammers.")]
    [InlineData("It costs 3.5 dollars.")]
    public void Nao_corta_em_abreviacao_inicial_ou_numero(string sentenca)
    {
        Assert.Equal([sentenca], Textos(Bruta(Palavras(0, sentenca.Split(' ')))));
    }

    [Theory]
    [InlineData("I said no. Then I left.", "I said no.", "Then I left.")]
    [InlineData("Fomos ao mar. Estava frio.", "Fomos ao mar.", "Estava frio.")]
    [InlineData("Letter 1. To Mrs. Saville.", "Letter 1.", "To Mrs. Saville.")]
    [InlineData("Really? Yes!", "Really?", "Yes!")]
    [InlineData("Ele disse \"oi.\" Depois saiu.", "Ele disse \"oi.\"", "Depois saiu.")]
    public void Corta_no_fim_de_cada_sentenca(string texto, string primeira, string segunda)
    {
        Assert.Equal([primeira, segunda], Textos(Bruta(Palavras(0, texto.Split(' ')))));
    }

    [Fact]
    public void Pausa_longa_fecha_a_frase_mesmo_sem_pontuacao()
    {
        var p = Palavras(0, "sem", "pontuacao").Concat(Palavras(3, "Outra", "fala")).ToList();

        Assert.Equal(["sem pontuacao", "Outra fala"], Textos(Bruta(p)));
    }

    // Malcolm E01: "I" [1,57 s] "never had much faith…" e "Just" [3,24 s] "so you know…" saíam cortadas pela pausa.
    [Theory]
    [InlineData("I", 1.57, "never had much faith.", "I never had much faith.")]
    [InlineData("Just", 3.24, "So you know, I don't cry.", "Just So you know, I don't cry.")]
    [InlineData("That's less than a...", 1.61, "a decade.", "That's less than a... a decade.")]
    public void Pausa_nao_fecha_frase_que_ainda_nao_acabou(string antes, double pausa, string depois, string frase)
    {
        var a = Palavras(0, ("Ok. " + antes).Split(' '));
        var p = a.Concat(Palavras(a[^1].Fim + pausa, depois.Split(' '))).ToList();

        Assert.Equal(["Ok.", frase], Textos(Bruta(p)));
    }

    [Theory]
    [InlineData("Thank you", 1.91, "Hey Dewey.")] // sem ligação e a próxima em maiúscula: outra fala
    [InlineData("I", 5.19, "need you to call me.")] // pausa acima de 4 s
    [InlineData("That's it", 2.94, "Okay, let's take it.")] // "it" não é ligação; a próxima em maiúscula
    public void Pausa_longa_continua_separando(string antes, double pausa, string depois)
    {
        var a = Palavras(0, ("Ok. " + antes).Split(' '));
        var p = a.Concat(Palavras(a[^1].Fim + pausa, depois.Split(' '))).ToList();

        Assert.Equal(3, Textos(Bruta(p)).Count);
    }

    [Fact]
    public void Transcricao_sem_pontuacao_mantem_a_pausa_como_fim()
    {
        var p = Palavras(0, "e", "aí").Concat(Palavras(3, "então", "fala")).ToList();

        Assert.Equal(["e aí", "então fala"], Textos(Bruta(p)));
    }

    [Fact]
    public void Titulo_com_pausa_antes_do_numero_fica_junto_e_sozinho()
    {
        // Audiolivro: "Chapter" [2 s] "Three It was at this point..." (sem ponto depois de "Three").
        var p = Palavras(0, "the", "end.").Concat(Palavras(3, "Chapter")).Concat(Palavras(5.5, "Three", "It", "was", "late."))
            .ToList();

        Assert.Equal(["the end.", "Chapter Three", "It was late."], Textos(Bruta(p)));
    }

    [Theory]
    [InlineData("Chapter 2 It was late.", "Chapter 2")]
    [InlineData("Capítulo três Era tarde.", "Capítulo três")]
    [InlineData("Part IV It was late.", "Part IV")]
    [InlineData("Chapter Twenty-One It was late.", "Chapter Twenty-One")]
    public void Titulo_sem_pontuacao_fecha_antes_da_maiuscula(string texto, string titulo)
    {
        var frases = Textos(Bruta(Palavras(0, texto.Split(' '))));

        Assert.Equal(titulo, frases[0]);
        Assert.Equal(2, frases.Count);
    }

    [Theory]
    [InlineData("Chapter three of the book was long.")]
    [InlineData("It was part one of the plan.")]
    public void Titulo_seguido_de_minuscula_ou_sem_maiuscula_nao_corta(string texto) =>
        Assert.Single(Textos(Bruta(Palavras(0, texto.Split(' ')))));

    [Fact]
    public void Sentenca_longa_e_dividida_na_ultima_virgula_que_cabe()
    {
        // 150 palavras de 0,3 s = 45 s, com uma vírgula aos ~15 s e outra aos ~27 s.
        var textos = Enumerable.Range(0, 150).Select(i => i switch { 49 => "a,", 89 => "b,", 149 => "fim.", _ => "x" }).ToArray();

        var frases = MontadorFrases.Montar(Bruta(Palavras(0, textos)));

        Assert.Equal(2, frases.Count);
        Assert.EndsWith("b,", frases[0].Texto, StringComparison.Ordinal);
        Assert.True(frases[0].Fim - frases[0].Inicio <= MontadorFrases.DuracaoMaxima.TotalSeconds);
        Assert.EndsWith("fim.", frases[1].Texto, StringComparison.Ordinal);
        Assert.Equal(150, frases.Sum(f => f.Palavras.Count));
    }

    [Fact]
    public void Sem_tempo_por_palavra_usa_os_segmentos()
    {
        var bruta = new TranscricaoBruta("en", 5, [new SegmentoBruto(1, 2, " Music"), new SegmentoBruto(3, 4, " ")], []);

        var frase = Assert.Single(MontadorFrases.Montar(bruta));
        Assert.Equal("Music", frase.Texto);
        Assert.Empty(frase.Palavras);
        Assert.Equal(1, frase.Inicio);
    }

    [Theory]
    [InlineData(" So", 10.0, 10.12, 10.0)] // curta: o começo do Whisper fica
    [InlineData(" Well,", 9.5, 10.4, 10.15)] // 0,9 s para 4 letras: esticada sobre o silêncio, começa 0,25 s antes do fim
    public void Primeira_palavra_esticada_comeca_pelo_tamanho_dela(string texto, double inicio, double fim, double esperado)
    {
        var frase = Assert.Single(MontadorFrases.Montar(Bruta([new Palavra(texto, inicio, fim), new Palavra(" yes.", fim, fim + 0.3)])));

        Assert.Equal(esperado, frase.Inicio, 3);
        Assert.Equal(esperado, frase.Palavras[0].Inicio, 3);
    }

    [Fact]
    public void Arredonda_tempos_em_milissegundos()
    {
        var palavra = MontadorFrases.Montar(Bruta([new Palavra(" extraordinary", 0.12345, 0.67891)]))[0].Palavras[0];
        Assert.Equal(0.123, palavra.Inicio);
        Assert.Equal(0.679, palavra.Fim);
    }

    [Fact]
    public void Pedaco_com_hifen_colado_vira_uma_palavra_so()
    {
        // Caso real do Speaches com vocabulário: " Super" + "-G." (sem espaço antes do hífen).
        var bruta = Bruta(
        [
            new Palavra(" standing", 0, 0.5, 0.9),
            new Palavra(" Super", 0.5, 0.8, 0.95),
            new Palavra("-G.", 0.8, 1.1, 0.7),
            new Palavra(" Fazê", 1.2, 1.5, 0.9),
            new Palavra("-lo", 1.5, 1.7),
            new Palavra(" agora.", 1.7, 2.0, 0.9),
        ]);

        var frases = MontadorFrases.Montar(bruta);

        Assert.Equal(["standing Super-G.", "Fazê-lo agora."], frases.Select(f => f.Texto));
        var superG = frases[0].Palavras[1];
        Assert.Equal(("Super-G.", 0.5, 1.1, (double?)0.7), (superG.Texto, superG.Inicio, superG.Fim, superG.Confianca));
        Assert.Equal(0.9, frases[1].Palavras[0].Confianca);
    }

    [Fact]
    public void Sinal_com_espaco_antes_nao_junta()
    {
        var bruta = Bruta(
        [
            new Palavra(" isso", 0, 0.3),
            new Palavra(" -", 0.3, 0.4),
            new Palavra(" -aquilo", 0.4, 0.7),
            new Palavra(" (fim).", 0.8, 1.0),
        ]);

        Assert.Equal(["isso - -aquilo (fim)."], Textos(bruta));
    }

    [Fact]
    public void Numero_sigla_apostrofo_e_porcentagem_colados_viram_uma_palavra()
    {
        // Pedaços reais do Speaches no FLEURS (sem espaço antes = continuação da palavra anterior).
        var bruta = Bruta(
        [
            new Palavra(" Os", 0, 0.2),
            new Palavra(" 1", 0.2, 0.4),
            new Palavra(".400", 0.4, 0.8),
            new Palavra(" do", 0.8, 0.9),
            new Palavra(" U", 0.9, 1.0),
            new Palavra(".S.-China", 1.0, 1.5),
            new Palavra(" d", 1.5, 1.6),
            new Palavra("'água", 1.6, 1.9),
            new Palavra(" com", 1.9, 2.0),
            new Palavra(" 8", 2.0, 2.2),
            new Palavra("%", 2.2, 2.4),
            new Palavra(" e", 2.4, 2.5),
            new Palavra(" 15", 2.5, 2.7),
            new Palavra("-year", 2.7, 2.9),
            new Palavra("-old.", 2.9, 3.1),
        ]);

        var frase = Assert.Single(MontadorFrases.Montar(bruta));

        Assert.Equal("Os 1.400 do U.S.-China d'água com 8% e 15-year-old.", frase.Texto);
        Assert.Equal(9, frase.Palavras.Count);
    }

    [Fact]
    public void Maiuscula_de_palavra_comum_no_meio_comeca_a_fala_de_outra_pessoa()
    {
        // Superman, 3:08 e Derry, 9:20 e 9:22: o Whisper juntou duas pessoas sem pontuação.
        Assert.Equal(
            ["I don't know doing good", "Is that really how you feel?"],
            Textos(Bruta(Palavras(1, "I", "don't", "know", "doing", "good", "Is", "that", "really", "how", "you", "feel?"))));
        Assert.Equal(["What are you doing the root", "He was smoking."], Textos(Bruta(Palavras(1, "What", "are", "you", "doing", "the", "root", "He", "was", "smoking."))));
        Assert.Equal(["I'm a medicine woman", "No, you're not."], Textos(Bruta(Palavras(1, "I'm", "a", "medicine", "woman", "No,", "you're", "not."))));
    }

    [Theory]
    [InlineData("Are you scared of the Kollu?")]
    [InlineData("OH MY GOD WHAT HAPPENED?!")]
    [InlineData("[\"Rock You Like A Hurricane\" continues playing]")]
    [InlineData("I'm sorry that That wasn't supposed to...")]
    [InlineData("I Can deliver you quicker than this.")]
    [InlineData("Today, the Secretary of Defense said he was gonna look.")]
    public void Nome_titulo_e_palavra_repetida_com_maiuscula_nao_cortam(string texto) =>
        Assert.Equal([texto], Textos(Bruta(Palavras(1, texto.Split(' ')))));
}
