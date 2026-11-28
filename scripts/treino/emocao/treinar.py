"""Treino LoRA do OmniVoice (fine-tune pt-BR edwixx/omnivoice-brpt-v15) para seguir a emoção pedida na instrução.

Roda na imagem do dublador com o código de treino do próprio pacote (omnivoice.training: construtor do modelo,
processador das amostras, colador e OmniTrainer):

  docker run --rm --gpus all --shm-size 4g -v transcritor-dublador-hf:/root/.cache/huggingface \
    -v F:\\...\\dados\\treino-emocao:/dados -v ${PWD}\\scripts\\treino\\emocao:/s -v ${PWD}\\docker\\dublador:/app \
    --entrypoint python transcritor/dublador:omnivoice-0.2.4 /s/treinar.py /dados /dados/lora [--passos N] [--teste N]

Cada amostra imita o pedido da dublagem: referência = outra fala da mesma voz (impressão ECAPA >= 0,6), etiquetada
neutra e normal, de 2,5 a 10 s; alvo = a fala com a emoção; instrução = "portuguese accent[, emoção][, entrega]" (a
mesma que a lib manda); a perda só conta no alvo (como na geração, a referência vem antes e o modelo completa).
`--teste N` roda N passos e mostra o pico de VRAM e o tempo por passo, sem salvar.
"""

import argparse
import glob
import hashlib
import json
import logging
import math
import os
import random
import sys
import time

import numpy as np
import torch
from torch.utils.data import IterableDataset, DataLoader

sys.path.insert(0, "/app")
import lora  # noqa: E402  (docker/dublador/lora.py)

from omnivoice.data.collator import PaddingDataCollator  # noqa: E402
from omnivoice.data.processor import OmniVoiceSampleProcessor  # noqa: E402
from omnivoice.training import trainer as modulo_treino  # noqa: E402
from omnivoice.training.builder import build_model_and_tokenizer  # noqa: E402
from omnivoice.training.config import TrainingConfig  # noqa: E402

MODELO = "edwixx/omnivoice-brpt-v15"
SOTAQUE = "portuguese accent"
SEMELHANCA_REFERENCIA = 0.6
REFERENCIA_MIN, REFERENCIA_MAX = 2.5, 10.0
MIN_VIZINHOS = 5  # alvo sem outras falas da mesma voz costuma ser fala misturada (duas pessoas) ou ruído
MAX_TOKENS_ALVO = 375  # 15 s a 25 quadros por segundo
NEUTRAS_POR_EMOCAO = 1.0  # neutras no máximo tantas quanto as com emoção, para não ensinar a ignorar a etiqueta


def instrucao(rotulo: dict) -> str:
    partes = [SOTAQUE]
    if rotulo.get("emocao") not in (None, "neutral"):
        partes.append(rotulo["emocao"])
    if rotulo.get("entrega") not in (None, "normal"):
        partes.append(rotulo["entrega"])
    return ", ".join(partes)


def pontuado(texto: str) -> str:
    texto = texto.strip()
    return texto if texto and texto[-1] in ".!?…" else texto + "."


def montar_pares(pasta: str, semente: int = 0) -> tuple[list[dict], list[dict], dict]:
    """Pares (referência neutra, alvo) de todos os títulos; ~3% dos alvos (por hash) ficam para a avaliação."""
    rng = random.Random(semente)
    pares, avaliacao = [], []
    resumo: dict = {"titulos": {}, "instrucoes": {}}
    for caminho in sorted(glob.glob(os.path.join(pasta, "falas", "*.rotulos.json"))):
        nome = os.path.basename(caminho)[: -len(".rotulos.json")]
        with open(os.path.join(pasta, "falas", f"{nome}.json"), encoding="utf-8") as arq:
            falas = json.load(arq)
        with open(caminho, encoding="utf-8") as arq:
            rotulos = json.load(arq)
        tokens = torch.load(os.path.join(pasta, "falas", f"{nome}.tokens.pt"))
        ecapa = np.load(os.path.join(pasta, "falas", f"{nome}.ecapa.npy"))
        sem = ecapa @ ecapa.T
        neutras = np.array([r["emocao"] == "neutral" and r["entrega"] == "normal"
                            and REFERENCIA_MIN <= f["fim"] - f["inicio"] <= REFERENCIA_MAX and abs(r["volume_db"] or 0) < 6
                            for f, r in zip(falas, rotulos)])
        com_emocao, so_neutras = [], []
        for i, (f, r) in enumerate(zip(falas, rotulos)):
            if r["emocao"] is None or r["vizinhos"] < MIN_VIZINHOS or tokens[i].shape[1] > MAX_TOKENS_ALVO:
                continue
            candidatas = np.flatnonzero(neutras & (sem[i] >= SEMELHANCA_REFERENCIA))
            candidatas = candidatas[candidatas != i]
            if len(candidatas) == 0:
                continue
            melhores = candidatas[np.argsort(-sem[i, candidatas])][:2]
            emocional = instrucao(r) != SOTAQUE
            for j in (melhores if emocional else melhores[:1]):
                par = {"titulo": nome, "alvo": i, "referencia": int(j), "texto": f["texto"],
                       "texto_referencia": pontuado(falas[j]["texto"]), "instrucao": instrucao(r),
                       "semelhanca": round(float(sem[i, j]), 3)}
                (com_emocao if emocional else so_neutras).append(par)
        rng.shuffle(so_neutras)
        so_neutras = so_neutras[: int(len(com_emocao) * NEUTRAS_POR_EMOCAO)]
        for par in com_emocao + so_neutras:
            chave = int(hashlib.md5(f"{nome}/{par['alvo']}".encode()).hexdigest(), 16)
            par["tokens_alvo"] = tokens[par["alvo"]]
            par["tokens_referencia"] = tokens[par["referencia"]]
            (avaliacao if chave % 33 == 0 else pares).append(par)
            resumo["instrucoes"][par["instrucao"]] = resumo["instrucoes"].get(par["instrucao"], 0) + 1
        resumo["titulos"][nome] = {"falas": len(falas), "com_emocao": len(com_emocao), "neutras": len(so_neutras)}
    return pares, avaliacao, resumo


