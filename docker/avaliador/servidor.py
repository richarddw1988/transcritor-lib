"""Medidor da dublagem para a Transcritor lib: qualidade acústica (UTMOS) e prosódia (Praat), tudo local.

API (porta 8005):
  GET  /health      -> 200 "ok"
  POST /medir       -> corpo JSON: {"audios": [WAV em base64, ...]} (a lib manda 2 por fala: a voz original e a dublada,
                       já sem o fundo; qualquer taxa, convertidos para 16 kHz mono)
                       Resposta JSON: {"medidas": [medidas de cada áudio], "segundos": ..., "vram_mib": ...}
  POST /descarregar -> tira o UTMOS da GPU.

Medidas de cada áudio (nulas quando não há voz que se meça):
  utmos                 naturalidade prevista pelo UTMOS22 strong (1 a 5), só no trecho com voz (pelo menos 0,5 s)
  fala_s                do 1º ao último quadro com voz (s)
  vozeado               fração da fala com tom (vogais e consoantes sonoras)
  tom_hz                mediana do tom (Hz)
  tom_faixa_st          faixa do tom, percentil 90 menos 10 (semitons): entonação que varia ou fica plana
  tom_desvio_st         desvio-padrão do tom (semitons)
  tom_final_st          tom dos últimos 300 ms vozeados menos a mediana (semitons): fim que sobe ou desce
  intensidade_db        mediana da intensidade nos quadros com voz (dB, relativo; só para comparar)
  intensidade_faixa_db  faixa da intensidade, percentil 90 menos 10, nos quadros com voz (dB)
  pausas                pausas internas de pelo menos 150 ms
  pausas_s              soma das pausas internas (s)
  silabas_s             núcleos de sílaba por segundo de fala (picos de intensidade com voz, à la de Jong e Wempe 2009)

Nada aqui mede emoção: tom e volume que variam não são emoção (pedido do usuário, 2026-11-29). O UTMOS foi treinado
com inglês (VoiceMOS 2022); em português a nota absoluta vale menos que a comparação com a dublagem profissional, que
calibra a lib. Um pedido por vez.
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
import parselmouth
import soundfile
import torch
import torchaudio

from utmos22.model import UTMOS22Strong

PORTA = int(os.environ.get("AVALIADOR_PORTA", "8005"))
PASTA = os.environ.get("AVALIADOR_PESOS", "/root/.cache/avaliador")
# Pesos do UTMOS22 strong convertidos pelo SpeechMOS (release v1.0.0), do checkpoint oficial sarulab-speech/UTMOS22 (MIT).
URL_PESOS = "https://github.com/tarepan/SpeechMOS/releases/download/v1.0.0/utmos22_strong_step7459_v1.pt"
SHA256_PESOS = os.environ.get("AVALIADOR_SHA256", "38aa51ab79e2a4e09a1449758a4b37e9cbb2e8235a49662a732d33a9ba1e9bff")
TAXA = 16000
LIMITE_GPU = 11 / 12
QUADRO = 0.01

_trava = threading.Lock()
_modelo: dict = {}


def _pesos() -> str:
    os.makedirs(PASTA, exist_ok=True)
    caminho = os.path.join(PASTA, os.path.basename(URL_PESOS))
    if not os.path.isfile(caminho):
        print(f"baixando os pesos do UTMOS ({URL_PESOS})", flush=True)
        urllib.request.urlretrieve(URL_PESOS, caminho + ".tmp")
        os.replace(caminho + ".tmp", caminho)
    if SHA256_PESOS:
        h = hashlib.sha256()
        with open(caminho, "rb") as f:
            for bloco in iter(lambda: f.read(1 << 20), b""):
                h.update(bloco)
        if h.hexdigest() != SHA256_PESOS:
            raise RuntimeError(f"pesos do UTMOS com SHA-256 {h.hexdigest()}, esperado {SHA256_PESOS}")
    return caminho


def _utmos() -> UTMOS22Strong:
    if "utmos" not in _modelo:
        modelo = UTMOS22Strong()
        # weights_only: o arquivo é só um dicionário de tensores; nada de código vindo do download.
        modelo.load_state_dict(torch.load(_pesos(), map_location="cpu", weights_only=True))
        modelo.eval()
        if torch.cuda.is_available():
            torch.cuda.set_per_process_memory_fraction(LIMITE_GPU)
            modelo = modelo.cuda()
        _modelo["utmos"] = modelo
    return _modelo["utmos"]


def _descarregar():
    _modelo.clear()
    gc.collect()
    if torch.cuda.is_available():
        torch.cuda.empty_cache()


def _audio(b64: str) -> np.ndarray:
    dados, taxa = soundfile.read(io.BytesIO(base64.b64decode(b64)), dtype="float32", always_2d=True)
    mono = dados.mean(axis=1)
    if taxa != TAXA and len(mono) > 0:
        mono = torchaudio.functional.resample(torch.from_numpy(mono), taxa, TAXA).numpy()
    return mono.astype(np.float64)


def _faixa(valores: np.ndarray) -> float:
    return float(np.percentile(valores, 90) - np.percentile(valores, 10))


VAZIO = {"utmos": None, "fala_s": 0.0, "vozeado": 0.0, "tom_hz": None, "tom_faixa_st": None, "tom_desvio_st": None,
         "tom_final_st": None, "intensidade_db": None, "intensidade_faixa_db": None, "pausas": 0, "pausas_s": 0.0,
         "silabas_s": None}


def _medir(onda: np.ndarray) -> dict:
    if len(onda) < TAXA * 0.1 or float(np.max(np.abs(onda))) < 1e-4:
        return dict(VAZIO)
    som = parselmouth.Sound(onda, sampling_frequency=TAXA)
    intensidade = som.to_intensity(minimum_pitch=75, time_step=QUADRO)
    t_int = intensidade.xs()
    db = intensidade.values[0]
    # Fala: quadros a menos de 25 dB do pico (o resto é silêncio ou sobra do separador).
    fala = db > float(np.max(db)) - 25
    idx = np.flatnonzero(fala)
    if len(idx) == 0 or t_int[idx[-1]] - t_int[idx[0]] < 0.1:
        return dict(VAZIO)
    ini, fim = float(t_int[idx[0]]), float(t_int[idx[-1]])
    duracao = fim - ini

    # Pausas internas: quadros sem fala seguidos por pelo menos 150 ms entre o 1º e o último quadro com fala.
    pausas, pausas_s, corrida = 0, 0.0, 0
    for f in fala[idx[0]:idx[-1] + 1]:
        if f:
            if corrida * QUADRO >= 0.15:
                pausas += 1
                pausas_s += corrida * QUADRO
            corrida = 0
        else:
            corrida += 1

    pitch = som.to_pitch(time_step=QUADRO, pitch_floor=75, pitch_ceiling=600)
    f0 = pitch.selected_array["frequency"]
    t_f0 = pitch.xs()
    dentro = (t_f0 >= ini) & (t_f0 <= fim)
    vozeados = f0[dentro & (f0 > 0)]
    tom = {"tom_hz": None, "tom_faixa_st": None, "tom_desvio_st": None, "tom_final_st": None}
    if len(vozeados) >= 5:
        mediana = float(np.median(vozeados))
        st = 12 * np.log2(vozeados / mediana)
        tom = {"tom_hz": round(mediana, 1), "tom_faixa_st": round(_faixa(st), 2), "tom_desvio_st": round(float(np.std(st)), 2),
               "tom_final_st": round(float(np.median(st[-30:])), 2)}

    # Intensidade só nos quadros com tom (vozeados): o resto é consoante surda ou ruído.
    quadros_voz = np.interp(t_int, t_f0, (f0 > 0).astype(float)) > 0.5 if len(t_f0) else np.zeros_like(fala)
    db_voz = db[fala & quadros_voz]
    intens = {"intensidade_db": None, "intensidade_faixa_db": None}
    if len(db_voz) >= 5:
        intens = {"intensidade_db": round(float(np.median(db_voz)), 1), "intensidade_faixa_db": round(_faixa(db_voz), 2)}

    # Núcleos de sílaba: picos de intensidade vozeados, acima da mediana da fala, com vale de pelo menos 2 dB antes.
    trecho = db[idx[0]:idx[-1] + 1]
    voz_trecho = quadros_voz[idx[0]:idx[-1] + 1]
    limiar = float(np.median(trecho))
    silabas, vale = 0, float(trecho[0])
    for k in range(1, len(trecho) - 1):
        vale = min(vale, float(trecho[k]))
        if trecho[k] >= trecho[k - 1] and trecho[k] > trecho[k + 1] and trecho[k] > limiar and voz_trecho[k] \
                and trecho[k] - vale >= 2:
            silabas += 1
            vale = float(trecho[k])

    utmos = None
    a, b = int(max(0.0, ini - 0.1) * TAXA), int(min(len(onda), (fim + 0.1) * TAXA))
    if b - a >= int(0.5 * TAXA):
        x = torch.from_numpy(onda[a:b].astype(np.float32)).unsqueeze(0)
        if torch.cuda.is_available():
            x = x.cuda()
        utmos = round(float(_utmos()(x, TAXA)[0]), 3)

    return {"utmos": utmos, "fala_s": round(duracao, 3), "vozeado": round(len(vozeados) / max(1, int(dentro.sum())), 3),
            **tom, **intens, "pausas": pausas, "pausas_s": round(pausas_s, 2), "silabas_s": round(silabas / duracao, 2)}


def medir(pedido: dict) -> dict:
    ondas = [_audio(a) for a in pedido.get("audios") or []]
    with _trava, torch.no_grad():
        if torch.cuda.is_available():
            torch.cuda.reset_peak_memory_stats()
        t0 = time.perf_counter()
        medidas = [_medir(o) for o in ondas]
        segundos = time.perf_counter() - t0
        pico = torch.cuda.max_memory_allocated() / 2**20 if torch.cuda.is_available() else 0
    return {"medidas": medidas, "segundos": round(segundos, 3), "vram_mib": round(pico)}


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
    print(f"Medidor da dublagem (UTMOS22 strong + Praat) na porta {PORTA}", flush=True)
    ThreadingHTTPServer(("0.0.0.0", PORTA), Tratador).serve_forever()
