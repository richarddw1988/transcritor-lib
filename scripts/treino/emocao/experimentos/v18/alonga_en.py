"""Máscara de vogal esticada (curvas.alongamentos) de cada fala EN do v17 (en_voz, aparada como em preparar_en.curvas),
no tamanho da curva EN (v17/curvas). Grava v18/alonga/<título>.json: lista por fala (null sem curva)."""
import glob, json, os, sys
import numpy as np
from multiprocessing import Pool
R = "F:/Projeto/transcritor-lib"; O = f"{R}/dados/treinos/omnivoice"
sys.path.insert(0, f"{R}/scripts/treino/emocao")
from curvas import alongamentos  # noqa: E402
from prosodia import ler_wav  # noqa: E402

def titulo(t):
    cv = json.load(open(f"{O}/v17/curvas/{t}.curva.json"))
    res = [None] * len(cv)
    for i, c in enumerate(cv):
        a = f"{O}/v17/en_voz/{t}/{i}.wav"
        if not c or not os.path.exists(a): continue
        x, sr = ler_wav(a); q = sr // 25; n = len(x) // q
        if n < 5: continue
        db = 20 * np.log10(np.sqrt((x[:n * q].reshape(n, q) ** 2).mean(1)) + 1e-9)
        som = np.flatnonzero((db > db.max() - 35) & (db > np.median(db) - 18))
        if len(som) < 5: continue
        res[i] = alongamentos(x[som[0] * q:(som[-1] + 1) * q], sr, len(c["st"]))
    json.dump(res, open(f"{O}/v18/alonga/{t}.json", "w"), separators=(",", ":"))
    return t, sum(1 for r in res if r), sum(1 for r in res if r and any(r))

if __name__ == "__main__":
    os.makedirs(f"{O}/v18/alonga", exist_ok=True)
    ts = sorted(os.path.basename(p)[:-len(".curva.json")] for p in glob.glob(f"{O}/v17/curvas/*.curva.json"))
    with Pool(4) as p:
        for t, n, k in p.imap_unordered(titulo, ts):
            print(t, f"{k}/{n} falas com vogal esticada", flush=True)
