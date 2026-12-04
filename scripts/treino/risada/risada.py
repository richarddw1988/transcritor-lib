"""Detector de risada no áudio ORIGINAL (canal central da faixa em inglês, 16 kHz), para a dublagem saber onde o ator ri.

A legenda SDH ([laughs], [chuckles], (LAUGHS), [risadas]...) só serve de rótulo no treino e na medida; o detector ouve o
áudio. Janelas de 0,96 s a cada 0,24 s, log-mel de 64 bandas → CNN pequena → probabilidade de risada.

Rótulos (títulos de treino, com a transcrição em inglês da lib quando existe):
  positiva: metade ou mais da janela dentro de uma linha da SDH com risada e no máximo 30% sobre palavras transcritas
            (sem transcrição: só linhas que são só a marca, sem fala);
  negativa: janela em linha da SDH sem risada (fala, música, efeito) ou fora de toda linha (sorteadas).
Teste: títulos com "_TESTE" na legenda (Malcolm S01E01, Sorveteiro), fora do treino. Medida por evento: janelas acima do
limiar juntas em eventos; acerto = evento que cai numa linha de risada; alarme falso = evento fora delas (por minuto).

uso (na imagem do medidor, que tem torch e torchaudio):
  python risada.py preparar /dados /saida     (/dados/audio/<t>.wav, /dados/sdh/<t>.srt, /dados/transcricoes/<t>.json)
  python risada.py treinar /saida             (modelo.pt, metricas.json)
  python risada.py avaliar /dados /saida      (por título de teste: acertos, falsos por minuto, eventos)
"""
import glob
import json
import os
import re
import sys
import time

import numpy as np
import torch
import torch.nn as nn
import torchaudio

TAXA = 16000
HARD = bool(os.environ.get("NEGATIVOS_DUROS"))  # v3
MARGEM = float(os.environ.get("MARGEM", "0"))  # v4: 1 s sem negativos em volta das risadas
JANELA, PASSO = 0.96, 0.24
RISADA = re.compile(r"[\[(][^\])]*(laugh|chuckl|giggl|risad|risos|rindo|gargalh)[^\])]*[\])]", re.I)
# Outros sons de voz sem palavra (v3): negativos explícitos, para o detector não disparar em grito, susto e respiração.
OUTROS_SONS = re.compile(r"[\[(][^\])]*(scream|gasp|sigh|exclaim|grunt|groan|pant|breath|yell|shout|whimper|cr(y|ies|ying)|sob|cough|"
                         r"sniff|scoff|huff|scoff|wh[oe]+|shriek|howl|moan|hum|whistl|clear|inhal|exhal|stammer|stutter)[^\])]*[\])]", re.I)
MEL = torchaudio.transforms.MelSpectrogram(sample_rate=TAXA, n_fft=400, hop_length=160, n_mels=64)


def ler_srt(caminho):
    texto = open(caminho, encoding="utf-8-sig").read().replace("\r", "")
    itens = []
    for bloco in texto.split("\n\n"):
        linhas = bloco.strip().split("\n")
        if len(linhas) < 3:
            continue
        m = re.findall(r"(\d+):(\d+):(\d+)[,.](\d+)", linhas[1])
        if len(m) == 2:
            a, b = [int(h) * 3600 + int(mi) * 60 + int(s) + int(ms) / 1000 for h, mi, s, ms in m]
            itens.append((a, b, " ".join(linhas[2:])))
    return itens


def logmel(x):
    return torch.log(MEL(torch.as_tensor(x, dtype=torch.float32)) + 1e-6)  # [64, quadros]


def janelas(audio):
    n = int(JANELA * TAXA)
    inicios = np.arange(0, len(audio) - n, int(PASSO * TAXA))
    return inicios / TAXA, n


def sobreposicao(a, b, trechos):
    return sum(max(0.0, min(b, y) - max(a, x)) for x, y in trechos) / (b - a)


