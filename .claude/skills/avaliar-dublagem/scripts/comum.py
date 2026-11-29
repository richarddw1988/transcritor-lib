"""Funções comuns às medidas da dublagem: legenda, PCM, janelas de fala."""
import json
import re

import numpy as np

TAXA = 16000


def tempo(s):
    h, m, r = s.split(":")
    return int(h) * 3600 + int(m) * 60 + float(r.replace(",", "."))


def legenda(arquivo, ate=None):
    """Lista (inicio, fim, texto cru) da legenda SRT."""
    itens = []
    for bloco in re.split(r"\r?\n\r?\n", open(arquivo, encoding="utf-8-sig", errors="replace").read()):
        linhas = bloco.strip().splitlines()
        if len(linhas) >= 3 and "-->" in linhas[1]:
            a, b = linhas[1].split(" --> ")
            a, b = tempo(a.strip().split()[0]), tempo(b.strip().split()[0])
            if ate is None or a < ate:
                itens.append((a, b, " / ".join(linhas[2:])))
    return itens


def pcm(arquivo):
    """PCM 16 bits mono 16 kHz em float."""
    return np.fromfile(arquivo, np.int16).astype(np.float32) / 32768


def relatorio(arquivo):
    """Falas do relatório da dublagem (<saida>.dublagem.json) ou frases de um JSON da lib (texto = tradução se houver)."""
    d = json.load(open(arquivo, encoding="utf-8"))
    if isinstance(d, list):
        return d
    return [dict(f, texto=f.get("traducao") or f["texto"]) for f in d["frases"]]
