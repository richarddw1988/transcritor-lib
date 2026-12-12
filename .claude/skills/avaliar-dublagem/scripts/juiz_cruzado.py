"""Juiz cruzado do teste de tradução: o traducao_medida.py julga ênfase, gênero do ouvinte e sentido com o próprio modelo
que traduziu, e o mesmo texto da v37 leva notas diferentes conforme o juiz (2026-12-07: ênfase 69% pelo gemma3, 79% pelo
gemma4). Este script julga de novo as versões já geradas (<traducao_medida.X.json>) com outro modelo, para comparar
modelos com a mesma régua. Não gera tradução; usa as mesmas instruções do traducao_medida.py.

  .venv-medidas/Scripts/python -X utf8 juiz_cruzado.py <traducao_medida.X.json> <saida.json> --modelo <juiz>
"""
import json
import os
import sys

import numpy as np

AQUI = os.path.dirname(os.path.abspath(__file__))
FONTE = open(os.path.join(AQUI, "traducao_medida.py"), encoding="utf-8").read()
# só as definições (instruções, ollama, sílabas): para antes de ler os argumentos do teste
ns = {"__file__": os.path.join(AQUI, "traducao_medida.py")}
exec(compile(FONTE.split("\nARGS = ")[0], "traducao_medida.py", "exec"), ns)  # noqa: S102
ollama, juiz, SENTIDO = ns["ollama"], ns["juiz"], ns["SENTIDO"]

ENTRADA, SAIDA = [a for k, a in enumerate(sys.argv[1:], 1) if not a.startswith("--") and sys.argv[k - 1] != "--modelo"][:2]
dados = json.load(open(ENTRADA, encoding="utf-8"))
por_versao = {}
for linha in dados["falas"]:
    for nome, v in linha["versoes"].items():
        limpo = v["texto"].replace(" | ", " ").replace("|", " ")
        e = ollama("You align a translation. Reply only JSON {\"word\": \"<the word in the Portuguese line that translates the "
                   "given English word, exactly as written there>\"} or {\"word\": null} if no word carries its meaning.",
                   {"english_line": linha["original"], "english_word": linha["enfase_en"], "portuguese_line": limpo}, tokens=40)
        w = e.get("word")
        achou = any(w and juiz.normalizar(p) == juiz.normalizar(w) for p in limpo.split())
        g = ollama("You read Brazilian Portuguese. Reply only JSON {\"listener_gender\": \"male\"|\"female\"|\"none\"}: the "
                   "grammatical gender of any adjective, participle or noun in the line that refers to the person being "
                   "spoken to ('você'/'tu'); 'none' if there is none.", {"line": limpo}, tokens=20).get("listener_gender")
        erro_g = linha["ouvinte"] != "unknown" and g in ("male", "female") and g != linha["ouvinte"]
        s = ollama(SENTIDO, {"original_language": "en", "original": linha["original"], "dub_language": "pt", "dub": limpo}, tokens=80)
        por_versao.setdefault(nome, []).append({"enfase": achou, "erro_genero": erro_g, "sentido": s.get("same_meaning") is True})
    print(round(linha["inicio"], 1), flush=True)
resumo = {n: {"falas": len(v), "enfase_preservada": round(float(np.mean([x["enfase"] for x in v])), 3),
              "erros_de_genero": int(sum(x["erro_genero"] for x in v)),
              "mesmo_sentido": round(float(np.mean([x["sentido"] for x in v])), 3)} for n, v in por_versao.items()}
resumo["_juiz"] = ns["MODELO"]; resumo["_traducoes_de"] = os.path.basename(ENTRADA)
print(json.dumps(resumo, ensure_ascii=False, indent=1))
json.dump(resumo, open(SAIDA, "w", encoding="utf-8"), ensure_ascii=False, indent=1)
