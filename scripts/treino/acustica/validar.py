"""Validação real (sem rótulo) do estimador nos títulos DUAL, e os casos fixos do Hal e da videochamada.

uso (no contêiner, com torch): python validar.py --modelo modelo.pt --pasta PASTA --dublagem REL.dublagem.json
        [--ajustes REL.ajustes.json] [--chamada 5] [--hal 0] [--json saida.json]

PASTA tem voz24_original.wav e voz24_profissional.wav (voz separada a 24 kHz: mistura menos o fundo do Demucs; ver
preparar_voz24.py). Para cada fala de 1 s ou mais (janelas do relatório da dublagem), estima os parâmetros do canal na
voz original e na profissional. O estúdio casou a acústica da dublagem com a do original, então os dois devem dar
parâmetros parecidos. Compara essa concordância com a da medida direta (versão A: espectro nas mesmas bandas e cauda
medidos em cada voz), que também carrega o timbre de quem fala.
"""
import argparse
import json
import wave

import numpy as np
import torch

from canal import CENTROS, NOMES, TAXA
from modelo import Estimador, desnormalizar

BANDAS = [(60, 150), (150, 300), (1000, 3000), (3000, 6000), (6000, 10000)]


def ler(p):
    with wave.open(p) as w:
        return np.frombuffer(w.readframes(w.getnframes()), np.int16).astype(np.float32) / 32768


