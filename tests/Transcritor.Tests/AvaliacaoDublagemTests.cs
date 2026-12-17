using Microsoft.Extensions.Options;
using Transcritor.Arquivo.Midia;
using Transcritor.Arquivo.Separacao;
using Transcritor.Core.Contratos;
using Transcritor.Core.Erros;
using Transcritor.Core.Modelos;
using Transcritor.Core.Processos;
using Transcritor.Dublagem;

namespace Transcritor.Tests;

public sealed class AvaliacaoDublagemTests : IDisposable
{
    private readonly PastaTemporaria _pasta = new();

    public void Dispose() => _pasta.Dispose();

    private static FalaDublada Fala(int frase, double inicio, double fim, string original = "What are you looking at?",
        string texto = "Que que você tá olhando?", bool encurtada = false, double aceleracao = 1) =>
        new([frase], original, texto, inicio, fim, aceleracao, 0, encurtada, false, null);

    /// <summary>Notas de uma fala medida: naturalidade e geral; a fidelidade conferida (10) e a emoção não avaliada.</summary>
    private static NotasFala Nota(double geral, double? naturalidade = null, bool grave = false, double? emocao = null, double? fidelidade = 10) => new()
    {
        Naturalidade = naturalidade ?? geral, Geral = geral, Fidelidade = fidelidade, Emocao = emocao, ProblemaGrave = grave,
    };

    /// <summary>Fala com problema grave (a liberação é pelos defeitos medidos, não pela nota).</summary>
    private static NotasFala Ruim(double geral) => Nota(geral, grave: true);

    /// <summary>Medidas de uma fala que soa bem: UTMOS 4,4, entonação e intensidade parecidas com as do ator, texto ouvido igual.</summary>
    private static MedidasFala Boa(string texto = "Que que você tá olhando?") => new()
    {
        Dublada = new MedidasAudio { Utmos = 4.4, VozSegundos = 1.5, TomFaixa = 5, IntensidadeFaixa = 8, PausaMaior = 0.1 },
        Original = new MedidasAudio { VozSegundos = 1.4, TomFaixa = 6, IntensidadeFaixa = 9, PausaMaior = 0.1 },
        Transcrito = texto,
        Concordancia = 1,
        SentidoIgual = true,
        SilabasPorSegundo = 5.3,
    };

    // ---- notas a partir das medidas ----------------------------------------------------------------------------

    [Fact]
    public void Fala_boa_tem_notas_altas_e_nenhuma_nota_de_emocao_ou_enfase()
    {
        var n = CriterioAvaliacao.Notas(Fala(0, 0, 1.5), Boa(), null);

        Assert.Equal(8.5, n.Naturalidade); // (4,4 − 1) × 2,5
        Assert.Equal(10, n.Entonacao); // 5 semitons; o esperado é 60% dos 6 do ator, no mínimo 2,5
        Assert.Equal(10, n.Fidelidade);
        Assert.Equal(10, n.Ritmo);
        Assert.Null(n.Emocao); // sem modelo de emoção validado, nada de nota de emoção
        Assert.Null(n.Enfase);
        Assert.False(n.ProblemaGrave);
        Assert.Empty(n.Problemas);
        Assert.True(n.Geral >= 9);
    }

    [Fact]
    public void Voz_monotona_perde_nota_de_monotonia_e_entonacao_mas_nao_de_emocao()
    {
        var m = Boa() with { Dublada = Boa().Dublada! with { TomFaixa = 0.8 } };

        var n = CriterioAvaliacao.Notas(Fala(0, 0, 1.5), m, null);

        Assert.Equal(0, n.SemMonotonia);
        Assert.True(n.Entonacao < 3);
        Assert.Null(n.Emocao);
        Assert.Contains(n.Problemas, p => p.StartsWith("entonação monótona", StringComparison.Ordinal));
        Assert.False(n.ProblemaGrave);
    }

    [Fact]
    public void Entonacao_diferente_da_do_ator_nao_perde_nota_so_a_bem_mais_plana()
    {
        // O ator varia 12 semitons; a dublada, 6. Português e inglês sobem e descem diferente: o esperado é 60% (7,2).
        var m = Boa() with
        {
            Dublada = Boa().Dublada! with { TomFaixa = 6 },
            Original = Boa().Original! with { TomFaixa = 12 },
        };

        Assert.Equal(8.3, CriterioAvaliacao.Notas(Fala(0, 0, 1.5), m, null).Entonacao);
    }

    [Fact]
    public void Fala_curta_nao_tem_entonacao_medida()
    {
        var m = Boa("Ei!") with { Dublada = Boa().Dublada! with { VozSegundos = 0.4, TomFaixa = 0.2 } };

        var n = CriterioAvaliacao.Notas(Fala(0, 0, 0.5, "Hey!", "Ei!"), m, null);

        Assert.Null(n.Entonacao);
        Assert.Null(n.SemMonotonia);
        Assert.Null(n.Intensidade);
        Assert.NotNull(n.Naturalidade);
    }

    [Fact]
    public void Sentido_trocado_e_grave()
    {
        // Malcolm, emoção v4, 0:16: "O que você vê?" no lugar de "Que que você tá olhando?".
        var m = Boa("O que você vê?") with { SentidoIgual = false };

        var n = CriterioAvaliacao.Notas(Fala(8, 16, 17, texto: "O que você vê?"), m, null);

        Assert.True(n.ProblemaGrave);
        Assert.True(n.Fidelidade <= 2);
        Assert.Contains("o texto dublado não tem o sentido do original", n.Problemas);
    }

    [Fact]
    public void Voz_que_nao_diz_o_texto_e_grave()
    {
        var m = Boa() with { Transcrito = "Obrigado.", Concordancia = CriterioAvaliacao.Chrf("Obrigado.", "Que que você tá olhando?") };

        var n = CriterioAvaliacao.Notas(Fala(0, 0, 1.5), m, null);

        Assert.True(m.Concordancia < CriterioAvaliacao.ConcordanciaGrave);
        Assert.True(n.ProblemaGrave);
        Assert.Equal(0, n.Fidelidade);
    }

