import { statSync } from 'node:fs'
import { join } from 'node:path'
import { afterEach, describe, expect, it } from 'vitest'
import { creerTerre, IMAGES_TERRE, VILLES, type Terre } from './terre'

const wwwroot = join(import.meta.dirname, '../../../../wwwroot')
let terre: Terre | null = null
const nouvelle = () => (terre = creerTerre(IMAGES_TERRE))
afterEach(() => { terre?.detruire(); terre = null })

describe('La ligne du jour suit les enveloppes traitees', () => {
  it("l'aube est sur Kiev au depart, sur Paris vers la fin, et quitte l'Europe quand tout est traite", () => {
    const t = nouvelle()
    expect(t.ville()).toBe('Kiev')
    t.part(.85)
    expect(t.ville()).toBe('Paris')
    t.part(1)
    expect(t.ville()).toBe('')
  })

  it("elle passe chaque ville de la table, d'est en ouest, a pas egaux", () => {
    const t = nouvelle(), pas = VILLES.length - 1
    expect(Array.from({ length: VILLES.length }, (_, i) => { t.part(i / pas); return t.ville() }))
      .toEqual(['Kiev', 'Bucarest', 'Varsovie', 'Vienne', 'Rome', 'Milan', 'Grenoble', 'Paris', ''])
    expect(VILLES.map(([meridien]) => meridien)).toEqual([...VILLES.map(([meridien]) => meridien)].sort((a, b) => b - a))
  })

  it('la part est bornee entre 0 et 1 : en deca, la nuit du depart ; au-dela, le plein jour ; sans part, le depart', () => {
    const t = nouvelle()
    t.part(-.4, true)
    expect(t.ville()).toBe('Kiev')
    t.part(3, true)
    expect(t.ville()).toBe('')
    t.part(Number.NaN)
    expect(t.ville()).toBe('Kiev')
  })
})

describe('Le cachet sur la Terre', () => {
  it("frapper allume un eclat qui s'eteint en une seconde", () => {
    const t = nouvelle()
    t.avancer(5, .016, 0, 0)
    expect(t.eclat()).toBeLessThan(1e-6)
    t.frapper(.3, .6, 10)
    t.avancer(10, .016, 0, 0)
    expect(t.eclat()).toBeCloseTo(.12, 5)
    t.avancer(11, .016, 0, 0)
    expect(t.eclat()).toBeLessThan(.02)
  })
})

describe('Les photos de la Terre', () => {
  it("n'est pas prete tant qu'elles ne sont pas arrivees", () => {
    expect(nouvelle().prete()).toBe(false)
  })

  it('sont dans wwwroot/fonds/, en WebP, et pesent moins de 1,5 Mo a elles trois', () => {
    const octets = Object.values(IMAGES_TERRE).map((adresse) => {
      expect(adresse).toMatch(/^fonds\/enveloppes-terre-[a-z]+\.webp$/)
      return statSync(join(wwwroot, adresse)).size
    })
    expect(octets.every((n) => n > 50_000)).toBe(true)
    expect(octets.reduce((a, b) => a + b, 0)).toBeLessThan(1_500_000)
  })
})
