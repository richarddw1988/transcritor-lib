"""v20, passo 9 (dublador ligado): a referência sussurrada de cada fala normal, como a lib (Dublador.SussurradaAsync):
A = Sussurro.DaVoz com a menor subida em que o gênero bate + 0,25 s + T = frase fixa desenhada com "whisper" no timbre de A."""
import sys,os,json,glob,io,wave,base64,subprocess,urllib.request,numpy as np
sys.stdout.reconfigure(encoding='utf-8'); R='F:/Projeto/transcritor-lib/'
sys.path[:0]=[R+'.claude/skills/transferir-prosodia/scripts',R+'dados/testes/autocorrecao/teste-ouvido']; import juiz; from medidas import feats
from scipy.signal import resample_poly
# juiz: dispensa (só cria as referências do treino; nenhuma vai para escuta nem para a lib)
from collections import Counter
subprocess.run([os.path.abspath('binref/Transcritor.Tests.exe'),'refs','refsA','todas'],check=True); os.makedirs('refsAT',exist_ok=True)
niv=lambda x:np.sqrt(np.mean(x**2)); mul=lambda g:g['mulher']>g['homem']; D={}; n=Counter()
b64=lambda x,sr:base64.b64encode(juiz.wav_bytes(np.asarray(x,float),sr)).decode()
def vib(x,sr): return float(feats(resample_poly(x,16000,sr),16000)['praat'])
def desenha(g,f0,s):
    k=(g,round(12*np.log2(f0/100)/2) if f0 else None,s)
    if k not in D: D[k]=juiz.amostra_lib(g,f0,s,estilo='whisper')[:2]
    return D[k]
for a in sorted(glob.glob('refs/*.wav')):
    k=os.path.basename(a)[:-4]; o=f'refsAT/{k}.wav'
    if os.path.exists(o): continue
    i=juiz.impressao(*juiz.ler_wav(a)); m=mul(i['genero']); s='1'
    for c in('1','1.03','1.06','1.09','1.12'):
        if mul(juiz.impressao(*juiz.ler_wav(f'refsA/{k}.{c}.wav'))['genero'])==m: s=c; break
    A,sr=juiz.ler_wav(f'refsA/{k}.{s}.wav'); melhor=None
    for sem in range(3):
        d,sd=desenha('mulher' if m else 'homem',i.get('f0'),sem)
        q=urllib.request.Request(juiz.DUBLADOR+'/timbre',data=json.dumps(dict(voz=b64(d,sd),referencia=b64(A,sr),tau=.3)).encode(),method='POST',headers={'Content-Type':'application/json'})
        w=wave.open(io.BytesIO(urllib.request.urlopen(q,timeout=600).read())); T=np.frombuffer(w.readframes(w.getnframes()),np.int16)/32768; assert w.getframerate()==sr
        v=vib(T,sr)
        if melhor is None or v<melhor[0]: melhor=(v,T)
        if v<=.15: break
    T=melhor[1]*niv(A)/niv(melhor[1]); T*=min(1,.8/np.abs(T).max()); open(o,'wb').write(juiz.wav_bytes(np.r_[A,np.zeros(int(.25*sr)),T],sr)); n['mulher' if m else 'homem']+=1; print(k,'mulher' if m else 'homem',s,'T vibra %.2f'%melhor[0],'%.1f s'%(len(A)/sr+.25+len(T)/sr),flush=True)
print('FIM',n)
