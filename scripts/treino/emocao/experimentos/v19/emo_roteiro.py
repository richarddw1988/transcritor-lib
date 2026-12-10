"""Vetor de atuação do v19 ("emo", [5][8]) de cada fala de um roteiro do gerar_com_juiz.py, pelo emotion2vec+ do ator
(trecho "en" de ator.audio), menos a média das falas do roteiro (normal do grupo), na base de emo_pca.npz. Roda no
contêiner do separador (funasr, CPU), com o projeto em /r:
  python /r/dados/treinos/omnivoice/v19/emo_roteiro.py /r/.../roteiro_base.json [mais roteiros que recebem o "emo"]"""
import json, sys
import numpy as np, soundfile
from funasr import AutoModel
cam = lambda p: p.replace("F:/Projeto/transcritor-lib", "/r")
base = json.load(open(sys.argv[1], encoding="utf-8"))
x, sr = soundfile.read(cam(base["ator"]["audio"]), dtype="float32")
if x.ndim > 1: x = x.mean(1)
m = AutoModel(model="emotion2vec/emotion2vec_plus_large", hub="hf", disable_update=True, ncpu=8)
emb = {}
for f, fala in base["falas"].items():
    a, z = fala["en"]; y = x[int(a * sr):int(z * sr)]
    if sr != 16000: y = np.interp(np.arange(0, len(y), sr / 16000), np.arange(len(y)), y).astype(np.float32)
    if len(y) < 4000: continue
    q = np.asarray(m.generate(y, granularity="frame", extract_embedding=True, disable_pbar=True)[0]["feats"])
    emb[f] = np.stack([q[p].mean(0) for p in np.array_split(np.arange(len(q)), 5)]).astype(np.float64)
p = np.load("/r/dados/treinos/omnivoice/v19/emo_pca.npz"); normal = np.mean(list(emb.values()), 0)
emo = {f: np.round(np.clip((v - normal) @ p["comp"].T / p["desvio"], -3, 3), 2).tolist() for f, v in emb.items()}
for arq in sys.argv[1:]:
    r = json.load(open(arq, encoding="utf-8"))
    for f, fala in r["falas"].items():
        if f in emo: fala["emo"] = emo[f]
    json.dump(r, open(arq, "w", encoding="utf-8"), ensure_ascii=False, indent=1)
print(len(emo), "falas com emo")
