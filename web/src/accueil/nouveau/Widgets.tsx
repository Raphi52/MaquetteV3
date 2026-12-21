// LA GRILLE DE WIDGETS du nouvel accueil (/draft conv-2689, 17/12/2026, version « Les voisins s'écartent »), au milieu de
// la page.
//
//   tirer un widget        le deplace ; les voisins s'ecartent pendant le geste, un cadre montre ou il se posera
//   tirer un bord, un coin l'agrandit ou le reduit, entre 2 × 2 cases et toute la grille
//   la croix               le retire ; « Ajouter un widget » le remet
//   Alt + fleches          le deplace au clavier, Alt + Maj + fleches change sa taille (sur son titre)
//   un clic sur son titre  ouvre son ecran, quand il en a un
//
// Le mouvement fait ressort (/draft conv-2894, « Gravure et ressort ») : le widget tenu se souleve et penche, les voisins
// et le widget lache depassent un peu leur place puis s'y posent. outils/gestes-ressort.json le mesure image par image a la
// vraie souris.
//
// Chaque widget loge son dessin dans une bosse de son coin (/draft conv-3056, « Cadran » ; bosse.ts). Le tour du rond compte
// ses dossiers par etat : viser une couleur, ou son nombre dessous, efface les autres lignes ; un clic la garde ; un clic sur
// le dessin passe a la suivante, puis les remontre toutes.
//
// Le rangement est calcule ici (grille.ts), le C# ne fait que le retenir (geste « grille », Pont/WidgetsAccueil.cs).

import { Component, memo, useCallback, useEffect, useLayoutEffect, useMemo, useRef, useState, type CSSProperties, type KeyboardEvent, type PointerEvent as EvenementPointeur, type ReactNode, type RefObject, type SyntheticEvent } from 'react'
import { createPortal } from 'react-dom'
import { IconeMenu } from '../IconeMenu'
import type { GesteAccueil, NouvelAccueilVue } from '../types'
import { ajouter, calee, caser, COLONNES, combler, DEPARTS, estValide, glisser, LIGNES, METIERS, retirer, tirer, type Metier, type Place, type Poignee } from './grille'
import { arcs, AUTOUR, contour, planDe, tailleDessin } from './bosse'
import { permis, WIDGETS, type Part } from './contenus'
import { DESSINS } from './dessins'
import type { Action } from './operations'

// ---------------- La grille de l'agent ----------------

interface Grille { metier: Metier, places: Place[] }

/** Celle que le C# a retenue ; vide ou abimee, la grille de depart du metier. Un widget que l'agent n'a pas le droit de voir laisse sa place. */
function grilleDe(vue: NouvelAccueilVue): Grille {
  const { widgets } = vue, metier = (widgets.metier in DEPARTS ? widgets.metier : 'tribunal') as Metier, possibles = new Set(permis(vue))
  const source = widgets.grille.length && estValide(widgets.grille) ? widgets.grille : DEPARTS[metier], gardes = source.filter((p) => possibles.has(p.id))
  return { metier, places: gardes.length < source.length ? combler(gardes) : [...gardes] }
}

const memes = (a: Grille, b: Grille) => a.metier === b.metier && JSON.stringify(a.places) === JSON.stringify(b.places)

export interface GestesGrille {
  grille: Grille
  /** Les widgets qu'on peut encore poser. */
  absents: string[]
  poser: (places: Place[]) => void
  /** Repart de la grille de depart d'un metier. */
  repartir: (metier: Metier) => void
  annuler: (() => void) | null
}

export function useGrille(vue: NouvelAccueilVue, geste: GesteAccueil): GestesGrille {
  const recue = useMemo(() => grilleDe(vue), [vue])
  // Le rangement se voit tout de suite : il tient jusqu'a ce que la vue du C# le porte.
  const [locale, garder] = useState<Grille | null>(null)
  useEffect(() => { if (locale && memes(locale, recue)) garder(null) }, [locale, recue])
  const grille = locale ?? recue, [avant, empiler] = useState<Grille[]>([])

  const envoyer = (g: Grille) => { garder(g); geste('grille', { metier: g.metier, places: memes(g, { metier: g.metier, places: DEPARTS[g.metier] }) ? [] : g.places }) }
  const changer = (g: Grille) => { if (!memes(g, grille)) { empiler([...avant.slice(-9), grille]); envoyer(g) } }
  return {
    grille,
    absents: permis(vue).filter((id) => !grille.places.some((p) => p.id === id)),
    poser: (places) => changer({ ...grille, places }),
    repartir: (metier) => changer(grilleDe({ ...vue, widgets: { ...vue.widgets, metier, grille: [] } })),
    annuler: avant.length ? () => { empiler(avant.slice(0, -1)); envoyer(avant.at(-1)!) } : null,
  }
}

