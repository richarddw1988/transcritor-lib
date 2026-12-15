"""Voz da dublagem (OmniVoice) para a Transcritor lib.

API (porta 8003):
  GET  /health      -> 200 "ok"
  POST /falar       -> corpo JSON:
                         texto       (obrigatório) frase a falar
                         idioma      "pt" ou "en" (padrão "pt")
                         referencia  WAV em base64 com 3-10 s da voz a clonar (opcional; sem ela, voz automática)
                         texto_referencia  o que se diz na referência (evita o Whisper interno do OmniVoice)
                         duracao     segundos que a fala deve durar (opcional; tem precedência sobre velocidade)
                         velocidade  >1 mais rápido (opcional)
                         passos      passos de difusão (padrão 32; 16 é mais rápido)
                         modelo      repositório no Hugging Face (padrão: variável DUBLADOR_MODELO)
                         instrucao   atributos da voz ("male, portuguese accent"); sem referência, cria a voz por eles.
                                     Aceita também a emoção da fala, como no treino do adaptador de emoção
                                     (scripts/treino/emocao): "portuguese accent, angry, shouting" (emoções: neutral,
                                     happy, sad, angry, scared, surprised; entrega: shouting, whisper)
                         lora        liga (true) ou desliga (false) o adaptador de emoção neste pedido; sem o campo,
                                     segue DUBLADOR_LORA_MODO
                         curva       só com adaptador treinado com curvas (v12): {"st": [...], "db": [...]}, tom (st acima
                                     do normal da voz; null sem voz) e volume (dB em relação à média; null em silêncio)
                                     do ator por quadro de 40 ms; é esticada para a duração da fala (curva.py)
                                     v13: também "prog" (fração das letras já faladas, 0 a 1) e "pausa" (1 =
                                     silêncio no meio) por quadro, do ator em inglês: o ritmo por palavra e as pausas
                                     v14: também "incl", "hnr" e "trem" (qualidade da voz do ator relativa ao normal
                                     dele, scripts/treino/emocao/qualidade.py)
                         guia        força do CFG (padrão 2,0); só para medir
                         semente    semente aleatória (padrão 0): o mesmo pedido gera sempre o mesmo áudio
                       Resposta: WAV PCM 16 bits, 24 kHz, mono.
  POST /impressao   -> corpo: WAV com a fala de uma pessoa (qualquer taxa). Resposta JSON:
                         vetor  impressão da voz (ECAPA, 192 números, normalizada): falas da mesma pessoa ficam perto
                         f0     tom mediano em Hz (pYIN, 60-500 Hz) ou null sem trecho vozeado
                         genero probabilidades {"mulher", "homem", "crianca"} (audeering wav2vec2 age-gender, 24 camadas)
                         homem_calibrado  P(homem) calibrada nas marcas do usuário (genero/calibracao.json); some sem o arquivo
                         idade  idade estimada em anos
                         faixa_tom  semitons entre os percentis 10 e 90 do tom (a melodia) ou null com menos de 5 quadros
  POST /timbre      -> corpo JSON: voz (WAV em base64), referencia (WAV em base64, 3-10 s da voz cujo timbre se quer),
                       tau (padrão 0,3; menor muda menos). Troca o timbre da voz pelo da referência com o conversor do
                       OpenVoice V2 (MIT), mantendo o que se diz e o sotaque. Resposta: WAV PCM 16 bits, 24 kHz, mono.
                       Precisa de DUBLADOR_OPENVOICE (abaixo); sem ele, 501.
  POST /acustica    -> corpo: WAV da MISTURA original de uma fala (canal central do filme; qualquer taxa; usa até 4,3 s).
                       Resposta JSON: corte_baixo e corte_alto (Hz) estimados do aparelho por onde a voz passa (40 e
                       12000 = sem corte) e aparelho (0 a 1: passa de 0,5 quando o corte baixo fica acima de 150 Hz ou o
                       alto abaixo de 9 kHz; escore pela margem em oitavas, não é probabilidade calibrada). Estimador de
                       acústica v1 (scripts/treino/acustica, 4,9 MB, em CPU, ~9 ms por fala); sem acustica/modelo.pt, 501.
  POST /descarregar -> tira os modelos da GPU.

Os modelos são carregados no primeiro pedido e ficam na GPU até /descarregar. Uma geração por vez.

Adaptador de emoção (LoRA, opcional): DUBLADOR_LORA = pasta com lora.json e lora.safetensors (de
scripts/treino/emocao/treinar.py). Vale só para o modelo com que foi treinado. DUBLADOR_LORA_MODO: "emocao" (padrão:
liga só quando a instrução traz uma emoção ou entrega, ou o texto é a risada "[laughter]" que a lib gera no lugar da do
ator, ou o pedido traz marcas de prosódia ou "curva"), "sempre" (liga em todo pedido com referência) ou "nunca".

Conversor de timbre (opcional): DUBLADOR_OPENVOICE = pasta com o código do OpenVoice (subpasta src, com o pacote
openvoice) e o conversor V2 (subpasta ckpt, com config.json e checkpoint.pth), copiada para o volume; não é baixado aqui.
Pico medido na bancada: 475 MiB de VRAM.
"""

