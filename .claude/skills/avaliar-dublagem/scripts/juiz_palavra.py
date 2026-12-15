"""Nota por palavra do juiz de emoção: a ênfase da voz cai na palavra que o ator destacou?

Usado pelo juiz_emocao.py (--palavras); não roda sozinho, a não ser para refazer o padrão do texto:
  .venv-medidas\\Scripts\\python juiz_palavra.py --padrao MANIFESTO.json PALAVRAS.json   (grava juiz_palavra_padrao.json)

Por palavra (tempos do palavras_whisper.py): tom mediano (Praat) e volume, relativos à mediana da fala.
De cada medida sai o que o texto sozinho já daria (posição na frase, palavra comum ou rara, tamanho, pontuação; pesos de
juiz_palavra_padrao.json, ajustados em falas humanas, um por idioma): sem isso uma leitura neutra ganharia nota, porque
toda frase cai no fim e artigo é fraco. Destaque da palavra = soma dos desvios dentro da fala.
Pares: só palavras de conteúdo, ator EN × voz PT pelo dicionário da lib (dados/dicionario, com as formas flexionadas), uma
para uma, a mais próxima na posição dentro da fala.
Nota = Spearman do destaque, nas palavras casadas, entre a voz PT e o ATOR; o teto é a dublagem profissional contra o mesmo
ator. Não compare a versão com a profissional por palavra: duas vozes lendo as mesmas palavras em português já se parecem
sem seguir ninguém (medido em 2026-12-15: 0,28 contra a profissional, mais que o próprio ator, 0,12). Vale na média de
centenas de palavras, nunca numa fala só. Números e validação: docs/modelos.md, "Juiz de emoção contra a dublagem profissional".
"""
import argparse
import json
import os
import re
import sqlite3
import sys
import unicodedata

import numpy as np

AQUI = os.path.dirname(os.path.abspath(__file__))
RAIZ = os.path.abspath(os.path.join(AQUI, "..", "..", "..", ".."))
PADRAO = os.path.join(AQUI, "juiz_palavra_padrao.json")
COMUNS = 150  # as 150 palavras mais usadas do idioma são de função (artigo, pronome, auxiliar): não formam par
MEDIDAS = ["tom", "volume", "duracao"]
NO_DESTAQUE = ["tom", "volume"]  # a duração sai: é mais da palavra que do ator, e somada não melhora o teto (0,22 com ou sem)


def normal(w):
    w = unicodedata.normalize("NFD", w.lower().replace("’", "'"))
    return re.sub(r"[^a-z0-9']", "", "".join(c for c in w if unicodedata.category(c) != "Mn")).strip("'")


class Dicionario:
    """Traduções, lemas e frequência do dicionário da lib, sem acento nem maiúscula."""

    def __init__(self, arq=None):
        c = sqlite3.connect(arq or os.path.join(RAIZ, "dados", "dicionario", "dicionario.db"))
        self.lemas, self.traducoes, self.cache = {"en": {}, "pt": {}}, {}, {}
        for i, k, lema in c.execute("select idioma, chave, lema from forma"):
            self.lemas[i].setdefault(normal(k), set()).add(normal(lema))
        fora = {"to", "a", "the", "an", "o", "um", "uma", "se", "be", "de"}
        for origem, k, t in c.execute("select origem, chave, traducao from verbete"):
            for parte in re.split(r"[;,/]", re.sub(r"\(.*?\)", "", t)):
                ps = [p for p in (normal(x) for x in parte.split()) if p and p not in fora]
                if 1 <= len(ps) <= 2:
                    for p in ps:
                        en, pt = (normal(k), p) if origem == "en" else (p, normal(k))
                        self.traducoes.setdefault(en, set()).add(pt)
        self.posicao = {i: {normal(k): p for k, p in c.execute("select chave, posicao from frequencia where idioma = ?", (i,))} for i in ("en", "pt")}
        c.close()

    def formas(self, idioma, w):
        return {w} | self.lemas[idioma].get(w, set())

    def conteudo(self, idioma, w):
        w = normal(w)
        return len(w) > 2 and self.posicao[idioma].get(w, 10**6) > COMUNS

    def casa(self, ia, a, ib, b):
        a, b = normal(a), normal(b)
        if (ia, a, ib, b) not in self.cache:
            self.cache[(ia, a, ib, b)] = self._casa(ia, a, ib, b)
        return self.cache[(ia, a, ib, b)]

    def _casa(self, ia, a, ib, b):
        if a == b and len(a) > 3:  # nome próprio e palavra igual nos dois idiomas
            return True
        fa, fb = self.formas(ia, a), self.formas(ib, b)
        if ia == "pt":
            fa, fb = fb, fa
        trad = set().union(*(self.traducoes.get(x, set()) for x in fa))
        return bool(set().union(*(self.formas("pt", x) for x in trad)) & fb) if trad else False


