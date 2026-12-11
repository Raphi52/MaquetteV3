import json,sys,urllib.request
# usage: geste.py PROC fichier.json [lots]  -- poste un geste (ou un lot) a MON serveur 5147, agent ADMINISTRATEUR
proc=sys.argv[1]; corps=json.load(open(sys.argv[2],encoding='utf-8'))
route='lots' if len(sys.argv)>3 else 'gestes'
req=urllib.request.Request(f'http://127.0.0.1:5147/ecrans-generes/3801/{proc}/{route}',data=json.dumps(corps,ensure_ascii=False).encode('utf-8'),
    headers={'Content-Type':'application/json; charset=utf-8','X-RigV3-Compte':'ADMINISTRATEUR'},method='POST')
try:
    r=urllib.request.urlopen(req,timeout=300); code=r.status; txt=r.read().decode('utf-8')
except urllib.error.HTTPError as e:
    code=e.code; txt=e.read().decode('utf-8')
out=sys.argv[2].replace('.json','.resultat.json')
open(out,'w',encoding='utf-8',newline='').write(txt)
d=json.loads(txt) if txt.strip().startswith('{') else {'brut':txt}
print('HTTP',code)
def montre(d,ind=''):
    print(ind+'fait=',d.get('fait'),'controlesPasses=',d.get('controlesPasses'))
    print(ind+'message=',d.get('message'))
    for e in d.get('erreurs',[]) or []: print(ind+'ERREUR',e)
    pr=d.get('propositions') or []
    for p in (pr.items() if isinstance(pr,dict) else pr): print(ind+'PROP',p)
    for e in d.get('editions',[]) or []: print(ind+'EDITION',e)
if 'lignes' in d:
    for l in d['lignes']: print('LIGNE',l['cle']); montre(l['resultat'],'   ')
else: montre(d)
