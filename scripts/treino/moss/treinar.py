"""Treina o LoRA do MOSS-TTS-Local-Transformer-v1.5 com a curva de tom e volume (v1-curva-ator): modelo congelado em bf16,
LoRA (lora_curva.py) só na atenção do transformer global e o codificador da curva somado à entrada nos quadros do áudio.
Cada amostra imita o pedido da dublagem: referência = outra fala da mesma voz, alvo = fala da dublagem brasileira com a
própria curva (na geração entra a curva do ator). 20% das amostras vão sem curva (zeros), para o modelo continuar
falando bem sem ela. O pedido leva a duração (tokens = quadros do alvo), como na geração com a curva, que
precisa da duração para alinhar a curva do ator. Sem checkpointing (no MOSS v1.5 dá gradiente NaN): falas até 8 s, linhas até MAX_LINHAS.
Grava pontos/passo-N (pesos.pt com o estado do otimizador para retomar, config.json) e a perda de avaliação com e sem a
curva (se a curva ajuda, "com" fica abaixo de "sem").
  dados/moss-tts/.venv/Scripts/python scripts/treino/moss/treinar.py <pasta do treino> [--passos 3000] [--acumular 4]
      [--rank 16] [--lr 1e-4] [--lr-curva 1e-3] [--sem-curva 0.2] [--guardar 1000] [--retomar pontos/passo-N] [--teste 20]
<pasta do treino>: dados/ (preparar.py), pontos/, logs/.
Teste do sinal (v2-so-curva): --so-curva --partir <v1>/pontos/passo-3000 --dados <v1>/dados: só o codificador aprende;
a avaliação traz também a curva de outra fala (se o ganho vier da curva certa, "com" < "outra fala" ≈ "sem")."""
import argparse, json, math, os, random, sys, time

import numpy as np
import torch

AQUI = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, AQUI)
REPO = os.path.abspath(os.path.join(AQUI, "..", "..", "..", "dados", "moss-tts", "repo", "moss_tts_local_v1.5"))
sys.path.insert(0, os.path.join(REPO, "finetuning"))
from transformers import AutoModel, AutoProcessor  # noqa: E402
from sft import compute_supervised_loss_from_hidden  # noqa: E402
import lora_curva  # noqa: E402

MOD = "D:/Projetos/transcritor-dados/modelos/moss-tts"
MAX_LINHAS = 300

p = argparse.ArgumentParser()
p.add_argument("pasta")
p.add_argument("--passos", type=int, default=3000)
p.add_argument("--acumular", type=int, default=4)
p.add_argument("--rank", type=int, default=16)
p.add_argument("--lr", type=float, default=1e-4)
p.add_argument("--lr-curva", type=float, default=1e-3)
p.add_argument("--sem-curva", type=float, default=0.2)
p.add_argument("--guardar", type=int, default=1000)
p.add_argument("--retomar")
p.add_argument("--teste", type=int, default=0, help="só N passos, para medir memória e tempo")
p.add_argument("--so-curva", action="store_true", help="LoRA congelado: só o codificador da curva aprende")
p.add_argument("--partir", help="pontos/passo-N: carrega só o LoRA (codificador novo, otimizador novo)")
p.add_argument("--dados", help="pasta dados/ de outro treino (padrão: <pasta>/dados)")
a = p.parse_args()
torch.backends.cuda.enable_cudnn_sdp(False)
random.seed(0); torch.manual_seed(0)
log = open(os.path.join(a.pasta, "logs", "treinar.log"), "a", encoding="utf-8")


def anotar(msg):
    print(msg, flush=True); log.write(msg + "\n"); log.flush()


DADOS = a.dados or os.path.join(a.pasta, "dados")
pares = json.load(open(os.path.join(DADOS, "pares.json"), encoding="utf-8"))
codigos = {}


def cods(t):
    if t not in codigos:
        codigos[t] = torch.load(os.path.join(DADOS, "codigos", f"{t}.pt"))
    return codigos[t]


