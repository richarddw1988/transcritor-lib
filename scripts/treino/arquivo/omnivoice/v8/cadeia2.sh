#!/bin/bash
# Depois da bancada (cadeia.sh, passo 9): as 9 risadas do Malcolm E01 na voz da lib (trilha da v33d), v7 contra v8.
D=/f/Projeto/transcritor-lib/dados/treinos/omnivoice/v8
W=F:/Projeto/transcritor-lib/dados
L=$D/cadeia.log
log() { echo "$(date '+%F %T') $*" >> $L; }
until grep -q "9\. bancada ok" $L; do
  [ $(grep -c "falhou" $L) -gt 1 ] && exit 1
  sleep 120
done
for v in "v7 /v7/lora/passo-2400" "v8_1200 /dados/lora/passo-1200" "v8_1800 /dados/lora/passo-1800" "v8_2400 /dados/lora/passo-2400"; do
  set -- $v
  [ -f $D/risadas-malcolm/risadas_$1.json ] && continue
  MSYS_NO_PATHCONV=1 docker run --rm --gpus all -v transcritor-dublador-hf:/root/.cache/huggingface \
    -v "$W/treino/emocao-v8:/dados:ro" -v "$W/treino/emocao-v7:/v7:ro" -v "$W/treino/emocao-v5:/v5:ro" \
    -v "$W/dublagens/versoes/v33d:/v33d:ro" -v "$W/treino/emocao-v8/risadas-malcolm:/saida" \
    -v "F:/Projeto/transcritor-lib/docker/dublador:/app:ro" --entrypoint python transcritor/dublador:omnivoice-0.2.4 \
    /dados/risadas_malcolm.py $1 $2 >> $D/risadas-malcolm.log 2>&1 || { log "risadas do Malcolm $1 falhou"; exit 1; }
done
log "10. risadas do Malcolm ok"