def medir(x, palavras, sr=16000):
    """Tom (semitons), volume (dB) e duração por letra (log) de cada palavra, menos a mediana da fala: matriz [n, 3]."""
    import parselmouth
    p = parselmouth.Sound(x.astype(np.float64), sr).to_pitch(time_step=0.01, pitch_floor=75, pitch_ceiling=650)
    f0, t = p.selected_array["frequency"], p.xs()
    m = np.full((len(palavras), 3), np.nan)
    for k, (w, a, z) in enumerate(palavras):
        h = f0[(t >= a) & (t <= z)]
        h = h[h > 0]
        y = x[int(a * sr):int(z * sr)]
        if len(h) >= 3:
            m[k, 0] = np.median(12 * np.log2(h))
        if len(y) > 100:
            m[k, 1] = 20 * np.log10(np.sqrt((y ** 2).mean()) + 1e-6)
            m[k, 2] = np.log((z - a) / max(1, len(normal(w))))
    for e in range(3):
        if (~np.isnan(m[:, e])).sum():
            m[:, e] -= np.nanmedian(m[:, e])
    return m


def do_texto(dic, idioma, palavras):
    """O que o texto já diz de cada palavra: constante, posição, 1ª, última, frequência, tamanho, pontuação, pergunta."""
    n, ws = len(palavras), [p[0] for p in palavras]
    p = np.arange(n) / max(1, n - 1)
    return np.c_[np.ones(n), p, p ** 2, p == 0, p == 1, np.log([dic.posicao[idioma].get(normal(w), 50000) + 1 for w in ws]),
                 [len(normal(w)) for w in ws], [bool(re.search(r"[,.?!;:]$", w)) for w in ws], ["?" in w for w in ws]].astype(float)


def ajustar_padrao(dic, por_idioma):
    """{idioma: [(palavras, medidas)]} de falas humanas -> {idioma: {medida: {pesos, limites, escala, r2}}}."""
    sai = {}
    for i, falas in por_idioma.items():
        X = np.concatenate([do_texto(dic, i, ws) for ws, _ in falas])
        sai[i] = {}
        for e, nome in enumerate(MEDIDAS):
            y = np.concatenate([m[:, e] for _, m in falas])
            ok = ~np.isnan(y)
            lim = np.percentile(y[ok], [2, 98])
            yc = np.clip(y, *lim)
            b = np.linalg.lstsq(X[ok], yc[ok], rcond=None)[0]
            r = yc - X @ b
            sai[i][nome] = {"pesos": [round(float(v), 5) for v in b], "limites": [round(float(v), 3) for v in lim],
                            "escala": round(float(np.nanstd(r)), 4), "r2_texto": round(float(1 - np.nanvar(r) / np.nanvar(yc)), 3), "palavras": int(ok.sum())}
    return sai


def destaque(dic, padrao, idioma, palavras, m, medidas=NO_DESTAQUE):
    """Destaque de cada palavra: soma dos desvios das medidas dentro da fala, já sem o que o texto daria."""
    X, z = do_texto(dic, idioma, palavras), []
    for nome in medidas:
        e, q = MEDIDAS.index(nome), padrao[idioma][nome]
        r = np.clip(m[:, e], *q["limites"]) - X @ np.array(q["pesos"])
        dp = np.nanstd(r) if (~np.isnan(r)).sum() >= 3 else np.nan
        z.append((r - np.nanmean(r)) / max(dp, q["escala"] / 3) if np.isfinite(dp) else np.full(len(r), np.nan))
    return np.sum(z, 0)


