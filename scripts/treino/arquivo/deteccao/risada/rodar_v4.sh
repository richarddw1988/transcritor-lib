#!/bin/bash
D="-e NEGATIVOS_DUROS=1 -e MARGEM=1 -v F:/Projeto/detector-risada/voz:/d2/audio:ro -v F:/Projeto/detector-risada/sdh:/d2/sdh:ro -v F:/Projeto/detector-risada/transcricoes:/d2/transcricoes:ro -v F:/Projeto/detector-risada/v4:/saida -v F:/Projeto/transcritor-lib/scripts/treino/risada:/s:ro"
for etapa in "preparar /d2 /saida" "treinar /saida" "avaliar /d2 /saida"; do
  echo "== $etapa $(date +%H:%M)"
  MSYS_NO_PATHCONV=1 docker run --rm --gpus all $D --entrypoint python transcritor/avaliador:utmos22 /s/risada.py $etapa 2>&1 | grep -v -i warn
done
echo "== fim $(date +%H:%M)"
