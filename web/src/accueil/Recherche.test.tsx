import { afterEach, describe, expect, it, vi } from 'vitest'
import { act, cleanup, fireEvent, render } from '@testing-library/react'
import { Recherche } from './Recherche'
import { DELAI_NATIONALE } from './RechercheNationale'
import type { FicheNationale, NationalePaletteVue, PaletteVue } from '../plan/types'
import { paletteVue } from '../test/plan'

// LA RECHERCHE DE L'ACCUEIL, SECTION « DANS TOUS LES GREFFES » (pilote plan-d1422f81, lot 3) : la palette
// accrochee a la barre de l'accueil montre les fiches que le serveur trouve dans les greffes visibles,
// n'envoie pas chaque touche, et dit toujours ou elle en est.

afterEach(() => { cleanup(); vi.useRealTimers() })

/** Trois fiches de trois greffes, telles que la route les rend pour « rognart myriame » (la plus exacte d'abord). */
const fiches: FicheNationale[] = [
  { id: 'RECETTE-DIRIGEANT-1', greffe: 'RECETTE', type: 'dirigeant', libelle: 'ROGNARD Myriame', siren: '922091145',
    numero: '2023B01234', ville: 'LYON', correspondance: 'approchant' },
  { id: 'DEV-PARTIE-2', greffe: 'DEV', type: 'partie', libelle: 'ROGNARD Myriam', siren: null, numero: null, ville: null,
    correspondance: 'approchant' },
  { id: 'ST_ETIENNE_QUALIF-ENTREPRISE-3', greffe: 'ST_ETIENNE_QUALIF', type: 'entreprise', libelle: 'ROGNARD SARL',
    siren: '517528204', numero: null, ville: 'SAINT-ETIENNE', correspondance: 'exact' },
]

const tousLesGreffes = [{ code: 'DEV', coche: true }, { code: 'RECETTE', coche: true }, { code: 'ST_ETIENNE_QUALIF', coche: true }]

function nationale(partiel: Partial<NationalePaletteVue> = {}): NationalePaletteVue {
  return { titre: 'Dans tous les greffes', etat: 'pret', motif: null, cause: null, greffes: tousLesGreffes, fiches, ...partiel }
}

function rendre(v: Partial<PaletteVue> = {}) {
  const geste = vi.fn<(nom: string, valeur?: unknown) => void>()
  const plan = vi.fn<(nom: string, valeur?: unknown) => void>()
  const palette = paletteVue({ texte: 'rognart myriame', ancree: true, nationale: nationale(), ...v })
  const r = render(<Recherche geste={geste} palette={palette} plan={plan} />)
  const titres = () => [...r.container.querySelectorAll('.rig-palette__groupe > .rig-palette__titre')].map((t) => t.firstChild?.textContent ?? '')
  // La section des greffes : le groupe qui porte le choix des greffes, sa ligne d'etat ou ses fiches.
  const section = () => [...r.container.querySelectorAll('.rig-palette__groupe')]
    .find((g) => g.querySelector('.rig-nationale__greffes, .rig-nationale__etat, .rig-nationale__genre') !== null)
  const lignes = () => [...(section()?.querySelectorAll('.rig-palette__ligne') ?? [])]
  const champ = () => r.container.querySelector<HTMLInputElement>('.rig-recherche--palette .rig-recherche__saisie')!
  const appels = (nom: string) => plan.mock.calls.filter(([n]) => n === nom).map(([, valeur]) => valeur)
  return { ...r, plan, titres, section, lignes, champ, appels }
}

