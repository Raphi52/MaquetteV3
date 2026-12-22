// LA LISTE EDITABLE D'UNE FICHE (TypeChamp.ListeEditable, lot 21 du plan-0b5d53ce, 07/12/2026 ; les contacts d'un client) : une ligne par
// objet, une cellule par colonne (son titre), « Ajouter une ligne » et « Retirer » par ligne. La valeur du champ est un tableau JSON
// d'objets : une clé par titre de colonne, « id » pour une ligne deja enregistree. C'est la forme que lit EcritureClients.cs
// (LireContactsSaisisAsync) : une ligne retiree disparait de la valeur, une ligne neuve n'a pas d'« id ».
//
// CE QUI S'EN GARDE A LA FERMETURE DU PROGRAMME (plan-faba250a, lot 3) : pas cette valeur, qui recopie toute la liste lue et effacerait au retour le
// contact qu'un collegue a ajoute entre-temps, mais ce que l'agent y a CHANGE (versModifs), repose sur la liste relue (poserModifs).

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

/** Ce que l'agent a change dans une liste lue : des cellules, par id de ligne ; les lignes retirees ; les siennes, sans id. */
interface Modifs { changees: Record<string, LigneEditable>; retirees: string[]; neuves: LigneEditable[] }

/** Ce qui change entre la liste lue et la valeur saisie ; '' : rien. Une liste lue dont une ligne n'a pas d'« id » ne se compare pas ligne a
 *  ligne : la valeur saisie est rendue entiere. */
export function versModifs(lue: string, saisie: string): string {
  const avant = lireLignes(lue), apres = lireLignes(saisie)
  if (JSON.stringify(avant) === JSON.stringify(apres)) return ''
  if (avant.some((l) => !l.id)) return saisie
  const parId = new Map(avant.map((l) => [l.id!, l]))
  const gardees = new Set(apres.map((l) => l.id))
  const changees = apres.flatMap((l) => {
    const cellules = l.id === undefined ? [] : Object.entries(l).filter(([c, v]) => v !== (parId.get(l.id!)?.[c] ?? ''))
    return cellules.length > 0 ? [[l.id!, Object.fromEntries(cellules)] as const] : []
  })
  const modifs: Modifs = { changees: Object.fromEntries(changees), retirees: [...parId.keys()].filter((id) => !gardees.has(id)), neuves: apres.filter((l) => !l.id) }
  return JSON.stringify(modifs)
}

/** La valeur du champ : la liste lue et ce que l'agent y a change. `disparues` : combien de lignes changees ne sont plus dans la liste. */
export function poserModifs(lue: string, gardee: string): { valeur: string; disparues: number } {
  if (gardee === '') return { valeur: lue, disparues: 0 }
  const modifs = JSON.parse(gardee) as Modifs | LigneEditable[]
  if (Array.isArray(modifs)) return { valeur: gardee, disparues: 0 }
  const lignes = lireLignes(lue)
  const presentes = new Set(lignes.map((l) => String(l.id)))
  return {
    valeur: ecrireLignes([...lignes.filter((l) => !modifs.retirees.includes(l.id ?? '')).map((l) => ({ ...l, ...modifs.changees[l.id ?? ''] })), ...modifs.neuves]),
    disparues: Object.keys(modifs.changees).filter((id) => !presentes.has(id)).length,
  }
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
