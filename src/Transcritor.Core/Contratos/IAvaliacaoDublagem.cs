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
    /// "sad, whisper", "shouting"); nula = mantém a que estava. A avaliação por medidas não muda a emoção (não há modelo
    /// de emoção validado); fica para quem chama o <c>dublar</c> com correções feitas de ouvido.
    /// </summary>
    public string? Emocao { get; init; }

    /// <summary>Semente nova para a voz (outra interpretação do mesmo texto); nula = a de sempre.</summary>
    public int? Semente { get; init; }

    /// <summary>
    /// Fala com a tradução completa revisada, sem encurtar nem alongar pelo modelo: a avaliação achou sentido trocado ou
    /// a voz acelerada demais, e a adaptação de tamanho é a causa mais comum (no Malcolm, 0:16, "O que você vê?" no lugar de "Que que você tá olhando?").
    /// </summary>
    public bool SemAdaptar { get; init; }

    /// <summary>O que a avaliação apontou (vai para o relatório; não muda a voz).</summary>
    public string? Motivo { get; init; }
}

/// <summary>Medidas de um trecho de áudio, tiradas do sinal pelo medidor local (docker/avaliador), sem modelo de linguagem.</summary>
public sealed record MedidasAudio
{
    /// <summary>Nota MOS prevista pelo UTMOS (1 a 5; naturalidade e qualidade da voz); nula se não pedida ou trecho curto.</summary>
    public double? Utmos { get; init; }

    /// <summary>Tempo com voz no trecho (s).</summary>
    public double VozSegundos { get; init; }

    /// <summary>Tom mediano das partes vozeadas (Hz).</summary>
    public double? TomMedianaHz { get; init; }

    /// <summary>Faixa de tom (percentil 90 menos 10, em semitons): quanto a entonação sobe e desce.</summary>
    public double? TomFaixa { get; init; }

    /// <summary>Desvio-padrão do tom (semitons).</summary>
    public double? TomDesvio { get; init; }

    /// <summary>Faixa de intensidade dos quadros com voz (percentil 90 menos 10, dB).</summary>
    public double? IntensidadeFaixa { get; init; }

    /// <summary>Maior silêncio entre a primeira e a última voz do trecho (s).</summary>
    public double? PausaMaior { get; init; }

    /// <summary>Fração do trecho entre a primeira e a última voz que é silêncio.</summary>
    public double? SilencioFracao { get; init; }
}

/// <summary>Um trecho de áudio para o medidor.</summary>
/// <param name="Wav">WAV 16 bits mono.</param>
/// <param name="Naturalidade">Pede a nota do UTMOS (só para a voz dublada: a faixa original tem música e efeitos).</param>
public sealed record AudioParaMedir(byte[] Wav, bool Naturalidade);

/// <summary>Mede trechos de áudio no próprio sinal (UTMOS, tom, intensidade e pausas), localmente.</summary>
public interface IMedidorVoz
{
    /// <summary>Identifica o serviço e a versão das medidas; entra na chave do cache.</summary>
    string Identificador { get; }

    /// <summary>Medidas de cada trecho, na mesma ordem.</summary>
    Task<IReadOnlyList<MedidasAudio>> MedirAsync(IReadOnlyList<AudioParaMedir> audios, CancellationToken cancellationToken);
}

/// <summary>
/// Modelo de emoção validado para a dublagem: ouve a fala original e a dublada e diz, de 0 a 10, se a dublada tem a
/// emoção da original. A lib não traz nenhum: sem um registrado, a emoção fica "não avaliada" e a dublagem não passa de
/// <see cref="SituacaoAvaliacao.AprovadaAcustica"/>. Variação de tom e de volume não é emoção (pedido do usuário,
/// 2026-11-29): registre aqui só um modelo que foi conferido contra a escuta de pessoas.
/// </summary>
public interface IAvaliadorEmocao
{
    /// <summary>Identifica o modelo; entra no resultado (para saber o que se validou).</summary>
    string Identificador { get; }

    /// <summary>Nota de 0 a 10; nula se não conseguiu avaliar a fala.</summary>
    Task<double?> AvaliarAsync(byte[] wavOriginal, byte[] wavDublado, CancellationToken cancellationToken);
}

