"""O mesmo ar, só de 2 a 4 kHz, no PCM de 8 kHz que a lib já tem; em TODAS as falas. Validação por temporada."""
from combinar import *
from concurrent.futures import ProcessPoolExecutor
def ar(x):
    x=x.astype(float)/32768; q=80; W=320; n=(len(x)-W)//q+1
    if n<10: return np.nan
    F=x[np.arange(W)[None]+q*np.arange(n)[:,None]]; d=10*np.log10((F**2).mean(1)+1e-12); F=F[d>=d.max()-20]
    P=np.abs(np.fft.rfft(F*np.hanning(W),axis=1))**2; w=np.fft.rfftfreq(W,1/8000); return float(np.median(10*np.log10((P[:,w>=2000].sum(1)+1e-12)/(P[:,(w>=80)&(w<1000)].sum(1)+1e-12))))
def um(e):
    x=np.fromfile(f'pcm/{e}.pcm',np.int16); return [(i,ar(x[int(L[i]['a']*8000):int(L[i]['z']*8000)])) for i in np.where(ep==e)[0]]
if __name__=='__main__':
    A=np.full(len(L),np.nan)
    with ProcessPoolExecutor(8) as p:
        for r in p.map(um,sorted(set(ep))):
            for i,v in r: A[i]=v
    np.save('ar8.npy',A); B=A.copy()
    for e in set(ep): B[ep==e]-=np.nanmedian(A[(ep==e)&(tipo=='normal')])
    b=np.where(np.isnan(B[s]),0,B[s]); f=R[s,2]; print('AUC ar 2-4k %.3f'%auc(b,y))
    for n,Z in (('frac',f[:,None]),('frac+ar',np.c_[f,b]),('frac+ar+hnr',np.c_[f,b,X(R[s],[4])]),('frac+ar+hnr+nivel',np.c_[f,b,X(R[s],[4,0])])):
        sc=np.zeros(len(s))
        for t in set(temp): q=temp==t; sc[q]=treina(Z[~q],y[~q])[0](Z[q])
        print(f'{n:20} AUC {auc(sc,y):.3f}',' '.join(f'falsos {100*g:.1f}%: {round(acha(sc,y,g)*y.sum())}/{y.sum()}' for g in(.01,.02,.03,.045,.065,.09,.15)),np.round(treina(Z,y)[1],3))
    print('regras simples: frac - ar/K < corte')
    for K in(20,30,40,50,60,80):
        sc=-(f-b/K); print(K,'AUC %.3f'%auc(sc,y),' '.join(f'{100*g:.1f}%: {round(acha(sc,y,g)*y.sum())} (corte {-np.quantile(sc[~y],1-g):.2f})' for g in(.01,.02,.03,.045,.065,.09)))
