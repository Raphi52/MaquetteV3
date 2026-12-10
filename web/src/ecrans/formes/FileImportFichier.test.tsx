// L'IMPORT D'UN FICHIER dans une File (lot 8 du plan-0b5d53ce, 03/12/2026) : « Importer un nouveau fichier » de « Intégrer des créances »
// (OPE_INTEGRER_INTEGCREANCE.cs:79-91) AJOUTE a la file sans ligne cochee. Le fichier se choisit sur le poste dans un champ Fichier
// (« nom|contenu en base64 ») et part en geste Ajouter, sans identifiant (descripteur.gesteAjout). Refuse, le champ passe en rouge avec le
// message de RIG v2 ; un fichier non choisi et exige ne part pas. Jumeau : les gestes en lot restent grises sans ligne cochee.

import { afterEach, describe, expect, it } from 'vitest'
import { cleanup, fireEvent, render, waitFor } from '@testing-library/react'
import { EcranGenere, type VueLignesEcran } from '../EcranGenere'
import type { DescripteurEcranVue, LigneEcranVue } from '../../plan/types'
import { installerFauxPont, retirerFauxPont } from '../../test/faux-pont'

afterEach(() => { cleanup(); retirerFauxPont() })

const IMPORTER = 'Importer un nouveau fichier'
const CHAMP = 'Fichier de créances'

function descripteur(partiel: Partial<DescripteurEcranVue> = {}): DescripteurEcranVue {
  return {
    code: 'PROC_TEST_IMPORT', titre: 'Intégrer test', forme: 'File', sujet: 'créances', recherche: 'Rechercher…',
    criteres: [], valider: 'Intégrer les créances sélectionnées', rang: 6,
    etats: [{ code: 'AFaire', libelle: 'À intégrer', icone: 'a-traiter' }, { code: 'EnCours', libelle: 'En erreur', icone: 'rejetee' }],
    groupes: ['Admissions'], marches: [], sections: [], colonnes: [],
    parametres: [{ libelle: CHAMP, type: 'Fichier', options: [] }],
    gestes: ['Intégrer les créances sélectionnées', 'Supprimer le fichier'], gesteAjout: IMPORTER,
    lignes: [],
    ...partiel,
  }
}

const ligne: LigneEcranVue = { nom: 'CREANCIER A', precisions: 'PC 2023RJ0021', groupe: 'Admissions', etat: 'AFaire', faites: [], id: '41' }
const base = (lignes: LigneEcranVue[]): VueLignesEcran => ({ mode: 'base', message: null, greffe: '3801', lignes, exemples: [] })
const bouton = (c: HTMLElement, texte: string) => [...c.querySelectorAll('button')].find((b) => b.textContent === texte)
const gestesEnvoyes = (pont: ReturnType<typeof installerFauxPont>) => pont.appels.mock.calls.filter((c) => c[0] === 'EcranGenere.Geste')

async function choisir(container: HTMLElement, nom: string, contenu: string) {
  await waitFor(() => expect(container.querySelector(`input[type="file"][aria-label="${CHAMP}"]`)).not.toBeNull())
  const champ = container.querySelector<HTMLInputElement>(`input[type="file"][aria-label="${CHAMP}"]`)!
  fireEvent.change(champ, { target: { files: [new File([contenu], nom, { type: 'text/plain' })] } })
  await waitFor(() => expect(container.textContent).toContain(nom))
}

