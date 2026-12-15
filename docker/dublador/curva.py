"""Curva de tom e volume do ator como entrada contínua do OmniVoice (adaptador v12), usada no treino
(scripts/treino/emocao/treinar.py --curvas) e no servidor (campo "curva" do /falar).

A curva chega por quadro de 40 ms (25 por segundo, o passo dos tokens de áudio): tom em semitons acima do normal da voz
(null = quadro sem voz) e volume em dB em relação à média da fala (null = silêncio). `quadros` suaviza (o contorno da
frase, não o ritmo das sílabas), preenche os buracos e reamostra para o tamanho do alvo; o `Codificador` (conv + linear,
última camada começando em zero) transforma cada quadro num vetor do tamanho do embedding do LLM, somado à entrada nas
posições do alvo. Sem curva (ou adaptador desligado), a entrada fica exatamente a de antes.

Ritmo (adaptador v13): a curva pode trazer também, por quadro, "prog" (fração das letras do texto já faladas, 0 a 1) e
"pausa" (1 = silêncio no meio da fala). No treino vêm da própria fala PT (palavras da transcrição + energia); na
dublagem, do ator em inglês (fração das letras EN), o que leva a palavra PT na mesma fração do texto ao tempo da
palavra EN equivalente e copia as pausas. O v12 (3 entradas) continua igual: o codificador lê só as que conhece.

Qualidade da voz (adaptador v14): "incl" (inclinação espectral, dB: esforço), "hnr" (dB: ar, rouquidão) e "trem"
(instabilidade do tom, st: voz trêmula) por quadro, relativos à referência (treino) ou ao normal do ator (dublagem),
de scripts/treino/emocao/qualidade.py. É o que muda na raiva, no choro e no medo quando tom e volume quase não mudam.

Nível da fala (adaptador v21): "nivel" é um número só, o volume médio da fala do ator menos o normal do personagem (dB),
repetido em todos os quadros. O "db" da curva é relativo à média da própria fala e não diz se ela é calma ou forte.
"""

import types

import numpy as np
import torch
import torch.nn as nn

SUAVE_TOM, SUAVE_VOLUME = 7, 9  # quadros da média móvel (280 e 360 ms)
ESCALA = 6.0  # st e dB divididos por isto (±1 ≈ meia oitava)
SILENCIO_DB = -20.0
CARACTERISTICAS = 21  # tom, volume, presença da curva, progresso, pausa, presença do ritmo (v13: 6), esforço, hnr, tremor, presença da qualidade (v14: 10), 8 do vetor de atuação e presença dele (v19: 19), nível da fala e presença dele (v21)
EMO = 8  # v19: componentes do vetor de atuação (emotion2vec+ do ator menos o normal do personagem, PCA; v19/emo_pca.py)
ESCALA_QUALIDADE = {"incl": 6.0, "hnr": 6.0, "trem": 0.3}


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


