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
const fileTest: DescripteurEcranVue = {
  code: 'PROC_TEST_ORDO', titre: 'Ordonnances test', forme: 'File', sujet: 'ordonnances', recherche: 'Rechercher…', criteres: [], valider: 'Signer', rang: 1,
  etats: [{ code: 'AFaire', libelle: 'À signer', icone: 'a-traiter' }, { code: 'Validee', libelle: 'Signée', icone: 'validee' }], groupes: ['OP'], marches: [],
  parametres: [], saisiesDeLigne: [{ libelle: DATE, type: 'Date', options: [] }, { libelle: 'LRAR', type: 'Case', options: [] }],
  gestes: ['Signer'], lignes: [], colonnes: [], sections: [],
}
const ligne = (id: string, saisies?: Record<string, string>, etat = 'AFaire'): LigneEcranVue =>
  ({ nom: `OP ${id}`, precisions: `Rôle ${id}`, groupe: 'OP', etat, faites: [], id, ...(saisies ? { saisies } : {}) })
const vueTest: VueLignesEcran = {
  mode: 'base', message: null, greffe: '3801', exemples: [], cherchees: [],
  lignes: [ligne('1', { [DATE]: '2026-03-03', LRAR: '' }), ligne('2', { [DATE]: '2026-03-04' }), ligne('3', { [DATE]: '' }), ligne('4', undefined, 'Validee')],
}
const ouvrir = async (file: DescripteurEcranVue = fileTest, vue: VueLignesEcran = vueTest) => {
  const pont = installerFauxPont({ 'EcranGenere.Lignes': () => vue, 'EcranGenere.Geste': () => ({ message: 'fait', sansEcrivain: false, ids: [], erreurs: [] }) })
  const { container } = render(<EcranGenere descripteur={file} />)
  await waitFor(() => expect(container.querySelectorAll('tbody tr')).toHaveLength(vue.lignes.length))
  const rangee = (id: string) => [...container.querySelectorAll('tbody tr')].find((tr) => tr.textContent?.includes(`OP ${id}`))!
  const cochee = (id: string) => rangee(id).querySelector<HTMLInputElement>('.rig-eg-case-cellule input')!.checked
  return { pont, container, cochee, date: (id: string) => rangee(id).querySelector<HTMLInputElement>(`input[aria-label="${DATE}"]`),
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

// Le bénéficiaire que vise un signalement de divergence se choisit parmi ceux de SON dossier (lot 32 du plan-9ec7f16d, DecisionsSignalementV2.cs).
describe('File : une liste dont chaque ligne a ses valeurs', () => {
  it('la ligne offre les siennes ; sans elles, celles du descripteur', async () => {
    const BE = 'Bénéficiaire concerné'
    const { rangee, cocher, pont, container } = await ouvrir({ ...fileTest, saisiesDeLigne: [{ libelle: BE, type: 'Liste', options: ['Commun'] }] },
      { ...vueTest, lignes: [{ ...ligne('1', { [BE]: '' }), choix: { [BE]: ['DUPRÉ Paul', 'MARTIN Zoé'] } }, ligne('2', { [BE]: '' })] })
    const liste = (id: string) => rangee(id).querySelector<HTMLSelectElement>(`select[aria-label="${BE}"]`)!
    const valeurs = (id: string) => [...liste(id).options].map((o) => o.value)
    expect([valeurs('1'), valeurs('2')]).toEqual([['', 'DUPRÉ Paul', 'MARTIN Zoé'], ['', 'Commun']])
    cocher('1')
    fireEvent.change(liste('1'), { target: { value: 'MARTIN Zoé' } })
    fireEvent.click([...container.querySelectorAll('button')].find((b) => b.textContent === 'Signer')!)
    await waitFor(() => expect(JSON.stringify(pont.appels.mock.calls)).toContain(`"${BE} › 1":"MARTIN Zoé"`))
  })
})

// La grille de RIG v2 (OPE_LISTE_ORDONNANCES.cs:1532-1546, :1699-1713 ; lot 34 du plan-9ec7f16d) : signer toutes les ordonnances d'un jour se fait d'un clic.
describe('File : cocher une ligne coche les suivantes de même date', () => {
  const file = { ...fileTest, cocherSuivantesDeMeme: DATE }
  const vue: VueLignesEcran = { ...vueTest, lignes: [ligne('1', { [DATE]: '2026-03-04' }), ligne('2', { [DATE]: '2026-03-04' }), ligne('3', { [DATE]: '2026-03-05' }),
    ligne('4', { [DATE]: '2026-03-04' }), ligne('5', { [DATE]: '2026-03-04' }, 'Validee'), ligne('6', { [DATE]: '' }), ligne('7', { [DATE]: '' })] }
  const etat = (cochee: (id: string) => boolean) => ['1', '2', '3', '4', '5', '6', '7'].filter(cochee).join(',')

  it('les suivantes seulement, ni une autre date, ni une ligne figée ; décocher n’en touche qu’une', async () => {
    const { cocher, cochee } = await ouvrir(file, vue)
    cocher('2')
    expect(etat(cochee)).toBe('2,4')
    cocher('1')
    expect(etat(cochee)).toBe('1,2,4')
    cocher('2')
    expect(etat(cochee)).toBe('1,4')
    cocher('3')
    expect(etat(cochee)).toBe('1,3,4')
  })

  it('Ctrl enfoncé, ou sans date, elle seule', async () => {
    const { rangee, cocher, cochee } = await ouvrir(file, vue)
    fireEvent.click(rangee('1').querySelector('.rig-eg-case-cellule input')!, { ctrlKey: true })
    expect(etat(cochee)).toBe('1')
    cocher('6')
    expect(etat(cochee)).toBe('1,6')
  })
})
