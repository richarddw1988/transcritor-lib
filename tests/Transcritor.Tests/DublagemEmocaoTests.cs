using Transcritor.Core.Contratos;
using Transcritor.Dublagem;
using Transcritor.Traducao;

namespace Transcritor.Tests;

public sealed class DublagemEmocaoTests
{
    [Theory]
    [InlineData(5.0, 6.5, "shouting")]
    [InlineData(14.4, null, "shouting")]
    [InlineData(14.1, 0.0, "shouting")]
    [InlineData(4.9, 0.5, "normal")]
    [InlineData(null, 8.0, "normal")]
    public void Grito_do_ator_vem_da_medida(double? volume, double? tom, string entrega) =>
        Assert.Equal(entrega, EmocaoFalas.EntregaDoAtor(null, new FalaParaEmocao("Corre!", volume, tom, 1), false).Entrega);

    [Fact]
    public void Volume_e_tom_sao_relativos_ao_personagem_e_o_ritmo_a_midia()
    {
        // Personagem 0 com 6 falas (normal: -30 dB, tom 50 st); a 3ª é um grito (+10 dB, +6 st). Personagem 1 só tem uma
        // fala: usa o normal da mídia inteira.
        string[] textos = ["Oi.", "Tudo bem?", "SAI DAQUI AGORA!", "Tá.", "Vem cá.", "Hum.", "Olá."];
        double?[] niveis = [-30, -30, -20, -30, -31, -29, -40];
        double?[] tons = [50, 50, 56, 50, null, 50, 60];
        double[] duracoes = [1, 1, 1, 1, 1, 1, 1];

        var m = EmocaoFalas.Medidas(textos, niveis, tons, duracoes, [0, 0, 0, 0, 0, 0, 1]);

        Assert.Equal(10, m[2].VolumeDb);
        Assert.Equal(6, m[2].TomSemitons);
        Assert.Null(m[4].TomSemitons);
        Assert.Equal(-10, m[6].VolumeDb); // -40 contra a mediana da mídia (-30)
        Assert.Equal(10, m[6].TomSemitons); // 60 contra 50
        Assert.True(m[2].Ritmo > m[0].Ritmo); // mais letras no mesmo tempo
    }

    [Fact]
    public void Pedidos_de_doze_falas_com_tres_vizinhas_de_contexto()
    {
        var falas = Enumerable.Range(0, 30).Select(i => new FalaParaEmocao($"f{i}", 0, 0, 1)).ToList();

        var pedidos = EmocaoFalas.Pedidos(falas).ToList();

        Assert.Equal([0, 12, 24], pedidos.Select(p => p.Inicio));
        Assert.Empty(pedidos[0].Pedido.Antes);
        Assert.Equal(["f12", "f13", "f14"], pedidos[0].Pedido.Depois);
        Assert.Equal(["f9", "f10", "f11"], pedidos[1].Pedido.Antes);
        Assert.Equal(6, pedidos[2].Pedido.Falas.Count);
        Assert.Empty(pedidos[2].Pedido.Depois);
    }

    [Theory]
    [InlineData("neutral", "normal", null, "portuguese accent")]
    [InlineData("angry", "normal", "angry", "portuguese accent, angry")]
    [InlineData("angry", "shouting", "angry, shouting", "portuguese accent, angry, shouting")]
    [InlineData("neutral", "whisper", "whisper", "portuguese accent, whisper")]
    public void Etiqueta_vai_no_fim_da_instrucao_na_ordem_do_treino(string emocao, string entrega, string? etiqueta, string instrucao)
    {
        var e = EmocaoFalas.Etiqueta(new EmocaoFala(emocao, entrega));

        Assert.Equal(etiqueta, e);
        Assert.Equal(instrucao, EmocaoFalas.Instrucao("portuguese accent", e));
    }

    [Fact]
    public void Resposta_do_modelo_fora_do_esquema_fica_sem_etiqueta()
    {
        const string resposta = """
            {"falas":[{"n":1,"emocao":"angry","entrega":"shouting"},{"n":2,"emocao":"furious","entrega":"normal"},{"n":9,"emocao":"sad","entrega":"normal"}]}
            """;

        var e = AdaptadorDublagemOllama.LerEmocoes(resposta, 3);

        Assert.NotNull(e);
        Assert.Equal(new EmocaoFala("angry", "shouting"), e![0]);
        Assert.Null(e[1]);
        Assert.Null(e[2]);
        Assert.Null(AdaptadorDublagemOllama.LerEmocoes("não é json", 3));
    }

