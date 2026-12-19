"""Treino LoRA do OmniVoice (fine-tune pt-BR edwixx/omnivoice-brpt-v15) para seguir a emoção pedida na instrução.

Roda na imagem do dublador com o código de treino do próprio pacote (omnivoice.training: construtor do modelo,
processador das amostras, colador e OmniTrainer):

  docker run --rm --gpus all --shm-size 4g -v transcritor-dublador-hf:/root/.cache/huggingface \
    -v F:\\...\\dados\\treinos\\omnivoice\\base-v1-v4:/dados -v ${PWD}\\scripts\\treino\\emocao:/s -v ${PWD}\\docker\\dublador:/app \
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
import curva  # noqa: E402  (docker/dublador/curva.py)
from treinar_util import com_qualidade, relativa_referencia  # noqa: E402
import lora  # noqa: E402  (docker/dublador/lora.py)

from omnivoice.data.collator import PaddingDataCollator  # noqa: E402
from omnivoice.data.processor import OmniVoiceSampleProcessor  # noqa: E402
from omnivoice.training import trainer as modulo_treino  # noqa: E402
from omnivoice.training.builder import build_model_and_tokenizer  # noqa: E402
from omnivoice.training.config import TrainingConfig  # noqa: E402

MODELO = "edwixx/omnivoice-brpt-v15"
SOTAQUE = "portuguese accent"
SEMELHANCA_REFERENCIA = 0.6
# A fala vizinha de uma risada costuma ser curta e de impressão fraca: com 0,6, só 18 de 75 risadas achavam referência.
SEMELHANCA_REFERENCIA_SOM = 0.45
SEMELHANCA_GRUPO = 0.45  # v21: com o grupo de voz garantindo a pessoa, a semelhança mínima pode ser menor
REFERENCIA_MIN, REFERENCIA_MAX = 2.5, 10.0
MIN_VIZINHOS = 5  # alvo sem outras falas da mesma voz costuma ser fala misturada (duas pessoas) ou ruído
MAX_TOKENS_ALVO = 375  # 15 s a 25 quadros por segundo
NEUTRAS_POR_EMOCAO = 1.0  # neutras no máximo tantas quanto as com emoção, para não ensinar a ignorar a etiqueta
# Rótulo pelo áudio (rotular_audio.py, emotion2vec+): a classe mais provável, se passar de CONFIANCA_AUDIO (neutra com
# qualquer nota); as classes sem etiqueta no OmniVoice (disgusted, other, unknown) tiram a fala do treino. Nos 4.766
# recortes, "angry" sai em 31% (também em frases calmas no texto), mas separa a voz: +1,3 dB e +2,5 st contra -0,6 dB e
# -1,3 st das neutras, sem o emotion2vec ver essas medidas.
MAPA_AUDIO = {"neutral": "neutral", "happy": "happy", "sad": "sad", "angry": "angry", "fearful": "scared",
              "surprised": "surprised"}
CONFIANCA_AUDIO = 0.6


def instrucao(rotulo: dict) -> str:
    partes = [SOTAQUE]
    if rotulo.get("emocao") not in (None, "neutral"):
        partes.append(rotulo["emocao"])
    if rotulo.get("entrega") not in (None, "normal"):
        partes.append(rotulo["entrega"])
    return ", ".join(partes)


def rotulo_audio(pontuacao: dict | None, rotulo: dict) -> dict:
    """Emoção pela classificação do áudio; a entrega (grito, sussurro) fica a de etiquetar.py, já conferida pela medida."""
    emocao = None
    if pontuacao:
        classe, nota = max(pontuacao.items(), key=lambda kv: kv[1])
        if classe == "neutral" or (nota >= CONFIANCA_AUDIO and classe in MAPA_AUDIO):
            emocao = MAPA_AUDIO[classe]  # neutra com qualquer nota: é a falta de emoção forte (e serve de referência)
    return {**rotulo, "emocao": emocao, "emocao_texto": rotulo.get("emocao")}


def pontuado(texto: str) -> str:
    texto = texto.strip()
    return texto if texto and texto[-1] in ".!?…" else texto + "."


def montar_pares(pasta: str, semente: int = 0, rotulos_de: str = "texto",
                 por_classe: int = 0, excluir: tuple[str, ...] = (), neutras_por_emocao: float = NEUTRAS_POR_EMOCAO,
                 sons: list[str] | str | None = None, repetir_sons: int = 1, reforcos: str | None = None,
                 repetir_reforco: int = 1, residuo_max: float | None = None,
                 raiva_forte: tuple[float, float] | None = None,
                 prosodia: str | None = None, curvas: str | None = None,
                 tons: str | None = None, qualidade: str | None = None, alonga: str | None = None,
                 emo: str | None = None, emo_sem_rotulo: bool = False,
                 nivel: str | None = None, calmas: tuple[float, int] | None = None, grupos: str | None = None,
                 pico_max: float | None = None, so_com_curva: bool = False, alvos: str | None = None,
                 quarentena: str | None = None, ref_contraste: bool = False) -> tuple[list[dict], list[dict], dict]:
    """Pares (referência neutra, alvo) de todos os títulos; ~3% dos alvos (por hash) ficam para a avaliação.

    rotulos_de: "texto" (etiquetas do gemma3:12b, adaptador v1) ou "audio" (emotion2vec+, `<título>.emo2vec.json`).
    por_classe: no máximo tantos pares por instrução (0 = sem limite), para a classe grande não abafar as outras.
    residuo_max: falas com resíduo (residuo.py, dB) acima disso não entram nem como alvo nem como referência.
    pico_max: (v17) com `<curvas>/<título>.pico.json` (pico da voz PT de cada fala, dBFS), fala acima disso não vira alvo
        (só referência): alvo perto do teto ensina a saturar.
    so_com_curva: (v17) título sem `<curvas>/<título>.curva.json` fica fora (a curva do ator EN só existe nos títulos com
        a faixa EN disponível).
    raiva_forte: (dB, semitons) acima do normal da voz (volume_db, tom_st de etiquetar.py). Raiva ou grito com volume e
        tom pelo menos esses vira reforço (entra repetir_reforco vezes); raiva "normal" com volume e tom abaixo do normal
        da voz passa a neutra (adaptador v10: a escuta da v34 achou raiva sem força em 0:33, 3:46 e 4:18, com o tom
        gerado 5 a 11 semitons abaixo do ator).
    prosodia: pasta de prosodia.py (adaptador v11); o alvo ganha o texto com as marcas de tom e ênfase por palavra
        (`texto_marcado`), que amostra() usa em vez do texto puro (salvo a fração `sem_marca`).
    curvas: pasta de curvas.py (adaptador v12); o alvo ganha a curva de tom e volume por quadro (`curva`), que entra no
        modelo pelo codificador de docker/dublador/curva.py (salvo a fração `sem_curva`).
    nivel: pasta com `<título>.json` (v21): por fala, o volume médio do ator menos o normal do personagem (dB) ou null.
    ref_contraste (v23): com grupos e nível, a referência sai da metade das candidatas com o nível mais oposto ao do alvo
        (alvo calmo, referência animada; alvo forte, referência calma), para a voz não copiar a energia da amostra.
    calmas: (dB, vezes) (v21): par neutro com nível do ator até esse dB entra `vezes` vezes a mais (faltam calmas no v17).
    grupos: pasta com `<título>.json` (v21): o grupo de voz (personagem) de cada fala ou null. A referência passa a ser sorteada
        entre as neutras do mesmo grupo com semelhança de SEMELHANCA_GRUPO ou mais, em vez das mais parecidas com o alvo: a
        ECAPA aproxima falas de mesma intensidade, e a mais parecida já entregava ao modelo o nível do alvo.
    alvos: pasta de alvos_volume.py (v22): tokens do alvo com o volume da fala em relação ao personagem; a referência continua
        a de `falas` (RMS 0,1). Fala sem esses tokens não vira alvo.
    quarentena: `quarentena.json` de preparar_en.py (v22): falas em que a voz do ator não coincide com a da dublagem não viram alvo.
    tons: pasta de prosodia.py (v13): a curva do par passa a ser relativa à REFERÊNCIA do par — tom + (normal da fala −
        mediana do tom da referência) e volume + (nível da fala − nível da referência). Sem isso o tom é relativo ao
        "normal" das falas de voz parecida pela ECAPA, que junta falas com a mesma emoção e apaga a subida (mediana de
        0,01 st acima do normal nos gritos, contra 1,04 st acima da referência neutra), e o volume é relativo à própria
        fala (nenhuma informação de nível): o modelo nunca aprendeu o que é "mais alto e mais agudo que a referência",
        que é o que a curva do ator traz na dublagem.
    """
    rng = random.Random(semente)
    pares, avaliacao = [], []
    todos_emocao, todos_neutras = [], []
    resumo: dict = {"titulos": {}, "instrucoes": {}, "rotulos": rotulos_de, "por_classe": por_classe}
    # Reforços (reforcos.py): perguntas da dublagem cujo tom sobe no fim e sussurros de verdade (pouca voz sonora) entram
    # repetir_reforco vezes; as falas etiquetadas "whisper" que não são sussurro passam a "normal".
    sobem, sussurros, falsos = set(), set(), set()
    if reforcos:
        with open(reforcos, encoding="utf-8") as arq:
            dados_reforco = json.load(arq)
        sobem = {(t, i) for t, i, _ in dados_reforco["perguntas_sobem"]}
        sussurros = {(t, i) for t, i, _ in dados_reforco["sussurros"]}
        falsos = {(t, i) for t, i, _ in dados_reforco["sussurros_falsos"]}
    obrigatorios: list[dict] = []
    for caminho in sorted(glob.glob(os.path.join(pasta, "falas", "*.rotulos.json"))):
        nome = os.path.basename(caminho)[: -len(".rotulos.json")]
        if nome in excluir or (so_com_curva and not (curvas and os.path.exists(os.path.join(curvas, f"{nome}.curva.json")))):
            resumo.setdefault("excluidos", []).append(nome)  # título de teste: nem alvo nem referência
            continue
        with open(os.path.join(pasta, "falas", f"{nome}.json"), encoding="utf-8") as arq:
            falas = json.load(arq)
        with open(caminho, encoding="utf-8") as arq:
            rotulos = json.load(arq)
        if rotulos_de == "audio":
            with open(os.path.join(pasta, "falas", f"{nome}.emo2vec.json"), encoding="utf-8") as arq:
                rotulos = [rotulo_audio(e, r) for e, r in zip(json.load(arq), rotulos)]
        rotulos = [{**r, "entrega": "normal"} if (nome, k) in falsos else r for k, r in enumerate(rotulos)]
        fortes = set()
        if raiva_forte:
            db_min, st_min = raiva_forte
            for k, r in enumerate(rotulos):
                v, st = r.get("volume_db") or 0, r.get("tom_st") or 0
                if (r["emocao"] == "angry" or r["entrega"] == "shouting") and v >= db_min and st >= st_min:
                    fortes.add(k)
                elif r["emocao"] == "angry" and r["entrega"] == "normal" and v <= 0 and st <= 0:
                    rotulos[k] = {**r, "emocao": "neutral"}
                    resumo["raivas_fracas"] = resumo.get("raivas_fracas", 0) + 1
            resumo["raivas_fortes"] = resumo.get("raivas_fortes", 0) + len(fortes)
        marcadas = [None] * len(falas)
        if prosodia and os.path.exists(os.path.join(prosodia, f"{nome}.prosodia.json")):
            with open(os.path.join(prosodia, f"{nome}.prosodia.json"), encoding="utf-8") as arq:
                marcadas = [m["texto"] if m else None for m in json.load(arq)]
            resumo["marcadas"] = resumo.get("marcadas", 0) + sum(1 for m in marcadas if m)
        tons_titulo = [None] * len(falas)
        if tons and os.path.exists(os.path.join(tons, f"{nome}.prosodia.json")):
            with open(os.path.join(tons, f"{nome}.prosodia.json"), encoding="utf-8") as arq:
                tons_titulo = json.load(arq)
        qual_titulo = [None] * len(falas)
        if qualidade and os.path.exists(os.path.join(qualidade, f"{nome}.qualidade.json")):
            with open(os.path.join(qualidade, f"{nome}.qualidade.json"), encoding="utf-8") as arq:
                qual_titulo = json.load(arq)
            resumo["com_qualidade"] = resumo.get("com_qualidade", 0) + sum(1 for q in qual_titulo if q)
        curvas_titulo = [None] * len(falas)
        if curvas and os.path.exists(os.path.join(curvas, f"{nome}.curva.json")):
            with open(os.path.join(curvas, f"{nome}.curva.json"), encoding="utf-8") as arq:
                curvas_titulo = json.load(arq)
            resumo["com_curva"] = resumo.get("com_curva", 0) + sum(1 for c in curvas_titulo if c)
        if alonga and os.path.exists(os.path.join(alonga, f"{nome}.json")):
            # v18 (--alonga): o canal do progresso leva só a vogal esticada do ator (curvas.alongamentos), 0/1 por quadro
            with open(os.path.join(alonga, f"{nome}.json"), encoding="utf-8") as arq:
                mascaras = json.load(arq)
            curvas_titulo = [{**c, "prog": [float(v) for v in m]} if c and k < len(mascaras) and (m := mascaras[k]) else c
                             for k, c in enumerate(curvas_titulo)]
            resumo["com_alongamento"] = resumo.get("com_alongamento", 0) + sum(1 for m in mascaras if m and any(m))
        emo_titulo = [None] * len(falas)
        if emo and os.path.exists(os.path.join(emo, f"{nome}.json")):
            # v19 (--emo): vetor de atuação do ator por trecho (v19/emo_pca.py), vai na curva como "emo"
            with open(os.path.join(emo, f"{nome}.json"), encoding="utf-8") as arq:
                emo_titulo = json.load(arq)
            curvas_titulo = [{**c, "emo": emo_titulo[k]} if c and k < len(emo_titulo) and emo_titulo[k] else c
                             for k, c in enumerate(curvas_titulo)]
            resumo["com_emo"] = resumo.get("com_emo", 0) + sum(1 for c in curvas_titulo if c and c.get("emo"))
        if nivel and os.path.exists(os.path.join(nivel, f"{nome}.json")):
            with open(os.path.join(nivel, f"{nome}.json"), encoding="utf-8") as arq:
                niveis = json.load(arq)
            curvas_titulo = [{**c, "nivel": niveis[k]} if c and niveis[k] is not None else c for k, c in enumerate(curvas_titulo)]
            resumo["com_nivel"] = resumo.get("com_nivel", 0) + sum(1 for c in curvas_titulo if c and "nivel" in c)
        tokens = torch.load(os.path.join(pasta, "falas", f"{nome}.tokens.pt"))
        tokens_alvo = torch.load(os.path.join(alvos, f"{nome}.tokens.pt")) if alvos else tokens
        fora = set()
        if quarentena:
            with open(quarentena, encoding="utf-8") as arq:
                fora = set(json.load(arq)[nome])
            resumo["quarentena"] = resumo.get("quarentena", 0) + len(fora)
        ecapa = np.load(os.path.join(pasta, "falas", f"{nome}.ecapa.npy"))
        sem = ecapa @ ecapa.T
        residuo = os.path.join(pasta, "falas", f"{nome}.residuo.json")
        sujas = set()
        if residuo_max is not None and os.path.exists(residuo):
            with open(residuo, encoding="utf-8") as arq:
                sujas = {k for k, d in enumerate(json.load(arq)) if d is not None and d > residuo_max}
            resumo.setdefault("residuo_fora", {})[nome] = len(sujas)
        altos = set()
        if pico_max is not None and curvas and os.path.exists(os.path.join(curvas, f"{nome}.pico.json")):
            with open(os.path.join(curvas, f"{nome}.pico.json"), encoding="utf-8") as arq:
                altos = {k for k, d in enumerate(json.load(arq)) if d is not None and d > pico_max}
            resumo["pico_fora"] = resumo.get("pico_fora", 0) + len(altos)
        neutras = np.array([k not in sujas and r["emocao"] == "neutral" and r["entrega"] == "normal"
                            and REFERENCIA_MIN <= f["fim"] - f["inicio"] <= REFERENCIA_MAX and abs(r["volume_db"] or 0) < 6
                            for k, (f, r) in enumerate(zip(falas, rotulos))])
        grupo = None
        if grupos:
            with open(os.path.join(grupos, f"{nome}.json"), encoding="utf-8") as arq:
                grupo = np.array([-1 if g is None else g for g in json.load(arq)])
        com_emocao, so_neutras, sem_fim = [], [], 0
        for i, (f, r) in enumerate(zip(falas, rotulos)):
            if (r["emocao"] is None or r["vizinhos"] < MIN_VIZINHOS or tokens[i].shape[1] > MAX_TOKENS_ALVO
                    or i in sujas or i in altos or i in fora or tokens_alvo[i] is None):
                continue
            if f.get("fim_limpo") is False:
                # Alvo que não termina em silêncio ensina a terminar seco (ver preparar.py); ainda serve de referência.
                sem_fim += 1
                continue
            if grupo is None:
                candidatas = np.flatnonzero(neutras & (sem[i] >= SEMELHANCA_REFERENCIA))
            else:
                candidatas = np.flatnonzero(neutras & (grupo == grupo[i]) & (grupo[i] >= 0) & (sem[i] >= SEMELHANCA_GRUPO))
                sorteio = random.Random(f"{semente}/{nome}/{i}")
            candidatas = candidatas[candidatas != i]
            if len(candidatas) == 0:
                continue
            nivel_i = (curvas_titulo[i] or {}).get("nivel")
            if grupo is not None and ref_contraste and nivel_i is not None:
                niv = np.array([(curvas_titulo[k] or {}).get("nivel") if (curvas_titulo[k] or {}).get("nivel") is not None else np.nan
                                for k in candidatas], dtype=float)
                if np.isfinite(niv).any():
                    ordem = np.argsort(-niv if nivel_i <= 0 else niv)  # nan vai para o fim nas duas ordens
                    ordem = [k for k in ordem if np.isfinite(niv[k])]
                    candidatas = candidatas[ordem[: max(2, (len(ordem) + 1) // 2)]]
                    resumo["ref_contraste"] = resumo.get("ref_contraste", 0) + 1
            melhores = candidatas[np.argsort(-sem[i, candidatas])][:2] if grupo is None else np.array(sorteio.sample(list(candidatas), min(2, len(candidatas))))
            emocional = instrucao(r) != SOTAQUE
            for j in (melhores if emocional else melhores[:1]):
                par = {"titulo": nome, "alvo": i, "tokens_alvo": tokens_alvo[i], "tokens_referencia": tokens[j], "referencia": int(j), "texto": f["texto"],
                       "texto_referencia": pontuado(falas[j]["texto"]),
                       # v19 (--emo-sem-rotulo): com o vetor de atuação, a emoção sai da instrução (fica a entrega)
                       "instrucao": instrucao({**r, "emocao": None}) if emo_sem_rotulo and curvas_titulo[i] and curvas_titulo[i].get("emo") else instrucao(r),
                       "semelhanca": round(float(sem[i, j]), 3), "texto_marcado": marcadas[i],
                       "curva": com_qualidade(relativa_referencia(curvas_titulo[i], falas[i], falas[j], tons_titulo[i], tons_titulo[j])
                                              if tons else curvas_titulo[i], qual_titulo[i], qual_titulo[j])}
                (com_emocao if emocional else so_neutras).append(par)
                if (nome, i) in sobem or (nome, i) in sussurros or i in fortes:
                    obrigatorios.append(par)
        if not por_classe:  # como no adaptador v1: neutras limitadas por título
            rng.shuffle(so_neutras)
            so_neutras = so_neutras[: int(len(com_emocao) * neutras_por_emocao)]
        # Sons sem palavra (preparar_sons.py): risada e suspiro da dublagem, com a referência neutra mais parecida com a
        # fala vizinha (a mesma pessoa); o texto é a marca não verbal do OmniVoice.
        n_sons = 0
        for pasta_sons in ([sons] if isinstance(sons, str) else (sons or [])):
            if not os.path.exists(os.path.join(pasta_sons, f"{nome}.json")):
                continue
            with open(os.path.join(pasta_sons, f"{nome}.json"), encoding="utf-8") as arq:
                lista_sons = json.load(arq)
            tokens_sons = torch.load(os.path.join(pasta_sons, f"{nome}.tokens.pt"))
            ref_sons = os.path.join(pasta_sons, f"{nome}.ref.pt")
            tokens_ref = torch.load(ref_sons) if os.path.exists(ref_sons) else None
            for k, som in enumerate(lista_sons):
                if som.get("ref_propria"):  # preparar_risadas_en.py: risada do ator com fala neutra dele, em inglês
                    for _ in range(repetir_sons * som.get("repetir", 1)):
                        com_emocao.append({"titulo": nome, "alvo": f"{os.path.basename(pasta_sons)}{k}", "tokens_alvo": tokens_sons[k],
                                           "tokens_referencia": tokens_ref[k], "referencia": -1, "texto": som["texto"],
                                           "texto_referencia": pontuado(som["texto_referencia"]), "instrucao": SOTAQUE,
                                           "som": som["tipo"], "semelhanca": 1.0})
                    n_sons += 1
                    continue
                v = som["vizinha"]
                candidatas = np.flatnonzero(neutras & (sem[v] >= SEMELHANCA_REFERENCIA_SOM))
                if len(candidatas) == 0:
                    continue
                j = int(candidatas[np.argmax(sem[v, candidatas])])
                for _ in range(repetir_sons * som.get("repetir", 1)):  # preparar_risadas.py: a soprada entra mais vezes
                    com_emocao.append({"titulo": nome, "alvo": f"som{k}", "tokens_alvo": tokens_sons[k], "tokens_referencia": tokens[j],
                                       "referencia": j, "texto": som["texto"], "texto_referencia": pontuado(falas[j]["texto"]),
                                       "instrucao": SOTAQUE, "som": som["tipo"], "semelhanca": round(float(sem[v, j]), 3)})
                n_sons += 1
        todos_emocao += com_emocao
        todos_neutras += so_neutras
        resumo["titulos"][nome] = {"falas": len(falas), "com_emocao": len(com_emocao) - n_sons * repetir_sons, "neutras": len(so_neutras),
                                   "sem_fim_em_silencio": sem_fim, "sons": n_sons}
    if por_classe:
        por_instrucao: dict = {}
        for par in todos_emocao:
            por_instrucao.setdefault(par.get("som") or par["instrucao"], []).append(par)
        todos_emocao = []
        for lista in por_instrucao.values():
            rng.shuffle(lista)
            todos_emocao += lista[:por_classe]
        rng.shuffle(todos_neutras)
        todos_neutras = todos_neutras[: int(len(todos_emocao) * neutras_por_emocao)]
    resumo["reforcos"] = {"perguntas_sobem": len(sobem), "sussurros": len(sussurros), "sussurros_falsos": len(falsos),
                          "pares_reforcados": len(obrigatorios), "repetir": repetir_reforco}
    todos_emocao += [{**par, "reforco": True} for par in obrigatorios for _ in range(repetir_reforco)]
    if calmas:
        baixas = [par for par in todos_neutras if (par["curva"] or {}).get("nivel") is not None and par["curva"]["nivel"] <= calmas[0]]
        todos_neutras += [{**par, "calma": True} for par in baixas for _ in range(int(calmas[1]))]
        resumo["neutras_calmas"] = {"ate_db": calmas[0], "pares": len(baixas), "vezes_a_mais": int(calmas[1])}
    for par in todos_emocao + todos_neutras:
        chave = int(hashlib.md5(f"{par['titulo']}/{par['alvo']}".encode()).hexdigest(), 16)
        (avaliacao if chave % 33 == 0 else pares).append(par)
        chave_resumo = par.get("som") or par["instrucao"]
        resumo["instrucoes"][chave_resumo] = resumo["instrucoes"].get(chave_resumo, 0) + 1
    return pares, avaliacao, resumo


class TokenizadorNaoVerbal:
    """O tokenizador de texto com a marca não verbal ([laughter], [sigh]) tokenizada sozinha, como na geração
    (omnivoice.models.omnivoice._tokenize_with_nonverbal_tags); o resto passa direto."""

    def __init__(self, base):
        self.base = base

    def __getattr__(self, nome):
        return getattr(self.base, nome)

    def __call__(self, texto, *args, **kwargs):
        from omnivoice.models.omnivoice import _NONVERBAL_PATTERN, _tokenize_with_nonverbal_tags

        if isinstance(texto, str) and _NONVERBAL_PATTERN.search(texto) and kwargs.get("return_tensors") == "pt":
            ids = _tokenize_with_nonverbal_tags(texto, self.base)
            return type("Saida", (), {"input_ids": ids, "attention_mask": torch.ones_like(ids)})()
        return self.base(texto, *args, **kwargs)


def amostra(par: dict, sem_condicao: float = 0.0, sem_marca: float = 0.2) -> dict:
    """Amostra para o processador do OmniVoice; com `curva` no par, a chave "curva" leva a curva crua do alvo (o
    processador a ignora; Lotes a transforma em quadros), menos no ramo sem condição."""
    ref, alvo = par["tokens_referencia"].long(), par["tokens_alvo"].long()
    if par.get("texto_marcado") and random.random() >= sem_marca:
        par = {**par, "texto": par["texto_marcado"]}
    if sem_condicao and random.random() < sem_condicao:
        # Ramo sem condição do CFG: na geração o OmniVoice também prevê só com os tokens da fala (sem texto, referência
        # nem instrução) e amplia a diferença; o adaptador fica ligado nesse ramo, então precisa treiná-lo. Sem
        # clean_start_token_idx o processador tira a condição (drop_cond_ratio = 1 na config).
        return {"audio_tokens": alvo, "label": {"text": par["texto"].strip(), "language_id": "pt"}}
    return {
        "curva": par.get("curva"),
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

    def __init__(self, pares, processador, colador, tokens_lote, semente=0, repetir=True, sem_condicao=0.0, sem_marca=0.2,
                 sem_curva=0.2, deformar=0.15, sem_ritmo=1.0, sem_qualidade=1.0):
        self.pares, self.processador, self.colador, self.sem_condicao = pares, processador, colador, sem_condicao
        self.sem_marca, self.sem_curva, self.deformar, self.sem_ritmo = sem_marca, sem_curva, deformar, sem_ritmo
        self.sem_qualidade = sem_qualidade
        self.so_pausa = False  # v15 (--so-pausa): o ritmo leva só a pausa, o progresso fica em zero
        self.alonga = False  # v18 (--alonga): o progresso volta, mas é a máscara da vogal esticada
        self.sem_nivel = 1.0  # v21 (--nivel): fração das amostras com curva que treina sem o nível da fala
        self.sem_emo = 1.0  # v19 (--emo): fração das amostras com curva que treina sem o vetor de atuação
        self.fracao_volume = 0.0  # v16 (--volume): fração das vezes em que o alvo reforçado entra
        self.rng_curva = np.random.default_rng(semente)
        self.tokens_lote, self.semente, self.repetir, self.epoca = tokens_lote, semente, repetir, 0

    def _processar(self, par):
        span = None
        v = par.get("volume")
        if v and self.rng_curva.random() < self.fracao_volume:
            # v16: a palavra mais forte no áudio e na curva (só ali; o resto desce o que a média subiu)
            db = list(par["curva"]["db"])
            vivos = [d for d in db if d is not None]
            sobe = 10 * np.log10(1 + (len(range(v["ini_curva"], v["fim_curva"])) / max(1, len(db))) * (10 ** (v["ganho"] / 10) - 1))
            db = [None if d is None else d + (v["ganho"] if v["ini_curva"] <= k < v["fim_curva"] else 0.0) - sobe for k, d in enumerate(db)]
            par = {**par, "tokens_alvo": v["tokens"], "curva": {**par["curva"], "db": db}} if vivos else par
            span = (v["ini"], v["fim"])
        a = amostra(par, self.sem_condicao, self.sem_marca)
        bruta = a.pop("curva", None)
        s = self.processador(a)
        s["curva"] = None
        s["span"] = span
        if bruta and self.rng_curva.random() >= self.sem_curva:
            n = par["tokens_alvo"].shape[1]
            com_ritmo = "prog" in bruta and self.rng_curva.random() >= self.sem_ritmo
            com_qual = "incl" in bruta and self.rng_curva.random() >= self.sem_qualidade
            s["curva"] = torch.from_numpy(curva.quadros(bruta["st"], bruta["db"], n, self.deformar, self.rng_curva,
                                                        prog=bruta.get("prog") if com_ritmo and (self.alonga or not self.so_pausa) else None,
                                                        pausa=bruta.get("pausa") if com_ritmo else None,
                                                        qual=bruta if com_qual else None,
                                                        emo=bruta.get("emo") if self.rng_curva.random() >= self.sem_emo else None,
                                                        nivel=bruta.get("nivel") if self.sem_nivel < 1 and self.rng_curva.random() >= self.sem_nivel else None))
        return s

    def set_epoch(self, epoca):
        self.epoca = epoca

    def _lotes(self, rng):
        processadas = [self._processar(p) for p in self.pares]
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
                saida = self.colador(lote)
                if any(s["curva"] is not None for s in lote):
                    saida["curvas"] = [s["curva"] for s in lote]
                    if any(s.get("span") for s in lote):
                        saida["spans"] = [s.get("span") if s["curva"] is not None else None for s in lote]
                yield saida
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
    p.add_argument("--rotulos", choices=["texto", "audio"], default="texto", help="v1: texto; v2: audio")
    p.add_argument("--por-classe", type=int, default=0, help="máximo de pares por instrução (0 = sem limite)")
    p.add_argument("--guardar", type=int, default=0, help="salva o adaptador a cada N passos (0 = só no fim)")
    p.add_argument("--so-pares", action="store_true", help="só mostra o resumo dos pares, sem treinar")
    p.add_argument("--excluir", nargs="*", default=[], help="títulos de teste, fora do treino (ex.: sorveteiro)")
    p.add_argument("--neutras", type=float, default=NEUTRAS_POR_EMOCAO, help="neutras por fala com emoção")
    p.add_argument("--sons", nargs="+", help="pastas de preparar_sons.py, preparar_risadas.py, filtrar_risadas.py ou "
                   "preparar_risadas_en.py (som com a marca não verbal)")
    p.add_argument("--repetir-sons", type=int, default=1, help="quantas vezes cada som entra (são poucos)")
    p.add_argument("--reforcos", help="saída de reforcos.py (perguntas que sobem, sussurros de verdade)")
    p.add_argument("--repetir-reforco", type=int, default=1, help="quantas vezes a mais cada reforço entra")
    p.add_argument("--pico-max", type=float, help="v17: fala com pico (curvas/<título>.pico.json) acima deste dBFS não vira alvo")
    p.add_argument("--so-com-curva", action="store_true", help="v17: só os títulos com curvas/<título>.curva.json")
    p.add_argument("--residuo-max", type=float, help="deixa de fora as falas com resíduo (residuo.py) acima deste dB")
    p.add_argument("--raiva-forte", nargs=2, type=float, metavar=("DB", "ST"),
                   help="raiva/grito com volume e tom pelo menos isso acima do normal da voz vira reforço (v10: 3 2)")
    p.add_argument("--prosodia", help="pasta de prosodia.py: texto do alvo com marcas de tom e ênfase por palavra (v11)")
    p.add_argument("--sem-marca", type=float, default=0.2, help="fração das amostras com marcas que treina sem elas")
    p.add_argument("--curvas", help="pasta de curvas.py: curva de tom e volume por quadro do alvo, por um codificador (v12)")
    p.add_argument("--sem-curva", type=float, default=0.2, help="fração das amostras com curva que treina sem ela")
    p.add_argument("--lr-curva", type=float, default=1e-3, help="taxa de aprendizado do codificador da curva")
    p.add_argument("--deformar", type=float, default=0.15, help="deformação de tempo aleatória da curva no treino")
    p.add_argument("--ritmo", action="store_true",
                   help="v13: a curva leva também o ritmo (prog, pausa de curvas.py com a transcrição); codificador de 6 entradas")
    p.add_argument("--so-pausa", action="store_true",
                   help="v15: com --ritmo, a curva leva só a pausa (o progresso fica em zero; ele picotou o v13)")
    p.add_argument("--sem-ritmo", type=float, default=0.2, help="fração das amostras com curva que treina sem o ritmo")
    p.add_argument("--peso-enfase", type=float, default=0.0,
                   help="v13: peso a mais na perda dos quadros em que a curva sai do normal (0 = perda do OmniVoice)")
    p.add_argument("--volume", help="v16: pasta de reforco_volume.py (o alvo com uma palavra mais forte e o trecho)")
    p.add_argument("--fracao-volume", type=float, default=0.5, help="v16: fração das vezes em que o alvo com reforço usa a versão forte")
    p.add_argument("--peso-volume", type=float, default=3.0, help="v16: peso a mais na perda dos quadros da palavra reforçada")
    p.add_argument("--salvar-pares", help="com --so-pares: grava [[título, alvo], ...] dos pares (entrada do reforco_volume.py)")
    p.add_argument("--tons", help="v13: pasta de prosodia.py; curva relativa à referência do par (tom e nível)")
    p.add_argument("--qualidade", help="v14: pasta de qualidade.py; a curva leva a qualidade da voz (esforço, hnr, tremor) "
                                       "relativa à referência do par; codificador de 10 entradas")
    p.add_argument("--alonga", help="v18: pasta de máscaras de vogal esticada (<título>.json, curvas.alongamentos); vão no "
                                    "canal do progresso, também com --so-pausa")
    p.add_argument("--emo", help="v19: pasta do vetor de atuação do ator (<título>.json, v19/emo_pca.py); codificador de 19 entradas")
    p.add_argument("--emo-sem-rotulo", action="store_true", help="v19: nas falas com vetor, a instrução fica sem a emoção")
    p.add_argument("--sem-emo", type=float, default=0.2, help="v19: fração das amostras com curva que treina sem o vetor")
    p.add_argument("--nivel", help="v21: pasta do nível da fala do ator (<título>.json, dB acima do normal do personagem); "
                                   "codificador de 21 entradas")
    p.add_argument("--sem-nivel", type=float, default=0.2, help="v21: fração das amostras com curva que treina sem o nível")
    p.add_argument("--grupos", help="v21: pasta com o grupo de voz de cada fala; a referência é sorteada dentro do grupo")
    p.add_argument("--alvos", help="v22: pasta de alvos_volume.py (tokens do alvo com o volume em relação ao personagem)")
    p.add_argument("--quarentena", help="v22: quarentena.json de preparar_en.py; essas falas não viram alvo")
    p.add_argument("--calmas-ativacao", nargs=3, metavar=("JSON", "LIMITE", "VEZES"), help="v24: alvo com ativação (dim_medir.py, chave título|índice) até LIMITE entra VEZES a mais")
    p.add_argument("--ref-contraste", action="store_true", help="v23: referência com o nível oposto ao do alvo (precisa de --grupos e --nivel)")
    p.add_argument("--calmas", nargs=2, type=float, metavar=("DB", "VEZES"), help="v21: neutra com nível do ator até DB entra VEZES a mais")
    p.add_argument("--sem-qualidade", type=float, default=0.2, help="fração das amostras com curva que treina sem a qualidade")
    p.add_argument("--pares-extras", help="v20: arquivo .pt com pares já prontos (tokens do alvo e da referência, textos, "
                                          "instrução, \"aval\"), somados aos da mistura (ex.: sussurro com referência sussurrada)")
    p.add_argument("--repetir-extras", type=int, default=1, help="v20: quantas vezes cada par extra de treino entra")
    p.add_argument("--inicial", help="pasta de um adaptador já treinado para começar dele (ex.: o v5)")
    p.add_argument("--sem-condicao", type=float, default=0.0,
                   help="fração das amostras sem condição, para o ramo sem condição do CFG (v1 e v2: 0; o OmniVoice: 0,1)")
    a = p.parse_args()
    entradas_curva = 21 if a.nivel else 19 if a.emo else (10 if a.qualidade else (6 if a.ritmo else 3))  # v21 / v19 / v14 e v15 / v13 / v12

    if torch.cuda.is_available():  # no Windows passar de 12 GB transborda para a RAM (10x lento)
        torch.cuda.set_per_process_memory_fraction(11 / 12)
    from huggingface_hub import snapshot_download

    pares, avaliacao, resumo = montar_pares(a.dados, rotulos_de=a.rotulos, por_classe=a.por_classe, excluir=tuple(a.excluir),
                                            neutras_por_emocao=a.neutras, sons=a.sons, repetir_sons=a.repetir_sons,
                                            reforcos=a.reforcos, repetir_reforco=a.repetir_reforco,
                                            residuo_max=a.residuo_max,
                                            raiva_forte=tuple(a.raiva_forte) if a.raiva_forte else None,
                                            prosodia=a.prosodia, curvas=a.curvas, tons=a.tons, qualidade=a.qualidade, alonga=a.alonga,
                                            emo=a.emo, emo_sem_rotulo=a.emo_sem_rotulo, nivel=a.nivel, calmas=tuple(a.calmas) if a.calmas else None, grupos=a.grupos, ref_contraste=a.ref_contraste,
                                            pico_max=a.pico_max, so_com_curva=a.so_com_curva, alvos=a.alvos, quarentena=a.quarentena)
    if a.calmas_ativacao:  # v24: alvos calmos pela ativação da voz (msp-dim), não pelo volume, entram VEZES a mais
        ativ = json.load(open(a.calmas_ativacao[0], encoding="utf-8")); lim, vezes = float(a.calmas_ativacao[1]), int(a.calmas_ativacao[2])
        nota = lambda par: (ativ.get(f"{par['titulo']}|{par['alvo']}") or {}).get("ativacao")
        calmos = [par for par in pares if not par.get("som") and nota(par) is not None and nota(par) <= lim]
        medidos = [nota(par) for par in pares if nota(par) is not None]
        pares += [{**par, "calma_ativacao": True} for par in calmos for _ in range(vezes)]
        resumo["calmas_ativacao"] = {"ate": lim, "pares": len(calmos), "de": len(medidos), "vezes_a_mais": vezes,
                                     "fracao_antes": round(len(calmos) / max(1, len(medidos)), 3)}
    if a.pares_extras:
        extras = torch.load(a.pares_extras)
        pares += [e for e in extras if not e.get("aval") for _ in range(a.repetir_extras)]
        avaliacao += [e for e in extras if e.get("aval")]
        resumo["extras"] = {"pares": len(extras), "avaliacao": sum(1 for e in extras if e.get("aval")), "repetir": a.repetir_extras}
    print(json.dumps(resumo, ensure_ascii=False, indent=1), flush=True)
    print(f"pares: treino {len(pares)}, avaliação {len(avaliacao)}", flush=True)
    if a.so_pares:
        if a.salvar_pares:
            with open(a.salvar_pares, "w", encoding="utf-8") as arq:
                json.dump(sorted({(p["titulo"], p["alvo"]) for p in pares + avaliacao}, key=str), arq)
        return
    if a.volume:  # v16: o alvo com a palavra reforçada (reforco_volume.py) vai junto do par
        cache_volume, n_volume = {}, 0
        for par in pares + avaliacao:
            t = par["titulo"]
            if t not in cache_volume:
                m = os.path.join(a.volume, f"{t}.volume.json")
                cache_volume[t] = (json.load(open(m, encoding="utf-8")), torch.load(os.path.join(a.volume, f"{t}.volume.pt")))                     if os.path.exists(m) else ({}, {})
            meta, toks = cache_volume[t]
            k = str(par["alvo"])
            if k in meta and par.get("curva") and par["alvo"] in toks:
                par["volume"] = {**meta[k], "tokens": toks[par["alvo"]]}
                n_volume += 1
        print(f"pares com reforço de volume: {n_volume}", flush=True)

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
        drop_cond_ratio=1.0 if a.sem_condicao else 0.0,  # só chega às amostras sem clean_start (as sem condição)
        use_pinyin_ratio=0.0,
        logging_steps=25,
        eval_steps=100,
        save_steps=a.guardar or 10**9,
        num_workers=0,
        warmup_type="ratio",
        warmup_ratio=0.05,
    )
    modelo, tokenizador = build_model_and_tokenizer(config)
    for parametro in modelo.parameters():
        parametro.requires_grad_(False)
    modelo.to(torch.bfloat16)  # pesos congelados em bf16; o adaptador fica em fp32
    trocados = lora.aplicar(modelo, a.r, a.alpha, dropout=0.05)
    if a.curvas:
        curva.instalar(modelo, entradas_curva)
        avancar = modelo.forward

        def forward_com_curva(*args, curvas=None, spans=None, **kwargs):
            modelo._curvas = curvas
            try:
                if not ((a.peso_enfase or (a.volume and a.peso_volume)) and curvas is not None and kwargs.get("labels") is not None):
                    return avancar(*args, **kwargs)
                rotulos = kwargs.pop("labels")
                saida = avancar(*args, **kwargs)
                saida.loss = perda_com_enfase(saida.logits, rotulos, kwargs.get("audio_mask", args[1] if len(args) > 1 else None), curvas, spans)
                return saida
            finally:
                modelo._curvas = None

        def perda_com_enfase(logits, rotulos, mascara, curvas, spans=None):
            """A perda do OmniVoice (média por camada de código, pesos da config), com peso 1 + peso_enfase nos quadros do
            alvo em que a curva sai do normal (tom > 3 st acima/abaixo ou volume > 4 dB acima da referência)."""
            pesos = torch.ones(rotulos.shape[0], rotulos.shape[-1], device=logits.device)
            for i, c in enumerate(curvas):
                if c is None or mascara is None:
                    continue
                pos = torch.nonzero(mascara[i]).flatten()[-c.shape[0]:]
                forte = ((c[:, 0].abs() * curva.ESCALA > 3) | (c[:, 1] * curva.ESCALA > 4)).to(logits.device)
                pesos[i, pos] += a.peso_enfase * forte.float()
                if spans and spans[i]:  # v16: a palavra reforçada pesa mais
                    pesos[i, pos[spans[i][0]:spans[i][1]]] += a.peso_volume
            por_token = torch.nn.functional.cross_entropy(logits.permute(0, 3, 1, 2).float(), rotulos, reduction="none", ignore_index=-100)
            valido = (rotulos != -100).float() * pesos[:, None, :]
            por_camada = (por_token * valido).sum(dim=(0, 2)) / valido.sum(dim=(0, 2)).clamp(min=1.0)
            w = torch.tensor(modelo.normalized_audio_codebook_weights, device=logits.device)
            return (por_camada * w).sum()

        modelo.forward = forward_com_curva
    treinaveis = lora.parametros(modelo)
    if a.inicial:  # continua de um adaptador (mesmo r e alpha): só os pesos, o LoRA já está aplicado
        from safetensors.torch import load_file

        pesos = load_file(os.path.join(a.inicial, "lora.safetensors"))
        faltando = {n for n in treinaveis if not n.startswith(curva.NOME + ".")} - set(pesos)
        if faltando:
            raise ValueError(f"adaptador inicial sem {len(faltando)} pesos")
        if a.ritmo or a.qualidade or a.emo or a.nivel:  # de menos entradas (v12: 3, v13: 6): colunas novas do codificador em zero
            pesos = curva.ampliar(pesos, entradas_curva)
        modelo.load_state_dict({n: p.to(next(modelo.parameters()).device) for n, p in pesos.items()}, strict=False)
        print(f"começando de {a.inicial}", flush=True)
    for parametro in treinaveis.values():
        parametro.requires_grad_(True)
    # Sem isto, lotes de 6000 tokens passam de 11 GB só de ativações (medido); refaz a ida de cada camada na volta.
    modelo.llm.gradient_checkpointing_enable(gradient_checkpointing_kwargs={"use_reentrant": False})
    print(f"LoRA em {len(trocados)} camadas, {sum(p.numel() for p in treinaveis.values()) / 1e6:.1f} M parâmetros",
          flush=True)

    processador = OmniVoiceSampleProcessor(
        text_tokenizer=TokenizadorNaoVerbal(tokenizador), num_channels=config.num_audio_codebook, audio_mask_id=config.audio_mask_id,
        prompt_ratio_range=config.prompt_ratio_range, mask_ratio_range=config.mask_ratio_range,
        drop_cond_ratio=config.drop_cond_ratio, language_ratio=config.language_ratio,
        use_pinyin_ratio=config.use_pinyin_ratio, instruct_ratio=config.instruct_ratio,
        only_instruct_ratio=config.only_instruct_ratio)
    colador = PaddingDataCollator(processador, config.batch_tokens)
    lotes_treino = Lotes(pares, processador, colador, a.tokens_lote, sem_condicao=a.sem_condicao, sem_marca=a.sem_marca,
                         sem_curva=a.sem_curva, deformar=a.deformar, sem_ritmo=a.sem_ritmo if a.ritmo else 1.0,
                         sem_qualidade=a.sem_qualidade if a.qualidade else 1.0)
    lotes_treino.so_pausa = a.so_pausa
    lotes_treino.alonga = bool(a.alonga)
    lotes_treino.sem_emo = a.sem_emo if a.emo else 1.0
    lotes_treino.sem_nivel = a.sem_nivel if a.nivel else 1.0
    lotes_treino.fracao_volume = a.fracao_volume if a.volume else 0.0
    por_epoca = len(lotes_treino._lotes(random.Random(0)))
    config.steps = a.teste or a.passos or max(1, math.ceil(por_epoca * a.epocas / a.acumular))
    print(f"lotes por época: {por_epoca}; passos: {config.steps}", flush=True)
    carregador = DataLoader(lotes_treino, batch_size=None, num_workers=0)
    carregador_aval = DataLoader(Lotes(avaliacao, processador, colador, a.tokens_lote, semente=1, repetir=False, sem_marca=a.sem_marca,
                                       sem_curva=a.sem_curva, deformar=0.0, sem_ritmo=0.0 if a.ritmo else 1.0,
                                       sem_qualidade=0.0 if a.qualidade else 1.0),
                                 batch_size=None, num_workers=0) if avaliacao and not a.teste else None
    if carregador_aval is not None:
        carregador_aval.dataset.so_pausa = a.so_pausa
        carregador_aval.dataset.alonga = bool(a.alonga)
        carregador_aval.dataset.sem_emo = 0.0 if a.emo else 1.0
        carregador_aval.dataset.sem_nivel = 0.0 if a.nivel else 1.0

    # O codificador da curva começa do zero (o LoRA vem do v10): aprende com lr maior (--lr-curva).
    grupos = [{"params": [p for n, p in treinaveis.items() if not n.startswith(curva.NOME + ".")], "lr": a.lr}]
    if a.curvas:
        grupos.append({"params": [p for n, p in treinaveis.items() if n.startswith(curva.NOME + ".")], "lr": a.lr_curva})
    otimizador = torch.optim.AdamW(grupos, lr=a.lr, weight_decay=0.0)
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
                "sotaque": SOTAQUE, "resumo": resumo, "rotulos": a.rotulos, "sem_condicao": a.sem_condicao, "lr": a.lr, "pares_extras": bool(a.pares_extras), "repetir_extras": a.repetir_extras, "tokens_lote": a.tokens_lote, "acumular": a.acumular,
                "excluidos": a.excluir, "neutras": a.neutras, "sons": bool(a.sons), "repetir_sons": a.repetir_sons,
                "inicial": a.inicial, "reforcos": bool(a.reforcos), "repetir_reforco": a.repetir_reforco, "raiva_forte": a.raiva_forte,
                "prosodia": bool(a.prosodia), "sem_marca": a.sem_marca,
                "curvas": bool(a.curvas), "sem_curva": a.sem_curva, "deformar": a.deformar, "lr_curva": a.lr_curva,
                "ritmo": a.ritmo, "so_pausa": a.so_pausa, "alonga": bool(a.alonga), "emo": bool(a.emo), "nivel": bool(a.nivel), "sem_nivel": a.sem_nivel, "calmas": a.calmas, "ref_contraste": a.ref_contraste, "calmas_ativacao": a.calmas_ativacao, "grupos": bool(a.grupos), "emo_sem_rotulo": a.emo_sem_rotulo, "sem_ritmo": a.sem_ritmo, "tons": bool(a.tons), "peso_enfase": a.peso_enfase, "volume": bool(a.volume), "fracao_volume": a.fracao_volume, "peso_volume": a.peso_volume, "entradas_curva": entradas_curva,
                "qualidade": bool(a.qualidade), "sem_qualidade": a.sem_qualidade,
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