// ---------------- Les boutons au-dessus ----------------

/** Un bouton et sa liste ; un clic ailleurs ou Echap la referme. */
export function Menu({ libelle, classe = 'na-menu__bouton', titre, children }: { libelle: ReactNode, classe?: string, titre?: string, children: (fermer: () => void) => ReactNode }) {
  const [ouvert, ouvrir] = useState(false)
  return (
    <span className="na-menu" onBlur={(e) => { if (!e.currentTarget.contains(e.relatedTarget)) ouvrir(false) }}
          onKeyDown={(e) => { if (e.key === 'Escape' && ouvert) { e.stopPropagation(); ouvrir(false) } }}>
      <button type="button" className={classe} title={titre} aria-expanded={ouvert} onClick={() => ouvrir(!ouvert)}>{libelle}</button>
      {ouvert && <span className="na-menu__liste" onMouseDown={(e) => e.preventDefault()}>{children(() => ouvrir(false))}</span>}
    </span>
  )
}

export function BoutonsGrille({ grille: { grille, absents, poser, repartir, annuler } }: { grille: GestesGrille }) {
  const plein = absents.length > 0 && ajouter(grille.places, absents[0]!) === null
  return (
    <span className="na-menus">
      {annuler && <button type="button" className="na-menu__bouton" title="Revenir au rangement d'avant" onClick={annuler}><IconeMenu dessin="retour" classe="na-icone" />Annuler</button>}
      <Menu libelle={<>Grille de départ : <b>{METIERS[grille.metier]}</b></>}>
        {(fermer) => (Object.keys(METIERS) as Metier[]).map((m) => <button key={m} type="button" onClick={() => { repartir(m); fermer() }}>{METIERS[m]}{m === grille.metier && <i>remettre à zéro</i>}</button>)}
      </Menu>
      <Menu libelle={<>Ajouter un widget{absents.length > 0 && <em>{absents.length}</em>}</>}>
        {(fermer) => absents.length === 0 ? <p>Tous les widgets sont déjà posés.</p> : plein ? <p>La grille est pleine : retire un widget d'abord.</p>
          : absents.map((id) => <button key={id} type="button" onClick={() => { poser(ajouter(grille.places, id) ?? grille.places); fermer() }}><IconeMenu dessin={WIDGETS[id]!.icone} classe="na-icone" />{WIDGETS[id]!.nom}</button>)}
      </Menu>
    </span>
  )
}

// ---------------- L'heure et le pense-bete ----------------

/** L'heure, relue chaque demi-minute : la bande des audiences avance, le rappel sonne a l'heure. */
export function useMaintenant(): Date {
  const [maintenant, lire] = useState(() => new Date())
  useEffect(() => { const m = window.setInterval(() => lire(new Date()), 30_000); return () => window.clearInterval(m) }, [])
  return maintenant
}

const deuxChiffres = (n: number) => String(n).padStart(2, '0')
const enClair = (rappel: string) => { const [h = '', m = ''] = rappel.slice(11).split(':'); return `${Number(h)} h${m === '00' ? '' : ` ${m}`}` }
/** « 16:00 » : aujourd'hui, ou demain si l'heure est passee. */
function prochaine(heure: string, maintenant: Date): string {
  const [h = 0, m = 0] = heure.split(':').map(Number), d = new Date(maintenant)
  d.setHours(h, m, 0, 0)
  if (d <= maintenant) d.setDate(d.getDate() + 1)
  return `${d.getFullYear()}-${deuxChiffres(d.getMonth() + 1)}-${deuxChiffres(d.getDate())}T${deuxChiffres(d.getHours())}:${deuxChiffres(d.getMinutes())}`
}

