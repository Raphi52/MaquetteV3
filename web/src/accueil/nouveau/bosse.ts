// LA BOSSE D'UNE CARTE (/draft conv-3056, « Cadran ») : le coin haut gauche s'arrondit autour du dessin, et le tour du rond
// compte ce que la carte contient, une couleur par état. Fonctions pures, en unités de la page (--na-u) : Widgets.tsx tient
// la souris et recopie le tracé sur l'ombre, la matière et le trait ; rig-nouvel-accueil.css pose le reste.

/** En dessous de cette largeur utile, un nombre vaut mieux qu'une liste coupée. */
export const ETROIT = 12.5
/** En dessous de cette hauteur utile, une seule ligne tient. */
export const BAS = 5

const MARGE = 1.05
/** Le coin des cartes, le raccord creux entre la carte et sa bosse, et de combien la bosse dépasse des deux bords. */
const COIN = 1.2, RACCORD = .4, DEBORD = .82
/** Ce que l'ombre, la matière et le trait dépassent de la carte, pour que la bosse y tienne (inset de la feuille). */
export const AUTOUR = 1.2

export interface Plan {
  /** Pas assez large pour deux colonnes : le contenu passe sous le rond, sur toute la largeur. */
  empile: boolean
  /** Le rayon de la bosse. */
  rayon: number
  /** Où commencent le titre et le contenu, depuis le coin de la carte. */
  titre: number
  gauche: number
  haut: number
  /** La place du contenu, en unites a la taille de ses textes. */
  large: number
  hauteur: number
  /** La colonne sous le rond : où elle commence, combien de comptes y tiennent, et s'ils y tiennent en grand. */
  comptes: { haut: number, place: number, grands: (n: number) => boolean }
}

/** `lettre` : la taille des textes (1 : normale). Le contenu et les comptes se mesurent a cette taille, le cadran non. */
export function planDe(large: number, haut: number, lettre = 1): Plan {
  const empile = (large - 5.35 - MARGE) / lettre < ETROIT, rayon = empile ? 2.4 : 2.8, bas = 2 * rayon - DEBORD
  const gauche = empile ? MARGE : 5.35, debut = empile ? 4.5 : 2.75, debutComptes = bas + (haut < 10 ? .3 : 1), libre = haut - debutComptes - .3
  return {
    empile, rayon, gauche, haut: debut,
    titre: empile ? bas + .35 : gauche,
    large: (large - gauche - MARGE) / lettre, hauteur: (haut - debut - .5) / lettre,
    comptes: { haut: debutComptes, place: empile ? 0 : Math.max(0, Math.floor((libre + .4) / (3.4 * lettre))), grands: (n) => libre / n >= 4.4 * lettre },
  }
}

/** Le plus grand dessin de cette proportion (largeur sur hauteur) qui tient dans le cadran : [largeur, hauteur]. */
export function tailleDessin(ratio: number, rayon: number): [number, number] {
  const h = Math.min(3.3, 2 * (rayon - 1.12) / Math.hypot(1, ratio))
  return [h * ratio, h]
}

/**
 * Le contour, d'un seul trait : la carte de `l` × `h` pixels et sa bosse de rayon `r`, centrée à `c` du coin. `u` : l'unité en
 * pixels. L'origine est au coin des calques, à AUTOUR de celui de la carte.
 */
export function contour(l: number, h: number, c: number, r: number, u: number): string {
  const R = COIN * u, f = RACCORD * u, p = (x: number, y: number) => `${(x + AUTOUR * u).toFixed(2)} ${(y + AUTOUR * u).toFixed(2)}`
  const arc = (rayon: number, sens: 0 | 1, x: number, y: number) => `A${rayon.toFixed(2)} ${rayon.toFixed(2)} 0 0 ${sens} ${p(x, y)}`
  // Le raccord touche la carte à `d` du centre, et la bosse à la part `k` du chemin entre les deux centres.
  const d = Math.sqrt((r + f) ** 2 - (c + f) ** 2), k = f / (r + f), loin = c + d * (1 - k), pres = (c + f) * k - f
  return `M${p(c + d, 0)}L${p(l - R, 0)}${arc(R, 1, l, R)}L${p(l, h - R)}${arc(R, 1, l - R, h)}L${p(R, h)}${arc(R, 1, 0, h - R)}`
    + `L${p(0, c + d)}${arc(f, 0, pres, loin)}${arc(r, 1, c, c - r)}${arc(r, 1, loin, pres)}${arc(f, 0, c + d, 0)}Z`
}

const TOUR = 2 * Math.PI
/** Le vide entre deux couleurs, et la plus petite part qu'on distingue et qu'on vise encore, en radians. */
const JEU = .3, PETITE = .45

/** Le tour du cadran : une part par nombre, depuis le haut, dans le sens des aiguilles. Une part minuscule reste visible. */
export function arcs(nombres: readonly number[], r: number): string[] {
  const total = nombres.reduce((s, n) => s + n, 0), jeu = nombres.length > 1 ? JEU : .001
  const angles = nombres.map((n) => Math.max(PETITE, n / total * TOUR)), trop = angles.reduce((s, a) => s + a, 0) - TOUR
  if (trop > 0) angles[angles.indexOf(Math.max(...angles))]! -= trop
  const point = (a: number) => `${(r * Math.sin(a)).toFixed(3)} ${(-r * Math.cos(a)).toFixed(3)}`
  let a = 0
  return angles.map((angle) => {
    const de = a + jeu / 2, vers = a + angle - jeu / 2
    a += angle
    return `M${point(de)}A${r} ${r} 0 ${vers - de > Math.PI ? 1 : 0} 1 ${point(vers)}`
  })
}