def quadros(st, db, n, deformar=0.0, rng=None, prog=None, pausa=None, qual=None, emo=None, nivel=None) -> np.ndarray:
    """[n, CARACTERISTICAS] float32 a partir das listas por quadro (qualquer tamanho). `deformar` > 0 (treino) estica e encolhe o tempo
    aos poucos (até essa fração), para o modelo seguir o contorno sem depender do encaixe exato das sílabas; o ritmo
    (`prog`, `pausa`) não é deformado: ele é o encaixe."""
    tom = _media_movel(_preencher(st, 0.0), SUAVE_TOM)
    vol = _media_movel(_preencher([SILENCIO_DB if d is None else d for d in db], SILENCIO_DB), SUAVE_VOLUME)
    t = np.linspace(0, 1, n)
    if deformar and rng is not None:
        a = rng.uniform(-deformar, deformar)
        t = np.clip(t + a * np.sin(np.pi * t) / np.pi, 0, 1)
    origem = np.linspace(0, 1, len(tom))
    saida = np.stack([np.interp(t, origem, tom) / ESCALA, np.interp(t, origem, vol) / ESCALA, np.ones(n)], 1)
    saida = np.clip(saida, -3, 3)
    ritmo = np.zeros((n, 3))
    if prog is not None and pausa is not None and len(prog) >= 2:
        o = np.linspace(0, 1, len(prog)); t0 = np.linspace(0, 1, n)
        ritmo[:, 0] = np.clip(np.interp(t0, o, np.asarray(prog, float)), 0, 1)
        ritmo[:, 1] = np.interp(t0, o, np.asarray(pausa, float)) >= 0.5
        ritmo[:, 2] = 1.0
    elif pausa is not None and len(pausa) >= 2:  # v15: só as pausas, sem o progresso quadro a quadro (que picotou o v13)
        o = np.linspace(0, 1, len(pausa)); t0 = np.linspace(0, 1, n)
        ritmo[:, 1] = np.interp(t0, o, np.asarray(pausa, float)) >= 0.5
        ritmo[:, 2] = 1.0
    q = np.zeros((n, 4))
    if qual and all(qual.get(k) and len(qual[k]) >= 2 for k in ESCALA_QUALIDADE):
        o = np.linspace(0, 1, len(qual["incl"]))
        for c, (k, e) in enumerate(ESCALA_QUALIDADE.items()):
            v = _media_movel(_preencher(qual[k], 0.0), SUAVE_VOLUME)
            q[:, c] = np.clip(np.interp(t, o, v) / e, -3, 3)
        q[:, 3] = 1.0
    e = np.zeros((n, EMO + 1))
    if emo is not None and len(emo) >= 1 and all(len(v) == EMO for v in emo):
        # v19: um vetor por trecho igual da fala (5); entre os centros dos trechos, interpolado
        v = np.asarray(emo, float); centros = (np.arange(len(v)) + 0.5) / len(v)
        for c in range(EMO):
            e[:, c] = np.clip(np.interp(t, centros, v[:, c]), -3, 3)
        e[:, EMO] = 1.0
    v = np.zeros((n, 2))
    if nivel is not None:
        v[:, 0], v[:, 1] = np.clip(float(nivel) / ESCALA, -3, 3), 1.0
    return np.concatenate([saida, ritmo, q, e, v], 1).astype(np.float32)


class Codificador(nn.Module):
    def __init__(self, oculto: int, largura: int = 64, entradas: int = 3):
        super().__init__()
        self.entradas = entradas
        self.conv = nn.Conv1d(entradas, largura, 5, padding=2, bias=False)
        self.saida = nn.Linear(largura, oculto, bias=False)
        nn.init.zeros_(self.saida.weight)  # começa sem mudar nada: o v10 de partida fica igual no passo 0

    def forward(self, x):  # [B, T, >= entradas] -> [B, T, oculto]
        x = x[..., : self.entradas]
        return self.saida(torch.nn.functional.silu(self.conv(x.transpose(1, 2)).transpose(1, 2)))


NOME = "lora_curva"  # nome do módulo no modelo; lora.parametros salva os pesos dele junto com os do LoRA


def instalar(modelo: nn.Module, entradas: int = 3) -> Codificador:
    """Põe o codificador no modelo e troca `_prepare_embed_inputs` desta instância. Curvas por pedido:
    - treino: `modelo._curvas` = lista (uma por linha do lote) de tensores [N, 3] ou None, nas últimas N posições de
      áudio da linha (o alvo; a referência vem antes);
    - geração: `modelo._curva_geracao` = tensor [N, 3] ou None; o lote do CFG tem as linhas com condição na primeira
      metade e as sem condição (só o alvo) na segunda, então o alvo da linha i tem o tamanho da linha B+i. A curva é
      condição: as linhas sem condição ficam sem ela (o CFG amplia o efeito).
    entradas: 3 (v12: tom, volume, presença), 6 (v13: + progresso, pausa, presença do ritmo) ou 10 (v14: + esforço,
    hnr, tremor, presença da qualidade)."""
    oculto = modelo.get_input_embeddings().weight.shape[1]
    dispositivo = next(modelo.parameters()).device
    cod = Codificador(oculto, entradas=entradas).to(dispositivo)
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
        for c in linhas:  # curva com menos colunas (v12): o resto fica zero
            if c is not None and c.shape[1] < CARACTERISTICAS:
                linhas = [None if d is None else torch.nn.functional.pad(d, (0, CARACTERISTICAS - d.shape[1])) for d in linhas]
                break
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


def ampliar(pesos: dict, entradas: int = CARACTERISTICAS) -> dict:
    """Pesos de um codificador v12 (3 entradas) para `entradas`: as colunas novas da conv começam em zero, então no passo
    0 o modelo sai igual ao v12."""
    chave = f"{NOME}.conv.weight"
    w = pesos.get(chave)
    if w is not None and w.shape[1] < entradas:
        novo = torch.zeros(w.shape[0], entradas, w.shape[2], dtype=w.dtype)
        novo[:, : w.shape[1]] = w
        pesos = {**pesos, chave: novo}
    return pesos
