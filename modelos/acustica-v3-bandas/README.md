# Estimador de acústica v3 bandas (2026-11-30) — não adotado

**Receita:** parte da v1, com uma perda de contraste (InfoNCE, peso 0,1) para separar o canal de cada personagem:
`treinar.py --inicial v1/modelo.pt --contraste 0.1 --passos 8000 --lr 2e-4` (comando em `treinar_v3.sh`). 8.000 passos,
23,1 min, pico de 3.174 MiB.

**Resultado e por que não foi adotada:** o contraste destruiu a calibração das bandas (até 15,7 dB de erro em 60–150 Hz);
os números deixam de ser dB do canal.

Arquitetura de todas as versões: `scripts/treino/acustica/modelo.py` (CNN + GRU em log-mel de 80 bandas a 24 kHz, 1,25 M parâmetros, 9 saídas: ganho em 5 bandas, corte baixo e alto, RT60 e nível da cauda). Código e passo a passo: [scripts/treino/acustica](../../scripts/treino/acustica/README.md); resultados: [docs/treino.md](../../docs/treino.md), seção 5, e docs/modelos.md, "Estimador de acústica".

| Arquivo | Bytes | SHA-256 | O que é |
|---|---|---|---|
| `metricas.json` | 2922 | `76bbe26213c58feab9f81bdb715a145ee3a53566f6303cfb790861912953ae4b` | métricas do treino |
| `modelo.pt` | 5161798 | `75c0f95a4d65340635cfebae3f9b6357ed0541bb82c3ecbeffb52057665bffbe` | pesos da v3 bandas |
| `treinar_v3.sh` | 587 | `a8630d231eecb3f504db5a53f3bd74b49c51d1069df7e0a21ed5dc7e7a5c4fc0` | comando dos dois treinos da v3 |
| `treino.log` | 2757 | `8528f200133574df8dd204368ee43bc5cf7b82f502e7802cddaa7c023da26da8` | log do treino |
