// LA PALETTE Ctrl K : chercher depuis N'IMPORTE QUEL ecran, sans le quitter.
//
// /draft « Page Recherche » du 19/11/2026 (conv-2018) : la palette blanche
// « Empilee » (tour 3), avec deux familles d'elements retenues :
//   3 · MON TRAVAIL -- le plus urgent d'abord, filet d'etat, qui s'en occupe,
//       delai legal, activite du dossier, filtres « A moi », « Hors delai »,
//       « Cette semaine », « M'attribuer » (Ctrl M) et « Attribuer a… » ;
//   6 · PIECES -- le passage trouve dans le TEXTE des pieces de l'arbre,
//       les annonces BODACC, les fichiers hors du greffe.
// Socle commun : la saisie, la liste a gauche et l'apercu a droite, → pour
// les gestes du resultat (← ou Echap pour revenir), le pied des raccourcis,
// et que faire quand rien n'est trouve (un SIREN inconnu ouvre un dossier).
//
// La RECHERCHE est en C# (Metier/RecherchePalette.cs) et la vue arrive par le
// plan de travail (Pont/PlanTravailPalette.cs) ; ce composant ne tient que ce
// qui est affichage : la ligne choisie, le mode « gestes », la frappe en cours.
// Seules les annonces BODACC se filtrent ici : celles de la base du greffe, ou l'exemple sans serveur, que rend le pont
// (ecrans/annoncesBodacc.ts, plan « RIG v3 100 % fonctionnel », lot 20) ; une annonce d'exemple est marquee « exemple ».
// fix-ok: cause mesuree -- la palette filtrait la constante AnnoncesBodacc (EcranBodacc.tsx:92, l'exemple) meme branchee
//   au serveur ; elle prend maintenant les annonces du pont (useAnnoncesCherchees), en plusieurs remplacements cibles.
//
// « SUR CE DOSSIER » (plan « Vue du dossier = coeur des actions », lot 5,
// 20/11/2026) : sur une affaire ouverte, les actions de sa barre viennent EN
// TETE, filtrees par le C# (RecherchePalette.Actions) ; Entree en joue une
// comme la barre (jouerAction : le geste « actionDossier », ou la copie).
//
// « DANS TOUS LES GREFFES » (pilote plan-d1422f81, lot 3, 10/12/2026) : les fiches que le serveur
// trouve dans l'index des greffes visibles (accueil/RechercheNationale.tsx) ; la frappe part quand
// elle se pose, et la section dit toujours ou elle en est (en cours, indisponible, aucune fiche).
// Lot 5 : une ligne par societe (le serveur regroupe les fiches d'un greffe qui portent le meme SIREN),
// ce qu'elle regroupe en chiffres, et son detail a deplier sous la ligne et dans l'apercu.
// Toutes les lignes (10/12/2026) : le titre dit le total, la suite se charge quand le bas de la liste approche.
//
// « VERRE LIQUIDE » (/draft du 17/12/2026, conv-2723 : proposition 6, sur la mise en page de la 5 « Les sources en
// onglets ») : les SOURCES en onglets au-dessus de la liste, chacune avec son compte qui suit la frappe, et Tab passe a la
// suivante (les filtres de « Mon travail » restent dessous, au clic) ; la liste a gauche ; a droite, l'APERCU de la ligne
// choisie, meme avant de taper, avec en bas ses gestes qui ont une touche (les autres restent a →). Des panneaux de verre
// bombes sur une lumiere qui derive lentement (Lumiere) ; la plaque de la ligne choisie et la pastille de l'onglet actif
// COULENT d'une place a l'autre (couler). Echap efface la saisie, puis ferme la palette quand elle est vide.
//
// « DOSSIERS ET AFFAIRES » (TRA-008, plan « Reconstruction de RIG — phase 3 », lot 7, 18/12/2026) : ce que le texte tape porte dans la base
// du greffe -- procedure collective, instance (n° de role ou de repertoire general), affaire, ou leur nom (ecrans/affaires/dossiersTrouves.ts).
// Entree ouvre sa page (le numero qui la porte : aller('aff', …)), quel que soit l'ecran d'ou la palette est ouverte.

import { Fragment, useEffect, useLayoutEffect, useMemo, useRef, useState } from 'react'
import type { KeyboardEvent as ToucheReact, ReactNode } from 'react'
import {
  ChoixGreffes, clicFiche, compteNationale, correspondanceExpliquee, correspondanceLisible, DeplierGroupe, detailFiche, DetailGroupe,
  EtatNationale, regroupeLisible, sirenLisible, SuiteNationale, useRechercheNationale,
} from '../accueil/RechercheNationale'
import type { AnnonceBodacc } from '../ecrans/EcranBodacc'
import { useAnnoncesCherchees } from '../ecrans/annoncesBodacc'
import { LibelleNature, useDossiersTrouves, type DossierTrouve } from '../ecrans/affaires/dossiersTrouves'
import { Exemple } from '../ecrans/formes/commun'
import { jouerAction } from '../plan/ActionsDossier'
import type {
  ActionPaletteVue, ElementPaletteVue, EcranPaletteVue, FicheNationale, GestePlan, HorsGreffePaletteVue, NationalePaletteVue, PaletteVue,
  PiecePaletteVue, TravailPaletteVue,
} from '../plan/types'

// ---------------------------------------------------------------- texte

/** Sans accents ni casse, MEME LONGUEUR : une position trouvee vaut dans le texte d'origine. */
function plier(texte: string): string {
  let r = ''
  for (const c of texte) {
    const p = (c.normalize('NFD')[0] ?? c).toUpperCase()
    r += p.length === 1 ? p : c
  }
  return r
}

/** Les mots tapes (deux caracteres au moins), plies. */
function motsDe(saisie: string): string[] {
  return saisie.split(/\s+/).map(plier).filter((m) => m.length >= 2)
}

/** Le texte, avec les mots tapes surlignes (accents et casse ignores). */
export function Surligne({ texte, saisie }: { texte: string, saisie: string }) {
  const mots = motsDe(saisie)
  if (mots.length === 0) return <>{texte}</>
  const plie = plier(texte)
  const marque = new Array<boolean>(texte.length).fill(false)
  for (const m of mots) {
    for (let i = plie.indexOf(m); i >= 0; i = plie.indexOf(m, i + m.length)) marque.fill(true, i, i + m.length)
  }
  const morceaux: ReactNode[] = []
  let debut = 0
  for (let i = 1; i <= texte.length; i++) {
    if (i === texte.length || marque[i] !== marque[debut]) {
      const bout = texte.slice(debut, i)
      morceaux.push(marque[debut] ? <mark key={debut}>{bout}</mark> : bout)
      debut = i
    }
  }
  return <>{morceaux}</>
}

/** Une annonce BODACC repond-elle a la saisie ? Chaque mot doit s'y retrouver. */
export function annonceRepond(a: AnnonceBodacc, saisie: string): boolean {
  const mots = motsDe(saisie)
  if (mots.length === 0 || plier(saisie).replace(/\s/g, '').length < 3) return false
  const tout = plier([a.numAnnonce, a.typeAnnonce, a.texte, a.dossier, a.numPc].join(' '))
  return mots.every((m) => tout.includes(m))
}

/** Le clic d'une ligne « Hors du greffe » : la page de consultation, sur la societe de la ligne (Pont/PlanTravailHorsGreffe.cs). */
export function ouvrirHorsGreffe(h: HorsGreffePaletteVue, plan: GestePlan): void {
  plan('paletteHorsGreffe', { code: h.code, nom: h.nom, siren: h.siren, numero: h.numero })
}

function copier(texte: string): void {
  void navigator.clipboard?.writeText(texte).catch(() => undefined)
}

// ---------------------------------------------------------------- pictos