def direta(s):
    """Versão A: bandas (dB, relativas a 300–1000 Hz) e cauda (nível 100 ms depois do fim, contra antes)."""
    n = 2048
    fr = np.fft.rfftfreq(n, 1 / TAXA)
    k = len(s) // n
    if k == 0:
        return None
    e = (np.abs(np.fft.rfft(s[:k * n].reshape(k, n) * np.hanning(n), axis=1)) ** 2).sum(0)
    ref = e[(fr >= 300) & (fr < 1000)].mean() + 1e-12
    bandas = [10 * np.log10(e[(fr >= lo) & (fr < hi)].mean() / ref + 1e-12) for lo, hi in BANDAS]
    q = s[:len(s) // 240 * 240].reshape(-1, 240)
    d = 10 * np.log10((q ** 2).mean(1) + 1e-12)
    caudas = [d[i + 10] - d[i - 6:i].mean() for i in range(10, len(d) - 12)
              if d[i - 6:i].min() > -50 and d[i] < d[i - 1] - 3 and d[i + 3:i + 12].max() < d[i - 6:i].mean() - 12]
    return np.array(bandas + [np.median(caudas) if caudas else np.nan])


def concordancia(a, b):
    ok = np.isfinite(a) & np.isfinite(b)
    if ok.sum() < 5:
        return None
    return {"r": round(float(np.corrcoef(a[ok], b[ok])[0, 1]), 2), "dif_mediana": round(float(np.median(np.abs(a[ok] - b[ok]))), 2), "n": int(ok.sum())}


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--modelo", required=True)
    ap.add_argument("--pasta", required=True)
    ap.add_argument("--dublagem", required=True)
    ap.add_argument("--ajustes")
    ap.add_argument("--chamada", type=int)
    ap.add_argument("--hal", type=int)
    ap.add_argument("--json")
    a = ap.parse_args()
    m = Estimador().eval()
    m.load_state_dict(torch.load(a.modelo, map_location="cpu", weights_only=True))
    falas = [f for f in json.load(open(a.dublagem, encoding="utf-8")) if f["fim"] - f["inicio"] >= 1.0]
    vozes = {k: ler(f"{a.pasta}/voz24_{k}.wav") for k in ("original", "profissional")}
    est, dir_ = {k: [] for k in vozes}, {k: [] for k in vozes}
    for f in falas:
        for k, v in vozes.items():
            s = v[int(f["inicio"] * TAXA):int(min(f["fim"], f["inicio"] + 4) * TAXA) + int(0.3 * TAXA)]
            with torch.no_grad():
                est[k].append(desnormalizar(m(torch.from_numpy(s)[None]))[0].numpy())
            d = direta(v[int(f["inicio"] * TAXA):int((f["fim"] + 0.3) * TAXA)])
            dir_[k].append(d if d is not None else np.full(6, np.nan))
    est = {k: np.array(v) for k, v in est.items()}
    dir_ = {k: np.array(v) for k, v in dir_.items()}
    r = {"falas": len(falas), "estimador": {}, "direta": {}}
    for i, nome in enumerate(NOMES):
        x, y = est["original"][:, i], est["profissional"][:, i]
        if nome.startswith("corte"):
            x, y = np.log2(x), np.log2(y)
        r["estimador"][nome] = concordancia(x, y)
    for i, nome in enumerate([n for n in NOMES[:5]] + ["cauda_100ms"]):
        r["direta"][nome] = concordancia(dir_["original"][:, i], dir_["profissional"][:, i])
    # por personagem (mediana das falas): o estúdio casa a acústica da cena, não a voz do dublador
    pers = sorted({f["falante"] for f in falas})
    porp = {}
    for p in pers:
        idx = [i for i, f in enumerate(falas) if f["falante"] == p]
        if len(idx) >= 3:
            porp[str(p)] = {"falas": len(idx),
                            "estimador_original": [round(float(x), 1) for x in np.median(est["original"][idx], 0)],
                            "estimador_profissional": [round(float(x), 1) for x in np.median(est["profissional"][idx], 0)],
                            "direta_original": [round(float(x), 1) for x in np.nanmedian(dir_["original"][idx], 0)],
                            "direta_profissional": [round(float(x), 1) for x in np.nanmedian(dir_["profissional"][idx], 0)]}
    r["personagens"] = porp
    # por cena (falas sem pausa de 3 s): o canal é da cena, e a mediana tira a variação de fala a fala
    cenas, atual = [], [0]
    for i in range(1, len(falas)):
        if falas[i]["inicio"] - falas[atual[-1]]["fim"] >= 3:
            cenas.append(atual); atual = [i]
        else:
            atual.append(i)
    cenas.append(atual)
    cenas = [c for c in cenas if len(c) >= 3]
    def dif_cenas(fonte, k, log=False):
        a = np.array([np.nanmedian(fonte["original"][c, k]) for c in cenas])
        b = np.array([np.nanmedian(fonte["profissional"][c, k]) for c in cenas])
        if log:
            a, b = np.log2(a), np.log2(b)
        ok = np.isfinite(a) & np.isfinite(b)
        return round(float(np.median(np.abs(a[ok] - b[ok]))), 2) if ok.any() else None
    r["cenas"] = {"n": len(cenas),
                  "estimador": {n: dif_cenas(est, k, n.startswith("corte")) for k, n in enumerate(NOMES)},
                  "direta": {n: dif_cenas(dir_, k) for k, n in enumerate(NOMES[:5] + ["cauda_100ms"])}}
    # casos fixos
    def caso(p, colunas):
        idx = [i for i, f in enumerate(falas) if f["falante"] == p]
        outros = [i for i, f in enumerate(falas) if f["falante"] != p]
        if not idx:
            return None
        return {n: {"estimador_personagem_menos_outros": round(float(np.median(est["original"][idx, k]) - np.median(est["original"][outros, k])), 2),
                    **({"direta_personagem_menos_outros": round(float(np.nanmedian(dir_["original"][idx, k]) - np.nanmedian(dir_["original"][outros, k])), 2)} if k < 5 else {})}
                for n, k in colunas}
    if a.hal is not None:
        r["hal"] = caso(a.hal, [(NOMES[k], k) for k in range(5)])
    if a.chamada is not None:
        r["chamada"] = caso(a.chamada, [(NOMES[k], k) for k in (0, 1, 3, 4, 5, 6)])
        idx = [i for i, f in enumerate(falas) if f["falante"] == a.chamada]
        r["chamada"]["cortes_por_fala"] = [[round(float(est["original"][i, 5])), round(float(est["original"][i, 6]))] for i in idx]
    if a.ajustes:
        aj = json.load(open(a.ajustes, encoding="utf-8")).get("personagens", {})
        lib, mod = [], []
        for p, v in aj.items():
            if p in porp and v.get("timbre"):
                lib.append(v["timbre"][:5]); mod.append(porp[p]["estimador_original"][:5])
        if lib:
            lib, mod = np.array(lib), np.array(mod)
            r["ajustes_v28e"] = {"personagens": len(lib), "r_por_banda": [round(float(np.corrcoef(lib[:, k], mod[:, k])[0, 1]), 2) if lib[:, k].std() > 0 else None for k in range(5)]}
    if a.json:
        json.dump(r, open(a.json, "w"), indent=1, ensure_ascii=False)
    print(json.dumps({k: v for k, v in r.items() if k != "personagens"}, indent=1, ensure_ascii=False))


if __name__ == "__main__":
    main()
