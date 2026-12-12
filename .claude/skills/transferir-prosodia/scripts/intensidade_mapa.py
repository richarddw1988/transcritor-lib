"""Intensidade (dB) e tom (st) por palavra do ator × da versão, pelas palavras correspondentes EN→PT ("mapa" de cada
fala no roteiro: [["hands", "mão"], ["out", "dentro#2"], ...]; #2 = 2ª vez que a palavra aparece). Por semente de cada
braço MOSS (bruto/, com o veredito do juiz em juiz.<braço>.json) e pelas versões prontas passadas em --pastas.
Correlação r(dB) e r(st) nas palavras do mapa e as 2 palavras mais fortes (dB relativo à média da fala) no ator e na
versão. Só mede vozes já geradas.
  .venv-medidas/Scripts/python -X utf8 intensidade_mapa.py roteiro.json [--pastas nome=pasta ...]"""
import json, os, re, sys
import numpy as np
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import juiz  # noqa: E402

r = json.load(open(sys.argv[1], encoding="utf-8"))
pastas = dict(a.split("=", 1) for a in sys.argv[sys.argv.index("--pastas") + 1:]) if "--pastas" in sys.argv else {}
en, sr_en = juiz.ler_wav(r["ator"]["audio"])
tr = json.load(open(r["ator"]["transcricao"], encoding="utf-8"))
pal_en = [w for f in tr["frases"] for w in f["palavras"]]
norm = lambda t: re.sub(r"[^\wà-ü']", "", t.lower())


def indice(palavras):
    """{"mão": i, "dentro#2": j, ...}"""
    vistos, out = {}, {}
    for i, w in enumerate(palavras):
        n = norm(w["texto"]); vistos[n] = vistos.get(n, 0) + 1
        out[n if vistos[n] == 1 else f"{n}#{vistos[n]}"] = i
    return out


def medidas(x, sr, palavras, chaves):
    st, db, _ = juiz._por_palavra(x, sr, palavras)
    idx = indice(palavras)
    k = lambda c: norm(c.split("#")[0]) + ("#" + c.split("#")[1] if "#" in c else "")
    v = [(db[idx[k(c)]], st[idx[k(c)]]) if k(c) in idx else (np.nan, np.nan) for c in chaves]
    db_, st_ = np.array([a for a, _ in v]), np.array([b for _, b in v])
    return db_ - np.nanmean(db_), st_ - np.nanmean(st_)


def r_(a, b):
    ok = ~np.isnan(a) & ~np.isnan(b)
    return float(np.corrcoef(a[ok], b[ok])[0, 1]) if ok.sum() >= 4 else np.nan


def topo(v, nomes, k=2):
    o = [i for i in np.argsort(-np.nan_to_num(v, nan=-99))[:k]]
    return [nomes[i] for i in o]


saida = {}
for nome, fala in r["falas"].items():
    if not fala.get("mapa"):  # sem pares EN→PT não há o que comparar
        continue
    a, z = fala["en"]
    ws = [{"texto": w["texto"], "inicio": w["inicio"] - a, "fim": w["fim"] - a} for w in pal_en if a - 0.05 <= w["inicio"] < z]
    en_c, pt_c = [m[0] for m in fala["mapa"]], [m[1] for m in fala["mapa"]]
    dba, sta = medidas(en[int(a * sr_en):int(z * sr_en)], sr_en, ws, en_c)
    linhas = {"ator": {"topo": topo(dba, pt_c), "db": np.round(dba, 1).tolist()}}
    candidatos = []
    for b, cfg in r["bracos"].items():
        if not cfg.get("moss"):
            continue
        jz = os.path.join(r["saida"], f"juiz.{b}.json")
        tent = {t["semente"]: t["problemas"] for t in json.load(open(jz, encoding="utf-8"))[nome]["tentativas"]} if os.path.exists(jz) else {}
        for sem in range(r.get("sementes", 8)):
            arq = os.path.join(r["saida"], b, "bruto", f"{nome}_s{sem}.wav")
            if not os.path.exists(arq):
                continue
            x, sr = juiz.ler_wav(arq)
            dbv, stv = medidas(x, sr, juiz.transcrever(x, sr), pt_c)
            candidatos.append((b, sem, r_(dba, dbv), r_(sta, stv), topo(dbv, pt_c), tent.get(sem, ["sem juiz"])))
    for nm, p in pastas.items():
        x, sr = juiz.ler_wav(os.path.join(p, f"{nome}.wav"))
        dbv, stv = medidas(x, sr, juiz.transcrever(x, sr), pt_c)
        candidatos.append((nm, "-", r_(dba, dbv), r_(sta, stv), topo(dbv, pt_c), []))
    print(f"== {nome}: ator mais forte em {linhas['ator']['topo']}")
    resumo = {}
    for b in dict.fromkeys(c[0] for c in candidatos):
        cs = [c for c in candidatos if c[0] == b]
        ok = [c for c in cs if not c[5]]
        med = np.nanmean([c[2] for c in ok]) if ok else np.nan
        melhor = max(ok, key=lambda c: np.nan_to_num(c[2], nan=-9)) if ok else None
        resumo[b] = {"aprovadas": len(ok), "de": len(cs), "r_db_medio": None if np.isnan(med) else round(float(med), 2),
                     "melhor": None if melhor is None else {"semente": melhor[1], "r_db": round(melhor[2], 2),
                                                             "r_st": None if np.isnan(melhor[3]) else round(melhor[3], 2), "topo": melhor[4]}}
        print(f"  {b:8s} aprovadas {len(ok)}/{len(cs)}  r(dB) médio {resumo[b]['r_db_medio']}  melhor: {resumo[b]['melhor']}")
    saida[nome] = {"ator": linhas["ator"], "bracos": resumo,
                   "todas": [[c[0], c[1], None if np.isnan(c[2]) else round(c[2], 2), c[4], c[5]] for c in candidatos]}
json.dump(saida, open(os.path.join(r["saida"], "intensidade_mapa.json"), "w", encoding="utf-8"), ensure_ascii=False, indent=1)
