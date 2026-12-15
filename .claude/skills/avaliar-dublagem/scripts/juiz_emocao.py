"""Juiz de emoção sem escuta: a voz dublada acompanha a interpretação da dublagem profissional da mesma cena?

uso: .venv-medidas\\Scripts\\python juiz_emocao.py --titulo AVAL SAIDA.mkv.dublagem.json [--titulo AVAL2 OUTRA.dublagem.json]
         --versoes v28e atual [--json resultado.json] [--sem-ativacao] [--medidor odyssey|msp]
     ou:  ... juiz_emocao.py --manifesto bancada.json --versoes atual calma   (falas soltas; formato em carregar_manifesto)
     Cada AVAL precisa de voz_original.pcm, voz_profissional.pcm e voz_<versão>.pcm (separar_voz.py). As janelas e os
     personagens vêm do .dublagem.json (falas de 1 s ou mais); a mesma janela é medida em todas as vozes.

O que mede, fala a fala, em cada voz: ativação e dominância (WavLM do Odyssey 2024, por ativacao_odyssey.py; com
--medidor msp, o audeering msp-dim, por ativacao_msp.py; os dois no ambiente dados/leitura-voz/.venv-dim, na CPU) e, pelo
Praat, tom mediano, fração com tom (voz soprada/sussurro) e HNR. Tudo relativo à
média do próprio personagem: o juiz não premia uma voz por ser parecida com o dublador, só por subir e descer junto
com a interpretação. Por eixo:
  segue      Spearman (dentro do personagem) entre a versão e a profissional; o ator original dá o teto.
  amplitude  desvio da versão / desvio da profissional (abaixo de 1 = achata).
  nivel      média da versão menos a da profissional (ativação, dominância, fração com tom, HNR).
Nota = média do "segue" nos 5 eixos; "% do ator" = nota / nota do ator. Acaso = a mesma versão com as falas sorteadas
dentro do personagem. Diferença entre versões: reamostragem pareada das falas (IC 90%).

Validação (2026-12-14, Derry e Superman 10 min, 156 falas, medidor odyssey; docs/modelos.md): só entram eixos em que o
ator e a profissional concordam (Spearman dentro do personagem: ativação 0,81, dominância 0,81, tom 0,71, fração com tom
0,57, HNR 0,38; positividade 0,06 e faixa de tom 0,29 ficam de fora). Notas: ator 0,657, v28e 0,176, atual 0,220, acaso
(p95) até 0,09; atual − v28e +0,044 (IC 90% −0,045 a +0,128). Com o msp-dim, o medidor até 2026-12-14: ativação 0,73,
dominância 0,71; ator 0,620, v28e 0,166, atual 0,154. Os dois concordam em 0,86 na ativação da profissional, mas as notas
não se comparam entre medidores: cada um tem o seu cache. Não use bancadas em que
a amostra de voz é a própria fala profissional (conjunto_grande do Thunderbolts): a voz copia a interpretação da amostra
e o juiz mede a cópia, não a geração.

Fora do tom: falas em que a ativação relativa da versão se afasta da profissional mais do que o ator se afasta em 90%
das falas, com o sentido (intensa ou calma demais) — pista para corrigir, não reprovação.
"""
import argparse
import json
import os
import subprocess
import sys

import numpy as np

AQUI = os.path.dirname(os.path.abspath(__file__))
RAIZ = os.path.abspath(os.path.join(AQUI, "..", "..", "..", ".."))
MEDIDORES = {"odyssey": "ativacao_odyssey.py", "msp": "ativacao_msp.py"}
EIXOS = ["ativacao", "dominancia", "tom", "com_tom", "hnr"]
INFORMATIVOS = ["positividade", "faixa"]
SEM_NIVEL = {"tom", "faixa"}  # o tom mediano é do timbre da voz: só a subida e a descida contam


def medir_praat(x, sr=16000):
    import parselmouth
    s = parselmouth.Sound(x.astype(np.float64), sr)
    f0 = s.to_pitch(time_step=0.01, pitch_floor=65, pitch_ceiling=650).selected_array["frequency"]
    h = s.to_harmonicity_cc(time_step=0.01).values[0]
    h = h[h > -100]
    v = f0 > 0
    if v.sum() < 6:
        return {"tom": np.nan, "faixa": np.nan, "com_tom": float(v.mean()) if len(f0) else np.nan,
                "hnr": float(np.median(h)) if len(h) else np.nan}
    st = 12 * np.log2(f0[v] / 100)
    return {"tom": float(np.median(st)), "faixa": float(np.percentile(st, 90) - np.percentile(st, 10)),
            "com_tom": float(v.mean()), "hnr": float(np.median(h)) if len(h) else np.nan}


