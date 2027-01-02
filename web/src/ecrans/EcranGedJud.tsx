// Ecran de la procedure PROC_GEDJUD.
//
// Sources RIG v2 (D:/RigApplication/Source/RIG/DLL/Processus/PROC_GEDJUD) :
//   - ETP_RECHERCHE_DOC/OPE_RECHERCHE_DOC : ulT_txt_numero_metier,
//     ult_cbb_type, ult_date_reception_debut, ult_date_reception_fin,
//     ult_txt_audience_cabinet, ult_txt_commentaire,
//     ult_chb_afficher_minute_non_num, ult_chb_afficher_tout,
//     ult_chb_expandAll, ult_chb_selectAll
//   - ETP_RECHERCHE_DJ/OPE_RECHERCHE_DJ : ult_txt_numero, ult_cbb_type
//   - PROC_GED_LIER_DJ, PROC_GED_HISTORIQUE, PROC_GEDJUD_EDITION :
//     les actions Lier a une decision, Historique, Imprimer, Envoyer.
//
// Porte depuis Components/Ecrans/EcranGedJud.razor (lot 5) : meme balisage,
// memes classes CSS. L'ecran ne lisait rien dans Metier/ : ses documents de
// demonstration et ses filtres sont ici, sans pont. La coquille .razor monte
// cet ecran et recoit ouvrirDossier.
//
// LISTE MODERNE « Tout reuni » (24/11/2026, plan des listes modernes, lot 2) : la colonne des resultats prend
// les briques de composants/ListeModerne.tsx. Tete (synthese suivie de l'action demandee, « Aller a une
// decision… » Ctrl K, Entree choisit le document reste seul), trois cartes qui POSENT les criteres existants
// (etat, nature, « Non lies a une decision »), des vues = jeux des criteres d'etat. Le tableau passe a une ligne
// par document (Decision, Instance, Nature, Date Decision, Docs lies, Etat) ; numero de minute, date prevue et
// dossier sont dans la ligne depliee, avec les actions du document. Une decision n'est ni une entreprise, ni une
// personne, ni un dossier : pas d'avatar, une cellule simple (comme l'article d'une facture, lot 4).
// « Aller a une decision… » EST l'ancien critere « Instance / decision » (meme etat, memes colonnes cherchees) :
// la liste est filtree ici, sans pont, deux champs auraient fait le meme filtre (decision du plan, lot 7). Les
// autres criteres, le clic qui montre les actions et l'historique : inchanges.
//
// BRANCHE SUR LA BASE (plan « RIG v3 100 % fonctionnel », lot 11, 27/11/2026, marche du lot 17) : le pont
// Pont/EcranGedJud.cs rend les documents de la GED judiciaire du greffe (VIDIGED_INDEX, Serveur/Socle/EcransMain/
// LectureGedJud.cs, la requete de OPE_RECHERCHE_DOC). Une ligne de la base : le libelle du document, le numero de l'entite
// qui le porte (instance, PC, prevention, mesure), sa nature, la date de la premiere decision liee, le nombre de decisions
// liees (VIDIGED_DJ) et l'etat de RIG v2 (Valide, Valide avec reserve, En attente, Rejete). Les criteres de RIG v2 s'y
// appliquent ICI, sur les lignes lues : un rejete est cache sauf « Afficher tout » (OPE_RECHERCHE_DOC.cs:376), la date de
// reception du jour seul ou de la plage, 0 h a 23:59:59 (:358-373), le commentaire contenu (:342-344). « Non lies a une
// decision » = aucune decision liee (GetNbDecisionsJudiciairesLiees). Sans serveur, les documents de demonstration
// ci-dessous, marques « exemple » (provenance.tsx) ; en panne, le motif et aucune ligne. Non repris : « Audience /
// cabinet » (un ecran de recherche OCX de RIG v2) et les minutes non numerisees (elles viennent des decisions).
//
// LA GED DU GREFFE (lot 15 du plan-78e3a1ea, 21/12/2026 : SED-009, SED-010) : un document de la base porte son numero dans la GED du
// greffe (sed.DocumentGed, Serveur/Socle/Ged). Par lui, « Afficher le document » l'ouvre dans la visionneuse des documents produits (un
// PDF ou une image ; un autre format par Windows) ; « Lier a une decision » coche les decisions de son affaire (PROC_GED_LIER_DJ) ;
// « Envoyer par e-mail » le diffuse a des destinataires saisis (PROC_GEDJUD_EDITION) ; « Inserer un document » range un fichier recu
// dans la GED de son affaire (PROC_GED_MODIF en mode ajout) ; « Modifier le document » change aussi sa nature (« Nature doc GED »).
// Un document pas encore range (la reprise de la GED de RIG v2 n'est pas faite) le dit au lieu d'agir.
//
// CE QUI EST COMMENCE REVIENT APRES FERMETURE (22/12/2026, plan-faba250a, lot 5) : chaque document a sa modification, ses liens, son envoi et
// son depot. Seuls le CHANGE et des identifiants sont tenus, poses sur le document et les decisions relus ; le fichier recu n'est jamais
// garde. Un document, une decision ou une piece a envoyer disparus se disent et ne partent pas. Un champ du document qu'un collegue a corrige
// aussi se choisit avant d'enregistrer (lot 11).

import { Fragment, useEffect, useState } from 'react'
import { useBrouillon, useRepere } from '../brouillons'
import { appeler } from '../pont'
import { contientSansCasse, dateCourte, distinctsTries, estBlanc } from '../criteres'
import { ProvenanceEcran, type ModeLecture } from '../provenance'
import { AvisCroises, ChampTenu, enErreurs } from './formes/entreTemps'
import { choixDe, useFicheModifiee } from './ficheModifiee'
import { Annonce, ZoneSaisir, useErreurs, type CompteRendu, type ResultatGesteVue } from './formes/commun'
import {
  BarreSelection, CartesChiffrees, CelluleCase, CelluleChevron, EnteteCase, EnteteListe, LigneDetail, ListeModerne, MenuLigne, Pastille,
  PiedListe, PointEtat, VuesListe, actionsExportCopie, teinteStatut, useSelectionListe, type ActionLigne, type Teinte,
} from '../composants/ListeModerne'
import type { ContexteDossierVue } from '../plan/types'
import { VisionneuseDocument, type DocumentVisionneuse } from '../plan/Visionneuse'
import { Bloc, Mosaique } from '../composants/Mosaique'
import { Intitule } from '../composants/Vignette'

interface DocGed {
  decision: string
  minute: string
  instance: string
  nature: string
  /** aaaa-mm-jj, null pour un document que nulle decision ne porte encore */
  dateDecision: string | null
  /** aaaa-mm-jj */
  datePrevue: string
  nbLies: number
  etat: string
  statut: string
  dossier: string
  historiques: string[]
  /** Un document de la base (Pont/EcranGedJud.cs) : son identifiant, le type de son entite, son etat V2 (V, VR, A, R),
   *  sa date de reception (aaaa-mm-jj), son commentaire et son motif de rejet. */
  id?: string
  typeEntite?: string
  codeEtat?: string
  reception?: string | null
  commentaire?: string
  motifRejet?: string
  /** Lot 15 : son numero dans la GED du greffe (null : pas encore range), son fichier encore dans VidiGED, le code de son entite et son
   *  id, le code de sa nature (Pont/EcranGedJud.cs, DocumentGedVue). */
  document?: string | null
  dansVidiged?: boolean
  codeTypeEntite?: string
  idEntite?: number | null
  codeNature?: string
}

