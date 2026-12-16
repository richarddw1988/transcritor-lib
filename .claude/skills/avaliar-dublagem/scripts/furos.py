"""Furos da dublagem contra a legenda: cada fala da legenda precisa ter fala dublada cobrindo o tempo dela e som de voz.
uso: python furos.py LEGENDA.srt RELATORIO.json DUB.pcm ORIGINAL.pcm [--ate S] [--lista N]
Mostra só o tempo e as 3 primeiras palavras de cada fala (não reproduz a legenda)."""
import json, re, sys, numpy as np

def env(a):
    x = np.fromfile(a, np.int16).astype(float) / 32768; h = 160; n = len(x) // h
    return 10 * np.log10((x[:n*h].reshape(n, h) ** 2).mean(axis=1) + 1e-10)

def t(s):
    h, m, r = s.split(":"); return int(h) * 3600 + int(m) * 60 + float(r.replace(",", "."))

def falas_legenda(arq):
    blocos = re.split(r"\r?\n\r?\n", open(arq, encoding="utf-8-sig", errors="replace").read())
    for b in blocos:
        l = [x.strip() for x in b.strip().splitlines()]
        tempo = next((x for x in l if "-->" in x), None)
        if not tempo: continue
        a, b2 = [t(x.strip().split()[0]) for x in tempo.split("-->")]
        texto = " ".join(l[l.index(tempo) + 1:])
        texto = re.sub(r"<[^>]+>|\{[^}]+\}", "", texto)
        fala = re.sub(r"\[[^\]]*\]|\([^)]*\)|[♪#]", " ", texto)
        fala = re.sub(r"^[\s\-–]*[A-Z][A-Z .']+:", " ", fala).strip(" -–")
        if "♪" in texto or len(re.findall(r"[A-Za-zÀ-ÿ]", fala)) < 3: continue
        yield a, b2, fala

args = [a for a in sys.argv[1:] if not a.startswith("--")]
opt = {sys.argv[i][2:]: sys.argv[i+1] for i in range(1, len(sys.argv)-1) if sys.argv[i].startswith("--")}
args = [a for a in args if a not in opt.values()]
rel = json.load(open(args[1], encoding="utf-8")); ed = env(args[2]); eo = env(args[3])
pal = None
if "palavras" in opt:
    pal = sorted((w["inicio"], w["fim"]) for f in json.load(open(opt["palavras"], encoding="utf-8"))["frases"] for w in f["palavras"])
ate = float(opt.get("ate", min(len(ed), len(eo)) / 100 - 1))
# Nível de voz da dublagem: mediana, entre as falas, do percentil 90 da energia dentro de cada fala.
niveis = [np.percentile(ed[int(r["inicio"]*100):int(r["fim"]*100)], 90) for r in rel if r["fim"] - r["inicio"] > 0.5 and r["fim"] * 100 < len(ed)]
voz = np.median(niveis)
furos = []; n = 0
for a, b, fala in falas_legenda(args[0]):
    if b > ate: break
    n += 1
    qa, qb = int(a * 100), int(b * 100)
    # onde a voz original fala dentro da legenda (a legenda entra antes e fica depois da fala)
    ao = eo[qa:qb] > np.percentile(eo[qa:qb], 90) - 12
    idx = np.where(ao)[0]
    if len(idx) < 15: continue  # legenda sem voz no canal de diálogo
    fa, fb = a + idx[0] / 100, a + (idx[-1] + 1) / 100
    if pal is not None:
        # Régua 2b: onde as palavras transcritas dentro da legenda estão (a energia da janela inclui barulho de cena).
        dentro = [w for w in pal if a - 0.15 <= (w[0] + w[1]) / 2 <= b + 0.15]
        if dentro: fa, fb = max(a, dentro[0][0]), min(b, dentro[-1][1])
        if fb - fa < 0.15: continue
    coberto = sum(max(0, min(fb, r["fim"]) - max(fa, r["inicio"])) for r in rel)
    som = (ed[int(fa*100):int(fb*100)] > voz - 12).mean()
    motivo = None
    # Palavra solta ("How?", 0,15-0,25 s de voz) nunca chegava a 0,2 s de cobertura mesmo com a dublada em cima dela:
    # 18 dos 29 furos do v22 (Derry + Superman) eram isso. O mínimo vira metade da voz original quando ela é curta.
    if coberto < min(0.2, 0.5 * (fb - fa)): motivo = "sem fala dublada"
    elif coberto / (fb - fa) < 0.5: motivo = f"fala dublada cobre só {100*coberto/(fb-fa):.0f}%"
    elif som < 0.25: motivo = f"fala dublada sem som de voz ({100*som:.0f}% do tempo)"
    if motivo: furos.append((a, b, fa, fb, motivo, " ".join(fala.split()[:3])))
print(f"{n} falas na legenda até {ate:.0f} s; furos: {len(furos)} ({100*len(furos)/max(1,n):.1f}%)")
por = {}
for f in furos: por[f[4].split(" (")[0].split(" cobre")[0]] = por.get(f[4].split(" (")[0].split(" cobre")[0], 0) + 1
print("  ", por)
for a, b, fa, fb, motivo, ini in furos[:int(opt.get("lista", 40))]:
    print(f"  {int(a//60):02d}:{a%60:05.2f}-{int(b//60):02d}:{b%60:05.2f}  voz original {fa:.2f}-{fb:.2f}  {motivo}  | {ini}…")
