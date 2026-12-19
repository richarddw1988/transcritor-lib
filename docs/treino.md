# Treino das IAs: tudo o que foi treinado no projeto

Última atualização: 2026-12-15. Este é o índice de **todo treino de modelo** feito na transcritor-lib: o que foi treinado,
com que dados, o que ficou de fora para medir, quanto custou, onde estão os pesos e as cópias, o que foi adotado e como
refazer. Os números detalhados continuam em [modelos.md](modelos.md) e o passo a passo em cada `scripts/treino/*/README.md`;
aqui fica o mapa. **Mantenha em dia:** todo treino novo (mesmo o que não for adotado) entra aqui no mesmo commit.

## 1. Resumo

| IA treinada | Base | Para quê | Situação | Pesos no Git | Tamanho | Passo a passo |
|---|---|---|---|---|---|---|
| Estimador de acústica **v1** | nenhuma (treinado do zero) | achar o personagem que fala por aparelho (telefone, computador) | **em uso** na dublagem (`/acustica` do dublador) | `docker/dublador/acustica/modelo.pt` | 4,9 MB | [scripts/treino/acustica](../scripts/treino/acustica/README.md) |
| Estimador de acústica v2, v3 sala, v3 bandas | v1 | bandas, sala e aparelho com voz separada / mistura | **não adotados** (ver 5) | `modelos/acustica-v2/`, `acustica-v3-sala/`, `acustica-v3-bandas/` | 4,9 MB cada | idem |
| Adaptador de emoção v4 (LoRA) | `edwixx/omnivoice-brpt-v15` | seguir etiqueta de emoção na voz da dublagem | substituído pelo v7 em 2026-12-02 (guardado) | `modelos/emocao-v4/` | 40 MB | [scripts/treino/emocao](../scripts/treino/emocao/README.md), skill `treinar-voz-emocao` |
| Adaptador de emoção **v7** (LoRA, 2026-12-02) | idem | expressão e entonação fala a fala (sem risada SDH) | **em uso**, ligado por padrão (`dublar --sem-emocao` desliga) | `modelos/emocao-v7/` | 40 MB | idem, `residuo.py` |
| Adaptador de emoção v1, v2, v3 | idem | idem | **apagados** (trocados pelo seguinte) | não | 40 MB cada | idem |
| Adaptador de emoção **v5** (LoRA, 2026-12-01) | idem | expressão fala a fala: entonação, emoção, risada e suspiro (`[laughter]`, `[sigh]`) | **em escuta**, não adotado | não (cópia de segurança) | 40 MB | idem, `preparar_sons.py` |
| Adaptador de emoção v6 (LoRA, 2026-12-01) | v5 | reforço das perguntas que sobem e dos sussurros | **não adotado** | não (cópia de segurança) | 40 MB | idem, `reforcos.py` |
| Adaptador de emoção v8–v16 (LoRA, 2026-12-03 a 2026-12-09) | idem (v12–v16 com o codificador da curva do ator, `curva.py`) | resíduo e risadas (v8), risada do ator (v9), grito (v10), curva do ator em marcas (v11) e contínua (v12), ritmo (v13), qualidade de voz (v14), pausa (v15), volume na palavra (v16) | **não adotados** (escuta escolheu o v14 em 4:18a/b; v16 satura nas falas do ator); seção 4 | não | 40 MB + codificador | idem; índice em `dados/treinos/LEIAME.md` |
| Adaptador de emoção v17 (LoRA, 2026-12-09) | idem, codificador da curva do v15 | curva do **ator em inglês** como entrada (como a lib manda), alvo a fala PT profissional; 2572 pares de 16 títulos | **substituído pelo v22** em 2026-12-15; era o padrão desde 2026-12-10 (escolhido em 6 de 15 falas na escuta, contra 1 do v7; melhor em ritmo/pausa e ênfase; o usuário trocou o padrão sem ouvir uma cena inteira) | guardado (`modelos/emocao-v17`; volume `emocao/v17`; treino em `dados/treinos/omnivoice/v17/lora_r/passo-500` = passo 1500) | 39 MB | v17 abaixo |
| Adaptador de emoção v22 (LoRA, 2026-12-15) | v15 | alvo com o volume da fala em relação ao personagem e o nível da fala do ator como entrada; 3.028 pares | **em uso** desde 2026-12-15 (nota de emoção 0,23 → 0,33 pela lib; trocado pelos números, sem escuta) | sim (`modelos/emocao-v22`; volume `emocao/v22`; treino em `dados/treinos/omnivoice/v22`) | 41 MB | v22 abaixo |
| Adaptador de emoção v23 (LoRA, 2026-12-19) | v22 | referência com o nível oposto ao do alvo (`treinar.py --ref-contraste`) e calmas repetidas, para a voz não copiar a energia da amostra; 3.414 pares | **não adotado** (nota de emoção +0,047, IC 90% −0,022 a +0,118; calmas não desceram; timbre −0,023) | não (apagado; scripts em `dados/treinos/omnivoice/v23`) | 41 MB | v23 abaixo |
| Adaptador de emoção v24 (LoRA, 2026-12-19) | v22 | falas calmas de verdade (ativação msp-dim até 0,45, medida nas 9.796 falas) repetidas 3 vezes: de 9,5% para ~28% dos pares; 3.844 pares | **não adotado** (nota de emoção −0,008, calmas −0,02 sem margem) | não (treino em `dados/treinos/omnivoice/v24`) | 41 MB | v24 abaixo |
| Adaptador de emoção v20 (LoRA, 2026-12-14) | v17 | sussurro: 98 falas sussurradas da dublagem com referência sussurrada como a da lib | **não adotado** (juiz 40/66 contra 54/66 do v17; fim seco) | não | 40 MB | `experimentos/v20` |
| Detector de risada v1–v5 (do zero, 2026-12-01 a 12-03) | nenhuma (CNN de ~60 mil parâmetros) | achar a risada do ator para manter no fundo | **em uso**: v4 e v5 juntos, limiar 0,7 (seção 4b) | `src/Transcritor.Dublagem/Recursos/risada.bin` (roda na lib, sem serviço) | < 1 MB | [scripts/treino/risada](../scripts/treino/risada) |
| Calibração de gênero (2026-12-09) | `audeering/wav2vec2-large-robust-24-ft-age-gender` (só a regressão logística em cima do embedding) | gênero da voz como o usuário marcou (250 falas) | **em uso** (`GeneroCalibrado`, ligado por padrão desde 2026-12-09); E01 90,9% → 95,5% ([modelos.md](modelos.md), "Gênero calibrado") | `docker/dublador/genero/calibracao.json` | 32 KB | `scripts/treino/genero` (`calibrar.py`, `exportar.py`) |
| MOSS-TTS v1.5 + LoRA com a curva do ator (2026-12-08) | `OpenMOSS-Team/MOSS-TTS-Local-Transformer-v1.5` | intensidade e tom na palavra do ator | **não adotado** (ver 4c: a curva é ignorada) | não | 143 MB por ponto (com o otimizador) | [scripts/treino/moss](../scripts/treino/moss/README.md) |
| gemma3 12B + LoRA da intenção (2026-12-08) | `google/gemma-3-12b-it` (cópia unsloth) | classificar ironia/sarcasmo como o Mistral 128B, 4× mais rápido | **na lib como opção** (`gemma3-intencao`, desligado por padrão; ver 4d: passa o Mistral nas marcas, fica abaixo no MUStARD++) | não | 250 MB por ponto | [scripts/treino/gemma3](../scripts/treino/gemma3/README.md) |
| gemma3 12B + LoRA da intenção v2 (2026-12-13) | idem | o v1 com mais 4.758 falas de 5 títulos, rotuladas pelo Nemotron 3 Ultra | **teste** (`gemma3-intencao-v2` no Ollama; MUStARD++ 0,865 contra 0,786 do v1; termos da API gratuita não permitem produção; ver 4d) | não (`dados/treinos/gemma3/v2-nemotron/pontos/passo-1405`) | 250 MB por ponto | idem, também no Docker (`treino-gemma3`) |
| Whisper large-v3 + LoRA de legendas | `openai/whisper-large-v3` | errar menos na transcrição de filmes | **não adotado**; adaptador não guardado | não | — | [scripts/treino](../scripts/treino/README.md) |

Nenhum treino baixou modelo novo além da base indicada (o MOSS-TTS foi baixado com o OK do usuário, para teste). Todos rodaram na RTX 3060 de 12 GB, com a GPU livre (skill
`gpu-compartilhada`), e nenhum usou `dados/gravacoes` (voz do usuário).

## 2. Regras de todo treino

- **Treinar antes de baixar:** antes de trazer um modelo novo, ver se dá para ajustar um que já usamos (CLAUDE.md).
- **Dados:** os títulos DUAL de `dados/videos` (original em inglês + dublagem brasileira profissional). A dublagem
  profissional é a referência do que é "natural"; o original é a entrada. Mídias e recortes nunca vão para o Git.
- **Conjuntos fixos de medida** (seção 3): validação e teste nunca entram no treino do modelo que eles medem.
- **Medir antes de adotar** e registrar em [modelos.md](modelos.md): qualidade, tempo, pico de VRAM, tamanho. Número que
  não foi medido é "não medido". A decisão final de voz é pela escuta do usuário, não só pelas réguas.
- **Nada se apaga sem decisão:** pesos não adotados ficam em `modelos/` (seção 7) para comparar antes e depois.
- **VRAM:** o treino roda sozinho na GPU (Speaches, Ollama e dublador parados). Limitar a 11 GB: no Windows, passar
  disso transborda para a memória comum e fica 10× mais lento sem dar erro.
- **Sem opção nova por cenário:** quando um caso falhar (telefone, sala, toalha), o exemplo vai para os dados de treino
  ou de validação, não para uma flag nova.

## 3. Títulos e para que cada um serve

| Título (DUAL) | Emoção v4 | Emoção v5 | Acústica v1–v3 | Whisper LoRA | Medidas da dublagem |
|---|---|---|---|---|---|
| Malcolm S01E01 | fora | **validação** | **validação** | treino | mídia de teste da dublagem (10 min) |
| Malcolm S01E02–E04 | treino | treino (+ risadas e suspiros pela SDH) | treino | treino (E02–E03) / **teste** (E04) | — |
| Mortal Kombat 2 | treino | treino (+ SDH) | treino | treino (1ª metade) / **teste** (2ª) | — |
| Quando o Céu se Engana | treino | treino | treino | — | — |
| O Sorveteiro | treino | **teste** (título inteiro fora) | treino | — | — |
| Truque de Mestre 3 | treino | treino | **teste sintético retido** | — | — |
| Welcome to Derry S00E01 | **treino** (título inteiro) | treino (+ SDH) | **teste** (5:00–15:00) | — | teste "nunca visto" |
| Superman (2025) | **treino** (título inteiro) | treino | **teste** (20:00–30:00) | — | teste "nunca visto" |

**Atenção:** Derry e Superman são "nunca vistos" para o estimador de acústica e para as réguas de áudio, mas **o
adaptador de emoção v4 treinou com os dois títulos inteiros**. Medidas de emoção ou prosódia com `--emocao` nesses dois
trechos não valem como teste; para isso, use o Malcolm S01E01 ou separe um título novo antes do próximo treino de emoção.
O v5 deixou o Sorveteiro inteiro fora (declarado antes do treino, 2026-12-01) e partiu do modelo base, não do v4.
Decisão do usuário (2026-12-01): a lib não usa a legenda SDH para marcar risada; o v5 vale só para expressão e entonação, e as risadas continuam as do ator, no fundo original ("Não, só expressão e entonação").

**Conjunto fixo de teste da voz (2026-12-09).** Sorveteiro e Thunderbolts (`thunderbolts_TESTE`) ficaram fora de todo
treino de voz (`--excluir` em todas as cadeias do v7 ao v16 e no MOSS), do detector de risada, da calibração de gênero, do
Whisper e do gemma3; o Malcolm E01 também. Lista fixa de 20 falas em `dados/testes/regua/conjunto_fixo.json`: 15 dos
dois títulos (neutra, raiva ×2, grito ×2, sussurro, tristeza ×2, medo, normal→grito ×2, pausas, palavra lenta, ênfase ×2;
escolhidas pelas medidas de `conjunto_atuacao.py`) e as 5 do Malcolm (0:33, 3:46, 4:18a, 4:18b, 8:12b). As 5 do
Sorveteiro saíram no mesmo dia: a faixa em inglês dele não bate no tempo com as falas PT (o Whisper ouviu outra frase
ou nada no lugar); foram trocadas por 5 do Thunderbolts (raiva ×2, normal→grito ×2, pausas), que fica com 15
(`dados/testes/regua/preparar_conjunto.py` separa a voz EN e grava o roteiro). A entrada é a
voz do **ator em inglês** no mesmo tempo (faixa original dos DUAL), como na lib, e não a curva da profissional. Ironia
não tem medida automática: o 3:46 cobre por ora. Nenhum título novo fica de fora sem ser declarado aqui antes do treino.

**Rótulo de emoção: treino × lib (2026-12-09).** Nas 18.409 falas dos 53 títulos com os dois rótulos, o do texto
(`etiquetar.py`, gemma3, o que a lib pede) e o do áudio (emotion2vec ≥ 0,6, o que o treino desde o v2 usa) concordam em
37% (kappa 0,10, quase acaso). Das 6.507 que o texto diz com emoção, o áudio confirma a mesma em 26% e acha neutra em
29%; das 11.902 neutras pelo texto, o áudio chama 26% de alegria e 22% de raiva. 4.359 falas ficaram sem rótulo de
áudio (nenhuma classe com 0,6). O adaptador aprende uma emoção que a lib quase nunca pede do mesmo jeito.

**Fonte da emoção: ator em inglês × texto (2026-12-09, `dados/testes/fonte_emocao/`).** 789 falas de 8 títulos DUAL
(Malcolm E02–E04, Superman, Mortal Kombat 2, Truque de Mestre 3, Quando o Céu se Engana, Derry; até 60 com emoção por
algum rótulo + 40 neutras por título), a voz do ator separada da faixa EN no mesmo tempo (atraso EN×PT conferido pelo
fundo, −0,13 a +0,19 s) e o emotion2vec+ nela. Concordância (acerto, kappa): gemma no texto × emotion2vec na PT
47,7%, 0,14; emotion2vec no ator EN × na PT 42,2%, 0,14; gemma × EN 49,8%, 0,13. Onde a PT tem emoção (401), o EN
confirma a mesma em 21% (kappa 0,08) e o gemma em 13% (0,03). O áudio do ator não concorda muito mais com o alvo do
treino que o texto: o emotion2vec muda de opinião entre a voz original e a dublada da mesma fala (a dublagem brasileira
sai mais "alegre" e "com raiva": 114 e 188 de 789 contra 149 e 85 no EN). Não vale trocar a fonte da etiqueta da lib
para o áudio do ator por isso; a interpretação do ator entra melhor pela curva (tom e volume por palavra), que é o que
o juiz mede.

