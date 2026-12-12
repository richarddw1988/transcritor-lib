# Adaptador de emoção v4 (LoRA do OmniVoice pt-BR)

Treinado aqui em 2026-11-28 sobre `edwixx/omnivoice-brpt-v15` (a voz da dublagem), com as falas da dublagem brasileira
dos títulos DUAL, etiquetadas pela emoção do áudio (emotion2vec+ large): 1.140 pares, 350 passos, LoRA r 16 / alpha 32 nas
projeções de atenção e MLP, lr 2e-4, 10% sem condição (`lora.json` traz a receita e a contagem por título e etiqueta).
Código e passo a passo: [scripts/treino/emocao](../../scripts/treino/emocao/README.md). Números, escuta e decisão:
[docs/modelos.md](../../docs/modelos.md), "Emoção na voz, 3ª rodada".

**Substituído pelo [v7](../emocao-v7/README.md) em 2026-12-02** (guardado aqui; para voltar, aponte
`DUBLADOR_LORA` para `emocao/v4` e copie esta pasta para o volume). **Onde era usado:** serviço `dublador` (`DUBLADOR_LORA=/root/.cache/huggingface/emocao/v4` no `docker-compose.yml`;
carregado por `docker/dublador/lora.py`), só quando a dublagem roda com `--emocao` (`OpcoesDublagem.Emocao`;
experimental, desligado por padrão). O `scripts/preparar-ambiente.ps1` copia esta pasta para o volume
`transcritor-dublador-hf` (pasta `emocao/v4`) quando ela não está lá.

| Arquivo | Bytes | SHA-256 |
|---|---|---|
| `lora.safetensors` | 40411944 | `46c73215e2559db5f1420214a8867223a60be6de38b5026b9b8ea7e83e054034` |
| `lora.json` | 2291 | `91554b4b2ebb0bbed1d639d2307f57e81bf16a8354d8f3112a058777160005e4` |
