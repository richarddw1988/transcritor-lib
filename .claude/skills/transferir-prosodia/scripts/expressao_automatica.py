"""Expressão vocal e sugestão de emoção automáticas (só CPU) para a página de marcação rápida: o usuário não marca a
expressão vocal; ela sai das medidas, e a emoção vem sugerida para ele só confirmar.

Por fala (voz separada em inglês, tempos de palavra do Whisper):
  - volume: nível dos quadros com som menos a mediana do episódio (sem identificar personagem: normal do episódio);
  - velocidade: sílabas/s sem as pausas sobre a mediana do episódio; 1ª metade × 2ª (acelera/desacelera);
  - entonação: faixa de tom (p90−p10, st) e fim (último quarto vozeado menos a mediana da fala);
  - voz: inclinação espectral, HNR e tremor (scripts/treino/emocao/qualidade.py) contra a mediana das falas da página;
  - recursos: pausas (silêncio pela energia ≥ 0,25 s), sílaba prolongada (duração/sílaba ≥ 2× a mediana), palavra
    enfatizada (soma dos z de tom, volume e duração ≥ 2,5);
  - trechos: a fala cortada nas pausas, com volume e velocidade de cada um;
  - emoção sugerida: as 2 mais altas do emotion2vec (≥ 0,15, sem contar neutro), intensidade = chance × 5; neutro
    quando ele passa de 0,6.
Os rótulos usam os nomes da lista do usuário. Sem personagem identificado, volume é relativo ao episódio (anotado na
saída). Grava {id: {"vocal": {grupo: [rótulos]}, "evidencias": [...], "trechos": [...], "emocoes": [...]}}.

  .venv-medidas/Scripts/python -X utf8 expressao_automatica.py <roteiro_camadas.json> <pasta emo (falas/, voz/)> <saida.json>
"""
import json
import os
import sys

import numpy as np

AQUI = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, AQUI)
sys.path.insert(0, os.path.join(AQUI, "..", "..", "..", "..", "scripts", "treino", "emocao"))
import juiz  # noqa: E402
import qualidade  # noqa: E402

ROTEIRO, EMO, SAIDA = sys.argv[1:4]
EMO_PT = {"angry": "Raiva", "happy": "Alegria", "sad": "Tristeza", "fearful": "Medo", "surprised": "Surpresa", "disgusted": "Nojo"}


def nivel_db(y, sr):
    q = sr // 25; n = len(y) // q
    if n < 2:
        return None
    db = 20 * np.log10(np.sqrt((y[: n * q].reshape(n, q) ** 2).mean(1)) + 1e-9)
    return float(db[db > db.max() - 30].mean())


def sps(ws, sil_total):
    if not ws:
        return None
    dur = ws[-1]["fim"] - ws[0]["inicio"] - sil_total
    s = juiz.silabas(juiz.normalizar(" ".join(w["texto"] for w in ws)))
    return s / max(dur, 0.3)


def tom_st(y, sr):
    import parselmouth
    hz = parselmouth.Sound(y, sampling_frequency=sr).to_pitch(time_step=0.01, pitch_floor=75, pitch_ceiling=650).selected_array["frequency"]
    st = 12 * np.log2(hz[hz > 0]) if (hz > 0).sum() >= 5 else np.array([])
    if len(st):
        med = np.median(st); longe = np.abs(st - med) > 9
        st[longe] -= 12 * np.round((st[longe] - med) / 12)
    return st


roteiro = json.load(open(ROTEIRO, encoding="utf-8"))
itens = roteiro["itens"]
titulos = sorted({it["titulo"] for it in itens})
vozes = {t: juiz.ler_wav(os.path.join(EMO, "voz", f"{t}.wav")) for t in titulos}
# normal do episódio: nível e velocidade de todas as falas
normal = {}
for t in titulos:
    x, sr = vozes[t]
    falas = json.load(open(os.path.join(EMO, "falas", f"{t}.json"), encoding="utf-8"))
    dbs, vs = [], []
    for f in falas:
        y = x[int(f["inicio_fala"] * sr):int(f["fim_fala"] * sr)]
        d = nivel_db(y, sr)
        if d is not None:
            dbs.append(d)
        w = [{"texto": p, "inicio": 0, "fim": 0} for p in f["texto"].split()]
        dur = f["fim_fala"] - f["inicio_fala"]
        if dur > 0.5:
            vs.append(juiz.silabas(juiz.normalizar(f["texto"])) / dur)
    normal[t] = {"db": float(np.median(dbs)), "sps": float(np.median(vs))}
