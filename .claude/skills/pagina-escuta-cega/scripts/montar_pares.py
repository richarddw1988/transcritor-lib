"""Página de pares A/B: uma tela por par (o ator original fixo, A e B da mesma fala), botões A / B / Igual, motivo
opcional, atalhos de teclado; grava escolhas.json. Serve para o usuário comparar muitas vozes rápido (ex.: ~60 pares
para treinar um juiz pareado). Tudo local: abre com duplo clique.

Uso (no .venv-medidas):
  python montar_pares.py pares.json

pares.json:
{
  "titulo": "Pares para o juiz",
  "saida": "F:/.../dados/testes/regua/pares",
  "semente": 1,
  "pergunta": "Qual das duas segue melhor o ator?",                     (opcional)
  "pares": [ {"id": "p01", "fala": "th_2334", "texto": "Eu não vou...",   (texto: mostrado; opcional)
              "ator": {"arquivo": ".../ator.wav", "inicio": 10.2, "fim": 12.9},
              "a": {"nome": "v7/s1", "arquivo": ".../th_2334_s1.wav", "juiz": ".../juiz.v7.json", "semente": 1},
              "b": {"nome": "v14/s3", ...},
              "repete": "p07"} ]                                        (opcional: o mesmo par de p07 com A e B trocados)
}
Cada voz precisa do relatório do juiz (skill transferir-prosodia) aprovando aquela fala ("semente": a tentativa; sem
semente, o resultado da fala). A voz recebe o ganho e a sala da lib (mixar_como_lib.mixar), no nível da voz do ator na
mesma fala, para as duas soarem igualmente altas. A ordem dos pares é sorteada; o lado (A/B) também.
"""
import html
import json
import os
import random
import subprocess
import sys
import wave

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from mixar_como_lib import escrever, ler, mixar, nivel  # noqa: E402

r = json.load(open(sys.argv[1], encoding="utf-8"))
saida = r["saida"]
os.makedirs(os.path.join(saida, "audio"), exist_ok=True)
rng = random.Random(r.get("semente", 0))

# nenhuma voz sem o juiz
relatorios, recusas = {}, []
for p in r["pares"]:
    for lado in ("a", "b"):
        v = p[lado]
        if v["juiz"] not in relatorios:
            relatorios[v["juiz"]] = json.load(open(v["juiz"], encoding="utf-8"))
        rel = relatorios[v["juiz"]].get(p["fala"])
        if rel is None:
            recusas.append(f'{p["id"]} {v["nome"]}: fala sem juiz'); continue
        if v.get("semente") is not None:
            rel = next((t for t in rel.get("tentativas", []) if t["semente"] == v["semente"]), None)
        if rel is None or rel.get("problemas"):
            recusas.append(f'{p["id"]} {v["nome"]}: {"; ".join((rel or {}).get("problemas", ["semente sem juiz"]))}')
if recusas:
    sys.exit("Recusado, o juiz reprovou:\n  " + "\n  ".join(recusas))


def mono16(arq, a=None, z=None):
    """WAV mono int16 (escala de mixar_como_lib), recortado se a/z."""
    x, sr = ler(arq)
    with wave.open(arq) as w:
        ch = w.getnchannels()
    if ch > 1:
        x = x.reshape(-1, ch).mean(1)
    if a is not None:
        x = x[int(a * sr):int(z * sr)]
    return x, sr


def m4a(x, sr, destino):
    tmp = destino[:-4] + ".wav"
    escrever(tmp, x, sr)
    subprocess.run(["ffmpeg", "-v", "error", "-y", "-i", tmp, "-ac", "1", "-c:a", "aac", "-b:a", "128k", destino], check=True)
    os.remove(tmp)


