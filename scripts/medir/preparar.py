"""Prepara a pasta de medida de uma mídia de teste e de uma dublagem (PCM 16 kHz mono s16le).

uso: python scripts/medir/preparar.py --pasta PASTA --midia ORIGINAL.mkv --faixa-original N [--faixa-profissional M]
                                      [--dublada SAIDA.mkv --rotulo v28e] [--ate 600]

Grava mix_original.pcm (faixa inteira), voz_original.pcm (voz separada pelo serviço `separador`, Demucs), e o mesmo para
a profissional (mix_profissional.pcm, voz_profissional.pcm) e para a dublada (dub_<rotulo>.pcm, voz_<rotulo>.pcm).
O que já existe na pasta não é refeito. Precisa do contêiner `separador` ligado (skill gpu-compartilhada).
"""
import argparse
import io
import os
import subprocess
import urllib.request
import wave

import numpy as np


def bruto(midia, faixa, ate, taxa):
    return subprocess.run(["ffmpeg", "-v", "error", "-i", midia, "-map", f"0:a:{faixa}", "-t", str(ate), "-ac", "1", "-ar", str(taxa),
                           "-f", "s16le", "-"], capture_output=True, check=True).stdout


def separar(midia, faixa, ate, saida):
    b = bruto(midia, faixa, ate, 44100)
    partes, passo = [], 44100 * 2 * 300
    for i in range(0, len(b), passo):
        o = io.BytesIO()
        with wave.open(o, "wb") as w:
            w.setnchannels(1); w.setsampwidth(2); w.setframerate(44100); w.writeframes(b[i:i + passo])
        r = urllib.request.urlopen(urllib.request.Request("http://127.0.0.1:8002/separar", o.getvalue()), timeout=1800).read()
        partes.append(np.frombuffer(wave.open(io.BytesIO(r)).readframes(10 ** 9), np.int16))
    np.concatenate(partes).tofile(saida)


p = argparse.ArgumentParser()
p.add_argument("--pasta", required=True)
p.add_argument("--midia", required=True)
p.add_argument("--faixa-original", type=int, required=True)
p.add_argument("--faixa-profissional", type=int)
p.add_argument("--dublada")
p.add_argument("--rotulo")
p.add_argument("--ate", type=float, default=600)
a = p.parse_args()
os.makedirs(a.pasta, exist_ok=True)
pedidos = [(a.midia, a.faixa_original, "mix_original", "voz_original")]
if a.faixa_profissional is not None:
    pedidos.append((a.midia, a.faixa_profissional, "mix_profissional", "voz_profissional"))
if a.dublada:
    pedidos.append((a.dublada, 0, f"dub_{a.rotulo}", f"voz_{a.rotulo}"))
for midia, faixa, mix, voz in pedidos:
    m, v = os.path.join(a.pasta, mix + ".pcm"), os.path.join(a.pasta, voz + ".pcm")
    if not os.path.exists(m):
        open(m, "wb").write(bruto(midia, faixa, a.ate, 16000))
    if not os.path.exists(v):
        separar(midia, faixa, a.ate, v)
    print(mix, voz, "ok")