import base64
import gc
import io
import json
import os
import random
import re
import tempfile
import threading
import time
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer

import numpy as np
import soundfile
import torch

MODELO = os.environ.get("DUBLADOR_MODELO", "k2-fsa/OmniVoice")
PORTA = int(os.environ.get("DUBLADOR_PORTA", "8003"))
TAXA = 24000
MINIMO = 0.1  # segundos: áudio menor que isso não é fala
POR_LETRA = 0.03  # segundos por letra ou número do texto: menos que isso também não é (a fala normal fica perto de 0,07)

LORA = os.environ.get("DUBLADOR_LORA", "")
LORA_MODO = os.environ.get("DUBLADOR_LORA_MODO", "emocao")
EMOCOES = {"neutral", "happy", "sad", "angry", "scared", "surprised"}
# Marcas de tom e ênfase por palavra do adaptador v11 (scripts/treino/emocao/prosodia.py): "preço^+2", "*quarto*".
MARCAS_PROSODIA = re.compile(r"\^[+-]\d|\*[^*\s]+\*")
ENTREGAS = {"shouting", "whisper"}  # "whisper" também é da biblioteca, mas a ordem fica a do treino

_trava = threading.Lock()
_modelos: dict = {}
_lora_info: dict = {}


def _itens(instrucao: str) -> list[str]:
    return [i for i in re.split(r"\s*[,，]\s*", instrucao.strip()) if i]


def _com_emocao(instrucao: str | None) -> bool:
    return bool(instrucao) and any(i.lower() in (EMOCOES - {"neutral"}) | ENTREGAS
                                   for i in _itens(instrucao))


def _permitir_emocao() -> None:
    """A biblioteca recusa instrução fora da lista dela; a emoção do adaptador passa como foi treinada (mesma ordem e
    grafia), e o resto continua conferido por ela."""
    import omnivoice.models.omnivoice as m

    if getattr(m._resolve_instruct, "_dublador", False):
        return
    original = m._resolve_instruct

    def resolver(instruct, use_zh=False):
        if not instruct:
            return original(instruct, use_zh)
        itens = _itens(instruct)
        extras = [i for i in itens if i.lower() in EMOCOES | ENTREGAS]
        if not extras:
            return original(instruct, use_zh)
        resto = [i for i in itens if i not in extras]
        if resto:
            original(", ".join(resto), use_zh)  # só confere (erro de grafia continua dando erro)
        return ", ".join(i.lower() for i in itens if i.lower() != "neutral")

    resolver._dublador = True
    m._resolve_instruct = resolver


