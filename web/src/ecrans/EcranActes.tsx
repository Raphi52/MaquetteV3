// Ecran de la procedure PROC_ACTES_NUM.
// Criteres lus dans RIG v2 : OPE_CRITERES ("N Dossier / N Depot",
// "Abrege piece"), OPE_DATE ("Date de depot" Du/Au), OPE_RECHERCHE
// ("Type de depot", "Lister actes non numerisables").
// Colonnes : RESULTAT/DataGridviewActes.cs.
//
// Porte depuis Components/Ecrans/EcranActes.razor (lot 3) : meme balisage,
// memes classes CSS. Le filtre est fait par Pont/EcranActes.cs sur
// JeuDemo.Actes ; la coquille .razor monte cet ecran et recoit ouvrirDossier.
//
// LISTE MODERNE « Tout reuni » (24/11/2026, plan des listes modernes, lot 2) : la colonne des resultats prend
// les briques de composants/ListeModerne.tsx. Tete (synthese, « Aller a un acte… » Ctrl K qui filtre la liste
// affichee), vues = les deux bascules existantes prereglees (« Avec anomalie seulement », « Lister actes non
// numerisables » ; sans compte : il viendrait d'un appel au pont par vue). Le tableau passe a une ligne par acte
// (Acte, Categorie en pastille, Date de depot, Demat. et Anomalies en point d'etat) ; les huit autres colonnes
// de DataGridviewActes sont dans la ligne depliee, avec « Ouvrir le dossier ». Criteres, clic qui ouvre le
// dossier, acte non numerisable inerte : inchanges.
//
// LA BASE DU GREFFE (plan « RIG v3 100 % fonctionnel », lot 6, 26/11/2026, marche du lot 17) : « EcranActes.Trouver » est
// servi par Pont/EcranActesBase.cs → Serveur/Socle/EcransMain/LectureActes.cs, la requete du mode Acte de RIG v2 : les actes
// deposes depuis 2014 pas encore ranges dans la GED, criteres envoyes a la base. Une note le dit au-dessus de la liste (le
// titre reste celui du menu) ; « Avec anomalie seulement » vise les bilans, que RIG v2 ne liste jamais (sa requete de ce mode
// echoue, LectureActes.cs) : aucune ligne ici non plus, la note le dit.
// Sans serveur, la demonstration du pont, marquee « exemple » ; en panne, le motif et aucune ligne.
//
// Rien ne se remplit ici : criteres et lignes cochees sont des reperes (useRepere, web/README.md), ils ne retiennent pas l'ecran a eux seuls.
// GESTE (plan « RIG v3 complet, mesure par le banc du parcours complet », lot 10, 28/11/2026) : le menu d'un acte de la base porte
// « Definir le document comme non numerisable » (ou « numerisable » dans la liste des non numerisables), le menu de la grille de
// RIG v2 (OPE_RESULTAT.cs:176-186, :253-284) ; le pont le fait ecrire par le serveur (Pont/EcranActesBase.cs, ModifierSansDocument ;
// refus : sans la fonction ACTENUM_NUMERISABLE), puis la liste est relue.

import { Fragment, useEffect, useState } from 'react'
import { appeler } from '../pont'
import type { ResultatGesteVue } from './formes/commun'
import { ProvenanceEcran, type ModeLecture } from '../provenance'
import { useRepere } from '../brouillons'
import { useNombreRepere } from './guichet/saisie'
import { dateSaisie } from '../saisie'
import {
  BarreSelection, CelluleCase, CelluleChevron, CelluleIdentite, EnteteCase, EnteteListe, LigneDetail, ListeModerne,
  MenuLigne, Pastille, PiedListe, PointEtat, VuesListe, actionsExportCopie, normaliser, useSelectionListe,
  type ActionLigne, type Teinte,
} from '../composants/ListeModerne'
import { Intitule } from '../composants/Vignette'

export interface OptionActes {
  code: string
  libelle: string
}

export interface LigneActe {
  rang: number
  dossier: string
  depot: string
  denomination: string
  categorieLisible: string
  abrege: string
  description: string
  depose: string
  acte: string
  cloture: string
  confidentiel: boolean
  demat: boolean
  anomalie: string
  numerisable: boolean
  /** L'acte de la base (ACTDP_ID_ACDPS) ; vide en demonstration : la ligne n'a pas de geste. */
  id?: string
}

