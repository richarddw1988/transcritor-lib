"""Frases rotuladas pergunta/afirmação pela legenda SDH em inglês e medidas do tom do fim na voz separada do ator.

Pergunta sem "?" na transcrição (2026-12-04, v34 do Malcolm, 0:21 "You've been stealing money from the church"): o
Whisper põe ponto, a legenda tem "?" e o ator sobe +6 semitons no fim. A legenda SDH marca a pergunta de graça: cada
item com uma frase só (sem diálogo "-", sem [som], sem ♪) que termina em "?" é pergunta; em "." ou "!", afirmação.

  python preparar.py <pasta com sdh/<título>.srt e voz/<título>.wav (16 kHz)> <saída.json> [títulos a deixar de fora...]
Usa dados/treinos/deteccao/risada (vozes separadas e legendas da detecção de risada). Só numpy.
"""
import glob
import json
import os
import re
import sys
import wave

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import tom  # noqa: E402

MARGEM = 0.1
INTERROGATIVAS = {"do", "does", "did", "are", "is", "was", "were", "am", "can", "could", "will", "would", "have", "has", "had",
                  "should", "shall", "may", "might", "must", "what", "why", "how", "where", "who", "whom", "whose", "when",
                  "which", "isn't", "aren't", "don't", "doesn't", "didn't", "won't", "wouldn't", "can't", "couldn't",
                  "haven't", "hasn't", "shouldn't", "wasn't", "weren't"}


def tempo(t):
    h, m, s = t.replace(",", ".").split(":")
    return int(h) * 3600 + int(m) * 60 + float(s)


def itens(srt):
    blocos = re.split(r"\r?\n\r?\n", open(srt, encoding="utf-8-sig", errors="replace").read().strip())
    for b in blocos:
        linhas = b.splitlines()
        if len(linhas) < 3 or "-->" not in linhas[1]:
            continue
        a, z = (tempo(p.strip().split()[0]) for p in linhas[1].split("-->"))
        texto = " ".join(linhas[2:])
        yield a, z, texto


def limpar(texto):
    """Texto de uma frase só, ou nulo (diálogo, som, canto, várias frases)."""
    if "♪" in texto or re.match(r"\s*-", texto) or " -" in texto:
        return None
    t = re.sub(r"<[^>]+>|\{[^}]+\}", "", texto)
    t = re.sub(r"\[[^\]]*\]|\([^)]*\)", "", t)
    t = re.sub(r"^[A-Z][A-Z .'-]+:\s*", "", t.strip()).strip()
    # Começo minúsculo é o resto de uma frase do item anterior: o tempo do item não pega a frase inteira.
    if len(t.split()) < 2 or not t[0].isupper() or not t.endswith(("?", ".", "!")) or t.endswith("..."):
        return None
    if re.search(r"[.?!]\s+\S", t[:-1]):
        return None
    return t


ETIQUETAS = {"okay", "ok", "right", "huh", "yeah", "eh", "no", "yes"}


def interrogativa(texto):
    """A frase tem cara de pergunta pelo texto (o Whisper costuma pôr "?" nessas): começa um trecho entre vírgulas com
    verbo auxiliar ou pronome interrogativo ("Hey, Malcolm, can he...") ou termina em etiqueta ("..., okay?")."""
    trechos = [t.split() for t in texto.lower().split(",") if t.split()]
    primeiras = {re.sub(r"[^\w']", "", t[0]) for t in trechos}
    ultima = re.sub(r"[^\w']", "", trechos[-1][-1]) if len(trechos) > 1 and len(trechos[-1]) == 1 else ""
    return bool(primeiras & INTERROGATIVAS) or ultima in ETIQUETAS


def ler(wav):
    with wave.open(wav) as w:
        assert w.getsampwidth() == 2 and w.getnchannels() == 1
        return np.frombuffer(w.readframes(w.getnframes()), np.int16).astype(np.float32) / 32768, w.getframerate()


def main():
    pasta, saida, fora = sys.argv[1], sys.argv[2], set(sys.argv[3:])
    linhas = []
    for srt in sorted(glob.glob(os.path.join(pasta, "sdh", "*.srt"))):
        nome = os.path.basename(srt)[:-4]
        wav = os.path.join(pasta, "voz", nome + ".wav")
        if nome in fora or "_TESTE" in nome or not os.path.exists(wav):
            continue
        x, taxa = ler(wav)
        n = 0
        for a, z, bruto in itens(srt):
            t = limpar(bruto)
            if t is None:
                continue
            trecho = x[int(max(0, a - MARGEM) * taxa):int(z * taxa)]
            tempos, tons = tom.contorno(trecho, taxa)
            m = tom.medidas(tempos, tons)
            if m is None:
                continue
            # "fim" é a medida do tom (tom.medidas); o fim do item da legenda vai em "fim_legenda". Até 2026-12-04 os dois
            # tinham o mesmo nome e o do tom apagava o da legenda (o detector.py da 1ª tentativa recortou a janela errada).
            linhas.append({"titulo": nome, "inicio": round(a, 2), "fim_legenda": round(z, 2), "texto": t, "pergunta": t.endswith("?"),
                           "interrogativa": interrogativa(t), **{k: round(v, 2) for k, v in m.items()},
                           "forma": [round(v, 2) for v in tom.forma(tempos, tons)],
                           "duracao_voz": round(float(tempos[-1] - tempos[0]), 2)})
            n += 1
        print(nome, n, flush=True)
    json.dump(linhas, open(saida, "w", encoding="utf-8"), ensure_ascii=False, indent=0)
    print("frases", len(linhas), "perguntas", sum(l["pergunta"] for l in linhas))


if __name__ == "__main__":
    main()
