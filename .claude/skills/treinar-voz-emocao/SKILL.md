---
name: treinar-voz-emocao
description: Treinar (ou retreinar) o adaptador de emoção da voz da dublagem da transcritor-lib — LoRA do OmniVoice pt-BR com as falas da dublagem brasileira dos títulos DUAL de dados/videos, etiquetadas pelo gemma3:12b — e decidir se adota. Use quando o usuário reclamar que a voz dublada "não tem expressão", "parece só lendo", grito/choro/sussurro sem emoção, pedir para treinar, ajustar ou medir a emoção da voz, acrescentar filmes ao treino, mudar as etiquetas de emoção, ou mexer em scripts/treino/emocao, docker/dublador/lora.py, docker/dublador/curva.py ou OpcoesDublagem.Emocao — inclusive o adaptador que recebe a curva/ritmo do ator (v12, v13; a parte de prosódia e o juiz ficam na skill transferir-prosodia).
---

# Treino de emoção da voz (OmniVoice + LoRA)

Fale em português do Brasil. Leia `references/licoes.md` antes de começar: lá estão as armadilhas já pagas. Os scripts
e o passo a passo com os comandos estão em `scripts/treino/emocao/README.md`; esta skill diz **por que** cada passo é
assim e como decidir.

## Regras do projeto que valem aqui

- **Treinar antes de baixar:** o modelo é o mesmo que a dublagem já usa (`edwixx/omnivoice-brpt-v15`); nada novo é
  baixado. Se faltar algo (pacote, modelo), peça permissão com nome, origem e tamanho.
- **Caber em 12 GB** junto com o resto, e a GPU só quando ninguém mais estiver usando: siga a skill `gpu-compartilhada`.
- **Nunca** use `dados/gravacoes` (voz do usuário) nem como dado nem como referência de voz.
- Dados e adaptadores ficam em `dados/treinos/omnivoice/<versão>/` (índice em `dados/treinos/LEIAME.md`) (fora do Git). Só scripts, docs e números vão para o commit.
- Não escreva número que não mediu: "não medido".

## O fluxo

1. **Dados** — faixa PT-BR (dublagem brasileira) de cada título DUAL, **sem a mídia de teste da dublagem**
   (Malcolm S01E01): treinar nela vaza a resposta para a medição. Transcrição pela lib (`--idioma pt`), canal central,
   voz separada pelo Demucs **a 24 kHz** (`preparar.py`), recorte por frase com confiança ≥ 0,55 e 1–15 s, **terminando em
   silêncio** (só esses viram alvo: recorte cortado na voz ensina a terminar seco).
2. **Etiquetas** — desde a 2ª rodada, a emoção vem do áudio (`rotular_audio.py`, emotion2vec+; `treinar.py --rotulos
   audio`): rótulo do texto ensina a emoção pelas palavras. A entrega (grito, sussurro) continua a do `etiquetar.py`: emoção (neutral, happy, sad, angry, scared, surprised) + entrega (normal, shouting,
   whisper) por fala, com o texto, 3 vizinhas de cada lado e volume/tom relativos ao normal da voz. Leia uma amostra
   das etiquetas antes de treinar (ex.: 30 falas com emoção e 30 neutras, com o texto): etiqueta ruim ensina errado.
3. **Treino** — sempre com `--sem-condicao 0.1` (o adaptador fica ligado no ramo sem condição do CFG na geração) e
   `--por-classe` para a classe grande não abafar as outras. `treinar.py --teste 20` primeiro (pico de VRAM e s/passo); depois o treino. Cada amostra imita o
   pedido da dublagem: referência neutra de **outra fala da mesma voz** (ECAPA ≥ 0,6) + alvo com emoção + instrução
   `portuguese accent, <emoção>[, <entrega>]`; a perda só no alvo. Registre: pares, distribuição das etiquetas, perda
   de avaliação antes/depois, pico de VRAM, tempo.
4. **Servidor** — copie `passo-N/` para o volume `transcritor-dublador-hf` (`/root/.cache/huggingface/emocao/vN`),
   `DUBLADOR_LORA` no compose, imagem com `lora.py`. Modo `emocao` (padrão): o adaptador só liga nas falas com
   etiqueta; as neutras saem iguais a antes.
5. **Bancada** — toda voz gerada para número passa por `juiz.bancada` (skill `transferir-prosodia`) e a média é só das
   aprovadas; `bancada_atuacao.py` (11 tipos, fora do treino) e `bancada_prosodia.py`/`auditoria_emocao.py` já fazem.
   O `bancada.py` roda no contêiner com os passos salvos (`--guardar`) contra a versão sem adaptador; julgue as vozes
   que ele grava com `gerar_com_juiz.py` (braço só de juiz) antes de concluir. Timbre (ECAPA com a
   amostra) não pode cair; tom das falas com etiqueta menos o das neutras deve ir na direção da emoção (raiva e
   alegria acima, tristeza abaixo). O emotion2vec na voz gerada quase não acha emoção: não decida por ele.
6. **Medir antes de adotar** (skill `avaliar-dublagem`, mesmos 10 min do Malcolm S01E01, `dublar ... --emocao`
   contra a rodada sem):
   - erro de palavras da voz nos 3 primeiros minutos (transcrição da faixa dublada x textos do relatório): **não pode
     piorar**;
   - mesma voz entre falas do mesmo personagem (impressão ECAPA das falas dubladas: semelhança média dentro do
     personagem, com e sem emoção);
   - tom da fala x original (`medir.py`, hoje r 0,63; profissional 0,72) e volume;
   - quantas falas ganharam etiqueta e quais (o relatório `.dublagem.json` traz `emocao`): confira as de grito e choro
     no vídeo (`quadros.py`/`pontos.py`).
   Depois mande para o usuário ouvir: a página fala a fala (original em inglês e as versões em ordem sorteada) e 3 min
   com e sem emoção, dizendo os tempos das falas com emoção.
7. **Decidir e registrar** — `docs/modelos.md` (tabelas "em uso"/"testados", VRAM, data no topo), `docs/dublagem.md`,
   manual (seções 4, 5 e 6), `appsettings.json` (`Emocao`), README se mudar o uso do modelo; adote (padrão ligado) só
   se as réguas não pioraram e o usuário ouviu. Commit com os números no corpo.

## Ao terminar

Limpe (CLAUDE.md, "Como trabalhar"): ao fim de cada rodada, rode `.\scripts\checar-espaco.ps1`, deixe o que a rodada criou na pasta do assunto dentro de `dados\` (ver `docs/manual.md`, seção 3, "A pasta dados"), remova os contêineres parados e as imagens de teste daquela rodada e liste ao usuário o que sobrou e quanto ocupa; apagar o que custa horas para refazer, ou um modelo, continua pedindo o OK dele. Cada rodada fica em `dados\treino\emocao-vN`.
Avise a sessão que esperava a GPU ("GPU livre"), apague de `dados/treinos/omnivoice/<versão>/lora/` os passos que não vão ser usados
e acrescente em `references/licoes.md` o que pouparia tempo na próxima vez.
