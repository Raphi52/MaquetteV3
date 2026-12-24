// RECLAMER N'EXIGE QUE SA DECISION (lot 11 du plan-9ec7f16d, 23/12/2026 ; commun.tsx, decideSansValider) : « Radier une inscription » exige l'acte de radiation
// pour radier, pas pour reclamer, refuser ou mettre en attente -- RIG v2 l'admet a toute etape. Jumeau : radier sans acte ne part pas, le champ est rouge.
import { afterEach, describe, expect, it } from 'vitest'
import { cleanup, fireEvent, render, waitFor } from '@testing-library/react'
import { EcranGenere } from '../EcranGenere'
import type { DescripteurEcranVue, LigneEcranVue } from '../../plan/types'
import { installerFauxPont, retirerFauxPont } from '../../test/faux-pont'

afterEach(() => { cleanup(); retirerFauxPont() })

const d: DescripteurEcranVue = {
  code: 'PROC_RADINS', titre: 'Radier une inscription', forme: 'Fiche', sujet: 'inscriptions', recherche: 'Rechercher…', criteres: [],
  valider: 'Radier', rang: 2, etats: [{ code: 'AFaire', libelle: 'À radier', icone: 'a-traiter' }],
  groupes: ['Inscriptions'], marches: [], colonnes: [], parametres: [], gestes: [], lignes: [], parLot: false,
  sections: [
    { titre: 'Radiation', consigne: '', obligatoire: true, champs: [{ libelle: 'Code de l’acte', type: 'Texte', options: [], obligatoire: true }] },
    { titre: 'Décision', consigne: '', obligatoire: true, champs: [{ libelle: 'Décision', type: 'Liste', options: ['Radier', 'Réclamer', 'Refuser', 'Mettre en attente'], obligatoire: true }] },
  ],
}
const ligne: LigneEcranVue = { nom: 'Alpha Services', precisions: '', groupe: 'Inscriptions', etat: 'AFaire', faites: [], id: 'I1' }
const lu = (libelle: string) => ({ libelle, valeur: '', modifiable: true, colonnes: [], lignes: [] })
const saisie = (c: HTMLElement, libelle: string) => c.querySelector<HTMLInputElement>(`:is(input, select, textarea)[aria-label="${libelle}"]`)!

async function decider(decision: string) {
  const pont = installerFauxPont({
    'EcranGenere.Lignes': () => ({ mode: 'base', message: null, greffe: '9201', lignes: [ligne], exemples: [] }),
    'EcranGenere.Fiche': () => ({ mode: 'base', message: null, fiche: { procedure: 'PROC_RADINS', id: 'I1', nom: ligne.nom, lectureSeule: false, motif: null,
      sections: [{ titre: 'Radiation', champs: [lu('Code de l’acte')] }, { titre: 'Décision', champs: [lu('Décision')] }] } }),
    'EcranGenere.Geste': () => ({ fait: true, message: 'Enregistré.', sansEcrivain: false, ids: ['I1'] }),
  })
  const { container: c } = render(<EcranGenere descripteur={d} />)
  await waitFor(() => expect(c.querySelector('.rig-lm-identite__nom')).not.toBeNull())
  fireEvent.doubleClick(c.querySelector('.rig-lm-identite__nom')!.closest('tr')!)
  await waitFor(() => expect(c.textContent).toContain('Fiche lue dans la base du greffe 9201.'))
  fireEvent.change(saisie(c, 'Décision'), { target: { value: decision } })
  fireEvent.click([...c.querySelectorAll('button')].find((b) => b.textContent === 'Enregistrer')!)
  return { c, gestes: () => pont.appels.mock.calls.filter((x) => x[0] === 'EcranGenere.Geste') }
}

describe('Fiche : la décision qui ne valide pas', () => {
  it.each(['Réclamer', 'Refuser', 'Mettre en attente'])('« %s » part sans les champs de la validation', async (decision) => {
    const { gestes } = await decider(decision)
    await waitFor(() => expect(gestes()).toHaveLength(1))
  })
  it('« Radier » sans acte ne part pas : l’acte est en rouge', async () => {
    const { c, gestes } = await decider('Radier')
    await waitFor(() => expect(saisie(c, 'Code de l’acte').getAttribute('aria-invalid')).toBe('true'))
    expect(gestes()).toHaveLength(0)
  })
})