## 4. Adaptador de emoção (LoRA do OmniVoice pt-BR)

**Problema:** o OmniVoice só aceita na instrução gênero, idade, tom, sussurro e sotaque; a emoção vinha só da amostra
clonada, que é neutra. Escuta de 2026-11-26: "as vozes não têm expressão".

**Como funciona:** LoRA (r 16, alpha 32) nas projeções de atenção e MLP do Qwen3 dentro do OmniVoice, treinado com o
código do próprio pacote (`omnivoice.training`). Cada exemplo imita o pedido da dublagem: referência neutra de outra
fala da mesma voz (ECAPA ≥ 0,6) → fala alvo, com a etiqueta no fim da instrução (`portuguese accent, angry, shouting`).
Perda só no alvo. O serviço carrega o adaptador sem `peft` (`docker/dublador/lora.py`) e liga só nas falas com
etiqueta (`DUBLADOR_LORA_MODO=emocao`).

**Dados:** faixa PT-BR dos títulos da seção 3, transcrita pela lib, canal central separado pelo Demucs `htdemucs_ft` a
24 kHz, recortada por frase (1–15 s, confiança ≥ 0,55). Ficam em `dados/treinos/omnivoice/base-v1-v4/` do clone principal
(`F:\Projeto\transcritor-lib\dados\treinos\omnivoice\base-v1-v4`), fora do Git.

| Rodada | Data | Etiquetas | Pares / passos | Tempo / pico de VRAM | Resultado | Destino |
|---|---|---|---|---|---|---|
| v1 | 2026-11-28 | `gemma3:12b` pelo texto + volume e tom medidos | 2.305 / 214 (4 épocas, lr 1e-4) | 17,5 min / 3,27 GB | r do tom 0,63 → 0,67; escuta: "as vozes ficaram estranhas"; fim das falas seco (−18 dB) | apagado |
| v2, v3 | 2026-11-28 | emotion2vec+ large pelo áudio (até 500 por classe); v3 com 10% sem condição (CFG) | 1.000 passos, lr 2e-4 | 90 min / 3,30 GB | tom r 0,06 → 0,10; escuta: "nenhum convence" | apagados |
| **v4** | 2026-11-28 | como v3, só recortes que terminam em silêncio; + Derry e Sorveteiro | 1.140 / 350 | 53 min / 3,15 GB | fim da fala −41 dB (sem adaptador −42); erro de palavras na bancada 6,5% → 4,8%; escuta: "cortes sumiram", emoção "melhorou um pouco" mas "ainda não convence" | **em `modelos/emocao-v4/`**, desligado por padrão |
| **v5** | 2026-12-01 | do modelo base (sem o Sorveteiro, que o v4 viu), rótulo pelo áudio, até 500 pares por classe, neutras até 2× as com emoção (entonação fala a fala) e 57 risadas e suspiros da dublagem (marca SDH em inglês, `preparar_sons.py`; texto `[laughter]`/`[sigh]`, cada um 3×) | 1.238 / 700 (passo-350 guardado) | 53,2 min / 3,13 GB (3,40 reservado) | perda de avaliação 5,56 → 5,12; bancada (60 falas: 25 do Malcolm E01, 24 do Sorveteiro, risadas, suspiros): perguntas terminam −3,1 st (base) / −2,4 (v4) / −1,4 (v5), afirmações −1,3 / −1,3 / −2,2; risada com voz (fração de quadros com tom) 0,04 / 0,56 / 0,57; sussurro 0,85 / 1,00 / 0,86 (não sussurra em nenhum); ECAPA com a amostra nas falas com emoção 0,660 / 0,659 / 0,680; fim da fala −20 / −39 / −39 dB; escuta: pendente | cópia em `F:\Projeto\transcritor-lib\dados\modelos\backup\emocao-v5` (não adotado ainda) |
| v6 | 2026-12-01 | do v5 (lr 1e-4), com reforço 3× das perguntas da dublagem cujo tom sobe no fim (88 de 368 perguntas: na dublagem profissional a pergunta termina caindo, mediana −1,9 st em 120, só 20% sobem) e dos sussurros de verdade (77 de 188 etiquetados "whisper" têm menos de 35% de quadros com tom; os outros 111 passaram a "normal"); 44 pares reforçados (os outros sem referência ou sem rótulo de emoção) | 1.368 / 400 (passo-200 guardado) | 31,3 min / 3,08 GB (3,34 reservado) | perda de avaliação 4,99 → 4,60; bancada (as mesmas 60 falas), base / v4 / v5 / v6: fim das perguntas −3,1 / −2,4 / −1,4 / −2,0 st, afirmações −1,3 / −1,3 / −2,2 / −2,5, risada com voz 0,04 / 0,56 / 0,57 / 0,32, sussurro (fração com tom) 0,85 / 1,00 / 0,86 / 0,83, ECAPA nas falas com emoção 0,660 / 0,659 / 0,680 / 0,671: não resolveu pergunta nem sussurro; escuta: pendente | cópia em `F:\Projeto\transcritor-lib\dados\modelos\backup\emocao-v6` |
| **v7** | 2026-12-02 | do modelo base, receita do v5 sem risadas e suspiros SDH (decisão do usuário), com 41 títulos novos da dublagem profissional (Se Beber, Não Case! 1–3, HIMYM T8 dublada, Spider-Noir T1, Quarteto Fantástico, Capitão América, Origem T4 E02/E04, Quase Irmãos; Thunderbolts de teste; 29,4 h, 16.745 falas novas) somados aos 9 antigos; rótulo pelo áudio, até 2.000 pares por classe (com 500 a maior parte das falas novas ficaria de fora), neutras até 2×; fora: Sorveteiro e Thunderbolts | 4.066 / 2.400 (passos 600, 1.200, 1.800 guardados) | ~3 h 13 min / pico não medido (o log do treino foi cortado; 5,3 GB em uso na placa) | perda de avaliação 5,18 → 4,81–4,99 (menor 4,68 no passo 1.200, oscila muito); bancada (as mesmas 60 falas), base / v5 / v7-600 / v7-1200 / v7-2400: fim das perguntas −3,1 / −1,4 / −1,6 / −2,6 / −1,2 st, afirmações −1,3 / −2,2 / −1,1 / −1,0 / −2,7, risada com voz 0,04 / 0,57 / 0,59 / 0,55 / 0,70, sussurro (fração com tom) 0,85 / 0,86 / 0,87 / 0,93 / 0,92, ECAPA nas falas com emoção 0,660 / 0,680 / 0,653 / 0,662 / 0,657, fim da fala −20 / −39 / −42 / −47 / −45 dB; tom mediano da tristeza 13,3 / 14,6 / 18,8 / 16,4 / 18,3 st: o 2.400 ganha do v5 em pergunta, afirmação e risada, perde um pouco no timbre, sussurro não resolvido (18 pares de sussurro); escuta do usuário (2026-12-02, Malcolm E01): a entonação da Lois melhorou; a risada de 1:39 ficou boa; a de 1:22 ainda não (curta e com voz cheia: 69% com tom contra 26% no original); 2:37 não é sussurro: a fala original é baixa por ser de longe, e a etiqueta, o personagem e a montagem dos gritos de "Towel!" erram (não a tradução); **adotado** pelo usuário em 2026-12-02 (`modelos/emocao-v7`) | cópia em `F:\Projeto\transcritor-lib\dados\modelos\backup\emocao-v7` (passos 1.200 e 2.400) |

Contagem por título e etiqueta do v4: `modelos/emocao-v4/lora.json` (campo `resumo`).

**Onde está:** `modelos/emocao-v4/` (Git; SHA-256 no [README](../modelos/emocao-v4/README.md)) → copiado pelo
`scripts/preparar-ambiente.ps1` para o volume Docker `transcritor-dublador-hf` (`emocao/v4`), que é onde o serviço lê
(`DUBLADOR_LORA`).

**O que sobra:** "surprised" sai demais nas etiquetas; "scared" tem poucos exemplos; a emoção não convence na escuta.
Próxima tentativa proposta (aguarda aprovação): LoRA de **prosódia/expressão** com a dublagem profissional como alvo
fala a fala (não só uma etiqueta), separando um título de teste que o treino não veja.

**Resíduo por fala (2026-12-02, `residuo.py`):** quanto do canal central sobra fora da voz separada, 10·log10(energia(central − voz) / energia(voz)) no trecho da fala. Nas 22.264 falas (50 títulos): mediana −29,1 dB, p90 −9,0; acima de −10 dB 2.604 (11,7%), acima de −6 dB 1.311 (5,9%). Mais sujos: Origem E02 (mediana −15,5), Se Beber 3 (−15,8), Quarteto (−17,1), Mortal Kombat 2 (−21,7); mais limpos: HIMYM T8 (~−37), Malcolm (−37 a −39). Com `--residuo-max -10` os pares do v7 passam de 4.066 a 3.684 (grito 105 → 75; sussurro não muda): proposto para o v8.

**Risadas do v8 pelo áudio original (2026-12-03, `preparar_risadas.py`):** 38 títulos com voz EN separada (sem Malcolm E01 e Sorveteiro). Os detectores v4+v5 (mínimo ≥ 0,7) acharam 268 risadas no inglês; 9 saíram por ter o mesmo som na faixa PT (claque ou ator sem dublagem), as demais por tom alto ou sem trecho de voz no PT. Entram 172 no treino, 141 sopradas (repetidas 3×). Por título: HIMYM T8 1–10 por episódio (117 no total), Spider Noir 1–8, Malcolm E02–E04 4/3/7, Mortal Kombat 2 4, Quarteto 5, Derry E00 2. Concordância com a SDH baixa (a SDH marca risadas que a voz separada não tem e vice-versa): ela só confere, não decide.

**Adaptador v8 (2026-12-03, em escuta):** receita do v7 + `--residuo-max -10` + risadas pelo áudio original (`--sons`, `preparar_risadas.py`) + 3 filmes de sussurro/medo (Um Lugar Silencioso, Dia Um, Silent Hill: Regresso para o Inferno). Com a voz EN separada de mais 13 títulos (51 no total), os detectores acharam 431 risadas; 274 passaram nos filtros (210 sopradas) e 179 entraram no treino (as outras caíram no resíduo ou sem referência neutra da mesma voz), 459 pares `[laughter]` com as repetições. O resíduo tirou 2.402 falas; 4.279 pares (neutras 1.449, alegria 925, raiva 794, risada 459, tristeza 244, surpresa 143, grito 184, medo 48, sussurro 33). Os 3 filmes deram 504 falas, mas só 25 com emoção depois dos cortes (Um Lugar Silencioso nenhuma): pouca fala, baixa ou sob música. Treino 2.400 passos, 3 h 34 min, pico na bancada 3,4 GB.

| Régua | v7 | v8 1200 | v8 1800 | v8 2400 |
|---|---|---|---|---|
| Bancada: fim da pergunta / afirmação (st) | −1,2 / −2,7 | −1,3 / −1,4 | −0,8 / −2,0 | −3,1 / −0,8 |
| Bancada: risada com voz | 0,70 | 0,02 | 0,23 | 0,45 |
| Bancada: ECAPA nas falas com emoção | 0,657 | 0,658 | 0,685 | 0,671 |
| Bancada: sussurro com voz | 0,92 | 0,87 | 0,89 | 0,91 |
| Malcolm, 9 risadas na voz da lib (v33d), 16 sementes: sopradas (de 144) | 22 | 34 | 36 | 39 |
| idem: distância da escolhida até o ator / erro da parte com tom | 0,78 / 0,23 | 0,49 / 0,14 | 0,46 / 0,26 | 0,46 / 0,12 |
| idem: parte com tom da escolhida em 1:22 (ator 0,34) / 1:39 (ator 0,20) | 0,55 / 0,75 | 0,69 / 0,40 | 0,62 / 0,48 | 0,65 / 0,30 |

O passo 2400 inverte pergunta e afirmação; o 1800 é o candidato. Dublagem v34 (Malcolm E01 10 min, padrão da v33c com o v8 1800): graves 21 (v33c 22), geral 9,0 (9,0), furos contra a legenda 7 (8); 133 min, porque a dublagem refez a adaptação da tradução (cache novo, só com os JSON da v33c: a chave do cache de voz não tem o adaptador, então trocar de adaptador pede cache sem os WAV). Trechos e página das risadas isoladas em `dados/testes/escuta-emocao/`.

**Adaptador v9 (2026-12-04, em escuta; risadas dos próprios atores):** a escuta do v8 achou as risadas geradas secas ou
cantadas, e a forma dos pulsos (`pulsos_risada.py`) mostrou que só 23 das 261 risadas PT do treino têm a forma da do
ator (pulsos ligados com respiro e com ar). Receita do v8 com as risadas trocadas: as da dublagem filtradas pela forma
(`filtrar_risadas.py`: 80 de 274, 23 com ar, repetidas 3×) e as dos atores no inglês (`preparar_risadas_en.py`: canal
central EN em banda cheia de 18 títulos, referência neutra do mesmo personagem transcrita pelo Speaches; 82 de 192
achadas, repetidas 2×; saíram 63 sem referência e 32 com tom de outra pessoa). HIMYM, Spider-Noir e Quarteto ficaram
de fora: a voz EN deles só existe a 16 kHz. 251 pares `[laughter]`; treino 2.400 passos, 3 h 37 min, pico 3,6 GB,
perda de avaliação 4,68 (o treino caiu uma vez no passo 264 com o reinício do Windows e recomeçou do zero).

| Régua | v7 | v8 1800 | v9 1200 | v9 1800 | v9 2400 |
|---|---|---|---|---|---|
| Fim da pergunta / afirmação (st) | −1,2 / −2,7 | −0,8 / −2,0 | −2,8 / −2,0 | −2,8 / −1,1 | −2,0 / −1,5 |
| Risada: parte com voz | 0,70 | 0,23 | 0,72 | 0,71 | 0,64 |
| ECAPA com emoção | 0,657 | 0,685 | 0,660 | 0,669 | 0,669 |
| 9 risadas do Malcolm: distância à forma do ator (32 sementes) | 1,83 | 1,36 | 1,40 | 1,96 | 1,56 |
| Sementes com ar (planura ≥ 0,01), de 288 | 10 | 26 | 8 | 11 | 6 |

As risadas dos atores não deram ar nem forma: o v9 fica no nível do v8 1800 na forma e abaixo dele no sopro (o ator tem
planura mediana 0,015; as escolhidas, 0,002–0,003 em todas as versões). Provável: 82 risadas contra ~4 mil falas pesam
pouco, e o alvo em banda cheia ainda leva música e claque. Página: `dados/testes/escuta-emocao/risadas-v9/` (v7, v8
1800 e v9 1200 pela forma, em ordem sorteada).

