namespace Transcritor.Core.Contratos;

/// <summary>
/// Correção de uma fala para a próxima tentativa da dublagem, gerada a partir do que a avaliação mediu. A fala é achada
/// pela 1ª frase original que ela cobre e pela parte (<see cref="FalaDublada.Frases"/>, <see cref="FalaDublada.Parte"/>).
/// </summary>
/// <param name="Frase">Índice da 1ª frase original da fala.</param>
/// <param name="Parte">Parte da frase dividida (0 = frase inteira).</param>
public sealed record CorrecaoFala(int Frase, int Parte)
{
    /// <summary>
    /// Emoção pedida à voz no lugar da etiqueta da tentativa anterior, no formato da instrução do dublador ("angry",
    /// "sad, whisper", "shouting"); nula = mantém a que estava. A avaliação local não muda a emoção (não há modelo de
    /// emoção validado); fica para quem corrige à mão.
    /// </summary>
    public string? Emocao { get; init; }

    /// <summary>Semente nova para a voz (outra interpretação do mesmo texto); nula = a de sempre.</summary>
    public int? Semente { get; init; }

    /// <summary>
    /// Fala com a tradução completa revisada, sem encurtar nem alongar pelo modelo: a conferência do sentido achou
    /// sentido trocado e a adaptação de tamanho é a causa mais comum (no Malcolm, 0:16, "O que você vê?" no lugar de
    /// "Que que você tá olhando?").
    /// </summary>
    public bool SemAdaptar { get; init; }

    /// <summary>O que a avaliação apontou (vai para o relatório; não muda a voz).</summary>
    public string? Motivo { get; init; }
}

/// <summary>
/// Medidas acústicas de uma voz (sem o fundo) num trecho, pelo serviço <c>avaliador</c>: UTMOS e Praat. Nenhuma delas é
/// emoção: tom e volume que variam também aparecem em fala neutra.
/// </summary>
public sealed record MedidasVoz
{
    /// <summary>Naturalidade prevista pelo UTMOS22 strong (1 a 5); nula com menos de 0,5 s de voz.</summary>
    public double? Utmos { get; init; }

    /// <summary>Do 1º ao último quadro com voz (s); 0 = sem voz.</summary>
    public double FalaSegundos { get; init; }

    /// <summary>Fração da fala com tom (vogais e consoantes sonoras).</summary>
    public double Vozeado { get; init; }

    /// <summary>Mediana do tom (Hz).</summary>
    public double? TomHz { get; init; }

    /// <summary>Faixa do tom, percentil 90 menos 10 (semitons): entonação que varia ou fica plana.</summary>
    public double? TomFaixa { get; init; }

    /// <summary>Desvio-padrão do tom (semitons).</summary>
    public double? TomDesvio { get; init; }

    /// <summary>Tom dos últimos 300 ms vozeados menos a mediana (semitons): fim que sobe ou desce.</summary>
    public double? TomFinal { get; init; }

    /// <summary>Mediana da intensidade nos quadros com voz (dB, relativo).</summary>
    public double? IntensidadeDb { get; init; }

    /// <summary>Faixa da intensidade nos quadros com voz, percentil 90 menos 10 (dB).</summary>
    public double? IntensidadeFaixa { get; init; }

    /// <summary>Pausas internas de pelo menos 150 ms.</summary>
    public int Pausas { get; init; }

    /// <summary>Soma das pausas internas (s).</summary>
    public double PausasSegundos { get; init; }

    /// <summary>Núcleos de sílaba por segundo de fala.</summary>
    public double? SilabasPorSegundo { get; init; }
}

/// <summary>Medidas da voz original e da dublada no mesmo trecho.</summary>
/// <param name="Original">Voz do ator original.</param>
/// <param name="Dublada">Voz dublada.</param>
public sealed record MedidasFala(MedidasVoz Original, MedidasVoz Dublada);

/// <summary>Mede a voz original e a dublada de uma fala (qualidade acústica e prosódia), sem modelo de emoção.</summary>
public interface IMedidorVoz
{
    /// <summary>Identifica serviço, modelos e versão das medidas; entra na chave do cache.</summary>
    string Identificador { get; }

    /// <param name="vozOriginal">WAV 16 bits mono só com a voz original do trecho.</param>
    /// <param name="vozDublada">WAV 16 bits mono só com a voz dublada do mesmo trecho.</param>
    /// <param name="cancellationToken">Cancelamento.</param>
    Task<MedidasFala> MedirAsync(byte[] vozOriginal, byte[] vozDublada, CancellationToken cancellationToken);
}

/// <summary>Uma fala para conferir o sentido: o original e o que a dublagem diz.</summary>
/// <param name="Original">Texto original.</param>
/// <param name="Texto">Texto falado na dublagem.</param>
public sealed record FalaParaConferir(string Original, string Texto);