const TRACES: Record<string, ReactNode> = {
  dem: <><path d="M4 2h6l3 3v9H4z" /><path d="M6 8h5M6 11h5" /></>,
  aff: <path d="M2 5h4l1.5 1.5H14V13H2z" />,
  cou: <><path d="M2 4h12v9H2z" /><path d="m2 4 6 5 6-5" /></>,
  doc: <><path d="M4 2h6l3 3v9H4z" /><path d="M10 2v3h3" /></>,
  piece: <><path d="M3 2h6l3 3v4" /><path d="M3 2v12h5" /><circle cx="11.5" cy="11.5" r="2.3" /><path d="m13.2 13.2 1.6 1.6" /></>,
  annonce: <><path d="M3 6h3l5-3v10L6 10H3z" /><path d="M6 10v3" /></>,
  hors: <><circle cx="8" cy="8" r="6" /><path d="M2 8h12M8 2c2 2 2 10 0 12M8 2c-2 2-2 10 0 12" /></>,
  siren: <><path d="M3 3h10v10H3z" /><path d="M8 5.5v5M5.5 8h5" /></>,
  loupe: <><circle cx="7" cy="7" r="4.5" /><path d="m10.5 10.5 3.5 3.5" /></>,
  ecran: <><path d="M2 3h12v8H2z" /><path d="M6 14h4M8 11v3" /></>,
  agir: <path d="M9 1.5 3.5 9H8l-1 5.5L12.5 7H8z" />,
}

export function Picto({ nom }: { nom: string }) {
  return (
    <svg className="rig-palette__picto" viewBox="0 0 16 16" aria-hidden="true">{TRACES[nom] ?? TRACES.doc}</svg>
  )
}

export function Avatar({ initiales, moi }: { initiales: string, moi?: boolean }) {
  return <span className={'rig-palette__avatar' + (moi ? ' rig-palette__avatar--moi' : '')}>{initiales}</span>
}

export function Touche({ children }: { children: ReactNode }) {
  return <span className="rig-palette__touche">{children}</span>
}

// ---------------------------------------------------------------- ce que la liste montre

type Element =
  | { sorte: 'action', a: ActionPaletteVue }
  | { sorte: 'travail', t: TravailPaletteVue }
  | { sorte: 'ecran', e: EcranPaletteVue }
  | { sorte: 'element', el: ElementPaletteVue }
  | { sorte: 'piece', p: PiecePaletteVue }
  | { sorte: 'annonce', a: AnnonceBodacc, exemple: boolean }
  | { sorte: 'hors', h: HorsGreffePaletteVue }
  | { sorte: 'siren', siren: string }
  | { sorte: 'fiche', f: FicheNationale }
  | { sorte: 'trouve', d: DossierTrouve }

/** Les sources, en onglets au-dessus de la liste (Verre liquide) : chaque groupe en a une. */
type Source = 'tout' | 'tr' | 'af' | 'ec' | 'ho' | 'pi' | 'bo'
const SOURCES: ReadonlyArray<readonly [Source, string]> = [
  ['tout', 'Partout'], ['tr', 'Mon travail'], ['af', 'Dossiers et affaires'], ['ec', 'Ecrans'], ['ho', 'Hors du greffe'], ['pi', 'Texte des pieces'],
  ['bo', 'BODACC'],
]

/** source : son onglet, null = « Partout » seul (« Sur ce dossier ») ; droite : ce qui se pose au bout du titre (le choix
 *  des greffes) ; etat : la ligne dite quand le groupe n'a pas d'element a montrer (recherche en cours, indisponible) ;
 *  bas : ce qui suit ses elements (la suite a charger). */
interface Groupe {
  titre: string, source: Exclude<Source, 'tout'> | null, compte?: number | string, elements: Element[]
  droite?: ReactNode, etat?: ReactNode, bas?: ReactNode
}

interface Geste { groupe: string, libelle: string, detail?: string, touche?: string, faire: () => void }

const NATURES: Record<string, string> = { dem: 'la demande', aff: 'l affaire', cou: 'le dossier du courrier', doc: 'le dossier de l acte' }

export interface ProprietesPalette {
  vue: PaletteVue
  plan: GestePlan
  /** Dessinee DANS la barre de recherche de l'accueil (composants/accueil/Recherche.tsx) :
   *  sa saisie prend la place de celle de la barre, le reste pend dessous. */
  ancree?: boolean
}

/** Le texte d'attente de la barre de l'accueil, ouverte ou fermee : la meme barre. */
export const ATTENTE_BARRE = 'Rechercher un SIREN, une société, un dirigeant, un n° de demande…'

