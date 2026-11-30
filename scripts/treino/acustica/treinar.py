"""Treino autossupervisionado do estimador de acústica (Fase 1).

uso (no contêiner do avaliador, que já tem torch, torchaudio e scipy; ver README):
    python treinar.py --dados /dados --saida /saida [--passos 20000] [--lote 64] [--teste 50]

Cada exemplo: um recorte de voz (dados.py) passa por um canal sorteado (canal.py) e o alvo são os parâmetros do canal.
Mede no teste sintético retido (vozes que o treino não viu: Truque de Mestre 3 e 10% do cache) o erro absoluto por
parâmetro, e grava modelo.pt, metricas.json (tamanho, pico de VRAM, tempo de treino e de inferência em CPU).
"""
import argparse
import json
import os
import time

import numpy as np
import torch
from torch.utils.data import DataLoader, Dataset, IterableDataset

from canal import NOMES, TAXA, aplicar
from modelo import Estimador, desnormalizar, normalizar_alvo, parametros

DUR_MIN, DUR_MAX = 1.0, 4.0


def carregar(pasta, conj):
    x = np.load(os.path.join(pasta, conj + ".npy"), mmap_mode="r")
    metas = json.load(open(os.path.join(pasta, conj + ".json"), encoding="utf-8"))
    return x, metas


def exemplo(x, meta, rng):
    s = np.asarray(x[meta["a"]:meta["b"]], np.float32)
    d = int(rng.uniform(DUR_MIN, DUR_MAX) * TAXA)
    if len(s) > d:
        i = int(rng.integers(0, len(s) - d))
        s = s[i:i + d]
    y, p = aplicar(s, rng)
    n = int(DUR_MAX * TAXA + 0.3 * TAXA)
    out = np.zeros(n, np.float32)
    out[:min(n, len(y))] = y[:n]
    return out, p


class Treino(IterableDataset):
    def __init__(self, pasta):
        self.pasta = pasta

    def __iter__(self):
        info = torch.utils.data.get_worker_info()
        rng = np.random.default_rng(1000 + (info.id if info else 0) + int(time.time()))
        x, metas = carregar(self.pasta, "treino")
        while True:
            yield exemplo(x, metas[int(rng.integers(len(metas)))], rng)


class Retido(Dataset):
    def __init__(self, pasta, n=2000):
        self.x, self.metas = carregar(pasta, "retido")
        rng = np.random.default_rng(7)
        self.idx = rng.integers(len(self.metas), size=n)
        self.sementes = rng.integers(1 << 30, size=n)

    def __len__(self):
        return len(self.idx)

    def __getitem__(self, i):
        return exemplo(self.x, self.metas[self.idx[i]], np.random.default_rng(int(self.sementes[i])))


def avaliar(modelo, dl, disp):
    modelo.eval()
    erros, alvos, previstos = [], [], []
    with torch.no_grad():
        for xb, pb in dl:
            y = desnormalizar(modelo(xb.to(disp))).cpu()
            previstos.append(y); alvos.append(pb)
    y, p = torch.cat(previstos), torch.cat(alvos)
    res = {}
    for k, nome in enumerate(NOMES):
        if nome in ("corte_baixo", "corte_alto"):
            e = (torch.log2(y[:, k]) - torch.log2(p[:, k])).abs()  # em oitavas
            res[nome + "_erro_oitavas_mediano"] = round(float(e.median()), 3)
            com = p[:, k] != (40 if nome == "corte_baixo" else 12000)
            sem_prev = (y[:, k] < 80) if nome == "corte_baixo" else (y[:, k] > 10000)
            res[nome + "_detecao_acerto"] = round(float(((~sem_prev) == com).float().mean()), 3)
        else:
            e = (y[:, k] - p[:, k]).abs()
            res[nome + "_erro_mediano"] = round(float(e.median()), 3)
            res[nome + "_erro_p90"] = round(float(e.quantile(0.9)), 3)
    modelo.train()
    return res


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--dados", required=True)
    ap.add_argument("--saida", required=True)
    ap.add_argument("--passos", type=int, default=20000)
    ap.add_argument("--lote", type=int, default=64)
    ap.add_argument("--teste", type=int, default=0, help="só N passos, para medir memória e tempo")
    a = ap.parse_args()
    os.makedirs(a.saida, exist_ok=True)
    disp = "cuda" if torch.cuda.is_available() else "cpu"
    if disp == "cuda":
        torch.cuda.set_per_process_memory_fraction(11 / 12)
    modelo = Estimador().to(disp)
    opt = torch.optim.AdamW(modelo.parameters(), lr=1e-3, weight_decay=1e-4)
    passos = a.teste or a.passos
    sched = torch.optim.lr_scheduler.OneCycleLR(opt, max_lr=1e-3, total_steps=passos, pct_start=0.05)
    dl = DataLoader(Treino(a.dados), batch_size=a.lote, num_workers=6, persistent_workers=True)
    ret = DataLoader(Retido(a.dados, 200 if a.teste else 2000), batch_size=64, num_workers=4)
    t0, historico = time.time(), []
    for passo, (xb, pb) in enumerate(dl, 1):
        alvo = normalizar_alvo(pb.to(disp))
        perda = torch.nn.functional.smooth_l1_loss(modelo(xb.to(disp)), alvo, beta=0.05)
        opt.zero_grad(); perda.backward(); opt.step(); sched.step()
        if passo % 200 == 0:
            historico.append((passo, round(float(perda), 4), round(time.time() - t0)))
            print("passo", passo, "perda", round(float(perda), 4), "min", round((time.time() - t0) / 60, 1), flush=True)
        if passo % 5000 == 0 or passo == passos:
            torch.save(modelo.state_dict(), os.path.join(a.saida, "modelo.pt"))
        if passo >= passos:
            break
    treino_s = time.time() - t0
    met = avaliar(modelo, ret, disp)
    pico = torch.cuda.max_memory_allocated() / 2 ** 20 if disp == "cuda" else None
    cpu = Estimador().eval()
    cpu.load_state_dict({k: v.cpu() for k, v in modelo.state_dict().items()})
    x = torch.randn(1, int(4 * TAXA)) * 0.05
    with torch.no_grad():
        cpu(x)
        t1 = time.time()
        for _ in range(20):
            cpu(x)
    met.update({"parametros": parametros(modelo), "tamanho_mb": round(os.path.getsize(os.path.join(a.saida, "modelo.pt")) / 2 ** 20, 2),
                "passos": passos, "lote": a.lote, "treino_min": round(treino_s / 60, 1), "pico_vram_mib": round(pico) if pico else None,
                "cpu_ms_por_fala_de_4s": round((time.time() - t1) / 20 * 1000, 1), "historico": historico})
    json.dump(met, open(os.path.join(a.saida, "metricas.json" if not a.teste else "metricas_teste.json"), "w"), indent=1)
    print(json.dumps({k: v for k, v in met.items() if k != "historico"}, indent=1))


if __name__ == "__main__":
    main()
