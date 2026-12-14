# v20: sussurro real (não adotado)

Receita do treino de 2026-12-14. Números e motivo em `docs/treino.md` (v20). Os scripts rodam em `dados/treinos/omnivoice/v20`,
na ordem: `extrair`, `ecapa`, `candidatas`, `emb`, `casar`, `pares_sussurro`, `mistura`, `recortar`, `voz`; depois `cadeia.sh`
(`refs_sussurro`, `montar`, teste e treino) e `prova_sussurro` + `prova.sh` + `prova_medir`. `referencia.cs.txt` é o programa que chama
`Sussurro.DaVoz` da lib (`referencia.csproj.txt`). Pesos e áudio apagados em 2026-12-14, com o OK do usuário. Dependem de `sussurro/contagem.json`, fora do Git.
