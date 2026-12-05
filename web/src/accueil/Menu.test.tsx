// LE LOGO DU MENU (Seal, conv-2376, 05/12/2026 ; filet « Filet fantome », /draft conv-2323) :
// le cachet bordeaux (wwwroot/logo/seal.svg) et le nom « Seal » en Georgia gras en tete du
// menu, le cachet seul sur le rail reduit, et dessous un filet anime TOUJOURS la (03/12/2026).

import { readFileSync } from 'node:fs'
import { join } from 'node:path'
import { render } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import { Menu } from './Menu'
import type { MenuVue } from './types'

const menuVide: MenuVue = { favorisOuverts: false, favoris: [], moments: [], ecrans: [] }
const wwwroot = join(import.meta.dirname, '../../../wwwroot')
const feuille = readFileSync(join(wwwroot, 'rig-accueil.css'), 'utf8')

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

describe('Menu : le logo Seal', () => {
  it('porte le cachet bordeaux et le nom « Seal » en tete du menu, seul : plus de bouton de repli (retire le 03/12/2026)', () => {
    const { container } = render(<Menu menu={menuVide} reduit={false} geste={() => {}} />)
    const sceau = marque(container).querySelector<HTMLImageElement>('img.rig-menu__sceau')
    expect(sceau?.getAttribute('src')).toBe('logo/seal.svg')
    expect(sceau?.getAttribute('alt')).toBe('')
    const svg = readFileSync(join(wwwroot, 'logo/seal.svg'), 'utf8')
    expect(svg).toContain('<path d="M94.91 50C95.35,53.04')
    expect(svg).toContain('#6b1420')
    expect(marque(container).querySelector('.rig-menu__nom')?.textContent).toBe('Seal')
    expect(marque(container).nextElementSibling).toBeNull()
    expect(container.querySelector('.rig-menu__replier')).toBeNull()
  })

  it('ne garde que le cachet (nomme pour l\'accessibilite) sur le rail reduit', () => {
    const { container } = render(<Menu menu={menuVide} reduit={true} geste={() => {}} />)
    const sceau = marque(container).querySelector<HTMLImageElement>('img.rig-menu__sceau')
    expect(sceau?.getAttribute('src')).toBe('logo/seal.svg')
    expect(sceau?.getAttribute('alt')).toBe('Seal')
    expect(marque(container).querySelector('.rig-menu__nom')).toBeNull()
  })

  it('ecrit « Seal » en Georgia gras a la couleur du texte du rail (rig-accueil.css)', () => {
    const nom = regle('.rig-menu__nom')
    expect(nom).toMatch(/color\s*:\s*var\(--rig-texte\)/)
    expect(nom).toMatch(/Georgia\s*,\s*serif/)
  })

  it('pose le filet sous le logo, deplie comme reduit, sans etat a attendre', () => {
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
