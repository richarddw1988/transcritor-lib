using Microsoft.Extensions.DependencyInjection;
using Transcritor.Arquivo;
using Transcritor.Captura;
using Transcritor.Core;
using Transcritor.Core.Atuacao;
using Transcritor.Core.Contratos;
using Transcritor.Core.Modelos;
using Transcritor.Dicionario;
using Transcritor.Core.Legendas;
using Transcritor.Dublagem;
using Transcritor.TempoReal;
using Transcritor.Traducao;

namespace Transcritor.Tests;

/// <summary>
/// Os exemplos da seção 5 de docs/manual.md. Se a API mudar e este arquivo não compilar,
/// atualize o manual junto. O único teste confere que o registro no DI resolve tudo.
/// </summary>
public class ExemplosDoManualTests
{
    [Fact]
    public void Registro_do_manual_resolve_todos_os_servicos()
    {
        var services = new ServiceCollection();
        services.AddTranscritorArquivo();
        services.AddTranscritorTraducao();
        services.AddTranscritorTempoReal();
        services.AddTranscritorCaptura();
        services.AddTranscritorDublagem();
        services.AddTranscritorTraducao(o => o.OllamaUrl = new Uri("http://outra-maquina:11434"));
        services.AddTranscritorArquivo(o => o.Vocabulario = "Speaches, WhisperLiveKit");
        services.AddTranscritorTraducao(o =>
            o.Glossario.Add(new EntradaGlossario { Origem = "en", Termo = "Giant Peach", Traducao = "Pêssego Gigante" }));
        using var sp = services.BuildServiceProvider();

        Assert.NotNull(sp.GetRequiredService<ITranscritorArquivo>());
        Assert.NotNull(sp.GetRequiredService<ITradutor>());
        Assert.NotNull(sp.GetRequiredService<ITranscritorTempoReal>());
        Assert.NotNull(sp.GetRequiredService<IAnalisadorSentido>());
        Assert.NotNull(sp.GetRequiredService<ICorretorTranscricao>());
        Assert.NotNull(sp.GetRequiredService<IFabricaFonteAudio>());
        Assert.NotNull(sp.GetRequiredService<IDublador>());
        Assert.NotNull(sp.GetRequiredService<IAvaliacaoDublagem>());
        Assert.NotNull(sp.GetRequiredService<IMedidorVoz>());
    }

    // Só precisa compilar (seção 5.8, mapa de atuação).
    internal static void MapaAtuacao(IReadOnlyList<double?> tons, IReadOnlyList<double> niveis)
    {
        // quadros de 40 ms: tom em semitons absolutos (12·log2 Hz; null sem voz) e nível em dBFS, medidos fora (Praat, librosa)
        var quadros = new QuadrosVoz(tons, niveis);
        PalavraTempo[] palavras = [new("eu", 0.0, 0.3), new("falei", 0.3, 0.8), new("não", 1.2, 2.0)]; // relativos à fala
        AtuacaoFala a = MapaDeAtuacao.Construir(quadros, palavras, new NormalPersonagem(TomSemitons: 90, NivelDb: -30));
        Console.WriteLine($"{a.Instrucoes.TextoEnfase} | {a.Interpretacao.Comportamento} ({a.Interpretacao.ConfiancaComportamento:F2})");
    }

    // Só precisa compilar (seção 5.8, intenção pragmática).
    internal static void IntencaoAtuacao(QuadrosVoz quadros, PalavraTempo[] palavras, IReadOnlyDictionary<string, double> emocoes)
    {
        var pistas = new PistasIntencaoTexto(ChanceNaoLiteral: 0.8, Sugerida: IntencaoPragmatica.Sarcasmo, ValenciaLiteral: 0.9);
        AtuacaoFala comIntencao = MapaDeAtuacao.Construir(quadros, palavras, new NormalPersonagem(90, -30), emocoes, pistas);
        Console.WriteLine($"{comIntencao.Intencao.Tipo} ({comIntencao.Intencao.Nivel}): {string.Join("; ", comIntencao.Intencao.Pistas)}");
        var comTrechos = comIntencao with
        {
            Trechos = [new TrechoAtuacao("eu falei", 0, 1, 0.0, 0.8) { Emocoes = new Dictionary<string, int> { ["raiva"] = 3 }, ExpressaoVocal = ["Voz elevada"], Intensidade = 3 }],
        };
        Console.WriteLine(comTrechos.Trechos.Count);
    }

