import json,sys
sys.path.insert(0,'.lot47'); from verif import post
nom, proc, geste, v, ids = sys.argv[1], sys.argv[2], sys.argv[3], sys.argv[4]=='v', sys.argv[5].split(',')
valeurs = json.loads(sys.argv[6]) if len(sys.argv)>6 else {}
corps={"type":"Agir","nom":geste,"ids":ids,"verifier":v,"valeurs":valeurs}
c,d=post(proc,corps)
with open(f'.lot47/journee/{nom}.json','wb') as f: f.write(json.dumps({'requete':corps,'http':c,'resultat':d},ensure_ascii=False,indent=1).encode('utf-8'))
print(nom,'HTTP',c,'fait=',d.get('fait'),'controles=',d.get('controlesPasses')); print('  ',d.get('message'))
for e in d.get('erreurs') or []: print('  ERREUR',e)
for e in d.get('editions') or []: print('  EDITION',e)
