// OU VONT LES PLANETES du carnet Jarvitel : calcul pur, sans three.js ni page (scene.ts l'applique image par image).
// L'anneau de l'ecran choisi l'amene au quai, face au panneau. Les autres tournent jusqu'a ce qu'aucune planete ni
// aucun nom ne se touche ; une planete encore genee glisse seule sur son anneau.
// Unites du ciel : l'astre Jarvitel fait 4,9 de rayon, y monte, z vient vers l'oeil.

import type { Anneau } from './modele'

export interface Point { x: number, y: number, z: number }
/** [x, y, demi-largeur, demi-hauteur], vues a l'ecran. */
export type Boite = [number, number, number, number]
export interface Repere { centre: { x: number, y: number }, pente: number, roulis: number }
/** Le ciel libre, entre le bandeau du haut et le panneau. */
export interface Cadre { gauche: number, droite: number, haut: number, bas: number }
/** Une planete : son rayon, et les demi-dimensions de son etiquette. */
export interface Astre { nom: string, anneau: Anneau | null, rayon: number, etiquette: [number, number] }

export const DISTANCE = 80
export const SOLEIL = 4.9
export const ORBITE = 1.5
export const RAYONS: Record<Anneau, number> = { AAccorder: 11, Lancee: 15.4, Faite: 19.6 }
const QUAI: Record<Anneau, number> = { AAccorder: -.34, Lancee: -.45, Faite: -.62 }
const TOUR = Math.PI * 2

export const ecartAngle = (a: number) => Math.atan2(Math.sin(a), Math.cos(a))

export function surAnneau(angle: number, rayon: number, r: Repere): Point {
  const x = rayon * Math.cos(angle), v = rayon * Math.sin(angle)
  const y = v * Math.cos(r.pente), c = Math.cos(r.roulis), s = Math.sin(r.roulis)
  return { x: r.centre.x + x * c - y * s, y: r.centre.y + x * s + y * c, z: v * Math.sin(r.pente) }
}

/** Le nom passe au-dessus pour les planetes du haut : dessous, il tomberait sur l'anneau voisin. */
export const nomAuDessus = (y: number, r: Repere) => y > r.centre.y + 3

/** Les places qu'une planete occupe a l'ecran : son corps (lunes comprises), puis son etiquette. */
export function boites(p: Point, a: Astre, choisi: boolean, r: Repere): Boite[] {
  const k = DISTANCE / (DISTANCE - p.z), x = p.x * k, y = p.y * k, rayon = a.rayon * k
  const [l, h] = a.etiquette
  if (!a.anneau) return [[x, y, rayon * ORBITE + .8, rayon], [x + rayon * ORBITE + 1.8 + l, y, l, h]]
  const sens = nomAuDessus(p.y, r) && !choisi ? 1 : -1
  return [[x, y, rayon * ORBITE + .3, rayon], [x, y + sens * (rayon + .6 + h), l, h]]
}

/** L'ecart entre deux boites : negatif si elles se recouvrent. */
export const jeu = (a: Boite, b: Boite) =>
  Math.max(Math.abs(a[0] - b[0]) - a[2] - b[2], Math.abs(a[1] - b[1]) - a[3] - b[3])
export const dansLeCadre = (b: Boite, c: Cadre) =>
  Math.min(b[0] - b[2] - c.gauche, c.droite - b[0] - b[2], c.haut - b[1] - b[3], b[1] - b[3] - c.bas)

/** Les ecrans sans rien a accorder, en cours ni fait (tout refuse ou annule) : ranges en bas a gauche. */
export function aLEcart(astres: Astre[], cadre: Cadre): Map<string, Point> {
  const places = new Map<string, Point>()
  let x = cadre.gauche + .8
  for (const a of astres) {
    if (a.anneau) continue
    places.set(a.nom, { x: x + a.rayon * ORBITE, y: cadre.bas + 2.9, z: 0 })
    x += 2 * a.rayon * ORBITE + 2 * a.etiquette[0] + 3.4
  }
  return places
}