def _pasta_modelo(nome: str) -> str:
    """Pasta local do modelo. Fine-tune sem o tokenizador de áudio (ex.: edwixx/omnivoice-brpt-v15) usa o do modelo
    base: sem isso o OmniVoice baixaria outro repositório (eustlb/higgs-audio-v2-tokenizer)."""
    from huggingface_hub import snapshot_download

    pasta = snapshot_download(nome)
    if os.path.isdir(os.path.join(pasta, "audio_tokenizer")):
        return pasta
    base = snapshot_download("k2-fsa/OmniVoice")
    juntos = os.path.join(tempfile.gettempdir(), "modelos", nome.replace("/", "--"))
    os.makedirs(juntos, exist_ok=True)
    for item in os.listdir(pasta):
        destino = os.path.join(juntos, item)
        if not os.path.lexists(destino):
            os.symlink(os.path.join(pasta, item), destino)
    destino = os.path.join(juntos, "audio_tokenizer")
    if not os.path.lexists(destino):
        os.symlink(os.path.join(base, "audio_tokenizer"), destino)
    return juntos


def _carregar(nome: str):
    if nome not in _modelos:
        from omnivoice import OmniVoice

        dispositivo = "cuda:0" if torch.cuda.is_available() else "cpu"
        tipo = torch.float16 if torch.cuda.is_available() else torch.float32
        modelo = OmniVoice.from_pretrained(_pasta_modelo(nome), device_map=dispositivo, dtype=tipo)
        if LORA and os.path.isfile(os.path.join(LORA, "lora.json")):
            import lora

            with open(os.path.join(LORA, "lora.json"), encoding="utf-8") as arq:
                treinado = json.load(arq).get("modelo")
            if treinado == nome:
                _lora_info[nome] = lora.carregar(modelo, LORA)
                print(f"Adaptador de emoção {LORA} ({_lora_info[nome].get('passos')} passos), modo {LORA_MODO}",
                      flush=True)
        _permitir_emocao()
        _modelos[nome] = modelo
    return _modelos[nome]


_ecapa = None


def _carregar_ecapa():
    global _ecapa
    if _ecapa is None:
        from speechbrain.inference.speaker import EncoderClassifier

        _ecapa = EncoderClassifier.from_hparams(
            source="speechbrain/spkrec-ecapa-voxceleb",
            savedir=os.path.join(os.path.expanduser("~"), ".cache", "huggingface", "ecapa"),
            run_opts={"device": "cuda:0" if torch.cuda.is_available() else "cpu"},
        )
    return _ecapa


IDADE_GENERO = "audeering/wav2vec2-large-robust-24-ft-age-gender"
_idade = None


def _carregar_idade():
    """Modelo de idade e gênero da audeering (CC-BY-NC-SA 4.0; ~1,3 GB, ~1,7 GB de VRAM no pico). Só o safetensors."""
    global _idade
    if _idade is None:
        import torch.nn as nn
        from huggingface_hub import snapshot_download
        from transformers import Wav2Vec2Processor
        from transformers.models.wav2vec2.modeling_wav2vec2 import Wav2Vec2Model, Wav2Vec2PreTrainedModel

        class Cabeca(nn.Module):
            def __init__(self, config, saidas):
                super().__init__()
                self.dense = nn.Linear(config.hidden_size, config.hidden_size)
                self.dropout = nn.Dropout(config.final_dropout)
                self.out_proj = nn.Linear(config.hidden_size, saidas)

            def forward(self, x):
                return self.out_proj(self.dropout(torch.tanh(self.dense(self.dropout(x)))))

        class IdadeGenero(Wav2Vec2PreTrainedModel):
            def __init__(self, config):
                super().__init__(config)
                self.config = config
                self.wav2vec2 = Wav2Vec2Model(config)
                self.age = Cabeca(config, 1)
                self.gender = Cabeca(config, 3)
                self.post_init()

            def forward(self, entrada):
                h = self.wav2vec2(entrada)[0].mean(dim=1)
                return self.age(h), torch.softmax(self.gender(h), dim=1), h

        pasta = snapshot_download(IDADE_GENERO, allow_patterns=["*.json", "*.safetensors", "*.txt"])
        dispositivo = "cuda:0" if torch.cuda.is_available() else "cpu"
        _idade = (Wav2Vec2Processor.from_pretrained(pasta), IdadeGenero.from_pretrained(pasta).to(dispositivo).eval(), dispositivo)
    return _idade


