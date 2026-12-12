using Transcritor.Core.Atuacao;
using Transcritor.Core.Contratos;

namespace Transcritor.Tests;

public sealed class MapaAtuacaoTests
{
    private static readonly NormalPersonagem Normal = new(90, -30);

    /// <summary>
    /// Fala sintética de 2 s (50 quadros): "eu falei não" com pausa de 0,4 s entre "falei" e "não"; "não" mais alto,
    /// mais agudo e mais longo.
    /// </summary>
    private static (QuadrosVoz, PalavraTempo[]) Fala(double somaTom = 0, double somaNivel = 0)
    {
        var tom = new double?[50];
        var nivel = new double[50];
        for (var k = 0; k < 50; k++)
        {
            var t = k / 25.0;
            var naoFinal = t >= 1.2;
            var pausa = t >= 0.8 && t < 1.2;
            nivel[k] = pausa ? -70 : (naoFinal ? -24 : -30) + somaNivel;
            tom[k] = pausa ? null : (naoFinal ? 95 : 90) + somaTom;
        }

        PalavraTempo[] palavras = [new("eu", 0, 0.3), new("falei", 0.3, 0.8), new("não", 1.2, 2.0)];
        return (new QuadrosVoz(tom, nivel), palavras);
    }

    [Fact]
    public void Acha_a_pausa_pela_energia_e_a_palavra_antes_dela()
    {
        var (q, p) = Fala();
        var m = MapaDeAtuacao.Construir(q, p, Normal);
        var pausa = Assert.Single(m.Medidas.Pausas);
        Assert.Equal(0.8, pausa.Inicio);
        Assert.Equal(0.4, pausa.Duracao);
        Assert.Equal(1, pausa.DepoisDaPalavra); // depois de "falei"
        Assert.Equal(0.5, Assert.Single(m.Instrucoes.Pausas)); // meio da pausa no meio da fala
    }

    [Fact]
    public void A_palavra_mais_alta_aguda_e_longa_e_a_enfase()
    {
        var (q, p) = Fala();
        var m = MapaDeAtuacao.Construir(q, p, Normal);
        Assert.Equal(2, m.Instrucoes.PalavraEnfase);
        Assert.Equal("não", m.Instrucoes.TextoEnfase);
        Assert.Equal(5, m.Palavras[2].Tom);
        Assert.Equal(0, m.Palavras[0].Tom);
        Assert.Equal(6, m.Palavras[2].Volume);
    }

    [Fact]
    public void Progresso_do_texto_sobe_com_as_letras_e_para_na_pausa()
    {
        var (q, p) = Fala();
        var c = MapaDeAtuacao.Construir(q, p, Normal).Instrucoes.Curva;
        Assert.Equal(50, c.Progresso.Count);
        Assert.True(c.Progresso.Zip(c.Progresso.Skip(1)).All(x => x.Second >= x.First));
        Assert.Equal(c.Progresso[21], c.Progresso[28]); // dentro da pausa não avança
        Assert.True(c.Pausa[25] && !c.Pausa[10]);
        Assert.InRange(c.Progresso[19], 0.5, 0.75); // fim de "falei": 7 de 10 letras
        Assert.Null(c.Tom[25]);
        Assert.Equal(0, c.Tom[0]);
    }

    [Fact]
    public void Grito_e_normal_sao_jeitos_de_falar_com_confianca()
    {
        var (q, p) = Fala(somaTom: 6, somaNivel: 9);
        var grito = MapaDeAtuacao.Construir(q, p, Normal).Interpretacao;
        Assert.Equal(ComportamentoVocal.Grito, grito.Comportamento);
        Assert.InRange(grito.ConfiancaComportamento, 0.5, 1);
        Assert.True(grito.Intensidade > 0.5);

        (q, p) = Fala();
        var normal = MapaDeAtuacao.Construir(q, p, Normal).Interpretacao;
        Assert.Equal(ComportamentoVocal.Normal, normal.Comportamento);
        Assert.Null(normal.Valencia); // sem classificador de emoção, sem valência
    }

    [Fact]
    public void Sem_som_bastante_fica_indeterminado()
    {
        var q = new QuadrosVoz([90, 90], [-30, -30]);
        var m = MapaDeAtuacao.Construir(q, [new("oi", 0, 0.08)], Normal);
        Assert.Equal(ComportamentoVocal.Indeterminado, m.Interpretacao.Comportamento);
        Assert.Null(m.Instrucoes.PalavraEnfase);
    }

