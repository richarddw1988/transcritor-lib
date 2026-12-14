"""LoRA do gemma3 12B (pesos completos, google/gemma-3-12b-it pela cópia unsloth/gemma-3-12b-it) para classificar a
intenção como modelos maiores: o Mistral Medium 3.5 128B (v1-ironia-mistral) e, desde o v2, também o Nemotron 3 Ultra
(dados/testes/intencao/rotulos_nvidia). Mesmo pedido do intencao_exemplos.py (.claude/skills/transferir-prosodia/
scripts/intencao_formato.py: sistema + conversa, resposta de um dígito) e, como alvo, a distribuição do professor nas 6
intenções (probs). A perda é a divergência KL entre a chance dos dígitos 1–6 no 1º token do gemma3 e a do professor.
Modelo em 4 bits (QLoRA, nf4), LoRA nas camadas do texto (q/k/v/o e MLP), checkpointing do Hugging Face, logits só do
último token. 10% das falas (por id) ficam para a avaliação.

  dados/gemma3/.venv/Scripts/python -X utf8 scripts/treino/gemma3/treinar_intencao.py <pasta do treino>
      [--epocas 2] [--acumular 8] [--rank 16] [--lr 1e-4] [--guardar 200] [--retomar] [--teste 20]
No Docker: ver README.md (contêiner treino-gemma3).
<pasta do treino>: grava pontos/passo-N (adaptador peft), logs/treinar.log, avaliacao.json (KL, acerto do rótulo
principal do professor e AUC do não literal = 1 − p(sincero) contra o dele) e, a cada 25 passos, estado.pt. Crie o
arquivo PAUSAR nessa pasta para soltar a GPU no próximo estado salvo; --retomar continua dele."""
import argparse, json, math, os, random, signal, sys, time, zlib

import numpy as np
import torch

AQUI = os.path.dirname(os.path.abspath(__file__))
RAIZ = os.path.abspath(os.path.join(AQUI, "..", "..", ".."))
sys.path.insert(0, os.path.join(RAIZ, ".claude", "skills", "transferir-prosodia", "scripts"))
from intencao_formato import INTENCOES, SISTEMA, usuario  # noqa: E402
from transformers import AutoModelForCausalLM, AutoTokenizer  # noqa: E402
from peft import LoraConfig, get_peft_model  # noqa: E402

MOD = os.environ.get("GEMMA3_PESOS", "D:/Projetos/transcritor-dados/modelos/gemma-3-12b-it")  # no contêiner: /pesos/gemma-3-12b-it
INT = os.environ.get("INTENCAO_DADOS", os.path.join(RAIZ, "dados", "testes", "intencao"))
CONJUNTOS = [("rotulos_mistral", "rotulos.json"), ("rotulos_nvidia", "rotulos_final.json")]  # Mistral 128B; Nemotron Ultra relido com raciocínio

p = argparse.ArgumentParser()
p.add_argument("pasta")
p.add_argument("--epocas", type=float, default=2)
p.add_argument("--acumular", type=int, default=8)
p.add_argument("--rank", type=int, default=16)
p.add_argument("--lr", type=float, default=1e-4)
p.add_argument("--guardar", type=int, default=200)
p.add_argument("--retomar", action="store_true", help="continua de <pasta>/estado.pt")
p.add_argument("--teste", type=int, default=0, help="só N passos, para medir memória e tempo")
a = p.parse_args()
os.makedirs(os.path.join(a.pasta, "logs"), exist_ok=True)
random.seed(0); torch.manual_seed(0)
log = open(os.path.join(a.pasta, "logs", "treinar.log"), "a", encoding="utf-8")


def anotar(msg):
    print(msg, flush=True); log.write(msg + "\n"); log.flush()


rot, itens = {}, []
for pasta, arq in CONJUNTOS:
    r = json.load(open(os.path.join(INT, pasta, arq), encoding="utf-8"))
    novos = [i for i in json.load(open(os.path.join(INT, pasta, "itens.json"), encoding="utf-8")) if i["id"] in r and "probs" in r[i["id"]]]
    assert not set(rot) & {i["id"] for i in novos}
    rot.update({i["id"]: r[i["id"]] for i in novos}); itens += novos
    anotar(f"{pasta}: {len(novos)} falas")
aval = [i for i in itens if zlib.crc32(i["id"].encode()) % 10 == 0]
treino = [i for i in itens if zlib.crc32(i["id"].encode()) % 10 != 0]