/** Une decision de l'affaire du document (Contrats/Socle/Ged.cs, DecisionGed) ; ordre : son rang parmi les documents lies, null s'il n'y est pas. */
interface DecisionGedVue { id: number; idInstance: number; role: string; libelle: string; date: string | null; ordre: number | null }
interface VueDecisionsGed {
  mode: ModeLecture
  message?: string | null
  decisions: { numero: string; libelle: string; decisions: DecisionGedVue[]; motif: string | null } | null
}
/** Le document ouvert (Pont/EcranDocumentsProduits.cs, VueDocumentProduit) : « document » s'il s'affiche, « word » ouvert par Windows. */
interface VueDocumentOuvert { mode: string; message: string | null; document: { type: string; pages: string[] } | null; pages: number }
/** Un destinataire d'une diffusion (DestinataireGed). */
interface DestinataireSaisi { designation: string; adresse: string }

/** Ce que l'agent a ouvert sous un document : un seul de ces trois panneaux a la fois. */
type Volet = { genre: 'liaison' } | { genre: 'diffusion'; numeros: string[] } | { genre: 'depot' }
interface Modification { etat: string; motif: string; commentaire: string; nature: string }
/** Les cases touchees : la liste des decisions liees, elle, est relue. */
interface Liens { coches: number[]; decoches: number[] }
interface Diffusion { destinataires: DestinataireSaisi[]; objet: string; texte: string; modele: string; copieConforme: string | null }
interface Depot { nom: string; contenu: string; libelle: string; nature: string }
const DepotVide: Depot = { nom: '', contenu: '', libelle: '', nature: '' }

/** Les champs de <change> qui different de <depart> : une valeur remise a celle de depart n'est plus une saisie. */
const changesDe = <T extends object>(depart: T, change: Partial<T>): Partial<T> =>
  Object.fromEntries(Object.entries(change).filter(([c, v]) => JSON.stringify(v) !== JSON.stringify(depart[c as keyof T]))) as Partial<T>
const sansFichier = (d: Partial<Depot>): Partial<Depot> => {
  const { nom, contenu, ...reste } = d
  return nom || contenu ? reste : d
}

/** Le contenu d'un fichier choisi, en base64 (sans l'entete « data:...;base64, »). */
function lireEnBase64(fichier: File): Promise<string> {
  return new Promise((resolve, reject) => {
    const lecteur = new FileReader()
    lecteur.onload = () => resolve(String(lecteur.result).replace(/^data:[^,]*,/, ''))
    lecteur.onerror = () => reject(lecteur.error)
    lecteur.readAsDataURL(fichier)
  })
}

/** Ce que rend Pont/EcranGedJud.cs : les documents, leur total et d'ou ils viennent. */
export interface VueGedJud {
  lignes: DocGed[]
  total: number
  mode?: ModeLecture
  message?: string | null
}

const Docs: DocGed[] = [
  { decision: 'Jugement d\'ouverture', minute: '2026/0412', instance: '2026J00121', nature: 'Jugement', dateDecision: '2026-03-06', datePrevue: '2026-03-05', nbLies: 4, etat: 'Notifié', statut: 'ok', dossier: '2024B00318', historiques: ['06/03/2026 — signé par le président', '07/03/2026 — notifié au mandataire'] },
  { decision: 'Ordonnance de désignation', minute: '2026/0518', instance: '2026J00134', nature: 'Ordonnance', dateDecision: '2026-06-02', datePrevue: '2026-06-01', nbLies: 2, etat: 'Signé', statut: 'action', dossier: '2024B00407', historiques: ['02/06/2026 — signé par le juge-commissaire'] },
  { decision: 'Jugement de clôture', minute: '', instance: '2025J00088', nature: 'Jugement', dateDecision: null, datePrevue: '2026-09-20', nbLies: 0, etat: 'Brouillon', statut: 'attente', dossier: '2023B01120', historiques: ['01/09/2026 — projet créé'] },
  { decision: 'Copie conforme', minute: '2024/1188', instance: '2024J00507', nature: 'Copie', dateDecision: '2024-11-08', datePrevue: '2024-11-08', nbLies: 1, etat: 'Notifié', statut: 'ok', dossier: '2025B00044', historiques: ['08/11/2024 — copie délivrée'] },
]

/** La modification d'un document, a ses valeurs de la base. */
const modificationDe = (doc: DocGed): Modification => ({
  etat: doc.codeEtat ?? '', motif: doc.motifRejet ?? '', commentaire: doc.commentaire ?? '', nature: doc.codeNature ?? '',
})

export interface ProprietesEcranGedJud {
  /** Remonte le NUMERO de dossier du document : l'ecran ne connait pas la visionneuse. */
  ouvrirDossier: (numero: string) => void
  /** L'affaire d'ou l'ecran a ete ouvert (page du dossier) ; absent ou null depuis l'accueil. */
  dossier?: ContexteDossierVue | null
}

/** Les criteres qui filtrent la liste, tels que saisis. */
interface CriteresGed {
  recherche: string
  critNature: string
  critEtat: string
  sansDecision: boolean
}

/** Les criteres de RIG v2 qui ne valent que pour un document de la base (sa reception, son commentaire, son etat V2). */
interface CriteresBase {
  receptionDebut: string
  receptionFin: string
  commentaire: string
  afficherTout: boolean
}
const SansCriteresBase: CriteresBase = { receptionDebut: '', receptionFin: '', commentaire: '', afficherTout: false }

/**
 * Le filtre des criteres : la liste, et le compte de chaque vue. « Non lies a une decision » : aucune decision liee. Les
 * criteres de RIG v2 (CriteresBase) ne filtrent que les documents de la base : la demonstration n'a ni reception ni etat V2.
 */
function filtrer(docs: DocGed[], c: CriteresGed, b: CriteresBase = SansCriteresBase): DocGed[] {
  let q = docs
  if (!estBlanc(c.recherche)) {
    const t = c.recherche.trim()
    q = q.filter((d) => contientSansCasse(d.instance, t) || contientSansCasse(d.decision, t))
  }
  if (c.critNature !== '') q = q.filter((d) => d.nature === c.critNature)
  if (c.critEtat !== '') q = q.filter((d) => d.etat === c.critEtat)
  if (c.sansDecision) q = q.filter((d) => d.nbLies === 0)
  // OPE_RECHERCHE_DOC.cs:376 : « VGIDX_ETAT <> 'R' » sauf « Afficher tout ».
  if (!b.afficherTout) q = q.filter((d) => d.codeEtat !== 'R')
  // :358-373 : la date de debut seule vaut pour ce jour ; la fin, a 23:59:59 (une date aaaa-mm-jj se compare telle quelle).
  if (b.receptionDebut !== '') {
    const fin = b.receptionFin !== '' ? b.receptionFin : b.receptionDebut
    q = q.filter((d) => d.reception === undefined || (d.reception !== null && d.reception >= b.receptionDebut && d.reception <= fin))
  }
  // :342-344 : « VGIDX_COMMENTAIRE like %...% ».
  if (!estBlanc(b.commentaire)) q = q.filter((d) => d.commentaire === undefined || contientSansCasse(d.commentaire, b.commentaire.trim()))
  return q
}

/** Les etats de RIG v2, dans l'ordre de VIDIGED_PARAMETRAGE (ULT_COMBO_ETAT) : ceux des documents lus, dans cet ordre. */
const OrdreEtatsV2 = ['V', 'VR', 'A', 'R']
function etatsDeLaBase(docs: DocGed[]): string[] {
  const rang = (d: DocGed) => { const i = OrdreEtatsV2.indexOf(d.codeEtat ?? ''); return i < 0 ? OrdreEtatsV2.length : i }
  return [...new Map([...docs].sort((a, b) => rang(a) - rang(b)).map((d) => [d.etat, d.etat])).keys()]
}

/** Une vue pose les criteres d'ETAT (etat, « Non lies a une decision ») ; le texte et la nature restent. */
type CriteresEtat = Pick<CriteresGed, 'critEtat' | 'sansDecision'>
const SansEtat: CriteresEtat = { critEtat: '', sansDecision: false }

