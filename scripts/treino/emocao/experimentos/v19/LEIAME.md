# v19 — vetor de atuação no lugar do rótulo (2026-12-10)

**Por quê:** nos pares DUAL, a emoção do ator pelo emotion2vec+ (relativa ao normal do personagem) é o que mais passa
para a dublagem profissional (AUC par verdadeiro × trocado 0,64; tom 0,57, volume 0,61, qualidade da voz no acaso).

**Desenho:** `emo_pca.py` reduz o emotion2vec+ do ator EN (5 trechos x 1024, menos o normal do personagem) a 8
componentes (95% da variância), divididos pelo desvio; vão no codificador da curva como 8 colunas + presença
(`curva.quadros(..., emo=)`, 19 entradas), um vetor por trecho interpolado entre os centros. `--emo-sem-rotulo`: nas
falas com vetor a instrução perde a emoção (fica a entrega: grito, sussurro). `--sem-emo 0.2`.

**Partida:** v17 (lora_r/passo-500, o padrão). O v18 (qualidade + vogal esticada) não passou o v17: mesma barreira
(65–68 de 90 contra 65), HNR das falas rouca/choro/desespero igual (11–16 dB; ator 4–11, profissional 5–6) e medida de
versão (cosseno emotion2vec médio) 0,09–0,10 contra 0,16 do v17 (14 falas; IC90 da diferença cruza o zero).

**Decisão:** sem juiz automático confiável (v1 e v2 reprovados nas marcas do usuário), o v19 é julgado pela barreira +
medida de versão + medidas informativas; a escuta do usuário é opcional. Padrão continua v17 até ele decidir.

**Na lib:** se adotado, a lib precisa do emotion2vec+ (≈1,2 GB, CPU) para o vetor do ator; não portado.
