// LES OBJETS D'OR (conv-3057) : chaque carte et chaque bouton de la barre du bas a son image dans wwwroot/objets/, et
// aucune image n'y dort. Une image oubliee laisserait un rond vide dans l'application, sans la moindre erreur.

import { readdirSync, readFileSync } from 'node:fs'
import { join } from 'node:path'
import { act, cleanup, render } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { WIDGETS } from './contenus'
import { DESSINS, Objet } from './dessins'
import { OBJETS_DOCK } from './illustrationsDock'

// jsdom ne peint pas : l'image peinte est ici le nom de l'objet et de son theme. teinte.test.ts mesure les couleurs.
const peintes = vi.hoisted(() => new Map<string, string>())
vi.mock('./teinte', () => ({
  objetPeint: (nom: string, theme: string) => peintes.get(`${theme}|${nom}`),
  peindreObjet: (nom: string, theme: string) => { peintes.set(`${theme}|${nom}`, `blob:${nom}-${theme}`); return Promise.resolve(`blob:${nom}-${theme}`) },
}))

afterEach(() => { cleanup(); peintes.clear(); delete document.documentElement.dataset.rigTheme })

const dossier = join(import.meta.dirname, '../../../../wwwroot/objets')
const image = (id: string) => render(DESSINS[id]!.dessin).container.querySelector('img')!

describe('les objets d\'or de l\'accueil', () => {
  it('chaque carte du catalogue a le sien, distinct des autres', () => {
    expect(Object.keys(DESSINS).sort()).toEqual(Object.keys(WIDGETS).sort())
    expect(new Set(Object.keys(DESSINS).map((id) => image(id).src)).size).toBe(Object.keys(WIDGETS).length)
  })

  it('chaque objet montre a son image, chaque image est montree', () => {
    const montres = [...Object.keys(DESSINS).map((id) => image(id).getAttribute('src')!), ...Object.values(OBJETS_DOCK).map((nom) => `objets/${nom}.webp`)]
    expect([...new Set(montres)].sort()).toEqual(readdirSync(dossier).map((f) => `objets/${f}`).sort())
  })

  it('les images sont des webp transparents, carres et legers', () => {
    for (const f of readdirSync(dossier)) {
      const o = readFileSync(join(dossier, f))
      // L'en-tete etendu (VP8X) : le drapeau de transparence, puis la largeur et la hauteur moins un, sur trois octets.
      expect([o.toString('latin1', 8, 16), o[20]! & 0x10, o.readUIntLE(24, 3) + 1, o.readUIntLE(27, 3) + 1], f).toEqual(['WEBPVP8X', 0x10, 288, 288])
      expect(o.length, f).toBeLessThan(30_000)
    }
  })

  it('un objet ne se tire pas a la souris (c\'est la carte qu\'on deplace) et ne dit rien au lecteur d\'ecran', () => {
    expect([image('delais').draggable, image('delais').alt, image('delais').className]).toEqual([false, '', 'na-w__dessin'])
  })

  it('un objet prend les couleurs du theme, et en change avec lui', async () => {
    document.documentElement.dataset.rigTheme = 'nympheas'
    const vue = render(<Objet nom="delais" classe="x" />), img = vue.container.querySelector('img')!
    // Pas encore peint : cache, sinon l'or passerait a l'ecran avant la couleur du theme.
    expect(img.style.visibility).toBe('hidden')
    await act(async () => {})
    expect([img.getAttribute('src'), img.style.visibility]).toEqual(['blob:delais-nympheas', ''])
    await act(async () => { document.documentElement.dataset.rigTheme = 'glacier' })
    expect([img.getAttribute('src'), img.style.visibility]).toEqual(['blob:delais-glacier', ''])
  })
})
