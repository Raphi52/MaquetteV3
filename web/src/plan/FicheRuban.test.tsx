import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { act, cleanup, fireEvent, render, screen, within } from '@testing-library/react'
import { FicheRuban, placeDeLaFiche } from './FicheRuban'
import type { ChampSommaireVue, GestePlan } from './types'

// LA FICHE A DROITE DU RUBAN (24/12/2026, conv-3132) : une procedure collective a quinze champs ; sur dix lignes, ils etiraient le ruban
// a 250 px (2023RJ0021, capture du bureau cache). Quatre lignes au plus ; au-dela, trois, et le reste sous « Fiche +8 ».

const LIBELLES = ['Type', 'SIREN', 'Dossier RCS', 'Type de procédure', 'Ouverture', 'Solution', 'Juge commissaire', 'Liquidateur', 'Adresse']
const champs = (n: number): ChampSommaireVue[] => LIBELLES.slice(0, n).map((libelle) => ({
  libelle, valeur: libelle === 'SIREN' ? '958 808 776' : `v ${libelle}`, mono: false, ...(libelle === 'Adresse' ? { ouvre: '1995B00907' } : {}),
}))

// jsdom ne met rien en page : deux puces par ligne, 24 px d'une ligne a la suivante, et un pixel d'ecart dans une ligne (deux polices).
beforeEach(() => Object.defineProperty(HTMLElement.prototype, 'offsetTop', { configurable: true, get(this: HTMLElement) {
  const rang = [...this.parentElement!.children].indexOf(this)
  return 100 + Math.floor(rang / 2) * 24 + rang % 2
} }))
afterEach(() => { cleanup(); delete (HTMLElement.prototype as { offsetTop?: number }).offsetTop })

function rendre(n: number, { mention = '', avisCopie = '' } = {}) {
  const plan = vi.fn<GestePlan>(), copier = vi.fn<(texte: string, quoi: string) => void>()
  const r = render(<FicheRuban sommaire={{ champs: champs(n), mention }} avisCopie={avisCopie} plan={plan} copier={copier} />)
  const libelles = (dans: Element | null) => [...dans?.querySelectorAll('.rig-vged__puce:not(.rig-vged__puce--rangee)') ?? []].map((p) => p.firstElementChild!.textContent)
  return { ...r, plan, copier, montrees: () => libelles(r.container.querySelector('.rig-vged__puces')), rangees: () => libelles(r.container.querySelector('details')) }
}

describe('La fiche a droite du ruban', () => {
  it('quatre lignes tiennent : tout est montre, sans menu ; la mention et l\'avis de copie suivent les puces', () => {
    const { container, montrees } = rendre(8, { mention: 'Radié', avisCopie: 'SIREN copie' })
    expect(montrees()).toEqual(LIBELLES.slice(0, 8))
    expect(container.querySelector('details')).toBeNull()
    expect(container.querySelector('.rig-vged__puces > .rig-vged__mention')!.textContent).toBe('Radié')
    expect(container.querySelector('.rig-vged__puces > .rig-vged__copie')).not.toBeNull()
  })

  it('une cinquieme ligne : trois lignes, le reste sous « Fiche +3 », aucun champ perdu ; la mention et l\'avis restent en vue', () => {
    const { container, montrees, rangees } = rendre(9, { mention: 'Radié', avisCopie: 'SIREN copie' })
    expect(montrees()).toEqual(LIBELLES.slice(0, 6))
    expect(rangees()).toEqual(LIBELLES.slice(6))
    expect(container.querySelector('summary')!.textContent).toBe('Fiche +3')
    expect(container.querySelector('summary')!.getAttribute('aria-label')).toBe('Fiche : 3 autres champs')
    // Les puces rangees gardent leur place (la mesure ne bouge pas), la hauteur s'arrete a la troisieme ligne : 3 x 24, moins l'ecart.
    expect(container.querySelector<HTMLElement>('.rig-vged__puces')!.style.height).toBe('68px')
    expect(container.querySelector('.rig-ruban__pied > .rig-vged__mention')!.textContent).toBe('Radié')
    expect(within(container.querySelector<HTMLElement>('.rig-ruban__pied')!).getByRole('status').textContent).toBe('SIREN copie')
  })

  it('un lien range ouvre encore son dossier, et referme le menu', () => {
    const { container, plan } = rendre(9)
    const menu = container.querySelector('details')!
    act(() => { menu.open = true; menu.dispatchEvent(new Event('toggle')) })
    fireEvent.click(within(menu).getByRole('button', { name: /Adresse/ }))
    expect(plan.mock.calls).toEqual([['ouvrirNumero', '1995B00907']])
    expect(menu.open).toBe(false)
  })

  it('la puce SIREN copie le numero', () => {
    const { copier } = rendre(2)
    fireEvent.click(screen.getByRole('button', { name: /SIREN/ }))
    expect(copier.mock.calls).toEqual([['958 808 776', 'SIREN']])
  })

  it('sans mise en page (vue cachee), tout est montre', () => {
    expect(placeDeLaFiche([0, 0, 0, 0, 0, 0])).toEqual({ montrees: 6, hauteur: null })
    expect(placeDeLaFiche([])).toEqual({ montrees: 0, hauteur: null })
  })
})
