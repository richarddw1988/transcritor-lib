"""O emotion2vec+ large acerta a emoção? Mede nas bases de emoção com rótulo de atores: emoUERJ (português, CC BY 4.0) e
CREMA-D (inglês, ODbL/DbCL), baixadas em dados/conjuntos/emocao (ver o LEIAME de lá). Sem treino: a classe prevista é a
de maior pontuação entre as emoções que a base tem (e também entre as 9 do modelo, para ver o "neutral/other" engolindo
tudo). Saída: acerto por classe, acerto equilibrado, matriz de confusão e o acerto por ator (o modelo não viu essas bases;
o "por ator" mostra quanto varia de uma voz para outra).

Na imagem do separador, só CPU (não disputa a GPU):
  docker run --rm -v emocao-cache:/root/.cache -v F:\\Projeto\\transcritor-lib\\dados\\conjuntos\\emocao:/b \
    -v F:\\Projeto\\transcritor-lib\\scripts\\treino\\emocao:/s:ro --entrypoint bash transcritor/separador:demucs-4.0.1 \
    -c "pip install -q funasr && python /s/avaliar_bases.py /b emouerj crema-d"
As pontuações ficam em /b/<base>/emotion2vec.json (rodar de novo só refaz o resumo).
"""
import glob
import json
import os
import re
import sys

import numpy as np

# Conferidos por conferir_bases.py (2026-12-05): áudio mudo e pares idênticos com rótulos diferentes.
DESCARTE = {"1076_MTI_SAD_XX.wav", "1006_TIE_HAP_XX.wav", "1006_TIE_NEU_XX.wav", "1013_WSI_DIS_XX.wav", "1013_WSI_SAD_XX.wav",
            "1017_IWW_ANG_XX.wav", "1017_IWW_FEA_XX.wav"}
CLASSES = ["angry", "disgusted", "fearful", "happy", "neutral", "other", "sad", "surprised", "unknown"]


def rotulos(base: str, pasta: str) -> list[tuple[str, str, str]]:
    """(caminho, emoção no vocabulário do emotion2vec, ator)."""
    saida = []
    if base == "emouerj":
        mapa = {"a": "angry", "h": "happy", "n": "neutral", "s": "sad"}
        for p in sorted(glob.glob(os.path.join(pasta, "emoUERJ", "*.wav"))):
            m = re.match(r"([mw]\d+)([ahns])\d+\.wav", os.path.basename(p))
            if m:
                saida.append((p, mapa[m.group(2)], m.group(1)))
    elif base == "crema-d":
        mapa = {"ANG": "angry", "DIS": "disgusted", "FEA": "fearful", "HAP": "happy", "NEU": "neutral", "SAD": "sad"}
        for p in sorted(glob.glob(os.path.join(pasta, "repo", "AudioWAV", "*.wav"))):
            partes = os.path.basename(p)[:-4].split("_")
            if len(partes) == 4 and partes[2] in mapa and os.path.basename(p) not in DESCARTE:
                saida.append((p, mapa[partes[2]], partes[0]))
    return saida


def pontuar(itens, cache):
    pont = json.load(open(cache, encoding="utf-8")) if os.path.exists(cache) else {}
    faltam = [p for p, _, _ in itens if os.path.basename(p) not in pont]
    if faltam:
        import librosa
        from funasr import AutoModel
        modelo = AutoModel(model="emotion2vec/emotion2vec_plus_large", hub="hf", disable_update=True)
        for n, p in enumerate(faltam):
            x, _ = librosa.load(p, sr=16000, mono=True)
            r = modelo.generate(x.astype(np.float32), granularity="utterance", extract_embedding=False, disable_pbar=True)[0]
            pont[os.path.basename(p)] = {l.split("/")[-1]: round(float(s), 4) for l, s in zip(r["labels"], r["scores"])}
            if n % 200 == 0:
                json.dump(pont, open(cache, "w", encoding="utf-8"))
                print(f"  {n}/{len(faltam)}", flush=True)
        json.dump(pont, open(cache, "w", encoding="utf-8"))
    return pont


def resumo(base, itens, pont):
    presentes = sorted({e for _, e, _ in itens})
    y = [e for _, e, _ in itens]
    restr = [max(presentes, key=lambda c: pont[os.path.basename(p)].get(c, 0)) for p, _, _ in itens]
    livre = [max(CLASSES, key=lambda c: pont[os.path.basename(p)].get(c, 0)) for p, _, _ in itens]
    atores = [a for _, _, a in itens]
    out = {"base": base, "falas": len(itens), "classes": presentes}
    for nome, pred in (("entre_as_da_base", restr), ("entre_as_9", livre)):
        por = {c: round(float(np.mean([p == c for p, t in zip(pred, y) if t == c])), 3) for c in presentes}
        conf = {c: {k: sum(1 for p, t in zip(pred, y) if t == c and p == k) for k in (presentes if nome == "entre_as_da_base" else CLASSES)} for c in presentes}
        conf = {c: {k: v for k, v in linha.items() if v} for c, linha in conf.items()}
        por_ator = {}
        for a in sorted(set(atores)):
            sel = [i for i, x in enumerate(atores) if x == a]
            por_ator[a] = float(np.mean([np.mean([pred[i] == y[i] for i in sel if y[i] == c]) for c in presentes
                                         if any(y[i] == c for i in sel)]))
        v = np.array(list(por_ator.values()))
        out[nome] = {"acerto": round(float(np.mean([p == t for p, t in zip(pred, y)])), 3),
                     "acerto_equilibrado": round(float(np.mean(list(por.values()))), 3), "por_classe": por, "confusao": conf,
                     "por_ator": {"media": round(float(v.mean()), 3), "menor": round(float(v.min()), 3),
                                  "maior": round(float(v.max()), 3), "atores": len(v)}}
    return out


if __name__ == "__main__":
    raiz = sys.argv[1]
    resultado = {}
    for base in sys.argv[2:]:
        itens = rotulos(base, os.path.join(raiz, base))
        print(f"{base}: {len(itens)} falas", flush=True)
        pont = pontuar(itens, os.path.join(raiz, base, "emotion2vec.json"))
        resultado[base] = resumo(base, itens, pont)
        print(json.dumps(resultado[base], ensure_ascii=False, indent=1), flush=True)
        votos = os.path.join(raiz, base, "repo", "processedResults", "summaryTable.csv")
        if base == "crema-d" and os.path.exists(votos):
            # só as falas em que os ouvintes (só áudio) votaram na emoção pedida ao ator
            import csv
            letra = {"angry": "A", "disgusted": "D", "fearful": "F", "happy": "H", "neutral": "N", "sad": "S"}
            v = {r["FileName"]: r["VoiceVote"] for r in csv.DictReader(open(votos, encoding="utf-8"))}
            claras = [(p, e, a) for p, e, a in itens if v.get(os.path.basename(p)[:-4]) == letra[e]]
            resultado[base + " (ouvintes concordam)"] = resumo(base, claras, pont)
            print(json.dumps(resultado[base + " (ouvintes concordam)"], ensure_ascii=False, indent=1), flush=True)
    json.dump(resultado, open(os.path.join(raiz, "resultado_emotion2vec.json"), "w", encoding="utf-8"), ensure_ascii=False, indent=1)
