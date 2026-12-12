"""Prepara o treino do LoRA do MOSS com a curva (v1 do MOSS): pares (referência, alvo) das falas da dublagem brasileira
dos títulos DUAL, com os mesmos filtros do treino do OmniVoice (scripts/treino/emocao/treinar.py: fim limpo, >= 5 falas
de voz parecida, resíduo <= -10 dB, sem sorveteiro e thunderbolts_TESTE; Malcolm E01 nunca entrou), alvo de 1 a 8 s
(sem checkpointing a memória cresce com a fala), referência = fala mais parecida pela ECAPA (>= 0,6) da mesma voz, e a
curva do v13 (tom e volume a 40 ms). Codifica cada fala usada com o codec (GPU, bf16) e grava na saída:
codigos/<título>.pt ({índice: códigos int16 [T, 12]}) e pares.json. ~3% dos alvos (por hash) ficam para avaliação.
  dados/moss-tts/.venv/Scripts/python scripts/treino/moss/preparar.py [saída]   (padrão dados/treinos/moss/v1-curva-ator/dados)"""
import json, os, sys, time, zlib
import numpy as np
import soundfile
import torch
from transformers import AutoProcessor

MOD = "D:/Projetos/transcritor-dados/modelos/moss-tts"
T = "F:/Projeto/transcritor-lib/dados/treinos/omnivoice"
SAIDA = sys.argv[1] if len(sys.argv) > 1 else "F:/Projeto/transcritor-lib/dados/treinos/moss/v1-curva-ator/dados"
EXCLUIR = ("sorveteiro", "thunderbolts_TESTE")
os.makedirs(os.path.join(SAIDA, "codigos"), exist_ok=True)


def achar_voz(t):
    for d in ("base-v1-v4", "v7", "v8"):
        c = f"{T}/{d}/voz/{t}.wav"
        if os.path.exists(c):
            return c
    return None


titulos = sorted({a.split(".")[0] for a in os.listdir(f"{T}/v8/falas") if a.endswith(".json") and a.count(".") == 1})
proc = AutoProcessor.from_pretrained(f"{MOD}/MOSS-TTS-Local-Transformer-v1.5", trust_remote_code=True,
                                     codec_path=f"{MOD}/MOSS-Audio-Tokenizer-v2", codec_weight_dtype="bf16")
proc.audio_tokenizer = proc.audio_tokenizer.to("cuda").eval()
pares, resumo, t0 = [], {}, time.time()
for t in titulos:
    if t in EXCLUIR:
        continue
    voz = achar_voz(t)
    arq_c = f"{T}/v13/curvas/{t}.curva.json"
    if voz is None or not os.path.exists(arq_c):
        resumo[t] = "sem voz ou curva"; continue
    falas = json.load(open(f"{T}/v8/falas/{t}.json", encoding="utf-8"))
    rot = json.load(open(f"{T}/v8/falas/{t}.rotulos.json", encoding="utf-8"))
    curvas = json.load(open(arq_c, encoding="utf-8"))
    ecapa = np.load(f"{T}/v8/falas/{t}.ecapa.npy")
    res_c = f"{T}/v8/falas/{t}.residuo.json"
    residuo = json.load(open(res_c, encoding="utf-8")) if os.path.exists(res_c) else [None] * len(falas)
    sem = ecapa @ ecapa.T
    dur = np.array([f["fim"] - f["inicio"] for f in falas])
    limpa = np.array([f.get("fim_limpo") is not False and (residuo[i] is None or residuo[i] <= -10) for i, f in enumerate(falas)])
    usados = {}
    for i, f in enumerate(falas):
        c = curvas[i] if i < len(curvas) else None
        if not (limpa[i] and 1.0 <= dur[i] <= 8.0 and rot[i].get("vizinhos", 0) >= 5 and c and c.get("db")):
            continue
        cand = [j for j in np.argsort(-sem[i]) if j != i and limpa[j] and 2.0 <= dur[j] <= 8.0 and sem[i, j] >= 0.6]
        if not cand:
            continue
        j = int(cand[0])
        usados[i] = usados[j] = True
        pares.append({"titulo": t, "alvo": i, "ref": j, "texto": f["texto"], "seg": round(float(dur[i]), 2),
                      "emocao": rot[i].get("emocao"), "st": c["st"], "db": c["db"],
                      "aval": zlib.crc32(f"{t}:{i}".encode()) % 33 == 0})
    x, sr = soundfile.read(voz, dtype="float32", always_2d=False)
    codigos = {}
    with torch.no_grad():
        for i in sorted(usados):
            f = falas[i]
            trecho = torch.from_numpy(x[int(f["inicio"] * sr):int(f["fim"] * sr)].copy())
            codigos[i] = proc.encode_audios_from_wav([trecho], sr)[0].to(torch.int16).cpu()
    torch.save(codigos, os.path.join(SAIDA, "codigos", f"{t}.pt"))
    resumo[t] = sum(1 for p in pares if p["titulo"] == t)
    print(f"{t}: {resumo[t]} pares, {len(codigos)} falas codificadas ({time.time() - t0:.0f} s)", flush=True)
json.dump(pares, open(os.path.join(SAIDA, "pares.json"), "w", encoding="utf-8"), ensure_ascii=False)
json.dump({"titulos": resumo, "pares": len(pares), "aval": sum(p["aval"] for p in pares),
           "segundos": round(time.time() - t0)}, open(os.path.join(SAIDA, "resumo.json"), "w", encoding="utf-8"), ensure_ascii=False, indent=1)
print(f"fim preparar: {len(pares)} pares ({sum(p['aval'] for p in pares)} de avaliação)", flush=True)
