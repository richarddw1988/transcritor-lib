"""Gera as vozes de teste de um braço {"moss": true} com o MOSS-TTS-Local-Transformer-v1.5 (Apache 2.0; pausas escritas no
texto, "[pause 0.4s]"; duração total por tokens, 12,5 por segundo). Só gera: quem julga é o gerar_com_juiz.py, que lê
estes arquivos no lugar do dublador (as duas etapas sempre juntas, como em cadeia_*.sh).

Roda no ambiente do MOSS (dados/moss-tts/.venv: PyTorch 2.9.1, Transformers 5; nunca no do dublador):
  dados/moss-tts/.venv/Scripts/python moss_gerar.py roteiro.json braço

Do roteiro: "saida", "sementes", "falas" ("texto_moss" = texto com as pausas, senão "texto"; "janela"; "ref") e o braço:
  {"moss": true, "tokens": true (duração total = janela), "ref_lib": true (usa <saida>/ref_lib/<ref>.wav), "idioma": "Portuguese",
   "textos": {fala: texto deste braço (ex.: palavras de ênfase em MAIÚSCULAS)}, "instrucao"/"instrucoes": {fala: instrução}}
Grava <saida>/<braço>/bruto/<fala>_s<semente>.wav (mono, 24 kHz) e bruto/info.json (tempo e pico de VRAM).
Modelo (9,1 GB) e codec (4,2 GB em bf16) não cabem juntos nos 12 GB: codifica as referências, troca para o modelo, gera
tudo, troca de volta para o codec e decodifica. Pesos em MOSS_MODELOS (padrão D:/Projetos/transcritor-dados/modelos/moss-tts).
"""
import json
import os
import sys
import time

import soundfile
import torch
import torchaudio
from transformers import AutoModel, AutoProcessor

MODELOS = os.environ.get("MOSS_MODELOS", "D:/Projetos/transcritor-dados/modelos/moss-tts")
TAXA = 24000

r = json.load(open(sys.argv[1], encoding="utf-8"))
nome_b = sys.argv[2]
b = r["bracos"][nome_b]
pasta = os.path.join(r["saida"], nome_b, "bruto")
os.makedirs(pasta, exist_ok=True)
falas = {k: v for k, v in r["falas"].items() if len(sys.argv) < 4 or k in sys.argv[3:]}
sementes = r.get("sementes", 8)
torch.backends.cuda.enable_cudnn_sdp(False)
inicio = time.time()

proc = AutoProcessor.from_pretrained(f"{MODELOS}/MOSS-TTS-Local-Transformer-v1.5", trust_remote_code=True,
                                     codec_path=f"{MODELOS}/MOSS-Audio-Tokenizer-v2", codec_weight_dtype="bf16")
proc.audio_tokenizer = proc.audio_tokenizer.to("cuda")


def arquivo_ref(k):
    if b.get("ref_lib"):
        return os.path.join(r["saida"], "ref_lib", f"{k}.wav")
    return r["referencias"][k]["arquivo"]


refs = sorted({f["ref"] for f in falas.values()})
codigos = {}
for k in refs:  # pelo soundfile: o torchaudio.load do 2.9 pede o torchcodec com as DLLs do FFmpeg
    x, sr = soundfile.read(arquivo_ref(k), dtype="float32", always_2d=True)
    codigos[k] = proc.encode_audios_from_wav([torch.from_numpy(x.T.copy())], sr)[0]
proc.audio_tokenizer = proc.audio_tokenizer.to("cpu")
torch.cuda.empty_cache()
torch.cuda.reset_peak_memory_stats()

modelo = AutoModel.from_pretrained(f"{MODELOS}/MOSS-TTS-Local-Transformer-v1.5", trust_remote_code=True,
                                   attn_implementation="sdpa", torch_dtype=torch.bfloat16).to("cuda").eval()
pico_modelo = torch.cuda.max_memory_allocated() / 2**20
saidas = []
with torch.no_grad():
    for nome, fala in falas.items():
        janela = fala["janela"][1] - fala["janela"][0]
        tokens = int(round(janela * 12.5)) if b.get("tokens") else None
        texto = b.get("textos", {}).get(nome) or fala.get("texto_moss") or fala["texto"]
        instrucao = b.get("instrucoes", {}).get(nome) or b.get("instrucao")
        msg = proc.build_user_message(text=texto, reference=[codigos[fala["ref"]]], tokens=tokens, instruction=instrucao,
                                      language=b.get("idioma", "Portuguese"))
        lote = proc([[msg]], mode="generation")
        for sem in range(sementes):
            torch.manual_seed(sem)
            t0 = time.time()
            out = modelo.generate(input_ids=lote["input_ids"].to("cuda"), attention_mask=lote["attention_mask"].to("cuda"),
                                  max_new_tokens=int(janela * 12.5 * 2) + 60, do_sample=True, audio_temperature=1.7,
                                  audio_top_p=0.8, audio_top_k=25, audio_repetition_penalty=1.0)
            saidas.append((nome, sem, [(s, g.cpu()) for s, g in out]))
            print(nome, sem, f"{time.time() - t0:.1f} s", flush=True)
pico_modelo = max(pico_modelo, torch.cuda.max_memory_allocated() / 2**20)
del modelo
torch.cuda.empty_cache()

proc.audio_tokenizer = proc.audio_tokenizer.to("cuda")
taxa_codec = proc.model_config.sampling_rate
for nome, sem, out in saidas:
    msg = proc.decode(out)[0]
    if msg is None or not msg.audio_codes_list:
        print(nome, sem, "sem áudio", flush=True)
        continue
    x = msg.audio_codes_list[0].float().cpu()
    x = x.mean(0, keepdim=True) if x.dim() == 2 else x.unsqueeze(0)
    x = torchaudio.functional.resample(x, taxa_codec, TAXA)
    soundfile.write(os.path.join(pasta, f"{nome}_s{sem}.wav"), x.clamp(-1, 1)[0].numpy(), TAXA, subtype="PCM_16")
json.dump({"segundos": round(time.time() - inicio, 1), "vram_mib_modelo": round(pico_modelo),
           "vram_mib_total": round(torch.cuda.max_memory_allocated() / 2**20)},
          open(os.path.join(pasta, "info.json"), "w", encoding="utf-8"))
print("fim moss", pasta, flush=True)
