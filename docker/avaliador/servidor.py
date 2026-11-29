"""Avaliador da dublagem (Qwen2.5-Omni, ouve áudio) para a Transcritor lib.

API (porta 8005):
  GET  /health      -> 200 "ok"
  POST /ouvir       -> corpo JSON:
                         texto      (obrigatório) pedido em texto, depois dos áudios
                         audios     lista de WAVs em base64 (a lib manda 2: o trecho original e o dublado); qualquer taxa,
                                    convertidos para 16 kHz mono
                         sistema    mensagem de sistema (opcional)
                         modelo     repositório no Hugging Face (padrão: variável AVALIADOR_MODELO)
                         max_tokens tamanho máximo da resposta (padrão 400)
                         amostrar   false (padrão) = resposta determinística; true = amostragem (nova tentativa)
                         semente    semente da amostragem (padrão 0)
                         esquema    esquema JSON esperado (só informativo: o transformers não força o formato; a lib lê a
                                    resposta de forma tolerante)
                       Resposta JSON: {"resposta": "<texto do modelo>", "segundos": ..., "vram_mib": ...}
  POST /descarregar -> tira o modelo da GPU.

O thinker quantizado é gravado no volume na primeira vez (pasta AVALIADOR_QUANTIZADOS) e lido de lá depois.
O modelo é carregado no primeiro pedido e fica na GPU até /descarregar. Só a parte que entende áudio e texto (o
"thinker") é carregada, com o modelo de linguagem em 4 bits (nf4) e o codificador de áudio em bf16: a parte que fala
(talker) não serve para avaliar. Um pedido por vez.
"""

import base64
import gc
import io
import json
import os
import threading
import time
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer

import numpy as np
import soundfile
import torch

MODELO = os.environ.get("AVALIADOR_MODELO", "Qwen/Qwen2.5-Omni-7B")
PORTA = int(os.environ.get("AVALIADOR_PORTA", "8005"))
QUATRO_BITS = os.environ.get("AVALIADOR_4BITS", "1") != "0"
TAXA = 16000

# Pasta do thinker já quantizado (no volume do cache do Hugging Face): quantizar ao carregar passa os pesos pela GPU em
# bf16 e o pico chega a ~15 GB (transborda para a memória comum no Windows; com o limite de 11 GB, falta memória). O
# 1º carregamento quantiza e grava aqui; os seguintes leem os 4 bits direto (pico = o que fica, ~7,8 GB, em ~17 s).
QUANTIZADOS = os.environ.get("AVALIADOR_QUANTIZADOS", "/root/.cache/huggingface/avaliador")
LIMITE_GPU = 11 / 12  # fração da GPU de 12 GB (o resto fica para a área de trabalho e os outros serviços)

_trava = threading.Lock()
_carregado: dict = {}


def _carregar(nome: str):
    if _carregado.get("nome") == nome:
        return _carregado["modelo"], _carregado["processador"]
    _descarregar()
    from transformers import BitsAndBytesConfig, Qwen2_5OmniProcessor

    processador = Qwen2_5OmniProcessor.from_pretrained(nome)
    args = {"torch_dtype": torch.bfloat16, "device_map": "cuda:0" if torch.cuda.is_available() else "cpu",
            "attn_implementation": "sdpa"}
    if QUATRO_BITS and torch.cuda.is_available():
        # O codificador de áudio e a saída ficam em bf16: quantizar o ouvido piora o que ele ouve, e é pequeno (~0,6 bi).
        args["quantization_config"] = BitsAndBytesConfig(
            load_in_4bit=True, bnb_4bit_quant_type="nf4", bnb_4bit_compute_dtype=torch.bfloat16, bnb_4bit_use_double_quant=True,
            llm_int8_skip_modules=["audio_tower", "visual", "lm_head"])
    pronto = os.path.join(QUANTIZADOS, nome.replace("/", "--") + "-thinker-nf4")
    try:
        from transformers import Qwen2_5OmniThinkerForConditionalGeneration

        if "quantization_config" in args and os.path.isfile(os.path.join(pronto, "config.json")):
            torch.cuda.set_per_process_memory_fraction(LIMITE_GPU)
            args.pop("quantization_config")
            modelo = Qwen2_5OmniThinkerForConditionalGeneration.from_pretrained(pronto, **args)
            print(f"thinker em 4 bits lido de {pronto}", flush=True)
        else:
            modelo = Qwen2_5OmniThinkerForConditionalGeneration.from_pretrained(nome, **args)
            if "quantization_config" in args:
                print(f"thinker quantizado; gravando em {pronto} para os próximos carregamentos", flush=True)
                modelo.save_pretrained(pronto)
    except Exception as erro:  # noqa: BLE001 - versão do transformers que não carrega o thinker sozinho
        print(f"thinker sozinho não carregou ({type(erro).__name__}: {erro}); carregando o modelo inteiro sem a fala",
              flush=True)
        from transformers import Qwen2_5OmniForConditionalGeneration

        inteiro = Qwen2_5OmniForConditionalGeneration.from_pretrained(nome, **args)
        inteiro.disable_talker()
        modelo = inteiro.thinker
    modelo.eval()
    gc.collect()
    if torch.cuda.is_available():
        torch.cuda.empty_cache()  # devolve o que sobrou da quantização
        torch.cuda.set_per_process_memory_fraction(LIMITE_GPU)
    _carregado.update(nome=nome, modelo=modelo, processador=processador)
    return modelo, processador


