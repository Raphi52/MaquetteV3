// LES OBJETS DE L'ACCUEIL (conv-3057) et de « Modèles de courriers » (conv-3082) : chaque carte, chaque bouton de la barre du bas,
// chaque famille et chaque geste a son image dans CHAQUE jeu de wwwroot/objets/ (jeux.ts, conv-3066), et aucune image n'y dort. Une image oubliee laisserait un trou dans l'application, sans
// la moindre erreur.

import { closeSync, fstatSync, openSync, readdirSync, readSync } from 'node:fs'
import { join } from 'node:path'
import { act, cleanup, render } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { WIDGETS } from './contenus'
import { DESSINS, Objet } from './dessins'
import { OBJETS_COURRIERS } from '../../ecrans/modelesCourriers/Cartes'
import { FAMILLES } from '../../ecrans/modelesCourriers/familles'
import { OBJETS_DOCK, OBJETS_HORS_MENU, OBJETS_OUTILS } from './illustrationsDock'
import { imageDe, JEUX } from './jeux'

// jsdom ne peint pas : l'image peinte est ici le nom de l'objet, de son theme et de son jeu. teinte.test.ts mesure les couleurs.
const peintes = vi.hoisted(() => new Map<string, string>())
vi.mock('./teinte', () => {
  const cle = (...quoi: (string | boolean)[]) => `blob:${quoi.join('-')}`
  return {
    objetPeint: (nom: string, theme: string, jeu: string, nuit: boolean) => peintes.get(cle(nom, theme, jeu, nuit)),
    peindreObjet: (nom: string, theme: string, jeu: string, nuit: boolean) => { const url = cle(nom, theme, jeu, nuit); peintes.set(url, url); return Promise.resolve(url) },
  }
})

afterEach(() => { cleanup(); peintes.clear(); for (const nom of ['rigTheme', 'rigPanneaux', 'rigIcones']) delete document.documentElement.dataset[nom] })

const dossier = join(import.meta.dirname, '../../../../wwwroot/objets')
const image = (id: string) => render(DESSINS[id]!.dessin).container.querySelector('img')!
const fichiers = JEUX.flatMap((j) => readdirSync(join(dossier, j.code)).map((f) => `${j.code}/${f}`))

// L'en-tete d'une image (30 octets) et son poids, sans lire le reste : elles sont pres de mille.
const enTete = (f: string) => {
  const o = Buffer.alloc(30), h = openSync(join(dossier, f), 'r')
  try { readSync(h, o, 0, 30, 0); return { o, poids: fstatSync(h).size } } finally { closeSync(h) }
}

describe('les objets de l\'accueil', () => {
  it('chaque carte du catalogue a le sien, distinct des autres', () => {
    expect(Object.keys(DESSINS).sort()).toEqual(Object.keys(WIDGETS).sort())
    expect(new Set(Object.keys(DESSINS).map((id) => image(id).src)).size).toBe(Object.keys(WIDGETS).length)
  })

  it('chaque objet montre a son image dans chaque jeu, chaque image est montree', () => {
    const noms = [...Object.keys(DESSINS).map((id) => /objets\/or\/(.+)\.webp$/.exec(image(id).getAttribute('src')!)![1]!), ...Object.values(OBJETS_DOCK), ...Object.values(OBJETS_HORS_MENU), ...Object.values(OBJETS_OUTILS), ...FAMILLES.map((f) => f.objet), ...OBJETS_COURRIERS]
    const montres = JEUX.flatMap((jeu) => noms.map((nom) => imageDe(nom, jeu)))
    expect([...new Set(montres)].sort()).toEqual(fichiers.map((f) => `objets/${f}`).sort())
    expect(readdirSync(dossier).sort()).toEqual(JEUX.map((j) => j.code).sort())
  })

  it('les images sont des webp transparents, carres et legers', () => {
    for (const f of fichiers) {
      const { o, poids } = enTete(f)
      // L'en-tete etendu (VP8X) : le drapeau de transparence, puis la largeur et la hauteur moins un, sur trois octets.
      expect([o.toString('latin1', 8, 16), o[20]! & 0x10, o.readUIntLE(24, 3) + 1, o.readUIntLE(27, 3) + 1], f).toEqual(['WEBPVP8X', 0x10, 288, 288])
      expect(poids, f).toBeLessThan(30_000)
    }
    // Sur une copie neuve du depot, l'antivirus examine chaque image a sa premiere ouverture : 45 ms l'une, 30 s pour 683 (mesure du
    // 22/12/2026, lues ensemble ou une par une). Les fois suivantes, 0,1 s.
  }, 120_000)

  it('un objet ne se tire pas a la souris (c\'est la carte qu\'on deplace) et ne dit rien au lecteur d\'ecran', () => {
    expect([image('delais').draggable, image('delais').alt, image('delais').className]).toEqual([false, '', 'na-w__dessin'])
  })

  it('un objet prend les couleurs du theme, et en change avec lui', async () => {
    document.documentElement.dataset.rigTheme = 'nympheas'
    const vue = render(<Objet nom="delais" classe="x" />), img = vue.container.querySelector('img')!
    // Pas encore peint : cache, sinon l'or passerait a l'ecran avant la couleur du theme.
    expect(img.style.visibility).toBe('hidden')
    await act(async () => {})
    expect([img.getAttribute('src'), img.style.visibility]).toEqual(['blob:delais-nympheas-or-false', ''])
    await act(async () => { document.documentElement.dataset.rigTheme = 'glacier' })
    expect([img.getAttribute('src'), img.style.visibility]).toEqual(['blob:delais-glacier-or-false', ''])
  })

  it('un objet porte le jeu de la page et ses panneaux sombres ; la popup lui en impose un autre', async () => {
    const { dataset } = document.documentElement
    Object.assign(dataset, { rigIcones: 'laque', rigPanneaux: 'sombre' })
    const { container } = render(<><Objet nom="delais" classe="x" /><Objet nom="audiences" jeu="riso" classe="x" /></>), sources = () => [...container.querySelectorAll('img')].map((i) => i.getAttribute('src'))
    await act(async () => {})
    expect(sources()).toEqual(['blob:delais-clair-laque-true', 'blob:audiences-clair-riso-true'])
    await act(async () => { dataset.rigIcones = 'encre' })
    expect(sources()).toEqual(['blob:delais-clair-encre-true', 'blob:audiences-clair-riso-true'])
  })
})