def posto(x):
    o = np.argsort(x, kind="stable")
    r = np.empty(len(x))
    r[o] = np.arange(len(x))
    for v in np.unique(x):  # empates com o posto médio
        m = x == v
        if m.sum() > 1:
            r[m] = r[m].mean()
    return r


def spearman(a, b):
    ok = ~np.isnan(a) & ~np.isnan(b)
    if ok.sum() < 8:
        return np.nan
    a, b = posto(a[ok]), posto(b[ok])
    return float(np.corrcoef(a, b)[0, 1])


def relativo(x, grupo):
    """Valor menos a média do personagem (personagem com menos de 4 falas medidas fica de fora)."""
    o = np.full(len(x), np.nan)
    for g in np.unique(grupo):
        m = (grupo == g) & ~np.isnan(x)
        if m.sum() >= 4:
            o[m] = x[m] - x[m].mean()
    return o


def carregar_falas(titulos, minimo, versoes):
    """Falas de dublagens inteiras: janela e personagem do .dublagem.json, vozes voz_<nome>.pcm da pasta."""
    falas, usados = [], set()
    for pasta, dub in titulos:
        partes = os.path.normpath(os.path.abspath(pasta)).split(os.sep)
        nome = partes[-2] if partes[-1] == "medir" and len(partes) > 1 else partes[-1]  # AVAL/medir -> AVAL
        while nome in usados:  # o personagem é título:falante, então o título precisa ser único
            nome += "+"
        usados.add(nome)
        for i, f in enumerate(json.load(open(dub, encoding="utf-8-sig"))):
            if f.get("falante") is None or f["fim"] - f["inicio"] < minimo:
                continue
            vozes = {v: [os.path.join(pasta, f"voz_{v}.pcm"), f["inicio"], f["fim"]] for v in ["original", "profissional"] + versoes}
            falas.append({"titulo": nome, "id": i, "inicio": f["inicio"], "personagem": f"{nome}:{f['falante']}",
                          "texto": f.get("texto", ""), "original": f.get("original", ""), "vozes": vozes})
    return falas


def carregar_manifesto(arq):
    """Bancada de falas soltas: lista de {"titulo", "id", "personagem", "texto", "vozes": {nome: [arquivo, inicio, fim]}}
    (inicio/fim null = arquivo inteiro). Uma versão pode ter várias sementes: {nome: [[arq, null, null], [arq2, ...]]};
    as medidas são a média delas."""
    falas = json.load(open(arq, encoding="utf-8-sig"))
    for f in falas:
        f.setdefault("inicio", 0.0)
        f.setdefault("original", "")
    return falas


def ler_audio(arq, ini, fim):
    if arq.endswith(".pcm"):
        m = np.memmap(arq, dtype=np.int16, mode="r")
        return np.asarray(m[int((ini or 0) * 16000):int(fim * 16000) if fim else None], np.float32) / 32768
    import wave
    with wave.open(arq) as w:
        sr, ch, larg = w.getframerate(), w.getnchannels(), w.getsampwidth()
        x = np.frombuffer(w.readframes(w.getnframes()), {2: np.int16, 4: np.int32}[larg]).astype(np.float32)
    x = x.reshape(-1, ch).mean(1) / (32768 if larg == 2 else 2**31)
    if ini is not None:
        x = x[int(ini * sr):int(fim * sr) if fim else None]
    if sr != 16000:
        x = np.interp(np.arange(0, len(x), sr / 16000), np.arange(len(x)), x).astype(np.float32)
    return x


def chave(arq, ini, fim):
    return f"{os.path.abspath(arq).replace(os.sep, '/')}|{'' if ini is None else f'{ini:.3f}'}|{'' if fim is None else f'{fim:.3f}'}"


