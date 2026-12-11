import json, sys
sys.path.insert(0, '.lot47')
from verif import post

# usage : jouer.py <nom> <PROC> <c|v> '<valeurs json>' [gestes|lots]
nom, proc, verifier = sys.argv[1], sys.argv[2], sys.argv[3] == 'v'
valeurs = json.loads(sys.argv[4])
route = sys.argv[5] if len(sys.argv) > 5 else 'gestes'
if route == 'lots':
    corps = valeurs
else:
    corps = {"type": "Creer", "ids": [], "verifier": verifier, "valeurs": valeurs}
c, d = post(proc, corps, route)
with open(f'.lot47/journee/{nom}.json', 'wb') as f:
    f.write(json.dumps({'requete': corps, 'http': c, 'resultat': d}, ensure_ascii=False, indent=1).encode('utf-8'))


def montre(d, ind=''):
    print(ind + 'fait=', d.get('fait'), 'controles=', d.get('controlesPasses'))
    print(ind + '  ', d.get('message'))
    for e in d.get('erreurs') or []:
        print(ind + '  ERREUR', e)
    for k, v in (d.get('propositions') or {}).items():
        print(ind + '  PROP', k, '=', v[:600])
    for e in d.get('editions') or []:
        print(ind + '  EDITION', e)


print(nom, 'HTTP', c)
if 'lignes' in d:
    for l in d['lignes']:
        print('LIGNE', l['cle'])
        montre(l['resultat'], '   ')
else:
    montre(d)
