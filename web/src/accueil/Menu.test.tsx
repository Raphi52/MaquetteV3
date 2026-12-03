// LE LOGO DU MENU (« Filet fantome », /draft conv-2323, 03/12/2026) : le nom NeoRIG en tete du
// menu, « N » seul sur le rail, et dessous un filet anime TOUJOURS la. D'abord reserve aux
// chargements, il ne se voyait qu'une fois : l'utilisateur l'a voulu permanent (03/12/2026).

import { readFileSync } from 'node:fs'
import { join } from 'node:path'
import { render } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import { Menu } from './Menu'
import type { MenuVue } from './types'

const menuVide: MenuVue = { favorisOuverts: false, favoris: [], moments: [], ecrans: [] }
const feuille = readFileSync(join(import.meta.dirname, '../../../wwwroot/rig-accueil.css'), 'utf8')

function marque(conteneur: HTMLElement): Element {
  const m = conteneur.querySelector('.rig-menu__entete .rig-menu__marque')
  if (!m) throw new Error('logo absent de l\'en-tete du menu')
  return m
}

/** Le corps de la regle CSS dont le selecteur est exactement `selecteur`. */
function regle(selecteur: string): string {
  const m = new RegExp(`(?:^|\\n)${selecteur.replace(/[.-]/g, '\\$&')}\\s*\\{([^}]*)\\}`).exec(feuille)
  if (!m) throw new Error(`regle ${selecteur} absente de rig-accueil.css`)
  return m[1]!
}

describe('Menu : le logo NeoRIG', () => {
  it('porte le nom en tete du menu, seul : plus de bouton de repli (retire le 03/12/2026)', () => {
    const { container } = render(<Menu menu={menuVide} reduit={false} geste={() => {}} />)
    expect(marque(container).querySelector('.rig-menu__nom')?.textContent).toBe('NéoRIG')
    expect(marque(container).nextElementSibling).toBeNull()
    expect(container.querySelector('.rig-menu__replier')).toBeNull()
  })

  it('ne garde que le N sur le rail reduit', () => {
    const { container } = render(<Menu menu={menuVide} reduit={true} geste={() => {}} />)
    expect(marque(container).querySelector('.rig-menu__nom')?.textContent).toBe('N')
  })

  it('pose le filet sous le nom, deplie comme reduit, sans etat a attendre', () => {
    for (const reduit of [false, true]) {
      const { container, unmount } = render(<Menu menu={menuVide} reduit={reduit} geste={() => {}} />)
      expect(marque(container).lastElementChild?.className).toBe('rig-menu__filet-marque')
      expect(marque(container).className).toBe('rig-menu__marque')
      unmount()
    }
  })

  it('le filet est TOUJOURS visible et son reflet court en boucle (rig-accueil.css)', () => {
    const filet = regle('.rig-menu__filet-marque')
    expect(filet).not.toMatch(/opacity\s*:\s*0\b/)
    expect(filet).toMatch(/animation\s*:\s*rig-marque-court\b[^;]*\binfinite\b/)
    expect(feuille).not.toMatch(/rig-menu__marque--charge/)
  })
})
