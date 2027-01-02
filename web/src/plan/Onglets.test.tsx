import { petitsTextes } from '../test/textes'
import { readFileSync } from 'node:fs'
import { join } from 'node:path'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { cleanup, fireEvent, render } from '@testing-library/react'
import { Onglets } from './Onglets'
import { morceaux } from '../test/morceaux'
import type { GestePlan, OngletBarreVue } from './types'

afterEach(cleanup)

// Le dessin de l'operation (conv-3004, a la place de la pastille du verbe) : chaque onglet porte
// le dessin du bouton de la barre du bas qui range sa vue (MenuAccueil.VerbeDe, C#), sans rond.
const onglets: OngletBarreVue[] = [
  { code: 'PROC_DEMANDE', libelle: 'Demandes recues', actif: true, detache: false, glisse: false,
    verbe: { titre: 'Formalités', teinte: 'rcs' } },
  { code: 'PROC_AUDIENCE', libelle: 'Audiences', actif: false, detache: false, glisse: false,
    verbe: { titre: 'Audiences', teinte: 'jud' } },
  { code: 'PROC_TARIF', libelle: 'Tarifs', actif: false, detache: false, glisse: false,
    verbe: { titre: 'Tarifs', teinte: 'compta' } },
  { code: 'PROC_TACHES_LOT', libelle: 'Tâches en lot', actif: false, detache: false, glisse: false, verbe: null },
]

function rendre() {
  const plan = vi.fn<GestePlan>()
  const r = render(<Onglets onglets={onglets} finsDeGlisse={0} plan={plan} />)
  return { ...r, plans: () => plan.mock.calls.map(([nom, valeur]) => [nom, valeur ?? null]) }
}

it('garde les titres lisibles (13 px au moins) et demi-gras, même sur les onglets inactifs et sans pastille', () => {
  const css = readFileSync(join(import.meta.dirname, '../../../wwwroot/rig-accueil.css'), 'utf8')
  render(<style>{css}</style>)
  const { getByText } = rendre()
  for (const { libelle } of onglets) {
    const { fontWeight, textOverflow } = getComputedStyle(getByText(libelle))
    expect({ fontWeight, textOverflow }, libelle).toEqual({ fontWeight: '600', textOverflow: 'ellipsis' })
  }
  expect(petitsTextes(css, ['.rig-vonglet__titre'])).toEqual([])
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

describe('Onglets : le dessin de l\'operation', () => {
  it('dessin, titre, croix ; le dessin est celui du bouton de la barre du bas, sans pastille', () => {
    const { container } = rendre()
    const arrivee = container.querySelector('[data-rig-onglet="PROC_DEMANDE"]')!
    expect(morceaux(arrivee)).toEqual(['<span>', '<span>', '<button>'])
    const pastille = arrivee.querySelector('.rig-vonglet__verbe')!
    expect(pastille).toBe(arrivee.firstElementChild)
    expect(pastille.className).toBe('rig-vonglet__verbe')
    expect(pastille.textContent).toBe('')
    expect(pastille.firstElementChild!.getAttribute('class')).toBe('rig-dessin-barre rig-dessin-haut')
    const dessin = (code: string) => container.querySelector<SVGElement>(`[data-rig-onglet="${code}"] .rig-vonglet__verbe svg`)!.dataset.dessin
    // Une operation a son bouton ; la comptabilite, regroupee en un bouton, prend celui du domaine.
    expect([dessin('PROC_DEMANDE'), dessin('PROC_AUDIENCE'), dessin('PROC_TARIF')]).toEqual(['Formalités', 'Audiences', 'compta'])
  })

  it('hors du menu, chaque onglet a son objet : le sien, le dossier, ou le sujet de son titre', () => {
    const hors = (code: string, libelle = code): OngletBarreVue => ({ code, libelle, actif: false, detache: false, glisse: false, verbe: null })
    const { container } = render(<Onglets onglets={[hors('PROC_MODELES_COURRIERS'), hors('PROC_PARAMETRES'), hors('AFFAIRE:2026J1', 'BANQUE DUPONT'), hors('PROC_ACTEURS', 'Acteurs'), hors('X', 'Xyz')]} finsDeGlisse={0} plan={vi.fn()} />)
    expect([...container.querySelectorAll('.rig-vonglet')].map((o) => o.querySelector('.rig-vonglet__verbe img')?.getAttribute('src') ?? null)).toEqual(['objets/or/modele.webp', 'objets/or/scanner.webp', 'objets/or/dossiers-rcs.webp', 'objets/or/identite.webp', 'objets/or/feuille.webp'])
  })

  it('son survol nomme le verbe ; l\'onglet garde son aide', () => {
    const { container } = rendre()
    const arrivee = container.querySelector('[data-rig-onglet="PROC_DEMANDE"]')!
    expect(arrivee.querySelector('.rig-vonglet__verbe')!.getAttribute('title')).toBe('Formalités')
    expect(arrivee.getAttribute('title')).toContain('Glissez l\'onglet')
  })

  it('une vue hors du menu a son dessin, sans nom d\'operation au survol', () => {
    const { container } = rendre()
    const lot = container.querySelector('[data-rig-onglet="PROC_TACHES_LOT"]')!
    expect(lot.querySelector('.rig-vonglet__verbe')!.hasAttribute('title')).toBe(false)
    expect(morceaux(lot)).toEqual(['<span>', '<span>', '<button>'])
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

  it('un écran ouvert garde la peinture du thème derrière Jarvitel et les onglets, alignée sur celle de l’écran', () => {
    const accueilCss = readFileSync(join(import.meta.dirname, '../../../wwwroot/rig-accueil.css'), 'utf8')
    const nouvelAccueilCss = readFileSync(join(import.meta.dirname, '../../../wwwroot/rig-nouvel-accueil.css'), 'utf8')
    // L'accueil couvert ne laisse plus sa couleur unie sous le bandeau : il y pose la peinture.
    expect(nouvelAccueilCss).toMatch(/\.rig-na--couvert\s*\{[^}]*var\(--rig-peinture\)[^}]*fixed/)
    // Les deux peintures se calent sur la fenêtre, pas sur leur boîte : aucune couture sous les onglets.
    expect(accueilCss).toMatch(/background: var\(--rig-peinture\) 50% 50% \/ cover no-repeat fixed;/)
  })
})
