// LA PLACE DANS UNE CARTE de l'accueil : son dessin, son titre, son contenu et ses comptes. Fonction pure, en unités de la
// page (--na-u) : Widgets.tsx pose ces nombres sur la carte, rig-nouvel-accueil.css les lit.

/** En dessous de cette largeur utile, un nombre vaut mieux qu'une liste coupée. */
export const ETROIT = 12.5
/** En dessous de cette hauteur utile, une seule ligne tient. */
export const BAS = 5

/** La largeur utile, en unites, ou les noms d'une liste se lisent encore a cote de leur date : de grands textes n'en laissent pas moins. */
const AISE = 13.5
/** La hauteur d'un nombre seul, en unites : il se lit toujours en entier. */
const NOMBRE = 3.8
/** Le contenu commence sous le titre ; le titre a cette hauteur a la taille normale des textes. */
const SOUS_TITRE = 2.75, TITRE = 1.6
/** Le plus grand titre : la largeur d'une lettre, en unites. */
const SIGNE = .66

const MARGE = 1.05
/** Le dessin : à cette distance du haut et du bord de la carte, de cette taille normale (seul dans sa colonne, ou au-dessus du contenu). */
const COIN = .5, SEUL = 4.3, EMPILE = 3.6
/** L'écart entre la colonne du dessin et le contenu à côté, ou sous lui. */
const ECART = .55, DESSOUS = .4

export interface Plan {
  /** Pas assez large pour deux colonnes : le contenu passe sous le dessin, sur toute la largeur. */
  empile: boolean
  /** La taille des textes de cette carte, et celle de son titre : la taille choisie, bornee a ce que la carte peut porter. */
  lettre: number
  lettreTitre: number
  /** De combien s'elargit la colonne du dessin (1 : normale). */
  colonne: number
  /** Le côté du dessin, et sa distance aux bords. */
  dessin: number
  coin: number
  /** Le milieu de sa colonne, depuis le bord gauche : le dessin et ses comptes s'y centrent. */
  centre: number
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

/** `lettre` : la taille des textes (1 : normale). Le contenu et les comptes se mesurent a cette taille.
 *  `icone` : celle du dessin. Sa colonne s'elargit avec lui, sans se resserrer : ses comptes gardent leur place.
 *  Les deux vont jusqu'a 2 (conv-3365) : une carte les borne a sa propre place. Une carte qui montrait une liste la garde, entiere.
 *  `signes` : la longueur du titre court, qui doit toujours se lire. */
export function planDe(large: number, haut: number, lettreVoulue = 1, iconeVoulue = 1, signes = 0): Plan {
  const interieur = large - 2 * MARGE
  const portee = Math.min(lettreVoulue, Math.max(1, interieur >= ETROIT ? interieur / AISE : large / 8))
  const icone = Math.min(iconeVoulue, Math.max(1, Math.min(.3 * large, .42 * haut, haut - COIN - DESSOUS - .5 - NOMBRE) / EMPILE))
  const colonne = SEUL * Math.max(1, icone), cote = COIN + colonne + ECART
  const empile = (large - cote - MARGE) / portee < ETROIT, dessin = (empile ? EMPILE : SEUL) * icone, bas = COIN + dessin
  // Le contenu commence sous le titre, et sous le dessin quand la carte est empilee.
  const titre = empile ? bas + DESSOUS : cote, lettreTitre = Math.min(lettreVoulue, Math.max(Math.min(1, lettreVoulue), Math.min(portee * 1.15, (large - titre - .6) / (signes * SIGNE))))
  const sousTitre = SOUS_TITRE + TITRE * Math.max(0, lettreTitre - 1)
  const gauche = empile ? MARGE : cote, debut = empile ? Math.max(sousTitre, bas + DESSOUS) : sousTitre
  const lettre = Math.min(portee, Math.max(1, (haut - debut - .5) / NOMBRE)), debutComptes = bas + (haut < 10 ? .3 : 1), libre = haut - debutComptes - .3
  return {
    empile, dessin, coin: COIN, centre: COIN + (empile ? dessin : colonne) / 2, gauche, haut: debut,
    titre, lettre, lettreTitre, colonne: Math.max(1, icone),
    large: (large - gauche - MARGE) / lettre, hauteur: (haut - debut - .5) / lettre,
    comptes: { haut: debutComptes, place: empile ? 0 : Math.max(0, Math.floor((libre + .4) / (3.4 * lettre))), grands: (n) => libre / n >= 4.4 * lettre },
  }
}