/// <summary>Falas seguidas para conferir o sentido da dublagem, com vizinhas só de contexto.</summary>
/// <param name="Antes">Falas originais anteriores (contexto).</param>
/// <param name="Falas">Falas a conferir, em ordem.</param>
/// <param name="Depois">Falas originais seguintes (contexto).</param>
/// <param name="Origem">Idioma do original.</param>
/// <param name="Destino">Idioma da dublagem.</param>
public sealed record PedidoSentido(
    IReadOnlyList<string> Antes, IReadOnlyList<FalaParaConferir> Falas, IReadOnlyList<string> Depois, string Origem, string Destino);

/// <summary>Resultado da conferência do sentido de uma fala.</summary>
/// <param name="Mantido">A dublagem diz o mesmo que o original (paráfrase e gíria valem).</param>
/// <param name="Nota">0 a 10: 10 = mesmo sentido e intenção; 0 = oposto ou sem relação.</param>
/// <param name="Problema">O que mudou, em português; nulo se nada.</param>
public sealed record SentidoConferido(bool Mantido, double Nota, string? Problema);

/// <summary>Confere, pelo texto, se a dublagem diz o mesmo que o original (modelo de linguagem local).</summary>
public interface IConferenciaSentido
{
    /// <summary>Identifica modelo e versão do pedido; entra na chave do cache.</summary>
    string Identificador { get; }

    /// <summary>Um resultado por fala, na mesma ordem (nulo no item que o modelo não respondeu); nulo se falhou.</summary>
    Task<IReadOnlyList<SentidoConferido?>?> ConferirAsync(PedidoSentido pedido, CancellationToken cancellationToken);
}

/// <summary>Pedido a um avaliador de emoção: a voz original e a dublada da mesma fala.</summary>
/// <param name="VozOriginal">WAV 16 bits mono só com a voz original.</param>
/// <param name="VozDublada">WAV 16 bits mono só com a voz dublada.</param>
/// <param name="Original">Texto original.</param>
/// <param name="Texto">Texto dublado.</param>
public sealed record PedidoEmocaoOuvida(byte[] VozOriginal, byte[] VozDublada, string Original, string Texto);

/// <summary>
/// Avaliador de emoção da voz dublada contra a original. Só registre um modelo <b>validado</b> para isso (calibrado
/// contra a escuta): sem ele a lib não dá nota de emoção e nenhuma dublagem é aprovada por inteiro, só na acústica
/// (pedido do usuário, 2026-11-29). A lib não registra nenhum.
/// </summary>
public interface IAvaliadorEmocao
{
    /// <summary>Identifica modelo e versão; entra na chave do cache.</summary>
    string Identificador { get; }

    /// <summary>Nota de 0 a 10 (mesma emoção e intensidade do ator); nula se não conseguiu avaliar.</summary>
    Task<double?> AvaliarAsync(PedidoEmocaoOuvida pedido, CancellationToken cancellationToken);
}

/// <summary>
/// Notas de 0 a 10 de uma fala dublada, tiradas de medidas locais. Nota nula = não medida (fala curta demais para o
/// UTMOS, componente ausente); <see cref="Emocao"/> nula = emoção não avaliada.
/// </summary>
public sealed record NotasFala
{
    /// <summary>Naturalidade acústica: UTMOS da voz dublada contra a régua da dublagem profissional.</summary>
    public double? Naturalidade { get; init; }

    /// <summary>Variação de entonação: faixa do tom da dublada contra a da original, com a tolerância entre idiomas.</summary>
    public double? Entonacao { get; init; }

    /// <summary>Variação de intensidade: faixa de volume da dublada contra a da original (não é emoção).</summary>
    public double? Intensidade { get; init; }

    /// <summary>Ritmo e pausas: sílabas por segundo e pausas da dublada contra as da original.</summary>
    public double? Ritmo { get; init; }

    /// <summary>A voz diz o texto da dublagem: erro de palavras do Whisper contra o texto.</summary>
    public double? Inteligibilidade { get; init; }

    /// <summary>Fidelidade do conteúdo: o texto da dublagem diz o mesmo que o original (modelo de linguagem local).</summary>
    public double? Fidelidade { get; init; }

    /// <summary>Expressividade emocional, só com um <see cref="IAvaliadorEmocao"/> validado; nula = não avaliada.</summary>
    public double? Emocao { get; init; }

    /// <summary>Qualidade geral acústica e de conteúdo: média das notas medidas, sem a emoção.</summary>
    public double Geral { get; init; }

    /// <summary>Problema grave (sentido trocado, voz que não diz o texto, fala sem voz).</summary>
    public bool ProblemaGrave { get; init; }

    /// <summary>Problemas específicos, em frases curtas.</summary>
    public IReadOnlyList<string> Problemas { get; init; } = [];

