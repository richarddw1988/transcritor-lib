using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;
using Transcritor.Core.Contratos;
using Transcritor.Core.Erros;
using Transcritor.Core.Processos;

namespace Transcritor.Dublagem;

/// <summary>Cliente do serviço <c>dublador</c> (docker/dublador: OmniVoice): POST /falar, /impressao, /timbre, /acustica, /descarregar, GET /health.</summary>
public sealed class ClienteDublador(HttpClient http, IOptions<OpcoesDublagem> opcoes)
    : IVozDublagem, IImpressaoVoz, IServicoVerificavel, IDescarregavel, IConversorTimbre, IEstimadorAcustica
{
    internal const string Nome = "Dublador (voz)";

    private readonly OpcoesDublagem _opcoes = opcoes.Value;

    public string NomeServico => Nome;

    /// <summary>
    /// Muda quando o áudio que o servidor devolve muda (2: sem a borda e o fade de 0,1 s; 3: adaptador v17 no lugar do v7,
    /// 2026-12-10; 4: adaptador v22 no lugar do v17, 2026-12-15), para não usar o cache velho.
    /// </summary>
    public string Identificador => "omnivoice-" + _opcoes.Modelo + "-4";

    private Uri Base => http.BaseAddress ?? _opcoes.DubladorUrl;

    public async Task<byte[]> FalarAsync(PedidoVoz pedido, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        var corpo = new CorpoFalar(
            pedido.Texto,
            pedido.Idioma,
            pedido.Referencia is null ? null : Convert.ToBase64String(pedido.Referencia),
            pedido.TextoReferencia,
            pedido.Duracao is { } d ? Math.Round(d, 3) : null,
            _opcoes.Modelo,
            pedido.Instrucao,
            pedido.Semente,
            pedido.Curva is { } c
                ? new CorpoCurva(c.Tom, c.Volume, c.Progresso.Count > 0 ? c.Progresso : null, [.. c.Pausa.Select(p => p ? 1 : 0)], c.Esforco, c.Hnr, c.Tremor, c.Nivel)
                : null);
        // Corpo com tamanho conhecido: o servidor (http.server do Python) lê pelo Content-Length e não entende chunked,
        // que é como o PostAsJsonAsync manda.
        using var conteudo = new ByteArrayContent(JsonSerializer.SerializeToUtf8Bytes(corpo));
        conteudo.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        using var resposta = await EnviarAsync(
            () => http.PostAsync(new Uri("falar", UriKind.Relative), conteudo, cancellationToken), cancellationToken).ConfigureAwait(false);
        if (!resposta.IsSuccessStatusCode)
        {
            var erro = await resposta.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            throw new TranscritorException($"O {Nome} em {Base} falhou ({(int)resposta.StatusCode}): {erro.Trim()}");
        }

        return await resposta.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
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
                $"O {Nome} não respondeu em {Base}. Suba o contêiner (docker compose up -d dublador).", ex);
        }
        catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            throw new ServicoIndisponivelException(
                $"O {Nome} em {Base} não respondeu dentro do tempo limite ({http.Timeout}); aumente Timeout.", ex);
        }
    }

    private sealed record CorpoFalar(
        [property: JsonPropertyName("texto")] string Texto,
        [property: JsonPropertyName("idioma")] string Idioma,
        [property: JsonPropertyName("referencia"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Referencia,
        [property: JsonPropertyName("texto_referencia"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? TextoReferencia,
        [property: JsonPropertyName("duracao"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? Duracao,
        [property: JsonPropertyName("modelo")] string Modelo,
        [property: JsonPropertyName("instrucao"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Instrucao,
        [property: JsonPropertyName("semente"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Semente,
        [property: JsonPropertyName("curva"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] CorpoCurva? Curva);

    /// <summary>
    /// O campo "curva" do servidor (docker/dublador/curva.py): "st", "db", "prog" (opcional), "pausa" e a qualidade da voz
    /// "incl", "hnr" e "trem" (opcionais, v18) e o nível da fala "nivel" (opcional, v22).
    /// </summary>
    private sealed record CorpoCurva(
        [property: JsonPropertyName("st")] IReadOnlyList<double?> Tom,
        [property: JsonPropertyName("db")] IReadOnlyList<double?> Volume,
        [property: JsonPropertyName("prog"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<double>? Progresso,
        [property: JsonPropertyName("pausa")] IReadOnlyList<int> Pausa,
        [property: JsonPropertyName("incl"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<double?>? Esforco,
        [property: JsonPropertyName("hnr"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<double?>? Hnr,
        [property: JsonPropertyName("trem"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<double?>? Tremor,
        [property: JsonPropertyName("nivel"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? Nivel);

    public async Task<ImpressaoVoz> ImpressaoAsync(byte[] wav, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(wav);
        using var conteudo = new ByteArrayContent(wav);
        conteudo.Headers.ContentType = new MediaTypeHeaderValue("audio/wav");
        using var resposta = await EnviarAsync(
            () => http.PostAsync(new Uri("impressao", UriKind.Relative), conteudo, cancellationToken), cancellationToken).ConfigureAwait(false);
        var texto = await resposta.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        if (!resposta.IsSuccessStatusCode)
        {
            throw new TranscritorException($"O {Nome} em {Base} falhou na impressão da voz ({(int)resposta.StatusCode}): {texto.Trim()}");
        }

        var r = JsonSerializer.Deserialize<RespostaImpressao>(texto)
            ?? throw new TranscritorException($"O {Nome} em {Base} devolveu uma impressão vazia.");
        return new ImpressaoVoz(r.Vetor ?? [], r.F0)
        {
            Genero = r.Genero is not { } g ? null
                : _opcoes.GeneroCalibrado && r.HomemCalibrado is { } h
                    ? new GeneroVoz((1 - h) * (1 - g.Crianca), h * (1 - g.Crianca), g.Crianca) // a calibração só separa homem de mulher
                    : new GeneroVoz(g.Mulher, g.Homem, g.Crianca),
            Idade = r.Idade,
            FaixaTom = r.FaixaTom,
        };
    }

    /// <summary>
    /// <c>POST /acustica</c>. Serviço sem o estimador (501, ou 404 numa imagem antiga): nulo, e a dublagem segue sem o filtro
    /// de aparelho.
    /// </summary>
    public async Task<AcusticaFala?> EstimarAsync(byte[] mistura, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(mistura);
        using var conteudo = new ByteArrayContent(mistura);
        conteudo.Headers.ContentType = new MediaTypeHeaderValue("audio/wav");
        using var resposta = await EnviarAsync(
            () => http.PostAsync(new Uri("acustica", UriKind.Relative), conteudo, cancellationToken), cancellationToken).ConfigureAwait(false);
        var texto = await resposta.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        if (resposta.StatusCode is System.Net.HttpStatusCode.NotImplemented or System.Net.HttpStatusCode.NotFound)
        {
            return null;
        }

        if (!resposta.IsSuccessStatusCode)
        {
            throw new TranscritorException($"O {Nome} em {Base} falhou no estimador de acústica ({(int)resposta.StatusCode}): {texto.Trim()}");
        }

        var r = JsonSerializer.Deserialize<RespostaAcustica>(texto)
            ?? throw new TranscritorException($"O {Nome} em {Base} devolveu uma estimativa de acústica vazia.");
        return new AcusticaFala(r.CorteBaixo, r.CorteAlto, r.Aparelho);
    }

    private sealed record RespostaAcustica(
        [property: JsonPropertyName("corte_baixo")] double CorteBaixo,
        [property: JsonPropertyName("corte_alto")] double CorteAlto,
        [property: JsonPropertyName("aparelho")] double Aparelho);

    public async Task<byte[]> ConverterTimbreAsync(byte[] voz, byte[] referencia, double forca, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(voz);
        ArgumentNullException.ThrowIfNull(referencia);
        var json = JsonSerializer.Serialize(new PedidoTimbre(Convert.ToBase64String(voz), Convert.ToBase64String(referencia), forca));
        using var conteudo = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
        using var resposta = await EnviarAsync(
            () => http.PostAsync(new Uri("timbre", UriKind.Relative), conteudo, cancellationToken), cancellationToken).ConfigureAwait(false);
        if (!resposta.IsSuccessStatusCode)
        {
            var texto = await resposta.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            throw new TranscritorException($"O {Nome} em {Base} falhou na conversão de timbre ({(int)resposta.StatusCode}): {texto.Trim()}");
        }

        return await resposta.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
    }

    private sealed record PedidoTimbre(
        [property: JsonPropertyName("voz")] string Voz,
        [property: JsonPropertyName("referencia")] string Referencia,
        [property: JsonPropertyName("tau")] double Tau);

    private sealed record RespostaImpressao(
        [property: JsonPropertyName("vetor")] float[]? Vetor,
        [property: JsonPropertyName("f0")] double? F0,
        [property: JsonPropertyName("genero")] RespostaGenero? Genero = null,
        [property: JsonPropertyName("idade")] double? Idade = null,
        [property: JsonPropertyName("faixa_tom")] double? FaixaTom = null,
        [property: JsonPropertyName("homem_calibrado")] double? HomemCalibrado = null);

    private sealed record RespostaGenero(
        [property: JsonPropertyName("mulher")] double Mulher,
        [property: JsonPropertyName("homem")] double Homem,
        [property: JsonPropertyName("crianca")] double Crianca);
}
