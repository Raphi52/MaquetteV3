// Les objets de l'accueil suivent le theme (conv-3057) : ils restaient dores partout, et juraient dans les themes mauves,
// bleus ou roses. Mesure sur les teintes relevees dans les images : l'or a trois lumieres, l'ivoire, le corail.

import { describe, expect, it } from 'vitest'
import { PALETTES, rvb } from './habits'
import { jeuDe, JEUX, type Matiere } from './jeux'
import { accorder, objetPeint, oklab, teinter } from './teinte'

const OR = ['#8A6430', '#C0924B', '#D9B06A'], IVOIRE = '#EFE0C8', CORAIL = '#D94A35'
const angle = ([, a, b]: number[]) => Math.atan2(b!, a!) * 180 / Math.PI
const vif = ([, a, b]: number[]) => Math.hypot(a!, b!)
const ecart = (x: number, y: number) => Math.abs(((x - y + 540) % 360) - 180)

function peint(couleur: string, theme: string) {
  const p = PALETTES[theme]!, pixels = new Uint8ClampedArray([...rvb(couleur), 255])
  teinter(pixels, p.metal[0], p.relancer)
  return oklab(pixels[0]!, pixels[1]!, pixels[2]!)
}

describe('la teinte des objets', () => {
  it.each(Object.keys(PALETTES))('%s : le metal des objets est celui du theme, le corail son rouge', (theme) => {
    const metal = oklab(...rvb(PALETTES[theme]!.metal[0])), rouge = oklab(...rvb(PALETTES[theme]!.relancer))
    for (const or of OR) expect(ecart(angle(peint(or, theme)), angle(metal)), `${or} de ${theme}`).toBeLessThan(14)
    expect(ecart(angle(peint(CORAIL, theme)), angle(rouge)), `le corail de ${theme}`).toBeLessThan(12)
  })

  it.each(Object.keys(PALETTES))('%s : le relief reste, la lumiere de chaque matiere ne bouge pas', (theme) => {
    for (const c of [...OR, IVOIRE]) expect(Math.abs(peint(c, theme)[0] - oklab(...rvb(c))[0]), `${c} de ${theme}`).toBeLessThan(.05)
    expect(vif(peint(IVOIRE, theme)), `l'ivoire de ${theme} reste pale`).toBeLessThan(.075)
  })

  it('le theme Bouquet, dore comme les images, les rend telles qu\'elles ont ete choisies', () => {
    for (const c of [...OR, IVOIRE]) {
      const avant = oklab(...rvb(c)), apres = peint(c, 'bouquet')
      expect(Math.hypot(...avant.map((v, i) => v - apres[i]!)), c).toBeLessThan(.02)
    }
  })

  // Les teintes relevees dans les images des jeux d'une seule matiere (conv-3066) : le bleu de la porcelaine et du trait, le papier de l'origami.
  const MATIERES: [string, string][] = [['porcelaine', '#1F3FB0'], ['origami', '#E8874A'], ['trait', '#2447C8']]
  it.each(MATIERES.flatMap(([jeu, couleur]) => Object.keys(PALETTES).map((theme) => [jeu, theme, couleur] as const)))('%s en %s : sa matiere prend la couleur du theme, son blanc reste blanc', (code, theme, couleur) => {
    const matiere = jeuDe(code).teinte as Matiere, voulue = matiere.vers(PALETTES[theme]!), pixels = new Uint8ClampedArray([...rvb(couleur), 255, 255, 255, 255, 255])
    accorder(pixels, matiere, voulue)
    const peinte = oklab(pixels[0]!, pixels[1]!, pixels[2]!), cible = oklab(...rvb(voulue))
    if (vif(cible) > .05 && vif(peinte) > .03) expect(ecart(angle(peinte), angle(cible))).toBeLessThan(22)
    expect(Math.min(...pixels.slice(4, 7))).toBeGreaterThan(250)
  })

  it('un jeu qui garde ses couleurs montre son image telle quelle ; un corps d\'encre attend son lisere sur un panneau sombre', () => {
    expect([objetPeint('delais', 'dunes', 'vives', true), objetPeint('delais', 'dunes', 'laque', false)]).toEqual(['objets/vives/delais.webp', 'objets/laque/delais.webp'])
    expect([objetPeint('delais', 'dunes', 'laque', true), objetPeint('delais', 'dunes', 'or', false)]).toEqual([undefined, undefined])
    expect(JEUX.filter((j) => j.teinte).map((j) => j.code)).toEqual(['porcelaine', 'origami', 'trait', 'or', 'encre', 'aplat', 'relief', 'gravure'])
  })

  it('un pixel transparent n\'est pas touche', () => {
    const pixels = new Uint8ClampedArray([200, 150, 60, 0])
    teinter(pixels, '#8C86C8', '#BF3350')
    expect([...pixels]).toEqual([200, 150, 60, 0])
  })
})
