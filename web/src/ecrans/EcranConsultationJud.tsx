// Ecran de la procedure PROC_CJUD (RIG v2 : consultation judiciaire,
// « Enrolement de toute affaire » + bloc CJUDINFOG). Les champs sont les
// controles v2 : ULT_COMBO_ETAT_DEMAT, ult_ComboBoxEtatTraitement,
// ult_ComboBoxTypeRejet, ult_DateCreation, ult_DateTraitement,
// ult_LabelNbPiece, ult_TextMultiLineAnomalies, ult_TextMultiLineMotifRejet,
// et les boutons ult_ButtonVisuPiece / ult_ButtonvisuXML.
//
// Porte depuis Components/Ecrans/EcranConsultationJud.razor (lot 5) : meme
// balisage, memes classes CSS. L'ecran ne lisait rien dans Metier/ : ses
// enrolements de demonstration et ses filtres sont ici, sans pont. La
// coquille .razor monte cet ecran et recoit ouvrirDossier.
//
// LISTE MODERNE « Tout reuni » (24/11/2026, plan des listes modernes, lot 2) : la colonne des resultats prend
// les briques de composants/ListeModerne.tsx. Tete (synthese, « Aller a une affaire… » Ctrl K, Entree choisit
// l'affaire restee seule), trois cartes qui POSENT les criteres d'etat existants (traitement, « Rejets
// uniquement », dematerialisation), des vues = jeux de ces criteres d'etat. Le tableau passe a une ligne par
// affaire (Affaire, Etat demat., Etat traitement, Date creation, Pieces) ; Type de rejet, Date traitement,
// dossier et anomalies sont dans la ligne depliee, avec « Visualiser la piece » et « le XML ».
// « Aller a une affaire… » EST l'ancien critere « Affaire / dossier » (meme etat, memes colonnes cherchees :
// numero d'affaire, denomination) : la liste est filtree ici, sans pont, deux champs auraient fait le meme
// filtre (decision du plan, lot 7). Les autres criteres, le clic qui montre le detail, ses boutons et le XML
// ne changent pas.
//
// LA BASE DU GREFFE (plan « RIG v3 100 % fonctionnel », lot 6, 26/11/2026, marche du lot 17) : les enrolements viennent du
// pont (Pont/EcranConsultationJudBase.cs → Serveur/Socle/EcransMain/LectureConsultationJud.cs), edi.EnrolementRecu de la base :
// etat du flux et traitement aux libelles de RIG v2 (eDematEtat ; Accepté / Refusé / En attente), type et motif de rejet,
// dates, role de l'instance creee a l'acceptation. « Visualiser le XML » lit le flux RPJCE_FLUX de l'enrolement A LA DEMANDE
// (EcranConsultationJud.Xml, par son id), comme la V2 qui l'ecrit dans un fichier et l'ouvre (PROC_CJUD.cs:437-455). Le nombre
// de pieces (flux entrant de la base EDI du greffe) n'est pas lu : l'ecran le dit au lieu d'afficher 0. LES ANOMALIES (plan « RIG v3
// complet », lot 17, 28/11/2026) : le serveur les calcule comme la V2 en lisant ce XML pour creer l'instance (PROC_CJUD.cs:457-479,
// Serveur/Socle/EcransMain/AnomaliesEnrolement.cs) et les rend avec lui ; choisir ou deplier un enrolement de la base les lit, une fois
// par enrolement ; sans XML, le champ dit pourquoi. Sans serveur, les quatre enrolements de demonstration du pont,
// marques « exemple » (ProvenanceEcran) ; en panne, le motif et aucune ligne. La vue « Non dematerialisees » est retiree :
// aucun etat de RIG v2 ne la porte (DematEtat.cs:13-49).
//
// LE TRAITEMENT COMMENCE REVIENT APRES FERMETURE (22/12/2026, plan-faba250a, lot 5) : l'affaire choisie (son identifiant, relue) et ce que
// l'agent a change. Traitee entre-temps, ou disparue, elle le dit : la saisie ne vise jamais une autre affaire.

import { Fragment, useEffect, useState } from 'react'
import { useBrouillon, useFinDeSaisie, useRepere } from '../brouillons'
import { appeler } from '../pont'
import { contientSansCasse, dateCourte, distinctsTries, estBlanc } from '../criteres'
import {
  BarreSelection, CartesChiffrees, CelluleCase, CelluleChevron, CelluleIdentite, EnteteCase, EnteteListe, LigneDetail, ListeModerne,
  MenuLigne, Pastille, PiedListe, PointEtat, VuesListe, actionsExportCopie, useSelectionListe, type ActionLigne, type QuestionSelection,
  type Teinte,
} from '../composants/ListeModerne'
import type { ContexteDossierVue } from '../plan/types'
import { ProvenanceEcran, type ModeLecture } from '../provenance'
import { Annonce, TuileLue, ZoneLire, ZoneSaisir, type CompteRendu, type ResultatGesteVue } from './formes/commun'
import { Bloc, Mosaique } from '../composants/Mosaique'
import { Intitule } from '../composants/Vignette'

