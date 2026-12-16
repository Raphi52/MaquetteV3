// LE TRACE DES CARTES (conv-2630) : les parts d'un anneau, les pierres serties, les gravures, le vitrail et la couronne
// de l'eclipse, calcules une fois. Aucun hasard vrai : la meme carte garde le meme dessin a chaque ouverture.
// Les anneaux sont dessines autour de (0, 0) ; une part se compte en tours, de 0 (midi) a 1, dans le sens des aiguilles.

import type { CarteAccueil, Morceau } from './groupes'
import { meler, type Habit } from './habits'

const TOUR = 2 * Math.PI
const fixe = (v: number) => v.toFixed(2)
/** Une image dans une adresse CSS entre apostrophes : celles du dessin sont donc codees aussi. */
const url = (svg: string) => `url('data:image/svg+xml,${encodeURIComponent(svg).replace(/'/g, '%27')}')`
/** Un nombre de 0 a 1, toujours le meme pour la meme graine. */
export const hasard = (graine: number) => { const x = Math.sin(graine * 127.1 + 3.7) * 43758.5; return x - Math.floor(x) }

export const point = (rayon: number, part: number) => `${fixe(rayon * Math.sin(part * TOUR))} ${fixe(-rayon * Math.cos(part * TOUR))}`
export const trait = (r0: number, r1: number, part: number) => `M${point(r0, part)}L${point(r1, part)}`

/** Un morceau d'anneau entre deux rayons, de la part `a` a la part `b`. */
export function secteur(r0: number, r1: number, a: number, b: number): string {
  if (b - a > .998) { const m = (a + b) / 2; return secteur(r0, r1, a, m) + secteur(r0, r1, m, b) }
  const grand = b - a > .5 ? 1 : 0
  return `M${point(r1, a)}A${r1} ${r1} 0 ${grand} 1 ${point(r1, b)}L${point(r0, b)}A${r0} ${r0} 0 ${grand} 0 ${point(r0, a)}Z`
}

// ---------------- Les parts d'une carte ----------------

export type Teinte = 'relancer' | 'reprendre' | 'traiter' | 'tenu' | 'accent'
export const TEINTE_ETAT: Readonly<Record<number, Teinte>> = { 3: 'relancer', 2: 'reprendre', 1: 'traiter' }

export interface Part { a: number, b: number, teinte: Teinte, /** Son rang parmi les parts de la meme teinte : il la nuance. */ rang: number, morceau?: Morceau }
export interface Parts { pleines: Part[], /** Ce qui reste a atteindre, de a a b. */ reste?: [number, number], /** L'objectif d'une mesure. */ objectif?: number }

/** Des types, une proportion, ou aucune part : l'anneau d'un ecran sans file n'est qu'un ornement. */
export function partsDe(carte: CarteAccueil, ecart: number, minimum: number): Parts {
  if (carte.atteint !== undefined) {
    const b = Math.max(.03, carte.atteint)
    return { pleines: [{ a: 0, b, teinte: carte.tenu ? 'tenu' : 'accent', rang: 0 }], ...(b < .995 ? { reste: [b, 1] as [number, number] } : {}), ...(carte.objectif !== undefined ? { objectif: carte.objectif } : {}) }
  }
  const pleins = carte.morceaux.filter((m) => m.nombre > 0)
  if (!pleins.length) return { pleines: [] }
  if (carte.part !== undefined) {
    const b = Math.max(.03, carte.part), m = pleins[0]!
    return { pleines: [{ a: 0, b, teinte: TEINTE_ETAT[m.gravite] ?? 'traiter', rang: 0, morceau: m }], ...(b < .995 ? { reste: [b, 1] as [number, number] } : {}) }
  }
  const total = pleins.reduce((s, m) => s + m.nombre, 0), tailles = pleins.map((m) => Math.max(minimum, m.nombre / total)), somme = tailles.reduce((s, t) => s + t, 0)
  const bord = pleins.length > 1 ? ecart / 2 : 0, rangs = new Map<Teinte, number>()
  let debut = 0
  return {
    pleines: pleins.map((m, i) => {
      const large = tailles[i]! / somme, teinte = TEINTE_ETAT[m.gravite] ?? 'traiter', rang = rangs.get(teinte) ?? 0
      rangs.set(teinte, rang + 1)
      const part: Part = { a: debut + bord, b: debut + large - bord, teinte, rang, morceau: m }
      debut += large
      return part
    }),
  }
}

/** Les couleurs de l'anneau en un degrade tournant : le halo de l'eclipse, le reflet des pierres. */
export function degradeTournant({ pleines, reste }: Parts): string {
  if (!pleines.length) return 'conic-gradient(var(--na-domaine), var(--na-domaine))'
  const arrets = pleines.map((p) => `var(--na-${p.teinte}) ${fixe(p.a * 100)}% ${fixe(p.b * 100)}%`)
  if (reste) arrets.push(`transparent ${fixe(reste[0] * 100)}% 100%`)
  return `conic-gradient(${arrets.join(', ')})`
}

