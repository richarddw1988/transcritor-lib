using System.Buffers.Binary;
using Microsoft.Extensions.Options;
using Transcritor.Arquivo.Midia;
using Transcritor.Arquivo.Separacao;
using Transcritor.Core;
using Transcritor.Core.Contratos;
using Transcritor.Core.Erros;
using Transcritor.Core.Legendas;
using Transcritor.Core.Modelos;
using Transcritor.Core.Processos;
using Transcritor.Dublagem;

namespace Transcritor.Tests;

public sealed class DublagemDubladorTests : IDisposable
{
    [Theory]
    [InlineData("Provavelmente só pássaros.", "Serão só pássaros.", true)]
    [InlineData("Espantar eles?", "Assustá-los?", true)]
    [InlineData("a única coisa que podia pará-lo.", "a que podia detê-lo.", true)]
    [InlineData("Então, o que é que ele quer?", "O que ele quer?", false)]
    [InlineData("Você acha que ele vem?", "Será que ele vem?", false)]
    [InlineData("Eu vou no próximo verão, tá?", "Vou no próximo verão.", false)]
    public void Curta_com_jeito_de_texto_escrito_e_recusada(string completa, string curta, bool escrita) =>
        Assert.Equal(escrita, RevisaoTraducao.FormaEscritaNova(completa, curta));

    [Theory]
    [InlineData("You're gonna drag a bear back yourself?", true, false, "Vai arrastar um urso sozinha?")]
    [InlineData("You're gonna drag a bear back yourself?", false, true, "Vai arrastar um urso sozinho?")]
    [InlineData("I dragged it back myself.", false, true, "Vai arrastar um urso sozinha?")]
    [InlineData("He did it alone.", true, true, "Vai arrastar um urso sozinho?")]
    public void Sozinho_concorda_com_quem_o_original_aponta(string original, bool ouvinte, bool falante, string esperado) =>
        Assert.Equal(esperado, RevisaoTraducao.Sozinha(original, "Vai arrastar um urso sozinho?", ouvinte, falante));

    private readonly PastaTemporaria _pasta = new();

    public void Dispose() => _pasta.Dispose();

