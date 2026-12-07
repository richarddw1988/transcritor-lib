"""Página de marcação em camadas (método de anotação do usuário, 2026-12-07): para cada fala, o vídeo da cena
(corte local, áudio original em inglês, 15 s antes e depois), a conversa transcrita, e três camadas separadas:
  A. intenção (principal 1–6, secundária opcional, confiança em 4 níveis);
  B. emoções (várias, intensidade 0–5) e C. expressão vocal — na fala inteira ou por trecho (o usuário divide a fala
     clicando entre as palavras; opcional).
Nenhuma resposta aparece antes de ele concluir a fala; depois, a análise independente do modelo (analise.js na pasta,
se existir) aparece para comparar. Baixa/insuficiente ou "não sei" ficam pendentes (fora do treino).

  python marcar_camadas.py roteiro.json
roteiro.json:
{"saida": ".../marcar2", "titulo": "...", "ajuda": "...", "chave": "marcar-camadas-v1",
 "contexto_s": 15,
 "itens": [{"id", "video": caminho do mkv/mp4, "trilha": "eng" (idioma do áudio), "inicio", "fim", "texto",
            "palavras": [{"texto","inicio","fim"}], "conversa": [{"inicio","fim","texto","falante"?}],
            "quem": "Hal fala com Lois" (opcional), ...campos que voltam no JSON}]}
Grava <saida>/video/<id>.mp4 (640 px, h264 crf 28, aac estéreo) e <saida>/index.html. A análise do modelo vai em
<saida>/analise.js: window.ANALISE = {"<id>": "texto"} (montada depois, por outro script).
"""
import json
import os
import subprocess
import sys

INTENCOES = [["sincero", "Sincero"], ["ironia", "Ironia"], ["sarcasmo", "Sarcasmo"], ["deboche", "Deboche"],
             ["provocacao", "Provocação"], ["nao_sei", "Não sei / evidência insuficiente"]]
CONFIANCAS = [["alta", "Alta"], ["media", "Média"], ["baixa", "Baixa"], ["insuficiente", "Insuficiente"]]
EMOCOES = ["Alegria", "Tristeza", "Raiva", "Medo", "Ansiedade", "Insegurança", "Surpresa", "Frustração", "Irritação",
           "Desprezo", "Nojo", "Vergonha", "Culpa", "Arrependimento", "Carinho", "Empatia", "Alívio", "Entusiasmo",
           "Resignação", "Incredulidade"]
VOCAL = [
    ["volume", "Volume e intensidade", ["Sussurrando", "Voz baixa", "Voz normal", "Voz elevada", "Gritando",
                                        "Explosão vocal repentina"]],
    ["velocidade", "Velocidade", ["Muito lenta", "Lenta", "Normal", "Rápida", "Acelerando progressivamente", "Desacelerando"]],
    ["entonacao", "Entonação", ["Ascendente", "Descendente", "Oscilante", "Monótona", "Dramática", "Instável",
                                "Entonação interrogativa", "Mudanças bruscas de entonação"]],
    ["voz", "Características da voz", ["Tremor", "Voz embargada", "Respiração ofegante", "Voz comprimida ou tensa",
                                        "Voz rouca", "Voz soprosa", "Riso durante a fala", "Choro", "Voz controlada",
                                        "Voz trêmula", "Articulação exagerada"]],
    ["recursos", "Recursos expressivos", ["Pausas intencionais", "Silêncios entre palavras", "Sílabas prolongadas",
                                           "Palavras enfatizadas", "Mudanças repentinas de volume",
                                           "Acentuação de determinadas palavras", "Alteração de ritmo no meio da frase",
                                           "Finalização abrupta", "Finalização suave"]],
]


def ident(nome):
    import unicodedata
    s = unicodedata.normalize("NFD", nome.lower())
    s = "".join(c for c in s if unicodedata.category(c) != "Mn")
    return "_".join("".join(c if c.isalnum() else " " for c in s).split())


r = json.load(open(sys.argv[1], encoding="utf-8"))
S = r["saida"]; CTX = r.get("contexto_s", 15)
os.makedirs(os.path.join(S, "video"), exist_ok=True)
itens = []
for it in r["itens"]:
    ini = max(0.0, it["inicio"] - CTX); fim = it["fim"] + CTX
    destino = os.path.join(S, "video", f"{it['id']}.mp4")
    if not os.path.exists(destino):
        subprocess.run(["ffmpeg", "-v", "error", "-y", "-ss", f"{ini:.2f}", "-t", f"{fim - ini:.2f}", "-i", it["video"],
                        "-map", "0:v:0", "-map", f"0:a:m:language:{it.get('trilha', 'eng')}", "-vf", "scale=640:-2",
                        "-c:v", "libx264", "-preset", "veryfast", "-crf", "28", "-ac", "2", "-af", "loudnorm=I=-20", "-c:a", "aac", "-b:a", "96k",
                        "-movflags", "+faststart", destino], check=True)
    item = {k: v for k, v in it.items() if k not in ("video", "conversa", "palavras")}
    item.update(video=f"video/{it['id']}.mp4", fala_inicio=round(it["inicio"] - ini, 2), fala_fim=round(it["fim"] - ini, 2),
                palavras=[{"texto": p["texto"], "inicio": round(p["inicio"] - ini, 2), "fim": round(p["fim"] - ini, 2)} for p in it["palavras"]],
                conversa=[{"inicio": round(max(0.0, l["inicio"] - ini), 2), "inicio_global": l["inicio"], "texto": l["texto"],
                           "falante": l.get("falante"), "esta": abs(l["inicio"] - it["inicio"]) < 0.05 or l.get("esta", False)}
                          for l in it["conversa"] if l["fim"] > ini and l["inicio"] < fim])
    itens.append(item)

conf = {"chave": r["chave"], "intencoes": INTENCOES, "confiancas": CONFIANCAS,
        "emocoes": [[ident(e), e] for e in EMOCOES], "vocal": [[g, n, [[ident(o), o] for o in op]] for g, n, op in VOCAL]}
modelo = open(os.path.join(os.path.dirname(os.path.abspath(__file__)), "modelo_camadas.html"), encoding="utf-8").read()
html = (modelo.replace("/*TITULO*/", r["titulo"]).replace("/*AJUDA*/", r["ajuda"]).replace("/*NINT*/", str(len(INTENCOES)))
        .replace("/*ITENS*/[]", json.dumps(itens, ensure_ascii=False)).replace("/*CONF*/{}", json.dumps(conf, ensure_ascii=False)))
open(os.path.join(S, "index.html"), "w", encoding="utf-8").write(html)
json.dump(itens, open(os.path.join(S, "itens.json"), "w", encoding="utf-8"), ensure_ascii=False, indent=1)
print(f"{len(itens)} itens -> {os.path.join(S, 'index.html')}")