// ---------------- Les pierres ----------------

export const PIERRES = 18
const RAYON_SERTI = 17, RAYON_PIERRE = 2.95
/** Les facettes d'un brillant, de la plus eclairee a la plus sombre. */
export const FACETTES = ['f1', 'f2', 'f3', 'f4', 'f5', 'f6'] as const
export type Facette = (typeof FACETTES)[number]

/** Combien de pierres pour chaque part : selon son nombre, au moins une ; un anneau plein les porte toutes. */
export function sertir({ pleines, reste }: Parts): number[][] {
  const nombres = pleines.map((p) => Math.max(1, Math.round((p.b - p.a) * PIERRES)))
  if (!reste && pleines.length) {
    for (let ecart = nombres.reduce((s, n) => s + n, 0) - PIERRES; ecart !== 0; ecart += ecart > 0 ? -1 : 1) {
      const gros = nombres.indexOf(Math.max(...nombres))
      nombres[gros]! -= Math.sign(ecart)
    }
  }
  let suivante = 0
  return nombres.map((n) => Array.from({ length: n }, () => suivante++))
}

const centrePierre = (i: number): [number, number] => { const a = (i + .5) / PIERRES * TOUR; return [RAYON_SERTI * Math.sin(a), -RAYON_SERTI * Math.cos(a)] }

/** Des brillants vus de dessus : leur corps, et leurs facettes rangees par lumiere (elle vient d'en haut a gauche). */
export function brillants(rangs: readonly number[]): { corps: string, facettes: Record<Facette, string> } {
  const facettes: Record<Facette, string> = { f1: '', f2: '', f3: '', f4: '', f5: '', f6: '' }, q = RAYON_PIERRE
  let corps = ''
  for (const i of rangs) {
    const [x, y] = centrePierre(i), tourne = (i + .5) / PIERRES * TOUR
    const p = (r: number, k: number) => `${fixe(x + r * Math.sin(tourne + k * TOUR / 8))} ${fixe(y - r * Math.cos(tourne + k * TOUR / 8))}`
    const jour = (k: number, graine: number): Facette => {
      const v = Math.cos(tourne + k * TOUR / 8 + .78) * .75 + (hasard(i * 13.7 + k * 5.1 + graine) - .5) * 1.15
      return v > .78 ? 'f1' : v > .4 ? 'f2' : v > .05 ? 'f3' : v > -.3 ? 'f4' : v > -.68 ? 'f5' : 'f6'
    }
    corps += `M${fixe(x - q)} ${fixe(y)}a${q} ${q} 0 1 0 ${q * 2} 0a${q} ${q} 0 1 0 ${-q * 2} 0`
    for (let k = 0; k < 8; k++) {
      facettes[jour(k, 0)] += `M${p(q, k)}L${p(q * .55, k + .5)}L${p(q * .55, k - .5)}Z`
      facettes[jour(k + .5, 2)] += `M${p(q * .55, k + .5)}L${p(q, k)}L${p(q, k + 1)}Z`
    }
    facettes[jour(5, 7)] += `M${p(q * .55, 3.5)}L${p(q * .55, 4.5)}L${p(q * .55, 5.5)}L${p(q * .55, 6.5)}L${p(q * .55, 7.5)}Z`
    facettes.f1 += `M${p(q * .4, 6.2)}L${p(q * .12, 6.6)}L${p(q * .3, 7.6)}Z`
  }
  return { corps, facettes }
}

// ---------------- Les gravures ----------------

const gravures = new Map<string, string>()
function graver(cle: string, dessiner: (courbe: (rayon: (a: number) => number, pas: number) => void) => void): string {
  let image = gravures.get(cle)
  if (!image) {
    let traces = ''
    dessiner((rayon, pas) => {
      let d = ''
      for (let i = 0; i <= pas; i++) { const a = i / pas * TOUR; d += `${i ? 'L' : 'M'}${(50 + rayon(a) * Math.cos(a)).toFixed(1)} ${(50 + rayon(a) * Math.sin(a)).toFixed(1)}` }
      traces += `<path d="${d}Z"/>`
    })
    image = url(`<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 100 100" fill="none" stroke="#000" stroke-width=".19">${traces}</svg>`)
    gravures.set(cle, image)
  }
  return image
}

