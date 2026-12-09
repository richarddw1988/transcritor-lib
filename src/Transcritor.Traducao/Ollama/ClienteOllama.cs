using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;
using Transcritor.Core.Erros;
using Transcritor.Core.Processos;

namespace Transcritor.Traducao.Ollama;

internal sealed record MensagemChat(
    [property: JsonPropertyName("role")] string Papel,
    [property: JsonPropertyName("content")] string Conteudo);

/// <summary>Chamadas ao Ollama: POST /api/chat (sem streaming), GET /api/version e /api/tags.</summary>
internal sealed class ClienteOllama(HttpClient http, IOptions<OpcoesTraducao> opcoes)
{
    internal const string Nome = "Ollama";

    private static readonly JsonSerializerOptions Json = new() { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

    private readonly OpcoesTraducao _opcoes = opcoes.Value;

    private Uri Base => http.BaseAddress ?? _opcoes.OllamaUrl;

    /// <summary>Devolve message.content da resposta.</summary>
    /// <param name="modelo">Modelo do Ollama.</param>
    /// <param name="mensagens">Conversa.</param>
    /// <param name="formato">JSON Schema da resposta, se houver.</param>
    /// <param name="maxTokens">Teto de tokens gerados (num_predict).</param>
    /// <param name="cancellationToken">Cancelamento.</param>
    internal async Task<string> ConversarAsync(
        string modelo,
        IReadOnlyList<MensagemChat> mensagens,
        JsonElement? formato,
        int maxTokens,
        CancellationToken cancellationToken)
    {
        var pedido = new PedidoChat(
            modelo,
            mensagens,
            Stream: false,
            Format: formato,
            KeepAlive: _opcoes.KeepAlive,
            Options: new OpcoesModelo(Temperature: 0, NumPredict: maxTokens));

        using var resposta = await EnviarAsync(
            () => http.PostAsJsonAsync(new Uri("api/chat", UriKind.Relative), pedido, Json, cancellationToken),
            cancellationToken).ConfigureAwait(false);
        await GarantirSucessoAsync(resposta, modelo, cancellationToken).ConfigureAwait(false);

        var corpo = await resposta.Content.ReadFromJsonAsync<RespostaChat>(Json, cancellationToken).ConfigureAwait(false);
        return corpo?.Message?.Content
            ?? throw new TranscritorException($"O {Nome} devolveu uma resposta sem message.content.");
    }

    /// <summary>
    /// Gera um token só e devolve as chances (logprob) dos <paramref name="topo"/> tokens mais prováveis nessa posição
    /// (POST /api/chat com logprobs; Ollama 0.40 ou mais novo). Usado para ler uma resposta de rótulo como distribuição.
    /// </summary>
    internal async Task<IReadOnlyDictionary<string, double>> ChancesPrimeiroTokenAsync(
        string modelo, IReadOnlyList<MensagemChat> mensagens, int topo, CancellationToken cancellationToken)
    {
        var pedido = new PedidoChatChances(
            modelo, mensagens, Stream: false, KeepAlive: _opcoes.KeepAlive, Logprobs: true, TopLogprobs: topo,
            Options: new OpcoesModelo(Temperature: 0, NumPredict: 1));

        using var resposta = await EnviarAsync(
            () => http.PostAsJsonAsync(new Uri("api/chat", UriKind.Relative), pedido, Json, cancellationToken),
            cancellationToken).ConfigureAwait(false);
        await GarantirSucessoAsync(resposta, modelo, cancellationToken).ConfigureAwait(false);

        var corpo = await resposta.Content.ReadFromJsonAsync<RespostaChances>(Json, cancellationToken).ConfigureAwait(false);
        var topos = corpo?.Logprobs is [var primeiro, ..] ? primeiro.TopLogprobs : null;
        if (topos is null)
        {
            throw new TranscritorException($"O {Nome} não devolveu logprobs para {modelo} (precisa do Ollama 0.40 ou mais novo).");
        }

        var chances = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var t in topos)
        {
            var token = t.Token.Trim();
            chances[token] = chances.TryGetValue(token, out var lp) ? Math.Max(lp, t.Logprob) : t.Logprob;
        }

        return chances;
    }

    /// <summary>
    /// Tira o modelo da GPU já (POST /api/generate com keep_alive 0), sem esperar o tempo ocioso. Falha de rede ou
    /// resposta de erro é ignorada: o modelo sai sozinho depois de <see cref="OpcoesTraducao.KeepAlive"/>.
    /// </summary>
    internal async Task DescarregarAsync(string modelo, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(modelo))
        {
            return;
        }

