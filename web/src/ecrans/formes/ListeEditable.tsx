// LA LISTE EDITABLE D'UNE FICHE (TypeChamp.ListeEditable, lot 21 du plan-0b5d53ce, 07/12/2026 ; les contacts d'un client) : une ligne par
// objet, une cellule par colonne (son titre), « Ajouter une ligne » et « Retirer » par ligne. La valeur du champ est un tableau JSON
// d'objets : une clé par titre de colonne, « id » pour une ligne deja enregistree. C'est la forme que lit EcritureClients.cs
// (LireContactsSaisisAsync) : une ligne retiree disparait de la valeur, une ligne neuve n'a pas d'« id ».

import type { ChampEcranVue } from '../../plan/types'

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

export function ListeEditable({ champ, valeur, changer, lecture }: {
  champ: ChampEcranVue; valeur: string; changer: (valeur: string) => void; lecture: boolean
}) {
  const lignes = lireLignes(valeur)
  const colonnes = champ.colonnes ?? []
  const modifier = (suite: LigneEditable[]) => changer(ecrireLignes(suite))
  return (
    <div className="rig-liste-editable">
      <table className="rig-table rig-liste-editable__table" aria-label={champ.libelle}>
        <thead>
          <tr>
            {colonnes.map((c) => <th key={c} scope="col">{c}</th>)}
            <th scope="col"><span className="rig-liste-editable__action">Ligne</span></th>
          </tr>
        </thead>
        <tbody>
          {lignes.map((ligne, i) => (
            <tr key={ligne.id ?? `neuve-${i}`}>
              {colonnes.map((c) => (
                <td key={c}>
                  <input type="text" aria-label={`${c} ${i + 1}`} value={ligne[c] ?? ''} disabled={lecture}
                         onChange={(e) => modifier(lignes.map((l, j) => (j === i ? { ...l, [c]: e.target.value } : l)))} />
                </td>
              ))}
              <td>
                <button type="button" disabled={lecture} onClick={() => modifier(lignes.filter((_, j) => j !== i))}>Retirer</button>
              </td>
            </tr>
          ))}
        </tbody>
      </table>
      <button type="button" disabled={lecture} onClick={() => modifier([...lignes, {}])}>Ajouter une ligne</button>
    </div>
  )
}
