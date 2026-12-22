// LES JEUX D'ICONES (conv-3066) : la liste de la page et celle du C# (AccueilEtat.JeuxIcones) disent la meme chose. Un jeu connu
// d'un seul cote se choisirait sans etre retenu, ou serait retenu sans pouvoir s'afficher.

import { readFileSync } from 'node:fs'
import { join } from 'node:path'
import { describe, expect, it } from 'vitest'
import { EMPRUNTS, imageDe, jeuDe, JEUX } from './jeux'

describe('les jeux d\'icones', () => {
  it('le C# retient exactement ceux que la popup propose', () => {
    const cs = readFileSync(join(import.meta.dirname, '../../../../AccueilEtat.cs'), 'utf8')
    const liste = /JeuxIcones =>\s*\[([^\]]+)\]/.exec(cs)![1]!
    expect([...liste.matchAll(/"([a-z]+)"/g)].map((m) => m[1]!).sort()).toEqual(JEUX.map((j) => j.code).sort())
  })

  it('dix-huit jeux, trois lignes de six pleines, chacun son nom', () => {
    expect(JEUX.length).toBe(18)
    expect(new Set(JEUX.map((j) => j.nom)).size).toBe(18)
  })

  it('un code inconnu rend les objets d\'or', () => expect(jeuDe('plomb').code).toBe('or'))

  it('un jeu sans ses cinq cartes ajoutables montre son icone la plus proche ; un jeu complet, la sienne', () => {
    expect(Object.keys(EMPRUNTS).map((nom) => imageDe(nom, jeuDe('bd')))).toEqual(['affaires', 'dca', 'dossiers-rcs', 'dbe', 'feuille'].map((nom) => `objets/bd/${nom}.webp`))
    expect([imageDe('favoris', jeuDe('encre')), imageDe('audiences', jeuDe('bd'))]).toEqual(['objets/encre/favoris.webp', 'objets/bd/audiences.webp'])
  })
})
