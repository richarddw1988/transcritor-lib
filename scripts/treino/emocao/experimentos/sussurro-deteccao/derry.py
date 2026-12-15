"""Derry e Superman (fora da calibração): medidas da lib no canal central, relativas ao personagem como EmocaoFalas.Medidas."""
import json,numpy as np,subprocess,sys
sys.stdout.reconfigure(encoding='utf-8'); D='F:/Projeto/transcritor-lib/dados/'
F={'derry':(D+'testes/autocorrecao/derry5/derry_10min.v5.pt.revisar.mkv.dublagem.json',D+'testes/autocorrecao/derry5/derry_10min.mkv'),'superman':(D+'conjuntos/referencias/superman_10min/atual/superman_10min.atual.pt.revisar.mkv.dublagem.json',D+'conjuntos/referencias/superman_10min/original/superman_10min.mkv')}
def carrega(t):
    f=json.load(open(F[t][0],encoding='utf-8-sig')); p=subprocess.run(['ffprobe','-v','error','-select_streams','a','-show_entries','stream=index,channels:stream_tags=language','-of','json',F[t][1]],capture_output=True,text=True,encoding='utf-8').stdout; j=json.loads(p)['streams']
    n=next(k for k,s in enumerate(j) if s.get('tags',{}).get('language')=='eng'); o=f'pcm/{t}.pcm'
    subprocess.run(['ffmpeg','-v','error','-y','-i',F[t][1],'-map',f'0:a:{n}','-af','pan=mono|c0=FC','-ar','8000','-f','s16le',o],check=True)
    open(t+'.tsv','w').write('\n'.join(f"{i}\t{o}\t{x['inicio']}\t{x['fim']}" for i,x in enumerate(f))); subprocess.run(['F:/Projeto/transcritor-lib/dados/testes/autocorrecao/sussurro-deteccao/bin/Transcritor.Tests.exe',t+'.tsv',t+'.med.tsv','8000'],check=True)
    M=np.full((len(f),6),np.nan)
    for l in open(t+'.med.tsv'):
        p=l.rstrip('\n').split('\t')
        if len(p)>1: M[int(p[0])]=[float(v) for v in p[1:]]
    q=np.array([x['falante'] for x in f]); R=M.copy()
    for j in(0,1,3,4,5):
        g=np.nanmedian(M[:,j])
        for k in set(q):
            m=q==k; v=M[m,j]; R[m,j]-=np.nanmedian(v) if m.sum()>=6 and (~np.isnan(v)).sum()>=3 else g
    return f,M,R,n
if __name__=='__main__':
    for t in F:
        f,M,R,l=carrega(t); print(t,len(f),l)
        if t=='derry':
            for i in(10,54,57,65,85,86,89): print(f[i]['inicio'],f[i]['original'][:45],'|',' '.join(f'{n} {R[i,j]:.2f}' for j,n in enumerate(('nivel','tom','frac','incl','hnr','trem'))))
        print('marcadas com 0,2:',int(np.nansum(M[:,2]<.2)))
    # onde as falas do Derry caem entre as normais do HIMYM
        q=M[:,2]
        for c in(.2,.25,.3): print('  corte',c,'marca',int(np.nansum(q<c)),'de',int((~np.isnan(q)).sum()))
