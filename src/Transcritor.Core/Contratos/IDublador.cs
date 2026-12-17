using Transcritor.Core.Modelos;

namespace Transcritor.Core.Contratos;

/// <summary>Pedido de dublagem de uma mídia já transcrita.</summary>
/// <param name="Midia">Vídeo ou áudio original.</param>
/// <param name="Transcricao">
/// JSON da lib para a mídia (frases com tempo). Frases sem <see cref="Frase.Traducao"/> são traduzidas para
/// <paramref name="Destino"/> antes de dublar.
/// </param>
/// <param name="Destino">Idioma da dublagem ("pt" ou "en"); diferente do idioma falado.</param>
/// <param name="Saida">
/// Mídia de saída com a faixa dublada (padrão) e as originais; nula = ao lado da original, com ".dublado.{destino}" no
/// nome.
/// </param>
/// <param name="ReferenciaVoz">
/// WAV com 3 a 10 s da voz a clonar; nulo = escolhida no próprio áudio (ver <c>OpcoesDublagem.Voz</c>).
/// </param>
/// <param name="TextoReferencia">O que se diz em <paramref name="ReferenciaVoz"/>, no idioma falado (opcional).</param>
public sealed record PedidoDublagem(
    string Midia,
    ResultadoTranscricao Transcricao,
    string Destino,
    string? Saida = null,
    string? ReferenciaVoz = null,
    string? TextoReferencia = null)
{
    /// <summary>
    /// Correções pedidas pelo avaliador para falas de uma tentativa anterior (<see cref="CorrecaoFala"/>); nulo ou vazio =
    /// nenhuma. Cada uma vale para a fala com a mesma 1ª frase e a mesma parte.
    /// </summary>
    public IReadOnlyList<CorrecaoFala>? Correcoes { get; init; }

    /// <summary>
    /// Guarda também a trilha só com a voz dublada (<see cref="ResultadoDublagem.Voz"/>, WAV ao lado da saída), para a
    /// avaliação medir a voz sem a música e os efeitos.
    /// </summary>
    public bool GuardarVoz { get; init; }

    /// <summary>
    /// Falas que são do mesmo personagem, apontadas por quem ouviu (<see cref="MesmoPersonagem"/>); nulo ou vazio = só o
    /// agrupamento automático. Vale no modo de uma voz por personagem. A mesma pessoa gritando, cantando ou sussurrando
    /// vira outro personagem na impressão de voz: no Malcolm, o Hal gritando ficou com semelhança 0,24 com ele, abaixo de
    /// pares de pessoas diferentes (0,25 e 0,26), e nenhuma medida do áudio (idade, tom, cena, diálogo) separou os dois casos.
    /// </summary>
    public IReadOnlyList<MesmoPersonagem>? MesmosPersonagens { get; init; }
}

/// <summary>A fala que toca em <paramref name="Fala"/> é do mesmo personagem que a fala que toca em <paramref name="Com"/>.</summary>
/// <param name="Fala">Um momento (segundos na mídia original) dentro da fala ou a até 2 s dela.</param>
/// <param name="Com">Um momento dentro de outra fala do personagem que fica (a voz dele vale para as duas).</param>
public sealed record MesmoPersonagem(double Fala, double Com)
{
    /// <summary>
    /// Lê "5:48=0:07" (fala = com), com tempos em segundos ("348"), "m:ss" ou "h:mm:ss" e decimais com ponto ("5:48.5").
    /// </summary>
    /// <exception cref="FormatException">Texto fora desse formato.</exception>
    public static MesmoPersonagem Ler(string texto)
    {
        ArgumentNullException.ThrowIfNull(texto);
        var partes = texto.Split('=');
        if (partes.Length != 2 || TempoTexto.Tentar(partes[0]) is not { } fala || TempoTexto.Tentar(partes[1]) is not { } com)
        {
            throw new FormatException($"Esperado \"tempo=tempo\" (ex.: 5:48=0:07), veio \"{texto}\".");
        }

        return new MesmoPersonagem(fala, com);
    }
}

