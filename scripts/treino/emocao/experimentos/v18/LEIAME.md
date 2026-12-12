# v18 — experimento (2026-12-10)

Parte do v17 (lora_r/passo-500, o padrão da lib) e acrescenta ao codificador da curva:
- **qualidade da voz do ator EN** (esforço/incl, ar/HNR, tremor; `qualidade_en.py`, relativa ao normal do personagem);
- **vogal esticada do ator** no canal do progresso (`alonga_en.py`, `curvas.alongamentos`: voz com tom e timbre parados
  por 280 ms+; 17% das falas EN têm uma). Pedido do usuário: "Helenaaa" (th_5170).

**É experimento:** na análise par verdadeiro × trocado (`dados/testes/regua/automatico/par_trocado.py`, 9.220 pares DUAL)
as três medidas de qualidade ficaram no acaso (AUC 0,49–0,54): a dublagem profissional não segue a qualidade da voz do
ator. O v18 pode não ter o que aprender aí. Decisão pelo juiz (barreira), pela semelhança com a curva de tom da
dublagem profissional e, se aprovado na prova, pelo juiz v1 (`dados/treinos/juiz/v1`). Padrão continua v17.

Arquivos: `qualidade/` e `alonga/` (entradas), `cadeia_v18.sh` (treino 1500 passos + juiz em 500/1000/1500),
`cadeia.log`, `treinar.log`, `lora/passo-*`.
