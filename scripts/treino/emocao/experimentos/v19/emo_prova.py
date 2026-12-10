"""Vetor de atuação (mesma base do treino: emo_pca.npz) das 15 falas do Thunderbolts da prova, pelo emotion2vec já
extraído em juiz/v2/prova/emb.npz ("ator|th_*"). Normal do personagem = média das 15 (o Thunderbolts não tem as outras
falas medidas). Escreve "emo" em cada fala dos roteiros dados para conferência (roteiro_v19_*.json)."""
import json, sys
import numpy as np
R = "F:/Projeto/transcritor-lib"
z = np.load(f"{R}/dados/treinos/juiz/v2/prova/emb.npz"); E = dict(zip(z["ids"].tolist(), z["emb"].astype(np.float64)))
p = np.load(f"{R}/dados/treinos/omnivoice/v19/emo_pca.npz")
ator = {k.split("|")[1]: v for k, v in E.items() if k.startswith("ator|th_")}
normal = np.mean(list(ator.values()), 0)
emo = {f: np.round(np.clip((v - normal) @ p["comp"].T / p["desvio"], -3, 3), 2).tolist() for f, v in ator.items()}
for arq in sys.argv[1:]:
    r = json.load(open(arq, encoding="utf-8"))
    for f, fala in r["falas"].items():
        if f in emo: fala["emo"] = emo[f]
    json.dump(r, open(arq, "w", encoding="utf-8"), ensure_ascii=False, indent=1)
print(len(emo), "falas")
