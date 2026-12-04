import { afterEach, describe, expect, it } from 'vitest'
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { EcranControleVidiged, actualiserDemo, resumeTaille, type ControlesVidigedLus, type CriteresVidiged, type VueControleVidiged } from './EcranControleVidiged'
import { installerFauxPont, retirerFauxPont } from '../test/faux-pont'

afterEach(() => { cleanup(); retirerFauxPont() })

const compte = (c: HTMLElement) => (c.querySelector('.rig-lm-synthese')!.textContent ?? '').replace(/\s/g, ' ')
const rangees = (c: HTMLElement) => [...c.querySelectorAll('tbody tr:not(.rig-lm-detail)')]
// La premiere cellule est le chevron : Count, Date d'archivage, Type, GuidVidiged, CD, Info, Taille suivent.
const guids = (c: HTMLElement) => rangees(c).map((tr) => tr.querySelectorAll('td')[4]?.textContent)

// La lecture et le geste vivent au serveur (Serveur/Socle/EcransMain/LectureControleVidiged.cs, EcritureControleVidiged.cs), prouves par
// la sonde du parcours complet (tests/ParcoursCompletCheck/Sondes/ControleVidiged.cs) sur le jeu du banc. Ici : l'ecran affiche ce que le
// pont rend, envoie ses criteres, joue « Reprendre de zero » puis relit.
function lus(partiel: Partial<ControlesVidigedLus> = {}): ControlesVidigedLus {
  return {
    greffeV2: '9201', greffesChoisis: ['9201'], basesChoisies: ['DEPOT', 'FORMALITE', 'INSCRIPTION', 'REQUISITION'],
    lignes: [
      { id: 300004, rang: 1, guid: '6f1c1e2a-0000-4000-8000-000000300004', greffe: '9201', base: 'DEPOT', cd: 'CD-2026-09', idCd: 12, date: '2026-09-30T10:00:00', dateArchivage: '2026-10-30T00:00:00', tailleOctets: 77001, info: 'Archive' },
      { id: 300001, rang: 2, guid: '6f1c1e2a-0000-4000-8000-000000300001', greffe: '9201', base: 'DEPOT', cd: '', idCd: 41, date: '2026-11-26T08:15:00', dateArchivage: null, tailleOctets: 182044, info: 'PDF lisible' },
    ],
    total: 2, pages: 1, sommeOctets: 259045,
    enCours: [{ id: 300001, guidBase: '6f1c1e2a-0000-4000-8000-000000300101', greffe: '9201', base: 'DEPOT', idDernierTraitement: 300004, info: 'Dernier passage : 300004' }],
    greffesConnus: ['7501', '9201'], bases: ['DEPOT', 'FORMALITE', 'INSCRIPTION', 'REQUISITION'],
    ...partiel,
  }
}