/// <summary>Uma fala da dublagem e como ela foi encaixada no tempo.</summary>
/// <param name="Frases">Índices (em <see cref="ResultadoTranscricao.Frases"/>) das frases originais que a fala cobre.</param>
/// <param name="Original">Texto original.</param>
/// <param name="Texto">Texto falado na dublagem.</param>
/// <param name="Inicio">Início na trilha dublada, em segundos.</param>
/// <param name="Fim">Fim na trilha dublada, em segundos.</param>
/// <param name="Aceleracao">Quanto a fala foi acelerada em relação à natural (1 = natural; abaixo de 1, mais lenta para terminar com a boca).</param>
/// <param name="Atraso">Segundos depois do início original (negativo = começou antes).</param>
/// <param name="Encurtada">A tradução foi reescrita mais curta para caber.</param>
/// <param name="Cortada">Mesmo acelerada até o limite não coube e o fim foi cortado.</param>
/// <param name="Revisao">Problema achado na tradução e corrigido (nulo se nenhum).</param>
public sealed record FalaDublada(
    IReadOnlyList<int> Frases,
    string Original,
    string Texto,
    double Inicio,
    double Fim,
    double Aceleracao,
    double Atraso,
    bool Encurtada,
    bool Cortada,
    string? Revisao)
{
    /// <summary>Personagem (0, 1, 2... na ordem em que aparecem) quando a voz é por personagem; nulo com uma voz só.</summary>
    public int? Falante { get; init; }

    /// <summary>Número da parte (1, 2, ...) quando a frase longa foi dublada em partes; 0 = frase inteira.</summary>
    public int Parte { get; init; }

    /// <summary>Ganho aplicado à voz para seguir a intensidade da fala original (dB; 0 = sem ajuste).</summary>
    public double Ganho { get; init; }

    /// <summary>A tradução foi reescrita mais longa, com o mesmo sentido, para durar o tempo em que a boca fala.</summary>
    public bool Alongada { get; init; }

    /// <summary>
    /// Quanto o tom da voz foi deslocado (semitons; 0 = nada) para seguir a entonação da fala original: o ator que sobe a
    /// voz numa fala faz a dublada subir também.
    /// </summary>
    public double Tom { get; init; }

    /// <summary>
    /// Voz do personagem quando a voz é por personagem: "female" ou "male" (o gênero que a lib deu a ele pelo tom das
    /// falas); nulo com uma voz só.
    /// </summary>
    public string? Voz { get; init; }

    /// <summary>
    /// Emoção pedida à voz nesta fala ("angry", "sad, whisper", "shouting"...), etiquetada pelo texto e pelo volume e tom
    /// da fala original (<c>OpcoesDublagem.Emocao</c>); nula = neutra ou sem etiqueta.
    /// </summary>
    public string? Emocao { get; init; }

    /// <summary>
    /// Intenção lida no texto da fala original com a conversa em volta (<see cref="IAnalisadorIntencao"/>), quando a
    /// intenção está ligada (<c>OpcoesTraducao.AnalisarIntencao</c>); nula sem ela. Só a não literal (ironia, sarcasmo,
    /// deboche, provocação) vai ao pedido do jeito falado.
    /// </summary>
    public IntencaoPragmatica? Intencao { get; init; }

    /// <summary>Chance de a fala original não ser literal (1 − chance de sincero), com a intenção ligada; nula sem ela.</summary>
    public double? ChanceNaoLiteral { get; init; }

    /// <summary>
    /// O texto é o da legenda embutida no idioma da dublagem (<c>OpcoesDublagem.TraducaoDaLegenda</c>), sem encurtar nem alongar.
    /// </summary>
    public bool DaLegenda { get; init; }
}

