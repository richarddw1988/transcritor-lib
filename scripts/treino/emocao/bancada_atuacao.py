"""Bancada de atuação: o conjunto de 11 tipos (conjunto_atuacao.py, títulos fora do treino) gerado com a voz da
dublagem e comparado com a profissional, tipo a tipo. Cada fala: referência neutra da mesma voz (ECAPA ≥ 0,6), o
texto, a etiqueta da fala e a curva da própria profissional (o "ator" aqui):
  --curva v12   curva de emocao-v12/curvas (tom relativo ao normal ECAPA, volume relativo à fala), como o v12 treinou;
  --curva v13   curva de emocao-v13/curvas relativa à referência (tom e nível) e com o ritmo (progresso e pausas);
  --curva v14   a do v13 com a qualidade da voz (emocao-v14/qualidade) relativa à referência, sem o ritmo (v14 parte do v12).
  --curva v15   a do v14 com só a pausa do ritmo (sem o progresso quadro a quadro, que picotou o v13).
  --curva v16   a mesma do v15 (o v16 muda o treino: palavra reforçada no volume, reforco_volume.py).
Intensidade por palavra (v16): volume de cada palavra (Whisper) menos a mediana da fala, na gerada e na profissional,
casadas pela palavra normalizada; "r_volume_palavra" é a correlação delas na fala (as médias do tipo, só aprovadas).
Medidas na voz gerada e na profissional (palavras pelo Whisper do Speaches; pausas pela energia):
  subida de tom e de volume contra a referência; maior pausa; a palavra mais lenta (vezes a mediana); a palavra de
  maior destaque é a mesma da profissional?
Cada voz gerada passa pela barreira do juiz (juiz.bancada: vazamento, palavra a menos, picote, estalos...): as médias
do tipo são só das aprovadas, com "reprovadas" ao lado.
--ref lib: a referência é a do jeito da lib (juiz.amostra_lib: voz desenhada lendo a frase fixa, gênero e tom da
referência real), não a fala real; a real superestima o que a lib entrega (2026-12-07).
Dublador (8003) com o adaptador do braço e Speaches (8000) ligados.
  .venv-medidas\\Scripts\\python scripts/treino/emocao/bancada_atuacao.py dados/treinos/omnivoice <conjunto.json> <saida.json> <braço> --curva v12|v13|v14|v15|v16 [--ref lib]
"""
import base64
import io
import json
import os
import sys
import urllib.request
import wave

import numpy as np

AQUI = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, AQUI)
sys.path.insert(0, os.path.join(AQUI, "..", "..", "..", ".claude", "skills", "transferir-prosodia", "scripts"))
sys.path.insert(0, os.path.join(AQUI, "..", "..", "..", ".claude", "skills", "avaliar-dublagem", "scripts"))
import juiz  # noqa: E402
from prosodia import ler_wav  # noqa: E402
from treinar_util import com_qualidade, relativa_referencia  # noqa: E402

T, CONJ, SAIDA, BRACO = sys.argv[1:5]
CURVA = sys.argv[sys.argv.index("--curva") + 1] if "--curva" in sys.argv else "v12"
REF_LIB = "--ref" in sys.argv and sys.argv[sys.argv.index("--ref") + 1] == "lib"
amostras, niveis = {}, {}
MODELO = "edwixx/omnivoice-brpt-v15"
conj = json.load(open(CONJ, encoding="utf-8"))
cache = {}


def titulo(t):
    if t not in cache:
        b = f"{T}/v8/falas/{t}"
        voz = next(p for p in (f"{T}/{d}/voz/{t}.wav" for d in ("base-v1-v4", "v7", "v8", "../deteccao/risada")) if os.path.exists(p))
        x, sr = ler_wav(voz)
        e = np.load(f"{b}.ecapa.npy")
        cache[t] = {"falas": json.load(open(f"{b}.json", encoding="utf-8")), "rot": json.load(open(f"{b}.rotulos.json", encoding="utf-8")),
                    "sem": e @ e.T, "x": x, "sr": sr,
                    "c12": json.load(open(f"{T}/v12/curvas/{t}.curva.json", encoding="utf-8")),
                    "c13": json.load(open(f"{T}/v13/curvas/{t}.curva.json", encoding="utf-8")),
                    "q14": json.load(open(f"{T}/v14/qualidade/{t}.qualidade.json", encoding="utf-8"))
                    if os.path.exists(f"{T}/v14/qualidade/{t}.qualidade.json") else None,
                    "pro": json.load(open(f"{T}/v11/prosodia/{t}.prosodia.json", encoding="utf-8"))}
    return cache[t]