proc = AutoProcessor.from_pretrained(f"{MOD}/MOSS-TTS-Local-Transformer-v1.5", trust_remote_code=True,
                                     codec_path=f"{MOD}/MOSS-Audio-Tokenizer-v2", codec_weight_dtype="bf16")
proc.audio_tokenizer = None  # o codec não vai para a GPU: os códigos já vêm prontos


def amostra(par):
    c = cods(par["titulo"])
    alvo, ref = c[par["alvo"]].long(), c[par["ref"]].long()
    usr = proc.build_user_message(text=par["texto"], reference=[ref], tokens=int(alvo.shape[0]), language="Portuguese")
    prompt = proc([[usr]], mode="generation")
    conv = proc([[usr, proc.build_assistant_message(audio_codes_list=[alvo])]], mode="computing_loss")
    return conv["input_ids"][0], int(prompt["input_ids"][0].shape[0]), lora_curva.curva_quadros(par["st"], par["db"], int(alvo.shape[0]))


modelo = AutoModel.from_pretrained(f"{MOD}/MOSS-TTS-Local-Transformer-v1.5", trust_remote_code=True,
                                   attn_implementation="sdpa", dtype=torch.bfloat16).to("cuda")
for q in modelo.parameters():
    q.requires_grad_(False)
loras = lora_curva.aplicar_lora(modelo, a.rank)
oculto = modelo.transformer.layers[0].self_attn.q_proj.base.in_features
codificador = lora_curva.Codificador(oculto).cuda()
if a.partir:
    est = torch.load(os.path.join(a.partir, "pesos.pt"), map_location="cpu")
    for k, v in loras.items():
        v.a.data.copy_(est["lora"][f"{k}.a"]); v.b.data.copy_(est["lora"][f"{k}.b"])
p_lora = [q for m in loras.values() for q in (m.a, m.b)]
if a.so_curva:
    for q in p_lora:
        q.requires_grad_(False)
    p_lora = []
