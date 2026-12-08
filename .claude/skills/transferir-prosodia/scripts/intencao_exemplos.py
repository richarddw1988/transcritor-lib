"""Intenção por um LLM do Ollama no mesmo formato do classificador do Mistral 128B (resposta = número do rótulo; só a
probabilidade do 1º token, via logprobs do Ollama), com ou sem exemplos rotulados pelo Mistral no pedido (caminho "b"
do plano: ensinar o gemma3 sem treinar). Saída no formato das camadas (comparar_intencao.py).

  .venv-medidas/Scripts/python -X utf8 intencao_exemplos.py <saida.json> <roteiro.json> [...] --modelo gemma3:12b
      [--exemplos rotulos_mistral/rotulos.json --itens-exemplos rotulos_mistral/itens.json --por-tipo 2 --sinceros 4]
Descarregue o modelo no fim (keep_alive 0; nunca pare o contêiner do Ollama)."""
import json, math, os, sys, time, urllib.request
import numpy as np

a = sys.argv[1:]
def opc(n, d=None):
    return a[a.index(n) + 1] if n in a else d
MODELO = opc("--modelo", "gemma3:12b")
EX, ITEX = opc("--exemplos"), opc("--itens-exemplos")
POR_TIPO, SINCEROS = int(opc("--por-tipo", 2)), int(opc("--sinceros", 4))
pos = [x for k, x in enumerate(a) if not x.startswith("--") and (k == 0 or not a[k - 1].startswith("--"))]
SAIDA, ROTEIROS = pos[0], pos[1:]
INTENCOES = ["sincero", "ironia", "sarcasmo", "deboche", "provocacao", "nao_sei"]
SISTEMA = """Você analisa a intenção de uma fala de série em inglês, para orientar a dublagem em português.
Não analise a frase isolada: use a conversa dada (o que aconteceu antes, quem fala, a que a fala reage). Você só tem o
texto, não a voz. Palavras positivas não bastam para dizer ironia; palavra agressiva não basta para dizer provocação.
Intenções:
1 sincero: diz o que pensa ou sente (pode ter qualquer emoção). A maioria das falas de uma série é sincera.
2 ironia: o sentido literal é diferente da intenção (crítica ou humor, leve ou sutil); nem toda brincadeira é ironia.
3 sarcasmo: ironia mordaz para criticar, ferir ou expor; pode ser dito com calma.
4 deboche: ridicularizar, menosprezar, zombar (desprezo, superioridade, imitação), sem precisar de contradição literal.
5 provocacao: instigar, desafiar, incomodar para provocar reação; pergunta ou fala firme não é provocação por si só.
6 nao_sei: o contexto não basta ou há interpretações igualmente plausíveis.
Responda só com o número da intenção principal."""


def usuario(it, viz=None):
    conv = it["conversa"]
    if viz is not None:  # exemplos: só as vizinhas, para o pedido não crescer demais
        k = next(i for i, l in enumerate(conv) if l.get("esta"))
        conv = conv[max(0, k - viz):k + viz + 1]
    linhas = [("→ " if l.get("esta") else "  ") + f"[{l['inicio_global']:.1f}s] " + (f"{l['falante']}: " if l.get("falante") else "") + l["texto"] for l in conv]
    return (f"Conversa (a fala analisada tem →; quem fala: {it.get('quem') or 'não identificado'}):\n" + "\n".join(linhas) +
            f"\n\nFala analisada: \"{it['texto']}\"\nQual o número da intenção principal?")


exemplos = []
if EX:
    rot = json.load(open(EX, encoding="utf-8")); its = {i["id"]: i for i in json.load(open(ITEX, encoding="utf-8"))}
    ok = [(k, v) for k, v in rot.items() if not k.startswith("_") and v["intencao"]["confianca"] == "alta" and k in its]
    rng = np.random.default_rng(7)
    for tipo in INTENCOES[:5]:
        c = [k for k, v in ok if v["intencao"]["principal"] == tipo]
        n = SINCEROS if tipo == "sincero" else POR_TIPO
        for k in rng.permutation(c)[:n]:
            exemplos.append((its[k], INTENCOES.index(tipo) + 1))
    exemplos = [exemplos[i] for i in rng.permutation(len(exemplos))]
msgs0 = [{"role": "system", "content": SISTEMA}]
for it, n in exemplos:
    msgs0 += [{"role": "user", "content": usuario(it, viz=3)}, {"role": "assistant", "content": str(n)}]

itens = []
for r in ROTEIROS:
    itens += json.load(open(os.path.join(json.load(open(r, encoding="utf-8"))["saida"], "itens.json"), encoding="utf-8"))
saida = json.load(open(SAIDA, encoding="utf-8")) if os.path.exists(SAIDA) else {}
tempos = []
for k, it in enumerate(itens):
    if it["id"] in saida:
        continue
    corpo = {"model": MODELO, "stream": False, "think": False, "logprobs": True, "top_logprobs": 20, "keep_alive": "10m",
             "options": {"temperature": 0, "num_predict": 1, "num_ctx": 16384},
             "messages": msgs0 + [{"role": "user", "content": usuario(it)}]}
    t0 = time.time()
    q = urllib.request.Request("http://127.0.0.1:11434/api/chat", data=json.dumps(corpo).encode(), headers={"Content-Type": "application/json"})
    j = json.loads(urllib.request.urlopen(q, timeout=600).read())
    tempos.append(time.time() - t0)
    top = {t["token"].strip(): t["logprob"] for t in j["logprobs"][0]["top_logprobs"]}
    p = np.array([math.exp(top[str(n)]) if str(n) in top else 0.0 for n in range(1, 7)])
    if p.sum() <= 0:
        saida[it["id"]] = {"erro": "sem número", "resposta": j["message"]["content"]}; continue
    p /= p.sum(); m = int(np.argmax(p))
    saida[it["id"]] = {"intencao": {"principal": INTENCOES[m], "secundarias": [],
                                    "confianca": "alta" if p[m] >= 0.8 else "media" if p[m] >= 0.55 else "baixa"},
                       "probs": {n: round(float(x), 3) for n, x in zip(INTENCOES, p)}}
    print(k + 1, "/", len(itens), it["id"], INTENCOES[m], flush=True)
    json.dump(saida, open(SAIDA, "w", encoding="utf-8"), ensure_ascii=False, indent=1)
saida["_modelo"] = {"nome": MODELO + (f" + {len(exemplos)} exemplos do Mistral" if exemplos else " (sem exemplos)"), "audio": False,
                    "s_por_pedido_mediana": round(float(np.median(tempos)), 2) if tempos else None}
json.dump(saida, open(SAIDA, "w", encoding="utf-8"), ensure_ascii=False, indent=1)
print(saida["_modelo"])
