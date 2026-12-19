using Transcritor.Dublagem;
using Transcritor.Traducao;

namespace Transcritor.Tests;

public sealed class DublagemRevisaoTests
{
    [Fact]
    public void Nota_da_curta_e_a_media_pesada_pela_chance_de_cada_digito()
    {
        Assert.Equal(4.5, AdaptadorDublagemOllama.LerNota(new Dictionary<string, double> { ["5"] = Math.Log(0.3), ["4"] = Math.Log(0.3), ["Sim"] = 0 })!.Value, 6);
        Assert.Null(AdaptadorDublagemOllama.LerNota(new Dictionary<string, double> { ["Sim"] = 0 }));
    }

    [Fact]
    public void Versoes_curtas_saem_sem_vazia_repetida_nem_contagem()
    {
        Assert.Equal(["Precisa de mim.", "Cê precisa de mim."],
            AdaptadorDublagemOllama.LerOpcoes("""{"curtas":["Precisa de mim. (15)","","Precisa de mim.","Cê precisa de mim."]}"""));
        Assert.Empty(AdaptadorDublagemOllama.LerOpcoes("""{"curtas":["""));
    }

    [Fact]
    public void Versao_curta_com_palavra_abreviada_e_recusada()
    {
        // No Malcolm o modelo encurtou "alimentos sendo descartados" para "Alim. a descartar", e a voz leria "alim".
        Assert.True(RevisaoTraducao.TemAbreviacao("Alim. a descartar"));
        Assert.False(RevisaoTraducao.TemAbreviacao("Vão para quem precisa. Entendido?"));
        Assert.False(RevisaoTraducao.TemAbreviacao("Espera... não vai dar."));
        Assert.True(RevisaoTraducao.TemAbreviacao("Vc me precisa."));
        Assert.True(RevisaoTraducao.TemAbreviacao("Não sei, pq?"));
        Assert.False(RevisaoTraducao.TemAbreviacao("O disco tem 2 TB."));
        Assert.False(Dublador.AceitarCurta("You need me.", "Você precisa de mim.", "Vc me precisa.", 16));
        Assert.False(Dublador.AceitarCurta("food getting dumped", "Alimentos sendo descartados", "Alim. a descartar"));
        Assert.True(Dublador.AceitarCurta("food getting dumped", "Alimentos sendo descartados", "Comida no lixo"));
        Assert.False(Dublador.AceitarCurta( // Derry, 0:09: a voz leu "pelim para o peixe"
            "You needed my help cleaning fish.", "Você precisou de ajuda para limpar o peixe!", "Precisou da minha ajuda p/ limpar o peixe!"));
    }

    [Theory]
    [InlineData("Pele negra como a noite.", "Pele negra, noite.", true)] // Derry, 6:38
    [InlineData("Pele negra como a noite.", "Negra como a noite.", false)]
    [InlineData("Pele negra como a noite.", "Pele bem negra.", false)]
    [InlineData("Não sei como fazer isso.", "Não sei fazer isso.", false)]
    public void Comparacao_sem_a_ligacao_e_recusada(string completa, string curta, bool partida) =>
        Assert.Equal(partida, RevisaoTraducao.ComparacaoPartida(completa, curta));

    [Theory]
    [InlineData("She broke my phone.", "Ela quebrou meu celular.", "Ela quebrou.")]
    [InlineData("Trauma averted.", "Crise evitada.", "Evitada.")]
    [InlineData("Thank you, Kelly.", "Obrigada, Kelly.", "Obrigada.")]
    public void Curta_que_corta_quem_fez_ou_sofreu_a_acao_e_recusada(string original, string completa, string curta)
    {
        Assert.NotEmpty(RevisaoTraducao.PontaCortada(completa, curta));
        Assert.False(Dublador.AceitarCurta(original, completa, curta));
    }

    [Theory]
    [InlineData("So, let's go.", "Então, vamos lá agora.", "Vamos lá agora.")]
    [InlineData("Well, I think so.", "Bom, eu acho que sim.", "Acho que sim.")]
    [InlineData("Is Jamie going to make it?", "Será que o Jamie vai conseguir?", "O Jamie vai conseguir?")]
    [InlineData("She broke my phone.", "Ela quebrou meu celular.", "Quebrou meu celular.")]
    public void Curta_que_tira_so_muleta_da_ponta_ou_reescreve_passa(string original, string completa, string curta)
    {
        Assert.Empty(RevisaoTraducao.PontaCortada(completa, curta));
        Assert.True(Dublador.AceitarCurta(original, completa, curta));
    }

