// UNE DECISION N'EST PAS UNE VALIDATION (lot 11 du plan-0b5d53ce, 03/12/2026) : « Réclamer », « Refuser » ou « Mettre en attente » une
// demande (l'etape « Réclamation ou refus », ReclamationRefusV2.cs) n'enregistre pas l'objet ; RIG v2 l'admet a toute etape de la saisie
// (ULT_1ACTREPR.cls). FormeSaisie.tsx n'exige donc plus, avant l'envoi, les champs de la validation quand une Décision est choisie ; les
// formats restent controles et l'ecrivain met en rouge ce qui lui manque. Jumeau : sans decision, un champ exige vide bloque l'envoi.

import { afterEach, describe, expect, it } from 'vitest'
import { cleanup, fireEvent, render, waitFor } from '@testing-library/react'
import { EcranGenere } from '../EcranGenere'
import type { ChampEcranVue, DescripteurEcranVue, TypeChampVue } from '../../plan/types'
import { installerFauxPont, retirerFauxPont } from '../../test/faux-pont'

afterEach(() => { cleanup(); retirerFauxPont() })

const champ = (libelle: string, type: TypeChampVue = 'Texte', obligatoire = false, options: string[] = []): ChampEcranVue =>
  ({ libelle, type, options, obligatoire })
const immat: DescripteurEcranVue = {
  code: 'ECRAN_TEST', titre: 'Immatriculation', forme: 'Saisie', sujet: 'immatriculations', recherche: 'Rechercher…', criteres: [],
  valider: 'Valider la formalité', rang: 1, etats: [{ code: 'AFaire', libelle: 'À saisir', icone: 'a-traiter' }],
  groupes: ['Guichet'], sections: [], colonnes: [], parametres: [], gestes: [], lignes: [],
  marches: [
    { titre: 'Demande reçue', consigne: '', obligatoire: true, champs: [champ('N° de la demande')] },
    { titre: 'Dossier RCS', consigne: '', obligatoire: true, champs: [champ('SIREN', 'Texte', true), champ('Date d’immatriculation', 'Date')] },
    { titre: 'Réclamation ou refus', consigne: '', obligatoire: false,
      champs: [champ('Décision', 'Liste', false, ['Réclamer', 'Mettre en attente', 'Refuser']), champ('Code du motif'), champ('Montant manquant', 'Montant'), champ('Date de réception', 'Date')] },
  ],
}
const base = { mode: 'base', message: null, greffe: '3801', lignes: [], exemples: [] }
const bouton = (c: HTMLElement, texte: string) => [...c.querySelectorAll('button')].find((b) => b.textContent === texte)!
const etapeFrise = (c: HTMLElement, titre: string) => [...c.querySelectorAll<HTMLButtonElement>('.rig-frise__bouton')].find((b) => b.textContent?.includes(titre))!
const saisieDe = (c: HTMLElement, libelle: string) => c.querySelector<HTMLInputElement | HTMLSelectElement>(`[aria-label="${libelle}"]`)
const fait = { fait: true, sansEcrivain: false, ids: ['1'], message: 'Réclamation de l’immatriculation enregistrée.' }

async function ecran(pont: Record<string, (...a: unknown[]) => unknown>) {
  const p = installerFauxPont({ 'EcranGenere.Lignes': () => base, ...pont })
  const r = render(<EcranGenere descripteur={immat} />)
  await waitFor(() => expect(r.container.querySelector('.rig-eg-note')).not.toBeNull())
  return { ...r, pont: p }
}

describe('Saisie : une décision (réclamer, refuser, mettre en attente) n’exige pas les champs de la validation', () => {
  it('la demande et la décision suffisent : « Créer » envoie le geste, le SIREN exigé reste vide', async () => {
    const { container, pont } = await ecran({ 'EcranGenere.Geste': () => fait })
    fireEvent.change(saisieDe(container, 'N° de la demande')!, { target: { value: 'D2611001010' } })
    fireEvent.click(etapeFrise(container, 'Réclamation ou refus'))
    fireEvent.change(saisieDe(container, 'Décision')!, { target: { value: 'Réclamer' } })
    fireEvent.change(saisieDe(container, 'Code du motif')!, { target: { value: 'ADECEC' } })
    fireEvent.click(bouton(container, 'Créer'))
    await waitFor(() => expect(pont.appels.mock.calls.some((x) => x[0] === 'EcranGenere.Geste')).toBe(true))
    expect(container.querySelector('[aria-invalid="true"]')).toBeNull()
  })

  it('un montant mal saisi reste en rouge avec une décision : les formats se contrôlent toujours', async () => {
    const { container, pont } = await ecran({ 'EcranGenere.Geste': () => fait })
    fireEvent.click(etapeFrise(container, 'Réclamation ou refus'))
    fireEvent.change(saisieDe(container, 'Décision')!, { target: { value: 'Refuser' } })
    fireEvent.change(saisieDe(container, 'Montant manquant')!, { target: { value: 'abc' } })
    fireEvent.click(bouton(container, 'Créer'))
    await waitFor(() => expect(container.querySelector('[aria-invalid="true"]')).not.toBeNull())
    expect(pont.appels.mock.calls.some((x) => x[0] === 'EcranGenere.Geste')).toBe(false)
  })

  it('jumeau : sans décision, le SIREN exigé vide bloque l’envoi et passe en rouge', async () => {
    const { container, pont } = await ecran({ 'EcranGenere.Geste': () => fait })
    fireEvent.change(saisieDe(container, 'N° de la demande')!, { target: { value: 'D2611001010' } })
    fireEvent.click(bouton(container, 'Créer'))
    await waitFor(() => expect(saisieDe(container, 'SIREN')?.getAttribute('aria-invalid')).toBe('true'))
    expect(pont.appels.mock.calls.some((x) => x[0] === 'EcranGenere.Geste')).toBe(false)
  })
})
