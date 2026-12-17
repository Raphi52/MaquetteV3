import { existsSync, readFileSync } from 'node:fs'
import { join } from 'node:path'
import { describe, expect, it } from 'vitest'
import { FONDS, fondDe } from './themes'

// La liste des themes fait foi cote C# (ThemesRig, AccueilEtat.cs) : un theme ajoute la-bas sans fond ici garderait
// celui du clair, sans que rien ne le dise.
const codes = Array.from(readFileSync(join(import.meta.dirname, '../../../../AccueilEtat.cs'), 'utf8')
  .matchAll(/new\("([a-z]+)",\s*"[^"]+",\s*"#[0-9A-Fa-f]{6}"\)/g), (m) => m[1]!)

const wwwroot = join(import.meta.dirname, '../../../../wwwroot'), tableaux = Object.keys(FONDS).filter((t) => FONDS[t]!.matiere === 'tableau')

describe('le fond de l\'accueil, un par theme', () => {
  it('chaque theme de ThemesRig a son fond, et aucun fond ne vise un theme disparu', () => {
    expect(codes.length).toBeGreaterThan(4)
    expect(Object.keys(FONDS).sort()).toEqual([...codes].sort())
  })

  it('les six matieres retenues servent toutes, et vingt themes ont leur tableau', () => {
    expect(new Set(Object.values(FONDS).map((f) => f.matiere))).toEqual(new Set(['marbre', 'soie', 'encre', 'prairie', 'papier', 'lagon', 'tableau']))
    expect(tableaux).toHaveLength(20)
  })

  // Une peinture absente laisserait l'accueil sur sa couleur unie, avec une ligne dans la console pour seul indice.
  it.each(tableaux)('%s : sa peinture et son relief sont dans wwwroot/fonds/, et quelque chose y bouge', (theme) => {
    expect([`${theme}.webp`, `${theme}-relief.webp`].filter((f) => !existsSync(join(wwwroot, 'fonds', f)))).toEqual([])
    const fond = FONDS[theme]!
    if (fond.matiere !== 'tableau') throw new Error('pas un tableau')
    const { relief, horizon: _, source: __, ...anime } = fond.vie
    expect(relief).toBeGreaterThan(0)
    expect(relief).toBeLessThan(.04)
    expect(Object.keys(anime).length).toBeGreaterThan(0)
  })

  it('la feuille de vignettes des reglages en porte une par theme (npm run fonds -- --vignettes)', () => {
    const webp = readFileSync(join(wwwroot, 'rig-fonds-accueil.webp'))
    // Les deux en-tetes WebP qu'un navigateur ecrit : etendu (VP8X, taille moins un) ou simple.
    const taille = webp.toString('latin1', 12, 16) === 'VP8X' ? [webp.readUIntLE(24, 3) + 1, webp.readUIntLE(27, 3) + 1] : [webp.readUInt16LE(26) & 0x3fff, webp.readUInt16LE(28) & 0x3fff]
    expect(taille).toEqual([360, 230 * Object.keys(FONDS).length])
  })

  it('deux themes ne montrent jamais la meme image', () => {
    const images = Object.values(FONDS).map((f) => JSON.stringify(f))
    expect(new Set(images).size).toBe(images.length)
  })

  it('une matiere reprise dans une autre teinte donne les memes couleurs, aucune oubliee', () => {
    const noms = new Map<string, string>()
    for (const fond of Object.values(FONDS)) {
      if (fond.matiere === 'tableau') continue
      const { matiere, teintes } = fond
      const cles = Object.keys(teintes).sort().join()
      expect(noms.get(matiere) ?? cles).toBe(cles)
      noms.set(matiere, cles)
    }
  })

  it('un code inconnu prend le fond du clair', () => {
    expect(fondDe('fuchsia')).toBe(FONDS.clair)
  })
})