/// <summary>Resultado da dublagem.</summary>
/// <param name="Midia">Mídia gravada com a faixa dublada.</param>
/// <param name="Relatorio">JSON com as falas (o mesmo que <paramref name="Falas"/>).</param>
/// <param name="Falas">Falas na ordem.</param>
public sealed record ResultadoDublagem(string Midia, string Relatorio, IReadOnlyList<FalaDublada> Falas)
{
    /// <summary>
    /// Avaliação de qualidade pela IA (<see cref="IAvaliacaoDublagem"/>); nula quando a dublagem não passou pelo
    /// avaliador. Só com <see cref="ResultadoAvaliacao.Aprovada"/> a mídia fica no nome pedido; senão ela vai para o nome
    /// com ".revisar" e não deve ser tocada sozinha.
    /// </summary>
    public ResultadoAvaliacao? Avaliacao { get; init; }

    /// <summary>WAV só com a voz dublada (quando pedido em <see cref="PedidoDublagem.GuardarVoz"/>); nulo sem ele.</summary>
    public string? Voz { get; init; }
}

/// <summary>Dublagem português ↔ inglês com a voz clonada, encaixada no tempo das falas originais.</summary>
public interface IDublador
{
    Task<ResultadoDublagem> DublarAsync(PedidoDublagem pedido, IProgress<ProgressoProcessamento>? progresso, CancellationToken cancellationToken);
}

/// <summary>Pedido de voz para uma fala.</summary>
/// <param name="Texto">O que dizer.</param>
/// <param name="Idioma">"pt" ou "en".</param>
/// <param name="Referencia">WAV com a voz a clonar (nulo = voz automática).</param>
/// <param name="TextoReferencia">O que se diz na referência.</param>
/// <param name="Duracao">Segundos que a fala deve durar; nulo = ritmo natural.</param>
/// <param name="Instrucao">Como a voz deve soar ("male, portuguese accent"); nulo = só a referência.</param>
/// <param name="Semente">Semente aleatória (vozes diferentes para a mesma instrução); nulo = a do serviço (0).</param>
public sealed record PedidoVoz(
    string Texto, string Idioma, byte[]? Referencia, string? TextoReferencia, double? Duracao, string? Instrucao = null,
    int? Semente = null)
{
    /// <summary>
    /// Curva do ator original (tom, volume e pausas por quadro de 40 ms) para o adaptador treinado com ela (v17); nula =
    /// sem curva. O progresso vazio não é mandado.
    /// </summary>
    public CurvaAtuacao? Curva { get; init; }
}

/// <summary>Impressão da voz de uma fala, para saber quem fala.</summary>
/// <param name="Vetor">Vetor normalizado: falas da mesma pessoa têm produto escalar alto.</param>
/// <param name="F0">Tom mediano em Hz; nulo sem trecho vozeado.</param>
public sealed record ImpressaoVoz(IReadOnlyList<float> Vetor, double? F0)
{
    /// <summary>
    /// Chance de a voz ser de mulher, de homem e de criança (somam 1), por um modelo de idade e gênero; nulo se o serviço
    /// não tem esse modelo (aí o gênero vem do tom).
    /// </summary>
    public GeneroVoz? Genero { get; init; }

    /// <summary>Idade estimada (anos); nulo se o serviço não estima.</summary>
    public double? Idade { get; init; }

    /// <summary>Faixa de tom da fala (semitons entre os percentis 10 e 90 do tom): a melodia; nula sem tom medido.</summary>
    public double? FaixaTom { get; init; }
}

/// <summary>Chances de uma voz ser de mulher, de homem e de criança (somam 1).</summary>
/// <param name="Mulher">Chance de ser voz de mulher.</param>
/// <param name="Homem">Chance de ser voz de homem.</param>
/// <param name="Crianca">Chance de ser voz de criança.</param>
public sealed record GeneroVoz(double Mulher, double Homem, double Crianca);

/// <summary>Tira a impressão da voz de uma fala (separar personagens na dublagem).</summary>
public interface IImpressaoVoz
{
    /// <param name="wav">WAV com a fala de uma pessoa.</param>
    /// <param name="cancellationToken">Cancelamento.</param>
    Task<ImpressaoVoz> ImpressaoAsync(byte[] wav, CancellationToken cancellationToken);
}

/// <summary>Texto para fala (TTS) com clonagem de voz.</summary>
public interface IVozDublagem
{
    /// <summary>Identifica serviço e modelo; entra na chave do cache das vozes.</summary>
    string Identificador { get; }

