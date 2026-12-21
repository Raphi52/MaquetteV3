// LES ICONES DE LA BARRE DU HAUT (conv-3004) : chaque bouton de la barre du bas a son objet en petit, lisible a 20 px
// parce que le papier clair et l'or y dominent ; la maison et Jarvitel ont le leur.

import { cleanup, render } from '@testing-library/react'
import { afterEach, describe, expect, it } from 'vitest'
import { DESSINS_DOCK } from './illustrationsDock'
import { StyleDessinsBarre } from '../../ecrans/commandesWeb/Illustrations'
import { cleOnglet, DESSINS_HAUT, IconeHaut } from './illustrationsBarre'

afterEach(cleanup)

describe('IconeHaut : la barre du haut', () => {
  it('chaque bouton de la barre du bas a son objet en haut, la maison et Jarvitel aussi, tous distincts', () => {
    const cles = [...Object.keys(DESSINS_DOCK), 'Accueil', 'Jarvitel']
    expect(cles.filter((c) => !DESSINS_HAUT[c])).toEqual([])
    const traces = cles.map((c) => render(<IconeHaut cle={c} />).container.innerHTML)
    expect(new Set(traces).size).toBe(cles.length)
  })

  it('chaque dessin est clair et dore : papier ou or en aplat, encre au trait, aucune couleur en dur', () => {
    for (const cle of Object.keys(DESSINS_HAUT)) {
      const html = render(<IconeHaut cle={cle} />).container.innerHTML
      expect(html, cle).toContain('fill="var(--na-metal-3)"')
      expect(html, cle).toMatch(/fill="var\(--na-(papier|metal-3)\)"/)
      expect(html, cle).toContain('var(--na-encre)')
      expect(html, `${cle} : la laque sombre n'a pas sa place a 20 px`).not.toContain('var(--na-laque)')
      expect(html, cle).not.toMatch(/#[0-9a-f]{3,6}\b|rgb\(\d/i)
      cleanup()
    }
  })

  it('l\'icone porte les couleurs du theme (rig-dessin-barre) et sa lueur (rig-dessin-haut) ; inconnu = feuille', () => {
    const { container } = render(<><IconeHaut cle="Jarvitel" classe="rig-jarvitel__etoile" /><IconeHaut cle="inconnu" /></>)
    const [jarvitel, inconnu] = [...container.querySelectorAll('svg')]
    expect(jarvitel!.getAttribute('class')).toBe('rig-dessin-barre rig-dessin-haut rig-jarvitel__etoile')
    expect(inconnu!.dataset.dessin).toBe('feuille')
    const css = render(<StyleDessinsBarre />).container.querySelector('style')!.textContent!
    for (const nom of ['--na-metal-3:', '--na-encre:', '--na-papier:']) expect(css, nom).toContain(nom)
    // Les onglets aussi : le lisere du dock les entoure avec les metaux du theme (conv-3025).
    expect(css.startsWith('.rig-dessin-barre,.rig-vonglet{')).toBe(true)
  })

  it('un onglet prend le dessin du bouton qui range son operation, ou celui de son domaine regroupe', () => {
    expect(cleOnglet({ titre: 'DCA', teinte: 'rcs' })).toBe('DCA')
    expect(cleOnglet({ titre: 'Tarifs', teinte: 'compta' })).toBe('compta')
    expect(cleOnglet({ titre: 'Inconnu', teinte: 'autre' })).toBe('feuille')
  })
})
