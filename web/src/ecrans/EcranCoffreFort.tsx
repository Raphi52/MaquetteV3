// Ecran de la procedure PROC_COFFRE_FORT.
//
// Sources RIG v2 (D:/RigApplication/Source/RIG/DLL/Processus/PROC_COFFRE_FORT) :
//   - OPE_RECHERCHE_COFFRE   : ult_DateDebut, ult_DateFin (bornes), et les
//     filtres de nature ult_Archive, ult_Audience, ult_Erreur, ult_GedJud,
//     ult_Message, ult_Reda
//   - OPE_FILTRE_DESTINATAIRE : cboDest, CBChoixDestinataire, txtNbLigneHisto
//   - OPE_DESTINATAIRE        : txtNomCoffre, cboType, cboMand, dtDateDemarrage
//   - OPE_PARAMETRAGE_COFFRE  : ult_GroupRadioButton1 (coffre par defaut)
//   - OPE_TREEVIEW_TRANSMETTRE / OPE_TREEVIEW_RETRANSMETTRE : les deux listes
// Colonnes des grilles : Code, Abrege, Destinataire, Etat, Date envoi
// infogreffe, Date AR Infogreffe, Date AR destinataire, Date lecture
// destinataire, Date traitement RIG, Date avis de depot coffre,
// Code de depot dans le coffre, Erreur.
//
// Porte depuis Components/Ecrans/EcranCoffreFort.razor (lot 4) : meme
// balisage, memes classes CSS. L'ecran ne lisait rien dans Metier/ : ses
// depots de demonstration l'ont suivi ici.
//
// LISTE MODERNE « Tout reuni » (24/11/2026, plan des listes modernes, lot 4) : la liste prend les briques de
// composants/ListeModerne.tsx. Tete (compte, depots en erreur, « Aller a un depot… » Ctrl K -- ce champ EST le
// critere « Code ou destinataire » de gauche, meme etat : un seul champ pour un seul filtre), les onglets
// « A transmettre / Deja transmis » deviennent des puces comptees (sans « + Nouvelle vue » : ce sont deux listes,
// pas un jeu de criteres), une ligne par depot (destinataire, code · abrege ; etat en point colore),
// les six dates de suivi, le coffre et le type de decision dans la ligne depliee. Aucun montant : pas de carte.
// Le clic qui montre l'historique, la ligne en alerte et les autres criteres ne changent pas.
//
// BRANCHE SUR LA BASE (plan « RIG v3 100 % fonctionnel », lot 20, 27/11/2026) : les depots viennent du pont
// (Pont/EcranCoffreFortBase.cs). En base, « Deja transmis » est l'HISTORIQUE des depots de RIG v2 (DEMAT_CFEC, requete,
// colonnes et couleurs d'OPE_RESULTAT_HISTORIQUE : Serveur/Socle/EcransMain/LectureCoffreFort.cs), du plus recent au plus
// ancien. « A transmettre » (lot 20 du plan-30d57fd7, 31/12/2026) : les documents que leurs destinataires n'ont pas encore
// (Serveur/Socle/EcransMain/TransmissionCoffreFort.cs) ; sans dates, depuis la derniere transmission. « Transmettre » en cree les
// depots ; une ligne qui ne peut pas partir dit pourquoi et ne se coche pas. L'ecran n'appelle jamais le coffre-fort : l'envoi
// est au service du serveur, eteint par defaut.
// Sans serveur, les depots d'exemple ci-dessous, marques ; en panne, le motif et aucun depot.
// GESTE (plan « RIG v3 complet, mesure par le banc du parcours complet », lot 10, 28/11/2026) : un depot de l'historique se
// « Re-transmet » (le bouton de RIG v2, FORM_COFFRE_FORT.cs:30) depuis sa ligne depliee ; le pont le fait ecrire par le serveur
// (Pont/EcranCoffreFortBase.cs, RelancerTransmission : etat « 2 - Traite par le greffe », que le service du coffre-fort reprend ;
// refus de RIG v2 : « En attente de transmission », « Document non numerise », « Pas de copie generee »), puis relit les depots.
//
// LE PROGRAMME ROUVERT (22/12/2026, web/README.md) : le coffre par defaut est la seule chose que l'agent remplit ici ; les filtres, la liste
// et l'historique ouvert reviennent avec lui. Aucun geste n'enregistre ce champ : une re-transmission le laisse a l'ecran.

