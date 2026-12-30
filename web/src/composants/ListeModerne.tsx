// SOCLE DES « LISTES MODERNES » (plan « Listes modernes "Tout reuni" », lot 1, 24/11/2026).
//
// Au /draft de conv-2132, Raphael a choisi la proposition « Tout reuni » pour TOUTES les listes en
// tableau : une tete (titre, synthese, « Aller a… Ctrl K »), des cartes chiffrees qui filtrent, des
// puces de vues enregistrees, un tableau a UNE ligne par rangee (avatar d'initiales, pastille de
// nature, point d'etat, mini-barre de montant, menu …), une ligne qui se deplie, un pied de totaux.
// Maquette : Documents\Autowin\draft-listes-modernes\propositions-mix.json, propositions[0].
//
// Ces briques ne portent AUCUNE donnee ni aucun appel au pont : l'ecran calcule, elles dessinent.
// Les styles vivent dans wwwroot/rig-listes.css (classes rig-lm-*), couleurs par jetons seulement ;
// les teintes (natures, etats, avatars) y sont declarees par theme (--rig-liste-*).
//
// Mode d'emploi pour un ecran :
//   <ListeModerne etiquette="Affaires">                    le cadre (carte de surface)
//     <EnteteListe titre synthese filtre />                  LA BARRE (BarreListe.tsx) ; filtre = la recherche + Ctrl K
//     <CartesChiffrees cartes />                             puces chiffrees ; clic puce ou part = filtre
//     <VuesListe vues active choisir enregistrer>            puces de vues + « + Nouvelle vue »
//       <ChoixTri … /> <button className="rig-lm-outil">Exporter</button>
//     </VuesListe>
//     <div className="rig-table-cadre"><table className="rig-table rig-lm-table">
//       <tr> <CelluleChevron/> <CelluleIdentite/> <td><Pastille/></td> <td><PointEtat/></td>
//            <td><MontantBarre/></td> <td className="rig-lm-cellule-menu"><MenuLigne/></td> </tr>
//       <LigneDetail nom fermer colonnes champs actions />   la fiche de la rangee ouverte, a droite de la liste
//     </table></div>
//     <PiedListe aide>…totaux…</PiedListe>
//   </ListeModerne>
// Une liste sans affaire (factures, comptes…) prend les briques dont elle a besoin, pas toutes.
//
// LA BARRE, PARTOUT (/draft du 17/12/2026, conv-2696, proposition 4) : le titre, les criteres et la recherche ne font qu'une barre ;
// dessous, une ligne de puces (cartes chiffrees, vues, et les etats, annees et natures des ecrans generes), les lignes sur UN seul
// etage avec un trait de la couleur de leur etat, et la fiche d'une ligne qui glisse a droite. Les puces vont sous la barre toutes
// seules (la fente « suggestions » du cadre), leurs filtres poses y deviennent des jetons : rien a faire dans l'ecran. Elle remplace
// les cartes a deux etages et l'en-tete noir du 09/12/2026 (conv-2427), dont restent la selection et les briques ci-dessous.
// Briques a prendre par l'ecran qui en a l'usage :
//   <CelluleDouble haut bas mono? />                  « Demandes » en gras, « Dossier 004176 » en gris a la suite
//   <td className="rig-lm-cellule-actions"><div className="rig-lm-actions"><BoutonOuvrir/><MenuLigne/></div></td>
//   <CelluleChevron aDroite />                       le chevron en bout de ligne
//   useSelectionListe(cles) + <EnteteCase/> + <CelluleCase/> (rangee cochee : classe rig-lm-cochee)
//   <BarreSelection nombre actions vider question? /> la barre noire des actions sur les lignes cochees (vues generees aussi)
//
// Les outils communs, a prendre ICI plutot qu'a recopier dans l'ecran (lot 8 du plan : chaque ecran les recopiait) ;
// fix-ok: chaque manque a ete mesure par un lot (civilite « Mme LEROY » -> ML au lot 2, 17 copies de normaliser, 6 de vues).
//   normaliser(texte)                    cle sans casse ni accents du filtre « Aller a… »
//   useVuesDeSession(ecran, prereglees, criteres, memes)   vues de la session : { vues, active, enregistrer }
//   teinteStatut('ok' | 'alerte' | 'action' | 'attente')   la teinte du PointEtat d'un statut de la charte (rig-etat--*)
//   montant(valeur, { devise, decimales })                  « 1 379,30 € » ; « 50 000 CHF » avec { devise: 'CHF', decimales: 0 }
//   <VuesListe etiquette="Vues des mesures" />              un second groupe de puces dans la meme liste
//
// Le panneau de filtres (aside.rig-criteres, frere de <ListeModerne> dans .rig-proc__corps) est REPLIE par defaut : le bouton « Filtres »
// de la barre le range DANS la barre, en colonnes (ColonnesFiltres.tsx, conv-2714) ; un panneau de saisie s'ouvre a gauche, comme avant.
// Rien a faire dans l'ecran : le cadre trouve son panneau tout seul, montre chaque filtre rempli en jeton dans la barre, et offre ses
// listes et ses bascules a la frappe. Le choix vaut pour la session et tous les ecrans ; oublierRepliCriteres() le remet (tests).

import {
  createContext, useCallback, useContext, useEffect, useId, useLayoutEffect, useMemo, useRef, useState, useSyncExternalStore,
  type CSSProperties, type Dispatch, type KeyboardEvent, type ReactNode, type SetStateAction,
} from 'react'
import { createPortal } from 'react-dom'
import { normaliser } from '../format'
import { appeler } from '../pont'
import { BarreListe, Filtrer, enCoursDEcriture, type FiltreRapide, type IssueExport, type Jeton, type Offert } from './BarreListe'
import { objetDe } from './sujets'
import { Vignette } from './Vignette'
import { ColonnesFiltres, estFormulaire, facettesEnColonnes } from './ColonnesFiltres'
import { champsDuPanneau, criteresOfferts, criteresRemplis, type CritereRempli } from './panneauDeFiltres'
import { repereFixe } from './placeListe'

export { normaliser }

/** Les teintes de la palette des listes, declarees par theme dans rig-listes.css (--rig-liste-<teinte>). */
export type Teinte = 'bleu' | 'orange' | 'ardoise' | 'vert' | 'rouge' | 'violet' | 'cyan' | 'gris'

/** Une action de ligne : bouton de la ligne depliee ou entree du menu « … ». */
export interface ActionLigne {
  libelle: string
  agir: () => void
  /** Le bouton principal (« Ouvrir ») : plein, le seul de la ligne. */
  fort?: boolean | undefined
  desactive?: boolean | undefined
  /** Un pictogramme devant le libelle, dans la barre de selection. */
  icone?: ReactNode
  /** Au survol, dans la barre de selection : pourquoi l'action est grisee. */
  titre?: string | undefined
}

// ---------------------------------------------------------------- le cadre

// Le panneau de criteres replie ou ouvert : UN choix pour la session et tous les ecrans (ouvert sur la Recherche
// d'affaires, il l'est aussi sur les Demandes ouvertes ensuite). Replie au depart, comme la maquette.
let criteresReplies = true
const abonnesRepli = new Set<() => void>()
function changerRepliCriteres(replie: boolean) {
  criteresReplies = replie
  for (const prevenir of abonnesRepli) prevenir()
}
function useCriteresReplies(): boolean {
  return useSyncExternalStore(
    (prevenir) => { abonnesRepli.add(prevenir); return () => { abonnesRepli.delete(prevenir) } },
    () => criteresReplies)
}
/** Remet le panneau replie, comme au demarrage (tests). */
export function oublierRepliCriteres() { changerRepliCriteres(true) }
/** Rouvre le panneau : une File dont le geste refuse une saisie de l'action (champ rouge) l'y montre (lot 41 du plan-0b5d53ce). */
export function rouvrirCriteres() { changerRepliCriteres(false) }

/** Un filtre qu'une puce pose ou retire : une carte chiffree, une part de carte, une vue, un etat ou une annee des lignes. */
export interface Facette {
  cle: string
  libelle: string
  compte?: number | undefined
  teinte?: Teinte | undefined
  actif: boolean
  /** Pose le filtre, ou le retire s'il est pose. */
  basculer: () => void
  /** Une annee : voir Offert.annee (BarreListe.tsx). */
  annee?: boolean | undefined
  /** Offert a la frappe, sans puce : la cinquieme annee d'une liste, sa quatrieme nature. */
  discrete?: boolean | undefined
  /** Pose, il ne devient pas un jeton : une vue sans « Toutes » (des onglets), ou dont les criteres sont deja ceux du panneau. */
  sansJeton?: boolean | undefined
  /** Le titre de sa colonne dans les filtres ouverts (« État », « Année ») ; absent, il reste une puce sous la barre. */
  colonne?: string | undefined
}

/** Ce que la barre sait du panneau de criteres de son ecran ; null = l'ecran n'en a pas. */
interface PanneauCriteres {
  element: HTMLElement
  replie: boolean
  /** Ouvert dans la barre, en colonnes ; faux pour un panneau de saisie, qui s'ouvre a gauche. */
  enColonnes: boolean
  /** Un panneau de saisie (encaisser, facturer) : son bouton dit « Saisie », il ne filtre rien. */
  formulaire: boolean
  /** Les criteres remplis : un filtre cache par le repli ne doit pas passer inapercu. */
  remplis: CritereRempli[]
  /** Les choix du panneau qui se posent a la frappe : les valeurs de ses listes, ses bascules. */
  offerts: () => Offert[]
  basculer: () => void
}
const ContexteCriteres = createContext<PanneauCriteres | null>(null)