def trecho(d, k):
    f = d["falas"][k]
    return d["x"][int(f["inicio"] * d["sr"]):int(f["fim"] * d["sr"])]


def nivel_tom(y, sr):
    import parselmouth
    q = sr // 25; n = len(y) // q
    db = 20 * np.log10(np.sqrt((y[: n * q].reshape(n, q) ** 2).mean(1)) + 1e-9)
    hz = parselmouth.Sound(y, sampling_frequency=sr).to_pitch(pitch_floor=75, pitch_ceiling=650).selected_array["frequency"]
    return float(db[db > db.max() - 35].mean()), (float(np.median(12 * np.log2(hz[hz > 0]))) if (hz > 0).sum() > 5 else np.nan)


def medir(y, sr, ref_nivel, ref_tom, texto=None, texto_ref="", pausas_ator=None):
    nv, tm = nivel_tom(y, sr)
    ouvido = juiz.transcrever(y, sr)
    m = {"subida_db": round(nv - ref_nivel, 2), "subida_st": round(tm - ref_tom, 2) if not np.isnan(tm) else None,
         "maior_pausa": round(max((d for _, d in juiz.silencios(y, sr)), default=0), 2), "ouvido": " ".join(w["texto"] for w in ouvido),
         "pausas": [[round(p, 2), round(d, 2)] for p, d in juiz.pausas_relativas(y, sr, ouvido)]}
    if len(ouvido) >= 3:
        ator = juiz.perfil_ator(y, sr, ouvido)
        dps = ator["dur"] / ator["sil"]
        m["lenta_vezes"] = round(float(np.nanmax(dps) / np.nanmedian(dps)), 2)
        ze = np.nan_to_num(juiz._z(ator["st"])) + np.nan_to_num(juiz._z(ator["db"])) + np.nan_to_num(juiz._z(dps))
        m["destaque"] = juiz.normalizar(ouvido[int(np.argmax(ze))]["texto"])
        m["destaque_pos"] = round(float(ator["pos"][int(np.argmax(ze))]), 2)
        db = np.asarray(ator["db"], float)
        m["db_palavras"] = [[" ".join(juiz.normalizar(w["texto"])), None if np.isnan(v) else round(float(v - np.nanmedian(db)), 2)] for w, v in zip(ouvido, db)]
    if texto is not None:
        m["juiz"] = juiz.bancada(y, sr, texto, texto_ref, ouvido=ouvido, pausas_ator=pausas_ator)
    return m


def referencia(d, ref, chave):
    """(wav bytes, texto) da referência: a fala real ou, com --ref lib, a amostra do jeito da lib (em cache)."""
    x = trecho(d, ref)
    if not REF_LIB:
        return juiz.wav_bytes(x, d["sr"]), d["falas"][ref]["texto"]
    if chave not in amostras:
        imp = juiz.impressao(x, d["sr"])
        g = imp.get("genero") or {}
        y, sr, texto, _ = juiz.amostra_lib("mulher" if g.get("mulher", 0) > g.get("homem", 0) else "homem", imp.get("f0"), modelo=MODELO)
        amostras[chave] = (juiz.wav_bytes(y, sr), texto)
        niveis[chave] = nivel_tom(y, sr)
    return amostras[chave]


def falar(d, i, ref, curva, chave=None):
    r = d["rot"][i]
    ins = "portuguese accent" + (f", {r['emocao']}" if r["emocao"] not in (None, "neutral") else "") + \
          (f", {r['entrega']}" if r["entrega"] in ("shouting", "whisper") else "")
    wav_ref, texto_ref = referencia(d, ref, chave)
    pedido = {"texto": d["falas"][i]["texto"], "idioma": "pt", "referencia": base64.b64encode(wav_ref).decode(),
              "texto_referencia": texto_ref, "semente": 0, "lora": True, "modelo": MODELO, "instrucao": ins, "curva": curva}
    q = urllib.request.Request("http://localhost:8003/falar", data=json.dumps(pedido).encode(), method="POST", headers={"Content-Type": "application/json"})
    w = wave.open(io.BytesIO(urllib.request.urlopen(q, timeout=600).read()))
    return np.frombuffer(w.readframes(w.getnframes()), np.int16).astype(np.float64) / 32768, w.getframerate()