    [Theory]
    [InlineData("You know I'm not going to say that.", "Você sabe que eu não vou dizer isso.", "Sei que não direi isso.")]
    [InlineData("I don't want to go.", "Eu não quero ir.", "Quero ir.")]
    [InlineData("We did it.", "A gente conseguiu.", "Consegui.")]
    [InlineData("I told her.", "Eu contei para ela.", "Você contou para ela.")]
    [InlineData("The root, he was smoking.", "A raiz, ele tava fumando.", "A raiz fumava.")]
    [InlineData("I'm curious.", "Tô curiosa.", "Curiosa.")]
    [InlineData("Camp is near.", "O acampamento tá perto.", "Acampamento perto.")]
    [InlineData("Where's the button?", "Onde está o botão?", "Onde o botão?")]
    [InlineData("I can deliver you quicker than the last ones.", "Posso te entregar mais rápido que os outros.", "Entrego mais rápido que os outros.")]
    [InlineData("The root he was smoking.", "A raiz que ele tava fumando.", "Raiz que ele fumava.")]
    [InlineData("The root he was smoking.", "A raiz que ele tava fumando.", "A raiz que fumava.")]
    [InlineData("Are we really doing this?", "A gente vai mesmo fazer isso?", "Fazer isso mesmo?")]
    [InlineData("Doesn't look so bad.", "Não tá parecendo tão ruim.", "Não parece ruim.")]
    [InlineData("Are we really doing this?", "A gente tá mesmo fazendo isso?", "Estamos fazendo?")]
    [InlineData("took matters into your own hands and decided", "tomar as coisas nas próprias mãos e decidir", "assumiu e decidiu")]
    [InlineData("before you took matters into your own hands and decided", "antes de você tomar as coisas nas mãos e decidir", "assumiu e decidiu")]
    [InlineData("Don't do this.", "Não faça isso.", "Não faça!")]
    [InlineData("And?", "E então?", "E daí?")]
    [InlineData("then you pretend like nothing's wrong.", "Depois finge que nada está errado.", "Finge que nada.")]
    [InlineData("Is that really how you feel?", "É mesmo assim que você se sente?", "Você sente mesmo?")]
    public void Curta_que_troca_negacao_ou_pessoa_e_recusada(string original, string completa, string curta)
    {
        Assert.NotEmpty(RevisaoTraducao.SentidoTrocado(completa, curta));
        Assert.False(Dublador.AceitarCurta(original, completa, curta));
    }

    [Theory]
    [InlineData("Eu não vou dizer isso.", "Não direi isso.")]
    [InlineData("Você sabe que eu não vou.", "Cê sabe que não vou.")]
    [InlineData("Nós vamos conseguir.", "A gente consegue.")]
    [InlineData("Eu nunca disse isso.", "Não disse isso.")]
    [InlineData("Olha, ele disse que não vem.", "Disse que não vem.")]
    [InlineData("Ela quebrou meu celular.", "Quebrou meu celular.")]
    [InlineData("O senhor está me ouvindo?", "Está me ouvindo?")]
    [InlineData("Você quer saber como eu fiz isso?", "Quer saber como fiz?")]
    [InlineData("Você sabe do que eu tava falando?", "Sabe do que falei?")]
    [InlineData("Tomara que a gente possa usar isso.", "Espero que possamos usar isso.")]
    [InlineData("Isso foi fora do assunto.", "Não era pra falar isso.")]
    [InlineData("Eu não tô bravo.", "Não tô bravo.")]
    [InlineData("É, tô parecendo diferente.", "Pareço diferente.")]
    [InlineData("Isso é engraçado?", "Engraçado?")]
    [InlineData("É verdade.", "Verdade.")]
    [InlineData("Onde está o botão?", "Cadê o botão?")]
    [InlineData("tomar as coisas nas mãos e decidir sozinho", "agir e decidir sozinho")]
    [InlineData("É assim que você se sente?", "Se sente assim?")]
    [InlineData("Eles não tão com fome.", "Não tão com fome.")]
    [InlineData("Ela está nos homens que me viram.", "Ela tá nos homens que me viram.")]
    public void Curta_que_mantem_negacao_e_pessoa_passa(string completa, string curta) =>
        Assert.Empty(RevisaoTraducao.SentidoTrocado(completa, curta));

