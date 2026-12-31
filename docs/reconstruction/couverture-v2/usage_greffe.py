"""Relevé de l'usage réel d'UN greffe : demandes par écran, éditions par modèle, flux par partenaire depuis le 01/01/2025, écrit dans la
forme que lit « avancement.py --usage ». Ce script ne lit aucune base : il imprime les SELECT, puis lit leurs résultats.

MODE D'EMPLOI, dès que l'utilisateur a nommé un greffe (exemple : 9999, base RIG_X ; dossier D:\\Temp\\releve, jamais dans Git) :
  1. python -I usage_greffe.py --select 9999            imprime les cinq SELECT ; les lancer un par un par sql_query, le soir de préférence,
     les quatre premiers sur RIG_X, le cinquième sur la base des échanges du même serveur (EDI_GREFFE_2025 en développement).
  2. Enregistrer chaque réponse de sql_query TELLE QUELLE dans D:\\Temp\\releve\\1.json … 5.json (le journal .jsonl de la conversation convient aussi).
  3. python -I usage_greffe.py --greffe 9999 --base RIG_X --sortie D:\\Temp\\releve\\usage.tsv D:\\Temp\\releve\\*.json
  4. python -I avancement.py --usage D:\\Temp\\releve\\usage.tsv     le pourcentage pesé par ce greffe, et ce qui lui manque, du plus gros au plus petit.
  5. Lire « hors inventaire » : ce que ce greffe utilise et qu'aucune ligne de l'inventaire ne porte ; chaque code doit y gagner une ligne.

Autres options : --jusqu-au AAAA-MM-JJ avec --select (relevé arrêté à une date, ce jour exclu) ; --comparer (écarts ligne à ligne avec l'usage
écrit dans l'inventaire, donc avec RIG_DEV) ; --essai (l'essai du calcul).

LES SELECT ne rendent que des comptages groupés : aucun nom, aucun dossier, aucun numéro. Lecture sans verrou (NOLOCK), et sql_query les coupe à
20 secondes, 5 secondes derrière un verrou. Chaque résultat tient en UNE ligne, car sql_query s'arrête à 200, avec le nombre de codes et le total,
que ce script recompte : un résultat coupé ou mal recopié est refusé. STRING_AGG demande SQL Server 2017 ou plus récent.
Durée sur RIG_DEV (5,1 millions de demandes, 4,3 millions d'éditions), trois passages de suite le 25/12/2026 :
  demandes 0,2 à 0,4 s · catalogue moins de 0,1 s · éditions 3,4 à 6,0 s · flux 3,4 à 6,9 s · échanges 0,8 à 1,8 s.
Un SELECT coupé à 20 secondes se relance : au second passage, la base a gardé ses pages en mémoire (« flux » : 11,7 s puis 4,2 s).

LES RÈGLES sont celles écrites en tête de ecrans.md et editions.md :
  - PROC_X porte les demandes du processus X et de ceux dont la DLL ou l'exécutable est PROC_X, d'après le catalogue DU GREFFE, sauf
    celles d'un processus qui a sa propre ligne (COURRIER et PROC_COURRIER) : une demande ne compte qu'une fois ;
  - une maquette Crystal porte les éditions du code égal à son nom ou commençant par son nom suivi de « _ » ;
  - un modèle propre au greffe (9999_X, X_9999) absent de l'inventaire compte sur celui de RIG_DEV (3801_X, X_3801), qui en tient lieu :
    leur nombre est imprimé, car leur texte n'a pas été comparé.

Code de sortie : 0 ; 1 si un résultat manque ou ne tombe pas juste, ou si l'essai échoue.
"""
import collections
import datetime
import glob
import json
import os
import re
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import avancement  # noqa: E402  (python -I retire le dossier du script des chemins)

DEPUIS = '20250101'
GREFFE_INVENTAIRE = '3801'
SANS_CODE = '(sans code) '

