// UN ECRAN OUVERT DEPUIS UN DOSSIER S'OUVRE SUR LUI (conv-3132, 23/12/2026 : « pouvoir faire toutes les actions depuis cette vue ») : la
// recherche de chaque forme part du numero, le champ d'une saisie est rempli, la fiche unique s'ouvre d'elle-meme. Le faux pont joue le C#.

import { afterEach, describe, expect, it } from 'vitest'
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { EcranGenere, type VueLignesEcran } from '../EcranGenere'
import type { ChampEcranVue, ContexteDossierVue, DescripteurEcranVue, LigneEcranVue } from '../../plan/types'
import { installerFauxPont, retirerFauxPont } from '../../test/faux-pont'

afterEach(() => { cleanup(); retirerFauxPont() })

const champ = (libelle: string): ChampEcranVue => ({ libelle, type: 'Texte', options: [] })
const dossier: ContexteDossierVue = { numero: '2022B00004', siren: '909 123 456', objet: 'ALPHA SARL', type: 'RCS', nom: 'ALPHA SARL' }
const descripteur = (partiel: Partial<DescripteurEcranVue>): DescripteurEcranVue => ({
  code: 'ECRAN_TEST', titre: 'Relances', forme: 'File', sujet: 'dossiers', recherche: 'Rechercher un dossier RCS…', criteres: [], valider: 'Relancer', rang: 1,
  etats: [{ code: 'AFaire', libelle: 'À relancer', icone: 'a-traiter' }], groupes: ['Dossiers'], marches: [], sections: [], colonnes: [], parametres: [], gestes: [],
  lignes: [], parLot: false, ...partiel,
} as DescripteurEcranVue)
const ligne = (id: string, nom: string, precisions = ''): LigneEcranVue => ({ id, nom, precisions, groupe: 'Dossiers', etat: 'AFaire', faites: [] })
const base = (lignes: LigneEcranVue[], partiel: Partial<VueLignesEcran> = {}): VueLignesEcran =>
  ({ mode: 'base', message: null, greffe: '3801', lignes, exemples: [], ...partiel })
const lues = [ligne('1', 'ALPHA SARL · 2022 B 00004'), ligne('2', 'BETA SAS · 2020 B 00011'), ligne('3', 'ALPHA SARL · SIREN 909 123 456')]
const noms = (c: HTMLElement) => ['ALPHA SARL · 2022 B 00004', 'BETA SAS · 2020 B 00011', 'ALPHA SARL · SIREN 909 123 456'].filter((n) => c.textContent!.includes(n.split(' · ')[1]!))
const recherche = (c: HTMLElement) => c.querySelector<HTMLInputElement>('.rig-lm-cherche__saisie')!

describe('La liste d\'un ecran ouvert depuis un dossier', () => {
  it.each(['File', 'Consultation', 'Operation'] as const)('forme %s, une base qui cherche : la recherche part au serveur avec le numero', async (forme) => {
    const pont = installerFauxPont({
      'EcranGenere.Lignes': () => base(lues, { recherche: true }),
      'EcranGenere.Chercher': () => base([lues[0]!, lues[1]!], { recherche: true, cherchees: ['Dossiers'] }),
    })
    const { container } = render(<EcranGenere descripteur={descripteur({ forme })} dossier={dossier} />)
    await waitFor(() => expect(pont.appels.mock.calls.filter((x) => x[0] === 'EcranGenere.Chercher').map((x) => x.slice(1, 3))).toEqual([['ECRAN_TEST', '2022B00004']]))
    expect(recherche(container).value).toBe('2022B00004')
  })

  it('une base qui ne cherche pas : l\'ecran retrouve le dossier par son numero ecrit espace, ou par son SIREN', async () => {
    installerFauxPont({ 'EcranGenere.Lignes': () => base(lues) })
    const { container } = render(<EcranGenere descripteur={descripteur({})} dossier={dossier} />)
    await waitFor(() => expect(noms(container)).toEqual(['ALPHA SARL · 2022 B 00004', 'ALPHA SARL · SIREN 909 123 456']))
  })

  it('jumeau : ouvert d\'ailleurs, aucune recherche n\'est posee, toute la liste est la', async () => {
    installerFauxPont({ 'EcranGenere.Lignes': () => base(lues) })
    const { container } = render(<EcranGenere descripteur={descripteur({})} />)
    await waitFor(() => expect(noms(container)).toHaveLength(3))
    expect(recherche(container).value).toBe('')
  })

  it('rien pour ce dossier : la liste le dit, et « Voir toute la liste » la rend entiere', async () => {
    installerFauxPont({ 'EcranGenere.Lignes': () => base([lues[1]!]) })
    const { container } = render(<EcranGenere descripteur={descripteur({})} dossier={dossier} />)
    await waitFor(() => expect(container.textContent).toContain('Rien ici pour le dossier 2022B00004.'))
    fireEvent.click(screen.getByRole('button', { name: 'Voir toute la liste' }))
    await waitFor(() => expect(noms(container)).toEqual(['BETA SAS · 2020 B 00011']))
  })
})

