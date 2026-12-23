// LES MATIERES DES JEUX D'ICONES (conv-3066) : chaque jeu habille les icones des vues, la maison et Jarvitel. Un ton ou un fond
// oublie serait un trou transparent dans le dessin ; une couleur qui ne suit pas le theme jurerait a cote de ses images.

import { describe, expect, it } from 'vitest'
import { PALETTES, rvb } from './habits'
import { JEUX, jeuDe } from './jeux'
import { COULEURS, MATIERES, matieresDe } from './matieres'
import { accorder, oklab, teinter } from './teinte'
import { FEUILLE_VUES } from '../vues'

const TONS = ['bord', 'lien', 'clair', 'blanc', 'rouge', 'sur', 'tube'], FONDS = ['metal', 'fonce', 'ivoire', 'email']

describe('les matieres des jeux d\'icones', () => {
  it('chaque jeu a les siennes ; les objets d\'or les tirent du theme', () => {
    expect([...Object.keys(MATIERES), 'or'].sort()).toEqual(JEUX.map((j) => j.code).sort())
  })

  it.each(JEUX.map((j) => j.code))('%s : tous les tons et tous les fonds que lisent les dessins, de jour comme de nuit', (code) => {
    for (const nuit of [false, true]) {
      const { tons, fonds, feuille } = matieresDe(jeuDe(code), 'dunes', nuit)
      expect(Object.keys(tons)).toEqual(expect.arrayContaining(TONS))
      expect(Object.keys(fonds)).toEqual(expect.arrayContaining(FONDS))
      for (const [, ton] of FEUILLE_VUES.matchAll(/var\(--objet-([\w-]+)\)/g)) expect(tons, ton).toHaveProperty(ton!)
      for (const [, fond] of (FEUILLE_VUES + feuille).matchAll(/url\(#rig-objet-([\w-]+)\)/g)) expect(fonds, fond).toHaveProperty(fond!)
    }
  })

  it('un jeu de plusieurs couleurs en donne une a chacune des vues ; un autre n\'en a qu\'une', () => {
    const vives = matieresDe(jeuDe('vives'), 'dunes', false).feuille
    for (let i = 0; i < COULEURS; i++) expect(vives).toContain(`.rig-vue--${i}{`)
    expect(matieresDe(jeuDe('encre'), 'dunes', false).feuille).not.toContain('.rig-vue--')
  })

  it('un jeu qui suit le theme change de couleur comme ses images ; un autre garde les siennes', () => {
    const attendu = (code: string, couleur: string, theme: string) => {
      const pixel = new Uint8ClampedArray([...rvb(couleur), 255]), { teinte } = jeuDe(code), p = PALETTES[theme]!
      if (teinte === 'or') teinter(pixel, p.metal[0], p.relancer)
      else if (teinte) accorder(pixel, teinte, teinte.vers(p), teinte.jour ?? 0)
      return `rgb(${pixel[0]} ${pixel[1]} ${pixel[2]})`
    }
    for (const theme of ['dunes', 'nympheas', 'glacier']) for (const code of ['encre', 'porcelaine', 'trait', 'origami'])
      expect(matieresDe(jeuDe(code), theme, false).tons.bord, `${code} en ${theme}`).toBe(attendu(code, MATIERES[code]!.bord, theme))
    expect(matieresDe(jeuDe('bd'), 'nympheas', false)).toEqual(matieresDe(jeuDe('bd'), 'dunes', false))
  })

  it('sur un panneau sombre, un trait hors de tout corps s\'eclaircit, et un jeu d\'encre prend un lisere', () => {
    const clarte = (couleur: string) => oklab(...(/^#/.test(couleur) ? rvb(couleur) : couleur.match(/\d+/g)!.map(Number)) as [number, number, number])[0]
    for (const { code } of JEUX.filter((j) => j.code !== 'or')) {
      const jour = matieresDe(jeuDe(code), 'bouquet', false), nuit = matieresDe(jeuDe(code), 'bouquet', true)
      expect(clarte(nuit.tons.lien!), code).toBeGreaterThan(.6)
      expect(jour.tons.lien, code).toBe(jour.tons.bord)
      if (jeuDe(code).sombre) expect([nuit.feuille.includes('#FFF3D9'), jour.feuille.includes('#FFF3D9')], code).toEqual([true, false])
    }
  })
})
