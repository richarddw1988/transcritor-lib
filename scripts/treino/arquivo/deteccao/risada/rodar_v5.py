"""Detector de risada v5: espera a separação (preparar_v5.py) terminar e roda preparar, treinar e avaliar como no v4
(negativos duros, margem 1 s), agora com todos os episódios de HIMYM com legenda em texto. Processo nativo (não morre
com a sessão do Claude); log em rodar_v5.log."""
import subprocess
import sys
import time

pid = sys.argv[1]
while pid in subprocess.run(["tasklist", "/FI", f"PID eq {pid}"], capture_output=True, text=True).stdout:
    time.sleep(60)
D = ["-e", "NEGATIVOS_DUROS=1", "-e", "MARGEM=1", "-v", "F:/Projeto/detector-risada/voz:/d2/audio:ro",
     "-v", "F:/Projeto/detector-risada/sdh:/d2/sdh:ro", "-v", "F:/Projeto/detector-risada/transcricoes:/d2/transcricoes:ro",
     "-v", "F:/Projeto/detector-risada/v5:/saida", "-v", "F:/Projeto/transcritor-lib/scripts/treino/risada:/s:ro"]
subprocess.run(["docker", "stop", "separador"])
with open(r"F:\Projeto\detector-risada\rodar_v5.log", "a", encoding="utf-8") as log:
    for etapa in (["preparar", "/d2", "/saida"], ["treinar", "/saida"], ["avaliar", "/d2", "/saida"]):
        log.write(f"== {' '.join(etapa)} {time.strftime('%H:%M')}\n"); log.flush()
        subprocess.run(["docker", "run", "--rm", "--gpus", "all", *D, "--entrypoint", "python", "transcritor/avaliador:utmos22",
                        "/s/risada.py", *etapa], stdout=log, stderr=subprocess.STDOUT)
    log.write(f"== fim {time.strftime('%H:%M')}\n")
