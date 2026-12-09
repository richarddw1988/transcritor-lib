using Transcritor.Core.Modelos;

namespace Transcritor.Core.Contratos;

/// <summary>Uma fala da conversa mandada ao modelo da intenção.</summary>
/// <param name="Inicio">Início na mídia, em segundos.</param>
/// <param name="Texto">Texto falado.</param>
/// <param name="Falante">Quem fala, se identificado.</param>
public sealed record FalaConversa(double Inicio, string Texto, string? Falante = null);

/// <summary>Fala a analisar com a conversa em volta (o modelo não decide pela frase isolada).</summary>
/// <param name="Conversa">Falas em ordem, incluindo a analisada.</param>
/// <param name="Indice">Posição da fala analisada em <paramref name="Conversa"/>.</param>
public sealed record PedidoIntencao(IReadOnlyList<FalaConversa> Conversa, int Indice)
{
    /// <summary>Contexto padrão: falas que tocam a janela de 15 s antes e depois (o do treino do gemma3-intencao).</summary>
    public const double ContextoPadraoSegundos = 15;

    /// <summary>
    /// Pedido para a frase <paramref name="indice"/> de uma transcrição: entram as frases que tocam a janela de
    /// <paramref name="contextoSegundos"/> antes do início e depois do fim dela.
    /// </summary>
    public static PedidoIntencao DasFrases(IReadOnlyList<Frase> frases, int indice, double contextoSegundos = ContextoPadraoSegundos)
    {
        ArgumentNullException.ThrowIfNull(frases);
        ArgumentOutOfRangeException.ThrowIfNegative(indice);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(indice, frases.Count);
        var alvo = frases[indice];
        var conversa = new List<FalaConversa>();
        var posicao = 0;
        for (var i = 0; i < frases.Count; i++)
        {
            var f = frases[i];
            if (i != indice && (f.Fim < alvo.Inicio - contextoSegundos || f.Inicio > alvo.Fim + contextoSegundos))
            {
                continue;
            }

            if (i == indice)
            {
                posicao = conversa.Count;
            }

            conversa.Add(new FalaConversa(f.Inicio, f.Texto));
        }

        return new PedidoIntencao(conversa, posicao);
    }
}

/// <summary>Intenção que o modelo leu no texto de uma fala.</summary>
/// <param name="Tipo">
/// <see cref="IntencaoPragmatica.Literal"/> abaixo do corte de não literal; acima, a intenção não literal mais provável;
/// <see cref="IntencaoPragmatica.Indeterminado"/> quando o "não sei" é a resposta mais provável.
/// </param>
/// <param name="ChanceNaoLiteral">1 − chance de "sincero" (0 a 1); a régua medida (AUC) usa esta nota.</param>
/// <param name="Chances">Chance de cada resposta: Literal (sincero), Ironia, Sarcasmo, Deboche, Provocacao e Indeterminado (não sei).</param>
/// <param name="Confianca">Pela maior chance: alta ≥ 0,8, média ≥ 0,55, senão baixa.</param>
public sealed record IntencaoTexto(
    IntencaoPragmatica Tipo, double ChanceNaoLiteral, IReadOnlyDictionary<IntencaoPragmatica, double> Chances, NivelConfianca Confianca)
{
    /// <summary>Pistas do texto para o mapa de atuação (<c>MapaDeAtuacao.Construir</c>), que junta com a voz.</summary>
    public PistasIntencaoTexto Pistas => new(
        ChanceNaoLiteral, Tipo is IntencaoPragmatica.Literal or IntencaoPragmatica.Indeterminado ? null : Tipo);
}

/// <summary>
/// Lê a intenção pragmática (sincero, ironia, sarcasmo, deboche, provocação) de uma fala pelo texto e pela conversa
/// em volta, com um modelo treinado para isso (padrão: <c>gemma3-intencao</c> no Ollama). Só o texto: a voz entra
/// pelo mapa de atuação.
/// </summary>
public interface IAnalisadorIntencao
{
    /// <summary>Identifica modelo e versão do pedido.</summary>
    string Identificador { get; }

    /// <summary>Falso quando a intenção está desligada na configuração; quem usa deve pular.</summary>
    bool Ativo { get; }

    Task<IntencaoTexto> AnalisarAsync(PedidoIntencao pedido, CancellationToken cancellationToken);
}
