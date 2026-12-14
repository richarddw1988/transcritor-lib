"""v20 (sussurro), passo 1, só CPU: canal central PT a 16 kHz dos títulos da mistura do v17 e dos que têm sussurro filtrado.
Fora: Derry (mídia de prova e E00), Thunderbolts e Sorveteiro. Lê E:\\Videos só nas pastas já autorizadas do v7/v8."""
import json,os,subprocess,sys
from concurrent.futures import ThreadPoolExecutor
sys.stdout.reconfigure(encoding='utf-8'); R='F:/Projeto/transcritor-lib/dados/treinos/omnivoice/'
sys.path[:0]=[R+"v17"]
import importlib.util
sp=importlib.util.spec_from_file_location('ex',R+'sussurro/extrair.py'); ex=importlib.util.module_from_spec(sp); sp.loader.exec_module(ex)
import preparar_en as pe
from collections import Counter
TESTE=('derry','thunder','sorvet')
L=json.load(open(R+'sussurro/contagem.json',encoding='utf-8'))['falas']
S=Counter(q['t'] for q in L if q['certo'] and not q['t'].startswith(TESTE))
MIST=[f[:-11] for f in os.listdir(R+'v17/curvas') if f.endswith('.curva.json') and not f.startswith(TESTE)]
if __name__=='__main__':
    src=ex.fontes(); T=sorted(set(S)|set(MIST)); print('sussurros',sum(S.values()),'em',len(S),'| mistura',len(MIST),'| total',len(T),'| sem arquivo',[t for t in T if t not in src])
    json.dump(dict(sussurro=S,mistura=MIST,fontes={t:src[t] for t in T if t in src}),open('titulos.json','w',encoding='utf-8'),ensure_ascii=False,indent=1)
    def um(t):
        o=f'pcm/{t}.pcm'
        if os.path.exists(o): return t,'já'
        kp,_,_,cp=pe.faixas(src[t]); r=subprocess.run(['ffmpeg','-v','error','-y','-i',src[t],'-map',f'0:a:{kp}','-af','pan=mono|c0='+('FC' if cp>=3 else '0.5*c0+0.5*c1'),'-ar','16000','-f','s16le',o+'.tmp'],capture_output=True)
        if r.returncode: return t,'ERRO',r.stderr[-200:]
        os.replace(o+'.tmp',o); return t,round(os.path.getsize(o)/32000/60),'min'
    with ThreadPoolExecutor(4) as p:
        for r in p.map(um,[t for t in T if t in src]): print(*r,flush=True)