emo = {}
for t in titulos:
    falas = json.load(open(os.path.join(EMO, "falas", f"{t}.json"), encoding="utf-8"))
    e2v = json.load(open(os.path.join(EMO, "falas", f"{t}.emo2vec.json"), encoding="utf-8"))
    for f, e in zip(falas, e2v):
        emo[(t, f["frase"])] = e

medidas = {}
for it in itens:
    x, sr = vozes[it["titulo"]]
    ws = it["palavras"]
    a, b = ws[0]["inicio"], ws[-1]["fim"]
    y = x[int(a * sr):int(b * sr)]
    rel = [{"texto": w["texto"], "inicio": w["inicio"] - a, "fim": w["fim"] - a} for w in ws]
    sil = [(t0, d) for t0, d in juiz.silencios(y, sr) if d >= juiz.PICOTE_MIN]
    st = tom_st(y, sr)
    q = qualidade.medir(y, sr)
    m = {"db": nivel_db(y, sr), "sps": sps(rel, sum(d for _, d in sil)), "sil": sil, "rel": rel, "st": st,
         "qual": {k: (q or {}).get("med", {}).get(k) for k in ("incl", "hnr", "trem")}}
    if len(rel) >= 2:
        ator = juiz.perfil_ator(y, sr, rel)
        dps = ator["dur"] / ator["sil"]
        z = np.nan_to_num(juiz._z(ator["st"])) + np.nan_to_num(juiz._z(ator["db"])) + np.nan_to_num(juiz._z(dps))
        m["enfase"] = (rel[int(np.argmax(z))]["texto"], float(z.max()))
        k = int(np.nanargmax(dps)); m["along"] = (rel[k]["texto"], float(dps[k] / max(np.nanmedian(dps), 1e-3)))
        meio = len(rel) // 2
        if meio >= 1 and len(rel) - meio >= 1:
            m["metades"] = (sps(rel[:meio], 0), sps(rel[meio:], 0))
    medidas[it["id"]] = m
qual_med = {k: float(np.median([m["qual"][k] for m in medidas.values() if m["qual"][k] is not None])) for k in ("incl", "hnr", "trem")}

saida = {"_nota": "volume e velocidade relativos à mediana do episódio (personagem não identificado); voz relativa à "
                  "mediana das falas da página; emoção sugerida pelo emotion2vec (só áudio)", "_normal": normal, "_qualidade_mediana": qual_med}
