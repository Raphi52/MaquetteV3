// surCoins : le bloc HTML pose sur les quatre coins d'un objet vu en perspective (scene.ts, poser). jsdom n'a pas de WebGL et ne joue
// jamais la scene : ce test est le seul a la verifier.
import { describe, expect, it } from 'vitest'
import { surCoins, type Coin } from './surCoins'

/** Ou la matrice CSS (matrix3d, rangee par colonnes, `transform-origin: 0 0`) envoie le point (u, v) du bloc. Une valeur manquante
 *  vaut NaN : le test echoue, il ne passe pas par defaut. */
function image(matrice: string, u: number, v: number): Coin {
  const [a = NaN, b = NaN, , d = NaN, e = NaN, f = NaN, , h = NaN, , , , , x = NaN, y = NaN, , w = NaN] = matrice.slice('matrix3d('.length, -1).split(',').map(Number)
  const z = d * u + h * v + w
  return [(a * u + e * v + x) / z, (b * u + f * v + y) / z]
}
const proche = ([x, y]: Coin, [cx, cy]: Coin) => {
  expect(x).toBeCloseTo(cx, 1)
  expect(y).toBeCloseTo(cy, 1)
}

describe('surCoins', () => {
  it('un bloc posé sur ses propres coins ne bouge pas', () => {
    expect(surCoins(200, 100, [[0, 0], [200, 0], [200, 100], [0, 100]])).toBe('matrix3d(1,0,0,0,0,1,0,0,0,0,1,0,0,0,0,1)')
  })

  it("chaque coin du bloc arrive sur le sien, en perspective, à un vingtième de pixel près", () => {
    const coins: [Coin, Coin, Coin, Coin] = [[40, 30], [310, 12], [290, 220], [55, 180]]
    const m = surCoins(200, 100, coins), [hautGauche, hautDroit, basDroit, basGauche] = coins
    proche(image(m, 0, 0), hautGauche)
    proche(image(m, 200, 0), hautDroit)
    proche(image(m, 200, 100), basDroit)
    proche(image(m, 0, 100), basGauche)
  })
})