/**
 * Ce que les briques d'une liste partagent : deux FENTES (la ligne de puces sous la barre, le bout du pied) ou les puces et la
 * provenance des lignes vont se poser ou qu'elles soient ecrites dans l'ecran, et le registre de leurs filtres, que la barre lit.
 */
interface PartageListe {
  suggestions: HTMLElement | null
  poserSuggestions: (e: HTMLElement | null) => void
  pied: HTMLElement | null
  poserPied: (e: HTMLElement | null) => void
  filtres: Map<string, readonly Facette[]>
  signaler: () => void
}
const ContexteListe = createContext<PartageListe | null>(null)

/** Donne a la barre les filtres de cette brique ; hors d'une liste, sans effet. */
function useFiltresDeLaBarre(facettes: readonly Facette[]) {
  const liste = useContext(ContexteListe)
  const source = useId()
  const filtres = liste?.filtres, signaler = liste?.signaler
  const vues = facettes.map((f) => [f.cle, f.libelle, f.compte, f.teinte, f.actif, f.sansJeton].join('|')).join('\n')
  // A chaque rendu : les gestes lus par la barre sont ceux du dernier etat de l'ecran. La barre ne se redessine que si ce qu'elle montre change.
  useLayoutEffect(() => { filtres?.set(source, facettes) })
  useLayoutEffect(() => { signaler?.() }, [signaler, vues])
  useLayoutEffect(() => () => { filtres?.delete(source); signaler?.() }, [filtres, source, signaler])
}

/** Pose son contenu au bout du pied de la liste (la provenance des lignes) ; sans pied, la ou il est ecrit. */
export function AuPied({ children }: { children: ReactNode }) {
  const fente = useContext(ContexteListe)?.pied
  return fente ? createPortal(children, fente) : children
}

/** Pose son contenu dans la ligne de puces sous la barre ; hors d'une liste a barre, il reste la ou il est ecrit. */
function SousLaBarre({ children }: { children: ReactNode }) {
  const fente = useContext(ContexteListe)?.suggestions
  return fente ? createPortal(children, fente) : children
}

/**
 * La classe de plus que prennent les listes posees a la racine d'un ecran : « rig-panneau » les peint en panneau, de la matiere
 * choisie dans les reglages (rig-panneaux.css). Procedure et EcranGenere la donnent sans ajouter de noeud entre les
 * criteres et leur liste. Une liste posee DANS une liste ne la reprend pas : un panneau n'en contient pas un autre.
 */
export const HabitDesListes = createContext<string | undefined>(undefined)

/**
 * Le cadre d'une liste moderne : la colonne des resultats (.rig-lm), a cote du panneau de criteres. C'est aussi le composant
 * qui donne son nom au fichier (regle de web/src : registre iles.ts).
 * Il trouve le panneau de filtres de son ecran (son frere aside.rig-criteres) et le replie : la feuille (rig-listes.css) le cache ; le
 * bouton de la barre l'y range en colonnes, la liste garde toute la largeur (un panneau de saisie s'ouvre a gauche, il n'est pas un filtre).
 */
export function ListeModerne({ etiquette, children }: { etiquette?: string | undefined; children?: ReactNode }) {
  const habitEcran = useContext(HabitDesListes)
  const [habit, poserHabit] = useState<string>()
  const cadre = useRef<HTMLElement>(null)
  const [panneau, setPanneau] = useState<HTMLElement | null>(null)
  const [formulaire, setFormulaire] = useState(false)
  const [remplis, setRemplis] = useState<CritereRempli[]>([])
  const replie = useCriteresReplies()
  const relire = useCallback((p: HTMLElement | null) => {
    const champs = p ? champsDuPanneau(p) : []
    const lus = p ? criteresRemplis(p).filter((c) => !champs[Number(c.cle)]?.matches('.rig-filtre-colonne-cherche, .rig-choix-multiples__filtre')) : []
    setRemplis((avant) => (avant.length === lus.length && lus.every((c, i) => c.libelle === avant[i]!.libelle && c.cle === avant[i]!.cle) ? avant : lus))
  }, [])
  // A chaque rendu de l'ecran (un critere change = un rendu) : le panneau est-il la, et quels criteres sont remplis ?
  useLayoutEffect(() => {
    // Un ecran peut deja avoir habille la zone entiere (liste et statistiques de Commandes web).
    // Le contexte seul ne voit pas ces panneaux HTML. Verifier le parent avant la premiere peinture.
    const parent = cadre.current?.parentElement
    const autonome = habitEcran && !parent?.closest('.rig-panneau')
    // Dans le corps commun, une barre en tete et les resultats sont deux surfaces d'un meme groupe.
    // Ne pas deplacer la barre : elle ancre les criteres, la table ancre la fiche.
    const groupe = autonome && parent?.matches('.rig-proc__corps:not(.rig-eg)')
      && cadre.current?.firstElementChild?.classList.contains('rig-lm-tete')
    const voulu = groupe ? `${habitEcran} rig-panneau--groupe` : autonome ? habitEcran : undefined
    if (voulu !== habit) poserHabit(voulu)
    const trouve = parent?.querySelector<HTMLElement>(':scope > .rig-criteres') ?? null
    if (trouve !== panneau) setPanneau(trouve)
    setFormulaire(trouve !== null && estFormulaire(trouve))
    relire(trouve)
  })
  // Et a chaque frappe dans le panneau, meme d'un champ que l'ecran ne suit pas.
  useEffect(() => {
    if (!panneau) return
    const recompter = () => relire(panneau)
    panneau.addEventListener('input', recompter)
    panneau.addEventListener('change', recompter)
    return () => {
      panneau.removeEventListener('input', recompter)
      panneau.removeEventListener('change', recompter)
    }
  }, [panneau, relire])
  const etat: PanneauCriteres | null = panneau
    && { element: panneau, replie, enColonnes: !replie && !formulaire, formulaire, remplis, offerts: () => criteresOfferts(panneau), basculer: () => changerRepliCriteres(!replie) }

  const [suggestions, poserSuggestions] = useState<HTMLElement | null>(null)
  const [pied, poserPied] = useState<HTMLElement | null>(null)
  const [filtres] = useState(() => new Map<string, readonly Facette[]>())
  const [tour, setTour] = useState(0)
  const signaler = useCallback(() => setTour((n) => n + 1), [])
  // tour : un filtre pose ou un compte change donne une valeur neuve, que la barre relit.
  const partage = useMemo<PartageListe>(() => ({ suggestions, poserSuggestions, pied, poserPied, filtres, signaler }),
                                        [suggestions, pied, filtres, signaler, tour])
  return (
    <section ref={cadre} className={`rig-resultats-proc rig-lm${etat?.replie ? ' rig-lm--criteres-replies' : ''}${etat?.enColonnes ? ' rig-lm--filtres' : ''}${habit ? ` ${habit}` : ''}`}
             aria-label={etiquette}>
      <HabitDesListes.Provider value={undefined}>
        <ContexteListe.Provider value={partage}>
          <ContexteCriteres.Provider value={etat}>{children}</ContexteCriteres.Provider>
        </ContexteListe.Provider>
      </HabitDesListes.Provider>
    </section>
  )
}

// ---------------------------------------------------------------- outils de texte

export interface FormeMontant {
  /** Ce qui suit le nombre : « € » (l'euro) par defaut ; un code de monnaie (« CHF », « USD », « EUR ») s'ecrit tel quel. */
  devise?: string | undefined
  /** Le nombre de decimales : 2 par defaut, 0 pour un capital. */
  decimales?: number | undefined
}

/**
 * Un montant a la francaise : « 1 379,30 € » ; avec une devise, « 50 000 CHF » (capital de l'Ouverture de dossier,
 * dans la monnaie que rend le pont). Le separateur des milliers est une espace insecable NORMALE (U+00A0) : celle de
 * toLocaleString('fr-FR') est l'espace FINE (U+202F), quasi invisible a 12 px -- la synthese et le pied lisaient
 * « 1379,30 » quand la carte lisait « 1 379,30 » (captures du lot 1, conv-2135).
 */
export function montant(valeur: number, { devise = '€', decimales = 2 }: FormeMontant = {}): string {
  const nombre = valeur.toLocaleString('fr-FR', { minimumFractionDigits: decimales, maximumFractionDigits: decimales })
  return `${nombre.replace(/\u202f/g, '\u00a0')} ${devise}`
}

// Ni une forme juridique, ni un mot de liaison, ni une civilite ne donnent une initiale : « SCI DU PARC » -> « P »,
// « BATIPRO SARL » -> « B », « COMPTOIR DU NORD » -> « CN » (les avatars de la maquette) ; « Mme LEROY » -> « L »,
// « M. DUVAL » -> « D » (juges et experts, capture du lot 2). Les mots se comparent sans accents : « Maître » = MAITRE.
const MotsSansInitiale = new Set(['SA', 'SAS', 'SASU', 'SARL', 'EURL', 'SCI', 'SNC', 'SCP', 'SCM', 'SELARL', 'SELAS', 'EI', 'EIRL',
  'DU', 'DE', 'DES', 'LA', 'LE', 'LES', 'ET', 'D', 'L', 'AU', 'AUX', '&',
  'M', 'MME', 'MLLE', 'ME', 'MAITRE', 'DR'])

