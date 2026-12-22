// LA PLACE DANS UNE CARTE de l'accueil : son dessin, son titre, son contenu et ses comptes. Fonction pure, en unités de la
// page (--na-u) : Widgets.tsx pose ces nombres sur la carte, rig-nouvel-accueil.css les lit.

/** En dessous de cette largeur utile, un nombre vaut mieux qu'une liste coupée. */
export const ETROIT = 12.5
/** En dessous de cette hauteur utile, une seule ligne tient. */
export const BAS = 5

const MARGE = 1.05
/** Le dessin : à cette distance des deux bords de son coin, et le contenu à côté de lui. */
const COIN = .5, COTE = 5.35

export interface Plan {
  /** Pas assez large pour deux colonnes : le contenu passe sous le dessin, sur toute la largeur. */
  empile: boolean
  /** Le côté du dessin, et sa distance aux bords. */
  dessin: number
  coin: number
  /** Où commencent le titre et le contenu, depuis le coin de la carte. */
  titre: number
  gauche: number
  haut: number
  /** La place du contenu, en unites a la taille de ses textes. */
  large: number
  hauteur: number
  /** La colonne sous le dessin : où elle commence, combien de comptes y tiennent, et s'ils y tiennent en grand. */
  comptes: { haut: number, place: number, grands: (n: number) => boolean }
}

/** `lettre` : la taille des textes (1 : normale). Le contenu et les comptes se mesurent a cette taille, le dessin non. */
export function planDe(large: number, haut: number, lettre = 1): Plan {
  const empile = (large - COTE - MARGE) / lettre < ETROIT, dessin = empile ? 3.6 : 4.3, bas = COIN + dessin
  const gauche = empile ? MARGE : COTE, debut = empile ? 4.5 : 2.75, debutComptes = bas + (haut < 10 ? .3 : 1), libre = haut - debutComptes - .3
  return {
    empile, dessin, coin: COIN, gauche, haut: debut,
    titre: empile ? bas + .4 : gauche,
    large: (large - gauche - MARGE) / lettre, hauteur: (haut - debut - .5) / lettre,
    comptes: { haut: debutComptes, place: empile ? 0 : Math.max(0, Math.floor((libre + .4) / (3.4 * lettre))), grands: (n) => libre / n >= 4.4 * lettre },
  }
}
