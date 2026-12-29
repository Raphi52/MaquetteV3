// LES OBJETS DE L'ACCUEIL (conv-3057) et de « Modèles de courriers » (conv-3082) : chaque carte, chaque bouton de la barre du bas,
// chaque famille et chaque geste a son image dans CHAQUE jeu de wwwroot/objets/ (jeux.ts, conv-3066), et aucune image n'y dort. Une image oubliee laisserait un trou dans l'application, sans
// la moindre erreur.

import { execFileSync } from 'node:child_process'
import { readdirSync, readFileSync } from 'node:fs'
import { join } from 'node:path'
import { act, cleanup, render } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { WIDGETS } from './contenus'
import { DESSINS, Objet } from './dessins'
import { OBJETS_COURRIERS } from '../../ecrans/modelesCourriers/Cartes'
import { OBJETS_SUJETS } from '../../composants/sujets'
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

// LES IMAGES SE LISENT DANS LA BASE DE GIT, pas sur le disque : dans une copie neuve du depot, l'antivirus examine chaque fichier a sa
// premiere ouverture, meme pour 30 octets (683 images le 22/12/2026, poste charge : 54 a 130 s sur le disque, 3,4 s par git). Seule une
// image modifiee ou pas encore suivie se lit sur le disque.
const lireLesImages = () => {
  const git = (args: string[], input = '') => execFileSync('git', args, { cwd: dossier, input, maxBuffer: 1 << 28, windowsHide: true })
  const surDisque = new Set(git(['ls-files', '-z', '-m', '-o']).toString().split('\0'))
  const suivies = git(['ls-files', '-z', '-s']).toString().split('\0').filter(Boolean).map((l) => /^\d+ (\S+) \d\t(.+)$/.exec(l)!)
  const lot = git(['cat-file', '--batch'], suivies.map(([, sha]) => `${sha}\n`).join('')), parGit = new Map<string, Buffer>()
  let i = 0
  for (const [, , f] of suivies) {
    // « <sha> blob <taille> », le contenu, un saut de ligne.
    const debut = lot.indexOf('\n', i) + 1, fin = debut + Number(lot.toString('latin1', i, debut).split(' ')[2])
    parGit.set(f!, lot.subarray(debut, fin))
    i = fin + 1
  }
  return fichiers.map((f) => [f, (surDisque.has(f) ? undefined : parGit.get(f)) ?? readFileSync(join(dossier, f))] as const)
}

describe('les objets de l\'accueil', () => {
  it('chaque carte du catalogue a le sien, distinct des autres', () => {
    expect(Object.keys(DESSINS).sort()).toEqual(Object.keys(WIDGETS).sort())
    expect(new Set(Object.keys(DESSINS).map((id) => image(id).src)).size).toBe(Object.keys(WIDGETS).length)
  })

  it('chaque objet montre a son image dans chaque jeu, chaque image est montree', () => {
    const noms = [...Object.keys(DESSINS).map((id) => /objets\/or\/(.+)\.webp$/.exec(image(id).getAttribute('src')!)![1]!), ...Object.values(OBJETS_DOCK), ...Object.values(OBJETS_HORS_MENU), ...Object.values(OBJETS_OUTILS), ...FAMILLES.map((f) => f.objet), ...OBJETS_COURRIERS, ...OBJETS_SUJETS]
    const montres = JEUX.flatMap((jeu) => noms.map((nom) => imageDe(nom, jeu)))
    expect([...new Set(montres)].sort()).toEqual(fichiers.map((f) => `objets/${f}`).sort())
    expect(readdirSync(dossier).sort()).toEqual(JEUX.map((j) => j.code).sort())
  })

  it('les images sont des webp transparents, carres et legers', () => {
    for (const [f, o] of lireLesImages()) {
      // L'en-tete etendu (VP8X) : le drapeau de transparence, puis la largeur et la hauteur moins un, sur trois octets.
      expect([o.toString('latin1', 8, 16), o[20]! & 0x10, o.readUIntLE(24, 3) + 1, o.readUIntLE(27, 3) + 1], f).toEqual(['WEBPVP8X', 0x10, 288, 288])
      expect(o.length, f).toBeLessThan(30_000)
    }
  }, 60_000)

  it('un objet ne se tire pas a la souris (c\'est la carte qu\'on deplace) et ne dit rien au lecteur d\'ecran', () => {
    expect([image('delais').draggable, image('delais').alt, image('delais').className]).toEqual([false, '', 'na-w__dessin'])
  })

  it('un objet prend les couleurs du theme et de ses panneaux, et en change avec eux', async () => {
    Object.assign(document.documentElement.dataset, { rigTheme: 'nympheas', rigPanneaux: 'clair' })
    const vue = render(<Objet nom="delais" classe="x" />), img = vue.container.querySelector('img')!
    // Pas encore peint : cache, sinon l'or passerait a l'ecran avant la couleur du theme.
    expect(img.style.visibility).toBe('hidden')
    await act(async () => {})
    expect([img.getAttribute('src'), img.style.visibility]).toEqual(['blob:delais-nympheas-or-false', ''])
    await act(async () => { document.documentElement.dataset.rigTheme = 'glacier' })
    expect([img.getAttribute('src'), img.style.visibility]).toEqual(['blob:delais-glacier-or-false', ''])
    // « Selon le theme » : des panneaux fonces, meme sur un theme de jour (conv-3101).
    await act(async () => { document.documentElement.dataset.rigPanneaux = 'theme' })
    expect([img.getAttribute('src'), img.style.visibility]).toEqual(['blob:delais-glacier-or-true', ''])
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
