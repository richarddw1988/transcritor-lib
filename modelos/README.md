# Pesos de modelos treinados aqui

Esta pasta guarda os pesos **adotados** que a lib usa e que não se baixam (cada subpasta com README, data e SHA-256):

| Pasta | O que é | Onde é usado |
|---|---|---|
| [emocao-v4](emocao-v4/README.md) | adaptador de emoção v4 do OmniVoice pt-BR (LoRA, 40 MB) | `dublar --emocao`; o `scripts/preparar-ambiente.ps1` copia para o volume do dublador |

O estimador de acústica v1 (4,9 MB) fica em `docker/dublador/acustica`, porque vai dentro da imagem do dublador.

Tudo o que foi treinado no projeto (inclusive o que não foi adotado), com dados, conjuntos de teste, resultados, onde
ficam as cópias e como refazer: [docs/treino.md](../docs/treino.md).