interface DossierJud {
  affaire: string
  denomination: string
  etatDemat: string
  etatTraitement: string
  typeRejet: string
  /** aaaa-mm-jj */
  creation: string
  /** aaaa-mm-jj, null tant que l'affaire n'est pas traitee */
  traitement: string | null
  /** null : non lu par RIG v3 (flux entrant de la base EDI du greffe). */
  nbPieces: number | null
  /** null : un enrolement de la base, dont les anomalies se lisent avec son XML (calculees par le serveur comme la V2). */
  anomalies: string | null
  motifRejet: string
  /** null : un enrolement de la base, dont le XML se lit a la demande par son id. */
  xml: string | null
  dossier: string
  /** L'enrolement dans la base du greffe (RPJCE_ID_RPJCE) ; absent pour la demonstration, qui porte son XML. */
  id?: string | null
}

/** Le XML d'un enrolement lu a la demande et ses anomalies (Pont/EcranConsultationJud.cs, XmlConsultationJud). */
interface XmlConsultationJud { mode: string; xml: string | null; message: string | null; anomalies?: string | null }

/** Ce que le pont rend (Pont/EcranConsultationJud.cs, VueConsultationJud). */
interface VueConsultationJud {
  lignes: DossierJud[]
  mode?: ModeLecture
  message?: string | null
  total: number
}

export interface ProprietesEcranConsultationJud {
  /** Remonte le NUMERO de dossier de la piece : l'ecran ne connait pas la visionneuse. */
  ouvrirDossier: (numero: string) => void
  /** L'affaire d'ou l'ecran a ete ouvert (page du dossier) ; absent ou null depuis l'accueil. */
  dossier?: ContexteDossierVue | null
}

/** Les criteres de gauche, tels que saisis. */
interface CriteresConsultation {
  critTexte: string
  critDemat: string
  critTraitement: string
  critCreationDu: string
  critTraitementAu: string
  rejetsSeuls: boolean
}

/** Le filtre des criteres de gauche : la liste, et le compte de chaque vue. */
function filtrer(source: DossierJud[], c: CriteresConsultation): DossierJud[] {
  let q = source
  if (!estBlanc(c.critTexte)) {
    const t = c.critTexte.trim()
    q = q.filter((d) => contientSansCasse(d.affaire, t) || contientSansCasse(d.denomination, t))
  }
  if (c.critDemat !== '') q = q.filter((d) => d.etatDemat === c.critDemat)
  if (c.critTraitement !== '') q = q.filter((d) => d.etatTraitement === c.critTraitement)
  if (c.critCreationDu !== '') q = q.filter((d) => d.creation >= c.critCreationDu)
  if (c.critTraitementAu !== '') q = q.filter((d) => d.traitement !== null && d.traitement <= c.critTraitementAu)
  if (c.rejetsSeuls) q = q.filter((d) => d.etatTraitement === 'Refusé')
  return q
}

/** Une vue pose les criteres d'ETAT de l'ecran ; le texte et les dates saisis restent. */
type CriteresEtat = Pick<CriteresConsultation, 'critDemat' | 'critTraitement' | 'rejetsSeuls'>
const SansEtat: CriteresEtat = { critDemat: '', critTraitement: '', rejetsSeuls: false }

export const VuesEnrolements: ReadonlyArray<{ cle: string; libelle: string; criteres: CriteresEtat }> = [
  { cle: 'toutes', libelle: 'Toutes', criteres: SansEtat },
  { cle: 'en-attente', libelle: 'En attente', criteres: { ...SansEtat, critTraitement: 'En attente' } },
  { cle: 'rejets', libelle: 'Rejets', criteres: { ...SansEtat, rejetsSeuls: true } },
]

/** Les etats du flux de RIG v2 (eDematEtat) : l'aller et le retour avec Docapost. */
const TeinteDemat: Record<string, Teinte> = {
  'Intégré avec succès': 'bleu', 'Traité par le greffe': 'bleu', Envoyé: 'bleu', Validé: 'vert',
  "Erreur d'envoi": 'orange', Rejeté: 'rouge', 'Ne pas envoyer': 'gris',
}
const TeinteTraitement: Record<string, Teinte> = { Accepté: 'vert', 'En attente': 'orange', Refusé: 'rouge' }

/** Ce que RIG v3 ne lit pas : les pieces (flux entrant de la base EDI du greffe, OPE_CJUDINFOG.cs:106-113). */
const NonLu = 'Non lu par RIG v3 : la V2 le compte dans le flux entrant de la base EDI du greffe'

/** Les colonnes du tableau a une ligne : case, chevron, Affaire, Etat demat., Etat traitement, Date creation, Pieces, menu. */
const NbColonnes = 8

/** Ce qui nomme une affaire : son enrolement en base (son role change quand elle est acceptee), sinon son numero. */
const cleDe = (d: DossierJud) => d.id ?? d.affaire

