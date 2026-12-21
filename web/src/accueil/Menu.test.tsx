// LE LOGO DU MENU (« 3 · Médaillon vertical », /draft conv-2394, 06/12/2026) :
// grand cachet cramoisi à double anneau perlé (wwwroot/logo/seal.svg) empilé au-dessus de
// « — SEAL — » en Georgia capitales espacées, le cachet seul sur le rail réduit.
// Clic sur le logo -> retour à l'accueil (et vide la recherche) ; survol de l'en-tête ->
// révèle la pastille discrète pour replier/déplier le menu en rail.

import { readFileSync } from 'node:fs'
import { join } from 'node:path'
import { cleanup, fireEvent, render } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { Menu } from './Menu'
import type { MenuVue } from './types'

afterEach(cleanup)

const menuVide: MenuVue = { favorisOuverts: false, favoris: [], moments: [], ecrans: [], interdites: [], refus: null }
const wwwroot = join(import.meta.dirname, '../../../wwwroot')
const feuille = readFileSync(join(wwwroot, 'rig-accueil.css'), 'utf8')

function marque(conteneur: HTMLElement): HTMLButtonElement {
  const m = conteneur.querySelector<HTMLButtonElement>('.rig-menu__entete button.rig-menu__marque')
  if (!m) throw new Error('bouton logo absent de l\'en-tete du menu')
  return m
}

/** Le corps de la regle CSS dont le selecteur est exactement `selecteur`. */
function regle(selecteur: string): string {
  const m = new RegExp(`(?:^|\\n)${selecteur.replace(/[.-]/g, '\\$&')}\\s*\\{([^}]*)\\}`).exec(feuille)
  if (!m) throw new Error(`regle ${selecteur} absente de rig-accueil.css`)
  return m[1]!
}

describe('Menu : le logo Seal (« 3 · Médaillon vertical »)', () => {
  it('empile le cachet double anneau et « — SEAL — » en capitales espacées entre deux filets', () => {
    const { container } = render(<Menu menu={menuVide} reduit={false} geste={() => {}} />)
    const bouton = marque(container)
    const sceau = bouton.querySelector<HTMLImageElement>('img.rig-menu__sceau')
    expect(sceau?.getAttribute('src')).toBe('logo/seal.svg')
    expect(sceau?.getAttribute('alt')).toBe('')
    const svg = readFileSync(join(wwwroot, 'logo/seal.svg'), 'utf8')
    expect(svg).toContain('<path d="M94.91 50C95.35,53.04')
    expect(svg).toContain('stroke-dasharray="2.4 2.8"')
    expect(svg).toContain('#f6e7c8')
    const ligneTitre = bouton.querySelector('.rig-menu__titre-marque')
    expect(ligneTitre?.querySelectorAll('.rig-menu__trait')).toHaveLength(2)
    expect(ligneTitre?.querySelector('.rig-menu__nom')?.textContent).toBe('SEAL')
  })

  it('ne garde que le cachet (nomme pour l\'accessibilite) sur le rail reduit', () => {
    const { container } = render(<Menu menu={menuVide} reduit={true} geste={() => {}} />)
    const sceau = marque(container).querySelector<HTMLImageElement>('img.rig-menu__sceau')
    expect(sceau?.getAttribute('src')).toBe('logo/seal.svg')
    expect(sceau?.getAttribute('alt')).toBe('Seal')
    expect(marque(container).querySelector('.rig-menu__titre-marque')).toBeNull()
    expect(marque(container).querySelector('.rig-menu__nom')).toBeNull()
  })

  it('clic sur le logo vide la recherche du menu et rappelle surAccueil', () => {
    const surAccueil = vi.fn()
    const { container } = render(<Menu menu={menuVide} reduit={false} geste={() => {}} surAccueil={surAccueil} />)
    const saisie = container.querySelector<HTMLInputElement>('.rig-menu__cherche input')!
    fireEvent.change(saisie, { target: { value: 'dca' } })
    expect(saisie.value).toBe('dca')
    fireEvent.click(marque(container))
    expect(saisie.value).toBe('')
    expect(surAccueil).toHaveBeenCalledTimes(1)
  })

  it('porte la pastille de repli masquee au repos et revelee au survol ; son clic bascule le rail', () => {
    const geste = vi.fn()
    const { container, rerender } = render(<Menu menu={menuVide} reduit={false} geste={geste} />)
    const repli = container.querySelector<HTMLButtonElement>('.rig-menu__entete .rig-menu__replier')!
    expect(repli).not.toBeNull()
    expect(repli.title).toBe('Replier le menu en rail')
    fireEvent.click(repli)
    expect(geste).toHaveBeenCalledWith('menu')

    rerender(<Menu menu={menuVide} reduit={true} geste={geste} />)
    expect(container.querySelector<HTMLButtonElement>('.rig-menu__replier')!.title).toBe('Déplier le menu')

    const styleRepli = regle('.rig-menu__replier')
    expect(styleRepli).toMatch(/opacity\s*:\s*0\b/)
    expect(feuille).toMatch(/\.rig-menu__entete:hover\s+\.rig-menu__replier[\s\S]*?opacity\s*:\s*1\b/)
  })

  it('style le medaillon vertical en Georgia capitales espacees et filets a la teinte d\'accent (rig-accueil.css)', () => {
    const identite = regle('.rig-menu__identite')
    expect(identite).toMatch(/flex-direction\s*:\s*column/)
    const nom = regle('.rig-menu__nom')
    expect(nom).toMatch(/color\s*:\s*var\(--rig-texte\)/)
    expect(nom).toMatch(/Georgia\s*,\s*serif/)
    expect(nom).toMatch(/text-transform\s*:\s*uppercase/)
    const trait = regle('.rig-menu__trait')
    expect(trait).toMatch(/background\s*:\s*var\(--rig-or\)/)
  })

  it('centre le logo dans la barre gauche et n\'a plus l\'ancien filet brillant dessous (rig-accueil.css)', () => {
    for (const reduit of [false, true]) {
      const { container, unmount } = render(<Menu menu={menuVide} reduit={reduit} geste={() => {}} />)
      expect(container.querySelector('.rig-menu__filet-marque')).toBeNull()
      expect(marque(container).className).toBe('rig-menu__marque')
      unmount()
    }
    const entete = regle('.rig-menu__entete')
    expect(entete).toMatch(/justify-content\s*:\s*center\b/)
    expect(feuille).not.toMatch(/rig-menu__filet-marque/)
    expect(feuille).not.toMatch(/rig-marque-court/)
  })
})

