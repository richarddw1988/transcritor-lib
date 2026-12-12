---
name: pagina-escuta-cega
description: Montar uma página local de escuta cega (A/B/C sorteado, original fixo, chave escondida no fim, escolhas salvas num JSON) para o usuário comparar versões da dublagem, risadas, adaptadores de emoção ou vozes da transcritor-lib. Use sempre que for mandar algo para o usuário ouvir e decidir entre versões ("qual soa melhor", "ouvir a v37 contra a v36", "comparar o adaptador novo"), ou quando ele pedir para marcar/rotular falas de ouvido. Antes de montar: vozes geradas passam pelo juiz da skill transferir-prosodia (gerar_com_juiz.py grava o juiz.json que o montar_pagina.py exige; sem ele a página é recusada).
---

# Página de escuta cega

Fale em português do Brasil. O usuário decide de ouvido; a página tira o viés de saber qual é a versão nova.

## Quando

- Comparar versões da dublagem nos mesmos tempos (v36 × v37), adaptadores de emoção (risadas v7 × v8 × v9), vozes.
- Para **rotular** falas (gênero, idade, emoção) em vez de comparar, use o modelo de
  `scripts/treino/genero/modelo.html` + `montar.py` (saída em `dados/testes/marcar-genero`) (botões por rótulo, atalhos 1–5, grava a cada clique).
  Genérico: `scripts/marcar.py` (um rótulo por fala, áudio). Para intenção/emoção/voz no método do usuário:
  `scripts/marcar_camadas.py` (vídeo da cena ±15 s com o áudio original, conversa, intenção principal/secundária e
  confiança em 4 níveis, emoções 0–5 e expressão vocal por trecho; a análise do modelo só aparece depois de concluir;
  confiança baixa/insuficiente ou "não sei" fica pendente e fora do treino).

## Como

0. **Juiz antes** (obrigatório desde 2026-12-07): toda voz gerada para a página passa pela barreira do juiz da skill
   `transferir-prosodia` (`scripts/juiz.py`; gere e julgue com `scripts/gerar_com_juiz.py`, que grava o `juiz.json`) e o
   roteiro aponta o relatório em `"juiz"`; o script se recusa a montar
   se faltar o relatório ou se alguma versão tiver problema (a versão atual da lib pode entrar com `"atual": true`).
   A v39 foi para a escuta com frases da amostra de referência faladas, fim cortado e voz de mulher num homem: o
   usuário achou de ouvido o que o juiz pega.
   Só se o usuário pedir para ouvir mesmo reprovada (2026-12-12, Derry v3): `montar_pagina.py roteiro.json
   --aceitar-reprovada`; o veredito continua no `juiz.json` e cada trecho reprovado mostra o motivo, sem a letra. Escreva
   `"motivos"` no `juiz.json` sem citar o texto da fala: o texto muda entre as versões e entregaria a letra.
   **Voz crua do dublador não vai para a página:** passe as pastas por `scripts/mixar_como_lib.py <roteiro> <saída>`
   (ganho pela intensidade do ator + sala, como a lib mixa) e aponte o roteiro para a saída. Crua, a voz sai seca e
   3–6 dB acima do ator, e o usuário ouve "som aberto, voz de microfone" (página v42 × cega_mix, 2026-12-07).