export function Palette({ vue, plan, ancree = false }: ProprietesPalette) {
  // La frappe vit ICI : le champ suit le clavier sans attendre la vue du C#,
  // qui ne fait que repondre a ce qui est tape.
  const [saisie, poserSaisie] = useState(vue.texte)
  const [choisi, choisir] = useState(0)
  const [enGestes, passerEnGestes] = useState(false)
  const [filtreGestes, poserFiltreGestes] = useState('')
  const [gesteChoisi, choisirGeste] = useState(0)
  const [copie, poserCopie] = useState<string | null>(null)
  const [source, poserSource] = useState<Source>('tout')
  // Les societes depliees (cle : l'id de leur ligne) : leur detail s'affiche sous la ligne.
  const [deplies, poserDeplies] = useState<ReadonlySet<string>>(new Set())
  const basculer = (id: string) => poserDeplies((d) => { const n = new Set(d); if (!n.delete(id)) n.add(id); return n })
  const champ = useRef<HTMLInputElement>(null)
  const liste = useRef<HTMLDivElement>(null)
  const barre = useRef<HTMLDivElement>(null)
  const boite = useRef<HTMLDivElement>(null)
  const onglets = useRef<HTMLDivElement>(null)
  const plaque = useRef<HTMLElement>(null)
  const pastille = useRef<HTMLElement>(null)
  const placePlaque = useRef<Place | null>(null)
  const placePastille = useRef<Place | null>(null)

  useEffect(() => { champ.current?.focus() }, [enGestes])
  // Ctrl K peut derouler la palette sous une barre que la page a fait defiler
  // hors de vue, ou tout en bas : on ramene la barre en haut pour que sa liste
  // se voie.
  // Accrochee, la palette descend jusqu'au bas de la fenetre, comme la maquette Verre liquide : sa hauteur est la place
  // sous la barre (marge comprise), refaite quand la fenetre change de taille ou que la barre remonte.
  useLayoutEffect(() => {
    if (!ancree) return
    const ajuster = () => {
      const b = barre.current, p = boite.current
      if (b && p) p.style.height = Math.max(320, Math.round(window.innerHeight - b.getBoundingClientRect().bottom - 22)) + 'px'
    }
    const r = barre.current?.getBoundingClientRect()
    if (r && (r.top < 0 || r.top > window.innerHeight * 0.4)) barre.current?.scrollIntoView?.({ block: 'start' })
    ajuster()
    window.addEventListener('resize', ajuster)
    return () => window.removeEventListener('resize', ajuster)
  }, [ancree])
  // Accrochee a la barre, elle n'a pas de voile : un clic hors de la barre et
  // de sa liste la ferme, comme une liste deroulante.
  useEffect(() => {
    if (!ancree) return
    const surClic = (e: MouseEvent) => {
      if (barre.current && !barre.current.contains(e.target as Node)) plan('paletteFermer')
    }
    document.addEventListener('mousedown', surClic)
    return () => document.removeEventListener('mousedown', surClic)
  }, [ancree, plan])
  useEffect(() => {
    if (copie === null) return
    const minuteur = window.setTimeout(() => poserCopie(null), 1400)
    return () => window.clearTimeout(minuteur)
  }, [copie])

  const texte = vue.texte.trim()
  const cherchees = useAnnoncesCherchees(texte)
  const annonces = useMemo(() => cherchees.annonces.filter((a) => annonceRepond(a, texte)), [cherchees, texte])
  // La frappe en cours (pas la vue du C#, en retard d'une touche) part vers les greffes quand elle se pose.
  useRechercheNationale(saisie, plan)
  const nationale = vue.nationale
  const trouves = useDossiersTrouves(texte)

  const tous: Groupe[] = []
  // Sur l'affaire ouverte, ce qu'on peut y faire passe devant ce qu'on peut y chercher.
  if (vue.actions.length > 0) {
    tous.push({ titre: 'Sur ce dossier', source: null, compte: vue.actions.length, elements: vue.actions.map((a) => ({ sorte: 'action', a })) })
  }
  if (texte.length === 0) {
    tous.push({ titre: 'A traiter maintenant', source: 'tr', compte: vue.travailTrouve, elements: vue.travail.map((t) => ({ sorte: 'travail', t })) })
  } else {
    if (vue.travail.length > 0) {
      tous.push({ titre: 'Le plus urgent d abord', source: 'tr', compte: vue.travailTrouve, elements: vue.travail.map((t) => ({ sorte: 'travail', t })) })
    }
    if (trouves.length > 0) {
      tous.push({ titre: 'Dossiers, affaires et instances', source: 'af', compte: trouves.length, elements: trouves.map((d) => ({ sorte: 'trouve', d })) })
    }
    if (vue.ecrans.length > 0) tous.push({ titre: 'Ecrans', source: 'ec', compte: vue.ecrans.length, elements: vue.ecrans.map((e) => ({ sorte: 'ecran', e })) })
    if (vue.elements.length > 0) {
      tous.push({ titre: 'Dans l arbre du dossier', source: 'pi', compte: vue.elements.length, elements: vue.elements.map((el) => ({ sorte: 'element', el })) })
    }
    const pieces = vue.pieces.filter((p) => !p.annonce)
    if (pieces.length > 0) tous.push({ titre: 'Dans le texte des pieces', source: 'pi', compte: pieces.length, elements: pieces.map((p) => ({ sorte: 'piece', p })) })
    const avis = vue.pieces.filter((p) => p.annonce)
    if (avis.length + annonces.length > 0) {
      tous.push({
        titre: 'Annonces BODACC', source: 'bo', compte: avis.length + annonces.length,
        elements: [...avis.map((p): Element => ({ sorte: 'piece', p })), ...annonces.map((a): Element => ({ sorte: 'annonce', a, exemple: cherchees.exemple }))],
      })
    }
    if (nationale) {
      // Le compte est le TOTAL des lignes, pas celles deja chargees : la suite vient en defilant.
      const compte = compteNationale(nationale)
      tous.push({
        titre: nationale.titre, source: 'ho', ...(compte !== undefined ? { compte } : {}),
        elements: nationale.fiches.map((f) => ({ sorte: 'fiche', f })),
        droite: <ChoixGreffes nationale={nationale} plan={plan} apres={() => { choisir(0); champ.current?.focus() }} />,
        etat: <EtatNationale nationale={nationale} />,
        bas: <SuiteNationale nationale={nationale} plan={plan} defilant={liste} />,
      })
    }
    if (vue.sirenInconnu) tous.push({ titre: 'Que faire de ce SIREN', source: 'tr', elements: [{ sorte: 'siren', siren: vue.sirenInconnu }] })
    if (vue.horsGreffe.length > 0) tous.push({ titre: 'Hors du greffe', source: 'ho', compte: vue.horsGreffe.length, elements: vue.horsGreffe.map((h) => ({ sorte: 'hors', h })) })
  }
  // L'onglet « Dossiers et affaires » n'est la que si la base du greffe a trouve quelque chose (sans serveur, jamais) ; choisi, il reste.
  const sources = SOURCES.filter(([k]) => k !== 'af' || trouves.length > 0 || source === 'af')
  const dansSource = (s: Source) => s === 'tout' ? tous : tous.filter((g) => g.source === s)
  const groupes = dansSource(source)
  // Le compte d'un onglet suit la frappe. Le texte des pieces et les annonces ne se cherchent qu'a partir de trois
  // caracteres (RecherchePalette.Passages, annonceRepond) : avant, leur onglet dit « – » (pas cherche), pas « 0 ».
  const troisCaracteres = texte.replace(/\s+/g, ' ').length >= 3
  function compteDe(s: Source): number | null {
    const n = dansSource(s).reduce((t, g) => t + (typeof g.compte === 'number' ? g.compte : g.elements.length), 0)
    return n === 0 && (s === 'pi' || s === 'bo') && !troisCaracteres ? null : n
  }
  const elements = groupes.flatMap((g) => g.elements)
  // Un SIREN inconnu n'est pas « aucun resultat » : la liste dit quoi en faire (maquette Verre liquide).
  const rien = texte.length > 0 && vue.travail.length === 0 && vue.pieces.length === 0 && annonces.length === 0 && trouves.length === 0
    && vue.ecrans.length === 0 && vue.elements.length === 0 && vue.actions.length === 0 && !vue.sirenInconnu
    // Les greffes n'ont pas encore repondu, ne repondent pas, ou ont trouve : ce n'est pas « aucun resultat ».
    && (nationale === null || (nationale.etat === 'pret' && nationale.fiches.length === 0))
  const index = Math.min(choisi, Math.max(elements.length - 1, 0))
  const courant: Element | undefined = elements[index]

  // La ligne choisie reste a l'ecran quand les fleches la deplacent.
  useEffect(() => {
    liste.current?.querySelector('[data-choisi="oui"]')?.scrollIntoView?.({ block: 'nearest' })
  }, [index, enGestes, gesteChoisi, source])
  // Apres chaque rendu, avant l'image : la plaque passe sous la ligne choisie, la pastille sous l'onglet actif ; chacune
  // coule de son ancienne place si elle en change. Le bas de la liste s'estompe tant qu'il reste des lignes dessous.
  useLayoutEffect(() => {
    if (plaque.current) placePlaque.current = poser(plaque.current, liste.current?.querySelector<HTMLElement>('[data-choisi="oui"]') ?? null, placePlaque.current, 'y')
    if (pastille.current) placePastille.current = poser(pastille.current, onglets.current?.querySelector<HTMLElement>('[aria-selected="true"]') ?? null, placePastille.current, 'x')
    marquerDebord()
  })
  function marquerDebord() {
    const l = liste.current
    if (l) l.dataset.deborde = l.scrollTop + l.clientHeight < l.scrollHeight - 2 ? 'oui' : 'non'
  }

  const aller = (nature: string, cle: string) => plan('paletteAller', { nature, cle })
  const copierAvecAvis = (valeur: string, quoi: string) => { copier(valeur); poserCopie(quoi) }

  function gestesDe(e: Element): Geste[] {
    switch (e.sorte) {
      case 'action': {
        const a = e.a
        return [{ groupe: 'Sur ce dossier', libelle: a.libelle, detail: a.detail, touche: 'Entree',
                  faire: () => jouerAction(a, plan, (texte, quoi) => copierAvecAvis(texte, quoi + ' copie')) }]
      }
      case 'travail': {
        const t = e.t
        const g: Geste[] = []
        if (t.cle) g.push({ groupe: 'Ouvrir', libelle: 'Ouvrir ' + NATURES[t.nature], detail: t.cle, touche: 'Entree', faire: () => aller(t.nature, t.cle) })
        if (t.ecran && t.ecranLibelle) g.push({ groupe: 'Ouvrir', libelle: 'Ouvrir l ecran ' + t.ecranLibelle, ...(t.cle ? {} : { touche: 'Entree' }), faire: () => aller('ecran', t.ecran) })
        if (t.nature === 'dem' && t.enCours) {
          if (t.attribuable) {
            // Les memes mots que la colonne de suivi (« M'attribuer », Suivi.tsx) et, plus bas,
            // que la barre du dossier (« Copier le n° ») : parcours du lot 6, 20/11/2026.
            g.push({ groupe: 'Mon travail', libelle: "M'attribuer", detail: t.qui ? 'aujourd hui ' + t.qui.signature : 'personne ne s en occupe', touche: 'Ctrl M', faire: () => plan('paletteAttribuer', { numero: t.numero, signature: null }) })
          }
          for (const a of vue.agents) {
            if (a.signature === vue.moi.signature || a.signature === t.qui?.signature) continue
            g.push({ groupe: 'Mon travail', libelle: 'Attribuer a ' + a.nom, detail: a.signature, faire: () => plan('paletteAttribuer', { numero: t.numero, signature: a.signature }) })
          }
        }
        g.push({ groupe: 'Copier', libelle: 'Copier le n°', detail: t.numero, touche: 'Ctrl C', faire: () => copierAvecAvis(t.numero, 'n° copie') })
        if (t.siren) g.push({ groupe: 'Copier', libelle: 'Copier le SIREN', detail: t.siren, faire: () => copierAvecAvis(t.siren, 'SIREN copie') })
        return g
      }
      case 'ecran':
        return [{ groupe: 'Ouvrir', libelle: 'Ouvrir l ecran ' + e.e.libelle, touche: 'Entree', faire: () => aller('ecran', e.e.code) }]
      case 'element': {
        const el = e.el
        return [
          { groupe: 'Ouvrir', libelle: el.piece ? 'Ouvrir la piece' : 'Ouvrir dans l arbre', detail: el.lieu, touche: 'Entree', faire: () => plan('palettePiece', el.chemin) },
          { groupe: 'Copier', libelle: 'Copier le libelle', detail: el.libelle, touche: 'Ctrl C', faire: () => copierAvecAvis(el.libelle, 'libelle copie') },
        ]
      }
      case 'piece': {
        const p = e.p
        const passage = (p.avant + p.trouve + p.apres).replace(/^…|…$/g, '')
        return [
          { groupe: 'Cette piece', libelle: 'Ouvrir la piece', detail: p.libelle, touche: 'Entree', faire: () => plan('palettePiece', p.chemin) },
          { groupe: 'Cette piece', libelle: 'Ouvrir le dossier ' + vue.numeroDesPieces, faire: () => aller('aff', vue.numeroDesPieces) },
          { groupe: 'Copier', libelle: 'Copier le passage', touche: 'Ctrl C', faire: () => copierAvecAvis(passage, 'passage copie') },
        ]
      }
      case 'annonce': {
        const a = e.a
        // Le clic ouvre son DOSSIER, comme un clic sur l'annonce dans l'ecran BODACC ; l'ecran ne vient qu'apres : il ne montre
        // que la periode de RIG v2, la recherche trouve aussi les annonces plus anciennes. Sans dossier, l'ecran.
        const g: Geste[] = []
        if (a.dossier) g.push({ groupe: 'Ouvrir', libelle: 'Ouvrir le dossier', detail: a.dossier, touche: 'Entree', faire: () => aller('aff', a.dossier) })
        g.push({ groupe: 'Ouvrir', libelle: 'Ouvrir l ecran BODACC', detail: a.numAnnonce, ...(a.dossier ? {} : { touche: 'Entree' }), faire: () => aller('ecran', 'BODACC') })
        g.push({ groupe: 'Copier', libelle: 'Copier le n° d annonce', detail: a.numAnnonce, touche: 'Ctrl C', faire: () => copierAvecAvis(a.numAnnonce, 'n° copie') })
        return g
      }
      case 'hors': {
        // Le clic ouvre la page « Hors du greffe » sur cette societe : rien n'y est branche, elle le dit et donne ce qui se
        // fait deja ; le dossier de la societe, quand la recherche le connait, reste a un geste.
        const h = e.h
        const g: Geste[] = [{ groupe: 'Ouvrir', libelle: 'Ouvrir la consultation ' + h.source, detail: h.sujet, touche: 'Entree',
                              faire: () => ouvrirHorsGreffe(h, plan) }]
        if (h.numero) g.push({ groupe: 'Ouvrir', libelle: 'Ouvrir le dossier', detail: h.numero, faire: () => aller('aff', h.numero) })
        g.push({ groupe: 'Copier', libelle: 'Copier le SIREN', detail: h.siren, touche: 'Ctrl C', faire: () => copierAvecAvis(h.siren, 'SIREN copie') })
        return g
      }
      case 'trouve': {
        // Entree ouvre sa page par le numero qui la porte (le dossier judiciaire d'une PC ou d'une instance, le dossier de l'affaire).
        const d = e.d
        const g: Geste[] = []
        if (d.aOuvrir) g.push({ groupe: 'Ouvrir', libelle: d.nature === 'affaire' ? 'Ouvrir son dossier' : 'Ouvrir la page', detail: d.aOuvrir, touche: 'Entree', faire: () => aller('aff', d.aOuvrir!) })
        g.push({ groupe: 'Copier', libelle: 'Copier le n°', detail: d.numero, touche: d.aOuvrir ? 'Ctrl C' : 'Entree', faire: () => copierAvecAvis(d.numero, 'n° copie') })
        return g
      }
      case 'siren':
        return [
          { groupe: 'Faire', libelle: 'Ouvrir un dossier pour ce SIREN', detail: 'le SIREN est deja rempli', touche: 'Entree', faire: () => aller('siren', e.siren) },
          { groupe: 'Copier', libelle: 'Copier le SIREN', detail: e.siren, touche: 'Ctrl C', faire: () => copierAvecAvis(e.siren, 'SIREN copie') },
        ]
      case 'fiche': {
        const f = e.f
        const g: Geste[] = []
        // Le clic (et Entree) : le dossier de la ligne, ou la recherche recentree sur son SIREN (clicFiche) ; sans l'un
        // ni l'autre (une fiche seule, le serveur ne regroupe que par SIREN), la copie de son nom. Les copies ensuite.
        const clic = clicFiche(f, plan, chercher)
        if (clic) g.push({ groupe: 'Ouvrir', libelle: clic.libelle, detail: clic.detail, touche: 'Entree', faire: clic.faire })
        // Entree joue le premier geste, Ctrl C la premiere copie : les touches qui restent aux copies, dans l'ordre.
        const touches = clic ? ['Ctrl C'] : ['Entree', 'Ctrl C']
        if (f.siren) g.push({ groupe: 'Copier', libelle: 'Copier le SIREN', detail: sirenLisible(f.siren), touche: touches.shift()!, faire: () => copierAvecAvis(f.siren!, 'SIREN copie') })
        const toucheNom = touches.shift()
        g.push({ groupe: 'Copier', libelle: 'Copier le nom', detail: f.libelle, ...(toucheNom ? { touche: toucheNom } : {}), faire: () => copierAvecAvis(f.libelle, 'nom copie') })
        if (f.numero) g.push({ groupe: 'Copier', libelle: 'Copier le n°', detail: f.numero, faire: () => copierAvecAvis(f.numero!, 'n° copie') })
        return g
      }
    }
  }

  const gestes = courant ? gestesDe(courant) : []
  const gestesFiltres = gestes.filter((g) => motsDe(filtreGestes).every((m) => plier(g.libelle + ' ' + (g.detail ?? '')).includes(m)))
  const indexGeste = Math.min(gesteChoisi, Math.max(gestesFiltres.length - 1, 0))

  function changerSaisie(t: string) {
    if (enGestes) { poserFiltreGestes(t); choisirGeste(0); return }
    poserSaisie(t)
    choisir(0)
    plan('paletteTexte', t)
  }
  /** Recentre la recherche sur ce texte (le SIREN d'une ligne sans dossier), comme s'il etait tape : on revient aux
   *  resultats, depuis les gestes s'il le faut. */
  function chercher(t: string) {
    passerEnGestes(false); poserFiltreGestes('')
    poserSaisie(t); choisir(0)
    plan('paletteTexte', t)
    champ.current?.focus()
  }
  function entrerEnGestes() {
    if (!courant || gestes.length === 0) return
    passerEnGestes(true); poserFiltreGestes(''); choisirGeste(0)
  }
  function revenir() { passerEnGestes(false); poserFiltreGestes('') }
  // Une autre source ou un autre filtre change la liste : la ligne choisie redevient la premiere, et les gestes ouverts
  // se referment avec l'ancienne ligne.
  // fix-ok: cause mesuree -- sans revenir() ici, les gestes restaient ouverts et passaient a la premiere ligne de la
  //   nouvelle liste : Entree jouait un geste sur une ligne jamais choisie (test « un onglet ou un filtre… », rouge puis vert).
  function nouvelleListe() { revenir(); choisir(0) }
  function changerSource(s: Source) { poserSource(s); nouvelleListe() }
  function sourceSuivante(sens: number) {
    const i = sources.findIndex(([k]) => k === source)
    changerSource(sources[(i + sens + sources.length) % sources.length]![0])
  }

  function surTouche(e: ToucheReact<HTMLDivElement>) {
    const ctrl = e.ctrlKey || e.metaKey
    const fin = champ.current ? champ.current.selectionStart === champ.current.value.length : true
    if (e.key === 'Escape') {
      // Echap remonte d'un cran : des gestes aux resultats, puis la saisie s'efface, puis la palette se ferme. La
      // touche s'arrete ici : le plan de travail fermerait l'ecran dessous.
      e.preventDefault(); e.stopPropagation()
      if (enGestes) revenir(); else if (saisie.length > 0) changerSaisie(''); else plan('paletteFermer')
    } else if (e.key === 'ArrowDown' || e.key === 'ArrowUp') {
      e.preventDefault()
      const pas = e.key === 'ArrowDown' ? 1 : -1
      if (enGestes) choisirGeste(Math.max(0, Math.min(gestesFiltres.length - 1, indexGeste + pas)))
      else choisir(Math.max(0, Math.min(elements.length - 1, index + pas)))
    } else if (e.key === 'ArrowRight' && !enGestes && fin) {
      e.preventDefault(); entrerEnGestes()
    } else if (e.key === 'ArrowLeft' && enGestes && filtreGestes.length === 0) {
      e.preventDefault(); revenir()
    } else if (e.key === 'Enter') {
      e.preventDefault()
      const g = enGestes ? gestesFiltres[indexGeste] : gestes[0]
      g?.faire()
      if (enGestes && g && g.groupe === 'Mon travail') revenir()
    } else if (e.key === 'Tab' && !enGestes) {
      e.preventDefault(); sourceSuivante(e.shiftKey ? -1 : 1)
    } else if (ctrl && e.key.toLowerCase() === 'k') {
      // Deja ouverte : Ctrl K reselectionne la saisie, pour taper autre chose.
      e.preventDefault(); e.stopPropagation()
      champ.current?.focus(); champ.current?.select()
    } else if (ctrl && e.key.toLowerCase() === 'm' && courant?.sorte === 'travail' && courant.t.attribuable) {
      e.preventDefault(); plan('paletteAttribuer', { numero: courant.t.numero, signature: null })
    } else if (ctrl && e.key.toLowerCase() === 'c' && champ.current && champ.current.selectionStart === champ.current.selectionEnd) {
      // Ctrl C sans texte selectionne dans la saisie : copie le resultat choisi.
      const g = gestes.find((x) => x.touche === 'Ctrl C')
      if (g) { e.preventDefault(); g.faire() }
    }
  }

  const choisiTravail = courant?.sorte === 'travail' ? courant.t : null

  // La saisie : dans sa propre ligne (palette flottante) ou dans la barre de
  // l'accueil (palette accrochee), avec la meme classe que le champ de la barre.
  const fil = enGestes && courant && <span className="rig-palette__fil">{libelleCourt(courant)}<i>›</i></span>
  const saisieChamp = (
    <input ref={champ} className={ancree ? 'rig-recherche__saisie' : 'rig-palette__champ'} value={enGestes ? filtreGestes : saisie}
           onChange={(e) => changerSaisie(e.target.value)} spellCheck={false} autoComplete="off"
           aria-label={enGestes ? 'Filtrer les gestes' : 'Rechercher'}
           placeholder={enGestes ? 'Filtrer les gestes…' : ancree ? ATTENTE_BARRE : 'Rechercher un SIREN, une société, un n° de demande, un mot dans les pieces…'} />
  )
  const avisCopie = copie && <span className="rig-palette__copie">{copie}</span>
  // La meme recherche dans un onglet, avec la liseuse des pieces (ecrans/EcranRecherche.tsx).
  const enPage = (
    <button type="button" tabIndex={-1} className="rig-palette__enpage" title="La meme recherche dans un onglet, avec la liseuse des pieces"
            onClick={() => plan('paletteEnPage')}>Ouvrir en page</button>
  )

  if (ancree) {
    return (
      <div ref={barre} className="rig-recherche rig-recherche--fixe rig-recherche--palette" onKeyDown={surTouche}>
        <span style={{ font: '13px var(--rig-font-mono)', color: 'var(--rig-focus)' }}>{'⌕'}</span>
        {' '}
        {fil}
        {saisieChamp}
        {avisCopie}
        {' '}
        {enPage}
        <Touche>Echap</Touche>
        <div ref={boite} className="rig-palette rig-palette--ancree" role="dialog" aria-label="Rechercher partout">
          <Lumiere />
          {panneau()}
        </div>
      </div>
    )
  }

  return (
    <div className="rig-palette__voile" onMouseDown={() => plan('paletteFermer')}>
      <div className="rig-palette" role="dialog" aria-label="Rechercher partout" onKeyDown={surTouche}
           onMouseDown={(e) => e.stopPropagation()}>
        <Lumiere />
        {/* ---- La saisie ---- */}
        <div className="rig-palette__saisie">
          <Picto nom="loupe" />
          {fil}
          {saisieChamp}
          {avisCopie}
          {enPage}
          <Touche>Echap</Touche>
        </div>
        {panneau()}
      </div>
    </div>
  )

  /** Ce qui est sous la saisie : les sources en onglets, la liste et l'apercu, le pied. */
  function panneau() {
    const nomSource = sources.find(([k]) => k === source)![1]
    // La plaque prend le ton de la ligne de travail choisie (son filet), l'accent du theme pour le reste.
    const ton = enGestes ? 'focus' : courant?.sorte === 'travail' ? courant.t.filet : 'focus'
    const copiable = gestes.some((g) => g.touche === 'Ctrl C')
    return <>
        {/* ---- Les sources, en onglets : leur compte suit la frappe, Tab passe a la suivante ---- */}
        <div className="rig-palette__onglets" ref={onglets} role="tablist" aria-label="Chercher dans">
          <i className="rig-palette__pastille" ref={pastille} aria-hidden="true"></i>
          {sources.map(([k, nom]) => {
            const n = compteDe(k)
            return (
              <button key={k} type="button" tabIndex={-1} role="tab" aria-selected={k === source}
                      className={'rig-palette__source' + (k === source ? ' rig-palette__source--active' : '') + (n ? '' : ' rig-palette__source--vide')}
                      onMouseDown={(e) => e.preventDefault()} onClick={() => changerSource(k)}>
                {nom}<b>{n === null ? '–' : n}</b>
              </button>
            )
          })}
          <span className="rig-palette__mini">
            <span><b className={vue.bilan.horsDelai > 0 ? 'rig-palette__al' : ''}>{vue.bilan.horsDelai}</b>hors delai</span>
            <span><b>{vue.bilan.mAttendent}</b>m attendent</span>
          </span>
        </div>

        <div className="rig-palette__corps">
          <div className="rig-palette__gauche">
            {/* ---- Les filtres de « Mon travail », sous ses onglets ---- */}
            {(source === 'tout' || source === 'tr') && (
              <div className="rig-palette__filtres">
                {vue.filtres.map((f) => (
                  <button key={f.code} type="button" tabIndex={-1}
                          className={'rig-palette__filtre' + (f.code === vue.filtre ? ' rig-palette__filtre--actif' : '')
                                     + (f.nombre === 0 ? ' rig-palette__filtre--vide' : '')}
                          onClick={() => { plan('paletteFiltre', f.code); nouvelleListe(); champ.current?.focus() }}>
                    {f.libelle}<b>{f.nombre}</b>
                  </button>
                ))}
              </div>
            )}

            {/* ---- La liste : resultats, ou gestes du resultat choisi ---- */}
            <div className="rig-palette__liste" ref={liste} role="listbox" aria-label={enGestes ? 'Gestes du resultat' : 'Resultats'}
                 onScroll={marquerDebord}>
              <i className="rig-palette__plaque" ref={plaque} data-ton={ton} aria-hidden="true"></i>
              {!enGestes && rien && source === 'tout' && (
                <div className="rig-palette__rien"><Picto nom="loupe" /><span>Aucun resultat pour <b>« {texte} »</b></span></div>
              )}
              {!enGestes && groupes.map((g) => (
                <div key={g.titre} className="rig-palette__groupe">
                  <div className="rig-palette__titre">{g.titre}{g.compte !== undefined && <b>{g.compte}</b>}{g.droite}</div>
                  {g.etat}
                  {g.elements.map((el) => {
                    const i = elements.indexOf(el)
                    const deplie = el.sorte === 'fiche' && deplies.has(el.f.id)
                    return (
                      <Fragment key={i}>
                        <Ligne element={el} saisie={texte} choisie={i === index}
                               survoler={() => choisir(i)} ouvrir={() => gestesDe(el)[0]?.faire()}
                               gestes={() => { choisir(i); passerEnGestes(true); poserFiltreGestes(''); choisirGeste(0) }}
                               deplie={deplie} basculer={el.sorte === 'fiche' ? () => basculer(el.f.id) : undefined} />
                        {deplie && el.sorte === 'fiche' && <DetailGroupe fiche={el.f} saisie={texte} Surligne={Surligne} plan={plan} chercher={chercher} />}
                      </Fragment>
                    )
                  })}
                  {g.bas}
                </div>
              ))}
              {!enGestes && elements.length === 0 && !groupes.some((g) => g.etat) && !(rien && source === 'tout') && (
                <div className="rig-palette__rien"><span>{
                  (source === 'pi' || source === 'bo') && !troisCaracteres
                    ? (source === 'pi' ? 'Le texte des pieces se cherche' : 'Les annonces BODACC se cherchent') + ' a partir de trois caracteres.'
                    : texte.length === 0 && (source === 'tout' || source === 'tr') ? 'Rien a traiter avec ce filtre.'
                    : texte.length === 0 ? `Tape ce que tu cherches dans « ${nomSource} ».`
                    : <>Rien dans « {nomSource} » pour <b>« {texte} »</b></>
                }</span></div>
              )}
              {enGestes && gestesFiltres.map((g, i) => (
                <div key={g.libelle + i}>
                  {gestesFiltres[i - 1]?.groupe !== g.groupe && <div className="rig-palette__titre">{g.groupe}</div>}
                  <button type="button" tabIndex={-1} data-choisi={i === indexGeste ? 'oui' : undefined}
                          className={'rig-palette__ligne' + (i === indexGeste ? ' rig-palette__ligne--choisie' : '')}
                          onMouseEnter={() => choisirGeste(i)}
                          onClick={() => { g.faire(); if (g.groupe === 'Mon travail') revenir() }}>
                    <span className="rig-palette__texte"><span className="rig-palette__t1">{g.libelle}</span>
                      {g.detail && <span className="rig-palette__t2">{g.detail}</span>}</span>
                    {g.touche && <Touche>{g.touche}</Touche>}
                  </button>
                </div>
              ))}
              {enGestes && gestesFiltres.length === 0 && <div className="rig-palette__rien"><span>Aucun geste ne correspond.</span></div>}
            </div>
          </div>

          {/* ---- L'apercu de la ligne choisie, ses gestes a touche en bas ---- */}
          <div className="rig-palette__apercu">
            {courant
              ? <Apercu element={courant} vue={vue} plan={plan} chercher={chercher} gestes={gestes.filter((g) => g.touche)} />
              : nationale && nationale.etat !== 'pret' && (source === 'tout' || source === 'ho') ? <ApercuNationale nationale={nationale} />
              : texte.length > 0 && source === 'tout' ? <ApercuRien />
              : <div className="rig-palette__titre">Apercu</div>}
          </div>
        </div>

        {/* ---- Le pied des raccourcis ---- */}
        <div className="rig-palette__pied">
          {enGestes
            ? <><Touche>↑ ↓</Touche>choisir <Touche>Entree</Touche>lancer <Touche>←</Touche>ou <Touche>Echap</Touche>revenir aux resultats</>
            : <><Touche>↑ ↓</Touche>choisir <Touche>Entree</Touche>ouvrir <Touche>Tab</Touche>source suivante{' '}
                <span className={'rig-palette__raccourci' + (choisiTravail?.attribuable ? '' : ' rig-palette__raccourci--off')}><Touche>Ctrl M</Touche>m'attribuer</span>{' '}
                <span className={'rig-palette__raccourci' + (copiable ? '' : ' rig-palette__raccourci--off')}><Touche>Ctrl C</Touche>copier</span>{' '}
                <Touche>Echap</Touche>{saisie.length > 0 ? 'effacer' : 'fermer'}</>}
        </div>
    </>
  }
}

