"""v20, passo 8, GPU (imagem do dublador): voz separada (Demucs htdemucs_ft, como preparar.py) dos recortes, tokens das falas da
mistura e voz a 24 kHz dos sussurros e das referências deles. Retoma por título."""
import json,os,sys,numpy as np,torch,soundfile
sys.path[:0]=['/s','/app']; import preparar as pr
torch.cuda.set_per_process_memory_fraction(11/12)
from huggingface_hub import snapshot_download
from transformers import AutoFeatureExtractor,HiggsAudioV2TokenizerModel
c=os.path.join(snapshot_download('k2-fsa/OmniVoice'),'audio_tokenizer'); ex=AutoFeatureExtractor.from_pretrained(c); tk=HiggsAudioV2TokenizerModel.from_pretrained(c,device_map='cuda:0').eval()
M=json.load(open('/v20/mistura.json')); P=json.load(open('/v20/pares_sussurro.json')); TX=pr.TAXA
def cod(y):
    r=float(np.sqrt(np.mean(y**2))); y=np.clip(y*(pr.RMS_ALVO/r) if r>0 else y,-1,1); h=tk.config.hop_length; y=y[:len(y)-len(y)%h]
    with torch.no_grad(): return tk.encode(ex(raw_audio=y,sampling_rate=TX,return_tensors='pt').to('cuda')['input_values']).audio_codes.squeeze(0).to(torch.int16).cpu()
for f in sorted(os.listdir('/v20/rec')):
    if not f.endswith('.json'): continue
    t=f[:-5]; v=f'/v20/vozes/{t}.wav'; ok=f'/v20/vozes/{t}.ok'
    if os.path.exists(ok): continue
    if not os.path.exists(v): pr.separar(f'/v20/rec/{t}.wav',v+'.tmp.wav'); os.replace(v+'.tmp.wav',v)
    x,_=soundfile.read(v,dtype='float32'); F=json.load(open(f'/v8/falas/{t}.json',encoding='utf-8')); J=json.load(open(f'/v20/rec/{f}')); onde={i:b for b in J for i in b['falas']}
    pos=lambda i,s:int((onde[i]['pos']+s-onde[i]['a'])*TX)
    if t in M:
        T=torch.load(f'/v20/falas/{t}.tokens.pt'); dif=0
        for i in M[t]: c=cod(x[pos(i,F[i]['inicio']):pos(i,F[i]['fim'])]); dif=max(dif,abs(c.shape[1]-T[i].shape[1])); T[i]=c
        torch.save(T,f'/v20/falas/{t}.tokens.pt'); print(t,len(M[t]),'tokens, maior diferença de tamanho',dif,flush=True)
    for q in P:
        if q['t']!=t: continue
        i=q['iref']; soundfile.write(f"/v20/refs/{q['ref']}.wav",x[pos(i,F[i]['inicio']):pos(i,F[i]['fim'])],TX,subtype='PCM_16')
        i=q['i']; f0=F[i]; a=pos(i,f0['inicio']); lim=min(f0['limite'],f0['fim_fala']+.6,onde[i]['a']+onde[i]['dur']-.05); s=dict(f0); b=onde[i]
        # fim: 1º silêncio depois da fala; sem ele, o ponto mais baixo até a fala seguinte, com descida de 60 ms e 120 ms de silêncio
        loc=x[int(b['pos']*TX):int((b['pos']+b['dur'])*TX)]; g={**f0,'inicio_fala':f0['inicio_fala']-b['a'],'fim_fala':f0['fim_fala']-b['a'],'limite':f0['limite']-b['a']}; z=pr.fim_em_silencio(loc,TX,g); limpo=z is not None
        if not limpo:
            h=int(.02*TX); d0=int((g['fim_fala']-.05)*TX); d1=max(d0+h,int((lim-b['a'])*TX)); z=(min(range(d0,d1,h),key=lambda k:float((loc[k:k+h]**2).mean()))+h)/TX
        y=loc[int((f0['inicio']-b['a'])*TX):int(z*TX)].copy()
        if not limpo: n=min(len(y),int(.06*TX)); y[-n:]*=np.linspace(1,0,n)**2; y=np.r_[y,np.zeros(int(.12*TX),np.float32)]
        os.makedirs('/v20/alvos',exist_ok=True); soundfile.write(f"/v20/alvos/{q['k']}.wav",y,TX,subtype='PCM_16'); torch.save(cod(y),f"/v20/alvos/{q['k']}.pt")
    open(ok,'w').close(); print(t,'ok','%.2f GB'%(torch.cuda.max_memory_allocated()/2**30),flush=True)
print('FIM')
