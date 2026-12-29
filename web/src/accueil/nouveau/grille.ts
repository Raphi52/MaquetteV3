// LE MOTEUR DE LA GRILLE DE WIDGETS (/draft conv-2689, 17/12/2026, version « Les voisins s'écartent »). Douze colonnes,
// six lignes, aucune barre de défilement : le widget qu'on tient a la place demandée, les autres gardent la leur,
// s'écartent ou rétrécissent, puis remplissent les vides. Fonctions pures : Widgets.tsx tient la souris et le rendu.
//
// grille.test.ts joue TOUS les gestes possibles de chaque grille de départ : jamais deux widgets l'un sur l'autre, jamais
// un widget hors du cadre, perdu ou plus petit que 2 × 2.

/** Une place en cases : (0, 0) en haut à gauche, `l` colonnes sur `h` lignes. */
export interface Place { id: string, x: number, y: number, l: number, h: number }
export type Metier = 'formalites' | 'tribunal' | 'comptabilite' | 'responsable'
/** Le bord ou le coin qu'on tire : « n », « se »... */
export type Poignee = 'n' | 's' | 'e' | 'o' | 'ne' | 'no' | 'se' | 'so'

export const COLONNES = 12, LIGNES = 6, MINI = 2

export const METIERS: Readonly<Record<Metier, string>> = { formalites: 'Formalités', tribunal: 'Tribunal', comptabilite: 'Comptabilité', responsable: 'Responsable' }
const depart = (...l: [string, number, number, number, number][]): Place[] => l.map(([id, x, y, l, h]) => ({ id, x, y, l, h }))
/** La grille qu'on trouve en arrivant, selon son métier. Un widget absent reste dans « Ajouter un widget ». */
export const DEPARTS: Readonly<Record<Metier, Place[]>> = {
  tribunal: depart(['audiences', 0, 0, 4, 4], ['ordonnances', 4, 0, 4, 4], ['delais', 8, 0, 4, 2], ['taches', 8, 2, 4, 2], ['collegues', 0, 4, 4, 2], ['arrivees', 4, 4, 2, 2], ['actualites', 6, 4, 2, 2], ['note', 8, 4, 4, 2]),
  formalites: depart(['delais', 0, 0, 4, 4], ['arrivees', 4, 0, 4, 3], ['taches', 8, 0, 4, 4], ['collegues', 4, 3, 4, 3], ['actualites', 0, 4, 4, 2], ['note', 8, 4, 4, 2]),
  comptabilite: depart(['taches', 0, 0, 4, 6], ['delais', 4, 0, 4, 4], ['collegues', 8, 0, 4, 3], ['actualites', 4, 4, 4, 2], ['note', 8, 3, 4, 3]),
  responsable: depart(['delais', 0, 0, 4, 4], ['ordonnances', 4, 0, 4, 2], ['collegues', 8, 0, 4, 3], ['arrivees', 4, 2, 4, 2], ['actualites', 0, 4, 4, 2], ['audiences', 4, 4, 4, 2], ['taches', 8, 3, 4, 3]),
}

const borner = (min: number, v: number, max: number) => Math.min(max, Math.max(min, v))
const aire = (p: Place) => p.l * p.h
export const seCroisent = (a: Place, b: Place) => a.x < b.x + b.l && b.x < a.x + a.l && a.y < b.y + b.h && b.y < a.y + a.h
const dedans = (p: Place) => [p.x, p.y, p.l, p.h].every(Number.isInteger) && p.x >= 0 && p.y >= 0 && p.l >= MINI && p.h >= MINI && p.x + p.l <= COLONNES && p.y + p.h <= LIGNES

/** Une grille relue se montre telle quelle : chaque widget une fois, dans le cadre, sans chevauchement. */
export const estValide = (grille: readonly Place[]) => grille.every((p, i) => dedans(p) && grille.every((q, j) => j <= i || (q.id !== p.id && !seCroisent(p, q))))

