"""Ativação, dominância e positividade (0 a 1) de cada trecho de voz, pelo audeering msp-dim, na CPU.

uso: python ativacao_msp.py LISTA.txt SAIDA.json
     LISTA.txt: uma linha por trecho, "chave<TAB>arquivo[<TAB>inicio<TAB>fim]" (arquivo .pcm 16 kHz mono s16le ou qualquer
     áudio que o ffmpeg leia). Chaves que já estão em SAIDA.json não são medidas de novo.

Modelo: audeering/wav2vec2-large-robust-12-ft-emotion-msp-dim (CC BY-NC-SA 4.0: só medida, nunca vai na lib), em
dados/modelos/audeering-msp-dim. Ambiente: dados/leitura-voz/.venv-dim (torch CPU, transformers, numpy, soundfile).
Cerca de 0,4 s por trecho no PC. Usado pelo juiz_emocao.py.
"""
import json
import os
import subprocess
import sys
import time

import numpy as np
import torch
import torch.nn as nn
from transformers import Wav2Vec2Processor
from transformers.models.wav2vec2.modeling_wav2vec2 import Wav2Vec2Model, Wav2Vec2PreTrainedModel

RAIZ = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "..", "..", ".."))
MODELO = os.environ.get("MODELO_MSP_DIM", os.path.join(RAIZ, "dados", "modelos", "audeering-msp-dim"))


class Cabeca(nn.Module):
    def __init__(self, config):
        super().__init__()
        self.dense = nn.Linear(config.hidden_size, config.hidden_size)
        self.dropout = nn.Dropout(config.final_dropout)
        self.out_proj = nn.Linear(config.hidden_size, config.num_labels)

    def forward(self, x):
        return self.out_proj(self.dropout(torch.tanh(self.dense(self.dropout(x)))))


class ModeloEmocao(Wav2Vec2PreTrainedModel):
    def __init__(self, config):
        super().__init__(config)
        self.config = config
        self.wav2vec2 = Wav2Vec2Model(config)
        self.classifier = Cabeca(config)
        self.init_weights()

    def forward(self, input_values):
        h = torch.mean(self.wav2vec2(input_values)[0], dim=1)
        return h, self.classifier(h)


def ler(caminho, ini=None, fim=None):
    if caminho.endswith(".pcm"):
        a, b = int((ini or 0) * 16000), int(fim * 16000) if fim else None
        m = np.memmap(caminho, dtype=np.int16, mode="r")
        return (np.asarray(m[a:b], dtype=np.float32) / 32768.0).copy()
    cmd = ["ffmpeg", "-v", "error"] + (["-ss", str(ini), "-to", str(fim)] if ini is not None else [])
    cmd += ["-i", caminho, "-ac", "1", "-ar", "16000", "-f", "f32le", "-"]
    return np.frombuffer(subprocess.run(cmd, capture_output=True, check=True).stdout, dtype=np.float32).copy()


def main():
    lista, saida = sys.argv[1], sys.argv[2]
    res = json.load(open(saida, encoding="utf-8")) if os.path.exists(saida) else {}
    itens = []
    for linha in open(lista, encoding="utf-8"):
        p = linha.rstrip("\n").split("\t")
        if p[0] not in res:
            itens.append((p[0], p[1], float(p[2]) if len(p) > 2 else None, float(p[3]) if len(p) > 3 else None))
    if not itens:
        return
    torch.set_num_threads(max(1, (os.cpu_count() or 2) - 2))
    proc = Wav2Vec2Processor.from_pretrained(MODELO)
    modelo = ModeloEmocao.from_pretrained(MODELO).eval()
    t0 = time.time()
    for n, (k, arq, ini, fim) in enumerate(itens):
        try:
            x = proc(ler(arq, ini, fim), sampling_rate=16000)["input_values"][0].reshape(1, -1)
            with torch.no_grad():
                a, d, v = modelo(torch.from_numpy(x))[1][0].tolist()
            res[k] = {"ativacao": round(a, 4), "dominancia": round(d, 4), "positividade": round(v, 4)}
        except Exception as e:  # noqa: BLE001 - um trecho ruim não para a lista
            res[k] = {"erro": str(e)[:200]}
        if n % 100 == 0:
            print(f"{n}/{len(itens)} {k} {res[k]}", flush=True)
            json.dump(res, open(saida, "w", encoding="utf-8"), ensure_ascii=False)
    json.dump(res, open(saida, "w", encoding="utf-8"), ensure_ascii=False)
    print(f"{len(itens)} trechos em {time.time() - t0:.0f} s")


if __name__ == "__main__":
    main()
