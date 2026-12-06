// LE LOGO DU MENU (« 3 · Médaillon vertical », /draft conv-2394, 06/12/2026) :
// grand cachet cramoisi à double anneau perlé (wwwroot/logo/seal.svg) empilé au-dessus de
// « — SEAL — » en Georgia capitales espacées, le cachet seul sur le rail réduit.
// Clic sur le logo -> retour à l'accueil (et vide la recherche) ; survol de l'en-tête ->
// révèle la pastille discrète pour replier/déplier le menu en rail.

import { readFileSync } from 'node:fs'
import { join } from 'node:path'
import { cleanup, fireEvent, render } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { Menu } from './Menu'
import type { MenuVue } from './types'

afterEach(cleanup)

const menuVide: MenuVue = { favorisOuverts: false, favoris: [], moments: [], ecrans: [] }
const wwwroot = join(import.meta.dirname, '../../../wwwroot')
const feuille = readFileSync(join(wwwroot, 'rig-accueil.css'), 'utf8')

function marque(conteneur: HTMLElement): HTMLButtonElement {
  const m = conteneur.querySelector<HTMLButtonElement>('.rig-menu__entete button.rig-menu__marque')
  if (!m) throw new Error('bouton logo absent de l\'en-tete du menu')
  return m
}

/** Le corps de la regle CSS dont le selecteur est exactement `selecteur`. */
function regle(selecteur: string): string {
  const m = new RegExp(`(?:^|\\n)${selecteur.replace(/[.-]/g, '\\$&')}\\s*\\{([^}]*)\\}`).exec(feuille)
  if (!m) throw new Error(`regle ${selecteur} absente de rig-accueil.css`)
  return m[1]!
}

describe('Menu : le logo Seal (« 3 · Médaillon vertical »)', () => {
  it('empile le cachet double anneau et « — SEAL — » en capitales espacées entre deux filets', () => {
    const { container } = render(<Menu menu={menuVide} reduit={false} geste={() => {}} />)
    const bouton = marque(container)
    const sceau = bouton.querySelector<HTMLImageElement>('img.rig-menu__sceau')
    expect(sceau?.getAttribute('src')).toBe('logo/seal.svg')
    expect(sceau?.getAttribute('alt')).toBe('')
    const svg = readFileSync(join(wwwroot, 'logo/seal.svg'), 'utf8')
    expect(svg).toContain('<path d="M94.91 50C95.35,53.04')
    expect(svg).toContain('stroke-dasharray="2.4 2.8"')
    expect(svg).toContain('#f6e7c8')
    const ligneTitre = bouton.querySelector('.rig-menu__titre-marque')
    expect(ligneTitre?.querySelectorAll('.rig-menu__trait')).toHaveLength(2)
    expect(ligneTitre?.querySelector('.rig-menu__nom')?.textContent).toBe('SEAL')
  })

  it('ne garde que le cachet (nomme pour l\'accessibilite) sur le rail reduit', () => {
    const { container } = render(<Menu menu={menuVide} reduit={true} geste={() => {}} />)
    const sceau = marque(container).querySelector<HTMLImageElement>('img.rig-menu__sceau')
    expect(sceau?.getAttribute('src')).toBe('logo/seal.svg')
    expect(sceau?.getAttribute('alt')).toBe('Seal')
    expect(marque(container).querySelector('.rig-menu__titre-marque')).toBeNull()
    expect(marque(container).querySelector('.rig-menu__nom')).toBeNull()
  })

  it('clic sur le logo vide la recherche du menu et rappelle surAccueil', () => {
    const surAccueil = vi.fn()
    const { container } = render(<Menu menu={menuVide} reduit={false} geste={() => {}} surAccueil={surAccueil} />)
    const saisie = container.querySelector<HTMLInputElement>('.rig-menu__cherche input')!
    fireEvent.change(saisie, { target: { value: 'dca' } })
    expect(saisie.value).toBe('dca')
    fireEvent.click(marque(container))
    expect(saisie.value).toBe('')
    expect(surAccueil).toHaveBeenCalledTimes(1)
  })

  it('porte la pastille de repli masquee au repos et revelee au survol ; son clic bascule le rail', () => {
    const geste = vi.fn()
    const { container, rerender } = render(<Menu menu={menuVide} reduit={false} geste={geste} />)
    const repli = container.querySelector<HTMLButtonElement>('.rig-menu__entete .rig-menu__replier')!
    expect(repli).not.toBeNull()
    expect(repli.title).toBe('Replier le menu en rail')
    fireEvent.click(repli)
    expect(geste).toHaveBeenCalledWith('menu')

    rerender(<Menu menu={menuVide} reduit={true} geste={geste} />)
    expect(container.querySelector<HTMLButtonElement>('.rig-menu__replier')!.title).toBe('Déplier le menu')

    const styleRepli = regle('.rig-menu__replier')
    expect(styleRepli).toMatch(/opacity\s*:\s*0\b/)
    expect(feuille).toMatch(/\.rig-menu__entete:hover\s+\.rig-menu__replier[\s\S]*?opacity\s*:\s*1\b/)
  })

  it('style le medaillon vertical en Georgia capitales espacees et filets a la teinte d\'accent (rig-accueil.css)', () => {
    const identite = regle('.rig-menu__identite')
    expect(identite).toMatch(/flex-direction\s*:\s*column/)
    const nom = regle('.rig-menu__nom')
    expect(nom).toMatch(/color\s*:\s*var\(--rig-texte\)/)
    expect(nom).toMatch(/Georgia\s*,\s*serif/)
    expect(nom).toMatch(/text-transform\s*:\s*uppercase/)
    const trait = regle('.rig-menu__trait')
    expect(trait).toMatch(/background\s*:\s*var\(--rig-or\)/)
  })

  it('centre le logo dans la barre gauche et n\'a plus l\'ancien filet brillant dessous (rig-accueil.css)', () => {
    for (const reduit of [false, true]) {
      const { container, unmount } = render(<Menu menu={menuVide} reduit={reduit} geste={() => {}} />)
      expect(container.querySelector('.rig-menu__filet-marque')).toBeNull()
      expect(marque(container).className).toBe('rig-menu__marque')
      unmount()
    }
    const entete = regle('.rig-menu__entete')
    expect(entete).toMatch(/justify-content\s*:\s*center\b/)
    expect(feuille).not.toMatch(/rig-menu__filet-marque/)
    expect(feuille).not.toMatch(/rig-marque-court/)
  })
})
