"""Avancement de la V3 en %, pondéré par l'usage réel depuis 2025, et ce qui reste, du plus gros gain au plus petit.

    python -I docs\\reconstruction\\couverture-v2\\avancement.py                      la mesure et les 25 plus gros gains de chaque bloc
    python -I docs\\reconstruction\\couverture-v2\\avancement.py --reste 0            sans la liste (--reste 500 : tout ce qui a servi)
    python -I docs\\reconstruction\\couverture-v2\\avancement.py --depuis <commit>    les points gagnés depuis ce commit, ligne par ligne
    python -I docs\\reconstruction\\couverture-v2\\avancement.py --essai              l'essai du calcul lui-même
    python -I docs\\reconstruction\\couverture-v2\\avancement.py --usage <fichier>    le même calcul, pesé par l'usage d'un greffe et non par RIG_DEV

Le fichier de --usage est écrit par usage_greffe.py (son en-tête est le mode d'emploi). Il ne change que les poids, jamais les statuts ; les
échanges gardent une part égale par partenaire. Ce que ce greffe utilise sans ligne à l'inventaire est imprimé à part, hors du pourcentage.

Il lit editions.md, ecrans.md et traitements.md de SON dossier (la copie de travail où il se trouve) : le statut (couvert, partiel, absent,
sans objet) et l'usage écrit « N depuis 2025 » sur chaque ligne. Il n'écrit rien et ne lit aucune base.

Ce que chaque bloc compte :
  - écrans : une ligne pèse ses demandes depuis 2025 ; « sans objet » ne compte pas. La ligne « dont … sans comparaison » dit la part
    terminée dont la seule preuve est le parcours complet (l'écran s'ouvre, un geste d'essai se relit) : ecrans.md l'accepte comme
    « couvert », mais rien n'y est comparé à RIG v2. MB1, noté terminé, n'avait que 10 demandes égales sur 24 tirées au sort (23/12/2026) ;
  - documents : une maquette pèse ses éditions depuis 2025. Une même maquette porte jusqu'à trois lignes (maquette Crystal, fiche MAQUETTE,
    code demandé) : elle ne compte qu'une fois, à son meilleur statut. Sans ce dédoublonnage, les couverts en double faussent le total
    (52 % puis 57 % annoncés le 22/12/2026 sur le même code) ;
    La ligne « dont … une seule édition » dit la part prouvée par UNE édition, la première égale trouvée. 3801_DEPOT_INS, noté terminé ainsi,
    n'avait ni déposant ni adresse sur aucun des 14 vrais dépôts tirés au sort (25/12/2026) ;
  - échanges : un partenaire = une part égale, son volume n'étant pas comparable d'un partenaire à l'autre.
tests/CouvertureV2Check compte, lui, chaque ligne à égalité et contrôle les preuves : il décide si une ligne a le droit d'être « couvert ».

Code de sortie : 0 ; 1 si un tableau est illisible (aucune ligne à statut) ou si l'essai échoue.
"""
import os
import re
import subprocess
import sys

STATUTS = ('couvert', 'partiel', 'absent', 'sans objet')
RANG = {'couvert': 3, 'partiel': 2, 'absent': 1, 'sans objet': 0}
ICI = os.path.dirname(os.path.abspath(__file__))
RELATIF = 'docs/reconstruction/couverture-v2/'


def lignes(texte):
    """(section, cellules, rang de la cellule de statut) de chaque ligne de tableau qui porte un statut."""
    section = ''
    for ligne in texte.splitlines():
        if ligne.startswith('## '):
            section = ligne[3:]
        elif ligne.startswith('| '):
            cellules = [c.strip() for c in re.split(r'(?<!\\)\|', ligne.strip().strip('|'))]
            rang = next((i for i, c in enumerate(cellules) if c in STATUTS), None)
            if rang:
                yield section, cellules, rang


def usage(cellules):
    """Le nombre écrit « N depuis 2025 » (espaces ordinaires ou insécables entre les milliers), 0 s'il n'y en a pas.
    La colonne Usage est l'avant-dernière : la preuve, avant elle, peut citer « depuis 2025 » pour autre chose."""
    trouve = re.search(r'(\d[\d\s]*) depuis 2025', cellules[-2])
    return int(re.sub(r'\D', '', trouve.group(1))) if trouve else 0


def cle_document(nom):
    """La maquette que désigne une ligne : « ETCREA Créances/ETCREA_Bord/ETCREA_Bord.rpt » -> « ETCREA_BORD »."""
    return re.sub(r'\.rpt$', '', nom.split('/')[-1] if nom.lower().endswith('.rpt') else nom, flags=re.I).upper()


