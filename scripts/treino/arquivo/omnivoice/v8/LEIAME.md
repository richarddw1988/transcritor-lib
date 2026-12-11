# omnivoice/v8

- **Antes era:** `treino/emocao-v8`
- **Data:** 2026-12-03
- **O que testou:** +resíduo ≤ −10 dB, risadas do áudio original, filmes de sussurro/medo
- **Resultado:** `falas/` daqui é a base de v9–v15 e do MOSS
- **Situação:** não adotado

Números e história completa: docs/treino.md (no Git). Índice de todos os treinos: dados/treinos/LEIAME.md.

**08/12/2026:** `central/` (canal central a 44,1 kHz de cada faixa PT) apagado com o OK do usuário. A lib não usa; só faz falta para refazer treino (`scripts/treino/emocao/residuo.py`). Refazer: `ffmpeg -i midias/<título>.pt.mka -af "pan=mono|c0=FC" -ar 44100 -c:a pcm_s16le central/<título>.wav` (passo 3 de `scripts/treino/emocao/README.md`); `midias/` continua aqui.
