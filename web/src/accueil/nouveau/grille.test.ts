// Le moteur de la grille de widgets, seul. Le premier test est exhaustif : chaque widget de chaque grille de départ est
// posé dans toutes les cases et tiré à toutes les tailles.

import { describe, expect, it } from 'vitest'
import { ajouter, calee, caser, COLONNES, combler, DEPARTS, estValide, glisser, LIGNES, MINI, retirer, tirer, type Metier, type Place } from './grille'

const metiers = Object.keys(DEPARTS) as Metier[]
const surface = (g: readonly Place[]) => g.reduce((s, p) => s + p.l * p.h, 0)
const ids = (g: readonly Place[]) => g.map((p) => p.id).sort()
/** Combien de widgets mini tiennent autour de `p` : deux bandes pleines en haut et en bas, ou à gauche et à droite. */
function placeAutour(p: Place) {
  const n = (l: number, h: number) => Math.floor(l / MINI) * Math.floor(h / MINI), d = COLONNES - p.x - p.l, b = LIGNES - p.y - p.h
  return Math.max(n(COLONNES, p.y) + n(COLONNES, b) + n(p.x, p.h) + n(d, p.h), n(p.x, LIGNES) + n(d, LIGNES) + n(p.l, p.y) + n(p.l, b))
}
const prendre = (g: readonly Place[], id: string) => g.find((p) => p.id === id)!

