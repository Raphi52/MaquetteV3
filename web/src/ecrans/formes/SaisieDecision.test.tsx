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

describe('Saisie par lot : une décision commune n’exige pas les champs de la validation', () => {
  interface LigneEnvoyee { cle: string; valeurs: Record<string, string> }
  const lot = (_c: unknown, _g: unknown, _t: unknown, _n: unknown, _communes: unknown, lignes: unknown) => ({
    lignes: (lignes as LigneEnvoyee[]).map((l) => ({ cle: l.cle, resultat: { fait: true, sansEcrivain: false, ids: ['1'], message: 'Refus enregistré.' } })),
  })
  async function parLot() {
    const pont = installerFauxPont({ 'EcranGenere.Lignes': () => base, 'EcranGenere.Lot': lot })
    const r = render(<EcranGenere descripteur={immat} />)
    await waitFor(() => expect(r.container.querySelector('.rig-eg-note')).not.toBeNull())
    fireEvent.click(bouton(r.container, 'Par lot'))
    fireEvent.change(r.container.querySelector('textarea[aria-label="Liste à coller"]')!, { target: { value: 'D2611001010\nD2611001011' } })
    fireEvent.click(bouton(r.container, 'Ajouter au lot'))
    return { c: r.container, pont }
  }
  const commun = (c: HTMLElement, libelle: string) =>
    c.querySelector<HTMLInputElement | HTMLSelectElement>(`section[aria-label="Champs communs du lot"] [aria-label="${libelle}"]`)!

  it('deux demandes refusées d’un coup : le lot part, le SIREN exigé reste vide', async () => {
    const { c, pont } = await parLot()
    fireEvent.change(commun(c, 'Décision'), { target: { value: 'Refuser' } })
    fireEvent.change(commun(c, 'Code du motif'), { target: { value: '9LIB' } })
    fireEvent.click(bouton(c, 'Valider le lot'))
    await waitFor(() => expect(pont.appels.mock.calls.some((x) => x[0] === 'EcranGenere.Lot')).toBe(true))
    const lignes = pont.appels.mock.calls.find((x) => x[0] === 'EcranGenere.Lot')![6] as LigneEnvoyee[]
    expect(lignes.map((l) => l.valeurs['Demande reçue › N° de la demande'])).toEqual(['D2611001010', 'D2611001011'])
  })

  it('jumeau : sans décision, le SIREN commun exigé vide bloque le lot', async () => {
    const { c, pont } = await parLot()
    fireEvent.click(bouton(c, 'Valider le lot'))
    await waitFor(() => expect(commun(c, 'SIREN').getAttribute('aria-invalid')).toBe('true'))
    expect(pont.appels.mock.calls.some((x) => x[0] === 'EcranGenere.Lot')).toBe(false)
  })
})

// PAR LOT, LES DEMANDES DE L'INPI (lot 11 du plan-0b5d53ce, 3e reprise) : elles arrivent en nombre, deja saisies par le flux du guichet
// unique (v2.ETAPE / OPERATION / ULT) ; l'ecran declare « Demande reçue › N° de la demande » champ de reprise (DescripteurEcran.
// RepriseParLigne) : une ligne qui porte son numero part sans les champs exiges, l'ecrivain prend ceux de la demande (RepriseAsync) et met
// en rouge ce qu'elle ne porte pas. Jumeaux : une ligne sans numero, ou un ecran sans champ de reprise, exige toujours les champs.
describe('Saisie par lot : une ligne qui porte sa demande reçue (INPI) part sans ressaisie', () => {
  interface LigneEnvoyee { cle: string; valeurs: Record<string, string> }
  const premiere = immat.marches[0]!
  const inpi: DescripteurEcranVue = {
    ...immat, repriseParLigne: 'Demande reçue › N° de la demande',
    marches: [{ ...premiere, champs: [champ('N° de la demande'), champ('Date d’arrivée', 'Date', true)] }, ...immat.marches.slice(1)],
  }
  const lot = (_c: unknown, _g: unknown, _t: unknown, _n: unknown, _communes: unknown, lignes: unknown) => ({
    lignes: (lignes as LigneEnvoyee[]).map((l) => ({ cle: l.cle, resultat: { fait: true, sansEcrivain: false, ids: ['1'], message: 'Immatriculation enregistrée.' } })),
  })
  async function parLot(d: DescripteurEcranVue, collage: string) {
    const pont = installerFauxPont({ 'EcranGenere.Lignes': () => base, 'EcranGenere.Lot': lot })
    const r = render(<EcranGenere descripteur={d} />)
    await waitFor(() => expect(r.container.querySelector('.rig-eg-note')).not.toBeNull())
    fireEvent.click(bouton(r.container, 'Par lot'))
    fireEvent.change(r.container.querySelector('textarea[aria-label="Liste à coller"]')!, { target: { value: collage } })
    fireEvent.click(bouton(r.container, 'Ajouter au lot'))
    return { c: r.container, pont }
  }
  const commun = (c: HTMLElement, libelle: string) =>
    c.querySelector<HTMLInputElement | HTMLSelectElement>(`section[aria-label="Champs communs du lot"] [aria-label="${libelle}"]`)!
  const envoye = (pont: { appels: { mock: { calls: unknown[][] } } }) => pont.appels.mock.calls.some((x) => x[0] === 'EcranGenere.Lot')

  it('deux demandes de l’INPI validées d’un coup sur leur seul numéro : le lot part, SIREN et date d’arrivée exigés restent vides', async () => {
    const { c, pont } = await parLot(inpi, 'D2611001013\nD2611001014')
    fireEvent.click(bouton(c, 'Valider le lot'))
    await waitFor(() => expect(envoye(pont)).toBe(true))
    const lignes = pont.appels.mock.calls.find((x) => x[0] === 'EcranGenere.Lot')![6] as LigneEnvoyee[]
    expect(lignes.map((l) => l.valeurs['Demande reçue › N° de la demande'])).toEqual(['D2611001013', 'D2611001014'])
    expect(c.querySelector('[aria-invalid="true"]')).toBeNull()
  })

  it('jumeau : une ligne sans numéro de demande exige les champs — le SIREN commun vide bloque le lot', async () => {
    const { c, pont } = await parLot(inpi, 'D2611001013;01/12/2026\n;01/12/2026')
    fireEvent.click(bouton(c, 'Valider le lot'))
    await waitFor(() => expect(commun(c, 'SIREN').getAttribute('aria-invalid')).toBe('true'))
    expect(envoye(pont)).toBe(false)
  })

  it('jumeau : sans champ de reprise déclaré, les mêmes numéros exigent les champs', async () => {
    const { c, pont } = await parLot({ ...inpi, repriseParLigne: null }, 'D2611001013\nD2611001014')
    fireEvent.click(bouton(c, 'Valider le lot'))
    await waitFor(() => expect(commun(c, 'SIREN').getAttribute('aria-invalid')).toBe('true'))
    expect(envoye(pont)).toBe(false)
  })

  it('une date d’arrivée mal saisie reste en rouge sur sa ligne : les formats se contrôlent toujours', async () => {
    const { c, pont } = await parLot(inpi, 'D2611001013;32/13/2026')
    fireEvent.click(bouton(c, 'Valider le lot'))
    await waitFor(() => expect(c.querySelector('tr [aria-invalid="true"]')).not.toBeNull())
    expect(envoye(pont)).toBe(false)
  })
})
