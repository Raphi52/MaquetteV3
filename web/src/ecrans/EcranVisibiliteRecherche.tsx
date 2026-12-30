// Ecran PROC_VISIBILITE_RECHERCHE « Qui voit quoi » : ecran NEUF de la V3 (pilote plan-d1422f81, lot 4, 10/12/2026 ; mode
// d'emploi : docs/recherche-nationale.md). RIG v2 n'a pas de recherche dans les autres greffes, donc pas d'ecran a lui.
//
// La grille des regles de la recherche « Dans tous les greffes » : une ligne par greffe QUI CHERCHE, une colonne par greffe VU.
// Chaque case a deux cases a cocher, « RCS » (entreprises, etablissements, dirigeants) et « Procédures » (dossiers judiciaires,
// parties), et le detail par type en la depliant. La diagonale -- son propre greffe -- est cochee et grisee : un greffe se voit
// toujours en entier. « Toute la ligne » et « Toute la colonne » donnent le meme reglage a toutes les cases d'un greffe. Qui a
// regle une case, et quand, est dans son infobulle.
//
// Le SERVEUR decide de tout (Pont/EcranVisibiliteRecherche.cs, route /recherche/visibilite) : qui peut modifier (comptes
// d'Amitel et administrateurs ; les autres voient la grille grisee, avec la regle), ce qu'une regle peut dire, le journal des
// gestes. Chaque clic est enregistre aussitot ; un refus du serveur s'affiche avec son motif, la grille relue telle qu'elle est.
//
// FILTRER ET TOUT COCHER (plan-d19f5870, lot 6, 17/12/2026) : « Filtrer les greffes… », au-dessus de la grille, ne garde que les
// greffes dont le nom (sans casse ni accents) contient le texte, en ligne comme en colonne -- la diagonale suit. « Toute la ligne » et
// « Toute la colonne » reglent toujours la ligne ou la colonne ENTIERE, greffes masques compris : c'est ce que leur nom promet. Leur
// choix des familles a un bouton « Tout » / « Aucun » (BarreChoixMultiples) avant « Appliquer ».

//
// UNE SAISIE COMMENCEE NE SE PERD PAS (plan-faba250a, lot 9, 22/12/2026) : les familles cochees pour toute une ligne ou une colonne, pas encore
// appliquees, reviennent apres la fermeture du programme. Une case de la grille s'ecrit au clic : il n'y a rien a en garder.

import { useCallback, useEffect, useState } from 'react'
import { useBrouillon, useRepere } from '../brouillons'
import { BarreChoixMultiples, normaliser } from '../composants/ListeModerne'
import { appeler } from '../pont'
import { Bloc } from '../composants/Mosaique'

/** Ce qu'un greffe voit d'un autre (Contrats/Socle/RechercheNationale.cs, RegleVisibilite). */
export interface RegleVisibilite {
  quiCherche: string
  vu: string
  types: string[]
  modifiePar: string
  /** UTC, montree a l'heure du poste. */
  modifieLe: string
}

/** Un groupe de types coche d'un coup : « RCS », « Procédures ». */
export interface FamilleTypes { nom: string; types: string[] }

export interface MatriceVisibilite {
  greffes: string[]
  regles: RegleVisibilite[]
  familles: FamilleTypes[]
  peutModifier: boolean
  quiPeutModifier: string
}

/** Une paire a regler (le corps du PUT). */
export interface ReglageVisibilite { quiCherche: string; vu: string; types: string[] }

/** Ce que le pont rend. Le mode est celui des ecrans faits main (Pont/LectureEcranMain.cs) : « serveur » = la grille lue dans la
 *  base commune ; « demo » = sans serveur ; « refuse » = agent non reconnu ; « erreur » = serveur ou index muet. Hors « serveur »,
 *  le message et aucune grille. */
export interface VueVisibilite {
  mode: 'serveur' | 'demo' | 'refuse' | 'erreur'
  message: string | null
  matrice: MatriceVisibilite | null
  refus: string | null
}

/** Le nom d'un type de fiche de l'index, en toutes lettres. */
export const LIBELLE_TYPE: Record<string, string> = {
  entreprise: 'Entreprises',
  etablissement: 'Établissements',
  dirigeant: 'Dirigeants',
  dossier_judiciaire: 'Dossiers judiciaires',
  partie: 'Parties',
}

/** L'infobulle d'une case : qui l'a reglee et quand, ou qu'elle ne l'a jamais ete. */
export function infobulle(regle: RegleVisibilite | undefined): string {
  if (!regle) return 'Jamais réglée : ce greffe ne voit rien de l\'autre.'
  const quand = new Date(regle.modifieLe).toLocaleString('fr-FR', { dateStyle: 'short', timeStyle: 'short' })
  return `Réglée par ${regle.modifiePar} le ${quand}`
}

