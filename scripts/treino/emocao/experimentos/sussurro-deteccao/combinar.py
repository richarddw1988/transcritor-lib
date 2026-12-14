from analisar import *
from scipy.optimize import minimize
s=np.where(ok&(tipo!='baixo'))[0]; y=tipo[s]=='suss'; temp=np.array([e[:3] for e in ep])[s]
def X(R,c):
    Z=R[:,c].copy()
    for j,k in enumerate(c):
        if k==4: Z[np.isnan(Z[:,j]),j]=-5.0   # sem nenhum quadro com tom: tão soprosa quanto o limite
        Z[np.isnan(Z[:,j]),j]=0
    return Z
def treina(Z,y):
    m,d=Z.mean(0),Z.std(0); A=np.c_[(Z-m)/d,np.ones(len(Z))]; w=np.where(y,.5/y.sum(),.5/(~y).sum())
    f=lambda b:(w*np.logaddexp(0,-np.where(y,1,-1)*(A@b))).sum()+1e-3*(b[:-1]**2).sum()
    b=minimize(f,np.zeros(A.shape[1])).x; return lambda Q:np.c_[(Q-m)/d,np.ones(len(Q))]@b,np.r_[b[:-1]/d,b[-1]-(b[:-1]*m/d).sum()]
def acha(sc,y,fp): c=np.quantile(sc[~y],1-fp); return (sc[y]>c).mean()
C={'frac':[2],'frac+nivel':[2,0],'frac+hnr':[2,4],'frac+hnr+nivel':[2,4,0],'frac+hnr+nivel+incl':[2,4,0,3],'hnr+nivel (sem frac)':[4,0]}
if __name__=='__main__':
    for n,c in C.items():
        Z=X(R[s],c); sc=np.zeros(len(s))
        for t in set(temp): q=temp==t; sc[q]=treina(Z[~q],y[~q])[0](Z[q])
        print(f'{n:24} AUC {auc(sc,y):.3f}',' '.join(f'falsos {100*f:.1f}%: acha {100*acha(sc,y,f):.0f}%' for f in(.01,.02,.045,.09,.15)),np.round(treina(Z,y)[1],3))
    print('régua: 1 falha = %.1f pontos'%(100/y.sum()))
