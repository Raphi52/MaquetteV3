// LES JEUX D'ICONES (/draft conv-3066, 22/12/2026) : vingt-huit facons de dessiner les memes objets, choisies dans la popup des
// themes (Reglages.tsx, « Icônes »). Un jeu est un dossier de wwwroot/objets/, une image par carte et par bouton de la barre du
// bas, que les onglets reprennent (illustrationsBarre.tsx) ; et ses matieres (matieres.ts), qui habillent l'icone de chaque vue
// (accueil/vues.ts). L'ordre d'ici est celui de la popup, sept par ligne.
//
// Le C# retient le code (AccueilEtat.Icones, geste « icones ») et ThemeRig le pose sur <html> (data-rig-icones), ou tout le lit
// (apparence.ts) ; jeux.test.ts compare les deux listes et compte les images.
// D'« Encre et or » a « Deux encres », ils viennent des anciennes icones de l'accueil et de « Commandes web » : outils/icones-anciennes.mjs.
// Les dix derniers, les sobres, sont ceux que l'utilisateur a gardes d'un tri de trente (/swipe conv-3324, 30/12/2026).
// Ceux-la et les autres sont dessines par ChatGPT : leurs consignes sont dans outils/planches-icones.md.

import type { Palette } from './habits'

/** La matiere d'un jeu qui prend une couleur du theme : sa teinte dans l'image, et ce que le theme en fait. */
export interface Matiere {
  /** Sa vivacite et son angle, mesures dans les images (OKLab, teinte.ts). */
  vif: number, angle: number
  vers: (palette: Palette) => string
  /** La clarte ajoutee a la partie coloree : le jour, ou sur des panneaux sombres. */
  jour?: number, nuit?: number
  /** Toute l'image est de cette encre : elle s'eclaircit d'un bloc. Une encre presque noire a trop peu de couleur pour s'y reconnaitre. */
  unie?: true
}

/** Une des couleurs d'un jeu qui en a plusieurs ; `nuit` eclaircit une encre foncee sur des panneaux sombres. */
export type Encre = Omit<Matiere, 'jour' | 'unie'>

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
  /** Un dessin a plat : ni ses images ni l'icone des vues ne portent d'ombre. */
  sansOmbre?: true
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

  // Une encre presque noire n'a presque pas de teinte : celle du corps du theme s'y devine le jour, et la nuit elle devient claire.
  { code: 'silhouette', nom: 'Silhouette', teinte: { vif: .015, angle: 297, nuit: .62, unie: true, vers: (p) => p.corps[0] }, sansOmbre: true },
  { code: 'duo', nom: 'Deux tons', teinte: { vif: .077, angle: 257, nuit: .36, unie: true, vers: (p) => p.accent }, sansOmbre: true },
  { code: 'demi', nom: 'Demi-plein', teinte: { vif: .053, angle: 177, nuit: .42, unie: true, vers: alliee }, sansOmbre: true },
  { code: 'geometrie', nom: 'Géométrie pure', teinte: [{ vif: .13, angle: 73, vers: metal }], noir: (p) => p.corps[0], sombre: true, sansOmbre: true },
  { code: 'reserve', nom: 'Réserve', teinte: { vif: .05, angle: 263, nuit: .16, vers: (p) => p.accent }, sansOmbre: true },
  { code: 'pastille', nom: 'Pastille douce', teinte: { vif: .113, angle: 291, vers: (p) => p.accent }, sansOmbre: true },
  { code: 'papier', nom: 'Papier découpé', teinte: { vif: .052, angle: 150, vers: terre }, sansOmbre: true },
  { code: 'gras', nom: 'Trait épais', teinte: { vif: .13, angle: 39, nuit: .12, unie: true, vers: metal }, sansOmbre: true },
  { code: 'pinceau', nom: 'Pinceau', teinte: { vif: .015, angle: 297, nuit: .7, unie: true, vers: (p) => p.corps[0] }, sansOmbre: true },
  { code: 'isometrique', nom: 'Isométrique', teinte: { vif: .07, angle: 258, vers: (p) => p.accent }, sansOmbre: true },
]

const parCode = new Map(JEUX.map((j) => [j.code, j]))
/** Le jeu d'un code ; un code inconnu rend les objets d'or, comme le C#. */
export const jeuDe = (code: string): Jeu => parCode.get(code) ?? parCode.get('or')!

/** L'image d'un objet dans un jeu. */
export const imageDe = (nom: string, jeu: Jeu) => `objets/${jeu.code}/${nom}.webp`