tok = AutoTokenizer.from_pretrained(MOD)
DIGITOS = [tok.encode(str(n), add_special_tokens=False) for n in range(1, 7)]
assert all(len(d) == 1 for d in DIGITOS), DIGITOS
DIGITOS = [d[0] for d in DIGITOS]


def entrada(it):
    msgs = [{"role": "system", "content": SISTEMA}, {"role": "user", "content": usuario(it)}]
    return tok.apply_chat_template(msgs, add_generation_prompt=True, return_tensors="pt", return_dict=True)["input_ids"]


def alvo(it):
    pr = rot[it["id"]]["probs"]
    q = torch.tensor([max(pr.get(n, 0.0), 1e-4) for n in INTENCOES])
    return q / q.sum()


# cópia já quantizada (nf4, gravada por quantizar.py): carregar o bf16 com quantização na hora passa de 20 GiB na placa
# e o Windows joga parte dos pesos na memória do sistema (cada passo levava 80–800 s)
modelo = AutoModelForCausalLM.from_pretrained(MOD + "-nf4", device_map={"": 0}, attn_implementation="sdpa")
# sem prepare_model_for_kbit_training: ele passa embeddings e normas para fp32 (+2 GiB e o pico ia a 20 GiB)
modelo.gradient_checkpointing_enable(gradient_checkpointing_kwargs={"use_reentrant": False})
modelo.enable_input_require_grads()
modelo.config.use_cache = False
modelo = get_peft_model(modelo, LoraConfig(
    r=a.rank, lora_alpha=2 * a.rank, lora_dropout=0.05, task_type="CAUSAL_LM",
    target_modules=r".*language_model.*\.(q_proj|k_proj|v_proj|o_proj|gate_proj|up_proj|down_proj)"))
