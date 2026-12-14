"""v20, passo 6, CPU (imagem do dublador): escolhe os pares da mistura (receita do v17, sem Derry) com tokens de mentira do
tamanho certo, e grava mistura.json = falas por título que precisam de voz e tokens de verdade."""
import json,os,sys,shutil,torch
sys.path[:0]=['/s','/app']; T=json.load(open('/v20/titulos.json',encoding='utf-8'))
if not os.path.exists('/v20/mistura.json'):
    for t in T['mistura']:
        F=json.load(open(f'/v8/falas/{t}.json',encoding='utf-8')); R=json.load(open(f'/v8/falas/{t}.rotulos.json',encoding='utf-8'))
        for r in R:
            if r.get('entrega')=='whisper': r['emocao']=None   # o sussurro entra só pelos pares conferidos
        json.dump(F,open(f'/v20/falas/{t}.json','w',encoding='utf-8'),ensure_ascii=False); json.dump(R,open(f'/v20/falas/{t}.rotulos.json','w',encoding='utf-8'),ensure_ascii=False)
        if os.path.exists(f'/v8/falas/{t}.residuo.json'): shutil.copy(f'/v8/falas/{t}.residuo.json',f'/v20/falas/{t}.residuo.json')
        torch.save([torch.zeros(8,f['tokens'],dtype=torch.int16) for f in F],f'/v20/falas/{t}.tokens.pt')
import treinar
p,a,r=treinar.montar_pares('/v20',por_classe=2000,neutras_por_emocao=4,repetir_reforco=2,residuo_max=-10,raiva_forte=(3,2),curvas='/v17/curvas',pico_max=-3,so_com_curva=True)
print(json.dumps(r['instrucoes'],ensure_ascii=False)); print({k:v for k,v in r.items() if k not in('titulos','instrucoes')}); print('pares',len(p),'avaliação',len(a))
N={}
for q in p+a: N.setdefault(q['titulo'],set()).update((int(q['alvo']),int(q['referencia'])))
json.dump({t:sorted(v) for t,v in N.items()},open('/v20/mistura.json','w')); json.dump(sorted((q['titulo'],int(q['alvo']),int(q['referencia'])) for q in p+a),open('/v20/mistura_pares.json','w')); print('falas',sum(map(len,N.values())),{t:len(v) for t,v in N.items()})
