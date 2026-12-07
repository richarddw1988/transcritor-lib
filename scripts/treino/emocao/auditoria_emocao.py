"""Auditoria do "não ouço emoção" (2026-12-07): onde a expressão se perde no gerador. Num título fora do treino
(sorveteiro), falas com raiva/grito da dublagem profissional, geradas com a mesma voz em braços que isolam uma causa:

  neutra      adaptador + curva da própria fala profissional, referência NEUTRA da mesma voz (como a lib faz)
  emotiva     igual, referência com EMOÇÃO da mesma voz (outra fala com raiva/grito)
  sem_lora    adaptador desligado, referência neutra, sem curva (o modelo base)
  sem_curva   adaptador ligado com a etiqueta, sem curva
  guia3       como "neutra", CFG 3,0 (padrão 2,0)

Mede em cada voz gerada e na profissional: faixa de tom (p90 − p10 dos quadros com voz, st), tom médio acima do da
referência (st), faixa de volume (dB) e o volume da fala em relação à referência. A pergunta: quanto do contraste da
profissional chega em cada braço.

Cada voz gerada passa pela barreira do juiz (juiz.bancada); o resumo é só das aprovadas, com "reprovadas" ao lado.
Dublador ligado (porta 8003) com o adaptador v12 (curvas) e Speaches (8000, para o juiz).
  .venv-medidas\\Scripts\\python scripts/treino/emocao/auditoria_emocao.py dados/treino <saida.json> [N]
"""
import base64
import io
import json
import os
import sys
import urllib.request
import wave

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "..", ".claude", "skills", "transferir-prosodia", "scripts"))
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "..", ".claude", "skills", "avaliar-dublagem", "scripts"))
import juiz  # noqa: E402
from curvas import medir as medir_curva  # noqa: E402
from prosodia import ler_wav  # noqa: E402

T, SAIDA = sys.argv[1], sys.argv[2]
N = int(sys.argv[3]) if len(sys.argv) > 3 else 16
TITULO, MODELO = "sorveteiro", "edwixx/omnivoice-brpt-v15"
falas = json.load(open(f"{T}/emocao-v8/falas/{TITULO}.json", encoding="utf-8"))
rot = json.load(open(f"{T}/emocao-v8/falas/{TITULO}.rotulos.json", encoding="utf-8"))
curvas = json.load(open(f"{T}/emocao-v12/curvas/{TITULO}.curva.json", encoding="utf-8"))
ecapa = np.load(f"{T}/emocao-v8/falas/{TITULO}.ecapa.npy")
x, sr = ler_wav(f"{T}/emocao/voz/{TITULO}.wav")
sem = ecapa @ ecapa.T
dur = lambda f: f["fim"] - f["inicio"]  # noqa: E731
neutras = [k for k, (f, r) in enumerate(zip(falas, rot)) if r["emocao"] == "neutral" and r["entrega"] == "normal" and 2.5 <= dur(f) <= 10]
raivas = [k for k, r in enumerate(rot) if r["emocao"] == "angry" or r["entrega"] == "shouting"]
casos = []
for i in raivas:
    if not (1.5 <= dur(falas[i]) <= 6) or not curvas[i]:
        continue
    n = [k for k in neutras if sem[i, k] >= 0.6]
    e = [k for k in raivas if k != i and sem[i, k] >= 0.6 and 2.0 <= dur(falas[k]) <= 10]
    if n and e:
        casos.append((i, max(n, key=lambda k: sem[i, k]), max(e, key=lambda k: sem[i, k])))
