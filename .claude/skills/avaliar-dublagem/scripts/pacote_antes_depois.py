"""Pacote para outra IA (regra do usuário, 2026-12-16: todo antes/depois da nossa dublagem vai assim).

Gera três arquivos, com os blocos nos mesmos tempos nos dois áudios e bipes com o número do bloco:
  audio1-original-ingles-e-dublagem-profissional.mp3   cada cena em inglês e na dublagem profissional
  audio2-nossa-dublagem-antes-e-depois.mp3             a mesma cena na nossa dublagem, antes e depois
  prompt-com-mapa-dos-audios.md                        mapa dos dois, o que se sabe de errado e o pedido de melhorias

Uso: python pacote_antes_depois.py pedido.json pasta_de_saida
pedido.json:
  {"midia": "x.mkv", "faixa_ingles": "0:2", "faixa_profissional": "0:1", "legenda_profissional": "0:4",
   "antes": "dub45/x.mkv", "depois": "dub47/x.mkv",          (cada um com o .dublagem.json ao lado)
   "cenas": [{"inicio": 207.5, "fim": 222, "contexto": "o que acontece na cena"}],
   "mudou": ["o que mudou nesta rodada, com a fala"],
   "abertos": ["cada ponto que continua errado, com a fala em inglês, a nossa e a certa"],
   "testados": ["o que já foi testado e não serviu, com o resultado medido, para a IA não sugerir de novo"]}
O prompt pede dicas só para os "abertos" (pedido do usuário, 2026-12-17). Antes de listar, confira no .dublagem.json do DEPOIS se a
fala ainda está errada.
A cena cresce sozinha para não cortar uma fala no começo ou no fim (a IA acusou um corte que era do recorte).
Sem "legenda_profissional", o mapa manda a IA escrever o que ouvir. Confira o prompt antes de mandar.
"""
import json
import re
import subprocess
import sys
from pathlib import Path

import numpy as np

SR = 48000
FOLGA = 0.4


def audio(midia, faixa, inicio, dur):
    r = subprocess.run(["ffmpeg", "-nostdin", "-v", "error", "-ss", str(inicio), "-t", str(dur), "-i", str(midia), "-map", faixa,
                        "-vn", "-ac", "2", "-ar", str(SR), "-f", "f32le", "-"], capture_output=True, check=True)
    x = np.frombuffer(r.stdout, np.float32).reshape(-1, 2)
    n = int(dur * SR)
    return np.vstack([x[:n], np.zeros((max(0, n - len(x)), 2), np.float32)])


def tempo(s):
    d = round(s * 10)
    return f"{d // 600}:{d // 10 % 60:02d},{d % 10}"


def legenda(midia, faixa):
    s = subprocess.run(["ffmpeg", "-nostdin", "-v", "error", "-i", str(midia), "-map", faixa, "-f", "srt", "-"], capture_output=True,
                       check=True).stdout.decode("utf-8", "replace").replace("\r", "")
    seg = lambda t: sum(float(p) * m for p, m in zip(t.replace(",", ".").split(":"), (3600, 60, 1)))
    itens = []
    for b in s.split("\n\n"):
        linhas = b.strip().split("\n")
        if len(linhas) > 2 and "-->" in linhas[1]:
            a, f = linhas[1].split(" --> ")
            itens.append((seg(a), seg(f), re.sub(r"<[^>]*>|\{[^}]*\}", "", " / ".join(linhas[2:]))))
    return itens


def falas(video):
    achado = Path(str(video) + ".dublagem.json")
    lista = json.loads(achado.read_text(encoding="utf-8-sig"))
    ajustes = Path(str(video) + ".ajustes.json")
    if ajustes.exists():  # as ditas por cima da fala de outra pessoa não estão no .dublagem.json
        vozes = {f["falante"]: f.get("voz") for f in lista}
        lista += [{**f, "original": "", "texto": f["texto"] + " (por cima da outra voz)", "voz": vozes.get(f["falante"])}
                  for f in json.loads(ajustes.read_text(encoding="utf-8-sig")).get("porCima") or []]
    return sorted(lista, key=lambda f: f["inicio"])


