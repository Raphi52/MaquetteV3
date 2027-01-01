// @vitest-environment node
// AUCUN ECRAN OUBLIE (plan-faba250a, lot 10, 23/12/2026) : une saisie commencee survit a la fermeture du programme si l'ecran la range par
// useBrouillon (web/README.md, « Une saisie commencée ne se perd pas »). Rien ne le rattrape s'il ne le fait pas : ce controle lit les
// SOURCES et rougit sur un ecran de l'aiguillage qui n'est ni garde ni declare ici sans saisie, et sur un champ que rien ne garde et qui
// n'est pas declare ici non plus, dans les ecrans comme hors d'eux (composants, plan de travail, accueil). Ce qui revient vraiment, ecran par ecran : les tests « Saisies… », « Reprises… » et composants/SaisieGardee.

import { describe, expect, it } from 'vitest'
import { champsDe } from './test/champs-saisis'

const sources = import.meta.glob<string>(['./**/*.tsx', '!./**/*.test.tsx', '!./test/**'], { query: '?raw', import: 'default', eager: true })

/** Les ecrans ou l'agent ne remplit rien qui puisse se perdre, et pourquoi. */
const SANS_SAISIE: Record<string, string> = {
  EcranActes: 'des critères et des lignes cochées, rien à remplir',
  EcranAide: 'une page à lire',
  EcranBodacc: 'des critères et des lignes cochées, rien à remplir',
  EcranConflits: 'deux filtres ; un conflit se tranche d’un clic, écrit aussitôt',
  EcranControleVidiged: 'des critères de contrôle ; le contrôle se lance d’un clic',
  EcranCorrespondances: 'une recherche dans la fiche des touches',
  EcranDocDemat: 'des documents à trier d’un clic, écrit aussitôt',
  EcranGestionAudiences: 'une recherche : PROC_GESTAUDS n’écrit rien',
  EcranHorsGreffe: 'une page à lire',
  EcranNonMaquette: 'un écran à venir, sans champ',
  EcranParametres: 'chaque réglage s’écrit au clic ; restent une plage à chercher et l’adresse d’un scanner à ajouter',
  EcranRecherche: 'une recherche ; joindre une pièce est un seul geste',
  EcranTeletransmission: 'un filtre ; relancer un envoi est un clic',
  EcranVerrous: 'un filtre ; lever un verrou est un clic',
  FormeConsultation: 'une fiche en lecture seule',
}

/** La meme raison pour plusieurs champs d'un fichier. */
const chacun = (fichier: string, champs: string, raison: string) => Object.fromEntries(champs.split(' ').map((c) => [`${fichier}.${c}`, raison]))

/** Les champs que useBrouillon ne garde pas : « Fichier.ce qui porte la valeur », et pourquoi rien ne s'y perd. Une recherche (type=search) n'a
 *  pas a y etre. Hors des ecrans, un champ dont la valeur va au C# ou a l'appelant dit OU elle est gardee. */
