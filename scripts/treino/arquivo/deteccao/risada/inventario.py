"""Inventário (só leitura) dos vídeos do usuário que servem para treino: faixas de áudio, legendas em inglês (SDH?) e
marcas de risada de personagem e de plateia. Um episódio de amostra por série; o total vem do número de episódios."""
import glob
import json
import os
import re
import subprocess

E = r"E:\Videos"
PASTAS = [
    "Capitão.América.Admirável.Mundo.Novo.2025.1080p.WEB-DL.DUAL.5.1", "Como Eu Conheci Sua Mãe 2012 - 8ª Temporada Completa [WEB-DL] WWW.BLUDV.COM",
    "From", "How I Met Your Mother (2005) - 1ª Temporada", "How I Met Your Mother (2005) Season 1-9 S01-S09 (1080p MIXED x265 HEVC 10bit AAC 5.1 Silence)",
    "How I Met Your Mother.2ª.Temporada.(2006).Dublado.720p.By.Luan.Harper", "How I Met Your Mother 3ª Temporada (2008) - Dublado 720p (By-LuanHarper)",
    "How I Met Your Mother 4ª Temporada (2009) - Dublado 720p (By-LuanHarper)", "Idle Hands (1999) [1080p]",
    "Malcolm - A Vida Continua Injusta S01 2026 WEB-DL 1080p x264 DUAL 5.1", "Mortal Kombat 2 2026 WEB-DL 1080p x264 DUAL 5.1",
    "O.Sorveteiro.2026.1080p.WEB-DL.DUAL.5.1", "Origem S04E04 WEB-DL 1080p x264 DUAL 2.0", "Origem.S04E01-02.WEB-DL.1080p.x264.DUAL.2.0",
    "Quando.o.Céu.se.Engana.2025.1080p.WEB-DL.DUAL.5.1", "Quarteto Fantástico - Primeiros Passos 2025 WEB-DL 1080p x264 DUAL 5.1",
    "Spider-Noir S01 2026 WEB-DL 1080p x264 FULLHD True-Hue DUAL 5.1", "Stuart.Fails.to.Save.the.Universe.S01E08.1080p.WEB-DL.DUAL.5.1",
    "Superman.2025.1080p.WEB-DL.DUAL.5.1", "Terror.em.Silent.Hill.Regresso.Para.o.Inferno.2026.1080p.WEB-DL.DUAL.5.1",
    "Thunderbolts.2025.1080p.WEB-DL.DUAL.5.1", "Trilogia - Se Beber, Não Case! (2009-2013) 5.1 BluRay Dual Áudio 720p By-LuaHarper",
    "Tron.Ares.2025.WEBRip.EN.1080p.x264.5.1-SF", "Truque.de.Mestre.O.3.Ato.2025.WEB-DL.1080p.x264.DUAL.5.1-SF",
    "Wolverine.e.os.X-Men.(2008).BluRay.720p.Dual.Audio.D4V1.WWW.BLUDV.COM", "X-Men [Volume 01]",
    "www.UIndex.org    -    IT Welcome to Derry S00E01 1080p AMZN WEB-DL DDP5 1 H 264 DUAL-BiOMA",
    "{WWW.BLUDV.COM} O Rei da Montanha 2018 (1080p - FULL) Acesse o ORIGINAL WWW.BLUDV.COM",
]
RISO = re.compile(r"[\[(][^\])]*(laugh|chuckl|giggl|snicker|cackl)[^\])]*[\])]", re.I)
PLATEIA = re.compile(r"[\[(][^\])]*(audience|studio|crowd|laugh track|plateia|platéia)[^\])]*[\])]", re.I)
OUTROS = re.compile(r"[\[(][^\])]*(scream|gasp|sigh|grunt|groan|pant|yell|shout)[^\])]*[\])]", re.I)


def probe(arq):
    r = subprocess.run(["ffprobe", "-v", "error", "-show_entries", "stream=index,codec_type:stream_tags=language,title:format=duration",
                        "-of", "json", arq], capture_output=True, text=True)
    return json.loads(r.stdout or "{}")


def contar(texto):
    linhas = [l for l in texto.replace("\r", "").split("\n")]
    plateia = sum(bool(PLATEIA.search(l)) for l in linhas)
    risos = sum(bool(RISO.search(l)) and not PLATEIA.search(l) for l in linhas)
    return risos, plateia, sum(bool(OUTROS.search(l)) for l in linhas)


res = []
for pasta in PASTAS:
    base = os.path.join(E, pasta)
    videos = sorted(v for v in glob.glob(os.path.join(base, "**", "*"), recursive=True)
                    if v.lower().endswith((".mkv", ".mp4", ".avi")) and "bludv.mp4" not in v.lower())
    if not videos:
        continue
    amostra = videos[0]
    info = probe(amostra)
    aud = [(s.get("tags", {}).get("language", "?"), s.get("tags", {}).get("title", "")) for s in info.get("streams", []) if s["codec_type"] == "audio"]
    subs = [(s["index"], s.get("tags", {}).get("language", "?"), s.get("tags", {}).get("title", "")) for s in info.get("streams", []) if s["codec_type"] == "subtitle"]
    sdh_txt, fonte = "", ""
    for idx, lang, titulo in subs:
        if lang.startswith("en"):
            r = subprocess.run(["ffmpeg", "-v", "error", "-i", amostra, "-map", f"0:{idx}", "-f", "srt", "-"], capture_output=True, text=True, encoding="utf-8", errors="ignore")
            if r.stdout and (not sdh_txt or "sdh" in titulo.lower()):
                sdh_txt, fonte = r.stdout, f"embutida {titulo or lang}"
    if not sdh_txt:
        srt = [s for s in glob.glob(os.path.join(base, "**", "*.srt"), recursive=True)]
        if srt:
            sdh_txt, fonte = open(srt[0], encoding="utf-8", errors="ignore").read(), "srt " + os.path.basename(srt[0])
    risos, plateia, outros = contar(sdh_txt)
    marcas = len(re.findall(r"[\[(][^\])]{2,40}[\])]", sdh_txt))
    res.append({"pasta": pasta[:60], "episodios": len(videos), "duracao_min": round(float(info.get("format", {}).get("duration", 0)) / 60, 1),
                "audio": aud, "legendas": [(l, t) for _, l, t in subs], "legenda_en": fonte, "marcas_total": marcas,
                "risos_personagem": risos, "plateia": plateia, "outros_sons": outros})
    print(json.dumps(res[-1], ensure_ascii=False), flush=True)
json.dump(res, open(r"F:\Projeto\detector-risada\inventario.json", "w", encoding="utf-8"), ensure_ascii=False, indent=1)
