// LE PANNEAU DES EDITIONS de la vue du dossier (demandes du 03/12/2026, conv-2338 :
// « fais-en un right panel comme le right panel suivi », puis « essaye plutot en bottom
// panel que se deplie aussi » : en colonne, il se serrait a cote du suivi). Il court en BAS
// de la vue, sous l'arbre, le document et le suivi :
//   - la BARRE, toujours la : « Editions » et leur nombre ; un clic deplie ou replie ;
//   - le TABLEAU (/draft du 03/12/2026, proposition « Confort » retenue) : une ligne par
//     destinataire et son document, une colonne par canal (Impression, Coffre-fort, Courriel,
//     Tribunal digital) avec son icone et son total. Dans chaque case, un CHAMP qui porte son
//     interrupteur : l'interrupteur bascule le canal, taper une valeur l'allume, vider le
//     champ l'eteint (regle appliquee par le C#). Un canal sans valeur ni coche se reduit a
//     un tiret (proposition 5, plus bas).
// Les colonnes sont celles de RIG v2 (PROC_TABLEAU_LOT3 : TreeviewEditions.cs) ; le detail du
// destinataire (OPE_DESTINATAIRE) et les reglages d'impression restent lisibles en infobulle.
// Le REPLI, la HAUTEUR et les editions sont tenus par le C# (Pont/PlanTravailEditions.cs) :
// chaque changement y part tout de suite (geste « editionModifier »). Avec le serveur, pour une
// affaire ouverte depuis la base, les lignes sont ses editions EN ATTENTE lues dans la file
// (plan-8b84ee34, lot 3) : une case que RIG v2 ne laisse plus changer arrive FIGEE (interrupteur
// et champ inertes, le motif en infobulle) ; sinon, ce sont celles de la demonstration.
// LA BARRE (demande du 03/12/2026) est TOUJOURS EN BAS du panneau, replie comme deplie : le
// tableau s'ouvre AU-DESSUS d'elle, et son bouton « Envoyer » reste exactement au meme endroit
// (« Annuler » retire et « Valider » renomme « Envoyer », demande du 04/12/2026). Envoyer est
// bloque tant qu'une erreur (regles de RIG v2, calculees par le C#) reste ; ce qu'il a fait --
// les editions enregistrees, le refus du serveur, ou rien sur la demonstration -- se lit dans la barre.
// LES SUGGESTIONS (demande du 04/12/2026, « faut de l'autocomplete dans mon panel d'editions ») : le champ de chaque canal
// ouvre, pendant la frappe, la liste de son canal que le C# remplit (SuggestionsDesEditions : imprimantes du greffe,
// valeurs des editions lues), filtree par ce qu'on tape ; choisir une valeur la remonte comme une frappe. La liste est
// celle de ChampSuggere, calee sous le cadre de la case (« cet autocomplete est super moche », 04/12/2026 : le
// <datalist> natif s'ouvrait en bulle noire). L'historique de saisie du navigateur n'y entre pas (autocomplete off).
// La liste de l'Impression et du Coffre-fort finit par un bouton « Ajouter une imprimante… » / « Ajouter un coffre-fort… »
// (05/12/2026) : il ouvre un menu avec recherche sur les imprimantes et les coffres-forts que le greffe connait (le catalogue du
// C#, SuggestionsEditions.Catalogue). L'entree choisie va dans le champ ; si la liste ne l'avait pas, le geste
// « editionAjouterValeur » la retient dans les preferences de l'agent (AccueilEtat.ValeursEditions), proposee ensuite partout.
// AJOUTER ET RETIRER UN DESTINATAIRE (demande du 05/12/2026, « faut pouvoir ajouter et supprimer un destinataire aussi »,
// plan-b3b4f134 lot 1). RIG v2 (PROC_TABLEAU_LOT3, TreeviewEditions.cs) : « Ajouter un destinataire pour cette edition » ouvre
// OPE_ChoixDestinataire (les destinataires de la source, puis les institutionnels, avec une recherche) et la nouvelle edition
// reprend le DOCUMENT de l'edition choisie (IEditionNouvelleEdition). Ici, le bouton « + Ajouter un destinataire » sous le
// tableau ouvre le menu des destinataires que le C# propose (le menu de ChampSuggere : MenuRecherche), puis celui du document
// si l'affaire en a plusieurs (OPE_ChoixEdition) ; geste « editionAjouterDestinataire ». Chaque ligne a sa corbeille (geste
// « editionSupprimer ») : retiree, elle reste barree, inerte, avec « Retablir » (« editionRetablir ») et ne compte plus ; une
// ligne ajoutee porte « nouvelle ». Une ligne que RIG v2 refuse de supprimer n'a pas de corbeille, son motif en infobulle.
// LE MODELE DU COURRIEL (demande du 10/12/2026, conv-2444) : la case Courriel porte, apres l'adresse, la liste des modeles du
// greffe (ModeleCourriel, plus bas) ; un courriel coche sans modele est une erreur du C#, comme au serveur.
// fix-ok: pas un correctif -- fonction ecrite en plusieurs pas (proprietes, barre, vide, case figee), chacun pour le lot 3.
// fix-ok: pas un correctif -- l'ajout et le retrait d'un destinataire (plan-b3b4f134 lot 1), ecrits en plusieurs pas.
// MONTE AILLEURS (`integre`, demande du 10/12/2026, conv-2445 : « on a un bloc edition dans la vue d'un dossier ») : la marche
// « Edition » d'une commande web montre ce meme panneau, dans le flux de sa page -- ni poignee ni hauteur, et pas d'« Envoyer » :
// c'est Valider, en pied de la commande, qui envoie. Sans `integre`, la vue du dossier ne change pas.
// LA PROPOSITION 5 « COLONNE VIDE REPLIEE » (/draft conv-2446, plan-b3a40c25 lot 1) : a gauche, la LISTE DES DOCUMENTS des lignes
// (ordre d'apparition : nom, nombre de destinataires, canaux qui partent, « à régler » quand une erreur touche une de ses lignes) ;
// le tableau, a droite, n'a que les lignes du document choisi et ses totaux. Chaque case est une PASTILLE (pleine : part ; contour :
// valeur connue qui ne part pas ; vide : un tiret qui ouvre le champ au clic) dont l'icone du canal est l'interrupteur. L'Impression
// qui part porte le choix Simple · LR · LRAR (geste « editionModifier », champ `mode` ; pas en `integre`, la commande web l'ignore).
// Un canal sans aucune adresse ni coche dans le document se replie en « + », qu'un clic rouvre jusqu'au document suivant.
// LES « + » A DROITE ET LE SEPARATEUR (demandes du 10/12/2026, conv-2446, plan-b3a40c25 lot 4) : les colonnes repliees passent
// apres les ouvertes, juste avant la corbeille ; entre deux colonnes ouvertes de l'en-tete, un separateur (PoigneeColonne) donne a
// celle de gauche ce qu'il prend a sa voisine. Ces largeurs valent par canal tant que le panneau est monte, sans passer par le C#.
// DOCUMENTS OU DESTINATAIRES (demande du 17/12/2026, conv-2682 : « dans la partie de gauche il me faut pouvoir choisir entre document
// et destinataire et que ca switch le bloc de mode ») : en tete de la liste de gauche, deux choix (RANGEMENTS). Par document, rien ne
// change ; par destinataire, la liste porte les destinataires (nom, qualite, nombre de documents, canaux, « à régler ») et le tableau
// les documents de celui qu'on choisit, memes cases et memes gestes ; sous le tableau, « Ajouter un document » les lui propose.
// LES ENVELOPPES (/draft conv-2687, 17/12/2026) : un troisieme choix, « Enveloppes », remplace le tableau par une scene ou chaque
// destinataire est une enveloppe qu'on relit puis qu'on cachette (enveloppes/Enveloppes.tsx). Elle couvre la vue du dossier ; la barre et
// « Envoyer » ne changent pas, et le tableau revient d'un clic. Pas dans une commande web (`integre`), ou le panneau est dans la page.
// FILTRER ET COCHER PLUSIEURS LIGNES (plan-d19f5870, lot 6, 17/12/2026 : « dans toutes mes listes je dois pouvoir les filtrer et tout
// selectionner ») : des que le tableau du document (ou du destinataire) a au moins deux lignes, un champ « Filtrer les lignes… » les
// resserre (nom de la ligne, document, destinataire, valeurs des canaux) et chaque ligne a sa case ronde (useSelectionListe), « Tout
// cocher » dans l'en-tete de la premiere colonne. Les cases vivent DANS les cellules existantes : la grille, ses separateurs et ses
// colonnes ne changent pas. Sous le tableau, la barre de selection retire (« editionSupprimer ») ou retablit (« editionRetablir ») les
// lignes cochees qui s'y pretent, une par une comme la corbeille, puis les copie (« Copier », texte tabule collable dans Excel) ou les
// exporte (« Exporter », CSV) : les lignes cochees ET montrees, les colonnes ouvertes du tableau en en-tetes (lot 8). Une seule ligne,
// ou les enveloppes : rien de tout cela.

