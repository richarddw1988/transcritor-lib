"""Confere se os scripts que geram voz pelo dublador seguem as regras do projeto (CLAUDE.md, "Qual skill usar"):
  - passam a voz gerada pelo juiz: juiz.barreira / juiz.bancada, ou geram por gerar_com_juiz.py;
  - mandam o modelo explícito ("edwixx/omnivoice-brpt-v15"), como a lib.
Gera voz = chama /falar do dublador (porta 8003) ou carrega o OmniVoice no processo (servidor._carregar).
Um script que não precisa (ex.: só mede o timbre de vozes já aprovadas) leva a linha "# juiz: dispensa (<motivo>)".

  python .claude/skills/transferir-prosodia/scripts/checar_scripts.py [arquivo ...]
Sem argumentos varre scripts/, .claude/skills/ e dados/testes/. Sai com 1 e lista os que falham. O gancho do projeto
(.claude/settings.json, PostToolUse em Write/Edit) roda com --gancho no arquivo que acabou de ser escrito.
"""
import os
import re
import sys

RAIZ = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "..", "..", ".."))
GERA = re.compile(r"/falar[\"']|8003/falar|_carregar\(")
JUIZ = re.compile(r"juiz\.(barreira|bancada)\(|gerar_com_juiz")
MODELO = re.compile(r"omnivoice-brpt-v15|\[\"modelo\"\]|roteiro")
IGNORAR = ("docker", "gerar_com_juiz.py", "juiz.py", "checar_scripts.py", ".venv", "arquivo")  # arquivo: scripts antigos guardados só como receita


def falhas(caminho):
    if not caminho.endswith(".py") or any(p in caminho.replace("\\", "/").split("/") for p in IGNORAR):
        return []
    try:
        s = open(caminho, encoding="utf-8").read()
    except (OSError, UnicodeDecodeError):
        return []
    if not GERA.search(s) or "# juiz: dispensa" in s:
        return []
    f = []
    if not JUIZ.search(s):
        f.append("gera voz sem o juiz (use juiz.barreira/juiz.bancada ou gerar_com_juiz.py; skill transferir-prosodia)")
    if "/falar" in s and not MODELO.search(s):
        f.append('pedido ao dublador sem "modelo": "edwixx/omnivoice-brpt-v15"')
    return f


def varrer():
    for base in ("scripts", ".claude/skills", "dados/testes"):
        for d, _, arqs in os.walk(os.path.join(RAIZ, base)):
            for a in arqs:
                yield os.path.join(d, a)


if sys.argv[1:] == ["--gancho"]:  # gancho PostToolUse: o JSON da ferramenta chega pela entrada padrão
    import json
    try:
        alvos = [json.load(sys.stdin)["tool_input"]["file_path"]]
    except Exception:  # entrada inesperada: o gancho não atrapalha
        sys.exit(0)
else:
    alvos = sys.argv[1:] or list(varrer())
ruins = {c: f for c in alvos for f in [falhas(c)] if f}
for c, f in ruins.items():
    try:
        nome = os.path.relpath(c, RAIZ)
    except ValueError:  # outro disco (pasta temporária)
        nome = c
    print(f"{nome}: " + "; ".join(f), file=sys.stderr)
# no gancho, código 2 devolve o aviso ao Claude (sem desfazer a escrita)
sys.exit((2 if sys.argv[1:] == ["--gancho"] else 1) if ruins else 0)