interface Note { texte: string, rappel: string }
/** Le pense-bete : la frappe reste ici, elle part au C# quand on s'arrete d'ecrire. */
export function useNote(vue: NouvelAccueilVue, geste: GesteAccueil) {
  const { note: texte, rappel } = vue.widgets, [locale, garder] = useState<Note | null>(null), attente = useRef(0), derniere = useRef<Note | null>(null)
  useEffect(() => { if (locale && locale.texte === texte && locale.rappel === rappel) garder(null) }, [locale, texte, rappel])
  const envoyeur = useRef(geste)
  useEffect(() => { envoyeur.current = geste }, [geste])
  const partir = useCallback(() => {
    window.clearTimeout(attente.current)
    if (derniere.current) envoyeur.current('note', derniere.current)
    derniere.current = null
  }, [])
  useEffect(() => partir, [partir])
  const note = locale ?? { texte, rappel }
  const noter = (n: Partial<Note>, delai = 0) => {
    const suivante = { ...note, ...n }
    garder(suivante)
    derniere.current = suivante
    window.clearTimeout(attente.current)
    if (delai) attente.current = window.setTimeout(partir, delai); else partir()
  }
  return { note, noter, partir }
}

type GestesNote = ReturnType<typeof useNote>

function Rappel({ note: { note, noter }, maintenant }: { note: GestesNote, maintenant: Date }) {
  const dans = () => `${deuxChiffres((maintenant.getHours() + 1) % 24)}:00`
  if (!note.rappel) return <button type="button" className="na-w__rappel" title="Être prévenu à une heure" onClick={() => noter({ rappel: prochaine(dans(), maintenant) })}>Rappel</button>
  return (
    <span className="na-w__rappel na-w__rappel--mis">
      <label>à <input type="time" aria-label="Heure du rappel" value={note.rappel.slice(11)} onChange={(e) => noter({ rappel: e.target.value ? prochaine(e.target.value, maintenant) : '' })} /></label>
      <button type="button" title="Enlever le rappel" aria-label="Enlever le rappel" onClick={() => noter({ rappel: '' })}>✕</button>
    </span>
  )
}

/** L'heure du rappel est passee : le pense-bete s'affiche par-dessus l'ecran ouvert, jusqu'a ce qu'on reponde. */
export function Sonnerie({ note: { note, noter }, maintenant, style }: { note: GestesNote, maintenant: Date, style: CSSProperties }) {
  if (!note.rappel || new Date(note.rappel) > maintenant) return null
  const plusTard = new Date(maintenant.getTime() + 10 * 60_000)
  return createPortal(
    <div className="na-sonnerie" role="alertdialog" aria-label="Rappel du pense-bête" style={style}>
      <p><b>Pense-bête, {enClair(note.rappel)}</b>{note.texte.trim() || 'Rien de noté.'}</p>
      <button type="button" onClick={() => noter({ rappel: prochaine(`${deuxChiffres(plusTard.getHours())}:${deuxChiffres(plusTard.getMinutes())}`, maintenant) })}>Dans 10 min</button>
      <button type="button" onClick={() => noter({ rappel: '' })}>C'est vu</button>
    </div>, document.body)
}

// ---------------- Un widget ----------------

const POIGNEES: Poignee[] = ['n', 's', 'e', 'o', 'ne', 'no', 'so', 'se']
const place = (p: Place) => ({ '--na-px': p.x, '--na-py': p.y, '--na-pl': p.l, '--na-ph': p.h }) as CSSProperties

/**
 * L'ombre, la matiere et le trait d'une carte partagent un seul trace, refait a chaque taille que le navigateur lui donne :
 * il suit donc la carte image par image pendant le ressort, qui reste celui de la feuille (.na-w, transition). La lueur donne
 * la bosse, son centre et son rayon : elle gonfle un peu quand on vise le dessin ou le titre. Le rond, lui, change d'element
 * quand ses comptes arrivent (un bouton des qu'il trie) : le suivre laissait la bosse sur l'ancien (vu dans l'application).
 */
