// LE PRE-REMPLI ET LE RECAPITULATIF D'UNE SAISIE (lot 5 du plan-0b5d53ce, 03/12/2026) : RIG v2 pre-remplit sa fiche (la date d'arrivee,
// l'exercice non depose qu'il coche d'office : PROC_DCA.cs:837-850) et montre, la saisie validee, son recapitulatif en lecture seule et
// le tableau des editions. L'ecrivain le dit (ResultatGeste.Propositions, ResultatGeste.Editions) ; FormeSaisie.tsx en remplit les champs
// restes vides et laisse le recapitulatif jusqu'a « Nouvelle saisie ». Le faux pont joue le C# (EcrivainComptesAnnuels.PropositionsAsync).

import { afterEach, describe, expect, it } from 'vitest'
import { cleanup, fireEvent, render, waitFor } from '@testing-library/react'
import { EcranGenere } from '../EcranGenere'
import type { ChampEcranVue, DescripteurEcranVue, TypeChampVue } from '../../plan/types'
import { installerFauxPont, retirerFauxPont } from '../../test/faux-pont'

afterEach(() => { cleanup(); retirerFauxPont() })

const champ = (libelle: string, type: TypeChampVue = 'Texte'): ChampEcranVue => ({ libelle, type, options: [] })
const dca: DescripteurEcranVue = {
  code: 'ECRAN_TEST', titre: 'Comptes annuels', forme: 'Saisie', sujet: 'dépôts', recherche: 'Rechercher…', criteres: [], valider: 'Valider',
  rang: 1, etats: [
    { code: 'AFaire', libelle: 'À traiter', icone: 'a-traiter' },
    { code: 'EnCours', libelle: 'En cours', icone: 'saisie-manuelle' },
    { code: 'Validee', libelle: 'Validée', icone: 'validee' },
  ],
  groupes: ['Guichet'], sections: [], colonnes: [], parametres: [], gestes: [], lignes: [],
  marches: [
    { titre: 'Dossier RCS', consigne: '', obligatoire: true, champs: [champ('Numéro de gestion')] },
    { titre: 'Exercices', consigne: '', obligatoire: true, champs: [champ('Date de clôture', 'Date'), champ('Date d’arrivée', 'Date')] },
  ],
}
const base = { mode: 'base', message: null, greffe: '3801', lignes: [], exemples: [] }
const bouton = (c: HTMLElement, texte: string) => [...c.querySelectorAll('button')].find((b) => b.textContent === texte)!
const saisieDe = (c: HTMLElement, libelle: string) => c.querySelector<HTMLInputElement>(`input[aria-label="${libelle}"]`)
const refusPropose = {
  fait: false, sansEcrivain: false, ids: [], message: '« Exercices › Date de clôture » est obligatoire.',
  erreurs: [{ champ: 'Exercices › Date de clôture', message: '« Exercices › Date de clôture » est obligatoire.' }],
  propositions: { 'Exercices › Date de clôture': '2025-12-31', 'Exercices › Date d’arrivée': '2026-12-02' },
}