GENERO_CALIBRADO = os.path.join(os.path.dirname(os.path.abspath(__file__)), "genero", "calibracao.json")
_calibracao = None


def _homem_calibrado(h) -> float | None:
    """P(homem) da calibração (scripts/treino/genero/exportar.py: regressão logística no embedding médio de 1024 do
    modelo da audeering, treinada nas marcas do usuário; 92 → 93,4% nos títulos de fora, Malcolm E01 91 → 95,5%).
    Nulo sem o arquivo (imagem antiga)."""
    global _calibracao
    if _calibracao is None:
        if not os.path.exists(GENERO_CALIBRADO):
            return None
        with open(GENERO_CALIBRADO, encoding="utf-8") as arq:
            c = json.load(arq)
        _calibracao = tuple(np.asarray(c[k], dtype=np.float64) for k in ("media", "escala", "coef")) + (float(c["intercepto"]),)
    media, escala, coef, b = _calibracao
    z = float(((np.asarray(h, dtype=np.float64) - media) / escala) @ coef + b)
    return 1.0 / (1.0 + np.exp(-z))


def impressao(wav_bytes: bytes) -> dict:
    import librosa

    dados, taxa = soundfile.read(io.BytesIO(wav_bytes), dtype="float32", always_2d=True)
    mono = dados.mean(axis=1)
    if taxa != 16000:
        mono = librosa.resample(mono, orig_sr=taxa, target_sr=16000)
    with _trava, torch.no_grad():
        modelo = _carregar_ecapa()
        vetor = modelo.encode_batch(torch.from_numpy(mono)[None]).squeeze().cpu().numpy()
        processador, idade_genero, dispositivo = _carregar_idade()
        entrada = processador(mono, sampling_rate=16000)["input_values"][0]
        idade, genero, oculto = idade_genero(torch.from_numpy(np.asarray(entrada, dtype=np.float32)).to(dispositivo)[None])
        genero = genero[0].cpu().numpy()
        homem_calibrado = _homem_calibrado(oculto[0].float().cpu().numpy())
    vetor = vetor / (np.linalg.norm(vetor) + 1e-9)
    f0, vozeado, _ = librosa.pyin(mono, fmin=60, fmax=500, sr=16000, frame_length=1024)
    f0 = f0[vozeado & ~np.isnan(f0)] if f0 is not None else np.array([])
    return {
        "vetor": [round(float(x), 5) for x in vetor],
        "f0": round(float(np.median(f0)), 1) if len(f0) else None,
        "genero": {"mulher": round(float(genero[0]), 4), "homem": round(float(genero[1]), 4), "crianca": round(float(genero[2]), 4)},
        "idade": round(float(idade[0, 0]) * 100, 1),
        # P(homem) calibrada nas marcas do usuário (sem o arquivo da calibração, fica de fora); a lib usa com
        # OpcoesDublagem.GeneroCalibrado.
        **({"homem_calibrado": round(homem_calibrado, 4)} if homem_calibrado is not None else {}),
        # Melodia da fala: semitons entre os percentis 10 e 90 do tom (com 5 quadros vozeados ou mais).
        "faixa_tom": round(float(12 * np.log2(np.percentile(f0, 90) / np.percentile(f0, 10))), 2) if len(f0) >= 5 else None,
    }


ACUSTICA = os.path.join(os.path.dirname(os.path.abspath(__file__)), "acustica")
CORTE_BAIXO_APARELHO, CORTE_ALTO_APARELHO = 150.0, 9000.0
_acustica = None


def _carregar_acustica():
    """Estimador de acústica (CNN de 1,25 mi de parâmetros), sempre em CPU: não disputa a GPU com o OmniVoice."""
    global _acustica
    if _acustica is None:
        pesos = os.path.join(ACUSTICA, "modelo.pt")
        if not os.path.isfile(pesos):
            raise NaoInstalado("estimador de acústica não instalado (acustica/modelo.pt)")
        import sys

        if ACUSTICA not in sys.path:
            sys.path.insert(0, ACUSTICA)
        from modelo import Estimador

        m = Estimador().eval()
        m.load_state_dict(torch.load(pesos, map_location="cpu", weights_only=True))
        _acustica = m
    return _acustica


