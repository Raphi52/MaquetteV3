import { afterEach, expect, it, vi } from 'vitest'
import { cleanup, fireEvent, render, screen } from '@testing-library/react'
import { ThemeRig } from '../composants/ThemeRig'
import { oublierRepliCriteres } from '../composants/ListeModerne'
import { contexteDossier } from '../test/dossier'
import { installerFauxPont, retirerFauxPont } from '../test/faux-pont'
import type { MatierePanneaux } from '../accueil/types'
import type { ProcVue } from './types'
import { Procedure } from './Procedure'

afterEach(() => {
  cleanup()
  retirerFauxPont()
  oublierRepliCriteres()
  document.documentElement.removeAttribute('data-rig-theme')
  document.documentElement.removeAttribute('data-rig-panneaux')
})

it('Demandes garde ses zones, ses filtres et sa saisie quand on change les panneaux depuis un autre onglet', async () => {
  const proc: ProcVue = {
    code: 'PROC_DEMANDE', libelle: 'Demandes',
    ecran: { valides: [], cleOuverture: '', sirenDemande: null, lot: null, motif: null, recherche: null,
      descripteur: null, dossier: contexteDossier() },
  }
  const pont = installerFauxPont({
    'EcranDemandes.Trouver': () => ({ traitements: [], libellesTraitements: [], etats: [], lignes: [], total: 0, mode: 'demo' }),
  })
  const plan = vi.fn()
  const vue = (panneaux: MatierePanneaux, cachee = false) => <>
    <ThemeRig theme="porcelaine" panneaux={panneaux} />
    <Procedure proc={proc} plan={plan} cachee={cachee} />
  </>
  const { container, rerender } = render(vue('theme'))
  await screen.findByRole('note')
  const corps = container.querySelector('.rig-proc > .rig-proc__corps')!
  const liste = corps.querySelector(':scope > .rig-lm.rig-panneau')!
  expect(corps.querySelector(':scope > .rig-criteres.rig-panneau')).toBeTruthy()
  expect(liste).toBeTruthy()
  // La recherche et les resultats laissent voir la peinture dans l'intervalle, sans un verre commun dessous.
  expect(liste.classList.contains('rig-panneau--groupe')).toBe(true)
  expect(liste.querySelector(':scope > .rig-lm-tete')).toBeTruthy()
  expect(corps.querySelectorAll('.rig-panneau')).toHaveLength(2)
  expect(screen.getByRole('note').closest('.rig-panneau')).toBe(liste)
  expect(liste.classList.contains('rig-lm--criteres-replies')).toBe(true)
  const filtres = screen.getByRole('button', { name: /Filtres/ })
  fireEvent.click(filtres)
  expect(liste.classList.contains('rig-lm--filtres')).toBe(true)
  const champ = screen.getByPlaceholderText('Aller a une demande…')
  fireEvent.change(champ, { target: { value: 'test' } })
  const lectures = pont.appels.mock.calls.length
  for (const mode of ['clair', 'sombre', 'verre', 'theme'] as const) {
    rerender(vue(mode, true))
    expect(container.querySelector('.rig-proc')?.getAttribute('aria-hidden')).toBe('true')
    rerender(vue(mode))
    expect(document.documentElement.dataset.rigPanneaux).toBe(mode)
    expect(screen.getByDisplayValue('test')).toBe(champ)
    expect(liste.classList.contains('rig-lm--filtres')).toBe(true)
  }
  expect(pont.appels.mock.calls).toHaveLength(lectures)
  fireEvent.click(filtres)
  expect(liste.classList.contains('rig-lm--criteres-replies')).toBe(true)
  fireEvent.click(screen.getByTitle("Revenir a l'affaire"))
  expect(plan).toHaveBeenCalledWith('retourDossier')
})

it('base muette : « Réessayer » relit l’écran une fois la base revenue, et garde ce qui est tapé', async () => {
  const proc: ProcVue = {
    code: 'OUVERTURE_DOSSIER', libelle: 'Ouverture',
    ecran: { valides: [], cleOuverture: 'x', sirenDemande: null, lot: null, motif: null, recherche: null, descripteur: null, dossier: null },
  }
  let muette = true
  installerFauxPont({
    'EcranOuvertureDossier.Vue': () => muette
      ? { aujourdhui: '2026-12-26', ouverts: [], mode: 'erreur', message: 'La base du greffe 3801 ne répond pas pour l’instant.' }
      : { aujourdhui: '2026-12-26', ouverts: [], mode: 'serveur' },
  })
  render(<Procedure proc={proc} plan={vi.fn()} />)
  expect((await screen.findByRole('alert')).textContent).toContain('ne répond pas pour l’instant')
  fireEvent.change(screen.getByLabelText('N° SIREN'), { target: { value: '552100554' } })
  muette = false
  fireEvent.click(screen.getByRole('button', { name: 'Réessayer' }))
  await vi.waitFor(() => expect(screen.queryByRole('alert')).toBeNull())
  expect((screen.getByLabelText('N° SIREN') as HTMLInputElement).value).toBe('552100554')
})
