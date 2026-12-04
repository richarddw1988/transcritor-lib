"""Regressão logística pergunta/afirmação pelo tom do fim da frase (frases.json de preparar.py), só nas frases sem cara de
pergunta pelo texto (as que o Whisper deixa com ponto). Treina sem a 8ª e a 9ª temporada de HIMYM e sem os títulos que
não são HIMYM, e mede nesses dois grupos; depois treina com tudo e grava os pesos para a lib (PerguntaPeloTom).

  python treinar.py <frases.json> <saída.json>
"""
import json
import sys

import numpy as np

MEDIDAS = ["fim", "subida", "maximo_fim"]
PRECISAO_ALVO = 0.8


def matriz(linhas):
    x = np.array([[l[m] for m in MEDIDAS] + l.get("forma", []) + ([min(l["duracao_voz"], 6)] if "duracao_voz" in l else [])
                  for l in linhas], dtype=float)
    return np.clip(x, -12, 12), np.array([l["pergunta"] for l in linhas], dtype=float)


def treinar(x, y, peso_pergunta, passos=4000, lr=0.05, l2=1e-3):
    media, desvio = x.mean(0), x.std(0) + 1e-9
    z = (x - media) / desvio
    w, b = np.zeros(z.shape[1]), 0.0
    pesos = np.where(y == 1, peso_pergunta, 1.0)
    for _ in range(passos):
        p = 1 / (1 + np.exp(-(z @ w + b)))
        g = (p - y) * pesos
        w -= lr * (z.T @ g / len(y) + l2 * w)
        b -= lr * g.mean()
    # pesos nas medidas cruas: logit = x·(w/desvio) + (b − Σ w·media/desvio)
    return w / desvio, b - float(np.sum(w * media / desvio))


def prob(x, w, b):
    return 1 / (1 + np.exp(-(x @ w + b)))


def auc(p, y):
    ordem = np.argsort(p)
    r = np.empty(len(p))
    r[ordem] = np.arange(1, len(p) + 1)
    n1, n0 = y.sum(), len(y) - y.sum()
    return float((r[y == 1].sum() - n1 * (n1 + 1) / 2) / (n1 * n0)) if n1 and n0 else float("nan")


def ponto(p, y, alvo):
    """Menor limiar com precisão >= alvo; (limiar, precisão, revocação)."""
    for t in np.arange(0.5, 0.99, 0.01):
        sim = p >= t
        if sim.sum() >= 5 and y[sim].mean() >= alvo:
            return round(float(t), 2), round(float(y[sim].mean()), 3), round(float(sim[y == 1].mean()), 3)
    return None


def main():
    linhas = [l for l in json.load(open(sys.argv[1], encoding="utf-8")) if not l["interrogativa"]]
    teste_himym = lambda l: l["titulo"].startswith(("himym_s08", "himym_s09"))  # noqa: E731
    outros = lambda l: not l["titulo"].startswith("himym")  # noqa: E731
    treino = [l for l in linhas if not teste_himym(l) and not outros(l)]
    x, y = matriz(treino)
    peso = (len(y) - y.sum()) / max(1, y.sum())
    w, b = treinar(x, y, peso)
    resultado = {"medidas": MEDIDAS, "frases_treino": len(treino), "perguntas_treino": int(y.sum()), "teste": {}}
    for nome, filtro in (("himym_s08_s09", teste_himym), ("outros_titulos", outros)):
        xt, yt = matriz([l for l in linhas if filtro(l)])
        pt = prob(xt, w, b)
        resultado["teste"][nome] = {"frases": len(yt), "perguntas": int(yt.sum()), "auc": round(auc(pt, yt), 3),
                                    "ponto": ponto(pt, yt, PRECISAO_ALVO)}
    xa, ya = matriz(linhas)
    wa, ba = treinar(xa, ya, (len(ya) - ya.sum()) / max(1, ya.sum()))
    resultado["final"] = {"pesos": [round(float(v), 4) for v in wa], "vies": round(float(ba), 4), "frases": len(ya),
                          "perguntas": int(ya.sum()), "auc_treino": round(auc(prob(xa, wa, ba), ya), 3)}
    json.dump(resultado, open(sys.argv[2], "w", encoding="utf-8"), indent=1)
    print(json.dumps(resultado, indent=1))


if __name__ == "__main__":
    main()