for it in itens:
    m = medidas[it["id"]]; n = normal[it["titulo"]]
    vocal = {"volume": [], "velocidade": [], "entonacao": [], "voz": [], "recursos": []}
    ev = []
    if m["db"] is not None:
        d = m["db"] - n["db"]; ev.append(f"volume {d:+.1f} dB do normal do episódio")
        vocal["volume"].append("Gritando" if d >= 10 else "Voz elevada" if d >= 5 else "Voz baixa" if d <= -6 else "Voz normal")
    if m["sps"]:
        r = m["sps"] / n["sps"]; ev.append(f"{m['sps']:.1f} sílabas/s ({r:.2f}× o episódio)")
        vocal["velocidade"].append("Muito lenta" if r <= 0.6 else "Lenta" if r <= 0.8 else "Rápida" if r >= 1.25 else "Normal")
    if m.get("metades") and all(m["metades"]):
        r = m["metades"][1] / m["metades"][0]
        if r >= 1.3:
            vocal["velocidade"].append("Acelerando progressivamente"); ev.append(f"2ª metade {r:.1f}× mais rápida")
        elif r <= 0.77:
            vocal["velocidade"].append("Desacelerando"); ev.append(f"2ª metade {1 / r:.1f}× mais lenta")
    if len(m["st"]) >= 10:
        faixa = float(np.percentile(m["st"], 90) - np.percentile(m["st"], 10))
        fim = float(np.median(m["st"][-max(3, len(m["st"]) // 4):]) - np.median(m["st"]))
        ev.append(f"faixa de tom {faixa:.1f} st, fim {fim:+.1f} st")
        if faixa < 2.5:
            vocal["entonacao"].append("Monótona")
        elif faixa > 9:
            vocal["entonacao"].append("Dramática")
        if fim >= 2:
            vocal["entonacao"].append("Ascendente")
        elif fim <= -2:
            vocal["entonacao"].append("Descendente")
    qv = m["qual"]
    if qv["incl"] is not None and qv["incl"] - qual_med["incl"] >= 3:
        vocal["voz"].append("Voz comprimida ou tensa"); ev.append(f"esforço vocal {qv['incl'] - qual_med['incl']:+.1f} dB")
    if qv["hnr"] is not None and qv["hnr"] - qual_med["hnr"] <= -4:
        vocal["voz"].append("Voz soprosa"); ev.append(f"HNR {qv['hnr'] - qual_med['hnr']:+.1f} dB")
    if qv["trem"] is not None and qv["trem"] - qual_med["trem"] >= 0.3:
        vocal["voz"].append("Voz trêmula"); ev.append(f"tremor {qv['trem'] - qual_med['trem']:+.2f} st")
    if m["sil"]:
        vocal["recursos"].append("Pausas intencionais")
        ev.append("pausa de " + ", ".join(f"{d:.2f} s em {t0:.1f} s" for t0, d in m["sil"]))
    if m.get("along") and m["along"][1] >= 2:
        vocal["recursos"].append("Sílabas prolongadas"); ev.append(f"“{m['along'][0]}” {m['along'][1]:.1f}× mais longa por sílaba")
    if m.get("enfase") and m["enfase"][1] >= 2.5:
        vocal["recursos"].append("Palavras enfatizadas"); ev.append(f"ênfase em “{m['enfase'][0]}”")
    # trechos: corte nas pausas
    cortes = [t0 + d / 2 for t0, d in m["sil"]]
    grupos, atual = [], []
    for w in m["rel"]:
        if atual and any(atual[-1]["fim"] <= c <= w["inicio"] + 0.05 for c in cortes):
            grupos.append(atual); atual = []
        atual.append(w)
    grupos.append(atual)
    x, sr = vozes[it["titulo"]]; a0 = it["palavras"][0]["inicio"]
    trechos = []
    for g in grupos:
        yy = x[int((a0 + g[0]["inicio"]) * sr):int((a0 + g[-1]["fim"]) * sr)]
        d = nivel_db(yy, sr); v = sps(g, 0)
        trechos.append({"texto": " ".join(w["texto"] for w in g), "inicio": round(a0 + g[0]["inicio"], 2), "fim": round(a0 + g[-1]["fim"], 2),
                        "volume_db": None if d is None else round(d - n["db"], 1), "silabas_s": None if not v else round(v, 1)})
    e = emo.get((it["titulo"], it["frase"])) or {}
    sug = sorted(((v, k) for k, v in e.items() if k in EMO_PT and v >= 0.15), reverse=True)[:2]
    emocoes = [{"emocao": EMO_PT[k], "intensidade": max(1, round(v * 5))} for v, k in sug]
    if not emocoes or e.get("neutral", 0) >= 0.6:
        emocoes = [{"emocao": "Neutro (sem emoção marcada)", "intensidade": 0}] + emocoes[:1]
    saida[it["id"]] = {"vocal": {g: v for g, v in vocal.items() if v}, "evidencias": ev, "trechos": trechos, "emocoes": emocoes,
                       "emotion2vec": {k: round(v, 2) for k, v in e.items() if v >= 0.05}}
    print(it["id"], emocoes, vocal, flush=True)
json.dump(saida, open(SAIDA, "w", encoding="utf-8"), ensure_ascii=False, indent=1)
print(len(itens), "falas ->", SAIDA)
