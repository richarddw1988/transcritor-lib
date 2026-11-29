"""Medidas das falas, com a mesma conta do scripts/treino/emocao/bancada.py (16 kHz, pYIN 60–500 Hz, RMS em 50 ms).

Roda na imagem do dublador (tem librosa):
  docker run --rm -v <saida>:/saida -v <este diretório>:/s --entrypoint python transcritor/dublador:omnivoice-0.2.4 \
    /s/medir.py genero /s/falas.json /saida
      -> gênero da voz de cada fala pelo tom mediano do original (original/<id>.wav); grava /saida/falas_vozes.json
  ... /s/medir.py bancada /s/falas.json /saida
      -> /saida/falas_bancada.json para o bancada.py: "emocao" vira a "etiqueta" (só as emoções e entregas que o
         adaptador conhece: neutral, happy, sad, angry, scared, surprised + shouting/whisper)
  ... /s/medir.py medidas /s/falas.json /saida original qwen-design qwen-custom chatterbox ...
      -> por variante e fala: duração, tom mediano e variação de tom (semitons), dinâmica de volume (p90 − p10, dB);
         junta em /saida/medidas.json (as variantes da bancada já estão lá, gravadas por ela). Com o volume do
         dublador montado só para leitura (-v transcritor-dublador-hf:/root/.cache/huggingface:ro), também o timbre
         (ECAPA, CPU): semelhança com a amostra da voz (ref_<voz>.wav, a que o OmniVoice e o Chatterbox clonam) e
         "mesma voz", a média da semelhança entre as falas do mesmo gênero dentro da variante, e o desvio dela
         ("mesma_voz_dp": quanto o timbre oscila de uma fala para outra).
  ... /s/medir.py impressao /s/falas.json /saida original omnivoice-base ...   (com -v <repo>/docker/dublador:/app,
      o volume do dublador :ro, HF_HUB_OFFLINE=1 e --gpus all)
      -> a "impressão" do servidor do dublador (a que a lib usa para separar personagens): probabilidade de voz
         de homem / mulher / criança (audeering) e idade estimada; acrescenta "homem" e "idade" a cada fala
"""

import json
import os
import sys

import librosa
import numpy as np

LIMIAR_HZ = 165  # abaixo: voz masculina (homens adultos ~85–155 Hz, mulheres ~165–255 Hz)


def carregar(caminho):
    x, _ = librosa.load(caminho, sr=16000, mono=True)
    return x


def tom_hz(x):
    f0, voz, _ = librosa.pyin(x, fmin=60, fmax=500, sr=16000, frame_length=1024)
    return f0[voz & ~np.isnan(f0)]


def medidas(x):
    f0 = tom_hz(x)
    st = 12 * np.log2(f0 / 100) if len(f0) else np.array([])
    rms = librosa.feature.rms(y=x, frame_length=800, hop_length=160)[0]
    db = 20 * np.log10(rms[rms > rms.max() * 0.03] + 1e-9)
    return {"tom": round(float(np.median(st)), 2) if len(st) else None,
            "tom_dp": round(float(np.std(st)), 2) if len(st) > 5 else None,
            "dinamica": round(float(np.percentile(db, 90) - np.percentile(db, 10)), 2) if len(db) > 5 else None,
            "duracao": round(len(x) / 16000, 3)}


modo, arq_falas, saida = sys.argv[1:4]
falas = json.load(open(arq_falas, encoding="utf-8"))
if modo == "bancada":
    json.dump([{"id": f["id"], "texto": f["texto"], "voz": f["voz"], "emocao": f["etiqueta"]} for f in falas],
              open(os.path.join(saida, "falas_bancada.json"), "w", encoding="utf-8"), ensure_ascii=False, indent=1)
