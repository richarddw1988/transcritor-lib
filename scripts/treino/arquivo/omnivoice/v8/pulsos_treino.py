"""Forma dos pulsos das risadas PT do treino do v8 (as que entraram: tom <= 0,6), para comparar com a do ator."""
import glob, json, os, sys
import numpy as np, soundfile
sys.argv = [sys.argv[0], "__nada__"]
exec(open("/t/emocao-v8/pulsos.py", encoding="utf-8").read().split("voz, sr = soundfile.read")[0])
res = []
for f in sorted(glob.glob("/t/emocao-v8/risadas/*.json")):
    nome = os.path.basename(f)[:-5]
    if nome == "resumo": continue
    base = next((d for d in ("/t/emocao-v8", "/t/emocao-v7", "/t/emocao") if os.path.exists(f"{d}/voz/{nome}.wav")), None)
    info = soundfile.info(f"{base}/voz/{nome}.wav"); sr = info.samplerate
    for s in json.load(open(f, encoding="utf-8")):
        x, _ = soundfile.read(f"{base}/voz/{nome}.wav", start=int(s["inicio"] * sr), stop=int(s["fim"] * sr), dtype="float32")
        r = resumo(pulsos(x, sr))
        if r: res.append({**r, "dur": s["fim"] - s["inicio"], "repetir": s.get("repetir", 1)})
def q(k, sub): 
    v = [r[k] for r in sub if r.get(k) is not None]; return np.percentile(v, [25, 50, 75]).round(3).tolist()
for nome, sub in (("todas", res), ("sopradas", [r for r in res if r["repetir"] > 1])):
    print(nome, len(sub), {k: q(k, sub) for k in ("pulsos", "dur_ms", "queda_50ms", "intervalo_ms", "com_tom", "planura")})
boas = [r for r in res if r["pulsos"] >= 3 and r.get("intervalo_ms") and r["intervalo_ms"] <= 250 and r["queda_50ms"] >= 5 and r["planura"] >= 0.01]
print("pulsos ligados e com ar (>=3 pulsos, <=250 ms entre eles, queda >=5 dB, planura >=0,01):", len(boas), "de", len(res))
print("sem a exigência de ar:", len([r for r in res if r["pulsos"] >= 3 and r.get("intervalo_ms") and r["intervalo_ms"] <= 250 and r["queda_50ms"] >= 5]))
