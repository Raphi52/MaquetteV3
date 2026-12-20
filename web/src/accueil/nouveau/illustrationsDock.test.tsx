// LES ICONES DE LA BARRE DU BAS, dessinees comme celles de Commandes web : chaque bouton que le dock peut montrer a la
// sienne. Le test relit Pont/MenuAccueil.cs comme boutonsDuDock regroupe : une operation par bouton, un seul bouton pour
// un domaine trop fourni. Une operation ajoutee au menu sans dessin le fait echouer.

import { readFileSync } from 'node:fs'
import { join } from 'node:path'
import { cleanup, render } from '@testing-library/react'
import { afterEach, describe, expect, it } from 'vitest'
import { OPERATIONS_AU_PLUS } from './operations'
import { cleOnglet, DESSINS_DOCK, IconeDock } from './illustrationsDock'
import { StyleDessinsBarre } from '../../ecrans/commandesWeb/Illustrations'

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

describe('IconeDock : la barre du bas dessinee comme Commandes web', () => {
  it('chaque bouton du dock a son dessin, distinct des autres', () => {
    const boutons = boutonsDuMenu()
    expect(boutons).toContain('Formalités')
    expect(boutons).toContain('compta')
    expect(boutons.filter((b) => !DESSINS_DOCK[b])).toEqual([])
    const traces = boutons.map((b) => render(<IconeDock cle={b} />).container.innerHTML)
    expect(new Set(traces).size).toBe(boutons.length)
  })

  it('chaque dessin prend les couleurs du theme : papier, encre et or', () => {
    for (const cle of Object.keys(DESSINS_DOCK)) {
      const html = render(<IconeDock cle={cle} />).container.innerHTML
      for (const couleur of ['var(--na-encre)', 'var(--na-metal-3)']) expect(html, `${cle} : ${couleur}`).toContain(couleur)
      expect(html, cle).not.toMatch(/#[0-9a-f]{3,6}\b|rgb\(\d/i)
      cleanup()
    }
  })

  it('un objet anime garde sa place : la classe et le placement ne sont jamais sur le meme groupe', () => {
    // .tcw-leve et ses voisines posent un transform CSS, qui remplacerait celui du dessin.
    for (const cle of Object.keys(DESSINS_DOCK)) {
      const { container } = render(<IconeDock cle={cle} />)
      expect([...container.querySelectorAll('[class^="tcw-"][transform]')].map((e) => e.getAttribute('class')), cle).toEqual([])
      cleanup()
    }
  })

  it('la barre du haut (conv-3004) : la maison et Jarvitel ont leur dessin, les couleurs du theme y sont posees', () => {
    const traces = ['Accueil', 'Jarvitel', 'feuille'].map((cle) => render(<IconeDock cle={cle} />).container.innerHTML)
    expect(new Set(traces).size).toBe(3)
    const { container } = render(<StyleDessinsBarre />)
    const css = container.querySelector('style')!.textContent!
    for (const nom of ['--na-metal-3:', '--na-encre:', '--na-papier:', '--na-laque:']) expect(css, nom).toContain(nom)
    expect(css.startsWith('.rig-dessin-barre{')).toBe(true)
  })

  it('un onglet prend le dessin du bouton qui range son operation, ou celui de son domaine regroupe', () => {
    expect(cleOnglet({ titre: 'DCA', teinte: 'rcs' })).toBe('DCA')
    expect(cleOnglet({ titre: 'Tarifs', teinte: 'compta' })).toBe('compta')
    expect(cleOnglet({ titre: 'Inconnu', teinte: 'autre' })).toBe('feuille')
  })

  it('la classe du bouton s\'ajoute a celle du dessin ; un bouton inconnu prend la feuille', () => {
    const { container } = render(<><IconeDock cle="DCA" classe="na-icone" /><IconeDock cle="inconnu" /></>)
    const [dca, inconnu] = [...container.querySelectorAll('svg')]
    expect(dca!.getAttribute('class')).toBe('na-dessin na-icone')
    expect(dca!.dataset.dessin).toBe('DCA')
    expect(inconnu!.dataset.dessin).toBe('feuille')
  })
})
