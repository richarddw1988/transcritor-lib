namespace Transcritor.Core.Contratos;

/// <summary>
/// Tom e nível de um trecho de voz em quadros de 40 ms (25 por segundo, o passo dos tokens de áudio do dublador). É a
/// entrada medida do mapa de atuação (<see cref="AtuacaoFala"/>); quem mede é o medidor local (docker/avaliador ou o
/// Praat dos scripts), a lib só calcula em cima.
/// </summary>
/// <param name="TomSemitons">Tom de cada quadro em semitons absolutos (12·log2(Hz)); nulo = quadro sem voz vozeada.</param>
/// <param name="NivelDb">Nível de cada quadro (dBFS).</param>
public sealed record QuadrosVoz(IReadOnlyList<double?> TomSemitons, IReadOnlyList<double> NivelDb)
{
    /// <summary>Quadros por segundo.</summary>
    public const int PorSegundo = 25;
}

/// <summary>Uma palavra da transcrição com o tempo relativo ao começo da fala (s).</summary>
public sealed record PalavraTempo(string Texto, double Inicio, double Fim);

/// <summary>O normal do personagem (mediana das falas dele): o tom e o volume de cada fala são medidos contra isto.</summary>
/// <param name="TomSemitons">Tom normal (semitons absolutos).</param>
/// <param name="NivelDb">Nível normal (dBFS, média dos quadros com som).</param>
public sealed record NormalPersonagem(double TomSemitons, double NivelDb);

/// <summary>Uma pausa no meio da fala (silêncio pela energia, não pelos tempos do Whisper, que esticam as palavras).</summary>
/// <param name="Inicio">Começo (s, relativo à fala).</param>
/// <param name="Duracao">Duração (s).</param>
/// <param name="DepoisDaPalavra">Índice da palavra que acaba antes da pausa.</param>
public sealed record PausaAtuacao(double Inicio, double Duracao, int DepoisDaPalavra);

/// <summary>Camada 1, medidas acústicas da fala inteira.</summary>
/// <param name="Duracao">Do começo da 1ª palavra ao fim da última (s).</param>
/// <param name="Tom">Tom mediano acima do normal do personagem (st); nulo sem voz vozeada.</param>
/// <param name="Volume">Nível acima do normal do personagem (dB).</param>
/// <param name="FaixaTom">Percentil 90 menos 10 do tom (st).</param>
/// <param name="FaixaVolume">Percentil 90 menos 10 do nível dos quadros com som (dB).</param>
/// <param name="SilabasPorSegundo">Sílabas (contadas no texto) por segundo de fala, sem as pausas.</param>
/// <param name="Pausas">Pausas no meio da fala.</param>
public sealed record MedidasAtuacao(
    double Duracao, double? Tom, double Volume, double? FaixaTom, double FaixaVolume, double SilabasPorSegundo,
    IReadOnlyList<PausaAtuacao> Pausas)
{
    /// <summary>Relação harmônico-ruído (dB) medida fora da lib (Praat); nula = não medida.</summary>
    public double? Hnr { get; init; }

    /// <summary>Jitter (%) medido fora da lib (Praat); nulo = não medido.</summary>
    public double? Jitter { get; init; }
}

/// <summary>Camada 1 por palavra.</summary>
/// <param name="Texto">A palavra.</param>
/// <param name="Inicio">Começo (s, relativo à fala).</param>
/// <param name="Fim">Fim (s).</param>
/// <param name="Tom">Tom mediano da palavra acima do normal (st); nulo sem voz vozeada.</param>
/// <param name="Volume">Nível da palavra acima do normal (dB).</param>
/// <param name="DuracaoPorSilaba">Segundos por sílaba.</param>
/// <param name="Destaque">Soma dos desvios-padrão (z) de tom, volume e duração por sílaba dentro da fala: a maior é a
/// palavra enfatizada.</param>
public sealed record PalavraAtuacao(string Texto, double Inicio, double Fim, double? Tom, double Volume, double DuracaoPorSilaba, double Destaque);

/// <summary>Jeito de falar, independente da emoção e da intensidade.</summary>
public enum ComportamentoVocal
{
    /// <summary>Faltou evidência para dizer.</summary>
    Indeterminado,

    /// <summary>Volume e tom perto do normal.</summary>
    Normal,

    /// <summary>Bem mais alto e mais agudo que o normal.</summary>
    Grito,

    /// <summary>Bem mais baixo e com pouca voz vozeada.</summary>
    Sussurro,

    /// <summary>Choro (só com um classificador que o diga; as medidas sozinhas não bastam).</summary>
    Choro,

    /// <summary>Riso no meio da fala (idem).</summary>
    RisoFalado,

    /// <summary>Respiração ofegante (idem).</summary>
    Ofegante,

    /// <summary>Voz tremida: o tom oscila rápido entre quadros vizinhos.</summary>
    Tremido,
}

