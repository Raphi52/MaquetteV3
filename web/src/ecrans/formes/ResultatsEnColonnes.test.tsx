// DES RESULTATS EN COLONNES (lot 3 du plan-502d009e, 30/12/2026, « Rechercher une inscription ») : ce que l'ecran dit avant de chercher, ce qu'il envoie, son tri, et les boutons que l'etat interdit.

import { afterEach, describe, expect, it } from 'vitest'
import { cleanup, fireEvent, render, waitFor } from '@testing-library/react'
import { EcranGenere, type VueLignesEcran } from '../EcranGenere'
import type { ChampEcranVue, DescripteurEcranVue, LigneEcranVue } from '../../plan/types'
import { installerFauxPont, retirerFauxPont } from '../../test/faux-pont'

afterEach(() => { cleanup(); retirerFauxPont() })

const champ = (libelle: string, type: ChampEcranVue['type'], reste: Partial<ChampEcranVue> = {}): ChampEcranVue => ({ libelle, type, options: [], ...reste })
const criteres = ['Nom', 'Date', 'État', 'Type']
const ecran: DescripteurEcranVue = {
  code: 'PROC_TEST_INS', titre: 'Rechercher test', forme: 'Consultation', sujet: 'inscriptions', recherche: 'Rechercher…', criteres, valider: 'Rechercher', rang: 1,
  etats: [{ code: 'AFaire', libelle: 'En vigueur', icone: 'a-traiter' }, { code: 'EnCours', libelle: 'Périmée', icone: 'en-cours' }, { code: 'Validee', libelle: 'Radiée', icone: 'validee' }],
  groupes: ['Inscriptions'], marches: [], lignes: [], gestes: ['Radier', 'Renouveler', 'Corriger'],
  parametres: [champ('Nom', 'Texte'), champ('Date', 'Periode'), champ('État', 'Liste', { options: ['En vigueur', 'Radiées'] }), champ('Type', 'Texte', { listeDeCodes: 'types' })],
  colonnes: [champ('Numéro', 'Texte'), champ('État', 'Texte'), champ('Montant', 'Montant')],
  sections: [{ titre: 'Inscription', texte: '', enTete: false, champs: [champ('Numéro', 'Texte')] } as unknown as DescripteurEcranVue['sections'][number]],
}
const ligne = (n: string, montant: string, etat = 'AFaire'): LigneEcranVue =>
  ({ nom: `DEBITEUR ${n}`, precisions: `Inscription ${n}`, groupe: 'Inscriptions', etat, faites: [], id: `I${n}`, valeurs: [n, etat === 'AFaire' ? 'En vigueur' : 'Radiée', montant] })
const vue = (lignes: LigneEcranVue[], cherchees: string[] = []): VueLignesEcran =>
  ({ mode: 'base', message: null, greffe: '3801', lignes, exemples: [], cherchees, recherche: true, criteresCherches: criteres })
const fiche = (gestesInactifs: Record<string, string>) => ({ mode: 'base', message: null, fiche: {
  code: ecran.code, id: 'I2', titre: 'Inscription 2', gestesInactifs, numeroDeLaPage: null, sections: [{ titre: 'Inscription', champs: [{ libelle: 'Numéro', valeur: '2' }] }] } })
const poser = (inactifs: Record<string, string> = {}) => installerFauxPont({
  'EcranGenere.Lignes': () => vue([]),
  'EcranGenere.Chercher': () => vue([ligne('1', '900.00'), ligne('2', '10000.00', 'Validee'), ligne('3', '')], ['Inscriptions']),
  'EcranGenere.Choix': () => ({ mode: 'base', message: null, dossier: null, inscrits: {}, listes: { types: [{ code: 'C', libelle: 'Crédit-bail' }, { code: 'N', libelle: 'Nantissement' }] } }),
  'EcranGenere.Fiche': () => fiche(inactifs),
})
const saisir = (c: HTMLElement, libelle: string, v: string) => fireEvent.change(c.querySelector(`input[aria-label="${libelle}"]`)!, { target: { value: v } })
const numeros = (c: HTMLElement) => [...c.querySelectorAll('tbody tr')].map((tr) => tr.querySelectorAll('td')[1]?.textContent)

describe('Une recherche en colonnes', () => {
  it('sans critère elle demande d’en remplir un ; avec un nom elle cherche et range par colonne', async () => {
    const pont = poser()
    const { container } = render(<EcranGenere descripteur={ecran} />)
    await waitFor(() => expect(container.textContent).toContain('Remplissez au moins un critère de recherche.'))
    saisir(container, 'Nom', 'DEBITEUR')
    await waitFor(() => expect(pont.appels).toHaveBeenCalledWith('EcranGenere.Chercher', ecran.code, '', { Nom: 'DEBITEUR' }))
    await waitFor(() => expect(numeros(container)).toEqual(['1', '2', '3']))
    // Le montant se compare en nombre, et une cellule vide reste en dernier dans les deux sens.
    const montant = [...container.querySelectorAll('thead th')].find((th) => th.textContent?.includes('Montant'))!
    const trier = () => fireEvent.click(montant.querySelector('button') ?? montant)
    trier()
    await waitFor(() => expect(numeros(container)).toEqual(['1', '2', '3']))
    trier()
    await waitFor(() => expect(numeros(container)).toEqual(['2', '1', '3']))
  })

  it('les types se cochent à leur libellé et partent à leur code', async () => {
    const pont = poser()
    const { container, findByRole } = render(<EcranGenere descripteur={ecran} />)
    fireEvent.click(await findByRole('button', { name: 'Crédit-bail' }))
    fireEvent.click(await findByRole('button', { name: 'Nantissement' }))
    await waitFor(() => expect(pont.appels).toHaveBeenCalledWith('EcranGenere.Chercher', ecran.code, '', { Type: 'C,N' }))
    expect(container.textContent).not.toContain('Remplissez au moins un critère')
  })

  it('un bouton que l’état interdit est gris avec sa raison ; son voisin reste actif', async () => {
    poser({ Radier: 'Inscription radiée.', Renouveler: 'Inscription radiée.' })
    const { container, findByRole } = render(<EcranGenere descripteur={ecran} />)
    await waitFor(() => expect(container.querySelector('input[aria-label="Nom"]')).not.toBeNull())
    saisir(container, 'Nom', 'DEBITEUR')
    await waitFor(() => expect(numeros(container)).toEqual(['1', '2', '3']))
    fireEvent.click(container.querySelectorAll('tbody tr')[1]!)
    const radier = await findByRole('button', { name: 'Radier' }) as HTMLButtonElement
    await waitFor(() => expect(radier.disabled).toBe(true))
    expect((await findByRole('button', { name: 'Corriger' }) as HTMLButtonElement).disabled).toBe(false)
    // Une raison commune ne se dit qu'une fois.
    expect(container.textContent).toContain('Radier, Renouveler : Inscription radiée.')
  })
})