def casar(dic, ia, pa, ib, pb, perto=0.4):
    """Pares (a, b) de palavras de conteúdo, uma para uma, a mais próxima na posição relativa dentro da fala."""
    from scipy.optimize import linear_sum_assignment
    ca = [k for k, p in enumerate(pa) if dic.conteudo(ia, p[0])]
    cb = [k for k, p in enumerate(pb) if dic.conteudo(ib, p[0])]
    if not ca or not cb:
        return []
    pos = lambda ps, k: k / max(1, len(ps) - 1)  # noqa: E731
    S = np.array([[max(0.0, 1 - abs(pos(pa, i) - pos(pb, j))) if dic.casa(ia, pa[i][0], ib, pb[j][0]) else 0.0 for j in cb] for i in ca])
    return [(ca[i], cb[j]) for i, j in zip(*linear_sum_assignment(-S)) if S[i, j] > perto]


def spearman(a, b):
    from scipy.stats import rankdata
    return float(np.corrcoef(rankdata(a), rankdata(b))[0, 1]) if len(a) >= 8 else np.nan


def _pares(dic, a, b):
    """Pares de destaque de duas vozes: lista por fala de (destaque a, destaque b, índices). a e b: por fala, lista de
    gerações (sementes) {"idioma", "palavras", "destaque"}."""
    sai = []
    for ga, gb in zip(a, b):
        linhas = []
        for va in ga:
            for vb in gb:
                for i, j in casar(dic, va["idioma"], va["palavras"], vb["idioma"], vb["palavras"]):
                    if not np.isnan(va["destaque"][i] + vb["destaque"][j]):
                        linhas.append((va["destaque"][i], vb["destaque"][j], va, i, vb, j))
        sai.append(linhas)
    return sai


def comparar(dic, a, b, rodadas=1000, semente=0):
    """Nota de a contra b, com IC 95% (reamostra as falas) e o acaso (a palavra de a trocada por outra da mesma fala)."""
    rng = np.random.default_rng(semente)
    pares = _pares(dic, a, b)
    usadas = [k for k, p in enumerate(pares) if p]
    v = [np.array([(q[0], q[1]) for q in pares[k]]) for k in usadas]
    if sum(map(len, v)) < 30:
        return {"nota": None, "palavras": int(sum(map(len, v))), "falas": len(usadas)}, pares
    junto = np.concatenate(v)
    bs = []
    for _ in range(rodadas):
        s = np.concatenate([v[k] for k in rng.integers(0, len(v), len(v))])
        bs.append(spearman(s[:, 0], s[:, 1]))
    acaso = []
    for _ in range(100):
        x, y = [], []
        for k in usadas:
            for _, db, va, i, _, _ in pares[k]:
                c = [q for q in range(len(va["palavras"])) if q != i and not np.isnan(va["destaque"][q]) and dic.conteudo(va["idioma"], va["palavras"][q][0])]
                if c:
                    x.append(va["destaque"][rng.choice(c)])
                    y.append(db)
        acaso.append(spearman(np.array(x), np.array(y)))
    return {"nota": round(spearman(junto[:, 0], junto[:, 1]), 3), "ic95": [round(float(q), 3) for q in np.nanpercentile(bs, [2.5, 97.5])],
            "acaso_p95": round(float(np.nanpercentile(acaso, 95)), 3), "palavras": len(junto), "falas": len(usadas)}, pares


def diferenca(pa, pb, rodadas=1000, semente=0):
    """Nota de b menos a de a, com as mesmas falas sorteadas nas duas (IC 90%)."""
    rng = np.random.default_rng(semente)
    v = [[np.array([(q[0], q[1]) for q in p]).reshape(-1, 2) for p in x] for x in (pa, pb)]
    nota = lambda x, s: spearman(*np.concatenate([x[k] for k in s]).T)  # noqa: E731
    n = len(pa)
    ds = [nota(v[1], s) - nota(v[0], s) for s in (rng.integers(0, n, n) for _ in range(rodadas))]
    return {"nota": round(nota(v[1], range(n)) - nota(v[0], range(n)), 3), "ic90": [round(float(q), 3) for q in np.nanpercentile(ds, [5, 95])]}


