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

### 3. Encaixe no tempo sem acumular atraso

- A voz é gerada com `duration` = tempo da fala natural ÷ aceleração necessária (nunca acima de `AceleracaoMaxima`).
- Pode começar até 0,2 s antes e invadir a pausa seguinte; o atraso de uma frase **nunca passa** para as seguintes:
  se ainda não couber, a frase seguinte começa no seu horário e a anterior é acelerada até o limite duro
  (`AceleracaoLimite`, proposta 1,3×) e, por último, cortada no fim com fade (registrado no relatório).
- Relatório por frase: aceleração, atraso, corte — para achar os pontos ruins sem ouvir 6 h.

### 4. Voz

- Padrão: voz criada pelo modelo pela instrução (`InstrucaoVoz`), sem clonar ninguém.
- Opcionais: clonar um trecho do próprio áudio (`--voz-original`), um WAV dado (`--voz`) ou cada fala do próprio trecho
  original (`--voz-por-frase`, filmes com vários falantes) — todos levam o sotaque do original.
- Nunca clonar a voz do usuário (pedido dele).

### 4b. Frases longas em partes

Frase com mais de 6 s é dublada em partes de ~3 s, cortadas nas vírgulas, fins de oração e pausas de 0,3 s+ do
original (nenhuma parte com menos de 1,5 s); o `gemma3:12b` corta a tradução nos mesmos pontos e a divisão só vale se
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

## Próximo: emoção na voz (planejado, não feito)

O OmniVoice só aceita na instrução gênero, idade, tom, sussurro e sotaque; a emoção vem só da amostra clonada, e a
amostra de cada personagem é neutra. Escuta do usuário (2026-11-26): "as vozes não têm expressão, parece que só estão
falando". Regra do projeto: treinar um modelo que já usamos antes de baixar outro, e caber nos 12 GB da GPU.

- **Modelo:** o próprio OmniVoice (0,6B), com o código de treino que vem no pacote (`omnivoice.training`); a instrução
  no treino é texto livre, então dá para ensinar etiquetas de emoção ("angry", "sad", "shouting"...). Na geração a
  biblioteca só aceita as etiquetas dela: o servidor passaria a instrução sem esse filtro. LoRA para caber em 12 GB
  (pico de VRAM: não medido); a GPU fica só com o treino. Na dublagem nada muda (~2,2 GB).
- **Dados:** os títulos DUAL de `dados/videos` (Malcolm S01E01–04, Mortal Kombat 2, Superman, Truque de Mestre 3,
  Quando o Céu se Engana): canal central das duas faixas (dublagem brasileira e original em inglês), transcrito e
  recortado por frase. Ficam locais.
- **Etiquetas:** emoção de cada fala pelo `gemma3:12b` (texto e frases vizinhas) junto com o volume e o tom medidos
  no áudio; na dublagem, a mesma etiqueta vai na instrução de cada fala. Nenhum modelo novo.
- **Medida antes de adotar:** WER (não pode piorar), mesma voz entre falas e escuta do usuário num trecho de filme.
- Alternativa avaliada e deixada de lado: Chatterbox multilingual (MIT, pt-BR; treino LoRA pede 16 GB segundo a
  comunidade, não medido) e IndexTTS2 (separa emoção da voz, mas não fala português).

## Fora do escopo

Player, escolha de faixa na tela, edição manual das falas (é do projeto de interface).
