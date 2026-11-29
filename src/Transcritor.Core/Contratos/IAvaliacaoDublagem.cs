namespace Transcritor.Core.Contratos;

/// <summary>
/// Correção de uma fala para a próxima tentativa da dublagem, gerada a partir do que o avaliador ouviu. A fala é achada
/// pela 1ª frase original que ela cobre e pela parte (<see cref="FalaDublada.Frases"/>, <see cref="FalaDublada.Parte"/>).
/// </summary>
/// <param name="Frase">Índice da 1ª frase original da fala.</param>
/// <param name="Parte">Parte da frase dividida (0 = frase inteira).</param>
public sealed record CorrecaoFala(int Frase, int Parte)
{
    /// <summary>
    /// Emoção pedida à voz no lugar da etiqueta da tentativa anterior, no formato da instrução do dublador ("angry",
    /// "sad, whisper", "shouting"); nula = mantém a que estava.
    /// </summary>
    public string? Emocao { get; init; }

    /// <summary>Semente nova para a voz (outra interpretação do mesmo texto); nula = a de sempre.</summary>
    public int? Semente { get; init; }

    /// <summary>
    /// Fala com a tradução completa revisada, sem encurtar nem alongar pelo modelo: o avaliador ouviu sentido trocado e a
    /// adaptação de tamanho é a causa mais comum (no Malcolm, 0:16, "O que você vê?" no lugar de "Que que você tá olhando?").
    /// </summary>
    public bool SemAdaptar { get; init; }

    /// <summary>O que o avaliador apontou (vai para o relatório; não muda a voz).</summary>
    public string? Motivo { get; init; }
}

/// <summary>Pedido ao juiz de IA para ouvir uma fala dublada contra a original.</summary>
/// <param name="AudioOriginal">WAV 16 bits mono com o trecho da faixa original (mesma janela de tempo do dublado).</param>
/// <param name="AudioDublado">WAV 16 bits mono com o mesmo trecho na faixa dublada.</param>
/// <param name="Original">Texto original da fala.</param>
/// <param name="Texto">Texto falado na dublagem.</param>
/// <param name="Origem">Idioma do original ("en", "pt").</param>
/// <param name="Destino">Idioma da dublagem.</param>
public sealed record PedidoJuiz(byte[] AudioOriginal, byte[] AudioDublado, string Original, string Texto, string Origem, string Destino)
{
    /// <summary>Falas anteriores da cena (original → dublagem), só como contexto.</summary>
    public string? Antes { get; init; }

    /// <summary>Falas seguintes da cena, só como contexto.</summary>
    public string? Depois { get; init; }

    /// <summary>Emoção que foi pedida à voz (<see cref="FalaDublada.Emocao"/>); nula = neutra ou sem etiqueta.</summary>
    public string? EmocaoPedida { get; init; }
}

/// <summary>Notas de 0 a 10 de uma fala dublada, dadas pelo juiz depois de ouvir a original e a dublada.</summary>
public sealed record NotasFala
{
    /// <summary>Naturalidade da voz (soa como uma pessoa falando).</summary>
    public double Naturalidade { get; init; }

    /// <summary>Expressividade emocional: a emoção da dublada é a da original, na mesma intensidade.</summary>
    public double Emocao { get; init; }

    /// <summary>Prosódia e variação de entonação.</summary>
    public double Prosodia { get; init; }

    /// <summary>Ritmo, pausas e fluidez.</summary>
    public double Ritmo { get; init; }

    /// <summary>Ênfase nas palavras certas.</summary>
    public double Enfase { get; init; }

    /// <summary>Ausência de interpretação robótica ou monótona (10 = nada robótica).</summary>
    public double SemRobotico { get; init; }

    /// <summary>Fidelidade ao significado e à intenção da original.</summary>
    public double Fidelidade { get; init; }

    /// <summary>Qualidade geral da fala dublada.</summary>
    public double Geral { get; init; }

    /// <summary>Problema grave de interpretação (sentido trocado, fala cortada, voz quebrada, emoção oposta).</summary>
    public bool ProblemaGrave { get; init; }

    /// <summary>Problemas específicos que o juiz ouviu, em frases curtas.</summary>
    public IReadOnlyList<string> Problemas { get; init; } = [];

    /// <summary>Emoção que o juiz ouviu na original (antes de dar as notas).</summary>
    public string? EmocaoOriginal { get; init; }

    /// <summary>Emoção que o juiz ouviu na dublada.</summary>
    public string? EmocaoDublada { get; init; }

    /// <summary>Instrução corretiva para a próxima tentativa, em texto livre.</summary>
    public string? Instrucao { get; init; }