import { Fragment, useEffect, useState } from 'react'
import { useBrouillon, useRepere } from '../brouillons'
import { appeler } from '../pont'
import type { ResultatGesteVue } from './formes/commun'
import { ProvenanceEcran, type ModeLecture } from '../provenance'
import { contientSansCasse, dateCourte, distinctsTries, estBlanc } from '../criteres'
import {
  BarreSelection, CelluleCase, CelluleChevron, CelluleIdentite, EnteteCase, EnteteListe, LigneDetail, ListeModerne,
  PiedListe, PointEtat, VuesListe, actionsExportCopie, teinteStatut, useSelectionListe,
} from '../composants/ListeModerne'
import { avecChamp, useNombreRepere, useSaisieDepliee } from './guichet/saisie'
import { Bloc, Mosaique } from '../composants/Mosaique'
import { Intitule } from '../composants/Vignette'

interface DepotCoffre {
  code: string
  abrege: string
  destinataire: string
  coffre: string
  typeDecision: string
  etat: string
  statut: string
  /** aaaa-mm-jj, ou null */
  envoiInfogreffe: string | null
  arInfogreffe: string | null
  arDestinataire: string | null
  lectureDestinataire: string | null
  traitementRig: string | null
  avisDepotCoffre: string | null
  codeDepot: string
  erreur: string
  historique: string[]
  /** Lu en base : le nom du document dans le coffre (CFEC_NOM_DOCUMENT_DS_COFFRE). */
  nomDocument?: string
  /** Lu en base : faux pour un depot de l'historique (il est parti) ; absent ou null en demonstration. */
  aTransmettre?: boolean | null
  /** « A transmettre » : le nom de l'affaire et le jour (aaaa-mm-jj) de l'evenement ou de la decision. */
  affaire?: string
  jour?: string | null
}

/** Ce que rend le pont (Pont/EcranCoffreFortBase.cs, VueATransmettre) ; du null : aucune transmission encore. */
export interface VueATransmettre {
  mode: ModeLecture
  message: string | null
  depots: DepotCoffre[]
  total: number
  du: string | null
  au: string | null
}

/** Ce que rend le pont (Pont/EcranCoffreFortBase.cs, VueCoffreFort). */
export interface VueCoffreFort {
  mode: ModeLecture
  message: string | null
  /** Les depots de la base (mode « serveur ») ; vide sinon. */
  depots: DepotCoffre[]
  total: number
}

