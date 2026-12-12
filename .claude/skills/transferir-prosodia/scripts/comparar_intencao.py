"""Compara as pistas de intenção com as marcas do usuário (régua: não literal × sincero) e monta a análise que a página
de marcação em camadas mostra depois que ele conclui cada fala.

  python -X utf8 comparar_intencao.py <marcacoes.json> <candidatas.json> <saida.json> [<analise_modelo.json> ...] [--pagina <pasta marcar2>]
- marcacoes.json: da página v1 ({"marcas": {id: {"rotulo"}}}) ou da v2 ({"marcas": {id: {"intencao", "pendente"}}});
  pendentes e "não sei" ficam fora da conta.
- candidatas.json: pistas só de CPU (selecionar_cpu.py: palavra positiva, pista vocal, valência da voz).
- analise_modelo.json: saídas de intencao_camadas.py (um por modelo/modo) ou de intencao_candidatas.py (com "todas":
  a chance de não literal pelo texto).
Para cada pista: AUC (só as de nota contínua), acertos nos não literais e falsos positivos nos sinceros. Com --pagina,
grava <pasta>/analise.js com o texto das análises (uma por modelo) para a página.
"""
import json
import os
import sys

args = [a for k, a in enumerate(sys.argv[1:], 1) if a != "--pagina" and sys.argv[k - 1] != "--pagina"]
PAGINA = sys.argv[sys.argv.index("--pagina") + 1] if "--pagina" in sys.argv else None
MARCAS, CAND, SAIDA = args[:3]
MODELOS = args[3:]

marcas = json.load(open(MARCAS, encoding="utf-8"))["marcas"]
rotulo = {}
for k, v in marcas.items():
    r = v.get("rotulo") or v.get("intencao")
    if r and r != "nao_sei" and not v.get("pendente"):
        rotulo[k] = r
y = {k: r != "sincero" for k, r in rotulo.items()}
cand = {f"{i['titulo']}_{i['frase']:04d}": i for i in json.load(open(CAND, encoding="utf-8"))["candidatas"]}


def auc(pos, neg):
    if not pos or not neg:
        return None
    return round(sum((p > n) + 0.5 * (p == n) for p in pos for n in neg) / (len(pos) * len(neg)), 2)


def conta(nome, nota, limiar=0.5, continua=True):
    ids = [k for k in y if nota(k) is not None]
    pos = [nota(k) for k in ids if y[k]]; neg = [nota(k) for k in ids if not y[k]]
    return {"pista": nome, "falas": len(ids), "auc": auc(pos, neg) if continua else None,
            "nao_literais_achadas": sum(v >= limiar for v in pos), "nao_literais": len(pos),
            "falsos_positivos": sum(v >= limiar for v in neg), "sinceras": len(neg)}


resultado = {"marcas": {"total": len(marcas), "usadas": len(y), "nao_literais": sum(y.values())}, "pistas": []}
c = lambda k, f: f(cand[k]) if k in cand else None  # noqa: E731
resultado["pistas"] += [
    conta("palavra positiva (texto, CPU)", lambda k: c(k, lambda i: float(i["positiva"])), continua=False),
    conta("pista vocal (destaque/alongamento, CPU)", lambda k: c(k, lambda i: i["pista_vocal"])),
    conta("valência negativa da voz (emotion2vec, CPU)", lambda k: c(k, lambda i: -i["valencia_voz"]), limiar=0.3),
]
analises = {}
for arq in MODELOS:
    a = json.load(open(arq, encoding="utf-8"))
    if "todas" in a:  # pistas do texto de intencao_candidatas.py (chance de não literal por fala)
        nl = {f"{i['titulo']}_{i['frase']:04d}": i["nao_literal"] for i in a["todas"]}
        resultado["pistas"].append(conta(f"texto: chance de não literal ({os.path.basename(arq)})", lambda k: nl.get(k)))
        continue
    meta = a.get("_modelo", {})
    nome = f"{meta.get('nome', os.path.basename(arq))} ({'texto + áudio' if meta.get('audio') else 'só texto'})"
    princ = lambda k: (a.get(k) or {}).get("intencao", {}).get("principal")  # noqa: E731
    resultado["pistas"].append(conta(nome, lambda k: None if not princ(k) else float(princ(k) not in ("sincero", "nao_sei")), continua=False))
    acerto_tipo = [princ(k) == rotulo[k] for k in rotulo if princ(k)]
    resultado["pistas"][-1].update(tipo_igual=round(sum(acerto_tipo) / len(acerto_tipo), 2) if acerto_tipo else None,
                                   nao_sei=sum(princ(k) == "nao_sei" for k in rotulo), meta=meta)
    for k, r in a.items():
        if k.startswith("_") or "erro" in r:
            continue
        i = r.get("intencao", {})
        emo = ", ".join(f"{e['emocao']} {e['intensidade']}" for e in r.get("emocoes", []))
        segs = "\n".join(f"  · “{s['trecho']}”: {', '.join(s.get('emocoes', []))} | {', '.join(s.get('expressao_vocal', []))} | {s.get('intensidade')}"
                         for s in r.get("segmentos", []))
        alt = "; ".join(f"{x.get('intencao')}: {x.get('o_que_diferenciaria')}" for x in r.get("alternativas", []))
        analises.setdefault(k, []).append(
            f"{nome}\nIntenção: {i.get('principal')}" + (f" (secundárias: {', '.join(i.get('secundarias', []))})" if i.get("secundarias") else "") +
            f", confiança {i.get('confianca')}\nContexto: {r.get('contexto')}\nEmoções: {emo}\nTrechos:\n{segs}\n"
            f"Evidências: {r.get('justificativa')}\nAlternativas: {alt}\nDublagem: {r.get('dublagem')}")
json.dump(resultado, open(SAIDA, "w", encoding="utf-8"), ensure_ascii=False, indent=1)
for p in resultado["pistas"]:
    print(f"{p['pista']:50s} AUC {p['auc']}  achou {p['nao_literais_achadas']}/{p['nao_literais']}  falsos {p['falsos_positivos']}/{p['sinceras']}"
          + (f"  tipo igual {p.get('tipo_igual')}  não sei {p.get('nao_sei')}" if "tipo_igual" in p else ""))
if PAGINA:
    with open(os.path.join(PAGINA, "analise.js"), "w", encoding="utf-8") as f:
        f.write("window.ANALISE = " + json.dumps({k: "\n\n".join(v) for k, v in analises.items()}, ensure_ascii=False) + ";\n")
    print(f"análise de {len(analises)} falas -> {os.path.join(PAGINA, 'analise.js')}")
