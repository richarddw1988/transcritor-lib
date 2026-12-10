"""Curva de tom e volume por quadro das falas de treino (adaptador v12: a curva do ator entra como sinal contínuo).

Para cada fala de `falas/<título>.json`, no mesmo recorte que virou os tokens do alvo (`inicio`..`fim` da voz PT
separada, 24 kHz), mede a 25 quadros por segundo (o passo dos tokens do OmniVoice):
  - tom (Praat, mediana dos quadros de 10 ms com voz) em semitons acima do normal da voz (o `normal` de prosodia.py,
    pelas falas de voz parecida); quadro sem voz = null; salto de oitava a mais de 9 st da fala é dobrado;
  - volume (dB) em relação à média dos quadros com som da fala; quadro abaixo de 35 dB do pico = null;
  - ritmo (adaptador v13, com a transcrição da lib em midias/): "pausa" = 1 nos silêncios de 120 ms ou mais (18 dB abaixo da mediana) no meio
    da fala (pela energia: o Whisper estica as palavras sobre o silêncio) e "prog" = fração das letras do texto já faladas,
    distribuindo as letras de cada palavra pelos quadros com som dentro dela (`ritmo`, a mesma conta para o ator EN).
Grava `<saída>/<título>.curva.json` (por fala {"st": [...], "db": [...]} ou null). O jeito de virar a entrada do
modelo (suavizar, preencher, reamostrar) é `docker/dublador/curva.py`, o mesmo do servidor.

  .venv-medidas\\Scripts\\python scripts/treino/emocao/curvas.py dados/treinos/omnivoice/v8 dados/treinos/omnivoice/v11/prosodia dados/treinos/omnivoice/v12/curvas [pastas onde procurar voz/ ...]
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
PAUSA_MIN, PAUSA_DB = 3, 18  # quadros (120 ms) 18 dB abaixo da mediana da fala = pausa


def ritmo(x, sr, palavras):
    """{"prog": [...], "pausa": [...]} por quadro de 40 ms. palavras: [(texto, início, fim)] em segundos relativos a x."""
    import re

    n = int(len(x) / sr * QPS)
    palavras = [(len(re.findall(r"\w", t)) or 1, a, b) for t, a, b in palavras]
    if n < 3 or not palavras:
        return None
    q = sr // QPS
    db = 20 * np.log10(np.sqrt((x[: n * q].reshape(n, q) ** 2).mean(1)) + 1e-9)
    # voz separada (Demucs) tem chão de -25 a -35 dB do pico: pausa = 18 dB abaixo da mediana da fala
    som = (db > db.max() - 35) & (db > np.median(db) - PAUSA_DB)
    pausa = np.zeros(n)
    idx = np.flatnonzero(som)
    if len(idx):
        k = idx[0]
        while k < idx[-1]:
            if not som[k]:
                j = k
                while j < idx[-1] and not som[j]:
                    j += 1
                if j - k >= PAUSA_MIN:
                    pausa[k:j] = 1
                k = j
            else:
                k += 1
    centros = (np.arange(n) + 0.5) / QPS
    meios = np.array([(a + b) / 2 for _, a, b in palavras])
    passo = np.zeros(n)
    dono = np.full(n, -1)
    for k in range(n):
        if not som[k] or pausa[k]:
            continue
        dentro = [i for i, (_, a, b) in enumerate(palavras) if a <= centros[k] < b]
        dono[k] = dentro[0] if dentro else int(np.argmin(np.abs(meios - centros[k])))
    for i, (letras, _, _) in enumerate(palavras):
        m = dono == i
        if m.any():
            passo[m] = letras / m.sum()
    total = passo.sum()
    if total <= 0:
        return None
    prog = (np.cumsum(passo) - passo / 2) / total
    return {"prog": [round(float(v), 3) for v in prog], "pausa": [int(v) for v in pausa]}


ALONGA_MIN = 7  # quadros (280 ms) de voz com o espectro parado = vogal esticada ("Helenaaa")
ALONGA_FLUXO = 9.0  # dB (média quadrática entre faixas) de um quadro ao seguinte: abaixo disso o timbre não mudou


def alongamentos(x, sr, n=None):
    """v18: 1 nos quadros de 40 ms em que o ator estica uma vogal (voz com tom e espectro quase parados por 280 ms+),
    0 no resto. Vai no canal do progresso (curva.quadros, coluna 0) no lugar do progresso das letras, que picotou o v13."""
    import parselmouth

    q = sr // QPS
    m = len(x) // q if n is None else min(n, len(x) // q)
    saida = np.zeros(m if n is None else n, int)
    if m < ALONGA_MIN:
        return [int(v) for v in saida]
    hz = parselmouth.Sound(x, sampling_frequency=sr).to_pitch(time_step=1 / QPS, pitch_floor=75, pitch_ceiling=650)
    f0 = np.array([hz.get_value_at_time((k + 0.5) / QPS) for k in range(m)], float)
    pot = np.abs(np.fft.rfft(x[: m * q].reshape(m, q) * np.hanning(q), axis=1)) ** 2
    fr = np.fft.rfftfreq(q, 1 / sr)
    bordas = np.geomspace(100, 4000, 17)  # 16 faixas: o timbre da vogal, sem os harmônicos um a um
    faixas = 10 * np.log10(np.stack([pot[:, (fr >= a) & (fr < b)].sum(1) for a, b in zip(bordas, bordas[1:])], 1) + 1e-12)
    nivel = 10 * np.log10(pot.sum(1) + 1e-12)
    faixas -= faixas.mean(1, keepdims=True)
    fluxo = np.r_[99.0, np.sqrt(((faixas[1:] - faixas[:-1]) ** 2).mean(1))]
    st = 12 * np.log2(np.where(np.isnan(f0), 1.0, f0))
    dst = np.r_[0.0, np.abs(np.diff(st))]
    alto = nivel > nivel.max() - 20
    parado = ~np.isnan(f0) & alto & (fluxo < ALONGA_FLUXO) & (dst < 1.0)
    k = 0
    while k < m:
        if parado[k]:
            j = k
            while j < m and parado[j]:
                j += 1
            if j - k >= ALONGA_MIN:
                saida[k:j] = 1
            k = j
        else:
            k += 1
    return [int(v) for v in saida]


def medir(x, sr, normal, palavras=None):
    """(st, db) por quadro de 40 ms; st em relação a `normal` (None = sem referência: em relação à mediana da fala).
    Com `palavras` ([(texto, início, fim)] relativos a x), também o ritmo ("prog", "pausa")."""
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
    saida = {"st": st, "db": [round(float(d) - media, 1) if s else None for d, s in zip(db, com_som)]}
    if palavras:
        r = ritmo(x, sr, palavras)
        if r:
            saida.update(r)
    return saida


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
    frases = None
    tr = achar(raizes, "midias", f"{nome}.pt.mka.transcricao.json")
    if tr:
        frases = json.load(open(tr, encoding="utf-8"))["frases"]
    x, sr = ler_wav(voz)
    res = []
    for f, z in zip(falas, pro):
        trecho = x[int(f["inicio"] * sr):int(f["fim"] * sr)]
        pal = None
        if frases is not None and f.get("indice") is not None:
            pal = [(p["texto"], p["inicio"] - f["inicio"], p["fim"] - f["inicio"]) for p in frases[f["indice"]].get("palavras") or []]
        res.append(medir(trecho, sr, z["normal"] if z else None, pal) if len(trecho) else None)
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
