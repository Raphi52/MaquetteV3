// ECRIRE SUR UN OBJET DE LA SCENE (conv-2693, maquette 4, texte-sur-feuille.js) : un bloc HTML pose sur les quatre coins d'une
// enveloppe ou d'une feuille vues en perspective. Le texte reste du vrai texte, net, lisible et cliquable, ou que l'objet soit tourne.

export type Coin = readonly [x: number, y: number]

/** La transformation CSS qui amene le rectangle `l` x `h` (pixels, origine en haut a gauche, `transform-origin: 0 0`) sur les quatre
 *  points (haut gauche, haut droit, bas droit, bas gauche), en pixels : une homographie, ecrite en matrix3d. */
export function surCoins(l: number, h: number, [[x0, y0], [x1, y1], [x2, y2], [x3, y3]]: readonly [Coin, Coin, Coin, Coin]): string {
  const ax = x1 - x2, bx = x3 - x2, sx = x0 - x1 + x2 - x3, ay = y1 - y2, by = y3 - y2, sy = y0 - y1 + y2 - y3, den = ax * by - bx * ay
  const g = (sx * by - bx * sy) / den, k = (ax * sy - sx * ay) / den
  const m = [(x1 - x0 + g * x1) / l, (y1 - y0 + g * y1) / l, 0, g / l, (x3 - x0 + k * x3) / h, (y3 - y0 + k * y3) / h, 0, k / h, 0, 0, 1, 0, x0, y0, 0, 1]
  return `matrix3d(${m.map((v) => +v.toFixed(7)).join(',')})`
}
