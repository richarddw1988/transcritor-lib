"""Página de escuta autossuficiente (MP3 embutido): por fala, o texto, o original em inglês e as variantes em ordem
sorteada (rótulos 1, 2, 3...), e um botão no fim que revela qual é qual. Volume igualado (loudnorm −20 LUFS) para
o mais alto não parecer o melhor.

  python pagina.py falas.json <saida> <pagina.html> omnivoice-base omnivoice-v4 qwen-design qwen-custom chatterbox ...
Precisa do ffmpeg no PATH.
"""

import base64
import html
import json
import os
import random
import subprocess
import sys

NOMES = {"omnivoice-base": "OmniVoice sem adaptador", "omnivoice-v4": "OmniVoice + adaptador v4",
         "qwen-design": "Qwen3-TTS VoiceDesign", "qwen-custom": "Qwen3-TTS CustomVoice",
         "chatterbox": "Chatterbox pt-BR (exaggeration 0,7, cfg 0,3)",
         "chatterbox-neutro": "Chatterbox pt-BR (neutro: 0,5 / 0,5)",
         "com-sotaque": "Com 'portuguese accent'", "sem-sotaque": "Sem sotaque na instrução"}


def mp3(caminho):
    r = subprocess.run(["ffmpeg", "-v", "error", "-i", caminho, "-af", "loudnorm=I=-20:TP=-1.5", "-ar", "44100",
                        "-ac", "1", "-b:a", "80k", "-f", "mp3", "-"], capture_output=True, check=True)
    return "data:audio/mpeg;base64," + base64.b64encode(r.stdout).decode()


arq_falas, saida, pagina, *variantes = sys.argv[1:]
falas = json.load(open(arq_falas, encoding="utf-8"))
linhas, revela = [], []
for f in falas:
    ordem = variantes[:]
    random.Random(1000 + f["id"]).shuffle(ordem)
    cels = "".join(f"<td><b>{n}</b><br><audio controls preload=none src='{mp3(os.path.join(saida, v, str(f['id']) + '.wav'))}'>"
                   f"</audio></td>" for n, v in enumerate(ordem, 1))
    linhas.append(f"<tr><td>{f['id']}</td><td>{html.escape(f['original'])}<br><i>{html.escape(f['texto'])}</i><br>"
                  f"<small>emoção: {html.escape(f['emocao'])}</small></td><td><audio controls preload=none "
                  f"src='{mp3(os.path.join(saida, 'original', str(f['id']) + '.wav'))}'></audio></td>{cels}</tr>")
    revela.append(f"<tr><td>{f['id']}</td>" + "".join(f"<td>{n} = {NOMES.get(v, v)}</td>" for n, v in enumerate(ordem, 1)) + "</tr>")
cab = "".join(f"<th>{n}</th>" for n in range(1, len(variantes) + 1))
open(pagina, "w", encoding="utf-8").write(f"""<!DOCTYPE html><html lang=pt-BR><meta charset=utf-8>
<title>Escuta: vozes com emoção</title><style>body{{font-family:sans-serif;margin:1em}}td,th{{border-bottom:1px solid #ccc;
padding:.4em;vertical-align:top}}audio{{width:170px}}#qual{{display:none}}</style>
<h2>Vozes com emoção: {html.escape(", ".join(NOMES.get(v, v) for v in variantes))}</h2>
<p>Cada linha é uma fala do Malcolm S01E01. Primeiro o original em inglês (canal central), depois as {len(variantes)} versões
em português em ordem sorteada por fala (1 a {len(variantes)}). Anote qual soa mais natural, com a emoção do original e com a
voz do personagem; o botão no fim mostra qual é qual. O volume de todas foi igualado.</p>
<table><tr><th>#</th><th>Fala</th><th>Original</th>{cab}</tr>{''.join(linhas)}</table>
<p><button onclick="document.getElementById('qual').style.display='block';this.remove()">Mostrar qual é qual</button></p>
<div id=qual><table><tr><th>#</th>{cab}</tr>{''.join(revela)}</table></div>
""")
print(pagina, os.path.getsize(pagina) // 1024, "KiB")