function useContour(carte: RefObject<HTMLElement | null>, u: number) {
  useLayoutEffect(() => {
    const e = carte.current, lueur = e?.querySelector<HTMLElement>('.na-w__lueur')
    if (!e || !lueur || typeof ResizeObserver === 'undefined') return
    const ombre = e.querySelector<SVGElement>('.na-w__ombre')!, traces = e.querySelectorAll('.na-w__ombre path, .na-w__decoupe path, .na-w__trait path')
    const tailles = new Map<Element, ResizeObserverSize>(), marge = 10 * u
    const observer = new ResizeObserver((mesures) => {
      for (const { target, borderBoxSize: [b] } of mesures) if (b) tailles.set(target, b)
      const { inlineSize: l, blockSize: h } = tailles.get(e)!, d = contour(l, h, parseFloat(getComputedStyle(lueur).left) - AUTOUR * u, tailles.get(lueur)!.inlineSize / 2, u)
      for (const t of traces) t.setAttribute('d', d)
      // L'ombre ne passe pas sous la carte : elle salirait le verre.
      ombre.style.clipPath = `path(evenodd, "M${-marge} ${-marge}H${l + 2 * marge}V${h + 2 * marge}H${-marge}Z${d}")`
    })
    observer.observe(e)
    observer.observe(lueur)
    return () => observer.disconnect()
  }, [carte, u])
}

const cleVisee = (e: SyntheticEvent) => (e.target as Element).closest<HTMLElement>('[data-cle]')?.dataset.cle ?? null

/** Viser une part : la souris la montre, un clic la garde. Une part disparue (plus rien en retard) ne filtre plus rien. */
function useVisee(parts: readonly Part[], corps: RefObject<HTMLDivElement | null>) {
  const [survolee, survoler] = useState<string | null>(null), [gardee, garder] = useState<string | null>(null)
  const visee = parts.find((p) => p.cle === survolee) ?? parts.find((p) => p.cle === gardee) ?? null, cle = visee?.cle ?? null
  // La liste descend au premier dossier vise, puis revient ou on la lisait.
  const lue = useRef<number | null>(null)
  useEffect(() => {
    const liste = corps.current?.querySelector<HTMLElement>('.na-w__liste'), debut = liste?.firstElementChild as HTMLElement | null | undefined
    const premier = cle === null ? null : liste?.querySelector<HTMLElement>(`[data-etat="${cle}"]`)
    if (!liste || !debut || (cle === null && lue.current === null)) return
    lue.current ??= liste.scrollTop
    if (premier || cle === null) liste.scrollTo?.({ top: premier ? premier.offsetTop - debut.offsetTop : lue.current, behavior: 'smooth' })
    if (cle === null) lue.current = null
  }, [cle, corps])
  return {
    visee, gardee,
    survol: { onPointerOver: (e: EvenementPointeur) => survoler(cleVisee(e)), onPointerLeave: () => survoler(null) },
    /** Une couleur se garde ou se lache ; ailleurs, le clic passe a la suivante, puis a toutes. */
    choisir: (e: SyntheticEvent) => {
      const c = cleVisee(e), tour = [null, ...parts.map((p) => p.cle)]
      garder(c === null ? tour[(tour.indexOf(gardee) + 1) % tour.length]! : c === gardee ? null : c)
    },
  }
}

const EPAISSEUR = .42

/** Le tour du rond. */
function Cadran({ parts, rayon, visee }: { parts: readonly Part[], rayon: number, visee: Part | null }) {
  const bord = rayon - .12, r = bord - EPAISSEUR, traces = arcs(parts.map((p) => p.nombre), r)
  return (
    <svg className={'na-w__cadran' + (parts.length ? '' : ' na-w__cadran--vide')} viewBox={`${-bord} ${-bord} ${2 * bord} ${2 * bord}`} aria-hidden="true">
      <circle r={r} />
      {parts.map((p, i) => <path key={p.cle} data-cle={p.cle} d={traces[i]} className={visee === p ? 'na-w__visee' : visee ? 'na-w__pale' : ''} style={{ stroke: p.teinte }} />)}
    </svg>
  )
}

interface ProprietesCadre {
  ou: Place
  /** La carte, en unites de la page, et l'unite en pixels. */
  large: number
  haut: number
  u: number
  /** La taille des textes (1 : normale). Le cadre et le cadran n'en dependent pas : l'interieur en montre plus, ou moins. */
  lettre: number
  vue: NouvelAccueilVue
  heure: number
  /** Ce qu'on lui fait : on le deplace, on tire son bord, on vient de le lacher (il rebondit sur sa case), ou rien. */
  prise?: 'deplace' | 'tire' | 'pose'
  agir: (a: Action) => void
  oter: (id: string) => void
  auClavier: (e: KeyboardEvent, id: string) => void
  children?: ReactNode
  enTete?: ReactNode
}

