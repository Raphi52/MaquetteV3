// UN ETAT SANS LIGNE (lot 18 du plan-9ec7f16d, 26/12/2026) : la base est branchee et ne rend aucune ligne pour ces parametres ; RIG v2 edite l'etat
// quand meme, le geste part donc a l'ecrivain (qui l'edite vide, ou refuse avec son motif). L'ecran repondait « Démonstration ».
// Jumeaux : sans base (mode demonstration), ou vide par le seul filtre de l'ecran, rien ne part.

import { afterEach, describe, expect, it } from 'vitest'
import { cleanup, fireEvent, render, waitFor } from '@testing-library/react'
import { EcranGenere, type VueLignesEcran } from '../EcranGenere'
import type { DescripteurEcranVue, LigneEcranVue } from '../../plan/types'
import { installerFauxPont, retirerFauxPont } from '../../test/faux-pont'

afterEach(() => { cleanup(); retirerFauxPont() })

const descripteur: DescripteurEcranVue = {
  code: 'PROC_TEST_ETATVIDE', titre: 'Statistiques test', forme: 'Etat', sujet: 'lignes', recherche: 'Rechercher…', criteres: [],
  valider: 'Éditer', rang: 5, etats: [{ code: 'Validee', libelle: 'Lignes', icone: 'validee' }],
  groupes: ['Registre'], marches: [], gestes: ['Éditer'], lignes: [], sections: [],
  parametres: [{ libelle: 'Exercice', type: 'Texte', options: [] }],
  colonnes: [{ libelle: 'Libellé', type: 'Texte', options: [] }],
}
const ligne: LigneEcranVue = { nom: 'Alpha', precisions: '', groupe: 'Registre', etat: 'Validee', faites: [], id: '1', valeurs: ['Alpha'] }
const vue = (mode: string, lignes: LigneEcranVue[]) => ({ mode, message: null, greffe: '3801', lignes, exemples: [] }) as unknown as VueLignesEcran
const envoyes = (pont: ReturnType<typeof installerFauxPont>) => pont.appels.mock.calls.filter((c) => c[0] === 'EcranGenere.Geste')

async function ouvrir(lue: VueLignesEcran, attendu: string) {
  const pont = installerFauxPont({ 'EcranGenere.Lignes': () => lue, 'EcranGenere.Geste': () => ({ fait: true, message: 'État placé.', sansEcrivain: false, ids: [] }) })
  const { container } = render(<EcranGenere descripteur={descripteur} />)
  await waitFor(() => expect(container.querySelector('tbody')!.textContent).toContain(attendu))
  const editer = () => fireEvent.click([...container.querySelectorAll('button')].find((b) => b.textContent === 'Éditer')!)
  return { pont, container, editer }
}

describe('Etat : aucune ligne', () => {
  it('aucune ligne dans la base : le geste part, sans ligne, avec les paramètres saisis', async () => {
    const { pont, container, editer } = await ouvrir(vue('base', []), 'Aucune ligne dans la base du greffe.')
    fireEvent.change(container.querySelector('aside [aria-label="Exercice"]')!, { target: { value: '2026' } })
    editer()
    await waitFor(() => expect(container.textContent).toContain('État placé.'))
    expect(envoyes(pont)).toHaveLength(1)
    expect(envoyes(pont)[0]).toEqual(['EcranGenere.Geste', 'PROC_TEST_ETATVIDE', 'Statistiques test', 'Agir', 'Éditer', [], { Exercice: '2026' }])
  })

  it('jumeau : sans base, la démonstration', async () => {
    const { pont, container, editer } = await ouvrir(vue('demo', []), 'Aucune ligne')
    editer()
    await waitFor(() => expect(container.textContent).toContain('Démonstration : rien n’est enregistré'))
    expect(envoyes(pont)).toHaveLength(0)
  })

  it('jumeau : des lignes en base que le seul filtre de l’écran masque, rien ne part', async () => {
    const { pont, container, editer } = await ouvrir(vue('base', [ligne]), 'Alpha')
    fireEvent.change(container.querySelector('input[placeholder="Rechercher…"]')!, { target: { value: 'zzz' } })
    await waitFor(() => expect(container.querySelector('tbody')!.textContent).toContain('Rien pour ces paramètres.'))
    editer()
    await waitFor(() => expect(container.textContent).toContain('aucun état n’est produit'))
    expect(envoyes(pont)).toHaveLength(0)
  })
})
