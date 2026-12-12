"""Bancada do adaptador v11: a voz obedece às marcas de tom/ênfase por palavra? Num título que ficou fora do treino
(sorveteiro), cada fala é gerada com a referência de outra fala neutra da mesma voz (a dublagem faz igual) e o texto
marcado pela curva da própria dublagem profissional; mede a correlação do tom por palavra da voz gerada com o da
profissional (Praat), a faixa de tom, o pico na palavra certa, o HNR e a impressão ECAPA com a referência.
Cada voz passa pela barreira do juiz (juiz.bancada, precisa do Speaches); o resumo é só das aprovadas.

Fala com o dublador já ligado (porta 8003) com o adaptador do braço:
  .venv-medidas\\Scripts\\python scripts/treino/emocao/bancada_prosodia.py dados/treino <saida.json> <nome> [--sem-marcas] [--sem-lora] [--curva]

--curva (adaptador v12): texto sem marcas e a curva de tom e volume por quadro da própria fala profissional
(emocao-v12/curvas, de curvas.py) no campo "curva" do pedido.
"""
import base64, io, json, os, sys, urllib.request, wave
import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "..", ".claude", "skills", "avaliar-dublagem", "scripts"))
from prosodia import ler_wav, medir_palavras  # noqa: E402
import voz_praat  # noqa: E402
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "..", ".claude", "skills", "transferir-prosodia", "scripts"))
import juiz  # noqa: E402

T = sys.argv[1]
SAIDA, NOME = sys.argv[2], sys.argv[3]
SEM_MARCAS, SEM_LORA, CURVA = "--sem-marcas" in sys.argv, "--sem-lora" in sys.argv, "--curva" in sys.argv
TITULO, N = "sorveteiro", 40

falas = json.load(open(f"{T}/emocao-v8/falas/{TITULO}.json", encoding="utf-8"))
rot = json.load(open(f"{T}/emocao-v8/falas/{TITULO}.rotulos.json", encoding="utf-8"))
pro = json.load(open(f"{T}/emocao-v11/prosodia/{TITULO}.prosodia.json", encoding="utf-8"))
curvas = json.load(open(f"{T}/emocao-v12/curvas/{TITULO}.curva.json", encoding="utf-8")) if CURVA else None
ecapa = np.load(f"{T}/emocao-v8/falas/{TITULO}.ecapa.npy")
trans = json.load(open(f"{T}/emocao/midias/{TITULO}.pt.mka.transcricao.json", encoding="utf-8"))["frases"]
x, sr = ler_wav(f"{T}/emocao/voz/{TITULO}.wav")
sem = ecapa @ ecapa.T
neutras = [k for k, (f, r) in enumerate(zip(falas, rot)) if r["emocao"] == "neutral" and r["entrega"] == "normal" and 2.5 <= f["fim"] - f["inicio"] <= 10]
alvos = []
for i, (f, z) in enumerate(zip(falas, pro)):
    if z and len(z["palavras"]) >= 5 and 1.5 <= f["fim"] - f["inicio"] <= 6 and "^" in z["texto"] and sum(s is not None for s in z["st"]) >= 4:
        cand = [k for k in neutras if k != i and sem[i, k] >= 0.6]
        if cand:
            alvos.append((i, max(cand, key=lambda k: sem[i, k])))
