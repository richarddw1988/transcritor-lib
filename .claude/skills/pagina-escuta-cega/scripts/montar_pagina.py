"""Página de escuta cega: para cada trecho, o original e as versões em ordem sorteada (A/B/C...), botões para escolher a
melhor e anotar, chave escondida no fim. Tudo local: abre com duplo clique, guarda no navegador e grava/baixa um JSON.

Uso:
  python montar_pagina.py roteiro.json [--aceitar-reprovada]

--aceitar-reprovada: só quando o usuário pediu para ouvir mesmo com o juiz reprovando (2026-12-12, Derry v3). O veredito
fica no juiz.json e cada trecho reprovado mostra o motivo na página, sem dizer a letra: o texto vem de "motivos" (lista,
opcional, no trecho do juiz.json) ou, sem ela, de "problemas" (que pode citar a fala e entregar a letra). Versão sem juiz
continua recusada.

roteiro.json:
{
  "titulo": "Gritos da v37",
  "saida": "F:/Projeto/transcritor-lib/dados/testes/escuta-dublagem/v37/cega",
  "semente": 37,
  "pergunta": "Qual soa mais com raiva, sem perder a voz do personagem?",   (opcional)
  "eixos": ["tom", "ênfase"],   (opcional; padrão: tom, ênfase, ritmo/pausa, naturalidade)
  "fixas": [ {"nome": "Original (inglês)", "arquivo": "...mkv", "faixa": 2} ],   (tocam antes, com nome; opcional)
  "versoes": [ {"nome": "v36", "arquivo": "...v36.pt.revisar.mkv", "faixa": 1},
               {"nome": "v37", "arquivo": "...v37.pt.revisar.mkv", "faixa": 1} ],
  "trechos": [ {"id": "0m33", "inicio": 31.5, "fim": 37.5, "nota": "fala com raiva"} ],
  "juiz": "...juiz.json"   (obrigatório: {"versoes": {<nome da versão>: {<id do trecho>: {"problemas": [...]}}}}, do juiz
                            da skill transferir-prosodia; versão com problema recusa a página, menos a marcada "atual": true)
}
"arquivo" pode ser vídeo (pega a faixa de áudio "faixa", contada a partir de 0 entre as faixas de áudio) ou WAV; ou, em
vez de "arquivo", "pasta": uma pasta com <id>.wav já recortados (ex.: risadas geradas), tocados inteiros.
"""
import html
import json
import os
import random
import subprocess
import sys

aceitar = "--aceitar-reprovada" in sys.argv[1:]
r = json.load(open(next(a for a in sys.argv[1:] if not a.startswith("--")), encoding="utf-8"))

# Nenhuma página sem o juiz (skill transferir-prosodia, scripts/juiz.py): toda versão precisa estar no relatório do juiz,
# aprovada em todos os trechos. A versão em uso hoje na lib pode entrar reprovada com "atual": true (é a régua de
# comparação); o problema dela sai no console (não na página, para não entregar a letra) e vai na mensagem ao usuário. Pedido do usuário (2026-12-07), depois de uma página com frases
# inventadas, fim cortado e voz de mulher num homem que ninguém tinha conferido.
if "juiz" not in r or not os.path.exists(r["juiz"]):
    sys.exit('Recusado: o roteiro precisa de "juiz": <relatório do juiz> (rode o juiz da skill transferir-prosodia antes).')
juiz = json.load(open(r["juiz"], encoding="utf-8"))["versoes"]
avisos_juiz, recusas, motivos = {}, [], {}
for v in r["versoes"]:
    for t in r["trechos"]:
        rel = juiz.get(v["nome"], {}).get(t["id"])
        if "pasta" in v and not os.path.exists(os.path.join(v["pasta"], f"{t['id']}.wav")) and rel is not None and rel.get("problemas"):
            continue  # nenhuma semente aprovada desta versão neste trecho: fica fora do trecho (o trecho tem menos letras)
        if rel is None:
            recusas.append(f'{v["nome"]} / {t["id"]}: não passou pelo juiz')
        elif rel.get("problemas"):
            if v.get("atual"):
                avisos_juiz.setdefault(t["id"], []).append(f'{v["nome"]}: {"; ".join(rel["problemas"])}')
            elif aceitar:
                motivos.setdefault(t["id"], []).extend(rel.get("motivos") or rel["problemas"])
            else:
                recusas.append(f'{v["nome"]} / {t["id"]}: {"; ".join(rel["problemas"])}')
