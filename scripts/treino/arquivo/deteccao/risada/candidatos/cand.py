"""Candidatos a som de voz (como Dublador.SonsDeVoz, revertido em c076140) nos 10 min do Malcolm E01 e a probabilidade de
risada do detector em cada um (janelas de 0,96 s com o centro dentro do candidato; a maior). Verdade pela SDH (±0,5 s)."""
import json, re, sys
import numpy as np, soundfile, torch
sys.path.insert(0, "/s")
import risada as R
TIT = sys.argv[1]
voz, sr = soundfile.read(f"/det/voz/{TIT}.wav", dtype="float32")
itens = R.ler_srt(f"/det/sdh/{TIT}_TESTE.srt")
if TIT == "malcolm_e01":
    voz = voz[: 600 * sr]
    trans = json.load(open("/ref/e01leg_10min.mkv.transcricao.json", encoding="utf-8"))
    frases = [(f["inicio"], f["fim"]) for f in trans["frases"]]
    dub = json.load(open("/v31/e01leg_10min.v31.pt.revisar.mkv.dublagem.json", encoding="utf-8"))
    dubl = [(f["inicio"], f["fim"]) for f in dub]
else:
    # Sem transcrição: as linhas da SDH com fala (tirando as marcas) fazem as vezes das frases e das falas dubladas.
    frases = [(a, b) for a, b, t in itens if re.sub(r"[\[(][^\])]*[\])]|<[^>]*>|[-♪\s]", "", t)]
    dubl = frases
falas = frases + dubl
h = int(.02 * sr); n = len(voz) // h
db = 10 * np.log10((voz[: n * h].reshape(n, h) ** 2).mean(1) + 1e-12)
T = np.arange(n) * .02
nas = np.sort(db[[any(a <= t < b for a, b in dubl) for t in T]])
lim = nas[len(nas) * 3 // 4] - 20
livre = np.array([not any(a - .1 <= t < b + .1 for a, b in falas) for t in T])
tr = []
for q in np.flatnonzero((db >= lim) & livre):
    if tr and T[q] - tr[-1][1] <= .15: tr[-1][1] = T[q] + .02
    else: tr.append([T[q], T[q] + .02])
cand = [(a, b) for a, b in tr if .25 <= b - a <= 2 and any(a - f1 <= 1.5 and f0 - b <= 1.5 for f0, f1 in dubl)]
risos = [(a, b) for a, b, t in itens if R.RISADA.search(t) and a < len(voz) / sr]
modelos = {}
for nome in sys.argv[2:]:
    m = R.Detector(); m.load_state_dict(torch.load(f"/det/{nome}/modelo.pt", map_location="cpu", weights_only=True)); modelos[nome] = m.eval()
N = int(R.JANELA * sr)
out = []
for a, b in cand:
    centro = (a + b) / 2
    cs = np.arange(a, b + 1e-9, R.PASSO) if b - a > R.JANELA else [centro]
    lote = torch.stack([R.logmel(np.pad(voz[max(0, int((c - R.JANELA / 2) * sr)):][:N], (0, max(0, N - len(voz[max(0, int((c - R.JANELA / 2) * sr)):][:N]))))) for c in cs])
    ps = {k: round(float(torch.sigmoid(m(lote)).max()), 3) for k, m in modelos.items()}
    verdade = any(a < y + .5 and b > x - .5 for x, y in risos)
    out.append({"inicio": round(a, 2), "fim": round(b, 2), "risada_sdh": verdade, **ps})
for o in out:
    if TIT == "malcolm_e01" or o["risada_sdh"] or max(o[k] for k in modelos) >= .5: print(json.dumps(o))
print(TIT, round(len(voz) / sr / 60, 1), "min; candidatos", len(out), "com risada na SDH", sum(o["risada_sdh"] for o in out), "risadas SDH", len(risos))
for k in modelos:
    for l in (.3, .5, .7, .9):
        ac = sum(o[k] >= l and o["risada_sdh"] for o in out); fa = sum(o[k] >= l and not o["risada_sdh"] for o in out)
        print(k, l, "acertos", ac, "falsos", fa)