import { Fragment, useEffect, useId, useRef, useState } from 'react'
import type { CSSProperties, ReactNode, RefObject } from 'react'
import { ChampSuggere } from '../composants/ChampSuggere'
import {
  actionsExportCopie, BarreSelection, normaliser, useSelectionListe, type ActionLigne, type EtatSelection,
} from '../composants/ListeModerne'
import { MenuRecherche, type EntreeMenu } from '../composants/MenuRecherche'
import { PoigneeColonne } from '../composants/PoigneeColonne'
import { Saisie } from '../session'
import { Reprise } from './Reprise'
import { CANAUX, etatCanal, MODES, nomEtQualite, trait, type Canal, type CodeCanal } from './canauxEdition'
import { Enveloppes } from './enveloppes/Enveloppes'
import { RELEVE_VIDE, type Releve } from './enveloppes/modele'
import type { CatalogueChamp, EntreeCatalogue } from '../composants/ChampSuggere'
import type {
  DestinataireEdition, DetailEdition, DocumentAjoutable, EditionErreur, EditionFigee, GestePlan, LigneEdition, SuggestionsEditions,
} from './types'

export { CANAUX, etatCanal } from './canauxEdition'

export interface ProprietesEditions {
  editions: LigneEdition[]
  /** Replie en bas (geste « editionsReplier ») : il n'en reste que la barre, qui le rouvre. */
  replie?: boolean
  /** La hauteur du panneau deplie, en pixels, poignee et barre comprises (geste « editionsHauteur »). */
  hauteur?: number
  /** Les erreurs qui bloquent « Envoyer », chacune sur sa ligne et son canal. */
  erreurs?: EditionErreur[]
  /** Les cases qu'on ne peut plus changer (editions lues dans la file de la base), chacune avec son motif. */
  figees?: EditionFigee[]
  /** Ce que le tableau dit sans edition. */
  vide?: string
  /** Ce que la barre dit apres « Envoyer ». */
  avis?: string | null
  /** Ce que le champ de chaque canal suggere pendant la saisie. */
  suggestions?: SuggestionsEditions
  /** Les destinataires que le bouton « Ajouter un destinataire » propose ; vide, pas de bouton. */
  destinataires?: readonly DestinataireEdition[]
  /** Les documents de l'affaire lus dans la base, que le choix du document propose apres ceux du tableau. */
  documents?: readonly DocumentAjoutable[]
  /** L'affaire, que portent les enveloppes et leurs feuilles. */
  affaire?: { numero: string, objet: string }
  /** Combien d'envois ont reussi sur l'affaire : les enveloppes s'envolent quand il monte. */
  envois?: number
  /** Ce que l'agent avait change est revenu apres une fermeture : ce que le C# en dit (Reprise.tsx). */
  reprise?: string | null | undefined
  plan: GestePlan
  /** Monte dans un autre ecran (la marche « Edition » d'une commande web) : ni poignee ni hauteur fixee, et pas d'« Envoyer »,
   *  l'ecran a le sien (Valider). */
  integre?: boolean
  /** La ligne que le ruban de l'entete vise (sa place dans le tableau du C#) ; -1, aucune. Absent avec `choisir` : pas de ruban. */
  choisie?: number
  /** Une ligne touchee -- un clic, ou le curseur dans une de ses cases : le ruban la suit. */
  choisir?: (ligne: number) => void
  /** Combien de fois le ruban a demande « Ajouter un destinataire » : quand il monte, le menu s'ouvre. */
  ajouts?: number
  actionsPiece?: (ligne: number) => ReactNode
}

const SANS_AFFAIRE = { numero: '', objet: '' }
const SANS_SUGGESTION: SuggestionsEditions = { imp: [], cof: [], mel: [], trib: [], catalogue: { imp: [], cof: [] } }

/** Le menu du bouton « Ajouter » de chaque canal qui en a un : ses mots ; ses entrees viennent du catalogue du C#. */
const MENUS: Partial<Record<CodeCanal, Omit<CatalogueChamp, 'entrees' | 'ajouter'>>> = {
  imp: { bouton: 'Ajouter une imprimante', titre: 'Imprimantes du greffe', recherche: 'Rechercher une imprimante' },
  cof: { bouton: 'Ajouter un coffre-fort', titre: 'Coffres-forts du greffe', recherche: 'Rechercher un coffre-fort ou son titulaire' },
}

/** Ce que la liste de gauche range : les documents (au depart) ou les destinataires ; le tableau montre l'autre, ligne a ligne. */
type Rangement = 'document' | 'destinataire'
/** Ce qui change d'un rangement a l'autre. */
interface MotsRangement {
  /** Le choix en tete de la liste, et le nom de celle-ci. */
  nom: string
  /** Ce que chaque entree de la liste compte : ses lignes qui partiront. */
  compte: (n: number) => string
  /** Ce qui range une ligne du tableau du C# dans la liste, et ce que sa premiere colonne montre. */
  entree: (e: LigneEdition) => string
  ligne: (e: LigneEdition) => string
  /** La premiere colonne : sa cle (sa largeur), et son article pour les infobulles (« ce document »). */
  colonne: 'dest' | 'doc'
  ce: string
  /** L'infobulle des cases d'une ligne retiree, inertes jusqu'a « Retablir ». */
  retiree: string
}
const RANGEMENTS: Record<Rangement, MotsRangement> = {
  document: {
    nom: 'Documents', compte: (n) => nombreDestinataires(n), entree: (e) => e.nomDocument, ligne: (e) => e.destinataire,
    colonne: 'dest', ce: 'ce destinataire', retiree: 'Destinataire retiré : rétablissez-le pour modifier cette case.',
  },
  destinataire: {
    nom: 'Destinataires', compte: (n) => nombreDocuments(n), entree: (e) => e.destinataire, ligne: (e) => e.nomDocument,
    colonne: 'doc', ce: 'ce document', retiree: 'Document retiré : rétablissez-le pour modifier cette case.',
  },
}
/** Le dernier rangement choisi, retenu par la fenetre (sessionStorage) : le panneau est remonte a chaque affaire et la page peut se
 *  recharger (dev.ps1), le choix reste, comme le repli et la hauteur que tient le C#. */
const CLE_RANGEMENT = 'rig-editions-rangement'
/** Le choix « Enveloppes », retenu de meme : le rangement d'avant reste, pour y revenir. */
const CLE_ENVELOPPES = 'rig-editions-enveloppes'
const rangementRetenu = (): Rangement => sessionStorage.getItem(CLE_RANGEMENT) === 'destinataire' ? 'destinataire' : 'document'

/** Une colonne que le separateur de l'en-tete regle : la premiere (le destinataire ou le document), ou un canal ouvert. */
type CleColonne = MotsRangement['colonne'] | CodeCanal
/** La largeur d'origine de chaque colonne ouverte : un minimum lisible, puis sa part (fr) de la place qui reste. Une colonne repliee
 *  prend 34 px, la corbeille 76 px. */
const LARGEURS: Record<CleColonne, { min: number, part: number }> = {
  dest: { min: 170, part: 1.1 }, doc: { min: 200, part: 1.7 }, imp: { min: 250, part: 1.4 }, cof: { min: 150, part: 1 }, mel: { min: 170, part: 1.1 }, trib: { min: 140, part: .8 },
}
/** La part d'une colonne : celle que l'agent a reglee, sinon celle d'origine. */
const partDe = (parts: Partial<Record<CleColonne, number>>, cle: CleColonne) => parts[cle] ?? LARGEURS[cle].part
/** Une part a quatre decimales : le gabarit de la grille reste lisible. */
const arrondi = (part: number) => Math.round(part * 10000) / 10000

/** Le « + » d'une colonne repliee. */
const PLUS = <svg className="rig-editions__plus" viewBox="0 0 24 24" aria-hidden="true" {...trait}><path d="M12 5v14M5 12h14"></path></svg>
/** Le triangle de « à régler », comme celui des erreurs de la barre. */
const ALERTE = (
  <svg className="rig-editions__alerte" viewBox="0 0 24 24" aria-hidden="true" {...trait}>
    <path d="M12 3 22 20H2z"></path><path d="M12 10v4"></path><path d="M12 17v.5"></path>
  </svg>
)

