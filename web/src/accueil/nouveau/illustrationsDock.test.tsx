// LES ICONES DE LA BARRE DU BAS, des objets d'or (conv-3057) : chaque bouton que le dock peut montrer a le sien. Le test relit Pont/MenuAccueil.cs comme boutonsDuDock regroupe : une operation par bouton, un seul bouton pour
// un domaine trop fourni. Une operation ajoutee au menu sans dessin le fait echouer.

import { readFileSync } from 'node:fs'
import { join } from 'node:path'
import { cleanup, render } from '@testing-library/react'
import { afterEach, describe, expect, it } from 'vitest'
import { OPERATIONS_AU_PLUS } from './operations'
import { IconeDock, OBJETS_DOCK } from './illustrationsDock'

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

describe('IconeDock : les objets d\'or de la barre du bas', () => {
  it('chaque bouton du dock a son objet, distinct des autres', () => {
    const boutons = boutonsDuMenu()
    expect(boutons).toContain('Formalités')
    expect(boutons).toContain('compta')
    expect(boutons.filter((b) => !OBJETS_DOCK[b])).toEqual([])
    expect(new Set(boutons.map((b) => OBJETS_DOCK[b])).size).toBe(boutons.length)
  })

  it('il montre l\'image de son bouton, sans rien dire au lecteur d\'ecran ; un bouton inconnu prend la feuille', () => {
    const { container } = render(<><IconeDock cle="Audiences" /><IconeDock cle="inconnu" /></>)
    expect([...container.querySelectorAll('img')].map((i) => [i.className, i.getAttribute('src'), i.alt])).toEqual([
      ['na-dessin', 'objets/or/calendrier.webp', ''], ['na-dessin', 'objets/or/feuille.webp', ''],
    ])
  })
})
