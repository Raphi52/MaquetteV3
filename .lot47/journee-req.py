import json, sys
sys.path.insert(0, '.')
from verif import post
# usage : journee-req.py <nom> <PROC> <fichier json du corps> [route]
nom, proc, corps = sys.argv[1], sys.argv[2], json.load(open(sys.argv[3], encoding='utf-8'))
route = sys.argv[4] if len(sys.argv) > 4 else 'gestes'
c, d = post(proc, corps, route)
open(f'journee/{nom}.json', 'wb').write(json.dumps({'requete': corps, 'http': c, 'resultat': d}, ensure_ascii=False, indent=1).encode('utf-8'))
print(nom, 'HTTP', c, 'fait=', d.get('fait'), 'controles=', d.get('controlesPasses'))
print('  ', d.get('message'))
for e in d.get('erreurs') or []: print('  ERREUR', e)
for k, v in (d.get('propositions') or {}).items(): print('  PROP', k, '=', str(v)[:400])
for e in d.get('editions') or []: print('  EDITION', e)