/** La matiere « gravure » : deux couronnes de traits fins autour d'un centre vide, ou se pose l'anneau. Chaque rang a ses courbes. */
export const rosace = (rang: number) => graver(`rosace-${rang}`, (courbe) => {
  const n = 9 + (rang * 5) % 7, m = 2 + rang % 2
  for (let j = 0; j < 16; j++) { const f = j / 16 * TOUR / n; courbe((a) => 29 + 4.6 * Math.sin(n * (a + f)) + 1.8 * Math.sin(n * m * a - f * n), 190) }
  for (let j = 0; j < 20; j++) { const f = j / 20 * TOUR / (n + 4); courbe((a) => (39.5 + 5.6 * Math.sin((n + 4) * (a + f)) + 2.6 * Math.sin((n + 4) * m * a + f * n)) * (1 + j * .003), 210) }
})

/** La gravure du billet : une fleur de traits autour de son dessin. */
export const fleur = (rang: number) => graver(`fleur-${rang}`, (courbe) => {
  const n = 5 + rang % 5, m = 2 + rang % 3
  for (let j = 0; j < 20; j++) { const f = j / 20 * TOUR / n; courbe((a) => (30 + 5.6 * Math.sin(n * (a + f)) + 3.2 * Math.sin(n * m * a - f * n)) * (1 + j * .0125), 170) }
  for (let j = 0; j < 9; j++) courbe((a) => 18.5 + 1.8 * Math.sin((n + 4) * a + j * .9) + j * .5, 90)
})

/** Un dessin du menu, en decoupe : le metal passe au travers. */
export const decoupe = (dessin: string) => url(`<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 24 24" fill="none" stroke="#000" stroke-width="1.15" stroke-linecap="round" stroke-linejoin="round">${dessin}</svg>`)

// ---------------- L'eclipse ----------------

/** Des rayons inegaux, en masque : la couronne n'est jamais un disque uni. */
export function rayons(rang: number): string {
  const arrets: string[] = []
  for (let angle = 0, i = rang * 97; angle < 360; angle += 1.2 + hasard(i) * 5.5, i++) arrets.push(`rgba(0,0,0,${(.06 + .94 * hasard(i + .5) ** 2.1).toFixed(2)}) ${angle.toFixed(1)}deg`)
  return `conic-gradient(${arrets.join(',')},${arrets[0]!.replace(/ [\d.]+deg$/, ' 360deg')})`
}

/** Quarante-six etoiles. */
export const ETOILES = Array.from({ length: 46 }, (_, i) => {
  const r = .03 + .07 * hasard(i + 11) ** 3
  return `radial-gradient(circle at ${(hasard(i) * 100).toFixed(1)}% ${(hasard(i + 60) * 100).toFixed(1)}%,rgba(255,255,255,${(.25 + .7 * hasard(i + 120)).toFixed(2)}) calc(var(--na-u)*${r.toFixed(3)}),transparent calc(var(--na-u)*${(r + .05).toFixed(3)}))`
}).join(',')

// ---------------- Le vitrail ----------------

export interface Vitre { d: string, teinte: string }

/** Les vitres autour de la rosace : douze lobes et leurs ecoincons, chacune d'une teinte du theme. */
export function vitresAutour({ palette, nuit }: Habit, rang: number): Vitre[] {
  const teintes = [palette.domaines[0], palette.accent, palette.metal[2], palette.domaines[2], palette.domaines[1], palette.domaines[3]], fond = nuit ? '#101226' : '#FFFFFF'
  const teinte = (i: number, q: number) => meler(teintes[Math.floor(hasard(i + rang * 7 + q * 5) * teintes.length)]!, fond, (nuit ? .18 : .2) + .42 * hasard(i * 3.1 + rang * 17 + q))
  return Array.from({ length: 12 }, (_, i): Vitre[] => {
    const a = i / 12, b = (i + 1) / 12, m = (a + b) / 2
    return [
      { teinte: teinte(i, 2), d: `M${point(30, a)}L${point(64, a)}A64 64 0 0 1 ${point(64, b)}L${point(30, b)}Z` },
      { teinte: teinte(i, 3), d: `M${point(44, a)}L${point(64, a)}A64 64 0 0 1 ${point(64, b)}L${point(44, b)}L${point(39, m)}Z` },
      { teinte: teinte(i, 1), d: `M${point(22, a)}L${point(29.5, a)}A7.7 7.7 0 0 1 ${point(29.5, b)}L${point(22, b)}Z` },
    ]
  }).flat()
}

/** Une part decoupee en vitres de meme largeur, sur deux rangs. */
export function vitresDe(a: number, b: number, vitres: number): { d: string, melange: string, vers: string }[] {
  const n = Math.max(1, Math.round((b - a) * vitres)), large = (b - a) / n
  return Array.from({ length: n }, (_, j) => ([[12.6, 17.2], [17.2, 21.4]] as const).map(([r0, r1], h) => ({
    d: secteur(r0, r1, a + j * large, a + (j + 1) * large),
    melange: `${Math.round(hasard((j + a * 40) * 2.3 + h * 9 + a * 50) * 46)}%`,
    vers: hasard(j + a * 40 + h * 4.4) > .5 ? '#fff' : '#000',
  }))).flat()
}
