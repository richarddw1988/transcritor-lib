"""v20, passo 10, GPU (imagem do dublador): tokens das referências sussurradas e sussurros.pt (pares prontos para --pares-extras)."""
import json,os,sys,torch,soundfile,numpy as np
sys.path[:0]=['/s','/app']; import preparar as pr,treinar
from huggingface_hub import snapshot_download
from transformers import AutoFeatureExtractor,HiggsAudioV2TokenizerModel
c=os.path.join(snapshot_download('k2-fsa/OmniVoice'),'audio_tokenizer'); ex=AutoFeatureExtractor.from_pretrained(c); tk=HiggsAudioV2TokenizerModel.from_pretrained(c,device_map='cuda:0').eval()
FR="Portanto, se você gosta do conteúdo aqui, a melhor forma de nos apoiar é adquirir os materiais opcionais do curso."
E=[];C={}
for p in json.load(open('/v20/pares_sussurro.json')):
    F=json.load(open(f"/v8/falas/{p['t']}.json",encoding='utf-8')); R=json.load(open(f"/v8/falas/{p['t']}.rotulos.json",encoding='utf-8'))
    if p['ref'] not in C:
        y,sr=soundfile.read(f"/v20/refsAT/{p['ref']}.wav",dtype='float32'); assert sr==pr.TAXA; r=float(np.sqrt((y**2).mean())); y=np.clip(y*pr.RMS_ALVO/r,-1,1); h=tk.config.hop_length; y=y[:len(y)-len(y)%h]
        with torch.no_grad(): C[p['ref']]=tk.encode(ex(raw_audio=y,sampling_rate=sr,return_tensors='pt').to('cuda')['input_values']).audio_codes.squeeze(0).to(torch.int16).cpu()
    em=R[p['i']].get('emocao'); E.append(dict(titulo=p['t'],alvo=f"sussurro{p['k']}",tokens_alvo=torch.load(f"/v20/alvos/{p['k']}.pt"),tokens_referencia=C[p['ref']],referencia=p['iref'],texto=F[p['i']]['texto'],texto_referencia=treinar.pontuado(F[p['iref']]['texto'])+' '+FR,instrucao=treinar.instrucao(dict(emocao=em,entrega='whisper')),semelhanca=p['nota'],texto_marcado=None,curva=None,aval=p['aval']))
torch.save(E,'/v20/sussurros.pt'); from collections import Counter
print(len(E),Counter(e['instrucao'] for e in E),'alvo s',np.median([e['tokens_alvo'].shape[1]/25 for e in E]),'ref s',np.median([e['tokens_referencia'].shape[1]/25 for e in E]),'FIM')
