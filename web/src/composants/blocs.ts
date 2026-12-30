// LES BLOCS D'UN ECRAN (allure « La coulée nette », plan-3f307c79 ; nee dans les saisies, conv-3290) : la famille d'un titre, donc sa
// teinte, et la largeur de chaque bloc dans la mosaïque. Les composants sont dans Mosaique.tsx, les styles dans wwwroot/rig-blocs.css.
import type { MarcheEcranVue } from '../plan/types'
import { normaliser, type Teinte } from './ListeModerne'

export interface Famille { nom: string; teinte: Teinte }

const DEMANDE: Famille = { nom: 'La demande', teinte: 'bleu' }
const ENTREPRISE: Famille = { nom: 'L’entreprise', teinte: 'vert' }
const PERSONNES: Famille = { nom: 'Les personnes', teinte: 'violet' }
const CONTENU: Famille = { nom: 'Ce qui est déposé', teinte: 'orange' }
const SUITES: Famille = { nom: 'Les suites', teinte: 'cyan' }

/** Le premier motif reconnu l'emporte : « Commande d'état » est une suite avant d'etre une demande. */
const REGLES: readonly (readonly [RegExp, Famille])[] = [
  [/factur|encaiss|ventilation|edition|reclamation|refus|cfe|bodacc|courrier|commande d.etat|reglement|tribunal digital/, SUITES],
  [/dirigeant|beneficiaire|commercant|agent commercial|debiteur|creancier|demandeur|defendeur|intervenant|client|identite|naissance|filiation|partie|acteur|organe|proprietaire|payeur/, PERSONNES],
  [/entreprise|etablissement|siege|activite|capital|denomination|societe|dissolution|immatriculation|fonds|ressort/, ENTREPRISE],
  [/evenement|acte|piece|exercice|comptes|annonce|decision|inscription|creance|bien|parts|warrant|mention|depot|formalite|radiation|chef|livre|montant|audience|vente|casier|note|prevention|ligne|chiffre/, CONTENU],
  [/demande|dossier|procedure|instance|affaire|document|numero|transfert/, DEMANDE],
]

/**
 * La famille de chaque titre, dans l'ordre de l'ecran, qui ne change jamais. Rien ne la declare (ni les descripteurs de Pont/EcransGeneres/,
 * ni un ecran fait main) : elle se lit dans le titre. Un titre inconnu suit la famille d'avant.
 */
export function famillesDe(titres: readonly string[]): Famille[] {
  let avant = DEMANDE
  return titres.map((t) => (avant = REGLES.find(([motif]) => motif.test(normaliser(t)))?.[1] ?? avant))
}

/** Ce qui decide de la largeur d'un bloc : combien de champs ou d'informations il porte, et s'il porte une liste, un tableau, un texte long. */
export interface TailleBloc { champs: number; liste?: boolean }

/** Assez de champs pour prendre toute la largeur. Jusqu'a huit, une demi-largeur suffit : quatre rangs de deux. */
const GRAND = 9
/**
 * Les blocs en pleine largeur. Les petits vont deux par deux ; un grand formulaire ou une liste prennent la ligne, et un petit sans voisin
 * aussi : la mosaïque ne laisse pas de trou.
 */
export function blocsLarges(tailles: readonly TailleBloc[]): boolean[] {
  const larges = tailles.map((t) => t.champs >= GRAND || t.liste === true)
  for (let i = 0; i < larges.length; i++) {
    if (larges[i]) continue
    if (larges[i + 1] === false) i++
    else larges[i] = true
  }
  return larges
}

/** La taille d'une section d'ecran genere. TOUS ses champs, masques compris : un bloc ne change pas de largeur sous les yeux de l'agent
 *  quand il coche une case. */
export const tailleDeSection = (s: MarcheEcranVue): TailleBloc => ({
  champs: s.champs.length,
  liste: s.champs.some((c) => c.type === 'ListeEditable' || c.type === 'Tableau' || (c.inscrits ?? []).length > 0),
})