type VueDocuments = { cle: string; libelle: string; criteres: CriteresEtat }
export const VuesDocuments: ReadonlyArray<VueDocuments> = [
  { cle: 'tous', libelle: 'Tous', criteres: SansEtat },
  { cle: 'brouillons', libelle: 'Brouillons', criteres: { ...SansEtat, critEtat: 'Brouillon' } },
  { cle: 'signes', libelle: 'Signés', criteres: { ...SansEtat, critEtat: 'Signé' } },
  { cle: 'notifies', libelle: 'Notifiés', criteres: { ...SansEtat, critEtat: 'Notifié' } },
  { cle: 'sans-decision', libelle: 'Non liés à une décision', criteres: { ...SansEtat, sansDecision: true } },
]

/** Les vues d'un document de la base : une par etat de RIG v2 lu, et « Non lies a une decision ». */
const vuesDeLaBase = (etats: string[]): VueDocuments[] => [
  { cle: 'tous', libelle: 'Tous', criteres: SansEtat },
  ...etats.map((e) => ({ cle: 'etat-' + e, libelle: e, criteres: { ...SansEtat, critEtat: e } })),
  { cle: 'sans-decision', libelle: 'Non liés à une décision', criteres: { ...SansEtat, sansDecision: true } },
]

/** Les etats du critere, dans son ordre. Le point d'etat d'une ligne suit le statut du document (teinteStatut du socle). */
const Etats = ['Brouillon', 'Signé', 'Notifié']
const TeinteEtat: Record<string, Teinte> = {
  Brouillon: 'orange', Signe: 'bleu', Notifie: 'vert',
  // Les etats de RIG v2 : un rejete en rouge (OPE_RESULTAT_TREEVIEW.cs:60-61), en attente en orange, valide en vert.
  'Validé': 'vert', 'Validé avec réserve': 'bleu', 'En attente': 'orange', 'Rejeté': 'rouge',
}
const TeinteNature: Record<string, Teinte> = { Jugement: 'bleu', Ordonnance: 'violet', Copie: 'gris' }

/** Les colonnes du tableau a une ligne : case, chevron, Decision, Instance, Nature, Date Decision, Docs lies, Etat, menu. */
const NbColonnes = 9

/** La cle d'un document : son identifiant en base (plusieurs documents d'une meme entite se distinguent), sinon son instance. */
const cleDoc = (doc: DocGed) => doc.id ?? doc.instance