alvos = alvos[:: max(1, len(alvos) // N)][:N]


def wav_bytes(s, taxa):
    o = io.BytesIO(); w = wave.open(o, "wb"); w.setnchannels(1); w.setsampwidth(2); w.setframerate(taxa)
    w.writeframes((np.clip(s, -1, 1) * 32767).astype(np.int16).tobytes()); w.close(); return o.getvalue()


def post(caminho, corpo, js=True):
    q = urllib.request.Request(f"http://localhost:8003{caminho}", data=json.dumps(corpo).encode() if js else corpo, method="POST",
                               headers={"Content-Type": "application/json"} if js else {})
    return urllib.request.urlopen(q, timeout=600).read()


def r(a, b):
    a, b = np.array(a, float), np.array(b, float); ok = ~np.isnan(a) & ~np.isnan(b)
    return float(np.corrcoef(a[ok], b[ok])[0, 1]) if ok.sum() >= 4 and np.std(a[ok]) > 0 and np.std(b[ok]) > 0 else np.nan


res = []
for i, j in alvos:
    f, z = falas[i], pro[i]
    ref = x[int(falas[j]["inicio"] * sr):int(falas[j]["fim"] * sr)]
    texto = f["texto"] if SEM_MARCAS or CURVA else z["texto"]
    dur = round(f["fim"] - f["inicio"], 2)
    pedido = {"texto": texto, "idioma": "pt", "referencia": base64.b64encode(wav_bytes(ref, sr)).decode(),
              "texto_referencia": falas[j]["texto"], "instrucao": "portuguese accent", "duracao": dur, "semente": 0,
              "lora": not SEM_LORA, "modelo": "edwixx/omnivoice-brpt-v15"}
    if CURVA and curvas[i]:
        pedido["curva"] = curvas[i]
    w = wave.open(io.BytesIO(post("/falar", pedido)))
    g = np.frombuffer(w.readframes(w.getnframes()), np.int16).astype(np.float64) / 32768
    # tempos de palavra na voz gerada: proporcionais aos da original (mesma duração pedida)
    pal = trans[f["indice"]]["palavras"]
    t0, t1 = pal[0]["inicio"], pal[-1]["fim"]
    esc = (len(g) / 24000) / max(1e-3, t1 - t0)
    pg = [{"inicio": (p["inicio"] - t0) * esc, "fim": (p["fim"] - t0) * esc} for p in pal]
    st_g, _ = medir_palavras(g, 24000, pg)
    st_o = z["st"]
    vg = [np.nan if s is None else s for s in st_g]; vo = [np.nan if s is None else s for s in st_o]
    pico = int(np.nanargmax(vo)) if not np.all(np.isnan(vo)) else -1
    pico_g = int(np.nanargmax(vg)) if not np.all(np.isnan(vg)) else -2
    e = float(np.array(json.loads(post("/impressao", wav_bytes(g, 24000), False))["vetor"]) @
              np.array(json.loads(post("/impressao", wav_bytes(ref, sr), False))["vetor"]))
    pr = voz_praat.medidas(g, 24000)
    fx = lambda v: float(np.nanpercentile(v, 90) - np.nanpercentile(v, 10)) if np.sum(~np.isnan(v)) >= 3 else np.nan
    res.append({"fala": i, "r_tom": r(vo, vg), "faixa_gerada": fx(np.array(vg)), "faixa_original": fx(np.array(vo)),
                "pico_certo": abs(pico - pico_g) <= 1, "hnr": pr["hnr_db"], "ecapa": e,
                "juiz": juiz.bancada(g, 24000, texto.replace("^", ""), falas[j]["texto"])})
    print(i, {k: (round(v, 2) if isinstance(v, float) else v) for k, v in res[-1].items()}, flush=True)
reprovadas = sum(not d["juiz"]["aprovada"] for d in res)
res_ok = [d for d in res if d["juiz"]["aprovada"]] or res
m = lambda k: round(float(np.nanmean([d[k] for d in res_ok])), 3)
resumo = {"braco": NOME, "falas": len(res), "reprovadas": reprovadas, "r_tom": m("r_tom"), "faixa_gerada": m("faixa_gerada"), "faixa_original": m("faixa_original"),
          "pico_certo": round(float(np.mean([d["pico_certo"] for d in res_ok])), 3), "hnr": m("hnr"), "ecapa": m("ecapa")}
print(json.dumps(resumo, ensure_ascii=False))
todos = json.load(open(SAIDA, encoding="utf-8")) if os.path.exists(SAIDA) else {}
todos[NOME] = {"resumo": resumo, "falas": res}
json.dump(todos, open(SAIDA, "w", encoding="utf-8"), ensure_ascii=False, indent=1)
