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
        string texto = "Que que você tá olhando?", bool encurtada = false) =>
        new([frase], original, texto, inicio, fim, 1, 0, encurtada, false, null);

    private static NotasFala Nota(double todas, bool grave = false, double? fidelidade = null, double? emocao = null) => new()
    {
        Naturalidade = todas, Entonacao = todas, Intensidade = todas, Ritmo = todas, Inteligibilidade = todas,
        Fidelidade = fidelidade ?? todas, Emocao = emocao, Geral = todas, ProblemaGrave = grave,
    };

    private static MedidasVoz Voz(double? utmos = 3.2, double tom = 6, double volume = 15, double silabas = 4.5, int pausas = 0,
        double fala = 1.5) => new()
    {
        Utmos = utmos, FalaSegundos = fala, Vozeado = 0.7, TomHz = 120, TomFaixa = tom, TomDesvio = tom / 3, IntensidadeDb = 60,
        IntensidadeFaixa = volume, Pausas = pausas, PausasSegundos = pausas * 0.3, SilabasPorSegundo = silabas,
    };

    private static readonly OpcoesAvaliacaoDublagem Reguas = new();

    // ---- notas de uma fala ---------------------------------------------------------------------------------------

    [Fact]
    public void Voz_como_a_do_ator_e_texto_dito_e_fiel_tira_10_em_tudo_e_sem_nota_de_emocao()
    {
        var n = PontuacaoFala.Pontuar(new MedidasFala(Voz(), Voz(utmos: 3.4, tom: 5, volume: 13, silabas: 5)),
            "Que que você tá olhando?", "Que que você está olhando?", new SentidoConferido(true, 9, null), null, Reguas)!;

        Assert.Equal(10, n.Naturalidade);
        Assert.Equal(10, n.Entonacao);
        Assert.Equal(10, n.Intensidade);
        Assert.Equal(10, n.Ritmo);
        Assert.Equal(10, n.Inteligibilidade); // "tá" e "está" contam igual
        Assert.Equal(9, n.Fidelidade);
        Assert.Null(n.Emocao); // tom e volume que variam não são nota de emoção
        Assert.False(n.ProblemaGrave);
        Assert.Empty(n.Problemas);
    }

    [Fact]
    public void Utmos_vira_nota_em_linha_reta_entre_as_reguas()
    {
        var o = new OpcoesAvaliacaoDublagem { UtmosZero = 1, UtmosDez = 3 };

        Assert.Equal(5, PontuacaoFala.Pontuar(new MedidasFala(Voz(), Voz(utmos: 2)), "a", null, null, null, o)!.Naturalidade);
        Assert.Equal(0, PontuacaoFala.Pontuar(new MedidasFala(Voz(), Voz(utmos: 0.8)), "a", null, null, null, o)!.Naturalidade);
        Assert.Null(PontuacaoFala.Pontuar(new MedidasFala(Voz(), Voz(utmos: null)), "a", null, null, null, o)!.Naturalidade); // curta demais
    }

    [Fact]
    public void Entonacao_plana_contra_ator_que_varia_e_apontada()
    {
        var n = PontuacaoFala.Pontuar(new MedidasFala(Voz(tom: 8), Voz(tom: 1)), "a", null, null, null, Reguas)!;

        Assert.True(n.Entonacao < 8);
        Assert.Contains(n.Problemas, p => p.StartsWith("entonação plana", StringComparison.Ordinal));
        Assert.False(n.ProblemaGrave); // prosódia sozinha não é grave
    }

    [Fact]
    public void Razao_dentro_da_faixa_vale_10_e_cai_ate_0_na_tolerancia()
    {
        double[] faixa = [0.5, 2];

        Assert.Equal(10, PontuacaoFala.NaFaixa(1, faixa, 1));
        Assert.Equal(10, PontuacaoFala.NaFaixa(2, faixa, 1));
        Assert.Equal(5, PontuacaoFala.NaFaixa(Math.Pow(2, 1.5), faixa, 1), 6); // meia oitava acima do limite
        Assert.Equal(0, PontuacaoFala.NaFaixa(0.2, faixa, 1));
    }

    [Fact]
    public void Voz_que_nao_diz_o_texto_e_grave()
    {
        var n = PontuacaoFala.Pontuar(null, "Você tem roubado dinheiro da igreja.", "Obrigado.", null, null, Reguas)!;

        Assert.True(n.ProblemaGrave);
        Assert.Equal(0, n.Inteligibilidade);
        Assert.Contains(n.Problemas, p => p.Contains("Obrigado.", StringComparison.Ordinal));
    }

    [Fact]
    public void Sentido_trocado_e_grave_com_o_que_mudou()
    {
        // Malcolm, 0:16: "What are you looking at?" → "O que você vê?" (a conferência deu 3: "a original é confrontacional").
        var n = PontuacaoFala.Pontuar(null, "O que você vê?", null,
            new SentidoConferido(false, 3, "A pergunta original é confrontacional, a dublagem é neutra."), null, Reguas)!;

        Assert.True(n.ProblemaGrave);
        Assert.Equal(3, n.Fidelidade);
        Assert.Equal("sentido diferente do original: A pergunta original é confrontacional, a dublagem é neutra.", Assert.Single(n.Problemas));
    }

    [Fact]
    public void Sem_voz_dublada_onde_o_ator_fala_e_grave()
    {
        var n = PontuacaoFala.Pontuar(new MedidasFala(Voz(), Voz(fala: 0)), "a", null, null, null, Reguas)!;

        Assert.True(n.ProblemaGrave);
        Assert.Null(n.Naturalidade);
    }

    [Fact]
    public void Nada_medido_e_fala_sem_nota()
    {
        Assert.Null(PontuacaoFala.Pontuar(null, "a", null, null, null, Reguas));
    }

    [Fact]
    public void Erro_de_palavras_ignora_acento_pontuacao_e_formas_faladas()
    {
        Assert.Equal(0, PontuacaoFala.ErroPalavras("Tô indo pra casa, né?", "Estou indo para casa, não é?"));
        Assert.Equal(0.25, PontuacaoFala.ErroPalavras("eu vou pra casa", "eu vou pra praia"), 6);
        Assert.Equal(1, PontuacaoFala.ErroPalavras("oi", ""));
    }

    // ---- critério de aprovação -------------------------------------------------------------------------------

    [Fact]
    public void Sem_avaliador_de_emocao_passa_so_na_acustica_e_nunca_como_aprovada()
    {
        var falas = new[] { Fala(0, 0, 2), Fala(1, 3, 4) };

        var r = AvaliacaoDublagem.Julgar(falas, [Nota(8.5), Nota(8)], 8, 1, "medidas");

        Assert.Equal(SituacaoAvaliacao.AprovadaAcustica, r.Situacao);
        Assert.False(r.Aprovada);
        Assert.True(r.AprovacaoAcustica);
        Assert.False(r.EmocaoAvaliada);
        Assert.Contains("emoção não foi avaliada", r.Motivo, StringComparison.Ordinal);
        Assert.Equal(8.33, r.Geral!.Value, 2); // ponderada pela duração: (8,5 × 2 + 8 × 1) / 3
    }

    [Fact]
    public void Com_emocao_avaliada_e_acima_do_minimo_e_aprovada_por_inteiro()
    {
        var falas = new[] { Fala(0, 0, 2), Fala(1, 3, 4) };

        var r = AvaliacaoDublagem.Julgar(falas, [Nota(9, emocao: 8.5), Nota(9, emocao: 9)], 8, 1, "medidas");

        Assert.Equal(SituacaoAvaliacao.Aprovada, r.Situacao);
        Assert.True(r.Aprovada);
        Assert.Null(r.Motivo);
    }

    [Fact]
    public void Emocao_avaliada_abaixo_do_minimo_reprova_mesmo_com_a_acustica_boa()
    {
        var r = AvaliacaoDublagem.Julgar([Fala(0, 0, 2)], [Nota(9, emocao: 5)], 8, 1, "medidas");

        Assert.Equal(SituacaoAvaliacao.PrecisaRevisao, r.Situacao);
        Assert.Contains("emoção 5,0", r.Motivo, StringComparison.Ordinal);
    }

    [Fact]
    public void Media_abaixo_de_8_reprova_e_diz_qual_criterio()
    {
        var falas = new[] { Fala(0, 0, 2), Fala(1, 3, 5) };
        var notas = new[] { Nota(9), Nota(9) with { Naturalidade = 5 } };

        var r = AvaliacaoDublagem.Julgar(falas, notas, 8, 2, "medidas");

        Assert.Equal(SituacaoAvaliacao.PrecisaRevisao, r.Situacao);
        Assert.Contains("naturalidade 7,0", r.Motivo, StringComparison.Ordinal);
        Assert.Equal(2, r.Tentativa);
        Assert.Equal([false, true], r.Falas.Select(f => f.Reprovada));
    }

    [Fact]
    public void Problema_grave_reprova_mesmo_com_media_alta()
    {
        var falas = Enumerable.Range(0, 10).Select(i => Fala(i, i * 2, (i * 2) + 1.5)).ToList();
        var notas = falas.Select((_, i) => (NotasFala?)Nota(9.5, grave: i == 8)).ToList();

        var r = AvaliacaoDublagem.Julgar(falas, notas, 8, 1, "medidas");

        Assert.False(r.AprovacaoAcustica);
        Assert.Contains("1 fala(s) com problema grave (0:16)", r.Motivo, StringComparison.Ordinal);
    }

    [Fact]
    public void Fala_sem_medida_ou_conteudo_nao_conferido_impede_a_aprovacao()
    {
        var r = AvaliacaoDublagem.Julgar([Fala(0, 0, 2), Fala(1, 3, 5)], [Nota(10), null], 8, 1, "medidas");
        Assert.False(r.AprovacaoAcustica);
        Assert.Contains("sem medida", r.Motivo, StringComparison.Ordinal);

        var semConteudo = AvaliacaoDublagem.Julgar([Fala(0, 0, 2)], [Nota(10)], 8, 1, "medidas", conteudoConferido: false);
        Assert.Equal(SituacaoAvaliacao.PrecisaRevisao, semConteudo.Situacao);
        Assert.Contains("conteúdo não conferido", semConteudo.Motivo, StringComparison.Ordinal);

        var nenhuma = AvaliacaoDublagem.Julgar([Fala(0, 0, 2)], [null], 8, 1, "medidas");
        Assert.Equal(SituacaoAvaliacao.NaoAvaliada, nenhuma.Situacao);
    }

    // ---- correções -----------------------------------------------------------------------------------------

    [Fact]
    public void Fala_reprovada_ganha_semente_nova_e_volta_a_completa_se_o_sentido_mudou_no_encurtamento_sem_mudar_a_emocao()
    {
        var falas = new[] { Fala(0, 0, 2), Fala(4, 3, 5, encurtada: true) };
        var notas = new[] { Nota(9), Nota(6, grave: true, fidelidade: 3) with { Problemas = ["sentido diferente do original"] } };
        var avaliacao = AvaliacaoDublagem.Julgar(falas, notas, 8, 1, "medidas");

        var c = Assert.Single(AvaliacaoDublagem.Correcoes(falas, avaliacao, null, 2, 8));

        Assert.Equal((4, 0), (c.Frase, c.Parte));
        Assert.Equal(AvaliacaoDublagem.SementeDaTentativa(2), c.Semente);
        Assert.Null(c.Emocao); // sem modelo de emoção validado, a lib não escolhe outra emoção
        Assert.True(c.SemAdaptar);
        Assert.Equal("sentido diferente do original", c.Motivo);
    }

    [Fact]
    public void Correcao_que_ja_deu_certo_fica_na_proxima_tentativa()
    {
        var falas = new[] { Fala(0, 0, 2), Fala(1, 3, 5) };
        var anteriores = new[] { new CorrecaoFala(0, 0) { Semente = 2000, Emocao = "sad" } };
        var avaliacao = AvaliacaoDublagem.Julgar(falas, [Nota(9), Nota(5)], 8, 2, "medidas");

        var c = AvaliacaoDublagem.Correcoes(falas, avaliacao, anteriores, 3, 8);

        Assert.Equal([0, 1], c.Select(x => x.Frase));
        Assert.Equal(2000, c[0].Semente);
        Assert.Equal("sad", c[0].Emocao);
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

        var (ini, f) = AvaliacaoDublagem.JanelaDita(fala);
        Assert.Equal(10.05, ini, 6);
        Assert.Equal(12.15, f, 6);
    }

    [Fact]
    public void Nomes_de_revisao_e_de_emocao_pendente()
    {
        Assert.Equal(
            Path.Combine("v", "filme.dublado.pt.revisar.mkv"), DubladorAvaliado.NomeRevisar(Path.Combine("v", "filme.dublado.pt.mkv")));
        Assert.Equal(
            Path.Combine("v", "filme.dublado.pt.emocao-pendente.mkv"), DubladorAvaliado.NomeEmocaoPendente(Path.Combine("v", "filme.dublado.pt.mkv")));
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
    public async Task Reprovada_e_dublada_de_novo_ate_passar_e_sem_emocao_vai_para_o_nome_de_emocao_pendente()
    {
        var avaliacao = new FakeAvaliacao(
            _ => [Nota(9), Nota(5)],
            _ => [Nota(9), Nota(6)],
            _ => [Nota(9), Nota(8.5)]);
        var (dublador, interno, saida) = Criar(avaliacao);

        var r = await dublador.DublarAsync(Pedido(saida), null, CancellationToken.None);

        Assert.Equal(3, interno.Pedidos.Count);
        Assert.Null(interno.Pedidos[0].Correcoes);
        Assert.Equal(2000, Assert.Single(interno.Pedidos[1].Correcoes!).Semente);
        Assert.Equal(3000, Assert.Single(interno.Pedidos[2].Correcoes!).Semente);
        Assert.All(interno.Pedidos, p => Assert.NotEqual(saida, p.Saida)); // nenhuma tentativa no nome final antes de aprovada

        var pendente = DubladorAvaliado.NomeEmocaoPendente(saida);
        Assert.Equal(SituacaoAvaliacao.AprovadaAcustica, r.Avaliacao!.Situacao);
        Assert.Equal(pendente, r.Midia);
        Assert.False(File.Exists(saida)); // sem a emoção avaliada, nada fica no nome pedido
        Assert.Equal("tentativa 3", await File.ReadAllTextAsync(pendente));
        Assert.True(File.Exists(pendente + ".dublagem.json"));
        Assert.Contains("\"situacao\": \"aprovadaAcustica\"", await File.ReadAllTextAsync(pendente + ".avaliacao.json"), StringComparison.Ordinal);
        Assert.Equal(3, r.Avaliacao.GeralPorTentativa.Count);
        Assert.Empty(Directory.GetDirectories(_pasta.Caminho)); // pasta das tentativas apagada
    }

    [Fact]
    public async Task Aprovada_por_inteiro_com_emocao_vai_para_o_nome_pedido_e_apaga_as_outras_versoes()
    {
        var (dublador, _, saida) = Criar(new FakeAvaliacao(_ => [Nota(9, emocao: 9), Nota(9, emocao: 8.5)]));
        var revisar = DubladorAvaliado.NomeRevisar(saida);
        var pendente = DubladorAvaliado.NomeEmocaoPendente(saida);
        await File.WriteAllTextAsync(revisar, "velha");
        await File.WriteAllTextAsync(revisar + ".avaliacao.json", "{}");
        await File.WriteAllTextAsync(pendente, "velha");

        var r = await dublador.DublarAsync(Pedido(saida), null, CancellationToken.None);

        Assert.True(r.Avaliacao!.Aprovada);
        Assert.True(File.Exists(saida));
        Assert.False(File.Exists(revisar));
        Assert.False(File.Exists(revisar + ".avaliacao.json"));
        Assert.False(File.Exists(pendente));
    }

    [Fact]
    public async Task Sem_aprovacao_em_3_tentativas_a_melhor_vai_para_revisao_e_nada_fica_no_nome_final()
    {
        var avaliacao = new FakeAvaliacao(
            _ => [Nota(6), Nota(6)],
            _ => [Nota(7), Nota(7.5)],
            _ => [Nota(6.5), Nota(5)]);
        var (dublador, interno, saida) = Criar(avaliacao);
        var pendente = DubladorAvaliado.NomeEmocaoPendente(saida);
        await File.WriteAllTextAsync(pendente, "aprovada na acústica antes");

        var r = await dublador.DublarAsync(Pedido(saida), null, CancellationToken.None);

        Assert.Equal(DubladorAvaliado.TentativasMaximas, interno.Pedidos.Count);
        Assert.Equal(SituacaoAvaliacao.PrecisaRevisao, r.Avaliacao!.Situacao);
        Assert.Equal(2, r.Avaliacao.Tentativa); // a melhor nota geral
        Assert.False(File.Exists(saida));
        Assert.True(File.Exists(pendente)); // a reprovada não apaga a versão que tinha passado antes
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

    // ---- avaliação de uma dublagem gravada ---------------------------------------------------------------------

    /// <summary>Medidor falso: guarda os pedidos e devolve as mesmas medidas.</summary>
    private sealed class FakeMedidor(MedidasFala medidas) : IMedidorVoz, IDescarregavel
    {
        public List<(byte[] Original, byte[] Dublada)> Pedidos { get; } = [];

        public int Descargas { get; private set; }

        public string Identificador => "fake-medidor";

        public Task<MedidasFala> MedirAsync(byte[] vozOriginal, byte[] vozDublada, CancellationToken cancellationToken)
        {
            Pedidos.Add((vozOriginal, vozDublada));
            return Task.FromResult(medidas);
        }

        public Task DescarregarAsync(CancellationToken cancellationToken)
        {
            Descargas++;
            return Task.CompletedTask;
        }
    }

    /// <summary>Whisper falso: ouve sempre o mesmo texto.</summary>
    private sealed class FakeMotor(string texto) : IMotorTranscricao, IDescarregavel
    {
        public int Chamadas { get; private set; }

        public int Descargas { get; private set; }

        public string Identificador => "fake-whisper";

        public Task<TranscricaoBruta> TranscreverAsync(string caminhoWav, string? idioma, CancellationToken cancellationToken)
        {
            Chamadas++;
            Assert.Equal("pt", idioma);
            return Task.FromResult(new TranscricaoBruta("pt", 1, [new SegmentoBruto(0, 1, texto)], []));
        }

        public Task DescarregarAsync(CancellationToken cancellationToken)
        {
            Descargas++;
            return Task.CompletedTask;
        }
    }

    /// <summary>Conferência falsa: dá o resultado da função para cada fala e guarda os pedidos.</summary>
    private sealed class FakeSentido(Func<FalaParaConferir, SentidoConferido?> resultado) : IConferenciaSentido
    {
        public List<PedidoSentido> Pedidos { get; } = [];

        public string Identificador => "fake-sentido";

        public Task<IReadOnlyList<SentidoConferido?>?> ConferirAsync(PedidoSentido pedido, CancellationToken cancellationToken)
        {
            Pedidos.Add(pedido);
            return Task.FromResult<IReadOnlyList<SentidoConferido?>?>([.. pedido.Falas.Select(resultado)]);
        }
    }

    private AvaliacaoDublagem CriarAvaliacao(
        IMedidorVoz medidor, IMotorTranscricao? motor = null, IConferenciaSentido? sentido = null, FakeExecutorProcesso? executor = null,
        ISeparadorVoz? separador = null, IAvaliadorEmocao? emocao = null)
    {
        // ffmpeg falso: o PCM extraído tem 20 s de silêncio a 16 kHz.
        executor ??= new FakeExecutorProcesso((_, args, _) =>
        {
            File.WriteAllBytes(args[^1], new byte[20 * AvaliacaoDublagem.Taxa * 2]);
            return new ResultadoProcesso(0, "", "");
        });
        var opcoes = new OpcoesDublagem { PastaCache = Path.Combine(_pasta.Caminho, "cache") };
        opcoes.Avaliacao.Margem = 0.5;
        opcoes.Avaliacao.FalasPorConferencia = 2;
        return new AvaliacaoDublagem(
            medidor, new FakeConversor(new InfoMidia(20, "matroska", 2, ["por", "eng"])), new FfmpegDublagem(executor, Opcoes.Arquivo()),
            Options.Create(opcoes), separador, motor, sentido, emocao);
    }

    private static MedidasFala Boas => new(Voz(), Voz(utmos: 3.4));

    [Fact]
    public async Task Mede_a_original_na_faixa_do_idioma_falado_e_a_dublada_na_primeira_faixa_e_descarrega_cada_servico()
    {
        var medidor = new FakeMedidor(Boas);
        var motor = new FakeMotor("Que que você tá olhando?");
        var sentido = new FakeSentido(_ => new SentidoConferido(true, 9, null));
        var executor = new FakeExecutorProcesso((_, args, _) =>
        {
            File.WriteAllBytes(args[^1], new byte[20 * AvaliacaoDublagem.Taxa * 2]);
            return new ResultadoProcesso(0, "", "");
        });
        var falas = new[] { Fala(0, 1, 2), Fala(1, 3, 5), Fala(2, 6, 7) };

        var r = await CriarAvaliacao(medidor, motor, sentido, executor)
            .AvaliarAsync(new PedidoAvaliacao("filme.mkv", "dublado.mkv", "en", "pt", falas), null, CancellationToken.None);

        Assert.Equal(SituacaoAvaliacao.AprovadaAcustica, r.Situacao);
        Assert.Contains("fake-medidor", r.Juiz, StringComparison.Ordinal);
        Assert.Contains("emoção: não avaliada", r.Juiz, StringComparison.Ordinal);
        Assert.Contains("0:a:1", executor.Chamadas[0].Argumentos); // "eng" é a 2ª faixa do original
        Assert.Contains("0:a:0", executor.Chamadas[1].Argumentos); // a dublada é a 1ª faixa da mídia dublada
        Assert.Equal(3, medidor.Pedidos.Count);
        Assert.Equal(3, motor.Chamadas);
        Assert.Equal(1, medidor.Descargas);
        Assert.Equal(1, motor.Descargas);

        // Fala do meio: janela de 2,5 a 5,5 s (margem 0,5) nas duas faixas.
        Assert.Equal(44 + (3 * AvaliacaoDublagem.Taxa * 2), medidor.Pedidos[1].Original.Length);
        Assert.Equal(medidor.Pedidos[1].Original.Length, medidor.Pedidos[1].Dublada.Length);

        // Sentido em grupos de 2, com as falas originais vizinhas como contexto.
        Assert.Equal(2, sentido.Pedidos.Count);
        Assert.Equal(["What are you looking at?"], sentido.Pedidos[1].Antes.TakeLast(1));
        Assert.Empty(sentido.Pedidos[1].Depois);
    }

    [Fact]
    public async Task Fala_igual_nao_e_medida_de_novo_na_proxima_tentativa()
    {
        var medidor = new FakeMedidor(Boas);
        var sentido = new FakeSentido(_ => new SentidoConferido(true, 9, null));
        var avaliacao = CriarAvaliacao(medidor, sentido: sentido);
        var falas = new[] { Fala(0, 1, 2), Fala(1, 3, 5, "Go.", "Vai.") };
        await avaliacao.AvaliarAsync(new PedidoAvaliacao("filme.mkv", "d1.mkv", "en", "pt", falas), null, CancellationToken.None);

        var mudadas = new[] { falas[0], falas[1] with { Texto = "Vai logo." } };
        await avaliacao.AvaliarAsync(new PedidoAvaliacao("filme.mkv", "d2.mkv", "en", "pt", mudadas) { Tentativa = 2 }, null, CancellationToken.None);

        Assert.Equal(2, medidor.Pedidos.Count); // o áudio (silêncio) é o mesmo: medidas do cache
        Assert.Equal(2, sentido.Pedidos.Count); // 1º: as duas falas; 2º: só a que mudou de texto
        Assert.Equal("Vai logo.", Assert.Single(sentido.Pedidos[1].Falas).Texto);
    }

    [Fact]
    public async Task Sentido_trocado_na_conferencia_reprova_a_dublagem()
    {
        var sentido = new FakeSentido(f => f.Texto == "O que você vê?" ? new SentidoConferido(false, 3, "ficou neutra") : new SentidoConferido(true, 9, null));
        var falas = new[] { Fala(0, 1, 2, texto: "O que você vê?"), Fala(1, 3, 5, "Go.", "Vai.") };

        var r = await CriarAvaliacao(new FakeMedidor(Boas), new FakeMotor("Vai."), sentido)
            .AvaliarAsync(new PedidoAvaliacao("filme.mkv", "d.mkv", "en", "pt", falas), null, CancellationToken.None);

        Assert.Equal(SituacaoAvaliacao.PrecisaRevisao, r.Situacao);
        Assert.True(r.Falas[0].Notas!.ProblemaGrave);
        Assert.Contains("ficou neutra", r.Falas[0].Notas!.Problemas[^1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task Sem_whisper_nem_conferencia_do_sentido_nao_passa()
    {
        var r = await CriarAvaliacao(new FakeMedidor(Boas))
            .AvaliarAsync(new PedidoAvaliacao("filme.mkv", "d.mkv", "en", "pt", [Fala(0, 1, 2)]), null, CancellationToken.None);

        Assert.Equal(SituacaoAvaliacao.PrecisaRevisao, r.Situacao);
        Assert.Contains("conteúdo não conferido", r.Motivo, StringComparison.Ordinal);
    }

    /// <summary>Separador falso: a "voz" é um WAV de 16 kHz com 20 s de silêncio.</summary>
    private sealed class FakeSeparador : ISeparadorVoz, IDescarregavel
    {
        public int Chamadas { get; private set; }

        public int Descargas { get; private set; }

        public string Identificador => "fake-separador";

        public async Task SepararAsync(string wavEntrada, string wavSaida, Action<double>? aoAvancar, CancellationToken cancellationToken)
        {
            Chamadas++;
            await File.WriteAllBytesAsync(wavSaida, VozGerada.Escrever(new short[20 * AvaliacaoDublagem.Taxa], AvaliacaoDublagem.Taxa), cancellationToken);
        }

        public Task DescarregarAsync(CancellationToken cancellationToken)
        {
            Descargas++;
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task Separa_a_voz_das_duas_faixas_e_guarda_a_da_original_para_a_proxima_tentativa()
    {
        var separador = new FakeSeparador();
        var executor = new FakeExecutorProcesso((_, args, _) =>
        {
            File.WriteAllBytes(args[^1], VozGerada.Escrever(new short[44100], 44100));
            return new ResultadoProcesso(0, "", "");
        });
        var midia = _pasta.Arquivo("filme.mkv", "x");
        var avaliacao = CriarAvaliacao(new FakeMedidor(Boas), new FakeMotor("Que que você tá olhando?"),
            new FakeSentido(_ => new SentidoConferido(true, 9, null)), executor, separador);

        var r = await avaliacao.AvaliarAsync(new PedidoAvaliacao(midia, "d1.mkv", "en", "pt", [Fala(0, 1, 2)]), null, CancellationToken.None);
        await avaliacao.AvaliarAsync(new PedidoAvaliacao(midia, "d2.mkv", "en", "pt", [Fala(0, 1, 2)]) { Tentativa = 2 }, null, CancellationToken.None);

        Assert.Equal(3, separador.Chamadas); // a original uma vez só; a dublada nas duas tentativas
        Assert.Equal(2, separador.Descargas);
        Assert.Contains("voz: fake-separador", r.Juiz, StringComparison.Ordinal);
    }

    /// <summary>Avaliador de emoção falso (no uso real, só um modelo validado).</summary>
    private sealed class FakeEmocao(double? nota) : IAvaliadorEmocao
    {
        public string Identificador => "fake-emocao";

        public Task<double?> AvaliarAsync(PedidoEmocaoOuvida pedido, CancellationToken cancellationToken) => Task.FromResult(nota);
    }

    [Fact]
    public async Task Com_avaliador_de_emocao_registrado_a_dublagem_pode_ser_aprovada_por_inteiro()
    {
        var r = await CriarAvaliacao(new FakeMedidor(Boas), new FakeMotor("Que que você tá olhando?"),
                new FakeSentido(_ => new SentidoConferido(true, 9, null)), emocao: new FakeEmocao(9))
            .AvaliarAsync(new PedidoAvaliacao("filme.mkv", "d.mkv", "en", "pt", [Fala(0, 1, 2)]), null, CancellationToken.None);

        Assert.Equal(SituacaoAvaliacao.Aprovada, r.Situacao);
        Assert.Equal(9, r.Emocao);
        Assert.Contains("emoção: fake-emocao", r.Juiz, StringComparison.Ordinal);
    }

    // ---- clientes dos serviços e arquivos ----------------------------------------------------------------------

    [Fact]
    public async Task Cliente_do_medidor_manda_as_duas_vozes_e_le_as_medidas()
    {
        const string resposta = """
            {"medidas":[{"utmos":3.1,"fala_s":1.2,"vozeado":0.7,"tom_hz":120.5,"tom_faixa_st":6.2,"tom_desvio_st":2.1,"tom_final_st":-1,
                         "intensidade_db":60,"intensidade_faixa_db":14,"pausas":1,"pausas_s":0.2,"silabas_s":4.4},
                        {"utmos":null,"fala_s":0,"vozeado":0,"tom_hz":null,"tom_faixa_st":null,"tom_desvio_st":null,"tom_final_st":null,
                         "intensidade_db":null,"intensidade_faixa_db":null,"pausas":0,"pausas_s":0,"silabas_s":null}],
             "segundos":0.2,"vram_mib":475}
            """;
        var handler = new FakeHttpHandler((_, _) => FakeHttpHandler.Json(resposta));
        var cliente = new ClienteMedidor(new HttpClient(handler) { BaseAddress = new Uri("http://avaliador.test:8005/") }, Options.Create(new OpcoesDublagem()));

        var m = await cliente.MedirAsync([1], [2, 3], CancellationToken.None);

        Assert.Equal(3.1, m.Original.Utmos);
        Assert.Equal(6.2, m.Original.TomFaixa);
        Assert.Equal(1, m.Original.Pausas);
        Assert.Null(m.Dublada.Utmos);
        Assert.Equal(0, m.Dublada.FalaSegundos);
        using var corpo = System.Text.Json.JsonDocument.Parse(Assert.Single(handler.Recebidas).Corpo);
        Assert.Equal(["AQ==", "AgM="], corpo.RootElement.GetProperty("audios").EnumerateArray().Select(a => a.GetString()));
        Assert.Equal("http://avaliador.test:8005/medir", handler.Recebidas[0].Requisicao.RequestUri!.ToString());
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

        var notas = Nota(6, grave: true) with { Medidas = Boas, Ouvido = "Oi.", ErroPalavras = 0 };
        var a = AvaliacaoDublagem.Julgar(falas, [notas], 8, 2, "medidas") with { GeralPorTentativa = [5.5, 6] };
        var arquivo = _pasta.Arquivo("d.mkv.avaliacao.json", JsonDublagem.SerializarAvaliacao(a));
        var texto = await File.ReadAllTextAsync(arquivo);
        var lida = (await JsonDublagem.LerAvaliacaoAsync(arquivo, CancellationToken.None))!;
        Assert.Contains("\"aprovada\": false", texto, StringComparison.Ordinal);
        Assert.Contains("\"emocaoAvaliada\": false", texto, StringComparison.Ordinal);
        Assert.Equal(SituacaoAvaliacao.PrecisaRevisao, lida.Situacao);
        Assert.False(lida.Aprovada);
        Assert.Equal(a.Motivo, lida.Motivo);
        Assert.True(lida.Falas[0].Notas!.ProblemaGrave);
        Assert.Equal(3.4, lida.Falas[0].Notas!.Medidas!.Dublada.Utmos);
        Assert.Equal([5.5, 6], lida.GeralPorTentativa);
    }
}