    [Fact]
    public void Instrucao_da_etiqueta_e_a_mesma_do_treino()
    {
        // scripts/treino/emocao/etiquetar.py etiquetou as falas do treino com esta instrução; se mudar uma, mude a
        // outra e treine de novo.
        var script = Etiquetar();
        var inicio = script.IndexOf("INSTRUCAO = (", StringComparison.Ordinal);
        var fim = script.IndexOf("\n)\n", inicio, StringComparison.Ordinal);
        var linhas = script[inicio..fim].Split('\n').Skip(1)
            .Select(l => l.Trim()).Where(l => l.StartsWith('"'))
            .Select(l => l[1..^1].Replace("\\\"", "\"", StringComparison.Ordinal));
        Assert.Equal(AdaptadorDublagemOllama.InstrucaoEmocao, string.Concat(linhas));
    }

    [Theory]
    [InlineData("whisper", -1.0, 0.0, "normal")] // sussurro em fala de volume normal: não confirma
    [InlineData("whisper", null, 0.0, "normal")]
    [InlineData("whisper", -6.0, 0.0, "whisper")]
    [InlineData("shouting", 0.5, 1.0, "normal")]
    [InlineData("shouting", 2.0, -1.0, "shouting")]
    [InlineData("shouting", 0.0, 6.0, "shouting")] // tom bem acima confirma o grito
    [InlineData("normal", -9.0, 0.0, "normal")]
    public void Grito_e_sussurro_so_ficam_se_a_medida_confirmar(string entrega, double? volume, double? tom, string esperada)
    {
        var e = EmocaoFalas.ConferirEntrega(new EmocaoFala("angry", entrega), new FalaParaEmocao("x", volume, tom, 1));

        Assert.Equal(new EmocaoFala("angry", esperada), e);
    }

    [Theory]
    [InlineData("shouting", -1.0, 5.0, true, "whisper")] // Derry, "By one.": o texto pedia grito e o ator sussurra
    [InlineData("shouting", 9.8, -1.3, false, "normal")] // só alto, sem subir o tom
    [InlineData("normal", 5.0, 11.3, false, "shouting")] // Thunderbolts, "I am not your Omnichka!"
    [InlineData("whisper", -4.0, 2.2, false, "normal")] // baixo, mas com a voz inteira
    [InlineData("whisper", null, null, false, "normal")]
    public void Entrega_do_ator_vem_da_voz_dele_e_a_emocao_do_texto(string doTexto, double? volume, double? tom, bool sussurra, string esperada) =>
        Assert.Equal(
            new EmocaoFala("angry", esperada),
            EmocaoFalas.EntregaDoAtor(new EmocaoFala("angry", doTexto), new FalaParaEmocao("x", volume, tom, 1), sussurra));

    [Theory]
    [InlineData(0.24, 14.0, 1.1, true)] // Derry, "that has the endless fear.": algum tom e muito mais ar que o normal dela
    [InlineData(0.15, 0.0, 1.1, false)] // pouco tom, mas com o grave de sempre: voz rouca, não sussurro
    [InlineData(0.93, 1.0, 1.1, false)] // Derry, "You need me.": a voz inteira
    [InlineData(0.02, -3.0, 1.1, true)] // sem tom nenhum, de quem sussurra quase sempre
    [InlineData(0.02, null, 1.1, true)]
    [InlineData(null, 20.0, 1.1, false)]
    [InlineData(0.22, 14.0, 0.5, false)] // Derry, "Guys!": chamado curto, com o limite afrouxado pelo ar
    [InlineData(0.0, 5.0, 0.3, true)] // curta, mas sem tom nenhum
    public void Sussurro_do_ator_tem_pouco_tom_para_o_ar_que_a_voz_tem(double? comTom, double? ar, double duracao, bool esperado) =>
        Assert.Equal(esperado, EmocaoFalas.Sussurra(comTom, ar, duracao));

    [Theory]
    [InlineData(0.06, 12.7, 0.6, -5.0, true, true)] // Derry, "that could stop it.": curta, medida na voz separada
    [InlineData(0.06, 12.7, 0.6, -5.0, false, false)] // a mesma, no canal central: limite de antes
    [InlineData(0.12, 14.0, 0.5, 0.0, true, false)]
    [InlineData(0.24, 14.0, 1.1, -3.0, true, true)] // a fala comum segue a mesma conta
    [InlineData(0.0, -2.1, 0.2, 14.0, true, false)] // Derry, "Run!": sem tom na voz separada, mas 14 dB acima é grito
    [InlineData(0.0, 5.0, 1.1, 6.4, true, true)] // o sussurro mais alto da régua
    public void Sussurro_na_voz_separada_tem_limite_proprio_na_fala_curta_e_grito_nao_conta(
        double comTom, double ar, double duracao, double volume, bool separada, bool esperado) =>
        Assert.Equal(esperado, EmocaoFalas.Sussurra(comTom, ar, duracao, volume, separada));

