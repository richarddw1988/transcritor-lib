#!/bin/bash
roda() { MSYS_NO_PATHCONV=1 docker run --rm --gpus all --shm-size=4g -v "F:\Projeto\transcritor-lib\dados\treinos\acustica:/dados:ro" -v "F:\Projeto\transcritor-lib\dados\modelos\acustica:/m" -v "F:\Projeto\trabalho-transcritor\scripts\treino\acustica:/codigo:ro" -w /codigo --entrypoint python transcritor/avaliador:utmos22 treinar.py --dados /dados --inicial /m/v1/modelo.pt "$@"; }
roda --saida /m/v3_sala --mistura 0.9 --passos 15000 --lr 5e-4 > /f/Projeto/transcritor-lib/dados/modelos/acustica/v3_sala/treino.log 2>&1
roda --saida /m/v3_bandas --contraste 0.1 --passos 8000 --lr 2e-4 > /f/Projeto/transcritor-lib/dados/modelos/acustica/v3_bandas/treino.log 2>&1
