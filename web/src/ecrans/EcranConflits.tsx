// Ecran « Fiches en conflit » : « a maquetter » dans le carnet (REC-004 T03). Sans origine RIG v2 : l'ancien logiciel
// n'a pas de recopie, donc pas d'ecarts a montrer.
//
// Une fiche partagee (client, dossier, inscription, adresse...) modifiee dans l'ancien RIG ET dans la V3 entre deux
// passages de la recopie : la V3 a gagne dans les deux bases (REC-004 CA01, fiche entiere, CA04). Pour chaque fiche,
// les champs que l'ancien RIG avait changes : sa valeur, perdue, et celle que la V3 a gardee, avec les deux dates et
// les deux auteurs. L'agent designe ressaisit dans la V3 ce qui doit l'etre, puis marque l'ecart « traité » : il sort
// de l'alerte de l'accueil et reste consultable avec son nom et la date (CA03). Un ecart qui attend depuis 5 jours
// ouvres passe en rouge. Le clic sur la fiche l'ouvre (son affaire, ou l'ecran de sa fiche) (CA02).
// Les regles (qui gagne, quand c'est un conflit, qui peut traiter) sont tenues par le serveur (Serveur/Recopie,
// prouvees par tests/RecopieDeuxSensCheck) : l'ecran montre ce qu'il rend. Tout passe par Pont/EcranConflits.cs.
// fix-ok: fichier NEUF du lot 9 ; la premiere ecriture mettait la fiche en lien par une classe « rig-lien » absente de la
// charte (grep de wwwroot/*.css : 0 occurrence) -> bouton « Ouvrir la fiche » (rig-bouton) dans le detail.
// fix-ok: refus du chef (21/11) sur la capture : la liste montrait CLIENT et CLIEN_EMAIL (noms de colonnes) ; l'ecran lit
// desormais les libelles que le serveur donne (titre du champ sur la fiche de la V2 : « Client », « E-mail »).
//
// LISTE MODERNE « Tout reuni » (24/11/2026, plan des listes modernes, lot 6) : la liste des ecarts prend les briques
// de composants/ListeModerne.tsx -- tete (synthese, « Aller a une fiche… » Ctrl K qui filtre la liste affichee), vues
// = le critere « Ecarts » existant (A traiter, Deja traites), nom de la fiche en gras, type en pastille, etat en point
// colore, pied. Cinq colonnes : pas de ligne depliee, le detail de l'ecart reste sous la liste. La table des champs du
// detail n'est pas une liste de resultats : elle garde le restyle commun des tableaux.
// fix-ok: application du socle des listes en plusieurs editions (lot 6), pas un correctif a l'aveugle.

import { useEffect, useState } from 'react'
import { appeler } from '../pont'
import {
  BarreSelection, CelluleCase, CelluleIdentite, EnteteCase, EnteteListe, ListeModerne, Pastille, PiedListe, PointEtat, VuesListe,
  actionsExportCopie, normaliser, useSelectionListe, type Teinte,
} from '../composants/ListeModerne'
import { Intitule } from '../composants/Vignette'
import { MosaiqueDe } from './guichet/MosaiqueDe'

/** Un instant du serveur en « 21/11/2026 14:05 » ; la valeur brute si elle ne se lit pas. */
function quand(instant: string): string {
  const d = new Date(instant)
  if (Number.isNaN(d.getTime())) return instant
  const deux = (n: number) => String(n).padStart(2, '0')
  return `${deux(d.getDate())}/${deux(d.getMonth() + 1)}/${d.getFullYear()} ${deux(d.getHours())}:${deux(d.getMinutes())}`
}

export interface ChampEcart {
  /** La colonne de la V2 : seulement en infobulle. */
  champ: string
  /** Ce que l'agent lit : le titre du champ sur la fiche de la V2 (« E-mail »). */
  libelle: string
  valeurV2: string | null
  valeurV3: string | null
}

export interface EcartRecopie {
  id: number
  tableV2: string
  /** La sorte de fiche pour l'agent (« Client », « Dossier RCS »). */
  libelleTable: string
  idV2: string
  idV3: string
  fiche: string
  cible: string | null
  detecteLe: string
  dateV2: string
  auteurV2: string | null
  dateV3: string
  auteurV3: string
  champs: ChampEcart[]
  traiteLe: string | null
  traitePar: string | null
  enRouge: boolean
}