    // Só precisa compilar (seção 5.8, intenção pelo texto com o gemma3-intencao).
    internal static async Task<AtuacaoFala> IntencaoPeloTexto(
        IServiceProvider sp, ResultadoTranscricao transcricao, int i, QuadrosVoz quadros, PalavraTempo[] palavras, CancellationToken ct)
    {
        var analisador = sp.GetRequiredService<IAnalisadorIntencao>();
        IntencaoTexto texto = await analisador.AnalisarAsync(PedidoIntencao.DasFrases(transcricao.Frases, i), ct);
        Console.WriteLine($"{texto.Tipo} {texto.ChanceNaoLiteral:F2} ({texto.Confianca})");
        if (analisador is IDescarregavel d)
        {
            await d.DescarregarAsync(ct); // tira o modelo da GPU antes do dublador
        }

        return MapaDeAtuacao.Construir(quadros, palavras, new NormalPersonagem(90, -30), pistasTexto: texto.Pistas);
    }

    // Só precisa compilar (seção 5.7, app que toca a dublagem).
    internal static async Task<bool> PodeTocarSozinho(string midia, CancellationToken ct)
    {
        var avaliacao = File.Exists(JsonDublagem.CaminhoAvaliacao(midia))
            ? await JsonDublagem.LerAvaliacaoAsync(JsonDublagem.CaminhoAvaliacao(midia), ct)
            : null;
        bool podeTocarSozinho = avaliacao?.Liberada == true; // nenhum defeito medido (com ou sem a emoção avaliada)
        bool avisarEmocao = avaliacao?.EmocaoAvaliada != true; // mostre "naturalidade e emoção não avaliadas" junto do player
        Console.WriteLine(avisarEmocao ? "Emoção não avaliada" : "Aprovada");
        return podeTocarSozinho;
    }

    // Só precisa compilar (seção 5.7, avaliar uma dublagem gravada).
    internal static async Task AvaliarGravada(IServiceProvider sp, CancellationToken ct)
    {
        var falas = await JsonDublagem.LerFalasAsync(@"C:\videos\filme.dublado.pt.mkv.dublagem.json", ct);
        ResultadoAvaliacao a = await sp.GetRequiredService<IAvaliacaoDublagem>().AvaliarAsync(
            new PedidoAvaliacao(@"C:\videos\filme.mkv", @"C:\videos\filme.dublado.pt.mkv", "en", "pt", falas), null, ct);
        // a.Liberada: passou na parte acústica e na fidelidade; a.Aprovada só com a emoção avaliada por um modelo validado.
        Console.WriteLine($"{a.Situacao} {a.Geral} {a.Motivo}");
    }

    // Só precisa compilar (seção 5.1, legenda).
    internal static async Task Legenda(CancellationToken ct)
    {
        var transcricao = await JsonTranscricao.LerAsync(@"C:\videos\curso.mp4.transcricao.json", ct);
        var itens = LegendaSrt.Montar(transcricao, traducao: true);
        await File.WriteAllTextAsync(@"C:\videos\curso.pt.srt", LegendaSrt.Srt(itens), ct);
        var lidas = LegendaSrt.Ler(await File.ReadAllTextAsync(@"C:\videos\curso.en.srt", ct));
        _ = lidas.Select(LegendaSrt.TextoFalado);
    }

    // Só precisa compilar (seção 5.7).
    internal static async Task Dublagem(IServiceProvider sp, CancellationToken ct)
    {
        var transcritor = sp.GetRequiredService<ITranscritorArquivo>();
        var dublador = sp.GetRequiredService<IDublador>();
        ResultadoTranscricao r = await transcritor.ProcessarAsync(@"C:\videos\curso.mp4", Saida.Portugues, null, ct);
        ResultadoDublagem d = await dublador.DublarAsync(new PedidoDublagem(@"C:\videos\curso.mp4", r, "pt"), null, ct);
        foreach (var fala in d.Falas.Where(f => f.Cortada || f.Atraso > 0.3))
        {
            Console.WriteLine($"[{fala.Inicio:F1}] {fala.Texto} (aceleração {fala.Aceleracao:F2}, atraso {fala.Atraso:F2} s)");
        }

        Console.WriteLine(d.Midia);

        // Personagens que a impressão de voz separou (a mesma pessoa gritando).
        var midia = @"C:\videos\curso.mp4";
        _ = await dublador.DublarAsync(new PedidoDublagem(midia, r, "pt") { MesmosPersonagens = [MesmoPersonagem.Ler("5:48=0:07")] }, null, ct);
    }

