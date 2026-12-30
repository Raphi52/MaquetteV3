// LE CHOIX PRES DE L'ACTION (lot 10 du plan-502d009e, 30/12/2026, « État d'endettement ») : edite du premier coup avec toutes les inscriptions, le choix et l'avis
// se lisent hors des « Filtres », l'ecran vide invite a chercher. Jumeau : une file sans ce choix garde ses saisies dans le panneau.

import { afterEach, describe, expect, it } from 'vitest'
import { cleanup, fireEvent, render, waitFor } from '@testing-library/react'
import { EcranGenere, type VueLignesEcran } from '../EcranGenere'
import type { DescripteurEcranVue, LigneEcranVue } from '../../plan/types'
import { installerFauxPont, retirerFauxPont } from '../../test/faux-pont'

afterEach(() => { cleanup(); retirerFauxPont() })

const TOUTES = 'Toutes (sauf proxénétisme)', BAIL = 'Crédit-bail', PROXENETISME = 'Proxénétisme'
const invite = 'Cherchez un débiteur par son nom.', avis = 'Cet état n’est pas facturé.', titre = 'Inscriptions à porter sur l’état'
const file: DescripteurEcranVue = {
  code: 'PROC_TEST_ETAT', titre: 'État test', forme: 'File', sujet: 'débiteurs', recherche: 'Rechercher…', criteres: [], valider: 'Éditer', rang: 1,
  etats: [{ code: 'AFaire', libelle: 'Sans inscription', icone: 'a-traiter' }], groupes: ['Débiteurs'], marches: [], lignes: [], colonnes: [], sections: [],
  gestes: ['Éditer'], parametres: [TOUTES, BAIL, PROXENETISME].map((libelle) => ({ libelle, type: 'Case' as const, options: [] })),
}
const avecChoix: DescripteurEcranVue = { ...file, invite, choixDeLAction: { titre, avis, parDefaut: TOUTES, horsDefaut: [PROXENETISME] } }
const debiteur: LigneEcranVue = { nom: 'HYDRO', precisions: 'SIREN 1', groupe: 'Débiteurs', etat: 'AFaire', faites: [], id: 'D1' }
const vue = (lignes: LigneEcranVue[], cherchees: string[] = []): VueLignesEcran => ({ mode: 'base', message: null, greffe: '3801', lignes, exemples: [], cherchees, recherche: true, criteresCherches: [] })
const poser = (ouverture: LigneEcranVue[] = []) => installerFauxPont({
  'EcranGenere.Lignes': () => vue(ouverture), 'EcranGenere.Chercher': () => vue([debiteur], ['Débiteurs']),
  'EcranGenere.Agir': () => ({ mode: 'ecrit', message: 'fait', demande: null, operations: [], ids: [], erreurs: [] }),
})
const boite = (c: HTMLElement, libelle: string) => c.querySelector<HTMLInputElement>(`input[type="checkbox"][aria-label="${libelle}"]`)!

describe('Le choix près de l’action', () => {
  it('l’écran invite à chercher, le choix et l’avis se lisent hors des filtres, et l’action part du premier coup avec toutes les inscriptions', async () => {
    const pont = poser()
    const { container, findByText, findByRole } = render(<EcranGenere descripteur={avecChoix} />)
    await findByText(invite)
    expect(container.querySelector('aside.rig-criteres')).toBeNull()
    expect(container.querySelector('.rig-eg-choix')!.textContent).toContain(titre)
    expect(container.querySelector('.rig-eg-choix')!.textContent).toContain(avis)
    expect(boite(container, TOUTES).checked).toBe(true)
    fireEvent.change(container.querySelector('input[placeholder="Rechercher…"]')!, { target: { value: 'hydro' } })
    await findByText('HYDRO')
    fireEvent.click(container.querySelector('tbody tr input[type="checkbox"]')!)
    fireEvent.click(await findByRole('button', { name: 'Éditer' }))
    await waitFor(() => expect(JSON.stringify(pont.appels.mock.calls)).toContain(`"${TOUTES}":"oui"`))
  })

  it('un type coché remplace « toutes », le décocher la rétablit ; le proxénétisme s’ajoute ; « toutes » se décoche', async () => {
    poser()
    const { container, findByText } = render(<EcranGenere descripteur={avecChoix} />)
    await findByText(invite)
    const coches = () => [TOUTES, BAIL, PROXENETISME].map((l) => boite(container, l).checked)
    fireEvent.click(boite(container, BAIL))
    expect(coches()).toEqual([false, true, false])
    fireEvent.click(boite(container, BAIL))
    expect(coches()).toEqual([true, false, false])
    fireEvent.click(boite(container, PROXENETISME))
    expect(coches()).toEqual([true, false, true])
    fireEvent.click(boite(container, TOUTES))
    expect(coches()).toEqual([false, false, true])
    fireEvent.click(boite(container, BAIL))
    fireEvent.click(boite(container, TOUTES))
    expect(coches()).toEqual([true, false, true])
  })

  it('jumeau : sans ce choix, les saisies restent dans leur panneau, aucune n’est cochée d’office', async () => {
    poser([debiteur])
    const { container, findByText } = render(<EcranGenere descripteur={file} />)
    await findByText('HYDRO')
    expect(container.querySelector('.rig-eg-choix')).toBeNull()
    expect(container.querySelector('aside.rig-criteres')).not.toBeNull()
    expect(boite(container, TOUTES).checked).toBe(false)
  })
})
