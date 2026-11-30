# Estimador de acústica v2 (2026-11-30) — não adotado

**Receita:** parte da v1 (`treinar.py --inicial v1/modelo.pt --sep 0.5 --pares 0.5 --passos 15000 --lr 5e-4`): metade
dos exemplos sintéticos misturados a fundo real e passados pelo Demucs (`preparar_v2.py`, como a lib separa a voz), e
uma perda de concordância entre a mesma fala no inglês e na dublagem profissional dos títulos de treino (peso 0,5).
15.000 passos, 41,0 min, pico de 3.174 MiB.

**Resultado e por que não foi adotada:** a perda de concordância achatou as bandas: o modelo passou a prever quase o
mesmo canal para todos os personagens (o desvio entre personagens some), e a sala continua sem se medir na voz
separada. A v1 segue melhor.

Arquitetura de todas as versões: `scripts/treino/acustica/modelo.py` (CNN + GRU em log-mel de 80 bandas a 24 kHz, 1,25 M parâmetros, 9 saídas: ganho em 5 bandas, corte baixo e alto, RT60 e nível da cauda). Código e passo a passo: [scripts/treino/acustica](../../scripts/treino/acustica/README.md); resultados: [docs/treino.md](../../docs/treino.md), seção 5, e docs/modelos.md, "Estimador de acústica".

| Arquivo | Bytes | SHA-256 | O que é |
|---|---|---|---|
| `metricas.json` | 4229 | `b000eab46b8e3a1bcf34226a07c9f76fd29b4fd64a649469ba9d5c04175b0418` | métricas do treino |
| `modelo.pt` | 5161798 | `6ca85833f7639fc89ad05eaf1c2b47d9e9431d3f81f0e5adc361d1dfcadd8126` | pesos da v2 |
| `treino.log` | 3925 | `59594b2ae032f1e391284deda2aa3fdaa0d5fa448108c3f4c78020e7a3d81008` | log do treino |