torch.cuda.set_per_process_memory_fraction(11 / 12)
torch.cuda.reset_peak_memory_stats()
treinaveis = sum(q.numel() for q in modelo.parameters() if q.requires_grad)
otim = torch.optim.AdamW([q for q in modelo.parameters() if q.requires_grad], lr=a.lr, weight_decay=0.0)
total = a.teste or int(math.ceil(len(treino) * a.epocas / a.acumular))
aquec = min(30, total // 10)
agenda = torch.optim.lr_scheduler.LambdaLR(otim, lambda s: min(1.0, (s + 1) / max(1, aquec)) * 0.5 * (1 + math.cos(math.pi * min(1.0, s / total))))
anotar(f"{time.strftime('%F %T')} início: {len(treino)} falas de treino, {len(aval)} de avaliação, passos {total}, "
       f"acumular {a.acumular}, rank {a.rank}, lr {a.lr}, {treinaveis / 1e6:.1f} M pesos treináveis, "
       f"VRAM depois de carregar {torch.cuda.memory_allocated() / 2**30:.2f} GiB")


def probs(it):
    ids = entrada(it).to("cuda")
    lg = modelo(input_ids=ids, token_type_ids=torch.zeros_like(ids), logits_to_keep=1).logits[0, -1, DIGITOS].float()  # 0 = texto; só o último token
    return torch.log_softmax(lg, -1), ids.shape[1]


def avaliar(passo):
    modelo.eval()
    kl, acerto, nl_g, nl_m, saida = [], [], [], [], {}
    with torch.no_grad():
        for it in aval:
            lp, _ = probs(it)
            q = alvo(it).to(lp.device)
            kl.append(float((q * (q.log() - lp)).sum()))
            g = lp.exp().cpu().numpy()
            acerto.append(int(np.argmax(g)) == INTENCOES.index(rot[it["id"]]["intencao"]["principal"]))
            nl_g.append(1 - g[0]); nl_m.append(1 - float(q[0]))
            saida[it["id"]] = {n: round(float(x), 3) for n, x in zip(INTENCOES, g)}
    modelo.train()
    y = np.array(nl_m) >= 0.5  # não literal pelo Mistral
    auc = None
    if 0 < y.sum() < len(y):
        s = np.array(nl_g); pos, neg = s[y], s[~y]
        auc = round(float(((pos[:, None] > neg[None]).mean() + 0.5 * (pos[:, None] == neg[None]).mean())), 3)
    r = {"passo": passo, "kl": round(float(np.mean(kl)), 4), "acerto": round(float(np.mean(acerto)), 3), "auc_nao_literal": auc,
         "nao_literais_professor": int(y.sum()), "de": len(y)}
    arq = os.path.join(a.pasta, "avaliacao.json")
    todas = json.load(open(arq, encoding="utf-8")) if os.path.exists(arq) else []
    todas.append({**r, "probs": saida}); json.dump(todas, open(arq, "w", encoding="utf-8"), ensure_ascii=False, indent=1)
    return r


ESTADO = os.path.join(a.pasta, "estado.pt")
PAUSAS = [os.path.join(a.pasta, "PAUSAR")] + [x for x in [os.environ.get("ARQUIVO_PAUSAR")] if x]
parar = []
signal.signal(signal.SIGTERM, lambda *_: parar.append(1))  # docker stop: termina o passo, grava o estado e sai


def guardar_estado(feitos):
    """Pesos do LoRA, otimizador e ordem das falas, para o treino continuar de onde parou."""
    d = {"feitos": feitos, "total": total, "lora": {n: q.detach().cpu() for n, q in modelo.named_parameters() if q.requires_grad},
         "otim": otim.state_dict(), "agenda": agenda.state_dict(), "ordem": [i["id"] for i in ordem], "pos": pos_o, "random": random.getstate(),
         "torch": torch.get_rng_state(), "cuda": torch.cuda.get_rng_state()}
    torch.save(d, ESTADO + ".tmp"); os.replace(ESTADO + ".tmp", ESTADO)


ordem, pos_o, t0, soma, n_soma, maior, inicio = [], 0, time.time(), 0.0, 0, 0, 0
if a.retomar and os.path.exists(ESTADO):
    e = torch.load(ESTADO, map_location="cpu", weights_only=False)
    assert e["total"] == total, "os dados ou as opções mudaram desde o estado salvo"
    with torch.no_grad():
        for n, q in modelo.named_parameters():
            if q.requires_grad:
                q.copy_(e["lora"][n])
    otim.load_state_dict(e["otim"]); agenda.load_state_dict(e["agenda"])
    por_id = {i["id"]: i for i in treino}
    ordem, pos_o, inicio = [por_id[k] for k in e["ordem"]], e["pos"], e["feitos"]
    random.setstate(e["random"]); torch.set_rng_state(e["torch"]); torch.cuda.set_rng_state(e["cuda"])
    anotar(f"{time.strftime('%F %T')} retomado do passo {inicio}")
elif not a.teste:
    anotar(f"avaliação antes: {avaliar(0)}")
modelo.train()
t0 = time.time()
for passo in range(inicio, total):
    for _ in range(a.acumular):
        if pos_o >= len(ordem):
            ordem, pos_o = random.sample(treino, len(treino)), 0
        it = ordem[pos_o]; pos_o += 1
        lp, n = probs(it)
        maior = max(maior, n)
        q = alvo(it).to(lp.device)
        perda = (q * (q.log() - lp)).sum()
        (perda / a.acumular).backward()
        soma += float(perda.detach()); n_soma += 1
    torch.nn.utils.clip_grad_norm_([q for q in modelo.parameters() if q.requires_grad], 1.0)
    otim.step(); agenda.step(); otim.zero_grad(set_to_none=True)
    if (passo + 1) % 10 == 0 or a.teste:
        anotar(f"passo {passo + 1}/{total}: KL {soma / max(1, n_soma):.4f}, {(time.time() - t0) / (passo + 1 - inicio):.2f} s/passo, "
               f"pico {torch.cuda.max_memory_allocated() / 2**30:.2f} GiB, maior pedido {maior} tokens")
        soma, n_soma = 0.0, 0
    if parar:
        if not a.teste:
            guardar_estado(passo + 1)
        anotar(f"{time.strftime('%F %T')} parado no passo {passo + 1} (docker stop); continue com --retomar"); sys.exit(3)
    if not a.teste and (passo + 1) % 25 == 0:
        guardar_estado(passo + 1)
        if any(os.path.exists(x) for x in PAUSAS):  # outra sessão pediu a GPU: crie este arquivo
            anotar(f"{time.strftime('%F %T')} pausado no passo {passo + 1}; continue com --retomar"); sys.exit(3)
    if not a.teste and ((passo + 1) % a.guardar == 0 or passo + 1 == total):
        destino = os.path.join(a.pasta, "pontos", f"passo-{passo + 1}")
        modelo.save_pretrained(destino)
        anotar(f"{time.strftime('%F %T')} passo {passo + 1}: avaliação {avaliar(passo + 1)}; salvo em {destino}")
anotar(f"{time.strftime('%F %T')} fim treinar ({(time.time() - t0) / 3600:.2f} h)")
