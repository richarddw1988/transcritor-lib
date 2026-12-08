"""Peças do LoRA do MOSS-TTS-Local-Transformer-v1.5 com a curva de tom e volume (treinar.py e o gerador de teste
.claude/skills/transferir-prosodia/scripts/moss_gerar.py usam as mesmas): LoRA escrito à mão (sem peft) nas projeções de
atenção do transformer global e o codificador da curva, somado à entrada nas linhas do áudio (um quadro a cada 80 ms).
Curva por quadro: tom em semitons acima do normal da voz / 12, volume em dB relativo à fala / 12 e presença de tom
(como curvas.py do OmniVoice, v12)."""
import json
import math
import os

import numpy as np
import torch
import torch.nn as nn

ALVOS = ("q_proj", "k_proj", "v_proj", "o_proj")


class LoRA(nn.Module):
    def __init__(self, base: nn.Linear, r: int, alfa: float | None = None):
        super().__init__()
        self.base, self.esc = base, (alfa or 2 * r) / r
        dev = base.weight.device
        self.a = nn.Parameter(torch.randn(r, base.in_features, device=dev) / math.sqrt(base.in_features))
        self.b = nn.Parameter(torch.zeros(base.out_features, r, device=dev))

    def forward(self, x):
        return self.base(x) + (x.float() @ self.a.t() @ self.b.t() * self.esc).to(x.dtype)


def aplicar_lora(modelo, r: int) -> dict[str, LoRA]:
    """Troca as projeções de atenção das camadas do transformer global por LoRA; devolve {nome: módulo}."""
    novos = {}
    for k, camada in enumerate(modelo.transformer.layers):
        for nome_m, m in list(camada.named_modules()):
            for a in ALVOS:
                if hasattr(m, a) and isinstance(getattr(m, a), nn.Linear):
                    lora = LoRA(getattr(m, a), r)
                    setattr(m, a, lora)
                    novos[f"layers.{k}.{nome_m}.{a}"] = lora
    return novos


class Codificador(nn.Module):
    def __init__(self, oculto: int, entradas: int = 3, meio: int = 256):
        super().__init__()
        self.rede = nn.Sequential(nn.Linear(entradas, meio), nn.GELU(), nn.Linear(meio, oculto))
        nn.init.zeros_(self.rede[2].weight)
        nn.init.zeros_(self.rede[2].bias)

    def forward(self, curva):
        return self.rede(curva)


def curva_quadros(st, db, n: int) -> torch.Tensor:
    """Curva de 40 ms (listas com None) para n quadros de 80 ms: [n, 3] (tom/12, volume/12, presença de tom)."""
    st = np.array([np.nan if v is None else v for v in st], float)
    db = np.array([np.nan if v is None else v for v in db], float)
    x40, xn = np.linspace(0, 1, len(db)), np.linspace(0, 1, n)
    pres = np.interp(xn, x40, (~np.isnan(st)).astype(float))
    return torch.tensor(np.stack([np.interp(xn, x40, np.nan_to_num(st)) / 12,
                                  np.interp(xn, x40, np.nan_to_num(db)) / 12, pres], 1), dtype=torch.float32)


def salvar(pasta: str, loras: dict[str, LoRA], codificador: Codificador, config: dict, extra: dict | None = None):
    os.makedirs(pasta, exist_ok=True)
    estado = {f"{k}.a": v.a.detach().cpu() for k, v in loras.items()} | {f"{k}.b": v.b.detach().cpu() for k, v in loras.items()}
    torch.save({"lora": estado, "codificador": codificador.state_dict(), **(extra or {})}, os.path.join(pasta, "pesos.pt"))
    json.dump(config, open(os.path.join(pasta, "config.json"), "w", encoding="utf-8"), ensure_ascii=False, indent=1)


def carregar(pasta: str, modelo) -> Codificador:
    """Aplica o LoRA salvo ao modelo (já na GPU) e devolve o codificador da curva."""
    cfg = json.load(open(os.path.join(pasta, "config.json"), encoding="utf-8"))
    pesos = torch.load(os.path.join(pasta, "pesos.pt"), map_location="cpu")
    loras = aplicar_lora(modelo, cfg["rank"])
    for k, v in loras.items():
        v.a.data.copy_(pesos["lora"][f"{k}.a"]); v.b.data.copy_(pesos["lora"][f"{k}.b"])
    oculto = modelo.transformer.layers[0].self_attn.q_proj.base.in_features
    cod = Codificador(oculto).to(modelo.device)
    cod.load_state_dict(pesos["codificador"])
    return cod.eval()
