"""Serviço de voz do OpenCode (conversa mãos-livres), só na CPU.

Roda dentro da imagem do Speaches da lib (já traz faster-whisper e kokoro-onnx), mas sem o servidor do Speaches:
o Speaches gastava ~6 s para transcrever 7 s de fala no Whisper small, e o faster-whisper direto gasta ~2 s.

    POST /ouvir   corpo: WAV (16 kHz mono)       -> {"texto": "...", "segundos": 1.9}
    POST /falar   {"texto", "voz", "velocidade"} -> WAV
    GET  /saude                                  -> {"ok": true, ...}

Variáveis: VOZ_WHISPER (modelo), VOZ_THREADS, VOZ_IDIOMA.
"""

import glob
import io
import os
import re
import threading
import time
import wave

import numpy as np
import uvicorn
from fastapi import FastAPI, Request, Response
from faster_whisper import WhisperModel
from kokoro_onnx import Kokoro
from pydantic import BaseModel

MODELO = os.environ.get("VOZ_WHISPER", "Systran/faster-whisper-small")
THREADS = int(os.environ.get("VOZ_THREADS", "6"))
IDIOMA = os.environ.get("VOZ_IDIOMA", "pt")
HUB = "/home/ubuntu/.cache/huggingface/hub"

# Frases que o Whisper inventa em trecho sem fala (ruído, respiração, clique).
ALUCINACOES = re.compile(
    r"^(obrigad[oa][.! ]*|tchau[.! ]*|legendas? (pela|por) .*|amara\.org.*|inscreva-se.*|"
    r"\.+|e aí[.!]*|hum+[.!]*|ah+[.!]*|ok[.!]*)$",
    re.IGNORECASE,
)

app = FastAPI()
_trava_whisper = threading.Lock()
_trava_kokoro = threading.Lock()
_whisper: WhisperModel | None = None
_kokoro: Kokoro | None = None


def whisper() -> WhisperModel:
    global _whisper
    if _whisper is None:
        _whisper = WhisperModel(MODELO, device="cpu", compute_type="int8", cpu_threads=THREADS)
    return _whisper


def kokoro() -> Kokoro:
    global _kokoro
    if _kokoro is None:
        pasta = glob.glob(f"{HUB}/models--speaches-ai--Kokoro-82M-v1.0-ONNX/snapshots/*")[0]
        _kokoro = Kokoro(f"{pasta}/model.onnx", f"{pasta}/voices.bin")
    return _kokoro


def ler_wav(dados: bytes) -> np.ndarray:
    with wave.open(io.BytesIO(dados)) as w:
        if w.getframerate() != 16000 or w.getnchannels() != 1 or w.getsampwidth() != 2:
            raise ValueError("esperado WAV 16 kHz mono 16 bits")
        return np.frombuffer(w.readframes(w.getnframes()), dtype=np.int16).astype(np.float32) / 32768.0


@app.get("/saude")
def saude():
    return {"ok": True, "whisper": MODELO, "threads": THREADS}


@app.post("/ouvir")
async def ouvir(req: Request, dica: str = ""):
    audio = ler_wav(await req.body())
    inicio = time.time()
    with _trava_whisper:
        segmentos, _ = whisper().transcribe(
            audio,
            language=IDIOMA,
            beam_size=1,
            vad_filter=True,
            condition_on_previous_text=False,
            initial_prompt=dica or None,
        )
        partes = [s.text.strip() for s in segmentos if s.no_speech_prob < 0.6 and s.avg_logprob > -1.0]
    texto = " ".join(p for p in partes if p).strip()
    if ALUCINACOES.match(texto):
        texto = ""
    return {"texto": texto, "segundos": round(time.time() - inicio, 2)}


class Fala(BaseModel):
    texto: str
    voz: str = "pf_dora"
    velocidade: float = 1.1


_piper: dict = {}


def piper(nome: str):
    """Vozes pt-BR do Piper (rhasspy/piper-voices, 'medium'): faber, cadu, jeff."""
    if nome not in _piper:
        from piper.voice import PiperVoice

        caminho = glob.glob(
            f"{HUB}/models--rhasspy--piper-voices/snapshots/*/pt/pt_BR/{nome}/medium/pt_BR-{nome}-medium.onnx"
        )[0]
        _piper[nome] = PiperVoice.load(caminho)
    return _piper[nome]


@app.post("/falar")
def falar(f: Fala):
    if f.voz.startswith("piper:"):
        voz = piper(f.voz.split(":", 1)[1])
        saida = io.BytesIO()
        with _trava_kokoro, wave.open(saida, "wb") as w:
            # length_scale menor = mais rápido
            voz.synthesize(f.texto, w, length_scale=1.0 / max(0.5, f.velocidade))
        return Response(saida.getvalue(), media_type="audio/wav")

    with _trava_kokoro:
        amostras, taxa = kokoro().create(f.texto, voice=f.voz, speed=f.velocidade, lang="pt-br")
    pcm = (np.clip(amostras, -1, 1) * 32767).astype(np.int16)
    saida = io.BytesIO()
    with wave.open(saida, "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(taxa)
        w.writeframes(pcm.tobytes())
    return Response(saida.getvalue(), media_type="audio/wav")


if __name__ == "__main__":
    whisper()
    kokoro()
    uvicorn.run(app, host="0.0.0.0", port=8000, log_level="warning")
