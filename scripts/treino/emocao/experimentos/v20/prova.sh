#!/bin/bash
# uso: prova.sh suss|grande versão...   (liga o dublador com cada adaptador, gera e passa pelo juiz; no fim volta ao padrão)
R=/f/Projeto/transcritor-lib; D=$R/dados/treinos/omnivoice/v20; PY=$R/.venv-medidas/Scripts/python; W=F:/Projeto/transcritor-lib/dados/treinos/omnivoice; export PYTHONIOENCODING=utf-8
log(){ echo "$(date '+%F %T') $*" >> $D/cadeia.log; }; q=$1; shift; cd $R
for v in "$@"; do
  [ -f $D/prova/$q.$v.ok ] && continue
  if [ $v != v17 ]; then p=${v#v20_}; MSYS_NO_PATHCONV=1 docker run --rm -v transcritor-dublador-hf:/hf -v "$W/v20/lora/passo-$p:/de:ro" alpine sh -c "mkdir -p /hf/emocao/$v && cp /de/* /hf/emocao/$v/"; fi
  printf 'services:\n  dublador:\n    environment:\n      DUBLADOR_LORA: /root/.cache/huggingface/emocao/%s\n    volumes:\n      - ./docker/dublador:/app:ro\n' $v > $D/prova/compose.yml
  docker stop dublador >/dev/null 2>&1; docker compose -f docker-compose.yml -f $D/prova/compose.yml create dublador >/dev/null 2>&1; docker start dublador speaches >/dev/null
  until curl -s localhost:8003/health | grep -q ok; do sleep 3; done
  log "prova $q $v"; $PY .claude/skills/transferir-prosodia/scripts/gerar_com_juiz.py $D/prova/${q}_$v.json > $D/prova/$q.$v.log 2>&1 && { touch $D/prova/$q.$v.ok; cp $D/prova/$([ $q = suss ] && echo sussurro || echo grande)/juiz.json $D/prova/$q.$v.juiz.json; log "ok $q $v"; } || log "erro $q $v"
done
docker stop dublador speaches >/dev/null; docker compose create --force-recreate dublador >/dev/null 2>&1; log "fim prova $q"
