// La CONFIRMATION d'un geste d'ETAT que RIG v2 fait confirmer (lot 16 du plan-0b5d53ce, 04/12/2026) : « Ajouter aux favoris » de
// « Requêtes métier » (« Ajouter la requete '…' à vos favoris ? », OPE_REQUETE.cs:187). Comme la File (FileConfirmation.test.tsx) : le
// geste ne part qu'apres « Oui », « Non » n'envoie rien, {lignes} cite la requete a l'ecran. Jumeau : « Exécuter », sans question, part
// aussitot.

import { afterEach, describe, expect, it } from 'vitest'
import { cleanup, fireEvent, render, waitFor } from '@testing-library/react'
import { EcranGenere, type VueLignesEcran } from '../EcranGenere'
import type { DescripteurEcranVue, LigneEcranVue } from '../../plan/types'
import { installerFauxPont, retirerFauxPont } from '../../test/faux-pont'
import { cellulesDonnees, premiereDonnee } from '../../test/cellules'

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

// LA GRILLE D'UN ETAT AUX COLONNES DU DESCRIPTEUR (repasse du lot 46, 10/12/2026) : elle porte rig-eg-colonnes, la classe qui lui donne des
// colonnes a la largeur de leurs valeurs (wwwroot/rig-ecrans-generes.css ; le Journal des ventes coupait « 31/10... » en mise en page
// fixe). La largeur se mesure a l'ecran (capture du lot 46) ; ce test garde la classe. Jumeau : la liste a identite d'une File n'en a pas.
describe('Etat : la grille aux colonnes du descripteur', () => {
  it('porte rig-eg-colonnes, chaque cellule a sa valeur entiere en bulle', async () => {
    installerFauxPont({ 'EcranGenere.Lignes': () => base([ligne]), 'EcranGenere.Chercher': () => base([ligne]) })
    const { container: c } = render(<EcranGenere descripteur={descripteur} />)
    await waitFor(() => expect(premiereDonnee(c)?.textContent).toBe('Affaires du banc lot 4'))
    const table = c.querySelector('table.rig-eg-table')!
    expect(table.classList.contains('rig-eg-colonnes')).toBe(true)
    expect(cellulesDonnees(c.querySelector('tbody tr'))[1]!.getAttribute('title')).toBe('BANC')
  })

  it('jumeau : la liste à identité d’une File ne la porte pas', async () => {
    const file = { ...descripteur, forme: 'File' } as DescripteurEcranVue
    installerFauxPont({ 'EcranGenere.Lignes': () => base([ligne]), 'EcranGenere.Chercher': () => base([ligne]) })
    const { container: c } = render(<EcranGenere descripteur={file} />)
    await waitFor(() => expect(c.querySelector('table.rig-eg-table tbody tr')).not.toBeNull())
    expect(c.querySelector('table.rig-eg-table')!.classList.contains('rig-eg-colonnes')).toBe(false)
  })
})

// LA TABLE DES LIGNES D'UNE LISTE A IDENTITE (TableLignes : File, Audience, Operation...), repasse du lot 46 (10/12/2026) : Groupe et Etat
// a la largeur de leur contenu (rig-eg-ajuste), le nom et ses precisions prennent le reste (rig-eg-lignes, wwwroot/rig-ecrans-generes.css).
// Avant, 24 % et 18 % fixes : Gestion commerciale serrait le nom dans 481 px sur 1 008 (mesure a l'ecran, capture du lot 46). La largeur se
// mesure a l'ecran ; ce test garde les classes dont la regle depend. Jumeau : la grille d'un Etat, aux colonnes du descripteur, ne les porte pas.
describe('Liste à identité : État à la largeur de son contenu', () => {
  it('la table d’une File porte rig-eg-lignes, sa colonne État rig-eg-ajuste, sans largeur fixe', async () => {
    const file = { ...descripteur, forme: 'File', groupes: ['Requêtes préparées', 'Autres'] } as DescripteurEcranVue
    installerFauxPont({ 'EcranGenere.Lignes': () => base([ligne]), 'EcranGenere.Chercher': () => base([ligne]) })
    const { container: c } = render(<EcranGenere descripteur={file} />)
    await waitFor(() => expect(c.querySelector('table.rig-eg-table tbody tr td')).not.toBeNull())
    const table = c.querySelector('table.rig-eg-table')!
    expect(table.classList.contains('rig-eg-lignes')).toBe(true)
    expect([...table.querySelectorAll('thead th.rig-eg-ajuste')].map((th) => th.textContent)).toEqual(['État'])
    const rangee = [...table.querySelectorAll('tbody tr')].find((tr) => tr.textContent?.includes('Affaires du banc lot 4'))!
    expect([...rangee.querySelectorAll('td.rig-eg-ajuste')].map((td) => td.textContent)).toEqual(['Prête à exécuter'])
    // Le groupe se lit a la suite des precisions, et se filtre d'une puce.
    expect(rangee.querySelector('.rig-lm-identite__objet')!.textContent).toMatch(/ · Requêtes préparées$/)
    expect([...table.querySelectorAll('col')].some((col) => col.style.width.endsWith('%'))).toBe(false)
  })

  it('jumeau : la grille d’un État ne les porte pas', async () => {
    installerFauxPont({ 'EcranGenere.Lignes': () => base([ligne]), 'EcranGenere.Chercher': () => base([ligne]) })
    const { container: c } = render(<EcranGenere descripteur={descripteur} />)
    await waitFor(() => expect(premiereDonnee(c)?.textContent).toBe('Affaires du banc lot 4'))
    const table = c.querySelector('table.rig-eg-table')!
    expect(table.classList.contains('rig-eg-lignes')).toBe(false)
    expect(table.querySelector('.rig-eg-ajuste')).toBeNull()
  })
})
