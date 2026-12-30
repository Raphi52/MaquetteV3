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

/** Une des couleurs d'un jeu qui en a plusieurs ; `nuit` eclaircit une encre foncee sur des panneaux sombres. */
export type Encre = Omit<Matiere, 'jour'>

const metal = (p: Palette) => p.metal[0], rouge = (p: Palette) => p.relancer
/** Les teintes du menu du theme : l'alliee de son accent, sa rose ou sa brique, sa terre. */
const alliee = (p: Palette) => p.domaines[1], brique = (p: Palette) => p.domaines[2], terre = (p: Palette) => p.domaines[3]

export interface Jeu {
  code: string
  nom: string
  /** Ce que le theme repeint (teinte.ts), dans TOUS les jeux (conv-3290) : « or », son or prend le metal du theme et son corail
   *  le rouge ; une matiere, tout le dessin tourne vers une couleur ; des encres, chacune vers la sienne. */
  teinte: 'or' | Matiere | readonly Encre[]
  /** La couleur que prend un corps noir : sans teinte propre, il n'en a aucune a faire tourner. */
  noir?: (palette: Palette) => string
  /** Des corps d'encre ou de laque : sur un panneau sombre, un lisere clair les detache. */
  sombre?: true
  /** Il n'a pas encore les cinq cartes ajoutables : elles montrent son icone la plus proche (EMPRUNTS). */
  emprunte?: true
}

export const JEUX: readonly Jeu[] = [
  { code: 'vives', nom: 'Couleurs vives', teinte: [
    { vif: .17, angle: 25, vers: rouge }, { vif: .13, angle: 72, vers: metal }, { vif: .14, angle: 150, vers: terre },
    { vif: .16, angle: 252, vers: alliee }, { vif: .17, angle: 302, vers: brique },
  ] },
  { code: 'porcelaine', nom: 'Porcelaine', teinte: { vif: .19, angle: 266, jour: .1, vers: (p) => p.accent } },
  { code: 'origami', nom: 'Origami', teinte: { vif: .135, angle: 48, vers: (p) => p.metal[0] } },
  { code: 'vitrail', nom: 'Vitrail', teinte: [
    { vif: .18, angle: 25, vers: rouge }, { vif: .14, angle: 75, vers: metal }, { vif: .14, angle: 145, vers: terre },
    { vif: .17, angle: 262, vers: alliee }, { vif: .17, angle: 302, vers: brique },
  ] },
  { code: 'peinture', nom: 'Peinture', teinte: [
    { vif: .12, angle: 20, vers: brique }, { vif: .11, angle: 55, vers: metal }, { vif: .1, angle: 140, vers: terre },
    { vif: .11, angle: 292, vers: alliee },
  ] },
  { code: 'affiche', nom: 'Affiche', teinte: [
    { vif: .16, angle: 34, vers: rouge }, { vif: .15, angle: 73, vers: metal }, { vif: .075, angle: 203, nuit: .16, vers: alliee },
  ] },

  { code: 'trait', nom: 'Trait', teinte: { vif: .2, angle: 266, nuit: .3, vers: (p) => p.accent } },
  { code: 'givre', nom: 'Verre givré', teinte: [{ vif: .15, angle: 300, vers: (p) => p.accent }, { vif: .17, angle: 345, vers: brique }] },
  { code: 'laque', nom: 'Laque', teinte: [{ vif: .19, angle: 29, vers: rouge }], noir: (p) => p.corps[0], sombre: true },
  { code: 'feutrine', nom: 'Feutrine', teinte: [
    { vif: .15, angle: 15, vers: rouge }, { vif: .12, angle: 75, vers: metal }, { vif: .07, angle: 118, vers: terre },
    { vif: .06, angle: 240, vers: alliee },
  ] },
  { code: 'bd', nom: 'Bande dessinée', teinte: [
    { vif: .2, angle: 26, vers: rouge }, { vif: .16, angle: 88, vers: metal }, { vif: .15, angle: 242, vers: alliee },
  ] },
  { code: 'or', nom: 'Objets d\'or', teinte: 'or' },

  { code: 'encre', nom: 'Encre et or', teinte: 'or', sombre: true },
  { code: 'aplat', nom: 'Aplats', teinte: 'or', sombre: true },
  { code: 'pastel', nom: 'Pastel', teinte: [
    { vif: .11, angle: 20, vers: rouge }, { vif: .1, angle: 78, vers: metal }, { vif: .08, angle: 158, vers: terre },
    { vif: .08, angle: 245, vers: alliee }, { vif: .09, angle: 298, vers: brique },
  ], sombre: true },
  { code: 'relief', nom: 'Relief', teinte: 'or', sombre: true },
  { code: 'gravure', nom: 'Gravure', teinte: 'or', sombre: true },
  { code: 'riso', nom: 'Deux encres', teinte: [{ vif: .13, angle: 34, vers: metal }, { vif: .12, angle: 264, vers: alliee }], sombre: true },
]

const parCode = new Map(JEUX.map((j) => [j.code, j]))
/** Le jeu d'un code ; un code inconnu rend les objets d'or, comme le C#. */
export const jeuDe = (code: string): Jeu => parCode.get(code) ?? parCode.get('or')!

/** L'image d'un objet dans un jeu. */
export const imageDe = (nom: string, jeu: Jeu) => `objets/${jeu.code}/${nom}.webp`
