// LA TEINTE DES OBJETS DE L'ACCUEIL (conv-3057, 22/12/2026). Les images de wwwroot/objets/ sont peintes en or et en corail ;
// posees telles quelles, elles juraient des que le theme n'etait pas dore (Nympheas, Glacier...). Ici chaque objet garde sa
// lumiere, donc son relief et ses reflets, et change de matiere : son or prend le metal du theme (celui des liseres), son
// corail le rouge du theme (`relancer`). Le theme Bouquet, dont le metal est l'or des images, les rend comme elles sont.
//
// Une fois par image et par theme, dans un canevas : un filtre CSS se recalculerait a chaque pas d'une carte deplacee.

import { PALETTES, rvb } from './habits'

type Trois = [number, number, number]

const LINEAIRE = Float64Array.from({ length: 256 }, (_, i) => (i <= 10 ? i / 255 / 12.92 : ((i / 255 + .055) / 1.055) ** 2.4))
const PAS = 4095
const OCTET = Uint8ClampedArray.from({ length: PAS + 1 }, (_, i) => 255 * (i / PAS <= .0031308 ? i / PAS * 12.92 : 1.055 * (i / PAS) ** (1 / 2.4) - .055))
const octet = (v: number) => OCTET[v <= 0 ? 0 : v >= 1 ? PAS : Math.round(v * PAS)]!

/** La couleur en OKLab : la clarte percue, puis les deux axes de la teinte. */
export function oklab(r: number, v: number, b: number): Trois {
  const x = LINEAIRE[r]!, y = LINEAIRE[v]!, z = LINEAIRE[b]!
  const l = Math.cbrt(.4122214708 * x + .5363325363 * y + .0514459929 * z)
  const m = Math.cbrt(.2119034982 * x + .6806995451 * y + .1073969566 * z)
  const s = Math.cbrt(.0883024619 * x + .2817188376 * y + .6299787005 * z)
  return [
    .2104542553 * l + .7936177850 * m - .0040720468 * s,
    1.9779984951 * l - 2.4285922050 * m + .4505937099 * s,
    .0259040371 * l + .7827717662 * m - .8086757660 * s,
  ]
}

/** L'or et le corail des images : leur vivacite et leur angle de teinte, mesures sur les 25 objets. */
const OR = { vif: .112, angle: 75 }, CORAIL = { vif: .177, angle: 33.5 }
/** Au-dela, un metal tres vif (Rose noir) aplatirait le relief de l'objet. */
const VIF_MAX = 1.9

/** La rotation et l'echelle qui menent une matiere de l'image a la couleur du theme. */
function versCouleur(matiere: typeof OR, couleur: string): [number, number] {
  const [, a, b] = oklab(...rvb(couleur))
  const force = Math.min(VIF_MAX, Math.hypot(a, b) / matiere.vif), tour = Math.atan2(b, a) - matiere.angle * Math.PI / 180
  return [force * Math.cos(tour), force * Math.sin(tour)]
}

/** Repeint sur place des pixels RVBA : l'or et l'ivoire vers `metal`, le corail vers `rouge`. */
export function teinter(pixels: Uint8ClampedArray, metal: string, rouge: string): void {
  const [mc, ms] = versCouleur(OR, metal), [rc, rs] = versCouleur(CORAIL, rouge)
  for (let i = 0; i < pixels.length; i += 4) {
    if (!pixels[i + 3]) continue
    const [clair, a, b] = oklab(pixels[i]!, pixels[i + 1]!, pixels[i + 2]!)
    // La part de corail : de 0 (l'or) a 1, douce, pour que le bord d'une perle ne se decoupe pas.
    const angle = Math.atan2(b, a) * 180 / Math.PI
    const t = angle < -40 ? 0 : Math.min(1, Math.max(0, (58 - angle) / 14)) * Math.min(1, Math.max(0, (Math.hypot(a, b) - .05) / .05))
    const part = t * t * (3 - 2 * t), c = mc + (rc - mc) * part, s = ms + (rs - ms) * part
    const a2 = a * c - b * s, b2 = a * s + b * c
    const l = (clair + .3963377774 * a2 + .2158037573 * b2) ** 3
    const m = (clair - .1055613458 * a2 - .0638541728 * b2) ** 3
    const n = (clair - .0894841775 * a2 - 1.2914855480 * b2) ** 3
    pixels[i] = octet(4.0767416621 * l - 3.3077115913 * m + .2309699292 * n)
    pixels[i + 1] = octet(-1.2684380046 * l + 2.6097574011 * m - .3413193965 * n)
    pixels[i + 2] = octet(-.0041960863 * l - .7034186147 * m + 1.7076147010 * n)
  }
}

const fichier = (nom: string) => `objets/${nom}.webp`

async function peindre(nom: string, theme: string): Promise<string> {
  const { metal, relancer } = PALETTES[theme] ?? PALETTES.clair!
  const image = new Image()
  image.src = fichier(nom)
  await image.decode()
  const toile = document.createElement('canvas')
  toile.width = image.naturalWidth
  toile.height = image.naturalHeight
  const pinceau = toile.getContext('2d', { willReadFrequently: true })
  if (!pinceau) return fichier(nom)
  pinceau.drawImage(image, 0, 0)
  const pixels = pinceau.getImageData(0, 0, toile.width, toile.height)
  teinter(pixels.data, metal[0], relancer)
  pinceau.putImageData(pixels, 0, 0)
  const peinte = await new Promise<Blob | null>((rendre) => toile.toBlob(rendre, 'image/webp', .92))
  return peinte ? URL.createObjectURL(peinte) : fichier(nom)
}

const peintes = new Map<string, string>(), enCours = new Map<string, Promise<string>>()

/** L'image deja peinte aux couleurs du theme, s'il y en a une. */
export const objetPeint = (nom: string, theme: string) => peintes.get(`${theme}|${nom}`)

/** L'image de l'objet aux couleurs du theme. Impossible a peindre, il reste en or : mieux qu'un rond vide. */
export function peindreObjet(nom: string, theme: string): Promise<string> {
  const cle = `${theme}|${nom}`
  let travail = enCours.get(cle)
  if (!travail) {
    travail = peindre(nom, theme).catch(() => fichier(nom)).then((url) => { peintes.set(cle, url); return url })
    enCours.set(cle, travail)
  }
  return travail
}
