"""Curva do ator (tom em semitons acima do normal dele e volume em dB relativo à fala, quadros de 40 ms; curvas.medir,
a mesma régua do treino) de cada fala de um roteiro do gerar_com_juiz.py, para quem gera fora do dublador (moss_gerar.py
com LoRA de curva). Grava <saida>/curvas_ator.json = {fala: {"st": [...], "db": [...]}}. Só CPU.
  .venv-medidas/Scripts/python -X utf8 curvas_do_ator.py roteiro.json"""
import json
import os
import sys

import numpy as np

AQUI = os.path.dirname(os.path.abspath(__file__))
RAIZ = os.path.abspath(os.path.join(AQUI, "..", "..", "..", ".."))
sys.path.insert(0, AQUI)
sys.path.insert(0, os.path.join(RAIZ, "scripts/treino/emocao"))
import juiz  # noqa: E402
from curvas import medir as medir_curva  # noqa: E402
from prosodia import medir_palavras  # noqa: E402

r = json.load(open(sys.argv[1], encoding="utf-8"))
en, sr = juiz.ler_wav(r["ator"]["audio"])
tr = json.load(open(r["ator"]["transcricao"], encoding="utf-8"))
pal = [w for f in tr["frases"] for w in f["palavras"]]
saida = {}
for nome, fala in r["falas"].items():
    janelas = fala.get("normal_en") or [fala["en"]]
    st, _ = medir_palavras(en, sr, [w for w in pal if any(a - 0.05 <= w["inicio"] < b for a, b in janelas)])
    st = [s for s in st if s is not None]
    a, z = fala["en"]
    c = medir_curva(en[int(a * sr):int(z * sr)], sr, float(np.median(st)) if st else 0.0, None)
    saida[nome] = {"st": c["st"], "db": c["db"]}
    print(nome, len(c["db"]), "quadros", flush=True)
os.makedirs(r["saida"], exist_ok=True)
json.dump(saida, open(os.path.join(r["saida"], "curvas_ator.json"), "w", encoding="utf-8"))
