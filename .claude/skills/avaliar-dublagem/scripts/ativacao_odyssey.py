"""Ativação, dominância e positividade (cerca de 0 a 1) de cada trecho de voz, pelo WavLM do Odyssey 2024, na CPU.

uso: python ativacao_odyssey.py LISTA.txt SAIDA.json
     LISTA.txt e SAIDA.json iguais aos do ativacao_msp.py ("chave<TAB>arquivo[<TAB>inicio<TAB>fim]"; chaves que já estão
     na saída não são medidas de novo). Não misture na mesma SAIDA números dos dois medidores: as escalas são diferentes.

Modelo: 3loi/SER-Odyssey-Baseline-WavLM-Multi-Attributes (licença MIT), em dados/modelos/odyssey-wavlm:
model.safetensors e config.json do repositório dele e wavlm-large-config.json (o config.json de microsoft/wavlm-large;
os pesos do WavLM já estão no model.safetensors). Para baixar de novo: docs/modelos.md, "Juiz de emoção". As classes
abaixo seguem o pipeline_utils.py do repositório (MIT), para rodar sem internet e sem código remoto.
Ambiente: dados/leitura-voz/.venv-dim (o mesmo do msp-dim). De 0,4 a 0,6 s por trecho no PC.
Usado pelo juiz_emocao.py (medidor padrão desde 2026-12-14).
"""
import json
import os
import sys
import time

import torch
import torch.nn as nn
from safetensors.torch import load_file
from transformers import WavLMConfig, WavLMModel

from ativacao_msp import RAIZ, ler

MODELO = os.environ.get("MODELO_ODYSSEY", os.path.join(RAIZ, "dados", "modelos", "odyssey-wavlm"))


class Atencao(nn.Module):
    """Média e desvio no tempo, ponderados por atenção."""

    def __init__(self, n):
        super().__init__()
        self.sap_linear = nn.Linear(n, n)
        self.attention = nn.Parameter(torch.zeros(n, 1))

    def forward(self, x):  # (1, T, n) -> (1, 2n)
        w = torch.softmax(torch.tanh(self.sap_linear(x)) @ self.attention, dim=1)
        mu = (x * w).sum(1)
        return torch.cat((mu, ((x ** 2 * w).sum(1) - mu ** 2).clamp(min=1e-5).sqrt()), 1)


class Regressao(nn.Module):
    def __init__(self, entrada, n, camadas, saidas, p):
        super().__init__()
        self.fc = nn.ModuleList([nn.Sequential(nn.Linear(entrada if i == 0 else n, n), nn.LayerNorm(n), nn.ReLU(), nn.Dropout(p))
                                 for i in range(camadas)])
        self.out = nn.Sequential(nn.Linear(n, saidas))

    def forward(self, x):
        for camada in self.fc:
            x = camada(x)
        return self.out(x)


class Odyssey(nn.Module):
    def __init__(self, pasta):
        super().__init__()
        c = json.load(open(os.path.join(pasta, "config.json"), encoding="utf-8"))
        n = c["hidden_size"]
        self.media, self.desvio = c["mean"], c["std"]
        self.ssl_model = WavLMModel(WavLMConfig.from_json_file(os.path.join(pasta, "wavlm-large-config.json")))
        self.pool_model = Atencao(n)
        self.ser_model = Regressao(n * 2, n, c["classifier_hidden_layers"], c["num_classes"], c["classifier_dropout_prob"])
        pesos = {k.replace("conv.weight_g", "conv.parametrizations.weight.original0")
                 .replace("conv.weight_v", "conv.parametrizations.weight.original1"): v
                 for k, v in load_file(os.path.join(pasta, "model.safetensors")).items()}
        self.load_state_dict(pesos)  # estrito: peso faltando ou sobrando para aqui

    def forward(self, x):
        """Onda em 16 kHz (T,) -> [ativação, dominância, positividade]."""
        x = ((x - self.media) / (self.desvio + 1e-6)).unsqueeze(0)
        h = self.ssl_model(x, attention_mask=torch.ones_like(x)).last_hidden_state
        return self.ser_model(self.pool_model(h))[0]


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
    modelo = Odyssey(MODELO).eval()
    t0 = time.time()
    for n, (k, arq, ini, fim) in enumerate(itens):
        try:
            with torch.no_grad():
                a, d, v = modelo(torch.from_numpy(ler(arq, ini, fim))).tolist()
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