// TRA-019 (lot 3 du plan-78e3a1ea) : un ecran que l'agent n'a pas le droit d'ouvrir reste au menu, grise, comme dans RIG v2
// (PROCF_VISIBLE_SI_INTERDIT) ; le clic remonte au pont, qui le refuse, et le refus s'affiche en tete du menu.
describe('Menu : les ecrans interdits a l\'agent (TRA-019)', () => {
  const dca = { code: 'PROC_DCA', libelle: 'Comptes annuels', detail: 'deposer les comptes', actif: false, favori: false }
  const relances = { code: 'PROC_DCA_RELANCE', libelle: 'Relances comptes annuels', detail: 'DCA en retard', actif: false, favori: false }
  const menu = (refus: string | null): MenuVue => ({
    favorisOuverts: false, favoris: [],
    moments: [{ titre: 'DCA', teinte: 'rcs', signe: 'C', compte: 2, ouvert: true, actif: false, ecrans: [dca, relances] }],
    ecrans: [{ ...dca, operation: 'DCA' }, { ...relances, operation: 'DCA' }],
    interdites: ['PROC_DCA_RELANCE'], refus,
  })
  const lien = (conteneur: HTMLElement, libelle: string) =>
    [...conteneur.querySelectorAll<HTMLButtonElement>('.rig-menu__lien')].find((b) => b.textContent?.includes(libelle))!

  it('TRA-019 CA03 : grise l\'ecran interdit, son infobulle dit le refus de RIG v2 ; l\'ecran permis reste ouvrable (jumeau)', () => {
    const geste = vi.fn()
    const { container } = render(<Menu menu={menu(null)} reduit={false} geste={geste} />)
    const interdit = lien(container, 'Relances comptes annuels'), permis = lien(container, 'Comptes annuels')
    expect(interdit.getAttribute('aria-disabled')).toBe('true')
    expect(interdit.className).toContain('rig-menu__lien--interdit')
    expect(interdit.title).toBe("Vous n'êtes pas autorisé à exécuter le processus 'PROC_DCA_RELANCE'.")
    expect(permis.getAttribute('aria-disabled')).toBeNull()
    expect(permis.title).toBe('deposer les comptes')
    fireEvent.click(interdit)
    expect(geste).toHaveBeenCalledWith('ouvrir', 'PROC_DCA_RELANCE')
    expect(container.querySelector('[role="alert"]')).toBeNull()
  })

  it('TRA-019 CA03 : affiche le refus du dernier ecran demande en tete du menu', () => {
    const { container } = render(<Menu menu={menu("Vous n'êtes pas autorisé à exécuter le processus 'PROC_DCA_RELANCE'.")} reduit={false} geste={() => {}} />)
    expect(container.querySelector('[role="alert"]')?.textContent).toBe("Vous n'êtes pas autorisé à exécuter le processus 'PROC_DCA_RELANCE'.")
  })
})

