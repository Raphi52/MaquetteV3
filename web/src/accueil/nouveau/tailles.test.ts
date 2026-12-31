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

// La taille des icones (sa jauge, conv-3288).
describe('la place d\'une carte selon la taille de son dessin', () => {
  it('plus grand, il pousse le contenu ; plus petit, il reste centre sur ses comptes', () => {
    const normal = planDe(26, 20), grand = planDe(26, 20, 1, 1.2), petit = planDe(26, 20, 1, .6)
    expect([grand.dessin, petit.dessin]).toEqual([normal.dessin * 1.2, normal.dessin * .6])
    expect(grand.gauche - normal.gauche).toBeCloseTo(grand.dessin - normal.dessin)
    expect([petit.gauche, petit.centre]).toEqual([normal.gauche, normal.centre])
    for (const p of [normal, grand, petit]) expect(p.centre + p.dessin / 2).toBeLessThan(p.gauche)
  })

  it('empilee, le contenu commence sous le dessin, et jamais sur le titre', () => {
    const [petit, normal, grand] = [.6, 1, 1.2].map((i) => planDe(14, 12, 1, i))
    for (const p of [petit!, normal!, grand!]) expect(p.haut).toBeGreaterThanOrEqual(p.coin + p.dessin)
    expect(petit!.haut).toBeGreaterThanOrEqual(2.75)
    expect(normal!.haut).toBe(4.5)
  })
})

// De 50 a 200 % (conv-3365) : chaque carte borne les tailles a sa propre place.
describe('la place d\'une carte aux tailles extremes', () => {
  const cartes = [26, 30, 40].flatMap((large) => [10, 14, 20, 30].map((haut) => [large, haut] as const)), tailles = [.5, .75, 1, 1.2, 1.5, 2]
  it('une carte qui montre une liste la garde, et son contenu ne se perd jamais', () => {
    for (const [large, haut] of cartes) for (const lettre of tailles) for (const icone of tailles) {
      const p = planDe(large, haut, lettre, icone, 12), cas = `${large} x ${haut}, textes ${lettre}, icones ${icone}`
      expect(p.large, cas).toBeGreaterThanOrEqual(ETROIT)
      expect(p.hauteur, cas).toBeGreaterThan(3)
      expect(p.gauche + p.large * p.lettre, cas).toBeLessThanOrEqual(large)
    }
  })

  it('le titre tient dans sa carte, entier', () => {
    for (const [large, haut] of cartes) for (const lettre of tailles) {
      const p = planDe(large, haut, lettre, 1, 12)
      expect(p.lettreTitre, `${large} x ${haut}, textes ${lettre}`).toBeLessThanOrEqual(Math.max(1, (large - p.titre) / (12 * .66)))
    }
  })

  it('a la taille normale, rien n\'est borne ; plus petit, le choix est suivi tel quel', () => {
    expect([planDe(26, 20, 1, 1, 12).lettre, planDe(26, 20, .5, .5, 12).lettre, planDe(26, 20, .5, .5, 12).dessin]).toEqual([1, .5, 2.15])
  })
})