ordem = list(r["pares"])
rng.shuffle(ordem)
# repetido longe do original: empurra os "repete" para a segunda metade
ordem.sort(key=lambda p: 1 if p.get("repete") else 0)
primeira = [p for p in ordem if not p.get("repete")]
rep = [p for p in ordem if p.get("repete")]
for p in rep:
    primeira.insert(rng.randint(len(primeira) // 2, len(primeira)), p)
ordem = primeira

chave, telas, feitos = {}, [], {}
for n, p in enumerate(ordem, 1):
    xa, sra = mono16(p["ator"]["arquivo"], p["ator"].get("inicio"), p["ator"].get("fim"))
    alvo = nivel(xa, sra)
    arq_ator = f"audio/ator_{p['fala']}.m4a"
    if p["fala"] not in feitos:
        m4a(xa, sra, os.path.join(saida, arq_ator)); feitos[p["fala"]] = True
    lados = {}
    for lado in ("a", "b"):
        x, sr = mono16(p[lado]["arquivo"])
        y = mixar(x, sr, alvo - nivel(x, sr))
        arq = f"audio/{p['id']}_{lado}.m4a"
        m4a(y, sr, os.path.join(saida, arq))
        lados[lado] = arq
    chave[p["id"]] = {"A": p["a"]["nome"], "B": p["b"]["nome"], "fala": p["fala"], "repete": p.get("repete")}
    telas.append({"id": p["id"], "n": n, "texto": html.escape(p.get("texto", "")), "ator": arq_ator, "A": lados["a"], "B": lados["b"]})

MOTIVOS = ["tom", "ênfase", "ritmo/pausa", "naturalidade", "defeito"]
pagina = f"""<!DOCTYPE html><html lang="pt-BR"><head><meta charset="utf-8"><title>{html.escape(r['titulo'])}</title>
<style>body{{font:16px/1.5 system-ui,"Segoe UI",sans-serif;max-width:760px;margin:0 auto;padding:16px 20px 60px;background:#f6f5f2;color:#1d1d1b}}
.tela{{background:#fff;border:1px solid #e2e0da;border-radius:10px;padding:16px 18px}}.linha{{display:flex;align-items:center;gap:10px;margin:8px 0}}
.rot{{width:150px;font-weight:600}}audio{{flex:1;height:34px}}.texto{{color:#55544f;margin:4px 0 10px}}
button{{font:inherit;padding:6px 16px;margin-right:6px;border:1px solid #c9c6bd;background:#fff;border-radius:7px;cursor:pointer}}
button.sim{{background:#2f5d8a;color:#fff;border-color:#2f5d8a}}.motivos button{{font-size:14px;padding:3px 10px}}
.nav{{display:flex;justify-content:space-between;align-items:center;margin-top:14px}}kbd{{background:#eee;border:1px solid #ccc;border-radius:4px;padding:0 5px;font-size:13px}}
.ajuda{{color:#6b6a65;font-size:14px}}#estado{{color:#6b6a65;font-size:14px}}</style></head><body>
<h1>{html.escape(r['titulo'])}</h1>
<p>{html.escape(r.get('pergunta', 'Qual das duas segue melhor o ator?'))} Ouça o ator e as duas vozes; escolha A, B ou Igual. O motivo é opcional.</p>
<p class="ajuda">Atalhos: <kbd>1</kbd> ator, <kbd>2</kbd> A, <kbd>3</kbd> B (toca do começo) · <kbd>A</kbd> <kbd>B</kbd> <kbd>I</kbd> escolhe e passa
· motivo: <kbd>Q</kbd> tom <kbd>W</kbd> ênfase <kbd>E</kbd> ritmo/pausa <kbd>R</kbd> naturalidade <kbd>T</kbd> defeito · <kbd>←</kbd> <kbd>→</kbd> navega (também sem escolher) · desmarcar: clique de novo na escolha ou <kbd>Backspace</kbd> (limpa escolha e motivo)</p>
<div><button id="salvar">Salvar em arquivo…</button><button id="baixar">Baixar JSON</button><button id="abrir">Abrir escolhas.json…</button> <span id="estado"></span></div>
<div class="tela" id="tela"></div>
<script>
const TELAS = {json.dumps(telas, ensure_ascii=False)}, CHAVE = {json.dumps(chave, ensure_ascii=False)}, MOTIVOS = {json.dumps(MOTIVOS, ensure_ascii=False)};
const LS = {json.dumps('pares-' + r['titulo'])};
let st = JSON.parse(localStorage.getItem(LS) || '{{"i":0,"escolha":{{}},"motivos":{{}}}}'), arquivo = null;
function doc() {{ const o = {{}}; for (const t of TELAS) {{ const e = st.escolha[t.id] || null, c = CHAVE[t.id];
  o[t.id] = {{escolha: e, melhor: e === 'A' ? c.A : e === 'B' ? c.B : e, a: c.A, b: c.B, fala: c.fala, repete: c.repete,
    motivos: st.motivos[t.id] || []}}; }}
  return {{pagina: {json.dumps(r['titulo'])}, atualizado: new Date().toISOString(), feitos: Object.keys(st.escolha).length, pares: o}}; }}
async function gravar() {{ localStorage.setItem(LS, JSON.stringify(st)); if (!arquivo) return;
  const w = await arquivo.createWritable(); await w.write(JSON.stringify(doc(), null, 1)); await w.close();
  document.getElementById('estado').textContent = 'Gravado às ' + new Date().toLocaleTimeString(); }}
function mostrar() {{ const t = TELAS[st.i], e = st.escolha[t.id], m = st.motivos[t.id] || [];
  document.getElementById('tela').innerHTML = `<h2>Par ${{t.n}} de ${{TELAS.length}}</h2><div class="texto">${{t.texto}}</div>
   <div class="linha"><span class="rot">Ator (original)</span><audio id="o" controls preload="auto" src="${{t.ator}}"></audio></div>
   <div class="linha"><span class="rot">A</span><audio id="pa" controls preload="auto" src="${{t.A}}"></audio></div>
   <div class="linha"><span class="rot">B</span><audio id="pb" controls preload="auto" src="${{t.B}}"></audio></div>
   <div class="linha"><span class="rot">Melhor</span>${{['A','B','Igual'].map(v => `<button data-e="${{v}}" class="${{e===v?'sim':''}}">${{v}}</button>`).join('')}}</div>
   <div class="linha motivos"><span class="rot">Motivo (opcional)</span>${{MOTIVOS.map(v => `<button data-m="${{v}}" class="${{m.includes(v)?'sim':''}}">${{v}}</button>`).join('')}}</div>
   <div class="nav"><button id="ant">← anterior</button><span>${{Object.keys(st.escolha).length}} de ${{TELAS.length}} marcados · faltam ${{TELAS.length - Object.keys(st.escolha).length}}</span><span><button id="limpar">Desmarcar este par</button><button id="prox">próximo →</button></span></div>`;
  document.querySelectorAll('[data-e]').forEach(b => b.onclick = () => escolher(b.dataset.e));
  document.querySelectorAll('[data-m]').forEach(b => b.onclick = () => motivo(b.dataset.m));
  document.getElementById('ant').onclick = () => ir(-1); document.getElementById('prox').onclick = () => ir(1);
  document.getElementById('limpar').onclick = limpar; }}
function ir(d) {{ st.i = Math.max(0, Math.min(TELAS.length - 1, st.i + d)); gravar(); mostrar(); }}
function escolher(e) {{ const id = TELAS[st.i].id; if (st.escolha[id] === e) {{ delete st.escolha[id]; gravar(); mostrar(); return; }}
  st.escolha[id] = e; gravar(); if (st.i < TELAS.length - 1) ir(1); else mostrar(); }}
function limpar() {{ const id = TELAS[st.i].id; delete st.escolha[id]; delete st.motivos[id]; gravar(); mostrar(); }}
function motivo(m) {{ const id = TELAS[st.i].id, l = st.motivos[id] || []; st.motivos[id] = l.includes(m) ? l.filter(x => x !== m) : [...l, m]; gravar(); mostrar(); }}
function tocar(id) {{ document.querySelectorAll('audio').forEach(a => a.pause()); const a = document.getElementById(id); a.currentTime = 0; a.play(); }}
document.addEventListener('keydown', ev => {{ if (ev.ctrlKey || ev.metaKey || ev.altKey) return; const k = ev.key.toLowerCase();
  const mapa = {{'1': () => tocar('o'), '2': () => tocar('pa'), '3': () => tocar('pb'), 'a': () => escolher('A'), 'b': () => escolher('B'),
    'i': () => escolher('Igual'), 'q': () => motivo(MOTIVOS[0]), 'w': () => motivo(MOTIVOS[1]), 'e': () => motivo(MOTIVOS[2]),
    'r': () => motivo(MOTIVOS[3]), 't': () => motivo(MOTIVOS[4]), 'backspace': () => limpar(), 'delete': () => limpar(), 'arrowleft': () => ir(-1), 'arrowright': () => ir(1)}};
  if (mapa[k]) {{ ev.preventDefault(); mapa[k](); }} }});
document.getElementById('salvar').onclick = async () => {{ if (!window.showSaveFilePicker) return alert('Use "Baixar JSON".');
  arquivo = await showSaveFilePicker({{suggestedName: 'escolhas.json'}}); gravar(); }};
document.getElementById('abrir').onclick = async () => {{ if (!window.showOpenFilePicker) return alert('Navegador sem essa função.');
  const [h] = await showOpenFilePicker(); const d = JSON.parse(await (await h.getFile()).text());
  for (const [id, p] of Object.entries(d.pares || {{}})) {{ if (p.escolha) st.escolha[id] = p.escolha; if (p.motivos && p.motivos.length) st.motivos[id] = p.motivos; }}
  localStorage.setItem(LS, JSON.stringify(st)); mostrar(); alert('Marcas recuperadas: ' + Object.keys(st.escolha).length); }};
document.getElementById('baixar').onclick = () => {{ const a = document.createElement('a');
  a.href = URL.createObjectURL(new Blob([JSON.stringify(doc(), null, 1)], {{type: 'application/json'}})); a.download = 'escolhas.json'; a.click(); }};
mostrar();
</script></body></html>"""
open(os.path.join(saida, "index.html"), "w", encoding="utf-8").write(pagina)
json.dump(chave, open(os.path.join(saida, "chave.json"), "w", encoding="utf-8"), ensure_ascii=False, indent=1)
print(os.path.join(saida, "index.html"), len(telas), "pares")