def acustica(wav_bytes: bytes) -> dict:
    import librosa

    m = _carregar_acustica()
    from modelo import desnormalizar as desn  # o caminho de acustica/ entra no sys.path ao carregar o modelo

    dados, taxa = soundfile.read(io.BytesIO(wav_bytes), dtype="float32", always_2d=True)
    mono = dados.mean(axis=1)
    if taxa != 24000:
        mono = librosa.resample(mono, orig_sr=taxa, target_sr=24000)
    mono = mono[: int(4.3 * 24000)]
    with torch.no_grad():
        p = desn(m(torch.from_numpy(np.ascontiguousarray(mono))[None]))[0].numpy()
    baixo, alto = float(p[5]), float(p[6])
    margem = max(np.log2(baixo / CORTE_BAIXO_APARELHO), np.log2(CORTE_ALTO_APARELHO / alto))
    return {"corte_baixo": round(baixo, 1), "corte_alto": round(alto, 1),
            "aparelho": round(float(1 / (1 + np.exp(-margem / 0.15))), 3)}


OPENVOICE = os.environ.get("DUBLADOR_OPENVOICE", "")
_conversor = None


class NaoInstalado(Exception):
    """Recurso opcional ausente no serviço (responde 501)."""


def _carregar_conversor():
    """Conversor de timbre do OpenVoice V2, sem a marca d'água (o __init__ do ToneColorConverter atual não aceita
    desligá-la: monta a classe base e deixa watermark_model = None, que o add_watermark devolve sem marcar)."""
    global _conversor
    if _conversor is None:
        if not OPENVOICE or not os.path.isfile(os.path.join(OPENVOICE, "ckpt", "checkpoint.pth")):
            raise NaoInstalado("conversor de timbre não instalado (DUBLADOR_OPENVOICE com src/ e ckpt/)")
        import sys

        codigo = os.path.join(OPENVOICE, "src")
        if codigo not in sys.path:
            sys.path.insert(0, codigo)
        # O api.py importa openvoice.text, que só o TTS base usa e puxa inflect, eng_to_ipa, pypinyin, jieba e cn2an (fora
        # da imagem): um módulo vazio no lugar, como na bancada.
        import types

        texto = types.ModuleType("openvoice.text")
        texto.text_to_sequence = None
        sys.modules.setdefault("openvoice.text", texto)
        from openvoice import api

        dispositivo = "cuda:0" if torch.cuda.is_available() else "cpu"
        conversor = api.ToneColorConverter.__new__(api.ToneColorConverter)
        api.OpenVoiceBaseClass.__init__(conversor, os.path.join(OPENVOICE, "ckpt", "config.json"), device=dispositivo)
        conversor.watermark_model = None
        conversor.version = getattr(conversor.hps, "_version_", "v1")
        # Só os tensores (weights_only): o load_ckpt do OpenVoice lê o arquivo sem essa trava.
        pesos = torch.load(os.path.join(OPENVOICE, "ckpt", "checkpoint.pth"), map_location=dispositivo, weights_only=True)
        conversor.model.load_state_dict(pesos["model"], strict=False)
        _conversor = conversor
    return _conversor


def timbre(pedido: dict) -> bytes:
    import librosa

    tau = float(pedido.get("tau") or 0.3)
    with tempfile.TemporaryDirectory() as pasta, _trava, torch.no_grad():
        voz = os.path.join(pasta, "voz.wav")
        referencia = os.path.join(pasta, "referencia.wav")
        with open(voz, "wb") as f:
            f.write(base64.b64decode(pedido["voz"]))
        with open(referencia, "wb") as f:
            f.write(base64.b64decode(pedido["referencia"]))
        conversor = _carregar_conversor()
        origem = conversor.extract_se([voz])
        alvo = conversor.extract_se([referencia])
        audio = conversor.convert(audio_src_path=voz, src_se=origem, tgt_se=alvo, output_path=None, tau=tau)
        taxa = conversor.hps.data.sampling_rate
    audio = np.asarray(audio, dtype=np.float32)
    if taxa != 24000:
        audio = librosa.resample(audio, orig_sr=taxa, target_sr=24000)
    saida = io.BytesIO()
    soundfile.write(saida, audio, 24000, subtype="PCM_16", format="WAV")
    return saida.getvalue()


