"""Página de escuta das risadas do Malcolm E01 (v8): para cada risada, o original (mistura do filme, ±0,6 s) e as
risadas escolhidas de v7, v8 1800 e v8 2400 em ordem sorteada (A/B/C); a chave fica no fim da página."""
import json
import os
import random
import shutil
import subprocess

R = r"F:\Projeto\transcritor-lib\dados"
SAIDA = os.path.join(R, "testes", "escuta-emocao", "risadas-forma")
VIDEO = os.path.join(R, "conjuntos", "referencias", "malcolm_e01_10min", "original", "e01leg_10min.mkv")
VARIANTES = [("v8_1800", "v8 1800, escolha de hoje (16 sementes)"), ("forma_v8_1800", "v8 1800, escolha pela forma (32 sementes)"), ("forma_v7", "v7, escolha pela forma (32 sementes)")]
VOZ_EN = os.path.join(R, "treino", "risada", "voz", "malcolm_e01.wav")
os.makedirs(SAIDA, exist_ok=True)
random.seed(8)
risadas = json.load(open(os.path.join(R, "treino", "emocao-v8", "risadas-malcolm", "risadas_v7.json"), encoding="utf-8"))
linhas, chave = [], []
for r in risadas:
    ident = r["id"]
    orig = f"{ident}_original.mp3"
    subprocess.run(["ffmpeg", "-v", "error", "-y", "-ss", str(max(0, r["inicio"] - 0.6)), "-t", "2.4", "-i", VIDEO, "-map", "0:a:0",
                    "-ac", "2", "-b:a", "160k", os.path.join(SAIDA, orig)], check=True)
    voz = f"{ident}_voz_original.mp3"
    subprocess.run(["ffmpeg", "-v", "error", "-y", "-ss", str(max(0, r["inicio"] - 0.6)), "-t", "2.4", "-i", VOZ_EN,
                    "-b:a", "128k", os.path.join(SAIDA, voz)], check=True)
    ordem = VARIANTES[:]
    random.shuffle(ordem)
    itens = []
    for letra, (v, nome) in zip("ABC", ordem):
        arq = f"{ident}_{letra}.wav"
        shutil.copyfile(os.path.join(R, "treino", "emocao-v8", "risadas-malcolm", "trechos", v, f"{ident}.wav"), os.path.join(SAIDA, arq))
        itens.append(f'<div>{letra} <audio controls preload="none" src="{arq}"></audio></div>')
        chave.append(f"{ident} {letra} = {nome}")
    o = r["original"]
    linhas.append(f'<section><h2>{ident[0]}:{ident[2:4]}</h2><p>Ator: {o["duracao"]} s ativos, {o["ha"]} "ha", '
                  f'{int(o["tom_parte"] * 100)}% com tom</p><div>Original <audio controls preload="none" src="{orig}"></audio></div>'
                  f'<div>Só a voz do original <audio controls preload="none" src="{voz}"></audio></div>'
                  + "".join(itens) + "</section>")
html = ("<!DOCTYPE html><html lang=\"pt-BR\"><meta charset=\"utf-8\"><title>Risadas do Malcolm: v7 × v8</title>"
        "<style>body{font-family:sans-serif;max-width:720px;margin:2em auto}section{border-bottom:1px solid #ccc;padding:.5em 0}"
        "audio{height:32px;vertical-align:middle}details{margin-top:2em}</style>"
        "<h1>Risadas do Malcolm E01: escolha pela forma dos pulsos</h1><p>Cada risada gerada na voz que a lib dá ao personagem hoje, com a duração "
        "da risada do ator; “Só a voz do original” é a voz separada do inglês, sem música. A/B/C em ordem sorteada; a chave está no fim.</p>"
        + "".join(linhas) + "<details><summary>Chave</summary><pre>" + "\n".join(chave) + "</pre></details></html>")
open(os.path.join(SAIDA, "index.html"), "w", encoding="utf-8").write(html)
print(os.path.join(SAIDA, "index.html"))
