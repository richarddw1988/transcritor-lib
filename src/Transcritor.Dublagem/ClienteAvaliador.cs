using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;
using Transcritor.Core.Contratos;
using Transcritor.Core.Erros;
using Transcritor.Core.Processos;

namespace Transcritor.Dublagem;

/// <summary>
/// Cliente do serviço <c>avaliador</c> (docker/avaliador: medidor local, UTMOS e medidas de tom, intensidade e pausas, sem
/// modelo de linguagem): POST /medir, /descarregar, GET /health. É o ouvido da avaliação automática
/// (<see cref="AvaliacaoDublagem"/>).
/// </summary>
public sealed class ClienteAvaliador(HttpClient http, IOptions<OpcoesDublagem> opcoes)
    : IMedidorVoz, IServicoVerificavel, IDescarregavel
{
    internal const string Nome = "Medidor da dublagem";

    /// <summary>Muda quando o que o serviço mede muda, para não usar medidas velhas do cache.</summary>
    internal const int Versao = 1;

    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    private readonly OpcoesAvaliacaoDublagem _opcoes = opcoes.Value.Avaliacao;

    public string NomeServico => Nome;

    public string Identificador => $"utmos22-sinal{Versao}";

    private Uri Base => http.BaseAddress ?? _opcoes.AvaliadorUrl;

    public async Task<IReadOnlyList<MedidasAudio>> MedirAsync(IReadOnlyList<AudioParaMedir> audios, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(audios);
        var corpo = new CorpoMedir([.. audios.Select(a => new AudioCorpo(Convert.ToBase64String(a.Wav), a.Naturalidade))]);
        // Corpo com tamanho conhecido: o http.server do Python lê pelo Content-Length e não entende chunked.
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
        if (medidas is null || medidas.Count != audios.Count)
        {
            throw new TranscritorException($"O {Nome} em {Base} devolveu {medidas?.Count ?? 0} medidas para {audios.Count} áudios.");
        }

        return [.. medidas.Select(m => new MedidasAudio
        {
            Utmos = m.Utmos,
            VozSegundos = m.VozSegundos ?? 0,
            TomMedianaHz = m.TomMedianaHz,
            TomFaixa = m.TomFaixaSt,
            TomDesvio = m.TomDesvioSt,
            IntensidadeFaixa = m.IntensidadeFaixaDb,
            PausaMaior = m.PausaMaiorS,
            SilencioFracao = m.SilencioFracao,
        })];
    }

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

    private sealed record CorpoMedir([property: JsonPropertyName("audios")] IReadOnlyList<AudioCorpo> Audios);

    private sealed record AudioCorpo([property: JsonPropertyName("wav")] string Wav, [property: JsonPropertyName("utmos")] bool Utmos);

    private sealed record RespostaMedir([property: JsonPropertyName("medidas")] IReadOnlyList<MedidaCorpo>? Medidas);

    private sealed record MedidaCorpo(
        [property: JsonPropertyName("utmos")] double? Utmos,
        [property: JsonPropertyName("voz_segundos")] double? VozSegundos,
        [property: JsonPropertyName("tom_mediana_hz")] double? TomMedianaHz,
        [property: JsonPropertyName("tom_faixa_st")] double? TomFaixaSt,
        [property: JsonPropertyName("tom_desvio_st")] double? TomDesvioSt,
        [property: JsonPropertyName("intensidade_faixa_db")] double? IntensidadeFaixaDb,
        [property: JsonPropertyName("pausa_maior_s")] double? PausaMaiorS,
        [property: JsonPropertyName("silencio_fracao")] double? SilencioFracao);
}
