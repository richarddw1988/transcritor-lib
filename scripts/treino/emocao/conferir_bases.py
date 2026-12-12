"""Confere os áudios das bases de emoção (dados/conjuntos/emocao) antes de medir com eles: formato, arquivo vazio ou
quebrado, nível (pico, clipping, volume baixo), silêncio no começo e no fim, duplicados e qualidade da voz (HNR do Praat).
Não muda os originais. Com --pronto, grava uma cópia em <base>/pronto/ a 16 kHz mono, com o silêncio aparado (deixa
0,1 s) e o nível igualado (RMS das partes com voz a −23 dBFS, pico no máximo −1 dBFS).

  .venv-medidas\\Scripts\\python scripts/treino/emocao/conferir_bases.py dados/conjuntos/emocao emouerj [crema-d] [--pronto]
"""
import hashlib
import json
import os
import sys
import wave

import numpy as np

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "..", ".claude", "skills", "avaliar-dublagem", "scripts"))
import voz_praat  # noqa: E402

from avaliar_bases import rotulos  # noqa: E402

QUADRO = 0.02


def ler(p):
    with wave.open(p) as w:
        sr, ch, sw, n = w.getframerate(), w.getnchannels(), w.getsampwidth(), w.getnframes()
        bruto = w.readframes(n)
    if sw != 2:
        raise ValueError(f"{sw * 8} bits")
    x = np.frombuffer(bruto, np.int16).astype(np.float64).reshape(-1, ch) / 32768
    return x, sr, ch, bruto


def conferir(p):
    try:
        x, sr, ch, bruto = ler(p)
    except Exception as e:  # noqa: BLE001
        return {"erro": str(e)}
    m = x.mean(axis=1)
    if len(m) < sr * 0.2:
        return {"erro": f"curto ({len(m) / sr:.2f} s)", "sr": sr}
    q = int(sr * QUADRO)
    rms = np.sqrt((m[: len(m) // q * q].reshape(-1, q) ** 2).mean(axis=1)) + 1e-9
    db = 20 * np.log10(rms)
    limiar = db.max() - 40
    voz = np.where(db > limiar)[0]
    ini, fim = (voz[0] * QUADRO, (len(db) - 1 - voz[-1]) * QUADRO) if len(voz) else (0, 0)
    ativo = rms[db > limiar]
    pr = voz_praat.medidas(m.astype(np.float64), sr)
    return {"sr": sr, "canais": ch, "duracao": round(len(m) / sr, 2), "pico_db": round(20 * np.log10(np.abs(m).max() + 1e-9), 1),
            "clip": round(float(np.mean(np.abs(m) >= 0.999)), 5), "rms_db": round(float(20 * np.log10(np.sqrt((ativo ** 2).mean()))), 1),
            "silencio_ini": round(float(ini), 2), "silencio_fim": round(float(fim), 2), "hnr_db": pr["hnr_db"], "vozeado": pr["vozeado"],
            "md5": hashlib.md5(bruto).hexdigest(), "ruido_db": round(float(np.percentile(db, 5)), 1)}


def pronto(p, destino, med):
    import subprocess
    x, sr, _, _ = ler(p)
    m = x.mean(axis=1)
    a = max(0, int((med["silencio_ini"] - 0.1) * sr))
    b = len(m) - max(0, int((med["silencio_fim"] - 0.1) * sr))
    m = m[a:b] * 10 ** ((-23 - med["rms_db"]) / 20)
    pico = np.abs(m).max()
    if pico > 10 ** (-1 / 20):
        m *= 10 ** (-1 / 20) / pico
    tmp = destino + ".tmp.wav"
    with wave.open(tmp, "wb") as w:
        w.setnchannels(1); w.setsampwidth(2); w.setframerate(sr); w.writeframes((m * 32767).astype(np.int16).tobytes())
    subprocess.run(["ffmpeg", "-v", "error", "-y", "-i", tmp, "-ar", "16000", "-ac", "1", destino], check=True)
    os.remove(tmp)


raiz = sys.argv[1]
fazer_pronto = "--pronto" in sys.argv
for base in [a for a in sys.argv[2:] if not a.startswith("--")]:
    itens = rotulos(base, os.path.join(raiz, base))
    med = {}
    for n, (p, e, ator) in enumerate(itens):
        med[os.path.basename(p)] = dict(conferir(p), emocao=e, ator=ator)
        if n % 1000 == 999:
            print(f"  {base}: {n + 1}/{len(itens)}", flush=True)
    json.dump(med, open(os.path.join(raiz, base, "conferencia.json"), "w", encoding="utf-8"), indent=1)
    ok = {k: v for k, v in med.items() if "erro" not in v}
    v = lambda c: np.array([x[c] for x in ok.values() if x.get(c) is not None])  # noqa: E731
    dup = {}
    for k, x in ok.items():
        dup.setdefault(x["md5"], []).append(k)
    dup = [ks for ks in dup.values() if len(ks) > 1]
    print(json.dumps({
        "base": base, "arquivos": len(med), "com_erro": {k: x["erro"] for k, x in med.items() if "erro" in x},
        "taxas": {str(s): int(np.sum(v("sr") == s)) for s in sorted(set(v("sr")))}, "canais": {str(c): int(np.sum(v("canais") == c)) for c in sorted(set(v("canais")))},
        "duracao_s": [round(float(np.percentile(v("duracao"), q)), 2) for q in (0, 50, 100)],
        "rms_db_p5_p50_p95": [round(float(np.percentile(v("rms_db"), q)), 1) for q in (5, 50, 95)],
        "baixos_rms_abaixo_-40": int(np.sum(v("rms_db") < -40)),
        "com_clipping_acima_0.1pct": int(np.sum(v("clip") > 0.001)),
        "silencio_ini_p50_max": [round(float(np.median(v("silencio_ini"))), 2), round(float(v("silencio_ini").max()), 2)],
        "silencio_fim_p50_max": [round(float(np.median(v("silencio_fim"))), 2), round(float(v("silencio_fim").max()), 2)],
        "silencio_acima_1s": int(np.sum((v("silencio_ini") > 1) | (v("silencio_fim") > 1))),
        "hnr_db_p5_p50_p95": [round(float(np.nanpercentile(v("hnr_db"), q)), 1) for q in (5, 50, 95)],
        "ruido_fundo_db_p50_p95": [round(float(np.percentile(v("ruido_db"), q)), 1) for q in (50, 95)],
        "duplicados": dup[:10], "n_duplicados": len(dup),
    }, ensure_ascii=False, indent=1), flush=True)
    if fazer_pronto:
        os.makedirs(os.path.join(raiz, base, "pronto"), exist_ok=True)
        for k, x in ok.items():
            p = next(pp for pp, _, _ in itens if os.path.basename(pp) == k)
            pronto(p, os.path.join(raiz, base, "pronto", k), x)
