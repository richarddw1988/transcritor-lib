"""v21: grupo de voz por fala (grupos/), nível da fala do ator (nivel/) e curvas do v17 com o tom relativo ao grupo (curvas/). Só CPU.
uso (no .venv-medidas): preparar_nivel.py <pasta do treino, com dados/falas> <pasta das curvas de curvas.py> <medidas.json>
     medidas.json = {título: [{"vol", "tom"} ou null por fala]}: volume médio (dB) e tom mediano (st) da fala EN do ator.
Grupo = aglomeração das impressões ECAPA da voz PT (ligação média, semelhança LIMITE); precisa de 8 outras falas medidas para ter um normal.
Nível = volume médio EN da fala (o que o curvas.medir subtrai) menos a mediana do grupo, dB. Tom: a curva do v17 só é deslocada, o contorno não muda.
Fala sem grupo com normal: fica sem nível (null) e com o tom do v17."""
import json, os, shutil, sys
import numpy as np
from scipy.cluster.hierarchy import fcluster, linkage
A, CURVAS, MEDIDAS = sys.argv[1:4]; J = lambda p: json.load(open(p, encoding="utf-8")); LIMITE = .35
M = J(MEDIDAS); o = {}; N = []
for p in ("grupos", "nivel", "curvas"): os.makedirs(f"{A}/{p}", exist_ok=True)
for t, v in M.items():
    E = np.load(f"{A}/dados/falas/{t}.ecapa.npy"); C = J(f"{CURVAS}/{t}.curva.json"); g = fcluster(linkage(E, "average", metric="cosine"), 1 - LIMITE, "distance"); n = len(C); assert len(E) == n == len(v)
    vol, tom = (np.array([x[k] if x else np.nan for x in v], float) for k in ("vol", "tom")); niv, cur, gr = [None] * n, list(C), [int(x) for x in g]; des = []
    for i in range(n):
        m = (g == g[i]) & ~np.isnan(vol); m[i] = False
        if m.sum() < 8 or np.isnan(vol[i]) or not C[i]: continue
        niv[i] = round(float(np.clip(vol[i] - np.median(vol[m]), -18, 18)), 2); N.append(niv[i]); z = [s for s in C[i]["st"] if s is not None]
        if z: d = float(np.clip(tom[i] - np.median(tom[m]), -14, 14)) - float(np.median(z)); des.append(d); cur[i] = {**C[i], "st": [None if s is None else round(s + d, 1) for s in C[i]["st"]]}
    for p, x in (("grupos", gr), ("nivel", niv)): json.dump(x, open(f"{A}/{p}/{t}.json", "w"))
    json.dump(cur, open(f"{A}/curvas/{t}.curva.json", "w"), separators=(",", ":")); shutil.copy2(f"{CURVAS}/{t}.pico.json", f"{A}/curvas/{t}.pico.json")
    o[t] = {"falas": n, "grupos": len(set(gr)), "com nível": sum(x is not None for x in niv), "tom deslocado, mediana do módulo (st)": round(float(np.median(np.abs(des))), 2) if des else None}; print(t, o[t], flush=True)
o["nível (dB)"] = {"n": len(N), "desvio": round(float(np.std(N)), 2), "p10 p50 p90": np.percentile(N, [10, 50, 90]).round(1).tolist()}; print(o["nível (dB)"]); json.dump(o, open(f"{A}/preparar.json", "w", encoding="utf-8"), ensure_ascii=False, indent=1)
