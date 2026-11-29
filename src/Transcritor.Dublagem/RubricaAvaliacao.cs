using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Transcritor.Core;
using Transcritor.Core.Contratos;

namespace Transcritor.Dublagem;

/// <summary>
/// O pedido ao juiz que ouve (texto que acompanha os dois áudios) e a leitura da resposta. Em inglês: o Qwen2.5-Omni
/// segue melhor instruções em inglês. O juiz descreve a emoção que ouve em cada áudio <b>antes</b> de dar as notas: os
/// modelos de áudio tendem a julgar a emoção pelas palavras (estudo LISTEN, arXiv 2510.10444), e a descrição obriga a
/// olhar o som; a original vem primeiro como referência.
/// </summary>
internal static partial class RubricaAvaliacao
{
    /// <summary>Mudar o pedido ou a leitura exige subir a versão (entra na chave do cache das notas).</summary>
    internal const int Versao = 1;

    internal static readonly string[] Emocoes = ["neutral", "happy", "sad", "angry", "scared", "surprised"];

    internal static readonly string[] Entregas = ["normal", "shouting", "whisper"];

    internal const string Sistema =
        "You are a strict dubbing director. You LISTEN to audio and judge the voice acting, not the words. " +
        "Answer only with one JSON object.";

    /// <summary>Texto do pedido; o áudio 1 é a original e o áudio 2 a dublada, na mesma janela de tempo.</summary>
    internal static string Pedido(PedidoJuiz p)
    {
        ArgumentNullException.ThrowIfNull(p);
        var origem = NomeIdioma(p.Origem);
        var destino = NomeIdioma(p.Destino);
        var sb = new StringBuilder();
        sb.Append(CultureInfo.InvariantCulture, $"Audio 1 is a scene from the ORIGINAL ({origem}). Audio 2 is the same moment DUBBED into {destino} by a synthetic voice. ");
        sb.Append("Both have the background of the scene; judge only the line below.\n");
        if (!string.IsNullOrWhiteSpace(p.Antes))
        {
            sb.Append("Previous lines: ").Append(p.Antes).Append('\n');
        }

        sb.Append("Original line: \"").Append(p.Original).Append("\"\n");
        sb.Append("Dubbed line: \"").Append(p.Texto).Append("\"\n");
        if (!string.IsNullOrWhiteSpace(p.Depois))
        {
            sb.Append("Next lines: ").Append(p.Depois).Append('\n');
        }

        if (!string.IsNullOrWhiteSpace(p.EmocaoPedida))
        {
            sb.Append("The synthetic voice was asked to sound: ").Append(p.EmocaoPedida).Append('\n');
        }

        sb.Append(
            "\nFill the JSON in this order:\n" +
            "emotion_original: the emotion and intensity you HEAR in the actor's voice in audio 1 (tone, loudness, pitch), not in the words.\n" +
            "emotion_dubbed: the same for the dubbed voice in audio 2.\n" +
            "problems: short list of concrete problems you hear in audio 2 (flat or monotone, robotic, wrong emotion, wrong word stress, " +
            "rushed, too slow, unnatural pauses, cut off, mumbled, meaning differs from the original). Empty if none.\n" +
            "Scores from 0 to 10 for audio 2, compared with audio 1 (10 = as good as a professional dub actor, 5 = clearly synthetic, " +
            "0 = unusable): naturalness, emotion (same emotion and intensity as the actor), prosody (intonation varies like real speech), " +
            "rhythm (pace, pauses, fluency), emphasis (stress on the right words), not_robotic (10 = not robotic or monotone at all), " +
            "fidelity (same meaning and intention as the original), overall.\n" +
            "serious: true if there is a serious acting problem: opposite or missing emotion where the actor is clearly emotional, " +
            "different meaning, the line is cut or unintelligible.\n" +
            "fix: one sentence telling the voice actor what to change in the next take (empty if nothing).\n" +
            "fix_emotion: the emotion the next take should have, one of neutral, happy, sad, angry, scared, surprised.\n" +
            "fix_delivery: one of normal, shouting, whisper.");
        return sb.ToString();
    }

    private static string NomeIdioma(string codigo) => Idiomas.Normalizar(codigo) switch
    {
        Idiomas.Portugues => "Brazilian Portuguese",
        Idiomas.Ingles => "English",
        var c => c,
    };

    /// <summary>Esquema JSON da resposta (o serviço o manda no pedido; o modelo nem sempre o segue, a leitura é tolerante).</summary>
    internal const string Esquema =
        """{"type":"object","properties":{"emotion_original":{"type":"string"},"emotion_dubbed":{"type":"string"},"problems":{"type":"array","items":{"type":"string"}},"naturalness":{"type":"number"},"emotion":{"type":"number"},"prosody":{"type":"number"},"rhythm":{"type":"number"},"emphasis":{"type":"number"},"not_robotic":{"type":"number"},"fidelity":{"type":"number"},"overall":{"type":"number"},"serious":{"type":"boolean"},"fix":{"type":"string"},"fix_emotion":{"type":"string"},"fix_delivery":{"type":"string"}},"required":["emotion_original","emotion_dubbed","problems","naturalness","emotion","prosody","rhythm","emphasis","not_robotic","fidelity","overall","serious","fix","fix_emotion","fix_delivery"]}""";

