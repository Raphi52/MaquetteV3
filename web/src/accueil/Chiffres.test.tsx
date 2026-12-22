// LES CHIFFRES DE L'ACCUEIL ET LES ALERTES DE L'AGENT (lot 3 du plan-78e3a1ea, 18/12/2026) : TRA-003 (la note des chiffres) et TRA-018 (le bloc
// « Mes alertes », rendu par l'ancien accueil au-dessus des chiffres et par le nouveau sous sa cloche).

import { cleanup, fireEvent, render } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { AlertesAgent, Chiffres } from './Chiffres'
import type { AlertesAgentVue, ChiffresVue } from './types'

afterEach(cleanup)

const alertes: AlertesAgentVue = {
  note: null, nonLues: 1, niveau: 'erreur',
  lignes: [
    { id: 7, libelle: 'Dossier a verifier', texte: 'Le Kbis est reparti en erreur.', niveau: 'erreur', quand: '09:12', lue: false, ouverte: true },
    { id: 8, libelle: 'Reunion de service', texte: '', niveau: 'avertissement', quand: '17/12/2026 08:00', lue: true, ouverte: false },
  ],
}

const chiffres = (partiel: Partial<ChiffresVue> = {}): ChiffresVue => ({
  deplie: null, arrivees: 3, detail1: '3 : DAS', titreDetail1: 'DAS', anneau1: 'var(--rig-anneau-piste)',
  cible2: 50, valeur2: '10', objectif2: 'greffe : 12 aujourd\'hui', alerte3: true, cible3: 50, valeur3: '2', objectif3: 'obj. 0',
  note: null, detailNote: null, alertes: null, ...partiel,
})

describe('Mes alertes (TRA-018)', () => {
  it('TRA-018 CA02 : une alerte non lue est en gras, l\'ouverte montre son texte ; une lue ne l\'est pas', () => {
    const { container } = render(<AlertesAgent vue={alertes} geste={() => {}} />)
    const [premiere, seconde] = [...container.querySelectorAll<HTMLElement>('.rig-alerte-agent')]
    expect(premiere!.querySelector('.rig-alerte__titre b')?.textContent).toBe('Dossier a verifier')
    expect(premiere!.querySelector('.rig-alerte__detail')?.textContent).toBe('Le Kbis est reparti en erreur.')
    expect(seconde!.querySelector('.rig-alerte__titre b')).toBeNull()
    expect(seconde!.querySelector('.rig-alerte-agent__quand')?.textContent).toBe('17/12/2026 08:00')
    expect(container.querySelector('.rig-proue-liste__titre')?.textContent).toBe('Mes alertes · 1 non lue')
  })

  it('TRA-018 CA02 et CA03 : lire, marquer lue / non lue et marquer traitee remontent chacun leur geste', () => {
    const geste = vi.fn()
    const { container } = render(<AlertesAgent vue={alertes} geste={geste} />)
    const [premiere, seconde] = [...container.querySelectorAll<HTMLElement>('.rig-alerte-agent')]
    fireEvent.click(premiere!.querySelector('.rig-alerte-agent__lire')!)
    const boutons = (l: HTMLElement) => [...l.querySelectorAll<HTMLButtonElement>('.rig-proue-liste__lien')]
    expect(boutons(premiere!).map((b) => b.textContent)).toEqual(['Marquer comme lue', 'Marquer comme traitée'])
    expect(boutons(seconde!).map((b) => b.textContent)).toEqual(['Marquer comme non lue', 'Marquer comme traitée'])
    fireEvent.click(boutons(seconde!)[0]!)
    fireEvent.click(boutons(premiere!)[1]!)
    expect(geste.mock.calls).toEqual([['alerteAgent', 7], ['alerteAgentLue', 8], ['alerteAgentTraitee', 7]])
  })
})

describe('Les chiffres (TRA-003)', () => {
  it('TRA-003 CA05 : sans serveur, la note « exemple » est au-dessus des chiffres ; lus de la base, aucune note', () => {
    const exemple = render(<Chiffres vue={chiffres({ note: 'exemple', detailNote: "Sans serveur, l'accueil montre des chiffres d'exemple." })} geste={() => {}} />)
    expect(exemple.container.querySelector('.rig-chiffres__note')?.textContent).toBe('exemple')
    exemple.unmount()
    const base = render(<Chiffres vue={chiffres({ alertes })} geste={() => {}} />)
    expect(base.container.querySelector('.rig-chiffres__note')).toBeNull()
    expect(base.container.querySelector('.rig-alertes-agent')).not.toBeNull()
    expect(base.container.querySelectorAll('.rig-chiffre')).toHaveLength(3)
  })
})
