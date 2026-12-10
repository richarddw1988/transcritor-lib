"""v19: vetor de atuação do ator por trecho. emotion2vec+ do ator EN (juiz/v2/emb, 5 trechos x 1024) menos o normal do
personagem (falas do título com tom PT a até 1,5 st), reduzido por PCA a 8 componentes (ajustada em todos os títulos
DUAL do v17, sem Thunderbolts/Malcolm E01) e dividido pelo desvio de cada componente. Grava v19/emo/<t>.json (por
índice de fala: [5][8] ou null) e v19/emo_pca.npz (componentes, desvio) para levar outros áudios à mesma base."""
import glob, json, os
import numpy as np
R = "F:/Projeto/transcritor-lib/dados/treinos"; O = f"{R}/omnivoice"; K = 8
dados = {}
for a in sorted(glob.glob(f"{R}/juiz/v2/emb/*.npz")):
    t = os.path.basename(a)[:-4]; z = np.load(a)
    L = json.load(open(f"{O}/v8/falas/{t}.json", encoding="utf-8"))
    tom = np.array([L[i].get("tom") or np.nan for i in z["idx"]], float); en = z["en"].astype(np.float64)
    rel = np.empty_like(en)
    for k in range(len(tom)):
        v = np.flatnonzero(np.abs(tom - tom[k]) <= 1.5) if not np.isnan(tom[k]) else np.arange(len(tom))
        v = v if len(v) >= 5 else np.arange(len(tom)); rel[k] = en[k] - en[v].mean(0)
    dados[t] = (z["idx"], rel, len(L))
X = np.concatenate([r.reshape(-1, r.shape[-1]) for _, r, _ in dados.values()])
_, s, vt = np.linalg.svd(X - X.mean(0), full_matrices=False)
comp = vt[:K]; desvio = (X @ comp.T).std(0)
print("variância explicada pelas", K, "componentes:", round(float((s[:K] ** 2).sum() / (s ** 2).sum()), 3))
np.savez(f"{O}/v19/emo_pca.npz", comp=comp, desvio=desvio)
os.makedirs(f"{O}/v19/emo", exist_ok=True)
for t, (idx, rel, n) in dados.items():
    saida = [None] * n
    for i, r in zip(idx, rel):
        saida[int(i)] = np.round(np.clip(r @ comp.T / desvio, -3, 3), 2).tolist()
    json.dump(saida, open(f"{O}/v19/emo/{t}.json", "w"), separators=(",", ":"))
print(len(dados), "títulos")
