"""Detector de pergunta pelo áudio do fim da frase (2026-12-04): a mesma rede pequena do detector de risada
(scripts/treino/risada/risada.py: log-mel de 64 bandas em 0,96 s → 4 blocos conv → probabilidade), que a lib já roda em C#
(DetectorRisada.cs), treinada com o fim de cada frase da legenda SDH em inglês rotulada por preparar.py.

O tom sozinho (tom.py, regressão logística) deu AUC 0,61–0,65 nos títulos de fora: não serve. A rede ouve o fim inteiro
(tom, volume, timbre, o "hm?"), não só o contorno.

Janela: os 0,96 s que terminam 0,1 s depois do fim da voz na linha da legenda (último quadro de 10 ms a até 25 dB do mais
forte da linha). Só frases sem cara de pergunta pelo texto (preparar.py, "interrogativa"): é nelas que o Whisper deixa o
ponto. Teste: 8ª e 9ª temporadas de HIMYM e os títulos que não são HIMYM, fora do treino.

uso (na imagem do medidor, torch e torchaudio; /risada = dados/treinos/deteccao/risada, /dados = dados/treinos/deteccao/pergunta):
  python detector.py preparar /risada /dados/frases2.json /dados/janelas.npz
  python detector.py treinar /dados/janelas.npz /dados/detector
"""
import json
import os
import sys
import time
import wave

import numpy as np
import torch
import torch.nn as nn

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "risada"))
import risada as R  # noqa: E402

DEPOIS = 0.1
QUEDA_DB = 25
PRECISAO_ALVO = 0.8


def teste(titulo):
    return titulo.startswith(("himym_s08", "himym_s09")) or not titulo.startswith("himym")


def ler(caminho):
    with wave.open(caminho) as w:
        return np.frombuffer(w.readframes(w.getnframes()), np.int16).astype(np.float32) / 32768


def fim_da_voz(x, a, z):
    q = int(0.01 * R.TAXA)
    t = x[int(a * R.TAXA):int(z * R.TAXA)]
    n = len(t) // q
    if n < 5:
        return None
    db = 10 * np.log10((t[:n * q].reshape(n, q) ** 2).mean(1) + 1e-10)
    vivos = np.flatnonzero(db >= db.max() - QUEDA_DB)
    return a + (vivos[-1] + 1) * 0.01


def preparar(pasta_risada, frases, saida):
    linhas = [l for l in json.load(open(frases, encoding="utf-8")) if not l["interrogativa"]]
    n = int(R.JANELA * R.TAXA)
    X, y, titulos = [], [], []
    atual, audio = None, None
    for l in sorted(linhas, key=lambda l: l["titulo"]):
        if l["titulo"] != atual:
            atual, audio = l["titulo"], ler(os.path.join(pasta_risada, "voz", l["titulo"] + ".wav"))
        fim = fim_da_voz(audio, l["inicio"], l["fim_legenda"])
        if fim is None:
            continue
        b = int((fim + DEPOIS) * R.TAXA)
        trecho = audio[max(0, b - n):b]
        if len(trecho) < n:
            continue
        X.append(R.logmel(trecho).numpy().astype(np.float16))
        y.append(float(l["pergunta"]))
        titulos.append(l["titulo"])
    np.savez(saida, X=np.stack(X), y=np.array(y, np.float32), titulos=np.array(titulos))
    print("janelas", len(y), "perguntas", int(sum(y)), flush=True)


def auc(p, y):
    ordem = np.argsort(p)
    r = np.empty(len(p))
    r[ordem] = np.arange(1, len(p) + 1)
    n1, n0 = y.sum(), len(y) - y.sum()
    return float((r[y == 1].sum() - n1 * (n1 + 1) / 2) / (n1 * n0))


def ponto(p, y):
    for t in np.arange(0.5, 0.995, 0.005):
        sim = p >= t
        if sim.sum() >= 10 and y[sim].mean() >= PRECISAO_ALVO:
            return {"limiar": round(float(t), 3), "precisao": round(float(y[sim].mean()), 3),
                    "revocacao": round(float(sim[y == 1].mean()), 3), "marcadas": int(sim.sum())}
    return None


def treinar(janelas, saida):
    os.makedirs(saida, exist_ok=True)
    z = np.load(janelas)
    X, y, titulos = torch.from_numpy(z["X"]), z["y"], z["titulos"]
    eh_teste = np.array([teste(t) for t in titulos])
    tr_todo = np.flatnonzero(~eh_teste)
    rng = np.random.default_rng(0)
    rng.shuffle(tr_todo)
    corte = int(len(tr_todo) * 0.9)
    tr, va, te = tr_todo[:corte], tr_todo[corte:], np.flatnonzero(eh_teste)
    dev = "cuda" if torch.cuda.is_available() else "cpu"
    m = R.Detector().to(dev)
    opt = torch.optim.AdamW(m.parameters(), lr=1e-3, weight_decay=1e-4)
    perda = nn.BCEWithLogitsLoss(pos_weight=torch.tensor((y[tr] == 0).sum() / max(1, (y[tr] == 1).sum()), device=dev))
    yt = torch.from_numpy(y)

    def prever(idx):
        m.eval()
        with torch.no_grad():
            return torch.cat([torch.sigmoid(m(X[idx[k:k + 512]].to(dev).float())).cpu() for k in range(0, len(idx), 512)]).numpy()

    t0, melhor = time.time(), -1.0
    for ep in range(20):
        m.train()
        ordem = np.random.default_rng(ep).permutation(tr)
        for k in range(0, len(ordem), 128):
            b = ordem[k:k + 128]
            xb = X[b].to(dev).float()
            xb = xb + 0.3 * torch.randn_like(xb) if ep < 14 else xb
            l = perda(m(xb), yt[b].to(dev))
            opt.zero_grad()
            l.backward()
            opt.step()
        a = auc(prever(va), y[va])
        print(f"época {ep}: AUC validação {a:.3f}", flush=True)
        if a > melhor:
            melhor = a
            torch.save({k: v.cpu() for k, v in m.state_dict().items()}, os.path.join(saida, "modelo.pt"))
    m.load_state_dict(torch.load(os.path.join(saida, "modelo.pt"), weights_only=True))
    resultado = {"janelas_treino": int(len(tr)), "perguntas_treino": int(y[tr].sum()), "auc_validacao": round(melhor, 3),
                 "treino_min": round((time.time() - t0) / 60, 1), "teste": {}}
    for nome, filtro in (("himym_s08_s09", lambda t: t.startswith(("himym_s08", "himym_s09"))),
                         ("outros_titulos", lambda t: not t.startswith("himym"))):
        idx = np.array([i for i in te if filtro(titulos[i])])
        p = prever(idx)
        resultado["teste"][nome] = {"janelas": int(len(idx)), "perguntas": int(y[idx].sum()), "auc": round(auc(p, y[idx]), 3),
                                    "ponto": ponto(p, y[idx])}
    json.dump(resultado, open(os.path.join(saida, "metricas.json"), "w"), indent=1)
    print(json.dumps(resultado, indent=1), flush=True)


if __name__ == "__main__":
    {"preparar": lambda: preparar(*sys.argv[2:5]), "treinar": lambda: treinar(*sys.argv[2:4])}[sys.argv[1]]()
