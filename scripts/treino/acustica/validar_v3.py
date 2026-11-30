"""Validação da v3: bandas na voz separada, sala e aparelho na mistura original; comparação v1 / v2 / v3 nos títulos DUAL.

uso: python validar_v3.py --pasta PASTA --dublagem REL.dublagem.json --modelos v1=/m/v1/modelo.pt v2=... v3b=... v3s=...
        [--hal 0] [--chamada 5] [--json saida.json]
PASTA: voz24_{original,profissional}.wav (voz separada) e mix24_{original,profissional}.wav (canal central da mistura).
Cada modelo roda nas duas entradas; o relatório diz, por modelo e entrada:
  - por cena (falas sem pausa de 3 s, 3 falas ou mais): |inglês − português| mediano de cada parâmetro;
  - desvio entre personagens (mediana das falas de cada um) no inglês e no português (o da profissional é a referência
    de quanto o canal varia de verdade entre personagens);
  - RT60 por cena: desvio entre cenas no inglês e no português e a correlação entre os dois;
  - casos do Hal e da videochamada (personagem menos os outros, no inglês).
"""
import argparse
import json
import wave

import numpy as np
import torch

from canal import NOMES, TAXA
from modelo import Estimador, desnormalizar


def ler(p):
    with wave.open(p) as w:
        return np.frombuffer(w.readframes(w.getnframes()), np.int16).astype(np.float32) / 32768


def prever(m, sinal, falas):
    res = []
    with torch.no_grad():
        for f in falas:
            s = sinal[int(f["inicio"] * TAXA):int(min(f["fim"], f["inicio"] + 4) * TAXA) + int(0.3 * TAXA)]
            res.append(desnormalizar(m(torch.from_numpy(s.copy())[None]))[0].numpy())
    r = np.array(res)
    r[:, 5:7] = np.log2(r[:, 5:7])  # cortes em oitavas
    return r


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--pasta", required=True)
    ap.add_argument("--dublagem", required=True)
    ap.add_argument("--modelos", nargs="+", required=True)
    ap.add_argument("--hal", type=int)
    ap.add_argument("--chamada", type=int)
    ap.add_argument("--json")
    a = ap.parse_args()
    falas = [f for f in json.load(open(a.dublagem, encoding="utf-8")) if f["fim"] - f["inicio"] >= 1.0]
    entradas = {"voz": {k: ler(f"{a.pasta}/voz24_{k}.wav") for k in ("original", "profissional")},
                "mistura": {k: ler(f"{a.pasta}/mix24_{k}.wav") for k in ("original", "profissional")}}
    cenas, atual = [], [0]
    for i in range(1, len(falas)):
        if falas[i]["inicio"] - falas[atual[-1]]["fim"] >= 3:
            cenas.append(atual); atual = [i]
        else:
            atual.append(i)
    cenas.append(atual)
    cenas = [c for c in cenas if len(c) >= 3]
    pers = {}
    for i, f in enumerate(falas):
        pers.setdefault(f["falante"], []).append(i)
    pers = {p: v for p, v in pers.items() if len(v) >= 3}
    out = {"falas": len(falas), "cenas": len(cenas), "personagens": len(pers), "modelos": {}}
    for item in a.modelos:
        nome, caminho = item.split("=", 1)
        m = Estimador().eval()
        m.load_state_dict(torch.load(caminho, map_location="cpu", weights_only=True))
        out["modelos"][nome] = {}
        for ent, sinais in entradas.items():
            en, pt = prever(m, sinais["original"], falas), prever(m, sinais["profissional"], falas)
            ce = np.array([np.median(en[c], 0) for c in cenas]); cp = np.array([np.median(pt[c], 0) for c in cenas])
            pe = np.array([np.median(en[v], 0) for v in pers.values()]); pp = np.array([np.median(pt[v], 0) for v in pers.values()])
            r = {"cena_dif": {n: round(float(np.median(np.abs(ce[:, k] - cp[:, k]))), 2) for k, n in enumerate(NOMES)},
                 "desvio_personagens_ingles": {n: round(float(pe[:, k].std()), 2) for k, n in enumerate(NOMES)},
                 "desvio_personagens_profissional": {n: round(float(pp[:, k].std()), 2) for k, n in enumerate(NOMES)},
                 "rt60_cenas": {"desvio_ingles": round(float(ce[:, 7].std()), 3), "desvio_profissional": round(float(cp[:, 7].std()), 3),
                                "r": round(float(np.corrcoef(ce[:, 7], cp[:, 7])[0, 1]), 2) if ce[:, 7].std() > 1e-6 and cp[:, 7].std() > 1e-6 else None,
                                "mediana_ingles": round(float(np.median(ce[:, 7])), 2)},
                 "cauda_cenas_r": round(float(np.corrcoef(ce[:, 8], cp[:, 8])[0, 1]), 2) if ce[:, 8].std() > 1e-6 and cp[:, 8].std() > 1e-6 else None}
            for caso, p in (("hal", a.hal), ("chamada", a.chamada)):
                if p is not None and p in pers:
                    outros = [i for i in range(len(falas)) if falas[i]["falante"] != p]
                    r[caso] = {n: round(float(np.median(en[pers[p], k]) - np.median(en[outros, k])), 2) for k, n in enumerate(NOMES)}
                    if caso == "chamada":
                        r[caso]["cortes_hz"] = [[round(float(2 ** x[5])), round(float(2 ** x[6]))] for x in en[pers[p]]]
            out["modelos"][nome][ent] = r
    if a.json:
        json.dump(out, open(a.json, "w"), indent=1, ensure_ascii=False)
    print(json.dumps(out, ensure_ascii=False))


if __name__ == "__main__":
    main()
