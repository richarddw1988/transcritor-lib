"""Qualidade da voz por quadro de 40 ms das falas de treino (adaptador v14): o que raiva, choro e medo mudam quando o
tom e o volume quase não mudam (medido em 2026-12-07: raiva "normal" +0,6 st e 0 dB nos alvos BR).

Por quadro (25 por segundo, o passo dos tokens), só nos quadros com voz (senão null):
  - incl: inclinação espectral = dB da banda 1-4 kHz menos dB da banda 0-1 kHz (esforço vocal: sobe com voz tensa,
    gritada ou "apertada"; desce com voz soprosa ou cansada);
  - hnr: harmônico/ruído (Praat, cc) em dB (desce com ar, rouquidão, choro);
  - trem: instabilidade do tom = média de |tom − tom suavizado| (st) nos quadros de 10 ms (sobe com voz trêmula/choro).
Valores absolutos; o treino usa a diferença para a mediana da referência do par (treinar.py --qualidade), a dublagem a
diferença para o normal do ator (janelas calmas do mesmo personagem). Grava `<saída>/<título>.qualidade.json`:
por fala {"incl": [...], "hnr": [...], "trem": [...], "med": {"incl", "hnr", "trem"}} ou null.

  .venv-medidas\\Scripts\\python scripts/treino/emocao/qualidade.py dados/treinos/omnivoice/v8 dados/treinos/omnivoice/v14/qualidade [pastas onde procurar voz/ ...]
"""
import glob
import json
import os
import sys
from multiprocessing import Pool

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from prosodia import achar, ler_wav  # noqa: E402

QPS = 25
SUAVE_TREM = 7  # quadros de 10 ms do contorno suavizado (70 ms)


def _mediana_janela(t, v, n):
    out = []
    for k in range(n):
        d = v[(t >= k / QPS) & (t < (k + 1) / QPS)]
        d = d[~np.isnan(d)]
        out.append(round(float(np.median(d)), 2) if len(d) else None)
    return out


def medir(x, sr):
    """{"incl", "hnr", "trem", "med"} por quadro de 40 ms (None nos quadros sem voz), ou None se a fala tiver pouca voz."""
    import parselmouth

    n = int(len(x) / sr * QPS)
    if n < 3:
        return None
    som = parselmouth.Sound(x, sampling_frequency=sr)
    p = som.to_pitch(time_step=0.01, pitch_floor=75, pitch_ceiling=650)
    hz = p.selected_array["frequency"]; tp = p.xs()
    vozeado = hz > 0
    if vozeado.sum() < 5:
        return None
    st = np.where(vozeado, 12 * np.log2(np.maximum(hz, 1)), np.nan)
    med = np.nanmedian(st)
    longe = vozeado & (np.abs(st - med) > 9)
    st[longe] -= 12 * np.round((st[longe] - med) / 12)
    suave = np.copy(st)
    for k in range(len(st)):
        a, b = max(0, k - SUAVE_TREM // 2), k + SUAVE_TREM // 2 + 1
        w = st[a:b]
        suave[k] = np.nanmean(w) if np.any(~np.isnan(w)) else np.nan
    dev = np.abs(st - suave)
    h = som.to_harmonicity_cc(time_step=0.01, minimum_pitch=75)
    hv = h.values[0]; th = h.xs()
    hv = np.where(hv > -100, hv, np.nan)
    # inclinação por quadro de 40 ms com FFT
    q = sr // QPS
    freqs = np.fft.rfftfreq(q, 1 / sr)
    baixa, alta = (freqs > 60) & (freqs <= 1000), (freqs > 1000) & (freqs <= 4000)
    janela = np.hanning(q)
    incl = []
    vz = _mediana_janela(tp, np.where(vozeado, 1.0, np.nan), n)  # quadro com voz?
    for k in range(n):
        if vz[k] is None:
            incl.append(None); continue
        e = np.abs(np.fft.rfft(x[k * q:(k + 1) * q] * janela)) ** 2
        incl.append(round(float(10 * np.log10(e[alta].sum() + 1e-12) - 10 * np.log10(e[baixa].sum() + 1e-12)), 2))
    hnr = _mediana_janela(th, hv, n)
    trem = _mediana_janela(tp, dev, n)
    hnr = [v if vz[k] is not None else None for k, v in enumerate(hnr)]
    trem = [v if vz[k] is not None else None for k, v in enumerate(trem)]
    medianas = {}
    for nome, v in (("incl", incl), ("hnr", hnr), ("trem", trem)):
        a = [c for c in v if c is not None]
        medianas[nome] = round(float(np.median(a)), 2) if a else None
    return {"incl": incl, "hnr": hnr, "trem": trem, "med": medianas}


def relativa(q, med):
    """Qualidade `q` (de medir) em relação às medianas `med` (da referência do par ou do normal do ator)."""
    if not q or not med:
        return None
    return {k: [None if v is None or med.get(k) is None else round(v - med[k], 2) for v in q[k]] for k in ("incl", "hnr", "trem")}


def titulo(args):
    nome, pasta, destino, raizes = args
    saida = os.path.join(destino, f"{nome}.qualidade.json")
    if os.path.exists(saida):
        return nome, None
    voz = achar(raizes, "voz", f"{nome}.wav")
    if not voz:
        return nome, "sem voz"
    falas = json.load(open(os.path.join(pasta, "falas", f"{nome}.json"), encoding="utf-8"))
    x, sr = ler_wav(voz)
    res = []
    for f in falas:
        trecho = x[int(f["inicio"] * sr):int(f["fim"] * sr)]
        try:
            res.append(medir(trecho, sr) if len(trecho) else None)
        except Exception:  # trecho estranho (só ruído): sem medida
            res.append(None)
    json.dump(res, open(saida, "w", encoding="utf-8"), separators=(",", ":"))
    return nome, f"{sum(1 for r in res if r)}/{len(res)}"


def main():
    pasta, destino = sys.argv[1], sys.argv[2]
    os.makedirs(destino, exist_ok=True)
    raizes = [pasta] + sys.argv[3:]
    nomes = [os.path.basename(c)[: -len(".rotulos.json")] for c in sorted(glob.glob(os.path.join(pasta, "falas", "*.rotulos.json")))]
    with Pool(6) as pool:
        for nome, msg in pool.imap_unordered(titulo, [(n, pasta, destino, raizes) for n in nomes]):
            if msg:
                print(f"{nome}: {msg}", flush=True)
    print("fim", flush=True)


if __name__ == "__main__":
    main()
