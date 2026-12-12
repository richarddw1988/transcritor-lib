"""Conjunto de teste de atuação: falas da dublagem profissional BR dos títulos que ficaram FORA do treino da voz
(sorveteiro, thunderbolts_TESTE), escolhidas pelas medidas em 11 tipos, para a bancada comparar original × dublagem.

Tipos (e a régua de cada um; tom/volume relativos ao normal da voz, como no treino):
  neutra          emotion2vec neutral ≥ 0,8, |volume| < 2 dB, |tom| < 1,5 st, sem pausa
  raiva           angry ≥ 0,6, entrega normal
  grito           volume ≥ +6 dB e tom ≥ +4 st
  sussurro        entrega whisper (reforcos.py) ou volume ≤ −8 dB
  tristeza        sad ≥ 0,6
  medo            fearful ≥ 0,5
  ironia          não há medida: fica vazio (o emotion2vec não tem ironia) — escolher de ouvido
  normal→grito    2ª metade ≥ 6 dB e ≥ 3 st acima da 1ª
  pausas          pausa de 0,4 s ou mais no meio (energia)
  palavra lenta   uma palavra com duração por sílaba ≥ 2,5× a mediana da fala
  ênfase          uma palavra com destaque (z de tom + volume + duração) ≥ 3,5
Até N por tipo (as mais marcadas), 1,5 a 8 s, sem resíduo de música (residuo.py ≤ −10). Grava conjunto.json com o
título, índice, tempos, texto e as medidas que o colocaram no tipo.

  .venv-medidas\\Scripts\\python scripts/treino/emocao/conjunto_atuacao.py dados/treino <saida.json> [N]
"""
import json
import os
import sys

import numpy as np

T, SAIDA = sys.argv[1], sys.argv[2]
N = int(sys.argv[3]) if len(sys.argv) > 3 else 5
TITULOS = ["sorveteiro", "thunderbolts_TESTE"]


def z(v):
    v = np.array([np.nan if a is None else a for a in v], float)
    ok = ~np.isnan(v)
    if ok.sum() < 2 or np.nanstd(v) < 1e-9:
        return np.zeros(len(v))
    return np.nan_to_num((v - np.nanmean(v)) / np.nanstd(v))


tipos = {k: [] for k in ["neutra", "raiva", "grito", "sussurro", "tristeza", "medo", "ironia", "normal→grito", "pausas", "palavra lenta", "ênfase"]}
for t in TITULOS:
    base = f"{T}/emocao-v8/falas/{t}"
    if not os.path.exists(f"{base}.json"):
        continue
    falas = json.load(open(f"{base}.json", encoding="utf-8"))
    rot = json.load(open(f"{base}.rotulos.json", encoding="utf-8"))
    emo = json.load(open(f"{base}.emo2vec.json", encoding="utf-8"))
    res = json.load(open(f"{base}.residuo.json", encoding="utf-8")) if os.path.exists(f"{base}.residuo.json") else [None] * len(falas)
    cur_p = f"{T}/emocao-v13/curvas/{t}.curva.json"
    curvas = json.load(open(cur_p, encoding="utf-8")) if os.path.exists(cur_p) else [None] * len(falas)
    pro_p = f"{T}/emocao-v11/prosodia/{t}.prosodia.json"
    pro = json.load(open(pro_p, encoding="utf-8")) if os.path.exists(pro_p) else [None] * len(falas)
    trp = [f"{T}/{d}/midias/{t}.pt.mka.transcricao.json" for d in ("emocao", "emocao-v7", "emocao-v8")]
    trp = next((p for p in trp if os.path.exists(p)), None)
    frases = json.load(open(trp, encoding="utf-8"))["frases"] if trp else None
    for i, (f, r, e, c, z_) in enumerate(zip(falas, rot, emo, curvas, pro)):
        d = f["fim"] - f["inicio"]
        if not (1.5 <= d <= 8) or (res[i] is not None and res[i] > -10) or not c:
            continue
        vol, tom = r.get("volume_db") or 0, r.get("tom_st") or 0
        item = {"titulo": t, "indice": i, "inicio": f["inicio"], "fim": f["fim"], "texto": f["texto"],
                "volume_db": vol, "tom_st": tom, "emocao": {k: round(v, 2) for k, v in e.items() if v >= 0.05}}
        pausas = []
        if "pausa" in c:
            p = np.array(c["pausa"]); k = 0
            while k < len(p):
                if p[k]:
                    j = k
                    while j < len(p) and p[j]:
                        j += 1
                    pausas.append((j - k) * 0.04); k = j
                else:
                    k += 1
        def por(nome, forca, **extra):
            tipos[nome].append((forca, item | extra))
        if e.get("neutral", 0) >= 0.8 and abs(vol) < 2 and abs(tom) < 1.5 and not pausas:
            por("neutra", e["neutral"])
        if e.get("angry", 0) >= 0.6 and r["entrega"] == "normal":
            por("raiva", e["angry"])
        if vol >= 6 and tom >= 4:
            por("grito", vol + tom)
        if r["entrega"] == "whisper" or vol <= -8:
            por("sussurro", -vol)
        if e.get("sad", 0) >= 0.6:
            por("tristeza", e["sad"])
        if e.get("fearful", 0) >= 0.5:
            por("medo", e["fearful"])
        st = [v for v in c["st"] if v is not None]; db = c["db"]
        if len(st) >= 10:
            h = len(c["st"]) // 2
            s1 = [v for v in c["st"][:h] if v is not None]; s2 = [v for v in c["st"][h:] if v is not None]
            d1 = [v for v in db[:h] if v is not None]; d2 = [v for v in db[h:] if v is not None]
            if s1 and s2 and d1 and d2:
                dst, ddb = np.median(s2) - np.median(s1), np.mean(d2) - np.mean(d1)
                if ddb >= 6 and dst >= 3:
                    por("normal→grito", ddb + dst, subida_db=round(ddb, 1), subida_st=round(dst, 1))
        if pausas and max(pausas) >= 0.4:
            por("pausas", max(pausas), maior_pausa=round(max(pausas), 2))
        if frases is not None and f.get("indice") is not None:
            ws = frases[f["indice"]].get("palavras") or []
            if len(ws) >= 4:
                sil = np.array([max(1, sum(1 for _ in __import__("re").finditer(r"[aeiouyáéíóúâêôãõ]+", w["texto"].lower()))) for w in ws], float)
                dps = np.array([w["fim"] - w["inicio"] for w in ws]) / sil
                k = int(np.argmax(dps))
                if dps[k] >= 2.5 * np.median(dps):
                    por("palavra lenta", float(dps[k] / np.median(dps)), palavra=ws[k]["texto"], vezes=round(float(dps[k] / np.median(dps)), 1))
                if z_ and len(z_.get("st") or []) == len(ws):
                    dz = z(z_["st"]) + z(z_["db"]) + z(dps)
                    k = int(np.argmax(dz))
                    if dz[k] >= 3.5:
                        por("ênfase", float(dz[k]), palavra=ws[k]["texto"], destaque=round(float(dz[k]), 1))

conjunto = {k: [it for _, it in sorted(v, key=lambda a: -a[0])[:N]] for k, v in tipos.items()}
for k, v in conjunto.items():
    print(f"{k}: {len(v)} (de {len(tipos[k])})", flush=True)
json.dump({"titulos": TITULOS, "por_tipo": N, "tipos": conjunto, "malcolm": ["0m33", "3m46", "4m18a", "4m18b", "8m12a", "8m12b"]},
          open(SAIDA, "w", encoding="utf-8"), ensure_ascii=False, indent=1)
