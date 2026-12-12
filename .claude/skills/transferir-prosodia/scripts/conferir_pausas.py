"""Confere onde caíram as pausas das vozes escolhidas pelo juiz: cada silêncio ≥ 0,08 s (18 dB abaixo do p90, como
pausas_do_ator) e a última palavra antes dele (Whisper só no pedaço até o meio do silêncio), contra as pausas pedidas no
texto_moss. Só mede vozes já julgadas.
  .venv-medidas/Scripts/python -X utf8 conferir_pausas.py roteiro.json braço [braço ...]"""
import json, os, re, sys
import numpy as np
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import juiz  # noqa: E402

r = json.load(open(sys.argv[1], encoding="utf-8"))
saida = {}
for b in sys.argv[2:]:
    for nome, fala in r["falas"].items():
        arq = os.path.join(r["saida"], b, f"{nome}.wav")
        if not os.path.exists(arq):
            continue
        x, sr = juiz.ler_wav(arq)
        q = int(0.005 * sr); n = len(x) // q
        db = 20 * np.log10(np.sqrt((x[: n * q].reshape(n, q) ** 2).mean(1)) + 1e-9)
        voz = np.where(db > db.max() - 30)[0]
        baixo = db < np.percentile(db, 90) - 18
        sil, i = [], voz[0]
        while i < voz[-1]:
            if baixo[i]:
                j = i
                while j < voz[-1] and baixo[j]:
                    j += 1
                if (j - i) * 0.005 >= 0.08:
                    antes = juiz.transcrever(x[: int((i + j) / 2 * q)], sr)
                    sil.append({"t": round(i * 0.005, 2), "dur": round((j - i) * 0.005, 2),
                                "depois_de": antes[-1]["texto"] if antes else ""})
                i = j
            else:
                i += 1
        pedidas = [(m.group(1).split()[-1], float(m.group(2))) for m in
                   re.finditer(r"([^\[\]]+?)\s*\[pause ([\d.]+)s\]", fala.get("texto_moss", ""))]
        saida[f"{b}/{nome}"] = {"pedidas": pedidas, "achadas": sil}
        print(b, nome, "pedidas:", pedidas, "| achadas:", [(s["depois_de"], s["dur"]) for s in sil], flush=True)
json.dump(saida, open(os.path.join(r["saida"], "pausas.json"), "w", encoding="utf-8"), ensure_ascii=False, indent=1)
