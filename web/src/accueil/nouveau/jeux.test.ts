// LES JEUX D'ICONES (conv-3066) : la liste de la page et celle du C# (AccueilEtat.JeuxIcones) disent la meme chose. Un jeu connu
// d'un seul cote se choisirait sans etre retenu, ou serait retenu sans pouvoir s'afficher.

import { readFileSync } from 'node:fs'
import { join } from 'node:path'
import { describe, expect, it } from 'vitest'
import { imageDe, jeuDe, JEUX } from './jeux'

describe('les jeux d\'icones', () => {
  it('le C# retient exactement ceux que la popup propose', () => {
    const cs = readFileSync(join(import.meta.dirname, '../../../../AccueilEtat.cs'), 'utf8')
    const liste = /JeuxIcones =>\s*\[([^\]]+)\]/.exec(cs)![1]!
    expect([...liste.matchAll(/"([a-z]+)"/g)].map((m) => m[1]!).sort()).toEqual(JEUX.map((j) => j.code).sort())
  })

  it('vingt-huit jeux, quatre lignes de sept pleines, chacun son nom', () => {
    expect(JEUX.length).toBe(28)
    expect(new Set(JEUX.map((j) => j.nom)).size).toBe(28)
  })

  it('un code inconnu rend les objets d\'or', () => expect(jeuDe('plomb').code).toBe('or'))

  it('un objet a son image dans son jeu', () => expect(imageDe('favoris', jeuDe('bd'))).toBe('objets/bd/favoris.webp'))
})
