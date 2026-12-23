"""Mesure de remplacement d'avancement_carnet.py pour la phase 3 (carnet R\\carnet absent de ce poste).

    python -I docs\\reconstruction\\phase-3-mesure.py [dossier du dépôt]     (défaut : le dépôt qui contient ce fichier)

Périmètre : TRA-001 à TRA-026, SED-001 à SED-019, EXP-013 (46 stories).
Critères déclarés = tableaux des notices docs/reconstruction/{transverse,editions}-*.md (lignes `| CA01 |` sous le titre
de la story, `| TRA-003 | CA01 |`, `| SED-018 CA01 |`, ou plage « TRA-017 CA01 à CA10 »).
Fait = chaque CAxx déclaré est cité « <ID> CAxx » par un banc (tests/** ou web/**/*.test.tsx), sans trou de numéro.

Code de sortie : 0 si les 46 stories sont faites ; 1 s'il en reste une (critère non cité, trou, aucun critère) ou si une
ligne de critère n'a pas de story attribuable (elle ne serait comptée nulle part). Il lit, n'écrit rien.
"""
import glob
import os
import re
import sys

depot = sys.argv[1] if len(sys.argv) > 1 else os.path.abspath(os.path.join(os.path.dirname(__file__), '..', '..'))
ID = r'(?:TRA|SED|EXP)-0\d\d'
perimetre = [f'TRA-{i:03d}' for i in range(1, 27)] + [f'SED-{i:03d}' for i in range(1, 20)] + ['EXP-013']

declares, ambigus = {}, []
notices = sorted(glob.glob(os.path.join(depot, 'docs/reconstruction/transverse-*.md'))
                 + glob.glob(os.path.join(depot, 'docs/reconstruction/editions-*.md')))
for doc in notices:
    txt = open(doc, encoding='utf-8').read()
    ids_doc = sorted(set(re.findall(ID, txt)))
    courant = ids_doc[0] if len(ids_doc) == 1 else None
    for i, a, b in re.findall(rf'({ID}) (CA\d\d)`?\s*à[\s>]*`?(CA\d\d)', txt):
        for k in range(int(a[2:]), int(b[2:]) + 1):
            declares.setdefault(i, set()).add(f'CA{k:02d}')
    for ligne in txt.splitlines():
        if ligne.startswith('#'):
            h = sorted(set(re.findall(ID, ligne)))
            if len(h) == 1:
                courant = h[0]
            elif len(h) > 1:
                courant = None
            continue
        m = (re.match(rf'^\|\s*\**({ID})\**\s+(CA\d\d)\s*\|', ligne)
             or re.match(rf'^\|\s*\**({ID})\**\s*\|\s*(CA\d\d)\s*\|', ligne))
        if m:
            declares.setdefault(m.group(1), set()).add(m.group(2))
            continue
        m = re.match(r'^\|\s*\**(CA\d\d)\**\s*\|', ligne)
        if m:
            if courant:
                declares.setdefault(courant, set()).add(m.group(1))
            else:
                ambigus.append((os.path.basename(doc), m.group(1), ligne[:90]))

cites = {}
# binverif : la sortie de tests.ps1 (un exe par banc) ; un binaire perime y garderait la citation d'un critere retire du source (lot 38).
bancs = [p for p in glob.glob(os.path.join(depot, 'tests/**/*'), recursive=True)
         if os.path.isfile(p) and not re.search(r'[\\/](bin|obj|node_modules|binverif)[\\/]', p)]
bancs += glob.glob(os.path.join(depot, 'web/src/**/*.test.tsx'), recursive=True)
for p in bancs:
    try:
        txt = open(p, encoding='utf-8', errors='ignore').read()
    except OSError:
        continue
    for i, ca in re.findall(rf'({ID}) (CA\d\d)', txt):
        cites.setdefault(i, {}).setdefault(ca, set()).add(os.path.relpath(p, depot))

print(f'{"Story":8} | {"déclarés":8} | {"cités":5} | état')
print('-' * 60)
restantes, total_declares, total_cites = [], 0, 0
for s in perimetre:
    d = declares.get(s, set())
    c = set(cites.get(s, {}))
    total_declares += len(d)
    total_cites += len(d & c)
    manque = sorted(d - c)
    trous = []
    if c:
        n = max(int(x[2:]) for x in c | d)
        trous = [f'CA{k:02d}' for k in range(1, n + 1) if f'CA{k:02d}' not in c and f'CA{k:02d}' not in d]
    etat = 'FAIT' if d and not manque and not trous else ('AUCUN CRITÈRE' if not d and not c else 'RESTE')
    if etat != 'FAIT':
        restantes.append(s)
    print(f'{s:8} | {len(d):8} | {len(c):5} | {etat} {" ".join(manque)} {"trous:" + " ".join(trous) if trous else ""}')
print('-' * 60)
print(f'{len(perimetre)} stories, faites : {len(perimetre) - len(restantes)}, restantes : {len(restantes)}'
      + (f' ({", ".join(restantes)})' if restantes else ''))
print(f'critères déclarés : {total_declares}, cités par un banc : {total_cites}')
if ambigus:
    print('\nLignes CA sans story attribuable :')
    for a in ambigus:
        print('  ', a)
extra = sorted(set(cites) - set(perimetre))
print('\nAutres stories citées par des bancs (hors plan) :', len(extra), ' '.join(extra))
sys.exit(1 if restantes or ambigus else 0)
