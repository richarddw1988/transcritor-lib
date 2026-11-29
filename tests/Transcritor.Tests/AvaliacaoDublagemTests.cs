using Microsoft.Extensions.Options;
using Transcritor.Arquivo.Midia;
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
        string texto = "Que que você tá olhando?", bool encurtada = false) =>
        new([frase], original, texto, inicio, fim, 1, 0, encurtada, false, null);

    private static NotasFala Nota(double todas, bool grave = false, double? fidelidade = null) => new()
    {
        Naturalidade = todas, Emocao = todas, Prosodia = todas, Ritmo = todas, Enfase = todas, SemRobotico = todas,
        Fidelidade = fidelidade ?? todas, Geral = todas, ProblemaGrave = grave,
    };

    // ---- leitura da resposta do juiz -------------------------------------------------------------------------

    [Fact]
    public void Le_o_json_do_juiz_mesmo_com_cerca_de_codigo_e_texto_antes()
    {
        const string resposta = """
            Here is my evaluation:
            ```json
            {"emotion_original":"angry, loud","emotion_dubbed":"calm, flat","problems":["flat","wrong emotion"],
             "naturalness":7,"emotion":3,"prosody":4,"rhythm":8,"emphasis":"6/10","not_robotic":5,"fidelity":9,"overall":5,
             "serious":true,"fix":"Shout the line, he is furious.","fix_emotion":"Angry.","fix_delivery":"shouting"}
            ```
            """;

        var n = RubricaAvaliacao.Ler(resposta)!;

        Assert.Equal(7, n.Naturalidade);
        Assert.Equal(3, n.Emocao);
        Assert.Equal(6, n.Enfase); // "6/10" em texto
        Assert.True(n.ProblemaGrave);
        Assert.Equal(["flat", "wrong emotion"], n.Problemas);
        Assert.Equal("angry", n.EmocaoSugerida);
        Assert.Equal("shouting", n.EntregaSugerida);
        Assert.Equal("angry, loud", n.EmocaoOriginal);
    }

    [Fact]
    public void Resposta_sem_uma_das_notas_do_criterio_nao_vale()
    {
        Assert.Null(RubricaAvaliacao.Ler("""{"naturalness":8,"emotion":8}"""));
        Assert.Null(RubricaAvaliacao.Ler("I cannot hear the audio."));
        Assert.Null(RubricaAvaliacao.Ler(null));
    }

    [Fact]
    public void Notas_de_0_a_1_viram_de_0_a_10_e_fora_da_escala_sao_limitadas()
    {
        var n = RubricaAvaliacao.Ler("""{"naturalness":0.9,"emotion":0.5,"overall":0.7}""")!;
        Assert.Equal(9, n.Naturalidade, 6);
        Assert.Equal(7, n.Geral, 6);
        Assert.Equal(7, n.Prosodia, 6); // ausente: vale a geral

        Assert.Equal(10, RubricaAvaliacao.Ler("""{"naturalness":12,"emotion":8,"overall":9}""")!.Naturalidade);
    }

    [Fact]
    public void Pedido_ao_juiz_traz_a_fala_o_contexto_e_pede_a_emocao_ouvida_antes_das_notas()
    {
        var texto = RubricaAvaliacao.Pedido(new PedidoJuiz([], [], "What are you looking at?", "Que que você tá olhando?", "en", "pt")
        {
            Antes = "\"Hey.\" → \"Ei.\"",
            EmocaoPedida = "angry",
        });

        Assert.Contains("Original line: \"What are you looking at?\"", texto, StringComparison.Ordinal);
        Assert.Contains("Brazilian Portuguese", texto, StringComparison.Ordinal);
        Assert.Contains("Previous lines: \"Hey.\"", texto, StringComparison.Ordinal);
        Assert.Contains("asked to sound: angry", texto, StringComparison.Ordinal);
        Assert.True(texto.IndexOf("emotion_original", StringComparison.Ordinal) < texto.IndexOf("Scores from 0 to 10", StringComparison.Ordinal));
    }

    // ---- critério de aprovação -------------------------------------------------------------------------------

    [Fact]
    public void Aprova_com_media_8_nos_tres_criterios_e_nenhum_problema_grave()
    {
        var falas = new[] { Fala(0, 0, 2), Fala(1, 3, 4) };

        var r = AvaliacaoDublagem.Julgar(falas, [Nota(8.5), Nota(8)], 8, 1, "juiz");

        Assert.Equal(SituacaoAvaliacao.Aprovada, r.Situacao);
        Assert.True(r.Aprovada);
        Assert.Null(r.Motivo);
        Assert.Equal(8.33, r.Geral!.Value, 2); // ponderada pela duração: (8,5 × 2 + 8 × 1) / 3
    }

    [Fact]
    public void Media_abaixo_de_8_reprova_e_diz_qual_criterio()
    {
        var falas = new[] { Fala(0, 0, 2), Fala(1, 3, 5) };
        var notas = new[] { Nota(9), Nota(9) with { Emocao = 5 } };

        var r = AvaliacaoDublagem.Julgar(falas, notas, 8, 2, "juiz");

        Assert.Equal(SituacaoAvaliacao.PrecisaRevisao, r.Situacao);
        Assert.Contains("emoção 7,0", r.Motivo, StringComparison.Ordinal);
        Assert.Equal(2, r.Tentativa);
        Assert.Equal([false, true], r.Falas.Select(f => f.Reprovada));
    }

    [Fact]
    public void Problema_grave_reprova_mesmo_com_media_alta()
    {
        // Malcolm, 0:16: a fala com sentido trocado ("O que você vê?") é um problema grave, por melhor que soe o resto.
        var falas = Enumerable.Range(0, 10).Select(i => Fala(i, i * 2, (i * 2) + 1.5)).ToList();
        var notas = falas.Select((_, i) => (NotasFala?)Nota(9.5, grave: i == 8)).ToList();

        var r = AvaliacaoDublagem.Julgar(falas, notas, 8, 1, "juiz");

        Assert.False(r.Aprovada);
        Assert.Contains("1 fala(s) com problema grave (0:16)", r.Motivo, StringComparison.Ordinal);
    }

    [Fact]
    public void Fala_sem_nota_impede_a_aprovacao()
    {
        var r = AvaliacaoDublagem.Julgar([Fala(0, 0, 2), Fala(1, 3, 5)], [Nota(10), null], 8, 1, "juiz");

        Assert.False(r.Aprovada);
        Assert.Contains("sem nota", r.Motivo, StringComparison.Ordinal);

        var nenhuma = AvaliacaoDublagem.Julgar([Fala(0, 0, 2)], [null], 8, 1, "juiz");
        Assert.Equal(SituacaoAvaliacao.NaoAvaliada, nenhuma.Situacao);
    }

    // ---- correções -----------------------------------------------------------------------------------------

    [Fact]
    public void Fala_reprovada_ganha_semente_nova_emocao_sugerida_e_volta_a_completa_se_o_sentido_mudou_no_encurtamento()
    {
        var falas = new[] { Fala(0, 0, 2), Fala(4, 3, 5, encurtada: true) };
        var notas = new[]
        {
            Nota(9),
            Nota(6, grave: true, fidelidade: 3) with
            {
                EmocaoSugerida = "angry", EntregaSugerida = "shouting", Problemas = ["meaning differs"], Instrucao = "Ask it angrily.",
            },
        };
        var avaliacao = AvaliacaoDublagem.Julgar(falas, notas, 8, 1, "juiz");

        var c = Assert.Single(AvaliacaoDublagem.Correcoes(falas, avaliacao, null, 2, 8));

        Assert.Equal((4, 0), (c.Frase, c.Parte));
        Assert.Equal(AvaliacaoDublagem.SementeDaTentativa(2), c.Semente);
        Assert.Equal("angry, shouting", c.Emocao);
        Assert.True(c.SemAdaptar);
        Assert.Equal("meaning differs; Ask it angrily.", c.Motivo);
    }

    [Fact]
    public void Correcao_que_ja_deu_certo_fica_na_proxima_tentativa()
    {
        // A fala 0 foi corrigida na tentativa 2 e passou; na 3ª ela precisa sair igual (mesma semente, voz do cache).
        var falas = new[] { Fala(0, 0, 2), Fala(1, 3, 5) };
        var anteriores = new[] { new CorrecaoFala(0, 0) { Semente = 2000, Emocao = "sad" } };
        var avaliacao = AvaliacaoDublagem.Julgar(falas, [Nota(9), Nota(5) with { EmocaoSugerida = "neutral" }], 8, 2, "juiz");

        var c = AvaliacaoDublagem.Correcoes(falas, avaliacao, anteriores, 3, 8);

        Assert.Equal([0, 1], c.Select(x => x.Frase));
        Assert.Equal(2000, c[0].Semente);
        Assert.Equal("neutral", c[1].Emocao); // sugestão neutra tira a etiqueta da fala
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

    // ---- janela e nomes ----------------------------------------------------------------------------------------

    [Fact]
    public void Janela_cobre_a_boca_original_e_a_voz_dublada_com_margem()
    {
        // Dublada de 10,2 a 12 s com 0,2 s de atraso: a boca original começa em 10,0.
        var fala = new FalaDublada([3], "o", "t", 10.2, 12, 1, 0.2, false, false, null);

        var (inicio, fim) = AvaliacaoDublagem.Janela(fala, 0.5);

        Assert.Equal(9.5, inicio, 6);
        Assert.Equal(12.5, fim, 6);
    }

    [Fact]
    public void Dublagem_reprovada_vai_para_o_nome_de_revisao()
    {
        Assert.Equal(
            Path.Combine("v", "filme.dublado.pt.revisar.mkv"), DubladorAvaliado.NomeRevisar(Path.Combine("v", "filme.dublado.pt.mkv")));
    }

    // ---- ciclo de tentativas -----------------------------------------------------------------------------------

    /// <summary>Dublador falso: grava a mídia e o relatório na saída pedida e guarda os pedidos.</summary>
    private sealed class FakeDublador : IDublador
    {
        public List<PedidoDublagem> Pedidos { get; } = [];

        public async Task<ResultadoDublagem> DublarAsync(PedidoDublagem pedido, IProgress<ProgressoProcessamento>? progresso, CancellationToken cancellationToken)
        {
            Pedidos.Add(pedido);
            await File.WriteAllTextAsync(pedido.Saida!, "tentativa " + Pedidos.Count, cancellationToken);
            await File.WriteAllTextAsync(pedido.Saida + ".dublagem.json", "[]", cancellationToken);
            return new ResultadoDublagem(pedido.Saida!, pedido.Saida + ".dublagem.json", [Fala(0, 0, 2), Fala(1, 3, 5)]);
        }
    }

    /// <summary>Avaliação falsa: devolve as notas da lista, uma por tentativa (ou lança a exceção).</summary>
    private sealed class FakeAvaliacao(params Func<PedidoAvaliacao, NotasFala?[]>[] porTentativa) : IAvaliacaoDublagem
    {
        public List<PedidoAvaliacao> Pedidos { get; } = [];

        public Task<ResultadoAvaliacao> AvaliarAsync(PedidoAvaliacao pedido, IProgress<ProgressoProcessamento>? progresso, CancellationToken cancellationToken)
        {
            Pedidos.Add(pedido);
            Assert.True(File.Exists(pedido.Dublada)); // ouve o arquivo que acabou de ser gravado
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
    public async Task Reprovada_e_dublada_de_novo_com_as_correcoes_ate_ser_aprovada()
    {
        var avaliacao = new FakeAvaliacao(
            _ => [Nota(9), Nota(5) with { EmocaoSugerida = "sad" }],
            _ => [Nota(9), Nota(6)],
            _ => [Nota(9), Nota(8.5)]);
        var (dublador, interno, saida) = Criar(avaliacao);

        var r = await dublador.DublarAsync(Pedido(saida), null, CancellationToken.None);

        Assert.Equal(3, interno.Pedidos.Count);
        Assert.Null(interno.Pedidos[0].Correcoes);
        Assert.Equal("sad", Assert.Single(interno.Pedidos[1].Correcoes!).Emocao);
        Assert.Equal(3000, Assert.Single(interno.Pedidos[2].Correcoes!).Semente);
        Assert.All(interno.Pedidos, p => Assert.NotEqual(saida, p.Saida)); // nenhuma tentativa no nome final antes de aprovada

        Assert.True(r.Avaliacao!.Aprovada);
        Assert.Equal(saida, r.Midia);
        Assert.Equal("tentativa 3", await File.ReadAllTextAsync(saida));
        Assert.True(File.Exists(saida + ".dublagem.json"));
        Assert.Contains("\"situacao\": \"aprovada\"", await File.ReadAllTextAsync(saida + ".avaliacao.json"), StringComparison.Ordinal);
        Assert.Equal(3, r.Avaliacao.GeralPorTentativa.Count);
        Assert.Empty(Directory.GetDirectories(_pasta.Caminho)); // pasta das tentativas apagada
    }

    [Fact]
    public async Task Sem_aprovacao_em_3_tentativas_a_melhor_vai_para_revisao_e_nada_fica_no_nome_final()
    {
        var avaliacao = new FakeAvaliacao(
            _ => [Nota(6), Nota(6)],
            _ => [Nota(7), Nota(7.5)],
            _ => [Nota(6.5), Nota(5)]);
        var (dublador, interno, saida) = Criar(avaliacao);

        var r = await dublador.DublarAsync(Pedido(saida), null, CancellationToken.None);

        Assert.Equal(DubladorAvaliado.TentativasMaximas, interno.Pedidos.Count);
        Assert.Equal(SituacaoAvaliacao.PrecisaRevisao, r.Avaliacao!.Situacao);
        Assert.Equal(2, r.Avaliacao.Tentativa); // a melhor nota geral
        Assert.False(File.Exists(saida));
        Assert.Equal(DubladorAvaliado.NomeRevisar(saida), r.Midia);
        Assert.Equal("tentativa 2", await File.ReadAllTextAsync(r.Midia));
        Assert.Contains("precisaRevisao", await File.ReadAllTextAsync(r.Midia + ".avaliacao.json"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Nunca_passa_de_3_tentativas_mesmo_configurado_com_mais()
    {
        var avaliacao = new FakeAvaliacao(Enumerable.Repeat<Func<PedidoAvaliacao, NotasFala?[]>>(_ => [Nota(5), Nota(5)], 5).ToArray());
        var (dublador, interno, saida) = Criar(avaliacao, o => o.Tentativas = 5);

        await dublador.DublarAsync(Pedido(saida), null, CancellationToken.None);

        Assert.Equal(3, interno.Pedidos.Count);
    }

    [Fact]
    public async Task Avaliador_fora_do_ar_deixa_a_dublagem_para_revisao()
    {
        var avaliacao = new FakeAvaliacao(_ => throw new ServicoIndisponivelException("O avaliador não respondeu."));
        var (dublador, interno, saida) = Criar(avaliacao);

        var r = await dublador.DublarAsync(Pedido(saida), null, CancellationToken.None);

        Assert.Single(interno.Pedidos);
        Assert.Equal(SituacaoAvaliacao.NaoAvaliada, r.Avaliacao!.Situacao);
        Assert.Equal("O avaliador não respondeu.", r.Avaliacao.Motivo);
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
    public async Task Aprovada_apaga_a_versao_de_revisao_antiga()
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

    /// <summary>Juiz falso: guarda os pedidos e dá a mesma nota a todos.</summary>
    private sealed class FakeJuiz(NotasFala? notas) : IJuizDublagem, IDescarregavel
    {
        public List<PedidoJuiz> Pedidos { get; } = [];

        public int Descargas { get; private set; }

        public string Identificador => "fake-juiz";

        public Task<NotasFala?> AvaliarAsync(PedidoJuiz pedido, CancellationToken cancellationToken)
        {
            Pedidos.Add(pedido);
            return Task.FromResult(notas);
        }

        public Task DescarregarAsync(CancellationToken cancellationToken)
        {
            Descargas++;
            return Task.CompletedTask;
        }
    }

    private AvaliacaoDublagem CriarAvaliacao(IJuizDublagem juiz, FakeExecutorProcesso? executor = null)
    {
        // ffmpeg falso: o PCM extraído tem 20 s de silêncio a 16 kHz.
        executor ??= new FakeExecutorProcesso((_, args, _) =>
        {
            File.WriteAllBytes(args[^1], new byte[20 * AvaliacaoDublagem.Taxa * 2]);
            return new ResultadoProcesso(0, "", "");
        });
        var opcoes = new OpcoesDublagem { PastaCache = Path.Combine(_pasta.Caminho, "cache") };
        return new AvaliacaoDublagem(
            juiz, new FakeConversor(new InfoMidia(20, "matroska", 2, ["por", "eng"])), new FfmpegDublagem(executor, Opcoes.Arquivo()),
            Options.Create(opcoes));
    }

    [Fact]
    public async Task Juiz_ouve_a_original_na_faixa_do_idioma_falado_e_a_dublada_na_primeira_faixa()
    {
        var juiz = new FakeJuiz(Nota(9));
        var executor = new FakeExecutorProcesso((_, args, _) =>
        {
            File.WriteAllBytes(args[^1], new byte[20 * AvaliacaoDublagem.Taxa * 2]);
            return new ResultadoProcesso(0, "", "");
        });
        var falas = new[] { Fala(0, 1, 2, "Hi.", "Oi."), Fala(1, 3, 5), Fala(2, 6, 7, "Bye.", "Tchau.") };

        var r = await CriarAvaliacao(juiz, executor).AvaliarAsync(new PedidoAvaliacao("filme.mkv", "dublado.mkv", "en", "pt", falas), null, CancellationToken.None);

        Assert.True(r.Aprovada);
        Assert.Equal("fake-juiz", r.Juiz);
        Assert.Contains("0:a:1", executor.Chamadas[0].Argumentos); // "eng" é a 2ª faixa do original
        Assert.Contains("0:a:0", executor.Chamadas[1].Argumentos); // a dublada é a 1ª faixa da mídia dublada
        Assert.Equal(3, juiz.Pedidos.Count);
        Assert.Equal(1, juiz.Descargas); // sai da GPU no fim

        // Fala do meio: janela de 2,5 a 5,5 s (margem 0,5) nas duas faixas, com as vizinhas como contexto.
        var meio = juiz.Pedidos[1];
        Assert.Equal(44 + (3 * AvaliacaoDublagem.Taxa * 2), meio.AudioOriginal.Length);
        Assert.Equal(meio.AudioOriginal.Length, meio.AudioDublado.Length);
        Assert.Equal("\"Hi.\" → \"Oi.\"", meio.Antes);
        Assert.Equal("\"Bye.\" → \"Tchau.\"", meio.Depois);
    }

    [Fact]
    public async Task Fala_igual_nao_e_ouvida_de_novo_na_proxima_tentativa()
    {
        var juiz = new FakeJuiz(Nota(9));
        var avaliacao = CriarAvaliacao(juiz);
        var falas = new[] { Fala(0, 1, 2), Fala(1, 3, 5, "Go.", "Vai.") };
        await avaliacao.AvaliarAsync(new PedidoAvaliacao("filme.mkv", "d1.mkv", "en", "pt", falas), null, CancellationToken.None);

        // Só a emoção pedida da 2ª muda (o texto mudaria também o contexto da 1ª, que então seria ouvida de novo).
        var mudadas = new[] { falas[0], falas[1] with { Emocao = "sad" } };
        await avaliacao.AvaliarAsync(new PedidoAvaliacao("filme.mkv", "d2.mkv", "en", "pt", mudadas) { Tentativa = 2 }, null, CancellationToken.None);

        Assert.Equal(3, juiz.Pedidos.Count); // 2 na 1ª + só a que mudou na 2ª
        Assert.Equal("sad", juiz.Pedidos[2].EmocaoPedida);
    }

    [Fact]
    public async Task Juiz_que_nao_responde_deixa_a_fala_sem_nota_e_a_dublagem_sem_aprovar()
    {
        var r = await CriarAvaliacao(new FakeJuiz(null)).AvaliarAsync(
            new PedidoAvaliacao("filme.mkv", "d.mkv", "en", "pt", [Fala(0, 1, 2)]), null, CancellationToken.None);

        Assert.False(r.Aprovada);
        Assert.Null(r.Falas[0].Notas);
    }

    // ---- cliente do serviço e arquivos -------------------------------------------------------------------------

    [Fact]
    public async Task Cliente_manda_os_dois_audios_e_pede_de_novo_com_amostragem_se_a_resposta_nao_se_le()
    {
        var respostas = new Queue<string>(["""{"resposta":"Sorry, I can't."}""", """{"resposta":"{\"naturalness\":8,\"emotion\":7,\"overall\":8}"}"""]);
        var handler = new FakeHttpHandler((_, _) => FakeHttpHandler.Json(respostas.Dequeue()));
        var cliente = new ClienteAvaliador(
            new HttpClient(handler) { BaseAddress = new Uri("http://avaliador.test:8005/") }, Options.Create(new OpcoesDublagem()));

        var n = await cliente.AvaliarAsync(new PedidoJuiz([1], [2, 3], "Hi.", "Oi.", "en", "pt"), CancellationToken.None);

        Assert.Equal(7, n!.Emocao);
        Assert.Equal(2, handler.Recebidas.Count);
        using var primeiro = System.Text.Json.JsonDocument.Parse(handler.Recebidas[0].Corpo);
        Assert.Equal(["AQ==", "AgM="], primeiro.RootElement.GetProperty("audios").EnumerateArray().Select(a => a.GetString()));
        Assert.Equal("Qwen/Qwen2.5-Omni-7B", primeiro.RootElement.GetProperty("modelo").GetString());
        Assert.False(primeiro.RootElement.GetProperty("amostrar").GetBoolean());
        using var segundo = System.Text.Json.JsonDocument.Parse(handler.Recebidas[1].Corpo);
        Assert.True(segundo.RootElement.GetProperty("amostrar").GetBoolean());
        Assert.Equal("http://avaliador.test:8005/ouvir", handler.Recebidas[0].Requisicao.RequestUri!.ToString());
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

        var a = AvaliacaoDublagem.Julgar(falas, [Nota(6, grave: true)], 8, 2, "juiz") with { GeralPorTentativa = [5.5, 6] };
        var arquivo = _pasta.Arquivo("d.mkv.avaliacao.json", JsonDublagem.SerializarAvaliacao(a));
        var lida = (await JsonDublagem.LerAvaliacaoAsync(arquivo, CancellationToken.None))!;
        Assert.Contains("\"aprovada\": false", await File.ReadAllTextAsync(arquivo), StringComparison.Ordinal);
        Assert.Equal(SituacaoAvaliacao.PrecisaRevisao, lida.Situacao);
        Assert.False(lida.Aprovada);
        Assert.Equal(a.Motivo, lida.Motivo);
        Assert.True(lida.Falas[0].Notas!.ProblemaGrave);
        Assert.Equal([5.5, 6], lida.GeralPorTentativa);
    }
}
