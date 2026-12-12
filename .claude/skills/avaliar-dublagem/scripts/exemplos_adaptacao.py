"""Exemplos de adaptação para o LLM (o "guia" do gemma): pares fala em inglês -> fala da dublagem profissional
brasileira do MESMO episódio, alinhados pelo tempo, com o que foi medido no inglês (trechos entre pausas com os
segundos e a palavra enfatizada), no mesmo formato que traducao_medida.py manda ao LLM.

Use um episódio que NÃO seja a mídia de teste (Malcolm S01E01): o padrão é o Malcolm E02 (mesma série, fora do teste).
  .venv-medidas/Scripts/python -X utf8 .claude/skills/avaliar-dublagem/scripts/exemplos_adaptacao.py <saida.json> [N] [titulo]
Entradas (dados/treinos): deteccao/risada/voz/<titulo>.wav (voz separada do inglês), deteccao/risada/transcricoes/<titulo>.json (inglês
com palavras), omnivoice/base-v1-v4/midias/<titulo>.pt.mka.transcricao.json (faixa PT-BR profissional).
Par aceito: inglês com 5+ palavras e 1,5-6 s; fala PT começando e terminando a até 0,4 s da inglesa. Escolhe N (8)
espalhados pelo episódio, metade com pausa no meio.
"""
import json
import os
import sys

import numpy as np

AQUI = os.path.dirname(os.path.abspath(__file__))
R = os.path.abspath(os.path.join(AQUI, "..", "..", "..", "..")).replace("\\", "/")
sys.path.insert(0, f"{R}/.claude/skills/transferir-prosodia/scripts")
sys.path.insert(0, AQUI)
import juiz  # noqa: E402

SAIDA = sys.argv[1]
N = int(sys.argv[2]) if len(sys.argv) > 2 else 8
T = sys.argv[3] if len(sys.argv) > 3 else "malcolm_e02"
D = f"{R}/dados/treinos"
en, sr = juiz.ler_wav(f"{D}/deteccao/risada/voz/{T}.wav")
fe = json.load(open(f"{D}/deteccao/risada/transcricoes/{T}.json", encoding="utf-8"))["frases"]
fp = json.load(open(f"{D}/omnivoice/base-v1-v4/midias/{T}.pt.mka.transcricao.json", encoding="utf-8"))["frases"]


def segmentos(ws):
    a, b = ws[0]["inicio"], ws[-1]["fim"]
    cortes = [a + t + d / 2 for t, d in juiz.silencios(en[int(a * sr):int(b * sr)], sr) if d >= 0.2]
    grupos, atual = [], []
    for w in ws:
        if cortes and w["inicio"] > cortes[0] and atual:
            grupos.append(atual); atual = []
            cortes.pop(0)
        atual.append(w)
    grupos.append(atual)
    return [{"text": " ".join(w["texto"] for w in g).strip(), "seconds": round(g[-1]["fim"] - g[0]["inicio"], 2)} for g in grupos]


pares = []
for f in fe:
    ws = f.get("palavras") or []
    d = f["fim"] - f["inicio"]
    if len(ws) < 5 or not (1.5 <= d <= 6):
        continue
    pt = [p for p in fp if abs(p["inicio"] - f["inicio"]) <= 0.4 and abs(p["fim"] - f["fim"]) <= 0.4]
    if len(pt) != 1 or len(pt[0]["texto"].split()) < 3:
        continue
    ator = juiz.perfil_ator(en, sr, ws)
    ze = np.nan_to_num(juiz._z(ator["st"])) + np.nan_to_num(juiz._z(ator["db"])) + np.nan_to_num(juiz._z(ator["dur"] / ator["sil"]))
    seg = segmentos(ws)
    pares.append({"inicio": f["inicio"], "original": f["texto"].strip(), "emphasized_word": ws[int(np.argmax(ze))]["texto"].strip(".,!?"),
                  "segments": seg, "dub": pt[0]["texto"].strip()})

com = [p for p in pares if len(p["segments"]) > 1]; sem = [p for p in pares if len(p["segments"]) == 1]
escolha = lambda v, k: [v[int(i)] for i in np.linspace(0, len(v) - 1, k)] if len(v) >= k else v  # noqa: E731
ex = sorted(escolha(com, N // 2) + escolha(sem, N - min(len(com), N // 2)), key=lambda p: p["inicio"])
json.dump({"titulo": T, "pares_achados": len(pares), "exemplos": ex}, open(SAIDA, "w", encoding="utf-8"), ensure_ascii=False, indent=1)
print(f"{len(pares)} pares, {len(com)} com pausa; {len(ex)} exemplos")
for p in ex:
    print(" ", p["original"], "|", [s["text"] for s in p["segments"]], "->", p["dub"])
