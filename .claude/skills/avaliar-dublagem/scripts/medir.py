"""Mede uma ou mais versões dubladas pela lib contra a legenda, a boca original e a dublagem profissional.

uso: python medir.py --pasta PASTA --transcricao MIDIA.transcricao.json [--ate 600] ROTULO=SAIDA.mkv [ROTULO=SAIDA.mkv ...]
     (o relatório é SAIDA.mkv.dublagem.json, ao lado da saída)

Usa o que a pasta tiver (ver preparar.py e separar_voz.py):
  furos e boca:  legenda.srt, original.pcm                       (sempre)
  texto:         profissional.json (transcrição da profissional)  chrF e marcas de escrita/fala
  timbre:        mix_original.pcm, mix_profissional.pcm           espectro da mistura nas falas da legenda
  volume:        voz_original.pcm, voz_<rótulo>.pcm               inclinação contra a original e salto entre falas
  expressão:     voz_original.pcm, voz_<rótulo>.pcm               tom de cada fala contra o original (a profissional: r 0,72) e
                 tom de cada personagem contra o do ator (semitons)
  fundo:         mix_*.pcm, voz_*.pcm                             quanto o fundo (mistura menos voz) cai nas palavras do original
                 contra o da original (a profissional: ~2 dB; o fundo da v14 caía 21 dB e a música sumia nas falas)
                 e quanto a voz fica acima do fundo nas palavras (original 15, profissional 17; a v15, 30: "voz de microfone")
  sala:          voz_*.pcm                                        cauda da voz 20/50/100/150 ms depois do fim de cada fala
                 (original −16/−23/−29/−29; a voz seca da v18 caía 5 dB mais rápido: "microfone")
"""
import argparse
import json
import os
import re
import subprocess
import sys
from collections import Counter

import numpy as np

sys.path.insert(0, os.path.dirname(__file__))
from comum import legenda, pcm  # noqa: E402

AQUI = os.path.dirname(__file__)
BANDAS = [(60, 150), (150, 300), (300, 1000), (1000, 3000), (3000, 6000), (6000, 8000)]
ESCRITA = r"\b(olá|está|estão|estou|estava|estavam|para|nós|conosco|apenas|poderei|irei|farei|de qualquer forma|solicitou)\b"
FALA = r"\b(tá|tão|tô|tava|pra|pro|a gente|oi|e aí|valeu|só)\b"
MULETAS = r"\b(né|viu|aí|hein|realmente|não é mesmo|sabe|sabia)\b"


def norm(t):
    return re.sub(r"\s+", " ", re.sub(r"[^\w\s]", "", t.lower())).strip()


def chrf(h, r, n=6, beta=2):
    h, r = norm(h).replace(" ", ""), norm(r).replace(" ", "")
    ps, rs = [], []
    for k in range(1, n + 1):
        hh = Counter(h[i:i + k] for i in range(len(h) - k + 1))
        rr = Counter(r[i:i + k] for i in range(len(r) - k + 1))
        c = sum((hh & rr).values())
        if hh:
            ps.append(c / sum(hh.values()))
        if rr:
            rs.append(c / sum(rr.values()))
    p, q = (sum(ps) / len(ps) if ps else 0), (sum(rs) / len(rs) if rs else 0)
    return 0 if p + q == 0 else (1 + beta**2) * p * q / (beta**2 * p + q)