    /// <summary>O que o Whisper ouviu na voz dublada.</summary>
    public string? Ouvido { get; init; }

    /// <summary>Erro de palavras do que se ouviu contra o texto da dublagem (0 a 1).</summary>
    public double? ErroPalavras { get; init; }

    /// <summary>O que a conferência do sentido apontou.</summary>
    public string? ProblemaSentido { get; init; }

    /// <summary>Medidas acústicas das duas vozes (para conferir e recalibrar).</summary>
    public MedidasFala? Medidas { get; init; }
}

/// <summary>Uma fala da dublagem com as notas.</summary>
/// <param name="Indice">Posição da fala em <see cref="ResultadoDublagem.Falas"/>.</param>
/// <param name="Inicio">Início da fala na trilha dublada (s).</param>
/// <param name="Fim">Fim da fala (s).</param>
/// <param name="Notas">Notas; nulas se não deu para medir (a dublagem então não é aprovada).</param>
/// <param name="Reprovada">Fala abaixo do mínimo, com problema grave ou sem notas.</param>
public sealed record AvaliacaoFala(int Indice, double Inicio, double Fim, NotasFala? Notas, bool Reprovada);

/// <summary>Situação da dublagem depois da avaliação.</summary>
public enum SituacaoAvaliacao
{
    /// <summary>Passou na acústica, no conteúdo e na emoção (por um avaliador de emoção validado): pode ser liberada.</summary>
    Aprovada,

    /// <summary>
    /// Passou na acústica e no conteúdo, mas a emoção não foi avaliada: não é uma aprovação completa e não deve ser
    /// tocada sozinha como aprovada.
    /// </summary>
    AprovadaAcustica,

    /// <summary>Nenhuma tentativa passou: precisa de revisão humana e não deve ser tocada sozinha.</summary>
    PrecisaRevisao,

    /// <summary>A dublagem não foi medida (serviço fora do ar ou desligado): também não deve ser tocada sozinha.</summary>
    NaoAvaliada,
}

/// <summary>Resultado da avaliação de uma dublagem inteira.</summary>
/// <param name="Situacao">Aprovada, aprovada só na acústica, precisa de revisão ou não avaliada.</param>
/// <param name="Tentativa">Tentativa avaliada (1 = a primeira dublagem).</param>
/// <param name="Naturalidade">Média das falas, ponderada pela duração; nula sem notas.</param>
/// <param name="Emocao">Média da expressividade emocional; nula quando a emoção não foi avaliada.</param>
/// <param name="Geral">Média da qualidade geral (sem a emoção), ponderada pela duração.</param>
/// <param name="Falas">Notas de cada fala.</param>
/// <param name="Juiz">Medidores usados (para saber o que se calibrou).</param>
public sealed record ResultadoAvaliacao(
    SituacaoAvaliacao Situacao, int Tentativa, double? Naturalidade, double? Emocao, double? Geral, IReadOnlyList<AvaliacaoFala> Falas,
    string? Juiz)
{
    /// <summary>Aprovada por inteiro, inclusive na emoção (só então pode ser tocada sem alguém ouvir antes).</summary>
    public bool Aprovada => Situacao == SituacaoAvaliacao.Aprovada;

    /// <summary>Passou na acústica e no conteúdo (aprovada por inteiro ou só na acústica).</summary>
    public bool AprovacaoAcustica => Situacao is SituacaoAvaliacao.Aprovada or SituacaoAvaliacao.AprovadaAcustica;

    /// <summary>A emoção foi avaliada por um <see cref="IAvaliadorEmocao"/> (senão <see cref="Emocao"/> fica nula).</summary>
    public bool EmocaoAvaliada => Emocao is not null;

    /// <summary>Média da variação de entonação.</summary>
    public double? Entonacao { get; init; }

    /// <summary>Média da variação de intensidade.</summary>
    public double? Intensidade { get; init; }

    /// <summary>Média do ritmo e das pausas.</summary>
    public double? Ritmo { get; init; }

    /// <summary>Média da inteligibilidade (a voz diz o texto).</summary>
    public double? Inteligibilidade { get; init; }

    /// <summary>Média da fidelidade do conteúdo.</summary>
    public double? Fidelidade { get; init; }

    /// <summary>Por que não foi aprovada por inteiro (resumo para o usuário); nulo se aprovada.</summary>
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
/// Avalia uma dublagem gravada, fala por fala, com medidas locais (voz separada do fundo, UTMOS e Praat, Whisper,
/// sentido pelo texto e, se houver, emoção por um modelo validado) e aplica o critério de aprovação.
/// </summary>
public interface IAvaliacaoDublagem
{
    Task<ResultadoAvaliacao> AvaliarAsync(PedidoAvaliacao pedido, IProgress<Modelos.ProgressoProcessamento>? progresso, CancellationToken cancellationToken);
}