def amostra(par: dict) -> dict:
    ref, alvo = par["tokens_referencia"].long(), par["tokens_alvo"].long()
    return {
        "audio_tokens": torch.cat([ref, alvo], dim=1),
        "label": {
            "text": f"{par['texto_referencia']} {par['texto'].strip()}",
            "language_id": "pt",
            "instruct": par["instrucao"],
            "clean_start_token_idx": ref.shape[1],  # referência = prompt limpo; perda só no alvo
        },
    }


class Lotes(IterableDataset):
    """Lotes de amostras de tamanho parecido, até `tokens_lote` tokens (preenchidos) por lote, embaralhados por época."""

    def __init__(self, pares, processador, colador, tokens_lote, semente=0, repetir=True):
        self.pares, self.processador, self.colador = pares, processador, colador
        self.tokens_lote, self.semente, self.repetir, self.epoca = tokens_lote, semente, repetir, 0

    def set_epoch(self, epoca):
        self.epoca = epoca

    def _lotes(self, rng):
        processadas = [self.processador(amostra(p)) for p in self.pares]
        ordem = sorted(range(len(processadas)), key=lambda i: processadas[i]["length"] + rng.random() * 40)
        lotes, atual, maior = [], [], 0
        for i in ordem:
            comprimento = processadas[i]["length"]
            if atual and max(maior, comprimento) * (len(atual) + 1) > self.tokens_lote:
                lotes.append(atual)
                atual, maior = [], 0
            atual.append(processadas[i])
            maior = max(maior, comprimento)
        if atual:
            lotes.append(atual)
        rng.shuffle(lotes)
        return lotes

    def __iter__(self):
        epoca = self.epoca
        while True:
            for lote in self._lotes(random.Random(self.semente + epoca)):
                yield self.colador(lote)
            epoca += 1
            if not self.repetir:
                return