casos = casos[:: max(1, len(casos) // N)][:N]
print(f"{len(casos)} falas", flush=True)


def trecho(k):
    return x[int(falas[k]["inicio"] * sr):int(falas[k]["fim"] * sr)]


def wav_bytes(s, taxa):
    o = io.BytesIO(); w = wave.open(o, "wb"); w.setnchannels(1); w.setsampwidth(2); w.setframerate(taxa)
    w.writeframes((np.clip(s, -1, 1) * 32767).astype(np.int16).tobytes()); w.close(); return o.getvalue()


def falar(i, ref, lora, curva, guia=None):
    r = rot[i]
    ins = "portuguese accent" + (f", {r['emocao']}" if r["emocao"] != "neutral" else "") + (", shouting" if r["entrega"] == "shouting" else "")
    pedido = {"texto": falas[i]["texto"], "idioma": "pt", "referencia": base64.b64encode(wav_bytes(trecho(ref), sr)).decode(),
              "texto_referencia": falas[ref]["texto"], "semente": 0, "lora": lora, "modelo": MODELO, "instrucao": ins}
    if curva:
        pedido["curva"] = curvas[i]
    if guia:
        pedido["guia"] = guia
    q = urllib.request.Request("http://localhost:8003/falar", data=json.dumps(pedido).encode(), method="POST",
                               headers={"Content-Type": "application/json"})
    w = wave.open(io.BytesIO(urllib.request.urlopen(q, timeout=600).read()))
    return np.frombuffer(w.readframes(w.getnframes()), np.int16).astype(np.float64) / 32768, w.getframerate()


def medidas(y, taxa):
    c = medir_curva(y, taxa, None)
    if not c:
        return None
    st = np.array([v for v in c["st"] if v is not None]); db = np.array([v for v in c["db"] if v is not None])
    q = taxa // 25; n = len(y) // q
    nivel = 20 * np.log10(np.sqrt((y[: n * q].reshape(n, q) ** 2).mean(1)) + 1e-9)
    nivel = float(np.mean(nivel[nivel > nivel.max() - 35]))
    import parselmouth
    hz = parselmouth.Sound(y, sampling_frequency=taxa).to_pitch(pitch_floor=75, pitch_ceiling=650).selected_array["frequency"]
    tom = float(np.median(12 * np.log2(hz[hz > 0]))) if (hz > 0).sum() > 5 else np.nan
    return {"faixa_tom": float(np.percentile(st, 90) - np.percentile(st, 10)), "faixa_vol": float(np.percentile(db, 90) - np.percentile(db, 10)),
            "tom": tom, "nivel": nivel}


BRACOS = {"neutra": ("n", True, True, None), "emotiva": ("e", True, True, None), "sem_lora": ("n", False, False, None),
          "sem_curva": ("n", True, False, None), "guia3": ("n", True, True, 3.0)}
linhas = []
for i, n, e in casos:
    ref_n, ref_e = medidas(trecho(n), sr), medidas(trecho(e), sr)
    pro = medidas(trecho(i), sr)
    linha = {"fala": i, "texto": falas[i]["texto"], "rotulo": rot[i], "profissional": pro, "ref_neutra": ref_n, "ref_emotiva": ref_e}
    for nome, (qual, lora, cur, guia) in BRACOS.items():
        y, taxa = falar(i, n if qual == "n" else e, lora, cur, guia)
        m = medidas(y, taxa)
        ref = ref_n if qual == "n" else ref_e
        if m:
            m["juiz"] = juiz.bancada(y, taxa, falas[i]["texto"], falas[n if qual == "n" else e]["texto"])
        if m and ref_n:
            m["tom_acima_da_neutra"] = m["tom"] - ref_n["tom"]; m["nivel_acima_da_neutra"] = m["nivel"] - ref_n["nivel"]
        linha[nome] = m
    if pro and ref_n:
        pro["tom_acima_da_neutra"] = pro["tom"] - ref_n["tom"]; pro["nivel_acima_da_neutra"] = pro["nivel"] - ref_n["nivel"]
    linhas.append(linha)
    print(i, {k: (round(linha[k]["faixa_tom"], 1), round(linha[k].get("tom_acima_da_neutra", 0), 1)) for k in ["profissional", *BRACOS] if linha.get(k)}, flush=True)

resumo = {}
for k in ["profissional", *BRACOS]:
    v = [ln[k] for ln in linhas if ln.get(k) and ln[k].get("juiz", {}).get("aprovada", True)]
    resumo[k] = {m: round(float(np.nanmean([a[m] for a in v if m in a])), 2) for m in ("faixa_tom", "faixa_vol", "tom_acima_da_neutra", "nivel_acima_da_neutra")}
    resumo[k]["reprovadas"] = sum(1 for ln in linhas if ln.get(k) and not ln[k].get("juiz", {}).get("aprovada", True))
print(json.dumps(resumo, indent=1), flush=True)
json.dump({"resumo": resumo, "falas": linhas}, open(SAIDA, "w", encoding="utf-8"), ensure_ascii=False, indent=1, default=float)
