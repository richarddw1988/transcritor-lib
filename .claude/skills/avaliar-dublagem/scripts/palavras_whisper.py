"""Palavras ditas em cada trecho de voz, com os tempos, pelo Whisper (faster-whisper, na CPU), para a nota por palavra.

Roda dentro da imagem do Speaches, sem GPU; quem chama é o juiz_emocao.py (--palavras):
  docker run --rm -v <raiz>:/r:ro -v <pasta da saída>:/o -v transcritor_hf-cache-speaches:/home/ubuntu/.cache/huggingface/hub:ro
    --entrypoint /home/ubuntu/speaches/.venv/bin/python transcritor/speaches:0.8.3-descarregar
    /r/.claude/skills/avaliar-dublagem/scripts/palavras_whisper.py /o/LISTA.txt /o/SAIDA.json
LISTA.txt: "chave<TAB>arquivo (relativo à raiz; .pcm = 16 kHz mono)<TAB>inicio<TAB>fim<TAB>idioma". SAIDA.json: {chave:
[[palavra, inicio, fim], ...]}, em segundos dentro do trecho. Chave que já está na saída não é medida de novo.
Os trechos vão de até 28 s por vez, separados por 0,8 s de silêncio: o Whisper sempre gasta uma janela de 30 s.
Variáveis: MODELO (padrão Systran/faster-whisper-small; o large-v3 leva 4,5x mais e muda pouco) e FIOS (padrão 4).
"""
import json
import os
import sys
import time

import numpy as np
from faster_whisper import WhisperModel, decode_audio

SR, FOLGA, JANELA = 16000, 0.8, 28.0


def ler(arq, ini, fim):
    arq = os.path.join("/r", arq)
    if not arq.endswith(".pcm"):
        return decode_audio(arq, sampling_rate=SR)[int(ini * SR):int(fim * SR) if fim else None]
    m = np.memmap(arq, dtype=np.int16, mode="r")
    return np.asarray(m[int(ini * SR):int(fim * SR)], np.float32) / 32768


def lotes(itens):
    """Trechos do mesmo idioma, na ordem da lista, até encher a janela."""
    for idioma in sorted({i[4] for i in itens}):
        lote, dur = [], 0.0
        for k, arq, ini, fim, _ in (i for i in itens if i[4] == idioma):
            d = fim - ini + FOLGA
            if lote and dur + d > JANELA:
                yield idioma, lote
                lote, dur = [], 0.0
            lote.append((k, arq, ini, fim))
            dur += d
        if lote:
            yield idioma, lote


def main():
    lista, saida = sys.argv[1], sys.argv[2]
    res = json.load(open(saida, encoding="utf-8")) if os.path.exists(saida) else {}
    itens = []
    for linha in open(lista, encoding="utf-8"):
        p = linha.rstrip("\n").split("\t")
        if p[0] not in res:
            a, z = float(p[2]), float(p[3]) if p[3] else None
            itens.append((p[0], p[1], a, z if z else a + len(ler(p[1], a, None)) / SR, p[4]))
    if not itens:
        return
    modelo = WhisperModel(os.environ.get("MODELO", "Systran/faster-whisper-small"), device="cpu", compute_type="int8",
                          cpu_threads=int(os.environ.get("FIOS", "4")), local_files_only=True)
    t0, todos = time.time(), list(lotes(itens))
    for n, (idioma, lote) in enumerate(todos):
        partes, inicios, pos = [], [], 0.0
        for _, arq, ini, fim in lote:
            x = ler(arq, ini, fim)
            x = x * min(20.0, 0.5 / (np.abs(x).max() + 1e-6))  # a fala baixa não pode sumir ao lado da gritada
            partes += [x, np.zeros(int(FOLGA * SR), np.float32)]
            inicios.append((pos, pos + len(x) / SR))
            pos += len(x) / SR + FOLGA
        segs, _ = modelo.transcribe(np.concatenate(partes), language=idioma, beam_size=2, word_timestamps=True,
                                    condition_on_previous_text=False, temperature=0.0)
        achadas = [[] for _ in lote]
        for w in (w for s in segs for w in (s.words or [])):
            meio = (w.start + w.end) / 2
            for j, (a, z) in enumerate(inicios):
                if a - 0.2 <= meio <= z + 0.2:
                    i, f = max(0.0, w.start - a), min(z - a, w.end - a)
                    if f > i:
                        achadas[j].append([w.word.strip(), round(i, 2), round(f, 2)])
                    break
        for (k, *_), ws in zip(lote, achadas):
            res[k] = ws
        if n % 10 == 0 or n == len(todos) - 1:
            json.dump(res, open(saida, "w", encoding="utf-8"), ensure_ascii=False)
            print(f"{n + 1}/{len(todos)} lotes, {time.time() - t0:.0f} s", flush=True)


if __name__ == "__main__":
    main()