    /// <summary>Gera a fala: WAV PCM 16 bits mono.</summary>
    Task<byte[]> FalarAsync(PedidoVoz pedido, CancellationToken cancellationToken);
}

/// <summary>Pedido para reescrever uma tradução mais curta, para a dublagem caber no tempo.</summary>
/// <param name="Original">Frase original.</param>
/// <param name="Traducao">Tradução completa.</param>
/// <param name="Origem">Idioma do original.</param>
/// <param name="Destino">Idioma da tradução.</param>
/// <param name="MaximoCaracteres">Tamanho máximo da nova tradução.</param>
public sealed record PedidoEncurtar(string Original, string Traducao, string Origem, string Destino, int MaximoCaracteres)
{
    /// <summary>
    /// Versão curta devolvida antes e recusada pela lib (muleta ou etiqueta nova, curta demais...), ou nulo: o adaptador
    /// tenta de novo sem repetir o problema.
    /// </summary>
    public string? Recusada { get; init; }

    /// <summary>
    /// Tamanho mínimo da nova versão (caracteres), quando a recusada saiu curta demais; nulo sem mínimo.
    /// </summary>
    public int? MinimoCaracteres { get; init; }

    /// <summary>Palavras da tradução cuja ideia a <see cref="Recusada"/> perdeu: a nova versão precisa dizê-las. Nulo sem isso.</summary>
    public IReadOnlyList<string>? Perdidas { get; init; }
}

/// <summary>Fala vizinha mandada como contexto: o original e o texto que vai ser dublado.</summary>
public sealed record FalaVizinha(string Original, string Traducao);

/// <summary>Pedido de várias versões curtas de uma fala, com as vizinhas, para a lib escolher (<see cref="PedidoNotaCurta"/>).</summary>
/// <param name="Original">Frase original.</param>
/// <param name="Traducao">Tradução completa.</param>
/// <param name="Origem">Idioma do original.</param>
/// <param name="Destino">Idioma da tradução.</param>
/// <param name="MaximoCaracteres">Tamanho máximo de cada versão.</param>
/// <param name="Antes">Falas anteriores, na ordem.</param>
/// <param name="Depois">Falas seguintes, na ordem.</param>
public sealed record PedidoOpcoesCurtas(
    string Original, string Traducao, string Origem, string Destino, int MaximoCaracteres,
    IReadOnlyList<FalaVizinha> Antes, IReadOnlyList<FalaVizinha> Depois);

/// <summary>Pedido de nota de uma versão curta: alguém diria isso ali, com o sentido do original?</summary>
/// <param name="Original">Frase original.</param>
/// <param name="Curta">Versão a avaliar.</param>
/// <param name="Destino">Idioma da versão.</param>
/// <param name="Antes">Falas anteriores, na ordem.</param>
/// <param name="Depois">Falas seguintes, na ordem.</param>
public sealed record PedidoNotaCurta(
    string Original, string Curta, string Destino, IReadOnlyList<FalaVizinha> Antes, IReadOnlyList<FalaVizinha> Depois);

/// <summary>Pedido para reescrever uma fala da dublagem como se diria em voz alta, mexendo o mínimo.</summary>
/// <param name="Original">Frase original.</param>
/// <param name="Texto">A fala traduzida.</param>
/// <param name="Destino">Idioma da fala.</param>
/// <param name="MaximoCaracteres">Tamanho máximo da reescrita.</param>
/// <param name="Antes">Falas anteriores, na ordem.</param>
/// <param name="Depois">Falas seguintes, na ordem.</param>
public sealed record PedidoNatural(
    string Original, string Texto, string Destino, int MaximoCaracteres, IReadOnlyList<FalaVizinha> Antes, IReadOnlyList<FalaVizinha> Depois);

/// <summary>Pedido para escolher, entre duas versões da mesma fala, a que se diria em voz alta.</summary>
/// <param name="Original">Frase original.</param>
/// <param name="Nova">Versão nova.</param>
/// <param name="Atual">Versão que está na dublagem.</param>
/// <param name="Destino">Idioma das versões.</param>
public sealed record PedidoPreferir(string Original, string Nova, string Atual, string Destino);