export interface VueActes {
  categories: OptionActes[]
  lignes: LigneActe[]
  /** D'ou viennent les lignes (Pont/LectureEcranMain.cs) ; absent : la demonstration d'avant le lot 6. */
  mode?: ModeLecture
  /** En base : ce que la liste montre au juste ; en panne : le motif. */
  message?: string | null
  total?: number
}

export interface ProprietesEcranActes {
  /** Remonte le numero de dossier a ouvrir. */
  ouvrirDossier: (numero: string) => void
}

/**
 * Les vues : les deux bascules de gauche, prereglees. Le type de depot et le texte saisis restent. La vue de
 * depart s'appelle « Numerises », pas « Tous » : le pont MASQUE les actes non numerisables tant que « Lister actes
 * non numerisables » n'est pas cochee (Pont/EcranActes.cs, regle v2).
 */
export const VuesActes: ReadonlyArray<{ cle: string; libelle: string; nonNumerisables: boolean; anomalies: boolean }> = [
  { cle: 'numerises', libelle: 'Numérisés', nonNumerisables: false, anomalies: false },
  { cle: 'anomalies', libelle: 'Avec anomalie', nonNumerisables: false, anomalies: true },
  { cle: 'non-numerisables', libelle: 'Avec non numérisables', nonNumerisables: true, anomalies: false },
]

/** La teinte de la categorie de depot (dbo.CATEGORIE_DEPOT), par famille : actes, comptes, le reste. */
export function teinteCategorie(libelle: string): Teinte {
  const l = libelle.toLowerCase().normalize('NFD').replace(/\p{M}/gu, '') // la base écrit « Bénéficiaire », avec ou sans accents
  if (l.includes('comptes')) return 'vert'
  if (l.includes('actes')) return 'bleu'
  if (l.includes('beneficiaire')) return 'violet'
  if (l.includes('ordonnance')) return 'ardoise'
  return 'gris'
}

/** Les colonnes du tableau a une ligne : case, chevron, Acte, Categorie, Date de depot, Demat., Anomalies, menu. */
const NbColonnes = 8
const cleActe = (a: LigneActe) => a.id ?? String(a.rang)