def medir_tudo(falas, cache_arq, sem_ativacao, python_medidor, medidor):
    """Medidas de cada fala e voz (média das sementes). M[(fala, voz)] = {eixo: valor}."""
    trechos = {}
    for f in falas:
        for v, t in f["vozes"].items():
            for arq, ini, fim in (t if isinstance(t[0], list) else [t]):
                trechos[chave(arq, ini, fim)] = (arq, ini, fim)
    if not sem_ativacao:
        lista = cache_arq[:-5] + "_lista.txt"
        with open(lista, "w", encoding="utf-8") as s:
            for k, (arq, ini, fim) in trechos.items():
                s.write(f"{k}\t{arq}" + (f"\t{ini:.3f}\t{fim:.3f}" if ini is not None else "") + "\n")
        subprocess.run([python_medidor, os.path.join(AQUI, MEDIDORES[medidor]), lista, cache_arq], check=True)
    cache = json.load(open(cache_arq, encoding="utf-8")) if os.path.exists(cache_arq) else {}
    medidas = {}
    for k, (arq, ini, fim) in trechos.items():
        x = ler_audio(arq, ini, fim)
        m = medir_praat(x) if len(x) > 1600 else {}
        for e in ("ativacao", "dominancia", "positividade"):
            m[e] = cache.get(k, {}).get(e, np.nan)
        medidas[k] = m
    M = {}
    for n, f in enumerate(falas):
        for v, t in f["vozes"].items():
            ms = [medidas[chave(*q)] for q in (t if isinstance(t[0], list) else [t])]
            M[(n, v)] = {e: float(np.nanmean([m.get(e, np.nan) for m in ms])) if any(not np.isnan(m.get(e, np.nan)) for m in ms) else np.nan
                         for e in EIXOS + INFORMATIVOS + ["positividade"]}
    return M


def medir_palavras(falas, cache_arq, modelo, fios):
    """Palavras (Whisper na CPU, no contêiner da imagem do Speaches) e medidas de cada uma, por fala e voz:
    {(fala, voz): [(palavras, medidas), ...uma por semente]}. O cache guarda só as palavras."""
    import juiz_palavra
    trechos = {}
    for f in falas:
        for v, t in f["vozes"].items():
            for arq, ini, fim in (t if isinstance(t[0], list) else [t]):
                trechos[chave(arq, ini, fim)] = (arq, ini, fim, "en" if v == "original" else "pt")
    cache_arq = os.path.abspath(cache_arq)
    pasta, nome = os.path.split(cache_arq)
    with open(cache_arq[:-5] + "_lista.txt", "w", encoding="utf-8", newline="\n") as s:
        for k, (arq, ini, fim, idioma) in trechos.items():
            rel = os.path.relpath(os.path.abspath(arq), RAIZ).replace(os.sep, "/")
            if rel.startswith(".."):
                raise SystemExit(f"--palavras só lê arquivos dentro de {RAIZ}: {arq}")
            s.write(f"{k}\t{rel}\t{ini or 0:.3f}\t{'' if fim is None else f'{fim:.3f}'}\t{idioma}\n")
    subprocess.run(["docker", "run", "--rm", "--name", f"juiz-palavras-{os.getpid()}", "-e", f"MODELO={modelo}", "-e", f"FIOS={fios}", "-e", "OMP_WAIT_POLICY=PASSIVE", "-e", "KMP_BLOCKTIME=0",
                    "-v", f"{RAIZ}:/r:ro", "-v", f"{pasta}:/o", "-v", "transcritor_hf-cache-speaches:/home/ubuntu/.cache/huggingface/hub:ro",
                    "--entrypoint", "/home/ubuntu/speaches/.venv/bin/python", "transcritor/speaches:0.8.3-descarregar",
                    "/r/" + os.path.relpath(os.path.join(AQUI, "palavras_whisper.py"), RAIZ).replace(os.sep, "/"),
                    f"/o/{nome[:-5]}_lista.txt", f"/o/{nome}"], check=True)
    P = json.load(open(cache_arq, encoding="utf-8"))
    medidas = {k: (P.get(k, []), juiz_palavra.medir(ler_audio(arq, ini, fim), P.get(k, []))) for k, (arq, ini, fim, _) in trechos.items()}
    return {(n, v): [medidas[chave(*q)] for q in (t if isinstance(t[0], list) else [t])] for n, f in enumerate(falas) for v, t in f["vozes"].items()}


def matriz(falas, M, v, eixo, grupo):
    return relativo(np.array([M[(n, v)].get(eixo, np.nan) for n in range(len(falas))], float), grupo)


def nota(R, v, idx, eixos=EIXOS):
    return float(np.nanmean([spearman(R[(v, e)][idx], R[("profissional", e)][idx]) for e in eixos]))