describe('File : importer un fichier sans ligne cochée', () => {
  it('le fichier choisi part en geste Ajouter, sans identifiant, « nom|base64 »', async () => {
    const pont = installerFauxPont({
      'EcranGenere.Lignes': () => base([ligne]),
      'EcranGenere.Geste': () => ({ fait: true, message: '2 créances importées.', sansEcrivain: false, ids: ['42', '43'] }),
    })
    const { container } = render(<EcranGenere descripteur={descripteur()} />)
    await choisir(container, 'cabinet.txt', 'CIP')
    expect(bouton(container, IMPORTER)!.disabled).toBe(false)
    // Jumeau : sans ligne cochee, les gestes en lot ne s'offrent pas (pas de barre de selection) ; l'import, au pied, si.
    expect(bouton(container, 'Intégrer les créances sélectionnées')).toBeUndefined()
    fireEvent.click(bouton(container, IMPORTER)!)
    await waitFor(() => expect(pont.appels).toHaveBeenCalledWith('EcranGenere.Geste', 'PROC_TEST_IMPORT', 'Intégrer test', 'Ajouter', IMPORTER, [],
      { [CHAMP]: `cabinet.txt|${btoa('CIP')}` }))
    await waitFor(() => expect(container.textContent).toContain('2 créances importées.'))
  })

  it('refusé par RIG v2 : le champ « Fichier de créances » passe en rouge avec son message', async () => {
    installerFauxPont({
      'EcranGenere.Lignes': () => base([ligne]),
      'EcranGenere.Geste': () => ({
        fait: false, message: 'Format de fichier non reconnu.', sansEcrivain: false, ids: [],
        erreurs: [{ champ: CHAMP, message: 'Format de fichier non reconnu.' }],
      }),
    })
    const { container } = render(<EcranGenere descripteur={descripteur()} />)
    await choisir(container, 'inconnu.txt', 'AUTRE FORMAT')
    fireEvent.click(bouton(container, IMPORTER)!)
    await waitFor(() => expect(container.querySelector(`input[aria-label="${CHAMP}"]`)!.getAttribute('aria-invalid')).toBe('true'))
    expect(container.textContent).toContain('Format de fichier non reconnu.')
  })

  // Les editions mises dans la file par le geste (les avis d'admission : lot 8 du plan-0b5d53ce, 04/12/2026) se montrent sous son message,
  // comme le recapitulatif d'une Saisie ; jumeau : un geste qui n'en pose aucune ne montre pas de tableau.
  it('« Intégrer » : les avis mis dans la file s’affichent dans le tableau des éditions ; sans édition, aucun tableau', async () => {
    let editions = [
      { document: 'Avis au créancier / mandataire', destinataire: 'CREANCIER A', file: 'AMITEL', etat: 'à générer', produite: false },
      { document: 'Bordereau d’admission de créances', destinataire: 'Document interne', file: '', etat: 'à générer', produite: false },
    ]
    installerFauxPont({
      'EcranGenere.Lignes': () => base([ligne]),
      'EcranGenere.Geste': () => ({ fait: true, message: '1 créance intégrée.', sansEcrivain: false, ids: ['41'], editions }),
    })
    const { container } = render(<EcranGenere descripteur={descripteur()} />)
    const ligneDe = () => [...container.querySelectorAll('tr')].find((tr) => tr.querySelector('.rig-lm-identite__nom')?.textContent === 'CREANCIER A')
    await waitFor(() => expect(ligneDe()).toBeDefined())
    const table = () => container.querySelector('table[aria-label="Éditions mises dans la file"]')
    expect(table()).toBeNull()
    fireEvent.click(ligneDe()!.querySelector('input[type=checkbox]')!)
    fireEvent.click(bouton(container, 'Intégrer les créances sélectionnées')!)
    await waitFor(() => expect(table()).not.toBeNull())
    expect(table()!.textContent).toContain('Avis au créancier / mandataire')
    expect(table()!.textContent).toContain('CREANCIER A')
    expect(table()!.textContent).toContain('Bordereau d’admission de créances')
    expect(table()!.textContent).toContain('immédiate')
    // Jumeau : le geste suivant ne pose aucune edition, le tableau disparait.
    editions = []
    await waitFor(() => expect(ligneDe()).toBeDefined())
    fireEvent.click(ligneDe()!.querySelector('input[type=checkbox]')!)
    fireEvent.click(bouton(container, 'Supprimer le fichier')!)
    await waitFor(() => expect(table()).toBeNull())
  })

  it('un fichier exigé et non choisi ne part pas : le champ est en rouge', async () => {
    const pont = installerFauxPont({ 'EcranGenere.Lignes': () => base([ligne]), 'EcranGenere.Geste': () => ({ fait: true, message: 'Fait.', sansEcrivain: false, ids: [] }) })
    const d = descripteur({ parametres: [{ libelle: CHAMP, type: 'Fichier', options: [], obligatoire: true }] })
    const { container } = render(<EcranGenere descripteur={d} />)
    await waitFor(() => expect(bouton(container, IMPORTER)).toBeDefined())
    fireEvent.click(bouton(container, IMPORTER)!)
    await waitFor(() => expect(container.querySelector(`input[aria-label="${CHAMP}"]`)!.getAttribute('aria-invalid')).toBe('true'))
    expect(gestesEnvoyes(pont)).toHaveLength(0)
  })
})
