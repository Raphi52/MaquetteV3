import { afterEach, describe, expect, it, vi } from 'vitest'
import { cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { EcranOuvertureDossier, valeurCapital, type LigneDossierOuvert, type ResultatOuverture, type VueOuverture } from './EcranOuvertureDossier'
import { installerFauxPont, retirerFauxPont } from '../test/faux-pont'
import { libellesZone } from '../test/zones'

afterEach(() => { cleanup(); retirerFauxPont() })

// Les controles et l'ouverture elle-meme sont faits par
// Pont/EcranOuvertureDossier.cs, execute par tests/OuvertureCheck. Ici : le
// SIREN demande est pre-rempli, la fiche part au pont, un refus garde la fiche.
const ouvert: LigneDossierOuvert = { numero: '2026B00001', siren: '512345678', denomination: 'SOCIETE Z', forme: 'SAS',
                                     immatriculation: '09/09/2026', capital: '1 000', monnaie: 'EUR', origine: 'Guichet unique (INPI)' }

const synthese = () => document.querySelector('.rig-lm-synthese')!.textContent

describe('EcranOuvertureDossier', () => {
  it('pre-remplit le SIREN recu d\'une recherche restee vide, et la date du jour du pont', async () => {
    installerFauxPont({ 'EcranOuvertureDossier.Vue': (): VueOuverture => ({ aujourdhui: '2026-09-09', ouverts: [] }) })
    render(<EcranOuvertureDossier sirenDemande=" 512345678 " />)
    expect((screen.getByLabelText('N° SIREN') as HTMLInputElement).value).toBe('512345678')
    await waitFor(() => expect((screen.getByLabelText('Date d\'immatriculation') as HTMLInputElement).value).toBe('2026-09-09'))
    // « À saisir / À lire » (conv-2576).
    expect(libellesZone('Ouverture d\'un dossier', 'à saisir')).toEqual(['D\'ou vient la demande', 'N° SIREN', 'Date d\'immatriculation', 'Denomination',
      'Forme juridique utilisee', 'Montant du capital', 'Code NAF', 'Monnaie', 'Activites (indiquees sur le Kbis)', 'Adresse du siege', 'Dirigeant', 'Qualite'])
    expect(document.querySelector('.rig-eg-zone__detail')!.textContent).toBe('12 champs')
    expect(synthese()).toBe('0 dossier(s)')
    expect(screen.getByText('Aucun dossier ouvert pour l\'instant : remplissez la fiche a gauche.')).toBeTruthy()
  })

  it('ouvre le dossier par le pont, puis vide la fiche ; un refus la garde', async () => {
    const reponses: ResultatOuverture[] = [
      { message: 'La denomination est obligatoire pour ouvrir un dossier.', bloquant: true, ouverts: [] },
      { message: 'Dossier 2026B00001 ouvert pour SOCIETE Z', bloquant: false, ouverts: [ouvert] },
    ]
    const pont = installerFauxPont({
      'EcranOuvertureDossier.Vue': (): VueOuverture => ({ aujourdhui: '2026-09-09', ouverts: [] }),
      'EcranOuvertureDossier.Ouvrir': () => reponses.shift(),
    })
    render(<EcranOuvertureDossier sirenDemande="512345678" />)
    await waitFor(() => expect(pont.appels).toHaveBeenCalledWith('EcranOuvertureDossier.Vue'))
    const bouton = screen.getByRole('button', { name: /Ouvrir le dossier/ })

    fireEvent.click(bouton)
    await screen.findByText('La denomination est obligatoire pour ouvrir un dossier.')
    expect((screen.getByLabelText('N° SIREN') as HTMLInputElement).value).toBe('512345678')

    fireEvent.click(bouton)
    await screen.findByText('Dossier 2026B00001 ouvert pour SOCIETE Z')
    expect(pont.appels.mock.lastCall![1]).toMatchObject({ siren: '512345678', dateImmat: '2026-09-09', capital: 1000 })
    expect((screen.getByLabelText('N° SIREN') as HTMLInputElement).value).toBe('')
    expect(screen.getByText('2026B00001')).toBeTruthy()
  })
})

it('serveur muet au moment d’ouvrir : la liste déjà lue reste, elle ne dit pas « aucun dossier »', async () => {
  installerFauxPont({
    'EcranOuvertureDossier.Vue': (): VueOuverture => ({ aujourdhui: '2026-09-09', ouverts: [ouvert] }),
    'EcranOuvertureDossier.Ouvrir': () => ({ message: 'Le serveur de RIG ne répond pas.', bloquant: true, ouverts: [] }),
  })
  render(<EcranOuvertureDossier sirenDemande="612345678" />)
  await screen.findByText('2026B00001')
  fireEvent.click(screen.getByRole('button', { name: /Ouvrir le dossier/ }))
  await screen.findByText('Le serveur de RIG ne répond pas.')
  expect(screen.getByText('2026B00001')).toBeTruthy()
})

describe('EcranOuvertureDossier en liste moderne', () => {
  const autres: LigneDossierOuvert[] = [
    ouvert,
    { ...ouvert, numero: '2026B00002', siren: '612345678', denomination: 'BATIPRO SARL', forme: 'SARL', capital: '10 000',
      origine: 'Depot au guichet' },
    { ...ouvert, numero: '2026B00003', siren: '712345678', denomination: 'HELVETIA SA', forme: 'SA', capital: '50 000', monnaie: 'CHF' },
  ]

  it('une ligne par dossier : denomination et numero, forme et origine en pastilles, capital et sa barre dans sa monnaie', async () => {
    installerFauxPont({ 'EcranOuvertureDossier.Vue': (): VueOuverture => ({ aujourdhui: '2026-09-09', ouverts: autres }) })
    const { container } = render(<EcranOuvertureDossier />)
    await screen.findByText('BATIPRO SARL')
    expect(synthese()).toBe('3 dossier(s) · capital 11 000 EUR · 50 000 CHF')
    const [z, batipro, helvetia] = [...container.querySelectorAll('tbody tr')]
    expect(z!.querySelector('.rig-lm-identite__objet')!.textContent).toBe('2026B00001 · SIREN 512345678')
    expect([...z!.querySelectorAll('.rig-lm-pastille')].map((p) => [p.textContent, p.className])).toEqual([
      ['SAS', 'rig-lm-pastille rig-lm-t-bleu'], ['Guichet unique (INPI)', 'rig-lm-pastille rig-lm-t-violet']])
    // La barre se mesure au plus grand capital de la MEME monnaie : 1 000 sur 10 000 EUR, 50 000 sur 50 000 CHF.
    const barre = (tr: Element) => (tr.querySelector('.rig-lm-montant__barre b') as HTMLElement).style.width
    expect([barre(z!), barre(batipro!), barre(helvetia!)]).toEqual(['10%', '100%', '100%'])
    expect(helvetia!.querySelector('.rig-lm-montant__texte')!.textContent).toBe('50 000 CHF')
    expect(container.querySelector('.rig-lm-pied')!.textContent)
      .toBe('3 dossiers ouvertsCapital 11 000 EURCapital 50 000 CHF')
  })

  it('« Aller a un dossier… » filtre la liste affichee', async () => {
    installerFauxPont({ 'EcranOuvertureDossier.Vue': (): VueOuverture => ({ aujourdhui: '2026-09-09', ouverts: autres }) })
    const { container } = render(<EcranOuvertureDossier />)
    await screen.findByText('BATIPRO SARL')
    const champ = screen.getByRole('textbox', { name: 'Aller a un dossier…' })
    fireEvent.change(champ, { target: { value: '612345678' } })
    expect([...container.querySelectorAll('tbody tr')].map((tr) => tr.querySelector('.rig-lm-identite__nom')!.textContent))
      .toEqual(['BATIPRO SARL'])
    expect(synthese()).toBe('1 dossier(s) · capital 10 000 EUR')
    // Sans accents, comme l'ecran modele : « dépôt » trouve l'origine « Depot au guichet ».
    fireEvent.change(champ, { target: { value: 'dépôt' } })
    expect([...container.querySelectorAll('tbody tr')].map((tr) => tr.querySelector('.rig-lm-identite__nom')!.textContent))
      .toEqual(['BATIPRO SARL'])
    fireEvent.change(champ, { target: { value: 'zzz' } })
    expect(screen.getByText('Aucun des 3 dossiers ne contient « zzz ».')).toBeTruthy()
  })

  it('le capital « N0 » du pont se lit quel que soit son separateur', () => {
    expect([valeurCapital('1 000'), valeurCapital('1 000'), valeurCapital('1,000'), valeurCapital('0'), valeurCapital('')])
      .toEqual([1000, 1000, 1000, 0, 0])
  })
})

// Branche au serveur (plan « RIG v3 100 % fonctionnel », lot 17) : les dossiers de la base du greffe, sans capital ni
// origine lus (cellules vides, aucun faux zero), et « Ouvrir » qui n'ecrit pas et le dit ; sans serveur, « exemple ».
describe('EcranOuvertureDossier et la base du greffe', () => {
  const exemple = () => document.querySelector('.rig-tcw__exemple')
  const lu: LigneDossierOuvert = {
    numero: '2019B00411', siren: '412000411', denomination: 'ALPHA BASE SARL', forme: 'SARL', immatriculation: '12/03/2019',
    capital: '', monnaie: '', origine: '',
  }
  const refus = 'Rien n’est enregistré : dans RIG v2, un dossier RCS naît d’une formalité d’immatriculation, pas de cet écran.'

  it('des dossiers de la base : ni mention « exemple », ni capital invente ; « Ouvrir » refuse et garde la fiche', async () => {
    installerFauxPont({
      'EcranOuvertureDossier.Vue': (): VueOuverture => ({ aujourdhui: '2026-11-26', ouverts: [lu], mode: 'serveur', message: null }),
      'EcranOuvertureDossier.Ouvrir': (): ResultatOuverture => ({ message: refus, bloquant: true, ouverts: [lu] }),
    })
    render(<EcranOuvertureDossier sirenDemande="512345678" />)
    await screen.findByText('ALPHA BASE SARL')
    expect(exemple()).toBeNull()
    expect(synthese()).toBe('1 dossier(s)')
    const cellules = [...document.querySelectorAll('tbody tr td:not(.rig-lm-cellule-case)')]
    expect(cellules[2]!.textContent).toBe('')
    expect(cellules[4]!.textContent).toBe('')
    fireEvent.click(screen.getByRole('button', { name: /Ouvrir le dossier/ }))
    await screen.findByText(refus)
    expect((screen.getByLabelText('N° SIREN') as HTMLInputElement).value).toBe('512345678')
  })

  it('la demonstration (sans serveur) porte la mention « exemple »', async () => {
    installerFauxPont({ 'EcranOuvertureDossier.Vue': (): VueOuverture => ({ aujourdhui: '2026-09-09', ouverts: [ouvert], mode: 'demo', message: null }) })
    render(<EcranOuvertureDossier />)
    await waitFor(() => expect(exemple()?.textContent).toBe('exemple'))
  })
})

/** La barre noire de la selection (BarreSelection du socle). */
const barreSelection = () => screen.getByRole('toolbar', { name: 'Actions sur la sélection' })
/** « Copier » de la barre : rend le texte tabule envoye au presse-papiers. */
async function copierLaSelection(): Promise<string> {
  const ecrire = vi.fn().mockResolvedValue(undefined)
  const avant = Object.getOwnPropertyDescriptor(navigator, 'clipboard')
  Object.defineProperty(navigator, 'clipboard', { configurable: true, value: { writeText: ecrire } })
  try {
    fireEvent.click(within(barreSelection()).getByRole('button', { name: 'Copier' }))
    await vi.waitFor(() => expect(ecrire).toHaveBeenCalledTimes(1))
    return ecrire.mock.calls[0]![0] as string
  } finally {
    if (avant) Object.defineProperty(navigator, 'clipboard', avant)
    else delete (navigator as { clipboard?: unknown }).clipboard
  }
}

describe('EcranOuvertureDossier — sélection multiple', () => {
  it('« Tout cocher » sur les dossiers ouverts ; Copier ; le filtre resserre la selection', async () => {
    const autre: LigneDossierOuvert = { ...ouvert, numero: '2026B00002', siren: '512345679', denomination: 'SOCIETE Y', capital: '', monnaie: 'EUR' }
    installerFauxPont({ 'EcranOuvertureDossier.Vue': (): VueOuverture => ({ aujourdhui: '2026-09-09', ouverts: [ouvert, autre] }) })
    const { container } = render(<EcranOuvertureDossier />)
    await screen.findByText('SOCIETE Y')
    fireEvent.click(screen.getByRole('checkbox', { name: 'Tout cocher' }))
    expect(container.querySelectorAll('tbody tr.rig-lm-cochee')).toHaveLength(2)
    expect((await copierLaSelection()).split('\r\n')).toEqual([
      'Dossier\tSIREN\tDenomination\tForme\tOrigine\tImmatriculation\tCapital\tMonnaie',
      '2026B00001\t512345678\tSOCIETE Z\tSAS\tGuichet unique (INPI)\t09/09/2026\t1 000\tEUR',
      '2026B00002\t512345679\tSOCIETE Y\tSAS\tGuichet unique (INPI)\t09/09/2026\t\tEUR',
    ])
    fireEvent.change(screen.getByRole('textbox', { name: 'Aller a un dossier…' }), { target: { value: 'societe y' } })
    expect(barreSelection().textContent).toContain('1sélectionnée')
  })
})
