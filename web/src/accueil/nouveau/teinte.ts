// LA TEINTE DES OBJETS DE L'ACCUEIL (conv-3057, 22/12/2026). Les images de wwwroot/objets/ sont peintes en or et en corail ;
// posees telles quelles, elles juraient des que le theme n'etait pas dore (Nympheas, Glacier...). Ici chaque objet garde sa
// lumiere, donc son relief et ses reflets, et change de matiere : son or prend le metal du theme (celui des liseres), son
// corail le rouge du theme (`relancer`). Le theme Bouquet, dont le metal est l'or des images, les rend comme elles sont.
// Chaque jeu d'icones (jeux.ts) suit le theme de meme : par sa matiere (conv-3066), ou encre par encre (conv-3290).
//
// Une fois par image et par theme, dans un canevas : un filtre CSS se recalculerait a chaque pas d'une carte deplacee.

import { PALETTES, rvb, type Palette } from './habits'
import { imageDe, jeuDe, type Encre, type Jeu, type Matiere } from './jeux'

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
type Teinte = Pick<Matiere, 'vif' | 'angle'>
const OR: Teinte = { vif: .112, angle: 75 }, CORAIL = { vif: .177, angle: 33.5 }
/** Le lisere des corps d'encre ou de laque sur un panneau sombre. */
export const LISERE_NUIT = '#FFF3D9'
/** Au-dela, un metal tres vif (Rose noir) aplatirait le relief de l'objet. */
const VIF_MAX = 1.9

/** La rotation et l'echelle qui menent une matiere de l'image a la couleur du theme. */
function versCouleur(matiere: Teinte, couleur: string, forceMax = VIF_MAX): [number, number] {
  const [, a, b] = oklab(...rvb(couleur))
  const force = Math.min(forceMax, Math.hypot(a, b) / matiere.vif), tour = Math.atan2(b, a) - matiere.angle * Math.PI / 180
  return [force * Math.cos(tour), force * Math.sin(tour)]
}

/** Ecrit une couleur OKLab dans des pixels RVBA. */
function poser(pixels: Uint8ClampedArray, i: number, clair: number, a: number, b: number) {
  const l = (clair + .3963377774 * a + .2158037573 * b) ** 3
  const m = (clair - .1055613458 * a - .0638541728 * b) ** 3
  const n = (clair - .0894841775 * a - 1.2914855480 * b) ** 3
  pixels[i] = octet(4.0767416621 * l - 3.3077115913 * m + .2309699292 * n)
  pixels[i + 1] = octet(-1.2684380046 * l + 2.6097574011 * m - .3413193965 * n)
  pixels[i + 2] = octet(-.0041960863 * l - .7034186147 * m + 1.7076147010 * n)
}

/** Repeint sur place des pixels RVBA : l'or et l'ivoire vers `metal`, le corail vers `rouge`. */
function teinter(pixels: Uint8ClampedArray, metal: string, rouge: string): void {
  const [mc, ms] = versCouleur(OR, metal), [rc, rs] = versCouleur(CORAIL, rouge)
  for (let i = 0; i < pixels.length; i += 4) {
    if (!pixels[i + 3]) continue
    const [clair, a, b] = oklab(pixels[i]!, pixels[i + 1]!, pixels[i + 2]!)
    // La part de corail : de 0 (l'or) a 1, douce, pour que le bord d'une perle ne se decoupe pas.
    const angle = Math.atan2(b, a) * 180 / Math.PI
    const t = angle < -40 ? 0 : Math.min(1, Math.max(0, (58 - angle) / 14)) * Math.min(1, Math.max(0, (Math.hypot(a, b) - .05) / .05))
    const part = t * t * (3 - 2 * t), c = mc + (rc - mc) * part, s = ms + (rs - ms) * part
    poser(pixels, i, clair, a * c - b * s, a * s + b * c)
  }
}

/** Au-dela, un accent tres vif (Barbie) ferait crier un jeu tout entier de sa couleur. */
const ACCORD_MAX = 1.35

/** Repeint sur place un jeu d'une seule matiere (porcelaine, papier, trait) : elle tourne vers la couleur du theme, le blanc
 *  reste blanc. `clarte` eclaircit la partie coloree seule, ou tout le dessin d'une encre unie. */
function accorder(pixels: Uint8ClampedArray, matiere: Teinte & Pick<Matiere, 'unie'>, couleur: string, clarte = 0): void {
  const [c, s] = versCouleur(matiere, couleur, ACCORD_MAX)
  for (let i = 0; i < pixels.length; i += 4) {
    if (!pixels[i + 3]) continue
    const [clair, a, b] = oklab(pixels[i]!, pixels[i + 1]!, pixels[i + 2]!)
    poser(pixels, i, clair + clarte * (matiere.unie ? 1 : Math.min(1, Math.hypot(a, b) / matiere.vif)), a * c - b * s, a * s + b * c)
  }
}

/** Au-dela, le rouge vif d'un theme sature et l'objet perd son relief. */
const ENCRE_MAX = 1.05
/** L'ecart d'angle, en degres, ou deux encres voisines se fondent l'une dans l'autre. */
const FONDU = 12
/** Un corps noir devient une laque de couleur : la clarte et la vivacite qu'il y gagne. */
const NOIR = { sousClarte: .5, clarte: .09, vif: .1 }

