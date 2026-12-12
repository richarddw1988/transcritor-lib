"""Pulsos ("ha") da risada: do ator (voz EN separada) e das geradas (v7, v8 1800, v8 2400) em 1:22 e 1:39.
Por pulso: duração (a até 10 dB do pico do pulso), ataque (de -20 dB ao pico, ms), intervalo até o próximo,
parte com tom, tom (Hz), planura espectral (1 = ruído/sopro, 0 = tom puro) e queda depois do pico (dB em 50 ms)."""
import json
import sys

import numpy as np
import soundfile

R = "/t"


def quadros(x, sr, h=0.005, fr=0.03):
    h, fr = int(h * sr), int(fr * sr)
    lo, hi = sr // 500, sr // 70
    db, tom, fl = [], [], []
    for i in range(0, max(0, len(x) - fr), h):
        q = x[i:i + fr]
        db.append(20 * np.log10(np.sqrt(np.mean(q ** 2)) + 1e-9))
        q = q - q.mean()
        if (q ** 2).mean() < 1e-8:
            tom.append(np.nan); fl.append(np.nan); continue
        ac = np.correlate(q, q, "full")[fr - 1:]
        k = lo + np.argmax(ac[lo:hi])
        tom.append(sr / k if ac[k] / ac[0] > 0.5 else np.nan)
        p = np.abs(np.fft.rfft(q * np.hanning(len(q)))) ** 2 + 1e-12
        fl.append(np.exp(np.mean(np.log(p))) / np.mean(p))
    return np.array(db), np.array(tom), np.array(fl)


def pulsos(x, sr):
    db, tom, fl = quadros(x, sr)
    sm = np.convolve(db, np.ones(3) / 3, "same")
    topo = sm.max()
    # picos locais a até 14 dB do topo, separados por vale de 5 dB
    picos, k = [], 1
    while k < len(sm) - 1:
        if sm[k] >= sm[k - 1] and sm[k] >= sm[k + 1] and sm[k] > topo - 14:
            if not picos or (sm[picos[-1]:k].min() < min(sm[picos[-1]], sm[k]) - 5):
                picos.append(k)
            elif sm[k] > sm[picos[-1]]:
                picos[-1] = k
        k += 1
    saida = []
    for j, p in enumerate(picos):
        a = p
        while a > 0 and sm[a] > sm[p] - 10:
            a -= 1
        b = p
        while b < len(sm) - 1 and sm[b] > sm[p] - 10:
            b += 1
        a20 = p
        while a20 > 0 and sm[a20] > sm[p] - 20:
            a20 -= 1
        seg = slice(a, b)
        t = tom[seg]
        saida.append({"t": round(p * 0.005, 3), "dur_ms": (b - a) * 5, "ataque_ms": (p - a20) * 5,
                      "queda_50ms_db": round(float(sm[p] - sm[min(len(sm) - 1, p + 10)]), 1),
                      "com_tom": round(float(np.mean(~np.isnan(t))), 2),
                      "hz": round(float(np.nanmedian(t)), 0) if np.any(~np.isnan(t)) else None,
                      "planura": round(float(np.nanmedian(fl[seg])), 3), "pico_db": round(float(sm[p] - topo), 1)})
    for j in range(len(saida) - 1):
        saida[j]["ate_prox_ms"] = int((saida[j + 1]["t"] - saida[j]["t"]) * 1000)
    return saida


def resumo(ps):
    if not ps:
        return {}
    hz = [p["hz"] for p in ps if p["hz"]]
    return {"pulsos": len(ps), "dur_ms": int(np.median([p["dur_ms"] for p in ps])), "ataque_ms": int(np.median([p["ataque_ms"] for p in ps])),
            "queda_50ms": round(float(np.median([p["queda_50ms_db"] for p in ps])), 1),
            "intervalo_ms": int(np.median([p["ate_prox_ms"] for p in ps if "ate_prox_ms" in p])) if len(ps) > 1 else None,
            "com_tom": round(float(np.mean([p["com_tom"] for p in ps])), 2), "planura": round(float(np.median([p["planura"] for p in ps])), 3),
            "hz_variacao_st": round(float(12 * np.log2(max(hz) / min(hz))), 1) if len(hz) > 1 else None}


voz, sr = soundfile.read(f"{R}/risada/voz/malcolm_e01.wav", dtype="float32")
risadas = {r["id"]: r for r in json.load(open(f"{R}/emocao-v5/risadas_v7b.json", encoding="utf-8"))}
for ident in sys.argv[1:] or ["1m22", "1m39"]:
    r = risadas[ident]
    ator = pulsos(voz[int((r["inicio"] - 0.05) * sr):int((r["fim"] + 0.05) * sr)], sr)
    print(ident, "ator", resumo(ator))
    for p in ator:
        print("   ", p)
    for v in ("v7", "v8_1800", "v8_2400"):
        x, t = soundfile.read(f"{R}/emocao-v8/risadas-malcolm/trechos/{v}/{ident}.wav", dtype="float32")
        g = pulsos(x, t)
        print(ident, v, resumo(g))
        for p in g:
            print("   ", p)
