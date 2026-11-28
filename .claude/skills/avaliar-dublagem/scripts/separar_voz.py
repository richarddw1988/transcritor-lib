"""Voz separada (Demucs, serviço `separador` na porta 8002) de faixas da avaliação, para medir timbre e volume só da voz.

uso: python separar_voz.py --pasta PASTA [--midia FILME.mkv --faixa N --nome original] [--dublada SAIDA.mkv --nome v10]

Grava PASTA/voz_<nome>.pcm (16 kHz mono). A mesma separação vale para a original, a profissional e a lib: compare só
entre elas. Precisa do contêiner `separador` ligado e da GPU livre (pare `dublador` e `ollama` antes).
"""
import argparse
import io
import os
import subprocess
import urllib.request
import wave

import numpy as np

p = argparse.ArgumentParser()
p.add_argument("--pasta", required=True)
p.add_argument("--midia", required=True, help="mídia (original ou dublada pela lib)")
p.add_argument("--faixa", type=int, default=0, help="índice da faixa de áudio (a dublada pela lib é a 0)")
p.add_argument("--nome", required=True)
p.add_argument("--ate", type=float, default=600)
a = p.parse_args()
bruto = subprocess.run(["ffmpeg", "-v", "error", "-i", a.midia, "-map", f"0:a:{a.faixa}", "-t", str(a.ate), "-ac", "1",
                        "-ar", "44100", "-f", "s16le", "-"], capture_output=True, check=True).stdout
partes = []
passo = 44100 * 2 * 300  # 5 min por pedido
for i in range(0, len(bruto), passo):
    o = io.BytesIO()
    w = wave.open(o, "wb")
    w.setnchannels(1)
    w.setsampwidth(2)
    w.setframerate(44100)
    w.writeframes(bruto[i:i + passo])
    w.close()
    r = urllib.request.urlopen(urllib.request.Request("http://127.0.0.1:8002/separar", o.getvalue()), timeout=1800).read()
    partes.append(np.frombuffer(wave.open(io.BytesIO(r)).readframes(10**9), np.int16))
saida = os.path.join(a.pasta, f"voz_{a.nome}.pcm")
np.concatenate(partes).tofile(saida)
print(saida)
