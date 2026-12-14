# Escuta do v17 (2026-12-10): o que o usuário ouviu no ator e falta na voz

Página `dados/testes/regua/candidatas_v17` (15 falas do Thunderbolts, melhor semente aprovada de v7, v14, v15 e v17). O arquivo
de escolhas foi apagado em 2026-12-14, a pedido do usuário; fica só este resumo.
Escolhas: v17 6, v14 2, v15 2, v7 1, nenhuma 4. Nota por eixo (atende = 2, quase = 1, % do máximo) v7 / v14 / v15 / v17:
tom 8 / 14 / 21 / 21, ênfase 12 / 11 / 21 / 32, ritmo/pausa 19 / 29 / 25 / 43, naturalidade 23 / 32 / 25 / 25.

## Notas dele por fala e se o v17 recebe isso hoje

| Fala | O que ele ouviu no ator | Entra no v17? |
|---|---|---|
| th_2334 | fala desleixada, "parece bêbado" | **não**: qualidade da voz (articulação frouxa, ar); só o tom/volume chegam |
| th_2494 | tom mais baixo; ênfase só em "all of us"; destaque no fim em "right there" ("bem ali") | tom e volume: **sim** (curva EN); a palavra destacada: **em parte** (a curva marca o pico, mas a palavra PT certa depende da tradução); "bem ali": tradução |
| th_2526 | tom um pouco para baixo (o v17 neutro); pausa rápida no início; ênfase em "job", subindo pouco | tom e pausa: **sim** (curva e pausa EN); a subida pequena na palavra: **sim**, mas fraca |
| th_1379 | "dá para melhorar" | — |
| th_5170 | alonga o nome, "chamando de longe" ("Helenaaa"), pausa pequena; conferir a tradução | alongamento: **não** (o v17 só recebe a pausa, o progresso ficou em zero desde o v15 porque picotou o v13); tradução: avaliar-dublagem |
| th_60 | tom para baixo, retraída, tímida | tom: **sim**; "retraída" (voz soprosa, baixa energia): **não** |
| th_6183 | desesperado | **não**: tensão e tremor da voz (qualidade); rótulo de emoção do texto entra, mas fraco |
| th_6060 | voz de quem quer chorar | **não**: tremor, ar, quebra (qualidade) |
| th_47 | embriagada/tonta, pequena pausa antes de "with me..." | pausa: **sim**; voz tonta: **não** |
| th_5083 | voz rouca, com sentimento | **não**: rouquidão = HNR baixo (qualidade) |
| th_2810 | fala corrida no meio | velocidade por trecho: **em parte** (só pausa; o ritmo dentro da frase não) |
| th_1287 | "acho que está bom" (v14/v15) | — |
| th_2496 | ênfase em "God"; "identificar a expressão da voz" | ênfase: **em parte**; expressão: **não** |
| th_6023 | sem opções: o juiz reprovou as 24 vozes (atropelada a 8,2–8,6 sílabas/s e fim abrupto) | tradução longa demais para a janela do ator (16+ sílabas em ~1,9 s); a página agora pula trecho sem nenhuma aprovada |

## Por que a "expressão da voz" não chega

O codificador da curva (v14 em diante) tem 10 entradas e três delas são a qualidade da voz (`incl` esforço, `hnr`
ar/rouquidão, `trem` tremor; `scripts/treino/emocao/qualidade.py`), mas: no treino do v14/v15 vinham da própria fala
PT e na dublagem a lib **não manda** essas colunas (`CurvaAtuacao` só tem tom, volume, progresso e pausa); no v17 foram
treinadas vazias. Ou seja, choro, rouquidão, desespero e voz tonta não têm caminho do ator até o modelo hoje.
