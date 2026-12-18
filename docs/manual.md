# Manual da Transcritor lib

Passo a passo para preparar a máquina, testar pelo console e usar a lib nos seus projetos.
Modelos, números e requisitos testados: [modelos.md](modelos.md). Modelos treinados aqui e como refazer: [treino.md](treino.md).

Sumário:
1. [O que a lib faz](#1-o-que-a-lib-faz)
2. [Instalar os pré-requisitos](#2-instalar-os-pré-requisitos)
3. [Baixar o código e preparar o ambiente](#3-baixar-o-código-e-preparar-o-ambiente)
4. [Usar pelo console (Cli)](#4-usar-pelo-console-cli)
5. [Usar a lib no seu projeto](#5-usar-a-lib-no-seu-projeto)
6. [Configuração](#6-configuração)
7. [Cache](#7-cache)
8. [GPU e memória](#8-gpu-e-memória)
9. [Problemas comuns](#9-problemas-comuns)
10. [Atualizar](#10-atualizar)

---

## 1. O que a lib faz

| Capacidade | O que entrega | Serviço por trás |
|---|---|---|
| Arquivo | Transcreve áudio ou vídeo e grava um JSON com frases e palavras, cada uma com início e fim; opcionalmente traduz cada frase e explica as expressões | Speaches + Ollama |
| Microfone em tempo real | Eventos `Provisorio` (texto que ainda muda) e `Confirmado` (texto final), com tradução | WhisperLiveKit + Ollama |
| Som do sistema em tempo real | O mesmo, com o que está tocando no computador | WhisperLiveKit + Ollama |
| Tradução | Português ↔ inglês pelo sentido: frase com as vizinhas como contexto; palavra solta com a frase | Ollama |
| Homófonos (com o dicionário e os modelos BERT) | Troca a grafia de palavras que soam igual pela que o sentido pede ("a cela do cavalo" → "a sela do cavalo"), antes de traduzir | BERT na CPU + dicionário |
| Correção da transcrição (ligada por padrão) | Troca palavras que o reconhecimento ouviu errado por outra de som parecido, pelo sentido da frase ("night" → "knight"), antes de traduzir | Ollama + dicionário |
| Dublagem | Grava a mídia com uma faixa dublada no outro idioma (inglês → português ou português → inglês): a voz do falante clonada, encaixada no tempo das falas originais, sobre a música e os efeitos originais | OmniVoice (serviço `dublador`) + Ollama + separador |
| Dicionário local | Sentidos reais de uma palavra ou expressão, inglês ↔ português, com a forma base das flexões ("gave" → "give") | SQLite gerado do Wiktionary |

Nos três modos você escolhe a saída: `Portugues`, `Ingles` ou `Ambos`. O texto sai sempre no idioma falado; a
tradução vem quando a saída pede o outro idioma.

Tudo roda local, de graça, na sua GPU. Os modelos ficam em contêineres Docker; a lib só faz as chamadas.

A lib não tem interface com o usuário. Ela entrega dados (JSON, eventos e objetos .NET); exibir legenda, tocar
o vídeo ou traduzir a palavra que a pessoa escolheu na tela é papel do app que usa a lib (outro projeto).

## 2. Instalar os pré-requisitos

Precisa de Windows 10/11 com GPU NVIDIA (12 GB recomendado; ver [modelos.md](modelos.md#requisitos-de-hardware-e-software-testado)).

1. **Driver NVIDIA** 576 ou mais novo (pelo NVIDIA App ou nvidia.com). Confira com `nvidia-smi`.
2. **Docker Desktop** com backend WSL2: <https://www.docker.com/products/docker-desktop/>.
   - Em *Settings › Resources › Advanced › Disk image location*, deixe o disco do Docker numa unidade com
     **60 GB livres** ou mais (a 1ª preparação baixa ~50 GB; ~58 GB com `-ComCorrecao`, ~48 GB com `-SemDicionario -SemHomofonos`).
     O clone tem também ~65 MB de modelos treinados aqui (`modelos/` e `docker/dublador/acustica`), que não se baixam.
3. **Memória da VM do WSL**: se existir `%USERPROFILE%\.wslconfig` com `memory` abaixo de 10 GB, aumente (abaixo,
   16 GB + 4 GB de swap, para máquina com 32 GB de RAM; com menos, 12 GB) e rode `wsl --shutdown`; com 4 GB o Ollama
   trava ao trocar de modelo. Com 12 GB a VM fica no limite quando o `gemma3:12b` e o WhisperLiveKit estão no ar
   (ver [modelos.md](modelos.md#uso-de-vram)).
   ```ini
   [wsl2]
   memory=16GB
   swap=4GB
   ```
4. **.NET SDK 10**, **ffmpeg** e **Git**:
   ```powershell
   winget install Microsoft.DotNet.SDK.10
   ```
   ```powershell
   winget install Gyan.FFmpeg
   ```
   ```powershell
   winget install Git.Git
   ```
   Abra um terminal novo depois de instalar, para o PATH valer.

## 3. Baixar o código e preparar o ambiente

1. Clone o repositório:
   ```powershell
   git clone https://github.com/richarddw1988/transcritor-lib
   ```
   ```powershell
   cd transcritor-lib
   ```
2. Abra o Docker Desktop e espere ele ficar pronto.
3. Rode o script de preparação:
   ```powershell
   .\scripts\preparar-ambiente.ps1
   ```
   Se o PowerShell bloquear scripts:
   ```powershell
   powershell -ExecutionPolicy Bypass -File .\scripts\preparar-ambiente.ps1
   ```

O script é idempotente (pode rodar quantas vezes quiser, só faz o que falta):
1. confere .NET 10, ffmpeg/ffprobe, GPU e driver, Docker, espaço do disco do Docker e memória do WSL;
2. constrói a imagem do Speaches (a oficial 0.8.3 com uma correção, ver seção 8), a do WhisperLiveKit (não há
   imagem publicada; ~22 GB, 20+ min na 1ª vez), a do separador de voz (PyTorch + Demucs, ~3 GB), a da voz da
   dublagem (OmniVoice, sobre a do separador) e a do medidor da dublagem (UTMOS e medidas do sinal, também sobre a do separador)
   e sobe os serviços;
3. espera cada serviço responder, confere se os contêineres enxergam a GPU e se o Speaches no ar é a imagem do
   projeto (aviso, se não for: a lib não consegue tirar o Whisper da GPU entre as etapas); depois para o WhisperLiveKit,
   que a lib liga sozinha quando uma sessão de tempo real abre (seção 8). Com `-SoConferir`, o WhisperLiveKit parado
   conta como certo, e Speaches e separador parados são ligados só para a conferência. O Ollama sobe pelo seu próprio
   compose (`docker compose -f docker/ollama/docker-compose.yml up -d`, projeto `ollama`, fora do `transcritor`), que
   ele usa junto com outros programas da máquina; os modelos ficam na pasta `D:\Projetos\ollama\models` (bind mount;
   em outra máquina, ajuste o caminho no `docker/ollama/docker-compose.yml`: se a pasta não existir, o docker a cria vazia
   e o `ollama pull` deste script baixa os modelos nela);
4. baixa os modelos que faltam (Whisper no Speaches; Hy-MT3 7B (`hy-mt3:7b`, do Hugging Face `tencent/Hy-MT3-7B-GGUF`, 5,15 GB) e translategemma 4b, gemma3 4b e, para a correção e a
   dublagem, gemma3 12b no Ollama; os pesos do OmniVoice, ~5,7 GB, no volume `transcritor-dublador-hf`; o UTMOS,
   411 MB de pesos do GitHub, conferidos pelo SHA-256, no volume `transcritor-avaliador-cache`);
5. compila a solução e roda `transcritor servicos`;
6. baixa o Wiktionary e as listas de frequência e gera o dicionário (`dados/dicionario/dicionario.db`; `-SemDicionario` pula);
7. converte para ONNX, num contêiner, os dois BERT dos homófonos e da conferência da correção (`dados/modelos/bert`;
   `-SemHomofonos` pula). Sem eles, a correção pelo modelo não roda (5.5).

No fim, Speaches, separador, dublador e avaliador também ficam parados: a lib liga cada contêiner na hora em que vai usá-lo e o
desliga depois de 5 min sem uso (seção 8); o que já estava no ar quando a lib chegou (ligado à mão) ela não desliga. O Ollama fica no ar (compartilhado): a lib não o liga nem o para, só tira o
modelo da GPU (`keep_alive` 0) quando precisa dela, e o próprio Ollama o tira depois de 10 min sem uso.

A pasta `dados/` fica dentro do clone: um clone novo precisa dos passos 6 e 7 de novo (o resto fica no Docker).

No fim deve aparecer **Ambiente pronto**. Na 1ª vez leva de 20 a 60 min, conforme a internet.

Opções do script:

| Opção | Efeito |
|---|---|
| `-SoConferir` | Só confere; não constrói, não baixa (liga os serviços parados só para conferir) |
| `-SemTempoReal` | Não constrói nem sobe o WhisperLiveKit (economiza ~22 GB); arquivo e tradução continuam |
| `-SemSeparadorVoz` | Não constrói nem sobe o separador de voz (economiza ~3 GB). Ponha `"SepararVoz": "Nunca"` no `appsettings.json`, senão filmes 5.1/7.1 falham |
| `-SemDublagem` | Não constrói a imagem da voz da dublagem nem baixa os pesos do OmniVoice (~5,7 GB, huggingface.co) e o `gemma3:12b` que encurta a tradução (~8 GB). Só o comando `dublar` (4.10) precisa deles; o `servicos` mostra o dublador como não instalado |
| `-SemAvaliador` | Não constrói a imagem do medidor da dublagem nem baixa os pesos do UTMOS (411 MB, github.com). Sem ele, toda dublagem sai com `.revisar` no nome, não avaliada (4.10, item 8) |
| `-ComAnaliseDeSentido` | Também baixa o `gemma3:12b` (análise de sentido, ~8 GB) |
| `-ComCorrecao` | Também baixa o `gemma3:12b` da correção de palavras ouvidas errado (~8 GB; o mesmo da análise) e confere os serviços com ela. A correção vem desligada desde 2026-11-24; para usá-la, ligue `CorrigirTranscricao` e `ConfirmarHomofonoComModelo` no `appsettings.json` (seção 6) ou passe `--corrigir` ao `arquivo` |
| `-ModeloTranscricao`, `-ModeloFrases`, `-ModeloFrasesTempoReal`, `-ModeloPalavras`, `-ModeloAnalise`, `-ModeloCorrecao` | Usa outros modelos (ponha os mesmos no `appsettings.json` do seu app) |
| `-SemDicionario` | Não baixa o Wiktionary (~600 MB, kaikki.org) nem as listas de frequência (~1,3 MB) e não gera `dados/dicionario/dicionario.db` (~60 MB, ~40 s); só informa. Sem ele, os homófonos não rodam e a correção fica sem as palavras parecidas. Sem a opção, o script também gera de novo o dicionário de versão anterior. Ver 4.6 |
| `-SemHomofonos` | Não gera `dados/modelos/bert` (~1 GB: os BERT do huggingface.co convertidos para ONNX num contêiner `python:3.12-slim` por `scripts/exportar-bert.py`; ~1,3 GB de download e ~2,5 min na 1ª vez; não precisa de Python no Windows); só informa. Sem eles, nem os homófonos nem a correção pelo modelo rodam (5.5) |

4. Rode os testes (não precisam dos serviços):
   ```powershell
   dotnet test
   ```

Os serviços sobem sozinhos com o Docker Desktop (`restart: unless-stopped`). Para parar ou subir à mão:
`docker compose stop` / `docker compose up -d`.

**Conversor de timbre (opcional, desligado por padrão):** `ConverterTimbre` (seção 6) aproxima a voz de cada personagem
do timbre do ator pelo conversor do OpenVoice V2 (MIT; 131 MB de pesos; pico de 475 MiB de VRAM, cabe com o `dublador`).
O script não o instala. Para ligar, copie para o volume do `dublador` uma pasta `openvoice` com `src/` (o pacote
`openvoice` do repositório myshell-ai/OpenVoice) e `ckpt/` (`config.json` e `checkpoint.pth` do conversor V2,
myshell-ai/OpenVoiceV2 no huggingface.co) e recrie o contêiner (`docker compose up -d dublador`), que lê
`DUBLADOR_OPENVOICE=/root/.cache/huggingface/openvoice`. Sem a pasta, `POST /timbre` responde 501 e o resto funciona.

**Modelos treinados aqui (vêm no repositório):** o adaptador de voz v22 (`modelos/emocao-v22`, 41 MB, usado pela
curva do ator e pela emoção da dublagem, ligadas por padrão) o script copia para o volume do `dublador` (pasta `emocao/v22`)
quando não está lá; nada a treinar. O v17 (`modelos/emocao-v17`), padrão até 2026-12-15, fica guardado para voltar. A imagem do
`dublador` construída antes de 2026-12-15 ignora o nível da fala do ator: o script a constrói de novo; à mão, `docker compose build dublador`.
Os pesos, a data, o SHA-256 e como foi treinado estão no `README.md` da pasta.

**Estimador de acústica (vem na imagem):** a imagem do `dublador` traz os pesos do estimador de acústica v1
(`docker/dublador/acustica`, 4,9 MB, treinado aqui por `scripts/treino/acustica`; roda na CPU), que o `POST /acustica`
usa para achar quem fala por telefone ou computador. Imagem construída antes de 2026-11-30 não o tem: o script a
constrói de novo; à mão, `docker compose build dublador` e `docker compose up -d dublador`.

**A pasta `dados\` (fora do Git):** guarda o que a lib e os treinos usam e não vai para o repositório. O script
`.\scripts\checar-espaco.ps1` (só leitura) mostra o espaço livre, o tamanho de cada pasta e o que o Docker pode liberar.

| Pasta | O que guarda |
|---|---|
| `videos` | os vídeos originais (títulos DUAL e mídias de teste) |
| `dicionario` | `dicionario.db` (seção 4.6), os dumps do Wiktionary e as listas de frequência que o geram |
| `modelos` | `bert` (homófonos, gerado pelo script), `acustica` e `backup` (cópias dos pesos treinados aqui) |
| `conjuntos` | conjuntos de medida (`coraa`, `fleurs`, `ami`) e `referencias` (os trechos de teste de 10 min e suas medidas) |
| `treinos` | um treino por pasta, `<motor>/<versão>`: `omnivoice/` (adaptador da voz: `base-v1-v4` com os recortes de 9 títulos, `v5-v6`, `v7` (41 títulos), `v8` … `v15`), `moss/` (MOSS-TTS, `v1-curva-ator`, `v2-so-curva`), `gemma3/` (LoRA da intenção, `v1-ironia-mistral`), `deteccao/` (`risada`, `pergunta`), `acustica`; índice em `dados/treinos/LEIAME.md` |
| `llama.cpp` | ferramentas do llama.cpp (b13084, CPU): `bin` (`llama-quantize`) e `fonte-b13084` (`convert_hf_to_gguf.py`), para gerar GGUF de pesos treinados aqui e importar no Ollama |
| `dublagens` | `versoes` (uma pasta por versão dublada nas rodadas de escuta) e `cache` (vozes já geradas) |
| `testes` | testes à parte (`asd`, `calibracao-avaliador`, páginas de `escuta-emocao`) |
| `gravacoes` | gravações da voz do usuário (`scripts/gravar-frases.ps1`); nunca viram referência de voz |

O serviço `sincronia` do compose (porta 8004, LatentSync 1.5: redesenha a boca para seguir a voz dublada) foi um
experimento não adotado; fica no perfil `experimento`, que o `docker compose up -d` não sobe, e não faz parte da lib nem
do script. Detalhes, números e como montar de novo em `docs/modelos.md`, "Sincronia labial".

## 4. Usar pelo console (Cli)

Todos os comandos: `dotnet run --project src/Transcritor.Cli -- <comando> [opções]`. Abaixo, `transcritor` abrevia
isso. A configuração do Cli fica em `src/Transcritor.Cli/appsettings.json`.

### 4.1 Conferir os serviços
```powershell
dotnet run --project src/Transcritor.Cli -- servicos
```
Mostra `[ OK ]` ou `[FALHA]` com o motivo para ffmpeg, Speaches, separador de voz (só com `SepararVoz` diferente de
`Nunca`), Ollama (e modelos) e WhisperLiveKit. O WhisperLiveKit
parado aparece como `[ OK ] WhisperLiveKit: parado; liga sozinho quando uma sessão de tempo real abrir` (seção 8).
Speaches e separador parados são ligados para a conferência (a lib liga cada um quando vai usá-lo) e parados
de novo quando o comando termina. O Ollama, compartilhado, precisa estar no ar (`docker start ollama`).
Para tirar os modelos da GPU (ex.: antes de um jogo ou de outro programa pesado), veja a seção 4.9.

### 4.2 Transcrever (e traduzir) um arquivo
```powershell
dotnet run --project src/Transcritor.Cli -- arquivo C:\videos\aula.mp4 --saida Ambos
```
- Grava `C:\videos\aula.mp4.transcricao.json` e guarda no cache (repetir responde em ~0,1 s, sem chamar serviços).
- Mostra idioma, duração, quantidade de frases e palavras, e as 5 primeiras frases com tradução.
- Sem `--idioma`, a lib confere a detecção do Whisper entre português e inglês em 3 amostras de 30 s espalhadas pelo
  arquivo (`ConferirIdioma` e `AmostrasConferirIdioma`, seção 6) e fica com a maioria; a marca de idioma da faixa no
  contêiner conta como mais um voto. Com sotaque, a detecção sozinha às vezes erra e devolve a fala já traduzida; num
  filme, o começo sem fala (logo, música) saía "nn" e a lib parava (12 de 19 faixas DUAL testadas; agora 0).
- `--idioma pt` força o idioma (pula a detecção e a conferência); `--json saida.json` grava uma cópia (só com um
  arquivo); `--modelo` troca o Whisper.
- **Faixa que começa depois do vídeo** (alguns filmes DUAL: 1 a 19 s): o início que falta conta como silêncio, e os tempos das
  falas são os do vídeo. Até 2026-12-15 as falas saíam adiantadas nesses arquivos: apague o resultado deles do cache (seção 7) e transcreva de novo.
- **Filme dublado** (mais de uma faixa de áudio): com `--idioma en` (ou `pt`), a lib transcreve a faixa marcada com esse
  idioma; sem `--idioma`, a primeira faixa (nos DUAL que temos, a dublagem em português: para transcrever o original,
  use `--idioma en`).
- O áudio é transcrito em pedaços de 30 s cortados no silêncio (`SegundosPorPedaco`, seção 6). No arquivo inteiro de
  uma vez, o Whisper entrava em loop e pulava falas depois de música: num filme de 2 h o erro foi de 55% para 15,5%
  (`docs/modelos.md`). Pedaço que ainda sai em loop (uma repetição real, "peraí, peraí", esticada até o fim do pedaço)
  é transcrito de novo com temperatura maior, como no Whisper original; nesse caso o texto pode variar um pouco de uma
  execução para outra (o cache guarda o primeiro).
- **Filme com som 5.1 ou 7.1:** a lib transcreve só o canal central, onde fica o diálogo, sem a música e os efeitos dos
  outros canais (`UsarCanalCentral`, seção 6), e ainda separa a voz do que sobrou de música e efeitos no serviço
  `separador` (Demucs; `SepararVoz`, seção 6; progresso `SeparandoVoz`). Com a voz separada, os trechos com voz e sem
  nenhuma palavra (gritos, falas curtas) são transcritos de novo, sozinhos (`PreencherLacunas`). No filme de 2 h o erro
  foi de 15,5% para 11,1% com o canal central, ~10,7% com a separação e 9,5% com a 2ª passada (nomes certos: 81% → 91%);
  a separação soma ~15 min e a 2ª passada ~11 min por 2 h de filme. Estéreo e mono não mudam.
- **Mídia com legenda embutida no idioma falado** (SRT, ASS, WebVTT; a forçada não conta): a lib confere a transcrição
  contra ela. Cada fala da legenda sem palavra na transcrição (fala fora do canal central, como a de uma TV ou de
  alguém fora de quadro, ou curta no meio de barulho) é transcrita de novo na faixa inteira misturada; se o Whisper
  ouvir o que a legenda diz, ficam as palavras dele, senão entra o texto da legenda, com o tempo tirado da voz e sem
  `confianca` (`UsarLegenda`, seção 6). Onde a legenda termina uma sentença (ponto, interrogação, exclamação) e o
  Whisper não pontuou a mesma palavra (ou pôs vírgula), a pontuação da legenda entra, e a fala corrida vira frases. As
  palavras são alinhadas com as da legenda e, entre duas que casam, o que o Whisper ouviu diferente vira o que a legenda
  diz (até 3 palavras; o tempo é o do Whisper e `ouvida` guarda o que ele ouviu): "problem" → "No problem", "instal" →
  "install"; palavra que só o Whisper tem sai se a confiança dele for abaixo de 0,3 ("You" antes de "Well,"), e várias
  viram menos só se soarem parecido com a legenda ("want to" → "wanna") ou se a legenda tiver um nome com maiúscula que
  o Whisper não escreveu em lugar nenhum ("Let me take." → "Mitig," no Derry; a palavra seguinte fica com a minúscula
  da legenda, "Mitig, what were…"). Frases que o Whisper inventa na música
  ("Transcription by CastingWords", "Thanks for watching") saem quando a legenda por perto não as diz. Sai também a vírgula que só o
  Whisper pôs entre palavras seguidas da legenda ("The root, he was smoking" → "The root he was smoking") e a frase de 3 a
  6 palavras que a legenda não tem, se for pouco confiável ou cópia malfeita da vizinha ("Like stringy bees." antes de
  "Just like stringing beads."). A palavra que a
  legenda acrescenta não entra de novo se o Whisper acabou de dizê-la ("So So what"), a não ser que a dele esteja
  solta, mais de 1,5 s antes da fala: aí sai a dele e fica a da legenda, no tempo certo ("Hey," 3 s adiantado). Legenda de imagem (PGS, VobSub)
  não é lida.
- **Nomes e termos do assunto** (pessoas, lugares, siglas, jargão): ponha um por linha (ou separados por vírgula) em
  `C:\videos\aula.mp4.vocabulario.txt`, ao lado da mídia, ou passe `--vocabulario termos.txt` para todos os arquivos
  da execução (os dois somam; linhas com `#` são comentário). A lista vai ao Whisper como dica. No FLEURS, com ~15
  termos por grupo de 10 frases, os termos escritos certo foram de 86% para 97% em português e de 81% para 95% em
  inglês, e o WER caiu de 4,3% para 3,1% e de 8,0% para 4,1% (`docs/modelos.md`). Só ajuda o termo que está na lista;
  até 800 caracteres (o resto fica de fora). Mudar a lista gera resultado novo no cache.
- Vários arquivos de uma vez (`arquivo aula1.mp4 aula2.mp4 aula3.mp4`) processam em lote: cada etapa roda para todos
  antes da seguinte (transcreve todos, depois traduz todos), e cada modelo carrega uma vez por lote em vez de uma vez
  por arquivo. O JSON de cada um fica ao lado da mídia; o progresso mostra `[2/3]`. Se parar no meio, rodar de novo
  continua de onde parou (cada etapa vai para o cache assim que termina). Medido com 10 gravações curtas: ~91 s em
  lote contra ~486 s um por vez (cada arquivo recarrega o Whisper e o modelo da tradução); ver `docs/modelos.md`.
- `--sentido` também gera os blocos (expressões) e o "o que quis dizer" de cada frase. É lento (~10–13 s por frase)
  e precisa do `gemma3:12b` (`preparar-ambiente.ps1 -ComAnaliseDeSentido`). O tempo real ocioso é parado sozinho antes
  de cada etapa (seção 8).
- Os homófonos pelo BERT ("cela" → "sela") rodam sempre que o dicionário e os modelos BERT existem (5.5).
- `--corrigir` liga a correção de palavras ouvidas errado pelo `gemma3:12b` antes de traduzir (`CorrigirTranscricao`
  e `ConfirmarHomofonoComModelo`, seção 6; precisa de `preparar-ambiente.ps1 -ComCorrecao`). Vem desligada desde
  2026-11-24: nas 49 frases gravadas pelo usuário levou o WER de 6,3% a 5,5%, mas no FLEURS, no CORAA e no AMI não
  mudou o WER e custou de 9 a 33 s por frase (ver `docs/modelos.md`). Só frases com alguma palavra de confiança abaixo
  de 0,95 vão ao modelo, e cada troca proposta é conferida pelo BERT e no áudio (a frase é transcrita de novo). A
  palavra trocada guarda a original em `ouvida` no JSON.

Tempo de referência (RTX 3060): 6 min de áudio em inglês → ~8 min com a tradução 12b (7 min só da tradução), antes de
a correção ser ligada por padrão (ela soma ~100 s por 17 min de audiolivro);
~16 min com `--sentido`. Só na 1ª vez; depois vem do cache.

Os exemplos de código da seção 5 estão também em `tests/Transcritor.Tests/ExemplosDoManualTests.cs`, que precisa
compilar: se a API mudar, o build quebra até o manual ser atualizado.

### 4.3 Traduzir uma frase ou uma palavra
```powershell
dotnet run --project src/Transcritor.Cli -- traduzir "O banco fecha às quatro." --de pt --para en --antes "Preciso pagar umas contas."
```
```powershell
dotnet run --project src/Transcritor.Cli -- palavra banco --frase "O banco foi pintado de azul." --de pt --para en --traducao-frase "The bench was painted blue."
```
`--antes`/`--depois` dão contexto (podem repetir). Na palavra, `--traducao-frase` (o campo `traducao` do JSON) é a
melhor pista do sentido; sem ela a lib traduz a frase antes.

### 4.4 Tempo real: microfone e som do sistema
1. Teste a captura sozinha (sem o WhisperLiveKit) e veja o nível do áudio:
   ```powershell
   dotnet run --project src/Transcritor.Cli -- captura --fonte Microfone --segundos 5
   ```
   Os segundos contam a partir do aviso "Gravando: pode falar" (o dispositivo leva um instante para abrir;
   falar antes corta o começo). Pico abaixo de ~10%: aproxime-se do microfone ou suba o volume de gravação no Windows.
   Com `--ate-enter`, grava até você apertar Enter (no máximo `--segundos`); `--wav arquivo.wav` salva o áudio.
2. Microfone:
   ```powershell
   dotnet run --project src/Transcritor.Cli -- microfone --saida Ambos --idioma pt --contexto "Dona Chica, Luis Barcellos"
   ```
3. Som do sistema (toque um vídeo):
   ```powershell
   dotnet run --project src/Transcritor.Cli -- sistema --saida Ambos
   ```
4. Ctrl+C encerra; os últimos trechos ainda são confirmados e traduzidos.

O que aparece:
- antes de começar a ouvir, se for preciso: `Ligando o reconhecimento em tempo real (contêiner whisperlivekit).` (o
  WhisperLiveKit estava parado; ~33 s até a primeira palavra) ou `Esperando a vez na GPU: …` (um arquivo está no meio de
  uma etapa; seção 8);
- linha cinza `… texto`: provisório (ainda pode mudar);
- `CONF #n [idioma] (início–fim) texto`: trecho confirmado, ~3 s depois da fala;
- `TRAD #n → tradução`: a tradução do mesmo trecho `#n`, ~1–2 s depois.

Dicas de qualidade (medidas em [pesquisa-asr.md](pesquisa-asr.md)):
- **Use `--idioma pt`** para fala em português; a detecção automática puxa para o inglês no começo.
- **Use `--contexto`** com nomes e termos esperados. A lib põe maiúscula e ponto final, porque o Whisper imita o estilo
  do contexto (sem pontuação ele deixa de pontuar).
- Música cantada, risadas e várias vozes juntas são difíceis para qualquer modelo.

### 4.5 Testar o tempo real sem falar
```powershell
dotnet run --project src/Transcritor.Cli -- simular C:\videos\aula.mp4 --saida Ambos --idioma pt
```
Toca o arquivo para o WhisperLiveKit no ritmo real (`--velocidade 2` = dobro). Serve para comparar configurações no
mesmo áudio.

### 4.6 Dicionário inglês ↔ português
Dicionário local gerado do Wiktionary (extração do kaikki.org, licença CC BY-SA 4.0 / GFDL), com a posição de cada
palavra em listas de frequência ([FrequencyWords](https://github.com/hermitdave/FrequencyWords), contagens de
legendas do OpenSubtitles 2018, CC BY-SA 4.0), que dizem quais palavras são raras. Não usa GPU nem serviços. A pasta
`dados/` não vai para o Git.

1. O `.\scripts\preparar-ambiente.ps1` já faz isto (sem `-SemDicionario`). À mão: baixe os dois dumps (~600 MB) e
   as duas listas (~0,6 MB cada) e gere o SQLite:
   ```powershell
   New-Item -ItemType Directory -Force dados
   ```
   ```powershell
   curl.exe -L -o dados\dicionario\kaikki-en.jsonl.gz https://kaikki.org/dictionary/English/kaikki.org-dictionary-English.jsonl.gz
   ```
   ```powershell
   curl.exe -L -o dados\dicionario\kaikki-pt.jsonl.gz https://kaikki.org/dictionary/Portuguese/kaikki.org-dictionary-Portuguese.jsonl.gz
   ```
   ```powershell
   curl.exe -L -o dados\dicionario\en_50k.txt https://raw.githubusercontent.com/hermitdave/FrequencyWords/master/content/2018/en/en_50k.txt
   ```
   ```powershell
   curl.exe -L -o dados\dicionario\pt_br_50k.txt https://raw.githubusercontent.com/hermitdave/FrequencyWords/master/content/2018/pt_br/pt_br_50k.txt
   ```
   ```powershell
   dotnet run --project src/Transcritor.Cli -- dicionario importar
   ```
   `--ingles`, `--portugues`, `--frequencia-ingles`, `--frequencia-portugues` e `--banco` trocam os caminhos
   (padrões: `dados\dicionario\kaikki-en.jsonl.gz`, `dados\dicionario\kaikki-pt.jsonl.gz`, `dados\dicionario\en_50k.txt`, `dados\dicionario\pt_br_50k.txt` e
   `dados\dicionario\dicionario.db`). Sem as listas de frequência a importação funciona, avisa e a dica de palavras raras
   (abaixo) não pode ser ligada. A importação também guarda os homófonos que o Wiktionary lista ("cela" ↔ "sela",
   "bare" ↔ "bear"), usados pela correção (seção 5.5); dicionário gerado antes de 2026-11-23 não tem essa lista e
   continua funcionando sem ela; para ter, rode o `dicionario importar` de novo (~40 s).
2. Consulte:
   ```powershell
   dotnet run --project src/Transcritor.Cli -- dicionario procurar gave --de en --para pt
   ```
   Mostra cada sentido com a classe e o sentido em inglês, por exemplo `give (de give) · verbo: dar [transfer the
   possession of something to someone else]`. Aceita expressões (`"give up"`, `"call it a day"`). Maiúsculas e
   pontuação em volta são ignoradas. No inglês, sem verbete para o possessivo, procura sem o `'s` ("nation's").
3. Palavras de som parecido (para corrigir o que o reconhecimento de fala ouviu errado):
   ```powershell
   dotnet run --project src/Transcritor.Cli -- dicionario parecidas weather --idioma en
   ```
   Lista palavras do dicionário (e flexões) com chave de pronúncia igual ou a uma letra de distância, ordenadas pela
   soma das distâncias de pronúncia e de escrita e, no empate, pelas mais comuns. `--maximo` muda quantas aparecem
   (padrão 10). Pronúncia: Double Metaphone no inglês (biblioteca Phonix, Apache 2.0) e Metaphone pt-BR no português
   (biblioteca MetaphonePtBr, MIT).
4. Homófonos (palavras que soam igual, segundo o Wiktionary):
   ```powershell
   dotnet run --project src/Transcritor.Cli -- dicionario homofonos cela --idioma pt
   ```
   Mostra `sela`. Dicionário gerado antes de 2026-11-23 não tem a lista: o comando avisa e sai com código 4.

Dicionário gerado por uma versão anterior da lib é recusado com a mensagem de gerar de novo: rode
`transcritor dicionario importar` (os dumps baixados continuam valendo). A lib, ao achar um dicionário de outra
versão pela opção `CaminhoDicionario`, segue sem ele; o `preparar-ambiente.ps1` avisa nesse caso.

O que tem e quanto custa: [modelos.md](modelos.md#dicionário-local-wiktionary).

Com o dicionário gerado, a tradução de palavra (comando `palavra` e `TraduzirPalavraAsync`) passa a usá-lo, pela
opção `CaminhoDicionario` (seção 6), que no Cli já aponta para `dados/dicionario/dicionario.db`. O dicionário só entra quando a
palavra faz parte de uma expressão dele ("gave" em "gave up", "running" em "running out of"): o modelo recebe os
sentidos da expressão como opções numeradas, marcando os que aparecem na tradução da frase (a passada em
`--traducao-frase` ou, sem ela, a que a lib fez), e escolhe um. Palavra fora de expressão vai só com a frase e a
tradução dela: as opções da palavra sozinha faziam o modelo escolher sentidos raros de palavras comuns.

Experimental, desligado por padrão: com as listas de frequência e a opção `LimiarPalavraRara` (seção 6) ligada, a
tradução das frases do arquivo (comando `arquivo` e `TraduzirFrasesAsync`) também usa o dicionário: as palavras da
frase fora das N mais frequentes vão com as traduções do dicionário nas instruções do modelo ("porcupine":
porco-espinho, ouriço…). Nomes e contrações ficam de fora. A frase avulsa (comando `traduzir`, tempo real) não usa.
Medido com 10.000 num audiolivro: acerta vocabulário raro, mas às vezes muda outra parte da frase ("peach tree" →
"macieira"); ver [modelos.md](modelos.md#dicionário-na-tradução-de-frases-experimental-desligado-por-padrão).

### 4.7 Medir a tradução de palavra
```powershell
dotnet run --project src/Transcritor.Cli -- avaliar-palavras docs/avaliacao/palavras-ambiguas.json
```
Traduz cada caso do arquivo (palavra, frase, tradução da frase, idiomas e respostas aceitas), sem cache, e mostra
acertos e tempo. `--sem-dicionario` desliga o dicionário; `--sem-traducao-frase` não passa a tradução da frase.
Uma resposta conta como certa se contém uma das `aceitas`.
Há três conjuntos: `palavras-ambiguas.json` (32 casos, em que as regras do dicionário foram ajustadas),
`palavras-validacao.json` (78 casos, que sugeriram a regra atual mas não serviram para decidi-la) e
`palavras-teste.json` (82 casos, onde a regra atual foi decidida). Para conferir uma mudança, rode os três e não ajuste
nada olhando os erros de um conjunto que você vai usar para decidir.

### 4.8 Medir o reconhecimento da sua fala
1. Grave as frases de `docs/avaliacao/frases-para-gravar.json` pelo microfone: mostra cada frase, Enter começa,
   fale no seu ritmo e aperte Enter de novo quando terminar (não há tempo fixo). Salva em `dados/gravacoes/<id>.wav`,
   fora do Git. Frases já gravadas são puladas; `-Regravar` refaz todas e `-Somente en31,en32` grava só estas.
   São 49 frases: as 20 primeiras (en01–en12, pt01–pt08) e, desde 2026-11-22, mais 29 em grupos: inglês e
   português curtos ou cheios de palavras do outro idioma (onde a detecção de idioma erra), palavras de som parecido
   (correção), palavras raras (dica do dicionário) e quatro falas mais longas (en31, en32, pt16, pt17). Só as gravadas
   entram na medição. A pasta começa vazia: as gravações usadas nas medições de `docs/modelos.md` foram apagadas em
   2026-12-14.
   ```powershell
   .\scripts\gravar-frases.ps1
   ```
   Até 2026-11-22 o script gravava por um tempo fixo (0,45 s por palavra + 3 s) e cortava as frases longas: a en31
   foi cortada assim (regrave com `-Somente en31,en32`).
2. Meça:
   ```powershell
   dotnet run --project src/Transcritor.Cli -- avaliar-fala
   ```
   Transcreve cada gravação no idioma da frase, alinha com o texto certo e mostra cada troca, falta e sobra de
   palavra, com a confiança da palavra ouvida e em que posição a palavra certa aparece entre as 15 parecidas do
   dicionário (`dicionario parecidas`). No fim: WER (taxa de erro por palavra), quantas palavras erradas ficaram abaixo
   de `--limite-confianca` (padrão 0,5) e quantas certas também ficaram (alarmes falsos). `--frases`, `--pasta` e
   `--banco` trocam os caminhos. Esta medida não passa pela correção pelo modelo, mesmo com ela ligada (ver o passo 3);
   os homófonos, sim.
   - O Whisper escreve números como dígitos ("sete" → "7"), o que conta como troca: evite números nas frases.
   - Se você leu a frase diferente (repetiu palavra, trocou o tempo verbal), ponha o que disse de fato no campo
     opcional `falado` da frase no JSON: a medida compara com ele, e o `texto` continua sendo o que o script mostra.
     Erro de pronúncia (a palavra certa, dita de um jeito que soa como outra) fica no `texto`: é o que se quer medir.
3. Meça a correção de palavras ouvidas errado (`ModeloCorrecao`, com o dicionário):
   ```powershell
   dotnet run --project src/Transcritor.Cli -- avaliar-fala --corrigir
   ```
   Mostra cada troca feita (marcando as que pioraram a frase) e, no fim, o WER antes e depois e o tempo por frase.
   O "antes" é a transcrição crua, sem homófonos, para cada troca contar uma vez.
   Usa o mesmo caminho do arquivo (correção pelo texto + conferência no áudio). Para comparar variações, use as
   variáveis de ambiente, ex.: `$env:TRANSCRITOR_Transcritor__Arquivo__ConferirCorrecaoNoAudio = "false"`.
4. Meça a escolha de homófonos num texto (sem áudio):
   ```powershell
   dotnet run --project src/Transcritor.Cli -- avaliar-homofonos frases.txt --idioma pt
   ```
   Uma frase por linha (UTF-8). Cada uma passa só pela escolha de homófonos (sem a correção pelo modelo, todas as
   palavras com confiança 1) e o comando lista cada troca e o total. Num texto já escrito certo, toda troca é
   indevida; num com a grafia errada de propósito, mostra quais ele conserta. `--com-modelo` liga
   `ConfirmarHomofonoComModelo` (seção 6); sem ela, o comando mede só o BERT, mesmo com a opção ligada no
   `appsettings.json`.

### 4.9 Liberar a GPU
```powershell
dotnet run --project src/Transcritor.Cli -- liberar-gpu
```
Tira da GPU todos os modelos carregados no Ollama e o Whisper do Speaches, e para o WhisperLiveKit (ele carrega o
modelo ao subir e só solta a memória parado; sessões de tempo real abertas são encerradas). Mostra a memória da GPU
antes e depois (pelo `nvidia-smi`, contando outros programas). O tempo real liga sozinho na próxima sessão.
- `--manter-tempo-real` deixa o WhisperLiveKit de pé (só descarrega Ollama e Speaches).
- `--conteiner` troca o nome do contêiner do WhisperLiveKit (padrão `whisperlivekit`).
- Os serviços não precisam de nada para voltar: o Ollama e o Speaches carregam o modelo de novo na próxima chamada.

### 4.11 Legenda (.srt)
```powershell
dotnet run --project src/Transcritor.Cli -- legenda C:\videos\curso.mp4.transcricao.json
dotnet run --project src/Transcritor.Cli -- legenda C:\videos\curso.mp4.transcricao.json --traducao
```
- Grava `curso.mp4.en.srt` (o texto falado) ou, com `--traducao`, `curso.mp4.pt.srt`; `--saida` escolhe outro caminho.
- Formato SRT com milissegundos (`00:01:18,579 --> 00:01:21,207`): até 2 linhas de 42 caracteres, de 0,833 s a 7 s na
  tela e 0,083 s entre uma legenda e a seguinte; fica 0,3 s depois de a fala acabar e pelo menos o tempo de ler (20
  caracteres por segundo), como a legenda profissional. A legenda do texto falado segue o tempo daquela faixa de áudio:
  num filme dublado, escolha no player a faixa do idioma da legenda. A frase longa é cortada pelo tempo das palavras (de preferência depois
  de pontuação); a tradução, que não tem tempo por palavra, é cortada nos mesmos tempos.
- O JSON já tem tudo o que a legenda precisa: início e fim de cada frase e de cada palavra, em segundos com 3 casas
  (milissegundos). O começo vem da 1ª palavra corrigida (ver 5.1), também em JSON gravado antes disso. Malcolm E01
  contra a legenda profissional em inglês: começo da legenda com mediana de +0,00 s (antes −0,16 s), erro típico 0,11 s
  (antes 0,19 s), 46% a menos de 0,1 s.

### 4.10 Dublar
```powershell
dotnet run --project src/Transcritor.Cli -- dublar C:\videos\curso.mp4 --para pt
```
- Grava `C:\videos\curso.dublado.pt.mp4` (mkv continua mkv; áudio vira m4a): o vídeo copiado, a faixa dublada como
  padrão ("Português (dublado)") e as faixas originais depois. Ao lado, `curso.dublado.pt.mp4.dublagem.json` com cada
  fala: texto original e falado, início e fim na trilha, aceleração, atraso, se foi encurtada, alongada, cortada ou revisada,
  e `curso.dublado.pt.mp4.avaliacao.json` com as notas da avaliação (item 8). **Só a dublagem liberada pela avaliação
  fica nesse nome**; a que não passou vai para `curso.dublado.pt.revisar.mp4` (e o comando sai com código 3).
- Usa o JSON da lib ao lado da mídia (`curso.mp4.transcricao.json`) ou `--json`; sem ele, transcreve e traduz antes
  (4.2; `--idioma` e `--vocabulario` valem para isso).
- `--para en` dubla português → inglês, do mesmo jeito.
- Como funciona (detalhes em [dublagem.md](dublagem.md)):
  1. **Revisão da tradução**, sem modelo: frase repetida inventada pelo reconhecimento (igual à anterior, colada nela
     e com menos de 0,35 s, como o "Okay. Okay." do 1º minuto do curso, que tem um "okay" só) sai; tradução em loop (a mesma frase repetida), muito curta ou longa (em frase curta, mais que o dobro de
     palavras + 4: o "I" de uma música virou 13 palavras), resposta do modelo no lugar da tradução ("Please provide the
     text you would like me to translate"; se traduzir de novo não resolver, a fala fica sem dublagem), ou que
     copiou a frase seguinte. A que copiou a seguinte vira uma fala só com as duas; as outras são traduzidas de novo,
     sem as vizinhas. Depois, para português, o `gemma3:12b` passa cada cena (falas seguidas, até 12, cortadas em pausa
     de 4 s) para o jeito falado da dublagem, mexendo o mínimo ("Olá, Dewey." → "Oi, Dewey.", "Como está a escola?" →
     "E a escola?", "nós vamos" → "a gente vai"); a fala que ficar fora de 0,65× a 1,35× do tamanho, ganhar muleta,
     número novo, nota entre parênteses ou perder termo técnico fica como estava (`Coloquial`). Com a intenção ligada
     (`AnalisarIntencao`, desligada por padrão; precisa do `gemma3-intencao`, seção 4.13), antes disso o
     `gemma3-intencao` lê a intenção de cada fala em inglês com 15 s de conversa em volta e sai da GPU; nas cenas com
     fala não literal (ironia, sarcasmo, deboche, provocação acima do `CorteIntencao`), vai um 2º pedido do jeito falado
     com a intenção dessas falas, que pode mexer mais nelas para o tom chegar ao português; dele só valem as falas não
     literais, e só se o juiz do sentido aceitar (as literais ficam como no pedido de sempre). Medido em 48 cenas do
     Malcolm: 34 de 55 falas irônicas mudaram, nenhuma literal; mas na leitura cega o usuário achou a ironia mais clara
     **sem** a intenção em 9 de 10 falas (a reescrita mudava o sentido), por isso fica desligada (`docs/modelos.md`). O
     relatório traz `intencao` e `chanceNaoLiteral` de cada fala. Com `RevisarNaturalidade` (ligada por
     padrão, só português), o `gemma3:12b` ainda compara o jeito falado com a tradução, nas duas ordens, e a tradução volta
     quando ganha com folga ("Mitig, que era aquelas coisas?" → "Mitig, o que eram aquelas coisas?"); depois reescreve cada
     fala mexendo o mínimo ("Nós os dois, então." → "Nós dois, então."), e a reescrita só entra se não passar do tamanho do
     original ou da tradução (o maior), passar nas mesmas regras, ganhar da atual na comparação, mantiver o sentido e não
     perder uma ideia ("Um por um." → "Por um." é recusada). A mesma trava vale para a fala encurtada: se a curta deixa de
     dizer uma ação, coisa ou quantidade ("desmembrar"), a lib pede outra dizendo o que faltou, e sem nenhuma boa fica a completa. Cada
     troca e cada recusa fica no `ajustes.json` (`naturais`: `inicio`, `de`, `para`, `decisao`).
  2. **Voz** (serviço `dublador`, OmniVoice com o fine-tune pt-BR). **Filme 5.1/7.1 (vários personagens):** as falas
     são separadas por quem fala pela impressão da voz (ECAPA, no canal central; o gênero de cada personagem, e se é
     criança, vem do modelo de idade e gênero da audeering, também no serviço `dublador`) e cada personagem ganha uma voz criada
     pelo modelo com o gênero dele (homem, mulher ou criança, pela média das falas de 1 s ou mais; sem o modelo de
     idade e gênero, pelo quartil de baixo do tom, que não detecta criança), a mesma em todas as falas dele, no tom do ator (`TomDoOriginal`: o nível de tom da
     instrução sobe ou desce até a amostra ficar a 1 semitom do tom mediano das falas originais dele) (fala de
     menos de 1 s vai para o personagem de voz mais parecida; para o do gênero que o modelo der, se ele estiver claro e
     a voz estiver em dúvida entre os dois). Um grupo só vira dois (homem e mulher) quando o modelo separa as falas
     longas e as vozes dos dois lados também diferem: o modelo erra a mesma pessoa (no Malcolm deu mulher a 7 falas
     dele) e, sozinho, trocava a voz no meio de um monólogo. Com legenda embutida no idioma falado (`UsarLegenda`), a fala
     curta escrita na mesma legenda que uma longa, sem travessão de diálogo, fica com o personagem da longa ("I'm
     happy," junto de "I'm successful,"); sem longa, as curtas da mesma legenda ficam juntas ("Trauma averted. Thank
     you."). Com os personagens, o gênero da tradução concorda: a forma dos dois gêneros ("tê-lo(a)", "Ele/Ela") vira a
     de quem ouve (o personagem da fala vizinha de outro personagem) e "obrigado" e o adjetivo depois de "tô", "estou", "sou" ou "fiquei" ("Tô curiosa.") viram o de quem fala. O relatório traz o personagem de cada fala (`falante`). Um grupo pequeno (menos de 5% das falas) só vai para um
     personagem maior se for parecido (semelhança 0,15) e da mesma cena (a menos de 60 s de uma fala dele); longe dela
     precisa de 0,25, senão fica com voz própria (no Malcolm a entrevistadora do início ia para a filha, 9 min depois). No AMI (400 trechos, 11 pessoas) saíram 11 grupos, 99,5% das
     falas na pessoa certa e o gênero certo nas 11; `--voz-por-personagem` força, `--uma-voz` desliga. A mesma pessoa
     gritando, cantando ou sussurrando pode virar outro personagem (no Malcolm, o Hal gritando; nenhuma medida do áudio
     separa isso de pessoas diferentes): `--mesmo-personagem 5:48=0:07` (pode repetir) diz que a fala que toca em 5:48 é
     do personagem da fala de 0:07, que fica com a voz dele; o tempo pode cair dentro da fala ou a até 2 s dela (se cair
     numa fala que já é desse personagem, vale a mais perto de outro; num canto mantido, `ManterCanto`, é ignorado).
     Quem fala por tela, computador ou telefone (no Malcolm, o homem da videochamada) é achado sozinho: o serviço
     estima na mistura original de cada fala (1 s ou mais) os cortes de grave e de agudo; o personagem com a maioria das
     falas cortadas (grave acima de 150 Hz ou agudo abaixo de 9 kHz, pelo menos 2 falas) leva em todas as falas um filtro
     feito dos cortes medianos dele, no lugar da equalização por personagem (`TimbrePorPersonagem`), e o `ajustes.json`
     traz os cortes (`aparelho`). Sem o estimador no serviço, nenhuma fala leva esse filtro. **Estéreo (curso,
     aula):** uma voz criada pelo modelo, sem clonar
     ninguém ("male" para português, sem sotaque na instrução desde 2026-11-29; "male, american accent" para inglês;
     `--instrucao-voz` troca, ex.: `"female"`): uma fala de amostra é gerada uma vez pela instrução e clonada em todas, para a
     voz ser a mesma do começo ao fim (`Voz = Instrucao` gera cada fala só pela instrução, mas aí a voz pode mudar de uma
     fala para outra, como o usuário ouviu). Clonar o narrador em inglês deixou sotaque americano no português, por isso
     não é o padrão. `--voz-original` clona um trecho de 4 a 10 s do próprio áudio, `--voz trecho.wav` (e
     `--texto-voz`) clona outro, e `--voz-por-frase` clona cada fala do próprio trecho original (filmes com vários
     falantes, sem saber quem fala).
  3. **Frases longas em partes**: toda frase é cortada primeiro onde a boca para (item 4); a parte que ainda passa de
     6 s é dublada em partes de ~3 s, cortadas nas vírgulas e pausas do original, cada uma começando onde a parte começa no original (a tradução é cortada na pontuação correspondente ou, sem ela, pelo `gemma3:12b` nos mesmos pontos;
     se ele mudar alguma palavra, ou der a uma parte texto demais ou de menos para o tempo de boca dela, a lib reparte
     a tradução entre as partes na proporção do tempo de cada uma). Sem isso a voz segue o próprio ritmo e, no 1º
     minuto do curso, a 1ª frase (10 s) terminou 1,4 s antes do original. Frase de mais de 6 s cuja tradução saiu com
     menos de 40% do tamanho do original (o reconhecimento juntou várias falas sem pontuação e o tradutor só traduziu
     o começo) é cortada nas maiores pausas e traduzida pedaço por pedaço, e cada pedaço pode ser de um personagem.
  4. **Encaixe no tempo**: o começo de cada fala é onde a voz abre no áudio original (subida da energia perto da 1ª
     palavra), mais 0,05 s, como na dublagem profissional (a legenda usa outro começo, o da 1ª palavra, porque
     legenda entra um pouco antes da fala); onde a boca para no meio da frase (pausa de 0,3 s ou mais na energia do áudio original), a fala é
     dividida ali e cada parte entra no seu tempo (pausa de menos de 1 s no meio da oração, sem pontuação antes, só
     divide se a fala inteira passar de 6 s, e aí sem silêncio entre as partes: cada parte gerada sozinha termina com
     entonação de fim de frase e soava como palavra comida) (a tradução é cortada na pontuação que corresponde à do
     original, se houver uma perto do mesmo ponto da frase; senão o `gemma3:12b` a corta nas mesmas palavras, e a
     palavra de ligação que ficar no fim de uma parte, como "pra" ou "de", passa para o começo da seguinte); a frase de
     mais de 6 s sem pontuação nem pausa é cortada entre palavras, em pedaços de ~3 s. A voz gerada perde o silêncio das pontas e começa junto com a
     boca; a pausa que ela faz no meio da fala (depois de ponto ou vírgula) fica com no máximo 0,15 s (`PausaMaxima`),
     porque dentro de uma parte a boca não para; áudio vazio ou quase mudo do gerador (acontece em texto curto com voz clonada) é pedido de
     novo, até 6 vezes, depois até 3 vezes com a voz do personagem criada direto pela instrução dele (sem clonar), e não
     vai para o cache; a fala tenta terminar junto com a boca também (a última palavra), ficando até 10% mais lenta ou 1,15×
     mais rápida. O ritmo muda no ffmpeg (`atempo`, sem mudar o tom), não no modelo de voz: pedir a duração ao
     OmniVoice errava mais palavras. O que se encaixa é a parte da voz que se ouve: o começo e o fim quase mudos da voz
     gerada (ataque e cauda) ficam para fora, e a fala pode passar 0,1 s do fim da original (`FolgaFim`). Os parâmetros
     vêm da dublagem brasileira profissional do Malcolm, medida contra a voz original: ela termina 0,09 s depois e
     dura 1,03 vez a original. Se não couber nem a 1,3× no tempo da boca mais até 0,4 s
     depois (se a fala seguinte ainda não começou), a tradução é reescrita mais curta pelo `gemma3:12b` (entre 1,15× e
     1,3× ela fica inteira, acelerada: tirar palavras soa como fala comida; e a curta com menos de 60% do tamanho pedido
     é recusada) (sem perder números, nomes e termos técnicos e sem abreviar palavras, senão fica a completa), e
     entre a completa e a curta fica a que precisa mudar menos o ritmo para durar o tempo da boca; se
     ainda não couber, acelera até 1,3× para terminar com a boca e, por último, termina por cima da fala seguinte, se ela é
     de outra pessoa e sobra até 0,6 s (a seguinte não atrasa por isso), ou é cortada no fim. Voz de até 0,5 s não é
     acelerada quando há silêncio depois. Se a voz não preencher
     a fala nem 10% mais lenta e a boca tiver pausa no meio (hesitação: "Do... them want to come?"), a pausa da boca entra
     na pausa que a própria voz faz no mesmo ponto da fala, se a tradução tem pontuação no meio ("Mas, ei, | tudo em
     mim mudou."; sem ela, uma respiração do ator virava silêncio no meio da frase), com no máximo o tamanho da pausa; sem ela, a voz começa no
     trecho de boca que cobre melhor, em vez de cair inteira na pausa. No sentido contrário,
     se a fala terminaria antes de a boca fechar mesmo 10% mais lenta, o `gemma3:12b` reescreve a tradução mais longa
     (mesmo sentido, sem informação nova, sem repetir nem abreviar e sem muleta como "né", "viu", "realmente", "sim", "eu sei" ou "de fato", que soava
     estranho; o pedido traz exemplos de como alongar sem elas, como "Será que eles querem vir?"; mira 95% do tempo da
     boca, no máximo o dobro do tamanho; o mesmo verbo em outro tempo, "pode" → "poderá", não conta como palavra perdida;
     a versão recusada é pedida de novo com uma palavra nova a menos, até 2 vezes) e
     fica a versão que muda menos o ritmo (`Alongar`). Toda fala cuja voz acaba antes da boca entra no `ajustes.json`
     (`adaptacoes`: `inicio`, `fim`, `texto`, `razao` voz ÷ boca, `decisao` — alongada, todas as longas recusadas, voltou
     à completa, cabe no ritmo lento, uma palavra só... —, `tentativas` com o motivo de cada recusa e `razaoAlongada`).
     Toda fala que a lib tentou encurtar também entra (desde 2026-12-10): `razao` é o excesso (tempo ou sílabas por
     segundo, o maior), `decisao` encurtada, todas as curtas recusadas ou voltou à completa, `tentativas` com cada curta e
     "aceita", "regras" ou "sentido mudou", `razaoAlongada` a curta ÷ tempo e `gatilho` por que a fala foi mandada
     encurtar (`motivo` "velocidade" ou "sílabas", `duracao` natural, `tempo` disponível, `aceleracao` e
     `silabasPorSegundo` da completa).
     A versão curta também é
     recusada se trouxer muleta nova ("Posso te retornar depois, sabia?") ou se for só um pedaço da tradução sem uma
     palavra de conteúdo da ponta ("Ela quebrou." de "Ela quebrou meu celular.", "Evitada." de "Crise evitada."), ou se
     tirar a negação ou trocar a pessoa ("Quero ir." de "Eu não quero ir.", "Sei que não direi isso." de "Você sabe que eu
     não vou dizer isso."; é trava, a naturalidade não compensa; nas 80 curtas do Derry e do Superman recusa 5: a ruim
     marcada e 4 reescritas que estavam boas); aí o modelo tenta de novo, sabendo o que foi
     recusado e sem etiqueta no fim ("sabia?", "né?"). Sem personagens, a forma dos dois gêneros
     ("tê-lo(a)", "bem-vindo/a") fica com a masculina. Uma fala nunca entra mais de 0,5 s na seguinte, então o atraso
     não se acumula (a tentativa anterior, fora da lib, chegou a 25 s de atraso). `--sem-encurtar` pula a reescrita.
     Na fala de até 7 palavras em português, a lib tira primeiro só o pronome que o verbo já diz ("Eu não tô bravo." → "Não
     tô bravo.") e troca "onde está o" por "cadê o"; o modelo só reescreve quando não há isso a tirar.
  5. **Fundo**: em faixa com canal central (filmes 5.1/7.1) a voz original sai pelo separador (Demucs) e ficam a
     música e os efeitos; em estéreo e mono (curso, aula) sai só a dublagem (`Fundo = Filmes`). Num curso o fundo
     separado é quase só resto da voz original: mesmo limpo, o usuário ouviu "o inglês no fundo", que sumiu sem o
     fundo. `--com-fundo` separa também em estéreo; `--sem-fundo` nunca separa. Com o fundo, ele cai 20 dB nas
     palavras do original onde é quase só resto da voz (mais de 30 dB abaixo dela; onde há música, ela fica;
     `ReduzirFundoNasPalavras`), o resto da voz abaixo de −50 dBFS dentro das falas vira silêncio (`PisoFundo`; o ambiente da cena fica), ele abaixa
     ~2 dB enquanto a dublagem fala, como na dublagem profissional (`AbaixarFundoNaFala`), e fora das falas volta o som
     original inteiro: gritos, risadas e canto sem tradução (`ManterSomSemFala`); a frase cantada pela legenda (♪) nem é
     dublada (`ManterCanto`), nem o murmúrio sem palavra, como "Hm?" (`ManterMurmurio`). A voz dublada vai para o volume da
     voz original (a mistura menos o fundo, nas palavras) mais 4 dB, para ficar acima do fundo perto do original
     (`VolumeDaVozOriginal`, `VolumeVozAcimaDaOriginal`; sem isso, no Malcolm, ela ficava 30 dB acima do fundo, contra 15
     no original; no volume exato da original o usuário ouviu que ela perdeu a emoção), e numa sala curta (reverberação
     de 0,35 s, 16 dB abaixo da voz; `SalaNaVoz`, `ReverberacaoSala`, `NivelSala`): a voz gerada é seca e caía 5 a 6 dB mais rápido que a original depois
     de cada fala.
  6. **Entonação, intensidade e timbre**: com `SeguirTom` (desligado por padrão: o usuário ouviu a voz "mudando para
     agudo e grave"), o tom de cada fala dublada é deslocado pelo filtro `rubberband` do ffmpeg para ter 60% do tom da
     fala original em relação ao normal do personagem, até ±4 semitons. O volume de cada fala segue 40% da diferença da original para a mediana (grito mais
     alto, fala baixa mais baixa, como na dublagem profissional; `ProporcaoIntensidade`), em até ±9 dB
     (`SeguirIntensidade`); o relatório traz o ajuste (`ganho`, em dB). Nos filmes, a voz dublada é equalizada pelo
     espectro da voz original (a mistura menos o fundo separado, sem outra passada do separador), até 3 kHz e ±6 dB por
     banda (`IgualarTimbre`): a voz gerada tinha grave de mais e presença de menos. Com `TimbrePorPersonagem` (desligado até a
     escuta), cada personagem com 5 s de fala ou mais ganha antes disso a própria equalização, até ±9 dB por banda, pela
     voz original dele: na v27 a Kelly dublada tinha 10 a 12 dB a menos de grave que a atriz e o Hal 5 dB a menos de agudo.
  7. **Emoção** (ligada por padrão desde 2026-12-02; adaptador v22 desde 2026-12-15, antes o v17; `--sem-emocao` ou `Emocao: false` desliga): antes de gerar as vozes, o `gemma3:12b`
     etiqueta cada fala com uma emoção (neutral, happy, sad, angry, scared, surprised) e uma entrega (normal, shouting,
     whisper) pela tradução, por 3 falas vizinhas de cada lado e pelo volume e tom da fala original em relação ao normal
     do personagem; grito só fica se a original estiver ≥ 1,5 dB acima do normal ou ≥ 4 semitons mais aguda, sussurro só
     se estiver ≥ 4 dB abaixo (o modelo marcava sussurro pelas palavras). A etiqueta vai no fim da instrução da fala
     (`portuguese accent, angry, shouting`) e o serviço `dublador` liga, só nessas falas, um adaptador do OmniVoice
     treinado com a dublagem brasileira de filmes e séries (`scripts/treino/emocao`, ver [dublagem.md](dublagem.md));
     as neutras saem iguais a sem a opção. O relatório traz a etiqueta (`emocao`). O adaptador (v22) vem no repositório
     (`modelos/emocao-v22`) e o script de preparo o põe no serviço. **Curva do ator** (`CurvaAtor`, ligada por padrão
     desde 2026-12-10): em cada fala clonada, a lib mede no canal central da original o tom (acima do normal do
     personagem) e o volume (relativo à média da fala) a cada 40 ms e as pausas do ator, leva cada pausa para o limite
     de palavra da tradução com a mesma fração de letras já faladas, e manda isso ao `dublador` (campo `curva`), com o nível da fala
     inteira em relação ao normal do personagem (`NivelAtor`, desde 2026-12-15); o v22
     foi treinado para seguir essa curva (ritmo, pausas, ênfase e falas calmas ou fortes), e com ela o adaptador liga em toda fala clonada.
     Sem o adaptador instalado no serviço
     (`DUBLADOR_LORA`), as etiquetas saem da instrução (fica só o `whisper`, que o OmniVoice já entende) e a opção só
     gasta tempo (~4 min a mais em 10 min de mídia, para o `gemma3:12b` etiquetar). `--sem-emocao` desliga e `--emocao` liga
     quando a configuração desliga. Com a emoção e o fundo separado (`ManterSomSemFala`), a risada do ator fora das falas
     vira risada na voz dublada do personagem da fala mais perto: os sons de voz curtos (0,25 a 2 s) fora das falas e do
     canto, a até 1,5 s de uma fala dublada, passam por um detector de risada treinado aqui (CNN de ~60 mil parâmetros,
     em C# na CPU, pesos em `Recursos/risada.bin`; `scripts/treino/risada`); a risada achada sai do fundo e o serviço gera
     `[laughter]` com o adaptador, na duração ativa da risada do ator, em 8 sementes, e fica a mais parecida com a dele
     (duração, número de "ha" e parte com tom); no nível que ela tinha em relação às falas; sem geração, fica a do ator.
     O `ajustes.json` lista cada uma (`risadas`: `inicio`, `fim`, `falante`, `probabilidade`, `original`, `escolhida`,
     `semente`, `ganho`). Desde 2026-12-03 o detector é o v4 e o v5 juntos: o som só é risada quando os dois dão 0,7 ou
     mais (docs/treino.md, seção 4b); `exportar.py` grava as redes e o limiar em `risada.bin`.
  8. **Avaliação automática** (`Avaliacao`, ligada), só com ferramentas locais e sem mandar áudio para fora: depois de
     gravar, a lib separa a voz do ator da música e usa a trilha só com a voz dublada, recorta cada fala nas duas (com
     0,15 s antes e depois) e mede no próprio áudio: naturalidade (UTMOS, serviço `avaliador`), faixa de tom, faixa de
     intensidade e pausas da dublada e do ator; gênero e timbre da voz (modelos do `dublador`); o que a voz diz (Whisper,
     no Speaches) contra o texto; e se o texto dublado tem o sentido do original (`gemma3:12b`, só texto; a frase dividida em partes é
     conferida inteira). Daí saem
     notas de 0 a 10 em naturalidade, entonação e intensidade (comparadas com o ator, com folga para a diferença entre
     os idiomas), ritmo e pausas, ausência de monotonia, fidelidade e qualidade geral, mais os problemas achados e se há
     problema grave (sentido trocado, voz que não diz o texto, palavra com a sílaba forte trocada — o Whisper ouve na voz
     dublada uma palavra do texto com outro acento, como "delegácia" —, voz de mulher em fala de homem ou o contrário, timbre que
     muda no meio do personagem (só em fala de 1,8 s ou mais: abaixo disso a medida reprova a voz do próprio ator), fala cortada ou acelerada 1,4× ou mais, voz que fala palavras da frase da amostra de
     referência que não estão no texto, última palavra do texto que não se ouve no fim, palavra a mais antes da fala). A grafia de um mesmo som ("Kwai" e
     "Quai"), o título todo em maiúsculas, a interjeição escrita de outro jeito, o número em algarismo, a palavra que não foi traduzida e o
     começo da fala vizinha não contam como erro da voz, e a fala com
     outra pessoa por cima fica sem timbre e gênero medidos. **Emoção e ênfase ficam sem nota**: variação
     de tom e de volume não é emoção, e nenhum modelo de emoção foi validado para a dublagem. **Liberação pelos defeitos medidos**
     (escolha do usuário depois da calibração, 2026-11-29: o UTMOS não acompanhou o ouvido dele): nenhuma fala com
     problema grave, a fidelidade conferida em todas e nenhuma fala sem medida. As notas, inclusive a naturalidade do
     UTMOS, ficam no `.avaliacao.json` só como informação. Sem a emoção avaliada, a situação é `"aprovadaAcustica"`
     ("liberada pelos defeitos medidos"), nunca `"aprovada"`: a mídia vai para o nome pedido, e o app que toca deve
     avisar que naturalidade e emoção não foram conferidas (5.7). **Reprovada:** cada fala com problema grave ganha uma correção
     (outra semente da voz e, se o sentido não bate numa fala encurtada ou alongada, a tradução completa sem adaptar), a
     mídia é dublada de novo (as falas que não mudaram vêm do cache) e reavaliada; as correções das falas que já
     passaram ficam. A fala que segue reprovada ganha outra semente a cada tentativa (no Derry 10 min, graves 11 → 8 → 6
     de 137, sem nenhuma aprovada virar reprovada; 75,5 min nas 3 tentativas). No
     máximo 3 tentativas (`--tentativas` 1 a 3), parando antes se a refeita não avançou (nem menos falas graves, nem nota
     geral 0,1 acima da melhor, nem alguma fala melhor que a melhor versão dela; na v22 do Malcolm a nota ficou em 8,71 /
     8,73 / 8,72). Com
     `SementesPorFala` acima de 1, a semente vencedora de cada fala fica no cache e as refeitas não geram nem medem as
     outras de novo. Nenhuma liberada: a de menos falas graves vai para
     `.revisar` e o `.avaliacao.json` diz `"situacao": "precisaRevisao"` e o motivo. Medidor fora do ar ou
     `--sem-avaliacao`: a dublagem também vai para `.revisar` (`"naoAvaliada"`): nada é liberado sem avaliação. Sem a
     transcrição (Speaches) no ar, a fidelidade fica sem conferir e a dublagem também não é liberada. As tentativas
     ficam numa pasta temporária ao lado da saída, apagada no fim, e nunca no nome final. **Confiabilidade:** liberada
     quer dizer "nenhum defeito medido", não "soa natural"; a calibração com a escuta está (ver [modelos.md](modelos.md),
     "Avaliação automática da dublagem"); o UTMOS foi treinado com notas de voz sintética em inglês.
- Cada serviço sai da GPU antes do próximo entrar (Ollama → separador → dublador → Ollama → dublador → separador → avaliador → dublador → Speaches → Ollama). As vozes ficam em
  cache: rodar de novo depois de mudar só o encaixe não gera tudo outra vez.
- No fim mostra quantas falas foram aceleradas, encurtadas, alongadas, cortadas e revisadas, o atraso médio e máximo e
  a avaliação (situação, notas médias, nota geral de cada tentativa e o motivo, se não aprovada por completo).
- Números medidos (tempo, qualidade, VRAM) em [modelos.md](modelos.md#dublagem).

### 4.12 Avaliar uma dublagem gravada
```powershell
dotnet run --project src/Transcritor.Cli -- avaliar-dublagem C:\videos\filme.mkv C:\videos\filme.dublado.pt.mkv
```
- Mede uma dublagem já gravada como no item 8 de 4.10, sem dublar de novo e sem mudar o nome do arquivo, e mostra
  as falas reprovadas (tempo, notas de naturalidade, fidelidade e geral, problemas) e as médias. Grava
  `<dublada>.avaliacao.json`. Serve para calibrar o critério com uma escuta sua de uma versão antiga.
- Lê as falas de `<dublada>.dublagem.json` (`--relatorio` troca) e o idioma falado do JSON da lib ao lado da original
  (`--json` troca).
- `--voz <wav>`: WAV só com a voz dublada, no tempo da mídia. Sem ele, a voz é separada da faixa dublada pelo separador.
- Sai com 0 se liberada (aprovada, ou liberada pelos defeitos medidos) e 3 se não.

### 4.13 Intenção de cada frase (ironia, sarcasmo...)
```powershell
dotnet run --project src/Transcritor.Cli -- intencao C:\videos\serie.S01E01.mkv.transcricao.json
```
- Pergunta ao `ModeloIntencao` do Ollama (`gemma3-intencao`, seção 5.8) a intenção de cada frase com 15 s de conversa
  antes e depois, mostra as não literais e grava `serie.S01E01.mkv.intencao.json` (`--saida` escolhe outro caminho):
  por frase, `tipo` (Literal, Ironia, Sarcasmo, Deboche, Provocacao ou Indeterminado), `chanceNaoLiteral`, `confianca`
  e as seis `chances`. Roda mesmo com `AnalisarIntencao` desligada e tira o modelo da GPU no fim.
- Precisa do `gemma3-intencao` no Ollama (`scripts/treino/gemma3/README.md`, "Levar ao Ollama") e de uma transcrição em
  inglês (o modelo foi treinado em falas de série em inglês).
- Medido nos 4 primeiros episódios do Malcolm (2.174 frases, 2026-12-09): ~0,97 s por frase, ~8 min por episódio de
  20 min, 7,3 GB na GPU; nas 40 falas marcadas pelo usuário, AUC 0,93 (o mesmo do script de medida).

## 5. Usar a lib no seu projeto

Ainda não há pacote NuGet: referencie os projetos.

1. Adicione as referências (ajuste o caminho):
   ```xml
   <ItemGroup>
     <ProjectReference Include="..\transcritor-lib\src\Transcritor.Arquivo\Transcritor.Arquivo.csproj" />
     <ProjectReference Include="..\transcritor-lib\src\Transcritor.Traducao\Transcritor.Traducao.csproj" />
     <ProjectReference Include="..\transcritor-lib\src\Transcritor.TempoReal\Transcritor.TempoReal.csproj" />
     <!-- Opcional: dublagem (seção 5.7): -->
     <ProjectReference Include="..\transcritor-lib\src\Transcritor.Dublagem\Transcritor.Dublagem.csproj" />
     <!-- Opcional: dicionário inglês ↔ português local (seção 5.4): -->
     <ProjectReference Include="..\transcritor-lib\src\Transcritor.Dicionario\Transcritor.Dicionario.csproj" />
     <!-- Só no Windows (microfone/som do sistema); seu projeto precisa de net10.0-windows: -->
     <ProjectReference Include="..\transcritor-lib\src\Transcritor.Captura\Transcritor.Captura.csproj" />
   </ItemGroup>
   ```
2. Registre no DI e ligue a configuração (seções iguais às do `appsettings.json` do Cli):
   ```csharp
   services.AddTranscritorArquivo();
   services.AddTranscritorTraducao();
   services.AddTranscritorTempoReal();
   services.AddTranscritorCaptura(); // Windows
   services.AddTranscritorDublagem(); // opcional (5.7)
   services.Configure<OpcoesArquivo>(config.GetSection("Transcritor:Arquivo"));
   services.Configure<OpcoesTraducao>(config.GetSection("Transcritor:Traducao"));
   services.Configure<OpcoesTempoReal>(config.GetSection("Transcritor:TempoReal"));
   services.Configure<OpcoesConteineres>(config.GetSection("Transcritor:Conteineres"));
   services.Configure<OpcoesDublagem>(config.GetSection("Transcritor:Dublagem"));
   ```
   Ou direto no código: `services.AddTranscritorTraducao(o => o.OllamaUrl = new Uri("http://outra-maquina:11434"));`
3. Descarte o `ServiceProvider` ao fechar o programa (`using`/`DisposeAsync`): os contêineres que ele ligou e ninguém
   mais está usando são desligados na hora, em vez de ficarem no ar (o desligamento por tempo ocioso morre com o
   programa).

**Contêineres sob demanda.** Speaches e separador de voz ficam parados até a lib precisar deles (o Ollama é compartilhado com outros programas da máquina (projeto compose `ollama`, `docker/ollama/docker-compose.yml`, desde 2026-12-03): fica sempre no ar, sem modelo na GPU quando ninguém usa, e a lib só o chama: `ConteinerOllama` vazio). O
`GerenciadorConteineres` (singleton, `Transcritor.Core.Processos`, registrado pelo `AddTranscritorArquivo` e pelo
`AddTranscritorTraducao`) liga o contêiner na primeira chamada ao serviço, espera ele responder e o desliga depois de
5 min sem uso (`OpcoesConteineres.DesligarAposOcioso`, seção 6). A 1ª chamada depois de parado paga a subida (seção 8).
Vários programas da máquina podem usar o mesmo contêiner: cada um deixa marcas de uso em
`%LOCALAPPDATA%\Transcritor\conteineres`, e nenhum desliga o que outro está usando ou usou dentro do tempo ocioso.
A lib só desliga o que ela ligou (desde 2026-12-11): quem liga deixa `<contêiner>.ligado` nessa pasta e quem desliga o
apaga; contêiner que já estava no ar quando a lib chegou fica no ar depois. Se
o serviço roda fora do docker ou é compartilhado (o Ollama, por padrão), deixe o nome do contêiner vazio
(`OpcoesTraducao.ConteinerOllama = ""`) ou desligue tudo com `OpcoesConteineres.Gerenciar = false`. Para um HttpClient
seu falar com um desses serviços pelo mesmo controle, use `ConteinerSobDemanda` como handler
(`.AddHttpMessageHandler(sp => new ConteinerSobDemanda(sp.GetRequiredService<GerenciadorConteineres>(), "ollama", "api/version"))`).

### 5.1 Arquivo
```csharp
var transcritor = sp.GetRequiredService<ITranscritorArquivo>();
var progresso = new Progress<ProgressoProcessamento>(p => Console.WriteLine($"{p.Etapa} {p.Percentual:F0}%"));
ResultadoTranscricao r = await transcritor.ProcessarAsync(@"C:\videos\aula.mp4", Saida.Ambos, progresso, ct);
foreach (var frase in r.Frases)
    Console.WriteLine($"[{frase.Inicio:F1}] {frase.Texto} → {frase.Traducao}");

// Vários arquivos: uma etapa por vez para todos; um resultado por arquivo, na mesma ordem.
IReadOnlyList<ResultadoTranscricao> lote = await transcritor.ProcessarLoteAsync(
    [@"C:\videos\aula1.mp4", @"C:\videos\aula2.mp4"], Saida.Ambos, progresso, ct);

// Nomes e termos do assunto como dica ao Whisper: o vocabulário daquele vídeo, ao lado da mídia...
await File.WriteAllTextAsync(OpcoesArquivo.CaminhoVocabularioAoLado(@"C:\videos\aula.mp4"), "Dona Chica\nLuis Barcellos\nNAudio", ct);
// ...e/ou um vocabulário para todos os arquivos, no registro:
services.AddTranscritorArquivo(o => o.Vocabulario = "Speaches, WhisperLiveKit");
```
O JSON (contrato estável; ler com `JsonTranscricao.LerAsync`):
```json
{
  "versao": 2,
  "arquivo": { "hash": "sha256…", "duracao": 373.15, "idioma": "en", "faixa": 0 },
  "frases": [
    { "inicio": 7.16, "fim": 13.36,
      "texto": "You will rejoice to hear that no disaster has accompanied…",
      "traducao": "A senhora certamente ficará feliz ao saber que…",
      "palavras": [ { "texto": "You", "inicio": 7.16, "fim": 7.64, "confianca": 0.998 } ],
      "sentido": "O autor quer tranquilizar a destinatária…",
      "blocos": [ { "palavraInicial": 19, "palavraFinal": 22, "texto": "with such evil forebodings.",
                    "traducao": "com tamanhas premonições negativas", "tipo": "colocacao",
                    "nota": "'forebodings' = pressentimentos" } ] }
  ]
}
```
- `IConversorMidia` ganhou `ConverterParaWavAsync(caminho, wav, faixa, aoAvancar, ct)` (faixa de áudio, 0 = a primeira) e
  `InfoMidia.IdiomasFaixas` ("pt", "en", outro código ou vazio, por faixa). Um conversor seu que não implementa a
  sobrecarga só aceita a faixa 0.
- `IMotorTranscricao` ganhou `TranscreverAsync(wav, idioma, contexto, temperatura, ct)`, usada para refazer um pedaço
  em loop. Um motor seu que não implementa só aceita temperatura 0, e a lib fica com o resultado em loop.
- Em lote, `ProgressoProcessamento.Arquivo` e `TotalArquivos` dizem de qual arquivo é cada aviso de progresso.
- `EtapaProcessamento.AguardandoGpu`: outro processamento de arquivo está com a vez na GPU, ou uma sessão de tempo real
  pediu a vez (seção 8); `ProgressoProcessamento.Detalhe` diz quem ("transcritor-lib (arquivo), processo 56892
  (transcritor), desde …" ou "uma sessão de tempo real, que tem prioridade").
- `InfoMidia.LayoutsFaixas` traz o layout de canais de cada faixa ("5.1", "stereo"…); `CanaisAudio.TemCanalCentral`
  diz se o layout tem canal central. `IConversorMidia` ganhou `ConverterParaWavAsync(caminho, wav, faixa, taxa, …)`
  (o separador trabalha em 44,1 kHz); um conversor seu que não implementa só aceita 16 kHz.
- `ISeparadorVoz` (`Transcritor.Arquivo.Separacao`) separa a voz; o padrão é `SeparadorDemucs` (serviço `separador`).
  Registre outro antes de `AddTranscritorArquivo` para trocar. `EtapaProcessamento.SeparandoVoz` traz o percentual.
- `SegmentoBruto.SemFala`: chance de o trecho ser silêncio segundo o motor (`no_speech_prob`); usada na 2ª passada. Um
  motor seu que não informa (nulo) não tem lacuna preenchida.
- `IExecutorProcesso`, `ExecutorProcesso` e `ResultadoProcesso` ficam em `Transcritor.Core.Processos` (antes,
  `Transcritor.Arquivo.Processos`), junto com `ConteinerDocker`; a vez na GPU é `Transcritor.Core.Gpu.VezGpu`.
  `ProcessarLoteAsync` tem implementação padrão no `ITranscritorArquivo` (um arquivo por vez), então quem implementa a
  interface não precisa escrever o lote.
- `versao` é a versão do formato (`JsonTranscricao.VersaoFormato`, hoje 2; `ResultadoTranscricao.Versao`): sobe quando
  entra campo novo, para o app que lê o JSON saber o que pode existir. JSON gravado antes dela não tem `versao` (nulo).
- `arquivo.faixa` é a faixa de áudio transcrita (0 = a primeira faixa de áudio, como o `0:a:N` do ffmpeg;
  `InfoArquivo.Faixa`). Num filme com faixa original e dublada, diz a qual faixa as frases pertencem. Não aparece em
  JSON gravado antes deste campo (nem em resultado tirado do cache gravado antes dele).
- Frase = sentença completa (não corta em "Mrs." nem no meio da sentença); `traducao` só quando a saída pede.
  Palavra comum do inglês com maiúscula no meio, sem pontuação antes, começa outra frase ("…doing good" | "Is that really
  how you feel?"): é o Whisper juntando a fala de duas pessoas. Título entre aspas ou colchetes e legenda toda em
  maiúsculas não são cortados.
  Uma pausa de 1,5 s fecha a frase, a não ser que ela ainda não tenha acabado: com a próxima palavra em minúscula, ou
  a anterior uma palavra de ligação ("I", "and", "just", "the"…; "eu", "e", "mas"…) sem pontuação final, pausas de até
  4 s não fecham ("I" [1,6 s] "never had much faith…" sai numa frase só). Só em transcrição pontuada. Nos Malcolm
  E01–E04, 27 das 46 frases cortadas no meio pela pausa ficaram inteiras, sem nenhuma junção errada; a maior frase
  juntada tem 21,7 s (a dublagem divide de novo nas pausas da boca acima de `DividirFrasesAcima`). A regra muda a
  versão da montagem (`m9`): o cache de antes não vale e o arquivo é transcrito de novo.
- Tempos em segundos com 3 casas (milissegundos). O começo da frase não é o que o Whisper dá à 1ª palavra: ele a estica
  para trás sobre o silêncio antes dela. Se a 1ª palavra dura mais que 0,05 s + 0,05 s por letra, o começo é o fim
  dela menos isso. Contra a legenda profissional em inglês do Malcolm (4 episódios), o começo ficou a menos de 0,1 s
  dela em 46–56% das frases (antes 20–30%), com erro típico de 0,09–0,11 s (antes 0,18–0,26 s).
- `TempoFala.InicioPalavra(palavra)` (`Transcritor.Core.Modelos`) dá o começo corrigido de uma palavra que abre frase.
- `LegendaSrt.Montar(resultado, traducao)` (`Transcritor.Core.Legendas`) monta as legendas (`ItemLegenda`: número,
  início, fim, linhas) e `LegendaSrt.Srt(itens)` escreve o texto do .srt (seção 4.11). `LegendaSrt.Ler(texto)` lê um
  .srt e `LegendaSrt.TextoFalado(item)` dá só o que é falado nele (sem "[door slams]", música e nome de quem fala).
- `InfoMidia.Legendas` lista as faixas de legenda (`FaixaLegenda`: índice, idioma, título, se é forçada, se é texto).
  `IConversorMidia` ganhou `ExtrairLegendaAsync(caminho, legenda, srt, ct)` e `ConverterMisturaAsync(caminho, wav,
  faixa, ct)` (a faixa inteira em mono, mesmo com canal central); um conversor seu que não implementa não extrai
  legenda (a transcrição fica como antes).
  Título de capítulo ("Chapter Three", "Capítulo 2", "Part IV") vira uma frase sozinha, mesmo com pausa entre a
  palavra e o número ou sem ponto depois do número.
- Palavra que o Whisper devolve em dois pedaços, com o segundo colado e começando com sinal (" Super" + "-G.",
  " fazê" + "-lo", " 1" + ".400", " U" + ".S.", " d" + "'água", " 8" + "%"), vira uma palavra só em `palavras`
  ("Super-G.", com o tempo das duas e a menor confiança), e a frase não sai "Super -G." nem "1 .400".
- `sentido` e `blocos` só com `AnalisarSentido = true`; `palavraInicial/palavraFinal` são índices em `palavras`.
- `confianca` (0 a 1) é a probabilidade que o Whisper deu à palavra; baixa indica provável erro de reconhecimento.
  Não aparece quando o motor não informa, nem em JSON gravado antes deste campo existir (`Palavra.Confianca` nulo).
- `ouvida` só aparece na palavra que a correção trocou (pelo modelo ou pelos homófonos, seção 5.5): `texto` traz a corrigida
  e `ouvida` a que o Whisper escreveu (`{ "texto": "knight", "ouvida": "night", … }`). O `texto` da frase já vem corrigido.
- Formato detalhado: [etapa-2.md](etapa-2.md) (regra da saída) e [etapa-4.md](etapa-4.md) (blocos).
- Entre as etapas, o modelo de cada serviço sai da GPU antes de a próxima carregar o seu (`DescarregarModelosEntreEtapas`,
  seção 8). Um motor, tradutor, corretor ou analisador seu entra nisso se implementar `IDescarregavel`
  (`Task DescarregarAsync(CancellationToken)`, que não deve lançar exceção se o serviço não responder).

### 5.2 Tradução
```csharp
var tradutor = sp.GetRequiredService<ITradutor>();
string frase = await tradutor.TraduzirFraseAsync(
    new PedidoTraducaoFrase("O banco fecha às quatro.", "pt", "en", Anteriores: ["Preciso pagar contas."], Seguintes: []), ct);
string palavra = await tradutor.TraduzirPalavraAsync(
    new PedidoTraducaoPalavra("banco", Frase: "O banco foi pintado de azul.", Origem: "pt", Destino: "en", TraducaoDaFrase: "The bench was painted blue."), ct);
```
Termos com tradução fixa (glossário, seção 6) também podem ir no código:
```csharp
services.AddTranscritorTraducao(o =>
    o.Glossario.Add(new EntradaGlossario { Origem = "en", Termo = "Giant Peach", Traducao = "Pêssego Gigante" }));
```

### 5.3 Tempo real
```csharp
var tempoReal = sp.GetRequiredService<ITranscritorTempoReal>();
using var parar = new CancellationTokenSource(); // cancele para encerrar com calma
var sessao = new OpcoesSessaoTempoReal(Idioma: "pt", Contexto: "Dona Chica, Luis Barcellos");
await foreach (var e in tempoReal.IniciarAsync(Fonte.Microfone, Saida.Ambos, sessao, parar.Token))
{
    // Aguardando: ainda não começou a ouvir (vez na GPU ou WhisperLiveKit ligando); Texto diz o motivo.
    // Provisorio: texto que ainda pode mudar (Texto vazio = nada pendente).
    // Confirmado sem Traducao: trecho final. O MESMO Id chega de novo com Traducao preenchida.
}
```
- O `GerenciadorTempoReal` (singleton, registrado pelo `AddTranscritorTempoReal`) liga o WhisperLiveKit quando a sessão
  abre e ele está parado, e o desliga 5 min depois da última sessão (`DesligarAposOcioso`, seção 6). A sessão pega a
  vez na GPU com prioridade sobre o processamento de arquivo (seção 8). Enquanto espera, saem eventos
  `TipoEvento.Aguardando` e a captura ainda não começou; mostre o `Texto` ao usuário. Ao descartar o
  `ServiceProvider` (fim do programa), um desligamento pendente é feito na hora.
- `GerenciadorTempoReal.ConteinerNoArAsync` diz se o contêiner está no ar (false: parado, liga na próxima sessão).
- Com tradução registrada, a sessão também adianta o Ollama: (com `ConteinerOllama` preenchido) liga o contêiner enquanto
  espera a vez e o WhisperLiveKit sobe e, com `Saida.Ambos`, carrega o modelo das frases do tempo real (`ModeloFrasesTempoReal`) assim que pega a vez
  na GPU. Assim a primeira frase não paga a subida do Ollama. Um tradutor seu ganha isso implementando
  `IPreparavelTempoReal`; falha no preparo é ignorada (a tradução de verdade mostra o erro).
- Cancelar o token para a captura; a sessão termina sem exceção depois de confirmar e traduzir o que faltava.
- Outra fonte de áudio (PCM s16le 16 kHz mono): implemente `IFonteAudio` e use `IniciarAsync(fonte, …)`;
  para testes há `FonteAudioWav`.
- Limites: tempo por trecho (não por palavra), tradução só com as frases anteriores como contexto. Ver [etapa-3.md](etapa-3.md).

### 5.4 Dicionário
Não usa DI nem serviços: abra o arquivo gerado na seção 4.6. É só leitura e pode ser usado por várias threads.
```csharp
using var dicionario = DicionarioSqlite.Abrir(@"dados\dicionario\dicionario.db");
IReadOnlyList<Verbete> sentidos = dicionario.Procurar("gave", origem: "en", destino: "pt");
foreach (var v in sentidos)
    Console.WriteLine($"{v.Termo} ({v.Classe}): {v.Traducao} [{v.Sentido}]"); // give (verbo): dar [transfer the possession…]
```
- `Lema` vem preenchido quando o termo era uma flexão ("gave" → "give", "desisti" → "desistir").
- `Tipo`: `Traducao` (tradução direta, com o `Sentido` a que se refere) ou `Definicao` (palavra em português
  explicada em inglês, ex.: "pêssego" → "peach (fruit)"). As traduções vêm antes das definições.
- Arquivo ausente ou de outra versão: `FileNotFoundException`, com o comando para gerar.
- Para gerar pelo código: `ImportadorWiktionary.ImportarAsync(jsonlIngles, jsonlPortugues, caminhoBanco,
  new ListasFrequencia(@"dados\dicionario\en_50k.txt", @"dados\dicionario\pt_br_50k.txt"))`; sem o 4º argumento o banco fica sem frequência.
- Frequência: `dicionario.PosicaoFrequencia("nibbled", "en")` devolve a posição na lista (1 = a mais comum), a melhor
  entre a palavra e a forma base, ou nulo se não está na lista; `dicionario.TemFrequencia` diz se o banco tem as listas.
- Palavras de som parecido: `dicionario.ProcurarParecidas("weather", "en")` devolve `Parecida(Termo, DistanciaPronuncia,
  DistanciaEscrita, Sentidos)` — ex.: `feather`, `whether`, `water`…; a própria palavra não entra.
- Homófonos (soam igual, segundo o Wiktionary): `dicionario.Homofonos("cela", "pt")` devolve `["sela"]`;
  `dicionario.TemHomofonos` diz se o banco tem a lista (os gerados antes de 2026-11-23 não têm).

### 5.5 Correção da transcrição
O arquivo usa sozinho quando alguma parte está ligada: a correção pelo modelo (`CorrigirTranscricao`, desligada por
padrão desde 2026-11-24; precisa do `ModeloCorrecao` no Ollama e dos modelos BERT) e/ou os homófonos (`CorrigirHomofonos`, ligada, com o
dicionário e os modelos BERT). Para corrigir uma
frase avulsa (ex.: do tempo real):
```csharp
var corretor = sp.GetRequiredService<ICorretorTranscricao>();
IReadOnlyList<Correcao> trocas = await corretor.CorrigirAsync(
    new PedidoCorrecao("The night rode through the forest.".Split(' '), "en", Anteriores: [], Seguintes: []), ct);
foreach (var t in trocas)
    Console.WriteLine($"{t.Indice}: {t.Ouvida} → {t.Corrigida}"); // 1: night → knight
```
- O modelo devolve a frase corrigida, mas só valem trocas de uma palavra de 4+ letras, com confiança abaixo de
  `LimiteConfiancaCorrecao` (passe `Confiancas` no pedido), por outra de 4+ letras que soa parecido (chave de
  pronúncia igual ou a uma letra) e não é flexão dela ("take" → "taken"). Palavras acrescentadas, removidas ou de som
  diferente são ignoradas: a correção não reescreve a frase nem corrige gramática.
- No arquivo, cada troca que passa é conferida no áudio (`ConferirCorrecaoNoAudio`, ligada): a frase é transcrita de
  novo com a versão trocada como dica (`prompt` do Whisper), e a troca só vale se o Whisper devolver a palavra nova
  com confiança de pelo menos `LimiteConfiancaReouvir` (0,2). Quando o som não bate, o Whisper até copia a dica, mas
  com confiança perto de zero.
- `CorrigirAsync` sozinho não tem o áudio: para frase avulsa, ligue `ConfirmarCorrecaoComModelo`, uma 2ª chamada ao
  modelo que compara a frase com e sem a troca e só a aceita se a frase sem ela não fizer sentido.
- Medido nas 49 frases do usuário: 4 trocas certas e 0 erradas, com a conferência pelo BERT e no áudio; sem elas, o
  modelo sozinho troca palavras certas (ver `docs/modelos.md`). Ainda corrige poucas das palavras erradas.
- Com o dicionário (`CaminhoDicionario`), o modelo recebe as palavras parecidas de cada palavra como sugestão.
- Cada troca proposta pelo modelo também passa pelo BERT (`ConferirCorrecaoComBert`, ligada): só vale se ele der à
  palavra nova pelo menos `LimiteParecida` (0,5) contra a ouvida. Na fala do usuário, barrou a única troca errada
  ("leave" → "live") sem perder nenhuma certa. Por isso, com a opção ligada, **a correção pelo modelo só roda no idioma
  que tem o BERT** em `PastaModelosHomofonos` (gerado pelo `preparar-ambiente.ps1`); sem ele, a frase fica como foi
  ouvida e o Ollama nem é chamado. Para rodar sem o BERT, desligue `ConferirCorrecaoComBert` (mais trocas erradas).
- Homófonos (`CorrigirHomofonos`, ligada; precisa do dicionário com a lista de homófonos e dos modelos de
  `PastaModelosHomofonos`, senão não faz nada; roda mesmo com `CorrigirTranscricao = false`): depois da correção pelo
  modelo (se ligada), cada palavra que tem homófono no dicionário
  ("cela" ↔ "sela", "conserto" ↔ "concerto") passa por um BERT (modelo de lacuna, na CPU, sem Ollama nem GPU), que dá
  a probabilidade de cada grafia pelo sentido da frase. Troca só se outra grafia tiver pelo menos `LimiteHomofono`
  (0,99), mesmo que o reconhecimento estivesse seguro; palavra com maiúscula no meio da frase (nome) fica de fora. Se
  a mesma palavra aparece de novo na frase, a outra ocorrência vira lacuna na conta, para o BERT não copiá-la. A
  troca sai marcada (`Correcao.Homofono`) e, no arquivo, não é conferida no áudio, porque o som é o mesmo. Medido:
  "cela" → "sela" na fala do usuário e nenhuma troca indevida no audiolivro (ver `docs/modelos.md`).
- Com `ConfirmarHomofonoComModelo` (desligada por padrão desde 2026-11-24, junto com a correção), o homófono em que o BERT acha a outra grafia possível
  (entre `LimiteHomofonoComModelo`, 0,02, e 0,99) vai ao `ModeloCorrecao`, que vê a frase com cada grafia e diz qual
  está certa, duas vezes, com as opções em ordem trocada; só troca se escolher a outra grafia nas duas.
- `CorrigirAsync` faz as partes ligadas: com `CorrigirTranscricao = false`, só os homófonos. `Ativo` diz se alguma
  parte está ligada.

### 5.6 Erros
Todos herdam de `TranscritorException`:

| Exceção | Quando | O que fazer |
|---|---|---|
| `ServicoIndisponivelException` | Speaches, Ollama ou WhisperLiveKit não respondeu (`Servico`, `Url`), ou o contêiner do WhisperLiveKit não ligou ou não aceitou conexão em `TempoMaximoSubida` | `docker compose up -d <serviço>`; ver logs (`docker logs whisperlivekit`) |
| `ModeloNaoInstaladoException` | O serviço respondeu, mas o modelo não está instalado; a mensagem traz o comando | rode o comando da mensagem ou o script |
| `FerramentaExternaException` | ffmpeg/ffprobe ausente ou falhou | `winget install Gyan.FFmpeg`, terminal novo |

### 5.7 Dublagem
```csharp
var transcritor = sp.GetRequiredService<ITranscritorArquivo>();
var dublador = sp.GetRequiredService<IDublador>();
ResultadoTranscricao r = await transcritor.ProcessarAsync(@"C:\videos\curso.mp4", Saida.Portugues, null, ct);
ResultadoDublagem d = await dublador.DublarAsync(new PedidoDublagem(@"C:\videos\curso.mp4", r, "pt"), null, ct);
foreach (var fala in d.Falas.Where(f => f.Cortada || f.Atraso > 0.3))
    Console.WriteLine($"[{fala.Inicio:F1}] {fala.Texto} (aceleração {fala.Aceleracao:F2}, atraso {fala.Atraso:F2} s)");
Console.WriteLine(d.Midia); // C:\videos\curso.dublado.pt.mp4
```
- `PedidoDublagem` aceita também `Saida` (outro caminho), `ReferenciaVoz` (WAV de 3 a 10 s para clonar) e
  `TextoReferencia` (o que se diz nele). Frases sem tradução são traduzidas antes.
- `FalaDublada.Frases` aponta para as frases do JSON (duas, quando a revisão juntou uma tradução que copiou a seguinte).
  `Aceleracao` abaixo de 1 é fala mais lenta para terminar com a boca; `Falante` é o personagem (voz por personagem);
  `Ganho` é o ajuste de volume para seguir a intensidade da original (dB); `Tom`, o deslocamento do tom para seguir a entonação dela (semitons); `Voz` é o gênero da voz do personagem
  ("female" ou "male"); `Alongada`, se a tradução foi reescrita mais longa para durar o tempo da boca; `Emocao`, a
  etiqueta de emoção que foi na instrução da voz ("angry, shouting", "sad"; nula se neutra ou sem `Emocao` ligada).
- As partes podem ser trocadas: `IVozDublagem` (texto → WAV), `IAdaptadorDublagem` (encurtar, alongar e dividir a tradução e passá-la para o jeito falado; `AlongarAsync` e `FalarAsync` têm implementação padrão que não mexe; `PedidoFalado.Intencoes` traz a intenção não literal das falas quando ela está ligada; `EmocoesAsync`, a que etiqueta a emoção das falas, tem implementação padrão que devolve nulo, sem etiquetas; quando a lib recusa uma versão curta, pede de novo com ela em `PedidoEncurtar.Recusada`; `MesmoSentidoAsync` confere se a versão curta diz o mesmo que o original, e a curta com `false` é recusada como as outras; `PerdeuIdeiaAsync` dá a chance de a versão nova ter perdido uma ideia, e a recusada volta no pedido seguinte com as palavras que faltaram em `PedidoEncurtar.Perdidas` — a implementação padrão das duas devolve nulo, sem conferir; `NaturalizarAsync` e `PreferirAsync`, usadas com `RevisarNaturalidade`, também têm implementação padrão que devolve nulo, e aí nada muda),
  `ISeparadorFundo` (fundo sem a voz). Registre a sua antes de `AddTranscritorDublagem`.
- Precisa de `AddTranscritorArquivo` (ffmpeg e separador) e, para traduzir e encurtar, de `AddTranscritorTraducao`.
- O `IDublador` registrado passa pela avaliação automática (4.10, item 8): `ResultadoDublagem.Avaliacao` traz a
  situação (`Aprovada`, `AprovadaAcustica`, `PrecisaRevisao`, `NaoAvaliada`), as médias, as notas de cada fala
  (`AvaliacaoFala.Notas`: `NotasFala`, com as notas, os problemas e as medidas em `Medidas`), o motivo e a nota geral
  de cada tentativa. `Liberada` diz se não há defeito medido e a fidelidade foi conferida; `Aprovada`, só com a emoção avaliada
  por um modelo validado (`EmocaoAvaliada`). `d.Midia` só é o nome pedido se liberada; senão termina em `.revisar` +
  extensão.
- **App que toca a dublagem (o player):** nunca toque sozinho uma versão não liberada, e avise quando naturalidade e
  emoção não foram avaliadas. Confira o `.avaliacao.json` ao lado da mídia:
  ```csharp
  var avaliacao = File.Exists(JsonDublagem.CaminhoAvaliacao(midia))
      ? await JsonDublagem.LerAvaliacaoAsync(JsonDublagem.CaminhoAvaliacao(midia), ct)
      : null;
  bool podeTocarSozinho = avaliacao?.Liberada == true; // nenhum defeito medido (com ou sem a emoção avaliada)
  bool avisarEmocao = avaliacao?.EmocaoAvaliada != true; // mostre "naturalidade e emoção não avaliadas" junto do player
  ```
- Para avaliar uma dublagem gravada (sem dublar): `IAvaliacaoDublagem.AvaliarAsync(new PedidoAvaliacao(midia, dublada,
  origem, destino, falas) { VozDublada = wavSoDaVoz }, progresso, ct)`; as falas vêm de
  `JsonDublagem.LerFalasAsync("<dublada>.dublagem.json", ct)`. As medidas vêm de `IMedidorVoz` (padrão:
  `ClienteAvaliador`, serviço `avaliador`), `IImpressaoVoz`, `IMotorTranscricao`, `ISeparadorVoz` e
  `IAdaptadorDublagem.ConferirSentidoAsync`; registre outro antes de `AddTranscritorDublagem` para trocar. Para a
  emoção ter nota, registre um `IAvaliadorEmocao` (a lib não traz nenhum: só um modelo conferido contra a escuta de
  pessoas). `PedidoDublagem.Correcoes` (`CorrecaoFala`) dubla de novo com correções suas para falas específicas, e
  `PedidoDublagem.GuardarVoz` grava também a trilha só da voz (`ResultadoDublagem.Voz`).
  `PedidoDublagem.MesmosPersonagens` (`MesmoPersonagem(fala, com)`, em segundos; `MesmoPersonagem.Ler("5:48=0:07")` lê
  o formato do Cli) junta personagens que a impressão de voz separou:
  `new PedidoDublagem(midia, r, "pt") { MesmosPersonagens = [MesmoPersonagem.Ler("5:48=0:07")] }`. Quem fala por
  aparelho vem de `IEstimadorAcustica` (padrão: `ClienteDublador`, `POST /acustica`): `EstimarAsync(wav, ct)` devolve
  `AcusticaFala(CorteBaixo, CorteAlto, Aparelho)` da mistura de uma fala, ou nulo se o serviço não tem o estimador
  (aí nenhuma fala leva filtro de aparelho). A conversão de timbre
  (`ConverterTimbre`) usa `IConversorTimbre` (padrão: `ClienteDublador`, `POST /timbre`): `ConverterTimbreAsync(voz,
  referencia, forca, ct)` devolve a voz com o timbre da referência, em WAV de 24 kHz.
  `IImpressaoVoz.ImpressaoAsync` devolve `ImpressaoVoz` com o vetor ECAPA, o tom mediano (`F0`), `Genero`, `Idade` e
  `FaixaTom` (semitons entre os percentis 10 e 90 do tom, usada por `MelodiaDoAtor`); os três últimos são nulos se o
  serviço não mede.

### 5.8 Mapa de atuação
Dado da fala para quem quer seguir a interpretação do ator (o dublador, a tradução, um app): três camadas separadas,
calculadas de medidas que você passa (a lib não mede áudio aqui).
```csharp
// quadros de 40 ms: tom em semitons absolutos (12·log2 Hz; null sem voz) e nível em dBFS, medidos fora (Praat, librosa)
var quadros = new QuadrosVoz(tons, niveis);
PalavraTempo[] palavras = [new("eu", 0.0, 0.3), new("falei", 0.3, 0.8), new("não", 1.2, 2.0)]; // relativos à fala
AtuacaoFala a = MapaDeAtuacao.Construir(quadros, palavras, new NormalPersonagem(TomSemitons: 90, NivelDb: -30));
Console.WriteLine($"{a.Instrucoes.TextoEnfase} | {a.Interpretacao.Comportamento} ({a.Interpretacao.ConfiancaComportamento:F2})");
```
- **Medidas** (`a.Medidas`, `a.Palavras`): tom e volume acima do normal do personagem (fala e palavra), faixas de tom e
  volume, sílabas por segundo sem as pausas, pausas pela energia (`PausaAtuacao`: começo, duração e a palavra antes;
  não pelos tempos do Whisper, que esticam as palavras sobre o silêncio) e o destaque de cada palavra (soma dos z de
  tom, volume e duração por sílaba). `Hnr`/`Jitter` ficam nulos (não medidos) se você não os passar.
- **Interpretação** (`a.Interpretacao`): emoção (as pontuações de um classificador, se você passar `emocoes`), valência
  e excitação delas, o jeito de falar (`ComportamentoVocal`: grito, sussurro, tremido, normal; choro, riso falado e
  ofegante só com um classificador que os diga) com confiança, e a intensidade 0–1. Sem evidência: `Indeterminado`.
- **Instruções** (`a.Instrucoes`): a palavra de ênfase e a posição dela, a posição das pausas e a `CurvaAtuacao` no
  formato do campo `curva` do dublador (tom, volume, progresso do texto e pausa por quadro).
- **Intenção** (`a.Intencao`, à parte da emoção e do jeito de falar): literal, ironia, sarcasmo, deboche, provocação,
  duplo sentido, passivo-agressividade, elogio irônico, crítica disfarçada ou exagero (`IntencaoPragmatica`), com
  confiança, a pista vocal (ênfase forte, palavra alongada, tom fora do normal), o descompasso entre o sentimento literal
  do texto e o da voz e as pistas em palavras. Passe `pistasTexto` (`PistasIntencaoTexto`: chance de não literal, tipo
  sugerido e valência literal, de um modelo de linguagem que leu a fala e as vizinhas). Nenhuma pista decide sozinha:
  sem `pistasTexto`, ou só com o texto apontando, fica `Indeterminado`. Os limites
  (`MapaDeAtuacao.IntencaoTextoMinimo` e vizinhos) são provisórios até a calibração com falas marcadas de ouvido.
  `Intencao.Nivel` dá a confiança em quatro níveis (`NivelConfianca`: alta, média, baixa, insuficiente) e
  `Intencao.Secundarias` as intenções secundárias, quando houver. Na 1ª régua (40 falas do Malcolm marcadas pelo usuário,
  2026-12-07) a pista vocal sozinha ficou abaixo do acaso (AUC 0,31: as ironias do Malcolm saem secas) — não use a voz
  sozinha para confirmar ironia.
- **Trechos** (`a.Trechos`, `TrechoAtuacao`): quando a fala muda no meio, cada trecho tem as palavras, os tempos, as
  emoções com intensidade de 0 a 5, a expressão vocal e a intensidade. A lib não os mede sozinha: vêm da marcação do
  usuário ou de um modelo (ponha com `with`). Vazio = a fala inteira é um trecho só.
```csharp
var pistas = new PistasIntencaoTexto(ChanceNaoLiteral: 0.8, Sugerida: IntencaoPragmatica.Sarcasmo, ValenciaLiteral: 0.9);
AtuacaoFala comIntencao = MapaDeAtuacao.Construir(quadros, palavras, new NormalPersonagem(90, -30), emocoes, pistas);
Console.WriteLine($"{comIntencao.Intencao.Tipo} ({comIntencao.Intencao.Nivel}): {string.Join("; ", comIntencao.Intencao.Pistas)}");
var comTrechos = comIntencao with
{
    Trechos = [new TrechoAtuacao("eu falei", 0, 1, 0.0, 0.8) { Emocoes = new Dictionary<string, int> { ["raiva"] = 3 }, ExpressaoVocal = ["Voz elevada"], Intensidade = 3 }],
};
```

**Pistas do texto pelo `gemma3-intencao`** (`IAnalisadorIntencao`, registrado por `AddTranscritorTraducao`): o gemma3
12B treinado para ler a intenção como o Mistral 128B. Manda a fala com a conversa em volta (15 s antes e depois) e lê as
chances da resposta sem gerar texto:
```csharp
var analisador = sp.GetRequiredService<IAnalisadorIntencao>();
IntencaoTexto texto = await analisador.AnalisarAsync(PedidoIntencao.DasFrases(transcricao.Frases, i), ct);
Console.WriteLine($"{texto.Tipo} {texto.ChanceNaoLiteral:F2} ({texto.Confianca})");
if (analisador is IDescarregavel d)
{
    await d.DescarregarAsync(ct); // tira o modelo da GPU antes do dublador
}

return MapaDeAtuacao.Construir(quadros, palavras, new NormalPersonagem(90, -30), pistasTexto: texto.Pistas);
```
- `texto.Tipo`: `Literal` abaixo do `CorteIntencao` (6), a intenção não literal mais provável acima dele e
  `Indeterminado` quando "não sei" é a resposta mais provável. `texto.Chances` traz as seis chances; `texto.Confianca`
  vem da maior (alta ≥ 0,8, média ≥ 0,55).
- `PedidoIntencao` também aceita a conversa montada à mão (`FalaConversa`: início, texto e quem fala).
- Medido (régua de `docs/modelos.md`): AUC 0,79 no MUStARD++ e 0,92 nas 40 falas do Malcolm marcadas pelo usuário
  (Mistral 128B: 0,86 / 0,84), 0,5 s por fala, 7,3 GB na GPU. Só o texto: o mapa junta com a voz, e os limites dele
  ainda não foram calibrados para estas chances (o `CorteIntencao` e o `IntencaoTextoMinimo` do mapa coincidem em 0,4, mas o mapa ainda
  pede a voz ou o descompasso para confirmar).

## 6. Configuração

Seções do `appsettings.json` (ou variáveis de ambiente `TRANSCRITOR_Transcritor__Arquivo__SpeachesUrl` etc.).

**`Transcritor:Arquivo`**

| Chave | Padrão | O que é |
|---|---|---|
| `SpeachesUrl` | `http://localhost:8000` | Speaches |
| `ConteinerSpeaches` | `speaches` | Contêiner do Speaches, ligado e desligado sob demanda (`Transcritor:Conteineres`); vazio: a lib só chama |
| `ModeloTranscricao` | `Systran/faster-whisper-large-v3` | Whisper do arquivo |
| `Idioma` | `null` (automático) | Força `pt` ou `en` |
| `ConferirIdioma` | `true` | Sem `Idioma`, confere a detecção do Whisper: transcreve as amostras também no outro idioma (português ↔ inglês; detectado outro idioma, nos dois) e fica com o que saiu com mais confiança por palavra. Evita a fala com sotaque voltar traduzida para o idioma errado. Custa umas transcrições curtas a mais por arquivo. Outro idioma só fica se ganhar em confiança de português e inglês |
| `SegundosConferirIdioma` | `30` | Tamanho de cada amostra usada na conferência |
| `AmostrasConferirIdioma` | `3` | Quantas amostras espalhadas (começo, meio, fim) a conferência usa no arquivo mais longo que uma amostra; vence a maioria das que têm fala, com a marca da faixa no contêiner como mais um voto que ganha os empates. Nos DUAL de `dados/videos`: erros 13 → 0 de 19 faixas |
| `Vocabulario` | `null` | Nomes e termos do assunto (um por linha ou separados por vírgula) mandados ao Whisper como dica ("prompt") em todos os arquivos. Soma com o `<arquivo>.vocabulario.txt`. Até 800 caracteres. A conferência do idioma roda sem a dica; a transcrição final leva |
| `LerVocabularioAoLado` | `true` | Lê também `<arquivo>.vocabulario.txt` ao lado da mídia, se existir |
| `CaminhoFfmpeg` / `CaminhoFfprobe` | `ffmpeg` / `ffprobe` | Executáveis (PATH ou caminho completo) |
| `PastaCache` | `%LOCALAPPDATA%\Transcritor\cache` | Cache dos resultados |
| `GravarJsonAoLado` | `true` | Grava `<arquivo>.transcricao.json` ao lado da mídia |
| `TimeoutTranscricao` | `01:00:00` | Tempo máximo de uma transcrição |
| `RepararTrechosSuspeitos` | `true` | Transcreve de novo, isolado, cada trecho em que o Whisper se perdeu na transcrição longa — 3+ palavras com duração zero (alucinação/repetição) ou 15 s+ sem nenhuma pontuação — e troca se o resultado for melhor |
| `MaximoTrechosReparados` | `30` | Limite de trechos refeitos por arquivo (cada um é uma chamada a mais ao Speaches) |
| `SegundosPorPedaco` | `30` | Transcreve em pedaços deste tamanho, cortados no ponto mais silencioso perto de cada marca; cada pedaço leva como dica as últimas palavras do anterior e o vocabulário, e frases inventadas em trecho sem fala ("Thanks for watching!") saem. Áudio de até 1,5 pedaço vai inteiro. `0` = arquivo inteiro de uma vez (no filme de 2 h: 55% de erro contra 15,6%) |
| `SepararVoz` | `Filmes` | Separa a voz da música e dos efeitos antes de transcrever (serviço `separador`, Demucs). `Filmes`: só faixa com canal central (5.1/7.1); `Sempre`: tudo (não medido em fala limpa); `Nunca`. No filme de 2 h: 11,1% → 9,7–10,7% de erro, ~15 min a mais |
| `UsarLegenda` | `true` | Com legenda embutida em texto no idioma falado, transcreve de novo, na faixa inteira, cada fala da legenda sem palavra na transcrição; se o Whisper não ouvir o que a legenda diz, entra o texto dela. Palavras trocadas no meio de uma fala da legenda (até 6, com as vizinhas iguais e quase a mesma contagem) também ficam com a legenda ("to meet dead has" → "the meat that has"). Na dublagem, a frase que o Whisper terminou com ponto e a legenda termina em "?" (mesmas duas últimas palavras, até 0,5 s de distância) vira pergunta antes de traduzir, e a tradução já feita ganha o "?" (Malcolm 0:21, "You've been stealing money from the church?"). Sem legenda no idioma falado, mas com legenda no da dublagem, os nomes que o Whisper escreveu de vários jeitos ficam como nela antes de traduzir ("Bravia" e "Baravian" → "Borávia"); a transcrição não muda |
| `PreencherLacunas` | `true` | Com a voz separada, transcreve de novo, sozinho, cada trecho em que a voz tem energia e não saiu palavra; só entra o que tiver chance de silêncio abaixo de 0,2 e não for frase inventada. No filme de 2 h: 10,7% → 9,5%, ~11 min a mais |
| `SeparadorUrl` | `http://localhost:8002` | Separador de voz |
| `ConteinerSeparador` | `separador` | Contêiner do separador de voz, ligado só quando um arquivo vai ser separado; vazio: a lib só chama |
| `SegundosPorParteSeparacao` | `600` | Tamanho das partes mandadas ao separador (o Demucs carrega a parte inteira na memória; o filme inteiro derrubou a VM do WSL) |
| `TimeoutSeparacao` | `00:15:00` | Tempo máximo por parte |
| `UsarCanalCentral` | `true` | Faixa com canal central (5.1, 7.1…, pelo layout do ffprobe) vira só o canal central, onde fica o diálogo. No filme de 2 h: 15,5% → 11,1% de erro. Desligue se um filme tiver o diálogo fora do canal central |
| `ConferirCorrecaoNoAudio` | `true` | Com `CorrigirTranscricao`, transcreve de novo a frase de cada troca proposta, com a versão trocada como dica, e só aceita se o Whisper ouvir a palavra nova (seção 5.5) |
| `LimiteConfiancaReouvir` | `0.2` | Confiança mínima da palavra nova na frase reouvida |
| `DescarregarModelosEntreEtapas` | `true` | Ao fim de cada etapa (transcrição, propostas da correção, conferência no áudio, tradução, análise), tira da GPU o modelo usado antes de a próxima carregar o seu (seção 8) |
| `CoordenarGpu` | `true` | Um processamento por vez na GPU da máquina: cada etapa que carrega modelo pega a vez e a solta no fim; o tempo real tem prioridade entre etapas. Trava em `ArquivoTravaGpu`; outra execução espera (seção 8). Tudo do cache não espera |
| `ArquivoTravaGpu` | `%LOCALAPPDATA%\Transcritor\gpu.lock` | Arquivo da vez na GPU |
| `PararTempoRealDuranteArquivo` | `true` | Se o contêiner do tempo real estiver no ar sem sessão, para ele antes de cada etapa (não religa: a próxima sessão liga) |
| `ConteinerTempoReal` | `whisperlivekit` | Nome do contêiner do WhisperLiveKit |
| `CaminhoDocker` | `docker` | Executável do docker; sem ele a lib segue sem mexer no tempo real |
| `EsperaDescarregarTranscricao` | `00:00:20` | Quanto esperar o Whisper sair da GPU depois de pedir. Com a imagem original do Speaches 0.8 (sem o comando de descarregar), é o tempo máximo de espera pelo `WHISPER__TTL` |

**`Transcritor:Traducao`**

| Chave | Padrão | O que é |
|---|---|---|
| `OllamaUrl` | `http://localhost:11434` | Ollama |
| `ConteinerOllama` | vazio | Contêiner do Ollama que a lib liga na 1ª tradução, correção ou análise e desliga sem uso (`Transcritor:Conteineres`). Vazio (padrão desde 2026-12-03): o Ollama é compartilhado (`docker/ollama/docker-compose.yml`) ou roda fora do docker, e a lib só chama a API e tira o modelo da GPU (`keep_alive` 0) |
| `ModeloFrases` | `hy-mt3:7b` | Frases do arquivo e da dublagem (desde 2026-12-11; `translategemma:12b` para voltar ao anterior, baixando antes com `docker exec ollama ollama pull translategemma:12b`; cada família tem seu pedido; com o Hy-MT, a fala de 1 ou 2 palavras que volta igual ao original e não é nome é pedida de novo, marcada no diálogo) |
| `ModeloFrasesTempoReal` | `translategemma:4b` | Frases no tempo real e comando `traduzir` (vazio = `ModeloFrases`) |
| `ModeloPalavras` | `gemma3:4b` | Palavra solta |
| `CaminhoDicionario` | nulo (no Cli: `dados/dicionario/dicionario.db`) | Dicionário da seção 4.6. Com ele, a palavra solta que faz parte de uma expressão do dicionário recebe os sentidos da expressão como opções numeradas e o modelo escolhe uma; nulo ou arquivo ausente = só o modelo |
| `LimiarPalavraRara` | `0` (desligado) | **Experimental.** Nas frases do arquivo, palavra fora das N mais frequentes (ex.: `10000`) vai com as traduções do dicionário nas instruções do modelo. Precisa do dicionário gerado com as listas de frequência (4.6). Ver 4.6 antes de ligar |
| `CorrigirTranscricao` | `false` | Corrige palavras ouvidas errado no arquivo pelo modelo de conversa, antes de traduzir (seção 5.5). Desligada desde 2026-11-24: quase não muda o WER e custa de 9 a 33 s por frase (`docs/modelos.md`). Precisa do `ModeloCorrecao` no Ollama (`preparar-ambiente.ps1 -ComCorrecao`) e, com `ConferirCorrecaoComBert`, do BERT do idioma (sem ele, não roda). Os homófonos não dependem dela |
| `ModeloCorrecao` | `gemma3:12b` | Modelo da correção |
| `LimiteConfiancaCorrecao` | `0.95` | Só palavras com confiança abaixo disto podem ser trocadas; frase sem nenhuma não vai ao modelo |
| `CorrigirHomofonos` | `true` | Cada palavra com homófono no dicionário ("cela" ↔ "sela") passa pelo BERT, mesmo com confiança alta e mesmo com `CorrigirTranscricao` desligada (5.5). Sem a lista de homófonos ou sem os modelos, não faz nada |
| `PastaModelosHomofonos` | nulo (no Cli: `dados/modelos/bert`) | Pasta dos BERT em ONNX (`en/` e `pt/`, cada uma com `model.onnx` e `vocab.txt`), gerados por `preparar-ambiente.ps1` (sem `-SemHomofonos`) |
| `ConferirCorrecaoComBert` | `true` | Cada troca proposta pelo modelo de conversa só vale se o BERT preferir a palavra nova (5.5). Ligada, a correção pelo modelo só roda no idioma com o BERT; desligada, roda sem conferir |
| `LimiteParecida` | `0.5` | Probabilidade mínima, pelo BERT, da palavra nova contra a ouvida; com 0,7 já perdeu uma troca certa |
| `LimiteHomofono` | `0.99` | Probabilidade mínima da outra grafia para trocar o homófono; abaixo de 0,99 entraram trocas erradas |
| `ConfirmarHomofonoComModelo` | `false` | Homófono em que o BERT dá à outra grafia entre `LimiteHomofonoComModelo` e `LimiteHomofono` vai ao `ModeloCorrecao`, que vê a frase com cada grafia e diz qual está certa, nas duas ordens; só troca se escolher a outra nas duas (e, com duas outras grafias possíveis, a que ganha da outra). Pega casos que o BERT não sabe ("Fomos ao conserto de música" → "concerto"); custa ~0,4 s por pergunta. Ainda troca a mais às vezes em texto coloquial ou literário ("pra trás" → "traz"). Desligada desde 2026-11-24 para o padrão não precisar do `gemma3:12b`. Ver `docs/modelos.md` |
| `LimiteHomofonoComModelo` | `0.02` | Probabilidade mínima, pelo BERT, da outra grafia para o homófono ir ao modelo de conversa |
| `ConfirmarCorrecaoComModelo` | `false` | 2ª chamada ao modelo por troca, comparando a frase com e sem ela. No arquivo a conferência no áudio mediu melhor; ligue ao usar `CorrigirAsync` em frase avulsa |
| `AnalisarSentido` | `false` | Liga blocos e "o que quis dizer" no arquivo |
| `ModeloAnalise` | `gemma3:12b` | Modelo da análise |
| `AnalisarIntencao` | `false` | Liga a intenção pelo texto (`IAnalisadorIntencao`, 5.8): na dublagem de inglês para português, a intenção de cada fala vai ao pedido do jeito falado (4.10) e ao relatório; `servicos` passa a conferir o `ModeloIntencao`. O comando `intencao` (4.13) e quem chama `AnalisarAsync` usam mesmo desligada |
| `ModeloIntencao` | `gemma3-intencao` | gemma3 12B com o LoRA da intenção, criado no Ollama por `scripts/treino/gemma3/Modelfile.intencao` (7,3 GB na GPU). Outro modelo precisa entender a mesma pergunta (resposta de um dígito) |
| `CorteIntencao` | `0.4` | Chance de não literal (1 − chance de sincero) a partir da qual a fala é não literal. Nas 40 falas marcadas pelo usuário: 0,2 acha 13 de 16 com 3 sinceras marcadas por engano; 0,4 acha 12 com 1; 0,6, 9 com 1. Nos 4 episódios do Malcolm, 0,4 marca 35% das frases (0,2: 44%; o Mistral 128B: 24%) |
| `ContextoIntencaoSegundos` | `15` | Segundos de conversa antes e depois da fala no pedido (o do treino) |
| `ModeloDublagem` | `gemma3:12b` | Modelo que reescreve mais curta a tradução que não cabe no tempo da dublagem (4.10) |
| `FrasesAntes` / `FrasesDepois` | `2` / `2` | Janela de contexto da tradução do arquivo |
| `KeepAlive` | `10m` | Quanto o Ollama mantém o modelo na memória |
| `Timeout` | `00:20:00` | Tempo máximo de uma chamada, com a carga do modelo (já passou de 5 min) |
| `CaminhoCachePalavras` | `%LOCALAPPDATA%\Transcritor\cache\palavras.json` | Cache de palavras |
| `Glossario` | vazio na lib; no Cli, "off the record" → "em off" | Termos com tradução fixa (nomes, títulos, termos técnicos), cada um com `Origem` (pt ou en), `Termo` e `Traducao`. Ver abaixo |

Glossário — exemplo no `appsettings.json`:
```json
"Glossario": [
  { "Origem": "en", "Termo": "Giant Peach", "Traducao": "Pêssego Gigante" },
  { "Origem": "en", "Termo": "Aunt Sponge", "Traducao": "Tia Esponja" }
]
```
- Vale nas frases (arquivo e tempo real) e na palavra solta. O termo é procurado como palavra inteira, sem diferenciar
  maiúsculas; havendo sobreposição, o mais longo vence ("Aunt Spiker" antes de "Spiker").
- A frase com termo vai ao modelo com a instrução de usar a tradução fixa. Se a tradução não trouxer o termo, a lib
  traduz de novo com o termo já trocado no texto; se ainda assim não vier, fica a 1ª tradução.
- Palavra pedida igual a um termo (ex.: `palavra "Giant Peach"`) devolve a tradução fixa sem chamar o modelo.
- Mudar o glossário invalida o cache de tradução dos arquivos e das palavras.
- Por variável de ambiente: `TRANSCRITOR_Transcritor__Traducao__Glossario__1__Termo=Giant Peach` (e `__Origem`, `__Traducao`;
  o índice 0 é o termo que já vem no `appsettings.json` do Cli).

**`Transcritor:TempoReal`**

| Chave | Padrão | O que é |
|---|---|---|
| `WhisperLiveKitUrl` | `ws://localhost:8001/asr` | WhisperLiveKit |
| `TimeoutConexao` | `00:00:10` | Tempo para conectar |
| `TimeoutFinalizacao` | `00:00:20` | Espera pelo fim da sessão depois de parar |
| `TrechosContexto` | `2` | Trechos anteriores usados como contexto da tradução |
| `CoordenarGpu` | `true` | A sessão pega a vez na GPU com prioridade: o arquivo espera ela fechar antes da próxima etapa; se um arquivo estiver no meio de uma etapa, a sessão espera a etapa acabar (seção 8) |
| `ArquivoTravaGpu` | `%LOCALAPPDATA%\Transcritor\gpu.lock` | Arquivo da vez na GPU (o mesmo do arquivo) |
| `GerenciarConteiner` | `true` | Liga o WhisperLiveKit quando uma sessão abre e ele está parado; desliga depois de `DesligarAposOcioso` sem sessão |
| `ConteinerTempoReal` | `whisperlivekit` | Nome do contêiner do WhisperLiveKit |
| `CaminhoDocker` | `docker` | Executável do docker; sem ele a lib não liga nem desliga nada |
| `TempoMaximoSubida` | `00:03:00` | Quanto esperar o WhisperLiveKit ligado aceitar conexão (medido: ~33 s até a primeira palavra) |
| `DesligarAposOcioso` | `00:05:00` | Tempo no ar depois da última sessão; `null` não desliga |

O modelo do tempo real fica no `docker-compose.yml` (serviço `whisperlivekit`, `--model`); depois de mudar,
`docker compose up -d whisperlivekit`. Ali também ficam, como variáveis do serviço, os idiomas entre os quais a
detecção escolhe (`TRANSCRITOR_IDIOMAS`, padrão `pt,en`; o WhisperLiveKit original escolhia entre 99) e quanto de fala
ela espera antes de decidir (`TRANSCRITOR_SEGUNDOS_DETECCAO`, 2 s). Valem para o arquivo
`docker/whisperlivekit/align_att_base.py`, montado por cima do original da v0.2.27.

**`Transcritor:Conteineres`** (Speaches, separador, dublador, avaliador e, se `ConteinerOllama` não for vazio, Ollama; o
WhisperLiveKit segue `Transcritor:TempoReal`)

| Chave | Padrão | O que é |
|---|---|---|
| `Gerenciar` | `true` | Liga o contêiner parado na primeira chamada ao serviço e o desliga depois de `DesligarAposOcioso` sem uso (só o que a lib ligou; o que já estava no ar fica); `false`: a lib só chama, e os serviços precisam estar no ar |
| `CaminhoDocker` | `docker` | Executável do docker; sem ele a lib só chama os serviços |
| `TempoMaximoSubida` | `00:03:00` | Quanto esperar o serviço ligado responder |
| `DesligarAposOcioso` | `00:05:00` | Sem uso de nenhum programa por este tempo, desliga o que a lib ligou; `null` não desliga. Ao fechar o programa, o que a lib ligou e ninguém mais usa é desligado na hora |
| `PastaUso` | `%LOCALAPPDATA%\Transcritor\conteineres` | Marcas de uso entre os programas da máquina |

**`Transcritor:Dublagem`**

| Chave | Padrão | O que é |
|---|---|---|
| `DubladorUrl` | `http://localhost:8003` | Serviço da voz (docker/dublador) |
| `ConteinerDublador` | `dublador` | Contêiner da voz, ligado só ao dublar e desligado sem uso (`Transcritor:Conteineres`); vazio: a lib só chama |
| `Modelo` | `edwixx/omnivoice-brpt-v15` | OmniVoice no Hugging Face (o fine-tune pt-BR; `k2-fsa/OmniVoice` é o base). Escolhido pelo usuário por escuta (`docs/modelos.md`) |
| `Timeout` | `00:05:00` | Tempo máximo de cada fala gerada |
| `Voz` | `Automatica` | Sem `--voz`: `Automatica` usa `PorFalante` em faixa com canal central (filmes) e `Desenhada` nas outras; `PorFalante` separa as falas por quem fala (impressão da voz) e cria uma voz por personagem pelo gênero (tom) dele; `Desenhada` gera uma amostra pela `InstrucaoVoz` (sem clonar ninguém) e a clona em todas as falas (mesma voz do começo ao fim); `Instrucao` cria a voz de cada fala só pela `InstrucaoVoz` (a voz pode mudar entre falas); `Fixa` clona um trecho de 4 a 10 s do próprio áudio (leva o sotaque do original); `PorFrase` clona cada fala do próprio trecho original (vários falantes) |
| `InstrucaoVoz` | nulo | Atributos da voz `Desenhada` no formato do OmniVoice (gênero, idade, tom, sotaque); nulo = `male` (para pt; `male, portuguese accent` com `SotaqueNaInstrucao` ou `Emocao`) ou `male, american accent` (para en) |
| `DividirFrasesAcima` | `6` | Frase mais longa que isto (s) é dublada em partes cortadas nas vírgulas e pausas do original; `0` não divide |
| `DividirNasPausas` | `0.3` | Pausa da boca (s, na energia do áudio original) que divide a fala em partes, mesmo em frase curta; `0` não divide |
| `AjustarFimPelaVoz` | `true` | Ajusta só o fim de cada fala pela energia da voz no áudio original (onde a boca fecha), nunca antes do começo da última palavra mais 0,15 s (no Derry a energia fechava "The two of us, then." em 0,27 s) |
| `AjustarPelaVoz` | `true` | Põe o começo de cada fala onde a voz abre no áudio original (subida da energia, até 0,4 s do começo da 1ª palavra); é onde a dublagem profissional começa |
| `AtrasoComeco` | `0.05` | Quanto a voz dublada começa depois de a voz original abrir (s); a dublagem profissional começa 0,06 s depois |
| `TamanhoParte` | `3` | Tamanho buscado de cada parte (s); nenhuma fica com menos de 1,5 s |
| `AceleracaoMaxima` | `1.15` | Quanto a fala pode acelerar antes de a tradução ser reescrita mais curta |
| `DesaceleracaoMaxima` | `0.9` | Quanto a fala pode ficar mais lenta para terminar junto com a boca (`1` não desacelera). A 0,75× e a 0,85× o usuário ouviu "a voz mais lenta"; a fala que ainda não preenche a boca é alongada pelo texto (`Alongar`) |
| `PausaMaxima` | `0.15` | Maior pausa que a voz gerada pode fazer no meio de uma fala (s); o que passa disso é tirado, porque a fala já é dividida onde a boca original para. `0` não mexe |
| `FolgaFim` | `0.1` | Quanto a fala dublada pode passar do fim da fala original (s), se a seguinte ainda não começou; a dublagem profissional termina 0,09 s depois (mediana) |
| `AceleracaoLimite` | `1.3` | Aceleração máxima depois de encurtar; o que ainda não couber é cortado no fim (com fade) |
| `CurtaComMinimo` | `true` | Quando a versão curta sai curta demais (abaixo de 60% do tamanho pedido) e é recusada, a nova tentativa diz ao modelo o tamanho mínimo. Nas falas atropeladas do Thunderbolts: aprovadas 18 → 19 de 36, encurtadas 2 → 4; Malcolm 90 s igual |
| `EncurtarPeloContexto` | `false` | Experimental: ao encurtar, pede mais 5 versões com as 3 falas vizinhas de cada lado, passa todas pelas regras, dá nota de 1 a 5 a cada uma no contexto e fica com a de maior nota que mantém o sentido. Medição em [modelos.md](modelos.md) |
| `NotaMinimaCurta` | `3.0` | Com `EncurtarPeloContexto`, a menor nota aceita; se nenhuma versão chega a ela, fica a tradução completa |
| `RevisarNaturalidade` | `true` | Só português: a tradução volta quando o jeito falado ficou pior que ela, e cada fala é reescrita mexendo o mínimo se a reescrita ganhar da atual, mantiver o sentido e não perder uma ideia. Cerca de 1,3 s a mais por fala só na reescrita. Medição em [modelos.md](modelos.md) |
| `TraducaoDaLegenda` | `true` | Usa a legenda embutida no idioma da dublagem, quando o vídeo tem uma (em texto, não forçada), como tradução das falas que ela cobre; o jeito falado e a revisão de naturalidade não mexem nelas. A fala sem par na legenda, ou que ela resume a menos da metade, fica com a tradução automática. Pede também `UsarLegenda`. Medição em [modelos.md](modelos.md) |
| `FalasPorCima` | `true` | Com `TraducaoDaLegenda`, dubla por cima da fala de um personagem a interrupção do outro que só a legenda tem (com travessão e reticências). Pede a separação por personagem; as falas postas ficam em `PorCima`, no `.ajustes.json` |
| `OuvirFalasCurtas` | `true` | Ouve com o Whisper a voz das falas de uma ou duas palavras e troca a que não diz o texto por outra das `SementesPorFala` já geradas que diga. Carrega o Whisper uma vez a mais por rodada |
| `SilabasPorSegundoMaximas` | `8.0` | Sílabas por segundo que a fala pode ter depois do encaixe; acima disso a tradução é encurtada (pelo modelo, com a conferência de sentido) mesmo cabendo até `AceleracaoLimite`, e a curta só fica se a completa sairia atropelada. `null` desliga. Nas falas do Thunderbolts em que o v17 saía atropelado (15, 2 sementes; 11 encurtadas com o sentido conferido): vozes aprovadas pelo juiz 5/30 → 22/30, atropeladas 24 → 2, fim abrupto 8 → 4 |
| `FalaCurta` | `null` | Fala com boca original até isto (s) é encurtada quando não cabe na boca a `AceleracaoMaxima`, em vez de acelerar até `AceleracaoLimite` e passar da boca. No Malcolm, a Kelly e o homem da videochamada (falas de 0,3–0,8 s, aceleradas no teto) soavam sem expressão. Efeito não medido; em teste |
| `Antecipacao` | `0` | Quanto a fala que não cabe pode começar antes do original (s); 0 = nunca antes da boca |
| `AtrasoMaximo` | `0.5` | Quanto uma fala pode entrar na seguinte (s); o atraso nunca passa disso nem se acumula. Se a seguinte é de outra pessoa, o fim que ainda sobra (até 0,6 s) soa por cima dela em vez de ser cortado |
| `Encurtar` | `true` | Reescreve mais curta (pelo `ModeloDublagem`) a tradução que não cabe com `AceleracaoMaxima` |
| `Coloquial` | `true` | Para português, passa a tradução de cada cena para o jeito falado da dublagem pelo `ModeloDublagem` ("Olá" → "Oi", "está" → "tá", "nós vamos" → "a gente vai"), mexendo o mínimo; a fala que mudar demais fica como estava. A fala com o texto da legenda (`TraducaoDaLegenda`) não vai ao modelo: só troca "estou", "está", "estava", "isto" e "para" por "tô", "tá", "tava", "isso" e "pra"/"pro", "eu o prendi" por "eu prendi ele" e, com "you" de objeto no original, "levá-los" por "levar vocês"; em toda fala, "metendo-se" vira "se metendo", "se referir a" vira "falar de", "afirma que" vira "diz que" e "Hm?" vira "Hã?" |
| `GeneroCalibrado` | `true` | Usa o gênero calibrado do dublador (`homem_calibrado` do `/impressao`: regressão logística no embedding do modelo de idade e gênero, treinada nas marcas do usuário, `scripts/treino/genero/exportar.py`) no lugar das chances cruas. Medido: 92,1% → 93,4% de acerto nos títulos de fora da calibração; Malcolm E01, 90,9% → 95,5%. Não troca a voz de personagem cujo grupo mistura duas pessoas (a média do grupo decide); imagem antiga do dublador, sem a calibração, segue o modelo cru |
| `Alongar` | `true` | Reescreve mais longa, com o mesmo sentido (pelo `ModeloDublagem`), a tradução que termina antes de a boca fechar mesmo com `DesaceleracaoMaxima`; entre a original e a longa fica a que muda menos o ritmo |
| `Fundo` | `Filmes` | Quando manter o fundo (música e efeitos) tirando a voz original pelo separador: `Filmes` só em faixa com canal central (5.1/7.1); `Sempre`; `Nunca` (só a dublagem) |
| `VolumeOriginal` | `0` | Volume do original sob a dublagem quando o fundo não é separado (acima de 0 a voz original fica audível) |
| `ReduzirFundoNasPalavras` | `20` | Quanto o fundo separado abaixa (dB) durante cada palavra do original, com 0,1 s de margem antes e 0,15 s depois: some o resto da voz original que o Demucs deixa. Com `ManterSomSemFala`, só onde o fundo fica mais de 30 dB abaixo da voz original (quase só resto dela); onde há música, ela fica. `0` desliga |
| `PisoFundo` | `-50` | Fundo separado abaixo disto (dBFS, em janelas de 20 ms) vira silêncio (com `ManterSomSemFala`, só dentro das falas e onde o fundo fica mais de 30 dB abaixo da voz original: o ambiente da cena, quase sempre abaixo de −50 dBFS, sumia nas falas e a voz ficava seca); `null` desliga |
| `ManterSomSemFala` | `true` | Com o fundo separado, fora das falas (0,15 s antes, 0,3 s depois; com legenda embutida no idioma falado, desde a entrada da legenda da fala, até 1,5 s antes da 1ª palavra) sai o som original inteiro: gritos, risadas, canto e outros sons de voz sem tradução, que o separador tira junto da voz. Com `Emocao`, a risada achada pelo detector sai do fundo e volta gerada na voz dublada (seção 4, item 7) |
| `ManterCanto` | `true` | Com `ManterSomSemFala` e a legenda embutida (`UsarLegenda`), a frase com metade ou mais do tempo dentro de legenda de canto (linha com ♪ ou #) não é dublada e fica a voz original, como na dublagem profissional (no Malcolm, o Hal cantando era traduzido) |
| `ManterMurmurio` | `true` | Com `ManterSomSemFala` e o fundo separado, o murmúrio sem palavra do ator ("Hm?", "Huh?", "Mm-hmm.") não é dublado e fica o som dele (a voz gerada dizia "Uhã?" no lugar de "Hã?") |
| `VolumeDaVozOriginal` | `true` | Com o fundo separado, a trilha dublada vai para o volume da voz original (a mistura menos o fundo, nas palavras; de −30 a +6 dB), mais `VolumeVozAcimaDaOriginal`, para a voz ficar acima do fundo perto do original. No Malcolm ela saía 10 dB acima da original e 30 dB acima do fundo (original 15, profissional 17): "como se estivesse sendo gravado no microfone" |
| `SalaNaVoz` | `true` | Com o fundo separado, a voz dublada passa por uma sala curta (reverberação de `ReverberacaoSala` s, `NivelSala` dB em relação à voz, com o agudo da cauda amortecido acima de 4 kHz, pelo filtro `afir` do ffmpeg): a voz gerada é seca e soava "gravada no microfone" |
| `ReverberacaoSala` | `0.35` | Tempo (s, de 0 a 0,6) para a reverberação da sala cair 60 dB. Em escuta: `0.40` com `NivelSala` `-13` e `VolumeVozAcimaDaOriginal` `1` deixou cauda e volume da voz perto do original no Malcolm (2:00–3:00), onde o usuário ainda ouvia "falando no microfone" |
| `NivelSala` | `-16` | Energia da reverberação da sala em relação à voz direta (dB); ver `ReverberacaoSala` |
| `CorteCaudaSala` | `4000` | Corte (Hz) do passa-baixas na cauda da sala: a cauda de ruído branco soava como chiado |
| `ReflexoesSala` | `false` | Soma à sala as reflexões iniciais das paredes (7, 13, 21 e 34 ms, de −9 a −15 dB). Na bancada da v27 (com `NivelSala` −14, `CorteCaudaSala` 3000 e a voz 2 dB mais baixa) os começos de fala secos caíram de 44 para 21 por minuto, como na dublagem profissional. Em escuta |
| `VolumeVozAcimaDaOriginal` | `4` | Quanto a voz dublada fica acima do volume da voz original (dB). No volume exato (0) o usuário ouviu que a voz "perdeu a emoção"; 10 dB acima soava gravada no microfone |
| `VolumePorCena` | `false` | Com `VolumeDaVozOriginal`, acerta também o volume de cada cena (falas sem pausa de 3 s; cena com mais de 30 s é cortada na maior pausa de 1 s ou mais): a voz dublada sobe ou desce o quanto a voz original da cena está acima ou abaixo do resto do filme (até ±6 dB). Na v27 do Malcolm a dublada ficava de 1,5 a 7 dB acima do ator conforme a cena. Efeito não medido; em teste |
| `VolumePorPersonagem` | `false` | Com o fundo separado e vozes por personagem, acerta o volume de cada personagem pela voz original dele (mediana de original − dublada nas falas dele menos a do filme, até ±6 dB, com 5 s de fala ou mais): na v28c o homem da videochamada seguia 7 dB acima do original e a família 8 dB abaixo, na mesma cena. Com esta opção, `TimbrePorPersonagem` ou `VolumePorCena`, a dublagem grava também `<saída>.ajustes.json` com o que cada personagem recebeu (`personagens`: `timbre`, dB por banda; `volume`, dB) e cada cena (`cenas`: `inicio`, `fim`, `ganho`). Efeito não medido; em teste |
| `SeguirIntensidade` | `true` | Acerta o volume de cada fala para seguir a intensidade da original (canal central nos filmes) |
| `VariacaoIntensidade` | `9` | Quanto o volume de uma fala pode se afastar da mediana das falas (dB) |
| `TomDoOriginal` | `true` | Com voz por personagem, cria a voz de cada um no tom do ator original: a amostra sai com o nível de tom do OmniVoice ("very low pitch" a "very high pitch") que fica mais perto do tom mediano das falas originais dele, conferido na própria amostra (até 5 tentativas, aceita a 1 semitom) |
| `SeguirTom` | `false` | Desloca o tom de cada fala dublada para seguir a entonação da original (filtro `rubberband` do ffmpeg; sem ele, não mexe). Desligado: segue o ator na medida (correlação 0,63), mas o usuário ouviu a voz "mudando para agudo, grave e desacelerando" |
| `ProporcaoTom` | `0.6` | Fração do tom da fala original, em relação ao normal do personagem, que a dublada segue (a profissional do Malcolm segue com 0,62) |
| `DeslocamentoTomMaximo` | `4` | Maior deslocamento de tom de uma fala (semitons) |
| `Emocao` | `true` | Etiqueta a emoção de cada fala (`gemma3:12b`) e pede ao `dublador` a voz com essa emoção (4.10, item 7). Precisa do adaptador de emoção no serviço (`DUBLADOR_LORA` no `docker-compose.yml`); sem ele, só gasta tempo |
| `EntregaDoAtor` | `false` | Em teste. Com `Emocao`, grito e sussurro da etiqueta vêm da voz do ator (sussurro: pouca vibração para o ar que a voz tem, a mesma medida do `SussurroDoAtor`; grito: 1,5 dB e 4 semitons acima do normal do personagem, ou 10 dB acima mesmo sem o tom), e não do `gemma3:12b`; o tipo de emoção continua o dele. Medida: a voz do adaptador v17 quase não muda com isso. Ver [modelos.md](modelos.md) |
| `SussurroDoAtor` | `false` | Em teste. Com `Emocao`, a fala que o ator sussurra no áudio original (pouca vibração para o ar que a voz tem acima do normal do personagem; fala baixa com a voz inteira não conta, e a de menos de 0,8 s só conta quase sem tom) sai sussurrada. A medida é feita na voz separada do fundo; sem o fundo separado (`Fundo` = `Nunca` ou sem separador), no canal central, onde erra mais. A referência clonada é a amostra do próprio personagem com a vibração trocada por ar, seguida da mesma frase sussurrada no timbre dela (se essa frase ainda vibra mais de 15%, a lib desenha outras, até `SementesPorFala`, e fica com a que menos vibra); precisa do conversor de timbre no `dublador` (`DUBLADOR_OPENVOICE`). Entre as `SementesPorFala` fica a que menos vibra e, se nenhuma sussurra, a lib tenta de novo com uma referência de mais ar. As outras falas não mudam. Ver [modelos.md](modelos.md) |
| `CurvaAtor` | `true` | Manda ao `dublador`, em cada fala clonada, a curva do ator original (tom, volume e pausas por quadro de 40 ms; 4.10, item 7). Só o adaptador treinado com ela (v17 e v22, padrão desde 2026-12-15) a usa; com o v7 no serviço, ponha `false` (senão ele liga em toda fala clonada). Para conferir: `docker logs dublador` mostra por fala `curva: N quadros, colunas st,db,...` (as colunas que vieram preenchidas) |
| `QualidadeAtor` | `false` | Com `CurvaAtor`, manda também a qualidade da voz do ator por quadro (esforço, ar/HNR e tremor, relativos ao normal do personagem). Só para um adaptador treinado com essas colunas (v18, em teste); o v17 e o v22 as ignoram |
| `NivelAtor` | `true` | Com `CurvaAtor` e vozes separadas por personagem, manda também o nível da fala do ator: volume dela acima ou abaixo do normal do personagem (mediana das outras falas dele, mínimo de 3), na escala da dublagem (× 0,69) e até ±9 dB. Só o adaptador v22 (padrão desde 2026-12-15) a usa; o v17 a ignora. O log do `dublador` mostra `nível +N dB` por fala |
| `ProporcaoIntensidade` | `0.4` | Fração da diferença de volume da fala original (para a mediana) que a dublada segue: 1 copia toda a variação, 0 deixa todas iguais. A dublagem profissional do Malcolm segue a original com 0,40; copiando tudo, o volume caía quando a câmera mudava de personagem |
| `SementesPorFala` | `4` | Gera cada fala clonada com esse número de sementes e fica com a de timbre mais perto da amostra do personagem (impressão ECAPA do serviço; sem o serviço de impressão, gera uma só). O usuário ouviu o timbre do mesmo personagem mudar entre falas; na bancada de 19 falas do Malcolm a semelhança entre falas da mesma voz foi de 0,58 (1) para 0,62 (4), com a geração da voz ~4× mais lenta. `1` = uma só |
| `EvitarFimSeco` | `false` | Em teste. Com `SementesPorFala` acima de 1, se a voz escolhida some de golpe no fim (cai de 6 a 20 dB abaixo do normal dela em menos de 40 ms), fica a de timbre mais perto entre as que acabam macio, desde que perca no máximo `MargemFimSeco` de semelhança. Só escolhe entre as vozes já geradas; não processa o som. Efeito na escuta não medido. Ver [modelos.md](modelos.md) |
| `MargemFimSeco` | `0.08` | Quanta semelhança de timbre (ECAPA) o `EvitarFimSeco` aceita perder por um fim macio |
| `MelodiaDoAtor` | `false` | Com `SementesPorFala` acima de 1, a escolha da semente pesa também a melodia: fica a fala de faixa de tom (semitons entre os percentis 10 e 90) mais perto da fala do ator, no modo de uma voz por personagem. Na v23 a lib tinha 5,9 st, o ator 8,2 e a profissional 9,7. Efeito não medido; em teste |
| `EscalaMelodia` | `30` | Com `MelodiaDoAtor`, quantos semitons de diferença de faixa de tom valem 1 de semelhança de timbre |
| `IdadeNaVoz` | `true` | Com voz por personagem, põe na instrução a faixa de idade do ator (`teenager`, `young adult`, `middle-aged`, `elderly`; até 20, 35 e 55 anos), pela idade mediana que o modelo de idade e gênero do `dublador` estima nas falas dele. Sem ela, o Hal do Malcolm (estimado em 62 anos) saía com voz jovem e a estagiária (24) com voz velha. Medido: o OmniVoice quase ignora a faixa ("male" 29 anos estimados, "elderly" 38; voz feminina 30–32 em todas); quem aproxima a idade é `AmostrasPorTimbre` |
| `AmostrasPorTimbre` | `1` | Com voz por personagem, gera essas amostras para cada um na instrução escolhida (gênero, idade, tom), com sementes diferentes, e fica com a de idade estimada mais perto da do ator (sem idade, a de ECAPA mais perto da voz original), sem trocar o gênero nem se afastar do tom; não clona o ator. `1` = só pelo tom. Medido com 6: a idade da amostra muda, mas não passa para as falas clonadas (o Hal, de 63 anos, fica em 29) e a "mesma voz" cai um pouco; por isso o padrão é 1 |
| `ConverterTimbre` | `Desligada` | Com voz por personagem, aproxima a voz brasileira do timbre do ator pelo conversor do serviço (`POST /timbre`, OpenVoice V2; instalação na seção 3), com a fala mais longa de 3 a 10 s dele como referência, sem clonar o ator. `Amostra`: converte só a amostra de cada personagem (as falas clonam a convertida; efeito não medido). `Falas`: converte cada fala clonada (bancada de 6 personagens do Malcolm: ECAPA com o ator −0,01 → 0,12, Hal 29 → 39 anos estimados, sotaque mantido; UTMOS 3,96 → 3,42 e "mesma voz" 0,72 → 0,64). Desligada até a escuta do usuário |
| `ForcaTimbre` | `0.3` | Quanto o conversor muda o timbre (`tau` do OpenVoice; menor muda menos) |
| `SotaqueNaInstrucao` | `false` | Põe `portuguese accent` na instrução das vozes da dublagem para português. Os sotaques do OmniVoice são para texto em inglês e o usuário ouviu o sotaque oscilar; sem ele, a semelhança entre falas da mesma voz subiu de 0,54 para 0,58 na bancada. Com `Emocao` ligada, o sotaque continua (o adaptador foi treinado com ele) |
| `IgualarTimbre` | `true` | Em faixa com canal central (filmes), equaliza a voz dublada pelo espectro da voz original (bandas até 3 kHz, até ±6 dB): a voz gerada tinha grave de mais e presença de menos ("parece falando no microfone") |
| `TimbrePorPersonagem` | `false` | Com o fundo separado e vozes por personagem, equaliza cada personagem pelo que a voz original dele difere do filme a mais que a dublada (espectros normalizados em 300–3000 Hz, bandas até 6 kHz, até ±9 dB, só com 5 s de fala ou mais), somado à equalização do filme: a Kelly dublada tinha 10 a 12 dB a menos de grave que a atriz e o Hal 5 dB a menos de agudo. Personagem que fala por aparelho (seção 4.10) leva o filtro do aparelho no lugar desta equalização |
| `AbaixarFundoNaFala` | `true` | Abaixa um pouco o fundo enquanto a dublagem fala (compressor leve disparado pela voz: ~2 dB, como a dublagem profissional) |
| `PastaCache` | nulo (pasta temporária) | Cache das vozes geradas (e, em `avaliacao/`, das medidas da avaliação e da voz do ator separada) |

**`Transcritor:Dublagem:Avaliacao`** (4.10, item 8)

| Chave | Padrão | O que é |
|---|---|---|
| `Ligada` | `true` | Mede cada dublagem. Desligada, a dublagem sai sem notas e com `.revisar` no nome |
| `Tentativas` | `3` | Tentativas automáticas, contando a primeira dublagem (de 1 a 3; mais que 3 vale 3); para antes se a refeita não tiver menos falas graves, nem nota geral 0,1 acima da melhor, nem alguma fala melhor que a melhor versão dela |
| `NotaMinima` | `8` | Nota mínima de emoção (na média e em cada fala) para a aprovação completa, quando há um modelo de emoção validado registrado. As outras notas não reprovam: a liberação é pelos problemas graves (`docs/modelos.md`) |
| `AvaliadorUrl` | `http://localhost:8005` | Serviço do medidor (docker/avaliador: UTMOS e medidas do sinal) |
| `ConteinerAvaliador` | `avaliador` | Contêiner do medidor, ligado só ao avaliar e desligado sem uso; vazio: a lib só chama |
| `Timeout` | `00:02:00` | Tempo máximo de um pedido (o 1º inclui carregar o UTMOS) |
| `Margem` | `0.15` | Segundos de áudio antes e depois de cada fala no trecho medido |

## 7. Cache

- Resultados de arquivo: um JSON por chave em `%LOCALAPPDATA%\Transcritor\cache`. A chave junta o hash do arquivo, o
  modelo, o vocabulário e as versões da montagem, do reparo de trechos, da correção (e da conferência no áudio), da tradução e da análise; trocar modelo ou prompt gera
  resultado novo.
- Palavras: `palavras.json` na mesma pasta.
- Para limpar: apague a pasta (os serviços refazem tudo na próxima vez).

## 8. GPU e memória

- Os três serviços dividem a GPU. Com 12 GB: tempo real + tradução 4b cabem juntos; os modelos de 12b do arquivo não
  cabem junto com o tempo real, e por isso a lib dá a vez a um de cada vez (abaixo).
- No processamento de arquivo, cada etapa tira o seu modelo da GPU antes da próxima (`DescarregarModelosEntreEtapas`,
  ligada): o Whisper sai depois da transcrição, o modelo da correção depois das propostas (a correção roda em duas
  fases: primeiro o modelo propõe as trocas de todas as frases, depois o Whisper confere cada uma no áudio), o da
  tradução depois da tradução. Antes de cada etapa, a lib também tira o modelo do outro serviço (o Whisper antes das
  etapas do Ollama e vice-versa), mesmo que ele tenha ficado na GPU de outra execução. Assim o Whisper (~3,9 GB) e um
  modelo de 8 GB do Ollama não disputam a placa.
- O Ollama tira o modelo na hora (`keep_alive` 0) e o Speaches também (`DELETE /api/ps`, ~0,4 s). No Speaches 0.8
  original esse comando trava o serviço; por isso o projeto usa uma imagem própria, a 0.8.3 com uma linha corrigida
  (`docker/speaches/Dockerfile`, construída pelo `preparar-ambiente.ps1`). A lib só manda o comando quando o `/health`
  do Speaches traz o cabeçalho `X-Transcritor-Descarregar` dessa imagem; com a original, espera o tempo ocioso
  (`WHISPER__TTL`) por até `EsperaDescarregarTranscricao`.
- Fora disso, os modelos descarregam sozinhos (Ollama: 10 min; Speaches: 5 min, `WHISPER__TTL`). A 1ª chamada depois
  disso é mais lenta (carga do modelo: ~5–9 s o Whisper, ~4 s um modelo de 4 GB do Ollama).
- Na dublagem (4.10) a voz (`dublador`, OmniVoice) entra depois do Ollama e do separador saírem da GPU, e sai antes de
  o Ollama voltar para encurtar a tradução; a VRAM dela ainda não foi medida (`docs/modelos.md`). Na avaliação,
  depois da mídia gravada e com a voz já fora da GPU, entram um de cada vez: o separador, o medidor (`avaliador`,
  UTMOS, ~0,5 GB medido), o `dublador` (gênero e timbre), o Speaches (transcrição) e o
  `gemma3:12b` (sentido); cada um sai antes do próximo entrar.
- O WhisperLiveKit (tempo real) segura ~2 GB enquanto está de pé, com ou sem sessão: carrega o modelo ao subir e não
  solta mais (reiniciar não adianta, ele carrega de novo). Por isso ele fica parado e a lib o liga só quando uma
  sessão abre (`GerenciadorTempoReal`, abaixo). Para liberar tudo na hora: `liberar-gpu` (seção 4.9).
- **Uma coisa por vez na GPU da máquina** (`CoordenarGpu`): o descarregar acima vale dentro de uma execução. Duas
  execuções ao mesmo tempo, ou o tempo real no ar, punham dois modelos na placa e o Docker Desktop travou (2026-11-24: o
  Whisper de uma execução, o `translategemma:12b` de outra e o WhisperLiveKit). Agora a vez fica num arquivo de trava,
  `%LOCALAPPDATA%\Transcritor\gpu.lock`, e o sistema solta a trava se o processo morrer:
  - **arquivo:** cada etapa que carrega modelo (transcrição, correção, tradução, análise) pega a vez e a solta no fim,
    já com o modelo fora da GPU. Outra execução espera (progresso `AguardandoGpu`, com quem está com a vez). Com a vez
    na mão, se o contêiner `whisperlivekit` estiver no ar sem sessão, a lib o para (`PararTempoRealDuranteArquivo`);
  - **tempo real, com prioridade:** a sessão pede a vez (byte 1048577) e a pega assim que a etapa em andamento acaba;
    nenhuma etapa nova começa enquanto houver sessão aberta ou pedido. Enquanto espera, a sessão emite `Aguardando`
    ("Esperando a vez na GPU: …") e não captura áudio. Uma etapa longa faz a sessão esperar: a tradução de um filme de
    2 h é uma etapa de ~25 min;
  - **liga e desliga:** com a vez, se o WhisperLiveKit estiver parado, a sessão liga o contêiner e espera ele aceitar
    conexão (medido em 2026-11-25: ~33 s até a primeira palavra; ele carrega o modelo ao subir). Quando a última sessão
    do programa fecha, a vez é solta na hora e o contêiner é desligado 5 min depois (`DesligarAposOcioso`), se nenhuma
    sessão abrir antes. Testado com dois processos: o arquivo esperou a sessão de `simular` fechar e seguiu;
  - no Windows a trava é por handle, então vale também entre o tempo real e o arquivo no mesmo programa;
  - outro programa que use o Speaches ou o Ollama sem a lib (ex.: um script de dublagem) não entra na fila sozinho.
    Para entrar, ele trava 1 byte na posição 1048576 (1 MiB) do mesmo arquivo enquanto usa os serviços. Em Python:
    `f = open(caminho, "a+b"); f.seek(1 << 20); msvcrt.locking(f.fileno(), msvcrt.LK_LOCK, 1)`; para soltar, fechar
    o arquivo (testado: o Cli esperou a vez até o script soltar). A linha 1 do arquivo diz quem está com a vez; o
    script pode escrever ali o nome dele depois de travar, senão o aviso mostra o último dono gravado.
- **Ollama compartilhado** (desde 2026-12-03): fica no ar para a lib e outros programas (projeto compose `ollama`); sem
  modelo carregado ele não ocupa a GPU, e a lib tira o modelo na hora (`keep_alive` 0) antes de outra etapa usar a placa.
- **Contêineres sob demanda** (`Transcritor:Conteineres`): Speaches e separador ficam parados, sem ocupar GPU
  nem memória da VM do WSL (parados com o modelo fora da GPU, ocupavam ~0,8, ~0,3 e ~0,7 GB de RAM). A lib liga o
  contêiner na primeira chamada ao serviço e espera ele responder: medido em 2026-11-25, 6–17 s o Speaches, 8–17 s o
  Ollama e 4–6 s o separador (a 1ª subida depois de um tempo é a mais lenta), mais a carga do modelo. Depois de 5 min
  sem uso de nenhum programa (`DesligarAposOcioso`) ele é desligado, se foi a lib que o ligou (o que já estava no ar
  quando ela chegou fica no ar, desde 2026-12-11); o programa que fecha desliga na hora o que a lib ligou,
  se ninguém mais estiver usando. Por isso cada comando do Cli paga a subida dos serviços que usa (medido: ~16 s num
  áudio curto com tradução, 65,8 s contra 49,7 s com tudo no ar). Um programa só
  desliga um contêiner se nenhum outro programa da máquina estiver usando nem tiver usado nos últimos 5 min (marcas em
  `%LOCALAPPDATA%\Transcritor\conteineres`). Chamadas que só tiram o modelo da GPU não ligam o contêiner. Se alguém
  parar o contêiner à mão no meio do uso, a próxima chamada o liga de novo;
- O separador de voz (filmes) carrega o Demucs (~1,3 GB) na transcrição e a lib o tira da GPU antes do Whisper; no
  filme de 2 h o pico da GPU inteira foi 6,7 GB.
- Ver o uso: `nvidia-smi` e `docker exec ollama ollama ps`.

## 9. Problemas comuns

| Sintoma | Causa provável | Solução |
|---|---|---|
| `[FALHA] … não respondeu em http://localhost:…` | Docker Desktop fechado ou contêiner parado | Abra o Docker Desktop; `docker compose up -d` |
| `dublar` com `ConverterTimbre` falha com "conversor de timbre não instalado" (501) | Pasta do OpenVoice fora do volume do `dublador` | Seção 3, "Conversor de timbre", ou `ConverterTimbre: Desligada` |
| Risada gerada na voz dublada sem o jeito do treino (`ajustes.json` com `risadas`, mas o log do `dublador` diz `lora: false` nelas) | Imagem do `dublador` anterior a 2026-12-02, que só ligava o adaptador com emoção na instrução | `docker compose build dublador`; `docker compose up -d dublador` (seção 3) |
| Personagem de telefone ou videochamada dublado com voz de quem está na sala (`ajustes.json` sem `aparelho`) | Imagem do `dublador` anterior ao estimador de acústica (`POST /acustica` responde 404) | `docker compose build dublador`; `docker compose up -d dublador` (seção 3) |
| `ModeloNaoInstaladoException` | Modelo não baixado | Rode o comando da mensagem ou `.\scripts\preparar-ambiente.ps1` |
| Chamadas ao Ollama travam por minutos ao trocar de modelo | VM do WSL com pouca memória | `.wslconfig` com `memory=16GB` (12GB com menos de 32 GB de RAM) e `swap=4GB`; `wsl --shutdown` |
| Docker Desktop para de responder ("no route to host") num processamento longo com o WhisperLiveKit no ar | Provável: VM do WSL no limite de memória (não confirmado; aconteceu uma vez com 12 GB) | `memory=16GB` no `.wslconfig`; a lib já para o WhisperLiveKit ocioso antes de cada etapa; reinicie o Docker Desktop |
| Build do WhisperLiveKit falha ou disco cheio | Disco do Docker sem espaço (a imagem tem 22 GB) | Mova o disco do Docker (Settings › Resources › Advanced) |
| Script diz que o contêiner não enxerga a GPU | Driver antigo ou Docker sem backend WSL2 | Atualize o driver (576+); `docker run --rm --gpus all ubuntu nvidia-smi` deve funcionar |
| Porta 8000, 8001, 8005 ou 11434 já em uso | Outro programa (ex.: um Ollama instalado no Windows) | Feche o outro programa ou mude a porta no `docker-compose.yml` (11434: `docker/ollama/docker-compose.yml`) e no `appsettings.json` |
| Tradução falha com "Ollama não respondeu" e `docker ps` não mostra o `ollama` | O Ollama compartilhado foi parado (a lib não o liga) | `docker compose -f docker/ollama/docker-compose.yml up -d` |
| `docker compose -f docker/ollama/docker-compose.yml up -d` diz que o nome `ollama` já está em uso | Contêiner `ollama` antigo, do tempo em que era serviço do projeto `transcritor` | `docker rm ollama` (os modelos ficam na pasta `D:\Projetos\ollama\models`, fora do contêiner; o volume antigo `transcritor_ollama`) e rode de novo |
| Frase repetida várias vezes no JSON, com início = fim | Alucinação do Whisper na transcrição longa | Já tratado com `RepararTrechosSuspeitos=true` (padrão); se sobrar, apague o cache do arquivo e rode de novo |
| Transcrição para de responder depois de descarregar o Whisper à mão | `DELETE /api/ps/...` trava o Speaches 0.8 original | `docker restart speaches`; use a imagem do projeto (`docker compose build speaches`; `docker compose up -d speaches`) |
| Tempo real começa em inglês na fala em português (ou o contrário) | Detecção automática, decidida nos 2 primeiros segundos de fala | `--idioma pt` |
| Tempo real em outro idioma (ex.: espanhol) | WhisperLiveKit sem o arquivo corrigido montado | `docker compose up -d whisperlivekit` (o `docker-compose.yml` monta `docker/whisperlivekit/align_att_base.py`) |
| Ollama "não respondeu dentro do tempo limite" ou Docker Desktop respondendo "500 Internal Server Error" | Dois modelos na GPU ao mesmo tempo: outro programa usando o Speaches ou o Ollama, ou o tempo real no ar | A lib já espera a vez e para o tempo real ocioso (seção 8); veja se outro programa está usando os serviços. Docker travado: reinicie o Docker Desktop |
| Sessão de tempo real fica em "Esperando a vez na GPU" | Um arquivo está no meio de uma etapa (a tradução de um filme leva ~25 min) | Espere a etapa acabar, ou pare o processamento do arquivo (ele continua do cache depois) |
| Sessão de tempo real falha com "foi ligado mas o WhisperLiveKit não aceitou conexão" | O contêiner subiu mas não carregou o modelo a tempo | `docker logs whisperlivekit`; aumente `TempoMaximoSubida` na 1ª vez (baixa o modelo) |
| `dublar` sem diferença de emoção na voz (relatório com `emocao`, mas as falas soam neutras) | Adaptador de emoção não instalado no serviço (ele é treinado aqui, não baixado) | `docker logs dublador` deve mostrar "Adaptador de emoção …"; treine e instale pelo `scripts/treino/emocao/README.md` e recrie o contêiner (`docker compose up -d dublador`) |
| `dublar` grava `….revisar.mkv` e sai com código 3 | A avaliação não liberou (notas abaixo de 8, problema grave ou fidelidade sem conferir) ou o medidor não respondeu | Veja o motivo no fim da saída e as notas e medidas de cada fala no `.avaliacao.json`; ouça as falas reprovadas. Medidor fora do ar: `docker compose up -d avaliador` e `docker logs avaliador`. "Fidelidade não conferida": o Speaches precisa estar no ar |
| Filme dublado transcrito na língua errada | A lib pega a 1ª faixa de áudio sem `--idioma` | `--idioma en` (ou `pt`) escolhe a faixa marcada com esse idioma |
| Trecho longo de filme sem nenhuma fala no JSON, ou "no, no, no…" repetido | Loop do Whisper ou janela com música tratada como sem fala | Já tratado com `SegundosPorPedaco=30` (padrão); se aparecer com `0`, volte ao padrão |
| Filme 5.1 falha com "O Separador de voz não respondeu" | Contêiner `separador` não instalado (`-SemSeparadorVoz`) ou `Transcritor:Conteineres:Gerenciar` desligado com ele parado | `docker compose up -d separador`, ou `"SepararVoz": "Nunca"` no `appsettings.json` |
| "Não foi possível ligar o contêiner …" ou "foi ligado, mas o serviço não respondeu" | Contêiner não criado (o script não rodou), Docker Desktop fechado ou serviço lento na 1ª subida | `.\scripts\preparar-ambiente.ps1`; `docker logs <contêiner>`; aumente `TempoMaximoSubida` |
| Primeira chamada demora 5–20 s a mais | O contêiner estava parado e a lib o ligou (seção 8) | Normal. Para deixar sempre no ar: `"DesligarAposOcioso": null` em `Transcritor:Conteineres` (nunca desliga) |
| Filme 5.1 transcrito quase vazio | Diálogo fora do canal central (mixagem rara) | `UsarCanalCentral=false` |
| Palavra repetida dezenas de vezes até o fim de um trecho ("peraí, peraí, …") e o resto da fala sumiu | O Whisper esticou uma repetição real (loop) | Já tratado: o pedaço é refeito com temperatura maior. Se sobrar, apague o cache do arquivo e rode de novo (sai diferente) |
| Arquivo em inglês volta traduzido para o português (ou o contrário) | Detecção errada do Whisper com sotaque | Já tratado com `ConferirIdioma=true` (padrão); se sobrar, `--idioma en` |
| Muitas palavras erradas no microfone | Ruído, música, várias vozes, microfone baixo | `captura` para ver o nível; `--idioma pt`; `--contexto` com nomes |
| Nada aparece no `sistema` | Nada está tocando (o Windows não manda áudio no silêncio) | Toque algo; confira o dispositivo de saída padrão |
| `Não foi possível iniciar a captura` | Microfone ausente ou bloqueado | Windows › Privacidade › Microfone; dispositivo padrão de gravação |
| PowerShell não roda o script | Política de execução | `powershell -ExecutionPolicy Bypass -File .\scripts\preparar-ambiente.ps1` |

## 10. Atualizar

```powershell
git pull
```
```powershell
.\scripts\preparar-ambiente.ps1
```
O script baixa modelos novos que a atualização exigir e reconstrói o que mudou. Resultados em cache feitos com
modelos ou prompts antigos são refeitos automaticamente na próxima vez.
