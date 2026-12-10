"""v18: qualidade da voz (incl, hnr, trem; scripts/treino/emocao/qualidade.py) do ator EN em cada fala de treino.

Mede em `v17/en_voz/<título>/<i>.wav` (a voz EN separada e alinhada à fala PT i de `v8/falas/<título>.json`), aparada
no trecho com som como a curva do v17. O "med" de cada fala vira o **normal do personagem**: a mediana das medianas das
falas de voz PT parecida (tom PT a até 1,5 st, ≥ 5 falas; senão a própria), como o normal de tom do v17. O treino
(treinar.py --qualidade) subtrai o "med" da referência do par, que é da mesma voz: a qualidade entra relativa ao normal.
Grava `v18/qualidade/<título>.qualidade.json`.

  .venv-medidas\Scripts\python dados/treinos/omnivoice/v18/qualidade_en.py
"""
import glob, json, os, sys, wave
from multiprocessing import Pool

import numpy as np

R = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "..", ".."))
sys.path.insert(0, os.path.join(R, "scripts/treino/emocao"))
import qualidade  # noqa: E402

O = os.path.join(R, "dados/treinos/omnivoice")
DEST = os.path.join(O, "v18/qualidade")


def ler(c):
    w = wave.open(c); x = np.frombuffer(w.readframes(w.getnframes()), np.int16).astype(np.float32) / 32768
    if w.getnchannels() > 1: x = x.reshape(-1, w.getnchannels()).mean(1)
    return x, w.getframerate()


def aparar(x, sr):
    q = sr // 25; n = len(x) // q
    if n < 5: return None
    db = 20 * np.log10(np.sqrt((x[:n * q].reshape(n, q) ** 2).mean(1)) + 1e-9)
    som = np.flatnonzero((db > db.max() - 35) & (db > np.median(db) - 18))
    if len(som) < 5 or db.max() < -45: return None
    return x[som[0] * q:(som[-1] + 1) * q]


def titulo(pasta):
    t = os.path.basename(pasta)
    saida = os.path.join(DEST, f"{t}.qualidade.json")
    if os.path.exists(saida): return t, "já"
    L = json.load(open(os.path.join(O, "v8/falas", f"{t}.json"), encoding="utf-8"))
    res = [None] * len(L)
    for i in range(len(L)):
        c = os.path.join(pasta, f"{i}.wav")
        if not os.path.exists(c): continue
        x, sr = ler(c); x = aparar(x, sr)
        if x is None: continue
        try: res[i] = qualidade.medir(x, sr)
        except Exception: res[i] = None
    pt = np.array([f.get("tom") or np.nan for f in L], float)
    normais = []
    for i in range(len(L)):
        if not res[i]: normais.append(None); continue
        viz = [k for k in range(len(L)) if res[k] and not np.isnan(pt[k]) and not np.isnan(pt[i]) and abs(pt[k] - pt[i]) <= 1.5]
        if len(viz) < 5: viz = [i]
        normais.append({c: (round(float(np.median(v)), 2) if (v := [res[k]["med"][c] for k in viz if res[k]["med"].get(c) is not None]) else None)
                        for c in ("incl", "hnr", "trem")})
    for i, nm in enumerate(normais):
        if res[i]: res[i]["med"] = nm
    json.dump(res, open(saida, "w", encoding="utf-8"), separators=(",", ":"))
    return t, f"{sum(1 for r in res if r)}/{len(L)}"


if __name__ == "__main__":
    os.makedirs(DEST, exist_ok=True)
    with Pool(4) as p:
        for t, s in p.imap_unordered(titulo, sorted(glob.glob(os.path.join(O, "v17/en_voz/*")))):
            print(t, s, flush=True)
