"""Medidor da dublagem para a Transcritor lib: medidas acústicas locais, sem modelo de linguagem.

Ouve o áudio de verdade (não o texto): a naturalidade vem do UTMOS (preditor de nota MOS treinado com notas de pessoas
para voz sintética) e o resto é medido no sinal (tom, intensidade, pausas). Não dá nota de emoção: variação de tom e de
volume não é emoção (pedido do usuário, 2026-11-29), e nenhum modelo de emoção foi validado para a dublagem.

API (porta 8005):
  GET  /health      -> 200 "ok"
  POST /medir       -> corpo JSON:
                         audios  lista de {"wav": WAV em base64, "utmos": true|false}; qualquer taxa, convertido para
                                 16 kHz mono. "utmos" pede a nota de naturalidade (a lib pede só para a voz dublada: a
                                 faixa original tem música e efeitos, e o UTMOS daria nota baixa por isso)
                       Resposta JSON: {"medidas": [ {...}, ... ], "segundos": ..., "vram_mib": ...}, uma por áudio:
                         utmos               nota MOS prevista, 1 a 5 (nula se não pedida)
                         voz_segundos        tempo com voz (quadros acima do limiar de fala)
                         tom_mediana_hz      tom mediano das partes vozeadas (nulo sem voz vozeada suficiente)
                         tom_faixa_st        faixa de tom, percentil 90 menos 10, em semitons (variação de entonação)
                         tom_desvio_st       desvio-padrão do tom em semitons
                         intensidade_faixa_db faixa de intensidade dos quadros com voz, p90 − p10 (dB)
                         pausa_maior_s       maior silêncio entre o primeiro e o último quadro com voz
                         silencio_fracao     fração do trecho entre a 1ª e a última voz que é silêncio
  POST /descarregar -> tira o UTMOS da GPU.

O UTMOS (UTMOS22 strong) é o código do tarepan/SpeechMOS v1.2.0 (MIT) copiado em utmos22/, sem torch.hub: nenhum
código é baixado na hora. Só os pesos (411 MB, release v1.0.0 do SpeechMOS, do checkpoint oficial sarulab-speech/UTMOS22,
MIT) vão para o volume no 1º pedido, conferidos pelo SHA-256 e lidos com weights_only (só tensores). Fica na GPU até
/descarregar. Um pedido por vez.
"""

import base64
import gc
import hashlib
import io
import json
import os
import threading
import time
import urllib.request
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer

import numpy as np
import soundfile
import torch

from utmos22.model import UTMOS22Strong

PASTA = os.environ.get("AVALIADOR_PESOS", "/root/.cache/medidor")
URL_PESOS = "https://github.com/tarepan/SpeechMOS/releases/download/v1.0.0/utmos22_strong_step7459_v1.pt"
SHA256_PESOS = "38aa51ab79e2a4e09a1449758a4b37e9cbb2e8235a49662a732d33a9ba1e9bff"
UTMOS = "utmos22-strong (SpeechMOS v1.2.0)"
PORTA = int(os.environ.get("AVALIADOR_PORTA", "8005"))
TAXA = 16000
QUADRO = 400  # 25 ms
PASSO = 160  # 10 ms
FAIXA_FALA_DB = 30  # quadro abaixo do p95 menos isto não conta como voz (o mesmo critério de Timbre.FaixaFala na lib)

_trava = threading.Lock()
_utmos = None


def pesos_utmos() -> str:
    """Caminho dos pesos do UTMOS: baixa no 1º uso e confere o SHA-256 (também usado pelo preparar-ambiente.ps1)."""
    os.makedirs(PASTA, exist_ok=True)
    caminho = os.path.join(PASTA, os.path.basename(URL_PESOS))
    if not os.path.isfile(caminho):
        print(f"baixando os pesos do UTMOS ({URL_PESOS})", flush=True)
        urllib.request.urlretrieve(URL_PESOS, caminho + ".tmp")
        os.replace(caminho + ".tmp", caminho)
    h = hashlib.sha256()
    with open(caminho, "rb") as f:
        for bloco in iter(lambda: f.read(1 << 20), b""):
            h.update(bloco)
    if h.hexdigest() != SHA256_PESOS:
        os.remove(caminho)
        raise RuntimeError(f"pesos do UTMOS com SHA-256 {h.hexdigest()}, esperado {SHA256_PESOS} (apagados; baixe de novo)")
    return caminho


def _carregar_utmos():
    global _utmos
    if _utmos is None:
        modelo = UTMOS22Strong()
        modelo.load_state_dict(torch.load(pesos_utmos(), map_location="cpu", weights_only=True))
        _utmos = modelo.to("cuda:0" if torch.cuda.is_available() else "cpu").eval()
    return _utmos