    /// <summary>WAV 16 bits mono com <paramref name="segundos"/> de um tom constante.</summary>
    internal static byte[] Wav(double segundos, int taxa = 24000)
    {
        var amostras = (int)Math.Round(segundos * taxa);
        var b = new byte[44 + (amostras * 2)];
        "RIFF"u8.CopyTo(b);
        BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(4), b.Length - 8);
        "WAVE"u8.CopyTo(b.AsSpan(8));
        "fmt "u8.CopyTo(b.AsSpan(12));
        BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(16), 16);
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(20), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(22), 1);
        BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(24), taxa);
        BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(28), taxa * 2);
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(32), 2);
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(34), 16);
        "data"u8.CopyTo(b.AsSpan(36));
        BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(40), amostras * 2);
        for (var i = 0; i < amostras; i++)
        {
            BinaryPrimitives.WriteInt16LittleEndian(b.AsSpan(44 + (i * 2)), 1000);
        }

        return b;
    }

    /// <summary>Voz falsa: 15 caracteres por segundo no ritmo natural, ou a duração pedida.</summary>
    private sealed class FakeVoz : IVozDublagem, IDescarregavel
    {
        public List<PedidoVoz> Pedidos { get; } = [];

        public int Descargas { get; private set; }

        public string Identificador => "fake-voz";

        public Task<byte[]> FalarAsync(PedidoVoz pedido, CancellationToken cancellationToken)
        {
            Pedidos.Add(pedido);
            return Task.FromResult(Wav(pedido.Duracao ?? (pedido.Texto.Length / 15.0)));
        }

        public Task DescarregarAsync(CancellationToken cancellationToken)
        {
            Descargas++;
            return Task.CompletedTask;
        }
    }

    private sealed class FakeAdaptador(
        Func<PedidoEncurtar, string> encurtar, Func<PedidoDividir, IReadOnlyList<string>?>? dividir = null,
        Func<PedidoAlongar, string>? alongar = null, Func<PedidoFalado, IReadOnlyList<string>?>? falar = null,
        Func<PedidoConferirCurta, bool?>? sentido = null, Func<PedidoSentido, bool?>? sentidoDublado = null)
        : IAdaptadorDublagem
    {
        public List<PedidoSentido> Sentidos { get; } = [];

        public Task<bool?> ConferirSentidoAsync(PedidoSentido pedido, CancellationToken cancellationToken)
        {
            Sentidos.Add(pedido);
            return Task.FromResult(sentidoDublado?.Invoke(pedido));
        }

        public List<PedidoConferirCurta> Conferidas { get; } = [];

        public Task<bool?> MesmoSentidoAsync(PedidoConferirCurta pedido, CancellationToken cancellationToken)
        {
            Conferidas.Add(pedido);
            return Task.FromResult(sentido?.Invoke(pedido));
        }

        public List<PedidoFalado> Falados { get; } = [];

        public Task<IReadOnlyList<string>?> FalarAsync(PedidoFalado pedido, CancellationToken cancellationToken)
        {
            Falados.Add(pedido);
            return Task.FromResult(falar?.Invoke(pedido));
        }

        public List<PedidoEncurtar> Pedidos { get; } = [];

        /// <summary>Versões com as vizinhas; nulo = o adaptador não faz (padrão da interface).</summary>
        public Func<PedidoOpcoesCurtas, IReadOnlyList<string>>? Opcoes { get; init; }

        public Func<PedidoNotaCurta, double?>? Nota { get; init; }

        public List<PedidoOpcoesCurtas> PedidosOpcoes { get; } = [];

        public Task<IReadOnlyList<string>> EncurtarOpcoesAsync(PedidoOpcoesCurtas pedido, CancellationToken cancellationToken)
        {
            PedidosOpcoes.Add(pedido);
            return Task.FromResult(Opcoes?.Invoke(pedido) ?? []);
        }

        public Task<double?> NotaNoContextoAsync(PedidoNotaCurta pedido, CancellationToken cancellationToken) =>
            Task.FromResult(Nota?.Invoke(pedido));

        public Func<PedidoNatural, string?>? Natural { get; init; }

        public Func<PedidoPreferir, double?>? Preferir { get; init; }

        public Task<string?> NaturalizarAsync(PedidoNatural pedido, CancellationToken cancellationToken) => Task.FromResult(Natural?.Invoke(pedido));

        /// <summary>Chance de a versão nova ter perdido uma ideia; nulo = não conferiu (padrão da interface).</summary>
        public Func<PedidoConferirCurta, double?>? Perdeu { get; init; }

        public Task<double?> PerdeuIdeiaAsync(PedidoConferirCurta pedido, CancellationToken cancellationToken) => Task.FromResult(Perdeu?.Invoke(pedido));

        public Task<double?> PreferirAsync(PedidoPreferir pedido, CancellationToken cancellationToken) => Task.FromResult(Preferir?.Invoke(pedido));

        public List<PedidoAlongar> Alongamentos { get; } = [];

        public Task<string> AlongarAsync(PedidoAlongar pedido, CancellationToken cancellationToken)
        {
            Alongamentos.Add(pedido);
            return Task.FromResult(alongar?.Invoke(pedido) ?? pedido.Traducao);
        }

        public List<PedidoDividir> Divisoes { get; } = [];

        public string Identificador => "fake-adaptador";

        public Task<string> EncurtarAsync(PedidoEncurtar pedido, CancellationToken cancellationToken)
        {
            Pedidos.Add(pedido);
            return Task.FromResult(encurtar(pedido));
        }

        public Task<IReadOnlyList<string>?> DividirAsync(PedidoDividir pedido, CancellationToken cancellationToken)
        {
            Divisoes.Add(pedido);
            return Task.FromResult(dividir?.Invoke(pedido));
        }
    }

    /// <summary>Frase com uma palavra a cada 0,5 s; "," depois das palavras de índice em <paramref name="virgulas"/>.</summary>
    private static Frase Longa(double inicio, string texto, string traducao, params int[] virgulas)
    {
        var palavras = texto.Split(' ').Select((w, i) =>
            new Palavra(virgulas.Contains(i) ? w + "," : w, inicio + (i * 0.5), inicio + (i * 0.5) + 0.4, 0.9)).ToList();
        return new Frase(inicio, palavras[^1].Fim, string.Join(' ', palavras.Select(p => p.Texto)), traducao, palavras);
    }

    [Fact]
    public async Task Frase_longa_e_dublada_em_partes_no_tempo_de_cada_parte()
    {
        // 16 palavras = 7,9 s, vírgula depois da 7ª (3,4 s): duas partes. A tradução não tem vírgula ali: o modelo corta.
        var adaptador = new FakeAdaptador(p => p.Traducao, _ => ["Primeiro pedaço da frase", "e o segundo pedaço dela."]);
        var (dublador, _, _) = Criar(adaptador);

        var r = await dublador.DublarAsync(
            Pedido(Longa(10, "one two three four five six seven eight nine ten eleven twelve thirteen fourteen fifteen sixteen",
                "Primeiro pedaço da frase e o segundo pedaço dela.", 6)),
            null, CancellationToken.None);

        var divisao = Assert.Single(adaptador.Divisoes);
        Assert.Equal(["one two three four five six seven,", "eight nine ten eleven twelve thirteen fourteen fifteen sixteen"], divisao.PartesOriginal);
        Assert.Equal(2, r.Falas.Count);
        Assert.Equal([1, 2], r.Falas.Select(f => f.Parte));
        Assert.InRange(r.Falas[0].Inicio, 10, 10.3); // a 1ª palavra ("one", 0,5 s) começa pelo tamanho dela (InicioFrase)
        Assert.Equal(13.6, r.Falas[1].Inicio, 3); // "eight" (0,4 s) também começa pelo tamanho dela: 13,9 − 0,3
    }

    [Fact]
    public async Task Divisao_que_reescreve_a_traducao_e_trocada_pela_reparticao_no_tempo_de_cada_parte()
    {
        var adaptador = new FakeAdaptador(p => p.Traducao, _ => ["Primeira parte,", "segunda parte diferente."]);
        var (dublador, _, _) = Criar(adaptador);

        var r = await dublador.DublarAsync(
            Pedido(Longa(10, "one two three four five six seven eight nine ten eleven twelve thirteen fourteen fifteen sixteen",
                "Primeiro pedaço da frase e o segundo pedaço dela.", 6)),
            null, CancellationToken.None);

        // As palavras são as da tradução (não as que o modelo inventou), cortadas perto da proporção 3,4 s : 4,4 s.
        Assert.Equal(["Primeiro pedaço", "da frase e o segundo pedaço dela."], r.Falas.Select(f => f.Texto));
    }

    [Fact]
    public async Task Divisao_desproporcional_ao_tempo_de_boca_e_refeita()
    {
        // O modelo deu quase tudo à 2ª parte; a 1ª (3,4 s de 7,9 s) ficaria muda no fim.
        var adaptador = new FakeAdaptador(p => p.Traducao, _ => ["Primeiro", "pedaço da frase e o segundo pedaço dela."]);
        var (dublador, _, _) = Criar(adaptador);

        var r = await dublador.DublarAsync(
            Pedido(Longa(10, "one two three four five six seven eight nine ten eleven twelve thirteen fourteen fifteen sixteen",
                "Primeiro pedaço da frase e o segundo pedaço dela.", 6)),
            null, CancellationToken.None);

        Assert.Equal(["Primeiro pedaço", "da frase e o segundo pedaço dela."], r.Falas.Select(f => f.Texto));
    }

    [Fact]
    public async Task Frase_longa_e_cortada_primeiro_onde_a_boca_para()
    {
        // 10 s sem vírgula, com a boca parada de 4,0 a 4,8 s: duas partes na pausa, não três pedaços iguais por cima dela.
        // Juntas passam de 6 s, então o corte fica, mas sem silêncio.
        var palavras = Enumerable.Range(0, 20).Select(i => new Palavra("w" + i, i * 0.5, (i + 1) * 0.5, 0.9)).ToList();
        var db = Enumerable.Range(0, 1100).Select(q => q / 100.0 is >= 4.0 and < 4.8 or >= 10 ? -60f : -20f).ToArray();
        var (dublador, _, _) = Criar(new FakeAdaptador(p => p.Traducao));
        var unidade = new Dublador.Unidade([0], 0, 10, string.Join(' ', palavras.Select(p => p.Texto)), "um dois três quatro cinco seis sete oito nove dez", null)
        {
            Palavras = palavras,
        };

        var partes = await dublador.DividirLongasAsync([unidade], "en", "pt", null, CancellationToken.None, new BocaOriginal(db));

        Assert.Equal(2, partes.Count);
        Assert.Equal(4.8, partes[0].Fim, 2); // pausa no meio da oração (sem vírgula): a voz não para nela
        Assert.Equal(4.8, partes[1].Inicio, 2);
        Assert.Equal("um dois três quatro cinco", partes[0].Texto); // 4,8 s de 10 s: 5 das 10 palavras
    }

    /// <summary>Voz que devolve áudio vazio nas primeiras <paramref name="vazias"/> vezes.</summary>
    private sealed class VozQueFalha(int vazias) : IVozDublagem
    {
        public List<PedidoVoz> Pedidos { get; } = [];

        public string Identificador => "voz-que-falha";

        public Task<byte[]> FalarAsync(PedidoVoz pedido, CancellationToken cancellationToken)
        {
            Pedidos.Add(pedido);
            return Task.FromResult(Wav(Pedidos.Count <= vazias ? 0 : 1));
        }
    }

    [Fact]
    public void Corta_so_em_pontuacao_ou_pausa_e_nao_deixa_parte_curta()
    {
        // Vírgula em 1,4 s (cedo demais para alvo 3 s) e em 4,4 s; depois dela sobram 2,4 s (>= 1,5 s).
        var p = Longa(0, "a b c d e f g h i j k l m n", "x", 2, 8).Palavras;
        Assert.Equal([(0, 8), (9, 13)], DivisaoFrase.Partes(p, 3).Select(x => (x.De, x.Ate)));

        // Com só 0,9 s depois da vírgula, não corta (a parte ficaria curta demais).
        Assert.Single(DivisaoFrase.Partes(Longa(0, "a b c d e f g h i j k", "x", 2, 8).Palavras, 3));
        Assert.Single(DivisaoFrase.Partes(Longa(0, "a b c d e f g h", "x").Palavras, 2)); // sem pontuação nem pausa
    }

    /// <summary>Fundo mudo: a voz separada é a mixagem inteira.</summary>
    private sealed class FundoMudo : ISeparadorFundo
    {
        public Task<byte[]> SepararFundoAsync(byte[] wav, CancellationToken cancellationToken) =>
            Task.FromResult<byte[]>([.. wav[..44], .. new byte[wav.Length - 44]]);
    }

    [Fact]
    public async Task Sussurro_do_ator_vem_da_voz_separada()
    {
        // O PCM do canal central do teste está vazio: só a voz separada (sem tom nenhum) pode dar a etiqueta.
        var (dublador, _, _) = Criar(new FakeAdaptador(p => p.Traducao), new FundoMudo(), o => o.EntregaDoAtor = true);

        var r = await dublador.DublarAsync(Pedido(F(0, 1, "Come here now.", "Venha aqui agora.")), null, CancellationToken.None);

        Assert.Contains("whisper", Assert.Single(r.Falas).Emocao, StringComparison.Ordinal);
    }

    private sealed class FakeFundo : ISeparadorFundo
    {
        public int Partes { get; private set; }

        public Task<byte[]> SepararFundoAsync(byte[] wav, CancellationToken cancellationToken)
        {
            Partes++;
            return Task.FromResult(wav);
        }
    }

    /// <summary>Frase com as palavras em sequência a partir de <paramref name="inicio"/>, cada uma com a duração de uma palavra falada.</summary>
    private static Frase F(double inicio, double fim, string texto, string? traducao)
    {
        var palavras = new List<Palavra>();
        var t = inicio;
        var textos = texto.Split(' ');
        for (var i = 0; i < textos.Length; i++)
        {
            // Duração de uma palavra falada (a mesma estimativa do MontadorFrases), sem passar do fim da frase.
            var ate = Math.Min(fim, t + (0.05 * textos[i].Length));
            palavras.Add(new Palavra(textos[i], t, ate, 0.9));
            t = ate;
        }

        return new(inicio, fim, texto, traducao, palavras);
    }

    private (Dublador Dublador, FakeVoz Voz, FakeExecutorProcesso Ffmpeg) Criar(
        IAdaptadorDublagem? adaptador = null, ISeparadorFundo? fundo = null, Action<OpcoesDublagem>? ajustar = null,
        IVozDublagem? outraVoz = null, ITradutor? tradutor = null, IAnalisadorIntencao? intencao = null)
    {
        var voz = new FakeVoz();
        var executor = new FakeExecutorProcesso((_, args, _) =>
        {
            // Recorte: grava 1 s no WAV de saída; ritmo (atempo): a entrada com a duração dividida pelo fator; mixagem:
            // grava a mídia de saída.
            var saida = args[^1];
            var ritmo = args.FirstOrDefault(a => a.StartsWith("atempo=", StringComparison.Ordinal));
            var segundos = ritmo is null
                ? 1
                : TrilhaVoz.Duracao(File.ReadAllBytes(args[args.ToList().IndexOf("-i") + 1]))
                    / double.Parse(ritmo["atempo=".Length..], System.Globalization.CultureInfo.InvariantCulture);
            File.WriteAllBytes(saida, saida.EndsWith(".wav", StringComparison.Ordinal) ? Wav(segundos) : [1]);
            return new ResultadoProcesso(0, "", "");
        });
        var opcoes = new OpcoesDublagem
        {
            PastaCache = Path.Combine(_pasta.Caminho, "cache"), Fundo = fundo is not null ? ModoFundo.Sempre : ModoFundo.Nunca,
        };
        ajustar?.Invoke(opcoes);
        var conversor = new FakeConversor(new InfoMidia(30, "matroska", 2, ["por", "eng"]));
        var dublador = new Dublador(
            outraVoz ?? voz, conversor, new FfmpegDublagem(executor, Opcoes.Arquivo()), Options.Create(opcoes), Opcoes.Arquivo(),
            tradutor ?? new FakeTradutor(), adaptador, fundo, intencao: intencao);
        return (dublador, voz, executor);
    }

    [Fact]
    public async Task Voz_vazia_e_pedida_de_novo_com_outra_semente()
    {
        var voz = new VozQueFalha(1);
        var (dublador, _, _) = Criar(ajustar: o => o.Voz = ModoVoz.Fixa, outraVoz: voz);

        var r = await dublador.DublarAsync(Pedido(F(1, 3, "Hello there, everyone.", "Olá, pessoal.")), null, CancellationToken.None);

        Assert.Equal(2, voz.Pedidos.Count);
        Assert.NotEqual(voz.Pedidos[0].Semente ?? 0, voz.Pedidos[1].Semente ?? 0);
        Assert.True(r.Falas[0].Fim - r.Falas[0].Inicio > 0.5); // a fala tem voz, não 0 s
    }

    /// <summary>Tradutor que só traduz o começo de um texto longo (como o modelo fez com 22 s de conversa sem pontuação).</summary>
    private sealed class TradutorQueTrunca : ITradutor
    {
        public string Identificador => "tradutor-que-trunca";

        public Task<string> TraduzirFraseAsync(PedidoTraducaoFrase pedido, CancellationToken cancellationToken) =>
            Task.FromResult(pedido.Texto.Length > 60 ? "Curta." : "pt " + pedido.Texto);

        public Task<IReadOnlyList<string>> TraduzirFrasesAsync(
            IReadOnlyList<string> frases, string origem, string destino, IProgress<double>? progresso, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<string>>(frases.Select(f => f.Length > 60 ? "Curta." : "pt " + f).ToList());

        public Task<string> TraduzirPalavraAsync(PedidoTraducaoPalavra pedido, CancellationToken cancellationToken) =>
            Task.FromResult(pedido.Palavra);
    }

    [Fact]
    public async Task Frase_longa_com_traducao_truncada_e_traduzida_por_pedacos()
    {
        // 3 falas de 4 s que o reconhecimento juntou numa frase de 14,6 s sem pontuação; o tradutor só devolveu "Curta.".
        var palavras = new List<Palavra>();
        foreach (var (inicio, letra) in new[] { (1.0, "a"), (6.0, "b"), (10.6, "c") })
        {
            palavras.AddRange(Enumerable.Range(0, 8).Select(i => new Palavra(letra + i, inicio + (i * 0.5), inicio + ((i + 1) * 0.5), 0.9)));
        }

        var frase = new Frase(1, 14.6, string.Join(' ', palavras.Select(p => p.Texto)), "Curta.", palavras);
        var (dublador, _, _) = Criar(ajustar: o => o.Voz = ModoVoz.Fixa, tradutor: new TradutorQueTrunca());

        var r = await dublador.DublarAsync(Pedido(frase), null, CancellationToken.None);

        Assert.Equal(["pt a0 a1 a2 a3 a4 a5 a6 a7", "pt b0 b1 b2 b3 b4 b5 b6 b7", "pt c0 c1 c2 c3 c4 c5 c6 c7"], r.Falas.Select(f => f.Texto));
        // Cada pedaço começa na 1ª palavra dele (0,5 s para 2 letras: começa pelo tamanho dela, 0,35 s depois).
        Assert.Equal([1.35, 6.35, 10.95], r.Falas.Select(f => Math.Round(f.Inicio, 2)));
    }

    private PedidoDublagem Pedido(params Frase[] frases) =>
        new(Path.Combine(_pasta.Caminho, "filme.mkv"), new ResultadoTranscricao(new InfoArquivo("h", 30, "en"), frases), "pt");

    [Fact]
    public async Task Dubla_na_faixa_do_idioma_falado_e_grava_mkv_com_a_faixa_dublada_como_padrao()
    {
        var (dublador, voz, ffmpeg) = Criar(ajustar: o => o.Voz = ModoVoz.Fixa);

        var r = await dublador.DublarAsync(Pedido(F(1, 3, "Hello there.", "Olá.")), null, CancellationToken.None);

        Assert.EndsWith("filme.dublado.pt.mkv", r.Midia, StringComparison.Ordinal);
        Assert.True(File.Exists(r.Relatorio));
        Assert.Single(r.Falas);
        Assert.Equal(1, r.Falas[0].Inicio);
        // A faixa em inglês é a segunda do arquivo (0:a:1): é dela que sai a voz a clonar.
        Assert.Contains(ffmpeg.Chamadas, c => c.Argumentos.Contains("0:a:1"));
        var mix = ffmpeg.Chamadas[^1].Argumentos;
        Assert.Contains("language=por", mix);
        Assert.Contains("0:s?", mix);
        Assert.Equal("default", mix[mix.ToList().LastIndexOf("-disposition:a:0") + 1]);
        Assert.All(voz.Pedidos, p => Assert.NotNull(p.Referencia));
    }

    [Fact]
    public async Task Modo_instrucao_gera_cada_fala_so_da_instrucao_sem_clonar_ninguem()
    {
        var (dublador, voz, ffmpeg) = Criar(ajustar: o => o.Voz = ModoVoz.Instrucao);

        await dublador.DublarAsync(Pedido(F(1, 3, "Hello there.", "Olá."), F(4, 6, "Bye now.", "Tchau.")), null, CancellationToken.None);

        Assert.All(voz.Pedidos, p =>
        {
            Assert.Null(p.Referencia);
            Assert.Equal("male, portuguese accent", p.Instrucao); // a emoção (ligada por padrão) põe o sotaque, como no treino do adaptador
        });
        Assert.DoesNotContain(ffmpeg.Chamadas, c => c.Argumentos.Contains("-ss")); // nenhum recorte do original
    }

    [Fact]
    public async Task Dublagem_para_ingles_pede_sotaque_americano()
    {
        var (dublador, voz, _) = Criar();
        var pedido = new PedidoDublagem(
            Path.Combine(_pasta.Caminho, "filme.mkv"), new ResultadoTranscricao(new InfoArquivo("h", 30, "pt"), [F(1, 3, "Olá.", "Hello.")]), "en");

        await dublador.DublarAsync(pedido, null, CancellationToken.None);

        Assert.Equal("male, american accent", voz.Pedidos[0].Instrucao);
        Assert.All(voz.Pedidos.Skip(1), p => Assert.Equal("american accent", p.Instrucao));
    }

    [Fact]
    public async Task Por_padrao_gera_uma_amostra_sem_clonar_ninguem_e_clona_ela_em_todas_as_falas()
    {
        var (dublador, voz, ffmpeg) = Criar();

        await dublador.DublarAsync(Pedido(F(1, 3, "Hello there.", "Olá."), F(4, 6, "Bye now.", "Tchau.")), null, CancellationToken.None);

        var amostra = voz.Pedidos[0];
        Assert.Null(amostra.Referencia);
        Assert.Equal("male, portuguese accent", amostra.Instrucao); // sotaque pela emoção, ligada por padrão
        Assert.All(voz.Pedidos.Skip(1), p =>
        {
            Assert.NotNull(p.Referencia);
            Assert.Equal("portuguese accent", p.Instrucao); // só o sotaque da emoção ligada; nenhuma fala clonada pede outra voz
        });
        // Nada do áudio original vira referência de voz (a mídia só é lida para a mixagem e o nível de cada fala).
        Assert.DoesNotContain(ffmpeg.Chamadas, c => c.Argumentos.Contains("-ss")); // nenhum recorte do original
    }

    [Fact]
    public async Task Com_sotaque_na_instrucao_volta_o_portuguese_accent()
    {
        var (dublador, voz, _) = Criar(ajustar: o => o.SotaqueNaInstrucao = true);

        await dublador.DublarAsync(Pedido(F(1, 3, "Hello there.", "Olá.")), null, CancellationToken.None);

        Assert.Equal("male, portuguese accent", voz.Pedidos[0].Instrucao);
        Assert.All(voz.Pedidos.Skip(1), p => Assert.Equal("portuguese accent", p.Instrucao));
    }

    /// <summary>Voz falsa cuja fala dura 2 s + 0,1 s por semente, para a impressão saber de que semente ela é.</summary>
    private sealed class VozPorSemente : IVozDublagem
    {
        public List<PedidoVoz> Pedidos { get; } = [];

        public string Identificador => "fake-voz-semente";

        public Task<byte[]> FalarAsync(PedidoVoz pedido, CancellationToken cancellationToken)
        {
            Pedidos.Add(pedido);
            return Task.FromResult(Wav(2 + (0.1 * (pedido.Semente ?? 0))));
        }
    }

    /// <summary>Impressão falsa: a amostra (1 s) e a fala da semente 2 (2,2 s) têm o mesmo timbre; as outras, cosseno 0,6.</summary>
    private sealed class ImpressaoPorDuracao : IImpressaoVoz
    {
        public int Pedidos { get; private set; }

        public Task<ImpressaoVoz> ImpressaoAsync(byte[] wav, CancellationToken cancellationToken)
        {
            Pedidos++;
            var segundos = Math.Round(TrilhaVoz.Duracao(wav), 1);
            float[] v = segundos is 1 or 2.2 ? [1, 0] : [0.6f, 0.8f];
            return Task.FromResult(new ImpressaoVoz(v, null));
        }
    }

    private Dublador DubladorComImpressao(
        IVozDublagem voz, IImpressaoVoz impressao, int sementes, bool melodia = false, IConversorTimbre? conversorTimbre = null,
        bool evitarFimSeco = false, IMotorTranscricao? transcricao = null)
    {
        var executor = new FakeExecutorProcesso((_, args, _) =>
        {
            File.WriteAllBytes(args[^1], args[^1].EndsWith(".wav", StringComparison.Ordinal) ? Wav(1) : [1]);
            return new ResultadoProcesso(0, "", "");
        });
        return new Dublador(
            voz, new FakeConversor(new InfoMidia(30, "matroska", 2, ["por", "eng"])), new FfmpegDublagem(executor, Opcoes.Arquivo()),
            Options.Create(new OpcoesDublagem
            {
                PastaCache = Path.Combine(_pasta.Caminho, "cache"), Fundo = ModoFundo.Nunca, SementesPorFala = sementes,
                MelodiaDoAtor = melodia, EvitarFimSeco = evitarFimSeco,
            }),
            Opcoes.Arquivo(), new FakeTradutor(), null, null, impressao, conversorTimbre: conversorTimbre, transcricao: transcricao);
    }

    /// <summary>Impressão falsa: todas com o mesmo timbre; faixa de tom 2 st na semente padrão, 9 na 1 e 5 na 2.</summary>
    private sealed class VozAnotada : IVozDublagem
    {
        public List<PedidoVoz> Pedidos { get; } = [];

        public string Identificador => "anotada";

        public Task<byte[]> FalarAsync(PedidoVoz pedido, CancellationToken cancellationToken)
        {
            Pedidos.Add(pedido);
            return Task.FromResult(Wav(1));
        }
    }

    /// <summary>Voz falsa: cada semente dura 0,1 s a mais.</summary>
    private sealed class VozCrescente : IVozDublagem
    {
        public string Identificador => "por-semente";

        public Task<byte[]> FalarAsync(PedidoVoz pedido, CancellationToken cancellationToken) => Task.FromResult(Wav(1 + (0.1 * (pedido.Semente ?? 0))));
    }

    [Fact]
    public async Task Fala_curta_que_a_voz_nao_diz_troca_pela_semente_que_diz()
    {
        static TranscricaoBruta Ouvido(string t) => new("pt", 1, [new SegmentoBruto(0, 1, t)], []);
        var motor = new FakeMotorSequencia(Ouvido("Sempre."), Ouvido("Sempre."), Ouvido("Senta."));
        var dublador = DubladorComImpressao(new VozCrescente(), new ImpressaoDeMulher(Wav(2)), sementes: 4, transcricao: motor);
        List<Dublador.Unidade> unidades =
            [new([0], 0, 1, "Sit down.", "Senta.", null), new([1], 2, 5, "Come here right now.", "Vem aqui agora mesmo.", null)];
        var vozes = new byte[][] { Wav(1), Wav(1) };

        await dublador.OuvirCurtasAsync(unidades, _ => new(Wav(2), "Amostra."), vozes, "pt", _pasta.Caminho, CancellationToken.None);

        Assert.Equal(3, motor.TamanhosWav.Count); // a longa não é ouvida
        Assert.Equal(1.2, TrilhaVoz.Duracao(vozes[0]), 2);
        Assert.Equal(Wav(1), vozes[1]);
    }

    /// <summary>Amostra normal de mulher; a sussurrada só volta a soar de mulher com a 2ª subida de formantes.</summary>
    private sealed class ImpressaoDeMulher(byte[] normal) : IImpressaoVoz
    {
        public Task<ImpressaoVoz> ImpressaoAsync(byte[] wav, CancellationToken cancellationToken)
        {
            var mulher = wav.SequenceEqual(normal) || wav.SequenceEqual(Sussurro.DaVoz(normal, Sussurro.Subidas[1]));
            return Task.FromResult(new ImpressaoVoz([1, 0], null) { Genero = mulher ? new(0.9, 0.1, 0) : new(0.1, 0.9, 0) });
        }
    }

    [Fact]
    public async Task Fala_que_o_ator_sussurra_clona_a_amostra_do_personagem_sussurrada_e_as_outras_a_normal()
    {
        var normal = Wav(2);
        var voz = new VozAnotada();
        var dublador = DubladorComImpressao(voz, new ImpressaoDeMulher(normal), sementes: 1);
        var referencia = new Dublador.Referencia(normal, "Amostra.");
        List<Dublador.Unidade> unidades =
        [
            new([0], 0, 2, "Run.", "Corre, anda.", null), new([1], 3, 5, "By one.", "Por apenas um.", null) { Sussurrada = true },
        ];

        await dublador.GerarNaturaisAsync(unidades, _ => referencia, new byte[2][], "pt", null, 0, CancellationToken.None);

        Assert.Equal(normal, voz.Pedidos.First(p => p.Texto == "Corre, anda.").Referencia);
        Assert.Equal(Sussurro.DaVoz(normal, Sussurro.Subidas[1]), voz.Pedidos.First(p => p.Texto == "Por apenas um.").Referencia);
    }

    [Fact]
    public async Task Com_conversor_de_timbre_a_referencia_sussurrada_leva_tambem_a_interpretacao_no_timbre_do_personagem()
    {
        var normal = Wav(2);
        var propria = Sussurro.DaVoz(normal, Sussurro.Subidas[1]);
        var voz = new VozAnotada();
        var conversor = new TimbreAnotado(Wav(3));
        var dublador = DubladorComImpressao(voz, new ImpressaoDeMulher(normal), sementes: 1, conversorTimbre: conversor);
        List<Dublador.Unidade> unidades =
        [
            new([0], 0, 2, "By one.", "Por apenas um.", null) { Sussurrada = true, Emocao = "whisper", CurvaAtor = null },
        ];

        await dublador.GerarNaturaisAsync(
            unidades, _ => new Dublador.Referencia(normal, "Amostra.", "portuguese accent"), new byte[1][], "pt", null, 0, CancellationToken.None);

        Assert.Equal("female, portuguese accent, whisper", voz.Pedidos[0].Instrucao); // a voz desenhada, sem clonar
        Assert.Null(voz.Pedidos[0].Referencia);
        Assert.Equal(propria, conversor.Referencia);
        var fala = voz.Pedidos.First(p => p.Texto == "Por apenas um.");
        Assert.Equal(Sussurro.ComInterpretacao(propria, Wav(3)), fala.Referencia);
        Assert.Equal("Amostra. " + Dublador.AmostraVoz("pt"), fala.TextoReferencia);
        Assert.Equal("portuguese accent, whisper", fala.Instrucao);
        Assert.Null(fala.Curva);
    }

    private sealed class TimbreEmFila(byte[][] saidas) : IConversorTimbre
    {
        public int Pedidos { get; private set; }

        public Task<byte[]> ConverterTimbreAsync(byte[] voz, byte[] referencia, double forca, CancellationToken cancellationToken) =>
            Task.FromResult(saidas[Pedidos++]);
    }

    [Fact]
    public async Task Interpretacao_que_vibra_e_desenhada_de_novo_com_outra_semente_ate_sair_so_ar()
    {
        var normal = Wav(2);
        var voz = new VozAnotada();
        var conversor = new TimbreEmFila([Vibrando(1), Soprada(2), Soprada(3)]);
        var dublador = DubladorComImpressao(voz, new ImpressaoDeMulher(normal), sementes: 3, conversorTimbre: conversor);
        List<Dublador.Unidade> unidades = [new([0], 0, 2, "By one.", "Por apenas um.", null) { Sussurrada = true }];

        await dublador.GerarNaturaisAsync(unidades, _ => new Dublador.Referencia(normal, "Amostra."), new byte[1][], "pt", null, 0, CancellationToken.None);

        Assert.Equal(2, conversor.Pedidos); // a 2ª já é só ar: não tenta a 3ª
        Assert.Equal(
            Sussurro.ComInterpretacao(Sussurro.DaVoz(normal, Sussurro.Subidas[1]), Soprada(2)), voz.Pedidos.First(p => p.Texto == "Por apenas um.").Referencia);
    }

    [Theory]
    [InlineData(0, 2, 1)] // a 2ª semente da principal sussurra: fica ela, sem gastar a reserva
    [InlineData(1, 4, 3)] // a principal vibra nas duas: tenta a reserva e fica a melhor dela
    public async Task Fala_que_devia_sussurrar_e_vibra_ganha_outra_semente_e_depois_a_referencia_com_mais_ar(int caso, int pedidos, int escolhida)
    {
        byte[][] geradas = caso == 0 ? [Vibrando(1), Soprada(2)] : [Vibrando(1), Vibrando(2), Vibrando(3), Soprada(4)];
        var voz = new VozEmFila(geradas);
        var dublador = DubladorComImpressao(voz, new ImpressaoMelodia(), sementes: 2);
        Dublador.Referencia principal = new(Wav(1), "Amostra."), reserva = new(Wav(2), "Amostra.");

        var wav = await dublador.FalarSussurradaAsync(
            "Um por um.", "pt", new Dublador.Sussurradas(principal, reserva, null), "whisper", null, CancellationToken.None);

        Assert.Equal(pedidos, voz.Pedidos.Count);
        Assert.Equal(VozGerada.Amostras(VozGerada.Aparar(geradas[escolhida])).Amostras, VozGerada.Amostras(wav).Amostras);
        Assert.All(voz.Pedidos.Take(2), p => Assert.Equal(principal.Wav, p.Referencia));
        Assert.All(voz.Pedidos.Skip(2), p => Assert.Equal(reserva.Wav, p.Referencia));
    }

    private static byte[] Vibrando(int semente) =>
        VozGerada.Escrever([.. Enumerable.Range(0, 24000).Select(i => (short)(6000 * Math.Sin(2 * Math.PI * (120 + (10 * semente)) * i / 24000)))], 24000);

    private static byte[] Soprada(int semente)
    {
        var acaso = new Random(semente);
        return VozGerada.Escrever([.. Enumerable.Range(0, 24000).Select(_ => (short)acaso.Next(-4000, 4000))], 24000);
    }

    private sealed class VozEmFila(byte[][] falas) : IVozDublagem
    {
        public List<PedidoVoz> Pedidos { get; } = [];

        public string Identificador => "fila";

        public Task<byte[]> FalarAsync(PedidoVoz pedido, CancellationToken cancellationToken)
        {
            Pedidos.Add(pedido);
            return Task.FromResult(falas[Pedidos.Count - 1]);
        }
    }

    private sealed class TimbreAnotado(byte[] saida) : IConversorTimbre
    {
        public byte[]? Referencia { get; private set; }

        public Task<byte[]> ConverterTimbreAsync(byte[] voz, byte[] referencia, double forca, CancellationToken cancellationToken)
        {
            Referencia = referencia;
            return Task.FromResult(saida);
        }
    }

    private sealed class ImpressaoMelodia : IImpressaoVoz
    {
        public Task<ImpressaoVoz> ImpressaoAsync(byte[] wav, CancellationToken cancellationToken) =>
            Task.FromResult(new ImpressaoVoz([1, 0], null)
            {
                FaixaTom = Math.Round(TrilhaVoz.Duracao(wav), 1) switch { 2.1 => 9, 2.2 => 5, _ => 2 },
            });
    }

    [Theory]
    [InlineData(false, 2.0)] // pelo timbre (empate): a 1ª
    [InlineData(true, 2.1)] // pela melodia: a de faixa de tom mais perto da do ator (8 st)
    public async Task Com_melodia_do_ator_fica_a_semente_de_faixa_de_tom_mais_perto(bool melodia, double duracao)
    {
        var dublador = DubladorComImpressao(new VozPorSemente(), new ImpressaoMelodia(), sementes: 3, melodia);

        var wav = await dublador.FalarMelhorTimbreAsync("Olá, pessoal.", "pt", new Dublador.Referencia(Wav(1), "Amostra."), null,
            CancellationToken.None, faixaAtor: 8);

        Assert.Equal(duracao, TrilhaVoz.Duracao(wav), 1);
    }

    [Fact]
    public async Task Fala_clonada_e_gerada_com_varias_sementes_e_fica_a_de_timbre_mais_perto_da_amostra()
    {
        var voz = new VozPorSemente();
        var impressao = new ImpressaoPorDuracao();
        var dublador = DubladorComImpressao(voz, impressao, sementes: 3);
        var amostra = new Dublador.Referencia(Wav(1), "Amostra.");

        var wav = await dublador.FalarMelhorTimbreAsync("Olá, pessoal.", "pt", amostra, null, CancellationToken.None);
        await dublador.FalarMelhorTimbreAsync("Tchau.", "pt", amostra, null, CancellationToken.None);

        Assert.Equal(2.2, TrilhaVoz.Duracao(wav), 1); // a da semente 2
        Assert.Equal([null, 1, 2, null, 1, 2], voz.Pedidos.Select(p => p.Semente)); // a 1ª com a semente padrão do serviço
        Assert.Equal(7, impressao.Pedidos); // a amostra uma vez só (guardada) e as 6 falas

        // De novo (a tentativa seguinte da avaliação, outro Dublador): sai a semente vencedora guardada, sem gerar nem
        // medir as outras.
        var outro = DubladorComImpressao(voz, impressao, sementes: 3);
        var deNovo = await outro.FalarMelhorTimbreAsync("Olá, pessoal.", "pt", amostra, null, CancellationToken.None);
        Assert.Equal(2.2, TrilhaVoz.Duracao(deNovo), 1);
        Assert.Equal(6, voz.Pedidos.Count); // tudo do cache
        Assert.Equal(7, impressao.Pedidos);
    }

    /// <summary>Voz de 1 s que some em <paramref name="queda"/> segundos (queda reta em dB, 60 dB).</summary>
    private static byte[] VozQueSome(double queda) => VozGerada.Escrever(
        [.. Enumerable.Range(0, (int)(24000 * (1 + queda))).Select(i =>
            (short)(8000 * Math.Pow(10, -3 * Math.Max(0, (i / 24000.0) - 1) / Math.Max(1e-6, queda)) * Math.Sin(2 * Math.PI * 150 * i / 24000)))], 24000);

    private sealed class ImpressaoEmFila(float[] semelhancas) : IImpressaoVoz
    {
        private int _n;

        // A 1ª voz vem antes da amostra do personagem (FalarMelhorTimbreAsync mede a amostra primeiro).
        public Task<ImpressaoVoz> ImpressaoAsync(byte[] wav, CancellationToken cancellationToken) =>
            Task.FromResult(new ImpressaoVoz(_n++ == 0 ? [1, 0] : [semelhancas[_n - 2], 0], null));
    }

    [Theory]
    [InlineData(false, 0.65f, 0)] // desligada: a de timbre mais perto, mesmo seca
    [InlineData(true, 0.65f, 1)] // a macia perde 0,05 de timbre: fica ela
    [InlineData(true, 0.5f, 0)] // perde 0,2: não vale
    public async Task Voz_que_acaba_de_golpe_da_lugar_a_semente_de_fim_macio_com_timbre_perto(bool evitar, float timbreDaMacia, int escolhida)
    {
        byte[][] geradas = [VozQueSome(0.02), VozQueSome(0.3)];
        var dublador = DubladorComImpressao(new VozEmFila(geradas), new ImpressaoEmFila([0.7f, timbreDaMacia]), sementes: 2, evitarFimSeco: evitar);

        var wav = await dublador.FalarMelhorTimbreAsync("Olá.", "pt", new Dublador.Referencia(Wav(1), "Amostra."), null, CancellationToken.None);

        Assert.Equal(TrilhaVoz.Duracao(VozGerada.Aparar(geradas[escolhida])), TrilhaVoz.Duracao(wav), 3);
    }

    [Fact]
    public void Queda_final_mede_o_fim_da_voz_e_e_nula_na_fala_colada()
    {
        double? Queda(double s, bool isolada = true) => VozGerada.QuedaFinal(VozGerada.Amostras(VozQueSome(s)).Amostras, 24000, isolada);

        Assert.InRange(Queda(0)!.Value, 0, 15);
        Assert.InRange(Queda(0.3)!.Value, 60, 80); // 14 dB a 200 dB/s = 70 ms
        Assert.Null(Queda(0, isolada: false)); // a voz vai até o fim do trecho sem cair
        Assert.Null(VozGerada.QuedaFinal(new short[24000], 24000, isolada: true));
    }

    [Fact]
    public async Task Com_uma_semente_ou_sem_referencia_gera_a_fala_uma_vez_so()
    {
        var voz = new VozPorSemente();
        var impressao = new ImpressaoPorDuracao();

        await DubladorComImpressao(voz, impressao, sementes: 1)
            .FalarMelhorTimbreAsync("Olá.", "pt", new Dublador.Referencia(Wav(1), "Amostra."), null, CancellationToken.None);
        await DubladorComImpressao(voz, impressao, sementes: 4).FalarMelhorTimbreAsync("Olá.", "pt", null, "male", CancellationToken.None);

        Assert.Equal(2, voz.Pedidos.Count);
        Assert.Equal(0, impressao.Pedidos);
    }

    [Fact]
    public void Semelhanca_e_o_produto_escalar_e_zero_com_tamanhos_diferentes()
    {
        Assert.Equal(0.6, Dublador.Semelhanca([1, 0], [0.6f, 0.8f]), 6);
        Assert.Equal(0.0, Dublador.Semelhanca([1, 0], [1, 0, 0]));
    }

    [Fact]
    public async Task Loop_na_traducao_e_traduzido_de_novo_e_o_atraso_nao_passa_do_maximo()
    {
        var (dublador, _, _) = Criar();
        const string loop = "Vamos tentar de novo. Vamos tentar de novo. Vamos tentar de novo. Vamos tentar de novo.";

        var r = await dublador.DublarAsync(
            Pedido(F(1, 3, "Let's try again.", loop), F(3.2, 5, "Okay, it works now.", "Certo, agora funciona.")), null, CancellationToken.None);

        Assert.Equal(RevisaoTraducao.Repeticao, r.Falas[0].Revisao);
        Assert.Equal("[en>pt] Let's try again.", r.Falas[0].Texto);
        Assert.All(r.Falas, f => Assert.InRange(f.Atraso, -0.2, 0.5));
    }

    [Fact]
    public async Task Fala_que_nao_cabe_e_encurtada_mantendo_os_termos_e_acelerada_no_resto()
    {
        // 90 caracteres = 6 s naturais para a boca de ~2,9 s: excesso de 6 / (2,9 × 1,3) ≈ 1,6 (só encurta o que não cabe nem a 1,3×).
        const string longa = "Abra o arquivo settings.json e escolha o modelo Claude Sonnet para usar no servidor MCP agora.";
        var adaptador = new FakeAdaptador(_ => "Abra o settings.json e use o Claude Sonnet no MCP.");
        var (dublador, voz, ffmpeg) = Criar(adaptador);

        var r = await dublador.DublarAsync(
            Pedido(F(1, 3.8, "Open the settings.json file and pick Claude Sonnet for the MCP server now.", longa),
                F(4, 6, "Done.", "Pronto.")),
            null, CancellationToken.None);

        var pedido = Assert.Single(adaptador.Pedidos);
        Assert.InRange(pedido.MaximoCaracteres, 50, 60);
        Assert.True(r.Falas[0].Encurtada);
        Assert.Equal("Abra o settings.json e use o Claude Sonnet no MCP.", r.Falas[0].Texto);
        Assert.True(r.Falas[0].Fim <= 4.5 + 1e-9);
        // O ritmo muda no ffmpeg (atempo), não pedindo a duração ao modelo de voz.
        Assert.Contains(ffmpeg.Chamadas, c => c.Argumentos.Any(a => a.StartsWith("atempo=", StringComparison.Ordinal)));
        Assert.All(voz.Pedidos, p => Assert.Null(p.Duracao));
    }

    [Fact]
    public async Task Versao_curta_recusada_e_pedida_de_novo_dizendo_o_que_foi_recusado()
    {
        // Malcolm, 2:06: "Posso te retornar depois, sabia?" (muleta nova) era recusada e a completa saía cortada no fim.
        const string longa = "Abra o arquivo settings.json e escolha o modelo Claude Sonnet para usar no servidor MCP agora.";
        var adaptador = new FakeAdaptador(p => p.Recusada is null
            ? "Abra o settings.json e use o Claude Sonnet no MCP, sabia?"
            : "Abra o settings.json e use o Claude Sonnet no MCP.");
        var (dublador, _, _) = Criar(adaptador);

        var r = await dublador.DublarAsync(
            Pedido(F(1, 3.8, "Open the settings.json file and pick Claude Sonnet for the MCP server now.", longa),
                F(4, 6, "Done.", "Pronto.")),
            null, CancellationToken.None);

        Assert.Equal(2, adaptador.Pedidos.Count);
        Assert.Equal("Abra o settings.json e use o Claude Sonnet no MCP, sabia?", adaptador.Pedidos[1].Recusada);
        Assert.Equal("Abra o settings.json e use o Claude Sonnet no MCP.", r.Falas[0].Texto);
    }

    [Fact]
    public async Task Versao_curta_que_muda_o_sentido_e_recusada_e_pedida_de_novo()
    {
        // Malcolm, 0:16: "What are you looking at?" / "Que que você tá olhando?" virou "O que você vê?" (outro verbo). As
        // regras sem modelo aceitavam; agora o adaptador confere o sentido, a lib recusa e pede de novo.
        const string longa = "Abra o arquivo settings.json e escolha o modelo Claude Sonnet para usar no servidor MCP agora.";
        const string trocada = "Feche o settings.json e use o Claude Sonnet no MCP.";
        const string boa = "Abra o settings.json e use o Claude Sonnet no MCP.";
        var adaptador = new FakeAdaptador(p => p.Recusada is null ? trocada : boa, sentido: p => p.Curta != trocada);
        var (dublador, _, _) = Criar(adaptador);

        var r = await dublador.DublarAsync(
            Pedido(F(1, 3.8, "Open the settings.json file and pick Claude Sonnet for the MCP server now.", longa),
                F(4, 6, "Done.", "Pronto.")),
            null, CancellationToken.None);

        Assert.Equal(2, adaptador.Pedidos.Count);
        Assert.Equal(trocada, adaptador.Pedidos[1].Recusada);
        Assert.Equal([trocada, boa], adaptador.Conferidas.Select(c => c.Curta));
        Assert.Equal("Open the settings.json file and pick Claude Sonnet for the MCP server now.", adaptador.Conferidas[0].Original);
        Assert.Equal(boa, r.Falas[0].Texto);
        Assert.True(r.Falas[0].Encurtada);
    }

    [Fact]
    public async Task Versao_curta_recusada_duas_vezes_pelo_sentido_fica_a_completa()
    {
        const string longa = "Abra o arquivo settings.json e escolha o modelo Claude Sonnet para usar no servidor MCP agora.";
        var adaptador = new FakeAdaptador(_ => "Feche o settings.json e use o Claude Sonnet no MCP.", sentido: _ => false);
        var (dublador, _, _) = Criar(adaptador);

        var r = await dublador.DublarAsync(
            Pedido(F(1, 3.8, "Open the settings.json file and pick Claude Sonnet for the MCP server now.", longa),
                F(4, 6, "Done.", "Pronto.")),
            null, CancellationToken.None);

        Assert.Equal(2, adaptador.Pedidos.Count);
        Assert.False(r.Falas[0].Encurtada);
    }

    [Fact]
    public async Task Fala_curta_para_a_boca_e_reescrita_mais_longa_com_o_mesmo_sentido()
    {
        // 13 caracteres = 0,87 s naturais para ~4 s de boca: mesmo 25% mais lenta, a fala acabaria 2,8 s antes da boca.
        var adaptador = new FakeAdaptador(
            p => p.Traducao, alongar: p => p.Traducao == "Vamos embora." ? "Então vamos embora agora." : p.Traducao);
        var (dublador, _, _) = Criar(adaptador);

        var r = await dublador.DublarAsync(
            Pedido(F(1, 5, "Let us go now.", "Vamos embora."), F(6, 8, "Done.", "Pronto.")), null, CancellationToken.None);

        var pedido = adaptador.Alongamentos[0];
        Assert.Equal("Vamos embora.", pedido.Traducao);
        Assert.Equal(1, pedido.MinimoPalavrasNovas); // 2 palavras, o dobro no máximo: ~2 a mais
        Assert.Equal(3, pedido.MaximoPalavrasNovas);
        Assert.True(r.Falas[0].Alongada);
        Assert.Equal("Então vamos embora agora.", r.Falas[0].Texto);
        Assert.False(r.Falas[1].Alongada); // o modelo devolveu "Pronto." igual: não é mais longa, fica a original
    }

    [Fact]
    public async Task Versao_longa_recusada_e_pedida_de_novo_com_uma_palavra_nova_a_menos()
    {
        // Malcolm, 0:36: pedindo 4 a 6 palavras, "…e tirar esse bebê, então." (muleta) era recusada e a voz acabava 1,3 s
        // antes da boca da mãe; com 3 a 5 o modelo deu "…e tirar esse bebê daqui.".
        const string texto = "Você vai colocar a mão dentro da mamãe e tirar esse bebê.";
        var adaptador = new FakeAdaptador(
            p => p.Traducao,
            alongar: p => p.Traducao != texto ? p.Traducao
                : p.MinimoPalavrasNovas >= 4 ? "Você vai mesmo colocar a sua mão dentro da mamãe e tirar esse bebê, então."
                : "Você vai mesmo colocar a mão dentro da mamãe e tirar esse bebê daqui.");
        var (dublador, _, _) = Criar(adaptador);

        var r = await dublador.DublarAsync(
            Pedido(F(1, 6.6, "You're going to put your hands inside of mommy and take out this baby.", texto), F(7.5, 9, "Done.", "Pronto.")),
            null, CancellationToken.None);

        var pedidos = adaptador.Alongamentos.Where(p => p.Traducao == texto).ToList();
        Assert.Equal(2, pedidos.Count);
        Assert.Equal(4, pedidos[0].MinimoPalavrasNovas);
        Assert.Equal(3, pedidos[1].MinimoPalavrasNovas);
        Assert.True(r.Falas[0].Alongada);
        Assert.Equal("Você vai mesmo colocar a mão dentro da mamãe e tirar esse bebê daqui.", r.Falas[0].Texto);
    }

    [Theory]
    [InlineData("Vamos embora.", "Então vamos embora agora.", true)]
    [InlineData("É isso.", "É isso mesmo.", true)]
    [InlineData("Estou feliz.", "Estou feliz, mesmo.", true)]
    [InlineData("Vamos embora.", "Vamos.", false)] // mais curta
    [InlineData("Vamos embora.", "Vamos embora daqui agora mesmo, por favor, vamos.", false)] // palavras demais
    [InlineData("Vamos embora.", "Então vamos embora, embora.", false)] // repetiu para encher o tempo
    [InlineData("Vamos embora.", "Vamos emb. agora, tá?", false)] // abreviou
    [InlineData("Eu não vou organizar a festa,", "Eu não vou conseguir organizar a festa, sinto muito,", false)] // sentido novo
    [InlineData("Já tenho.", "Já consegui, viu.", false)] // trocou a palavra de conteúdo
    [InlineData("Isso é", "Isso é mesmo.", false)] // o pedaço de frase virou frase inteira
    [InlineData("Vamos embora.", "Vamos embora agora. (14)", false)] // contagem de caracteres no fim
    [InlineData("Eles querem vir?", "Eles realmente querem vir, né?", false)] // muletas que o usuário ouviu como estranhas
    [InlineData("Tudo em mim é diferente.", "Tudo em mim é bem diferente, viu.", false)]
    [InlineData("Isso é para exibir?", "Isso é para exibir, não é mesmo?", false)] // pergunta de confirmação nova no fim
    [InlineData("Nunca quero me expor.", "Nunca quero me expor assim, sabe?", false)]
    [InlineData("Estou feliz.", "Eu estou feliz, sim.", false)]
    [InlineData("Eles querem vir?", "Será que eles querem vir, então?", false)]
    [InlineData("Eles querem vir?", "Será que eles querem vir?", true)]
    [InlineData("Que já sumiu, aliás.", "Que já se sumiu, aliás.", false)] // Superman, 4:41
    [InlineData("Ele se foi.", "Ele já se foi.", true)]
    [InlineData("Né, você viu?", "Né, você viu isso aí?", false)] // "aí" novo; "né" e "viu" já estavam
    public void Versao_longa_so_entra_com_o_mesmo_sentido(string completa, string longa, bool aceita) =>
        Assert.Equal(aceita, Dublador.AceitarLonga("So let us go now.", completa, longa, 3));

    [Fact]
    public void Contagem_de_caracteres_que_o_modelo_poe_no_fim_e_tirada()
    {
        Assert.Equal("Agradeço a chance.", Transcritor.Traducao.AdaptadorDublagemOllama.SemContagem("Agradeço a chance. (71)"));
        Assert.Equal("Tenho 3 filhos.", Transcritor.Traducao.AdaptadorDublagemOllama.SemContagem("Tenho 3 filhos."));
        Assert.Equal("Precisamos nos livrar de tudo.", Transcritor.Traducao.AdaptadorDublagemOllama.SemContagem("Precisamos nos livrar de tudo. (67 characters)"));
        Assert.False(Dublador.AceitarCurta("I have it.", "Eu já tenho isso aqui.", "Já tenho. (9)"));
        Assert.False(Dublador.AceitarCurta("You want to know how I did it?", "Você quer saber como eu fiz isso?", "Como fiz?", 18)); // curta demais
        Assert.True(Dublador.AceitarCurta("You want to know how I did it?", "Você quer saber como eu fiz isso?", "Quer saber como fiz?", 22));
        Assert.False(Dublador.AceitarCurta( // muleta nova
            "You know, I can call back later.", "Sabe, eu posso te retornar mais tarde.", "Posso te retornar depois, sabia?"));
    }

    [Fact]
    public async Task Sem_adaptador_que_alongue_a_fala_curta_fica_como_esta()
    {
        // O adaptador que só encurta (AlongarAsync padrão da interface) devolve a mesma tradução: nada muda.
        var (dublador, _, _) = Criar(new SoEncurta());

        var r = await dublador.DublarAsync(
            Pedido(F(1, 5, "Let us go now.", "Vamos embora.")), null, CancellationToken.None);

        Assert.False(r.Falas[0].Alongada);
        Assert.Equal("Vamos embora.", r.Falas[0].Texto);
    }

    private sealed class SoEncurta : IAdaptadorDublagem
    {
        public string Identificador => "so-encurta";

        public Task<string> EncurtarAsync(PedidoEncurtar pedido, CancellationToken cancellationToken) => Task.FromResult(pedido.Traducao);

        public Task<IReadOnlyList<string>?> DividirAsync(PedidoDividir pedido, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<string>?>(null);
    }

    [Fact]
    public async Task Traducao_passa_para_o_jeito_falado_por_cena()
    {
        // Malcolm, 2:39: "Olá, Dewey." / "Olá, Kelly." / "Como está a escola?" (a profissional: "Oi, e aí?", "E aí, Kelly?",
        // "E a escola?"). A 3ª volta com muleta nova e fica como estava; a fala de 10 s depois é outra cena.
        var adaptador = new FakeAdaptador(p => p.Traducao, falar: p => p.Traducoes.Count == 3
            ? ["Oi, Dewey.", "Oi, Kelly.", "E a escola, né?"]
            : ["Tá pronto."]);
        var (dublador, _, _) = Criar(adaptador);

        var r = await dublador.DublarAsync(
            Pedido(F(1, 2, "Hey, Dewey.", "Olá, Dewey."), F(2.2, 3, "Hi, Kelly.", "Olá, Kelly."), F(3.2, 4.2, "How's school?", "Como está a escola?"),
                F(14, 15, "Done.", "Está pronto.")),
            null,
            CancellationToken.None);

        Assert.Equal(["Oi, Dewey.", "Oi, Kelly.", "Como está a escola?", "Tá pronto."], r.Falas.Select(f => f.Texto));
        Assert.Equal(2, adaptador.Falados.Count);
        Assert.Equal(["Hey, Dewey.", "Hi, Kelly.", "How's school?"], adaptador.Falados[0].Originais);
    }

    /// <summary>Intenção falsa: sarcasmo para as falas em <paramref name="sarcasticas"/>, literal para as outras.</summary>
    private sealed class FakeIntencao(bool ativo, params string[] sarcasticas) : IAnalisadorIntencao, IDescarregavel
    {
        public List<PedidoIntencao> Pedidos { get; } = [];

        public int Descargas { get; private set; }

        public string Identificador => "fake-intencao";

        public bool Ativo => ativo;

        public Task<IntencaoTexto> AnalisarAsync(PedidoIntencao pedido, CancellationToken cancellationToken)
        {
            Pedidos.Add(pedido);
            var sarcastica = sarcasticas.Contains(pedido.Conversa[pedido.Indice].Texto);
            var chance = sarcastica ? 0.8 : 0.1;
            return Task.FromResult(new IntencaoTexto(
                sarcastica ? IntencaoPragmatica.Sarcasmo : IntencaoPragmatica.Literal, chance,
                new Dictionary<IntencaoPragmatica, double> { [IntencaoPragmatica.Literal] = 1 - chance, [IntencaoPragmatica.Sarcasmo] = chance },
                NivelConfianca.Alta));
        }

        public Task DescarregarAsync(CancellationToken cancellationToken)
        {
            Descargas++;
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task Intencao_ligada_vai_ao_jeito_falado_so_na_fala_nao_literal_e_fica_no_relatorio()
    {
        // 1º pedido (o de sempre) e 2º com a intenção: da 2ª resposta só vale a fala sarcástica.
        var adaptador = new FakeAdaptador(p => p.Traducao, falar: p => p.Intencoes is null
            ? [.. p.Traducoes.Select(t => t.Replace("está", "tá", StringComparison.Ordinal))]
            : ["Ah, tá ótimo.", "O jantar tá prontinho."]);
        var intencao = new FakeIntencao(true, "Oh, great.");
        var (dublador, _, _) = Criar(adaptador, intencao: intencao);

        var r = await dublador.DublarAsync(
            Pedido(F(1, 2, "Oh, great.", "Oh, ótimo."), F(2.2, 3, "Dinner is ready.", "O jantar está pronto."), F(20, 21, "Done.", "Está pronto.")),
            null,
            CancellationToken.None);

        Assert.Equal(3, intencao.Pedidos.Count);
        Assert.Equal(["Oh, great.", "Dinner is ready."], intencao.Pedidos[0].Conversa.Select(f => f.Texto)); // a fala de 20 s fica fora dos 15 s
        Assert.Equal(1, intencao.Descargas);
        Assert.Equal(3, adaptador.Falados.Count);
        Assert.Null(adaptador.Falados[0].Intencoes);
        Assert.Equal(IntencaoPragmatica.Sarcasmo, adaptador.Falados[1].Intencoes![0]!.Tipo);
        Assert.Null(adaptador.Falados[1].Intencoes![1]);
        Assert.Null(adaptador.Falados[2].Intencoes); // cena sem fala não literal: só o pedido de sempre
        Assert.Equal(["Ah, tá ótimo.", "O jantar tá pronto."], r.Falas.Take(2).Select(f => f.Texto)); // a literal fica como no 1º pedido
        Assert.Equal([new PedidoConferirSentido("Oh, great.", "Ah, tá ótimo.")], adaptador.Sentidos.Select(s => new PedidoConferirSentido(s.Original, s.Texto)));
        Assert.Equal([IntencaoPragmatica.Sarcasmo, IntencaoPragmatica.Literal, IntencaoPragmatica.Literal], r.Falas.Select(f => f.Intencao));
        Assert.Equal(0.8, r.Falas[0].ChanceNaoLiteral);
    }

    private sealed record PedidoConferirSentido(string Original, string Texto);

    [Fact]
    public async Task Fala_com_intencao_que_o_juiz_recusa_fica_com_a_versao_de_sempre()
    {
        var adaptador = new FakeAdaptador(p => p.Traducao, falar: p => p.Intencoes is null ? ["Ah, ótimo."] : ["Que beleza de desgraça."], sentidoDublado: _ => false);
        var (dublador, _, _) = Criar(adaptador, intencao: new FakeIntencao(true, "Oh, great."));

        var r = await dublador.DublarAsync(Pedido(F(1, 2, "Oh, great.", "Oh, ótimo.")), null, CancellationToken.None);

        Assert.Equal("Ah, ótimo.", r.Falas.Single().Texto);
    }

    [Fact]
    public async Task Intencao_desligada_nao_e_pedida()
    {
        var adaptador = new FakeAdaptador(p => p.Traducao, falar: p => p.Traducoes);
        var intencao = new FakeIntencao(false, "Oh, great.");
        var (dublador, _, _) = Criar(adaptador, intencao: intencao);

        var r = await dublador.DublarAsync(Pedido(F(1, 2, "Oh, great.", "Oh, ótimo.")), null, CancellationToken.None);

        Assert.Empty(intencao.Pedidos);
        Assert.Null(adaptador.Falados.Single().Intencoes);
        Assert.Null(r.Falas.Single().Intencao);
    }

    [Theory]
    [InlineData("Olá, Dewey.", "Oi, Dewey.", true)]
    [InlineData("Eu jamais faria isso.", "Eu jamais.", false)] // curta demais para a boca
    [InlineData("E alguém realmente pediu para ter mais disso.", "E alguém pediu mais disso.", false)]
    [InlineData("Ah, sim.", "Ah, é mesmo, né.", false)] // muleta nova
    [InlineData("Ah, sim.", "Ah, sim.", false)] // não mudou
    [InlineData("São 200 velas.", "São 300 velas.", false)] // número novo
    [InlineData("Pai, você é uma ferramenta.", "Pai, você é mó ferramenta. (ironia)", false)] // nota do modelo
    [InlineData("Obrigado(a) pela ajuda.", "Valeu(a) pela ajuda.", true)] // o "(a)" do gênero pode
    public void Fala_no_jeito_falado_so_entra_com_o_mesmo_tamanho_e_sem_muleta(string traducao, string falada, bool aceita) =>
        Assert.Equal(aceita, Dublador.AceitarFalada("Original line.", traducao, falada));

    [Theory]
    [InlineData("Mas você não pode recusar tocar para a realeza.", "Mas você não pode recusar tocar pra a realeza.", "Mas você não pode recusar tocar pra realeza.")]
    [InlineData("Vou para o mercado e para os amigos.", "Vou pra o mercado e pra os amigos.", "Vou pro mercado e pros amigos.")]
    [InlineData("Apenas", "Só.", "Só")] // pedaço de frase continua pedaço
    [InlineData("nunca tive muita fé.", "Nunca tive muita fé.", "nunca tive muita fé.")]
    [InlineData("O que você está fazendo?", "Que que você tá fazendo?", "O que você tá fazendo?")]
    [InlineData("Ei, o que houve aqui?", "Ei, que que houve aqui?", "Ei, o que houve aqui?")]
    [InlineData("O que é isso?", "O que que é isso?", "O que que é isso?")] // "o que que" fica
    public void Fala_no_jeito_falado_e_acertada(string traducao, string falada, string esperado) =>
        Assert.Equal(esperado, Dublador.AjustarFalada(traducao, falada));

    [Fact]
    public void Cenas_cortam_na_pausa_longa_e_a_cada_12_falas()
    {
        var unidades = Enumerable.Range(0, 14).Select(i => new Dublador.Unidade([i], i, i + 0.8, "a", "a", null)).ToList();
        unidades.Add(new Dublador.Unidade([14], 30, 31, "b", "b", null));

        Assert.Equal([12, 2, 1], Dublador.Cenas(unidades).Select(c => c.Count));
    }

    [Theory]
    [InlineData(1.6, 1.05, true)] // a completa seria cortada (passa de 1,3×); a curta cabe quase no ritmo natural
    [InlineData(1.25, 0.6, false)] // a curta saiu curta demais: melhor acelerar a completa 1,25× do que arrastar a curta
    [InlineData(1.2, 1.18, false)] // quase iguais: fica a completa, que diz tudo
    [InlineData(1.25, 1.0, false)] // a completa cabe a 1,25×: não tira palavra (antes ficava a curta)
    [InlineData(0.6, 0.9, true)] // a alongada chega mais perto da boca
    public void Encurtada_so_quando_a_completa_nao_cabe_nem_no_limite(double completa, double curta, bool usarCurta) =>
        Assert.Equal(usarCurta, Dublador.UsarCurta(completa, curta, new OpcoesDublagem()));

    [Theory]
    [InlineData("Então vai ficar sentado aqui e deixar ele te controlar?", 2.0, 1.9, 8.0, 1.25)] // th_6023: 19 grupos de vogais em 1,9 s
    [InlineData("Então vai ficar sentado aqui e deixar ele te controlar?", 1.5, 2.5, 8.0, 1.58)] // cabe sem acelerar: o ritmo é o natural
    [InlineData("Bem ali.", 0.5, 1.0, 8.0, 0.75)]
    [InlineData("Bem ali.", 0.6, 1.0, null, 0)] // sem limite
    public void Excesso_de_silabas_e_medido_no_tempo_depois_do_encaixe(string texto, double duracao, double tempo, double? maximas, double esperado) =>
        Assert.Equal(esperado, Dublador.ExcessoDeSilabas(texto, duracao, tempo, maximas), 2);

    [Fact]
    public void Fala_rapida_com_tempo_sobrando_e_desacelerada_em_vez_de_encurtada() =>
        Assert.True(Dublador.ExcessoDeSilabas("Posso te entregar mais rápido que os outros.", 1.74, 2.75, 8, 0.9) < 1);

    [Fact]
    public async Task Fala_que_cabe_acelerando_mas_sairia_atropelada_e_encurtada()
    {
        // A voz falsa fala 15 caracteres/s: 28 caracteres = 1,87 s, que cabem nos ~2 s da boca sem acelerar; 9 sílabas em
        // 1,87 s = 4,8/s passam do limite do teste (4/s; o padrão é 8, mas a voz falsa é lenta para o texto).
        const string longa = "Alguém tem que fazer alguma.";
        var adaptador = new FakeAdaptador(_ => "Alguém precisa agir.");
        var (dublador, _, _) = Criar(adaptador, ajustar: o => o.SilabasPorSegundoMaximas = 4);

        var r = await dublador.DublarAsync(Pedido(F(1, 2.5, "Somebody has to do something.", longa), F(4, 6, "Done.", "Pronto.")), null, CancellationToken.None);

        Assert.Single(adaptador.Pedidos, p => p.Traducao == longa);
        Assert.True(r.Falas[0].Encurtada);
        Assert.Equal("Alguém precisa agir.", r.Falas[0].Texto);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Curta_recusada_por_ser_curta_demais_e_pedida_de_novo_com_o_minimo(bool comMinimo)
    {
        const string longa = "Alguém tem que fazer alguma.";
        var adaptador = new FakeAdaptador(p => p.Recusada is null ? "Agir." : "Alguém precisa agir.");
        var (dublador, _, _) = Criar(adaptador, ajustar: o => (o.SilabasPorSegundoMaximas, o.CurtaComMinimo) = (4, comMinimo));

        await dublador.DublarAsync(Pedido(F(1, 2.5, "Somebody has to do something.", longa), F(4, 6, "Done.", "Pronto.")), null, CancellationToken.None);

        var pedidos = adaptador.Pedidos.Where(p => p.Traducao == longa).ToList();
        Assert.Equal(2, pedidos.Count);
        Assert.Equal("Agir.", pedidos[1].Recusada);
        if (comMinimo)
        {
            Assert.Equal((int)Math.Ceiling(Dublador.CurtaMinima * pedidos[1].MaximoCaracteres), pedidos[1].MinimoCaracteres);
        }
        else
        {
            Assert.Null(pedidos[1].MinimoCaracteres);
        }
    }

    [Theory]
    [InlineData(4.0, 5.0, true, "Alguém precisa agir.")] // a de maior nota
    [InlineData(5.0, 4.0, true, "Alguém devia agir já.")]
    [InlineData(4.0, 5.0, false, "Alguém devia agir já.")] // a melhor perdeu o sentido: vale a seguinte
    [InlineData(2.0, 2.9, true, null)] // nenhuma chega à nota mínima: fica a completa
    public async Task Pelo_contexto_fica_a_curta_de_maior_nota_que_mantem_o_sentido(double notaDeSempre, double notaOutra, bool sentidoOutra, string? esperada)
    {
        const string longa = "Alguém tem que fazer alguma.";
        const string deSempre = "Alguém devia agir já.";
        const string outra = "Alguém precisa agir.";
        var adaptador = new FakeAdaptador(_ => deSempre, sentido: p => p.Curta != outra || sentidoOutra)
        {
            Opcoes = _ => [outra, "Vc tem que agir já.", deSempre],
            Nota = p => p.Curta == outra ? notaOutra : p.Curta == deSempre ? notaDeSempre : 5,
        };
        Dublador.Unidade Un(string original, string texto) => new([0], 0, 1, original, texto, null);
        var tentativas = new List<string>();

        var curta = await Dublador.EscolherCurtaAsync(
            adaptador, [Un("Go.", "Vai."), Un("Somebody has to do something.", longa), Un("Done.", "Pronto.")], 1, 22, "en", "pt", 3.0,
            tentativas, CancellationToken.None);

        Assert.Equal(esperada, curta);
        Assert.Contains("Vc tem que agir já. → regras", tentativas);
        var pedido = Assert.Single(adaptador.PedidosOpcoes);
        Assert.Equal([new FalaVizinha("Go.", "Vai.")], pedido.Antes);
        Assert.Equal([new FalaVizinha("Done.", "Pronto.")], pedido.Depois);
    }

    [Theory]
    [InlineData(0.98, "Vai desmembrar e arrastar o urso?")] // Derry, 0:07: pede outra dizendo o que faltou
    [InlineData(0.5, "Vai mesmo arrastar um urso sozinho?")] // o modelo não confirma: fica a curta
    [InlineData(null, "Vai mesmo arrastar um urso sozinho?")] // não conferiu
    public async Task Curta_que_perde_uma_ideia_da_fala_e_pedida_de_novo_com_o_que_faltou(double? chance, string esperada)
    {
        const string completa = "Vai desmembrar e arrastar um urso de volta sozinho?";
        const string semAcao = "Vai mesmo arrastar um urso sozinho?";
        var adaptador = new FakeAdaptador(p => p.Perdidas is null ? semAcao : "Vai desmembrar e arrastar o urso?")
        {
            Nota = _ => 4,
            Perdeu = p => p.Curta == semAcao ? chance : 0,
        };
        Dublador.Unidade un = new([0], 0, 1, "You gonna butcher and haul a bear back all by yourself?", completa, null);

        var curta = await Dublador.EscolherCurtaAsync(adaptador, [un], 0, 40, "en", "pt", 3.0, [], CancellationToken.None);

        Assert.Equal(esperada, curta);
        if (chance is 0.98)
        {
            Assert.Equal(semAcao, adaptador.Pedidos[1].Recusada);
            Assert.Equal(["desmembrar", "volta"], adaptador.Pedidos[1].Perdidas);
        }
    }

    [Fact]
    public async Task Curta_que_perde_uma_ideia_nas_duas_vezes_deixa_a_completa()
    {
        var adaptador = new FakeAdaptador(_ => "Vai mesmo arrastar um urso sozinho?") { Nota = _ => 4, Perdeu = _ => 1 };
        Dublador.Unidade un = new([0], 0, 1, "You gonna butcher and haul a bear back all by yourself?", "Vai desmembrar e arrastar um urso de volta sozinho?", null);

        Assert.Null(await Dublador.EscolherCurtaAsync(adaptador, [un], 0, 40, "en", "pt", 3.0, [], CancellationToken.None));
        Assert.Equal(2, adaptador.Pedidos.Count);
    }

    [Fact]
    public async Task Reescrita_que_tira_uma_das_palavras_repetidas_e_recusada()
    {
        // Derry, 6:31: "Um por um." virou "Por um." e depois "Por apenas um."
        var adaptador = new FakeAdaptador(p => p.Traducao, sentido: _ => true) { Natural = _ => "Por um.", Preferir = _ => 1, Perdeu = _ => 0.999 };
        var (dublador, _, _) = Criar(adaptador, ajustar: o => o.RevisarNaturalidade = true);
        List<Dublador.Unidade> unidades = [new([0], 0, 1, "One by one.", "Um por um.", null)];

        await dublador.NaturalizarAsync(unidades, "en", "pt", [], CancellationToken.None);

        Assert.Equal("Um por um.", unidades[0].Texto);
    }

    [Theory]
    [InlineData(1.0, true, "Nós dois, então.")] // Derry, 0:16
    [InlineData(0.5, true, "Nós os dois, então.")] // as duas valem o mesmo: fica a atual
    [InlineData(1.0, false, "Nós os dois, então.")] // a reescrita perdeu o sentido
    public async Task Fala_pouco_natural_e_reescrita_se_ganha_da_atual_e_mantem_o_sentido(double preferida, bool sentido, string esperada)
    {
        var adaptador = new FakeAdaptador(p => p.Traducao, sentido: _ => sentido)
        {
            Natural = p => p.Texto == "Nós os dois, então." ? "Nós dois, então." : p.Texto,
            Preferir = _ => preferida,
        };
        var (dublador, _, _) = Criar(adaptador, ajustar: o => o.RevisarNaturalidade = true);
        List<Dublador.Unidade> unidades = [new([0], 0, 1, "Fine.", "Tudo bem.", null), new([1], 2, 3, "The two of us, then.", "Nós os dois, então.", null)];

        await dublador.NaturalizarAsync(unidades, "en", "pt", [], CancellationToken.None);

        Assert.Equal(["Tudo bem.", esperada], unidades.Select(u => u.Texto));
    }

    [Theory]
    [InlineData(true, 0.0, "Mitig, o que eram aquelas coisas?")] // Derry, 4:27
    [InlineData(true, 0.5, "Mitig, que era aquelas coisas?")]
    [InlineData(false, 0.0, "Mitig, que era aquelas coisas?")]
    public async Task Jeito_falado_pior_que_a_traducao_volta_atras(bool ligada, double preferida, string esperada)
    {
        var adaptador = new FakeAdaptador(p => p.Traducao, falar: _ => ["Mitig, que era aquelas coisas?"]) { Preferir = _ => preferida };
        var (dublador, _, _) = Criar(adaptador, ajustar: o => o.RevisarNaturalidade = ligada);

        var r = await dublador.DublarAsync(
            Pedido(F(1, 3.5, "Mitig, what were those things?", "Mitig, o que eram aquelas coisas?")), null, CancellationToken.None);

        Assert.Equal(esperada, string.Join(' ', r.Falas.Select(f => f.Texto)));
    }

    [Theory]
    [InlineData("The two of us, then.", "Nós os dois, então.", "Nós dois, então.", true)]
    [InlineData("I'm a medicine woman No, you're not.", "Sou uma mulher-médica. Não, você não é.", "Sou uma curandeira. Não, você não é.", true)]
    [InlineData("Our village needs meat.", "Nossa aldeia precisa de carne.", "A gente precisa de carne, viu.", false)] // muleta nova
    [InlineData("It's not safe.", "Não é seguro.", "Perigoso demais.", false)] // maior que o original e sem a negação
    [InlineData("Maneese, go home.", "Maneese, vai pra casa.", "Vai pra casa.", false)] // perdeu o nome
    public void Reescrita_natural_passa_pelas_regras(string original, string traducao, string nova, bool aceita) =>
        Assert.Equal(aceita, Dublador.AceitarNatural(original, traducao, nova));

    [Fact]
    public void Chance_da_versao_a_sai_dos_logprobs()
    {
        Assert.Equal(0.75, Transcritor.Traducao.AdaptadorDublagemOllama.LerChanceA(
            new Dictionary<string, double> { ["A"] = Math.Log(0.6), ["B"] = Math.Log(0.2), ["Nenhuma"] = Math.Log(0.2) })!.Value, 6);
        Assert.Null(Transcritor.Traducao.AdaptadorDublagemOllama.LerChanceA(new Dictionary<string, double> { ["x"] = 0 }));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Escolha_pelo_contexto_so_roda_com_a_opcao(bool ligada)
    {
        const string longa = "Alguém tem que fazer alguma.";
        var adaptador = new FakeAdaptador(_ => "Alguém devia agir já.")
        {
            Opcoes = _ => ["Alguém precisa agir."],
            Nota = p => p.Curta == "Alguém precisa agir." ? 5 : 4,
        };
        var (dublador, _, _) = Criar(adaptador, ajustar: o => (o.SilabasPorSegundoMaximas, o.EncurtarPeloContexto) = (4, ligada));

        var r = await dublador.DublarAsync(Pedido(F(1, 2.5, "Somebody has to do something.", longa), F(4, 6, "Done.", "Pronto.")), null, CancellationToken.None);

        Assert.Equal(ligada, adaptador.PedidosOpcoes.Count > 0);
        Assert.Equal(ligada, r.Falas[0].Texto == "Alguém precisa agir.");
    }

    [Fact]
    public async Task Fala_que_cabe_acelerando_sem_limite_de_silabas_fica_a_completa()
    {
        const string longa = "Alguém tem que fazer alguma.";
        var adaptador = new FakeAdaptador(_ => "Alguém precisa agir.");
        var (dublador, _, _) = Criar(adaptador, ajustar: o => o.SilabasPorSegundoMaximas = null);

        var r = await dublador.DublarAsync(Pedido(F(1, 2.5, "Somebody has to do something.", longa), F(4, 6, "Done.", "Pronto.")), null, CancellationToken.None);

        Assert.Empty(adaptador.Pedidos);
        Assert.False(r.Falas[0].Encurtada);
    }

    [Fact]
    public async Task Versao_curta_sem_os_termos_tecnicos_e_recusada()
    {
        const string longa = "Abra o arquivo settings.json e escolha o modelo Claude Sonnet para usar no servidor MCP agora.";
        var adaptador = new FakeAdaptador(_ => "Abra o arquivo e escolha o modelo.");
        var (dublador, _, _) = Criar(adaptador);

        var r = await dublador.DublarAsync(Pedido(F(1, 3.8, "Open the settings.json file and choose the Claude Sonnet model for the MCP server now.", longa), F(4, 6, "Done.", "Pronto.")), null, CancellationToken.None);

        Assert.False(r.Falas[0].Encurtada);
        Assert.Equal(longa, r.Falas[0].Texto);
    }

    [Theory]
    [InlineData(1.2, 1.0, true)] // fala curta: passa de 1,15 na boca, a curta entra
    [InlineData(1.1, 0.9, false)] // cabe a 1,15: fica a completa
    public void Na_fala_curta_a_curta_entra_acima_da_aceleracao_maxima(double completa, double curta, bool usarCurta)
    {
        var opcoes = new OpcoesDublagem();
        Assert.Equal(usarCurta, Dublador.UsarCurta(completa, curta, opcoes, opcoes.AceleracaoMaxima));
        Assert.False(Dublador.UsarCurta(completa, curta, opcoes)); // sem o limite da fala curta, só acima de 1,3
    }

    [Fact]
    public async Task Traducao_que_copiou_a_seguinte_vira_uma_fala_so()
    {
        var (dublador, _, _) = Criar();
        const string seguinte = "Claude como seu principal sistema de inteligência artificial.";

        var r = await dublador.DublarAsync(
            Pedido(
                F(1, 4, "Consider this if you're planning to adopt.", "Considere isso se planeja adotar o " + seguinte),
                F(4.1, 7, "Claude as your primary AI driver.", seguinte)),
            null, CancellationToken.None);

        var fala = Assert.Single(r.Falas);
        Assert.Equal([0, 1], fala.Frases);
        Assert.Equal(RevisaoTraducao.CopiouSeguinte, fala.Revisao);
    }

    [Fact]
    public async Task Com_separador_o_fundo_vai_em_partes_e_entra_na_mixagem()
    {
        var fundo = new FakeFundo();
        var (dublador, _, ffmpeg) = Criar(fundo: fundo);

        await dublador.DublarAsync(Pedido(F(1, 3, "Hello.", "Olá.")), null, CancellationToken.None);

        Assert.Equal(1, fundo.Partes); // 30 s numa parte de 600 s
        var mix = ffmpeg.Chamadas[^1].Argumentos;
        Assert.Contains("concat", mix);
        Assert.Contains("sidechaincompress", mix[mix.ToList().IndexOf("-filter_complex") + 1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task Sem_separar_sai_so_a_dublagem_e_sem_abaixar_o_fundo_nao_ha_compressor()
    {
        var (dublador, _, ffmpeg) = Criar(ajustar: o => o.AbaixarFundoNaFala = false);

        await dublador.DublarAsync(Pedido(F(1, 3, "Hello.", "Olá.")), null, CancellationToken.None);

        var filtro = ffmpeg.Chamadas[^1].Argumentos[ffmpeg.Chamadas[^1].Argumentos.ToList().IndexOf("-filter_complex") + 1];
        Assert.Contains("volume=0,", filtro, StringComparison.Ordinal);
        Assert.DoesNotContain("sidechaincompress", filtro, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Vozes_ficam_em_cache_entre_execucoes()
    {
        var (dublador, voz, _) = Criar();
        var pedido = Pedido(F(1, 3, "Hello there.", "Olá."));

        await dublador.DublarAsync(pedido, null, CancellationToken.None);
        var primeira = voz.Pedidos.Count;
        await dublador.DublarAsync(pedido, null, CancellationToken.None);

        Assert.Equal(primeira, voz.Pedidos.Count);
    }

    [Fact]
    public void Limpeza_abaixa_o_fundo_nas_palavras_e_silencia_o_resto_baixo()
    {
        // 3 s a 24 kHz: 0-1 s alto (1000), 1-2 s baixíssimo (5, abaixo de -50 dBFS), 2-3 s alto; palavra em 2,3-2,6 s.
        var wav = Wav(3);
        for (var i = 24000; i < 48000; i++)
        {
            BinaryPrimitives.WriteInt16LittleEndian(wav.AsSpan(44 + (i * 2)), 5);
        }

        // A parte começa em 10 s da mídia: a palavra está em 12,3-12,6 s.
        var limpo = LimpezaFundo.Limpar(wav, 10, [(12.3, 12.6)], 20, -50);

        short A(double s) => BinaryPrimitives.ReadInt16LittleEndian(limpo.AsSpan(44 + ((int)(s * 24000) * 2)));
        Assert.Equal(1000, A(0.5));
        Assert.Equal(0, A(1.5));
        Assert.Equal(100, A(2.45));   // -20 dB na palavra
        Assert.Equal(1000, A(2.9));   // depois da margem de 0,15 s
    }

    [Fact]
    public void Com_a_mistura_a_musica_fica_nas_palavras_e_fora_das_falas_volta_o_som_original()
    {
        // Malcolm, v14: o fundo caía 21 dB nas falas (a profissional, 2 dB) e os gritos da abertura sumiam. 3 s a 24 kHz,
        // a parte começa em 10 s. Voz 3000 o tempo todo; fundo 1000 até 1,5 s (música: 9,5 dB abaixo da voz) e 10 depois
        // (resto da voz: 49,5 dB abaixo). Palavras em 10,5-10,8 e 12,0-12,3 s; fala dublada de 10,3 a 12,5 s.
        var fundo = Wav(3);
        var mistura = Wav(3);
        for (var i = 0; i < 72000; i++)
        {
            var f = i < 36000 ? (short)1000 : (short)10;
            BinaryPrimitives.WriteInt16LittleEndian(fundo.AsSpan(44 + (i * 2)), f);
            BinaryPrimitives.WriteInt16LittleEndian(mistura.AsSpan(44 + (i * 2)), (short)(f + 3000));
        }

        var limpo = LimpezaFundo.Limpar(fundo, 10, [(10.5, 10.8), (12.0, 12.3)], 20, null, mistura, [(10.3, 12.5)]);

        short A(double s) => BinaryPrimitives.ReadInt16LittleEndian(limpo.AsSpan(44 + ((int)(s * 24000) * 2)));
        Assert.Equal(4000, A(0.05));  // antes da fala (e da margem de 0,15 s): a mistura original inteira
        Assert.Equal(1000, A(0.65));  // música numa palavra: fica
        Assert.Equal(1000, A(1.0));   // dentro da fala, fora das palavras
        Assert.Equal(1, A(2.15));     // resto da voz numa palavra: −20 dB
        Assert.Equal(3010, A(2.95));  // depois da fala (e da margem de 0,3 s): a mistura original inteira
    }

    [Fact]
    public void Musica_ate_30_dB_abaixo_da_voz_fica_nas_palavras()
    {
        // Malcolm, v15: de 0:33 a 0:35 a música ficava 21 dB abaixo de uma voz alta, caía a cada palavra em inglês e voltava
        // entre elas ("a música não está alinhada com a voz"). Voz 3000 e fundo 160 (25,5 dB abaixo); palavra em 10,5-10,8 s.
        var fundo = Wav(1);
        var mistura = Wav(1);
        for (var i = 0; i < 24000; i++)
        {
            BinaryPrimitives.WriteInt16LittleEndian(fundo.AsSpan(44 + (i * 2)), 160);
            BinaryPrimitives.WriteInt16LittleEndian(mistura.AsSpan(44 + (i * 2)), 3160);
        }

        var limpo = LimpezaFundo.Limpar(fundo, 10, [(10.5, 10.8)], 20, null, mistura, [(10.0, 11.0)]);

        Assert.Equal(160, BinaryPrimitives.ReadInt16LittleEndian(limpo.AsSpan(44 + (int)(0.65 * 24000 * 2))));
    }

    [Fact]
    public void Com_a_mistura_o_portao_nao_tira_o_ambiente_da_cena()
    {
        // Malcolm, v16: 64% do fundo dos 3 primeiros minutos fica abaixo de −50 dBFS (ambiente da cena) e sumia dentro das
        // falas: a voz dublada ficava seca. Voz 3000 e fundo 60 (−55 dBFS, 34 dB abaixo da voz: resto) até 0,5 s; depois
        // só o fundo 60 (pausa, ambiente). Fala dublada em toda a parte, sem palavras; portão em −50 dBFS.
        var fundo = Wav(1);
        var mistura = Wav(1);
        for (var i = 0; i < 24000; i++)
        {
            BinaryPrimitives.WriteInt16LittleEndian(fundo.AsSpan(44 + (i * 2)), 60);
            BinaryPrimitives.WriteInt16LittleEndian(mistura.AsSpan(44 + (i * 2)), (short)(i < 12000 ? 3060 : 60));
        }

        var limpo = LimpezaFundo.Limpar(fundo, 10, [], 20, -50, mistura, [(9.0, 11.0)]);

        short A(double s) => BinaryPrimitives.ReadInt16LittleEndian(limpo.AsSpan(44 + ((int)(s * 24000) * 2)));
        Assert.Equal(0, A(0.25));   // resto da voz abaixo do piso: silêncio
        Assert.Equal(60, A(0.85));  // ambiente na pausa: fica
    }

    /// <summary>Impressão falsa: falas com "Ela" na tradução são de uma mulher (210 Hz), as outras de um homem (110 Hz).</summary>
    private sealed class FakeImpressao : IImpressaoVoz
    {
        public int Pedidos { get; private set; }

        public Queue<bool> Mulher { get; } = new();

        /// <summary>Tom de cada amostra de voz conferida, em ordem (sem nada na fila: tom desconhecido).</summary>
        public Queue<double> Amostras { get; } = new();

        /// <summary>Idade estimada nas falas da fila <see cref="Mulher"/> (nula: o serviço não estima).</summary>
        public double? Idade { get; init; }

        public Task<ImpressaoVoz> ImpressaoAsync(byte[] wav, CancellationToken cancellationToken)
        {
            Pedidos++;

            // Sem resposta na fila (a conferência da amostra de voz do personagem): tom desconhecido, a amostra fica.
            if (!Mulher.TryDequeue(out var mulher))
            {
                return Task.FromResult(new ImpressaoVoz([0, 0, 1], Amostras.TryDequeue(out var tom) ? tom : null));
            }

            float[] v = mulher ? [1, 0, 0] : [0, 1, 0];
            return Task.FromResult(new ImpressaoVoz(v, mulher ? 210 : 110) { Idade = Idade });
        }
    }

    /// <summary>Voz falsa: a amostra de semente s dura 2 + (s mod 1000) / 1000 s; as falas clonadas, 1,5 s.</summary>
    private sealed class VozAmostraPorSemente : IVozDublagem
    {
        public List<PedidoVoz> Pedidos { get; } = [];

        public string Identificador => "fake-voz-amostra";

        public Task<byte[]> FalarAsync(PedidoVoz pedido, CancellationToken cancellationToken)
        {
            Pedidos.Add(pedido);
            return Task.FromResult(Wav(pedido.Referencia is null ? 2 + ((pedido.Semente ?? 0) % 1000 / 1000.0) : 1.5));
        }
    }

    /// <summary>Impressão falsa: o original (recortes de 1 s) e a amostra de 2,2 s têm o timbre [1, 0]; as outras, [0,6, 0,8].</summary>
    private sealed class ImpressaoTimbreAtor : IImpressaoVoz
    {
        public Task<ImpressaoVoz> ImpressaoAsync(byte[] wav, CancellationToken cancellationToken)
        {
            var segundos = Math.Round(TrilhaVoz.Duracao(wav), 1);
            float[] v = segundos is 1 or 2.2 ? [1, 0] : [0.6f, 0.8f];
            return Task.FromResult(new ImpressaoVoz(v, segundos is 1 ? 110 : null));
        }
    }

    [Fact]
    public async Task Amostra_do_personagem_e_a_de_timbre_mais_perto_do_ator_sem_clonar_o_ator()
    {
        var voz = new VozAmostraPorSemente();
        var executor = new FakeExecutorProcesso((_, args, _) =>
        {
            File.WriteAllBytes(args[^1], args[^1].EndsWith(".wav", StringComparison.Ordinal) ? Wav(1) : [1]);
            return new ResultadoProcesso(0, "", "");
        });
        var dublador = new Dublador(
            voz, new FakeConversor(new InfoMidia(30, "matroska", 2, ["por", "eng"], ["5.1", "5.1"])),
            new FfmpegDublagem(executor, Opcoes.Arquivo()),
            Options.Create(new OpcoesDublagem
            {
                PastaCache = Path.Combine(_pasta.Caminho, "cache"), Fundo = ModoFundo.Nunca, SementesPorFala = 1, AmostrasPorTimbre = 3,
                IgualarTimbre = false,
            }),
            Opcoes.Arquivo(), new FakeTradutor(), null, null, new ImpressaoTimbreAtor());
        var pedido = new PedidoDublagem(
            Path.Combine(_pasta.Caminho, "filme.mkv"),
            new ResultadoTranscricao(new InfoArquivo("h", 30, "pt"), [F(1, 3, "Oi, mãe.", "Hi, mom."), F(4, 6, "Tudo bem?", "All good?")]),
            "en");

        await dublador.DublarAsync(pedido, null, CancellationToken.None);

        var amostras = voz.Pedidos.Where(p => p.Referencia is null).ToList();
        // O WAV falso conta como sem fala para a amostra, então FalarAsync tenta cada uma com 6 sementes (s, s+1, ..., s+5);
        // contam as primeiras.
        Assert.Equal([0, 100, 200], amostras.Select(p => p.Semente).Where(s => s % Dublador.SaltoSementeTimbre == 0)); // a do tom e 2 a mais pelo timbre
        Assert.All(voz.Pedidos.Where(p => p.Referencia is not null), p => Assert.Equal(2.2, TrilhaVoz.Duracao(p.Referencia!), 1));
    }

    /// <summary>Conversor de timbre falso: devolve 1,7 s de voz e guarda os pedidos.</summary>
    private sealed class FakeConversorTimbre : IConversorTimbre
    {
        public List<(byte[] Voz, byte[] Referencia, double Forca)> Pedidos { get; } = [];

        public Task<byte[]> ConverterTimbreAsync(byte[] voz, byte[] referencia, double forca, CancellationToken cancellationToken)
        {
            Pedidos.Add((voz, referencia, forca));
            return Task.FromResult(Wav(1.7));
        }
    }

    private async Task<(FakeVoz Voz, FakeConversorTimbre Conversor)> DublarComConversaoAsync(ModoConversaoTimbre modo)
    {
        var voz = new FakeVoz();
        var executor = new FakeExecutorProcesso((_, args, _) =>
        {
            File.WriteAllBytes(args[^1], args[^1].EndsWith(".wav", StringComparison.Ordinal) ? Wav(1) : [1]);
            return new ResultadoProcesso(0, "", "");
        });
        var impressao = new FakeImpressao();
        impressao.Mulher.Enqueue(false);
        impressao.Mulher.Enqueue(false);
        var conversor = new FakeConversorTimbre();
        var dublador = new Dublador(
            voz, new FakeConversor(new InfoMidia(30, "matroska", 2, ["por", "eng"], ["5.1", "5.1"])),
            new FfmpegDublagem(executor, Opcoes.Arquivo()),
            Options.Create(new OpcoesDublagem
            {
                PastaCache = Path.Combine(_pasta.Caminho, "cache"), Fundo = ModoFundo.Nunca, SementesPorFala = 1, ConverterTimbre = modo,
                ForcaTimbre = 0.2,
            }),
            Opcoes.Arquivo(), new FakeTradutor(), null, null, impressao, conversor);
        var pedido = new PedidoDublagem(
            Path.Combine(_pasta.Caminho, "filme.mkv"),
            // A 1ª fala tem 4 s (referência do ator: de 3 a 10 s); a 2ª, 2 s.
            new ResultadoTranscricao(new InfoArquivo("h", 30, "pt"), [F(1, 5, "Oi, mãe, tudo bem?", "Hi, mom, how are you?") with { Palavras = [new("Oi, mãe,", 1, 3, 0.9), new("tudo bem?", 3, 5, 0.9)] }, F(6, 8, "Tudo bem?", "All good?")]),
            "en");
        await dublador.DublarAsync(pedido, null, CancellationToken.None);
        return (voz, conversor);
    }

    [Fact]
    public async Task Conversao_de_timbre_nas_falas_usa_a_voz_original_do_ator_em_cada_fala_clonada()
    {
        var (voz, conversor) = await DublarComConversaoAsync(ModoConversaoTimbre.Falas);

        Assert.True(conversor.Pedidos.Count >= 2); // as 2 falas (e as refeitas, se houver)
        Assert.All(voz.Pedidos.Where(p => p.Referencia is not null), p => Assert.NotEqual(1.7, TrilhaVoz.Duracao(p.Referencia!), 1)); // a amostra não é convertida
        Assert.All(conversor.Pedidos, p =>
        {
            Assert.Equal(1, TrilhaVoz.Duracao(p.Referencia), 1); // o recorte da fala de 4 s do original
            Assert.Equal(0.2, p.Forca);
        });
    }

    [Fact]
    public async Task Conversao_de_timbre_na_amostra_converte_uma_vez_e_as_falas_clonam_a_convertida()
    {
        var (voz, conversor) = await DublarComConversaoAsync(ModoConversaoTimbre.Amostra);

        Assert.Single(conversor.Pedidos);
        Assert.All(voz.Pedidos.Where(p => p.Referencia is not null), p => Assert.Equal(1.7, TrilhaVoz.Duracao(p.Referencia!), 1));
    }

    [Fact]
    public async Task Sem_conversao_de_timbre_o_conversor_nao_e_chamado()
    {
        var (_, conversor) = await DublarComConversaoAsync(ModoConversaoTimbre.Desligada);

        Assert.Empty(conversor.Pedidos);
    }

    [Theory]
    [InlineData(62.0, "elderly")]   // o Hal do Malcolm (estimado em 62 anos)
    [InlineData(24.0, "young adult")] // a estagiária (24)
    [InlineData(40.0, "middle-aged")]
    [InlineData(16.0, "teenager")]
    [InlineData(null, null)]
    public void Faixa_de_idade_da_voz_pela_idade_estimada(double? idade, string? faixa) =>
        Assert.Equal(faixa, new Falante(0, 110, new GeneroVoz(0.05, 0.9, 0.05)) { Idade = idade }.FaixaIdade);

    [Fact]
    public void Amostra_de_idade_mais_perto_do_ator_ganha_mesmo_com_ecapa_menor()
    {
        // Hal (ator estimado em 63 anos): a amostra de 55 anos e ECAPA 0 ganha da de 38 anos e ECAPA 0,3.
        float[] ator = [1, 0];
        var velha = new ImpressaoVoz([0f, 1f], 120) { Idade = 55 };
        var jovem = new ImpressaoVoz([0.3f, 0.95f], 120) { Idade = 38 };
        Assert.True(Dublador.NotaVozAtor(velha, ator, 63) > Dublador.NotaVozAtor(jovem, ator, 63));
        Assert.True(Dublador.NotaVozAtor(jovem, ator, null) > Dublador.NotaVozAtor(velha, ator, null)); // sem idade, o ECAPA
    }

    [Fact]
    public void Voz_de_crianca_nao_ganha_faixa_de_idade() =>
        Assert.Null(new Falante(0, 300, new GeneroVoz(0.2, 0.1, 0.7)) { Idade = 30 }.FaixaIdade);

    [Theory]
    [InlineData(true, "male, elderly, moderate pitch, american accent")]
    [InlineData(false, "male, moderate pitch, american accent")]
    public async Task Voz_do_personagem_e_criada_na_idade_do_ator(bool idadeNaVoz, string instrucao)
    {
        var voz = new FakeVoz();
        var executor = new FakeExecutorProcesso((_, args, _) =>
        {
            File.WriteAllBytes(args[^1], args[^1].EndsWith(".wav", StringComparison.Ordinal) ? Wav(1) : [1]);
            return new ResultadoProcesso(0, "", "");
        });
        var impressao = new FakeImpressao { Idade = 62 };
        impressao.Mulher.Enqueue(false);
        impressao.Mulher.Enqueue(false);
        var dublador = new Dublador(
            voz, new FakeConversor(new InfoMidia(30, "matroska", 2, ["por", "eng"], ["5.1", "5.1"])),
            new FfmpegDublagem(executor, Opcoes.Arquivo()),
            Options.Create(new OpcoesDublagem
            {
                PastaCache = Path.Combine(_pasta.Caminho, "cache"), Fundo = ModoFundo.Nunca, SementesPorFala = 1, AmostrasPorTimbre = 1, IdadeNaVoz = idadeNaVoz,
            }),
            Opcoes.Arquivo(), new FakeTradutor(), null, null, impressao);
        var pedido = new PedidoDublagem(
            Path.Combine(_pasta.Caminho, "filme.mkv"),
            new ResultadoTranscricao(new InfoArquivo("h", 30, "pt"), [F(1, 3, "Oi, mãe.", "Hi, mom."), F(4, 6, "Tudo bem?", "All good?")]),
            "en");

        await dublador.DublarAsync(pedido, null, CancellationToken.None);

        Assert.Equal(instrucao, voz.Pedidos.First(p => p.Referencia is null).Instrucao);
    }

    [Fact]
    public async Task Em_filme_51_cada_personagem_ganha_a_sua_voz_pelo_genero()
    {
        var voz = new FakeVoz();
        var executor = new FakeExecutorProcesso((_, args, _) =>
        {
            File.WriteAllBytes(args[^1], args[^1].EndsWith(".wav", StringComparison.Ordinal) ? Wav(1) : [1]);
            return new ResultadoProcesso(0, "", "");
        });
        var impressao = new FakeImpressao();
        foreach (var m in new[] { false, true, false, true })
        {
            impressao.Mulher.Enqueue(m);
        }

        var dublador = new Dublador(
            voz, new FakeConversor(new InfoMidia(30, "matroska", 2, ["por", "eng"], ["5.1", "5.1"])),
            new FfmpegDublagem(executor, Opcoes.Arquivo()),
            Options.Create(new OpcoesDublagem { PastaCache = Path.Combine(_pasta.Caminho, "cache"), Fundo = ModoFundo.Nunca, SementesPorFala = 1, AmostrasPorTimbre = 1 }),
            Opcoes.Arquivo(), new FakeTradutor(), null, null, impressao);
        var pedido = new PedidoDublagem(
            Path.Combine(_pasta.Caminho, "filme.mkv"),
            new ResultadoTranscricao(new InfoArquivo("h", 30, "pt"),
                [F(1, 3, "Oi, mãe.", "Hi, mom."), F(4, 6, "Oi, filho.", "Hi, son."), F(7, 9, "Tudo bem?", "All good?"), F(10, 12, "Sim.", "Yes.")]),
            "en");

        var r = await dublador.DublarAsync(pedido, null, CancellationToken.None);

        Assert.Equal(6, impressao.Pedidos); // 4 falas e a conferência das 2 amostras de voz
        Assert.Equal([0, 1, 0, 1], r.Falas.Select(f => f.Falante));
        Assert.Equal(["male", "female", "male", "female"], r.Falas.Select(f => f.Voz));
        var amostras = voz.Pedidos.Where(p => p.Referencia is null).ToList();
        Assert.Equal(["male, moderate pitch, american accent", "female, moderate pitch, american accent"], amostras.Select(p => p.Instrucao));
        Assert.Equal([0, 1], amostras.Select(p => p.Semente));
        // A impressão sai do canal central (diálogo do 5.1), da faixa em português (0:a:0).
        Assert.Contains(executor.Chamadas, c => c.Argumentos.Contains("pan=mono|c0=FC") && c.Argumentos.Contains("0:a:0"));
    }

    [Fact]
    public async Task Voz_do_personagem_e_criada_no_tom_do_ator()
    {
        // O ator fala a 110 Hz; a amostra "moderate pitch" sai a 140 Hz (4,2 semitons acima), "low pitch" a 125 Hz e
        // "very low pitch" a 112 Hz (0,3 semitom): fica esta.
        var voz = new FakeVoz();
        var executor = new FakeExecutorProcesso((_, args, _) =>
        {
            File.WriteAllBytes(args[^1], args[^1].EndsWith(".wav", StringComparison.Ordinal) ? Wav(1) : [1]);
            return new ResultadoProcesso(0, "", "");
        });
        var impressao = new FakeImpressao();
        foreach (var m in new[] { false, false })
        {
            impressao.Mulher.Enqueue(m);
        }

        foreach (var t in new[] { 140.0, 125, 112 })
        {
            impressao.Amostras.Enqueue(t);
        }

        var dublador = new Dublador(
            voz, new FakeConversor(new InfoMidia(30, "matroska", 2, ["por", "eng"], ["5.1", "5.1"])),
            new FfmpegDublagem(executor, Opcoes.Arquivo()),
            Options.Create(new OpcoesDublagem { PastaCache = Path.Combine(_pasta.Caminho, "cache"), Fundo = ModoFundo.Nunca, SementesPorFala = 1, AmostrasPorTimbre = 1 }),
            Opcoes.Arquivo(), new FakeTradutor(), null, null, impressao);
        var pedido = new PedidoDublagem(
            Path.Combine(_pasta.Caminho, "filme.mkv"),
            new ResultadoTranscricao(new InfoArquivo("h", 30, "pt"), [F(1, 3, "Oi, mãe.", "Hi, mom."), F(4, 6, "Tudo bem?", "All good?")]),
            "en");

        await dublador.DublarAsync(pedido, null, CancellationToken.None);

        var amostras = voz.Pedidos.Where(p => p.Referencia is null).Select(p => p.Instrucao).ToList();
        Assert.Equal(["male, moderate pitch, american accent", "male, low pitch, american accent", "male, very low pitch, american accent"], amostras);
    }

    [Fact]
    public void Agrupa_por_pessoa_junta_sobras_e_da_o_genero_pelo_tom()
    {
        // Duas pessoas (vetores perto de e1 e de e2) e uma fala curta de cada; uma fala "torta" da 1ª vira sobra.
        Impressao I(float a, float b, double f0) => new([a, b, 0], f0);
        var imp = new List<Impressao>
        {
            I(1, 0, 110), I(0.95f, 0.3f, 112), I(0, 1, 205), I(0.1f, 0.99f, 210), I(1, 0.05f, 108), I(0.02f, 1, 212), I(0.98f, 0, 115),
            I(0.9f, 0.1f, 111), I(0.05f, 0.95f, 208), I(0.99f, 0.1f, 109), I(0, 1, 209),
        };
        var dur = imp.Select((_, i) => i == 4 ? 0.5 : 3.0).ToList(); // a 5ª é curta: vai para o grupo mais parecido

        var (rotulos, lista) = Falantes.Agrupar(imp, dur);

        Assert.Equal(2, lista.Count);
        Assert.Equal([0, 0, 1, 1, 0, 1, 0, 0, 1, 0, 1], rotulos);
        Assert.Equal("male", lista[0].Atributos);
        Assert.Equal("female", lista[1].Atributos);
        Assert.Equal("female", new Falante(2, 280).Atributos); // criança não é detectada pelo tom
    }

    [Theory]
    [InlineData(0, 3)] // a entrevistadora do início do Malcolm: longe da cena da filha, fica com voz própria
    [InlineData(470, 2)] // na mesma cena, a sobra é da mesma pessoa
    public void Sobra_parecida_so_junta_ao_grupo_grande_da_mesma_cena(double inicioSobra, int personagens)
    {
        // 40 falas de um homem (t = 100 s...), 40 de uma mulher (t = 500 s...) e 3 de uma mulher com semelhança 0,2 a ela.
        var imp = new List<Impressao>();
        imp.AddRange(Enumerable.Range(0, 40).Select(i => new Impressao([1, 0, 0], 110, 100 + i)));
        imp.AddRange(Enumerable.Range(0, 40).Select(i => new Impressao([0, 1, 0], 210, 500 + i)));
        imp.AddRange(Enumerable.Range(0, 3).Select(i => new Impressao([0, 0.2f, 0.98f], 220, inicioSobra + i)));

        var (rotulos, lista) = Falantes.Agrupar(imp, imp.Select(_ => 2.0).ToList());

        Assert.Equal(personagens, lista.Count);
        Assert.Equal(personagens == 2, rotulos[^1] == rotulos[40]);
    }

    [Theory]
    [InlineData(0.17, 0.008, true)] // "You gotta be kidding me." (Derry): mulher com quase certeza, e a voz não se parece com ninguém
    [InlineData(0.17, 0.15, false)] // o modelo não tem quase certeza: vale a voz
    [InlineData(0.40, 0.008, false)] // a voz se parece de verdade com o personagem
    public void Fala_curta_sem_voz_parecida_segue_o_genero_quase_certo(double semelhanca, double homem, bool mulher)
    {
        var (s, t) = ((float)semelhanca, (float)(semelhanca - 0.1));
        var imp = new List<Impressao>();
        imp.AddRange(Enumerable.Range(0, 10).Select(i => new Impressao([0, 0, 1], 110, 10 + i, new GeneroVoz(0.01, 0.99, 0))));
        imp.AddRange(Enumerable.Range(0, 10).Select(i => new Impressao([1, 0, 0], 230, 30 + i, new GeneroVoz(0.99, 0.01, 0))));
        imp.Add(new Impressao([t, (float)Math.Sqrt(1 - (s * s) - (t * t)), s], null, 25, new GeneroVoz((float)(1 - homem), (float)homem, 0)));

        var (rotulos, lista) = Falantes.Agrupar(imp, [.. imp.Take(20).Select(_ => 2.0), 0.7]);

        Assert.Equal(mulher, lista[rotulos[20]].Feminino);
    }

    [Fact]
    public void Curtas_da_mesma_legenda_seguem_a_de_voz_mais_clara()
    {
        // "In training. I'm curious." (Derry): a 1ª, um pouco mais longa, não se parece com ninguém; a 2ª é da curandeira.
        var imp = new List<Impressao>();
        imp.AddRange(Enumerable.Range(0, 5).Select(i => new Impressao([1, 0, 0], 230, 10 + i)));
        imp.AddRange(Enumerable.Range(0, 5).Select(i => new Impressao([0, 1, 0], 230, 30 + i)));
        imp.Add(new Impressao([0.14f, 0.04f, 0.99f], 230, 40));
        imp.Add(new Impressao([0.19f, 0.43f, 0.88f], 230, 41));

        var (rotulos, _) = Falantes.Agrupar(
            imp, [.. imp.Take(10).Select(_ => 2.0), 0.44, 0.43], [.. Enumerable.Repeat(-1, 11), 10]);

        Assert.Equal(rotulos[5], rotulos[10]);
        Assert.Equal(rotulos[5], rotulos[11]);
    }

    [Theory]
    [InlineData(0.30, true)] // "Those yellow eyes." (homem sussurrando) e "You gotta be kidding me." (mulher), no Derry
    [InlineData(0.36, false)] // a mesma pessoa, com uma leitura errada do modelo
    public void Par_com_um_homem_e_uma_mulher_so_fica_junto_se_a_voz_for_bem_parecida(double semelhanca, bool separa)
    {
        var s = (float)semelhanca;
        var resto = (float)Math.Sqrt(1 - (semelhanca * semelhanca));
        var imp = new List<Impressao>();
        imp.AddRange(Enumerable.Range(0, 20).Select(i => new Impressao([0, 0, 1], 110, 10 + i, new GeneroVoz(0.01, 0.99, 0))));
        imp.Add(new Impressao([1, 0, 0], 230, 18, new GeneroVoz(0.99, 0.01, 0)));
        imp.Add(new Impressao([s, resto, 0], null, 20, new GeneroVoz(0.08, 0.88, 0.04)));

        var (rotulos, lista) = Falantes.Agrupar(imp, [.. imp.Select(_ => 2.0)]);

        Assert.Equal(separa, rotulos[20] != rotulos[21]);
        Assert.Equal(!separa, lista[rotulos[21]].Feminino);
    }

    [Theory]
    [InlineData(152, 3)] // o grito "All right, all right, all right." da Kelly, na cena dela: mesma voz
    [InlineData(50, 4)] // longe da cena: outro personagem pequeno
    public void Personagens_pequenos_parecidos_da_mesma_cena_viram_um(double inicioGrito, int personagens)
    {
        // Homem (60 falas) e Lois (60 falas) são grandes; a Kelly tem só 4 falas longas (grande a partir de 6) e o grito,
        // semelhança 0,21 com ela (abaixo do limite do agrupamento) e 0,05 com a Lois: nenhum dos dois chega a grupo grande.
        var imp = new List<Impressao>();
        imp.AddRange(Enumerable.Range(0, 60).Select(i => new Impressao([1, 0, 0, 0], 110, 100 + i)));
        imp.AddRange(Enumerable.Range(0, 60).Select(i => new Impressao([0, 1, 0, 0], 210, 300 + i)));
        imp.AddRange(Enumerable.Range(0, 4).Select(i => new Impressao([0, 0, 1, 0], 250, 174 + i)));
        imp.Add(new Impressao([0, 0.05f, 0.21f, 0.976f], 290, inicioGrito));

        var (rotulos, lista) = Falantes.Agrupar(imp, imp.Select(_ => 2.0).ToList());

        Assert.Equal(personagens, lista.Count);
        Assert.Equal(personagens == 3, rotulos[^1] == rotulos[120]);
    }

    [Fact]
    public void Mesmo_personagem_apontado_por_quem_ouviu_junta_os_grupos()
    {
        // Hal falando (40 falas, t = 0...) e gritando (20 falas, t = 348...): a voz do grito não se parece com a dele e
        // vira outro personagem; quem ouviu diz que a fala de 350 s é do personagem da de 7 s.
        var imp = new List<Impressao>();
        imp.AddRange(Enumerable.Range(0, 40).Select(i => new Impressao([1, 0, 0], 116, 7 + i)));
        imp.AddRange(Enumerable.Range(0, 20).Select(i => new Impressao([0.24f, 0.97f, 0], 208, 348 + i)));
        imp.AddRange(Enumerable.Range(0, 20).Select(i => new Impressao([0, 0, 1], 228, 500 + i)));
        var dur = imp.Select(_ => 2.0).ToList();
        var trechos = imp.Select(x => (x.Inicio, x.Inicio + 0.8)).ToList();

        var (separados, _) = Falantes.Agrupar(imp, dur);
        var (rotulos, lista) = Falantes.Agrupar(imp, dur, juntar: Falantes.Ligacoes(trechos, [new MesmoPersonagem(350.5, 7.2)]));

        Assert.NotEqual(separados[0], separados[40]);
        Assert.Equal(2, lista.Count);
        Assert.All(rotulos.Take(60), r => Assert.Equal(rotulos[0], r));
        Assert.NotEqual(rotulos[0], rotulos[60]);
        Assert.Equal(116, lista[0].F0!.Value, 0); // o tom do grito não puxa o do personagem (quartil de baixo)
    }

    [Fact]
    public void Momento_no_fim_da_fala_do_proprio_personagem_vale_a_vizinha()
    {
        // v24: "--mesmo-personagem 7:22=0:07" caiu no fim de uma fala do Hal (7:19,2–7:22,3) e o canto "GET YOUR STICK"
        // (7:22,6) ficou com voz própria.
        var imp = new List<Impressao>();
        imp.AddRange(Enumerable.Range(0, 40).Select(i => new Impressao([1, 0, 0], 116, 7 + (i * 10))));
        imp.AddRange(Enumerable.Range(0, 20).Select(i => new Impressao([0, 1, 0], 230, 500 + i)));
        imp.Add(new Impressao([0, 0, 1], 488, 442.6));
        var dur = imp.Select(_ => 2.0).ToList();
        var trechos = imp.Select(x => (x.Inicio, x.Inicio + 1.5)).ToList();
        trechos[39] = (439.2, 442.3); // a fala do Hal logo antes do canto

        var (rotulos, _) = Falantes.Agrupar(imp, dur, juntar: Falantes.Ligacoes(trechos, [new MesmoPersonagem(442, 7.2)]));

        Assert.Equal(rotulos[0], rotulos[^1]);
        Assert.NotEqual(rotulos[0], rotulos[40]);
    }

    [Fact]
    public void Frase_dentro_de_legenda_de_canto_nao_e_dublada()
    {
        // Malcolm: o Hal canta de 5:57 a 7:25 (legendas com ♪); "GET YOUR STICK" (7:22,6) cai na legenda ♪ de 7:22,48.
        var legenda = new List<ItemLegenda>
        {
            new(1, 357, 360, ["♪ Oh, yeah, yeah ♪"]),
            new(2, 442.48, 445.15, ["♪ 'Cause your sex takes me to para-- ♪"]),
            new(3, 446, 448, ["[mall worker screams]"]),
            new(4, 450, 452, ["What are you looking at?"]),
        };
        var frases = new List<(double, double)> { (357.5, 359), (442.6, 444), (446, 448), (450, 452), (359.5, 361.5), (358, 358) };

        var cantadas = Dublador.Cantadas(frases, legenda);

        Assert.Equal([0, 1, 5], cantadas.Order());
        Assert.Empty(Dublador.Cantadas(frases, [new(1, 357, 360, ["Oh, yeah, yeah"])]));
    }

    [Fact]
    public void Pergunta_da_legenda_troca_o_ponto_da_frase_e_da_traducao()
    {
        // Malcolm S01E01, 0:21: o Whisper pôs ponto; a legenda (21,355–23,690) tem "?" e o ator sobe 6 semitons no fim.
        var legenda = new List<ItemLegenda>
        {
            new(4, 21.355, 23.69, ["You've been stealing money", "from the church?"]),
            new(5, 33.0, 37.5, ["You're going to put your hands", "inside of mommy and take out this baby."]),
            new(6, 40.0, 41.0, ["- Do them want to come?", "- Him can't come."]),
        };
        static Frase F(double a, double z, string texto, string? traducao) =>
            new(a, z, texto, traducao, [new(texto.Split(' ')[^1], z - 0.3, z)]);
        var frases = new List<Frase>
        {
            F(21.01, 23.29, "You've been stealing money from the church.", "Você tem estado roubando dinheiro da igreja."),
            F(33.14, 37.66, "You're going to put your hands inside of mommy and take out this baby.", "Você vai colocar a mão dentro da mamãe e tirar esse bebê."),
            F(39.9, 40.5, "Do them want to come.", null),
            F(40.6, 41.0, "Him can't come.", "Ele não pode vir."),
            F(60.0, 61.0, "From the church.", "Da igreja."),
        };

        var saida = Dublador.PerguntasPelaLegenda(frases, legenda);

        Assert.Equal("You've been stealing money from the church?", saida[0].Texto);
        Assert.Equal("Você tem estado roubando dinheiro da igreja?", saida[0].Traducao);
        Assert.Equal("church?", saida[0].Palavras[^1].Texto);
        Assert.Same(frases[1], saida[1]);
        Assert.Equal("Do them want to come?", saida[2].Texto);
        Assert.Null(saida[2].Traducao);
        Assert.Same(frases[3], saida[3]);
        Assert.Same(frases[4], saida[4]); // longe da legenda
    }

    [Theory]
    [InlineData("Ele não pode vir.", "Ele não pode vir mesmo.", 2, "aceita")]
    // v35, 2:54 (Kelly): o mesmo verbo em outro tempo não é palavra perdida.
    [InlineData("Ele não pode vir com a gente, tem dever de casa.", "Ele não poderá vir com a gente, pois tem dever de casa.", 8, "aceita")]
    [InlineData("O dia real do aniversário é meu.", "O dia verdadeiro do aniversário, ele é meu.", 3, "perdeu palavra de conteúdo")]
    // Muletas que o gemma pôs ao alongar as falas curtas da v35.
    [InlineData("Ele não pode vir com a gente, tem dever de casa.", "Ele não pode vir com a gente, eu sei, tem dever de casa.", 8, "muleta nova")]
    [InlineData("Não, ele disse \"Kwis-a-diya\".", "Não, ele disse, sim, \"Kwis-a-diya\".", 3, "muleta nova")]
    [InlineData("Sou eu.", "É eu, de fato.", 3, "muleta nova")]
    [InlineData("Lois, vem rápido.", "Lois, vem aqui rápido.", 3, "aceita")]
    [InlineData("Ele não pode vir.", "Ele não pode vir, né.", 2, "muleta nova")]
    [InlineData("Ele não pode vir.", "Ele não pode vir mesmo", 2, "pontuação do fim mudou")]
    [InlineData("Ele não pode vir.", "Ele não pode vir de jeito nenhum hoje à noite.", 2, "6 palavras novas (de 1 a 3)")]
    public void Motivo_da_recusa_da_versao_longa(string completa, string longa, int maximo, string motivo)
    {
        var aceita = Dublador.AceitarLonga("He can't come.", completa, longa, maximo);

        Assert.Equal(motivo, aceita ? "aceita" : Dublador.MotivoRecusa("He can't come.", completa, longa, maximo));
    }

    [Fact]
    public void Mesmo_personagem_no_canto_mantido_e_ignorado()
    {
        IReadOnlyList<MesmoPersonagem> pedidos = [new(443, 7), new(348, 7), new(10, 444.3)];

        var restantes = Dublador.SemCanto(pedidos, [(442.6, 444)]);

        Assert.Equal([new MesmoPersonagem(348, 7)], restantes!);
        Assert.Null(Dublador.SemCanto(null, []));
    }

    [Fact]
    public void Aparelho_vale_para_o_personagem_com_a_maioria_das_falas_cortadas()
    {
        // Os cortes da videochamada do Malcolm S01E01 pelo estimador v1 na mistura (personagem 5), uma fala do Hal (0) e
        // um personagem com uma fala só cortada (8, como "Welcome to Huge Mart"): só o 5 ganha o filtro.
        var medidas = new List<(int, AcusticaFala)>
        {
            (5, new AcusticaFala(157, 11648, 0.61)), (5, new AcusticaFala(40, 8993, 0.50)), (5, new AcusticaFala(240, 8543, 0.99)),
            (5, new AcusticaFala(197, 11560, 0.93)), (5, new AcusticaFala(244, 8654, 0.99)),
            (0, new AcusticaFala(41, 11910, 0.06)), (0, new AcusticaFala(43, 11982, 0.06)), (0, new AcusticaFala(190, 11950, 0.8)),
            (8, new AcusticaFala(300, 7000, 1.0)),
        };

        var aparelhos = Dublador.Aparelhos(medidas);

        Assert.Equal([5], aparelhos.Keys);
        Assert.Equal(197, aparelhos[5].Baixo); // mediana de 157, 40, 240, 197, 244
        Assert.Equal(8993, aparelhos[5].Alto); // mediana de 11648, 8993, 8543, 11560, 8654
        Assert.Equal("highpass=f=197:poles=2,lowpass=f=8993:poles=2,lowpass=f=8993:poles=2", Dublador.FiltroAparelho(197, 8993));
    }

    [Theory]
    [InlineData(300, 12000, "highpass=f=300:poles=2")]
    [InlineData(40, 3400, "lowpass=f=3400:poles=2,lowpass=f=3400:poles=2")]
    [InlineData(150, 9000, null)]
    public void Filtro_do_aparelho_so_com_o_corte_que_passa_do_limite(double baixo, double alto, string? filtro) =>
        Assert.Equal(filtro, Dublador.FiltroAparelho(baixo, alto));

    [Fact]
    public void Sem_maioria_de_falas_cortadas_nao_ha_aparelho()
    {
        var medidas = new List<(int, AcusticaFala)>
        {
            (1, new AcusticaFala(200, 12000, 0.9)), (1, new AcusticaFala(40, 12000, 0.1)),
            (2, new AcusticaFala(200, 12000, 0.9)), (2, new AcusticaFala(210, 12000, 0.9)), (2, new AcusticaFala(40, 12000, 0.1)),
        };

        var aparelhos = Dublador.Aparelhos(medidas);

        Assert.Equal([2], aparelhos.Keys); // 1 de 2 não é maioria; 2 de 3 é
        Assert.Equal(205, aparelhos[2].Baixo);
        Assert.Equal(12000, aparelhos[2].Alto);
    }

    [Theory]
    [InlineData("348", 348)]
    [InlineData("5:48.5", 348.5)]
    [InlineData("1:00:02", 3602)]
    public void Tempo_escrito_e_lido(string texto, double segundos)
    {
        Assert.Equal(segundos, TempoTexto.Ler(texto));
        Assert.Null(TempoTexto.Tentar("1:2:3:4"));
        Assert.Throws<FormatException>(() => TempoTexto.Ler("x"));
    }

    [Fact]
    public void Volume_por_cena_segue_a_diferenca_da_original()
    {
        var cenas = Dublador.Cenas([(0, 2), (3, 5), (10, 12), (12.5, 14), (30, 31)]);
        Assert.Equal([(0.0, 5.0), (10.0, 14.0), (30.0, 31.0)], cenas);

        // Original: a 2ª cena 6 dB mais baixa que as outras; a dublada igual em todas; a 3ª sem medida da original.
        var ganhos = Dublador.GanhosPorCena([-30, -36, null], [-25, -25, -25], 6);
        Assert.Equal([0.0, -6.0, 0.0], ganhos);
        Assert.Equal([0.0, 0.0], Dublador.GanhosPorCena([null, null], [-25, -25], 6));
    }

    [Fact]
    public void Volume_por_personagem_baixa_quem_esta_alto_demais_em_relacao_ao_original()
    {
        // Personagem 0 no volume certo; o 1 (videochamada) 7 dB acima do original; o 2 com só 2 s de fala.
        double?[] originais = [-30, -30, -30, -30, -30, -40, -40, -30];
        double?[] dubladas = [-25, -25, -25, -25, -25, -28, -28, -20];
        double[] duracoes = [3, 3, 3, 3, 3, 3, 3, 2];
        int[] rotulos = [0, 0, 0, 0, 0, 1, 1, 2];

        var ganhos = Dublador.VolumesPorPersonagem(originais, dubladas, duracoes, rotulos);

        Assert.Equal(1, Assert.Single(ganhos.Keys));
        Assert.Equal(-6.0, ganhos[1]); // 7 dB acima, limitado a 6
        Assert.Empty(Dublador.VolumesPorPersonagem([null, null], [-25, -25], [5, 5], [0, 1]));
    }

    [Fact]
    public void Cena_longa_demais_e_cortada_na_maior_pausa()
    {
        // 50 s sem pausa de 3 s: falas de 2 s com 0,5 s entre elas e uma pausa de 1,5 s de 22 a 23,5 s.
        var falas = new List<(double, double)>();
        for (var t = 0.0; t < 50; t += 2.5)
        {
            falas.Add((t < 22 ? t : t + 1, (t < 22 ? t : t + 1) + 2));
        }

        var cenas = Dublador.Cenas(falas);

        Assert.Equal(2, cenas.Count);
        Assert.Equal(23.5, cenas[1].Inicio, 1);
        Assert.All(cenas, c => Assert.True(c.Fim - c.Inicio <= Dublador.CenaVolumeMaxima));

        // Sem pausa de 1 s para cortar, fica inteira.
        var corridas = Enumerable.Range(0, 20).Select(k => (k * 2.5, (k * 2.5) + 2)).ToList();
        Assert.Single(Dublador.Cenas(corridas));
    }

    [Fact]
    public void Momento_sem_fala_perto_para_juntar_personagens_e_erro()
    {
        var trechos = new List<(double, double)> { (10, 12), (20, 21) };

        var ligacao = Assert.Single(Falantes.Ligacoes(trechos, [new MesmoPersonagem(22.5, 11)]));
        Assert.Equal([1], ligacao.Falas);
        Assert.Equal(0, ligacao.Com);
        Assert.Throws<TranscritorException>(() => Falantes.Ligacoes(trechos, [new MesmoPersonagem(40, 11)]));
        Assert.Empty(Falantes.Ligacoes(trechos, null));
    }

    [Theory]
    [InlineData("5:48=0:07", 348, 7)]
    [InlineData("348.5=7", 348.5, 7)]
    [InlineData("1:00:02=0:01.5", 3602, 1.5)]
    public void Mesmo_personagem_e_lido_do_texto(string texto, double fala, double com)
    {
        Assert.Equal(new MesmoPersonagem(fala, com), MesmoPersonagem.Ler(texto));
    }

    [Theory]
    [InlineData("5:48")]
    [InlineData("5:48=x")]
    [InlineData("1:2:3:4=0")]
    public void Mesmo_personagem_fora_do_formato_e_recusado(string texto)
    {
        Assert.Throws<FormatException>(() => MesmoPersonagem.Ler(texto));
    }

    [Fact]
    public void Grupo_que_juntou_homem_e_mulher_vira_dois()
    {
        // 6 falas de um homem (110–150 Hz) e 4 de uma mulher (230–430 Hz) que o agrupamento juntaria (semelhança 0,26 entre
        // eles, acima do limite de 0,25), e uma fala de tom no meio (180 Hz) com voz parecida com a da mulher.
        var homem = new float[] { 1, 0, 0 };
        var mulher = new float[] { 0.26f, 0.9656f, 0 };
        var imp = new List<Impressao>();
        imp.AddRange(new[] { 110.0, 120, 130, 140, 150, 125 }.Select(t => new Impressao(homem, t)));
        imp.AddRange(new[] { 230.0, 300, 430, 260 }.Select(t => new Impressao(mulher, t)));
        imp.Add(new Impressao([0.3f, 0.954f, 0], 180));

        var (rotulos, lista) = Falantes.Agrupar(imp, imp.Select(_ => 2.0).ToList());

        Assert.Equal(2, lista.Count);
        Assert.Equal("male", lista[rotulos[0]].Atributos);
        Assert.Equal("female", lista[rotulos[6]].Atributos);
        Assert.Equal(rotulos[6], rotulos[10]); // a de 180 Hz foi para o lado de voz parecida
    }

    [Fact]
    public void Com_o_modelo_de_idade_e_genero_o_tom_nao_decide()
    {
        // O Hal gritando "What are you looking at?" a 301 Hz (o modelo: homem 0,98) e outra fala dele a 180 Hz.
        GeneroVoz Homem() => new(0.01, 0.98, 0.01);
        var imp = new List<Impressao> { new([1, 0, 0], 301, Genero: Homem()), new([1, 0, 0], 180, Genero: Homem()) };

        var (_, lista) = Falantes.Agrupar(imp, [1.2, 2.0]);

        Assert.Equal("male", Assert.Single(lista).Atributos);
        Assert.Equal("female, child", new Falante(0, 300, new GeneroVoz(0.1, 0.1, 0.8)).Atributos);
        Assert.Equal("male, child", new Falante(0, 300, new GeneroVoz(0.1, 0.35, 0.55)).Atributos);
    }

    [Fact]
    public void Grupo_com_homem_e_mulher_pelo_modelo_vira_dois()
    {
        // Mesmo com tom parecido (180 Hz nos dois), o modelo diz quem é homem e quem é mulher.
        var homem = new float[] { 1, 0, 0 };
        var mulher = new float[] { 0.26f, 0.9656f, 0 };
        var imp = new List<Impressao>();
        imp.AddRange(Enumerable.Range(0, 5).Select(_ => new Impressao(homem, 180, Genero: new GeneroVoz(0.05, 0.94, 0.01))));
        imp.AddRange(Enumerable.Range(0, 4).Select(_ => new Impressao(mulher, 180, Genero: new GeneroVoz(0.93, 0.05, 0.02))));

        var (rotulos, lista) = Falantes.Agrupar(imp, imp.Select(_ => 2.0).ToList());

        Assert.Equal(2, lista.Count);
        Assert.Equal("male", lista[rotulos[0]].Atributos);
        Assert.Equal("female", lista[rotulos[5]].Atributos);
    }

    [Fact]
    public void Fala_longa_de_voz_parecida_fica_no_grupo_mesmo_com_o_modelo_dizendo_outro_genero()
    {
        // A Lois gritando "Guys, the moment was magical." (2 s, 332 Hz): o modelo diz homem 0,88, mas a voz é a do grupo
        // dela. Separada só pelo modelo, ganhava voz de homem; como o modelo também errava o Malcolm (mulher 0,85 a 0,99 em
        // 7 falas), a voz precisa diferir para separar.
        var lois = new float[] { 1, 0, 0 };
        var hal = new float[] { 0, 1, 0 };
        var imp = new List<Impressao>();
        imp.AddRange(Enumerable.Range(0, 4).Select(_ => new Impressao(lois, 240, Genero: new GeneroVoz(0.95, 0.04, 0.01))));
        imp.Add(new Impressao([0.95f, 0.31f, 0], 332, Genero: new GeneroVoz(0.12, 0.88, 0)));
        imp.AddRange(Enumerable.Range(0, 10).Select(_ => new Impressao(hal, 120, Genero: new GeneroVoz(0.02, 0.97, 0.01))));

        var (rotulos, lista) = Falantes.Agrupar(imp, imp.Select(_ => 2.0).ToList());

        Assert.Equal(rotulos[0], rotulos[4]);
        Assert.Equal("female", lista[rotulos[4]].Atributos);
        Assert.Equal("male", lista[rotulos[5]].Atributos);
    }

    [Fact]
    public void Fala_curta_clara_vai_para_um_personagem_do_mesmo_genero()
    {
        // "What are you looking at?" tem 0,95 s: não entra no agrupamento e ia para o centroide mais parecido, o das
        // mulheres (voz gritada se parece; quase empatado com o do Hal), embora o modelo diga homem 0,98.
        var mulher = new float[] { 1, 0, 0 };
        var hal = new float[] { 0, 1, 0 };
        var imp = new List<Impressao>();
        imp.AddRange(Enumerable.Range(0, 4).Select(_ => new Impressao(mulher, 240, Genero: new GeneroVoz(0.95, 0.04, 0.01))));
        imp.AddRange(Enumerable.Range(0, 4).Select(_ => new Impressao(hal, 120, Genero: new GeneroVoz(0.02, 0.97, 0.01))));
        imp.Add(new Impressao([0.72f, 0.69f, 0], 300, Genero: new GeneroVoz(0.01, 0.98, 0.01)));
        imp.Add(new Impressao([0.72f, 0.69f, 0], 300, Genero: new GeneroVoz(0.4, 0.55, 0.05))); // não clara: a voz decide

        var (rotulos, lista) = Falantes.Agrupar(imp, [.. imp.Take(8).Select(_ => 2.0), 0.95, 0.95]);

        Assert.Equal(rotulos[4], rotulos[8]);
        Assert.Equal("male", lista[rotulos[8]].Atributos);
        Assert.Equal(rotulos[0], rotulos[9]);

        // O menino gritando "Whee!" (0,25 s; mulher 0,35, homem 0,15, criança 0,5), com voz um pouco mais parecida com a do
        // Hal: homem de 0,2 ou menos já diz que não é homem.
        imp.Add(new Impressao([0.68f, 0.73f, 0], 300, Genero: new GeneroVoz(0.35, 0.15, 0.5)));

        // "You wanna know how I did it?" (0,9 s): o modelo diz mulher 0,87, mas a voz é claramente a do grupo do Malcolm
        // (aqui, o do Hal): fica nele.
        imp.Add(new Impressao([0.25f, 0.97f, 0], 166, Genero: new GeneroVoz(0.87, 0.13, 0)));
        var (rotulos2, _) = Falantes.Agrupar(imp, [.. imp.Take(8).Select(_ => 2.0), 0.95, 0.95, 0.25, 0.9]);
        Assert.Equal(rotulos2[0], rotulos2[10]);
        Assert.Equal(rotulos2[4], rotulos2[11]);
    }

    [Fact]
    public void Fala_curta_na_mesma_legenda_de_uma_longa_e_da_mesma_pessoa()
    {
        // Malcolm S01E01: "No! Before or after the party." e "We agreed. You can do anything you want," são da Lois;
        // "- Stand up straight. - I am stood straight." tem travessão (duas pessoas); "How's Sonia?" está perto no tempo da
        // legenda seguinte, mas não escrita nela; "Well, it was just a little weird..." tem só "it" e "was" de "It was
        // lovely. Hal, thank you." e não leva o "Was lovely." junto.
        var legenda = new List<ItemLegenda>
        {
            new(1, 467.13, 469.88, ["No! Before or after the party."]),
            new(2, 469.89, 472.35, ["We agreed. You can do anything you want,"]),
            new(3, 472.35, 474.76, ["as often as you want, before or after."]),
            new(4, 352.73, 354.27, ["{\\an8}- Stand up straight.", "<i>- I am stood straight.</i>"]),
            new(5, 163.2, 165.3, ["<i>Oh, um, it's not Sonia anymore,</i>"]),
            new(6, 462.09, 464.42, ["It was lovely. Hal, thank you."]),
            new(7, 155.45, 157.32, ["Trauma averted. Thank you."]),
        };
        var frases = new List<(double, double, string)>
        {
            (467.27, 467.66, "No!"), (468.26, 469.50, "Before or after the party."), (470.10, 470.79, "We agreed."),
            (470.87, 474.71, "You can do anything you want, as often as you want, before or after."),
            (352.9, 353.7, "Stand up straight."), (353.7, 354.8, "I am stood straight."),
            (162.95, 163.81, "How's Sonia?"), (163.81, 165.33, "Oh, um, it's not Sonia anymore."),
            (462.73, 463.5, "Was lovely."), (464.72, 467.07, "Well, it was just a little weird two weeks before the anniversary."),
            (155.86, 156.82, "Trauma averted."), (156.83, 157.55, "Thank you."),
        };

        var mesma = Falantes.MesmaPessoaPelaLegenda(frases, legenda);

        Assert.Equal([1, -1, 3, -1, -1, -1, -1, -1, -1, -1, -1, 10], mesma); // "Thank you." com "Trauma averted."

        // No agrupamento, a curta fica com o personagem da longa, mesmo com a voz mais parecida com outro grupo.
        var lois = new float[] { 1, 0, 0 };
        var malcolm = new float[] { 0, 1, 0 };
        var imp = new List<Impressao>();
        imp.AddRange(Enumerable.Range(0, 4).Select(_ => new Impressao(lois, 240, Genero: new GeneroVoz(0.95, 0.04, 0.01))));
        imp.AddRange(Enumerable.Range(0, 4).Select(_ => new Impressao(malcolm, 140, Genero: new GeneroVoz(0.02, 0.97, 0.01))));
        imp.Add(new Impressao([0.3f, 0.95f, 0], 230, Genero: new GeneroVoz(0.91, 0.09, 0)));
        int[] junto = [-1, -1, -1, -1, -1, -1, -1, -1, 0];

        var (rotulos, lista) = Falantes.Agrupar(imp, [.. imp.Take(8).Select(_ => 2.0), 0.7], junto);

        Assert.Equal(rotulos[0], rotulos[8]);
        Assert.Equal("female", lista[rotulos[8]].Atributos);

        // Duas curtas ligadas entre si: a de voz que não se parece com ninguém herda o personagem da outra, que foi pela voz.
        imp.Add(new Impressao([0.98f, 0.1f, 0], 250, Genero: new GeneroVoz(0.9, 0.1, 0)));
        imp.Add(new Impressao([0.1f, 0.2f, 0.97f], 250, Genero: new GeneroVoz(0.5, 0.5, 0)));
        var (rotulos2, _) = Falantes.Agrupar(imp, [.. imp.Take(8).Select(_ => 2.0), 0.7, 0.9, 0.6], [-1, -1, -1, -1, -1, -1, -1, -1, 0, -1, 9]);
        Assert.Equal(rotulos2[0], rotulos2[9]);
        Assert.Equal(rotulos2[9], rotulos2[10]);
    }

    [Fact]
    public void Genero_da_traducao_segue_quem_ouve_e_quem_fala()
    {
        // 0:57 do Malcolm: ele diz "tê-lo(a) conosco" à nova funcionária, que responde em seguida; a Kelly diz "Obrigado.".
        var unidades = new List<Dublador.Unidade>
        {
            new([0], 57.7, 59.8, "No problem. We are glad to have you.", "Sem problemas, estamos felizes em tê-lo(a) conosco.", null),
            new([1], 59.8, 61.2, "So what do you guys do?", "Então, o que vocês fazem?", null),
            new([2], 156.8, 157.5, "Thank you.", "Obrigado.", null),
        };
        var lista = new List<Falante> { new(0, 140, new GeneroVoz(0.02, 0.97, 0.01)), new(1, 240, new GeneroVoz(0.95, 0.04, 0.01)) };

        Dublador.ConcordarGeneros(unidades, ([0, 1, 1], lista));

        Assert.Equal("Sem problemas, estamos felizes em tê-la conosco.", unidades[0].Texto);
        Assert.Equal("Obrigada.", unidades[2].Texto);

        Dublador.ConcordarGeneros(unidades, null); // sem personagens: nada a concordar além da forma masculina
        Assert.Equal("Obrigada.", unidades[2].Texto);
    }

    [Fact]
    public void Impressao_de_voz_e_medida_nas_palavras_da_frase_e_nao_no_trecho_aparado()
    {
        // "Trauma averted." (2:35): o ajuste pela voz deixou 155,9–156,1 s; as palavras vão de 155,72 a 156,6.
        var unidades = new List<Dublador.Unidade>
        {
            new([40], 155.9, 156.1, "Trauma averted.", "Crise evitada.", null)
            {
                Palavras = [new("Trauma", 155.72, 156.05, 0.9), new("averted.", 156.05, 156.6, 0.9)],
            },
            new([41], 156.83, 157.1, "Thank you.", "Obrigada.", null),
        };

        Assert.Equal((155.72, 156.6), Dublador.TrechoDaImpressao(unidades, [0]));

        // A fala da lib vai além das palavras (silêncio, ou a voz da fala vizinha): valem as palavras.
        unidades[0] = unidades[0] with { Inicio = 155.0, Fim = 158 };
        Assert.Equal((155.72, 156.6), Dublador.TrechoDaImpressao(unidades, [0]));
        Assert.Equal((156.83, 157.1), Dublador.TrechoDaImpressao(unidades, [1])); // sem palavras: o da fala
    }

    [Fact]
    public void Modelo_de_genero_nao_separa_falas_da_mesma_voz()
    {
        // O monólogo do Malcolm para a câmera: o modelo dá mulher (0,85 a 0,99) a metade das falas longas e homem à outra
        // metade, mas a voz é a mesma (semelhança 0,36 entre os lados): continua um personagem só, com voz de homem.
        var imp = new List<Impressao>();
        for (var k = 0; k < 6; k++)
        {
            var genero = k % 2 == 0 ? new GeneroVoz(0.93, 0.07, 0) : new GeneroVoz(0.03, 0.97, 0);
            imp.Add(new Impressao([0.6f + (0.05f * k), 0.8f - (0.05f * k), 0], 150, Genero: genero));
        }

        imp[1] = imp[1] with { Genero = new GeneroVoz(0.01, 0.99, 0) };
        var (rotulos, lista) = Falantes.Agrupar(imp, [.. imp.Select(_ => 2.0)]);

        Assert.All(rotulos, r => Assert.Equal(0, r));
        Assert.Equal("male", Assert.Single(lista).Atributos);
    }

    [Theory]
    [InlineData(0.9, 0.1, true, true)]
    [InlineData(0.9, 0.1, false, false)] // pediu homem, saiu mulher: troca de semente
    [InlineData(0.2, 0.8, false, true)]
    public void Amostra_de_voz_conferida_pelo_modelo(double mulher, double homem, bool feminina, bool certa) =>
        Assert.Equal(certa, Dublador.AmostraCerta(new ImpressaoVoz([1, 0, 0], 150) { Genero = new GeneroVoz(mulher, homem, 0) }, feminina));

    [Fact]
    public void Fala_curta_e_tom_abaixo_de_75_hz_nao_decidem_o_genero()
    {
        // A personagem 4 do Malcolm: duas frases longas a 214 e 229 Hz e "The middle?" (0,5 s) medido a 93 Hz.
        var imp = new List<Impressao> { new([1, 0, 0], 214), new([1, 0, 0], 229), new([1, 0, 0], 93) };
        var (_, lista) = Falantes.Agrupar(imp, [1.5, 2.4, 0.5]);
        Assert.Equal("female", Assert.Single(lista).Atributos);

        // A personagem 3: a única longa saiu a 62 Hz (piso do medidor); as curtas a 177, 276 e 280 Hz.
        var imp3 = new List<Impressao> { new([0, 1, 0], 62), new([0, 1, 0], 177), new([0, 1, 0], 276), new([0, 1, 0], 280) };
        var (_, lista3) = Falantes.Agrupar(imp3, [1.5, 0.2, 0.5, 0.8]);
        Assert.Equal("female", Assert.Single(lista3).Atributos);
    }

    [Theory]
    [InlineData(0, 1)] // Superman: "Okay." e "What did you mean by that?" eram outra mulher, e são da Lois
    [InlineData(1, 3)] // duas mulheres igualmente parecidas (Derry): fica com voz própria
    public void Personagem_so_de_falas_curtas_vai_para_a_unica_voz_parecida(int empate, int esperado)
    {
        static Impressao Fala(float a, float b, float c, double inicio) => new([a, b, c], 220, inicio, new(0.95, 0.05, 0));
        var imp = Enumerable.Range(0, 60).Select(i => empate == 1 && i % 2 == 1 ? Fala(0, 0, 1, i * 3) : Fala(1, 0, 0, i * 3)).ToList();
        var lado = empate == 1 ? 0.6f : 0;
        imp.AddRange([Fala(0.1f, 0.995f, empate == 1 ? 0.1f : 0, 20), Fala(0.6f, 0.75f, lado, 40), Fala(0.6f, 0.75f, lado, 60)]);

        var (rotulos, lista) = Falantes.Agrupar(imp, [.. Enumerable.Repeat(2.0, 60), 1.1, 0.4, 0.4]);

        Assert.Equal(esperado, lista.Count);
        Assert.Equal(empate == 1, rotulos[61] != rotulos[0]);
    }

    [Theory]
    [InlineData(0.3f, 0)] // Superman: "How?" da Lois ia para uma mulher que só aparece minutos depois
    [InlineData(0.6f, 1)] // bem parecida com a de longe: fica com ela
    public void Fala_curta_de_quem_nao_esta_na_cena_vai_para_quem_esta(float comADeLonge, int esperado)
    {
        static Impressao Fala(float a, float b, float c, double inicio) => new([a, b, c], 220, inicio, new(0.95, 0.05, 0));
        var imp = Enumerable.Range(0, 20).Select(i => Fala(1, 0, 0, i * 3)).Concat(Enumerable.Range(0, 20).Select(i => Fala(0, 1, 0, 500 + (i * 3)))).ToList();
        imp.Add(Fala(0.1f, comADeLonge, MathF.Sqrt(0.99f - (comADeLonge * comADeLonge)), 30));

        var (rotulos, _) = Falantes.Agrupar(imp, [.. Enumerable.Repeat(2.0, 40), 0.2]);

        Assert.Equal(rotulos[esperado * 20], rotulos[40]);
    }

    [Theory]
    [InlineData(0.98, true)] // "Super shit?" do Superman, no personagem de uma mulher ausente
    [InlineData(0.02, false)] // "We have to go." de mulher continua com a mulher
    public void Fala_de_genero_contrario_ao_do_personagem_ausente_vai_para_quem_esta_na_cena(double homem, bool muda)
    {
        static Impressao Fala(float a, float b, float c, double inicio, double homem) => new([a, b, c], homem > 0.5 ? 110 : 220, inicio, new(1 - homem, homem, 0));
        var imp = Enumerable.Range(0, 20).Select(i => Fala(1, 0, 0, i * 3, homem > 0.5 ? 0.98 : 0.02)).Concat(Enumerable.Range(0, 20).Select(i => Fala(0, 1, 0, 500 + (i * 3), 0.02))).ToList();
        imp.Add(Fala(0.1f, 0.3f, 0.95f, 30, homem));

        var rotulos = Enumerable.Range(0, 41).Select(i => i is < 20 ? 0 : 1).ToArray();
        Falantes.TrazerParaPresentes(imp, rotulos, [.. Enumerable.Repeat(2.0, 40), 0.66]);

        Assert.Equal(muda ? 0 : 1, rotulos[40]);
    }

    [Fact]
    public void Curtas_parecidas_entre_si_nao_puxam_a_voz_media_de_quem_esta_longe()
    {
        // Superman: as quatro curtas da Lois pesavam tanto quanto as longas da outra mulher e ficavam com ela.
        static Impressao Fala(float a, float b, float c, double inicio) => new([a, b, c], 220, inicio, new(0.95, 0.05, 0));
        var imp = Enumerable.Range(0, 20).Select(i => Fala(1, 0, 0, i * 3)).Concat(Enumerable.Range(0, 5).Select(i => Fala(0, 1, 0, 500 + (i * 3)))).ToList();
        imp.AddRange(Enumerable.Range(0, 5).Select(i => Fala(0.1f, 0.3f, 0.95f, 10 + (i * 5))));

        var (rotulos, _) = Falantes.Agrupar(imp, [.. Enumerable.Repeat(2.0, 25), .. Enumerable.Repeat(0.2, 5)]);

        Assert.All(Enumerable.Range(25, 5), i => Assert.Equal(rotulos[0], rotulos[i]));
    }

    [Fact]
    public void Genero_pelo_quartil_de_baixo_resiste_aos_erros_do_tom_para_cima()
    {
        // O homem do 1º minuto do Malcolm: tom medido de 80 a 277 Hz (mediana acima de 165 Hz).
        double[] tons = [146, 124, 139, 277, 87, 166, 207, 243, 80, 138, 250, 260, 240];
        var imp = tons.Select(t => new Impressao([1, 0, 0], t)).ToList();

        var (_, lista) = Falantes.Agrupar(imp, imp.Select(_ => 2.0).ToList());

        Assert.Equal("male", Assert.Single(lista).Atributos);
    }

    [Theory]
    [InlineData(600.099, new[] { 0.0 }, new[] { 600.099 })] // a sobra de 0,099 s entra no pedaço (o separador falhava nela)
    [InlineData(1500.0, new[] { 0.0, 600, 1200 }, new[] { 600.0, 600, 300 })]
    [InlineData(1203.0, new[] { 0.0, 600 }, new[] { 600.0, 603 })]
    [InlineData(40.0, new[] { 0.0 }, new[] { 40.0 })]
    public void Sobra_curta_do_fundo_entra_no_pedaco_anterior(double duracao, double[] inicios, double[] tamanhos)
    {
        var partes = Dublador.PartesFundo(duracao, 600);

        Assert.Equal(inicios, partes.Select(p => p.Inicio));
        Assert.Equal(tamanhos, partes.Select(p => Math.Round(p.Tamanho, 3)));
    }

    [Theory]
    [InlineData(ModoFundo.Filmes, "5.1", true)]
    [InlineData(ModoFundo.Filmes, "stereo", false)]
    [InlineData(ModoFundo.Sempre, "stereo", true)]
    [InlineData(ModoFundo.Nunca, "5.1", false)]
    public void Fundo_por_padrao_so_em_faixa_com_canal_central(ModoFundo modo, string layout, bool esperado)
    {
        var (dublador, _, _) = Criar(ajustar: o => o.Fundo = modo);

        Assert.Equal(esperado, dublador.ManterFundo(new InfoMidia(30, "mp4", 1, ["eng"], [layout]), 0));
    }

    [Fact]
    public async Task Repeticao_inventada_pelo_reconhecimento_nao_e_dublada_duas_vezes()
    {
        var (dublador, _, _) = Criar();

        var r = await dublador.DublarAsync(
            Pedido(F(48.6, 50.65, "Let's jump into the course.", "Vamos ao curso."), F(50.67, 50.91, "Okay.", "Ok."), F(50.91, 51.05, "Okay.", "Ok."),
                F(54.25, 55.5, "Okay.", "Ok.")),
            null, CancellationToken.None);

        Assert.Equal(["Vamos ao curso.", "Ok.", "Ok."], r.Falas.Select(f => f.Texto)); // o 3º "Okay", 3 s depois, é de verdade
        Assert.Equal(54.25, r.Falas[2].Inicio);
    }

    [Fact]
    public void Trilha_corta_a_fala_que_passa_soma_as_pontas_e_completa_com_silencio()
    {
        var caminho = Path.Combine(_pasta.Caminho, "t.wav");
        using (var t = new TrilhaVoz(caminho, 24000))
        {
            t.Acrescentar(Wav(2), 1, 1.5);
            t.Acrescentar(Wav(1), 2, 5);
            t.Fechar(10);
        }

        var wav = File.ReadAllBytes(caminho);
        Assert.Equal(10, TrilhaVoz.Duracao(wav), 3);
        // A 1ª vai de 1 a 2,5 s (cortada com fade); a 2ª entra em 2 s, sobre o fim da 1ª, e as duas se somam ali.
        short Amostra(double s) => BinaryPrimitives.ReadInt16LittleEndian(wav.AsSpan(44 + ((int)(s * 24000) * 2)));
        Assert.Equal(0, Amostra(0.5));
        Assert.InRange(Amostra(1.2), 999, 1000);
        Assert.Equal(2000, Amostra(2.2));
        Assert.InRange(Amostra(2.499), 1000, 1050);
        Assert.Equal(1000, Amostra(2.9));
        Assert.Equal(0, Amostra(9));
    }

    [Theory]
    [InlineData(@"C:\v\curso.mp4", "pt", @"C:\v\curso.dublado.pt.mp4")]
    [InlineData(@"C:\v\filme.mkv", "en", @"C:\v\filme.dublado.en.mkv")]
    [InlineData(@"C:\v\aula.mp3", "pt", @"C:\v\aula.dublado.pt.m4a")]
    public void Nome_da_saida(string midia, string destino, string esperado) => Assert.Equal(esperado, Dublador.NomeSaida(midia, destino));

    [Fact]
    public async Task Correcao_do_avaliador_chega_na_voz_com_outra_semente_e_a_emocao_e_sem_encurtar()
    {
        // 2ª tentativa da avaliação automática: a 1ª fala foi reprovada (emoção errada) e a encurtada perdeu o sentido.
        const string longa = "Abra o arquivo settings.json e escolha o modelo Claude Sonnet para usar no servidor MCP agora.";
        var adaptador = new FakeAdaptador(_ => "Abra o settings.json e use o Sonnet.");
        var (dublador, voz, _) = Criar(adaptador);
        var pedido = Pedido(
            F(1, 3, "What are you looking at?", "Que que você tá olhando?"),
            F(4, 6.8, "Open the settings.json file and pick Claude Sonnet for the MCP server now.", longa)) with
        {
            Correcoes =
            [
                new CorrecaoFala(0, 0) { Emocao = "angry", Semente = AvaliacaoDublagem.SementeDaTentativa(2) },
                new CorrecaoFala(1, 0) { SemAdaptar = true },
            ],
        };

        var r = await dublador.DublarAsync(pedido, null, CancellationToken.None);

        var primeira = voz.Pedidos.Last(p => p.Texto.StartsWith("Que que", StringComparison.Ordinal));
        Assert.Equal(2000, primeira.Semente);
        Assert.EndsWith("angry", primeira.Instrucao, StringComparison.Ordinal);
        Assert.Equal("angry", r.Falas[0].Emocao);
        Assert.Empty(adaptador.Pedidos); // a fala com sentido trocado não é encurtada de novo
        Assert.Equal(longa, r.Falas[1].Texto);
        Assert.False(r.Falas[1].Encurtada);
    }

    /// <summary>Voz que ri: a semente 3 dá 3 "ha" soprados (como o ator); as outras, um "haaa" cantado.</summary>
    private sealed class VozQueRi : IVozDublagem
    {
        public List<PedidoVoz> Pedidos { get; } = [];

        public string Identificador => "voz-que-ri";

        public Task<byte[]> FalarAsync(PedidoVoz pedido, CancellationToken cancellationToken)
        {
            Pedidos.Add(pedido);
            var x = pedido.Semente == 3 ? RisadaTests.Has(3, comTom: false, semente: 7) : RisadaTests.Has(1, comTom: true);
            return Task.FromResult(VozGerada.Escrever(x, 24000));
        }
    }

    [Fact]
    public async Task Risada_do_ator_e_gerada_na_voz_dublada_e_fica_a_mais_parecida()
    {
        var voz = new VozQueRi();
        var (dublador, _, _) = Criar(ajustar: o => o.Emocao = true, outraVoz: voz);
        var ator = RisadaTests.Has(3, comTom: false, taxa: 44100);
        var original = new Dublador.RisadaOriginal(10.2, 10.9, VozGerada.Escrever(ator, 44100), -30, 0.93);
        List<Dublador.Unidade> unidades = [new([0], 8, 10, "Hi.", "Oi.", null)];

        var risadas = await dublador.RisadasAsync(
            [original], unidades, _ => new Dublador.Referencia(Wav(2), "Olá, tudo bem."), [4], new Dublador.MedidasFalas([null], [-20]),
            [Wav(1)], "pt", CancellationToken.None);

        Assert.Equal(Risada.Sementes, voz.Pedidos.Count);
        Assert.All(voz.Pedidos, p =>
        {
            Assert.Equal("[laughter]", p.Texto);
            Assert.Equal("Olá, tudo bem.", p.TextoReferencia);
            Assert.Equal("portuguese accent", p.Instrucao);
            Assert.InRange(p.Duracao!.Value, 0.4, 0.6); // a duração ativa medida na risada do ator
        });
        var r = Assert.Single(risadas);
        Assert.Equal(10.2, r.Inicio);
        Assert.Equal(3, r.Ajuste.Semente);
        Assert.Equal(4, r.Ajuste.Falante);
        Assert.Equal(3, r.Ajuste.Escolhida!.Ha);
        Assert.Equal(3, r.Ajuste.Original!.Ha);
    }

    [Fact]
    public async Task Risada_clona_a_fala_dublada_do_mesmo_personagem_mais_perto()
    {
        var voz = new VozQueRi();
        var (dublador, _, _) = Criar(ajustar: o => o.Emocao = true, outraVoz: voz);
        var original = new Dublador.RisadaOriginal(10.2, 10.9, VozGerada.Escrever(RisadaTests.Has(3, comTom: false, taxa: 44100), 44100), -30, 0.93);
        List<Dublador.Unidade> unidades =
        [
            new([0], 2, 4, "A.", "Fala longe.", null), new([1], 5, 7, "B.", "Fala da outra.", null), new([2], 8, 10, "C.", "Fala curta.", null),
        ];

        // A 3ª (mais perto) tem 1 s, curta para referência; a 2ª é de outro personagem: fica a 1ª.
        await dublador.RisadasAsync(
            [original], unidades, _ => new Dublador.Referencia(Wav(2), "Amostra."), [4, 7, 4], null, [Wav(2), Wav(3), Wav(1)], "pt", CancellationToken.None);

        Assert.All(voz.Pedidos, p => Assert.Equal("Fala longe.", p.TextoReferencia));
    }

    [Fact]
    public async Task Sem_risada_gerada_fica_a_do_ator_na_taxa_da_trilha()
    {
        var (dublador, voz, _) = Criar(ajustar: o => o.Emocao = true);
        var original = new Dublador.RisadaOriginal(10.2, 10.9, VozGerada.Escrever(RisadaTests.Has(3, comTom: false, taxa: 44100), 44100), -30, 0.93);

        // Sem amostra do personagem (referência vazia), não há com que gerar.
        var risadas = await dublador.RisadasAsync(
            [original], [new([0], 8, 10, "Hi.", "Oi.", null)], _ => null, null, null, [Wav(1)], "pt", CancellationToken.None);

        Assert.Empty(voz.Pedidos);
        var r = Assert.Single(risadas);
        Assert.Null(r.Ajuste.Semente);
        Assert.Equal(24000, VozGerada.Amostras(r.Wav).Taxa);
        Assert.InRange(TrilhaVoz.Duracao(r.Wav), 0.7, 0.85);
    }
}

public sealed class ClienteDubladorTests
{
    [Theory]
    [InlineData(false, 0.7, 0.2)] // desligado: as chances cruas do modelo
    [InlineData(true, 0.27, 0.63)] // ligado: P(homem) calibrada 0,7, a criança (0,1) fica como estava
    public async Task Genero_calibrado_so_com_a_opcao(bool calibrado, double mulher, double homem)
    {
        var handler = new FakeHttpHandler((_, _) => new HttpResponseMessage(System.Net.HttpStatusCode.OK)
        {
            Content = new StringContent("""{"vetor": [1], "f0": 200, "genero": {"mulher": 0.7, "homem": 0.2, "crianca": 0.1}, "homem_calibrado": 0.7}"""),
        });
        var cliente = new ClienteDublador(
            new HttpClient(handler) { BaseAddress = new Uri("http://dublador.test:8003/") },
            Microsoft.Extensions.Options.Options.Create(new OpcoesDublagem { GeneroCalibrado = calibrado }));

        var g = (await cliente.ImpressaoAsync([1], CancellationToken.None)).Genero!;

        Assert.Equal(mulher, g.Mulher, 3);
        Assert.Equal(homem, g.Homem, 3);
        Assert.Equal(0.1, g.Crianca, 3);
    }

    [Fact]
    public async Task Manda_o_pedido_com_tamanho_conhecido_e_devolve_o_wav()
    {
        string? corpo = null;
        long? tamanho = null;
        var handler = new FakeHttpHandler((req, texto) =>
        {
            corpo = texto;
            tamanho = req.Content!.Headers.ContentLength;
            return new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new ByteArrayContent(DublagemDubladorTests.Wav(1)) };
        });
        var cliente = new ClienteDublador(
            new HttpClient(handler) { BaseAddress = new Uri("http://dublador.test:8003/") },
            Microsoft.Extensions.Options.Options.Create(new OpcoesDublagem()));

        var wav = await cliente.FalarAsync(new PedidoVoz("Olá.", "pt", [1, 2], "Hi.", 1.23456), CancellationToken.None);

        Assert.Equal(48044, wav.Length);
        Assert.NotNull(tamanho);
        using var json = System.Text.Json.JsonDocument.Parse(corpo!);
        Assert.Equal("Olá.", json.RootElement.GetProperty("texto").GetString());
        Assert.Equal(1.235, json.RootElement.GetProperty("duracao").GetDouble());
        Assert.Equal("AQI=", json.RootElement.GetProperty("referencia").GetString());
        Assert.Equal("edwixx/omnivoice-brpt-v15", json.RootElement.GetProperty("modelo").GetString());
        Assert.False(json.RootElement.TryGetProperty("curva", out _)); // sem curva, o campo nem vai
    }

    [Fact]
    public async Task Manda_a_curva_do_ator_sem_o_progresso_vazio()
    {
        string? corpo = null;
        var handler = new FakeHttpHandler((_, texto) =>
        {
            corpo = texto;
            return new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new ByteArrayContent(DublagemDubladorTests.Wav(1)) };
        });
        var cliente = new ClienteDublador(
            new HttpClient(handler) { BaseAddress = new Uri("http://dublador.test:8003/") },
            Microsoft.Extensions.Options.Options.Create(new OpcoesDublagem()));
        var curva = new CurvaAtuacao([1.5, null, -2], [0, null, -3.5], [], [false, true, false]);

        await cliente.FalarAsync(new PedidoVoz("Olá.", "pt", [1, 2], "Hi.", null) { Curva = curva }, CancellationToken.None);

        using var json = System.Text.Json.JsonDocument.Parse(corpo!);
        var c = json.RootElement.GetProperty("curva");
        Assert.Equal("[1.5,null,-2]", c.GetProperty("st").GetRawText());
        Assert.Equal("[0,null,-3.5]", c.GetProperty("db").GetRawText());
        Assert.Equal("[0,1,0]", c.GetProperty("pausa").GetRawText());
        Assert.False(c.TryGetProperty("prog", out _)); // o v17 treinou sem o progresso: vazio não vai
        Assert.False(c.TryGetProperty("hnr", out _)); // sem a qualidade da voz (v18), nem vai
        Assert.False(c.TryGetProperty("nivel", out _)); // nem o nível da fala (v22)

        await cliente.FalarAsync(new PedidoVoz("Olá.", "pt", [1, 2], "Hi.", null) { Curva = curva with { Esforco = [1, null, 2], Hnr = [-3, null, 0], Tremor = [0.1, null, 0], Nivel = -2.5 } }, CancellationToken.None);

        using var comQualidade = System.Text.Json.JsonDocument.Parse(corpo!);
        Assert.Equal("[-3,null,0]", comQualidade.RootElement.GetProperty("curva").GetProperty("hnr").GetRawText());
        Assert.Equal("[1,null,2]", comQualidade.RootElement.GetProperty("curva").GetProperty("incl").GetRawText());
        Assert.Equal(-2.5, comQualidade.RootElement.GetProperty("curva").GetProperty("nivel").GetDouble());
    }
}