/// <summary>Pedido para conferir se a versão curta de uma fala da dublagem diz o mesmo que o original.</summary>
/// <param name="Original">Frase original.</param>
/// <param name="Traducao">Tradução completa.</param>
/// <param name="Curta">Versão curta a conferir.</param>
/// <param name="Origem">Idioma do original.</param>
/// <param name="Destino">Idioma da tradução.</param>
public sealed record PedidoConferirCurta(string Original, string Traducao, string Curta, string Origem, string Destino);

/// <summary>
/// Pedido para reescrever uma tradução mais longa, com o mesmo sentido, para a dublagem durar o tempo em que a boca fala.
/// </summary>
/// <param name="Original">Frase original.</param>
/// <param name="Traducao">Tradução completa.</param>
/// <param name="Origem">Idioma do original.</param>
/// <param name="Destino">Idioma da tradução.</param>
/// <param name="MinimoPalavrasNovas">Quantas palavras a mais, no mínimo.</param>
/// <param name="MaximoPalavrasNovas">Quantas palavras a mais, no máximo.</param>
public sealed record PedidoAlongar(
    string Original, string Traducao, string Origem, string Destino, int MinimoPalavrasNovas, int MaximoPalavrasNovas);

/// <summary>Pedido para cortar a tradução de uma frase longa nas mesmas partes em que o original foi falado.</summary>
/// <param name="PartesOriginal">A frase original, em partes (cortadas nas pausas e vírgulas da fala).</param>
/// <param name="Traducao">Tradução da frase inteira.</param>
/// <param name="Origem">Idioma do original.</param>
/// <param name="Destino">Idioma da tradução.</param>
public sealed record PedidoDividir(IReadOnlyList<string> PartesOriginal, string Traducao, string Origem, string Destino);

/// <summary>Pedido para passar as falas de uma cena para o jeito falado da dublagem, mexendo o mínimo.</summary>
/// <param name="Originais">Falas originais da cena, em ordem.</param>
/// <param name="Traducoes">Tradução de cada fala, na mesma ordem.</param>
/// <param name="Origem">Idioma do original.</param>
/// <param name="Destino">Idioma da tradução.</param>
/// <param name="Intencoes">
/// Intenção não literal de cada fala (ironia, sarcasmo, deboche, provocação), na mesma ordem; nulo no item literal ou
/// indeterminado, e a lista nula quando a intenção está desligada. A fala com intenção pode mudar mais para manter o tom.
/// </param>
public sealed record PedidoFalado(
    IReadOnlyList<string> Originais, IReadOnlyList<string> Traducoes, string Origem, string Destino,
    IReadOnlyList<IntencaoTexto?>? Intencoes = null);

/// <summary>Uma fala para etiquetar a emoção: o texto e como o ator a disse, em relação ao normal dele.</summary>
/// <param name="Texto">Texto da fala (a tradução que vai ser falada).</param>
/// <param name="VolumeDb">Volume em relação à mediana das falas do mesmo personagem (dB); nulo se não medido.</param>
/// <param name="TomSemitons">Tom em relação à mediana das falas do mesmo personagem (semitons); nulo se não medido.</param>
/// <param name="Ritmo">Letras por segundo em relação à mediana da mídia (1 = normal).</param>
public sealed record FalaParaEmocao(string Texto, double? VolumeDb, double? TomSemitons, double Ritmo);

/// <summary>Falas seguidas para etiquetar a emoção, com vizinhas só de contexto.</summary>
/// <param name="Antes">Textos das falas anteriores (contexto).</param>
/// <param name="Falas">Falas a etiquetar, em ordem.</param>
/// <param name="Depois">Textos das falas seguintes (contexto).</param>
public sealed record PedidoEmocao(IReadOnlyList<string> Antes, IReadOnlyList<FalaParaEmocao> Falas, IReadOnlyList<string> Depois);

