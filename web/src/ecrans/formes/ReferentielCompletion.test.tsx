// « COMPLÉTER » un champ d'une ligne neuve (lot 21 du plan-0b5d53ce, 07/12/2026 ; frmClient.frm, cmdCompleteCompte) : le bouton ne vaut que pour
// un champ marqué completable ; il demande à l'écrivain la valeur à partir de ce qui est tapé (EcranGenere.Completer). La valeur rendue entre dans
// le champ ; un refus met CE champ en rouge avec son motif, sans rien écrire.

import { afterEach, describe, expect, it } from 'vitest'
import { cleanup, fireEvent, render, waitFor } from '@testing-library/react'
import { EcranGenere, type VueLignesEcran } from '../EcranGenere'
import type { DescripteurEcranVue, LigneEcranVue } from '../../plan/types'
import { installerFauxPont, retirerFauxPont } from '../../test/faux-pont'

afterEach(() => { cleanup(); retirerFauxPont() })

const descripteur: DescripteurEcranVue = {
  code: 'PROC_TEST_CPT', titre: 'Clients test', forme: 'Referentiel', sujet: 'clients', recherche: 'Rechercher…', criteres: [],
  valider: 'Valider', rang: 1,
  etats: [{ code: 'AFaire', libelle: 'À saisir', icone: 'a-traiter' }, { code: 'EnCours', libelle: 'Daté', icone: 'saisie-manuelle' }],
  groupes: ['Standard'], marches: [], parametres: [], gestes: [], lignes: [], sections: [],
  colonnes: [
    { libelle: 'Abrégé', type: 'Texte', options: [] },
    { libelle: 'N° de compte', type: 'Texte', options: [], completable: true },
  ],
}
const ligne: LigneEcranVue = { nom: 'ALPHA', precisions: 'compte 41100001', groupe: 'Standard', etat: 'EnCours', faites: [], id: 'C-1',
  valeurs: ['ALPHA', '41100001'] }
const base = (): VueLignesEcran => ({ mode: 'base', message: null, greffe: '3801', lignes: [ligne], exemples: [] })

const bouton = (c: HTMLElement, texte: string) => [...c.querySelectorAll('button')].find((b) => b.textContent?.startsWith(texte))
const cellules = (c: HTMLElement) => [...c.querySelectorAll('tr.rig-eg-ligne--edition input[type=text]')].map((i) => i as HTMLInputElement)

async function ouvrirLigneNeuve(reponseCompletion: () => unknown) {
  const pont = installerFauxPont({ 'EcranGenere.Lignes': base, 'EcranGenere.Completer': reponseCompletion })
  const { container } = render(<EcranGenere descripteur={descripteur} />)
  await waitFor(() => expect(container.querySelector('tbody tr')).not.toBeNull())
  fireEvent.click(bouton(container, 'Ajouter')!)
  return { container, pont }
}

describe('Compléter : le numéro de compte d un client neuf', () => {
  it('le bouton rend la valeur de l écrivain dans le champ, à partir de ce qui est tapé', async () => {
    const { container, pont } = await ouvrirLigneNeuve(() => ({ valeur: '41100111', motif: null }))
    fireEvent.change(cellules(container)[1]!, { target: { value: '4110' } })
    fireEvent.click(bouton(container, 'Compléter')!)
    await waitFor(() => expect(cellules(container)[1]!.value).toBe('41100111'))
    expect(pont.appels).toHaveBeenCalledWith('EcranGenere.Completer', 'PROC_TEST_CPT', 'N° de compte', '4110')
  })

  it('un refus met CE champ en rouge avec son motif, et laisse la saisie telle quelle', async () => {
    const motif = 'Le compte « X » n’est pas un numéro : le numéro suivant ne se calcule pas.'
    const { container } = await ouvrirLigneNeuve(() => ({ valeur: null, motif }))
    fireEvent.change(cellules(container)[1]!, { target: { value: '4110' } })
    fireEvent.click(bouton(container, 'Compléter')!)
    await waitFor(() => expect(cellules(container)[1]!.getAttribute('aria-invalid')).toBe('true'))
    expect(cellules(container)[1]!.getAttribute('title')).toBe(motif)
    expect(cellules(container)[1]!.value).toBe('4110')
    expect(cellules(container)[0]!.getAttribute('aria-invalid')).toBeNull()
  })

  it('seul le champ marqué completable a un bouton « Compléter » : le numéro de compte, pas l abrégé', async () => {
    const { container } = await ouvrirLigneNeuve(() => ({ valeur: null, motif: null }))
    const completer = [...container.querySelectorAll('button')].filter((b) => b.textContent === 'Compléter')
    expect(completer.length).toBe(1)
    expect(completer[0]!.closest('td')!.querySelector('input')!.getAttribute('aria-label')).toBe('N° de compte')
  })
})