/** Une case a cocher qui sait dire « en partie » (quelques types d'un groupe seulement). */
function Coche({ libelle, coche, partiel, inactif, onChange }: {
  libelle: string; coche: boolean; partiel?: boolean; inactif: boolean; onChange?: () => void
}) {
  return (
    <label className="rig-visibilite__coche">
      <input type="checkbox" checked={coche} disabled={inactif} onChange={onChange}
             ref={(el) => { if (el) el.indeterminate = !coche && !!partiel }} />
      {libelle}
    </label>
  )
}

function Case({ quiCherche, vu, regle, familles, inactif, deplie, onDeplier, onRegler }: {
  quiCherche: string; vu: string; regle: RegleVisibilite | undefined; familles: FamilleTypes[]
  inactif: boolean; deplie: boolean; onDeplier: () => void; onRegler: (types: string[]) => void
}) {
  if (quiCherche === vu)
    return (
      <td className="rig-visibilite__case rig-visibilite__case--soi" title="Son propre greffe : toujours visible en entier.">
        {familles.map((f) => <Coche key={f.nom} libelle={f.nom} coche inactif />)}
      </td>
    )
  const types = regle?.types ?? []
  const basculer = (liste: string[], tous: boolean) =>
    onRegler(tous ? types.filter((t) => !liste.includes(t)) : [...types, ...liste.filter((t) => !types.includes(t))])
  return (
    <td className="rig-visibilite__case" title={infobulle(regle)} aria-label={`${quiCherche} voit ${vu}`}>
      {familles.map((f) => {
        const vus = f.types.filter((t) => types.includes(t)).length
        return <Coche key={f.nom} libelle={f.nom} coche={vus === f.types.length} partiel={vus > 0} inactif={inactif}
                      onChange={() => basculer(f.types, vus === f.types.length)} />
      })}
      <button className="rig-visibilite__deplier" aria-expanded={deplie} onClick={onDeplier}
              title={deplie ? 'Replier le détail' : 'Le détail par type de fiche'}>{deplie ? '▾' : '▸'} Détail</button>
      {deplie && (
        <div className="rig-visibilite__detail">
          {familles.flatMap((f) => f.types).map((t) => (
            <Coche key={t} libelle={LIBELLE_TYPE[t] ?? t} coche={types.includes(t)} inactif={inactif}
                   onChange={() => basculer([t], types.includes(t))} />
          ))}
        </div>
      )}
    </td>
  )
}

/** Le reglage commun d'une ligne ou d'une colonne : les groupes coches, appliques a toutes ses cases hors diagonale. */
function ToutUnGreffe({ sens, greffe, familles, inactif, onAppliquer }: {
  sens: 'ligne' | 'colonne'; greffe: string; familles: FamilleTypes[]; inactif: boolean; onAppliquer: (types: string[]) => Promise<boolean>
}) {
  const [ouvert, setOuvert] = useRepere(`${sens} ${greffe} ouverte`, false)
  const [choisis, setChoisis] = useBrouillon<string[]>(`${sens} ${greffe}`, [])
  /** Appliquees, les familles sont oubliees ; refusees, elles restent cochees. */
  const appliquer = async () => {
    if (await onAppliquer(familles.filter((f) => choisis.includes(f.nom)).flatMap((f) => f.types))) { setChoisis([]); setOuvert(false) }
  }
  const titre = sens === 'ligne' ? 'Toute la ligne' : 'Toute la colonne'
  return (
    <span className="rig-visibilite__tout">
      <button className="rig-bouton rig-bouton--plat" disabled={inactif} aria-expanded={ouvert}
              aria-label={`${titre} ${greffe}`} onClick={() => setOuvert(!ouvert)}>{titre}…</button>
      {ouvert && (
        <span className="rig-visibilite__tout-choix" role="group" aria-label={`${titre} ${greffe}`}>
          <BarreChoixMultiples etiquette="familles" total={familles.length} actifs={choisis.length}
                               basculerTout={(cocher) => setChoisis(cocher ? familles.map((f) => f.nom) : [])} />
          {familles.map((f) => (
            <Coche key={f.nom} libelle={f.nom} coche={choisis.includes(f.nom)} inactif={false}
                   onChange={() => setChoisis(choisis.includes(f.nom) ? choisis.filter((c) => c !== f.nom) : [...choisis, f.nom])} />
          ))}
          <button className="rig-bouton rig-bouton--fort" disabled={inactif} onClick={() => void appliquer()}>
            Appliquer
          </button>
        </span>
      )}
    </span>
  )
}

