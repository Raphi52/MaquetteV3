// Le REMPLACEMENT d'un refus (ResultatGeste.Remplacements, « Compléter » : frmClient.frm cmdCompleteCompte :2006) dans un Referentiel (lot 21
// du plan-0b5d53ce, 07/12/2026). Ecran vise : « Clients en compte » (PROC_GCLIENT) : un préfixe de numéro de compte tapé est refusé en rouge,
// et le refus pose le numéro proposé DANS la cellule, même si elle n'est pas vide ; la cellule reste en rouge, son message dit quoi vérifier.
// Jumeau : un refus sans remplacement laisse ce que l'agent a tapé.

import { afterEach, describe, expect, it } from 'vitest'
import { cleanup, fireEvent, render, waitFor } from '@testing-library/react'
import { EcranGenere, type VueLignesEcran } from '../EcranGenere'
import type { DescripteurEcranVue, LigneEcranVue } from '../../plan/types'
import { installerFauxPont, retirerFauxPont } from '../../test/faux-pont'

afterEach(() => { cleanup(); retirerFauxPont() })

const descripteur: DescripteurEcranVue = {
  code: 'PROC_TEST_COMPTE', titre: 'Clients test', forme: 'Referentiel', sujet: 'clients', recherche: 'Rechercher…', criteres: [],
  valider: 'Valider', rang: 1,
  etats: [{ code: 'AFaire', libelle: 'À saisir', icone: 'a-traiter' }, { code: 'EnCours', libelle: 'Daté', icone: 'saisie-manuelle' }],
  groupes: ['Standard'], marches: [], parametres: [], gestes: [], lignes: [], sections: [],
  colonnes: [{ libelle: 'N° de compte', type: 'Texte', options: [] }],
}
const ligne: LigneEcranVue = { nom: 'CLIENT', precisions: 'compte', groupe: 'Standard', etat: 'EnCours', faites: [], id: 'C-1', valeurs: ['41100100'] }
const base = (): VueLignesEcran => ({ mode: 'base', message: null, greffe: '3801', lignes: [ligne], exemples: [] })
const message = 'Numéro de compte incomplet : « 411 » (8 chiffres attendus). « Compléter » propose « 41100115 ». Vérifiez-le, puis Créer.'

const bouton = (c: HTMLElement, texte: string) => [...c.querySelectorAll('button')].find((b) => b.textContent?.startsWith(texte))
const cellules = (c: HTMLElement) => [...c.querySelectorAll('tr.rig-eg-ligne--edition input[type=text]')].map((i) => i as HTMLInputElement)

async function enregistrerRefuse(reponse: unknown) {
  installerFauxPont({ 'EcranGenere.Lignes': base, 'EcranGenere.Geste': () => reponse })
  const { container } = render(<EcranGenere descripteur={descripteur} />)
  await waitFor(() => expect(container.querySelector('tbody tr')).not.toBeNull())
  fireEvent.click(bouton(container, 'Ajouter')!)
  fireEvent.change(cellules(container)[0]!, { target: { value: '411' } })
  fireEvent.click(bouton(container, 'Enregistrer')!)
  return container
}

describe('Referentiel : un refus REMPLACE la valeur saisie (« Compléter »)', () => {
  it('le numéro proposé remplace le préfixe tapé, et la cellule reste en rouge avec son message', async () => {
    const c = await enregistrerRefuse({ fait: false, message, sansEcrivain: false, ids: [], erreurs: [{ champ: 'N° de compte', message }],
      remplacements: { 'N° de compte': '41100115' } })
    await waitFor(() => expect(cellules(c)[0]!.value).toBe('41100115'))
    expect(cellules(c)[0]!.getAttribute('aria-invalid')).toBe('true')
    // Le message se lit sous la cellule (aria-describedby), pas dans une bulle (repasse du lot 46).
    expect(c.querySelector(`#${CSS.escape(cellules(c)[0]!.getAttribute('aria-describedby')!)}`)?.textContent).toBe(message)
  })

  it('jumeau : un refus sans remplacement laisse le préfixe tapé', async () => {
    const c = await enregistrerRefuse({ fait: false, message, sansEcrivain: false, ids: [], erreurs: [{ champ: 'N° de compte', message }] })
    await waitFor(() => expect(cellules(c)[0]!.getAttribute('aria-invalid')).toBe('true'))
    expect(cellules(c)[0]!.value).toBe('411')
  })
})
