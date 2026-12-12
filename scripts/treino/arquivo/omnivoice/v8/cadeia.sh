#!/bin/bash
# Cadeia do adaptador v8 (2026-12-03): 3 filmes novos (sussurro/medo), voz EN dos títulos que faltavam, risadas pelo
# áudio original, resíduo −10 dB, treino e bancada contra o v7. Uma etapa de GPU por vez. Retoma de onde parou.
R=/f/Projeto/transcritor-lib
D=$R/dados/treinos/omnivoice/v8
W=F:/Projeto/transcritor-lib/dados/treino
L=$D/cadeia.log
NOVOS="lugar_silencioso lugar_silencioso_dia_um silent_hill_regresso"
log() { echo "$(date '+%F %T') $*" >> $L; }
descarregar_gemma() { curl -s http://127.0.0.1:11434/api/generate -d '{"model":"gemma3:12b","keep_alive":0}' > /dev/null; }
set -o pipefail
log "cadeia começa"

# 1. Voz EN que o separar.py já estava fazendo (Quando o Céu, Truque de Mestre 3)
separar_rodando() { powershell -NoProfile -Command "@(Get-CimInstance Win32_Process -Filter \"Name='python.exe'\" | Where-Object { \$_.CommandLine -match 'separar' }).Count" | tr -dc '0-9'; }
while [ "$(separar_rodando)" != "0" ]; do sleep 60; done
docker stop separador >> $L 2>&1
log "1. voz EN (1ª leva) ok: $(ls $R/dados/treinos/deteccao/risada/voz | wc -l) arquivos"

# 2. Transcrição PT pela lib
for n in $NOVOS; do
  [ -f $D/midias/$n.pt.mka.transcricao.json ] && continue
  $R/src/Transcritor.Cli/bin/Release/net10.0-windows/transcritor.exe arquivo "$D/midias/$n.pt.mka" --idioma pt --saida Portugues >> $D/transcricao.log 2>&1 || { log "transcrição $n falhou"; exit 1; }
done
log "2. transcrição ok"

# 3. Preparo (separação PT 24 kHz, recortes, medidas, tokens)
if [ $(ls $D/falas/*.tokens.pt 2>/dev/null | wc -l) -lt 3 ]; then
  MSYS_NO_PATHCONV=1 docker run --rm --gpus all -v transcritor-dublador-hf:/root/.cache/huggingface -v transcritor_separador-cache:/root/.cache/torch \
    -v "$W/emocao-v8:/dados" -v "F:/Projeto/transcritor-lib/scripts/treino/emocao:/s:ro" --entrypoint python \
    transcritor/dublador:omnivoice-0.2.4 /s/preparar.py /dados > $D/preparar.log 2>&1 || { log "preparar falhou"; exit 1; }
fi
log "3. preparo ok: $(ls $D/falas/*.json | wc -l) json"

# 4. Etiquetas: gemma (GPU) junto com emotion2vec e resíduo (CPU)
if [ $(ls $D/falas/*.residuo.json 2>/dev/null | wc -l) -lt 3 ]; then
MSYS_NO_PATHCONV=1 docker run --rm -v emocao-cache:/root/.cache -v "$W/emocao-v8:/dados" -v "F:/Projeto/transcritor-lib/scripts/treino/emocao:/s:ro" \
  --entrypoint bash transcritor/separador:demucs-4.0.1 -c "pip install -q funasr && python /s/rotular_audio.py /dados && python /s/residuo.py /dados" \
  > $D/rotular.log 2>&1 &
CPU=$!
python $R/scripts/treino/emocao/etiquetar.py $D $NOVOS > $D/etiquetar.log 2>&1 || { log "etiquetar falhou"; exit 1; }
descarregar_gemma
wait $CPU || { log "emotion2vec/resíduo falhou"; exit 1; }
log "4. etiquetas ok: $(ls $D/falas/*.rotulos.json | wc -l) rotulos, $(ls $D/falas/*.emo2vec.json | wc -l) emo2vec, $(ls $D/falas/*.residuo.json | wc -l) residuo"
fi

# 5. Voz EN dos títulos que faltavam (separador)
docker start separador >> $L 2>&1
until docker ps --format '{{.Names}} {{.Status}}' | grep -q "separador.*healthy"; do sleep 10; done
python $R/dados/treinos/deteccao/risada/separar.py >> $R/dados/treinos/deteccao/risada/separar_v8.log 2>&1 || { log "separar EN falhou"; docker stop separador; exit 1; }
docker stop separador >> $L 2>&1
log "5. voz EN ok: $(ls $R/dados/treinos/deteccao/risada/voz | wc -l) arquivos"

# 6. Falas dos 50 títulos do v7 junto com as 3 novas
cp -n $R/dados/treinos/omnivoice/v7/falas/* $D/falas/
log "6. falas: $(ls $D/falas/*.json | grep -v '\.[a-z0-9]*\.json' | wc -l) títulos"

# 7. Risadas pelo áudio original
rm -rf $D/risadas; mkdir -p $D/risadas
MSYS_NO_PATHCONV=1 docker run --rm --gpus all -v transcritor-dublador-hf:/root/.cache/huggingface -v "$W/risada:/det:ro" \
  -v "$W/emocao-v8:/v8:ro" -v "$W/emocao-v7:/v7:ro" -v "$W/emocao:/v0:ro" -v "$W/emocao-v8/risadas:/saida" \
  -v "F:/Projeto/transcritor-lib/scripts/treino:/s:ro" --entrypoint python transcritor/dublador:omnivoice-0.2.4 \
  /s/emocao/preparar_risadas.py > $D/risadas.log 2>&1 || { log "risadas falhou"; exit 1; }
log "7. risadas ok: $(grep '^total' $D/risadas.log)"

# 8. Treino (receita do v7 + resíduo −10 dB + risadas)
descarregar_gemma
ARGS="--rotulos audio --por-classe 2000 --sem-condicao 0.1 --lr 2e-4 --excluir sorveteiro thunderbolts_TESTE --neutras 2 --residuo-max -10 --sons /dados/risadas"
if [ ! -f $D/lora/passo-2400/lora.safetensors ]; then
  MSYS_NO_PATHCONV=1 docker run --rm --gpus all --shm-size 4g -e PYTORCH_CUDA_ALLOC_CONF=expandable_segments:True \
    -v transcritor-dublador-hf:/root/.cache/huggingface -v "$W/emocao-v8:/dados" \
    -v "F:/Projeto/transcritor-lib/scripts/treino/emocao:/s:ro" -v "F:/Projeto/transcritor-lib/docker/dublador:/app:ro" \
    --entrypoint python transcritor/dublador:omnivoice-0.2.4 /s/treinar.py /dados /dados/lora $ARGS --passos 2400 --guardar 600 \
    > $D/treinar-v8.log 2>&1 || { log "treino falhou"; exit 1; }
fi
log "8. treino ok"

# 9. Bancada: as mesmas 60 falas do v7, v7 adotado (passo 2400) contra v8 em 3 passos
mkdir -p $D/bancada; cp -n $R/dados/treinos/omnivoice/v7/bancada/falas.json $D/bancada/
MSYS_NO_PATHCONV=1 docker run --rm --gpus all -v transcritor-dublador-hf:/root/.cache/huggingface \
  -v "$W/emocao-v8:/dados" -v "$W/emocao-v7:/v7:ro" \
  -v "F:/Projeto/transcritor-lib/scripts/treino/emocao:/s:ro" -v "F:/Projeto/transcritor-lib/docker/dublador:/app:ro" \
  -v "$W/emocao-v8/bancada:/saida" --entrypoint python transcritor/dublador:omnivoice-0.2.4 \
  /s/bancada.py /saida/falas.json /saida v7=/v7/lora/passo-2400 v8_1200=/dados/lora/passo-1200 v8_1800=/dados/lora/passo-1800 v8_2400=/dados/lora/passo-2400 \
  > $D/bancada.log 2>&1 || { log "bancada falhou"; exit 1; }
log "9. bancada ok; cadeia terminou"