1. Escreva um `roteiro.json` (formato no começo de `scripts/montar_pagina.py`): título, pasta de saída **dentro de
   `dados\testes\<assunto>\`**, semente, a pergunta que o usuário deve responder, as fixas (o original em inglês, faixa 2
   no Malcolm E01; e, se ajudar, "só a voz do original") e as versões (dublagens: faixa 1 = dublada).
2. `python .claude/skills/pagina-escuta-cega/scripts/montar_pagina.py roteiro.json` — recorta com ffmpeg, sorteia as
   letras por trecho e grava `index.html`, `audio/` e `chave.json` (a chave também fica no fim da página, fechada).
3. Confira antes de mandar: abra num servidor local (`python -m http.server 8791 --bind 127.0.0.1` na pasta), toque um
   áudio de cada trecho e clique numa escolha (deve aparecer marcada). Pare o servidor depois.
4. Mande ao usuário o caminho do `index.html`, os tempos e **o que ouvir** em cada trecho, sem dizer qual letra é qual.
   Ele abre com duplo clique; "Salvar em arquivo…" grava as escolhas a cada clique (sugira a própria pasta da página);
   "Baixar JSON" vai para Downloads.
5. Ao receber o JSON: copie para a pasta da página (`escolhas.json`), conte as escolhas por versão (o campo `versao` já
   vem decodificado) e registre o resultado onde a régua pede (`docs/modelos.md`, `docs/treino.md` ou as lições da
   skill `avaliar-dublagem`).

**Modo pares** (muitas comparações rápidas, ex.: treinar um juiz pareado): `scripts/montar_pares.py pares.json`
(formato no começo do script). Uma tela por par: ator original fixo, A e B da mesma fala (cada voz com o relatório do
juiz aprovando aquela semente), botões A / B / Igual, motivo opcional (tom, ênfase, ritmo/pausa, naturalidade,
defeito), atalhos (1/2/3 tocam, A/B/I escolhem e passam, Q–T motivo, setas). As duas vozes saem no nível do ator, com
a sala da lib (`mixar_como_lib.mixar`). Ponha ~10% de pares repetidos com A/B trocados (`"repete"`) para medir a
consistência dele: o juiz treinado não tem como passar dela.
Toda página precisa deixar **desmarcar e voltar** (lição de 2026-12-09: a 1ª versão da de pares não tinha e ele pediu
no meio da marcação): clicar de novo na escolha desmarca, botão "Desmarcar este par", setas para navegar sem escolher,
"faltam N" e "Abrir escolhas.json…" para recuperar as marcas se o navegador perder o armazenamento. Ao corrigir uma
página já em uso, edite o `index.html` gerado no lugar (as marcas ficam no localStorage, pela mesma chave do título);
não regere a página, que sorteia de novo.
**Como o usuário marca (2026-12-09, página de pares):** deixou sem letra os pares em que **nenhuma** das duas atendia
(30 de 54) e marcou ali o que falta; nos com letra, marcou nos motivos o que a escolhida **acertou**. A próxima página
precisa de um botão explícito "Nenhuma atende" e de dois campos separados, "o que acertou" e "o que falta", para não
depender dessa leitura. `dados/testes/regua/analisar_pares.py` lê o formato antigo desse jeito.
Feito no mesmo dia: `montar_pagina.py` tem "Nenhuma atende" e clique de novo desmarca; `montar_pares.py` passou ao
formato 2 (escolha A / B / Igual / Nenhuma atende, nota por eixo de cada voz — atende / quase / não atende —, defeito,
momentos do problema com a tecla M, comentário). Pedido do usuário: "precisa ter umas opções melhores". Também ponha
mais candidatas por fala (a melhor semente de cada versão pela barreira) para aumentar a chance de haver uma que atende.
**Página grande (2026-12-10):** `dados/testes/regua/preparar_pagina_grande.py` (93 falas do Thunderbolts, melhor
semente aprovada de v17/v18/v19, 2 pares por fala, 150 + 10 repetidos) com `"eixos"` no pares.json (novo eixo
"expressão da voz"). O relatório do juiz precisa estar sem o invólucro `"versoes"` (o script grava `juiz_pagina.<v>.json`).
Tempo estimado (não medido com ele): ~30 s por par (ator 2,9 s + duas vozes ~2,5 s, ouvidas duas vezes, e as notas) ≈ 80 min.

## Cuidados

- Trechos de 6–12 s, começando um pouco antes da fala (o ouvido precisa do contexto); o mesmo recorte para todas as versões.
- Nunca use `dados/gravacoes` (voz do usuário).
- Mesmo volume entre versões: se uma versão for mais alta, a escolha vira "a mais alta". Se precisar, normalize
  (ex.: `loudnorm`) e diga isso na página.
- A página não manda nada para fora: nada de servidor externo nem CDN.