/** Les initiales de l'avatar : la premiere lettre des deux premiers mots qui comptent. */
export function initiales(nom: string): string {
  const mots = normaliser(nom).toUpperCase()
    .split(/[^A-Z0-9&]+/).filter((m) => m.length > 0)
  const utiles = mots.filter((m) => !MotsSansInitiale.has(m))
  return (utiles.length > 0 ? utiles : mots).slice(0, 2).map((m) => m[0]).join('') || '?'
}

/** Les statuts de la charte : les classes rig-etat--* (ok, alerte, action, attente). */
export type StatutCharte = 'ok' | 'alerte' | 'action' | 'attente'

const TeinteDuStatut: Record<StatutCharte, Teinte> = { ok: 'vert', alerte: 'rouge', action: 'bleu', attente: 'orange' }

/**
 * La teinte de liste d'un statut de la charte, pour un PointEtat : ok vert, alerte rouge, action bleu, attente orange ;
 * tout autre statut (vide, inconnu) en gris. Une seule table pour tous les ecrans (lot 6 : cinq la recopiaient).
 */
export function teinteStatut(statut: string | null | undefined): Teinte {
  return statut !== null && statut !== undefined && Object.hasOwn(TeinteDuStatut, statut) ? TeinteDuStatut[statut as StatutCharte] : 'gris'
}

/** Nombre de teintes d'avatar declarees dans rig-listes.css (--rig-liste-avatar-1 a -8). */
export const TeintesAvatar = 8

/** La teinte de l'avatar, STABLE pour un meme nom (1 a 8) : un nom garde sa couleur d'une liste a l'autre. */
export function rangAvatar(nom: string): number {
  let h = 0
  for (const c of nom.trim().toUpperCase()) h = (h * 31 + c.charCodeAt(0)) >>> 0
  return (h % TeintesAvatar) + 1
}

// ---------------------------------------------------------------- tete de liste

export interface ProprietesEnteteListe {
  titre: string
  /** La barre montre le titre a cote du champ : il dit plus que l'onglet (l'etape, le volet, l'une des listes de l'ecran). Sinon, avec un
   *  champ, l'onglet le dit deja : il n'est que lu par un lecteur d'ecran. */
  titreMontre?: boolean | undefined
  /** Le compte, a droite du champ : « 15 resultats · 12 en cours · solde 1 379,30 € ». */
  synthese?: ReactNode
  /** Infobulle de la synthese (le detail qu'elle resume). */
  detail?: string | undefined
  /** Le champ de recherche ; absent, le titre prend sa place, sans Ctrl K. */
  filtre?: FiltreRapide | undefined
  /** Les filtres propres aux lignes de l'ecran (etats, annees, natures), en puces sous la barre. */
  facettes?: readonly Facette[] | undefined
  /** A droite de la barre : « Un dossier | Par lot ». */
  mode?: ReactNode
  /** « Exporter » dans la barre (TRA-026) : les colonnes et les lignes AFFICHEES, mises en classeur .xlsx ; absent, pas de bouton. */
  exporter?: OptionsExportListe | undefined
}

const motsUtiles =(texte: string) => normaliser(texte).split(/[^a-z0-9]+/).filter((m) => m.length > 2)

/**
 * La tete de liste : la barre (BarreListe.tsx), puis la ligne de puces ou se posent les cartes chiffrees, les vues et les facettes.
 * Les criteres du panneau et les filtres poses par une puce y sont des jetons ; un meme critere tenu par les deux (la carte « En cours »
 * et la bascule « En cours uniquement ») n'en fait qu'un. Les filtres non poses s'offrent a la frappe, avec les choix du panneau.
 */
export function EnteteListe({ titre, titreMontre, synthese, detail, filtre, facettes = [], mode, exporter }: ProprietesEnteteListe) {
  const panneau = useContext(ContexteCriteres)
  const liste = useContext(ContexteListe)
  const toutes = [...facettes, ...(liste ? [...liste.filtres.values()].flat() : [])]
  // Un champ du panneau qui est AUSSI la recherche (Depots judiciaires) est deja dans la barre.
  const cherche = filtre?.valeur.trim() ?? ''
  const remplis = (panneau?.remplis ?? []).filter((c) => !c.action && (cherche === '' || !c.libelle.endsWith(` : ${cherche}`)))
  const dejaDit = (f: Facette) => remplis.some((c) => {
    const la = motsUtiles(c.libelle), mots = motsUtiles(f.libelle)
    return mots.length > 0 && mots.every((m) => la.includes(m))
  })
  const jetons: Jeton[] = [
    ...remplis.map((c) => ({ ...c, cle: `panneau-${c.cle}` })),
    ...toutes.filter((f) => f.actif && !f.sansJeton && !dejaDit(f)).map((f) => ({ cle: f.cle, libelle: f.libelle, retirer: f.basculer })),
  ]
  // Ouverts, les filtres des lignes ont leur colonne dans la barre : pas de seconde puce dessous.
  const enColonne = new Set(panneau?.enColonnes ? [...facettesEnColonnes(toutes, panneau.element).values()].flat().map((f) => f.cle) : [])
  const puces = facettes.filter((f) => !f.discrete && !enColonne.has(f.cle))
  // Lus seulement quand l'agent ecrit : le panneau d'un ecran peut porter des listes de plusieurs centaines de valeurs.
  const offerts: Offert[] = cherche === '' ? [] : [
    // Une vue remplace tous les criteres, la carte du meme nom s'y ajoute : la carte d'abord.
    ...toutes.filter((f) => !f.actif).sort((a, b) => Number(a.cle.startsWith('vue-')) - Number(b.cle.startsWith('vue-')))
      .map((f) => ({ cle: f.cle, libelle: f.libelle, poser: f.basculer, annee: f.annee })),
    ...(panneau?.offerts() ?? []),
  ]
  const ecrit = enCoursDEcriture(cherche, offerts)?.offert.cle
  return (
    <>
      <BarreListe titre={titre} titreMontre={titreMontre} synthese={synthese} detail={detail} filtre={filtre} jetons={jetons} offerts={offerts}
                  montrerTout={panneau?.replie ? panneau.basculer : undefined}
                  exporter={exporter && (() => exporterClasseur(exporter.titre ?? titre, exporter.entetes, exporter.lignes()))}>
        {panneau && (
          <button type="button" className={`rig-lm-outil rig-lm-criteres${panneau.replie ? '' : ' rig-lm-criteres--ouvert'}`}
                  aria-expanded={!panneau.replie} title={`${panneau.replie ? 'Afficher' : 'Replier'} ${panneau.formulaire ? 'la saisie' : 'les filtres'}`}
                  onClick={(e) => {
                    panneau.basculer()
                    // Ouverts au clavier, la frappe continue dans le premier filtre.
                    if (panneau.replie && e.detail === 0) setTimeout(() => panneau.element.querySelector<HTMLElement>('input, select, button')?.focus(), 0)
                  }}>
            {panneau.formulaire ? <svg viewBox="0 0 24 24" aria-hidden="true"><rect x="3" y="4" width="18" height="16" rx="3" /><path d="M9.5 4v16" /></svg> : Filtrer}
            {panneau.formulaire ? 'Saisie' : 'Filtres'}
            {panneau.remplis.length > 0 && <span className="rig-lm-criteres__compte">{panneau.remplis.length}</span>}
          </button>
        )}
        {mode}
      </BarreListe>
      {panneau?.enColonnes && <ColonnesFiltres panneau={panneau.element} facettes={toutes}
                                                  poses={panneau.remplis.length > 0 || toutes.some((f) => f.actif && enColonne.has(f.cle))} replier={panneau.basculer} />}
      <div className="rig-lm-suggestions" ref={liste?.poserSuggestions}>
        {puces.length > 0 && (
          <div className="rig-lm-vues" role="group" aria-label="Filtres proposés">
            {puces.map((f) => <Puce key={f.cle} libelle={f.libelle} compte={f.compte} teinte={f.teinte} actif={f.actif} ecrite={f.cle === ecrit} choisir={f.basculer} />)}
          </div>
        )}
      </div>
    </>
  )
}

/** Une puce : un filtre, son point de couleur ou son icone, son compte. */
function Puce({ libelle, compte, teinte, icone, actif, ecrite = false, choisir }: {
  libelle: string; compte?: number | undefined; teinte?: Teinte | undefined; icone?: ReactNode; actif: boolean; choisir: () => void
  /** Le champ est en train de l'ecrire : Tab la pose. */
  ecrite?: boolean | undefined
}) {
  return (
    <button type="button" aria-pressed={actif} title={libelle} onClick={choisir}
            className={`rig-lm-vue${actif ? ' rig-lm-vue--active' : ''}${ecrite ? ' rig-lm-vue--ecrite' : ''}${teinte ? ` rig-lm-t-${teinte}` : ''}`}>
      {teinte && <i />}{icone && <span className="rig-lm-vue__icone">{icone}</span>}<span className="rig-lm-vue__nom">{libelle}</span>
      {compte !== undefined && <>{' '}<span className="rig-lm-vue__compte">{compte}</span></>}
    </button>
  )
}

// ---------------------------------------------------------------- cartes chiffrees