export interface AlerteEcarts {
  nonTraites: number
  enRouge: number
  plusAncien: string | null
}

export interface TableEcarts {
  code: string
  libelle: string
}

export interface VueEcranConflits {
  mode: 'serveur' | 'demo' | 'sans-greffe' | 'refuse' | 'erreur'
  message: string | null
  echec: boolean
  greffe: string | null
  peutTraiter: boolean
  traites: boolean
  table: string | null
  ecarts: EcartRecopie[]
  tables: TableEcarts[]
  alerte: AlerteEcarts | null
}

export interface ProprietesEcranConflits {
  /** Ouvre l'affaire d'un numero de dossier (cible « dossier:… »). */
  ouvrirDossier: (numero: string) => void
  /** Ouvre un ecran par son code (cible « ecran:… »). */
  ouvrir: (code: string) => void
}

const Message = { margin: 0, padding: 'var(--rig-esp-2) var(--rig-esp-3)' } as const
const Coupe = { overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' } as const

/** Une valeur pour l'agent : vide se lit « (vide) », une date ISO jj/mm/aaaa, une case a cocher « Oui » ou « Non ». */
export function lisible(valeur: string | null): string {
  if (valeur === null || valeur.trim() === '') return '(vide)'
  if (valeur === 'true') return 'Oui'
  if (valeur === 'false') return 'Non'
  if (/^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}/.test(valeur)) {
    const d = quand(valeur)
    return d.endsWith(' 00:00') ? d.slice(0, -6) : d
  }
  return valeur
}

/** La teinte de la pastille d'un type de fiche : son rang dans la liste des types que rend le pont. */
const TeintesTypes: Teinte[] = ['bleu', 'orange', 'violet', 'vert', 'ardoise', 'rouge']

/** « client 3001 — DUPONT » : le nom (apres « — ») et la sorte de fiche (avant). */
export function nomDeFiche(fiche: string): { nom: string; objet: string } {
  const tiret = fiche.indexOf(' — ')
  return tiret < 0 ? { nom: fiche, objet: '' } : { nom: fiche.slice(tiret + 3), objet: fiche.slice(0, tiret) }
}

/** Ou mene la fiche d'un ecart : « dossier:… » ouvre l'affaire, « ecran:… » un ecran ; null, rien. */
export function destination(cible: string | null): { genre: 'dossier' | 'ecran'; valeur: string } | null {
  if (!cible) return null
  const i = cible.indexOf(':')
  if (i <= 0 || i === cible.length - 1) return null
  const genre = cible.slice(0, i)
  return genre === 'dossier' || genre === 'ecran' ? { genre, valeur: cible.slice(i + 1) } : null
}

