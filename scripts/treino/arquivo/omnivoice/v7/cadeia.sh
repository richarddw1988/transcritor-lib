#!/bin/bash
# Cadeia do adaptador v7: espera as duas etiquetas (gemma e emotion2vec), libera a GPU e treina.
D=/f/Projeto/treino-emocao-v7
L=$D/cadeia.log
echo "$(date) esperando etiquetas" >> $L
while tasklist //FI "PID eq 70704" | grep -q python; do sleep 60; done
echo "$(date) gemma terminou" >> $L
while docker ps --format '{{.Image}}' | grep -q 'separador:demucs'; do sleep 60; done
echo "$(date) emotion2vec terminou: $(ls $D/falas/*.emo2vec.json | wc -l) emo2vec, $(ls $D/falas/*.rotulos.json | wc -l) rotulos" >> $L
docker stop ollama >> $L 2>&1
ARGS="--rotulos audio --por-classe 2000 --sem-condicao 0.1 --lr 2e-4 --excluir sorveteiro thunderbolts_TESTE --neutras 2"
MSYS_NO_PATHCONV=1 docker run --rm --gpus all --shm-size 4g -e PYTORCH_CUDA_ALLOC_CONF=expandable_segments:True \
  -v transcritor-dublador-hf:/root/.cache/huggingface -v "F:/Projeto/treino-emocao-v7:/dados" \
  -v "F:/Projeto/transcritor-lib/scripts/treino/emocao:/s:ro" -v "F:/Projeto/transcritor-lib/docker/dublador:/app:ro" \
  --entrypoint python transcritor/dublador:omnivoice-0.2.4 /s/treinar.py /dados /dados/lora $ARGS --passos 2400 --guardar 600 \
  > $D/treinar-v7.log 2>&1
echo "$(date) treino saida=$?" >> $L
