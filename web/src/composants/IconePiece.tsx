// L'ICONE d'une piece et d'une rubrique dans les listes de pieces : le classeur de la vue du dossier (ClasseurArbre.tsx), la liste de
// la fenetre detachee (DocumentDetacheVue.tsx) et la fenetre de creation « + Nouveau » (plan/Modales.tsx).
//
// Elle suit le jeu choisi dans Apparence (conv-3361) : c'etait un emoji de Windows (conv-2328), que rien ne pouvait habiller. Chaque
// nature garde le sens de son emoji. Les dessins sont ceux d'IconeMenu.tsx.
//
// La NATURE vient du pont (AccesGed.CodeIcone, Metier/ArbreGed.cs), qui la lit dans le nom de la piece.

import { IconeMenu, type NomIcone } from '../accueil/IconeMenu'
import { normaliser } from '../format'

/** L'icone de chaque code de nature (AccesGed.Natures et AccesGed.NaturesDuLibelle). */
export const ICONE_NATURE: Readonly<Record<string, NomIcone>> = {
  dossier: 'chemise',
  'sous-dossier': 'chemise-plus',
  note: 'bulle-texte',
  pdf: 'feuille',
  jpg: 'photo',
  tif: 'scanner',
  kbis: 'immeuble',
  certificat: 'rouleau',
  facture: 'recu',
  identite: 'fiche-contact',
  statuts: 'livre-comptes',
  pv: 'presse-papier-coche',
  bail: 'cle',
  bodacc: 'journal',
  guichet: 'globe',
  pj: 'trombone',
  formulaire: 'carre-stylo',
  declaration: 'balance',
  liste: 'personnes',
  courrier: 'enveloppe',
  jugement: 'palais',
  ordonnance: 'marteau',
  assignation: 'avion-papier',
  conclusions: 'feuille-texte',
  rapport: 'feuille-loupe',
  creances: 'pieces',
  jonction: 'maillon',
  inscription: 'cadenas',
}

/** L'icone d'une nature ; une nature inconnue prend la feuille. */
export const iconeDeNature = (nature: string): NomIcone => ICONE_NATURE[nature] ?? 'feuille'

/** Les rubriques reconnues a un mot de leur titre (sans accent ni casse), dans cet ordre. */
const RUBRIQUES: ReadonlyArray<readonly [RegExp, NomIcone]> = [
  [/jointe/, 'trombone'],
  [/compte|bilan/, 'histogramme'],
  [/acte/, 'palais'],
  [/formalit/, 'archive'],
  [/privil|inscription/, 'cadenas'],
  [/decision|jugement/, 'balance'],
  [/jonction/, 'maillon'],
  [/instruction|expert/, 'feuille-loupe'],
  [/ordonnance/, 'marteau'],
  [/instance|procedure/, 'feuille-texte'],
  [/courrier|correspondance/, 'enveloppe'],
]

/** L'icone d'une rubrique d'apres son titre ; titre vide = les pieces hors rubrique. */
export function iconeDeRubrique(titre: string): NomIcone {
  if (titre.trim() === '') return 'chemise-ouverte'
  const t = normaliser(titre)
  return RUBRIQUES.find(([motif]) => motif.test(t))?.[1] ?? 'chemise'
}

/** L'icone d'une piece, d'une fiche ou d'un dossier, d'apres sa nature. */
export function IconePiece({ nature, classe = 'rig-piece' }: { nature: string, classe?: string }) {
  return <IconeMenu dessin={iconeDeNature(nature)} classe={classe} />
}

/** L'icone d'une rubrique. */
export function IconeRubrique({ titre }: { titre: string }) {
  return <IconeMenu dessin={iconeDeRubrique(titre)} classe="rig-piece" />
}