describe('EcranControleVidiged', () => {
  it('branche : les controles de la base, le greffe de la base et les quatre bases coches, la somme des tailles', async () => {
    const pont = installerFauxPont({ 'EcranControleVidiged.Controles': (): VueControleVidiged => ({ mode: 'serveur', message: null, controles: lus() }) })
    const { container } = render(<EcranControleVidiged />)
    await waitFor(() => expect(guids(container)).toEqual(['6f1c1e2a-0000-4000-8000-000000300004', '6f1c1e2a-0000-4000-8000-000000300001']))
    expect(pont.appels).toHaveBeenCalledWith('EcranControleVidiged.Controles', null)
    expect(compte(container)).toBe('2 / 2 résultats · 252,974 Ko')
    expect(screen.getByRole('button', { name: '9201' }).className).toBe('rig-bascule rig-bascule--actif')
    expect(screen.getByRole('button', { name: '7501' }).className).toBe('rig-bascule')
    expect(rangees(container)[1]!.className).toBe('rig-table__ligne--alerte')
    expect(rangees(container)[0]!.querySelectorAll('td')[7]!.textContent).toBe('75,20')
    expect(screen.getByText(/Traitements en cours/).textContent).toContain('9201 / DEPOT (dernier document 300004)')
    expect(container.querySelector('[role="note"] .rig-lm-etat')).toBeNull()
    expect((screen.getByRole('button', { name: 'Poursuivre' }) as HTMLButtonElement).disabled).toBe(true)
  })

  it('« Actualiser » envoie les criteres coches ; « Reprendre de zero » joue le geste puis relit', async () => {
    let apres = false
    const pont = installerFauxPont({
      'EcranControleVidiged.Controles': (): VueControleVidiged =>
        ({ mode: 'serveur', message: null, controles: apres ? lus({ lignes: [], total: 0, sommeOctets: 0, enCours: [] }) : lus() }),
      'EcranControleVidiged.ReprendreDeZero': () => {
        apres = true
        return { fait: true, message: 'Reprise de zéro : 2 contrôle(s) et 1 traitement(s) en cours effacés (9201 / DEPOT).', sansEcrivain: false, ids: [] }
      },
    })
    const { container } = render(<EcranControleVidiged />)
    await waitFor(() => expect(rangees(container)).toHaveLength(2))
    for (const b of ['FORMALITE', 'INSCRIPTION', 'REQUISITION']) fireEvent.click(screen.getByRole('button', { name: b }))
    fireEvent.click(screen.getByRole('button', { name: 'Actualiser' }))
    await waitFor(() => expect(pont.appels).toHaveBeenCalledWith('EcranControleVidiged.Controles',
      { greffes: ['9201'], bases: ['DEPOT'], obsoleteUniquement: false, plafond: 10000, depuis: null, page: 1 }))

    fireEvent.click(screen.getByRole('button', { name: 'Reprendre de zéro' }))
    await screen.findByText(/Reprise de zéro : 2 contrôle/)
    expect(pont.appels).toHaveBeenCalledWith('EcranControleVidiged.ReprendreDeZero', ['9201'], ['DEPOT'], false)
    await waitFor(() => expect(container.querySelector('.rig-table__vide')?.textContent).toBe('Aucun controle ne repond a ces criteres.'))
    expect(compte(container)).toBe('0 / 0 résultats · 0,000 Ko')
  })

  it('un refus du serveur se dit en alerte, rien n est relu', async () => {
    const pont = installerFauxPont({
      'EcranControleVidiged.Controles': (): VueControleVidiged => ({ mode: 'serveur', message: null, controles: lus() }),
      'EcranControleVidiged.ReprendreDeZero': () => ({ fait: false, message: 'Cochez au moins un greffe et une base VidiGED : sans eux, RIG v2 ne traite rien.', sansEcrivain: false, ids: [] }),
    })
    const { container } = render(<EcranControleVidiged />)
    await waitFor(() => expect(rangees(container)).toHaveLength(2))
    fireEvent.click(screen.getByRole('button', { name: '9201' }))
    fireEvent.click(screen.getByRole('button', { name: 'Reprendre de zéro' }))
    const alerte = await screen.findByText(/Cochez au moins un greffe/)
    expect(alerte.closest('.rig-alerte')!.querySelector('.rig-filet-v--alerte')).not.toBeNull()
    expect(pont.appels.mock.calls.filter((c) => c[0] === 'EcranControleVidiged.Controles')).toHaveLength(1)
  })

  it('sans serveur : les controles de demonstration, marques « exemple », filtres par la regle du serveur', async () => {
    installerFauxPont({ 'EcranControleVidiged.Controles': (): VueControleVidiged => ({ mode: 'demo', message: null, controles: null }) })
    const { container } = render(<EcranControleVidiged />)
    await waitFor(() => expect(rangees(container)).toHaveLength(4))
    expect(screen.getByText(/Contrôles de démonstration/)).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: 'Obsolète uniquement' }))
    fireEvent.click(screen.getByRole('button', { name: 'Actualiser' }))
    await waitFor(() => expect(rangees(container)).toHaveLength(1))
  })

  it('panne : le motif, aucune ligne', async () => {
    installerFauxPont({ 'EcranControleVidiged.Controles': (): VueControleVidiged => ({ mode: 'erreur', message: 'La base du greffe 9201 ne répond pas.', controles: null }) })
    const { container } = render(<EcranControleVidiged />)
    await screen.findByText(/La base du greffe 9201 ne répond pas/)
    expect(container.querySelector('.rig-table__vide')).not.toBeNull()
  })
})

describe('regles du controle (RIG v2, OPE_RESULTATS.cs)', () => {
  const tous: CriteresVidiged = { greffes: [], bases: [], obsoleteUniquement: false, plafond: 10000, depuis: null, page: 1 }

  it('non obsoletes = info renseignee, par cle decroissante ; obsoletes seuls = info vide', () => {
    expect(actualiserDemo(tous).lignes.map((l) => [l.id, l.rang])).toEqual([[5, 1], [4, 2], [3, 3], [1, 4]])
    expect(actualiserDemo({ ...tous, obsoleteUniquement: true }).lignes.map((l) => l.id)).toEqual([2])
  })

  it('une page = Top lignes, 1 + total / Top pages ; « Depuis » cache les lignes archivees avant, sans changer le total', () => {
    const page2 = actualiserDemo({ ...tous, plafond: 3, page: 2 })
    expect([page2.pages, page2.total, page2.lignes.map((l) => l.rang)]).toEqual([2, 4, [4]])
    const depuis = actualiserDemo({ ...tous, depuis: '2026-08-10' })
    expect([depuis.total, depuis.lignes.map((l) => l.id)]).toEqual([4, [4, 1]])
  })

  it('la somme des tailles en Ko, Mo puis Go (un Go = 1024 x 1024 x 1000 octets, comme RIG v2)', () => {
    expect(resumeTaille(259045)).toBe('252,974 Ko')
    expect(resumeTaille(5 * 1024 * 1024)).toBe('5,000 Mo')
    expect(resumeTaille(2 * 1024 * 1024 * 1000)).toBe('2,000 Go')
  })
})
