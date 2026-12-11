"""Compare, colonne par colonne, des lignes de la copie de RIG_DEV (dbo) et de la base V3 de dev (v2).

usage : cmp.py <nom> "<requete dbo>" "<requete v2>"
Les deux requetes rendent des lignes dans le meme ordre ; chaque colonne qui differe est marquee « !! ».
Les colonnes attendues differentes (identifiants, dates, numeros) sont listees a part par l'appelant.
"""
import json, subprocess, sys, re

SERVEUR = '127.0.0.1,14330'
COPIE = 'rigv3_rep_RIGDEV_20261204_110028'
V3 = 'rigv3_rep_RIGDEV_v3_20261204_110028'


def mdp():
    s = open('Base/BaseJetable.cs', encoding='utf-8').read()
    return re.search(r'Password=([^;"]*)', s).group(1)


def lire(base, requete):
    q = f"SET NOCOUNT ON; SELECT (SELECT * FROM ({requete}) AS t FOR JSON PATH, INCLUDE_NULL_VALUES) AS j"
    r = subprocess.run(['sqlcmd', '-S', SERVEUR, '-U', 'sa', '-P', mdp(), '-C', '-l', '120', '-y', '0', '-d', base, '-Q', q],
                       capture_output=True)
    texte = r.stdout.decode('utf-8', errors='replace').strip()
    if not texte.startswith('['):
        raise SystemExit(f'{base} : {texte[:500]} {r.stderr.decode("utf-8", errors="replace")[:300]}')
    return json.loads(texte)


nom, req2, req3 = sys.argv[1], sys.argv[2], sys.argv[3]
v2, v3 = lire(COPIE, req2), lire(V3, req3)
print(f'== {nom} : {len(v2)} ligne(s) RIG v2, {len(v3)} ligne(s) V3')
for i in range(max(len(v2), len(v3))):
    a = v2[i] if i < len(v2) else {}
    b = v3[i] if i < len(v3) else {}
    print(f'-- ligne {i + 1}')
    for k in list(dict.fromkeys(list(a) + list(b))):
        va, vb = a.get(k, '(absent)'), b.get(k, '(absent)')
        print(f"{'  ' if va == vb else '!!'} {k:34} v2={str(va)[:60]!r:64} v3={str(vb)[:60]!r}")
