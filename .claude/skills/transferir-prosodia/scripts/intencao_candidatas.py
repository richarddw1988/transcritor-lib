"""Falas candidatas a ironia/sarcasmo (e controles) para o usuário marcar de ouvido: a régua da intenção pragmática
(MapaDeAtuacao.Intencao). Para cada fala em inglês (transcrição com palavras + voz separada):
  - texto: o gemma3:12b lê a fala com 2 anteriores e 1 seguinte e dá a chance de não literal, o tipo e a valência
    literal (pedido em lotes de 8 falas);
  - voz: valência do emotion2vec (falas/<t>.emo2vec.json de rotular_audio.py, rodado na CPU) e a pista vocal
    (destaque da palavra mais marcada, palavra alongada; juiz.perfil_ator);
  - descompasso = |valência literal − valência da voz| / 2.
Escolhe N (40): metade as de maior nota (texto + confirmação), um quarto controles (texto baixo, para medir falso
positivo) e um quarto as de voz marcada com texto baixo/médio. Grava candidatas.json com tudo que pesou.

  .venv-medidas/Scripts/python -X utf8 intencao_candidatas.py <pasta emo (falas/ e voz/)> <transcricoes/> <saida.json> [N] [--modelo gemma4:12b]
(Com outro modelo, só as pistas importam: compare "todas" dos dois contra as marcações do usuário.)
Precisa do Ollama (11434) com gemma3:12b; descarregue no fim (keep_alive 0; nunca pare o contêiner).
"""
import json
import os
import sys
import urllib.request

import numpy as np

AQUI = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, AQUI)
import juiz  # noqa: E402

MODELO = sys.argv[sys.argv.index("--modelo") + 1] if "--modelo" in sys.argv else "gemma3:12b"
ARGS = [a for k, a in enumerate(sys.argv) if a != "--modelo" and (k == 0 or sys.argv[k - 1] != "--modelo")]
PASTA, TRANS, SAIDA = ARGS[1:4]
N = int(ARGS[4]) if len(ARGS) > 4 else 40
TIPOS = ["literal", "irony", "sarcasm", "mockery", "provocation", "double_meaning", "passive_aggressive",
         "ironic_compliment", "disguised_criticism", "exaggeration"]
SISTEMA = (
    "You read lines of a TV comedy script in English and judge pragmatic intent from the TEXT and its context only. "
    "For each numbered line give: non_literal (0 to 1, the chance the speaker does not mean the literal sense: irony, "
    "sarcasm, mockery, provocation, double meaning, passive aggressiveness, ironic compliment, disguised criticism, "
    "deliberate exaggeration), type (one of " + ", ".join(TIPOS) + "; 'literal' when sincere) and literal_valence "
    "(-1 negative to +1 positive: the sentiment of the words taken literally). Most lines are sincere; do not guess "
    "irony without a reason in the text or context. Reply only JSON: {\"lines\": [{\"n\": 1, \"non_literal\": 0.1, "
    "\"type\": \"literal\", \"literal_valence\": 0.0}, ...]} with one entry per numbered line.")
CIRC = {"angry": -0.6, "disgusted": -0.7, "fearful": -0.6, "happy": 0.8, "neutral": 0.0, "sad": -0.7, "surprised": 0.3}


def gemma(linhas, contexto):
    corpo = {"model": MODELO, "stream": False, "think": False, "format": "json", "options": {"temperature": 0, "num_predict": 60 * len(linhas) + 50},
             "messages": [{"role": "system", "content": SISTEMA},
                          {"role": "user", "content": json.dumps({"context_before": contexto, "lines": linhas}, ensure_ascii=False)}]}
    q = urllib.request.Request("http://127.0.0.1:11434/api/chat", data=json.dumps(corpo).encode(), headers={"Content-Type": "application/json"})
    try:
        return {d["n"]: d for d in json.loads(json.loads(urllib.request.urlopen(q, timeout=600).read())["message"]["content"])["lines"]}
    except Exception as e:  # resposta ilegível: lote sem pistas
        print("gemma:", e, flush=True)
        return {}


