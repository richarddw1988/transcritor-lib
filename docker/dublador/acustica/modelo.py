# Cópia de scripts/treino/acustica/modelo.py (o estimador de acústica v1, 2026-11-30), para o serviço dublador carregar
# os pesos de modelo.pt sem depender da pasta de treino. Mude os dois juntos.
"""Estimador de acústica: CNN pequena sobre o log-mel de 1 a 4 s de voz (24 kHz). Roda em CPU."""
import math

import torch
from torch import nn

TAXA = 24000
MEL = 80


def normalizar_alvo(p):
    """Parâmetros (NOMES de canal.py) → escala ~[-1, 1] para a perda."""
    g = p[..., :5] / 12
    cb = torch.log2(p[..., 5:6] / 40) / 4
    ca = torch.log2(12000 / p[..., 6:7]) / 2.5
    rt = p[..., 7:8] / 1.2
    nv = (p[..., 8:9] + 40) / 40
    return torch.cat([g, cb, ca, rt, nv], -1)


def desnormalizar(y):
    g = y[..., :5] * 12
    cb = 40 * torch.pow(2.0, y[..., 5:6] * 4)
    ca = 12000 / torch.pow(2.0, y[..., 6:7] * 2.5)
    rt = y[..., 7:8].clamp(min=0) * 1.2
    nv = y[..., 8:9] * 40 - 40
    return torch.cat([g, cb, ca, rt, nv], -1)


class LogMel(nn.Module):
    def __init__(self):
        super().__init__()
        import torchaudio
        self.mel = torchaudio.transforms.MelSpectrogram(TAXA, n_fft=1024, hop_length=240, n_mels=MEL, f_min=40, f_max=12000, power=2.0)

    def forward(self, x):
        m = torch.log(self.mel(x) + 1e-8)
        # tira só o volume geral (média de tudo): a forma do espectro por banda é o que o canal muda
        return m - m.mean(dim=(-1, -2), keepdim=True)


class Estimador(nn.Module):
    def __init__(self, saidas=9):
        super().__init__()
        self.logmel = LogMel()

        def bloco(a, b, pool):
            return nn.Sequential(nn.Conv2d(a, b, 3, padding=1), nn.BatchNorm2d(b), nn.ReLU(), nn.MaxPool2d(pool))
        # o tempo é reduzido mais que a frequência: a resolução em frequência é o que dá a equalização
        self.conv = nn.Sequential(bloco(1, 24, (1, 2)), bloco(24, 48, (2, 2)), bloco(48, 64, (2, 2)), bloco(64, 96, (2, 2)))
        self.cauda = nn.GRU(96 * (MEL // 8), 128, batch_first=True, bidirectional=True)
        self.saida = nn.Sequential(nn.Linear(256 + 96 * (MEL // 8), 256), nn.ReLU(), nn.Linear(256, saidas))

    def forward(self, x):
        m = self.logmel(x).unsqueeze(1)          # (B, 1, MEL, T)
        h = self.conv(m)                          # (B, C, MEL/8, T/16)
        b, c, f, t = h.shape
        seq = h.permute(0, 3, 1, 2).reshape(b, t, c * f)
        r, _ = self.cauda(seq)                    # a cauda da sala é temporal: a GRU vê a sequência
        z = torch.cat([r.mean(1), seq.mean(1)], -1)
        return self.saida(z)


def parametros(modelo):
    return sum(p.numel() for p in modelo.parameters() if p.requires_grad)