/** Le cadre et son contenu. L'accueil se releve chaque seconde : un widget dont rien n'a change ne se redessine pas. */
const Cadre = memo(function Cadre({ ou, large, haut, u, lettre, vue, heure, prise, agir, oter, auClavier, children, enTete }: ProprietesCadre) {
  const { id } = ou, w = WIDGETS[id]!, { dessin, ratio } = DESSINS[id]!, plan = planDe(large, haut, lettre), [dl, dh] = tailleDessin(ratio, plan.rayon)
  const carte = useRef<HTMLElement>(null), corps = useRef<HTMLDivElement>(null)
  useContour(carte, u)
  const parts = w.parts?.(vue, heure) ?? [], { visee, gardee, survol, choisir } = useVisee(parts, corps)
  const mini = large / lettre < 14.6, nombre = mini ? null : w.nombre?.(vue) ?? null, ligne = (large - plan.titre - 1.05) / lettre
  // « exemple » s'efface quand il ne resterait plus assez de ligne pour le titre.
  const exemple = !mini && w.exemple?.(vue) && w.court.length * .5 + (nombre === null ? 0 : 2.2) + 4.1 <= ligne
  // Une estimation suffit : le titre se coupe proprement s'il deborde quand meme.
  const nom = w.nom.length * .59 > ligne - (nombre === null ? 0 : 2.8) - (exemple ? 4.2 : 0) - (enTete ? 7 : 0) ? w.court : w.nom
  // Sous le rond, les comptes ; s'ils ne tiennent pas tous, les plus pressants.
  const comptes = w.comptes === false ? [] : parts.slice(0, plan.comptes.place), detail = parts.map((p) => `${p.nombre} ${p.nom}`).join(', ')
  const rond = <><Cadran parts={parts} rayon={plan.rayon} visee={visee} />{dessin}</>
  return (
    <section ref={carte} className={'na-w' + (plan.empile ? ' na-w--empile' : '') + (prise ? ` na-w--${prise}` : '')} data-widget={id} data-vise={visee?.cle} aria-label={w.nom}
             style={{ ...place(ou), '--na-rayon': plan.rayon, '--na-titre': plan.titre, '--na-gauche': plan.gauche, '--na-haut': plan.haut, '--na-dl': dl, '--na-dh': dh } as CSSProperties}>
      <svg className="na-w__ombre" aria-hidden="true"><path /></svg>
      <svg className="na-w__decoupe" width="0" height="0" aria-hidden="true"><mask id={`bosse-${id}`} maskUnits="userSpaceOnUse" x="0" y="0" width="9999" height="9999"><path /></mask></svg>
      <div className="na-w__fond" style={{ mask: `url(#bosse-${id})` }}><i className="na-w__lueur" /></div>
      <svg className="na-w__trait" aria-hidden="true"><path /></svg>
      {parts.length > 1
        ? <button type="button" className="na-w__rond" title={`${detail}. Clique une couleur pour ne garder qu'elle.`} aria-label={`${w.nom} : ${detail}. Ne garder qu'un état`} aria-pressed={gardee !== null && visee?.cle === gardee} {...survol} onClick={choisir}>{rond}</button>
        : <span className="na-w__rond" title={detail}>{rond}</span>}
      <header>
        <button type="button" className={'na-w__titre' + (w.ouvrir ? ' na-w__titre--ouvre' : '')} title={`${w.ouvrir ? `Ouvrir : ${w.nom}` : w.nom}. Glisse-le pour le déplacer (Alt + flèches au clavier).`}
                onClick={() => w.ouvrir && agir(w.ouvrir(vue))} onKeyDown={(e) => auClavier(e, id)}>
          <strong>{nom}</strong>
        </button>
        {/* Etroite, la carte n'a pas la place du total et du compte vise a cote du titre. */}
        {nombre !== null && !(visee && plan.empile) && <em>{nombre}</em>}
        {exemple && <small title="Des données d'exemple, pas celles du greffe">exemple</small>}
        {visee && !mini && <span className="na-w__choix" style={{ color: visee.texte }}>{visee.nombre} {visee.nom}</span>}
        {!mini && enTete}
      </header>
      {comptes.length > 0 && (
        <div className={'na-w__comptes' + (plan.comptes.grands(comptes.length) && comptes.every((p) => p.nombre < 1000) ? ' na-w__comptes--grands' : '')} style={{ '--na-comptes': plan.comptes.haut } as CSSProperties} {...survol}>
          {comptes.map((p) => {
            const dedans = <><b style={{ color: p.texte }}>{p.nombre}</b>{p.nom}</>, classe = visee && visee !== p ? 'na-w__pale' : ''
            return parts.length > 1 ? <button key={p.cle} type="button" data-cle={p.cle} className={classe} aria-pressed={gardee === p.cle} onClick={choisir}>{dedans}</button> : <span key={p.cle}>{dedans}</span>
          })}
        </div>
      )}
      <div ref={corps} className="na-w__corps">{children ?? <w.Corps vue={vue} large={plan.large} haut={plan.hauteur} heure={heure} agir={agir} />}</div>
      <button type="button" className="na-w__oter" title="Retirer ce widget" aria-label={`Retirer : ${w.nom}`} onClick={() => oter(id)}>✕</button>
      {POIGNEES.map((c) => <i key={c} className={`na-w__poignee na-w__poignee--${c}`} data-poignee={c} aria-hidden="true" />)}
    </section>
  )
})

