"""Página de pares A/B: uma tela por par (o ator original fixo, A e B da mesma fala), botões A / B / Igual, motivo
opcional, atalhos de teclado; grava escolhas.json.
Formato 2 (2026-12-09, depois da 1ª página, em que o usuário teve de deixar sem letra os pares em que nenhuma atendia):
escolha A / B / Igual / "Nenhuma atende"; para cada voz, por eixo (tom, ênfase, ritmo/pausa, naturalidade) atende /
quase / não atende e defeito; momentos do problema (tecla M enquanto a voz toca); comentário livre. Essas marcas por
eixo são os dados do juiz treinado (dados/testes/regua). Serve para o usuário comparar muitas vozes rápido (ex.: ~60 pares
para treinar um juiz pareado). Tudo local: abre com duplo clique.

Uso (no .venv-medidas):
  python montar_pares.py pares.json

pares.json:
{
  "titulo": "Pares para o juiz",
  "saida": "F:/.../dados/testes/regua/pares",
  "semente": 1,
  "pergunta": "Qual das duas segue melhor o ator?",                     (opcional)
  "eixos": ["tom", "ênfase", "ritmo/pausa", "naturalidade", "expressão da voz"],   (opcional; padrão: os 4 primeiros)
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

EIXOS = r.get("eixos") or ["tom", "ênfase", "ritmo/pausa", "naturalidade"]  # 2026-12-10: + "expressão da voz" na página grande
MODELO = """<!DOCTYPE html><html lang="pt-BR"><head><meta charset="utf-8"><title>__TITULO__</title>
<style>body{font:15px/1.45 system-ui,"Segoe UI",sans-serif;max-width:860px;margin:0 auto;padding:14px 20px 60px;background:#f6f5f2;color:#1d1d1b}
.tela{background:#fff;border:1px solid #e2e0da;border-radius:10px;padding:14px 18px}.linha{display:flex;align-items:center;gap:10px;margin:6px 0}
.rot{width:120px;font-weight:600}audio{flex:1;height:34px}.texto{color:#55544f;margin:2px 0 8px}
button{font:inherit;padding:4px 12px;margin:0 4px 0 0;border:1px solid #c9c6bd;background:#fff;border-radius:7px;cursor:pointer}
button.sim{background:#2f5d8a;color:#fff;border-color:#2f5d8a}button.ok.sim{background:#2e7d4f;border-color:#2e7d4f}button.nao.sim{background:#a33b2b;border-color:#a33b2b}button.quase.sim{background:#b9822a;border-color:#b9822a}
table{border-collapse:collapse;margin:8px 0}td,th{padding:3px 6px;text-align:left;font-size:14px}th{color:#6b6a65;font-weight:500}
.marcas{font-size:13px;color:#6b6a65}textarea{width:100%;font:inherit;min-height:2.2em;margin-top:6px}
.nav{display:flex;justify-content:space-between;align-items:center;margin-top:12px}kbd{background:#eee;border:1px solid #ccc;border-radius:4px;padding:0 5px;font-size:13px}
.ajuda{color:#6b6a65;font-size:14px}#estado{color:#6b6a65;font-size:14px}</style></head><body>
<h1>__TITULO__</h1><p>__PERGUNTA__</p>
<p class="ajuda"><kbd>1</kbd> ator, <kbd>2</kbd> A, <kbd>3</kbd> B (do começo) · <kbd>A</kbd> <kbd>B</kbd> <kbd>I</kbd> igual <kbd>N</kbd> nenhuma atende
(clique de novo desmarca) · <kbd>M</kbd> marca o momento do problema na voz que está tocando · <kbd>Enter</kbd>/<kbd>→</kbd> próximo, <kbd>←</kbd> anterior.
Para cada voz, diga por eixo se atende, quase ou não atende (opcional, mas é o que mais ajuda o juiz).</p>
<div><button id="salvar">Salvar em arquivo…</button><button id="baixar">Baixar JSON</button><button id="abrir">Abrir escolhas.json…</button> <span id="estado"></span></div>
<div class="tela" id="tela"></div>
<script>
const TELAS = __TELAS__, CHAVE = __CHAVE__, EIXOS = __EIXOS__, LS = __LS__, TITULO = __TITULOJS__;
const NIVEIS = [['atende','ok'],['quase','quase'],['não atende','nao']];
let st = JSON.parse(localStorage.getItem(LS) || '{}'); st.i = st.i || 0; st.d = st.d || {}; let arquivo = null, tocando = null;
const D = id => st.d[id] = st.d[id] || {escolha: null, eixos: {A: {}, B: {}}, defeito: {A: false, B: false}, marcas: [], comentario: ''};
function doc() { const o = {}; for (const t of TELAS) { const d = st.d[t.id] || {}, c = CHAVE[t.id];
  o[t.id] = Object.assign({fala: c.fala, a: c.A, b: c.B, repete: c.repete, melhor: d.escolha === 'A' ? c.A : d.escolha === 'B' ? c.B : d.escolha || null}, d); }
  return {pagina: TITULO, formato: 2, atualizado: new Date().toISOString(), feitos: Object.values(st.d).filter(d => d.escolha).length, pares: o}; }
async function gravar() { localStorage.setItem(LS, JSON.stringify(st)); if (!arquivo) return;
  const w = await arquivo.createWritable(); await w.write(JSON.stringify(doc(), null, 1)); await w.close();
  document.getElementById('estado').textContent = 'Gravado às ' + new Date().toLocaleTimeString(); }
function mostrar() { const t = TELAS[st.i], d = D(t.id), feitos = Object.values(st.d).filter(x => x.escolha).length;
  const tab = ['A','B'].map(v => `<tr><th>${v}</th>` + EIXOS.map(e => `<td>${e}<br>` + NIVEIS.map(([n, c]) =>
      `<button class="${c} ${d.eixos[v][e] === n ? 'sim' : ''}" data-v="${v}" data-e="${e}" data-n="${n}">${n}</button>`).join('') + '</td>').join('')
    + `<td>defeito<br><button class="nao ${d.defeito[v] ? 'sim' : ''}" data-def="${v}">sim</button></td></tr>`).join('');
  document.getElementById('tela').innerHTML = `<h2>Par ${t.n} de ${TELAS.length}</h2><div class="texto">${t.texto}</div>
   <div class="linha"><span class="rot">Ator (original)</span><audio id="o" controls preload="auto" src="${t.ator}"></audio></div>
   <div class="linha"><span class="rot">A</span><audio id="pa" controls preload="auto" src="${t.A}"></audio></div>
   <div class="linha"><span class="rot">B</span><audio id="pb" controls preload="auto" src="${t.B}"></audio></div>
   <div class="linha"><span class="rot">Melhor</span>${['A','B','Igual','Nenhuma atende'].map(v => `<button data-c="${v}" class="${d.escolha === v ? 'sim' : ''}">${v}</button>`).join('')}</div>
   <table>${tab}</table>
   <div class="marcas">Momentos marcados: ${d.marcas.map((m, k) => `${m.voz} ${m.t.toFixed(1)} s <a href="#" data-x="${k}">×</a>`).join(' · ') || 'nenhum'}</div>
   <textarea id="com" placeholder="Comentário (opcional): o que acertou, o que falta">${d.comentario || ''}</textarea>
   <div class="nav"><button id="ant">← anterior</button><span>${feitos} de ${TELAS.length} com escolha · faltam ${TELAS.length - feitos}</span>
   <span><button id="limpar">Desmarcar este par</button><button id="prox">próximo →</button></span></div>`;
  for (const [id, v] of [['pa','A'],['pb','B'],['o',null]]) document.getElementById(id).onplay = () => tocando = v;
  document.querySelectorAll('[data-c]').forEach(b => b.onclick = () => escolher(b.dataset.c));
  document.querySelectorAll('[data-e]').forEach(b => b.onclick = () => { const e = d.eixos[b.dataset.v]; e[b.dataset.e] = e[b.dataset.e] === b.dataset.n ? undefined : b.dataset.n; gravar(); mostrar(); });
  document.querySelectorAll('[data-def]').forEach(b => b.onclick = () => { d.defeito[b.dataset.def] = !d.defeito[b.dataset.def]; gravar(); mostrar(); });
  document.querySelectorAll('[data-x]').forEach(a => a.onclick = ev => { ev.preventDefault(); d.marcas.splice(+a.dataset.x, 1); gravar(); mostrar(); });
  document.getElementById('com').onchange = ev => { d.comentario = ev.target.value; gravar(); };
  document.getElementById('ant').onclick = () => ir(-1); document.getElementById('prox').onclick = () => ir(1);
  document.getElementById('limpar').onclick = () => { delete st.d[t.id]; gravar(); mostrar(); }; }
function ir(k) { st.i = Math.max(0, Math.min(TELAS.length - 1, st.i + k)); gravar(); mostrar(); }
function escolher(c) { const d = D(TELAS[st.i].id); d.escolha = d.escolha === c ? null : c; gravar(); mostrar(); }
function tocar(id) { document.querySelectorAll('audio').forEach(a => a.pause()); const a = document.getElementById(id); a.currentTime = 0; a.play(); }
function marcar() { if (!tocando) return; const a = document.getElementById(tocando === 'A' ? 'pa' : 'pb'); D(TELAS[st.i].id).marcas.push({voz: tocando, t: a.currentTime}); gravar(); mostrar(); }
document.addEventListener('keydown', ev => { if (ev.target.tagName === 'TEXTAREA' || ev.ctrlKey || ev.metaKey || ev.altKey) return; const k = ev.key.toLowerCase();
  const m = {'1': () => tocar('o'), '2': () => tocar('pa'), '3': () => tocar('pb'), 'a': () => escolher('A'), 'b': () => escolher('B'), 'i': () => escolher('Igual'),
    'n': () => escolher('Nenhuma atende'), 'm': marcar, 'enter': () => ir(1), 'arrowright': () => ir(1), 'arrowleft': () => ir(-1)};
  if (m[k]) { ev.preventDefault(); m[k](); } });
document.getElementById('salvar').onclick = async () => { if (!window.showSaveFilePicker) return alert('Use "Baixar JSON".');
  arquivo = await showSaveFilePicker({suggestedName: 'escolhas.json'}); gravar(); };
document.getElementById('abrir').onclick = async () => { if (!window.showOpenFilePicker) return alert('Navegador sem essa função.');
  const [h] = await showOpenFilePicker(); const dd = JSON.parse(await (await h.getFile()).text());
  for (const [id, p] of Object.entries(dd.pares || {})) if (dd.formato === 2) st.d[id] = {escolha: p.escolha, eixos: p.eixos, defeito: p.defeito, marcas: p.marcas || [], comentario: p.comentario || ''};
  localStorage.setItem(LS, JSON.stringify(st)); mostrar(); };
document.getElementById('baixar').onclick = () => { const a = document.createElement('a');
  a.href = URL.createObjectURL(new Blob([JSON.stringify(doc(), null, 1)], {type: 'application/json'})); a.download = 'escolhas.json'; a.click(); };
mostrar();
</script></body></html>"""
pagina = (MODELO.replace("__TITULOJS__", json.dumps(r["titulo"], ensure_ascii=False)).replace("__TITULO__", html.escape(r["titulo"]))
          .replace("__PERGUNTA__", html.escape(r.get("pergunta", "Qual das duas vozes segue melhor a interpretação do ator?")))
          .replace("__TELAS__", json.dumps(telas, ensure_ascii=False)).replace("__CHAVE__", json.dumps(chave, ensure_ascii=False))
          .replace("__EIXOS__", json.dumps(EIXOS, ensure_ascii=False)).replace("__LS__", json.dumps("pares2-" + r["titulo"], ensure_ascii=False)))
open(os.path.join(saida, "index.html"), "w", encoding="utf-8").write(pagina)
json.dump(chave, open(os.path.join(saida, "chave.json"), "w", encoding="utf-8"), ensure_ascii=False, indent=1)
print(os.path.join(saida, "index.html"), len(telas), "pares")
