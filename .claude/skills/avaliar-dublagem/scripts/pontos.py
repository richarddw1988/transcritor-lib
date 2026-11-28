"""O que a legenda, a lib e a dublagem profissional dizem perto dos tempos que o usuário apontou.

uso: python pontos.py --pasta PASTA --dublada SAIDA.mkv [--janela 3] 1:19 2:13 171.3 ...
(tempos em m:ss ou segundos; o relatório é SAIDA.mkv.dublagem.json)
"""
import argparse
import json
import os
import sys

sys.path.insert(0, os.path.dirname(__file__))
from comum import legenda  # noqa: E402


def segundos(t):
    if ":" in t:
        m, s = t.split(":")
        return int(m) * 60 + float(s)
    return float(t)


p = argparse.ArgumentParser()
p.add_argument("--pasta", required=True)
p.add_argument("--dublada", required=True)
p.add_argument("--janela", type=float, default=3)
p.add_argument("tempos", nargs="+")
a = p.parse_args()
leg = legenda(os.path.join(a.pasta, "legenda.srt"))
dub = json.load(open(a.dublada + ".dublagem.json", encoding="utf-8"))
arq_pro = os.path.join(a.pasta, "profissional.json")
pro = json.load(open(arq_pro, encoding="utf-8"))["frases"] if os.path.exists(arq_pro) else []
for t in map(segundos, a.tempos):
    print(f"===== {int(t // 60)}:{t % 60:05.2f}")
    de, ate = t - a.janela, t + a.janela
    for x, y, texto in leg:
        if x < ate and y > de:
            print(f"  LEG {x:7.2f}-{y:7.2f} {texto}")
    for f in pro:
        if de <= f["inicio"] < ate:
            print(f"  PRO {f['inicio']:7.2f}         {f['texto']}")
    for f in dub:
        if f["inicio"] < ate and f["fim"] > de:
            marcas = "".join(m for m, c in (("A", f.get("alongada")), ("E", f.get("encurtada")), ("C", f.get("cortada"))) if c)
            print(f"  LIB {f['inicio']:7.2f}-{f['fim']:7.2f} f{f.get('falante')} {f.get('voz') or '':6s} x{f['aceleracao']:.2f} "
                  f"ganho {f.get('ganho') or 0:+.1f} {marcas:3s}| {f['original']} => {f['texto']}")
