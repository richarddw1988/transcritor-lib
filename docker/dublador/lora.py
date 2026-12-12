"""LoRA pequeno para o OmniVoice (sem o pacote peft): usado no treino de emoção (scripts/treino/emocao/treinar.py) e no
servidor, que liga ou desliga o adaptador a cada pedido.

Cada Linear escolhido do LLM (Qwen3) vira Linear + B·A·(alpha/r), com A e B treináveis e o resto congelado.
"""

import json
import math
import os

import torch
import torch.nn as nn

ALVOS = ("q_proj", "k_proj", "v_proj", "o_proj", "gate_proj", "up_proj", "down_proj")


class LinearLora(nn.Module):
    def __init__(self, base: nn.Linear, r: int, alpha: float, dropout: float = 0.0):
        super().__init__()
        self.base = base
        self.r = r
        self.escala = alpha / r
        self.lora_a = nn.Parameter(torch.empty(r, base.in_features, dtype=torch.float32, device=base.weight.device))
        self.lora_b = nn.Parameter(torch.zeros(base.out_features, r, dtype=torch.float32, device=base.weight.device))
        nn.init.kaiming_uniform_(self.lora_a, a=math.sqrt(5))
        self.dropout = nn.Dropout(dropout) if dropout > 0 else nn.Identity()
        self.ativo = True

    def forward(self, x):
        saida = self.base(x)
        if not self.ativo:
            return saida
        delta = (self.dropout(x).to(self.lora_a.dtype) @ self.lora_a.t()) @ self.lora_b.t()
        return saida + (delta * self.escala).to(saida.dtype)


def aplicar(modelo: nn.Module, r: int, alpha: float, dropout: float = 0.0, alvos=ALVOS) -> list[str]:
    """Troca os Linear de nome em `alvos` dentro de modelo.llm por LinearLora. Devolve os nomes trocados."""
    trocados = []
    for nome, modulo in list(modelo.llm.named_modules()):
        for filho_nome, filho in list(modulo.named_children()):
            if filho_nome in alvos and isinstance(filho, nn.Linear):
                setattr(modulo, filho_nome, LinearLora(filho, r, alpha, dropout))
                trocados.append(f"{nome}.{filho_nome}" if nome else filho_nome)
    return trocados


def parametros(modelo: nn.Module) -> dict[str, torch.Tensor]:
    """Pesos treináveis do adaptador: os do LoRA e, no v12, os do codificador da curva (curva.py)."""
    return {n: p for n, p in modelo.named_parameters() if ".lora_" in n or n.startswith("lora_curva.")}


def ligar(modelo: nn.Module, ativo: bool) -> None:
    for m in modelo.modules():
        if isinstance(m, LinearLora):
            m.ativo = ativo
    if hasattr(modelo, "_curva_ativa"):
        modelo._curva_ativa = ativo


def salvar(modelo: nn.Module, pasta: str, info: dict) -> None:
    from safetensors.torch import save_file

    os.makedirs(pasta, exist_ok=True)
    save_file({n: p.detach().float().cpu().contiguous() for n, p in parametros(modelo).items()},
              os.path.join(pasta, "lora.safetensors"))
    with open(os.path.join(pasta, "lora.json"), "w", encoding="utf-8") as arq:
        json.dump(info, arq, ensure_ascii=False, indent=2)


def carregar(modelo: nn.Module, pasta: str) -> dict:
    """Aplica o adaptador salvo por `salvar` (mesmo r, alpha e alvos) e devolve o lora.json."""
    from safetensors.torch import load_file

    with open(os.path.join(pasta, "lora.json"), encoding="utf-8") as arq:
        info = json.load(arq)
    aplicar(modelo, info["r"], info["alpha"], 0.0, tuple(info.get("alvos", ALVOS)))
    if info.get("curvas"):  # adaptador v12: codificador da curva do ator
        import curva

        curva.instalar(modelo, int(info.get("entradas_curva", 3)))  # 6 no v13 (com o ritmo)
    pesos = load_file(os.path.join(pasta, "lora.safetensors"))
    faltando = set(parametros(modelo)) - set(pesos)
    if faltando:
        raise ValueError(f"adaptador sem {len(faltando)} pesos (ex.: {sorted(faltando)[0]})")
    dispositivo = next(modelo.parameters()).device
    modelo.load_state_dict({n: p.to(dispositivo) for n, p in pesos.items()}, strict=False)
    return info
