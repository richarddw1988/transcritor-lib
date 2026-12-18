namespace Transcritor.Dublagem;

/// <summary>De onde vem a voz clonada quando o pedido não traz uma referência.</summary>
public enum ModoVoz
{
    /// <summary>
    /// <see cref="PorFalante"/> em faixa com canal central (filmes 5.1/7.1, vários personagens) e
    /// <see cref="Desenhada"/> nas outras (curso, aula: um falante).
    /// </summary>
    Automatica,

    /// <summary>
    /// Separa as falas por quem fala (impressão da voz, ECAPA) e cria uma voz para cada personagem pela instrução, com
    /// gênero e idade pelo tom dele (homem, mulher, criança) e semente própria, sem clonar ninguém. No AMI: 11 grupos
    /// para 11 pessoas, 99,5% das falas na pessoa certa, gênero certo nas 11.
    /// </summary>
    PorFalante,

    /// <summary>
    /// Voz criada pelo modelo em cada fala só pela <see cref="OpcoesDublagem.InstrucaoVoz"/>, sem referência e sem clonar
    /// ninguém, com semente fixa. Escolhida pelo usuário por escuta (2026-11-26): sem sotaque americano.
    /// </summary>
    Instrucao,

    /// <summary>
    /// Voz criada pelo modelo a partir de <see cref="OpcoesDublagem.InstrucaoVoz"/> (sem clonar ninguém): uma fala de
    /// amostra é gerada uma vez e serve de referência para todas, para a voz não mudar de uma fala para outra. Clonar o
    /// falante inglês deixa sotaque americano no português (avaliação do usuário, 2026-11-26).
    /// </summary>
    Desenhada,

    /// <summary>Um trecho do próprio áudio (a primeira frase de 4 a 10 s) para todas as falas: um falante só (curso, aula).</summary>
    Fixa,

    /// <summary>Cada fala clona a voz do próprio trecho original (filmes com vários falantes, sem saber quem fala).</summary>
    PorFrase,
}

/// <summary>Onde a conversão de timbre (<see cref="OpcoesDublagem.ConverterTimbre"/>) aproxima a voz do ator original.</summary>
public enum ModoConversaoTimbre
{
    /// <summary>Não converte (padrão até a escuta do usuário).</summary>
    Desligada,

    /// <summary>
    /// Converte só a amostra de cada personagem, uma vez; as falas clonam a amostra convertida. Mais barato e não mexe
    /// na "mesma voz" entre as falas; se o timbre passa para as falas clonadas: não medido.
    /// </summary>
    Amostra,

    /// <summary>
    /// Converte cada fala clonada. Bancada (2026-11-29, 6 personagens do Malcolm, tau 0,3): ECAPA com o ator −0,01 → 0,12,
    /// Hal 29 → 39 anos estimados e Lois 28 → 44, sotaque brasileiro mantido; UTMOS 3,96 → 3,42, "mesma voz" 0,72 → 0,64,
    /// Lois 4,7 st abaixo da atriz; 0,07 a 0,14 s por fala, pico de 475 MiB de VRAM.
    /// </summary>
    Falas,
}

/// <summary>Quando a dublagem mantém o fundo (música e efeitos) separado da voz original.</summary>
public enum ModoFundo
{
    /// <summary>
    /// Só em faixa com canal central (filmes 5.1/7.1), onde há música e efeitos para manter. Em fala com pouco fundo
    /// (curso, aula) o que o separador devolve é quase só resto da voz original: o usuário ouviu "o inglês no fundo"
    /// mesmo limpo, e ele sumiu sem o fundo (2026-11-26).
    /// </summary>
    Filmes,

    /// <summary>Sempre separa e mantém o fundo.</summary>
    Sempre,

    /// <summary>Nunca: só a dublagem (com <see cref="OpcoesDublagem.VolumeOriginal"/> acima de 0, o original por baixo).</summary>
    Nunca,
}

/// <summary>Configuração da dublagem. Seção sugerida: "Transcritor:Dublagem".</summary>
public sealed class OpcoesDublagem
{
    /// <summary>URL base do serviço de voz (docker/dublador).</summary>
    public Uri DubladorUrl { get; set; } = new("http://localhost:8003");

    /// <summary>Contêiner do serviço de voz, ligado sob demanda. Vazio: a lib não liga nem desliga, só chama.</summary>
    public string ConteinerDublador { get; set; } = "dublador";

    /// <summary>Modelo do OmniVoice no Hugging Face (o fine-tune pt-BR também fala inglês).</summary>
    public string Modelo { get; set; } = "edwixx/omnivoice-brpt-v15";