/** Ce qu'un widget lit dans la vue : le reste peut changer sans le redessiner. */
const LUS: Readonly<Record<string, (v: NouvelAccueilVue) => unknown>> = {
  taches: (v) => [v.widgets.lectures.taches, v.widgets.cochees], actualites: (v) => v.actualites, performance: (v) => v.mesures, favoris: (v) => v.favoris, equipe: (v) => v.equipe, note: () => 0,
  delais: (v) => v.widgets.lectures.delais, audiences: (v) => v.widgets.lectures.audiences, ordonnances: (v) => v.widgets.lectures.ordonnances, collegues: (v) => v.widgets.lectures.collegues, arrivees: (v) => v.widgets.lectures.arrivees,
}
/** La derniere vue ou le contenu du widget a change : la meme reference tant que rien ne bouge pour lui. */
function useVuesStables(vue: NouvelAccueilVue) {
  const gardees = useRef(new Map<string, { cle: string, vue: NouvelAccueilVue }>())
  return (id: string) => {
    const cle = JSON.stringify(LUS[id]?.(vue) ?? 0), avant = gardees.current.get(id)
    if (avant?.cle === cle) return avant.vue
    gardees.current.set(id, { cle, vue })
    return vue
  }
}

// ---------------- La grille ----------------

/** Avant ces pixels, un appui est un clic. */
const SEUIL = 5
/** Le temps que le widget lache rebondisse sur sa case (.na-w--pose), en millisecondes. */
const REBOND = 600
interface Prise { id: string, poignee: Poignee | null, /** Au pixel, sous la souris. */ flottante: Place, /** Ou chacun ira. */ places: Place[] }

/** La taille de la grille, en unites de la page, et l'unite en pixels ; celles de la maquette tant que rien n'est mesure (jsdom). */
function useTaille(zone: React.RefObject<HTMLDivElement | null>) {
  const [taille, mesurer] = useState({ large: 67.2, haut: 28, u: 16 })
  useEffect(() => {
    const e = zone.current
    if (!e || typeof ResizeObserver === 'undefined') return
    const observer = new ResizeObserver(() => {
      // La marge entre deux widgets vaut une unite : c'est elle qui donne l'unite en pixels.
      const u = parseFloat(getComputedStyle(e).columnGap) || 0
      if (u > 0 && e.clientWidth > 0) mesurer({ large: Math.round(e.clientWidth / u * 10) / 10, haut: Math.round(e.clientHeight / u * 10) / 10, u })
    })
    observer.observe(e)
    return () => observer.disconnect()
  }, [zone])
  return taille
}

const FLECHES: Readonly<Record<string, [number, number]>> = { ArrowLeft: [-1, 0], ArrowRight: [1, 0], ArrowUp: [0, -1], ArrowDown: [0, 1] }

