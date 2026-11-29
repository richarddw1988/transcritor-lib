using System.Globalization;
using System.Runtime.InteropServices;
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
/// Avaliação automática de uma dublagem gravada, toda local (pedido do usuário, 2026-11-29: nada de API paga nem áudio
/// fora da máquina). Separa a voz do fundo nas duas faixas (Demucs) e, fala por fala, na mesma janela de tempo:
/// <list type="number">
/// <item>o Whisper ouve a voz dublada (a voz diz o texto?);</item>
/// <item>o serviço <c>avaliador</c> mede as duas vozes: UTMOS (qualidade acústica) e Praat (tom, intensidade, pausas,
/// ritmo), para comparar a dublada com o ator;</item>
/// <item>o modelo de linguagem confere se o texto da dublagem diz o mesmo que o original;</item>
/// <item>a emoção, só com um <see cref="IAvaliadorEmocao"/> validado (a lib não registra nenhum).</item>
/// </list>
/// Cada fase passa por todas as falas antes da próxima, e cada serviço sai da GPU no fim da sua fase. As medidas ficam
/// em cache (pelo áudio e pelo texto), então a tentativa seguinte só mede as falas que mudaram, e as notas
/// (<see cref="PontuacaoFala"/>) podem ser recalculadas com outras réguas sem medir de novo.
/// </summary>
internal sealed class AvaliacaoDublagem(
    IMedidorVoz medidor, IConversorMidia conversor, FfmpegDublagem ffmpeg, IOptions<OpcoesDublagem> opcoes,
    ISeparadorVoz? separador = null, IMotorTranscricao? motor = null, IConferenciaSentido? sentido = null,
    IAvaliadorEmocao? emocao = null) : IAvaliacaoDublagem
{
    /// <summary>Taxa do áudio medido (o UTMOS e o Whisper ouvem a 16 kHz).</summary>
    internal const int Taxa = 16000;

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private readonly OpcoesDublagem _opcoes = opcoes.Value;

    public async Task<ResultadoAvaliacao> AvaliarAsync(
        PedidoAvaliacao pedido, IProgress<ProgressoProcessamento>? progresso, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        var o = _opcoes.Avaliacao;
        var falas = pedido.Falas;
        var n = falas.Count;
        var info = await conversor.ObterInfoAsync(pedido.Midia, cancellationToken).ConfigureAwait(false);
        var faixa = Dublador.Faixa(info, Idiomas.Normalizar(pedido.Origem));
        var pasta = Path.Combine(Path.GetTempPath(), "transcritor-avaliacao-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(pasta);
        var separar = o.SepararVoz && separador is not null;
        var componentes = new List<string> { $"medidas: {medidor.Identificador}", separar ? $"voz: {separador!.Identificador}" : "voz: mistura (sem separar o fundo)" };
        try
        {
            void Progresso(int fase, double fracao) =>
                progresso?.Report(new(EtapaProcessamento.AvaliandoDublagem, Math.Round(Math.Min(100, (fase + fracao) * 20), 1)));

            Progresso(0, 0);
            var pcmOriginal = await VozAsync(pedido.Midia, faixa, info.Duracao, separar, cache: true, pasta, cancellationToken).ConfigureAwait(false);
            Progresso(0, 0.5);
            var pcmDublada = await VozAsync(pedido.Dublada, 0, info.Duracao, separar, cache: false, pasta, cancellationToken).ConfigureAwait(false);
            if (separar && separador is IDescarregavel d)
            {
                await d.DescarregarAsync(cancellationToken).ConfigureAwait(false);
            }

            var vozesOriginais = new byte[n][];
            var vozesDubladas = new byte[n][];
            var ditas = new byte[n][];
            await using (var original = File.OpenRead(pcmOriginal))
            await using (var dublada = File.OpenRead(pcmDublada))
            {
                for (var i = 0; i < n; i++)
                {
                    var (inicio, fim) = Janela(falas[i], o.Margem);
                    vozesOriginais[i] = await TrechoAsync(original, inicio, fim, cancellationToken).ConfigureAwait(false);
                    vozesDubladas[i] = await TrechoAsync(dublada, inicio, fim, cancellationToken).ConfigureAwait(false);
                    var (ini, f) = JanelaDita(falas[i]);
                    ditas[i] = await TrechoAsync(dublada, ini, f, cancellationToken).ConfigureAwait(false);
                }
            }

            // 1. O que a voz dublada diz (Whisper).
            var ouvidos = new string?[n];
            if (motor is not null)
            {
                componentes.Add($"fala: {motor.Identificador}");
                try
                {
                    for (var i = 0; i < n; i++)
                    {
                        ouvidos[i] = (await CacheAsync("ouvido", Chave(motor.Identificador, pedido.Destino, ditas[i]),
                            async () => new Ouvido(await OuvirAsync(ditas[i], pedido.Destino, pasta, cancellationToken).ConfigureAwait(false)),
                            cancellationToken).ConfigureAwait(false))?.Texto;
                        Progresso(1, (i + 1.0) / n);
                    }
                }
                catch (ServicoIndisponivelException ex)
                {
                    componentes[^1] += $" (fora do ar: {ex.Message})";
                    Array.Clear(ouvidos);
                }
                finally
                {
                    if (motor is IDescarregavel dm)
                    {
                        await dm.DescarregarAsync(cancellationToken).ConfigureAwait(false);
                    }
                }
            }

            // 2. Medidas acústicas das duas vozes (UTMOS e Praat). Sem elas não há avaliação: o erro sobe.
            var medidas = new MedidasFala?[n];
            try
            {
                for (var i = 0; i < n; i++)
                {
                    var (a, b) = (vozesOriginais[i], vozesDubladas[i]);
                    medidas[i] = await CacheAsync("medidas", Chave(medidor.Identificador, a, b),
                        () => medidor.MedirAsync(a, b, cancellationToken), cancellationToken).ConfigureAwait(false);
                    Progresso(2, (i + 1.0) / n);
                }
            }
            finally
            {
                if (medidor is IDescarregavel dv)
                {
                    await dv.DescarregarAsync(cancellationToken).ConfigureAwait(false);
                }
            }

            // 3. O texto da dublagem diz o mesmo que o original (modelo de linguagem)?
            var sentidos = new SentidoConferido?[n];
            if (sentido is not null)
            {
                componentes.Add($"sentido: {sentido.Identificador}");
                try
                {
                    await ConferirSentidoAsync(pedido, sentidos, p => Progresso(3, p), cancellationToken).ConfigureAwait(false);
                }
                catch (ServicoIndisponivelException ex)
                {
                    componentes[^1] += $" (fora do ar: {ex.Message})";
                    Array.Clear(sentidos);
                }
                finally
                {
                    if (sentido is IDescarregavel ds)
                    {
                        await ds.DescarregarAsync(cancellationToken).ConfigureAwait(false);
                    }
                }
            }

            // 4. Emoção: só com um modelo validado.
            var emocoes = new double?[n];
            if (emocao is not null)
            {
                componentes.Add($"emoção: {emocao.Identificador}");
                for (var i = 0; i < n; i++)
                {
                    var p = new PedidoEmocaoOuvida(vozesOriginais[i], vozesDubladas[i], falas[i].Original, falas[i].Texto);
                    emocoes[i] = (await CacheAsync("emocao", Chave(emocao.Identificador, p.Original, p.Texto, p.VozOriginal, p.VozDublada),
                        async () => new NotaEmocao(await emocao.AvaliarAsync(p, cancellationToken).ConfigureAwait(false)), cancellationToken)
                        .ConfigureAwait(false))?.Nota;
                    Progresso(4, (i + 1.0) / n);
                }

                if (emocao is IDescarregavel de)
                {
                    await de.DescarregarAsync(cancellationToken).ConfigureAwait(false);
                }
            }
            else
            {
                componentes.Add("emoção: não avaliada (nenhum modelo validado)");
            }

            var notas = Enumerable.Range(0, n)
                .Select(i => PontuacaoFala.Pontuar(medidas[i], falas[i].Texto, ouvidos[i], sentidos[i], emocoes[i], o))
                .ToList();
            Progresso(5, 0);
            return Julgar(falas, notas, o.NotaMinima, pedido.Tentativa, string.Join(" | ", componentes),
                conteudoConferido: motor is not null && sentido is not null && ouvidos.Any(t => t is not null) && sentidos.Any(s => s is not null));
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

    /// <summary>
    /// PCM 16 kHz mono da faixa, só com a voz (Demucs) ou a mistura. A voz da original fica em cache (pelo caminho,
    /// tamanho, data e faixa), porque é a mesma em todas as tentativas; a da dublada muda a cada tentativa.
    /// </summary>
    private async Task<string> VozAsync(
        string midia, int faixa, double duracao, bool separar, bool cache, string pasta, CancellationToken cancellationToken)
    {
        var saida = Path.Combine(pasta, $"voz{Guid.NewGuid():N}.pcm");
        if (!separar)
        {
            await ffmpeg.ExtrairPcmAsync(midia, faixa, Taxa, false, saida, cancellationToken).ConfigureAwait(false);
            return saida;
        }

        string? guardada = null;
        if (cache)
        {
            var arquivo = new FileInfo(midia);
            var chave = Chave(separador!.Identificador, arquivo.FullName, arquivo.Length.ToString(CultureInfo.InvariantCulture),
                arquivo.LastWriteTimeUtc.Ticks.ToString(CultureInfo.InvariantCulture), faixa.ToString(CultureInfo.InvariantCulture));
            guardada = Path.Combine(PastaCache("voz"), chave + ".pcm");
            if (File.Exists(guardada))
            {
                return guardada;
            }
        }

        var entrada = Path.Combine(pasta, "faixa.wav");
        var wav = await ffmpeg.RecortarAsync(midia, faixa, 0, Math.Max(1, duracao + 1), 44100, 1, Path.Combine(pasta, "recorte.wav"), cancellationToken)
            .ConfigureAwait(false);
        await File.WriteAllBytesAsync(entrada, wav, cancellationToken).ConfigureAwait(false);
        var voz = Path.Combine(pasta, "voz.wav");
        await separador!.SepararAsync(entrada, voz, null, cancellationToken).ConfigureAwait(false);
        var (amostras, taxa) = VozGerada.Amostras(await File.ReadAllBytesAsync(voz, cancellationToken).ConfigureAwait(false));
        if (taxa != Taxa)
        {
            throw new TranscritorException($"O separador devolveu a voz a {taxa} Hz; a avaliação espera {Taxa} Hz.");
        }

        await File.WriteAllBytesAsync(saida, MemoryMarshal.AsBytes(amostras.AsSpan()).ToArray(), cancellationToken).ConfigureAwait(false);
        File.Delete(entrada);
        File.Delete(voz);
        if (guardada is not null)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(guardada)!);
            File.Move(saida, guardada, overwrite: true);
            return guardada;
        }

        return saida;
    }

    private async Task<string> OuvirAsync(byte[] wav, string idioma, string pasta, CancellationToken cancellationToken)
    {
        var arquivo = Path.Combine(pasta, "dita.wav");
        await File.WriteAllBytesAsync(arquivo, wav, cancellationToken).ConfigureAwait(false);
        var t = await motor!.TranscreverAsync(arquivo, Idiomas.Normalizar(idioma), cancellationToken).ConfigureAwait(false);
        return string.Join(" ", t.Segmentos.Select(s => s.Texto.Trim()).Where(s => s.Length > 0));
    }

    /// <summary>
    /// Confere o sentido das falas ainda sem resultado em cache, em grupos de <see cref="OpcoesAvaliacaoDublagem.FalasPorConferencia"/>,
    /// com as falas originais vizinhas como contexto da cena.
    /// </summary>
    private async Task ConferirSentidoAsync(
        PedidoAvaliacao pedido, SentidoConferido?[] sentidos, Action<double> progresso, CancellationToken cancellationToken)
    {
        var o = _opcoes.Avaliacao;
        var falas = pedido.Falas;
        string ChaveSentido(int i) => Chave(sentido!.Identificador, pedido.Origem, pedido.Destino, falas[i].Original, falas[i].Texto);
        var faltam = new List<int>();
        for (var i = 0; i < falas.Count; i++)
        {
            if (await LerCacheAsync<SentidoConferido>("sentido", ChaveSentido(i), cancellationToken).ConfigureAwait(false) is { } guardado)
            {
                sentidos[i] = guardado;
            }
            else
            {
                faltam.Add(i);
            }
        }

        var porGrupo = Math.Max(1, o.FalasPorConferencia);
        for (var g = 0; g < faltam.Count; g += porGrupo)
        {
            var grupo = faltam.Skip(g).Take(porGrupo).ToList();
            var antes = Enumerable.Range(Math.Max(0, grupo[0] - o.FalasContexto), grupo[0] - Math.Max(0, grupo[0] - o.FalasContexto))
                .Select(k => falas[k].Original).ToList();
            var depois = Enumerable.Range(grupo[^1] + 1, Math.Max(0, Math.Min(falas.Count, grupo[^1] + 1 + o.FalasContexto) - (grupo[^1] + 1)))
                .Select(k => falas[k].Original).ToList();
            var r = await sentido!.ConferirAsync(
                new PedidoSentido(antes, [.. grupo.Select(i => new FalaParaConferir(falas[i].Original, falas[i].Texto))], depois, pedido.Origem, pedido.Destino),
                cancellationToken).ConfigureAwait(false);
            for (var k = 0; k < grupo.Count; k++)
            {
                if (r is not null && k < r.Count && r[k] is { } s)
                {
                    sentidos[grupo[k]] = s;
                    await GravarCacheAsync("sentido", ChaveSentido(grupo[k]), s, cancellationToken).ConfigureAwait(false);
                }
            }

            progresso(Math.Min(1, (g + grupo.Count) / (double)faltam.Count));
        }
    }

    /// <summary>
    /// Janela medida: da boca original (o início da dublada menos o atraso) ou da voz dublada, o que vier antes, até o fim
    /// da dublada, com <paramref name="margem"/> dos dois lados.
    /// </summary>
    internal static (double Inicio, double Fim) Janela(FalaDublada fala, double margem)
    {
        ArgumentNullException.ThrowIfNull(fala);
        var inicio = Math.Min(fala.Inicio, fala.Inicio - fala.Atraso);
        return (Math.Max(0, inicio - margem), Math.Max(inicio, fala.Fim) + margem);
    }

    /// <summary>Janela que o Whisper ouve: só a voz dublada da fala, com 0,15 s de folga (sem pegar a fala vizinha).</summary>
    internal static (double Inicio, double Fim) JanelaDita(FalaDublada fala)
    {
        ArgumentNullException.ThrowIfNull(fala);
        return (Math.Max(0, fala.Inicio - 0.15), fala.Fim + 0.15);
    }

    /// <summary>WAV 16 kHz de um trecho do PCM cru (o que passar do fim fica de fora).</summary>
    private static async Task<byte[]> TrechoAsync(FileStream pcm, double inicio, double fim, CancellationToken cancellationToken)
    {
        var de = Math.Min(pcm.Length, (long)Math.Floor(inicio * Taxa) * 2);
        var ate = Math.Min(pcm.Length, (long)Math.Ceiling(fim * Taxa) * 2);
        var bytes = new byte[Math.Max(0, ate - de)];
        if (bytes.Length > 0)
        {
            pcm.Seek(de, SeekOrigin.Begin);
            await pcm.ReadExactlyAsync(bytes, cancellationToken).ConfigureAwait(false);
        }

        return VozGerada.Escrever(MemoryMarshal.Cast<byte, short>(bytes), Taxa);
    }

    private string PastaCache(string componente) =>
        Path.Combine(_opcoes.PastaCache ?? Path.Combine(Path.GetTempPath(), "transcritor-dublagem-cache"), "avaliacao", componente);

    private async Task<T?> CacheAsync<T>(string componente, string chave, Func<Task<T>> calcular, CancellationToken cancellationToken)
        where T : class
    {
        if (await LerCacheAsync<T>(componente, chave, cancellationToken).ConfigureAwait(false) is { } guardado)
        {
            return guardado;
        }

        var valor = await calcular().ConfigureAwait(false);
        if (valor is not null)
        {
            await GravarCacheAsync(componente, chave, valor, cancellationToken).ConfigureAwait(false);
        }

        return valor;
    }

    private async Task<T?> LerCacheAsync<T>(string componente, string chave, CancellationToken cancellationToken)
        where T : class
    {
        var arquivo = Path.Combine(PastaCache(componente), chave[..2], chave + ".json");
        if (!File.Exists(arquivo))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<T>(await File.ReadAllTextAsync(arquivo, cancellationToken).ConfigureAwait(false), Json);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private async Task GravarCacheAsync<T>(string componente, string chave, T valor, CancellationToken cancellationToken)
    {
        var arquivo = Path.Combine(PastaCache(componente), chave[..2], chave + ".json");
        Directory.CreateDirectory(Path.GetDirectoryName(arquivo)!);
        await File.WriteAllTextAsync(arquivo + ".tmp", JsonSerializer.Serialize(valor, Json), cancellationToken).ConfigureAwait(false);
        File.Move(arquivo + ".tmp", arquivo, overwrite: true);
    }

    private static string Chave(params object[] partes)
    {
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var parte in partes)
        {
            sha.AppendData(parte as byte[] ?? Encoding.UTF8.GetBytes(Convert.ToString(parte, CultureInfo.InvariantCulture) ?? string.Empty));
            sha.AppendData([0]);
        }

        return Convert.ToHexStringLower(sha.GetHashAndReset());
    }

    /// <summary>A fala precisa ser refeita: sem notas, com problema grave ou abaixo do mínimo em naturalidade, geral ou emoção.</summary>
    internal static bool Reprovada(NotasFala? n, double minima) =>
        n is null || n.ProblemaGrave || n.Naturalidade < minima || n.Geral < minima || n.Emocao < minima;

    /// <summary>
    /// Critério de aprovação (pedido do usuário, 2026-11-29): média de naturalidade e de qualidade geral de pelo menos
    /// <paramref name="minima"/>, ponderada pela duração de cada fala, sem nenhuma fala com problema grave nem sem notas, e
    /// com o conteúdo conferido (Whisper e sentido). Isso é a aprovação acústica. A aprovação completa exige ainda a média
    /// de emoção acima do mínimo, de um avaliador de emoção validado; sem ele a situação é
    /// <see cref="SituacaoAvaliacao.AprovadaAcustica"/>, nunca <see cref="SituacaoAvaliacao.Aprovada"/>.
    /// </summary>
    internal static ResultadoAvaliacao Julgar(
        IReadOnlyList<FalaDublada> falas, IReadOnlyList<NotasFala?> notas, double minima, int tentativa, string? juiz,
        bool conteudoConferido = true)
    {
        ArgumentNullException.ThrowIfNull(falas);
        ArgumentNullException.ThrowIfNull(notas);
        var avaliadas = falas.Select((f, i) => new AvaliacaoFala(i, f.Inicio, f.Fim, notas[i], Reprovada(notas[i], minima))).ToList();
        var com = avaliadas.Where(a => a.Notas is not null).ToList();
        double? Media(Func<NotasFala, double?> nota)
        {
            var medidas = com.Where(a => nota(a.Notas!) is not null).ToList();
            var peso = medidas.Sum(Peso);
            return peso <= 0 ? null : Math.Round(medidas.Sum(a => nota(a.Notas!)!.Value * Peso(a)) / peso, 2);
        }

        var naturalidade = Media(x => x.Naturalidade);
        var emocao = Media(x => x.Emocao);
        var geral = Media(x => x.Geral);
        if (falas.Count == 0 || com.Count == 0)
        {
            return new ResultadoAvaliacao(SituacaoAvaliacao.NaoAvaliada, tentativa, null, null, null, avaliadas, juiz)
            {
                Motivo = falas.Count == 0 ? "a dublagem não tem falas" : "a avaliação não mediu nenhuma fala",
            };
        }

        var motivos = new List<string>();
        var abaixo = new List<string>();
        if (naturalidade < minima)
        {
            abaixo.Add($"naturalidade {N(naturalidade.Value)}");
        }

        if (geral < minima)
        {
            abaixo.Add($"geral {N(geral.Value)}");
        }

        if (abaixo.Count > 0)
        {
            motivos.Add($"{string.Join(", ", abaixo)} (mínimo {N(minima)})");
        }

        var graves = avaliadas.Where(a => a.Notas?.ProblemaGrave == true).ToList();
        if (graves.Count > 0)
        {
            motivos.Add($"{graves.Count} fala(s) com problema grave ({Tempos(graves)})");
        }

        var semNota = avaliadas.Where(a => a.Notas is null).ToList();
        if (semNota.Count > 0)
        {
            motivos.Add($"{semNota.Count} fala(s) sem medida ({Tempos(semNota)})");
        }

        if (!conteudoConferido)
        {
            motivos.Add("conteúdo não conferido (Whisper ou modelo de linguagem fora do ar)");
        }

        SituacaoAvaliacao situacao;
        if (motivos.Count > 0)
        {
            situacao = SituacaoAvaliacao.PrecisaRevisao;
        }
        else if (emocao is null)
        {
            situacao = SituacaoAvaliacao.AprovadaAcustica;
            motivos.Add("aprovada só na acústica e no conteúdo: a emoção não foi avaliada (nenhum modelo de emoção validado)");
        }
        else if (emocao < minima)
        {
            situacao = SituacaoAvaliacao.PrecisaRevisao;
            motivos.Add($"emoção {N(emocao.Value)} (mínimo {N(minima)})");
        }
        else
        {
            situacao = SituacaoAvaliacao.Aprovada;
        }

        return new ResultadoAvaliacao(situacao, tentativa, naturalidade, emocao, geral, avaliadas, juiz)
        {
            Entonacao = Media(x => x.Entonacao),
            Intensidade = Media(x => x.Intensidade),
            Ritmo = Media(x => x.Ritmo),
            Inteligibilidade = Media(x => x.Inteligibilidade),
            Fidelidade = Media(x => x.Fidelidade),
            Motivo = motivos.Count == 0 ? null : string.Join("; ", motivos),
        };

        static double Peso(AvaliacaoFala a) => Math.Max(0.3, a.Fim - a.Inicio);
    }

    /// <summary>
    /// Correções para a próxima tentativa: cada fala reprovada (com medidas) ganha uma semente nova (outra interpretação)
    /// e, se o sentido mudou numa fala encurtada ou alongada, a tradução completa sem adaptar. A emoção pedida não muda:
    /// sem modelo de emoção validado, a lib não sabe qual emoção pôr. As correções de tentativas anteriores das falas que
    /// agora passaram ficam, para a próxima tentativa repetir a interpretação aprovada (a voz vem do cache).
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

            var nota = a.Notas!;
            var motivo = string.Join("; ", nota.Problemas.Where(t => !string.IsNullOrWhiteSpace(t)));
            var anterior = lista.GetValueOrDefault((f.Frases[0], f.Parte));
            lista[(f.Frases[0], f.Parte)] = new CorrecaoFala(f.Frases[0], f.Parte)
            {
                Emocao = anterior?.Emocao,
                Semente = SementeDaTentativa(proximaTentativa),
                SemAdaptar = (anterior?.SemAdaptar ?? false) || (nota.Fidelidade < minima && (f.Encurtada || f.Alongada)),
                Motivo = motivo.Length == 0 ? null : motivo,
            };
        }

        return [.. lista.Values.OrderBy(c => c.Frase).ThenBy(c => c.Parte)];
    }

    /// <summary>Semente da voz numa tentativa (a 1ª usa a de sempre; cada nova tentativa, outra).</summary>
    internal static int SementeDaTentativa(int tentativa) => 1000 * tentativa;

    private static string N(double v) => v.ToString("0.0", CultureInfo.GetCultureInfo("pt-BR"));

    private static string Tempos(IEnumerable<AvaliacaoFala> falas)
    {
        var lista = falas.Select(a => TimeSpan.FromSeconds(a.Inicio).ToString(@"m\:ss", CultureInfo.InvariantCulture)).ToList();
        return lista.Count <= 6 ? string.Join(", ", lista) : string.Join(", ", lista.Take(6)) + ", …";
    }

    private sealed record Ouvido(string Texto);

    private sealed record NotaEmocao(double? Nota);
}
