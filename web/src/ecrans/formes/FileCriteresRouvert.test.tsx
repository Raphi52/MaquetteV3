// UN REFUS AVEC DES CHAMPS ROUGES ROUVRE LE PANNEAU « CRITERES » d'une File (lot 41 du plan-0b5d53ce, 09/12/2026) : le panneau est replie
// par defaut pour la session (ListeModerne.tsx) ; les saisies de l'action y vivent, l'agent ne voyait pas son champ rouge (defaut releve par
// le lot 27, « Saisir l'audience » sans cabinet de PROC_INTEGCREANCE). Un refus SANS champ (ligne rouge) ne touche pas au panneau.

import { afterEach, beforeEach, describe, expect, it } from 'vitest'
import { cleanup, fireEvent, render, waitFor } from '@testing-library/react'
import { EcranGenere } from '../EcranGenere'
import { oublierRepliCriteres } from '../../composants/ListeModerne'
import type { ChampEcranVue, DescripteurEcranVue, LigneEcranVue } from '../../plan/types'
import { installerFauxPont, retirerFauxPont } from '../../test/faux-pont'

beforeEach(() => { oublierRepliCriteres() })
afterEach(() => { cleanup(); retirerFauxPont(); oublierRepliCriteres() })

const champ = (libelle: string): ChampEcranVue => ({ libelle, type: 'Texte', options: [] })
const integration: DescripteurEcranVue = {
  code: 'PROC_INTEGCREANCE', titre: 'Intégrer des créances', forme: 'File', sujet: 'créances', recherche: 'Rechercher…', criteres: [],
  valider: 'Saisir l’audience', gestes: ['Saisir l’audience'], rang: 1,
  etats: [{ code: 'AFaire', libelle: 'À traiter', icone: 'a-traiter' }],
  groupes: ['À intégrer'], marches: [], sections: [], colonnes: [], lignes: [], parametres: [champ('Cabinet')],
}
const ligne: LigneEcranVue = { nom: 'CREANCE 1', precisions: '', groupe: 'À intégrer', etat: 'AFaire', faites: [], id: 'creance:1' }
const bouton = (c: HTMLElement, texte: string) => [...c.querySelectorAll('button')].find((b) => b.textContent === texte)!
const replie = (c: HTMLElement) => c.querySelector('section.rig-lm')!.classList.contains('rig-lm--criteres-replies')

async function saisirAudience(reponse: unknown) {
  const pont = installerFauxPont({
    'EcranGenere.Lignes': () => ({ mode: 'base', message: null, greffe: '9201', lignes: [ligne], exemples: [] }),
    'EcranGenere.Geste': () => reponse,
  })
  const { container } = render(<EcranGenere descripteur={integration} />)
  await waitFor(() => expect(container.querySelector('tbody input[type="checkbox"]')).not.toBeNull())
  expect(replie(container)).toBe(true)
  fireEvent.click(container.querySelector('tbody input[type="checkbox"]')!)
  fireEvent.click(bouton(container, 'Saisir l’audience'))
  await waitFor(() => expect(pont.appels.mock.calls.filter((x) => x[0] === 'EcranGenere.Geste')).toHaveLength(1))
  return container
}

describe('File : un refus avec un champ rouge ouvre le panneau', () => {
  it('« Cabinet » refusé : le panneau s’ouvre, « Cabinet » est en rouge avec son message', async () => {
    const c = await saisirAudience({ fait: false, message: 'Cabinet inconnu', sansEcrivain: false, ids: [],
      erreurs: [{ champ: 'Cabinet', message: 'Cabinet inconnu' }] })
    await waitFor(() => expect(replie(c)).toBe(false))
    expect(c.querySelector('input[aria-label="Cabinet"]')!.getAttribute('aria-invalid')).toBe('true')
  })

  it('jumeau : un refus sans champ (ligne rouge) laisse le panneau replié', async () => {
    const c = await saisirAudience({ fait: false, message: 'Refusée', sansEcrivain: false, ids: [],
      erreurs: [{ id: 'creance:1', message: 'Refusée' }] })
    await waitFor(() => expect(c.textContent).toContain('Refusée'))
    expect(replie(c)).toBe(true)
  })
})
