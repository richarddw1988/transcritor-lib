"""Ar de 2-6 kHz, CPP e H1-H2 (16 kHz, canal central): melhoram a fração com tom? Amostra: todos os sussurros e 4.000 normais."""
import subprocess,random,os
from concurrent.futures import ThreadPoolExecutor
from combinar import *
import extrair_arq as ea
rng=random.Random(1); nor=rng.sample([int(i) for i in np.where(ok&(tipo=='normal'))[0]],4000); I=[int(i) for i in np.where(ok&(tipo=='suss'))[0]]+nor
def ext(e):
    o=f'pcm16/{e}.pcm'
    if not os.path.exists(o): subprocess.run(['ffmpeg','-v','error','-y','-i',ea.arq[e],'-map','0:a:0','-af','pan=mono|c0=FC','-ar','16000','-f','s16le',o],check=True)
def extra(x):
    x=x.astype(float)/32768; q=160; n=len(x)//q; d=10*np.log10((x[:n*q].reshape(n,q)**2).mean(1)+1e-12); on=np.where(d>d.max()-20)[0]; J=np.hanning(640); w=np.fft.rfftfreq(1024,1/16000); f=lambda P,a,b:P[(w>=a)&(w<b)].sum()+1e-12; ag=[];cp=[]
    for k in on:
        z=x[k*q:k*q+640]
        if len(z)<640: continue
        P=np.abs(np.fft.rfft(z*J,1024))**2; ag.append(10*np.log10(f(P,2000,6000)/f(P,80,1000))); c=np.fft.irfft(10*np.log10(P+1e-10)); r=np.arange(35,229); cp.append(c[r].max()-np.polyval(np.polyfit(r,c[r],1),r[c[r].argmax()]))
    return [np.median(ag),np.median(cp),d.max()] if ag else [np.nan]*3
if __name__=='__main__':
    with ThreadPoolExecutor(4) as p: list(p.map(ext,sorted({ep[i] for i in I})))
    A=np.array([extra(np.fromfile(f'pcm16/{ep[i]}.pcm',np.int16)[int(L[i]['a']*16000):int(L[i]['z']*16000)]) for i in I]); y=tipo[I]=='suss'; e=ep[I]; B=A.copy()
    for t in set(e): B[e==t]-=np.nanmedian(A[(e==t)&~y],axis=0)
    B=np.where(np.isnan(B),0,B); Z0=X(R[I],[2,4,0]); te=np.array([t[:3] for t in e]); print('AUC sozinhas: agudo 2-6k %.3f cpp %.3f pico %.3f'%tuple(auc(B[:,j],y) for j in range(3)))
    for n,Z in (('frac',Z0[:,:1]),('frac+agudo',np.c_[Z0[:,:1],B[:,0]]),('frac+cpp',np.c_[Z0[:,:1],B[:,1]]),('tudo (frac,hnr,nivel,agudo,cpp)',np.c_[Z0,B[:,:2]])):
        sc=np.zeros(len(I))
        for t in set(te): q=te==t; sc[q]=treina(Z[~q],y[~q])[0](Z[q])
        print(f'{n:32} AUC {auc(sc,y):.3f}',' '.join(f'falsos {100*f:.1f}%: {100*acha(sc,y,f):.0f}%' for f in(.01,.02,.045,.09,.15)))
    s=ok&(tipo!='baixo'); yy=tipo[s]=='suss'; fr=R[s,2]
    for c in(.15,.2,.25,.3,.35): print('corte',c,'acha %d/%d falsos %d/%d (%.1f%%)'%((fr[yy]<c).sum(),yy.sum(),(fr[~yy]<c).sum(),(~yy).sum(),100*(fr[~yy]<c).mean()))
    # falas fora da calibração: o agudo do Derry
    import json as js; F=js.load(open('../derry5/derry_10min.v5.pt.revisar.mkv.dublagem.json',encoding='utf-8-sig')); x=np.frombuffer(subprocess.run(['ffmpeg','-v','error','-i','../derry5/derry_10min.mkv','-map','0:a:1','-af','pan=mono|c0=FC','-ar','16000','-f','s16le','-'],capture_output=True,check=True).stdout,np.int16)
    D=np.array([extra(x[int(f['inicio']*16000):int(f['fim']*16000)]) if f['fim']-f['inicio']>.2 else [np.nan]*3 for f in F]); fa=np.array([f['falante'] for f in F])
    for i in(10,54,57,65,85,86,89): print(F[i]['inicio'],F[i]['original'][:28],'agudo %+.1f cpp %+.3f'%tuple((D[i]-np.nanmedian(D[fa==fa[i]],axis=0))[:2]))