/** Une ligne « Hors du greffe » : le fichier et la societe (le SIREN tape quand elle n'a pas de nom)... */
function titreHors(h: HorsGreffePaletteVue): string { return `${h.source} · ${h.nom || h.sujet}` }
/** ... puis ce que le fichier dit, et le SIREN quand le titre porte le nom. */
function detailHors(h: HorsGreffePaletteVue): string { return h.nom && h.siren ? `${h.objet} · SIREN ${h.siren}` : h.objet }

function libelleCourt(e: Element): string {
  switch (e.sorte) {
    case 'action': return e.a.libelle
    case 'travail': return `${e.t.numero} · ${e.t.titre.split(' - ')[0]}`
    case 'ecran': return e.e.libelle
    case 'element': return e.el.libelle
    case 'piece': return e.p.libelle
    case 'annonce': return `${e.a.numAnnonce} · ${e.a.typeAnnonce}`
    case 'hors': return e.h.source
    case 'siren': return e.siren
    case 'fiche': return `${e.f.greffe} · ${e.f.libelle}`
    case 'trouve': return `${e.d.numero} · ${e.d.nom}`
  }
}

// ---------------------------------------------------------------- une ligne

interface ProprietesLigne {
  element: Element
  saisie: string
  choisie: boolean
  survoler: () => void
  ouvrir: () => void
  gestes: () => void
  /** Une societe de la recherche nationale : son detail est-il deplie, et le geste qui le bascule. */
  deplie?: boolean
  basculer?: (() => void) | undefined
}

