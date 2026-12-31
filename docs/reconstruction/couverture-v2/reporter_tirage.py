"""Reporte dans editions.md le résultat d'un tirage au sort (EditionsCheck --tirage), une ligne par modèle, au lieu de l'écrire à la main.

    python -I docs\\reconstruction\\couverture-v2\\reporter_tirage.py --graine lot21 --source "lot 21 du plan-30d57fd7, 31/12/2026" <tirage-modeles.tsv> [...] [--explique <fichier>] [--ecrire]
    python -I docs\\reconstruction\\couverture-v2\\reporter_tirage.py --essai

Sans --ecrire, il n'affiche que le bilan. Une édition jouée deux fois (données seules, puis avec le document) compte par sa DERNIÈRE ligne lue : nommer les
tirages du plus ancien au plus récent.

La règle, celle du plan : un modèle n'est « couvert » que si au moins 90 % de ses éditions tirées sont égales. Sous ce seuil, sa ligne passe « partiel » avec
l'écart le plus fréquent. Ne comptent pas :
  - une édition dont RIG v2 n'a rempli presque aucun champ : égale, elle ne prouve rien (3801_DEPOT_INS, 4450594) ;
  - une édition que --explique nomme : une ligne « édition ou modèle <tabulation> pourquoi ce n'est pas un défaut de la V3 » (donnée changée depuis,
    document retouché dans Word). La raison est écrite sur la ligne du modèle.
Un modèle à qui il ne reste aucune édition à juger garde son statut, et sa ligne le dit : ce n'est pas un tirage réussi, il reste « une seule édition ».

Code de sortie : 0 ; 1 si un modèle tiré n'a pas de ligne « .html » dans editions.md, ou si l'essai échoue.
"""
import collections
import os
import re
import sys

ICI = os.path.dirname(os.path.abspath(__file__))
SEUIL = 90


def lire_tirage(texte, tirages=None):
    """{modèle: {édition: (données égales, document égal, document joué, champs, remplis, écart)}} ; la dernière ligne lue d'une édition l'emporte."""
    tirages = {} if tirages is None else tirages
    for ligne in texte.splitlines():
        c = ligne.split('\t')
        if len(c) == 10:
            tirages.setdefault(c[1], {})[int(c[3])] = (c[4] == 'données égales', c[5] == 'document égal', int(c[7]) > 0, int(c[6]), int(c[8]), c[9])
    return tirages


def nature(ecart):
    """L'écart sans ses valeurs ni ses rangs : ce qui se compte d'une édition à l'autre, et rien d'une affaire (dépôt public)."""
    return re.sub(r'\s+', ' ', re.sub(r'«[^»]*»', '', re.sub(r' ?#\d+', '', ecart.split(' ; ')[0]))).replace('|', '/').replace('()', '').replace(' = ', ' : ').strip()


def juger(editions, expliques):
    """(égales, jugées, avec document, presque vides, [raisons], écart le plus fréquent)."""
    plein = max((e[4] for e in editions.values()), default=0)
    egales = jugees = documents = vides = 0
    raisons, ecarts = collections.Counter(), collections.Counter()
    for numero, (donnees, document, joue, champs, remplis, ecart) in editions.items():
        if donnees and document:
            # Presque vide : aucun champ rempli, ou moins du quart de ce que porte la plus remplie. Un modèle qui ne lit aucun champ se juge à son document.
            if not (joue and champs == 0) and (remplis == 0 or remplis * 4 < plein):
                vides += 1
                continue
            egales += 1
        elif str(numero) in expliques:
            raisons[expliques[str(numero)]] += 1
            continue
        else:
            ecarts[nature(ecart)] += 1
        jugees += 1
        documents += joue
    return egales, jugees, documents, vides, raisons, ecarts.most_common(1)[0][0] if ecarts else ''


def phrase(resultat, graine, source):
    egales, jugees, documents, vides, raisons, ecart = resultat
    a_part = ''.join(f' ; {n} de plus à part ({r})' for r, n in raisons.most_common())
    if vides:
        a_part += f' ; {vides} presque vide(s) dans RIG v2, non comptée(s)'
    if not jugees:
        # Sans les mots que lit avancement.py : rien n'est prouvé, le modèle reste compté « une seule édition ».
        return f'essai du {source} (graine {graine}) : aucune autre édition jugeable dans RIG_DEV{a_part}'
    quoi = 'données champ par champ et document mot à mot' if documents == jugees else 'données champ par champ' + (f', document mot à mot pour {documents}' if documents else '')
    return f'tirage au sort ({source}, graine {graine}) : {egales} édition(s) sur {jugees} égale(s), {quoi}{a_part}' + (f' ; écart nommé : {ecart}' if ecart else '')


def reporter(texte, tirages, expliques, graine, source):
    """(le texte d'editions.md à jour, {modèle: (ancien statut, nouveau, phrase)}, modèles sans ligne)."""
    sortie, faits = [], {}
    marque = re.compile(r' ; (?:tirage au sort|essai du) \(?' + re.escape(source) + r'.*?(?= \|)')
    for ligne in texte.split('\n'):
        m = re.match(r'^\| ([^|]+) \| ([^|]*\(RIG \.(?:html|_DIR)\)) \| (couvert|partiel) \| (.*?) \| (DEMANDE_EDITION : .*)$', ligne)
        code = m and m.group(1).strip()
        if not m or code not in tirages:
            sortie.append(ligne)
            continue
        resultat = juger(tirages[code], expliques)
        dit = phrase(resultat, graine, source)
        preuve = marque.sub('', m.group(4) + ' |')[:-2]
        statut = m.group(3) if not resultat[1] else 'couvert' if 100 * resultat[0] >= SEUIL * resultat[1] else 'partiel'
        fin = m.group(5)
        if statut != m.group(3):
            # Le poids de ce qui reste, dernière colonne : « — » pour un terminé, à reprendre (priorité 1) sinon.
            fin = re.sub(r'\| [^|]* \|(\r?)$', r'| — |\1' if statut == 'couvert' else r'| 9 (P1) |\1', fin)
        sortie.append(f'| {m.group(1)} | {m.group(2)} | {statut} | {preuve} ; {dit} | {fin}')
        faits[code] = (m.group(3), statut, dit)
    return '\n'.join(sortie), faits, sorted(set(tirages) - set(faits))