    /// <summary>Emoção sugerida para a voz (neutral, happy, sad, angry, scared, surprised); nula = sem sugestão.</summary>
    public string? EmocaoSugerida { get; init; }

    /// <summary>Entrega sugerida (normal, shouting, whisper); nula = sem sugestão.</summary>
    public string? EntregaSugerida { get; init; }
}

/// <summary>Uma fala da dublagem com as notas do juiz.</summary>
/// <param name="Indice">Posição da fala em <see cref="ResultadoDublagem.Falas"/>.</param>
/// <param name="Inicio">Início da fala na trilha dublada (s).</param>
/// <param name="Fim">Fim da fala (s).</param>
/// <param name="Notas">Notas do juiz; nulas se o juiz não respondeu (a dublagem então não é aprovada).</param>
/// <param name="Reprovada">Fala abaixo da nota mínima em naturalidade, emoção ou geral, com problema grave, ou sem nota.</param>
public sealed record AvaliacaoFala(int Indice, double Inicio, double Fim, NotasFala? Notas, bool Reprovada);

/// <summary>Situação da dublagem depois da avaliação.</summary>
public enum SituacaoAvaliacao
{
    /// <summary>Passou no critério: pode ser liberada e tocada.</summary>
    Aprovada,

    /// <summary>Nenhuma tentativa passou: precisa de revisão humana e não deve ser tocada sozinha.</summary>
    PrecisaRevisao,

    /// <summary>O avaliador não ouviu a dublagem (serviço fora do ar ou desligado): também não deve ser tocada sozinha.</summary>
    NaoAvaliada,
}

/// <summary>Resultado da avaliação de uma dublagem inteira.</summary>
/// <param name="Situacao">Aprovada, precisa de revisão ou não avaliada.</param>
/// <param name="Tentativa">Tentativa avaliada (1 = a primeira dublagem).</param>
/// <param name="Naturalidade">Média das falas, ponderada pela duração; nula sem notas.</param>
/// <param name="Emocao">Média da expressividade emocional, ponderada pela duração.</param>
/// <param name="Geral">Média da qualidade geral, ponderada pela duração.</param>
/// <param name="Falas">Notas de cada fala.</param>
/// <param name="Juiz">Modelo que ouviu (para saber o que se calibrou).</param>
public sealed record ResultadoAvaliacao(
    SituacaoAvaliacao Situacao, int Tentativa, double? Naturalidade, double? Emocao, double? Geral, IReadOnlyList<AvaliacaoFala> Falas,
    string? Juiz)
{
    /// <summary>A dublagem pode ser liberada (e só então tocada sem alguém ouvir antes).</summary>
    public bool Aprovada => Situacao == SituacaoAvaliacao.Aprovada;

    /// <summary>Por que não foi aprovada (resumo para o usuário); nulo se aprovada.</summary>
    public string? Motivo { get; init; }

    /// <summary>Notas médias de cada tentativa feita (a 1ª primeiro), para ver se as correções ajudaram.</summary>
    public IReadOnlyList<double?> GeralPorTentativa { get; init; } = [];
}

/// <summary>Pedido para avaliar uma dublagem já gravada.</summary>
/// <param name="Midia">Mídia original.</param>
/// <param name="Dublada">Mídia dublada (a faixa dublada é a primeira faixa de áudio, como o <c>dublar</c> grava).</param>
/// <param name="Origem">Idioma falado na original.</param>
/// <param name="Destino">Idioma da dublagem.</param>
/// <param name="Falas">Falas da dublagem (o relatório <c>.dublagem.json</c>).</param>
public sealed record PedidoAvaliacao(string Midia, string Dublada, string Origem, string Destino, IReadOnlyList<FalaDublada> Falas)
{
    /// <summary>Número da tentativa (vai para o resultado).</summary>
    public int Tentativa { get; init; } = 1;
}

/// <summary>
/// Juiz de IA que ouve o áudio (não só o texto): recebe o trecho original e o dublado e devolve as notas da fala.
/// </summary>
public interface IJuizDublagem
{
    /// <summary>Identifica serviço, modelo e versão do pedido; entra na chave do cache das notas.</summary>
    string Identificador { get; }

    /// <summary>Notas da fala; nulo se o juiz não devolveu uma resposta que se leia.</summary>
    Task<NotasFala?> AvaliarAsync(PedidoJuiz pedido, CancellationToken cancellationToken);
}

/// <summary>Avalia uma dublagem gravada, fala por fala, pelo <see cref="IJuizDublagem"/>, e aplica o critério de aprovação.</summary>
public interface IAvaliacaoDublagem
{
    Task<ResultadoAvaliacao> AvaliarAsync(PedidoAvaliacao pedido, IProgress<Modelos.ProgressoProcessamento>? progresso, CancellationToken cancellationToken);
}
