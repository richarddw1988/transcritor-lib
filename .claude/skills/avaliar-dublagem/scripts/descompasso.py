"""Descompasso quadro a quadro entre a boca (voz original) e uma dublagem: segundos com a boca aberta sem voz dublada
e com voz dublada de boca fechada, por frase. Não depende de achar começo/fim.
uso: python descompasso.py ORIGINAL.pcm JSON_TRANSCRICAO DUB1.pcm[,rotulo] [DUB2.pcm ...] [--ate S] [--piores N] [--relatorio R]"""
import json, sys, numpy as np

def env(a):
    x = np.fromfile(a, np.int16).astype(float) / 32768; h = 160
    n = len(x) // h
    return 10 * np.log10((x[:n*h].reshape(n, h) ** 2).mean(axis=1) + 1e-10)

def ativ(e, a, b, queda=12, folga=30):
    lo, hi = max(0, a - folga), min(len(e), b + folga)
    thr = np.percentile(e[a:b], 90) - queda
    at = e[lo:hi] > thr
    # fecha buracos < 0,1 s e tira ilhas < 0,05 s
    at = fechar(at, 10); at = ~fechar(~at, 5)
    return lo, hi, at

def fechar(at, n):
    at = at.copy(); i = 0
    while i < len(at):
        if not at[i]:
            j = i
            while j < len(at) and not at[j]: j += 1
            if 0 < i and j < len(at) and j - i < n: at[i:j] = True
            i = j
        else: i += 1
    return at

args = [a for a in sys.argv[1:] if not a.startswith("--")]
opt = {sys.argv[i][2:]: sys.argv[i+1] for i in range(1, len(sys.argv)-1) if sys.argv[i].startswith("--")}
args = [a for a in args if a not in opt.values()]
eo = env(args[0])
fr = json.load(open(args[1], encoding="utf-8")); fr = fr["frases"] if isinstance(fr, dict) else fr
ate = float(opt.get("ate", 1e9)); de = float(opt.get("de", 0))
fr = [f for f in fr if de <= f["inicio"] < ate and f["fim"] - f["inicio"] >= 0.4]
rel = json.load(open(opt["relatorio"], encoding="utf-8")) if "relatorio" in opt else None
for d in args[2:]:
    arq, _, rot = d.partition(","); ed = env(arq)
    tot = aberta = fechada = fala = 0.0; linhas = []
    for f in fr:
        a, b = int(f["inicio"] * 100), int(f["fim"] * 100)
        if b + 30 >= min(len(eo), len(ed)): continue
        lo, hi, ao = ativ(eo, a, b)
        thr = np.percentile(ed[lo:hi], 90) - 12
        ad = ed[lo:hi] > thr; ad = fechar(ad, 10); ad = ~fechar(~ad, 5)
        s1 = (ao & ~ad).sum() / 100; s2 = (ad & ~ao).sum() / 100
        aberta += s1; fechada += s2; fala += ao.sum() / 100; tot += (hi - lo) / 100
        linhas.append((s1 + s2, s1, s2, f))
    print(f"== {rot or arq}: {len(linhas)} frases, voz original {fala:.0f} s; boca aberta sem dublagem {aberta:.1f} s ({100*aberta/fala:.0f}%), "
          f"dublagem de boca fechada {fechada:.1f} s ({100*fechada/fala:.0f}%), soma {100*(aberta+fechada)/fala:.0f}% | por frase: mediana {np.median([l[0] for l in linhas]):.2f} s, "
          f"p90 {np.percentile([l[0] for l in linhas], 90):.2f} s, frases com > 0,3 s {100*np.mean([l[0] > 0.3 for l in linhas]):.0f}%")
    for s, s1, s2, f in sorted(linhas, key=lambda l: -l[0])[:int(opt.get("piores", 0))]:
        print(f"   {f['inicio']:7.2f}-{f['fim']:7.2f}  aberta sem voz {s1:.2f}  voz boca fechada {s2:.2f}  {f['texto'][:60]}")
        if rel:
            for x in rel:
                if f["inicio"] - 0.5 <= x["inicio"] < f["fim"]:
                    print(f"        dub {x['inicio']:.2f}-{x['fim']:.2f} x{x['aceleracao']:.2f} p{x['parte']} {'CURTA ' if x['encurtada'] else ''}| {x['texto'][:60]}")
