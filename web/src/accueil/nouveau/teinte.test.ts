// Les objets de l'accueil suivent le theme (conv-3057) : ils restaient dores partout, et juraient dans les themes mauves,
// bleus ou roses. Mesure sur les teintes relevees dans les images : l'or a trois lumieres, l'ivoire, le corail.

import { describe, expect, it } from 'vitest'
import { PALETTES, rvb } from './habits'
import { jeuDe, JEUX, type Encre, type Matiere } from './jeux'
import { MATIERES } from './matieres'
import { objetPeint, oklab, peindrePixels } from './teinte'

const OR = ['#8A6430', '#C0924B', '#D9B06A'], IVOIRE = '#EFE0C8', CORAIL = '#D94A35'
const angle = ([, a, b]: number[]) => Math.atan2(b!, a!) * 180 / Math.PI
const vif = ([, a, b]: number[]) => Math.hypot(a!, b!)
const ecart = (x: number, y: number) => Math.abs(((x - y + 540) % 360) - 180)

/** Une couleur OKLab en RVB. */
function enRvb(l: number, a: number, b: number) {
  const [x, y, z] = [l + .3963377774 * a + .2158037573 * b, l - .1055613458 * a - .0638541728 * b, l - .0894841775 * a - 1.2914855480 * b].map((v) => v ** 3) as [number, number, number]
  return [4.0767416621 * x - 3.3077115913 * y + .2309699292 * z, -1.2684380046 * x + 2.6097574011 * y - .3413193965 * z, -.0041960863 * x - .7034186147 * y + 1.7076147010 * z]
    .map((v) => Math.round(255 * (v <= .0031308 ? Math.max(0, v) * 12.92 : 1.055 * Math.min(1, v) ** (1 / 2.4) - .055)))
}

function peint(couleur: string, theme: string) {
  const pixels = new Uint8ClampedArray([...rvb(couleur), 255])
  peindrePixels(pixels, jeuDe('or'), PALETTES[theme]!, false)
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
  const D_UNE_MATIERE: [string, string][] = [['porcelaine', '#1F3FB0'], ['origami', '#E8874A'], ['trait', '#2447C8']]
  it.each(D_UNE_MATIERE.flatMap(([jeu, couleur]) => Object.keys(PALETTES).map((theme) => [jeu, theme, couleur] as const)))('%s en %s : sa matiere prend la couleur du theme, son blanc reste blanc', (code, theme, couleur) => {
    const matiere = jeuDe(code).teinte as Matiere, voulue = matiere.vers(PALETTES[theme]!), pixels = new Uint8ClampedArray([...rvb(couleur), 255, 255, 255, 255, 255])
    peindrePixels(pixels, jeuDe(code), PALETTES[theme]!, false)
    const peinte = oklab(pixels[0]!, pixels[1]!, pixels[2]!), cible = oklab(...rvb(voulue))
    if (vif(cible) > .05 && vif(peinte) > .03) expect(ecart(angle(peinte), angle(cible))).toBeLessThan(22)
    expect(Math.min(...pixels.slice(4, 7))).toBeGreaterThan(250)
  })

  // conv-3290 : dix jeux sur dix-huit gardaient leurs couleurs, et « les couleurs devraient changer en fonction du theme ».
  const aEncres = JEUX.flatMap((j) => Array.isArray(j.teinte) ? [[j.code, j.teinte as readonly Encre[]] as const] : [])
  it.each(aEncres)('%s : chacune de ses encres prend la couleur que le theme lui donne, dans chaque theme', (code, encres) => {
    for (const theme of Object.keys(PALETTES)) for (const { angle: a, vif: v, vers } of encres) {
      const tour = a * Math.PI / 180, pixels = new Uint8ClampedArray([...enRvb(.62, v * .6 * Math.cos(tour), v * .6 * Math.sin(tour)), 255, 255, 255, 255, 255])
      peindrePixels(pixels, jeuDe(code), PALETTES[theme]!, false)
      const peinte = oklab(pixels[0]!, pixels[1]!, pixels[2]!), cible = oklab(...rvb(vers(PALETTES[theme]!)))
      if (vif(cible) > .05) expect(ecart(angle(peinte), angle(cible)), `encre a ${a} degres en ${theme}`).toBeLessThan(25)
      expect(Math.abs(peinte[0] - .62), `la lumiere, encre a ${a} degres en ${theme}`).toBeLessThan(.06)
      expect(Math.min(...pixels.slice(4, 7)), 'le blanc reste blanc').toBeGreaterThan(250)
    }
  })

  it.each(JEUX.map((j) => j.code))('%s : ses couleurs changent d\'un theme a l\'autre', (code) => {
    const { corps, tube, rouge, bord } = MATIERES[code] ?? { corps: [], tube: OR[1]!, rouge: CORAIL, bord: OR[0]! }
    const couleurs = [tube, rouge, bord, ...corps.map((c) => c.tube ?? c.bord)]
    const vues = ['bouquet', 'violet', 'glacier', 'sakura', 'foret'].map((theme) => {
      const pixels = new Uint8ClampedArray(couleurs.flatMap((c) => [...rvb(c), 255]))
      peindrePixels(pixels, jeuDe(code), PALETTES[theme]!, false)
      return pixels.join()
    })
    expect(new Set(vues).size).toBe(vues.length)
  })

  it('l\'encre foncee de l\'affiche s\'eclaircit sur un panneau sombre', () => {
    const clartes = [false, true].map((nuit) => {
      const pixels = new Uint8ClampedArray([...rvb('#0C5A63'), 255])
      peindrePixels(pixels, jeuDe('affiche'), PALETTES.bouquet!, nuit)
      return oklab(pixels[0]!, pixels[1]!, pixels[2]!)[0]
    })
    expect(clartes[1]! - clartes[0]!).toBeGreaterThan(.1)
  })

  it('la laque noire prend la couleur du corps du theme, et reste sombre', () => {
    const pixels = new Uint8ClampedArray([24, 23, 28, 255])
    peindrePixels(pixels, jeuDe('laque'), PALETTES.violet!, false)
    const peinte = oklab(pixels[0]!, pixels[1]!, pixels[2]!)
    expect([ecart(angle(peinte), angle(oklab(...rvb(PALETTES.violet!.corps[0])))) < 20, vif(peinte) > .04, peinte[0] < .4]).toEqual([true, true, true])
  })

  it('une image pas encore peinte ne se montre pas dans ses couleurs d\'origine', () => {
    for (const { code } of JEUX) expect(objetPeint('delais', 'dunes', code, false), code).toBeUndefined()
  })

  it('un pixel transparent n\'est pas touche', () => {
    const pixels = new Uint8ClampedArray([200, 150, 60, 0])
    for (const jeu of JEUX) peindrePixels(pixels, jeu, PALETTES.nympheas!, false)
    expect([...pixels]).toEqual([200, 150, 60, 0])
  })
})