    /// <summary>
    /// Lê a resposta do juiz: o 1º objeto JSON do texto (o modelo às vezes põe ```json em volta ou texto antes). Nulo se
    /// não houver objeto ou faltar uma das três notas do critério (naturalidade, emoção, geral). Notas fora de 0–10 são
    /// limitadas; nota de 0 a 1 com todas as outras também (escala 0–1) é multiplicada por 10.
    /// </summary>
    internal static NotasFala? Ler(string? resposta)
    {
        if (string.IsNullOrWhiteSpace(resposta))
        {
            return null;
        }

        var inicio = resposta.IndexOf('{', StringComparison.Ordinal);
        var fim = resposta.LastIndexOf('}');
        if (inicio < 0 || fim <= inicio)
        {
            return null;
        }

        JsonElement raiz;
        try
        {
            using var doc = JsonDocument.Parse(resposta[inicio..(fim + 1)]);
            raiz = doc.RootElement.Clone();
        }
        catch (JsonException)
        {
            return null;
        }

        if (raiz.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var nomes = new[] { "naturalness", "emotion", "prosody", "rhythm", "emphasis", "not_robotic", "fidelity", "overall" };
        var notas = nomes.Select(n => Numero(raiz, n)).ToArray();
        if (notas[0] is null || notas[1] is null || notas[7] is null)
        {
            return null;
        }

        var presentes = notas.Where(n => n is not null).Select(n => n!.Value).ToList();
        var escala = presentes.All(n => n is >= 0 and <= 1) && presentes.Any(n => n is > 0 and < 1) ? 10 : 1;
        double N(int i) => Math.Clamp((notas[i] ?? notas[7]!.Value) * escala, 0, 10);

        return new NotasFala
        {
            Naturalidade = N(0),
            Emocao = N(1),
            Prosodia = N(2),
            Ritmo = N(3),
            Enfase = N(4),
            SemRobotico = N(5),
            Fidelidade = N(6),
            Geral = N(7),
            ProblemaGrave = raiz.TryGetProperty("serious", out var g) && (g.ValueKind == JsonValueKind.True
                || (g.ValueKind == JsonValueKind.String && string.Equals(g.GetString(), "true", StringComparison.OrdinalIgnoreCase))),
            Problemas = Lista(raiz, "problems"),
            EmocaoOriginal = Texto(raiz, "emotion_original"),
            EmocaoDublada = Texto(raiz, "emotion_dubbed"),
            Instrucao = Texto(raiz, "fix"),
            EmocaoSugerida = Escolha(Texto(raiz, "fix_emotion"), Emocoes),
            EntregaSugerida = Escolha(Texto(raiz, "fix_delivery"), Entregas),
        };
    }

    private static double? Numero(JsonElement raiz, string nome)
    {
        if (!raiz.TryGetProperty(nome, out var v))
        {
            return null;
        }

        return v.ValueKind switch
        {
            JsonValueKind.Number => v.GetDouble(),
            JsonValueKind.String when NumeroNoTexto().Match(v.GetString() ?? string.Empty) is { Success: true } m
                => double.Parse(m.Value.Replace(',', '.'), CultureInfo.InvariantCulture),
            _ => null,
        };
    }

    private static string? Texto(JsonElement raiz, string nome) =>
        raiz.TryGetProperty(nome, out var v) && v.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(v.GetString())
            ? v.GetString()!.Trim()
            : null;

    private static List<string> Lista(JsonElement raiz, string nome)
    {
        if (!raiz.TryGetProperty(nome, out var v))
        {
            return [];
        }

        return v.ValueKind switch
        {
            JsonValueKind.Array => v.EnumerateArray()
                .Where(e => e.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(e.GetString()))
                .Select(e => e.GetString()!.Trim())
                .ToList(),
            JsonValueKind.String when !string.IsNullOrWhiteSpace(v.GetString()) => [v.GetString()!.Trim()],
            _ => [],
        };
    }

    /// <summary>A opção da lista que aparece na resposta ("Angry." → "angry"); nula se nenhuma.</summary>
    private static string? Escolha(string? texto, string[] opcoes) =>
        texto is null ? null : opcoes.FirstOrDefault(o => texto.Contains(o, StringComparison.OrdinalIgnoreCase));

    [GeneratedRegex(@"\d+(?:[.,]\d+)?")]
    private static partial Regex NumeroNoTexto();
}
