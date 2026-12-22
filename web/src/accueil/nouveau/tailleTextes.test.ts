import { describe, expect, it } from 'vitest'
import { ETROIT, planDe } from './carte'

// La taille des textes (la jauge des reglages, conv-3058) : le dessin garde la sienne, le contenu se compte a la sienne.
describe('la place d\'une carte selon la taille des textes', () => {
  it('des textes plus petits laissent voir plus de lignes, sans bouger le dessin ni le titre', () => {
    const normal = planDe(26, 20), petit = planDe(26, 20, .75)
    expect([petit.empile, petit.dessin, petit.titre, petit.gauche, petit.haut]).toEqual([normal.empile, normal.dessin, normal.titre, normal.gauche, normal.haut])
    expect([petit.large, petit.hauteur]).toEqual([normal.large / .75, normal.hauteur / .75])
    expect(petit.comptes.place).toBeGreaterThan(normal.comptes.place)
  })

  it('une carte trop etroite pour sa liste passe sur deux colonnes quand les textes rapetissent, et s\'empile quand ils grandissent', () => {
    const large = ETROIT + 5.35 + 1.05
    expect([planDe(large - .5, 12).empile, planDe(large - .5, 12, .9).empile]).toEqual([true, false])
    expect([planDe(large + .5, 12).empile, planDe(large + .5, 12, 1.2).empile]).toEqual([false, true])
  })
})
