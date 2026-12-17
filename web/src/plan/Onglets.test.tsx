import { readFileSync } from 'node:fs'
import { join } from 'node:path'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { cleanup, fireEvent, render } from '@testing-library/react'
import { Onglets } from './Onglets'
import { morceaux } from '../test/morceaux'
import type { GestePlan, OngletBarreVue } from './types'

afterEach(cleanup)

// La pastille du verbe (« Onglet fondu » n°3, 19/11/2026) : chaque onglet porte
// la pastille de l'operation du menu qui range sa vue (MenuAccueil.VerbeDe, C#).
const onglets: OngletBarreVue[] = [
  { code: 'PROC_DEMANDE', libelle: 'Demandes recues', actif: true, detache: false, glisse: false,
    verbe: { titre: 'Formalités', teinte: 'rcs', signe: 'F' } },
  { code: 'PROC_AUDIENCE', libelle: 'Audiences', actif: false, detache: false, glisse: false,
    verbe: { titre: 'Audiences', teinte: 'jud', signe: 'R' } },
  { code: 'PROC_TACHES_LOT', libelle: 'Taches en lot', actif: false, detache: false, glisse: false, verbe: null },
]

function rendre() {
  const plan = vi.fn<GestePlan>()
  const r = render(<Onglets onglets={onglets} finsDeGlisse={0} plan={plan} />)
  return { ...r, plans: () => plan.mock.calls.map(([nom, valeur]) => [nom, valeur ?? null]) }
}

it('garde les titres en 13 px demi-gras, même sur les onglets inactifs et sans pastille', () => {
  const css = readFileSync(join(import.meta.dirname, '../../../wwwroot/rig-accueil.css'), 'utf8')
  render(<style>{css}</style>)
  const { getByText } = rendre()
  for (const { libelle } of onglets) {
    const { fontSize, fontWeight, textOverflow } = getComputedStyle(getByText(libelle))
    expect({ fontSize, fontWeight, textOverflow }, libelle).toEqual({
      fontSize: '13px', fontWeight: '600', textOverflow: 'ellipsis',
    })
  }
})

// 16/12/2026 (conv-2626) : avec 14 onglets, la croix cachee gardait ses 26 px
// et il restait deux lettres par nom, a cote d'un vide aussi large.
it('la croix ne prend de la place que la ou elle se voit, le reste va au nom', () => {
  const css = readFileSync(join(import.meta.dirname, '../../../wwwroot/rig-accueil.css'), 'utf8')
  render(<style>{css}</style>)
  const { getByRole } = rendre()
  const place = (nom: string) => {
    const { width, marginLeft, opacity } = getComputedStyle(getByRole('button', { name: 'Fermer ' + nom }))
    return { width, marginLeft, opacity }
  }
  expect(place('Demandes recues'), 'onglet ouvert').toEqual({ width: '20px', marginLeft: '0px', opacity: '1' })
  expect(place('Audiences'), 'onglet inactif').toEqual({ width: '0px', marginLeft: '-6px', opacity: '0' })
})

describe('Onglets : la pastille du verbe', () => {
  it('pastille, titre, croix ; la pastille est celle du menu, a la teinte de son verbe', () => {
    const { container } = rendre()
    const arrivee = container.querySelector('[data-rig-onglet="PROC_DEMANDE"]')!
    expect(morceaux(arrivee)).toEqual(['<span>', '<span>', '<button>'])
    const pastille = arrivee.querySelector('.rig-vonglet__verbe')!
    expect(pastille).toBe(arrivee.firstElementChild)
    expect(pastille.className).toBe('rig-menu__pastille rig-vonglet__verbe rig-vonglet__verbe--rcs')
    expect(pastille.textContent).toBe('F')
    const audiences = container.querySelector('[data-rig-onglet="PROC_AUDIENCE"] .rig-vonglet__verbe')!
    expect([audiences.textContent, audiences.classList.contains('rig-vonglet__verbe--jud')]).toEqual(['R', true])
  })

  it('son survol nomme le verbe ; l\'onglet garde son aide', () => {
    const { container } = rendre()
    const arrivee = container.querySelector('[data-rig-onglet="PROC_DEMANDE"]')!
    expect(arrivee.querySelector('.rig-vonglet__verbe')!.getAttribute('title')).toBe('Formalités')
    expect(arrivee.getAttribute('title')).toContain('Glissez l onglet')
  })

  it('une vue hors du menu n\'a pas de pastille', () => {
    const { container } = rendre()
    const lot = container.querySelector('[data-rig-onglet="PROC_TACHES_LOT"]')!
    expect(lot.querySelector('.rig-vonglet__verbe')).toBeNull()
    expect(morceaux(lot)).toEqual(['<span>', '<button>'])
  })

  it('un clic sur la pastille active l\'onglet, comme un clic sur son titre', () => {
    const { container, plans } = rendre()
    fireEvent.click(container.querySelector('[data-rig-onglet="PROC_AUDIENCE"] .rig-vonglet__verbe')!)
    expect(plans()).toEqual([['ongletActiver', 'PROC_AUDIENCE']])
  })

  it('Galets Libres sur Marbre (conv-2724) : barre transparente sans rail, galets arrondis et fond vivant continu', () => {
    const accueilCss = readFileSync(join(import.meta.dirname, '../../../wwwroot/rig-accueil.css'), 'utf8')
    const nouvelAccueilCss = readFileSync(join(import.meta.dirname, '../../../wwwroot/rig-nouvel-accueil.css'), 'utf8')
    expect(accueilCss).toMatch(/\.rig-barre\s*\{[^}]*background:\s*transparent/)
    expect(accueilCss).toMatch(/\.rig-vonglet\s*\{[^}]*border-radius:\s*15px/)
    expect(accueilCss).not.toContain('.rig-vonglet--actif::before')
    expect(nouvelAccueilCss).toContain('.rig-barre ~ .rig-na')
    expect(nouvelAccueilCss).toContain('margin-top: calc(var(--rig-bandeau-h) * -1)')
  })
})
