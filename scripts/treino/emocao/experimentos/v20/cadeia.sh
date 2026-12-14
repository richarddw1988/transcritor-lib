#!/bin/bash
# v20: LoRA do v17 + sussurro real com a referência sussurrada da lib. Cada etapa pula se já terminou (retomar = rodar de novo).
R=/f/Projeto/transcritor-lib; D=$R/dados/treinos/omnivoice/v20; PY=$R/.venv-medidas/Scripts/python; W=F:/Projeto/transcritor-lib/dados/treinos/omnivoice; WT=F:/Projeto/transcritor-lib/dados/worktrees/v53vn1
cd $D; export MSYS_NO_PATHCONV=1 PYTHONIOENCODING=utf-8; log(){ echo "$(date '+%F %T') $*" >> cadeia.log; }; IMG=transcritor/dublador:omnivoice-0.2.4
M=(-e HF_HUB_OFFLINE=1 -v transcritor-dublador-hf:/root/.cache/huggingface -v "$W/v20:/v20" -v "$W/v8:/v8:ro" -v "$W/v17:/v17:ro" -v "$WT/scripts/treino/emocao:/s:ro" -v "$WT/docker/dublador:/app:ro")
mkdir trava 2>/dev/null || { log "já há uma cadeia (apague trava/ se não houver)"; exit 1; }; trap "rmdir $D/trava" EXIT
until [ "$(docker inspect -f '{{.State.Running}}' v20-voz 2>/dev/null)" != "true" ]; do sleep 10; done
docker logs v20-voz 2>&1 | tail -1 | grep -q FIM || { log "voz falhou"; exit 1; }; log "voz ok"
if [ ! -f sussurros.pt ]; then
  docker start dublador speaches >/dev/null; until curl -s localhost:8003/health | grep -q ok; do sleep 3; done
  $PY refs_sussurro.py > refs.log 2>&1; docker stop dublador speaches >/dev/null; tail -1 refs.log | grep -q FIM || { log "refs falhou"; exit 1; }; log "refs ok"
  docker run --rm --name v20-montar --gpus all "${M[@]}" --entrypoint python $IMG /v20/montar.py > montar.log 2>&1; grep -q FIM montar.log || { log "montar falhou"; exit 1; }; log "montar ok"
fi
A=(--rotulos texto --por-classe 2000 --sem-condicao 0.1 --lr 1e-4 --neutras 4 --residuo-max -10 --raiva-forte 3 2 --repetir-reforco 2 --curvas /v17/curvas --ritmo --so-pausa --peso-enfase 2.0 --pico-max -3 --so-com-curva --qualidade /v17/sem_qualidade --pares-extras /v20/sussurros.pt --repetir-extras 2 --inicial /v17/lora_r/passo-500)
if [ ! -f teste.ok ]; then
  docker run --rm --name v20-teste --gpus all --shm-size 4g "${M[@]}" --entrypoint python $IMG /s/treinar.py /v20 /v20/teste "${A[@]}" --teste 20 > teste.log 2>&1 && grep -q "pico de VRAM" teste.log || { log "teste falhou"; exit 1; }; touch teste.ok; log "teste ok $(grep 'pico de VRAM' teste.log)"
fi
if [ ! -f lora/passo-1500/lora.safetensors ]; then
  docker rm v20-treino >/dev/null 2>&1; log "treino começou"
  docker run -d --name v20-treino --gpus all --shm-size 4g "${M[@]}" --entrypoint python $IMG /s/treinar.py /v20 /v20/lora "${A[@]}" --passos 1500 --guardar 500 >/dev/null
  until [ "$(docker inspect -f '{{.State.Running}}' v20-treino 2>/dev/null)" = "false" ]; do sleep 20; done; docker logs v20-treino > treinar.log 2>&1; docker rm v20-treino >/dev/null
  [ -f lora/passo-1500/lora.safetensors ] || { log "treino falhou"; exit 1; }
fi
log "fim treino"
