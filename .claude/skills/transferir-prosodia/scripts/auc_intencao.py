"""Régua da intenção não literal (a mesma dos números de docs/modelos.md): nota = 1 − p(sincero) de cada saída
(intencao_exemplos.py, intencao_lora.py ou camadas do Mistral) e AUC contra
- MUStARD++ (120 falas, só medida): sarcástica pela coluna Sarcasm do CSV;
- as 40 marcas do usuário (dados/testes/intencao/marcar/marcacoes.json): DESCARTADAS por ele em 2026-12-13 (arquivo
  movido para marcar/descartadas_2026-12-07/); sem o arquivo a coluna sai vazia e vale só o MUStARD++.
Também conta, com corte 0,2, quantas não literais das marcas acha e quantas sinceras marca por engano. Só CPU.

  python -X utf8 auc_intencao.py nome=saida.json [nome=saida.json ...]"""
import csv, json, os, sys

AQUI = os.path.dirname(os.path.abspath(__file__))
RAIZ = os.path.abspath(os.path.join(AQUI, "..", "..", "..", ".."))
CSV = os.path.join(RAIZ, "dados", "conjuntos", "intencao", "mustard-pp", "mustard++_text.csv")
MARCAS = os.path.join(RAIZ, "dados", "testes", "intencao", "marcar", "marcacoes.json")

ouro_m = {}
for l in csv.DictReader(open(CSV, encoding="utf-8")):
    if l["Sarcasm"] in ("0", "1", "0.0", "1.0"):
        ouro_m[l["KEY"]] = l["Sarcasm"].startswith("1")
ouro_u = {}
if os.path.exists(MARCAS):
    ouro_u = {k: v["rotulo"] != "sincero" for k, v in json.load(open(MARCAS, encoding="utf-8"))["marcas"].items()
              if v.get("rotulo") and v["rotulo"] != "nao_sei"}


def auc(nota, ouro):
    pos = [nota[k] for k in ouro if k in nota and ouro[k]]
    neg = [nota[k] for k in ouro if k in nota and not ouro[k]]
    if not pos or not neg:
        return None, 0
    t = sum((p > n) + 0.5 * (p == n) for p in pos for n in neg)
    return round(t / (len(pos) * len(neg)), 3), len(pos) + len(neg)


for arg in sys.argv[1:]:
    nome, arq = arg.split("=", 1)
    d = json.load(open(arq, encoding="utf-8"))
    nota = {k: 1 - v["probs"]["sincero"] for k, v in d.items() if not k.startswith("_") and "probs" in v}
    am, nm = auc(nota, ouro_m)
    au, nu = auc(nota, ouro_u)
    achou = sum(1 for k, nl in ouro_u.items() if nl and nota.get(k, 0) >= 0.2)
    falsas = sum(1 for k, nl in ouro_u.items() if not nl and nota.get(k, 0) >= 0.2)
    print(f"{nome:40s} MUStARD++ AUC {am} ({nm})  marcas AUC {au} ({nu}); corte 0,2: {achou}/{sum(ouro_u.values())} "
          f"não literais, {falsas} sinceras marcadas")
