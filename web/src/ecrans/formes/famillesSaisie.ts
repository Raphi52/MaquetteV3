// LES FAMILLES DE SECTIONS D'UNE SAISIE (/draft du 29/12/2026, conv-3290, « La mosaïque ») : la liste de gauche range les sections par
// famille, et chaque famille a sa teinte, la meme dans la liste et sur le bloc. Les descripteurs (Pont/EcransGeneres/) ne portent pas de
// famille : elle se lit dans le titre de la section. L'ordre de la fiche RIG v2 ne change jamais ; un titre inconnu suit la famille d'avant.
import type { Teinte } from '../../composants/ListeModerne'
import { normaliser } from '../../composants/ListeModerne'
import type { MarcheEcranVue } from '../../plan/types'

export interface Famille { nom: string; teinte: Teinte }

const DEMANDE: Famille = { nom: 'La demande', teinte: 'bleu' }
const ENTREPRISE: Famille = { nom: 'L’entreprise', teinte: 'vert' }
const PERSONNES: Famille = { nom: 'Les personnes', teinte: 'violet' }
const CONTENU: Famille = { nom: 'Ce qui est déposé', teinte: 'orange' }
const SUITES: Famille = { nom: 'Les suites', teinte: 'cyan' }

/** Le premier motif reconnu l'emporte : « Commande d'état » est une suite avant d'etre une demande. */
const REGLES: readonly (readonly [RegExp, Famille])[] = [
  [/factur|encaiss|ventilation|edition|reclamation|refus|cfe|bodacc|courrier|commande d.etat|reglement|tribunal digital/, SUITES],
  [/dirigeant|beneficiaire|commercant|agent commercial|debiteur|creancier|demandeur|defendeur|intervenant|client|identite|naissance|filiation|acteur|organe|proprietaire|payeur/, PERSONNES],
  [/entreprise|etablissement|siege|activite|capital|denomination|societe|dissolution|immatriculation|fonds|ressort/, ENTREPRISE],
  [/evenement|acte|piece|exercice|comptes|annonce|decision|inscription|creance|bien|parts|warrant|mention|depot|formalite|radiation|chef|livre|montant|audience|vente|casier|note|prevention|ligne|chiffre/, CONTENU],
  [/demande|dossier|procedure|instance|document|numero|transfert/, DEMANDE],
]

/** La famille de chaque section, dans l'ordre de la fiche. */
export function famillesDe(sections: readonly MarcheEcranVue[]): Famille[] {
  let avant = DEMANDE
  return sections.map((s) => (avant = REGLES.find(([motif]) => motif.test(normaliser(s.titre)))?.[1] ?? avant))
}

/** Assez de champs pour prendre toute la largeur. Jusqu'a huit, une demi-largeur suffit : quatre rangs de deux. */
const GRAND = 9
/**
 * Les blocs en pleine largeur. Les petites sections vont deux par deux ; un grand formulaire, une liste a remplir, un texte long ou les
 * inscrits du dossier prennent la ligne, et une petite section sans voisine aussi : la mosaïque ne laisse pas de trou. Compte sur TOUS les
 * champs, masques compris : un bloc ne change pas de largeur sous les yeux de l'agent quand il coche une case.
 */
export function blocsLarges(sections: readonly MarcheEcranVue[]): boolean[] {
  const grand = sections.map((s) => s.champs.length >= GRAND
    || s.champs.some((c) => c.type === 'ListeEditable' || c.type === 'Tableau' || (c.inscrits ?? []).length > 0))
  const larges = [...grand]
  for (let i = 0; i < sections.length; i++) {
    if (grand[i]) continue
    if (i + 1 < sections.length && !grand[i + 1]) i++
    else larges[i] = true
  }
  return larges
}