/** Un canal sans adresse ni coche sur aucune de ces lignes : sa colonne se replie. */
const sansAdresse = (lignes: readonly { e: LigneEdition }[], code: CodeCanal) => lignes.every(({ e }) => {
  const { coche, valeur } = etatCanal(e, code)
  return !coche && valeur.trim().length === 0
})

/** Le saut de ligne d'une infobulle. */
const SAUT = String.fromCharCode(10)

/** « 1 édition », « 8 éditions ». */
function nombreEditions(n: number): string {
  return n + (n === 1 ? ' édition' : ' éditions')
}

export function EditionsDossier({ editions, replie = false, hauteur = 360, erreurs = [], figees = [],
  vide = 'Aucune édition sur ce dossier.', avis = null, suggestions = SANS_SUGGESTION, destinataires = [], documents = [],
  affaire = SANS_AFFAIRE, envois = 0, reprise = null, plan, integre = false, actionsPiece, choisie = -1, choisir: choisirLigne, ajouts = 0 }: ProprietesEditions) {
  // Le glissement de la poignee : le point de saisie et la hauteur RENDUE a cet instant (la
  // feuille plafonne le panneau sous la hauteur du C# dans une fenetre basse : partir de
  // celle-ci ferait sauter le bord). Le pointeur est capture par la poignee : il la suit
  // meme quand il passe sur le document ou sort de la fenetre.
  const glisse = useRef<{ y: number, hauteur: number } | null>(null)
  // Ce que la liste range, l'entree que l'agent a choisie dans chaque rangement (null : la premiere), et les colonnes repliees qu'il
  // a rouvertes pour une entree.
  const [par, poserPar] = useState(rangementRetenu)
  const [choisies, poserChoisies] = useState<Record<Rangement, string | null>>({ document: null, destinataire: null })
  const [rouvertes, poserRouvertes] = useState<{ entree: string, canaux: readonly CodeCanal[] }>({ entree: '', canaux: [] })
  const mots = RANGEMENTS[par]
  // Les enveloppes a la place du tableau, et ou en est leur relecture : elle survit a un detour par le tableau.
  const [enEnveloppes, poserEnEnveloppes] = useState(() => sessionStorage.getItem(CLE_ENVELOPPES) === 'oui')
  const [releve, poserReleve] = useState<Releve>(RELEVE_VIDE)
  // Les parts que l'agent a donnees aux colonnes avec les separateurs, par canal (pas par document), et la cellule d'en-tete de
  // chaque colonne ouverte : le separateur y lit la largeur rendue au debut de son geste.
  const [parts, poserParts] = useState<Partial<Record<CleColonne, number>>>({})
  const cellules: Record<CleColonne, RefObject<HTMLDivElement | null>> = {
    dest: useRef(null), doc: useRef(null), imp: useRef(null), cof: useRef(null), mel: useRef(null), trib: useRef(null),
  }
  // Les lignes du tableau (retirees comprises : elles restent jusqu'a Envoyer, qui les supprime), et celles qui partiront.
  const lignes = editions.filter((e) => !e.estGroupe).length
  // « Ajouter un destinataire » du ruban : le panneau s'ouvre sur son tableau (pas les enveloppes), qui deroule alors le menu.
  const ajoutsVus = useRef(ajouts)
  const [aAjouter, poserAAjouter] = useState(false)
  useEffect(() => {
    if (ajouts === ajoutsVus.current) return
    ajoutsVus.current = ajouts
    if (replie) plan('editionsDeplier')
    montrerEnveloppes(false)
    poserAAjouter(true)
  }, [ajouts]) // eslint-disable-line react-hooks/exhaustive-deps
  const nombre = editions.filter((e) => !e.estGroupe && !e.retiree).length
  // Chaque ligne garde sa place dans le tableau du C# (`ligne`, groupes compris) : les gestes et les erreurs s'y rapportent.
  const parLigne = editions.flatMap((e, ligne) => e.estGroupe ? [] : [{ e, ligne }])
  const nomsDe = (r: Rangement) => [...new Set(parLigne.map(({ e }) => RANGEMENTS[r].entree(e)))]
  const entrees = nomsDe(par).map((nom) => {
    const siennes = parLigne.filter(({ e }) => mots.entree(e) === nom)
    const actives = siennes.filter(({ e }) => !e.retiree)
    // « Nom (Qualité) » : un destinataire seulement, un document garde son nom entier (« … (EP n 16) »).
    const [titre, qualite] = par === 'destinataire' ? nomEtQualite(nom) : [nom, null]
    return {
      nom, titre, qualite, lignes: siennes, compte: actives.length,
      canaux: CANAUX.filter((c) => actives.some(({ e }) => etatCanal(e, c.code).coche)),
      aRegler: erreurs.some((x) => actives.some(({ ligne }) => ligne === x.ligne)),
    }
  })
  const affiche = entrees.find((d) => d.nom === choisies[par]) ?? entrees[0]
  // Le filtre et la selection des lignes du tableau, des deux lignes (lot 6) : les lignes montrees, et les cles (`ligne`) cochables.
  const [filtreLignes, poserFiltreLignes] = useState('')
  const plusieurs = affiche !== undefined && affiche.lignes.length >= 2
  const cherche = plusieurs ? normaliser(filtreLignes.trim()) : ''
  const montrees = affiche === undefined ? [] : cherche === '' ? affiche.lignes
    : affiche.lignes.filter(({ e }) => normaliser(texteLigne(e)).includes(cherche))
  const selection = useSelectionListe(plusieurs ? montrees.map(({ ligne }) => String(ligne)) : [])
  const cochees = montrees.filter(({ ligne }) => selection.estCochee(String(ligne)))
  // fix-ok: cause mesuree (Editions.test.tsx:900 rouge) -- une colonne rouverte restait ouverte au retour sur le document : les rouvertes valent pour UNE entree.
  const ouvertes = affiche !== undefined && rouvertes.entree === affiche.nom ? rouvertes.canaux : []
  const repliees = affiche === undefined ? [] : CANAUX.filter((c) => !ouvertes.includes(c.code) && sansAdresse(affiche.lignes, c.code))
  // L'ordre des colonnes, en-tete, lignes et grille ensemble : les ouvertes dans l'ordre des canaux, puis les « + » des repliees,
  // toujours a droite, juste avant la corbeille (capture de l'utilisateur du 10/12/2026, demande-plus-a-droite.png).
  const deplies = CANAUX.filter((c) => !repliees.includes(c))
  const colonnes = [...deplies, ...repliees]
  const reglables: CleColonne[] = [mots.colonne, ...deplies.map((c) => c.code)]
  const gabarit = [
    ...reglables.map((cle) => `minmax(${LARGEURS[cle].min}px, ${partDe(parts, cle)}fr)`), ...repliees.map(() => '34px'), '76px',
  ].join(' ')
  // Le separateur entre deux colonnes ouvertes : la largeur qu'il donne a celle de gauche est prise a sa voisine de droite (ou
  // rendue), sans passer sous le minimum de celle-ci ; la somme de leurs parts ne bouge pas, les autres colonnes non plus. Leur
  // largeur rendue convertit les pixels en parts. Double-clic (null) : les largeurs d'origine de toutes les colonnes.
  const regler = (gauche: CleColonne, droite: CleColonne) => (largeur: number | null) => {
    if (largeur === null) { poserParts({}); return }
    const paire = (cellules[gauche].current?.getBoundingClientRect().width ?? 0) + (cellules[droite].current?.getBoundingClientRect().width ?? 0)
    // Rien de rendu (panneau sans mise en page) : aucune largeur a partager.
    if (paire <= 0) return
    const voulue = Math.min(largeur, paire - LARGEURS[droite].min)
    poserParts((p) => {
      const somme = partDe(p, gauche) + partDe(p, droite)
      const part = arrondi(somme * voulue / paire)
      return { ...p, [gauche]: part, [droite]: arrondi(somme - part) }
    })
  }
  const nomColonne = (cle: CleColonne) => cle === 'dest' ? 'Destinataire' : cle === 'doc' ? 'Document' : CANAUX.find((c) => c.code === cle)!.nom
  // Un separateur au bord droit de chaque colonne ouverte qui a une colonne ouverte a sa droite : ni sur un « + », ni sur la corbeille.
  const separateurs = reglables.slice(0, -1).map((gauche, i) => {
    const droite = reglables[i + 1]!
    return (
      <PoigneeColonne key={gauche} className={`rig-editions__separateur rig-editions__separateur--${i + 1}`}
                      libelle={'Redimensionner la colonne ' + nomColonne(gauche)} colonne={cellules[gauche]}
                      min={LARGEURS[gauche].min} resteMin={LARGEURS[droite].min} changer={regler(gauche, droite)} />
    )
  })
  // Une autre entree : ses colonnes vides sont repliees de nouveau.
  const replier = () => poserRouvertes({ entree: '', canaux: [] })
  const choisir = (nom: string) => {
    poserChoisies((c) => ({ ...c, [par]: nom }))
    if (nom !== affiche?.nom) { replier(); poserFiltreLignes('') }
  }
  // L'autre rangement s'ouvre sur ce qu'on regardait : l'entree qu'on y avait choisie si elle a une des lignes affichees, sinon celle
  // de la premiere. Revenir retrouve donc le choix quitte.
  const ranger = (vers: Rangement) => {
    if (vers === par) return
    const liees = affiche?.lignes.map(({ e }) => RANGEMENTS[vers].entree(e)) ?? []
    const avant = choisies[vers]
    poserChoisies({ ...choisies, [par]: affiche?.nom ?? null, [vers]: avant !== null && liees.includes(avant) ? avant : liees[0] ?? null })
    poserPar(vers)
    sessionStorage.setItem(CLE_RANGEMENT, vers)
    replier()
    poserFiltreLignes('')
  }
  // Sans edition, il n'y a pas d'enveloppe : le panneau dit pourquoi, comme avant.
  const scene = enEnveloppes && !integre && affiche !== undefined
  const montrerEnveloppes = (oui: boolean) => {
    poserEnEnveloppes(oui)
    if (oui) sessionStorage.setItem(CLE_ENVELOPPES, 'oui')
    else sessionStorage.removeItem(CLE_ENVELOPPES)
  }
  // Des enveloppes au tableau : sur les documents de ce destinataire, ou toutes les cases se modifient.
  const versTableau = (destinataire: string) => {
    montrerEnveloppes(false)
    poserChoisies((c) => ({ ...c, destinataire }))
    poserPar('destinataire')
    sessionStorage.setItem(CLE_RANGEMENT, 'destinataire')
    replier()
  }
  const choix = (nom: string, nombreChoix: number, actif: boolean, prendre: () => void) => (
    <button key={nom} type="button" role="radio" aria-checked={actif}
            className={'rig-editions__par-choix' + (actif ? ' rig-editions__par-choix--actif' : '')} onClick={prendre}>
      {nom} <span className="rig-editions__par-nombre">{nombreChoix}</span>
    </button>
  )
  const rangements = (
    <div className="rig-editions__par" role="radiogroup" aria-label="Ranger les éditions par">
      {(Object.keys(RANGEMENTS) as Rangement[]).map((r) => choix(RANGEMENTS[r].nom, nomsDe(r).length, !scene && r === par, () => { montrerEnveloppes(false); ranger(r) }))}
      {!integre && choix('Enveloppes', nomsDe('destinataire').length, scene, () => montrerEnveloppes(true))}
    </div>
  )

  // LA BARRE, toujours en bas, repliee comme depliee : a gauche la bascule (le chevron dit dans quel
  // sens le panneau s'ouvre), a droite l'avis, les erreurs et les boutons, fixes. Dans la vue du dossier,
  // un panneau en pilule (le dock de l'accueil, 19/12/2026) ; montee dans une commande web, elle est deja
  // dans le panneau de la commande.
  const nbErreurs = erreurs.length
  const barre = (<>
    {/* Ce qui est revenu se lit au-dessus de la barre, replie, deplie ou en enveloppes. */}
    <Reprise texte={reprise} repartir={() => plan('editionsRepartir')} className="rig-reprise--dans rig-editions__reprise" />
    <div className={'rig-editions__barre' + (integre ? '' : ' rig-panneau')}>
      <button type="button" className="rig-editions__basculer" aria-expanded={!replie}
              title={replie ? 'Déplier les éditions' : 'Replier les éditions'}
              onClick={() => plan(replie ? 'editionsDeplier' : 'editionsReplier')}>
        <svg viewBox="0 0 24 24" aria-hidden="true"><path d={replie ? 'M6 15l6-6 6 6' : 'M6 9l6 6 6-6'}></path></svg>
        <span className="rig-editions__intitule">Éditions</span>
        {nombre > 0 && <b className="rig-editions__nombre" title={nombreEditions(nombre)}>{nombre}</b>}
      </button>
      {avis && <span className="rig-editions__avis" role="status">{avis}</span>}
      {nbErreurs > 0 && (
        <span className="rig-editions__erreurs" title={erreurs.map((x) => x.message).join(SAUT)}>
          <svg viewBox="0 0 24 24" aria-hidden="true"><path d="M12 3 22 20H2z"></path><path d="M12 10v4"></path><path d="M12 17v.5"></path></svg>
          {nbErreurs + (nbErreurs > 1 ? ' erreurs' : ' erreur')}
        </span>
      )}
      {!integre && (
        <span className="rig-editions__actions">
          <button type="button" className="rig-editions__bouton rig-editions__valider" disabled={lignes === 0 || nbErreurs > 0}
                  title={nbErreurs > 0 ? "Corrigez les erreurs avant d'envoyer" : 'Envoyer les éditions'}
                  onClick={() => plan('editionsValider')}>Envoyer</button>
        </span>
      )}
    </div>
  </>)

  const classe = 'rig-vged__editions' + (integre ? ' rig-vged__editions--integre' : '')
  const nom = integre ? 'Éditions' : 'Éditions du dossier'
  if (replie) {
    return (
      <section className={classe + ' rig-vged__editions--replie'} aria-label={nom}>
        {barre}
      </section>
    )
  }
  if (scene) {
    return (
      <section className={classe + ' rig-vged__editions--scene'} aria-label={nom}>
        <Enveloppes editions={editions} erreurs={erreurs} figees={figees} modeles={suggestions.modeles ?? []} affaire={affaire} releve={releve}
                    poserReleve={poserReleve} envois={envois} avis={avis} plan={plan} versTableau={versTableau}>{rangements}</Enveloppes>
        {barre}
      </section>
    )
  }

  return (
    <section className={classe} aria-label={nom} style={integre ? undefined : { height: hauteur }}>
      {/* La poignee, dans le vide au-dessus du panneau : glisser vers le HAUT l'agrandit. */}
      {!integre && <div className="rig-editions__poignee" title="Glisser pour ajuster la hauteur des éditions"
           onPointerDown={(e) => {
             // preventDefault : sans lui, l'appui demarre une selection de texte sur la vue.
             e.preventDefault()
             e.currentTarget.setPointerCapture?.(e.pointerId)
             glisse.current = { y: e.clientY, hauteur: e.currentTarget.parentElement?.getBoundingClientRect().height || hauteur }
           }}
           onPointerMove={(e) => {
             const g = glisse.current
             if (g) plan('editionsHauteur', Math.round(g.hauteur + g.y - e.clientY))
           }}
           onPointerUp={() => { glisse.current = null }}
           onLostPointerCapture={() => { glisse.current = null }}></div>}
      <div className="rig-editions__panneau">
        {/* Dans la vue du dossier, la carte depliee est un panneau (19/12/2026, plan-206476cf, lot 4) : la portee .rig-panneau
            la peint de la matiere choisie et y re-declare les jetons du texte ; montee dans une commande web, celui de la
            commande la porte deja. */}
        <div className={'rig-editions__carte rig-editions__corps' + (integre ? '' : ' rig-panneau')}>
          {affiche !== undefined && (
            <nav className="rig-editions__docs" aria-label={mots.nom}>
              {rangements}
              {entrees.map((d) => (
                <button key={d.nom} type="button" className={'rig-editions__document' + (d === affiche ? ' rig-editions__document--choisi' : '')}
                        aria-current={d === affiche ? 'true' : undefined} onClick={() => choisir(d.nom)}>
                  <span className="rig-editions__document-nom">
                    {d.titre}{d.qualite !== null && <> <span className="rig-editions__document-qualite">{d.qualite}</span></>}
                  </span>
                  <span className="rig-editions__document-pied">
                    <span className="rig-editions__document-compte">{mots.compte(d.compte)}</span>
                    {d.canaux.length > 0 && (
                      <span className="rig-editions__document-canaux" title={'Part par : ' + d.canaux.map((c) => c.nom).join(', ')}>
                        {d.canaux.map((c) => <Fragment key={c.code}>{c.icone}</Fragment>)}
                      </span>
                    )}
                    {d.aRegler && <span className="rig-editions__a-regler">{ALERTE}à régler</span>}
                  </span>
                </button>
              ))}
            </nav>
          )}
          <div className="rig-editions__droite">
            {affiche !== undefined && (
              <div className="rig-editions__entete">
                <b className="rig-editions__doc">{affiche.titre}</b>
                <span className="rig-editions__compte">{affiche.qualite !== null && `${affiche.qualite} · `}{mots.compte(affiche.compte)}</span>
                {repliees.map((c) => <span key={c.code} className="rig-editions__note">{c.icone}{c.nom} : aucune adresse, colonne repliée</span>)}
              </div>
            )}
            {plusieurs && (
              <div className="rig-choix-multiples rig-editions__filtre">
                <input type="text" className="rig-choix-multiples__filtre" placeholder="Filtrer les lignes…" aria-label="Filtrer les lignes"
                       spellCheck={false} autoComplete="off" value={filtreLignes} onChange={(ev) => poserFiltreLignes(ev.target.value)}
                       onKeyDown={(ev) => {
                         if (ev.key === 'Escape' && filtreLignes !== '') { ev.preventDefault(); ev.stopPropagation(); poserFiltreLignes('') }
                       }} />
              </div>
            )}
            <div className="rig-editions__tableau" role="table" aria-label="Éditions à envoyer"
                 style={{ '--rig-editions-cols': gabarit } as CSSProperties}>
              {affiche === undefined
                ? <div className="rig-suivi__vide">{vide}</div>
                : (
                  <>
                    <div className="rig-editions__rang rig-editions__rang--tete" role="row">
                      <div ref={cellules[mots.colonne]} className="rig-editions__titre" role="columnheader">
                        {/* La case et le nom cote a cote, a l'ecart des lignes (rig-editions__nom) : posee seule devant le nom, la case
                            le touchait (capture du lot 8, 18/12/2026 : 0 px dans l'en-tete, 6 px dans les lignes). */}
                        {plusieurs
                          ? (
                            <span className="rig-editions__nom">
                              <CaseLignes etat={selection.etat} desactive={montrees.length === 0} basculer={selection.basculerToutes} />
                              {nomColonne(mots.colonne)}
                            </span>
                          )
                          : nomColonne(mots.colonne)}
                      </div>
                      {colonnes.map((c) => {
                        if (repliees.includes(c)) {
                          return (
                            <div key={c.code} className="rig-editions__repli" role="columnheader" aria-label={c.nom}>
                              <button type="button" className="rig-editions__deplier" title={`${c.nom} : aucune adresse — cliquer pour ouvrir la colonne`}
                                      onClick={() => poserRouvertes({ entree: affiche.nom, canaux: [...ouvertes, c.code] })}>
                                {PLUS}{c.icone}
                              </button>
                            </div>
                          )
                        }
                        const total = affiche.lignes.filter(({ e }) => !e.retiree && etatCanal(e, c.code).coche).length
                        return (
                          <div key={c.code} ref={cellules[c.code]} className="rig-editions__colonne" role="columnheader">
                            {c.icone}
                            <span className="rig-editions__colonne-nom">{c.nom}</span>
                            <b className="rig-editions__total" title={`${c.nom} : ${nombreEditions(total)}`}>{total}</b>
                          </div>
                        )
                      })}
                      {/* La colonne de la corbeille (ou de « Retablir ») : sans titre. */}
                      <div role="columnheader" aria-label="Retirer ou rétablir"></div>
                      {separateurs}
                    </div>
                    {montrees.map(({ e, ligne }) => {
                      const [nomSeul, qualite] = par === 'document' ? nomEtQualite(e.destinataire) : [e.nomDocument, null]
                      const cochee = plusieurs && selection.estCochee(String(ligne))
                      return (
                        <div key={ligne} role="row"
                             className={'rig-editions__rang' + (e.retiree ? ' rig-editions__rang--retiree' : e.nouvelle ? ' rig-editions__rang--nouvelle' : '')
                               + (cochee ? ' rig-lm-cochee' : '') + (choisie === ligne ? ' rig-editions__rang--choisi' : '')}
                             onClick={choisirLigne && (() => choisirLigne(ligne))} onFocus={choisirLigne && (() => choisirLigne(ligne))}>
                          <div className="rig-editions__qui" role="cell" title={infobulleDestinataire(e)}>
                            <span className="rig-editions__nom">
                              {plusieurs && (
                                <CaseLignes cochee={cochee} libelle={`Sélectionner ${mots.ligne(e)}`}
                                            basculer={(plage) => selection.basculer(String(ligne), plage)} />
                              )}
                              <b className={'rig-editions__dest' + (par === 'destinataire' ? ' rig-editions__dest--document' : '')}>{nomSeul}</b>
                              {e.nouvelle && !e.retiree && <span className="rig-editions__nouvelle">nouvelle</span>}
                            </span>
                            {qualite !== null && <span className="rig-editions__qualite">{qualite}</span>}
                            {!e.retiree && actionsPiece?.(ligne)}
                          </div>
                          {/* La case d'une colonne repliee reste, vide, a la place de son « + » : les colonnes restent alignees. */}
                          {colonnes.map((c) => (
                            <div key={c.code} className="rig-editions__case" role="cell">
                              {!repliees.includes(c) && (
                                <ChampCanal edition={e} ligne={ligne} pour={mots.ligne(e)} canal={c} plan={plan} suggestions={suggestions[c.code]}
                                            catalogue={c.code === 'imp' || c.code === 'cof' ? suggestions.catalogue[c.code] : []}
                                            modeles={(c.code === 'mel' ? suggestions.modeles : c.code === 'trib' ? suggestions.natures : undefined) ?? []} modes={!integre}
                                            modeFige={figees.find((x) => x.ligne === ligne && x.canal === 'mode')?.motif}
                                            erreur={e.retiree ? undefined : erreurs.find((x) => x.ligne === ligne && x.canal === c.code)?.message}
                                            figee={e.retiree
                                              ? { ligne, canal: c.code, cibleSeule: false, motif: mots.retiree }
                                              : figees.find((x) => x.ligne === ligne && x.canal === c.code)} />
                              )}
                            </div>
                          ))}
                          <div className="rig-editions__geste" role="cell"><GesteLigne edition={e} ligne={ligne} mots={mots} plan={plan} /></div>
                        </div>
                      )
                    })}
                    {montrees.length === 0 && <div className="rig-suivi__vide" role="status">Aucune ligne ne correspond au filtre.</div>}
                    <AjoutDestinataire editions={editions} destinataires={destinataires} documents={documents} plan={plan}
                                       aOuvrir={aAjouter} ouvrir={() => poserAAjouter(false)}
                                       pour={par === 'destinataire' ? destinataires.find((d) => d.nom === affiche.nom) : undefined}
                                       montrer={(destinataire, document) => choisir(par === 'document' ? document : destinataire)} />
                  </>
                )}
            </div>
            {plusieurs && (
              <BarreSelection nombre={cochees.length} vider={selection.vider} actions={[
                ...actionsLot(cochees, mots, plan, selection.vider),
                // Les colonnes que le tableau montre : la premiere, puis les canaux ouverts (ni les « + » replies ni la corbeille).
                ...actionsExportCopie({
                  fichier: 'editions-selection.csv',
                  entetes: [nomColonne(mots.colonne), ...deplies.map((c) => c.nom)],
                  lignes: () => cochees.map(({ e }) => [mots.ligne(e), ...deplies.map((c) => texteCanal(e, c.code))]),
                }),
              ]} />
            )}
          </div>
        </div>
      </div>
      {barre}
    </section>
  )
}

