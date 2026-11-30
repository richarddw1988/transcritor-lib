# Modelos treinados aqui (índice de todos os treinos)

Tudo o que a transcritor-lib treinou na própria máquina (RTX 3060 12 GB), com os dados, o código, onde estão os pesos,
o resultado medido e a decisão. Nenhum treino usa a voz do usuário (`dados/gravacoes`) e nenhum dado sai da máquina.
Os modelos baixados (Whisper, OmniVoice, Ollama, Demucs…) não estão aqui: o `scripts/preparar-ambiente.ps1` os baixa;
a lista está em [docs/modelos.md](../docs/modelos.md).

| Treino | Para quê | Código | Pesos | Situação |
|---|---|---|---|---|
| Estimador de acústica v1 (2026-11-30) | achar quem fala por telefone ou computador (cortes de grave e agudo na mistura original) | [scripts/treino/acustica](../scripts/treino/acustica/README.md) | `docker/dublador/acustica/modelo.pt` (4,9 MB, no Git, vai na imagem do dublador) | **em uso** (`POST /acustica`, ligado sempre que o serviço o tem) |
| Estimador de acústica v2, v3_sala, v3_bandas (2026-11-30) | tentar medir também sala e timbre | idem | fora do Git: `F:\Projeto\backup-modelos\acustica` | não adotados |
| Adaptador de emoção v4 (2026-11-28) | emoção (raiva, tristeza, grito, sussurro…) na voz da dublagem | [scripts/treino/emocao](../scripts/treino/emocao/README.md) | [modelos/emocao-v4](emocao-v4/README.md) (40 MB, no Git; o preparo copia para o volume do dublador) | **experimental, desligado** (`dublar --emocao`) |
| Adaptadores de emoção v1, v2, v3 (2026-11-28) | idem, receitas anteriores | idem | apagados (v4 os substituiu) | não adotados |
| LoRA do Whisper large-v3 (2026-11-26) | transcrever melhor filmes e séries | [scripts/treino](../scripts/treino/README.md) | não guardados (o volume `transcritor-treino-hf` só tem o Whisper base, 2,9 GB; refaz pelo passo a passo) | não adotado: piorou na lib |

Para guardar fora do Git (versões não usadas e cópia dos usados): `F:\Projeto\backup-modelos`, com SHA-256 de tudo.

## 1. Estimador de acústica

- **O que é:** CNN + GRU pequena (1,25 M parâmetros) que, de 1 a 4 s de áudio a 24 kHz (log-mel de 80 bandas), estima
  9 números do canal, não de quem fala: ganho em 5 bandas (60 Hz a 10 kHz, relativo a 300–1000 Hz), corte baixo e alto
  do aparelho, RT60 e nível da cauda da sala. Roda na CPU (~9 ms por fala), sem VRAM.
- **Dados (autossupervisionado, sem rótulo humano):** vozes secas do cache do OmniVoice e falas da dublagem profissional
  (canal central) de Malcolm S01E02–E04, Mortal Kombat 2, Quando o Céu se Engana e Sorveteiro; `canal.py` sorteia um
  canal (equalização, telefone, alto-falante, sala com reflexões, codec, ruído) e o alvo é o canal sorteado. Retido:
  Truque de Mestre 3 e 10% do cache. Nunca vistos: Malcolm S01E01 (validação), Welcome to Derry e Superman (teste).
- **Como treinar de novo:** `dados.py` → `treinar.py` no contêiner do avaliador (já tem torch; nada a baixar); comandos no
  README do código. Treino da v1: 30.000 passos, 47 min, pico de 1,7 GB de VRAM.
- **Resultado:** só a detecção de aparelho passou nos critérios: no Malcolm, as 5 falas da videochamada e 1 de 110 falas
  dos outros. Bandas e sala não acompanham a dublagem profissional nas cenas reais (o Demucs tira a reverberação da voz
  separada; a sala sintética não cobre a das cenas). v2 (voz separada + pares inglês × profissional) achatou as bandas;
  v3_sala deu 7 falsos alarmes em 110; v3_bandas perdeu a calibração. Números: docs/modelos.md, "Estimador de acústica".
