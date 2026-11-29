using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;
using Transcritor.Core.Contratos;
using Transcritor.Core.Erros;
using Transcritor.Core.Processos;

namespace Transcritor.Dublagem;

/// <summary>
/// Cliente do serviço <c>avaliador</c> (docker/avaliador): mede a voz original e a dublada de cada fala com o UTMOS22
/// strong (qualidade acústica) e o Praat (tom, intensidade, pausas, ritmo). POST /medir, /descarregar, GET /health.
/// </summary>
public sealed class ClienteMedidor(HttpClient http, IOptions<OpcoesDublagem> opcoes) : IMedidorVoz, IServicoVerificavel, IDescarregavel
{
    internal const string Nome = "Avaliador da dublagem (UTMOS e Praat)";

    /// <summary>Mudar as medidas do serviço exige subir a versão (entra na chave do cache).</summary>
    internal const int Versao = 1;

    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    private readonly OpcoesAvaliacaoDublagem _opcoes = opcoes.Value.Avaliacao;

    public string NomeServico => Nome;

    public string Identificador => $"utmos22-strong+praat:m{Versao}";

    private Uri Base => http.BaseAddress ?? _opcoes.AvaliadorUrl;

    public async Task<MedidasFala> MedirAsync(byte[] vozOriginal, byte[] vozDublada, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(vozOriginal);
        ArgumentNullException.ThrowIfNull(vozDublada);

        // Corpo com tamanho conhecido: o http.server do Python lê pelo Content-Length e não entende chunked.
        var corpo = new { audios = new[] { Convert.ToBase64String(vozOriginal), Convert.ToBase64String(vozDublada) } };
        using var conteudo = new ByteArrayContent(JsonSerializer.SerializeToUtf8Bytes(corpo));
        conteudo.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        using var resposta = await EnviarAsync(
            () => http.PostAsync(new Uri("medir", UriKind.Relative), conteudo, cancellationToken), cancellationToken).ConfigureAwait(false);
        var texto = await resposta.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        if (!resposta.IsSuccessStatusCode)
        {
            throw new TranscritorException($"O {Nome} em {Base} falhou ({(int)resposta.StatusCode}): {texto.Trim()}");
        }

        var medidas = JsonSerializer.Deserialize<RespostaMedir>(texto, Json)?.Medidas;
        if (medidas is not { Count: 2 })
        {
            throw new TranscritorException($"O {Nome} em {Base} respondeu sem as medidas das duas vozes: {texto.Trim()}");
        }

        return new MedidasFala(Converter(medidas[0]), Converter(medidas[1]));
    }

    private static MedidasVoz Converter(ItemMedidas m) => new()
    {
        Utmos = m.Utmos,
        FalaSegundos = m.FalaS ?? 0,
        Vozeado = m.Vozeado ?? 0,
        TomHz = m.TomHz,
        TomFaixa = m.TomFaixaSt,
        TomDesvio = m.TomDesvioSt,
        TomFinal = m.TomFinalSt,
        IntensidadeDb = m.IntensidadeDb,
        IntensidadeFaixa = m.IntensidadeFaixaDb,
        Pausas = m.Pausas ?? 0,
        PausasSegundos = m.PausasS ?? 0,
        SilabasPorSegundo = m.SilabasS,
    };

    /// <summary>Tira o UTMOS da GPU. Falha de rede é ignorada (o serviço pode estar fora do ar).</summary>
    public async Task DescarregarAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var pedido = ConteinerSobDemanda.MensagemSemLigar(HttpMethod.Post, new Uri("descarregar", UriKind.Relative));
            using var resposta = await http.SendAsync(pedido, cancellationToken).ConfigureAwait(false);
        }
        catch (HttpRequestException)
        {
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
        }
    }

    public async Task VerificarAsync(CancellationToken cancellationToken)
    {
        using var saude = await EnviarAsync(() => http.GetAsync(new Uri("health", UriKind.Relative), cancellationToken), cancellationToken)
            .ConfigureAwait(false);
        if (!saude.IsSuccessStatusCode)
        {
            throw new ServicoIndisponivelException($"O {Nome} em {Base} respondeu {(int)saude.StatusCode} no /health.");
        }
    }

    private async Task<HttpResponseMessage> EnviarAsync(Func<Task<HttpResponseMessage>> enviar, CancellationToken cancellationToken)
    {
        try
        {
            return await enviar().ConfigureAwait(false);
        }
        catch (HttpRequestException ex)
        {
            throw new ServicoIndisponivelException(
                $"O {Nome} não respondeu em {Base}. Suba o contêiner (docker compose up -d avaliador).", ex);
        }
        catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            throw new ServicoIndisponivelException(
                $"O {Nome} em {Base} não respondeu dentro do tempo limite ({http.Timeout}); aumente Avaliacao:Timeout.", ex);
        }
    }

    private sealed record RespostaMedir([property: JsonPropertyName("medidas")] IReadOnlyList<ItemMedidas>? Medidas);

    private sealed record ItemMedidas(
        [property: JsonPropertyName("utmos")] double? Utmos,
        [property: JsonPropertyName("fala_s")] double? FalaS,
        [property: JsonPropertyName("vozeado")] double? Vozeado,
        [property: JsonPropertyName("tom_hz")] double? TomHz,
        [property: JsonPropertyName("tom_faixa_st")] double? TomFaixaSt,
        [property: JsonPropertyName("tom_desvio_st")] double? TomDesvioSt,
        [property: JsonPropertyName("tom_final_st")] double? TomFinalSt,
        [property: JsonPropertyName("intensidade_db")] double? IntensidadeDb,
        [property: JsonPropertyName("intensidade_faixa_db")] double? IntensidadeFaixaDb,
        [property: JsonPropertyName("pausas")] int? Pausas,
        [property: JsonPropertyName("pausas_s")] double? PausasS,
        [property: JsonPropertyName("silabas_s")] double? SilabasS);
}
