namespace Transcritor.Arquivo;

/// <summary>Configuração do módulo de arquivo. Seção sugerida: "Transcritor:Arquivo".</summary>
public sealed class OpcoesArquivo
{
    /// <summary>URL base do Speaches.</summary>
    public Uri SpeachesUrl { get; set; } = new("http://localhost:8000");

    /// <summary>
    /// Contêiner do Speaches, ligado quando há o que transcrever e desligado depois de um tempo sem uso
    /// (<see cref="Core.Processos.OpcoesConteineres"/>). Vazio: a lib não liga nem desliga, só chama.
    /// </summary>
    public string ConteinerSpeaches { get; set; } = "speaches";

    /// <summary>Modelo Whisper instalado no Speaches.</summary>
    public string ModeloTranscricao { get; set; } = "Systran/faster-whisper-large-v3";

    /// <summary>Força o idioma falado ("pt" ou "en"). Nulo = detecção automática.</summary>
    public string? Idioma { get; set; }

    /// <summary>
    /// Sem <see cref="Idioma"/> forçado, confere a detecção do Whisper entre português e inglês: transcreve amostras
    /// (<see cref="SegundosConferirIdioma"/>, <see cref="AmostrasConferirIdioma"/>) também no outro idioma e fica com o
    /// que saiu com mais confiança; vence a maioria. Evita a fala com sotaque voltar já traduzida para o idioma errado e
    /// o começo sem fala de um filme sair "nn". Custa umas transcrições curtas a mais por arquivo.
    /// </summary>
    public bool ConferirIdioma { get; set; } = true;

    /// <summary>Tamanho da amostra da conferência do idioma (o Whisper também detecta pelos primeiros 30 s).</summary>
    public double SegundosConferirIdioma { get; set; } = 30;

    /// <summary>
    /// Quantas amostras de <see cref="SegundosConferirIdioma"/>, espalhadas pelo arquivo, a conferência do idioma
    /// usa (vence a maioria; a marca da faixa no contêiner conta como mais um voto). Arquivo curto usa as que couberem.
    /// </summary>
    public int AmostrasConferirIdioma { get; set; } = 3;

    /// <summary>
    /// Nomes e termos do assunto (pessoas, lugares, siglas, jargão), um por linha ou separados por vírgula, mandados ao
    /// Whisper como dica em todos os arquivos. Soma com o arquivo ao lado da mídia
    /// (<see cref="LerVocabularioAoLado"/>). Até 800 caracteres; o que passar fica de fora. Nulo = sem dica.
    /// </summary>
    public string? Vocabulario { get; set; }

    /// <summary>
    /// Lê também "&lt;arquivo&gt;.vocabulario.txt" ao lado da mídia, se existir: o vocabulário daquele vídeo.
    /// </summary>
    public bool LerVocabularioAoLado { get; set; } = true;

    /// <summary>Executável do ffmpeg (nome no PATH ou caminho completo).</summary>
    public string CaminhoFfmpeg { get; set; } = "ffmpeg";

    /// <summary>Executável do ffprobe (nome no PATH ou caminho completo).</summary>
    public string CaminhoFfprobe { get; set; } = "ffprobe";