    [Fact]
    public void Palavra_com_a_silaba_forte_trocada_e_grave_mesmo_com_o_chrF_alto()
    {
        // Malcolm, v34, 3:05: o Whisper ouviu "delegácia" (o usuário, "deledegácia"); o chrF dava fidelidade 10.
        const string texto = "Sou o único filho de vocês que não tem um registro na delegacia.";
        const string ouvido = "Sou o único filho de vocês que não tem um registro na delegácia.";
        var m = Boa(ouvido) with { Concordancia = CriterioAvaliacao.Concordancia(ouvido, texto) };

        var n = CriterioAvaliacao.Notas(Fala(59, 184.01, 186.38, "I'm your only kid without a file at the police station.", texto), m, null);

        Assert.True(m.Concordancia >= CriterioAvaliacao.ConcordanciaDez);
        Assert.True(n.ProblemaGrave);
        Assert.Equal(CriterioAvaliacao.AcentoTrocadoNota, n.Fidelidade);
        Assert.Contains(n.Problemas, p => p.Contains("\"delegácia\"", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("Ele está aqui.", "Ele esta aqui.")]            // palavra curta: o acento muda a palavra
    [InlineData("Você tá olhando o quê?", "O que você está olhando?")]
    [InlineData("A secretaria fechou.", "A secretaria fechou.")]
    [InlineData("Colôno!", "Colono!")] // o acento está na sílaba que já é a forte
    public void Acento_trocado_nao_pega_palavra_curta_nem_texto_igual(string ouvido, string texto) =>
        Assert.Null(CriterioAvaliacao.AcentoTrocado(ouvido, texto));

    [Fact]
    public void Texto_da_amostra_de_referencia_falado_na_voz_e_grave()
    {
        // Testes da entonação (2026-12-06, v39, 0:33): o OmniVoice falou o fim da frase da amostra antes da fala.
        const string texto = "Você vai mesmo colocar a sua mão dentro da mamãe e tirar esse bebê de dentro dela.";
        const string ouvido = "Os materiais do curso, você vai mesmo colocar a sua mão dentro da mãe e tirar esse bebê de dentro dela.";
        var m = Boa(ouvido) with { Concordancia = CriterioAvaliacao.Concordancia(ouvido, texto) };

        var n = CriterioAvaliacao.Notas(Fala(1, 33.29, 37.67, "You're really gonna put your hand inside mom?", texto), m, null);

        Assert.True(m.Concordancia >= CriterioAvaliacao.ConcordanciaGrave); // o chrF sozinho não reprovava
        Assert.True(n.ProblemaGrave);
        Assert.Contains(n.Problemas, p => p.Contains("amostra de referência", StringComparison.Ordinal) && p.Contains("materiais curso", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("Do curso, você vai mesmo colocar a sua mão dentro da mamãe.", "Você vai mesmo colocar a sua mão dentro da mamãe.", "curso")]
    [InlineData("Opcionais do curso. E agora, desta vez, eu quero decidir como a gente comemora.", "E agora, desta vez, eu quero decidir como a gente comemora.", "opcionais curso")]
    [InlineData("É adquirir os materiais opcionais do plasma.", "A TV da vovó era plasma.", "adquirir materiais opcionais")]
    public void Vazamento_da_amostra_aparece_nas_bordas_ou_em_varias_palavras(string ouvido, string texto, string esperadas) =>
        Assert.Equal(esperadas, string.Join(' ', CriterioAvaliacao.VazamentoReferencia(ouvido, texto)));

    [Theory]
    [InlineData("A melhor forma de fazer isso é com calma.", "A melhor forma de fazer isso é com calma.")] // palavra da amostra que está no texto
    [InlineData("Eu acho que essa forma de falar é estranha demais para mim.", "Eu acho que esse jeito de falar é estranho demais para mim.")] // uma só, no meio
    public void Palavra_da_amostra_que_esta_no_texto_ou_sozinha_no_meio_nao_e_vazamento(string ouvido, string texto) =>
        Assert.Empty(CriterioAvaliacao.VazamentoReferencia(ouvido, texto));

    [Theory]
    [InlineData("Ela comprou essa televisão em 2015, tá louco", "Ela comprou essa televisão em 2015, tá louco!", null)]
    [InlineData("Isso deveria ter sido feito do lado de fora e longe do", "Isso deveria ter sido feito do lado de fora e longe do ventilador.", "ventilador")]
    [InlineData("Eu vou pra casa.", "Eu vou pra casa agora.", "agora")]
    [InlineData("Eles foram para lá.", "Eles foram pra lá.", null)] // "lá" curta demais para conferir
    [InlineData("Eu falei com a Annette.", "Eu falei com o Annete.", null)] // nome próprio
    [InlineData("E se vier o Kriptoniano?", "E se vier o kryptoniano?", null)] // o mesmo som, outra grafia
    [InlineData("Não, foi uma parte.", "Não, foi um aparte.", null)]
    [InlineData("Se desce.", "se desse.", null)] // o mesmo som
    [InlineData("O governo não é bem intencionado.", "O governo não é bem-intencionado.", null)]
    [InlineData("Mais grave que machucar as costas num caca?", "Mais grave que machucar as costas num cacto?", "cacto")]
    public void Fim_nao_ouvido(string ouvido, string texto, string? esperada) =>
        Assert.Equal(esperada, CriterioAvaliacao.FimNaoOuvido(ouvido, texto));

    [Fact]
    public void Voz_de_mulher_em_fala_de_homem_e_timbre_que_muda_sao_graves()
    {
        var genero = CriterioAvaliacao.Notas(Fala(0, 0, 1.5), Boa() with { MulherDublada = 0.9, MulherOriginal = 0.05 }, null);
        Assert.True(genero.ProblemaGrave);
        Assert.Contains("voz de mulher numa fala de homem", genero.Problemas);

        var timbre = CriterioAvaliacao.Notas(Fala(0, 0, 1.5), Boa() with { Timbre = 0.2 }, null);
        Assert.True(timbre.ProblemaGrave);

        var incerto = CriterioAvaliacao.Notas(Fala(0, 0, 1.5), Boa() with { MulherDublada = 0.6, MulherOriginal = 0.3, Timbre = 0.7 }, null);
        Assert.False(incerto.ProblemaGrave);
    }

    [Fact]
    public void Ritmo_perde_pela_aceleracao_e_pela_pausa_sobrando_e_aceleracao_demais_e_grave()
    {
        Assert.Equal(8, CriterioAvaliacao.Notas(Fala(0, 0, 1.5, aceleracao: 1.25), Boa(), null).Ritmo);

        var pausa = Boa() with { Dublada = Boa().Dublada! with { PausaMaior = 1.5 } };
        Assert.Equal(6, CriterioAvaliacao.Notas(Fala(0, 0, 1.5), pausa, null).Ritmo); // passa 0,8 s do aceito (0,7)

        Assert.True(CriterioAvaliacao.Notas(Fala(0, 0, 1.5, aceleracao: 1.45), Boa(), null).ProblemaGrave);
    }

    [Fact]
    public void Emocao_so_tem_nota_quando_vem_de_um_modelo()
    {
        Assert.Equal(7, CriterioAvaliacao.Notas(Fala(0, 0, 1.5), Boa(), 7).Emocao);
    }

    [Fact]
    public void Silabas_e_concordancia_do_texto()
    {
        Assert.Equal(8, CriterioAvaliacao.Silabas("Que que você tá olhando?"));
        Assert.Equal(1, CriterioAvaliacao.Chrf("que que você tá olhando", "Que que você tá olhando?"));
        Assert.True(CriterioAvaliacao.Chrf("o que você tá olhando", "Que que você tá olhando?") > 0.8);
        Assert.Equal(0, CriterioAvaliacao.Chrf("", "Oi."));
    }

    [Fact]
    public void Concordancia_nao_conta_forma_falada_nem_nome_proprio_como_erro_da_voz()
    {
        // Malcolm, v21: o Whisper escreve "está" onde a voz diz "tá" e erra os nomes.
        Assert.Equal(1, CriterioAvaliacao.Concordancia("O que você está olhando?", "O que você tá olhando?"));
        Assert.Equal(1, CriterioAvaliacao.Concordancia("Estou feliz.", "Tô feliz."));
        Assert.True(CriterioAvaliacao.Concordancia("Obrigado, Elisabeto.", "Obrigado, Elizabeth.") > 0.95);
        Assert.True(CriterioAvaliacao.Concordancia("Obrigado.", "Que que você tá olhando?") < CriterioAvaliacao.ConcordanciaGrave);
    }

    [Fact]
    public void Partes_da_mesma_frase_sao_conferidas_juntas()
    {
        var falas = new[]
        {
            Fala(0, 0, 1) with { Parte = 1 }, Fala(0, 1, 2) with { Parte = 2 }, Fala(1, 2, 3), Fala(2, 3, 4) with { Parte = 1 }, Fala(3, 4, 5) with { Parte = 1 },
        };

        Assert.Equal(2, AvaliacaoDublagem.FimDaFrase(falas, 0));
        Assert.Equal(3, AvaliacaoDublagem.FimDaFrase(falas, 2));
        Assert.Equal(4, AvaliacaoDublagem.FimDaFrase(falas, 3));
        Assert.Equal(5, AvaliacaoDublagem.FimDaFrase(falas, 4));
    }

    [Fact]
    public void Fala_com_outra_pessoa_por_cima_nao_tem_timbre_nem_genero_medidos()
    {
        var falas = new[] { Fala(0, 0, 2), Fala(1, 1.7, 3), Fala(2, 3, 4) };

        Assert.True(AvaliacaoDublagem.Cruzada(falas, 0));
        Assert.True(AvaliacaoDublagem.Cruzada(falas, 1));
        Assert.False(AvaliacaoDublagem.Cruzada(falas, 2));
    }

    [Theory]
    [InlineData("Quino.", "Kino.")]
    [InlineData("Quai.", "Kwai.")]
    [InlineData("Os Homens Pelas Cabeças", "os homens pelas cabeças.")]
    [InlineData("Hashtag Super Espião", "Hashtag: super espião.")]
    [InlineData("Já Rampur mudou.", "Jarhanpur mudou.")]
    [InlineData("E se vier o Kriptoniano?", "E se vier o kryptoniano?")]
    [InlineData("Hã?", "Ah.")]
    [InlineData("É?", "E?")]
    [InlineData("E o...", "Eu...")]
    public void Grafia_do_Whisper_nao_e_erro_da_voz(string ouvido, string texto) =>
        Assert.True(CriterioAvaliacao.Concordancia(ouvido, texto) >= CriterioAvaliacao.ConcordanciaGrave);

    [Theory]
    [InlineData("Vamos.", "Como?")]
    [InlineData("Valeu.", "Um...")]
    [InlineData("você", "Hum?")]
    [InlineData("Não sei.", "Não sei se é crítica.")]
    [InlineData("Já é, tá? Não.", "Já é tarde.")]
    [InlineData("Bom dia.", "Onde?")]
    public void Palavra_trocada_ou_cortada_continua_grave(string ouvido, string texto) =>
        Assert.True(CriterioAvaliacao.Concordancia(ouvido, texto) < CriterioAvaliacao.ConcordanciaGrave);

    // ---- critério de aprovação -------------------------------------------------------------------------------

    [Fact]
    public void Sem_emocao_avaliada_a_melhor_situacao_e_aprovada_na_parte_acustica()
    {
        var falas = new[] { Fala(0, 0, 2), Fala(1, 3, 4) };

        var r = AvaliacaoDublagem.Julgar(falas, [Nota(8.5), Nota(8)], 8, 1, "medidas");

        Assert.Equal(SituacaoAvaliacao.AprovadaAcustica, r.Situacao);
        Assert.True(r.Liberada);
        Assert.False(r.Aprovada); // nunca "totalmente aprovada" sem a emoção avaliada
        Assert.False(r.EmocaoAvaliada);
        Assert.Null(r.Emocao);
        Assert.Contains("naturalidade e emoção não avaliadas", r.Motivo, StringComparison.Ordinal);
        Assert.Equal(8.33, r.Geral!.Value, 2); // ponderada pela duração: (8,5 × 2 + 8 × 1) / 3
    }

    [Fact]
    public void Com_emocao_avaliada_em_todas_as_falas_a_aprovacao_e_completa()
    {
        var falas = new[] { Fala(0, 0, 2), Fala(1, 3, 4) };

        var r = AvaliacaoDublagem.Julgar(falas, [Nota(9, emocao: 8.5), Nota(9, emocao: 8)], 8, 1, "medidas");

        Assert.Equal(SituacaoAvaliacao.Aprovada, r.Situacao);
        Assert.True(r.Aprovada);
        Assert.Null(r.Motivo);

        var baixa = AvaliacaoDublagem.Julgar(falas, [Nota(9, emocao: 6), Nota(9, emocao: 6)], 8, 1, "medidas");
        Assert.Equal(SituacaoAvaliacao.PrecisaRevisao, baixa.Situacao);
        Assert.Contains("emoção 6,0", baixa.Motivo, StringComparison.Ordinal);

        var parcial = AvaliacaoDublagem.Julgar(falas, [Nota(9, emocao: 9), Nota(9)], 8, 1, "medidas");
        Assert.Equal(SituacaoAvaliacao.AprovadaAcustica, parcial.Situacao); // emoção em só parte das falas não vale
    }

    [Fact]
    public void Naturalidade_baixa_no_UTMOS_so_informa_e_nao_reprova()
    {
        // Calibração (2026-11-29): o UTMOS não acompanhou o ouvido do usuário; ele escolheu liberar pelos defeitos medidos.
        var falas = new[] { Fala(0, 0, 2), Fala(1, 3, 5) };
        var notas = new[] { Nota(9), Nota(6, naturalidade: 5) };

        var r = AvaliacaoDublagem.Julgar(falas, notas, 8, 2, "medidas");

        Assert.Equal(SituacaoAvaliacao.AprovadaAcustica, r.Situacao);
        Assert.Equal(7, r.Naturalidade);
        Assert.Equal(2, r.Tentativa);
        Assert.Equal([false, false], r.Falas.Select(f => f.Reprovada));
    }

    [Fact]
    public void Problema_grave_reprova_mesmo_com_media_alta()
    {
        var falas = Enumerable.Range(0, 10).Select(i => Fala(i, i * 2, (i * 2) + 1.5)).ToList();
        var notas = falas.Select((_, i) => (NotasFala?)Nota(9.5, grave: i == 8)).ToList();

        var r = AvaliacaoDublagem.Julgar(falas, notas, 8, 1, "medidas");

        Assert.False(r.Liberada);
        Assert.Contains("1 fala(s) com problema grave (0:16)", r.Motivo, StringComparison.Ordinal);
    }

    [Fact]
    public void Fidelidade_nao_conferida_impede_a_liberacao()
    {
        var r = AvaliacaoDublagem.Julgar([Fala(0, 0, 2)], [Nota(9, fidelidade: null)], 8, 1, "medidas");

        Assert.Equal(SituacaoAvaliacao.PrecisaRevisao, r.Situacao);
        Assert.Contains("fidelidade não conferida", r.Motivo, StringComparison.Ordinal);
    }

    [Fact]
    public void Fala_sem_medida_impede_a_liberacao()
    {
        var r = AvaliacaoDublagem.Julgar([Fala(0, 0, 2), Fala(1, 3, 5)], [Nota(10), null], 8, 1, "medidas");

        Assert.False(r.Liberada);
        Assert.Contains("sem medida", r.Motivo, StringComparison.Ordinal);

        var nenhuma = AvaliacaoDublagem.Julgar([Fala(0, 0, 2)], [null], 8, 1, "medidas");
        Assert.Equal(SituacaoAvaliacao.NaoAvaliada, nenhuma.Situacao);
    }

    // ---- correções -----------------------------------------------------------------------------------------

    [Fact]
    public void Fala_reprovada_ganha_semente_nova_e_volta_a_completa_se_o_sentido_mudou_no_encurtamento_sem_mudar_a_emocao()
    {
        var falas = new[] { Fala(0, 0, 2), Fala(4, 3, 5, encurtada: true) };
        var notas = new[]
        {
            Nota(9),
            Nota(6, grave: true, fidelidade: 2) with { Problemas = ["o texto dublado não tem o sentido do original"] },
        };
        var avaliacao = AvaliacaoDublagem.Julgar(falas, notas, 8, 1, "medidas");

        var c = Assert.Single(AvaliacaoDublagem.Correcoes(falas, avaliacao, null, 2, 8));

        Assert.Equal((4, 0), (c.Frase, c.Parte));
        Assert.Equal(AvaliacaoDublagem.SementeDaTentativa(2), c.Semente);
        Assert.Null(c.Emocao); // sem modelo de emoção validado, a avaliação não escolhe emoção
        Assert.True(c.SemAdaptar);
        Assert.Equal("o texto dublado não tem o sentido do original", c.Motivo);
    }

    [Fact]
    public void Correcao_que_ja_deu_certo_fica_na_proxima_tentativa()
    {
        // A fala 0 foi corrigida na tentativa 2 e passou; na 3ª ela precisa sair igual (mesma semente, voz do cache).
        var falas = new[] { Fala(0, 0, 2), Fala(1, 3, 5) };
        var anteriores = new[] { new CorrecaoFala(0, 0) { Semente = 2000, Emocao = "sad" }, new CorrecaoFala(1, 0) { Emocao = "angry" } };
        var avaliacao = AvaliacaoDublagem.Julgar(falas, [Nota(9), Ruim(5)], 8, 2, "medidas");

        var c = AvaliacaoDublagem.Correcoes(falas, avaliacao, anteriores, 3, 8);

        Assert.Equal([0, 1], c.Select(x => x.Frase));
        Assert.Equal(2000, c[0].Semente);
        Assert.Equal("angry", c[1].Emocao); // a emoção pedida antes (de ouvido) fica
        Assert.Equal(3000, c[1].Semente);
        Assert.False(c[1].SemAdaptar); // não foi encurtada: o texto fica
    }

    [Fact]
    public void Correcoes_mudam_a_semente_a_emocao_e_a_adaptacao_da_fala_certa()
    {
        var unidades = new List<Dublador.Unidade>
        {
            new([0], 0, 1, "Hi.", "Oi.", null) { Emocao = "happy" },
            new([1], 2, 3, "Look.", "Olha.", null) { Parte = 1 },
            new([1], 3, 4, "Now.", "Agora.", null) { Parte = 2, Emocao = "angry" },
        };

        Dublador.AplicarCorrecoes(unidades, [
            new CorrecaoFala(1, 2) { Emocao = "neutral", Semente = 2000, SemAdaptar = true },
            new CorrecaoFala(7, 0) { Semente = 2000 }, // fala que não existe mais
        ]);

        Assert.Equal("happy", unidades[0].Emocao);
        Assert.Null(unidades[0].Semente);
        Assert.Null(unidades[1].Semente);
        Assert.Null(unidades[2].Emocao);
        Assert.Equal(2000, unidades[2].Semente);
        Assert.True(unidades[2].SemAdaptar);
    }

    // ---- timbre e nomes ----------------------------------------------------------------------------------------

    [Fact]
    public void Timbre_compara_cada_fala_com_as_outras_do_mesmo_personagem()
    {
        var falas = Enumerable.Range(0, 6).Select(i => Fala(i, i * 2, (i * 2) + 1.5) with { Falante = i < 4 ? 0 : 1 }).ToList();
        float[][] vetores =
        [
            [1, 0, 0], [0.9f, 0.1f, 0], [1, 0.1f, 0], [0, 0, 1], // a 4ª fala do personagem 0 mudou de voz
            [0, 1, 0], [0, 1, 0], // personagem 1 com só 2 falas: sem comparação
        ];

        var t = AvaliacaoDublagem.Timbres(falas, vetores);

        Assert.True(t[0] > 0.8);
        Assert.True(t[3] < CriterioAvaliacao.TimbreMinimo);
        Assert.Null(t[4]);
    }

    [Fact]
    public void Genero_de_uma_fala_solta_segue_o_personagem_so_se_a_voz_e_dele()
    {
        var falas = Enumerable.Range(0, 9).Select(i => Fala(i, i * 3, (i * 3) + 2) with { Falante = i < 5 ? 0 : 1 }).ToList();
        float[][] vetores = [[1, 0], [1, 0.1f], [0.9f, 0.1f], [0.1f, 1], [1, 0], [0, 1], [0.1f, 1], [0, 0.9f], [0, 1]];
        // A 3ª fala é do personagem 0, mas o modelo a leu como mulher; a 4ª tem a voz do personagem 1.
        double?[] mulher = [0.02, 0.01, 0.99, 0.98, 0.03, 0.97, 0.99, 0.96, 0.98];

        var g = AvaliacaoDublagem.GeneroDoPersonagem(falas, vetores, mulher);

        Assert.Equal(0.03, g[2]);
        Assert.Equal(0.98, g[3]);
    }

    [Fact]
    public void Trecho_do_ator_nao_entra_na_fala_seguinte()
    {
        // Superman, 2:15: a dublada seguinte atrasou 0,143 s; o ator começou antes do fim dublado desta.
        List<FalaDublada> falas = [Fala(0, 135.91, 136.893), Fala(1, 136.893, 139.043) with { Atraso = 0.143 }];

        Assert.Equal(136.75, AvaliacaoDublagem.JanelaOriginal(falas, 0, 0.05).Ate, 3);
        Assert.Equal(138.95, AvaliacaoDublagem.JanelaOriginal(falas, 1, 0.05).Ate, 3);
    }

    [Fact]
    public void Margem_da_dublada_nao_entra_na_fala_vizinha()
    {
        // Derry, 3:44: a resposta do homem começa onde a pergunta acaba.
        List<FalaDublada> falas = [Fala(0, 223.87, 224.8), Fala(1, 224.835, 225.948), Fala(2, 225.948, 227.331), Fala(3, 227.2, 228)];

        Assert.Equal((224.8, 225.948), AvaliacaoDublagem.JanelaDublada(falas, 1, 0.15));
        Assert.Equal(227.481, AvaliacaoDublagem.JanelaDublada(falas, 2, 0.15).Ate, 3); // cruzada: a margem fica
        Assert.Equal(228.15, AvaliacaoDublagem.JanelaDublada(falas, 3, 0.15).Ate, 3);
    }

    [Theory]
    [InlineData("Onde? Eu não vou.", "Onde?", "Eu não vou dizer isso.", "Onde?")]
    [InlineData("Onde? Vão.", "Onde?", "Eu não vou dizer isso.", "Onde? Vão.")]
    [InlineData("Eu vou.", "Eu vou.", "Eu vou também.", "Eu vou.")]
    public void Comeco_da_fala_seguinte_sai_do_que_foi_ouvido(string ouvido, string texto, string seguinte, string esperado) =>
        Assert.Equal(esperado, CriterioAvaliacao.SemVizinha(ouvido, texto, seguinte));

    [Theory]
    [InlineData("Quais?", "Kwai.", "Kwai.", true)]
    [InlineData("Me Tchig.", "Mitig,", "Mitig,", true)]
    [InlineData("Obrigado.", "Kwai.", "Kwai.", false)]
    [InlineData("Por 1.", "Por um.", "By one.", true)]
    [InlineData("Hum?", "Hm?", "Hmm?", true)]
    [InlineData("Quais?", "Cais.", "Dock.", false)] // traduzida: continua valendo o texto
    public void Palavra_estrangeira_numero_e_interjeicao_nao_reprovam(string ouvido, string texto, string original, bool passa) =>
        Assert.Equal(passa, CriterioAvaliacao.Concordancia(ouvido, texto, original) >= CriterioAvaliacao.ConcordanciaGrave);

    [Fact]
    public void Dublagem_reprovada_vai_para_o_nome_de_revisao()
    {
        Assert.Equal(
            Path.Combine("v", "filme.dublado.pt.revisar.mkv"), DubladorAvaliado.NomeRevisar(Path.Combine("v", "filme.dublado.pt.mkv")));
    }

    // ---- ciclo de tentativas -----------------------------------------------------------------------------------

    /// <summary>Dublador falso: grava a mídia, o relatório e a voz na saída pedida e guarda os pedidos.</summary>
    private sealed class FakeDublador : IDublador
    {
        public List<PedidoDublagem> Pedidos { get; } = [];

        /// <summary>Quantas falas cada dublagem devolve (uma por frase, de 3 em 3 s).</summary>
        public int Frases { get; set; } = 2;

        public async Task<ResultadoDublagem> DublarAsync(PedidoDublagem pedido, IProgress<ProgressoProcessamento>? progresso, CancellationToken cancellationToken)
        {
            Pedidos.Add(pedido);
            await File.WriteAllTextAsync(pedido.Saida!, "tentativa " + Pedidos.Count, cancellationToken);
            await File.WriteAllTextAsync(pedido.Saida + ".dublagem.json", "[]", cancellationToken);
            string? voz = null;
            if (pedido.GuardarVoz)
            {
                voz = pedido.Saida + ".voz.wav";
                await File.WriteAllTextAsync(voz, "voz", cancellationToken);
            }

            return new ResultadoDublagem(pedido.Saida!, pedido.Saida + ".dublagem.json", [.. Enumerable.Range(0, Frases).Select(i => Fala(i, 3 * i, (3 * i) + 2))]) { Voz = voz };
        }
    }

    /// <summary>Avaliação falsa: devolve as notas da lista, uma por tentativa (ou lança a exceção).</summary>
    private sealed class FakeAvaliacao(params Func<PedidoAvaliacao, NotasFala?[]>[] porTentativa) : IAvaliacaoDublagem
    {
        public List<PedidoAvaliacao> Pedidos { get; } = [];

        public Task<ResultadoAvaliacao> AvaliarAsync(PedidoAvaliacao pedido, IProgress<ProgressoProcessamento>? progresso, CancellationToken cancellationToken)
        {
            Pedidos.Add(pedido);
            Assert.True(File.Exists(pedido.Dublada)); // mede o arquivo que acabou de ser gravado
            var notas = porTentativa[Pedidos.Count - 1](pedido);
            return Task.FromResult(AvaliacaoDublagem.Julgar(pedido.Falas, notas, 8, pedido.Tentativa, "fake"));
        }
    }

    private (DubladorAvaliado Dublador, FakeDublador Interno, string Saida) Criar(IAvaliacaoDublagem? avaliacao, Action<OpcoesAvaliacaoDublagem>? ajustar = null)
    {
        var interno = new FakeDublador();
        var opcoes = new OpcoesDublagem();
        ajustar?.Invoke(opcoes.Avaliacao);
        return (new DubladorAvaliado(interno, Options.Create(opcoes), avaliacao), interno, Path.Combine(_pasta.Caminho, "filme.dublado.pt.mkv"));
    }

    private PedidoDublagem Pedido(string saida) =>
        new(Path.Combine(_pasta.Caminho, "filme.mkv"), new ResultadoTranscricao(new InfoArquivo("h", 30, "en"), []), "pt", saida);

    [Fact]
    public async Task Reprovada_e_dublada_de_novo_com_as_correcoes_ate_passar_na_parte_acustica()
    {
        var avaliacao = new FakeAvaliacao(
            _ => [Nota(9), Ruim(5)],
            _ => [Nota(9), Ruim(6)],
            _ => [Nota(9), Nota(8.5)]);
        var (dublador, interno, saida) = Criar(avaliacao);

        var r = await dublador.DublarAsync(Pedido(saida), null, CancellationToken.None);

        Assert.Equal(3, interno.Pedidos.Count);
        Assert.Null(interno.Pedidos[0].Correcoes);
        Assert.Equal(2000, Assert.Single(interno.Pedidos[1].Correcoes!).Semente);
        Assert.Equal(3000, Assert.Single(interno.Pedidos[2].Correcoes!).Semente);
        Assert.All(interno.Pedidos, p => Assert.True(p.GuardarVoz)); // a voz sem a música vai para a avaliação
        Assert.All(avaliacao.Pedidos, p => Assert.EndsWith(".voz.wav", p.VozDublada, StringComparison.Ordinal));
        Assert.All(interno.Pedidos, p => Assert.NotEqual(saida, p.Saida)); // nenhuma tentativa no nome final antes de avaliada

        Assert.Equal(SituacaoAvaliacao.AprovadaAcustica, r.Avaliacao!.Situacao);
        Assert.False(r.Avaliacao.Aprovada);
        Assert.Equal(saida, r.Midia);
        Assert.Equal("tentativa 3", await File.ReadAllTextAsync(saida));
        Assert.True(File.Exists(saida + ".dublagem.json"));
        Assert.False(File.Exists(saida + ".voz.wav"));
        Assert.Contains("\"situacao\": \"aprovadaAcustica\"", await File.ReadAllTextAsync(saida + ".avaliacao.json"), StringComparison.Ordinal);
        Assert.Equal(3, r.Avaliacao.GeralPorTentativa.Count);
        Assert.Empty(Directory.GetDirectories(_pasta.Caminho)); // pasta das tentativas apagada
    }

    [Fact]
    public async Task Aprovada_na_parte_acustica_nao_tenta_de_novo_pela_emocao()
    {
        var avaliacao = new FakeAvaliacao(_ => [Nota(9), Nota(9)]);
        var (dublador, interno, saida) = Criar(avaliacao);

        var r = await dublador.DublarAsync(Pedido(saida), null, CancellationToken.None);

        Assert.Single(interno.Pedidos);
        Assert.True(r.Avaliacao!.Liberada);
    }

    [Fact]
    public async Task Sem_liberacao_em_3_tentativas_a_melhor_vai_para_revisao_e_nada_fica_no_nome_final()
    {
        var avaliacao = new FakeAvaliacao(
            _ => [Ruim(9), Ruim(9)],
            _ => [Nota(7), Ruim(7.5)],
            _ => [Ruim(9.5), Ruim(5)]);
        var (dublador, interno, saida) = Criar(avaliacao);

        var r = await dublador.DublarAsync(Pedido(saida), null, CancellationToken.None);

        Assert.Equal(DubladorAvaliado.TentativasMaximas, interno.Pedidos.Count);
        Assert.Equal(SituacaoAvaliacao.PrecisaRevisao, r.Avaliacao!.Situacao);
        Assert.Equal(2, r.Avaliacao.Tentativa); // a de menos falas graves, mesmo com nota geral menor
        Assert.False(File.Exists(saida));
        Assert.Equal(DubladorAvaliado.NomeRevisar(saida), r.Midia);
        Assert.Equal("tentativa 2", await File.ReadAllTextAsync(r.Midia));
        Assert.Contains("precisaRevisao", await File.ReadAllTextAsync(r.Midia + ".avaliacao.json"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Nunca_passa_de_3_tentativas_mesmo_configurado_com_mais()
    {
        // A nota sobe a cada tentativa (avança), mas para na 3ª.
        var avaliacao = new FakeAvaliacao(Enumerable.Range(3, 5).Select(n => (Func<PedidoAvaliacao, NotasFala?[]>)(_ => [Ruim(n), Ruim(n)])).ToArray());
        var (dublador, interno, saida) = Criar(avaliacao, o => o.Tentativas = 5);

        await dublador.DublarAsync(Pedido(saida), null, CancellationToken.None);

        Assert.Equal(3, interno.Pedidos.Count);
    }

    [Fact]
    public async Task Refeita_que_nao_avancou_nao_tenta_a_terceira()
    {
        // Como na v22 do Malcolm: as mesmas falas graves e a nota geral quase igual na 2ª tentativa.
        var avaliacao = new FakeAvaliacao(_ => [Nota(9), Ruim(5)], _ => [Nota(9), Ruim(5)], _ => [Nota(9), Nota(9)]);
        var (dublador, interno, saida) = Criar(avaliacao);

        var r = await dublador.DublarAsync(Pedido(saida), null, CancellationToken.None);

        Assert.Equal(2, interno.Pedidos.Count);
        Assert.Equal(SituacaoAvaliacao.PrecisaRevisao, r.Avaliacao!.Situacao);
        Assert.Equal(2, r.Avaliacao.GeralPorTentativa.Count);
    }

    [Fact]
    public async Task Refeita_com_alguma_fala_melhor_tenta_a_terceira()
    {
        // 2ª tentativa: a fala 1 melhora e a 2 piora; no todo nada avança (mesmo número de graves), mas a 3ª vale a pena,
        // e as duas ganham semente nova (a que piorou não volta à versão reprovada).
        var avaliacao = new FakeAvaliacao(
            _ => [Nota(9), Ruim(5), Ruim(6)],
            _ => [Nota(9), Ruim(6), Ruim(4)],
            _ => [Nota(9), Nota(9), Ruim(6)]);
        var (dublador, interno, saida) = Criar(avaliacao);
        interno.Frases = 3;

        await dublador.DublarAsync(Pedido(saida), null, CancellationToken.None);

        Assert.Equal(3, interno.Pedidos.Count);
        Assert.All(interno.Pedidos[2].Correcoes!, c => Assert.Equal(3000, c.Semente));
    }

    [Theory]
    [InlineData("Quino.", "Kino,", true)]
    [InlineData("Está.", "Tá.", true)]
    [InlineData("Pequeno.", "Kino,", false)]
    [InlineData("Sempre.", "Senta.", false)]
    [InlineData("", "Nada.", false)]
    public void Mesmo_som_com_outra_escrita(string ouvido, string texto, bool esperado) =>
        Assert.Equal(esperado, CriterioAvaliacao.MesmoSom(ouvido, texto));

    [Fact]
    public void Folga_poe_silencio_em_volta_da_fala()
    {
        var (amostras, taxa) = VozGerada.Ler(AvaliacaoDublagem.ComFolga(VozGerada.Escrever([.. Enumerable.Repeat((short)500, 1600)], 16000)));

        Assert.Equal(1600 + 12800, amostras.Length);
        Assert.Equal((0, 500, 500, 0), (amostras[(int)(0.3 * taxa) - 1], amostras[(int)(0.3 * taxa)], amostras[6399], amostras[6400]));
    }

    [Theory]
    [InlineData("Não sou curandeira", "Sou curandeira.", "nao")]
    [InlineData("Diz nossa aldeia precisa de carne.", "Nossa aldeia precisa de carne.", "diz")]
    [InlineData("Se eu estou criando uma distração.", "Eu tô criando uma... distração.", "se")]
    [InlineData("Eu não vou poder.", "Não vou poder.", null)]
    [InlineData("A nossa.", "Nossa.", null)]
    [InlineData("É minhas ações?", "Minhas ações?", null)]
    [InlineData("Não sei.", "Não sei.", null)]
    [InlineData("RKA4JL – Você vai esquartejar um urso sozinha?", "Você vai esquartejar um urso sozinha?", null)] // crédito que o Whisper inventa
    [InlineData("Não sou médica", "Sou curandeira.", null)]
    public void Palavra_a_mais_antes_da_fala_aparece(string ouvido, string texto, string? esperada) =>
        Assert.Equal(esperada, CriterioAvaliacao.PalavraAntes(ouvido, texto));

    [Fact]
    public void Versao_da_fala_aprovada_ganha_e_entre_reprovadas_a_de_menos_problemas()
    {
        var aprovada = new VersaoFala(null, Nota(8.5), false, 1);
        var reprovada = new VersaoFala(null, Ruim(9), true, 2);
        Assert.True(AvaliacaoDublagem.FalaMelhor(aprovada, reprovada));
        Assert.False(AvaliacaoDublagem.FalaMelhor(reprovada, aprovada));
        var umProblema = new VersaoFala(null, Ruim(5) with { Problemas = ["a"] }, true, 1);
        var doisProblemas = new VersaoFala(null, Ruim(7) with { Problemas = ["a", "b"] }, true, 2);
        Assert.True(AvaliacaoDublagem.FalaMelhor(umProblema, doisProblemas));
        Assert.False(AvaliacaoDublagem.FalaMelhor(umProblema, umProblema)); // empate não conta como melhora
    }

    [Fact]
    public async Task Avaliador_fora_do_ar_deixa_a_dublagem_para_revisao()
    {
        var avaliacao = new FakeAvaliacao(_ => throw new ServicoIndisponivelException("O medidor não respondeu."));
        var (dublador, interno, saida) = Criar(avaliacao);

        var r = await dublador.DublarAsync(Pedido(saida), null, CancellationToken.None);

        Assert.Single(interno.Pedidos);
        Assert.Equal(SituacaoAvaliacao.NaoAvaliada, r.Avaliacao!.Situacao);
        Assert.Equal("O medidor não respondeu.", r.Avaliacao.Motivo);
        Assert.False(File.Exists(saida));
        Assert.True(File.Exists(DubladorAvaliado.NomeRevisar(saida)));
    }

    [Fact]
    public async Task Avaliacao_desligada_tambem_nao_libera_a_dublagem()
    {
        var (dublador, _, saida) = Criar(new FakeAvaliacao(), o => o.Ligada = false);

        var r = await dublador.DublarAsync(Pedido(saida), null, CancellationToken.None);

        Assert.Equal(SituacaoAvaliacao.NaoAvaliada, r.Avaliacao!.Situacao);
        Assert.False(File.Exists(saida));
    }

    [Fact]
    public async Task Liberada_apaga_a_versao_de_revisao_antiga()
    {
        var (dublador, _, saida) = Criar(new FakeAvaliacao(_ => [Nota(9), Nota(9)]));
        var revisar = DubladorAvaliado.NomeRevisar(saida);
        await File.WriteAllTextAsync(revisar, "velha");
        await File.WriteAllTextAsync(revisar + ".avaliacao.json", "{}");

        await dublador.DublarAsync(Pedido(saida), null, CancellationToken.None);

        Assert.True(File.Exists(saida));
        Assert.False(File.Exists(revisar));
        Assert.False(File.Exists(revisar + ".avaliacao.json"));
    }

    // ---- avaliação de uma dublagem gravada ---------------------------------------------------------------------

    /// <summary>Medidor falso: guarda os pedidos e devolve medidas de uma fala que soa bem.</summary>
    private sealed class FakeMedidor : IMedidorVoz, IDescarregavel
    {
        public List<IReadOnlyList<AudioParaMedir>> Pedidos { get; } = [];

        public int Descargas { get; private set; }

        public string Identificador => "fake-medidor";

        public Task<IReadOnlyList<MedidasAudio>> MedirAsync(IReadOnlyList<AudioParaMedir> audios, CancellationToken cancellationToken)
        {
            Pedidos.Add(audios);
            return Task.FromResult<IReadOnlyList<MedidasAudio>>([Boa().Dublada!, Boa().Original!]);
        }

        public Task DescarregarAsync(CancellationToken cancellationToken)
        {
            Descargas++;
            return Task.CompletedTask;
        }
    }

    private sealed class FakeAdaptadorSentido(bool? igual) : IAdaptadorDublagem
    {
        public List<PedidoSentido> Pedidos { get; } = [];

        public string Identificador => "fake-adaptador";

        public Task<string> EncurtarAsync(PedidoEncurtar pedido, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<string>?> DividirAsync(PedidoDividir pedido, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<bool?> ConferirSentidoAsync(PedidoSentido pedido, CancellationToken cancellationToken)
        {
            Pedidos.Add(pedido);
            return Task.FromResult(igual);
        }
    }

    private sealed class FakeSeparador : ISeparadorVoz
    {
        public List<string> Entradas { get; } = [];

        public string Identificador => "fake-separador";

        public Task SepararAsync(string wavEntrada, string wavSaida, Action<double>? aoAvancar, CancellationToken cancellationToken)
        {
            Entradas.Add(wavEntrada);
            File.WriteAllBytes(wavSaida, [1, 2, 3]);
            return Task.CompletedTask;
        }
    }

    private static TranscricaoBruta Ouvido(string texto) => new("pt", 2, [new SegmentoBruto(0, 2, texto)], []);

    /// <summary>ffmpeg falso: o PCM extraído (ou o WAV recortado) tem 20 s de silêncio a 16 kHz.</summary>
    private static FakeExecutorProcesso Ffmpeg() => new((_, args, _) =>
    {
        File.WriteAllBytes(args[^1], new byte[20 * AvaliacaoDublagem.Taxa * 2]);
        return new ResultadoProcesso(0, "", "");
    });

    private AvaliacaoDublagem CriarAvaliacao(
        IMedidorVoz medidor, FakeExecutorProcesso? executor = null, IMotorTranscricao? transcricao = null, IAdaptadorDublagem? adaptador = null,
        ISeparadorVoz? separador = null)
    {
        var opcoes = new OpcoesDublagem { PastaCache = Path.Combine(_pasta.Caminho, "cache") };
        return new AvaliacaoDublagem(
            medidor, new FakeConversor(new InfoMidia(20, "matroska", 2, ["por", "eng"])), new FfmpegDublagem(executor ?? Ffmpeg(), Opcoes.Arquivo()),
            Options.Create(opcoes), separador, null, transcricao, adaptador);
    }

    [Fact]
    public async Task O_texto_da_legenda_nao_passa_pela_conferencia_do_sentido()
    {
        var adaptador = new FakeAdaptadorSentido(false);
        var falas = new[] { Fala(0, 1, 2, "A very small amount.", "Brevemente.") with { DaLegenda = true }, Fala(1, 3, 5) };

        var r = await CriarAvaliacao(new FakeMedidor(), Ffmpeg(), new FakeMotor(Ouvido("Brevemente.")), adaptador).AvaliarAsync(
            new PedidoAvaliacao("filme.mkv", "d.mkv", "en", "pt", falas) { VozDublada = _pasta.Arquivo("d.mkv.voz.wav", "x") }, null, CancellationToken.None);

        Assert.Single(adaptador.Pedidos); // só a fala com a tradução automática
        Assert.True(r.Falas[0].Notas!.Medidas!.SentidoIgual);
        Assert.False(r.Falas[1].Notas!.Medidas!.SentidoIgual);
    }

    [Fact]
    public async Task Mede_a_voz_do_ator_na_faixa_do_idioma_falado_e_a_voz_dublada_guardada_pelo_dublar()
    {
        var medidor = new FakeMedidor();
        var executor = Ffmpeg();
        var voz = _pasta.Arquivo("d.mkv.voz.wav", "x");
        var adaptador = new FakeAdaptadorSentido(true);
        var falas = new[] { Fala(0, 1, 2, "Hi.", "Oi."), Fala(1, 3, 5) };

        var r = await CriarAvaliacao(medidor, executor, new FakeMotor(Ouvido("Que que você tá olhando?")), adaptador).AvaliarAsync(
            new PedidoAvaliacao("filme.mkv", "d.mkv", "en", "pt", falas) { VozDublada = voz }, null, CancellationToken.None);

        Assert.Contains("0:a:1", executor.Chamadas[0].Argumentos); // "eng" é a 2ª faixa do original
        Assert.Contains(voz, executor.Chamadas[1].Argumentos); // a voz dublada sem a música
        Assert.Equal(2, medidor.Pedidos.Count);
        Assert.Equal(1, medidor.Descargas); // sai da GPU antes da próxima etapa
        Assert.True(medidor.Pedidos[1][0].Naturalidade); // UTMOS só na dublada
        Assert.False(medidor.Pedidos[1][1].Naturalidade);
        Assert.Equal(44 + (int)Math.Round(2.3 * AvaliacaoDublagem.Taxa) * 2, medidor.Pedidos[1][0].Wav.Length); // 3 a 5 s com margem de 0,15
        Assert.Equal(new PedidoSentido("Hi.", "Oi.", "en", "pt"), adaptador.Pedidos[0]);

        var meio = r.Falas[1].Notas!;
        Assert.Equal("Que que você tá olhando?", meio.Medidas!.Transcrito);
        Assert.Equal(1, meio.Medidas.Concordancia);
        Assert.True(meio.Medidas.SentidoIgual);
        Assert.Contains("criterio", r.Juiz, StringComparison.Ordinal);
        Assert.True(r.Falas[0].Notas!.Medidas!.Concordancia < CriterioAvaliacao.ConcordanciaGrave); // "Oi." ouvido como a outra fala
        Assert.Equal(SituacaoAvaliacao.PrecisaRevisao, r.Situacao);
    }

    [Fact]
    public async Task Sem_transcricao_local_a_fidelidade_fica_sem_conferir_e_a_dublagem_nao_e_liberada()
    {
        var r = await CriarAvaliacao(new FakeMedidor(), adaptador: new FakeAdaptadorSentido(true)).AvaliarAsync(
            new PedidoAvaliacao("filme.mkv", "d.mkv", "en", "pt", [Fala(0, 1, 2)]), null, CancellationToken.None);

        Assert.Null(r.Falas[0].Notas!.Fidelidade);
        Assert.Equal(SituacaoAvaliacao.PrecisaRevisao, r.Situacao);
        Assert.Contains("fidelidade não conferida", r.Motivo, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Fala_igual_nao_e_medida_de_novo_e_a_voz_do_ator_e_separada_uma_vez_so()
    {
        var medidor = new FakeMedidor();
        var separador = new FakeSeparador();
        var midia = _pasta.Arquivo("filme.mkv", "original");
        var d1 = _pasta.Arquivo("d1.mkv", "dublada 1");
        var d2 = _pasta.Arquivo("d2.mkv", "dublada 2");
        var avaliacao = CriarAvaliacao(medidor, transcricao: new FakeMotor(Ouvido("Que que você tá olhando?")), separador: separador);
        var falas = new[] { Fala(0, 1, 2), Fala(1, 3, 5) };

        var r = await avaliacao.AvaliarAsync(new PedidoAvaliacao(midia, d1, "en", "pt", falas), null, CancellationToken.None);
        await avaliacao.AvaliarAsync(new PedidoAvaliacao(midia, d2, "en", "pt", falas) { Tentativa = 2 }, null, CancellationToken.None);

        Assert.Equal(2, medidor.Pedidos.Count); // o áudio é o mesmo: a 2ª tentativa vem do cache
        Assert.Equal(3, separador.Entradas.Count); // ator 1 vez (cache) + a dublada nas 2 tentativas
        Assert.Equal(SituacaoAvaliacao.AprovadaAcustica, r.Situacao);
    }

    [Fact]
    public async Task Medidor_fora_do_ar_derruba_a_avaliacao_para_a_dublagem_ir_para_revisao()
    {
        var medidor = new MedidorForaDoAr();

        await Assert.ThrowsAsync<ServicoIndisponivelException>(() => CriarAvaliacao(medidor).AvaliarAsync(
            new PedidoAvaliacao("filme.mkv", "d.mkv", "en", "pt", [Fala(0, 1, 2)]), null, CancellationToken.None));
    }

    private sealed class MedidorForaDoAr : IMedidorVoz
    {
        public string Identificador => "fora";

        public Task<IReadOnlyList<MedidasAudio>> MedirAsync(IReadOnlyList<AudioParaMedir> audios, CancellationToken cancellationToken) =>
            throw new ServicoIndisponivelException("O medidor não respondeu.");
    }

    // ---- cliente do serviço e arquivos -------------------------------------------------------------------------

    [Fact]
    public void Le_a_resposta_do_modelo_que_confere_o_sentido()
    {
        Assert.False(Traducao.AdaptadorDublagemOllama.LerSentido("""{"same_meaning": false, "reason": "asks what he sees"}"""));
        Assert.True(Traducao.AdaptadorDublagemOllama.LerSentido("""{"same_meaning": true, "reason": "ok"}"""));
        Assert.Null(Traducao.AdaptadorDublagemOllama.LerSentido("não é json"));
        Assert.Null(Traducao.AdaptadorDublagemOllama.LerSentido("""{"reason": "?"}"""));
    }

    [Fact]
    public async Task Cliente_manda_os_audios_e_le_as_medidas()
    {
        var handler = new FakeHttpHandler((_, _) => FakeHttpHandler.Json("""
            {"medidas":[{"utmos":4.12,"voz_segundos":1.5,"tom_mediana_hz":180.2,"tom_faixa_st":4.5,"tom_desvio_st":1.6,
              "intensidade_faixa_db":7.1,"pausa_maior_s":0.2,"silencio_fracao":0.1},
             {"utmos":null,"voz_segundos":0,"tom_mediana_hz":null,"tom_faixa_st":null,"tom_desvio_st":null,
              "intensidade_faixa_db":null,"pausa_maior_s":null,"silencio_fracao":null}],"segundos":0.3,"vram_mib":900}
            """));
        var cliente = new ClienteAvaliador(
            new HttpClient(handler) { BaseAddress = new Uri("http://avaliador.test:8005/") }, Options.Create(new OpcoesDublagem()));

        var m = await cliente.MedirAsync([new AudioParaMedir([1], true), new AudioParaMedir([2, 3], false)], CancellationToken.None);

        Assert.Equal(4.12, m[0].Utmos);
        Assert.Equal(4.5, m[0].TomFaixa);
        Assert.Equal(0, m[1].VozSegundos);
        Assert.Null(m[1].Utmos);
        Assert.Equal("http://avaliador.test:8005/medir", handler.Recebidas[0].Requisicao.RequestUri!.ToString());
        using var corpo = System.Text.Json.JsonDocument.Parse(handler.Recebidas[0].Corpo);
        var audios = corpo.RootElement.GetProperty("audios").EnumerateArray().ToList();
        Assert.Equal("AQ==", audios[0].GetProperty("wav").GetString());
        Assert.True(audios[0].GetProperty("utmos").GetBoolean());
        Assert.False(audios[1].GetProperty("utmos").GetBoolean());
    }

    [Fact]
    public async Task Relatorio_e_avaliacao_gravados_se_leem_de_volta()
    {
        var relatorio = _pasta.Arquivo("d.mkv.dublagem.json", """
            [ { "frases": [3], "original": "Hi.", "texto": "Oi.", "inicio": 1.5, "fim": 2.1, "aceleracao": 1.0, "atraso": 0.1,
                "encurtada": false, "cortada": false, "revisao": null, "parte": 2, "emocao": "happy" } ]
            """);

        var falas = await JsonDublagem.LerFalasAsync(relatorio, CancellationToken.None);

        var f = Assert.Single(falas);
        Assert.Equal([3], f.Frases);
        Assert.Equal(2, f.Parte);
        Assert.Equal("happy", f.Emocao);

        var notas = CriterioAvaliacao.Notas(f, Boa("Oi.") with { SentidoIgual = false }, null);
        var a = AvaliacaoDublagem.Julgar(falas, [notas], 8, 2, "medidas") with { GeralPorTentativa = [5.5, 6] };
        var arquivo = _pasta.Arquivo("d.mkv.avaliacao.json", JsonDublagem.SerializarAvaliacao(a));
        var lida = (await JsonDublagem.LerAvaliacaoAsync(arquivo, CancellationToken.None))!;
        var texto = await File.ReadAllTextAsync(arquivo);
        Assert.Contains("\"aprovada\": false", texto, StringComparison.Ordinal);
        Assert.Contains("\"emocaoAvaliada\": false", texto, StringComparison.Ordinal);
        Assert.Equal(SituacaoAvaliacao.PrecisaRevisao, lida.Situacao);
        Assert.False(lida.Liberada);
        Assert.Equal(a.Motivo, lida.Motivo);
        Assert.True(lida.Falas[0].Notas!.ProblemaGrave);
        Assert.False(lida.Falas[0].Notas!.Medidas!.SentidoIgual);
        Assert.Equal([5.5, 6], lida.GeralPorTentativa);
    }
}
