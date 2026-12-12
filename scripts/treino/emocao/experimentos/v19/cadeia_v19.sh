#!/bin/bash
# v19: vetor de atuação do ator (emotion2vec+ relativo ao personagem, PCA 8, por trecho; emo_pca.py) no lugar do rótulo.
# + canal do progresso = vogal esticada do ator (curvas.alongamentos, --alonga). Treino de 1500 passos (guarda 500, 1000, 1500), depois o juiz nas 15 falas do Thunderbolts em cada passo.
R=/f/Projeto/transcritor-lib; D=$R/dados/treinos/omnivoice/v19; P=$R/dados/testes/regua/conjunto; PY=$R/.venv-medidas/Scripts/python
W=F:/Projeto/transcritor-lib/dados/treinos/omnivoice; S=.claude/skills
log() { echo "$(date '+%F %T') $*" >> $D/cadeia.log; }
cd $R
# $1 = adaptador de partida: "v17" (lora_r/passo-500) ou "v18_<passo>" (v18/lora/passo-<passo>, já com qualidade e
# alongamento, que então continuam como entrada)
BASE=${1:-v17}
if [ "$BASE" = v17 ]; then INICIAL=/v17/lora_r/passo-500; EXTRA=(); else INICIAL=/v18/lora/passo-${BASE#v18_}; EXTRA=(--qualidade /v18/qualidade --sem-qualidade 0.2 --alonga /v18/alonga); fi
curl -s localhost:11434/api/ps | grep -o '"name":"[^"]*"' | cut -d'"' -f4 | while read m; do curl -s localhost:11434/api/generate -d "{\"model\":\"$m\",\"keep_alive\":0}" >/dev/null; done
docker stop dublador speaches >/dev/null 2>&1
log "v19 treino (partida $BASE)"
MONTA=(-v transcritor-dublador-hf:/root/.cache/huggingface -v "$W/v8:/dados:ro" -v "$W/v17:/v17:ro" -v "$W/v18:/v18:ro" -v "$W/v19:/v19"
  -v "F:/Projeto/transcritor-lib/scripts/treino/emocao:/s:ro" -v "F:/Projeto/transcritor-lib/docker/dublador:/app:ro")
ARGS=(/s/treinar.py /dados --rotulos texto --por-classe 2000 --sem-condicao 0.1 --lr 1e-4 --excluir sorveteiro thunderbolts_TESTE
  --neutras 4 --residuo-max -10 --sons /dados/risadas --raiva-forte 3 2 --repetir-reforco 2 --curvas /v17/curvas
  --ritmo --so-pausa --peso-enfase 2.0 --pico-max -3 --so-com-curva --emo /v19/emo --emo-sem-rotulo --sem-emo 0.2 "${EXTRA[@]}"
  --inicial $INICIAL)
MSYS_NO_PATHCONV=1 docker run -d --name treino-v19 --gpus all --shm-size 4g "${MONTA[@]}" --entrypoint python \
  transcritor/dublador:omnivoice-0.2.4 "${ARGS[0]}" "${ARGS[1]}" /v19/lora "${ARGS[@]:2}" --passos 1500 --guardar 500 >/dev/null
until [ "$(docker inspect -f '{{.State.Running}}' treino-v19 2>/dev/null)" = "false" ]; do sleep 30; done
docker logs treino-v19 > $D/treinar.log 2>&1; docker rm treino-v19 >/dev/null
[ -f $D/lora/passo-1500/lora.safetensors ] || { log "v19 treino falhou"; exit 1; }
for p in 500 1000 1500; do
  MSYS_NO_PATHCONV=1 docker run --rm -v transcritor-dublador-hf:/hf -v "$W/v19/lora/passo-$p:/de:ro" alpine sh -c "mkdir -p /hf/emocao/v19_$p && cp /de/* /hf/emocao/v19_$p/"
done
log "v19 treino fim"
for p in 500 1000 1500; do
  printf 'services:\n  dublador:\n    environment:\n      DUBLADOR_LORA: /root/.cache/huggingface/emocao/v19_%s\n    volumes:\n      - ./docker/dublador:/app:ro\n' $p > $P/compose.bancada.yml
  docker stop dublador >/dev/null 2>&1
  docker compose -f docker-compose.yml -f dados/testes/regua/conjunto/compose.bancada.yml create dublador >/dev/null 2>&1
  docker start dublador speaches >/dev/null
  until curl -s localhost:8003/health | grep -q ok; do sleep 3; done
  log "juiz v19_$p"
  $PY -X utf8 $S/transferir-prosodia/scripts/gerar_com_juiz.py $P/roteiro_v19_$p.json > $P/v19_$p.log 2>&1 && log "juiz ok v19_$p" || log "juiz erro v19_$p"
done
docker stop dublador speaches >/dev/null; docker compose create --force-recreate dublador >/dev/null 2>&1
log "v19 fim"