interface Traitement { etat: string; type: string; motif: string; code: string; nature: string; client: string; mode: string; articles: string; provision: string; dateActe: string; deposant: string }
const TraitementDeDepart: Traitement = { etat: 'R', type: 'MQPIECE', motif: '', code: '', nature: '', client: '', mode: '', articles: '', provision: '', dateActe: '', deposant: '' }

/** Ce que l'agent peut changer avant d'accepter (lot 29 du plan-9ec7f16d) : le champ de la saisie et son libelle au serveur (TraitementEnrolement). */
const ChampsAcceptation = { code: 'Code affaire', nature: 'Nature affaire', client: 'Client à facturer', mode: 'Mode de facturation', articles: 'Articles', dateActe: "Date de l'acte", deposant: "Déposant de l'assignation" } as const
type ChampAcceptation = keyof typeof ChampsAcceptation
const ModesFacturation = ['Facturer', 'Tarifer', 'Ne pas facturer']

/** Ce que le serveur propose pour accepter une affaire, et ce qu'il en dit (le montant, ou ce qui manque). */
interface PropositionAcceptation { valeurs: Partial<Record<ChampAcceptation, string | undefined>>; message: string; refus: boolean }

/** Le libelle d'un traitement saisi (« Saisie de la demande ») : ce que « Traiter » en lot ecrira sur chaque affaire cochee. */
function libelleTraitement(t: Traitement): string {
  if (t.etat === 'A') return 'Accepté'
  const type = t.type === 'PAIEMENT' ? 'Paiement incorrect' : 'Manque pièce'
  return `Refusé (${type}${t.motif.trim() !== '' ? ` : ${t.motif.trim()}` : ''})`
}

