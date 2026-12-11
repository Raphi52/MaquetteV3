import json,sys,urllib.request
def post(proc, corps, route='gestes'):
    req=urllib.request.Request(f'http://127.0.0.1:5147/ecrans-generes/3801/{proc}/{route}',data=json.dumps(corps,ensure_ascii=False).encode('utf-8'),
        headers={'Content-Type':'application/json; charset=utf-8','X-RigV3-Compte':'ADMINISTRATEUR'},method='POST')
    try:
        r=urllib.request.urlopen(req,timeout=300); return r.status, json.loads(r.read().decode('utf-8'))
    except urllib.error.HTTPError as e:
        t=e.read().decode('utf-8'); return e.code, (json.loads(t) if t.startswith('{') else {'message':t})
if __name__=='__main__':
    for n in sys.argv[1:]:
        c,d=post('PROC_DCA',{"type":"Creer","ids":[],"verifier":True,"valeurs":{"Dossier RCS › Numéro de gestion":n,"Exercices › Date de clôture":"2024-12-31","Exercices › Date d'arrivée":"2026-12-11"}})
        print(n, c, d.get('controlesPasses'), (d.get('message') or '')[:150].replace('\n',' '), [e.get('champ') for e in d.get('erreurs') or []][:3])
