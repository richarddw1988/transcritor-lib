using System.Globalization;
using System.Text;
using Microsoft.Extensions.Options;
using Transcritor.Core.Contratos;
using Transcritor.Traducao.Ollama;

namespace Transcritor.Traducao.Analise;

/// <summary>
/// Intenção pelo texto com o modelo do Ollama treinado para isso (<see cref="OpcoesTraducao.ModeloIntencao"/>): o pedido
/// é o mesmo do treino do gemma3-intencao e do classificador do Mistral 128B
/// (<c>.claude/skills/transferir-prosodia/scripts/intencao_formato.py</c>); a resposta é um dígito e as chances saem
/// dos logprobs desse token, sem gerar texto.
/// </summary>
internal sealed class AnalisadorIntencaoOllama(ClienteOllama ollama, IOptions<OpcoesTraducao> opcoes)
    : IAnalisadorIntencao, IServicoVerificavel, IDescarregavel
{
    /// <summary>Mudar o pedido exige subir a versão (e treinar de novo: o modelo aprendeu este texto).</summary>
    public const int Versao = 1;

    /// <summary>Respostas na ordem dos dígitos 1 a 6.</summary>
    internal static readonly IntencaoPragmatica[] Respostas =
    [
        IntencaoPragmatica.Literal, IntencaoPragmatica.Ironia, IntencaoPragmatica.Sarcasmo,
        IntencaoPragmatica.Deboche, IntencaoPragmatica.Provocacao, IntencaoPragmatica.Indeterminado,
    ];

    internal const string Sistema = """
        Você analisa a intenção de uma fala de série em inglês, para orientar a dublagem em português.
        Não analise a frase isolada: use a conversa dada (o que aconteceu antes, quem fala, a que a fala reage). Você só tem o
        texto, não a voz. Palavras positivas não bastam para dizer ironia; palavra agressiva não basta para dizer provocação.
        Intenções:
        1 sincero: diz o que pensa ou sente (pode ter qualquer emoção). A maioria das falas de uma série é sincera.
        2 ironia: o sentido literal é diferente da intenção (crítica ou humor, leve ou sutil); nem toda brincadeira é ironia.
        3 sarcasmo: ironia mordaz para criticar, ferir ou expor; pode ser dito com calma.
        4 deboche: ridicularizar, menosprezar, zombar (desprezo, superioridade, imitação), sem precisar de contradição literal.
        5 provocacao: instigar, desafiar, incomodar para provocar reação; pergunta ou fala firme não é provocação por si só.
        6 nao_sei: o contexto não basta ou há interpretações igualmente plausíveis.
        Responda só com o número da intenção principal.
        """;

    private readonly OpcoesTraducao _opcoes = opcoes.Value;

    public string Identificador => $"ollama:{_opcoes.ModeloIntencao}:i{Versao}";

    public bool Ativo => _opcoes.AnalisarIntencao;

    public string NomeServico => $"{ClienteOllama.Nome} (intenção)";

    public async Task<IntencaoTexto> AnalisarAsync(PedidoIntencao pedido, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        ArgumentOutOfRangeException.ThrowIfNegative(pedido.Indice);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(pedido.Indice, pedido.Conversa.Count);
        var logprobs = await ollama.ChancesPrimeiroTokenAsync(
            _opcoes.ModeloIntencao,
            [new MensagemChat("system", Sistema.Replace("\r\n", "\n", StringComparison.Ordinal)), new MensagemChat("user", Usuario(pedido))],
            20,
            cancellationToken).ConfigureAwait(false);
        return Ler(logprobs, _opcoes.CorteIntencao);
    }

    public Task VerificarAsync(CancellationToken cancellationToken) =>
        Ativo ? ollama.VerificarAsync([_opcoes.ModeloIntencao], cancellationToken) : Task.CompletedTask;

    public Task DescarregarAsync(CancellationToken cancellationToken) =>
        ollama.DescarregarAsync(_opcoes.ModeloIntencao, cancellationToken);

    /// <summary>A conversa no formato do treino: a fala analisada marcada com →, o tempo de cada fala e quem fala.</summary>
    internal static string Usuario(PedidoIntencao pedido)
    {
        var alvo = pedido.Conversa[pedido.Indice];
        var texto = new StringBuilder();
        texto.Append(CultureInfo.InvariantCulture, $"Conversa (a fala analisada tem →; quem fala: {alvo.Falante ?? "não identificado"}):");
        for (var i = 0; i < pedido.Conversa.Count; i++)
        {
            var f = pedido.Conversa[i];
            texto.Append('\n').Append(i == pedido.Indice ? "→ " : "  ")
                .Append(CultureInfo.InvariantCulture, $"[{f.Inicio:F1}s] ")
                .Append(f.Falante is null ? "" : f.Falante + ": ")
                .Append(f.Texto);
        }

        texto.Append(CultureInfo.InvariantCulture, $"\n\nFala analisada: \"{alvo.Texto}\"\nQual o número da intenção principal?");
        return texto.ToString();
    }

    /// <summary>Chances dos dígitos 1–6 (normalizadas entre si) e o tipo pelo corte de não literal.</summary>
    internal static IntencaoTexto Ler(IReadOnlyDictionary<string, double> logprobs, double corte)
    {
        var p = new double[Respostas.Length];
        for (var k = 0; k < p.Length; k++)
        {
            p[k] = logprobs.TryGetValue((k + 1).ToString(CultureInfo.InvariantCulture), out var lp) ? Math.Exp(lp) : 0;
        }

        var soma = p.Sum();
        if (soma <= 0)
        {
            var nada = Respostas.ToDictionary(r => r, _ => 0.0);
            return new IntencaoTexto(IntencaoPragmatica.Indeterminado, 0, nada, NivelConfianca.Insuficiente);
        }

        for (var k = 0; k < p.Length; k++)
        {
            p[k] /= soma;
        }

        var chances = Respostas.Select((r, k) => (r, k)).ToDictionary(x => x.r, x => Math.Round(p[x.k], 3));
        var naoLiteral = Math.Round(1 - p[0], 3);
        var maior = Array.IndexOf(p, p.Max());
        IntencaoPragmatica tipo;
        if (Respostas[maior] == IntencaoPragmatica.Indeterminado)
        {
            tipo = IntencaoPragmatica.Indeterminado;
        }
        else if (naoLiteral < corte)
        {
            tipo = IntencaoPragmatica.Literal;
        }
        else
        {
            var k = Enumerable.Range(1, 4).MaxBy(i => p[i]);
            tipo = Respostas[k];
        }

        var confianca = p.Max() switch
        {
            >= 0.8 => NivelConfianca.Alta,
            >= 0.55 => NivelConfianca.Media,
            _ => NivelConfianca.Baixa,
        };
        return new IntencaoTexto(tipo, naoLiteral, chances, confianca);
    }
}