export function EcranConsultationJud({ ouvrirDossier, dossier = null }: ProprietesEcranConsultationJud) {
  // « Aller a une affaire… » de la tete (l'ancien critere « Affaire / dossier ») : ouvert depuis une affaire,
  // elle y est cherchee par son numero.
  const [critTexte, setCritTexte] = useRepere('recherche', dossier?.numero ?? '')
  const [critDemat, setCritDemat] = useRepere('dématérialisation', '')
  const [critTraitement, setCritTraitement] = useRepere('traitement cherché', '')
  const [critCreationDu, setCritCreationDu] = useRepere('créée depuis', '')
  const [critTraitementAu, setCritTraitementAu] = useRepere('traitée jusqu’au', '')
  const [rejetsSeuls, setRejetsSeuls] = useRepere('rejets seuls', false)
  const [xmlOuvert, setXmlOuvert] = useRepere('XML ouvert', false)
  // Le XML et les anomalies lus a la demande, par enrolement (id) : une lecture chacun.
  const [lus, setLus] = useState<Record<string, XmlConsultationJud>>({})
  const [choisie, setChoisie] = useRepere<string | null>('affaire', null)
  // La ligne depliee par son chevron (une a la fois).
  const [ouverte, setOuverte] = useRepere<string | null>('ligne dépliée', null)
  // null tant que le pont n'a pas repondu : aucune ligne, jamais la demonstration a la place de la base.
  const [vue, setVue] = useState<VueConsultationJud | null>(null)
  // « Saisie de la demande » de RIG v2 (OPE_CJUDINFOG, lot 8 du plan « parcours complet ») : l'etat de traitement, et pour un refus
  // son type et son motif ; le serveur l'ecrit (Pont/EcranConsultationJudBase.cs, Traiter), la liste se relit ensuite.
  // Ecrit, il reste a l'ecran pour l'affaire suivante sans etre une saisie a finir.
  const [saisie, setSaisie] = useBrouillon<Partial<Traitement>>('traitement', {}, { resteApresEcriture: true })
  const traitement: Traitement = { ...TraitementDeDepart, ...saisie }
  const [ecrit, setEcrit] = useState(false)
  const changer = (champ: keyof Traitement, valeur: string) => {
    setEcrit(false)
    setSaisie((avant) => {
      const { [champ]: _, ...reste } = avant
      return valeur === TraitementDeDepart[champ] ? reste : { ...reste, [champ]: valeur }
    })
  }
  /** Une autre affaire : ce que l'agent a change pour accepter la precedente (client, articles, date de l'acte...) ne vaut pas pour elle. */
  const choisir = (cle: string) => {
    if (cle !== choisie) setSaisie((avant) => {
      const propres = Object.keys(avant).filter((c) => c in ChampsAcceptation || c === 'provision')
      return propres.length === 0 ? avant : ecrit ? {} : Object.fromEntries(Object.entries(avant).filter(([c]) => !propres.includes(c)))
    })
    setChoisie(cle)
  }
  // Un refus puis le meme geste fait, sans rien changer : brouillons.tsx attend une frappe pour oublier le refus. L'ecran le dit lui-meme.
  const finirSaisie = useFinDeSaisie()
  const [annonce, setAnnonce] = useState<CompteRendu>(null)
  const [envoi, setEnvoi] = useState(false)
  const [relecture, setRelecture] = useState(0)
  // « Traiter » en lot attend sa confirmation : la question prend la place des actions de la barre.
  const [question, setQuestion] = useState<QuestionSelection | null>(null)

  useEffect(() => {
    let perime = false
    void appeler<VueConsultationJud>('EcranConsultationJud.Vue').then((v) => {
      if (perime) return
      setVue(v)
    })
    return () => { perime = true }
  }, [relecture])

  /** Accepter une affaire de la base : ce que l'agent a change ; un champ laisse tel quel garde la proposition du serveur. */
  const accepter = (id: string, verifier: boolean) => appeler<ResultatGesteVue>('EcranConsultationJud.Accepter', id, {
    code: traitement.code, nature: traitement.nature, client: traitement.client, mode: traitement.mode,
    articles: traitement.articles, provision: traitement.provision !== '', dateActe: traitement.dateActe, deposant: traitement.deposant,
  }, verifier)

  async function traiter(dos: DossierJud) {
    setEnvoi(true)
    try {
      const r = traitement.etat === 'A' && dos.id
        ? await accepter(dos.id, false)
        : await appeler<ResultatGesteVue>('EcranConsultationJud.Traiter', dos.id ?? '', traitement.etat, traitement.type, traitement.motif)
      setAnnonce(r.fait || r.sansEcrivain ? r.message : { refus: r.message })
      if (r.fait) { finirSaisie(); setEcrit(true); setRelecture((n) => n + 1) }
    } catch {
      setAnnonce({ refus: "Le pont n'a pas répondu : rien n'est enregistré." })
    } finally {
      setEnvoi(false)
    }
  }

  /** « Traiter » en lot : le traitement saisi, ecrit affaire par affaire (un refus n'arrete pas les suivantes), puis une relecture. */
  async function traiterLot(lot: DossierJud[]) {
    setEnvoi(true)
    let faits = 0
    const refus: string[] = []
    let sansEcrivain: string | null = null
    // La premiere affaire ecrite finit la saisie (src/brouillons.tsx) : tant qu'il en reste une a reprendre, elle est encore a finir.
    const reprendre = () => { if (faits > 0) setSaisie((avant) => ({ ...avant })) }
    try {
      for (const dos of lot) {
        const r = await appeler<ResultatGesteVue>('EcranConsultationJud.Traiter', dos.id ?? '', traitement.etat, traitement.type, traitement.motif)
        if (r.fait) faits++
        else if (r.sansEcrivain) sansEcrivain = r.message
        else refus.push(`${dos.affaire} : ${r.message}`)
      }
      const bilan = sansEcrivain ?? `Traitement en lot : ${faits} affaire(s) traitée(s) sur ${lot.length}.`
      setAnnonce(refus.length > 0 ? { refus: `${bilan} ${refus.join(' ; ')}` } : bilan)
      if (refus.length > 0) reprendre()
      else if (faits > 0) { finirSaisie(); setEcrit(true) }
      if (faits > 0) { selectionLot.vider(); setRelecture((n) => n + 1) }
    } catch {
      setAnnonce({ refus: `Le pont n'a pas répondu : ${faits} affaire(s) traitée(s) avant la coupure.` })
      reprendre()
      if (faits > 0) setRelecture((n) => n + 1)
    } finally {
      setEnvoi(false)
    }
  }

  const source = vue?.lignes ?? []
  // L'affaire choisie est relue avec la liste : son etat de traitement suit la base.
  const s = choisie === null ? null : source.find((d) => cleDe(d) === choisie) ?? null
  const enSaisie = !ecrit && Object.keys(saisie).length > 0
  const disparue = vue?.mode === 'serveur' && enSaisie && choisie !== null && s === null
  const criteres: CriteresConsultation = { critTexte, critDemat, critTraitement, critCreationDu, critTraitementAu, rejetsSeuls }
  const trouves = filtrer(source, criteres)
  // Les affaires cochees parmi les affichees ; seules celles en attente se traitent (la « Saisie de la demande » de RIG v2).
  const selectionLot = useSelectionListe(trouves.map((d) => d.affaire))
  const cochees = trouves.filter((d) => selectionLot.estCochee(d.affaire))
  const traitables = cochees.filter((d) => d.etatTraitement === 'En attente')

  function poserEtat(c: CriteresEtat) {
    setCritDemat(c.critDemat)
    setCritTraitement(c.critTraitement)
    setRejetsSeuls(c.rejetsSeuls)
  }
  const vueActive = VuesEnrolements.find((v) => v.criteres.critDemat === critDemat
    && v.criteres.critTraitement === critTraitement && v.criteres.rejetsSeuls === rejetsSeuls)?.cle ?? null

  // Les chiffres de la tete, des cartes et du pied : sur la liste affichee.
  const parTraitement = (e: string) => trouves.filter((d) => d.etatTraitement === e).length
  const parDemat = (e: string) => trouves.filter((d) => d.etatDemat === e).length
  const enAttente = parTraitement('En attente')
  const rejets = parTraitement('Refusé')
  // Les pieces ne se comptent que si elles sont lues (null : base EDI du greffe, non lue par RIG v3).
  const piecesLues = trouves.every((d) => d.nbPieces !== null)
  const pieces = trouves.reduce((n, d) => n + (d.nbPieces ?? 0), 0)
  const basculer = (actuel: string, valeur: string, poser: (v: string) => void) => () => poser(actuel === valeur ? '' : valeur)

  /** « Visualiser le XML » d'une ligne : la choisit et montre son XML dans le detail. */
  function voirXml(dos: DossierJud) {
    choisir(cleDe(dos))
    setXmlOuvert(true)
  }

  // Un enrolement de la base choisi ou deplie : son XML et ses anomalies se lisent au pont, une fois par enrolement.
  const aLire = (d: DossierJud | null | undefined) => (d && d.xml === null && d.id ? d.id : null)
  const idChoisi = aLire(s)
  const idDeplie = aLire(source.find((d) => d.affaire === ouverte))
  useEffect(() => {
    const ids = [idChoisi, idDeplie].filter((id): id is string => id !== null && !(id in lus))
    if (ids.length === 0) return
    let perime = false
    for (const id of new Set(ids)) {
      void appeler<XmlConsultationJud>('EcranConsultationJud.Xml', id)
        .then((r) => { if (!perime) setLus((avant) => ({ ...avant, [id]: r })) })
    }
    return () => { perime = true }
  }, [idChoisi, idDeplie, lus])
  /** Les anomalies d'un enrolement : celles de la demonstration, ou celles que le serveur a calculees en lisant son XML. */
  const anomaliesDe = (d: DossierJud) => {
    if (d.anomalies !== null) return d.anomalies
    const lu = d.id ? lus[d.id] : undefined
    return lu === undefined ? 'Lecture des anomalies dans le XML de l’enrôlement…' : lu.anomalies ?? lu.message ?? ''
  }
  // « Accepté » choisi : le serveur dit ce qu'il ecrira (« Vérifier », rien n'est ecrit), et le redit quand l'agent change un champ.
  const [proposition, setProposition] = useState<PropositionAcceptation | null>(null)
  const aProposer = s && s.id && s.etatTraitement === 'En attente' && traitement.etat === 'A' ? s.id : null
  const { code, nature, client, mode, articles, provision } = traitement
  useEffect(() => {
    if (aProposer === null) { setProposition(null); return }
    let perime = false
    const attente = setTimeout(() => {
      void accepter(aProposer, true).then((r) => {
        if (perime) return
        const lue = (champ: ChampAcceptation) => r.propositions?.[`Saisie de la demande › ${ChampsAcceptation[champ]}`]
        setProposition((avant) => ({
          valeurs: r.controlesPasses ? { code: lue('code'), nature: lue('nature'), client: lue('client'), mode: lue('mode'), articles: lue('articles'), dateActe: lue('dateActe'), deposant: lue('deposant') } : avant?.valeurs ?? {},
          message: r.message, refus: !r.controlesPasses,
        }))
      }).catch(() => { if (!perime) setProposition({ valeurs: {}, message: "Le pont n'a pas répondu : la facturation n'est pas vérifiée.", refus: true }) })
    }, 400)
    return () => { perime = true; clearTimeout(attente) }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [aProposer, code, nature, client, mode, articles, provision, traitement.dateActe, traitement.deposant])
  const valeurAcceptation = (champ: ChampAcceptation) => traitement[champ] || proposition?.valeurs[champ] || ''
  const xmlDe = (d: DossierJud) => d.xml ?? (d.id && lus[d.id] ? lus[d.id]!.xml ?? lus[d.id]!.message ?? '' : 'Lecture du XML…')

  return (
    <div className="rig-proc__corps" data-saisie-tenue="">

      <aside className="rig-criteres rig-panneau">
        <Intitule className="rig-kicker" style={{ marginBottom: 'var(--rig-esp-3)' }}>Filtres de consultation</Intitule>

        <label className="rig-saisie-champ">
          <span className="rig-saisie-champ__libelle">État de dématérialisation</span>
          <select className="rig-saisie-champ__saisie" value={critDemat} onChange={(e) => setCritDemat(e.target.value)}>
            <option value="">Tous</option>
            {distinctsTries(source.map((d) => d.etatDemat)).map((e) => <option key={e} value={e}>{e}</option>)}
          </select>
        </label>

        <label className="rig-saisie-champ">
          <span className="rig-saisie-champ__libelle">État de traitement</span>
          <select className="rig-saisie-champ__saisie" value={critTraitement} onChange={(e) => setCritTraitement(e.target.value)}>
            <option value="">Tous</option>
            {distinctsTries(source.map((d) => d.etatTraitement)).map((e) => <option key={e} value={e}>{e}</option>)}
          </select>
        </label>

        <div className="rig-criteres__bloc">
          <Intitule className="rig-kicker">Dates</Intitule>
          <label className="rig-saisie-champ">
            <span className="rig-saisie-champ__libelle">Création à partir du</span>
            <input className="rig-saisie-champ__saisie" type="date" value={critCreationDu}
                   onChange={(e) => setCritCreationDu(e.target.value)} />
          </label>
          <label className="rig-saisie-champ">
            <span className="rig-saisie-champ__libelle">Traitement jusqu'au</span>
            <input className="rig-saisie-champ__saisie" type="date" value={critTraitementAu}
                   onChange={(e) => setCritTraitementAu(e.target.value)} />
          </label>
        </div>

        <button className={`rig-bascule${rejetsSeuls ? ' rig-bascule--actif' : ''}`}
                onClick={() => setRejetsSeuls(!rejetsSeuls)}>
          <span className="rig-bascule__temoin"></span>
          <span>Rejets uniquement</span>
        </button>
      </aside>

      <ListeModerne etiquette="Enrôlements">
        <EnteteListe titre="Enrôlements"
                     synthese={<>{trouves.length}{trouves.length > 1 ? ' affaires · ' : ' affaire · '}<b>{enAttente}</b>
                       {' en attente · '}<b>{rejets}</b>{rejets > 1 ? ' rejets' : ' rejet'}</>}
                     filtre={{ valeur: critTexte, changer: setCritTexte, indication: 'Aller à une affaire…',
                               valider: () => { if (trouves.length === 1) choisir(cleDe(trouves[0]!)) } }} />

        {vue && <ProvenanceEcran mode={vue.mode} message={vue.message} quoi="Enrôlements" />}

        <CartesChiffrees cartes={[
          { cle: 'traitement', titre: 'État de traitement', valeur: trouves.length,
            complement: trouves.length > 1 ? 'affaires' : 'affaire',
            ...(critTraitement !== '' ? { choisir: () => setCritTraitement(''), indication: 'Tous les états de traitement' } : {}),
            segments: distinctsTries(source.map((d) => d.etatTraitement)).map((e) => ({
              cle: e, libelle: e, valeur: parTraitement(e), texte: String(parTraitement(e)), teinte: TeinteTraitement[e] ?? 'gris',
              actif: critTraitement === e, choisir: basculer(critTraitement, e, setCritTraitement),
            })) },
          { cle: 'rejets', titre: 'Rejets', valeur: rejets, complement: `sur ${trouves.length}`,
            teinte: 'rouge',
            actif: rejetsSeuls, choisir: () => setRejetsSeuls(!rejetsSeuls),
            indication: rejetsSeuls ? 'Toutes les affaires' : 'Seulement les rejets' },
          { cle: 'demat', titre: 'Dématérialisation', valeur: parDemat('Validé'), complement: `${parDemat('Validé') > 1 ? 'validés' : 'validé'} sur ${trouves.length}`,
            ...(critDemat !== '' ? { choisir: () => setCritDemat(''), indication: 'Tous les états de dématérialisation' } : {}),
            segments: distinctsTries(source.map((d) => d.etatDemat)).map((e) => ({
              cle: e, libelle: e, valeur: parDemat(e), texte: String(parDemat(e)), teinte: TeinteDemat[e] ?? 'gris',
              actif: critDemat === e, choisir: basculer(critDemat, e, setCritDemat),
            })) },
        ]} />

        <VuesListe vues={VuesEnrolements.map((v) => ({ cle: v.cle, libelle: v.libelle, compte: filtrer(source, { ...criteres, ...v.criteres }).length }))}
                   active={vueActive}
                   choisir={(cle) => { const v = VuesEnrolements.find((x) => x.cle === cle); if (v) poserEtat(v.criteres) }} />

        <div className="rig-table-cadre">
          <table className="rig-table rig-lm-table">
            <colgroup>
              <col style={{ width: 34 }} /><col style={{ width: 30 }} /><col /><col style={{ width: '17%' }} /><col style={{ width: '17%' }} />
              <col style={{ width: '14%' }} /><col style={{ width: '10%' }} /><col style={{ width: 34 }} />
            </colgroup>
            <thead>
              <tr>
                <EnteteCase etat={selectionLot.etat} basculer={selectionLot.basculerToutes} desactive={trouves.length === 0} />
                <th aria-label="Déplier"></th>
                <th>Affaire</th>
                <th>État démat.</th>
                <th>État traitement</th>
                <th>Date création</th>
                <th className="rig-lm-droite">Pièces</th>
                <th aria-label="Actions"></th>
              </tr>
            </thead>
            <tbody>
              {trouves.map((dos) => {
                const estOuverte = ouverte === dos.affaire
                const actions: ActionLigne[] = [
                  { libelle: 'Visualiser la pièce', fort: true, agir: () => ouvrirDossier(dos.dossier) },
                  { libelle: 'Visualiser le XML', agir: () => voirXml(dos) },
                ]
                const classes = [dos.etatTraitement === 'Refusé' ? 'rig-table__ligne--alerte' : '', estOuverte ? 'rig-lm-ouverte' : '']
                  .filter(Boolean).join(' ')
                return (
                  <Fragment key={dos.affaire}>
                  <tr className={classes || undefined} onClick={() => choisir(cleDe(dos))}>
                    <CelluleCase cochee={selectionLot.estCochee(dos.affaire)} basculer={(plage) => selectionLot.basculer(dos.affaire, plage)}
                                 libelle={`Cocher l'affaire ${dos.affaire}`} />
                    <CelluleChevron ouverte={estOuverte} basculer={() => setOuverte(estOuverte ? null : dos.affaire)} />
                    <CelluleIdentite nom={dos.denomination} objet={dos.affaire} titre={`${dos.denomination} · ${dos.affaire}`} />
                    <td title={dos.etatDemat}><Pastille teinte={TeinteDemat[dos.etatDemat] ?? 'gris'}>{dos.etatDemat}</Pastille></td>
                    <td title={dos.etatTraitement}>
                      <PointEtat teinte={TeinteTraitement[dos.etatTraitement] ?? 'gris'}>{dos.etatTraitement}</PointEtat>
                    </td>
                    <td className="rig-table__mono">{dateCourte(dos.creation)}</td>
                    <td className="rig-lm-droite" title={dos.nbPieces === null ? NonLu : undefined}>{dos.nbPieces ?? '—'}</td>
                    <td className="rig-lm-cellule-menu">
                      <MenuLigne libelle={`Actions de l'affaire ${dos.affaire}`} actions={[
                        ...actions,
                        { libelle: estOuverte ? 'Replier la ligne' : 'Déplier la ligne', agir: () => setOuverte(estOuverte ? null : dos.affaire) },
                      ]} />
                    </td>
                  </tr>
                  {estOuverte && (
                    <LigneDetail nom={dos.denomination} precisions={dos.affaire} fermer={() => setOuverte(null)}
                                 colonnes={NbColonnes} actions={actions} champs={[
                      { libelle: 'Type de rejet', valeur: dos.typeRejet },
                      { libelle: 'Date traitement', valeur: dos.traitement ? dateCourte(dos.traitement) : '' },
                      { libelle: 'Dossier', valeur: dos.dossier },
                      { libelle: 'Anomalies', valeur: anomaliesDe(dos) },
                    ]} />
                  )}
                  </Fragment>
                )
              })}
              {trouves.length === 0 && (
                <tr><td colSpan={NbColonnes} className="rig-table__vide">Aucune affaire ne répond à ces filtres.</td></tr>
              )}
            </tbody>
          </table>
        </div>

        {disparue && <p className="rig-eg-note" role="note">L’affaire que vous traitiez n’est plus dans la liste : votre saisie attend une autre affaire en attente, ou « Repartir à vide ».</p>}
        {s && (
          <div className="rig-criteres__bloc" style={{ padding: 'var(--rig-esp-3)' }}>
            {enSaisie && s.etatTraitement !== 'En attente' && (
              <p className="rig-eg-note" role="note">{s.affaire} n’est plus en attente ({s.etatTraitement}) : votre saisie ne s’y applique pas, elle attend une autre affaire.</p>
            )}
            <Mosaique>
              {s.etatTraitement === 'En attente' && (
                <Bloc titre="Saisie de la demande" teinte="bleu" large>
                  <ZoneSaisir titre="Saisie de la demande" nombre={traitement.etat === 'R' ? 3 : s.id ? 7 : 1}>
                    <label className="rig-saisie-champ">
                      <span className="rig-saisie-champ__libelle">État traitement</span>
                      <select className="rig-saisie-champ__saisie" value={traitement.etat}
                              onChange={(e) => changer('etat', e.target.value)}>
                        <option value="A">Accepté</option>
                        <option value="R">Refusé</option>
                      </select>
                    </label>
                    {traitement.etat === 'R' && (
                      <>
                        <label className="rig-saisie-champ">
                          <span className="rig-saisie-champ__libelle">Type rejet</span>
                          <select className="rig-saisie-champ__saisie" value={traitement.type}
                                  onChange={(e) => changer('type', e.target.value)}>
                            <option value="MQPIECE">Manque pièce</option>
                            <option value="PAIEMENT">Paiement incorrect</option>
                          </select>
                        </label>
                        <label className="rig-saisie-champ rig-saisie-champ--pleine">
                          <span className="rig-saisie-champ__libelle">Motif rejet</span>
                          <textarea className="rig-saisie-champ__saisie" rows={2} maxLength={300} value={traitement.motif}
                                    onChange={(e) => changer('motif', e.target.value)} />
                        </label>
                      </>
                    )}
                    {traitement.etat === 'A' && s.id && (
                      <>
                        {(['code', 'nature', 'dateActe', 'deposant', 'client'] as const).map((champ) => (
                          <label key={champ} className="rig-saisie-champ">
                            <span className="rig-saisie-champ__libelle">{ChampsAcceptation[champ]}</span>
                            <input className="rig-saisie-champ__saisie" type={champ === 'dateActe' ? 'date' : 'text'} value={valeurAcceptation(champ)}
                                   onChange={(e) => changer(champ, e.target.value)} />
                          </label>
                        ))}
                        <label className="rig-saisie-champ">
                          <span className="rig-saisie-champ__libelle">{ChampsAcceptation.mode}</span>
                          <select className="rig-saisie-champ__saisie" value={valeurAcceptation('mode')} onChange={(e) => changer('mode', e.target.value)}>
                            {valeurAcceptation('mode') === '' && <option value=""></option>}
                            {ModesFacturation.map((m) => <option key={m} value={m}>{m}</option>)}
                          </select>
                        </label>
                        <label className="rig-saisie-champ">
                          <span className="rig-saisie-champ__libelle">Demande de provision</span>
                          <select className="rig-saisie-champ__saisie" value={traitement.provision} onChange={(e) => changer('provision', e.target.value)}>
                            <option value="">Non</option>
                            <option value="1">Oui</option>
                          </select>
                        </label>
                        <label className="rig-saisie-champ rig-saisie-champ--pleine">
                          <span className="rig-saisie-champ__libelle">{ChampsAcceptation.articles}</span>
                          <textarea className="rig-saisie-champ__saisie" rows={3} value={valeurAcceptation('articles')}
                                    onChange={(e) => changer('articles', e.target.value)} />
                        </label>
                      </>
                    )}
                  </ZoneSaisir>
                  {traitement.etat === 'A' && s.id && (
                    <p className="rig-eg-note" role={proposition?.refus ? 'alert' : 'note'}>
                      {proposition === null ? 'Lecture de la facturation prévue…' : proposition.message}</p>
                  )}
                  <div style={{ padding: 'var(--rig-esp-2) 0' }}>
                    <button className="rig-bouton rig-bouton--fort" disabled={envoi} onClick={() => void traiter(s)}>Valider</button>
                  </div>
                </Bloc>
              )}
              <Bloc titre={`Détail de ${s.affaire}`} teinte="orange" sujet="Affaire" large>
                <ZoneLire titre={`Détail de ${s.affaire}`}>
                  <TuileLue libelle="Anomalies" valeur={anomaliesDe(s) || 'Aucune anomalie'} pleine />
                  <TuileLue libelle="Motif de rejet" valeur={s.motifRejet} pleine />
                </ZoneLire>
                <div className="rig-criteres__actions">
                  <button className="rig-bouton" onClick={() => ouvrirDossier(s.dossier)}>Visualiser la pièce</button>{' '}
                  <button className="rig-bouton rig-bouton--plat" onClick={() => setXmlOuvert(!xmlOuvert)}>Visualiser le XML</button>
                </div>
              </Bloc>
            </Mosaique>
            <Annonce texte={annonce} />
            {xmlOuvert && <pre className="rig-code">{xmlDe(s)}</pre>}
          </div>
        )}

        <PiedListe>
          <span><b>{trouves.length}</b>{trouves.length > 1 ? ' affaires affichées' : ' affaire affichée'}</span>
          <span>Pièces <b>{piecesLues ? pieces : '—'}</b></span>
          <span>En attente <b>{enAttente}</b></span>
        </PiedListe>
        {/* Sans ligne choisie, le compte rendu d'un « Traiter » en lot se lit sous la liste (sinon, dans le detail). */}
        {!s && <Annonce texte={annonce} />}
        <BarreSelection nombre={cochees.length} vider={selectionLot.vider} question={question} actions={[
          { libelle: `Traiter (${traitables.length})`, fort: true, desactive: envoi || traitables.length === 0,
            titre: traitables.length === 0 ? 'Aucune affaire cochée n\'est en attente de traitement'
                                           : `Écrit « ${libelleTraitement(traitement)} » (Saisie de la demande) sur chaque affaire cochée en attente`,
            agir: () => {
              const lot = traitables
              setQuestion({ geste: 'Traiter', texte: `Traiter ${lot.length} affaire(s) en attente : ${libelleTraitement(traitement)} ?`,
                            oui: () => { setQuestion(null); void traiterLot(lot) }, non: () => setQuestion(null) })
            } },
          ...actionsExportCopie({
            fichier: 'enrolements-selection.csv',
            entetes: ['Affaire', 'Dénomination', 'État démat.', 'État traitement', 'Type de rejet', 'Date création', 'Date traitement', 'Pièces', 'Dossier'],
            lignes: () => cochees.map((d) => [d.affaire, d.denomination, d.etatDemat, d.etatTraitement, d.typeRejet, dateCourte(d.creation),
                                              d.traitement ? dateCourte(d.traitement) : '', d.nbPieces === null ? '' : String(d.nbPieces), d.dossier]),
          }),
        ]} />
      </ListeModerne>
    </div>
  )
}
