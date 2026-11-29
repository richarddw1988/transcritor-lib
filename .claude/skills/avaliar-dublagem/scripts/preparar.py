"""Prepara a pasta de avaliação de uma mídia de teste (uma vez por mídia).

uso: python preparar.py --midia FILME.mkv --pasta PASTA --faixa-original 1 [--faixa-profissional 0] [--legenda 0] [--ate 600]

Grava em PASTA (16 kHz mono, s16le):
  original.pcm       canal central da faixa original (a boca; nos filmes 5.1 é onde fica o diálogo)
  mix_original.pcm   faixa original inteira (timbre e volume da mistura)
  profissional.pcm / mix_profissional.pcm   o mesmo da dublagem profissional, se a mídia tiver (faixa dupla)
  legenda.srt        legenda embutida no idioma original (índice entre as legendas da mídia)
Os índices de faixa contam só as faixas de áudio (0:a:N); confira com ffprobe antes.
"""
import argparse
import os
import subprocess


def ffmpeg(*args):
    subprocess.run(["ffmpeg", "-v", "error", "-y", *args], check=True)


def canais(midia, faixa):
    r = subprocess.run(["ffprobe", "-v", "error", "-select_streams", f"a:{faixa}", "-show_entries", "stream=channels",
                        "-of", "csv=p=0", midia], capture_output=True, text=True, check=True)
    return int(r.stdout.strip() or 1)


def extrair(midia, faixa, saida, ate, central):
    filtro = ["-af", "pan=mono|c0=FC"] if central and canais(midia, faixa) >= 6 else ["-ac", "1"]
    ffmpeg("-i", midia, "-map", f"0:a:{faixa}", "-t", str(ate), *filtro, "-ar", "16000", "-f", "s16le", saida)


p = argparse.ArgumentParser()
p.add_argument("--midia", required=True)
p.add_argument("--pasta", required=True)
p.add_argument("--faixa-original", type=int, required=True)
p.add_argument("--faixa-profissional", type=int)
p.add_argument("--legenda", type=int)
p.add_argument("--ate", type=float, default=600)
a = p.parse_args()
os.makedirs(a.pasta, exist_ok=True)
extrair(a.midia, a.faixa_original, os.path.join(a.pasta, "original.pcm"), a.ate, True)
extrair(a.midia, a.faixa_original, os.path.join(a.pasta, "mix_original.pcm"), a.ate, False)
if a.faixa_profissional is not None:
    extrair(a.midia, a.faixa_profissional, os.path.join(a.pasta, "profissional.pcm"), a.ate, True)
    extrair(a.midia, a.faixa_profissional, os.path.join(a.pasta, "mix_profissional.pcm"), a.ate, False)
    ffmpeg("-i", a.midia, "-map", f"0:a:{a.faixa_profissional}", "-t", str(a.ate), "-ac", "1", "-ar", "16000",
           os.path.join(a.pasta, "profissional.wav"))
if a.legenda is not None:
    ffmpeg("-i", a.midia, "-map", f"0:s:{a.legenda}", os.path.join(a.pasta, "legenda.srt"))
print("pronto:", sorted(os.listdir(a.pasta)))
