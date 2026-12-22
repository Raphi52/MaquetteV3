// L'ECRAN OUVERT SUR UN GROUPE (plan-2e5c5f29, lot 1) : une entree du menu a groupe (EntreeMenu.Groupe, Pont/MenuAccueil.cs) --
// « Ordonnances du juge-commissaire » -- ouvre « Modifier une instance » avec la puce de son groupe posee d'office (facettes.ts,
// GroupeOuvert) : seules ses lignes se montrent, et l'agent retire le filtre comme un autre. Jumeaux : sans groupe, toute la liste ;
// un groupe que le descripteur ne porte pas n'est pas pose.
import { afterEach, describe, expect, it } from 'vitest'
import { cleanup, fireEvent, render, waitFor } from '@testing-library/react'
import { EcranGenere } from '../EcranGenere'
import type { DescripteurEcranVue, LigneEcranVue } from '../../plan/types'
import { installerFauxPont, retirerFauxPont } from '../../test/faux-pont'

afterEach(() => { cleanup(); retirerFauxPont() })

const ligne = (id: string, nom: string, role: string, groupe: string): LigneEcranVue =>
  ({ nom, precisions: `Rôle ${role}`, groupe, etat: 'AFaire', faites: [], id })
const lignes = [
  ligne('1', 'ALPHA', '2026R00001', 'Référés'), ligne('2', 'BETA', '2026OP00002', 'Ordonnances présidentielles'),
  ligne('3', 'GAMMA', '2026JC00003', 'Juge-commissaire'), ligne('4', 'DELTA', '2026JC00004', 'Juge-commissaire'),
  ligne('5', 'EPSILON', '2026J00005', 'Contentieux'),
]
const instance: DescripteurEcranVue = {
  code: 'ECRAN_TEST', titre: 'Modifier une instance', forme: 'Fiche', sujet: 'instances judiciaires', recherche: 'Rechercher une instance…',
  criteres: [], valider: 'Valider', rang: 2, marches: [], sections: [], colonnes: [], parametres: [], gestes: [], lignes: [],
  groupes: ['Juge-commissaire', 'Ordonnances présidentielles', 'Contentieux', 'Référés', 'Injonctions de payer', 'Instances de PC'],
  etats: [{ code: 'AFaire', libelle: 'À modifier', icone: 'a-traiter' }],
}

async function ouvrir(groupe?: string | null) {
  installerFauxPont({
    'EcranGenere.Lignes': () => ({ mode: 'base', message: null, greffe: '3801', lignes, exemples: [] }),
    'EcranGenere.Fiche': () => ({ mode: 'base', message: null, fiche: null }),
  })
  const { container } = render(<EcranGenere descripteur={instance} groupe={groupe} />)
  const noms = () => [...container.querySelectorAll('.rig-lm-identite__nom')].map((n) => n.textContent)
  await waitFor(() => expect(container.querySelector('.rig-lm-identite__nom')).not.toBeNull())
  return { container, noms, jetons: () => [...container.querySelectorAll<HTMLButtonElement>('.rig-lm-jeton')] }
}

describe('un ecran ouvert sur un groupe par le menu', () => {
  it('ne montre que les lignes du groupe, sa puce posee ; la retirer rend toute la liste', async () => {
    const e = await ouvrir('Juge-commissaire')
    expect([e.noms(), e.jetons().map((j) => j.textContent)]).toEqual([['GAMMA', 'DELTA'], ['juge-commissaire']])
    fireEvent.click(e.jetons()[0]!)
    expect([e.noms(), e.jetons()]).toEqual([['ALPHA', 'BETA', 'GAMMA', 'DELTA', 'EPSILON'], []])
  })

  it('jumeau : ouvert sans groupe (son entree sans groupe, ou d\'ailleurs), toute la liste et aucun filtre pose', async () => {
    const e = await ouvrir(null)
    expect([e.noms(), e.jetons()]).toEqual([['ALPHA', 'BETA', 'GAMMA', 'DELTA', 'EPSILON'], []])
  })

  it('jumeau : un groupe que le descripteur ne porte pas (l\'ancien « Au fond ») n\'est pas pose', async () => {
    const e = await ouvrir('Au fond')
    expect([e.noms(), e.jetons()]).toEqual([['ALPHA', 'BETA', 'GAMMA', 'DELTA', 'EPSILON'], []])
  })
})