def julgar(falas, M, versoes, rodadas=1000, semente=0):
    rng = np.random.default_rng(semente)
    grupo = np.array([f["personagem"] for f in falas])
    vozes = ["original"] + versoes
    R = {(v, e): matriz(falas, M, v, e, grupo) for v in vozes + ["profissional"] for e in EIXOS + INFORMATIVOS}
    brutos = {(v, e): np.array([M[(n, v)].get(e, np.nan) for n in range(len(falas))], float) for v in vozes + ["profissional"] for e in EIXOS}
    n = len(falas)
    todas = np.arange(n)
    boots = [rng.integers(0, n, n) for _ in range(rodadas)]
    res = {"falas": n, "personagens": int(len(set(grupo))), "versoes": {}}
    for v in vozes:
        eixos = {}
        for e in EIXOS + INFORMATIVOS:
            a, b = R[(v, e)], R[("profissional", e)]
            ok = ~np.isnan(a) & ~np.isnan(b)
            bs = [spearman(a[s], b[s]) for s in boots[:300]]
            eixos[e] = {"segue": round(spearman(a, b), 3), "ic95": [round(float(q), 3) for q in np.nanpercentile(bs, [2.5, 97.5])],
                        "amplitude": round(float(np.nanstd(a[ok]) / np.nanstd(b[ok])), 2) if ok.sum() > 3 else None,
                        "informativo": e in INFORMATIVOS}
            if e not in SEM_NIVEL and e in EIXOS and np.isfinite(brutos[(v, e)] - brutos[("profissional", e)]).any():
                eixos[e]["nivel"] = round(float(np.nanmean(brutos[(v, e)] - brutos[("profissional", e)])), 3)
        nt = nota(R, v, todas)
        bs = [nota(R, v, s) for s in boots]
        # acaso: as falas da versão sorteadas dentro de cada personagem
        acaso = []
        for _ in range(200):
            perm = todas.copy()
            for g in np.unique(grupo):
                m = np.flatnonzero(grupo == g)
                perm[m] = rng.permutation(m)
            acaso.append(float(np.nanmean([spearman(R[(v, e)][perm], R[("profissional", e)]) for e in EIXOS])))
        res["versoes"][v] = {"nota": round(nt, 3), "ic95": [round(float(q), 3) for q in np.percentile(bs, [2.5, 97.5])],
                             "acaso_p95": round(float(np.percentile(acaso, 95)), 3), "eixos": eixos}
    teto = res["versoes"]["original"]["nota"]
    for v in vozes:
        res["versoes"][v]["pct_ator"] = round(100 * res["versoes"][v]["nota"] / teto) if teto > 0 else None
    # diferença pareada entre as versões (sem o ator)
    res["diferencas"] = {}
    for a_ in range(len(versoes)):
        for b_ in range(a_ + 1, len(versoes)):
            va, vb = versoes[a_], versoes[b_]
            d = [nota(R, vb, s) - nota(R, va, s) for s in boots]
            res["diferencas"][f"{vb} - {va}"] = {"nota": round(nota(R, vb, todas) - nota(R, va, todas), 3),
                                                  "ic90": [round(float(q), 3) for q in np.percentile(d, [5, 95])]}
    # falas fora do tom (ativação): tolerância = o quanto o ator se afasta da profissional em 90% das falas
    tol = float(np.nanpercentile(np.abs(R[("original", "ativacao")] - R[("profissional", "ativacao")]), 90))
    res["tolerancia_ativacao"] = round(tol, 3)
    for v in versoes:
        dif = R[(v, "ativacao")] - R[("profissional", "ativacao")]
        fora = [k for k in np.argsort(-np.abs(np.nan_to_num(dif))) if abs(dif[k]) > tol]
        res["versoes"][v]["fora_do_tom"] = [
            {"titulo": falas[k]["titulo"], "fala": falas[k]["id"], "inicio": falas[k]["inicio"], "personagem": falas[k]["personagem"],
             "sentido": "intensa demais" if dif[k] > 0 else "calma demais", "diferenca": round(float(dif[k]), 3),
             "texto": falas[k]["texto"], "original": falas[k]["original"]} for k in fora]
        res["versoes"][v]["fora_do_tom_pct"] = round(100 * len(fora) / max(1, int((~np.isnan(dif)).sum())))
    return res


