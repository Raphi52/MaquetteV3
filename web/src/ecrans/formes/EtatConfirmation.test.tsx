// La CONFIRMATION d'un geste d'ETAT que RIG v2 fait confirmer (lot 16 du plan-0b5d53ce, 04/12/2026) : « Ajouter aux favoris » de
// « Requêtes métier » (« Ajouter la requete '…' à vos favoris ? », OPE_REQUETE.cs:187). Comme la File (FileConfirmation.test.tsx) : le
// geste ne part qu'apres « Oui », « Non » n'envoie rien, {lignes} cite la requete a l'ecran. Jumeau : « Exécuter », sans question, part
// aussitot.

import { afterEach, describe, expect, it } from 'vitest'
import { cleanup, fireEvent, render, waitFor } from '@testing-library/react'
import { EcranGenere, type VueLignesEcran } from '../EcranGenere'
import type { DescripteurEcranVue, LigneEcranVue } from '../../plan/types'
import { installerFauxPont, retirerFauxPont } from '../../test/faux-pont'

afterEach(() => { cleanup(); retirerFauxPont() })

const QUESTION = "Ajouter la requete '{lignes}' à vos favoris ?"

const descripteur: DescripteurEcranVue = {
  code: 'PROC_REQUETES', titre: 'Requetes metier', forme: 'Etat', sujet: 'requêtes', recherche: 'Rechercher…',
  criteres: ['Requête', 'Domaine', 'Favoris'], valider: 'Exécuter', rang: 7,
  etats: [
    { code: 'AFaire', libelle: 'Critères à saisir', icone: 'a-traiter' },
    { code: 'EnCours', libelle: 'En cours', icone: 'saisie-manuelle' },
    { code: 'Validee', libelle: 'Prête à exécuter', icone: 'validee' },
  ],
  groupes: ['Requêtes préparées'], marches: [], sections: [],
  colonnes: [{ libelle: 'Requête', type: 'Texte' }, { libelle: 'Domaine', type: 'Texte' }],
  parametres: [{ libelle: 'Requête', type: 'Texte' }],
  gestes: ['Exécuter', 'Ajouter aux favoris'],
  confirmations: { 'Ajouter aux favoris': QUESTION },
  lignes: [],
} as unknown as DescripteurEcranVue

const ligne: LigneEcranVue = {
  nom: 'Affaires du banc lot 4', precisions: 'domaine BANC', groupe: 'Requêtes préparées', etat: 'Validee', faites: [], id: '400001',
  valeurs: ['Affaires du banc lot 4', 'BANC'],
} as LigneEcranVue
const base = (lignes: LigneEcranVue[]): VueLignesEcran => ({ mode: 'base', message: null, greffe: '9201', lignes, exemples: [] })
const fait = () => ({ fait: true, message: 'Fait.', sansEcrivain: false, ids: ['400001'] })
const bouton = (c: HTMLElement, texte: string) => [...c.querySelectorAll('button')].find((b) => b.textContent === texte)
const gestesEnvoyes = (pont: ReturnType<typeof installerFauxPont>) => pont.appels.mock.calls.filter((c) => c[0] === 'EcranGenere.Geste')

describe('Etat : un geste que RIG v2 fait confirmer', () => {
  it('« Ajouter aux favoris » pose la question de RIG v2 avec la requête ; « Non » n’envoie rien, « Oui » envoie le geste', async () => {
    const pont = installerFauxPont({ 'EcranGenere.Lignes': () => base([ligne]), 'EcranGenere.Geste': fait })
    const { container } = render(<EcranGenere descripteur={descripteur} />)
    await waitFor(() => expect(container.textContent).toContain('Affaires du banc lot 4'))
    fireEvent.click(bouton(container, 'Ajouter aux favoris')!)
    expect(container.textContent).toContain("Ajouter la requete 'Affaires du banc lot 4' à vos favoris ?")
    expect(gestesEnvoyes(pont)).toHaveLength(0)
    fireEvent.click(bouton(container, 'Non')!)
    expect(container.textContent).not.toContain('à vos favoris ?')
    expect(gestesEnvoyes(pont)).toHaveLength(0)
    fireEvent.click(bouton(container, 'Ajouter aux favoris')!)
    fireEvent.click(bouton(container, 'Oui')!)
    await waitFor(() => expect(gestesEnvoyes(pont)).toHaveLength(1))
    expect(gestesEnvoyes(pont)[0]).toEqual(expect.arrayContaining(['Agir', 'Ajouter aux favoris', ['400001']]))
  })

  it('jumeau : « Exécuter », sans question dans RIG v2, part aussitôt', async () => {
    const pont = installerFauxPont({ 'EcranGenere.Lignes': () => base([ligne]), 'EcranGenere.Geste': fait })
    const { container } = render(<EcranGenere descripteur={descripteur} />)
    await waitFor(() => expect(container.textContent).toContain('Affaires du banc lot 4'))
    fireEvent.click(bouton(container, 'Exécuter')!)
    await waitFor(() => expect(gestesEnvoyes(pont)).toHaveLength(1))
    expect(gestesEnvoyes(pont)[0]).toEqual(expect.arrayContaining(['Agir', 'Exécuter', ['400001']]))
    expect(container.textContent).not.toContain('à vos favoris ?')
  })
})