**Adaptador v10 (2026-12-04, em escuta; raiva e grito com a força do ator):** na escuta da v34–v36 os gritos e a raiva
de 0:33, 3:46 e 4:18 saíram fracos perto do original. Receita do v8 com `--raiva-forte 3 2 --repetir-reforco 2`: raiva
ou grito com volume ≥ 3 dB e tom ≥ 2 st acima do normal da voz vai para os reforços (2×); raiva sem grito com volume e
tom ≤ 0 (raiva pelo áudio, mas dita baixo) vira neutra. Nos dados do v8: 1.035 raivas fortes, 660 fracas; 4.505 pares
de treino, 113 de avaliação (raiva 716, raiva com grito 120, grito 101, alegria 1.008, risada 468, neutras 1.637).
O treino caiu no passo 1235 (o Docker caiu às 17:51) e foi retomado do passo 1200 com lr 1e-4 por mais 1.200 passos
(`lora2/`; 1 h 34 min; perda de avaliação 4,92). Bancada (60 falas; raiva = as 12 com angry, contra as neutras):

| Régua | v7 | v8 1800 | v10 1200 | v10 1800 | v10 2400 |
|---|---|---|---|---|---|
| Raiva menos neutras: tom / pico de volume | +0,9 st / +0,5 dB | −0,6 / +2,2 | +1,2 / +1,0 | **+1,9 / +3,6** | +1,8 / +2,2 |
| Fim da pergunta / afirmação (st) | −1,2 / −2,7 | −0,8 / −2,0 | −1,2 / −2,4 | −1,2 / −3,5 | −2,2 / −2,4 |
| ECAPA nas falas com emoção | 0,657 | 0,685 | 0,649 | 0,668 | 0,666 |
| Risada: parte com voz | 0,70 | 0,23 | 0,70 | 0,00 | 0,39 |

Dublagem v37 (Malcolm E01 10 min, v36 com o v10 1800; cache só com os JSON da v35): 3 tentativas automáticas, 2 h 11 min,
graves 21 (v36 22), geral 8,97 (8,96). Nas falas de raiva, na voz dublada separada, v37 menos v36: 0:33 +1,5 st e +0,1 dB,
3:46 +0,8 st e +0,3 dB, 4:18 −1,0 st e +0,4 dB, 8:15 +0,9 st, 8:18 −1,5 st; o ator grita bem mais (0:33 a 324 Hz contra
201 Hz na v37). Na dublagem o efeito é pequeno: o volume quase não muda (a mixagem iguala o ganho de cada fala). Escuta do
usuário: pendente (`dados/testes/escuta-dublagem/v37/`). O padrão continua o v7.

**v11 — a voz seguindo a curva do ator dentro da frase (2026-12-06, não adotado; escuta pendente).** A escuta da v37
pediu raiva que cresce, pico no começo e ênfase em palavras; uma etiqueta por fala não carrega isso. O v11 põe a curva
no texto do alvo: cada palavra ganha o nível de tom em degraus de 3 st em relação ao normal da voz ("preço^+2") e as 1–2
palavras de ênfase ficam entre asteriscos ("*quarto*") (`prosodia.py`; o normal da voz é a mediana das 15 falas de
impressão ECAPA mais parecida; saltos de oitava do Praat dobrados). No treino as marcas vêm da própria fala da dublagem
profissional (o modelo aprende a obedecer); na dublagem viriam do inglês do ator. 22.631 de 22.768 falas marcadas;
`treinar.py --prosodia` (20% das amostras sem as marcas), receita do v10 com `--neutras 4`, começando do v10 1800:
4.505 pares, 1.500 passos, 2 h 30 (6 s/passo), pico 3,3 GB, perda de avaliação 5,02 → 4,74. O servidor liga o adaptador
quando o texto traz marcas (`MARCAS_PROSODIA` em `docker/dublador/servidor.py`).

Bancada (`bancada_prosodia.py`, sorveteiro, fora do treino, 40 falas, referência de outra fala neutra da mesma voz, texto
marcado pela curva da própria dublagem): r do tom por palavra com a profissional

| Braço | r do tom | faixa gerada (original 5,3 st) | pico na palavra certa | HNR | ECAPA |
|---|---|---|---|---|---|
| sem adaptador | 0,24 | 6,6 | 0,50 | 10,8 | 0,632 |
| v10 | 0,42 | 6,3 | 0,63 | 10,9 | 0,642 |
| v11 500 | 0,43 | 5,3 | 0,60 | 11,1 | 0,638 |
| v11 1000 | 0,42 | 6,1 | 0,53 | 11,3 | 0,636 |
| **v11 1500 com marcas** | **0,46** | 6,0 | 0,65 | 11,4 | 0,631 |
| v11 1500 sem marcas | 0,38 | 5,6 | 0,53 | 11,0 | 0,644 |