/** Ce que le filtre des lignes lit : le destinataire, le document et la valeur de chaque canal. */
function texteLigne(e: LigneEdition): string {
  return [e.destinataire, e.nomDocument, ...CANAUX.map((c) => etatCanal(e, c.code).valeur)].join(' ')
}

/** Ce que Copier et Exporter ecrivent d'un canal, selon les trois etats de sa case (ChampCanal) : sa cible quand il part (« oui » s'il
 *  part sans cible), la cible suivie de « (éteint) » quand le canal est coupe, rien quand il n'a ni l'une ni l'autre. */
function texteCanal(e: LigneEdition, code: CodeCanal): string {
  const { coche, valeur } = etatCanal(e, code)
  const cible = valeur.trim()
  return coche ? cible || 'oui' : cible === '' ? '' : `${cible} (éteint)`
}

const COCHE = <svg viewBox="0 0 12 12" aria-hidden="true"><path d="M2.5 6.2 5 8.6l4.5-5" /></svg>

/** La case ronde des lignes (celle de ListeModerne, rig-lm-case) posee dans une cellule de la grille : CelluleCase et EnteteCase
 *  rendent un <td>/<th>, que le tableau en grille n'a pas. Sans `cochee` : la case « Tout cocher » de l'en-tete, « mixed » quand
 *  une partie des lignes montrees l'est. */
