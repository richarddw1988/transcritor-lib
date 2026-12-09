using System.Text.Json;
using Microsoft.Extensions.Options;
using Transcritor.Core.Contratos;
using Transcritor.Core.Modelos;
using Transcritor.Traducao;
using Transcritor.Traducao.Analise;
using Transcritor.Traducao.Ollama;

namespace Transcritor.Tests;

public class AnalisadorIntencaoTests
{
    private static AnalisadorIntencaoOllama Criar(FakeHttpHandler handler, bool ativo = true, double corte = 0.2)
    {
        var opcoes = Options.Create(new OpcoesTraducao { AnalisarIntencao = ativo, CorteIntencao = corte });
        var http = new HttpClient(handler) { BaseAddress = new Uri("http://ollama.test:11434/") };
        return new AnalisadorIntencaoOllama(new ClienteOllama(http, opcoes), opcoes);
    }

    /// <summary>Resposta do /api/chat com logprobs: chances dos dígitos (as que faltam ficam fora do topo).</summary>
    private static HttpResponseMessage Resposta(params (string Token, double Chance)[] topo)
    {
        var tops = topo.Select(t => new { token = t.Token, logprob = Math.Log(t.Chance) }).ToArray();
        return FakeHttpHandler.Json(JsonSerializer.Serialize(new
        {
            message = new { role = "assistant", content = topo[0].Token },
            logprobs = new[] { new { token = topo[0].Token, logprob = Math.Log(topo[0].Chance), top_logprobs = tops } },
            done = true,
        }));
    }

    private static readonly PedidoIntencao Pedido = new(
    [
        new FalaConversa(784.95, "So we drive each other nuts."),
        new FalaConversa(800.16, "Oh, great. Another family dinner.", "Malcolm"),
        new FalaConversa(814.26, "He said he knows."),
    ], 1);

    [Fact]
    public async Task Manda_o_pedido_do_treino_e_le_as_chances_dos_digitos()
    {
        var handler = new FakeHttpHandler((_, _) => Resposta(("2", 0.6), ("1", 0.3), ("3", 0.1)));

        var r = await Criar(handler).AnalisarAsync(Pedido, CancellationToken.None);

        Assert.Equal(IntencaoPragmatica.Ironia, r.Tipo);
        Assert.Equal(0.7, r.ChanceNaoLiteral, 3);
        Assert.Equal(0.6, r.Chances[IntencaoPragmatica.Ironia], 3);
        Assert.Equal(0, r.Chances[IntencaoPragmatica.Deboche]);
        Assert.Equal(NivelConfianca.Media, r.Confianca);
        Assert.Equal(new PistasIntencaoTexto(0.7, IntencaoPragmatica.Ironia), r.Pistas);

        using var doc = JsonDocument.Parse(handler.Recebidas[0].Corpo);
        var raiz = doc.RootElement;
        Assert.Equal("gemma3-intencao", raiz.GetProperty("model").GetString());
        Assert.True(raiz.GetProperty("logprobs").GetBoolean());
        Assert.Equal(1, raiz.GetProperty("options").GetProperty("num_predict").GetInt32());
        Assert.StartsWith("Você analisa a intenção", raiz.GetProperty("messages")[0].GetProperty("content").GetString(), StringComparison.Ordinal);
        Assert.Equal(
            "Conversa (a fala analisada tem →; quem fala: Malcolm):\n"
            + "  [785.0s] So we drive each other nuts.\n"
            + "→ [800.2s] Malcolm: Oh, great. Another family dinner.\n"
            + "  [814.3s] He said he knows.\n\n"
            + "Fala analisada: \"Oh, great. Another family dinner.\"\nQual o número da intenção principal?",
            raiz.GetProperty("messages")[1].GetProperty("content").GetString());
    }

    [Theory]
    [InlineData(0.85, 0.10, 0.05, IntencaoPragmatica.Literal)] // não literal 0,15 < corte 0,2
    [InlineData(0.75, 0.05, 0.20, IntencaoPragmatica.Sarcasmo)] // 0,25 ≥ corte: a não literal mais provável
    [InlineData(0.30, 0.10, 0.10, IntencaoPragmatica.Indeterminado)] // "não sei" (0,5) é a mais provável
    public void Tipo_pelo_corte_de_nao_literal(double sincero, double ironia, double sarcasmo, IntencaoPragmatica esperado)
    {
        var resto = 1 - sincero - ironia - sarcasmo;
        var logprobs = new Dictionary<string, double>
        {
            ["1"] = Math.Log(sincero), ["2"] = Math.Log(ironia), ["3"] = Math.Log(sarcasmo), ["6"] = Math.Log(resto), ["Sim"] = Math.Log(0.5),
        };

        Assert.Equal(esperado, AnalisadorIntencaoOllama.Ler(logprobs, 0.2).Tipo);
    }

