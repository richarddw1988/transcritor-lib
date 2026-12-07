"""A emoção que um LLM do Ollama ouve no áudio bate com o rótulo dos atores? Mede o gemma4 (áudio no campo "images")
nas bases rotuladas já baixadas: emoUERJ (pt-BR) e CREMA-D (en-US), N falas sorteadas por classe (dados/conjuntos/emocao,
mesma lista e descartes de scripts/treino/emocao/avaliar_bases.py). Régua de comparação: o emotion2vec+ large deu
acerto equilibrado 0,79 (emoUERJ) e 0,87 (CREMA-D). A frente do AirLLM mediu o Gemma 4 12B (HF) no acaso na emoUERJ
(8 de 32); aqui é o do Ollama.

  .venv-medidas/Scripts/python -X utf8 emocao_bases_llm.py <saida.json> [--modelo gemma4:12b] [--por-classe 8]
"""
import base64
import json
import os
import sys
import time
import urllib.request

import numpy as np

AQUI = os.path.dirname(os.path.abspath(__file__))
R = os.path.abspath(os.path.join(AQUI, "..", "..", "..", ".."))
sys.path.insert(0, os.path.join(R, "scripts", "treino", "emocao"))
from avaliar_bases import rotulos  # noqa: E402

SAIDA = sys.argv[1]
MODELO = sys.argv[sys.argv.index("--modelo") + 1] if "--modelo" in sys.argv else "gemma4:12b"
N = int(sys.argv[sys.argv.index("--por-classe") + 1]) if "--por-classe" in sys.argv else 8
B = os.path.join(R, "dados", "conjuntos", "emocao")
rng = np.random.default_rng(5)
resultado = {"modelo": MODELO, "por_classe": N, "bases": {}}
for base in ("emouerj", "crema-d"):
    lista = rotulos(base, os.path.join(B, base))
    classes = sorted({c for _, c, _ in lista})
    escolha = []
    for c in classes:
        da = [x for x in lista if x[1] == c]
        escolha += [da[k] for k in rng.permutation(len(da))[:N]]
    pedido = ("Listen to the voice and say which emotion the speaker expresses. Ignore the meaning of the words; judge only "
              f"how it is said. Answer with exactly one word from: {', '.join(classes)}.")
    certos, por, tempos, respostas = 0, {c: [0, 0] for c in classes}, [], []
    for caminho, classe, ator in escolha:
        b64 = base64.b64encode(open(caminho, "rb").read()).decode()
        corpo = {"model": MODELO, "stream": False, "think": False, "options": {"temperature": 0, "num_predict": 8},
                 "messages": [{"role": "user", "content": pedido, "images": [b64]}]}
        t0 = time.time()
        try:
            q = urllib.request.Request("http://127.0.0.1:11434/api/chat", data=json.dumps(corpo).encode(), headers={"Content-Type": "application/json"})
            txt = json.loads(urllib.request.urlopen(q, timeout=600).read())["message"]["content"].strip().lower()
        except Exception as e:
            txt = f"erro: {e}"
        tempos.append(time.time() - t0)
        prev = next((c for c in classes if c in txt), None)
        por[classe][1] += 1
        if prev == classe:
            por[classe][0] += 1; certos += 1
        respostas.append({"arquivo": os.path.basename(caminho), "rotulo": classe, "resposta": txt, "prevista": prev})
        print(MODELO, base, os.path.basename(caminho), classe, "->", prev, flush=True)
    resultado["bases"][base] = {"acerto": round(certos / len(escolha), 3), "acaso": round(1 / len(classes), 3),
                                "acerto_equilibrado": round(float(np.mean([a / n for a, n in por.values() if n])), 3),
                                "por_classe": {c: f"{a}/{n}" for c, (a, n) in por.items()},
                                "s_por_pedido_mediana": round(float(np.median(tempos[1:] or tempos)), 2), "respostas": respostas}
json.dump(resultado, open(SAIDA, "w", encoding="utf-8"), ensure_ascii=False, indent=1)
print(json.dumps({b: {k: v for k, v in r.items() if k != "respostas"} for b, r in resultado["bases"].items()}, ensure_ascii=False))
