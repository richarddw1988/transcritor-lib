from combinar import *
A=np.load('ar8.npy'); B=A.copy()
for e in set(ep): B[ep==e]-=np.nanmedian(A[(ep==e)&(tipo=='normal')])
b=np.where(np.isnan(B[s]),0,B[s]); f=R[s,2]; par=np.array([int(t[1:])%2==0 for t in temp])
RG={'hoje f<0,2':f<.2}
for c in(-.05,0,.05): RG[f'f<ar/30+{c}']=f<b/30+c
for m in(.03,.05,.08): RG[f'f<max(ar/30;{m})']=f<np.maximum(b/30,m)
for n,g in RG.items(): print(f'{n:22}',' | '.join(f"{nome} acha {g[q&y].sum()}/{(q&y).sum()} falsos {g[q&~y].sum()}/{(q&~y).sum()} ({100*g[q&~y].mean():.1f}%)" for nome,q in(('todas',y|~y),('temp. pares',par),('ímpares',~par))))
