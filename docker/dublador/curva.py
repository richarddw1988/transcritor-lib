"""Curva de tom e volume do ator como entrada contínua do OmniVoice (adaptador v12), usada no treino
(scripts/treino/emocao/treinar.py --curvas) e no servidor (campo "curva" do /falar).

A curva chega por quadro de 40 ms (25 por segundo, o passo dos tokens de áudio): tom em semitons acima do normal da voz
(null = quadro sem voz) e volume em dB em relação à média da fala (null = silêncio). `quadros` suaviza (o contorno da
frase, não o ritmo das sílabas), preenche os buracos e reamostra para o tamanho do alvo; o `Codificador` (conv + linear,
última camada começando em zero) transforma cada quadro num vetor do tamanho do embedding do LLM, somado à entrada nas
posições do alvo. Sem curva (ou adaptador desligado), a entrada fica exatamente a de antes.
"""

import types

import numpy as np
import torch
import torch.nn as nn

SUAVE_TOM, SUAVE_VOLUME = 7, 9  # quadros da média móvel (280 e 360 ms)
ESCALA = 6.0  # st e dB divididos por isto (±1 ≈ meia oitava)
SILENCIO_DB = -20.0
CARACTERISTICAS = 3  # tom, volume, presença da curva


def _media_movel(y, k):
    if len(y) < 2 or k < 2:
        return y
    return np.convolve(np.pad(y, k // 2, mode="edge"), np.ones(k) / k, "valid")[: len(y)]


def _preencher(v, vazio):
    y = np.array([np.nan if a is None else a for a in v], dtype=float)
    ok = ~np.isnan(y)
    if not ok.any():
        return np.full(len(y), vazio)
    return np.interp(np.arange(len(y)), np.flatnonzero(ok), y[ok])


def quadros(st, db, n, deformar=0.0, rng=None) -> np.ndarray:
    """[n, 3] float32 a partir das listas por quadro (qualquer tamanho). `deformar` > 0 (treino) estica e encolhe o tempo
    aos poucos (até essa fração), para o modelo seguir o contorno sem depender do encaixe exato das sílabas."""
    tom = _media_movel(_preencher(st, 0.0), SUAVE_TOM)
    vol = _media_movel(_preencher([SILENCIO_DB if d is None else d for d in db], SILENCIO_DB), SUAVE_VOLUME)
    t = np.linspace(0, 1, n)
    if deformar and rng is not None:
        a = rng.uniform(-deformar, deformar)
        t = np.clip(t + a * np.sin(np.pi * t) / np.pi, 0, 1)
    origem = np.linspace(0, 1, len(tom))
    saida = np.stack([np.interp(t, origem, tom) / ESCALA, np.interp(t, origem, vol) / ESCALA, np.ones(n)], 1)
    return np.clip(saida, -3, 3).astype(np.float32)


class Codificador(nn.Module):
    def __init__(self, oculto: int, largura: int = 64):
        super().__init__()
        self.conv = nn.Conv1d(CARACTERISTICAS, largura, 5, padding=2, bias=False)
        self.saida = nn.Linear(largura, oculto, bias=False)
        nn.init.zeros_(self.saida.weight)  # começa sem mudar nada: o v10 de partida fica igual no passo 0

    def forward(self, x):  # [B, T, 3] -> [B, T, oculto]
        return self.saida(torch.nn.functional.silu(self.conv(x.transpose(1, 2)).transpose(1, 2)))


NOME = "lora_curva"  # nome do módulo no modelo; lora.parametros salva os pesos dele junto com os do LoRA


def instalar(modelo: nn.Module) -> Codificador:
    """Põe o codificador no modelo e troca `_prepare_embed_inputs` desta instância. Curvas por pedido:
    - treino: `modelo._curvas` = lista (uma por linha do lote) de tensores [N, 3] ou None, nas últimas N posições de
      áudio da linha (o alvo; a referência vem antes);
    - geração: `modelo._curva_geracao` = tensor [N, 3] ou None; o lote do CFG tem as linhas com condição na primeira
      metade e as sem condição (só o alvo) na segunda, então o alvo da linha i tem o tamanho da linha B+i. A curva é
      condição: as linhas sem condição ficam sem ela (o CFG amplia o efeito)."""
    oculto = modelo.get_input_embeddings().weight.shape[1]
    dispositivo = next(modelo.parameters()).device
    cod = Codificador(oculto).to(dispositivo)
    setattr(modelo, NOME, cod)
    modelo._curvas, modelo._curva_geracao, modelo._curva_ativa = None, None, True
    original = modelo._prepare_embed_inputs

    def preparar(self, input_ids, audio_mask):
        emb = original(input_ids, audio_mask)
        if not self._curva_ativa:
            return emb
        linhas = self._curvas
        if linhas is None and self._curva_geracao is not None and emb.shape[0] % 2 == 0:
            b = emb.shape[0] // 2
            linhas = [self._curva_geracao] * b + [None] * b
            tamanhos = [int(audio_mask[b + i].sum()) for i in range(b)] + [0] * b
        elif linhas is not None:
            tamanhos = [0 if c is None else c.shape[0] for c in linhas]
        else:
            return emb
        if len(linhas) != emb.shape[0] or all(c is None for c in linhas):
            return emb
        x = torch.zeros(emb.shape[0], emb.shape[1], CARACTERISTICAS, device=emb.device, dtype=torch.float32)
        for i, (c, n) in enumerate(zip(linhas, tamanhos)):
            if c is None or n == 0:
                continue
            pos = torch.nonzero(audio_mask[i]).flatten()[-n:]
            c = c.to(emb.device, torch.float32)
            if c.shape[0] != n:  # geração: a curva vem no tamanho que o cliente mandou
                c = torch.nn.functional.interpolate(c.T[None], size=n, mode="linear", align_corners=True)[0].T
            x[i, pos] = c
        delta = getattr(self, NOME)(x)
        return emb + (delta * (x[..., 2:3] > 0)).to(emb.dtype)

    modelo._prepare_embed_inputs = types.MethodType(preparar, modelo)
    return cod
