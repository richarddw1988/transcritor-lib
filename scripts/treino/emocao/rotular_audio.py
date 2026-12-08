"""Emoção de cada fala pelo áudio (emotion2vec+ large), para rotular o treino pela voz e não pelo texto.

Rótulo vindo do texto (etiquetar.py, gemma3:12b) faz o modelo aprender a emoção pelas palavras e ignorar a etiqueta; a
classificação do áudio da dublagem profissional diz como a fala soou. Grava `falas/<título>.emo2vec.json`: para cada
fala de `falas/<título>.json`, as pontuações das 9 classes do emotion2vec (angry, disgusted, fearful, happy, neutral,
other, sad, surprised, unknown), no trecho de fala (`inicio_fala`..`fim_fala`) da voz separada `voz/<título>.wav`.

Roda na imagem do separador com o funasr (o volume `emocao-cache` guarda o modelo e o pip):

  docker run --rm -v emocao-cache:/root/.cache -v F:\\...\\dados\\treinos\\omnivoice\\base-v1-v4:/dados -v ${PWD}\\scripts\\treino\\emocao:/s \
    --entrypoint bash transcritor/separador:demucs-4.0.1 -c "pip install -q funasr && python /s/rotular_audio.py /dados"

Sem `--gpus` roda na CPU (não disputa a GPU com a dublagem). Título já rotulado é pulado.
"""

import glob
import json
import os
import sys
import time

import librosa
import numpy as np
from funasr import AutoModel

pasta = sys.argv[1]
modelo = AutoModel(model="emotion2vec/emotion2vec_plus_large", hub="hf", disable_update=True)
for caminho in sorted(glob.glob(os.path.join(pasta, "falas", "*.json"))):
    nome = os.path.basename(caminho)[:-len(".json")]
    if "." in nome:
        continue  # .rotulos.json, .emo2vec.json
    saida = os.path.join(pasta, "falas", f"{nome}.emo2vec.json")
    if os.path.exists(saida):
        continue
    with open(caminho, encoding="utf-8") as arq:
        falas = json.load(arq)
    voz, _ = librosa.load(os.path.join(pasta, "voz", f"{nome}.wav"), sr=16000, mono=True)
    inicio, res = time.time(), []
    for f in falas:
        trecho = voz[int(f["inicio_fala"] * 16000):int(f["fim_fala"] * 16000)].astype(np.float32)
        if len(trecho) < 8000:
            res.append(None)
            continue
        r = modelo.generate(trecho, granularity="utterance", extract_embedding=False, disable_pbar=True)[0]
        res.append({l.split("/")[-1]: round(float(s), 4) for l, s in zip(r["labels"], r["scores"])})
    with open(saida, "w", encoding="utf-8") as arq:
        json.dump(res, arq)
    print(f"{nome}: {len(falas)} falas, {time.time() - inicio:.0f} s", flush=True)
