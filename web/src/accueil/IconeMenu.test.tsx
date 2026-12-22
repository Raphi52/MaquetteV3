// LES ICONES DU MENU DE GAUCHE (conv-2475) : chaque operation et chaque ecran de Pont/MenuAccueil.cs a
// SON icone dans IconeMenu.tsx. Le test relit le C# : une operation ou un ecran ajoute au menu sans
// icone, ou une icone restee pour un ecran retire, le fait echouer.

import { readFileSync } from 'node:fs'
import { join } from 'node:path'
import { cleanup, render } from '@testing-library/react'
import { afterEach, describe, expect, it } from 'vitest'
import { ICONE_ECRAN, ICONE_OPERATION, IconeMenu, dessinMenu, dessinVue } from './IconeMenu'
import { Menu } from './Menu'
import type { MenuVue } from './types'

afterEach(cleanup)

/** L'icone d'une vue telle que le DOM la relit (guillemets doubles) : ce que `innerHTML` d'un <svg> rendu rend. */
function trace(nom: string, dessin = dessinVue): string {
  const svg = document.createElementNS('http://www.w3.org/2000/svg', 'svg')
  svg.innerHTML = dessin(nom)
  return svg.innerHTML
}

/** Les operations du menu et leurs ecrans, lus dans le tableau `Moments` de Pont/MenuAccueil.cs. Le
 *  tableau garde son indentation fixe (operation 8 espaces, ecran 16) : tests/MenuGestesCheck la lit aussi. */
function operationsDuMenu(): { titre: string, codes: string[] }[] {
  const cs = readFileSync(join(import.meta.dirname, '../../../Pont/MenuAccueil.cs'), 'utf8')
  const debut = cs.indexOf('public static readonly MomentMenu[] Moments')
  const fin = cs.indexOf('public static readonly EntreeMenu[] HorsOperations')
  if (debut < 0 || fin < debut) throw new Error('tableau Moments introuvable dans Pont/MenuAccueil.cs')
  const operations: { titre: string, codes: string[] }[] = []
  for (const ligne of cs.slice(debut, fin).split(/\r?\n/)) {
    const op = /^ {8}new\("([^"]+)", "\w+", "[^"]+",$/.exec(ligne)
    if (op) { operations.push({ titre: op[1]!, codes: [] }); continue }
    const ecran = /^ {16}new\("[^"]*",\s*"[^"]*",\s*"([A-Z0-9_]+)"\)/.exec(ligne)
    if (ecran) operations.at(-1)!.codes.push(ecran[1]!)
  }
  return operations
}