export interface SegmentCarte {
  cle: string
  /** Le nom de la part : « Instance ». */
  libelle: string
  /** Ce qu'elle vaut (un montant, un compte). */
  valeur: number
  teinte: Teinte
  /** Ce que la puce affiche apres le libelle (« 334,30 € ») ; absent, rien. */
  texte?: string | undefined
  /** Le filtre de cette part est pose. */
  actif?: boolean | undefined
  /** Clic sur la puce de la part : le filtre. */
  choisir?: (() => void) | undefined
}

export interface CarteChiffree {
  cle: string
  titre: string
  valeur: ReactNode
  /** Petit texte gris apres la valeur : « demandes ». Un « sur 15 » se lit au survol : la barre dit deja le total. */
  complement?: string | undefined
  /** Les parts de la carte, chacune sa puce. */
  segments?: SegmentCarte[] | undefined
  /** La teinte du point de la puce. */
  teinte?: Teinte | undefined
  /** Le filtre de la carte est pose ; absent, la carte n'en pose pas (son clic, s'il existe, retire celui de ses parts). */
  actif?: boolean | undefined
  /** Clic sur la carte (hors part) : le filtre. */
  choisir?: (() => void) | undefined
  /** Infobulle : ce que fait le clic. */
  indication?: string | undefined
  /** Le titre de la colonne ou cette carte se range quand les filtres sont ouverts : voir Facette.colonne. */
  colonne?: string | undefined
}

/** Combien de parts une carte montre : les plus fournies, dans leur ordre ; les autres et les vides se posent en les ecrivant. */
const PARTS_MONTREES = 6
function partsMontrees(parts: readonly SegmentCarte[]): SegmentCarte[] {
  const pleines = parts.filter((p) => p.valeur !== 0 || p.actif)
  const retenues = new Set([...pleines].sort((a, b) => Number(b.actif ?? false) - Number(a.actif ?? false) || b.valeur - a.valeur).slice(0, PARTS_MONTREES))
  return pleines.filter((p) => retenues.has(p))
}

/** Les filtres d'une carte : le sien, et celui de chacune de ses parts. */
function filtresDeCarte(c: CarteChiffree): Facette[] {
  const sien: Facette[] = c.choisir && c.actif !== undefined
    ? [{ cle: c.cle, libelle: c.titre, compte: typeof c.valeur === 'number' ? c.valeur : undefined, teinte: c.teinte, actif: c.actif, basculer: c.choisir, colonne: c.colonne }]
    : []
  return [...sien, ...(c.segments ?? []).flatMap((p): Facette[] => (p.choisir
    ? [{ cle: `${c.cle}-${p.cle}`, libelle: p.libelle, compte: p.valeur, teinte: p.teinte, actif: p.actif === true, basculer: p.choisir, colonne: c.titre }] : []))]
}

/**
 * Les chiffres de la liste, en puces sous la barre : un titre, sa valeur, puis une puce par part. Ce qui sait filtrer se clique ; pose,
 * il devient aussi un jeton de la barre. Une carte ou une part qui pose le meme filtre qu'une vue (« Reste a numeriser ») n'a pas de
 * seconde puce, sauf un montant, que la vue ne dit pas : elle s'ecrit dans la barre, et s'y ajoute alors aux criteres poses. Le total
 * d'une carte a parts se lit au survol.
 */
export function CartesChiffrees({ cartes }: { cartes: CarteChiffree[] }) {
  useFiltresDeLaBarre(cartes.flatMap(filtresDeCarte))
  const filtres = [...(useContext(ContexteListe)?.filtres.values() ?? [])].flat()
  // Filtres ouverts : une part ou une carte qui a sa colonne dans la barre ne se redit pas dessous.
  const ouverts = useContext(ContexteCriteres)?.enColonnes === true
  const enColonne = (c: CarteChiffree) => ouverts && (c.colonne !== undefined || (c.actif === undefined && (c.segments ?? []).some((p) => p.choisir)))
  const enVue = (titre: string) => filtres.some((f) => f.cle.startsWith('vue-') && normaliser(f.libelle) === normaliser(titre))
  return (
    <SousLaBarre>
      <div className="rig-lm-cartes">
        {cartes.filter((c) => !enColonne(c) && (c.choisir === undefined || c.actif === undefined || !enVue(c.titre))).map((c) => {
          const agir = c.choisir
          const parts = partsMontrees(c.segments ?? []).filter((p) => p.choisir === undefined || !/^\d*$/.test(p.texte ?? '') || !enVue(p.libelle))
          const surTotal = typeof c.valeur === 'number' && (parts.length > 0 || /^sur /.test(c.complement ?? ''))
          const titre = [c.indication, surTotal ? `${c.valeur} ${c.complement ?? ''}`.trim() : ''].filter((t) => t).join(' — ')
          return (
            <div key={c.cle} className={`rig-lm-carte${agir ? ' rig-lm-carte--cliquable' : ''}${c.actif ? ' rig-lm-carte--active' : ''}`}
                 title={titre || undefined}
                 {...(agir ? {
                   role: 'button', tabIndex: 0, 'aria-pressed': c.actif ? true : false, onClick: agir,
                   onKeyDown: (e: KeyboardEvent<HTMLDivElement>) => {
                     if (e.target === e.currentTarget && (e.key === 'Enter' || e.key === ' ')) { e.preventDefault(); agir() }
                   },
                 } : {})}>
              {c.teinte && <i className={`rig-lm-carte__point rig-lm-t-${c.teinte}`} />}
              {objetDe(c.titre) && <Vignette de={c.titre} />}
              <span className="rig-lm-carte__titre">{c.titre}</span>
              {parts.length > 0 && surTotal ? null
                : <b className="rig-lm-carte__valeur">{c.valeur}{c.complement !== undefined && !surTotal && <small> {c.complement}</small>}</b>}
              {parts.length > 0 && (
                <span className="rig-lm-parts">
                  {parts.map((p) => (
                    <button key={p.cle} type="button" aria-pressed={p.actif ? true : false} title={`${p.libelle}${p.texte ? ' ' + p.texte : ''}`}
                            className={`rig-lm-part rig-lm-t-${p.teinte}${p.actif ? ' rig-lm-part--active' : ''}`}
                            disabled={!p.choisir} onClick={(e) => { e.stopPropagation(); p.choisir?.() }}>
                      <i /><span className="rig-lm-vue__nom">{p.libelle}</span>
                      {p.texte !== undefined && <>{' '}<span className="rig-lm-vue__compte">{p.texte}</span></>}
                    </button>
                  ))}
                </span>
              )}
            </div>
          )
        })}
      </div>
    </SousLaBarre>
  )
}

// ---------------------------------------------------------------- vues enregistrees

export interface VueListe {
  cle: string
  libelle: string
  /** Combien de lignes la vue montre ; absent tant qu'on ne le sait pas. */
  compte?: number | undefined
  /** Une icone devant son nom (les familles du bas de Commandes web) ; absente, l'objet que dit son nom (Vignette.tsx). */
  icone?: ReactNode
}

export interface ProprietesVuesListe {
  /** Le nom du groupe de puces pour un lecteur d'ecran : « Vues » par defaut. Deux groupes d'une meme liste
   *  (experts et mesures) doivent porter chacun le leur. */
  etiquette?: string | undefined
  vues: VueListe[]
  /** La vue dont les criteres sont ceux de l'ecran, ou null (criteres a la main). */
  active: string | null
  choisir: (cle: string) => void
  /** « + Nouvelle vue » : enregistre les criteres courants sous ce nom. Absent, pas de bouton. */
  enregistrer?: ((nom: string) => void) | undefined
  /** Les outils a droite : tri, export. */
  children?: ReactNode
}

/** Les puces de vues a la place des onglets, et les outils de la liste. */
export function VuesListe({ etiquette = 'Vues', vues, active, choisir, enregistrer, children }: ProprietesVuesListe) {
  const [nommer, setNommer] = useState(false)
  const [nom, setNom] = useState('')
  function valider() {
    const propre = nom.trim()
    if (propre !== '' && enregistrer) enregistrer(propre)
    setNommer(false)
    setNom('')
  }
  // « Toutes » est la vue neutre : une autre vue, posee, se retire vers elle. Sans elle, les vues sont des onglets : jamais un jeton.
  // Les criteres d'une vue qui remplit le panneau y sont deja des jetons.
  const neutre = vues.find((v) => /^tou(t|s|te|tes)\b/.test(normaliser(v.libelle)))
  const avecPanneau = useContext(ContexteCriteres) !== null
  useFiltresDeLaBarre(vues.filter((v) => v !== neutre).map((v): Facette => ({
    cle: `vue-${v.cle}`, libelle: v.libelle, compte: v.compte, actif: v.cle === active, sansJeton: neutre === undefined || avecPanneau,
    basculer: () => choisir(v.cle === active && neutre ? neutre.cle : v.cle),
  })))
  return (
    <SousLaBarre><div className="rig-lm-barre">
      <div className="rig-lm-vues" role="group" aria-label={etiquette}>
        {vues.map((v) => <Puce key={v.cle} libelle={v.libelle} compte={v.compte} icone={v.icone ?? <Vignette de={v.libelle} />} actif={v.cle === active} choisir={() => choisir(v.cle)} />)}
        {enregistrer && !nommer && (
          <button type="button" className="rig-lm-vue rig-lm-vue--plus" onClick={() => setNommer(true)}>+ Nouvelle vue</button>
        )}
        {enregistrer && nommer && (
          <input className="rig-lm-vue rig-lm-vue--nom" autoFocus aria-label="Nom de la nouvelle vue" placeholder="Nom de la vue, Entree"
                 value={nom} onChange={(e) => setNom(e.target.value)} onBlur={() => { setNommer(false); setNom('') }}
                 onKeyDown={(e) => {
                   if (e.key === 'Enter') { e.preventDefault(); valider() }
                   else if (e.key === 'Escape') { e.preventDefault(); setNommer(false); setNom('') }
                 }} />
        )}
      </div>
      {children !== undefined && <div className="rig-lm-outils">{children}</div>}
    </div></SousLaBarre>
  )
}

