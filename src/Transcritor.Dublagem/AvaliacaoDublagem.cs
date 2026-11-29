using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;
using Transcritor.Arquivo.Midia;
using Transcritor.Core;
using Transcritor.Core.Contratos;
using Transcritor.Core.Modelos;

namespace Transcritor.Dublagem;

/// <summary>
/// Avaliação automática de uma dublagem gravada: para cada fala, recorta a mesma janela de tempo na faixa original e na
/// dublada (as duas com o fundo da cena, como o espectador ouve), manda as duas ao juiz que ouve
/// (<see cref="IJuizDublagem"/>) com o texto da fala e das vizinhas, e aplica o critério de aprovação
/// (<see cref="Julgar"/>). As notas ficam em cache pelo áudio e pelo texto: na tentativa seguinte, só as falas que mudaram
/// são ouvidas de novo.
/// </summary>
internal sealed class AvaliacaoDublagem(
    IJuizDublagem juiz, IConversorMidia conversor, FfmpegDublagem ffmpeg, IOptions<OpcoesDublagem> opcoes) : IAvaliacaoDublagem
{
    /// <summary>Taxa do áudio mandado ao juiz (o Qwen2.5-Omni ouve a 16 kHz).</summary>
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
        var info = await conversor.ObterInfoAsync(pedido.Midia, cancellationToken).ConfigureAwait(false);
        var faixa = Dublador.Faixa(info, Idiomas.Normalizar(pedido.Origem));
        var pasta = Path.Combine(Path.GetTempPath(), "transcritor-avaliacao-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(pasta);
        try
        {
            var pcmOriginal = Path.Combine(pasta, "original.pcm");
            var pcmDublada = Path.Combine(pasta, "dublada.pcm");
            await ffmpeg.ExtrairPcmAsync(pedido.Midia, faixa, Taxa, false, pcmOriginal, cancellationToken).ConfigureAwait(false);
            await ffmpeg.ExtrairPcmAsync(pedido.Dublada, 0, Taxa, false, pcmDublada, cancellationToken).ConfigureAwait(false);

            var notas = new NotasFala?[pedido.Falas.Count];
            progresso?.Report(new(EtapaProcessamento.AvaliandoDublagem, 0));
            await using (var original = File.OpenRead(pcmOriginal))
            await using (var dublada = File.OpenRead(pcmDublada))
            {
                for (var i = 0; i < pedido.Falas.Count; i++)
                {
                    var (inicio, fim) = Janela(pedido.Falas[i], o.Margem);
                    var p = new PedidoJuiz(
                        await TrechoAsync(original, inicio, fim, cancellationToken).ConfigureAwait(false),
                        await TrechoAsync(dublada, inicio, fim, cancellationToken).ConfigureAwait(false),
                        pedido.Falas[i].Original, pedido.Falas[i].Texto, pedido.Origem, pedido.Destino)
                    {
                        Antes = Contexto(pedido.Falas, i - o.FalasContexto, i),
                        Depois = Contexto(pedido.Falas, i + 1, i + 1 + o.FalasContexto),
                        EmocaoPedida = pedido.Falas[i].Emocao,
                    };
                    notas[i] = await NotasAsync(p, cancellationToken).ConfigureAwait(false);
                    progresso?.Report(new(EtapaProcessamento.AvaliandoDublagem, Math.Round((i + 1) * 100.0 / pedido.Falas.Count, 1)));
                }
            }

            return Julgar(pedido.Falas, notas, o.NotaMinima, pedido.Tentativa, juiz.Identificador);
        }
        finally
        {
            if (juiz is IDescarregavel d)
            {
                await d.DescarregarAsync(cancellationToken).ConfigureAwait(false);
            }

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
    /// Janela que o juiz ouve: da boca original (o início da dublada menos o atraso) ou da voz dublada, o que vier antes,
    /// até o fim da dublada, com <paramref name="margem"/> dos dois lados.
    /// </summary>
    internal static (double Inicio, double Fim) Janela(FalaDublada fala, double margem)
    {
        ArgumentNullException.ThrowIfNull(fala);
        var inicio = Math.Min(fala.Inicio, fala.Inicio - fala.Atraso);
        return (Math.Max(0, inicio - margem), Math.Max(inicio, fala.Fim) + margem);
    }

    /// <summary>Falas de <paramref name="de"/> até antes de <paramref name="ate"/>, "original → dublagem", separadas por " | ".</summary>
    internal static string? Contexto(IReadOnlyList<FalaDublada> falas, int de, int ate)
    {
        var lista = Enumerable.Range(Math.Max(0, de), Math.Max(0, Math.Min(falas.Count, ate) - Math.Max(0, de)))
            .Select(k => $"\"{falas[k].Original}\" → \"{falas[k].Texto}\"")
            .ToList();
        return lista.Count == 0 ? null : string.Join(" | ", lista);
    }

    /// <summary>WAV 16 kHz de um trecho do PCM cru (o que passar do fim fica de fora).</summary>
    private static async Task<byte[]> TrechoAsync(FileStream pcm, double inicio, double fim, CancellationToken cancellationToken)
    {
        var de = (long)Math.Floor(inicio * Taxa) * 2;
        var ate = Math.Min(pcm.Length, (long)Math.Ceiling(fim * Taxa) * 2);
        var bytes = new byte[Math.Max(0, ate - de)];
        if (bytes.Length > 0)
        {
            pcm.Seek(de, SeekOrigin.Begin);
            await pcm.ReadExactlyAsync(bytes, cancellationToken).ConfigureAwait(false);
        }

        var amostras = new short[bytes.Length / 2];
        for (var i = 0; i < amostras.Length; i++)
        {
            amostras[i] = BinaryPrimitives.ReadInt16LittleEndian(bytes.AsSpan(i * 2));
        }

        return VozGerada.Escrever(amostras, Taxa);
    }

    private async Task<NotasFala?> NotasAsync(PedidoJuiz p, CancellationToken cancellationToken)
    {
        var chave = Chave(juiz.Identificador, p);
        var pastaCache = Path.Combine(_opcoes.PastaCache ?? Path.Combine(Path.GetTempPath(), "transcritor-dublagem-cache"), "avaliacao");
        var arquivo = Path.Combine(pastaCache, chave[..2], chave + ".json");
        if (File.Exists(arquivo))
        {
            try
            {
                if (JsonSerializer.Deserialize<NotasFala>(await File.ReadAllTextAsync(arquivo, cancellationToken).ConfigureAwait(false), Json) is { } guardada)
                {
                    return guardada;
                }
            }
            catch (JsonException)
            {
            }
        }

        var notas = await juiz.AvaliarAsync(p, cancellationToken).ConfigureAwait(false);
        if (notas is not null)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(arquivo)!);
            await File.WriteAllTextAsync(arquivo + ".tmp", JsonSerializer.Serialize(notas, Json), cancellationToken).ConfigureAwait(false);
            File.Move(arquivo + ".tmp", arquivo, overwrite: true);
        }

        return notas;
    }

    private static string Chave(string juiz, PedidoJuiz p)
    {
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var parte in new[] { juiz, p.Original, p.Texto, p.Origem, p.Destino, p.Antes ?? "", p.Depois ?? "", p.EmocaoPedida ?? "" })
        {
            sha.AppendData(Encoding.UTF8.GetBytes(parte));
            sha.AppendData([0]);
        }

        sha.AppendData(p.AudioOriginal);
        sha.AppendData(p.AudioDublado);
        return Convert.ToHexStringLower(sha.GetHashAndReset());
    }

    /// <summary>A fala precisa ser refeita: sem nota, com problema grave ou abaixo do mínimo em naturalidade, emoção ou geral.</summary>
    internal static bool Reprovada(NotasFala? n, double minima) =>
        n is null || n.ProblemaGrave || n.Naturalidade < minima || n.Emocao < minima || n.Geral < minima;

    /// <summary>
    /// Critério de aprovação (pedido do usuário, 2026-11-29): média de naturalidade, expressividade emocional e qualidade
    /// geral de pelo menos <paramref name="minima"/>, ponderada pela duração de cada fala, sem nenhuma fala com problema
    /// grave. Fala que o juiz não conseguiu avaliar também impede a aprovação: nada é liberado sem ter sido ouvido.
    /// </summary>
    internal static ResultadoAvaliacao Julgar(
        IReadOnlyList<FalaDublada> falas, IReadOnlyList<NotasFala?> notas, double minima, int tentativa, string? juiz)
    {
        ArgumentNullException.ThrowIfNull(falas);
        ArgumentNullException.ThrowIfNull(notas);
        var avaliadas = falas.Select((f, i) => new AvaliacaoFala(i, f.Inicio, f.Fim, notas[i], Reprovada(notas[i], minima))).ToList();
        var com = avaliadas.Where(a => a.Notas is not null).ToList();
        double? Media(Func<NotasFala, double> nota)
        {
            var peso = com.Sum(a => Peso(a));
            return peso <= 0 ? null : Math.Round(com.Sum(a => nota(a.Notas!) * Peso(a)) / peso, 2);
        }

        var naturalidade = Media(n => n.Naturalidade);
        var emocao = Media(n => n.Emocao);
        var geral = Media(n => n.Geral);
        if (falas.Count == 0 || com.Count == 0)
        {
            return new ResultadoAvaliacao(SituacaoAvaliacao.NaoAvaliada, tentativa, null, null, null, avaliadas, juiz)
            {
                Motivo = falas.Count == 0 ? "a dublagem não tem falas" : "o avaliador não deu nota a nenhuma fala",
            };
        }

        var motivos = new List<string>();
        var abaixo = new List<string>();
        if (naturalidade < minima)
        {
            abaixo.Add($"naturalidade {N(naturalidade.Value)}");
        }

        if (emocao < minima)
        {
            abaixo.Add($"emoção {N(emocao.Value)}");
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
            motivos.Add($"{semNota.Count} fala(s) sem nota do avaliador ({Tempos(semNota)})");
        }

        var situacao = motivos.Count == 0 ? SituacaoAvaliacao.Aprovada : SituacaoAvaliacao.PrecisaRevisao;
        return new ResultadoAvaliacao(situacao, tentativa, naturalidade, emocao, geral, avaliadas, juiz)
        {
            Motivo = motivos.Count == 0 ? null : string.Join("; ", motivos),
        };

        static double Peso(AvaliacaoFala a) => Math.Max(0.3, a.Fim - a.Inicio);
    }

    /// <summary>
    /// Correções para a próxima tentativa: cada fala reprovada ganha uma semente nova (outra interpretação), a emoção e a
    /// entrega que o juiz sugeriu e, se ele ouviu sentido trocado numa fala encurtada ou alongada, a tradução completa
    /// sem adaptar. As correções de tentativas anteriores das falas que agora passaram ficam, para a próxima tentativa
    /// repetir a interpretação aprovada (a voz vem do cache). Fala sem nota não é refeita: outra voz não faz o juiz ler.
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
            var emocao = n.EmocaoSugerida is null && n.EntregaSugerida is null
                ? null
                : EmocaoFalas.Etiqueta(new EmocaoFala(n.EmocaoSugerida ?? "neutral", n.EntregaSugerida ?? "normal")) ?? "neutral";
            var motivo = string.Join("; ", n.Problemas.Append(n.Instrucao ?? string.Empty).Where(t => !string.IsNullOrWhiteSpace(t)));
            lista[(f.Frases[0], f.Parte)] = new CorrecaoFala(f.Frases[0], f.Parte)
            {
                Emocao = emocao,
                Semente = SementeDaTentativa(proximaTentativa),
                SemAdaptar = n.Fidelidade < minima && (f.Encurtada || f.Alongada),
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
}