/// <summary>O que foi medido numa fala dublada, para conferir as notas e calibrar o critério.</summary>
public sealed record MedidasFala
{
    /// <summary>Medidas da voz dublada no tempo da fala.</summary>
    public MedidasAudio? Dublada { get; init; }

    /// <summary>Medidas da voz do ator no tempo da fala original.</summary>
    public MedidasAudio? Original { get; init; }

    /// <summary>O que a transcrição local (Whisper) ouviu na voz dublada.</summary>
    public string? Transcrito { get; init; }

    /// <summary>Quanto o transcrito bate com o texto que a voz devia falar (chrF, 0 a 1).</summary>
    public double? Concordancia { get; init; }

    /// <summary>O texto dublado tem o sentido do original, pelo modelo local de tradução; nulo se não conferido.</summary>
    public bool? SentidoIgual { get; init; }

    /// <summary>Sílabas por segundo de voz na dublada.</summary>
    public double? SilabasPorSegundo { get; init; }

    /// <summary>Chance de a voz dublada ser de mulher (modelo de gênero do dublador).</summary>
    public double? MulherDublada { get; init; }

    /// <summary>Chance de a voz do ator ser de mulher.</summary>
    public double? MulherOriginal { get; init; }

    /// <summary>Semelhança do timbre (ECAPA) com as outras falas do mesmo personagem na dublagem (−1 a 1).</summary>
    public double? Timbre { get; init; }

    /// <summary>
    /// Tempo (ms) em que a voz dublada cai de 6 a 20 dB abaixo do normal dela no fim da fala; nulo sem a trilha só da voz
    /// ou com a fala colada na seguinte.
    /// </summary>
    public double? QuedaFinal { get; init; }
}

/// <summary>
/// Notas de 0 a 10 de uma fala dublada, calculadas das medidas locais (<see cref="MedidasFala"/>). Nula = não medida:
/// a emoção só tem nota com um <see cref="IAvaliadorEmocao"/> validado, e a ênfase não tem medida validada.
/// </summary>
public sealed record NotasFala
{
    /// <summary>Naturalidade pelo UTMOS; só informativa (não acompanhou o ouvido do usuário na calibração).</summary>
    public double? Naturalidade { get; init; }

    /// <summary>Expressividade emocional; nula sem modelo de emoção validado.</summary>
    public double? Emocao { get; init; }

    /// <summary>Variação de entonação comparada com a do ator, com folga para a diferença entre os idiomas.</summary>
    public double? Entonacao { get; init; }

    /// <summary>Variação de intensidade comparada com a do ator, com a mesma folga.</summary>
    public double? Intensidade { get; init; }

    /// <summary>Ritmo, pausas e fluidez: velocidade da fala, aceleração aplicada e pausas sobrando.</summary>
    public double? Ritmo { get; init; }

    /// <summary>Ênfase nas palavras certas; nula (sem medida validada).</summary>
    public double? Enfase { get; init; }

    /// <summary>Ausência de fala monótona (faixa de tom da própria fala; não é emoção).</summary>
    public double? SemMonotonia { get; init; }

    /// <summary>Fidelidade: a voz diz o texto (transcrição local) e o texto tem o sentido do original.</summary>
    public double? Fidelidade { get; init; }

    /// <summary>Média das notas medidas acima, sem a emoção; só informativa (a liberação é pelos problemas graves).</summary>
    public double? Geral { get; init; }

    /// <summary>Problema grave (sentido trocado, voz que não diz o texto, gênero ou timbre trocado, fala cortada).</summary>
    public bool ProblemaGrave { get; init; }

    /// <summary>Problemas achados, em frases curtas.</summary>
    public IReadOnlyList<string> Problemas { get; init; } = [];

    /// <summary>O que foi medido.</summary>
    public MedidasFala? Medidas { get; init; }
}