/** Ce que le mouvement d'un widget porte, tel qu'il est a l'ecran. */
const releverUn = (e: HTMLElement): Keyframe => { const s = getComputedStyle(e); return { left: s.left, top: s.top, width: s.width, height: s.height, transform: s.transform } }
type Releve = Map<string, Keyframe>

/**
 * Les widgets suivent l'ordre de lecture (celui de la touche Tab). Quand un rangement change cet ordre, React deplace un
 * widget dans la page : le navigateur le detache un instant, il perd son mouvement en cours (il sautait a sa place) et
 * rejoue son arrivee (il clignotait). Mesure le 19/12/2026 (conv-2894) : au lacher, l'arrivee repartait et la position
 * sautait de 630 a 608 px sans transition. Rangement releve chaque widget juste avant (getSnapshotBeforeUpdate,
 * que seule une classe offre) et rejoue, pour ceux qui ont ete detaches, le ressort depuis la ou ils etaient.
 */
class Rangement extends Component<{ ordre: string, zone: RefObject<HTMLDivElement | null>, pose: string | null, children: ReactNode }> {
  override getSnapshotBeforeUpdate(avant: Readonly<{ ordre: string }>): Releve | null {
    const z = this.props.zone.current
    return avant.ordre === this.props.ordre || !z ? null : new Map([...z.querySelectorAll<HTMLElement>('[data-widget]')].map((e) => [e.dataset.widget!, releverUn(e)]))
  }

  override componentDidUpdate(_: unknown, __: unknown, releve: Releve | null) {
    for (const e of releve ? this.props.zone.current?.querySelectorAll<HTMLElement>('[data-widget]') ?? [] : []) {
      // Detache, il rejoue son arrivee (ses seules animations CSS, .na-w) ; reste en place, son mouvement continue tout seul.
      const de = releve!.get(e.dataset.widget!), arrivee = e.getAnimations?.({ subtree: true }).filter((a) => 'animationName' in a) ?? []
      if (!de || !arrivee.length) continue
      for (const a of arrivee) a.finish()
      const lache = e.dataset.widget === this.props.pose
      e.animate([de, releverUn(e)], { duration: lache ? 460 : 420, easing: lache ? 'cubic-bezier(.3, 1.9, .5, 1)' : 'cubic-bezier(.34, 1.32, .64, 1)' })
    }
  }

  override render() { return this.props.children }
}