def poids_du_greffe(texte):
    """Le relevé d'usage_greffe.py : le poids d'une ligne d'inventaire, à la place de usage(), et ce qui est servi hors inventaire."""
    comptes = {}
    for ligne in texte.splitlines():
        if ligne and not ligne.startswith('#'):
            fichier, cle, n = ligne.split('\t')
            comptes.setdefault(fichier, {})[cle] = int(n)
    connus = {cle: n for fichier, lignes_ in comptes.items() if not fichier.startswith('hors ') for cle, n in lignes_.items()}

    def poids(cellules):
        if cellules[0] not in connus:
            raise SystemExit(f'« {cellules[0]} » est à l’inventaire mais pas dans le relevé : relance usage_greffe.py sur les mêmes exports.')
        return connus[cellules[0]]
    return poids, comptes


def ecrans(texte, poids=usage):
    return {c[0]: (c[r], poids(c), c[r - 1]) for s, c, r in lignes(texte) if s != 'Bilan'}


def parcours_seul(texte, poids=usage):
    """Les écrans « couvert » dont la preuve est le parcours complet et ne cite aucune comparaison à RIG v2 : {code: usage}."""
    return {c[0]: poids(c) for _, c, r in lignes(texte) if c[r] == 'couvert' and c[r + 1].startswith('parcours complet du')
            and not re.search(r'RIG_DEV|compar|rejou|identique', c[r + 1])}


def documents(texte, poids=usage):
    vus = {}
    for s, c, r in lignes(texte):
        if s == 'Bilan':
            continue
        cle, ligne = cle_document(c[0]), (c[r], poids(c), c[r - 1])
        deja = vus.get(cle)
        if deja:
            meilleur = ligne if RANG[ligne[0]] > RANG[deja[0]] else deja
            ligne = (meilleur[0], max(ligne[1], deja[1]), meilleur[2])
        vus[cle] = ligne
    return vus


def une_seule_edition(texte, poids=usage):
    """Les documents « couvert » dont la seule preuve est UNE demande d'édition, celle qui était égale, jamais un tirage au sort : {maquette: usage}."""
    choisis, tires = set(), set()
    for _, c, r in lignes(texte):
        if c[r] == 'couvert':
            preuve = ' '.join(c[r + 1:-2])
            (tires if re.search(r'tirage|au sort|au hasard', preuve) else choisis if re.search(r"demande d'édition \d+", preuve) else set()).add(cle_document(c[0]))
    return {cle: n for cle, (statut, n, _) in documents(texte, poids).items() if statut == 'couvert' and cle in choisis - tires}


def echanges(texte, poids=usage):
    return {c[0]: (c[r], 1, c[1]) for s, c, r in lignes(texte) if s.startswith('2.')}


BLOCS = (('Écrans', 'ecrans.md', ecrans), ('Documents', 'editions.md', documents), ('Échanges', 'traitements.md', echanges))


def parts(bloc):
    """Le total pesé, et les points (sur 100) de chaque statut."""
    total = sum(n for s, n, _ in bloc.values() if s != 'sans objet')
    return total, {s: 100 * sum(n for t, n, _ in bloc.values() if t == s) / total if total else 0 for s in STATUTS[:3]}


def lire(fichier, commit=None):
    if commit is None:
        with open(os.path.join(ICI, fichier), encoding='utf-8') as f:
            return f.read()
    return subprocess.run(['git', '-C', ICI, 'show', f'{commit}:{RELATIF}{fichier}'], check=True, capture_output=True).stdout.decode('utf-8')


def essai():
    faits = {
        'usage : espaces insécables': (usage(['x', 'couvert', 'p', 'EDITION : 19\u202f623, dernière 1/1/2026, 8\u00a0189 depuis 2025', '9 (P1)']), 8189),
        "usage : la preuve ne compte pas": (usage(['x', 'couvert', '55 depuis 2025', 'aucune demande', '0 (P4)']), 0),
    }
    texte = '\n'.join((
        '## 1. Crystal', '| A/Doc.rpt | m | absent | - | aucune demande | 0 |',
        '## 2. Fiches', '| DOC | m | couvert | - | DEMANDE : 90, 60 depuis 2025 | 9 |', '| AUTRE | m | partiel | - | 40 depuis 2025 | 9 |',
        '## 3. Codes', '| Doc | m | partiel | - | 60 depuis 2025 | 9 |'))
    faits['documents : une maquette sur trois lignes ne compte qu’une fois'] = (
        parts(documents(texte)), (100, {'couvert': 60.0, 'partiel': 40.0, 'absent': 0.0}))
    faits['écrans : « sans objet » hors du total'] = (
        parts(ecrans('| A | l | couvert | - | 30 depuis 2025 | 9 |\n| B | l | sans objet | - | 70 depuis 2025 | 0 |'))[0], 30)
    faits['écrans : le parcours seul, sans la ligne qui cite une comparaison'] = (parcours_seul('\n'.join((
        '| A | l | couvert | parcours complet du 19/12 : VERT | 30 depuis 2025 | 9 |',
        '| B | l | couvert | parcours complet du 19/12 : VERT ; 20 demandes de RIG_DEV rejouées | 20 depuis 2025 | 9 |',
        '| C | l | partiel | parcours complet du 19/12 : ROUGE | 10 depuis 2025 | 9 |'))), {'A': 30})
    faits['documents : une seule édition choisie, sans la maquette tirée au sort'] = (une_seule_edition('\n'.join((
        "| A | m | couvert | demande d'édition 12 de RIG_DEV, égale | 30 depuis 2025 | — |",
        "| B | m | couvert | demande d'édition 13 de RIG_DEV, égale ; tirage au sort : 4 sur 4 | 20 depuis 2025 | — |",
        "| C | m | partiel | demande d'édition 14 de RIG_DEV | 10 depuis 2025 | 9 |"))), {'A': 30})
    poids, comptes = poids_du_greffe('# greffe\t9999\tRIG_X\necrans.md\tA\t10\necrans.md\tB\t30\nhors ecrans.md\tC\t5\n')
    deux = '| A | l | couvert | - | 30 depuis 2025 | 9 |\n| B | l | absent | - | 10 depuis 2025 | 9 |'
    faits['usage d’un greffe : ses poids, pas ceux de l’inventaire'] = (
        [parts(ecrans(deux, p))[1]['couvert'] for p in (usage, poids)] + [comptes['hors ecrans.md']], [75.0, 25.0, {'C': 5}])
    rates = [f'{quoi} : {obtenu} au lieu de {attendu}' for quoi, (obtenu, attendu) in faits.items() if obtenu != attendu]
    print('\n'.join(rates) if rates else f'Essai : {len(faits)} contrôles justes.')
    return 1 if rates else 0


