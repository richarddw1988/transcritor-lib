"""Curva de tom e volume por quadro das falas de treino (adaptador v12: a curva do ator entra como sinal contínuo).

Para cada fala de `falas/<título>.json`, no mesmo recorte que virou os tokens do alvo (`inicio`..`fim` da voz PT
separada, 24 kHz), mede a 25 quadros por segundo (o passo dos tokens do OmniVoice):
  - tom (Praat, mediana dos quadros de 10 ms com voz) em semitons acima do normal da voz (o `normal` de prosodia.py,
    pelas falas de voz parecida); quadro sem voz = null; salto de oitava a mais de 9 st da fala é dobrado;
  - volume (dB) em relação à média dos quadros com som da fala; quadro abaixo de 35 dB do pico = null.
Grava `<saída>/<título>.curva.json` (por fala {"st": [...], "db": [...]} ou null). O jeito de virar a entrada do
modelo (suavizar, preencher, reamostrar) é `docker/dublador/curva.py`, o mesmo do servidor.

  .venv-medidas\\Scripts\\python scripts/treino/emocao/curvas.py dados/treino/emocao-v8 dados/treino/emocao-v11/prosodia dados/treino/emocao-v12/curvas [pastas onde procurar voz/ ...]
"""
import glob
import json
import os
import sys
from multiprocessing import Pool

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from prosodia import achar, ler_wav  # noqa: E402

QPS = 25  # quadros por segundo dos tokens


def medir(x, sr, normal):
    """(st, db) por quadro de 40 ms; st em relação a `normal` (None = sem referência: em relação à mediana da fala)."""
    import parselmouth

    n = int(len(x) / sr * QPS)
    if n < 3:
        return None
    f = parselmouth.Sound(x, sampling_frequency=sr).to_pitch(time_step=0.01, pitch_floor=75, pitch_ceiling=650)
    hz = f.selected_array["frequency"]
    t = f.xs()
    st10 = np.where(hz > 0, 12 * np.log2(np.maximum(hz, 1)), np.nan)
    ok = ~np.isnan(st10)
    if ok.sum() < 5:
        return None
    med = float(np.median(st10[ok]))
    longe = ok & (np.abs(st10 - med) > 9)
    st10[longe] -= 12 * np.round((st10[longe] - med) / 12)
    ref = med if normal is None else normal
    st = []
    for k in range(n):
        dentro = st10[(t >= k / QPS) & (t < (k + 1) / QPS)]
        dentro = dentro[~np.isnan(dentro)]
        st.append(round(float(np.median(dentro)) - ref, 1) if len(dentro) else None)
    q = sr // QPS
    db = 20 * np.log10(np.sqrt((x[: n * q].reshape(n, q) ** 2).mean(1)) + 1e-9)
    com_som = db > db.max() - 35
    media = float(db[com_som].mean())
    return {"st": st, "db": [round(float(d) - media, 1) if s else None for d, s in zip(db, com_som)]}


def titulo(args):
    nome, pasta, prosodia, destino, raizes = args
    saida = os.path.join(destino, f"{nome}.curva.json")
    if os.path.exists(saida):
        return nome, None
    voz = achar(raizes, "voz", f"{nome}.wav")
    if not voz:
        return nome, "sem voz"
    falas = json.load(open(os.path.join(pasta, "falas", f"{nome}.json"), encoding="utf-8"))
    caminho_pro = os.path.join(prosodia, f"{nome}.prosodia.json")
    pro = json.load(open(caminho_pro, encoding="utf-8")) if os.path.exists(caminho_pro) else [None] * len(falas)
    x, sr = ler_wav(voz)
    res = []
    for f, z in zip(falas, pro):
        trecho = x[int(f["inicio"] * sr):int(f["fim"] * sr)]
        res.append(medir(trecho, sr, z["normal"] if z else None) if len(trecho) else None)
    json.dump(res, open(saida, "w", encoding="utf-8"), separators=(",", ":"))
    return nome, f"{sum(1 for r in res if r)}/{len(res)}"


def main():
    pasta, prosodia, destino = sys.argv[1], sys.argv[2], sys.argv[3]
    os.makedirs(destino, exist_ok=True)
    raizes = [pasta] + sys.argv[4:]
    nomes = [os.path.basename(c)[: -len(".rotulos.json")] for c in sorted(glob.glob(os.path.join(pasta, "falas", "*.rotulos.json")))]
    with Pool(6) as pool:
        for nome, msg in pool.imap_unordered(titulo, [(n, pasta, prosodia, destino, raizes) for n in nomes]):
            if msg:
                print(f"{nome}: {msg}", flush=True)
    print("fim", flush=True)


if __name__ == "__main__":
    main()
