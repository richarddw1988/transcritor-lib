# Estimador de acústica v1 (2026-11-30) — em uso

**Os pesos em uso não estão nesta pasta:** ficam em [`docker/dublador/acustica/modelo.pt`](../../docker/dublador/acustica)
(5.161.798 bytes, SHA-256 `5d18373c7c60c62340f73d7c77b56e816a01fdffe74122937b55493528ce5b68`), copiados para dentro da
imagem do dublador (`POST /acustica`: acha quem fala por telefone ou computador). Aqui ficam as métricas e o log do treino.

**Receita:** treino autossupervisionado do zero (`treinar.py --dados ... --saida ...`), só com exemplos sintéticos: vozes
secas e falas da dublagem profissional passadas por um canal sorteado (`canal.py`); 30.000 passos, lote 64, 46,8 min,
pico de 1.675 MiB de VRAM; 8,4 ms por fala de 4 s na CPU.

**Resultado:** no retido sintético, bandas com erro mediano de 1,5 a 2,8 dB, corte baixo detectado em 88% e alto em 97%;
no Malcolm S01E01 (mistura original), as 5 falas da videochamada marcadas e 1 de 110 dos outros. Só a detecção de
aparelho foi adotada (bandas e sala não acompanham as cenas reais).

`avaliacao-voz-separada/`: rodada de 1 passo que partiu da v1 só para medir o retido também na **voz separada pelo
Demucs** (`metricas_teste.json`, campo `separado`). Os pesos dela (`modelo.pt`) são a v1 depois de 1 passo de treino,
por isso o SHA-256 é outro; não são usados. A medida mostrou o problema que levou à v2: na voz separada o erro das
bandas sobe (60–150 Hz: 3,2 → 4,5 dB), a detecção do corte alto cai de 98% para 72% e a cauda da sala erra 10 dB
(o Demucs tira a reverberação junto com o fundo).

`metricas_teste_300_passos.json`: teste rápido de 300 passos antes do treino completo (medida de tempo e memória).

Arquitetura de todas as versões: `scripts/treino/acustica/modelo.py` (CNN + GRU em log-mel de 80 bandas a 24 kHz, 1,25 M parâmetros, 9 saídas: ganho em 5 bandas, corte baixo e alto, RT60 e nível da cauda). Código e passo a passo: [scripts/treino/acustica](../../scripts/treino/acustica/README.md); resultados: [docs/treino.md](../../docs/treino.md), seção 5, e docs/modelos.md, "Estimador de acústica".

| Arquivo | Bytes | SHA-256 | O que é |
|---|---|---|---|
| `metricas.json` | 6376 | `b0fe88e59aba8017b1ce3098fab7565f17c9fdccd3e66a98395917f6f839899b` | métricas do treino completo (retido sintético) |
| `metricas_teste_300_passos.json` | 830 | `56c897359859e3d6e46df0a89a0543462bf4a657efdafbcac65b2c3a8a807869` | teste rápido de 300 passos |
| `treino.log` | 5783 | `791bc7ecf8e0383d94e33ec248ff672632bd862332210af1605c87a0b0accd83` | log do treino |
| `avaliacao-voz-separada/metricas_teste.json` | 1467 | `2eb224829577f8891b9a4196030bee35e0b27f4abcd574120f3e7a370d14be00` | retido sintético e na voz separada |
| `avaliacao-voz-separada/modelo.pt` | 5161798 | `5bae97508a7568952e7331b5b58741cc99a9e44cb404f5b1d0190178fd778232` | v1 + 1 passo (só para a medida; não usado) |