    [Theory]
    [InlineData("It doesn't like this.", "Não gosta disso.", "Não é que não gosta disso.", false)]
    [InlineData("It doesn't like this.", "Não gosta disso.", "Ele não gosta disso.", true)]
    [InlineData("No.", "Não.", "Não, não.", true)]
    public void Longa_que_nega_duas_vezes_e_recusada(string original, string completa, string longa, bool passa) =>
        Assert.Equal(passa, !RevisaoTraducao.NegacaoDobrada(completa, longa) && (longa == "Não, não." || Dublador.AceitarLonga(original, completa, longa, 2)));

    [Theory]
    [InlineData("Those yellow eyes.", "Aqueles olhos amarelos.", "Aqueles são olhos amarelos.", true)]
    [InlineData("Maturin, the great turtle,", "Maturin, a grande tartaruga,", "Maturin, ele é uma grande tartaruga,", true)]
    [InlineData("What do you know?", "Que que você sabe?", "Que é que você sabe?", false)]
    [InlineData("It's my root, my turtle.", "É a minha raiz, a minha tartaruga.", "É a minha raiz, é a minha tartaruga.", false)]
    [InlineData("I'm so happy.", "Tô feliz.", "Eu tô tão feliz.", false)]
    public void Longa_que_vira_afirmacao_e_recusada(string original, string completa, string longa, bool recusa)
    {
        Assert.Equal(recusa, RevisaoTraducao.VirouAfirmacao(completa, longa));
        Assert.False(recusa && Dublador.AceitarLonga(original, completa, longa, 3));
    }

    [Fact]
    public void Loop_da_traducao_e_apontado()
    {
        // Fala de 5:29:58 do curso (dublar.py): a mesma oração 5 vezes.
        const string pt = "Vou verificar o servidor, ver se preciso fazer mais alguma coisa. Vou verificar o servidor, ver se preciso " +
            "fazer mais alguma coisa. Vou verificar o servidor, ver se preciso fazer mais alguma coisa.";

        Assert.Equal(RevisaoTraducao.Repeticao,
            RevisaoTraducao.Problema("And I'm going to go and turn over to the server and see if there's anything else.", pt, null));
    }

    [Fact]
    public void Traducao_que_copia_a_seguinte_e_apontada()
    {
        // 1:22 do curso, traduzido pela lib: a primeira metade trouxe a segunda junto.
        const string esta = "Considere isso se você deseja saber como criar workloads baseados em agentes de forma eficaz, ou se está " +
            "planejando adotar o Claude como seu principal sistema de inteligência artificial, mas é especificamente para engenheiros de software.";
        const string seguinte = "Claude como seu principal sistema de inteligência artificial, mas é especificamente para engenheiros de software.";

        Assert.Equal(RevisaoTraducao.CopiouSeguinte, RevisaoTraducao.Problema(
            "Consider this if you want to know how to effectively build agentic workloads or you're planning to adopt.", esta, seguinte));
    }

    [Theory]
    [InlineData("This is a reasonably long sentence about the exam guide.", "Guia.", RevisaoTraducao.Tamanho)]
    [InlineData("This is a reasonably long sentence about the exam guide.", "Esta é uma frase razoavelmente longa sobre o guia do exame.", null)]
    [InlineData("Okay.", "Certo, então vamos lá.", null)]
    [InlineData("Hello there friend.", "  ", RevisaoTraducao.Vazia)]
    [InlineData("I", "Please provide the Brazilian Portuguese text you would like me to translate.", RevisaoTraducao.RespostaModelo)]
    [InlineData("Oi", "Por favor, forneça o texto que deseja traduzir.", RevisaoTraducao.RespostaModelo)]
    [InlineData("Sim.", "Claro, com certeza absoluta, meu querido amigo de sempre.", RevisaoTraducao.Tamanho)]
    [InlineData("Eu também sinto, mas não pode recusar.", "I'm sorry too, but you can't refuse.", null)]
    public void Tamanho_e_vazio(string original, string traducao, string? esperado) =>
        Assert.Equal(esperado, RevisaoTraducao.Problema(original, traducao, null));

