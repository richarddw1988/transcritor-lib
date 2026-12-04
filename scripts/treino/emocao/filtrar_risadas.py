"""Risadas da dublagem (preparar_risadas.py) filtradas pela forma dos pulsos (adaptador v9, 2026-12-04).

A escuta do v8 (2026-12-04): as risadas geradas saíam secas ou cantadas ("tossidas", "sem graça", "suspiro"); só 23 das
261 risadas PT do treino têm a forma da risada dos atores (3 ou mais pulsos a até 250 ms um do outro, com queda de 5 dB
ou mais entre eles: pulsos ligados com respiro) e com ar (planura >= 0,01); sem o ar, 80. Ficam só essas: as ligadas
uma vez, as ligadas e com ar `REPETIR_AR` vezes. As demais (rajada única, cantada, suspiro) saem do treino.

  python filtrar_risadas.py <pasta de preparar_risadas.py> <pasta da voz PT (com voz/), em ordem de procura...> <saída>
Roda na imagem do dublador (soundfile e numpy). Grava <saída>/<título>.json e .tokens.pt (só as que ficam) e resumo.json.
"""
import glob
import json
import os
import sys

import soundfile
import torch

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import pulsos_risada as P  # noqa: E402

REPETIR_AR = 3


def ligada(r):
    return r and r["pulsos"] >= 3 and r.get("intervalo_ms") and r["intervalo_ms"] <= 250 and r["queda_50ms"] >= 5


def main():
    origem, bases, saida = sys.argv[1], sys.argv[2:-1], sys.argv[-1]
    os.makedirs(saida, exist_ok=True)
    resumo = {}
    for arq in sorted(glob.glob(os.path.join(origem, "*.json"))):
        nome = os.path.basename(arq)[:-5]
        if nome == "resumo":
            continue
        base = next((b for b in bases if os.path.exists(os.path.join(b, "voz", f"{nome}.wav"))), None)
        if base is None:
            continue
        caminho = os.path.join(base, "voz", f"{nome}.wav")
        taxa = soundfile.info(caminho).samplerate
        sons, tokens = json.load(open(arq, encoding="utf-8")), torch.load(arq[:-5] + ".tokens.pt")
        ficam, tok = [], []
        for s, t in zip(sons, tokens):
            x, _ = soundfile.read(caminho, start=int(s["inicio"] * taxa), stop=int(s["fim"] * taxa), dtype="float32")
            forma = P.resumo(P.pulsos(x, taxa))
            if not ligada(forma):
                continue
            ficam.append({**s, "forma": forma, "repetir": REPETIR_AR if forma["planura"] >= 0.01 else 1})
            tok.append(t)
        if ficam:
            json.dump(ficam, open(os.path.join(saida, f"{nome}.json"), "w", encoding="utf-8"), ensure_ascii=False, indent=0)
            torch.save(tok, os.path.join(saida, f"{nome}.tokens.pt"))
        resumo[nome] = {"antes": len(sons), "ficam": len(ficam), "com_ar": sum(f["repetir"] > 1 for f in ficam)}
    total = {k: sum(r[k] for r in resumo.values()) for k in ("antes", "ficam", "com_ar")}
    json.dump({"titulos": resumo, "total": total}, open(os.path.join(saida, "resumo.json"), "w", encoding="utf-8"), indent=1)
    print("total", total, flush=True)


if __name__ == "__main__":
    main()