    [Fact]
    public void Sem_digito_no_topo_fica_indeterminado_sem_confianca()
    {
        var r = AnalisadorIntencaoOllama.Ler(new Dictionary<string, double> { ["Sim"] = -0.1 }, 0.2);

        Assert.Equal(IntencaoPragmatica.Indeterminado, r.Tipo);
        Assert.Equal(NivelConfianca.Insuficiente, r.Confianca);
        Assert.Null(r.Pistas.Sugerida);
    }

    [Fact]
    public async Task Desligada_nao_verifica_o_modelo_mas_descarrega()
    {
        var handler = new FakeHttpHandler((_, _) => FakeHttpHandler.Json("{}"));
        var analisador = Criar(handler, ativo: false);

        await analisador.VerificarAsync(CancellationToken.None);
        Assert.Empty(handler.Recebidas);

        await analisador.DescarregarAsync(CancellationToken.None);
        using var doc = JsonDocument.Parse(handler.Recebidas.Single().Corpo);
        Assert.Equal("gemma3-intencao", doc.RootElement.GetProperty("model").GetString());
        Assert.Equal(0, doc.RootElement.GetProperty("keep_alive").GetInt32());
    }

    [Fact]
    public void Pedido_das_frases_pega_a_janela_de_contexto()
    {
        Frase F(double ini, double fim, string texto) => new(ini, fim, texto, null, [], null, null);
        Frase[] frases = [F(0, 2, "longe"), F(14, 16, "antes"), F(30, 32, "esta"), F(45, 47, "depois"), F(60, 62, "longe")];

        var pedido = PedidoIntencao.DasFrases(frases, 2);

        Assert.Equal(["antes", "esta", "depois"], pedido.Conversa.Select(f => f.Texto));
        Assert.Equal(1, pedido.Indice);
    }
}

public class JeitoFaladoComIntencaoTests
{
    private static (AdaptadorDublagemOllama Adaptador, FakeHttpHandler Handler) Criar()
    {
        var handler = new FakeHttpHandler((_, corpo) =>
        {
            var n = JsonDocument.Parse(JsonDocument.Parse(corpo).RootElement.GetProperty("messages")[1].GetProperty("content").GetString()!)
                .RootElement.GetProperty("lines").GetArrayLength();
            var conteudo = JsonSerializer.Serialize(new { dublagem = Enumerable.Repeat("Ah, que ótimo.", n) });
            return FakeHttpHandler.Json(JsonSerializer.Serialize(new { message = new { role = "assistant", content = conteudo }, done = true }));
        });
        var opcoes = Options.Create(new OpcoesTraducao());
        var http = new HttpClient(handler) { BaseAddress = new Uri("http://ollama.test:11434/") };
        return (new AdaptadorDublagemOllama(new ClienteOllama(http, opcoes), opcoes), handler);
    }

    private static readonly IntencaoTexto Sarcasmo = new(
        IntencaoPragmatica.Sarcasmo, 0.82, new Dictionary<IntencaoPragmatica, double> { [IntencaoPragmatica.Sarcasmo] = 0.6 }, NivelConfianca.Media);

    [Fact]
    public async Task So_a_fala_com_intencao_leva_o_campo_e_a_instrucao_entra_so_entao()
    {
        var (adaptador, handler) = Criar();

        await adaptador.FalarAsync(new PedidoFalado(["Oh, great.", "Dinner."], ["Oh, ótimo.", "Jantar."], "en", "pt"), CancellationToken.None);
        await adaptador.FalarAsync(
            new PedidoFalado(["Oh, great.", "Dinner."], ["Oh, ótimo.", "Jantar."], "en", "pt", [Sarcasmo, null]), CancellationToken.None);

        string Sistema(int k) => JsonDocument.Parse(handler.Recebidas[k].Corpo).RootElement.GetProperty("messages")[0].GetProperty("content").GetString()!;
        JsonElement Linhas(int k) => JsonDocument.Parse(JsonDocument.Parse(handler.Recebidas[k].Corpo).RootElement.GetProperty("messages")[1]
            .GetProperty("content").GetString()!).RootElement.GetProperty("lines");

        Assert.DoesNotContain("intent", Sistema(0), StringComparison.Ordinal);
        Assert.False(Linhas(0)[0].TryGetProperty("intent", out _));
        Assert.EndsWith(AdaptadorDublagemOllama.InstrucaoIntencao, Sistema(1), StringComparison.Ordinal);
        Assert.Equal("sarcasm (sure: 0.82)", Linhas(1)[0].GetProperty("intent").GetString());
        Assert.False(Linhas(1)[1].TryGetProperty("intent", out _));
    }
}
