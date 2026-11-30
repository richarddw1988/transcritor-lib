# Estimador de acústica v3 sala (2026-11-30) — não adotado

**Receita:** parte da v1, com 90% dos exemplos na **mistura** (voz com o canal sorteado + fundo real, sem separar;
`fundos_v3.py`), para medir sala e aparelho onde a reverberação ainda existe: `treinar.py --inicial v1/modelo.pt
--mistura 0.9 --passos 15000 --lr 5e-4` (comando em `treinar_v3.sh`). 15.000 passos, 22,0 min, pico de 1.675 MiB.

**Resultado e por que não foi adotada:** marca as 5 falas da videochamada do Malcolm, mas também 7 de 110 falas dos
outros personagens (a v1: 1 de 110). O RT60 previsto não acompanha o das cenas reais (0,04–0,35 s previstos contra
0,75–0,98 s medidos no original).

Arquitetura de todas as versões: `scripts/treino/acustica/modelo.py` (CNN + GRU em log-mel de 80 bandas a 24 kHz, 1,25 M parâmetros, 9 saídas: ganho em 5 bandas, corte baixo e alto, RT60 e nível da cauda). Código e passo a passo: [scripts/treino/acustica](../../scripts/treino/acustica/README.md); resultados: [docs/treino.md](../../docs/treino.md), seção 5, e docs/modelos.md, "Estimador de acústica".

| Arquivo | Bytes | SHA-256 | O que é |
|---|---|---|---|
| `metricas.json` | 4862 | `f341658aa86dc1a18e4199fdb95c177717b5d54dd932401d9a354f37ea5d3a0a` | métricas do treino |
| `modelo.pt` | 5161798 | `cd219e1f7f1806f33a4412da9fb54a4b3b541e9b046fa811a60c1b835d5c1122` | pesos da v3 sala |
| `treinar_v3.sh` | 587 | `a8630d231eecb3f504db5a53f3bd74b49c51d1069df7e0a21ed5dc7e7a5c4fc0` | comando dos dois treinos da v3 |
| `treino.log` | 4572 | `e3046d530ffdb7bea5352849ced601a57eafb2c451724612e6db1161eb2e3935` | log do treino |