// ---------------- Les cases occupées : un entier par ligne, un bit par colonne ----------------

type Occupees = number[]
const bits = (x: number, l: number) => ((1 << l) - 1) << x
function occuper(o: Occupees, p: Place) { for (let j = p.y; j < p.y + p.h; j++) o[j]! |= bits(p.x, p.l) }
function libre(o: Occupees, x: number, y: number, l: number, h: number) {
  const masque = bits(x, l)
  for (let j = y; j < y + h; j++) if (o[j]! & masque) return false
  return true
}
function occupees(grille: readonly Place[]): Occupees {
  const o = Array<number>(LIGNES).fill(0)
  for (const p of grille) occuper(o, p)
  return o
}

/** La meilleure place libre pour `p` : la plus proche, en perdant le moins de surface ; `plafond` cases au plus. */
function placer(p: Place, o: Occupees, plafond: number): Place | null {
  let mieux: Place | null = null, cout = Infinity
  for (let l = p.l; l >= MINI; l--) {
    for (let h = p.h; h >= MINI; h--) {
      const perte = (aire(p) - l * h) * .9
      if (l * h > plafond || perte >= cout) continue
      for (let x = 0; x <= COLONNES - l; x++) {
        for (let y = 0; y <= LIGNES - h; y++) {
          const c = perte + Math.abs(x + l / 2 - p.x - p.l / 2) + Math.abs(y + h / 2 - p.y - p.h / 2) * .9
          if (c < cout && libre(o, x, y, l, h)) { cout = c; mieux = { id: p.id, x, y, l, h } }
        }
      }
    }
  }
  return mieux
}

/** Qui prend la place laissée vide : d'abord les listes, qui cachent encore des lignes. */
const FAIM: Readonly<Record<string, number>> = { alertes: 0, ordonnances: 0, taches: 0, delais: 0, favoris: 1, equipe: 1, audiences: 1, collegues: 1, performance: 1, arrivees: 2, actualites: 3, note: 3 }
const COTES: [x: number, y: number, l: number, h: number][] = [[-1, 0, 1, 0], [0, 0, 1, 0], [0, 0, 0, 1], [0, -1, 0, 1]]

/** Étire les widgets dans les vides ; `sauf` ne bouge pas. */
export function combler(grille: readonly Place[], sauf?: string): Place[] {
  const l = grille.map((p) => ({ ...p }))
  for (const p of l.filter((q) => q.id !== sauf).sort((a, b) => (FAIM[a.id] ?? 2) - (FAIM[b.id] ?? 2) || aire(a) - aire(b))) {
    const o = occupees(l.filter((q) => q !== p))
    for (const [x, y, large, haut] of COTES) {
      for (;;) {
        const n = { id: p.id, x: p.x + x, y: p.y + y, l: p.l + large, h: p.h + haut }
        if (!dedans(n) || !libre(o, n.x, n.y, n.l, n.h)) break
        Object.assign(p, n)
      }
    }
  }
  return l
}

/** Quand la place manque, chercher au plus proche laisse des vides trop étroits : les autres se rangent alors en widgets
 *  mini, serrés depuis un coin. */
function serrer(autres: readonly Place[], tenu: Place): Place[] | null {
  for (const enLignes of [true, false]) {
    const o = occupees([tenu]), pris: Place[] = [{ ...tenu }]
    for (let i = 0; i < COLONNES * LIGNES && pris.length <= autres.length; i++) {
      const x = enLignes ? i % COLONNES : Math.floor(i / LIGNES), y = enLignes ? Math.floor(i / COLONNES) : i % LIGNES
      if (x > COLONNES - MINI || y > LIGNES - MINI || !libre(o, x, y, MINI, MINI)) continue
      const p = { id: autres[pris.length - 1]!.id, x, y, l: MINI, h: MINI }
      pris.push(p)
      occuper(o, p)
    }
    if (pris.length > autres.length) return pris
  }
  return null
}