const CHAMPS_LIBRES: Record<string, string> = {
  'ChampCode.frappe': 'le texte en cours de frappe ; la valeur, elle, est remontee a chaque touche a la saisie gardee de l’ecran (FormeSaisie)',
  'InscritsDuDossier.select': 'un choix qui ajoute sa ligne a la liste de l’ecran, gardee par la saisie de FormeSaisie ; lui-meme reste vide',
  // ---- Ecrans : criteres et filtres, qui ne s'enregistrent pas
  'EcranCommandesWeb.filtre': 'filtre d’une liste de cases',
  ...chacun('EcranConflits', 'vue', 'filtres : à traiter ou traités, et la table'),
  'EcranControleVidiged.plafondTexte': 'critère', 'EcranControleVidiged.criteres': 'critères',
  'EcranCorrespondances.recherche': 'recherche', 'EcranCorrespondances.statut': 'filtre', 'EcranTeletransmission.mode': 'filtre',
  ...chacun('EcranGestionAudiences', 'dateDebut dateFin suppressionDu suppressionAu critType critChambre critSection critJuge critTypeCabinet '
    + 'critCodeCabinet critClassement maxTexte', 'critère'),
  'EcranGedJud.select': 'un destinataire proposé : le choisir l’ajoute aussitôt au courriel, que son brouillon garde',
  'EcranParametres.plages': 'où chercher les scanners', 'EcranParametres.adresse': 'ajoutée aussitôt tapée',
  'EcranMessagerie.lien': 'l’adresse d’un lien, posée dans le message par la petite fenêtre qui la demande',
  'EcranMessagerie.div': 'l’éditeur du texte d’un modèle : chaque frappe est rendue à l’écran, qui la garde (useFicheModifiee)',
  'EcranModelesCourriers.partout': 'la question posée au moment d’enregistrer un passage commun',
  'EcranRecherche.depotVoulu': 'où déposer un document : un seul geste avec le dépôt',
  'EcranRequisitions.filtreInscriptions': 'filtre d’une liste de cases', 'EcranTachesLot.filtreDe': 'filtre de la liste',
  'EcranVerrous.utilisateur': 'filtre', 'EcranVisibiliteRecherche.filtre': 'filtre des greffes', 'RechercheAffaire.c': 'critères de recherche',
  'commun.filtre': 'filtre d’une liste',

  // ---- Composants : ceux qui rendent la frappe a leur appelant, qui la garde et que ce controle lit aussi
  'Liste.valeur': 'la liste déroulante commune : son appelant tient la valeur', 'session.valeur': 'la case commune (Saisie) : son appelant tient la valeur',
  ...chacun('SaisieAdresse', 'valeur identite.civilite identite.nom identite.prenoms identite.dateNaissance identite.paysNaissance '
    + 'identite.departementNaissance identite.communeNaissance identite.nationalite adresse.pays adresse.numero adresse.complementNumero '
    + 'adresse.typeVoie adresse.voie adresse.complement adresse.boitePostale adresse.codePostal adresse.commune adresse.cedex',
    'rendu à chaque frappe à la forme qui l’emploie, gardé dans son brouillon (formes/commun.tsx)'),
  'ChampProbable.tape': 'ce qu’on tape pour trouver un choix ; le choix, lui, est rendu à l’écran',
  // ---- Composants : filtres, rangement
  ...chacun('BarreListe', 'filtre.valeur', 'recherche d’une liste'), 'ColonnesFiltres.filtresColonnes': 'filtre d’une colonne',
  'ColonnesFiltres.valeursMulti': 'cases d’un filtre de colonne', 'ListeModerne.cleActive': 'tri d’une liste', 'ListeModerne.filtre': 'filtre d’une liste de cases',
  'ListeModerne.nom': 'le nom d’une vue de liste, tapé et validé d’une traite : quitter la case l’abandonne, par choix',
  'Palette.saisie': 'la recherche Ctrl K', 'Palette.filtreGestes': 'filtre des gestes de Ctrl K',
  'ClasseurArbre.ligne.texte': 'renommer une pièce sur place : écrit en quittant la case (arbreRenommer)',
  // ---- Composants : saisies gardees ailleurs
  ...chacun('FicheInformationsDossier', 'valeur bloc.lignes.champs.valeur guide.valeur',
    'la fiche d’une affaire et la saisie guidée d’une tâche, tenues par le C# (Pont/FicheInformationsDossier.cs) et gardées sous AFFAIRE_FICHE et AFFAIRE_TACHE'),
  'FicheInformationsDossier.vue': 'filtre des champs de la fiche',
  'FilJarvitel.fils': 'quel échange est ouvert, rien à remplir', 'FilJarvitel.choix': 'quel échange est ouvert, rien à remplir',

  // ---- L'affaire (plan/) : tenue par le C#, gardee par Pont/SaisieTenue.cs
  ...chacun('Modales', 'vue.adresse vue.texte vue.canal vue.courriel vue.modeleCourriel', '« Écrire un courrier », gardé sous AFFAIRE_COURRIER'),
  'Modales.vue.destinataire': 'gardé sous AFFAIRE_COURRIER (« Écrire un courrier ») ou AFFAIRE_MAIL (« Envoyer par mail »)',
  'Modales.vue.message': '« Envoyer par mail », gardé sous AFFAIRE_MAIL',
  'Modales.vue.elements.coche': 'les cases du courrier vide, gardées avec « Écrire un courrier » sous AFFAIRE_COURRIER (champ « sans », Pont/PlanTravailActions.cs)',
  'Modales.vue.aussi.coche': 'les courriers à éditer en même temps, gardés avec « Écrire un courrier » sous AFFAIRE_COURRIER (champ « avec », Pont/PlanTravailActions.cs)',
  'Modales.vue.imprimante': 'l’imprimante choisie est retenue aussitôt pour l’agent (AccueilEtat.MemoriserImprimante)',
  ...chacun('Modales', 'vue.file vue.papier vue.exemplaires', 'le réglage d’UNE impression, choisi juste avant de la lancer : pas gardé'),
  ...chacun('SortiePieces', 'v.destinataires v.modele v.sujet v.corps', '« Envoyer par mail » une pièce d’un dossier du greffe, tenu par le C# (Pont/DossierDuGreffeSortie.cs) et gardé sous AFFAIRE_ENVOI_PIECES'),
  'SortiePieces.v.imprimante': 'l’imprimante choisie est retenue aussitôt pour l’agent (AccueilEtat.MemoriserImprimante)',
  'SortiePieces.v.exemplaires': 'le réglage d’UNE impression, choisi juste avant de la lancer : pas gardé',
  'SortiePieces.v.accepte': 'l’accord d’envoyer un document confidentiel : redemandé à chaque envoi, exprès',
  'Etapes.champs.valeur': 'les étapes d’une affaire de démonstration, jamais du greffe : écrites avec les réglages du poste (AccueilEtat.Saisies)',
  'Tache.tache.effets.coche': 'un effet coché à la main, gardé sous AFFAIRE_TACHE',
  'Editions.filtreLignes': 'filtre des lignes', 'ToutesActions.texte': 'recherche d’une action',
  ...chacun('Editions', 'c.code e e.exemplaires canal',
    'le panneau « Éditions » d’une affaire, tenu par le C# (Pont/PlanTravailEditions.cs) et gardé sous AFFAIRE_EDITIONS : lot 12'),
  'Enveloppes.Modèle du courriel': 'la même chose que le panneau « Éditions » : le choix part au C# (editionModifier), AFFAIRE_EDITIONS, lot 12',

  // ---- Accueil : rien a finir, chaque reglage est ecrit au geste
  'Menu.cherche': 'recherche d’un écran', 'Recherche.Rechercher partout': 'recherche : la première lettre ouvre Ctrl K',
  'Tuiles.vue.filtre': 'filtre de l’activité', ...chacun('Tuiles', 'vue.niveauMini vue.tri vue.limite', 'réglage d’une tuile, écrit au geste (Pont/Accueil.cs)'),
  'Reglages.couleur': 'le fond uni : écrit dans les préférences de l’agent un quart de seconde après le dernier mouvement (useFondUni, AccueilEtat.FondUni)',
  'Reglages.panneau.theme': 'réglage, écrit au geste', 'Reglages.valeur': 'les jauges des tailles, textes et icônes : écrites au geste (AccueilEtat.TailleTextes et TailleIcones)',
  ...chacun('Widgets', 'note.note.texte note.rappel', 'le pense-bête : écrit dans les préférences de l’agent moins d’une seconde après la frappe (useNote)'),
}