export function EcranGedJud({ ouvrirDossier, dossier = null }: ProprietesEcranGedJud) {
  // Les documents du pont ; sans reponse (pas de pont) ou sans serveur, la demonstration reste.
  const [vue, setVue] = useState<VueGedJud | null>(null)
  // Relue apres un geste (« Modifier le document », lot 8 du plan « parcours complet »).
  const [relecture, setRelecture] = useState(0)
  useEffect(() => {
    let perime = false
    void appeler<VueGedJud>('EcranGedJud.Documents')
      .then((v) => {
        if (perime || v.mode === undefined || v.mode === 'demo') return
        setVue(v)
      })
      .catch(() => { /* pas de pont (tests, page hors WebView2) : la demonstration reste */ })
    return () => { perime = true }
  }, [relecture])
  // « Modifier le document » de RIG v2 (PROC_GED_MODIF) : la liste « Etat » de la base, le motif d'un rejet, le commentaire.
  const [etatsGed, setEtatsGed] = useState<{ code: string; libelle: string }[]>([])
  useEffect(() => {
    let perime = false
    void appeler<{ etats: { code: string; libelle: string }[] }>('EcranGedJud.Etats')
      .then((v) => { if (!perime) setEtatsGed(v.etats ?? []) })
      .catch(() => { /* pas de pont : pas de geste */ })
    return () => { perime = true }
  }, [])
  const docs = vue ? vue.lignes : Docs
  // Le document choisi, par sa cle : il est relu avec la liste.
  const [choisi, setChoisi] = useRepere<string | null>('document', null)
  const s = choisi === null ? null : docs.find((d) => cleDoc(d) === choisi) ?? null
  const choisir = (doc: DocGed) => setChoisi(cleDoc(doc))
  // Chaque document garde ce qui y est commence quand l'agent passe a un autre.
  const tenue = useFicheModifiee<Modification>(`document ${choisi ?? ''}`, s && s.id !== undefined ? modificationDe(s) : null)
  const rouges = useErreurs()
  const [enModification, setEnModification] = useRepere(`document ${choisi ?? ''} en modification`, false)
  const [liens, setLiens] = useBrouillon<Partial<Liens>>(`liens ${choisi ?? ''}`, {})
  const [diffusion, setDiffusion] = useBrouillon<Partial<Diffusion>>(`envoi ${choisi ?? ''}`, {})
  const [depot, setDepot] = useBrouillon<Partial<Depot>>(`dépôt ${choisi ?? ''}`, {}, { jamaisGarde: sansFichier })
  const [volets, setVolets] = useRepere<Record<string, Volet>>('panneaux ouverts', {})
  const volet = s ? volets[cleDoc(s)] ?? null : null
  const montrerVolet = (doc: DocGed, v: Volet | null) => setVolets(({ [cleDoc(doc)]: _, ...autres }) => (v ? { ...autres, [cleDoc(doc)]: v } : autres))
  const disparu = vue?.mode === 'serveur' && choisi !== null && s === null && (tenue.commencee || [liens, diffusion, depot].some((b) => Object.keys(b).length > 0))
  const [annonce, setAnnonce] = useState<CompteRendu>(null)
  const [envoi, setEnvoi] = useState(false)
  // La GED du greffe (lot 15) : les natures (classer), le document ouvert, les decisions (lier), la diffusion, le depot d'un fichier recu.
  const [natures, setNatures] = useState<{ code: string; libelle: string }[]>([])
  useEffect(() => {
    let perime = false
    void appeler<{ etats: { code: string; libelle: string }[] }>('EcranGedJud.Natures')
      .then((v) => { if (!perime) setNatures(v.etats ?? []) })
      .catch(() => { /* pas de pont : pas de nature */ })
    return () => { perime = true }
  }, [])
  const [ouvert, setOuvert] = useState<DocumentVisionneuse | null>(null)
  // Les decisions de l'affaire du document `numero`, lues a l'ouverture de « Lier a une decision », et relues quand il revient ouvert.
  const [decisionsLues, setDecisionsLues] = useState<{ numero: string; decisions: DecisionGedVue[] } | null>(null)
  // Les modeles de courriel du greffe (RIG v2 : ult_cbb_modele_mail) : choisi, un modele remplit l'objet et le texte et donne l'expediteur.
  const [modeles, setModeles] = useState<{ type: string; libelle: string; sujet: string; corps: string }[]>([])
  const envoiOuvert = volet?.genre === 'diffusion'
  useEffect(() => {
    if (!envoiOuvert) return
    let perime = false
    void appeler<{ modeles: { type: string; libelle: string; sujet: string; corps: string }[] }>('EcranGedJud.Modeles')
      .then((v) => { if (!perime) setModeles(v.modeles ?? []) })
      .catch(() => { if (!perime) setModeles([]) })
    return () => { perime = true }
  }, [envoiOuvert])
  // Les types de copie conforme du greffe (ult_cbb_copie_conforme) : le tampon revet les documents envoyes ; sans choix, celui que le greffe propose.
  const [copies, setCopies] = useState<{ valeur: string; libelle: string; parDefaut: boolean }[]>([])
  useEffect(() => {
    if (!envoiOuvert) return
    let perime = false
    void appeler<{ types: { valeur: string; libelle: string; parDefaut: boolean }[] }>('EcranGedJud.CopiesConformes')
      .then((v) => { if (!perime) setCopies(v.types ?? []) })
      .catch(() => { if (!perime) setCopies([]) })
    return () => { perime = true }
  }, [envoiOuvert])
  // Les destinataires que RIG v2 propose (OPE_GED_EDITION) : ceux des affaires des documents, les listes de diffusion, les mandataires et juges du greffe.
  const [proposes, setProposes] = useState<{ groupe: string; designation: string; adresse: string }[]>([])
  const cleEnvoi = volet?.genre === 'diffusion' ? volet.numeros.join(';') : ''
  useEffect(() => {
    setProposes([])
    if (cleEnvoi === '') return
    let perime = false
    void appeler<{ destinataires: { groupe: string; designation: string; adresse: string }[] }>('EcranGedJud.Destinataires', cleEnvoi.split(';'))
      .then((v) => { if (!perime) setProposes(v.destinataires ?? []) })
      .catch(() => { if (!perime) setProposes([]) })
    return () => { perime = true }
  }, [cleEnvoi])

  /** Un geste de la GED : son compte rendu, la liste relue s'il est fait ; vrai s'il l'est. */
  async function jouer(nom: string, ...args: unknown[]): Promise<boolean> {
    setEnvoi(true)
    try {
      const r = await appeler<ResultatGesteVue>(nom, ...args)
      setAnnonce(r.fait || r.sansEcrivain ? r.message : { refus: r.message })
      if (r.fait) setRelecture((n) => n + 1)
      return r.fait
    } catch {
      setAnnonce({ refus: "Le pont n'a pas répondu : rien n'est enregistré." })
      return false
    } finally {
      setEnvoi(false)
    }
  }

  /** Pourquoi un document de la base ne s'ouvre, ne se lie ni ne se diffuse : pas encore range dans la GED de RIG v3 ; null s'il le peut. */
  const horsGed = (doc: DocGed): string | null => doc.document
    ? null : "Ce document n'est pas encore rangé dans la GED de RIG v3 : « Reprendre la GED de RIG v2 » depuis « Contrôle des scans »."

  /** « Afficher le document » : un document de la base s'ouvre par son numero de la GED ; la demonstration remonte son dossier. */
  async function afficher(doc: DocGed) {
    if (doc.id === undefined) { ouvrirDossier(doc.dossier); return }
    setAnnonce(null)
    const motif = horsGed(doc)
    if (motif) { setOuvert(null); setAnnonce({ refus: motif }); return }
    try {
      const v = await appeler<VueDocumentOuvert>('EcranGedJud.Ouvrir', doc.document)
      const page = v.mode === 'document' ? v.document?.pages[0] : undefined
      if (page && v.document) setOuvert({ titre: doc.decision, origine: `${doc.typeEntite ?? ''} ${doc.instance}`.trim(), type: v.document.type, contenu: page, pages: v.pages })
      else { setOuvert(null); setAnnonce(v.mode === 'word' ? (v.message ?? '') : { refus: v.message ?? 'Le document ne s\'affiche pas.' }) }
    } catch {
      setAnnonce({ refus: "Le pont n'a pas répondu : le document ne s'ouvre pas." })
    }
  }

  /** Lit les decisions de l'affaire d'un document ; faux, le motif dit, si elles ne se lisent pas. */
  async function lireDecisions(doc: DocGed): Promise<boolean> {
    try {
      const v = await appeler<VueDecisionsGed>('EcranGedJud.Decisions', doc.document)
      const motif = v.decisions ? v.decisions.motif : v.message ?? 'Les décisions ne se lisent pas.'
      if (!v.decisions || motif) { setAnnonce({ refus: motif ?? '' }); return false }
      setDecisionsLues({ numero: v.decisions.numero, decisions: v.decisions.decisions })
      return true
    } catch {
      setAnnonce({ refus: "Le pont n'a pas répondu : les décisions ne se lisent pas." })
      return false
    }
  }

  /** « Lier a une decision » : les decisions de l'affaire du document, celles deja liees cochees. */
  async function preparerLiaison(doc: DocGed) {
    setAnnonce(null)
    const motif = horsGed(doc)
    if (motif) { setAnnonce({ refus: motif }); return }
    montrerVolet(doc, await lireDecisions(doc) ? { genre: 'liaison' } : null)
  }
  // Revenu ouvert, le panneau relit ses decisions.
  const aLier = volet?.genre === 'liaison' && s?.document && decisionsLues?.numero !== s.document ? s.document : null
  useEffect(() => { if (aLier !== null && s) void lireDecisions(s) }, [aLier])

  /** « Envoyer par e-mail » : le document choisi et les documents coches ranges, a des destinataires saisis. */
  function preparerDiffusion(doc: DocGed) {
    setAnnonce(null)
    const motif = horsGed(doc)
    if (motif) { setAnnonce({ refus: motif }); return }
    const numeros = [...new Set([doc.document!, ...coches.filter((c) => c.document).map((c) => c.document!)])]
    montrerVolet(doc, { genre: 'diffusion', numeros })
  }

  /** « Inserer un document » : un fichier recu, range dans la GED de l'affaire du document choisi. */
  function preparerDepot(doc: DocGed | null) {
    setAnnonce(null)
    if (!doc || doc.id === undefined || !doc.codeTypeEntite || doc.idEntite == null) {
      setAnnonce({ refus: "Choisissez d'abord un document de l'affaire : le fichier reçu se range dans la GED de son affaire." })
      return
    }
    montrerVolet(doc, { genre: 'depot' })
  }

  function fermerModification() {
    tenue.oublier()
    setEnModification(false)
  }

  async function enregistrerDocument(id: string, m: Modification) {
    if (rouges.retenir(choix, setAnnonce)) return
    setEnvoi(true)
    try {
      const r = await appeler<ResultatGesteVue>('EcranGedJud.Modifier', id, m.etat, m.motif, m.commentaire, m.nature)
      setAnnonce(r.fait || r.sansEcrivain ? r.message : { refus: r.message })
      if (r.fait) { fermerModification(); setRelecture((n) => n + 1) }
    } catch {
      setAnnonce({ refus: "Le pont n'a pas répondu : rien n'est enregistré." })
    } finally {
      setEnvoi(false)
    }
  }
  const etats = vue ? etatsDeLaBase(docs) : Etats
  const vues = vue ? vuesDeLaBase(etats) : VuesDocuments

  // Criteres de OPE_RECHERCHE_DOC (RIG v2).
  const [receptionDebut, setReceptionDebut] = useRepere('reçu du', '')
  const [receptionFin, setReceptionFin] = useRepere('reçu au', '')
  const [audienceCabinet, setAudienceCabinet] = useRepere('audience ou cabinet', '')
  const [critCommentaire, setCritCommentaire] = useRepere('commentaire cherché', '')
  const [minutesNonNumerisees, setMinutesNonNumerisees] = useRepere('minutes non numérisées', false)
  const [afficherTout, setAfficherTout] = useRepere('afficher tout', false)

  // « Aller a une decision… » de la tete (l'ancien critere « Instance / decision ») : ouvert depuis une affaire,
  // ses documents y sont cherches par son numero.
  const [recherche, setRecherche] = useRepere('recherche', dossier?.numero ?? '')
  const [critNature, setCritNature] = useRepere('nature', '')
  const [critEtat, setCritEtat] = useRepere('état', '')
  const [sansDecision, setSansDecision] = useRepere('sans décision', false)
  const [historique, setHistorique] = useRepere('historique', false)
  const [action, setAction] = useState<string | null>(null)
  // La ligne depliee par son chevron (une a la fois).
  const [ouverte, setOuverte] = useRepere<string | null>('ligne dépliée', null)

  const criteres: CriteresGed = { recherche, critNature, critEtat, sansDecision }
  const criteresBase: CriteresBase = { receptionDebut, receptionFin, commentaire: critCommentaire, afficherTout }
  const trouves = filtrer(docs, criteres, criteresBase)
  // Les documents coches parmi les affiches : la barre les copie ou les exporte.
  const selectionLot = useSelectionListe(trouves.map(cleDoc))
  const coches = trouves.filter((doc) => selectionLot.estCochee(cleDoc(doc)))

  const vueActive = vues.find((v) => v.criteres.critEtat === critEtat && v.criteres.sansDecision === sansDecision)?.cle ?? null

  // Les chiffres de la tete, des cartes et du pied : sur la liste affichee.
  const parEtat = (e: string) => trouves.filter((d) => d.etat === e).length
  const parNature = (n: string) => trouves.filter((d) => d.nature === n).length
  const brouillons = parEtat('Brouillon')
  const nonLies = trouves.filter((d) => d.nbLies === 0).length
  const lies = trouves.reduce((n, d) => n + d.nbLies, 0)
  const basculer = (actuel: string, valeur: string, poser: (v: string) => void) => () => poser(actuel === valeur ? '' : valeur)

  /** « Historique » d'une ligne : la choisit et deplie son historique dans le bloc du document. */
  function voirHistorique(doc: DocGed) {
    choisir(doc)
    setHistorique(true)
  }

  /** Une action de ligne (Imprimer, Envoyer…) vise SON document : il devient le document choisi, comme au clic. */
  function agirSur(doc: DocGed, libelle: string) {
    choisir(doc)
    setAction(libelle)
  }

  // Ce que montrent les panneaux : les valeurs relues, et par-dessus ce que l'agent a change.
  const modification = enModification || tenue.modifiee ? tenue.fiche : null
  const changerModif = (champs: Partial<Modification>) => tenue.changer((avant) => ({ ...avant, ...champs }))
  const choix = choixDe(tenue, { libelles: { nature: 'Nature doc GED', etat: 'État', motif: 'Motif rejet', commentaire: 'Libellé' }, choisi: () => setAnnonce(null),
    dire: (champ, lue) => (champ === 'etat' ? etatsGed : champ === 'nature' ? natures : []).find((x) => x.code === lue[champ])?.libelle || undefined,
    cache: (champ) => (champ === 'motif' && modification?.etat !== 'R') || (champ === 'nature' && natures.length === 0) })
  const enRouge = enErreurs(choix)

  const decisionsDuDocument = volet?.genre === 'liaison' && decisionsLues !== null && decisionsLues.numero === s?.document ? decisionsLues.decisions : null
  const { coches: decisionsCochees = [], decoches: decisionsDecochees = [] } = liens
  const dejaLiees = (decisionsDuDocument ?? []).filter((d) => d.ordre !== null).map((d) => d.id)
  const choisies = [...dejaLiees.filter((id) => !decisionsDecochees.includes(id)),
                    ...decisionsCochees.filter((id) => !dejaLiees.includes(id) && decisionsDuDocument?.some((d) => d.id === id))]
  const decisionsPerdues = decisionsDuDocument ? decisionsCochees.filter((id) => !decisionsDuDocument.some((d) => d.id === id)).length : 0
  const cocherDecision = (id: number, coche: boolean) => setLiens(({ coches: c = [], decoches: r = [] }) => {
    const [autresCochees, autresDecochees] = [c.filter((x) => x !== id), r.filter((x) => x !== id)]
    const liee = dejaLiees.includes(id)
    return changesDe<Liens>({ coches: [], decoches: [] }, { coches: coche && !liee ? [...autresCochees, id] : autresCochees,
                                                            decoches: !coche && liee ? [...autresDecochees, id] : autresDecochees })
  })

  const envoiDeDepart: Diffusion = { destinataires: [{ designation: '', adresse: '' }], objet: s?.decision ?? '', texte: '', modele: '', copieConforme: null }
  const courriel: Diffusion = { ...envoiDeDepart, ...diffusion }
  const copieConforme = courriel.copieConforme ?? copies.find((c) => c.parDefaut)?.valeur ?? ''
  const changerCourriel = (champs: Partial<Diffusion>) => setDiffusion((avant) => changesDe(envoiDeDepart, { ...avant, ...champs }))
  const numerosVoulus = volet?.genre === 'diffusion' ? volet.numeros : []
  const numeros = numerosVoulus.filter((n) => docs.some((d) => d.document === n))

  const recu: Depot = { ...DepotVide, ...depot }
  const changerDepot = (champs: Partial<Depot>) => setDepot((avant) => changesDe(DepotVide, { ...avant, ...champs }))

  return (
    <div className="rig-proc__corps" data-saisie-tenue="" ref={rouges.racine}>

      <aside className="rig-criteres rig-panneau">
        <Intitule className="rig-kicker" style={{ marginBottom: 'var(--rig-esp-3)' }}>Documents de la GED</Intitule>

        <label className="rig-saisie-champ">
          <span className="rig-saisie-champ__libelle">Nature du document</span>
          <select className="rig-saisie-champ__saisie" value={critNature} onChange={(e) => setCritNature(e.target.value)}>
            <option value="">Toutes</option>
            {distinctsTries(docs.map((d) => d.nature)).map((n) => <option key={n} value={n}>{n}</option>)}
          </select>
        </label>

        <label className="rig-saisie-champ">
          <span className="rig-saisie-champ__libelle">État</span>
          <select className="rig-saisie-champ__saisie" value={critEtat} onChange={(e) => setCritEtat(e.target.value)}>
            <option value="">Tous</option>
            {etats.map((e) => <option key={e} value={e}>{e}</option>)}
          </select>
        </label>

        <div className="rig-criteres__bloc">
          <Intitule className="rig-kicker">Date de réception</Intitule>
          <div className="rig-criteres__paire">
            <label className="rig-saisie-champ">
              <span className="rig-saisie-champ__libelle">Du</span>
              <input className="rig-saisie-champ__saisie" type="date" value={receptionDebut}
                     onChange={(e) => setReceptionDebut(e.target.value)} />
            </label>
            <label className="rig-saisie-champ">
              <span className="rig-saisie-champ__libelle">Au</span>
              <input className="rig-saisie-champ__saisie" type="date" value={receptionFin}
                     onChange={(e) => setReceptionFin(e.target.value)} />
            </label>
          </div>
        </div>

        <label className="rig-saisie-champ">
          <span className="rig-saisie-champ__libelle">Audience / cabinet</span>
          <input className="rig-saisie-champ__saisie" value={audienceCabinet} onChange={(e) => setAudienceCabinet(e.target.value)} />
        </label>

        <label className="rig-saisie-champ">
          <span className="rig-saisie-champ__libelle">Commentaire</span>
          <input className="rig-saisie-champ__saisie" value={critCommentaire} onChange={(e) => setCritCommentaire(e.target.value)} />
        </label>

        {/* v2 : ult_chb_afficher_minute_non_num et ult_chb_afficher_tout. */}
        <button className={`rig-bascule${minutesNonNumerisees ? ' rig-bascule--actif' : ''}`}
                onClick={() => setMinutesNonNumerisees(!minutesNonNumerisees)}>
          <span className="rig-bascule__temoin"></span>
          <span>Afficher les minutes non numérisées</span>
        </button>

        <button className={`rig-bascule${afficherTout ? ' rig-bascule--actif' : ''}`}
                onClick={() => setAfficherTout(!afficherTout)}>
          <span className="rig-bascule__temoin"></span>
          <span>Afficher tout</span>
        </button>

        <button className={`rig-bascule${sansDecision ? ' rig-bascule--actif' : ''}`}
                onClick={() => setSansDecision(!sansDecision)}>
          <span className="rig-bascule__temoin"></span>
          <span>Non liés à une décision</span>
        </button>

        <div className="rig-criteres__actions">
          <button className="rig-bouton" onClick={() => { if (vue) preparerDepot(s); else setAction('Insérer un document') }}>Insérer un document</button>{' '}
          <button className="rig-bouton rig-bouton--plat"
                  onClick={() => { if (vue && s?.id !== undefined) void preparerLiaison(s); else setAction('Lier à une décision judiciaire') }}>
            Lier à une décision</button>
        </div>
      </aside>

      <ListeModerne etiquette="Décisions judiciaires et documents liés">
        <EnteteListe titre="Décisions judiciaires et documents liés"
                     synthese={<>{trouves.length}{trouves.length > 1 ? ' documents · ' : ' document · '}
                       {!vue && <><b>{brouillons}</b>{brouillons > 1 ? ' brouillons · ' : ' brouillon · '}</>}<b>{lies}</b>{' docs liés'}
                       {action === null ? '' : ' — ' + action}</>}
                     filtre={{ valeur: recherche, changer: setRecherche, indication: 'Aller à une décision…',
                               valider: () => { if (trouves.length === 1) choisir(trouves[0]!) } }} />
        {vue ? <ProvenanceEcran mode={vue.mode} message={vue.message} quoi="Documents" /> : <ProvenanceEcran mode="demo" quoi="Documents" />}

        <CartesChiffrees cartes={[
          { cle: 'etat', titre: 'État', valeur: trouves.length, complement: trouves.length > 1 ? 'documents' : 'document',
            ...(critEtat !== '' ? { choisir: () => setCritEtat(''), indication: 'Tous les états' } : {}),
            segments: etats.map((e) => ({
              cle: e, libelle: e, valeur: parEtat(e), texte: String(parEtat(e)), teinte: TeinteEtat[e] ?? 'gris',
              actif: critEtat === e, choisir: basculer(critEtat, e, setCritEtat),
            })) },
          { cle: 'nature', titre: 'Nature du document', valeur: distinctsTries(trouves.map((d) => d.nature)).length,
            complement: 'natures',
            ...(critNature !== '' ? { choisir: () => setCritNature(''), indication: 'Toutes les natures' } : {}),
            segments: distinctsTries(docs.map((d) => d.nature)).map((n) => ({
              cle: n, libelle: n, valeur: parNature(n), texte: String(parNature(n)), teinte: TeinteNature[n] ?? 'gris',
              actif: critNature === n, choisir: basculer(critNature, n, setCritNature),
            })) },
          { cle: 'sans-decision', titre: 'Non liés à une décision', valeur: nonLies, complement: `sur ${trouves.length}`,
            teinte: 'orange',
            actif: sansDecision, choisir: () => setSansDecision(!sansDecision),
            indication: sansDecision ? 'Tous les documents' : 'Seulement les documents non liés à une décision' },
        ]} />

        <VuesListe vues={vues.map((v) => ({ cle: v.cle, libelle: v.libelle, compte: filtrer(docs, { ...criteres, ...v.criteres }, criteresBase).length }))}
                   active={vueActive}
                   choisir={(cle) => {
                     const v = vues.find((x) => x.cle === cle)
                     if (v) { setCritEtat(v.criteres.critEtat); setSansDecision(v.criteres.sansDecision) }
                   }} />

        <div className="rig-table-cadre">
          <table className="rig-table rig-lm-table">
            <colgroup>
              <col style={{ width: 34 }} /><col style={{ width: 30 }} /><col /><col style={{ width: '13%' }} /><col style={{ width: '15%' }} />
              <col style={{ width: '13%' }} /><col style={{ width: '10%' }} /><col style={{ width: '13%' }} /><col style={{ width: 34 }} />
            </colgroup>
            <thead>
              <tr>
                <EnteteCase etat={selectionLot.etat} basculer={selectionLot.basculerToutes} desactive={trouves.length === 0} />
                <th aria-label="Déplier"></th>
                <th>Décision judiciaire</th>
                <th>Instance</th>
                <th>Nature du document</th>
                <th>Date décision</th>
                <th className="rig-lm-droite">Docs liés</th>
                <th>État</th>
                <th aria-label="Actions"></th>
              </tr>
            </thead>
            <tbody>
              {trouves.map((doc) => {
                const cle = cleDoc(doc)
                const estOuverte = ouverte === cle
                const actions: ActionLigne[] = [
                  { libelle: 'Afficher le document', fort: true, agir: () => { choisir(doc); void afficher(doc) } },
                  { libelle: 'Imprimer', agir: () => agirSur(doc, 'Imprimer') },
                  { libelle: 'Envoyer par e-mail', agir: () => { if (doc.id === undefined) agirSur(doc, 'Envoyer par e-mail'); else { choisir(doc); preparerDiffusion(doc) } } },
                  { libelle: 'Envoyer par courrier', agir: () => agirSur(doc, 'Envoyer par courrier') },
                  { libelle: 'Historique', agir: () => voirHistorique(doc) },
                ]
                return (
                  <Fragment key={cle}>
                  <tr className={estOuverte ? 'rig-lm-ouverte' : undefined} onClick={() => choisir(doc)}>
                    <CelluleCase cochee={selectionLot.estCochee(cle)} basculer={(plage) => selectionLot.basculer(cle, plage)}
                                 libelle={`Cocher le document ${doc.decision} · ${doc.instance}`} />
                    <CelluleChevron ouverte={estOuverte} basculer={() => setOuverte(estOuverte ? null : cle)} />
                    <td title={doc.decision}>{doc.decision}</td>
                    <td className="rig-table__mono">{doc.instance}</td>
                    <td title={doc.nature}><Pastille teinte={TeinteNature[doc.nature] ?? 'gris'}>{doc.nature}</Pastille></td>
                    <td className="rig-table__mono">{doc.dateDecision ? dateCourte(doc.dateDecision) : ''}</td>
                    <td className="rig-lm-droite">{doc.nbLies}</td>
                    <td title={doc.etat}><PointEtat teinte={teinteStatut(doc.statut)}>{doc.etat}</PointEtat></td>
                    <td className="rig-lm-cellule-menu">
                      <MenuLigne libelle={`Actions du document ${doc.instance}`} actions={[
                        ...actions,
                        { libelle: estOuverte ? 'Replier la ligne' : 'Déplier la ligne', agir: () => setOuverte(estOuverte ? null : cle) },
                      ]} />
                    </td>
                  </tr>
                  {estOuverte && (
                    <LigneDetail nom={doc.decision} precisions={doc.instance} fermer={() => setOuverte(null)}
                                 colonnes={NbColonnes} actions={actions} champs={doc.id === undefined ? [
                      { libelle: 'Numéro minute', valeur: doc.minute },
                      { libelle: 'Date prévue de la décision', valeur: dateCourte(doc.datePrevue) },
                      { libelle: 'Dossier', valeur: doc.dossier },
                    ] : [
                      { libelle: 'Entité', valeur: `${doc.typeEntite ?? ''} ${doc.instance}`.trim() },
                      { libelle: 'Date de réception', valeur: doc.reception ? dateCourte(doc.reception) : '' },
                      { libelle: 'Date prévue de la décision', valeur: doc.datePrevue ? dateCourte(doc.datePrevue) : '' },
                      { libelle: 'Commentaire', valeur: doc.commentaire ?? '' },
                      ...(doc.motifRejet ? [{ libelle: 'Motif du rejet', valeur: doc.motifRejet }] : []),
                    ]} />
                  )}
                  </Fragment>
                )
              })}
              {trouves.length === 0 && (
                <tr><td colSpan={NbColonnes} className="rig-table__vide">Aucun document ne répond à ces filtres.</td></tr>
              )}
            </tbody>
          </table>
        </div>

        {s && (
          <div className="rig-criteres__bloc" style={{ padding: 'var(--rig-esp-3)' }}>
            <Mosaique>
              <Bloc titre={`${s.decision} — ${s.id === undefined ? `minute ${s.minute}` : `${s.typeEntite ?? ''} ${s.instance}`.trim()}`} teinte="bleu" sujet="Document" large>
                <div className="rig-criteres__actions">
                  <button className="rig-bouton" onClick={() => void afficher(s)}>Afficher le document</button>{' '}
                  <button className="rig-bouton rig-bouton--plat" onClick={() => setAction('Imprimer')}>Imprimer</button>{' '}
                  <button className="rig-bouton rig-bouton--plat"
                          onClick={() => { if (s.id === undefined) setAction('Envoyer par e-mail'); else preparerDiffusion(s) }}>Envoyer par e-mail</button>{' '}
                  {s.id !== undefined && (
                    <><button className="rig-bouton rig-bouton--plat" onClick={() => void preparerLiaison(s)}>Lier à une décision</button>{' '}</>
                  )}
                  <button className="rig-bouton rig-bouton--plat" onClick={() => setAction('Envoyer par courrier')}>Envoyer par courrier</button>{' '}
                  <button className="rig-bouton rig-bouton--plat" onClick={() => setHistorique(!historique)}>Historique</button>
                  {s.id !== undefined && etatsGed.length > 0 && (
                    <>{' '}<button className="rig-bouton rig-bouton--plat"
                      onClick={() => { setAnnonce(null); setEnModification(true) }}>
                      Modifier le document</button></>
                  )}
                </div>
              </Bloc>
              {modification !== null && (
                <Bloc titre="Modifier le document" teinte="orange" large>
                  <AvisCroises choix={choix} />
                  <ZoneSaisir titre="Modifier le document" nombre={(modification.etat === 'R' ? 3 : 2) + (natures.length > 0 ? 1 : 0)}>
                    {natures.length > 0 && (
                      <ChampTenu libelle="Nature doc GED" erreur={enRouge.nature}>{(controle) => (
                        <select {...controle} value={modification.nature} onChange={(e) => changerModif({ nature: e.target.value })}>
                          {modification.nature !== '' && !natures.some((n) => n.code === modification.nature) && <option value={modification.nature}>{modification.nature}</option>}
                          {modification.nature === '' && <option value="">(aucune)</option>}
                          {natures.map((n) => <option key={n.code} value={n.code}>{n.libelle || n.code}</option>)}
                        </select>
                      )}</ChampTenu>
                    )}
                    <ChampTenu libelle="État" erreur={enRouge.etat}>{(controle) => (
                      <select {...controle} value={modification.etat} onChange={(e) => changerModif({ etat: e.target.value })}>
                        {!etatsGed.some((e) => e.code === modification.etat) && <option value={modification.etat}>{modification.etat}</option>}
                        {etatsGed.map((e) => <option key={e.code} value={e.code}>{e.libelle || e.code}</option>)}
                      </select>
                    )}</ChampTenu>
                    {modification.etat === 'R' && (
                      <ChampTenu libelle="Motif rejet" erreur={enRouge.motif}>{(controle) => (
                        <input {...controle} maxLength={1000} value={modification.motif} onChange={(e) => changerModif({ motif: e.target.value })} />
                      )}</ChampTenu>
                    )}
                    <ChampTenu libelle="Libellé" pleine erreur={enRouge.commentaire}>{(controle) => (
                      <input {...controle} maxLength={1000} value={modification.commentaire} onChange={(e) => changerModif({ commentaire: e.target.value })} />
                    )}</ChampTenu>
                  </ZoneSaisir>
                  <div className="rig-criteres__actions">
                    <button className="rig-bouton rig-bouton--fort" disabled={envoi} onClick={() => void enregistrerDocument(s.id!, modification)}>Enregistrer</button>{' '}
                    <button className="rig-bouton rig-bouton--plat" onClick={fermerModification}>Annuler</button>
                  </div>
                </Bloc>
              )}
              {decisionsDuDocument !== null && (
                <Bloc titre="Lier à une décision judiciaire" teinte="violet" large>
                  <ZoneSaisir titre="Décisions de l'affaire" nombre={decisionsDuDocument.length}>
                    {decisionsDuDocument.map((d) => (
                      <label key={d.id} className="rig-saisie-champ rig-saisie-champ--pleine">
                        <span className="rig-saisie-champ__libelle">{`${d.role} — ${d.libelle}${d.date ? ' du ' + dateCourte(d.date.slice(0, 10)) : ''}`}</span>
                        <input type="checkbox" checked={choisies.includes(d.id)}
                               onChange={(e) => cocherDecision(d.id, e.target.checked)} />
                      </label>
                    ))}
                  </ZoneSaisir>
                  {decisionsPerdues > 0 && (
                    <p className="rig-eg-note" role="note">{decisionsPerdues > 1 ? `${decisionsPerdues} décisions que vous aviez cochées ne sont plus` : '1 décision que vous aviez cochée n’est plus'} dans cette affaire : rien n’y sera lié.</p>
                  )}
                  <div className="rig-criteres__actions">
                    <button className="rig-bouton rig-bouton--fort" disabled={envoi}
                            onClick={() => void jouer('EcranGedJud.Lier', s.document, choisies).then((fait) => { if (fait) { setLiens({}); montrerVolet(s, null) } })}>Enregistrer</button>{' '}
                    <button className="rig-bouton rig-bouton--plat" onClick={() => { setLiens({}); montrerVolet(s, null) }}>Annuler</button>
                  </div>
                </Bloc>
              )}
              {volet?.genre === 'diffusion' && horsGed(s) === null && (
                <Bloc titre={`Envoyer par e-mail — ${numeros.length} document${numeros.length > 1 ? 's' : ''}`} teinte="cyan" large>
                  {numeros.length < numerosVoulus.length && (
                    <p className="rig-eg-note" role="note">{numerosVoulus.length - numeros.length > 1 ? `${numerosVoulus.length - numeros.length} documents à envoyer ne sont plus` : '1 document à envoyer n’est plus'} dans la GED : {numerosVoulus.length - numeros.length > 1 ? 'ils ne partiront pas' : 'il ne partira pas'}.</p>
                  )}
                  <ZoneSaisir titre="Destinataires" nombre={courriel.destinataires.length * 2 + 3}>
                    <label className="rig-saisie-champ rig-saisie-champ--pleine">
                      <span className="rig-saisie-champ__libelle">Modèle de courriel</span>
                      <select className="rig-saisie-champ__saisie" value={courriel.modele}
                              onChange={(e) => {
                                const m = modeles.find((x) => x.type === e.target.value)
                                changerCourriel({ modele: e.target.value, ...(m ? { objet: m.sujet, texte: m.corps } : {}) })
                              }}>
                        <option value="">Choisir un modèle</option>
                        {modeles.map((m) => <option key={m.type} value={m.type}>{m.libelle}</option>)}
                      </select>
                    </label>
                    {copies.length > 0 && (
                      <label className="rig-saisie-champ rig-saisie-champ--pleine">
                        <span className="rig-saisie-champ__libelle">Type de copie conforme</span>
                        <select className="rig-saisie-champ__saisie" value={copieConforme} onChange={(e) => changerCourriel({ copieConforme: e.target.value })}>
                          <option value="">Aucune : le document tel quel</option>
                          {copies.map((c) => <option key={c.valeur} value={c.valeur}>{c.libelle || c.valeur}</option>)}
                        </select>
                      </label>
                    )}
                    {proposes.length > 0 && (
                      <label className="rig-saisie-champ rig-saisie-champ--pleine">
                        <span className="rig-saisie-champ__libelle">Ajouter un destinataire connu</span>
                        <select className="rig-saisie-champ__saisie" value=""
                                onChange={(e) => {
                                  const p = proposes[Number(e.target.value)]
                                  if (!p) return
                                  // Une liste de diffusion porte plusieurs adresses : une ligne pour chacune, comme les mails separes par « ; » de RIG v2.
                                  const lignes = p.adresse.split(';').map((a) => a.trim()).filter((a) => a !== '').map((adresse) => ({ designation: p.designation, adresse }))
                                  const gardes = courriel.destinataires.filter((d) => d.designation.trim() !== '' || d.adresse.trim() !== '')
                                  changerCourriel({ destinataires: [...gardes, ...lignes.filter((l) => !gardes.some((d) => d.adresse.trim() === l.adresse))] })
                                }}>
                          <option value="" disabled>Choisir dans l’affaire, une liste ou le greffe</option>
                          {[...new Set(proposes.map((p) => p.groupe))].map((g) => (
                            <optgroup key={g} label={g}>
                              {proposes.map((p, i) => p.groupe === g && <option key={i} value={i}>{`${p.designation} — ${p.adresse}`}</option>)}
                            </optgroup>
                          ))}
                        </select>
                      </label>
                    )}
                    {courriel.destinataires.map((d, i) => (
                      <Fragment key={i}>
                        <label className="rig-saisie-champ">
                          <span className="rig-saisie-champ__libelle">{`Destinataire ${i + 1}`}</span>
                          <input className="rig-saisie-champ__saisie" value={d.designation}
                                 onChange={(e) => changerCourriel({ destinataires: courriel.destinataires.map((x, j) => j === i ? { ...x, designation: e.target.value } : x) })} />
                        </label>
                        <label className="rig-saisie-champ">
                          <span className="rig-saisie-champ__libelle">{`Adresse mail ${i + 1}`}</span>
                          <input className="rig-saisie-champ__saisie" type="email" value={d.adresse}
                                 onChange={(e) => changerCourriel({ destinataires: courriel.destinataires.map((x, j) => j === i ? { ...x, adresse: e.target.value } : x) })} />
                        </label>
                      </Fragment>
                    ))}
                    <label className="rig-saisie-champ rig-saisie-champ--pleine">
                      <span className="rig-saisie-champ__libelle">Objet</span>
                      <input className="rig-saisie-champ__saisie" value={courriel.objet} onChange={(e) => changerCourriel({ objet: e.target.value })} />
                    </label>
                    <label className="rig-saisie-champ rig-saisie-champ--pleine">
                      <span className="rig-saisie-champ__libelle">Texte</span>
                      <textarea className="rig-saisie-champ__saisie" rows={3} value={courriel.texte} onChange={(e) => changerCourriel({ texte: e.target.value })} />
                    </label>
                  </ZoneSaisir>
                  <div className="rig-criteres__actions">
                    <button className="rig-bouton rig-bouton--plat"
                            onClick={() => changerCourriel({ destinataires: [...courriel.destinataires, { designation: '', adresse: '' }] })}>Ajouter un destinataire</button>{' '}
                    <button className="rig-bouton rig-bouton--fort" disabled={envoi}
                            onClick={() => void jouer('EcranGedJud.Diffuser', numeros, courriel.destinataires.filter((d) => d.designation.trim() !== '' || d.adresse.trim() !== ''),
                                                      courriel.objet, courriel.texte, courriel.modele, copieConforme).then((fait) => { if (fait) { setDiffusion({}); montrerVolet(s, null) } })}>Envoyer</button>{' '}
                    <button className="rig-bouton rig-bouton--plat" onClick={() => { setDiffusion({}); montrerVolet(s, null) }}>Annuler</button>
                  </div>
                </Bloc>
              )}
              {volet?.genre === 'depot' && (
                <Bloc titre={`Insérer un document — ${`${s.typeEntite ?? ''} ${s.instance}`.trim()}`} teinte="orange" large>
                  <ZoneSaisir titre="Document reçu" nombre={natures.length > 0 ? 3 : 2}>
                    <label className="rig-saisie-champ rig-saisie-champ--pleine">
                      <span className="rig-saisie-champ__libelle">Fichier (PDF, JPG, PNG, TIFF)</span>
                      <input className="rig-saisie-champ__saisie" type="file" accept=".pdf,.jpg,.jpeg,.png,.tif,.tiff"
                             onChange={(e) => {
                               const f = e.target.files?.[0]
                               if (!f) return
                               void lireEnBase64(f).then((contenu) => setDepot((avant) => ({ ...avant, nom: f.name, contenu, libelle: avant.libelle || f.name.replace(/\.[^.]*$/, '') })))
                             }} />
                    </label>
                    <label className="rig-saisie-champ">
                      <span className="rig-saisie-champ__libelle">Libellé</span>
                      <input className="rig-saisie-champ__saisie" maxLength={200} value={recu.libelle} onChange={(e) => changerDepot({ libelle: e.target.value })} />
                    </label>
                    {natures.length > 0 && (
                      <label className="rig-saisie-champ">
                        <span className="rig-saisie-champ__libelle">Nature doc GED</span>
                        <select className="rig-saisie-champ__saisie" value={recu.nature} onChange={(e) => changerDepot({ nature: e.target.value })}>
                          <option value="">Celle du greffe par défaut</option>
                          {recu.nature !== '' && !natures.some((n) => n.code === recu.nature) && <option value={recu.nature}>{recu.nature} (n’est plus proposée)</option>}
                          {natures.map((n) => <option key={n.code} value={n.code}>{n.libelle || n.code}</option>)}
                        </select>
                      </label>
                    )}
                  </ZoneSaisir>
                  <div className="rig-criteres__actions">
                    <button className="rig-bouton rig-bouton--fort" disabled={envoi || recu.contenu === ''}
                            onClick={() => void jouer('EcranGedJud.Deposer', s.codeTypeEntite, s.idEntite, recu.nom, recu.contenu, recu.libelle, recu.nature)
                                            .then((fait) => { if (fait) { setDepot({}); montrerVolet(s, null) } })}>Ranger</button>{' '}
                    <button className="rig-bouton rig-bouton--plat" onClick={() => { setDepot({}); montrerVolet(s, null) }}>Annuler</button>
                  </div>
                </Bloc>
              )}
              {historique && (
                <Bloc titre="Historique" teinte="ardoise" large>
                  {s.historiques.length > 0
                    ? <ul className="rig-historique__liste">{s.historiques.map((h, i) => <li key={i}>{h}</li>)}</ul>
                    : <p className="rig-nonmaq__texte">L'historique de ce document n'est pas encore relu dans la base de l'ancien RIG.</p>}
                </Bloc>
              )}
            </Mosaique>
            {volet !== null && volet.genre !== 'depot' && horsGed(s) !== null && <p className="rig-eg-note" role="note">{horsGed(s)}</p>}
            <Annonce texte={annonce} />
          </div>
        )}

        {!s && <Annonce texte={annonce} />}
        {disparu && <p className="rig-eg-note" role="note">Le document que vous traitiez n’est plus dans la liste. Votre saisie n’est reportée sur aucun autre : « Repartir à vide » l’efface.</p>}
        {ouvert && (
          <section aria-label="Visionneuse" style={{ height: 'min(70vh, 640px)', minHeight: 320, marginTop: 'var(--rig-esp-3)' }}>
            <VisionneuseDocument document={ouvert} enCours={envoi} fermer={() => setOuvert(null)}
                                 pivoter={() => setAnnonce({ refus: "Une page se fait pivoter depuis « Documents produits » : la GED garde le document tel qu'il a été rangé." })} />
          </section>
        )}

        <PiedListe>
          <span><b>{trouves.length}</b>{trouves.length > 1 ? ' documents affichés' : ' document affiché'}</span>
          <span>Docs liés <b>{lies}</b></span>
          <span>Non liés à une décision <b>{nonLies}</b></span>
        </PiedListe>
        <BarreSelection nombre={coches.length} vider={selectionLot.vider} actions={actionsExportCopie({
          fichier: 'documents-ged-selection.csv',
          entetes: ['Décision judiciaire', 'Numéro minute', 'Instance', 'Nature du document', 'Date décision', 'Date prévue', 'Docs liés', 'État', 'Dossier'],
          lignes: () => coches.map((doc) => [doc.decision, doc.minute, doc.instance, doc.nature, doc.dateDecision ? dateCourte(doc.dateDecision) : '',
                                             doc.datePrevue ? dateCourte(doc.datePrevue) : '', String(doc.nbLies), doc.etat, doc.dossier]),
        })} />
      </ListeModerne>
    </div>
  )
}