As marcas valem +0,08 de r no próprio v11, mas só +0,04 sobre o v10: o modelo quase não obedece. Nos 6 trechos da escuta
(`dados/testes/entonacao/gerar_v38.py`, marcas tiradas do inglês pela posição relativa das palavras), r médio com o
ator: sem emoção −0,01, etiqueta v10 +0,18, v11 com as marcas do ator −0,03; a curva do ator imposta pelo Praat sobre o
v10: 0,95 (copiada, por construção), HNR 10–15 dB. Página às cegas `dados/testes/escuta-dublagem/entonacao-v38/`.
Escuta do usuário (2026-12-06, `escolhas.json` na pasta da página): escolheu C (v11) em 0:33, v37 em 3:46 e 8:12a, B
(v10) em 4:18a, A (sem emoção) em 4:18b ("continua neutro") e nenhuma em 8:12b ("a maioria está picotado e
desregulado"); nas outras, "melhorou, mas ainda não está próximo do real". A curva imposta pelo Praat (D) não foi
escolhida em nenhum trecho. Ensinar a curva pelo texto não pegou com este volume de dados; o próximo passo depende da escuta (Praat soa natural? então
a curva entra pós-geração; senão, condição contínua — embedding de curva somado à condição — em vez de marcas no texto).

**v12 — a curva do ator como sinal contínuo (2026-12-06, não adotado; escuta pendente).** Em vez de marcas no texto, a
curva entra no modelo: tom (semitons acima do normal da voz) e volume (dB em relação à média da fala) a cada 40 ms, o
passo dos tokens de áudio (`curvas.py`, Praat, no mesmo recorte que virou os tokens do alvo; 22,7 mil falas em ~1 min
de CPU). `docker/dublador/curva.py` suaviza a curva (280 ms no tom, 360 ms no volume: o contorno da frase, não o ritmo
das sílabas), preenche os buracos, estica para o tamanho do alvo e passa por um codificador pequeno (conv de 5 quadros
+ linear para 1024, última camada começando em zero), somado ao embedding de entrada nas posições do alvo; o ramo sem
condição do CFG fica sem a curva. `treinar.py --curvas` (20% das amostras sem a curva, tempo da curva deformado até 15%
no treino, lr 1e-3 no codificador), mesma receita do v11 sem as marcas, começando do mesmo v10 que o v11 (`lora2/passo-600`): 4.505 pares, 1.500
passos, 3 h 52 (9,3 s/passo), pico 3,3 GB, perda de avaliação 4,91 → 4,73. No servidor, o campo `curva` do `/falar`.

| Braço (bancada, sorveteiro, curva da própria dublagem) | r do tom | faixa gerada (original 5,3 st) | pico na palavra certa | HNR | ECAPA |
|---|---|---|---|---|---|
| v10 | 0,42 | 6,3 | 0,63 | 10,9 | 0,642 |
| v11 1500 com marcas | 0,46 | 6,0 | 0,65 | 11,4 | 0,631 |
| v12 500 com curva | 0,42 | 5,8 | 0,65 | 10,9 | 0,628 |
| v12 1000 com curva | 0,45 | 5,6 | 0,65 | 11,2 | 0,641 |
| **v12 1500 com curva** | **0,47** | 5,5 | **0,73** | 11,0 | 0,632 |
| v12 1500 sem curva | 0,35 | 5,5 | 0,55 | 11,4 | 0,640 |

A curva vale +0,12 de r no próprio v12 (as marcas valiam +0,08 no v11), mas só +0,05 sobre o v10. Nos 6 trechos da
escuta (`dados/testes/entonacao/gerar_v39.py`, curva tirada do inglês do ator e esticada para a fala PT; duração natural
limitada a 0,9–1,15 da janela, sem forçar a janela como na v38): r médio com o ator v10 0,07, v11 0,20, v12 0,24 (0,75
no 4:18b); faixa de tom v10 7,5, v11 6,5, v12 9,6 st (ator 6–14). O v12 abriu um estalo áspero no "E agora" do 8:12b.
Página às cegas `dados/testes/escuta-dublagem/entonacao-v39/`.

O "picotado" do 8:12b na v38 era do teste, não da lib: 125 letras forçadas em 7,4 s (duração fixa), uma pausa de 1 s
no meio no v11 e estalos do PSOLA na curva imposta. A duração "natural" do OmniVoice conta as marcas do v11 como letras
(até 17,6 s para uma fala de 6,4 s): com marcas, o pedido sem duração não serve de medida.

Escuta da v39 (2026-12-07, `escolhas.json` na pasta da página): v12 em 4:18b, 8:12a e 8:12b; v11 em 4:18a; v37 em
3:46; nenhuma em 0:33. Ele achou frases inventadas ("do curso", "materiais opcionais do curso"), fim cortado, voz de
mulher no homem de 4:12 e falta de ênfase e da velocidade de cada palavra do ator. As frases inventadas eram do teste:
a referência (uma fala do cache da v37, não a amostra desenhada) ia com o texto da `AmostraVoz`, e o OmniVoice falava
o que "faltava" dela. Daí o juiz automático (skill `transferir-prosodia`, `scripts/juiz.py`: barreira pelo Whisper,
gênero, estalos, voz falhada e atropelo; nota contra o ator palavra a palavra) e a recusa da página de escuta sem ele.
Validado nas escutas da v38 e da v39 (`dados/testes/entonacao/validar_juiz.py`): a barreira pegou 10 dos 12 defeitos
anotados; a nota acertou a escolha em 3 de 10 trechos (fraca para escolher entre versões; serve para ordenar
sementes). v40 (`gerar_v40.py`: referência com o texto certo, duração natural e ritmo pelo ffmpeg, 8 sementes, só as
aprovadas): v12 com 44 de 48 sementes aprovadas, nota média da escolhida 0,76; v10 45 de 48, 0,66. A v37 reprova no
4:12 (voz de mulher). Página `dados/testes/escuta-dublagem/entonacao-v40/`.
Escuta da v40: v12 escolhido em 0:33, 4:18a e 4:18b (a nota do juiz pôs o v12 em 1º nos três); 3:46, 8:12a e 8:12b
seguem neutros. Ele ouviu "picote em 2 pontos" no 8:12b da v37, que o juiz deixou passar: a pausa vinha dos tempos
das palavras do Whisper, que esticam as palavras sobre o silêncio (maior pausa medida: 0). A v37 corta a frase em duas
falas ("…simplesmente | acontecerem" e, 1 s depois, "comigo", com etiquetas diferentes) e tem um buraco de 0,33 s
quase em silêncio digital no meio da primeira. A barreira agora mede o silêncio pela energia (`juiz.silencios`):
pausa > 0,7 s ou silêncio ≥ 0,25 s onde o texto não tem pontuação reprova. Rejulgado: pega os 2 pontos da v37 e o fim
picotado do 8:12a da v39 (um dos 2 defeitos que faltavam); as vozes do v12 da v40 continuam aprovadas. Geração de
teste com juiz virou script da skill (`transferir-prosodia/scripts/gerar_com_juiz.py`).

**Juiz revisto (2026-12-09, `dados/testes/regua/`):** a nota passou a ser só o r do tom por palavra contra o ator
(acertou 10 das 15 escolhas das páginas cegas do Malcolm; a nota antiga 6; nas escolhas da v38/v39, fora do ajuste,
6 × 5 de 10). Pesos ou regra escolhidos deixando uma página de fora ficaram instáveis (8 e 6,25 de 15). A semelhança
de emoção com o ator pelo emotion2vec (cosseno do embedding, fala inteira ou terços) acertou 1 e 3 de 15 e piorou o r
do tom quando somada: descartada. A barreira ganhou saturação (pico ≥ −0,5 dBFS ou 3+ amostras cortadas; pega o v16
do 4:18a) e o aviso `pausas_faltando` (pausa do ator ≥ 0,2 s sem silêncio na voz perto do mesmo lugar): bate com as
anotações do usuário no 8:12b (v12, "simplesmente | acontecendo"), mas também marcaria 4 das 15 vozes que ele
escolheu, por isso só avisa. Nas vozes das páginas, nenhuma escolhida é reprovada, fora a v37 do 8:12b, que ele mesmo
anotou como cortada. Próximo passo: juiz pareado treinado com ~60 pares A/B marcados por ele
(`pagina-escuta-cega/scripts/montar_pares.py`; conjunto fixo: 15 falas do Thunderbolts e 5 do Malcolm).

**Marcas da página de pares (2026-12-09, `dados/testes/regua/analisar_pares.py`, `analise_pares.json`).** 60 pares
(19 falas; Thunderbolts com v7, v14 e v15 pelo juiz; Malcolm com as versões já ouvidas). O usuário escolheu em 24 dos
54 pares únicos e deixou 30 sem letra = **nenhuma das duas atende**; repetidos coerentes 5 de 6. O que falta nos 30:
naturalidade 28, ritmo/pausa 28, tom 24, ênfase 24. Versões (vitórias / pares / em "nenhuma"): v14 8 / 31 / 13, v15
7 / 27 / 16, v7 6 / 27 / 15. Nenhuma medida do juiz segue essas escolhas: no pareado o r do tom acerta 10 de 24 (abaixo
do acaso; nas páginas antigas 10 de 15), a melhor medida sozinha é a velocidade (17 de 24), e o juiz pareado treinado
(logística nas diferenças, fala de fora) 13–14 de 24. "Atende × não atende" por voz (23 × 50): AUC 0,53 com fala de
fora; sozinhas, jitter 0,69, faixa 0,67, velocidade 0,65 (sem correção para muitas comparações). Na naturalidade,
jitter 0,78 e HNR 0,25: as vozes que ele aprovou são as menos "limpas". Com estes dados o juiz não decide entre versões
nem substitui a escuta; a nota segue o r do tom só para ordenar sementes. Próximo passo: UTMOS e impressões (emoção,
wav2vec2) como medidas, e mais marcas com "nenhuma atende" explícito.

**v13 (2026-12-07, não adotado):** v12 + ritmo (progresso da palavra e pausa por quadro, `--ritmo`, codificador com 6
entradas) + curva relativa à referência do par (`--tons`) + peso na palavra enfatizada (`--peso-enfase 1.0`), começando
do v12 1500. 4.505 pares, 1.500 passos, 2 h 13 min, pico 3,9 GB reservado; perda de avaliação 4,86–5,04 (final 4,67).
Teste v41 (6 trechos do Malcolm, 8 sementes, juiz; a nota e o r do tom com o ator são da voz escolhida):

| Braço | Referência | Nota | r tom | Aprovadas por trecho (de 8) |
|---|---|---|---|---|
| v13 | real (fala do personagem) | 0,74 | 0,74 | 7, 8, 8, 6, 1, 0 |
| v13 | da lib (amostra desenhada) | 0,71 | 0,71 | 8, 7, 7, 8, 0, 1 |
| v12 | real | 0,73 | 0,70 | 7, 8, 8, 8, 7, 2 |
| v12 | da lib | 0,76 | 0,73 | 8, 7, 8, 7, 0, 8 |
| v37 (lib) | da lib | 0,58 | 0,57 | — |

Com a referência que a dublagem usa (a da lib), o v12 fica à frente; a referência real inflava o v13. O ritmo do v13
picota o 8:12 (0–1 de 8 aprovadas). Por isso o v14 parte do v12 (qualidade da voz, sem o ritmo). Réguas corrigidas no
caminho: o juiz das bancadas reprovava toda pausa de interpretação (agora aceita a pausa no mesmo ponto da fala do ator,
`juiz.pausas_relativas`), e com `--ref lib` o volume da voz gerada era medido contra a fala real (+6 a +11 dB sem
sentido; agora contra a amostra que ela ouviu).

**Para o v15 (anotado em 2026-12-07):** trocar a etiqueta única por fala por etiquetas por trecho (emoções 0–5 e
expressão vocal), vindas do áudio e das marcas do usuário na página em camadas (`dados/testes/intencao/marcar2`). O v14
não muda a receita: curva e qualidade da voz por quadro já pegam as mudanças dentro da frase.

**Desenho do v15 (2026-12-07, depois da página cega_mix com a mixagem da lib):** com o ganho e a sala da lib, o "som
aberto" sumiu na 4:18a/b; as queixas que restaram são de tempo e ênfase. Medido (energia, pausas ≥ 60 ms): na 8:12b o
ator para 0,94 s em "just | happen" ("simplesmente | acontecendo") e 0,35 s depois de "celebrate"; v12/v14 no máximo
0,13 s (a v37, escolhida na v42, tem 0,98 e 0,47 s). Na 0:33 o ator separa "take | out | this | baby" com micro-pausas de
0,10–0,21 s; v12/v14 nenhuma. Na 4:18a a v14 pausa no lugar (0,27 s) mas fecha "ela." descendo, e o ator deixa o tom
suspenso. Receita: parte do v14 (mesmos 4505 pares) e liga só a coluna `pausa` do codificador (silêncio de 80 ms+ na
própria fala profissional), com o `prog` em zero (o que picotou o v13); `--peso-enfase` 2 nas palavras destacadas
(+3 dB ou +2 st). Na geração, a pausa do ator vai para o limite de palavra PT mais perto da posição relativa.
Estimativa: 1000–1500 passos a 4,75 s/passo (80–120 min), pico ~4,6 GB reservado. Medidas em
`dados/testes/entonacao/v14/medidas_pausas_v42.json`.

**v15 treinado (2026-12-07):** receita acima, 1500 passos (4,6–4,9 s/passo, ~2 h; pico 2,82 GB alocado / 4,07 GB
reservado), perda de avaliação 5,13 (passo 500) → 4,86 (não comparável à do v14: a avaliação passou a ter a pausa e o
peso da ênfase). Bancada de atuação (29 falas, referência da lib, juiz; só as aprovadas), v14 → v15: reprovadas 8 → 8;
r da subida de tom 0,35 → 0,44 (erro 1,40 → 1,53 st); r da subida de volume −0,25 → −0,01 (erro 2,67 → 3,00 dB: não
vai mais ao contrário do ator, mas ainda não o segue); r da palavra mais lenta 0,68 → 0,81 (erro 1,39 → 1,01); r da
maior pausa 0,67 → 0,79 (erro 0,21 → 0,20 s); mesma palavra de destaque 0,43 → 0,48. Escuta: pendente (falta o braço de
geração que leva a pausa do ator para o limite de palavra PT).

**v16 (2026-12-09): força na palavra do ator, não adotado.** O v15 deixou de ir ao contrário do ator no volume, mas não o
seguia: nos dados reais o volume da palavra anda junto com o texto e o tom, e o modelo acerta o alvo sem olhar a coluna de
volume. Receita: parte do v14 com a pausa do v15 (`--ritmo --so-pausa --peso-enfase 2`) e o volume como causa: em 3027 dos
alvos, uma palavra (200–440 ms, longe das pontas) sobe 5–8 dB no áudio, que vira tokens de novo, e na curva
(`reforco_volume.py`); metade das vezes o alvo entra reforçado, com peso 3 a mais na perda dessa palavra
(`treinar.py --volume --fracao-volume 0.5 --peso-volume 3`). 1500 passos, 118 min, 4,73 s/passo, pico 3,21 GB alocado /
4,56 GB reservado; perda de avaliação 4,90 → 4,74.
Bancada de atuação (29 falas, referência da lib, juiz; só as aprovadas), v14 / v15 / v16: reprovadas 9 / 8 / 9; mesma
palavra de destaque que a profissional 0,45 / 0,48 / **0,60**; r da subida de volume −0,19 / −0,01 / **0,19**; r da subida de
tom 0,34 / 0,44 / 0,44; r da maior pausa 0,74 / 0,79 / **0,86**; r da palavra mais lenta 0,68 / **0,81** / 0,64; correlação
do volume por palavra com a profissional (régua nova, média por fala) 0,71 / 0,75 / 0,73.
Nas falas do Malcolm (0:33, 3:46, 4:18a, 4:18b, 8:12b; curva do ator EN, gerar_com_juiz.py) o juiz reprovou muito mais:
sementes aprovadas v14 ~32/40, v15 29/40, v16 16/40; a 4:18a ficou 0/8 em todas as variantes do v16 (estalos e
saturação), também com a curva a 0,7 (22/40) e no passo 1000 (24/40). Intensidade por palavra contra o ator (mapa EN→PT,
r(dB) em 0:33 / 3:46 / 8:12b): v14 0,28 / 0,24 / 0,80; v15 0,38 / 0,62 / 0,77; v16 0,12 / −0,41 / 0,85; v16 passo 1000
0,00 / 0,54 / 0,84; v37 −0,14 / 0,74 / 0,79. Ganhou na régua da profissional (a curva é a da própria fala) e não chegou às
falas do ator, onde o volume alto leva à saturação. Página cega com as 4 falas aprovadas (v14, v15, v16 passo 1000, v37):
`dados/testes/entonacao/v16/cega_v52`; escuta pendente.

**v17 (2026-12-09): a curva do ator EM INGLÊS como entrada; pausado no passo ~1100 (o usuário reiniciou a máquina).**
Até o v16 a curva do treino vinha da própria fala PT, mas na dublagem a lib manda a curva do ator EN (`MapaDeAtuacao`).
Receita (`dados/treinos/omnivoice/v17/preparar_en.py`): faixa EN de cada título DUAL, recorte no tempo de cada fala PT +
atraso EN×PT, voz pelo separador, curva por `curvas.medir` relativa ao normal do personagem EN, só a pausa do ritmo;
rótulo do gemma pelo texto; `treinar.py --pico-max -3 --so-com-curva` (novos) e `--qualidade` com pasta vazia
(codificador de 10 entradas do v15); parte do v15 passo 1500. 16 títulos, 9796 falas recortadas, 9440 com curva, 9 fora
pelo pico, 2572 pares de treino. ~5–7 s/passo, 3,9 GB reservado; perda de avaliação 4,96 e 5,05 (passos ~1000 e 1100).
Salvos `lora/passo-500` e `passo-1000`. Retomar: `cadeia_v17c.sh` com `--inicial /v17/lora/passo-1000 --passos 500`,
copiar os passos para `emocao/v17_*` e rodar `dados/testes/regua/conjunto/cadeia_v17.sh` (juiz nas 15 falas do
Thunderbolts).
Retomado após o reinício (passo 1000 → 1500, `lora_r`; o passo 1500 é `lora_r/passo-500`); perda de avaliação 4,81–4,86.
**Juiz no conjunto fixo** (15 falas do Thunderbolts, 6 sementes): aprovadas v7 63/90 (13 falas com alguma), v14 63/90 (14),
v15 56/90 (14), v17 passo 500 61/90 (12), 1000 64/90 (13), **1500 65/90 (14)**; r do tom nas aprovadas v7 0,51, v14 0,59,
v15 0,55, v17 0,50–0,51. O v17 erra menos (atropelo, fim cortado) e segue o tom como o v7. Página de escuta com a
melhor aprovada de cada versão (`dados/testes/regua/preparar_candidatas.py`, `candidatas_v17/pagina`, as
escolhas foram apagadas em 2026-12-14). **Escuta (2026-12-10):** o v17 foi o escolhido em 6 das 15 falas, v14 e v15 em 2, v7 em
1, nenhuma atende em 4 (uma sem voz aprovada de nenhuma versão: th_6023). Notas por eixo (atende/quase/não, 13–14 vozes
cada): v17 11/12/33, v15 6/14/36, v14 5/14/36, v7 1/14/37; o v17 ganha em ritmo/pausa (5 atende contra 0–2) e ênfase (3).
Tom e naturalidade seguem fracos em todas. Nos comentários, o que falta é a expressão da voz (desesperado, querendo
chorar, embriagado, rouco, tímido, chamando de longe), a palavra destacada do ator ("all of us", "job", "God") e
alongamentos ("Helenaaa"); duas notas de tradução ("right there" → "bem ali"; conferir "Helena, pequenina"). Tabela fala
a fala do que o v17 recebe ou não: `.claude/skills/transferir-prosodia/references/escuta-v17.md`.

**Proposta para o v18 (expressão da voz, não treinado):** levar a qualidade da voz do ator EN até o modelo. (1) medir
`incl`, `hnr` e `trem` (`qualidade.py`) nas 9440 vozes EN do v17 (`en_voz`, só CPU, ~10 min), relativos ao normal do
personagem EN; (2) treinar a partir do v17 passo 1500 com `--qualidade` nessa pasta (`--sem-qualidade 0.2`), mesma receita
do v17; (3) na lib, `MapaDeAtuacao.Curva` passa a mandar as três colunas (a conta já existe no Python; portar para C#,
com teste), sem isso o adaptador nunca as recebe; (4) medir no juiz (barreira + HNR/jitter da voz gerada contra o ator
nas falas marcadas: th_5083 rouca, th_6060 choro, th_6183 desespero) e página com as mesmas 15 falas. Fora disso:
alongamento ("Helenaaa") precisa do progresso por quadro, que picotou o v13: tentar só nas vogais longas do ator;
a fala th_6023 é tradução longa demais (16+ sílabas em ~1,9 s): vai para a régua da tradução (avaliar-dublagem).

**v18 (2026-12-10, experimento, não adotado):** do v17 (passo 1500) com a qualidade do ator EN (`v18/qualidade_en.py`,
9482 falas) e a vogal esticada no canal do progresso (`--alonga`, `curvas.alongamentos`: voz com tom e timbre parados
por 280 ms+; 1842 falas, acha o "Helenaaa" da th_5170). 1500 passos, 4,6 s/passo, perda de avaliação 5,04 → 4,88.
Barreira nas 15 falas: passo 500 68/90, 1000 65/90, 1500 65/90 (v17 65/90). HNR das falas rouca/choro/desespero
(th_5083, th_6060, th_6183): v18 11–16 dB, v17 12–15, ator 4,2/11,1/7,4, profissional 5,5/6,0/6,4 — a voz segue limpa
demais e a qualidade de entrada não a mudou. Medida de versão (cosseno emotion2vec médio, aprovadas): v17 0,16,
v18 0,09–0,10, v7 0,10, v14 0,05, v15 0,03 (14 falas; IC90 v17 − v18_1500: −0,01 a +0,16). A análise par
verdadeiro × trocado já dizia que a qualidade da voz do ator não passa para a dublagem profissional (4e). Na lib,
`QualidadeAtor` (desligada) manda as três colunas.

**v19 (2026-12-10, não adotado):** vetor de atuação do ator (emotion2vec+ relativo ao personagem, PCA 8, 5 trechos;
`v19/emo_pca.py`) no codificador da curva (19 entradas) e a emoção fora da instrução nas falas com vetor; do v17,
1500 passos. Desenho e motivo em `dados/treinos/omnivoice/v19/LEIAME.md`. Nas 15 falas: barreira 59/64/58 de 90
(passos 500/1000/1500; v17 65), medida de versão 0,12/0,15/0,19 (v17 0,16), mais fins abruptos.

**Bancada grande (2026-12-10):** 93 falas do Thunderbolts fora das 15 (`dados/testes/regua/conjunto_grande.json`,
`conjunto_grande_cadeia.sh`), 2 sementes, barreira: v17 148/186, v18_500 151/186, v19_1500 149/186 (11–12 falas sem voz
aprovada; atropelo 18–19 e fim abrupto 10–12 em todas). Medida de versão: v17 0,148, v18_500 0,166, v19_1500 0,116;
diferença fala a fala (79 falas, IC90): v18 − v17 +0,04 (−0,01 a +0,09), v19 − v17 −0,01 (−0,06 a +0,04), v19 − v18
−0,05 (−0,10 a 0,00). A vantagem do v19 nas 15 falas era ruído; nenhuma passa o v17 com clareza. Dessas vozes saiu a
página grande de marcação (`dados/testes/regua/preparar_pagina_grande.py`, `pagina_grande/`: 150 pares + 10 repetidos,
eixo novo "expressão da voz"), para um juiz que aprenda com o ouvido do usuário (escolha dele, 2026-12-10).

**Apagados (2026-12-10, OK do usuário):** pesos e entradas do v18 e do v19 (`dados/treinos/omnivoice/v18`, `v19`,
≈250 MB) e as cópias `v18_*`/`v19_*` no volume do dublador. Para refazer: scripts e LEIAMEs em
`scripts/treino/emocao/experimentos/v18` e `v19` — gerar as entradas (`qualidade_en.py` e `alonga_en.py` no v18;
`emo_en.py` e `emo_pca.py` no v19, emotion2vec+ na imagem do separador, CPU) e rodar `cadeia_v18.sh`/`cadeia_v19.sh`
(partida v17 `lora_r/passo-500`, 1500 passos a ≈4,6 s/passo: ≈2 h de treino + 3 × ≈13 min de juiz nas 15 falas, GPU
inteira). Os caminhos dos scripts apontam para `dados/treinos/omnivoice/vN`.

**Apagados (2026-12-11, OK do usuário):** os pesos (`lora/`) do v9 ao v16 e o `teste-en` do v9, os pontos do MOSS v1/v2,
os pontos intermediários do gemma3 da intenção (fica o `passo-331`, o final, já no Ollama como `gemma3-intencao`), os
áudios de teste do `whisper/v2`, o ambiente `dados/gemma3/.venv` e a cópia 4 bits `gemma-3-12b-it-nf4` no D:. Os
scripts, LEIAMEs, logs e números continuam nas pastas de cada versão; refazer um peso = rodar de novo a `cadeia*.sh`
da pasta (≈2–3 h de GPU cada). As imagens `comparar-chatterbox`/`comparar-qwen` e o volume `transcritor-comparar-voz-hf`
também saíram (refazer: `scripts/comparar-voz/README.md`).

**Apagados (2026-12-11, 2ª parte, OK do usuário):** o material de treino — vozes separadas e mídias do v7, base-v1-v4
e v8, vozes e áudios da detecção de risada e os `.npz`/`.npy` de treino (risada v1–v5 e acústica) — e, junto, os
pesos guardados nessas pastas (passos do v7, `lora-v4`, v8 e os detectores de risada de treino). Ficam: os
adaptadores finais em `modelos/` (emocao-v4, v7, v17), o detector de risada que a lib usa (embutido em
`src/Transcritor.Dublagem/Recursos/risada.bin`), os modelos acústicos em `modelos/acustica-*`, os LEIAMEs, logs e
avaliações nas pastas. Scripts e LEIAMEs copiados para `scripts/treino/arquivo/` (só receita; o `checar_scripts.py`
ignora a pasta). Refazer o material: `preparar.py`/`extrair.py` sobre os títulos de `dados/videos` (separação do
Demucs, várias horas de GPU por rodada). No D:, o Mistral Medium 3.5 128B (120 GB) e o ambiente do AirLLM (5,1 GB) e o
`gemma-3-12b-it` completo (23 GB) saíram: refazer = baixar de novo (`mistralai/Mistral-Medium-3.5-128B`,
`unsloth/gemma-3-12b-it`); os scripts e resultados do AirLLM ficam em `D:/Projetos/transcritor-dados/airllm/`. A
imagem `transcritor/treino:whisper-lora` e o volume `transcritor-treino-hf` (Whisper LoRA, não adotado) também saíram:
refazer com `scripts/treino/README.md`.

**Detector de gênero calibrado (2026-12-05, não adotado):** o usuário marcou de ouvido 265 falas agudas (145 da voz PT dos
títulos de treino, 120 da voz EN separada: Malcolm E01–E04, Derry, HIMYM T1; `scripts/treino/genero/montar.py`,
`montar_en.py`; marcas apagadas em 2026-12-14): 94 homens, 156 mulheres, 3 meninas, 2 meninos — não há crianças
que bastem para ensinar idade. O "menino" do caso 4:12 é um homem adulto (quadros do vídeo). O detector da audeering
acerta 92,1% (homens chamados de mulher 16 de 84, mulheres de homem 2 de 144, sem o E01). Uma regressão logística no
embedding médio que a cabeça de gênero já usa (`calibrar.py`, deixando um grupo de títulos de fora por vez) dá 93,4%
(homens→mulher 7, mulheres→homem 8); no Malcolm E01, que nunca entrou no treino, 90,9% → 95,5% (22 falas) e o 4:12
passa de P(homem) 0,29 para 0,73. Ganho pequeno e amostra pequena: proposto, não ligado na lib.
Conferido por personagem no E01 (`conferir_falantes.py`, média das chances como `Falantes.cs` faz): não resolve o homem
de 4:12. O personagem 9 da v37 junta 4 falas, de duas pessoas, e nelas a média calibrada de P(homem) fica em 0,29; só a
fala de 253,4 s passa de 0,35 para 0,58. E o personagem 2 (também misturado, 0,32 → 0,52) trocaria para homem. O
problema é o agrupamento e o voto por personagem, não só o detector.

**Pergunta pelo áudio (2026-12-04, não serve):** 43 mil frases de 196 títulos com SDH em inglês e voz separada
(`scripts/treino/pergunta`), rótulo pelo "?" da legenda, só as sem cara de pergunta no texto (as que o Whisper deixa
com ponto). Tom do fim da frase em regressão logística (`tom.py`, `treinar.py`): AUC 0,61–0,65 nos títulos de fora;
a rede do detector de risada no fim da frase (`detector.py`): 0,47–0,48, mas esse número não vale: o `preparar.py`
gravava a medida do tom com o mesmo nome do fim da legenda (`fim`) e a rede ouviu a janela errada (corrigido:
`fim_legenda`). Nenhum limiar chega a 80% de acerto nas marcadas.

2ª tentativa (`v2.py`, mesmo dia): 12.903 frases (todas as 3.226 perguntas sem cara de pergunta e 3 afirmações por
pergunta), fim da frase pelo tempo das palavras do Whisper (Speaches, 40 trechos por pedido com 2 s de silêncio entre
eles; 11.106 com a última palavra da legenda achada, 2 h 50 min) e emotion2vec+ large quadro a quadro na janela de
1,2 s antes a 0,2 s depois do fim (média da janela e dos últimos 0,4 s), com regressão logística ou rede de 64
neurônios por cima (6.240 frases no treino, 4 min de emotion2vec na GPU). AUC nos títulos de fora: 0,65–0,66 (HIMYM
8ª e 9ª temporadas) e 0,60–0,61 (outros títulos), o mesmo nível do tom sozinho; nenhum limiar chega a 80% de acerto
nas marcadas (pesando as afirmações de volta à proporção real, 10,6 por pergunta). Não ligado na lib: a legenda com
"?" (`Dublador.PerguntasPelaLegenda`) segue sendo o único jeito. Provável teto do rótulo: muita frase com "?" na
legenda e sem cara de pergunta é retórica ou dita sem subir o tom.

**Defeitos nos dados do v17 e do v21 (2026-12-15; corrigidos no preparo, sem treino novo ainda).**
- **Inglês de outra fala em 3 títulos.** Nesses arquivos a faixa PT começa depois do vídeo (Truque de Mestre 3 19,0 s, Silent Hill 10,5 s,
  Se Beber 1 1,0 s). O atraso foi medido com `ffmpeg -ss` (tempo do arquivo) e usado no áudio decodificado inteiro, que
  começa na 1ª amostra. Certo, no tempo da faixa: 19,191, 11,074 e 0,949 s; os outros 14 estavam a até 0,11 s. São 620 dos 2.563
  pares antes dos reforços (24%); entre os alvos mais fortes (20% de maior volume) 19%, raiva e grito 25%.
- **Trava:** `scripts/treino/emocao/sincronia.py` mede pela música e pelos efeitos, com resíduo de até 4 ms em 16 dos 17 títulos (31 ms em
  Um Lugar Silencioso: Dia Um) e o mesmo atraso do começo ao fim. Calibração: reprovou os 3 atrasos antigos, 238 de 238 atrasos deslocados de 0,2 a
  19 s e 85 de 85 defeitos simulados (velocidade 1,001 e 1,0427, corte de 0,3 e 2 s, filme trocado), e aprovou os 17 certos.
- **Todo alvo tem o mesmo volume.** `preparar.py` (e o `regerar.py` do v21) põe cada fala em RMS 0,1 antes dos tokens, então nenhum adaptador
  pôde aprender a falar mais alto ou mais baixo; no v21 o nível do ator entrava sem volume nenhum para explicar (portão 2: +0,13 dB
  na voz gerada). O tokenizador guarda o volume (50 falas a −20, −26 e −32 dB: inclinação 0,998) e o OmniVoice só
  desfaz o ganho da amostra (constante por voz). O próximo treino precisa de alvos com o volume relativo ao personagem.
- **O juiz quase não vê o volume:** +6 dB mudam a ativação do Odyssey em +0,04 (desvio entre falas 0,15) e a do msp-dim em 0,00 (120
  falas). A ativação fraca do v21 não é, portanto, só volume.
- **Recortes refeitos** (`dados/treinos/omnivoice/v22`, 2.559 falas, ~40 min de separador): falas em que a voz do ator e a da
  dublagem coincidem menos de 0,4 do tempo: Truque 24% → 0,3%, Silent Hill 41% → 2,2%, Se Beber 1 16% → 0,8%. Os 17 passam na
  trava por fala (limite de 10% do título); 60 falas ficam em `quarentena.json`, que o `treinar.py` ainda não lê.
- **Passo 0 refeito** (Spearman com a ativação da profissional, msp-dim, 17 títulos): volume do ator 0,31 → 0,34, tom 0,23 → 0,24,
  ativação do ator 0,30 → 0,33. No Truque de Mestre 3, volume 0,11 → 0,38 e ativação 0,10 → 0,29.
- **Uso da curva, sem treinar** (perda no alvo com a mesma máscara, até 40 falas por título, `dados/testes/sincronia/sonda.py`; perda
  ~6,3). Trocar a curva certa pela de outra fala piora o v17 em 0,0072 [0,0059; 0,0085] e o v21 em 0,0061 [0,0050; 0,0072]:
  os dois usam a curva, pouco (com o alvo todo mascarado, 0,017 e 0,015). Nos 3 títulos a curva antiga é pior que a certa em 0,0099 e 0,0079. A
  curva da própria dublagem PT baixa a perda em mais 0,0054 e 0,0045. Trocar o **nível** piora o v21 em só 0,0006, e o
  nível da própria dublagem não ajuda mais que o do ator (−0,0001): o problema está no alvo sem volume ou no jeito de entrar o nível, não
  no nível vir do inglês.
- **CFG:** no código, o ramo sem condição gera sem a curva (`docker/dublador/curva.py`), então o CFG a amplia. CFG separado não testado.

**v22 (2026-12-15, treino limpo do v15; ganhou do v17 no Derry e no Superman; adotado em 2026-12-15).** Do v15 (passo
1500), 1.500 passos: 115,5 min, 4,62 s por passo, pico de 3,23 GB em uso (5,09 reservados), 3.028 pares, perda na avaliação 5,005 → 4,943.
- **O que mudou sobre o v21:** (1) curvas do ator com o atraso certo nos 3 títulos e 60 falas em quarentena fora dos alvos; (2) **alvo com o volume
  da fala em relação ao personagem** (`alvos_volume.py`; 7.129 falas, desvio de 2,87 dB); (3) no treino o nível é o da própria dublagem PT, que é o
  volume do alvo, e na geração entra o do ator. Referência em RMS 0,1 e alvo 4 dB abaixo dela, com pico até −1 dBFS: sem essa
  folga 43% dos alvos batiam no pico, com ela 1%.
- **Nível do ator na escala da dublagem:** × 0,69 (2,87 ÷ 4,17 dB de desvio), limitado a ±9 dB. Os dois níveis se acompanham: Spearman 0,55 em 6.154 falas.
- **Portão** (48 falas, 18 com voz aprovada nos 3 níveis; critério escrito antes): pedindo −2,87 e +2,87 dB, a voz mudou 4,8 dB
  [4,1; 5,5] dos 5,7 pedidos e a ativação (msp-dim) +0,079 [0,048; 0,110], crescente nos 3 níveis. O v21, com 8,7 dB pedidos, dava +0,13 dB e +0,003.

| v17 × v22 | v17 | v22 | v22 − v17 | Meta |
|---|---|---|---|---|
| Nota de emoção (Odyssey), Derry + Superman, 61 falas | 0,26 (37% do ator) | 0,42 (59%) | +0,156, IC 90% 0,062 a 0,243 | — |
| Nota de emoção, Thunderbolts, 71 falas, fora do treino dos dois | 0,47 (76%) | 0,51 (83%) | +0,043, IC 90% −0,021 a 0,106 | — |
| Inclinação da ativação contra a profissional (msp-dim), Derry + Superman | 0,29 | 0,47 | IC 95% 0,05 a 0,31 | 0,50 |
| Falas fortes contra a profissional (28) | −0,187 | −0,145 | +0,041 [0,013; 0,075] | −0,10 |
| Falas calmas contra a profissional (7) | +0,144 | +0,115 | −0,029 [−0,092; 0,034] | +0,05 |
| Semelhança com a amostra da voz (ECAPA) | 0,672 | 0,640 | −0,032 [−0,045; −0,020] | — |
| Aprovadas no juiz: Derry / Superman / Thunderbolts (%) | 46,1 / 38,8 / 69,4 | 39,5 / 39,3 / 73,1 | dentro da margem | sem queda |

Limites: Derry e Superman estavam no treino dos dois adaptadores; no filme de fora o ganho aponta para o mesmo lado, mas pode ser acaso. No
Thunderbolts o personagem não é conhecido e a conta é por gênero. As três metas de ativação não foram atingidas e o timbre se afasta um pouco da
amostra. Com o msp-dim no lugar do Odyssey o quadro é o mesmo (+0,155 e +0,034). As vozes do v17 são as da medida do v21 (mesmas falas e sementes). A lib manda o nível da fala
com `NivelAtor`.

**v22 pela lib inteira (2026-12-15):** os 10 minutos de Derry e de Superman dublados duas vezes com o mesmo código, o v17 como está e o v22
com `NivelAtor`, cada um com o seu cache de vozes. 320 de 343 falas saíram com o mesmo texto; a diferença nas outras é da adaptação.

| Régua | v17 | v22 | Leitura |
|---|---|---|---|
| Nota de emoção (Odyssey), 203 falas | 0,23 (34% do ator) | 0,33 (49%) | +0,100, IC 90% 0,036 a 0,162 |
| Amplitude da ativação (1 = profissional) | 0,53 | 0,76 | achata menos |
| Tom de cada fala segue o do ator (r): Derry / Superman | 0,26 / 0,24 | 0,41 / 0,69 | |
| Destaque por palavra contra o ator | −0,01 | 0,03 | +0,038, IC 90% −0,044 a 0,118: sem ganho provado |
| Falas fora do tom (ativação) | 29% | 30% | igual |
| Furos contra a transcrição do original: Derry / Superman | 17 / 14 | 15 / 14 | igual |
| Boca aberta sem voz: Derry / Superman | 17% / 24% | 18% / 22% | igual |
| Atraso médio: Derry / Superman | 0,03 / 0,08 s | 0,03 / 0,08 s | igual |
| Volume segue o do ator (inclinação): Derry / Superman | 0,38 / 0,43 | 0,39 / 0,42 | igual: o volume não é somado duas vezes |
| Falas com problema grave: Derry / Superman | 12 / 34 | 12 / 36 | igual |
| Naturalidade (UTMOS, mediana): Derry / Superman | 3,42 / 3,46 | 3,40 / 3,40 | um pouco pior |
| Timbre contra o personagem (mediana): Derry / Superman | 0,717 / 0,759 | 0,704 / 0,734 | um pouco pior |
| Falas com timbre diferente das outras do personagem | 1 | 4 | pior |
| Fim seco na voz antes da sala e do fundo: Derry / Superman | 12 / 20 | 18 / 25 | pode ser acaso (17 falas só no v17, 28 só no v22; p 0,14) |
| Fim seco no som final (voz separada da mistura, queda < 25 ms) | 3,1% | 2,7% | igual; profissional 4,5%, ator 4,6% |

Os furos usam a transcrição como legenda e contam também interjeições e falas de 0,2 s. Derry e Superman estavam no treino dos dois
adaptadores; no filme de fora o ganho foi menor (tabela acima). Ninguém ouviu antes da troca. A chave do cache de vozes não inclui o adaptador do
serviço: ao trocar de adaptador, use outra `PastaCache` ou apague a antiga.

**Fim seco não é defeito do som final (2026-12-15).** O aviso da avaliação mede a trilha só da voz, antes da sala e do fundo. Na voz separada da
mistura, a mesma conta dá mediana de 60 ms no v22 e no v17, contra 72 ms na profissional e 65 no ator, e abaixo de 25 ms ficam 6 de 226 falas
do v22 e 7 de 228 do v17 (profissional 9 de 202 trechos, ator 10 de 217). Das 43 falas com o aviso no v22, 4 continuam secas no som final; das 32 do
v17, também 4. Por isso nada mudou na voz, e `EvitarFimSeco` segue desligada: ela trocaria timbre por um fim que não se ouve diferente na
medida. A profissional e o ator foram medidos por trechos de voz, e não pelas falas do relatório; por trechos, v17 3,1% e v22 1,5%.

**v20 (2026-12-14, sussurro; não passou na checagem, não adotado):** do v17 (passo 1500), 1.500 passos (4,8 s/passo, 120 min,
pico 3,18 GB alocado e 4,99 reservado) com a mistura do v17 sem Derry, sem Quase Irmãos e sem risadas, mais sussurro real
(`treinar.py --pares-extras sussurros.pt --repetir-extras 2`, cerca de 10% dos pares). Alvo = fala sussurrada da dublagem;
referência = outra fala da mesma pessoa feita como a lib faz (`Sussurro.DaVoz` + frase fixa desenhada com "whisper").
Dos 179 sussurros filtrados, 98 (3,1 min) acharam a mesma voz (ECAPA normalizada por vozes de outros títulos, cerca de 6% de
pares errados esperados); 109 das 110 referências são de homem. Receita em `scripts/treino/emocao/experimentos/v20`.

| 11 falas sussurradas do Derry, 6 sementes | Aprovadas no juiz | Vibração | Agudo (dB) | Grave (dB) |
|---|---|---|---|---|
| v17 | 54/66 | 0,42 | −11,1 | −5,4 |
| v20 passo 500 | 40/66 | — | — | — |
| v20 passo 1000 | 34/66 | — | — | — |
| v20 passo 1500 | 40/66 | 0,58 | −12,9 | −2,9 |
| dublagem profissional | — | 0,43 | −16,8 | −1,5 |

Agudo e grave = energia de 4–7,5 kHz e de 100–600 Hz sobre o total. O timbre andou na direção da profissional, mas a voz passou
a terminar seca (fim abrupto em 20 das 66 gerações no passo 1500, 6 no v17). Causa provável, não provada: 51 dos 98 alvos não terminavam em silêncio e
foram cortados com descida de 60 ms e 120 ms de zeros. Numa próxima, só alvos com fim limpo. A profissional vibra tanto quanto o
v17: vibração baixa não é o alvo. A bancada das 93 falas comuns não foi rodada, porque nenhum ponto passou na do sussurro.
As 11 falas são de um episódio que o v17 viu no treino.

**Escuta por IA (37 falas soltas, as mesmas 11 frases):** natural de 1 a 5: v17 2,64, v20 2,55, profissional 3,91; chiado de 0 a 3: 1,55,
1,64 e 1,09. Fala a fala, o v20 foi melhor em 2, igual em 5 e pior em 4. As 4 falas repetidas tiveram as mesmas notas. Decisão: não refazer
com alvos de fim limpo; a escuta não mostrou ganho que justifique outro treino com esse material.

**v23 (2026-12-19, referência com o nível oposto; não adotado).** Do v22, 1.000 passos com a mesma receita e os mesmos dados limpos:
77 min, 4,62 s por passo, 5,82 GB reservados, 3.414 pares. Mudou uma coisa: a referência de cada alvo sai da metade das candidatas do
grupo de voz com o nível mais oposto ao do alvo (alvo calmo, amostra animada; forte, amostra calma; `--ref-contraste`, 2.226 alvos), e
as neutras até −3 dB entram 2 vezes a mais (`--calmas -3 2`, 197 pares). Motivo: a voz gerada pesa 0,66 a amostra e 0,29 a
interpretação (`dados/leitura-voz/calmas/resumo.md`). Medida nas mesmas falas e sementes da medida do v22 (`v23/medir.sh`, `comparar.py`):

| v22 × v23 | v22 | v23 | v23 − v22 | Critério |
|---|---|---|---|---|
| Nota de emoção (Odyssey), Derry + Superman, 60 falas | 0,39 (55% do ator) | 0,43 (61%) | +0,047, IC 90% −0,022 a +0,118 | acima de zero: **não** |
| Inclinação da ativação contra a profissional (msp-dim) | 0,467 | 0,476 | IC 95% −0,083 a +0,097 | — |
| Falas calmas contra a profissional (8) | +0,13 | +0,15 | +0,02 [−0,02; +0,06] | mais perto: **não** |
| Falas fortes contra a profissional (24) | −0,124 | −0,100 | +0,024 [+0,003; +0,044] | — |
| Semelhança com a amostra (ECAPA) | 0,646 | 0,622 | −0,023 [−0,035; −0,011] | sem piora: **não** |
| Aprovadas no juiz: Derry / Superman / Thunderbolts (%) | 39,5 / 39,3 / 73,1 | 50,0 / 36,4 / 67,7 | +10,5 / −2,8 / −5,4 pontos, todos dentro da margem | sem queda |

Leitura: subiu tudo um pouco (+0,02 de ativação), como o v21 com o nível amplificado, sem acompanhar melhor; as calmas continuam acima
da amostra. Trocar a amostra no treino não basta para soltar a voz da referência. Pesos e vozes da medida apagados em 2026-12-19 (OK do usuário); ficam os scripts de medida em `dados/treinos/omnivoice/v23` (`medir.sh`, `comparar.py`, roteiros), para comparar o próximo treino com o v22. Refazer: `v23/cadeia.sh treino` (77 min de GPU).

**v22 com o adaptador desligado (2026-12-19, sem treino; ideia descartada).** Para ver se o adaptador é que sobe as falas calmas, as mesmas
falas e sementes da medida do v22 foram geradas com o v22 desligado (`gerar_com_juiz.py`, braço com `"lora": false`;
`dados/testes/achatamento-adaptador`). Desligado é pior em tudo: nota de emoção 0,42 → 0,08 (−0,334, IC 90% −0,466 a −0,182; 48 falas);
inclinação contra a profissional 0,47 → 0,09; fortes −0,14 → −0,26 da profissional; e as calmas **não descem** (+0,12 → +0,16 acima da
profissional, diferença +0,05 [−0,06; +0,13]); aprovadas no Thunderbolts 73 → 40%. O excesso nas calmas vem do gerador e da amostra, não do
adaptador: enfraquecer o adaptador nas falas calmas não serve.

**v24 (2026-12-19, falas calmas de verdade repetidas; não adotado).** Do v22, 1.000 passos, mesma receita: 85 min (5,1 s por passo),
3.844 pares, perda na avaliação 4,883 → 4,805. A ativação (msp-dim) de cada uma das 9.796 falas da dublagem do treino foi medida na voz
separada (`v24/ativacao.json`, 62 min de CPU); os alvos até 0,45 (272 de 2.873, 9,5%) entram 3 vezes a mais
(`treinar.py --calmas-ativacao`), chegando a ~28% dos pares. Mesma medida do v23:

| v22 × v24 | v22 | v24 | v24 − v22 |
|---|---|---|---|
| Nota de emoção (Odyssey), Derry + Superman | 0,40 (60% do ator) | 0,40 (59%) | −0,008, IC 90% −0,110 a +0,087 |
| Inclinação da ativação contra a profissional (59 falas) | 0,427 | 0,452 | IC 95% −0,055 a +0,111 |
| Falas calmas contra a profissional | +0,173 | +0,154 | −0,019 [−0,065; +0,027] |
| Falas fortes contra a profissional | −0,134 | −0,141 | −0,006 [−0,025; +0,010] |
| ECAPA com a amostra | — | — | −0,006 [−0,016; +0,003] |
| Aprovadas: Derry / Superman / Thunderbolts (%) | 39,5 / 39,3 / 73,1 | 39,5 / 36,4 / 68,8 | dentro da margem |

Leitura: triplicar as falas calmas no treino não mudou nada que a régua veja. Com o v23 (amostra oposta) e o v22 desligado, as três saídas
pelo treino e pelo adaptador estão testadas: o excesso de energia nas calmas não sai mexendo no LoRA com esses dados.

## 4b. Detector de risada no áudio original (2026-12-01; na lib desde 2026-12-03: v4 e v5 juntos, limiar 0,7)

**Problema:** o usuário quer a risada da dublagem tirada do original em inglês ("para acertar a risada você tem que olhar
para o Malcolm original em inglês"), sem a lib ler legenda. **Modelo:** log-mel de 64 bandas em janelas de 0,96 s a cada
0,24 s → CNN pequena (60.641 parâmetros) → probabilidade de risada (`scripts/treino/risada/risada.py`). A legenda SDH
([laughs], [chuckles], (LAUGHS)) só rotula o treino: positiva = janela dentro de uma linha de risada e fora das palavras
transcritas em inglês; negativas = fala, música e efeito. Treino: Malcolm E02–E04, Mortal Kombat 2 e Derry (13.512
janelas, 343 de risada; 4,5 min na CPU). Teste fora do treino: Malcolm S01E01 (44 risadas na SDH, 26,8 min) e Sorveteiro
(13 na SDH em português, 86,7 min). Evento = janelas acima do limiar juntas; acerto = evento numa linha de risada.

| Versão | Entrada | Malcolm E01 (limiar 0,5) | Sorveteiro (0,5) | CPU |
|---|---|---|---|---|
| v1 | mistura do canal central em inglês | 9 de 44, 0,30 falso/min; não acha 1:22,5 nem 1:39,7 | 0 de 13, 0,84 falso/min | 8,7 s para 26,8 min |
| v2 | voz separada do canal central (Demucs) | 25 de 44, 3,09 falsos/min; acha 1:22,5 (83,0–84,0) e 1:39,7 (99,6–100,6) | 9 de 13, 6,88 falsos/min | 8,3 s |
| v2 só fora das palavras | idem, zerando janelas sobre a fala transcrita | 14 de 44, 2,53 falsos/min (perde 1:39,7) | — | idem |
| v3 | voz separada; negativos explícitos: outros sons de voz da SDH ([screams], [gasps], [sighs], [exclaims], respiração, "Whee!") e mais fala (22.966 janelas) | 9 de 44, 0,63 falso/min; acha 1:39,7 e não acha 1:22,5; com limiar 0,7: 5 de 44, 0,15/min, nenhuma das duas | 1 de 13, 2,28/min (0,44/min com 0,7) | 8,4 s |
| v2 × v3 (média geométrica) | as duas juntas | 10 de 44, 0,45 falso/min; acha 1:39,7 e não 1:22,5 | 1 de 13, 1,40/min | 14,8 s |

| v4 | voz separada; + How I Met Your Mother (40 episódios: 5 de cada temporada T1–T3 e T5–T9, legenda em texto), Spider-Noir T1 (8) e Quarteto Fantástico; negativos duros e nada a 1 s das risadas (172.477 janelas, 1.991 de risada) | limiar 0,95: 13 de 44, 0,34 falso/min; 0,9: 17 de 44, 0,78/min; acha 1:39,7 (só com 0,9) e nunca 1:22,5 | 0,95: 1 de 13, 0,81/min | 8,5 s |

How I Met Your Mother fora do treino (S02E01 e S07E01, 10 e 9 risadas na SDH; a claque não é marcada, então os alarmes
falsos ali incluem a plateia): limiar 0,95, 1 de 10 com 0,14 falso/min e 2 de 9 com 0,51/min; 0,9, 2 de 10 com 0,33/min e
2 de 9 com 0,93/min.

Meta para pôr na lib (≤ 0,5 alarme falso por minuto com as duas risadas do Malcolm): **não atingida**. Os negativos duros
cortaram os alarmes, mas a risada de 1:22,5 (baixa, logo depois da fala) some; com 343 janelas de risada em 5 títulos, o
detector não separa risada de outros sons curtos de voz com segurança.

**Como a lib usa (2026-12-02):** o detector não varre o filme; ouve só os sons de voz curtos (0,25 a 2 s) que a voz
separada tem fora das falas e do canto, a até 1,5 s de uma fala dublada (`Dublador.SonsDeVoz`), e a risada achada
volta gerada na voz dublada (aprovada na escuta: "as risadas ficaram ótimas", Malcolm E01 1:22 e 1:39). A rede roda em
C# (`DetectorRisada.cs`, mesmo logit do PyTorch: −8,6959 no sinal de conferência), com os pesos e o limiar em
`src/Transcritor.Dublagem/Recursos/risada.bin` (`exportar.py`). Medida nesses candidatos (maior probabilidade nas janelas
com o centro no trecho; acerto = candidato numa linha de risada da SDH; nos títulos sem transcrição as linhas com fala
da SDH fazem as vezes das falas):

| Detector, limiar | Malcolm E01, 10 min (22 candidatos, 8 em risada) | Sorveteiro, 86,7 min (451) | HIMYM S02E01 (17) | HIMYM S07E01 (43) |
|---|---|---|---|---|
| v2, 0,5 | 1 acerto, 2 falsos | — | — | — |
| v3, 0,5 | 1 acerto, 0 falso | — | — | — |
| v4, 0,5 | 6 acertos (1:22 com 0,76, 1:39 com 0,97), 2 falsos (gemido 0:19, fala em espanhol 3:54) | 0 acerto, 46 falsos (0,53/min) | 3 acertos, 1 falso | 1 acerto, 15 falsos (0,69/min) |
| v4, 0,9 | 1 acerto (perde 1:22), 1 falso | 0 acerto, 10 falsos (0,12/min) | 0 acerto, 1 falso | 1 acerto, 1 falso |
| v5, 0,5 | 3 acertos (1:22 com 0,76, 1:39 com 1,00, 6:48), 2 falsos (gemido 0:19, 8:30); perde 4:03, 4:35 e 5:52 | 1 acerto, 57 falsos (0,66/min) | 2 acertos, 2 falsos | 1 acerto, 20 falsos (0,93/min) |
| v5, 0,9 | 2 acertos, 0 falso | 0 acerto, 6 falsos (0,07/min) | 0 acerto, 1 falso | 0 acerto, 1 falso |
| **v4 e v5 juntos (a menor), 0,7** | 3 acertos (1:22, 1:39, 6:48), 1 falso (gemido 0:19; 0,1/min) | 0 acerto, 10 falsos (0,12/min) | 1 acerto, 1 falso (0,05/min) | 1 acerto, 6 falsos (0,28/min) |
| v4 e v5 juntos, 0,5 | 3 acertos, 1 falso | 0 acerto, 26 falsos (0,30/min) | 2 acertos, 1 falso | 1 acerto, 11 falsos (0,51/min) |

Meta nos candidatos para ligar: as duas risadas do Malcolm e até 0,5 falso por minuto no Sorveteiro e nos dois HIMYM
fora do treino. Nenhum sozinho passa: o v4 dá 0,53 e 0,69/min com 0,5 (com 0,9 perde 1:22); o v5 (2026-12-02, todos os
episódios de HIMYM com legenda: 565.536 janelas, 5.832 de risada; 16 min na GPU, pico de 431 MiB; F1 de validação
0,302) varre o filme melhor (Malcolm: 15 de 44 com 0,6 falso/min no limiar 0,95, contra 13 de 44 com 0,34 no v4), mas nos
candidatos fica pior (0,66 e 0,93/min). Os dois juntos, com limiar 0,7, passam (0,10 a 0,28/min, com 1:22 e 1:39) e vão
na lib desde 2026-12-03, escolha do usuário; custo: perde 3 risadas menores do Malcolm (4:03, 4:35, 5:52) e o gemido de
0:19 vira risada. Nos HIMYM parte dos "falsos" deve ser a claque, que a legenda não marca. O treino do v5 precisou
guardar as janelas em float16 (em float32 passava de 14 GB e o contêiner morria calado).

Leitura: na voz separada acha as risadas, mas dispara em outros sons de voz sem palavra (grito, "Whee!", respiração),
que a SDH nem sempre marca como risada; 3 falsos por minuto inviabilizam pôr `[laughter]` na dublagem. Sem título novo
com SDH, os dados de risada são poucos (343 janelas). Pesos em `F:\Projeto\transcritor-lib\dados\treinos\deteccao\risada\v1` e `v2` (fora do Git).

**Risada "cantada" na lib (investigação de 2026-12-03, `F:/Projeto/transcritor-lib/dados/treinos/omnivoice/v5-v6/risada_ref.py`, `risada_sel.py`,
`risada_conv.py`, `risada_multi.py` e a dublagem v33e):** na lib (v33b/v33c) a risada gerada sai com 58 a 90% de quadros
com tom, contra 36 a 44% nos .v7b aprovados e 19 a 21% no ator. Mudando uma coisa por vez a partir do .v7b, nas risadas
de 1:22 e 1:39 do Malcolm E01, 8 sementes cada (soprada = menos de 45% com tom):

| Condição | Sopradas | Mediana com tom |
|---|---|---|
| igual ao .v7b (referência = fala do Malcolm na trilha da v31) | 5 de 16 | 0,60 |
| só a referência trocada pela mesma fala na voz da lib de hoje (v33d) | 0 de 16 | 0,72 |
| só a duração pedida pela lib (1:22: 0,59 s em vez de 0,74 s) | 1 de 8 | 0,71 |
| referência = a fala da lib com menos tom | 1 de 24 | — |
| referência da lib com a conversão de timbre da v31 (OpenVoice, 0,3, alvo = o ator) | 1 de 16 | 0,72 |
| 4 falas da lib × 8 sementes, escolha pela `Risada.Distancia` | 0 de 64 (menor 0,50) | — |
| dublagem inteira com todas as opções da v31 (v33e, 110 min) | 1:22 → 0,64; 1:39 → 0,67 | — |

Causa: a voz da referência. A fala da v31 (versão antiga da lib, outra voz do Malcolm) faz o OmniVoice soprar; a voz que
a lib gera hoje faz cantar, e nem as opções da v31 nem a conversão de timbre reproduzem a da v31; qual característica
dela pesa não foi isolado. Duas diferenças menores: em 1:22 a lib acha a risada 0,22 s depois (82,5 contra 82,28 s) e
pede 0,59 s, e mais curta sai mais cantada; o "ha" do .v7b usava média com zeros nas bordas (conta um "ha" a mais:
1:39 tem 2 lá e 1 na lib), e com 1 a `Distancia` prefere a semente de som único, a mais cantada. Decisão do usuário
(2026-12-03): fica como está (v33c, risada no lugar certo, ainda cantada) por ora.

## 4c. MOSS-TTS v1.5 com a curva do ator (2026-12-08, não adotado)

**Problema:** na escuta cega_v48 o MOSS-TTS acertou as pausas, mas a intensidade não cai na palavra/sílaba do ator.
**Ideia:** ensinar o MOSS a seguir uma curva de tom e volume por quadro de 80 ms, como o v12 do OmniVoice; na geração
entra a curva do ator, alinhada pela duração pedida (`tokens`). Scripts e cuidados: [scripts/treino/moss](../scripts/treino/moss/README.md).

**Treino:** modelo congelado em bf16; LoRA r16 escrito à mão em q/k/v/o do transformer global (12,5 M pesos) +
codificador da curva (3 → 256 → 2560, saída começa em zero) somado à entrada de cada quadro; 20% das amostras sem
curva. 4193 pares (138 de avaliação) das falas da dublagem brasileira já recortadas para o OmniVoice (1–8 s, fim limpo,
resíduo ≤ −10 dB, referência de outra fala da mesma voz). 3000 passos × 4, 1,22 h, 1,26 s/passo, pico 10,5 GiB (a GPU
inteira: descarregue o resto). Checkpointing do MOSS desligado (dá gradiente NaN).

| Passo | Avaliação com curva | sem curva |
|---|---|---|
| 0 | 4,968 | 4,968 |
| 1000 | 4,852 | 4,838 |
| 2000 | 4,820 | 4,817 |
| 3000 | 4,815 | 4,815 |

**Geração v50** (mesmas 5 falas e 8 sementes da cega_v48, referência da lib, juiz; médias só das aprovadas):

| Braço | Aprovadas | r tom / volume contra o ator | r(dB) por palavra (4 falas) |
|---|---|---|---|
| LoRA + curva do ator | 23/40 | 0,49 / 0,48 | 0,15 |
| só o LoRA | 28/40 | 0,55 / 0,59 | 0,23 |
| MOSS sem treino | 19/40 | 0,60 / 0,52 | 0,20 |
| OmniVoice v14 (escolhida de cada fala) | — | 0,80 / 0,73 | — |

**Resultado:** o modelo aprendeu a ignorar a curva (a perda com e sem ela é a mesma) e a voz com a curva segue o ator
um pouco menos. O LoRA sozinho só aprova mais vozes. Sem página de escuta: os números não dão motivo para ouvir.
Pontos em `dados/treinos/moss/v1-curva-ator/pontos` (passos 1000, 2000 e 3000, 143 MB cada com o estado do otimizador).

**Teste do sinal (v2-so-curva, 2026-12-08):** LoRA do passo 3000 congelado, codificador novo, só ele aprende
(400 passos × 4, lr 3e-3, sempre com curva; 11 min, pico 9,9 GiB). Avaliação (80 pares) com a curva certa × sem curva
× curva de outra fala esticada: antes 4,8151 nas três; passo 200 4,997 / 4,815 / 5,063 (o codificador ainda atrapalha);
passo 400 4,824 / 4,815 / 4,830. A curva certa fica só 0,006 abaixo da errada e nunca abaixo de sem curva.
**Conclusão:** somar a curva à entrada de cada quadro não dá ao MOSS informação que ele aproveite; paramos de
insistir no MOSS para a ênfase por esse caminho. `treinar.py --so-curva --partir --dados` refaz o teste.

## 4d. gemma3 12B com LoRA da intenção (v1-ironia-mistral, 2026-12-08)

**Problema:** o Mistral Medium 3.5 128B acerta melhor a intenção (ironia, sarcasmo, deboche, provocação), mas roda
camada a camada do disco, 6–8 s por fala; o gemma3 do Ollama é rápido e erra mais. **Ideia:** o gemma3 aprende a
imitar as chances do Mistral. Pesos completos pela cópia aberta `unsloth/gemma-3-12b-it` (OK do usuário), cópia em 4 bits
(nf4, 7,3 GB). Scripts e cuidados: [scripts/treino/gemma3](../scripts/treino/gemma3/README.md).

**Treino:** QLoRA r16 nas camadas de texto (65,5 M pesos), pedido igual ao do Ollama (`intencao_formato.py`), perda KL
entre a chance dos dígitos 1–6 e a do Mistral. 1463 falas de Malcolm E01–E04 rotuladas pelo Mistral (as 50 da marcar2 e
±15 s em volta ficaram fora); 1324 treino, 139 avaliação. 2 épocas, 331 passos × 8 falas, 2,77 h, pico 8,9 GiB.

| Passo | KL | acerto do rótulo do Mistral | AUC não literal (139 falas) |
|---|---|---|---|
| 0 | 3,00 | 50% | 0,82 |
| 110 | 0,44 | 74% | 0,89 |
| 220 | 0,25 | 81% | 0,90 |
| 331 | 0,22 | 84% | 0,92 |

**Régua de fora** (`auc_intencao.py`; nota = 1 − p(sincero); as 40 marcas do usuário foram apagadas em 2026-12-14 e
hoje o script mede só o MUStARD++):

| Modelo | MUStARD++ (120, outras séries) | 40 marcas do usuário | corte 0,2: não literais achadas / sinceras marcadas | s/fala |
|---|---|---|---|---|
| Mistral 128B | 0,86 | 0,84 | 12/16, 3 | 6–8 |
| gemma3 Ollama sem exemplo | 0,66 | 0,85 | 14/16, 11 | 0,65 |
| gemma3 Ollama, 7 exemplos | 0,79 | 0,77 | 9/16, 0 | 0,65 |
| gemma3 completo sem LoRA | 0,68 | 0,82 | 12/16, 6 | 1,3 |
| **gemma3 + LoRA passo 331** | 0,78 | **0,91** | **12/16, 2** | 1,6 |
| gemma3 + LoRA passo 220 | 0,77 | 0,92 | 12/16, 2 | 1,6 |

**Resultado:** nas marcas do usuário (mesma série do treino, falas de fora) o LoRA passa o Mistral, com menos sinceras
marcadas por engano; no MUStARD++ (Big Bang, Friends…) sobe de 0,68 para 0,78 mas fica abaixo do Mistral: aprendeu
bem o Malcolm, menos as outras séries. Pontos em `dados/treinos/gemma3/v1-ironia-mistral/pontos` (250 MB cada).
**No Ollama (2026-12-09):** juntado e convertido em GGUF Q4_K_M (`juntar.py`, llama.cpp b13084), criado como
`gemma3-intencao` ao lado do `gemma3:12b`: MUStARD++ 0,79, marcas 0,92 (13/16, 3 sinceras), 0,51 s por fala, os
mesmos números da versão transformers. Na lib (2026-12-09): `IAnalisadorIntencao` e o comando `intencao`, desligado por padrão; pelos 4 episódios do
Malcolm, AUC 0,93 nas marcas, 0,97 s por frase, corte padrão 0,4 (ver `docs/modelos.md`).
**Na tradução da dublagem (2026-12-09): não adotado.** Passar a intenção ao jeito falado mudou 34 de 55 falas irônicas
sem tocar nas literais, mas na leitura cega o usuário preferiu a tradução sem a intenção em 9 de 10: a ironia em inglês
vem de dizer o literal com o tom, e a tradução direta já a mantém; a reescrita "explica" ou muda o sentido. A única
escolhida com a intenção ("Yeah, you can't take it that seriously." → "Ah, não precisa levar tão a sério, não.") só
trocou o registro, sem mudar o que se diz. A intenção serve para medir e orientar a voz, não para reescrever o texto.

### v2-nemotron: mais falas, de mais séries (2026-12-13)

**Problema:** o v1 aprendeu bem o Malcolm e menos as outras séries (MUStARD++ 0,79 contra 0,86 do Mistral). **Ideia:**
mais falas, de mais títulos. O Mistral foi apagado em 2026-12-11; os rótulos novos vieram do
`nvidia/nemotron-3-ultra-550b-a55b` pela API gratuita do build.nvidia.com, com o OK do usuário. Só o texto das legendas
em inglês saiu da máquina, nada de áudio.

**Quem rotula** (MUStARD++, 120 falas, mesmo pedido; 2026-12-13): Kimi K3.1 Pro 0,925; Inkling 2 Small 0,894 (117
falas); Nemotron 3 Ultra com raciocínio 0,867 e sem 0,852; Nemotron 3.5 Super 0,827; Lightning 0,738; Laguna XS 0,645.
O Kimi é o melhor, mas saiu do ar (404) durante a rodada; usamos o Ultra com raciocínio.

**Dados:** 4.758 falas (How I Met Your Mother 2.500, Spider-Noir 1.000, Quarteto Fantástico 600, Mortal Kombat 2 557,
Derry E00 101), lidas duas vezes, sem e com raciocínio; vale a segunda: 4.004 sinceras, 283 ironias, 270 sarcasmos, 140
deboches, 58 provocações, 3 "não sei". A leitura com raciocínio achou 7% de não sinceras entre as 3.937 que a primeira deu
como sinceras. Com as 1.463 do Mistral: 5.617 de treino e 604 de avaliação (10%, por crc32 do id). Scripts e rótulos em
`dados/testes/intencao/nvidia` e `rotulos_nvidia`.

**Treino:** a receita do v1, 2 épocas, 1.405 passos × 8 falas, pico 8,99 GiB; 25,5 s por passo com a GPU livre, até 45 s
com o computador em uso. No relógio, 13,1 h, fora uma pausa de 1,4 h.

| Passo | KL | acerto do rótulo do professor | AUC não literal (604 falas) | **MUStARD++ (120)** |
|---|---|---|---|---|
| 0 | 2,80 | 57% | 0,797 | — |
| 352 | 0,29 | 83% | 0,836 | 0,777 |
| 704 | 0,24 | 85% | 0,849 | 0,848 |
| 1056 | 0,24 | 82% | 0,875 | 0,873 |
| **1405** | **0,23** | 83% | **0,876** | **0,865** |

O ponto foi escolhido pela avaliação interna (KL), não pelo MUStARD++. Diferença do passo 1405 no MUStARD++ (bootstrap
pareado, 2.000 sorteios, 95%): +0,079 contra o v1 no Ollama (+0,028 a +0,133); +0,004 contra o Mistral (−0,055 a +0,058).

| MUStARD++, corte 0,5 | sarcásticas achadas | sinceras marcadas por engano |
|---|---|---|
| v1 no Ollama | 54/60 | 33/60 |
| **v2, passo 1405** | 46/60 | **10/60** |
| Mistral 128B | 53/60 | 22/60 |

**Resultado:** empata com o Mistral fora da série de treino, com menos sinceras marcadas por engano. **Fica como teste**
(`gemma3-intencao-v2` no Ollama, ao lado do v1); o padrão da lib não mudou: os termos da API gratuita da NVIDIA (versão de
2025-09-19) só permitem teste e avaliação, não produção. No Ollama
(2026-12-14, Q4_K_M): MUStARD++ 0,865, 50/60 sarcásticas e 17/60 sinceras no corte 0,5, 0,52 s por fala; contra o v1 no
Ollama, +0,079 (95%: +0,032 a +0,128).

**No Docker (2026-12-14):** contêiner `treino-gemma3`, 20 passos a 26,4 s e pico de 8,94 GiB, como no Windows;
`docker stop` gravou no passo 11 e saiu em 30 s, e `docker start` continuou do passo 11.

**Apagados (2026-12-14, OK do usuário):** a cópia dos pesos no D: (30 GB; fica a do volume `treino-gemma3-pesos`), o
ambiente `dados/gemma3/.venv` (trocado pelo contêiner), o `estado.pt` e os pontos 352 e 704 do v2. Ficam os pontos 1405 (o
escolhido) e 1056; refazer os outros = treinar de novo até o passo 704 (~6 h de GPU).

## 4e. Juiz automático da atuação (2026-12-10)

Pedido do usuário: melhorar a emoção sem ele precisar ouvir e marcar. Regra: o juiz aprende só com os pares DUAL (ator
EN + dublagem profissional PT); as marcas do usuário foram **prova**, nunca treino, e
foram apagadas em 2026-12-14, então os números abaixo não se refazem (cada consulta em
`dados/testes/regua/automatico/consultas_prova.md`). Thunderbolts e Malcolm E01 fora de tudo; Superman e Se Beber 3
fora do treino do juiz.

**O que passa do ator para a dublagem profissional** (`par_trocado.py`: par verdadeiro × a mesma fala EN com outra fala
do mesmo dublador de duração parecida; 8.311 pares de desenvolvimento, 909 do Superman; AUC 0,5 = acaso):

| Medida | AUC dev | AUC Superman | Mediana no par verdadeiro |
|---|---|---|---|
| r do volume (40 pontos) | 0,61 | 0,66 | 0,21 |
| r do volume por quinto da fala | 0,60 | 0,66 | 0,39 |
| pausas no mesmo lugar | 0,58 | 0,60 | — |
| r do tom (40 pontos) | 0,57 | 0,58 | **0,15** |
| r do tom por quinto | 0,55 | 0,55 | 0,26 |
| esforço/incl, HNR, tremor (relativos ao personagem) | 0,49–0,54 | 0,50–0,54 | — |
| tom médio da fala | 0,51 | 0,49 | — |

O dublador profissional segue a curva de tom do ator com r 0,15–0,26 (literatura DE/ES/FR: 0,23–0,25); nossas vozes
seguem com 0,51–0,59. A qualidade da voz do ator não passa para a dublagem: o v18 trata isso como experimento.

**Réguas nas marcas do usuário** (prova; página do v17 = 14 falas/55 vozes; pares = 24 únicos com letra e 30
"nenhuma atende"):

| Régua | Página v17: escolha (acaso 2,8/11) | Página v17: par a par | Pares com letra | Escolhida × melhor do "nenhuma atende" (pares) |
|---|---|---|---|---|
| Tom como a dublagem profissional real | 6/11 | 32/49 | 8/20 | 0,14 × 0,48 |
| Tom como o ator | 2/11 | 22/49 | 13/23 | 0,27 × 0,13 |
| Juiz v1 (curva prevista) | 2/11 | 17/49 | 14/23 | 0,55 × 0,56 |

Juntas, a régua da dublagem profissional fica em 40/69 (58%): os 65% da página não se confirmaram nos pares, e ela dá
nota alta ao que o usuário recusou. Nenhuma régua de curva acompanha o ouvido; o que ele julga parece estar na expressão
da voz. Emoção pelo emotion2vec (cosseno, probabilidades), HNR, jitter, shimmer e duração também ficaram no acaso na
página do v17 (`concordancia_pro.py`).

**Juiz v1** (`dados/treinos/juiz/v1`): ridge que prevê, do ator EN (tom, volume, pausas) e do texto PT (pontuação,
fronteiras, pergunta), a curva de tom e volume da dublagem profissional; nota = r com a previsão. Nos títulos de fora:
r com a dublagem real 0,32 (ator cru 0,17), AUC verdadeiro × trocado 0,58. **Reprovado** na prova (tabela acima).

**Emoção do ator → dublagem profissional** (emotion2vec+ large, 5 trechos por fala, `dados/treinos/juiz/v2/extrair.py`,
6 títulos/1.243 pares): probabilidades AUC 0,58; representação bruta 0,60; **relativa ao normal do personagem 0,64**,
o maior sinal medido: a emoção do ator passa para a dublagem. Base do v19 (vetor de atuação no lugar do rótulo).

**Juiz v2** (`dados/treinos/juiz/v2`): cabeça pequena (LayerNorm + 1024→64 por lado) sobre o emotion2vec relativo,
InfoNCE entre falas do mesmo título; 7.764 falas de treino. AUC no Superman e Se Beber 3: 0,62 (o cosseno sem cabeça
já dá 0,64). **Reprovado** na prova: página v17 6/11, par a par 30/49, pares 12/24, escolhas antigas 2/15 (acaso
4,8). O cosseno sem cabeça: 3/11, 23/49, 14/24, 5/15, mas é a única régua com "nenhuma atende" abaixo da escolhida
(0,11 × 0,16) e o v17 à frente na ordem das versões; vira a **medida de versão na média** (skill transferir-prosodia,
passo 4), não juiz de fala. Próximo passo dependente do usuário: página grande de marcação (~150 pares) para um juiz
que aprenda com ele, ou testar um medidor pronto (AutoPCP), ou ficar com a medida de versão.

## 5. Estimador de acústica

**Problema:** a voz dublada sai "seca e igual" mesmo quando o personagem fala por telefone ou numa sala com eco. A
solução antiga eram opções manuais (`--alto-falante`, `FiltroAltoFalante`); a proposta da auditoria de 2026-11-30 foi
trocar por um modelo que **estima o canal** da fala original.

**Como funciona:** CNN+GRU pequena (log-mel de 80 bandas a 24 kHz → 9 saídas; 1,25 M parâmetros): ganho em 5 bandas
(relativo a 300–1000 Hz), corte baixo e alto do aparelho, RT60 e nível da cauda da sala. Treino **autossupervisionado**:
vozes secas passam por canais sorteados (`canal.py`: equalização, telefone, alto-falante, sala, codec, ruído) e o modelo
aprende a devolver os parâmetros sorteados. Não precisa de rótulo nem de baixar nada (imagem do avaliador).

**Dados:** 4.821 vozes secas do cache do OmniVoice + 3.011 falas da dublagem profissional (4,55 h), preparadas por
`dados.py` em `F:\Projeto\transcritor-lib\dados\treinos\acustica` (fora do Git). Pares inglês × profissional e fundos reais da v2/v3: `preparar_v2.py` e `fundos_v3.py`.

| Versão | Mudança | Treino | Resultado | Destino |
|---|---|---|---|---|
| **v1** | só sintético | 30 mil passos, 46,8 min, pico 1.675 MiB | retido: bandas 1,5–2,8 dB, cortes 88%/97%; videochamada 5 de 5 falas, 1 de 110 alarmes falsos | **em uso** (só a detecção de aparelho, na mistura original) |
| v2 | metade passada pelo Demucs + concordância inglês × profissional (peso 0,5) | 15 mil passos, 41,0 min, 3.174 MiB | achatou: prevê quase o mesmo canal para todos | `modelos/acustica-v2` |
| v3 sala | sala e aparelho na mistura (90%) | 15 mil passos, 22,0 min, 1.675 MiB | 7 de 110 alarmes falsos; sala real não acompanha | `modelos/acustica-v3-sala` |
| v3 bandas | contraste InfoNCE (0,1) | 8 mil passos, 23,1 min, 3.174 MiB | perdeu a calibração (até 15,7 dB de erro) | `modelos/acustica-v3-bandas` |

Uso: 8–9 ms por fala em CPU, sem VRAM. Números completos em [modelos.md](modelos.md), "Estimador de acústica (Fase 1)".

**Lição:** o Demucs tira a reverberação junto com o fundo, então a sala não se mede na voz separada; e nenhuma versão
acompanhou o RT60 das cenas reais (0,75–0,98 s medidos no original contra 0,04–0,35 s previstos). Sala e bandas por
personagem continuam pela medida direta, não pelo estimador.

**Onde está:** v1 em `docker/dublador/acustica/modelo.pt` (Git, 5.161.798 bytes, SHA-256
`5d18373c7c60c62340f73d7c77b56e816a01fdffe74122937b55493528ce5b68`), entra na imagem do dublador. Pesos e métricas de
todas as versões em `modelos/acustica-v1`, `acustica-v2`, `acustica-v3-sala` e `acustica-v3-bandas` (Git; originais em
`F:\Projeto\transcritor-lib\dados\modelos\acustica` e cópia em `F:\Projeto\transcritor-lib\dados\modelos\backup`).

## 6. Whisper com LoRA de legendas

**Problema:** lacunas da transcrição em filmes. **Treino** (2026-11-26): LoRA r 32 (57,7 M pesos) com as legendas SDH
da 1ª metade de Mortal Kombat 2 + Malcolm E01–E03 (551 trechos, 83 min, 2 épocas, 24 min; pico de 4,05 GB).

**Resultado:** nos trechos com fala melhorou (episódio de fora 6,65% → 5,69%), mas **na lib inteira piorou** (episódio
8,79% → 9,99%, filme 9,49% → 15,38%), porque escreve interjeições nos trechos sem fala: no treino só viu trechos com
fala. Não adotado. Ficaram a imagem `transcritor/treino:whisper-lora` e o volume `transcritor-treino-hf` (large-v3
original); o modelo convertido para o Speaches foi apagado e o adaptador não foi guardado (refazer pelo README).

**Para tentar de novo:** trechos sem fala com texto vazio, 10–20 títulos, medir sempre na lib inteira.

**4º teste (2026-12-09, `dados/treinos/whisper/v2`):** + 25% de trechos sem fala com texto vazio e a 1ª metade do Derry
(lora3, com a SDH em inglês: o `preparar_episodios.sh` pegava a 1ª faixa "SDH" sem olhar a língua, corrigido). Nos
trechos melhorou (E04 7,96% → 7,21%, menos texto inventado), mas **na lib inteira piorou de novo**: E04 4,70% → 5,40%,
2ª metade do MK2 6,36% → 6,93%, 2ª metade do Derry 12,29% → 16,49%. Combinar original e LoRA pela confiança também não
ganhou do LoRA sozinho (`combinar.py`). Não adotado. Adaptadores e o convertido apagados em 2026-12-10 com o OK do
usuário (ficam os pares e os logs em `dados/treinos/whisper/v2`); a cópia no volume do Speaches também foi apagada.

## 7. Onde fica cada coisa

| O quê | Onde | No Git? | Se perder |
|---|---|---|---|
| Scripts de treino e medida | `scripts/treino/`, `scripts/medir/` | sim | — |
| Pesos em uso (acústica v1, emoção v4) | `docker/dublador/acustica/`, `modelos/emocao-v4/` | sim |  — |
| Pesos não adotados (acústica v2, v3 sala, v3 bandas) e métricas de todas | `modelos/acustica-*/` | sim | — |
| Recortes e etiquetas da emoção | `F:\Projeto\transcritor-lib\dados\treinos\omnivoice\base-v1-v4` | não (mídia) | refazer do `dados/videos` (~1 h de preparo, pico 5,02 GB) |
| Recortes da acústica | `F:\Projeto\transcritor-lib\dados\treinos\acustica` | não (mídia) | `dados.py` |
| Cada treino (dados preparados, pontos salvos, bancadas, logs) | `dados\treinos\<motor>\<versão>` (`omnivoice\v7` … `v15`, `moss\v1-curva-ator`, `deteccao\risada`, `deteccao\pergunta`); índice com o resultado de cada versão em `dados\treinos\LEIAME.md` | não | refazer pelos scripts de `scripts/treino/<motor>` |
| Medidas de validação e teste | `F:\Projeto\transcritor-lib\dados\conjuntos\referencias` | não | `scripts/medir`, `validar*.py` |
| Bases baixadas (OmniVoice, Whisper) | volumes Docker `transcritor-dublador-hf`, `transcritor-treino-hf` | não | baixam de novo |
| Títulos DUAL | `dados/videos` | não | **não se recriam: guardar fora** |

Todos os pesos treinados (~65 MB) estão em `modelos/` (README e `SHA256SUMS.txt`) e no `docker/dublador/acustica`, no
Git e no GitHub; `F:\Projeto\transcritor-lib\dados\modelos\backup` continua como cópia. Fora do Git, o que não se recria são só os títulos DUAL: copie `dados/videos` para um HD externo ou nuvem.

**Restaurar num clone limpo:** `.\scripts\preparar-ambiente.ps1` constrói a imagem do dublador (com a acústica v1) e
copia o adaptador de emoção para o volume. Conferir com `docker logs dublador` ("Adaptador de emoção …").

## 8. Registrar um treino novo

1. Antes: dizer o problema, a base, os dados, o conjunto de teste que fica de fora e se cabe nos 12 GB.
2. Durante: anotar passos, tempo, pico de VRAM; salvar métricas junto com os pesos.
3. Depois: números em [modelos.md](modelos.md), linha na tabela da seção 1 e na seção 3 deste arquivo, SHA-256 dos pesos.
4. Adotado: pesos pequenos no Git (`modelos/<nome>/` com README e SHA-256) e cópia no `preparar-ambiente.ps1`.
   Não adotado: pesos em `modelos/<nome>/` também (são pequenos), motivo registrado aqui.