# Les partenaires de traitements.md : {partenaire: {table de la base du greffe: colonne de date, ou début de code d'échange: None}}.
PARTENAIRES = {
    'Infogreffe': {'COMMANDE_WEB': 'CMDWB_DATE_CREATION', 'KBIS': None},
    'INPI / RNE': {'INPI_TRANS_DEPOT_IMR': 'ITDI_DATE_ENVOI', 'DEMAT_LIASSE_CFE': 'DMTLCF_DATE_CREATION'},
    'BODACC': {'BODACC': 'BDCCR_DATE_ENVOI'},
    'Banque de France': {'EDI_BDF': 'EDIBDF_DATE_INSERTION_TABLE', 'EDI_BDF_RCS': 'DBDRC_DATE_ENVOI', 'EDI_MOF': 'EDIMOF_DATE_EXTRACTION'},
    'Avocats (RPVA / RPJC)': {'DEMAT_RPJC_ENR': 'RPJCE_DATE_CREATION', 'DEMAT_RPJC_INS': 'RPJCI_DATE_CREATION',
                              'DEMAT_RPJC_REN': 'RPJCR_DATE_CREATION', 'DEMAT_RPJC_TRCNC': 'RPJCC_DATE_CREATION'},
    'Tribunal digital': {'DEMAT_TRIBUNAL_DIGITAL_CREFO': 'DTDCREFO_DATE_CREATION'},
    'FNIG / casier judiciaire': {'CASIER_JUDICIAIRE_FNIG': 'CFNIG_DATE_CREATION', 'CASIER_JUDICIAIRE': 'CSRJD_ENVOI_CJN'},
    "Journaux d'annonces légales": {'BORDEREAU_JAL': 'BRDRJ_DATE_CREATION'},
    'LRAR électroniques': {'LRAR_INFOS': 'DMNED_DATE_CREATION', 'LRAR_DEMAT': 'LRDMT_DATE_HEURE_CREA_RIG', 'LETTRE_RECOMMANDEE': 'LTREC_DATE'},
    'INSEE': {'AVISIR_HISTO': 'AVSRH_DATERECU'},
    'Dépôts dématérialisés': {'DEMAT_DCA': 'DMTDCA_DATE_CREATION', 'DEMAT_DAS': 'DMTDAS_DATE_CREATION',
                              'DEMAT_CREFO_PJ': 'DMCOPJ_DATE_CREATION', 'DEMAT_NOTIF': 'DMTNTF_DATE_CREATION'},
    'Site web clients et commandes web': {'WEB_DEMANDE': 'WDMND_DATE', 'COMMANDE': 'CMMDE_DATE'},
    'Coffre-fort électronique (mandataires, procureur, Trésor)': {'DEMAT_CFEC': 'CFEC_DATE_CREATION'},
    'Interconnexion des juridictions': {'INTERJCT': None},
    'Registres européens (BRIS)': {'BRIS_NOTIF': 'BRSNTF_DATE_CREATION', 'BRIS': None},
    'Portail des sûretés mobilières (hypothèques maritimes)': {'HYPO': None},
}
# Les lettres « LRAR Premium » n'ont pas de date de création : celle de leur édition.
SOURCES = {'LRAR_INFOS': '(SELECT DISTINCT LRARI_NUM_LRAR, 1 AS un FROM dbo.LRAR_INFOS WITH (NOLOCK) JOIN dbo.DEMANDE_EDITION WITH (NOLOCK)'
                         " ON DMNED_NUM_LRAR = LRARI_NUM_LRAR WHERE LRARI_TYPE = 'CIPREMIUM_LRAR' AND {periode}) l"}