def essai():
    def ligne(modele, edition, donnees, document='document égal', champs=9, mots=0, remplis=9, ecart=''):
        return '\t'.join(('EDIT_X', modele, '5', str(edition), donnees, document, str(champs), str(mots), str(remplis), ecart))
    tirages = lire_tirage('\n'.join((
        ligne('BON', 1, 'données'), ligne('BON', 1, 'données égales', mots=80), ligne('BON', 2, 'données égales'), ligne('BON', 3, 'données égales', remplis=1),
        ligne('RATE', 4, 'données égales'), ligne('RATE', 5, 'données', ecart='Étape › Op #2 [nom] = « DUPONT » (V3 « ») ; autre'),
        ligne('DIT', 6, 'données égales'), ligne('DIT', 7, 'données', ecart='x'), ligne('VIDE', 8, 'données égales', remplis=0), ligne('PERDU', 9, 'données égales'))))
    texte = '\n'.join(f'| {m} | Titre (RIG .html) | couvert | preuve | DEMANDE_EDITION : 9, 5 depuis 2025 | — |' for m in ('BON', 'RATE', 'DIT', 'VIDE', 'AUTRE'))
    neuf, faits, perdus = reporter(texte, tirages, {'7': 'fiche changée depuis'}, 'g', 'lot X')
    encore, _, _ = reporter(neuf, tirages, {'7': 'fiche changée depuis'}, 'g', 'lot X')
    controles = {
        'la dernière ligne lue d’une édition, la presque vide à part': (faits['BON'], ('couvert', 'couvert', 'tirage au sort (lot X, graine g) : 2 édition(s) sur 2 égale(s), données champ par champ, document mot à mot pour 1 ; 1 presque vide(s) dans RIG v2, non comptée(s)')),
        'un modèle qui rate passe partiel, sans la valeur de l’affaire': ((faits['RATE'][1], 'DUPONT' in neuf, 'Étape › Op [nom]' in neuf), ('partiel', False, True)),
        'une édition expliquée ne compte pas, sa raison est écrite': ((faits['DIT'][1], 'fiche changée depuis' in faits['DIT'][2]), ('couvert', True)),
        'rien à juger : ni statut ni preuve neufs': ((faits['VIDE'][1], bool(re.search('tirage|au sort|au hasard', faits['VIDE'][2]))), ('couvert', False)),
        'une ligne non tirée ne bouge pas, un modèle sans ligne est dit': ((texte.split('\n')[4] == neuf.split('\n')[4], perdus), (True, ['PERDU'])),
        'reporté deux fois, une seule phrase': (encore, neuf),
    }
    rates = [f'{quoi} : {obtenu} au lieu de {attendu}' for quoi, (obtenu, attendu) in controles.items() if obtenu != attendu]
    print('\n'.join(rates) if rates else f'Essai : {len(controles)} contrôles justes.')
    return 1 if rates else 0


def main(options):
    sys.stdout.reconfigure(encoding='utf-8')
    if '--essai' in options:
        return essai()
    valeur = {}
    for nom in ('--graine', '--source', '--explique'):
        if nom in options:
            i = options.index(nom)
            valeur[nom] = options[i + 1]
            del options[i:i + 2]
    ecrire = '--ecrire' in options
    tirages = {}
    for fichier in (o for o in options if o != '--ecrire'):
        with open(fichier, encoding='utf-8-sig') as f:
            lire_tirage(f.read(), tirages)
    expliques = {}
    if '--explique' in valeur:
        with open(valeur['--explique'], encoding='utf-8') as f:
            expliques = dict(li.rstrip('\n').split('\t', 1) for li in f if '\t' in li and not li.startswith('#'))
    # Une raison donnée pour un modèle vaut pour chacune de ses éditions tirées.
    expliques.update({str(e): expliques[m] for m, editions in tirages.items() if m in expliques for e in editions if str(e) not in expliques})
    chemin = os.path.join(ICI, 'editions.md')
    with open(chemin, encoding='utf-8', newline='') as f:
        texte = f.read()
    neuf, faits, perdus = reporter(texte, tirages, expliques, valeur['--graine'], valeur['--source'])
    if ecrire:
        with open(chemin, 'w', encoding='utf-8', newline='') as f:
            f.write(neuf)
    for code, (avant, apres, dit) in sorted(faits.items(), key=lambda p: (p[1][1], p[0])):
        if avant != apres or apres == 'partiel' or not dit.startswith('tirage'):
            print(f'{code} : {avant} -> {apres} ; {dit}')
    print(f"{len(faits)} modèles tirés, {sum(a == 'couvert' for _, a, _ in faits.values())} couverts, {sum(a == 'partiel' for _, a, _ in faits.values())} partiels ; "
          + ('editions.md écrit' if ecrire else 'rien écrit (--ecrire)'))
    if perdus:
        print('sans ligne « .html » dans editions.md : ' + ', '.join(perdus))
    return 1 if perdus else 0


if __name__ == '__main__':
    sys.exit(main(sys.argv[1:]))
