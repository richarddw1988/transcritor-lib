# Estimador de acústica (Fase 1)

CNN pequena que estima, de 1 a 4 s de voz separada (24 kHz), os parâmetros do **canal**, e não de quem fala:
- ganho nas bandas 60–150, 150–300, 1–3k, 3–6k e 6–10k Hz (relativo a 300–1000 Hz);
- corte baixo e alto do aparelho (telefone, computador);
- RT60 e nível da cauda da sala.

Integrado desde 2026-11-30 só para a detecção de aparelho: a v1 vai na imagem do dublador (`docker/dublador/acustica`, `POST /acustica`). Índice de todos os treinos: [modelos/README.md](../../../modelos/README.md).

| Arquivo | O que faz |
|---|---|
| `dados.py` | recortes de voz para o treino: vozes secas do cache do OmniVoice + falas da dublagem profissional (canal central) de Malcolm E02–E04, Mortal Kombat 2, Quando o Céu se Engana e Sorveteiro; Truque de Mestre 3 e 10% do cache como teste sintético retido. Fora de tudo: Malcolm E01 (validação), Welcome to Derry e Superman (teste final) |
| `canal.py` | sorteia o canal (equalização, telefone/alto-falante, sala com reflexões, codec, ruído) e devolve os parâmetros |
| `modelo.py` | o estimador (log-mel 80 → convoluções → GRU → 9 saídas) |
| `treinar.py` | treino autossupervisionado; mede o erro no retido, o tamanho, o pico de VRAM e o tempo em CPU |
| `preparar_voz24.py` | voz separada a 24 kHz de uma faixa (mistura menos o fundo do separador) |
| `validar.py` | concordância original × dublagem profissional na mesma fala (DUAL), contra a medida direta; casos do Hal e da videochamada |

Treino (no contêiner do avaliador, que já tem torch, torchaudio e scipy; nada a baixar):

```
python scripts/treino/acustica/dados.py --saida F:\Projeto\acustica-dados --cache %TEMP%\transcritor-dublagem-cache --treino-emocao dados\treino-emocao
docker run --rm --gpus all -v F:\Projeto\acustica-dados:/dados:ro -v <saida>:/saida -v <repo>\scripts\treino\acustica:/codigo:ro -w /codigo --entrypoint python transcritor/avaliador:utmos22 treinar.py --dados /dados --saida /saida
```

Pesos treinados (v1, 2026-11-30): `docker/dublador/acustica/modelo.pt` (4,9 MB, no Git; original em `F:\Projeto\acustica-modelo\v1`, com `metricas.json`); números em docs/modelos.md, "Estimador de acústica (Fase 1)". A validação gera `validacao_estimador_v1.json` (Malcolm E01) e `teste_estimador_v1.json` (Derry, Superman) nas pastas de medida de `F:\Projeto\referencias`.

v2 (`preparar_v2.py` com o separador ligado, depois `treinar.py --inicial v1/modelo.pt --sep 0.5 --pares 0.5 --passos 15000 --lr 5e-4`):
exemplos sintéticos misturados a fundo real e separados pelo Demucs, e pares inglês × profissional dos títulos de treino.
Pesos em `F:\Projeto\acustica-modelo\v2` (fora do Git; cópia em `F:\Projeto\backup-modelos\acustica`). Resultado e limites em docs/modelos.md: a perda de pares a 0,5 achatou as bandas,
e a sala não se mede na voz separada.

v3 (`fundos_v3.py` para os fundos e a mistura 24 kHz; `treinar.py --inicial v1/modelo.pt --mistura 0.9` para sala e aparelho, `--contraste 0.1` para as bandas;
`validar_v3.py` e `falsos_cortes.py`): pesos em `F:\Projeto\acustica-modelo\v3_sala` e `v3_bandas`. Resultado em docs/modelos.md: só a detecção de aparelho
(v1 na mistura) passa nos critérios.