function CaseLignes(p: { cochee: boolean, libelle: string, basculer: (plage: boolean) => void }
  | { etat: EtatSelection, desactive: boolean, basculer: () => void }) {
  if ('cochee' in p) {
    return (
      <button type="button" role="checkbox" aria-checked={p.cochee} aria-label={p.libelle}
              className={p.cochee ? 'rig-lm-case rig-lm-case--cochee' : 'rig-lm-case'}
              onMouseDown={(ev) => { if (ev.shiftKey) ev.preventDefault() }} onClick={(ev) => p.basculer(ev.shiftKey)}>
        {COCHE}
      </button>
    )
  }
  const coche = p.desactive ? false : p.etat === 'toutes' ? true : p.etat === 'partielle' ? 'mixed' : false
  return (
    <button type="button" role="checkbox" aria-checked={coche} aria-label="Tout cocher" disabled={p.desactive}
            className={!p.desactive && p.etat !== 'aucune' ? 'rig-lm-case rig-lm-case--cochee' : 'rig-lm-case'}
            onClick={() => p.basculer()}>
      {!p.desactive && p.etat === 'partielle' ? <svg viewBox="0 0 12 12" aria-hidden="true"><path d="M3 6h6" /></svg> : COCHE}
    </button>
  )
}

/** Les actions de la barre de selection : retirer les lignes cochees qui se retirent (ni deja retirees ni refusees par RIG v2),
 *  retablir celles qui sont retirees ; chaque ligne part par le meme geste que sa corbeille ou son « Retablir ». */
