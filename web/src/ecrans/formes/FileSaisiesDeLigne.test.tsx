// LES SAISIES DE LA LIGNE D'UNE FILE (lot 36 du plan-9ec7f16d, 24/12/2026) : « Ordonnances à signer » datait toute ordonnance du jour de la
// signature, sans champ pour la changer ; RIG v2 donne a chaque ligne sa date, preremplie par la date prevue, que l'agent corrige une fois la
// ligne cochee (OPE_LISTE_ORDONNANCES.cs:1000-1005, :1671-1722).

import { afterEach, describe, expect, it } from 'vitest'
import { cleanup, fireEvent, render, waitFor } from '@testing-library/react'
import { EcranGenere, type VueLignesEcran } from '../EcranGenere'
import { aujourdhui } from '../../format'
import type { DescripteurEcranVue, LigneEcranVue } from '../../plan/types'
import { installerFauxPont, retirerFauxPont } from '../../test/faux-pont'

afterEach(() => { cleanup(); retirerFauxPont() })

const DATE = 'Date de décision'
const file: DescripteurEcranVue = {
  code: 'PROC_TEST_ORDO', titre: 'Ordonnances test', forme: 'File', sujet: 'ordonnances', recherche: 'Rechercher…', criteres: [], valider: 'Signer', rang: 1,
  etats: [{ code: 'AFaire', libelle: 'À signer', icone: 'a-traiter' }, { code: 'Validee', libelle: 'Signée', icone: 'validee' }], groupes: ['OP'], marches: [],
  parametres: [], saisiesDeLigne: [{ libelle: DATE, type: 'Date', options: [] }, { libelle: 'LRAR', type: 'Case', options: [] }],
  gestes: ['Signer'], lignes: [], colonnes: [], sections: [],
}
const ligne = (id: string, saisies?: Record<string, string>, etat = 'AFaire'): LigneEcranVue =>
  ({ nom: `OP ${id}`, precisions: `Rôle ${id}`, groupe: 'OP', etat, faites: [], id, ...(saisies ? { saisies } : {}) })
const vue: VueLignesEcran = {
  mode: 'base', message: null, greffe: '3801', exemples: [], cherchees: [],
  lignes: [ligne('1', { [DATE]: '2026-03-03', LRAR: '' }), ligne('2', { [DATE]: '2026-03-04' }), ligne('3', { [DATE]: '' }), ligne('4', undefined, 'Validee')],
}
const ouvrir = async () => {
  const pont = installerFauxPont({ 'EcranGenere.Lignes': () => vue, 'EcranGenere.Geste': () => ({ message: 'fait', sansEcrivain: false, ids: [], erreurs: [] }) })
  const { container } = render(<EcranGenere descripteur={file} />)
  await waitFor(() => expect(container.querySelectorAll('tbody tr')).toHaveLength(4))
  const rangee = (id: string) => [...container.querySelectorAll('tbody tr')].find((tr) => tr.textContent?.includes(`OP ${id}`))!
  return { pont, container, date: (id: string) => rangee(id).querySelector<HTMLInputElement>(`input[aria-label="${DATE}"]`),
           cocher: (id: string) => fireEvent.click(rangee(id).querySelector('.rig-eg-case-cellule input')!), rangee }
}

describe('File : la date se saisit sur la ligne', () => {
  it('préremplie par la ligne, en lecture tant qu’elle n’est pas cochée ; une ligne sans ce champ n’en montre pas', async () => {
    const { date, cocher, rangee, container } = await ouvrir()
    expect([date('1')!.value, date('2')!.value, date('3')!.value]).toEqual(['2026-03-03', '2026-03-04', ''])
    expect(date('1')!.disabled).toBe(true)
    expect(date('4')).toBeNull()
    expect(rangee('2').querySelector('input[aria-label="LRAR"]')).toBeNull()
    expect(container.querySelector('thead')!.textContent).toContain(DATE)
    cocher('1')
    expect(date('1')!.disabled).toBe(false)
  })

  it('changée, elle part avec le geste sous « Libellé › id » ; les autres lignes cochées gardent la leur ; décochée, elle retrouve son départ', async () => {
    const { pont, container, date, cocher } = await ouvrir()
    cocher('1'); cocher('2'); cocher('3')
    expect(date('3')!.value).toBe(aujourdhui())
    fireEvent.change(date('1')!, { target: { value: '2026-03-01' } })
    // Une ligne sans date de depart prend la derniere date saisie (_date_choix_utilisateur).
    expect(date('3')!.value).toBe('2026-03-01')
    cocher('1')
    expect(date('1')!.value).toBe('2026-03-03')
    cocher('1')
    expect(date('1')!.value).toBe('2026-03-03')
    fireEvent.change(date('1')!, { target: { value: '2026-03-02' } })
    fireEvent.click([...container.querySelectorAll('button')].find((b) => b.textContent === 'Signer')!)
    await waitFor(() => expect(pont.appels.mock.calls.some((a) => a[0] === 'EcranGenere.Geste')).toBe(true))
    const envoi = JSON.stringify(pont.appels.mock.calls.find((a) => a[0] === 'EcranGenere.Geste'))
    expect(envoi).toContain(`"${DATE} › 1":"2026-03-02"`)
    expect(envoi).toContain(`"${DATE} › 2":"2026-03-04"`)
    expect(envoi).toContain(`"${DATE} › 3":"2026-03-02"`)
  })
})
