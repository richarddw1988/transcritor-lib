"""As marcas usadas aqui foram apagadas em 2026-12-14, a pedido do usuário: para rodar de novo, marque falas com a página
de montar.py / montar_en.py.

Erro do detector de gênero (audeering wav2vec2 age-gender, o mesmo do /impressao do dublador) nas 265 falas que o
usuário marcou (marcacoes.json e en/marcacoes.json), e calibração por cima dele: regressão logística no embedding médio
(1024) que a cabeça de gênero já usa, validação deixando um grupo de títulos de fora; Malcolm E01 (mídia de teste da
dublagem) nunca entra no treino. Roda na imagem do dublador:
  docker run --rm --gpus all -v transcritor-dublador-hf:/root/.cache/huggingface -v <esta pasta>:/m \
    -v <scripts/treino/genero>:/s:ro --entrypoint python transcritor/dublador:omnivoice-0.2.4 /s/calibrar.py /m
"""
import glob, json, os, sys

import numpy as np
import soundfile
import torch
import torch.nn as nn
from huggingface_hub import snapshot_download
from transformers import Wav2Vec2Processor
from transformers.models.wav2vec2.modeling_wav2vec2 import Wav2Vec2Model, Wav2Vec2PreTrainedModel

M = sys.argv[1] if len(sys.argv) > 1 else "/m"  # dados/testes/marcar-genero (marcacoes.json, en/, wav16/)


class Cabeca(nn.Module):
    def __init__(self, config, saidas):
        super().__init__()
        self.dense = nn.Linear(config.hidden_size, config.hidden_size)
        self.dropout = nn.Dropout(config.final_dropout)
        self.out_proj = nn.Linear(config.hidden_size, saidas)

    def forward(self, x):
        return self.out_proj(self.dropout(torch.tanh(self.dense(self.dropout(x)))))


class IdadeGenero(Wav2Vec2PreTrainedModel):
    def __init__(self, config):
        super().__init__(config)
        self.config = config
        self.wav2vec2 = Wav2Vec2Model(config)
        self.age = Cabeca(config, 1)
        self.gender = Cabeca(config, 3)
        self.post_init()


marcas = {}
for p in (f"{M}/marcacoes.json", f"{M}/en/marcacoes.json"):
    for k, v in json.load(open(p, encoding="utf-8"))["marcas"].items():
        marcas[k] = v
cache = f"{M}/embeddings.npz"
ids = sorted(os.path.basename(p)[:-4] for p in glob.glob(f"{M}/wav16/*.wav"))
if not os.path.exists(cache):
    pasta = snapshot_download("audeering/wav2vec2-large-robust-24-ft-age-gender", allow_patterns=["*.json", "*.safetensors", "*.txt"])
    proc = Wav2Vec2Processor.from_pretrained(pasta)
    mod = IdadeGenero.from_pretrained(pasta).to("cuda").eval()
    H, P = [], []
    with torch.no_grad():
        for i in ids:
            x, sr = soundfile.read(f"{M}/wav16/{i}.wav", dtype="float32")
            e = torch.from_numpy(np.asarray(proc(x, sampling_rate=16000)["input_values"][0], dtype=np.float32)).cuda()[None]
            h = mod.wav2vec2(e)[0].mean(dim=1)
            H.append(h[0].cpu().numpy()); P.append(torch.softmax(mod.gender(h), dim=1)[0].cpu().numpy())
    np.savez(cache, ids=np.array(ids), H=np.array(H), P=np.array(P))
d = np.load(cache)
ids, H, P = list(d["ids"]), d["H"], d["P"]

from sklearn.linear_model import LogisticRegression
from sklearn.preprocessing import StandardScaler
from sklearn.pipeline import make_pipeline


def grupo(i):
    for g in ("malcolm_e01", "malcolm", "derry", "himym", "quase", "superman", "silent", "lugar"):
        if i.startswith(g):
            return g
    return "outro"


# rótulo binário: homem 1, mulher/menina 0 (menino ficaria 1, mas não há); não sei fica de fora
y, idx = [], []
for n, i in enumerate(ids):
    r = marcas.get(i, {}).get("rotulo")
    if r in ("homem", "menino", "mulher", "menina"):
        y.append(1 if r in ("homem", "menino") else 0); idx.append(n)
y = np.array(y); idx = np.array(idx)
g = np.array([grupo(ids[n]) for n in idx])
base = (P[idx, 1] > P[idx, 0]).astype(int)  # o que a lib usa hoje: homem se P(homem) > P(mulher)
print(f"falas marcadas: {len(y)} (homem {y.sum()}, mulher {len(y) - y.sum()})")
for nome, sel in (("todas", np.ones(len(y), bool)), ("fora o E01", g != "malcolm_e01"), ("só E01", g == "malcolm_e01")):
    hm = sel & (y == 1); mu = sel & (y == 0)
    print(f"detector atual, {nome}: acerto {np.mean(base[sel] == y[sel]):.3f}; homens chamados de mulher {np.sum(base[hm] == 0)}/{hm.sum()}; "
          f"mulheres chamadas de homem {np.sum(base[mu] == 1)}/{mu.sum()}")

resultado = {"base": {}, "calibrado": {}}
for C in (0.01, 0.03, 0.1, 0.3, 1.0):
    pred = np.full(len(y), -1)
    for gr in sorted(set(g) - {"malcolm_e01"}):
        tr = (g != gr) & (g != "malcolm_e01"); te = g == gr
        m = make_pipeline(StandardScaler(), LogisticRegression(C=C, max_iter=5000, class_weight="balanced")).fit(H[idx][tr], y[tr])
        pred[te] = m.predict(H[idx][te])
    fora = g != "malcolm_e01"
    hm = fora & (y == 1); mu = fora & (y == 0)
    print(f"calibrado C={C}: acerto (grupo de fora) {np.mean(pred[fora] == y[fora]):.3f}; homens→mulher {np.sum(pred[hm] == 0)}/{hm.sum()}; "
          f"mulheres→homem {np.sum(pred[mu] == 1)}/{mu.sum()}")
    resultado["calibrado"][C] = float(np.mean(pred[fora] == y[fora]))

C = max(resultado["calibrado"], key=resultado["calibrado"].get)
fora = g != "malcolm_e01"
m = make_pipeline(StandardScaler(), LogisticRegression(C=C, max_iter=5000, class_weight="balanced")).fit(H[idx][fora], y[fora])
e01 = g == "malcolm_e01"
pe = m.predict(H[idx][e01])
hm = y[e01] == 1
print(f"melhor C={C}; Malcolm E01 (nunca no treino): acerto {np.mean(pe == y[e01]):.3f} contra {np.mean(base[e01] == y[e01]):.3f} do atual; "
      f"homens→mulher {np.sum(pe[hm] == 0)}/{hm.sum()} (atual {np.sum(base[e01][hm] == 0)})")
if "caso_4m12" in ids:
    n = ids.index("caso_4m12")
    print(f"caso 4:12 (homem adulto, 253 Hz): atual P(homem) {P[n, 1]:.2f} P(mulher) {P[n, 0]:.2f}; calibrado P(homem) {m.predict_proba(H[n:n + 1])[0, 1]:.2f}")
