# omnivoice/base-v1-v4

- **Antes era:** `treino/emocao`
- **Data:** 2026-11-28
- **O que testou:** falas da dublagem profissional, etiqueta de emoção por fala; recortes e etiquetas que as versões seguintes reusam
- **Resultado:** v4: cortes no fim sumiram, emoção "ainda não convence"
- **Situação:** v4 em `modelos/emocao-v4`; **recortes usados por v5–v15 e pelo MOSS**

Números e história completa: docs/treino.md (no Git). Índice de todos os treinos: dados/treinos/LEIAME.md.

**08/12/2026:** `central/` (canal central a 44,1 kHz de cada faixa PT) apagado com o OK do usuário. A lib não usa (o adaptador v7 em uso está em `modelos/emocao-v7`); só faz falta para refazer treino (`scripts/treino/emocao/residuo.py`, `scripts/treino/acustica/dados.py`). Refazer: `ffmpeg -i midias/<título>.pt.mka -af "pan=mono|c0=FC" -ar 44100 -c:a pcm_s16le central/<título>.wav` (passo 3 de `scripts/treino/emocao/README.md`); `midias/` continua aqui.
