# Escuta de dublagem: {N} trechos, duas versões

Anexo: `{ARQUIVO}.mp3`. Ouça o arquivo inteiro antes de responder.

## O que é
Trechos curtos de uma série de terror, dublados por computador do inglês para o português do Brasil, já com a música e os sons da cena. Cada trecho tem duas versões, A e B, em posição sorteada. Elas podem ser iguais.

Em cada trecho você ouve, nesta ordem:

1. um **bipe longo e agudo** (0,4 s): começa um trecho novo;
2. bipe curto, e o **ator** original em inglês;
3. bipe curto, e a **dublagem profissional** brasileira (pode usar outras palavras);
4. bipe curto, e a **voz do personagem**: outra fala dele na dublagem por computador, em tom normal, só para você conhecer a voz;
5. bipe curto, e a **versão A**;
6. bipe curto, e a **versão B**.

Os bipes só marcam o lugar: não fazem parte do som avaliado.

## Como avaliar
Julgue só a fala avaliada, a partir do segundo indicado na tabela. As outras falas do trecho são contexto. Preencha os campos **na ordem do formato**: primeiro o que você ouve, e `melhor` por último.

1. **ator_sussurra**: o ator sussurra a fala avaliada? Há falas sussurradas e falas normais nesta lista.
2. **som** de cada versão: `só ar` (nenhuma vibração da voz), `ar com vibração`, `crepitação` (voz grave e raspada) ou `voz plena`.
3. **ouvido**: escreva as palavras que você ouviu em cada versão. A tabela traz só o texto-alvo; uma versão pode dizer outra coisa. Não copie da tabela.
4. **texto_ok**: o que foi dito tem o sentido do texto-alvo e dá para entender tudo?
5. **mesma_pessoa**: poderia ser a pessoa da "voz do personagem"? Sussurrar ou gritar muda a voz de qualquer um.
6. **emocao_ok**: a emoção combina com a do ator na cena?
7. **defeitos**: o que está errado, com o segundo do mp3. Lista vazia se não houver.
8. **motivo** e **melhor**.

## Como escolher a melhor
- Primeiro vêm o texto certo e compreensível e a mesma pessoa. Uma versão que falha nisso perde para a que não falha.
- **Só quando o ator sussurra:** sopro sem rouquidão vence crepitação, e crepitação vence voz plena. Não prefira a voz plena por soar mais limpa.
- **Quando o ator não sussurra:** vence a que tem a emoção, o volume e o ritmo mais perto dos do ator. Sussurrar aí é defeito.
- `Igual`: você não ouve diferença que importe. É uma resposta tão boa quanto as outras; não procure microdiferenças.
- `Nenhuma`: nenhuma das duas serviria numa dublagem de verdade.

Se não ouvir um ponto com segurança, use `null` e diga em `motivo` o que impediu (por exemplo, música por cima).

## Tempos no mp3 (minuto:segundo)

{TABELA}

## Formato da resposta
Primeiro, um JSON: uma lista com um item para cada um dos {N} trechos, na ordem da tabela.

```json
[
  {
    "trecho": "01",
    "ator_sussurra": true|false|null,
    "som": {"A": "só ar|ar com vibração|crepitação|voz plena", "B": "só ar|ar com vibração|crepitação|voz plena"},
    "ouvido": {"A": "palavras ouvidas", "B": "palavras ouvidas"},
    "texto_ok": {"A": true|false|null, "B": true|false|null},
    "mesma_pessoa": {"A": true|false|null, "B": true|false|null},
    "emocao_ok": {"A": true|false|null, "B": true|false|null},
    "defeitos": [{"versao": "A|B", "segundo_mp3": "0:00.0", "descricao": "..."}],
    "motivo": "uma frase com o que você ouviu",
    "melhor": "A|B|Igual|Nenhuma"
  }
]
```

## Depois do JSON: o que melhorar
Responda ao JSON inteiro primeiro. Depois, fora dele, escreva em texto curto:

1. **O que falta para o resultado**: a fala dublada deve soar como a pessoa do personagem, com a emoção, o volume e o ritmo do ator, natural como na dublagem profissional. O que ainda separa as melhores versões disso?
2. **O que melhorar, em ordem de importância**: até 5 pontos. Em cada um, diga o trecho e a versão (A ou B), o que você ouviu e o que mudaria no som.
3. **Como você corrigiria**: se souber uma técnica para isso, descreva. Diga se é algo que você ouviu ou um palpite.
4. **O que já está bom** e não deve mudar.

Baseie tudo no que ouviu neste mp3. Não invente medidas nem dê nota a trecho que não ouviu bem.