itens = []
for arq in sorted(os.listdir(os.path.join(PASTA, "falas"))):
    if not arq.endswith(".json") or arq.count(".") > 1:
        continue
    t = arq[:-5]
    falas = json.load(open(os.path.join(PASTA, "falas", arq), encoding="utf-8"))
    emo = json.load(open(os.path.join(PASTA, "falas", f"{t}.emo2vec.json"), encoding="utf-8"))
    frases = json.load(open(os.path.join(TRANS, f"{t}.json"), encoding="utf-8"))["frases"]
    x, sr = juiz.ler_wav(os.path.join(PASTA, "voz", f"{t}.wav"))
    for k in range(0, len(falas), 8):
        lote = falas[k:k + 8]
        ctx = [frases[j]["texto"] for j in range(max(0, lote[0]["frase"] - 2), lote[0]["frase"])]
        linhas = [{"n": i + 1, "text": f["texto"], "next": frases[f["frase"] + 1]["texto"] if f["frase"] + 1 < len(frases) else ""}
                  for i, f in enumerate(lote)]
        res = gemma(linhas, ctx)
        for i, f in enumerate(lote):
            g = res.get(i + 1) or {}
            e = emo[k + i] or {}
            soma = sum(v for c, v in e.items() if c in CIRC)
            val_voz = sum(CIRC[c] * v for c, v in e.items() if c in CIRC) / soma if soma else None
            ws = frases[f["frase"]].get("palavras") or []
            vocal = None
            if len(ws) >= 2:
                ator = juiz.perfil_ator(x, sr, ws)
                dps = ator["dur"] / ator["sil"]
                ze = np.nan_to_num(juiz._z(ator["st"])) + np.nan_to_num(juiz._z(ator["db"])) + np.nan_to_num(juiz._z(dps))
                along = float(np.nanmax(dps) / max(np.nanmedian(dps), 1e-3))
                vocal = max(min(max((float(ze.max()) - 2) / 3, 0), 1), min(max((along - 1.5) / 2, 0), 1))
            vt = g.get("literal_valence")
            desc = abs(vt - val_voz) / 2 if isinstance(vt, (int, float)) and val_voz is not None else None
            nl = float(g.get("non_literal") or 0)
            conf = max([v for v in (vocal, desc) if v is not None] or [0])
            itens.append({"titulo": t, "frase": f["frase"], "inicio": f["inicio_fala"], "fim": f["fim_fala"], "texto": f["texto"],
                          "antes": frases[f["frase"] - 1]["texto"] if f["frase"] else "", "nao_literal": round(nl, 2),
                          "tipo": g.get("type"), "valencia_literal": vt, "valencia_voz": None if val_voz is None else round(val_voz, 2),
                          "pista_vocal": None if vocal is None else round(vocal, 2), "descompasso": None if desc is None else round(desc, 2),
                          "nota": round(0.5 * nl + 0.5 * conf, 3), "emocao_voz": max(e, key=e.get) if e else None})
        print(t, k + len(lote), "/", len(falas), flush=True)

rng = np.random.default_rng(0)
altas = sorted([i for i in itens if i["nao_literal"] >= 0.4], key=lambda i: -i["nota"])[: N // 2]
usadas = {(i["titulo"], i["frase"]) for i in altas}
voz = sorted([i for i in itens if (i["titulo"], i["frase"]) not in usadas and i["nao_literal"] < 0.4 and (i["pista_vocal"] or 0) >= 0.5],
             key=lambda i: -(i["pista_vocal"] or 0))[: N // 4]
usadas |= {(i["titulo"], i["frase"]) for i in voz}
baixas = [i for i in itens if (i["titulo"], i["frase"]) not in usadas and i["nao_literal"] <= 0.15]
controles = [baixas[j] for j in rng.choice(len(baixas), min(len(baixas), N - len(altas) - len(voz)), replace=False)] if baixas else []
escolha = [{**i, "grupo": g} for g, v in (("texto_e_voz", altas), ("so_voz", voz), ("controle", controles)) for i in v]
rng.shuffle(escolha)
json.dump({"total_falas": len(itens), "candidatas": escolha, "todas": itens}, open(SAIDA, "w", encoding="utf-8"), ensure_ascii=False, indent=1)
print(f"{len(itens)} falas; {len(altas)} pelo texto+voz, {len(voz)} só voz, {len(controles)} controles", flush=True)