    /// <summary>Pasta do cache de resultados, indexado pelo hash do arquivo.</summary>
    public string PastaCache { get; set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Transcritor", "cache");

    /// <summary>Também grava "&lt;arquivo&gt;.transcricao.json" ao lado da mídia.</summary>
    public bool GravarJsonAoLado { get; set; } = true;

    /// <summary>
    /// Transcreve de novo, isolado, cada trecho em que o Whisper devolveu palavras sem som alinhado (duração zero),
    /// sinal de alucinação ou repetição na transcrição longa.
    /// </summary>
    public bool RepararTrechosSuspeitos { get; set; } = true;

    /// <summary>Limite de trechos refeitos por arquivo (cada um é uma chamada a mais ao Speaches).</summary>
    public int MaximoTrechosReparados { get; set; } = 30;

    /// <summary>
    /// Transcreve o áudio em pedaços deste tamanho, cortados no ponto mais silencioso perto de cada marca. Cada pedaço
    /// leva como dica só a última frase do anterior (e o vocabulário). No arquivo inteiro, o Whisper entrava em loop
    /// ("no, no, no…") e pulava janelas de 30 s que começavam com música, levando a fala junto: num filme de 2 h, o
    /// erro caiu de 55% para ~16% com pedaços de 30 s (docs/modelos.md). Áudio de até 1,5 pedaço vai inteiro.
    /// 0 = arquivo inteiro de uma vez.
    /// </summary>
    public double SegundosPorPedaco { get; set; } = 30;

    /// <summary>
    /// Áudio de filme com canal central (5.1, 7.1 e afins): transcreve só o canal central, onde fica o diálogo, em vez de
    /// misturar música e efeitos dos outros canais. Num filme de 2 h o erro caiu de 15,5% para 11,1% (docs/modelos.md).
    /// Estéreo e mono não mudam.
    /// </summary>
    public bool UsarCanalCentral { get; set; } = true;

    /// <summary>
    /// Separa a voz da música e dos efeitos antes de transcrever (serviço <c>separador</c>, Demucs). Padrão: só filmes
    /// (faixa com canal central, 5.1/7.1). No filme de 2 h o erro caiu de 11,1% para 9,7–10,7% e os nomes certos de 86%
    /// para 88%, com ~15 min a mais para as 2 h (docs/modelos.md). Em fala limpa não foi medido; a pesquisa indica que
    /// pode piorar, por isso o padrão não separa estéreo nem mono.
    /// </summary>
    public ModoSeparacaoVoz SepararVoz { get; set; } = ModoSeparacaoVoz.Filmes;

    /// <summary>
    /// Com a voz separada, transcreve de novo, sozinho, cada trecho em que a voz tem energia mas não saiu nenhuma
    /// palavra (gritos, falas curtas). No filme de 2 h: erro 10,7% → 9,5%, nomes 88% → 91%, ~11 min a mais
    /// (docs/modelos.md).
    /// </summary>
    public bool PreencherLacunas { get; set; } = true;

    /// <summary>
    /// Se a mídia tem legenda embutida em texto no idioma falado, transcreve de novo, na faixa inteira misturada, cada fala
    /// da legenda que ficou sem palavra (fala fora do canal central, curta ou no meio de barulho); se o Whisper não ouvir o
    /// que a legenda diz, entra o texto da legenda. No Malcolm S01E01 (10 min): 6 das 172 falas da legenda sumiam. Também
    /// põe na transcrição o ponto final que a legenda tem e o Whisper não (frase corrida de várias falas vira frases).
    /// </summary>
    public bool UsarLegenda { get; set; } = true;

    /// <summary>URL do separador de voz.</summary>
    public Uri SeparadorUrl { get; set; } = new("http://localhost:8002");

    /// <summary>
    /// Contêiner do separador de voz, ligado só quando um arquivo vai ser separado e desligado depois de um tempo sem uso
    /// (<see cref="Core.Processos.OpcoesConteineres"/>). Vazio: a lib não liga nem desliga, só chama.
    /// </summary>
    public string ConteinerSeparador { get; set; } = "separador";

    /// <summary>Tamanho das partes mandadas ao separador (o Demucs carrega a parte inteira na memória).</summary>
    public double SegundosPorParteSeparacao { get; set; } = 600;

    /// <summary>Tempo máximo para separar uma parte.</summary>
    public TimeSpan TimeoutSeparacao { get; set; } = TimeSpan.FromMinutes(15);

    /// <summary>
    /// Com a correção da transcrição ligada, confere cada troca no áudio: reouve a frase com a versão trocada como
    /// dica e só aceita se o Whisper ouvir a palavra nova (veja <see cref="LimiteConfiancaReouvir"/>).
    /// </summary>
    public bool ConferirCorrecaoNoAudio { get; set; } = true;

    /// <summary>Confiança mínima da palavra nova na frase reouvida para a troca valer.</summary>
    public double LimiteConfiancaReouvir { get; set; } = 0.2;

    /// <summary>
    /// Ao fim de cada etapa (transcrição, propostas da correção, conferência no áudio, tradução, análise), tira da GPU o
    /// modelo usado antes de carregar o da etapa seguinte; antes de cada etapa, tira também o do outro serviço (Whisper ou
    /// Ollama) que tenha sobrado de outra execução. Assim cada um cabe inteiro na placa (com 12 GB, o Whisper e um
    /// modelo de 8 GB do Ollama ficam a poucos MB do limite). Serviços que não implementam
    /// <see cref="Core.Contratos.IDescarregavel"/> são pulados.
    /// </summary>
    public bool DescarregarModelosEntreEtapas { get; set; } = true;

    /// <summary>
    /// Quanto esperar o Whisper sair da GPU ao fim da etapa, depois de pedir. Com a imagem original do Speaches 0.8, que
    /// não aceita o pedido, é o tempo máximo de espera pelo tempo ocioso do serviço (<c>WHISPER__TTL</c>); com um TTL
    /// maior, a etapa seguinte começa com o Whisper ainda carregado.
    /// </summary>
    public TimeSpan EsperaDescarregarTranscricao { get; set; } = TimeSpan.FromSeconds(20);

    /// <summary>Intervalo entre as consultas ao Speaches enquanto espera o Whisper sair.</summary>
    internal TimeSpan IntervaloConsultaDescarregar { get; set; } = TimeSpan.FromMilliseconds(500);

    /// <summary>
    /// Um processamento de arquivo por vez na GPU da máquina: antes de carregar o primeiro modelo, a execução pega a vez
    /// (trava em <see cref="ArquivoTravaGpu"/>) e outra execução espera, em vez de pôr um segundo modelo na placa junto.
    /// </summary>
    public bool CoordenarGpu { get; set; } = true;

    /// <summary>Arquivo da vez na GPU (ver <see cref="CoordenadorGpu"/>); o mesmo do tempo real.</summary>
    public string ArquivoTravaGpu { get; set; } = Transcritor.Core.Gpu.VezGpu.CaminhoPadrao;

    /// <summary>
    /// Se o contêiner do tempo real (<see cref="ConteinerTempoReal"/>) estiver no ar sem sessão (ocioso), para ele antes
    /// de cada etapa: ele segura o modelo dele (~2 GB) enquanto está de pé. A próxima sessão de tempo real o liga de novo.
    /// </summary>
    public bool PararTempoRealDuranteArquivo { get; set; } = true;

    /// <summary>Nome do contêiner do WhisperLiveKit.</summary>
    public string ConteinerTempoReal { get; set; } = "whisperlivekit";

    /// <summary>Executável do docker (nome no PATH ou caminho completo).</summary>
    public string CaminhoDocker { get; set; } = "docker";

    /// <summary>Tempo máximo de uma chamada de transcrição.</summary>
    public TimeSpan TimeoutTranscricao { get; set; } = TimeSpan.FromHours(1);

    /// <summary>Caminho do JSON gravado ao lado da mídia.</summary>
    public static string CaminhoJsonAoLado(string caminhoArquivo) => caminhoArquivo + ".transcricao.json";

    /// <summary>Caminho do vocabulário lido ao lado da mídia (ex.: "aula.mp4.vocabulario.txt").</summary>
    public static string CaminhoVocabularioAoLado(string caminhoArquivo) => caminhoArquivo + ".vocabulario.txt";
}

/// <summary>Quando separar a voz da música e dos efeitos antes de transcrever.</summary>
public enum ModoSeparacaoVoz
{
    /// <summary>Nunca separa.</summary>
    Nunca,

    /// <summary>Só faixa com canal central (5.1, 7.1…), o que na prática é filme ou série.</summary>
    Filmes,

    /// <summary>Todo arquivo (não medido em fala limpa).</summary>
    Sempre,
}
