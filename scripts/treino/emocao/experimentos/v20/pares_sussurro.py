"""v20, passo 5, CPU: pares sussurro -> até 2 referências, pela média das notas s-norm (voz normal e voz sussurrada pela lib).
Validação: 1 em cada 8 sussurros, por hash. Grava pares_sussurro.json."""
import json,sys,hashlib,numpy as np
sys.stdout.reconfigure(encoding='utf-8'); R='F:/Projeto/transcritor-lib/dados/treinos/omnivoice/'
L=json.load(open(R+'sussurro/contagem.json',encoding='utf-8'))['falas']; S=json.load(open('candidatas.json')); Z=np.load('emb.npz'); C=sorted({j for q in S for j in q['c']}); ix={j:n for n,j in enumerate(C)}
fam=lambda t:t.split('_s0')[0].rstrip('123'); tw=np.array([fam(L[q['k']]['t']) for q in S]); tc=np.array([fam(L[j]['t']) for j in C]); fora=tw[:,None]!=tc[None]
W=np.stack([Z[f"suss/{q['k']}"] if f"suss/{q['k']}" in Z else Z[f"cand/{q['k']}"] for q in S]); rng=np.random.default_rng(0)
def nota(modo):
    M=W@np.stack([Z[f'{modo}/{j}'] for j in C]).T; m=np.ma.array(M,mask=~fora); return ((M-m.mean(1).data[:,None])/m.std(1).data[:,None]+(M-m.mean(0).data[None])/m.std(0).data[None])/2
N1,N2=nota('cand'),nota('candA')
for nome,N in(('normal',N1),('média',(N1+N2)/2),('0,7/0,3',.7*N1+.3*N2)):
    top=[N[n,[ix[j] for j in q['c']]].max() for n,q in enumerate(S) if q['c']]; imp=[N[n,rng.choice(np.flatnonzero(fora[n]),len(q['c']))].max() for n,q in enumerate(S) if q['c'] for _ in range(40)]
    top,imp=np.array(top),np.array(imp); print(nome,{c:(int((top>=c).sum()),round(float((imp>=c).mean()*len(top)),1)) for c in(2.25,2.5,2.75,3,3.25)})
N=(N1+N2)/2; CORTE=float(sys.argv[1]) if len(sys.argv)>1 else 2.75; P=[]
for n,q in enumerate(S):
    b=sorted(((float(N[n,ix[j]]),j) for j in q['c']),reverse=True)[:2]
    for s,j in b:
        if s>=CORTE: P.append(dict(k=q['k'],ref=j,nota=round(s,2),t=L[q['k']]['t'],i=L[q['k']]['i'],iref=L[j]['i'],aval=int(hashlib.md5(str(q['k']).encode()).hexdigest(),16)%8==0))
json.dump(P,open('pares_sussurro.json','w')); u={p['k'] for p in P}; from collections import Counter
print(len(P),'pares de',len(u),'sussurros, %.1f min'%(sum(L[k]['d'] for k in u)/60),'| avaliação',len({p['k'] for p in P if p['aval']}),'|',Counter(fam(L[k]['t']) for k in u).most_common())
