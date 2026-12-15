# Adaptador de voz v22 (LoRA do OmniVoice pt-BR com a curva e o nível da fala do ator)

Treinado aqui em 2026-12-15 sobre `edwixx/omnivoice-brpt-v15` (a voz da dublagem), partindo do v15 (passo 1.500): 1.500 passos,
115,5 min, 3.028 pares, LoRA r 16 / alpha 32. Entradas: a curva do ator (tom, volume por quadro de 40 ms e pausas), como no v17, e o
**nível da fala inteira** em relação ao normal do personagem. O alvo é a fala da dublagem brasileira profissional **com o volume
que ela tem em relação ao personagem** (`alvos_volume.py`); antes todo alvo tinha o mesmo volume e a voz não aprendia a ser calma ou forte.
No treino o nível é o da própria dublagem; na lib, o do ator × 0,69, até ±9 dB (`CurvaAtor.Niveis`). `lora.json` traz a receita e a
contagem por título. Código: [scripts/treino/emocao](../../scripts/treino/emocao/README.md); números:
[docs/treino.md](../../docs/treino.md) (v22) e [docs/modelos.md](../../docs/modelos.md).

**Contra o v17, pela lib inteira (Derry + Superman, 10 min cada, 203 falas):** nota de emoção contra a dublagem profissional 0,23 → 0,33
(IC 90% da diferença 0,036 a 0,162; o ator original faz 0,67); furos 31 → 29; atraso médio igual; falas com problema grave 46 → 48.
Piora: falas com timbre diferente do personagem 1 → 4. Fim seco no som final igual (3,1% → 2,7% das falas). Os dois títulos estavam no treino dos dois adaptadores; no
Thunderbolts, fora do treino, o ganho na bancada foi menor (0,47 → 0,51, dentro da margem). Adotado pelo usuário em 2026-12-15 pelos
números, sem escuta.

**Onde é usado:** serviço `dublador` (`DUBLADOR_LORA=/root/.cache/huggingface/emocao/v22` no `docker-compose.yml`; carregado por
`docker/dublador/lora.py`), nas falas clonadas com curva do ator (`OpcoesDublagem.CurvaAtor` e `NivelAtor`, ligadas por padrão) ou
etiqueta de emoção (`OpcoesDublagem.Emocao`). O `scripts/preparar-ambiente.ps1` copia esta pasta para o volume
`transcritor-dublador-hf` (pasta `emocao/v22`) quando ela não está lá. Para voltar ao v17: ver [docs/modelos.md](../../docs/modelos.md).

| Arquivo | Bytes | SHA-256 |
|---|---|---|
| `lora.safetensors` | 40701160 | `ba3fa10ac5e5992d390efc5451a59d9e545bd7542b59b0aa991df5d64ec7428c` |
| `lora.json` | 5370 | `6884b36c6fc2a66f302cd1e53bb547f2c596c79ac4fd5f9fa8d584983812d26b` |
