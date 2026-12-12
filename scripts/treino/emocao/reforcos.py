"""Reforços do adaptador v6, medidos no alvo (voz separada da dublagem, 24 kHz), sem GPU:
  - perguntas (texto termina em "?") cujo tom sobe no fim (últimos 30% da fala menos o resto > 0,5 st);
  - sussurros de verdade: falas com a entrega "whisper" nas etiquetas e menos de 35% dos quadros com tom (o resto é fala
    baixa, não sussurro).
Na dublagem profissional dos títulos de treino, a pergunta termina caindo na mediana (−1,9 st; 20% sobem, amostra de 120):
só as que sobem entram como reforço.

uso (na imagem do dublador, que tem soundfile): python reforcos.py /dados saida.json [--excluir sorveteiro]
Saída: {"perguntas_sobem": [[título, índice, st], ...], "sussurros": [[título, índice, fração com tom], ...],
        "sussurros_falsos": [[título, índice, fração], ...]}
"""
import glob
import json
import os
import sys

import numpy as np
import soundfile

SOBE_ST = 0.5
SUSSURRO_TOM = 0.35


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
        out.append(12 * np.log2(sr / k) if ac[k] / ac[0] > .5 and lo + 1 < k < hi - 1 else np.nan)
    return np.array(out)


def final(t):
    v = np.flatnonzero(~np.isnan(t))
    if len(v) < 10:
        return None
    t = t[v[0]:v[-1] + 1]
    c = int(len(t) * .7)
    return float(np.nanmedian(t[c:]) - np.nanmedian(t[:c]))


def main():
    dados, saida = sys.argv[1], sys.argv[2]
    excluir = set(sys.argv[sys.argv.index("--excluir") + 1:]) if "--excluir" in sys.argv else set()
    res = {"perguntas_sobem": [], "perguntas_total": 0, "sussurros": [], "sussurros_falsos": []}
    for p in sorted(glob.glob(os.path.join(dados, "falas", "*.rotulos.json"))):
        nome = os.path.basename(p)[:-len(".rotulos.json")]
        if nome in excluir:
            continue
        rot = json.load(open(p, encoding="utf-8"))
        falas = json.load(open(os.path.join(dados, "falas", f"{nome}.json"), encoding="utf-8"))
        audio, sr = soundfile.read(os.path.join(dados, "voz", f"{nome}.wav"), dtype="float32")
        for i, (f, r) in enumerate(zip(falas, rot)):
            pergunta = f["texto"].strip().endswith("?")
            if not pergunta and r.get("entrega") != "whisper":
                continue
            t = tons(audio[int(f["inicio_fala"] * sr):int(f["fim_fala"] * sr)], sr)
            if pergunta and f.get("fim_limpo"):
                res["perguntas_total"] += 1
                st = final(t)
                if st is not None and st > SOBE_ST:
                    res["perguntas_sobem"].append([nome, i, round(st, 1)])
            if r.get("entrega") == "whisper":
                fr = round(float(np.mean(~np.isnan(t))), 2) if len(t) else 1.0
                (res["sussurros"] if fr < SUSSURRO_TOM else res["sussurros_falsos"]).append([nome, i, fr])
        print(nome, flush=True)
    json.dump(res, open(saida, "w", encoding="utf-8"), indent=0, ensure_ascii=False)
    print({k: len(v) if isinstance(v, list) else v for k, v in res.items()})


if __name__ == "__main__":
    main()