    [Fact]
    public void Sussurro_e_medido_no_trecho_da_voz_separada_em_44100()
    {
        // 1 s de voz a 150 Hz, 1 s de sopro e 1 s de silêncio com o arredondamento do separador.
        var acaso = new Random(1);
        var voz = Enumerable.Range(0, 3 * 44100).Select(i => i < 44100
            ? (short)(8000 * Math.Sin(2 * Math.PI * 150 * i / 44100))
            : i < 2 * 44100 ? (short)acaso.Next(-3000, 3000) : (short)acaso.Next(-1, 2)).ToArray();

        var (comTom, ar) = Dublador.SussurroNoTrecho(voz, 44100, 0, 1);
        var (comTomSopro, arSopro) = Dublador.SussurroNoTrecho(voz, 44100, 1, 2);

        Assert.True(comTom > 0.9);
        Assert.True(comTomSopro < 0.1);
        Assert.True(arSopro > ar + 20);
        Assert.Equal((null, null), Dublador.SussurroNoTrecho(voz, 44100, 2.1, 2.9));
        Assert.Equal((null, null), Dublador.SussurroNoTrecho(voz, 44100, 5, 6));
    }

    [Fact]
    public void Voz_de_sopro_tem_mais_ar_que_a_voz_com_tom()
    {
        var acaso = new Random(1);
        var voz = Enumerable.Range(0, 8000).Select(i => (short)(8000 * Math.Sin(2 * Math.PI * 150 * i / 8000))).ToArray();
        var sopro = Enumerable.Range(0, 8000).Select(_ => (short)acaso.Next(-3000, 3000)).ToArray();

        Assert.True(Entonacao.Ar(sopro, 8000) > Entonacao.Ar(voz, 8000) + 20);
        Assert.Null(Entonacao.Ar(new short[500], 8000));
    }

    [Fact]
    public void Medida_relativa_usa_o_normal_do_personagem_ou_o_da_midia_com_poucas_falas() =>
        Assert.Equal([-2, -1, 0, 0, 1, 2, null, 9], EmocaoFalas.AcimaDoNormal([1, 2, 3, 3, 4, 5, null, 12], [0, 0, 0, 0, 0, 0, 0, 1]));

    [Fact]
    public void Fala_sussurrada_tem_pouca_fracao_com_tom()
    {
        var acaso = new Random(1);
        var voz = Enumerable.Range(0, 16000).Select(i => (short)(8000 * Math.Sin(2 * Math.PI * 150 * i / 16000))).ToArray();
        var sopro = Enumerable.Range(0, 16000).Select(_ => (short)acaso.Next(-3000, 3000)).ToArray();

        Assert.True(Entonacao.FracaoComTom(voz, 16000) > 0.9);
        Assert.True(Entonacao.FracaoComTom(sopro, 16000) < 0.1);
        Assert.Null(Entonacao.FracaoComTom(new short[500], 16000));
    }

    [Fact]
    public void Fracao_vibrando_pega_a_voz_grave_que_a_fracao_com_tom_perde()
    {
        // Pulsos a 80 Hz com sopro por cima: o período cabe só três vezes no quadro e a autocorrelação sem correção encolhe.
        var acaso = new Random(1);
        var grave = Enumerable.Range(0, 24000).Select(i => (short)((6000 * Math.Sin(2 * Math.PI * 80 * i / 24000)) + acaso.Next(-9000, 9000))).ToArray();
        var sopro = Enumerable.Range(0, 24000).Select(_ => (short)acaso.Next(-3000, 3000)).ToArray();

        Assert.True(Entonacao.FracaoVibrando(grave, 24000) > 0.8);
        Assert.True(Entonacao.FracaoComTom(grave, 24000) < 0.5);
        Assert.True(Entonacao.FracaoVibrando(sopro, 24000) < 0.1);
        Assert.Null(Entonacao.FracaoVibrando(new short[500], 24000));
    }

    [Theory]
    [InlineData("SUSSURRO_MAX_DB", EmocaoFalas.SussurroMaximoDb)]
    [InlineData("GRITO_MIN_DB", EmocaoFalas.GritoMinimoDb)]
    [InlineData("GRITO_MIN_TOM", EmocaoFalas.GritoMinimoTom)]
    public void Reguas_de_entrega_sao_as_mesmas_do_treino(string nome, double valor)
    {
        // etiquetar.py conferiu a entrega do treino com estas réguas; se mudar uma, mude a outra e etiquete de novo.
        var linha = Etiquetar().Split('\n').Single(l => l.StartsWith(nome + " = ", StringComparison.Ordinal));

        Assert.Equal(valor, double.Parse(linha[(nome.Length + 3)..], System.Globalization.CultureInfo.InvariantCulture));
    }

    private static string Etiquetar()
    {
        var raiz = AppContext.BaseDirectory;
        while (raiz is not null && !File.Exists(Path.Combine(raiz, "Transcritor.slnx")))
        {
            raiz = Path.GetDirectoryName(raiz);
        }

        Assert.NotNull(raiz);
        return File.ReadAllText(Path.Combine(raiz!, "scripts", "treino", "emocao", "etiquetar.py")).ReplaceLineEndings("\n");
    }
}