        try
        {
            using var pedido = ConteinerSobDemanda.MensagemSemLigar(
                HttpMethod.Post, new Uri("api/generate", UriKind.Relative), JsonContent.Create(new PedidoDescarregar(modelo, 0), options: Json));
            using var resposta = await http.SendAsync(pedido, cancellationToken).ConfigureAwait(false);
        }
        catch (HttpRequestException)
        {
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
        }
    }

    /// <summary>Chamada leve (GET /api/version) que liga o contêiner, se estiver parado.</summary>
    internal async Task LigarAsync(CancellationToken cancellationToken)
    {
        using var versao = await EnviarAsync(() => http.GetAsync(new Uri("api/version", UriKind.Relative), cancellationToken), cancellationToken)
            .ConfigureAwait(false);
        await GarantirSucessoAsync(versao, null, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Põe o modelo na GPU sem gerar nada (POST /api/generate sem prompt), por <see cref="OpcoesTraducao.KeepAlive"/>.</summary>
    internal async Task CarregarAsync(string modelo, CancellationToken cancellationToken)
    {
        using var resposta = await EnviarAsync(
            () => http.PostAsJsonAsync(new Uri("api/generate", UriKind.Relative), new PedidoCarregar(modelo, _opcoes.KeepAlive), Json, cancellationToken),
            cancellationToken).ConfigureAwait(false);
        await GarantirSucessoAsync(resposta, modelo, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Confere se o Ollama responde e se os modelos estão instalados.</summary>
    internal async Task VerificarAsync(IEnumerable<string> modelos, CancellationToken cancellationToken)
    {
        using (var versao = await EnviarAsync(() => http.GetAsync(new Uri("api/version", UriKind.Relative), cancellationToken), cancellationToken).ConfigureAwait(false))
        {
            await GarantirSucessoAsync(versao, null, cancellationToken).ConfigureAwait(false);
        }

        using var tags = await EnviarAsync(() => http.GetAsync(new Uri("api/tags", UriKind.Relative), cancellationToken), cancellationToken).ConfigureAwait(false);
        await GarantirSucessoAsync(tags, null, cancellationToken).ConfigureAwait(false);
        var lista = await tags.Content.ReadFromJsonAsync<ListaTags>(Json, cancellationToken).ConfigureAwait(false);
        var instalados = (lista?.Models ?? []).Select(m => m.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var modelo in modelos.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!instalados.Contains(modelo) && !instalados.Contains(modelo + ":latest"))
            {
                throw ModeloAusente(modelo);
            }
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
            throw new ServicoIndisponivelException(Nome, Base, ex);
        }
        catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            throw new ServicoIndisponivelException(
                $"O {Nome} em {Base} não respondeu dentro do tempo limite ({http.Timeout}).", ex);
        }
    }

    private async Task GarantirSucessoAsync(HttpResponseMessage resposta, string? modelo, CancellationToken cancellationToken)
    {
        if (resposta.IsSuccessStatusCode)
        {
            return;
        }

        var corpo = await resposta.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        if (modelo is not null && resposta.StatusCode == HttpStatusCode.NotFound && corpo.Contains("not found", StringComparison.OrdinalIgnoreCase))
        {
            throw ModeloAusente(modelo);
        }

        if (resposta.StatusCode is HttpStatusCode.BadGateway or HttpStatusCode.ServiceUnavailable or HttpStatusCode.GatewayTimeout)
        {
            throw new ServicoIndisponivelException(Nome, Base, new HttpRequestException(corpo, null, resposta.StatusCode));
        }

        var resumo = corpo.Length <= 500 ? corpo : corpo[..500] + "...";
        throw new TranscritorException(string.Create(
            CultureInfo.InvariantCulture,
            $"O {Nome} respondeu {(int)resposta.StatusCode} ({resposta.StatusCode}): {resumo}"));
    }

    private static ModeloNaoInstaladoException ModeloAusente(string modelo) =>
        new(Nome, modelo, $"docker exec ollama ollama pull {modelo}");

    private sealed record PedidoChat(
        [property: JsonPropertyName("model")] string Model,
        [property: JsonPropertyName("messages")] IReadOnlyList<MensagemChat> Messages,
        [property: JsonPropertyName("stream")] bool Stream,
        [property: JsonPropertyName("format")] JsonElement? Format,
        [property: JsonPropertyName("keep_alive")] string KeepAlive,
        [property: JsonPropertyName("options")] OpcoesModelo Options);

    private sealed record PedidoChatChances(
        [property: JsonPropertyName("model")] string Model,
        [property: JsonPropertyName("messages")] IReadOnlyList<MensagemChat> Messages,
        [property: JsonPropertyName("stream")] bool Stream,
        [property: JsonPropertyName("keep_alive")] string KeepAlive,
        [property: JsonPropertyName("logprobs")] bool Logprobs,
        [property: JsonPropertyName("top_logprobs")] int TopLogprobs,
        [property: JsonPropertyName("options")] OpcoesModelo Options);

    private sealed record RespostaChances([property: JsonPropertyName("logprobs")] IReadOnlyList<LogprobToken>? Logprobs);

    private sealed record LogprobToken(
        [property: JsonPropertyName("token")] string Token,
        [property: JsonPropertyName("logprob")] double Logprob,
        [property: JsonPropertyName("top_logprobs")] IReadOnlyList<LogprobToken>? TopLogprobs);

    private sealed record PedidoDescarregar(
        [property: JsonPropertyName("model")] string Model,
        [property: JsonPropertyName("keep_alive")] int KeepAlive);

    private sealed record PedidoCarregar(
        [property: JsonPropertyName("model")] string Model,
        [property: JsonPropertyName("keep_alive")] string KeepAlive);

    private sealed record OpcoesModelo(
        [property: JsonPropertyName("temperature")] double Temperature,
        [property: JsonPropertyName("num_predict")] int NumPredict);

    private sealed record RespostaChat([property: JsonPropertyName("message")] MensagemResposta? Message);

    private sealed record MensagemResposta([property: JsonPropertyName("content")] string? Content);

    private sealed record ListaTags([property: JsonPropertyName("models")] IReadOnlyList<ModeloTag>? Models);

    private sealed record ModeloTag([property: JsonPropertyName("name")] string Name);
}