def preparar(dados, saida):
    os.makedirs(saida, exist_ok=True)
    for srt in sorted(glob.glob(os.path.join(dados, "sdh", "*.srt"))):
        nome = os.path.basename(srt)[:-4]
        if "_TESTE" in nome:
            continue
        import soundfile
        audio, sr = soundfile.read(os.path.join(dados, "audio", f"{nome}.wav"), dtype="float32")
        assert sr == TAXA
        itens = ler_srt(srt)
        risos = [(a, b) for a, b, t in itens if RISADA.search(t)]
        so_marca = [(a, b) for a, b, t in itens if RISADA.search(t) and not re.sub(r"[\[(][^\])]*[\])]|[-♪\s]", "", t)]
        outras = [(a, b) for a, b, t in itens if not RISADA.search(t) and not OUTROS_SONS.search(t)]
        sons = [(a, b) for a, b, t in itens if not RISADA.search(t) and (OUTROS_SONS.search(t) or re.search(r"wh+e+", t, re.I))]
        tr = os.path.join(dados, "transcricoes", f"{nome}.json")
        palavras = [(p["inicio"], p["fim"]) for f in json.load(open(tr, encoding="utf-8"))["frases"] for p in f.get("palavras", [])] if os.path.exists(tr) else None
        inicios, n = janelas(audio)
        rng = np.random.default_rng(len(nome))
        X, y = [], []
        for t in inicios:
            b = t + JANELA
            if palavras is not None:
                pos = sobreposicao(t, b, risos) >= .5 and sobreposicao(t, b, palavras) <= .3
            else:
                pos = sobreposicao(t, b, so_marca) >= .5
            if pos:
                rot = 1
            elif sobreposicao(t - MARGEM, b + MARGEM, risos) > 0:
                continue  # dentro ou perto (MARGEM) da linha de risada: duvidosa (risada junto com a fala ou com a claque)
            elif HARD and sobreposicao(t, b, sons) >= .5:
                rot = 0  # grito, susto, respiração: todos entram
            elif sobreposicao(t, b, outras) >= .5:
                rot = 0 if rng.random() < (.6 if HARD else .35) else None
            else:
                rot = 0 if rng.random() < .08 else None
            if rot is None:
                continue
            X.append(logmel(audio[int(t * TAXA):int(t * TAXA) + n]).numpy().astype(np.float16))
            y.append(rot)
        np.savez_compressed(os.path.join(saida, f"{nome}.npz"), X=np.stack(X), y=np.array(y, np.int8))
        print(nome, "janelas", len(y), "risada", int(np.sum(y)), flush=True)


class Detector(nn.Module):
    def __init__(self):
        super().__init__()
        c = lambda i, o: nn.Sequential(nn.Conv2d(i, o, 3, padding=1), nn.BatchNorm2d(o), nn.ReLU(), nn.MaxPool2d(2))  # noqa: E731
        self.rede = nn.Sequential(c(1, 16), c(16, 32), c(32, 64), c(64, 64), nn.AdaptiveAvgPool2d(1), nn.Flatten(),
                                  nn.Dropout(0.3), nn.Linear(64, 1))

    def forward(self, x):  # x: [B, 64, quadros] (log-mel)
        x = (x - x.mean(dim=(1, 2), keepdim=True)) / (x.std(dim=(1, 2), keepdim=True) + 1e-5)
        return self.rede(x[:, None]).squeeze(1)


def treinar(saida):
    arqs = sorted(glob.glob(os.path.join(saida, "*.npz")))
    # Em float16, preenchido arquivo a arquivo: no v5 (565 mil janelas) o float32 concatenado passava de 14 GB e o
    # contêiner morria calado sem memória; cada lote vira float32 só na hora.
    tamanhos = []
    for a in arqs:
        with np.load(a) as z:
            tamanhos.append(len(z["y"]))
    with np.load(arqs[0]) as z:
        forma = z["X"].shape[1:]
    X = np.empty((sum(tamanhos), *forma), np.float16)
    y = np.empty(sum(tamanhos), np.float32)
    k = 0
    for a, n in zip(arqs, tamanhos):
        with np.load(a) as z:
            X[k:k + n] = z["X"]
            y[k:k + n] = z["y"]
        k += n
    idx = np.random.default_rng(0).permutation(len(y))
    corte = int(len(y) * .9)
    tr, va = idx[:corte], idx[corte:]
    dev = "cuda" if torch.cuda.is_available() else "cpu"
    m = Detector().to(dev)
    opt = torch.optim.AdamW(m.parameters(), lr=1e-3, weight_decay=1e-4)
    peso = torch.tensor((y[tr] == 0).sum() / max(1, (y[tr] == 1).sum()), device=dev)
    perda = nn.BCEWithLogitsLoss(pos_weight=peso)
    Xt, yt = torch.from_numpy(X), torch.from_numpy(y)
    t0 = time.time()
    melhor_f1 = -1.0
    for ep in range(16):
        m.train()
        ordem = np.random.default_rng(ep).permutation(tr)
        for k in range(0, len(ordem), 128):
            b = ordem[k:k + 128]
            xb = Xt[b].to(dev).float()
            xb = xb + 0.3 * torch.randn_like(xb) if ep < 10 else xb  # ruído leve
            l = perda(m(xb), yt[b].to(dev))
            opt.zero_grad(); l.backward(); opt.step()
        m.eval()
        with torch.no_grad():
            p = torch.cat([torch.sigmoid(m(Xt[va[k:k + 512]].to(dev).float())).cpu() for k in range(0, len(va), 512)]).numpy()
        acerto = float(((p > .5) == (y[va] > .5)).mean())
        sens = float(((p > .5) & (y[va] > .5)).sum() / max(1, (y[va] > .5).sum()))
        prec = float(((p > .5) & (y[va] > .5)).sum() / max(1, (p > .5).sum()))
        f1 = 2 * prec * sens / max(1e-9, prec + sens)
        print(f"época {ep}: validação acerto {acerto:.3f} sensibilidade {sens:.3f} precisão {prec:.3f} F1 {f1:.3f}", flush=True)
        if f1 >= melhor_f1:
            melhor_f1 = f1
            torch.save({k: v.cpu() for k, v in m.state_dict().items()}, os.path.join(saida, "modelo.pt"))
    json.dump({"janelas": int(len(y)), "risada": int(y.sum()), "f1_validacao_melhor": melhor_f1,
               "parametros": sum(p.numel() for p in m.parameters()), "treino_min": round((time.time() - t0) / 60, 1),
               "pico_vram_mib": round(torch.cuda.max_memory_allocated() / 2 ** 20) if dev == "cuda" else 0},
              open(os.path.join(saida, "metricas.json"), "w"), indent=1)