/// <summary>
/// Camada 2, interpretação com confiança. Emoção, intensidade e jeito de falar são dimensões separadas; o que não tem
/// evidência fica nulo ou <see cref="ComportamentoVocal.Indeterminado"/>.
/// </summary>
/// <param name="Emocoes">Pontuações de um classificador de emoção pelo áudio (ex.: emotion2vec, rótulo → 0..1); nulo
/// sem classificador.</param>
/// <param name="Valencia">Desagradável (−1) a agradável (+1), das <paramref name="Emocoes"/>; nula sem elas.</param>
/// <param name="Excitacao">Calma (0) a agitada (1), das <paramref name="Emocoes"/>; nula sem elas.</param>
/// <param name="Comportamento">Jeito de falar.</param>
/// <param name="ConfiancaComportamento">0 a 1.</param>
/// <param name="Intensidade">0 (contida) a 1 (no limite), pelo quanto tom e volume saem do normal.</param>
public sealed record InterpretacaoAtuacao(
    IReadOnlyDictionary<string, double>? Emocoes, double? Valencia, double? Excitacao, ComportamentoVocal Comportamento,
    double ConfiancaComportamento, double Intensidade);

/// <summary>
/// Curva por quadro de 40 ms no formato do campo "curva" do dublador (docker/dublador/curva.py): tom acima do normal
/// (st), volume relativo à média da fala (dB), progresso do texto (fração das letras já faladas) e pausa.
/// </summary>
public sealed record CurvaAtuacao(IReadOnlyList<double?> Tom, IReadOnlyList<double?> Volume, IReadOnlyList<double> Progresso, IReadOnlyList<bool> Pausa)
{
    /// <summary>
    /// Qualidade da voz por quadro, relativa ao normal do personagem (adaptador v18; nula sem a medida): esforço vocal
    /// (dB da banda de 1 a 4 kHz menos a de 60 Hz a 1 kHz; sobe com voz tensa, desce com voz soprosa).
    /// </summary>
    public IReadOnlyList<double?>? Esforco { get; init; }

    /// <summary>Harmônico/ruído (dB) relativo ao normal: desce com ar, rouquidão e choro.</summary>
    public IReadOnlyList<double?>? Hnr { get; init; }

    /// <summary>Tremor do tom (semitons) relativo ao normal: sobe com voz trêmula.</summary>
    public IReadOnlyList<double?>? Tremor { get; init; }

    /// <summary>
    /// Nível da fala inteira (adaptador v22; nulo sem a medida): volume dela acima (+) ou abaixo (−) do normal do personagem,
    /// em dB na escala da dublagem. O <see cref="Volume"/> é relativo à própria fala e não diz se ela é calma ou forte.
    /// </summary>
    public double? Nivel { get; init; }
}

/// <summary>Camada 3, o que a fala no outro idioma deve seguir.</summary>
/// <param name="PalavraEnfase">Índice da palavra enfatizada (<see cref="PalavraAtuacao.Destaque"/> maior); nulo com
/// menos de 2 palavras.</param>
/// <param name="TextoEnfase">A palavra enfatizada.</param>
/// <param name="PosicaoEnfase">Posição relativa dela no tempo da fala (0 a 1).</param>
/// <param name="Pausas">Posição relativa (0 a 1) de cada pausa no tempo da fala.</param>
/// <param name="Curva">A curva para o dublador.</param>
public sealed record InstrucoesAtuacao(int? PalavraEnfase, string? TextoEnfase, double PosicaoEnfase, IReadOnlyList<double> Pausas, CurvaAtuacao Curva);

/// <summary>Intenção pragmática: o que a fala quer dizer além do sentido literal. Separada da emoção e do jeito de falar.</summary>
public enum IntencaoPragmatica
{
    /// <summary>Faltou evidência para dizer (o padrão: nenhuma pista sozinha decide).</summary>
    Indeterminado,

    /// <summary>Sincera, quer dizer o que diz.</summary>
    Literal,

    /// <summary>Diz o contrário do que quer dizer.</summary>
    Ironia,

    /// <summary>Ironia para ferir ou zombar de alguém.</summary>
    Sarcasmo,

    /// <summary>Zombaria leve, gozação.</summary>
    Deboche,

    /// <summary>Quer provocar uma reação.</summary>
    Provocacao,

    /// <summary>Dois sentidos de propósito.</summary>
    DuploSentido,

    /// <summary>Hostilidade disfarçada de cordialidade.</summary>
    PassivoAgressivo,

    /// <summary>Elogio que quer dizer o contrário.</summary>
    ElogioIronico,

    /// <summary>Crítica sob outra forma.</summary>
    CriticaDisfarcada,

    /// <summary>Exagero ou subestimação de propósito.</summary>
    Exagero,
}