export function EcranConflits({ ouvrirDossier, ouvrir }: ProprietesEcranConflits) {
  const [vue, setVue] = useState<VueEcranConflits | null>(null)
  const [choisi, setChoisi] = useState<number | null>(null)
  const [occupe, setOccupe] = useState(false)
  // « Aller a une fiche… » (Ctrl K) : filtre la liste AFFICHEE, sans relire le pont.
  const [rapide, setRapide] = useState('')

  useEffect(() => {
    let vivant = true
    void appeler<VueEcranConflits>('EcranConflits.Ouvrir', false, null).then((v) => { if (vivant) setVue(v) })
    return () => { vivant = false }
  }, [])

  const cherche = normaliser(rapide.trim())
  const ecarts = vue?.ecarts ?? []
  const affiches = cherche === '' ? ecarts
    : ecarts.filter((e) => normaliser(`${e.fiche} ${e.libelleTable}`).includes(cherche))
  // Les ecarts coches, toujours parmi les lignes affichees : un ecart sorti par le filtre quitte la selection.
  const selectionListe = useSelectionListe(affiches.map((e) => String(e.id)))

  if (!vue) return <div className="rig-proc__corps rig-proc__corps--simple"><p className="rig-vide rig-panneau">Chargement des fiches en conflit…</p></div>

  if (vue.mode === 'refuse' || vue.mode === 'erreur' || vue.mode === 'sans-greffe') {
    const etat = vue.mode === 'refuse' ? 'Accès refusé' : vue.mode === 'sans-greffe' ? 'Aucun greffe ouvert' : 'Serveur injoignable'
    return (
      <div className="rig-proc__corps rig-proc__corps--simple">
        <section className="rig-resultats-proc rig-panneau">
          <div className="rig-resultats-proc__entete"><Intitule className="rig-kicker">Fiches en conflit</Intitule></div>
          <p style={Message} role="alert"><span className="rig-etat rig-etat--alerte">{etat}</span>{' '}{vue.message}</p>
        </section>
      </div>
    )
  }

  const relire = async (traites: boolean, table: string | null) => {
    setOccupe(true)
    try { setVue(await appeler<VueEcranConflits>('EcranConflits.Ouvrir', traites, table)); setChoisi(null) } finally { setOccupe(false) }
  }
  const traiter = async (id: number) => {
    setOccupe(true)
    try { setVue(await appeler<VueEcranConflits>('EcranConflits.Traiter', id, vue.traites, vue.table)); setChoisi(null) } finally { setOccupe(false) }
  }
  // Marquer traites les ecarts coches : un appel par ecart, l'un apres l'autre ; la vue rendue par le dernier fait foi.
  const traiterLot = async (ids: readonly number[]) => {
    setOccupe(true)
    try {
      let rendue: VueEcranConflits | null = null
      for (const id of ids) rendue = await appeler<VueEcranConflits>('EcranConflits.Traiter', id, vue.traites, vue.table)
      if (rendue) setVue(rendue)
      setChoisi(null)
      selectionListe.vider()
    } finally { setOccupe(false) }
  }
  const ouvrirFiche = (e: EcartRecopie) => {
    const d = destination(e.cible)
    if (d?.genre === 'dossier') ouvrirDossier(d.valeur)
    else if (d?.genre === 'ecran') ouvrir(d.valeur)
  }

  const cochees = affiches.filter((e) => selectionListe.estCochee(String(e.id)))
  const aTraiter = cochees.filter((e) => !e.traiteLe)
  const detail = vue.ecarts.find((e) => e.id === choisi) ?? affiches[0] ?? null
  const a = vue.alerte
  const enRetard = affiches.filter((e) => !e.traiteLe && e.enRouge).length
  const teinteType = (code: string): Teinte => {
    const rang = vue.tables.findIndex((t) => t.code === code)
    return rang < 0 ? 'gris' : TeintesTypes[rang % TeintesTypes.length]!
  }
  // Les vues : les deux valeurs du critere « Ecarts » ; aucune n'est active quand un type de fiche est choisi.
  const vueActive = vue.table !== null ? null : vue.traites ? 'traites' : 'attente'

  return (
    <div className="rig-proc__corps">

      <aside className="rig-criteres rig-panneau">
        <Intitule className="rig-kicker" style={{ marginBottom: 'var(--rig-esp-3)' }}>Fiches modifiées des deux côtés</Intitule>
        {a && (
          <p style={{ ...Message, paddingLeft: 0 }} role="status">
            <span className={`rig-etat rig-etat--${a.enRouge > 0 ? 'alerte' : a.nonTraites > 0 ? 'attente' : 'ok'}`}>
              {a.nonTraites === 0 ? 'Rien à revoir' : `${a.nonTraites} à revoir`}
            </span>
            {a.enRouge > 0 && <>{' '}dont {a.enRouge} depuis 5 jours ouvrés ou plus</>}
          </p>
        )}
        <label className="rig-saisie-champ">
          <span className="rig-saisie-champ__libelle">Écarts</span>
          <select className="rig-saisie-champ__saisie" value={vue.traites ? 'traites' : 'attente'} disabled={occupe}
                  onChange={(e) => void relire(e.target.value === 'traites', vue.table)}>
            <option value="attente">À traiter</option>
            <option value="traites">Déjà traités</option>
          </select>
        </label>
        <label className="rig-saisie-champ">
          <span className="rig-saisie-champ__libelle">Type de fiche</span>
          <select className="rig-saisie-champ__saisie" value={vue.table ?? ''} disabled={occupe}
                  onChange={(e) => void relire(vue.traites, e.target.value === '' ? null : e.target.value)}>
            <option value="">Toutes</option>
            {vue.tables.map((t) => <option key={t.code} value={t.code}>{t.libelle}</option>)}
          </select>
        </label>
        <p className="rig-registre-dit">
          La V3 a gardé sa version dans les deux bases. Ressaisissez dans la V3 ce que l'ancien RIG avait écrit, s'il le faut,
          puis marquez l'écart traité.
        </p>
      </aside>

      <ListeModerne etiquette="Fiches en conflit">
        <EnteteListe titre="Fiches en conflit"
                     synthese={<>
                       {vue.mode === 'demo' ? <b>Démonstration</b> : `${vue.ecarts.length} écart(s) — greffe ${vue.greffe ?? ''}`}
                       {vue.mode === 'demo' && ` · ${vue.ecarts.length} écart(s)`}
                       {enRetard > 0 && <>{' · '}<b>{enRetard}</b>{' en retard'}</>}
                     </>}
                     filtre={{ valeur: rapide, changer: setRapide, indication: 'Aller à une fiche…',
                               valider: () => { if (affiches.length === 1) setChoisi(affiches[0]!.id) } }} />

        <VuesListe vues={[
                     { cle: 'attente', libelle: 'À traiter', compte: a?.nonTraites },
                     { cle: 'traites', libelle: 'Déjà traités' },
                   ]}
                   active={vueActive} choisir={(cle) => void relire(cle === 'traites', null)} />

        {vue.mode === 'demo' && (
          <p style={Message}>
            <span className="rig-etat rig-etat--attente">Démonstration</span>
            {' '}Sans serveur, trois écarts inventés s'affichent en lecture seule.
          </p>
        )}
        {vue.message && (
          <p style={Message} role={vue.echec ? 'alert' : 'status'}>
            <span className={`rig-etat rig-etat--${vue.echec ? 'alerte' : 'ok'}`}>{vue.echec ? 'Refusé' : 'Enregistré'}</span>
            {' '}{vue.message}
          </p>
        )}

        <div className="rig-table-cadre">
          <table className="rig-table rig-lm-table">
            <colgroup>
              <col style={{ width: 34 }} /><col /><col style={{ width: '150px' }} /><col style={{ width: '124px' }} /><col style={{ width: '70px' }} />
              <col style={{ width: '130px' }} />
            </colgroup>
            <thead>
              <tr>
                <EnteteCase etat={selectionListe.etat} basculer={selectionListe.basculerToutes} desactive={affiches.length === 0} />
                {['Fiche', 'Type de fiche', 'Vu le', 'Champs', 'État'].map((t) =>
                  <th key={t} title={t} style={Coupe} className={t === 'Champs' ? 'rig-lm-droite' : undefined}>{t}</th>)}
              </tr>
            </thead>
            <tbody>
              {affiches.map((e) => {
                const { nom, objet } = nomDeFiche(e.fiche)
                const cochee = selectionListe.estCochee(String(e.id))
                const classes = [detail?.id === e.id ? 'rig-ligne--valide' : '', cochee ? 'rig-lm-cochee' : ''].filter(Boolean).join(' ')
                return (
                  <tr key={e.id} onClick={() => setChoisi(e.id)} aria-selected={detail?.id === e.id}
                      className={classes || undefined}>
                    <CelluleCase cochee={cochee} basculer={(plage) => selectionListe.basculer(String(e.id), plage)} libelle={`Cocher l'écart ${e.fiche}`} />
                    <CelluleIdentite nom={nom} objet={objet} titre={e.fiche} />
                    <td title={e.libelleTable}><Pastille teinte={teinteType(e.tableV2)}>{e.libelleTable}</Pastille></td>
                    <td>{quand(e.detecteLe)}</td>
                    <td className="rig-lm-droite">{e.champs.length}</td>
                    <td>
                      {e.traiteLe
                        ? <span title={`par ${e.traitePar ?? '?'} le ${quand(e.traiteLe)}`}><PointEtat teinte="vert">Traité</PointEtat></span>
                        : <PointEtat teinte={e.enRouge ? 'rouge' : 'orange'}>{e.enRouge ? 'En retard' : 'À traiter'}</PointEtat>}
                    </td>
                  </tr>
                )
              })}
              {vue.ecarts.length === 0 && (
                <tr><td colSpan={6} className="rig-table__vide">
                  {vue.traites ? 'Aucun écart traité pour ce filtre.' : 'Aucune fiche modifiée des deux côtés : rien à revoir.'}
                </td></tr>
              )}
              {vue.ecarts.length > 0 && affiches.length === 0 && (
                <tr><td colSpan={6} className="rig-table__vide">{`Aucune des ${vue.ecarts.length} fiches ne contient « ${rapide.trim()} ».`}</td></tr>
              )}
            </tbody>
          </table>
        </div>

        <BarreSelection nombre={cochees.length} vider={selectionListe.vider} actions={[
          ...(vue.peutTraiter
            ? [{ libelle: 'Marquer traités', fort: true, desactive: occupe || aTraiter.length === 0,
                 titre: aTraiter.length === 0 ? 'Aucun écart coché n\'est à traiter' : `Marquer ${aTraiter.length} écart(s) traité(s)`,
                 agir: () => { void traiterLot(aTraiter.map((e) => e.id)) } }]
            : []),
          ...actionsExportCopie({
            fichier: 'fiches-en-conflit-selection.csv',
            entetes: ['Fiche', 'Type de fiche', 'Vu le', 'Champs', 'État', 'Ancien RIG', 'V3'],
            lignes: () => cochees.map((e) => [
              e.fiche, e.libelleTable, quand(e.detecteLe), String(e.champs.length),
              e.traiteLe ? 'Traité' : e.enRouge ? 'En retard' : 'À traiter',
              `${quand(e.dateV2)}${e.auteurV2 ? ` par ${e.auteurV2}` : ''}`, `${quand(e.dateV3)} par ${e.auteurV3}`,
            ]),
          }),
        ]} />

        <PiedListe aide="Clic sur une ligne pour voir ses champs ci-dessous.">
          <span><b>{affiches.length}</b>{' écart(s) affiché(s)'}</span>
          <span>En retard <b>{enRetard}</b></span>
        </PiedListe>

        {detail && (
          <div className="rig-registre-fiche" role="group" aria-label="Détail de l'écart">
            <MosaiqueDe groupes={[
              { titre: detail.fiche, sujet: 'Conflit', champs: detail.champs.length, liste: true, teinte: detail.traiteLe ? 'vert' : detail.enRouge ? 'rouge' : 'orange', contenu: <>
                <p className="rig-registre-dit">
                  Ancien RIG : {quand(detail.dateV2)}{detail.auteurV2 ? ` par ${detail.auteurV2}` : ' (auteur non noté par l\'ancien RIG)'}
                  {' · '}V3 : {quand(detail.dateV3)} par {detail.auteurV3}
                  {detail.traiteLe && <>{' · '}traité par {detail.traitePar} le {quand(detail.traiteLe)}</>}
                </p>
                <table className="rig-table" style={{ tableLayout: 'fixed' }}>
                  <colgroup><col style={{ width: '34%' }} /><col style={{ width: '33%' }} /><col style={{ width: '33%' }} /></colgroup>
                  <thead><tr><th>Champ</th><th>Écrit par l'ancien RIG (perdu)</th><th>Gardé par la V3</th></tr></thead>
                  <tbody>
                    {detail.champs.map((c) => (
                      <tr key={c.champ}>
                        <td style={Coupe} title={`${c.libelle} (${c.champ} dans l'ancien RIG)`}>{c.libelle}</td>
                        <td style={Coupe} title={lisible(c.valeurV2)}>{lisible(c.valeurV2)}</td>
                        <td style={Coupe} title={lisible(c.valeurV3)}>{lisible(c.valeurV3)}</td>
                      </tr>
                    ))}
                  </tbody>
                </table>
                <div className="rig-registre-gestes rig-gestes-hauts">
                  {destination(detail.cible) && (
                    <button className="rig-lm-outil" onClick={() => ouvrirFiche(detail)}>Ouvrir la fiche</button>
                  )}
                  {!detail.traiteLe && vue.peutTraiter && (
                    <button className="rig-lm-outil rig-lm-outil--fort" disabled={occupe} onClick={() => void traiter(detail.id)}>Traité</button>
                  )}
                </div>
              </> },
            ]} />
          </div>
        )}
      </ListeModerne>
    </div>
  )
}