def main():
    pedido = json.loads(Path(sys.argv[1]).read_text(encoding="utf-8-sig"))
    saida = Path(sys.argv[2])
    saida.mkdir(parents=True, exist_ok=True)
    antes, depois = falas(pedido["antes"]), falas(pedido["depois"])
    cenas = []
    for c in pedido["cenas"]:
        i, f = c["inicio"], c["fim"]
        for x in antes + depois:
            if x["fim"] > c["inicio"] and x["inicio"] < c["fim"]:
                i, f = min(i, x["inicio"] - FOLGA), max(f, x["fim"] + FOLGA)
        cenas.append((max(0, i), f, c["contexto"]))

    fontes = [
        ("audio1-original-ingles-e-dublagem-profissional", [(pedido["midia"], pedido["faixa_ingles"]), (pedido["midia"], pedido["faixa_profissional"])]),
        ("audio2-nossa-dublagem-antes-e-depois", [(pedido["antes"], "0:a:0"), (pedido["depois"], "0:a:0")]),
    ]
    trechos = {(n, c, k): audio(m, fx, i, f - i) for n, l in fontes for c, (i, f, _) in enumerate(cenas) for k, (m, fx) in enumerate(l)}
    # Um ganho só para tudo: a diferença de volume entre as versões continua audível.
    ganho = min(2.0, 0.95 / max(float(np.abs(x).max()) for x in trechos.values()))
    t = np.arange(int(0.25 * SR)) / SR
    bipe = (0.08 * np.sin(2 * np.pi * 880 * t) * np.hanning(len(t)))[:, None].repeat(2, 1)
    silencio = lambda s: np.zeros((int(s * SR), 2))
    blocos = {}
    for nome, l in fontes:
        partes, pos, n = [], 0, 0
        for c in range(len(cenas)):
            for k in range(2):
                n += 1
                cabeca = [x for _ in range(n) for x in (bipe, silencio(0.15))] + [silencio(0.5)]
                pos += sum(map(len, cabeca))
                fala = trechos[nome, c, k] * ganho
                blocos[c, k] = (n, pos / SR, (pos + len(fala)) / SR)
                partes += [*cabeca, fala, silencio(1.2)]
                pos += len(fala) + int(1.2 * SR)
        subprocess.run(["ffmpeg", "-nostdin", "-v", "error", "-y", "-f", "f32le", "-ar", str(SR), "-ac", "2", "-i", "-", "-b:a", "192k",
                        str(saida / f"{nome}.mp3")], input=np.concatenate(partes).astype(np.float32).tobytes(), check=True)

    prof = legenda(pedido["midia"], pedido["legenda_profissional"]) if pedido.get("legenda_profissional") else []
    em = lambda c, k, s: tempo(s - cenas[c][0] + blocos[c, k][1])
    p = [ABERTURA, "| Bloco | Tempo nos dois áudios | Cena | Áudio 1 | Áudio 2 |", "|---|---|---|---|---|"]
    for (c, k), (n, a, b) in blocos.items():
        p.append(f"| {n} | {tempo(a)} a {tempo(b)} | {c + 1} | {('inglês', 'profissional')[k]} | {('ANTES', 'DEPOIS')[k]} |")
    p += ["", "# As cenas", ""] + [f"- **Cena {c + 1}:** {x[2]}" for c, x in enumerate(cenas)]
    p += ["", "# Mapa do áudio 1", "", "O inglês é o que o programa entendeu e pode estar errado. A dublagem profissional vem da legenda e pode usar "
          "outras palavras: vale o que você ouvir.", ""]
    for c, (i, f, _) in enumerate(cenas):
        p += [f"**Cena {c + 1}, inglês**", "", "| Começa em | Fala |", "|---|---|"]
        p += [f"| {em(c, 0, x['inicio'])} | {x['original']} |" for x in depois if i <= x["inicio"] < f and x["original"]]
        p += ["", f"**Cena {c + 1}, dublagem profissional**", ""]
        linhas = [f"| {em(c, 1, a)} | {tx} |" for a, _, tx in prof if i <= a < f]
        p += (["| Começa em | Fala |", "|---|---|", *linhas] if linhas else ["Sem legenda: escreva o que ouvir."]) + [""]
    p += ["# Mapa do áudio 2", "", "\"Voz\" é o personagem que o programa deu à fala: homem (H), mulher (M) ou criança (C) e um número. O número não é o mesmo "
          "no ANTES e no DEPOIS. Em negrito, a fala que mudou de texto ou de personagem.", ""]
    # O número do personagem muda de uma rodada para outra: casa pelo personagem de antes que mais divide falas com ele.
    votos = {}
    for x in depois:
        votos.setdefault(x["falante"], []).append(min(antes, key=lambda y: abs(y["inicio"] - x["inicio"]))["falante"])
    era = {k: max(set(v), key=v.count) for k, v in votos.items()}
    voz = lambda x: {"male": "H", "female": "M", "child": "C"}.get(x.get("voz"), "") + str(x["falante"])
    for c, (i, f, _) in enumerate(cenas):
        p += [f"**Cena {c + 1}**", "", "| ANTES começa em | Voz | ANTES | DEPOIS começa em | Voz | DEPOIS |", "|---|---|---|---|---|---|"]
        # Casa pela frase de origem: as duas rodadas podem dividir as falas de outro jeito.
        a, d = ([x for x in l if i <= x["inicio"] < f] for l in (antes, depois))
        usados = set()
        linhas = []
        for x in d:
            par = min((q for q, y in enumerate(a) if q not in usados and abs(y["inicio"] - x["inicio"]) < 1), key=lambda q: abs(a[q]["inicio"] - x["inicio"]), default=None)
            usados.add(par)
            y = a[par] if par is not None else None
            mudou = "**" if y is None or (y["texto"], y["falante"], y.get("voz")) != (x["texto"], era[x["falante"]], x.get("voz")) else ""
            esq = f"{em(c, 0, y['inicio'])} | {voz(y)} | {y['texto']}" if y else "não existia | |"
            linhas.append((x["inicio"], f"| {esq} | {em(c, 1, x['inicio'])} | {voz(x)} | {mudou}{x['texto']}{mudou} |"))
        linhas += [(y["inicio"], f"| {em(c, 0, y['inicio'])} | {voz(y)} | {y['texto']} | **saiu** | | |") for q, y in enumerate(a) if q not in usados]
        p += [x for _, x in sorted(linhas)] + [""]
    p += ["# O que mudou nesta rodada", ""] + [f"- {x}" for x in pedido["mudou"]] + [""]
    p += ["# O que continua errado", "", "É para estes pontos que eu preciso de dicas.", ""] + [f"{n}. {x}" for n, x in enumerate(pedido["abertos"], 1)]
    p += ["", "# O que já testei e não funcionou", "", "Não sugira de novo, a não ser que mude algo que explique por que agora daria certo.", ""]
    p += [f"- {x}" for x in pedido["testados"]] + ["", FECHO]
    (saida / "prompt-com-mapa-dos-audios.md").write_text("\n".join(p), encoding="utf-8")
    print(f"{len(cenas)} cenas, {max(b for _, _, b in blocos.values()):.0f} s, em {saida}")