function actionsLot(cochees: readonly { e: LigneEdition, ligne: number }[], mots: MotsRangement, plan: GestePlan, vider: () => void): ActionLigne[] {
  const aRetirer = cochees.filter(({ e }) => !e.retiree && !e.nonSupprimable)
  const aRetablir = cochees.filter(({ e }) => e.retiree)
  const lot = (geste: string, lignes: typeof cochees) => () => {
    for (const { ligne } of lignes) plan(geste, { ligne })
    vider()
  }
  const nom = mots.colonne === 'dest' ? 'destinataire' : 'document'
  return [
    { libelle: aRetirer.length > 0 ? `Retirer (${aRetirer.length})` : 'Retirer', fort: true, desactive: aRetirer.length === 0,
      titre: aRetirer.length > 0 ? undefined : `Aucun ${nom} coché ne se retire`, agir: lot('editionSupprimer', aRetirer) },
    { libelle: aRetablir.length > 0 ? `Rétablir (${aRetablir.length})` : 'Rétablir', desactive: aRetablir.length === 0,
      titre: aRetablir.length > 0 ? undefined : `Aucun ${nom} coché n'est retiré`, agir: lot('editionRetablir', aRetablir) },
  ]
}

/** Le geste de la ligne, dans sa derniere colonne : la corbeille ; « Retablir » sur une ligne retiree ; un cadenas, son motif en
 *  infobulle, sur une ligne que RIG v2 refuse de supprimer (DemandeEdition.IsEditionSupprimable, edition emise ou en cours). */
function GesteLigne({ edition: e, ligne, mots, plan }: { edition: LigneEdition, ligne: number, mots: MotsRangement, plan: GestePlan }) {
  const nom = mots.ligne(e)
  if (e.retiree) {
    return (
      <button type="button" className="rig-editions__retablir" aria-label={`Rétablir ${nom}`}
              title={`Remettre ${mots.ce} dans les éditions`} onClick={() => plan('editionRetablir', { ligne })}>Rétablir</button>
    )
  }
  if (e.nonSupprimable) {
    return (
      <span className="rig-editions__verrou" role="img" aria-label={`${nom} ne se retire pas`} title={e.nonSupprimable}>
        <svg viewBox="0 0 24 24" aria-hidden="true" {...trait}><rect x="5" y="11" width="14" height="9" rx="2"></rect><path d="M8 11V8a4 4 0 0 1 8 0v3"></path></svg>
      </span>
    )
  }
  return (
    <button type="button" className="rig-editions__retirer" aria-label={`Retirer ${nom}`} title={`Retirer ${mots.ce}`}
            onClick={() => plan('editionSupprimer', { ligne })}>
      <svg viewBox="0 0 24 24" aria-hidden="true" {...trait}>
        <path d="M4 7h16"></path><path d="M9.5 7V4.5h5V7"></path><path d="M6.5 7l1 13h9l1-13"></path><path d="M10 11v5.5M14 11v5.5"></path>
      </svg>
    </button>
  )
}

/** Ce qui decrit un destinataire dans le menu : son adresse sur une ligne ; sans adresse, sa fonction (« a l'attention de »). */
function detailDestinataire(d: DestinataireEdition): string {
  const adresse = d.detail.adressePostale.split('\n').map((l) => l.trim()).filter((l) => l.length > 0).join(', ')
  return adresse || d.detail.attentionDe.trim()
}

/** « 1 destinataire », « 3 destinataires ». */
const nombreDestinataires = (n: number) => n + (n === 1 ? ' destinataire' : ' destinataires')
/** « 1 document », « 3 documents ». */
const nombreDocuments = (n: number) => n + (n === 1 ? ' document' : ' documents')

/** LE BOUTON « + Ajouter un destinataire », sous le tableau, et son menu : le destinataire (ceux du dossier, puis les institutionnels,
 *  comme les deux listes d'OPE_ChoixDestinataire), puis le document quand l'affaire en a plusieurs (OPE_ChoixEdition : la nouvelle
 *  edition reprend celui d'une edition du tableau ; pour une affaire de la base, `documents`, ceux de la source que lit le serveur et
 *  que le tableau ne porte pas, suivent, tous ceux d'un meme nom s'il y en a plusieurs -- choisis, ils partent avec leur code). Un
 *  destinataire qui recoit deja un document (meme nom) y est
 *  marque et ne s'y ajoute pas ; celui qui les recoit tous l'est des le premier menu. Sans destinataire a proposer ni edition, pas
 *  de bouton. L'edition ajoutee, la liste passe sur elle (`montrer`). `pour` : le destinataire que la liste montre, par destinataire ;
 *  devant, un bouton « + Ajouter un document » ouvre alors le menu sur ses documents, sans passer par le choix du destinataire. */