/** Une vue enregistree d'un ecran : un nom et un jeu complet de ses criteres. */
export interface VueEnregistree<C> {
  cle: string
  libelle: string
  criteres: C
}

/** Ce que rend useVuesDeSession : les vues a montrer, celle des criteres courants, et « + Nouvelle vue ». */
export interface VuesDeSession<C> {
  /** Les vues prereglees de l'ecran, puis celles ajoutees pendant la session. */
  vues: VueEnregistree<C>[]
  /** La cle de la vue dont les criteres sont les criteres courants, ou null (criteres a la main). */
  active: string | null
  /** « + Nouvelle vue » : enregistre les criteres courants sous ce nom. */
  enregistrer: (nom: string) => void
}

// Les vues ajoutees par « + Nouvelle vue », par ecran, pour la SESSION : un tableau de module survit a la fermeture
// de l'onglet, pas au redemarrage (aucun reglage d'ecran ne les porte, decision du lot 1 du plan).
const VuesDeLaSession = new Map<string, readonly VueEnregistree<unknown>[]>()

/**
 * Les vues d'un ecran : ses vues prereglees, puis celles enregistrees pendant la session (cles session-1, session-2…).
 * ecran = le nom qui range ses vues (celui du fichier : « RechAffaires ») ; memes = « ces deux jeux de criteres sont
 * les memes », pour reconnaitre la vue active. Les criteres enregistres sont ceux du rendu courant, tels quels :
 * l'ecran les tient en etat React (jamais modifies en place), ils ne bougent plus ensuite.
 */
export function useVuesDeSession<C>(ecran: string, prereglees: readonly VueEnregistree<C>[], criteres: C,
                                    memes: (a: C, b: C) => boolean): VuesDeSession<C> {
  const lire = () => (VuesDeLaSession.get(ecran) ?? []) as readonly VueEnregistree<C>[]
  const [ajoutees, setAjoutees] = useState(lire)
  const vues = [...prereglees, ...ajoutees]
  return {
    vues,
    active: vues.find((v) => memes(v.criteres, criteres))?.cle ?? null,
    enregistrer(nom: string) {
      const deja = lire()
      const suite = [...deja, { cle: `session-${deja.length + 1}`, libelle: nom, criteres }]
      VuesDeLaSession.set(ecran, suite)
      setAjoutees(suite)
    },
  }
}

/** Pour les tests : repartir d'une session sans vue ajoutee, sur tous les ecrans. */
export function oublierVuesDeSession(): void {
  VuesDeLaSession.clear()
}

export interface ProprietesChoixTri {
  /** Les cles de tri que l'ecran comprend : [libelle, cle]. */
  cles: ReadonlyArray<readonly [libelle: string, cle: string]>
  /** null = l'ordre d'origine de la liste. */
  cleActive: string | null
  ascendant: boolean
  choisir: (cle: string | null) => void
  inverser: () => void
  /** Le libelle de l'ordre d'origine : « Plus recentes ». */
  origine: string
}

/** L'outil « Trier » : la liste des cles de tri de l'ecran, et le sens. */
export function ChoixTri({ cles, cleActive, ascendant, choisir, inverser, origine }: ProprietesChoixTri) {
  return (
    <span className="rig-lm-outil rig-lm-outil--tri">
      <label className="rig-lm-outil__tri">
        <em>Trier</em>
        <select aria-label="Trier" value={cleActive ?? ''} onChange={(e) => choisir(e.target.value === '' ? null : e.target.value)}>
          <option value="">{origine}</option>
          {cles.map(([libelle, cle]) => <option key={cle} value={cle}>{libelle}</option>)}
        </select>
      </label>
      <button type="button" className="rig-lm-outil__sens" disabled={cleActive === null} onClick={inverser}
              aria-label={ascendant ? 'Ordre croissant, inverser' : 'Ordre decroissant, inverser'}
              title={ascendant ? 'Croissant (cliquer pour inverser)' : 'Decroissant (cliquer pour inverser)'}>
        {ascendant ? '▲' : '▼'}
      </button>
    </span>
  )
}

// ---------------------------------------------------------------- export

