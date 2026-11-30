"""Voz separada a 24 kHz (mistura menos o fundo do Demucs) de uma faixa, para o estimador de acústica.

uso: python preparar_voz24.py --midia M.mkv --faixa N --saida voz24_<nome>.wav [--ate 600]
Precisa do contêiner `separador` ligado (POST /fundo devolve o fundo a 44,1 kHz estéreo).
"""
import argparse
import io
import subprocess
import urllib.request
import wave

import numpy as np
from scipy.signal import resample_poly

p = argparse.ArgumentParser()
p.add_argument("--midia", required=True)
p.add_argument("--faixa", type=int, required=True)
p.add_argument("--saida", required=True)
p.add_argument("--ate", type=float, default=600)
a = p.parse_args()
bruto = subprocess.run(["ffmpeg", "-v", "error", "-i", a.midia, "-map", f"0:a:{a.faixa}", "-t", str(a.ate), "-ac", "2", "-ar", "44100",
                        "-f", "s16le", "-"], capture_output=True, check=True).stdout
mix = np.frombuffer(bruto, np.int16).reshape(-1, 2).astype(np.float32) / 32768
vozes, passo = [], 44100 * 300
for i in range(0, len(mix), passo):
    parte = mix[i:i + passo]
    o = io.BytesIO()
    with wave.open(o, "wb") as w:
        w.setnchannels(2); w.setsampwidth(2); w.setframerate(44100); w.writeframes((parte * 32767).astype(np.int16).tobytes())
    r = urllib.request.urlopen(urllib.request.Request("http://127.0.0.1:8002/fundo", o.getvalue()), timeout=1800).read()
    with wave.open(io.BytesIO(r)) as w:
        fundo = np.frombuffer(w.readframes(w.getnframes()), np.int16).reshape(-1, w.getnchannels()).astype(np.float32) / 32768
    n = min(len(parte), len(fundo))
    vozes.append((parte[:n] - fundo[:n]).mean(1))
voz = resample_poly(np.concatenate(vozes), 160, 294).astype(np.float32)  # 44,1 kHz → 24 kHz
with wave.open(a.saida, "wb") as w:
    w.setnchannels(1); w.setsampwidth(2); w.setframerate(24000)
    w.writeframes((np.clip(voz, -1, 1) * 32767).astype(np.int16).tobytes())
print(a.saida, round(len(voz) / 24000, 1), "s")