function AjoutDestinataire({ editions, destinataires, documents: lus, plan, pour, montrer, aOuvrir, ouvrir }:
  { editions: readonly LigneEdition[], destinataires: readonly DestinataireEdition[], documents: readonly DocumentAjoutable[],
    plan: GestePlan, pour: DestinataireEdition | undefined, montrer: (destinataire: string, document: string) => void,
    /** Le ruban de l'entete demande son menu : il s'ouvre, puis le dit (`ouvrir`). */
    aOuvrir: boolean, ouvrir: () => void }) {
  const id = useId()
  const boutonDestinataire = useRef<HTMLButtonElement>(null)
  const boutonDocument = useRef<HTMLButtonElement>(null)
  const cadre = useRef<HTMLDivElement>(null)
  // Ferme (null), sur les destinataires (choisi null), ou sur le document du destinataire choisi ; `direct` : ouvert par « Ajouter un
  // document », sans destinataire a rechoisir.
  const [ouvert, poserOuvert] = useState<{ choisi: DestinataireEdition | null, direct: boolean } | null>(null)
  const bouton = ouvert?.direct ? boutonDocument : boutonDestinataire
  useEffect(() => {
    if (!aOuvrir) return
    boutonDestinataire.current?.scrollIntoView?.({ block: 'nearest' })
    poserOuvert({ choisi: null, direct: false })
    ouvrir()
  }, [aOuvrir]) // eslint-disable-line react-hooks/exhaustive-deps
  const actives = editions.filter((e) => !e.estGroupe && !e.retiree)
  const documents = [...new Set(actives.map((e) => e.nomDocument))]
  if (destinataires.length === 0 || documents.length === 0) return null
  // Les documents lus que le tableau ne porte pas deja (le libelle, sans casse ni blancs autour). Un libelle que portent plusieurs
  // documents lus (« … » et sa variante _DEMAT) les garde tous, chacun avec son code : une ligne du tableau ne dit pas lequel elle porte.
  // fix-ok: cause lue -- ce filtre, sur le seul libelle, ecartait les deux homonymes ensemble (controle final du 05/12/2026, 2024B00006).
  const cleDocument = (s: string) => s.trim().toLowerCase()
  const homonyme = (l: DocumentAjoutable) => lus.some((x) => x.code !== l.code && cleDocument(x.libelle) === cleDocument(l.libelle))
  const autres = lus.filter((l) => homonyme(l) || !documents.some((doc) => cleDocument(doc) === cleDocument(l.libelle)))

  // Il recoit deja ce document : meme libelle, le doublon de RIG v2 (_IsEditionDejaAjoutee) et du serveur, homonymes compris.
  const recoit = (d: DestinataireEdition, doc: string) =>
    actives.some((e) => e.destinataire === d.nom && cleDocument(e.nomDocument) === cleDocument(doc))
  const deja = { marque: 'Déjà destinataire', inactive: true }
  const fermer = (echap: boolean) => { poserOuvert(null); if (echap) bouton.current?.focus() }
  const ajouter = (d: DestinataireEdition, document: string, code: string | null) => {
    poserOuvert(null)
    bouton.current?.focus()
    plan('editionAjouterDestinataire', { destinataire: d.id, document, ...(code === null ? {} : { code }) })
    // La liste passe sur ce document ou ce destinataire : sa nouvelle ligne s'y montre des que le C# l'a ajoutee.
    montrer(d.nom, document)
  }
  const choisi = ouvert?.choisi ?? null
  // Le focus qui quitte la recherche pour le bouton (qui referme) ou pour le menu ne referme rien ; ailleurs, le menu se ferme.
  const sortie = (e: { relatedTarget: EventTarget | null }) => {
    const vers = e.relatedTarget as Node | null
    if (vers === null || (vers !== bouton.current && cadre.current?.contains(vers) !== true)) poserOuvert(null)
  }
  // Un seul menu, dont le contenu change d'un pas a l'autre : sa recherche garde le focus (deux menus, l'un remplacant l'autre,
  // l'auraient perdu, et le menu se serait referme). Une entree porte le destinataire (premier pas) ou le code d'un document lu.
  type Entree = EntreeMenu & { destinataire: DestinataireEdition | null, code: string | null }
  const etape: { titre: string, recherche: string, retour: (() => void) | undefined, entrees: Entree[] } = choisi === null
    ? {
        titre: 'Ajouter un destinataire', recherche: 'Rechercher un nom, une adresse ou une fonction', retour: undefined,
        entrees: [...destinataires.filter((d) => !d.institutionnel), ...destinataires.filter((d) => d.institutionnel)].map((d) => ({
          cle: d.id, valeur: d.nom, detail: detailDestinataire(d), destinataire: d, code: null,
          groupe: d.institutionnel ? 'Destinataires institutionnels' : 'Destinataires du dossier',
          ...([...documents, ...autres.map((l) => l.libelle)].every((doc) => recoit(d, doc)) ? deja : {}),
        })),
      }
    : {
        titre: `Document pour ${choisi.nom}`, recherche: 'Rechercher un document', retour: ouvert?.direct ? undefined : () => poserOuvert({ choisi: null, direct: false }),
        entrees: [
          ...documents.map((doc) => ({
            cle: doc, valeur: doc, detail: nombreDestinataires(actives.filter((e) => e.nomDocument === doc).length),
            destinataire: null, code: null,
            ...(autres.length > 0 ? { groupe: 'Documents du tableau' } : {}), ...(recoit(choisi, doc) ? deja : {}),
          })),
          ...autres.map((l) => ({
            // Son code en gris, comme la colonne « Code » d'OPE_ChoixEdition (RIG v2, :59-60, :80-81) : deux documents de meme
            // libelle (« … » et sa variante _DEMAT) s'y distinguent, et la recherche le trouve par code ou par libelle (:90).
            cle: 'code:' + l.code, valeur: l.libelle, detail: l.code,
            destinataire: null, code: l.code, groupe: "Autres documents de l'affaire", ...(recoit(choisi, l.libelle) ? deja : {}),
          })),
        ],
      }
  const choisir = (e: Entree) => {
    if (choisi !== null) ajouter(choisi, e.valeur, e.code)
    else if (e.destinataire !== null && documents.length === 1 && autres.length === 0) ajouter(e.destinataire, documents[0]!, null)
    else if (e.destinataire !== null) poserOuvert({ choisi: e.destinataire, direct: false })
  }
  const boutonAjouter = (libelle: string, direct: boolean, depart: DestinataireEdition | null) => {
    const leSien = ouvert?.direct === direct
    return (
      <button ref={direct ? boutonDocument : boutonDestinataire} type="button" className="rig-editions__ajouter" aria-haspopup="dialog"
              aria-expanded={leSien} aria-controls={leSien ? id : undefined} onClick={() => poserOuvert(leSien ? null : { choisi: depart, direct })}>
        <svg viewBox="0 0 16 16" aria-hidden="true"><path d="M8 3.5v9M3.5 8h9"></path></svg>
        {libelle}
      </button>
    )
  }
  return (
    <>
      {/* Tout en bas du tableau, comme la derniere ligne : defile avec les lignes (05/12/2026). */}
      <div className="rig-editions__pied">
        {pour !== undefined && boutonAjouter('Ajouter un document', true, pour)}
        {boutonAjouter('Ajouter un destinataire', false, null)}
      </div>
      {ouvert && (
        <MenuRecherche id={id} cadre={cadre} ancre={bouton} dessous largeur={440} fermer={fermer} sortie={sortie}
                       {...etape} choisir={choisir} />
      )}
    </>
  )
}

/** Le champ d'un canal, qui porte son interrupteur. `ligne` : la place de l'edition dans le tableau
 *  du C#, groupes compris ; `pour` : ce que sa ligne montre (le destinataire, ou le document par destinataire), qui nomme ses champs. Fige (`figee`), il ne change plus : interrupteur et champs inertes, ou le
 *  seul champ de la cible (`cibleSeule` : l'imprimante d'une edition deja groupee). `suggestions` : les valeurs
 *  du canal, que la cible figee n'ouvre pas ; leur liste se cale sous le cadre de la case. `catalogue` : ce que
 *  le menu de son bouton « Ajouter » propose (vide : pas de bouton). `modeles` : pour le courriel, les modeles du greffe
 *  de la liste « modele » (ModeleCourriel). Le champ est une pastille dont l'icone du canal est l'interrupteur ; vide, un tiret
 *  le couvre jusqu'au focus (la feuille etale le champ sous lui). `modes` : l'Impression qui part porte, dans sa pastille apres
 *  l'imprimante, le choix Simple · LR · LRAR (ModesEnvoi ; maquette c3-5 du /draft conv-2446) ; `modeFige` : le motif qui fige ce
 *  seul choix (case figee du canal « mode », une edition de la base dont RIG v2 pose le mode a la creation), la case restant libre. */
function ChampCanal({ edition: e, ligne, pour, canal: c, plan, suggestions, catalogue, modeles, modes, modeFige, erreur, figee }:
  { edition: LigneEdition, ligne: number, pour: string, canal: Canal, plan: GestePlan, suggestions: readonly string[],
    catalogue: readonly EntreeCatalogue[], modeles: readonly EntreeCatalogue[], modes: boolean, modeFige: string | undefined,
    erreur: string | undefined, figee: EditionFigee | undefined }) {
  const cadre = useRef<HTMLDivElement>(null)
  const { coche, valeur } = etatCanal(e, c.code)
  // allume : le canal part ; eteint : une valeur connue, canal coupe ; vide : ni l'un ni l'autre.
  const etat = coche ? 'allume' : valeur.trim().length > 0 ? 'eteint' : 'vide'
  const toutFige = figee !== undefined && !figee.cibleSeule
  // Une erreur s'affiche sur son champ (bord rouge) ; son message ouvre l'infobulle, comme le motif d'une case figee.
  const infobulle = [erreur, figee?.motif, c.code === 'imp' ? infobulleImpression(e) : undefined].filter(Boolean).join(SAUT)
  const mots = MENUS[c.code]
  const menu: CatalogueChamp | undefined = figee === undefined && mots && catalogue.length > 0
    ? { ...mots, entrees: catalogue, ajouter: (v) => plan('editionAjouterValeur', { canal: c.code, valeur: v }) }
    : undefined
  return (
    <div ref={cadre} className={'rig-editions__champ rig-editions__champ--' + etat + (erreur ? ' rig-editions__champ--erreur' : '')
                    + (toutFige ? ' rig-editions__champ--fige' : '')}
         title={infobulle || undefined}>
      {etat === 'vide' && <span className="rig-editions__tiret" aria-hidden="true">—</span>}
      <button type="button" role="switch" aria-checked={coche} className="rig-editions__inter"
              aria-label={`${c.nom} pour ${pour}`} disabled={toutFige}
              onClick={() => plan('editionModifier', { ligne, canal: c.code, coche: !coche })}>
        {c.icone}
      </button>
      {/* Les exemplaires, devant l'imprimante : « ×1 · \\srv-print\GREFFE-01 ». Un nombre illisible
          reste affiche tel quel et ne part pas (regle de Saisie). */}
      {c.code === 'imp' && etat !== 'vide' && (
        <span className="rig-editions__ex">
          ×<Saisie className="rig-editions__ex-saisie" valeur={String(e.exemplaires)} inputMode="numeric"
                   aria-label={`Exemplaires pour ${pour}`} readOnly={toutFige}
                   changer={(v) => {
                     const n = Number.parseInt(v, 10)
                     if (Number.isFinite(n)) plan('editionModifier', { ligne, canal: 'imp', exemplaires: n })
                   }} />
          <span aria-hidden="true">·</span>
        </span>
      )}
      <ChampSuggere className="rig-editions__saisie" valeur={valeur} placeholder={c.mot} spellCheck={false}
                    suggestions={figee === undefined ? suggestions : []} ancre={cadre}
                    catalogue={menu}
                    aria-label={`${c.nom} : cible pour ${pour}`} readOnly={figee !== undefined}
                    changer={(v) => plan('editionModifier', { ligne, canal: c.code, valeur: v })} />
      {(c.code === 'mel' || (c.code === 'trib' && modeles.length > 0)) && (coche || choixDuCanal(e, c.code) !== '') && (
        <ChoixDuCanal edition={e} ligne={ligne} pour={pour} plan={plan} canal={c.code} choix={modeles} fige={toutFige || (c.code === 'mel' && figee !== undefined)} />
      )}
      {modes && c.code === 'imp' && coche && <ModesEnvoi edition={e} ligne={ligne} pour={pour} plan={plan} inerte={toutFige} motif={modeFige} />}
    </div>
  )
}