/// <summary>
/// Pistas do texto para a intenção, de um modelo de linguagem que leu a fala e as vizinhas (ex.: o gemma3). Só o texto:
/// a voz entra pelas medidas do mapa.
/// </summary>
/// <param name="ChanceNaoLiteral">0 a 1: chance de a fala não querer dizer o sentido literal.</param>
/// <param name="Sugerida">Tipo que o texto sugere, se não literal.</param>
/// <param name="ValenciaLiteral">Sentimento do sentido literal, de −1 (negativo) a +1 (positivo); nulo se não dado.</param>
public sealed record PistasIntencaoTexto(double ChanceNaoLiteral, IntencaoPragmatica? Sugerida = null, double? ValenciaLiteral = null);

/// <summary>Confiança em quatro níveis (o método de anotação: alta, média, baixa, insuficiente).</summary>
public enum NivelConfianca
{
    /// <summary>Sem evidência para dizer.</summary>
    Insuficiente,

    /// <summary>Poucos elementos.</summary>
    Baixa,

    /// <summary>Provável, há alternativas.</summary>
    Media,

    /// <summary>Contexto claro e sinais consistentes.</summary>
    Alta,
}

/// <summary>Camada 2, intenção pragmática com confiança e as pistas que pesaram.</summary>
/// <param name="Tipo">A intenção principal; <see cref="IntencaoPragmatica.Indeterminado"/> sem evidência (o "não sei").</param>
/// <param name="Confianca">0 a 1.</param>
/// <param name="PistaVocal">0 a 1: ênfase exagerada, palavra alongada, tom fora do normal (nula sem palavras).</param>
/// <param name="Descompasso">0 a 1: distância entre o sentimento literal do texto e o da voz (nulo sem os dois).</param>
/// <param name="Pistas">As pistas que pesaram, em palavras.</param>
public sealed record IntencaoAtuacao(IntencaoPragmatica Tipo, double Confianca, double? PistaVocal, double? Descompasso, IReadOnlyList<string> Pistas)
{
    /// <summary>Intenções secundárias, quando há mais de uma (a principal é <see cref="Tipo"/>).</summary>
    public IReadOnlyList<IntencaoPragmatica> Secundarias { get; init; } = [];

    /// <summary><see cref="Confianca"/> em quatro níveis: alta ≥ 0,75, média ≥ 0,5, baixa ≥ 0,25; abaixo, ou sem
    /// intenção determinada, insuficiente.</summary>
    public NivelConfianca Nivel => Tipo == IntencaoPragmatica.Indeterminado ? NivelConfianca.Insuficiente
        : Confianca >= 0.75 ? NivelConfianca.Alta : Confianca >= 0.5 ? NivelConfianca.Media : Confianca >= 0.25 ? NivelConfianca.Baixa : NivelConfianca.Insuficiente;
}

/// <summary>
/// Um trecho da fala com o mesmo comportamento (o método de anotação: agrupar palavras, não uma emoção por palavra):
/// emoções com intensidade e expressão vocal. Vem de quem analisou a fala (a marcação do usuário ou um modelo); a lib
/// não o mede sozinha.
/// </summary>
/// <param name="Texto">As palavras do trecho.</param>
/// <param name="PrimeiraPalavra">Índice da 1ª palavra do trecho em <see cref="AtuacaoFala.Palavras"/>.</param>
/// <param name="UltimaPalavra">Índice da última (inclusive).</param>
/// <param name="Inicio">Começo (s, relativo à fala).</param>
/// <param name="Fim">Fim (s).</param>
public sealed record TrechoAtuacao(string Texto, int PrimeiraPalavra, int UltimaPalavra, double Inicio, double Fim)
{
    /// <summary>Emoções do trecho (várias) com intensidade de 0 a 5.</summary>
    public IReadOnlyDictionary<string, int> Emocoes { get; init; } = new Dictionary<string, int>();

    /// <summary>Expressão vocal (volume, velocidade, entonação, características da voz, recursos expressivos).</summary>
    public IReadOnlyList<string> ExpressaoVocal { get; init; } = [];

    /// <summary>Intensidade do trecho de 0 a 5.</summary>
    public int Intensidade { get; init; }
}

/// <summary>Mapa de atuação de uma fala: medidas, interpretação e instruções, em camadas separadas.</summary>
public sealed record AtuacaoFala(MedidasAtuacao Medidas, IReadOnlyList<PalavraAtuacao> Palavras, InterpretacaoAtuacao Interpretacao, InstrucoesAtuacao Instrucoes)
{
    /// <summary>Intenção pragmática (ironia, sarcasmo...), analisada à parte da emoção e do jeito de falar; sem pistas do
    /// texto fica <see cref="IntencaoPragmatica.Indeterminado"/>.</summary>
    public IntencaoAtuacao Intencao { get; init; } = new(IntencaoPragmatica.Indeterminado, 0, null, null, []);

    /// <summary>Trechos com emoção e expressão vocal, quando alguém (marcação ou modelo) os analisou; vazio = a fala
    /// inteira é um trecho só.</summary>
    public IReadOnlyList<TrechoAtuacao> Trechos { get; init; } = [];
}