describe('IconeMenu : une icone par operation et par ecran du menu', () => {
  const operations = operationsDuMenu()
  const codes = operations.flatMap((o) => o.codes)

  it('relit les operations du menu et leurs ecrans', () => {
    expect(operations.length).toBeGreaterThanOrEqual(27)
    expect(codes.length).toBeGreaterThan(80)
    expect(operations.every((o) => o.codes.length > 0)).toBe(true)
  })

  it('chaque operation a SON icone, distincte des autres ; aucune icone pour une operation disparue', () => {
    expect(Object.keys(ICONE_OPERATION).sort()).toEqual(operations.map((o) => o.titre).sort())
    expect(new Set(Object.values(ICONE_OPERATION)).size).toBe(operations.length)
  })

  it('chaque ecran a son icone ; aucune icone pour un ecran retire du menu', () => {
    expect(Object.keys(ICONE_ECRAN).sort()).toEqual([...new Set(codes)].sort())
  })

  it('dans une operation, deux ecrans n\'ont jamais la meme icone, ni celle de leur operation', () => {
    for (const o of operations) {
      const icones = o.codes.map((c) => ICONE_ECRAN[c])
      expect(new Set(icones).size, o.titre).toBe(icones.length)
      expect(icones, o.titre).not.toContain(ICONE_OPERATION[o.titre])
    }
  })

  it('aucune icone du menu ne retombe sur la feuille par defaut ; aucun dessin ne charge de ressource', () => {
    const noms = [...Object.values(ICONE_OPERATION), ...Object.values(ICONE_ECRAN)]
    for (const nom of noms) {
      expect(nom).not.toBe('feuille')
      expect(dessinMenu(nom)).not.toMatch(/http|url\(/)
    }
  })

  it('l\'icone d\'une vue est habillee dans le jeu d\'icones, masquee aux lecteurs d\'ecran ; un code inconnu prend la feuille', () => {
    const { container } = render(<IconeMenu ecran="PROC_DCA" />)
    const svg = container.querySelector('svg')!
    expect(svg.getAttribute('class')).toMatch(/^rig-menu__icone rig-vue rig-vue--[0-5]$/)
    // Aucune couleur a lui : elles viennent toutes du jeu (StyleDessinsBarre).
    expect(svg.outerHTML).not.toMatch(/ (fill|stroke)=/)
    expect(svg.getAttribute('aria-hidden')).toBe('true')
    expect(svg.innerHTML).toBe(trace('calculatrice'))
    const inconnu = render(<IconeMenu ecran="PROC_INCONNU" />).container.querySelector('svg')!
    expect(inconnu.innerHTML).toBe(trace('feuille'))
  })

  it('un dessin nomme (un bouton, pas une vue) reste un trait a la couleur de sa ligne', () => {
    const svg = render(<IconeMenu dessin="cloche" classe="na-icone" />).container.querySelector('svg')!
    expect([svg.getAttribute('class'), svg.getAttribute('stroke'), svg.getAttribute('fill')]).toEqual(['na-icone', 'currentColor', 'none'])
    expect(svg.innerHTML).toBe(trace('cloche', dessinMenu))
  })
})

describe('Menu : l\'icone ne coupe pas les libelles (rig-accueil.css)', () => {
  // Fins de ligne ramenees a \n : la copie de travail Windows (core.autocrlf) les ecrit \r\n.
  const feuille = readFileSync(join(import.meta.dirname, '../../../wwwroot/rig-accueil.css'), 'utf8').replace(/\r\n/g, '\n')

  // L'icone prend 22 px au libelle : l'etoile, invisible hors survol, ne reserve plus les siens.
  it('pose l\'etoile sur la fin de la ligne ; le libelle ne lui cede sa place qu\'au survol, au clavier ou en favori', () => {
    expect(feuille).toMatch(/\.rig-menu \.rig-menu__ligne \.rig-menu__etoile \{ position: absolute;/)
    expect(feuille).toContain('.rig-menu .rig-menu__ligne:hover .rig-menu__lien,\n'
      + '.rig-menu .rig-menu__ligne:focus-within .rig-menu__lien,\n'
      + '.rig-menu .rig-menu__ligne:has(.rig-menu__etoile--allumee) .rig-menu__lien { padding-right: 26px; }')
  })
})

describe('Menu : les icones devant les operations et les ecrans', () => {
  const dca = { code: 'PROC_DCA', libelle: 'Comptes annuels', detail: 'deposer', actif: false, favori: false }
  const menu: MenuVue = {
    favorisOuverts: false, favoris: [],
    moments: [
      { titre: 'DCA', teinte: 'rcs', signe: 'C', compte: 1, ouvert: true, actif: false, ecrans: [dca] },
      { titre: 'Tarifs', teinte: 'compta', signe: 'T', compte: 6, ouvert: false, actif: false, ecrans: [] },
    ],
    ecrans: [{ ...dca, operation: 'DCA' }],
    interdites: [], refus: null,
  }

  it('pose l\'icone de l\'operation entre le chevron et le titre, celle de l\'ecran devant son libelle', () => {
    const { container } = render(<Menu menu={menu} reduit={false} geste={() => {}} />)
    const tetes = [...container.querySelectorAll('.rig-menu__tete')]
    expect(tetes.map((t) => t.querySelector('svg.rig-menu__icone')!.innerHTML))
      .toEqual([trace('histogramme'), trace('etiquette')])
    const lien = container.querySelector('.rig-menu__ligne .rig-menu__lien')!
    expect(lien.firstElementChild!.getAttribute('class')).toMatch(/^rig-menu__icone rig-vue /)
    expect(lien.firstElementChild!.innerHTML).toBe(trace('calculatrice'))
    expect(lien.textContent).toBe('Comptes annuels')
  })
})
