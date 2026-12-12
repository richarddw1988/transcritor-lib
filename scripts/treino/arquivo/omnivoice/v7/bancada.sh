#!/bin/bash
D=/f/Projeto/treino-emocao-v7
until grep -q "treino saida" $D/cadeia.log; do sleep 60; done
echo "$(date) bancada começa" >> $D/cadeia.log
MSYS_NO_PATHCONV=1 docker run --rm --gpus all -v transcritor-dublador-hf:/root/.cache/huggingface \
  -v "F:/Projeto/treino-emocao-v7:/dados" -v "F:/Projeto/treino-emocao-v5:/v5:ro" \
  -v "F:/Projeto/transcritor-lib/scripts/treino/emocao:/s:ro" -v "F:/Projeto/transcritor-lib/docker/dublador:/app:ro" \
  -v "F:/Projeto/treino-emocao-v7/bancada:/saida" --entrypoint python transcritor/dublador:omnivoice-0.2.4 \
  /s/bancada.py /saida/falas.json /saida base v5=/v5/lora/passo-700 v7_600=/dados/lora/passo-600 v7_1200=/dados/lora/passo-1200 v7_2400=/dados/lora/passo-2400 \
  > $D/bancada.log 2>&1
echo "$(date) bancada saida=$?" >> $D/cadeia.log