function Ligne({ element: e, saisie, choisie, survoler, ouvrir, gestes, deplie = false, basculer }: ProprietesLigne) {
  let corps: ReactNode
  switch (e.sorte) {
    case 'action':
      // Sa lettre a droite : sur la page du dossier, elle la joue sans ouvrir la palette.
      corps = <>
        <Picto nom={e.a.ecran ? 'ecran' : 'agir'} />
        <span className="rig-palette__texte">
          <span className="rig-palette__t1"><Surligne texte={e.a.libelle} saisie={saisie} /></span>
          <span className="rig-palette__t2">{e.a.verbe} · {e.a.detail}</span>
        </span>
        {e.a.touche !== null && <Touche>{e.a.touche}</Touche>}
      </>
      break
    case 'travail':
      corps = <>
        <span className={'rig-palette__filet rig-filet-v--' + e.t.filet}></span>
        <Picto nom={e.t.nature} />
        <span className="rig-palette__texte">
          <span className="rig-palette__t1"><span className="rig-palette__num"><Surligne texte={e.t.numero} saisie={saisie} /></span>
            <Surligne texte={e.t.titre} saisie={saisie} /></span>
          <span className="rig-palette__t2"><Surligne texte={e.t.detail} saisie={saisie} /></span>
        </span>
        <span className={'rig-palette__etat' + (e.t.ton ? ' rig-palette__etat--' + e.t.ton : '')}>{e.t.etat}</span>
        {e.t.qui ? <span title={e.t.qui.signature}><Avatar initiales={e.t.qui.initiales} moi={e.t.aMoi} /></span>
                 : <span className="rig-palette__avatar rig-palette__avatar--vide"></span>}
      </>
      break
    case 'ecran':
      corps = <>
        <Picto nom="ecran" />
        <span className="rig-palette__texte">
          <span className="rig-palette__t1"><Surligne texte={e.e.libelle} saisie={saisie} /></span>
          <span className="rig-palette__t2">Ecran de RIG</span>
        </span>
      </>
      break
    case 'element':
      corps = <>
        <Picto nom={e.el.piece ? 'doc' : 'aff'} />
        <span className="rig-palette__texte">
          <span className="rig-palette__t1"><Surligne texte={e.el.libelle} saisie={saisie} /></span>
          <span className="rig-palette__t2">{e.el.lieu}</span>
        </span>
      </>
      break
    case 'piece':
      corps = <>
        <Picto nom={e.p.annonce ? 'annonce' : 'piece'} />
        <span className="rig-palette__texte">
          <span className="rig-palette__t1">{e.p.libelle}</span>
          <span className="rig-palette__extrait">« {e.p.avant}<mark>{e.p.trouve}</mark>{e.p.apres} »</span>
        </span>
        <span className="rig-palette__meta">{e.p.passages > 1 ? `${e.p.passages} passages` : e.p.pages > 0 && `${e.p.pages} p.`}</span>
      </>
      break
    case 'annonce':
      corps = <>
        <Picto nom="annonce" />
        <span className="rig-palette__texte">
          <span className="rig-palette__t1"><span className="rig-palette__num">{e.a.numAnnonce}</span><Surligne texte={e.a.texte} saisie={saisie} /></span>
          <span className="rig-palette__t2">{e.exemple && <><Exemple />{' '}</>}{e.a.typeAnnonce} · dossier {e.a.dossier}</span>
        </span>
        <span className={'rig-palette__etat' + (e.a.envoi ? ' rig-palette__etat--ok' : '')}>{e.a.envoi ? 'Envoyee' : 'A envoyer'}</span>
      </>
      break
    case 'hors':
      corps = <>
        <Picto nom="hors" />
        <span className="rig-palette__texte">
          <span className="rig-palette__t1"><Surligne texte={titreHors(e.h)} saisie={saisie} /></span>
          <span className="rig-palette__t2"><Surligne texte={detailHors(e.h)} saisie={saisie} /></span>
        </span>
        <span className="rig-palette__etat">a brancher</span>
      </>
      break
    case 'siren':
      corps = <>
        <Picto nom="siren" />
        <span className="rig-palette__texte">
          <span className="rig-palette__t1"><span className="rig-palette__num">{e.siren}</span>Ouvrir un dossier pour ce SIREN</span>
          <span className="rig-palette__t2">le SIREN {e.siren} est deja rempli</span>
        </span>
      </>
      break
    case 'fiche':
      // Le greffe en pastille, le genre de correspondance discret au bout.
      corps = <>
        <Picto nom="hors" />
        <span className="rig-palette__texte">
          <span className="rig-palette__t1"><Surligne texte={e.f.libelle} saisie={saisie} /></span>
          <span className="rig-palette__t2">{detailFiche(e.f)}</span>
          {basculer && <DeplierGroupe fiche={e.f} deplie={deplie} basculer={basculer} />}
        </span>
        <span className="rig-palette__etat">{e.f.greffe}</span>
        <span className="rig-palette__meta rig-nationale__genre">{correspondanceLisible(e.f.correspondance)}</span>
      </>
      break
    case 'trouve':
      corps = <>
        <Picto nom="aff" />
        <span className="rig-palette__texte">
          <span className="rig-palette__t1"><span className="rig-palette__num">{e.d.numero}</span><Surligne texte={e.d.nom} saisie={saisie} /></span>
          <span className="rig-palette__t2">{e.d.detail}</span>
        </span>
        <span className="rig-palette__etat">{LibelleNature[e.d.nature]}</span>
      </>
      break
  }
  return (
    <div className={'rig-palette__ligne' + (choisie ? ' rig-palette__ligne--choisie' : '')}
         data-choisi={choisie ? 'oui' : undefined} role="option" aria-selected={choisie}
         onMouseEnter={survoler} onClick={ouvrir}>
      {/* Chaque ligne a son filet (maquette Verre liquide) : le travail selon son urgence, le reste a l'accent du theme. */}
      {e.sorte !== 'travail' && <span className="rig-palette__filet rig-palette__filet--source"></span>}
      {corps}
      <button type="button" tabIndex={-1} className="rig-palette__vers" title="Gestes du resultat"
              onClick={(ev) => { ev.stopPropagation(); gestes() }}>›</button>
    </div>
  )
}