    [Theory]
    [InlineData("But also, everything *about* me is different.", "But also, everything about me is different.")]
    [InlineData("Use o `settings.json` e _não_ o  outro.", "Use o settings.json e não o outro.")]
    [InlineData("Arquivo CLAUDE.md e my_var.", "Arquivo CLAUDE.md e my_var.")]
    public void Marcacao_de_enfase_sai_antes_da_voz(string texto, string esperado) =>
        Assert.Equal(esperado, RevisaoTraducao.ParaFala(texto));

    [Theory]
    [InlineData("Não sei se é crítica.", 0.45, "Não sei.")] // Superman, 0:07
    [InlineData("O secretário de Defesa?", 0.8, "O secretário?")]
    [InlineData("O secretário de Defesa?", 0.3, null)]
    [InlineData("Já é tarde.", 0.6, null)]
    [InlineData("Eu vou, mas depois.", 0.7, "Eu vou.")]
    [InlineData("Tudo bem.", 1, null)]
    public void Fala_interrompida_para_numa_palavra_inteira(string texto, double fracao, string? esperado) =>
        Assert.Equal(esperado, RevisaoTraducao.Interrompida(texto, fracao));

    [Theory]
    [InlineData("Ele vai levá-los", "It'll take you.", "Ele vai levar vocês")] // Derry, 9:45
    [InlineData("Posso libertá-las mais rápido do que os últimos.", "I can deliver you quicker than the last ones.", "Posso libertar vocês mais rápido do que os últimos.")]
    [InlineData("Nenhuma nação tem direito de invadi-lo.", "No nation has the right to invade it.", "Nenhuma nação tem direito de invadi-lo.")]
    [InlineData("Quero vê-los quando sair.", "I want to see them when you leave.", "Quero vê-los quando sair.")]
    public void Enclise_da_legenda_vira_voces_so_com_you_de_objeto(string texto, string original, string esperado) =>
        Assert.Equal(esperado, RevisaoTraducao.LegendaFalada(texto, original));

    [Fact]
    public void Curta_que_perde_o_sujeito_e_recusada()
    {
        const string original = "They sent me here as a baby to save my life.";
        const string completa = "Meus pais me mandaram aqui quando bebê pra salvar minha vida.";
        Assert.False(Dublador.AceitarCurta(original, completa, "Me trouxeram bebê pra salvar minha vida."));
        Assert.True(Dublador.AceitarCurta(original, completa, "Meus pais me mandaram bebê pra salvar minha vida."));
    }

    [Fact]
    public void Curta_que_troca_a_preposicao_pelo_artigo_e_recusada()
    {
        // Superman, 1:20 (dub75): a resposta "Num cacto?" foi encurtada para "Um cacto?". Nas 402 curtas aceitas guardadas
        // em dados/ (Derry, Superman, Malcolm, Thunderbolts) a trava só pega esta.
        Assert.False(Dublador.AceitarCurta("A cactus.", "Num cacto?", "Um cacto?"));
        Assert.True(RevisaoTraducao.PreposicaoPerdida("Vou ficar na casa dela.", "Vou ficar a casa dela."));
        Assert.False(RevisaoTraducao.PreposicaoPerdida("Você sabe do que eu falei?", "Sabe o que eu falei?"));
        Assert.False(RevisaoTraducao.PreposicaoPerdida("e ajudar a fazer do mundo um lugar melhor.", "e ajudar a melhorar o mundo."));
    }

    [Fact]
    public void Curta_que_perde_o_so_e_recusada()
    {
        Assert.False(Dublador.AceitarCurta("We were just hunting.", "Só estávamos caçando.", "Caçávamos."));
        Assert.False(RevisaoTraducao.PerdeuSo("Eu só... já tá tarde.", "Já é tarde."));
        Assert.Equal("Só távamos caçando.", RevisaoTraducao.Enxuta("Só estávamos caçando."));
        Assert.False(Dublador.AceitarLonga(
            "I can deliver you quicker than the last ones.", "Posso libertar vocês mais rápido do que os últimos.", "Posso libertar vocês bem mais rápido do que os últimos.", 3));
    }

    [Theory]
    [InlineData("Você precisa de mim.", null)] // Derry, 0:20
    [InlineData("Você quer falar com ele?", "Quer falar com ele?")]
    [InlineData("Eles disseram isso?", "Disseram isso?")]
    [InlineData("Eles fizeram isso.", null)]
    [InlineData("Eu não tô bravo.", "Não tô bravo.")]
    [InlineData("mas eu questionaria isso.", null)] // Superman, 4:51
    [InlineData("Eu sabia que isso nunca funcionaria.", null)]
    [InlineData("Só tava olhando.", null)]
    [InlineData("Onde está o botão?", "Cadê o botão?")]
    public void Enxuta_so_tira_o_que_o_verbo_ja_diz(string texto, string? esperado) => Assert.Equal(esperado, RevisaoTraducao.Enxuta(texto));

