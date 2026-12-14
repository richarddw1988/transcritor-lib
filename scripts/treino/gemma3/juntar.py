"""Junta o LoRA da intenção aos pesos completos do gemma3 12B (bf16), arquivo por arquivo (cada shard ~5 GB: a máquina
tem 32 GB de RAM e o bf16 inteiro não cabe com o resto aberto), para importar no Ollama (o Ollama 0.40 não aceita mais
ADAPTER). W' = W + (alpha/r) · B·A só nas camadas de texto que o LoRA treinou; o resto é copiado.

  dados/gemma3/.venv/Scripts/python -X utf8 scripts/treino/gemma3/juntar.py <pontos/passo-N> <saida>
Depois: ollama create com --quantize q4_K_M (ver README)."""
import glob, json, os, shutil, sys

import torch
from safetensors import safe_open
from safetensors.torch import save_file

M = os.environ.get("GEMMA3_PESOS", "D:/Projetos/transcritor-dados/modelos/gemma-3-12b-it")
PONTO, SAIDA = sys.argv[1], sys.argv[2]
os.makedirs(SAIDA, exist_ok=True)
cfg = json.load(open(os.path.join(PONTO, "adapter_config.json"), encoding="utf-8"))
esc = cfg["lora_alpha"] / cfg["r"]

lora = {}
with safe_open(os.path.join(PONTO, "adapter_model.safetensors"), "pt") as f:
    for k in f.keys():
        # base_model.model.model.language_model.layers.0.mlp.down_proj.lora_A.weight
        #   -> language_model.model.layers.0.mlp.down_proj.weight
        base = k.replace("base_model.model.model.language_model.", "language_model.model.")
        base, lado = base.rsplit(".lora_", 1)
        lora.setdefault(base + ".weight", {})[lado[0]] = f.get_tensor(k).float()

usados = 0
for arq in sorted(glob.glob(os.path.join(M, "model-*.safetensors"))):
    saida = {}
    with safe_open(arq, "pt") as f:
        meta = f.metadata()
        for k in f.keys():
            t = f.get_tensor(k)
            if k in lora:
                ab = lora[k]
                t = (t.float() + esc * (ab["B"] @ ab["A"])).to(t.dtype)
                usados += 1
            saida[k] = t
    save_file(saida, os.path.join(SAIDA, os.path.basename(arq)), metadata=meta)
    print(os.path.basename(arq), "ok", flush=True)
    del saida
assert usados == len(lora), (usados, len(lora))
for f in glob.glob(os.path.join(M, "*")):
    b = os.path.basename(f)
    if not b.startswith("model-") and not b.endswith(".md"):
        shutil.copy(f, SAIDA)
print(f"juntado: {usados} matrizes com LoRA (escala {esc}) em {SAIDA}")
