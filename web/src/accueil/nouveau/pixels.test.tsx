// LES ICONES PIXEL DE LA BARRE DU BAS (/draft conv-3004, « 06 · Pixel chic ») : chaque bouton que le dock peut montrer a
// la sienne. Le test relit Pont/MenuAccueil.cs comme boutonsDuDock regroupe : une operation par bouton, un seul bouton
// pour un domaine trop fourni. Une operation ajoutee au menu sans icone pixel le fait echouer.

import { readFileSync } from 'node:fs'
import { join } from 'node:path'
import { cleanup, render } from '@testing-library/react'
import { afterEach, describe, expect, it } from 'vitest'
import { OPERATIONS_AU_PLUS } from './operations'
import { COTE_PIXELS, IconePixel, PIXELS, tracePixels } from './pixels'

afterEach(cleanup)

/** Les cles des boutons du dock (operation, ou domaine regroupe), lues dans le tableau `Moments` du menu. */
function boutonsDuMenu(): string[] {
  const cs = readFileSync(join(import.meta.dirname, '../../../../Pont/MenuAccueil.cs'), 'utf8')
  const debut = cs.indexOf('public static readonly MomentMenu[] Moments'), fin = cs.indexOf('public static readonly EntreeMenu[] HorsOperations')
  if (debut < 0 || fin < debut) throw new Error('tableau Moments introuvable dans Pont/MenuAccueil.cs')
  const parDomaine = new Map<string, string[]>()
  for (const ligne of cs.slice(debut, fin).split(/\r?\n/)) {
    const op = /^ {8}new\("([^"]+)", "(\w+)", "[^"]+",$/.exec(ligne)
    if (op) parDomaine.set(op[2]!, [...parDomaine.get(op[2]!) ?? [], op[1]!])
  }
  return [...parDomaine].flatMap(([domaine, ops]) => ops.length > OPERATIONS_AU_PLUS ? [domaine] : ops)
}

describe('IconePixel : la barre du bas en pixels', () => {
  it('chaque bouton du dock a son icone pixel, distincte des autres', () => {
    const boutons = boutonsDuMenu()
    expect(boutons).toContain('Formalités')
    expect(boutons).toContain('compta')
    expect(boutons.filter((b) => !PIXELS[b])).toEqual([])
    expect(new Set(boutons.map((b) => PIXELS[b]!.join('\n'))).size).toBe(boutons.length)
  })

  it('chaque grille est carree et ne connait que le vide, le corps et l\'or', () => {
    for (const [nom, grille] of Object.entries(PIXELS)) {
      expect(grille, nom).toHaveLength(COTE_PIXELS)
      for (const ligne of grille) expect(ligne, nom).toMatch(new RegExp(`^[.#o]{${COTE_PIXELS}}$`))
      expect(grille.join(''), nom).toContain('#')
      expect(grille.join(''), nom).toContain('o')
    }
  })

  it('une case vide separe l\'or du corps, sauf les quartiers de la bouee', () => {
    const jointifs = (g: readonly string[]) => g.flatMap((ligne, y) => [...ligne].flatMap((c, x) =>
      c === 'o' && [g[y - 1]?.[x], g[y + 1]?.[x], ligne[x - 1], ligne[x + 1]].includes('#') ? [`${x},${y}`] : []))
    const fautifs = Object.entries(PIXELS).filter(([nom, g]) => nom !== 'Procédures collectives' && jointifs(g).length)
    expect(fautifs.map(([nom, g]) => `${nom} : ${jointifs(g).join(' ')}`)).toEqual([])
  })

  it('le trace reprend la grille case pour case, une bande par suite de cases', () => {
    expect(tracePixels(['.##.', '#..#'], '#')).toBe('M1 0h2v1h-2zM0 1h1v1h-1zM3 1h1v1h-1z')
    expect(tracePixels(['.##.', '#..#'], 'o')).toBe('')
  })

  it('le corps prend la couleur du bouton, l\'or a sa classe ; un bouton inconnu prend la feuille', () => {
    const { container } = render(<><IconePixel cle="DCA" classe="na-icone" /><IconePixel cle="inconnu" /></>)
    const [dca, inconnu] = [...container.querySelectorAll('svg')]
    expect(dca!.getAttribute('class')).toBe('na-icone')
    expect(dca!.getAttribute('shape-rendering')).toBe('crispEdges')
    expect([...dca!.querySelectorAll('path')].map((p) => p.getAttribute('class'))).toEqual([null, 'na-pixels__or'])
    expect(dca!.querySelector('path')!.getAttribute('fill')).toBe('currentColor')
    expect(inconnu!.querySelector('path')!.getAttribute('d')).toBe(tracePixels(PIXELS.feuille!, '#'))
  })
})
