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

/** Des lignes, en clair : leurs cellules, sans l'« id ». */
export const direLignes = (lignes: readonly LigneEditable[]): string =>
  lignes.map((l) => Object.entries(l).filter(([c, v]) => c !== 'id' && v !== '').map(([, v]) => v).join(' · ')).join(' ; ')

/** Ce que l'agent avait sous les yeux en changeant une liste (entreTemps.tsx) : les cellules changees et les lignes retirees, par id. */
type VuListe = Record<string, LigneEditable>
const lireObjet = <T,>(texte: string | undefined): T | null => {
  if (!texte) return null
  const lu: unknown = JSON.parse(texte)
  return Array.isArray(lu) ? null : lu as T
}

/** Ce que la liste lue dit de ce que l'agent y a change. */
function visees(lue: string, { changees, retirees }: Modifs): VuListe {
  return Object.fromEntries(lireLignes(lue).filter((l) => l.id && (l.id in changees || retirees.includes(l.id))).map((l) =>
    [l.id!, retirees.includes(l.id!) ? l : Object.fromEntries(Object.keys(changees[l.id!]!).map((c) => [c, l[c] ?? '']))]))
}

/** Le « vu » d'une liste gardee (versModifs) : une cellule deja changee garde le sien. Une liste gardee entiere : la liste lue. */
export function vuDeListe(lue: string, gardee: string, avant: string | undefined): string {
  const modifs = lireObjet<Modifs>(gardee)
  if (!modifs) return avant && !lireObjet(avant) ? avant : lue
  const vu = lireObjet<VuListe>(avant) ?? {}
  return JSON.stringify(Object.fromEntries(Object.entries(visees(lue, modifs)).map(([id, l]) =>
    [id, Object.fromEntries(Object.entries(l).map(([c, v]) => [c, vu[id]?.[c] ?? v]))])))
}

/** Les cellules qu'un collegue a changees aussi, ou la ligne retiree qu'il a corrigee : ce que la base en dit, la liste gardee sans elles
 *  (« Prendre celle de la base »), et le « vu » qui donne raison a l'agent. null : rien de croise. */
export function listeCroisee(lue: string, gardee: string, vue: string): { base: string; sans: string; vu: string } | null {
  const modifs = lireObjet<Modifs>(gardee), vu = lireObjet<VuListe>(vue)
  if (!modifs || !vu) return null
  const maintenant = visees(lue, modifs)
  const croisee = (id: string, c: string) => vu[id]?.[c] !== undefined && maintenant[id]?.[c] !== undefined
    && maintenant[id]![c] !== vu[id]![c] && maintenant[id]![c] !== modifs.changees[id]?.[c]
  const ids = Object.keys(maintenant).filter((id) => Object.keys(maintenant[id]!).some((c) => croisee(id, c)))
  if (ids.length === 0) return null
  const changees = Object.fromEntries(Object.entries(modifs.changees)
    .map(([id, l]) => [id, Object.fromEntries(Object.entries(l).filter(([c]) => !croisee(id, c)))] as const).filter(([, l]) => Object.keys(l).length > 0))
  const sans: Modifs = { changees, retirees: modifs.retirees.filter((id) => !ids.includes(id)), neuves: modifs.neuves }
  const reste = Object.keys(sans.changees).length + sans.retirees.length + sans.neuves.length > 0
  return { base: direLignes(lireLignes(lue).filter((l) => ids.includes(l.id ?? ''))), sans: reste ? JSON.stringify(sans) : '', vu: JSON.stringify(maintenant) }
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
                <button type="button" className="rig-bouton rig-bouton--plat" disabled={lecture} onClick={() => modifier(lignes.filter((_, j) => j !== i))}>Retirer</button>
              </td>
            </tr>
          ))}
        </tbody>
      </table>
      <button type="button" className="rig-bouton" disabled={lecture} onClick={() => modifier([...lignes, {}])}>Ajouter une ligne</button>
    </div>
  )
}