describe('le moteur de la grille', () => {
  it('chaque grille de départ est pleine et valide', () => {
    for (const m of metiers) expect([m, estValide(DEPARTS[m]), surface(DEPARTS[m])]).toEqual([m, true, COLONNES * LIGNES])
  })

  it('tous les gestes de tous les métiers : personne ne se chevauche, ne sort ni ne disparaît ; le widget tenu a ce qu\'il demande', () => {
    const fautes: string[] = []
    let gestes = 0, avecTrou = 0, refus = 0
    for (const m of metiers) {
      for (const p of DEPARTS[m]) {
        const demandes: [Place, boolean][] = []
        for (let l = MINI; p.x + l <= COLONNES; l++) for (let h = MINI; p.y + h <= LIGNES; h++) demandes.push([{ ...p, l, h }, false])
        for (let x = 0; x + p.l <= COLONNES; x++) for (let y = 0; y + p.h <= LIGNES; y++) demandes.push([{ ...p, x, y }, true])
        for (const [tenu, deplace] of demandes) {
          const g = caser(DEPARTS[m], tenu, deplace), q = g && prendre(g, p.id)
          gestes++
          // Un refus n'est permis que si les autres ne peuvent pas tenir autour.
          if (!g && placeAutour(tenu) < DEPARTS[m].length - 1) { refus++; continue }
          if (!g || !q || !estValide(g) || ids(g).join() !== ids(DEPARTS[m]).join()) { fautes.push(`${m} ${JSON.stringify(tenu)}`); continue }
          // Agrandi : la taille exacte. Déplacé : au moins sa place, il peut combler un vide à côté.
          const tenue = deplace ? q.x <= tenu.x && q.y <= tenu.y && q.x + q.l >= tenu.x + tenu.l && q.y + q.h >= tenu.y + tenu.h : JSON.stringify(q) === JSON.stringify(tenu)
          if (!tenue) fautes.push(`${m} tenu ${JSON.stringify(tenu)} rendu ${JSON.stringify(q)}`)
          if (surface(g) < COLONNES * LIGNES) avecTrou++
        }
      }
    }
    expect(fautes).toEqual([])
    expect(gestes).toBeGreaterThan(1000)
    expect(refus / gestes).toBeLessThan(.08)
    expect(avecTrou / gestes).toBeLessThan(.3)
  })

  it('agrandir un petit widget ne dérange que ceux qu\'il faut : les autres gardent leur place exacte', () => {
    const avant = DEPARTS.tribunal, apres = caser(avant, { ...prendre(avant, 'arrivees'), l: 4 }, false)!
    const bouges = avant.filter((p) => JSON.stringify(p) !== JSON.stringify(prendre(apres, p.id))).map((p) => p.id)
    expect(bouges).toContain('actualites')
    expect(bouges.length).toBeLessThanOrEqual(3)
    // En moyenne sur tous les agrandissements d'une case : le widget tiré, et moins de deux voisins.
    let gestes = 0, deranges = 0
    for (const m of metiers) for (const p of DEPARTS[m]) for (const poignee of ['e', 'o', 'n', 's'] as const) {
      const n = tirer(p, poignee, poignee === 'o' ? -1 : 1, poignee === 'n' ? -1 : 1)
      if (JSON.stringify(n) === JSON.stringify(p)) continue
      const g = caser(DEPARTS[m], n, false)!
      gestes++
      deranges += DEPARTS[m].filter((q) => q.id !== p.id && JSON.stringify(q) !== JSON.stringify(prendre(g, q.id))).length
    }
    expect(deranges / gestes).toBeLessThan(2)
  })

  it('reposer un widget à sa place ne dérange personne', () => {
    for (const m of metiers) for (const p of DEPARTS[m]) expect(caser(DEPARTS[m], p, true)).toEqual(expect.arrayContaining(DEPARTS[m]))
  })

  it('retirer donne la place aux voisins ; tous se retirent et se remettent, dans n\'importe quel ordre', () => {
    for (const m of metiers) {
      for (const p of DEPARTS[m]) {
        const sans = retirer(DEPARTS[m], p.id)
        expect([estValide(sans), sans.length]).toEqual([true, DEPARTS[m].length - 1])
        expect(surface(sans)).toBeGreaterThanOrEqual(60)
        const avec = ajouter(sans, p.id)!
        expect([estValide(avec), ids(avec)]).toEqual([true, ids(DEPARTS[m])])
      }
    }
  })

  it('douze widgets tiennent ; une grille pleine de widgets mini refuse, sans rien casser', () => {
    let g: Place[] | null = DEPARTS.tribunal
    for (const id of ['performance', 'favoris', 'equipe', 'alertes']) g = g && ajouter(g, id)
    expect([g && estValide(g), g?.length]).toEqual([true, 12])
    const mini = Array.from({ length: 18 }, (_, i) => ({ id: `w${i}`, x: i % 6 * 2, y: Math.floor(i / 6) * 2, l: 2, h: 2 }))
    expect([estValide(mini), ajouter(mini, 'un de plus')]).toEqual([true, null])
    expect(estValide(caser(mini, { ...mini[0]!, x: 10, y: 4 }, true)!)).toBe(true)
    // Plus la place de l'agrandir : le geste est refusé, la grille d'avant reste.
    expect(caser(mini, { ...mini[0]!, l: 6, h: 6 }, false)).toBeNull()
  })

  it('tirer un bord ou un coin : jamais hors du cadre, jamais plus petit que 2 × 2', () => {
    const p = { id: 'a', x: 4, y: 2, l: 4, h: 2 }
    expect(tirer(p, 'se', 2, 1)).toEqual({ id: 'a', x: 4, y: 2, l: 6, h: 3 })
    expect(tirer(p, 'se', 99, 99)).toEqual({ id: 'a', x: 4, y: 2, l: 8, h: 4 })
    expect(tirer(p, 'se', -99, -99)).toEqual({ id: 'a', x: 4, y: 2, l: 2, h: 2 })
    expect(tirer(p, 'no', -1, -1)).toEqual({ id: 'a', x: 3, y: 1, l: 5, h: 3 })
    expect(tirer(p, 'no', 99, 99)).toEqual({ id: 'a', x: 6, y: 2, l: 2, h: 2 })
    expect(tirer(p, 'e', 1, 3)).toEqual({ id: 'a', x: 4, y: 2, l: 5, h: 2 })
    expect(tirer(p, 'o', 1, 3)).toEqual({ id: 'a', x: 5, y: 2, l: 3, h: 2 })
    expect(glisser(p, 99, -99)).toEqual({ id: 'a', x: 8, y: 0, l: 4, h: 2 })
  })

  it('un widget déplacé s\'aligne sur le bord d\'un voisin plutôt que sur la case la plus proche', () => {
    const grille = [{ id: 'a', x: 0, y: 0, l: 4, h: 2 }, { id: 'b', x: 4, y: 0, l: 5, h: 2 }]
    expect(calee({ id: 'a', x: 7.9, y: .2, l: 4, h: 2 }, grille, true)).toMatchObject({ x: 8, y: 0 })
    expect(calee({ id: 'a', x: 3.1, y: 0, l: 4, h: 2 }, grille, true)).toMatchObject({ x: 4 })
    expect(calee({ id: 'a', x: 0, y: 0, l: 5.6, h: 2.4 }, grille, false)).toEqual({ id: 'a', x: 0, y: 0, l: 6, h: 2 })
  })

  it('une grille relue abîmée se reconnaît', () => {
    const p = { id: 'a', x: 0, y: 0, l: 4, h: 2 }
    expect(estValide([p, { ...p, id: 'b', x: 4 }])).toBe(true)
    for (const q of [{ ...p, id: 'b', x: 3 }, { ...p, x: 4 }, { ...p, id: 'b', x: 9 }, { ...p, id: 'b', y: 2, h: 1 }, { ...p, id: 'b', x: 4.5 }]) expect(estValide([p, q])).toBe(false)
    expect(combler([p])).toEqual([{ id: 'a', x: 0, y: 0, l: COLONNES, h: LIGNES }])
  })
})