describe('Recherche de l accueil : « Dans tous les greffes »', () => {
  it('une ligne par fiche : son greffe, son type, son libelle, son SIREN et le genre de correspondance, la plus exacte d abord', () => {
    const p = rendre()
    expect(p.section()?.querySelector('.rig-palette__titre')?.textContent).toMatch(/^Dans tous les greffes3/)
    const lignes = p.lignes()
    expect(lignes).toHaveLength(3)
    // L'ordre du serveur est garde : la premiere fiche rendue est en tete.
    expect(lignes[0]!.querySelector('.rig-palette__t1')?.textContent).toBe('ROGNARD Myriame')
    expect(lignes[0]!.querySelector('.rig-palette__t2')?.textContent).toBe('Dirigeant · SIREN 922 091 145 · n° 2023B01234 · LYON')
    expect(lignes[0]!.querySelector('.rig-palette__etat')?.textContent).toBe('RECETTE')
    expect(lignes[0]!.querySelector('.rig-nationale__genre')?.textContent).toBe('approchant')
    expect(lignes.map((l) => l.querySelector('.rig-palette__etat')?.textContent)).toEqual(['RECETTE', 'DEV', 'ST_ETIENNE_QUALIF'])
    expect(lignes[1]!.querySelector('.rig-palette__t2')?.textContent).toBe('Partie')
    expect(lignes[2]!.querySelector('.rig-nationale__genre')?.textContent).toBe('exact')
    // Des fiches trouvees : la palette ne dit pas « aucun resultat ».
    expect(p.container.textContent).not.toContain('Aucun resultat')
  })

  it('la frappe ne part pas a chaque touche : une seule recherche quand elle se pose 250 ms, et rien sous deux caracteres', () => {
    vi.useFakeTimers()
    const p = rendre({ texte: '', nationale: null })
    const taper = (t: string) => fireEvent.change(p.champ(), { target: { value: t } })

    taper('r')
    act(() => { vi.advanceTimersByTime(DELAI_NATIONALE * 2) })
    expect(p.appels('paletteNationale')).toEqual([])

    for (const t of ['ro', 'rog', 'rogn', 'rogna']) {
      taper(t)
      act(() => { vi.advanceTimersByTime(DELAI_NATIONALE - 50) })
    }
    // Chaque touche part pour la recherche locale ; aucune vers les greffes tant que la frappe court.
    expect(p.appels('paletteTexte')).toEqual(['r', 'ro', 'rog', 'rogn', 'rogna'])
    expect(p.appels('paletteNationale')).toEqual([])

    act(() => { vi.advanceTimersByTime(50) })
    expect(p.appels('paletteNationale')).toEqual(['rogna'])
    // La vue qui revient ne relance rien : seul un nouveau texte le fait.
    act(() => { vi.advanceTimersByTime(DELAI_NATIONALE * 4) })
    expect(p.appels('paletteNationale')).toEqual(['rogna'])

    taper('  rognart  ')
    act(() => { vi.advanceTimersByTime(DELAI_NATIONALE) })
    expect(p.appels('paletteNationale')).toEqual(['rogna', 'rognart'])
  })

  it('index ou serveur injoignable : une ligne qui le dit, jamais une section vide', () => {
    const p = rendre({
      nationale: nationale({
        etat: 'indisponible', fiches: [],
        motif: 'Recherche dans les greffes indisponible : l index ne repond pas',
        cause: 'Recherche nationale indisponible : le moteur de recherche http://127.0.0.1:9200 est injoignable (refus).',
      }),
    })
    const section = p.section()!
    expect(section.querySelector('.rig-palette__titre')?.textContent).toMatch(/^Dans tous les greffes/)
    expect(section.querySelector('.rig-nationale__etat--panne')?.textContent)
      .toContain('Recherche dans les greffes indisponible : l index ne repond pas')
    expect(section.querySelector('.rig-nationale__etat--panne')?.textContent).toContain('127.0.0.1:9200 est injoignable')
    expect(p.lignes()).toHaveLength(0)
    // Pas de compte « 0 » au titre, ni « aucun resultat », ni « verifie l orthographe » : ce n'est pas zero fiche.
    expect(section.querySelector('.rig-palette__titre b')).toBeNull()
    expect(p.container.textContent).not.toContain('Aucun resultat')
    expect(p.container.querySelector('.rig-palette__apercu')?.textContent).toContain('l index ne repond pas')
    expect(p.container.querySelector('.rig-palette__apercu')?.textContent).not.toContain('orthographe')
  })

  it('reponse pas encore arrivee : « recherche en cours », pas « aucun resultat »', () => {
    const p = rendre({ nationale: nationale({ etat: 'attente', fiches: [] }) })
    expect(p.section()?.textContent).toContain('Recherche en cours')
    expect(p.container.textContent).not.toContain('Aucun resultat')
    expect(p.container.querySelector('.rig-palette__apercu')?.textContent).toContain('Recherche en cours dans les greffes')
  })

  it('aucune fiche dans les greffes : la section le dit', () => {
    const p = rendre({ nationale: nationale({ fiches: [] }) })
    expect(p.section()?.textContent).toContain('Aucune fiche dans ces greffes.')
  })

  it('sans serveur, pas de section : la palette reste celle d avant', () => {
    const p = rendre({ nationale: null })
    expect(p.titres().some((t) => t.startsWith('Dans '))).toBe(false)
    expect(p.container.querySelector('.rig-nationale__greffes')).toBeNull()
  })

  it('le choix des greffes : depuis « Tous », un clic ne garde que ce greffe ; puis on en ajoute ou en retire', () => {
    const p = rendre()
    const bouton = (nom: string) => [...p.container.querySelectorAll<HTMLButtonElement>('.rig-nationale__greffe')].find((b) => b.textContent === nom)!
    expect([...p.container.querySelectorAll('.rig-nationale__greffe')].map((b) => b.textContent)).toEqual(['Tous', 'DEV', 'RECETTE', 'ST_ETIENNE_QUALIF'])
    expect(bouton('Tous').getAttribute('aria-pressed')).toBe('true')
    fireEvent.click(bouton('RECETTE'))
    expect(p.appels('paletteGreffes')).toEqual([['RECETTE']])
    cleanup()

    // Le C# a retenu RECETTE seul : le titre le dit, et la recherche n'a porte que sur lui.
    const un = rendre({
      nationale: nationale({ titre: 'Dans le greffe RECETTE', fiches: [fiches[0]!],
                             greffes: [{ code: 'DEV', coche: false }, { code: 'RECETTE', coche: true }, { code: 'ST_ETIENNE_QUALIF', coche: false }] }),
    })
    const b = (nom: string) => [...un.container.querySelectorAll<HTMLButtonElement>('.rig-nationale__greffe')].find((x) => x.textContent === nom)!
    expect(un.section()?.querySelector('.rig-palette__titre')?.textContent).toMatch(/^Dans le greffe RECETTE1/)
    expect(b('RECETTE').getAttribute('aria-pressed')).toBe('true')
    expect(b('Tous').getAttribute('aria-pressed')).toBe('false')
    fireEvent.click(b('DEV'))
    fireEvent.click(b('RECETTE'))
    fireEvent.click(b('Tous'))
    // Ajouter DEV ; retirer le dernier coche revient a tous ; « Tous » = tous.
    expect(un.appels('paletteGreffes')).toEqual([['RECETTE', 'DEV'], [], []])
  })
})
