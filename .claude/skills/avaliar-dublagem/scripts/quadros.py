"""Quadros do vídeo lado a lado nos tempos dados, para ver quem fala (o modelo de gênero não serve de régua).

uso: python quadros.py --midia FILME.mkv --saida tira.jpg 152.3 153.1 156.2   (segundos ou m:ss)
Abra a imagem com a ferramenta de leitura de arquivos.
"""
import argparse
import os
import subprocess
import tempfile

p = argparse.ArgumentParser()
p.add_argument("--midia", required=True)
p.add_argument("--saida", required=True)
p.add_argument("--largura", type=int, default=400)
p.add_argument("tempos", nargs="+")
a = p.parse_args()
pasta = tempfile.mkdtemp()
arquivos = []
for i, t in enumerate(a.tempos):
    s = sum(float(x) * 60**k for k, x in enumerate(reversed(t.split(":"))))
    f = os.path.join(pasta, f"{i}.jpg")
    subprocess.run(["ffmpeg", "-v", "error", "-y", "-ss", str(s), "-i", a.midia, "-frames:v", "1", "-vf", f"scale={a.largura}:-1", f],
                   check=True)
    arquivos.append(f)
entradas = [x for f in arquivos for x in ("-i", f)]
filtro = "".join(f"[{i}]" for i in range(len(arquivos))) + f"hstack={len(arquivos)}" if len(arquivos) > 1 else "null"
subprocess.run(["ffmpeg", "-v", "error", "-y", *entradas, "-filter_complex", filtro, a.saida], check=True)
print(a.saida)
