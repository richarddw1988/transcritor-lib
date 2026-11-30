"""Quantas falas de cada personagem o estimador marca com corte de aparelho (telefone/computador).

uso: python falsos_cortes.py --pasta PASTA --dublagem REL.json --modelo modelo.pt --entrada voz|mistura [--baixo 150] [--alto 9000]
"""
import argparse
import json
import wave

import numpy as np
import torch

from canal import TAXA
from modelo import Estimador, desnormalizar

ap = argparse.ArgumentParser()
ap.add_argument("--pasta", required=True)
ap.add_argument("--dublagem", required=True)
ap.add_argument("--modelo", required=True)
ap.add_argument("--entrada", default="voz")
ap.add_argument("--baixo", type=float, default=150)
ap.add_argument("--alto", type=float, default=9000)
a = ap.parse_args()
m = Estimador().eval()
m.load_state_dict(torch.load(a.modelo, map_location="cpu", weights_only=True))
with wave.open(f"{a.pasta}/{'voz24' if a.entrada == 'voz' else 'mix24'}_original.wav") as w:
    x = np.frombuffer(w.readframes(w.getnframes()), np.int16).astype(np.float32) / 32768
falas = [f for f in json.load(open(a.dublagem, encoding="utf-8")) if f["fim"] - f["inicio"] >= 1.0]
por = {}
with torch.no_grad():
    for f in falas:
        s = x[int(f["inicio"] * TAXA):int(min(f["fim"], f["inicio"] + 4) * TAXA) + int(0.3 * TAXA)]
        p = desnormalizar(m(torch.from_numpy(s.copy())[None]))[0].numpy()
        por.setdefault(f["falante"], []).append(bool(p[5] > a.baixo or p[6] < a.alto))
print({k: f"{sum(v)}/{len(v)}" for k, v in sorted(por.items())})
