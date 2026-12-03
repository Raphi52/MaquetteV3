// LE LOGO DU MENU (« Filet fantome », /draft conv-2323, 03/12/2026) : le nom NeoRIG en tete du
// menu, « N » seul sur le rail, et un filet qui n'apparait que pendant un chargement -- tant
// qu'un appel au C# attend sa reponse (web/src/pont.ts). Le faux pont joue le vrai transport.

import { act, render } from '@testing-library/react'
import { afterEach, describe, expect, it } from 'vitest'
import { appeler } from '../pont'
import { installerFauxPont, retirerFauxPont } from '../test/faux-pont'
import { Menu } from './Menu'
import type { MenuVue } from './types'

afterEach(retirerFauxPont)

const menuVide: MenuVue = { favorisOuverts: false, favoris: [], moments: [] }

function marque(conteneur: HTMLElement): Element {
  const m = conteneur.querySelector('.rig-menu__entete .rig-menu__marque')
  if (!m) throw new Error('logo absent de l\'en-tete du menu')
  return m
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

  it('n\'allume le filet que tant qu\'un appel au C# attend sa reponse', async () => {
    let repondre: (valeur: unknown) => void = () => {}
    installerFauxPont({ 'Racine.Lent': () => new Promise((r) => { repondre = r }) })
    const { container } = render(<Menu menu={menuVide} reduit={false} geste={() => {}} />)
    expect(marque(container).querySelector('.rig-menu__filet-marque')).not.toBeNull()
    expect(marque(container).classList.contains('rig-menu__marque--charge')).toBe(false)

    let appel: Promise<unknown> = Promise.resolve()
    act(() => { appel = appeler('Racine.Lent') })
    expect(marque(container).classList.contains('rig-menu__marque--charge')).toBe(true)

    await act(async () => { repondre('fini'); await appel })
    expect(marque(container).classList.contains('rig-menu__marque--charge')).toBe(false)
  })

  it('eteint aussi le filet quand le C# rend une erreur', async () => {
    installerFauxPont({ 'Racine.Casse': () => Promise.reject(new Error('boum')) })
    const { container } = render(<Menu menu={menuVide} reduit={false} geste={() => {}} />)
    await act(async () => { await appeler('Racine.Casse').catch(() => {}) })
    expect(marque(container).classList.contains('rig-menu__marque--charge')).toBe(false)
  })
})
