"""Página de marcação de ouvido (rótulos, não comparação), no modelo de scripts/treino/genero/modelo.html: botões por
rótulo, atalhos 1..9, grava a cada clique (localStorage + "Salvar em arquivo…"), sem nada externo.

  python marcar.py roteiro.json
roteiro.json:
{
  "saida": "F:/.../dados/testes/<assunto>/marcar",
  "titulo": "Esta fala é sincera ou irônica?",
  "ajuda": "Ouça a fala em inglês (com o contexto) e diga a intenção de quem fala.",
  "chave": "marcar-intencao-v1",
  "rotulos": [["sincero", "Sincero"], ["ironia", "Ironia"], ...],
  "itens": [{"id": "...", "audio_origem": ".../voz.wav", "inicio": 10.2, "fim": 12.9, "texto": "linha mostrada",
             "detalhe": "linha menor (contexto, tradução)", ...outros campos que voltam no JSON}]
}
Recorta cada item (0,15 s antes e depois, loudnorm, aac) em <saida>/audio e grava <saida>/index.html.
O JSON salvo traz, por item, o rótulo e os campos do item (sem o caminho de origem).
"""
import json
import os
import subprocess
import sys

r = json.load(open(sys.argv[1], encoding="utf-8"))
S = r["saida"]
os.makedirs(os.path.join(S, "audio"), exist_ok=True)
modelo = open(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "..", "..", "scripts", "treino", "genero", "modelo.html"),
              encoding="utf-8").read()
itens = []
for it in r["itens"]:
    destino = os.path.join(S, "audio", f"{it['id']}.m4a")
    if not os.path.exists(destino):
        ini = max(0.0, it["inicio"] - 0.15)
        subprocess.run(["ffmpeg", "-v", "error", "-y", "-ss", f"{ini:.2f}", "-t", f"{it['fim'] + 0.15 - ini:.2f}", "-i", it["audio_origem"],
                        "-af", "loudnorm=I=-20", "-c:a", "aac", "-b:a", "96k", destino], check=True)
    item = {k: v for k, v in it.items() if k != "audio_origem"}
    item["audio"] = f"audio/{it['id']}.m4a"
    item["hz"] = it.get("detalhe", "")
    itens.append(item)

rot = r["rotulos"]
atalhos = ", ".join(f"<kbd>{k + 1}</kbd> {nome.lower()}" for k, (_, nome) in enumerate(rot))
html = (modelo
        .replace("/*FALAS*/[]", json.dumps(itens, ensure_ascii=False))
        .replace('const ROTULOS = [["menino","Menino"],["menina","Menina"],["homem","Homem"],["mulher","Mulher"],["nao_sei","Não sei"]];',
                 f"const ROTULOS = {json.dumps(rot, ensure_ascii=False)};")
        .replace('const CHAVE = "marcar-genero-v1";', f'const CHAVE = "{r["chave"]}";')
        .replace("<title>Marcar gênero e idade das vozes</title>", f"<title>{r['titulo']}</title>")
        .replace("Quem está falando?", r["titulo"])
        .replace('e.key >= "1" && e.key <= "5"', f'e.key >= "1" && e.key <= "{len(rot)}"')
        .replace('pagina: "marcar-genero"', f'pagina: "{r["chave"]}"')
        .replace("inicio: f.inicio, fim: f.fim, texto: f.texto, hz: f.hz }", "inicio: f.inicio, fim: f.fim, texto: f.texto, detalhe: f.hz, id: f.id }")
        .replace("<span>${f.hz} Hz</span>", "<span></span>")
        .replace('<div class="texto"></div>', '<div class="texto"></div><div class="ajuda detalhe"></div>')
        .replace('d.querySelector(".texto").textContent = f.texto;', 'd.querySelector(".texto").textContent = f.texto; d.querySelector(".detalhe").textContent = f.hz;'))
i, j = html.index('<div class="ajuda">'), html.index("</div>", html.index('<div class="ajuda">'))
html = html[:i] + f'<div class="ajuda">{r["ajuda"]} Atalhos na fala marcada em azul: <kbd>espaço</kbd> toca, {atalhos} (passa para a próxima e toca), <kbd>↑</kbd>/<kbd>↓</kbd> muda de fala.' + html[j:]
open(os.path.join(S, "index.html"), "w", encoding="utf-8").write(html)
json.dump(itens, open(os.path.join(S, "itens.json"), "w", encoding="utf-8"), ensure_ascii=False, indent=1)
print(f"{len(itens)} itens -> {os.path.join(S, 'index.html')}")