/** Ce que coûte de faire passer un widget d'une place à une autre : le trajet, la taille perdue ou gagnée, et le seul fait de bouger. */
function derange(de: Place, a: Place) {
  const ecart = Math.abs(de.x - a.x) + Math.abs(de.y - a.y) + Math.abs(aire(de) - aire(a)) * .35
  return ecart ? ecart + 1.5 : 0
}

/** Ceux que `tenu` ne touche pas restent où ils sont ; chacun des autres va dans un vide, ou partage la place d'UN voisin. */
function partager(autres: readonly Place[], tenu: Place): Place[] | null {
  const pris: Place[] = [{ ...tenu }, ...autres.filter((p) => !seCroisent(p, tenu))]
  for (const p of autres.filter((q) => seCroisent(q, tenu)).sort((a, b) => aire(b) - aire(a))) {
    const vide = placer(p, occupees(pris), COLONNES * LIGNES)
    let cout = vide ? derange(p, vide) : Infinity, choix: (() => void) | null = vide && (() => { pris.push(vide) })
    pris.forEach((q, i) => {
      if (q.id === tenu.id) return
      const coupes: [Place, Place][] = []
      for (let l = MINI; l <= q.l - MINI; l++) coupes.push([{ ...q, l }, { ...q, x: q.x + l, l: q.l - l }])
      for (let h = MINI; h <= q.h - MINI; h++) coupes.push([{ ...q, h }, { ...q, y: q.y + h, h: q.h - h }])
      for (const [a, b] of coupes) {
        for (const [garde, cede] of [[a, b], [b, a]] as const) {
          const c = derange(q, garde) + derange(p, cede)
          if (c < cout) { cout = c; choix = () => { pris[i] = garde; pris.push({ ...cede, id: p.id }) } }
        }
      }
    })
    if (!choix) return null
    choix()
  }
  return pris
}

const ORDRES: ((a: Place, b: Place) => number)[] = [(a, b) => aire(b) - aire(a), (a, b) => aire(a) - aire(b), (a, b) => a.y - b.y || a.x - b.x, (a, b) => b.y - a.y || b.x - a.x]
const PLAFONDS = [COLONNES * LIGNES, 16, 12, 9, 8, 6, 4]

/** `tenu` prend la place demandée, les autres s'arrangent autour. D'abord en dérangeant un seul voisin, puis plusieurs
 *  ordres et plusieurs tailles : on garde ce qui laisse le moins de vide et déplace le moins de monde. Un widget DÉPLACÉ peut lui aussi combler un vide,
 *  un widget AGRANDI garde la taille donnée. null : il n'y a pas la place. */
export function caser(grille: readonly Place[], tenu: Place, deplace: boolean): Place[] | null {
  const autres = grille.filter((p) => p.id !== tenu.id), avant = new Map(grille.map((p) => [p.id, p]))
  let mieux: Place[] | null = null, note = Infinity
  const proposer = (casees: Place[]) => {
    let pris = combler(casees, tenu.id)
    if (deplace) pris = combler(pris)
    const vides = COLONNES * LIGNES - pris.reduce((s, p) => s + aire(p), 0), n = vides * 2.4 + pris.reduce((s, p) => s + (p.id === tenu.id ? 0 : derange(avant.get(p.id)!, p)), 0)
    if (n < note) { note = n; mieux = pris }
  }
  const partagee = partager(autres, tenu)
  if (partagee) proposer(partagee)
  for (const ordre of ORDRES) {
    const file = [...autres].sort((a, b) => Number(seCroisent(a, tenu)) - Number(seCroisent(b, tenu)) || ordre(a, b))
    let bonnes = 0
    for (const plafond of PLAFONDS) {
      const o = occupees([tenu])
      const pris: Place[] = [{ ...tenu }]
      const casees = file.every((p) => {
        const n = aire(p) <= plafond && libre(o, p.x, p.y, p.l, p.h) ? p : placer(p, o, plafond)
        if (n) { pris.push(n); occuper(o, n) }
        return n !== null
      })
      if (!casees) continue
      proposer(pris)
      if (++bonnes > 1) break
    }
  }
  if (mieux) return mieux
  const serres = serrer([...autres].sort((a, b) => a.y - b.y || a.x - b.x), tenu)
  return serres && combler(serres, tenu.id)
}