def main() -> None:
    p = argparse.ArgumentParser()
    p.add_argument("dados")
    p.add_argument("saida")
    p.add_argument("--passos", type=int, default=0, help="0 = --epocas épocas")
    p.add_argument("--epocas", type=float, default=4.0)  # adaptador v1: 4 épocas, 214 passos
    p.add_argument("--tokens-lote", type=int, default=6000)
    p.add_argument("--acumular", type=int, default=2)
    p.add_argument("--lr", type=float, default=1e-4)
    p.add_argument("--r", type=int, default=16)
    p.add_argument("--alpha", type=float, default=32)
    p.add_argument("--teste", type=int, default=0)
    a = p.parse_args()

    torch.cuda.set_per_process_memory_fraction(11 / 12)  # no Windows passar de 12 GB transborda para a RAM (10x lento)
    from huggingface_hub import snapshot_download

    pares, avaliacao, resumo = montar_pares(a.dados)
    print(json.dumps(resumo, ensure_ascii=False, indent=1), flush=True)
    print(f"pares: treino {len(pares)}, avaliação {len(avaliacao)}", flush=True)

    config = TrainingConfig(
        output_dir=a.saida,
        init_from_checkpoint=snapshot_download(MODELO),
        llm_name_or_path="Qwen/Qwen3-0.6B",
        learning_rate=a.lr,
        batch_tokens=a.tokens_lote,
        gradient_accumulation_steps=a.acumular,
        mixed_precision="bf16",
        attn_implementation="sdpa",
        language_ratio=1.0,  # a lib sempre manda o idioma
        instruct_ratio=1.0,  # e sempre a instrução (no mínimo o sotaque)
        only_instruct_ratio=0.0,
        drop_cond_ratio=0.0,
        use_pinyin_ratio=0.0,
        logging_steps=25,
        eval_steps=100,
        save_steps=10**9,
        num_workers=0,
        warmup_type="ratio",
        warmup_ratio=0.05,
    )
    modelo, tokenizador = build_model_and_tokenizer(config)
    for parametro in modelo.parameters():
        parametro.requires_grad_(False)
    modelo.to(torch.bfloat16)  # pesos congelados em bf16; o adaptador fica em fp32
    trocados = lora.aplicar(modelo, a.r, a.alpha, dropout=0.05)
    treinaveis = lora.parametros(modelo)
    for parametro in treinaveis.values():
        parametro.requires_grad_(True)
    # Sem isto, lotes de 6000 tokens passam de 11 GB só de ativações (medido); refaz a ida de cada camada na volta.
    modelo.llm.gradient_checkpointing_enable(gradient_checkpointing_kwargs={"use_reentrant": False})
    print(f"LoRA em {len(trocados)} camadas, {sum(p.numel() for p in treinaveis.values()) / 1e6:.1f} M parâmetros",
          flush=True)

    processador = OmniVoiceSampleProcessor(
        text_tokenizer=tokenizador, num_channels=config.num_audio_codebook, audio_mask_id=config.audio_mask_id,
        prompt_ratio_range=config.prompt_ratio_range, mask_ratio_range=config.mask_ratio_range,
        drop_cond_ratio=config.drop_cond_ratio, language_ratio=config.language_ratio,
        use_pinyin_ratio=config.use_pinyin_ratio, instruct_ratio=config.instruct_ratio,
        only_instruct_ratio=config.only_instruct_ratio)
    colador = PaddingDataCollator(processador, config.batch_tokens)
    lotes_treino = Lotes(pares, processador, colador, a.tokens_lote)
    por_epoca = len(lotes_treino._lotes(random.Random(0)))
    config.steps = a.teste or a.passos or max(1, math.ceil(por_epoca * a.epocas / a.acumular))
    print(f"lotes por época: {por_epoca}; passos: {config.steps}", flush=True)
    carregador = DataLoader(lotes_treino, batch_size=None, num_workers=0)
    carregador_aval = DataLoader(Lotes(avaliacao, processador, colador, a.tokens_lote, semente=1, repetir=False),
                                 batch_size=None, num_workers=0) if avaliacao and not a.teste else None

    otimizador = torch.optim.AdamW(treinaveis.values(), lr=a.lr, weight_decay=0.0)
    from transformers import get_cosine_schedule_with_warmup
    agenda = get_cosine_schedule_with_warmup(otimizador, math.ceil(config.steps * config.warmup_ratio), config.steps)

    acelerador = modulo_treino.Accelerator  # sem tensorboard na imagem: o OmniTrainer só registra no console
    modulo_treino.Accelerator = lambda *x, **k: acelerador(*x, **{**k, "log_with": None})

    class TreinadorLora(modulo_treino.OmniTrainer):
        def save_checkpoint(self, step):
            if a.teste:
                return
            lora.salvar(self.accelerator.unwrap_model(self.model), os.path.join(a.saida, f"passo-{step}"), {
                "r": a.r, "alpha": a.alpha, "alvos": list(lora.ALVOS), "modelo": MODELO, "passos": step,
                "sotaque": SOTAQUE, "resumo": resumo, "lr": a.lr, "tokens_lote": a.tokens_lote, "acumular": a.acumular,
            })

    treinador = TreinadorLora(model=modelo, config=config, train_dataloader=carregador,
                              eval_dataloader=carregador_aval, tokenizer=tokenizador,
                              optimizer=otimizador, lr_scheduler=agenda)
    logging.getLogger().setLevel(logging.INFO)
    if carregador_aval is not None:
        print(f"perda na avaliação antes do treino: {treinador.evaluate()}", flush=True)
    torch.cuda.reset_peak_memory_stats()
    t0 = time.time()
    treinador.train()
    segundos = time.time() - t0
    print(f"pico de VRAM no treino: {torch.cuda.max_memory_allocated() / 2**30:.2f} GB (alocado), "
          f"{torch.cuda.max_memory_reserved() / 2**30:.2f} GB (reservado); {segundos / config.steps:.2f} s por passo; "
          f"{segundos / 60:.1f} min no total", flush=True)
    if carregador_aval is not None:
        print(f"perda na avaliação depois do treino: {treinador.evaluate()}", flush=True)


if __name__ == "__main__":
    main()
