// Les CELLULES DE DONNEES d'une rangee de liste a cases (plan-d19f5870 « Filtrer et tout selectionner », lot 2).
//
// Pourquoi : la 1re colonne d'une liste qui se coche est la case de selection (CelluleCase, rig-lm-cellule-case ; ou celle de
// TableLignes, rig-eg-case-cellule). Un test qui lit ses donnees ne decale pas un index a l'aveugle (td[1] au lieu de td[0]) :
// il exige la case en tete -- une case disparue fait CASSER le test -- puis lit les cellules qui suivent (decision du chef,
// msg-0c6364fb).

const CASE = '.rig-lm-cellule-case, .rig-eg-case-cellule'

/** Les cellules de donnees d'une rangee : sa 1re cellule doit etre la case de selection, sinon une erreur. */
export function cellulesDonnees(rangee: Element | null | undefined): HTMLTableCellElement[] {
  const [premiere, ...donnees] = [...(rangee?.children ?? [])] as HTMLTableCellElement[]
  if (!premiere?.matches(CASE)) {
    throw new Error(`La 1re cellule n’est pas la case de sélection : ${premiere?.outerHTML.slice(0, 120) ?? 'aucune rangée'}`)
  }
  return donnees
}

/** La 1re cellule de donnees de la 1re rangee du corps de la table. */
export const premiereDonnee = (racine: ParentNode): HTMLTableCellElement | undefined =>
  cellulesDonnees(racine.querySelector('tbody tr'))[0]