export function EcranVisibiliteRecherche() {
  const [vue, setVue] = useState<VueVisibilite | null>(null)
  const [enCours, setEnCours] = useState(false)
  // Les cases depliees (« QUI>VU »).
  const [deplies, setDeplies] = useState<string[]>([])
  const [filtre, setFiltre] = useState('')

  const lire = useCallback(() => {
    let perime = false
    void appeler<VueVisibilite>('EcranVisibiliteRecherche.Lire').then((v) => { if (!perime) setVue(v) })
    return () => { perime = true }
  }, [])
  useEffect(() => lire(), [lire])

  /** Vrai : les regles sont ecrites. */
  const regler = async (reglages: ReglageVisibilite[]): Promise<boolean> => {
    if (reglages.length === 0) return true
    setEnCours(true)
    try {
      const v = await appeler<VueVisibilite>('EcranVisibiliteRecherche.Modifier', reglages)
      setVue(v)
      return v.mode === 'serveur' && !v.refus
    } finally { setEnCours(false) }
  }

  const m = vue?.matrice ?? null
  const inactif = enCours || !m?.peutModifier
  const regleDe = (q: string, v: string) => m?.regles.find((r) => r.quiCherche === q && r.vu === v)
  const cherche = normaliser(filtre.trim())
  const montres = m === null ? [] : cherche === '' ? m.greffes : m.greffes.filter((g) => normaliser(g).includes(cherche))
  const deplier = (cle: string) => setDeplies(deplies.includes(cle) ? deplies.filter((d) => d !== cle) : [...deplies, cle])

  return (
    <div className="rig-proc__corps rig-proc__corps--simple" data-saisie-tenue="">
      <section className="rig-visibilite rig-zone rig-panneau">
        <Bloc titre="Qui voit quoi" teinte="bleu" large><div className="rig-cadre-suite">
        <p className="rig-visibilite__aide">
          La recherche « Dans tous les greffes » : ce que chaque greffe <b>qui cherche</b> (en ligne) voit des autres
          greffes (en colonne). Sans réglage, un greffe ne voit que lui-même. La prévention n'est jamais visible.
        </p>
        {vue === null && <p className="rig-vide">Lecture des règles…</p>}
        {vue && vue.mode !== 'serveur' && <p className="rig-visibilite__alerte" role="alert">{vue.message}</p>}
        {m && !m.peutModifier && (
          <p className="rig-visibilite__note">Lecture seule : seul {m.quiPeutModifier} modifie ces règles.</p>
        )}
        {vue?.refus && <p className="rig-visibilite__alerte" role="alert">{vue.refus}</p>}
        {m && (
          <div className="rig-choix-multiples rig-visibilite__filtre">
            <input type="text" className="rig-choix-multiples__filtre" placeholder="Filtrer les greffes…" aria-label="Filtrer les greffes"
                   spellCheck={false} autoComplete="off" value={filtre} onChange={(e) => setFiltre(e.target.value)}
                   onKeyDown={(e) => { if (e.key === 'Escape' && filtre !== '') { e.preventDefault(); e.stopPropagation(); setFiltre('') } }} />
          </div>
        )}
        {m && montres.length === 0 && <p className="rig-vide" role="status">Aucun greffe ne correspond au filtre.</p>}
        {m && montres.length > 0 && (
          <div className="rig-visibilite__cadre">
            <table className="rig-visibilite__grille" aria-label="Qui voit quoi">
              <thead>
                <tr>
                  <th scope="col" className="rig-visibilite__coin">Qui cherche ↓ · voit →</th>
                  {montres.map((vu) => (
                    <th key={vu} scope="col">
                      <span className="rig-visibilite__greffe">{vu}</span>
                      <ToutUnGreffe sens="colonne" greffe={vu} familles={m.familles} inactif={inactif}
                                    onAppliquer={(types) => regler(m.greffes.filter((q) => q !== vu).map((q) => ({ quiCherche: q, vu, types })))} />
                    </th>
                  ))}
                </tr>
              </thead>
              <tbody>
                {montres.map((q) => (
                  <tr key={q}>
                    <th scope="row">
                      <span className="rig-visibilite__greffe">{q}</span>
                      <ToutUnGreffe sens="ligne" greffe={q} familles={m.familles} inactif={inactif}
                                    onAppliquer={(types) => regler(m.greffes.filter((v) => v !== q).map((v) => ({ quiCherche: q, vu: v, types })))} />
                    </th>
                    {montres.map((v) => (
                      <Case key={v} quiCherche={q} vu={v} regle={regleDe(q, v)} familles={m.familles} inactif={inactif}
                            deplie={deplies.includes(`${q}>${v}`)} onDeplier={() => deplier(`${q}>${v}`)}
                            onRegler={(types) => void regler([{ quiCherche: q, vu: v, types }])} />
                    ))}
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
        <div className="rig-visibilite__actions rig-zone__actions">
          <button className="rig-bouton" onClick={() => { setVue(null); lire() }} disabled={vue === null || enCours}>Relire</button>
        </div>
        </div></Bloc>
      </section>
    </div>
  )
}
