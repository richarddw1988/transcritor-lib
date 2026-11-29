"""Qwen3-TTS 12Hz 1.7B: VoiceDesign (voz pela instrução) e CustomVoice (falante pronto + instrução de emoção).

  docker run --rm --gpus all -v transcritor-comparar-voz-hf:/root/.cache/huggingface -v <este diretório>:/s \
    -v <saida>:/saida transcritor/comparar-qwen /s/qwen.py design /s/falas.json /saida
  (troque design por custom para a CustomVoice)

Grava <saida>/qwen-<modo>/<id>.wav e <saida>/qwen-<modo>/tempos.json (tempo por fala, pico de VRAM do PyTorch).
A voz do personagem é fixa por gênero e a emoção vai como direção de ator (DIRECAO), em inglês.
"""

import json
import os
import sys
import time

import soundfile
import torch

torch.cuda.set_per_process_memory_fraction(11 / 12)
from qwen_tts import Qwen3TTSModel  # noqa: E402

DIRECAO = {
    "angry": "angry, irritated",
    "happy": "happy, cheerful",
    "happy, excited": "very happy and excited",
    "sad": "sad, downcast, quiet",
    "angry, shouting": "furious, shouting loudly",
    "surprised, happy": "pleasantly surprised, delighted",
    "angry, indignant": "indignant, outraged",
    "excited, determined": "excited and determined, intense",
    "sad, crying": "sad, crying, voice breaking, close to tears",
}
PESSOA = {"male": "A middle-aged man", "female": "A middle-aged woman"}
FALANTE = {"male": "Ryan", "female": "Serena"}  # CustomVoice: falantes prontos, um por gênero

modo, arq_falas, saida = sys.argv[1:4]
repo = {"design": "Qwen/Qwen3-TTS-12Hz-1.7B-VoiceDesign", "custom": "Qwen/Qwen3-TTS-12Hz-1.7B-CustomVoice"}[modo]
pasta = os.path.join(saida, f"qwen-{modo}")
os.makedirs(pasta, exist_ok=True)
t0 = time.perf_counter()
modelo = Qwen3TTSModel.from_pretrained(repo, device_map="cuda:0", dtype=torch.bfloat16, attn_implementation="sdpa")
carga = time.perf_counter() - t0
tempos = {"carga_s": round(carga, 1), "falas": {}}
for f in json.load(open(arq_falas, encoding="utf-8")):
    direcao = DIRECAO[f["emocao"]]
    torch.manual_seed(0)
    t0 = time.perf_counter()
    if modo == "design":
        instrucao = (f"{PESSOA[f['voz']]} speaking Brazilian Portuguese with a native Brazilian accent. "
                     f"Emotion and delivery: {direcao}.")
        wavs, sr = modelo.generate_voice_design(text=f["texto"], language="Portuguese", instruct=instrucao)
    else:
        instrucao = f"Speak Brazilian Portuguese with a native Brazilian accent. Emotion and delivery: {direcao}."
        wavs, sr = modelo.generate_custom_voice(text=f["texto"], language="Portuguese", speaker=FALANTE[f["voz"]],
                                                instruct=instrucao)
    torch.cuda.synchronize()
    tempos["falas"][f["id"]] = {"geracao_s": round(time.perf_counter() - t0, 2), "instrucao": instrucao}
    soundfile.write(os.path.join(pasta, f"{f['id']}.wav"), wavs[0], sr)
    print(f["id"], tempos["falas"][f["id"]]["geracao_s"], "s", instrucao, flush=True)
tempos["pico_vram_mib"] = round(torch.cuda.max_memory_allocated() / 2**20)
print(f"qwen-{modo}: carga {carga:.0f} s, pico {tempos['pico_vram_mib']} MiB", flush=True)
json.dump(tempos, open(os.path.join(pasta, "tempos.json"), "w", encoding="utf-8"), ensure_ascii=False, indent=1)
