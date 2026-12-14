"""Intenção pelo gemma3 12B com o LoRA treinado em scripts/treino/gemma3 (pesos completos em 4 bits, não o Ollama), no
mesmo pedido e na mesma saída do intencao_exemplos.py (chance dos dígitos 1–6 no 1º token), para comparar com o
Mistral e com o gemma3 do Ollama em auc_intencao.py. Sem --lora mede o gemma3 completo sem adaptador.

  dados/gemma3/.venv/Scripts/python -X utf8 intencao_lora.py <saida.json> <roteiro.json> [...] [--lora <pontos/passo-N>]
No contêiner treino-gemma3 (sem o ambiente do Windows): scripts/treino/gemma3/README.md, "No Docker".
Ocupa ~8 GiB da GPU: descarregue o Ollama antes (keep_alive 0) e pare o Speaches (skill gpu-compartilhada)."""
import json, os, sys, time

import numpy as np
import torch

AQUI = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, AQUI)
from intencao_formato import INTENCOES, SISTEMA, usuario  # noqa: E402
from transformers import AutoModelForCausalLM, AutoTokenizer  # noqa: E402

MOD = os.environ.get("GEMMA3_PESOS", "D:/Projetos/transcritor-dados/modelos/gemma-3-12b-it")  # no contêiner: /pesos/gemma-3-12b-it
a = sys.argv[1:]
LORA = a[a.index("--lora") + 1] if "--lora" in a else None
pos = [x for k, x in enumerate(a) if not x.startswith("--") and (k == 0 or a[k - 1] != "--lora")]
SAIDA, ROTEIROS = pos[0], pos[1:]

tok = AutoTokenizer.from_pretrained(MOD)
DIGITOS = [tok.encode(str(n), add_special_tokens=False)[0] for n in range(1, 7)]
modelo = AutoModelForCausalLM.from_pretrained(MOD + "-nf4", device_map={"": 0}, attn_implementation="sdpa")
if LORA:
    from peft import PeftModel
    modelo = PeftModel.from_pretrained(modelo, LORA)
modelo.eval()

itens = []
for r in ROTEIROS:
    pasta = json.load(open(r, encoding="utf-8"))["saida"]
    if not os.path.isdir(pasta):  # no contêiner o caminho do Windows não existe: os itens ficam ao lado do roteiro
        pasta = os.path.dirname(os.path.abspath(r))
    itens += json.load(open(os.path.join(pasta, "itens.json"), encoding="utf-8"))
saida, tempos = {}, []
with torch.no_grad():
    for k, it in enumerate(itens):
        msgs = [{"role": "system", "content": SISTEMA}, {"role": "user", "content": usuario(it)}]
        ids = tok.apply_chat_template(msgs, add_generation_prompt=True, return_tensors="pt", return_dict=True)["input_ids"].to("cuda")
        t0 = time.time()
        lg = modelo(input_ids=ids, token_type_ids=torch.zeros_like(ids), logits_to_keep=1).logits[0, -1, DIGITOS].float()
        tempos.append(time.time() - t0)
        p = torch.softmax(lg, -1).cpu().numpy(); m = int(np.argmax(p))
        saida[it["id"]] = {"intencao": {"principal": INTENCOES[m], "secundarias": [],
                                        "confianca": "alta" if p[m] >= 0.8 else "media" if p[m] >= 0.55 else "baixa"},
                           "probs": {n: round(float(x), 3) for n, x in zip(INTENCOES, p)}}
        print(k + 1, "/", len(itens), it["id"], INTENCOES[m], flush=True)
saida["_modelo"] = {"nome": "gemma3 12B completo (nf4)" + (f" + LoRA {LORA}" if LORA else " sem LoRA"), "audio": False,
                    "s_por_pedido_mediana": round(float(np.median(tempos)), 2),
                    "vram_pico_gib": round(torch.cuda.max_memory_allocated() / 2**30, 2)}
json.dump(saida, open(SAIDA, "w", encoding="utf-8"), ensure_ascii=False, indent=1)
print(saida["_modelo"])
