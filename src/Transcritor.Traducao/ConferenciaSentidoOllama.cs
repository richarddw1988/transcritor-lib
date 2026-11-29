using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.Extensions.Options;
using Transcritor.Core;
using Transcritor.Core.Contratos;
using Transcritor.Traducao.Ollama;

namespace Transcritor.Traducao;

/// <summary>
/// Confere, pelo texto, se cada fala da dublagem diz o mesmo que o original, com o modelo de instrução do Ollama que já
/// adapta a dublagem (<see cref="OpcoesTraducao.ModeloDublagem"/>, gemma3:12b) e JSON Schema. Paráfrase, gíria e corte
/// para caber na boca valem; o que conta é pergunta, afirmação, intenção e atitude de quem fala. No Malcolm, "What are you
/// looking at?" → "O que você vê?" saiu com nota 3 ("a original é confrontacional, a dublagem é neutra") e "Que que você
/// tá olhando?" com 9, sem exemplo no pedido.
/// </summary>
internal sealed class ConferenciaSentidoOllama(ClienteOllama ollama, IOptions<OpcoesTraducao> opcoes) : IConferenciaSentido, IDescarregavel
{
    /// <summary>Mudar o pedido exige subir a versão (entra na chave do cache).</summary>
    public const int Versao = 1;

    internal const string Instrucao =
        "You check DUBBING scripts. For each numbered line, compare the ORIGINAL with its DUBBED line, in the context of " +
        "the scene. Dubbing may rephrase, shorten, use slang or change words to fit the lips: that is fine. Flag only when " +
        "the dubbed line says something different: a different question or statement, changed intent or attitude of the " +
        "speaker, wrong person, negation lost, missing or invented information that matters. For each line give " +
        "same_meaning (true or false), score from 0 to 10 (10 = same meaning and intent, 7 = small nuance lost, " +
        "4 = noticeably different, 0 = opposite or unrelated) and problem: what changed, short, in Brazilian Portuguese " +
        "(empty if nothing). Answer only the JSON.";

    private static readonly JsonSerializerOptions Json = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        PropertyNameCaseInsensitive = true,
    };

    private static readonly JsonElement Esquema = JsonDocument.Parse("""
        {"type":"object","properties":{"linhas":{"type":"array","items":{"type":"object","properties":{"n":{"type":"integer"},"same_meaning":{"type":"boolean"},"score":{"type":"number"},"problem":{"type":"string"}},"required":["n","same_meaning","score","problem"]}}},"required":["linhas"]}
        """).RootElement.Clone();

    private readonly OpcoesTraducao _opcoes = opcoes.Value;

    public string Identificador => $"ollama:{_opcoes.ModeloDublagem}:s{Versao}";

    public async Task<IReadOnlyList<SentidoConferido?>?> ConferirAsync(PedidoSentido pedido, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        if (pedido.Falas.Count == 0)
        {
            return [];
        }

        var usuario = JsonSerializer.Serialize(
            new
            {
                original_language = Nome(pedido.Origem),
                dubbed_language = Nome(pedido.Destino),
                previous_original_lines = pedido.Antes,
                lines = pedido.Falas.Select((f, i) => new { n = i + 1, original = f.Original, dubbed = f.Texto }),
                next_original_lines = pedido.Depois,
            },
            Json);
        var resposta = await ollama.ConversarAsync(
            _opcoes.ModeloDublagem,
            [new MensagemChat("system", Instrucao), new MensagemChat("user", usuario)],
            Esquema,
            maxTokens: 100 + (90 * pedido.Falas.Count),
            cancellationToken).ConfigureAwait(false);
        return Ler(resposta, pedido.Falas.Count);
    }

    /// <summary>Resultados da resposta do modelo, na ordem das falas; item fora do esquema fica nulo.</summary>
    internal static IReadOnlyList<SentidoConferido?>? Ler(string resposta, int quantas)
    {
        try
        {
            var itens = JsonSerializer.Deserialize<Resposta>(resposta, Json)?.Linhas;
            if (itens is null)
            {
                return null;
            }

            var saida = new SentidoConferido?[quantas];
            foreach (var item in itens)
            {
                if (item.N is >= 1 && item.N <= quantas && item.SameMeaning is { } mantido && item.Score is { } nota)
                {
                    saida[item.N - 1] = new SentidoConferido(
                        mantido, Math.Clamp(nota, 0, 10), string.IsNullOrWhiteSpace(item.Problem) ? null : item.Problem.Trim());
                }
            }

            return saida;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public Task DescarregarAsync(CancellationToken cancellationToken) => ollama.DescarregarAsync(_opcoes.ModeloDublagem, cancellationToken);

    private static string Nome(string idioma) => Idiomas.Normalizar(idioma) switch
    {
        Idiomas.Portugues => "Brazilian Portuguese",
        Idiomas.Ingles => "English",
        var c => c,
    };

    private sealed record Resposta(IReadOnlyList<Item>? Linhas);

    private sealed record Item(
        int N,
        [property: System.Text.Json.Serialization.JsonPropertyName("same_meaning")] bool? SameMeaning,
        double? Score,
        string? Problem);
}