ABERTURA = """Você é diretor de dublagem no Brasil, fala inglês fluente e entende de tradução automática e voz sintética. Estou criando um programa que dubla vídeos sozinho, do inglês para o português do Brasil. Preciso que você ouça dois áudios, diga o que ainda está errado na dublagem do programa, como deveria soar e a causa provável.

# Os arquivos

- **Áudio 1** (`audio1-original-ingles-e-dublagem-profissional.mp3`): o som original do vídeo. Cada cena toca em inglês e depois na dublagem brasileira profissional. É a referência.
- **Áudio 2** (`audio2-nossa-dublagem-antes-e-depois.mp3`): as mesmas cenas dubladas pelo meu programa. Cada cena toca ANTES e DEPOIS das últimas correções.

Os blocos ficam nas mesmas posições nos dois áudios. Antes de cada bloco há bipes: 1 bipe é o bloco 1, 2 bipes são o bloco 2, e assim por diante.
"""

FECHO = """# Como o programa trabalha

1. Reconhece a fala em inglês com o Whisper. Quando o vídeo tem legenda em inglês, usa a legenda para corrigir.
2. Separa quem fala pela voz.
3. Usa a legenda em português do vídeo como tradução. Sem legenda, traduz com um modelo de linguagem local.
4. Encurta ou alonga a frase para caber no tempo do ator.
5. Gera a voz em português com uma voz criada pelo programa para cada personagem (pelo gênero e pela idade, não copiada do ator), seguindo a curva de tom, o volume e as pausas do ator, e junta com o som de fundo.
6. Transcreve a própria dublagem e confere o resultado.

Tudo roda em um computador com placa de vídeo de 12 GB. Não uso serviço pago.

# O que eu preciso

Primeiro confirme que você consegue ouvir: escreva as primeiras palavras do bloco 1 de cada áudio. Se não conseguir, diga isso e pare. Não responda só pelos mapas.

**Parte 1. O que continua errado.** Para cada ponto numerado da lista "O que continua errado":
- ouça a fala nos dois áudios e diga se ela está mesmo errada no DEPOIS;
- escreva como ela deveria ficar, natural no Brasil e com duração parecida com a do inglês;
- diga a causa provável: em qual das 6 etapas o erro nasce e o que você ouviu que aponta para isso;
- diga, em palavras simples, o que eu poderia melhorar para esse tipo de erro sumir.

Não escreva código, expressão regular nem limite numérico: você não vê o programa, e a regra eu faço aqui. Se não souber a causa, escreva isso em vez de dar uma dica genérica.

**Parte 2. Antes e depois.** Cada item de "O que mudou nesta rodada" melhorou, piorou ou não resolveu?

**Parte 3. Erros novos.** Liste só os erros que você ouviu no DEPOIS e que não estão nas listas acima, com o tempo, como a fala deveria soar e a causa provável.

Separe o que você ouviu do que está supondo.
"""

if __name__ == "__main__":
    main()