def selects(greffe, fin=None):
    """Les cinq SELECT, {ce qu'ils relèvent: texte}, sans commentaire ni point-virgule final (sql_query les refuse)."""
    if not re.fullmatch(r'\d{4}', greffe):
        raise SystemExit('Le greffe se donne par son numéro à quatre chiffres.')

    def periode(colonne):
        return f"{colonne} >= '{DEPUIS}'" + (f" AND {colonne} < '{fin}'" if fin else '')

    def releve(quoi, groupes, total='SUM(n)', valeur='CONVERT(varchar(12), n)'):
        return (f"SELECT '{quoi}' AS quoi, COUNT(*) AS codes, {total} AS total, STRING_AGG(CONVERT(varchar(max), code + '=' + {valeur}), ';')"
                f' AS releve FROM ({groupes}) x')

    def flux(table, colonne):
        source = SOURCES[table].format(periode=periode(colonne)) if table in SOURCES else f'dbo.{table} WITH (NOLOCK) WHERE {periode(colonne)}'
        return f"SELECT '{table}' AS code, COUNT(*) AS n FROM {source}"

    # Sans code de modèle : le type de document (jugements), sinon le processus qui a posé l'édition (pièces émises telles quelles).
    code = (f"CASE WHEN DMNED_CODE_MAQUETTE <> '' THEN DMNED_CODE_MAQUETTE"
            f" ELSE '{SANS_CODE}' + ISNULL(NULLIF(DMNED_TYPE_DOCUMENT, ''), ISNULL(DMND_CODE_PROSS, '')) END")
    echanges = ' OR '.join(f"FLUSOR_CODE_EDI LIKE '{p}%'" for t in PARTENAIRES.values() for p, c in t.items() if c is None)
    return {
        'demandes': releve('demandes', "SELECT ISNULL(DMND_CODE_PROSS, '') AS code, COUNT(*) AS n FROM dbo.DEMANDE WITH (NOLOCK)"
                           f" WHERE {periode('DMND_DATE_CREATION')} GROUP BY ISNULL(DMND_CODE_PROSS, '')"),
        'catalogue': releve('catalogue', "SELECT PROCF_CODE_PROC AS code, CASE WHEN PROCF_DLL LIKE 'PROC[_]%' THEN PROCF_DLL ELSE PROCF_EXE END"
                            " AS programme FROM dbo.PROCESSUS_ET_FONCTIONALITE WITH (NOLOCK) WHERE PROCF_DLL LIKE 'PROC[_]%' OR PROCF_EXE LIKE 'PROC[_]%'",
                            'NULL', 'programme'),
        'editions': releve('editions', f'SELECT {code} AS code, COUNT(*) AS n FROM dbo.DEMANDE_EDITION WITH (NOLOCK)'
                           ' LEFT JOIN dbo.DEMANDE WITH (NOLOCK) ON DMND_ID_DMND = DMNED_ID_DMND'
                           f" WHERE {periode('DMNED_DATE_CREATION')} AND DMNED_ID_DMNED >= (SELECT MIN(DMNED_ID_DMNED) FROM dbo.DEMANDE_EDITION"
                           f" WITH (NOLOCK) WHERE {periode('DMNED_DATE_CREATION')}) GROUP BY {code}"),
        'flux': releve('flux', ' UNION ALL '.join(flux(t, c) for tables in PARTENAIRES.values() for t, c in tables.items() if c)),
        'echanges': releve(f'echanges {greffe}', 'SELECT FLUSOR_CODE_EDI AS code, COUNT(*) AS n FROM dbo.FLUX_SORTANT WITH (NOLOCK)'
                           f" WHERE ({echanges}) AND FLUSOR_CODE_GREFFE = '{greffe}' AND {periode('FLUSOR_DATE_CREATION')} GROUP BY FLUSOR_CODE_EDI"),
    }


def reponses(valeur):
    """Les réponses de sql_query qui portent un relevé, à n'importe quelle profondeur (fichier de la réponse, ou journal de conversation)."""
    if isinstance(valeur, str) and 'releve' in valeur and valeur.lstrip()[:1] in ('{', '['):
        try:
            valeur = json.loads(valeur)
        except ValueError:
            return
    if isinstance(valeur, dict):
        if isinstance(valeur.get('rows'), list) and any(isinstance(r, dict) and 'releve' in r and 'quoi' in r for r in valeur['rows']):
            yield valeur
            return
        valeur = list(valeur.values())
    if isinstance(valeur, list):
        for v in valeur:
            yield from reponses(v)


def exports(chemins, base, greffe):
    """{demandes, catalogue, editions, flux, echanges: {code: nombre ou programme}} ; la dernière réponse d'un même SELECT l'emporte."""
    lus = {}
    for chemin in chemins:
        with open(chemin, encoding='utf-8-sig') as f:
            texte = f.read()
        for morceau in texte.splitlines() if chemin.endswith('.jsonl') else [texte]:
            for reponse in reponses(morceau):
                ligne = reponse['rows'][0]
                origine = re.search(r'sur (\S+)@', reponse.get('summary', ''))
                quoi, _, numero = ligne['quoi'].partition(' ')
                if numero:
                    if numero != greffe:
                        if chemin.endswith('.jsonl'):
                            continue
                        raise SystemExit(f'{chemin} : échanges du greffe {numero}, pas du {greffe}')
                elif not origine or origine.group(1).upper() != base.upper():
                    if chemin.endswith('.jsonl') and origine:
                        continue
                    raise SystemExit(f"{chemin} : « {ligne['quoi']} » ne vient pas de {base} ({reponse.get('summary', 'origine inconnue')})")
                lus[quoi] = decouper(ligne, chemin)
    manque = [q for q in selects(GREFFE_INVENTAIRE) if q not in lus]
    if manque:
        raise SystemExit(f"Résultat(s) manquant(s) : {', '.join(manque)}")
    return lus


def decouper(ligne, chemin):
    """« A=3;B=5 » -> {'A': 3, 'B': 5}, recompté contre le nombre de codes et le total donnés par la base."""
    codes = [c.rpartition('=') for c in (ligne['releve'] or '').split(';') if c]
    nombres = ligne['total'] is not None
    lu = collections.Counter() if nombres else {}
    for code, _, valeur in codes:
        if nombres:
            lu[code.strip().upper()] += int(valeur)
        else:
            lu[code.strip().upper()] = valeur
    if len(codes) != ligne['codes'] or nombres and sum(lu.values()) != ligne['total']:
        raise SystemExit(f"{chemin} : « {ligne['quoi']} » est incomplet ({len(codes)} codes sur {ligne['codes']}, total attendu {ligne['total']})")
    return lu


