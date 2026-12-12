"""Formato do pedido de intenção (o mesmo do classificador do Mistral 128B): sistema, conversa e resposta de um dígito.
Usado por intencao_exemplos.py (Ollama) e pelo treino do LoRA do gemma3 (scripts/treino/gemma3)."""

INTENCOES = ["sincero", "ironia", "sarcasmo", "deboche", "provocacao", "nao_sei"]
SISTEMA = """Você analisa a intenção de uma fala de série em inglês, para orientar a dublagem em português.
Não analise a frase isolada: use a conversa dada (o que aconteceu antes, quem fala, a que a fala reage). Você só tem o
texto, não a voz. Palavras positivas não bastam para dizer ironia; palavra agressiva não basta para dizer provocação.
Intenções:
1 sincero: diz o que pensa ou sente (pode ter qualquer emoção). A maioria das falas de uma série é sincera.
2 ironia: o sentido literal é diferente da intenção (crítica ou humor, leve ou sutil); nem toda brincadeira é ironia.
3 sarcasmo: ironia mordaz para criticar, ferir ou expor; pode ser dito com calma.
4 deboche: ridicularizar, menosprezar, zombar (desprezo, superioridade, imitação), sem precisar de contradição literal.
5 provocacao: instigar, desafiar, incomodar para provocar reação; pergunta ou fala firme não é provocação por si só.
6 nao_sei: o contexto não basta ou há interpretações igualmente plausíveis.
Responda só com o número da intenção principal."""


def usuario(it, viz=None):
    conv = it["conversa"]
    if viz is not None:  # exemplos: só as vizinhas, para o pedido não crescer demais
        k = next(i for i, l in enumerate(conv) if l.get("esta"))
        conv = conv[max(0, k - viz):k + viz + 1]
    linhas = [("→ " if l.get("esta") else "  ") + f"[{l['inicio_global']:.1f}s] " + (f"{l['falante']}: " if l.get("falante") else "") + l["texto"] for l in conv]
    return (f"Conversa (a fala analisada tem →; quem fala: {it.get('quem') or 'não identificado'}):\n" + "\n".join(linhas) +
            f"\n\nFala analisada: \"{it['texto']}\"\nQual o número da intenção principal?")
