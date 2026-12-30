// LA LISTE EDITABLE D'UNE FICHE (TypeChamp.ListeEditable, lot 21 du plan-0b5d53ce, 07/12/2026 ; les contacts d'un client) : une ligne par
// objet, une cellule par colonne (son titre), « Ajouter une ligne » et « Retirer » par ligne. La valeur du champ est un tableau JSON
// d'objets : une clé par titre de colonne, « id » pour une ligne deja enregistree. C'est la forme que lit EcritureClients.cs
// (LireContactsSaisisAsync) : une ligne retiree disparait de la valeur, une ligne neuve n'a pas d'« id ».
//
// CE QUI S'EN GARDE A LA FERMETURE DU PROGRAMME (plan-faba250a, lot 3) : pas cette valeur, qui recopie toute la liste lue et effacerait au retour le
// contact qu'un collegue a ajoute entre-temps, mais ce que l'agent y a CHANGE (versModifs), repose sur la liste relue (poserModifs).

// EN FICHES (lot 16 du plan-30d57fd7, 25/12/2026) : la liste d'une formalite du registre (20 colonnes pour un dirigeant) sortait du panneau et demandait des codes ; une ligne y est une fiche,
// ses codes ont leur libelle, et celles qui designent une personne inscrite viennent des inscrits du dossier (InscritsDuDossier.tsx). Les autres listes restent le tableau.

import { useContext, useState, type ReactNode } from 'react'
import { ChampCommune, codePostalDuChamp } from '../../composants/SaisieAdresse'
import type { ChampEcranVue, ChoixEcranVue } from '../../plan/types'
import { ChampCode } from './ChampCode'
import { ChampCodes } from './ChampCodes'
import { ChoixDuDossier, designation } from './choixDuDossier'
import { ecrireLignes, lireLignes, type LigneEditable } from './lignes'

export { ecrireLignes, lireLignes, type LigneEditable }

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

/** Une liste dont les lignes s'affichent en fiches : elle choisit des inscrits, ou ses colonnes ont leurs listes de codes (descripteur). */
const enFiches = (champ: ChampEcranVue) => (champ.inscrits?.length ?? 0) > 0 || !!champ.ajouter || Object.keys(champ.listesColonnes ?? {}).length > 0

export function ListeEditable({ champ, valeur, changer, lecture }: {
  champ: ChampEcranVue; valeur: string; changer: (valeur: string) => void; lecture: boolean
}) {
  const choix = useContext(ChoixDuDossier)
  const lignes = lireLignes(valeur)
  const colonnes = champ.colonnes ?? []
  const modifier = (suite: LigneEditable[]) => changer(ecrireLignes(suite))
  const fiches = enFiches(champ)
  // Les lignes qui designent un inscrit viennent de la liste des inscrits, en tete de l'etape ; sans dossier connu (par lot, sans serveur), elles se tapent.
  const ajoutable = !fiches || !!champ.ajouter || (champ.inscrits?.length ?? 0) === 0 || !choix?.dossier
  const cellule = (i: number, valeurs: LigneEditable) => modifier(lignes.map((l, j) => (j === i ? { ...l, ...valeurs } : l)))
  const retirer = (i: number) => <button type="button" className="rig-bouton rig-bouton--plat" disabled={lecture} onClick={() => modifier(lignes.filter((_, j) => j !== i))}>Retirer</button>
  return (
    <div className="rig-liste-editable">
      {fiches ? lignes.map((ligne, i) => <Fiche key={i} champ={champ} choix={choix} ligne={ligne} rang={i + 1} seule={lignes.length === 1} lecture={lecture} changer={(v) => cellule(i, v)} retirer={retirer(i)} />) : (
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
                    <input type="text" aria-label={`${c} ${i + 1}`} value={ligne[c] ?? ''} disabled={lecture} onChange={(e) => cellule(i, { [c]: e.target.value })} />
                  </td>
                ))}
                <td>{retirer(i)}</td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
      {ajoutable && <button type="button" className="rig-bouton" disabled={lecture} onClick={() => modifier([...lignes, { ...(champ.ligneNeuve ?? {}) }])}>{champ.ajouter ?? 'Ajouter une ligne'}</button>}
    </div>
  )
}

/** « Correction interne (oui) » : le titre sans la reponse attendue, que la case ou la liste dit. */
const titreDe = (colonne: string) => colonne.replace(/ \((oui|oui ou non)\)$/, '')

/** UNE LIGNE EN FICHE : qui elle designe (l'inscrit choisi, en clair) ou son rang, les champs qu'elle demande, les autres replies sous « Plus de champs ». Une date a son calendrier,
 *  un code son libelle, un oui sa case, une commune la liste de son code postal. La valeur est la meme que celle du tableau : une cellule par titre de colonne. */