    [Fact]
    public void Curta_que_so_junta_as_palavras_e_recusada() => Assert.False(Dublador.AceitarCurta("Why?", "Por quê?", "Porquê?"));

    [Theory]
    [InlineData("Tá, quem...", "Tá.", "quem")] // Derry, 0:31
    [InlineData("Não foram muitas Por", "Não foram muitas...", "por")] // Superman, 0:07
    [InlineData("Está tudo bem.", "Tá tudo bem.", null)]
    [InlineData("Tudo bom, e você?", "Tudo bem.", null)]
    public void Palavra_depois_da_fala_e_erro_da_voz(string ouvido, string texto, string? esperado) =>
        Assert.Equal(esperado, CriterioAvaliacao.PalavraDepois(ouvido, texto));

    [Theory]
    [InlineData("But we'll be safe.", "Mas estaremos seguros.", "Mas vamos estar seguros.")]
    [InlineData("I'm gonna be happy about this.", "Ficarei feliz por isso.", "Vou ficar feliz por isso.")]
    [InlineData("They will never bow to you.", "Eles nunca se curvarão a você.", "Eles nunca vão se curvar a você.")]
    [InlineData("What do we want?", "O que queremos?", "O que queremos?")]
    [InlineData("I took it off.", "Eu tirei.", "Eu tirei.")]
    [InlineData("You hit a car.", "Você bateu em um carro.", "Você bateu num carro.")]
    [InlineData("Back in an hour.", "Volto em uma hora.", "Volto em uma hora.")]
    public void Futuro_de_legenda_segue_o_do_ingles(string original, string texto, string esperado) =>
        Assert.Equal(esperado, RevisaoTraducao.FalaEscrita(texto, original));

    [Theory]
    [InlineData("E eu o prendi num cacto.", "E eu prendi ele num cacto.")] // Superman, 1:18
    [InlineData("Não estou fugindo dela.", "Não tô fugindo dela.")]
    [InlineData("Está tudo registrado.", "Tá tudo registrado.")]
    [InlineData("Isto é meu, não seu.", "Isso é meu, não seu.")]
    [InlineData("Bem, você entrou ilegalmente num país, metendo-se no meio de uma crise geopolítica.", "Bem, você entrou ilegalmente num país, se metendo no meio de uma crise geopolítica.")]
    [InlineData("Hm?", "Hã?")]
    [InlineData("Eles irão voltar?", "Eles vão voltar?")]
    [InlineData("O senhor irá à festa.", "O senhor irá à festa.")]
    [InlineData("como representante dos Estados Unidos causará problemas.", "como representante dos Estados Unidos vai causar problemas.")]
    [InlineData("Ele se tornará rei e não fará nada.", "Ele vai se tornar rei e não vai fazer nada.")]
    [InlineData("O que será isso? Será que ele vem?", "O que será isso? Será que ele vem?")]
    [InlineData("Você pode recuperá-las, sei que pode.", "Você pode recuperá-las, sei que pode.")]
    [InlineData("Isso a fará feliz e lhe dirá tudo.", "Isso a fará feliz e vai lhe dizer tudo.")]
    [InlineData("Voei com ele para o deserto e eu...", "Voei com ele pro deserto e eu...")]
    [InlineData("Olha para as crianças, para a casa e para outra coisa.", "Olha pras crianças, pra casa e pra outra coisa.")]
    [InlineData("Maneese, vai para casa.", "Maneese, vai pra casa.")]
    [InlineData("Ele o meu pai. Estamos aqui.", "Ele o meu pai. Estamos aqui.")]
    [InlineData("Para!", "Para!")]
    [InlineData("Pare, é... o quê?", "Para, é... o quê?")] // Superman, 2:23
    [InlineData("Espere. Escute o que eu digo.", "Espera. Escuta o que eu digo.")]
    [InlineData("Coma! Coma tudo.", "Come! Come tudo.")]
    [InlineData("Entre.", "Entre.")]
    [InlineData("Coma tudo.", "Come tudo.")] // Derry, 8:57
    [InlineData("Pare de gritar.", "Para de gritar.")]
    [InlineData("Coma Lisa.", "Coma Lisa.")]
    [InlineData("Não pare.", "Não para.")]
    [InlineData("Não deixe que a carne esfrie.", "Não deixa que a carne esfrie.")] // Derry, 8:28
    [InlineData("Eu não pare.", "Eu não pare.")]
    public void Legenda_no_jeito_falado_sem_mudar_o_sentido(string texto, string esperado) =>
        Assert.Equal(esperado, RevisaoTraducao.LegendaFalada(texto));
    [Theory]
    [InlineData("Nada está errado.", "Nada tá errado.")] // Superman, 5:58
    [InlineData("Eu estou aqui. Ele estava lá.", "Eu tô aqui. Ele tava lá.")]
    [InlineData("Está bem.", "Tá bem.")]
    [InlineData("Isto é para você.", "Isto é para você.")]
    public void Estar_da_traducao_sai_no_jeito_falado(string texto, string esperado) =>
        Assert.Equal(esperado, RevisaoTraducao.EstarFalado(texto));

