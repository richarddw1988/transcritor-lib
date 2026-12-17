# Dublagem

Estado: **implementada** (projeto aprovado pelo usuário em 2026-11-26): `src/Transcritor.Dublagem`, comando `dublar`
(manual 4.10), serviço `dublador`. Números e o que ainda não foi medido: [modelos.md](modelos.md#dublagem).

## O que deu errado na tentativa fora da lib (`dublar.py`, curso de 6 h)

Medido em 2026-11-26 em `falas.json` (4.580 falas) e nas vozes geradas:

| Problema | Causa medida |
|---|---|
| Atraso de até 25 s (5:24, 5:30, 0:29, 5:57) | 5 falas em loop: o Whisper (transcrição direta, sem o reparo de trechos da lib) repetiu texto — 899 caracteres em 2,1 s — e a tradução repetiu a frase até 5 vezes (29,8 s de voz para 4,8 s). Não foi a voz lenta. |
| Tradução resumida e com sentido trocado | Pedido de "no máximo o tamanho do inglês": o português ficou com 66% do tamanho do inglês (mediana). Só 49 de 4.580 falas (1%) passaram do tempo até a fala seguinte, ou seja, havia folga. |
| Frase cortada ("…mas é…" / "Especificamente…") | O script cortava a fala no meio da frase e traduzia cada pedaço sozinho. |
| Voz fora da máquina | edge-tts (Microsoft, online). |

A transcrição da lib nos mesmos 10 min iniciais (`--vocabulario` com os termos do curso) não teve loops, mas ainda
corta a frase de 1:22 em duas (o Whisper pôs ponto depois de "adopt") e a tradução da primeira metade repetiu o
conteúdo da segunda. A revisão da tradução (abaixo) precisa pegar isso.

## Voz: OmniVoice (k2-fsa), fine-tune pt-BR

- Escolhido pelo usuário por escuta (2026-11-26). Clonar o narrador inglês deixou sotaque americano; o padrão é a voz
  criada pela instrução `male, portuguese accent`, sem referência (modo `Instrucao`), que ficou igual nas 11 falas do
  1º minuto.
- Timbre igual entre falas (2026-11-29): o usuário ouviu o timbre e o sotaque do mesmo personagem variarem. Medido na
  bancada (`scripts/treino/emocao/bancada.py`, 19 falas do Malcolm, semelhança ECAPA média entre falas da mesma voz):
  0,54 com `portuguese accent` e 1 geração, 0,58 sem o sotaque, 0,62 sem o sotaque e a melhor de 4 sementes (a mais
  parecida com a amostra do personagem). Padrão desde então: sem sotaque na instrução para português
  (`SotaqueNaInstrucao`) e 4 sementes por fala (`SementesPorFala`); a voz leva ~4× mais tempo para ser gerada.
- Único candidato pesquisado com **duração alvo em segundos** (`duration`) e clonagem com 3–10 s de referência.
- Pesos: `k2-fsa/OmniVoice` (3,27 GB, CC-BY-NC) + `edwixx/omnivoice-brpt-v15` (2,46 GB). Uso pessoal.
- Contêiner `dublador` (porta 8003, `docker/dublador`), sobre a imagem do separador (reaproveita torch 2.5.1/CUDA 12.4).
- Primeiras medições (curso, voz clonada de 6,6 s do narrador, RTX 3060): ver `docs/modelos.md`.

## Fluxo

```
mídia ─► JSON da lib (transcrição reparada + tradução)          (já existe: TranscritorArquivo)
      ─► roteiro de dublagem: tradução com orçamento de tempo     (novo)
      ─► revisão: sentido, cortes, repetições                       (novo)
      ─► voz de cada frase no tempo da original (OmniVoice)         (novo)
      ─► fundo sem a voz original (Demucs: música + efeitos)        (separador: novo endpoint)
      ─► trilha dublada + mixagem + MP4 com a faixa nova            (novo, ffmpeg)
      ─► avaliação por medidas locais do áudio (UTMOS, tom, ritmo, timbre, transcrição); reprovada, corrige e dubla
         de novo (até 3×), e só a liberada fica no nome pedido      (DubladorAvaliado, serviço avaliador)
```

### 1. Roteiro com orçamento de tempo (em vez de resumir às cegas)

Para cada frase: tempo disponível = do início dela até o início da próxima (menos 0,1 s), limitado ao fim dela + folga.
Com a velocidade medida da voz clonada (caracteres por segundo), a lib calcula quantos caracteres cabem e:

1. se a tradução completa cabe com aceleração até `AceleracaoMaxima` (proposta: 1,15×, a medir), usa a completa;
2. senão, pede ao modelo uma versão **para dublagem** com o orçamento de caracteres, mantendo todo o sentido técnico
   (corta muletas — "so", "okay", "you know" — e repetições, nunca termos técnicos);
3. confere a versão curta contra o original (passo 2); se perder sentido, fica com a completa e o tempo é resolvido
   no encaixe.

### 2. Revisão da tradução

Barata, sem modelo: razão de tamanho fora de 0,5–2,0, n-gramas repetidos (loop), texto da frase seguinte copiado.
Com modelo (opcional, a medir custo e acerto): "a tradução diz o mesmo que o original?" — sim/não + motivo.
As falhas são traduzidas de novo, sem as frases vizinhas como contexto.

Pergunta sem "?": o Whisper às vezes termina uma pergunta com ponto (Malcolm 0:21, "You've been stealing money from
the church."; o ator sobe 6 semitons no fim) e a dublagem saía afirmação. Com legenda embutida no idioma falado, a
frase que termina como uma frase da legenda com "?" vira pergunta antes de traduzir (`Dublador.PerguntasPelaLegenda`;
nos 10 min de teste só essa muda). Sem legenda fica como antes: o detector pelo áudio ainda não serve
(docs/treino.md, "Pergunta pelo áudio").

### 3. Encaixe no tempo sem acumular atraso

- A voz é gerada com `duration` = tempo da fala natural ÷ aceleração necessária (nunca acima de `AceleracaoMaxima`).
- Pode começar até 0,2 s antes e invadir a pausa seguinte; o atraso de uma frase **nunca passa** para as seguintes:
  se ainda não couber, a frase seguinte começa no seu horário e a anterior é acelerada até o limite duro
  (`AceleracaoLimite`, proposta 1,3×) e, por último, cortada no fim com fade (registrado no relatório).
- Fala que caberia acelerando, mas passaria de `SilabasPorSegundoMaximas` (8 sílabas/s, o limite do juiz da voz) depois
  do encaixe, também é encurtada (2026-12-10): o atropelo era a 1ª causa de reprovação do v17 nas 93 falas novas do
  Thunderbolts. Nas falas atropeladas, o texto curto levou as vozes aprovadas de 5/30 para 22/30
  (`dados/testes/traducao-janela/encurtar_medida.py`; 4 das 15 curtas caíram na conferência de sentido e ficaram inteiras).
  Com a **tradução da própria lib** (dublagem de verdade, sem fundo, julgada fala a fala pela barreira;
  `dados/testes/traducao-janela/lib/`): no trecho de 90 s do Malcolm, atropeladas 4 → 1, encurtadas 1 → 4, aprovadas
  6 → 7 de 15; nas 15 falas atropeladas do Thunderbolts (recortes juntados, 36 falas para a lib), atropeladas só 6 → 5 e
  aprovadas 17 → 18: a lib pediu mais curtas, mas 3 de 5 caíram nas regras (a curta abaixo de `CurtaMinima`, 60% do
  tamanho pedido: "Portanto, você pode fazer alguma coisa a respeito agora." → "Então, pode agir agora.") e 2 no sentido.
  O caso "right there" (th_2494) não chegou a ser medido: juntado aos vizinhos no recorte, a frase sumiu da tradução
  ("…you almost killed all of us right there…" → "Tudo bem, então, cada um por si mesmo, é isso mesmo.").
  A contagem "(67 characters)" que o modelo às vezes põe no fim da curta agora é tirada como a "(71)".
  Isolada (sem grudar nas vizinhas), a th_2494 sai "You almost killed all of us right there." → "Você quase matou a gente
  ali." (ênfase no fim, como o ator). Com `CurtaComMinimo` (a nova tentativa diz o mínimo de caracteres), as mesmas
  falas do Thunderbolts: aprovadas 18 → 19, atropeladas 5 → 4, encurtadas 2 → 4; Malcolm 90 s igual (adotado).
- Omissão na tradução (2026-12-10, `dados/testes/omissao/`): régua independente (qwen3:14b: falta conteúdo?, depois
  "perda de informação" × redação) em pares inglês × português. Tradução do Mortal Kombat 2 inteiro (`--idioma en`,
  750 frases): 32 marcadas como perda (4%); texto final das dublagens de 10 min do Malcolm e do Superman (310 falas):
  29 (9%). Lendo amostras, a régua exagera: a maior parte é redação ou erro de tradução ("Are they magic fighting
  pills?" → "pílulas para lutar contra magia"), e perda de informação de verdade fica em poucas por cento. A
  conferência de sentido pega 10 de 32 e 8 de 29; perguntando também "deixou informação de fora?", 10 e 9, com 6+1
  alarmes falsos em vez de 5+1 — não adotado. (A medida da tradução do Malcolm E01 foi descartada: sem `--idioma`, a
  lib transcreveu a primeira faixa, a dublagem em português.) O "right there" que sumiu na th_2494 vinha do arquivo
  de teste (recortes juntados), não da tradução da fala isolada.
- Relatório por frase: aceleração, atraso, corte — para achar os pontos ruins sem ouvir 6 h.

### 4. Voz

- Padrão: voz criada pelo modelo pela instrução (`InstrucaoVoz`), sem clonar ninguém.
- Opcionais: clonar um trecho do próprio áudio (`--voz-original`), um WAV dado (`--voz`) ou cada fala do próprio trecho
  original (`--voz-por-frase`, filmes com vários falantes) — todos levam o sotaque do original.
- Nunca clonar a voz do usuário (pedido dele).

### 4b. Frases longas em partes

Frase com mais de 6 s é dublada em partes de ~3 s, cortadas nas vírgulas, fins de oração e pausas de 0,3 s+ do
original (nenhuma parte com menos de 1,5 s); a tradução é cortada na pontuação que corresponde à do original, se houver
uma perto do mesmo ponto da frase; senão o `gemma3:12b` a corta nos mesmos pontos, e a divisão só vale se
usar as mesmas palavras, na mesma ordem.

### 5. Fundo e mixagem

O separador ganhou `POST /fundo` (tudo menos a voz, 44,1 kHz estéreo), chamado em partes de 10 min e emendado pelo
ffmpeg (6 h em estéreo passam de 3,8 GB, não cabem num array). Trilha final = fundo + voz dublada.
Sem separador (opção desligada): voz dublada sobre o original abaixado (`VolumeOriginal`).

## API e Cli

`IDublador.DublarAsync(PedidoDublagem)` → `ResultadoDublagem` (mídia, relatório `.dublagem.json` e as falas, cada uma
com aceleração, atraso, parte, se foi encurtada, cortada ou revisada): manual 5.7. Comando `transcritor dublar` e
opções: manual 4.10; configuração `Transcritor:Dublagem`: manual 6.

## Também: português → inglês

Mesmo fluxo com `--para en`. Medição com os episódios DUAL (`dados/videos`, faixas PT-BR e EN): a faixa em inglês é
a referência profissional de tempo e texto.

## Emoção na voz (adaptador LoRA, experimental)

O OmniVoice só aceita na instrução gênero, idade, tom, sussurro e sotaque; a emoção vinha só da amostra clonada, e a
amostra de cada personagem é neutra. Escuta do usuário (2026-11-26): "as vozes não têm expressão, parece que só estão
falando". Regra do projeto: treinar um modelo que já usamos antes de baixar outro, e caber nos 12 GB da GPU.

- **Modelo:** o próprio OmniVoice pt-BR com um adaptador LoRA (`docker/dublador/lora.py`, sem `peft`) treinado pelo
  código do pacote (`omnivoice.training`) para seguir uma etiqueta no fim da instrução: `portuguese accent, angry,
  shouting`. Etiquetas: emoção (neutral, happy, sad, angry, scared, surprised) e entrega (normal, shouting, whisper).
- **Dados:** a faixa da dublagem brasileira dos títulos DUAL de `dados/videos`, sem a mídia de teste (Malcolm S01E01),
  transcrita pela lib, voz separada do canal central e recortada por frase. Ficam locais (`dados/treinos/omnivoice/base-v1-v4`).
  Nunca `dados/gravacoes` (voz do usuário).
- **Etiquetas:** `gemma3:12b` com o texto, 3 falas vizinhas de cada lado e o volume e o tom medidos como a lib mede
  (canal central a 8 kHz), relativos ao normal da voz; grito e sussurro só ficam se a medida confirmar
  (`EmocaoFalas.ConferirEntrega`, as mesmas réguas no treino).
- **Treino:** cada amostra imita o pedido da dublagem (referência neutra de outra fala da mesma voz → fala com emoção,
  perda só no alvo). 2.305 pares, 17,5 min, pico de 3,27 GB de VRAM.
- **Na dublagem** (`OpcoesDublagem.Emocao`, `dublar --emocao`): depois de separar os personagens, o `gemma3:12b`
  etiqueta as falas (volume e tom relativos ao personagem) e a etiqueta vai na instrução da fala; o serviço liga o
  adaptador só nas falas com etiqueta (`DUBLADOR_LORA_MODO=emocao`), as neutras saem iguais. Sem o adaptador no
  serviço, as etiquetas saem da instrução.
- **Medido** (Malcolm, 10 min): tom da fala x original r 0,63 → 0,67, erro de palavras da voz 5,1% → 4,5%, mesma voz
  entre falas do personagem igual (0,390 → 0,385). Escuta dos trechos com e sem emoção (2026-11-28):
  "as vozes ficaram estranhas"; a dublagem sem emoção da rodada seguinte (v15: música mantida, Kelly numa voz só, voz menos lenta) soou melhor. Fica desligado por padrão (`--emocao` liga). Números completos em
  [modelos.md](modelos.md#dublagem) ("Emoção na voz").
- Alternativa avaliada e deixada de lado: Chatterbox multilingual (MIT, pt-BR; treino LoRA pede 16 GB segundo a
  comunidade, não medido) e IndexTTS2 (separa emoção da voz, mas não fala português).
- **2ª rodada (rótulo pelo áudio, 2026-11-28):** etiquetas do treino pelo emotion2vec+ na voz da dublagem profissional
  (não pelo texto), até 500 pares por classe, 1.000 passos e, na v3, 10% de amostras sem condição para o ramo sem
  condição do CFG do OmniVoice (o adaptador ficava ligado nele sem treino). Sobre a v21: tom x original r 0,06 → 0,10,
  volume 0,31 → 0,37, timbre igual. Escuta fala a fala e 3 min: "nenhum convence"; v2 e v3 apagados. Números em [modelos.md](modelos.md#dublagem)
  ("Emoção na voz, 2ª rodada").
- **3ª rodada (fim em silêncio, 2026-11-28):** os cortes no fim das frases vinham dos recortes do treino, que
  terminavam com a voz ainda soando (−12 dB nos últimos 40 ms). O recorte agora vai até o primeiro silêncio e só esses
  servem de alvo; com mais dois títulos (IT: Welcome to Derry, O Sorveteiro), o v4 termina as falas a −41 dB (v3:
  −17 dB; sem adaptador: −42 dB). Não mostra mais emoção que o v3 nas réguas. Escuta: "cortes sumiram"; a emoção
  "ainda não convence", "mas melhorou um pouco". É o adaptador do serviço (o v1 foi apagado); a opção continua
  experimental e desligada.
- O que sobra (1ª rodada): "surprised" sai demais nas etiquetas (~1 em 4 parece neutra); "scared" tem poucos exemplos (29 pares).
  Antes de tentar de novo, descobrir o que soa estranho
  (ouvir as falas com etiqueta uma a uma contra as neutras) em cima da dublagem atual.

## Avaliação automática (medidas locais do áudio)

Pedido do usuário (2026-11-29): nenhuma dublagem é liberada sem passar por uma avaliação que **analisa o áudio**, não só
o texto. O primeiro juiz, um modelo que ouve (Qwen2.5-Omni 7B), foi reprovado na calibração (docs/modelos.md): dava a
mesma nota a tudo. No lugar dele, a escolha do usuário foi medir localmente, sem API paga e sem mandar áudio para fora,
e separar a aprovação acústica da emocional. O `IDublador` registrado é o `DubladorAvaliado`, que envolve o `Dublador`:

1. Dubla numa pasta de tentativas ao lado da saída (nunca no nome pedido), guardando também a trilha só com a voz
   (`PedidoDublagem.GuardarVoz`).
2. `AvaliacaoDublagem` separa a voz do ator da música (separador, em cache) e recorta cada fala nas duas vozes. Depois
   mede, uma etapa por vez para os modelos não disputarem a GPU:
   - naturalidade (UTMOS22 strong) e, no sinal, faixa de tom, faixa de intensidade e pausas da dublada e do ator
     (`IMedidorVoz`, serviço `avaliador`);
   - gênero e timbre da voz (`IImpressaoVoz`, o ECAPA e o modelo de gênero do `dublador`);
   - o que a voz diz (`IMotorTranscricao`, o Whisper do Speaches) contra o texto que ela devia dizer (chrF);
   - se o texto dublado tem o sentido do original (`IAdaptadorDublagem.ConferirSentidoAsync`, o gemma3:12b, só texto; não passa por ela o texto da legenda em português, que traduz a cena e não a fala solta);
   - a emoção, só com um `IAvaliadorEmocao` validado. A lib não traz nenhum.
   Cada medida fica em cache pelo áudio e pelo texto.
3. `CriterioAvaliacao` transforma as medidas em notas de 0 a 10 (só informativas) e nos problemas graves: naturalidade, entonação e intensidade (comparadas com
   o ator, com folga para a diferença entre os idiomas: só perde nota a dublada que varia bem menos que ele), ritmo
   (sílabas por segundo, aceleração do encaixe, pausa sobrando), sem monotonia, fidelidade (com a palavra ouvida com a
   sílaba forte trocada como grave: a fala ganha outra semente na tentativa seguinte) e geral. Ênfase fica sem
   nota (não há medida validada). Variação de tom e de volume **não** vira nota de emoção.
4. Liberada pelos defeitos medidos (escolha do usuário depois da calibração: o UTMOS não acompanhou o ouvido dele):
   nenhuma fala com problema grave, a fidelidade conferida em todas e nenhuma sem medida. A mídia vai para o nome
   pedido, com `.dublagem.json` e `.avaliacao.json` ao lado; as notas ficam só como informação. Sem a emoção avaliada,
   a situação é `AprovadaAcustica`, nunca `Aprovada`. A aprovação completa exige também a emoção avaliada em todas as
   falas, com média ≥ 8.
5. Reprovada: `AvaliacaoDublagem.Correcoes` dá a cada fala reprovada outra semente da voz e, se o sentido não bate numa
   fala encurtada ou alongada, a tradução completa (`CorrecaoFala`, em `PedidoDublagem.Correcoes`). O `Dublador` aplica
   (`AplicarCorrecoes`) e dubla de novo, e as falas iguais vêm do cache. As correções que já deram certo ficam. A
   emoção pedida não muda: sem modelo validado, a avaliação não sabe qual emoção pôr.
6. Depois de 3 tentativas sem liberação (ou sem o medidor), a de menos falas graves vai para `<nome>.revisar.<ext>`
   com o motivo.

Problema grave: sentido trocado, voz que não diz o texto (chrF < 0,5), voz de mulher em fala de homem (ou o contrário),
timbre diferente das outras falas do personagem (fala de 1,8 s ou mais), fala cortada, ou acelerada 1,4× ou mais; a voz que fala palavras da
frase da amostra de referência que não estão no texto (o OmniVoice às vezes continua o texto da referência: "Os
materiais do curso, você vai…"; `VazamentoReferencia`) e a última palavra do texto que o Whisper não ouviu no fim
(`FimNaoOuvido`), desde 2026-12-07.

Liberada quer dizer "nenhum defeito medido", não "soa natural" (calibração em docs/modelos.md, "Avaliação automática
da dublagem").

## Próximo passo: quem fala pelo vídeo (proposta, não aprovada)

A impressão de voz (ECAPA) não decide quem fala em falas de menos de 1 s: no Malcolm, "Towel!" foi para um personagem
que junta a Kelly, o Hal e outra menina, e falas de outras pessoas foram para a Kelly (números em
[modelos.md](modelos.md), "Personagem e sentido pela cena"). A proposta é olhar o vídeo:

1. Rostos de cada quadro (YuNet, OpenCV, MIT, < 1 MB), em 720p a cada 2 ou 3 quadros, com rastreamento por sobreposição
   e corte de cena.
2. Qual rosto está falando em cada fala (Light-ASD, MIT, ~1 M de parâmetros, mAP 94,1; ou LR-ASD, 94,45, licença a
   conferir), pelo rosto recortado e o áudio.
3. Os rostos agrupados por identidade (ex.: facenet-pytorch, MIT) viram os personagens; a voz de cada um continua vindo
   da fala mais longa dele. Fala fora da tela ou de costas fica com a impressão de voz.

Antes de adotar: medir num teste isolado no Malcolm S01E01 (falas certas por personagem contra o vídeo, VRAM e tempo) e
registrar em modelos.md. Baixar os pesos precisa da aprovação do usuário. Treinar do zero não compensa; rótulos fracos
dos títulos DUAL (boca em sincronia com a voz) servem para ajustar o modelo depois.

## Fora do escopo

Player, escolha de faixa na tela, edição manual das falas (é do projeto de interface).
