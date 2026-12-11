"""Resumo da bancada (base, v4, v5): contorno final de perguntas e afirmações, risadas, sussurro e falas com emoção."""
import json
import os
import wave

import numpy as np

import sys
B = os.path.join(os.path.dirname(os.path.abspath(__file__)), sys.argv[1] if len(sys.argv) > 1 else "bancada")
falas = json.load(open(os.path.join(B, "falas.json"), encoding="utf-8"))
med = json.load(open(os.path.join(B, "medidas.json"), encoding="utf-8"))


def ler(p):
    with wave.open(p) as w:
        sr = w.getframerate()
        return np.frombuffer(w.readframes(w.getnframes()), np.int16) / 32768, sr


def tons(x, sr):
    fr, hop, out = int(.04 * sr), int(.01 * sr), []
    lo, hi = sr // 450, sr // 70
    for i in range(0, len(x) - fr, hop):
        q = x[i:i + fr] - x[i:i + fr].mean()
        if (q ** 2).mean() < 1e-6:
            out.append(np.nan)
            continue
        ac = np.correlate(q, q, "full")[fr - 1:]
        k = lo + np.argmax(ac[lo:hi])
        out.append(12 * np.log2(sr / k) if ac[k] / ac[0] > 0.5 and lo + 1 < k < hi - 1 else np.nan)
    return np.array(out)


def final(x, sr):
    t = tons(x, sr)
    v = np.flatnonzero(~np.isnan(t))
    if len(v) < 10:
        return None
    t = t[v[0]:v[-1] + 1]
    c = int(len(t) * 0.7)
    return float(np.nanmedian(t[c:]) - np.nanmedian(t[:c]))


def vozeado(x, sr):
    t = tons(x, sr)
    h = int(.01 * sr)
    e = np.array([np.mean(x[i * h:(i + 4) * h] ** 2) for i in range(len(t))])
    ativo = e > e.max() * 0.01 if len(e) else e
    return float(np.mean(~np.isnan(t[ativo]))) if ativo.any() else None


res = {}
for nome in med:
    r = {}
    for tipo in ("pergunta", "afirmacao"):
        fs = [f for f in falas if f["tipo"] == tipo]
        vals = [final(*ler(os.path.join(B, nome, f["id"] + ".wav"))) for f in fs]
        vals = [v for v in vals if v is not None]
        r[f"final_{tipo}_st"] = round(float(np.median(vals)), 1) if vals else None
        r[f"{tipo}_sobe"] = f"{sum(v > 0.5 for v in vals)}/{len(vals)}"
    ris = [f for f in falas if f["tipo"] == "risada"]
    r["risada_vozeado"] = round(float(np.median([vozeado(*ler(os.path.join(B, nome, f["id"] + ".wav"))) or 0 for f in ris])), 2)
    r["risada_duracao_s"] = round(float(np.median([med[nome][f["id"]]["duracao"] for f in ris])), 2)
    r["risada_ecapa"] = round(float(np.mean([med[nome][f["id"]]["ecapa"] for f in ris])), 3)
    sus = [f for f in falas if f["tipo"] == "sussurro"][0]
    r["sussurro_vozeado"] = round(vozeado(*ler(os.path.join(B, nome, sus["id"] + ".wav"))) or 0, 2)
    emo = [f for f in falas if f["tipo"] == "emocao"]
    neu = [f for f in falas if f["tipo"] in ("pergunta", "afirmacao")]
    m = lambda fs, k: round(float(np.mean([med[nome][f["id"]][k] for f in fs if med[nome][f["id"]][k] is not None])), 3)  # noqa: E731
    r["ecapa_emocao"], r["ecapa_neutras"] = m(emo, "ecapa"), m(neu, "ecapa")
    r["tom_dp_emocao"], r["tom_dp_neutras"] = m(emo, "tom_dp"), m(neu, "tom_dp")
    r["dinamica_emocao"] = m(emo, "dinamica")
    r["fim_db_mediano"] = round(float(np.median([v["fim"] for v in med[nome].values() if v["fim"] is not None])), 1)
    por = {}
    for f in emo:
        e = f["emocao"].split(",")[0]
        if med[nome][f["id"]]["tom"] is not None:
            por.setdefault(e, []).append(med[nome][f["id"]]["tom"])
    r["tom_emocao_st"] = {e: round(float(np.median(v)), 1) for e, v in por.items()}
    r["pico_vram_mib"] = max(v["vram_mib"] for v in med[nome].values())
    res[nome] = r
json.dump(res, open(os.path.join(B, "resumo.json"), "w", encoding="utf-8"), indent=1, ensure_ascii=False)
for nome, r in res.items():
    print(nome, json.dumps(r, ensure_ascii=False))
