"""Espera rodar_v5.py (detector v5) terminar e mede v4 e v5 nos candidatos da lib (cand.py) dos 4 títulos de teste.
Processo nativo; log em candidatos/v5.log."""
import subprocess, sys, time
pid = sys.argv[1]
while pid in subprocess.run(["tasklist", "/FI", f"PID eq {pid}"], capture_output=True, text=True).stdout:
    time.sleep(60)
with open(r"F:\Projeto\detector-risada\candidatos\v5.log", "a", encoding="utf-8") as log:
    for t in ("malcolm_e01", "sorveteiro", "himym_s02e01", "himym_s07e01"):
        log.write(f"== {t} {time.strftime('%H:%M')}\n"); log.flush()
        subprocess.run(["docker", "run", "--rm", "-v", "F:/Projeto/detector-risada:/det", "-v", "F:/Projeto/referencias/malcolm_e01_10min/original:/ref",
                        "-v", "F:/Projeto/dublagem-versoes/v31:/v31", "-v", "F:/Projeto/transcritor-lib/scripts/treino/risada:/s",
                        "--entrypoint", "python", "transcritor/avaliador:utmos22", "/det/candidatos/cand.py", t, "v4", "v5"],
                       stdout=log, stderr=subprocess.STDOUT)
    log.write(f"== fim {time.strftime('%H:%M')}\n")