/** Repeint sur place un jeu de plusieurs encres : chaque pixel suit l'encre dont il est le plus proche, vers la couleur que le
 *  theme lui donne. Les gris et les blancs restent ; le noir prend `noir`, s'il est donne. */
function encrer(pixels: Uint8ClampedArray, encres: readonly Encre[], palette: Palette, nuit: boolean, noir?: string): void {
  const tours = encres.map((e) => [...versCouleur(e, e.vers(palette), ENCRE_MAX), ((nuit && e.nuit) || 0) / e.vif])
  const [, na, nb] = noir ? oklab(...rvb(noir)) : [0, 0, 0], force = Math.min(1, NOIR.vif / (Math.hypot(na, nb) || 1))
  // Un angle au degre pres suffit : le melange des encres se calcule une fois pour chacun.
  const melanges = Array.from({ length: 360 }, (_, angle) => {
    const ecarts = encres.map((e) => Math.abs(((angle - e.angle + 540) % 360) - 180)), pres = Math.min(...ecarts)
    const parts = ecarts.map((d) => Math.exp((pres - d) / FONDU * 2)), somme = parts.reduce((x, y) => x + y, 0)
    return [0, 1, 2].map((axe) => tours.reduce((total, tour, n) => total + tour[axe]! * parts[n]! / somme, 0)) as Trois
  })
  for (let i = 0; i < pixels.length; i += 4) {
    if (!pixels[i + 3]) continue
    const [clair, a, b] = oklab(pixels[i]!, pixels[i + 1]!, pixels[i + 2]!)
    const [c, s, jour] = melanges[(Math.round(Math.atan2(b, a) * 180 / Math.PI) + 360) % 360]!
    const vif = Math.hypot(a, b), part = noir ? Math.max(0, 1 - clair / NOIR.sousClarte) * Math.max(0, 1 - vif / .05) : 0
    // Seul le fonce s'eclaircit : une encre claire se lit deja.
    poser(pixels, i, clair + part * NOIR.clarte + jour * vif * Math.max(0, Math.min(1, (.75 - clair) / .25)), a * c - b * s + part * force * na, a * s + b * c + part * force * nb)
  }
}

/** Repeint sur place des pixels RVBA d'un jeu aux couleurs du theme : ses images, et ses petits dessins en traits (matieres.ts). */
export function peindrePixels(pixels: Uint8ClampedArray, { teinte, noir }: Jeu, palette: Palette, nuit: boolean): void {
  if (teinte === 'or') teinter(pixels, palette.metal[0], palette.relancer)
  else if ('vers' in teinte) accorder(pixels, teinte, teinte.vers(palette), (nuit ? teinte.nuit : teinte.jour) ?? 0)
  else encrer(pixels, teinte, palette, nuit, noir?.(palette))
}

/** Les panneaux sombres ne changent l'image que d'un jeu qui y reagit : les autres la partagent. */
const cleDe = (nom: string, theme: string, jeu: Jeu, nuit: boolean) =>
  `${theme}|${nuit && (jeu.sombre || [jeu.teinte].flat().some((t) => typeof t === 'object' && t.nuit)) ? 'nuit' : 'jour'}|${imageDe(nom, jeu)}`

async function peindre(nom: string, theme: string, jeu: Jeu, nuit: boolean): Promise<string> {
  const palette = PALETTES[theme] ?? PALETTES.clair!
  const image = new Image()
  image.src = imageDe(nom, jeu)
  await image.decode()
  const toile = document.createElement('canvas')
  toile.width = image.naturalWidth
  toile.height = image.naturalHeight
  const pinceau = toile.getContext('2d', { willReadFrequently: true })
  if (!pinceau) return imageDe(nom, jeu)
  pinceau.drawImage(image, 0, 0)
  const pixels = pinceau.getImageData(0, 0, toile.width, toile.height)
  peindrePixels(pixels.data, jeu, palette, nuit)
  pinceau.putImageData(pixels, 0, 0)
  if (nuit && jeu.sombre) {
    // Le lisere, dessous : l'image redessinee dans sa propre lueur. Dans l'image, il ne coute rien a une carte deplacee.
    const objet = await createImageBitmap(toile)
    pinceau.globalCompositeOperation = 'destination-over'
    pinceau.shadowColor = LISERE_NUIT
    pinceau.shadowBlur = 7
    for (let i = 0; i < 2; i++) pinceau.drawImage(objet, 0, 0)
    objet.close()
  }
  const peinte = await new Promise<Blob | null>((rendre) => toile.toBlob(rendre, 'image/webp', .92))
  return peinte ? URL.createObjectURL(peinte) : imageDe(nom, jeu)
}

const peintes = new Map<string, string>(), enCours = new Map<string, Promise<string>>()

/** L'image peinte, prete a montrer, s'il y en a deja une. */
export const objetPeint = (nom: string, theme: string, code: string, nuit: boolean) => peintes.get(cleDe(nom, theme, jeuDe(code), nuit))

/** L'image de l'objet aux couleurs du theme. Impossible a peindre, il garde les siennes : mieux qu'un rond vide. */
export function peindreObjet(nom: string, theme: string, code: string, nuit: boolean): Promise<string> {
  const jeu = jeuDe(code), cle = cleDe(nom, theme, jeu, nuit)
  let travail = enCours.get(cle)
  if (!travail) {
    travail = peindre(nom, theme, jeu, nuit).catch(() => imageDe(nom, jeu)).then((url) => { peintes.set(cle, url); return url })
    enCours.set(cle, travail)
  }
  return travail
}
