"""Etiqueta de emoção da dublagem (o mesmo pedido da lib: AdaptadorDublagemOllama.InstrucaoEmocao, lotes de 8 falas
com 3 antes e 2 depois) por um modelo do Ollama, medida contra o áudio do original nas falas do Malcolm S01E01 (v37):
  - grito: "shouting" contra o tom medido do original ≥ +4 st acima do normal do personagem (avaliacao.json da v37);
    acerto, falsos positivos e falsos negativos;
  - emoção: concordância com a classe mais alta do emotion2vec no inglês (dados/testes/intencao/emo, rotular_audio.py),
    só nas falas em que o emotion2vec passa de 0,5;
  - tempo por pedido e VRAM do modelo (api/ps).
  .venv-medidas/Scripts/python -X utf8 emocao_lado_a_lado.py <saida.json> [--modelo gemma4:12b]
"""
import collections
import json
import re
import sys
import time
import urllib.request

import numpy as np

R = "F:/Projeto/transcritor-lib"
MODELO = sys.argv[sys.argv.index("--modelo") + 1] if "--modelo" in sys.argv else "gemma3:12b"
SAIDA = sys.argv[1]
cs = open(f"{R}/src/Transcritor.Traducao/AdaptadorDublagemOllama.cs", encoding="utf-8").read()
bloco = cs[cs.index("internal const string InstrucaoEmocao ="):cs.index("private static readonly JsonElement EsquemaEmocao")]
INSTRUCAO = "".join(json.loads(f'"{m}"') for m in re.findall(r'"((?:[^"\\]|\\.)*)"', bloco))
V = f"{R}/dados/dublagens/versoes/v37/e01leg_10min.v37.pt.revisar.mkv"
falas = json.load(open(f"{V}.dublagem.json", encoding="utf-8"))
aval = {round(a["inicio"], 2): a for a in json.load(open(f"{V}.avaliacao.json", encoding="utf-8"))["falas"]}
emo_falas = json.load(open(f"{R}/dados/testes/intencao/emo/falas/malcolm_e01.json", encoding="utf-8"))
emo = json.load(open(f"{R}/dados/testes/intencao/emo/falas/malcolm_e01.emo2vec.json", encoding="utf-8"))
MAPA = {"angry": "angry", "happy": "happy", "sad": "sad", "fearful": "scared", "surprised": "surprised", "neutral": "neutral"}

# tom do original acima do normal de cada personagem
tons = collections.defaultdict(list)
for f in falas:
    m = ((aval.get(round(f["inicio"], 2)) or {}).get("notas") or {}).get("medidas") or {}
    hz = (m.get("original") or {}).get("tomMedianaHz")
    f["_hz"] = hz
    if hz:
        tons[f.get("falante")].append(hz)
normal = {k: np.median(v) for k, v in tons.items()}
for f in falas:
    f["_st"] = round(12 * np.log2(f["_hz"] / normal[f.get("falante")]), 1) if f["_hz"] else None
    perto = [(e, ef) for e, ef in zip(emo, emo_falas) if e and ef["inicio_fala"] < f["fim"] and ef["fim_fala"] > f["inicio"]]
    if perto:
        e = max(perto, key=lambda p: min(p[1]["fim_fala"], f["fim"]) - max(p[1]["inicio_fala"], f["inicio"]))[0]
        top = max(e, key=e.get)
        f["_emo"] = MAPA.get(top) if e[top] >= 0.5 else None
    else:
        f["_emo"] = None

tempos, saida = [], []
for k in range(0, len(falas), 8):
    lote = falas[k:k + 8]
    usuario = {"antes": [g["original"] for g in falas[max(0, k - 3):k]],
               "falas": [{"n": i + 1, "texto": f["original"], "volume_db": None, "tom_st": f["_st"], "ritmo": None} for i, f in enumerate(lote)],
               "depois": [g["original"] for g in falas[k + 8:k + 10]]}
    corpo = {"model": MODELO, "stream": False, "think": False, "format": "json", "options": {"temperature": 0, "num_predict": 100 + 40 * len(lote)},
             "messages": [{"role": "system", "content": INSTRUCAO}, {"role": "user", "content": json.dumps(usuario, ensure_ascii=False)}]}
    t0 = time.time()
    try:
        q = urllib.request.Request("http://127.0.0.1:11434/api/chat", data=json.dumps(corpo).encode(), headers={"Content-Type": "application/json"})
        res = {d["n"]: d for d in json.loads(json.loads(urllib.request.urlopen(q, timeout=600).read())["message"]["content"])["falas"]}
    except Exception as e:  # resposta ilegível: lote sem etiqueta
        print("erro:", e, flush=True); res = {}
    tempos.append(time.time() - t0)
    for i, f in enumerate(lote):
        d = res.get(i + 1) or {}
        saida.append({"inicio": f["inicio"], "original": f["original"], "tom_st": f["_st"], "emo2vec": f["_emo"],
                      "emocao": d.get("emocao"), "entrega": d.get("entrega")})
    print(MODELO, k + len(lote), "/", len(falas), flush=True)

com_tom = [s for s in saida if s["tom_st"] is not None]
grito = [bool(s["tom_st"] >= 4) for s in com_tom]; disse = [s["entrega"] == "shouting" for s in com_tom]
vp = sum(a and b for a, b in zip(grito, disse)); fp = sum(b and not a for a, b in zip(grito, disse)); fn = sum(a and not b for a, b in zip(grito, disse))
com_emo = [s for s in saida if s["emo2vec"]]
try:  # a /api/ps do Ollama 0.40 informa a VRAM do gemma4 errada (1,35 GB para ~9 GB): pelo nvidia-smi
    import subprocess
    vram = round(int(subprocess.run(["nvidia-smi", "--query-gpu=memory.used", "--format=csv,noheader,nounits"],
                                    capture_output=True, text=True, timeout=20).stdout.split()[0]) / 1024, 2)
except Exception:
    vram = None
resumo = {"modelo": MODELO, "falas": len(saida), "gritos_medidos": sum(grito), "shouting_certos": vp, "shouting_falsos": fp, "gritos_perdidos": fn,
          "emocao_igual_emo2vec": round(float(np.mean([s["emocao"] == s["emo2vec"] for s in com_emo])), 3) if com_emo else None,
          "falas_com_emo2vec": len(com_emo), "nao_neutras": sum(1 for s in saida if s["emocao"] not in (None, "neutral")),
          "s_por_lote_mediana": round(float(np.median(tempos)), 2), "vram_gb_em_uso": vram}
print(json.dumps(resumo, ensure_ascii=False))
json.dump({"resumo": resumo, "falas": saida}, open(SAIDA, "w", encoding="utf-8"), ensure_ascii=False, indent=1)