if recusas:
    sys.exit("Recusado, o juiz reprovou:\n  " + "\n  ".join(recusas))
for tid, avs in avisos_juiz.items():
    print(f"aviso {tid}: versão atual reprovada pelo juiz: {' | '.join(avs)}")
for tid, ms in motivos.items():
    print(f"aviso {tid}: entrou reprovada pelo juiz (--aceitar-reprovada): {'; '.join(ms)}")
saida = r["saida"]
os.makedirs(os.path.join(saida, "audio"), exist_ok=True)
rng = random.Random(r.get("semente", 0))


def recortar(fonte: dict, t: dict, destino: str) -> None:
    if "pasta" in fonte:
        entrada = os.path.join(fonte["pasta"], f"{t['id']}.wav")
        cmd = ["ffmpeg", "-v", "error", "-y", "-i", entrada]
    else:
        cmd = ["ffmpeg", "-v", "error", "-y", "-ss", str(t["inicio"]), "-t", str(t["fim"] - t["inicio"]), "-i", fonte["arquivo"],
               "-map", f"0:a:{fonte.get('faixa', 0)}"]
    subprocess.run(cmd + ["-ac", "2", "-c:a", "aac", "-b:a", "160k", destino], check=True)


EIXOS = r.get("eixos") or ["tom", "ênfase", "ritmo/pausa", "naturalidade"]  # nota por eixo de cada voz (pedido do usuário, 2026-12-09)
NIVEIS = [("atende", "ok", "✓"), ("quase", "quase", "~"), ("não", "nao", "✗")]  # valor no JSON, cor, símbolo
blocos, chave, itens_js = [], {}, []
for t in r["trechos"]:
    ordem = [k for k, v in enumerate(r["versoes"]) if "pasta" not in v or os.path.exists(os.path.join(v["pasta"], f"{t['id']}.wav"))]
    if not ordem:  # nenhuma versão aprovada pelo juiz: o trecho não entra (página com fala vazia, 2026-12-10)
        print(f"aviso {t['id']}: nenhuma versão aprovada pelo juiz; trecho fora da página")
        continue
    rng.shuffle(ordem)
    letras = [chr(65 + k) for k in range(len(ordem))]
    fixas = []
    for k, f in enumerate(r.get("fixas", [])):
        arq = f"audio/{t['id']}_fixa{k}.m4a"
        recortar(f, t, os.path.join(saida, arq))
        fixas.append(f'<div class="linha"><span class="rot">{html.escape(f["nome"])}</span><audio controls preload="none" src="{arq}"></audio></div>')
    sorteadas = []
    chave[t["id"]] = {}
    for letra, v in zip(letras, ordem):
        arq = f"audio/{t['id']}_{letra}.m4a"
        recortar(r["versoes"][v], t, os.path.join(saida, arq))
        chave[t["id"]][letra] = r["versoes"][v]["nome"]
        sorteadas.append(f'<div class="linha"><span class="rot">{letra}</span><audio controls preload="none" src="{arq}"></audio></div>')
    grade = ('<table class="eixos"><thead><tr><th></th>' + "".join(f"<th>{html.escape(e)}</th>" for e in EIXOS) + "<th>defeito</th></tr></thead><tbody>"
             + "".join(f"<tr><th>{l}</th>" + "".join('<td><span class="seg">' + "".join(
                 f'<button class="{c}" data-t="{t["id"]}" data-l="{l}" data-e="{html.escape(e)}" data-n="{n}" title="{l}, {html.escape(e)}: {n}" aria-label="{l}, {html.escape(e)}: {n}">{s}</button>'
                 for n, c, s in NIVEIS) + "</span></td>" for e in EIXOS)
                 + f'<td><button class="nao" data-t="{t["id"]}" data-l="{l}" data-e="defeito" data-n="sim" title="{l} tem defeito">tem</button></td></tr>' for l in letras)
             + "</tbody></table>")
    aviso = "".join(f"<li>{html.escape(m)}</li>" for m in motivos.get(t["id"], []))
    aviso = f'<div class="juiz">Juiz reprovou uma das versões deste trecho:<ul>{aviso}</ul></div>' if aviso else ""
    botoes = "".join(f'<button data-t="{t["id"]}" data-v="{l}">{l}</button>' for l in letras + ["Iguais", "Nenhuma atende"])
    tempo = f"{int(t.get('inicio', 0) // 60)}:{int(t.get('inicio', 0) % 60):02d}" if "inicio" in t else ""
    blocos.append(f'<section id="s_{t["id"]}"><h2>{html.escape(t["id"])} <small>{tempo} {html.escape(t.get("nota", ""))}</small></h2>'
                  + aviso + "".join(fixas) + "".join(sorteadas)
                  + f'<div class="escolha"><b>Melhor</b> {botoes}</div>{grade}<textarea data-t="{t["id"]}" placeholder="O que acertou / o que falta (opcional)"></textarea></section>')
    itens_js.append(t["id"])

