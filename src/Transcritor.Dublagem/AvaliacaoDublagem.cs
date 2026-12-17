using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;
using Transcritor.Arquivo.Midia;
using Transcritor.Arquivo.Separacao;
using Transcritor.Core;
using Transcritor.Core.Contratos;
using Transcritor.Core.Erros;
using Transcritor.Core.Modelos;

namespace Transcritor.Dublagem;

/// <summary>
/// Avaliação automática de uma dublagem gravada, só com ferramentas locais e sem modelo de linguagem ouvindo: separa a
/// voz do ator e a dublada da música (ou usa a trilha da voz que o <c>dublar</c> guardou), recorta cada fala nas duas e
/// mede, uma etapa por vez para os modelos não disputarem a GPU:
/// <list type="number">
/// <item>naturalidade (UTMOS), tom, intensidade e pausas da dublada e do ator (<see cref="IMedidorVoz"/>);</item>
/// <item>gênero e timbre da voz (<see cref="IImpressaoVoz"/>, o modelo do dublador);</item>
/// <item>o que a voz dublada diz (<see cref="IMotorTranscricao"/>, o Whisper) contra o texto;</item>
/// <item>se o texto dublado tem o sentido do original (<see cref="IAdaptadorDublagem.ConferirSentidoAsync"/>, só texto);</item>
/// <item>a emoção, só com um <see cref="IAvaliadorEmocao"/> validado (nenhum por padrão).</item>
/// </list>
/// As notas saem de <see cref="CriterioAvaliacao"/> e a aprovação de <see cref="Julgar"/>. Cada medida fica em cache pelo
/// áudio e pelo texto: na tentativa seguinte, só as falas que mudaram são medidas de novo.
/// </summary>
internal sealed class AvaliacaoDublagem(
    IMedidorVoz medidor,
    IConversorMidia conversor,
    FfmpegDublagem ffmpeg,
    IOptions<OpcoesDublagem> opcoes,
    ISeparadorVoz? separador = null,
    IImpressaoVoz? impressao = null,
    IMotorTranscricao? transcricao = null,
    IAdaptadorDublagem? adaptador = null,
    IAvaliadorEmocao? emocao = null) : IAvaliacaoDublagem
{
    /// <summary>Taxa do áudio medido (o UTMOS, o Whisper e o ECAPA trabalham a 16 kHz).</summary>
    internal const int Taxa = 16000;

    /// <summary>Taxa que o separador recebe (o Demucs trabalha a 44,1 kHz).</summary>
    private const int TaxaSeparador = 44100;

    /// <summary>Voz mais curta que isto (s) não entra na comparação de timbre: o ECAPA precisa de ~1 s.</summary>
    internal const double VozMinimaTimbre = 1.0;

    /// <summary>
    /// Fala mais curta que isto (s) não é julgada pelo timbre (só entra na média do personagem). Medido nas vozes reais do
    /// Superman e do Derry (2026-12-16), com a mesma conta: de 0,95 a 1,3 s, 41 das 80 falas do próprio ator ficavam abaixo de
    /// <see cref="CriterioAvaliacao.TimbreMinimo"/>; de 1,3 a 1,8 s, 17 de 58; de 1,8 s em diante, 3 de 73.
    /// </summary>
    internal const double FalaMinimaTimbre = 1.8;

    /// <summary>Versão do pedido de sentido (entra na chave do cache).</summary>
    private const int VersaoSentido = 1;

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private readonly OpcoesDublagem _opcoes = opcoes.Value;

    /// <summary>O que mediu, para saber o que se calibrou.</summary>
    internal string Juiz => string.Join(
        " + ",
        new[]
        {
            medidor.Identificador, impressao is null ? null : "ecapa+genero", transcricao?.Identificador, adaptador is null ? null : "sentido",
            emocao?.Identificador, $"criterio{CriterioAvaliacao.Versao}",
        }.Where(x => x is not null));

    public async Task<ResultadoAvaliacao> AvaliarAsync(
        PedidoAvaliacao pedido, IProgress<ProgressoProcessamento>? progresso, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        var o = _opcoes.Avaliacao;
        var falas = pedido.Falas;
        var info = await conversor.ObterInfoAsync(pedido.Midia, cancellationToken).ConfigureAwait(false);
        var faixa = Dublador.Faixa(info, Idiomas.Normalizar(pedido.Origem));
        var pasta = Path.Combine(Path.GetTempPath(), "transcritor-avaliacao-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(pasta);
        progresso?.Report(new(EtapaProcessamento.AvaliandoDublagem, 0));
        try
        {
            var original = await VozAsync(pedido.Midia, faixa, info.Duracao, "original", pasta, cancellationToken).ConfigureAwait(false);
            var dublada = pedido.VozDublada is { } so && File.Exists(so)
                ? await PcmAsync(so, 0, pasta, "dublada", cancellationToken).ConfigureAwait(false)
                : await VozAsync(pedido.Dublada, 0, info.Duracao, "dublada", pasta, cancellationToken).ConfigureAwait(false);
            if (separador is IDescarregavel s)
            {
                await s.DescarregarAsync(cancellationToken).ConfigureAwait(false);
            }

            var trechosDublados = new byte[falas.Count][];
            var trechosOriginais = new byte[falas.Count][];
            for (var i = 0; i < falas.Count; i++)
            {
                var f = falas[i];
                var (deDublada, ateDublada) = JanelaDublada(falas, i, o.Margem);
                trechosDublados[i] = Trecho(dublada, deDublada, ateDublada);
                var (de, ate) = JanelaOriginal(falas, i, o.Margem);
                trechosOriginais[i] = Trecho(original, de, ate);
            }

            var medidas = await MedirAsync(trechosDublados, trechosOriginais, progresso, cancellationToken).ConfigureAwait(false);
            var (mulherDublada, mulherOriginal, timbre) = await VozesAsync(falas, trechosDublados, trechosOriginais, medidas, cancellationToken)
                .ConfigureAwait(false);
            var transcritos = await TranscreverAsync(falas, trechosDublados, medidas, pedido.Destino, pasta, cancellationToken).ConfigureAwait(false);
            var sentidos = await SentidosAsync(falas, pedido.Origem, pedido.Destino, cancellationToken).ConfigureAwait(false);
            var emocoes = await EmocoesAsync(trechosOriginais, trechosDublados, cancellationToken).ConfigureAwait(false);

            var notas = new NotasFala?[falas.Count];
            for (var i = 0; i < falas.Count; i++)
            {
                if (medidas[i].Dublada is null)
                {
                    continue;
                }

                var silabas = CriterioAvaliacao.Silabas(falas[i].Texto);
                // Com outra pessoa falando por cima (EncaixeTempo.SobreposicaoMaxima), o trecho tem as duas vozes: timbre e
                // gênero seriam da mistura.
                var cruzada = Cruzada(falas, i);
                if (cruzada && i + 1 < falas.Count && transcritos[i] is { } comVizinha)
                {
                    transcritos[i] = CriterioAvaliacao.SemVizinha(comVizinha, falas[i].Texto, falas[i + 1].Texto);
                }

                var m = new MedidasFala
                {
                    Dublada = medidas[i].Dublada,
                    Original = medidas[i].Original,
                    Transcrito = transcritos[i],
                    Concordancia = transcritos[i] is { } t ? CriterioAvaliacao.Concordancia(t, falas[i].Texto, falas[i].Original) : null,
                    SentidoIgual = sentidos[i],
                    SilabasPorSegundo = medidas[i].Dublada!.VozSegundos > 0 ? Math.Round(silabas / medidas[i].Dublada!.VozSegundos, 2) : null,
                    MulherDublada = cruzada ? null : mulherDublada[i],
                    MulherOriginal = mulherOriginal[i],
                    Timbre = cruzada ? null : timbre[i],
                    QuedaFinal = pedido.VozDublada is null ? null : QuedaFinal(dublada, falas, i),
                };
                notas[i] = CriterioAvaliacao.Notas(falas[i], m, emocoes[i]);
            }

            progresso?.Report(new(EtapaProcessamento.AvaliandoDublagem, 100));
            return Julgar(falas, notas, o.NotaMinima, pedido.Tentativa, Juiz);
        }
        finally
        {
            try
            {
                Directory.Delete(pasta, recursive: true);
            }
            catch (IOException)
            {
            }
        }
    }

    /// <summary>Índice depois da última parte da frase que começa em <paramref name="i"/> (só ela, se não foi dividida).</summary>
    internal static int FimDaFrase(IReadOnlyList<FalaDublada> falas, int i)
    {
        var ate = i + 1;
        while (falas[i].Parte > 0 && ate < falas.Count && falas[ate].Parte > falas[ate - 1].Parte && falas[ate].Frases.SequenceEqual(falas[i].Frases))
        {
            ate++;
        }

        return ate;
    }

    /// <summary>
    /// Onde a fala está na dublada, com a margem sem entrar nas vizinhas que não se cruzam com ela: em "Eles vão voltar?"
    /// (Derry, 3:44) a margem pegava 0,15 s do "Ah" do homem que responde, o Whisper ouvia "Vão." a mais e o gênero saía de homem.
    /// </summary>
    internal static (double De, double Ate) JanelaDublada(IReadOnlyList<FalaDublada> falas, int i, double margem)
    {
        var f = falas[i];
        var (de, ate) = (f.Inicio - margem, f.Fim + margem);
        if (i > 0 && falas[i - 1].Fim <= f.Inicio + 0.001)
        {
            de = Math.Max(de, Math.Min(f.Inicio, falas[i - 1].Fim));
        }

        if (i + 1 < falas.Count && falas[i + 1].Inicio >= f.Fim - 0.001)
        {
            ate = Math.Min(ate, Math.Max(f.Fim, falas[i + 1].Inicio));
        }

        return (de, ate);
    }

    /// <summary>
    /// Onde a fala está no áudio original, sem entrar na fala seguinte: a dublada que atrasa empurra o fim da anterior, e o
    /// trecho do ator pegava o começo da outra pessoa ("No, no." do Superman, 2:15, levava o "Now" da fala seguinte e o
    /// gênero saía do vizinho).
    /// </summary>
    internal static (double De, double Ate) JanelaOriginal(IReadOnlyList<FalaDublada> falas, int i, double margem)
    {
        var f = falas[i];
        var (inicio, fim) = (f.Inicio - f.Atraso, f.Fim - f.Atraso);
        if (i + 1 < falas.Count && falas[i + 1].Inicio - falas[i + 1].Atraso is var seguinte && seguinte > inicio + 0.2 && seguinte < fim + margem)
        {
            return (inicio - margem, seguinte);
        }

        return (inicio - margem, fim + margem);
    }

    /// <summary>A fala divide mais de 0,05 s com a anterior ou com a seguinte.</summary>
    internal static bool Cruzada(IReadOnlyList<FalaDublada> falas, int i) =>
        (i > 0 && falas[i - 1].Fim > falas[i].Inicio + 0.05) || (i + 1 < falas.Count && falas[i].Fim > falas[i + 1].Inicio + 0.05);

    /// <summary>
    /// A voz de uma faixa a 16 kHz, sem a música e os efeitos (pelo separador; sem ele, a faixa misturada). A voz do
    /// original fica em cache: é a mesma em todas as tentativas.
    /// </summary>
    private async Task<short[]> VozAsync(string midia, int faixa, double duracao, string nome, string pasta, CancellationToken cancellationToken)
    {
        if (separador is null)
        {
            return await PcmAsync(midia, faixa, pasta, nome, cancellationToken).ConfigureAwait(false);
        }

        var arquivo = new FileInfo(midia);
        var chave = Hash($"{separador.Identificador}|{arquivo.FullName}|{arquivo.Length}|{arquivo.LastWriteTimeUtc.Ticks}|{faixa}");
        var cache = Path.Combine(PastaCache, "voz", chave + ".wav");
        if (!File.Exists(cache))
        {
            var entrada = Path.Combine(pasta, nome + "-mistura.wav");
            var wav = await ffmpeg.RecortarAsync(midia, faixa, 0, duracao + 1, TaxaSeparador, 1, entrada + ".tmp", cancellationToken).ConfigureAwait(false);
            await File.WriteAllBytesAsync(entrada, wav, cancellationToken).ConfigureAwait(false);
            Directory.CreateDirectory(Path.GetDirectoryName(cache)!);
            await separador.SepararAsync(entrada, cache + ".tmp", null, cancellationToken).ConfigureAwait(false);
            File.Move(cache + ".tmp", cache, overwrite: true);
            File.Delete(entrada);
        }

        return await PcmAsync(cache, 0, pasta, nome, cancellationToken).ConfigureAwait(false);
    }

    private async Task<short[]> PcmAsync(string midia, int faixa, string pasta, string nome, CancellationToken cancellationToken)
    {
        var pcm = Path.Combine(pasta, nome + ".pcm");
        await ffmpeg.ExtrairPcmAsync(midia, faixa, Taxa, false, pcm, cancellationToken).ConfigureAwait(false);
        var bytes = await File.ReadAllBytesAsync(pcm, cancellationToken).ConfigureAwait(false);
        File.Delete(pcm);
        var amostras = new short[bytes.Length / 2];
        for (var i = 0; i < amostras.Length; i++)
        {
            amostras[i] = BinaryPrimitives.ReadInt16LittleEndian(bytes.AsSpan(i * 2));
        }

        return amostras;
    }

    /// <summary>
    /// Queda final (<see cref="VozGerada.QuedaFinal"/>) de uma fala na trilha da voz, até 0,3 s depois dela sem entrar na
    /// seguinte. Na voz separada da mistura a sala e o resto do fundo esticam a queda, e a medida não é a mesma.
    /// </summary>
    internal static double? QuedaFinal(short[] voz, IReadOnlyList<FalaDublada> falas, int i)
    {
        var f = falas[i];
        var seguinte = falas.Where((g, k) => k != i && g.Inicio > f.Inicio).Select(g => g.Inicio).DefaultIfEmpty(double.MaxValue).Min();
        var de = (int)Math.Clamp(f.Inicio * Taxa, 0, voz.Length);
        var ate = (int)Math.Clamp(Math.Min(f.Fim + 0.3, seguinte) * Taxa, de, voz.Length);
        return VozGerada.QuedaFinal(voz.AsSpan(de, ate - de), Taxa, isolada: false);
    }

    /// <summary>WAV 16 kHz de um trecho (o que passar das pontas fica de fora).</summary>
    internal static byte[] Trecho(short[] amostras, double inicio, double fim)
    {
        ArgumentNullException.ThrowIfNull(amostras);
        var de = (int)Math.Clamp(Math.Floor(inicio * Taxa), 0, amostras.Length);
        var ate = (int)Math.Clamp(Math.Ceiling(fim * Taxa), de, amostras.Length);
        return VozGerada.Escrever(amostras.AsSpan(de, ate - de), Taxa);
    }

    /// <summary>Etapa 1: UTMOS e medidas do sinal, da dublada e do ator, fala por fala.</summary>
    private async Task<(MedidasAudio? Dublada, MedidasAudio? Original)[]> MedirAsync(
        byte[][] dublados, byte[][] originais, IProgress<ProgressoProcessamento>? progresso, CancellationToken cancellationToken)
    {
        var saida = new (MedidasAudio?, MedidasAudio?)[dublados.Length];
        try
        {
            for (var i = 0; i < dublados.Length; i++)
            {
                var chave = Hash(medidor.Identificador, dublados[i], originais[i]);
                var par = await CacheAsync<MedidasAudio[]>("medidas", chave, async () =>
                    [.. await medidor.MedirAsync([new AudioParaMedir(dublados[i], true), new AudioParaMedir(originais[i], false)], cancellationToken)
                        .ConfigureAwait(false)], cancellationToken).ConfigureAwait(false);
                saida[i] = par is { Length: 2 } ? (par[0], par[1]) : (null, null);
                progresso?.Report(new(EtapaProcessamento.AvaliandoDublagem, Math.Round((i + 1) * 60.0 / dublados.Length, 1)));
            }
        }
        finally
        {
            await DescarregarAsync(medidor, cancellationToken).ConfigureAwait(false);
        }

        return saida;
    }

    /// <summary>
    /// Etapa 2: chance de cada voz (dublada e do ator) ser de mulher, e semelhança do timbre de cada fala dublada com as
    /// outras do mesmo personagem (média das impressões ECAPA das outras, sem ela).
    /// </summary>
    private async Task<(double?[] MulherDublada, double?[] MulherOriginal, double?[] Timbre)> VozesAsync(
        IReadOnlyList<FalaDublada> falas, byte[][] dublados, byte[][] originais, (MedidasAudio? Dublada, MedidasAudio? Original)[] medidas,
        CancellationToken cancellationToken)
    {
        var n = falas.Count;
        var mulherDublada = new double?[n];
        var mulherOriginal = new double?[n];
        var vetores = new float[]?[n];
        var doAtor = new float[]?[n];
        if (impressao is null)
        {
            return (mulherDublada, mulherOriginal, new double?[n]);
        }

        try
        {
            for (var i = 0; i < n; i++)
            {
                if (medidas[i].Dublada is { VozSegundos: >= VozMinimaTimbre })
                {
                    var d = await ImpressaoAsync(dublados[i], cancellationToken).ConfigureAwait(false);
                    mulherDublada[i] = d.Genero?.Mulher;
                    vetores[i] = [.. d.Vetor];
                }

                if (medidas[i].Original is { VozSegundos: >= VozMinimaTimbre })
                {
                    var a = await ImpressaoAsync(originais[i], cancellationToken).ConfigureAwait(false);
                    // Voz de criança não é de homem nem de mulher: com mulher 0,04 e criança 0,96, a fala contava como de homem.
                    mulherOriginal[i] = a.Genero is { Crianca: > 0.5 } ? null : a.Genero?.Mulher;
                    doAtor[i] = [.. a.Vetor];
                }
            }
        }
        catch (ServicoIndisponivelException)
        {
            // Sem o dublador no ar, gênero e timbre ficam sem medida (o resto da avaliação segue).
            return (new double?[n], new double?[n], new double?[n]);
        }
        finally
        {
            await DescarregarAsync(impressao, cancellationToken).ConfigureAwait(false);
        }

        var timbres = Timbres(falas, vetores);
        for (var i = 0; i < n; i++)
        {
            if (falas[i].Fim - falas[i].Inicio < FalaMinimaTimbre)
            {
                timbres[i] = null;
            }
        }

        return (mulherDublada, GeneroDoPersonagem(falas, doAtor, mulherOriginal), timbres);
    }

    /// <summary>
    /// Chance de mulher do ator em cada fala. O modelo erra uma fala solta (no Derry, 3:27, deu mulher 0,99 a um homem): quando
    /// a voz dela é mais parecida com as outras do mesmo personagem que com as de qualquer outro, vale a mediana do
    /// personagem. Se não é, a fala pode ser de outra pessoa, e vale a medida dela.
    /// </summary>
    internal static double?[] GeneroDoPersonagem(IReadOnlyList<FalaDublada> falas, IReadOnlyList<float[]?> vetores, IReadOnlyList<double?> mulher)
    {
        ArgumentNullException.ThrowIfNull(falas);
        ArgumentNullException.ThrowIfNull(vetores);
        ArgumentNullException.ThrowIfNull(mulher);
        double?[] saida = [.. mulher];
        var proprias = Timbres(falas, vetores);
        var grupos = Enumerable.Range(0, falas.Count).Where(i => vetores[i] is { Length: > 0 }).GroupBy(i => falas[i].Falante ?? 0)
            .ToDictionary(g => g.Key, g => g.ToList());
        for (var i = 0; i < falas.Count; i++)
        {
            if (mulher[i] is null || proprias[i] is not { } propria)
            {
                continue;
            }

            var eu = falas[i].Falante ?? 0;
            if (grupos.Where(g => g.Key != eu).Any(g => Semelhanca(vetores[i]!, g.Value.Select(k => vetores[k]!)) >= propria))
            {
                continue;
            }

            var valores = grupos[eu].Select(k => mulher[k]).OfType<double>().Order().ToList();
            saida[i] = valores[valores.Count / 2];
        }

        return saida;
    }

    /// <summary>Semelhança (cosseno) de um vetor com a soma dos outros; -1 sem norma.</summary>
    private static double Semelhanca(float[] v, IEnumerable<float[]> outros)
    {
        var soma = new double[v.Length];
        foreach (var o in outros)
        {
            for (var k = 0; k < soma.Length; k++)
            {
                soma[k] += o[k];
            }
        }

        double produto = 0, normaSoma = 0, normaV = 0;
        for (var k = 0; k < soma.Length; k++)
        {
            produto += soma[k] * v[k];
            normaSoma += soma[k] * soma[k];
            normaV += (double)v[k] * v[k];
        }

        return normaSoma <= 0 || normaV <= 0 ? -1 : produto / Math.Sqrt(normaSoma * normaV);
    }

    /// <summary>
    /// Semelhança (cosseno) de cada fala com a média das outras do mesmo personagem; nula se o personagem tiver menos de 3
    /// falas medidas (a média de 1 ou 2 não diz qual voz é a certa).
    /// </summary>
    internal static double?[] Timbres(IReadOnlyList<FalaDublada> falas, IReadOnlyList<float[]?> vetores)
    {
        ArgumentNullException.ThrowIfNull(falas);
        ArgumentNullException.ThrowIfNull(vetores);
        var saida = new double?[falas.Count];
        foreach (var grupo in Enumerable.Range(0, falas.Count).Where(i => vetores[i] is { Length: > 0 }).GroupBy(i => falas[i].Falante ?? 0))
        {
            var membros = grupo.ToList();
            if (membros.Count < 3)
            {
                continue;
            }

            var dim = vetores[membros[0]]!.Length;
            var soma = new double[dim];
            foreach (var i in membros)
            {
                for (var k = 0; k < dim; k++)
                {
                    soma[k] += vetores[i]![k];
                }
            }

            foreach (var i in membros)
            {
                var v = vetores[i]!;
                double produto = 0, normaOutros = 0, normaV = 0;
                for (var k = 0; k < dim; k++)
                {
                    var outros = soma[k] - v[k];
                    produto += outros * v[k];
                    normaOutros += outros * outros;
                    normaV += (double)v[k] * v[k];
                }

                saida[i] = normaOutros <= 0 || normaV <= 0 ? null : Math.Round(produto / Math.Sqrt(normaOutros * normaV), 3);
            }
        }

        return saida;
    }

    private async Task<ImpressaoVoz> ImpressaoAsync(byte[] wav, CancellationToken cancellationToken) =>
        await CacheAsync("impressao", Hash("impressao", wav), async () => await impressao!.ImpressaoAsync(wav, cancellationToken).ConfigureAwait(false), cancellationToken)
            .ConfigureAwait(false) ?? new ImpressaoVoz([], null);

    /// <summary>Até quantos segundos a fala é ouvida de novo com silêncio em volta, quando o Whisper não ouviu o texto.</summary>
    internal const double FalaCurtaParaOuvir = 1.5;

    /// <summary>
    /// O trecho com 0,3 s de silêncio antes e 0,5 s depois. Cortado rente, o Whisper erra a palavra sozinha: "Kino," virava
    /// "Pequeno." ou "Que hino!" em 12 de 32 vozes e em nenhuma com a folga (2026-12-17).
    /// </summary>
    internal static byte[] ComFolga(byte[] wav)
    {
        var (amostras, taxa) = VozGerada.Ler(wav);
        var saida = new short[amostras.Length + (int)(0.8 * taxa)];
        amostras.CopyTo(saida, (int)(0.3 * taxa));
        return VozGerada.Escrever(saida, taxa);
    }

    /// <summary>Etapa 3: o que o Whisper ouve na voz dublada de cada fala com voz.</summary>
    private async Task<string?[]> TranscreverAsync(
        IReadOnlyList<FalaDublada> falas, byte[][] dublados, (MedidasAudio? Dublada, MedidasAudio? Original)[] medidas, string idioma, string pasta, CancellationToken cancellationToken)
    {
        var saida = new string?[dublados.Length];
        if (transcricao is null)
        {
            return saida;
        }

        try
        {
            var arquivo = Path.Combine(pasta, "fala.wav");
            for (var i = 0; i < dublados.Length; i++)
            {
                if (medidas[i].Dublada is not { VozSegundos: > 0 })
                {
                    continue;
                }

                saida[i] = await OuvirAsync(dublados[i]).ConfigureAwait(false);
                if (falas[i].Texto is var texto && !CriterioAvaliacao.MesmoSom(saida[i], texto) && TrilhaVoz.Duracao(dublados[i]) <= FalaCurtaParaOuvir
                    && CriterioAvaliacao.MesmoSom(await OuvirAsync(ComFolga(dublados[i])).ConfigureAwait(false), texto))
                {
                    saida[i] = texto; // "Quino" e "Kino" são o mesmo som
                }
            }

            async Task<string?> OuvirAsync(byte[] wav) => await CacheAsync("transcricao", Hash(transcricao.Identificador + "|" + idioma, wav), async () =>
            {
                await File.WriteAllBytesAsync(arquivo, wav, cancellationToken).ConfigureAwait(false);
                var bruta = await transcricao.TranscreverAsync(arquivo, idioma, cancellationToken).ConfigureAwait(false);
                return string.Join(" ", bruta.Segmentos.Select(s => s.Texto.Trim())).Trim();
            }, cancellationToken).ConfigureAwait(false);
        }
        catch (ServicoIndisponivelException)
        {
            // Sem transcrição a fidelidade fica sem nota, e a dublagem não é liberada (Julgar).
            return new string?[dublados.Length];
        }
        finally
        {
            await DescarregarAsync(transcricao, cancellationToken).ConfigureAwait(false);
        }

        return saida;
    }

    /// <summary>Etapa 4: o texto dublado tem o sentido do original (modelo local de tradução, só texto).</summary>
    private async Task<bool?[]> SentidosAsync(IReadOnlyList<FalaDublada> falas, string origem, string destino, CancellationToken cancellationToken)
    {
        var saida = new bool?[falas.Count];
        if (adaptador is null)
        {
            return saida;
        }

        try
        {
            var ate = 0;
            for (var i = 0; i < falas.Count; i = ate)
            {
                // Frase dividida é conferida inteira, e o resultado vale para todas as partes: cada língua põe as palavras
                // em outra ordem ("To eat, | to grow" e "Comer, crescer, | pra sobreviver"), e o corte no meio parecia
                // sentido perdido.
                ate = FimDaFrase(falas, i);
                var partes = falas.Skip(i).Take(ate - i).ToList();

                // A legenda traduz a cena, não a fala solta: "Brevemente." para "A very small amount." e "Não estou fugindo
                // dela." eram graves aqui. No Superman, 10 das 16 graves eram legenda certa que o modelo recusava.
                if (partes.TrueForAll(f => f.DaLegenda))
                {
                    Array.Fill(saida, true, i, ate - i);
                    continue;
                }

                var p = new PedidoSentido(
                    string.Join(' ', partes.Select(f => f.Original)), string.Join(' ', partes.Select(f => f.Texto)), origem, destino);
                var chave = Hash($"{adaptador.Identificador}|sentido{VersaoSentido}|{p.Original}|{p.Texto}|{origem}|{destino}");
                var igual = await CacheAsync<RespostaSentido>("sentido", chave, async () =>
                    new RespostaSentido(await adaptador.ConferirSentidoAsync(p, cancellationToken).ConfigureAwait(false)), cancellationToken)
                    .ConfigureAwait(false) is { } r ? r.Igual : null;
                Array.Fill(saida, igual, i, ate - i);
            }
        }
        catch (ServicoIndisponivelException)
        {
            return new bool?[falas.Count];
        }
        catch (TranscritorException)
        {
            return new bool?[falas.Count];
        }
        finally
        {
            await DescarregarAsync(adaptador, cancellationToken).ConfigureAwait(false);
        }

        return saida;
    }

    /// <summary>Etapa 5: emoção, só com um modelo validado registrado; sem ele, todas nulas (não avaliada).</summary>
    private async Task<double?[]> EmocoesAsync(byte[][] originais, byte[][] dublados, CancellationToken cancellationToken)
    {
        var saida = new double?[dublados.Length];
        if (emocao is null)
        {
            return saida;
        }

        try
        {
            for (var i = 0; i < dublados.Length; i++)
            {
                saida[i] = await emocao.AvaliarAsync(originais[i], dublados[i], cancellationToken).ConfigureAwait(false);
            }
        }
        finally
        {
            await DescarregarAsync(emocao, cancellationToken).ConfigureAwait(false);
        }

        return saida;
    }

    private static async Task DescarregarAsync(object? servico, CancellationToken cancellationToken)
    {
        if (servico is IDescarregavel d)
        {
            await d.DescarregarAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    private string PastaCache => Path.Combine(_opcoes.PastaCache ?? Path.Combine(Path.GetTempPath(), "transcritor-dublagem-cache"), "avaliacao");

    /// <summary>Valor guardado em cache (JSON) ou gerado e guardado; nulo gerado não é guardado.</summary>
    private async Task<T?> CacheAsync<T>(string tipo, string chave, Func<Task<T?>> gerar, CancellationToken cancellationToken)
        where T : class
    {
        var arquivo = Path.Combine(PastaCache, tipo, chave[..2], chave + ".json");
        if (File.Exists(arquivo))
        {
            try
            {
                if (JsonSerializer.Deserialize<T>(await File.ReadAllTextAsync(arquivo, cancellationToken).ConfigureAwait(false), Json) is { } guardado)
                {
                    return guardado;
                }
            }
            catch (JsonException)
            {
            }
        }

        var valor = await gerar().ConfigureAwait(false);
        if (valor is not null)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(arquivo)!);
            await File.WriteAllTextAsync(arquivo + ".tmp", JsonSerializer.Serialize(valor, Json), cancellationToken).ConfigureAwait(false);
            File.Move(arquivo + ".tmp", arquivo, overwrite: true);
        }

        return valor;
    }

    private static string Hash(string texto, params byte[][] dados)
    {
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        sha.AppendData(Encoding.UTF8.GetBytes(texto));
        foreach (var d in dados)
        {
            sha.AppendData([0]);
            sha.AppendData(d);
        }

        return Convert.ToHexStringLower(sha.GetHashAndReset());
    }

    /// <summary>
    /// A fala precisa ser refeita: sem medida, com problema grave, ou com a emoção (quando avaliada por um modelo validado)
    /// abaixo do mínimo. Naturalidade (UTMOS) e as outras notas não reprovam: na calibração (docs/modelos.md) o UTMOS não
    /// acompanhou o ouvido do usuário, e ele escolheu liberar pelos defeitos medidos (2026-11-29).
    /// </summary>
    internal static bool Reprovada(NotasFala? n, double minima) => n is null || n.ProblemaGrave || n.Emocao < minima;

    /// <summary>
    /// Critério de liberação (escolha do usuário, 2026-11-29, depois da calibração): nenhuma fala com problema grave (sentido
    /// trocado, voz que não diz o texto, gênero ou timbre errado, fala cortada, acelerada demais ou sem voz), a fidelidade
    /// conferida em todas as falas e nenhuma fala sem medida. Isso é <see cref="SituacaoAvaliacao.AprovadaAcustica"/>:
    /// naturalidade (UTMOS) e as outras notas ficam só como informação, e a emoção, não avaliada. A aprovação completa
    /// exige também a emoção avaliada por um modelo validado em todas as falas, com média de pelo menos
    /// <paramref name="minima"/>.
    /// </summary>
    internal static ResultadoAvaliacao Julgar(
        IReadOnlyList<FalaDublada> falas, IReadOnlyList<NotasFala?> notas, double minima, int tentativa, string? juiz)
    {
        ArgumentNullException.ThrowIfNull(falas);
        ArgumentNullException.ThrowIfNull(notas);
        var avaliadas = falas.Select((f, i) => new AvaliacaoFala(i, f.Inicio, f.Fim, notas[i], Reprovada(notas[i], minima))).ToList();
        var com = avaliadas.Where(a => a.Notas is not null).ToList();
        double? Media(Func<NotasFala, double?> nota)
        {
            var validas = com.Where(a => nota(a.Notas!) is not null).ToList();
            var peso = validas.Sum(a => Peso(a));
            return peso <= 0 ? null : Math.Round(validas.Sum(a => nota(a.Notas!)!.Value * Peso(a)) / peso, 2);
        }

        if (falas.Count == 0 || com.Count == 0)
        {
            return new ResultadoAvaliacao(SituacaoAvaliacao.NaoAvaliada, tentativa, null, null, null, avaliadas, juiz)
            {
                Motivo = falas.Count == 0 ? "a dublagem não tem falas" : "nenhuma fala foi medida",
            };
        }

        var naturalidade = Media(n => n.Naturalidade);
        var geral = Media(n => n.Geral);
        var emocaoAvaliada = com.All(a => a.Notas!.Emocao is not null);
        var emocao = emocaoAvaliada ? Media(n => n.Emocao) : null;
        var motivos = new List<string>();
        if (emocao < minima)
        {
            motivos.Add($"emoção {N(emocao.Value)} (mínimo {N(minima)})");
        }

        var graves = avaliadas.Where(a => a.Notas?.ProblemaGrave == true).ToList();
        if (graves.Count > 0)
        {
            motivos.Add($"{graves.Count} fala(s) com problema grave ({Tempos(graves)})");
        }

        var semFidelidade = com.Where(a => a.Notas!.Fidelidade is null && !a.Notas.ProblemaGrave).ToList();
        if (semFidelidade.Count > 0)
        {
            motivos.Add($"fidelidade não conferida em {semFidelidade.Count} fala(s) ({Tempos(semFidelidade)}): a transcrição local está no ar?");
        }

        var semNota = avaliadas.Where(a => a.Notas is null).ToList();
        if (semNota.Count > 0)
        {
            motivos.Add($"{semNota.Count} fala(s) sem medida ({Tempos(semNota)})");
        }

        var situacao = motivos.Count > 0 ? SituacaoAvaliacao.PrecisaRevisao
            : emocaoAvaliada ? SituacaoAvaliacao.Aprovada
            : SituacaoAvaliacao.AprovadaAcustica;
        return new ResultadoAvaliacao(situacao, tentativa, naturalidade, emocao, geral, avaliadas, juiz)
        {
            Motivo = situacao switch
            {
                SituacaoAvaliacao.Aprovada => null,
                SituacaoAvaliacao.AprovadaAcustica =>
                    "liberada pelos defeitos medidos (nenhum grave, fidelidade conferida); naturalidade e emoção não avaliadas " +
                    "(o UTMOS é só informativo e não há modelo de emoção validado)",
                _ => string.Join("; ", motivos),
            },
        };

        static double Peso(AvaliacaoFala a) => Math.Max(0.3, a.Fim - a.Inicio);
    }

    /// <summary>
    /// Correções para a próxima tentativa: cada fala reprovada ganha uma semente nova (outra interpretação do mesmo texto)
    /// e, se o sentido não bate ou a voz não diz o texto numa fala encurtada ou alongada, a tradução completa sem adaptar.
    /// A emoção pedida não muda: sem modelo de emoção validado, a avaliação não sabe qual emoção pôr. As correções de
    /// tentativas anteriores das falas que agora passaram ficam, para a próxima tentativa repetir a interpretação
    /// aprovada (a voz vem do cache). Fala sem medida não é refeita: outra voz não faz o medidor responder. Fala que
    /// piorou numa refeita também ganha outra semente, em vez de voltar à versão anterior: no Derry (2026-12-12) as 3 que
    /// voltaram seguiram reprovadas, e as 5 que passaram vieram de voz nova ou da tradução completa.
    /// </summary>
    internal static IReadOnlyList<CorrecaoFala> Correcoes(
        IReadOnlyList<FalaDublada> falas, ResultadoAvaliacao avaliacao, IReadOnlyList<CorrecaoFala>? anteriores, int proximaTentativa,
        double minima)
    {
        ArgumentNullException.ThrowIfNull(falas);
        ArgumentNullException.ThrowIfNull(avaliacao);
        var lista = (anteriores ?? []).ToDictionary(c => (c.Frase, c.Parte));
        foreach (var a in avaliacao.Falas.Where(a => a.Reprovada && a.Notas is not null))
        {
            var f = falas[a.Indice];
            if (f.Frases.Count == 0)
            {
                continue;
            }

            var n = a.Notas!;
            var anterior = lista.GetValueOrDefault((f.Frases[0], f.Parte));
            lista[(f.Frases[0], f.Parte)] = new CorrecaoFala(f.Frases[0], f.Parte)
            {
                Emocao = anterior?.Emocao,
                Semente = SementeDaTentativa(proximaTentativa),
                SemAdaptar = (anterior?.SemAdaptar ?? false) || ((n.Fidelidade < minima || n.Medidas?.SentidoIgual == false) && (f.Encurtada || f.Alongada)),
                Motivo = n.Problemas.Count == 0 ? $"geral {N(n.Geral ?? 0)}" : string.Join("; ", n.Problemas),
            };
        }

        return [.. lista.Values.OrderBy(c => c.Frase).ThenBy(c => c.Parte)];
    }

    /// <summary>
    /// A versão <paramref name="a"/> de uma fala é melhor que a <paramref name="b"/>: aprovada ganha de reprovada, medida de
    /// sem medida, sem problema grave de com problema grave, menos problemas de mais e, empatadas, a de maior nota geral.
    /// </summary>
    internal static bool FalaMelhor(VersaoFala a, VersaoFala b)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        if (a.Reprovada != b.Reprovada)
        {
            return !a.Reprovada;
        }

        if ((a.Notas is null) != (b.Notas is null))
        {
            return a.Notas is not null;
        }

        if (a.Notas is null || b.Notas is null)
        {
            return false;
        }

        if (a.Notas.ProblemaGrave != b.Notas.ProblemaGrave)
        {
            return !a.Notas.ProblemaGrave;
        }

        if (a.Notas.Problemas.Count != b.Notas.Problemas.Count)
        {
            return a.Notas.Problemas.Count < b.Notas.Problemas.Count;
        }

        return (a.Notas.Geral ?? double.MinValue) > (b.Notas.Geral ?? double.MinValue);
    }

    /// <summary>
    /// Guarda, para cada fala, a melhor versão até agora (<see cref="FalaMelhor"/>), com a correção que a produziu.
    /// Devolve quantas falas ficaram melhores que a melhor versão anterior delas.
    /// </summary>
    internal static int RegistrarMelhores(
        Dictionary<(int Frase, int Parte), VersaoFala> melhores, IReadOnlyList<FalaDublada> falas, ResultadoAvaliacao avaliacao,
        IReadOnlyList<CorrecaoFala>? usadas)
    {
        ArgumentNullException.ThrowIfNull(melhores);
        ArgumentNullException.ThrowIfNull(falas);
        ArgumentNullException.ThrowIfNull(avaliacao);
        var porFala = (usadas ?? []).GroupBy(c => (c.Frase, c.Parte)).ToDictionary(g => g.Key, g => g.Last());
        var melhoraram = 0;
        foreach (var a in avaliacao.Falas)
        {
            var f = falas[a.Indice];
            if (f.Frases.Count == 0)
            {
                continue;
            }

            var chave = (f.Frases[0], f.Parte);
            var atual = new VersaoFala(porFala.GetValueOrDefault(chave), a.Notas, a.Reprovada, avaliacao.Tentativa);
            if (!melhores.TryGetValue(chave, out var antes))
            {
                melhores[chave] = atual;
            }
            else if (FalaMelhor(atual, antes))
            {
                melhores[chave] = atual;
                melhoraram++;
            }
        }

        return melhoraram;
    }

    /// <summary>Semente da voz numa tentativa (a 1ª usa a de sempre; cada nova tentativa, outra).</summary>
    internal static int SementeDaTentativa(int tentativa) => 1000 * tentativa;

    private static string N(double v) => v.ToString("0.0", CultureInfo.GetCultureInfo("pt-BR"));

    private static string Tempos(IEnumerable<AvaliacaoFala> falas)
    {
        var lista = falas.Select(a => TimeSpan.FromSeconds(a.Inicio).ToString(@"m\:ss", CultureInfo.InvariantCulture)).ToList();
        return lista.Count <= 6 ? string.Join(", ", lista) : string.Join(", ", lista.Take(6)) + ", …";
    }

    private sealed record RespostaSentido(bool? Igual);
}

/// <summary>Uma versão de uma fala numa tentativa: a correção que a produziu (nula = a de sempre), as notas e se foi reprovada.</summary>
internal sealed record VersaoFala(CorrecaoFala? Correcao, NotasFala? Notas, bool Reprovada, int Tentativa);
