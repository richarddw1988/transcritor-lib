using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Transcritor.Core.Contratos;

namespace Transcritor.Dublagem;

/// <summary>
/// Leitura e gravação dos arquivos que a dublagem grava ao lado da mídia: o relatório das falas
/// (<c>&lt;mídia&gt;.dublagem.json</c>, lista de <see cref="FalaDublada"/>) e a avaliação
/// (<c>&lt;mídia&gt;.avaliacao.json</c>, <see cref="ResultadoAvaliacao"/>).
/// </summary>
public static class JsonDublagem
{
    private static readonly JsonSerializerOptions Opcoes = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    /// <summary>Falas do relatório <c>.dublagem.json</c>.</summary>
    public static async Task<IReadOnlyList<FalaDublada>> LerFalasAsync(string relatorio, CancellationToken cancellationToken)
    {
        await using var arquivo = File.OpenRead(relatorio);
        return await JsonSerializer.DeserializeAsync<List<FalaDublada>>(arquivo, Opcoes, cancellationToken).ConfigureAwait(false) ?? [];
    }

    /// <summary>JSON da avaliação (o mesmo do arquivo <c>.avaliacao.json</c>).</summary>
    public static string SerializarAvaliacao(ResultadoAvaliacao avaliacao) => JsonSerializer.Serialize(avaliacao, Opcoes);

    /// <summary>Lê o <c>.avaliacao.json</c>: o app que toca a mídia confere <see cref="ResultadoAvaliacao.Aprovada"/> antes.</summary>
    public static async Task<ResultadoAvaliacao?> LerAvaliacaoAsync(string arquivo, CancellationToken cancellationToken)
    {
        await using var fluxo = File.OpenRead(arquivo);
        return await JsonSerializer.DeserializeAsync<ResultadoAvaliacao>(fluxo, Opcoes, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Caminho do arquivo da avaliação de uma mídia dublada.</summary>
    public static string CaminhoAvaliacao(string midiaDublada) => midiaDublada + ".avaliacao.json";
}