const CROCHET = /\b(useBrouillon|useFicheModifiee|useSession|useSaisieDeSession)\b\s*[<(]/

const nomDe = (chemin: string) => /(\w+)\.tsx$/.exec(chemin)![1]!
const parNom = (textes: Record<string, string>) => new Map(Object.entries(textes).map(([chemin, texte]) => [nomDe(chemin), texte]))
/** Les composants montes par ce fichier dont le nom commence par `debut`. */
const montes = (texte: string, debut: string) => [...new Set([...texte.matchAll(new RegExp(`<(${debut}[A-Z]\\w*)[\\s/>]`, 'g'))].map((m) => m[1]!))]

/** Ce que chaque ecran oublie est dit en une phrase qui dit quoi faire ; vide : rien d'oublie. */
function ecransOublies(textes: Record<string, string>, sansSaisie = SANS_SAISIE): string[] {
  const fichiers = parNom(textes)
  const ecrans = montes(fichiers.get('Aiguillage') ?? '', 'Ecran')
    .flatMap((e) => (e === 'EcranGenere' ? montes(fichiers.get(e) ?? '', 'Forme') : [e]))
  const deTrop = Object.keys(sansSaisie).filter((e) => !ecrans.includes(e)).map((e) => `${e} est déclaré sans saisie, mais l’aiguillage ne le monte plus : retirer sa ligne.`)
  return [...deTrop, ...ecrans.flatMap((e) => {
    const texte = fichiers.get(e) ?? ''
    // Sa saisie peut etre dans un morceau d'ecran qu'il monte (Demandes : demandes/TraitementDemande.tsx).
    const morceaux = [...texte.matchAll(/from '\.\/\w+\/(\w+)'/g)].map((m) => fichiers.get(m[1]!) ?? '')
    const garde = [texte, ...morceaux].some((t) => /\bdata-(saisie-tenue|forme)\b/.test(t) && CROCHET.test(t))
    if (e in sansSaisie) return garde ? [`${e} garde sa saisie ET est déclaré sans saisie : retirer sa ligne de SANS_SAISIE.`] : []
    return garde ? [] : [`${e} n’est ni gardé ni déclaré : ce que l’agent y remplit se perdrait à la fermeture. Le convertir (web/README.md, `
      + '« Convertir un écran fait main » : useBrouillon, puis data-saisie-tenue sur sa racine), ou, s’il n’y a rien à remplir, le déclarer dans '
      + 'SANS_SAISIE (src/saisiesGardees.test.ts) avec sa raison.']
  })]
}

/** « Fichier.ce qui porte la valeur » de chaque champ que rien ne garde. Un morceau d'ecran (ecrans/) rend souvent la frappe a l'ecran qui le
 *  monte, lu lui aussi : son parametre n'y est pas une question. Hors des ecrans, il faut dire ou la valeur va. */
function champsNonGardes(textes: Record<string, string>): string[] {
  return [...new Set(Object.entries(textes).flatMap(([chemin, texte]) => champsDe(chemin, texte)
    .filter((c) => !chemin.startsWith('./ecrans/') || c.porteur === 'etat' || c.porteur === 'aucun')
    .map((c) => `${nomDe(chemin)}.${c.nom}`)))]
}

describe('Chaque ecran garde sa saisie, ou dit pourquoi il n\'en a pas', () => {
  it('aucun ecran de l\'aiguillage n\'est oublie', () => {
    expect(montes(parNom(sources).get('Aiguillage') ?? '', 'Ecran').length).toBeGreaterThan(35)   // garde-fou contre une lecture vide
    expect(ecransOublies(sources)).toEqual([])
  })

  it('aucun champ, d\'un ecran, d\'un composant, du plan de travail ou de l\'accueil, n\'est perdu sans etre declare', () => {
    for (const dossier of ['ecrans', 'composants', 'plan', 'accueil']) expect(Object.keys(sources).some((c) => c.startsWith(`./${dossier}/`))).toBe(true)
    const trouves = champsNonGardes(sources)
    expect(trouves.filter((c) => !(c in CHAMPS_LIBRES)).map((c) => `${c} : rien ne garde ce champ, il se perdrait à la fermeture. Le ranger par `
      + 'useBrouillon (web/README.md), ou le déclarer dans CHAMPS_LIBRES (src/saisiesGardees.test.ts) avec l’endroit qui le garde, ou la raison de ne pas le garder.')).toEqual([])
    expect(Object.keys(CHAMPS_LIBRES).filter((c) => !trouves.includes(c))).toEqual([])   // une declaration sans objet se retire
  })

  it('un ecran neuf fait main rougit, tant qu\'il n\'est ni converti ni declare', () => {
    const avec = (ecran: string) => ({ './plan/Aiguillage.tsx': 'function Aiguillage() { return <EcranNeuf key={cle} /> }', './ecrans/EcranNeuf.tsx': ecran })
    const faitMain = avec('function EcranNeuf() { const [nom, setNom] = useState(\'\')\nreturn <div><input value={nom} onChange={(e) => setNom(e.target.value)} /></div> }')
    expect(ecransOublies(faitMain, {})).toEqual([expect.stringContaining('EcranNeuf n’est ni gardé ni déclaré')])
    expect(champsNonGardes(faitMain)).toEqual(['EcranNeuf.nom'])
    expect(ecransOublies(faitMain, { EcranNeuf: 'une raison' })).toEqual([])
    const converti = avec('function EcranNeuf() { const [nom, setNom] = useBrouillon(\'nom\', \'\')\nreturn <div data-saisie-tenue=""><input value={nom} onChange={(e) => setNom(e.target.value)} /></div> }')
    expect([ecransOublies(converti, {}), champsNonGardes(converti)]).toEqual([[], []])
  })

  it('un champ calcule depuis un etat, hors des ecrans, rougit aussi (le complement de Jarvitel, 23/12/2026)', () => {
    const fil = (crochet: string) => ({ './composants/Fil.tsx': `export function Fil({ fil, limite }) {
      const [brouillons, setBrouillons] = ${crochet}
      const texte = fil ? brouillons[fil.suivi] ?? '' : ''
      return <textarea maxLength={limite} value={texte} onChange={(e) => setBrouillons({ ...brouillons, [fil.suivi]: e.target.value })} />
    }` })
    expect(champsNonGardes(fil('useState<Record<string, string>>({})'))).toEqual(['Fil.brouillons'])
    expect(champsNonGardes(fil('useBrouillon<Record<string, string>>(\'textes\', {})'))).toEqual([])
  })

  it('hors des ecrans, un champ qui va au C# par un geste doit dire qui le garde ; une case sans valeur aussi', () => {
    expect(champsNonGardes({ './plan/Mail.tsx': 'const Mail = ({ vue, plan }) => <Saisie valeur={vue.objet} changer={(v) => plan(\'objet\', v)} />',
      './accueil/Libre.tsx': 'const Libre = () => <textarea aria-label="Note" />' })).toEqual(['Mail.vue.objet', 'Libre.Note'])
  })
})
