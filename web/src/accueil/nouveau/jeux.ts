// LES JEUX D'ICONES (/draft conv-3066, 22/12/2026) : dix-huit facons de dessiner les memes objets, choisies dans la popup des
// themes (Reglages.tsx, « Icônes »). Un jeu est un dossier de wwwroot/objets/, une image par carte et par bouton de la barre du
// bas, que les onglets reprennent (illustrationsBarre.tsx) ; et ses matieres (matieres.ts), qui habillent l'icone de chaque vue
// (accueil/vues.ts). L'ordre d'ici est celui de la popup, six par ligne.
//
// Le C# retient le code (AccueilEtat.Icones, geste « icones ») et ThemeRig le pose sur <html> (data-rig-icones), ou tout le lit
// (apparence.ts) ; jeux.test.ts compare les deux listes et compte les images.
// Les six derniers viennent des anciennes icones de l'accueil et de « Commandes web » : outils/icones-anciennes.mjs.
// Les autres sont dessines par ChatGPT : leurs consignes sont dans outils/planches-icones.md.

import type { Palette } from './habits'

/** La matiere d'un jeu qui prend une couleur du theme : sa teinte dans l'image, et ce que le theme en fait. */
export interface Matiere {
  /** Sa vivacite et son angle, mesures dans les images (OKLab, teinte.ts). */
  vif: number, angle: number
  vers: (palette: Palette) => string
  /** La clarte ajoutee a la partie coloree : le jour, ou sur des panneaux sombres. */
  jour?: number, nuit?: number
}

export interface Jeu {
  code: string
  nom: string
  /** « or » : son or prend le metal du theme et son corail le rouge (teinte.ts). Absente : le jeu garde ses propres couleurs. */
  teinte?: 'or' | Matiere
  /** Des corps d'encre ou de laque : sur un panneau sombre, un lisere clair les detache. */
  sombre?: true
  /** Il n'a pas encore les cinq cartes ajoutables : elles montrent son icone la plus proche (EMPRUNTS). */
  emprunte?: true
}

export const JEUX: readonly Jeu[] = [
  { code: 'vives', nom: 'Couleurs vives' },
  { code: 'porcelaine', nom: 'Porcelaine', teinte: { vif: .19, angle: 266, jour: .1, vers: (p) => p.accent } },
  { code: 'origami', nom: 'Origami', teinte: { vif: .135, angle: 48, vers: (p) => p.metal[0] } },
  { code: 'vitrail', nom: 'Vitrail' },
  { code: 'peinture', nom: 'Peinture' },
  { code: 'affiche', nom: 'Affiche' },

  { code: 'trait', nom: 'Trait', teinte: { vif: .2, angle: 266, nuit: .3, vers: (p) => p.accent } },
  { code: 'givre', nom: 'Verre givré' },
  { code: 'laque', nom: 'Laque', sombre: true },
  { code: 'feutrine', nom: 'Feutrine' },
  { code: 'bd', nom: 'Bande dessinée' },
  { code: 'or', nom: 'Objets d\'or', teinte: 'or' },

  { code: 'encre', nom: 'Encre et or', teinte: 'or', sombre: true },
  { code: 'aplat', nom: 'Aplats', teinte: 'or', sombre: true },
  { code: 'pastel', nom: 'Pastel', sombre: true },
  { code: 'relief', nom: 'Relief', teinte: 'or', sombre: true },
  { code: 'gravure', nom: 'Gravure', teinte: 'or', sombre: true },
  { code: 'riso', nom: 'Deux encres', sombre: true },
]

const parCode = new Map(JEUX.map((j) => [j.code, j]))
/** Le jeu d'un code ; un code inconnu rend les objets d'or, comme le C#. */
export const jeuDe = (code: string): Jeu => parCode.get(code) ?? parCode.get('or')!

/** L'image d'un objet dans un jeu. */
export const imageDe = (nom: string, jeu: Jeu) => `objets/${jeu.code}/${nom}.webp`