    // Só precisa compilar (seção 5.1).
    internal static async Task Arquivo(IServiceProvider sp, CancellationToken ct)
    {
        var transcritor = sp.GetRequiredService<ITranscritorArquivo>();
        var progresso = new Progress<ProgressoProcessamento>(p => Console.WriteLine($"{p.Etapa} {p.Percentual:F0}%"));
        ResultadoTranscricao r = await transcritor.ProcessarAsync(@"C:\videos\aula.mp4", Saida.Ambos, progresso, ct);
        foreach (var frase in r.Frases)
        {
            Console.WriteLine($"[{frase.Inicio:F1}] {frase.Texto} → {frase.Traducao}");
        }

        IReadOnlyList<ResultadoTranscricao> lote = await transcritor.ProcessarLoteAsync(
            [@"C:\videos\aula1.mp4", @"C:\videos\aula2.mp4"], Saida.Ambos, progresso, ct);
        Console.WriteLine(lote.Count);

        await File.WriteAllTextAsync(OpcoesArquivo.CaminhoVocabularioAoLado(@"C:\videos\aula.mp4"), "Dona Chica\nLuis Barcellos\nNAudio", ct);

        _ = await JsonTranscricao.LerAsync(@"C:\videos\aula.mp4.transcricao.json", ct);
    }

    // Seção 5.2.
    internal static async Task Traducao(IServiceProvider sp, CancellationToken ct)
    {
        var tradutor = sp.GetRequiredService<ITradutor>();
        string frase = await tradutor.TraduzirFraseAsync(
            new PedidoTraducaoFrase("O banco fecha às quatro.", "pt", "en", Anteriores: ["Preciso pagar contas."], Seguintes: []), ct);
        string palavra = await tradutor.TraduzirPalavraAsync(
            new PedidoTraducaoPalavra("banco", Frase: "O banco foi pintado de azul.", Origem: "pt", Destino: "en", TraducaoDaFrase: "The bench was painted blue."), ct);
        Console.WriteLine(frase + palavra);
    }

    // Seção 5.3.
    internal static async Task TempoReal(IServiceProvider sp)
    {
        var tempoReal = sp.GetRequiredService<ITranscritorTempoReal>();
        using var parar = new CancellationTokenSource();
        var sessao = new OpcoesSessaoTempoReal(Idioma: "pt", Contexto: "Dona Chica, Luis Barcellos");
        await foreach (var e in tempoReal.IniciarAsync(Fonte.Microfone, Saida.Ambos, sessao, parar.Token))
        {
            if (e.Tipo == TipoEvento.Aguardando)
            {
                Console.WriteLine($"Aguarde: {e.Texto}");
                continue;
            }

            Console.WriteLine($"{e.Tipo} #{e.Id} {e.Texto} {e.Traducao}");
        }

        bool? noAr = await sp.GetRequiredService<GerenciadorTempoReal>().ConteinerNoArAsync(parar.Token);
        Console.WriteLine(noAr);

        await using var wav = new FonteAudioWav(@"C:\teste.wav");
        await foreach (var e in tempoReal.IniciarAsync(wav, Saida.Portugues, sessao, parar.Token))
        {
            Console.WriteLine(e.Texto);
        }
    }

    // Seção 5.4.
    internal static async Task Dicionario(CancellationToken ct)
    {
        using var dicionario = DicionarioSqlite.Abrir(@"dados\dicionario\dicionario.db");
        IReadOnlyList<Verbete> sentidos = dicionario.Procurar("gave", origem: "en", destino: "pt");
        foreach (var v in sentidos)
        {
            Console.WriteLine($"{v.Termo} ({v.Classe}): {v.Traducao} [{v.Sentido}] {v.Lema} {v.Tipo}");
        }

        IReadOnlyList<string> homofonos = dicionario.Homofonos("cela", "pt");
        Console.WriteLine($"{dicionario.TemHomofonos} {string.Join(", ", homofonos)} {dicionario.PosicaoFrequencia("nibbled", "en")}");

        ResumoImportacao resumo = await ImportadorWiktionary.ImportarAsync(
            @"dados\dicionario\kaikki-en.jsonl.gz", @"dados\dicionario\kaikki-pt.jsonl.gz", @"dados\dicionario\dicionario.db",
            new ListasFrequencia(@"dados\dicionario\en_50k.txt", @"dados\dicionario\pt_br_50k.txt"), cancellationToken: ct);
        Console.WriteLine($"{resumo.TamanhoBytes} {resumo.Homofonos}");
    }

    // Seção 5.5.
    internal static async Task Correcao(IServiceProvider sp, CancellationToken ct)
    {
        var corretor = sp.GetRequiredService<ICorretorTranscricao>();
        IReadOnlyList<Correcao> trocas = await corretor.CorrigirAsync(
            new PedidoCorrecao("The night rode through the forest.".Split(' '), "en", Anteriores: [], Seguintes: []), ct);
        foreach (var t in trocas)
        {
            Console.WriteLine($"{t.Indice}: {t.Ouvida} → {t.Corrigida} {t.Homofono}");
        }

        var palavra = new Palavra("knight", 0.3, 0.6, Confianca: 0.51, Ouvida: "night");
        Console.WriteLine(palavra.Ouvida);
    }
}
