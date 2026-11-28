using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.Extensions.Options;
using Transcritor.Core;
using Transcritor.Core.Contratos;
using Transcritor.Traducao.Ollama;

namespace Transcritor.Traducao;

/// <summary>
/// Reescreve a tradução mais curta para a dublagem caber no tempo, ou mais longa para durar o tempo da boca, com um
/// modelo de instrução do Ollama (<see cref="OpcoesTraducao.ModeloDublagem"/>) e JSON Schema. Corta muletas e
/// repetições, nunca termos técnicos; ao alongar, não acrescenta informação.
/// </summary>
internal sealed class AdaptadorDublagemOllama(ClienteOllama ollama, IOptions<OpcoesTraducao> opcoes) : IAdaptadorDublagem, IDescarregavel
{
    /// <summary>Mudar o prompt exige subir a versão (entra na chave do cache).</summary>
    public const int Versao = 2;

    private static readonly JsonSerializerOptions Json = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        PropertyNameCaseInsensitive = true,
    };

    private static readonly JsonElement Esquema = JsonDocument.Parse("""
        {"type":"object","properties":{"curta":{"type":"string"}},"required":["curta"]}
        """).RootElement.Clone();

    private static readonly JsonElement EsquemaLonga = JsonDocument.Parse("""
        {"type":"object","properties":{"longa":{"type":"string"}},"required":["longa"]}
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
            var curta = SemContagem(JsonSerializer.Deserialize<Resposta>(resposta, Json)?.Curta);
            return string.IsNullOrWhiteSpace(curta) ? pedido.Traducao : curta;
        }
        catch (JsonException)
        {
            return pedido.Traducao;
        }
    }

    public async Task<string> AlongarAsync(PedidoAlongar pedido, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        var portugues = Idiomas.Normalizar(pedido.Destino) == Idiomas.Portugues;
        var idioma = portugues ? "Brazilian Portuguese" : "English";
        var marcas = portugues ? "né, viu, aí, hein, sabe, realmente, não é mesmo?" : "right?, okay, really, huh, isn't it?";

        // Só proibir não bastou: em frase curta o modelo não tinha outro jeito e punha "realmente" ("Eles realmente querem
        // vir?", "Estou realmente feliz, sim."). Com os exemplos, "Será que eles querem vir?" e "Será que isso é se exibir?".
        var exemplos = portugues
            ? "Good ways to make it longer: the subject pronoun ('Estou feliz.' -> 'Eu estou feliz.'), 'será que' in a yes/no " +
              "question ('Eles querem vir?' -> 'Será que eles querem vir?'), a word the situation already implies ('vir' -> " +
              "'vir junto', 'ir' -> 'ir com a gente'), the longer form of a word ('logo' -> 'mais tarde'). Never use 'realmente', " +
              "'muito', 'mesmo', 'de verdade', 'sim' or a question tag at the end. "
            : "Good ways to make it longer: the full form instead of the contraction ('I'm happy.' -> 'I am happy.'), a word the " +
              "situation already implies ('come' -> 'come along'). Never use 'really', 'very', 'indeed' or a question tag at the end. ";
        var ator = portugues ? "a Brazilian actor would naturally say it in a dubbed TV show" : "an actor would naturally say it in an English dub";

        // Medido no Malcolm (30 falas curtas): pedir caracteres fazia o modelo passar do tamanho e mudar o sentido; pedir
        // "só inserir" punha muleta no meio ("Estou, então, feliz, sabe?"); sem proibir, quase toda fala começava com "Olha".
        // Com muleta no fim permitida, saíam "Eles realmente querem vir, né?" e "tudo em mim é bem diferente, viu.", que o
        // usuário ouviu como fala estranha: agora são proibidas, e a fala cresce só pela forma mais completa.
        var sistema =
            $"You adapt a {idioma} translation for DUBBING. The actor on screen takes longer to say this line than the " +
            $"translation takes, so rewrite it a little longer: use between {pedido.MinimoPalavrasNovas} and " +
            $"{pedido.MaximoPalavrasNovas} more words than the translation. Say exactly the same thing, the way {ator}: the " +
            "subject pronoun when the language allows it, complete forms instead of short ones. Never add tags or " +
            $"intensifiers ({marcas}). Do not start the line with an interjection unless the original starts with one. " +
            "Keep every important word of the translation and keep the line unfinished if it is unfinished (it is one part of a " +
            "longer sentence). Never add facts, names, places, opinions, feelings or details that are not in the original line, " +
            "never add a new sentence, never put fillers in the middle of a phrase, never repeat a word, never abbreviate. " +
            exemplos + "Answer only the JSON.";
        var usuario = JsonSerializer.Serialize(
            new
            {
                original = pedido.Original, translation = pedido.Traducao, min_more_words = pedido.MinimoPalavrasNovas,
                max_more_words = pedido.MaximoPalavrasNovas,
            },
            Json);
        var resposta = await ollama.ConversarAsync(
            _opcoes.ModeloDublagem,
            [new MensagemChat("system", sistema), new MensagemChat("user", usuario)],
            EsquemaLonga,
            maxTokens: 400,
            cancellationToken).ConfigureAwait(false);
        try
        {
            var longa = SemContagem(JsonSerializer.Deserialize<RespostaLonga>(resposta, Json)?.Longa);
            return string.IsNullOrWhiteSpace(longa) ? pedido.Traducao : longa;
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

    /// <summary>
    /// Tira a contagem de caracteres que o modelo às vezes põe no fim ("... este estágio. (71)": 4 de 80 falas encurtadas
    /// no Malcolm), que a voz leria.
    /// </summary>
    internal static string? SemContagem(string? texto) =>
        texto is null ? null : System.Text.RegularExpressions.Regex.Replace(texto, @"\s*[(\[]\d+[)\]]\s*$", string.Empty).Trim();

    private sealed record Resposta(string? Curta);

    private sealed record RespostaLonga(string? Longa);

    private sealed record RespostaPartes(IReadOnlyList<string>? Partes);
}
