// La CONFIRMATION d'un geste de File que RIG v2 fait confirmer (lot 6 du plan « Copie de dev de RIG v3 enrichie ») : « Annuler » un
// travail d'impression (« Etes-vous sûr de vouloir annuler les travaux sélectionnés ? », OPE_RESULTAT_IMP.cs:479), « Relancer autre
// imprimante » (:324, l'imprimante choisie dans la question), « Vider » une file PaperCut (OPE_VUE_GLOBALE.cs:90-96, l'imprimante de la
// ligne). Le descripteur porte la question (confirmations) : le geste ne part qu'apres « Oui », « Non » n'envoie rien. Un geste sans
// question part aussitot (jumeau). Une question dont une saisie qu'elle cite est vide ne se pose pas : le geste part, l'ecrivain le
// refuse avec le message de RIG v2 (la boite n'accepte pas de valeur vide).

import { afterEach, describe, expect, it } from 'vitest'
import { cleanup, fireEvent, render, waitFor } from '@testing-library/react'
import { EcranGenere, type VueLignesEcran } from '../EcranGenere'
import type { DescripteurEcranVue, LigneEcranVue } from '../../plan/types'
import { installerFauxPont, retirerFauxPont } from '../../test/faux-pont'

afterEach(() => { cleanup(); retirerFauxPont() })

const QUESTION_ANNULER = 'Etes-vous sûr de vouloir annuler les travaux sélectionnés ?'

function descripteur(partiel: Partial<DescripteurEcranVue>): DescripteurEcranVue {
  return {
    code: 'ECRAN_TEST', titre: 'Suivi test', forme: 'File', sujet: 'travaux', recherche: 'Rechercher…',
    criteres: [], valider: 'Relancer', rang: 1,
    etats: [
      { code: 'AFaire', libelle: 'En attente', icone: 'a-traiter' },
      { code: 'EnCours', libelle: 'En impression', icone: 'saisie-manuelle' },
      { code: 'Validee', libelle: 'Réussie', icone: 'validee' },
      { code: 'Rejetee', libelle: 'En erreur', icone: 'rejetee' },
    ],
    groupes: ['Impressions'], marches: [], sections: [], colonnes: [], parametres: [],
    gestes: ['Relancer', 'Annuler'], etatsGestes: { Relancer: ['Rejetee'], Annuler: ['Rejetee'] },
    confirmations: { Annuler: QUESTION_ANNULER },
    lignes: [], membres: [], enOnglets: false,
    ...partiel,
  }
}

const ligne: LigneEcranVue = { nom: 'Travail 300021 · Relance LRAR', precisions: 'ImpressionEchouee', groupe: 'Impressions', etat: 'Rejetee', faites: [], id: '300021' }
const base = (lignes: LigneEcranVue[]): VueLignesEcran => ({ mode: 'base', message: null, greffe: '9201', lignes, exemples: [] })
const fait = () => ({ fait: true, message: 'Fait.', sansEcrivain: false, ids: ['300021'] })
const bouton = (c: HTMLElement, texte: string) => [...c.querySelectorAll('button')].find((b) => b.textContent === texte)
const gestesEnvoyes = (pont: ReturnType<typeof installerFauxPont>) => pont.appels.mock.calls.filter((c) => c[0] === 'EcranGenere.Geste')

async function cocher(container: HTMLElement) {
  await waitFor(() => expect(container.querySelector('tbody input[type="checkbox"]')).not.toBeNull())
  fireEvent.click(container.querySelector('tbody input[type="checkbox"]')!)
}

