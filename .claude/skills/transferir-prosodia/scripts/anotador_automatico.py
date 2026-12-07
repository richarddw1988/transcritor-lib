"""Anotador automático das três camadas (sem marcação humana), juntando anotadores independentes:
  - expressão vocal: das medidas (expressao_automatica.py) — é medida, não opinião: entra direto;
  - emoções: emotion2vec (áudio), gemma3 (texto + contexto), gemma4 (texto + contexto) e gemma4 com áudio
    (intencao_camadas.py); a emoção principal vira rótulo quando pelo menos 2 anotadores concordam; intensidade =
    mediana; confiança alta com 3 ou mais, média com 2; senão fica pendente (fora do treino);
  - intenção: os gemmas (texto e com áudio); rótulo quando pelo menos 2 concordam e nenhum deles diz "nao_sei" nem
    confiança baixa/insuficiente; senão pendente. A voz sozinha não decide ironia (AUC 0,31 nas marcas do usuário).
Com as marcas do usuário (opcional), mede a concordância do rótulo automático com elas (intenção: não literal × sincero
e o tipo).

  python -X utf8 anotador_automatico.py <expressao_auto.json> <saida.json> [--gemma <camadas.json> ...] [--marcas <marcacoes.json>]
"""
import json
import statistics
import sys
import unicodedata

args = sys.argv[1:]
EXPR, SAIDA = args[0], args[1]
GEMMAS, MARCAS = [], None
k = 2
while k < len(args):
    if args[k] == "--gemma":
        GEMMAS.append(args[k + 1]); k += 2
    elif args[k] == "--marcas":
        MARCAS = args[k + 1]; k += 2
    else:
        k += 1


def chave(s):
    s = unicodedata.normalize("NFD", (s or "").lower())
    return "".join(c for c in s if unicodedata.category(c) != "Mn").split(" (")[0].strip()


expr = json.load(open(EXPR, encoding="utf-8"))
gemmas = []
for g in GEMMAS:
    d = json.load(open(g, encoding="utf-8"))
    meta = d.get("_modelo", {})
    gemmas.append((f"{meta.get('nome', g)}{' + áudio' if meta.get('audio') else ''}", d))

saida, contagem = {}, {"emocao": {"rotulo": 0, "pendente": 0}, "intencao": {"rotulo": 0, "pendente": 0}}
for id_, e in expr.items():
    if id_.startswith("_"):
        continue
    # emoções: a principal de cada anotador
    votos = []
    if e.get("emocoes"):
        p = e["emocoes"][0]
        votos.append(("emotion2vec", chave(p["emocao"]).replace("neutro", "neutro"), p["intensidade"]))
    for nome, d in gemmas:
        r = d.get(id_) or {}
        em = sorted(r.get("emocoes") or [], key=lambda x: -x.get("intensidade", 0))
        if em and em[0].get("intensidade", 0) > 0:
            votos.append((nome, chave(em[0]["emocao"]), em[0]["intensidade"]))
        elif "emocoes" in r:
            votos.append((nome, "neutro", 0))
    por = {}
    for nome, em, inten in votos:
        por.setdefault(em, []).append((nome, inten))
    melhor = max(por.items(), key=lambda kv: len(kv[1])) if por else (None, [])
    if len(melhor[1]) >= 2:
        emocao = {"rotulo": melhor[0], "intensidade": statistics.median(i for _, i in melhor[1]),
                  "confianca": "alta" if len(melhor[1]) >= 3 else "media", "concordam": [n for n, _ in melhor[1]], "pendente": False}
    else:
        emocao = {"rotulo": None, "pendente": True, "motivo": "só um anotador" if len(votos) < 2 else "anotadores discordam"}
    emocao["votos"] = [{"anotador": n, "emocao": em, "intensidade": i} for n, em, i in votos]
    contagem["emocao"]["pendente" if emocao["pendente"] else "rotulo"] += 1
    # intenção: só os gemmas
    vi = []
    for nome, d in gemmas:
        i = (d.get(id_) or {}).get("intencao") or {}
        if i.get("principal"):
            vi.append((nome, i["principal"], i.get("confianca")))
    validos = [v for v in vi if v[1] != "nao_sei" and v[2] in ("alta", "media")]
    tipos = {}
    for v in validos:
        tipos.setdefault(v[1], []).append(v[0])
    top = max(tipos.items(), key=lambda kv: len(kv[1])) if tipos else (None, [])
    if len(top[1]) >= 2 and len(top[1]) == len(vi):
        intencao = {"rotulo": top[0], "confianca": "alta" if len(top[1]) >= 3 else "media", "concordam": top[1], "pendente": False}
    else:
        intencao = {"rotulo": None, "pendente": True,
                    "motivo": "sem anotadores de intenção ainda" if not vi else "discordam, dizem 'não sei' ou têm confiança baixa"}
    intencao["votos"] = [{"anotador": n, "intencao": t, "confianca": c} for n, t, c in vi]
    contagem["intencao"]["pendente" if intencao["pendente"] else "rotulo"] += 1
    saida[id_] = {"vocal": e.get("vocal", {}), "evidencias_vocais": e.get("evidencias", []), "trechos": e.get("trechos", []),
                  "emocao": emocao, "intencao": intencao}

resumo = {"falas": len(saida), "anotadores": ["emotion2vec"] + [n for n, _ in gemmas], **contagem}
if MARCAS:
    marcas = json.load(open(MARCAS, encoding="utf-8"))["marcas"]
    pares = [(m.get("rotulo") or m.get("intencao"), saida[k]["intencao"]["rotulo"]) for k, m in marcas.items()
             if k in saida and not saida[k]["intencao"]["pendente"]]
    if pares:
        resumo["intencao_contra_marcas"] = {
            "rotuladas": len(pares), "de": len(marcas),
            "mesmo_tipo": round(sum(a == b for a, b in pares) / len(pares), 2),
            "nao_literal_x_sincero_igual": round(sum((a != "sincero") == (b != "sincero") for a, b in pares) / len(pares), 2),
            "falsos_nao_literais": sum(a == "sincero" and b != "sincero" for a, b in pares),
            "nao_literais_perdidos": sum(a != "sincero" and b == "sincero" for a, b in pares)}
json.dump({"resumo": resumo, "falas": saida}, open(SAIDA, "w", encoding="utf-8"), ensure_ascii=False, indent=1)
print(json.dumps(resumo, ensure_ascii=False))
