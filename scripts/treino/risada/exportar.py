"""Exporta o detector de risada (modelo.pt de risada.py) para a lib: src/Transcritor.Dublagem/Recursos/risada.bin, lido
por DetectorRisada.cs (C#, sem serviço; ~60 mil parâmetros, CPU).

Com mais de um modelo.pt, todos vão no arquivo e a lib só conta risada quando todos concordam (a menor probabilidade).

Formato (little-endian): "RIS2", limiar (float32), número de redes (int32), e para cada rede float32 na ordem: banco mel do torchaudio [201 × 64] (n_fft 400,
16 kHz, HTK, sem normalização), e para cada um dos 4 blocos conv 3×3 → BatchNorm → ReLU → MaxPool(2) o peso [saída ×
entrada × 3 × 3] e o viés [saída] com o BatchNorm já dobrado (modo de avaliação), e a camada final [64] + viés [1].

Imprime o logit do sinal de conferência (o mesmo de DetectorRisadaTests: tom de 220 Hz pulsando a 4 Hz +
ruído de um gerador congruencial), que o teste da lib compara.

uso (na imagem do medidor): python exportar.py risada.bin LIMIAR /v4/modelo.pt [/v5/modelo.pt ...]
"""
import struct
import sys

import numpy as np
import torch
import torchaudio

sys.path.insert(0, __import__("os").path.dirname(__file__))
import risada as R  # noqa: E402


def sinal_conferencia():
    n = int(R.JANELA * R.TAXA)
    x, s = np.zeros(n, np.float32), 12345
    for i in range(n):
        s = (1103515245 * s + 12345) % 2 ** 31
        t = i / R.TAXA
        x[i] = 0.3 * np.sin(2 * np.pi * 220 * t) * (0.5 + 0.5 * np.sin(2 * np.pi * 4 * t)) + 0.05 * (s / 2 ** 31 - 0.5)
    return x


def rede(origem):
    m = R.Detector()
    m.load_state_dict(torch.load(origem, map_location="cpu", weights_only=True))
    m.eval()
    fb = torchaudio.functional.melscale_fbanks(201, 0.0, R.TAXA / 2, 64, R.TAXA, None, "htk")  # [201, 64]
    partes = [fb.numpy().astype(np.float32).ravel()]
    for bloco in list(m.rede)[:4]:
        conv, bn = bloco[0], bloco[1]
        escala = bn.weight / torch.sqrt(bn.running_var + bn.eps)
        partes.append((conv.weight * escala[:, None, None, None]).detach().numpy().astype(np.float32).ravel())
        partes.append(((conv.bias - bn.running_mean) * escala + bn.bias).detach().numpy().astype(np.float32).ravel())
    lin = m.rede[-1]
    partes += [lin.weight.detach().numpy().astype(np.float32).ravel(), lin.bias.detach().numpy().astype(np.float32).ravel()]
    return m, partes


def main():
    destino, limiar, origens = sys.argv[1], float(sys.argv[2]), sys.argv[3:]
    with open(destino, "wb") as f:
        f.write(b"RIS2" + struct.pack("<fi", limiar, len(origens)))
        for origem in origens:
            m, partes = rede(origem)
            for p in partes:
                f.write(p.astype("<f4").tobytes())
            with torch.no_grad():
                logit = m(R.logmel(sinal_conferencia())[None]).item()
            print(f"{origem}: {sum(len(p) for p in partes)} números; logit do sinal de conferência: {logit:.5f}")
    print(f"{destino}: {len(origens)} redes, limiar {limiar}")


if __name__ == "__main__":
    main()