// ---------------------------------------------------------------- l'apercu

/** Rien a montrer pendant que les greffes cherchent, ou quand ils ne repondent pas : l'apercu le dit,
 *  plutot que « rien trouve, verifie l orthographe ». */
function ApercuNationale({ nationale }: { nationale: NationalePaletteVue }) {
  return <>
    <div className="rig-palette__titre">{nationale.titre}</div>
    {nationale.etat === 'indisponible'
      ? <>
          <p className="rig-palette__para">{nationale.motif}</p>
          {nationale.cause && <p className="rig-palette__para rig-palette__pale">{nationale.cause}</p>}
          <p className="rig-palette__para">Retape la recherche pour la relancer.</p>
        </>
      : <p className="rig-palette__para">Recherche en cours dans les greffes…</p>}
  </>
}

function ApercuRien() {
  return <>
    <div className="rig-palette__titre">Rien trouve</div>
    <p className="rig-palette__para">Verifie l orthographe, ou tape un numero : SIREN, n° de demande, de depot, d affaire.</p>
    <p className="rig-palette__para">Le texte des pieces se cherche a partir de trois lettres.</p>
  </>
}

/** Le delai legal en cases, une par jour : les jours passes remplies, rouges une fois le delai depasse. */
function Jauge({ jours, sur, depasse }: { jours: number, sur: number, depasse: boolean }) {
  return (
    <span className={'rig-palette__jauge' + (depasse ? ' rig-palette__jauge--depasse' : '')} aria-hidden="true">
      {Array.from({ length: sur }, (_, j) => <i key={j} className={j < jours ? 'rig-palette__plein' : undefined}></i>)}
    </span>
  )
}

