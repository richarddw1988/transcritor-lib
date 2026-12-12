"""emotion2vec+ large (probabilidades) de cada fala EN do v17 (en_voz/<título>/<i>.wav), na CPU, na imagem do
separador com o funasr. Grava /o/<título>.json: lista por índice de fala de v8/falas (null sem clipe)."""
import glob, json, os, sys
import numpy as np, soundfile
from funasr import AutoModel
EN, O = sys.argv[1], sys.argv[2]
os.makedirs(O, exist_ok=True)
m = AutoModel(model="emotion2vec/emotion2vec_plus_large", hub="hf", disable_update=True)
for pasta in sorted(glob.glob(f"{EN}/*")):
    t = os.path.basename(pasta); saida = f"{O}/{t}.json"
    if os.path.exists(saida) or t in ("thunderbolts_TESTE", "malcolm_e01"):
        continue
    arqs = glob.glob(f"{pasta}/*.wav"); n = 1 + max(int(os.path.basename(a)[:-4]) for a in arqs)
    res = [None] * n
    for a in arqs:
        x, _ = soundfile.read(a, dtype="float32")
        if x.ndim > 1: x = x.mean(1)
        if len(x) < 8000: continue
        r = m.generate(x, granularity="utterance", extract_embedding=False, disable_pbar=True)[0]
        res[int(os.path.basename(a)[:-4])] = {k.split("/")[-1]: round(float(s), 4) for k, s in zip(r["labels"], r["scores"])}
    json.dump(res, open(saida, "w"))
    print(t, sum(1 for r in res if r), flush=True)
