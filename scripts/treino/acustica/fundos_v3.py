"""Fundos reais para a v3 (música e efeitos dos títulos de treino, fora das falas), a 24 kHz, e a mistura original (canal
central) dos conjuntos de validação e teste, para o estimador de sala e aparelho.

uso: python fundos_v3.py --dados PASTA_DADOS --videos dados/videos --treino-emocao dados/treinos/omnivoice/base-v1-v4 --referencias F:\Projeto\transcritor-lib\dados\conjuntos\referencias
"""
import argparse
import json
import os
import subprocess
import wave

import numpy as np

from preparar_v2 import TITULOS, ffmono, frases_pt, para24


def central24(midia, faixa, ate=600):
    b = subprocess.run(["ffmpeg", "-v", "error", "-i", midia, "-map", f"0:a:{faixa}", "-t", str(ate), "-af", "pan=mono|c0=FC", "-ar", "24000",
                        "-f", "s16le", "-"], capture_output=True, check=True).stdout
    return b


ap = argparse.ArgumentParser()
ap.add_argument("--dados", required=True)
ap.add_argument("--videos", required=True)
ap.add_argument("--treino-emocao", required=True)
ap.add_argument("--referencias", required=True)
a = ap.parse_args()
rng = np.random.default_rng(13)
pool = []
for nome, video in TITULOS.items():
    x = para24(ffmono(os.path.join(a.videos, video), 1, 0, 20 * 60))  # inglês, 20 min, mono
    fala = np.zeros(len(x) // 24000 + 1, bool)
    for f in frases_pt(a.treino_emocao, nome):
        fala[int(f["inicio"]):int(f["fim"]) + 1] = True
    livres = [s for s in range(0, len(fala) - 5) if not fala[s:s + 5].any()]
    for s in rng.choice(livres, size=min(len(livres), 200), replace=False):
        pool.append(x[s * 24000:s * 24000 + int(4.3 * 24000)])
    print(nome, len(pool), flush=True)
np.save(os.path.join(a.dados, "fundos.npy"), np.stack([np.pad(p, (0, int(4.3 * 24000) - len(p))) for p in pool]).astype(np.float16))
conj = {"malcolm_e01_10min": ("original/e01leg_10min.mkv",), "derry_10min": ("original/derry_10min.mkv",), "superman_10min": ("original/superman_10min.mkv",)}
for pasta, (midia,) in conj.items():
    for nome, faixa in (("original", 1), ("profissional", 0)):
        saida = os.path.join(a.referencias, pasta, "medir", f"mix24_{nome}.wav")
        with wave.open(saida, "wb") as w:
            w.setnchannels(1); w.setsampwidth(2); w.setframerate(24000); w.writeframes(central24(os.path.join(a.referencias, pasta, midia), faixa))
        print(saida)