    [Theory]
    [InlineData("Hmm?", true)]
    [InlineData("Huh?", true)]
    [InlineData("Mm-hmm.", true)]
    [InlineData("Uh-huh.", true)]
    [InlineData("Hm.", true)]
    [InlineData("Oh!", false)]
    [InlineData("Hmm, maybe.", false)]
    [InlineData("Hum", true)]
    [InlineData("Him?", false)]
    public void Murmurio_sem_palavra_fica_com_o_som_do_ator(string original, bool murmurio) =>
        Assert.Equal(murmurio, RevisaoTraducao.SoMurmurio(original));


    [Theory]
    [InlineData("Srta. Lane.", "Senhorita Lane.")] // Superman, 0:02
    [InlineData("Ou algum oficial dos EUA antes", "Ou algum oficial dos Estados Unidos antes")] // Superman, 2:55
    [InlineData("Sim, Sr.", "Sim, Senhor.")]
    [InlineData("O que foi, Sra.?", "O que foi, Senhora?")]
    [InlineData("O Sr. e a Sra. Kent", "O Senhor e a Senhora Kent")]
    [InlineData("Dr. Silva e os EUAs", "Dr. Silva e os EUAs")]
    public void Abreviacao_que_a_voz_le_errado_sai_por_extenso(string texto, string esperado) =>
        Assert.Equal(esperado, RevisaoTraducao.ParaFala(texto));

    [Theory]
    [InlineData("Maneese, vai pra casa.", "Maníse, vai pra casa.")] // Derry, 0:22
    [InlineData("Cadê o Reese e a Lee?", "Cadê o Ríse e a Lí?")]
    [InlineData("Veem? Preencha, compreende e reeleja.", "Veem? Preencha, compreende e reeleja.")]
    [InlineData("Leem muito. Reenvie. Compreender é bom.", "Leem muito. Reenvie. Compreender é bom.")]
    [InlineData("Você tem medo dos Kollu?", "Você tem medo dos Kollú?")] // Derry, 1:21
    [InlineData("Tu viu? Meu Deus, chegou. Saiu daqui, Grou.", "Tu viu? Meu Deus, chegou. Saiu daqui, Grou.")]
    [InlineData("Vênu e o urubu.", "Vênu e o urubu.")]
    public void Nome_com_ee_e_escrito_como_se_fala(string texto, string esperado) =>
        Assert.Equal(esperado, RevisaoTraducao.NomesParaVoz(texto));