- **Na lib:** `IEstimadorAcustica` → `POST /acustica`; o personagem com a maioria das falas cortadas leva o filtro dos
  cortes medianos (v29 do Malcolm: só a videochamada, sem falso alarme por personagem).
- **Próximo passo possível:** a queda de 3–6 kHz do som de computador não é medida (só os cortes das pontas).

## 2. Adaptador de emoção do OmniVoice (LoRA)

- **O que é:** LoRA (r 16, alpha 32) sobre `edwixx/omnivoice-brpt-v15`, a voz da dublagem, que ensina o modelo a seguir
  uma etiqueta de emoção na instrução (`portuguese accent, angry, shouting`). O serviço liga o adaptador só nas falas
  com etiqueta; as etiquetas vêm do `gemma3:12b` ao dublar.
- **Dados:** falas da **dublagem brasileira** dos títulos DUAL de `dados/videos` (voz separada pelo Demucs, recortadas
  até o silêncio depois da última palavra), cada uma com a emoção do áudio (emotion2vec+ large) e pares referência
  neutra da mesma voz → fala com emoção. v4: 9 títulos, 1.140 pares, até 500 por classe. Malcolm S01E01 fica de fora
  (mídia de teste). Os dados ficam em `dados/treino-emocao` (7,5 GB, fora do Git; refaz pelos scripts).
- **Como treinar de novo:** `preparar.py` → `rotular_audio.py` → `treinar.py --rotulos audio --por-classe 500 --lr 2e-4
  --sem-condicao 0.1` → `bancada.py`; comandos no README do código. v4: 350 passos (o treino de 700 levou 53 min, pico
  de 3,15 GB de VRAM, com o Ollama parado).
- **Histórico:** v1 (etiqueta pelo `gemma3:12b`) terminava as falas secas e as vozes soaram estranhas; v2/v3 (etiqueta
  pelo áudio) "nenhum convence"; v4 (recortes terminando em silêncio, mais 2 títulos) acabou com os cortes do fim das
  falas, a emoção "melhorou um pouco" mas "ainda não convence". Números: docs/modelos.md, "Emoção na voz" (3 rodadas).
- **Na lib:** `DUBLADOR_LORA=/root/.cache/huggingface/emocao/v4` (docker-compose.yml), `OpcoesDublagem.Emocao`.

## 3. LoRA do Whisper large-v3 (transcrição)

- **O que era:** LoRA do `openai/whisper-large-v3` com legendas SDH em inglês de um filme e 3 episódios, para fechar
  lacunas da transcrição; convertido para CTranslate2 para medir no Speaches.
- **Resultado (3 testes):** nos trechos com fala melhorou (episódio de fora 6,65% → 5,69% de erro), mas **na lib
  piorou** (episódio 8,79% → 9,99%; filme 9,49% → 15,38%) porque escreve interjeições nos trechos sem fala: no treino só
  viu trechos com fala. Português e gravações do usuário não melhoraram. Pesos não guardados.
- **Para tentar de novo:** incluir trechos sem fala (música, briga, barulho) com texto vazio, 10–20 títulos diferentes,
  medir sempre na lib inteira. Passo a passo e imagem de treino (`transcritor/treino:whisper-lora`): scripts/treino.

## Regras para um treino novo

- Antes de baixar um modelo, veja se dá para treinar um dos que já usamos (CLAUDE.md).
- Confira se cabe na GPU com os outros (12 GB; VRAM de cada um em docs/modelos.md) e use a GPU sozinho.
- Separe títulos de treino, validação e teste nunca visto; meça na lib inteira contra a linha de base, registre os
  números em docs/modelos.md (com "não medido" onde não mediu) e deixe a decisão para depois da escuta do usuário.
- Pesos adotados e pequenos vão para `modelos/` (ou para a imagem que os usa) com README, data e SHA-256; versões não
  usadas ficam fora do Git, na cópia de segurança; nada é apagado sem pedir.