def janelas(itens, ate, w=10):
    return {k: " ".join(t for i, t in itens if k * w <= i < (k + 1) * w) for k in range(int(ate // w))}


def espectro(x, leg):
    acc, n = np.zeros(513), 0
    for a, c, _ in leg:
        s = x[int(a * 16000):int(c * 16000)]
        for i in range(0, len(s) - 1024, 512):
            q = s[i:i + 1024]
            e = (q**2).mean()
            if e < 1e-5:
                continue
            acc += np.abs(np.fft.rfft(q * np.hanning(1024)))**2 / e
            n += 1
    f = np.fft.rfftfreq(1024, 1 / 16000)
    acc /= max(n, 1)
    return [10 * np.log10(acc[(f >= a) & (f < b)].sum() / acc.sum()) for a, b in BANDAS]


def niveis(x, leg):
    out = []
    for a, c, _ in leg:
        s = x[int(a * 16000):int(c * 16000)]
        q = s[:len(s) // 320 * 320].reshape(-1, 320)
        db = 10 * np.log10((q**2).mean(1) + 1e-10)
        out.append(np.percentile(db, 90) if len(db) else np.nan)
    return np.array(out)


def f0(s, sr=16000):
    fr, hop, out = 640, 160, []
    for i in range(0, len(s) - fr, hop):
        q = s[i:i + fr] - s[i:i + fr].mean()
        if (q**2).mean() < 1e-5:
            continue
        ac = np.correlate(q, q, "full")[fr - 1:]
        lo, hi = sr // 450, sr // 70
        k = lo + np.argmax(ac[lo:hi])
        if ac[k] / ac[0] > 0.5:
            out.append(12 * np.log2(sr / k))
    return np.median(out) if len(out) > 10 else np.nan


def expressao(nome, rel):
    """Tom de cada fala (≥ 0,6 s) em relação ao normal do personagem: correlação com o original e variação entre falas."""
    if not (os.path.exists(P("voz_original.pcm")) and os.path.exists(P(f"voz_{nome}.pcm"))):
        return {}
    o, v = pcm(P("voz_original.pcm")), pcm(P(f"voz_{nome}.pcm"))
    lin = []
    for f in rel:
        a0, b0 = f["inicio"] - f.get("atraso", 0), f["fim"] - f.get("atraso", 0)
        if b0 - a0 >= 0.6:
            lin.append((f.get("falante") or 0, f0(o[int(a0 * 16000):int(b0 * 16000)]), f0(v[int(f["inicio"] * 16000):int(f["fim"] * 16000)])))
    m = np.array(lin, float)
    bruto = np.array(lin, float)
    for c in (1, 2):
        for g in set(m[:, 0]):
            sel = m[:, 0] == g
            m[sel, c] -= np.nanmedian(m[sel, c])
    ok = ~np.isnan(m).any(1)
    # Tom de cada personagem (mediana das falas) contra o do ator, em semitons, ponderado pelo número de falas.
    difs, pesos = [], []
    for g in set(bruto[:, 0]):
        sel = (bruto[:, 0] == g) & ~np.isnan(bruto[:, 1:]).any(1)
        if sel.sum() >= 2:
            difs.append(abs(np.median(bruto[sel, 2]) - np.median(bruto[sel, 1])))
            pesos.append(sel.sum())
    return {"tom (r com a original)": float(np.corrcoef(m[ok, 1], m[ok, 2])[0, 1]), "tom entre falas st": float(np.std(m[ok, 2])),
            "tom do personagem x ator st": float(np.average(difs, weights=pesos)) if difs else None}


def rodar(script, *args):
    r = subprocess.run([sys.executable, os.path.join(AQUI, script), *args], capture_output=True, text=True, encoding="utf-8")
    return r.stdout


p = argparse.ArgumentParser()
p.add_argument("--pasta", required=True)
p.add_argument("--transcricao", required=True)
p.add_argument("--ate", type=float, default=600)
p.add_argument("versoes", nargs="+")
a = p.parse_args()
P = lambda nome: os.path.join(a.pasta, nome)  # noqa: E731
leg = legenda(P("legenda.srt"), a.ate)
pares = [i for i in range(len(leg) - 1) if leg[i + 1][0] - leg[i][1] < 1.0]
pro = json.load(open(P("profissional.json"), encoding="utf-8"))["frases"] if os.path.exists(P("profissional.json")) else None
linhas = []


def texto(nome, itens):
    if pro is None:
        return {}
    jp, jh = janelas([(f["inicio"], f["texto"]) for f in pro], a.ate), janelas(itens, a.ate)
    ks = [k for k in jp if jp[k] and jh[k]]
    t = " ".join(x for _, x in itens).lower()
    return {"chrF": None if nome == "profissional" else 100 * sum(chrf(jh[k], jp[k]) for k in ks) / len(ks),
            "escrita/fala": f"{len(re.findall(ESCRITA, t))}/{len(re.findall(FALA, t))}"}


def volume(nome):
    if not (os.path.exists(P("voz_original.pcm")) and os.path.exists(P(f"voz_{nome}.pcm"))):
        return {}
    o, v = niveis(pcm(P("voz_original.pcm")), leg), niveis(pcm(P(f"voz_{nome}.pcm")), leg)
    ok = (o > -45) & (v > -45)
    x, y = o[ok] - np.median(o[ok]), v[ok] - np.median(v[ok])
    d = np.abs(np.diff(v))[pares]
    d = d[~np.isnan(d)]
    return {"volume (inclinação)": float((x @ y) / (x @ x)), "salto mediano dB": float(np.median(d))}


def fundo(mix, voz):
    """Queda mediana (dB) do fundo (mistura menos voz separada) contra o da original e voz acima do fundo, em janelas de
    0,5 s com palavra."""
    base = (P("mix_original.pcm"), P("voz_original.pcm"))
    if not all(os.path.exists(x) for x in (mix, voz, *base)):
        return {}
    j = 8000
    def db(x):
        return 20 * np.log10(np.sqrt((x ** 2).mean(1)) + 1e-9)

    def nivel(m, v):
        m, v = pcm(m), pcm(v)
        n = min(len(m), len(v), int(a.ate * 16000)) // j * j
        return db((m[:n].astype(float) - v[:n]).reshape(-1, j)), db(v[:n].astype(float).reshape(-1, j))
    (o, vo), (d, vd) = nivel(*base), nivel(mix, voz)
    n = min(len(o), len(d))
    fala = np.zeros(n, bool)
    for f in json.load(open(a.transcricao, encoding="utf-8"))["frases"]:
        for w in f["palavras"]:
            fala[int(w["inicio"] * 2):min(n, int(w["fim"] * 2) + 1)] = True
    ok = fala & (o[:n] > -55)
    acima = fala & (vd[:n] > -60)
    return {"fundo nas falas dB": float(np.median(d[:n][ok] - o[:n][ok])),
            "voz acima do fundo dB": float(np.median(vd[:n][acima] - d[:n][acima]))} if ok.any() else {}


def cauda(voz):
    """Nível mediano da voz 20/50/100/150 ms depois do fim de cada fala, contra os 60 ms antes (quadros de 10 ms)."""
    if not os.path.exists(voz):
        return {}
    v = pcm(voz)[:int(a.ate * 16000)].astype(float)
    q = v[:len(v) // 160 * 160].reshape(-1, 160)
    db = 10 * np.log10((q ** 2).mean(1) + 1e-12)
    res = [[db[i + k] - db[i - 6:i].mean() for k in (2, 5, 10, 15)]
           for i in range(10, len(db) - 40)
           if db[i - 6:i].min() > -50 and db[i + 3:i + 25].max() < db[i - 6:i].mean() - 12 and db[i] < db[i - 1] - 3]
    return {"cauda 20/50/100/150 ms": "/".join(f"{x:.1f}" for x in np.median(res, 0))} if res else {}


def timbre(arquivo):
    return {"timbre 1-3k/3-6k/6-8k": "/".join(f"{v:.1f}" for v in espectro(pcm(arquivo), leg)[3:])} if os.path.exists(arquivo) else {}


if pro is not None:
    linhas.append(("profissional", {**texto("profissional", [(f["inicio"], f["texto"]) for f in pro]), **volume("profissional"),
                                    **timbre(P("mix_profissional.pcm")), **fundo(P("mix_profissional.pcm"), P("voz_profissional.pcm")),
                                    **cauda(P("voz_profissional.pcm"))}))
linhas.append(("original", {**timbre(P("mix_original.pcm")), **fundo(P("mix_original.pcm"), P("voz_original.pcm")),
                            **cauda(P("voz_original.pcm"))}))
for v in a.versoes:
    rot, _, mkv = v.partition("=")
    rel = json.load(open(mkv + ".dublagem.json", encoding="utf-8"))
    dub = P(f"dub_{rot}.pcm")
    if not os.path.exists(dub):
        subprocess.run(["ffmpeg", "-v", "error", "-y", "-i", mkv, "-map", "0:a:0", "-t", str(a.ate), "-ac", "1", "-ar", "16000",
                        "-f", "s16le", dub], check=True)
    furos = re.search(r"furos: (\d+)", rodar("furos.py", P("legenda.srt"), mkv + ".dublagem.json", dub, P("original.pcm"), "--ate", str(a.ate)))
    boca = re.search(r"boca aberta sem dublagem [\d.]+ s \((\d+)%\), dublagem de boca fechada [\d.]+ s \((\d+)%\)",
                     rodar("descompasso.py", P("original.pcm"), a.transcricao, dub, "--ate", str(a.ate)))
    adaptadas = [f["texto"] for f in rel if f.get("alongada") or f.get("encurtada")]
    linhas.append((rot, {
        "furos": furos.group(1) if furos else "?",
        "boca aberta sem voz / voz de boca fechada": f"{boca.group(1)}% / {boca.group(2)}%" if boca else "?",
        "adaptadas com muleta": f"{sum(bool(re.search(MULETAS, t, re.I)) for t in adaptadas)}/{len(adaptadas)}",
        **texto(rot, [(f["inicio"], f["texto"]) for f in rel]), **volume(rot), **expressao(rot, rel), **timbre(dub),
        **fundo(dub, P(f"voz_{rot}.pcm")), **cauda(P(f"voz_{rot}.pcm"))}))

for rot, m in linhas:
    print(f"{rot:14s} " + "  ".join(f"{k}: {v:.2f}" if isinstance(v, float) else f"{k}: {v}" for k, v in m.items() if v is not None))
