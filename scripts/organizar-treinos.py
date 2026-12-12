"""Junta os treinos de dados/treino em dados/treinos/<motor>/<versão> (pedido do usuário, 2026-12-08) e reescreve os
caminhos antigos nos arquivos de texto do repositório e de dados/testes e dados/treinos (JSON, scripts, Markdown; os
logs ficam como estão). Só move: nada é apagado. Rode uma vez; com --conferir só lista o que faria.
  python scripts/organizar-treinos.py [--conferir]"""
import os
import re
import shutil
import subprocess
import sys

RAIZ = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), ".."))
VELHO, NOVO = os.path.join(RAIZ, "dados", "treino"), os.path.join(RAIZ, "dados", "treinos")
MAPA = {"emocao": "omnivoice/base-v1-v4", "emocao-v5": "omnivoice/v5-v6", "emocao-v7": "omnivoice/v7",
        "emocao-v8": "omnivoice/v8", "emocao-v9": "omnivoice/v9", "emocao-v10": "omnivoice/v10",
        "emocao-v11": "omnivoice/v11", "emocao-v12": "omnivoice/v12", "emocao-v13": "omnivoice/v13",
        "emocao-v14": "omnivoice/v14", "emocao-v15": "omnivoice/v15", "risada": "deteccao/risada",
        "pergunta": "deteccao/pergunta", "acustica": "acustica"}
CONFERIR = "--conferir" in sys.argv
SEP = r"(/|\\\\|\\)"
# dados<sep>treino<sep><pasta> seguido de separador, aspas, crase, espaço, dois-pontos, parêntese ou fim
PADRAO = re.compile(r"dados" + SEP + r"treino" + SEP + r"(" + "|".join(sorted(map(re.escape, MAPA), key=len, reverse=True))
                    + r")(?=/|\\|\"|'|`|\s|:|\)|,|$)")
EXT = (".json", ".py", ".sh", ".md", ".ps1", ".txt", ".yml", ".html")


def trocar(m):
    s1, s2, pasta = m.group(1), m.group(2), m.group(3)
    return "dados" + s1 + "treinos" + s2 + MAPA[pasta].replace("/", s2)


def arquivos():
    for c in subprocess.run(["git", "ls-files"], cwd=RAIZ, capture_output=True, text=True, encoding="utf-8").stdout.splitlines():
        yield os.path.join(RAIZ, c)
    for base in (os.path.join(RAIZ, "dados", "testes"), NOVO, VELHO):
        for d, _, nomes in os.walk(base):
            for n in nomes:
                yield os.path.join(d, n)


# 1. caminhos nos arquivos de texto (antes de mover, para pegar também os scripts que vão junto)
mudados = 0
for c in dict.fromkeys(arquivos()):
    if not c.endswith(EXT) or not os.path.isfile(c) or os.path.getsize(c) > 5_000_000 or os.sep + ".venv" in c:
        continue
    try:
        s = open(c, encoding="utf-8").read()
    except (UnicodeDecodeError, OSError):
        continue
    n = PADRAO.sub(trocar, s)
    if n != s:
        mudados += 1
        print("caminhos:", os.path.relpath(c, RAIZ), len(PADRAO.findall(s)))
        if not CONFERIR:
            open(c, "w", encoding="utf-8", newline="").write(n)
print(f"{mudados} arquivos com caminhos trocados")

# 2. mover as pastas
for velho, novo in MAPA.items():
    de, para = os.path.join(VELHO, velho), os.path.join(NOVO, novo)
    if os.path.isdir(de):
        print("mover:", os.path.relpath(de, RAIZ), "->", os.path.relpath(para, RAIZ))
        if not CONFERIR:
            os.makedirs(os.path.dirname(para), exist_ok=True)
            shutil.move(de, para)
sobra = os.listdir(VELHO) if os.path.isdir(VELHO) else []
print("sobrou em dados/treino:", sobra)
if not CONFERIR and not sobra and os.path.isdir(VELHO):
    os.rmdir(VELHO)
