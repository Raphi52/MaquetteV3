// Où vont le dessin, le titre, le contenu et les comptes d'une carte, hors de l'ecran.

import { describe, expect, it } from 'vitest'
import { ETROIT, planDe } from './carte'

describe('la place dans une carte', () => {
  it('le dessin tient dans son coin, et rien ne passe dessus', () => {
    for (const [large, haut] of [[27.4, 28], [21.7, 8.7], [16, 13.5], [10.4, 8.7]] as const) {
      const p = planDe(large, haut), fin = p.coin + p.dessin
      expect(p.coin, `${large} × ${haut}`).toBeGreaterThan(0)
      expect(Math.min(p.titre, p.empile ? p.haut : p.gauche, p.comptes.haut), `${large} × ${haut}`).toBeGreaterThan(fin)
    }
  })

  it('assez large, le contenu se met a droite du dessin ; sinon il passe dessous et garde de quoi lire une liste', () => {
    expect(planDe(21.7, 8.7)).toMatchObject({ empile: false, gauche: 5.35, titre: 5.35 })
    expect(planDe(16.1, 13.5)).toMatchObject({ empile: true, comptes: { place: 0 } })
    for (const large of [16.1, 18.8, 18.9, 21.7, 27.4]) expect(planDe(large, 8.7).large, String(large)).toBeGreaterThanOrEqual(ETROIT)
  })

  it('sous le dessin, autant de comptes que la hauteur en porte', () => {
    expect([8.7, 13.5, 18.3, 28].map((h) => planDe(27.4, h).comptes.place)).toEqual([1, 2, 3, 6])
    expect([planDe(27.4, 28).comptes.grands(3), planDe(27.4, 18.3).comptes.grands(3)]).toEqual([true, false])
  })
})
