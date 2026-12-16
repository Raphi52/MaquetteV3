import { readFileSync } from 'node:fs'
import { join } from 'node:path'
import { describe, expect, it } from 'vitest'
import { FONDS, fondDe } from './themes'

// La liste des themes fait foi cote C# (ThemesRig, AccueilEtat.cs) : un theme ajoute la-bas sans fond ici garderait
// celui du clair, sans que rien ne le dise.
const codes = Array.from(readFileSync(join(import.meta.dirname, '../../../../AccueilEtat.cs'), 'utf8')
  .matchAll(/new\("([a-z]+)",\s*"[^"]+",\s*"#[0-9A-Fa-f]{6}"\)/g), (m) => m[1]!)

describe('le fond de l\'accueil, un par theme', () => {
  it('chaque theme de ThemesRig a son fond, et aucun fond ne vise un theme disparu', () => {
    expect(codes.length).toBeGreaterThan(4)
    expect(Object.keys(FONDS).sort()).toEqual([...codes].sort())
  })

  it('les six matieres retenues servent toutes', () => {
    expect(new Set(Object.values(FONDS).map((f) => f.matiere))).toEqual(new Set(['marbre', 'soie', 'encre', 'prairie', 'papier', 'lagon']))
  })

  it('deux themes ne montrent jamais la meme image', () => {
    const images = Object.values(FONDS).map((f) => JSON.stringify(f))
    expect(new Set(images).size).toBe(images.length)
  })

  it('une matiere reprise dans une autre teinte donne les memes couleurs, aucune oubliee', () => {
    const noms = new Map<string, string>()
    for (const { matiere, teintes } of Object.values(FONDS)) {
      const cles = Object.keys(teintes).sort().join()
      expect(noms.get(matiere) ?? cles).toBe(cles)
      noms.set(matiere, cles)
    }
  })

  it('un code inconnu prend le fond du clair', () => {
    expect(fondDe('fuchsia')).toBe(FONDS.clair)
  })
})