def r_palavras(a, b):
    """Correlação do volume por palavra (menos a mediana da fala) entre profissional e gerada, casando as palavras
    normalizadas em ordem (difflib); None com menos de 4 pares."""
    import difflib
    if not a or not b:
        return None
    sm = difflib.SequenceMatcher(a=[w for w, _ in a], b=[w for w, _ in b], autojunk=False)
    pares = [(a[i + k][1], b[j + k][1]) for i, j, n in sm.get_matching_blocks() for k in range(n)]
    pares = [(x, y) for x, y in pares if x is not None and y is not None]
    if len(pares) < 4:
        return None
    x, y = np.array(pares).T
    return round(float(np.corrcoef(x, y)[0, 1]), 3) if x.std() > 0 and y.std() > 0 else None


saida = {"braco": BRACO, "curva": CURVA, "referencia": "lib" if REF_LIB else "real", "tipos": {}}
for tipo, itens in conj["tipos"].items():
    linhas = []
    for it in itens:
        d = titulo(it["titulo"]); i = it["indice"]
        neutras = [k for k, (f, r) in enumerate(zip(d["falas"], d["rot"])) if k != i and r["emocao"] == "neutral" and r["entrega"] == "normal"
                   and 2.5 <= f["fim"] - f["inicio"] <= 10 and d["sem"][i, k] >= 0.6]
        if not neutras:
            continue
        ref = max(neutras, key=lambda k: d["sem"][i, k])
        if CURVA in ("v13", "v14", "v15", "v16"):
            curva = relativa_referencia(d["c13"][i], d["falas"][i], d["falas"][ref], d["pro"][i], d["pro"][ref])
            if CURVA in ("v14", "v15", "v16") and d["q14"]:
                curva = com_qualidade(curva, d["q14"][i], d["q14"][ref])
            if CURVA == "v14" and curva:  # v14 parte do v12: sem as colunas de ritmo do v13
                curva = {k: v for k, v in curva.items() if k not in ("prog", "pausa")}
            if CURVA in ("v15", "v16") and curva:  # v15: só a pausa
                curva = {k: v for k, v in curva.items() if k != "prog"}
        else:
            curva = d["c12"][i]
        rn, rt = nivel_tom(trecho(d, ref), d["sr"])
        pro = medir(trecho(d, i), d["sr"], rn, rt)
        y, sr = falar(d, i, ref, curva, (it["titulo"], ref))
        gn, gt = niveis.get((it["titulo"], ref), (rn, rt))  # com --ref lib, a voz gerada sobe em relação à amostra que ouviu
        ger = medir(y, sr, gn, gt, d["falas"][i]["texto"], juiz.AMOSTRA_LIB if REF_LIB else d["falas"][ref]["texto"],
                    pausas_ator=[tuple(p) for p in pro["pausas"]])
        ger["mesmo_destaque"] = ger.get("destaque") == pro.get("destaque")
        ger["r_volume_palavra"] = r_palavras(pro.get("db_palavras"), ger.get("db_palavras"))
        linhas.append({"titulo": it["titulo"], "indice": i, "texto": d["falas"][i]["texto"], "profissional": pro, "gerada": ger})
        print(BRACO, tipo, i, {k: pro.get(k) for k in ("subida_db", "subida_st", "maior_pausa", "lenta_vezes")}, "->",
              {k: ger.get(k) for k in ("subida_db", "subida_st", "maior_pausa", "lenta_vezes", "mesmo_destaque")}, ger["juiz"]["problemas"], flush=True)
    ok = [ln for ln in linhas if ln["gerada"]["juiz"]["aprovada"]]
    def media(lado, k):
        v = [ln[lado][k] for ln in ok if ln[lado].get(k) is not None]
        return round(float(np.mean(v)), 2) if v else None
    saida["tipos"][tipo] = {"n": len(linhas), "reprovadas": len(linhas) - len(ok), **{f"{k}_{lado}": media(lado, k) for k in ("subida_db", "subida_st", "maior_pausa", "lenta_vezes") for lado in ("profissional", "gerada")},
                            "mesmo_destaque": round(float(np.mean([ln["gerada"]["mesmo_destaque"] for ln in ok])), 2) if ok else None,
                            "r_volume_palavra": round(float(np.mean(rv)), 3) if (rv := [ln["gerada"]["r_volume_palavra"] for ln in ok if ln["gerada"].get("r_volume_palavra") is not None]) else None,
                            "falas": linhas}
json.dump(saida, open(SAIDA, "w", encoding="utf-8"), ensure_ascii=False, indent=1, default=float)
print(json.dumps({k: {a: b for a, b in v.items() if a != "falas"} for k, v in saida["tipos"].items()}, ensure_ascii=False, indent=1))
