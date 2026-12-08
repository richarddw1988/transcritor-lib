"""Detector de pergunta pelo áudio, 2ª tentativa (2026-12-04): a 1ª (tom.py/treinar.py, detector.py) deu AUC 0,47–0,65.

Mudanças, uma por suspeita da 1ª:
  1. O fim da frase pelo tempo das palavras do Whisper (Speaches, palavra a palavra) no trecho da legenda, e não pela
     ponta da legenda nem pela energia: a legenda erra a ponta em até 1 s.
  2. Um codificador de fala já treinado (emotion2vec+ large, o mesmo do rótulo de emoção; volume `emocao-cache`), com
     uma camada pequena por cima, em vez de rede do zero com 773 perguntas.
  3. Só as frases sem cara de pergunta pelo texto (preparar.py, "interrogativa"): nas outras o texto em inglês já basta
     (81% delas têm "?" na legenda). O áudio é para as que o Whisper deixa com ponto.

Etapas (na imagem do separador com o funasr; /pergunta = dados/treinos/deteccao/pergunta, /risada = dados/treinos/deteccao/risada):
  python v2.py amostrar  /pergunta/frases2.json /pergunta/v2/amostra.json
  python v2.py alinhar   /risada /pergunta/v2/amostra.json /pergunta/v2/alinhada.json      (Speaches no ar)
  python v2.py atributos /risada /pergunta/v2/alinhada.json /pergunta/v2/atributos.npz      (emotion2vec)
  python v2.py treinar   /pergunta/v2/atributos.npz /pergunta/v2/metricas.json
Teste: 8ª e 9ª temporadas de HIMYM e os títulos que não são HIMYM, fora do treino (como na 1ª).
"""
import io
import json
import os
import random
import sys
import time
import urllib.request
import uuid
import wave

import numpy as np

TAXA = 16000
MARGEM = 0.6
ANTES, DEPOIS, FINAL = 1.2, 0.2, 0.4
AFIRMACOES_POR_PERGUNTA = 3
GRUPO, SILENCIO = 40, 2.0
PRECISAO_ALVO = 0.8
# Afirmações por pergunta nas frases sem cara de pergunta de frases2.json (34.051 / 3.226).
AFIRMACOES_REAIS = 10.56
SPEACHES = os.environ.get("SPEACHES_URL", "http://host.docker.internal:8000")
MODELO_ASR = "Systran/faster-whisper-large-v3"


def teste(titulo):
    return titulo.startswith(("himym_s08", "himym_s09")) or not titulo.startswith("himym")


def ler(caminho):
    with wave.open(caminho) as w:
        assert w.getframerate() == TAXA
        return np.frombuffer(w.readframes(w.getnframes()), np.int16).astype(np.float32) / 32768


def amostrar(frases, saida):
    linhas = [l for l in json.load(open(frases, encoding="utf-8")) if not l["interrogativa"]]
    perguntas = [l for l in linhas if l["pergunta"]]
    afirmacoes = [l for l in linhas if not l["pergunta"]]
    random.Random(0).shuffle(afirmacoes)
    escolhidas = perguntas + afirmacoes[:AFIRMACOES_POR_PERGUNTA * len(perguntas)]
    escolhidas.sort(key=lambda l: (l["titulo"], l["inicio"]))
    os.makedirs(os.path.dirname(saida), exist_ok=True)
    json.dump([{"titulo": l["titulo"], "inicio": l["inicio"], "fim": l["fim_legenda"], "texto": l["texto"],
               "pergunta": l["pergunta"]} for l in escolhidas if 0.3 < l["fim_legenda"] - l["inicio"] < 10],
              open(saida, "w", encoding="utf-8"), ensure_ascii=False)
    print("frases", len(escolhidas), "perguntas", len(perguntas), "afirmações no total", len(afirmacoes), flush=True)


