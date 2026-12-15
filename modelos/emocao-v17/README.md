# Adaptador de voz v17 (LoRA do OmniVoice pt-BR com a curva do ator)

Treinado aqui em 2026-12-09 sobre `edwixx/omnivoice-brpt-v15` (a voz da dublagem), partindo do v15, com a **curva do
ator em inglês** como entrada (como a lib manda na dublagem) e a fala da dublagem brasileira profissional como alvo:
2.572 pares de 16 títulos DUAL (voz EN separada pelo Demucs e alinhada à PT pelo atraso achado na envoltória),
etiqueta de emoção pelo texto. Curva: tom acima do normal do personagem e volume relativo à média da fala por quadro de
40 ms, e só as pausas do ator (sem o progresso quadro a quadro, que picotou o v13); 20% dos pares sem curva. 1.500 passos
(1.000 + 500 retomados; este é o passo 1.500), LoRA r 16 / alpha 32, lr 1e-4, codificador da curva de 10 entradas
(as 3 de qualidade da voz treinadas vazias). Fora do treino: O Sorveteiro e Thunderbolts (testes). `lora.json` traz a
receita e a contagem por título. Código: [scripts/treino/emocao](../../scripts/treino/emocao/README.md); números e escuta:
[docs/treino.md](../../docs/treino.md) (v17) e [docs/modelos.md](../../docs/modelos.md).

**Juiz (Thunderbolts, 15 falas × 6 sementes):** aprovadas 65/90 (v7 63/90), falas com alguma aprovada 14 (v7 13).
**Escuta do usuário (2026-12-10, mesmas 15 falas, cega, contra v7, v14 e v15):** escolhido em 6 (v7 em 1, v14 e v15 em 2,
nenhuma em 4); por eixo, atende/quase/não 11/12/33 contra 1/14/37 do v7, melhor em ritmo/pausa (5 atende) e ênfase (3);
tom e naturalidade seguem fracos, e falta a expressão da voz (choro, rouquidão). Adotado pelo usuário em 2026-12-10 no
lugar do v7, sem a escuta de uma cena inteira.

**Substituído pelo v22 em 2026-12-15** ([emocao-v22](../emocao-v22/README.md)); fica guardado para voltar (docs/modelos.md).

**Onde era usado:** serviço `dublador` (`DUBLADOR_LORA=/root/.cache/huggingface/emocao/v17` no `docker-compose.yml`;
carregado por `docker/dublador/lora.py`), nas falas clonadas com curva do ator (`OpcoesDublagem.CurvaAtor`, ligada por
padrão) ou etiqueta de emoção (`OpcoesDublagem.Emocao`). Para usar de novo, copie esta pasta para o volume
`transcritor-dublador-hf` (pasta `emocao/v17`). Como voltar: ver
[docs/modelos.md](../../docs/modelos.md).

| Arquivo | Bytes | SHA-256 |
|---|---|---|
| `lora.safetensors` | 40687080 | `567aa5b3f56cd9d98d431497572f38f238b0e2ba5d132e973d31ff28da716e58` |
| `lora.json` | 6083 | `3d22f9b0586da733fb67412928004457a308df59b2c543dac40f84315a492a5e` |