describe('File : un geste que RIG v2 fait confirmer', () => {
  it('« Annuler » pose la question de RIG v2 ; « Non » n’envoie rien, « Oui » envoie le geste', async () => {
    const pont = installerFauxPont({ 'EcranGenere.Lignes': () => base([ligne]), 'EcranGenere.Geste': fait })
    const { container } = render(<EcranGenere descripteur={descripteur({})} />)
    await cocher(container)
    fireEvent.click(bouton(container, 'Annuler')!)
    expect(container.textContent).toContain(QUESTION_ANNULER)
    expect(gestesEnvoyes(pont)).toHaveLength(0)
    fireEvent.click(bouton(container, 'Non')!)
    expect(container.textContent).not.toContain(QUESTION_ANNULER)
    expect(gestesEnvoyes(pont)).toHaveLength(0)
    fireEvent.click(bouton(container, 'Annuler')!)
    fireEvent.click(bouton(container, 'Oui')!)
    await waitFor(() => expect(pont.appels).toHaveBeenCalledWith('EcranGenere.Geste', 'ECRAN_TEST', 'Impressions', 'Agir', 'Annuler', ['300021'], {}))
  })

  it('jumeau : « Relancer », sans question dans RIG v2, part aussitôt', async () => {
    const pont = installerFauxPont({ 'EcranGenere.Lignes': () => base([ligne]), 'EcranGenere.Geste': fait })
    const { container } = render(<EcranGenere descripteur={descripteur({})} />)
    await cocher(container)
    fireEvent.click(bouton(container, 'Relancer')!)
    await waitFor(() => expect(pont.appels).toHaveBeenCalledWith('EcranGenere.Geste', 'ECRAN_TEST', 'Impressions', 'Agir', 'Relancer', ['300021'], {}))
    expect(container.textContent).not.toContain('Etes-vous sûr')
  })

  it('le menu de la ligne passe aussi par la question', async () => {
    const pont = installerFauxPont({ 'EcranGenere.Lignes': () => base([ligne]), 'EcranGenere.Geste': fait })
    const { container } = render(<EcranGenere descripteur={descripteur({})} />)
    await waitFor(() => expect(container.querySelector('tbody input[type="checkbox"]')).not.toBeNull())
    fireEvent.click(container.querySelector('button[aria-label="Actions — Travail 300021 · Relance LRAR"]')!)
    fireEvent.click([...container.querySelectorAll('[role="menu"] button')].find((x) => x.textContent === 'Annuler')!)
    expect(container.textContent).toContain(QUESTION_ANNULER)
    expect(gestesEnvoyes(pont)).toHaveLength(0)
  })

  it('la question cite la saisie de l’action ({Autre imprimante}) ; vide, elle ne se pose pas et le geste part', async () => {
    const pont = installerFauxPont({ 'EcranGenere.Lignes': () => base([ligne]), 'EcranGenere.Geste': fait })
    const d = descripteur({
      gestes: ['Relancer autre imprimante'], etatsGestes: { 'Relancer autre imprimante': ['Rejetee'] },
      parametres: [{ libelle: 'Autre imprimante', type: 'Texte', options: [] }],
      confirmations: { 'Relancer autre imprimante': "Etes-vous sûr de vouloir imprimer sur l'imprimante {Autre imprimante} ? " },
    })
    const { container } = render(<EcranGenere descripteur={d} />)
    await cocher(container)
    fireEvent.change(container.querySelector('input[aria-label="Autre imprimante"]')!, { target: { value: 'IMP-ETAGE' } })
    fireEvent.click(bouton(container, 'Relancer autre imprimante')!)
    expect(container.textContent).toContain("Etes-vous sûr de vouloir imprimer sur l'imprimante IMP-ETAGE ?")
    fireEvent.click(bouton(container, 'Oui')!)
    await waitFor(() => expect(pont.appels).toHaveBeenCalledWith('EcranGenere.Geste', 'ECRAN_TEST', 'Impressions', 'Agir',
      'Relancer autre imprimante', ['300021'], { 'Autre imprimante': 'IMP-ETAGE' }))
    fireEvent.change(container.querySelector('input[aria-label="Autre imprimante"]')!, { target: { value: '' } })
    await cocher(container)
    fireEvent.click(bouton(container, 'Relancer autre imprimante')!)
    await waitFor(() => expect(gestesEnvoyes(pont)).toHaveLength(2))
    expect(bouton(container, 'Oui')).toBeUndefined()
  })

  it('la question cite les lignes visées ({lignes}) : « Vider » une file PaperCut', async () => {
    installerFauxPont({
      'EcranGenere.Lignes': () => base([{ nom: 'IMP-GREFFE', precisions: '2 impressions', groupe: 'Imprimantes', etat: 'AFaire', faites: [], id: 'banc.ecrans|IMP-GREFFE' }]),
      'EcranGenere.Geste': fait,
    })
    const d = descripteur({
      groupes: ['Imprimantes'], gestes: ['Imprimer', 'Vider'], etatsGestes: {},
      confirmations: { Vider: "Etes-vous sûr de vouloir vider le papercut de l'imprimante : {lignes}" },
    })
    const { container } = render(<EcranGenere descripteur={d} />)
    await cocher(container)
    fireEvent.click(bouton(container, 'Vider')!)
    expect(container.textContent).toContain("Etes-vous sûr de vouloir vider le papercut de l'imprimante : IMP-GREFFE")
  })
})
