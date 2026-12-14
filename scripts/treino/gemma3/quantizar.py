"""Grava uma cópia do gemma3 12B já quantizada em 4 bits (nf4, bitsandbytes) ao lado dos pesos completos
(<modelo>-nf4, 7,3 GB). Carregar o bf16 quantizando na hora passa de 20 GiB na placa de 12 GB; a cópia carrega com
7,3 GiB. Uma vez só, depois de baixar:  dados/gemma3/.venv/Scripts/python -X utf8 scripts/treino/gemma3/quantizar.py"""
import glob, os, shutil

import torch
from transformers import AutoModelForCausalLM, BitsAndBytesConfig

M = os.environ.get("GEMMA3_PESOS", "D:/Projetos/transcritor-dados/modelos/gemma-3-12b-it")
S = M + "-nf4"
m = AutoModelForCausalLM.from_pretrained(M, dtype=torch.bfloat16, device_map={"": 0}, quantization_config=BitsAndBytesConfig(
    load_in_4bit=True, bnb_4bit_quant_type="nf4", bnb_4bit_use_double_quant=True, bnb_4bit_compute_dtype=torch.bfloat16))
m.save_pretrained(S)
for f in glob.glob(M + "/*"):
    b = os.path.basename(f)
    if not b.startswith("model") and not b.endswith(".md") and not os.path.exists(os.path.join(S, b)):
        shutil.copy(f, S)
print("gravado", S)
