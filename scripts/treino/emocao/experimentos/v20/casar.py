"""v20, passo 4, CPU: escolhe a referência de cada sussurro. Nota = semelhança ECAPA sussurro x (candidata sussurrada pela lib),
normalizada pelos dois lados com vozes de outros títulos (s-norm). Erro estimado: a mesma conta com candidatas de outro título."""
import json,sys,numpy as np
sys.stdout.reconfigure(encoding='utf-8'); R='F:/Projeto/transcritor-lib/dados/treinos/omnivoice/'
L=json.load(open(R+'sussurro/contagem.json',encoding='utf-8'))['falas']; S=json.load(open('candidatas.json')); Z=np.load('emb.npz')
C=sorted({j for q in S for j in q['c']}); fam=lambda t:t.split('_s0')[0].rstrip('123')
W=np.stack([Z[f"suss/{q['k']}"] if f"suss/{q['k']}" in Z else Z[f"cand/{q['k']}"] for q in S]); tw=np.array([fam(L[q['k']]['t']) for q in S]); tc=np.array([fam(L[j]['t']) for j in C]); ix={j:n for n,j in enumerate(C)}
rng=np.random.default_rng(0)
for modo in('cand','candA'):
    M=W@np.stack([Z[f'{modo}/{j}'] for j in C]).T; fora=tw[:,None]!=tc[None]; m=np.ma.array(M,mask=~fora)
    N=((M-m.mean(1).data[:,None])/m.std(1).data[:,None]+(M-m.mean(0).data[None])/m.std(0).data[None])/2
    top=[];imp=[]
    for n,q in enumerate(S):
        if not q['c']: continue
        top.append(N[n,[ix[j] for j in q['c']]].max()); o=np.flatnonzero(fora[n]); imp+= [N[n,rng.choice(o,len(q['c']))].max() for _ in range(20)]
    top=np.array(top);imp=np.array(imp); print(modo,'mediana própria %.2f outro título %.2f'%(np.median(top),np.median(imp)),'| corte: aceitas / falsas esperadas',{c:(int((top>=c).sum()),round(float((imp>=c).mean()*len(top)),1)) for c in(1.5,2,2.5,3,3.5,4)})
    if modo=='candA': NA=N
np.save('nota.npy',NA); json.dump(C,open('ordem_cand.json','w'))