function Fiche({ champ, choix, ligne, rang, seule, lecture, changer, retirer }: {
  champ: ChampEcranVue; choix: ChoixEcranVue | null; ligne: LigneEditable; rang: number; seule: boolean; lecture: boolean
  changer: (valeurs: LigneEditable) => void; retirer: ReactNode
}) {
  const [toutes, poserToutes] = useState(false)
  const connue = designation(champ, ligne, choix)
  // Ce qui designe l'inscrit est deja dit en tete de la fiche : ni a relire, ni a retaper.
  const dites = new Set(connue?.gestes.flatMap((g) => Object.entries(g.remplit).filter(([, v]) => !v.startsWith('~')).map(([c]) => c)) ?? [])
  const demandees = connue && connue.gestes.every((g) => g.demande) ? new Set(connue.gestes.flatMap((g) => g.demande!)) : null
  const colonnes = (champ.colonnes ?? []).filter((c) => !dites.has(c))
  // Un champ rempli reste montre, meme rare.
  const montree = (c: string) => toutes || (ligne[c] ?? '') !== '' || (demandees ? demandees.has(c) : !(champ.colonnesEnPlus ?? []).includes(c))
  const repliees = colonnes.filter((c) => !montree(c))
  const titre = connue ? `${connue.inscrit.qualite} · ${connue.inscrit.nom}` : seule ? '' : `${rang}`
  return (
    <div className="rig-fiche-ligne" role="group" aria-label={`${champ.libelle} : ${connue ? titre : `ligne ${rang}`}`}>
      <div className="rig-fiche-ligne__tete">
        <span>{titre !== '' && <b>{titre}</b>}{connue && connue.gestes.some((g) => g.cumule) && ` — ${connue.gestes.map((g) => g.libelle).join(', ')}`}</span>
        {retirer}
      </div>
      <div className="rig-champs rig-eg-champs">
        {colonnes.filter(montree).map((c) => <Cellule key={c} champ={champ} choix={choix} colonne={c} ligne={ligne} rang={rang} lecture={lecture} changer={changer} />)}
      </div>
      {(repliees.length > 0 || toutes) && !lecture && (
        <button type="button" className="rig-inscrits__aller" aria-expanded={toutes} onClick={() => poserToutes(!toutes)}>{toutes ? 'Moins de champs' : `Plus de champs : ${repliees.length > 3 ? repliees.length : repliees.map(titreDe).join(', ')}`}</button>
      )}
    </div>
  )
}

export function Cellule({ champ, choix, colonne, ligne, rang, lecture, changer }: {
  champ: ChampEcranVue; choix: ChoixEcranVue | null; colonne: string; ligne: LigneEditable; rang: number; lecture: boolean; changer: (valeurs: LigneEditable) => void
}) {
  const valeur = ligne[colonne] ?? ''
  const commun = { 'aria-label': `${colonne} ${rang}`, className: 'rig-saisie-champ__saisie', disabled: lecture }
  const cp = codePostalDuChamp(champ.colonnes ?? [], colonne)
  if (cp) {
    const pays = ligne[(champ.colonnes ?? []).find((c) => c === colonne.replace(/commune$/i, (m) => (m === 'Commune' ? 'Pays' : 'pays'))) ?? '']
    return <ChampCommune libelle={colonne} codePostal={ligne[cp] ?? ''} pays={pays} valeur={valeur} lecture={lecture} changer={(v) => changer({ [colonne]: v })}
                         choisir={(commune, codePostal) => changer({ [colonne]: commune, [cp]: codePostal })} />
  }
  if (colonne.endsWith('(oui)') || champ.colonnesCases?.includes(colonne))
    return (
      <label className="rig-eg-case">
        <input type="checkbox" aria-label={commun['aria-label']} disabled={lecture} checked={valeur.toLowerCase() === 'oui'} onChange={(e) => changer({ [colonne]: e.target.checked ? 'oui' : '' })} />
        <span>{titreDe(colonne)}</span>
      </label>
    )
  const codes = choix?.listes[champ.listesColonnes?.[colonne] ?? ''] ?? []
  // Une date tapee « 31/12/2025 » se montre dans le calendrier comme une autre.
  const jour = /^(\d{2})\/(\d{2})\/(\d{4})$/.exec(valeur)
  return (
    <label className={`rig-saisie-champ${/^(Activité|Texte de la mention|Texte)$/.test(colonne) ? ' rig-saisie-champ--pleine' : ''}`}>
      <span className="rig-saisie-champ__libelle">{titreDe(colonne)}</span>
      {colonne.endsWith('(oui ou non)') ? (
        <select {...commun} value={valeur.toLowerCase()} onChange={(e) => changer({ [colonne]: e.target.value })}>
          <option value="">—</option><option value="oui">Oui</option><option value="non">Non</option>
        </select>
      ) : codes.length > 0 && champ.colonnesPlusieurs?.includes(colonne) ? <ChampCodes {...commun} codes={codes} valeur={valeur} changer={(v) => changer({ [colonne]: v })} />
        : codes.length > 0 ? <ChampCode {...commun} codes={codes} valeur={valeur} {...(/pays|nationalité/i.test(colonne) ? { placeholder: 'France' } : {})} changer={(v) => changer({ [colonne]: v })} />
        : /^(Date|Associé depuis)\b/.test(colonne) ? <input {...commun} type="date" value={jour ? `${jour[3]}-${jour[2]}-${jour[1]}` : valeur} onChange={(e) => changer({ [colonne]: e.target.value })} />
          : /^(Activité|Texte de la mention|Texte)$/.test(colonne) ? <textarea {...commun} rows={Math.min(8, Math.max(2, valeur.split('\n').length))} value={valeur} onChange={(e) => changer({ [colonne]: e.target.value })} />
            : <input {...commun} type="text" value={valeur} onChange={(e) => changer({ [colonne]: e.target.value })} />}
    </label>
  )
}
