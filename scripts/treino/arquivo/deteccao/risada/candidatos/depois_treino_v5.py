"""Espera o contêiner risada-v5-treino terminar e roda a avaliação do v5 (rodar_v5.log) e a medida nos candidatos da lib
(candidatos/v5.log). Processo nativo."""
import subprocess, time
subprocess.run(["docker", "wait", "risada-v5-treino"])
D = ["-e", "NEGATIVOS_DUROS=1", "-e", "MARGEM=1", "-v", "F:/Projeto/detector-risada/voz:/d2/audio:ro",
     "-v", "F:/Projeto/detector-risada/sdh:/d2/sdh:ro", "-v", "F:/Projeto/detector-risada/transcricoes:/d2/transcricoes:ro",
     "-v", "F:/Projeto/detector-risada/v5:/saida", "-v", "F:/Projeto/transcritor-lib/scripts/treino/risada:/s:ro"]
with open(r"F:\Projeto\detector-risada\rodar_v5.log", "a", encoding="utf-8") as log:
    log.write(f"== treinar (refeito, risada-v5-treino) terminou {time.strftime('%H:%M')}\n")
    log.write(subprocess.run(["docker", "logs", "risada-v5-treino"], capture_output=True, text=True, encoding="utf-8", errors="replace").stdout)
    log.write(f"== avaliar /d2 /saida {time.strftime('%H:%M')}\n"); log.flush()
    subprocess.run(["docker", "run", "--rm", *D, "--entrypoint", "python", "transcritor/avaliador:utmos22", "/s/risada.py", "avaliar", "/d2", "/saida"],
                   stdout=log, stderr=subprocess.STDOUT)
    log.write(f"== fim {time.strftime('%H:%M')}\n")
with open(r"F:\Projeto\detector-risada\candidatos\v5.log", "a", encoding="utf-8") as log:
    for t in ("malcolm_e01", "sorveteiro", "himym_s02e01", "himym_s07e01"):
        log.write(f"== {t} {time.strftime('%H:%M')}\n"); log.flush()
        subprocess.run(["docker", "run", "--rm", "-v", "F:/Projeto/detector-risada:/det", "-v", "F:/Projeto/referencias/malcolm_e01_10min/original:/ref",
                        "-v", "F:/Projeto/dublagem-versoes/v31:/v31", "-v", "F:/Projeto/transcritor-lib/scripts/treino/risada:/s",
                        "--entrypoint", "python", "transcritor/avaliador:utmos22", "/det/candidatos/cand.py", t, "v4", "v5"],
                       stdout=log, stderr=subprocess.STDOUT)
    log.write(f"== fim {time.strftime('%H:%M')}\n")