// LES ENTREES A GROUPE (plan-2e5c5f29, lot 1 ; EntreeMenu.Groupe, Pont/MenuAccueil.cs) : « Ordonnances du juge-commissaire » ouvre
// « Modifier une instance » filtre sur « Juge-commissaire ». Son clic renvoie son operation avec le code, ou que la ligne soit montree
// (operation depliee, recherche du menu) ; une entree ordinaire ne renvoie que son code (jumeau), et un favori prend la lettre de
// l'operation de son entree SANS groupe.
describe('Menu : les entrees qui ouvrent un ecran sur un groupe', () => {
  const instance = { code: 'PROC_MJUD', libelle: 'Modifier une instance', detail: 'parties, dates', actif: false, favori: true }
  const jc = { code: 'PROC_MJUD', libelle: 'Ordonnances du juge-commissaire', detail: 'une à une', actif: false, favori: true, groupe: 'Juge-commissaire' }
  const clot = { code: 'PROC_CLOT', libelle: 'Clôture', detail: 'fermer', actif: false, favori: false }
  const menu = (favorisOuverts = false): MenuVue => ({
    favorisOuverts, favoris: [{ code: 'PROC_MJUD', libelle: 'Modifier une instance', detail: 'parties, dates', actif: false }],
    moments: [
      { titre: 'Procédures collectives', teinte: 'jud', signe: 'P', compte: 2, ouvert: true, actif: false, ecrans: [clot, jc] },
      { titre: 'Affaires', teinte: 'jud', signe: 'J', compte: 1, ouvert: false, actif: false, ecrans: [] },
    ],
    ecrans: [{ ...clot, operation: 'Procédures collectives' }, { ...jc, operation: 'Procédures collectives' }, { ...instance, operation: 'Affaires' }],
    interdites: [], refus: null,
  })
  const lien = (conteneur: HTMLElement, libelle: string) =>
    [...conteneur.querySelectorAll<HTMLButtonElement>('.rig-menu__lien')].find((b) => b.textContent?.includes(libelle))!

  it('l\'entree a groupe renvoie son code ET son operation ; l\'entree ordinaire, son code seul (jumeau)', () => {
    const geste = vi.fn()
    const { container } = render(<Menu menu={menu()} reduit={false} geste={geste} />)
    fireEvent.click(lien(container, 'Ordonnances du juge-commissaire'))
    fireEvent.click(lien(container, 'Clôture'))
    expect(geste.mock.calls).toEqual([['ouvrir', { code: 'PROC_MJUD', operation: 'Procédures collectives' }], ['ouvrir', 'PROC_CLOT']])
  })

  it('trouvee par la recherche du menu, puis Entree : la meme operation part avec le code', () => {
    const geste = vi.fn()
    const { container } = render(<Menu menu={menu()} reduit={false} geste={geste} />)
    const champ = container.querySelector<HTMLInputElement>('.rig-menu__cherche input')!
    fireEvent.change(champ, { target: { value: 'juge-commissaire' } })
    fireEvent.click(lien(container, 'Ordonnances du juge-commissaire'))
    fireEvent.keyDown(champ, { key: 'Enter' })
    expect(geste.mock.calls).toEqual([['ouvrir', { code: 'PROC_MJUD', operation: 'Procédures collectives' }],
                                      ['ouvrir', { code: 'PROC_MJUD', operation: 'Procédures collectives' }]])
  })

  it('un favori prend la lettre de l\'operation de son entree sans groupe (Affaires), pas de la premiere qui range le code', () => {
    const { container } = render(<Menu menu={menu(true)} reduit={false} geste={() => {}} />)
    expect(container.querySelector('.rig-menu__liste--favoris .rig-menu__lettre')?.textContent).toBe('J')
  })
})