    [Theory]
    [InlineData("Estamos felizes em tê-lo(a) conosco.", false, null, "Estamos felizes em tê-lo conosco.")]
    [InlineData("Estamos felizes em tê-lo(a) conosco.", true, null, "Estamos felizes em tê-la conosco.")] // dito a uma mulher
    [InlineData("Bem-vindo/a, caro(a) amigo(s)!", true, null, "Bem-vinda, cara amigo!")]
    [InlineData("Bem-vindo/a, caro(a) senhor(a)!", false, null, "Bem-vindo, caro senhor!")]
    [InlineData("Obrigados(as), senhor(a).", true, null, "Obrigadas, senhora.")]
    [InlineData("Ele/Ela.", false, null, "Ele.")]
    [InlineData("Ele/Ela.", true, null, "Ela.")]
    [InlineData("O carro dele/dela a 80 km/h, e/ou o (a pé).", false, null, "O carro dele a 80 km/h, e/ou o (a pé).")]
    [InlineData("Obrigado.", false, true, "Obrigada.")] // a Kelly agradecendo
    [InlineData("Muito obrigada!", false, false, "Muito obrigado!")]
    [InlineData("Obrigado.", false, null, "Obrigado.")]
    [InlineData("Tô curioso.", false, true, "Tô curiosa.")] // Derry, 9:25
    [InlineData("Eu tô muito cansada.", true, false, "Eu tô muito cansado.")]
    [InlineData("Fiquei preocupado.", false, true, "Fiquei preocupada.")]
    [InlineData("Tô curioso.", false, null, "Tô curioso.")]
    [InlineData("Sou soldado.", false, true, "Sou soldado.")]
    [InlineData("Ele tá cansado.", false, true, "Ele tá cansado.")]
    [InlineData("Tô sendo sincera com todo mundo.", false, false, "Tô sendo sincero com todo mundo.")]
    [InlineData("Nós dois, então.", true, true, "Nós duas, então.")] // Derry, 0:26: uma mulher com outra
    [InlineData("Nós dois, então.", false, true, "Nós dois, então.")]
    [InlineData("Como eu tô sendo desonesto?", false, true, "Como eu tô sendo desonesta?")] // Superman, 2:18
    [InlineData("Não sou eu que tô sendo entrevistado, Superman.", false, true, "Não sou eu que tô sendo entrevistada, Superman.")]
    public void Genero_de_quem_ouve_e_de_quem_fala(string texto, bool ouvinteFeminino, bool? falanteFeminino, string esperado) =>
        Assert.Equal(esperado, RevisaoTraducao.Generos(texto, ouvinteFeminino, falanteFeminino));

    [Fact]
    public void Traducao_normal_passa()
    {
        Assert.Null(RevisaoTraducao.Problema(
            "And as always, I provide you a free practice exam.", "E, como sempre, eu ofereço um exame de prática gratuito.",
            "Portanto, se você gosta do conteúdo aqui, a melhor forma de nos apoiar é adquirir os materiais."));
    }

    [Theory]
    [InlineData("Vai desmembrar e arrastar um urso de volta sozinho?", "Vai mesmo arrastar um urso sozinho?", "desmembrar volta")]
    [InlineData("Um por um.", "Por um.", "um")]
    [InlineData("Espantar eles?", "Assustá-los?", "")] // sinônimo: uma palavra no lugar da outra
    [InlineData("Então, agora isso está muito certo mesmo.", "Está certo.", "")] // só muletas, auxiliares e reforços
    [InlineData("Que que isso quer dizer?", "O que quer dizer?", "")] // repetida, mas só gramática
    [InlineData("Nós os dois, então.", "Nós dois, então.", "")]
    public void Ideias_perdidas_sao_as_palavras_de_conteudo_que_somem_sem_outra_no_lugar(string completa, string nova, string perdidas) =>
        Assert.Equal(perdidas, string.Join(' ', RevisaoTraducao.IdeiasPerdidas(completa, nova).Distinct()));

    [Fact]
    public void Versao_curta_precisa_manter_os_termos_tecnicos()
    {
        const string en = "Open the settings.json file and set the model to Claude Sonnet 4.5 for the MCP server.";
        const string pt = "Abra o arquivo settings.json e defina o modelo como Claude Sonnet 4.5 para o servidor MCP.";

        Assert.Empty(RevisaoTraducao.TermosFaltando(en, pt, "No settings.json, use Claude Sonnet 4.5 no servidor MCP."));
        Assert.Equal(["settings.json", "4.5"], RevisaoTraducao.TermosFaltando(en, pt, "Use o Claude Sonnet no servidor MCP."));
    }

