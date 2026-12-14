import json,numpy as np,collections,sys
sys.stdout.reconfigure(encoding='utf-8')
L=json.load(open('lista.json',encoding='utf-8')); M=np.full((len(L),6),np.nan)
for l in open('medidas.tsv'):
    p=l.rstrip('\n').split('\t')
    if len(p)>1: M[int(p[0])]=[float(v) for v in p[1:]]
N=['nivel','tom','frac','incl','hnr','trem']; tipo=np.array([q['tipo'] for q in L]); ep=np.array([q['ep'] for q in L]); R=M.copy()
for e in set(ep):
    q=ep==e
    for j in(0,1,3,4,5): R[q,j]-=np.nanmedian(M[q&(tipo=='normal'),j])
ok=~np.isnan(M[:,0])&~np.isnan(M[:,2])
def auc(s,y): r=np.argsort(np.argsort(s))+1; n=y.sum(); return (r[y].sum()-n*(n+1)/2)/(n*(~y).sum())
if __name__=='__main__':
    for t in('normal','suss','baixo'):
        q=ok&(tipo==t); print(t,q.sum()); 
        for j,n in enumerate(N): print('  ',n,np.round(np.nanpercentile(R[q,j],[5,25,50,75,95]),2),'nulos %.2f'%np.isnan(R[q,j]).mean())
    s=ok&(tipo!='baixo'); y=tipo[s]=='suss'
    for j,n in enumerate(N): v=R[s,j]; v=np.where(np.isnan(v),np.nanmedian(v),v); print(n,'AUC %.3f'%auc(v,y))
    f=R[:,2]; 
    for c in(.2,.3,.4,.5): print('corte frac',c,'acha %.0f%% falsos %.2f%%'%(100*(f[s][y]<c).mean(),100*(f[s][~y]<c).mean()))
    for dn in(-6,-8,-10):
        for c in(.5,.6,.7,.8): g=(R[s,0]<=dn)&(f[s]<c); print('nivel',dn,'frac<',c,'acha %.0f%% falsos %.2f%%'%(100*g[y].mean(),100*g[~y].mean()))
    for i in np.where(ok&(tipo=='suss'))[0]: print(L[i]['ep'],' '.join(f'{n}{R[i,j]:.2f}' for j,n in enumerate(N)),L[i]['txt'][:40])
