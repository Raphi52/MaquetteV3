// LA VALEUR D'UNE LISTE EDITABLE : un tableau JSON d'objets, une cle par titre de colonne (ListeEditable.tsx l'affiche, choixDuDossier.ts y ecrit).

/** Une ligne : une cellule par titre de colonne (et « id » pour une ligne enregistree). */
export type LigneEditable = Record<string, string>

/** La valeur du champ, lue : un tableau JSON d'objets ; vide ou illisible = aucune ligne. */
export function lireLignes(valeur: string): LigneEditable[] {
  try {
    const lues: unknown = JSON.parse(valeur === '' ? '[]' : valeur)
    if (!Array.isArray(lues)) return []
    return lues.filter((l): l is LigneEditable => typeof l === 'object' && l !== null)
  } catch {
    return []
  }
}

/** La valeur du champ, ecrite : le tableau JSON des lignes, dans l'ordre affiche. */
export function ecrireLignes(lignes: LigneEditable[]): string {
  return JSON.stringify(lignes)
}