def _descarregar():
    global _utmos
    _utmos = None
    gc.collect()
    if torch.cuda.is_available():
        torch.cuda.empty_cache()


def _audio(b64: str) -> np.ndarray:
    dados, taxa = soundfile.read(io.BytesIO(base64.b64decode(b64)), dtype="float32", always_2d=True)
    mono = dados.mean(axis=1)
    if taxa != TAXA:
        import librosa

        mono = librosa.resample(mono, orig_sr=taxa, target_sr=TAXA)
    return mono.astype(np.float32)


def _niveis(x: np.ndarray) -> np.ndarray:
    """Nível de cada quadro de 25 ms a cada 10 ms (dB)."""
    if len(x) < QUADRO:
        return np.array([])
    quadros = np.lib.stride_tricks.sliding_window_view(x, QUADRO)[::PASSO]
    return 10 * np.log10((quadros.astype(np.float64) ** 2).mean(axis=1) + 1e-10)


def _redondo(v, casas=2):
    return None if v is None or not np.isfinite(v) else round(float(v), casas)


def medidas_sinal(x: np.ndarray) -> dict:
    """Tom, intensidade e pausas medidos no sinal (sem modelo)."""
    import librosa

    niveis = _niveis(x)
    vazio = {"voz_segundos": 0.0, "tom_mediana_hz": None, "tom_faixa_st": None, "tom_desvio_st": None,
             "intensidade_faixa_db": None, "pausa_maior_s": None, "silencio_fracao": None}
    if len(niveis) == 0 or niveis.max() < -60:
        return vazio
    fala = niveis > np.percentile(niveis, 95) - FAIXA_FALA_DB
    fala &= niveis > -60
    indices = np.flatnonzero(fala)
    if len(indices) == 0:
        return vazio
    primeiro, ultimo = indices[0], indices[-1]
    trecho = fala[primeiro:ultimo + 1]
    # Maior sequência de quadros sem voz entre a 1ª e a última voz.
    maior, atual = 0, 0
    for f in trecho:
        atual = 0 if f else atual + 1
        maior = max(maior, atual)
    ativos = niveis[fala]
    f0, vozeado, _ = librosa.pyin(x, fmin=60, fmax=500, sr=TAXA, frame_length=1024, hop_length=PASSO)
    f0 = f0[vozeado & ~np.isnan(f0)] if f0 is not None else np.array([])
    st = 12 * np.log2(f0 / 100.0) if len(f0) else np.array([])
    tem_tom = len(st) >= 20  # ao menos 0,2 s vozeado
    return {
        "voz_segundos": _redondo(fala.sum() * PASSO / TAXA, 3),
        "tom_mediana_hz": _redondo(np.median(f0), 1) if tem_tom else None,
        "tom_faixa_st": _redondo(np.percentile(st, 90) - np.percentile(st, 10)) if tem_tom else None,
        "tom_desvio_st": _redondo(np.std(st)) if tem_tom else None,
        "intensidade_faixa_db": _redondo(np.percentile(ativos, 90) - np.percentile(ativos, 10)) if len(ativos) >= 10 else None,
        "pausa_maior_s": _redondo(maior * PASSO / TAXA, 3),
        "silencio_fracao": _redondo(1 - trecho.mean(), 3),
    }


def utmos(x: np.ndarray) -> float | None:
    if len(x) < TAXA // 4:
        return None
    modelo = _carregar_utmos()
    dispositivo = next(modelo.parameters()).device
    with torch.no_grad():
        nota = modelo(torch.from_numpy(x)[None].to(dispositivo), TAXA)
    return round(float(nota.reshape(-1)[0]), 3)


def medir(pedido: dict) -> dict:
    audios = pedido.get("audios") or []
    if not audios:
        raise ValueError("nenhum áudio")
    t0 = time.perf_counter()
    medidas = []
    with _trava:
        if torch.cuda.is_available():
            torch.cuda.reset_peak_memory_stats()
        for a in audios:
            x = _audio(a["wav"])
            m = medidas_sinal(x)
            m["utmos"] = utmos(x) if a.get("utmos") else None
            medidas.append(m)
        pico = torch.cuda.max_memory_allocated() / 2**20 if torch.cuda.is_available() else 0
    return {"medidas": medidas, "segundos": round(time.perf_counter() - t0, 3), "vram_mib": round(pico)}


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
            if self.path == "/medir":
                self._responder(200, json.dumps(medir(json.loads(corpo)), ensure_ascii=False).encode("utf-8"),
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
    print(f"Medidor da dublagem (UTMOS: {UTMOS}) na porta {PORTA}", flush=True)
    ThreadingHTTPServer(("0.0.0.0", PORTA), Tratador).serve_forever()
