"""Recorta de cada fala o original em inglês: canal central (diálogo) da faixa inglesa, 24 kHz mono, com folga.

Roda no Windows (só precisa do ffmpeg no PATH):
  python recortar.py <mídia.mkv> falas.json <saida>
Grava <saida>/original/<id>.wav. A faixa inglesa é escolhida pela etiqueta de idioma (eng) entre as de áudio.
"""

import json
import os
import subprocess
import sys

FOLGA_ANTES, FOLGA_DEPOIS = 0.15, 0.30

midia, arq_falas, saida = sys.argv[1:4]
faixas = subprocess.run(["ffprobe", "-v", "error", "-select_streams", "a", "-show_entries", "stream_tags=language",
                         "-of", "csv=p=0", midia], capture_output=True, text=True, check=True).stdout.split()
faixa = faixas.index("eng")
os.makedirs(os.path.join(saida, "original"), exist_ok=True)
for f in json.load(open(arq_falas, encoding="utf-8")):
    ini = max(0.0, f["inicio"] - FOLGA_ANTES)
    dur = f["fim"] + FOLGA_DEPOIS - ini
    destino = os.path.join(saida, "original", f"{f['id']}.wav")
    subprocess.run(["ffmpeg", "-v", "error", "-y", "-ss", f"{ini:.3f}", "-t", f"{dur:.3f}", "-i", midia,
                    "-map", f"0:a:{faixa}", "-af", "pan=mono|c0=FC", "-ar", "24000", destino], check=True)
    print(f["id"], f"{ini:.2f}-{ini + dur:.2f}", destino)