def _descarregar():
    global _ecapa, _idade, _conversor
    _ecapa = None
    _idade = None
    _conversor = None
    _modelos.clear()
    gc.collect()
    if torch.cuda.is_available():
        torch.cuda.empty_cache()


def falar(pedido: dict) -> tuple[bytes, dict]:
    texto = (pedido.get("texto") or "").strip()
    if not texto:
        raise ValueError("texto vazio")
    args = {"text": texto, "language": pedido.get("idioma") or "pt", "num_step": int(pedido.get("passos") or 32)}
    # Sem o silêncio de 0,1 s nem o fade de 0,1 s que o OmniVoice põe em cada ponta (o fade come o começo e o fim das
    # palavras; a lib apara o silêncio e encaixa a voz no tempo da boca). 20 ms de fade só para não estalar.
    args["pad_duration"] = 0.0
    args["fade_duration"] = 0.02
    if pedido.get("duracao"):
        args["duration"] = float(pedido["duracao"])
    elif pedido.get("velocidade"):
        args["speed"] = float(pedido["velocidade"])
    if pedido.get("instrucao"):
        args["instruct"] = pedido["instrucao"]
    if pedido.get("guia"):  # força do CFG (padrão do OmniVoice 2,0); só para medir, a lib não manda
        args["guidance_scale"] = float(pedido["guia"])

    with _trava, torch.no_grad(), tempfile.TemporaryDirectory() as pasta:
        if pedido.get("referencia"):
            ref = os.path.join(pasta, "ref.wav")
            with open(ref, "wb") as f:
                f.write(base64.b64decode(pedido["referencia"]))
            args["ref_audio"] = ref
            if pedido.get("texto_referencia"):
                args["ref_text"] = pedido["texto_referencia"]
        nome = pedido.get("modelo") or MODELO
        modelo = _carregar(nome)
        usar_lora = False
        if nome in _lora_info:
            import lora

            if "lora" in pedido and pedido["lora"] is not None:
                usar_lora = bool(pedido["lora"])
            elif LORA_MODO == "sempre":
                usar_lora = bool(pedido.get("referencia"))
            elif LORA_MODO == "emocao":
                usar_lora = (_com_emocao(pedido.get("instrucao")) or "[laughter]" in texto
                             or bool(MARCAS_PROSODIA.search(texto)) or bool(pedido.get("curva")))
            lora.ligar(modelo, usar_lora)
        if hasattr(modelo, "_curva_geracao"):
            # Adaptador v12: curva do ator por quadro de 40 ms ({"st": [...], "db": [...]}, ver curva.py), esticada
            # para o tamanho do alvo dentro do modelo.
            import curva

            c = pedido.get("curva") if usar_lora else None
            if pedido.get("curva"):
                # Para conferir que a lib manda a curva do ator: quadros e colunas preenchidas, por fala.
                bruta = pedido["curva"]
                cheias = [k for k in ("st", "db", "prog", "pausa", "incl", "hnr", "trem", "emo")
                          if any(v not in (None, 0, 0.0) for v in (bruta.get(k) or []))]
                print(f"curva: {len(bruta.get('st') or [])} quadros, colunas {','.join(cheias) or 'nenhuma'}"
                      + (f", nível {bruta['nivel']:+.1f} dB" if bruta.get("nivel") is not None else "")
                      + ('' if usar_lora else ' (adaptador desligado: ignorada)'), flush=True)
            modelo._curva_geracao = (torch.from_numpy(curva.quadros(c["st"], c["db"], len(c["st"]),
                                                                    prog=c.get("prog"), pausa=c.get("pausa"), qual=c,
                                                                    emo=c.get("emo"), nivel=c.get("nivel")))
                                     if c and len(c.get("st") or []) >= 3 else None)
        if not usar_lora and args.get("instruct"):
            # Sem o adaptador (não instalado ou desligado no pedido), as etiquetas que só ele conhece saem da instrução;
            # "whisper" fica, porque a biblioteca já o entende.
            itens = [i for i in _itens(args["instruct"]) if i.lower() not in (EMOCOES | {"shouting"})]
            if itens:
                args["instruct"] = ", ".join(itens)
            else:
                del args["instruct"]
        # Semente fixa: sem referência, a voz sai da amostragem; com a mesma semente, o mesmo pedido dá o mesmo áudio.
        semente = int(pedido.get("semente") or 0)
        random.seed(semente)
        np.random.seed(semente)
        torch.manual_seed(semente)
        if torch.cuda.is_available():
            torch.cuda.reset_peak_memory_stats()
        t0 = time.perf_counter()
        audio = np.asarray(modelo.generate(**args)[0], dtype=np.float32)
        letras = sum(c.isalnum() for c in texto)
        if len(audio) < max(MINIMO, POR_LETRA * letras) * TAXA:
            # O corte de silêncio do OmniVoice às vezes leva a fala inteira ou quase (0 amostras em 16 de 734 falas no
            # Malcolm, com voz clonada de personagem; outras com 0,2 s para 10 letras). Gera de novo com a mesma semente
            # e sem o corte; a lib apara as pontas.
            random.seed(semente)
            np.random.seed(semente)
            torch.manual_seed(semente)
            audio = np.asarray(modelo.generate(**args, postprocess_output=False)[0], dtype=np.float32)
        segundos = time.perf_counter() - t0
        pico = torch.cuda.max_memory_allocated() / 2**20 if torch.cuda.is_available() else 0

    saida = io.BytesIO()
    soundfile.write(saida, np.clip(audio, -1, 1), TAXA, subtype="PCM_16", format="WAV")
    info = {"segundos": round(segundos, 3), "duracao": round(len(audio) / TAXA, 3), "vram_mib": round(pico),
            "lora": usar_lora}
    return saida.getvalue(), info


