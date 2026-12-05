"""Página de marcação de gênero/idade (2026-12-04): falas de voz aguda (180-300 Hz no canal central) dos títulos de
dados/treino, recortadas da voz PT separada (24 kHz), para o usuário dizer menino/menina/homem/mulher/não sei.
Por título, do tom mais alto ao mais baixo, sem repetir demais a mesma voz (ECAPA)."""
import json, os, subprocess, wave
import numpy as np

T = "F:/Projeto/transcritor-lib/dados/treino"
S = "F:/Projeto/transcritor-lib/dados/testes/marcar-genero"
COTA = {"malcolm_e02": 25, "malcolm_e03": 25, "malcolm_e04": 25, "derry_e00": 25, "lugar_silencioso": 5,
        "lugar_silencioso_dia_um": 10, "quase_irmaos": 10, "himym_s08e01": 10, "silent_hill_regresso": 5, "superman": 5}
LO, HI = 12 * np.log2(180), 12 * np.log2(300)


def voz(t):
    for d in ("emocao", "emocao-v7", "emocao-v8"):
        p = f"{T}/{d}/voz/{t}.wav"
        if os.path.exists(p):
            return p


itens = []
for t, cota in COTA.items():
    falas = json.load(open(f"{T}/emocao-v8/falas/{t}.json", encoding="utf-8"))
    e = np.load(f"{T}/emocao-v8/falas/{t}.ecapa.npy")
    e = e / (np.linalg.norm(e, axis=1, keepdims=True) + 1e-9)
    cand = [i for i, x in enumerate(falas) if x.get("tom") and LO <= x["tom"] <= HI
            and 0.8 <= x["fim_fala"] - x["inicio_fala"] <= 6 and x["confianca"] >= 0.6]
    cand.sort(key=lambda i: -falas[i]["tom"])
    escolhidas = []
    for i in cand:
        if len(escolhidas) >= cota:
            break
        if sum(float(e[i] @ e[j]) > 0.75 for j in escolhidas) >= 4:
            continue
        escolhidas.append(i)
    w = wave.open(voz(t))
    sr = w.getframerate()
    for i in sorted(escolhidas):
        x = falas[i]
        ini, fim = max(0.0, x["inicio_fala"] - 0.15), x["fim_fala"] + 0.15
        w.setpos(int(ini * sr))
        pcm = w.readframes(int((fim - ini) * sr))
        nome = f"{t}_{i:04d}"
        tmp = f"{S}/audio/{nome}.wav"
        with wave.open(tmp, "wb") as o:
            o.setnchannels(1); o.setsampwidth(2); o.setframerate(sr); o.writeframes(pcm)
        subprocess.run(["ffmpeg", "-v", "error", "-y", "-i", tmp, "-af", "loudnorm=I=-20", "-c:a", "aac", "-b:a", "96k",
                        f"{S}/audio/{nome}.m4a"], check=True)
        os.remove(tmp)
        itens.append({"id": nome, "titulo": t, "indice": i, "inicio": x["inicio_fala"], "fim": x["fim_fala"],
                      "texto": x["texto"], "hz": round(2 ** (x["tom"] / 12)), "audio": f"audio/{nome}.m4a"})
    print(t, len(escolhidas), flush=True)

json.dump(itens, open(f"{S}/falas.json", "w", encoding="utf-8"), ensure_ascii=False, indent=1)
html = open(os.path.join(os.path.dirname(os.path.abspath(__file__)), "modelo.html"), encoding="utf-8").read().replace("/*FALAS*/[]", json.dumps(itens, ensure_ascii=False))
open(f"{S}/index.html", "w", encoding="utf-8").write(html)
print("total", len(itens))
