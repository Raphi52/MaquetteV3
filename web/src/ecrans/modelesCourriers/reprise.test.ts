import { describe, expect, it } from 'vitest'
import { appliquer, comparer, couper, reunir } from './reprise'

const lettre = (...p: string[]) => `<div>${p.map((t) => `<p>${t}</p>`).join('\n')}</div>`

describe('modelesCourriers/reprise', () => {
  it('coupe et recolle au caractère près', () => {
    const l = lettre('a', 'b <b>c</b>') + '<table><tr><td>d</td></tr></table> fin'
    expect(couper(l).join('')).toBe(l)
    expect(couper(l).length).toBeGreaterThan(5)
  })

  it('les changements reposés sur leur départ redonnent le texte, quel qu’il soit (3 000 tirages)', () => {
    let graine = 7
    const hasard = (n: number) => { graine = (graine * 1103515245 + 12345) % 2147483648; return Math.floor((graine / 2147483648) * n) }
    const suite = () => Array.from({ length: hasard(9) }, () => 'abcd'[hasard(4)]!)
    for (let i = 0; i < 3000; i++) {
      const [a, b] = [suite(), suite()]
      expect(appliquer(a, comparer(a, b))).toEqual(b)
      // Le meme changement des deux cotes, ou un seul cote qui change : rien ne se croise.
      expect(reunir(comparer(a, b), comparer(a, b))).toEqual({ changements: comparer(a, b), croises: false })
      expect(appliquer(a, reunir([], comparer(a, b)).changements)).toEqual(b)
    }
  })

  it('réunit deux textes partis du même : chacun garde ce qu’il a changé, l’agent l’emporte là où ils se croisent', () => {
    const depart = ['a', 'b', 'c', 'd', 'e']
    const reuni = (agent: string[], collegue: string[]) => {
      const { changements, croises } = reunir(comparer(depart, agent), comparer(depart, collegue))
      return [appliquer(depart, changements).join(''), croises]
    }
    expect(reuni(['a', 'B', 'c', 'd', 'e'], ['a', 'b', 'c', 'D', 'x', 'e'])).toEqual(['aBcDxe', false])
    expect(reuni(['a', 'B', 'c', 'd', 'e'], ['a', 'X', 'Y', 'd', 'e'])).toEqual(['aBYde', true])
    expect(reuni(['a', 'b', '1', 'c', 'd', 'e'], ['a', 'b', '2', 'c', 'd', 'e'])).toEqual(['ab21cde', false])
    expect(reuni(['a', 'c', 'd', 'e'], ['a', 'b', 'c', 'd'])).toEqual(['acd', false])
  })
})