def _descarregar():
    _carregado.clear()
    gc.collect()
    if torch.cuda.is_available():
        torch.cuda.empty_cache()


def _audio(b64: str) -> np.ndarray:
    dados, taxa = soundfile.read(io.BytesIO(base64.b64decode(b64)), dtype="float32", always_2d=True)
    mono = dados.mean(axis=1)
    if taxa != TAXA:
        import torchaudio

        mono = torchaudio.functional.resample(torch.from_numpy(mono), taxa, TAXA).numpy()
    return mono


def ouvir(pedido: dict) -> dict:
    texto = (pedido.get("texto") or "").strip()
    if not texto:
        raise ValueError("texto vazio")
    audios = [_audio(a) for a in pedido.get("audios") or []]
    conteudo = []
    for i, _ in enumerate(audios, start=1):
        conteudo.append({"type": "text", "text": f"Audio {i}:"})
        conteudo.append({"type": "audio", "audio": f"audio{i}.wav"})
    conteudo.append({"type": "text", "text": texto})
    conversa = []
    if pedido.get("sistema"):
        conversa.append({"role": "system", "content": [{"type": "text", "text": pedido["sistema"]}]})
    conversa.append({"role": "user", "content": conteudo})

    with _trava, torch.no_grad():
        modelo, processador = _carregar(pedido.get("modelo") or MODELO)
        prompt = processador.apply_chat_template(conversa, add_generation_prompt=True, tokenize=False)
        try:
            entradas = processador(text=prompt, audio=audios or None, return_tensors="pt", padding=True)
        except TypeError:
            entradas = processador(text=prompt, audios=audios or None, return_tensors="pt", padding=True)
        entradas = entradas.to(modelo.device)
        for chave, valor in list(entradas.items()):
            if torch.is_tensor(valor) and valor.is_floating_point():
                entradas[chave] = valor.to(torch.bfloat16)
        amostrar = bool(pedido.get("amostrar"))
        torch.manual_seed(int(pedido.get("semente") or 0))
        if torch.cuda.is_available():
            torch.cuda.reset_peak_memory_stats()
        t0 = time.perf_counter()
        # O thinker sozinho vem sem generation_config (vazio no repositório): sem o fim de turno como parada, gerava até
        # max_tokens inventando novos turnos ("Human: ...") e levava ~40 s por fala.
        tokenizador = processador.tokenizer
        fins = [i for i in {tokenizador.convert_tokens_to_ids("<|im_end|>"), tokenizador.eos_token_id}
                if isinstance(i, int) and i >= 0]
        geracao = {"max_new_tokens": int(pedido.get("max_tokens") or 400), "do_sample": amostrar,
                   "eos_token_id": fins, "pad_token_id": tokenizador.pad_token_id or fins[0]}
        if amostrar:
            geracao.update(temperature=0.7, top_p=0.9)
        saida = modelo.generate(**entradas, **geracao)
        if isinstance(saida, tuple):
            saida = saida[0]
        sequencias = saida.sequences if hasattr(saida, "sequences") else saida
        novos = sequencias[:, entradas["input_ids"].shape[1]:]
        resposta = processador.batch_decode(novos, skip_special_tokens=True)[0]
        segundos = time.perf_counter() - t0
        pico = torch.cuda.max_memory_allocated() / 2**20 if torch.cuda.is_available() else 0
    return {"resposta": resposta, "segundos": round(segundos, 3), "vram_mib": round(pico)}


class Tratador(BaseHTTPRequestHandler):
    protocol_version = "HTTP/1.1"

    def _responder(self, codigo: int, corpo: bytes, tipo: str = "text/plain; charset=utf-8"):
        self.send_response(codigo)
        self.send_header("Content-Type", tipo)
        self.send_header("Content-Length", str(len(corpo)))
        self.end_headers()
        self.wfile.write(corpo)

    def do_GET(self):
        if self.path == "/health":
            self._responder(200, b"ok")
        else:
            self._responder(404, b"nao encontrado")

    def do_POST(self):
        tamanho = int(self.headers.get("Content-Length", "0"))
        corpo = self.rfile.read(tamanho) if tamanho > 0 else b""
        try:
            if self.path == "/ouvir":
                self._responder(200, json.dumps(ouvir(json.loads(corpo)), ensure_ascii=False).encode("utf-8"),
                                "application/json; charset=utf-8")
            elif self.path == "/descarregar":
                with _trava:
                    _descarregar()
                self._responder(200, b"ok")
            else:
                self._responder(404, b"nao encontrado")
        except Exception as erro:  # noqa: BLE001 - devolve o motivo à lib
            self._responder(500, f"{type(erro).__name__}: {erro}".encode("utf-8"))

    def log_message(self, formato, *args):
        print(f"{self.address_string()} {formato % args}", flush=True)


if __name__ == "__main__":
    print(f"Avaliador ({MODELO}, 4 bits: {QUATRO_BITS}) na porta {PORTA}", flush=True)
    ThreadingHTTPServer(("0.0.0.0", PORTA), Tratador).serve_forever()
