// LES JEUX D'ICONES DE L'ACCUEIL (/draft conv-3066, 22/12/2026) : dix-huit facons de dessiner les memes objets, choisies dans
// la popup des themes (Reglages.tsx, « Icônes »). Un jeu est un dossier de wwwroot/objets/, une image par carte et par bouton
// de la barre du bas ; l'ordre d'ici est celui de la popup, six par ligne.
//
// Le C# retient le code (AccueilEtat.Icones, geste « icones ») ; jeux.test.ts compare les deux listes et compte les images.
// Les six derniers viennent des anciennes icones de l'accueil et de « Commandes web » : outils/icones-anciennes.mjs.
// Les autres sont dessines par ChatGPT : leurs consignes sont dans outils/planches-icones.md.

import { createContext } from 'react'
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
  { code: 'vives', nom: 'Couleurs vives', emprunte: true },
  { code: 'porcelaine', nom: 'Porcelaine', teinte: { vif: .19, angle: 266, jour: .1, vers: (p) => p.accent }, emprunte: true },
  { code: 'origami', nom: 'Origami', teinte: { vif: .135, angle: 48, vers: (p) => p.metal[0] }, emprunte: true },
  { code: 'vitrail', nom: 'Vitrail', emprunte: true },
  { code: 'peinture', nom: 'Peinture', emprunte: true },
  { code: 'affiche', nom: 'Affiche', emprunte: true },

  { code: 'trait', nom: 'Trait', teinte: { vif: .2, angle: 266, nuit: .3, vers: (p) => p.accent }, emprunte: true },
  { code: 'givre', nom: 'Verre givré', emprunte: true },
  { code: 'laque', nom: 'Laque', sombre: true, emprunte: true },
  { code: 'feutrine', nom: 'Feutrine', emprunte: true },
  { code: 'bd', nom: 'Bande dessinée', emprunte: true },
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

/** Les cinq cartes que l'agent peut ajouter, et l'icone la plus proche d'un jeu qui ne les a pas encore. */
export const EMPRUNTS: Readonly<Record<string, string>> = {
  favoris: 'affaires',
  performance: 'dca',
  collegues: 'dossiers-rcs',
  equipe: 'dbe',
  note: 'feuille',
}

/** L'image d'un objet dans un jeu. */
export const imageDe = (nom: string, jeu: Jeu) => `objets/${jeu.code}/${jeu.emprunte ? EMPRUNTS[nom] ?? nom : nom}.webp`

/** Le jeu que l'accueil porte, et si ses panneaux sont sombres. NouvelAccueil.tsx le pose, chaque Objet le lit. */
export const IconesAccueil = createContext<{ jeu: string, nuit: boolean }>({ jeu: 'or', nuit: false })