/// <summary>Como uma fala foi atuada.</summary>
/// <param name="Emocao">neutral, happy, sad, angry, scared ou surprised.</param>
/// <param name="Entrega">normal, shouting ou whisper.</param>
public sealed record EmocaoFala(string Emocao, string Entrega);

/// <summary>Pedido para conferir se a fala dublada tem o sentido da original.</summary>
/// <param name="Original">Fala original.</param>
/// <param name="Texto">Fala dublada.</param>
/// <param name="Origem">Idioma da original.</param>
/// <param name="Destino">Idioma da dublagem.</param>
public sealed record PedidoSentido(string Original, string Texto, string Origem, string Destino);

/// <summary>
/// Adapta a tradução para a dublagem: no jeito falado, mais curta ou mais longa com o mesmo sentido, ou cortada em
/// partes.
/// </summary>
public interface IAdaptadorDublagem
{
    /// <summary>Identifica modelo e versão do prompt; entra na chave do cache.</summary>
    string Identificador { get; }

    Task<string> EncurtarAsync(PedidoEncurtar pedido, CancellationToken cancellationToken);

    /// <summary>
    /// Várias versões curtas da fala, escritas com as vizinhas à vista. Vazio se não conseguiu ou se o adaptador não faz
    /// isso (o padrão): a lib fica só com a de <see cref="EncurtarAsync"/>.
    /// </summary>
    Task<IReadOnlyList<string>> EncurtarOpcoesAsync(PedidoOpcoesCurtas pedido, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        return Task.FromResult<IReadOnlyList<string>>([]);
    }

    /// <summary>
    /// Nota de 1 a 5 da versão curta no contexto (5 = o que se diria ali, com o sentido todo do original; 1 = escrita
    /// errada ou outro sentido). Nula se não avaliou (o padrão).
    /// </summary>
    Task<double?> NotaNoContextoAsync(PedidoNotaCurta pedido, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        return Task.FromResult<double?>(null);
    }

    /// <summary>A fala reescrita como se diria em voz alta, mexendo o mínimo. Nula se não conseguiu ou não faz (o padrão).</summary>
    Task<string?> NaturalizarAsync(PedidoNatural pedido, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        return Task.FromResult<string?>(null);
    }

    /// <summary>
    /// Chance (0 a 1) de a versão nova ser a que se diria em voz alta, e não a atual; 0,5 = tanto faz. Nula se não
    /// comparou (o padrão).
    /// </summary>
    Task<double?> PreferirAsync(PedidoPreferir pedido, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        return Task.FromResult<double?>(null);
    }

    /// <summary>
    /// A versão curta diz o mesmo que o original (mesma ação, mesmo sujeito, mesmo tipo de frase)? A lib recusa a curta
    /// que volta <c>false</c> e pede outra. Nulo se não conferiu; o padrão não confere, para um adaptador que só encurta
    /// continuar valendo.
    /// </summary>
    Task<bool?> MesmoSentidoAsync(PedidoConferirCurta pedido, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        return Task.FromResult<bool?>(null);
    }

    /// <summary>
    /// Chance (0 a 1) de a nova versão (<see cref="PedidoConferirCurta.Curta"/>) ter perdido uma ação, coisa, pessoa ou
    /// quantidade que a tradução completa diz. A lib só pergunta quando já faltam palavras de conteúdo. Nula se não
    /// conferiu (o padrão).
    /// </summary>
    Task<double?> PerdeuIdeiaAsync(PedidoConferirCurta pedido, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        return Task.FromResult<double?>(null);
    }

    /// <summary>
    /// A tradução reescrita mais longa, sem informação nova. O padrão devolve a própria tradução (não alonga), para um
    /// adaptador que só encurta continuar valendo.
    /// </summary>
    Task<string> AlongarAsync(PedidoAlongar pedido, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        return Task.FromResult(pedido.Traducao);
    }

    /// <summary>
    /// As traduções de uma cena no jeito falado da dublagem ("Olá" → "Oi", "está" → "tá", "nós vamos" → "a gente vai"),
    /// uma por fala, na mesma ordem. Nulo se não conseguiu ou se o adaptador não faz isso (o padrão).
    /// </summary>
    Task<IReadOnlyList<string>?> FalarAsync(PedidoFalado pedido, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        return Task.FromResult<IReadOnlyList<string>?>(null);
    }

