"""Chatterbox pt-BR: clona a mesma amostra de voz que o OmniVoice usa (ref_male.wav / ref_female.wav da bancada).

  docker run --rm --gpus all -v transcritor-comparar-voz-hf:/root/.cache/huggingface -v <este diretório>:/s \
    -v <saida>:/saida transcritor/comparar-chatterbox /s/chatterbox_ptbr.py /s/falas.json /saida

exaggeration 0,7 e cfg 0,3 em todas as falas (todas têm emoção); grava também com o neutro do modelo (0,5 / 0,5) em
<saida>/chatterbox-neutro, para ver se o exaggeration muda alguma coisa. Grava <saida>/chatterbox/<id>.wav e tempos.json.
"""

import json
import os
import sys
import time

import numpy as np
import soundfile
import torch

torch.cuda.set_per_process_memory_fraction(11 / 12)
from chatterbox.src.chatterbox.tts import ChatterboxTTS  # noqa: E402

arq_falas, saida = sys.argv[1:3]
t0 = time.perf_counter()
modelo = ChatterboxTTS.from_pretrained("cuda")
carga = time.perf_counter() - t0
for nome, exagero, cfg in (("chatterbox", 0.7, 0.3), ("chatterbox-neutro", 0.5, 0.5)):
    pasta = os.path.join(saida, nome)
    os.makedirs(pasta, exist_ok=True)
    torch.cuda.reset_peak_memory_stats()
    tempos = {"carga_s": round(carga, 1), "exaggeration": exagero, "cfg_weight": cfg, "falas": {}}
    for f in json.load(open(arq_falas, encoding="utf-8")):
        torch.manual_seed(0)
        t0 = time.perf_counter()
        wav = modelo.generate(f["texto"], audio_prompt_path=os.path.join(saida, f"ref_{f['voz']}.wav"),
                              exaggeration=exagero, cfg_weight=cfg, language_id="pt")
        torch.cuda.synchronize()
        tempos["falas"][f["id"]] = {"geracao_s": round(time.perf_counter() - t0, 2)}
        soundfile.write(os.path.join(pasta, f"{f['id']}.wav"), wav.squeeze(0).numpy().astype(np.float32), modelo.sr)
        print(nome, f["id"], tempos["falas"][f["id"]]["geracao_s"], "s", flush=True)
    tempos["pico_vram_mib"] = round(torch.cuda.max_memory_allocated() / 2**20)
    print(f"{nome}: carga {carga:.0f} s, pico {tempos['pico_vram_mib']} MiB", flush=True)
    json.dump(tempos, open(os.path.join(pasta, "tempos.json"), "w", encoding="utf-8"), indent=1)