export function Widgets({ vue, grille: { grille, poser }, note, maintenant, lettre, agir }: { vue: NouvelAccueilVue, grille: GestesGrille, note: GestesNote, maintenant: Date, lettre: number, agir: (a: Action) => void }) {
  const zone = useRef<HTMLDivElement>(null), taille = useTaille(zone), vueDe = useVuesStables(vue)
  const [prise, prendre] = useState<Prise | null>(null), arreter = useRef<() => void>(() => undefined)
  // Celui qu'on vient de lacher : il reste devant ses voisins le temps de rebondir.
  const [pose, poserLache] = useState<string | null>(null), rebond = useRef(0)
  useEffect(() => () => { arreter.current(); window.clearTimeout(rebond.current) }, [])
  const { places } = grille, courant = useRef({ places, poser })
  useEffect(() => { courant.current = { places, poser } })

  const oter = useCallback((id: string) => courant.current.poser(retirer(courant.current.places, id)), [])
  const auClavier = useCallback((e: KeyboardEvent, id: string) => {
    const pas = FLECHES[e.key], { places: l, poser: f } = courant.current, p = l.find((q) => q.id === id)
    if (!pas || !e.altKey || !p) return
    e.preventDefault()
    const n = e.shiftKey ? tirer(p, 'se', ...pas) : glisser(p, ...pas), g = JSON.stringify(n) === JSON.stringify(p) ? null : caser(l, n, !e.shiftKey)
    if (g) f(g)
  }, [])

  const appuyer = (e: EvenementPointeur<HTMLDivElement>) => {
    const cible = e.target as Element, id = cible.closest<HTMLElement>('[data-widget]')?.dataset.widget, z = zone.current, depart = places.find((p) => p.id === id)
    if (e.button !== 0 || !z || !depart || cible.closest('textarea, input, .na-w__oter, .na-w__rappel')) return
    const poignee = (cible.closest<HTMLElement>('[data-poignee]')?.dataset.poignee ?? null) as Poignee | null
    if (poignee) e.preventDefault()
    const marge = parseFloat(getComputedStyle(z).columnGap) || 0, pasX = (z.clientWidth + marge) / COLONNES, pasY = (z.clientHeight + marge) / LIGNES, { clientX, clientY } = e
    let parti = false, visee = '', rangees = places
    const suivre = (v: PointerEvent) => {
      const dx = v.clientX - clientX, dy = v.clientY - clientY
      if (!parti && Math.hypot(dx, dy) < SEUIL) return
      parti = true
      const flottante = poignee ? tirer(depart, poignee, dx / pasX, dy / pasY) : glisser(depart, dx / pasX, dy / pasY), n = calee(flottante, places, !poignee), cle = JSON.stringify(n)
      if (cle !== visee) { visee = cle; rangees = caser(places, n, !poignee) ?? rangees }
      prendre({ id: depart.id, poignee, flottante, places: rangees })
    }
    const finir = () => {
      for (const [nom, f] of ecoutes) window.removeEventListener(nom, f, true)
      arreter.current = () => undefined
      prendre(null)
    }
    const lacher = () => {
      finir()
      if (!parti) return
      // Le clic qui suit un glisser n'ouvre rien.
      const avaler = (c: Event) => { c.stopPropagation(); c.preventDefault() }
      window.addEventListener('click', avaler, { capture: true, once: true })
      window.setTimeout(() => window.removeEventListener('click', avaler, true), 0)
      poserLache(depart.id)
      window.clearTimeout(rebond.current)
      rebond.current = window.setTimeout(() => poserLache(null), REBOND)
      courant.current.poser(rangees)
    }
    const abandonner = (t: Event) => { if ((t as globalThis.KeyboardEvent).key === 'Escape') { t.stopPropagation(); finir() } }
    const ecoutes: [string, (e: Event) => void][] = [['pointermove', suivre as (e: Event) => void], ['pointerup', lacher], ['pointercancel', finir], ['keydown', abandonner]]
    for (const [nom, f] of ecoutes) window.addEventListener(nom, f, true)
    arreter.current = finir
  }

  const vues = prise?.places ?? places, visee = prise && vues.find((p) => p.id === prise.id), caseL = (taille.large + 1) / COLONNES, caseH = (taille.haut + 1) / LIGNES
  const heure = maintenant.getHours() + maintenant.getMinutes() / 60
  // L'ordre de lecture, du haut a gauche au bas a droite : celui de la touche Tab.
  const lecture = [...places].sort((a, b) => a.y - b.y || a.x - b.x)
  const arrondi = (n: number) => Math.round(n * 10) / 10
  return (
    <div ref={zone} className={'na-grille' + (prise ? ' na-grille--prise' : '') + (prise || pose ? ' na-grille--bouge' : '')} onPointerDown={appuyer}>
      {visee && <s className="na-grille__place" style={place(visee)} aria-hidden="true" />}
      <Rangement ordre={lecture.map((p) => p.id).join()} zone={zone} pose={pose}>
      {lecture.map(({ id }) => {
        const tenu = prise?.id === id, ou = tenu ? prise.flottante : vues.find((p) => p.id === id)!
        return (
          <Cadre key={id} ou={ou} large={arrondi(ou.l * caseL - 1)} haut={arrondi(ou.h * caseH - 1)} u={taille.u} lettre={lettre} vue={vueDe(id)} heure={heure}
                 agir={agir} oter={oter} auClavier={auClavier} {...(tenu ? { prise: prise.poignee ? 'tire' as const : 'deplace' as const } : pose === id ? { prise: 'pose' as const } : {})}
                 {...(id === 'note' ? {
                   enTete: <Rappel note={note} maintenant={maintenant} />,
                   children: <textarea aria-label="Pense-bête" placeholder="Écris ici ce que tu ne veux pas oublier." maxLength={2000} value={note.note.texte} onChange={(e) => note.noter({ texte: e.target.value }, 700)} onBlur={note.partir} />,
                 } : {})} />
        )
      })}
      </Rangement>
      {!places.length && <p className="na-vide">Ta grille est vide : « Ajouter un widget » la remplit.</p>}
    </div>
  )
}
