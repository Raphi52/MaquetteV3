// LES ICONES DE LA BARRE DU HAUT (conv-3057) : chaque bouton de la barre du bas a son objet en petit, dessine pour 20 px ;
// la maison et Jarvitel ont le leur. Leurs matieres viennent toutes du theme : une matiere oubliee serait un trou transparent
// dans le dessin, sans la moindre erreur.

import { act, cleanup, render } from '@testing-library/react'
import { afterEach, describe, expect, it } from 'vitest'
import { jeuDe } from './jeux'
import { matieresDe } from './matieres'
import { OBJETS_DOCK } from './illustrationsDock'
import { StyleDessinsBarre } from '../../ecrans/commandesWeb/Illustrations'
import { cleOnglet, DESSINS_HAUT, IconeHaut } from './illustrationsBarre'

afterEach(cleanup)

describe('IconeHaut : la barre du haut', () => {
  it('chaque bouton de la barre du bas a son objet en haut, la maison et Jarvitel aussi, tous distincts', () => {
    const cles = [...Object.keys(OBJETS_DOCK), 'Accueil', 'Jarvitel']
    expect(cles.filter((c) => !DESSINS_HAUT[c])).toEqual([])
    const traces = cles.map((c) => render(<IconeHaut cle={c} />).container.innerHTML)
    expect(new Set(traces).size).toBe(cles.length)
  })

  it('chaque dessin est fait des matieres du theme, toutes posees par StyleDessinsBarre, sans encre ni couleur en dur', () => {
    const { container } = render(<StyleDessinsBarre />)
    const matieres = [...container.querySelectorAll('linearGradient')].map((m) => m.id), css = container.querySelector('style')!.textContent!
    for (const cle of Object.keys(DESSINS_HAUT)) {
      const html = render(<IconeHaut cle={cle} />).container.innerHTML
      expect(html, `${cle} : du metal`).toMatch(/url\(#rig-objet-(metal|fonce|ivoire)\)/)
      for (const [, id] of html.matchAll(/url\(#([\w-]+)\)/g)) expect(matieres, `${cle} : la matiere ${id}`).toContain(id)
      for (const [, ton] of html.matchAll(/var\((--[\w-]+)\)/g)) expect(css, `${cle} : le ton ${ton}`).toContain(`${ton}:`)
      expect(html, `${cle} : le bord est du metal, pas de l'encre`).not.toContain('--na-encre')
      expect(html.replace(/url\(#[\w-]+\)/g, ''), cle).not.toMatch(/#[0-9a-f]{3,8}\b|rgb\(\d/i)
    }
    // Les tons des matieres elles-memes, lus dans leur degrade.
    for (const [, ton] of container.innerHTML.matchAll(/stop-color="var\((--[\w-]+)\)"/g)) expect(css, `le ton ${ton}`).toContain(`${ton}:`)
    expect(matieres, 'les quatre, et celles du papier toujours clair').toHaveLength(8)
  })

  it('les tons sortent du metal et du rouge du theme, et changent avec lui', () => {
    const lire = () => render(<StyleDessinsBarre />).container.querySelector('style')!.textContent!
    for (const [theme, metal, rouge] of [['nympheas', '#8C86C8', '#BF3350'], ['bouquet', '#B78A43', '#FF6E62']] as const) {
      document.documentElement.dataset.rigTheme = theme
      const css = lire()
      expect(css, theme).toContain(`--na-metal-1:${metal}`)
      expect(css, theme).toContain(`--na-relancer:${rouge}`)
      expect(css, theme).toMatch(/--objet-metal:oklch\(from var\(--na-metal-1\)/)
      expect(css, theme).toMatch(/--objet-rouge:oklch\(from var\(--na-relancer\)/)
      cleanup()
    }
    delete document.documentElement.dataset.rigTheme
  })

  it('sur un papier toujours clair (.rig-papier-clair, les enveloppes), les icones gardent l\'encre du jour meme dans une apparence sombre (conv-3361)', () => {
    Object.assign(document.documentElement.dataset, { rigTheme: 'sombre', rigPanneaux: 'sombre', rigIcones: 'silhouette' })
    const css = () => render(<StyleDessinsBarre />).container.querySelector('style')!.textContent!
    const bord = (feuille: string, debut: string) => feuille.split(debut)[1]!.match(/--objet-bord:([^;}]+)/)![1]
    const nuit = css()
    expect(bord(nuit, '.rig-papier-clair .rig-vue{')).not.toBe(bord(nuit, '.rig-matieres,.rig-dessin-barre,.rig-vue{'))
    for (const [, id] of nuit.matchAll(/url\(#([\w-]+)\)/g)) expect(document.getElementById(id!), id).not.toBeNull()
    cleanup()
    document.documentElement.dataset.rigPanneaux = 'clair'
    const jour = css()
    expect(jour).not.toContain('.rig-papier-clair')
    for (const nom of ['rigTheme', 'rigPanneaux', 'rigIcones']) delete document.documentElement.dataset[nom]
  })

  it('l\'icone porte les couleurs du theme (rig-dessin-barre) et son ombre (rig-dessin-haut) ; inconnu = feuille', () => {
    const { container } = render(<><IconeHaut cle="Jarvitel" classe="rig-jarvitel__etoile" /><IconeHaut cle="inconnu" /></>)
    const [jarvitel, inconnu] = [...container.querySelectorAll('svg')]
    expect(jarvitel!.getAttribute('class')).toBe('rig-dessin-barre rig-dessin-haut rig-jarvitel__etoile')
    expect(inconnu!.dataset.dessin).toBe('feuille')
    const css = render(<StyleDessinsBarre />).container.querySelector('style')!.textContent!
    for (const nom of ['--na-metal-1:', '--na-metal-3:', '--na-relancer:']) expect(css, nom).toContain(nom)
    // Les onglets aussi : le lisere du dock les entoure avec les metaux du theme (conv-3025).
    expect(css.startsWith('.rig-matieres,.rig-dessin-barre,.rig-vonglet,.rig-vue{')).toBe(true)
  })

  it('dans un autre jeu, un onglet montre l\'image de son bouton ; la maison et Jarvitel, leur dessin dans ses matieres', async () => {
    const { dataset } = document.documentElement
    // Un jeu qui garde ses couleurs : son image se montre sans etre peinte (jsdom ne peint pas).
    dataset.rigIcones = 'vives'
    try {
      const { container } = render(<><StyleDessinsBarre /><IconeHaut cle="DCA" /><IconeHaut cle="inconnu" /><IconeHaut cle="Accueil" /><IconeHaut cle="Jarvitel" /></>)
      expect([...container.querySelectorAll('img')].map((i) => [i.getAttribute('src'), i.className])).toEqual([
        ['objets/vives/dca.webp', 'rig-dessin-barre rig-dessin-haut'], ['objets/vives/feuille.webp', 'rig-dessin-barre rig-dessin-haut'],
      ])
      expect([...container.querySelectorAll<SVGElement>('svg[data-dessin]')].map((s) => s.dataset.dessin)).toEqual(['Accueil', 'Jarvitel'])
      expect(container.querySelector('style')!.textContent).toContain(`--objet-bord:${matieresDe(jeuDe('vives'), 'clair', true).tons.bord}`)
      await act(async () => { dataset.rigIcones = 'or' })
      expect(container.querySelectorAll('img')).toHaveLength(0)
      expect([...container.querySelectorAll<SVGElement>('svg[data-dessin]')].map((s) => s.dataset.dessin)).toEqual(['DCA', 'feuille', 'Accueil', 'Jarvitel'])
    } finally { delete dataset.rigIcones }
  })

  it('un onglet prend le dessin du bouton qui range son operation, ou celui de son domaine regroupe', () => {
    expect(cleOnglet({ titre: 'DCA', teinte: 'rcs' })).toBe('DCA')
    expect(cleOnglet({ titre: 'Tarifs', teinte: 'compta' })).toBe('compta')
    expect(cleOnglet({ titre: 'Inconnu', teinte: 'autre' })).toBe('feuille')
  })
})
