# Adaptador de emoção v7 (LoRA do OmniVoice pt-BR)

Treinado aqui em 2026-12-02 sobre `edwixx/omnivoice-brpt-v15` (a voz da dublagem), do modelo base, com as falas da
dublagem brasileira de 50 títulos DUAL (os 9 do v5 e 41 novos: Se Beber, Não Case! 1–3, How I Met Your Mother T8
dublada, Spider-Noir T1, Quarteto Fantástico, Capitão América, Origem T4 E02/E04, Quase Irmãos), etiquetadas pela
emoção do áudio (emotion2vec+ large); fora do treino: O Sorveteiro e Thunderbolts (testes) e Malcolm E01 (mídia de
escuta). Sem risadas e suspiros marcados pela legenda SDH (decisão do usuário). 4.066 pares, 2.400 passos (passo 2.400),
LoRA r 16 / alpha 32 nas projeções de atenção e MLP, lr 2e-4, 10% sem condição, até 2.000 pares por instrução e neutras
até 2× as com emoção (`lora.json` traz a receita e a contagem por título e etiqueta). Código e passo a passo:
[scripts/treino/emocao](../../scripts/treino/emocao/README.md). Números, escuta e decisão: [docs/treino.md](../../docs/treino.md),
seção 4, e [docs/modelos.md](../../docs/modelos.md).

**Bancada (60 falas, fora do treino), v5 → v7:** fim das perguntas −1,4 → −1,2 st, das afirmações −2,2 → −2,7 st, risada
com voz 0,57 → 0,70, ECAPA nas falas com emoção 0,680 → 0,657, sussurro sem efeito (0,86 → 0,92), fim da fala −39 → −45 dB.
**Escuta:** escuta do usuário (2026-12-02, Malcolm E01): a entonação da Lois melhorou; a risada de 1:39 ficou boa; a de 1:22 ainda não (curta e com voz cheia: 69% com tom contra 26% no original); 2:37 não é sussurro: a fala original é baixa por ser de longe, e a etiqueta, o personagem e a montagem dos gritos de "Towel!" erram (não a tradução). Adotado pelo usuário em 2026-12-02 no lugar do v4.

**Onde é usado:** serviço `dublador` (`DUBLADOR_LORA=/root/.cache/huggingface/emocao/v7` no `docker-compose.yml`;
carregado por `docker/dublador/lora.py`), nas falas com etiqueta de emoção (`OpcoesDublagem.Emocao`,
ligado por padrão desde 2026-12-02; `dublar --sem-emocao` desliga). O `scripts/preparar-ambiente.ps1` copia esta pasta para o volume `transcritor-dublador-hf`
(pasta `emocao/v7`) quando ela não está lá.

| Arquivo | Bytes | SHA-256 |
|---|---|---|
| `lora.safetensors` | 40411944 | `b4ade85c896d59445f84cbb8b76f3750753459a0444995c212dcd8c9141170b3` |
| `lora.json` | 9113 | `795d0e6444537445b398deaf565e39ae02266e029904ca2f8f56b9cba1afdbe3` |
