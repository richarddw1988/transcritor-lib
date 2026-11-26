using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.Extensions.Options;
using Transcritor.Core;
using Transcritor.Core.Contratos;
using Transcritor.Traducao.Ollama;

namespace Transcritor.Traducao;

/// <summary>
/// Reescreve a tradução mais curta para a dublagem caber no tempo, com um modelo de instrução do Ollama
/// (<see cref="OpcoesTraducao.ModeloDublagem"/>) e JSON Schema. Corta muletas e repetições, nunca termos técnicos.
/// </summary>
internal sealed class AdaptadorDublagemOllama(ClienteOllama ollama, IOptions<OpcoesTraducao> opcoes) : IAdaptadorDublagem, IDescarregavel
{
    /// <summary>Mudar o prompt exige subir a versão (entra na chave do cache).</summary>
    public const int Versao = 1;

    private static readonly JsonSerializerOptions Json = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        PropertyNameCaseInsensitive = true,
    };

    private static readonly JsonElement Esquema = JsonDocument.Parse("""
        {"type":"object","properties":{"curta":{"type":"string"}},"required":["curta"]}
        """).RootElement.Clone();

    private static readonly JsonElement EsquemaPartes = JsonDocument.Parse("""
        {"type":"object","properties":{"partes":{"type":"array","items":{"type":"string"}}},"required":["partes"]}
        """).RootElement.Clone();

    private readonly OpcoesTraducao _opcoes = opcoes.Value;

    public string Identificador => $"ollama:{_opcoes.ModeloDublagem}:d{Versao}";

    public async Task<string> EncurtarAsync(PedidoEncurtar pedido, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        var idioma = Idiomas.Normalizar(pedido.Destino) == Idiomas.Portugues ? "Brazilian Portuguese" : "English";
        var sistema =
            $"You adapt a {idioma} translation for DUBBING: the new line must be spoken in less time, so it must have at most " +
            $"{pedido.MaximoCaracteres} characters. Keep the full meaning of the original. Remove only filler words (so, okay, " +
            "alright, you know, I mean, basically, actually, então, né, tipo), repetitions and redundant words; prefer shorter " +
            "synonyms. Never drop or change names, numbers, commands, file names or technical terms (keep them exactly as in the " +
            $"translation). Natural spoken {idioma}. Answer only the JSON.";
        var usuario = JsonSerializer.Serialize(
            new { original = pedido.Original, translation = pedido.Traducao, max_characters = pedido.MaximoCaracteres }, Json);
        var resposta = await ollama.ConversarAsync(
            _opcoes.ModeloDublagem,
            [new MensagemChat("system", sistema), new MensagemChat("user", usuario)],
            Esquema,
            maxTokens: 400,
            cancellationToken).ConfigureAwait(false);
        try
        {
            var curta = JsonSerializer.Deserialize<Resposta>(resposta, Json)?.Curta?.Trim();
            return string.IsNullOrWhiteSpace(curta) ? pedido.Traducao : curta;
        }
        catch (JsonException)
        {
            return pedido.Traducao;
        }
    }

    public async Task<IReadOnlyList<string>?> DividirAsync(PedidoDividir pedido, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        var idioma = Idiomas.Normalizar(pedido.Destino) == Idiomas.Portugues ? "Brazilian Portuguese" : "English";
        var sistema =
            $"An original sentence was spoken in {pedido.PartesOriginal.Count} parts, with pauses between them. Split its " +
            $"{idioma} translation into exactly {pedido.PartesOriginal.Count} consecutive parts, so that each part matches the " +
            "meaning of the original part with the same number. Use every word of the translation exactly once, in the same " +
            "order, without adding, removing or changing any word; only choose where to cut. Answer only the JSON.";
        var usuario = JsonSerializer.Serialize(new { original_parts = pedido.PartesOriginal, translation = pedido.Traducao }, Json);
        var resposta = await ollama.ConversarAsync(
            _opcoes.ModeloDublagem,
            [new MensagemChat("system", sistema), new MensagemChat("user", usuario)],
            EsquemaPartes,
            maxTokens: 800,
            cancellationToken).ConfigureAwait(false);
        try
        {
            return JsonSerializer.Deserialize<RespostaPartes>(resposta, Json)?.Partes;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public Task DescarregarAsync(CancellationToken cancellationToken) => ollama.DescarregarAsync(_opcoes.ModeloDublagem, cancellationToken);

    private sealed record Resposta(string? Curta);

    private sealed record RespostaPartes(IReadOnlyList<string>? Partes);
}