elif modo == "impressao":
    sys.path.insert(0, "/app")
    import servidor

    arq = os.path.join(saida, "medidas.json")
    todas = json.load(open(arq, encoding="utf-8"))
    for variante in sys.argv[4:]:
        erradas = []
        for f in falas:
            imp = servidor.impressao(open(os.path.join(saida, variante, f"{f['id']}.wav"), "rb").read())
            m = todas[variante][str(f["id"])]
            m["homem"], m["idade"] = imp["genero"]["homem"], imp["idade"]
            if (m["homem"] >= 0.5) != (f["voz"] == "male"):
                erradas.append(f["id"])
        print(f"{variante}: gênero diferente do personagem nas falas {erradas or 'nenhuma'}", flush=True)
    json.dump(todas, open(arq, "w", encoding="utf-8"), indent=1)
elif modo == "genero":
    for f in falas:
        f0 = tom_hz(carregar(os.path.join(saida, "original", f"{f['id']}.wav")))
        f["f0_hz"] = round(float(np.median(f0)), 1) if len(f0) else None
        f["voz"] = "male" if f["f0_hz"] is not None and f["f0_hz"] < LIMIAR_HZ else "female"
        print(f["id"], f["f0_hz"], f["voz"], f["original"], flush=True)
    json.dump(falas, open(os.path.join(saida, "falas_vozes.json"), "w", encoding="utf-8"), ensure_ascii=False, indent=1)
else:
    ecapa = None
    if os.path.isdir("/root/.cache/huggingface/ecapa"):
        import torch
        from speechbrain.inference.speaker import EncoderClassifier

        ecapa = EncoderClassifier.from_hparams(source="/root/.cache/huggingface/ecapa", savedir="/tmp/ecapa",
                                               run_opts={"device": "cpu"})

    def vetor(x):
        e = ecapa.encode_batch(torch.from_numpy(x)[None])[0, 0].float().numpy()
        return e / np.linalg.norm(e)

    refs = {v: vetor(carregar(os.path.join(saida, f"ref_{v}.wav"))) for v in ("male", "female")} if ecapa else {}
    arq = os.path.join(saida, "medidas.json")
    todas = json.load(open(arq, encoding="utf-8")) if os.path.exists(arq) else {}
    for variante in sys.argv[4:]:
        todas.setdefault(variante, {})
        vetores = {}
        for f in falas:
            caminho = os.path.join(saida, variante, f"{f['id']}.wav")
            if os.path.exists(caminho):
                x = carregar(caminho)
                m = todas[variante][str(f["id"])] = {**todas[variante].get(str(f["id"]), {}), **medidas(x)}
                if ecapa:
                    vetores[f["id"]] = (f["voz"], vetor(x))
                    m["ecapa"] = round(float(vetores[f["id"]][1] @ refs[f["voz"]]), 4)
        if vetores:
            pares = [float(a[1] @ b[1]) for i, a in vetores.items() for j, b in vetores.items() if i < j and a[0] == b[0]]
            todas[variante]["mesma_voz"] = round(float(np.mean(pares)), 4)
            # Desvio da semelhança entre pares: quanto o timbre oscila de uma fala para outra da mesma voz.
            todas[variante]["mesma_voz_dp"] = round(float(np.std(pares)), 4)
            print(f"{variante}: mesma voz {todas[variante]['mesma_voz']:.3f} (desvio {todas[variante]['mesma_voz_dp']:.3f}); ECAPA com a amostra "
                  f"{np.mean([v[1] @ refs[v[0]] for v in vetores.values()]):.3f}", flush=True)
        ms = [m for k, m in todas[variante].items() if not k.startswith("mesma_voz")]
        media = lambda k: np.mean([m[k] for m in ms if m[k] is not None])  # noqa: E731
        print(f"{variante}: {len(ms)} falas; dinâmica {media('dinamica'):.1f} dB; variação de tom {media('tom_dp'):.2f} st; "
              f"duração média {media('duracao'):.2f} s", flush=True)
    json.dump(todas, open(arq, "w", encoding="utf-8"), indent=1)
