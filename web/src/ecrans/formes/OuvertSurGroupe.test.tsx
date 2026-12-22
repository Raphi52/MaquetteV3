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

async function ouvrir(groupe?: string | null, lues = lignes) {
  installerFauxPont({
    'EcranGenere.Lignes': () => ({ mode: 'base', message: null, greffe: '3801', lignes: lues, exemples: [] }),
    'EcranGenere.Fiche': () => ({ mode: 'base', message: null, fiche: null }),
  })
  const { container } = render(<EcranGenere descripteur={instance} groupe={groupe} />)
  const noms = () => [...container.querySelectorAll('.rig-lm-identite__nom')].map((n) => n.textContent)
  await waitFor(() => expect(container.querySelector('.rig-lm-identite__nom')).not.toBeNull())
  return {
    container, noms, jetons: () => [...container.querySelectorAll<HTMLButtonElement>('.rig-lm-jeton')],
    puces: () => [...container.querySelectorAll('.rig-lm-suggestions .rig-lm-vue')].map((p) => p.textContent),
  }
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

  // Vu sur la capture du lot 1 (plan-2e5c5f29) : ouvert sur « Juge-commissaire », la rangee montrait ordonnances presidentielles, contentieux,
  // injonctions de payer et instances de PC, mais pas « Référés », alors que ses lignes etaient lues (« Référés : les 200 premières lignes sur
  // 342 »). Cause : facettes.ts ne montrait que quatre puces de groupe non posees ; le sixieme groupe ne s'atteignait plus qu'en l'ecrivant.
  // Entree qui fait echouer ce test si la correction est fausse : six groupes declares et lus, « Référés » le dernier dans l'ordre des lignes.
  it('chaque groupe que le descripteur declare et que les lignes portent a sa puce, le sixieme compris', async () => {
    const six = [
      ligne('1', 'GAMMA', '2026JC00003', 'Juge-commissaire'), ligne('2', 'BETA', '2026OP00002', 'Ordonnances présidentielles'),
      ligne('3', 'EPSILON', '2026J00005', 'Contentieux'), ligne('4', 'ZETA', '2026IP00006', 'Injonctions de payer'),
      ligne('5', 'ETA', '2026PC00007', 'Instances de PC'), ligne('6', 'ALPHA', '2026R00001', 'Référés'),
    ]
    const e = await ouvrir('Juge-commissaire', six)
    expect(e.puces().filter((p) => !/^\d{4}/.test(p ?? ''))).toEqual(
      ['juge-commissaire 1', 'ordonnances présidentielles 1', 'contentieux 1', 'injonctions de payer 1', 'instances de PC 1', 'référés 1'])
  })

  it('jumeau : un groupe declare sans aucune ligne lue n\'a pas de puce', async () => {
    const e = await ouvrir(null)
    expect(e.puces().filter((p) => !/^\d{4}/.test(p ?? ''))).toEqual(
      ['référés 1', 'ordonnances présidentielles 1', 'juge-commissaire 2', 'contentieux 1'])
  })
})