/** LE MODE D'ENVOI de l'Impression qui part (proposition 5 du /draft conv-2446) : trois crans, Simple · LR · LRAR, l'actif en orange
 *  plein ; un autre cran part au C# (geste « editionModifier », champ `mode`). Inertes quand la case Impression est figee en entier
 *  ou la ligne retiree ; libres quand seule l'imprimante est figee (edition deja groupee), comme les exemplaires. Figes seuls avec
 *  leur `motif` (edition de la base : le mode lu reste montre), dit dans l'infobulle de chaque cran.
 *  fix-ok: sans `motif`, les crans d'une edition de la base restaient cliquables et muets (Editions.test.tsx, cas « case figee du
 *  canal mode », vu rouge sur la version d'avant : disabled false, titre sans motif) ; le C# envoie la case figee canal « mode ». */
function ModesEnvoi({ edition: e, ligne, pour, plan, inerte, motif }:
  { edition: LigneEdition, ligne: number, pour: string, plan: GestePlan, inerte: boolean, motif: string | undefined }) {
  const actif = e.modeEnvoi ?? 'simple'
  return (
    <span className="rig-editions__modes" role="radiogroup" aria-label={`Envoi de l'impression pour ${pour}`}>
      {MODES.map((m) => (
        <button key={m.code} type="button" role="radio" aria-checked={m.code === actif} disabled={inerte || motif !== undefined}
                title={[m.titre, motif].filter(Boolean).join(SAUT)}
                className={'rig-editions__mode' + (m.code === actif ? ' rig-editions__mode--actif' : '')}
                onClick={() => { if (m.code !== actif) plan('editionModifier', { ligne, canal: 'imp', mode: m.code }) }}>
          {m.nom}
        </button>
      ))}
    </span>
  )
}

/** Ce que la petite liste d'un canal fait choisir : le modele du courriel, la nature du document au Tribunal digital (lot 29 du plan-9ec7f16d). */
const CHOIX = {
  mel: { nom: 'Modèle du courriel', choisir: 'Choisir le modèle du courriel', vide: 'modèle…' },
  trib: { nom: 'Nature au Tribunal digital', choisir: 'Choisir la nature du document', vide: 'nature…' },
} as const
const choixDuCanal = (e: LigneEdition, canal: string) => (canal === 'mel' ? e.detail?.modeleCourriel : canal === 'trib' ? e.detail?.natureTribunalDigital : '') ?? ''

/** LE MODELE DU COURRIEL (demande du 10/12/2026 : un courriel coche sans modele etait refuse, et rien ne permettait d'en choisir
 *  un). Apres l'adresse, dans le meme champ, une liste courte : les modeles du greffe (colonne « modele » du tableau de RIG v2,
 *  TreeviewEditions._GetMails), le type affiche, son libelle a cote dans la liste ; « modèle… » quand il n'y en a pas. Le modele
 *  de l'edition reste propose meme s'il n'est plus dans la liste du greffe. Choisir part au C# (geste « editionModifier », champ
 *  `modele`) sans toucher a l'interrupteur. Montree quand le courriel part ou qu'un modele est pose. Le Tribunal digital a la meme pour la nature du document. */
function ChoixDuCanal({ edition: e, ligne, pour, plan, canal, choix, fige }:
  { edition: LigneEdition, ligne: number, pour: string, plan: GestePlan, canal: 'mel' | 'trib', choix: readonly EntreeCatalogue[], fige: boolean }) {
  const modele = choixDuCanal(e, canal)
  const mots = CHOIX[canal]
  const options = modele === '' || choix.some((m) => m.valeur === modele) ? choix : [...choix, { valeur: modele, detail: '' }]
  const libelle = options.find((m) => m.valeur === modele)?.detail ?? ''
  return (
    <>
      <span className="rig-editions__sep" aria-hidden="true">·</span>
      <select className={'rig-editions__modele' + (modele === '' ? ' rig-editions__modele--vide' : '')} value={modele} disabled={fige}
              aria-label={`${mots.nom} pour ${pour}`}
              title={modele === '' ? mots.choisir : `${mots.nom} : ${libelle && libelle !== modele ? libelle : modele}`}
              onChange={(ev) => plan('editionModifier', { ligne, canal, modele: ev.target.value })}>
        <option value="">{mots.vide}</option>
        {options.map((m) => (
          <option key={m.valeur} value={m.valeur}>{m.detail && m.detail !== m.valeur ? `${m.valeur} — ${m.detail}` : m.valeur}</option>
        ))}
      </select>
    </>
  )
}

/** Un champ d'infobulle : son libelle, sa valeur ; absent quand il n'y a rien a dire. */
type Champ = [libelle: string, valeur: string]
const lignesInfobulle = (champs: Champ[]) => champs
  .filter(([, v]) => v.trim().length > 0)
  .map(([l, v]) => `${l} : ${v.replace(/\n/g, ', ')}`)

/** Les reglages d'impression d'une edition (colonnes de TreeviewEditions.cs), en infobulle de la case Impression. */
function infobulleImpression(e: LigneEdition): string {
  const options = [
    e.rectoVerso && 'recto/verso', e.affAvantImpression && 'aperçu avant impression',
    e.agrafage && 'agrafage', e.impressionSupplementaire && 'impression supplémentaire au greffe',
  ].filter((o): o is string => typeof o === 'string')
  return lignesInfobulle([
    ['Exemplaires', String(e.exemplaires)], ['Imprimante', e.imprimante], ['File ou imprimante', e.fileImprimante],
    ['File différée', e.fileDifferee], ['Options', options.join(', ')],
  ]).join('\n')
}

/** Le destinataire (champs d'OPE_DESTINATAIRE.Designer.cs, RIG v2), en infobulle de son nom. */
function champsDestinataire(d: DetailEdition): Champ[] {
  return [
    ['Désignation', d.designation], ["À l'attention de", d.attentionDe], ['Adresse postale', d.adressePostale],
    ['Type de papier', d.typePapier], ['Téléphone', d.telephone], ['SIREN', d.siren],
    ['Coffre-fort : nature du document', d.natureCoffreFort], ['Coffre-fort', d.coffreFort],
    ['Tribunal digital : nature du document', d.natureTribunalDigital], ['Tribunal digital', d.tribunalDigital],
    ['Tribunal digital : erreur', d.erreurTribunalDigital], ['Courriel', d.courriel],
    ["PJ au format d'origine", d.conserverPjOrigine ? 'conservées, sans conversion en PDF' : ''],
    ['Observation', d.observation],
  ]
}

function infobulleDestinataire(e: LigneEdition): string {
  return [e.destinataire, e.nomDocument, ...(e.detail ? lignesInfobulle(champsDestinataire(e.detail)) : [])].join('\n')
}
