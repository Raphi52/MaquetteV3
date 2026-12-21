// La bosse et le cadran, hors de l'ecran : le trace se referme sur la carte, les parts font le tour.
// outils/gestes-ressort.json verifie dans un vrai navigateur que le trait suit la carte a chaque image.

import { describe, expect, it } from 'vitest'
import { arcs, AUTOUR, contour, ETROIT, planDe } from './bosse'

const nombres = (d: string) => [...d.matchAll(/-?\d+(?:\.\d+)?/g)].map((m) => Number(m[0]))
/** Les points d'un trace : la fin de chaque commande. */
const points = (d: string) => [...d.matchAll(/[MLA]([^MLAZ]+)/g)].map((m) => nombres(m[1]!).slice(-2) as [number, number])

describe('la bosse d\'une carte', () => {
  it.each([[27.4, 28], [21.7, 8.7], [16, 13.5], [10.4, 8.7]])('sur %s × %s : un seul trait ferme, aux bords exacts, qui ne depasse que du rond', (large, haut) => {
    const u = 20, { rayon } = planDe(large, haut), centre = (rayon - .82) * u, d = contour(large * u, haut * u, centre, rayon * u, u), p = points(d)
    expect(d).toMatch(/^M[^M]+Z$/)
    expect(p.at(-1)).toEqual(p[0])
    const x = p.map(([a]) => a / u - AUTOUR), y = p.map(([, b]) => b / u - AUTOUR)
    expect([Math.max(...x), Math.max(...y)]).toEqual([expect.closeTo(large, 2), expect.closeTo(haut, 2)])
    expect([Math.min(...y), centre / u - rayon]).toEqual([expect.closeTo(-.82, 2), expect.closeTo(-.82, 6)])
    // La bosse et son trait tiennent dans les calques.
    expect(Math.min(...x, ...y)).toBeGreaterThan(-AUTOUR)
  })

  it('assez large, le contenu se met a droite du rond ; sinon il passe dessous et garde de quoi lire une liste', () => {
    expect(planDe(21.7, 8.7)).toMatchObject({ empile: false, gauche: 5.35, titre: 5.35 })
    expect(planDe(16.1, 13.5)).toMatchObject({ empile: true, comptes: { place: 0 } })
    for (const large of [16.1, 18.8, 18.9, 21.7, 27.4]) expect(planDe(large, 8.7).large, String(large)).toBeGreaterThanOrEqual(ETROIT)
  })

  it('sous le rond, autant de comptes que la hauteur en porte', () => {
    expect([8.7, 13.5, 18.3, 28].map((h) => planDe(27.4, h).comptes.place)).toEqual([1, 2, 3, 6])
    expect([planDe(27.4, 28).comptes.grands(3), planDe(27.4, 18.3).comptes.grands(3)]).toEqual([true, false])
  })
})

describe('le tour du cadran', () => {
  const angle = ([x, y]: [number, number]) => (Math.atan2(x, -y) + 2 * Math.PI) % (2 * Math.PI)
  const ouvertures = (l: number[]) => arcs(l, 2).map((d) => { const [de, vers] = points(d); return (angle(vers!) - angle(de!) + 2 * Math.PI) % (2 * Math.PI) })

  it('chaque couleur prend sa part, dans l\'ordre, avec un vide entre deux', () => {
    const [a, b, c] = ouvertures([3, 2, 9])
    expect(a! + b! + c!).toBeCloseTo(2 * Math.PI - 3 * .3, 2)
    expect((a! + .3) / (c! + .3)).toBeCloseTo(3 / 9, 2)
  })

  it('un seul dossier parmi mille reste visible, sans mordre sur ses voisins', () => {
    const [a, b, c] = ouvertures([1, 1, 1000])
    expect([a, b]).toEqual([expect.closeTo(.15, 2), expect.closeTo(.15, 2)])
    expect(a! + b! + c!).toBeCloseTo(2 * Math.PI - 3 * .3, 2)
  })

  it('seule, une couleur fait tout le tour ; sans rien a compter, aucun arc', () => {
    expect(ouvertures([4])[0]).toBeGreaterThan(6.27)
    expect(arcs([], 2)).toEqual([])
  })
})