grupos = ([{"params": p_lora, "lr": a.lr}] if p_lora else []) + [{"params": codificador.parameters(), "lr": a.lr_curva}]
otim = torch.optim.AdamW(grupos, weight_decay=0.01)
total = a.teste or a.passos
aquec = min(100, total // 10)
agenda = torch.optim.lr_scheduler.LambdaLR(otim, lambda s: min(1.0, (s + 1) / max(1, aquec)) * 0.5 * (1 + math.cos(math.pi * min(1.0, s / total))))
inicio = 0
if a.retomar:
    est = torch.load(os.path.join(a.retomar, "pesos.pt"), map_location="cpu")
    for k, v in loras.items():
        v.a.data.copy_(est["lora"][f"{k}.a"]); v.b.data.copy_(est["lora"][f"{k}.b"])
    codificador.load_state_dict(est["codificador"])
    otim.load_state_dict(est["otimizador"]); agenda.load_state_dict(est["agenda"])
    inicio = est["passo"]
    anotar(f"retomado de {a.retomar} (passo {inicio})")
modelo.train()

treino = [q for q in pares if not q["aval"]]
aval = [q for q in pares if q["aval"]][:80]
anotar(f"{time.strftime('%F %T')} início: {len(treino)} pares de treino, {len(aval)} de avaliação, passos {total}, "
       f"acumular {a.acumular}, rank {a.rank}, lr {a.lr}/{a.lr_curva}, sem curva {a.sem_curva}, só curva {a.so_curva}, partir {a.partir}")


def perda_de(par, usar_curva=True, curva_de=None):
    ids, plen, curva = amostra(par)
    if curva_de is not None:  # curva de outra fala, esticada para esta: o ganho vem da curva certa?
        curva = lora_curva.curva_quadros(curva_de["st"], curva_de["db"], curva.shape[0])
    if ids.shape[0] > MAX_LINHAS:
        return None
    ids = ids.unsqueeze(0).to("cuda")
    entrada, rot = ids[:, :-1], ids[:, 1:].clone()
    rot[:, : plen - 1] = -100
    rot[..., 1:] = rot[..., 1:].masked_fill(rot[..., 1:] == modelo.config.audio_pad_token_id, -100)
    emb = modelo._build_inputs_embeds(entrada)
    ini = plen - 1
    k = min(curva.shape[0], emb.shape[1] - ini)
    if usar_curva:
        cond = codificador(curva[:k].to("cuda")).to(emb.dtype).unsqueeze(0)
        emb = torch.cat([emb[:, :ini], emb[:, ini:ini + k] + cond, emb[:, ini + k:]], 1)
    saida = modelo(inputs_embeds=emb, attention_mask=torch.ones(emb.shape[:2], dtype=torch.bool, device="cuda"),
                   use_cache=False, return_dict=True)
    return compute_supervised_loss_from_hidden(modelo, global_hidden_states=saida.last_hidden_state, labels=rot,
                                               channelwise_loss_weight=None)


def avaliar():
    modelo.eval()
    with torch.no_grad():
        com = [float(x) for x in (perda_de(q, True) for q in aval) if x is not None]
        sem = [float(x) for x in (perda_de(q, False) for q in aval) if x is not None]
        emb = [float(x) for x in (perda_de(q, True, aval[(i + 7) % len(aval)]) for i, q in enumerate(aval)) if x is not None]
    modelo.train()
    return round(float(np.mean(com)), 4), round(float(np.mean(sem)), 4), round(float(np.mean(emb)), 4)


if inicio == 0 and not a.teste:
    anotar(f"avaliação antes: com curva / sem curva / curva de outra fala = {avaliar()}")
ordem, pos, t0, soma, n_soma, pulados = [], 0, time.time(), 0.0, 0, 0
for passo in range(inicio, total):
    for _ in range(a.acumular):
        if pos >= len(ordem):
            ordem, pos = random.sample(treino, len(treino)), 0
        par = ordem[pos]; pos += 1
        perda = perda_de(par, random.random() >= a.sem_curva)
        if perda is None:
            pulados += 1; continue
        if not torch.isfinite(perda):
            anotar(f"passo {passo + 1}: perda não finita em {par['titulo']}:{par['alvo']}, pulada"); continue
        (perda / a.acumular).backward()
        soma += float(perda.detach()); n_soma += 1
    torch.nn.utils.clip_grad_norm_(p_lora + list(codificador.parameters()), 1.0)
    otim.step(); agenda.step(); otim.zero_grad(set_to_none=True)
    if (passo + 1) % 25 == 0 or a.teste:
        anotar(f"passo {passo + 1}/{total}: perda {soma / max(1, n_soma):.4f}, {(time.time() - t0) / (passo + 1 - inicio):.2f} s/passo, "
               f"pico {torch.cuda.max_memory_allocated() / 2**30:.2f} GiB, pulados {pulados}")
        soma, n_soma = 0.0, 0
    if not a.teste and ((passo + 1) % a.guardar == 0 or passo + 1 == total):
        com, sem, emb = avaliar()
        destino = os.path.join(a.pasta, "pontos", f"passo-{passo + 1}")
        lora_curva.salvar(destino, loras, codificador, {"rank": a.rank, "passo": passo + 1, "aval_com_curva": com, "aval_sem_curva": sem, "aval_curva_errada": emb,
                                                         "args": vars(a)},
                          {"otimizador": otim.state_dict(), "agenda": agenda.state_dict(), "passo": passo + 1})
        anotar(f"{time.strftime('%F %T')} passo {passo + 1}: avaliação com curva {com} / sem curva {sem} / curva de outra fala {emb}; salvo em {destino}")
anotar(f"{time.strftime('%F %T')} fim treinar ({(time.time() - t0) / 3600:.2f} h)")