def ecrans(cles, demandes, catalogue):
    """Le nombre de demandes de chaque ligne de ecrans.md, et les processus qu'aucune ne porte."""
    lies = collections.defaultdict(set)
    for code, programme in catalogue.items():
        lies[re.sub(r'(_EXE)?\.(DLL|EXE)$', '', programme.upper())].add(code)
    propres = {cle.upper() for cle in cles}
    usage, portes = {}, set()
    for cle in cles:
        c = cle.upper()
        siens = {c} | (lies[c] | ({c[5:]} if c.startswith('PROC_') else set())) - propres
        usage[cle] = sum(demandes.get(s, 0) for s in siens)
        portes |= siens
    return usage, {c or '(sans processus)': n for c, n in demandes.items() if c not in portes}


def documents(cles, editions, greffe):
    """Le nombre d'éditions de chaque ligne de editions.md, les codes qu'aucune ne porte, et les éditions comptées sur le modèle de RIG_DEV."""
    noms = {cle: avancement.cle_document(cle) for cle in cles}
    connus = set(noms.values())
    crystal = [n for cle, n in noms.items() if cle.lower().endswith('.rpt')]
    comptes, rapproches = collections.Counter(), 0
    for code, n in editions.items():
        jumeau = re.sub(rf'(?<!\d){greffe}(?!\d)', GREFFE_INVENTAIRE, code)
        if code not in connus and jumeau != code and jumeau in connus:
            code, rapproches = jumeau, rapproches + n
        comptes[code] += n
    minutes = SANS_CODE.upper() + 'JGTM'
    usage = {}
    for cle, nom in noms.items():
        if cle.lower().endswith('.rpt'):
            usage[cle] = sum(n for c, n in comptes.items() if c == nom or c.startswith(nom + '_'))
        else:
            usage[cle] = comptes.get(minutes if cle.startswith('Impression des minutes') else nom, 0)
    hors = {c.strip(): n for c, n in comptes.items()
            if c not in connus and c != minutes and not any(c.startswith(nom + '_') for nom in crystal)}
    return usage, hors, rapproches


def partenaires(cles, flux, echanges):
    """Le nombre de flux de chaque partenaire de traitements.md."""
    inconnus = [c for c in cles if c not in PARTENAIRES]
    if inconnus:
        raise SystemExit(f"Partenaire(s) sans table connue, à ajouter à PARTENAIRES : {', '.join(inconnus)}")
    return {cle: sum(flux.get(t, 0) if colonne else sum(n for c, n in echanges.items() if c.startswith(t))
                     for t, colonne in PARTENAIRES[cle].items()) for cle in cles}


def cles_inventaire():
    return {fichier: list(dict.fromkeys(c[0] for s, c, _ in avancement.lignes(avancement.lire(fichier))
                                        if s != 'Bilan' and (fichier != 'traitements.md' or s.startswith('2.'))))
            for _, fichier, _ in avancement.BLOCS}


def calculer(lus, greffe):
    cles = cles_inventaire()
    e, hors_e = ecrans(cles['ecrans.md'], lus['demandes'], lus['catalogue'])
    d, hors_d, rapproches = documents(cles['editions.md'], lus['editions'], greffe)
    p = partenaires(cles['traitements.md'], lus['flux'], lus['echanges'])
    return {'ecrans.md': e, 'editions.md': d, 'traitements.md': p}, {'ecrans.md': hors_e, 'editions.md': hors_d}, rapproches


def comparer(usage):
    """Les écarts entre le relevé et l'usage écrit dans l'inventaire, ligne à ligne."""
    for fichier in ('ecrans.md', 'editions.md'):
        ecrit = {c[0]: avancement.usage(c) for s, c, _ in avancement.lignes(avancement.lire(fichier)) if s != 'Bilan'}
        ecarts = sorted(((usage[fichier][c] - n, c, n) for c, n in ecrit.items() if usage[fichier][c] != n), key=lambda x: -abs(x[0]))
        print(f'{fichier} : {len(ecrit) - len(ecarts)} lignes égales sur {len(ecrit)}, {len(ecarts)} écart(s)'
              f' ({sum(ecrit.values())} écrits, {sum(usage[fichier].values())} relevés)')
        for ecart, c, n in ecarts:
            print(f'  {ecart:+7d}  {c} : {n} écrits, {n + ecart} relevés')


