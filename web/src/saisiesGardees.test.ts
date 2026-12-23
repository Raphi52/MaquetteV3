// AUCUN ECRAN OUBLIE (plan-faba250a, lot 10, 23/12/2026) : une saisie commencee survit a la fermeture du programme si l'ecran la range par
// useBrouillon (web/README.md, « Une saisie commencée ne se perd pas »). Rien ne le rattrape s'il ne le fait pas : ce controle lit les
// SOURCES et rougit sur un ecran de l'aiguillage qui n'est ni garde ni declare ici sans saisie, et sur un champ tenu par useState qui n'est
// pas declare ici non plus. Ce qui revient vraiment, ecran par ecran : les tests « Saisies… », « Reprises… » et composants/SaisieGardee.

import { describe, expect, it } from 'vitest'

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

/** Les champs tenus par useState, qui ne reviennent donc pas : « Ecran.nom de l'etat ». Les recherches (type=search, filtre d'une liste) n'ont
 *  pas a y etre. */
const CHAMPS_LIBRES: Record<string, string> = {
  'EcranConflits.vue': 'filtre', 'EcranControleVidiged.plafondTexte': 'critère', 'EcranControleVidiged.criteres': 'critères',
  'EcranCorrespondances.recherche': 'recherche', 'EcranCorrespondances.statut': 'filtre', 'EcranTeletransmission.mode': 'filtre',
  'EcranVerrous.utilisateur': 'filtre', 'RechercheAffaire.c': 'critères de recherche',
  ...Object.fromEntries(['dateDebut', 'dateFin', 'suppressionDu', 'suppressionAu', 'critType', 'critChambre', 'critSection', 'critJuge',
    'critTypeCabinet', 'critCodeCabinet', 'critClassement', 'maxTexte'].map((c) => [`EcranGestionAudiences.${c}`, 'critère'])),
  'EcranParametres.plages': 'où chercher les scanners', 'EcranParametres.adresse': 'ajoutée aussitôt tapée',
  'EcranMessagerie.lien': 'l’adresse d’un lien, posée dans le message par la petite fenêtre qui la demande',
  'EcranModelesCourriers.partout': 'la question posée au moment d’enregistrer un passage commun',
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

/** « Ecran.etat » de chaque champ tenu par useState. */
function champsNonGardes(textes: Record<string, string>): string[] {
  return Object.entries(textes).filter(([chemin]) => chemin.startsWith('./ecrans/')).flatMap(([chemin, texte]) => {
    const etats = new Set([...texte.matchAll(/const \[(\w+)(?:, \w+)?\] = useState\b/g)].map((m) => m[1]))
    const balises = [...texte.matchAll(/<(?:input|textarea|select|Champ\w*|Saisie)\b[\s\S]*?(?:onChange|onInput|changer|poser|\/>)/g)].map((m) => m[0])
    return balises.filter((b) => !/type="search"|__filtre"/.test(b))
      .flatMap((b) => { const etat = /\b(?:value|checked|valeur)=\{(\w+)/.exec(b)?.[1]; return etat && etats.has(etat) ? [`${nomDe(chemin)}.${etat}`] : [] })
  })
}

describe('Chaque ecran garde sa saisie, ou dit pourquoi il n\'en a pas', () => {
  it('aucun ecran de l\'aiguillage n\'est oublie', () => {
    expect(montes(parNom(sources).get('Aiguillage') ?? '', 'Ecran').length).toBeGreaterThan(35)   // garde-fou contre une lecture vide
    expect(ecransOublies(sources)).toEqual([])
  })

  it('aucun champ n\'est tenu par useState sans etre declare', () => {
    const trouves = [...new Set(champsNonGardes(sources))]
    expect(trouves.filter((c) => !(c in CHAMPS_LIBRES)).map((c) => `${c} : ce champ est tenu par useState, il se perdrait à la fermeture. Le `
      + 'ranger par useBrouillon (web/README.md), ou le déclarer dans CHAMPS_LIBRES (src/saisiesGardees.test.ts) si c’est une recherche ou un critère.')).toEqual([])
    expect(Object.keys(CHAMPS_LIBRES).filter((c) => !trouves.includes(c))).toEqual([])   // une declaration sans objet se retire
  })

  it('un ecran neuf fait main rougit, tant qu\'il n\'est ni converti ni declare', () => {
    const avec = (ecran: string) => ({ './plan/Aiguillage.tsx': 'case \'X\': return <EcranNeuf key={cle} />', './ecrans/EcranNeuf.tsx': ecran })
    const faitMain = avec('const [nom, setNom] = useState(\'\')\nreturn <div><input value={nom} onChange={(e) => setNom(e.target.value)} /></div>')
    expect(ecransOublies(faitMain, {})).toEqual([expect.stringContaining('EcranNeuf n’est ni gardé ni déclaré')])
    expect(champsNonGardes(faitMain)).toEqual(['EcranNeuf.nom'])
    expect(ecransOublies(faitMain, { EcranNeuf: 'une raison' })).toEqual([])
    const converti = avec('const [nom, setNom] = useBrouillon(\'nom\', \'\')\nreturn <div data-saisie-tenue=""><input value={nom} onChange={(e) => setNom(e.target.value)} /></div>')
    expect([ecransOublies(converti, {}), champsNonGardes(converti)]).toEqual([[], []])
  })
})