def transcrever(x):
    o = io.BytesIO()
    with wave.open(o, "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(TAXA)
        w.writeframes((np.clip(x, -1, 1) * 32767).astype(np.int16).tobytes())
    limite = uuid.uuid4().hex
    partes = [f'--{limite}\r\nContent-Disposition: form-data; name="{k}"\r\n\r\n{v}\r\n'.encode()
              for k, v in (("model", MODELO_ASR), ("language", "en"), ("response_format", "verbose_json"),
                           ("timestamp_granularities[]", "word"))]
    partes.append(f'--{limite}\r\nContent-Disposition: form-data; name="file"; filename="a.wav"\r\n'
                  f'Content-Type: audio/wav\r\n\r\n'.encode() + o.getvalue() + b"\r\n")
    partes.append(f"--{limite}--\r\n".encode())
    pedido = urllib.request.Request(f"{SPEACHES}/v1/audio/transcriptions", b"".join(partes),
                                    {"Content-Type": f"multipart/form-data; boundary={limite}"})
    return json.loads(urllib.request.urlopen(pedido, timeout=300).read())


def palavras(texto):
    return ["".join(c for c in p.lower() if c.isalnum() or c == "'") for p in texto.split()]


def alinhar(pasta_risada, amostra, saida):
    """Fim da última palavra da legenda no Whisper: a última palavra transcrita que bate com a última da legenda;
    sem ela, a última palavra transcrita. Um pedido por grupo de até GRUPO trechos do mesmo título, emendados com
    SILENCIO s de silêncio (um pedido por trecho levava 3,4 s cada: 12 h). Retoma de onde parou (grava a cada título)."""
    linhas = json.load(open(amostra, encoding="utf-8"))
    feitas = set()
    resultado = []
    if os.path.exists(saida):
        resultado = json.load(open(saida, encoding="utf-8"))
        feitas = {(l["titulo"], l["inicio"]) for l in resultado}
    t0 = time.time()
    titulos = sorted({l["titulo"] for l in linhas})
    for titulo in titulos:
        delas = [l for l in linhas if l["titulo"] == titulo and (l["titulo"], l["inicio"]) not in feitas]
        if not delas:
            continue
        audio = ler(os.path.join(pasta_risada, "voz", titulo + ".wav"))
        for g in range(0, len(delas), GRUPO):
            grupo, pedacos, posicoes, pos = delas[g:g + GRUPO], [], [], 0.0
            for l in grupo:
                a = max(0.0, l["inicio"] - MARGEM)
                x = audio[int(a * TAXA):int((l["fim"] + MARGEM) * TAXA)]
                pedacos += [x, np.zeros(int(SILENCIO * TAXA), np.float32)]
                posicoes.append((pos, pos + len(x) / TAXA, a))
                pos += len(x) / TAXA + SILENCIO
            try:
                r = transcrever(np.concatenate(pedacos))
            except Exception as e:  # noqa: BLE001
                print("falhou", titulo, g, e, flush=True)
                continue
            for l, (de, ate, a) in zip(grupo, posicoes):
                ditas = [(palavras(p["word"])[0] if palavras(p["word"]) else "", a + p["start"] - de, a + p["end"] - de)
                         for p in r.get("words") or [] if de - 0.05 <= p["start"] < ate]
                ultima = palavras(l["texto"])[-1]
                casadas = [d for d in ditas if d[0] == ultima]
                fim = casadas[-1][2] if casadas else (ditas[-1][2] if ditas else None)
                resultado.append({**l, "fim_voz": None if fim is None else round(min(fim, a + ate - de), 3),
                                  "casou": bool(casadas), "transcrito": " ".join(d[0] for d in ditas)})
        json.dump(resultado, open(saida, "w", encoding="utf-8"), ensure_ascii=False)
        print(f"{titulo}: {len(resultado)}/{len(linhas)} em {time.time() - t0:.0f} s", flush=True)
    print("alinhadas", sum(l["fim_voz"] is not None for l in resultado), "casadas", sum(l["casou"] for l in resultado),
          "de", len(resultado), flush=True)


def atributos(pasta_risada, alinhada, saida):
    """emotion2vec+ large quadro a quadro (50 por s) na janela [fim − 1,2 s, fim + 0,2 s]: média da janela e média dos
    últimos 0,4 s até o fim da voz (2 × 1024)."""
    from funasr import AutoModel
    import tempfile
    modelo = AutoModel(model="emotion2vec/emotion2vec_plus_large", hub="hf", disable_update=True)
    linhas = sorted([l for l in json.load(open(alinhada, encoding="utf-8")) if l["fim_voz"] is not None and l["casou"]],
                    key=lambda l: l["titulo"])
    X, y, titulos, atual, audio, t0 = [], [], [], None, None, time.time()
    pasta_tmp = tempfile.mkdtemp()
    for n, l in enumerate(linhas):
        if l["titulo"] != atual:
            atual, audio = l["titulo"], ler(os.path.join(pasta_risada, "voz", l["titulo"] + ".wav"))
        b = l["fim_voz"]
        trecho = audio[int(max(0, b - ANTES) * TAXA):int((b + DEPOIS) * TAXA)]
        if len(trecho) < int((ANTES + DEPOIS) * TAXA * 0.9):
            continue
        r = modelo.generate(trecho, granularity="frame", extract_embedding=True, disable_pbar=True,
                            output_dir=pasta_tmp)[0]
        q = np.asarray(r["feats"], np.float32)  # (quadros, 1024)
        fim_q = max(1, int(round(min(ANTES, b) * 50)))
        ultimos = q[max(0, fim_q - int(FINAL * 50)):fim_q]
        X.append(np.concatenate([q.mean(0), ultimos.mean(0)]).astype(np.float16))
        y.append(float(l["pergunta"]))
        titulos.append(l["titulo"])
        if n % 1000 == 0:
            print(f"{n}/{len(linhas)} em {time.time() - t0:.0f} s", flush=True)
    np.savez(saida, X=np.stack(X), y=np.array(y, np.float32), titulos=np.array(titulos))
    print("janelas", len(y), "perguntas", int(sum(y)), flush=True)


def auc(p, y):
    ordem = np.argsort(p)
    r = np.empty(len(p))
    r[ordem] = np.arange(1, len(p) + 1)
    n1, n0 = y.sum(), len(y) - y.sum()
    return float((r[y == 1].sum() - n1 * (n1 + 1) / 2) / (n1 * n0))


def ponto(p, y, peso_afirmacao):
    """Menor limiar com precisão ≥ alvo, com as afirmações pesadas de volta à proporção real (a amostra tem
    AFIRMACOES_POR_PERGUNTA por pergunta; na legenda, AFIRMACOES_REAIS nas frases sem cara de pergunta)."""
    for t in np.arange(0.5, 0.995, 0.005):
        sim = p >= t
        vp, fp = (sim & (y == 1)).sum(), (sim & (y == 0)).sum() * peso_afirmacao
        if vp >= 10 and vp / (vp + fp) >= PRECISAO_ALVO:
            return {"limiar": round(float(t), 3), "precisao": round(float(vp / (vp + fp)), 3),
                    "revocacao": round(float(vp / (y == 1).sum()), 3), "marcadas": int(sim.sum())}
    return None


def treinar(atributos_npz, saida):
    import torch
    import torch.nn as nn
    z = np.load(atributos_npz)
    X, y, titulos = z["X"].astype(np.float32), z["y"], z["titulos"]
    eh_teste = np.array([teste(t) for t in titulos])
    tr_todo = np.flatnonzero(~eh_teste)
    np.random.default_rng(0).shuffle(tr_todo)
    corte = int(len(tr_todo) * 0.85)
    tr, va, te = tr_todo[:corte], tr_todo[corte:], np.flatnonzero(eh_teste)
    media, desvio = X[tr].mean(0), X[tr].std(0) + 1e-6
    Xn = torch.from_numpy((X - media) / desvio)
    yt = torch.from_numpy(y)
    peso_afirmacao = AFIRMACOES_REAIS / AFIRMACOES_POR_PERGUNTA
    resultado = {"janelas_treino": int(len(tr)), "perguntas_treino": int(y[tr].sum()), "modelos": {}}
    for nome, oculta, l2 in (("logistica", 0, 1e-2), ("logistica_forte", 0, 1e-1), ("mlp64", 64, 1e-3)):
        torch.manual_seed(0)
        m = nn.Linear(X.shape[1], 1) if not oculta else nn.Sequential(
            nn.Dropout(0.3), nn.Linear(X.shape[1], oculta), nn.ReLU(), nn.Dropout(0.3), nn.Linear(oculta, 1))
        opt = torch.optim.AdamW(m.parameters(), lr=1e-3, weight_decay=l2)
        perda = nn.BCEWithLogitsLoss(pos_weight=torch.tensor(float((y[tr] == 0).sum() / max(1, (y[tr] == 1).sum()))))

        def prever(idx):
            m.eval()
            with torch.no_grad():
                return torch.sigmoid(m(Xn[idx]).squeeze(-1)).numpy()

        melhor, estado = -1.0, None
        for ep in range(40):
            m.train()
            ordem = np.random.default_rng(ep).permutation(tr)
            for k in range(0, len(tr), 256):
                b = ordem[k:k + 256]
                l = perda(m(Xn[b]).squeeze(-1), yt[b])
                opt.zero_grad()
                l.backward()
                opt.step()
            a = auc(prever(va), y[va])
            if a > melhor:
                melhor, estado = a, {k: v.clone() for k, v in m.state_dict().items()}
        m.load_state_dict(estado)
        r = {"auc_validacao": round(melhor, 3), "teste": {}}
        for grupo, filtro in (("himym_s08_s09", lambda t: t.startswith(("himym_s08", "himym_s09"))),
                              ("outros_titulos", lambda t: not t.startswith("himym"))):
            idx = np.array([i for i in te if filtro(titulos[i])])
            p = prever(idx)
            r["teste"][grupo] = {"janelas": int(len(idx)), "perguntas": int(y[idx].sum()), "auc": round(auc(p, y[idx]), 3),
                                 "ponto": ponto(p, y[idx], peso_afirmacao)}
        resultado["modelos"][nome] = r
        print(nome, json.dumps(r), flush=True)
    json.dump(resultado, open(saida, "w"), indent=1)


if __name__ == "__main__":
    {"amostrar": lambda: amostrar(*sys.argv[2:4]), "alinhar": lambda: alinhar(*sys.argv[2:5]),
     "atributos": lambda: atributos(*sys.argv[2:5]), "treinar": lambda: treinar(*sys.argv[2:4])}[sys.argv[1]]()