/// <summary>Uma fala da dublagem com as notas.</summary>
/// <param name="Indice">Posição da fala em <see cref="ResultadoDublagem.Falas"/>.</param>
/// <param name="Inicio">Início da fala na trilha dublada (s).</param>
/// <param name="Fim">Fim da fala (s).</param>
/// <param name="Notas">Notas; nulas se a fala não pôde ser medida (a dublagem então não é aprovada).</param>
/// <param name="Reprovada">Fala com problema grave, sem medida, ou com a emoção (quando avaliada) abaixo do mínimo.</param>
public sealed record AvaliacaoFala(int Indice, double Inicio, double Fim, NotasFala? Notas, bool Reprovada);

/// <summary>Situação da dublagem depois da avaliação.</summary>
public enum SituacaoAvaliacao
{
    /// <summary>Sem defeito medido e com a emoção avaliada por um modelo validado e aprovada.</summary>
    Aprovada,

    /// <summary>
    /// Liberada pelos defeitos medidos: nenhum problema grave (sentido trocado, voz que não diz o texto, gênero ou timbre
    /// errado, fala cortada ou acelerada demais) e a fidelidade conferida. Naturalidade (UTMOS, só informativo: não
    /// acompanhou o ouvido do usuário na calibração) e emoção não foram avaliadas: não é uma aprovação completa. A mídia
    /// vai para o nome pedido, e quem toca deve avisar que naturalidade e emoção não foram conferidas.
    /// </summary>
    AprovadaAcustica,

    /// <summary>Nenhuma tentativa passou: precisa de revisão humana e não deve ser tocada sozinha.</summary>
    PrecisaRevisao,

    /// <summary>A dublagem não foi medida (serviço fora do ar ou avaliação desligada): também não deve ser tocada sozinha.</summary>
    NaoAvaliada,
}

/// <summary>Resultado da avaliação de uma dublagem inteira.</summary>
/// <param name="Situacao">Aprovada, liberada pelos defeitos medidos, precisa de revisão ou não avaliada.</param>
/// <param name="Tentativa">Tentativa avaliada (1 = a primeira dublagem).</param>
/// <param name="Naturalidade">Média do UTMOS das falas (0 a 10), ponderada pela duração; só informativa; nula sem notas.</param>
/// <param name="Emocao">Média da expressividade emocional; nula se a emoção não foi avaliada.</param>
/// <param name="Geral">Média da nota geral das medidas, ponderada pela duração; só informativa.</param>
/// <param name="Falas">Notas de cada fala.</param>
/// <param name="Juiz">O que mediu (serviços e versão do critério), para saber o que se calibrou.</param>
public sealed record ResultadoAvaliacao(
    SituacaoAvaliacao Situacao, int Tentativa, double? Naturalidade, double? Emocao, double? Geral, IReadOnlyList<AvaliacaoFala> Falas,
    string? Juiz)
{
    /// <summary>Aprovação completa: sem defeito medido e com a emoção avaliada e aprovada.</summary>
    public bool Aprovada => Situacao == SituacaoAvaliacao.Aprovada;

    /// <summary>Sem defeito medido e com a fidelidade conferida (com ou sem a emoção avaliada): pode ir para o nome pedido.</summary>
    public bool Liberada => Situacao is SituacaoAvaliacao.Aprovada or SituacaoAvaliacao.AprovadaAcustica;

    /// <summary>A emoção foi avaliada por um modelo validado (<see cref="IAvaliadorEmocao"/>).</summary>
    public bool EmocaoAvaliada => Emocao is not null;

    /// <summary>Por que não teve a aprovação completa (resumo para o usuário); nulo se aprovada.</summary>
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

    /// <summary>
    /// WAV só com a voz dublada, no tempo da mídia (o <c>dublar</c> guarda para a avaliação). Nulo = a voz é separada da
    /// faixa dublada pelo separador (o UTMOS daria nota baixa pela música e pelos efeitos).
    /// </summary>
    public string? VozDublada { get; init; }
}

/// <summary>
/// Avalia uma dublagem gravada, fala por fala, com medidas locais (<see cref="IMedidorVoz"/>, transcrição, timbre) e
/// aplica o critério de aprovação, separando a aprovação acústica da emocional.
/// </summary>
public interface IAvaliacaoDublagem
{
    Task<ResultadoAvaliacao> AvaliarAsync(PedidoAvaliacao pedido, IProgress<Modelos.ProgressoProcessamento>? progresso, CancellationToken cancellationToken);
}