/** Le texte CSV d'une liste : point-virgule (Excel francais), guillemets doubles echappes. */
export function texteCsv(entetes: readonly string[], lignes: ReadonlyArray<readonly string[]>): string {
  const cellule = (v: string) => (/[";\r\n]/.test(v) ? `"${v.replace(/"/g, '""')}"` : v)
  return [entetes, ...lignes].map((l) => l.map(cellule).join(';')).join('\r\n')
}

/** Telecharge la liste en CSV (BOM UTF-8 : Excel lit les accents). */
export function exporterCsv(nomFichier: string, entetes: readonly string[], lignes: ReadonlyArray<readonly string[]>): void {
  telechargerTexte(nomFichier, '﻿' + texteCsv(entetes, lignes), 'text/csv;charset=utf-8')
}

/** La liste qu'« Exporter » met en classeur (la barre, EnteteListe) : ses entetes et ses lignes AFFICHEES, lues au clic. */
export interface OptionsExportListe {
  /** Le titre du classeur (A1) et le nom du fichier ; par defaut, celui de la liste. */
  titre?: string | undefined
  entetes: readonly string[]
  lignes: () => ReadonlyArray<readonly (string | null | undefined)[]>
}

/** Ce que rend Liste.ExporterClasseur (Pont/ExportListe.cs) : le fichier et ses octets en base64, ou le motif d'un refus. */
interface ClasseurListe { fichier: string | null; contenu: string | null; motif: string | null }

/** Le type d'un classeur .xlsx (ECMA-376 Part 1, SpreadsheetML). */
const TypeClasseur = 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet'

/**
 * TRA-026 : la liste en VRAI classeur .xlsx, enregistre sur le poste (lot 11 du plan « Reconstruction de RIG — phase 3 », 18/12/2026).
 * Le serveur du greffe l'ecrit (Serveur/Socle/Exports/ModuleExports.cs : le classeur de l'Export Excel, chaque cellule retypee -- nombre,
 * montant, date) ; sans serveur ni greffe, ou sur un refus (liste vide : « Il n'y a aucune donnée à exporter. »), rien n'est enregistre et
 * le motif est rendu, que la barre affiche.
 */
export async function exporterClasseur(titre: string, entetes: readonly string[],
                                       lignes: ReadonlyArray<readonly (string | null | undefined)[]>): Promise<IssueExport> {
  const r = await appeler<ClasseurListe>('Liste.ExporterClasseur', titre, entetes, lignes.map((l) => l.map((c) => c ?? null)))
  if (!r.fichier || !r.contenu) return { ok: false, message: r.motif ?? "Le classeur n'a pas été produit." }
  telechargerTexte(r.fichier, Uint8Array.from(atob(r.contenu), (c) => c.charCodeAt(0)), TypeClasseur)
  return { ok: true, message: `« ${r.fichier} » enregistré : ${lignes.length} ligne${lignes.length > 1 ? 's' : ''}.` }
}

/** Le texte tabule (TSV) d'une liste, collable tel quel dans Excel : cellules separees par \t, lignes par \r\n. */
export function texteTsv(entetes: readonly string[], lignes: ReadonlyArray<readonly string[]>): string {
  const cellule = (v: string) => v.replace(/\r\n|[\r\n\t]/g, ' ')
  return [entetes, ...lignes].map((l) => l.map(cellule).join('\t')).join('\r\n')
}

/** Copie la selection en texte tabule (TSV) dans le presse-papiers ; repli sur execCommand si l'API Clipboard manque. */
export function copierSelection(entetes: readonly string[], lignes: ReadonlyArray<readonly string[]>): Promise<boolean> {
  return copierTexte(texteTsv(entetes, lignes))
}

/** Copie un texte dans le presse-papiers ; repli sur execCommand si l'API Clipboard manque ou refuse. Vrai quand la copie est faite. */
export async function copierTexte(texte: string): Promise<boolean> {
  const ecrire = typeof navigator !== 'undefined' ? navigator.clipboard?.writeText : undefined
  if (typeof ecrire === 'function') {
    try {
      await ecrire.call(navigator.clipboard, texte)
      return true
    } catch {
      // Repli ci-dessous si le presse-papiers asynchrone refuse (permission, contexte).
    }
  }
  if (typeof document === 'undefined' || typeof document.execCommand !== 'function') return false
  const actif = document.activeElement instanceof HTMLElement ? document.activeElement : null
  const zone = document.createElement('textarea')
  zone.value = texte
  zone.style.position = 'fixed'
  zone.style.opacity = '0'
  document.body.appendChild(zone)
  try {
    zone.select()
    return document.execCommand('copy')
  } catch {
    return false
  } finally {
    zone.remove()
    actif?.focus()
  }
}

const IconeCopier = (
  <svg viewBox="0 0 16 16" width={13} height={13} fill="none" stroke="currentColor" strokeWidth={1.8}
       strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
    <rect x="5.5" y="5.5" width="8" height="8" rx="1.5" />
    <path d="M10.5 5.5V4a1.5 1.5 0 0 0-1.5-1.5H4A1.5 1.5 0 0 0 2.5 4v5A1.5 1.5 0 0 0 4 10.5h1.5" />
  </svg>
)

const IconeExporter = (
  <svg viewBox="0 0 16 16" width={13} height={13} fill="none" stroke="currentColor" strokeWidth={1.8}
       strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
    <path d="M8 2.5v7.5M5 7l3 3 3-3M3 12.5h10" />
  </svg>
)

export interface OptionsExportCopie {
  fichier: string
  entetes: readonly string[]
  /** Les lignes a copier/exporter, ou une fonction qui les lit au clic. */
  lignes: ReadonlyArray<readonly string[]> | (() => ReadonlyArray<readonly string[]>)
  libelleCopier?: string | undefined
  libelleExporter?: string | undefined
  /** Appele apres la tentative de copie (vrai si le presse-papiers a recu le texte). */
  apresCopie?: ((ok: boolean) => void) | undefined
}

/** Les deux actions standard d'une BarreSelection : Copier (TSV Excel) et Exporter (CSV UTF-8 BOM). */
export function actionsExportCopie({
  fichier, entetes, lignes, libelleCopier = 'Copier', libelleExporter = 'Exporter', apresCopie,
}: OptionsExportCopie): ActionLigne[] {
  const lire = () => (typeof lignes === 'function' ? lignes() : lignes)
  return [
    {
      libelle: libelleCopier,
      icone: IconeCopier,
      titre: 'Copier la sélection (collable dans Excel)',
      agir: () => { void copierSelection(entetes, lire()).then((ok) => apresCopie?.(ok)) },
    },
    {
      libelle: libelleExporter,
      icone: IconeExporter,
      titre: 'Exporter la sélection en CSV',
      agir: () => { exporterCsv(fichier, entetes, lire()) },
    },
  ]
}

/** Enregistre <texte> sur le poste sous <nomFichier> (le telechargement de la fenetre) : un export de liste, un fichier qu'un geste rend
 *  -- son texte, ou ses octets (un classeur .xlsx de l'Export Excel, lot 21 du plan-f4fb097f). */
export function telechargerTexte(nomFichier: string, texte: string | Uint8Array<ArrayBuffer>, type = 'text/plain;charset=utf-8'): void {
  const blob = new Blob([texte], { type })
  const url = URL.createObjectURL(blob)
  const lien = document.createElement('a')
  lien.href = url
  lien.download = nomFichier
  document.body.appendChild(lien)
  lien.click()
  lien.remove()
  setTimeout(() => URL.revokeObjectURL(url), 0)
}

// ---------------------------------------------------------------- cellules du tableau

export interface ProprietesCelluleIdentite {
  /** Le nom, en gras. */
  nom: string
  /** En gris apres le nom : « Modification · 004176 ». */
  objet?: ReactNode
  /** Apres l'objet, jamais coupe : un badge. */
  apres?: ReactNode
  /** Le texte entier, au survol de la cellule coupee. */
  titre?: string | undefined
}

/** La cellule « qui » : nom en gras, objet en gris a la suite, sur un seul etage. */
export function CelluleIdentite({ nom, objet, apres, titre }: ProprietesCelluleIdentite) {
  return (
    <td title={titre}>
      <div className="rig-lm-identite">
        <b className="rig-lm-identite__nom">{nom}</b>
        {objet !== undefined && <span className="rig-lm-identite__objet">{objet}</span>}
        {apres}
      </div>
    </td>
  )
}

/** Une cellule double : le haut en gras (un traitement, une date), le bas en gris a la suite (le dossier, l'utilisateur). */
export function CelluleDouble({ haut, bas, titre, mono = false }: {
  haut: ReactNode
  bas?: ReactNode
  titre?: string | undefined
  /** Le haut en chasse fixe : une date, un numero. */
  mono?: boolean | undefined
}) {
  return (
    <td title={titre}>
      <div className={mono ? 'rig-lm-double rig-lm-double--mono' : 'rig-lm-double'}>
        <b className="rig-lm-double__haut">{haut}</b>
        {bas !== undefined && <span className="rig-lm-double__bas">{bas}</span>}
      </div>
    </td>
  )
}

/** Le rond « ouvrir » d'une ligne : il ouvre sans choisir la ligne (son clic ne remonte pas a la rangee). */
export function BoutonOuvrir({ libelle, agir }: { libelle: string; agir: () => void }) {
  return (
    <button type="button" className="rig-lm-ouvrir" aria-label={libelle} title={libelle}
            onClick={(e) => { e.stopPropagation(); agir() }} onDoubleClick={(e) => e.stopPropagation()}>
      <svg viewBox="0 0 16 16" aria-hidden="true"><path d="M5 11 11 5M6.5 5H11v4.5" /></svg>
    </button>
  )
}

/**
 * Une nature (ou tout classement) en pastille coloree. Un libelle trop long finit par « … » ; le texte entier se lit
 * au survol par le title de la cellule, que l'ecran pose (il y met souvent plus que la pastille : le service entier
 * derriere son abrege, dans Comptes).
 */
export function Pastille({ teinte, children, titre }: { teinte: Teinte; children: ReactNode; titre?: string | undefined }) {
  return <span className={`rig-lm-pastille rig-lm-t-${teinte}`} title={titre}><i />{children}</span>
}

/** Un etat : point colore et texte. */
export function PointEtat({ teinte, children }: { teinte: Teinte; children: ReactNode }) {
  return <span className={`rig-lm-etat rig-lm-t-${teinte}`}><i />{children}</span>
}

/** Un montant et sa mini-barre, proportionnelle au plus grand de la liste ; zero en gris, sans barre. */
export function MontantBarre({ valeur, max, texte }: { valeur: number; max: number; texte: string }) {
  const part = max > 0 && valeur > 0 ? Math.min(100, Math.round((valeur / max) * 100)) : 0
  return (
    <div className="rig-lm-montant">
      <span className="rig-lm-montant__barre" aria-hidden="true"><b style={{ width: `${part}%` }} /></span>
      <span className={valeur === 0 ? 'rig-lm-montant__texte rig-lm-montant__texte--zero' : 'rig-lm-montant__texte'}>{texte}</span>
    </div>
  )
}

/**
 * Le chevron qui deplie la ligne. Son clic ne choisit pas la ligne et n'ouvre rien. En premiere cellule, il pointe a
 * droite (ouvert : en bas) ; en bout de carte (aDroite), il pointe en bas (ouvert : en haut), comme la maquette.
 */
export function CelluleChevron({ ouverte, basculer, aDroite = false }: { ouverte: boolean; basculer: () => void; aDroite?: boolean }) {
  const trace = aDroite ? (ouverte ? 'M2.5 7.5 6 4l3.5 3.5' : 'M2.5 4.5 6 8l3.5-3.5')
                        : (ouverte ? 'M2.5 4.5 6 8l3.5-3.5' : 'M4.5 2.5 8 6l-3.5 3.5')
  return (
    <td className={aDroite ? 'rig-lm-cellule-chevron rig-lm-cellule-chevron--droite' : 'rig-lm-cellule-chevron'}>
      <button type="button" className="rig-lm-chevron" aria-expanded={ouverte} aria-label={ouverte ? 'Replier la ligne' : 'Deplier la ligne'}
              onClick={(e) => { e.stopPropagation(); basculer() }} onDoubleClick={(e) => e.stopPropagation()}>
        <svg viewBox="0 0 12 12" aria-hidden="true"><path d={trace} /></svg>
      </button>
    </td>
  )
}

// ---------------------------------------------------------------- selection de plusieurs lignes

export type EtatSelection = 'aucune' | 'partielle' | 'toutes'

export interface SelectionListe {
  /** Les cles cochees PARMI les lignes affichees, dans l'ordre de la liste. */
  cochees: string[]
  etat: EtatSelection
  estCochee: (cle: string) => boolean
  /** Bascule la ligne ; avec plage = true (Shift+clic), coche/decoche l'intervalle entre la derniere cle basculee et cle. */
  basculer: (cle: string, plage?: boolean) => void
  /** Coche toutes les lignes affichees ; si elles l'etaient toutes, les decoche. */
  basculerToutes: () => void
  vider: () => void
}

/**
 * Les lignes cochees d'une liste. Une ligne qui quitte la liste (filtre, nouvelle recherche, ligne supprimee) quitte
 * la selection : les actions ne portent jamais sur une ligne que l'utilisateur ne voit plus. `gardees` : les cles tenues ailleurs, pour
 * survivre a la fermeture du programme (useRepere) -- des identifiants, pas des rangs ; `etablie` faux, la liste n'est pas encore relue : elles attendent.
 */
export function useSelectionListe(cles: readonly string[],
                                  gardees?: { tenues: [ReadonlySet<string>, Dispatch<SetStateAction<ReadonlySet<string>>>]; etablie: boolean }): SelectionListe {
  const propres = useState<ReadonlySet<string>>(() => new Set())
  const [choisies, setChoisies] = gardees?.tenues ?? propres
  const etablie = gardees?.etablie ?? true
  const derniere = useRef<string | null>(null)
  const visibles = new Set(cles)
  const restantes = [...choisies].filter((c) => visibles.has(c))
  // La selection se resserre sur les lignes affichees : revenue apres un filtre, une ligne n'est plus cochee.
  useEffect(() => {
    if (!etablie) return
    if (restantes.length !== choisies.size) setChoisies(new Set(restantes))
    if (derniere.current !== null && !visibles.has(derniere.current)) derniere.current = null
  })
  const cochees = cles.filter((c) => choisies.has(c))
  const etat: EtatSelection = cochees.length === 0 ? 'aucune' : cochees.length === cles.length ? 'toutes' : 'partielle'
  return {
    cochees,
    etat,
    estCochee: (cle) => visibles.has(cle) && choisies.has(cle),
    basculer: (cle, plage = false) => {
      const ancre = derniere.current
      derniere.current = cle
      setChoisies((avant) => {
        const apres = new Set(avant)
        const cocher = !avant.has(cle)
        const debut = plage && ancre !== null ? cles.indexOf(ancre) : -1
        const fin = debut >= 0 ? cles.indexOf(cle) : -1
        if (debut >= 0 && fin >= 0) {
          const [de, a] = debut <= fin ? [debut, fin] : [fin, debut]
          for (let i = de; i <= a; i++) {
            const k = cles[i]!
            if (cocher) apres.add(k)
            else apres.delete(k)
          }
        } else {
          if (cocher) apres.add(cle)
          else apres.delete(cle)
        }
        return apres
      })
    },
    basculerToutes: () => {
      derniere.current = null
      setChoisies(etat === 'toutes' ? new Set() : new Set(cles))
    },
    vider: () => {
      derniere.current = null
      setChoisies(new Set())
    },
  }
}

const Coche = <svg viewBox="0 0 12 12" aria-hidden="true"><path d="M2.5 6.2 5 8.6l4.5-5" /></svg>

/** La case ronde d'une rangee : la cocher ne choisit pas la ligne et n'ouvre rien ; Shift+clic transmet plage = true. */
export function CelluleCase({ cochee, basculer, libelle }: { cochee: boolean; basculer: (plage?: boolean) => void; libelle: string }) {
  return (
    <td className="rig-lm-cellule-case">
      <button type="button" role="checkbox" aria-checked={cochee} aria-label={libelle}
              className={cochee ? 'rig-lm-case rig-lm-case--cochee' : 'rig-lm-case'}
              onMouseDown={(e) => { if (e.shiftKey) e.preventDefault() }}
              onClick={(e) => { e.stopPropagation(); basculer(e.shiftKey) }} onDoubleClick={(e) => e.stopPropagation()}>
        {Coche}
      </button>
    </td>
  )
}

/** La case de l'en-tete : coche toutes les lignes affichees, ou les decoche ; « mixed » quand une partie l'est. */
export function EnteteCase({ etat, basculer, desactive = false }: {
  etat: EtatSelection
  basculer: () => void
  /** Liste vide : bouton desactive et non coche. */
  desactive?: boolean | undefined
}) {
  const coche = desactive ? false : etat === 'toutes' ? true : etat === 'partielle' ? 'mixed' : false
  return (
    <th className="rig-lm-cellule-case">
      <button type="button" role="checkbox" aria-checked={coche} aria-label="Tout cocher" disabled={desactive}
              className={!desactive && etat !== 'aucune' ? 'rig-lm-case rig-lm-case--cochee' : 'rig-lm-case'}
              onClick={desactive ? undefined : basculer}>
        {!desactive && etat === 'partielle' ? <svg viewBox="0 0 12 12" aria-hidden="true"><path d="M3 6h6" /></svg> : Coche}
      </button>
    </th>
  )
}

export interface ProprietesBarreChoixMultiples {
  /** Nom du groupe (pour les aria-label : « Filtrer <etiquette> », « Tout cocher (<etiquette>) »). */
  etiquette: string
  /** Nombre total de choix ; le champ de filtre se montre des total >= 4 si changerFiltre est fourni. */
  total: number
  /** Nombre de choix actifs (parmi les visibles si un filtre est pose). */
  actifs: number
  /** Nombre de choix visibles apres filtre ; egal a total par defaut. */
  visibles?: number | undefined
  /** Coche tous les choix visibles (cocher = true) ou les decoche tous (cocher = false). */
  basculerTout: (cocher: boolean) => void
  /** Valeur courante du filtre texte (optionnel). */
  filtre?: string | undefined
  /** Changement du filtre texte ; fourni avec total >= 4, montre le champ de filtre. */
  changerFiltre?: ((valeur: string) => void) | undefined
  /** Indication du champ de filtre : « Filtrer… » par defaut. */
  indication?: string | undefined
  /** Desactive le bouton « Tout » / « Aucun ». */
  desactive?: boolean | undefined
  className?: string | undefined
}

/** Petite barre reutilisable pour une liste a choix multiples hors ColonnesFiltres : filtre texte (des 4 choix) et bouton « Tout » / « Aucun ». */
export function BarreChoixMultiples({
  etiquette, total, actifs, visibles = total, basculerTout, filtre = '', changerFiltre, indication = 'Filtrer…', desactive = false, className,
}: ProprietesBarreChoixMultiples) {
  const avecFiltre = changerFiltre !== undefined && total >= 4
  const toutActif = visibles > 0 && actifs >= visibles
  const libelleBouton = toutActif ? `Tout décocher (${etiquette})` : `Tout cocher (${etiquette})`
  return (
    <div className={className ? `rig-choix-multiples ${className}` : 'rig-choix-multiples'}>
      {avecFiltre && (
        <input type="text" className="rig-choix-multiples__filtre" placeholder={indication} aria-label={`Filtrer ${etiquette}`}
               spellCheck={false} autoComplete="off" value={filtre} onChange={(e) => changerFiltre(e.target.value)}
               onKeyDown={(e) => { if (e.key === 'Escape' && filtre !== '') { e.preventDefault(); e.stopPropagation(); changerFiltre('') } }} />
      )}
      <button type="button" className="rig-choix-multiples__tout" aria-label={libelleBouton} title={libelleBouton}
              disabled={desactive || visibles === 0} onClick={() => basculerTout(!toutActif)}>
        {toutActif ? 'Aucun' : 'Tout'}
      </button>
    </div>
  )
}

/** La question d'un geste que RIG v2 fait confirmer : elle prend la place des actions jusqu'a la reponse. */
export interface QuestionSelection {
  geste: string
  texte: string
  oui: () => void
  non: () => void
}

/**
 * Une attente qui se voit (conv-3052, 21/12/2026 : « ya pas de spinner alors qu'elle tourne ») : une roue (.rig-roue, rig-listes.css)
 * et ce qu'on attend, annonce aux lecteurs d'ecran -- la lecture des lignes, l'ouverture du dossier d'une ligne, une action en cours.
 */
export function EnCours({ children }: { children: ReactNode }) {
  return <span className="rig-attente" role="status"><span className="rig-roue" aria-hidden="true" />{children}</span>
}

/**
 * La barre noire des actions sur les lignes cochees, sous la liste : leur nombre, les actions de l'ecran (la forte en
 * accent), la croix qui vide la selection, puis children (une note). Rien quand aucune ligne n'est cochee, sauf une
 * question a confirmer : un geste du menu « … » d'une seule ligne la pose aussi, sans rien cocher. Une action en cours
 * (`enCours`, son libelle) prend la place de tout jusqu'a sa reponse, cochee ou lancee du menu « … » : sa roue tourne,
 * rien ne se relance (conv-3052 : l'action partait sans rien montrer, et ses boutons restaient cliquables).
 */
export function BarreSelection({ nombre, actions, vider, question, enCours, children }: {
  nombre: number
  actions: ActionLigne[]
  vider: () => void
  question?: QuestionSelection | null | undefined
  enCours?: string | null | undefined
  children?: ReactNode
}) {
  if (enCours) {
    return <div className="rig-lm-selection rig-lm-selection--attente"><EnCours>{enCours}…</EnCours></div>
  }
  if (question) {
    return (
      <div className="rig-lm-selection" role="alertdialog" aria-label={`Confirmer « ${question.geste} »`}>
        <span className="rig-lm-selection__question">{question.texte}</span>
        <button type="button" className="rig-lm-selection__action rig-lm-selection__action--fort" onClick={question.oui}>Oui</button>
        <button type="button" className="rig-lm-selection__action" onClick={question.non}>Non</button>
      </div>
    )
  }
  if (nombre === 0) return null
  return (
    <div className="rig-lm-selection" role="toolbar" aria-label="Actions sur la sélection">
      <span className="rig-lm-selection__nombre">{nombre}</span>
      <span>{nombre > 1 ? 'sélectionnées' : 'sélectionnée'}</span>
      <span className="rig-lm-selection__filet" aria-hidden="true" />
      {actions.map((a) => (
        <button key={a.libelle} type="button" disabled={a.desactive} onClick={a.agir} title={a.titre}
                className={a.fort ? 'rig-lm-selection__action rig-lm-selection__action--fort' : 'rig-lm-selection__action'}>
          {a.icone}{a.libelle}
        </button>
      ))}
      {children && <span className="rig-lm-selection__note">{children}</span>}
      <button type="button" className="rig-lm-selection__vider" aria-label="Vider la sélection" title="Vider la sélection" onClick={vider}>
        <svg viewBox="0 0 12 12" aria-hidden="true"><path d="M3 3l6 6M9 3 3 9" /></svg>
      </button>
    </div>
  )
}

export interface ChampDetail {
  libelle: string
  valeur: ReactNode
}

export interface ProprietesFicheLaterale {
  /** Le nom de la ligne : il donne l'avatar. */
  nom: string
  /** Sous le nom, en gris : ses numeros. */
  precisions?: ReactNode
  fermer: () => void
  actions?: ActionLigne[] | undefined
  children?: ReactNode
}

/**
 * LA FICHE A DROITE : ce que dit une ligne, sans quitter la liste. Elle se pose sur la hauteur du tableau, qui lui laisse sa place (la
 * feuille le voit : un cadre de tableau qui porte la fiche, ou que la fiche suit). Echap la ferme quand le curseur y est.
 */
export function FicheLaterale({ nom, precisions, fermer, actions, children }: ProprietesFicheLaterale) {
  return (
    <aside className="rig-lm-fiche" aria-label={`Fiche — ${nom}`} onClick={(e) => e.stopPropagation()} onDoubleClick={(e) => e.stopPropagation()}
           onKeyDown={(e) => { if (e.key === 'Escape') { e.preventDefault(); e.stopPropagation(); fermer() } }}>
      <header className="rig-lm-fiche__tete">
        <span className={`rig-lm-avatar rig-lm-avatar--${rangAvatar(nom)}`} aria-hidden="true">{initiales(nom)}</span>
        <div className="rig-lm-fiche__qui">
          <b className="rig-lm-fiche__nom">{nom}</b>
          {precisions !== undefined && <span className="rig-lm-fiche__precisions">{precisions}</span>}
        </div>
        <button type="button" className="rig-lm-fiche__fermer" aria-label="Fermer la fiche" title="Fermer la fiche" onClick={fermer}>
          <svg viewBox="0 0 12 12" aria-hidden="true"><path d="M3 3l6 6M9 3 3 9" /></svg>
        </button>
      </header>
      <div className="rig-lm-fiche__corps">{children}</div>
      {actions && actions.length > 0 && (
        <footer className="rig-lm-fiche__actions">
          {actions.map((a) => (
            <button key={a.libelle} type="button" className={a.fort ? 'rig-lm-outil rig-lm-outil--fort' : 'rig-lm-outil'}
                    title={a.titre} disabled={a.desactive} onClick={a.agir}>{a.libelle}</button>
          ))}
        </footer>
      )}
    </aside>
  )
}

/** Les champs d'une fiche a droite : le libelle en gris, la valeur dessous ; vide, un tiret. */
export function ChampsFiche({ champs }: { champs: ChampDetail[] }) {
  return (
    <div className="rig-lm-fiche__champs">
      {champs.map((c) => (
        <div key={c.libelle} className="rig-lm-champ">
          <span className="rig-lm-champ__libelle">{c.libelle}</span>
          <div className="rig-lm-champ__valeur">{c.valeur === '' ? '—' : c.valeur}</div>
        </div>
      ))}
    </div>
  )
}

export interface ProprietesLigneDetail extends ProprietesFicheLaterale {
  /** Le nombre de colonnes du tableau : la ligne les couvre toutes. */
  colonnes: number
  champs: ChampDetail[]
}

/** La fiche de la ligne depliee : ses colonnes secondaires et ses actions. Elle s'ecrit sous sa rangee, et se lit a droite. */
export function LigneDetail({ colonnes, champs, children, ...fiche }: ProprietesLigneDetail) {
  return (
    <tr className="rig-lm-detail">
      <td colSpan={colonnes}>
        <FicheLaterale {...fiche}>
          <ChampsFiche champs={champs} />
          {children}
        </FicheLaterale>
      </td>
    </tr>
  )
}

/**
 * Le menu « … » d'une ligne : ses actions, dans une liste flottante. La liste est en position FIXE,
 * calculee sur le bouton : la cellule coupe ce qui deborde (overflow:hidden de .rig-table), elle
 * l'aurait coupee. Echap ou un clic dehors la ferme ; Echap ne va pas plus loin (l'ecran reste ouvert).
 * L'ecran pose le bouton dans <td className="rig-lm-cellule-menu">.
 * Son bord droit sur celui du bouton, en coordonnees de SON repere (repereFixe, placeListe.ts) : dans une liste en panneau flou
 * (ecrans generes, plan-72560f4a, lot 9), le repere est le panneau, et la place calculee sur la fenetre le decalait d'autant.
 */
export function MenuLigne({ actions, libelle = 'Actions de la ligne' }: { actions: ActionLigne[]; libelle?: string }) {
  const [ouvert, setOuvert] = useState(false)
  const [place, setPlace] = useState<CSSProperties>({})
  const bouton = useRef<HTMLButtonElement>(null)
  const liste = useRef<HTMLDivElement>(null)

  useLayoutEffect(() => {
    if (!ouvert || !bouton.current || !liste.current) return
    const ancre = bouton.current
    const menu = liste.current
    const caler = () => {
      const r = ancre.getBoundingClientRect()
      const o = repereFixe(menu)
      const { width, height } = menu.getBoundingClientRect()
      const droite = Math.min(r.right, window.innerWidth - 4)
      // La derniere ligne peut toucher le bord de la liste floutee, avant le bas de la fenetre.
      const cadre = ancre.closest('.rig-lm.rig-panneau')?.getBoundingClientRect()
      const bas = Math.min(window.innerHeight - 4, cadre?.bottom ?? window.innerHeight)
      const dessus = r.bottom + 2 + height > bas && r.top - Math.max(0, o.y) > bas - r.bottom
      const haut = dessus ? r.top - height - 2 : r.bottom + 2
      setPlace({ top: Math.max(4, o.y, haut) - o.y, left: Math.max(4, droite - width) - o.x })
    }
    caler()
    menu.querySelector<HTMLButtonElement>('button:not(:disabled)')?.focus({ preventScroll: true })
    // Les filtres passent sur plusieurs rangées après le resize. Leur hauteur est
    // portée par le padding de la barre, à suivre tant que le menu reste ouvert.
    const barre = ancre.closest('.rig-lm')?.querySelector(':scope > .rig-lm-tete')
    // Dans une File étroite les filtres peuvent pousser le bouton sous la fenêtre.
    // Le ramener seulement au redimensionnement, jamais en réponse à la molette.
    const redimensionner = () => {
      if (ancre.closest('.rig-eg[data-forme="File"]') && ancre.getBoundingClientRect().bottom > window.innerHeight) {
        ancre.scrollIntoView({ block: 'center', inline: 'nearest' })
      }
      caler()
    }
    const suivi = barre && typeof ResizeObserver !== 'undefined' ? new ResizeObserver(redimensionner) : null
    if (barre) suivi?.observe(barre, { box: 'border-box' })
    // Changer le flou depuis une autre vue déplace le repère fixe sans redimensionner la barre.
    const aspect = new MutationObserver(caler)
    aspect.observe(document.documentElement, { attributeFilter: ['data-rig-theme', 'data-rig-panneaux'] })
    window.addEventListener('resize', redimensionner)
    window.addEventListener('scroll', caler, true)
    return () => {
      aspect.disconnect()
      suivi?.disconnect()
      window.removeEventListener('resize', redimensionner)
      window.removeEventListener('scroll', caler, true)
    }
  }, [ouvert])

  useEffect(() => {
    if (!ouvert) return
    const dehors = (e: MouseEvent) => {
      const cible = e.target as Node
      if (!liste.current?.contains(cible) && !bouton.current?.contains(cible)) setOuvert(false)
    }
    document.addEventListener('mousedown', dehors)
    return () => document.removeEventListener('mousedown', dehors)
  }, [ouvert])

  return (
    <>
      <button ref={bouton} type="button" className="rig-lm-menu" aria-label={libelle} aria-haspopup="menu" aria-expanded={ouvert}
              onClick={(e) => { e.stopPropagation(); setOuvert(!ouvert) }} onDoubleClick={(e) => e.stopPropagation()}>
        <svg viewBox="0 0 16 16" aria-hidden="true"><circle cx="3.5" cy="8" r="1.3" /><circle cx="8" cy="8" r="1.3" /><circle cx="12.5" cy="8" r="1.3" /></svg>
      </button>
      {ouvert && (
        <div ref={liste} className="rig-lm-menu__liste" role="menu" style={place}
             onClick={(e) => e.stopPropagation()} onDoubleClick={(e) => e.stopPropagation()}
             onKeyDown={(e) => { if (e.key === 'Escape') { e.preventDefault(); setOuvert(false); bouton.current?.focus() } }}>
          {actions.map((a) => (
            <button key={a.libelle} type="button" role="menuitem" className="rig-lm-menu__action" disabled={a.desactive}
                    onClick={() => { setOuvert(false); a.agir() }}>{a.libelle}</button>
          ))}
        </div>
      )}
    </>
  )
}

/** Le pied de liste : les totaux (enfants), l'aide, et a droite d'ou viennent les lignes (AuPied). */
export function PiedListe({ aide, children }: { aide?: ReactNode; children?: ReactNode }) {
  const liste = useContext(ContexteListe)
  return (
    <div className="rig-lm-pied">
      {children}
      {aide !== undefined && <span className="rig-lm-pied__aide">{aide}</span>}
      <div className="rig-lm-pied__source" ref={liste?.poserPied} />
    </div>
  )
}