    [Theory]
    [InlineData("The western wood.", "A madeira ocidental.", "A floresta ocidental.")]
    [InlineData("It's made of wood.", "É feito de madeira.", "É feito de madeira.")]
    [InlineData("That's mine, not yours.", "Esse é meu, não é seu.", "Isso é meu, não é seu.")]
    [InlineData("Come on, Lois!", "Vai, Lois!", "Qual é, Lois!")]
    [InlineData("Come on, Clark.", "Vamos, Clark, vamos.", "Qual é, Clark.")] // Superman, 5:44
    [InlineData("Come on, we gotta go.", "Vamos, temos que ir.", "Vamos, temos que ir.")]
    [InlineData("Come on!", "Anda!", "Anda!")]
    [InlineData("imaginary interviews with yourself?", "entrevistas imaginárias consigo?", "entrevistas imaginárias com você mesmo?")]
    [InlineData("imaginary interviews with yourself?", "entrevistas imaginárias consigo mesma?", "entrevistas imaginárias com você mesma?")]
    [InlineData("I can't.", "Não consigo.", "Não consigo.")]
    [InlineData("I'm gonna go.", "Eu vou sair.", "Eu vou embora.")]
    [InlineData("I'm gonna go out.", "Eu vou sair.", "Eu vou sair.")]
    [InlineData("Siding with a nation, which is not a friend...", "Tomar o lado de uma nação que não é amiga...", "Tomando o lado de uma nação que não é amiga...")]
    [InlineData("Releasing those doves?", "Soltar as pombas?", "Soltar as pombas?")]
    [InlineData("That's my brother.", "Esse é meu irmão.", "Esse é meu irmão.")]
    public void Erro_de_lingua_que_o_original_denuncia(string original, string traducao, string esperado) =>
        Assert.Equal(esperado, RevisaoTraducao.PeloOriginal(original, traducao));

    [Theory]
    [InlineData("Yes, but you know that's very silly.", "I do.", "Eu acho.", "Eu sei.")]
    [InlineData("You know that's very silly.", "I do?", "Eu acho?", "Eu sei?")]
    [InlineData("Do you think so?", "I don't.", "Não.", "Não, eu não acho.")]
    [InlineData("Do you take this man?", "I do.", "Aceito.", "Aceito.")]
    [InlineData("You know him.", "I do it every day.", "Faço todo dia.", "Faço todo dia.")]
    public void Resposta_curta_repete_o_verbo_da_pergunta(string anterior, string original, string traducao, string esperado) =>
        Assert.Equal(esperado, RevisaoTraducao.RespostaCurta(anterior, original, traducao));

    [Fact]
    public void Longa_nao_acrescenta_tambem() =>
        Assert.False(Dublador.AceitarLonga("replacing one tyrannical regime with another.", "trocou um regime tirânico por outro.", "trocou um regime tirânico por outro também.", 5));

    [Fact]
    public void Curta_nao_volta_a_abreviar_o_tratamento() =>
        Assert.False(Dublador.AceitarCurta("Miss Lane.", "Senhorita Lane.", "Srta. Lane."));

    [Fact]
    public void Bom_de_quem_fala_concorda()
    {
        Assert.Equal("Não sou boa pra relacionamentos.", RevisaoTraducao.Generos("Não sou bom pra relacionamentos.", false, true));
        Assert.Equal("Não sou bom nisso.", RevisaoTraducao.Generos("Não sou bom nisso.", false, false));
        Assert.Equal("Tá bom, tô bom moço.", RevisaoTraducao.Generos("Tá bom, tô bom moço.", false, true));
    }

    [Theory]
    [InlineData("Um...", "Um...", "Hum...")]
    [InlineData("Uh, um...", "Uh, um...", "Hum...")]
    [InlineData("One.", "Um.", "Um.")]
    [InlineData("Um, no.", "Um, não.", "Um, não.")]
    public void Hesitacao_do_ingles_nao_vira_numeral(string original, string traducao, string esperado) =>
        Assert.Equal(esperado, RevisaoTraducao.Hesitacao(original, traducao));

    [Theory]
    [InlineData("Eu não tô bravo.", "Não tô bravo.")]
    [InlineData("Eu fiz.", "Fiz.")]
    [InlineData("Onde tá o botão?", "Cadê o botão?")]
    [InlineData("Bem, você não pode sair.", null)]
    [InlineData("Eles disseram isso?", "Disseram isso?")]
    [InlineData("Ele não tá bravo.", null)]
    [InlineData("Eu só... já tá tarde.", null)]
    [InlineData("Eu não.", null)]
    [InlineData("Você e eu.", null)]
    [InlineData("Nós dois, então.", null)]
    [InlineData("A gente vai mesmo fazer isso?", null)]
    [InlineData("Você tava roubando dinheiro da igreja!", null)]
    public void Enxuta_tira_so_o_pronome_que_o_verbo_ja_diz(string texto, string? esperada) =>
        Assert.Equal(esperada, RevisaoTraducao.Enxuta(texto));
}