    /// <summary>
    /// A tradução cortada em tantas partes quantas o original, cada uma com o sentido da parte correspondente e as
    /// mesmas palavras da tradução, em ordem. Nulo se não conseguiu.
    /// </summary>
    Task<IReadOnlyList<string>?> DividirAsync(PedidoDividir pedido, CancellationToken cancellationToken);

    /// <summary>
    /// Emoção e entrega de cada fala, na mesma ordem (nulo no item que o modelo não etiquetou). Nulo se não conseguiu ou
    /// se o adaptador não faz isso (o padrão).
    /// </summary>
    Task<IReadOnlyList<EmocaoFala?>?> EmocoesAsync(PedidoEmocao pedido, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        return Task.FromResult<IReadOnlyList<EmocaoFala?>?>(null);
    }

    /// <summary>
    /// O texto dublado tem o sentido do original (avaliação da dublagem: confere só o texto; que a voz diz o texto é a
    /// transcrição que confere). Nulo se não conseguiu ou se o adaptador não faz isso (o padrão).
    /// </summary>
    Task<bool?> ConferirSentidoAsync(PedidoSentido pedido, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        return Task.FromResult<bool?>(null);
    }
}

/// <summary>Aparelho por onde passa a voz de uma fala na mistura original (telefone, computador), estimado pelo modelo.</summary>
/// <param name="CorteBaixo">Corte de graves (Hz; 40 = sem corte).</param>
/// <param name="CorteAlto">Corte de agudos (Hz; 12000 = sem corte).</param>
/// <param name="Aparelho">Escore de 0 a 1 (passa de 0,5 com corte baixo acima de 150 Hz ou alto abaixo de 9 kHz); não é probabilidade calibrada.</param>
public sealed record AcusticaFala(double CorteBaixo, double CorteAlto, double Aparelho);

/// <summary>
/// Estimador de acústica (serviço <c>dublador</c>, <c>POST /acustica</c>; scripts/treino/acustica, v1): de 1 a 4 s da mistura
/// original de uma fala (canal central), estima os cortes do aparelho por onde a voz passa, sem confundir o timbre de quem
/// fala com o do canal. No Malcolm S01E01 marcou as 5 falas do homem da videochamada e 1 de 110 falas dos outros.
/// </summary>
public interface IEstimadorAcustica
{
    /// <summary>Os cortes estimados na mistura da fala (WAV, qualquer taxa); nulo se o serviço não tem o estimador.</summary>
    /// <param name="mistura">Mistura original da fala, em WAV.</param>
    /// <param name="cancellationToken">Cancelamento.</param>
    Task<AcusticaFala?> EstimarAsync(byte[] mistura, CancellationToken cancellationToken);
}

/// <summary>
/// Conversão de timbre (serviço <c>dublador</c>, <c>POST /timbre</c>, conversor do OpenVoice V2): troca a "cor" de uma voz
/// gerada pela de uma referência, mantendo o que se diz, a pronúncia e a entonação. Usada para aproximar a voz brasileira
/// do personagem do timbre do ator original sem clonar o ator (clonar levava o sotaque americano).
/// </summary>
public interface IConversorTimbre
{
    /// <summary>A <paramref name="voz"/> (WAV) com o timbre da <paramref name="referencia"/> (WAV), em WAV de 24 kHz.</summary>
    /// <param name="voz">Voz gerada, em WAV.</param>
    /// <param name="referencia">Trecho da voz cujo timbre se quer (3 a 10 s), em WAV.</param>
    /// <param name="forca">Quanto converter (o <c>tau</c> do OpenVoice; 0,3 na bancada; menor muda menos).</param>
    /// <param name="cancellationToken">Cancelamento.</param>
    Task<byte[]> ConverterTimbreAsync(byte[] voz, byte[] referencia, double forca, CancellationToken cancellationToken);
}