def imprimir(res):
    print(f"{res['falas']} falas, {res['personagens']} personagens; nota = Spearman médio com a profissional, dentro do personagem")
    for v, r in res["versoes"].items():
        nome = "ator (teto)" if v == "original" else v
        print(f"\n{nome}: nota {r['nota']:+.2f} [{r['ic95'][0]:+.2f}; {r['ic95'][1]:+.2f}]  {r['pct_ator']}% do ator  (acaso até {r['acaso_p95']:+.2f})")
        for e, x in r["eixos"].items():
            extra = f"  nível {x['nivel']:+.3f}" if "nivel" in x else ""
            marca = " (informativo)" if x["informativo"] else ""
            print(f"  {e:13s} segue {x['segue']:+.2f} [{x['ic95'][0]:+.2f}; {x['ic95'][1]:+.2f}]  amplitude {x['amplitude']}{extra}{marca}")
        if "fora_do_tom" in r:
            print(f"  fora do tom (ativação): {r['fora_do_tom_pct']}% das falas; as 5 maiores:")
            for f in r["fora_do_tom"][:5]:
                print(f"    {f['titulo']} {f['inicio']:7.2f}s {f['sentido']:14s} {f['diferenca']:+.2f}  {f['texto']}")
    for k, d in res["diferencas"].items():
        print(f"\n{k}: {d['nota']:+.3f} (IC 90% {d['ic90'][0]:+.3f} a {d['ic90'][1]:+.3f})")
    print(f"\ntolerância de ativação (ator × profissional, p90): {res['tolerancia_ativacao']}")


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--titulo", nargs=2, action="append", metavar=("PASTA", "DUBLAGEM_JSON"))
    ap.add_argument("--manifesto", help="bancada de falas soltas (ver carregar_manifesto)")
    ap.add_argument("--versoes", nargs="*", default=[], help="sem nenhuma: só o teto (ator × profissional)")
    ap.add_argument("--minimo", type=float, default=1.0, help="duração mínima da fala em segundos")
    ap.add_argument("--json")
    ap.add_argument("--cache", help="JSON das medidas do medidor (padrão: juiz_emocao_<medidor>.json na pasta do 1º título, ou ao lado do manifesto)")
    ap.add_argument("--sem-ativacao", action="store_true", help="não mede ativação e dominância: usa só o que já está no cache e o Praat")
    ap.add_argument("--medidor", choices=list(MEDIDORES), default="odyssey", help="modelo de ativação e dominância (msp = audeering msp-dim, o antigo)")
    ap.add_argument("--python-medidor", default=os.path.join(RAIZ, "dados", "leitura-voz", ".venv-dim", "Scripts", "python.exe"))
    ap.add_argument("--palavras", action="store_true", help="soma a nota por palavra (ênfase na mesma palavra; juiz_palavra.py); precisa do Docker, só CPU")
    ap.add_argument("--modelo-palavras", default="Systran/faster-whisper-small", help="Whisper do volume do Speaches que acha as palavras")
    ap.add_argument("--fios", type=int, default=4, help="fios de CPU do Whisper das palavras (com a máquina ocupada, 4 são mais rápidos que 8)")
    a = ap.parse_args()
    if bool(a.titulo) == bool(a.manifesto):
        ap.error("use --titulo (dublagem inteira) ou --manifesto (bancada)")
    if a.manifesto:
        falas, cache = carregar_manifesto(a.manifesto), f"{a.manifesto[:-5]}_{a.medidor}.json"
    else:
        falas, cache = carregar_falas(a.titulo, a.minimo, a.versoes), os.path.join(a.titulo[0][0], f"juiz_emocao_{a.medidor}.json")
    M = medir_tudo(falas, a.cache or cache, a.sem_ativacao, a.python_medidor, a.medidor)
    res = julgar(falas, M, a.versoes)
    imprimir(res)
    res["medidor"] = a.medidor
    if a.palavras:
        import juiz_palavra
        base = (a.cache or cache)[:-5]
        res["palavras"] = juiz_palavra.julgar(falas, medir_palavras(falas, f"{base}_palavras.json", a.modelo_palavras, a.fios), a.versoes)
        juiz_palavra.imprimir(res["palavras"])
    if a.json:
        json.dump(res, open(a.json, "w", encoding="utf-8"), ensure_ascii=False, indent=1)


if __name__ == "__main__":
    sys.exit(main())