export function EcranActes({ ouvrirDossier }: ProprietesEcranActes) {
  const [critActeCritere, setCritActeCritere] = useRepere('acte cherché', '')
  const [critAbrege, setCritAbrege] = useRepere('abrégé', '')
  const [critTypeDepot, setCritTypeDepot] = useRepere('type de dépôt', '')
  const [critDu, setCritDu] = useRepere('du', '')
  const [critAu, setCritAu] = useRepere('au', '')
  const [critNonNumerisables, setCritNonNumerisables] = useRepere('non numérisables', false)
  const [critAnomalies, setCritAnomalies] = useRepere('anomalies', false)
  const topMax = useNombreRepere('nombre maxi.', 50)
  // null tant que le pont n'a pas repondu : ni ligne ni « aucun acte ».
  const [vue, setVue] = useState<VueActes | null>(null)
  // La ligne depliee par son chevron (une a la fois).
  const [ouverte, setOuverte] = useRepere<string | null>('ligne dépliée', null)
  // Le geste « (non) numerisable » : son compte rendu, l'envoi en cours et la relecture de la liste qui le suit.
  const [annonce, setAnnonce] = useState<string | null>(null)
  const [envoi, setEnvoi] = useState(false)
  const [relecture, setRelecture] = useState(0)

  useEffect(() => {
    let perime = false
    void appeler<VueActes>('EcranActes.Trouver', {
      critActeCritere, critAbrege, critTypeDepot,
      critDu: dateSaisie(critDu), critAu: dateSaisie(critAu),
      critNonNumerisables, critAnomalies, critTopMax: topMax.valeur,
    }).then((v) => { if (!perime) setVue(v) })
    return () => { perime = true }
  }, [critActeCritere, critAbrege, critTypeDepot, critDu, critAu, critNonNumerisables, critAnomalies, topMax.valeur, relecture])

  async function definirNumerisables(actes: readonly LigneActe[], sansDocument: boolean) {
    if (actes.length === 0) return
    setEnvoi(true)
    const dits: string[] = []
    const refus: string[] = []
    let faits = 0
    try {
      for (const a of actes) {
        try {
          const r = await appeler<ResultatGesteVue>('EcranActes.ModifierSansDocument', a.id, sansDocument)
          if (r.fait) faits++
          if (r.fait || r.sansEcrivain) dits.push(r.message)
          else refus.push(r.message)
        } catch {
          refus.push(actes.length === 1
            ? "Le pont n'a pas répondu : rien n'est enregistré."
            : `${a.depot || a.id} : le pont n'a pas répondu, rien n'est enregistré.`)
        }
      }
      if (refus.length > 0) setAnnonce(refus.join(' '))
      else setAnnonce(faits > 1
        ? `${faits} actes définis comme ${sansDocument ? 'non numérisables' : 'numérisables'}.`
        : dits[0] ?? null)
      if (faits > 0) setRelecture((n) => n + 1)
    } finally {
      setEnvoi(false)
    }
  }

  const trouves = vue?.lignes ?? []

  // « Aller a un acte… » (Ctrl K) : filtre la liste AFFICHEE, sans redemander au pont.
  const [filtreRapide, setFiltreRapide] = useRepere('filtre rapide', '')
  const cherche = filtreRapide.trim()
  const affiches = cherche === '' ? trouves
    : trouves.filter((a) => normaliser([a.dossier, a.depot, a.denomination, a.abrege, a.description].join(' ')).includes(normaliser(cherche)))

  // Les chiffres de la tete et du pied : sur la liste AFFICHEE.
  const sansImage = affiches.filter((a) => !a.demat).length
  const anomalies = affiches.filter((a) => a.anomalie !== '').length
  const selection = useSelectionListe(affiches.map(cleActe),
    { tenues: useRepere<ReadonlySet<string>>('actes cochés', new Set()), etablie: vue !== null })
  const cochees = affiches.filter((a) => selection.estCochee(cleActe(a)))
  const cocheesBase = cochees.filter((a) => Boolean(a.id))
  const aRendreNonNum = cocheesBase.filter((a) => a.numerisable)
  const aRendreNum = cocheesBase.filter((a) => !a.numerisable)

  /**
   * Un acte numerise mene au dossier qui le porte. Un acte NON
   * numerisable n a pas d image a montrer : la ligne reste inerte.
   */
  function ouvrir(a: LigneActe) {
    if (!a.numerisable) return
    ouvrirDossier(a.dossier)
  }

  function effacer() {
    setCritActeCritere('')
    setCritAbrege('')
    setCritTypeDepot('')
    setCritDu('')
    setCritAu('')
    setCritNonNumerisables(false)
    setCritAnomalies(false)
    topMax.poser(50)
  }

  return (
    <div className="rig-proc__corps" data-saisie-tenue="">

      <aside className="rig-criteres rig-panneau">
        <Intitule className="rig-kicker" style={{ marginBottom: 'var(--rig-esp-3)' }}>Filtres</Intitule>

        <label className="rig-saisie-champ">
          <span className="rig-saisie-champ__libelle">N° Dossier / N° Dépôt</span>
          <input className="rig-saisie-champ__saisie" placeholder="0000, D-2026-1188, dénomination"
                 value={critActeCritere} onChange={(e) => setCritActeCritere(e.target.value)} />
        </label>

        <label className="rig-saisie-champ">
          <span className="rig-saisie-champ__libelle">Abrégé pièce</span>
          <input className="rig-saisie-champ__saisie" placeholder="STAT, BILAN, PVAG"
                 value={critAbrege} onChange={(e) => setCritAbrege(e.target.value)} />
        </label>

        <label className="rig-saisie-champ">
          <span className="rig-saisie-champ__libelle">Type de dépôt</span>
          <select className="rig-saisie-champ__saisie" value={critTypeDepot} onChange={(e) => setCritTypeDepot(e.target.value)}>
            <option value="">Tous</option>
            {(vue?.categories ?? []).map((c) => (
              <option key={c.code} value={c.code}>{c.libelle}</option>
            ))}
          </select>
          <span className="rig-saisie-champ__colonne">DPTRC_CATEGORIE_DEPOT · dbo.CATEGORIE_DEPOT</span>
        </label>

        <div className="rig-criteres__bloc">
          <Intitule className="rig-kicker">Date de dépôt</Intitule>
          <div className="rig-criteres__paire">
            <label className="rig-saisie-champ">
              <span className="rig-saisie-champ__libelle">Du</span>
              <input className="rig-saisie-champ__saisie" type="date" value={critDu} onChange={(e) => setCritDu(e.target.value)} />
            </label>
            <label className="rig-saisie-champ">
              <span className="rig-saisie-champ__libelle">Au</span>
              <input className="rig-saisie-champ__saisie" type="date" value={critAu} onChange={(e) => setCritAu(e.target.value)} />
            </label>
          </div>
        </div>

        <div className="rig-criteres__bloc">
          <button className={`rig-bascule${critNonNumerisables ? ' rig-bascule--actif' : ''}`}
                  onClick={() => setCritNonNumerisables(!critNonNumerisables)}>
            <span className="rig-bascule__temoin"></span>
            <span>Lister actes non numérisables</span>
          </button>
          <button className={`rig-bascule${critAnomalies ? ' rig-bascule--actif' : ''}`}
                  onClick={() => setCritAnomalies(!critAnomalies)}>
            <span className="rig-bascule__temoin"></span>
            <span>Avec anomalie seulement</span>
          </button>
        </div>

        <label className="rig-saisie-champ">
          <span className="rig-saisie-champ__libelle">Nombre maxi. d'actes affichés</span>
          <input className="rig-saisie-champ__saisie" type="number" min="1" max="500"
                 value={topMax.texte} onChange={(e) => topMax.saisir(e.target.value)} />
        </label>

        <div className="rig-criteres__actions">
          <button className="rig-bouton" onClick={effacer}>Effacer</button>
        </div>
      </aside>

      <ListeModerne etiquette="Actes numérisés">
        {/* Un morceau de texte par nombre, puis son libelle, comme Razor : une seule chaine decalait le lissage
            des lettres (web/README.md). */}
        <EnteteListe titre="Actes numérisés"
                     synthese={vue && <>{affiches.length}{affiches.length > 1 ? ' actes · ' : ' acte · '}<b>{sansImage}</b>
                       {' sans image · '}<b>{anomalies}</b>{anomalies > 1 ? ' anomalies' : ' anomalie'}</>}
                     filtre={{ valeur: filtreRapide, changer: setFiltreRapide, indication: 'Aller à un acte…',
                               valider: () => { if (affiches.length === 1) ouvrir(affiches[0]!) } }} />

        {vue && <ProvenanceEcran mode={vue.mode} message={vue.message} quoi="Actes" />}
        {vue?.mode === 'serveur' && vue.message && <p className="rig-eg-note" role="note">{vue.message}</p>}
        {annonce !== null && <p className="rig-eg-note" role="status">{annonce}</p>}

        <VuesListe vues={VuesActes.map((v) => ({ cle: v.cle, libelle: v.libelle }))}
                   active={VuesActes.find((v) => v.nonNumerisables === critNonNumerisables && v.anomalies === critAnomalies)?.cle ?? null}
                   choisir={(cle) => {
                     const v = VuesActes.find((x) => x.cle === cle)
                     if (v) { setCritNonNumerisables(v.nonNumerisables); setCritAnomalies(v.anomalies) }
                   }} />

        <div className="rig-table-cadre">
          <table className="rig-table rig-lm-table">
            <colgroup>
              <col style={{ width: 34 }} /><col style={{ width: 30 }} /><col /><col style={{ width: '20%' }} /><col style={{ width: '12%' }} />
              <col style={{ width: '9%' }} /><col style={{ width: '18%' }} /><col style={{ width: 34 }} />
            </colgroup>
            <thead>
              <tr>
                <EnteteCase etat={selection.etat} basculer={selection.basculerToutes} desactive={affiches.length === 0} />
                <th aria-label="Déplier"></th>
                <th>Acte</th>
                <th>Catégorie de dépôt</th>
                <th>Date de dépôt</th>
                <th>Démat.</th>
                <th>Anomalies</th>
                <th aria-label="Actions"></th>
              </tr>
            </thead>
            <tbody>
              {affiches.map((a, i) => {
                const cle = cleActe(a)
                const estOuverte = ouverte === cle
                const cochee = selection.estCochee(cle)
                const classe = [a.anomalie === '' ? '' : 'rig-table__ligne--alerte', a.numerisable ? '' : 'rig-table__ligne--inerte',
                                estOuverte ? 'rig-lm-ouverte' : '', cochee ? 'rig-lm-cochee' : ''].filter((c) => c !== '').join(' ')
                const actions: ActionLigne[] = [
                  { libelle: 'Ouvrir le dossier', fort: true, desactive: !a.numerisable, agir: () => ouvrir(a) },
                  ...(a.id ? [{
                    libelle: a.numerisable ? 'Définir le document comme non numérisable' : 'Définir le document comme numérisable',
                    desactive: envoi, agir: () => { void definirNumerisables([a], a.numerisable) },
                  }] : []),
                ]
                return (
                  <Fragment key={`${i}:${a.rang}`}>
                  <tr className={classe || undefined}
                      title={a.numerisable ? `Ouvrir le dossier ${a.dossier}` : `Acte non numérisable : ${a.anomalie}`}
                      onClick={() => ouvrir(a)}>
                    <CelluleCase cochee={cochee} basculer={(plage) => selection.basculer(cle, plage)} libelle={`Cocher l'acte ${a.depot}`} />
                    <CelluleChevron ouverte={estOuverte} basculer={() => setOuverte(estOuverte ? null : cle)} />
                    <CelluleIdentite nom={a.denomination}
                                     objet={<>{a.abrege}{' · '}<span>{a.dossier}</span>{' · '}<span>{a.depot}</span></>} />
                    <td title={a.categorieLisible}><Pastille teinte={teinteCategorie(a.categorieLisible)}>{a.categorieLisible}</Pastille></td>
                    <td className="rig-table__mono">{a.depose}</td>
                    <td><PointEtat teinte={a.demat ? 'vert' : 'gris'}>{a.demat ? 'oui' : 'non'}</PointEtat></td>
                    <td title={a.anomalie}>
                      {a.anomalie === '' ? <span className="rig-table__sans">aucune</span>
                        : <PointEtat teinte="rouge">{a.anomalie}</PointEtat>}
                    </td>
                    <td className="rig-lm-cellule-menu">
                      <MenuLigne libelle={`Actions de l'acte ${a.depot}`} actions={[
                        ...actions,
                        { libelle: estOuverte ? 'Replier la ligne' : 'Déplier la ligne', agir: () => setOuverte(estOuverte ? null : cle) },
                      ]} />
                    </td>
                  </tr>
                  {estOuverte && (
                    <LigneDetail nom={a.denomination} precisions={`${a.dossier} · ${a.depot}`} fermer={() => setOuverte(null)}
                                 colonnes={NbColonnes} actions={actions} champs={[
                      { libelle: 'N', valeur: String(a.rang) },
                      { libelle: 'N° Dossier', valeur: a.dossier },
                      { libelle: 'N° Dépôt', valeur: a.depot },
                      { libelle: 'Abrégé', valeur: a.abrege },
                      { libelle: 'Description', valeur: a.description },
                      { libelle: 'Date de l\'acte', valeur: a.acte },
                      { libelle: 'Date de clôture', valeur: a.cloture },
                      { libelle: 'Confid.', valeur: a.confidentiel ? 'oui' : '' },
                    ]} />
                  )}
                  </Fragment>
                )
              })}
              {vue && trouves.length === 0 && (
                <tr>
                  <td colSpan={NbColonnes} className="rig-table__vide">
                    Aucun acte ne répond à ces filtres.
                  </td>
                </tr>
              )}
              {trouves.length > 0 && affiches.length === 0 && (
                <tr><td colSpan={NbColonnes} className="rig-table__vide">
                  {`Aucun des ${trouves.length} actes ne contient « ${cherche} ».`}
                </td></tr>
              )}
            </tbody>
          </table>
        </div>

        <BarreSelection nombre={cochees.length} vider={selection.vider} actions={[
          ...(aRendreNonNum.length > 0 ? [{
            libelle: 'Définir non numérisables',
            desactive: envoi,
            agir: () => { void definirNumerisables(aRendreNonNum, true) },
          }] : []),
          ...(aRendreNum.length > 0 ? [{
            libelle: 'Définir numérisables',
            desactive: envoi,
            agir: () => { void definirNumerisables(aRendreNum, false) },
          }] : []),
          ...actionsExportCopie({
            fichier: 'actes-selection.csv',
            entetes: ['N', 'N° Dossier', 'N° Dépôt', 'Dénomination', 'Catégorie', 'Abrégé', 'Description', 'Date de dépôt', 'Démat.', 'Anomalies'],
            lignes: () => cochees.map((a) => [
              String(a.rang), a.dossier, a.depot, a.denomination, a.categorieLisible, a.abrege, a.description, a.depose,
              a.demat ? 'oui' : 'non', a.anomalie,
            ]),
          }),
        ]} />

        <PiedListe>
          <span><b>{affiches.length}</b>{affiches.length > 1 ? ' actes affichés' : ' acte affiché'}</span>
          <span>Sans image <b>{sansImage}</b></span>
          <span>Anomalies <b>{anomalies}</b></span>
        </PiedListe>
      </ListeModerne>
    </div>
  )
}
