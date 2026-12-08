"""Curva por palavra das falas de treino (adaptador v11: a voz segue a entonação do ator dentro da frase).

Para cada fala de `falas/<título>.json`, na voz PT separada (`voz/<título>.wav`, 24 kHz) e com os tempos de palavra da
transcrição da lib (`midias/<título>.pt.mka.transcricao.json`): tom de cada palavra (Praat, mediana em semitons) em
relação ao normal da voz (mediana das falas de voz parecida pela impressão ECAPA; saltos de oitava dobrados) e volume em relação à fala.
Grava `<saída>/<título>.prosodia.json`: por fala, o texto marcado (ou null) e os números.

Marca no texto (`marcar`; a mesma função gera as marcas a partir do inglês na hora da dublagem):
  - nível de tom da palavra em degraus de 3 semitons, de −2 a +3, colado na palavra: "preço^+2"; nível 0 fica sem marca;
  - ênfase (tom + volume bem acima do resto da fala; no máximo 2 por fala de 4 palavras ou mais): "*preço*^+2".

  .venv-medidas\\Scripts\\python scripts/treino/emocao/prosodia.py dados/treinos/omnivoice/v8 dados/treinos/omnivoice/v11/prosodia [pastas onde procurar voz/ e midias/ ...]
"""
import glob
import json
import os
import sys
import wave

import numpy as np

DEGRAU = 3.0
NIVEL_MIN, NIVEL_MAX = -2, 3
Z_ENFASE = 1.2


def nivel(st_rel: float) -> int:
    return int(np.clip(np.round(st_rel / DEGRAU), NIVEL_MIN, NIVEL_MAX))


def marcar(palavras: list[str], st_rel: list[float | None], db_rel: list[float | None]) -> str:
    """Texto com as marcas. st_rel: tom de cada palavra em relação ao normal da voz (st); db_rel: volume em relação à
    média da fala (dB). None = sem medida (palavra sem voz sonora)."""
    st = np.array([np.nan if s is None else s for s in st_rel], dtype=float)
    db = np.array([np.nan if d is None else d for d in db_rel], dtype=float)
    enfase = set()
    if len(palavras) >= 4 and np.sum(~np.isnan(st)) >= 3:
        zs = (st - np.nanmean(st)) / (np.nanstd(st) + 1e-6)
        zd = (db - np.nanmean(db)) / (np.nanstd(db) + 1e-6)
        z = np.nan_to_num(zs) + np.nan_to_num(zd)
        for k in np.argsort(-z)[:2]:
            if z[k] > Z_ENFASE:
                enfase.add(int(k))
    saida = []
    for k, p in enumerate(palavras):
        w = f"*{p}*" if k in enfase else p
        if not np.isnan(st[k]) and nivel(st[k]) != 0:
            w += f"^{nivel(st[k]):+d}"
        saida.append(w)
    return " ".join(saida)


def normal_da_voz(res, ecapa, vizinhos=15, semelhanca=0.6):
    """Tom normal da voz de cada fala = mediana do tom das falas de voz mais parecida (ECAPA, as `vizinhos` mais perto
    acima de `semelhanca`, ela incluída); sem 3 assim, a própria fala. Grava "normal", "st" (palavras em relação ao
    normal) e o texto marcado."""
    meds = np.array([z["med"] if z else np.nan for z in res])
    sem = ecapa @ ecapa.T
    for i, z in enumerate(res):
        if not z:
            continue
        ok = np.flatnonzero(~np.isnan(meds) & (sem[i] >= semelhanca))
        ok = ok[np.argsort(-sem[i, ok])][:vizinhos]
        normal = float(np.median(meds[ok])) if len(ok) >= 3 else z["med"]
        z["normal"] = round(normal, 2)
        z["st"] = [None if v is None else round(v - normal, 2) for v in z["st_abs"]]
        z["texto"] = marcar(z["palavras"], z["st"], z["db"])


def ler_wav(caminho):
    with wave.open(caminho) as w:
        sr = w.getframerate()
        x = np.frombuffer(w.readframes(w.getnframes()), np.int16).astype(np.float64) / 32768
    return x, sr


def medir_palavras(x, sr, palavras):
    import parselmouth

    st, db = [], []
    for p in palavras:
        s = x[int(p["inicio"] * sr):int(p["fim"] * sr)]
        if len(s) < sr * 0.04:
            st.append(None); db.append(None); continue
        f = parselmouth.Sound(s, sampling_frequency=sr).to_pitch(time_step=0.01, pitch_floor=75, pitch_ceiling=650).selected_array["frequency"]
        f = f[f > 0]
        st.append(float(np.median(12 * np.log2(f))) if len(f) >= 3 else None)
        db.append(float(20 * np.log10(np.sqrt(np.mean(s ** 2)) + 1e-9)))
    return st, db


def achar(raizes, sub, nome):
    for r in raizes:
        c = glob.glob(os.path.join(r, sub, nome))
        if c:
            return c[0]
    return None


def main():
    pasta, destino = sys.argv[1], sys.argv[2]
    os.makedirs(destino, exist_ok=True)
    raizes = [pasta] + sys.argv[3:]
    total = marcadas = 0
    for caminho in sorted(glob.glob(os.path.join(pasta, "falas", "*.rotulos.json"))):
        nome = os.path.basename(caminho)[: -len(".rotulos.json")]
        saida = os.path.join(destino, f"{nome}.prosodia.json")
        if os.path.exists(saida):
            continue
        voz = achar(raizes, "voz", f"{nome}.wav")
        trans = achar(raizes, "midias", f"{nome}.pt.mka.transcricao.json")
        if not voz or not trans:
            print(f"{nome}: sem voz ou transcrição", flush=True)
            continue
        falas = json.load(open(os.path.join(pasta, "falas", f"{nome}.json"), encoding="utf-8"))
        rotulos = json.load(open(caminho, encoding="utf-8"))
        frases = json.load(open(trans, encoding="utf-8"))["frases"]
        x, sr = ler_wav(voz)
        res = []
        for f, r in zip(falas, rotulos):
            palavras = frases[f["indice"]].get("palavras") or [] if f["indice"] < len(frases) else []
            textos = [p["texto"] for p in palavras]
            if not palavras or "".join(textos).replace(" ", "") != f["texto"].replace(" ", ""):
                res.append(None); continue
            st, db = medir_palavras(x, sr, palavras)
            validos = [s for s in st if s is not None]
            if len(validos) < 2:
                res.append(None); continue
            med = float(np.median(validos))
            # salto de oitava do detector de tom: palavra a mais de 9 st da fala é dobrada para perto dela
            st = [None if v is None else v - 12 * round((v - med) / 12) if abs(v - med) > 9 else v for v in st]
            dbs = [d for d in db if d is not None]
            db_rel = [None if d is None else round(d - float(np.mean(dbs)), 2) for d in db]
            res.append({"palavras": textos, "st_abs": [None if v is None else round(v, 2) for v in st],
                        "med": round(float(np.median([v for v in st if v is not None])), 2), "db": db_rel})
        normal_da_voz(res, np.load(os.path.join(pasta, "falas", f"{nome}.ecapa.npy")))
        json.dump(res, open(saida, "w", encoding="utf-8"), ensure_ascii=False)
        n = sum(1 for z in res if z)
        total += len(res); marcadas += n
        print(f"{nome}: {n}/{len(res)} falas marcadas", flush=True)
    print(f"total: {marcadas}/{total}")


if __name__ == "__main__":
    main()
