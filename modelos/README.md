# Modelos treinados aqui

Pesos, métricas e logs dos modelos que a transcritor-lib treinou na própria máquina, adotados ou não: não se baixam de
lugar nenhum. Cada pasta tem README com data, receita, resultado e SHA-256; `SHA256SUMS.txt` confere tudo
(`sha256sum -c SHA256SUMS.txt` no Git Bash, dentro desta pasta). Cópia fora do Git: `F:\Projeto\transcritor-lib\dados\modelos\backup`.

| Pasta | O que é | Situação |
|---|---|---|
| [emocao-v22](emocao-v22/README.md) | adaptador de voz v22 do OmniVoice pt-BR com a curva e o nível da fala do ator (LoRA, 41 MB) | **em uso** desde 2026-12-15 (`OpcoesDublagem.CurvaAtor` e `NivelAtor`); o `scripts/preparar-ambiente.ps1` copia para o volume do dublador |
| [emocao-v17](emocao-v17/README.md) | adaptador de voz v17 do OmniVoice pt-BR com a curva do ator em inglês (LoRA, 41 MB; 16 títulos) | substituído pelo v22 em 2026-12-15 (guardado; para voltar, ver docs/modelos.md) |
| [emocao-v7](emocao-v7/README.md) | adaptador de emoção v7 do OmniVoice pt-BR (LoRA, 40 MB; 50 títulos dublados) | substituído pelo v17 em 2026-12-10 (guardado; para voltar, ver docs/modelos.md) |
| [emocao-v4](emocao-v4/README.md) | adaptador de emoção v4 do OmniVoice pt-BR (LoRA, 40 MB) | substituído pelo v7 em 2026-12-02 (guardado) |
| [acustica-v1](acustica-v1/README.md) | estimador de acústica v1: métricas, log e a medida na voz separada (os pesos em uso ficam em `docker/dublador/acustica`, dentro da imagem do dublador) | **em uso** (detecção de aparelho) |
| [acustica-v2](acustica-v2/README.md) | estimador v2 (voz separada + concordância inglês × profissional), 4,9 MB | não adotado: achatou as bandas |
| [acustica-v3-sala](acustica-v3-sala/README.md) | estimador v3 para sala e aparelho na mistura, 4,9 MB | não adotado: 7 de 110 falsos alarmes |
| [acustica-v3-bandas](acustica-v3-bandas/README.md) | estimador v3 com contraste nas bandas, 4,9 MB | não adotado: perdeu a calibração |

Os adaptadores de emoção v1–v3 e o LoRA do Whisper foram apagados antes desta pasta existir (refazem-se pelos scripts).
Tudo o que foi treinado no projeto, com dados, conjuntos de teste, resultados e como refazer: [docs/treino.md](../docs/treino.md).