describe('La fiche unique du dossier', () => {
  const sections = [{ titre: 'Identité', consigne: '', obligatoire: true, champs: [champ('Dénomination')] }]
  const fiche = (id: string) => ({ mode: 'base', message: null, fiche: { procedure: 'ECRAN_TEST', id, nom: 'ALPHA SARL', lectureSeule: false, motif: null,
    sections: [{ titre: 'Identité', champs: [{ libelle: 'Dénomination', valeur: `Fiche ${id} lue`, modifiable: true, colonnes: [], lignes: [] }] }] } })

  it.each(['Fiche', 'Consultation'] as const)('forme %s : une seule ligne pour lui, elle s\'ouvre d\'elle-meme ; « ← Résultats » y reste', async (forme) => {
    const pont = installerFauxPont({ 'EcranGenere.Lignes': () => base([lues[0]!, lues[1]!]), 'EcranGenere.Fiche': (_c, _g, id) => fiche(id as string) })
    render(<EcranGenere descripteur={descripteur({ forme, sections })} dossier={dossier} />)
    fireEvent.click(await screen.findByRole('button', { name: '← Résultats' }))
    await waitFor(() => expect(screen.queryByRole('button', { name: '← Résultats' })).toBeNull())
    await new Promise((fin) => setTimeout(fin, 60))
    expect(screen.queryByRole('button', { name: '← Résultats' })).toBeNull()
    expect(pont.appels.mock.calls.filter((x) => x[0] === 'EcranGenere.Fiche').map((x) => x[3])).toEqual(['1'])
  })

  it('jumeau : deux lignes pour lui, l\'agent choisit', async () => {
    installerFauxPont({ 'EcranGenere.Lignes': () => base(lues), 'EcranGenere.Fiche': (_c, _g, id) => fiche(id as string) })
    const { container } = render(<EcranGenere descripteur={descripteur({ forme: 'Fiche', sections })} dossier={dossier} />)
    await waitFor(() => expect(noms(container)).toHaveLength(2))
    expect(screen.queryByRole('button', { name: '← Résultats' })).toBeNull()
  })
})

describe('Une saisie ouverte depuis un dossier', () => {
  const marches = [{ titre: 'Dossier RCS', consigne: '', obligatoire: true, champs: [champ('Numéro de gestion'), champ('SIREN')] }]
  const valeur = (libelle: string) => (screen.getByLabelText(libelle) as HTMLInputElement).value

  it('le champ qui designe le dossier est rempli, et lui seul ; sans champ, la saisie est vide', async () => {
    installerFauxPont({ 'EcranGenere.Lignes': () => base([]) })
    const { unmount } = render(<EcranGenere descripteur={descripteur({ forme: 'Saisie', marches })} dossier={{ ...dossier, champ: 'Dossier RCS › Numéro de gestion' }} />)
    await waitFor(() => expect(valeur('Numéro de gestion')).toBe('2022B00004'))
    expect(valeur('SIREN')).toBe('')
    unmount()
    render(<EcranGenere descripteur={descripteur({ forme: 'Saisie', marches })} dossier={dossier} />)
    await waitFor(() => expect(valeur('Numéro de gestion')).toBe(''))
  })
})
