"""Vozes para o treino do estimador de acústica (Fase 1): recortes de 1 a 4 s, mono, 24 kHz, float16.

uso: python scripts/treino/acustica/dados.py --saida PASTA --cache PASTA_CACHE_OMNIVOICE --treino-emocao dados/treinos/omnivoice/base-v1-v4

Duas fontes, as duas sem rótulo de canal:
  - vozes secas do cache do OmniVoice (transcritor-dublagem-cache/**.wav, 24 kHz): o canal "zero" (sem sala nem aparelho);
  - falas da dublagem profissional brasileira (canal central a 44,1 kHz em dados/treinos/omnivoice/base-v1-v4/central, cortado pelas
    frases da transcrição em dados/treinos/omnivoice/base-v1-v4/midias), para a variedade de vozes e de timbres de quem fala.
Fora de qualquer treino: Malcolm S01E01 (validação), Welcome to Derry e Superman (teste final). Truque de Mestre 3 e
10% das vozes do cache ficam separados como teste sintético retido.

Grava PASTA/<conjunto>.npy (amostras concatenadas, float16) e PASTA/<conjunto>.json (início, fim e origem de cada recorte),
para conjunto = treino e retido.
"""
import argparse
import glob
import json
import os
import random
import wave

import numpy as np
from scipy.signal import resample_poly

TAXA = 24000
TREINO = ["malcolm_e02", "malcolm_e03", "malcolm_e04", "mortal_kombat2", "quando_o_ceu", "sorveteiro"]
RETIDO = ["truque_de_mestre3"]
FORA = ["derry_e00", "superman"]  # teste final: nunca entram
POR_TITULO = 1500


def ler_wav(caminho):
    with wave.open(caminho) as w:
        x = np.frombuffer(w.readframes(w.getnframes()), np.int16).astype(np.float32) / 32768
        if w.getnchannels() > 1:
            x = x.reshape(-1, w.getnchannels()).mean(1)
        return x, w.getframerate()


def para_24k(x, taxa):
    if taxa == TAXA:
        return x
    g = np.gcd(taxa, TAXA)
    return resample_poly(x, TAXA // g, taxa // g).astype(np.float32)


def recortes_do_titulo(nome, pasta):
    x, taxa = ler_wav(os.path.join(pasta, "central", nome + ".wav"))
    frases = json.load(open(os.path.join(pasta, "midias", nome + ".pt.mka.transcricao.json"), encoding="utf-8"))["frases"]
    boas = [(f["inicio"], f["fim"]) for f in frases if 1.0 <= f["fim"] - f["inicio"] <= 4.0]
    random.Random(nome).shuffle(boas)
    for a, b in boas[:POR_TITULO]:
        s = x[int(a * taxa):int(b * taxa)]
        if np.sqrt((s ** 2).mean()) > 1e-3:
            yield para_24k(s, taxa), {"origem": nome, "inicio": a, "fim": b}


def recortes_do_cache(pasta):
    arquivos = sorted(glob.glob(os.path.join(pasta, "**", "*.wav"), recursive=True))
    arquivos = [a for a in arquivos if os.sep + "avaliacao" + os.sep not in a]
    random.Random(0).shuffle(arquivos)
    for i, a in enumerate(arquivos):
        try:
            x, taxa = ler_wav(a)
        except (wave.Error, EOFError):
            continue
        if len(x) < taxa:
            continue
        x = para_24k(x[:4 * taxa], taxa)
        yield x, {"origem": "cache", "arquivo": os.path.basename(a), "retido": i % 10 == 0}


def main():
    p = argparse.ArgumentParser()
    p.add_argument("--saida", required=True)
    p.add_argument("--cache", required=True)
    p.add_argument("--treino-emocao", required=True)
    a = p.parse_args()
    os.makedirs(a.saida, exist_ok=True)
    conjuntos = {"treino": ([], []), "retido": ([], [])}

    def guardar(conj, x, meta):
        amostras, metas = conjuntos[conj]
        ini = sum(len(v) for v in amostras)
        amostras.append(x.astype(np.float16))
        metas.append({**meta, "a": ini, "b": ini + len(x)})

    for x, meta in recortes_do_cache(a.cache):
        guardar("retido" if meta.pop("retido") else "treino", x, meta)
    for nome in TREINO + RETIDO:
        for x, meta in recortes_do_titulo(nome, a.treino_emocao):
            guardar("retido" if nome in RETIDO else "treino", x, meta)
    for conj, (amostras, metas) in conjuntos.items():
        np.save(os.path.join(a.saida, conj + ".npy"), np.concatenate(amostras))
        json.dump(metas, open(os.path.join(a.saida, conj + ".json"), "w", encoding="utf-8"))
        horas = sum(m["b"] - m["a"] for m in metas) / TAXA / 3600
        print(conj, len(metas), "recortes,", round(horas, 2), "h;", {o: sum(1 for m in metas if m["origem"] == o) for o in sorted({m["origem"] for m in metas})})


if __name__ == "__main__":
    main()