const Exemples: DepotCoffre[] = [
  {
    code: 'CF-2026-0412', abrege: 'DUVAL', destinataire: 'Me LEROY', coffre: 'COFFRE_LEROY', typeDecision: 'ACAD', etat: 'Transmis', statut: 'ok',
    envoiInfogreffe: '2026-03-07', arInfogreffe: '2026-03-07', arDestinataire: '2026-03-08', lectureDestinataire: '2026-03-09', traitementRig: '2026-03-07', avisDepotCoffre: '2026-03-08',
    codeDepot: 'DEP-77120', erreur: '', historique: ['07/03/2026 — déposé', '08/03/2026 — accusé de réception', '09/03/2026 — lu'],
  },
  {
    code: 'CF-2026-0518', abrege: 'MARNE', destinataire: 'Me BLANC', coffre: 'COFFRE_BLANC', typeDecision: 'ACAD', etat: 'Transmis', statut: 'ok',
    envoiInfogreffe: '2026-06-03', arInfogreffe: '2026-06-03', arDestinataire: '2026-06-04', lectureDestinataire: null, traitementRig: '2026-06-03', avisDepotCoffre: '2026-06-04',
    codeDepot: 'DEP-77455', erreur: '', historique: ['03/06/2026 — déposé', '04/06/2026 — accusé de réception'],
  },
  {
    code: 'CF-2026-0603', abrege: 'MARIE', destinataire: 'Me LEROY', coffre: 'COFFRE_LEROY', typeDecision: 'CD', etat: 'À envoyer', statut: 'attente',
    envoiInfogreffe: null, arInfogreffe: null, arDestinataire: null, lectureDestinataire: null, traitementRig: '2026-09-01', avisDepotCoffre: null,
    codeDepot: '', erreur: '', historique: ['01/09/2026 — prépare'],
  },
  {
    code: 'CF-2026-0610', abrege: 'MOULIN', destinataire: 'Me PETIT', coffre: 'COFFRE_PETIT', typeDecision: 'CD', etat: 'En erreur', statut: 'alerte',
    envoiInfogreffe: '2026-09-04', arInfogreffe: null, arDestinataire: null, lectureDestinataire: null, traitementRig: '2026-09-04', avisDepotCoffre: null,
    codeDepot: '', erreur: 'Destinataire inconnu', historique: ['04/09/2026 — envoi refusé par le coffre'],
  },
]

const CoffreParDefaut = 'COFFRE_LEROY'
const Natures = ['Archive', 'Audience', 'Erreur', 'GED judiciaire', 'Message', 'REDA']

const jour = (d: string | null) => (d === null ? '' : dateCourte(d))

/** Colonnes : case, chevron, Destinataire, Etat, Date envoi infogreffe, Code de depot, Erreur. */
const NbColonnes = 7

/** L'objet d'une ligne : l'affaire et la piece d'un document a transmettre, le code et l'abrege d'un depot. */
const objetDe = (d: DepotCoffre) => (d.jour ? [d.abrege, d.affaire, d.nomDocument, jour(d.jour)].filter(Boolean).join(' · ') : `${d.code} · ${d.abrege}`)

/** Un depot est « a transmettre » s'il n'est jamais parti ou s'il est en erreur (l'onglet de l'ecran) ; lu en base, il est parti. */
const aTransmettreLe = (d: DepotCoffre) => d.aTransmettre ?? (d.envoiInfogreffe === null || d.erreur !== '')