def julgar(falas, vozes_palavras, versoes, dic=None, padrao=None):
    """falas: as do juiz_emocao; vozes_palavras: {(n, voz): [(palavras, medidas), ...uma por semente]}.
    Devolve a nota de cada voz PT contra o ator (a profissional é o teto) e as ênfases perdidas de cada versão."""
    dic = dic or Dicionario()
    padrao = padrao or json.load(open(PADRAO, encoding="utf-8"))
    V = {}
    for v in ["original", "profissional"] + versoes:
        idioma = "en" if v == "original" else "pt"
        V[v] = [[{"idioma": idioma, "palavras": ws, "destaque": destaque(dic, padrao, idioma, ws, m)}
                 for ws, m in vozes_palavras.get((n, v), []) if len(ws) >= 4] for n in range(len(falas))]
    res, pares = {"versoes": {}, "diferencas": {}}, {}
    for v in ["profissional"] + versoes:
        res["versoes"][v], pares[v] = comparar(dic, V[v], V["original"])
    for v in versoes:
        r = res["versoes"][v]
        r["enfases_perdidas"], r["enfases_claras"] = _perdidas(falas, pares["profissional"], pares[v])
    vozes = ["profissional"] + versoes
    for a in range(len(vozes)):
        for b in range(a + 1, len(vozes)):
            res["diferencas"][f"{vozes[b]} - {vozes[a]}"] = diferenca(pares[vozes[a]], pares[vozes[b]])
    return res


def _perdidas(falas, da_profissional, da_versao, forte=1.0):
    """Palavras que o ator e a profissional destacam (as duas >= forte) e a versão diz abaixo da média da fala."""
    sai, claras = [], 0
    for n, (pp, pv) in enumerate(zip(da_profissional, da_versao)):
        fortes = {j: (dp, vp["palavras"][i][0]) for dp, da, vp, i, _, j in pp if da >= forte and dp >= forte}
        for d, _, va, i, ator, j in pv:
            if j in fortes:
                claras += 1
                if d < 0:
                    f = falas[n]
                    sai.append({"titulo": f["titulo"], "fala": f["id"], "inicio": f["inicio"], "palavra": va["palavras"][i][0],
                                "no_ingles": ator["palavras"][j][0], "na_profissional": fortes[j][1], "destaque": round(float(d), 2),
                                "destaque_profissional": round(float(fortes[j][0]), 2), "texto": f["texto"]})
    return sorted(sai, key=lambda q: q["destaque"] - q["destaque_profissional"]), claras


def imprimir(res):
    print("\nPor palavra: Spearman do destaque com o ATOR (palavras de conteúdo casadas, sem o que o texto já daria)")
    for v, r in res["versoes"].items():
        nome = "profissional (teto)" if v == "profissional" else v
        if r["nota"] is None:
            print(f"  {nome}: só {r['palavras']} palavras casadas, sem nota")
            continue
        print(f"  {nome}: nota {r['nota']:+.2f} [{r['ic95'][0]:+.2f}; {r['ic95'][1]:+.2f}] (acaso até {r['acaso_p95']:+.2f}; {r['palavras']} palavras, {r['falas']} falas)")
        if r.get("enfases_claras"):
            print(f"    ênfases perdidas: {len(r['enfases_perdidas'])} de {r['enfases_claras']} claras no ator e na profissional; as 5 maiores:")
            for f in r["enfases_perdidas"][:5]:
                print(f"      {f['titulo']} {f['inicio']:7.2f}s \"{f['palavra']}\" ({f['no_ingles']})  {f['texto']}")
    for k, d in res["diferencas"].items():
        print(f"  {k}: {d['nota']:+.3f} (IC 90% {d['ic90'][0]:+.3f} a {d['ic90'][1]:+.3f})")


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--padrao", nargs=2, metavar=("MANIFESTO", "PALAVRAS"), required=True)
    a = ap.parse_args()
    from juiz_emocao import carregar_manifesto, chave, ler_audio
    falas, P = carregar_manifesto(a.padrao[0]), json.load(open(a.padrao[1], encoding="utf-8"))
    junto = {"en": [], "pt": []}
    for f in falas:
        for v, i in (("original", "en"), ("profissional", "pt")):
            t = f["vozes"][v]
            ws = P.get(chave(*t), [])
            if len(ws) >= 4:
                junto[i].append((ws, medir(ler_audio(*t), ws)))
    padrao = ajustar_padrao(Dicionario(), junto)
    json.dump(padrao, open(PADRAO, "w", encoding="utf-8"), ensure_ascii=False, indent=1)
    print({i: {m: (q["r2_texto"], q["palavras"]) for m, q in x.items()} for i, x in padrao.items()})


if __name__ == "__main__":
    sys.exit(main())