class Tratador(BaseHTTPRequestHandler):
    protocol_version = "HTTP/1.1"

    def _responder(self, codigo: int, corpo: bytes, tipo: str = "text/plain; charset=utf-8", extra=None):
        self.send_response(codigo)
        self.send_header("Content-Type", tipo)
        self.send_header("Content-Length", str(len(corpo)))
        for k, v in (extra or {}).items():
            self.send_header(k, v)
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
            if self.path == "/falar":
                wav, info = falar(json.loads(corpo))
                # Tempo de geração e pico de VRAM vão no cabeçalho para a lib e as medições.
                self._responder(200, wav, "audio/wav", {"X-Dublador": json.dumps(info)})
            elif self.path == "/impressao":
                self._responder(200, json.dumps(impressao(corpo)).encode("utf-8"), "application/json")
            elif self.path == "/timbre":
                self._responder(200, timbre(json.loads(corpo)), "audio/wav")
            elif self.path == "/acustica":
                self._responder(200, json.dumps(acustica(corpo)).encode("utf-8"), "application/json")
            elif self.path == "/descarregar":
                with _trava:
                    _descarregar()
                self._responder(200, b"ok")
            else:
                self._responder(404, b"nao encontrado")
        except NaoInstalado as erro:
            self._responder(501, str(erro).encode("utf-8"))
        except Exception as erro:  # noqa: BLE001 - devolve o motivo à lib
            self._responder(500, f"{type(erro).__name__}: {erro}".encode("utf-8"))

    def log_message(self, formato, *args):
        print(f"{self.address_string()} {formato % args}", flush=True)


if __name__ == "__main__":
    print(f"Dublador ({MODELO}) na porta {PORTA}", flush=True)
    ThreadingHTTPServer(("0.0.0.0", PORTA), Tratador).serve_forever()
