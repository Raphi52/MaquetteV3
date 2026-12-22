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

import { Fragment, useEffect, useState } from 'react'
import { useBrouillon } from '../brouillons'
import { appeler } from '../pont'
import { contientSansCasse, dateCourte, distinctsTries, estBlanc } from '../criteres'
import { ProvenanceEcran, type ModeLecture } from '../provenance'
import { Annonce, ZoneSaisir, type CompteRendu, type ResultatGesteVue } from './formes/commun'
import {
  BarreSelection, CartesChiffrees, CelluleCase, CelluleChevron, EnteteCase, EnteteListe, LigneDetail, ListeModerne, MenuLigne, Pastille,
  PiedListe, PointEtat, VuesListe, actionsExportCopie, teinteStatut, useSelectionListe, type ActionLigne, type Teinte,
} from '../composants/ListeModerne'
import type { ContexteDossierVue } from '../plan/types'
import { VisionneuseDocument, type DocumentVisionneuse } from '../plan/Visionneuse'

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
  { decision: 'Jugement d\'ouverture', minute: '2026/0412', instance: '2026J00121', nature: 'Jugement', dateDecision: '2026-03-06', datePrevue: '2026-03-05', nbLies: 4, etat: 'Notifie', statut: 'ok', dossier: '2024B00318', historiques: ['06/03/2026 — signe par le president', '07/03/2026 — notifie au mandataire'] },
  { decision: 'Ordonnance de designation', minute: '2026/0518', instance: '2026J00134', nature: 'Ordonnance', dateDecision: '2026-06-02', datePrevue: '2026-06-01', nbLies: 2, etat: 'Signe', statut: 'action', dossier: '2024B00407', historiques: ['02/06/2026 — signe par le juge-commissaire'] },
  { decision: 'Jugement de cloture', minute: '', instance: '2025J00088', nature: 'Jugement', dateDecision: null, datePrevue: '2026-09-20', nbLies: 0, etat: 'Brouillon', statut: 'attente', dossier: '2023B01120', historiques: ['01/09/2026 — projet cree'] },
  { decision: 'Copie conforme', minute: '2024/1188', instance: '2024J00507', nature: 'Copie', dateDecision: '2024-11-08', datePrevue: '2024-11-08', nbLies: 1, etat: 'Notifie', statut: 'ok', dossier: '2025B00044', historiques: ['08/11/2024 — copie delivree'] },
]