    [Fact]
    public void Valencia_e_excitacao_vem_das_emocoes_do_classificador()
    {
        var (q, p) = Fala();
        var raiva = MapaDeAtuacao.Construir(q, p, Normal, new Dictionary<string, double> { ["angry"] = 1 }).Interpretacao;
        Assert.Equal(-0.6, raiva.Valencia);
        Assert.Equal(0.9, raiva.Excitacao);
        var alegria = MapaDeAtuacao.Construir(q, p, Normal, new Dictionary<string, double> { ["happy"] = 0.5, ["neutral"] = 0.5, ["other"] = 3 }).Interpretacao;
        Assert.Equal(0.4, alegria.Valencia);
    }

    [Theory]
    [InlineData("não", 1)]
    [InlineData("espanhol", 3)]
    [InlineData("rhythm", 1)]
    public void Silabas_pelos_grupos_de_vogais(string palavra, int esperado) =>
        Assert.Equal(esperado, MapaDeAtuacao.Silabas(palavra));
    [Fact]
    public void Intencao_sem_pistas_do_texto_fica_indeterminada_mesmo_com_voz_marcada()
    {
        var (q, p) = Fala(somaTom: 3);
        var m = MapaDeAtuacao.Construir(q, p, Normal);
        Assert.Equal(IntencaoPragmatica.Indeterminado, m.Intencao.Tipo);
        Assert.NotNull(m.Intencao.PistaVocal);
    }

    [Fact]
    public void Ironia_precisa_do_texto_e_da_voz_juntos()
    {
        var (q, p) = Fala();
        var emocoes = new Dictionary<string, double> { ["angry"] = 0.8, ["neutral"] = 0.2 };
        var ironico = MapaDeAtuacao.Construir(q, p, Normal, emocoes, new PistasIntencaoTexto(0.8, IntencaoPragmatica.Sarcasmo, ValenciaLiteral: 0.9));
        Assert.Equal(IntencaoPragmatica.Sarcasmo, ironico.Intencao.Tipo);
        Assert.True(ironico.Intencao.Descompasso > 0.5); // texto positivo, voz de raiva
        Assert.Contains(ironico.Intencao.Pistas, x => x.Contains("não batem", StringComparison.Ordinal));

        // só o texto apontando, sem voz nem descompasso: não decide
        PalavraTempo[] uma = [new("ótimo", 0, 2.0)];
        var soTexto = MapaDeAtuacao.Construir(q, uma, Normal, null, new PistasIntencaoTexto(0.9));
        Assert.Equal(IntencaoPragmatica.Indeterminado, soTexto.Intencao.Tipo);
    }

    [Fact]
    public void Texto_e_voz_calmos_dao_literal()
    {
        PalavraTempo[] palavras = [new("eu", 0, 0.6), new("falei", 0.6, 1.3), new("isso", 1.3, 2.0)];
        var q = new QuadrosVoz([.. Enumerable.Repeat<double?>(90, 50)], [.. Enumerable.Repeat(-30.0, 50)]);
        var m = MapaDeAtuacao.Construir(q, palavras, Normal, new Dictionary<string, double> { ["neutral"] = 1 },
            new PistasIntencaoTexto(0.1, ValenciaLiteral: 0));
        Assert.Equal(IntencaoPragmatica.Literal, m.Intencao.Tipo);
        Assert.True(m.Intencao.Confianca >= 0.7);
    }

    [Theory]
    [InlineData(IntencaoPragmatica.Ironia, 0.8, NivelConfianca.Alta)]
    [InlineData(IntencaoPragmatica.Ironia, 0.6, NivelConfianca.Media)]
    [InlineData(IntencaoPragmatica.Literal, 0.3, NivelConfianca.Baixa)]
    [InlineData(IntencaoPragmatica.Literal, 0.1, NivelConfianca.Insuficiente)]
    [InlineData(IntencaoPragmatica.Indeterminado, 0.9, NivelConfianca.Insuficiente)]
    public void Confianca_em_quatro_niveis(IntencaoPragmatica tipo, double confianca, NivelConfianca nivel)
    {
        Assert.Equal(nivel, new IntencaoAtuacao(tipo, confianca, null, null, []).Nivel);
    }
}