// ---------------- Les gestes ----------------

/** `p` dont on tire la poignée de (dx, dy) cases, sans sortir du cadre ni passer sous la taille mini. Au pixel : arrondi par `calee`. */
export function tirer(p: Place, poignee: Poignee, dx: number, dy: number): Place {
  let { x, y, l, h } = p
  if (poignee.includes('e')) l = borner(MINI, l + dx, COLONNES - x)
  if (poignee.startsWith('s')) h = borner(MINI, h + dy, LIGNES - y)
  if (poignee.includes('o')) { const n = borner(0, x + dx, x + l - MINI); l += x - n; x = n }
  if (poignee.startsWith('n')) { const n = borner(0, y + dy, y + h - MINI); h += y - n; y = n }
  return { id: p.id, x, y, l, h }
}

/** `p` déplacé de (dx, dy) cases, toujours dans le cadre. */
export const glisser = (p: Place, dx: number, dy: number): Place => ({ ...p, x: borner(0, p.x + dx, COLONNES - p.l), y: borner(0, p.y + dy, LIGNES - p.h) })

/** La case visée par une place au pixel. Un widget déplacé s'aligne de préférence sur le bord d'un voisin. */
export function calee(p: Place, grille: readonly Place[], deplace: boolean): Place {
  if (!deplace) {
    const x = borner(0, Math.round(p.x), COLONNES - MINI), y = borner(0, Math.round(p.y), LIGNES - MINI)
    return { id: p.id, x, y, l: borner(MINI, Math.round(p.x + p.l) - x, COLONNES - x), h: borner(MINI, Math.round(p.y + p.h) - y, LIGNES - y) }
  }
  const viser = (v: number, debut: 'x' | 'y', taille: 'l' | 'h', total: number) => {
    let ecart = 1.3, visee = borner(0, Math.round(v), total - p[taille])
    for (const q of grille) {
      if (q.id === p.id) continue
      for (const c of [q[debut], q[debut] + q[taille], q[debut] + q[taille] - p[taille]]) {
        if (c >= 0 && c + p[taille] <= total && Math.abs(c - v) < ecart) { ecart = Math.abs(c - v); visee = c }
      }
    }
    return visee
  }
  return { ...p, x: viser(p.x, 'x', 'l', COLONNES), y: viser(p.y, 'y', 'h', LIGNES) }
}

export const retirer = (grille: readonly Place[], id: string): Place[] => combler(grille.filter((p) => p.id !== id))

/** Une place libre au milieu, sinon la moitié du plus grand. null : la grille ne contient plus que des widgets mini. */
export function ajouter(grille: readonly Place[], id: string): Place[] | null {
  const o = occupees(grille)
  for (const [l, h] of [[4, 4], [4, 3], [4, 2], [3, 2], [2, 2]] as const) {
    const p = placer({ id, x: 4, y: 2, l, h }, o, l * h)
    if (p && aire(p) === l * h) return [...grille, p]
  }
  const grand = [...grille].sort((a, b) => aire(b) - aire(a)).find((p) => p.h >= 2 * MINI || p.l >= 2 * MINI)
  if (!grand) return null
  const haut = grand.h >= 2 * MINI, moitie = Math.floor((haut ? grand.h : grand.l) / 2)
  const reste = haut ? { ...grand, h: grand.h - moitie } : { ...grand, l: grand.l - moitie }
  const neuf = haut ? { ...grand, id, y: grand.y + reste.h, h: moitie } : { ...grand, id, x: grand.x + reste.l, l: moitie }
  return [...grille.map((p) => (p === grand ? reste : p)), neuf]
}