    /// <summary>Tempo limite de cada fala gerada.</summary>
    public TimeSpan Timeout { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>De onde vem a voz clonada sem <c>PedidoDublagem.ReferenciaVoz</c>.</summary>
    public ModoVoz Voz { get; set; } = ModoVoz.Automatica;

    /// <summary>
    /// Como a voz <see cref="ModoVoz.Instrucao"/> ou <see cref="ModoVoz.Desenhada"/> soa, nos atributos do OmniVoice
    /// (gênero, idade, tom, sotaque); nulo = "male" na dublagem para português ("male, portuguese accent" com
    /// <see cref="SotaqueNaInstrucao"/> ou <see cref="Emocao"/>) e "male, american accent" para inglês. No modo <see cref="ModoVoz.PorFalante"/> o gênero e a idade vêm de cada personagem (modelo de idade e gênero ou tom; ver <see cref="IdadeNaVoz"/>).
    /// </summary>
    public string? InstrucaoVoz { get; set; }

    /// <summary>Quanto a fala pode ser acelerada sem reescrever a tradução (1,15 = 15% mais rápida).</summary>
    public double AceleracaoMaxima { get; set; } = 1.15;

    /// <summary>
    /// Quanto a fala pode ficar mais lenta para terminar junto com a boca (0,9 = 10% mais lenta; 1 não desacelera).
    /// Erro de palavras da voz em português (40 falas, 330 palavras, pelo Whisper): 2,1% no ritmo natural, 2,4% a
    /// 0,85×, 3,6% a 0,8×, 3,0% a 0,75× e a 0,7×. Com 0,75 a clareza não caía, mas o usuário ouviu "a voz mais lenta" em
    /// falas a 0,75× e a 0,85× (Malcolm, 1:27 e 2:10); a fala que não preenche a boca a 0,9× é alongada pelo texto
    /// (<see cref="Alongar"/>).
    /// </summary>
    public double DesaceleracaoMaxima { get; set; } = 0.9;

    /// <summary>
    /// Quanto a fala dublada pode passar do fim da fala original (segundos), se a seguinte ainda não começou. Na dublagem
    /// profissional brasileira do Malcolm (S01E01, contra a voz original em inglês) a fala termina 0,09 s depois da
    /// original (mediana) e dura 1,03 vez a original; a da lib terminava 0,15 s antes e durava 0,88.
    /// </summary>
    public double FolgaFim { get; set; } = 0.1;

    /// <summary>Aceleração máxima depois de encurtar a tradução; o que ainda não couber é cortado no fim.</summary>
    public double AceleracaoLimite { get; set; } = 1.3;

    /// <summary>
    /// Sílabas por segundo que a fala pode ter depois do encaixe; acima disso ela é encurtada mesmo cabendo até
    /// <see cref="AceleracaoLimite"/> (nulo desliga). O juiz da voz reprova acima de 8 ("atropelada"); nas 93 falas novas do
    /// Thunderbolts (2026-12-10) era a 1ª causa de reprovação do v17 (19 de 186 vozes).
    /// </summary>
    public double? SilabasPorSegundoMaximas { get; set; } = 8.0;

    /// <summary>
    /// Na nova tentativa de encurtar, depois de uma versão recusada por ficar curta demais (abaixo de 60% do pedido), diz
    /// ao modelo o tamanho mínimo. Nas 15 falas atropeladas do Thunderbolts (2026-12-10): aprovadas 18 → 19 de 36,
    /// encurtadas 2 → 4 ("É por isso que ele fez isso." → "Por isso fez." recusada → "Por isso ele fez."); Malcolm 90 s igual.
    /// </summary>
    public bool CurtaComMinimo { get; set; } = true;

    /// <summary>
    /// Encurta escolhendo: em vez de uma versão só, o adaptador escreve outras 5 com as falas vizinhas à vista, as que
    /// passam nas regras recebem uma nota de 1 a 5 no contexto e fica a de maior nota que mantém o sentido. Abaixo de
    /// <see cref="NotaMinimaCurta"/> nenhuma entra e a completa fica. Experimental (docs/modelos.md).
    /// </summary>
    public bool EncurtarPeloContexto { get; set; }

    /// <summary>Menor nota (1 a 5) que a versão curta precisa ter com <see cref="EncurtarPeloContexto"/>.</summary>
    public double NotaMinimaCurta { get; set; } = 3.0;

    /// <summary>
    /// Confere se a tradução completa é o que um brasileiro diria: o jeito falado (<see cref="Coloquial"/>) que ficou pior
    /// que a tradução volta atrás, e cada fala é reescrita mexendo o mínimo; a reescrita só entra se
    /// passar nas regras, ganhar da atual na comparação, mantiver o sentido e não perder nenhuma ideia. Só para português
    /// (docs/modelos.md).
    /// </summary>
    public bool RevisarNaturalidade { get; set; } = true;

    /// <summary>
    /// Usa a legenda embutida no idioma da dublagem, quando a mídia tem uma, como tradução das falas que ela cobre
    /// (docs/modelos.md). A fala sem par na legenda, ou que ela resume demais, fica com a tradução automática.
    /// </summary>
    public bool TraducaoDaLegenda { get; set; } = true;

    /// <summary>
    /// Com <see cref="TraducaoDaLegenda"/>, dubla por cima da fala de um personagem a interrupção do outro que só a legenda tem ("Só
    /// representei a mim mesmo.", por baixo da Lois, no Superman): o reconhecimento ouve uma voz só. Pede a separação por personagem.
    /// </summary>
    public bool FalasPorCima { get; set; } = true;

    /// <summary>
    /// Ouve (Whisper) a voz das falas de uma ou duas palavras antes de montar a trilha e troca a que não diz o texto por outra das
    /// <see cref="SementesPorFala"/> já geradas que diga.
    /// </summary>
    public bool OuvirFalasCurtas { get; set; } = true;

    /// <summary>
    /// Fala com boca original até isto (segundos) é encurtada quando não cabe na boca a <see cref="AceleracaoMaxima"/>,
    /// em vez de acelerar até <see cref="AceleracaoLimite"/> e passar da boca; nulo desliga. No Malcolm (v26) a Kelly e o
    /// homem da videochamada, que o usuário ouviu "sem expressão", têm quase só falas de 0,3–0,8 s ("Hi Kelly", "It's
    /// Elizabeth"), aceleradas no teto e passando do fim da boca em 0,1 a 0,7 s. Efeito: não medido.
    /// </summary>
    public double? FalaCurta { get; set; }

    /// <summary>
    /// Quanto a fala pode começar antes do original quando não cabe (segundos). 0: no Malcolm, com 0,2 s, 58 de 234 falas
    /// começavam antes da boca; sem antecipação, começo a menos de 0,1 s em 51% das falas (antes 45%), p90 0,22 s (antes
    /// 0,30 s), e o que não cabe é encurtado ou acelerado.
    /// </summary>
    public double Antecipacao { get; set; }

    /// <summary>Quanto uma fala pode invadir o início da seguinte (segundos). O atraso nunca passa disso nem se acumula.</summary>
    public double AtrasoMaximo { get; set; } = 0.5;

    /// <summary>
    /// Frase mais longa que isto (segundos) é dublada em partes, cortadas nas vírgulas e pausas do original, cada uma
    /// no seu tempo (a tradução é cortada nas mesmas partes pelo modelo). 0 não divide.
    /// </summary>
    public double DividirFrasesAcima { get; set; } = 6;

    /// <summary>
    /// Pausa da boca (segundos, achada na energia do áudio original) que divide a fala em partes, cada uma no seu tempo,
    /// mesmo em frase curta. 0 não divide. No Malcolm, 49 de 215 frases tinham pausa de 0,25 s ou mais.
    /// </summary>
    public double DividirNasPausas { get; set; } = 0.3;

    /// <summary>
    /// Põe o começo de cada fala onde a voz abre no áudio original (subida da energia, até 0,4 s do começo da 1ª
    /// palavra). A dublagem profissional do Malcolm começa 0,06 s depois dessa subida (50% a menos de 0,1 s) e 0,18 s
    /// depois do começo da 1ª palavra do Whisper (22%).
    /// </summary>
    public bool AjustarPelaVoz { get; set; } = true;

    /// <summary>
    /// Quanto a voz dublada começa depois de a voz original abrir (segundos): a dublagem profissional começa 0,06 s
    /// depois (mediana).
    /// </summary>
    public double AtrasoComeco { get; set; } = 0.05;

    /// <summary>
    /// Ajusta só o fim de cada fala pela energia da voz no áudio original (onde a boca fecha). Medido contra a própria
    /// energia (sem referência independente para o fim): no Malcolm, fim a menos de 0,1 s em 60% das falas com o ajuste
    /// e 43% sem ele.
    /// </summary>
    public bool AjustarFimPelaVoz { get; set; } = true;

    /// <summary>Tamanho buscado de cada parte de uma frase dividida (segundos).</summary>
    public double TamanhoParte { get; set; } = 3;

    /// <summary>Reescreve mais curta (pelo modelo) a tradução que não cabe com <see cref="AceleracaoMaxima"/>.</summary>
    public bool Encurtar { get; set; } = true;

    /// <summary>
    /// Reescreve mais longa (pelo modelo, com o mesmo sentido) a tradução que, mesmo com
    /// <see cref="DesaceleracaoMaxima"/>, termina antes de a boca fechar. No Malcolm (en → pt), 62 de 222 falas estavam
    /// assim, e 15 falas da legenda ficavam com menos de metade do tempo de boca coberto pela voz.
    /// </summary>
    public bool Alongar { get; set; } = true;

    /// <summary>
    /// Passa a tradução para o jeito falado da dublagem antes de gerar a voz ("Olá" → "Oi", "está" → "tá", "nós vamos" →
    /// "a gente vai"), por cena e mexendo o mínimo, pelo modelo do adaptador; a fala que mudar demais fica como estava. Só
    /// para português. No Malcolm a tradução tinha 42 marcas de escrita e 2 de fala; a dublagem profissional, 13 e 43.
    /// </summary>
    public bool Coloquial { get; set; } = true;

    /// <summary>
    /// Gênero da voz pela calibração do dublador (<c>homem_calibrado</c> do <c>/impressao</c>: regressão logística no
    /// embedding do modelo de idade e gênero, treinada nas 250 marcas do usuário sem o Malcolm E01) no lugar das chances
    /// cruas do modelo. Medido: 92,1% → 93,4% de acerto nos títulos de fora; Malcolm E01, 90,9% → 95,5%; o homem de 4:12
    /// passa de P(homem) 0,29 para 0,73. Ligado por padrão desde 2026-12-09 (pedido do usuário); serviço sem a calibração
    /// segue o modelo cru.
    /// </summary>
    public bool GeneroCalibrado { get; set; } = true;

    /// <summary>Quando manter o fundo, tirando a voz original pelo separador (Demucs).</summary>
    public ModoFundo Fundo { get; set; } = ModoFundo.Filmes;

    /// <summary>
    /// Volume do áudio original sob a dublagem quando o fundo não é separado (0 = só a dublagem). Acima de 0 a voz
    /// original fica audível por baixo.
    /// </summary>
    public double VolumeOriginal { get; set; }

    /// <summary>
    /// Abaixa um pouco o fundo enquanto a dublagem fala (compressor disparado pela voz dublada), como a mixagem da
    /// dublagem profissional, que abaixa o fundo 1,9 dB (mediana) nas falas do Malcolm. O compressor antigo (ratio 8)
    /// abaixava 10 a 24 dB e tirava a música das falas; o de agora (limiar 0,05, ratio 2) abaixa 1,6 dB (mediana) no
    /// fundo do Malcolm sob a voz da v14.
    /// </summary>
    public bool AbaixarFundoNaFala { get; set; } = true;

    /// <summary>
    /// Quanto o fundo separado abaixa durante cada palavra do original (dB; 0 desliga), para sumir o resto da voz original
    /// que o Demucs deixa (ver <see cref="LimpezaFundo"/>).
    /// </summary>
    public double ReduzirFundoNasPalavras { get; set; } = 20;

    /// <summary>Fundo separado abaixo disto (dBFS) vira silêncio: sobra só música e efeitos. Nulo desliga.</summary>
    public double? PisoFundo { get; set; } = -50;

    /// <summary>
    /// Com o fundo separado, fora das falas mantém o som original inteiro: grito, risada, canto e outros sons de voz que
    /// não têm tradução (o separador os tira junto da voz). Nas palavras, o fundo só abaixa
    /// (<see cref="ReduzirFundoNasPalavras"/>) onde é fraco perto da voz, quase só resto dela; onde há música, fica
    /// (<see cref="LimpezaFundo"/>). No Malcolm, a abertura (gritos, imitação de macaco) e o canto do tema ficavam mudos.
    /// </summary>
    public bool ManterSomSemFala { get; set; } = true;

    /// <summary>
    /// Com <see cref="ManterSomSemFala"/> e a legenda embutida (<c>OpcoesArquivo.UsarLegenda</c>), a frase dentro de
    /// legenda de canto (♪) não é dublada e fica a voz original, como na dublagem profissional. No Malcolm o Hal cantando
    /// era traduzido e o usuário ouviu que canto não deveria ser.
    /// </summary>
    public bool ManterCanto { get; set; } = true;

    /// <summary>
    /// Com <see cref="ManterSomSemFala"/> e o fundo separado, o murmúrio sem palavra do ator ("Hm?", "Huh?", "Mm-hmm.")
    /// não é dublado e fica o som dele: a voz gerada dizia "Uhã?" no lugar de "Hã?" (Superman, 3:55), e esses sons
    /// valem em qualquer língua.
    /// </summary>
    public bool ManterMurmurio { get; set; } = true;

    /// <summary>
    /// Com o fundo separado, põe a voz dublada no volume da voz original (a mistura menos o fundo, nas palavras), para a
    /// voz ficar acima do fundo como no original. No Malcolm a voz dublada saía 10 dB acima da original e 30 dB acima do
    /// fundo (original 15, dublagem profissional 17): "como se estivesse sendo gravado no microfone".
    /// </summary>
    public bool VolumeDaVozOriginal { get; set; } = true;

    /// <summary>
    /// Com <see cref="VolumeDaVozOriginal"/>, quanto a voz dublada fica acima do volume da voz original (dB). No volume da
    /// original (0), a voz do Malcolm ficou 9,4 dB mais baixa que antes e o usuário ouviu que ela "perdeu a emoção" que
    /// tinha; 4 é o meio-termo entre isso e a voz 10 dB acima que soava gravada no microfone.
    /// </summary>
    public double VolumeVozAcimaDaOriginal { get; set; } = 4;

    /// <summary>
    /// Com <see cref="VolumeDaVozOriginal"/>, acerta também o volume de cada cena (falas sem pausa de 3 s, cortando a cena
    /// de mais de 30 s na maior pausa): a voz dublada
    /// sobe ou desce o quanto a voz original da cena está acima ou abaixo do resto do filme (até ±6 dB). Na v27 do
    /// Malcolm a dublada ficava de 1,5 a 7 dB acima do ator conforme a cena, mais nas quietas e de perto (Kelly,
    /// videochamada): a voz "na frente", fora da cena. Efeito: não medido.
    /// </summary>
    public bool VolumePorCena { get; set; }

    /// <summary>
    /// Com o fundo separado e as vozes por personagem, acerta o volume de cada personagem pela voz original dele: a
    /// mediana de original − dublada nas falas dele menos a do filme, até ±6 dB, com 5 s de fala ou mais. Na v28c do
    /// Malcolm, o homem da videochamada seguia 7 dB acima do original e a família 8 dB abaixo, na mesma cena (falas
    /// alternadas sem pausa de 1 s), o que o <see cref="VolumePorCena"/> não separa. Efeito: não medido.
    /// </summary>
    public bool VolumePorPersonagem { get; set; }

    /// <summary>
    /// Com o fundo separado, põe a voz dublada numa sala curta (<see cref="Sala"/>): a voz gerada é seca e, no Malcolm,
    /// caía 5 a 6 dB mais rápido que a original depois do fim de cada fala ("como se estivesse sendo gravado no
    /// microfone").
    /// </summary>
    public bool SalaNaVoz { get; set; } = true;

    /// <summary>
    /// Com <see cref="SalaNaVoz"/>, tempo para a reverberação da sala cair 60 dB (segundos, de 0 a 0,6). No Malcolm
    /// (2:00–3:00 da v23) o usuário ainda ouviu "falando no microfone"; 0,40 com <see cref="NivelSala"/> −13 e
    /// <see cref="VolumeVozAcimaDaOriginal"/> 1 deixou a cauda e o volume da voz perto do original, em escuta.
    /// </summary>
    public double ReverberacaoSala { get; set; } = Sala.Reverberacao;

    /// <summary>Com <see cref="SalaNaVoz"/>, energia da reverberação em relação à voz direta (dB). Ver <see cref="ReverberacaoSala"/>.</summary>
    public double NivelSala { get; set; } = Sala.Nivel;

    /// <summary>Com <see cref="SalaNaVoz"/>, corte (Hz) do passa-baixas na cauda da sala: a cauda escura de uma sala de verdade.</summary>
    public double CorteCaudaSala { get; set; } = Sala.CorteCauda;

    /// <summary>
    /// Com <see cref="SalaNaVoz"/>, soma à sala as reflexões iniciais das paredes (<see cref="Sala.Reflexoes"/>: 7, 13, 21 e
    /// 34 ms, de −9 a −15 dB). Na bancada da v27 (com <see cref="NivelSala"/> −14, <see cref="CorteCaudaSala"/> 3000 e a
    /// voz 2 dB mais baixa) os começos de fala secos caíram de 44 para 21 por minuto, como na dublagem profissional. Em escuta.
    /// </summary>
    public bool ReflexoesSala { get; set; }

    /// <summary>
    /// Acerta o volume de cada fala dublada para seguir a intensidade da original (grito mais alto, sussurro mais baixo),
    /// em até ±<see cref="VariacaoIntensidade"/> dB da mediana.
    /// </summary>
    public bool SeguirIntensidade { get; set; } = true;

    /// <summary>Quanto o volume de uma fala pode se afastar da mediana das falas para seguir a original (dB).</summary>
    public double VariacaoIntensidade { get; set; } = 9;

    /// <summary>
    /// Fração da diferença de volume da fala original (para a mediana) que a dublada segue: 1 copia toda a variação, 0
    /// deixa todas iguais. A dublagem profissional do Malcolm segue a original com inclinação 0,40; a lib, copiando tudo,
    /// ficava em 0,85, e o usuário ouvia o volume cair quando a câmera mudava de personagem.
    /// </summary>
    public double ProporcaoIntensidade { get; set; } = 0.4;

    /// <summary>
    /// Emoção na voz: o modelo de texto (<c>OpcoesTraducao.ModeloDublagem</c>) etiqueta cada fala (raiva, tristeza,
    /// grito, sussurro...) pela tradução e pelo volume e tom da original, e a etiqueta vai na instrução do OmniVoice, que
    /// precisa do adaptador de emoção ligado no serviço (<c>DUBLADOR_LORA</c>, ver docs/dublagem.md). Desligado, toda fala
    /// sai com a instrução de sempre. Ligado por padrão desde 2026-12-02 (adaptador v7, escolha do usuário depois da escuta:
    /// entonação da Lois melhor); em 2026-11-28, com o v1, as vozes com emoção soaram estranhas e ficava desligado. Desde
    /// 2026-12-10 o adaptador segue a curva do ator (ver <see cref="CurvaAtor"/>); o padrão é o v22 desde 2026-12-15.
    /// </summary>
    public bool Emocao { get; set; } = true;

    /// <summary>
    /// Com <see cref="Emocao"/>, a entrega da etiqueta (grito, sussurro ou normal) vem da voz do ator no áudio original, e
    /// não do modelo de texto: sussurro se a voz tem pouco tom para o ar que leva, grito se está mais alta e mais aguda que o normal do
    /// personagem. O tipo de emoção continua o do modelo de texto. Em teste: o adaptador v17
    /// quase não muda a voz com essa parte da etiqueta (docs/modelos.md).
    /// </summary>
    public bool EntregaDoAtor { get; set; }

    /// <summary>
    /// Com <see cref="Emocao"/>, a fala que o ator sussurra no áudio original (pouco tom para o ar que a voz leva) sai
    /// sussurrada: a referência dela é a amostra do próprio personagem com a vibração trocada por ar, seguida da mesma frase
    /// sussurrada no timbre dela (pede o conversor de timbre do dublador). Entre as sementes fica a que menos vibra; se
    /// nenhuma sussurra, tenta com uma referência de mais ar. As outras falas não mudam.
    /// </summary>
    public bool SussurroDoAtor { get; set; }

    /// <summary>
    /// Manda ao dublador a curva do ator original em cada fala clonada: tom acima do normal do personagem e volume
    /// relativo à média da fala, por quadro de 40 ms, e as pausas do ator levadas para o texto traduzido. Só o adaptador
    /// treinado com a curva do ator em inglês a usa (v22, padrão; antes o v17, de 2026-12-10: escolhido em 6 de 15 falas na escuta
    /// contra 1 do v7, melhor em ritmo/pausa e ênfase); com um adaptador sem curva (v7), desligue, senão ele liga em toda
    /// fala clonada.
    /// </summary>
    public bool CurvaAtor { get; set; } = true;

    /// <summary>
    /// Com <see cref="CurvaAtor"/>, manda também a qualidade da voz do ator em cada quadro (esforço, harmônico/ruído e
    /// tremor, relativos ao normal do personagem): choro, rouquidão, voz tensa. Só o adaptador v18, treinado com ela, a usa;
    /// o v17 e o v22 foram treinados sem e recebem colunas que nunca viu. Desligada por padrão até o v18 ser escolhido na escuta.
    /// </summary>
    public bool QualidadeAtor { get; set; }

    /// <summary>
    /// Com <see cref="CurvaAtor"/>, manda também o nível da fala do ator: quanto ela está mais forte ou mais calma que o
    /// normal do personagem. Só o adaptador v22, treinado com falas no volume certo, a usa; o v17 a ignora.
    /// Ligada por padrão com o v22 (2026-12-15): nota de emoção 0,23 → 0,33 em 203 falas, com furos e sincronia iguais.
    /// </summary>
    public bool NivelAtor { get; set; } = true;

    /// <summary>
    /// Com voz por personagem, cria a voz de cada um no tom da voz original dele: a amostra é gerada com o nível de tom do
    /// OmniVoice ("very low pitch" a "very high pitch") que mais se aproxima do tom mediano do ator, conferido na própria
    /// amostra. Sem processar o áudio depois (o deslocamento fala a fala, <see cref="SeguirTom"/>, soou artificial).
    /// </summary>
    public bool TomDoOriginal { get; set; } = true;

    /// <summary>
    /// Desloca o tom de cada fala dublada para seguir a entonação da original (<see cref="Entonacao"/>): o tom da fala
    /// em relação ao normal do personagem vira <see cref="ProporcaoTom"/> do tom da original em relação ao normal dele.
    /// Precisa do filtro <c>rubberband</c> do ffmpeg (as builds completas têm); sem ele, a lib segue sem mexer no tom.
    /// Desligado por padrão: no Malcolm a correlação do tom com o original foi de −0,05 a 0,63, mas o usuário ouviu a voz
    /// "mudando para agudo, grave e desacelerando um pouco" de uma fala para outra.
    /// </summary>
    public bool SeguirTom { get; set; }

    /// <summary>
    /// Fração do tom relativo da fala original que a dublada segue. A dublagem profissional do Malcolm segue a original
    /// com inclinação 0,62 (correlação 0,72).
    /// </summary>
    public double ProporcaoTom { get; set; } = 0.6;

    /// <summary>Maior deslocamento de tom de uma fala (semitons).</summary>
    public double DeslocamentoTomMaximo { get; set; } = 4;

    /// <summary>
    /// Iguala o timbre da voz dublada ao da voz original nas faixas com canal central (filmes): equalização por bandas até
    /// 3 kHz, de até ±6 dB (ver <see cref="Timbre"/>). A voz gerada tinha grave de mais e presença de menos ("parece
    /// falando no microfone").
    /// </summary>
    public bool IgualarTimbre { get; set; } = true;

    /// <summary>
    /// Com o fundo separado e as vozes por personagem, equaliza cada personagem pelo que a voz original dele difere do
    /// filme a mais que a dublada (até ±9 dB por banda, até 6 kHz, com 5 s de fala ou mais; ver <see cref="Timbre.PorPersonagem"/>),
    /// somado à equalização do filme (<see cref="IgualarTimbre"/>). Na v27 do Malcolm, a Kelly dublada tinha 10 a 12 dB a menos de grave que a atriz e o
    /// Hal 5 dB a menos de agudo, diferenças que a equalização única do filme não alcança. Na v28b o grave da Kelly
    /// passou a faltar 4 a 8 dB (antes 10 a 12) e o resíduo médio entre personagens caiu de 2,8 para 2,5 dB; o agudo do Hal
    /// quase não mudou. Personagem que fala por um aparelho (detectado pelo estimador de acústica do serviço) leva o filtro do
    /// aparelho no lugar desta equalização.
    /// Efeito na escuta: não medido.
    /// </summary>
    public bool TimbrePorPersonagem { get; set; }

    /// <summary>
    /// Quantas vezes gerar cada fala clonada (sementes 0, 1, ...), ficando com a de timbre mais perto da amostra do
    /// personagem (impressão ECAPA do serviço). O usuário ouviu o timbre do mesmo personagem mudar entre as falas. Na
    /// bancada (19 falas do Malcolm, 2026-11-29), a semelhança média entre falas da mesma voz foi 0,58 com 1 e 0,62 com 4
    /// (sem o sotaque na instrução); a geração da voz fica ~4× mais lenta. 1 = uma só, como antes. Sem o serviço de
    /// impressão, gera uma só.
    /// </summary>
    public int SementesPorFala { get; set; } = 4;

    /// <summary>
    /// Com <see cref="SementesPorFala"/> acima de 1, a voz que acaba de golpe (queda final menor que 40 ms) cede o lugar à
    /// semente de timbre mais perto entre as que acabam macio, se ela perde no máximo <see cref="MargemFimSeco"/> de
    /// semelhança. Só escolhe entre as vozes já geradas. Simulado nas falas do Derry guardadas (308 grupos de 4 sementes):
    /// vozes secas de 37% para 16%, com a semelhança média 0,007 menor. Em teste: efeito na escuta não medido.
    /// </summary>
    public bool EvitarFimSeco { get; set; }

    /// <summary>Com <see cref="EvitarFimSeco"/>, quanta semelhança de timbre (ECAPA) vale trocar por um fim macio.</summary>
    public double MargemFimSeco { get; set; } = 0.08;

    /// <summary>
    /// Com <see cref="SementesPorFala"/> acima de 1, a escolha da semente pesa também a melodia: fica a fala de faixa de tom
    /// mais perto da fala do ator (modo de uma voz por personagem), descontando <see cref="EscalaMelodia"/> semitons de
    /// diferença por ponto de timbre. Na v23 a faixa de tom da lib foi 5,9 st, a do ator 8,2 e a da profissional 9,7, com
    /// falas quase planas (2:01 com 3,6 st, ator 10,1); o usuário ouve a fala "não natural". Efeito: não medido.
    /// </summary>
    public bool MelodiaDoAtor { get; set; }

    /// <summary>Com <see cref="MelodiaDoAtor"/>, quantos semitons de diferença de faixa de tom valem 1 de semelhança de timbre.</summary>
    public double EscalaMelodia { get; set; } = 30;

    /// <summary>
    /// Com voz por personagem, põe na instrução a faixa de idade do ator ("young adult", "middle-aged", "elderly"),
    /// pela idade mediana que o modelo de idade e gênero do serviço estima nas falas dele. Sem ela, a voz criada só pelo
    /// gênero saiu jovem para o Hal (ator estimado em 62 anos) e velha para a estagiária (24) na v22 do Malcolm
    /// (escuta do usuário, 2026-11-29). Medido depois (4 sementes, idade estimada da amostra): "male" 29 anos, "young
    /// adult" 31, "middle-aged" 37, "elderly" 38; "female" 32/30/32/32; o tom não muda. Na v23 a idade dublada não seguiu a
    /// do ator: o efeito vem de <see cref="AmostrasPorTimbre"/>, que escolhe a amostra pela idade medida.
    /// </summary>
    public bool IdadeNaVoz { get; set; } = true;

    /// <summary>
    /// Com voz por personagem, quantas amostras gerar para cada um na instrução escolhida (gênero, idade, tom), com
    /// sementes diferentes, ficando com a de timbre (impressão ECAPA) mais perto da voz original do ator, sem trocar o
    /// gênero nem se afastar mais do tom dele; com a idade estimada pelo serviço, conta primeiro a idade mais perto da do
    /// ator (a faixa de idade na instrução quase não muda a voz). Pedido do usuário (2026-11-29): regular o timbre até se
    /// aproximar do original sem copiar a voz. Bancada (2026-11-29, 6 personagens do Malcolm): a idade da amostra muda
    /// (Lois 30 → 38 anos), mas não passa para as falas clonadas (ficam em 27–42 anos; o Hal, de 63, em 29), a "mesma voz"
    /// cai 0,02 a 0,06 e o tom se afasta até 0,9 st; por isso o padrão é 1 (só pelo tom).
    /// </summary>
    public int AmostrasPorTimbre { get; set; } = 1;

    /// <summary>
    /// Com voz por personagem, aproxima a voz brasileira do timbre do ator original pelo conversor de timbre do serviço
    /// (<c>POST /timbre</c>, OpenVoice V2, MIT), usando como referência um trecho da voz original dele (3 a 10 s), sem
    /// clonar o ator. Pedido do usuário (2026-11-29): "regular o timbre até se aproximar do original". Desligada até a
    /// escuta dele; sem o conversor no serviço, a dublagem falha com o motivo.
    /// </summary>
    public ModoConversaoTimbre ConverterTimbre { get; set; } = ModoConversaoTimbre.Desligada;

    /// <summary>Quanto o conversor muda o timbre (o <c>tau</c> do OpenVoice; a bancada usou 0,3; menor muda menos).</summary>
    public double ForcaTimbre { get; set; } = 0.3;

    /// <summary>
    /// Põe "portuguese accent" na instrução das vozes da dublagem para português. Na documentação do OmniVoice os sotaques
    /// valem para texto em inglês, e o usuário ouviu o sotaque oscilar. Na bancada (2026-11-29), sem ele a semelhança
    /// entre falas da mesma voz subiu de 0,54 para 0,58 e o timbre perto da amostra de 0,67 para 0,68. Com
    /// <see cref="Emocao"/> ligada, o sotaque continua (o adaptador foi treinado com ele).
    /// </summary>
    public bool SotaqueNaInstrucao { get; set; }

    /// <summary>
    /// Maior pausa que a voz gerada pode fazer no meio de uma fala (segundos; 0 = não mexe). A fala já é dividida onde a
    /// boca original para (<see cref="DividirNasPausas"/>); pausa maior que esta, que o gerador faz depois de ponto ou
    /// vírgula, deixava a boca mexendo sem som.
    /// </summary>
    public double PausaMaxima { get; set; } = 0.15;

    /// <summary>Pasta do cache das vozes geradas; nula = pasta temporária do sistema.</summary>
    public string? PastaCache { get; set; }

    /// <summary>Avaliação automática da dublagem por medidas locais do áudio (<see cref="OpcoesAvaliacaoDublagem"/>).</summary>
    public OpcoesAvaliacaoDublagem Avaliacao { get; set; } = new();
}

/// <summary>
/// Avaliação automática da qualidade da dublagem (docs/dublagem.md, "Avaliação automática"): depois de cada geração, a lib
/// mede cada fala dublada no próprio áudio, localmente (naturalidade pelo UTMOS, entonação, intensidade, ritmo e pausas
/// comparados com o ator, timbre e gênero da voz, e se a voz diz o texto com o sentido do original), dá notas de 0 a 10
/// e aponta os problemas graves (<see cref="CriterioAvaliacao"/>). Libera pelos defeitos medidos (escolha do usuário
/// depois da calibração, 2026-11-29): com problema grave, dubla de novo as falas reprovadas e reavalia, até
/// <see cref="Tentativas"/>. As notas, inclusive a naturalidade do UTMOS, ficam só como informação. A emoção só tem nota
/// com um modelo validado (<see cref="Core.Contratos.IAvaliadorEmocao"/>, nenhum por padrão): sem ele, a dublagem que
/// passa é "liberada pelos defeitos medidos", nunca aprovada por completo.
/// Dublagem que não passa (ou não é avaliada) fica com ".revisar" no nome e nunca no nome pedido.
/// </summary>
public sealed class OpcoesAvaliacaoDublagem
{
    /// <summary>
    /// Liga a avaliação. Desligada, a dublagem é gravada sem notas e também vai para o nome com ".revisar" (nada é liberado
    /// sem avaliação).
    /// </summary>
    public bool Ligada { get; set; } = true;

    /// <summary>Tentativas automáticas, contando a primeira dublagem (o pedido do usuário: no máximo 3).</summary>
    public int Tentativas { get; set; } = 3;

    /// <summary>
    /// Nota mínima (0 a 10) de emoção para a aprovação completa, quando um modelo de emoção validado está registrado (na
    /// média e em cada fala). As outras notas não reprovam.
    /// </summary>
    public double NotaMinima { get; set; } = 8;

    /// <summary>Endereço do medidor (contêiner <c>avaliador</c>, docker/avaliador: UTMOS e medidas do sinal).</summary>
    public Uri AvaliadorUrl { get; set; } = new("http://localhost:8005");

    /// <summary>Contêiner que a lib liga ao avaliar e desliga depois de ocioso.</summary>
    public string ConteinerAvaliador { get; set; } = "avaliador";

    /// <summary>Tempo limite de um pedido ao medidor (o 1º inclui carregar o UTMOS).</summary>
    public TimeSpan Timeout { get; set; } = TimeSpan.FromMinutes(2);

    /// <summary>Segundos de áudio antes e depois de cada fala no trecho medido (o ataque e a cauda da voz).</summary>
    public double Margem { get; set; } = 0.15;
}