chave_txt = "\n".join(f"{i}: " + ", ".join(f"{l} = {n}" for l, n in m.items()) for i, m in chave.items())
pagina = f"""<!DOCTYPE html><html lang="pt-BR"><head><meta charset="utf-8"><title>{html.escape(r['titulo'])}</title>
<style>body{{font:15px/1.45 system-ui,"Segoe UI",sans-serif;max-width:820px;margin:0 auto;padding:16px 20px 60px;background:#f6f5f2;color:#1d1d1b}}
section{{background:#fff;border:1px solid #e2e0da;border-radius:8px;padding:10px 14px;margin:10px 0}}h2{{font-size:16px;margin:0 0 6px}}
small{{color:#6b6a65;font-weight:400}}.linha{{display:flex;align-items:center;gap:8px;margin:3px 0}}.rot{{width:130px;font-weight:600}}
audio{{height:32px;flex:1}}.escolha button{{font:inherit;padding:4px 12px;margin-right:4px;border:1px solid #ccc;background:#fff;border-radius:6px;cursor:pointer}}
.escolha button.sim{{background:#2f5d8a;color:#fff;border-color:#2f5d8a}}textarea{{width:100%;margin-top:6px;font:inherit;min-height:2.2em}}
.escolha{{margin:10px 0 8px;padding:8px 12px;background:#eef3f8;border:1px solid #cfdce8;border-radius:9px}}.escolha b{{font-size:16px;margin-right:8px}}
.escolha button{{padding:7px 18px;font-weight:600}}.juiz{{background:#fdf3e1;border:1px solid #ecd9ae;border-radius:7px;padding:5px 10px;margin:4px 0 8px;font-size:14px}}.juiz ul{{margin:2px 0;padding-left:20px}}
.eixos{{border-collapse:collapse;width:100%;margin:4px 0}}.eixos td,.eixos th{{padding:5px 4px;text-align:center;font-size:14px;border-top:1px solid #eceae4}}
.eixos thead th{{color:#6b6a65;font-weight:500;border-top:0}}.eixos tbody th{{font-size:16px;width:30px}}
.eixos button{{font:inherit;padding:3px 12px;border:1px solid #c9c6bd;background:#fff;border-radius:7px;cursor:pointer}}
.seg{{display:inline-flex}}.eixos .seg button{{padding:3px 0;width:36px;border-radius:0;font-weight:700}}.seg button+button{{border-left:0}}
.eixos .seg button:first-child{{border-radius:7px 0 0 7px}}.eixos .seg button:last-child{{border-radius:0 7px 7px 0}}
.eixos button.sim{{color:#fff}}.eixos button.ok.sim{{background:#2e7d4f}}.eixos button.quase.sim{{background:#b9822a}}.eixos button.nao.sim{{background:#a33b2b}}
.barra button{{font:inherit;padding:5px 12px;margin-right:6px}}details{{margin-top:24px}}</style></head><body>
<h1>{html.escape(r['titulo'])}</h1><p>{html.escape(r.get('pergunta', 'Ouça e escolha a melhor de cada trecho.'))} As letras estão em ordem sorteada em cada trecho; a chave fica no fim, fechada.</p>
<p><small>Na grade, para cada voz: <b>✓</b> atende, <b>~</b> quase, <b>✗</b> não atende (opcional). Clicar de novo desmarca.</small></p>
<div class="barra"><button id="salvar">Salvar em arquivo…</button><button id="baixar">Baixar JSON</button><button id="abrir">Abrir escolhas.json…</button> <span id="conta"></span> <span id="estado"></span></div>
{''.join(blocos)}
<details><summary>Chave (abra só depois de escolher)</summary><pre>{html.escape(chave_txt)}</pre></details>
<script>
const CHAVE_LS = {json.dumps('escuta-' + r['titulo'])}, CHAVE = {json.dumps(chave, ensure_ascii=False)};
let st = JSON.parse(localStorage.getItem(CHAVE_LS) || '{{"escolha":{{}},"nota":{{}},"eixos":{{}}}}'), arquivo = null; st.eixos = st.eixos || {{}};
function doc() {{ const o = {{}}; for (const t of {json.dumps(itens_js)}) o[t] = {{escolha: st.escolha[t] || null,
  versao: st.escolha[t] && CHAVE[t][st.escolha[t]] ? CHAVE[t][st.escolha[t]] : st.escolha[t] || null, nota: st.nota[t] || '',
  eixos: Object.fromEntries(Object.entries(st.eixos[t] || {{}}).map(([l, e]) => [CHAVE[t][l] || l, e]))}};
  return {{pagina: {json.dumps(r['titulo'])}, atualizado: new Date().toISOString(), trechos: o}}; }}
async function gravar() {{ localStorage.setItem(CHAVE_LS, JSON.stringify(st)); if (!arquivo) return;
  const w = await arquivo.createWritable(); await w.write(JSON.stringify(doc(), null, 1)); await w.close();
  document.getElementById('estado').textContent = 'Gravado às ' + new Date().toLocaleTimeString(); }}
function pintar() {{ const n = Object.keys(CHAVE).length, f = Object.keys(CHAVE).filter(t => st.escolha[t]).length;
  document.getElementById('conta').textContent = `${{f}} de ${{n}} com escolha · faltam ${{n - f}}`;
  document.querySelectorAll('.escolha button').forEach(b => b.classList.toggle('sim', st.escolha[b.dataset.t] === b.dataset.v));
  document.querySelectorAll('textarea').forEach(a => a.value = st.nota[a.dataset.t] || '');
  document.querySelectorAll('.eixos button').forEach(b => b.classList.toggle('sim', ((st.eixos[b.dataset.t] || {{}})[b.dataset.l] || {{}})[b.dataset.e] === b.dataset.n)); }}
document.querySelectorAll('.eixos button').forEach(b => b.onclick = () => {{ const t = st.eixos[b.dataset.t] = st.eixos[b.dataset.t] || {{}};
  const l = t[b.dataset.l] = t[b.dataset.l] || {{}}; l[b.dataset.e] = l[b.dataset.e] === b.dataset.n ? undefined : b.dataset.n; pintar(); gravar(); }});
document.querySelectorAll('.escolha button').forEach(b => b.onclick = () => {{ st.escolha[b.dataset.t] = st.escolha[b.dataset.t] === b.dataset.v ? null : b.dataset.v; pintar(); gravar(); }});
document.querySelectorAll('textarea').forEach(a => a.onchange = () => {{ st.nota[a.dataset.t] = a.value; gravar(); }});
document.getElementById('salvar').onclick = async () => {{ if (!window.showSaveFilePicker) return alert('Use "Baixar JSON".');
  arquivo = await showSaveFilePicker({{suggestedName: 'escolhas.json'}}); gravar(); }};
document.getElementById('baixar').onclick = () => {{ const a = document.createElement('a');
  a.href = URL.createObjectURL(new Blob([JSON.stringify(doc(), null, 1)], {{type: 'application/json'}})); a.download = 'escolhas.json'; a.click(); }};
document.getElementById('abrir').onclick = async () => {{ if (!window.showOpenFilePicker) return alert('Navegador sem essa função.');
  const [h] = await showOpenFilePicker(), dd = JSON.parse(await (await h.getFile()).text());
  for (const [t, o] of Object.entries(dd.trechos || {{}})) if (CHAVE[t]) {{ const letra = v => Object.keys(CHAVE[t]).find(l => CHAVE[t][l] === v) || v;
    st.escolha[t] = letra(o.versao); st.nota[t] = o.nota; st.eixos[t] = Object.fromEntries(Object.entries(o.eixos || {{}}).map(([v, e]) => [letra(v), e])); }}
  pintar(); gravar(); }};
document.querySelectorAll('audio').forEach(a => a.onplay = () => document.querySelectorAll('audio').forEach(b => b !== a && b.pause()));
pintar();
</script></body></html>"""
open(os.path.join(saida, "index.html"), "w", encoding="utf-8").write(pagina)
json.dump(chave, open(os.path.join(saida, "chave.json"), "w", encoding="utf-8"), ensure_ascii=False, indent=1)
print(os.path.join(saida, "index.html"))
