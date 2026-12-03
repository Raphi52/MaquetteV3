// Les CHAMPS EN ROUGE d'un Referentiel (lot 10 du plan-0b5d53ce, 03/12/2026 ; decision du chef : la forme qu'un lot utilise recoit le
// mecanisme du lot 1). Ecran vise : « Destinataires » (PROC_DEST_REDA) -- EcrivainDestinatairesRedaction refuse une cellule par son
// libelle de colonne (ChampEnErreur sans section). Enregistrer une ligne refusee met CETTE cellule en rouge (aria-invalid) avec son
// message ; jumeau : un refus sans champ nomme ne met aucune cellule en rouge ; corriger la cellule retire le rouge.

import { afterEach, describe, expect, it } from 'vitest'
import { cleanup, fireEvent, render, waitFor } from '@testing-library/react'
import { EcranGenere, type VueLignesEcran } from '../EcranGenere'
import type { DescripteurEcranVue, LigneEcranVue } from '../../plan/types'
import { installerFauxPont, retirerFauxPont } from '../../test/faux-pont'

afterEach(() => { cleanup(); retirerFauxPont() })

const descripteur: DescripteurEcranVue = {
  code: 'PROC_TEST_REF', titre: 'Destinataires test', forme: 'Referentiel', sujet: 'destinataires', recherche: 'Rechercher…', criteres: [],
  valider: 'Valider', rang: 1,
  etats: [{ code: 'AFaire', libelle: 'À saisir', icone: 'a-traiter' }, { code: 'EnCours', libelle: 'Daté', icone: 'saisie-manuelle' }],
  groupes: ['Destinataires divers'], marches: [], parametres: [], gestes: [], lignes: [], sections: [],
  colonnes: [{ libelle: 'Destinataire', type: 'Texte', options: [] }, { libelle: 'Édition', type: 'Texte', options: [] }],
}
const ligne: LigneEcranVue = { nom: 'HUISSIER', precisions: 'expédition', groupe: 'Destinataires divers', etat: 'EnCours', faites: [], id: 'D-1',
  valeurs: ['HUISSIER', 'E'] }
const base = (): VueLignesEcran => ({ mode: 'base', message: null, greffe: '3801', lignes: [ligne], exemples: [] })
const motif = 'Édition « Z » inconnue : G (grosse), C (copie), E (expédition), L (lettre de notification), X (aucune) ou D (par défaut).'

const bouton = (c: HTMLElement, texte: string) => [...c.querySelectorAll('button')].find((b) => b.textContent?.startsWith(texte))
const cellules = (c: HTMLElement) => [...c.querySelectorAll('tr.rig-eg-ligne--edition input[type=text]')].map((i) => i as HTMLInputElement)

async function ajouterRefuse(reponse: unknown) {
  installerFauxPont({ 'EcranGenere.Lignes': base, 'EcranGenere.Geste': () => reponse })
  const { container } = render(<EcranGenere descripteur={descripteur} />)
  await waitFor(() => expect(container.querySelector('tbody tr')).not.toBeNull())
  fireEvent.click(bouton(container, 'Ajouter')!)
  const [nom, edition] = cellules(container)
  fireEvent.change(nom!, { target: { value: 'NOTAIRE' } })
  fireEvent.change(edition!, { target: { value: 'Z' } })
  fireEvent.click(bouton(container, 'Enregistrer')!)
  return container
}

describe('Referentiel : les cellules que l’ecrivain refuse passent en rouge', () => {
  it('un refus nomme sur « Édition » met cette cellule en rouge, avec son message ; la corriger retire le rouge', async () => {
    const c = await ajouterRefuse({ fait: false, message: motif, sansEcrivain: false, ids: [], erreurs: [{ champ: 'Édition', message: motif }] })
    await waitFor(() => expect(cellules(c)[1]!.getAttribute('aria-invalid')).toBe('true'))
    expect(cellules(c)[1]!.getAttribute('title')).toBe(motif)
    expect(cellules(c)[0]!.getAttribute('aria-invalid')).toBeNull()
    fireEvent.change(cellules(c)[1]!, { target: { value: 'GC' } })
    expect(cellules(c)[1]!.getAttribute('aria-invalid')).toBeNull()
  })

  it('jumeau : un refus sans champ nomme ne met aucune cellule en rouge', async () => {
    const c = await ajouterRefuse({ fait: false, message: 'Refus général.', sansEcrivain: false, ids: [] })
    await waitFor(() => expect(c.textContent).toContain('Refus général.'))
    expect(cellules(c).every((i) => i.getAttribute('aria-invalid') === null)).toBe(true)
  })
})