export function EcranCoffreFort() {
  const [recherche, setRecherche] = useRepere('recherche', '')
  const [coffre, setCoffre] = useRepere('coffre', '')
  const [typeDecision, setTypeDecision] = useRepere('type de décision', '')
  // Criteres de OPE_RECHERCHE_COFFRE (RIG v2) : vides au depart.
  const [dateDebut, setDateDebut] = useRepere('du', '')
  const [dateFin, setDateFin] = useRepere('au', '')
  const [naturesActives, setNaturesActives] = useRepere<ReadonlySet<string>>('natures', new Set())
  // Le texte saisi et la derniere valeur LISIBLE (le @bind d'un int).
  const nbLignes = useNombreRepere("lignes d'historique", 20)
  const [saisie, setSaisie] = useBrouillon<{ coffreDefaut?: string }>('paramétrage du coffre', {}, { resteApresEcriture: true })
  useSaisieDepliee(Object.keys(saisie).length > 0)
  // Le depot dont l'historique est montre, et la ligne depliee par son chevron : leur code, le depot est relu.
  const [montre, setMontre] = useRepere<string | null>('historique montré', null)
  const [ouverte, setOuverte] = useRepere<string | null>('dépôt déplié', null)
  // La liste choisie ; null : pas encore. En base, l'ecran s'ouvre alors sur l'historique.
  const [liste, setListe] = useRepere<'a-transmettre' | 'deja-transmis' | null>('liste', null)

  // La vue du pont : null tant qu'il n'a pas repondu (aucun depot).
  const [vue, setVue] = useState<VueCoffreFort | null>(null)
  // « Re-transmettre » : son compte rendu, l'envoi en cours et la relecture des depots qui le suit.
  const [annonce, setAnnonce] = useState<string | null>(null)
  const [envoi, setEnvoi] = useState(false)
  const [relecture, setRelecture] = useState(0)
  useEffect(() => {
    let perime = false
    void appeler<VueCoffreFort>('EcranCoffreFort.Depots').then((v) => {
      if (!perime) setVue(v)
    })
    return () => { perime = true }
  }, [relecture])

  // « A transmettre » : relue quand la periode change et apres chaque geste.
  const [dues, setDues] = useState<VueATransmettre | null>(null)
  useEffect(() => {
    if (vue?.mode !== 'serveur') return
    let perime = false
    void appeler<VueATransmettre>('EcranCoffreFort.ATransmettre', dateDebut || null, dateFin || null).then((v) => {
      if (!perime) setDues(v)
    }).catch(() => {
      if (!perime) setDues({ mode: 'erreur', message: "La liste « A transmettre » n'a pas pu être lue.", depots: [], total: 0, du: null, au: null })
    })
    return () => { perime = true }
  }, [vue, dateDebut, dateFin])

  async function envoyer(geste: 'RelancerTransmission' | 'Transmettre', codes: readonly string[]) {
    if (codes.length === 0) return
    setEnvoi(true)
    try {
      const r = await appeler<ResultatGesteVue>(`EcranCoffreFort.${geste}`, [...codes])
      setAnnonce(r.message)
      if (r.fait) setRelecture((n) => n + 1)
    } catch {
      setAnnonce("Le pont n'a pas répondu : rien n'est enregistré.")
    } finally {
      setEnvoi(false)
    }
  }
  const enBase = vue?.mode === 'serveur'
  const aTransmettre = liste === null ? !enBase : liste === 'a-transmettre'
  const Depots: DepotCoffre[] = vue === null ? [] : enBase ? [...(dues?.depots ?? []), ...vue.depots] : vue.mode === 'demo' ? Exemples : []
  const Coffres = distinctsTries(Depots.map((d) => d.coffre).filter((c) => c !== ''))

  function basculerNature(n: string) {
    setNaturesActives((avant) => {
      const s = new Set(avant)
      if (!s.delete(n)) s.add(n)
      return s
    })
  }

  /** Les depots d'un onglet qui repondent aux criteres (le filtre de l'ecran, inchange). */
  function filtrer(transmettre: boolean): DepotCoffre[] {
    let trouves = Depots.filter((d) => aTransmettreLe(d) === transmettre)
    if (!estBlanc(recherche)) {
      const t = recherche.trim()
      trouves = trouves.filter((d) => contientSansCasse(objetDe(d), t) || contientSansCasse(d.destinataire, t))
    }
    // En base, la periode borne aussi l'historique, au jour du traitement par le greffe.
    if (enBase && !transmettre) {
      trouves = trouves.filter((d) => (dateDebut === '' || (d.traitementRig ?? '') >= dateDebut) && (dateFin === '' || (d.traitementRig ?? '9') <= dateFin))
    }
    if (coffre !== '') trouves = trouves.filter((d) => d.coffre === coffre)
    if (typeDecision !== '') trouves = trouves.filter((d) => d.typeDecision === typeDecision)
    return trouves
  }

  const trouves = filtrer(aTransmettre)
  /** Un document a transmettre en erreur (piece non numerisee, redaction en cours) ne part pas : sa case reste fermee. */
  const bloque = (d: DepotCoffre) => enBase && d.aTransmettre === true && d.erreur !== ''
  const selectionListe = useSelectionListe(trouves.filter((d) => !bloque(d)).map((d) => d.code))
  const cochees = trouves.filter((d) => !bloque(d) && selectionListe.estCochee(d.code))
  const s = Depots.find((d) => d.code === montre)
  const enErreur = trouves.filter((d) => d.erreur !== '').length

  return (
    <div className="rig-proc__corps" data-saisie-tenue="">

      <aside className="rig-criteres rig-panneau">
        <Intitule className="rig-kicker" style={{ marginBottom: 'var(--rig-esp-3)' }}>Filtres</Intitule>

        <label className="rig-saisie-champ">
          <span className="rig-saisie-champ__libelle">Nom du coffre</span>
          <select className="rig-saisie-champ__saisie" value={coffre} onChange={(e) => setCoffre(e.target.value)}>
            <option value="">Tous</option>
            {Coffres.map((c) => <option key={c} value={c}>{c}</option>)}
          </select>
        </label>

        <label className="rig-saisie-champ">
          <span className="rig-saisie-champ__libelle">Type de décision</span>
          <select className="rig-saisie-champ__saisie" value={typeDecision} onChange={(e) => setTypeDecision(e.target.value)}>
            <option value="">Tous</option>
            {enBase ? distinctsTries(Depots.map((d) => d.typeDecision).filter((t) => t !== '')).map((t) => <option key={t} value={t}>{t}</option>) : <>
              <option value="ACAD">Avec code de dépôt</option>
              <option value="CD">Sans code de dépôt</option>
            </>}
          </select>
        </label>

        <div className="rig-criteres__bloc">
          <Intitule className="rig-kicker">Période</Intitule>
          <div className="rig-criteres__paire">
            <label className="rig-saisie-champ">
              <span className="rig-saisie-champ__libelle">Du</span>
              <input className="rig-saisie-champ__saisie" type="date" value={dateDebut} onChange={(e) => setDateDebut(e.target.value)} />
            </label>
            <label className="rig-saisie-champ">
              <span className="rig-saisie-champ__libelle">Au</span>
              <input className="rig-saisie-champ__saisie" type="date" value={dateFin} onChange={(e) => setDateFin(e.target.value)} />
            </label>
          </div>
        </div>

        {/* v2 : ult_Archive, ult_Audience, ult_Erreur, ult_GedJud,
            ult_Message, ult_Reda -- les natures de contenu recherchees. */}
        <div className="rig-criteres__bloc">
          <Intitule className="rig-kicker">Nature du contenu</Intitule>
          {Natures.map((nature) => (
            <button key={nature} className={`rig-bascule${naturesActives.has(nature) ? ' rig-bascule--actif' : ''}`}
                    onClick={() => basculerNature(nature)}>
              <span className="rig-bascule__temoin"></span>
              <span>{nature}</span>
            </button>
          ))}
        </div>

        <div className="rig-criteres__bloc">
          <Intitule className="rig-kicker">Historique</Intitule>
          <label className="rig-saisie-champ">
            <span className="rig-saisie-champ__libelle">Nombre de lignes d'historique</span>
            <input className="rig-saisie-champ__saisie" type="number" min="1" max="200"
                   value={nbLignes.texte} onChange={(e) => nbLignes.saisir(e.target.value)} />
          </label>
        </div>

        <div className="rig-criteres__bloc">
          <Intitule className="rig-kicker">Paramétrage du coffre</Intitule>
          <label className="rig-saisie-champ">
            <span className="rig-saisie-champ__libelle">Coffre par défaut</span>
            <input className="rig-saisie-champ__saisie" value={saisie.coffreDefaut ?? CoffreParDefaut}
                   onChange={(e) => setSaisie((avant) => avecChamp(avant, 'coffreDefaut', e.target.value, CoffreParDefaut))} />
          </label>
        </div>
      </aside>

      <ListeModerne etiquette="Dépôts">
        <EnteteListe titre="Dépôts"
                     synthese={<>{trouves.length}{trouves.length > 1 ? ' dépôts ' : ' dépôt '}
                       {aTransmettre ? 'à transmettre' : 'déjà transmis'}{' · '}<b>{enErreur}</b>{' en erreur'}</>}
                     filtre={{ valeur: recherche, changer: setRecherche, indication: 'Aller à un dépôt…',
                               valider: () => { if (trouves.length === 1) setMontre(trouves[0]!.code) } }} />
        <ProvenanceEcran mode={vue?.mode} message={vue?.message} quoi="Dépôts" />
        {enBase && aTransmettre && dues?.mode === 'erreur' && <ProvenanceEcran mode={dues.mode} message={dues.message} quoi="Documents" />}
        {enBase && aTransmettre && dues?.mode === 'serveur' && (
          <p className="rig-eg-note" role="note">
            {dues.du === null ? 'Aucune transmission encore : choisissez la date « Du » pour voir les documents à transmettre.'
              : `Documents du ${jour(dues.du)} au ${jour(dues.au)}${dues.total > dues.depots.length ? ` : ${dues.depots.length} affichés sur ${dues.total}, resserrez la période` : ''}.`}
          </p>
        )}
        {annonce !== null && <p className="rig-eg-note" role="status">{annonce}</p>}

        {/* Les deux onglets de l'ecran, en puces comptees (decision du lot 7 : onglets de listes differentes). */}
        <VuesListe vues={[
          { cle: 'a-transmettre', libelle: 'A transmettre', compte: filtrer(true).length },
          { cle: 'deja-transmis', libelle: 'Déjà transmis', compte: filtrer(false).length },
        ]} active={aTransmettre ? 'a-transmettre' : 'deja-transmis'} choisir={(cle) => setListe(cle === 'a-transmettre' ? cle : 'deja-transmis')} />

        <div className="rig-table-cadre">
          <table className="rig-table rig-lm-table">
            <colgroup>
              <col style={{ width: 34 }} /><col style={{ width: 30 }} /><col /><col style={{ width: '15%' }} /><col style={{ width: '17%' }} />
              <col style={{ width: '15%' }} /><col style={{ width: '20%' }} />
            </colgroup>
            <thead>
              <tr>
                <EnteteCase etat={selectionListe.etat} basculer={selectionListe.basculerToutes} desactive={trouves.length === 0} />
                <th aria-label="Déplier"></th>
                <th>Destinataire</th>
                <th>État</th>
                <th>Date envoi infogreffe</th>
                <th>Code de dépôt</th>
                <th>Erreur</th>
              </tr>
            </thead>
            <tbody>
              {trouves.map((dep) => {
                const estOuverte = ouverte === dep.code
                const cochee = selectionListe.estCochee(dep.code)
                const classes = [dep.erreur === '' ? '' : 'rig-table__ligne--alerte', estOuverte ? 'rig-lm-ouverte' : '', cochee ? 'rig-lm-cochee' : ''].filter(Boolean).join(' ')
                return (
                  <Fragment key={dep.code}>
                  <tr className={classes} onClick={() => setMontre(dep.code)}>
                    {bloque(dep) ? <td className="rig-lm-cellule-case" title={dep.erreur}></td>
                      : <CelluleCase cochee={cochee} basculer={(plage) => selectionListe.basculer(dep.code, plage)} libelle={`Cocher le dépôt ${dep.jour ? objetDe(dep) : dep.code}`} />}
                    <CelluleChevron ouverte={estOuverte} basculer={() => setOuverte(estOuverte ? null : dep.code)} />
                    <CelluleIdentite nom={dep.destinataire} objet={objetDe(dep)}
                                     titre={`${dep.destinataire} — ${objetDe(dep)}`} />
                    <td><PointEtat teinte={teinteStatut(dep.statut)}>{dep.etat}</PointEtat></td>
                    <td className="rig-table__mono">{jour(dep.envoiInfogreffe)}</td>
                    <td className="rig-table__mono">{dep.codeDepot}</td>
                    <td title={dep.erreur}>{dep.erreur}</td>
                  </tr>
                  {estOuverte && (
                    <LigneDetail nom={dep.destinataire} precisions={objetDe(dep)} fermer={() => setOuverte(null)}
                                 colonnes={NbColonnes}
                                 actions={enBase && aTransmettre
                                   ? [{ libelle: 'Transmettre', fort: true, desactive: envoi || bloque(dep), agir: () => { void envoyer('Transmettre', [dep.code]) } }]
                                   : [{ libelle: 'Voir l\'historique', fort: true, agir: () => setMontre(dep.code) },
                                      ...(enBase ? [{ libelle: 'Re-transmettre', desactive: envoi, agir: () => { void envoyer('RelancerTransmission', [dep.code]) } }] : [])]} champs={[
                      ...(dep.affaire ? [{ libelle: 'Affaire', valeur: dep.affaire }] : []),
                      { libelle: 'Date AR Infogreffe', valeur: jour(dep.arInfogreffe) },
                      { libelle: 'Date AR destinataire', valeur: jour(dep.arDestinataire) },
                      { libelle: 'Date lecture destinataire', valeur: jour(dep.lectureDestinataire) },
                      { libelle: 'Date traitement RIG', valeur: jour(dep.traitementRig) },
                      { libelle: 'Date avis de dépôt coffre', valeur: jour(dep.avisDepotCoffre) },
                      { libelle: 'Coffre', valeur: dep.coffre },
                      { libelle: 'Type de décision', valeur: dep.typeDecision },
                      ...(dep.nomDocument ? [{ libelle: 'Nom du document', valeur: dep.nomDocument }] : []),
                    ]} />
                  )}
                  </Fragment>
                )
              })}
              {trouves.length === 0 && (
                <tr><td colSpan={NbColonnes} className="rig-table__vide">Aucun dépôt ne répond à ces filtres.</td></tr>
              )}
            </tbody>
          </table>
        </div>

        <BarreSelection nombre={cochees.length} vider={selectionListe.vider} actions={[
          ...(enBase
            ? [{ libelle: aTransmettre ? 'Transmettre' : 'Re-transmettre', fort: true, desactive: envoi,
                 agir: () => { void envoyer(aTransmettre ? 'Transmettre' : 'RelancerTransmission', cochees.map((d) => d.code)) } }]
            : []),
          ...actionsExportCopie({
            fichier: 'coffre-fort-selection.csv',
            entetes: ['Code', 'Abrégé', 'Destinataire', 'Coffre', 'Type de décision', 'État', 'Date envoi infogreffe', 'Code de dépôt', 'Erreur'],
            lignes: () => cochees.map((d) => [
              d.code, d.abrege, d.destinataire, d.coffre, d.typeDecision, d.etat, jour(d.envoiInfogreffe), d.codeDepot, d.erreur,
            ]),
          }),
        ]} />

        {s && (
          <div className="rig-criteres__bloc" style={{ padding: 'var(--rig-esp-3)' }}>
            <Mosaique>
              <Bloc titre={`Historique de ${s.jour ? objetDe(s) : s.code} (${nbLignes.valeur} ligne(s) au plus)`} teinte="ardoise" sujet="Historique" large>
                {s.historique.length === 0 ? <p className="rig-eg-note">Aucune ligne d'historique pour ce dépôt.</p> : (
                  <ul className="rig-historique__liste">
                    {s.historique.slice(0, Math.max(nbLignes.valeur, 1)).map((h, i) => <li key={i}>{h}</li>)}
                  </ul>
                )}
              </Bloc>
            </Mosaique>
          </div>
        )}

        <PiedListe aide="Clic sur un dépôt pour voir son historique.">
          <span><b>{trouves.length}</b>{trouves.length > 1 ? ' dépôts affichés' : ' dépôt affiché'}</span>
          <span>En erreur <b>{enErreur}</b></span>
        </PiedListe>
      </ListeModerne>
    </div>
  )
}