def essai():
    demandes = {'A': 3, 'B': 5, 'Z': 7, '': 1}
    faits = {
        'écrans : la DLL, sauf un processus qui a sa ligne, et le processus de même nom': (
            ecrans(['PROC_X', 'PROC_A', 'B'], demandes, {'A': 'PROC_X.dll', 'B': 'PROC_X_EXE.exe'}),
            ({'PROC_X': 3, 'PROC_A': 3, 'B': 5}, {'Z': 7, '(sans processus)': 1})),
        'documents : Crystal, modèle du greffe, minutes, hors inventaire': (
            documents(['Doss/BordLRAR.rpt', '3801_Avis', 'FACT', 'Impression des minutes (REDA)'],
                      {'BORDLRAR_LOT2': 4, '9999_AVIS': 6, 'FACT': 2, '(SANS CODE) JGTM': 9, '9999_AUTRE': 1}, '9999'),
            ({'Doss/BordLRAR.rpt': 4, '3801_Avis': 6, 'FACT': 2, 'Impression des minutes (REDA)': 9}, {'9999_AUTRE': 1}, 6)),
        'partenaires : tables du greffe et codes d’échange': (
            partenaires(['Infogreffe', 'INSEE'], {'COMMANDE_WEB': 2}, {'KBISXML': 5, 'KBIS_EXPORT': 1, 'INTERJCT_AFFAIRE': 9}),
            {'Infogreffe': 8, 'INSEE': 0}),
        'réponse au fond d’un journal': (
            len(list(reponses(json.dumps({'a': [{'text': json.dumps({'rows': [{'quoi': 'flux', 'releve': 'A=1'}]})}]})))), 1),
    }
    rates = [f'{quoi} : {obtenu} au lieu de {attendu}' for quoi, (obtenu, attendu) in faits.items() if obtenu != attendu]
    try:
        decouper({'quoi': 'demandes', 'codes': 2, 'total': 8, 'releve': 'A=3;B=4'}, 'essai')
        rates.append('un total faux doit être refusé')
    except SystemExit:
        pass
    print('\n'.join(rates) if rates else f'Essai : {len(faits) + 1} contrôles justes.')
    return 1 if rates else 0


def main(options):
    sys.stdout.reconfigure(encoding='utf-8')
    sys.stderr.reconfigure(encoding='utf-8')
    if '--essai' in options:
        return essai()

    def valeur(nom):
        if nom not in options:
            return None
        rang = options.index(nom)
        options.pop(rang)
        return options.pop(rang) if rang < len(options) else None

    fin = valeur('--jusqu-au')
    if fin:
        fin = datetime.date.fromisoformat(fin).strftime('%Y%m%d')
    a_imprimer = valeur('--select')
    if a_imprimer:
        for rang, (quoi, texte) in enumerate(selects(a_imprimer, fin).items(), 1):
            print(f"-- {rang}. {quoi}{' (base des échanges)' if quoi == 'echanges' else ''}\n{texte}\n")
        return 0
    greffe, base, sortie = valeur('--greffe'), valeur('--base'), valeur('--sortie')
    compare = '--comparer' in options
    chemins = [c for motif in options if not motif.startswith('--') for c in sorted(glob.glob(motif)) or [motif]]
    if not (greffe and re.fullmatch(r'\d{4}', greffe) and base and chemins):
        print(__doc__)
        return 1
    usage, hors, rapproches = calculer(exports(chemins, base, greffe), greffe)
    for fichier, lignes in usage.items():
        print(f"{fichier} : {sum(1 for n in lignes.values() if n)} lignes servies sur {len(lignes)}, {sum(lignes.values())} depuis 2025"
              + (f" ; hors inventaire : {len(hors[fichier])} codes, {sum(hors[fichier].values())}" if fichier in hors else ''))
    if rapproches:
        print(f'{rapproches} éditions de modèles propres au greffe {greffe}, comptées sur le modèle {GREFFE_INVENTAIRE} de même nom : texte non comparé')
    if compare:
        comparer(usage)
    if sortie:
        with open(sortie, 'w', encoding='utf-8', newline='\n') as f:
            f.write(f'# greffe\t{greffe}\t{base}\n')
            for fichier in usage:
                for marque, comptes in (('', usage[fichier]), ('hors ', hors.get(fichier, {}))):
                    f.writelines(f'{marque}{fichier}\t{cle}\t{n}\n' for cle, n in comptes.items())
        print(f'Relevé écrit : {sortie}')
    return 0


if __name__ == '__main__':
    sys.exit(main(sys.argv[1:]))