/** La modification d'un document, a ses valeurs de la base. */
const modificationDe = (doc: DocGed) => ({
  id: doc.id!, etat: doc.codeEtat ?? '', motif: doc.motifRejet ?? '', commentaire: doc.commentaire ?? '', nature: doc.codeNature ?? '',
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
  { cle: 'signes', libelle: 'Signes', criteres: { ...SansEtat, critEtat: 'Signe' } },
  { cle: 'notifies', libelle: 'Notifies', criteres: { ...SansEtat, critEtat: 'Notifie' } },
  { cle: 'sans-decision', libelle: 'Non lies a une decision', criteres: { ...SansEtat, sansDecision: true } },
]

/** Les vues d'un document de la base : une par etat de RIG v2 lu, et « Non lies a une decision ». */
const vuesDeLaBase = (etats: string[]): VueDocuments[] => [
  { cle: 'tous', libelle: 'Tous', criteres: SansEtat },
  ...etats.map((e) => ({ cle: 'etat-' + e, libelle: e, criteres: { ...SansEtat, critEtat: e } })),
  { cle: 'sans-decision', libelle: 'Non lies a une decision', criteres: { ...SansEtat, sansDecision: true } },
]

/** Les etats du critere, dans son ordre. Le point d'etat d'une ligne suit le statut du document (teinteStatut du socle). */
const Etats = ['Brouillon', 'Signe', 'Notifie']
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
        setSelection((avant) => avant === null ? null : v.lignes.find((l) => l.id !== undefined && l.id === avant.id) ?? avant)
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
  const [selection, setSelection] = useState<DocGed | null>(null)
  // Chaque document garde la modification commencee quand l'agent passe a un autre.
  const [modif, setModif] = useBrouillon<ReturnType<typeof modificationDe> | null>(`document ${selection?.id ?? ''}`, null, {
    commence: (m) => m !== null && selection !== null && JSON.stringify(m) !== JSON.stringify(modificationDe(selection)),
    pasEncoreGarde: true,
  })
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
  const [liaison, setLiaison] = useState<{ numero: string; decisions: DecisionGedVue[]; choisies: number[] } | null>(null)
  const [diffusion, setDiffusion] = useState<{ numeros: string[]; destinataires: DestinataireSaisi[]; objet: string; texte: string; modele: string } | null>(null)
  // Les modeles de courriel du greffe (RIG v2 : ult_cbb_modele_mail) : choisi, un modele remplit l'objet et le texte et donne l'expediteur.
  const [modeles, setModeles] = useState<{ type: string; libelle: string; sujet: string; corps: string }[]>([])
  const [depot, setDepot] = useState<{ typeEntite: string; idEntite: number; affaire: string; nom: string; contenu: string; libelle: string; nature: string } | null>(null)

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

  /** « Lier a une decision » : les decisions de l'affaire du document, celles deja liees cochees. */
  async function preparerLiaison(doc: DocGed) {
    setAnnonce(null); setDiffusion(null); setDepot(null)
    const motif = horsGed(doc)
    if (motif) { setAnnonce({ refus: motif }); return }
    try {
      const v = await appeler<VueDecisionsGed>('EcranGedJud.Decisions', doc.document)
      if (!v.decisions) { setAnnonce({ refus: v.message ?? 'Les décisions ne se lisent pas.' }); return }
      if (v.decisions.motif) { setLiaison(null); setAnnonce({ refus: v.decisions.motif }); return }
      setLiaison({ numero: v.decisions.numero, decisions: v.decisions.decisions,
                   choisies: v.decisions.decisions.filter((d) => d.ordre !== null).map((d) => d.id) })
    } catch {
      setAnnonce({ refus: "Le pont n'a pas répondu : les décisions ne se lisent pas." })
    }
  }

  /** « Envoyer par e-mail » : le document choisi et les documents coches ranges, a des destinataires saisis. */
  function preparerDiffusion(doc: DocGed) {
    setAnnonce(null); setLiaison(null); setDepot(null)
    const motif = horsGed(doc)
    if (motif) { setAnnonce({ refus: motif }); return }
    const numeros = [...new Set([doc.document!, ...coches.filter((c) => c.document).map((c) => c.document!)])]
    setDiffusion({ numeros, destinataires: [{ designation: '', adresse: '' }], objet: doc.decision, texte: '', modele: '' })
    void appeler<{ modeles: { type: string; libelle: string; sujet: string; corps: string }[] }>('EcranGedJud.Modeles')
      .then((v) => setModeles(v.modeles ?? []))
      .catch(() => setModeles([]))
  }

  /** « Inserer un document » : un fichier recu, range dans la GED de l'affaire du document choisi. */
  function preparerDepot(doc: DocGed | null) {
    setAnnonce(null); setLiaison(null); setDiffusion(null)
    if (!doc || doc.id === undefined || !doc.codeTypeEntite || doc.idEntite == null) {
      setAnnonce({ refus: "Choisissez d'abord un document de l'affaire : le fichier reçu se range dans la GED de son affaire." })
      return
    }
    setDepot({ typeEntite: doc.codeTypeEntite, idEntite: doc.idEntite, affaire: `${doc.typeEntite ?? ''} ${doc.instance}`.trim(), nom: '', contenu: '',
               libelle: '', nature: '' })
  }

  async function enregistrerDocument() {
    if (!modif) return
    setEnvoi(true)
    try {
      const r = await appeler<ResultatGesteVue>('EcranGedJud.Modifier', modif.id, modif.etat, modif.motif, modif.commentaire, modif.nature)
      setAnnonce(r.fait || r.sansEcrivain ? r.message : { refus: r.message })
      if (r.fait) { setModif(null); setRelecture((n) => n + 1) }
    } catch {
      setAnnonce({ refus: "Le pont n'a pas répondu : rien n'est enregistré." })
    } finally {
      setEnvoi(false)
    }
  }
  const docs = vue ? vue.lignes : Docs
  const etats = vue ? etatsDeLaBase(docs) : Etats
  const vues = vue ? vuesDeLaBase(etats) : VuesDocuments

  // Criteres de OPE_RECHERCHE_DOC (RIG v2).
  const [receptionDebut, setReceptionDebut] = useState('')
  const [receptionFin, setReceptionFin] = useState('')
  const [audienceCabinet, setAudienceCabinet] = useState('')
  const [critCommentaire, setCritCommentaire] = useState('')
  const [minutesNonNumerisees, setMinutesNonNumerisees] = useState(false)
  const [afficherTout, setAfficherTout] = useState(false)

  // « Aller a une decision… » de la tete (l'ancien critere « Instance / decision ») : ouvert depuis une affaire,
  // ses documents y sont cherches par son numero.
  const [recherche, setRecherche] = useState(dossier?.numero ?? '')
  const [critNature, setCritNature] = useState('')
  const [critEtat, setCritEtat] = useState('')
  const [sansDecision, setSansDecision] = useState(false)
  const [historique, setHistorique] = useState(false)
  const [action, setAction] = useState<string | null>(null)
  // La ligne depliee par son chevron (une a la fois).
  const [ouverte, setOuverte] = useState<string | null>(null)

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
    setSelection(doc)
    setHistorique(true)
  }

  /** Une action de ligne (Imprimer, Envoyer…) vise SON document : il devient le document choisi, comme au clic. */
  function agirSur(doc: DocGed, libelle: string) {
    setSelection(doc)
    setAction(libelle)
  }

  const s = selection

  return (
    <div className="rig-proc__corps">

      <aside className="rig-criteres rig-panneau">
        <div className="rig-kicker" style={{ marginBottom: 'var(--rig-esp-3)' }}>Documents de la GED</div>

        <label className="rig-saisie-champ">
          <span className="rig-saisie-champ__libelle">Nature du document</span>
          <select className="rig-saisie-champ__saisie" value={critNature} onChange={(e) => setCritNature(e.target.value)}>
            <option value="">Toutes</option>
            {distinctsTries(docs.map((d) => d.nature)).map((n) => <option key={n} value={n}>{n}</option>)}
          </select>
        </label>

        <label className="rig-saisie-champ">
          <span className="rig-saisie-champ__libelle">Etat</span>
          <select className="rig-saisie-champ__saisie" value={critEtat} onChange={(e) => setCritEtat(e.target.value)}>
            <option value="">Tous</option>
            {etats.map((e) => <option key={e} value={e}>{e}</option>)}
          </select>
        </label>

        <div className="rig-criteres__bloc">
          <div className="rig-kicker">Date de reception</div>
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
          <span>Afficher les minutes non numerisees</span>
        </button>

        <button className={`rig-bascule${afficherTout ? ' rig-bascule--actif' : ''}`}
                onClick={() => setAfficherTout(!afficherTout)}>
          <span className="rig-bascule__temoin"></span>
          <span>Afficher tout</span>
        </button>

        <button className={`rig-bascule${sansDecision ? ' rig-bascule--actif' : ''}`}
                onClick={() => setSansDecision(!sansDecision)}>
          <span className="rig-bascule__temoin"></span>
          <span>Non lies a une decision</span>
        </button>

        <div className="rig-criteres__actions">
          <button className="rig-bouton" onClick={() => { if (vue) preparerDepot(selection); else setAction('Inserer un document') }}>Inserer un document</button>{' '}
          <button className="rig-bouton rig-bouton--plat"
                  onClick={() => { if (vue && selection?.id !== undefined) void preparerLiaison(selection); else setAction('Lier a une decision judiciaire') }}>
            Lier a une decision</button>
        </div>
      </aside>

      <ListeModerne etiquette="Decisions judiciaires et documents lies">
        <EnteteListe titre="Decisions judiciaires et documents lies"
                     synthese={<>{trouves.length}{trouves.length > 1 ? ' documents · ' : ' document · '}
                       {!vue && <><b>{brouillons}</b>{brouillons > 1 ? ' brouillons · ' : ' brouillon · '}</>}<b>{lies}</b>{' docs lies'}
                       {action === null ? '' : ' — ' + action}</>}
                     filtre={{ valeur: recherche, changer: setRecherche, indication: 'Aller a une decision…',
                               valider: () => { if (trouves.length === 1) setSelection(trouves[0]!) } }} />
        {vue ? <ProvenanceEcran mode={vue.mode} message={vue.message} quoi="Documents" /> : <ProvenanceEcran mode="demo" quoi="Documents" />}

        <CartesChiffrees cartes={[
          { cle: 'etat', titre: 'Etat', valeur: trouves.length, complement: trouves.length > 1 ? 'documents' : 'document',
            ...(critEtat !== '' ? { choisir: () => setCritEtat(''), indication: 'Tous les etats' } : {}),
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
          { cle: 'sans-decision', titre: 'Non lies a une decision', valeur: nonLies, complement: `sur ${trouves.length}`,
            teinte: 'orange',
            actif: sansDecision, choisir: () => setSansDecision(!sansDecision),
            indication: sansDecision ? 'Tous les documents' : 'Seulement les documents non lies a une decision' },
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
                <th aria-label="Deplier"></th>
                <th>Decision judiciaire</th>
                <th>Instance</th>
                <th>Nature du document</th>
                <th>Date Decision</th>
                <th className="rig-lm-droite">Docs lies</th>
                <th>Etat</th>
                <th aria-label="Actions"></th>
              </tr>
            </thead>
            <tbody>
              {trouves.map((doc) => {
                const cle = cleDoc(doc)
                const estOuverte = ouverte === cle
                const actions: ActionLigne[] = [
                  { libelle: 'Afficher le document', fort: true, agir: () => { setSelection(doc); void afficher(doc) } },
                  { libelle: 'Imprimer', agir: () => agirSur(doc, 'Imprimer') },
                  { libelle: 'Envoyer par e-mail', agir: () => { if (doc.id === undefined) agirSur(doc, 'Envoyer par e-mail'); else { setSelection(doc); preparerDiffusion(doc) } } },
                  { libelle: 'Envoyer par courrier', agir: () => agirSur(doc, 'Envoyer par courrier') },
                  { libelle: 'Historique', agir: () => voirHistorique(doc) },
                ]
                return (
                  <Fragment key={cle}>
                  <tr className={estOuverte ? 'rig-lm-ouverte' : undefined} onClick={() => setSelection(doc)}>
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
                        { libelle: estOuverte ? 'Replier la ligne' : 'Deplier la ligne', agir: () => setOuverte(estOuverte ? null : cle) },
                      ]} />
                    </td>
                  </tr>
                  {estOuverte && (
                    <LigneDetail nom={doc.decision} precisions={doc.instance} fermer={() => setOuverte(null)}
                                 colonnes={NbColonnes} actions={actions} champs={doc.id === undefined ? [
                      { libelle: 'Numero minute', valeur: doc.minute },
                      { libelle: 'Date prevue de la decision', valeur: dateCourte(doc.datePrevue) },
                      { libelle: 'Dossier', valeur: doc.dossier },
                    ] : [
                      { libelle: 'Entite', valeur: `${doc.typeEntite ?? ''} ${doc.instance}`.trim() },
                      { libelle: 'Date de reception', valeur: doc.reception ? dateCourte(doc.reception) : '' },
                      { libelle: 'Date prevue de la decision', valeur: doc.datePrevue ? dateCourte(doc.datePrevue) : '' },
                      { libelle: 'Commentaire', valeur: doc.commentaire ?? '' },
                      ...(doc.motifRejet ? [{ libelle: 'Motif du rejet', valeur: doc.motifRejet }] : []),
                    ]} />
                  )}
                  </Fragment>
                )
              })}
              {trouves.length === 0 && (
                <tr><td colSpan={NbColonnes} className="rig-table__vide">Aucun document ne repond a ces filtres.</td></tr>
              )}
            </tbody>
          </table>
        </div>

        {s && (
          <div className="rig-criteres__bloc" style={{ padding: 'var(--rig-esp-3)' }}>
            <div className="rig-kicker">{s.decision} — {s.id === undefined ? `minute ${s.minute}` : `${s.typeEntite ?? ''} ${s.instance}`.trim()}</div>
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
                  onClick={() => { setAnnonce(null); setModif(modificationDe(s)) }}>
                  Modifier le document</button></>
              )}
            </div>
            {modif !== null && modif.id === s.id && (
              <div className="rig-criteres__bloc" data-saisie-tenue="">
                <div className="rig-kicker">Modifier le document</div>
                <ZoneSaisir titre="Modifier le document" nombre={(modif.etat === 'R' ? 3 : 2) + (natures.length > 0 ? 1 : 0)}>
                  {natures.length > 0 && (
                    <label className="rig-saisie-champ">
                      <span className="rig-saisie-champ__libelle">Nature doc GED</span>
                      <select className="rig-saisie-champ__saisie" value={modif.nature} onChange={(e) => setModif({ ...modif, nature: e.target.value })}>
                        {modif.nature !== '' && !natures.some((n) => n.code === modif.nature) && <option value={modif.nature}>{modif.nature}</option>}
                        {modif.nature === '' && <option value="">(aucune)</option>}
                        {natures.map((n) => <option key={n.code} value={n.code}>{n.libelle || n.code}</option>)}
                      </select>
                    </label>
                  )}
                  <label className="rig-saisie-champ">
                    <span className="rig-saisie-champ__libelle">Etat</span>
                    <select className="rig-saisie-champ__saisie" value={modif.etat} onChange={(e) => setModif({ ...modif, etat: e.target.value })}>
                      {etatsGed.map((e) => <option key={e.code} value={e.code}>{e.libelle || e.code}</option>)}
                    </select>
                  </label>
                  {modif.etat === 'R' && (
                    <label className="rig-saisie-champ">
                      <span className="rig-saisie-champ__libelle">Motif rejet</span>
                      <input className="rig-saisie-champ__saisie" maxLength={1000} value={modif.motif}
                             onChange={(e) => setModif({ ...modif, motif: e.target.value })} />
                    </label>
                  )}
                  <label className="rig-saisie-champ rig-saisie-champ--pleine">
                    <span className="rig-saisie-champ__libelle">Libellé</span>
                    <input className="rig-saisie-champ__saisie" maxLength={1000} value={modif.commentaire}
                           onChange={(e) => setModif({ ...modif, commentaire: e.target.value })} />
                  </label>
                </ZoneSaisir>
                <div className="rig-criteres__actions">
                  <button className="rig-bouton rig-bouton--fort" disabled={envoi} onClick={() => void enregistrerDocument()}>Enregistrer</button>{' '}
                  <button className="rig-bouton rig-bouton--plat" onClick={() => setModif(null)}>Annuler</button>
                </div>
              </div>
            )}
            {liaison !== null && liaison.numero === s.document && (
              <div className="rig-criteres__bloc">
                <div className="rig-kicker">Lier à une décision judiciaire</div>
                <ZoneSaisir titre="Décisions de l'affaire" nombre={liaison.decisions.length}>
                  {liaison.decisions.map((d) => (
                    <label key={d.id} className="rig-saisie-champ rig-saisie-champ--pleine">
                      <span className="rig-saisie-champ__libelle">{`${d.role} — ${d.libelle}${d.date ? ' du ' + dateCourte(d.date.slice(0, 10)) : ''}`}</span>
                      <input type="checkbox" checked={liaison.choisies.includes(d.id)}
                             onChange={(e) => setLiaison({ ...liaison, choisies: e.target.checked ? [...liaison.choisies, d.id] : liaison.choisies.filter((x) => x !== d.id) })} />
                    </label>
                  ))}
                </ZoneSaisir>
                <div className="rig-criteres__actions">
                  <button className="rig-bouton rig-bouton--fort" disabled={envoi}
                          onClick={() => void jouer('EcranGedJud.Lier', liaison.numero, liaison.choisies).then((fait) => { if (fait) setLiaison(null) })}>Enregistrer</button>{' '}
                  <button className="rig-bouton rig-bouton--plat" onClick={() => setLiaison(null)}>Annuler</button>
                </div>
              </div>
            )}
            {diffusion !== null && (
              <div className="rig-criteres__bloc">
                <div className="rig-kicker">{`Envoyer par e-mail — ${diffusion.numeros.length} document${diffusion.numeros.length > 1 ? 's' : ''}`}</div>
                <ZoneSaisir titre="Destinataires" nombre={diffusion.destinataires.length * 2 + 3}>
                  <label className="rig-saisie-champ rig-saisie-champ--pleine">
                    <span className="rig-saisie-champ__libelle">Modèle de courriel</span>
                    <select className="rig-saisie-champ__saisie" value={diffusion.modele}
                            onChange={(e) => {
                              const m = modeles.find((x) => x.type === e.target.value)
                              setDiffusion({ ...diffusion, modele: e.target.value, ...(m ? { objet: m.sujet, texte: m.corps } : {}) })
                            }}>
                      <option value="">Choisir un modèle</option>
                      {modeles.map((m) => <option key={m.type} value={m.type}>{m.libelle}</option>)}
                    </select>
                  </label>
                  {diffusion.destinataires.map((d, i) => (
                    <Fragment key={i}>
                      <label className="rig-saisie-champ">
                        <span className="rig-saisie-champ__libelle">{`Destinataire ${i + 1}`}</span>
                        <input className="rig-saisie-champ__saisie" value={d.designation}
                               onChange={(e) => setDiffusion({ ...diffusion, destinataires: diffusion.destinataires.map((x, j) => j === i ? { ...x, designation: e.target.value } : x) })} />
                      </label>
                      <label className="rig-saisie-champ">
                        <span className="rig-saisie-champ__libelle">{`Adresse mail ${i + 1}`}</span>
                        <input className="rig-saisie-champ__saisie" type="email" value={d.adresse}
                               onChange={(e) => setDiffusion({ ...diffusion, destinataires: diffusion.destinataires.map((x, j) => j === i ? { ...x, adresse: e.target.value } : x) })} />
                      </label>
                    </Fragment>
                  ))}
                  <label className="rig-saisie-champ rig-saisie-champ--pleine">
                    <span className="rig-saisie-champ__libelle">Objet</span>
                    <input className="rig-saisie-champ__saisie" value={diffusion.objet} onChange={(e) => setDiffusion({ ...diffusion, objet: e.target.value })} />
                  </label>
                  <label className="rig-saisie-champ rig-saisie-champ--pleine">
                    <span className="rig-saisie-champ__libelle">Texte</span>
                    <textarea className="rig-saisie-champ__saisie" rows={3} value={diffusion.texte} onChange={(e) => setDiffusion({ ...diffusion, texte: e.target.value })} />
                  </label>
                </ZoneSaisir>
                <div className="rig-criteres__actions">
                  <button className="rig-bouton rig-bouton--plat"
                          onClick={() => setDiffusion({ ...diffusion, destinataires: [...diffusion.destinataires, { designation: '', adresse: '' }] })}>Ajouter un destinataire</button>{' '}
                  <button className="rig-bouton rig-bouton--fort" disabled={envoi}
                          onClick={() => void jouer('EcranGedJud.Diffuser', diffusion.numeros, diffusion.destinataires.filter((d) => d.designation.trim() !== '' || d.adresse.trim() !== ''),
                                                    diffusion.objet, diffusion.texte, diffusion.modele).then((fait) => { if (fait) setDiffusion(null) })}>Envoyer</button>{' '}
                  <button className="rig-bouton rig-bouton--plat" onClick={() => setDiffusion(null)}>Annuler</button>
                </div>
              </div>
            )}
            {depot !== null && (
              <div className="rig-criteres__bloc">
                <div className="rig-kicker">{`Insérer un document — ${depot.affaire}`}</div>
                <ZoneSaisir titre="Document reçu" nombre={natures.length > 0 ? 3 : 2}>
                  <label className="rig-saisie-champ rig-saisie-champ--pleine">
                    <span className="rig-saisie-champ__libelle">Fichier (PDF, JPG, PNG, TIFF)</span>
                    <input className="rig-saisie-champ__saisie" type="file" accept=".pdf,.jpg,.jpeg,.png,.tif,.tiff"
                           onChange={(e) => {
                             const f = e.target.files?.[0]
                             if (!f) return
                             void lireEnBase64(f).then((contenu) => setDepot((avant) => avant && { ...avant, nom: f.name, contenu, libelle: avant.libelle || f.name.replace(/\.[^.]*$/, '') }))
                           }} />
                  </label>
                  <label className="rig-saisie-champ">
                    <span className="rig-saisie-champ__libelle">Libellé</span>
                    <input className="rig-saisie-champ__saisie" maxLength={200} value={depot.libelle} onChange={(e) => setDepot({ ...depot, libelle: e.target.value })} />
                  </label>
                  {natures.length > 0 && (
                    <label className="rig-saisie-champ">
                      <span className="rig-saisie-champ__libelle">Nature doc GED</span>
                      <select className="rig-saisie-champ__saisie" value={depot.nature} onChange={(e) => setDepot({ ...depot, nature: e.target.value })}>
                        <option value="">Celle du greffe par défaut</option>
                        {natures.map((n) => <option key={n.code} value={n.code}>{n.libelle || n.code}</option>)}
                      </select>
                    </label>
                  )}
                </ZoneSaisir>
                <div className="rig-criteres__actions">
                  <button className="rig-bouton rig-bouton--fort" disabled={envoi || depot.contenu === ''}
                          onClick={() => void jouer('EcranGedJud.Deposer', depot.typeEntite, depot.idEntite, depot.nom, depot.contenu, depot.libelle, depot.nature)
                                          .then((fait) => { if (fait) setDepot(null) })}>Ranger</button>{' '}
                  <button className="rig-bouton rig-bouton--plat" onClick={() => setDepot(null)}>Annuler</button>
                </div>
              </div>
            )}
            <Annonce texte={annonce} />
            {historique && s.historiques.length > 0 && (
              <ul className="rig-historique__liste">
                {s.historiques.map((h, i) => <li key={i}>{h}</li>)}
              </ul>
            )}
            {historique && s.historiques.length === 0 && (
              <p className="rig-nonmaq__texte">L'historique de ce document n'est pas encore relu dans la base de l'ancien RIG.</p>
            )}
          </div>
        )}

        {!s && <Annonce texte={annonce} />}
        {ouvert && (
          <section aria-label="Visionneuse" style={{ height: 'min(70vh, 640px)', minHeight: 320, marginTop: 'var(--rig-esp-3)' }}>
            <VisionneuseDocument document={ouvert} enCours={envoi} fermer={() => setOuvert(null)}
                                 pivoter={() => setAnnonce({ refus: "Une page se fait pivoter depuis « Documents produits » : la GED garde le document tel qu'il a été rangé." })} />
          </section>
        )}

        <PiedListe>
          <span><b>{trouves.length}</b>{trouves.length > 1 ? ' documents affiches' : ' document affiche'}</span>
          <span>Docs lies <b>{lies}</b></span>
          <span>Non lies a une decision <b>{nonLies}</b></span>
        </PiedListe>
        <BarreSelection nombre={coches.length} vider={selectionLot.vider} actions={actionsExportCopie({
          fichier: 'documents-ged-selection.csv',
          entetes: ['Decision judiciaire', 'Numero minute', 'Instance', 'Nature du document', 'Date Decision', 'Date prevue', 'Docs lies', 'Etat', 'Dossier'],
          lignes: () => coches.map((doc) => [doc.decision, doc.minute, doc.instance, doc.nature, doc.dateDecision ? dateCourte(doc.dateDecision) : '',
                                             doc.datePrevue ? dateCourte(doc.datePrevue) : '', String(doc.nbLies), doc.etat, doc.dossier]),
        })} />
      </ListeModerne>
    </div>
  )
}
