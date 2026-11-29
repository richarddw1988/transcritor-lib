using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;
using Transcritor.Core.Contratos;
using Transcritor.Core.Erros;
using Transcritor.Core.Processos;

namespace Transcritor.Dublagem;

/// <summary>
/// Cliente do serviço <c>avaliador</c> (docker/avaliador: Qwen2.5-Omni, um modelo que ouve áudio): POST /ouvir,
/// /descarregar, GET /health. É o juiz da avaliação automática (<see cref="AvaliacaoDublagem"/>).
/// </summary>
public sealed class ClienteAvaliador(HttpClient http, IOptions<OpcoesDublagem> opcoes)
    : IJuizDublagem, IServicoVerificavel, IDescarregavel
{
    internal const string Nome = "Avaliador (IA que ouve a dublagem)";

    /// <summary>Respostas sem JSON legível pedidas de novo, com amostragem (a 1ª é sem: sempre a mesma).</summary>
    internal const int TentativasLeitura = 2;

    private readonly OpcoesAvaliacaoDublagem _opcoes = opcoes.Value.Avaliacao;

    public string NomeServico => Nome;

    public string Identificador => $"{_opcoes.Modelo}-rubrica{RubricaAvaliacao.Versao}";

    private Uri Base => http.BaseAddress ?? _opcoes.AvaliadorUrl;

    public async Task<NotasFala?> AvaliarAsync(PedidoJuiz pedido, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        var texto = RubricaAvaliacao.Pedido(pedido);
        var audios = new[] { Convert.ToBase64String(pedido.AudioOriginal), Convert.ToBase64String(pedido.AudioDublado) };
        for (var tentativa = 0; tentativa < TentativasLeitura; tentativa++)
        {
            var resposta = await OuvirAsync(
                new CorpoOuvir(_opcoes.Modelo, RubricaAvaliacao.Sistema, texto, audios, RubricaAvaliacao.Esquema, 400, tentativa > 0, tentativa),
                cancellationToken).ConfigureAwait(false);
            if (RubricaAvaliacao.Ler(resposta) is { } notas)
            {
                return notas;
            }
        }

        return null;
    }

    private async Task<string?> OuvirAsync(CorpoOuvir corpo, CancellationToken cancellationToken)
    {
        // Corpo com tamanho conhecido: o http.server do Python lê pelo Content-Length e não entende chunked.
        using var conteudo = new ByteArrayContent(JsonSerializer.SerializeToUtf8Bytes(corpo));
        conteudo.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        using var resposta = await EnviarAsync(
            () => http.PostAsync(new Uri("ouvir", UriKind.Relative), conteudo, cancellationToken), cancellationToken).ConfigureAwait(false);
        var texto = await resposta.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        if (!resposta.IsSuccessStatusCode)
        {
            throw new TranscritorException($"O {Nome} em {Base} falhou ({(int)resposta.StatusCode}): {texto.Trim()}");
        }

        try
        {
            return JsonSerializer.Deserialize<RespostaOuvir>(texto)?.Resposta;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Tira o modelo da GPU. Falha de rede é ignorada (o serviço pode estar fora do ar).</summary>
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

    private sealed record CorpoOuvir(
        [property: JsonPropertyName("modelo")] string Modelo,
        [property: JsonPropertyName("sistema")] string Sistema,
        [property: JsonPropertyName("texto")] string Texto,
        [property: JsonPropertyName("audios")] IReadOnlyList<string> Audios,
        [property: JsonPropertyName("esquema")] string Esquema,
        [property: JsonPropertyName("max_tokens")] int MaxTokens,
        [property: JsonPropertyName("amostrar")] bool Amostrar,
        [property: JsonPropertyName("semente")] int Semente);

    private sealed record RespostaOuvir([property: JsonPropertyName("resposta")] string? Resposta);
}