/** L'apercu de la ligne choisie (maquette « Verre liquide ») : son picto et son numero, ce que c'est en grand (le nom en
 *  gras), son detail, ce qui est propre a sa sorte, puis en bas les gestes qui ont une touche, le premier en avant. */
function Apercu({ element: e, vue, plan, chercher, gestes }: {
  element: Element, vue: PaletteVue, plan: GestePlan, chercher: (texte: string) => void, gestes: Geste[],
}) {
  let tete: { picto: string, num?: string, quoi: string, pour?: string, detail?: ReactNode }
  let corps: ReactNode = null
  switch (e.sorte) {
    case 'action':
      tete = { picto: e.a.ecran ? 'ecran' : 'agir', quoi: e.a.libelle, detail: e.a.detail }
      corps = <>
        <div className="rig-palette__para">{e.a.verbe} · dossier {vue.dossierDesPieces}</div>
        {e.a.touche !== null && <div className="rig-palette__para rig-palette__pale">Sur la page du dossier, la touche <Touche>{e.a.touche}</Touche> la lance aussi.</div>}
      </>
      break
    case 'travail': {
      const t = e.t
      const [quoi = t.titre, ...nom] = t.titre.split(' - ')
      tete = { picto: t.nature, num: t.numero, quoi, ...(nom.length > 0 ? { pour: nom.join(' - ') } : {}), detail: t.detail }
      corps = <>
        <div className="rig-palette__aj">
          {t.delai && t.delaiLegal > 0 && <Jauge jours={t.jours} sur={t.delaiLegal} depasse={t.ton === 'al'} />}
          <span className={t.delai && t.ton === 'al' ? 'rig-palette__al' : ''}>{t.delai ?? t.etat}</span>
        </div>
        <div className="rig-palette__aw">
          {t.qui
            ? <><span title={t.qui.signature}><Avatar initiales={t.qui.initiales} moi={t.aMoi} /></span>{t.qui.nom}</>
            : <><span className="rig-palette__avatar rig-palette__avatar--vide"></span>Personne ne s en occupe</>}
        </div>
        {t.activite.length > 0 && <>
          <div className="rig-palette__titre rig-palette__sep">Activite</div>
          {t.activite.map((a, i) => (
            <div key={i} className="rig-palette__activite">
              <span className="rig-palette__point"></span>
              <span><b>{a.agent}</b> {a.verbe} {a.objet}</span>
              <span className="rig-palette__quand">{a.depuis}</span>
            </div>
          ))}
        </>}
      </>
      break
    }
    case 'ecran':
      tete = { picto: 'ecran', quoi: e.e.libelle, detail: 'Ecran de RIG' }
      break
    case 'element':
      tete = { picto: e.el.piece ? 'doc' : 'aff', quoi: e.el.libelle, detail: `${e.el.lieu ? `${e.el.lieu} · ` : ''}${vue.dossierDesPieces}` }
      break
    case 'piece': {
      const p = e.p
      tete = {
        picto: p.annonce ? 'annonce' : 'piece', quoi: p.libelle,
        detail: <>{p.lieu} · {vue.dossierDesPieces}<br />{p.pages > 0 && `${p.pages} ${p.pages > 1 ? 'pages' : 'page'} · `}{p.date} · {p.origine}</>,
      }
      corps = <>
        <div className="rig-palette__page" aria-label="Passage trouve dans la piece">
          <i></i><i className="rig-palette__l2"></i>
          <span>{p.avant}<mark>{p.trouve}</mark>{p.apres}</span>
          <i></i><i className="rig-palette__l2"></i><i className="rig-palette__l3"></i>
        </div>
        <div className="rig-palette__para rig-palette__centre">{p.passages > 1 ? `${p.passages} passages trouves` : '1 passage trouve'}</div>
      </>
      break
    }
    case 'annonce': {
      const a = e.a
      tete = { picto: 'annonce', num: a.numAnnonce, quoi: a.typeAnnonce, detail: <>{a.texte}<br />Dossier {a.dossier}{a.numPc ? ` · ${a.numPc}` : ''}</> }
      corps = <div className="rig-palette__para">{a.envoi ? `Envoyee le ${a.envoi.split('-').reverse().join('/')}` : `Envoi prevu le ${a.prevueEnvoi.split('-').reverse().join('/')}`}</div>
      break
    }
    case 'hors':
      tete = { picto: 'hors', quoi: titreHors(e.h), detail: detailHors(e.h) }
      corps = <div className="rig-palette__para rig-palette__pale">Pas encore branche : RIG V3 n interroge aucun fichier exterieur pour l instant.</div>
      break
    case 'siren':
      tete = { picto: 'siren', num: e.siren, quoi: 'Ouvrir un dossier pour ce SIREN', detail: `le SIREN ${e.siren} est deja rempli` }
      break
    case 'trouve':
      tete = { picto: 'aff', num: e.d.numero, quoi: e.d.nom || LibelleNature[e.d.nature], detail: e.d.detail }
      corps = <div className="rig-palette__para rig-palette__pale">
        {e.d.aOuvrir ? `${LibelleNature[e.d.nature]} de la base du greffe : Entree ouvre sa page (${e.d.aOuvrir}).`
                     : `${LibelleNature[e.d.nature]} de la base du greffe, sans dossier ni instance a ouvrir.`}
      </div>
      break
    case 'fiche': {
      const f = e.f
      tete = { picto: 'hors', quoi: f.libelle, detail: detailFiche(f) }
      corps = <>
        <div className="rig-palette__para">{f.regroupe.length > 0 ? 'Societe' : 'Fiche'} du greffe <b>{f.greffe}</b> · correspondance <b>{correspondanceLisible(f.correspondance)}</b> : {correspondanceExpliquee(f.correspondance)}</div>
        {f.regroupe.length > 0 && <>
          <div className="rig-palette__titre rig-palette__sep">Regroupe · {regroupeLisible(f)}</div>
          <DetailGroupe fiche={f} saisie="" Surligne={Surligne} plan={plan} chercher={chercher} />
        </>}
        <div className="rig-palette__para rig-palette__pale">Trouvee dans l index des greffes que ton greffe peut voir.</div>
      </>
      break
    }
  }
  return <>
    <div className="rig-palette__titre">Apercu</div>
    <div className="rig-palette__an"><Picto nom={tete.picto} />{tete.num && <span className="rig-palette__num">{tete.num}</span>}</div>
    <div className="rig-palette__aq">{tete.quoi}{tete.pour && <b>{tete.pour}</b>}</div>
    {tete.detail && <div className="rig-palette__ad">{tete.detail}</div>}
    {corps}
    {gestes.length > 0 && (
      <div className="rig-palette__ag">
        {gestes.map((g, i) => (
          <button key={g.libelle} type="button" tabIndex={-1} className={'rig-palette__geste' + (i === 0 ? ' rig-palette__geste--fort' : '')}
                  onMouseDown={(ev) => ev.preventDefault()} onClick={g.faire}>
            <span>{g.libelle}</span><Touche>{g.touche}</Touche>
          </button>
        ))}
      </div>
    )}
  </>
}

