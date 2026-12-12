"""Gênero de cada personagem do Malcolm E01 (falas da dublagem, voz original em inglês separada) pelo detector atual e
pelo calibrado (calibrar.py, C=0,03, treinado sem o E01): quem troca de gênero com a calibração? Média das chances por
personagem, como Falantes.cs faz. Roda na imagem do dublador (mesmo comando de calibrar.py, com v37_falas.json e
en_voz.wav na pasta /m)."""
import json, sys
import numpy as np, soundfile, torch
sys.path.insert(0, "/s")
M = sys.argv[1] if len(sys.argv) > 1 else "/m"
sys.argv = [sys.argv[0], M]
import calibrar as c  # treina e imprime o resumo; deixa c.m (calibrado), c.IdadeGenero
from huggingface_hub import snapshot_download
from transformers import Wav2Vec2Processor
pasta = snapshot_download("audeering/wav2vec2-large-robust-24-ft-age-gender", allow_patterns=["*.json", "*.safetensors", "*.txt"])
proc = Wav2Vec2Processor.from_pretrained(pasta)
mod = c.IdadeGenero.from_pretrained(pasta).to("cuda").eval()
x, sr = soundfile.read(f"{M}/en_voz.wav", dtype="float32")
falas = json.load(open(f"{M}/v37_falas.json", encoding="utf-8"))
por = {}
with torch.no_grad():
    for f in falas:
        s = x[int(f["inicio"] * sr):int(f["fim"] * sr)]
        if len(s) < sr * 0.5:
            continue
        e = torch.from_numpy(np.asarray(proc(s, sampling_rate=16000)["input_values"][0], dtype=np.float32)).cuda()[None]
        h = mod.wav2vec2(e)[0].mean(dim=1)
        p = torch.softmax(mod.gender(h), dim=1)[0].cpu().numpy()
        pc = c.m.predict_proba(h.cpu().numpy())[0, 1]
        por.setdefault(f["falante"], []).append((p[0], p[1], pc))
        if f["falante"] in (2, 9):
            print(f"  fala do {f['falante']} em {f['inicio']:.1f}: atual P(homem) {p[1]:.2f}, calibrado {pc:.2f} | {f['original']}")
print("\npersonagem  falas  atual P(mulher) P(homem) -> voz   calibrado P(homem) -> voz")
for k in sorted(por):
    a = np.array(por[k]); mu, ho, cal = a[:, 0].mean(), a[:, 1].mean(), a[:, 2].mean()
    atual = "female" if mu >= ho else "male"; novo = "male" if cal > 0.5 else "female"
    print(f"{k:>10}  {len(a):5d}  {mu:13.2f} {ho:8.2f} -> {atual:6s} {cal:18.2f} -> {novo:6s}{'  TROCA' if atual != novo else ''}")