def avaliar(dados, saida):
    import soundfile
    modelos = []
    for arq in [os.path.join(saida, "modelo.pt")] + [x for x in os.environ.get("COMBINAR", "").split(",") if x]:
        mm = Detector()
        mm.load_state_dict(torch.load(arq, map_location="cpu", weights_only=True))
        modelos.append(mm.eval())
    # Com COMBINAR=outro/modelo.pt,...: média geométrica das probabilidades (todos precisam concordar).
    m = lambda x: torch.logit(torch.exp(torch.stack([torch.log(torch.sigmoid(k(x)) + 1e-9) for k in modelos]).mean(0)).clamp(1e-6, 1 - 1e-6))  # noqa: E731
    torch.set_num_threads(4)
    res = {}
    for srt in sorted(glob.glob(os.path.join(dados, "sdh", "*_TESTE.srt"))):
        nome = os.path.basename(srt)[:-len("_TESTE.srt")]
        audio, _ = soundfile.read(os.path.join(dados, "audio", f"{nome}.wav"), dtype="float32")
        itens = ler_srt(srt)
        risos = [(a, b) for a, b, t in itens if RISADA.search(t)]
        inicios, n = janelas(audio)
        t0 = time.time()
        ps = []
        with torch.no_grad():
            for k in range(0, len(inicios), 256):
                lote = torch.stack([logmel(audio[int(t * TAXA):int(t * TAXA) + n]) for t in inicios[k:k + 256]])
                ps.append(torch.sigmoid(m(lote)).numpy())
        p = np.concatenate(ps)
        cpu = time.time() - t0
        # Como a lib usaria: só fora das palavras da transcrição em inglês (a risada que a lib não traduz).
        tr = os.path.join(dados, "transcricoes", f"{nome}.json")
        if os.path.exists(tr) and os.environ.get("FORA_DAS_PALAVRAS"):
            palavras = [(q["inicio"], q["fim"]) for f in json.load(open(tr, encoding="utf-8"))["frases"] for q in f.get("palavras", [])]
            p = np.array([0.0 if sobreposicao(t, t + JANELA, palavras) > .3 else v for t, v in zip(inicios, p)])
        minutos = len(audio) / TAXA / 60
        res[nome] = {"minutos": round(minutos, 1), "risadas_na_legenda": len(risos), "cpu_s": round(cpu, 1)}
        for lim in (0.5, 0.7, 0.9, 0.95, 0.98):
            ev = []
            for t, v in zip(inicios, p):
                if v >= lim:
                    if ev and t - ev[-1][1] <= PASSO:
                        ev[-1][1] = t + JANELA
                    else:
                        ev.append([t, t + JANELA])
            acertos = sum(any(a < y + .5 and b > x - .5 for a, b in ev) for x, y in risos)
            falsos = sum(not any(a < y + .5 and b > x - .5 for x, y in risos) for a, b in ev)
            res[nome][f"limiar_{lim}"] = {"eventos": len(ev), "risadas_achadas": acertos, "falsos": falsos,
                                          "falsos_por_min": round(falsos / minutos, 2),
                                          "eventos_lista": [[round(a, 1), round(b, 1)] for a, b in ev][:80]}
        print(nome, json.dumps({k: v for k, v in res[nome].items() if not k.startswith("limiar")}),
              {k: {kk: vv for kk, vv in v.items() if kk != "eventos_lista"} for k, v in res[nome].items() if k.startswith("limiar")}, flush=True)
    json.dump(res, open(os.path.join(saida, "avaliacao.json"), "w"), indent=1)


if __name__ == "__main__":
    {"preparar": lambda: preparar(sys.argv[2], sys.argv[3]), "treinar": lambda: treinar(sys.argv[2]),
     "avaliar": lambda: avaliar(sys.argv[2], sys.argv[3])}[sys.argv[1]]()