// ---------------------------------------------------------------- le verre liquide

interface Place { p: number, l: number }

const deplacement = (axe: 'x' | 'y', p: number) => axe === 'y' ? `translateY(${p}px)` : `translateX(${p}px)`

/** Pose la plaque (axe y, sous la ligne choisie) ou la pastille (axe x, sous l'onglet actif) sur sa cible ; si elle
 *  change de place, elle y COULE. Rend sa nouvelle place, null sans cible (elle s'efface). */
function poser(e: HTMLElement, cible: HTMLElement | null, avant: Place | null, axe: 'x' | 'y'): Place | null {
  if (!cible) { e.style.opacity = '0'; return null }
  const n = axe === 'y' ? { p: cible.offsetTop, l: cible.offsetHeight } : { p: cible.offsetLeft, l: cible.offsetWidth }
  e.style.opacity = '1'
  e.style.transform = deplacement(axe, n.p)
  e.style[axe === 'y' ? 'height' : 'width'] = n.l + 'px'
  if (avant && avant.p !== n.p) couler(e, avant, n, axe)
  return n
}

/** L'ecoulement de la maquette (verres.js, « Liquide ») : en 560 ms, la goutte s'etire d'abord jusqu'a couvrir
 *  l'ancienne place ET la nouvelle (a 38 %, un peu ecrasee), puis se retire sur la nouvelle. Sans Web Animations
 *  (jsdom), elle saute. */
function couler(e: HTMLElement, de: Place, a: Place, axe: 'x' | 'y') {
  if (typeof e.animate !== 'function') return
  for (const x of e.getAnimations?.() ?? []) x.cancel()
  const bas = Math.min(de.p, a.p), haut = Math.max(de.p + de.l, a.p + a.l)
  const taille = axe === 'y' ? 'height' : 'width'
  e.animate([
    { transform: deplacement(axe, de.p), [taille]: de.l + 'px', scale: '1 1' },
    { transform: deplacement(axe, bas), [taille]: haut - bas + 'px', scale: axe === 'y' ? '.965 1' : '1 .9', offset: .38 },
    { transform: deplacement(axe, a.p), [taille]: a.l + 'px', scale: '1 1' },
  ], { duration: 560, easing: 'cubic-bezier(.3,.9,.3,1)' })
}

/** Les nappes de lumiere sous le verre (maquette, verres.js NAPPES) : leur couleur (un jeton de rig-palette.css, qui la
 *  prend au theme), centre (en part de la palette), rayon (en part de son grand cote), phase de sa derive, intensite. */
const NAPPES: ReadonlyArray<readonly [string, number, number, number, number, number]> = [
  ['--pv-lumiere-1', .16, .18, .62, 0, .5], ['--pv-lumiere-2', .86, .78, .66, 2, .42],
  ['--pv-lumiere-3', .58, .06, .5, 4, .36], ['--pv-lumiere-2', .3, .95, .45, 5, .3],
]
/** La toile est dessinee petite puis etiree : la lumiere est un flou, l'agrandir ne se voit pas et coute 50 fois moins. */
const LARGEUR_LUMIERE = 160
/** 15 images par seconde : la derive est lente (une boucle en 40 s) et RIG se sert aussi en bureau a distance. */
const PAS_LUMIERE = 1000 / 15

/** La lumiere qui bouge lentement sous le verre de la palette. Rien sans toile 2D (jsdom). */
function Lumiere() {
  const toile = useRef<HTMLCanvasElement>(null)
  useEffect(() => {
    const c = toile.current
    // jsdom n'a pas de toile 2D (CanvasRenderingContext2D absent) : getContext y crierait « not implemented » a chaque test.
    const g = c && typeof CanvasRenderingContext2D !== 'undefined' ? c.getContext('2d') : null
    if (!c || !g) return
    const style = getComputedStyle(c)
    /** Un jeton du theme en r, g, b : la toile normalise toute couleur CSS en #rrggbb. */
    const rgb = (jeton: string) => {
      g.fillStyle = '#000000'
      g.fillStyle = style.getPropertyValue(jeton).trim() || '#000000'
      const h = String(g.fillStyle)
      return h.startsWith('#') ? [1, 3, 5].map((i) => parseInt(h.slice(i, i + 2), 16)).join(',') : '0,0,0'
    }
    const fond = `rgb(${rgb('--pv-surface')})`
    const nappes = NAPPES.map(([jeton, cx, cy, r, ph, a]) => ({ c: rgb(jeton), cx, cy, r, ph, a }))
    let image = 0, avant = -PAS_LUMIERE
    const dessiner = (maintenant: number) => {
      image = requestAnimationFrame(dessiner)
      if (maintenant - avant < PAS_LUMIERE) return
      avant = maintenant
      const W = LARGEUR_LUMIERE, H = Math.max(1, Math.round(W * c.clientHeight / Math.max(1, c.clientWidth)))
      if (c.width !== W || c.height !== H) { c.width = W; c.height = H }
      const t = maintenant / 1000
      g.globalCompositeOperation = 'source-over'
      g.fillStyle = fond
      g.fillRect(0, 0, W, H)
      for (const n of nappes) {
        const x = W * (n.cx + .1 * Math.sin(t * .17 + n.ph)), y = H * (n.cy + .12 * Math.cos(t * .13 + n.ph)), R = Math.max(W, H) * n.r
        const d = g.createRadialGradient(x, y, 0, x, y, R)
        d.addColorStop(0, `rgba(${n.c},${n.a})`)
        d.addColorStop(1, `rgba(${n.c},0)`)
        g.fillStyle = d
        g.fillRect(0, 0, W, H)
      }
    }
    image = requestAnimationFrame(dessiner)
    return () => cancelAnimationFrame(image)
  }, [])
  return <canvas ref={toile} className="rig-palette__lumiere" aria-hidden="true" />
}