/** L'angle de chaque planete sur son anneau. `depart` : ou elles sont, pour bouger le moins possible. */
export function caler(astres: Astre[], ici: string | null, r: Repere, cadre: Cadre, depart: ReadonlyMap<string, number>): Map<string, number> {
  const angles = new Map<string, number>()
  const prises = new Map<string, Boite[]>()
  const soleil: Boite = [r.centre.x, r.centre.y, SOLEIL - .3, SOLEIL - .3]
  const ranges = (e: Anneau) => astres.filter(a => a.anneau === e)
  const poser = (a: Astre, angle: number) => boites(surAnneau(angle, RAYONS[a.anneau!], r), a, a.nom === ici, r)
  const aise = (nom: string, b: Boite[]) => {
    let m = 1.6
    for (const x of b) {
      m = Math.min(m, dansLeCadre(x, cadre), jeu(x, soleil))
      for (const [autre, siennes] of prises) if (autre !== nom) for (const y of siennes) m = Math.min(m, jeu(x, y))
    }
    return m
  }
  for (const [nom, p] of aLEcart(astres, cadre)) prises.set(nom, boites(p, astres.find(a => a.nom === nom)!, nom === ici, r))

  const choisi = astres.find(a => a.nom === ici)?.anneau ?? null
  const ordre = (Object.keys(RAYONS) as Anneau[]).sort((a, b) => Number(b === choisi) - Number(a === choisi) || ranges(b).length - ranges(a).length)
  for (const e of ordre) {
    const rang = ranges(e), pas = TOUR / Math.max(1, rang.length)
    if (!rang.length) continue
    let depuis = QUAI[e] - rang.findIndex(a => a.nom === ici) * pas
    if (e !== choisi) {
      let mieux = -Infinity
      for (let i = 0; i < 60; i++) {
        const essai = i / 60 * pas
        const note = Math.min(...rang.map((a, j) => aise(a.nom, poser(a, essai + j * pas)))) -
          .05 * Math.abs(ecartAngle(essai - (depart.get(rang[0]!.nom) ?? essai)))
        if (note > mieux) { mieux = note; depuis = essai }
      }
    }
    rang.forEach((a, j) => { angles.set(a.nom, depuis + j * pas); prises.set(a.nom, poser(a, depuis + j * pas)) })
  }
  for (let tour = 0; tour < 3; tour++) for (const a of astres) {
    if (!a.anneau || a.nom === ici) continue
    let note = aise(a.nom, prises.get(a.nom)!)
    if (note > .2) continue
    for (let i = 0; i < 90; i++) {
      const essai = i / 90 * TOUR, b = poser(a, essai), n = aise(a.nom, b)
      if (n > note + .05) { note = n; angles.set(a.nom, essai); prises.set(a.nom, b) }
    }
  }
  return angles
}

/** Ou ecrire le nom d'un anneau : le plus pres du bas, sous ou sur l'arc (jamais en travers), la ou rien ne gene. */
export function placerNom(rayon: number, taille: [number, number], r: Repere, cadre: Cadre, prises: Boite[], actuel: number): number {
  const note = (angle: number) => {
    const p = surAnneau(angle, rayon, r), k = DISTANCE / (DISTANCE - p.z), b: Boite = [p.x * k, p.y * k, ...taille]
    return Math.min(dansLeCadre(b, cadre), ...prises.map(x => jeu(b, x)))
  }
  if (note(actuel) >= .25) return actuel
  let meilleur = actuel, mieux = -Infinity
  for (let i = 0; i < 48; i++) {
    const angle = i / 48 * TOUR
    if (Math.abs(Math.sin(angle)) < .62) continue
    const n = Math.min(1, note(angle)) - .1 * Math.abs(ecartAngle(angle + 1.4))
    if (n > mieux) { mieux = n; meilleur = angle }
  }
  return meilleur
}
