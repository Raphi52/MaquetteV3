// L'ICONE DE CHAQUE VUE dans le jeu d'icones choisi (conv-3066) : une recette oubliee laisserait une vue avec l'icone d'une autre
// (la feuille), et un rang faux, une icone a laquelle il manque un morceau, sans la moindre erreur.

import { describe, expect, it } from 'vitest'
import { dessinMenu, dessinVue, ICONE_ECRAN, ICONE_OPERATION } from './IconeMenu'
import { FEUILLE_VUES, habiller, RECETTES } from './vues'

const noms = [...new Set([...Object.values(ICONE_OPERATION), ...Object.values(ICONE_ECRAN), 'feuille'])]
const pieces = (nom: string) => RECETTES[nom]!.split(/ (?![^[]*\])/)

describe('les icones des vues, habillees', () => {
  it('chaque vue a sa recette, et chaque recette sert a une vue', () => {
    expect(Object.keys(RECETTES).sort()).toEqual([...noms].sort())
  })

  it.each(noms)('%s : chaque piece est dessinee, dans une matiere connue, et la vue a un corps ou un trait epais', (nom) => {
    const html = dessinVue(nom), traits = dessinMenu(nom).match(/<(path|rect|circle|ellipse)/g)!.length
    for (const piece of pieces(nom)) {
      expect(piece, piece).toMatch(/^[mpefTEPtsbrl](\d+|\[[^\]]+\])$/)
      const rang = /^.(\d+)$/.exec(piece)?.[1]
      if (rang) expect(Number(rang), piece).toBeLessThan(traits)
    }
    // Une piece remplie ou un trait epais fait deux elements (le fond, son bord) ; un trait fin, un seul.
    expect((html.match(/class='v-/g) ?? []).length).toBe(pieces(nom).reduce((n, p) => n + (/^[mpefTEP]/.test(p) ? 2 : 1), 0))
    expect(html).toMatch(/class='v-(m|p|e|gT|gE|gP)'/)
    for (const [, classe] of html.matchAll(/class='(v-\w+)'/g)) expect(FEUILLE_VUES).toContain(`.${classe}{`)
  })

  it('deux vues n\'ont pas la meme icone sans avoir le meme dessin', () => {
    expect(new Set(noms.map(dessinVue)).size).toBe(noms.length)
  })

  it('un dessin sans recette prend celle de la feuille, sans piece manquante a l\'ecran', () => {
    expect(habiller('inconnu', dessinMenu('inconnu'))).toBe(dessinVue('feuille'))
  })
})
