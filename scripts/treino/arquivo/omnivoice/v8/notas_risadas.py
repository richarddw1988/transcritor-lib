"""Notas dos detectores v4 e v5 (separadas) nas 9 risadas do Malcolm E01 e nível da voz separada em inglês no trecho."""
import json, sys
import numpy as np, soundfile, torch
sys.path.insert(0, "/s/risada")
import risada as R
redes = {}
for v in ("v4", "v5"):
    m = R.Detector(); m.load_state_dict(torch.load(f"/det/{v}/modelo.pt", map_location="cpu", weights_only=True)); redes[v] = m.eval()
voz, sr = soundfile.read("/det/voz/malcolm_e01.wav", dtype="float32")
n = int(R.JANELA * R.TAXA)
for r in json.load(open("/v5/risadas_v7b.json", encoding="utf-8")):
    a, b = r["inicio"], r["fim"]
    centros = np.arange(a, b + 1e-9, R.PASSO) if b - a > R.JANELA else [(a + b) / 2]
    lote = torch.stack([R.logmel(np.pad(voz[max(0, int((c - R.JANELA / 2) * sr)):][:n], (0, n - len(voz[max(0, int((c - R.JANELA / 2) * sr)):][:n])))) for c in centros])
    with torch.no_grad():
        p = {v: round(float(torch.sigmoid(m(lote)).max()), 2) for v, m in redes.items()}
    seg = voz[int(a * sr):int(b * sr)]
    ctx = voz[int((a - 3) * sr):int((b + 3) * sr)]
    nivel = 20 * np.log10(np.sqrt((seg ** 2).mean()) + 1e-9) - 20 * np.log10(np.sqrt((ctx ** 2).mean()) + 1e-9)
    print(r["id"], p, "voz separada vs 3 s em volta:", round(float(nivel), 1), "dB", flush=True)