describe('Saisie : ce que RIG v2 pré-remplit, puis le récapitulatif en lecture seule', () => {
  it('en quittant l’étape du dossier, les champs vides reçoivent ce que l’écrivain propose ; ce que l’agent a saisi reste', async () => {
    const pont = installerFauxPont({ 'EcranGenere.Lignes': () => base, 'EcranGenere.Verifier': () => refusPropose })
    const { container } = render(<EcranGenere descripteur={dca} />)
    await waitFor(() => expect(container.querySelector('.rig-eg-note')).not.toBeNull())
    fireEvent.change(saisieDe(container, 'Numéro de gestion')!, { target: { value: '2001B26001' } })
    fireEvent.click(bouton(container, 'Suivant'))
    await waitFor(() => expect(saisieDe(container, 'Date de clôture')?.value).toBe('2025-12-31'))
    expect(saisieDe(container, 'Date d’arrivée')?.value).toBe('2026-12-02')
    // En silence : un « Vérifier » dont seules les propositions servent -- ni rouge, ni annonce de refus.
    const verifs = pont.appels.mock.calls.filter((x) => x[0] === 'EcranGenere.Verifier')
    expect(verifs).toHaveLength(1)
    expect(verifs[0]![6]).toEqual({ 'Dossier RCS › Numéro de gestion': '2001B26001' })
    expect(container.querySelector('[aria-invalid="true"]')).toBeNull()
    expect(container.querySelector('.rig-eg-annonce')?.textContent ?? '').toBe('')
  })

  it('jumeau : un champ déjà saisi n’est pas remplacé par la proposition', async () => {
    installerFauxPont({ 'EcranGenere.Lignes': () => base, 'EcranGenere.Verifier': () => refusPropose })
    const { container } = render(<EcranGenere descripteur={dca} />)
    await waitFor(() => expect(container.querySelector('.rig-eg-note')).not.toBeNull())
    fireEvent.change(saisieDe(container, 'Numéro de gestion')!, { target: { value: '2001B26001' } })
    fireEvent.click(bouton(container, 'Suivant'))
    fireEvent.change(saisieDe(container, 'Date de clôture')!, { target: { value: '2024-12-31' } })
    await waitFor(() => expect(saisieDe(container, 'Date d’arrivée')?.value).toBe('2026-12-02'))
    expect(saisieDe(container, 'Date de clôture')?.value).toBe('2024-12-31')
  })

  it('créé : le récapitulatif en lecture seule (saisies, message, éditions) reste jusqu’à « Nouvelle saisie »', async () => {
    installerFauxPont({
      'EcranGenere.Lignes': () => base, 'EcranGenere.Verifier': () => refusPropose,
      'EcranGenere.Geste': () => ({
        fait: true, sansEcrivain: false, ids: ['7'], message: 'Dépôt des comptes annuels 2026B000001 enregistré.',
        editions: [{ document: 'Certificat de dépôt des comptes', destinataire: 'ALPHA SARL', file: '', etat: 'à générer' },
                   { document: 'Facture', destinataire: 'ALPHA SARL', file: 'AMIRCS', etat: 'à générer' }],
      }),
    })
    const { container } = render(<EcranGenere descripteur={dca} />)
    await waitFor(() => expect(container.querySelector('.rig-eg-note')).not.toBeNull())
    fireEvent.change(saisieDe(container, 'Numéro de gestion')!, { target: { value: '2001B26001' } })
    fireEvent.click(bouton(container, 'Suivant'))
    await waitFor(() => expect(saisieDe(container, 'Date de clôture')?.value).toBe('2025-12-31'))
    fireEvent.click(bouton(container, 'Créer'))
    const recap = await waitFor(() => {
      const r = container.querySelector('section[aria-label="Récapitulatif de la saisie enregistrée"]')
      expect(r).not.toBeNull()
      return r!
    })
    expect(recap.textContent).toContain('Dépôt des comptes annuels 2026B000001 enregistré.')
    expect([...recap.querySelectorAll('dt')].map((d) => d.textContent))
      .toEqual(['Dossier RCS › Numéro de gestion', 'Exercices › Date de clôture', 'Exercices › Date d’arrivée'])
    expect([...recap.querySelectorAll('tbody tr')].map((tr) => [...tr.querySelectorAll('td')].map((td) => td.textContent)))
      .toEqual([['Certificat de dépôt des comptes', 'ALPHA SARL', 'immédiate', 'à générer', 'pas encore produit'],
                ['Facture', 'ALPHA SARL', 'AMIRCS', 'à générer', 'pas encore produit']])
    expect(recap.querySelector('input')).toBeNull()   // lecture seule : aucun champ
    expect(bouton(container, 'Créer').disabled).toBe(true)   // rien a recreer depuis le recapitulatif
    expect(bouton(container, 'Vérifier').disabled).toBe(true)
    fireEvent.click(bouton(container, 'Nouvelle saisie'))
    expect(bouton(container, 'Créer').disabled).toBe(false)
    expect(container.querySelector('section[aria-label="Récapitulatif de la saisie enregistrée"]')).toBeNull()
    expect(saisieDe(container, 'Numéro de gestion')?.value).toBe('')
  })
})
