# Especificação: modelos de IA usados e testados

Última atualização: 2026-12-19 (adaptador v24, falas calmas repetidas, não adotado: nota −0,008; v22 com o adaptador desligado: calmas não descem; adaptador v23, referência com o nível oposto ao do alvo, medido e não adotado: nota de emoção +0,047 sem margem, calmas não descem; hesitação do ator fora do lugar depois de artigo e preposição; tom do fim das perguntas medido; em 2026-12-18: encaixe usa o silêncio depois da fala antes de acelerar, palavra curta não é esticada, pausa do ator só na pontuação, versão curta não perde a preposição; em 2026-12-16: conferência da dublagem na versão 7: timbre só em fala de 1,8 s ou mais; versão 6, pelo som; adaptador v22, treinado com o alvo no volume certo, vira o padrão da voz da dublagem no lugar do v17, e a lib passa a mandar o nível da fala do ator (`NivelAtor`): nota de emoção 0,23 → 0,33; juiz de emoção validado em 2.046 falas de 13 títulos e com nota por palavra, pelo `faster-whisper-small` na CPU; adaptador v21, que recebe o nível da fala do ator, medido e não adotado; 3 títulos do treino com a voz em inglês desalinhada; Nemotron 3 Nano Omni da API da NVIDIA provado como juiz de áudio e não adotado; juiz de emoção passa a medir ativação e dominância com o WavLM do Odyssey 2024, MIT, no lugar do audeering msp-dim: ator × profissional 0,81 contra 0,73, notas ator 0,66, atual 0,22, v28e 0,18; adaptador v20, treinado com sussurro real, não adotado: 40/66 aprovadas contra 54/66 do v17; sussurro do ator medido na voz separada do fundo; juiz de emoção sem escuta contra a dublagem profissional, `juiz_emocao.py`: a lib segue a interpretação profissional com nota 0,15, 25% do que o ator original segue, e achata a ativação pela metade; bancadas que clonam a própria fala profissional não servem para medir emoção; tom do ator medido até 650 Hz, como no treino da curva; na bancada o v17 não sobe a voz com a curva corrigida; intenção: `gemma3-intencao-v2` em teste, MUStARD++ 0,865 contra 0,786; modelos da API da NVIDIA comparados como rotuladores; em 2026-12-13: fim seco da voz gerada: limite calibrado na dublagem profissional, `EvitarFimSeco` em teste; troca longa do Whisper corrigida pela legenda; sussurro com a voz do próprio personagem, `SussurroDoAtor`, em teste: referência com a interpretação sussurrada e detecção calibrada em legendas para surdos; trava de ideia perdida na fala encurtada e na reescrita, `RevisarNaturalidade` ligada por padrão; emoção lida do áudio do ator: a classe não é confiável, a intensidade e o sussurro sim; em 2026-12-12: naturalidade da tradução completa pelo gemma3:12b, por comparação em pares; fim das falas medido na dublagem profissional; em 2026-12-11: escolha da fala encurtada pela nota de contexto do gemma3:12b: na lib, desligada por padrão; ativação da voz pelo audeering msp-dim: a lib atual acompanha o ator com r 0,48, a v28e com 0,41 e a profissional com 0,82; modelos de áudio para ler a atuação, Qwen-Audio-3.1-Jev-Tiny e MOSS-Audio-4B-Instruct, medidos contra o emotion2vec+ e o gemma3-intencao: não adotados; **Hy-MT3 7B vira o tradutor das frases do arquivo e da dublagem**, no lugar do translategemma:12b: omissões 2/151, 5/163 e 6/145 contra 21, 15 e 16 em MK2, Malcolm e Thunderbolts, preferido às cegas nos três; Hy-MT3 7B medido na tradução do MK2 contra o translategemma:12b, 0,31 s/frase na GPU; Qwen4-35B-A3B em 4 e 3 bits medido em tradução, adaptação, intenção e código, não adotado na lib; conferência do idioma em 3 amostras com a marca da faixa; adaptador v17 vira o padrão da voz da dublagem, no lugar do v7, e a lib passa a mandar a curva do ator; Whisper LoRA não adotado). **Mantenha este arquivo em dia** sempre que um modelo, uma imagem, um padrão de
configuração ou uma medição mudar (ver [CLAUDE.md](../CLAUDE.md)). Índice dos treinos feitos aqui (dados, testes, pesos, cópias): [treino.md](treino.md).

Todos os modelos rodam **localmente**, em contêineres Docker, na GPU. Nenhum dado sai da máquina (também a avaliação da
dublagem: o usuário escolheu medidas locais, sem API paga e sem mandar áudio para fora, em 2026-11-29). Exceções, só em testes pedidos por ele:
legendas em inglês (2026-12-13) e trechos curtos de voz (2026-12-14) foram à API de teste da NVIDIA (seção dos testados).

## Modelos em uso (padrões)

| Função | Modelo | Serviço | Onde configurar | Tamanho | Desempenho medido (RTX 3060 12 GB) |
|---|---|---|---|---|---|
| Transcrição de arquivo (tempo por palavra) | `Systran/faster-whisper-large-v3` | Speaches | `Transcritor:Arquivo:ModeloTranscricao` | ~3 GB | audiolivro de 17 min (inglês): ~2 min 45 s de transcrição + ~15 s de reparo de 6 trechos; amostras em português sem erros relevantes; FLEURS `dev` (fala lida): WER 4,1% em português e 5,8% em inglês; fala espontânea: CORAA 19,2% (português), AMI 20,2% (reunião, inglês), boa parte por formas faladas ("pra", "wanna") e hesitações que o Whisper limpa. Na transcrição longa às vezes repete frase ou perde a pontuação — tratado pelo reparo de trechos (ver abaixo); filme de 2 h (inglês, contra a legenda SDH): 11,1% em pedaços de 30 s com lista de nomes e só o canal central do 5.1 (15,5% misturando os canais), 55% transcrevendo o arquivo inteiro de uma vez (loops e falas puladas; ver "Áudio longo em pedaços") |
| Transcrição em tempo real | `large-v3-turbo` (faster-whisper, política SimulStreaming) | WhisperLiveKit | `command` do serviço `whisperlivekit` no `docker-compose.yml` | ~1,6 GB | Confirmado ~3–3,5 s depois da fala; WER 25,5% (com `--idioma pt`) numa gravação difícil de 60 s; fica parado e a lib liga na 1ª sessão: ~33 s do `docker start` à primeira palavra (2026-11-25) |
| Tradução das frases do arquivo e da dublagem (desde 2026-12-11) | `hy-mt3:7b` (GGUF `tencent/Hy-MT3-7B-GGUF` Q4_K_M, Apache 2.0, criado no Ollama com o template do próprio arquivo) | Ollama | `Transcritor:Traducao:ModeloFrases` | 5,15 GB; 6,5 GB de VRAM carregado no Ollama | omissões 2/151 (MK2), 5/163 (Malcolm 10 min), 6/145 (Thunderbolts 10 min) contra 21, 15 e 16 do `translategemma:12b`; preferido às cegas nos três (68×46, 73×59, 64×48); 0,3 s/frase na GPU (llama.cpp), mediana 0,6–0,7 s/frase pelo Ollama. Pedido próprio (`Prompts.HyMt`). **Voltar:** `"ModeloFrases": "translategemma:12b"` |
| Tradução das frases no tempo real (e comando `traduzir`) | `translategemma:4b` | Ollama | `Transcritor:Traducao:ModeloFrasesTempoReal` | 3,3 GB | 0,5–2,5 s/frase com o modelo carregado |
| Tradução de palavra solta (no contexto da frase) | `gemma3:4b` | Ollama | `Transcritor:Traducao:ModeloPalavras` | 3,4 GB | ~2,5 s/palavra; resultado fica em cache |
| Correção de palavras ouvidas errado, **opcional, desligada por padrão desde 2026-11-24** (`--corrigir` no Cli liga) | `gemma3:12b` | Ollama | `Transcritor:Traducao:ModeloCorrecao` + `CorrigirTranscricao` | 8,2 GB | cada troca conferida pelo BERT e no áudio pelo Whisper; nas 49 frases do usuário WER 6,3% → 5,5% (5 certas, 0 erradas, com os homófonos e o gemma nos duvidosos); no audiolivro de 17 min só uma grafia trocada; no FLEURS, no CORAA e no AMI o WER não muda e custa de 9 a 33 s por frase (ver "4ª rodada") |
| Escolha de homófonos ("cela" ↔ "sela"), ligada mesmo sem a correção pelo modelo; os casos duvidosos para o BERT podem ir ao `gemma3:12b` (`ConfirmarHomofonoComModelo`, desligada por padrão desde 2026-11-24) | `google-bert/bert-base-cased` (inglês) e `neuralmind/bert-base-portuguese-cased` (BERTimbau base), em ONNX | ONNX Runtime na CPU, dentro da lib | `Transcritor:Traducao:PastaModelosHomofonos` + `CorrigirHomofonos` | ~0,5 GB cada em disco; ~0,65 GB de RAM por idioma carregado | fala do usuário: "cela" → "sela", WER 6,3% → 6,2% sozinha (6,0% → 5,8% com a correção); audiolivro de 17 min: 0 trocas indevidas, ~24 s (ver "Homófonos") |
| Análise de sentido (blocos e "o que quis dizer"), **opcional** | `gemma3:12b` | Ollama | `Transcritor:Traducao:ModeloAnalise` + `AnalisarSentido=true` | 8,2 GB | ~10–13 s/frase; 99% das palavras cobertas por blocos |
| Intenção de cada fala pelo texto (sincero, ironia, sarcasmo, deboche, provocação), **opcional, desligada por padrão** (comando `intencao` ou `IAnalisadorIntencao`) | `gemma3-intencao`: gemma3 12B com LoRA treinado aqui nas chances do Mistral 128B (`scripts/treino/gemma3`), GGUF Q4_K_M | Ollama | `Transcritor:Traducao:ModeloIntencao` + `AnalisarIntencao`, `CorteIntencao` (0,4) | 7,3 GB | ~0,97 s/frase pela lib (Malcolm E01–E04, 2.174 frases); AUC 0,93 nas 40 falas marcadas pelo usuário e 0,79 no MUStARD++ (Mistral 128B: 0,84 / 0,86) |
| Detecção de fala (VAD) | Silero VAD (embutido) | Speaches e WhisperLiveKit | — | — | ligado por padrão nos dois |
| Separação da voz (filmes: faixa 5.1/7.1) | Demucs `htdemucs_ft` | separador (imagem do projeto, `docker/separador`) | `Transcritor:Arquivo:SepararVoz` | ~320 MB; ~1,3 GB na GPU | filme de 2 h: erro 11,1% → 9,7–10,7%, nomes 86% → 88%; ~15 min a mais (1.367–1.425 s no total contra 520 s); com a 2ª passada nas lacunas, 9,5% e 91% (2.059 s) |

| Voz da dublagem (`dublar`) | OmniVoice + fine-tune pt-BR `edwixx/omnivoice-brpt-v15`, sem clonar ninguém: amostra gerada pela instrução `male` (sem sotaque para português desde 2026-11-29; `male, american accent` para inglês) e clonada em todas as falas, cada fala gerada com 4 sementes e escolhida pelo timbre mais perto da amostra | dublador (imagem do projeto, `docker/dublador`) | `Transcritor:Dublagem:Modelo`, `Voz`, `InstrucaoVoz` | 3,27 + 2,46 GB em disco; ~2,2 GB na GPU | escolhida por escuta (sem sotaque americano); 30 frases do curso: erro 3,5% no Whisper, 0,31 s de geração por segundo de fala; ver "Dublagem" |
| Avaliação automática da dublagem: mede cada fala dublada no próprio áudio, contra a voz do ator; só a dublagem sem defeito grave medido (sentido, texto, gênero, timbre, corte, velocidade) fica no nome pedido; o UTMOS só informa, e sem modelo de emoção validado ela é "aprovada na parte acústica" (`dublar`, `avaliar-dublagem`) | UTMOS22 strong (`tarepan/SpeechMOS` v1.2.0, MIT) para a naturalidade; tom (pYIN), intensidade e pausas medidos no sinal (librosa); gênero e timbre pelos modelos do dublador; o que a voz diz pelo Whisper do Speaches; sentido do texto pelo `gemma3:12b` | avaliador (imagem do projeto, `docker/avaliador`) + dublador, Speaches e Ollama | `Transcritor:Dublagem:Avaliacao` (`NotaMinima`, `Tentativas`); limites em `CriterioAvaliacao` | 411 MB de pesos do UTMOS; ~0,5 GB na GPU (medido, 2026-11-29) | **calibrado em 2026-11-29: o UTMOS não segue a escuta do usuário** (1 de 13 na comparação de vozes, Spearman −0,09) e nenhuma dublagem chega à nota 8; o sentido acha a fala trocada de 0:16. 3,3 s por fala; ver "Avaliação automática da dublagem" |
| Personagem que fala por aparelho (telefone, computador, tela) na dublagem | estimador de acústica v1 treinado aqui (`scripts/treino/acustica`: CNN+GRU em log-mel de 80 bandas a 24 kHz, 1,25 M parâmetros) | dublador (`/acustica`, pesos na imagem: `docker/dublador/acustica`) | — (ligado quando o serviço o tem; sem ele, nenhum filtro de aparelho) | 4,9 MB; CPU, sem VRAM; ~9 ms por fala | Malcolm S01E01 (10 min, mistura original): as 5 falas da videochamada com corte e 1 de 110 falas dos outros personagens; decisão por personagem (maioria das falas, mínimo 2), filtro dos cortes medianos |
| Gênero e idade de cada personagem da dublagem (voz de mulher, homem ou criança) | `audeering/wav2vec2-large-robust-24-ft-age-gender` (CC-BY-NC-SA 4.0, uso não comercial) | dublador (`/impressao`) | — (ligado quando o serviço o tem; sem ele, o gênero vem do tom) | 1,27 GB (só o safetensors); 1,65 GB de VRAM no pico | AMI (400 trechos, 11 pessoas): gênero certo em 100% dos trechos (o tom: 96,5%); cortados em 0,9 s / 0,5 s: 388 de 391 / 378 de 384 com chance de 0,8 ou mais; 188 frases do Malcolm em 28 s. Calibração nas marcas do usuário (`GeneroCalibrado`, ligada por padrão desde 2026-12-09): ver "Gênero calibrado" |
| Curva do ator e emoção da voz da dublagem, **ligadas por padrão** (curva desde 2026-12-10, emoção desde 2026-12-02; `CurvaAtor: false` e `--sem-emocao` desligam) | adaptador LoRA **v22** (desde 2026-12-15) treinado aqui sobre o `edwixx/omnivoice-brpt-v15` com a curva do ator em inglês e o nível da fala dele (`scripts/treino/emocao`, `modelos/emocao-v22`) + `gemma3:12b` para as etiquetas | dublador (`DUBLADOR_LORA` → `emocao/v22`) e Ollama | `Transcritor:Dublagem:CurvaAtor`, `NivelAtor` e `Emocao` | 41 MB (VRAM do dublador com adaptador: a mesma do v7, não medida à parte); treino do v22: 1.500 passos, 115,5 min | adaptador v22 (2026-12-15, no lugar do v17, escolha do usuário pelos números, sem escuta): nota de emoção contra a profissional 0,23 → 0,33 em 203 falas (IC 90% da diferença 0,036 a 0,162), furos, sincronia e fim seco no som final iguais. Antes, o v17 (2026-12-10, no lugar do v7, escolha do usuário sem ouvir uma cena inteira): juiz no Thunderbolts (15 falas × 6 sementes) aprovadas 65/90 (v7 63/90); escuta cega das mesmas 15 falas contra v7, v14 e v15: escolhido em 6 (v7 em 1), atende/quase/não 11/12/33 (v7 1/14/37), melhor em ritmo/pausa e ênfase, tom e naturalidade fracos (ver [treino.md](treino.md), v17). **Voltar ao v17:** `DUBLADOR_LORA: /root/.cache/huggingface/emocao/v17` no `docker-compose.yml` (o v17 segue no volume e em `modelos/emocao-v17`), `NivelAtor: false` no `appsettings.json`, outra `PastaCache` (a chave do cache não sabe o adaptador) e `docker compose up -d dublador` |
| (até 2026-12-10) Emoção com o adaptador **v7** | adaptador LoRA v7 (`modelos/emocao-v7`, guardado) | dublador (`DUBLADOR_LORA` → `emocao/v7`) | `Transcritor:Dublagem:Emocao` | 40 MB; treino do v7: 2.400 passos, ~3 h 13 min (pico não medido) | adaptador v7 (2026-12-02, no lugar do v4): bancada de 60 falas, v5 → v7: fim das perguntas −1,4 → −1,2 st, afirmações −2,2 → −2,7, risada com voz 0,57 → 0,70, ECAPA com emoção 0,680 → 0,657, sussurro sem efeito; escuta do usuário (2026-12-02, Malcolm E01): a entonação da Lois melhorou; a risada de 1:39 ficou boa; a de 1:22 ainda não (curta e com voz cheia: 69% com tom contra 26% no original); 2:37 não é sussurro: a fala original é baixa por ser de longe, e a etiqueta, o personagem e a montagem dos gritos de "Towel!" erram (não a tradução) (ver [treino.md](treino.md), seção 4) |
| Passar para o jeito falado, encurtar, alongar e dividir a tradução da dublagem, e conferir se a versão curta manteve a ação | `gemma3:12b` | Ollama | `Transcritor:Traducao:ModeloDublagem` | 8,2 GB | jeito falado no Malcolm (10 min): marcas de escrita/fala 42/2 → 13/45 (profissional 13/43), chrF contra a profissional 44,5 → 45,5, ~2 min (ver "Tradução no jeito falado"); encurtar não medido; conferência da curta (2026-11-29, 20 pares, 2 vezes cada): 17 de 20, nenhuma curta boa recusada, passam as que perdem objeto ou sujeito; ~3,3 s por curta |

Imagens Docker: `transcritor/speaches:0.8.3-descarregar` (Speaches 0.8.3, `ghcr.io/speaches-ai/speaches:0.8.3-cuda-12.6.3`,
com o `DELETE /api/ps` corrigido; ver [docker/speaches/Dockerfile](../docker/speaches/Dockerfile)), `ollama/ollama:0.40.16` (fixada em 2026-12-03, a versão em uso; desde então num compose próprio, projeto `ollama`, [docker/ollama](../docker/ollama/docker-compose.yml), compartilhado com outros programas da máquina, como o ia-english; modelos na pasta `D:\Projetos\ollama\models` (bind mount; o volume antigo `transcritor_ollama` ficou como reserva, sem uso), com `OLLAMA_NOPRUNE`, no máximo 2 modelos carregados e 1 pedido por vez; a lib não o liga nem para, só tira o modelo da GPU),
`transcritor/whisperlivekit:0.2.27` (construída do repositório oficial, tag `v0.2.27`, CUDA 12.9, com o arquivo da
detecção de idioma corrigido montado por cima; ver [docker/whisperlivekit](../docker/whisperlivekit/align_att_base.py)). Medidor da dublagem: `transcritor/avaliador:utmos22` (sobre a do separador, com `librosa==0.10.2.post1` e o código do
UTMOS22 strong copiado na imagem, sem `torch.hub`; ver [docker/avaliador](../docker/avaliador/servidor.py)), só os pesos
(411 MB, conferidos pelo SHA-256 e lidos como tensores) no volume `transcritor-avaliador-cache`.
A imagem anterior, `transcritor/avaliador:qwen2.5-omni-7b`, e o volume `transcritor-avaliador-hf` (~30 GB, o Qwen2.5-Omni
7B) não são mais usados e foram apagados em 2026-12-03 (limpeza de espaço). Para refazer: `docker build` da imagem a partir do `docker/avaliador` no commit anterior a 2026-11-29 e baixar `Qwen/Qwen2.5-Omni-7B` do huggingface.co (~21 GB) para o volume na primeira chamada. Também apagadas nessa limpeza as imagens de teste `transcritor/dublador:risada-teste`, `transcritor/dublador:teste-cache`, `transcritor/dublador:omnivoice-0.2.3` (a anterior à 0.2.4; refaz com `docker compose build dublador` no commit dela), `teste-asd:1` (refaz pelo `Dockerfile` de `dados/testes/asd`) e `ghcr.io/speaches-ai/speaches:latest-cuda-12.6.3` (sem uso; a lib usa a 0.8.3).
Limpeza de 2026-12-04 (OK do usuário): apagado o volume `transcritor_ollama` (22,9 GB, a cópia antiga dos modelos do Ollama; o serviço usa `D:\Projetos\ollama\models`, com os 11 modelos), o áudio em inglês extraído para o adaptador v9 (`dados/treinos/omnivoice/v9/en44`, 7 GB; refaz com `extrair_en.py` da pasta, ~20 min), as janelas da 1ª tentativa do detector de pergunta (`janelas.npz`, janela errada), a dublagem v34 e o cache dela (`cache-v8`).

### Dublagem

Comando `dublar` (manual 4.10, [dublagem.md](dublagem.md)). Voz: OmniVoice (k2-fsa, 0,6 bi de parâmetros) com o
fine-tune pt-BR `edwixx/omnivoice-brpt-v15`, no contêiner `dublador` (imagem `transcritor/dublador:omnivoice-0.2.4`, com o adaptador de emoção opcional desde 2026-11-28,
sobre a do separador: torch 2.5.1 + CUDA 12.4, `omnivoice==0.2.1`, `transformers==5.3.0`; a 5.24 não importa com o
torch 2.5.1). Pesos: `k2-fsa/OmniVoice` 3,27 GB (inclui o tokenizador de áudio, que o fine-tune não traz) +
`edwixx/omnivoice-brpt-v15` 2,46 GB e, desde 2026-11-27, `audeering/wav2vec2-large-robust-24-ft-age-gender` 1,27 GB
(gênero e idade dos personagens; só o `model.safetensors`, sem o `pytorch_model.bin` de mesmo tamanho), no volume
`transcritor-dublador-hf`. Licença dos pesos do OmniVoice: CC-BY-NC
(uso pessoal); o fine-tune declara Apache-2.0.

**Tentativa anterior, fora da lib** (`dublar.py`, curso de 6 h, 4.580 falas; medido em 2026-11-26 no `falas.json` e nas
vozes geradas): tradução pedida "do tamanho do inglês" ficou com 66% do tamanho (mediana) e trocou sentido; os atrasos
de até 25 s (0:29, 5:24, 5:30, 5:57) vieram de 5 falas em loop — o Whisper, sem o reparo de trechos da lib, escreveu 899
caracteres em 2,1 s e a tradução repetiu a frase até 5 vezes (29,8 s de voz para 4,8 s). Só 49 falas (1%) passaram do
tempo até a seguinte. Voz pelo edge-tts (online: fere a regra de nada sair da máquina).

**Escolha da voz por escuta** (usuário, 2026-11-26, mesma frase do curso):

| Variante | Resultado |
|---|---|
| OmniVoice base clonando 6,6 s do narrador (inglês) | preterida pela pt-BR |
| fine-tune pt-BR clonando o narrador | escolhida na 1ª rodada; no vídeo, **sotaque americano** (a clonagem entre idiomas carrega o sotaque da referência, como o OmniVoice avisa) |
| fine-tune pt-BR clonando o narrador + instrução `portuguese accent` | não tirou o sotaque |
| fine-tune pt-BR sem referência, instrução `male, portuguese accent` (modo `Instrucao`) | sem sotaque; num minuto a voz ficou igual, mas noutro o usuário ouviu "mais de uma voz": sem referência, cada fala sorteia a voz pelo próprio texto, mesmo com semente fixa |
| fine-tune pt-BR clonando uma amostra gerada pela mesma instrução, com `portuguese accent` em cada fala (modo `Desenhada`) | **em uso** desde então: 5 falas seguidas do curso com a mesma voz (escuta do usuário) |
| o mesmo, clonando a amostra sem a instrução em cada fala | não usado: "come umas palavras" (escuta do usuário) |
| clonar a voz do usuário | **não usar** (pedido do usuário) |

**Tempo de geração.** Na CPU (contêiner sem GPU): ~90–130 s por frase clonando, 35–67 s sem referência; o 1º minuto do
curso (11 falas, sem separar o fundo e sem encurtar) levou 20,8 min clonando o narrador e 27,4 min com a voz pela
instrução. Na GPU (RTX 3060, fine-tune pt-BR clonando o narrador, 32 passos), 3 frases antes da pausa da medição:
4,88 s de fala em 2,7 s; 1,35 s em 1,6 s; 26,9 s em 7,6 s. VRAM: não medida.

**Voz pela instrução, por aceleração** (2026-11-26, RTX 3060, fine-tune pt-BR, `male, portuguese accent`, 32
passos): 30 frases do curso (frases 10 a 39 dos 10 min iniciais, tradução completa da lib, 451 palavras), cada uma no
ritmo natural e forçada em 1/1,15, 1/1,3 e 1/1,5 da duração natural; erro medido pelo Whisper large-v3 em português.

| Velocidade | Erro (WER) | Geração / fala (RTF) | VRAM pico (só o serviço) |
|---|---|---|---|
| natural | 3,5% (16/451) | 0,31 (54 s para 173 s) | 2.247 MiB |
| 1,15× | 3,3% | 0,33 | 2.210 MiB |
| 1,3× | 5,1% | 0,36 | 2.179 MiB |
| 1,5× | 9,5% | 0,42 | 2.151 MiB |

Daí os limites da lib: até 1,15× sem mexer no texto (não perde nada) e até 1,3× depois de encurtar. A 1,3× um "Ok."
de 1 s sumiu inteiro (4/4 palavras). A fala natural passou do tempo até a frase seguinte em 23 das 30 frases (em 15,
mais de 1,25×; mediana 1,25×): encurtar vai ser comum no curso.

**Fala forçada no tempo.** Frase de 15,7 s cuja tradução completa sai com 26,9 s naturais: forçada em 16 s (1,68×) o
Whisper errou 34 de 52 palavras, contra 5 de 52 na natural. Por isso a lib acelera só até 1,15× sem mexer no texto e,
com o texto encurtado, até 1,3× (limites ainda não medidos entre 1× e 1,68×), e corta o resto.

**Sincronia.** No 1º minuto dublado (cada frase só com início e fim alinhados), a fala coincidiu com a original em 85%
dos quadros de 100 ms; a 1ª frase (10,3 s) terminou 1,4 s antes do original, e o usuário achou fora de sincronia. Daí a
divisão das frases com mais de 6 s nas vírgulas e pausas (19 das 26 frases longas dos 10 min iniciais), ainda não
medida porque o corte da tradução usa o `gemma3:12b` na GPU.

**Separar a voz pela diferença das faixas EN e PT dos DUAL (2026-12-09, viabilidade, `dados/testes/separacao_dual/medir.py`).**
Malcolm E01, 0–10 min, canal central: alinhada na amostra (atraso pelo fundo, por bloco de 10 s) e com ganho ajustado
(0,78), a diferença PT − g·EN só derruba o fundo comum em 10,5 dB nas janelas sem fala nas duas línguas (−51,0 →
−59,1 dB): o fundo não é o mesmo sinal nas duas mixagens. Onde só a PT fala, a diferença segue a voz do `htdemucs_ft`
(correlação 0,981; a mistura crua 0,962), mas o fundo nas pausas fica a −21,6 dB da fala contra −27,1 dB na voz do
Demucs. A diferença separa pior que o Demucs: não serve de alvo para ajuste fino dele. Não seguido.

**Voz original que sobra no fundo.** No 1º minuto do curso (separação na CPU, `htdemucs_ft`), o fundo sem a voz ficou
em −64 a −66 dBFS de 0 a 45 s (silêncio: a voz saiu toda) e em −25 a −45 dBFS de 45 a 60 s, onde entra música; ali o
usuário ainda ouviu o narrador "bem no fundo". `shifts=4` não mudou a voz que o próprio Demucs acha no fundo (−66,2 →
−66,8 dBFS) e levou 239 s contra 73 s por 30 s de áudio na CPU: não adotado. Abaixar o fundo enquanto a dublagem fala
(`sidechaincompress`, ratio 8) levou o fundo de −30,3 para −40,9 dBFS durante a fala nesse trecho, e de −26,4 para
−27,7 dBFS nas pausas: adotado (`AbaixarFundoNaFala`). Na escuta o usuário ainda ouviu "um ruído bem baixo, como o cara falando em inglês no
fundo". O Whisper não reconhece nenhuma palavra no fundo (44–60 s, três versões), e a correlação da faixa dublada com
o original ficou entre −36 e −63 dB por janela de 5 s; mesmo assim é audível com fone. Por isso o fundo agora também
cai 20 dB durante cada palavra do original (0,1 s antes, 0,15 s depois; `ReduzirFundoNasPalavras`) e o que fica abaixo
de −50 dBFS vira silêncio (`PisoFundo`). Na escuta ainda havia "voz em inglês como um ruído"; com a mesma dublagem
sem o fundo, sumiu. Num curso o fundo separado é quase só resto da voz: desde então ele só é mantido em faixa com canal
central (filmes; `Fundo = Filmes`).

**1º minuto de ponta a ponta na GPU** (2026-11-26, configuração padrão, contêineres ligados pela lib): 3,1 min do comando
ao MP4. 11 frases viraram 15 falas (3 frases longas divididas em 7 partes); 5 traduções encurtadas pelo `gemma3:12b`,
todas mantendo nomes e termos (ex.: "…mais exames de prática, resumos, slides das aulas e muito mais" → "Onde acessa
mais exames, resumos, slides e conteúdo extra."); 5 aceleradas (até 1,15×); nenhuma cortada; atraso médio −0,04 s e
máximo 0,34 s. Pico da GPU inteira: 11,9 de 12,3 GB, com o Whisper ainda carregado no Speaches da medição anterior (a
dublagem a partir do JSON não usa o Speaches e não o tira da GPU).

**Português → inglês, 10 min do Malcolm (S01E01, 1:00–11:00, faixa PT-BR 5.1)** (2026-11-26, GPU, configuração padrão,
voz `male, american accent` em todos os personagens): 36,4 min do comando ao MKV, com transcrição (Speaches, separador)
e tradução; 223 falas (9 partes de frases divididas): 131 aceleradas, 64 encurtadas, 22 cortadas (10%: diálogo rápido de
série), atraso médio 0,12 s e máximo 0,5 s. O tradutor pôs ênfase em markdown ("everything \*about\* me"): a lib tira
`*`, `_`, `` ` `` e `~` antes da voz. Escuta: pendente.

**Personagens (filmes): impressão da voz** (2026-11-26). `speechbrain/spkrec-ecapa-voxceleb` (ECAPA-TDNN, 192 números,
Apache-2.0, ~89 MB, `speechbrain==1.1.2` na imagem do dublador) e tom mediano por pYIN (librosa, 60–500 Hz). AMI (400
trechos de 4 reuniões com o falante marcado, 11 falantes: 2 mulheres e 2 homens por reunião), agrupamento aglomerativo
por média do cosseno, por reunião; 97 s para os 400 trechos (GPU, com o pYIN):

| Limite | Juntar grupos com menos de | Grupos / falantes | Pureza | Consistência |
|---|---|---|---|---|
| 0,20 | — | 12 / 11 | 91,5% | 99,0% |
| 0,25 | — | 14 / 11 | 99,5% | 98,8% |
| 0,30 | — | 16 / 11 | 99,5% | 97,5% |
| 0,20 | 5% das falas | 10 / 11 | 91,5% | 99,5% |
| **0,25** | **5% das falas** | **11 / 11** | **99,5%** | **99,5%** |
| 0,30 | 5% das falas | 11 / 11 | 98,2% | 98,2% |

Pureza: trechos no grupo cujo falante mais comum é o seu; consistência: trechos de cada falante no grupo principal dele.
Semelhança entre trechos da mesma pessoa: mediana 0,67 (10% abaixo de 0,41); de pessoas diferentes: mediana 0,05 (90%
abaixo de 0,16). Gênero pelo tom (165 Hz): 386/400 trechos certos; pela mediana de cada falante, 11/11 (homens 102–115 Hz,
mulheres 207–219 Hz). Adotado: limite 0,25 e junção abaixo de 5% (`Falantes`); voz de criança acima de 260 Hz não medida.
No filme o recorte é o canal central do 5.1 (diálogo). Malcolm (10 min, pt → en, mesmo JSON da medição anterior): 6
personagens (25, 71, 41, 45, 27 e 14 falas); no 1º minuto a conversa de duas pessoas saiu alternando entre dois
personagens; 20,3 min do comando ao MKV (sem transcrever de novo), 9 falas cortadas contra 22 com uma voz só. Escuta:
pendente. Escuta: o homem e a mulher do 1º minuto saíram os dois com voz feminina. O tom do homem, no seriado (riso,
música, fala animada), foi de 80 a 277 Hz (mediana 202 Hz) e o da mulher de 282 a 406 Hz (acima dos 260 Hz de criança).
Tentado: classificador linear de gênero sobre a impressão, treinado no FLEURS en_us (394 trechos): 100% no próprio FLEURS
e 40,8% no AMI — aprendeu o canal, não o gênero; não adotado. Adotado: gênero pelo quartil de baixo (25%) do tom de cada
personagem (AMI 11/11; Malcolm: mulher 276 Hz, homem 144 Hz, certos) e criança fora do automático. Meninos com voz aguda
(dublagem brasileira) devem sair com voz feminina: separar criança precisa de um modelo de idade e gênero (não baixado).

**Sincronia com a boca, intensidade e personagem trocado** (2026-11-26). Escuta do usuário no Malcolm: sincronia e
intensidade "não estão 100%" e a voz da entrevistadora do início foi parar na filha, 9 min depois. Medido:

- **Silêncio nas pontas:** o OmniVoice põe 0,1 s de silêncio e fade de 0,1 s em cada ponta (pós-processamento dele;
  mediana de 0,20 s no começo e 0,19 s no fim em 200 falas). A voz entrava ~0,2 s depois da boca e cada fala perdia
  ~0,4 s. Agora o servidor pede borda 0 e fade de 20 ms, e a lib apara o silêncio (−35 dB do pico, 30 ms de margem).
- **Mudar o ritmo:** em 30 falas do Malcolm (en, WER pelo Whisper large-v3), a natural tem 1,2%. Pedindo a duração ao
  OmniVoice (sem o pós-processamento, que tira as pausas e não deixava a duração sair): 8,7% a 0,85×, 7,5% a 0,9×,
  19,0% a 1,15×, e a fala sai com 0,82–0,91 da duração pedida (o resto vira silêncio nas pontas). Com o pós-processamento,
  pedir 10% mais lenta saía com a mesma duração da natural. Pelo ffmpeg (`atempo` na fala natural): 1,2% a 0,85×, 0,9×,
  1,15× e 1,5×; 0,4% a 1,3×, e a duração sai exata. Adotado: ritmo pelo `atempo`, e a fala mira terminar com a boca de
  0,85× (`DesaceleracaoMaxima`) a 1,15×.
- **Personagem trocado:** a entrevistadora (3 falas, 0–28 s) era uma sobra de menos de 5% das falas e foi juntada à
  filha (540 s) com semelhança 0,22. No AMI as sobras da mesma pessoa ficam entre 0,17 e 0,20. Adotado: sobra só junta
  com semelhança 0,15 se estiver a menos de 60 s de uma fala do grupo (mesma cena), e com 0,25 longe dele (AMI: os
  mesmos 11 grupos, 99,5%/99,5%; janela de 30, 60 ou 120 s deu o mesmo no Malcolm).
- **Intensidade:** volume de cada fala segue o da original (média da metade mais forte dos quadros de 20 ms, canal
  central no filme) em até ±9 dB da mediana (`SeguirIntensidade`).
- **Resposta do modelo no lugar da tradução:** o trecho cantado "I" virou "Please provide the Brazilian Portuguese text
  you would like me to translate." (1 em 537 frases traduzidas medidas). A revisão pega a resposta e frase curta com
  mais que o dobro de palavras + 4 (nenhum falso positivo nas 537) e traduz de novo.

Malcolm 10 min (pt → en, mesma transcrição), antes → depois: a voz começa a 0,20 → 0,07 s da 1ª palavra (mediana; p90
0,70 → 0,49) e termina a 0,31 → 0,15 s da última (p90 0,85 → 0,63); fim a menos de 0,15 s da boca em 29% → 49% das falas;
17 → 9 cortadas, 61 → 46 encurtadas, 47 mais lentas, 67 com ajuste de volume acima de 3 dB (ganho p10 −3,2, p90 +4,6 dB);
6 → 12 personagens (a entrevistadora separada da filha; 5 grupos de 1 a 7 falas); 16,1 → 14,2 min (sem gerar a voz de
novo para acelerar). Escuta: "quase sincronizado, mais um pouco"; "as vozes não têm expressão, parece que só
estão falando" (emoção: ver o plano de treino em [dublagem.md](dublagem.md)).

**Encurtar para a boca** (2026-11-26). Das 223 falas, 80 ainda terminavam depois da boca (a tradução em inglês passava
de 1,15× do tempo da fala original e invadia a pausa). Agora a tradução é encurtada quando não cabe no tempo da boca
(antes: até a fala seguinte) e, se nem encurtada couber, acelera até 1,3× (`atempo`, WER 0,4%) para terminar com ela.
Malcolm 10 min: a voz começa a 0,03 s da 1ª palavra (mediana; p90 0,36) e termina a 0,04 s da última (p90 0,61); fim a
menos de 0,15 s em 63% das falas (antes 49%); 112 encurtadas (antes 46), 30 acima de 1,15× (máx. 1,30), 6 cortadas;
8,6 min (vozes no cache). Encurtadas olhadas uma a uma (25): a maioria mantém o sentido ("Do you know how I achieved
this?" → "How did I do it?"); algumas perdem ("Sorry, I can't." → "Sorry, no."; "I'm untouchable." → "Invincible.";
"Okay, okay, okay." → "Okay."). Escuta: "deu pouca coisa de diferença, mais um pouco você acerta".

**Começo e fim pela voz do original** (2026-11-26). Os números acima comparavam com o tempo das palavras do Whisper.
Comparando esse tempo com a energia do canal central do Malcolm (subida/descida da voz, quadros de 10 ms, limiar 12 dB
abaixo do percentil 90 da frase): o Whisper marca o começo 0,10 s antes da voz (mediana; erro típico 0,16 s, p90
0,31 s) e o fim 0,02 s antes (típico 0,09 s); as palavras se esticam sobre as pausas (2 de 218 frases com pausa entre
palavras; 49 de 215 com pausa de 0,25 s ou mais na energia). Adotado (`BocaOriginal`): começo e fim de cada fala pela
energia (até 0,3 s do Whisper, sem invadir a vizinha) e divisão da fala nas pausas de 0,3 s ou mais (`DividirNasPausas`;
a tradução cortada nas mesmas palavras pelo `gemma3:12b`); as partes de uma frase herdam o personagem da frase inteira.
Sincronia medida contra a voz real (mesma energia), antes → depois: começo a menos de 0,1 s da voz em 26% → 45% das
falas (erro típico 0,20 → 0,13 s; p90 0,35 → 0,33), fim em 40% → 60% (típico 0,12 → 0,04 s; p90 0,33 → 0,32); 234 falas
(11 a mais pelas pausas), 128 encurtadas, 3 cortadas, 15 personagens (5 com 1–2 falas), 8,2 min (vozes no cache).
Escuta: "ainda não, acho que é questão de milissegundos".

**Referência independente: legenda profissional** (2026-11-26). A medida acima usava a própria energia como régua.
Contra a legenda inglesa embutida nos episódios do Malcolm (S01E01–04; o começo da legenda profissional entra com a
voz), casando cada legenda à frase do JSON que começa com as mesmas palavras (1.088 frases):

| Começo da frase | E01 | E02 | E03 | E04 |
|---|---|---|---|---|
| Whisper (JSON até agora): a menos de 0,1 s / erro típico | 29% / 0,19 s | 30% / 0,18 s | 25% / 0,20 s | 20% / 0,26 s |
| Pela energia do canal central (`AjustarPelaVoz`) | 18% / 0,23 s | — | — | — |
| **Pela 1ª palavra** (0,05 s + 0,05 s por letra) | **48% / 0,11 s** | **56% / 0,09 s** | **47% / 0,11 s** | **46% / 0,11 s** |

O Whisper estica a 1ª palavra para trás sobre o silêncio: com ela até 0,2 s o começo batia (−0,005 s), de 0,2 a 0,4 s
vinha 0,11 s antes e acima de 0,4 s, 0,26 s antes. Calibrado no E01 e conferido no E02–E04 (não usados na calibragem).
Adotado: começo da frase pela 1ª palavra já na transcrição (`MontadorFrases.InicioFrase`, versão 7 da montagem: o JSON
é refeito na próxima transcrição) e na dublagem (para JSON antigo); `AjustarPelaVoz` desligado. Medido só em inglês. Na dublagem
do Malcolm (pt → en), contra a energia do canal central: começo pela 1ª palavra e fim pela energia
(`AjustarFimPelaVoz`) dão começo a menos de 0,1 s em 45% das falas (erro típico 0,11 s, p90 0,30) e fim em 61% (0,04 s);
sem o fim pela energia, 43% (0,11 s). O fim não tem referência independente (a legenda fica mais tempo na tela).
Escuta: "tá quase lá, mais uns pequenos milissegundos". Sem `Antecipacao` (antes 0,2 s: 58 de 234 falas começavam
antes da boca): começo a menos de 0,1 s em 51% (erro típico 0,09 s, p90 0,22 s), fim igual (61%). Adotado `Antecipacao`
0. Legenda (`legenda`) do E01 contra a profissional: começo mediana +0,00 s (antes −0,16 s), erro típico 0,11 s, 46% a
menos de 0,1 s; fim = fala + 0,3 s ou o tempo de ler a 20 caracteres/s (a profissional fica 0,32 s depois da fala, em
mediana; essa regra deu 61% dos fins a menos de 0,25 s nas frases inteiras). Escuta: "a legenda tá um pouco
adiantada" e "a dublagem tem ainda um pequeno delay". Medido no arquivo final (faixa dublada em AAC): a voz era ouvida
0,08 s depois do começo planejado (mediana; p10 0,02, p90 0,23 s, em 83 falas com silêncio antes), porque a voz gerada
sobe devagar. Agora cada voz entra antes pelo seu ataque (1º quadro de 10 ms acima do percentil 90 menos 15 dB):
mediana 0,000 s, p90 0,12 s (104 falas). Para a legenda, vídeo de teste com a faixa inglesa e as duas legendas
(a da lib e a profissional) para comparar no player. Escuta: fora de sincronia em 0:15 ("country") e em 1:53.

**Régua: a dublagem profissional** (2026-11-27, ideia do usuário). Os títulos DUAL têm a dublagem brasileira e o
original no mesmo arquivo. Medido no Malcolm S01E01 inteiro: para cada frase do original (inglês), onde a voz abre e
fecha no canal central do original e no da dublagem (energia em quadros de 10 ms, 12 dB abaixo do percentil 90). A
dublagem da lib (10 min, pt → en) medida do mesmo jeito, no arquivo final:

| | Profissional (pt-BR sobre en) | Lib antes | Lib agora |
|---|---|---|---|
| Começo: mediana / a menos de 0,1 s / a menos de 0,2 s | +0,07 s / 44% / 80% | −0,02 s / 43% / 79% | −0,01 s / 42% / 79% |
| Fim: mediana / a menos de 0,1 s / a menos de 0,2 s | +0,09 s / 30% / 57% | −0,15 s / 18% / 33% | −0,05 s / 42% / 65% |
| Duração dublada ÷ original (mediana; p10–p90) | 1,03 (0,77–1,40) | 0,88 (0,56–1,35) | 0,96 (0,52–1,28) |
| Falas encurtadas / cortadas (de 243) | — | 112 / 3 | 56 / 1 |

O começo já estava no nível da profissional; a diferença era o fim: as falas da lib acabavam antes da boca. Causas e
o que mudou:

- **Cauda da voz gerada:** como o começo, o fim da voz gerada some devagar; a lib contava esse trecho quase mudo como
  fala. Agora o encaixe é da parte que se ouve (`VozGerada.Bordas`: do 1º ao último quadro acima do percentil 90
  menos 15 dB), o ataque entra antes do começo e a cauda fica depois do fim; as pontas podem se somar com as das falas
  vizinhas (`TrilhaVoz`). Foi o que mais pesou (com as outras mudanças e sem esta: fim −0,17 s, 37% a menos de 0,2 s).
- **Folga no fim** (`FolgaFim` 0,1 s): a fala pode passar 0,1 s do fim da original, como a profissional (+0,09 s).
- **Completa ou curta:** entre a tradução completa e a encurtada fica a que precisa mudar menos o ritmo
  (`Dublador.UsarCurta`); a curta saía curta demais ("Let's shop later?" para uma fala de 1,9 s).
- **Fala longa sem pontuação:** a de 6,7 a 15,4 s ("...por todo o país") não tinha vírgula nem pausa na transcrição e
  saía inteira; agora a parte que passa de 6 s é cortada entre palavras em pedaços de ~3 s (`DivisaoFrase.Forcar`).
- **Pausa perto do começo da fala** (1:53, "Você... quer vir conosco?"): o Whisper esticou "quer" sobre 1 s de boca
  parada. Pausa de 0,5 s ou mais divide mesmo com só 0,25 s de um lado, cada palavra fica do lado da pausa onde tem
  mais voz, e a parte começa e termina onde a pausa diz (`DivisaoFrase.NasPausas`).

Limites: medido em um trecho de 10 min e num episódio; a régua é a energia do canal central, que também tem efeitos.
Escuta: "melhorou muito", com atraso da boca em relação à dublagem em 0:14, 0:24, 0:34, 0:37–0:43 e 1:04.

**O teste certo: dublar a partir da faixa que os atores falaram** (2026-11-27). Nos pontos reclamados, a boca (inglês
original), a dublagem brasileira e a da lib (feita a partir da brasileira) não coincidem: em 0:24 a boca vai de 24,42 a
26,89 s e a dublagem brasileira de 24,54 a 27,83 s. O teste pt → en usava como origem uma faixa que já é dublagem, e a
lib herdava os desvios dela. O teste passou a ser en → pt nos 10 primeiros minutos do S01E01, com a boca (voz original
em inglês) como régua e a dublagem brasileira profissional ao lado, nas mesmas 166 frases:

| Contra a voz original (boca) | Profissional | Lib, começo pela 1ª palavra | Lib, começo pela subida da voz |
|---|---|---|---|
| Começo: mediana / a menos de 0,1 s / a menos de 0,2 s | +0,06 s / 44% / 84% | +0,02 s / 35% / 68% | +0,05 s / 67% / 81% |
| Fim: mediana / a menos de 0,1 s / a menos de 0,2 s | +0,08 s / 34% / 59% | +0,03 s / 38% / 70% | +0,04 s / 41% / 66% |
| Duração dublada ÷ original (mediana) | 1,01 | 1,00 | 0,97 |
| Falas encurtadas / cortadas (de 208) | — | 71 / 0 | 70 / 0 |

- **Começo pela subida da voz:** nos 4 episódios (1.883 frases), a dublagem profissional começa 0,18 s depois do
  começo da 1ª palavra do Whisper (22% a menos de 0,1 s dele, descontada a mediana) e 0,06 s depois da subida da
  energia (50%; 71% a menos de 0,2 s). A legenda profissional apontava o contrário porque legenda entra antes da fala,
  para dar tempo de ler: serve de régua para a legenda, não para a dublagem. Adotado: `AjustarPelaVoz` ligado, a subida
  mais perto do começo do Whisper (de 0,4 s antes a 0,4 s depois, ou até 0,15 s depois do começo corrigido da 1ª
  palavra), mais `AtrasoComeco` 0,05 s; sem subida (fala colada na anterior), 1ª palavra + 0,1 s. Uma 1ª tentativa,
  procurando só em torno da 1ª palavra corrigida, deu 45% / 60% (pegava uma subida já dentro da fala quando o Whisper
  marcava o começo atrasado).
- Deslocar todas as palavras da frase até coincidirem com a energia foi testado e descartado (piorava contra a legenda
  em todas as faixas de deslocamento).
- A régua do começo procura a subida do mesmo jeito que a lib (em torno do começo do Whisper), então o número do começo
  da lib é em parte por construção; o da profissional e os do fim, não.
- Bug achado no caminho: vídeo de 600,099 s com pedaços de 600 s deixava um pedaço de 0,099 s para o separador, que
  falhava (erro 500). A sobra de menos de 5 s agora entra no pedaço anterior.
- 21,7 min para os 10 min (171 frases traduzidas na hora, 14 personagens).

Não resolvido: frase com a mesma expressão repetida ("come in" três vezes) sai como uma fala só, e as repetições não
caem cada uma na sua. Escuta (3 min): "ainda falta" e "muitos pontos mudos, agora piorou".

**Pontos mudos: duas réguas novas e as causas** (2026-11-27, mesmos 10 min do S01E01, en → pt).

- **Régua 1, quadro a quadro:** em cada frase, os quadros de 10 ms em que a voz original está ativa e a dublada não
  ("boca aberta sem voz") e o contrário ("voz de boca fechada"), como fração do tempo de voz original. Não depende de
  achar começo e fim. As duas dublagens são medidas do mesmo jeito, na faixa já mixada com o fundo.
- **Régua 2, a legenda** (pedida pelo usuário: "se tem fala na legenda e no áudio não, tem furo"): para cada uma das
  172 falas da legenda profissional em inglês embutida no vídeo (sem as de música e de efeito), no trecho em que a voz
  original fala dentro dela, é furo se não há fala dublada, se as falas dubladas cobrem menos de metade desse tempo ou
  se há fala dublada sem som de voz. É independente da transcrição: mostra também o que o Whisper não transcreveu.

| Contra a voz original, 10 min (339 s de voz) | Profissional | Lib, commit 7f1e9c0 | Lib, agora |
|---|---|---|---|
| Boca aberta sem voz dublada | 14% | 36% | 29% |
| Voz dublada de boca fechada | 24% | 19% | 19% |
| Soma | 38% | 55% | 48% |
| Só os 3 primeiros minutos (83 s de voz): boca aberta sem voz / soma | 19% / 46% | 43% / 64% | 25% / 47% |
| Furos contra a legenda (172 falas) | não medido | 40 (23,3%) | 21 (12,2%) |
| Começo: mediana / a menos de 0,1 s / a menos de 0,2 s | +0,06 s / 44% / 84% | +0,05 s / 67% / 81% | +0,05 s / 61% / 74% |
| Fim: mediana / a menos de 0,1 s / a menos de 0,2 s | +0,08 s / 34% / 59% | +0,04 s / 41% / 66% | +0,00 s / 50% / 67% |
| Duração dublada ÷ original (mediana) | 1,01 | 0,97 | 0,98 |
| Falas / encurtadas / cortadas | — | 208 / 70 / 0 | 222 / 80 / 0 |

Causas achadas e o que mudou:

- **Áudio vazio do gerador.** Com voz clonada de personagem, o OmniVoice devolveu WAV com 0 amostras em 16 de 734
  falas (o corte de silêncio dele levava a fala inteira) e a lib montava isso como voz. Com a voz masculina de alguns
  personagens, texto curto ("Minha vida é", "E.") também volta quase mudo (1,4 s a −51 dBFS ou menos) em 2 de cada 3
  tentativas, reproduzido fora da lib com a mesma amostra; com voz feminina não aconteceu (12 de 12 certas). Agora o
  servidor (imagem `transcritor/dublador:omnivoice-0.2.3`) gera de novo sem o corte de silêncio quando o áudio sai com
  menos de 0,1 s ou de 0,03 s por letra, e a lib recusa áudio vazio, quase mudo (nível abaixo de −40 dBFS; a fala fica
  de −17 a −28) ou com parte audível curta demais para o texto: pede de novo até 6 vezes (outras sementes; nas 3
  últimas, com ponto final no texto que não tem) e só guarda no cache o que tem fala. Nesta rodada sobrou 1 fala sem
  voz em 222 ("E.", uma letra; antes 12 em 208).
- **Frase de 22 s sem pontuação** (4 pessoas falando, 56–78 s do episódio): o tradutor devolveu só o começo e sobraram
  19 s de boca sem voz. Frase de mais de 6 s com tradução abaixo de 40% do tamanho do original agora é cortada nas
  maiores pausas entre palavras e traduzida pedaço por pedaço; cada pedaço pode ser de um personagem. A voz cobre o
  trecho, mas a tradução desses pedaços é fraca (o texto vem sem pontuação e com as falas misturadas).
- **Tradução repartida sem olhar o tempo.** Na frase dividida em partes, o `gemma3:12b` deu 39% do texto a uma parte
  com 90% do tempo de boca: ela ficava muda no fim e a outra era encurtada. Agora a repartição só vale se a fatia de
  letras de cada parte ficar entre 0,6 e 1,6 vez a fatia de tempo; senão (ou se ele reescrever) a lib reparte entre
  palavras na proporção do tempo, com preferência por pontuação.
- **Frase longa cortada só nas vírgulas.** Numa frase de 13 s havia 0,8 s de boca parada no meio de uma parte. Agora
  toda frase é cortada primeiro onde a boca para; só a parte que ainda passa de 6 s é cortada nas vírgulas.
- **Pausas da voz gerada no meio da fala** (depois de ponto ou vírgula): 86 pausas acima de 0,15 s em 201 falas,
  mediana 0,27 s, máxima 0,60 s; o que passa de 0,15 s soma 11,1 s de 361 s (3,1%). `PausaMaxima` 0,15 s tira o
  excesso.
- **Fala mais curta que a boca.** A 0,85×, 91 de 208 falas ainda terminavam antes de a boca fechar. Erro de palavras
  da voz em português pelo ritmo (40 falas, 330 palavras, `atempo`, Whisper large-v3): 2,1% natural, 2,4% a 0,85×,
  3,6% a 0,8×, 3,0% a 0,75× e a 0,7×. Adotado `DesaceleracaoMaxima` 0,75 (era 0,85). Mesmo assim 62 de 222 falas
  ficam no limite: o texto traduzido é curto para o tempo da boca.
- Versão encurtada com palavra abreviada ("Alim. a descartar") agora é recusada.

O que os 21 furos contra a legenda são, conferidos um a um contra o JSON e o relatório: 6 falas que o Whisper não
transcreveu (não há frase no JSON, então não há o que dublar; 4 delas seguidas, de 5:47 a 5:55) e 15 em que a fala
dublada existe mas cobre pouco ou nada do tempo em que a boca fala (tradução curta para a boca, já a 0,75×, ou fala
que termina antes ou começa depois).

Limites: a régua 1 é medida na faixa mixada, e a voz gerada tem mais diferença entre sílabas fortes e fracas que a
profissional, o que conta como "sem voz" em parte dos 29% (65 a 70 s dos ~100 s ficam dentro do tempo de uma fala
dublada); um trecho cantado (6:03–6:47) não tem como acompanhar. 15,2 min para os 10 min com a maior parte das vozes
no cache. Escuta: não feita (superada pela escuta da v37, 2026-12-09).

Não resolvido: falas que o Whisper não transcreve; texto traduzido curto para o tempo da boca (falta adaptar o tamanho
do texto nos dois sentidos, não só encurtar); "E." de uma letra sem voz; repetições ("come in" três vezes).

**Os furos que sobravam contra a legenda** (2026-11-27, mesmos 10 min, en → pt; o corte agora leva as legendas em inglês
do episódio, e a transcrição foi refeita com elas).

| Contra a legenda e a voz original, 10 min | Profissional | Lib, 043f27c | Lib, agora |
|---|---|---|---|
| Furos contra a legenda (172 falas) | não medido | 21 | 16 |
| … sem nenhuma fala dublada | — | 8 | 0 |
| Boca aberta sem voz dublada / voz de boca fechada | 14% / 24% | 29% / 19% | 27% / 18% |
| Só os 3 primeiros minutos: boca aberta sem voz / soma | 19% / 46% | 25% / 47% | 24% / 46% |
| Começo: mediana / a menos de 0,1 s / a menos de 0,2 s | +0,06 s / 44% / 84% | +0,05 s / 61% / 74% | +0,05 s / 70% / 81% |
| Fim: mediana / a menos de 0,1 s / a menos de 0,2 s | +0,08 s / 34% / 59% | +0,00 s / 50% / 67% | +0,07 s / 47% / 77% |
| Duração dublada ÷ original (mediana) | 1,01 | 0,98 | 1,01 |
| Frases / maior frase / traduções corrigidas pela revisão | — | 171 / 22,0 s / 13 | 197 / 10,4 s / 0 |
| Falas / encurtadas / alongadas / cortadas | — | 222 / 80 / — / 0 | 230 / 99 / 18 / 0 |

- **Legenda embutida como guia da transcrição** (`UsarLegenda`, ligado): cada fala da legenda no idioma falado sem
  palavra na transcrição é transcrita de novo na faixa inteira misturada (não só no canal central); se a maior parte
  das palavras do Whisper está na legenda, ficam elas, senão o texto da legenda, no tempo da voz e sem `confianca`.
  Só conta como coberta a palavra que está no texto da legenda (a 1ª palavra da fala seguinte cai dentro dela), e
  legendas seguidas não põem palavras uma por cima da outra. Recuperou as 6 falas que sumiam ("Towel! Towel! Towel!",
  "Okay, let's tidy up.", "Lois, come quick.", da TV da cena, e outras) e mais "Whee!", "Bop.", "Stand up straight.",
  "No, no." e "Three...": 14 frases com texto da legenda em 197. Transcrever de novo só o canal central não recuperava
  nada (as da TV estão nos canais laterais).
- **Pontuação pela legenda:** onde a legenda termina uma sentença e a última palavra transcrita ali é a mesma, sem
  pontuação, ela recebe a da legenda. A frase de 22 s (4 pessoas) e a de 9,7 s viraram frases; o tradutor deixava de
  fora o fim delas e a dublagem das partes ficava fora do lugar.
- **Tradução alongada** (`Alongar`, ligado) para fala que termina antes da boca mesmo a 0,75×: o `gemma3:12b` reescreve
  com o mesmo sentido e a lib só aceita com todas as palavras de conteúdo, no máximo uma palavra de conteúdo nova, a
  mesma pontuação final e o número de palavras pedido. Testes de instrução em 30 falas curtas: pedir caracteres passava
  do tamanho e mudava o sentido; pedir "só inserir" punha muleta no meio ("Estou, então, feliz, sabe?"); sem proibir,
  quase toda fala começava com "Olha". A instrução final aceitou 19 de 30 ("É isso mesmo.", "Sou eu mesmo."). Nesta
  rodada, 18 falas alongadas.
- **Bug:** o modelo que encurta punha a contagem de caracteres no fim ("… este estágio. (71)", 4 de 80 encurtadas) e a
  voz lia; agora é tirada e a versão com número novo é recusada.
- **Volume da fala fora do canal central:** a intensidade era medida só no centro, e a fala da TV da cena saía 10 a
  12 dB mais baixa; agora vale também o nível na faixa misturada, descontada a diferença mediana. "Lois, come quick."
  passou de −9,8 para −7,4 dB da mediana (está −6,7 dB na mistura original).
- **Quanto a dublagem profissional segue o volume do original:** nos 4 episódios (1.917 frases), inclinação 0,61
  (correlação 0,66); fala mais de 9 dB abaixo da mediana no original fica −10,4 dB na profissional (mediana), fala mais
  de 4 dB acima fica só +1,8 dB. A da lib, nos 10 min, tem inclinação 0,62 (a profissional, nos mesmos 10 min, 0,50):
  ficou como está.
- Voz de reserva: quando a voz clonada do personagem sai muda nas 6 tentativas, a fala é gerada pela instrução e pela
  semente do personagem, sem clonar. Nesta rodada não sobrou fala sem voz.

O que são os 16 furos que sobraram: 5 "sem som de voz" são falas baixas no original (de −5 a −18 dB da mediana), que a
lib deixa baixas como a profissional faz na média; a régua conta como furo porque exige volume perto da mediana. Das 11
em que a fala dublada "cobre menos de metade", em parte delas a dublada cobre as palavras transcritas (ex.: "What are
you looking at?", dublada de 16,54 a 17,23 s, palavras de 16,39 a 17,34 s) e a régua exagera, porque mede a fala
original pela energia de toda a janela da legenda, que inclui barulho de cena; nas outras, o texto traduzido é curto
para a boca mesmo alongado e a 0,75× ("Minha filha, Leah.", "Não piorarei."). 10,6 min para dublar os 10 min (11 min
para transcrever, com separação de voz). Escuta: "ainda falta" (pontos mudos, sincronia, expressão, voz, tradução e
volume; "a voz masculina foi para um personagem feminina também").

**Gênero da voz dos personagens** (2026-11-27, mesmos 10 min). Régua: tom (pYIN, pelo `/impressao`) da voz original e
da dublada em cada fala de 1 s ou mais; troca = original de 190 Hz ou mais e dublada abaixo de 150 Hz, ou o contrário
(original abaixo de 140 e dublada de 175 ou mais). O medidor erra uma oitava em grito e em fala curta, então a régua
também erra.

| 10 min, 130 falas de 1 s ou mais com tom medido | Antes | Agora |
|---|---|---|
| Falas com o gênero da voz trocado (régua acima) | 21 | 19 |
| Personagens / com voz feminina | 18 / 7 | 18 / 11 |
| Furos contra a legenda (172 falas) | 16 | 14 |
| Começo a menos de 0,1 s / 0,2 s da boca | 70% / 81% | 77% / 84% |
| Fim a menos de 0,1 s / 0,2 s da boca | 47% / 77% | 49% / 76% |

- **Tom do personagem só das falas longas:** o tom que decide o gênero é o quartil de baixo das falas de 1 s ou mais
  (as curtas só sem nenhuma longa), sem as abaixo de 75 Hz. A estagiária de 0:51 (frases a 214 e 229 Hz e "The
  middle?" de 0,5 s medido a 93 Hz) tinha quartil de 153 Hz e voz de homem; agora tem voz de mulher.
- **Grupo que junta homem e mulher vira dois:** com falas de 200 Hz ou mais e de 155 Hz ou menos cuja impressão de voz
  não se parece (semelhança média abaixo de 0,28; entre homem e mulher misturados no mesmo grupo, de 0,14 a 0,27;
  dentro de cada lado, de 0,36 a 0,54).
- **Amostra de voz conferida:** o OmniVoice com "female" deu voz de homem (126 Hz) em 1 de 17 sementes, e com "male"
  uma voz ambígua (158 Hz); a amostra de cada personagem tem o tom medido e, fora de 175 Hz ou mais (mulher) ou abaixo
  de 145 Hz (homem), troca de semente (até 4).
- O relatório passa a dizer a voz de cada personagem (`Voz`: "female" ou "male").
- **Tentado e descartado:** usar o tom da dublagem profissional como gabarito do gênero e treinar um classificador
  linear sobre a impressão de voz (ECAPA) com ele (1.331 frases dos 4 episódios rotuladas). O canal central da faixa
  brasileira mistura outras vozes e música: pelo tom dela, 78% das frases seriam de mulher, o que não bate com o
  elenco. O classificador ficou em 83% no E01 e 42% no AMI.

**Gênero calibrado** (2026-12-09, opção `GeneroCalibrado`, **ligada por padrão** desde 2026-12-09, a pedido do usuário). Regressão logística (C = 0,03,
padronizada) sobre o embedding médio de 1024 do wav2vec2 da audeering — o mesmo que a cabeça de gênero dele usa —,
treinada nas 250 falas homem/mulher que o usuário marcou de ouvido em 8 títulos, sem o Malcolm E01 (as marcas foram
apagadas em 2026-12-14, a pedido dele; ficou só a calibração pronta, e refazê-la pede marcas novas)
(`scripts/treino/genero/calibrar.py` mede, `exportar.py` grava `docker/dublador/genero/calibracao.json`; o dublador
devolve `homem_calibrado` no `/impressao`; nada novo baixado, VRAM igual). Medido com cada título fora do treino que o
mede (sem vazamento):

| Régua | Modelo cru | Calibrado |
|---|---|---|
| Acerto, títulos de fora (228 falas) | 92,1% | 93,4% |
| Homens chamados de mulher / mulheres de homem | 16/84 / 2/144 | 7/84 / 8/144 |
| Malcolm E01 (22 falas, nunca no treino) | 90,9% | 95,5% |
| Homem de 4:12 (253 Hz), P(homem) | 0,29 | 0,73 (no serviço, a fala de 4:13: 0,35 → 0,57) |

Por personagem no E01 (v37, média das falas), nenhum troca de lado: o personagem 9 vai de 0,18 para 0,29 e segue com
voz de mulher. Voto por fala no lugar da média do grupo: 6 de 8 falas marcadas que caem nos 10 min da v37, contra 7 de
8 pela média — não feito.

**O personagem 9 não mistura duas pessoas** (conferido em 2026-12-09): são 4 falas (4:12, 4:13, 4:30, 4:34); as de 4:12
e 4:13 são a mesma voz (semelhança 0,62) e a de 4:30 o usuário marcou como homem. A separação por gênero
(`SepararGeneros`) já usa as chances do modelo, e as calibradas quando `GeneroCalibrado` está ligado; simulada nos
grupos do E01, não separa nenhum grupo, nem com o cru nem com o calibrado (no 9 nenhuma fala chega a 0,8 de homem:
calibrado 0,09 / 0,57 / 0,09 / 0,39). O erro do 4:12 é o gênero de um homem de voz aguda, não o agrupamento:
o caminho é calibrar com mais vozes assim (as marcas do E01 ficaram fora para medir).

O que sobra: das 19 falas na régua, 12 são do personagem principal (65 falas) na cena da quesadilla e da TV, de 199 a
445 Hz, com impressão de voz parecida com a das falas graves dele (provavelmente a mesma pessoa exaltada, com o medidor
dobrando o tom no grito; só ouvindo para saber). Um grupo de 3 falas curtas juntou "Get in the game, Hal." (mulher) e
"Lois, come quick." (homem) e agora dá voz de mulher às duas. Escuta (3 min): voz feminina que deveria ser masculina
em 0:16 (o Hal, adulto, gritando), palavra comida em 0:34 e 0:39, voz que não combina com a mulher em 0:57, palavras comidas e fora
de sincronia de 0:51 a 1:21 e frases comidas depois de 1:21.

**Palavras comidas e fala de duas pessoas numa frase** (2026-11-27, mesmos 10 min).

| 10 min | Profissional | Antes | Agora |
|---|---|---|---|
| Falas encurtadas / das quais ficaram mais lentas que o natural | — | 104 / 44 | 29 / 2 |
| Falas acima de 1,15× / cortadas | — | 45 / 0 | 36 / 2 |
| Furos contra a legenda (172 falas) | — | 14 | 12 |
| Boca aberta sem voz / voz de boca fechada | 14% / 24% | 27% / 18% | 24% / 23% |
| Só os 3 primeiros minutos: boca aberta sem voz / voz de boca fechada | 19% / 27% | 25% / 23% | 20% / 27% |
| Começo a menos de 0,1 s / 0,2 s da boca | 44% / 84% | 77% / 84% | 68% / 80% |
| Fim a menos de 0,1 s / 0,2 s da boca | 34% / 59% | 49% / 76% | 37% / 68% |

- **Encurtar só quando não cabe nem a 1,3×** (erro de palavras de 0,4% nessa velocidade), no tempo da boca mais até
  0,4 s depois se a fala seguinte ainda não começou; versão curta com menos de 60% do tamanho pedido é recusada. Antes
  a curta ganhava sempre que mudava menos o ritmo, e a fala original rápida virava texto mínimo: "You want to know how
  I did it?" (0,77 s de boca e 1 s de silêncio depois) → "Como fiz?", 25% mais lenta; agora "Quer saber como eu
  consegui?". "Trauma averted." → "Evitada." virou "Crise evitada.".
- **A legenda separa as falas:** onde ela termina uma sentença, a palavra seguinte da transcrição ganha maiúscula (a
  montagem das frases só corta antes de maiúscula). "I fought tooth and nail for it. problem We are glad to have you.
  so what you guys do?" (a estagiária e o chefe) era uma frase só, com a voz de um; agora são três, cada uma com a voz
  de quem fala. "…take out this baby. someone actually asked…" (0:33–0:42) também.
- O custo: a voz passa mais do fim da boca (voz de boca fechada 18% → 23%, como a profissional) e o fim fica menos
  preso a ela (a menos de 0,2 s: 76% → 68%; a profissional, 59%).

Não resolvido: o Hal gritando em 0:16 tem voz feminina (pelo tom, grito de homem parece mulher); a transcrição erra palavras que a legenda tem certas ("problem We are glad to have you"
contra "No problem, we are glad to have you"; "You Well," contra "Well,"), e a tradução as segue; a divisão da tradução
entre as partes às vezes troca o conteúdo de lugar ("Anyway," → "Ela é ótima.").

**Gênero pelo modelo de idade e gênero** (2026-11-27, mesmos 10 min). Modelo
`audeering/wav2vec2-large-robust-24-ft-age-gender` no serviço `dublador` (`/impressao` devolve também as chances de
mulher, homem e criança e a idade). Régua: o modelo rodado em 188 frases da voz original (recortes da transcrição); conta
as 167 em que ele dá 0,8 ou mais para um lado e compara com a voz dada ao personagem da fala. No AMI ele acerta o gênero
dos 400 trechos (o tom, 96,5%), e cortados em 0,5 s, 378 de 384 dos claros.

| 10 min | Pelo tom | Modelo nas falas longas | Modelo também nas curtas |
|---|---|---|---|
| Falas com voz do gênero que o modelo diz (167 claras) | 148 | 151 | 160 |
| Hal gritando "What are you looking at?" (0:16) | mulher | mulher | homem |
| Furos contra a legenda (172 falas) | 12 | 11 | 8 |
| Boca aberta sem voz / voz de boca fechada | — | 24% / 23% | 25% / 22% |

- **Gênero do personagem pelo modelo:** média das chances das falas de 1 s ou mais; o tom fica só para quando o serviço
  não tem o modelo. A amostra de voz de cada personagem é conferida pelo modelo (antes, pelo tom).
- **Grupo com homem e mulher vira dois pelo modelo:** falas longas com 0,8 ou mais de mulher de um lado e de homem do
  outro, sem exigir que as vozes não se pareçam (voz gritada se parece com a do outro gênero), antes de juntar as sobras.
- **Fala curta (menos de 1 s) vai para um personagem do mesmo gênero** quando o modelo dá 0,8 ou mais: antes ia para o
  personagem de voz mais parecida, e o grito do Hal (0,95 s, homem 0,98) ia para um grupo de mulheres.

O que sobra: 7 falas em que a voz não bate com o modelo; 1 longa ("Well, it was just a little weird…", 2,4 s, mulher
0,91, com voz de homem) e 6 curtas, de 0,4 a 0,96 s ("Beneath me.", "Quesadilla.", "We agreed."), em que o trecho
medido pela lib não ficou claro para o modelo ou a fala dublada junta mais de uma frase. Escuta (3 min): "melhorou
muito", sincronia "quase 100%"; voz de mulher em 0:19, "você bem," e silêncio em 1:00, silêncio que parece palavra comida
em 1:06 e 1:13, a voz da mulher emendada na do homem do telefone em 2:06, frase pontuada errado em 2:13 e "ele" perdido
antes de "eles querem vir, né?" em 2:50.

**Transcrição corrigida pela legenda e pausa curta sem corte** (2026-11-27, mesmos 10 min). Régua: os pontos ouvidos,
as palavras trocadas contra a transcrição anterior (lidas uma a uma), furos contra a legenda, voz contra o modelo de
gênero (agora casando a fala pelo texto, não pelo tempo) e boca contra a voz.

| 10 min | Antes | Agora |
|---|---|---|
| Palavras da transcrição mudadas pela legenda | — | 54 trechos (2 só tirados; 52 trocados ou com palavra acrescentada) |
| Furos contra a legenda (172 falas) | 8 | 9 |
| Falas com voz do gênero que o modelo diz (por texto) | 161 de 167 | 156 de 162 |
| Boca aberta sem voz / voz de boca fechada | 25% / 22% | 24% / 25% |
| Começo a menos de 0,1 s / 0,2 s da boca | 66% / 78% | 70% / 82% |

- **A legenda corrige o que o Whisper ouviu:** as palavras são alinhadas com as da legenda (maior sequência comum, por
  blocos de legendas seguidas) e, entre duas que casam, até 3 palavras do Whisper viram as da legenda, com o tempo do
  Whisper ("Problem We are glad" → "No problem We are glad"; "Soif Sauvage" → "Suave Savage"); a que só o Whisper tem
  sai se a confiança for abaixo de 0,3 ("You", 0,02, antes de "Well," virava "Você: Bem," e 1,5 s de silêncio); mais
  palavras viram menos só se soarem parecido ("want to" → "wanna"). Sem essa trava, na música repetida de 7:05 o
  alinhamento casava as repetições fora de ordem e duas linhas cantadas sumiam.
- **Vírgula onde a legenda termina a sentença vira ponto:** "…six months, You know I can call back later." (ela e o
  homem no telefone) virou duas falas, cada uma com a sua voz.
- **Palavra colada conta como a da legenda:** "Undergrowth" contra "Under growth." era tomada por fala faltando, e a
  fala saía duas vezes ("Matéria-prima" e "Crescimento excessivo").
- **Pausa curta no meio da oração não corta a fala:** pausa de menos de 1 s sem pontuação antes só divide se a fala
  inteira passar de 6 s, e aí sem silêncio entre as partes. Cada parte é gerada sozinha e termina com entonação de fim
  de frase: "…para integrar seus | softwares…" (pausa de 0,35 s no original) e "…eles vão | para pessoas…" (0,55 s)
  soavam como palavra comida, e "Do... them want to come?" virou "Eles" arrastado e depois "eles querem vir, né?".
- **Fala curta só vai para personagem do mesmo gênero também quando o modelo diz "não é homem"** (homem 0,2 ou menos;
  no AMI cortado em 0,5 s, 162 de 167 certas).

O que sobra: em 0:19 quem grita "Whee!" é o menino no banco de trás; no trecho de 0,3 s que a lib mede o modelo fica em
dúvida (homem 0,25, criança 0,45, mulher 0,31) e o "Uau!" sai com a voz do Hal (medida na dublagem: homem 0,99); a voz
de mulher ouvida ali pode ser o grito original que ficou no fundo (não medido). A tradução às vezes põe "(a)" para os
dois gêneros ("tê-lo(a)"), e a divisão ainda troca conteúdo de lugar ("Anyway," → "Ela é ótima."). Escuta (3 min):
"melhorou muito"; a voz do Malcolm virava mulher de 1:19 a 1:41, "conosco" estranho em 0:59 (o "(a)"), "em
desenvolvimento" do nada em 2:13, "eles realmente querem vir, né" em 2:52, vozes com cara de microfone e o volume
caindo quando a câmera muda de personagem.

**Gênero conferido no vídeo, legenda para falas curtas, volume e timbre** (2026-11-27, mesmos 10 min). Régua: quem fala
conferido no quadro do vídeo nas falas em dúvida (o modelo de gênero não serve de régua: ele erra o Malcolm), furos
contra a legenda, boca contra a voz, e, na voz separada pelo Demucs das três faixas (original, profissional e lib), o
espectro médio das falas e o volume de cada fala da legenda.

| 10 min | Antes | Agora |
|---|---|---|
| Falas do Malcolm (conferidas no vídeo) com voz de mulher | 11 (monólogo de 1:20 a 1:42, os gritos de 4:27 a 4:40, "It's not that hard.") | 1 ("Is this stuck up?!", grito de 0,8 s) |
| Falas da Lois (conferidas) com voz de homem | 3 ("Let's not go past it.", "Well, it was just a little weird…", "We agreed.") | 1 ("Well, it was just a little weird…") |
| Furos contra a legenda (173 falas) | 9 | 6 |
| Boca aberta sem voz / voz de boca fechada | 24% / 25% | 26% / 24% (profissional 14% / 24%) |
| Volume da fala seguindo o original (inclinação; profissional 0,40) | 0,85 | 0,34 |
| Salto de volume mediano entre falas seguidas (original 1,7 dB, profissional 1,7) | 1,7 dB | 1,1 dB |
| Grave 60–150 Hz / presença 1–3 kHz contra a voz original | +3,9 / −3,6 dB | +2,4 / −2,4 dB |
| Falas alongadas com muleta ("né", "viu", "realmente", "sabe") | 13 de 18 | 1 de 13 ("…emocionalmente, sabe?"; "sabe" agora também é recusada, não medido de novo) |

- **O modelo de gênero não separa sozinho falas da mesma voz:** um grupo só vira dois se as vozes dos dois lados
  também diferirem (semelhança abaixo de 0,28). Ele deu mulher (0,85 a 0,99) a 7 falas do Malcolm, a 120–184 Hz, e homem
  (0,88) à Lois gritando "Guys, the moment was magical."; nos dois casos a semelhança entre os lados era 0,36 e 0,37.
  O que se perde: "Well, it was just a little weird…" (Lois, mulher 0,88) fica no grupo do Hal, com 0,38.
- **Fala curta só segue o modelo quando a voz está em dúvida:** vai para o grupo do mesmo gênero só se ele estiver a
  menos de 0,07 de semelhança do mais parecido (Hal gritando: 0,01; "You wanna know how I did it?", do Malcolm, mulher
  0,87 pelo modelo: 0,18).
- **Fala curta na mesma legenda de uma longa, sem travessão, é da mesma pessoa:** com a legenda embutida, a curta escrita
  na legenda vai para o personagem da longa que tem pelo menos metade das palavras dela ("I'm happy," junto de "I'm
  successful,"). Exigindo só 2 palavras em comum, "Well, it was just a little weird…" levava "Was lovely." e "No!" da
  Lois para o Hal por causa de "it", "was", "before" e "the".
- **Volume segue 40% da variação da original** (`ProporcaoIntensidade`), como a dublagem profissional; copiando tudo,
  a fala de um personagem longe da câmera saía 6 a 13 dB mais baixa que a do outro.
- **Timbre igualado pela voz original** (`IgualarTimbre`): equalização por bandas até 3 kHz, de até ±6 dB, calculada
  pelo espectro das falas no canal central contra o da voz gerada. Só corrige parte da diferença: o canal central também
  tem música e efeitos, e a correção calculada sai menor que a medida na voz separada.
- **Terminação dos dois gêneros sai antes da voz** ("tê-lo(a)", "bem-vindo/a", "Ele/Ela" → a primeira forma), e o
  alongamento não aceita mais muleta nova ("Eles realmente querem vir, né?" → "Eles querem vir?").

O que sobra: "Is this stuck up?!" (Malcolm gritando, 0,8 s, sozinho na legenda) e "Well, it was just a little weird…"
com o gênero trocado; "Whee!" (o menino) com a voz do Hal; "Under growth." (o Hal, sobre pelos, num vídeo de puberdade)
traduzido "Em desenvolvimento." e com voz de outro personagem; timbre ainda com grave a mais (usar a voz separada do
original como referência resolveria, com uma separação a mais por filme). Escuta (3 min): "melhorou muito"; "tê-lo
conosco" dito a uma mulher (0:59), frases sem ligação entre si (2:02 e 2:06, "…sabia?"), "desenvolvimento" de outra voz
(2:13), três vozes para a Kelly em 2:32–2:39, silêncio antes de "eles querem vir" (2:51) e a voz do Hal "no microfone".

**Concordância de gênero, falas curtas juntas e timbre pela voz separada** (2026-11-27, mesmos 10 min). Régua: além das
anteriores, a dublagem profissional da própria mídia (faixa em português) transcrita pela lib, para comparar o que se
diz em cada ponto ouvido, e o espectro das misturas inteiras (voz e fundo) contra a original e a profissional.

| 10 min | Antes | Agora |
|---|---|---|
| "tê-lo(a)" dito a uma mulher / "Thank you." de mulher | "tê-lo" / "Obrigado." (3 falas) | "tê-la" / "Obrigada." |
| Falas adaptadas (encurtadas ou alongadas) com muleta | 2 de 43 ("…sabia?", "…sabe?") | 0 de 37 |
| Vozes da Kelly em 2:35–2:43 (6 falas) | 4 | 3 |
| Furos contra a legenda (173 falas) | 6 | 7 |
| Boca aberta sem voz / voz de boca fechada | 26% / 24% | 29% / 23% (profissional 14% / 24%) |
| Mistura, 1–3 kHz / 3–6 kHz / 6–8 kHz (original −8,1 / −13,1 / −17,8; profissional −8,2 / −11,9 / −14,9) | −10,0 / −10,5 / −13,9 dB | −8,8 / −11,2 / −13,9 dB |

- **O gênero da tradução segue os personagens:** a forma dos dois gêneros ("tê-lo(a)", "bem-vindo/a", "Ele/Ela") vira a
  de quem ouve, o personagem da fala vizinha de outro personagem (até 8 s, primeiro a seguinte), e "obrigado" vira o de
  quem fala. Sem personagens, fica a masculina.
- **Falas curtas da mesma legenda sem fala longa ficam juntas** ("Trauma averted. Thank you."): antes, duas vozes.
- **Muleta nova também recusa a versão curta** ("Posso te retornar depois, sabia?"), e o pedido de alongamento traz
  exemplos de como alongar sem muleta ("Será que eles querem vir?"): só proibir não bastou, o gemma3 punha
  "realmente" em 7 de 9 tentativas com frase curta. Com menos falas alongadas (13 → 8), sobe a boca aberta sem voz.
- **Timbre pela voz original separada:** a referência é a mistura menos o fundo que o separador já devolve (sem outra
  passada na GPU), e as bandas vão até 10 kHz: a voz gerada tinha agudo de mais (de 3 a 8 kHz) além de presença de
  menos. A de 6 a 10 kHz não mudou na mistura (o fundo pesa ali).

O que sobra, pela comparação com a profissional: a tradução erra o sentido de piadas ("thin out" virou "começando a
entender", a profissional diz "ficar ralos"; "Under growth", "Desenvolvimento" contra "Virilhão") e soa formal ("Olá,
Dewey.", "Como está a escola?", "Abaixo de mim." contra "Oi, e aí?", "E a escola?", "Fácil demais."); o Whisper corta
"It was lovely." em "It." e "Was lovely.", e a dublagem diz "Ele."; a Kelly ainda tem 3 vozes ("Okay, let's tidy up.",
1,2 s, sozinha na legenda, vai para outro grupo); o encurtamento fez "Crise evitada." virar "Evitada.". Escuta: não feita (superada pela escuta da v37, 2026-12-09).

**Tradução no jeito falado da dublagem** (2026-11-27, mesmos 10 min, `gemma3:12b`, já em uso). Régua: a dublagem
profissional da mídia transcrita pela lib; chrF (n-gramas de caracteres 1–6, β 2) entre o texto dublado e a
profissional, por janelas de 10 s; marcas de escrita ("olá", "está", "estou", "para", "nós", "conosco", "apenas",
"poderei"…) e de fala ("tá", "tô", "pra", "a gente", "oi", "e aí", "valeu", "só") no texto inteiro; as falas mudadas
lidas uma a uma; furos e boca contra a voz.

| 10 min | Marcas de escrita / de fala | chrF contra a profissional | Furos | Boca aberta sem voz / voz de boca fechada |
|---|---|---|---|---|
| Profissional | 13 / 43 | — | — | 14% / 24% |
| Tradução sem adaptar | 42 / 2 | 44,5 | 7 | 29% / 23% |
| Reescrita livre "como um estúdio de dublagem" (só protótipo) | 2 / 112 | 36,7 | não medido | não medido |
| **Mexendo o mínimo (padrão, `Coloquial`)**, tamanho de 0,65× a 1,35× | **13 / 45** | **45,5** | **7** | **29% / 22%** |
| O mesmo com tamanho a partir de 0,55× | 11 / 45 | 45,7 | 8 | 29% / 22% |

- **Por cena e mexendo o mínimo:** o modelo recebe as falas seguidas (até 12, cortadas em pausa de 4 s), com o original,
  e troca as formas escritas pelas faladas ("Olá, Dewey." → "Oi, Dewey.", "Como está a turnê de shows?" → "E a turnê de
  shows?", "Estamos nos conectando" → "A gente tá se conectando", "não o ridicularizem" → "não zoa ele"). A reescrita
  livre soava mais solta, mas punha muleta ("…entender, né?"), encurtava e trocava sentido ("Beneath me." → "Lá
  embaixo.", "Is Jamie gonna make it?" → "Será que o Jamie dá um jeito?").
- **Cada fala é conferida:** fica a tradução se a falada sair de 0,65× a 1,35× do tamanho, ganhar muleta, número novo ou
  perder termo técnico; "pra a"/"pra o" viram "pra"/"pro", e pedaço de frase continua sem ponto nem maiúscula. Com
  0,55×, "E alguém realmente pediu para ter mais disso." virava "E alguém pediu mais disso." e a boca ficava sem voz na
  metade (o furo a mais da tabela).
- **Custo:** uma chamada do `gemma3:12b` por cena (22 nos 10 min, ~2 min) e a voz das falas mudadas; o tempo total foi de
  8,4 para 9,3 min. Não precisa de modelo novo nem de mais VRAM: roda antes da divisão das falas, que já usa o mesmo
  modelo.

O que sobra: piadas com o sentido errado continuam ("thin out", "Under growth": o modelo não vê a cena), e o
encurtamento, que vem depois, ainda corta demais em 2 falas ("Será que o Jamie vai conseguir?" → "Jamie vai dar?",
"Crise evitada." → "Evitada."). Escuta (3 min): "melhorou muito"; ainda "vozes sem expressão", a Kelly com vozes
diferentes em 2:32–2:43, silêncio antes de "eles querem vir" (2:51) e a voz do Hal "no microfone".

**Entonação seguindo a original** (2026-11-27, mesmos 10 min). Régua (skill `avaliar-dublagem`, `medir.py`): na voz
separada das três faixas, o tom mediano de cada fala de 0,6 s ou mais em relação ao normal do personagem, comparado com
o da fala original (correlação) e a variação dele entre falas; erro de palavras da voz dublada nos 3 primeiros minutos
pelo Whisper (368 palavras); furos e boca.

| 10 min | Tom da fala x original (r) | Variação de tom entre falas | Erro de palavras da voz | Furos | Boca aberta sem voz / voz de boca fechada |
|---|---|---|---|---|---|
| Original | — | 4,9 st | — | — | — |
| Profissional | 0,72 | 4,2 st | não medido | — | 14% / 24% |
| Antes | −0,05 | 2,0 st | 4,3% | 7 | 29% / 22% |
| Tom seguindo a original (`SeguirTom`, **desligado** depois da escuta) | 0,63 | 2,2 st | 4,6% | 8 ("Uh, yeah, yeah.", no limite, já oscilou antes) | 30% / 21% |

- **Diagnóstico:** a variação de tom dentro de cada fala é a mesma nas três (3,5 a 4,2 st); o que faltava era a fala
  seguir o ator: quando ele sobe a voz, o dublador sobe (inclinação 0,62 na profissional), e a voz gerada saía sempre no
  mesmo tom.
- **Como:** o tom de cada fala (autocorrelação a 8 kHz; no canal central da original, correlação 0,89 com o da voz
  separada) em relação à mediana do personagem; a dublada é deslocada para ter 0,6 do tom relativo da original, até
  ±4 semitons, pelo `rubberband` do ffmpeg (mesma duração, formantes preservados). 174 de 220 falas deslocadas, 2,5 st
  em média. Sem o filtro no ffmpeg, a lib segue sem mexer.
- **Testado e não adotado:** cauda de sala ("microfone"): o decaimento da voz dublada (−146 dB/s) é igual ao da
  profissional (−139), então reverberação não aproximaria; impressão de voz na voz separada em vez do canal central
  (juntava a Kelly em parte, mas levava "Okay, let's tidy up." para a Lois e "It." para um grupo de homens); fala de
  personagem avulso entre duas falas do mesmo personagem (1 de 4 erradas: "Oh, there's gold." é do Hal entre falas da
  Lois); personagem da cena por semelhança (levava "I'm happy." do Malcolm para a estagiária).

O que sobra: a Kelly continua em 3 personagens; "Okay, let's tidy up." (quase sussurrada) tem semelhança abaixo de 0,11
com o grupo dela, e a impressão de voz (ECAPA) não acha a mesma pessoa. Silêncio em 2:51: "Do... them want to come?" tem
uma hesitação longa que a transcrição perdeu ("Do them"), e "Eles querem vir?" cobre só 0,9 s dos 2,3 s da boca.
Emoção (grito, choro) além do tom: adaptador treinado ("Emoção na voz", abaixo). Escuta
(3 min): o deslocamento de tom soou artificial ("ficou mudando o áudio para agudo, grave e desacelerando a voz um
pouco"); `SeguirTom` ficou desligado por padrão. O silêncio de 2:51 continuava.

**Voz curta encaixada no trecho de boca que ela cobre** (2026-11-28, mesmos 10 min). Em 2:51, "Do... them want to come?"
tem "Do" (171,14–171,6 s), 0,7 s de hesitação e "them want to come?" (172,3–173,33 s); "Eles querem vir?" (0,88 s, 1,17 s
no mais lento) começava no "Do" e caía inteira na pausa, e a boca seguia falando sem voz. Agora, quando a voz não
preenche a fala nem 25% mais lenta e a boca tem pausa de 0,3 s ou mais no meio, ela começa no começo do trecho de boca
que deixa mais boca coberta (se cobrir 0,2 s a mais). A pausa colada na ponta vale aqui (a fala, ajustada pela voz,
começava em 171,34 s, a 0,23 s da pausa), mas continua não valendo para dividir a fala.

| 10 min | Antes | Agora |
|---|---|---|
| "Eles querem vir?" (2:51) | 171,34–172,22 s (na hesitação) | 172,49–173,37 s (com "them want to come?") |
| Falas que mudaram de lugar | — | 2 (a outra, um verso da música em 6:16, foi para 376,93 s; a legenda dele começa em 376,92 s) |
| Furos / boca aberta sem voz / voz de boca fechada | 7 / 29% / 22% | 7 / 29% / 21% |

Escuta (3 min): 2:51 resolvido; "só falta" a voz da Kelly a partir de 2:32.

**Kelly numa voz só e voz de cada personagem no tom do ator** (2026-11-28, mesmos 10 min).

- **Kelly:** a impressão de voz (ECAPA) de cada fala era tirada do trecho da fala depois de aparado ao tamanho da voz
  gerada, e falas curtas da Kelly viravam recortes de 0,2–0,3 s. Agora vai do começo da primeira palavra ao fim da
  última (`TrechoDaImpressao`). E personagens pequenos (sobras que não se juntaram a um grande) do mesmo gênero e da
  mesma cena viram um quando a semelhança é de 0,15 ou mais (`JuntarPequenos`): a Kelly tem só 4 falas longas (grande
  é a partir de 6) e o grito "All right, all right, all right." (0,21 com ela, 0,06 com a Lois) ficava com voz própria.
  No episódio foi a única junção (conferida rodando o agrupamento sobre as impressões gravadas).
- **Tom do ator (`TomDoOriginal`):** a amostra de voz de cada personagem, que o OmniVoice cria pela descrição, sai com o
  nível de tom ("very low pitch" a "very high pitch") mais próximo do tom mediano do ator, conferido na própria amostra
  (até 5 amostras, sobe ou desce um nível por vez, para a menos de 1 semitom). Só escolhe a voz: o áudio não é
  processado (o deslocamento fala a fala, `SeguirTom`, soou artificial). Régua nova no `medir.py`: distância entre o
  tom mediano de cada personagem dublado e o do ator, média ponderada pelas falas.

| 10 min | Antes (v12) | Agora (v14) |
|---|---|---|
| Falas da Kelly de 2:32 a 3:03 fora da voz principal dela (sem "Towel!") | 4 de 11, em 3 outras vozes ("Trauma averted. Thank you." na voz da estagiária) | 1 de 11 ("Okay, let's tidy up.") |
| Tom do personagem x ator | 5,1 st | 2,3 st |
| Tom da fala x original (r) / variação entre falas | −0,05 / 2,0 st | 0,07 / 2,4 st |
| Erro de palavras da voz (Whisper, 3 min) | 4,9% (368 palavras) | 6,1% (363) |
| Furos / boca aberta sem voz / voz de boca fechada | 7 / 29% / 21% | 6 / 26% / 22% |
| Tempo (com transcrição e tradução em cache) | não medido | 7,6 min |

- **Erro de palavras:** a diferença é quase toda da régua: "Eu não tenho medo de você." atravessa os 180 s e entra só na
  transcrição (3 palavras), e "Elizabeth" saiu "Elisabeth". Erro de escuta a mais, só "mais tarde" → "mas". Na mesma
  faixa v12, a medida deu 4,3% numa rodada anterior e 4,9% nesta (variação do próprio Whisper).
- **O que sobra:** "Okay, let's tidy up." é quase sussurrada (F0 62 Hz, semelhança −0,07 com a Kelly): o ECAPA não
  acha a pessoa. "Towel!" fica com outra voz: a legenda tem travessão ("- Towel! Towel! Towel! / - All right…", duas
  pessoas) e a semelhança com a Kelly é 0,07; quem fala precisa ser confirmado ouvindo. Escuta: "grandes melhoras em
  expressões"; a Kelly de 2:32 em diante não voltou a ser apontada. Novos pontos: a música some em partes ("os
  personagens simplesmente estão conversando"), os gritos da abertura ficam mudos e a voz parece lenta em 1:27–1:32 e
  2:10–2:13 (seção seguinte).

**Fundo nas falas, sons sem tradução e voz menos lenta** (2026-11-28, mesmos 10 min).

- **Música sumindo nas falas:** o fundo separado caía 20 dB em toda palavra do original (`ReduzirFundoNasPalavras`,
  feito para o resto da voz que o Demucs deixa) e o compressor disparado pela voz dublada (ratio 8) tirava mais 10 a
  24 dB. Régua nova no `medir.py`, "fundo nas falas": queda mediana do fundo (mistura menos voz separada) contra o da
  original, nas janelas de 0,5 s com palavra. Nas palavras, o fundo do Malcolm (janelas de 0,1 s) se divide em dois
  grupos: metade fica a até 20 dB da voz (música, efeitos) e um quarto fica 32 a 41 dB abaixo, no nível do resto da voz.
  Agora o fundo só abaixa onde fica mais de 20 dB abaixo da voz (`LimpezaFundo.MusicaSobreResto`), o portão de −50 dBFS
  só age dentro das falas e o compressor ficou leve (limiar 0,05, ratio 2: 1,6 dB de queda mediana no fundo do Malcolm
  sob a voz da v14, simulado com o ffmpeg).
- **Sons sem tradução:** o separador tira junto da voz gritos, risadas e canto, e sem palavra para dublar ficavam
  mudos: nos 3 min, 45 janelas de 0,5 s com voz original e sem palavra (9–33 s da abertura, o canto de "Life is unfair"
  em 44–48 s, 106–108 s, 116 s), a −89 dB na v14 (−35 na original, −37 na profissional). Agora fora das falas
  (originais e dubladas, 0,15 s antes e 0,3 s depois) sai a mistura original inteira (`ManterSomSemFala`). Nenhuma
  linha da legenda (fora canto) fica fora das falas nos 10 min, então o que volta não é fala em inglês que faltou dublar.
- **Voz lenta:** "Mas, ei, tudo em mim mudou." saía a 0,75× e "É apenas um corpo humano normal…" a 0,85×; 49 de 220
  falas ficavam abaixo de 0,9×. `DesaceleracaoMaxima` 0,75 → 0,9: o que ainda não preenche a boca vai para o
  alongamento do texto.

| 10 min | Antes (v14) | Agora (v15) | Profissional |
|---|---|---|---|
| Fundo nas falas (queda mediana contra a original) | −20,9 dB | −3,7 dB | −1,9 dB |
| Janelas de voz sem palavra que voltaram (3 min) | 0 de 45 | 44 de 45 | — |
| Falas abaixo de 0,9× / alongadas pelo texto | 49 / 8 | 0 / 15 | — |
| Furos / boca aberta sem voz / voz de boca fechada | 6 / 26% / 22% | 8 / 24% / 22% | — |
| Erro de palavras da voz (Whisper, 3 min) | 5,2% (363 palavras) | 6,5% (367) | — |
| Tom do personagem x ator / volume (inclinação) | 2,30 st / 0,35 | 2,27 st / 0,29 | — / 0,40 |
| Tempo (com transcrição e tradução em cache) | 7,6 min | 8,4 min | — |

- **Furos novos:** "…and take out this baby." (0:36) e "Already got it." (5:35) estavam a 0,75× e agora terminam antes
  da boca; o alongamento não os reescreveu.
- **Erro de palavras:** os erros na voz dublada são os mesmos da v14 ("mais tarde" → "mas", "Elisabeth", "Annette");
  o que sobe é o Whisper escrever palavras nos sons que voltaram ("O" aos 9 s, "Sim" aos 82 s, "Aqui vamos nós" aos
  106 s com confiança 0,05). Os 5,2% da v14 são desta medida (na seção anterior, 6,1% com outra contagem).
- **O que sobra:** o resto da voz em inglês sob a música pode voltar a ser audível onde o fundo é forte (o usuário já
  o ouviu num curso); a boca aberta sem voz ainda em 24% (profissional ~14%). Escuta: "estamos melhorando"; não
  apontou inglês sob a música. Novos pontos: "oportunidade" soa "oportunidae" (0:52), "em desenvolvimento" sem ligação
  com a frase anterior (2:11), "pra" solto (1:07), fala cortada em "…retornar a ligação mais" (2:06), voz "como se
  estivesse sendo gravado no microfone" e a música desalinhada com a voz (seção seguinte).

**Voz no volume da original, ambiente nas falas e partes ligadas** (2026-11-28, mesmos 10 min).

- **Voz de microfone:** régua nova no `medir.py`, "voz acima do fundo" (voz separada menos fundo, nas janelas de 0,5 s
  com palavra). A voz da v15 ficava 10 dB acima da voz original (−27,3 contra −37,6 dB na mistura mono a 16 kHz) e
  30,5 dB acima do fundo (original 15,1, profissional 17,2). Nada levava a voz ao volume da original (o ganho de cada
  fala só segue a variação). Agora a trilha vai para o volume da voz original, medido na mistura menos o fundo nas
  palavras (`VolumeDaVozOriginal`); a voz mono perde 3 dB em cada canal ao entrar na mistura estéreo (medido no ffmpeg).
  Com isso a voz passou para −36,5 dB, mas o fundo nas palavras ficava 12 dB abaixo do original: o portão de −50 dBFS
  (`PisoFundo`) silenciava o ambiente da cena dentro das falas (64% do fundo dos 3 primeiros minutos fica abaixo de
  −50 dBFS). Com a mistura original, o portão agora só age onde o fundo é resto da voz.
- **Música desalinhada:** de 0:33 a 0:35 a música, 21 dB abaixo de uma voz alta, caía 14 dB a cada palavra em inglês e
  voltava entre elas, seguindo o ritmo da fala original e não o da dublada. O limite entre música e resto da voz
  (`LimpezaFundo.MusicaSobreResto`) passou de 20 para 30 dB (o resto fica 32 a 41 dB abaixo da voz no Malcolm).
- **"Pra" solto (1:07):** a frase de 8,5 s é dividida na pausa do original ("…food manufacturers to | align…") e a 1ª
  parte terminava em "pra", gerada sozinha com entonação de fim de frase. A palavra de ligação no fim de uma parte
  passa para o começo da seguinte (`DivisaoFrase.SemLigacaoNoFim`), e o encurtamento não a tira de novo
  (`DivisaoFrase.ComLigacaoDoComeco`; na 1ª tentativa ficou "…empresas de alimentos | integrar softwares…").
- **Fala cortada (2:06):** "You know, I can call back later." virou "Posso te retornar depois, sabia?", a lib recusou
  a muleta nova e a completa, a 1,3×, foi cortada no fim. O pedido de encurtar agora proíbe palavra nova e etiqueta no
  fim: saiu "Posso te ligar depois." (1,22×, sem corte), e a fala seguinte, que entrava 0,5 s atrasada, entra no tempo.
  Posta no pedido de todas as falas, a proibição (de palavra nova e de etiqueta) mudou 11 de 30 encurtamentos que
  estavam bons, alguns para pior ("vamos às compras logo" → "vamos às compras tarde", "Ah, tem ouro aqui." → "Ah, ouro!
  (Tem)"): o pedido voltou a ser o de antes e, quando a lib recusa a versão curta, pede de novo dizendo o que recusou
  (`PedidoEncurtar.Recusada`), sem etiqueta no fim.

| 10 min | Antes (v15) | v17 (voz no volume da original) | Agora (v18, +4 dB) | Original | Profissional |
|---|---|---|---|---|---|
| Voz acima do fundo (palavras) | 30,5 dB | 20,7 dB | 25,0 dB | 15,1 dB | 17,2 dB |
| Voz separada (palavras, mono 16 kHz) | −27,3 dB | −36,5 dB | −32,7 dB | −37,6 dB | −38,4 dB |
| Fundo nas falas (queda mediana contra a original) | −3,7 dB | −0,7 dB | −1,4 dB | — | −1,9 dB |
| Furos / boca aberta sem voz / voz de boca fechada | 8 / 24% / 22% | 8 / 17% / 26% | 8 / 20% / 24% | — | ~14% / 24% |
| Encurtadas / cortadas / alongadas (220 falas) | 27 / 2 / 15 | 29 / 2 / 15 | 30 / 1 / 15 | — | — |
| Erro de palavras da voz (Whisper, 3 min, normalização nova) | 7,1% (367 palavras) | 7,0% (357) | 5,3% (357) | — | — |
| Volume (inclinação) / tom (r com a original) | 0,29 / 0,07 | 0,35 / 0,06 | 0,31 / 0,07 | — | 0,40 / 0,72 |
| Tempo (com transcrição e tradução em cache) | 8,4 min | 8,1 min | não medido | — | — |

- **"Perdeu a emoção" (escuta da v17):** em 205 das 220 falas a voz da v17 é o mesmo áudio gerado da v15 (envelope com
  correlação 0,995); ela só ficou 9,4 dB mais baixa, com o ambiente de volta por baixo. A v18 põe a voz 4 dB acima do
  volume da voz original (`VolumeVozAcimaDaOriginal`), meio-termo entre a v17 e a v15. Da v15 para a v18 mudaram de
  texto só 1:07, 2:06 e três falas recusadas antes (7:05, 7:12 e 9:59; "sua intimidade" → "o seu prazer" em 7:12).

- **"Oportunidade" (0:52):** sem causa medida. A fala sai a 1,14× e o Whisper transcreve "oportunidade" com
  confiança 1,0 na v15; o fim da voz não é cortado (cauda inteira na trilha). Precisa de escuta.
- **"Em desenvolvimento" (2:11):** a pausa antes dela é a do original (0,6 s no original, 0,7 s na dublada); o que não
  liga é a piada ("Under growth.", na profissional "Virilhão."), traduzida ao pé da letra (ver "Ainda em aberto" na
  skill).
- **O que sobra:** a voz fica 8 dB mais acima do fundo que na profissional, por escolha (+4 dB) e porque o fundo abaixa
  20 dB onde é resto da voz. A boca aberta sem voz mudou (24% → 17% → 20%) sem a voz mudar de lugar: a causa não foi
  investigada (o volume e o ambiente nas falas mudaram juntos), então essa régua não vale como melhora nesta rodada.
  Escuta da v17: "perdeu a emoção" (acima). Escuta da v18: pediu para aproximar "o microfone" do original e da
  profissional; em 1:29–1:30 a boca abre e não sai nada (seção seguinte).

**Sala na voz e pausa da boca na voz** (2026-11-28, mesmos 10 min).

- **Microfone:** régua nova, a cauda da voz depois do fim de cada fala (voz separada, ~200 fins de fala nos 10 min,
  nível 20/50/100/150 ms depois contra os 60 ms antes). A da lib caía 5 a 6 dB mais rápido: voz seca, sem a sala. O
  espectro (bandas de 60 Hz a 8 kHz) e a dinâmica dentro da frase (p90 − p10, 18,3 contra 18,4 dB) já batiam com a
  original. A voz agora passa por uma sala curta (`Sala`, `SalaNaVoz`: ruído com reverberação de 0,35 s, 16 dB abaixo
  da voz, filtro `afir` do ffmpeg), escolhida simulando 12 salas na voz da v18 (0,25–0,5 s, −20 a −9 dB).
- **1:29, boca aberta sem voz:** "But hey" (0,22 s de boca), 0,48 s parada e "everything about me is different."; o
  Whisper esticou "everything" por cima da pausa, a frase não foi dividida, e "Mas, ei, tudo em mim mudou." (1,41 s)
  começava depois da pausa (`InicioNaBoca`). Agora, quando a voz é mais curta que a boca e a boca para no meio, a pausa
  que a própria voz faz no mesmo ponto da fala (até 25 pontos de diferença: o português gasta 37% da voz antes da
  pausa, o inglês 14% da boca) ganha o silêncio que falta para ela voltar junto com a boca (`VozGerada.ComPausa`). Nos
  10 min, só 1:29 e 0:39 mudaram.

| 10 min | v18 | Agora (v19) | Original | Profissional |
|---|---|---|---|---|
| Cauda da voz 20/50/100/150 ms (dB) | −18,9 / −28,2 / −34,6 / −37,0 | −16,5 / −23,5 / −31,1 / −35,9 | −16,3 / −23,1 / −28,5 / −29,2 | −17,5 / −24,2 / −29,2 / −34,3 |
| Voz acima do fundo / fundo nas falas | 25,0 / −1,4 dB | 24,9 / −1,4 dB | 15,1 / — | 17,2 / −1,9 dB |
| Furos / boca aberta sem voz / voz de boca fechada | 8 / 20% / 24% | 7 / 19% / 24% | — | ~14% / 24% |
| Erro de palavras da voz (Whisper, 3 min) | 5,3% (357) | 5,9% (357) | — | — |

- **1:29 na v19:** a voz diz "Mas, ei" de 89,8 a 90,2 s, para, e volta em 90,5 s (o ator volta em 90,4 s); termina
  em 91,4 s e o ator em 91,9 s.
- **Escuta da v19:** "melhorou muito"; em 0:33–0:37 a voz não acompanha a boca. Era a regra da pausa: uma respiração
  da mãe (35,8 s, sem parar de falar) virou 0,8 s de silêncio no meio de "…dentro da mamãe e tirar esse bebê.". Na
  v20 a pausa só entra com pontuação no meio da tradução e o silêncio não passa da pausa da boca: só 1:29 fica com a
  pausa; réguas iguais às da v19 (furos 8, cauda −16,5/−23,3/−30,9/−35,8 dB). Escuta da v20: "melhorou muito, estamos
  quase lá"; na introdução a mãe ainda fica muda e falta emoção em algumas palavras.
- **Mãe muda em 0:36–0:38 (v21):** "Você vai colocar a mão dentro da mamãe e tirar esse bebê." acabava 1,3 s antes da
  boca mesmo a 0,9×. O alongamento pedia 4 a 6 palavras e o `gemma3:12b` devolvia "…tirar esse bebê, então." (muleta,
  recusada) nas 3 rodadas testadas. Agora a recusada é pedida de novo com uma palavra nova a menos (até 2 vezes;
  `Dublador.TentativasAlongar`): em 3 rodadas, 1 ou 2 tentativas deram "…tirar esse bebê daqui." (a profissional diz
  "…tirar esse bebê daqui!"). Citar a resposta recusada no pedido fazia o modelo repeti-la (3 de 3). Na v21 a voz vai
  até 37,4 s (boca até 37,7 s); 19 falas alongadas (eram 15: também "Será que eles querem vir?" e "A sua intimidade…");
  furos 7; demais réguas iguais. Escuta da v21: não feita (superada pela escuta da v37, 2026-12-09).
- **Emoção (pesquisa do usuário, 2026-11-28):** régua com o emotion2vec+ (0,78 GB de VRAM, rodado à parte): falas
  neutras nos 10 min, original 44, profissional 28, v19 67 (de 194); a emoção principal da profissional bate com a da
  original em só 31%, então a régua é a contagem de neutras, não o acerto fala a fala. Banco de referências com emoção
  tirado da própria voz (sem treino): o emotion2vec deu 12 de 16 falas alegres contra 4, mas o usuário "não sentiu
  muita diferença"; raiva não sai da voz neutra. Não adotado.

**Emoção na voz** (2026-11-28, mesmos 10 min; experimental, `--emocao`). O OmniVoice não tem etiqueta de emoção: a
emoção só vinha da amostra clonada, e a de cada personagem é neutra. Treinado aqui, sem baixar modelo: um adaptador LoRA
sobre o `edwixx/omnivoice-brpt-v15` com o código de treino do pacote (`omnivoice.training`), para seguir a etiqueta no
fim da instrução (`portuguese accent, angry, shouting`). Passo a passo e scripts em
[scripts/treino/emocao](../scripts/treino/emocao/README.md).

- **Dados:** a faixa da dublagem brasileira dos títulos DUAL de `dados/videos` menos a mídia de teste (Malcolm S01E02–04,
  Mortal Kombat 2, Quando o Céu se Engana, Superman, Truque de Mestre 3; 9 h de mídia), transcrita pela lib, voz do
  canal central separada pelo Demucs a 24 kHz, recortada por frase (1–15 s, confiança ≥ 0,55): **4.766 falas, ~200
  min de voz**. Preparo: ~1 h, pico de **5,02 GB** de VRAM. (Na 3ª rodada: mais 2 títulos, 5.519 falas.)
- **Etiquetas:** `gemma3:12b`, 12 falas por pedido com 3 vizinhas de cada lado e o volume e o tom de cada fala em
  relação às falas de voz parecida (ECAPA ≥ 0,55); ~0,75 s por fala. A mixagem é comprimida (2% a 98% das falas do
  Malcolm entre −6 e +3,6 dB do normal): pedindo "+6 dB para grito", o modelo ignorava o número e marcava sussurro pelas
  palavras (59 de 317 falas no Malcolm S01E02, várias acima do volume normal). A entrega passou a valer só com a medida
  (sussurro ≤ −4 dB; grito ≥ +1,5 dB ou tom ≥ +4 st), igual no treino e na dublagem. Leitura de uma amostra: grito e
  choro batem com o texto e a medida; "surprised" sai demais (~1 em 4 parece neutra).
- **Treino:** pares referência neutra de outra fala da mesma voz (ECAPA ≥ 0,6) → fala alvo com a etiqueta, imitando o
  pedido da dublagem; neutras limitadas ao número de falas com emoção: **2.305 pares** de treino e 58 de avaliação
  (sad 313, angry 266, happy 169, surprised 150, angry+shouting 83, surprised+shouting 51, shouting 50, whisper 41,
  scared 26, happy+shouting 25, sad+whisper 15, sem etiqueta 1.169). LoRA r 16 (10,1 M parâmetros) nas camadas do
  Qwen3, lr 1e-4, 4 épocas = 214 passos, gradient checkpointing (sem ele, lotes de 6.000 tokens passaram de 11 GB):
  **17,5 min, pico de 3,27 GB** de VRAM. Perda na avaliação 5,21 → 4,94 (4,83 no passo 200; varia com o mascaramento
  sorteado). Adaptador: 40 MB.
- **Na dublagem:** antes das vozes, o `gemma3:12b` etiqueta as falas (mesmo pedido do treino; ~3,7 min nos 10 min, pelo
  log do serviço) e o `dublador` liga o adaptador só nas falas com etiqueta; as neutras saem iguais a sem a opção. 97 de
  220 falas ganharam etiqueta (happy 22, whisper 13, angry+shouting 11, angry 11, surprised 10, sad 8, happy+shouting
  7, surprised+shouting 7...).

| 10 min | Tom da fala x original (r) | Variação de tom entre falas | Erro de palavras da voz | Furos | Mesma voz: falas com etiqueta / neutras (ECAPA) |
|---|---|---|---|---|---|
| Sem emoção | 0,63 | 2,21 st | 5,1% (19 de 374) | 8 | 0,390 / 0,418 |
| Com emoção (`--emocao`) | **0,67** | 2,12 st | 4,5% (16 de 359) | 7 | 0,385 / 0,411 |

"Mesma voz": semelhança média de cada fala dublada de 1 s ou mais (voz separada) com as falas neutras do mesmo
personagem; com outros personagens, 0,21 nas duas. Boca aberta sem voz / voz de boca fechada 30%/21% → 29%/22%, chrF
45,5 → 45,4 e volume (inclinação) 0,34 → 0,35: iguais. Tempo total não comparável (a rodada sem emoção reaproveitou
vozes do cache). VRAM na geração com o adaptador: não medida (o OmniVoice usa ~2,2 GB; o adaptador tem 40 MB).

**Decisão:** as réguas não pioraram (tom e erro de palavras melhoraram um pouco); o adaptador vai para o serviço
(`DUBLADOR_LORA`). Escuta (trechos de 3 min com e sem emoção, 2026-11-28): "as vozes ficaram estranhas"; a dublagem sem emoção da rodada seguinte (v15: música mantida, Kelly numa voz só, voz menos lenta) soou melhor. As réguas não
pegaram o que o ouvido pegou; a emoção fica **experimental, desligada por padrão** (`Emocao = false`, `--emocao`).

**Emoção na voz, 2ª rodada: rótulo pelo áudio** (2026-11-28, mesmos 10 min; experimental, `--emocao`). O usuário
aprovou a v21 e pediu para tentar de novo, com a pesquisa dele: rótulo vindo do texto faz o modelo aprender a emoção
pelas palavras e ignorar a etiqueta; o fine-tune oficial treina bem mais passos.

- **Rótulos pelo áudio:** emotion2vec+ large (`rotular_audio.py`, na CPU: ~28 min para os 4.766 recortes) na voz
  separada de cada fala da dublagem profissional. Classe mais provável: angry 1.473, neutral 1.355, happy 939, sad 297,
  surprised 285, `<unk>` 187, fearful 113, disgusted 106. "Angry" sai também em frases calmas no texto (nota 1,0 em
  "Tomemos, por exemplo, diamantes criados em laboratório."), mas separa a voz: as falas angry (≥ 0,6) ficam em média
  +1,3 dB e +2,5 st, as neutras −0,6 dB e −1,3 st, sem o emotion2vec ver essas medidas. Rótulo relativo ao normal de
  cada voz (como o volume e o tom) separou menos (+0,4 dB / +1,1 st) e não foi usado. Concordância com o gemma
  (texto) baixa: das 1.246 falas angry pelo áudio, o gemma marcou 231 angry e 708 neutral.
- **Pares:** classe ≥ 0,6 (neutra com qualquer nota; disgusted, other e `<unk>` ficam de fora), no máximo 500 pares por
  instrução, neutras tantas quanto as com emoção: **1.779 pares** de treino e 47 de avaliação (angry 500, neutra 608,
  happy 367, sad 103, surprised 81, angry+shouting 49, scared 22...). Sad, surprised e scared ficam abaixo dos ~200 que
  a pesquisa sugere.
- **Treino v2:** 1.000 passos (~24 épocas), lr 5e-5: **79,3 min, pico de 3,30 GB**. Perda de avaliação 5,16 → 4,81.
- **Ramo sem condição (v3):** na geração o OmniVoice faz CFG entre a previsão com condição (texto, referência,
  instrução) e uma só com os tokens da fala, com escala 2; o adaptador fica ligado também nesse ramo, que v1 e v2 nunca
  treinaram (o processador do pacote não tira a condição de amostra com referência). A v3 manda 10% das amostras sem
  condição (`--sem-condicao 0.1`, a proporção do OmniVoice), com lr 2e-4: **90,2 min, pico de 3,30 GB**; perda de
  avaliação 5,16 → 4,61.

Bancada (`bancada.py`): 127 falas do Malcolm S01E01 (97 com etiqueta do gemma, 30 neutras) em vozes criadas pela
instrução, como as dos personagens; a mesma semente em todas as versões.

| 127 falas | Sem adaptador | v1 | v2 (1.000) | v3 (1.000) |
|---|---|---|---|---|
| Timbre: ECAPA com a amostra (com etiqueta / neutras) | 0,573 / 0,689 | 0,581 / 0,708 | 0,586 / 0,701 | 0,579 / 0,695 |
| Erro de palavras (Speaches) | 6,5% (48 de 744) | 6,2% | 4,6% | 5,8% |
| Tom das falas angry / happy / surprised / sad menos o das neutras (st) | +1,1 / +1,8 / −0,9 / −1,9 | +1,5 / +2,0 / +0,1 / +0,8 | +0,9 / +1,7 / −0,7 / −0,6 | +2,5 / +2,7 / +0,2 / 0,0 |
| emotion2vec nas falas angry: nota de "angry" / "neutral" | 0,00 / 0,55 | 0,01 / 0,47 | 0,05 / 0,52 | 0,05 / 0,33 |

O timbre não muda em nenhuma versão. A v3 é a que mais muda a voz (o tom de raiva e alegria sobe em relação às
neutras), mas também sobe o tom das neutras (+0,7 st) e da tristeza, que devia descer. O emotion2vec quase não acha
raiva na voz gerada em nenhuma versão (a pesquisa já tinha visto que ele não confere com o ouvido em voz sintética).

Dublagem dos 10 min sobre a v21 com a v3 (contêiner à parte, modo `emocao`: o adaptador só nas falas com etiqueta):
99 de 220 falas etiquetadas (happy 20, angry+shouting 19, surprised 12, angry 10, sad 10, whisper 10...), 30,8 min
(vozes novas, sem cache).

| 10 min | v21 | v21 + emoção v3 | Original | Profissional |
|---|---|---|---|---|
| Furos / boca aberta sem voz / voz de boca fechada | 7 / 19% / 24% | 6 / 19% / 25% | — | ~14% / 24% |
| Tom da fala x original (r) / tom do personagem x ator | 0,06 / 2,32 st | 0,10 / 2,34 st | — | 0,72 / — |
| Volume (inclinação) / chrF | 0,31 / 45,3 | 0,37 / 45,0 | — | 0,40 / — |
| emotion2vec: falas neutras (de 150 com 1 s ou mais) / intensidade | 55 / 0,68 | 56 / 0,67 | 35 / 0,77 | 22 / 0,84 |

**Decisão:** as réguas não pioraram, mas o ganho medido é pequeno; a emoção continua **experimental, desligada por
padrão**, até a escuta fala a fala (página com o original e as versões sem adaptador, v2 e v3 em ordem sorteada) e do
trecho de 3 min da v21 com e sem emoção. O adaptador v3 fica no volume (`emocao/v3`); o `docker-compose.yml` continua
apontando para o v1 até a escuta decidir. Usa de novo a voz dos dubladores profissionais, sem consentimento deles: o
usuário foi avisado. Escuta (página fala a fala e 3 min da v21 com e sem emoção, 2026-11-28): "nenhum convence"; no trecho com emoção, "uns cortes no final das frases" em 0:51–0:53,
0:58–0:59, 1:36–1:37 e 1:45–1:46 (falas etiquetadas happy e sad). Nenhuma foi cortada pela lib (mesmo texto e
aceleração da v21): a voz gerada com o adaptador termina mais seca, caindo 12 a 16 dB em 20 ms (em 53,37, 99,32 e
105,43 s), contra 60 a 80 ms na v21. Causa provável, não confirmada:
os recortes do treino terminam a ~0,15 s do fim da fala, e o adaptador aprendeu fins abruptos.
**Não adotados:** os adaptadores v2 e v3 foram apagados (treinados aqui, nada a baixar: os comandos estão em
[scripts/treino/emocao](../scripts/treino/emocao/README.md), com os rótulos do áudio em `dados/treinos/omnivoice/base-v1-v4`). A emoção
continua experimental e desligada, com o adaptador v1 no serviço.

**Emoção na voz, 3ª rodada: recortes terminando em silêncio e mais dois títulos** (2026-11-28; experimental,
`--emocao`). O usuário pôs mais dois títulos DUAL (IT: Welcome to Derry S00E01 e O Sorveteiro, 1 h 56 min) e apontou os
cortes no fim das frases.

- **Causa dos cortes (medida):** os recortes do treino iam até 0,15 s depois da última palavra da transcrição e
  terminavam com a voz ainda soando: últimos 40 ms a −12 dB do nível da fala (mediana dos 4.766; 62% acima de −15 dB).
  Na bancada, as falas com etiqueta terminam a −42 dB sem adaptador e a −17 dB com o v3 (−18 dB com o v1).
- **Recorte novo (`preparar.py`):** o fim de cada fala é o primeiro silêncio depois da última palavra (3 quadros de
  20 ms a −30 dB do nível da fala, até 0,6 s depois ou até a frase seguinte). A voz segue 0,28 s (mediana) além do fim
  que o Whisper marca. Termina em silêncio 49% dos recortes antigos (2.350 de 4.766; com −25 dB, 2.967; com −20 dB,
  3.421); os outros só servem de referência, não de alvo (`fim_limpo`).
- **Dados:** transcrição dos dois títulos novos em 33,5 min; preparo dos 9 títulos (voz separada dos novos, recortes e
  tokens de todos) em 17 min, pico de 5,02 GB: **5.519 falas**, 2.812 terminando em silêncio (Derry 96 de 163, O
  Sorveteiro 366 de 590). Rótulos dos novos: emotion2vec na CPU (~4 min) e entrega pelo `gemma3:12b` (~9 min).
- **Treino v4:** a receita do v3 (rótulo pelo áudio, até 500 pares por classe, lr 2e-4, 10% sem condição), só com alvos
  que terminam em silêncio: **1.140 pares** (angry 323, neutra 389, happy 207, sad 85, surprised 68, scared 20,
  angry+shouting 18: os gritos quase nunca terminam em silêncio), 700 passos (~27 épocas): **53,3 min, pico de
  3,15 GB**; perda de avaliação 5,10 → 4,44 (20 pares).

| 127 falas (bancada) | Sem adaptador | v3 | v4 (350 passos) | v4 (700 passos) |
|---|---|---|---|---|
| Fim da fala: últimos 40 ms contra o nível da fala (com etiqueta) | −42 dB | −17 dB | **−41 dB** | −39 dB |
| Timbre: ECAPA com a amostra (com etiqueta / neutras) | 0,573 / 0,689 | 0,579 / 0,695 | 0,581 / 0,707 | 0,576 / 0,684 |
| Dinâmica de volume (com etiqueta) | 19,2 dB | 18,3 dB | 19,0 dB | 19,2 dB |
| Erro de palavras (Speaches) | 6,5% | 5,8% | **4,8%** | 6,6% |
| Tom das falas angry / happy / surprised / sad menos o das neutras (st) | +1,1 / +1,8 / −0,9 / −1,9 | +2,5 / +2,7 / +0,2 / 0,0 | +0,3 / +2,2 / −0,6 / −1,1 | +0,6 / +1,7 / −0,8 / +0,1 |

O fim seco sumiu e a dinâmica voltou à da voz sem adaptador; o tom da raiva sobe menos que no v3 (menos pares de raiva
e quase nenhum de grito). Dublagem dos 10 min sobre a v21 com o v4 de 350 passos (cache de vozes à parte: a chave do
cache não inclui o adaptador, e a lib reaproveitaria as vozes do v3), 24,5 min:

| 10 min | v21 | v21 + emoção v3 | v21 + emoção v4 |
|---|---|---|---|
| Furos / boca aberta sem voz / voz de boca fechada | 7 / 19% / 24% | 6 / 19% / 25% | 7 / 19% / 24% |
| Tom da fala x original (r) / tom do personagem x ator | 0,06 / 2,32 st | 0,10 / 2,34 st | 0,05 / 2,62 st |
| Volume (inclinação) / chrF | 0,31 / 45,3 | 0,37 / 45,0 | 0,34 / 45,4 |

Na faixa dublada (voz separada da mistura) a régua do fim da fala não distingue as versões (a maior queda em 20 ms
fica entre 10 e 17 dB nas três, também na v21): os cortes só se medem na bancada. **Decisão:** o v4 corrige o fim das
frases na bancada, mas não mostra mais emoção que o v3 nas réguas; continua **experimental, desligado por padrão**. O
adaptador de 700 passos foi apagado.

**Escuta do v4** (2026-11-28, página fala a fala com sem adaptador, v3 e v4, e 3 min da v21 com o v4): "cortes
sumiram"; a emoção "ainda não convence", "mas melhorou um pouco". Em 0:17, "dublou errado": "What are you looking at?"
(angry, shouting) saiu "O que você vê?". Não é do adaptador: nessa rodada a voz gerada passou do tempo que a fala
completa pode usar, a lib pediu a versão curta e o `gemma3:12b` trocou "Que que você tá olhando?" por "O que você vê?";
`AceitarCurta` não recusa verbo trocado ("vê" tem menos de 4 letras e não conta como palavra de conteúdo). Com o v3 a
mesma fala saiu completa, a 1,15×, terminando 0,45 s depois da boca. Na bancada as 97 falas com etiqueta somam 185,9 s
sem adaptador e 197,2 s com o v4 (+6%), mas no relatório as encurtadas caíram de 39 (v3) para 32 (v4). Outras curtas
das mesmas rodadas também mudam o que se diz ("Was lovely." → "Que ótimo!", "Stand up straight." → "Corpo reto.",
"Not on my watch." → "Não, por aqui."): é do encurtamento da dublagem, com ou sem emoção, e não foi corrigido aqui.
**Decisão:** a emoção continua experimental e desligada. O v4 passa a ser o adaptador do serviço (`DUBLADOR_LORA` →
`emocao/v4` no `docker-compose.yml`) no lugar do v1, que termina as falas secas (−18 dB) e foi apagado do volume e de
`dados/treinos/omnivoice/base-v1-v4/lora` (treinado aqui, nada a baixar; os recortes antigos ficaram em
`dados/treinos/omnivoice/base-v1-v4/falas-recorte1`). Desde 2026-11-30 o v4 está no repositório (`modelos/emocao-v4`, 40.411.944 bytes,
SHA-256 `46c73215e2559db5f1420214a8867223a60be6de38b5026b9b8ea7e83e054034`) e o `preparar-ambiente.ps1` o copia para o
volume; os estimadores de acústica de todas as versões (só a v1 em uso) estão em `modelos/acustica-*`.

**Não medido ainda:** tempo de um curso inteiro; escuta da versão com voz única e fundo limpo.

**Timbre igual entre falas: sem sotaque na instrução e melhor de 4 sementes** (2026-11-29, RTX 3060). O usuário ouviu
o timbre e o sotaque do mesmo personagem mudarem de uma fala para outra. Bancada `scripts/treino/emocao/bancada.py`
(19 falas do Malcolm, vozes de homem e mulher clonando a amostra de cada uma, sem o adaptador de emoção). Régua:
"mesma voz" = semelhança ECAPA média entre falas da mesma voz (mais alto, timbre mais estável); "com a amostra" =
ECAPA de cada fala com a amostra do personagem.

| Variante | Mesma voz | Com a amostra | Tempo por fala |
|---|---|---|---|
| `portuguese accent`, 1 geração (padrão anterior) | 0,537 ± 0,122 | 0,667 | ~2,3 s |
| sem sotaque, 1 geração | 0,578 ± 0,105 | 0,684 | ~2,1 s |
| `portuguese accent`, melhor de 4 sementes | 0,595 | 0,715 | ~8,8 s |
| **sem sotaque, melhor de 4 sementes (adotado)** | **0,621 ± 0,106** | **0,713** | 8,2 s |

Pico de VRAM da bancada: 3.438 MiB (só o `dublador`). A melhor de N escolhe, entre as gerações, a de maior ECAPA com a
amostra (o vetor da amostra é calculado uma vez por personagem). Opções `SementesPorFala` (4) e `SotaqueNaInstrucao`
(falso); com `Emocao` ligada o sotaque continua, porque o adaptador foi treinado com ele. Custo: a geração da voz fica
~4× mais lenta.

**Dublagem v22 do Malcolm (10 min) com o timbre novo** (2026-11-29, main 2ec2aad, avaliação automática ligada,
emoção desligada como na v21). `medir.py` e ECAPA na voz separada (falas ≥ 1 s):

| Régua | v21 | v22 | Original | Profissional |
|---|---|---|---|---|
| Furos | 7 | 11 | — | — |
| Boca aberta sem voz / voz de boca fechada | 19% / 24% | 21% / 22% | — | ~14% / 24% |
| chrF / marcas escrita-fala | 45,3 / 16-42 | 45,6 / 16-46 | — | — / 13-43 |
| Volume: inclinação / salto mediano | 0,31 / 1,49 dB | 0,38 / 1,41 dB | — | 0,40 / 1,67 dB |
| Tom: r com a original / personagem x ator | 0,06 / 2,32 st | −0,02 / 0,96 st | — | — |
| Voz acima do fundo | 24,9 dB | 23,1 dB | 15,1 | 17,2 |
| Mesma voz (ECAPA entre falas do mesmo personagem) | 0,582 ± 0,119 | 0,593 ± 0,115 | — | — |
| Avaliador: falas graves / timbre com a amostra / UTMOS | 33 / 0,725 / 3,12 | 21 / 0,775 / 3,12 | — | — |
| Tempo total | 10,1 min | 127,7 min (3 tentativas) | — | — |

Na dublagem inteira a "mesma voz" subiu pouco (+0,011; na bancada +0,08); o timbre perto da amostra subiu
0,725 → 0,775. A 1ª tentativa levou ~58 min (a geração da voz, bem acima dos ~4× previstos); o avaliador reprovou as 3
(nota geral 8,71 / 8,73 / 8,72) e a lib refez a dublagem inteira duas vezes. Pico de VRAM no `nvidia-smi`: 11,8 GB (tudo
o que estava ligado, área de trabalho incluída); só o dublador: não medido. Furos novos logo abaixo de 50% de cobertura
(4:34, 4:42, 9:24) e 8:26 com voz em 18% do tempo: causa não investigada. Depois disso: a semente vencedora de cada
fala fica no cache (as refeitas não geram nem medem as outras sementes de novo) e a avaliação para quando a refeita não
avança (menos falas graves ou nota geral +0,1); o tempo novo: não medido.

Escuta da v22 por fala (2026-11-29): o usuário marcou 0:15, 0:33, 0:51, 2:01, 2:06, 2:07 e 2:32 como "não é a mesma voz
do personagem" e "voz artificial demais". Diagnóstico (ECAPA, vídeo, modelo de idade): cada tempo é a 1ª fala de uma
voz; a 1ª fala tem a semelhança mediana do personagem, então é a voz do personagem toda. Causas: (a) a mesma pessoa
dividida em personagens (Hal falando e Hal gritando/cantando, voz original 0,32 entre os grupos; Kelly em 3, com
"Towel!" em voz de criança; quem fala na videochamada com a família não é o Malcolm, corrigiu o usuário: ali a lib
separou certo), cada um com voz própria; (b) a idade fora da instrução
(Hal: ator estimado em 62 anos, dublado em 40, 5 a 9 semitons acima; estagiária: 24, dublada em 60). Voz artificial:
UTMOS da voz crua do OmniVoice 3,35 (59% abaixo de 3,4), da dublada 3,15; acelerar 1,15× tira 0,14 e 1,25× tira 0,30
(150 vozes do cache); 49% das falas a 1,15× ou mais. O UTMOS da voz separada da profissional e do original nas mesmas
janelas deu 1,93 e 2,22: na voz tirada de filme ele não separa humano de sintético. Corrigido: a idade vai na instrução
(`IdadeNaVoz`). Personagens divididos: em aberto (o ECAPA não junta grito). Pedido seguinte do usuário: "regular o timbre até se aproximar do
original" sem copiar a voz. Feito: `AmostrasPorTimbre` (6 amostras por personagem, fica a de ECAPA mais perto do ator,
sem trocar gênero nem piorar o tom; efeito não medido). Em teste, com a aprovação dele: conversão de timbre (OpenVoice V2)
sobre a voz brasileira gerada. Escuta da v23 (2026-11-29, `IdadeNaVoz`, 97,3 min, 20 falas graves, geral 8,88): "a
conversa de alguns personagens melhorou muito", mas só a Lois melhorou de fato; a voz está "menos ambiente, como falando
no microfone", com som de "assoprado no microfone" ao falar.

| v23 x v22 (10 min) | v22 | v23 |
|---|---|---|
| Tempo total / tentativas | 127,7 min / 3 | 97,3 min / 3 (62 + 17 + 18) |
| Furos | 11 | 10 |
| Tom: r com a original / personagem x ator | −0,02 / 0,96 st | 0,12 / 1,41 st |
| Voz acima do fundo | 23,1 dB | 23,8 dB |
| Cauda 150 ms | −34,6 dB | −36,1 dB (original −29,2) |
| Mesma voz (ECAPA) | 0,593 | 0,595 |
| Avaliador: graves / geral | 21 / 8,72 | 20 / 8,88 |
| Idade dublada (Hal / Lois / estagiária; original 63 / 62 / 23) | 41 / 48 / 42 | 38 / 34 / 50 |

A faixa de idade na instrução quase não muda a voz do OmniVoice (4 sementes, idade estimada da amostra: "male" 29,
"young adult" 31, "middle-aged" 37, "elderly" 38; "female" 30–32 em todas; tom igual): a diferença v22 → v23 é sorteio
da amostra. O ECAPA da voz dublada com o ator fica perto de 0 (outra voz, outra língua) e não serve para escolher a
amostra; `AmostrasPorTimbre` passou a escolher pela idade estimada mais perto da do ator (ECAPA só desempata).

**Velocidade entre falas na v23** (2026-11-29, só leitura do relatório; sílabas por grupos vocálicos, 206 falas). Sílabas/s:
dublagem da lib mediana 6,99 (p10 4,92, p90 8,78, CV 0,22), profissional 6,90 (4,81–9,14, CV 0,25), original em inglês
5,16 (2,65–7,27, CV 0,58). Salto entre falas seguidas do mesmo personagem (|relativo|, mediana / p90 / pares acima de
30%): lib 16,7% / 54,9% / 27,7%, profissional 21,7% / 61,1% / 37,3%, original 27,3% / 84,3% / 48,7%. A lib varia
**menos** que as duas. ~85% da variação vem do ritmo natural do OmniVoice e ~15% do `atempo` (53% das falas no teto de
1,15×). O que difere é o ritmo de cada fala não seguir o do ator (correlação em log 0,24; antes do `atempo`, 0,07): falas
longas a 8–9 sílabas/s ao lado de interjeições curtas espalhadas pela janela ("Sim, sim, sim.", "Não, não, não.").
Pedir a duração ao OmniVoice já foi medido e piora a clareza (8,7–19% de erro de palavras, ver "Sincronia com a boca");
nada mudou no código. Fica para a escuta dizer se o "irregular" é a fala acelerada no teto.

**Personagens divididos na v23** (2026-11-29, `/impressao` no canal central, falas de 1 s ou mais, 15 grupos). Pares
da mesma pessoa (Hal falando x gritando x cantando; Kelly x sussurro x criança de 597 s): centróide ECAPA −0,12 a 0,24,
média par a par −0,12 a 0,16. Pares de pessoas diferentes chegam a 0,26 de centróide (Lois x mulher de 252 s; Malcolm x
homem de 325 s). A idade piora (Hal 63 anos falando, 42 gritando; pessoas diferentes com 1–5 anos de diferença),
diálogo a menos de 1,5 s acontece também entre grupos da mesma pessoa, e quase todo par do elenco está na mesma cena.
Nenhum limiar separa: o que difere nos grupos divididos é o modo de falar (quartil de baixo do tom 116, 208 e 488 Hz no
Hal; 62 Hz no sussurro). Adotado: quem ouve aponta (`--mesmo-personagem`, `PedidoDublagem.MesmosPersonagens`). VRAM do
dublador só com ECAPA + idade/gênero carregados: ~2,0 GB (total da GPU de 983 para 2.972 MiB; por processo o Windows
não mostra).

**v24 para a escuta** (2026-11-29, mesmos 10 min, 1 tentativa, cache de vozes; proposta do microfone por variável de
ambiente: `VolumeVozAcimaDaOriginal` 1, `ReverberacaoSala` 0,40, `NivelSala` −13; `--mesmo-personagem` 5:48=0:07,
7:22=0:07, 2:38=2:33; regra da ponta cortada ligada). 51,4 min; 13 personagens (v23: 15): Hal falando e gritando juntos
(49 falas), Kelly e o sussurro juntos (22 falas); "Towel!" e mais 3 falas seguem num grupo de criança. O canto não
juntou: 7:22 caiu no fim de uma fala do próprio Hal (corrigido depois: vale a fala mais perto de outro personagem).
24 encurtadas (v23: 19), 16 alongadas, 1 cortada; curtas recusadas pela regra nova: não medido (o relatório não mostra).
Avaliador: 25 graves (v23: 20), geral 8,9. Escuta: não feita (superada pela escuta da v37, 2026-12-09). Pico de VRAM por etapa (total da GPU a cada 2 s, ~1 GB da
área de trabalho): adaptação 1ª passada 10.169 MiB; separação 5.290; falantes 5.159; geração da voz 5.160 (27,2 min);
encurtar/alongar (`gemma3:12b`) 11.535; refeitas 5.490; mistura 3.232; avaliação 11.418. Os dois picos acima de 11 GB
são o `gemma3:12b` (sozinho na adaptação e junto do avaliador e do Whisper na avaliação): menos de 1 GB de folga.

Escuta da v24 (2026-11-29): "algumas expressões melhoraram, outras nem parece que teve efeito"; "chiado" e ainda
"não parece natural"; o Hal cantando não deveria ser traduzido. Medido (só CPU):
- **Canto:** a legenda em inglês embutida marca o canto com ♪ (27 legendas nos 10 min: a abertura, 1:45 e o bloco de
  5:57 a 7:25); 23 falas da v24 caíam nelas. A profissional deixa o canto original (envelope da voz pt igual ao do
  inglês, r 0,94; nos diálogos 0,32–0,45). Adotado: `ManterCanto` (frase com metade do tempo ou mais em legenda ♪ não é
  dublada).
- **Chiado:** não é agudo sobrando na fala (acima de 6 kHz contra 300–3000 Hz: original −19,4 dB, profissional −14,4,
  v23 −22,5, v24 −24,2; acima de 10 kHz a lib não tem nada: o OmniVoice gera a 24 kHz). Voz crua, `atempo` e sala não
  mudam o agudo da fala; a cauda da sala era ruído branco (agudo no nível do médio) e a sala da v24 a deixou 4 dB mais
  forte. Adotado: passa-baixas de 4 kHz na cauda (`Sala.CorteCauda`; agudo da cauda −5,2 dB). Equalização e mistura
  com o fundo: não medidas em separado.
- **Naturalidade** (20 falas de voz clara, voz separada; dublada da v23): faixa de tom original 8,2 st, lib 5,9,
  profissional 9,7; intensidade 21,4 / 20,9 / 20,1 dB; curva de tom contra a do ator (DTW): lib −0,08, profissional
  0,16. O que falta é melodia: falas quase planas (2:01 com 3,6 st, ator 10,1; 5:40 com 4,4, ator 13,1). Copiar a
  curva do inglês não é o caminho (a profissional também não segue); próximo passo: escolher entre as sementes a de
  faixa de tom mais perto da do ator.

**v25: conversão de timbre ligada** (2026-11-30, como a v24 mais `ConverterTimbre` Falas, `ForcaTimbre` 0,3 e
`--mesmo-personagem` 7:23=0:07; imagem do dublador do 179b70b com o OpenVoice V2 no volume). `/timbre`: 5,1 s no 1º
pedido (carga), 0,17 s depois, ~0,5 GB. 47,9 min; 12 personagens (o Hal falando, gritando e cantando com 58 falas;
Kelly 22). Avaliador: 35 graves (v24: 25), geral 8,7 (8,9); naturalidade do UTMOS 5,0 na escala da nota (v24: 5,6),
como na bancada. Pico de VRAM: geração + conversão 5.681 MiB, encurtar/alongar 11.654, avaliação 10.594. Escuta (2:00–3:00): "algumas expressões até melhoraram"; os personagens expressivos o bastante, menos a Kelly e o
homem da videochamada (126–167 s), "sem expressão".

**v26: canto mantido, cauda sem chiado e melodia do ator** (2026-11-30, cb2ef03, como a v25 mais `MelodiaDoAtor`;
sem 7:23=0:07, que apontava para o canto). 220 → 195 falas: as 25 em legenda ♪ ficaram com a voz original (a abertura e
o bloco de 5:57–7:25; sobram "I" de 6:01,9 e "Bop." de 6:48,3, entre legendas ♪). Agudo da cauda na mistura (300 ms
depois das falas, acima de 6 kHz contra 300–3000 Hz da fala): original −31,6, v24 −40,8, v26 −40,5 dB (a janela é quase
toda fundo; isolado, o passa-baixas tira 5,2 dB). Faixa de tom (dublada / ator): todas as falas v24 8,70 / 8,72, v26
8,80 / 8,73; as 20 falas de voz clara v24 8,48 / 9,13, v26 9,91 / 9,36. Kelly e videochamada, os dois que o usuário
achou sem expressão na v25: a faixa de tom não está abaixo da do ator (v26: 10,5 / 5,3 e 8,0 / 8,0 st), mas são falas
de 0,3–0,8 s de boca ("Hi Kelly" 0,45 s, "It's Elizabeth" 0,30), aceleradas no teto e passando do fim da boca (+0,10
a +0,69 s); o Hal e a Lois têm falas longas. 26,1 min (vozes quase todas do cache); avaliador 27 graves, geral 8,9.
Escuta: não feita (superada pela escuta da v37, 2026-12-09).

**v27: `FalaCurta` 1,0 s** (2026-11-30, 5ed9f25, a v26 mais a fala curta encurtada na boca). Encurtadas 21 → 54 de
195; no teto de 1,15× 99 → 84; avaliador 35 graves (v26: 27), geral 8,8; 24,4 min. Onde o `gemma3:12b` achou forma curta
boa ("Será que o Jamie vai dar?" → "Jamie vai dar?", "É o seu tom de voz." → "É seu tom.") a fala passa 0,1–0,4 s menos
da boca; errou em "Não tenho medo seu.", "Debaixo." (de "Beneath me") e "Apatia depressiva, eu sinto."; falas de
0,3–0,5 s quase não mudam ("Como está a escola?" segue +0,54 s). Escuta: não feita (superada pela escuta da v37, 2026-12-09); padrão segue desligado.

**v28: ambiente** (2026-11-30, 1069f3a, a v27 mais sala com reflexões a −14 dB, 0,40 s e cauda até 3 kHz, voz 1 dB
mais baixa, `VolumePorCena` e o homem da chamada com `--alto-falante`, curva medida no original). 18,5 min; avaliador
36 graves (v27: 35), geral 8,8. Escuta: não feita (superada pela escuta da v37, 2026-12-09).

**Timbre por personagem** (2026-11-30, voz separada da v27 dos dois lados, cada lado normalizado em 300–3000 Hz;
diferença original − dublada em dB nas bandas 60–150 | 150–300 | 300–1k | 1–3k | 3–6k | 6–8k Hz). Filme todo: −1,3 |
+0,2 | −0,4 | +1,3 | +3,0 | +1,4 (o que o `IgualarTimbre` já corrige). Por personagem, além do filme: Kelly +12,5 | +9,9
| 0,0 | −0,8 | −6,1 | +0,2 (falta grave e sobra agudo); Hal +3,2 | +2,7 | −0,1 | +0,3 | +5,2 | +4,5 (abafado); estagiária
+10,8 | +4,5 | −0,3 | +0,5 | +6,0 | +10,8; Craig +4,0 | +0,7 | −0,1 | +0,5 | +3,3 | +3,3; chamada −4,5 | −0,6 | 0,0 | +1,2 |
−2,2 | +2,0; Lois +0,6 | −2,7 | −0,4 | +1,8 | −0,7 | −2,9; Malcolm já bate (até 1,9). O meio bate em todos (desvio entre
personagens 0,2–0,8 dB); grave e agudo variam 3,9–5,8 dB. Na lib atrás de `TimbrePorPersonagem` (desligado), até ±9 dB,
só com 5 s de fala. Voz da chamada no original: −14 a −24 dB abaixo de 200 Hz (o Hal −6 a −13), agudo caindo desde
2 kHz (−15 dB em 4 kHz contra −8 do Hal), sem marca de codec nem compressão, sala seca (cauda −27 dB em 50 ms; a dublada
−18,5). Escuta: não feita (superada pela escuta da v37, 2026-12-09).

**v28b: timbre por personagem** (2026-11-30, 5ee3d21, a v28 mais `TimbrePorPersonagem`). 16,4 min; avaliador 34 graves
(v28: 36), geral 8,8. Diferença por personagem além do filme (mesmas bandas, v28 → v28b): Kelly +12,5 | +9,9 | … | −6,1 |
+0,2 → +8,4 | +3,9 | −0,2 | −0,5 | −5,1 | −6,0 (grave melhor; 6–8 kHz passou do ponto); Hal +3,3 | +2,8 | … | +4,7 | +5,1 →
quase igual; estagiária +10,8 | +4,5 | … | +6,0 | +10,8 → +4,5 | +5,3 | … | +5,4 | +9,8; chamada (com `--alto-falante`) v27
−4,5 | … | +2,0 → v28 +6,7 | +1,5 | … | +1,3 | +6,8 → v28b +4,3 | −0,1 | … | −1,3 | +6,4: a curva fixa passou do ponto
(agora a medida do personagem vale mais que ela). Desvio entre personagens 4,9 | 3,7 | 0,1 | 0,8 | 3,9 | 4,1 → 3,0 | 2,5 |
0,4 | 1,4 | 3,4 | 5,0; resíduo médio 2,8 → 2,5 dB. Voz acima do fundo por cena (original | v27 | v28 | v28b, dB): chamada
29,9 | 37,0 | 37,0 | 36,5; família 32,7 | 36,2 | 22,9 | 24,4; Kelly 33,6 | 40,3 | 38,0 | 34,4; loja 24,0 | 30,2 | 28,0 |
28,4; festa 32,4 | 36,3 | 33,2 | 34,6. A família passou do ponto porque 2:01–3:26 virou uma cena só no volume por cena;
agora cena de mais de 30 s é cortada na maior pausa. Escuta: não feita (superada pela escuta da v37, 2026-12-09).

**v28c** (2026-11-30, eb2c023, a v28b com o corte de cena longa e o timbre do personagem no lugar da curva do
alto-falante). 15,9 min; avaliador 36 graves, geral 8,8 (v28c0, igual sem `TimbrePorPersonagem`: 39 graves). Chamada
além do filme +4,3 | −0,1 | −0,2 | +2,7 | −1,3 | +6,4 → −1,4 | +3,1 | +0,7 | −2,3 | −3,5 | +1,6 (o grave não sobra mais);
Kelly e Hal quase iguais à v28b; desvio entre personagens 3,4 | 2,3 | 0,4 | 1,2 | 3,7 | 4,5, resíduo médio 2,4 dB. Por
cena, a família segue 8 dB abaixo e a chamada 7 dB acima do original: as falas das duas se alternam sem pausa de 1 s,
então o corte não as separa (daí `VolumePorPersonagem`). Achados na voz guardada: o OpenVoice (`ConverterTimbre`) corta
tudo acima de 8 kHz (8–10 kHz de −31 a −34 dB em relação a 300–3000 Hz no OmniVoice para −68 a −72 dB depois da
conversão), o que nenhuma equalização devolve; no Hal a equalização do personagem tirou 2 dB de 3–6 kHz onde faltavam
4,5 (causa em investigação, ver `<saída>.ajustes.json`); em 1–3 kHz todos ficam 3 a 5 dB abaixo do original antes
da equalização do filme. Escuta: não feita (superada pela escuta da v37, 2026-12-09).

**v28d** (2026-11-30, 90ca5c2, a v28c mais `VolumePorPersonagem`). 16,0 min; avaliador 35 graves, geral 8,8. Volume
dado: Kelly +3, Lois +0,8, estagiária −2,1, chamada −4,2, Craig +3,6 dB (Hal e Malcolm abaixo de 0,5). Voz acima do fundo
(original | v28c | v28d, dB): chamada 29,9 | 36,7 | 34,7; família 32,7 | 24,7 | 22,4; Kelly 33,6 | 33,9 | 34,0; loja
24,0 | 26,5 | 28,2; festa 32,4 | 34,0 | 35,1. Timbre calculado: quase todos com +2 a +3 dB em 1–3 kHz e −1,2 a −1,7 em
3–6 kHz (o Hal −1,2 em 3–6 kHz, onde faltavam 4,4): viés de comparar cada personagem com a original sem tirar o filme e
de normalizar com a banda acima de 6 kHz, vazia na voz convertida. Corrigido: o personagem passa a corrigir só o que
difere do filme, normalizado em 300–3000 Hz e até 6 kHz. Escuta: não feita (superada pela escuta da v37, 2026-12-09).

**v28e** (2026-11-30, e7bd046, a v28d com o timbre por personagem relativo ao filme). 16,1 min; avaliador 36 graves,
geral 8,8. Kelly além do filme: 6–8 kHz −5,4 → −0,3 (corrigido), grave +10,5 (a lib dá +9, no limite); Hal igual (+4,8 em
3–6 kHz pela voz separada; pela medida da lib ele já bate com o filme, então recebe ~0); resíduo médio 2,3 dB. Ganho das
cenas em 2:01–3:26 entre −3,6 e +0,5 dB. A "família 10 dB abaixo" das v28–v28d era da régua "voz acima do fundo": com as
reflexões da sala, o Demucs leva a parte molhada da voz para o fundo (fundo da cena quieta −56 a −61 dB contra −64 a −72
no original), enquanto a voz da Lois fica em −35 a −37 dB (original −35 a −40) e a do filme em −31,0 (original −31,1).
Essa régua só compara bem até a v27. Escuta: não feita (superada pela escuta da v37, 2026-12-09).

**Bancada de timbre** (2026-11-29, 6 personagens, 5–8 falas pt cada, clonando a amostra; base = escolha da v23,
opção 1 = `AmostrasPorTimbre` 6 pela idade). Idade nas falas clonadas (ator → base → opção 1): Hal 63 → 29 → 29 (mesma
amostra), Lois 62 → 28 → 29, estagiária 23 → 29 → 27, Malcolm 46 → 42 → 42, chamada 44 → 36 → 33, Kelly 36 → 27 → 29.
"Mesma voz" 0,02 a 0,06 menor na opção 1; tom até +0,9 st; UTMOS igual (3,85–4,06); tudo detectado como português, erro
de palavras 0–7%; ECAPA com o ator perto de 0. O OmniVoice com esta fine-tune não gera voz de 60 anos nem pela instrução
nem pela semente (as 6 sementes do Hal saíram com 29–47 anos). `AmostrasPorTimbre` volta a 1. Conversor de timbre
OpenVoice V2 (MIT, 131 MB) convertendo cada fala pt
para o timbre do ator (referência: voz original separada; tau 0,3): ECAPA com o ator −0,01 → 0,12 (média), idade Hal
29 → 39 e Lois 28 → 44 anos, tudo ainda detectado como português (erro 0–6%); UTMOS 3,96 → 3,42, mesma voz 0,72 → 0,64,
Lois −4,7 st (abaixo da atriz), Malcolm 42 → 32 anos (ator 46). VRAM: pico de 475 MiB (cabe com o dublador);
0,07–0,14 s por fala. Escuta: não feita (superada pela escuta da v37, 2026-12-09). A medir: tau menor, converter só a amostra do personagem, corrigir o tom. Na lib atrás de `ConverterTimbre`
(`Amostra` ou `Falas`, desligada por padrão; serviço `dublador`, `POST /timbre`, `DUBLADOR_OPENVOICE`). Escuta (2026-11-29): "melhorou muito o timbre, mas tem alguns que podem ser melhorados ainda".

### Linha de base da arquitetura de áudio (Fase 0, 2026-11-30)

Antes de trocar o pós-processamento acústico por modelos (revisão da arquitetura de áudio, aprovada em 2026-11-30), a
v28e (commit c81d553) foi medida em três conjuntos com as réguas de [scripts/medir](../scripts/medir/README.md), que
medem voz e fundo **separados** (a razão voz/fundo engana com a sala ligada). Conjuntos: **Malcolm S01E01** (10 min,
validação) e os testes nunca vistos **Welcome to Derry S00E01** (5:00–15:00) e **Superman 2025** (20:00–30:00), dublados
com a configuração da v28e e sem dicas manuais. **Derry e Superman ficam fora de qualquer treino do pós-processamento
acústico** (estimador de acústica e o que vier dele); observação: os dois já estão em `dados/treinos/omnivoice/base-v1-v4` e entraram no
treino do adaptador de emoção v4 (desligado por padrão). Cópias da v27, da v28e e dos três conjuntos (mídia, relatórios,
medidas) em `F:\Projeto\transcritor-lib\dados\conjuntos\referencias` (fora do repositório).

| Régua (v28e) | Malcolm: original / profissional / lib | Derry | Superman |
|---|---|---|---|
| 3–6 kHz da voz no filme (dB contra 300–3000 Hz) | −15,7 / −12,9 / −19,0 | −14,2 / −12,2 / −15,5 | −17,4 / −17,1 / −18,6 |
| 60–150 Hz | −12,2 / −17,2 / −8,7 | −1,6 / −6,9 / −3,6 | −13,7 / −14,0 / −12,2 |
| cauda 50 e 150 ms (dB) | −23,1 e −29,2 / −24,2 e −34,3 / −19,1 e −30,1 | −27,1 e −34,8 / −24,7 e −34,9 / −21,9 e −32,3 | −20,1 e −28,0 / −20,2 e −28,3 / −19,9 e −32,2 |
| RT60 estimado (s) | 0,98 / 0,60 / 0,55 | 0,78 / 0,59 / 0,58 | 0,75 / 0,74 / 0,49 |
| começos secos por minuto | 23,8 / 25,5 / 17,7 | 20,7 / 26,5 / 14,8 | 3,8 / 13,8 / 11,2 |
| voz por fala − original, mediana (p10 a p90), dB: profissional; lib | −0,1 (−3,4 a 4,7); 1,4 (−1,2 a 5,4) | −1,2 (−4,8 a 4,0); 1,1 (−1,8 a 6,9) | 2,6 (−1,4 a 7,3); 1,6 (−0,7 a 6,0) |
| fundo fora das falas (dB) | −38,6 / −39,8 / −38,6 | −40,2 / −41,2 / −40,5 | −42,3 / −43,1 / −42,4 |
| sincronia, início e fim a menos de 0,1 s: profissional; lib | 64% e 63%; 65% e 61% | 62% e 56%; 74% e 46% | 79% e 65%; 57% e 49% |

Leitura: a lib fica mais escura que o original em 3–6 kHz nos três (1 a 3 dB; a profissional fica igual ou mais clara),
com a cauda mais cheia em 20–50 ms e mais curta em 150 ms (a sala sintética é igual em todo filme: RT60 0,49–0,58 s
contra 0,75–0,98 do original), e o fim das falas sai da boca com mais frequência nos títulos novos (46–49% a menos de
0,1 s, a profissional 56–65%). O nível da voz por fala fica perto do da profissional.

### Personagem e sentido pela cena (2026-11-30): medido, não adotado

Escuta da v29 do Malcolm: "toalha" (2:32) com voz de ninguém, a Kelly estranha e 2:01 ("…começando a entender") estranha.
Conferido no vídeo (`quadros.py`): "Towel!" é da Kelly, mas foi para um personagem de 4 falas de 3 pessoas (a Kelly em
2:32, o Hal em 5:54–5:55 e uma menina em 9:57), cuja voz veio da fala da menina; "All right ×3" (2:32,8) e "And I also do
depressed apathy" (9:59) foram para a Kelly sem ser dela (semelhança 0,56 e 0,45 com ela). 2:01 é tradução errada
("thin out" → "entender") que a avaliação marcou, mas a nova tentativa não retraduz.

- **Falas curtas para o personagem mais parecido da cena** (simulado com a impressão de cada fala, sem dublar): 10
  falas de menos de 1 s em grupos pequenos espalhados mudariam; 2 certas ("Towel!" → Kelly, "No, no." → Hal), 1
  provável, 4 erradas ("Three…" e "Bop." → Kelly, "Hal, please." e "I am stood straight." → Hal) e 3 sem conferência.
  Em fala de menos de 1 s a impressão de voz não decide quem fala. Não adotado.
- **Traduzir de novo com o `gemma3:12b`** (com e sem a imagem): ver a tabela de tradução em "Modelos testados". Não
  adotado.
- **Contorno final do tom** contra o do ator (2:01): a atriz sobe no fim (+4,0 st, ironia), a profissional fica reta
  (−0,1) e a v29 desce (−2,3), com um pico de +7,6 st no meio; seguir o fim da atriz deixaria a fala com cara de
  pergunta. Não adotado.
- **Quem fala pelo vídeo, teste isolado (2026-11-30, aprovado pelo usuário, fora da lib):** YuNet
  (`face_detection_yunet_2023mar.onnx`, OpenCV Zoo, MIT, 232.589 bytes, SHA-256
  `8f2383e4dd3cfbb4553ea8718107fc0423210dc964f9f4280604804ed2552fa4`) em 640×360 a 25 quadros/s, trilhas por
  sobreposição dentro de cada cena, Light-ASD (github.com/Junhua-Liao/Light-ASD, MIT, `pretrain_AVA_CVPR.model`,
  4.175.289 bytes, SHA-256 `d44bc3ea7baa8e0946fa3921311714a630ed8b90a1928fab0dbe30d918909317`) e facenet-pytorch 2.6.0
  (MIT; `20180402-114759-vggface2.pt`, 111.898.327 bytes, SHA-256
  `281cebca8662831adb987a874bdcb36e73f5b1c6dc5ee5878f305e985625d99b`) para agrupar os rostos (cosseno ≥ 0,55), num
  contêiner à parte (`F:\Projeto\transcritor-lib\dados\testes\asd`, imagem `teste-asd:1` sobre a do medidor). Nos 10 min do Malcolm: 15.000
  quadros, 160 cenas, 484 trilhas de rosto, 64 grupos; 7,6 min no total (rostos 3,8 min na CPU, recortes 1,5 min,
  Light-ASD 2,0 min, facenet 16 s); pico de VRAM 316 MiB no Light-ASD e 140 MiB no facenet (a GPU inteira foi de
  1,1 a 3,1 GB com o contexto do CUDA). Em 140 das 195 falas um rosto na tela está falando (pontuação > 0); nas 137 cujo
  grupo de rosto tem personagem, 130 concordam com a v29 (curtas: 45 de 48). Das 7 discordâncias conferidas no vídeo, o
  vídeo erra pelo menos 3 ("Thank you, Craig." e "Hal, thank you." da Lois foram para o Hal, que estava de frente; um
  rapaz foi para o grupo do Hal) e 2 ficam sem conferência. Os casos difíceis da escuta não se resolvem: "Towel!" (a
  Kelly entra com a mão nos olhos, pontuação −2,1), "All right ×3" (fora da tela), "Stand up straight." a "Three…"
  (5:52,9–5:55,7, cena de grupo, todas negativas), "Bop.", "Hal, please." (−0,01), "Just" (9:53) e 9:59 (sem rosto);
  só 9:57 tem o rosto da menina falando (grupo próprio). **Não integrado:** os erros que sobram são justamente falas de
  quem não está de frente ou está com a boca coberta. Amostra de 20 falas comuns conferidas no vídeo: não feita (a
  concordância com a v29 vale como conferência cruzada, não como verdade).
- **Próximo passo proposto, ainda não aprovado:** quem fala pelo vídeo, com detector de rosto YuNet (OpenCV, MIT,
  < 1 MB), Light-ASD (CVPR 2023, MIT, ~1 M de parâmetros, mAP 94,1 no AVA-ActiveSpeaker) e agrupamento dos rostos por
  identidade (ex.: facenet-pytorch, MIT), com a impressão de voz para fala fora da tela. VRAM e tempo não medidos
  (estimativa da pesquisa: < 0,5 GB com o YuNet, sozinho na GPU; 3 a 6 min para 10 min de vídeo). Detalhes em
  [dublagem.md](dublagem.md), "Próximo passo: quem fala pelo vídeo".

### Estimador de acústica (Fase 1, 2026-11-30): treinado, ainda não integrado

CNN pequena ([scripts/treino/acustica](../scripts/treino/acustica/README.md)): log-mel de 1 a 4 s de voz separada (24 kHz)
→ parâmetros do **canal**, e não de quem fala: ganho em 60–150, 150–300, 1–3k, 3–6k e 6–10k Hz (relativo a 300–1000 Hz),
corte baixo e alto (telefone/computador), RT60 e nível da cauda. Treino autossupervisionado, sem baixar nada: 4,55 h de
voz (4.821 vozes secas do cache do OmniVoice + 3.011 falas da dublagem profissional de Malcolm E02–E04, Mortal Kombat 2,
Quando o Céu se Engana e Sorveteiro) passam por canais sorteados (equalização, telefone, alto-falante, sala com
reflexões, codec, ruído). 1,25 mi de parâmetros, 4,9 MB; 30 mil passos (lote 64) em 46,8 min na RTX 3060, pico de 1.675 MiB;
8,4 ms por fala de 4 s em CPU. Imagem do avaliador (torch, torchaudio, scipy), nada novo.

**Sintético retido** (vozes que o treino não viu: Truque de Mestre 3 + 10% do cache; 2.000 canais sorteados): erro mediano
(p90) por banda 2,7 (8,2), 1,9 (6,1), 1,5 (4,3), 1,9 (5,4) e 2,8 (7,7) dB; corte baixo detectado em 88% e corte alto em
97% (erro mediano 0,03 e 0,01 oitava); RT60 0,014 s (p90 0,066); nível da cauda 0,6 dB (p90 2,4).

**DUAL, sem rótulo** (a mesma fala no original e na dublagem profissional, que o estúdio casou na acústica; voz separada
nos dois): a diferença inglês × português por personagem (mediana das falas dele) fica menor no estimador que na medida
direta do espectro na maior parte das bandas, porque a medida direta carrega o timbre de quem fala. Por fala, a
concordância das bandas é fraca (r 0,0 a 0,44), e o RT60 (r 0,29–0,49) e os cortes (r até 0,79) concordam melhor.

| Diferença inglês × português por personagem (mediana) | 60–150 | 150–300 | 1–3k | 3–6k | 6–10k | RT60 / cauda |
|---|---|---|---|---|---|---|
| Malcolm E01 (validação, 9 personagens): estimador · direta | 1,1 · 3,9 | 0,7 · 1,7 | 1,4 · 1,7 | 2,5 · 5,2 | 2,9 · 5,4 | 0,1 s · cauda 2,3 contra 2,5 dB |
| Welcome to Derry (teste, 5) | 0,8 · 4,2 | 2,5 · 2,7 | 1,5 · 1,2 | 2,3 · 2,1 | 0,6 · 1,4 | 0,1 s · 3,8 contra 4,2 dB |
| Superman (teste, 4) | 1,5 · 2,3 | 3,5 · 1,7 | 1,4 · 2,0 | 3,1 · 2,7 | 5,9 · 5,9 | 0,2 s · 2,5 contra 1,5 dB |

Casos fixos (Malcolm E01, personagem menos os outros): **Hal**: a medida direta vê +8,3 dB em 60–150 Hz (a voz dele); o
estimador vê o canal dele como o dos outros (−1,1 a +2,6 dB em todas as bandas), que é o esperado: o brilho e o grave são do
ator, não da sala. **Videochamada**: corte baixo detectado em 4 das 5 falas (163–206 Hz) e corte alto em 1 (8,1 kHz); grave
−4,6 dB e 3–6 kHz −2,4 dB contra os outros (a medida direta: −13,5 e −6,3, com a voz dele junto). Ganhos de timbre da v28e
por personagem contra o estimador: r −0,34 a 0,57 por banda (a v28e mede voz e canal juntos).

Leitura: aprendeu bem o sintético e transfere a sala e os cortes, mas as bandas ainda variam fala a fala na voz real
separada (resto de música no Demucs, voz que muda de esforço). Próximo passo antes de integrar: treinar também com a voz
passada pelo separador e com o par inglês × português dos títulos de treino como sinal de concordância, e usar a mediana
por cena ou personagem em vez da fala sozinha.

**v2 (2026-11-30, a partir da v1; 15 mil passos, lote 64, lr 5e-4, 41,0 min, pico de 3.174 MiB, 8,3 ms por fala em CPU).**
Três mudanças:
- metade dos exemplos já passados pelo separador: 4 mil sintéticos misturados a fundo real dos títulos de treino (voz/fundo de −5 a 15 dB) e separados pelo Demucs, mais mil retidos;
- concordância inglês × profissional como perda (peso 0,5), com 1.174 pares de falas dos 6 títulos de treino (20 min de cada);
- mediana por cena na validação.

Sintético retido (erro mediano, v1 → v2):
- voz limpa: bandas 1,4–3,2 → 2,6–3,8 dB; cauda 0,8 → 6,4 dB; RT60 0,016 → 0,09 s;
- voz separada pelo Demucs: bandas 2,4–4,5 → 3,1–4,8 dB; RT60 0,27 → 0,19 s; cauda 10,1 → 9,1 dB; corte alto detectado 72 → 85%.

Na voz separada, nem a v1 nem a v2 recuperam a sala: o Demucs tira a reverberação da voz, e o RT60 previsto por personagem fica constante nos títulos reais (desvio 0,0 s).

DUAL: a diferença inglês × português caiu muito (Malcolm por cena, 3–6 kHz: 1,64 → 0,31 dB; Superman 3,69 → 0,85), mas a correlação por fala não subiu (r de −0,13 a 0,47). O desvio das bandas entre personagens também caiu (Malcolm, 60–150 Hz: 2,2 → 0,3 dB; 3–6 kHz: 1,7 → 0,4). Ou seja: a concordância veio de a v2 prever quase o mesmo canal para todos (perda de pares forte demais), não de medir melhor.
- Hal: dentro de ±0,5 dB dos outros. Seria o comportamento certo, mas está explicado pelo mesmo achatamento.
- Videochamada: corte alto detectado nas 5 falas (6,1–10,3 kHz) e corte baixo em 4 (137–273 Hz). Melhor que a v1 nos cortes, mas as bandas perderam o grave cortado (−0,1 dB contra −4,6 na v1).

Conclusão: a v2 não substitui a v1 nas bandas; nenhuma das duas mede a sala na voz separada. Para uma v3:
- a sala e o aparelho devem ser estimados na mistura original da fala (canal central, onde a reverberação está), não na voz separada;
- a concordância inglês × profissional deve entrar como contraste (a mesma cena mais perto que cenas diferentes), que não premia prever constante.

**v3 (2026-11-30, dois modelos a partir da v1).** Sala e aparelho treinados na **mistura** (voz com o canal sorteado + fundo
real dos títulos de treino, 90% dos exemplos; 15 mil passos, 22,0 min, pico de 1.675 MiB). Bandas na voz separada com
**contraste** inglês × profissional (InfoNCE, peso 0,1; 8 mil passos, 23,1 min, pico de 3.174 MiB). Os dois têm 4,9 MB e
8–9 ms por fala em CPU. Validação em `validar_v3.py` (cada modelo na voz separada e na mistura original) e em
`falsos_cortes.py`.

| Critério | v1 | v2 | v3 sala (mistura) | v3 bandas (contraste) |
|---|---|---|---|---|
| Retido limpo, erro mediano das bandas (dB) | 1,5–2,8 | 2,6–3,8 | 1,6–3,0 | 2,9–15,7 |
| Retido limpo, RT60 / cauda | 0,014 s / 0,6 dB | 0,09 s / 6,4 dB | 0,025 s / 0,8 dB | 0,06 s / 2,3 dB |
| Retido misturado, RT60 / cauda | — | — | 0,08 s / 1,5 dB | — |
| Malcolm, por cena \|inglês − português\| 3–6 kHz (voz) | 1,6 | 0,3 | 4,2 | 2,3 |
| Malcolm, desvio entre personagens 60–150 Hz: inglês / profissional | 2,1 / 1,5 | 0,3 / 0,8 | 3,4 / 1,7 | 4,4 / 3,0 |
| RT60 por cena (mistura): r inglês × profissional, Malcolm / Derry / Superman | 0,04 / 0,51 / 0,57 | 0,47 / 0,35 / 0,81 | −0,03 / −0,55 / 0,34 | 0,44 / 0,74 / 0,41 |
| RT60 mediano previsto nas cenas reais (mistura) | 0,29–0,35 s | 0,21–0,28 s | 0,04–0,20 s | 0,28–0,32 s |
| Hal menos os outros (bandas, voz) | −1,5 a +2,6 dB | ±0,5 | −0,9 a +2,1 | −2,6 a +4,0 |
| Videochamada: falas com corte (mistura) / outros personagens com corte | 5/5 / 1 de 110 | 4/5 / 2 de 110 | 5/5 / 7 de 110 | — |
| Videochamada: grave 60–150 Hz menos os outros (mistura) | −4,8 dB | −0,4 | −10,8 | −15,9 |

Leitura:
- **Bandas**: só a v1 cumpre o retido limpo e mantém o desvio entre personagens no tamanho do da profissional (Malcolm
  60–150 Hz: 2,1 contra 1,5). A v2 achata e o contraste da v3 destrói a calibração (60–150 Hz com 15,7 dB de erro).
- **Sala**: nenhuma versão acompanha o RT60 da profissional nas cenas reais de forma estável (r de −0,55 a 0,81
  conforme o título) e as medianas previstas (0,04–0,35 s) ficam longe das medidas no original (0,75–0,98 s pela cauda da
  voz). A sala sintética do treino não cobre a das cenas reais.
- **Aparelho**: a v1 na mistura original marca as 5 falas da videochamada e 1 de 110 falas dos outros personagens (a
  v3 sala marca as 5, mas 7 dos outros; a v2, 4 e 2).

Recomendação desta rodada: integrar só a **detecção de aparelho** (v1 na mistura original; corte baixo acima de 150 Hz
ou alto abaixo de 9 kHz na maioria das falas do personagem), no lugar de `--alto-falante`, com o filtro feito dos cortes
estimados para aquele personagem. Bandas, sala e volume continuam como estão até um estimador passar nos critérios.

Integrado em 2026-11-30: `POST /acustica` do dublador (CPU, pesos de 4,9 MB copiados na imagem) recebe a mistura
original de cada fala de 1 s ou mais (até 4 s + 0,3 s, canal central, 24 kHz) e devolve os cortes; a lib marca o
personagem com a maioria das falas cortadas (e pelo menos 2) e aplica a todas as falas dele um passa-altas de 2 polos no
corte baixo mediano (se acima de 150 Hz) e dois passa-baixas de 2 polos no corte alto mediano (se abaixo de 9 kHz), no
lugar da equalização por personagem. O `--alto-falante` e a curva fixa de notebook saíram. No serviço, falas da
videochamada deram cortes 157/11648, 40/8993, 240/8543 e 197/11559 Hz (iguais aos da validação offline) e uma do Hal
~40/11900 Hz (probabilidade de aparelho ~0,06).

v29 do Malcolm (2026-11-30; configuração da v28e sem `--alto-falante`, commit bcb3a1c; 19 min): só o personagem da
videochamada (5) saiu com aparelho, cortes 239 Hz / 10228 Hz (só o passa-altas entra: o agudo fica acima de 9 kHz). Por
fala, na mistura original (falas de 1 s ou mais): 4 de 5 da videochamada marcadas ("It's fine, but I'm really sorry"
deu 40/9188 Hz, por pouco) e 1 de 110 dos outros personagens (9:59,8, do personagem 1, que não chega à maioria das 6 dele: nenhum
personagem marcado por engano). Banda da voz da videochamada além do filme (60–150 | 150–300 | 300–1k | 1–3k | 3–6k |
6–8k, dB): original −11,7 −4,3 +0,5 −1,3 −4,8 −8,7; v28e (curva fixa) −9,2 −4,6 −0,2 +0,5 +0,0 −8,8; v29 −16,9 −4,3 +0,5
−2,6 −0,2 −8,4. Diferença média para o original: v28e 1,7 dB, v29 1,9 dB: acerta 150 Hz–1 kHz, corta grave demais
(−5,2 dB em 60–150) e, como a v28e, não tem a queda de 3–6 kHz do original. Os outros personagens, cauda (RT60 0,51 s
contra 0,55), nível da voz (+1,3 dB contra +1,4), sincronia e furos (0 contra a legenda) ficaram como na v28e. Avaliação
automática: 35 graves (v28e: 36), geral 8,8. Escuta (2026-11-30): 2:01 ("…começando a entender") "segue estranha",
"toalha" com voz de nenhum personagem e a Kelly "estranha, não parece sincronizado" (causas em "Personagem e sentido
pela cena").

v30 do Malcolm (2026-11-30; v29 + sussurro pela medida da voz original, commit d7ed969, com as 3 tentativas padrão; 59
min): a avaliação passou de 35 falas graves (v29, 1 tentativa) para 19 (geral 8,8 → 8,8 → 8,9 nas tentativas); 15 falas
mudaram de texto nas tentativas (encurtadas que voltaram a completas: "O que você vê?" → "Que que você tá olhando?",
"Jamie vai dar?" → "Será que o Jamie vai dar?"); 2:01 continua grave (tradução). Sussurro: 2 falas (2:37,9 "Okay, let's
tidy up." da Kelly e 4:08,2 do personagem 4; a "Three…" de 5:55,7 não, porque o personagem 6 tem só 4 falas e vale o
normal da mídia). Efeito medido pequeno: a fração vozeada da voz dublada em 2:37,9 caiu de 0,88 para 0,81 (original
0,65; sussurro de verdade fica abaixo de 0,3) e o nível ficou igual (−2,0 dB do normal contra −2,2; original −17,9),
porque o ganho de intensidade compensa a voz gerada mais baixa. Réguas v29 → v30 (`medir.py`): furos 13 → 12 (6 de
cobertura parcial, 5 com a fala dublada quase sem som de voz, 1 sem fala: "Bop." em 6:47,9), chrF 45,4 → 45,5, volume
0,70 → 0,68, tom r 0,01 → 0,03, tom do personagem x ator 1,63 → 1,47 st, timbre 1-3k/3-6k/6-8k −8,8/−13,6/−16,2 →
−8,8/−13,5/−16,1, voz acima do fundo 15,4 → 15,2 dB, cauda −13,6/−19,4/−25,4/−31,1 → −13,5/−19,3/−26,2/−31,1. Escuta: não
feita.

Escuta da v30 (2026-11-30): 2:01 resolvido ("resolvemos o erro da fala"; o texto é o mesmo, mudou a voz da 2ª/3ª
tentativa: pico no meio da frase +7,6 → +5,6 st, fim −2,3 → −4,3 st, faixa de tom 12,8 → 11,8 st, perto da profissional
11,2, e aceleração 1,18× → 1,10×). Sobra: "a risada do cara do início não bate com a voz" (o Malcolm, entre 0:49 e 1:46: as risadas de 1:22,6–1:23,3
e 1:39,5–1:40,6, "[chuckles]" na legenda SDH, ficam fora das falas e `ManterSomSemFala` mantém o som original nelas;
na v30 o nível da voz separada nessas janelas é igual ao do original, quadro a quadro: é a risada do ator, com o timbre
dele, logo depois da voz dublada) e "as vozes
parecem fechadas, como se fosse em um microfone gravado, acho que está ecoando". Medido: a voz gerada pelo OmniVoice
pt-BR não tem nada acima de 8 kHz (8–10 e 10–12 kHz a −46 e −60 dB do 1–3 kHz na trilha da voz; o cache inteiro igual,
então não é o conversor de timbre), contra −19 e −23 dB na voz original; na mistura da v30, 8–10 kHz a −28 dB contra −19
do original e −11,5 da profissional; o médio-grave (150 Hz–1 kHz) da voz dublada fica 6 a 7 dB acima do da original nas
falas de 14 a 44 s (contra 1–3 kHz); a cauda 20/50 ms fica 3 a 4 dB acima da original (sala com reflexões). Trechos de
comparação montados como a lib mistura (`F:\Projeto\transcritor-lib\dados\dublagens\versoes\v30\comparacao`, 14–44 s): atual, sem as
reflexões, sem sala, com agudos (a faixa de 4–8 kHz da voz copiada 4 kHz acima, −6 dB: 8–10 kHz de −49 para −19 dB),
agudos + médio-grave −5 dB, e isso sem reflexões; e para a risada (79–101 s), a v30 e a risada do ator passada pelo
conversor de timbre do serviço (`POST /timbre`, OpenVoice V2) com a voz dublada do Malcolm como referência
(`F:\Projeto\transcritor-lib\dados\dublagens\versoes\v30
isada`). Escuta (2026-12-01): o usuário escolheu "sem as reflexões" (nem os agudos nem o médio-grave mais baixo); a opção
`ReflexoesSala` (desligada por padrão, ligada só nas rodadas v27–v30) saiu da lib.

v31 do Malcolm (2026-12-01; v30 sem as reflexões de parede, commit e5c12b1, 3 tentativas; 63,7 min): 20 falas graves
(v30: 19), furos 12 (12), chrF 45,5 (45,5), volume 0,76 (0,68), tom r 0,06 (0,03), tom do personagem x ator 1,77 st
(1,47), timbre 1-3k/3-6k/6-8k −8,9/−13,8/−16,2 (−8,8/−13,5/−16,1), voz acima do fundo 15,2 dB (15,2), cauda
20/50/100/150 ms −13,5/−19,7/−25,3/−31,2 dB (v30 −13,5/−19,3/−26,2/−31,1; original −16,3/−23,1/−28,5/−29,2). A régua da
cauda (níveis 20 a 150 ms depois do fim de cada fala, em quadros de 10 ms, na voz separada) quase não muda sem as
reflexões (7 a 34 ms, de −9 a −15 dB): o excesso de 3 a 4 dB em 20–50 ms vem da cauda da sala (`NivelSala` −14 e
`ReverberacaoSala` 0,40 nas rodadas), não delas; o que o usuário ouviu de diferente nas reflexões não aparece nesta
régua. Escuta: não feita (superada pela escuta da v37, 2026-12-09).

Risada e grito do original com o timbre da voz dublada (2026-12-01): na comparação da v30 o usuário achou a risada do
Malcolm convertida melhor ("tem que melhorar um pouco"). Na lib, o som de voz curto (0,25 a 2 s) fora das falas e do
canto da legenda, a até 1,5 s de uma fala dublada e no máximo 20 dB abaixo da fala, passa pelo conversor de timbre
(`POST /timbre`, OpenVoice V2) com a amostra do personagem da fala mais perto e entra na trilha da voz; o fundo ali fica
o separado. Simulado nos 10 min (voz original separada da v30): 32 sons, entre eles as duas risadas (1:22,6–1:23,2 e
1:39,7–1:40,1); os de 2,1 a 2,7 s fora das falas (fala de fundo, música) ficam de fora pelo limite de 2 s. Na risada
convertida do teste: nível casado com a original pela diferença das medianas, o agudo acima de 8 kHz cai como na voz
gerada (8–10 kHz a −36 e −43 dB do 1–3 kHz, contra −21 e −18 na risada original), o médio-grave fica 5 dB acima e o
começo da primeira entrava de golpe (−40 dB nos primeiros 20 ms): a lib põe rampa de 30 ms nas duas pontas. Escuta:
não feita na v32 (superada pela escuta da v37, 2026-12-09).

v32 do Malcolm (2026-12-01; v31 + risada e grito com o timbre da voz dublada, commit 52d3a6d, 3 tentativas; 58,2 min):
41 sons de voz convertidos (ajustes.json, `sonsDeVoz`; as duas risadas do Malcolm em 1:22,5–1:23,2 e 1:39,7–1:40,1). Na
voz separada desses 41 trechos, a correlação com a voz original caiu de 0,60 (v31: o som do ator) para 0,05 (o som novo)
e o nível ficou perto do original (mediana −0,7 dB, p10 −8,8, p90 +10,0 dB; 12 sons com o ganho no limite de 15 dB).
Risadas do Malcolm: −44,9 e −50,0 dB contra −43,6 e −46,2 do original. Fora desses trechos nada muda: graves 21 (v31:
20), furos 12 (12), chrF 45,5 (45,5), timbre −8,8/−13,7/−16,2 (−8,9/−13,8/−16,2), voz acima do fundo 15,5 dB (15,2), cauda
−13,1/−18,7/−25,9/−30,4 (−13,5/−19,7/−25,3/−31,2), tom do personagem x ator 1,70 st (1,77). Sons em personagem errado
continuam no personagem errado: o "Whee!" dos meninos (0:17,4–0:20,9) vai com a voz da fala mais perto (personagem 1,
feminina). Escuta (2026-12-01): a 1ª risada "não combina com a voz" (tom da convertida ~267 Hz contra 128 Hz da voz
dublada; semelhança ECAPA 0,06); gerada com `[laughter]` na voz clonada, "nessa pegada"; protótipo da escolha da semente
pelo tom e deslocamento até a voz dublada nos 41 sons: |tom − voz dublada| mediano 3,2 → 0,5 st (7 sons sem tom
medível).

**Regras retiradas (2026-12-01).** A pedido do usuário ("tire isso tudo então", confirmado: "Tirar as três"), saíram
da lib o sussurro pela medida (d7ed969), a sala sem as reflexões de parede (e5c12b1; volta a opção `ReflexoesSala`,
desligada por padrão) e a risada/grito convertidos para a voz dublada (52d3a6d); a risada gerada com `[laughter]` ficou
só no protótipo, fora da lib. Preferência por modelo treinado em vez de regra por caso. As medidas acima ficam como
registro (v30 a v32 e o protótipo, em `F:\Projeto\transcritor-lib\dados\dublagens\versoes`).


### Reparo de trechos na transcrição de arquivo

O Whisper, na transcrição longa, usa o texto anterior como contexto e às vezes se perde: no audiolivro "James and
the Giant Peach" (17 min) repetiu "I'm going to chop faster and faster." 4 vezes, trocou "sipping tall glasses" por
"She was wearing small glasses" e, numa execução, escreveu 22 s sem pontuação. As palavras inventadas voltam com
duração zero. A lib (`RepararTrechosSuspeitos`, ligado por padrão) transcreve de novo, isolado, cada trecho com 3+
palavras de duração zero ou 15 s+ sem pontuação, cortando o áudio em pausas e mandando as ~40 palavras anteriores
como `prompt` (sem ele o recorte sai sem pontuação), e só troca se ficar melhor.

| Medição no audiolivro de 17 min | Sem reparo | Com reparo |
|---|---|---|
| Palavras com duração zero | 82 | 5 |
| Frases repetidas por alucinação | 4 | 0 |
| Frase mais longa | 12,4 s (27,6 s numa execução sem pontuação) | 12,5 s |
| Tempo a mais | — | ~15 s (6 trechos de 9–14 s) |

A transcrição longa não é igual a cada execução (mesmo com `temperature=0`); o reparo deixa o resultado estável.

### Conferência do idioma detectado

Com sotaque brasileiro, a detecção de idioma do Whisper erra e ele devolve a fala **já traduzida** para o idioma
errado (en02: "I can figure out whether…" virou "Eu posso descobrir se o clima será bom amanhã"). O Speaches não
devolve a confiança da detecção, então a lib confere assim (`ConferirIdioma`, ligada): transcreve os primeiros 30 s
também no outro idioma (português ↔ inglês) e fica com o resultado de maior confiança média por palavra. Arquivo que
cabe na amostra não é transcrito de novo; o mais longo é transcrito inteiro com o idioma vencedor forçado.

Desde 2026-12-10, no arquivo mais longo que a amostra a conferência roda em 3 amostras espalhadas (começo, meio, fim;
`AmostrasConferirIdioma`), vence a maioria das amostras com fala, e a marca da faixa no contêiner ("por"/"eng") conta
como mais um voto e ganha os empates. Amostra detectada fora de português e inglês é transcrita nos dois. Medido nos 19
pares título × faixa marcada dos DUAL de `dados/videos` (`dados/testes/idioma/deteccao.py`, canal central, sem
separar a voz): a regra antiga (só os primeiros 30 s) errou 13 — 12 pararam com "nn" (logo/música sem fala no começo)
e o Mortal Kombat 2 em inglês saiu "pt"; a nova erra 0 (2 sem a marca da faixa, ambos no Mortal Kombat 2, cujo meio
e fim das amostras não têm fala).

Medido em 2026-11-22 nas 20 gravações do usuário (apagadas em 2026-12-14, a pedido dele; 12 em inglês e 8 em português, 7–9 s cada),
`faster-whisper-large-v3`:

| Gravação | Detecção | Confiança média por palavra, forçado em inglês | … forçado em português |
|---|---|---|---|
| en01, en04, en05, en09–en12 | en (certo) | 0,85–0,98 | 0,71–0,91 |
| en02 | pt, texto traduzido | 0,905 | 0,636 |
| en03 | pt, texto traduzido | 0,798 | 0,680 |
| en06 | pt, texto traduzido | 0,798 | 0,797 |
| en07 | pt, texto em inglês | 0,847 | 0,845 |
| en08 | pt, texto traduzido | 0,864 | 0,580 |
| pt01–pt08 | pt (certo) | 0,73–0,86 | 0,96–0,99 |

| Regra | Idioma certo |
|---|---|
| Só a detecção do Whisper | 15/20 |
| Conferência pela confiança média por palavra (adotada) | **20/20** |
| Conferência pelo `avg_logprob` dos segmentos (testada, não adotada) | 17/20 — erra en06, en10 e en11 |

- Em en06 e en07 a diferença é de 0,001–0,002: acerta, mas por pouco. Com mais casos assim, pode errar.
- Depois da conferência, as 5 gravações saem em inglês, com os erros de reconhecimento do sotaque ("She both a sheet
  of paper…"), mas no idioma certo.
- Custo, em lote, 20 gravações com `--saida Ingles` (traduz as que saem em português), cache vazio: 121 s com a
  conferência e 96 s sem. Sem ela, 13 gravações saíram em português e foram traduzidas; com ela, 8. Não separei o tempo
  só da transcrição: o custo dela é de pelo menos 25 s, ~1,2 s por arquivo curto.
- Audiolivro de 17 min (inglês, narração limpa), só transcrição: 207 s com a conferência, 199 s sem;
  as 177 frases saíram idênticas (~8 s a mais, ~4%).
- Só pt/en: se o Whisper detectar outro idioma, fica como veio. Motor sem confiança por palavra: não confere.
- O tempo real (WhisperLiveKit, `--language auto`) não tem essa conferência. Medido em 2026-11-22 com `simular` nas
  mesmas 20 gravações (`large-v3-turbo`, `simulstreaming`): o idioma saiu certo em **20/20**, inclusive nas 5 em que o
  arquivo errava (en02, en03, en06, en07 e en08 saíram em inglês, com os erros de reconhecimento do sotaque).

**2ª rodada, 49 gravações** (2026-11-23; as 20 acima + 29 novas: frases curtas ou cheias de palavras do outro idioma,
som parecido, palavras raras e quatro falas de 20–25 s; `docs/avaliacao/frases-para-gravar.json`):

| Regra (arquivo, `large-v3`) | Idioma certo | Erros |
|---|---|---|
| Só a detecção do Whisper | 35/49 | 14 gravações em inglês detectadas como "pt" (en02, 03, 06, 07, 08, 14, 19, 21, 24, 26–30) |
| **Conferência pela confiança média por palavra (adotada)** | **48/49** | en22 |
| Confiança média × cobertura de tempo das palavras | 48/49 | en22 |
| Média do log da confiança | 46/49 | en06, en15, en22 |
| `avg_logprob` dos segmentos | 46/49 | en06, en10, en11 |
| Mediana da confiança | 45/49 | en07, en10, en12, en26 |
| Menor confiança da frase | 41/49 | 8 |

- **Erro da conferência (en22):** a detecção tinha acertado o inglês ("We live near the station, but we leave early",
  confiança média 0,837, com "live" 0,54 e "leave" 0,64). Forçado em português, o Whisper traduziu com confiança alta
  ("Nós vivemos perto da estação, mas vivemos cedo", 0,867) e a tradução ganhou. É o ponto fraco da regra: uma tradução
  fluente pode sair mais confiante que a fala certa com sotaque. Nenhuma das outras regras acertou as 49; exigir que a
  confiança e o `avg_logprob` concordem para trocar também fica em 48/49 (erra en06 em vez de en22).
- **Tempo real nas 29 novas:** errou 2. A en13 ("I need a real idea for the final project") saiu traduzida para o
  **espanhol** ("necesito un verdadero idea…") e a en19 ("I think the thing on the table is mine") para o português.
  No total, 47/49. O tempo real não tem conferência: com sotaque, use `--idioma`.
- **Tempo real só entre pt e en (2026-11-23):** o WhisperLiveKit detecta o idioma uma vez por sessão, depois de 2 s de
  fala, entre os 99 idiomas do Whisper. Um arquivo corrigido (`docker/whisperlivekit/align_att_base.py`, montado pelo
  `docker-compose.yml`) faz a escolha só entre os de `TRANSCRITOR_IDIOMAS` (`pt,en`) e deixa a espera configurável
  (`TRANSCRITOR_SEGUNDOS_DETECCAO`). Medido nas 49 gravações com `simular`:

  | Espera antes de detectar | Idioma certo | Erros | 1ª frase confirmada (mediana) |
  |---|---|---|---|
  | 2 s, entre 99 idiomas (original) | 47/49 | en13 em espanhol, en19 em português | não medido |
  | **2 s, só pt e en (adotado)** | **48/49** | en19 em português | 8,3 s |
  | 3 s, só pt e en | 48/49 | en19 | 9,1 s |
  | 4 s, só pt e en | 47/49 | en05, en07 em português | 9,5 s |

  - Esperar mais não ajudou: com 3 s, o mesmo acerto e a 1ª frase ~0,8 s depois; com 4 s, dois erros novos.
  - A en19 ("I think the thing on the table is mine") continua saindo em português; para ela, só `--idioma en`.
  - A linha "Detected language" que o arquivo grava com as probabilidades de pt e en não aparece no log do contêiner
    (o nível do log desse módulo fica acima de INFO); a correção em si funciona (a en13 saiu em inglês nas 3 rodadas).

### Áudio longo em pedaços (filme de 2 h)

Opção `SegundosPorPedaco` (padrão 30). Medido em 2026-11-24 num filme de ação de 1 h 56 min com áudio duplo.
- **Referência:** a legenda inglesa SDH do próprio arquivo. Ela é quase palavra por palavra, mas encurta falas e não
  traz tudo, então o WER tem um piso que não foi medido.
- **Comparação:** trecho a trecho pelo tempo das legendas, sem as descrições de som (`[música]`, `[Jerrod]`) nem as
  letras de música, em minúsculas e sem pontuação.
- **Nomes:** 27 nomes de personagens e lugares, os que alguém tiraria da página do filme. Eles aparecem 214 vezes na
  legenda.
- RTX 3060, `large-v3`, `--idioma en`.

| Como transcreve | WER | Nomes certos | Tempo |
|---|---|---|---|
| Arquivo inteiro de uma vez (como era), sem lista de nomes | 55% | 47% | 1.026 s |
| Pedaços de 10 min, sem lista | 28,6% | 62% | 589 s |
| Pedaços de 10 min + lista | 26,6% | 71% | 568 s |
| Pedaços de 2 min + lista | 25,0% | 72% | 542 s |
| Pedaços de 2 min + lista + retranscrever buracos de 6 s+ sem palavras | 24,3% | 74% | não medido |
| Pedaços de 30 s + lista | 16,1% | 81% | 573 s |
| Pedaços de 30 s + lista + dica das últimas palavras do pedaço anterior + filtro de frases inventadas | 15,6% | 81% | 556 s |
| O mesmo + pedaço em loop refeito subindo a temperatura (2026-11-25) | 15,5% | 81% | 533 s |
| O mesmo, só com o canal central do 5.1 (2026-11-25) | 11,1% | 86% | 520 s |
| O mesmo + voz separada pelo Demucs (2026-11-25; 9,7–10,7% conforme a semente) | 10,7% | 88% | 1.367 s (separação incluída) |
| **O mesmo + 2ª passada nas lacunas** (adotado, 2026-11-25) | **9,5%** | **91%** | 2.059 s |

**O que acontecia no arquivo inteiro:**
- **Loop.** O Whisper usa o texto anterior como dica e, a partir de 1 h 9 min, escreveu "no, no, no…" por ~15 min. Depois
  repetiu "Because I have petitioned the Elder Gods for the tournament to begin." por vários minutos. Cerca de 35 min de
  diálogo sumiram. Transcrito sozinho, o mesmo trecho de 20 min não entrou em loop e teve 27,7% de WER.
- **Falas puladas.** Mesmo sem loop, falas inteiras sumiam. Uma janela de 30 s que começa com música ou luta é tratada
  como sem fala e pulada com o diálogo junto. Recortes de 40 s com essas falas, transcritos sozinhos, saíram certos.
- O `vad_filter` do Speaches 0.8.3 não mudou nada no trecho do loop (mesmas 911 palavras).

**Como a lib faz agora:**
- Corta no ponto mais silencioso (janela de 0,5 s) a até 7,5 s de cada marca de 30 s.
- Cada pedaço vai com o vocabulário e as últimas ~40 palavras do pedaço anterior como dica. Sem essa dica, alguns
  pedaços do audiolivro saíram sem pontuação nem maiúsculas.
- Tira frases que o Whisper inventa em trecho sem fala. Foram 7 "Thanks for watching!" no filme; "He was watching." fica.
- Pedaço em loop é refeito com temperatura maior (abaixo, "Loop numa repetição real").
- Áudio de até 45 s vai inteiro, então FLEURS, CORAA, AMI e as gravações do `avaliar-fala` não mudam, a não ser que
  entrem em loop (não remedido depois da nova tentativa; não houve loop visto nessas bases).

**Loop numa repetição real (2026-11-25).** Na gravação de 60 s do microfone (`teste-mic.wav`), a pessoa diz "que que
que…" e "peraí, peraí, peraí", e o Whisper com temperatura 0 estica a repetição até o fim do pedaço ("peraí" ~50 vezes).
Perde o resto: "Eu tô gravando o áudio aqui. Não tá vendo, não?". O tempo real (WhisperLiveKit) ouviu certo.
- **A dica não é a causa:** sem as palavras do pedaço anterior, o loop fica pior ("que" mais de 100 vezes). Recortes menores
  (12 a 24 s) com e sem dica também entraram em loop em 7 de 8 tentativas.
- **O reparo de trechos não pegava:** cada "peraí," tem vírgula e tempo alinhado.
- **A correção é a do Whisper original**, que a lib desligava ao mandar `temperature=0` fixo. Se a razão de compressão
  do texto do pedaço (zlib) passa de 2,4, o pedaço é transcrito de novo a 0,2, 0,4, 0,6, 0,8 e 1,0, até sair abaixo.
  A lib fica com o resultado menos repetitivo. O Speaches aceita uma temperatura por chamada e não tem penalidade de
  repetição.

| Temperatura (pedaço do loop, 3 vezes cada) | Sem loop, com a dica | Sem loop, sem a dica |
|---|---|---|
| 0 / 0,2 | 0 de 3 | 0 de 3 |
| 0,4 | 0 de 3 | 1 de 3 |
| 0,6 | 1 de 3 | 2 de 3 |
| 0,8 / 1,0 | 3 de 3 | 3 de 3 |

- **`teste-mic.wav` pela lib, duas rodadas:** o fim voltou nas duas ("…peraí cara, eu tô gravando o áudio aqui, tu tá
  vendo?"). Com temperatura o texto varia entre as rodadas ("peraí"/"peraai", "águas"/"árvores"); o cache guarda o
  primeiro resultado.
- **Filme:** 15,5% (era 15,6%), nomes iguais, 533 s. Não foi contado quantos pedaços do filme foram refeitos.

**Áudio limpo (audiolivro de 17 min, inglês), sem gabarito:**
- 21 palavras diferentes em 2.340 entre o arquivo inteiro e os pedaços, tirando pontuação, metade para cada lado.
  - Melhor nos pedaços: "Why," e "But", que faltavam.
  - Pior nos pedaços: "jug full" (era "jugful") e "35" (era "thirty-five").
- 175 frases contra 179; nenhuma frase sem pontuação.
- Tempo: 204 s contra 223 s.

**Ainda erra:** falas que não saem, como gritos, chamados da multidão ("Kitana, our queen!" três vezes) e a primeira
palavra da fala ("Kitana, you're my daughter now" saiu "are my daughter now"). Os 7 "Kitana" que faltam são todos
desse tipo; nenhum saiu com outra grafia.

**Faixa de áudio.** O arquivo tem dublagem em português (1ª faixa) e áudio em inglês (2ª). A lib sempre convertia a 1ª;
agora, com `Idioma` forçado, converte a faixa marcada com esse idioma.

**Canal central (2026-11-25).** As duas faixas do filme são 5.1, e a lib misturava os seis canais em um, com música e
efeitos junto da fala. Em filme o diálogo fica no canal central (FC). Transcrevendo só ele (`pan=mono|c0=FC` no
ffmpeg), o erro caiu de 15,5% para 11,1% e os nomes certos foram de 81% para 86%; o tempo ficou igual (520 s). Medido
duas vezes: extraindo o canal à mão e pelo `.mkv` com a opção `UsarCanalCentral` (mesmo resultado, 11,06%).
- Não achei medição publicada disso; só um relato informal de ganho na detecção de fala.
- A lib só usa o canal central quando o ffprobe diz um layout que tem esse canal (5.1, 7.1 e afins). Em estéreo o
  filtro do ffmpeg não dá erro e sai mudo, por isso não dá para tentar e ver.
- Risco não medido: filme mixado com diálogo fora do canal central (raro). Nesse caso, `UsarCanalCentral=false`.
- Só a faixa inglesa foi medida; a dublagem em português não tem legenda de referência ao pé da letra.

**Separação da voz (Demucs), 2026-11-25, adotada para filmes (`SepararVoz = Filmes`).** Pesquisa e números publicados estão em
"Ideias pesquisadas" abaixo. Teste: canal central do filme em 44,1 kHz → `htdemucs_ft` (Demucs 4.0.1, PyTorch 2.5.1
CUDA 12.4, num contêiner `python:3.12-slim`) com `--two-stems vocals` → 16 kHz mono → lib.
- O Demucs carrega o áudio inteiro: o filme de 2 h foi derrubado por falta de memória na VM do WSL. Em partes de 10 min
  funcionou. Ele também não aceita mono (erro do próprio Demucs); foi preciso mandar o canal central como estéreo.
- Tempo da separação: ~18 min para as 2 h na RTX 3060, fora a transcrição.

| Entrada da transcrição (filme de 2 h, canal central) | WER | Nomes certos | Transcrição |
|---|---|---|---|
| Canal central (padrão atual) | 11,1% | 86% | 520 s |
| **Só a voz separada** | **9,7%** | **88%** | 527 s |
| Voz separada + o resto devolvido a −17,5 dB | 10,1% | 87% | 516 s |

Pela lib (serviço `separador`, `.mkv` → JSON): **10,1%**, nomes 88%, 1.425 s no total (separação + transcrição;
520 s sem separar), pico de 6,7 GB em uso na GPU inteira (contando ~1,2 GB de outros programas).
- **9,7% contra 10,1% é variação, não defeito do serviço:** o Demucs desloca o áudio ao acaso. Duas separações do
  mesmo trecho pelo serviço diferiram tanto (SNR 17,8 dB) quanto o serviço contra a linha de comando (18,2 dB). Agora o
  serviço fixa a semente: a mesma entrada dá a mesma saída (conferido byte a byte). Com a semente fixa, o filme deu
  10,7% (1.367 s): a separação vale de 0,4 a 1,4 ponto conforme a semente.

**2ª passada nas lacunas (2026-11-25), adotada com a voz separada (`PreencherLacunas`).** Na transcrição com a voz
separada, 3,5% das palavras da legenda estavam em falas que sumiram inteiras (69 legendas, 111 s; "No!", "You yield.",
gritos e o narrador de uma luta na TV, que parece não estar no canal central). A lib procura trechos de 0,5 s ou mais
com a voz acima de −40 dB e sem palavra a menos de 0,3 s, transcreve cada um sozinho (0,5 s de folga de cada lado, com
o vocabulário) e acrescenta as palavras que caem no trecho.
- **Frases inventadas:** sem filtro entraram 135 trechos e o erro subiu (10,1% → 10,5%), quase tudo pedaços de
  "Thank you for watching". Ficam de fora os pedaços dessas frases e os trechos com chance de silêncio do Whisper
  (`no_speech_prob`) de 0,2 ou mais. Corte medido num protótipo: 0,1 → 9,2%; 0,15 → 8,9%; 0,2 → 9,0%; 0,25 → 9,2%;
  0,3 → 9,4% (escolhido no mesmo filme; não há outro filme com legenda para conferir).
- **Pela lib, mesma separação (semente fixa):** 10,7% → **9,5%**, nomes 88% → **91%**, 1.367 s → 2.059 s (476 trechos
  retranscritos, ~11 min a mais).
- **Mais áudio em volta do trecho não ajuda (2026-11-26, protótipo, mesmo filme):** com 0,5 s de cada lado (o adotado)
  9,26% e 90% dos nomes, 44 trechos aceitos; com 1,5 s, 9,40% e 88% (39 trechos); com 3,0 s, 9,55% e 88% (28). Com mais
  contexto o Whisper repete o que já estava transcrito e a fala curta do meio some. Cada rodada levou ~23 min.
- **O que sobrou (437 erros em 5.279 palavras, com a 2ª passada):** 146 trocas, 205 faltas, 86 sobras. Das trocas,
  parte é estilo da legenda e não erro de escuta ("right"/"alright" 9 vezes, "going to"/"gonna"). Das faltas, 106 são
  palavras soltas e 58 estão em sequências de 5 ou mais: coro de multidão, grito no meio de luta, fala por cima de
  música. As sobras são quase todas risada e interjeição ("ha", "whoa") que a legenda não escreve. Trechos de até 3
  palavras erram 45%; os de 11 ou mais, 6,5%.
- Só com a voz separada: no áudio misturado a música também passa de −40 dB.
- **Só filmes por padrão:** não medido em áudio limpo (audiolivro, FLEURS, CORAA). A pesquisa aponta que redutores de
  ruído de fala pioram o Whisper em fala limpa. Estéreo e mono não passam pelo separador (`SepararVoz = Filmes`);
  `Sempre` separa tudo, sem medição.

### Ideias pesquisadas para chegar perto de 100% (2026-11-25)

Pesquisa feita por um subagente com fontes primárias; os números são os publicados (quase sempre pelo fabricante) e
não foram conferidos aqui, salvo onde dito.
- **Separar música e efeitos antes do ASR:** DnR (ESPnet, não Whisper) 17,5% → 7,0% de WER; num pipeline de TV com
  Demucs + VAD pyannote + Whisper large-v3, −34% de palavras omitidas (sem separar o ganho de cada parte). Redutores de
  ruído de fala (não separadores de música) pioraram o Whisper large-v3 (15,4% → 22,8% no LibriSpeech com ruído).
  Medido aqui: acima.
- **Modelos mais novos:** no inglês espontâneo (AMI), Cohere Transcribe 03-2026 (8,15) e Granite 4.0 1B Speech (8,44)
  contra 15,95 do Whisper large-v3, mas sem tempo por palavra (precisaria de alinhamento forçado depois). Em português
  quase não há número publicado por idioma; o Whisper large-v3 empata em fala lida (FLEURS pt 3,9). Medido aqui o
  Qwen3-ASR-1.7B (tabela "Transcrição" em "Modelos testados"): melhor que o Whisper em frases curtas (AMI 14,5% contra
  20,0%), mas pior no filme (erro por trecho 17,7–20,7% contra 10,1%; nomes 47–73% contra 88%). Não adotado.
- **Combinar sistemas (ROVER):** ~14–20% menos erro publicado com sistemas não-Whisper; 2–3× o tempo. Não medido; o
  único segundo modelo testado no filme (Qwen3-ASR) erra quase o dobro do Whisper, e o ROVER precisa de sistemas de
  qualidade parecida para ganhar.
- **Correção por LLM com N hipóteses:** ~30% relativo publicado, mas o Speaches não devolve N hipóteses e o LLM não
  recupera palavra que não foi ouvida. Não medido.
- **Detecção de fala para gritos e falas curtas:** o Silero perde fala atípica (sussurro: 37% das janelas no limiar
  padrão); WhisperX (VAD pyannote) subiu o recall de palavras no AMI de 52,1% para 60,3%. Não medido.

### Tradução do filme (2026-11-25)

O mesmo filme, com `--idioma en --saida Ambos`. A transcrição veio do cache (pedaços de 30 s + lista de nomes) e o
`translategemma:12b` traduziu as 878 frases em 1.507 s (~1,7 s/frase), na RTX 3060, sem outro programa usando a GPU.
- **Referência:** a legenda oficial em português do arquivo. Ela é tradução de legenda, encurtada e livre ("Thanks,
  man. I appreciate it." → "Valeu, cara. Obrigado."), então o chrF tem um teto bem abaixo de 100, que não foi medido.
- **Comparação:** chrF2 (caracteres, ordem 6) somado no corpus. As legendas em português com menos de 2 s entre si
  formam um trecho (292 trechos), e cada trecho pega as frases da lib cujo meio cai nele.

| Recorte | Trechos | chrF |
|---|---|---|
| Inglês sem traduzir contra o português (piso) | 300 primeiros | 21,6 |
| Todos os trechos (63 sem tradução porque a fala não foi transcrita) | 292 | 60,2 |
| Só onde a transcrição saiu boa (WER ≤ 10% contra a legenda inglesa) | 124 | **66,3** |

Lendo as 5 primeiras frases e 25 trechos sorteados entre os 124: quase tudo com o sentido certo; a maior parte da
diferença é estilo de legenda ("você sabe que..., certo?" × "sabe que..., né?"; a lib é mais formal e suaviza
palavrão). Erros vistos:
- **Sentido:** "Father" (pai) virou "Padre"; "Snug." (encaixou) virou "Aconchegante."; "And I will." virou "E eu farei
  o mesmo."
- **Gênero:** "essa pêssego".
- **Palavrão deixado em inglês:** `Johnny "fucking" Cage`.
- **Termos do universo do filme:** a legenda usa "Exoterra" e "Plano Terreno" e deixa "Finish him!" em inglês; a lib
  deixou "Outworld", traduziu "Reino da Terra" e "Acabem com ele!". O glossário do usuário (abaixo) fixa esses termos.
- **Erros que vieram da transcrição:** "When the sand is gone" saiu "sound" e foi traduzido "Quando o silêncio...";
  a fala "Nine times we have been challenged..." saiu em duas frases ("Nine" às 20:00, o resto 8 s depois) e a
  segunda, traduzida sozinha, virou "Em diversas ocasiões, enfrentamos desafios".

Os 63 trechos sem tradução e o chrF menor em todos os trechos (60,2) vêm das falas que a transcrição perdeu, não da
tradução.

### Vocabulário do assunto (dica ao Whisper)

Opções `Vocabulario` e `LerVocabularioAoLado` (arquivo `<mídia>.vocabulario.txt`), `--vocabulario` no Cli. Os nomes e
termos do assunto vão ao Whisper no campo `prompt` do Speaches, no formato "termo1, termo2, termo3.", até 800
caracteres. A conferência do idioma roda sem a dica, porque a detecção do idioma com a dica não foi medida. A dica vai
na transcrição final e nos trechos refeitos pelo reparo; nos trechos, ela vem antes do texto falado logo antes do trecho.

**Medição** (2026-11-24, RTX 3060, `large-v3`, idioma forçado, temperatura 0):
- Áudio: FLEURS `dev`, as mesmas gravações da 3ª rodada de `avaliar-fala`, 386 em português e 394 em inglês.
- Vídeos simulados: os textos foram embaralhados (semente 42) e agrupados de 10 em 10.
- Lista de cada grupo: os termos dos seus textos. Termo é palavra com maiúscula fora do começo da frase, sigla ou
  palavra fora do dicionário local (nem verbete, nem flexão, nem entre as 30 mil mais frequentes), com 3+ letras e sem
  dígito.
- Tamanho das listas: média de 15 termos em português (4 a 31) e 20 em inglês (9 a 36), até ~300 caracteres.
- Cada gravação foi transcrita três vezes: sem dica, com a lista como `prompt` e com a lista como `hotwords`.
- WER: minúsculas, sem pontuação, a mesma conta nas três condições. Não é comparável com os 4,1%/5,8% da 3ª rodada,
  que usou a normalização do `avaliar-fala`.

| Condição | WER pt | Termos certos pt | WER en | Termos certos en | Termo da lista escrito sem ser falado |
|---|---|---|---|---|---|
| Sem dica | 4,25% | 500/579 (86%) | 7,97% | 628/780 (81%) | 0 pt / 4 en |
| **`prompt`** (adotado) | **3,08%** | **564/579 (97%)** | **4,12%** | **739/780 (95%)** | 0 pt / 4 en |
| `hotwords` | 3,68% | 562/579 (97%) | 4,78% | 729/780 (93%) | 0 pt / 5 en |

- O `prompt` ganhou do `hotwords` nos dois idiomas; no inglês o WER quase caiu pela metade.
- Os termos "escritos sem ser falados" no inglês são quase todos de grafia: "Japanese" e "America" já aparecem sem
  dica (a referência escreve de outro jeito). Só "Canaan" (1 vez) pode ter vindo da lista.
- **Limite da medição:** cada lista continha todos os termos das frases do grupo. Na prática, a lista vem de quem
  conhece o assunto, e um termo que ficou fora dela não ganha nada.
- Não medido: fala espontânea (CORAA, AMI), listas grandes (perto de 800 caracteres), o tempo a mais por arquivo e o
  tempo real (o WhisperLiveKit já recebe `Contexto`, seção do tempo real no manual).

### Confiança por palavra (campo `confianca` do JSON)

O Speaches devolve, para cada palavra, a probabilidade que o Whisper deu a ela; a lib guarda em `Palavra.Confianca`.
Medido em 2026-11-21 no audiolivro de 17 min (inglês, narração limpa, 2.348 palavras), sem gabarito ouvido
palavra por palavra — a análise é pelo contexto:

| Confiança | Palavras |
|---|---|
| < 0,1 | 9 (0,4%) |
| < 0,3 | 14 (0,6%) |
| < 0,5 | 29 (1,2%) |
| < 0,9 | 102 (4,3%) |

- **Começo de frase engana:** 16 das 181 primeiras palavras de frase ficaram abaixo de 0,5 (contra 13 de 2.167 no meio
  da frase), e quase todas estão certas ("A", "The", "Eat", "Come"). Um detector precisa ignorar ou tratar à parte a
  1ª palavra.
- **Nomes e palavras raras não disparam:** "Spiker", "Sponge", "beauteous", "overboiled", "mildewed" ficaram acima de 0,85.
- **Erro com confiança alta:** "Two horrible **arts** of yours" (provavelmente "aunts") veio com 0,972. Confiança sozinha
  não pega troca por palavra que existe e soa parecido; para isso é preciso conferir o sentido (LLM com candidatos de
  som parecido) ou ouvir de novo o trecho.
- Conclusão: confiança baixa no meio da frase é um gatilho barato e com poucos casos (~13 palavras em 17 min abaixo de
  0,5), mas pega pouco: na fala do usuário só 2 de 17 palavras erradas ficaram abaixo de 0,5 (ver
  [Erros reais na fala do usuário](#erros-reais-na-fala-do-usuário-avaliar-fala)).

### Sinais de palavra duvidosa e pedaços colados (2026-11-24)

**Objetivo:** marcar no JSON as palavras prováveis de erro, com uma alternativa, para a pessoa conferir no player.

**Medição:**
- Áudio: FLEURS `dev`, 386 gravações em português e 394 em inglês, `large-v3`, idioma forçado.
- Cada gravação foi transcrita uma vez a temperatura 0 (a normal, com confiança por palavra) e duas vezes a 0,6
  (amostras).
- Errada = palavra da transcrição normal que não casa com a referência, depois de minúsculas e sem pontuação. Palavras
  com dígito ficaram de fora, porque a referência escreve números por extenso.
- Sinais medidos:
  - **discordam:** alguma amostra pôs outra coisa no lugar da palavra;
  - **confiança:** a probabilidade que o Whisper deu à palavra;
  - **fora do dicionário:** a mesma regra da 4ª rodada.

**1. Pedaços colados.** O Speaches marca o começo de cada palavra com um espaço. Às vezes ele devolve um pedaço sem
espaço que continua a palavra anterior: " adaptar" + "-se", " 1" + ".400", " U" + ".S.", " d" + "'água", " 8" +
"%". Foram 146 pedaços desses nas 780 gravações. O montador juntava tudo com espaço, e a frase saía "adaptar -se",
"1 .400". Juntar esses pedaços à palavra anterior (`MontadorFrases.Versao` 6) baixou as palavras erradas por essa
conta:

| | Antes | Juntando os pedaços |
|---|---|---|
| Português | 347 de 8.328 (4,2%) | 276 de 8.287 (3,3%) |
| Inglês | 447 de 8.085 (5,5%) | 375 de 8.018 (4,7%) |

A primeira análise, sem juntar os pedaços, superestimou os sinais abaixo. Parecia que eles pegavam 80% dos erros, mas
a maioria era esse defeito: as amostras de texto vêm com a palavra inteira, e a transcrição normal vinha partida.

**2. Sinais, com os pedaços já juntados:**

| Sinal | Marcadas pt | Precisão pt | Cobertura pt | Marcadas en | Precisão en | Cobertura en |
|---|---|---|---|---|---|---|
| Amostras discordam | 84 (1,0%) | 63% | 19% | 130 (1,6%) | 71% | 25% |
| Confiança < 0,5 | 57 (0,7%) | 56% | 12% | 109 (1,4%) | 47% | 14% |
| Confiança < 0,9 | 522 (6,3%) | 25% | 47% | 955 (11,9%) | 24% | 61% |
| Fora do dicionário | 219 (2,6%) | 33% | 26% | 255 (3,2%) | 36% | 25% |
| Discordam ou confiança < 0,5 | 108 (1,3%) | 53% | 21% | 203 (2,5%) | 57% | 31% |

Precisão = marcadas que estavam erradas; cobertura = erros que foram marcados.

- A alternativa das amostras era a palavra certa em só 10 das 53 erradas marcadas em português e em 29 das 92 em
  inglês.
- Trocar sozinho quando as duas amostras concordam contra a transcrição normal quase não mudou: 362 → 341 erros em
  português e 505 → 501 em inglês (WER sem tirar os números: 4,31% → 4,06% e 6,20% → 6,15%). As trocas que sobraram
  eram quase todas de grafia ("1 400" → "1400"), com casos piores ("prefecture" → "perfecture", "blog" → "block").

**Decisão:**
- Feito: a junção dos pedaços colados.
- Não adotado: as amostras. Elas custam duas transcrições a mais por arquivo para pegar 1 de cada 4 ou 5 erros, com
  alternativa certa em menos da metade.
- Para destacar dúvidas no player, use o que o JSON já traz: `confianca` < 0,5 marca ~1% das palavras e acerta metade
  das vezes, de graça.
- O ganho real até aqui veio do vocabulário do assunto (acima).
- Não medido: um segundo modelo diferente, como o `large-v3-turbo`, que não está instalado e precisaria ser baixado.

## Modelos testados e por que foram ou não escolhidos

### A avaliar (pedido do usuário, 2026-12-08)

- **llama.cpp** (b13084 baixado em 2026-12-09 com o OK do usuário, do repositório oficial `ggml-org/llama.cpp` (o pacote pip `gguf` não foi preciso: o fonte traz o `gguf-py`): binários para CPU em `dados/llama.cpp/bin` e o código-fonte em `dados/llama.cpp/fonte-b13084`, usados para gerar o GGUF do `gemma3-intencao`; a versão CUDA não foi baixada) como forma de rodar modelos grandes que não cabem na GPU (GGUF quantizado, parte das camadas na GPU e o
  resto na CPU/RAM), comparado ao AirLLM camada a camada (Mistral 128B: 6,3 s por fala em lote, 3,2 GB de VRAM): tempo
  por fala, VRAM, qualidade na mesma régua de intenção (só o MUStARD++: as 40 marcas do usuário foram apagadas em 2026-12-14).
- **Modelos densos recentes** para a mesma classificação de intenção, ~4× mais rápidos que o Mistral 128B se igualarem:
  `Qwen3.8-27B` (Apache 2.0, ~28 GB em FP8) e `Gemma 4 31B` (Apache 2.0). Os MoE do topo dos rankings de dez/2026
  (Kimi K3/K3.1, DeepSeek V4.1, GLM-5, Mistral Large 4: 600 GB–1 TB) não cabem no D: (87 GB livres) e leriam até 1 TB
  por passada. Baixar só com o OK do usuário; se perder do Mistral, apagar e anotar aqui.
- **Candidato para o llama.cpp:** `Qwen/Qwen3.8-Flash-Next` (indicado em 2026-12-08, dados a conferir na página do
  modelo: MoE de 512 especialistas, ~125B + 51B n-gram, ~6B ativos, arquitetura nova Gated DeltaNet, licença
  qwen-community-1.0). Com poucos especialistas ativos, só eles seriam lidos a cada fala. Antes de baixar, confirmar o
  suporte no llama.cpp/Ollama, o tamanho real em Q4 (precisa caber no D:) e o português.


### Transcrição

| Modelo | Uso testado | Resultado | Decisão | Detalhes |
|---|---|---|---|---|
| `faster-whisper-large-v3` | arquivo | melhor modelo aberto em português nos benchmarks; resultados limpos nos testes | **em uso** | [pesquisa-asr.md](pesquisa-asr.md) |
| `medium` | tempo real | gravação real: WER 21,6% (`pt`) / 23,5% (auto); atraso 3,1–3,2 s | foi o padrão até 2026-11-21; trocado pelo turbo por escolha do dono, mesmo um pouco melhor nessa gravação | [pesquisa-asr.md](pesquisa-asr.md) |
| `large-v3-turbo` | tempo real | gravação real: WER 25,5% (`pt`) / 29,4% (auto); atraso 3,3–3,6 s; inventou "Hello"/"Tchau" no silêncio do começo | **em uso** | [pesquisa-asr.md](pesquisa-asr.md) |
| `faster-whisper-large-v3` no Speaches 0.9.0-rc.3 | arquivo | fala do usuário (20 frases, 2026-11-22): WER 7,5% (0.8: 8,0%), mas frases sem ponto final e começando com minúscula ("my aunt's life near the beach but they never swim in the sea"); não devolve a confiança das palavras. A 0.9 sempre corta o áudio por VAD e transcreve os pedaços em lote (`BatchedInferencePipeline`), sem o texto anterior como contexto; não dá para desligar | não usado: a montagem das frases depende da pontuação, e a correção da confiança | abaixo |
| `large-v3-turbo` (`deepdml/faster-whisper-large-v3-turbo-ct2`, 1,5 GB) no Speaches | arquivo | 2026-11-23, opções padrão: 49 gravações do usuário WER **8,1%** contra 6,0% do large-v3 (37 trocas contra 26); audiolivro de 17 min transcrito em **58 s** contra 192 s (3,3× mais rápido), mas 37 palavras diferem do large-v3 e quase todas pioram: pulou uma frase inteira ("you disgusting little beast or you filthy nuisance or you miserable creature"), "murmured" → "and wermord", "Aunt" → "and"; acertou "aunts" onde o large-v3 ouviu "arts" | não adotado: nos arquivos a qualidade vale mais que a velocidade; cópia do Speaches apagada em 2026-12-14 (1,6 GB; o WhisperLiveKit usa outra, no volume dele); para baixar de novo, com o Speaches ligado: `curl.exe -X POST http://localhost:8000/v1/models/deepdml/faster-whisper-large-v3-turbo-ct2` | recomendado em artigos de 2026 (Gladia, Google) pelo equilíbrio velocidade/precisão, sem números para português |
| Qwen3-ASR-1.7B (`Qwen/Qwen3-ASR-1.7B`, ~2 bi de parâmetros, bf16) + Qwen3-ForcedAligner-0.6B para o tempo das palavras | arquivo | 2026-11-25, mesma normalização do texto nos dois. Frases curtas, contra o large-v3 do Speaches: FLEURS pt 4,10% (Whisper 3,82%), FLEURS en **4,50%** (6,83%), CORAA **16,48%** (19,60%), AMI **14,53%** (20,02%); 400 frases em 78 s, lote de 16, pico de 6,7 GB. No filme de 2 h (voz separada, contra a legenda SDH): erro por trecho 17,7% sem a lista de nomes e 20,7% com ela (Whisper 10,1%); nomes 47% / 73% (Whisper 88%); 850 / 347 palavras fora de qualquer legenda (Whisper 33): escreveu grunhidos como palavras. 10 min para o filme com lote de 4 (9,6 GB de pico); com lote de 8 encheu os 12 GB e não terminou em 6 h. Erros vistos: números por extenso, trecho repetido ("about forty of the about forty"), palavra inventada | não adotado: ganha nas frases curtas, mas perde feio no filme, que é o uso real. Imagem e modelos apagados do disco | para testar de novo: `docker pull qwenllm/qwen3-asr:latest` (42,9 GB; traz vLLM e PyTorch) e, dentro dele, `Qwen3ASRModel.from_pretrained("Qwen/Qwen3-ASR-1.7B", forced_aligner="Qwen/Qwen3-ForcedAligner-0.6B")` baixa os modelos do Hugging Face (4,7 + 1,7 GB) |
| `openai/whisper-large-v3` ajustado com LoRA (r=32, todas as camadas de atenção e MLP; 57,7 mi de pesos treinados) nas legendas do filme | arquivo | 2026-11-26, [scripts/treino](../scripts/treino/README.md). Treino na 1ª metade do filme (225 trechos cortados no tempo da legenda SDH, voz separada), medida na 2ª (225 trechos, 2.301 palavras), transformers fp16, 5 hipóteses, refaz com temperatura se o texto sair repetitivo. Erro por palavra: original **8,47%**, LoRA 3 épocas **7,82%**, LoRA 1 época **8,00%**. Trechos de até 3 palavras: 32,6% / **43,3%** / 36,2%; de 4 a 10: 8,0% / 6,4% / 7,5%; de 11 ou mais: 6,5% / 5,2% / 5,6%. Com 3 épocas decorou a 1ª metade e escreveu "Jerrod, our king!" em trechos curtos ("Okay.", "Shh.", "Jax!"); com 1 época isso sumiu, mas trocou palavras curtas ("Never!" → "Beaver!", "Grab it!" → "Rabbit!"). Acertou o que o original errava ("Rise now.", "This one's got the amulet"). **Com mais dados (mesmo dia):** treino na 1ª metade do filme + episódios 1–3 de *Malcolm in the Middle* (551 trechos, 83 min de fala, 2 épocas, 24 min), medida no episódio 4 (159 trechos, 3.744 palavras) e na 2ª metade do filme. Episódio 4: original **6,65%**, LoRA **5,69%**; até 3 palavras 20,0% / 20,0%; 4 a 10: 6,8% / 5,3%; 11 ou mais: 6,4% / 5,5% (a lib nos mesmos trechos: 9,59%). Filme: **7,91%** (original 8,47%); até 3 palavras 36,2% (original 32,6%). Ainda inventa em fala curta do filme ("Never!" → "You little bitch!"). Treino na RTX 3060: pico de 4,05 GB, ~1,2 s por trecho (13 min para 3 épocas, 4,5 min para 1); avaliação com lote de 4: pico de 8,3 GB. Avaliar com lote de 16 e 5 hipóteses pediu 24 GB, transbordou para a memória comum e levou 2,4 h; sem limite de tokens o original entrou em loop nos trechos curtos (177% de erro neles)  **No Speaches (mesmo dia):** o adaptador do 2º treino juntado ao modelo e convertido para CTranslate2 fp16 ([converter.py](../scripts/treino/converter.py)), medido contra o `Systran/faster-whisper-large-v3` nas mesmas frases: FLEURS pt-BR 3,82% → 3,66%, FLEURS en 6,83% → 5,27%, CORAA (português espontâneo) 19,60% → 20,28%, AMI (reunião em inglês) 20,02% → 19,61%, gravações do usuário (42 frases, 499 palavras) 2,4% → 3,0% (11 → 14 trocas). **Na lib inteira** (`transcritor arquivo --modelo`, com voz separada e cortes da lib), contra a legenda SDH: episódio 4 **8,79% → 9,99%** (3.678 → 3.836 palavras transcritas), filme inteiro **9,49% → 15,38%** (5.257 → 5.903 palavras; 217 fora de qualquer legenda contra 33). O modelo treinado escreve interjeições e falas nos trechos sem fala que a lib manda ("Oh! Hmm. Ugh! Shit."), porque só viu trechos cortados no tempo de uma legenda, sempre com fala; e a metade do filme usada no treino entrou na conta, o que só favoreceria o LoRA | não adotado: melhora trechos com fala, mas na lib piorou o episódio de fora (+1,2 ponto) e o filme (+5,9 pontos) por inventar texto em trechos sem fala, e não melhorou o português espontâneo nem as gravações do usuário. Para tentar de novo: incluir no treino trechos sem fala com texto vazio, e muito mais títulos | ficaram a imagem `transcritor/treino:whisper-lora` (`docker build -t transcritor/treino:whisper-lora scripts/treino`) e o volume `transcritor-treino-hf` com o large-v3 original (2,9 GB, baixa de novo no 1º uso); o modelo convertido (3 GB) foi apagado do cache do Speaches — para refazer, `converter.py` e os passos do [README do treino](../scripts/treino/README.md) |
| idem, 4º teste: + 25% de trechos **sem fala** com texto vazio (`montar_pares.py --silencio 0.25`) e 1ª metade do Derry (lora3, legenda SDH em inglês; o lora da 1ª rodada pegou a SDH em português) | arquivo | 2026-12-09, Whisper sozinho nos trechos (original → lora3): E04 7,96% → 7,21%; 2ª metade do MK2 10,80% → 9,76%; 2ª metade do Derry 16,95% → 15,09%; texto inventado nos trechos sem fala 16/16 → 15/16, 48/54 → 28/54, 12/14 → 9/14. A lib inteira no Derry: 9,8% (corta os silêncios antes). Combinação "o LoRA decide se há fala, o texto vem do original": 7,91% / 9,71% / 16,17%; teto escolhendo a melhor das duas por trecho: 6,2% / 7,1% / 13,4%. Adaptador 221 MB, 57,7 mi de 1,60 bi parâmetros, ~31 min de treino sozinho, 4,1 GB de VRAM | **não adotado**: na lib inteira (Speaches, modelo convertido 2,9 GB em CTranslate2 fp16; `filme_wer.py`, 2ª metade do MK2 e do Derry) piorou nos três: E04 4,70% → 5,40%, MK2 6,36% → 6,93% (palavras fora das legendas 23 → 46), Derry 12,29% → 16,49% (13 → 17). A lib já corta os silêncios, então o ganho nos trechos não chega nela; o Derry original veio do cache da transcrição do mesmo dia. Adaptadores (lora, lora3) e o convertido `ct2_lora3` apagados em 2026-12-10 com o OK do usuário; refazer com `dados/treinos/whisper/v2/cadeia.sh` (pares já montados), `treinar.py` e `converter.py`. Combinação pela confiança (`dados/treinos/whisper/v2/combinar.py`, confiança por trecho e por palavra do `avaliar.py`): por trecho 7,61% / 11,02% / 16,33%, palavra a palavra 7,69% / 10,37% / 15,86%; nenhuma ganha do lora3 sozinho (a confiança não diz qual acertou): **combinação descartada** | [treino.md](treino.md) |
| Voxtral Mini Realtime, Parakeet TDT v3, Canary-1B-v2 | só pesquisa | números de benchmark coletados; não instalados | não testados aqui | [pesquisa-asr.md](pesquisa-asr.md) |

### Tradução e análise

| Modelo | Uso testado | Resultado | Decisão | Detalhes |
|---|---|---|---|---|
| `translategemma:4b` | frases | acerta "banco" pelo contexto com o prompt de tags; erros de gramática em texto literário ("convencê-me") | **em uso no tempo real** | [etapa-2.md](etapa-2.md) |
| `translategemma:12b` | frases | corrige os erros do 4b; 5/64 frases perderam as tags (a lib refaz sem contexto); em frase curta às vezes inventa frases a mais ("Hurry!" → "Apresse-se! Rápido! Corra! Não perca tempo!": a lib refaz sem contexto e corta o excesso); errou "Giant Peach" → "Gigante Pera" no título | em uso no arquivo até 2026-12-11 (trocado pelo Hy-MT3 7B); apagado do Ollama em 2026-12-14 para liberar 8,1 GB; para voltar: `docker exec ollama ollama pull translategemma:12b` | [etapa-2.md](etapa-2.md) |
| `tencent/Hy-MT3-7B-GGUF` Q4_K_M (5,15 GB, Apache 2.0; no Ollama como `hy-mt3:7b`, criado do GGUF: o Ollama 0.40.16 roda a arquitetura `hunyuan-dense` e usa o template jinja do arquivo; o Magnitude não roda) | frases (2026-12-11; MK2 em inglês, 151 frases; Malcolm S01E01 10 min, 163; Thunderbolts 10 min a partir de 20:00, faixa em inglês, 145; sempre 2 antes/2 depois, temperatura 0) | **MK2:** sentido 150/151 × 150/151 (a conferência da lib não separa os dois); **omissão 2/151 × 21/151** (régua qwen3:14b; a maioria das omissões do translategemma é palavrão amaciado — "First, fuck off" → "Primeiro, vá embora" — e referência trocada: "Big Trouble in Little China" → "Aventura na China?"); preferência cega (qwen3:14b, ordem sorteada) 68 × 46, 37 empates; "Are they magic fighting pills?" → "São pílulas mágicas de combate?" (translategemma: "pílulas para lutar contra magia"). **Malcolm:** sentido 160 × 159/163, **omissão 5 × 15**, preferência 73 × 59 (31 empates). **Thunderbolts:** sentido 141 × 140/145, **omissão 6 × 16**, preferência 64 × 48 (33 empates); a lib aplaina gírias ("smoking gun", "clean slate", "juicy"); o Hy erra às vezes ("Duck time" → "Hora do pato", "o Val" para a Valentina, "two layovers away" → "a dois escalas"). **Pedido:** o do README ("[Background Information]" + "[Source Text]") com "translate only… even if it is incomplete; do not complete it with the background information" (com o do README, o pedaço "What are", que o Whisper ouviu nos grunhidos do Malcolm em 0:09, virava a fala seguinte inteira; com o acréscimo, "O que você está": melhora, não resolve); MK2 com o acréscimo: omissão 2/151, preferência 64 × 47 (40 empates), 37 de 151 saídas mudam. **Prova pela lib** (dublagem de 90 s, avaliação automática): Thunderbolts graves **2 × 4** (sentido errado 1 × 3); Malcolm graves 5 × 3: 2 iguais nas duas (voz do gênero trocado), 1 falha da voz no mesmo texto, 2 da tradução (o pedaço "What are" e "Whee!" → "Uiiii!", que a voz gerou como "UUUU"); medida com o pedido do README, antes do acréscimo. Tempo: **0,31 s/frase na GPU** pelo llama.cpp b13084 (`-ngl 99 -c 4096`, carga 5 s, pico ~5,7 GB); pelo Ollama mediana 0,6–0,7 s/frase e 6,5 GB de VRAM; 4,1 s/frase na CPU | **em uso** (`ModeloFrases`, desde 2026-12-11, decisão do usuário pelos resultados); tempo real segue no `translategemma:4b` (o Hy-MT3 1.8B não foi medido) | `dados/testes/magnitude/traducao.py`, `julgamento*.json`; prova em `dados/testes/hy-mt3-prova` |
| **Qwen4-35B-A3B** em 4 bits (`magnitudedev/Qwen4-35B-A3B-GGUF` NVFP4, 44,8 GB) e 3 bits (`ISTA-DASLab/Qwen4-35B-A3B-GSQ-RCO-GGUF` IQ3_XXS, 38,2 GB), Apache 2.0 nos dois; motor Magnitude, fora do Ollama, com o modelo dividido entre GPU, RAM e SSD | tradução das frases, adaptação da dublagem, intenção e código (2026-12-11; sem raciocínio, temperatura 0) | **Velocidade** (a mesma pergunta 3 vezes, ~1 GB de RAM livre): 4 bits 12,0 / 7,8 / 18,3 tok/s; 3 bits 17,2 / 24,5 / 30,7 tok/s (o Magnitude previa ~49 e ~64). Carga ~1 min; GPU total em uso 11,4 e 10,3 GB (com a área de trabalho): não cabe junto com outro modelo. **Código** (uma função curta, 8 testes): 8/8 nos dois, 26 s e 20 s. **Tradução, MK2, 151 frases**, pedido de instrução da lib, mesmos juízes do Hy-MT3: sentido 150/151 nos dois; omissão **11 e 6** (Hy-MT3 2, `translategemma:12b` 21); preferência cega contra o `translategemma:12b` 73 × 44 e 61 × 50 (Hy-MT3 68 × 46 e, com o pedido final, 64 × 47; Qwen contra Hy-MT3 direto: não medido); 4,2 e 2,1 s/frase (Hy-MT3 mediana ~0,6); "magic fighting pills": o 4 bits acerta, o 3 bits erra ("Essas pílulas dão poderes mágicos?"). **Adaptação, Malcolm, 48 falas**, julgada pelo `gemma3:12b`, sem / com exemplos: sentido 90% / 77% (4 bits) e 94% / 67% (3 bits), contra 58% / 90% do `gemma3:12b` no mesmo pedido e 98% do texto que a lib entregou na v37; ênfase 75% / 63% e 67% / 71% (`gemma3:12b` 67% / 63%). **Intenção** pelo rótulo respondido (o Magnitude não devolve chances: AUC não medida), não literais achadas e sinceras marcadas por engano: MUStARD++ 53/60 e 37/60 (4 bits), 48/59 e 25/60 (3 bits; 1 fala sem resposta válida), `gemma3-intencao` 54/60 e 25/60, Mistral 50/60 e 19/60; 40 marcas 13/16 e 7/24 (4 bits), 7/16 e 5/24 (3 bits), `gemma3-intencao` 8/16 e 0/24, Mistral 5/16 e 1/24. Cai ("worker lost") quando o SSD não acompanha: com download rodando ou contexto de ~100 mil tokens. Thunderbolts e dublagem completa: não medido | não adotado na lib: omite mais e é mais lento que o Hy-MT3 na tradução, marca mais sinceras que o `gemma3-intencao` e ocupa a GPU inteira. O de 3 bits fica instalado para uso avulso (chat, OpenCode); o de 4 bits foi apagado em 2026-12-11, com o OK do usuário | `dados/testes/magnitude` (LEIAME.md); modelos em `D:\Projetos\transcritor-dados\modelos\magnitude`; baixar o de 4 bits de novo (45 GB): `magnitude models pull hf:magnitudedev/Qwen4-35B-A3B-GGUF/NVFP4/Qwen4-35B-A3B-NVFP4-00001-of-00002.gguf`. A pasta `models--magnitudedev--…` que sobrou (1,6 GB) tem o DFlash2, o acelerador que o de 3 bits usa, e o leitor de imagens: não apagar |
| `gemma3:4b` | frases | mistura as frases vizinhas na resposta e inventa frase | não usado para frases | [etapa-2.md](etapa-2.md) |
| `gemma3:4b` | palavra solta | certo com a tradução da frase como pista ("banco" → bench/bank); erra expressões idiomáticas ("call" → "ligar") | **em uso** | [etapa-2.md](etapa-2.md) |
| `gemma3:4b` | análise de sentido | 6,4 s/frase, mas tipos sem sentido e 7/66 traduções de bloco erradas | não usado | [etapa-4.md](etapa-4.md) |
| `gemma3:4b` | correção da transcrição | mesmo WER que o 12b na fala do usuário (8,0% → 7,1%), mas repetiu palavra ("quite quite") | não usado | abaixo |
| `gemma3:12b` | correção da transcrição | ver [Correção de palavras ouvidas errado](#correção-de-palavras-ouvidas-errado) | **opcional** (ligada por padrão de 2026-11-23 a 2026-11-24; desligada depois da 4ª rodada) | abaixo |
| `gemma3:12b` | análise de sentido | 72/72 blocos e traduções certos no teste; expressões com nota | **em uso (opcional)** | [etapa-4.md](etapa-4.md) |
| `gemma3:12b` com imagem (quadro do meio da fala) | revisar a tradução da dublagem com a cena (2026-11-30, Malcolm S01E01: o pedido do jeito falado da lib + "corrija a tradução que não tem o sentido do original nesta cena"); e sem imagem, traduzir de novo com as falas vizinhas | com imagem, 2 vezes cada: "beginning to thin out" (a Lois raspa os pelos das costas do Hal; profissional "ficar ralos") → "começando a emagrecer" (sem imagem: "…a entender a real", "…a clarear"); "Beneath me" → "Debaixo de mim" (sem imagem: "Ah, moleza."); "Não tenho medo seu" → "…medo de você"; em 11 falas boas, 7 iguais, 3 com o mesmo sentido, 1 duvidosa ("não zoa dele") e 1 estragada ("Isso não é que eu tiro boas notas."); 2,6–6 s por fala; GPU inteira 10,4–10,6 GB (~9,3 GB do Ollama com a imagem) | **não adotado**: não acerta os casos e estraga falas boas | abaixo, "Personagem e sentido pela cena" |
| `google-bert/bert-base-cased` | homófonos e conferência da correção (inglês) | 0 trocas indevidas no audiolivro; barrou "leave" → "live" | **em uso** | abaixo |
| `neuralmind/bert-base-portuguese-cased` (BERTimbau base) | homófonos e conferência da correção (português) | "cela" → "sela"; erra "concerto"; 6 trocas indevidas em 320 palavras de exemplos do Wiktionary | **em uso** | abaixo |
| `FunAudioLLM/Qwen-Audio-3.1-Jev-Tiny` (Qwen3.5-0,8B + codificador de áudio de ~160 M; 1,9 GB; **CC BY-NC-SA 4.0**, uso não comercial), rodado na CPU (float32, Windows, PyTorch 2.9.1, pacote `qwen-audio-jev` 0.6.0 do repositório oficial `QwenAudio/Qwen-Audio-Jev`), 2026-12-11 | ler emoção e ironia **pelo áudio** (proposta do usuário: modelo acústico + textual + fusão gerando direção de dublagem). Devolve a chance de cada opção numa passada, sem gerar texto | Emoção (acerto equilibrado, escolhendo entre as da base): emoUERJ **0,75** (raiva 0,73, alegria 0,71, neutro 0,71, tristeza 0,84; emotion2vec+ nas mesmas 377: 0,79, neutro 0,64); CREMA-D (600 falas, 100 por emoção, semente 42) **0,79** (emotion2vec+ nas mesmas: 0,86; tristeza 0,59 contra 0,81). Ironia, AUC MUStARD++ (120) / 40 marcas do usuário: com a frase na pergunta 0,56 / 0,80; só o áudio 0,65 / 0,82 (gemma3-intencao pelo texto: 0,79 / 0,92); no corte 0,2 marca as 16 não literais **e as 24 sinceras**. Média com o gemma3-intencao: 0,78 / **0,94** (n=40, dentro do ruído). 1,3–2,0 s por fala na CPU (~6 GB de RAM) | **não adotado**: na emoção fica abaixo do emotion2vec+ (só melhor no neutro, o ponto fraco dele); na ironia, pelo áudio, não separa sincero de irônico. Licença não comercial. A fusão com o texto pode ser revista com mais marcas | `dados/leitura-voz` (`jev_medir.py`, `comparar.py`, `resultados/`); pesos e ambiente apagados em 2026-12-11 (OK do usuário); refazer: baixar `FunAudioLLM/Qwen-Audio-3.1-Jev-Tiny` (1,9 GB) para `dados/modelos/qwen-audio-jev-tiny` e criar `.venv-jev` com torch 2.9.1+cu128 e `pip install "./repos/jev[hf]"` |
| `OpenMOSS-Team/MOSS-Audio-4B-Instruct` (Qwen3-4B + codificador de áudio, ~4,6 bi; 10,5 GB; Apache 2.0), bf16 na GPU (transformers 4.57.1, código do repositório `OpenMOSS/MOSS-Audio`), 2026-12-11 | o mesmo: emoção e ironia pelo áudio, e a "direção de dublagem" em JSON (intenção, emoções com intensidade, entrega vocal) | Pico de **9,8 GiB** de VRAM (só cabe com a GPU vazia; não roda junto do Ollama com modelo carregado nem do dublador), carga 35 s. Escolha pela chance do 1º dígito: emoUERJ **0,42**, CREMA-D **0,19** (diz "neutro" em quase tudo); ironia AUC 0,60 / 0,82 com a frase, 0,54 / 0,80 só o áudio, 0,3–0,5 s por fala. Descrição livre em JSON nas 40 marcas: 40 de 40 JSON válidos, 20,8 s por fala; intenção não literal em 5 das 16 irônicas e 0 das 24 sinceras; intensidade da emoção 0,8 em todas as falas | **não adotado**: pior que o emotion2vec+ na emoção e que o gemma3-intencao na ironia; a descrição sai em formato bom, mas repete os mesmos valores. Não vale um LoRA nele antes de um conjunto rotulado de atuação | `dados/leitura-voz` (`moss_medir.py`, `resultados/moss_*.json`); pesos e ambiente apagados em 2026-12-11 (OK do usuário); refazer: baixar `OpenMOSS-Team/MOSS-Audio-4B-Instruct` (10,5 GB) para `dados/modelos/moss-audio-4b-instruct` e criar `.venv-moss` com torch 2.9.1+cu128, transformers 4.57.1, accelerate, einops, tiktoken, soundfile (o código vem de `repos/moss`) |
| `audeering/wav2vec2-large-robust-12-ft-emotion-msp-dim` (wav2vec2 large, 661 MB; **CC BY-NC-SA 4.0**, mesma família do detector de gênero/idade), na CPU (PyTorch 2.9.1, transformers 4.57.1), 2026-12-11 | nota contínua de ativação (calmo → intenso), positividade e dominância de cada fala: a "intensidade" da direção de dublagem e régua da emoção da dublagem sem escuta | **Ativação confiável**: emoUERJ (pt-BR) raiva 0,81, alegria 0,74, neutro 0,45, tristeza 0,33, AUC 0,98 de raiva contra neutro+tristeza; CREMA-D, mesma frase e ator gravada fraca e forte: forte > fraca em 380 de 455 (84%). Positividade fraca (alegria contra raiva/tristeza, AUC 0,67). **Ator × dublagem fala a fala** (Derry e Superman, 156 falas ≥ 1 s, vozes separadas pelo Demucs): ativação da profissional segue a do ator com Spearman **0,82**, a da lib v28e com **0,41**; nas 20% mais fortes do ator a lib fica 0,22 abaixo (profissional +0,05); lib mais de 0,15 abaixo em 42 falas (profissional 1). Dominância 0,77 / 0,37; positividade 0,18 / 0,05. 0,44–0,56 s por fala na CPU | **régua experimental, fora da lib**: mede o que o ouvido reclamava ("falta emoção") sem escuta e mostra a profissional bem acima da lib. **Versão atual** (834307c: adaptador v17 + curva do ator; traduções antigas dos dois trechos, `--tentativas 1`, medida nas mesmas 156 janelas): r **0,48** (Derry 0,36, Superman 0,45; v28e 0,44 / 0,35); diferença para a v28e com IC 95% de −0,04 a +0,19, não conclusiva. Nas 20% mais fortes fica 0,08 abaixo do ator (v28e 0,22), mas nas 20% mais calmas fica 0,22 acima (v28e 0,09; profissional 0,17); mais de 0,15 abaixo em 15 falas (v28e 42), mais de 0,15 acima em 52 (v28e 21; profissional 42): subiu quase tudo junto, falta segurar as calmas. Dublagem: Derry 55,7 min, 13 graves de 137; Superman 86,1 min, 30 graves de 207 | `dados/leitura-voz` (`dim_medir.py`, `analisar_dublagem.py`, `resultados/dim_*`); pesos em `dados/modelos/audeering-msp-dim` (baixados pelo `curl` do huggingface.co: o `requests` do Python recusa o certificado do antivírus) |
| `3loi/SER-Odyssey-Baseline-WavLM-Multi-Attributes` (WavLM large, 1,3 GB; **MIT**), `tiantiaf/wavlm-large-msp-podcast-emotion-dim` e `tiantiaf/whisper-large-v3-msp-podcast-emotion-dim` (Vox-Profile, RAIL não comercial), na CPU, 2026-12-14 | ativação e dominância no juiz de emoção, no lugar do audeering msp-dim | 156 falas do Derry e do Superman, ator × profissional dentro do personagem: ativação **0,81** (odyssey), 0,75, 0,74, contra 0,73 do msp-dim; nota do ator 0,657, 0,637, 0,625, contra 0,620; 0,36–0,58, 0,73 e 2,64 s por trecho. VRAM não medida | **odyssey em uso no juiz** (fora da lib); os dois Vox-Profile **não adotados** | abaixo, "Juiz de emoção contra a dublagem profissional" |
| `gemma3:12b` com nota de contexto na fala encurtada (5 versões com as 3 falas vizinhas de cada lado + nota de 1 a 5 lida pelos `logprobs`), 2026-12-11 | escolher a versão curta da dublagem pela naturalidade no contexto, e não só pelo sentido (hoje: 1 versão, sem vizinhas; passou "Vc me precisa.") | 83 falas encurtadas do Derry e do Superman, 24 marcadas como ruins na leitura do Claude antes de ver as notas (não é marca do usuário): AUC **0,70** para achar a ruim; corte 3 pega 9 de 24 e acusa 9 das 59 boas. Escolhendo a maior nota, 36 falas mudam, 14 delas ruins; na leitura, 8 das 14 ficaram boas ("Vc me precisa." → "Precisa de mim."), mas 2 boas viraram erro ("Transcrição CastingWords" → "Falou com ele? Quem?"). As regras da lib e o juiz de sentido não foram aplicados às versões novas. Cerca de 6 s por fala. **Na lib** (`EncurtarPeloContexto`: a curta de sempre + 5 versões → regras → nota → juiz de sentido → volta à completa abaixo de `NotaMinimaCurta` 3,0), mesmas 83 falas, só texto: das 24 ruins, 8 trocadas e 4 voltam à completa; na leitura do Claude 9 ficam resolvidas e 12 seguem iguais, porque a nota dá 4 ou 5 a várias delas ("Sei que não direi isso." 4,0); das 59 boas, 26 trocadas (3 pioram claramente, como "Acampamento perto." → "Está perto.") e 5 voltam à completa; nenhuma invenção como a do CastingWords. 10,4 s por fala. O corte 3,0 foi visto nestas mesmas falas. **Derry, 10 min, dublado com a opção ligada** (mesmas vozes do cache nas falas iguais, `--tentativas 1`): 21 de 137 falas mudam de texto; encurtadas 29 → 27; graves 13 → 11 (saem 4: "Vc me precisa.", "Acampamento perto.", "Pelagem negra da meia-noite." e a curandeira; entram 2: "Ele gosta de encontrar pessoas mortas." volta à completa e sai rápida e cortada, e "Tem algum lugar bom pra..." com voz de mulher); nota geral 9,0 nas duas. **Escuta do usuário (14 trechos, A/B sorteado): "Nenhuma atende" nos 14**; nas notas, voz sem emoção em 13, texto errado em pelo menos 8, voz fechada em 5. Onde ele comparou os textos, a versão nova foi a menos errada (passarinhos, medo sem fim). Em 5 trechos a tradução direta já estava certa e o encurtamento a estragou ("Nós vamos embora." → "Vamos embora." / "Vamos sair."); 15 das 29 encurtadas passavam do tempo em até 1,3×, o limite de aceleração (`dados/testes/fala-curta/derry/escolhas.json`) | **não adotada como padrão** (fica como opção, desligada): escolher melhor a curta não resolve o que o usuário ouve. A abreviação de conversa ("vc", "pq", "tb") passa a ser recusada sempre | `dados/fala-curta` (`testar.py`, `resumo.py`, `resultado.json`; na lib: `medir/`, `resumo_lib.py`, `resultado_lib.json`) |
| `gemma3:12b` na naturalidade da tradução completa (comparação em pares nas duas ordens + reescrita mínima), 2026-12-12 | tirar da dublagem frases de Portugal ou quebradas ("Nós os dois, então.", "Mitig, que era aquelas coisas?") | 135 falas do Derry e do Superman (35 ruins, 100 boas, na leitura do Claude antes das notas; 5 das ruins apontadas por uma IA que ouve áudio). **Nota de contexto de hoje:** AUC 0,88; corte 4 pega 22 das 35 e 3 dos 5 casos, com 12 falsos em 100. **Notas novas só de português falado** (6 pedidos): AUC 0,68 a 0,84, piores; a nota muda só com os espaços do JSON do pedido ("Nós os dois, então." 2,0 com espaços, 3,5 sem), então não serve de corte. **Pares** (qual das duas se diria?): `gemma3:12b` 18 de 21 certos, `qwen3:14b` 18, `hy-mt3:7b` 17. **Na lib** (`RevisarNaturalidade`), reescrita + regras + preferência acima de 0,9 + juiz de sentido: 8 das 35 ruins corrigidas e 6 das 100 boas mexidas, sem estragar nenhuma das 6. **Texto inteiro de 10 min, na leitura do Claude:** Derry 121 falas, 5 voltam do jeito falado à tradução e 5 são reescritas (certas 4 dos 5 casos; 1 piora, "Um por um." → "Por um."); Superman 197 falas, 6 voltam e 12 reescritas (3 pioram, como "É disso que viemos." → "É isso que viemos."); Malcolm 208 falas, 1 volta e 11 reescritas (2 pioram, como "seu único filho sem um registro" → "seu filho único sem registro"). Nenhuma das 12 voltas piorou. Tempo só da reescrita: 1,3 a 1,9 s por fala. Não resolve a fala encurtada ("Serão só pássaros."): nas curtas, comparar com a completa acusou 3 de 24 ruins e 11 de 59 boas **Dublagem inteira do Derry (v4, 10 min, 3 tentativas, mesmas opções da v3 e o corte na pontuação novo):** 21 das 132 falas mudaram de texto; graves 8 → 7 (saiu "Mitig, que era"), geral 9,05 → 9,02, UTMOS 5,89 nas duas, não liberada; aceleradas 107 → 106, encurtadas 23 → 21. Nos 14 trechos da escuta, o juiz deixa 5 sem problema nas duas versões: melhoram 08, 09 e 11, pioram 02, 06 e 13 (fim abrupto), e "atropelada" cai de 3 para 2. O encaixe no tempo ainda estraga texto certo: "desmembrar" sumiu da 01. Tempo 98,0 min contra 67,2 da v3. Escuta do usuário: pendente | desligada na v4; **ligada por padrão desde 2026-12-13**, com a trava de ideia perdida (linha seguinte): a volta à tradução só acertou; a reescrita acerta mais do que erra, mas 6 das 28 pioraram | `dados/testes/autocorrecao/derry4/naturalidade` (`reguas.py`, `par.py`, `formato.py`; na lib: `medir-lib/`, `lib_*.log`) |
| `gemma3:12b` como trava de ideia perdida (palavras de conteúdo que somem sem outra no lugar **e** chance acima de 0,9 de "perdeu ação, coisa, pessoa, quantidade…"), 2026-12-13 | a fala encurtada e a reescrita deixarem de cortar palavra de sentido ("desmembrar"; "Um por um." → "Por um.") | Rótulos do Claude, dados antes de medir. **Pela lib:** 251 pares do Derry, Superman e Malcolm (40 duvidosos fora): pega **21 de 33** ruins e recusa **9 de 178** boas; em 61 pares novos, não usados para escolher a regra, **8 de 13** e **3 de 48**. Não pega a troca de sentido com palavra no lugar ("Um por vez." → "Um só.", "Mas somos afortunados." → "Somos felizes."). Alternativas piores: só as palavras que somem 5 de 33; pergunta por ideia em português, recusa 73% das boas; alinhar cada ideia, 11 de 33 e 11 min por 251 pares. **Escolha da curta inteira, sem e com a trava** (o modelo sorteia, então parte das trocas não é dela; medida antes do ajuste que ignora "que", "do" e outras repetidas só de gramática): nas 83 falas marcadas, 19 mudam e as que ficam na completa vão de 14 para 19; nas 28 disparadas da v4 do Derry, 3 mudam e 5 → 4. "Vai mesmo arrastar um urso sozinho?" é recusada e sai "Vai desmembrar e arrastar um urso sozinho?". Tempo por fala igual (7,5 → 7,7 s; 8,3 → 8,1 s). **Reescritas já aceitas** (78: Derry, Superman, Malcolm e conjunto rotulado): antes do ajuste, recusa 4, duas delas o "Por um." do Derry e duas boas do conjunto ("Porquê?" → "Por que?", que o ajuste libera, e "finge que nada" → "finge que está tudo bem") | **adotada** na fala encurtada e na reescrita; com ela, `RevisarNaturalidade` passa a **ligada por padrão** (decisão do usuário depois da v4). Dublagem inteira com a trava: não medida | `dados/testes/autocorrecao/derry5` (`sentido/`, `medir/`, `curtas.json`, `naturais.json`, `pares_lib.json`) |
| emotion2vec+ large relativo ao personagem, audeering msp-dim e fração da voz com tom (Praat) no **áudio do ator**, 2026-12-13 | trocar a fonte da etiqueta de emoção da dublagem (hoje `gemma3:12b` pelo texto) | 339 falas do Derry e do Superman contra a dublagem profissional da mesma fala. **Classe de emoção** (acerto onde a profissional tem emoção, 204 falas; kappa em todas): gemma pelo texto 12%, 0,08; emotion2vec absoluto 20%, 0,16; relativo ao personagem 23%, 0,12; só com a profissional acima de 0,6: 14%, 23% e 27%. **Intensidade** (ativação, ator × profissional, Spearman): Derry 0,63, Superman 0,77; "o gemma marcou emoção" × ativação da profissional 0,15 e 0,17. **Sussurro** (menos de 30% com tom): no Derry o ator sussurra em 22 de 129 falas e a lib marca 19, 12 delas certas; no Superman, em 11 de 200, e a lib marca 18, 2 certas. "By one." e "Run!" são sussurro do ator e saíram com "shouting"; "You need me." não é sussurro (ativação 0,73, 92% com tom). Ator e profissional sussurram juntos em 11 (Derry) e 3 (Superman) | classe de emoção **não adotada** (pouco confiável); intensidade e sussurro lidos do ator são candidatos, medidos na linha seguinte | `dados/testes/autocorrecao/derry5/emocao` (`relativo.py`, `sussurro.py`, `e2v.json`, `dim.json`) |
| Adaptador v21 (do v17 passo 1500, 500 passos: nível da fala do ator como entrada, `treinar.py --nivel`; tom relativo ao grupo de voz; referência sorteada no grupo, `--grupos`), 2026-12-15 | a voz dublada acompanhar as falas calmas e fortes do ator | 3.065 pares, 38,5 min, 4,62 s por passo, pico 3,24 GB em uso (5,70 GB reservados). **Nível normal:** de −4,4 a +4,4 dB a ativação (msp-dim) muda +0,003 [−0,019; +0,023] em 23 falas (a profissional, +0,087). **Nível amplificado na entrada:** 2x +0,092 [+0,070; +0,115] em 18 falas, 3x +0,116 [+0,084; +0,148] em 17. **v17 × v21 com 2x** (Derry e Superman, 62 de 145 falas com voz aprovada nos dois): inclinação contra a profissional 0,32 → 0,42 (diferença [+0,02; +0,18]; meta 0,50); dentro do personagem 0,18 → 0,29; calmas (8) +0,131 → +0,129 acima da profissional (meta +0,05); fortes (25) −0,182 → −0,146 (meta −0,10); ECAPA com a amostra 0,672 → 0,643 (−0,030 [−0,042; −0,018]); aprovadas no juiz: Derry 46 → 49%, Superman 39 → 36%, Thunderbolts 69 → 72%, diferenças dentro da margem; juiz de emoção (ainda com o msp-dim) 0,25 → 0,31, diferença +0,06 [−0,02; +0,14] | **não adotado**, o padrão continua o v17: as calmas não descem e a voz se afasta um pouco da amostra. Defeito nos dados: em `truque_de_mestre3`, `silent_hill_regresso` e `se_beber_1` a voz em inglês do v17 foi cortada com o atraso errado; são 707 dos 2.983 pares do v21 antes das repetições (24%). Retreino: cortar de novo ou tirar os três | `dados/treinos/omnivoice/v21/resumo.md` |
| Adaptador v22 (do v15 passo 1500, 1.500 passos: alvo com o volume em relação ao personagem, `alvos_volume.py`; nível da dublagem PT no treino e do ator na geração; atrasos corrigidos), 2026-12-15 | a voz dublada acompanhar as falas calmas e fortes do ator | 3.028 pares, 115,5 min, 4,62 s por passo, pico 3,23 GB em uso (5,09 GB reservados). Pedindo 5,7 dB, a voz muda 4,8 dB e a ativação +0,079 (v21: +0,003). Nota de emoção contra a profissional: (Odyssey) Derry + Superman 0,26 → 0,42 (IC 90% da diferença 0,062 a 0,243); Thunderbolts, fora do treino, 0,47 → 0,51 (−0,021 a 0,106). ECAPA com a amostra 0,672 → 0,640. Pela lib inteira, com `NivelAtor` (Derry + Superman, 203 falas): 0,23 → 0,33 (IC 90% 0,036 a 0,162), furos, sincronia e falas graves iguais (graves 46 → 48), timbre 0,01 a 0,03 pior; fim seco no som final igual (3,1% → 2,7% das falas; profissional 4,5%) | **adotado em 2026-12-15** no lugar do v17 (`modelos/emocao-v22`, volume `emocao/v22`); números em [treino.md](treino.md) |
| Adaptador v23 (do v22, 1.000 passos: referência com o nível oposto ao do alvo, `treinar.py --ref-contraste`; neutras até −3 dB 2 vezes a mais), 2026-12-19 | a voz dublada não copiar a energia da amostra do personagem nas falas calmas | 3.414 pares, 77 min, 4,62 s por passo, 5,82 GB reservados. Contra o v22 nas mesmas falas e sementes: nota de emoção (Odyssey, Derry + Superman, 60 falas) 0,39 → 0,43 (diferença +0,047, IC 90% −0,022 a +0,118); calmas (8) +0,13 → +0,15 acima da profissional; fortes (24) −0,124 → −0,100; inclinação 0,467 → 0,476; ECAPA 0,646 → 0,622 (−0,023 [−0,035; −0,011]); aprovadas Derry 39,5 → 50,0%, Superman 39,3 → 36,4%, Thunderbolts 73,1 → 67,7% (dentro da margem) | **não adotado**: subiu tudo um pouco sem acompanhar melhor, as calmas não descem e o timbre se afasta da amostra | [treino.md](treino.md), `dados/treinos/omnivoice/v23` |
| Adaptador v24 (do v22, 1.000 passos: alvos com ativação msp-dim até 0,45 repetidos 3 vezes, `treinar.py --calmas-ativacao`; 9,5% → ~28% dos pares), 2026-12-19 | a voz dublada descer nas falas calmas | 3.844 pares, 85 min, 5,1 s por passo. Contra o v22: nota de emoção (Odyssey, Derry + Superman) 0,40 → 0,40 (−0,008, IC 90% −0,110 a +0,087); calmas +0,173 → +0,154 acima da profissional (−0,019 [−0,065; +0,027]); fortes iguais; ECAPA −0,006; aprovadas dentro da margem. **v22 com o adaptador desligado** (mesmas falas): nota 0,42 → 0,08 e calmas +0,05, o excesso não vem do adaptador | **não adotado**: sem efeito | [treino.md](treino.md), `dados/treinos/omnivoice/v24` |
| Entrega lida do ator (`EntregaDoAtor`: sussurro = menos de 20% com tom; grito = 1,5 dB **e** 4 st acima do normal do personagem) na etiqueta do v17, 2026-12-13 | a voz sussurrar e gritar onde o ator sussurra e grita, mantendo o tipo de emoção do texto | **Leitura do ator**, pelas contas da lib no canal central: 26 de 33 marcadas são sussurro também pelo Praat; nas marcadas como grito a ativação da profissional é 0,80 (0,72 nas que o texto marca). **Bancada**, 93 falas do Thunderbolts fora do treino: 32 mudam de etiqueta; nelas, 4 sementes, o juiz aprova **95 de 128 com a etiqueta de hoje e 88 com a do ator** (4 falas melhoram, 10 pioram; diferença −7, IC90 −15 a +1). Emoção (emotion2vec, medida de versão, 28 falas com voz aprovada nas duas): contra o ator 0,20 → 0,15, contra a profissional 0,15 → 0,17, as duas dentro do ruído. Ativação onde a etiqueta ganha "shouting" 0,70 → 0,70 e onde perde 0,62 → 0,61: **o v17 não muda de intensidade com a etiqueta**. **Sussurro** (12 falas do Derry e do Superman, sem curva): a fração com tom mediana das vozes aprovadas vai de 0,69 a 0,64, e nenhuma das 15 sussurra (ator abaixo de 0,2 em todas): **o v17 também ignora "whisper"**. Com a **referência** desenhada já sussurrando, 8 de 11 aprovadas sussurram (mediana 0,09), mas passam menos no juiz (11 de 48, contra 19 de hoje e 15 com a etiqueta; falas muito curtas, "atropelada" e "longa demais") | **não adotada** (`EntregaDoAtor` desligada): a etiqueta muda e a voz não. Candidata: referência sussurrada do personagem nas falas que o ator sussurra; falta medir o timbre e a escuta | `dados/testes/autocorrecao/derry5/entrega` (`escolher.py`, `rotular_th.py`, `bancada.sh`, `comparar.py`, `suss.sh`, `suss_medir.py`) |
| Referência sussurrada do personagem (`SussurroDoAtor`, sem modelo novo), 2026-12-13 | sussurrar onde o ator sussurra, com a voz da mesma pessoa | **Mesma pessoa** (ECAPA contra a voz normal do personagem, blocos de ~2 s): dublagem profissional sussurrada 0,38 (p10 0,24; outra pessoa 0,06); voz desenhada com "whisper", a da escuta, **0,14**; a amostra do próprio personagem com a vibração trocada por ar (LPC) **0,39**; clonar a amostra normal pedindo "whisper" dá 0,91 a 0,95 e não sussurra. Vozes de mulher ficam perto de 0,2, e sem subir as formantes 3 de 4 soavam de homem. **Juiz**, 23 falas sussurradas do Derry, Superman e Thunderbolts, 4 sementes por rodada, aprovadas de 92: hoje 32, 39 e 36 (sementes 0–3, 4–7, 8–11); desenhada 37 (0–3); própria 25, 37 e 29 com de-ênfase 0,6, 0,8 e 0,7 (0–3); com 0,8 nas 4–7, 35; com 0,8 e 10% mais rápida nas 8–11, **36** (hoje 36). Pedir a duração da janela ao OmniVoice: 23, com 48 atropeladas contra 27. **Sussurro**: fração com tom mediana 0,72 → 0,22; 22 das 36 aprovadas abaixo de 0,25. **Derry v5** (10 min, 3 tentativas, 73 min): 20 falas sussurradas com a referência nova; juiz dos 14 trechos 5 aprovados, contra 5 da v4 (ganhou o 06, perdeu o 11); falas graves 7 contra 7; "geral" 8,85 contra 9,02, pelo UTMOS. **O UTMOS não serve para sussurro**: mediana 1,37 na profissional sussurrada (2,59 na fala normal dela), 1,55 no ator e 1,33 aqui | em teste, opção desligada: empata no juiz e sussurra com a voz do personagem; trocada pela da linha seguinte (na v5, só 1 dos 6 trechos avaliados tinha saído sussurrado) | `dados/testes/autocorrecao/derry5/sussurro` (`profissional.py`, `candidatas.py`, `rodar.sh`, `medir_bancada.py`) |
| Referência sussurrada com interpretação (`SussurroDoAtor`, sem modelo novo: OmniVoice e o conversor OpenVoice V2 do `dublador`), 2026-12-13 | o sussurro soar como sussurro sem trocar a pessoa | A amostra do personagem com ar no lugar da vibração, 0,25 s de silêncio e a mesma frase numa voz desenhada com "whisper", convertida para o timbre da primeira; sem a curva do ator. **Escuta cega por IA**, 6 trechos do Derry: a melhor em 5 de 6, sussurro ouvido em 5 (sim) e mesma pessoa nos 6; a v5, melhor em nenhum; a versão só com mais ar venceu o trecho 11 e soou rouca ou de outra pessoa em 03, 08 e 09. Semelhança com a voz normal (ECAPA) 0,34, contra 0,35 da referência anterior. **Trecho 11** ("Um por um."): a referência está boa (11% com tom, e sussurra "Eles" e o trecho 12); o texto é curto e quase só de sons vozeados, e as 3 tentativas aprovadas vibram 0,63 a 0,81, contra 0,16 a 0,30 nas 5 com mais ar. Por isso a lib escolhe a semente que menos vibra e, se nenhuma fica até 0,35, repete as sementes com a referência de mais ar. O código da lib refaz as 4 referências da bancada com diferença máxima de 1 em 32.768 | em teste, opção desligada; falta refazer a amostra sussurrada dos dois personagens velhos e redublar com a medida nova | `dados/testes/autocorrecao/derry6` (`refs.py`, `roteiro.py`, `medir.py`, `escuta`) **Na dublagem inteira** (Derry 10 min, v5 sem e v7 com `SussurroDoAtor`, 3 tentativas, 82,1 min contra 72,9): 21 falas marcadas; vibração mediana da voz gerada, pelo Praat, 44% → 25% (ator 5%, profissional 24%); a conta da lib dizia 25% → 10%, porque perde parte da vibração irregular; geral 8,85 → 8,89; graves 7 → 12, as 5 novas por "timbre diferente" em fala sussurrada (semelhança 0,25 a 0,43; a profissional sussurrada fica em 0,38). **Escuta cega por IA** (13 pares em que a fala mudou, a mesma IA duas vezes): v7 melhor em 4 e 4, v5 em 1 e 0, o resto igual, nenhuma ou sem resposta; a v7 ganhou nas duas só em "Tudo bem." e "Não.". As duas respostas deram o mesmo `melhor` em 8 de 15. Nos dois personagens velhos o sussurro quase não é ouvido: as referências deles ainda vibram 19 e 26% e as falas, 13 a 61%. **Medida trocada** (`FracaoVibrando` no lugar de `FracaoComTom` para julgar a fala gerada, limite 0,30): calibrada na bancada e conferida em 303 tomadas da v7, erro contra o Praat 0,136 → 0,047; das 292 tomadas de fala, recusa 130 (antes 15), e em 14 das 73 falas nenhuma das 4 sementes passa e entra a referência de mais ar (antes 0). Ainda sem dublagem nova com ela. |
| Detecção do sussurro no áudio do ator (contas da lib, sem modelo), 2026-12-13 | saber que fala sussurrar; a regra era menos de 20% com tom | **Rótulo independente**: 74 falas que a legenda para surdos de How I Met Your Mother marca "(whispering)" e outras 33.371 dos mesmos 84 episódios, canal central (as "33 marcadas" da linha da `EntregaDoAtor` são as que a própria regra marcou, não serviam). Antes: acha 49 de 74 e marca 4,5% das outras. **Agora** (fração com tom abaixo de ar/30, ou de 0,05; ar = dB de 2–4 kHz menos os de 80 Hz–1 kHz, acima do normal do personagem): **54 de 74 e 3,7%**; melhora nas temporadas pares (19 → 20 de 24) e nas ímpares (30 → 34 de 50). São 5 falas a mais em 74; parte dos falsos pode ser sussurro que a legenda não marcou ou a claque. HNR e volume junto com a fração com tom não somam nada; o ar de 2–6 kHz, que pediria áudio a 16 kHz, acha o mesmo. **Fora da calibração**: Derry 19 → 22 falas (entra "that has the endless fear."), Superman 13 → 9; a profissional também sussurra em 8 de 18 → 8 de 20 e em 3 de 13 → 3 de 9. **Não pega** "You need me.", "what were those things?" e "So what does it want?": 89 a 93% com tom, volume e ar do normal do personagem ou abaixo; nenhum dos 74 sussurros passa de 60%, e um corte que as pegasse marcaria quase tudo **Fala com menos de 0,8 s:** o ar não afrouxa mais o limite (só vale menos de 5% com tom); nas 83 falas comuns dessa duração a marcação por engano cai de 8,4% para 2,4%. Nenhuma das 74 sussurradas é tão curta, então a perda nelas não foi medida. | adotada em `EntregaDoAtor` e `SussurroDoAtor` (as duas desligadas) | `scripts/treino/emocao/experimentos/sussurro-deteccao` (`extrair.py`, `agudo.py`, `agudo8.py`, `regra.py`, `final.py`) |
| Fala curta marcada no silêncio (contas da lib, sem modelo, 2026-12-13) | o inglês ouvido antes da voz dublada ("Nope", "Guys!" no Derry v7): o Whisper marca a palavra solta tarde, e fora das falas volta o som original inteiro | `Dublador.NoSomDelas`: a frase de 1 ou 2 palavras marcada no silêncio vai para o som dela (até 1 s antes, 15 dB mais forte). Muda 2 falas no Derry ("Nope." 472,85 → 472,22 s e "Kwai." 199,03 → 198,34 s; a legenda entra em 471,97 e 198,28), 1 no Malcolm e 0 no Superman. `Dublador.ComecosPelaLegenda`: entre a entrada da legenda e a 1ª palavra da fala o original não volta inteiro: 17 trechos e 7,9 s no Derry, 20 e 9,0 s no Malcolm. Ainda sem dublagem nova | adotadas | `dados/testes/autocorrecao/vibracao` (`solta.py`, `solta2.py`, `tempos.sh`) |
| Fim seco (contas da lib, sem modelo: `VozGerada.QuedaFinal`), 2026-12-13 | a voz que some de golpe no fim da fala, apontada na escuta do Derry | Medida: tempo em que a voz cai de 6 a 20 dB abaixo do normal dela no fim. **% das falas abaixo de 40 ms / 25 ms**, na voz separada da mistura: profissional Derry 12/1, Superman 5/0, Malcolm 24/4; ator 14/3, 9/1, 27/3; lib (v28e) Derry 11/2, Superman 5/1. Na voz crua, antes da mistura (Derry, 309 falas): 35/8; na trilha só da voz da v7, 46/12 (sem profissional para comparar nessa condição). **40 ms não serve para reprovar**: pegaria até 24% da profissional; **25 ms** pega 0 a 4%. **Escolha entre as 4 sementes** (simulada em 308 falas guardadas, com a amostra do personagem inferida): abaixo de 40 ms 37% → 16%, 21% das falas trocam de semente, semelhança média −0,007; só 6% das falas não têm nenhuma semente macia | juiz das bancadas reprova abaixo de 25 ms (menos grito); a avaliação só avisa; `EvitarFimSeco` em teste, desligada; efeito na escuta não medido | `dados/testes/autocorrecao/derry8/fim` (`calibrar.py`, `calibrar2.py`, `ecapa.py`, `margem.py`) |
| Troca longa corrigida pela legenda (`LacunasLegenda` versão 11, sem modelo), 2026-12-13 | "meet dead" do Whisper no lugar de "the meat that" da legenda virava "encontrar os mortos" (Derry, trecho 08) | A correção só aceitava até 3 palavras trocadas, e o alinhamento casava palavras soltas no meio. Agora aceita de 4 a 6, entre duas palavras iguais da mesma fala da legenda e com contagem quase igual, e prefere os pares colados. Contra a versão anterior (transcrições guardadas: Derry de 10 min e inteiro, Malcolm E01 a E04 e Mortal Kombat 2): 6 trechos longos mudam, os 6 para o que o ator diz ("the meat that has", "gave you the food of the gods", "cover more ground"); no Malcolm E02 a E04 só muda a palavra vizinha em repetições ("Ow! Ow!"), e no de 10 min nada | adotada | `dados/testes/autocorrecao/derry8/legenda` (`comparar.sh` e os `.diff`) |
| Frase inteira e vírgula corrigidas pela legenda (`LacunasLegenda` versão 12, sem modelo), 2026-12-16 | "The root, he was smoking." do Whisper no lugar de "The root he was smoking." virava "A raiz, ele tava fumando."; "Like stringy bees." antes de "Just like stringing beads." virava "Como abelhas em fila." (Derry, 9:21 e 6:48) | Sai a vírgula que só o Whisper pôs entre palavras seguidas da legenda; sai a frase de 3 a 6 palavras que a legenda não tem, se for pouco confiável (média abaixo de 0,65) ou cópia malfeita da vizinha; o começo errado de fala curta fica com o da legenda ("It's a western wood" → "The western wood"). Contra a versão 11, nas transcrições guardadas (Derry de 10 min e inteiro, Malcolm E02 a E04, Mortal Kombat 2): as 4 falas erradas do Derry de 10 min ficam como na legenda; nos outros saem 9 frases que a legenda não tem, 5 delas repetição da anterior ou da seguinte ("Get over here!" duas vezes), não conferidas pelo áudio. Só vale para mídia com legenda no idioma falado (o Superman de teste só tem em português) | adotada | — |
| Trecho da impressão de voz só nas palavras (ECAPA, o mesmo modelo), 2026-12-16 | "Will they come back?", "Out that way" e "Mostly eat" (Derry) iam para uma voz menos parecida que a certa | A lib media a voz no trecho da fala somado ao das palavras, que pega silêncio e a fala vizinha. Agora mede só nas palavras, com 0,1 s de cada lado. Régua: pares de falas em que uma tem menos de 1 s; a voz da dublagem profissional diz se é a mesma pessoa (semelhança acima de 0,4) ou não (abaixo de 0,2); média dos acertos nos dois tipos. Derry: 0,73 → 0,80 (211 pares da mesma pessoa); Malcolm E01: 0,88 → 0,93 (203 pares). Todas as falas: Derry 0,82 → 0,87, Malcolm 0,93 → 0,93. Personagens: Derry 10 → 7, Malcolm 18 → 13 | adotada | `dados/testes/sentido/turnos*.py` |
| Voz separada do fundo na impressão de voz (Demucs + ECAPA), 2026-12-16 | Falas curtas do Derry com música e mata no fundo | Não melhora: pares do Derry com AUC 0,93 no canal central e 0,92 na voz separada (só curtas: 0,84 e 0,82); Malcolm 0,99 nos dois | não adotada | — |
| Quem fala decidido pelo diálogo (`gemma3:12b`, só nas falas curtas em dúvida entre duas ou três vozes), 2026-12-16 | "In training. I'm curious." (Derry, 9:23) sai com a voz de quem perguntou; uma IA sugeriu desempatar pela conversa | Piora: Derry 21 de 33 falas certas contra 23 só pela voz; Malcolm 28 de 31 contra 30. O modelo inventa a razão para qualquer uma das vozes | não adotada | — |
| Personagem de uma fala longa só atrai menos as curtas (ECAPA), 2026-12-16 | "Just like stringing beads." (Derry, 6:50, do velho) vai para o personagem de "They I don't want." (semelhança 0,38 contra 0,22) | Piora em todas as 10 variantes (desconto de 0,05 a 0,3, ou juntar o personagem ao maior): Derry 0,814 → 0,745 a 0,811; a única que empata não muda essa fala. Malcolm 0,907 → 0,896 a 0,907 | não adotada; a fala continua com outra voz | — |
| Revisão da cena inteira pelo `gemma3:12b` (12 falas por pedido, com quem fala e o original), 2026-12-16 | Corrigir "você" para um grupo, "Nós dois" entre mulheres, "Ele" que falta e tradução ao pé da letra | Derry (134 falas): mexeu em 6; das apontadas na escuta, acertou só "Ele não gosta disso", "Estamos fazendo isso?" e "O acampamento é perto", e deixou "Nós dois", "Eu venho, ou eu conto" e "você" para o grupo. Superman (210): numa cena, as falas saíram deslocadas, cada uma no lugar da anterior. Pedir só as falas erradas devolveu zero correções nos dois vídeos. "Nós duas" virou regra (`RevisaoTraducao.Generos`) | não adotada | — |
| Pedir ao `gemma3:12b` se a fala com "it" precisa de "Ele", 2026-12-16 | 16 falas, 4 que precisam | A chance de preferir a versão com "Ele" ficou em 0 em 14 das 16 e em no máximo 0,47 nas que precisam: não separa | não adotada | — |
| Derry de 10 min com todas as regras de voz e a legenda em inglês v12, 2026-12-16 | Falas com o personagem de voz mais parecida com a da dublagem profissional | 88 → 93 de 123; pares da mesma pessoa juntos 0,87 → 0,89; pares de pessoas diferentes separados 0,89 → 0,83 (média 0,88 → 0,86); falas graves na conferência: 6 de 130 | adotada | — |
| Nome com "ee" do inglês na voz (OmniVoice pt-BR), 2026-12-16 | "Maneese, vai pra casa." (Derry, 0:22), 6 sementes por grafia, voz desenhada pela instrução, ouvido pelo Whisper | "Maneese" errado em 6 de 6 ("Manenise", "Maneíse"); "Maníse" certo em 6 de 6 ("Manise"; na dublagem profissional, "Manice"); "Maniss", "Manís" e "Maniz" perdem a última sílaba. Outros nomes com "ee": não medido | adotada: `RevisaoTraducao.NomesParaVoz`, só no texto da voz | — |
| Ruído solto antes da voz gerada (OmniVoice, sem modelo novo), 2026-12-16 | "ss-Não é seguro." (Derry, 3:42) | Nas 3.219 vozes guardadas no cache do Derry e do Superman, 184 (5,7%) começam com som agudo curto, seguido de 40 ms ou mais de silêncio; parte é o "s" de palavras como "Está". `VozGerada.Aparar` tira o ruído de até 0,15 s seguido de 0,05 s de silêncio, se for bem mais baixo que a voz e o texto não começar com som de "s". Não é resto do inglês: a correlação com o original é 0,08 | adotada | — |
| Fala curta: gênero quase certo e ligação pela legenda (ECAPA e audeering, os mesmos modelos), 2026-12-16 | "You gotta be kidding me." (mulher) ia para o velho; "In training. I'm curious." (Derry, 9:23) ia para quem perguntou | (1) Com o gênero quase certo (homem até 0,03 ou a partir de 0,97) e voz que não se parece com ninguém (abaixo de 0,3), fica no mesmo gênero até 0,15 de diferença (era 0,07): nas falas curtas do Derry e do Malcolm, só essa muda. (2) Entre falas curtas da mesma legenda, decide a de voz mais clara, não a mais longa: pares com fala curta, Derry 0,793 → 0,814, Malcolm 0,908 → 0,907. Medido com as impressões guardadas | adotada | — |
| Conferir a tradução fala por fala com o `gemma3:12b` (uma fala por pedido, a cena como contexto, exemplos no pedido), 2026-12-16 | "I come or I tell." → "Eu venho ou eu aviso."; sugestão de uma IA que avaliou o Derry | Parado nos primeiros 80 s do Derry: 15 mudanças, 3 melhores ("A floresta ocidental") e várias que estragam fala certa ("Três." → "Dois.", "Nós duas" → "Nós dois", "vai pra casa" → "chega aí"), muitas com a própria resposta dizendo "certa" | não adotada | — |
| Nomes pela legenda em português (`NomesLegenda`, sem modelo), 2026-12-16 | "Bravia"/"Baravian" (Borávia) e "Gurkos"/"Durkos" (Ghurkos) no Superman, que não tem legenda em inglês | Semelhança de letras de 0,7 ou mais com o nome da legenda no mesmo momento: em 4 episódios do Malcolm, no Mortal Kombat 2, no Derry e no Superman os pares são o mesmo nome ou a tradução dele; abaixo disso aparece troca errada ("Therese" e "Reese", 0,57) | adotada (`UsarLegenda`), só sem legenda no idioma falado | — |
| Legenda em português como tradução (`TraducaoLegenda`, sem modelo), 2026-12-17 | o tradutor lê a fala solta e erra o que depende da cena: "I do." ("Eu acho"), "I can feed you." ("te alimentar", para três pessoas), "of all people" ("de todos os povos") | Frases da legenda casadas em ordem com as falas (tempo, letras em comum com a tradução automática, tamanho). Cobre a maior parte das falas (na 1ª medida, 168 de 198 no Superman e 105 de 122 no Derry); lidas uma a uma, sai "Eu sei?", "Eu posso alimentar vocês.", "Justo o governo da Borávia é que diz isso?", "Posso libertá-las". O travessão também separa as vozes: nas 20 trocas marcadas nos dois trechos, 18 já tinham vozes diferentes e as outras duas eram erros conhecidos ("I do." da Lois e "No, no." do Superman). Ficam com a tradução automática as falas que a legenda resume a menos da metade e o "E?" (a voz não fala uma vogal sozinha) | adotada (`TraducaoDaLegenda`), só com legenda embutida no idioma da dublagem | — |
| Personagem só de falas curtas junta ao de voz parecida (ECAPA, o mesmo modelo), 2026-12-16 | "Okay.", "What did you mean by that?" e mais 4 falas da Lois com voz de outra mulher | 0,40 com a Lois e 0,21 com a seguinte: junta. Derry (empate de 0,35 e 0,34) e Malcolm (até 0,27) não mudam nenhum personagem. "How?", "And?" e "It's a lot." continuam em outra voz: as falas são curtas demais para o modelo | adotada (0,35, com folga de 0,1) | — |
| Conferência só das falas suspeitas (gatilho no código e pergunta fechada ao `gemma3:12b`), 2026-12-17 | "A madeira ocidental.", "Não gosta disso." e "você" dito a um grupo (Derry), por sugestão da IA que avaliou | 72 perguntas em Derry e Superman, 12,6 min. Palavra de dois sentidos: acerta "floresta", mas manda trocar falas certas ("Então, vamos." → "E aí, chega aí.", "não tava certo" → "não estava bom", "Eu venho de um planeta" → "Eu sou de um planeta"). Grupo: quase sempre responde "uma pessoa" ("Ah, você não devia estar aqui.", dito a quatro). "It" é bicho: acerta as 3 do monstro e erra "It'll take a while." | não adotada; "floresta" e o "Ele" do bicho viraram regra sem modelo (`RevisaoTraducao.PeloOriginal`) | `dados/testes/sentido/suspeitas.py` |
| Fala curta vai para quem está na cena (ECAPA, o mesmo modelo), 2026-12-17 | "How?", "And?", "So..." e "No?" da Lois na voz de uma mulher que só aparece minutos depois | Fala < 0,35 s, com menos de 0,45 de semelhança com a voz média do personagem dela (pesada pela duração) e sem fala longa dele a 60 s: vai para o mais parecido do mesmo gênero que tem. Superman: 10 falas mudam. Derry: 1, e a nota contra as vozes da profissional fica igual (0,895/0,839 → 0,895/0,838). A primeira versão (até 0,8 s, média sem peso) não mudava as da Lois, porque as próprias curtas puxavam a média, e trocou a voz de "Temos que ir." no Derry. Na dublagem nova (dub54), as 8 falas conferidas da Lois e do Superman saíram na voz certa; "Super shit?" (0,66 s) ficou com voz de mulher, e o limite voltou a 0,8 s só quando o gênero da fala é claro e contrário ao do personagem (nenhuma outra fala muda no Derry nem no Superman) | adotada (`Falantes.TrazerParaPresentes`) | `dados/testes/sentido/presente2.py` |
| Tom da voz como desempate em fala curta (sem modelo), 2026-12-17 | "Três." (Derry, 0:17) é da menina e sai na voz da adulta, por sugestão da IA que avaliou | O tom confirma a suspeita ("Três." 325 Hz; a menina 301 e 306; as adultas 180 a 270), mas, somado à semelhança, muda 13 a 17 falas do Derry e o acerto geral cai (0,895/0,839 → 0,874 a 0,890/0,823 a 0,832); só o peso máximo sobe um lado (0,905) e derruba o outro (0,832) | não adotada | `dados/testes/sentido/tom_desempate.py` |
| Fala curta colada na anterior herda a voz dela (regra, sem modelo), 2026-12-17 | "Não." / "Só colonos." em vozes diferentes, por sugestão da IA | Nos 22 pares colados do Derry sem pergunta antes, a dublagem profissional usa a mesma voz em 4, outra em 9 e não dá para dizer em 9 | não adotada | — |
| Resumo da cena em inglês antes do jeito falado (`gemma3:12b`), 2026-12-17 | dizer ao modelo onde é a cena, o que é "it" e quem fala com um grupo | Derry: 51 de 122 falas mudam e o chrF contra a legenda profissional vai de 50,6 para 48,3. Acerta "vocês" em várias falas, mas inventa (a aldeia vira "bar", a jaula vira "recipiente de contenção mágica", "perfuraram" vira "implantaram") | não adotado | `dados/testes/sentido/resumo_cena.py` |
| Gatilho em par (inglês + português) com a dica pronta para o `gemma3:12b`, 2026-12-17 | "entregar" em ameaça, "eu venho" de quem vai junto, "colar miçangas", "você" a um grupo | 11 falas, 4 delas certas de propósito: conserta as erradas quase todas e estraga as 4 certas ("Posso entregar em dez minutos." → "Posso libertá-lo em dez minutos.") | não adotado; "isso é meu", "os últimos", "enfiar" e "eu vou" viraram regra sem modelo (`RevisaoTraducao.PeloOriginal`), conferida contra 3.641 falas guardadas | `dados/testes/sentido/gatilhos_dica.py` |
| Descobrir que "you" é um grupo (regras, sem modelo), 2026-12-17 | "Eu posso te alimentar." dito a quatro pessoas (Derry) | Duas vozes por perto e "we" (sugestão da IA): acerta 6 e erra 8 no Derry, erra 4 no Superman. Só o "We..." de outra pessoa logo antes: 6 de 6 no Derry e nenhum erro no Superman, mas nos episódios inteiros (Derry, Malcolm e Mortal Kombat 2, sem separar quem fala) só 5 de 21 são "vocês". Perguntar ao `gemma3:12b` nesses 21: acha 2 dos 5 e erra 4 | não adotada | `dados/testes/sentido/grupo*.py` |
| Filtro de sussurro na voz pronta (−6 dB abaixo de 220 Hz e volume seguindo o ator), 2026-12-17 | fala sussurrada do velho (Derry) sai com voz cheia; teste pedido pelo usuário | 22 falas: fração com tom 0,76 → 0,74 (profissional 0,38; ator 0,40); grave −5,0 → −7,6 dB (profissional −3,6): afasta da profissional | não adotado | `dados/testes/sentido/filtro/filtro_sussurro.py` |
| Sussurro pela amostra do personagem com o v22 (`SussurroDoAtor`, sem modelo novo), 2026-12-17 | o velho do Derry sussurra no original e na profissional | Derry 10 min: graves 4 → 3 em 130. Nas 22 falas das cenas dele, fração com tom 0,76 → 0,60 (profissional 0,35; ator 0,41); nas 7 medidas que passaram a sussurro, 0,73 → 0,23 (profissional 0,30; ator 0,12). O UTMOS dessas falas cai de cerca de 3,3 para 1,3 a 2,5, e não se sabe se é defeito ou se a régua estranha sussurro | desligado: a avaliação de fora (2026-12-17) ouviu voz rouca e chiada, não sussurro (notas de 3 a 4–5; profissional 7) | `dados/testes/sentido/filtro/filtro_sussurro.py` |
| Regra de sussurro da avaliação de fora (menos de 45% com tom, **ou** HNR < 7 dB com energia de 2–5 kHz ÷ 150–500 Hz > 0,35; vizinha do mesmo personagem a até 3,5 s com HNR 2,5 dB abaixo da mediana dele), 2026-12-17 | sussurrar também as falas vizinhas e curtas | Canal central, contra a profissional sussurrando (menos de 40% com tom). Derry: marca 37 e acerta 20 de 38 (menos de 20% com tom: marca 15, acerta 11). Superman: marca 33 e acerta 10 de 14 (11 e 6), com 23 falas normais marcadas. A parte da vizinha não acrescenta acerto. Das falas que a avaliação pediu, só pega "Vem." e "Mas temos sorte.". **Volume:** em 8 falas medidas, a nossa já fica 3,4 dB abaixo da voz normal do personagem (média; profissional 2,1, ator 5,8), então −6 a −8 dB em todas passaria da profissional; "Pelo negro da noite." está mesmo alta (−3,0 contra −5,5) | não adotada | `dados/testes/sentido/filtro/regra_ia.py` |
| Escrita do texto curto para a voz (OmniVoice v22, amostra do jeito da lib, 8 sementes), 2026-12-17 | "Kollu", "Três.", "Vem." e "Fiz.", apontadas pela IA | "Kollu" sai "Colo" em 16 de 16; "Colú", "Collú" e "Kollú", "Colu" em 24 de 24. "Três." com ponto, "!" ou "...": certo em 24 de 24. "Vem." 8 de 8 e "Vem!" 7 de 8. "Fiz." 8 de 8, e "Fiz!" também (fim abrupto em 6 e em 0); "Eu fiz." e "Fiz, sim." não cabem no tempo | acento no nome terminado em consoante e "u" (`RevisaoTraducao.NomesParaVoz`); a pontuação fica como está | `dados/testes/sentido/voz/roteiro.json` |
| Fala curta entre duas do mesmo personagem vai para o interlocutor ("sanduíche"; regra, sem modelo), 2026-12-17 | "I do." e "And you?" da Lois na voz do Superman, por sugestão da IA | Contra o gênero da voz na dublagem profissional, com falas de até 1,1 s coladas: 0 trocas certas, 4 erradas e 1 duvidosa no Superman; 0 certas e 2 erradas no Derry. Das falas com gênero claro na profissional, o Superman tem 11 de 199 com gênero diferente da nossa, parte por causa da voz vizinha no recorte, e o Derry, 0 de 125 | não adotada | `dados/testes/sentido/sanduiche.py` |
| Regras de texto do Superman 4 (sem modelo), 2026-12-17 | "Qual é, Lois!", "Talvez nada.", "Logo o governo...", "com você mesmo", "vou embora", "super merda", "Tomando o lado", "Mais longa", "nos livrar", "Eu sei." (as que só serviam a uma fala saíram no mesmo dia: ver "Regras de texto só gerais") | Nas 1.304 falas diferentes guardadas em `dados/`, todas as trocas são nas falas que as motivaram, mais "Mais séria do que rasgar as costas" (concorda com "conversa"). A curta também não pode mais virar "E daí?", "Não faça!" nem terminar em "que nada" | adotadas (`RevisaoTraducao`) | testes em `DublagemRevisaoTests` |
| Sussurro em "By one." (Derry, trecho 11), 2026-12-13 | pegar a fala de 0,72 s que o ator sussurra com 40% de tom | Uma regra que a pegue sobe as marcações erradas de 3,8% para 16,5% nas 33.371 falas comuns da régua de How I Met Your Mother (20,5% nas curtas). Marcar pela vizinha sussurrada: 269 a 832 marcações novas, com 0 a 2 sussurros de verdade | não adotada: pelo som não dá para separar | `dados/testes/autocorrecao/derry8/trecho11.py` |
| Sussurro do ator medido na **voz separada** (a que a dublagem já tira com o `htdemucs_ft`; sem modelo novo nem outra passada), 2026-12-14 | achar mais falas sussurradas sem marcar as outras | **Mesmas falas, mesma regra**, régua de How I Met Your Mother (84 episódios: 75 marcadas "(whispering)" na legenda e 672 comuns sorteadas, 8 por episódio; recortes com 1,5 s de folga, Demucs em CPU, ~1 h 22 min): canal central 51 de 75 e 3,1% das comuns (21); voz separada, pelo código da lib, **54 de 75 e 1,9% (13)**. O ganho firme é nas marcações erradas (10 só do central contra 1 só da separada, p 0,01); nos sussurros, 6 contra 2 pode ser acaso (p 0,29). **Fala com menos de 0,8 s:** a régua quase não tem (uma), então foram medidos pedaços de 0,3, 0,5 e 0,7 s das mesmas falas: limite 0,05 no central acha 42, 34 e 29 de 75 e marca 1,5, 1,3 e 1,6% das comuns; **0,10 na separada acha 42, 41 e 34 e marca 1,0, 0,9 e 1,0%**. **Teto de volume:** 10 dB acima do normal do personagem é grito, não sussurro ("Run!" do Derry fica sem tom na voz separada). **Derry** (tempos da transcrição, sem gabarito): passa a pegar "By one." (0,72 s, que no canal central não dava para separar) e "that could stop it."; perde "Just like stringing beads.". Não foi dublado nem ouvido de novo | adotada em `EntregaDoAtor` e `SussurroDoAtor` (as duas desligadas); sem o fundo separado, continua o canal central com a regra de antes | `scripts/treino/emocao/experimentos/sussurro-deteccao` (`separada.py`, `separar_cpu.py`, `curtas.py`, `conferir_lib.py`) |
| Fala de 1 ou 2 palavras que o `hy-mt3:7b` devolve em inglês (2026-12-13, na CPU) | "Come." (Derry 3:54, "Camp is near. Come.") saía "Come."; a dublagem profissional diz "Venham." | O contexto já ia no pedido. Nas 84 falas curtas do Derry e do Malcolm, 5 voltavam iguais: 4 nomes ou palavras que não mudam e "Come.". Segundo pedido com a fala marcada no diálogo (`>>>`): "Vem.". Sem trava ele mudava 11 de outras 55 falas iguais, entre elas nomes ("Scorpion" → "Escorpião"), então só vale para fala com ponto final cujas palavras aparecem em minúscula no arquivo: "Come." muda e nenhum desses nomes é pedido de novo | adotado (`TradutorOllama.FicouNoOriginal`) | `dados/testes/autocorrecao/vibracao` (`come.py`, `nomes.py`, `trava.py`) |
| Curta com jeito de texto escrito (regra, sem modelo, 2026-12-13) | "Serão só pássaros.", "a que podia detê-lo." | O encurtamento roda depois da revisão de naturalidade. Recusar futuro de uma palavra só, pronome depois do verbo e "a que" que a completa não tem pega 7 das 189 curtas já aceitas, as 7 com esse jeito | adotada (`RevisaoTraducao.FormaEscritaNova`) | `dados/testes/autocorrecao/vibracao/curtas.py` |
| Grito pela medida do ator (`EntregaDoAtor`, 2026-12-13) | "Guys!" em pânico saiu calmo no Derry v7: o modelo de texto não marcou grito | O ator está 5 dB e 6,5 semitons acima do normal dele, e a medida marca grito. Contra as 14 etiquetas de grito da v7, a medida mantém 4, tira 10 e acrescenta 6; entre as tiradas, "Run!" e "Eat." estão 14 dB acima, então 10 dB ou mais passou a bastar (muda essas 2 no Derry, nenhuma no Malcolm e 2 no Superman, "It'll take a while." e "What if the Kryptonian shows up?", não ouvidas): no Derry ficam 6 das 14. Sem gabarito de grito e sem dublagem nova | segue desligada | `dados/testes/autocorrecao/vibracao` (`grito.*.tsv`) |
| Tom do ator até 650 Hz (`Entonacao.TetoGrito`, meio período; contas da lib, sem modelo), 2026-12-14 | "Guys!" e "Corre!" do Derry saem graves mesmo marcados como grito | **Causa:** a lib media o tom de 70 a 450 Hz e o treino do v17 (curvas.py) de 75 a 650 Hz. No canal central do Derry, "Guys!" da atriz está a ~480–600 Hz (Praat), 13 st acima do normal dela (230 Hz): a lib dava nada no 1º e 302 Hz (+4 st) no 2º, então a curva mandada ao adaptador não tinha o grito e o gemma não via o tom. A v8 saiu a 159 Hz, 5,6 st **abaixo** do normal dublado dela (220 Hz); a profissional, 378–463 Hz. **Correção:** só na voz do ator, o quadro entre 225 e 325 Hz vira o dobro se o meio período casar (≥ 0,95 da autocorrelação do período). Acerto contra o Praat nas 122 falas do ator a menos de 1 st: 87% → 88%; mudam só "Settler!" (356 → 471 Hz; Praat 477) e o 2º "Guys!" (302 → 593 Hz). Na voz gerada a regra trocava quadros por engano ("Why?" 333 → 400 Hz; Praat 270), por isso não vale lá. O 1º "Guys!" segue sem medida (8 quadros com tom, pede 10; música no canal). **"Run!" não muda:** o ator quase não vibra a voz (19% com tom em 0,3 s), não há curva para mandar; a etiqueta "scared, shouting" chegou, mas o v17 não muda com ela (linha `EntregaDoAtor` acima). O normal do personagem 5 (quase só sussurra) fica em 158 Hz pela lib e 104 Hz pelo Praat (7 falas medidas): não mexido | **Bancada (2026-12-14, v17, referência do jeito da lib, 8 sementes, `curva_fixa` com a curva antiga e a nova da lib):** "Colono!" 8/8 aprovadas nos dois braços, tom mediano 265,6 → 264,8 Hz (por semente, no máximo 7 Hz de diferença; a curva nova pedia até 12 st a mais); "Pessoal!" 0/8 nos dois (janela de 0,3 s, voz de 0,7 a 1,0 s: "longa demais"). A curva chega ao dublador (32 pedidos), mas o v17 quase não reage a ela nessas falas curtas. Pico 9.254 MiB na placa (dublador + Speaches) | correção de medida mantida (PR 23); **não resolve o grito grave**: o limite está no gerador (v17) | `dados/testes/gritos` |
| Fim seco das falas, medido na dublagem profissional (sem modelo), 2026-12-12 | conferir o limite do juiz (última sílaba a mais de −4 dB do normal da voz = fim abrupto) | pela conta do juiz passam do limite 7%, 6% e 2% das falas profissionais (Derry, Superman, Malcolm) e 25% das da lib (Derry v3, trilha de voz, não separada da mistura). O que melhor separa é a queda de −6 para −20 dB: mediana 90, 100 e 65 ms na profissional e 50 ms na lib; os 5% mais secos da profissional ficam em 40, 41 e 24 ms. Nos 14 trechos da v3, queda menor que 40 ms pega 3 dos apontados como secos e nenhum outro; 3 a 4 são falas coladas na seguinte | **limite do juiz não mudou**: proposta de reprovar queda menor que 40 ms, ainda não testada numa dublagem | `dados/testes/autocorrecao/derry4/fim_profissional.py` |
| `stepfun-ai/Step-Audio-2-mini` (8 bi, 17,9 GB, Apache 2.0) | o mesmo papel do MOSS-Audio | **não medido**: bf16 não cabe nos 12 GB (só em 4 bits); a média oficial no StepEval-Audio-Paralinguistic é 73,2 (a proposta citava 80) | não baixado: faz o mesmo que o MOSS, com o dobro do tamanho | — |
| `gemma4:12b` (Ollama 0.40, ~10 GB na GPU pelo nvidia-smi; pensa por padrão: sem `"think": false` gasta o `num_predict` e devolve vazio) | intenção (ironia/sarcasmo), emoção pelo texto e pelo áudio, adaptação da dublagem (2026-12-07) | MUStARD++ (60 sarcásticas + 60 sinceras): só texto 33 achadas / 8 falsas (71%), com áudio 34/8 (72%); gemma3:12b 27/4 (69%). Emoção pelo áudio no nível do acaso (emoUERJ 0,31, CREMA-D 0,15; emotion2vec 0,79/0,87); gritos 6 de 36 (gemma3: 17). Juiz cruzado da adaptação (braço "medida", ênfase/sentido): gemma4 gerando 87,5/83,3 julgado pelo gemma3 e 93,8/85,4 por si; gemma3 gerando 66,7/58,3 e 87,5/75,0; no braço "guia" o gemma3 guarda melhor o sentido (89,6/85,4 contra 72,9/70,8); o texto atual da lib (v37) segue o melhor em sentido (96–98%) | não adotado (ganho pequeno só na adaptação; não troca nenhuma outra função do gemma3); **apagado do Ollama em 2026-12-08** com o OK do usuário (para voltar: `docker exec ollama ollama pull gemma4:12b`, 8,0 GB) | `dados/testes/intencao`, `dados/testes/traducao/cruzado.*.json` |
| `mistralai/Mistral-Medium-3.5-128B` (FP8, 124 GiB; licença Modified MIT), rodado camada a camada do disco NVMe (AirLLM no Windows, sem Docker: no Docker a leitura caía para 0,12–0,50 GB/s) | intenção por classificação em lote, sem gerar texto: só a probabilidade do 1º token (número do rótulo) com todas as falas passando por cada camada lida uma vez (`D:/Projetos/transcritor-dados/airllm/scripts/mistral_intencao.py`, 2026-12-07) | 6,3 s por fala (171 falas em 18 min: 142 s de leitura, 933 s de conta), 3,2 GB de VRAM no pico (lote 4; lote 8 enchia os 12 GB e travava). MUStARD++: 50 achadas / 19 falsas (76%), AUC 0,88. 40 marcas do usuário (16 não literais): 4/16 com 1 falsa no corte padrão (gemmas 3–4/16, 0 falsas), AUC 0,84 (melhor gemma 0,67); com corte 0,2 na chance de não literal, 12/16 e 2 falsas (corte escolhido nas mesmas 40) | **melhor detector de ironia medido**; não entra na lib (lento demais para cada dublagem): proposto para rotular falas e treinar um LoRA do gemma3 | `dados/testes/intencao/camadas.mistral_medium_128b.texto.json` Pesos e ambiente apagados em 2026-12-11 (OK do usuário); refazer: baixar 124 GiB e `airllm/scripts` |
| `google/gemma-3-12b-it`, pesos completos pela cópia aberta `unsloth/gemma-3-12b-it` (licença Gemma; mesmos 5 arquivos e tamanhos do oficial; sha256 conferidos com os da unsloth), 23 GB em `D:/Projetos/transcritor-dados/modelos/gemma-3-12b-it` + cópia em 4 bits (nf4) de 7,3 GB em `gemma-3-12b-it-nf4` (`scripts/treino/gemma3/quantizar.py`) | treinar um LoRA (QLoRA) para o gemma3 classificar a intenção como o Mistral 128B (o Ollama não treina); o adaptador volta para o Ollama se ganhar | carregar em bf16 quantizando na hora passa de 20 GiB na placa e o Windows joga pesos na memória do sistema (80–800 s/passo); a cópia nf4 carrega com 7,3 GiB; treino (LoRA r16 nas camadas de texto, 65,5 M pesos, checkpointing): pico 8,9 GiB, 28 s por passo de 8 falas; treino completo: 331 passos × 8 falas, 2,77 h; nas 139 falas separadas, KL 3,0 → 0,22, acerto do rótulo do Mistral 50% → 84%, AUC do não literal 0,82 → 0,92. **AUC MUStARD++ / 40 marcas do usuário** (1 − p(sincero), `auc_intencao.py`): Mistral 128B 0,86 / 0,84 (corte 0,2: 12/16, 3 sinceras marcadas); gemma3 completo sem LoRA 0,68 / 0,82; **com o LoRA (passo 331) 0,78 / 0,91 (12/16, 2 sinceras marcadas)**, passo 220 0,77 / 0,92; gemma3 do Ollama 0,66 / 0,85 (sem exemplo) e 0,79 / 0,77 (7 exemplos). 1,6 s por fala (Mistral 6–8 s), 8,0 GiB na GPU. Nas marcas (Malcolm, mesma série do treino) passa o Mistral; no MUStARD++ (outras séries) fica abaixo | **no Ollama como `gemma3-intencao`** (2026-12-09, pedido do usuário; ver as linhas abaixo) | `scripts/treino/gemma3`, `intencao_lora.py`, `auc_intencao.py` Pesos completos apagados em 2026-12-11 e baixados de novo em 2026-12-13 para o v2; desde 2026-12-14 só no volume `treino-gemma3-pesos` (a cópia do D: saiu) |
| `gemma3-intencao` no Ollama (gemma3 12B com o LoRA passo 331 juntado: `juntar.py`; GGUF pelo `convert_hf_to_gguf.py` do llama.cpp b13084 e `llama-quantize` Q4_K_M, como o `gemma3:12b`; 7,3 GB; `scripts/treino/gemma3/Modelfile.intencao`) | intenção com a pergunta do Mistral (`intencao_exemplos.py --modelo gemma3-intencao`, 2026-12-09) | AUC MUStARD++ / 40 marcas **0,79 / 0,92** (corte 0,2: 13/16 não literais, 3 sinceras marcadas): igual à versão transformers (0,78 / 0,91), a quantização não perdeu nada; **0,51 s por fala** (Mistral 6–8 s, transformers nf4 1,6 s). O Ollama 0.40 recusa `ADAPTER` ("LoRA adapters are no longer supported") e não importa o gemma3 de safetensors (só pelo motor MLX, que não conhece `Gemma3ForConditionalGeneration`): por isso o GGUF. O template é o do treino (sistema no 1º turno do usuário), não o do `gemma3:12b` | instalado ao lado do `gemma3:12b` (que não mudou); na lib pelo `IAnalisadorIntencao` (linha abaixo) | `dados/treinos/gemma3/v1-ironia-mistral/resultados/ollama.json`; para refazer: `scripts/treino/gemma3/README.md` |
| `gemma3-intencao-v2` (gemma3 12B com o LoRA v2, passo 1405: as 1.463 falas do Mistral + 4.758 rotuladas pelo Nemotron 3 Ultra; GGUF Q4_K_M, 7,3 GB), 2026-12-13 | errar menos a intenção fora do Malcolm | MUStARD++ (120 falas), versão transformers nf4: **0,865** contra 0,786 do v1 e 0,861 do Mistral 128B; corte 0,5: 46/60 sarcásticas e 10/60 sinceras marcadas (v1: 54 e 33); 0,88 s por fala, 7,9 GiB. Treino: 1.405 passos, 25,5 s por passo com a GPU livre, pico 8,99 GiB. No Ollama: 0,865, corte 0,5: 50/60 e 17/60, 0,52 s por fala | **teste**, ao lado do v1; o padrão não mudou: os termos da API gratuita da NVIDIA não permitem produção | [treino.md](treino.md) 4d; `dados/treinos/gemma3/v2-nemotron/resultados` |
| Modelos da API gratuita do build.nvidia.com (nada instalado; só o texto de legendas em inglês saiu da máquina), 2026-12-13 | rotular a intenção para treinar o gemma3 | AUC no MUStARD++ (120 falas): Kimi K3.1 Pro **0,925**, Inkling 2 Small 0,894 (117 falas), Nemotron 3 Ultra com raciocínio 0,867 e sem 0,852, Nemotron 3.5 Super 0,827, Lightning 0,738, Laguna XS 0,645; Mistral 128B 0,861. Só o Kimi passa do Mistral além da margem de erro, e saiu do ar (404) no meio da rodada | Nemotron 3 Ultra usado nos rótulos do v2; nenhum entra na lib | `dados/testes/intencao/nvidia/auc.txt` |
| `nvidia/nemotron-3-nano-omni-30b-a3b-reasoning` pela API de teste do build.nvidia.com (nada instalado; trechos curtos de voz do emoUERJ, do Derry, do Superman e dos pacotes de sussurro **saíram da máquina**), 2026-12-14 | ouvir a dublagem no lugar da IA externa e do usuário | Prova com resposta conhecida, cada par nas duas ordens, sem / com raciocínio (`ouvinte_nvidia.py`): raiva × neutro da mesma pessoa **0,85** / 0,78 (40 respostas); sussurro × voz plena 0,50 / 0,60 (40); dublador × voz gerada 0,56 / 0,53 (36; diz "a primeira" em mais de 90%); qual dublagem segue o ator, profissional × atual, 0,40 / 0,47 (60). Falas soltas: chamou de voz normal os 19 sussurros e de "humana" 52 das 77 vozes geradas; nome da emoção no emoUERJ 0,33 (diz "neutro" em quase tudo). Intensidade de 0 a 100: AUC 0,87 de raiva contra neutro+tristeza (msp-dim 0,98); ator × profissional 0,43 em 79 falas (msp-dim 0,73 nas mesmas; rodada parada em 310 de 624). A API responde 429 acima de ~30 pedidos por minuto | **não adotado**: só ouve diferença grande de energia, que o msp-dim mede melhor, na CPU e sem mandar áudio para fora. Outros 10 modelos do catálogo testados com a mesma fala: Inkling 2 (mini e small), Step 5, MiniMax M3.1 e Kimi K3.1 recusaram o envio pelo filtro de conteúdo do serviço (HTTP 422); os outros não aceitam áudio, não o ouviram ou estavam fora do ar. Termos do teste (versão de 2025-09-19): só avaliação (1.4), é preciso ter direito sobre o que se envia (2.2) e a NVIDIA pode usar o conteúdo para melhorar produtos (3.3) | `dados/testes/avaliador-nvidia`; repetir com outro modelo: `.claude/skills/avaliar-dublagem/scripts/ouvinte_nvidia.py --modelo ID` |
| `gemma3-intencao` pela lib (`IAnalisadorIntencao`, comando `intencao`, 2026-12-09) | intenção de cada frase da transcrição, com 15 s de conversa antes e depois | Malcolm E01–E04 (2.174 frases): AUC **0,93** nas 40 marcas (o script dá 0,92: o pedido é o mesmo); 0,97 s por frase (2.105 s no total, ~8 min por episódio), 7,3 GB. Corte de não literal nas 40 marcas: 0,2 → 13/16 com 3 sinceras marcadas; **0,4 → 12/16 com 1**; 0,6 → 9/16 com 1. Fração das frases dos 4 episódios marcadas não literais: 0,2 → 44%, 0,4 → 35%, 0,6 → 29% (o Mistral 128B deu 24% não sinceras nas 1.463 que rotulou) | **opcional**, desligado por padrão (`AnalisarIntencao`; `CorteIntencao` 0,4); na dublagem vai ao pedido do jeito falado (linha abaixo) | `dados/testes/intencao/lib/` |
| `gemma3-intencao` + `gemma3:12b` no jeito falado da dublagem (`AnalisarIntencao`, 2026-12-09) | a intenção não literal de cada fala vai num 2º pedido do jeito falado da cena; da resposta só valem as falas não literais, e só se o juiz do sentido (`ConferirSentidoAsync`) aceitar | 48 cenas do Malcolm E01–E04 (501 falas; traduzidas pelo translategemma:12b como a dublagem; `dados/testes/intencao/dublagem`). 1ª passada, com a intenção no pedido único da cena: o modelo escreveu "(ironia)" dentro da fala, mexeu em 88 de 258 falas literais e 24 de 243 falas não literais perderam o sentido pelo juiz; corrigido com o 2º pedido, o juiz e a recusa de nota entre parênteses. Com isso: das 55 falas escolhidas como irônicas (16 marcadas pelo usuário + 39 com chance ≥ 0,9), 34 mudaram (6 das 16 marcadas); das outras 188 com intenção, 120; das 258 literais, nenhuma; sentido aceito pelo juiz 54 → 55, 184 → 185 e 252 → 252. Conta com o filtro de tamanho e de nota, sem o de muletas da lib. Exemplos: "this floor was fine" (sarcástico) "esse piso ficou ótimo" → "esse piso não tá nada mal"; "as long as they don't piss me off too much" "desde que ele não me irrite demais" → "a menos que ele me teste demais". Custo: 1 pedido a mais por cena com fala não literal + o juiz por fala que mudou | **não adotado** (fica desligado): na leitura cega (10 falas com o áudio original, A/B sorteado, 2026-12-09) o usuário achou a ironia mais clara na tradução **sem** a intenção em 9 de 10. A versão com intenção mudava o sentido sem o juiz pegar ("Thanks for dragging me here." → "Valeu a pena me arrastar pra cá."; "this floor was fine" → "não tá nada mal"; "that little weirdo" → "aquele bicho esquisito"): a ironia já passa na tradução direta, e a reescrita a enfraquece. Escolhas em `dados/testes/intencao/dublagem/pagina/escolhas.json` | `dados/testes/intencao/dublagem/resumo.json` |
| `gemma3:12b` com a pergunta do Mistral (resposta de um dígito, chance pelos `logprobs` do Ollama 0.40) e 0/7/13 exemplos rotulados pelo Mistral | intenção (`.claude/skills/transferir-prosodia/scripts/intencao_exemplos.py`, 2026-12-08) | AUC MUStARD++ / 40 marcas: sem exemplo 0,67 / **0,86** (corte 0,2: 14/16 com 11 falsas); 7 exemplos 0,79 / 0,77 (44 achadas e 19 falsas no MUStARD; 7/16 sem falsas nas marcas); 13 exemplos 0,76 / 0,72. Mistral na mesma régua: 0,88 / 0,84 | o formato dígito + logprob já ordena as marcas como o Mistral (n=40); exemplos não bastam para o MUStARD: próximo passo é o LoRA do gemma3 com os 1.463 rótulos do Mistral (pede baixar os pesos completos) | `dados/testes/intencao/gemma3_exemplos/` |
| `neuralmind/bert-large-portuguese-cased` (BERTimbau large) | homófonos (português) | também erra "concerto", perde "sessão" → "seção" no limite; 4 trocas indevidas; 2,7× mais lento | não usado | abaixo |
| `PORTULAN/albertina-100m-portuguese-ptbr-encoder` (DeBERTa) | homófonos (português) | 5/10 casos difíceis (base: 8/10); não troca "cela" → "sela" na gravação; 8 trocas indevidas | não usado | abaixo |
| `PORTULAN/albertina-900m-portuguese-ptbr-encoder` (DeBERTa) | homófonos (português) | 5/10; dá 0,027 a "sela" na gravação; 9 trocas indevidas ("porque" → "porquê"); 14× mais lento | não usado | abaixo |

### Voz (texto para fala)

Pesquisados em 2026-11-26 (pt-BR local, cabe em 12 GB, Docker); o usuário autorizou baixar só o OmniVoice.

| Modelo | Por que | Decisão |
|---|---|---|
| OmniVoice + `edwixx/omnivoice-brpt-v15` | único com duração alvo em segundos (`duration`), clonagem com 3–10 s, 16,8 mil h de português no treino | **em uso** (ver "Dublagem") |
| OmniVoice pt-BR + adaptador LoRA de emoção (treinado aqui, 2026-11-28) | emoção por etiqueta na instrução, sem baixar modelo; 2.305 pares da dublagem brasileira de 7 títulos | **trocado pelo v4 e apagado** (escuta 2026-11-28: "as vozes ficaram estranhas"; terminava as falas secas, −18 dB); r 0,63 → 0,67, erro de palavras 5,1% → 4,5% (ver "Emoção na voz") |
| Adaptador de emoção v2/v3 (rótulo pelo áudio, emotion2vec+; v3 com o ramo sem condição do CFG; 2026-11-28) | 1.779 pares, 1.000 passos; v3: lr 2e-4, 10% sem condição, 90 min, pico de 3,30 GB | **não adotado, apagado** (escuta 2026-11-28: "nenhum convence"); sobre a v21: tom x original r 0,06 → 0,10, volume 0,31 → 0,37, furos 7 → 6, timbre igual (ver "Emoção na voz, 2ª rodada") |
| Adaptador de emoção v4 (receita do v3 com recortes terminando em silêncio e mais 2 títulos; 2026-11-28) | 1.140 pares, 350 passos; treino de 700 passos: 53 min, pico de 3,15 GB | **substituído pelo v7 em 2026-12-02** (era o adaptador do serviço; guardado em `modelos/emocao-v4`); escuta 2026-11-28: "cortes sumiram", a emoção "ainda não convence", "mas melhorou um pouco"; fim da fala −17 → −41 dB (sem adaptador −42), erro de palavras 4,8%; sobre a v21 as réguas ficam iguais (tom x original r 0,05) (ver "Emoção na voz, 3ª rodada") |
| Adaptador de emoção v5 (do modelo base, sem o Sorveteiro; neutras até 2× para a entonação fala a fala; 57 risadas e suspiros da dublagem achados pela legenda SDH, com `[laughter]`/`[sigh]`; 2026-12-01) | 1.238 pares, 700 passos, 53,2 min, pico de 3,13 GB (3,40 reservado); perda de avaliação 5,56 → 5,12 | **em escuta, não adotado; só expressão e entonação** (o usuário não quer a risada marcada pela legenda SDH) (cópia em `F:\Projeto\transcritor-lib\dados\modelos\backup\emocao-v5`); bancada de 60 falas (Malcolm E01 e Sorveteiro, fora do treino), base / v4 / v5: fim das perguntas −3,1 / −2,4 / −1,4 st e das afirmações −1,3 / −1,3 / −2,2 st (pergunta ainda termina caindo), risada com voz 0,04 / 0,56 / 0,57, sussurro sem efeito (fração com voz 0,85 / 1,00 / 0,86), ECAPA nas falas com emoção 0,660 / 0,659 / 0,680, fim da fala −20 / −39 / −39 dB; ver [treino.md](treino.md), seção 4 |
| Adaptador de emoção v6 (do v5, reforço das perguntas que sobem e dos sussurros de verdade; 2026-12-01) | 1.368 pares, 400 passos, 31,3 min, pico de 3,08 GB | **não adotado** (cópia em `F:\Projeto\transcritor-lib\dados\modelos\backup\emocao-v6`): fim das perguntas −2,0 st (v5 −1,4), sussurro sem efeito (0,83), risada com voz 0,32 (v5 0,57); na dublagem profissional as perguntas terminam caindo (mediana −1,9 st, 20% sobem); ver [treino.md](treino.md), seção 4 |
| Adaptador de emoção v8 (receita do v7 + resíduo −10 dB + risadas pelo áudio original + 3 filmes de sussurro/medo; 2026-12-03) | 4.279 pares, 2.400 passos, 3 h 34 min, pico 3,4 GB na bancada | **em escuta** (2026-12-03; candidato: passo 1800): bancada contra o v7, fim da pergunta/afirmação −0,8/−2,0 st (v7 −1,2/−2,7; o passo 2400 inverte: −3,1/−0,8), risada com voz 0,23 (0,70), ECAPA com emoção 0,685 (0,657), sussurro sem efeito (0,89); 9 risadas do Malcolm na voz da lib: sementes sopradas 36/144 (v7 22), distância da escolhida até o ator 0,46 (0,78); 1:39 com tom 0,48 (0,75; ator 0,20), 1:22 segue cantada (0,62; ator 0,34); dublagem v34: graves 21 (v33c 22), geral 9,0, furos 7 (8) (ver [treino.md](treino.md), seção 4) |
| Adaptador de emoção v9 (receita do v8 com risadas da dublagem filtradas pela forma + 82 risadas dos próprios atores no inglês; 2026-12-04) | 2.400 passos, 3 h 37 min, pico 3,6 GB | **em escuta** (2026-12-04): sem ganho medido sobre o v8 1800 — 9 risadas do Malcolm pela forma: distância 1,40 (v8 1800 1,36; v7 1,83), sementes com ar 8/288 (26), risada com voz 0,72 (0,23), ECAPA com emoção 0,660 (0,685), fim da pergunta −2,8 st (−0,8) (ver [treino.md](treino.md), seção 4) |
| Detector de pergunta pelo áudio (rede do detector de risada no fim da frase; 2026-12-04) | 13 mil janelas, 0,5 min | **não adotado**: AUC 0,47–0,48 nos títulos de fora, com a janela errada (tom do fim em regressão logística, 0,61–0,65); nada na lib |
| Detector de pergunta pelo áudio v2 (emotion2vec+ large no fim da frase achado pelo Whisper + regressão logística ou rede de 64; 2026-12-04) | 11.106 frases, 2 h 50 min de alinhamento + 4 min de emotion2vec na GPU | **não adotado**: AUC 0,65–0,66 (HIMYM 8ª–9ª) e 0,60–0,61 (outros títulos), sem limiar com 80% de acerto; a pergunta segue só pela legenda (`Dublador.PerguntasPelaLegenda`) |
| emotion2vec+ large conferido em bases com rótulo de atores (2026-12-05; `scripts/treino/emocao/avaliar_bases.py`, CPU; bases em `dados/conjuntos/emocao`, conferidas por `conferir_bases.py`) | emoUERJ (pt-BR, CC BY 4.0, 377 falas, 8 atores) e CREMA-D (en-US, ODbL, 7.442 falas, 91 atores; fora 1 muda e 3 pares de áudio idêntico com rótulos diferentes) | **medida, sem mudança**: acerto equilibrado escolhendo entre as emoções da base — emoUERJ 0,79 (raiva 0,86, tristeza 0,88, alegria 0,76, neutro 0,64; por ator 0,59–0,92); CREMA-D 0,87 (medo 0,75, vira tristeza), 0,93 nas 3.096 em que os ouvintes concordam com o ator (os ouvintes só concordam em 42%: provável que a CREMA-D esteja no treino do modelo, número otimista). Serve para ler a emoção do ator; o ponto fraco é pôr emoção no neutro. A dublagem não usa o emotion2vec (a emoção vem do `gemma3:12b` pelo texto + volume e tom do original) |
| Praat (praat-parselmouth 0.4.7, sem modelo de IA; 2026-12-05) | HNR, jitter, shimmer e fração vozeada num trecho (`.claude/skills/avaliar-dublagem/scripts/voz_praat.py`, ambiente `.venv-medidas`, 45 MB) | **régua nova**: nas 9 risadas do Malcolm E01, HNR mediano do ator 3,5 dB × v7 9,2 × v8 1800 6,0 (a geração ri com menos ar); a fração vozeada não separa (0,38 / 0,40 / 0,40) |
| Adaptador de emoção v10 (receita do v8 + raivas e gritos fortes reforçados 2×, `--raiva-forte 3 2`; 2026-12-04/05) | 4.505 pares, 2.400 passos (retomado do 1.200 depois de queda do Docker), pico 3,5 GB | **em escuta, padrão segue o v7**: bancada, raiva menos neutras no passo 1800 +1,9 st / +3,6 dB (v7 +0,9 / +0,5), ECAPA 0,668 (v7 0,657), risada sem voz (0,00); dublagem v37 graves 21 (v36 22), nas falas de raiva da dublagem só −1,5 a +1,5 st e +0,1 a +0,4 dB contra a v36 (ver treino.md) |
| Adaptador de emoção v11 (receita do v10 + marcas de tom/ênfase por palavra no texto, `prosodia.py`, `--prosodia`; começa do v10 1800; 2026-12-06) | 4.505 pares, 1.500 passos, 2 h 30, pico 3,3 GB (cabe com o Ollama ligado e descarregado) | **não adotado, escuta pendente**: bancada fora do treino (sorveteiro, 40 falas), r do tom por palavra com a profissional 0,46 com marcas (v10 0,42, sem adaptador 0,24, v11 sem marcas 0,38); nos 6 trechos da escuta da v37, com marcas tiradas do inglês, r médio com o ator −0,03 (v10 com etiqueta +0,18). Ver treino.md |
| Adaptador de emoção v12 (receita do v11 sem as marcas + curva de tom e volume por quadro de 40 ms por um codificador pequeno somado à entrada, `curvas.py`, `--curvas`, campo `curva` do `/falar`; mesmo ponto de partida do v11; 2026-12-06) | 4.505 pares, 1.500 passos, 3 h 52, pico 3,3 GB (cabe com o Ollama ligado e descarregado) | **não adotado, escuta pendente**: bancada fora do treino (sorveteiro, 40 falas), r do tom por palavra 0,47 com a curva da profissional e pico na palavra certa 0,73 (v10 0,42/0,63, v11 0,46/0,65, v12 sem curva 0,35); nos 6 trechos da escuta, com a curva do inglês, r médio com o ator 0,24 (v10 0,07, v11 0,20). Ver treino.md |
| Adaptador de emoção v13 (v12 + ritmo por quadro, curva relativa à referência do par e peso na ênfase; começa do v12 1500; 2026-12-07) | 4.505 pares, 1.500 passos, 2 h 13 min, pico 3,9 GB reservado | **não adotado**: teste v41 (6 trechos, 8 sementes, juiz) com a referência da lib nota 0,71 e r do tom com o ator 0,71, abaixo do v12 (0,76 / 0,73; v37 0,58 / 0,57); o ritmo picota o 8:12 (0–1 de 8 aprovadas). Ver treino.md |
| Calibração do detector de gênero (regressão logística no embedding da audeering, 250 falas marcadas de ouvido; 2026-12-05) | sem download; segundos na GPU | **proposta, não ligada**: acerto 92,1% → 93,4% (títulos de fora); Malcolm E01 90,9% → 95,5%; o caso 4:12 (homem de voz aguda) passa a homem (ver treino.md) |
| Adaptador de emoção v7 (do base, receita do v5 sem risadas SDH, +41 títulos dublados novos; 2026-12-02) | 4.066 pares, 2.400 passos, ~3 h 13 min, pico não medido | **substituído pelo v17 em 2026-12-10** (guardado em `modelos/emocao-v7` e no volume; era o padrão desde 2026-12-02, adotado pelo usuário; `modelos/emocao-v7`, adaptador do serviço; a emoção passou a ficar ligada por padrão, escolha do usuário): passo 2.400 com fim das perguntas −1,2 st (v5 −1,4), afirmações −2,7 (v5 −2,2), risada com voz 0,70 (v5 0,57), ECAPA com emoção 0,657 (v5 0,680), sussurro sem efeito (0,92); ver [treino.md](treino.md), seção 4; escuta do usuário (2026-12-02, Malcolm E01): a entonação da Lois melhorou; a risada de 1:39 ficou boa; a de 1:22 ainda não (curta e com voz cheia: 69% com tom contra 26% no original); 2:37 não é sussurro: a fala original é baixa por ser de longe, e a etiqueta, o personagem e a montagem dos gritos de "Towel!" erram (não a tradução) |
| Risada gerada na voz dublada com o v7, medida no original (2026-12-02; `[laughter]` na voz do personagem, duração da risada do ator medida na voz separada em inglês, 8 sementes) | sem custo de modelo novo (o próprio dublador com o v7); 8 gerações por risada | **aprovada na escuta** (2026-12-02, trechos .v7b de 1:22 e 1:39: "as risadas ficaram ótimas"); **na lib, ligada desde 2026-12-03** com o detector v4 e v5 juntos (limiar 0,7; ver [treino.md](treino.md), seção 4b): nas 9 risadas dos 10 min do Malcolm E01 achadas no original (3 marcadas na SDH ficaram de fora por cair sobre palavras), escolher a semente pela semelhança com a risada do ator (duração ativa, número de "ha", parte com tom) no lugar do ECAPA: distância média 1,53 → 0,92, erro de duração 0,26 → 0,22 s, de "ha" 1,11 → 0,56, de parte com tom 0,37 → 0,22 (o ECAPA na risada fica entre −0,14 e 0,22, sem sentido); a risada gerada sai mais curta que a pedida (ativa ~0,3 s para 0,56 s no original, em média); 1:22: original 0,74 s, 4 "ha", 34% com tom; escolhida 0,28 s, 3 "ha", 36% (antes: 0,46 s, 2, 80%); na lib a risada sai "cantada" (v33c: 71% e 58% com tom em 1:22 e 1:39, ator 19 e 21%): a causa é a voz da referência (a fala da v31 dá 5 de 16 sementes sopradas, a voz da lib de hoje 0 de 16), não as opções nem a duração; fica assim por ora (escolha do usuário, 2026-12-03; ver [treino.md](treino.md), seção 4b) |
| Detector de risada no áudio original (CNN de 60 mil parâmetros, log-mel; treinado aqui, rótulo pela SDH; 2026-12-01) | v1 na mistura e v2 na voz separada do canal central em inglês; teste Malcolm E01 e Sorveteiro | **em uso desde 2026-12-03: v4 e v5 juntos, limiar 0,7** (C#, `Recursos/risada.bin`, escolha do usuário): nos sons de voz fora das falas, como a lib usa, juntos acham 1:22, 1:39 e 6:48 do Malcolm com 0,1 falso/min (o gemido de 0:19), 0,12/min no Sorveteiro e 0,05 e 0,28 nos HIMYM; sozinhos não passam na meta (≤ 0,5): v4 0,53 e 0,69/min, v5 (todos os episódios de HIMYM com legenda, 5.832 janelas de risada, 16 min na GPU, pico 431 MiB) 0,66 e 0,93/min; antes, varrendo o filme todo: v2 acha as risadas do Malcolm (1:22,5 e 1:39,7) e 25 de 44 no E01, mas com 3,1 alarmes falsos por minuto (Sorveteiro 6,9); v1 9 de 44 com 0,3 por minuto; v3 com grito, susto e respiração como negativos: 9 de 44 com 0,63 por minuto, sem a risada de 1:22,5 (meta: ≤ 0,5 por minuto com as duas); v4 com How I Met Your Mother, Spider-Noir e Quarteto Fantástico (1.991 janelas de risada): 13 de 44 com 0,34 por minuto no limiar 0,95, ainda sem a risada de 1:22,5; ~8 s de CPU para 27 min; ver [treino.md](treino.md), seção 4b |
| edge-tts (Microsoft) | usado no `dublar.py` | não usado: online |
| Qwen3-TTS 12Hz 1.7B VoiceDesign e CustomVoice (Apache-2.0; 4,52 GB cada; 2026-11-29) | emoção pela instrução em texto (direção de ator); comparação de 15 falas com emoção do Malcolm (`scripts/comparar-voz`) | **em escuta, não adotado** (falta a escuta do usuário); não tem duração alvo nem clona a amostra da lib: a voz muda de fala para fala (mesma voz ECAPA 0,13 na VoiceDesign, 0,38 na CustomVoice; OmniVoice 0,57) e a VoiceDesign saiu com voz de mulher em 4 de 12 falas de homem (raiva/grito, tom ~400 Hz), a CustomVoice em 2; ~9–11 s por fala (OmniVoice ~3–4 s); pico de 4,2 GB |
| Chatterbox Multilingual pt-BR dedicado (`ResembleAI/Chatterbox-Multilingual-pt-br`, MIT, T3 pt_br + S3Gen v3; 3,2 GB; 2026-11-29) | clona a amostra da voz (como a lib) e tem `exaggeration`; mesma comparação de 15 falas | **em escuta, não adotado**; mantém o timbre da amostra (ECAPA 0,62, mesma voz 0,59; OmniVoice 0,69 / 0,57); exaggeration 0,7 / cfg 0,3 contra 0,5 / 0,5: variação de tom 4,35 contra 3,74 st, dinâmica igual (19,7 / 19,6 dB); sem duração alvo; ~3,7 s por fala, pico de 3,5 GB; marca d'água inaudível (Perth) em toda saída. Imagens `transcritor/comparar-chatterbox` e `comparar-qwen` e volume `transcritor-comparar-voz-hf` apagados em 2026-12-11; refazer: `scripts/comparar-voz/README.md` |
| Conversor de timbre OpenVoice V2 (`myshell-ai/OpenVoiceV2`, MIT; 131 MB; 2026-11-29) | troca o timbre da voz pt gerada pelo do ator (referência: voz original separada), mantendo pronúncia e sotaque; 6 personagens do Malcolm, tau 0,3 | **em escuta, opcional e desligado** (`ConverterTimbre`); ECAPA com o ator −0,01 → 0,12, Hal 29 → 39 anos estimados, Lois 28 → 44, tudo ainda pt; UTMOS 3,96 → 3,42, mesma voz 0,72 → 0,64, Lois −4,7 st; 0,07–0,14 s por fala; pico de 475 MiB |
| MOSS-TTS-Local-Transformer-v1.5 (`OpenMOSS-Team/MOSS-TTS-Local-Transformer-v1.5`, Apache 2.0, 4,55 bi de parâmetros, 9,1 GB) + codec `OpenMOSS-Team/MOSS-Audio-Tokenizer-v2` (Apache 2.0, 8,6 GB no disco, 4,2 GB em bf16); 2026-12-08 | pausa escrita no texto (`[pause 0.4s]`), o que o OmniVoice não tem (só recebe a duração total; a pausa pelo adaptador v15 caiu ±1 palavra); clona a amostra sem o texto dela; duração total por tokens (12,5/s); 31 idiomas, português sem dizer se é o brasileiro. Gerado por `transferir-prosodia/scripts/moss_gerar.py` no ambiente `dados/moss-tts/.venv` (PyTorch 2.9.1, Transformers 5.0), pesos em `D:/Projetos/transcritor-dados/modelos/moss-tts` (**apagados em 2026-12-09 com o OK do usuário**, 17 GB, junto com o ambiente `dados/moss-tts/.venv`, 4,9 GB: não adotado. Para refazer: baixar `OpenMOSS-Team/MOSS-TTS-Local-Transformer-v1.5` e `OpenMOSS-Team/MOSS-Audio-Tokenizer-v2` do huggingface.co para essa pasta, ~6 min a 50 MB/s, e recriar o ambiente pelo `dados/moss-tts/repo` como em `scripts/treino/moss/README.md`) | **em escuta** (página `dados/testes/entonacao/moss/cega_v48`, 5 falas do Malcolm contra v14 e a atual): pico de **8,0 GB** de VRAM no modelo (o codec troca de lugar com ele na GPU; não cabe junto do dublador); ~4–7 s por fala de 3–7 s na RTX 3060. Juiz: com a duração pela janela 24 de 40 aprovadas (4:18b só 1 de 8: troca palavras, "Ele já tinha um LED"), sem a duração 31 de 40. Pausa pedida na palavra certa (Whisper no pedaço antes do silêncio): 5 de 9 nos dois braços; 8:12b com a duração: 0,48 s logo depois de "simplesmente" (pedido 0,46 s; o OmniVoice v15 não acertou em 5 tentativas); 4:18a: 0,38–0,41 s depois de "com ela"; 3:46: depois de "espanhol". Escuta (cega_v48, 2026-12-08): pausas aprovadas na 0:33, sotaque sem reclamação, mas "as variações não batem nos momentos corretos" (intensidade fora da palavra/sílaba do ator); escolhida só na 3:46 (com o fim cortado; o juiz ganhou "fim abrupto"). Ênfase sem treino (v49, 8 sementes): MAIÚSCULAS e instrução com as palavras do ator não põem o pico de volume no lugar de forma confiável (r(dB) por palavra contra o ator, média das aprovadas: 0:33 −0,13 a −0,06, v14 0,28; 8:12b 0,36–0,74, v14 0,80). Treino com a curva do ator (v1-curva-ator, 2026-12-08, não adotado): LoRA r16 na atenção + codificador da curva de tom/volume por quadro, 4193 pares da dublagem brasileira, 3000 passos em 1,22 h, pico 10,5 GiB (sozinho na GPU). Perda de avaliação 4,97 → 4,815, mas com e sem a curva empatam (4,8154 × 4,8151): o modelo não usa a curva. Geração v50 (5 falas, 8 sementes, juiz): aprovadas com curva 23/40, só o LoRA 28/40, MOSS sem treino 19/40; r do tom/volume contra o ator nas aprovadas 0,49/0,48 (com curva), 0,55/0,59 (só LoRA), 0,60/0,52 (sem treino), v14 0,80/0,73; r(dB) por palavra 0,15 / 0,23 / 0,20. A curva não leva a intensidade para a palavra do ator; o LoRA sozinho só aprova mais vozes |
| Kokoro (3 vozes pt-BR, não clona), F5-TTS pt-br (CC-BY-NC, minúsculas e números por extenso), XTTS-v2 (CPML, não comercial), Piper (voz robótica), VoxCPM2, Fish S2, Higgs Audio v3 | só pesquisa | não baixados |
| IndexTTS2, CosyVoice 3, Kyutai TTS, Dia, Spark-TTS, MegaTTS3 | sem português | descartados |

### Avaliação automática da dublagem

Pedido do usuário em 2026-11-29: depois de cada geração, uma avaliação independente precisa **analisar o áudio** dublado
(não só o texto), comparar com o original e o contexto da cena, dar notas de naturalidade, emoção, prosódia, ritmo,
ênfase, voz robótica e fidelidade, e só liberar a dublagem com 8/10 ou mais, refazendo até 3 vezes. Nenhum modelo da lib
ouvia e julgava (o `gemma3:12b` lê texto e imagem; o Whisper só transcreve; o emotion2vec+, testado na emoção, não
confere com o ouvido em voz sintética; o modelo de idade e gênero só classifica), e treinar um deles para julgar voz
precisaria de notas humanas que não existem.

| Avaliador | O que se sabe | Decisão |
|---|---|---|
| Medidas locais: UTMOS22 strong (`tarepan/SpeechMOS`, ~0,1 bi de parâmetros, MIT) + tom, intensidade e pausas no sinal + gênero e timbre (ECAPA e audeering, já no dublador) + transcrição (Whisper, já no Speaches) + sentido do texto (`gemma3:12b`, já no Ollama) | O UTMOS foi o melhor preditor de nota MOS no VoiceMOS Challenge 2022 (notas de pessoas para voz sintética, em inglês); em português não foi validado. Só o UTMOS é download novo (~400 MB); o resto já estava na lib. Cabe na GPU com folga (estimativa ~1 GB; não medido), mas a lib mede uma etapa por vez e descarrega cada serviço antes do próximo. **Não dá nota de emoção** (pedido do usuário: variação de tom ou volume não é emoção, e não há modelo de emoção validado para a dublagem) | **em uso**, escolhido pelo usuário (2026-11-29). Calibrado: o UTMOS não segue a escuta (abaixo) |
| `Qwen/Qwen2.5-Omni-7B` (thinker em 4 bits) | Na literatura, perto do acaso como juiz de vozes sintéticas (EmergentTTS-Eval, arXiv 2505.23009) e julgando a emoção pelas palavras (LISTEN, arXiv 2510.10444). **Calibrado no PC em 2026-11-29: não ouve.** Na comparação das 15 vozes do Malcolm (13 falas com escolha do usuário), a nota mais alta dele caiu na voz que o usuário preferiu em 2 das 13 (o acaso); Spearman 0,04 entre as notas dele e as escolhas. Aprovaria 78 das 90 versões, inclusive todas as da fala 8, que o usuário achou ruins. Deu a mesma nota aos 8 critérios em 85% das falas e "ouviu" na dublada a emoção que foi pedida à voz. Nos 3 primeiros min, v15, v17, v20 e v21 tiveram média de 3,8 a 3,9 (o usuário ouviu diferenças claras); deu 10 em tudo à fala "O que você vê?" (sentido trocado); 31 falas da v21 sem resposta legível. ~10–11 s por fala (41 min para 10 min de mídia); VRAM em "Requisitos" | **reprovado e removido** (2026-11-29) |
| Gemini (API do Google) | No EmergentTTS-Eval, 90,5% de concordância com o ranking humano. Uns US$ 0,05 por rodada de 10 min (preços de 2026-11-29) | não escolhido: o áudio sai da máquina, precisa de chave e é pago |
| `Qwen/Qwen3-Omni-30B-A3B` | No LISTEN, o melhor modelo aberto. ~17 GB estimados mesmo em 4 bits (não medido): não cabe nos 12 GB | não escolhido |
| emotion2vec+ e outros classificadores de emoção | Testados na emoção da dublagem (seção da emoção, acima): não conferem com o ouvido em voz sintética | não usados como nota de emoção |

Como a lib mede (manual, 4.10, item 8; [dublagem.md](dublagem.md)): a voz do ator vem separada da música pelo Demucs, e a
dublada é a trilha só com a voz que o `dublar` guarda. Cada fala vai como dois trechos de 16 kHz (0,15 s antes e
depois). Notas (`CriterioAvaliacao`, versão 6, com o aviso "fim seco", que não reprova; só informativas, a liberação é pelos problemas graves):

| Nota | Medida | Regra |
|---|---|---|
| Naturalidade | UTMOS (1 a 5) da voz dublada | (UTMOS − 1) × 2,5: 8 = UTMOS 4,2 |
| Entonação | faixa de tom (p90 − p10, semitons) da dublada | 10 × faixa ÷ esperado; esperado = 60% da faixa do ator, entre 2,5 e 8 (folga para a diferença entre português e inglês) |
| Intensidade | faixa de intensidade (p90 − p10, dB) | o mesmo, com esperado entre 3 e 10 dB |
| Sem monotonia | faixa de tom da própria fala | 1 semitom = 0, 3 semitons = 10 |
| Ritmo | sílabas por segundo, aceleração do encaixe, maior pausa | 10, menos 3 por sílaba/s fora de 3,5–7,5, 20 por ponto de aceleração acima de 1,15, 5 por segundo de pausa acima de 0,7 s (ou da do ator + 0,4) |
| Fidelidade | chrF entre o que o Whisper ouviu e o texto (versão 2: sem formas faladas e nomes próprios); sentido pelo `gemma3:12b` | 0,4 = 0, 0,9 = 10; sentido trocado limita a 2; versão 4 (2026-12-04): palavra de 6 letras ou mais ouvida com outro acento ("delegácia" no lugar de "delegacia", v34, 3:05; o chrF dava 10) limita a 4 e é grave. Nas 12 dublagens do Malcolm guardadas acha só essa e "ultrapássemos" (7:41), nenhum homógrafo; versão 6 (2026-12-15): compara também pelo som, com os nomes, e vale a maior das duas |
| Emoção, ênfase | — | sem nota (sem modelo validado) |
| Geral | média das notas medidas acima | — |

Fala com menos de 0,8 s de voz fica sem entonação, intensidade e monotonia. Problema grave: sentido trocado, chrF < 0,5,
gênero trocado (chance ≥ 0,75 de um lado e ≤ 0,25 do outro), timbre com semelhança < 0,45 com as outras falas do
personagem, fala cortada ou acelerada 1,4×.

**Critério versão 6 e fala interrompida (2026-12-15).** Das 19 falas em que "a voz não diz o texto" (v22, 10 min de Derry e
10 de Superman), 14 eram erro da conferência e 5 da voz, pela prova de múltipla escolha com o `large-v3` (o texto certo, o
ouvido e até 30 outros) e pela leitura caso a caso:

- **Da conferência:** grafia de um mesmo som ("Kwai"/"Quai", "kryptoniano"/"Kriptoniano"), título em maiúsculas lido
  como nome próprio ("Os Homens Pelas Cabeças" dava 0,03), interjeição ("Ah."/"Hã?"). Agora a comparação também é feita
  pelo som. Nas 686 falas do v17 e do v22, as abaixo de 0,5 caem de 36 para 13. Trocando de propósito a voz de uma fala
  pelo texto de outra (67.106 pares), 91 passam (62 no chrF simples), quase todas com as mesmas palavras ("Vamos
  embora." × "Vamos.").
- **Da voz:** 2 eram cortadas por quem interrompe e 3 são palavra solta de 0,2 a 0,7 s ("Como?", "Hum?", e "Um...", que
  era a hesitação do inglês lida como numeral e virou "Hum...").

| 20 min (343 falas) | Antes | Depois |
|---|---|---|
| Falas cortadas no fim | 8 | 3 |
| Graves na avaliação da própria `dublar` | 48 | 29 (recalculado com o critério final; a rodada deu 35) |
| Graves com o mesmo critério nas duas, na voz separada da mistura | 48 | 43 |

A segunda linha é quase toda correção da conferência; a terceira é o ganho da voz. Continuam erradas: "Não sei se é
crítica." (0:07, sobra mais do que cabe por cima da seguinte), "Como?" (0:24) e "Hum?" (3:55). "Onde?" (4:50) segue marcada,
mas na múltipla escolha o texto certo ficou em primeiro.
Nada mais mudou: nota de emoção 0,33 nas duas (diferença +0,001; IC 90% −0,001 a 0,003), furos 15 e 14, atraso médio 0,03 e
0,08 s, volume e tom iguais. Por palavra, não medido.

**Falas que perdiam o sentido (2026-12-16).** As 14 que a conferência marcava nos mesmos 20 minutos, lidas uma a uma contra a
legenda: 6 estavam certas, 5 vinham da transcrição (fala de duas pessoas colada ou mal ouvida) e 3 da tradução. A
transcrição usada nos testes era de 2026-11-30; refeita com a lib atual, a maior parte se resolve sozinha (Derry, 9:20:
"What are you doing the root He was smoking." → "What are you doing?" / "The root, he was smoking."). Mudou na lib:

- `MontadorFrases` 10: maiúscula de palavra comum no meio da frase, sem pontuação antes, começa outra frase (28 casos nas
  6.020 frases de 27 transcrições guardadas, antes dos filtros de título e caixa alta; lidos um a um, quase todos eram fala colada).
- A conferência de sentido julga a frase dividida inteira. Por partes, marcava "To eat," / "Comer, crescer," como erro.
- "off the record" → "em off" no glossário do Cli (saía "fora do assunto").

Testado e descartado (`gemma3:12b`, 343 falas e 51 erros plantados: 36 com o texto de outra fala, 15 sem o "não"):

| Conferência | Falas reais reprovadas | Texto de outra fala, pego | Sem o "não", pego |
|---|---|---|---|
| **Atual (fala isolada)** | 17 | 35 de 36 | 7 de 15 |
| Com as falas vizinhas e o motivo antes da resposta | 4 | 30 de 36 | 5 de 15 |

A segunda reprova menos porque deixa passar erro ("Eu não tava" como "I wasn't representing anybody…"). Traduzir de novo as
17 reprovadas, com a cena, também não serviu: 7 continuaram reprovadas e várias das aprovadas pioraram ("Eat up." → "Devora!").
A transcrição nova perde uma fala do Superman (3:08, "I wasn't representing anybody…", dita por cima da outra pessoa).

| 20 min, mesma régua (`avaliar-dublagem`, voz separada do filme) | PR 40 | + sentido | + PR 41 |
|---|---|---|---|
| Graves (Superman + Derry) | 41 (23 + 18) | 33 (19 + 14) | 33 (18 + 15) |
| Sem o sentido do original | 12 (10 + 2) | 5 (4 + 1) | 5 (4 + 1) |
| Falas cortadas no fim | 3 | 3 | 1 |
| Furos (`medir.py`, contra a transcrição nova) | 34 (19 + 15) | 23 (16 + 7) | 23 (16 + 7) |
| Nota de emoção (205 falas) | 0,31 | 0,37 | 0,39 |

A emoção sobe 0,07 do PR 40 para a última coluna (IC 90% 0,006 a 0,133); cada passo sozinho fica dentro do acaso. A
correlação de tom do `medir.py` no Derry desce de 0,41 para 0,16 e 0,20, enquanto o tom do juiz de emoção, dentro do personagem,
sobe (0,44 → 0,54 → 0,56). Não foi medido quanto vem de refazer a transcrição e quanto das regras novas.

**Fala curta enxuta (2026-12-16).** Na fala de até 7 palavras, o `gemma3:12b` trocava a palavra que importa ao encurtar: "Eu não
tô bravo." → "Não raivo.", "Eu fiz." → "Feito.", "Onde tá o botão?" → "Onde o botão?". Em português, a lib agora tira primeiro só
o pronome que o verbo já diz (`RevisaoTraducao.Enxuta`: "Não tô bravo.", "Fiz.", "Cadê o botão?"), sem chamar o modelo. Nos
mesmos 20 minutos, 19 falas usam essa versão; mudaram 14 textos, nenhuma passou a grave, e os graves da própria `dublar` foram de 24
para 23.

**O que sobrou da rodada (2026-12-16).** "I'm curious." de uma mulher saía "Tô curioso." (Derry, 9:25): o adjetivo depois de "tô",
"estou", "sou", "fiquei", "fico" e "me sinto" agora segue a voz de quem fala. Nos relatórios guardados em `dados/`, muda 2 falas, as
duas certas. "A raiz, ele tava fumando." não vira mais "A raiz fumava.": a versão curta que tira o "ele" depois de um tópico é
recusada. Redublados os mesmos 20 minutos, só essas duas das 344 falas mudaram de texto, e as contagens de problemas graves (23), sem
sentido (5) e cortadas (1) ficaram iguais. A fala do Superman aos 3:08 continua perdida, porque é dita por
cima da outra pessoa e o Whisper transcreve só uma.

**As 23 falas com problema grave (2026-12-16, critério versão 7).** Olhadas uma a uma (Superman 13, Derry 10), 16 eram erro da
conferência, e não da voz. Com ela corrigida e a tradução alongada que negava duas vezes ("Não é que não gosta disso.") recusada,
a redublagem dos 20 minutos ficou em 6 graves (4 e 2), sem nenhuma nova; só esse texto mudou nas 344 falas. A queda de 23 para 6 é quase toda
da régua: contagens da versão 6 e da 7 não se comparam.

O timbre (ECAPA) não serve em fala curta. A mesma conta, feita na voz do próprio ator (Superman e Derry), com o limite de 0,45:

| Duração da fala | Ator: falas abaixo de 0,45 | Dublador profissional |
|---|---|---|
| 0,95 a 1,3 s | 41 de 80 | 32 de 80 |
| 1,3 a 1,8 s | 17 de 58 | 9 de 58 |
| 1,8 a 3 s | 2 de 44 | 1 de 44 |
| 3 s ou mais | 1 de 29 | 1 de 29 |

Por isso só a fala de 1,8 s ou mais é julgada. Os outros erros da régua: voz de criança contada como de homem; gênero de uma fala
solta contra o do personagem inteiro; começo da fala vizinha dentro do trecho; "Por 1.", "Hum?", "desce"/"desse" e "colôno"; e
palavra que não se traduz ("Kwai.", "Mitig,"). O que se perde: troca de timbre em fala curta deixa de ser acusada.

Sobram 6: "Não sei se é crítica." (Superman, 0:07: não cabe no tempo e sai cortada), "I do." → "Eu acho." (2:09), "He's an it." → "Ele é o
centro das atenções." (9:27), "Eles vão voltar?" (Derry, 3:44: o Whisper ouve um "Vão." a mais, com voz de homem), "Aqueles são olhos
amarelos." (6:55: voz de mulher; na dublagem profissional é de homem) e "Não, eu não sei." (2:30), que está certa e o modelo do sentido reprova.

**Critério versão 8 (2026-12-16).** "Eles vão voltar?" também era erro da régua: o recorte da conferência tinha folga fixa e pegava o começo da
fala do homem que responde. Agora a folga para na fala vizinha. Pelo mesmo motivo "Treinando." tinha sido ouvido "É treinando Tô". As contagens
das versões 7 e 8 não se comparam.

**Terceira avaliação de fora do Derry (2026-12-17, sem modelo novo).** Cada regra foi conferida em outros títulos antes de entrar. (1) O chiado antes de "Kino," é o "s" de "mas..." da fala anterior, com 0,24 s, colado na outra voz; com a seguinte a menos de 0,3 s, o "s" do fim fica com no máximo 0,14 s (`EncurtarChiadoFinal`; das 53 falas terminadas em "s", "z" ou "x" nas duas dublagens, só essa passa). (2) A fala curta ("Right.", "Oi!", até duas palavras) colada na seguinte (menos de 0,3 s nos tempos da transcrição) vira uma fala com ela quando a legenda escreve as duas numa frase só e a palavra da frente é dela ("Então, vamos."). Em 4 episódios do Malcolm e no Mortal Kombat 2, junta 8 pares, 7 certos ("Ei, o amuleto.", "Escuta, eu não deveria..."); a palavra solta no fim ("Yeah.") fica fora, porque costuma ser a resposta de outra pessoa. A primeira versão, com 0,1 s, não pegava o Derry. (3) "Estaremos", "voltarei" e "perceberão" viram "vamos", "vou" e "vão" + verbo só quando o inglês tem "will" ou "going to": 31 falas nesses cinco títulos, todas futuro; sem essa condição entrariam "queremos", "tirei" e "camarão". (4) "em um" vira "num" (19 vezes em 5 títulos), menos antes de tempo ("em uma hora"). Não entrou: "Chifres de osso afiado. Ele perfurou", porque ponto final no meio de uma parte só aconteceu aí em todas as dublagens guardadas, e "alimentar" → "dar comida", que é troca de uma palavra. Dublado de novo (critério 13; commit 32b3826): Derry com 1 grave em 130 (antes 2 em 131; sobra a voz de mulher em "Tem algum lugar para..."); "Kino," ouvida certa, sem aceleração, e o chiado antes dela 10 dB mais baixo (47 a 50 dB contra 59 a 60 dB na banda de 4 a 7,8 kHz), ainda com 0,2 s; "Então, vamos." numa fala só, mas com outra voz (a conferir). Superman com 1 grave em 207 (antes 5 em 208): "Nada." inteira, "num cacto?" sem perder o "to", "Aqui onde?" sem o "Onde?" repetido, "E fiz o bem." por cima; o grave é "He's an it.", que voltou a "Ele é o centro das atenções." quando a troca feita para essa fala saiu. A primeira versão das regras (0,1 s) não pegava o Derry; nela a GPU encheu (12,1 GB) e a geração caiu para 3 vozes por minuto até o serviço de voz ser reiniciado.

**Quarta avaliação de fora do Superman e do Derry (2026-12-18, sem modelo novo).** (1) "Hã?" saía "Uhã?" na voz gerada: o murmúrio sem palavra do ator ("Hm?", "Huh?", "Mm-hmm.", 25 frases nas transcrições de 13 títulos) não é mais dublado e fica o som dele (`ManterMurmurio`). (2) A divisão da fala longa deixava "…vai causar | problemas. Mais do que…": o fim da frase anterior (até duas palavras e o ponto) que fica no começo da parte seguinte volta para a anterior (`SemLigacaoNoFim`; 1 caso em todas as dublagens guardadas). (3) No Derry, juntar "Right." com "Come on then." deu a "Então, vamos." mais de 1 s, e a fala entrou no agrupamento por personagem: apareceu uma sexta mulher, que levou 5 falas de outras ("Tá bom, mas...", "A Floresta Ocidental.", "Não parece tão ruim."). A palavra solta da frente, com ponto e pausa de 0,2 s ou mais, não conta no tempo para o agrupamento (`DuracaoParaAgrupar`; 3 de 3.597 frases das transcrições mudam). (4) Testado e não adotado: passar também as falas da legenda pelo jeito falado do `gemma3:12b`. Em 913 falas (Superman, Derry, Malcolm 1 e Mortal Kombat 2), 333 mudariam pelas regras de hoje, com cerca de 7% perdendo o sentido ("Eu sei?" → "Eu sei.", "Não, eu não sei." → "Não, não tô."). Com duas travas a mais (ganhar com folga na comparação com a legenda e passar na conferência do sentido contra o inglês), ficam 174, com "Fui honesto sobre isso desde o começo.", "diz que você tá aqui pra coisas mais sinistras", "Eu posso dar comida pra vocês." e "Come!"; mas cerca de 1 em 9 ainda muda o sentido: "a si mesmo" → "a você", "elu" → "eles", uma frase inteira some ("Não precisa ter pressa."), "ninguém a teria culpado" → "ninguém te culparia". A legenda continua sem o jeito falado; as falas formais dela ("quanto a isso", "afirma", "diante de") ficam em aberto. Dublado de novo (critério 13; commit 1828ce6): Derry com 5 personagens mulheres como antes da junção ("Tá bom, mas...", "A Floresta Ocidental." e as falas da aprendiz de volta às vozes de antes; "Então, vamos." ainda não na voz de quem pergunta do Kollu) e 1 grave em 130, que é novo: "Kino," ouvida "E aqui no..." (a voz escolhida mudou com a referência do personagem). Superman sem a voz gerada em "Hm?" (fica o som do ator), a fala da Lois cortada em "...vai causar problemas." / "Mais do que uma guerra...", e 2 graves em 206: "He's an it." e "Supermerda?" a 1,3× (já saía a 1,3× antes, sem ser grave). Na avaliação de fora desse Derry: "Kino," foi ouvida certa (o grave era da nossa conferência); "Então, vamos." perdia o "Tá." da legenda "Tá. Então, vamos.", porque a frase curta da frente ficava sem fala. Agora ela vai junto quando está a até 0,5 s da palavra da frente (`FrenteSemFala`); só conferido nesse caso. Ficam em aberto: a voz de "Então, vamos." (o trecho tem um suspiro antes da fala), pergunta que sai com tom de afirmação ("Quer falar com ele?", "Pra onde vocês vão?"), som curto antes de algumas falas e quatro vozes de mulher onde a cena tem três. Na avaliação de fora desse Superman: o imperativo escrito solto no começo da frase ("Pare, é... o quê?", "Espere.", "Coma!") passa ao falado ("Para", "Espera", "Come"), 28 vezes em 4 títulos das legendas de prova, todas no registro falado (`medir_regras.py`, regra `Imperativo`); "Come on, Clark." traduzido "Vamos, Clark, vamos." perde o "vamos" repetido do fim ("Qual é, Clark."). Ficam em aberto: "substituiria" e "Pode fazer isso?" acelerados, "Isso é" solto antes de "Viemos atrás disso.", a fala da Lois na voz do Superman ("Pare, é... o quê?") e o "...man" do ator que sobra depois de "Superman.". Dublagens com isso (2026-12-18, `comparar.py` contra dub62/dub61): Derry 1 grave em 130 ("Kino,", que a avaliação de fora ouviu certa), "Tá. Então, vamos." numa fala só, "Come!" no lugar de "Coma!", as mesmas 5 vozes de mulher; Superman 2 graves em 206 ("He's an it." e "Supermerda?" a 1,3×, como antes), "Para, é o que?" e "Qual é, Clark.". Da avaliação de fora seguinte (pacotes `derry11-` e `superman10-`): o imperativo seguido do resto da frase também passa ao falado ("Coma tudo." → "Come tudo.", "Pare de..." → "Para de...", sem virar "Pra de..."), mais 19 vezes nas legendas de prova, todas no registro falado; "estou/está/estava" → "tô/tá/tava" vale também na fala que o modelo traduziu ("Nada está errado." logo depois de "Não tô bravo."); a mesma palavra repetida logo depois, sem legenda ("Eat. Eat. eat."), ganha a mesma tradução, em vez de "Come! Come! comer.". Ficam em aberto: a voz de "Tá. Então, vamos." (já estava na voz errada antes do "Tá."), o "...man" e o "Oh" do ator, perguntas com tom de afirmação, sons curtos antes de algumas falas, "Isso é" solto, "Só caçando." e "Lane" pronunciado "Lêm". Dublagens com isso (2026-12-18, `comparar.py`): Derry 1 grave em 130 ("Kino,", alarme falso), "Come tudo." e "Fica perto dos cedros!"; a palavra repetida ainda sai "comer." (523,7 s) mesmo com a regra também depois do jeito falado, causa não achada. Superman 2 graves em 206, como antes, e "Nada tá errado.": o "está" voltava na versão curta do modelo, que agora também passa por `EstarFalado`. Avaliação de fora seguinte (`derry12-`, `superman11-`): o imperativo depois de "Não" também passa ao falado ("Não deixe que a carne esfrie." → "Não deixa que a carne esfrie."; 3 vezes nas legendas, todas no registro falado). O "pra" que a voz parece dizer "para" não se confirma pela conferência: o reconhecimento ouviu "pra" em 5 falas e "para" em 8, nos dois títulos. Derry com isso (2026-12-18): 1 grave em 130, como antes; só muda "Não deixa que a carne esfrie.". O "comer." depois de "Come!" (8:43) vinha da pausa: a fala anterior, posta no som dela, ficava a 0,85 s, e a palavra repetida só valia até 0,5 s; passou a 1,2 s (nas 29 transcrições de `dados/`, 18 repetições de uma palavra entre 0,5 e 1,5 s, todas a mesma palavra dita de novo). Derry com isso: "Come! Come! come.", 1 grave em 130, como antes, e nada mais muda. A versão enxuta (sem pedir ao modelo) deixou de tirar palavra que o verbo não repõe: "você", "vocês", "eles" e "elas" só saem da pergunta ("Precisa de mim." volta a "Você precisa de mim."), "eu" fica antes do imperfeito e do condicional ("mas eu questionaria isso.") e "só estávamos caçando" vira "só távamos caçando", não "só caçando". Nas 34 enxutas guardadas em `dados/`, 10 ficam completas e 24 iguais. Medida (2026-12-18): no Derry saem "Você precisa de mim." e "Só távamos caçando.", com 2 graves em 130 (o novo, "O que tá fazendo?" ouvido "Viu o que tá fazendo?", é da mesma voz de antes, com o texto igual); no Superman "mas eu questionaria." (o modelo encurtou depois), 2 graves em 206, como antes.

**Quinta avaliação de fora do Superman e do Derry (2026-12-18, sem modelo novo; pacotes `derry15-` e `superman12-`).** (1) Fala que passava da boca saía a 1,15× mesmo com silêncio depois: nas dublagens dub75, 120 de 335 falas (Derry + Superman) aceleradas até 1,29× com silêncio logo em seguida ("Você precisou de ajuda pra limpar o peixe!" a 1,15× com 3,2 s livres depois). Agora o encaixe usa o silêncio até a fala seguinte (menos 0,1 s de respiro) antes de acelerar, e a boca pode crescer até 0,4 s quando a voz cabe até 1,3× (`EncaixeTempo.PassarDaBoca`). (2) Palavra curta que a voz já fala devagar não é mais desacelerada para encher a boca ("Vem." de 0,57 s ia a 0,9×): o limite é 0,28 s por sílaba (`VozLentaPorSilaba`; mediana das falas 0,18, 0,28 fica acima de 85%). (3) Pausa do ator feita num ponto final do inglês (a menos de 0,05 de fração) só vai para uma pontuação da tradução a até 0,2 de distância; sem pontuação perto, sai (`CurvaAtor.PausasNoTexto`; era o "his... tória"). (4) A versão curta que troca a preposição contraída pelo artigo ("Num cacto?" → "Um cacto?") é recusada (`RevisaoTraducao.PreposicaoPerdida`): das 402 encurtadas aceitas guardadas em `dados/` (Derry, Superman, Malcolm, Thunderbolts), só essa é barrada. Medido e não adotado: forçar subida de tom no fim da pergunta. Na voz separada da dublagem profissional dos títulos do treino, o fim sobe mais de 0,5 semitom em 35% das 606 perguntas de sim ou não, 23% das afirmações e 19% das 229 perguntas com palavra interrogativa; a mediana é plana ou cai. Também não entrou passar "Ele perfurou" para a parte seguinte (já recusado antes: só acontece nessa fala). Dublagens com isso (dub76 contra dub75, `comparar.py`): Derry 2 graves em 130, como antes ("Kino,", alarme falso, e "Viu o que tá fazendo?", que a segunda tentativa com outra semente não tirou); 66 falas mudam de velocidade, quase todas de 1,15× para 1×, terminando 0,02 a 0,44 s depois; aceleradas com silêncio depois: 62 → 3; "Vem.", "Tá." e "Senta." saem a 1×. Superman 2 graves em 206, como antes; "Num cacto?"; 81 falas mudam de velocidade (39 de 1,15× para 1×); aceleradas com silêncio depois: 77 → 12; "substituiria" e "Pode fazer isso?" continuam acelerados porque a fala seguinte começa logo depois. Ficam em aberto: tom de pergunta, sons curtos antes de algumas falas e "Viu", "pra" ouvido "para", "Lane", vozes ("Tá. Então, vamos.", "Para, é o que?", quatro mulheres no Derry), "...man" e "Oh" do ator, "Isso é" solto, "Ele perfurou", falas formais da legenda sem "você".

**Sexta avaliação de fora (2026-12-19, sem modelo novo; pacotes `derry16-` e `superman13-`).** A avaliação confirmou as quatro correções da quinta (velocidade natural, "Vem.", "história" e "Num cacto?") e nenhum erro novo. (1) A hesitação do ator (pausa fora da pontuação) não vai mais para o limite logo depois de artigo, preposição, possessivo, demonstrativo, "outro", "todo" ou "e"/"ou" (`CurvaAtor.PedeASeguinte`): "umas outras... coisas" (Superman, 1:12) passa a pausar antes de "e umas outras coisas". Nas dublagens dub77 mudaram as vozes de 8 falas do Derry e cerca de 16 do Superman (vozes novas no cache, com as 2 tentativas); graves iguais (Derry 2 em 130, Superman 2 em 206). (2) Medido e não adotado: tirar a descida do ator do fim das perguntas. Na voz separada da dub76, o fim da nossa voz não segue o do ator (r 0,03 em 187 falas de uma frase só; profissional 0,17 a 0,51 no mesmo recorte) e as perguntas de sim ou não já sobem mais de 0,5 semitom em 50%, contra 40% da profissional e 30% do ator; as afirmações é que caem mais que na profissional (61% contra 39%). Nos 17 títulos do treino, o fim da profissional também não segue o do ator (r 0,1 em 1.358 falas). O tom de afirmação em "Quer falar com ele?" e "Pra onde vocês vão?" fica em aberto, sem causa achada. Também em aberto: sons curtos antes de algumas falas (o começo da nossa voz fica 0,2 s depois do ator na mediana, e as falas com som a mais não fogem disso), "pra" ouvido "para" mesmo em velocidade normal, e o resto da lista da quinta. Na avaliação seguinte (`derry17-`, `superman14-`), a pausa nova foi ouvida certa ("uns aviões... e umas outras coisas.") e sem erro novo. Testado na voz e não adotado (2026-12-19, `gerar_com_juiz.py`, 8 sementes, aprovadas pelo juiz): começar com maiúscula a parte que começa com minúscula ("foi tortura?", "um alienígena, não é?", "pegando suas coisas...?"; 89 de 3.066 perguntas das dublagens guardadas) não muda o fim: "foi tortura?" cai de 11 a 16 semitons nas duas formas (Praat) e "um alienígena, não é?" sobe nas duas; sem a curva do ator, "foi tortura?" cai igual (−9,5 a −15,8). A queda vem do modelo de voz nessa frase, não do texto nem da curva; fica em aberto.

**Regras de texto só gerais (2026-12-17, sem modelo novo).** Cada regra de `RevisaoTraducao` foi contada em legendas de fora do Derry e do Superman (`medir_regras.py`): 120.854 frases em inglês de 6 títulos e 9.712 em português de 5. Saíram as que não pegaram nenhuma fala certa ali, porque só serviam à cena que as originou: "em treino", "os últimos", "enfiar contas", "eu vou" ("I come or I tell"), "uma coisa" ("He's an it"), "Talvez nada", "nos livrar", "super merda", "Logo o governo" ("of all people"), "Mais longa", "falar de si mesmo", "diz que", "sobre isso" e o "Ele" do monstro ("It doesn't like this"). Ficaram as de língua, que aparecem em outros títulos: "Come on, Nome!" (66 falas em 5 títulos), futuro de uma palavra (36 em 4), ênclise (65 em 4), gerúndio solto (155 em 4), "I do." (39 em 3). Exceção: "Hm?" → "Hã?" não apareceu, mas fica, por ser limite da voz. A mesma conta achou um erro no futuro: "recuperá-las" viraria "vai recuper-las".

**Terceira avaliação de fora do Superman (2026-12-17, sem modelo novo).** No encaixe: a fala curta usa o tempo que sobra na seguinte da mesma pessoa, até 0,4 s além do atraso máximo ("Nada." saía a 1,3× e cortada, e a seguinte era esticada para 0,9×); a fala esticada termina 0,1 s antes da seguinte ("num cacto?" perdia o "to" debaixo do Superman); e a voz de até 0,7 s (era 0,5) não acelera quando há silêncio depois. Na legenda: "causará" vira "vai causar". Só com teste automático, sem dublagem nova ainda.

**Falas de uma palavra (2026-12-17, sem modelo novo).** Nem a etiqueta `whisper` (9 palavras, 108 vozes de cada lado, 100 certas com ela e 100 sem) nem a curva do ator estragam a palavra: a voz bruta está quase sempre certa ("Nada.", "Espera." e "Hã?" em todas as guardadas). Dois erros achados. (1) A conferência ouvia o trecho cortado rente, e o Whisper trocava "Kino," por "Pequeno." ou "Que hino!" em 12 de 32 vozes, e em nenhuma com 0,3 s de silêncio antes e 0,5 s depois; a fala de até 1,5 s que não bate com o texto passa a ser ouvida de novo com a folga (critério 13). (2) A escolha entre as 4 sementes é só pelo timbre: de 6 vozes de "Senta.", 3 diziam "Sempre.", e duas rodadas ficaram com uma delas; `OuvirFalasCurtas` ouve a escolhida e troca por outra que diga o texto. Derry dublado de novo (critério 13): 2 graves de 131, contra 5 no critério 11; "Senta." saiu certa. Restaram "Kino," (0,51 s a 1,26×) e a voz de mulher em "Tem algum lugar para...".

**Segunda avaliação de fora do Derry (2026-12-17, sem modelo novo).** A versão curta não perde mais o "só" ("Só estávamos caçando." virava "Caçávamos."; agora "Só caçando.") e "Em treinamento." encurta para "Em treino."; a longa não ganha "bem"; "irão voltar" vira "vão voltar"; a vogal dita duas vezes antes de "f" ou "s" é cortada ("A... a Floresta Ocidental.", toque de 0,06 s e buraco de 0,06 s, 15 dB abaixo). O "RKA4JL" ouvido antes de "Você vai esquartejar..." é crédito de legenda inventado pelo Whisper e deixa de ser erro (critério 12). Só com teste automático, sem dublagem nova ainda.

**Segunda avaliação de fora do Superman (2026-12-17, sem modelo novo).** Dublagem nova com o critério 10: 3 falas graves de 210 (a anterior tinha 16 com o critério 9, 10 delas legenda certa recusada). Na tradução pela legenda: a frase que o outro interrompe segue inteira quando o reconhecimento não ouviu a interrupção (a fala longa da Lois, 3:04, agora vem da legenda: "É, mas o resultado das suas ações agindo como representante dos EUA causará problemas..."); "No." + "No, it's just..." viram uma fala quando a legenda diz "Não" uma vez (a solta saía com a voz do outro); e a frase que cobre duas falas sem vírgula se divide pela semelhança ("Não é você" / "pegando suas coisas e fugindo de uma entrevista?"). Nos dois títulos com legenda, só a tradução: 9 falas do Superman passaram a vir da legenda, 1 do Derry ("Coma!"), nenhuma certa mudou. A versão longa deixou de ser recusada só por trazer "está" no lugar de "tá". As interrupções que só a legenda tem ("Só representei a mim mesmo.", "E fiz o bem.") passam a ser dubladas por cima (`FalasPorCima`). Dublado de novo (critério 11): 5 graves de 208 ("num cacto?" ouvida "nunca", "Hã?" ouvida "ué aham", "Aqui onde?", "Nada." e "Espera."), contra 3 de 210 no critério 10; a fala longa da Lois veio da legenda e "Só representei a mim mesmo." foi dublada por cima. Faltaram "E fiz o bem." (a última fala do Superman estava a mais de 10 s) e o par "Here?" + "Where?" ("Aqui onde?" e um "Onde?" repetido): corrigidos depois, só com teste automático. Em aberto: "num cacto?", "Hã?", "Nada.", "Pare, é... o quê?" com a voz do Superman, e emoção.

**Critério versão 11 e avaliação de fora do Derry com a legenda (2026-12-17, sem modelo novo).** Palavra a mais depois da fala inteira vira grave: "Tá." saiu "Tá, quem..." e "Não foram muitas...", "Não foram muitas por". Medido em 9 dublagens de 10 min (1.491 falas): 3 marcadas, as três erradas. Na tradução pela legenda: a frase que cobre duas falas se divide com a anterior sem par ("Ele vai levar vocês" / "da pior maneira que possam imaginar."); a ênclise vira "você/vocês" quando o original tem "you" de objeto; a fala que passa do tempo em até 6% fica inteira ("Não é, não!" virava "Não, não!" por 3%); e "Por quê?" não vira mais "Porquê?". Dublado de novo (critério 11): 5 graves de 131 ("Kino," sem som de palavra, "Senta." ouvida "Sempre.", som a mais antes de duas falas, gênero em uma); a anterior tinha 4 no critério 10. Em aberto: "Em treinamento." (12% a mais) ainda é encurtada, palavra sozinha mal dita ("Kino", "Senta."), "Três." da menina na voz da adulta, emoção e sussurro.

**Critério versão 10 (2026-12-17).** A fala com o texto da legenda em português (`TraducaoDaLegenda`) não passa pela conferência do sentido, que compara com a fala solta: no Superman com a legenda, 10 das 16 graves eram legenda certa ("Brevemente.", "Não estou fugindo dela.", "Ah, mas que falta de fé."). Não se compara com as contagens das versões anteriores.

**Legenda como tradução, dublagem inteira (2026-12-17).** Dois trechos de 10 min, `--tentativas 2`, v22. Derry: 102 das 131 falas ficam com o texto da legenda, 4 graves (critério 10), todas da voz ("Kino", "Senta.", um som antes da fala e uma voz de mulher em fala de homem); antes, 3 em 130 (critério 9). Superman: 16 graves em 210 (critério 9), 10 delas legenda certa recusada pela conferência do sentido; antes, 8. Duas versões curtas ruins apareceram e agora são recusadas: "p/ limpar" (a voz leu "pelim") e "Pele negra, noite." (perdeu o "como").

**Avaliação de fora do Superman com a legenda (2026-12-17, sem modelo novo).** Conferida nos dados, e o que entrou: (1) falas da mesma legenda sem travessão são da mesma pessoa: "Supermerda?" saía com a voz do robô e "Kino," com a de outra mulher; (2) chiado de 0,04 a 0,2 s colado antes de uma vogal sai da voz ("E eu destruí" ouvido "Se eu destruir"; achado em 5 de 77 falas que começam com vogal no Superman e 0 de 43 no Derry, contra 2 de 76 e 1 de 42 na profissional); (3) "está", "estou", "estava" e "para" da legenda viram "tá", "tô", "tava" e "pra". Não confirmado na transcrição da voz: "uma ações" e "Clar" (o Whisper ouve "uma ação" e "Clark"). Em aberto: "Pare, é... o quê?" (modelo de gênero diz mulher 0,86 e a voz se parece mais com a dele, 0,33 contra −0,03), as duas interrupções que o Whisper não ouviu ("a mim mesmo.", "E fiz o bem.") e a emoção.

**Critério versão 9 (2026-12-17).** Palavra a mais antes da fala vira problema grave: "Sou curandeira." saiu "Não sou curandeira" (Derry, 9:22) e
passava, porque o resto estava certo (concordância 0,95). Das 3.562 falas conferidas no Derry e no Superman em todas as rodadas, 66 têm alguma
palavra antes; artigo, "eu", "e", "é" e interjeição não contam, porque o Whisper costuma completá-los. As contagens das versões 8 e 9 não se comparam.

**Calibração no PC (2026-11-29, critério versão 1; as mesmas versões do teste do Qwen).**

| Versão do Malcolm | Falas | Situação | Naturalidade | Geral | Reprovadas | Graves | UTMOS mediano | s/fala |
|---|---|---|---|---|---|---|---|---|
| v21, 10 min | 220 | precisa de revisão | 5,39 | 8,88 | 216 | 33 | 3,20 | 3,3 |
| emoção-v4, 3 min | 56 | precisa de revisão | 5,80 | 8,97 | 55 | 6 | 3,29 | 7,6 (com a separação da voz do ator) |
| v15, 3 min | 56 | precisa de revisão | 5,81 | 8,93 | 55 | 9 | 3,29 | 5,4 |
| v17, 3 min | 56 | precisa de revisão | 5,54 | 8,88 | 56 | 8 | 3,21 | 4,5 |
| v20, 3 min | 56 | precisa de revisão | 5,51 | 8,91 | 56 | 7 | 3,23 | 4,2 |

- **O UTMOS não segue a escuta do usuário.** Na comparação das 15 falas × 6 vozes, o maior UTMOS caiu na voz preferida em
  1 de 13 falas (o acaso daria ~2,2); Spearman −0,09 (n = 78). Só 2 de 90 variantes chegam a UTMOS 4,2 (nota 8). Médias
  por voz: OmniVoice base 3,67, OmniVoice v4 3,70, Chatterbox 3,67, Chatterbox neutro 3,69, Qwen3-TTS custom 3,40,
  Qwen3-TTS design 2,89 (só esta o UTMOS separa das outras). Entre as versões do Malcolm, o UTMOS mediano vai de 3,20 a
  3,29: não separa a v15 ("voz de microfone") das outras. Com a nota 8 em naturalidade, nenhuma dublagem passa.
- **O sentido funciona onde importa:** na emoção-v4, a fala de 0:16 ("O que você vê?") saiu grave, com sentido diferente
  do original; nas outras versões ("Que que você tá olhando?"), não.
- **Falsos alarmes da versão 1:** o Whisper escreve "está" onde a voz diz "tá" (0:16, concordância 0,66, "palavras
  engolidas") e erra nomes ("Elizabeth" → "Elisabeto", "Annette" → "a NET", "Huge Mart" → "Udmart"), e isso contava como
  "a voz não diz o texto". Corrigido na versão 2 (`CriterioAvaliacao.Concordancia`: formas faladas e nomes próprios
  fora da conta). Uma fala de mulher em 9:56 saiu como "voz de mulher numa fala de homem" (gênero da voz do ator
  errado; não corrigido).
- Graves da v21 (33): voz pouco natural 20, a voz não diz o texto 12, sentido diferente 12, rápida demais 6, gênero
  trocado 8 (uma fala pode ter mais de um).
- Medidor: 464–564 MiB de pico no torch, ~0,5 GB a mais no `nvidia-smi`; /medir 0,7 s por fala sozinho. A avaliação
  inteira, com separador, dublador, Whisper e `gemma3:12b`: 3,3 s por fala na v21 de 10 min (12 min no total).

#### Juiz de emoção contra a dublagem profissional (2026-12-14, sem escuta)

Pedido do usuário (14/12): avaliar a emoção da dublagem sem ouvir, comparando a nossa voz com a dublagem profissional
da mesma fala. As marcas de escuta dele foram apagadas em 14/12, então a validação usa só pares humanos (ator EN ×
dublagem profissional PT) e controles. Script: `.claude/skills/avaliar-dublagem/scripts/juiz_emocao.py` (CPU;
ativação e dominância pelo `3loi/SER-Odyssey-Baseline-WavLM-Multi-Attributes` em `ativacao_odyssey.py`, tom,
fração com tom e HNR pelo Praat). Até a troca do mesmo dia o medidor era o `audeering/wav2vec2-large-robust-12-ft-emotion-msp-dim`
(`ativacao_msp.py`, hoje com `--medidor msp`).

**Como julga:** cada medida vira "relativa à média do próprio personagem" e o juiz mede se a versão sobe e desce junto
com a profissional (Spearman dentro do personagem). Sem isso a régua premia o timbre: na bancada do Thunderbolts, a
amostra de voz (constante por fala) "segue" a ativação da profissional com 0,72 bruto e 0,02 dentro do personagem.
Nota = média de 5 eixos; o ator original dá o teto; a mesma versão com as falas sorteadas dentro do personagem dá o acaso.

**Quais eixos valem** (medidos com o msp-dim; com o odyssey, na tabela da troca; ator × profissional, dentro do personagem, Derry e Superman 10 min, 142–156 falas de 1 s ou
mais, IC 95%): ativação 0,73 [0,62; 0,80], dominância 0,72 [0,60; 0,80], tom mediano 0,71 [0,59; 0,79], fração com tom
0,57 [0,44; 0,70], HNR 0,38 [0,22; 0,53]. Ficam só como informação: positividade 0,18 [0,02; 0,34] (o msp-dim já era
fraco nela) e faixa de tom 0,29; variação de volume 0,31 e pico de volume 0,20 ficaram de fora. A ativação também se
confirma em 7 títulos DUAL (320 pares, dentro do título): 0,71 (de 0,52 no Truque de Mestre 3 a 0,86 no Malcolm E03).
O emotion2vec+ separa o par verdadeiro do trocado com 0,62 de AUC dentro do título (16 títulos, 7.764 pares, sem
descontar o personagem) e ficou de fora (precisa do contêiner; não medido dentro do personagem).

**Troca do medidor (2026-12-14): odyssey no lugar do msp-dim.** Os 4 modelos na mesma entrada (Derry + Superman, 156 falas,
15 personagens, 624 trechos, CPU). Tom, fração com tom e HNR vêm do Praat e são iguais em todos; só ativação e
dominância mudam a nota. "Segue / amplitude" contra a profissional:

| Modelo (licença) | nota ator | v28e | atual | acaso p95 (ator / v28e / atual) | atual − v28e (IC 90%) | ativação: ator, v28e, atual | dominância: ator, v28e, atual | positividade (informativa) | concorda com o msp-dim* | s por trecho |
|---|---|---|---|---|---|---|---|---|---|---|
| audeering msp-dim (CC BY-NC-SA 4.0), o anterior | 0,620 | 0,166 | 0,154 | 0,090 / 0,084 / 0,073 | −0,012 (−0,100 a +0,066) | 0,73 / 1,03; 0,20 / 0,56; 0,17 / 0,56 | 0,71 / 1,12; 0,18 / 0,59; 0,22 / 0,57 | 0,18 / 1,33; 0,07 / 1,00; −0,05 / 1,18 | 1 | 0,43 |
| **3loi SER-Odyssey WavLM Multi-Attributes** (MIT), **em uso** | **0,657** | 0,176 | 0,220 | 0,088 / 0,080 / 0,085 | +0,044 (−0,045 a +0,128) | 0,81 / 1,03; 0,23 / 0,45; 0,34 / 0,50 | 0,81 / 1,09; 0,20 / 0,47; 0,38 / 0,51 | 0,06 / 1,22; 0,10 / 0,73; 0,20 / 0,80 | 0,86 | 0,36–0,58 |
| tiantiaf WavLM large (Vox-Profile; RAIL, não comercial) | 0,637 | 0,187 | 0,182 | 0,082 / 0,072 / 0,085 | −0,005 (−0,098 a +0,076) | 0,75 / 1,22; 0,23 / 0,60; 0,22 / 0,51 | 0,77 / 1,36; 0,26 / 0,60; 0,32 / 0,54 | 0,02 / 1,51; 0,25 / 1,20; 0,26 / 0,96 | 0,88 | 0,73 |
| tiantiaf Whisper large-v3 (Vox-Profile; RAIL, não comercial) | 0,625 | 0,179 | 0,229 | 0,094 / 0,062 / 0,071 | +0,051 (−0,029 a +0,129) | 0,74 / 1,10; 0,24 / 0,59; 0,37 / 0,70 | 0,72 / 1,17; 0,20 / 0,57; 0,40 / 0,61 | 0,71 / 1,11; 0,65 / 0,90; 0,72 / 1,10 | 0,76 | 2,64 |

\* Spearman da ativação na voz profissional, dentro do personagem.

- **Por que o odyssey:** é o único que reconhece a interpretação humana melhor que o msp-dim fora do ruído: segue médio de
  ativação e dominância do ator +0,09 (IC 90% +0,02 a +0,16; quase todo no Derry, 0,43 → 0,63; Superman 0,83 → 0,85).
  Vox-WavLM +0,04 (−0,03 a +0,11), Vox-Whisper +0,01 (−0,07 a +0,09).
- **Atual × v28e:** na nota, nenhum separa as duas. Só em ativação e dominância a atual fica à frente no odyssey (+0,15,
  IC 90% +0,01 a +0,28) e no Vox-Whisper (+0,17, +0,04 a +0,30), e não no msp-dim nem no Vox-WavLM: indício, não prova.
- **Positividade do Vox-Whisper** alta até nas vozes sintéticas, e não pela duração da fala (conferido): provável leitura do
  texto, não da interpretação (hipótese, não medida). Não usar como eixo.
- **Limites:** 2 títulos; 130 das 156 falas têm menos de 3 s, e os Vox-Profile foram treinados com 3 a 15 s. VRAM: não
  medida (só CPU). Base de atores em pt-BR (emoUERJ) e títulos além destes dois: não medidos no odyssey. O emotion2vec+ só
  devolve classes, sem ativação nem dominância, e não substitui este medidor.
- **Onde fica:** `dados/modelos/odyssey-wavlm` (1,3 GB, no mesmo `.venv-dim`). Para baixar de novo: `model.safetensors` e
  `config.json` de `3loi/SER-Odyssey-Baseline-WavLM-Multi-Attributes` e o `config.json` de `microsoft/wavlm-large` salvo como
  `wavlm-large-config.json` (os pesos do WavLM já vêm no primeiro arquivo). Scripts e caches do teste:
  `dados/testes/juiz-emocao/modelos`. `--medidor msp` mantém o antigo, com cache próprio.

**Resultado com o msp-dim** (Derry + Superman, 156 falas, 15 personagens; os controles abaixo também são dele):

| Versão | nota [IC 95%] | % do ator | ativação: segue / amplitude / nível | dominância | tom | fração com tom | HNR |
|---|---|---|---|---|---|---|---|
| ator (teto) | 0,62 [0,55; 0,69] | 100 | 0,73 / 1,03 / −0,10 | 0,71 | 0,71 | 0,57 | 0,38 |
| v28e | 0,17 [0,08; 0,25] | 27 | 0,20 / 0,56 / −0,15 | 0,18 | 0,23 | 0,08 | 0,14 |
| atual (v17 + curva) | 0,15 [0,06; 0,24] | 25 | 0,17 / 0,56 / −0,02 | 0,22 | 0,08 | 0,17 | 0,12 |
| acaso (p95) | até 0,07–0,09 | | | | | | |

Atual − v28e: −0,01 (IC 90% −0,10 a +0,07): **a troca para o v17 com curva não mudou o quanto a voz acompanha a
interpretação**; mudou o nível (ativação −0,15 → −0,02 da profissional). A amplitude 0,56 confirma o achatamento medido
em `dados/leitura-voz/calmas` (inclinação 0,34). Por título o ator dá 0,37 no Derry (46 falas) e 0,71 no Superman
(110): com menos de ~100 falas a nota fica larga demais (IC de ±0,17). Falas fora do tom (ativação mais longe da
profissional do que o ator fica em 90% das falas, 0,17): atual 25%, v28e 28% (ator 10% por definição); a lista sai com o
sentido ("calma demais"/"intensa demais") para a autocorreção.

**Controles:** sorteio dentro do personagem dá −0,08 a +0,07. Duas sementes da mesma versão (62 falas do
Thunderbolts, só os eixos do Praat): diferença 0,012 (IC 90% −0,03 a +0,06). A mesma voz acelerada 1,15× ou 0,87×
mantém a ordem da ativação (Spearman 0,97) e muda o nível em ±0,05. **Bancada inválida:** no `conjunto_grande` do
Thunderbolts a amostra de voz de cada fala é a própria fala profissional (sem 0,3 s em cada ponta; correlação 0,97–0,999):
ali v17 e v19 dão 107–113% do ator, porque a voz copia a interpretação da amostra. Para medir emoção use dublagens
inteiras da lib (amostra do personagem, não da fala) ou bancadas com a amostra da lib.

**Uso e limites:** mede se a voz acompanha a interpretação profissional, não se soa natural, e não substitui a escuta
de defeitos (sílaba a mais, palavra trocada). Diferença menor que ~0,08 entre versões não aparece com 156 falas.
Decisão: **adotado como régua de versão** (fora da lib); próxima medida: o teste das amostras calmas
(`dados/leitura-voz/calmas/teste1`). Dados: `dados/testes/juiz-emocao`. Conferido no PC (Windows, CPU, `.venv-medidas` + `.venv-dim`): 624 trechos em 189 s, mesmas notas.

**Conjunto grande e nota por palavra (2026-12-15, só CPU).** Pedido do usuário: mais falas para julgar, e medir por palavra
além da fala inteira.

- **Conjunto:** `conjunto_juiz.py` junta os pares ator EN × dublagem profissional já separados para o treino: 2.046 falas,
  156 vozes, 13 títulos (`dados/conjuntos/juiz-emocao`). Personagem = grupo de voz (ECAPA), não a diarização da lib. A
  escolha não olha emoção: 1 a 8 s, resíduo até −10 dB, os dois falando ao mesmo tempo.
- **Três títulos saíram** porque o recorte em inglês do treino v17 era de outra fala: Truque de Mestre 3 (19,1 s), Silent
  Hill (11,1 s) e Se Beber 1 (0,9 s). Com eles o teto caía para 0,49 (Silent Hill 0,06; Truque 0,18).
- **Fala inteira, ator × profissional:** nota 0,54 [0,52; 0,56], acaso até 0,03. Ativação 0,69, dominância 0,68, tom 0,60,
  fração com tom 0,45, HNR 0,27: os 5 eixos se confirmam; positividade 0,26 e faixa de tom 0,20 continuam de fora. Por
  título, de 0,41 a 0,63. É menor que o 0,66 de Derry + Superman; o agrupamento automático das vozes pode explicar (não medido).
- **Precisão da nota do ator (IC 95%) por número de falas:** 100 ±0,10; 156 ±0,07; 300 ±0,05; 600 ±0,04; 1.200 ±0,03; 2.046 ±0,02.
- **O conjunto valida a régua, não uma versão:** para julgar a lib nele é preciso gerar essas falas (GPU). Atenção: o
  adaptador em uso treinou com parte destes títulos (também Derry e Superman); Malcolm E01 ficou fora do treino.

| Derry + Superman + Malcolm E01 (271 falas) | fala inteira: nota [IC 95%] | por palavra: nota [IC 95%] (acaso) |
|---|---|---|
| teto humano | ator 0,66 [0,61; 0,70] | profissional 0,19 [0,10; 0,28] (até 0,06) |
| v28e | 0,13 [0,06; 0,19] | 0,07 [−0,02; 0,18] (até 0,06) |

A v28e fica abaixo da profissional por palavra: −0,11 (IC 90% −0,23 a −0,00). A versão atual só existe em Derry + Superman
(156 falas): fala inteira 0,22, por palavra 0,02 [−0,12; 0,16], contra 0,15 [0,03; 0,28] da profissional; a diferença entre
as duas não sai do ruído (IC 90% −0,29 a +0,04).

**Como mede a palavra** (`juiz_palavra.py`, opção `--palavras`): o `Systran/faster-whisper-small` (já no volume do Speaches)
acha as palavras na CPU; tom e volume de cada uma, relativos à fala e sem o que o texto sozinho daria (posição, frequência,
tamanho, pontuação); palavras de conteúdo do inglês e do português casadas pelo dicionário da lib. A nota é a correlação do
destaque da voz PT com o do **ator**; a profissional é o teto.

- **O sinal existe, mas é fraco:** no conjunto grande a profissional dá 0,22 [0,19; 0,26] (3.397 palavras), e o acaso, ao
  trocar a palavra por outra da mesma fala, fica até 0,00; positivo em 12 dos 13 títulos. Tom sozinho 0,22, volume 0,19.
  O padrão do texto foi ajustado em metade dos títulos e testado na outra.
- **Só vale na média:** com 150 falas com par a margem é ±0,11, com 300 ±0,08, com 600 ±0,05. Nunca julgue uma fala só; a lista de
  ênfases perdidas é pista.
- **Não compare por palavra com a profissional:** duas vozes lendo as mesmas palavras em português já se parecem (versões
  0,27 e 0,28 contra a profissional, mais que o próprio ator, 0,12; ensaio com a duração junto). Por isso a régua é o ator.
- **Duração fora:** correlaciona 0,27, mas é mais da palavra que do ator, e somada não muda o teto (0,22).
- **small × large-v3** (40 trechos do Malcolm E02): 96% (EN) e 93% (PT) das palavras iguais, tempos a 0,06 s na mediana; o
  large-v3 leva 4,5 vezes mais. CPU: 4 s por janela de 30 s com a máquina livre, 10 a 14 s dividindo com outros trabalhos. VRAM: zero.

Dados e experimentos: `dados/testes/juiz-emocao/conjunto`. Estado da voz (choro, rouquidão) continua sem medida.

### Sincronia labial (boca seguindo a voz dublada)

Pedido do usuário depois da v20 do Malcolm ("está na cara que está sendo dublado, o movimento da boca não está
batendo"). Pesquisados em 2026-11-28: LatentSync 1.6 (melhor imagem, 512 px, ~18 GB de VRAM: não cabe na GPU de 12 GB),
LatentSync 1.5 (256 px, ~8 GB declarados), MuseTalk 1.5 (mais rápido, relatos de boca tremida e borrada) e Wav2Lip
(sem uso comercial). Não há modelo da lib que dê para treinar para isso. O usuário autorizou baixar o LatentSync 1.5.

| Modelo | Uso testado | Resultado | Decisão | Detalhes |
|---|---|---|---|---|
| LatentSync 1.5 (`ByteDance/LatentSync-1.5`, pesos OpenRAIL++; código Apache-2.0 no commit `a229c39`) + VAE `stabilityai/sd-vae-ft-mse` (MIT) + detector de rosto InsightFace `buffalo_l` (**só uso não comercial**) | 3 primeiros min do Malcolm S01E01 dublado en→pt (v21), só nas falas em que o rosto de quem fala está na tela | 2026-11-28: 39 de 67 pedaços de fala (76,8 s de 107 s). SyncNet (LSE-C, maior é melhor / LSE-D, menor é melhor; média ponderada pelos quadros, com a voz dublada separada): **antes 2,02 / 12,49, depois 5,94 / 8,44**; o inglês original com o vídeo original, 6,39 / 7,75. Melhorou a LSE-C em 34 dos 39. Quadros conferidos: muda só a boca de quem fala, sem emenda visível; a boca fica um pouco mais macia que o resto do rosto (gerada a 256 px). RTX 3060: 21,5 s por segundo de vídeo sincronizado (difusão ~75%, 20 passos), ou ~9 min por minuto deste episódio; com DeepCache a difusão cai pela metade (48 s contra 80 s num pedaço de 3,6 s; qualidade não medida). VRAM: pico de 6,8 GiB do serviço (nvidia-smi; 4,7–4,9 GB alocados pelo PyTorch) | **não adotado**: o usuário viu o trecho de 3 min e achou estranho (2026-11-28); imagem e volume apagados | [docker/sincronia](../docker/sincronia/servidor.py), [scripts/sincronia/experimento.py](../scripts/sincronia/experimento.py); abaixo |

Como o experimento escolhe onde mexer: cada fala do relatório `.dublagem.json` (do começo ao fim da voz dublada, 0,25 s
de margem) é cortada nos cortes de cena; pedaços de menos de 0,5 s ficam de fora. Em cada pedaço o SyncNet mede os
rostos com o **inglês original** (canal central): o rosto com deslocamento de até 2 quadros e LSE-C de 3 ou mais é o
de quem fala (no original, quem fala dá LSE-C 3–10 e deslocamento de −2 a +1; os outros rostos, deslocamento grande ou
LSE-C baixa). Sem esse rosto, o pedaço fica intacto. O LatentSync recebe a posição dele (`alvo_x`) e mexe só nele (o
padrão do LatentSync é o maior rosto do quadro); 3 quadros de transição em cada ponta. O áudio que guia a boca é a voz
dublada separada pelo Demucs (sem a música). O vídeo fica no fps original (23,976): o áudio é fatiado nesse fps, sem
reamostrar os quadros para os 25 fps do treino.

Não adotado: o usuário achou a boca redesenhada estranha, apesar da melhora no SyncNet. Se for retomado, além da
aprovação falta trocar o detector de rosto `buffalo_l` (não comercial) se a lib for usada comercialmente e a lib
descarregar os outros modelos antes (6,8 GiB não cabem junto com um modelo 12b do Ollama). A receita ficou no
repositório (`docker/sincronia`, serviço `sincronia` no perfil `experimento` do compose, `scripts/sincronia`).

**Escolher a versão da fala pelo SyncNet, sem redesenhar a boca** (2026-11-28, também não adotado). A ideia era gerar
várias versões de cada fala com o rosto na tela e ficar com a de maior LSE-C. Antes de gastar GPU, foram medidas as 6
versões dubladas que já existiam dos 3 primeiros min (v15, v17–v21: mudam voz, encurtamento, pausas e algumas
traduções), nos mesmos 39 pedaços, com a voz separada pelo Demucs. O SyncNet rodou no processador, com o rosto
recortado uma vez por pedaço; ele reproduz a medida da GPU com diferença de até 0,2 por pedaço.

| Áudio sobre o vídeo original | LSE-C ↑ | LSE-D ↓ |
|---|---|---|
| Inglês original (teto) | 6,39 | 7,76 |
| Cada versão dublada (v15, v17, v18, v19, v20, v21) | 2,02–2,05 | 12,44–12,50 |
| Melhor das 6 versões em cada pedaço | 2,24 | não medido |

Só 17 dos 39 pedaços mudam mais de 0,3 entre as versões. Em quem fala no inglês, o deslocamento é de −2 a +1 quadros.
Nas dublagens ele fica espalhado ao acaso, até ±15 quadros, e só 1 pedaço chega a deslocamento de até 2 quadros com
LSE-C 3 ou mais (o 7, com 3,08). O ganho de escolher a melhor (+0,2) é do tamanho do ruído da medida. O SyncNet mede se
o som de cada fonema bate com o formato da boca, e o português não bate com a boca do inglês em nenhuma versão. Por
isso ele também não serve de régua para comparar dublagens: todas dão ~2. O que a dublagem consegue acertar é o ritmo
(falar quando a boca mexe e calar quando ela fecha), que a lib já mede pela voz original. A imagem do avaliador (a do
separador mais opencv, python_speech_features, scenedetect e torchvision; pesos `auxiliary/syncnet_v2.model` e
`auxiliary/sfd_face.pth` do `ByteDance/LatentSync-1.5`, 138 MiB) foi apagada.
Pesos no volume `transcritor-sincronia-pesos` (5,3 GiB: rede 4,8 GiB, Whisper tiny 73 MiB, VAE 320 MiB, `buffalo_l`
326 MiB, SyncNet e s3fd da medida 140 MiB); imagem `transcritor/sincronia:latentsync-1.5` (12,2 GB, sobre a do
separador). **Apagados em 2026-11-28** (`docker rmi transcritor/sincronia:latentsync-1.5` e
`docker volume rm transcritor-sincronia-pesos`); para baixar de novo: `docker compose up -d --build sincronia` (os pesos
vêm no 1º pedido).

## Glossário do usuário (tradução fixa de termos)

Opção `Transcritor:Traducao:Glossario` ([manual.md](manual.md#6-configuração)). Medido em 2026-11-21 no audiolivro
de 17 min com 4 termos ("Giant Peach" → "Pêssego Gigante", "Aunt Sponge" → "Tia Esponja", "Aunt Spiker" → "Tia Espeta",
"Auntie Spiker" → "Titia Espeta"), `translategemma:12b`, nas 23 frases que têm algum termo:

| Estratégia | Frases com a tradução fixa | Observação |
|---|---|---|
| Sem glossário (antes) | — | título saía "A Gigante Pera"; nomes ficavam em inglês |
| Dica nas instruções do prompt (protótipo) | 23/23 | perda das tags `<t>`: 12/23, contra 10/23 sem a dica (a lib já refaz sem contexto nesse caso) |
| Termo trocado no texto antes de traduzir (protótipo) | 21/23 | errou "Auntie Spiker" e uma vez escreveu "Dona Espeta" |
| **Na lib: dica + 2ª tentativa com o termo trocado** | **23/23** | arquivo inteiro traduzido em 10 min 54 s (transcrição do cache) |

- A troca no texto ficou só como 2ª tentativa, quando a tradução não traz o termo.

## Dicionário local (Wiktionary)

Não é modelo de IA: é um SQLite gerado do Wiktionary em inglês (extração wiktextract do kaikki.org, CC BY-SA 4.0 /
GFDL), para dar à tradução os sentidos reais de cada palavra. Opcional; como gerar e usar: [manual.md](manual.md#46-dicionário-inglês--português-opcional).

| Item | Medido em 2026-11-21 (dumps de 2026-10-30) |
|---|---|
| Download | `kaikki.org-dictionary-English.jsonl.gz` 534 MB (1.499.161 verbetes) + `kaikki.org-dictionary-Portuguese.jsonl.gz` 60 MB (447.028 verbetes) |
| Importação | 27 s; gera `dados/dicionario/dicionario.db` com 60 MB. Com as chaves de pronúncia e as listas de frequência (2026-11-22): 37 s, 61 MB |
| Frequência | [FrequencyWords](https://github.com/hermitdave/FrequencyWords) 2018 (`en_50k.txt` e `pt_br_50k.txt`, OpenSubtitles, CC BY-SA 4.0, ~0,6 MB cada): 99.268 palavras com posição |
| Conteúdo | 204.093 traduções (en → pt e as mesmas invertidas, pt → en, cada uma com o sentido em inglês), 106.867 definições curtas de palavras em português, 403.880 flexões ligadas à forma base |
| Consulta | todas as 2.348 palavras do audiolivro de 17 min: média 0,32 ms, mediana 0,26 ms, p99 1,07 ms (banco aberto); a 1ª consulta, abrindo o arquivo, ~3 ms |
| Cobertura | 97% das palavras do audiolivro com verbete (medido antes do ajuste do possessivo `'s`). Sem verbete: nomes próprios, contrações (`wasn't`, `you'd`) e palavras raras (`wistfully`, `beauteous`) |

- Com esses tempos, índice por embeddings (busca semântica) não é necessário para procurar palavra ou expressão.

### Dicionário na tradução de palavra (etapa A)

O modelo de palavra (`gemma3:4b`) recebe os sentidos do dicionário como opções numeradas (formato de escolha
múltipla) e responde `{"opcao": n, "traducao": "..."}`. As opções vêm da maior expressão da frase que contém a
palavra, e as que aparecem na tradução da frase ficam marcadas; palavra fora de expressão vai sem opções (regra atual,
decidida no conjunto de teste mais abaixo). O texto do modelo é descartado,
voltando à tradução da opção, quando copia a frase original ou fica longo demais.

Medido em 2026-11-21 com `transcritor avaliar-palavras docs/avaliacao/palavras-ambiguas.json` (32 palavras
ambíguas, 22 en → pt e 10 pt → en), RTX 3060:

| Situação | Sem dicionário | Com dicionário (regra final) | Tempo médio por palavra |
|---|---|---|---|
| Tradução da frase fornecida (ex.: do JSON, feita pelo 12b) | 30/32 (94%) — erra "gave up" e "running out" | **31/32 (97%)** — só usa o dicionário em expressões | 0,35 s → 0,36 s |
| Sem a tradução da frase (a lib traduz a frase com o 4b) | 26/32 (81%) — "pêra" para *peach*, "pena" para *feather*… | **29/32 (91%)** com todas as opções; 28/32 só com expressões (regra atual, ver abaixo) | 0,54 s → 0,73 s |

- Com a tradução da frase fornecida e **todas** as opções, o acerto caiu para 28/32 (88%): o modelo trocava o sentido
  que a tradução já indicava ("desist" em vez de "gave up"). Daí a regra: com tradução fornecida, só expressões.
- Erros que sobram com o dicionário: "honesto" para *fair* (injusto), "ride" para "pegar" (ônibus), "desist" /
  "relinquish" para "desisti".
- Duas respostas certas que o gabarito não previa foram acrescentadas antes da medição final, valendo para todas as
  colunas: "perceber" (*figure out*) e "too bad" ("que pena").
- Conjunto pequeno e as regras foram ajustadas nele: os números indicam a direção, não a precisão.

**Conjunto de validação** (`docs/avaliacao/palavras-validacao.json`, 78 casos novos: 54 en → pt e 24 pt → en, com
substantivos e verbos ambíguos, phrasal verbs, expressões idiomáticas, gíria e palavras pouco comuns). Não foi usado
para ajustar nenhuma regra. Medido em 2026-11-22, mesma máquina; o conjunto antigo, repetido no mesmo dia, deu os
mesmos números da tabela acima.

| Situação | Sem dicionário | Com dicionário | Tempo médio por palavra |
|---|---|---|---|
| Tradução da frase fornecida | 68/78 (87%) | 67/78 (86%) | 0,24 s → 0,40 s |
| Sem a tradução da frase | 59/78 (76%) | 59/78 (76%) | 0,43 s → 0,73 s |
| **Os dois conjuntos (110 casos), com tradução** | 98/110 (89%) | 98/110 (89%) | |
| **Os dois conjuntos (110 casos), sem tradução** | 85/110 (77%) | 88/110 (80%) | |

- No conjunto novo o dicionário não melhorou o acerto: o ganho medido nos 32 casos não se repetiu.
- Com a tradução fornecida, o dicionário acertou *kicked the bucket* e errou *broke down* ("cessar"); os outros erros
  são os mesmos nas duas colunas ("ouvidinho" para *perfect pitch*, "mole" para *mole* = toupeira, "chair" para
  "cadeira" = disciplina, "rolled" para "rolou" = aconteceu, "chave" e "mangas" devolvidas sem traduzir).
- Sem a tradução, o dicionário troca um tipo de erro por outro: conserta expressões e palavras menos comuns (*kicked the
  bucket*, *piece of cake*, *under the weather*, *eventually*, *pupils*, "puxa-saco", "cola" = cheat sheet), mas erra
  palavras comuns que o modelo sozinho acertava, escolhendo o sentido errado entre as opções (*scale* "escala" na
  balança, *nail* "pregar", *row* "linha" e "discutir", *ring* "toque", *mean* "querer", *plant* "aparelhagem",
  "ligar" a TV "call"). Daí a hipótese: sem tradução, usar o dicionário só em expressões, como já era com tradução,
  testada no conjunto abaixo.
- Casos no limite que o gabarito conta como erro: "dê o seu melhor!" para *break a leg* e "apertou" (sem "os olhos")
  para *squinted*. O gabarito foi escrito antes da medição e não foi mexido depois.

**Conjunto de teste e regra atual** (`docs/avaliacao/palavras-teste.json`, 82 casos novos: 58 en → pt e 24 pt → en,
mesma mistura do de validação, gabarito escrito antes de medir). Serviu para decidir a regra "dicionário só em
expressões, com ou sem a tradução da frase". Medido em 2026-11-22, mesma máquina:

| Situação | Sem dicionário | Dicionário completo (regra anterior) | **Só expressões (regra atual)** |
|---|---|---|---|
| Teste (82), tradução da frase fornecida | 73/82 (89%) | — (já era só expressões) | **76/82 (93%)** |
| Teste (82), sem a tradução da frase | 68/82 (83%) | 61/82 (74%) | **70/82 (85%)** |
| Validação (78), sem a tradução | 59/78 (76%) | 59/78 (76%) | **60/78 (77%)** |
| Ambíguas (32), sem a tradução | 26/32 (81%) | 29/32 (91%) | 28/32 (88%) |
| **Os três (192), sem a tradução** | 153/192 (80%) | 149/192 (78%) | **158/192 (82%)** |

- Tempo médio por palavra no teste, sem a tradução: 0,41 s sem dicionário, 0,71 s com o completo, 0,45 s só com
  expressões; com a tradução: 0,24 s → 0,39 s.
- No teste, o dicionário completo errou 13 palavras comuns que o modelo sozinho acertava, todas por escolher um sentido
  raro entre as opções: *bear* "carregar", *glasses* "vidro", *mine* "mineiros", *fan* "ventoinha" e "abanar", *tie* "amarrar", *order*
  "pedir", *set off* "irritar", *chuckled* "gracejar", "assistir" "attend", "esperar" "stand by", "corrente" (de ouro)
  "fob", "batendo" (na porta) "pound". Só com expressões, todas voltaram a acertar, e as expressões continuaram certas
  (*traffic jam*, *takes after*, "água corrente").
- O que se perde em relação ao completo: palavras sozinhas em que a opção ajudava (*toast* "brinde", "cara" = guy, e
  nas ambíguas "pêra"/"pena"); e *spill the beans* e *brought up*, em que o modelo escolheu outra opção.
- Às vezes a resposta é a frase inteira traduzida ("Eles cancelaram o casamento.", "This phone is very expensive"):
  conta como certa no gabarito, mas não é o formato esperado. Não tratado.

### Dicionário na tradução de frases (experimental, desligado por padrão)

Ideia: dar ao `translategemma` os sentidos do dicionário das palavras da frase, no mesmo lugar do prompt em que
entra a dica do glossário. Medido em 2026-11-22 com script fora da lib, sem contexto de frases vizinhas,
temperatura 0, RTX 3060. Acerto = a tradução traz uma das respostas aceitas da palavra ambígua
(`docs/avaliacao/palavras-ambiguas.json`, 32 frases).

| Situação | `translategemma:12b` | `translategemma:4b` |
|---|---|---|
| Sem dica (como hoje) | 30/32 — "madeira" para *bat*, "bebendo" para *sipping* | 29/32 — "pêra" para *peach*, "saboreando" para *sipping*, "I'm so sorry" para "que pena" |
| Dica só da palavra ambígua (todos os sentidos) | 32/32 | 29/32 — conserta *peach* e *sipping*, mas erra *bat* ("raquete") e "desisti" ("decided to stop") |
| Dica de todas as palavras de conteúdo com 2+ traduções (até 6 cada) | 32/32 | não medido |

A dica só da palavra ambígua serve de teto: na prática a lib não sabe qual palavra da frase é a difícil. A versão
realista (todas as palavras) foi comparada em 40 frases do audiolivro com o 12b:

- Sem dica, rodar duas vezes já muda 4 das 40 frases (variação do próprio modelo, mesmo com temperatura 0). Com dica,
  36 mudaram; a dica tem em média 1.470 caracteres; tempo 3,2 → 3,5 s/frase.
- Melhorou: *porcupine* "ouriço" → "porco-espinho", *chopper* "ferramenta de corte" → "machadinha", *stove* "lareira" →
  "fogão", "querida" → "meu querido" (James é menino).
- Piorou: "James" virou "Tiago" em 6 frases (o dicionário traduz o nome), *breath* "hálito" → "respiração", *stale*
  "rançoso" → "abafada", "My dear old trout" saiu sem sentido.
- Escolher só as palavras raras resolveria o ruído, mas o dicionário não tem frequência: o número de sentidos não
  separa rara de comum (*toothbrush* 1, *river* 4, *gizzard* 1). Palavras raras de verdade do audiolivro (*wistfully*,
  *beauteous*, *musty*, *curvy*) nem têm verbete.
- Conclusão da 1ª rodada: não entrou na lib. Faltavam uma lista de frequência de palavras para escolher as raras,
  pular nomes próprios e um avaliador de qualidade da frase inteira.

**2ª rodada: dica só das palavras raras** (medido em 2026-11-22, mesmo script e máquina, 12b). Lista de frequência:
[FrequencyWords](https://github.com/hermitdave/FrequencyWords) 2018, `en_50k.txt` e `pt_br_50k.txt` (contagens de
legendas do OpenSubtitles, CC BY-SA 4.0, ~0,6 MB cada). Recebem dica as palavras de conteúdo fora das 10.000 mais
frequentes (vale a melhor posição entre a palavra e a forma base) que têm verbete; palavra com maiúscula no meio da
frase é tratada como nome e pula. O limiar de 10.000 foi escolhido antes de medir.

| Medição | Sem dica | Dica só das raras |
|---|---|---|
| Ambíguas (32), acerto da palavra | 30/32 | 30/32 (2 frases com dica) |
| Validação (78) | 72/78 | 72/78 (13 com dica, 6 mudaram, todas certas nas duas) |
| Teste (82) | 80/82 | 79/82 (9 com dica; *scowled* "careta" → "cara de desgosto") |
| Audiolivro, 40 frases | — | 17 com dica (média 208 caracteres, contra 1.470 com todas as palavras), 10 mudaram |

- Tempo: +0,1 s nas frases com dica (2,7 → 2,8 s/frase nos conjuntos); nas sem dica, nada muda.
- Melhorou no audiolivro: *gizzard* "bucho" → "moela", *porcupine* "ouriço" → "porco-espinho", *spoonfuls* "colheres
  de sopa" → "colheradas", *clump* "conjunto" → "amontoado" (2 frases), *clutching* "segurando" → "segurando com força".
- Piorou: "My dear old trout" perdeu o "velhinha" ("Minha querida, você está só pele e ossos"). Neutras (troca de
  palavra sem ganho claro): *mischief*, *flabby*, *unhappiness*, *seaside*, *creaky* ("rouca" → "com um tom áspero").
- Nenhum nome traduzido ("James" ficou "James"), o problema que travou a 1ª rodada.
- Nos conjuntos de palavras quase não há palavra rara, então eles medem só o dano (1 caso no limite); o ganho aparece
  em texto literário, onde a amostra é pequena (40 frases, sem gabarito).
- Situação depois da 2ª rodada: ganho pequeno em vocabulário raro, sem dano relevante no script. Implementado na lib
  (abaixo).

**Na lib, com contexto** (opção `LimiarPalavraRara`, medida com 10000; dicionário gerado com as listas; medido em
2026-11-22). Audiolivro inteiro (179 frases), `translategemma:12b` com as 2 frases vizinhas de cada lado, como o
comando `arquivo` faz. Sem gabarito: cada frase que mudou foi lida e comparada com o original.

| Item | Sem dica | Com dica |
|---|---|---|
| Tempo das 179 frases | 622 s | 602 s (variação normal) |
| Frases com dica | — | 54 (66 palavras) |
| Frases que mudaram | — | 43; as sem dica saíram idênticas nas duas rodadas |
| Melhores (leitura) | — | ~10: *seesaw* "escorregador" → "gangorra", *gizzard* "bucho" → "moela", *porcupine* "ouriço" → "porco-espinho", *spoonfuls* "colheres de sopa" → "colheradas", *crouching* "curvado" → "agachado", *eyeballs of a lizard* "olhos de uma lagartixa" → "globos oculares de um lagarto", *bristly whiskers* "pelos finos" → "pelos pretos e grossos", *clutching* "segurando com força", *churning* "se agitando", *clump* "amontoado" (2) |
| Piores (leitura) | — | ~7, duas mudando o sentido: "an ancient peach tree that never gave any peaches" virou "uma antiga macieira que nunca dava maçãs" (a dica era de *clump*, não de *peach*); "the ocean to paddle in" virou "o oceano para ele brincar com um remo". Também: "My dear old trout" perdeu o "velha"; *bony* "esquelética" → "tinha uma estrutura óssea evidente"; *jug* "jarro" → "recipiente"; *glared* "lançou um olhar furioso" → "olhou fixamente"; *piggy eyes* "semelhantes aos de um porco" → "amendoados" |
| Neutras | — | o resto (troca de palavra ou de ordem sem ganho claro) |

- A 1ª versão contava contrações como raras ("don't", "isn't" não estão na lista como uma palavra só): 67 frases com
  dica e 48 mudadas. Corrigido (possessivo vale pela palavra, contração pula) antes da rodada da tabela.
- Advérbios em -ly comuns de sentido óbvio (*enormously*, *comfortably*, *madly*) ficam fora das 10.000 e ganham dica
  sem necessidade; não tratado.
- Com o contexto das vizinhas a dica mexe mais na frase do que no script sem contexto (10 de 40 frases mudaram lá).
- **Decisão:** fica na lib desligada por padrão (`LimiarPalavraRara = 0`), como experimental. Ganhos reais em
  vocabulário raro, mas erros de sentido em partes da frase que a dica nem cita ("macieira") pesam mais num texto
  para estudo. Para retomar: dica mais curta (só a 1ª tradução de cada palavra), limiar maior (só palavras muito
  raras) ou conferir se a tradução com dica não trocou palavras que a sem dica tinha certas.

### Palavras de som parecido (chave de pronúncia)

Para corrigir palavra que o reconhecimento de fala ouviu errado. Cada palavra do dicionário e suas flexões ganha
uma chave de pronúncia (Double Metaphone no inglês, biblioteca Phonix; Metaphone pt-BR, biblioteca MetaphonePtBr);
`ProcurarParecidas` devolve as de chave igual ou a uma letra, ordenadas pela soma das distâncias de pronúncia e de
escrita e pela quantidade de verbetes. Medido em 2026-11-21:

| Item | Valor |
|---|---|
| Palavras com chave | 495.880 (com as flexões); importação passou de 27 s para 32 s; banco continua com ~60 MB |
| Consulta | 5,8 ms (inglês) e 11 ms (português) com as chaves em memória; a 1ª consulta carrega as chaves (~50–150 ms) |
| Posição da palavra certa em 20 pares de confusão montados à mão (12 en, 8 pt: "wright" → "right", "xuva" → "chuva"…) | 1º lugar em 8/20; até o 5º em 16/20; até o 15º em 18/20 |

- Fora dos 15: "arts" → "aunts" (chave a 1 letra, mas escrita a 2 e dezenas de palavras mais próximas, como "parts",
  "warts") e "pesego" → "pêssego". Só a pronúncia não decide: a escolha final precisa do contexto da frase (LLM) ou de
  ouvir o trecho de novo.
- Sem frequência de uso real: "mais comum" é aproximado pela quantidade de verbetes.

### Erros reais na fala do usuário (`avaliar-fala`)

20 frases ditas pelo usuário no microfone (12 en, 8 pt, 212 palavras, `docs/avaliacao/frases-para-gravar.json`),
cheias de palavras que se confundem pelo som; gravadas com `scripts/gravar-frases.ps1` (pico de 5% a 16%) e
medidas com `transcritor avaliar-fala` em 2026-11-21:

| Item | Valor |
|---|---|
| WER | 8,0% — 14 trocas, 0 faltas, 3 sobras (inglês 14 erros em 130 palavras, 10,8%; português 3 em 82, 3,7%) |
| Confiança < 0,5 como detector | pegou 2 das 17 palavras erradas ("both", "chop"); 1 alarme falso |
| Palavra certa entre as 15 parecidas (`ProcurarParecidas` da ouvida) | 8 das 14 trocas; 1º lugar em 4 ("aunt's" → "aunts", "crashed" → "crushed", "sela", "cela") |

- **A confiança quase não ajuda aqui:** os erros vêm com 0,6 a 1,0 — "concerto" → "conserto" 0,99, "sela" → "cela"
  1,00, "can't" → "can" 0,98, "cheap" → "sheet" 0,93. São palavras que existem e soam igual ou quase; o Whisper fica
  seguro. Detectar exige conferir o sentido da frase inteira (LLM), não só a confiança da palavra.
- **Homófonos são metade dos erros** (conserto/concerto, cela/sela, bare/bear, quite/quiet, crushed/crashed): a
  certa está nas parecidas e só o contexto escolhe.
- Fora das parecidas: "can't" → "can", "cheap" → "sheet", "bought" → "both", "he" → "they", "sessão" → "exceção",
  "paws" → "pawns" — som parecido demais para a chave ou palavra trocada por outra frequente.
- Primeira rodada descartada: o áudio começava já com fala (o dispositivo leva um instante para abrir) e o pico ficava
  em 1–6%; deu WER 17,5%, com 15 faltas no começo das frases. Por isso a captura agora conta o tempo a partir do aviso
  "Gravando: pode falar" e o script mostra o pico.
- Amostra pequena (uma pessoa, 20 frases, um microfone); serve para orientar, não para comparar modelos.

**2ª rodada, 49 frases** (2026-11-23, 567 palavras; as 20 acima + 29 novas, gravadas até o Enter):

| Item | Valor |
|---|---|
| WER | 6,3% — 28 trocas, 0 faltas, 8 sobras |
| Confiança < 0,5 como detector | 6 das 36 palavras erradas; 11 alarmes falsos |
| Palavra certa entre as 15 parecidas | 10 das 28 trocas |

Os erros, por tipo:
- **Som igual ou quase, só o sentido decide** (o Whisper fica seguro, 0,6–1,0): "sela" → "cela" (1,00), "concerto" →
  "conserto" (0,99), "sessão" → "exceção", "bare" → "bear", "quite" → "quiet", "aunts" → "aunt's", "stone" →
  "stone's", "crushed" → "crashed", "leave" → "live" (no tempo real).
- **Pronúncia** (o som saiu diferente): "bought" → "both", "cheap" → "sheet", "shop" → "chop", "invited" → "invaded",
  "bad" → "head", "waded" → "wandered", "acorns" → "corns", "shoveled" → "shoved", "wheelbarrow" → "barrel", "huge" →
  "whose". Das 4 frases de palavras raras (en27–en30), 3 saíram com erro no arquivo e as 4 no tempo real ("heron" → "Aaron").
- **Palavra pequena ou flexão:** "can't" → "can", "he" → "they", "a" → "the", "rained" → "raining", "it" → "it's",
  "ao" → "no", "à" → "a".
- **Leitura diferente do roteiro (2026-11-23):** reouvindo com a frase do roteiro como dica do Whisper, três "erros"
  eram o que o usuário disse de fato: "I said I said" (en15, a repetição volta mesmo com a dica), "It's raining"
  (en31, "rained" fica com 0,05) e "fomos no sítio" (pt16, "ao" fica com 0,03). O campo `falado` do JSON guarda isso
  e o `avaliar-fala` compara com ele: **WER 5,5% → 4,6%** (com a correção; 5,4% antes dela), as mesmas 5 trocas
  certas e 0 erradas. Sem como confirmar de ouvido o que foi dito, sete gravações foram descartadas
  (todas as gravações foram apagadas em 2026-12-14): en08 ("gave her up", "they"), en12 ("the bear pawns"), en21 ("the" por "a", 0,14
  com a dica), en24 ("head", 0,85 mesmo com a dica), en30 ("wind barrel", 0,88 mesmo com a dica), en03 ("cheap" fica
  com 0,01 com o roteiro e "sheet" com 0,90 com "sheet pen" de dica: leu "sheet" de novo) e en25 ("wall" 0,10, "hall"
  0,13). **Com as 42 restantes** (499 palavras): WER 2,6% → **2,0%** com a correção, 3 trocas certas ("aunt's" →
  "aunts", "quiet" → "quite", "cela" → "sela") e 0 erradas ("bear" → "bare" era da en12 e "chop" → "shop", da en03).
  Nas 42, toda palavra do roteiro que ficou errada volta com confiança de 0,16 ou mais quando o roteiro é a dica.

**3ª rodada, FLEURS** (2026-11-23): divisão `dev` do [google/fleurs](https://huggingface.co/datasets/google/fleurs)
(CC BY 4.0; frases da Wikipédia lidas por vários falantes; ~400 MB, baixados em `dados/conjuntos/fleurs/`, fora do Git),
medida com `avaliar-fala --corrigir` e as opções padrão. A referência é a transcrição original do TSV.

| Item | Português (`pt_br`) | Inglês (`en_us`) |
|---|---|---|
| Frases / palavras | 386 / 8.441 | 394 / 8.214 |
| WER do large-v3 | **4,1%** (267 trocas, 27 faltas, 53 sobras) | **5,8%** (329 trocas, 96 faltas, 52 sobras) |
| Número por extenso na referência e em algarismo na saída ("dez" → "10"), contado como troca | 39 trocas (~0,5 ponto) | 35 trocas (~0,4 ponto) |
| Confiança < 0,5 como detector | 15 das 320 erradas; 31 alarmes falsos | 49 das 381 erradas; 66 alarmes falsos |
| Palavra certa entre as 15 parecidas | 66 das 267 trocas | 63 das 329 trocas |
| Correção: WER antes → depois | 4,1% → 4,1% | 5,9% → 5,8% |
| Trocas da correção que baixaram os erros | 3 ("caretenoide" → "carotenoide", "obrangente" → "abrangente", "calçam" → "caçam") | 7 ("Mayat" → "Mayotte" 3×, "pray" → "prey", "estatuaries" → "estuaries", "blanching" → "blending", "-Ferise" → "Therese") |
| Trocas de uma errada por outra errada | 4 ("derrebando" → "derrubando", era "derramando"; "avalização" → "avaliação", era "visualização"; "bajãs" → "beijos"; "janghans" → "jangans") | 3 ("genus" → "genius", era "Guinness"; "Bishkesh" → "Bishkek", a referência tem "Bishkek's"; "-pervading", a referência tem "all-pervading") |
| Trocas que estragaram palavra certa | **0** | **3** ("Manta" → "Malta", nome de cerveja; "theme" → "time"; "stealthily" → "stealthy") |
| Tempo do `avaliar-fala` | 9,7 s por frase (119 min) | 11,2 s por frase (128 min) |

- Em fala lida e limpa o large-v3 erra pouco. Os erros que sobram são nomes próprios, palavras raras e normalização
  (números, hífens, pontuação), e a correção quase não muda o WER. O ganho medido nas 49 frases do usuário (6,3% →
  5,5%) vem dos homófonos e da pronúncia de quem fala, que o FLEURS quase não tem.
- As 3 trocas que estragaram são todas em inglês; duas trocam uma palavra que existe e encaixa ("theme",
  "stealthily"), e nem o BERT nem o áudio seguraram. Viraram duas regras da conferência (ver "4ª rodada").
- WER com os números normalizados ("dez" igual a "10") antes de comparar: não medido.

**4ª rodada, fala espontânea e regras novas** (2026-11-24): `avaliar-fala --corrigir` com as opções padrão de então
(correção e gemma nos homófonos ligados), em quatro conjuntos, fora do Git em `dados/`:

- **FLEURS `dev`**, os mesmos da 3ª rodada. O inglês estava muito baixo (pico mediano −39 dBFS; os arquivos baixos
  tinham WER 6,4%, os outros 4,7%) e foi normalizado para pico de −3 dBFS. Nas mesmas 384 frases, os erros da
  transcrição (antes da correção) foram de 466 para 445 (~5,8% → ~5,6%).
- **CORAA v1.1 `dev`** ([gabrielrstan/CORAA-v1.1](https://huggingface.co/datasets/gabrielrstan/CORAA-v1.1); CC BY-NC-ND 4.0
  segundo o artigo): português falado espontâneo (entrevistas, conversas, aulas). Amostra de 400 trechos de 4 s ou
  mais, 80 por projeto, 6.336 palavras. A referência escreve como foi falado ("num", "cê", "né", "é é").
- **AMI** ([edinburghcstr/ami](https://huggingface.co/datasets/edinburghcstr/ami), `ihm`, `test`, 1º arquivo; CC BY 4.0):
  reuniões em inglês, 3 reuniões e 4 falantes. Amostra de 400 trechos normalizados para pico de −3 dBFS, 7.419
  palavras, referência em minúsculas.

Antes da rodada, duas regras novas na conferência, para os estragos da 3ª rodada: a frase reouvida tem de bater com
pelo menos 60% das outras palavras (`ConferenciaCorrecao.MinimoOutrasIguais`; o Whisper tinha inventado "I'll see you
next time" e confirmado "time") e advérbio em "-ily" conta como a mesma palavra que o adjetivo em "-y"
("stealthily" → "stealthy" deixa de ser troca). Nas 42 gravações do usuário nada mudou (3 certas, 0 erradas).

| Item | FLEURS pt | FLEURS en (384 de 394 frases) | CORAA | AMI |
|---|---|---|---|---|
| WER do large-v3 | 4,1% | ~5,6% | **19,2%** | **20,2%** |
| WER sem formas faladas, hesitação, repetição e números até 20 (conta aproximada, fora do `avaliar-fala`) | 4,9% (5,2% na mesma conta crua) | 6,6% (6,9%) | **15,3%** (19,1%) | **14,7%** (20,1%) |
| Correção: WER antes → depois | 4,1% → 4,1% | não calculado (rodada parou) | 19,2% → 19,2% | 20,1% → 20,2% |
| Trocas que acertaram | 3 | 6 ("Mayat" → "Mayotte" 2×, "pray" → "prey", "blanching" → "blending", "estatuaries" → "estuaries", "-Ferise" → "Therese") | 1 ("capu" → "capô") | 0 |
| Uma errada por outra errada, ou só grafia | 4 | 4 ("Bishkesh" → "Bishkek", "Mould" → "Mold", "healing" → "hearing", "genus" → "genius") | 5 | 6 ("summarise" → "summarize" 2×, "summarisation", "-click", "Knight" → "Night", "fluences" → "fluencies") |
| Trocas que estragaram palavra certa | 0 | **0** ("theme", "stealthily" e "Manta" não voltaram) | **2** ("poliente" → "poluente", "gayzinhos" → "gays") | **1** ("four" → "for") |
| Tempo do `avaliar-fala` com a correção | 8,7 s/frase | não calculado | **33,0 s/frase** | 25,2 s/frase |

- **Decisão (2026-11-24): `CorrigirTranscricao` e `ConfirmarHomofonoComModelo` desligadas por padrão.** Em nenhum
  conjunto a correção mudou o WER; na fala espontânea estragou mais do que acertou e triplicou o tempo. Sem as duas, o
  padrão não precisa do `gemma3:12b` (8,2 GB; `preparar-ambiente.ps1 -ComCorrecao` baixa). Os homófonos só pelo BERT
  continuam ligados. Para religar: `--corrigir` no `arquivo` do Cli ou as duas opções no `appsettings.json`.
- Duas falhas do Ollama derrubavam o arquivo inteiro: no AMI, numa frase alucinada ("Errrrr…"), o `gemma3:12b`
  respondeu 500 ("token repeat limit reached"); agora essa frase fica sem correção. No FLEURS en, duas vezes (com o
  Whisper do Speaches dividindo a GPU) o Ollama passou de 5 min sem responder e o `avaliar-fala` parou (em ~330 e em
  384 frases); causa não confirmada, continua sendo erro.
- **A confiança não aponta o erro.** A confiança mediana das palavras trocadas foi 0,93 (FLEURS pt), 0,83 (en), 0,86
  (CORAA) e 0,86 (AMI); abaixo de 0,5 ficam só 5%, 12%, 16% e 18% delas, e no CORAA e no AMI há mais palavras certas
  abaixo de 0,5 (144 e 237) do que erradas (106 e 111).
- **Palavra fora do dicionário** (nem verbete, nem flexão, nem entre as 30 mil mais frequentes) como sinal de erro:
  marca só 0,2–1,2% das palavras certas (nomes e termos do assunto: "Niigata", "kundalini", "tfidf"), mas pega 20%
  (FLEURS pt), 13% (en), 4% (CORAA) e 5% (AMI) das erradas; a maioria dos erros é uma palavra que existe.
- No CORAA e no AMI, as diferenças mais comuns não são erro de reconhecimento: "pra" → "para" (31), "tá" → "está",
  "cê" → "você", "né" e "eh" que somem; "wanna" → "want to" (34), "cause" → "because" (20), "um" e "uh" que somem.

### Correção de palavras ouvidas errado

`ICorretorTranscricao` (opção `CorrigirTranscricao`, desligada por padrão desde 2026-11-24; ver a "4ª rodada" acima e
as decisões no fim desta seção): o modelo recebe a frase, as vizinhas e as palavras de
som parecido do dicionário, e devolve a frase corrigida; a lib só aceita a troca de uma palavra por outra de som
parecido. Medido em 2026-11-21 com o `gemma3:12b` na fala do usuário (20 frases, `avaliar-fala --corrigir`) e no
audiolivro de 17 min (179 frases, Whisper quase sem erro, onde toda troca é dano):

| Versão | Fala do usuário (WER 8,0% sem correção) | Audiolivro | Tempo |
|---|---|---|---|
| Modelo reescreve livre, sem trava (teste à parte) | 8,0% (acertos e erros se anulam); o `gemma3:4b` piorou para 9,9% com trocas absurdas ("knight" → "cat", "mau humor" → "bom humor") | não medido | ~4 s/frase |
| Trava de pronúncia + palavra de 4+ letras + 6 parecidas por palavra | 7,1% (4 certas, 0 erradas) | não medido | 3,4 s/frase |
| Idem, 10 parecidas | 6,6% (5 certas, 0 erradas) | 27 trocas, quase todas erradas ("know" → "knew", "terrible" → "horrible", "right" → "fight") | 3,6 s/frase |
| Idem + modelo explica antes ("analise") | 10,8% (11 certas, 8 erradas) | não medido | 5,5 s/frase |
| + só palavra com confiança < 0,95, sem flexão ("take" → "taken"), sem apóstrofo novo | 7,5% (3 certas, 2 erradas) | 19 trocas em 2.348 palavras, quase todas erradas ("well" → "wall", "blunt" → "plant", "stale" → "still"); 57 de 179 frases foram ao modelo | 2,6 s/frase duvidosa; audiolivro 69 s |
| + 2ª chamada que compara a frase com e sem a troca (uma troca por vez, a original é o padrão) | 7,1% (2 certas, 0 erradas) | 5 trocas: "marvellous" → "marvelous" (só grafia), "sandpit" → "sandbox", "tummy" → "dummy", "stale" → "still", "Three" → "There" (no "Chapter Three") | 3,4 s/frase duvidosa; audiolivro 86 s |
| 2ª chamada + conferência no áudio | 7,1% (2 certas, 0 erradas) | 1 troca ("marvellous" → "marvelous", só grafia) | 5,2 s/frase (todas as 20, pelo pipeline); audiolivro 340 s |
| **Atual**: sem a 2ª chamada, só a conferência no áudio (frase reouvida com a versão trocada como `prompt`, palavra nova com confiança ≥ 0,2) | **6,6% (3 certas, 0 erradas)** | **1 troca** ("marvellous" → "marvelous", só grafia) | 5,3 s/frase (todas as 20, pelo pipeline); audiolivro 181 s |

- **2ª rodada, 49 frases (2026-11-23):** WER 6,3% → 6,0%; 3 trocas certas ("aunt's" → "aunts", "chop" → "shop",
  "quiet" → "quite") e 1 errada ("leave" → "live", que estava certa). Os homófonos seguros ("cela", "conserto",
  "bear", "exceção") **não chegam ao modelo**: só vai a palavra com confiança abaixo de `LimiteConfiancaCorrecao`, e o
  Whisper dá 0,75–1,00 a elas. Para pegá-las, a escolha das palavras teria de incluir as que têm homófono no
  dicionário, mesmo com confiança alta. Tempo: 25,1 s por frase, contra 5,3 s na 1ª rodada; o `avaliar-fala`
  processa cada gravação como um arquivo, e a causa provável é a carga do Whisper e do `gemma3:12b` a cada arquivo
  com o `DescarregarModelosEntreEtapas` (não conferido).
- **Homófonos (2026-11-23, `CorrigirHomofonos`):** o dicionário agora guarda os homófonos que o
  Wiktionary lista (700 pares no português, 6.502 no inglês, contando os dois sentidos; "cela" ↔ "sela", "conserto" ↔
  "concerto", "their" ↔ "there"). Tentativas, medidas nas 49 frases do usuário e no audiolivro (`gemma3:12b` na
  correção, `DescarregarModelosEntreEtapas=false`):

  | Versão | Homófonos certos na fala (cela, conserto, bear) | Trocas indevidas no audiolivro | Tempo da correção no audiolivro |
  |---|---|---|---|
  | Palavra com homófono vai à correção principal, com a lista no pedido | 0 — direto no Ollama, o modelo manteve "cela", trocou o "conserto" certo e virou os dois "bear" em "bare" | não medido | não medido |
  | Pergunta por palavra, com lacuna no lugar dela, `gemma3:4b` | não medido | **49** ("four years" → "for", "your" → "you're", "right" → "rite", "there" → "their") | 2.334 s (o Ollama alternava 4b e 12b a cada pergunta) |
  | **Atual:** lacuna com o `gemma3:12b`, só grafias da lista de frequência, troca confirmada pela 2ª opinião | **0** — "sela" foi escolhida, mas a 2ª opinião recusou | **2** ("Aunt" → "Ant", "there" → "they're") | 291 s |

  - Isoladas, as lacunas até acertam: em 10 casos (5 do audiolivro, 2 da fala), `gemma3:12b` 9/10, `gemma3:4b`
    8/10, `translategemma:12b` 9/10. Mas no audiolivro há centenas de palavras com homófono, quase todas certas;
    errar 1 em 10 vira dezenas de estragos. A 2ª opinião corta o estrago, e junto os acertos.
  - Quando a mesma palavra aparece duas vezes na frase ("a cela … a cela do cavalo"), o modelo copia a outra. Num
    conjunto de 15 casos difíceis, o `gemma3:12b` errou 3 tanto com a palavra marcada quanto com a lacuna no lugar
    dela; o `gemma3:4b` foi de 3 para 2 erros.
  - A lista do Wiktionary traz grafias de brincadeira ou de dialeto escrito ("drynx", "peepul", "purrfect"); a lib
    só usa as que estão na lista de frequência.
  - Com os modelos de conversa (gemma3), a escolha não tem como dizer quão segura está, e não houve limite que
    consertasse sem estragar. O BERT, abaixo, resolve isso: dá uma probabilidade para cada grafia.
  - **Teste com BERT (modelo de lacuna), 2026-11-23, protótipo em Python, fora da lib:** `google-bert/bert-base-cased`
    (inglês) e `neuralmind/bert-base-portuguese-cased` (BERTimbau base), ~0,4 GB cada, na CPU. Nota de cada grafia =
    pseudo-log-verossimilhança dos tokens da palavra (cada um mascarado por vez, o resto da frase à vista);
    probabilidade = softmax das notas entre as grafias; troca só se a outra grafia tiver probabilidade ≥ limite.

    | Conjunto | Resultado |
    |---|---|
    | 23 casos difíceis (mesma palavra duas vezes na frase, "night"/"knight", "their"/"there", "right"/"write") | **22/23** (gemma3: 12/15); erra "o conserto de música" (dá 0,066 a "concerto") |
    | Audiolivro: 231 palavras com homófono, todas certas | trocas indevidas por limite: 10 (0,5), 6 (0,9), 5 (0,95), 3 (0,99); com 0,99 eram todas "Aunt" → "Ant" em "Aunt Spiker" (nome); sem palavra com maiúscula no meio da frase, **0** |
    | 49 frases do usuário, limite 0,99 | **1 certa** ("cela" → "sela", 0,997), **0 erradas**; não pegou "concerto" nem "bare" (o "pawns" errado ao lado atrapalha) |

    - Abaixo de 0,99 entram trocas erradas: "mirror" → "myrrh" (0,968), "pool" → "pall" (0,975), "need" → "knead" (0,912).
    - Tempo: 231 palavras em 43 s na CPU (~0,19 s cada), sem GPU.
    - **BERTimbau large (`neuralmind/bert-large-portuguese-cased`), 2026-11-23, mesmo protótipo:** testado para
      acertar "o conserto de música". **Não adotado:** não acerta e não melhora o resto.

      | Conjunto (português, limite 0,99) | Base (em uso) | Large |
      |---|---|---|
      | 7 casos difíceis | 6/7; erra "concerto" (0,066) | 6/7 pela grafia preferida, mas **5/7 com o limite**: erra "concerto" com mais certeza (0,035) e deixa "sessão de esportes" (prefere "seção", mas com 0,943) |
      | Frases em português das 49 gravações | "cela" → "sela" (0,997) | "cela" → "sela" (1,0); nada mais |
      | Trocas indevidas em 300 frases de exemplo do Wiktionary em português (320 palavras com homófono, todas escritas certo) | 6 ("cheque" → "xeque", "loot" → "lute", "suar" → "soar", "tença" → "tensa", "sena" → "cena") | 4 (as mesmas, menos "loot" e um dos "cheque") |
      | Tempo dessas 320 palavras na CPU | 55 s | 150 s (2,7×) |

      O large tem ~3× os parâmetros (RAM e tamanho na lib: não medidos). As trocas indevidas dos dois vêm quase todas
      de texto fora do padrão (gíria, ortografia antiga, palavra estrangeira); com o limite 0,99, ficam em 1–2% das
      palavras com homófono nesses exemplos, contra 0 no audiolivro em inglês.
    - **Albertina PT-BR (PORTULAN, DeBERTa), 2026-11-23:** modelos de lacuna mais novos, treinados em português do
      Brasil. Mesma conta, com os tokens da palavra achados pela posição no texto (servem para qualquer tokenizador) e
      a lacuna nas palavras repetidas; pesos em float32 (vêm em bfloat16, que quebra a 100M e reduz a precisão da
      900M). **Não adotados:** piores que o BERTimbau base em tudo.

      | Medida (português, limite 0,99) | BERTimbau base (em uso) | Albertina 100M (MIT) | Albertina 900M (licença "other") |
      |---|---|---|---|
      | 10 casos difíceis | **8/10** | 5/10 | 5/10 |
      | "cela" → "sela" na gravação pt07 | **troca (0,997)** | não (0,789) | não (0,027) |
      | "o conserto de música" | errado (0,047) | errado (0,166) | errado (0,004) |
      | Trocas indevidas nos 320 exemplos do Wiktionary | **6** | 8 | 9 (vários "porque" → "porquê") |
      | Tempo desses 320 | **52 s** | 111 s | 723 s |
      | Tamanho (safetensors) | 0,4 GB | 0,26 GB | 1,65 GB |
    - **Lacuna na palavra repetida (2026-11-23, em uso nos homófonos):** quando a mesma palavra aparece de novo na
      frase, o BERT tende a copiar a outra ocorrência. Na escolha de homófonos, as outras ocorrências viram `[MASK]`.
      Achado numa pesquisa por correção pelo contexto: o LanguageTool (API pública, 17 frases de teste) só pegou
      "concertar", "viajem", "piece"/"peace" e "right"/"write", e deixou passar "cela", "concerto", "sessão",
      "cheque" e "there"/"their"; a literatura usa o mesmo desenho da lib (candidatos de som parecido + modelo de
      lacuna + limite alto).

      | Medida | Sem a lacuna | Com a lacuna |
      |---|---|---|
      | "O concerto do carro … o concerto de música." (1º "concerto") | "conserto" com 0,751: não troca | **0,992: troca certo** |
      | "o conserto de música" | 0,066 para "concerto" | 0,047: continua errado |
      | Trocas indevidas nas 34 palavras com homófono repetidas na frase (exemplos do Wiktionary e audiolivro) | 0 | 0 |
      | 49 frases do usuário (`avaliar-fala`, com e sem `--corrigir`) | 6,2%; com a correção 6,3% → 5,6% (4 certas, 0 erradas) | o mesmo |
      | Audiolivro de 17 min, opções padrão | 1 troca ("marvellous" → "marvelous") | a mesma; 100,6 s |

      Na conferência das trocas do modelo de conversa (`ConferirCorrecaoComBert`) a lacuna fica desligada: ligada, perdeu
      "quiet quiet" → "quite quiet" (3 certas em vez de 4), porque ali a palavra repetida é a pista.
    - **BERT + `gemma3:12b` nos homófonos duvidosos (2026-11-23, `ConfirmarHomofonoComModelo`, ligada por
      padrão desde então):** os modelos de lacuna não sabem que se diz "concerto de música"; o modelo de conversa sabe. Quando
      o BERT dá à outra grafia entre 0,02 e 0,99, o `gemma3:12b` vê as duas frases ("1: … 2: …") e diz qual está escrita
      certo, duas vezes, com a ordem trocada; só troca se escolher a outra nas duas (sozinho, escolhia pela posição;
      com a palavra marcada entre colchetes, escolheu a opção 2 em 5 de 6). Com duas outras grafias que ganham da
      ouvida ("There house": "Their" e "They're"), fica a que ganha da outra. Medido com `avaliar-homofonos` (texto) e
      `avaliar-fala` (sem `--corrigir`), com o WhisperLiveKit parado:

      | Texto | Só o BERT (padrão) | BERT + gemma |
      |---|---|---|
      | 12 casos em português com a grafia errada | 6 certas | **10 certas, 0 erradas** ("Fomos ao conserto de música", "sela da prisão", "em cheque no tabuleiro", "porquê sempre") |
      | 8 casos em inglês com a grafia errada | 5 certas | **7 certas, 0 erradas** ("There house" → "Their", "in piece" → "peace") |
      | 49 gravações do usuário | WER 6,2% | **6,0%** ("bear pawns" → "bare pawns") |
      | Audiolivro de 17 min (texto certo) | 0 trocas, 18 s | **0 trocas**, 41 s |
      | 6.745 exemplos do Wiktionary em português | 7 trocas | 14: das 7 a mais, 3 acertam a norma ("para traz" → "trás", "o porque" → "porquê"), 2 erram ("pra trás" → "traz" em fala coloquial, "passar cheque" → "xeque") e 2 são duvidosas |
      | 1.500 exemplos do Wiktionary em inglês | 29 trocas (quase todas erradas; resolvido abaixo, em "Duas notas") | 33: as 4 a mais erram em poesia ou texto estilizado ("rode" → "rowed", "fair" → "fir", "heart" → "hart") e trocam "grey" → "gray" |

      Continuam errados nos dois: "conserto" repetido na mesma frase, "seção" → "sessão", "for years" → "four".
      Os exemplos do Wiktionary não são todos texto certo pela norma atual (ortografia antiga, fala transcrita), por
      isso as trocas a mais foram conferidas uma a uma. Na 1ª rodada, com o WhisperLiveKit no ar, o Docker Desktop
      parou de responder depois de ~10 min de chamadas ao `gemma3:12b` e foi reiniciado; causa não confirmada.
      **Decisão (2026-11-23): ligada por padrão** (revogada em 2026-11-24, ver "4ª rodada"). Conferido com todas as opções padrão e o WhisperLiveKit no ar:
      49 gravações com `avaliar-fala --corrigir`: 5 trocas certas e 0 erradas, WER 6,3% → **5,5%** (antes 4 certas,
      5,6%; a nova é "bear" → "bare"); audiolivro: a mesma única troca ("marvellous" → "marvelous"), 149,5 s de correção
      (100,6 s antes, mas com o WhisperLiveKit parado; não comparável direto). Risco aceito: em texto coloquial ou
      literário ainda troca a mais às vezes ("pra trás" → "traz"). Conferido depois (2026-11-23): esse erro só
      aparece na frase do Wiktionary com fala transcrita em grafia de dialeto e marcas "^([sic])" ("oiou", "muler");
      a mesma frase escrita normal, mesmo com "pra trás" duas vezes, e outras 6 frases com "pra trás"/"traz" saem
      certas. O Whisper não escreve essas marcas, então a pergunta ao gemma não foi mudada.
    - **Duas notas, vale a menor (2026-11-23, em uso):** quase todas as 29 trocas dos exemplos em inglês acima eram
      erradas e vinham do BERT sozinho, com ≥ 0,99: "love" → "luv", "what" → "watt", "need" → "knead", "through" →
      "thru". Causa: na nota, cada token é mascarado sozinho, então uma palavra rara de vários pedaços tem cada pedaço
      adivinhado vendo os outros ("lu" + "##v") e ganha nota alta. A correção publicada (PLL-word-l2r, Kauf e Ivanova,
      2023) mascara também os tokens seguintes da mesma palavra, mas sozinha erra para o outro lado ("you're" → "your",
      "nought" → "not"; 17 trocas nos exemplos em inglês) e perdeu 2 dos 6 casos certos em português. A lib calcula as
      duas notas no mesmo lote e usa, para cada grafia, a menor das duas probabilidades: só tem certeza quando as duas
      concordam. Medido com `avaliar-homofonos` e `avaliar-fala --corrigir`, opções padrão:

      | Texto | Antes | Duas notas |
      |---|---|---|
      | 12 casos em português com a grafia errada (só BERT / com o gemma) | 6 / 10 certas | 4 / **10** certas, 0 erradas |
      | 8 casos em inglês com a grafia errada (só BERT / com o gemma) | 5 / 7 certas | 5 / **7** certas, 0 erradas |
      | 6.745 exemplos do Wiktionary em português, com o gemma | 14 trocas, 172 s | **12**, 140 s (saíram "tença" → "tensa" e um "passar cheque" → "xeque") |
      | 1.500 exemplos do Wiktionary em inglês, com o gemma | 33 trocas, 31 min | **6**, 5,2 min; **3** depois de tirar colchetes em volta da palavra antes de olhar a maiúscula ("[Martin Luther King" → "Marten" saiu); sobram "grey" → "gray" (variante de grafia), "tics" → "ticks" e "shott" → "shot" (grafia antiga) |
      | Audiolivro, 179 frases (texto certo), com o gemma | 0 trocas, 41 s | 0 trocas, 26 s |
      | 49 gravações, `avaliar-fala --corrigir` | WER 6,3% → 5,5%, 5 certas, 0 erradas | o mesmo, 10,1 s por frase |

      Audiolivro de 17 min processado com as opções padrão (`arquivo`, transcrição do cache, WhisperLiveKit no ar): a
      mesma única troca ("marvellous" → "marvelous"), em 112,4 s contra 149,5 s antes. O custo do BERT por
      palavra quase dobra para palavras de vários tokens (lote de 2n−1 em vez de n); nos exemplos em português, só o
      BERT foi de 70 s para 86 s.
    - **Na lib (2026-11-23):** os mesmos modelos convertidos para ONNX (`scripts/exportar-bert.py`; diferença máxima dos
      logits para o PyTorch: 3e-5), rodando pelo ONNX Runtime 1.32 na CPU e tokenizados pelo `Microsoft.ML.Tokenizers`
      (mesmos tokens do Python; probabilidades iguais às do protótipo). Medido com a correção ligada
      (`DescarregarModelosEntreEtapas=false`):

      | Conjunto | Sem homófonos | Com o BERT (limite 0,99) |
      |---|---|---|
      | 49 frases do usuário | WER 6,3% → 6,0% (3 certas, 1 errada) | **6,3% → 5,8%** (4 certas, 1 errada; a nova é "cela" → "sela") |
      | Audiolivro de 17 min | 1 troca ("marvellous" → "marvelous") | a mesma 1 troca; **0 de homófono** |
      | Tempo da correção no audiolivro | 99 s | 122 s |

      O `avaliar-fala` ficou 2,2 s/frase mais lento (5,4 contra 3,2 s), porque abre os serviços (e o BERT) de novo
      para cada gravação; num arquivo, o modelo carrega uma vez.
      **Memória (medida em 2026-11-23):** pico do processo do Cli no audiolivro (transcrição em cache, só os
      homófonos, um idioma carregado — inglês): **683–684 MB** com o BERT contra 37 MB sem ele, ou seja **~0,65 GB
      de RAM por idioma carregado**; não usa GPU. Duas rodadas, 21–23 s cada. Os dois idiomas juntos: não medido
      (cada modelo só carrega na primeira frase do seu idioma).
    - Por isso `CorrigirHomofonos` passou a ligada e, desde 2026-11-23, roda mesmo com a correção pelo modelo
      desligada. Só os homófonos (antes de a correção pelo modelo ser ligada por padrão):

      | Conjunto | Sem homófonos | Com os homófonos |
      |---|---|---|
      | 49 frases do usuário (`avaliar-fala`, sem `--corrigir`) | WER 6,3% | **6,2%** ("cela" → "sela") |
      | Audiolivro de 17 min (transcrição do cache) | 0,5 s (tudo do cache) | 24,6 s, **0 trocas** |
- **BERT nas palavras parecidas (2026-11-23):** a mesma conta de probabilidade do BERT dos homófonos, aplicada às
  trocas de som parecido. Medido nas 49 frases (`avaliar-fala --corrigir`, homófonos ligados, contagem com o "antes"
  sem homófonos) e no audiolivro:

  | Variante | Trocas certas | Trocas erradas | WER | Audiolivro |
  |---|---|---|---|---|
  | `gemma3:12b` propõe, sem conferência | 4 | 1 ("leave" → "live") | 6,3% → 5,8% | 1 troca ("marvellous" → "marvelous", só grafia) |
  | BERT no lugar do modelo: compara a ouvida com as parecidas do dicionário, limite 0,5 / 0,9 / 0,99 | 3 / 0 / 0 | 4 / 3 / 1 ("invaded" → "envied", "corns" → "cairns", "barrel" → "beryl") | — | não medido |
  | **`gemma3:12b` propõe e o BERT confere (`ConferirCorrecaoComBert`), limite 0,5** | **4** | **0** | **6,3% → 5,6%** | a mesma 1 troca; 101 s |
  | Idem, limite 0,7 | 3 | 0 | 6,3% → 5,8% | não medido |

  - Sozinho, o BERT puxa para palavras raras que encaixam na frase; como conferência do modelo, só barra o que não
    faz sentido. Ficou ligada, com limite 0,5.
  - **Decisão (2026-11-23, revogada em 2026-11-24 pela "4ª rodada"): `CorrigirTranscricao` passou a ligada por padrão.** Com a conferência pelo BERT e no
    áudio, a correção não errou nenhuma troca nas 49 frases (4 certas) e no audiolivro só mudou uma grafia
    ("marvellous" → "marvelous"), em 101 s para 17 min. Continua corrigindo poucas das palavras erradas (ver abaixo);
    o ganho é pequeno, mas sem estrago medido. Custa o `gemma3:12b` no Ollama (8,2 GB, baixado pelo
    `preparar-ambiente.ps1`; `-SemCorrecao` não baixa) e ~3,5 s por frase duvidosa. Como o resultado sem erro depende
    da conferência, com `ConferirCorrecaoComBert` ligada a correção pelo modelo só roda no idioma que tem o BERT (num
    clone preparado com `-SemHomofonos`, não roda; sem a conferência eram 4 certas e 1 errada). Conferido depois da troca: o
    `arquivo` com as opções padrão numa gravação nova passou pela correção (chave do cache
    `corr.ollama_gemma3_12b_r4-cb_0.5-h3_0.99`).
  - As contagens das variantes "BERT no lugar do modelo" vêm de uma rodada em que o "antes" já incluía os homófonos
    (cada uma contou "cela" → "sela" como errada, sem efeito); a tabela já desconta isso.
- **Precisão baixa em texto já certo:** o modelo "corrige" palavras que só são raras ou literárias. A 2ª chamada
  cortou o dano no audiolivro de 19 para 5 trocas (~0,2 ponto de WER) sem perder ganho na fala do usuário (−0,9 ponto),
  mas a correção ainda acerta pouco: 2 das 17 palavras erradas. Por isso ficou desligada até 2026-11-23, quando a
  conferência pelo BERT zerou as trocas erradas (decisão acima).
- A 2ª chamada também recusou "aunt's" → "aunts", que estava certa: o modelo prefere manter a frase ouvida.
- O limite de confiança corta 2/3 das frases (mais rápido), mas também corta acertos com confiança alta
  ("conserto" → "concerto" veio com 0,99) e, ao mandar parecidas só das palavras duvidosas, parece empurrar o modelo
  a trocá-las.
- Homófonos com sentido claro na frase ("sela do cavalo", "bare paws") quase nunca foram corrigidos, mesmo com a certa
  na lista de parecidas.
- **Conferência no áudio** (medida em 2026-11-22, `faster-whisper-large-v3`): só a palavra candidata como `hotwords`
  ou `prompt` não mudou nada em 13 trocas da fala do usuário. Já a frase inteira trocada como `prompt` faz o Whisper
  copiar a dica, mas a confiança separa: com a frase certa, a palavra nova veio com 0,25–0,77 em 8 de 10 casos
  ("invited" 0,27, "sessão" 0,77, "sela" 0,53), e 0,01–0,11 em "cheap", "bare" e "paws"; com frases erradas de
  controle, 0,00–0,09 ("woke", "bass", "mal", "peixes", "pitch"), com uma exceção ("alargada" por "alagada", 0,67).
  No audiolivro, 16 trocas erradas (as 4 que passavam pela 2ª chamada e 12 de controle, como "gizzard" → "lizard")
  vieram com confiança < 0,001 ou nem apareceram. Daí o limite de 0,2.
- Com a mesma proposta do modelo (limite de confiança 0,95, sem 2ª chamada), antes eram 3 trocas certas e 2 erradas
  na fala; a conferência no áudio recusou as 2 erradas e manteve as 3 certas. Agora o que limita é a proposta: só 3 das
  17 palavras erradas são corrigidas. Homófonos com sentido claro ("sela do cavalo", "bare paws", confiança 0,64–1,00)
  continuam sem correção.
- O tempo a mais do audiolivro (86 s → 181 s) vem de reouvir cada frase com troca proposta, com o Whisper e o
  `gemma3:12b` dividindo a GPU de 12 GB; não medido em separado. Desde 2026-11-22 a correção roda em duas fases
  (todas as propostas, depois toda a conferência; ver [Um modelo por vez](#um-modelo-por-vez-no-processamento-de-arquivo-descarregarmodelosentreetapas)):
  propostas ~75–85 s + conferência ~25–30 s, com o mesmo resultado.
- Modelo maior para propor as trocas: não testado. O `gemma3:27b` (~17 GB) não cabe na GPU de 12 GB nem sozinho.

## Requisitos de hardware e software (testado)

| Item | Testado com | Mínimo recomendado |
|---|---|---|
| Sistema | Windows 11 Pro 26300 | Windows 10/11 64 bits (captura de áudio só no Windows) |
| GPU | NVIDIA RTX 3060 12 GB | NVIDIA com 12 GB para tudo junto; 8 GB sem a análise de sentido e sem os modelos 12b |
| Driver NVIDIA | 621.24 | 576 ou mais novo (CUDA 12.9 da imagem do WhisperLiveKit) |
| Docker Desktop | engine 29.9.3, backend WSL2 (WSL 3.0.5) | backend WSL2 com GPU |
| Memória da VM do WSL | 16 GB + 4 GB de swap (`.wslconfig`; até 2026-11-22, 12 GB) | 10 GB ou mais (com 4 GB o Ollama trava ao trocar de modelo); 16 GB numa máquina de 32 GB |
| RAM do programa que usa a lib (fora do WSL) | ~0,7 GB de pico com o BERT dos homófonos (um idioma) | +0,65 GB por idioma do BERT carregado; sem os homófonos, poucas dezenas de MB |
| Disco para o Docker | ~75 GB usados | 50 GB livres na 1ª preparação (pode ficar em outro disco) |
| .NET SDK | 10.0.400 | 10.0 |
| ffmpeg/ffprobe | 9.0 (gyan.dev) | qualquer versão recente no PATH |

### Uso de VRAM

Os serviços dividem a mesma GPU. Medido em 2026-11-21:
- tempo real (WhisperLiveKit turbo) + `translategemma:4b` + Speaches ocioso: ~5–9 GB;
- voz da dublagem (OmniVoice, fp16): pico de ~2,2 GB do serviço gerando (30 frases do curso, 2026-11-26); o modelo de
  idade e gênero (wav2vec2 large, fp32), carregado no mesmo serviço na separação dos personagens: pico de 1,65 GB
  (2026-11-27); a lib descarrega o serviço antes de outras etapas; com o adaptador de emoção ligado: não medido;
- comparação de vozes (fora da lib, sozinhos na GPU, 2026-11-29, `scripts/comparar-voz`): Qwen3-TTS 1.7B em bf16
  pico de 4,17 GB (VoiceDesign) e 4,21 GB (CustomVoice) do PyTorch, ~4,4 GB a mais no `nvidia-smi`; Chatterbox pt-BR
  3,53 GB do PyTorch, ~4,0 GB no `nvidia-smi`; cabem com o OmniVoice (~2,3 GB) mas não com um modelo 12b do Ollama;
- treino do adaptador de emoção (fora da lib, sozinho na GPU, 2026-11-28): preparo dos dados (Demucs + tokens do
  OmniVoice + ECAPA) pico de 5,02 GB; treino LoRA com gradient checkpointing, 3,27 GB (sem ele, passou de 11 GB);
- sincronia labial (LatentSync 1.5, experimento não adotado, serviço `sincronia`): pico de 6,8 GiB do serviço sincronizando
  (2026-11-28; ~11 GiB com o avaliador SyncNet carregado junto); precisa da GPU sem os modelos 12b;
- medidor da dublagem (UTMOS22 strong, serviço `avaliador`; medido em 2026-11-29): 464–564 MiB de pico no torch, ~0,5 GB
  a mais no `nvidia-smi`; a lib o liga só depois da
  dublagem gravada, com a voz já fora da GPU, e o descarrega antes do dublador, do Speaches e do Ollama conferirem
  timbre, transcrição e sentido;
- avaliador anterior (Qwen2.5-Omni 7B, thinker em 4 bits; removido em 2026-11-29, medido no mesmo dia): 7,8 GB com o
  modelo carregado, pico de 8,0 GB (`max_memory_allocated`) ouvindo dois trechos de 3 s, 8,5 GB no `nvidia-smi` com a
  área de trabalho; quantizar ao carregar chegava a 15,3 GB;
- separador de voz (Demucs `htdemucs_ft`): ~1,3 GB com o modelo carregado; a lib o tira da GPU antes do Whisper. No
  filme de 2 h, o pico da GPU inteira foi 6,7 GB (2026-11-25);
- arquivo com análise de sentido: `translategemma:12b` e `gemma3:12b` (~8 GB cada) são usados um depois do outro;
  rode com o WhisperLiveKit parado se a GPU tiver 12 GB. Desde 2026-11-25 a lib faz isso sozinha: o tempo real fica
  parado até uma sessão abrir, e o arquivo espera a sessão fechar (manual, seção 8).

Medido em 2026-11-23, 1.500 frases do `avaliar-homofonos --com-modelo` (31 min) com o `gemma3:12b` e o WhisperLiveKit
no ar, VM do WSL com 12 GB:
- GPU: 11,7–12,0 de 12,3 GB (o `gemma3:12b` inteiro na GPU, 7,5 GB);
- RAM do contêiner do Ollama: 8,5–9,3 GB, quase tudo cache do arquivo do modelo (o Ollama lê o modelo por mmap);
  WhisperLiveKit ~0,6 GB, Speaches ~0,3 GB. No fim, 2 GB disponíveis na VM e 1,6 GB de swap em uso;
- carregando o modelo sem mmap (`use_mmap: false`) o Ollama fica com 4,8 GB, mas a carga passa de 6,5 s para 21,8 s;
  não adotado, porque a lib descarrega e recarrega os modelos entre as etapas.

Nessa medição não travou, mas uma vez, num processamento longo nas mesmas condições, o Docker Desktop perdeu a VM
("no route to host") sem aviso nos logs; a causa não foi confirmada. Desde então a VM tem 16 GB (`.wslconfig`).

O Ollama descarrega um modelo depois de 10 min sem uso (`KeepAlive`), e o Speaches depois de 5 min (`WHISPER__TTL` no
`docker-compose.yml`; até 2026-11-22 o arquivo usava `STT_MODEL_TTL`, nome que a v0.8 ignora, e valia o padrão de 300 s
do mesmo jeito). No processamento de arquivo a lib não espera esses tempos (abaixo).

### Contêineres ligados sob demanda (2026-11-25)

Parados sem modelo carregado, os contêineres ainda ocupavam RAM da VM do WSL: Speaches ~0,8 GB, Ollama ~0,7 GB e
separador ~0,3 GB (`docker stats`). Agora ficam parados, e a lib liga cada um na primeira chamada e o desliga depois
de 5 min sem uso (`Transcritor:Conteineres`, manual seção 8). Tempo do `docker start` até o serviço responder, medido
com a GPU livre, duas vezes cada:

| Contêiner | 1ª subida | 2ª subida | Rota conferida |
|---|---|---|---|
| speaches | 16,8 s | 5,8 s | `/health` |
| ollama | 16,5 s | 7,6 s | `/api/version` |
| separador | 6,0 s | 3,9 s | `/health` |

A carga do modelo vem depois e não mudou (Whisper ~5–9 s; modelo de 4 GB do Ollama ~4 s). Parar os três juntos levou
4,0 s. Com tudo parado, o `servicos` do Cli levou 36,6 s (liga os três, confere e para). O mesmo áudio de 9 s
(`en02.wav`, `--saida Ambos`, cache vazio) levou 65,8 s com Speaches e Ollama parados e 49,7 s com os dois já no ar
(sem modelo carregado nos dois casos): a subida custou ~16 s por comando do Cli. No tempo real, a sessão liga o Ollama
enquanto espera a vez e o WhisperLiveKit sobe (~33 s), e com `Saida.Ambos` já carrega o modelo das frases. Medido
com o `simular` (áudio de 9 s, tudo parado no começo): na 2ª sessão cada tradução chegou 0,5–1,0 s depois da frase
confirmada; na 1ª (Ollama recém-ligado, modelo lido do disco) a primeira tradução só chegou 3,8 s depois da terceira
confirmação.

### Um modelo por vez no processamento de arquivo (`DescarregarModelosEntreEtapas`)

Ao fim de cada etapa a lib tira o modelo usado da GPU antes de a próxima carregar o seu, e antes de cada etapa tira
o do outro serviço (Whisper ou Ollama) que tenha sobrado de outra execução. Ollama: `keep_alive` 0, ~0,3 s. Speaches:
`DELETE /api/ps/{modelo}`, ~0,4 s. A correção passou a rodar em duas fases: primeiro o `gemma3:12b` propõe as trocas
de todas as frases, depois o Whisper confere cada uma no áudio.

O `DELETE /api/ps` da 0.8.3 original trava o serviço: o gerenciador de modelos pega a própria trava
(`threading.Lock`) duas vezes; o modelo sai da GPU, mas a resposta não volta e a transcrição seguinte fica pendurada
até `docker restart speaches`. A 0.9.0-rc.3 corrige isso, mas transcreve pior (tabela de transcrição acima). O projeto
usa a 0.8.3 com `threading.RLock` ([docker/speaches/Dockerfile](../docker/speaches/Dockerfile)): o `DELETE` respondeu
204 em 0,4 s, liberou os 3,8 GB e as transcrições seguintes saíram iguais. A imagem marca o `/health` com o cabeçalho
`X-Transcritor-Descarregar`; sem ele (imagem original), a lib não manda o `DELETE` e só espera o tempo ocioso.

Medido em 2026-11-22 no audiolivro de 17 min (179 frases; transcrição do cache), correção com conferência no áudio +
tradução com o `translategemma:12b`, memória da GPU lida a cada 2 s (`nvidia-smi`):

| Item | Antes (frase a frase, Whisper ocioso por 300 s) | Um modelo por vez, esperando o TTL de 10 s | **Um modelo por vez, `DELETE` (atual)** |
|---|---|---|---|
| Início | Whisper carregado (da transcrição anterior) | GPU vazia | Whisper carregado (de propósito) |
| Tempo total | 784 s | 800 s | 878 s |
| Correção (propostas + conferência) | ~117 s, intercaladas | ~75 + ~30 s, mais 10 s de espera | ~85 + ~25 s; o Whisper do início saiu em ~5 s |
| Tradução (179 frases, mesmo texto) | ~625 s | ~640 s | ~710 s |
| Pico de memória da GPU | 12,0 GB de 12,3 GB | 10,4 GB | 10,7 GB |
| Média de memória da GPU | 10,6 GB | 9,2 GB | 9,4 GB |
| Durante a tradução | Whisper (3,9 GB) + `translategemma:12b` (8,1 GB) juntos | só o `translategemma:12b` | só o `translategemma:12b` |
| Resultado | 1 troca ("marvellous" → "marvelous"), 179 traduções | idêntico | idêntico |

- O tempo total não serve para comparar: a tradução, que é igual nas três (mesmo modelo, mesmas frases, mesmo
  resultado), variou de 625 a 710 s entre as rodadas. A correção levou ~2 min nas três. O ganho é a folga de
  ~1,3–1,6 GB no pico, que deixa o tempo real ou outro programa usar a placa ao mesmo tempo sem o Windows passar
  memória de vídeo para a RAM, e o Whisper sair na hora em vez de 10 s depois.
- Uma rodada com o `DELETE` antes de a lib descarregar "o outro serviço" começou com o Whisper sobrando de testes
  manuais; como a transcrição veio do cache, a lib não o tirou e o pico foi 12,0 GB (862 s). Daí a regra de descarregar
  o outro serviço antes de cada etapa.
- Uma 1ª rodada de "depois" com o nome errado da variável (`STT_MODEL_TTL`) deixou o Whisper na GPU durante a
  tradução: 817 s e pico de 12,0 GB. Foi assim que o nome errado apareceu.
**Vários arquivos: um por vez ou em lote** (`ProcessarLoteAsync`, comando `arquivo a b c`). Medido em 2026-11-22 com
10 gravações curtas da fala do usuário (7–9 s cada, apagadas em 2026-12-14), transcrição + tradução com o
`translategemma:12b`, cache vazio, GPU vazia no início; tempo pelo relógio das amostras de memória (1 s):

| Forma | Tempo | Pico de memória da GPU | Resultado |
|---|---|---|---|
| Um por vez, descarregando entre as etapas (padrão) | ~486 s (~49 s por arquivo) | 10,2 GB | igual nas três |
| Um por vez, sem descarregar (`DescarregarModelosEntreEtapas=false`) | ~133 s | 12,0 GB | igual |
| **Em lote, descarregando** | **~91 s** | **9,8 GB** | igual |

- Um por vez com o descarregar ligado paga, a cada arquivo, a carga do Whisper (~5–9 s) e a do `translategemma:12b`
  (~15–20 s): em arquivos curtos isso domina. Num arquivo longo (o audiolivro de 17 min) a mesma carga é ~2% do tempo.
- O lote carrega cada modelo uma vez e fica o mais rápido e com o menor pico. Para processar vários arquivos seguidos,
  use o lote; um por vez, prefira desligar o descarregar se a GPU tiver folga.
- Achado à parte, igual nas três formas: em 4 das 10 gravações em inglês, a detecção automática de idioma do Whisper
  disse "pt" e devolveu o texto já traduzido para o português ("Eu posso descobrir se o clima será bom amanhã").
  Tratado depois pela conferência do idioma (ver [Conferência do idioma detectado](#conferência-do-idioma-detectado)).
- WhisperLiveKit (`large-v3-turbo`), medido de novo em 2026-11-22 (GPU inteira, `nvidia-smi`): com o contêiner
  parado, 0,7 GB; 30 s depois de `docker start`, sem sessão, 2,6 GB (carrega o modelo ao subir, ~1,9 GB); depois de
  uma sessão curta (`simular`, 9 s), 2,8 GB, e ficou assim. Reiniciar o contêiner devolve só ~0,2 GB, porque ele carrega
  de novo; só parado solta tudo. A medição anterior (0,7–0,9 GB em repouso e 3,0 GB depois da sessão) não se repetiu; a
  causa da diferença não foi confirmada.
- `liberar-gpu` (Ollama + Speaches + parar o WhisperLiveKit): de 6,6 GB para 0,7 GB, com o `gemma3:4b` e o
  WhisperLiveKit carregados; o WhisperLiveKit parou em 2,6 s.