def main(options):
    sys.stdout.reconfigure(encoding='utf-8')
    if '--essai' in options:
        return essai()
    reste = int(options[options.index('--reste') + 1]) if '--reste' in options else 25
    depuis = options[options.index('--depuis') + 1] if '--depuis' in options else None
    poids, comptes = usage, {}
    if '--usage' in options:
        with open(options[options.index('--usage') + 1], encoding='utf-8') as f:
            releve = f.read()
        poids, comptes = poids_du_greffe(releve)
        print('Pesé par le greffe ' + ' '.join(releve.splitlines()[0].split('\t')[1:]))
    for nom, fichier, lecteur in BLOCS:
        texte = lire(fichier)
        bloc = lecteur(texte, poids)
        total, points = parts(bloc)
        if not total:
            print(f'{fichier} : aucune ligne à statut lisible')
            return 1
        print(f"{nom:10s} terminé {points['couvert']:5.1f} %   commencé {points['partiel']:5.1f} %   pas fait {points['absent']:5.1f} %")
        if lecteur is ecrans:
            seuls = parcours_seul(texte, poids)
            print(f"{'':10s} dont  {100 * sum(seuls.values()) / total:5.1f} %   sans comparaison à RIG v2 ({len(seuls)} écrans, parcours d'essai seul)")
        if lecteur is documents:
            seules = une_seule_edition(texte, poids)
            print(f"{'':10s} dont  {100 * sum(seules.values()) / total:5.1f} %   prouvés sur une seule édition, choisie parce qu'elle était égale ({len(seules)} modèles)")
        hors = sorted(comptes.get(f'hors {fichier}', {}).items(), key=lambda p: -p[1])
        if hors:
            servi = sum(n for _, n in hors)
            print(f"{'':10s} plus  {100 * servi / (total + servi):5.1f} %   de l'usage hors inventaire, non compté : {len(hors)} codes, "
                  + ', '.join(f'{c} {n}' for c, n in hors[:8]) + (' …' if len(hors) > 8 else ''))
        if comptes and lecteur is echanges:
            print(f"{'':10s} sans aucun flux dans ce greffe : {', '.join(c for c in bloc if not comptes[fichier][c]) or 'aucun partenaire'}")
        if depuis:
            avant = lecteur(lire(fichier, depuis), poids)
            _, ancien = parts(avant)
            print(f"{'':10s} depuis {depuis} : {points['couvert'] - ancien['couvert']:+.1f} point(s) terminé(s)")
            for cle, (statut, n, _) in sorted(bloc.items(), key=lambda p: -p[1][1]):
                if cle in avant and avant[cle][0] != statut:
                    print(f'{100 * n / total:9.2f}  {cle} : {avant[cle][0]} -> {statut}')
        elif reste:
            manquants = sorted(((n, cle, s, l) for cle, (s, n, l) in bloc.items() if s in ('partiel', 'absent') and n), reverse=True)
            for n, cle, statut, libelle in manquants[:reste]:
                print(f'{100 * n / total:9.2f}  {cle} ({statut}) {libelle[:80]}')
            if len(manquants) > reste:
                print(f'{100 * sum(m[0] for m in manquants[reste:]) / total:9.2f}  … {len(manquants) - reste} autres')
    return 0


if __name__ == '__main__':
    sys.exit(main(sys.argv[1:]))
