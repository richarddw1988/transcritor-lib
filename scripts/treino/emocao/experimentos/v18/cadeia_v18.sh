#!/bin/bash
# v18: v17 (passo 1500) + qualidade da voz do ator EN (incl, hnr, trem relativos ao normal do personagem) como entrada.
# + canal do progresso = vogal esticada do ator (curvas.alongamentos, --alonga). Treino de 1500 passos (guarda 500, 1000, 1500), depois o juiz nas 15 falas do Thunderbolts em cada passo.
R=/f/Projeto/transcritor-lib; D=$R/dados/treinos/omnivoice/v18; P=$R/dados/testes/regua/conjunto; PY=$R/.venv-medidas/Scripts/python
W=F:/Projeto/transcritor-lib/dados/treinos/omnivoice; S=.claude/skills
log() { echo "$(date '+%F %T') $*" >> $D/cadeia.log; }
cd $R
until [ "$(ls $D/qualidade/*.qualidade.json 2>/dev/null | wc -l)" -ge "$(ls -d $W/v17/en_voz/*/ | wc -l)" ]; do sleep 60; done
curl -s localhost:11434/api/ps | grep -o '"name":"[^"]*"' | cut -d'"' -f4 | while read m; do curl -s localhost:11434/api/generate -d "{\"model\":\"$m\",\"keep_alive\":0}" >/dev/null; done
docker stop dublador speaches >/dev/null 2>&1
log "v18 treino"
MONTA=(-v transcritor-dublador-hf:/root/.cache/huggingface -v "$W/v8:/dados:ro" -v "$W/v17:/v17:ro" -v "$W/v18:/v18"
  -v "F:/Projeto/transcritor-lib/scripts/treino/emocao:/s:ro" -v "F:/Projeto/transcritor-lib/docker/dublador:/app:ro")
ARGS=(/s/treinar.py /dados --rotulos texto --por-classe 2000 --sem-condicao 0.1 --lr 1e-4 --excluir sorveteiro thunderbolts_TESTE
  --neutras 4 --residuo-max -10 --sons /dados/risadas --raiva-forte 3 2 --repetir-reforco 2 --curvas /v17/curvas
  --ritmo --so-pausa --peso-enfase 2.0 --pico-max -3 --so-com-curva --qualidade /v18/qualidade --sem-qualidade 0.2 --alonga /v18/alonga
  --inicial /v17/lora_r/passo-500)
MSYS_NO_PATHCONV=1 docker run -d --name treino-v18 --gpus all --shm-size 4g "${MONTA[@]}" --entrypoint python \
  transcritor/dublador:omnivoice-0.2.4 "${ARGS[0]}" "${ARGS[1]}" /v18/lora "${ARGS[@]:2}" --passos 1500 --guardar 500 >/dev/null
until [ "$(docker inspect -f '{{.State.Running}}' treino-v18 2>/dev/null)" = "false" ]; do sleep 30; done
docker logs treino-v18 > $D/treinar.log 2>&1; docker rm treino-v18 >/dev/null
[ -f $D/lora/passo-1500/lora.safetensors ] || { log "v18 treino falhou"; exit 1; }
for p in 500 1000 1500; do
  MSYS_NO_PATHCONV=1 docker run --rm -v transcritor-dublador-hf:/hf -v "$W/v18/lora/passo-$p:/de:ro" alpine sh -c "mkdir -p /hf/emocao/v18_$p && cp /de/* /hf/emocao/v18_$p/"
done
log "v18 treino fim"
for p in 500 1000 1500; do
  printf 'services:\n  dublador:\n    environment:\n      DUBLADOR_LORA: /root/.cache/huggingface/emocao/v18_%s\n    volumes:\n      - ./docker/dublador:/app:ro\n' $p > $P/compose.bancada.yml
  docker stop dublador >/dev/null 2>&1
  docker compose -f docker-compose.yml -f dados/testes/regua/conjunto/compose.bancada.yml create dublador >/dev/null 2>&1
  docker start dublador speaches >/dev/null
  until curl -s localhost:8003/health | grep -q ok; do sleep 3; done
  log "juiz v18_$p"
  $PY -X utf8 $S/transferir-prosodia/scripts/gerar_com_juiz.py $P/roteiro_v18_$p.json > $P/v18_$p.log 2>&1 && log "juiz ok v18_$p" || log "juiz erro v18_$p"
done
docker stop dublador speaches >/dev/null; docker compose create --force-recreate dublador >/dev/null 2>&1
log "v18 fim"
