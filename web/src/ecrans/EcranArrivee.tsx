// Ecran de la procedure PROC_ARRIVEE.
// Blocs de criteres lus dans RIG v2 : OPE_ARRIVEE.Designer.cs ("Arrivee",
// "Date d'arrivee", "Mode d'arrivee") et OPE_DEMANDE.Designer.cs
// ("N Demande", "Type de demande", "Utilisateur designe", "Numerisation",
// "Attestation de depot"). Colonnes : table ARRIVEE (ARRV_*).
//
// Porte depuis Components/Ecrans/EcranArrivee.razor (lot 3) : meme balisage,
// memes classes CSS. Le filtre est fait par Pont/EcranArrivee.cs sur
// JeuDemo.Arrivees ; l'aiguillage (plan/Aiguillage.tsx) monte cet ecran et recoit ouvrirDemande.
//
// BASE DU GREFFE (plan « RIG v3 100 % fonctionnel », lot 17, 26/11/2026) : branche au serveur, le pont lit le courrier dans
// la base du greffe (Pont/EcranArriveeBase.cs, colonnes de RIG v2 citees dans Serveur/Socle/EcransMain/LectureArrivees.cs) ;
// sans serveur, JeuDemo s'affiche marque « exemple » (ProvenanceEcran). La mise en page ne change pas.
//
// LISTE MODERNE « Tout reuni » (24/11/2026, plan des listes modernes, lot 3) : les resultats prennent les briques
// de composants/ListeModerne.tsx. Tete (synthese, « Aller a une arrivee… » Ctrl K qui filtre la liste affichee,
// Entree ouvre la demande si une seule arrivee reste), trois cartes qui POSENT les criteres existants (mode
// d'arrivee, « Reste a numeriser », « Paiement joint »), des vues = jeux de criteres de gauche, export CSV. Le
// tableau passe a UNE ligne par arrivee (Expediteur, Mode, N Demande, Numerisation, Date et heure) ; N Arrivee,
// References, Case, Paiement, Type de demande, Utilisateur designe et Attestation sont dans la ligne depliee.
// Le clic qui ouvre la demande, la ligne inerte sans demande et la ligne en alerte ne changent pas.
//
// OUVRIR SA DEMANDE (lot 48 du plan-78e3a1ea, TRA-005 CA06, 22/12/2026) : le clic sur une arrivee, son action « Ouvrir la demande » et
// Entree sur la seule restante remontent le n° de sa DEMANDE (ouvrirDemande, geste « ouvrirDemande » du plan de travail). Avec le serveur,
// l'ecran Demandes s'ouvre sur elle, sa fiche depliee (TRA-001) ; sans serveur, le dossier de la demonstration, comme avant. Jusqu'ici le
// numero de demande partait vers l'ouverture d'un DOSSIER, et la page disait « Dossier introuvable ». Sans demande, la ligne reste inerte.
//
// ENREGISTRER UNE ARRIVEE (plan « RIG v3 complet, mesure par le banc du parcours complet », lot 7, 28/11/2026) : le bouton de la
// barre ouvre la saisie d'OPE_ARRIVEE de RIG v2 (son mode, PTT propose, et sa date, vide = aujourd'hui) ; le pont la fait ecrire par
// le serveur (Pont/EcranArriveeBase.cs, Serveur/Socle/EcransMain/EcritureArrivee.cs). Faite, la liste est RELUE sur le numero donne ;
// refusee, le motif s'affiche en refus et la saisie reste ouverte.
//
// ENREGISTRER UN PLI ET EDITER LE REGISTRE (TRA-004, TRA-005 ; lot 6 du plan-78e3a1ea, 20/12/2026) : la saisie devient celle de
// PROC_ARRIVEE entiere -- le pli (mode, date) et ses demandes (OPE_DEMANDE : type de demande, nom, dossier, numerisation et utilisateur
// designe, attestation de depot ; 1 a 99), ecrits d'un geste par le serveur (Serveur/Socle/Arrivees/PlisArrivee.cs). Les types et les
// agents viennent du serveur (EcranArrivee.Choix) ; la case « Numerisation » n'est ouverte qu'aux types qui l'ont dans RIG v2.
// « Editer le registre » fait produire le registre des arrivees que les criteres trouvent, par le moteur commun des documents
// (RegistreArrivees.cs) ; le document s'ouvre par « Visualiser » (TableauEditionsGeste), comme les editions qu'un pli met dans la file.

// LE PROGRAMME ROUVERT (lot 4 du plan « les saisies commencees survivent a la fermeture », 22/12/2026, web/README.md) : le pli commence
// revient, son panneau ouvert, avec les filtres. Le mode propose et une demande encore vide ne sont pas une saisie.

// fix-ok: pas un correctif -- la contre-épreuve de TRA-004 CA08 (grisage de « Numérisation » retiré) a été restaurée à l'identique (cmp), 20/12/2026.

import { Fragment, useEffect, useState } from 'react'
import { useBrouillon, useRepere } from '../brouillons'
import { appeler } from '../pont'
import { dateSaisie } from '../saisie'
import {
  BarreSelection, CartesChiffrees, CelluleCase, CelluleChevron, CelluleIdentite, EnteteCase, EnteteListe, LigneDetail, ListeModerne,
  MenuLigne, Pastille, PiedListe, PointEtat, VuesListe, actionsExportCopie, exporterCsv, normaliser, useSelectionListe, useVuesDeSession,
  type ActionLigne, type Teinte, type VueEnregistree,
} from '../composants/ListeModerne'
import { ProvenanceEcran, type ModeLecture } from '../provenance'
import { Annonce, type CompteRendu, type EditionGesteVue, type ResultatGesteVue } from './formes/commun'
import { TableauEditionsGeste } from './formes/TableauEditionsGeste'
import { avecChamp, useNombreRepere } from './guichet/saisie'
import { Intitule } from '../composants/Vignette'
import { MosaiqueDe } from './guichet/MosaiqueDe'

export interface OptionArrivee {
  code: string
  libelle: string
}

export interface LigneArrivee {
  numero: string
  horodatage: string
  modeLisible: string
  nom: string
  references: string
  case: string
  paiementJoint: boolean
  numDemande: string
  typeDemande: string
  utilisateur: string
  numerise: boolean
  attestation: boolean
}

export interface VueArrivee {
  modes: OptionArrivee[]
  lignes: LigneArrivee[]
  /** Toutes les arrivees connues, filtre ou pas. */
  total: number
  aNumeriser: number
  /** D'ou viennent les lignes (Pont/LectureEcranMain.cs) ; le motif d'une panne. */
  mode?: ModeLecture
  message?: string | null
}

export interface ProprietesEcranArrivee {
  /** Remonte le numero de la DEMANDE a ouvrir (Pont/PlanTravailVue.cs, OuvrirDemande) : jamais un numero de dossier. */
  ouvrirDemande: (numero: string) => void
}

/** Les criteres de gauche, tels que saisis. « Nombre maxi. » n'en est pas : c'est une limite d'affichage. */
export interface CriteresArrivee {
  critNumArrivee: string
  critNomArrivee: string
  critReferences: string
  critMode: string
  critCase: string
  critDu: string
  critAu: string
  critPaiement: boolean
  critNonNumerise: boolean
}

/** Le mode que RIG v2 propose a la saisie d'une arrivee (OPE_ARRIVEE.DoInitZoneSaisie) ; absent de la liste : le premier. */
export const ModeSaisieParDefaut = 'PTT'

/** Les demandes d'un pli au plus (Contrats RoutesArrivees.DemandesAuPlus). */
export const DemandesAuPlus = 99

/** Un type de demande offert a l'arrivee (Contrats TypeDemandePli). */
export interface TypeDemandePli { reference: string; nom: string; numerisation: boolean }
/** Un agent a designer pour la numerisation (Contrats AgentDesignable). */
export interface AgentDesignable { idV2: number; nom: string }
/** Ce que la saisie d'un pli propose (Pont/EcranArriveeBase.cs, VueChoixPli). */
export interface VueChoixPli { mode: string; message: string | null; types: TypeDemandePli[]; agents: AgentDesignable[] }

/** Une demande du pli, telle que saisie (Pont DemandePliVue). */
export interface DemandeSaisie {
  typeDemande: string; nom: string; dossier: string; numerisation: boolean; utilisateurDesigne: string; attestationDepot: boolean
}
/** Le pli saisi (Pont PliVue) : mode, date aaaa-mm-jj (vide : aujourd'hui), ses demandes. */
export interface PliSaisi { mode: string; date: string; demandes: DemandeSaisie[] }

const DemandeVide: DemandeSaisie = { typeDemande: '', nom: '', dossier: '', numerisation: false, utilisateurDesigne: '', attestationDepot: false }
const estVide = (d: DemandeSaisie) => (Object.keys(DemandeVide) as (keyof DemandeSaisie)[]).every((c) => d[c] === DemandeVide[c])

const SansCritere: CriteresArrivee = {
  critNumArrivee: '', critNomArrivee: '', critReferences: '', critMode: '', critCase: '', critDu: '', critAu: '',
  critPaiement: false, critNonNumerise: false,
}

/** Ce que le pont recoit (Pont/EcranArrivee.cs, CriteresArrivee) : les dates vides deviennent null. */
function pourLePont(c: CriteresArrivee, topMax: number) {
  return {
    critNumArrivee: c.critNumArrivee, critNomArrivee: c.critNomArrivee, critReferences: c.critReferences,
    critMode: c.critMode, critCase: c.critCase, critDu: dateSaisie(c.critDu), critAu: dateSaisie(c.critAu),
    critPaiement: c.critPaiement, critNonNumerise: c.critNonNumerise, critTopMax: topMax,
  }
}

function memesCriteres(a: CriteresArrivee, b: CriteresArrivee): boolean {
  return (Object.keys(SansCritere) as (keyof CriteresArrivee)[]).every((k) => a[k] === b[k])
}

/** Les vues toujours la : les criteres de l'ecran, preposes. */
export const VuesPrereglees: VueEnregistree<CriteresArrivee>[] = [
  { cle: 'toutes', libelle: 'Toutes', criteres: SansCritere },
  { cle: 'a-numeriser', libelle: 'Reste à numériser', criteres: { ...SansCritere, critNonNumerise: true } },
  { cle: 'paiement', libelle: 'Paiement joint', criteres: { ...SansCritere, critPaiement: true } },
  { cle: 'edi', libelle: 'Teletransmises', criteres: { ...SansCritere, critMode: 'EDI' } },
]

/** La teinte d'un mode d'arrivee (libelles de dbo.MODE_ARRIVEE) ; l'ecran des teletransmissions la reprend. */
export function teinteModeArrivee(libelle: string): Teinte {
  switch (libelle) {
    case 'Accueil': return 'vert'
    case 'Poste': return 'bleu'
    case 'Recommande': return 'orange'
    case 'Edi': return 'violet'
    case 'e-Mail': return 'ardoise'
    default: return 'gris'
  }
}

/** Les colonnes du tableau a une ligne : case, chevron, Expediteur, Mode, N Demande, Numerisation, Date et heure, menu. */
const NbColonnes = 8

const EntetesArrivees = [
  'N° Arrivée', 'Date et heure', 'Mode', 'Nom', 'Références', 'Case', 'Paiement', 'N° Demande', 'Type de demande',
  'Utilisateur désigné', 'Numérisation', 'Attestation',
] as const

const ligneArriveeCsv = (a: LigneArrivee) => [
  a.numero, a.horodatage, a.modeLisible, a.nom, a.references, a.case, a.paiementJoint ? 'oui' : '',
  a.numDemande, a.typeDemande, a.utilisateur, a.numerise ? 'faite' : 'a faire', a.attestation ? 'oui' : '',
]

export function EcranArrivee({ ouvrirDemande }: ProprietesEcranArrivee) {
  const [criteres, poserCriteres] = useRepere('critères', SansCritere)
  const { critNumArrivee, critNomArrivee, critReferences, critMode, critCase, critDu, critAu, critPaiement, critNonNumerise } = criteres
  const poserCritere = <C extends keyof CriteresArrivee>(critere: C) => (valeur: CriteresArrivee[C]) =>
    poserCriteres((avant) => ({ ...avant, [critere]: valeur }))
  const setCritNumArrivee = poserCritere('critNumArrivee')
  const setCritNomArrivee = poserCritere('critNomArrivee')
  const setCritReferences = poserCritere('critReferences')
  const setCritMode = poserCritere('critMode')
  const setCritCase = poserCritere('critCase')
  const setCritDu = poserCritere('critDu')
  const setCritAu = poserCritere('critAu')
  const setCritPaiement = poserCritere('critPaiement')
  const setCritNonNumerise = poserCritere('critNonNumerise')
  const topMax = useNombreRepere('nombre maxi', 50)
  // null tant que le pont n'a pas repondu : ni ligne ni « aucune arrivee ».
  const [vue, setVue] = useState<VueArrivee | null>(null)
  // La ligne depliee par son chevron (une a la fois).
  const [ouverte, setOuverte] = useState<string | null>(null)
  // « Enregistrer un pli » : son panneau ouvert, ce que l'agent y a CHANGE (mode, date aaaa-mm-jj, demandes), ce qu'il propose, son compte
  // rendu, l'envoi en cours, la relecture ; les editions du dernier geste (celles du pli, ou le registre produit).
  const [pliOuvert, setPliOuvert] = useRepere('pli ouvert', false)
  const [pli, setPli] = useBrouillon<Partial<PliSaisi>>('pli', {})
  const [choix, setChoix] = useState<VueChoixPli | null>(null)
  const [editions, setEditions] = useState<EditionGesteVue[]>([])
  const [annonce, setAnnonce] = useState<CompteRendu>(null)
  const [envoi, setEnvoi] = useState(false)
  const [relecture, setRelecture] = useState(0)

  useEffect(() => {
    let perime = false
    void appeler<VueArrivee>('EcranArrivee.Trouver', pourLePont(criteres, topMax.valeur)).then((v) => { if (!perime) setVue(v) })
    return () => { perime = true }
  }, [criteres, topMax.valeur, relecture])

  const trouvees = vue?.lignes ?? []

  // « Aller a une arrivee… » (Ctrl K) : filtre la liste AFFICHEE, sans toucher aux criteres du pont.
  const [filtreRapide, setFiltreRapide] = useRepere('filtre rapide', '')
  const cherche = filtreRapide.trim()
  const chercheNormal = normaliser(cherche)
  const trouveesAvecCle = trouvees.map((a, i) => ({ a, cle: `${i}:${a.numero}` }))
  const afficheesAvecCle = cherche === '' ? trouveesAvecCle : trouveesAvecCle.filter(({ a }) => normaliser(
    [a.numero, a.nom, a.references, a.numDemande, a.typeDemande, a.case, a.utilisateur].join(' ')).includes(chercheNormal))
  const affichees = afficheesAvecCle.map((x) => x.a)
  const selection = useSelectionListe(afficheesAvecCle.map((x) => x.cle))
  const cochees = afficheesAvecCle.filter((x) => selection.estCochee(x.cle)).map((x) => x.a)

  // Les vues : les preposees, puis celles de la session. Leur compte est demande au pont, critere par critere,
  // avec la meme limite d'affichage : c'est le nombre de lignes que la vue MONTRERAIT.
  const { vues, active: vueActive, enregistrer: enregistrerVue } = useVuesDeSession('Arrivee', VuesPrereglees, criteres, memesCriteres)
  const [comptes, setComptes] = useState<number[] | null>(null)
  const cleVues = JSON.stringify(vues.map((v) => v.criteres))
  useEffect(() => {
    let perime = false
    Promise.all((JSON.parse(cleVues) as CriteresArrivee[]).map((c) =>
      appeler<VueArrivee>('EcranArrivee.Trouver', pourLePont(c, topMax.valeur)).then((v) => v.lignes.length))).then(
      (c) => { if (!perime) setComptes(c) },
      // Sans reponse, les puces restent sans compte.
      () => { if (!perime) setComptes(null) })
    return () => { perime = true }
  }, [cleVues, topMax.valeur])

  /**
   * Une arrivee mene a SA demande. Toutes n en ont pas : un pli peut
   * arriver avant qu une demande soit creee (colis, navette interne).
   */
  function ouvrir(a: LigneArrivee) {
    if (a.numDemande.trim() === '') return
    ouvrirDemande(a.numDemande)
  }

  function effacer() {
    poserCriteres(SansCritere)
    topMax.poser(50)
  }

  // Les chiffres de la tete, des cartes et du pied : sur la liste AFFICHEE.
  const aNumeriser = affichees.filter((a) => !a.numerise).length
  const avecPaiement = affichees.filter((a) => a.paiementJoint).length
  const modes = vue?.modes ?? []
  const parMode = (libelle: string) => affichees.filter((a) => a.modeLisible === libelle).length

  function ouvrirSaisie() {
    setAnnonce(null)
    setEditions([])
    setPliOuvert(true)
  }
  function fermerSaisie() {
    setPliOuvert(false)
    setPli({})
  }
  // Les types et les agents se lisent des que le panneau est ouvert, par l'agent ou par la reouverture du programme.
  const choixALire = pliOuvert && choix === null
  useEffect(() => {
    if (!choixALire) return
    let perime = false
    const poser = (c: VueChoixPli) => { if (!perime) setChoix(c) }
    void appeler<VueChoixPli>('EcranArrivee.Choix').then(poser, () => poser({ mode: 'erreur', message: "Le pont n'a pas répondu.", types: [], agents: [] }))
    return () => { perime = true }
  }, [choixALire])

  const modePropose = modes.some((m) => m.code === ModeSaisieParDefaut) ? ModeSaisieParDefaut : (modes[0]?.code ?? '')
  const saisie: PliSaisi | null = pliOuvert ? { mode: pli.mode ?? modePropose, date: pli.date ?? '', demandes: pli.demandes ?? [DemandeVide] } : null
  const poserDemandes = (demandes: DemandeSaisie[]) => setPli(({ demandes: _avant, ...reste }) =>
    demandes.length === 1 && demandes[0] && estVide(demandes[0]) ? reste : { ...reste, demandes })

  const types = choix?.types ?? []
  const numerisable = (reference: string) => types.some((t) => t.reference === reference && t.numerisation)
  function changerDemande(i: number, d: Partial<DemandeSaisie>) {
    if (!saisie) return
    const demandes = saisie.demandes.map((x, k) => {
      if (k !== i) return x
      const nouvelle = { ...x, ...d }
      // RIG v2 decoche et grise « Numerisation » sur un type qui ne l'ouvre pas (OPE_DEMANDE.cs:228-246) ; tant que les types ne sont pas
      // lus, on n'en sait rien : la numerisation revenue reste.
      return types.length === 0 || numerisable(nouvelle.typeDemande) ? nouvelle : { ...nouvelle, numerisation: false, utilisateurDesigne: '' }
    })
    poserDemandes(demandes)
  }

  /** Un geste du serveur : son compte rendu, ses editions ; fait, la liste relit la base sur le numero d'arrivee donne. */
  async function jouer(geste: () => Promise<ResultatGesteVue>, relire: boolean) {
    setEnvoi(true)
    try {
      const r = await geste()
      setAnnonce(r.fait || r.sansEcrivain ? r.message : { refus: r.message })
      setEditions(r.fait ? (r.editions ?? []) : [])
      if (r.fait && relire) {
        fermerSaisie()
        poserCriteres({ ...SansCritere, critNumArrivee: r.ids[0] ?? '' })
        setRelecture((n) => n + 1)
      }
    } catch {
      setAnnonce({ refus: "Le pont n'a pas répondu : rien n'est enregistré." })
    } finally {
      setEnvoi(false)
    }
  }
  const enregistrer = () => { if (saisie) void jouer(() => appeler<ResultatGesteVue>('EcranArrivee.EnregistrerPli', saisie), true) }
  const editerRegistre = () => void jouer(() => appeler<ResultatGesteVue>('EcranArrivee.Registre', pourLePont(criteres, topMax.valeur)), false)

  function exporter() {
    exporterCsv('arrivees.csv', EntetesArrivees, affichees.map(ligneArriveeCsv))
  }

  return (
    <div className="rig-proc__corps" data-saisie-tenue="">

      <aside className="rig-criteres rig-panneau">
        <Intitule className="rig-kicker" style={{ marginBottom: 'var(--rig-esp-3)' }}>Filtres</Intitule>

        <label className="rig-saisie-champ">
          <span className="rig-saisie-champ__libelle">Arrivée</span>
          <input className="rig-saisie-champ__saisie" placeholder="n° arrivée ou n° demande"
                 value={critNumArrivee} onChange={(e) => setCritNumArrivee(e.target.value)} />
          <span className="rig-saisie-champ__colonne">ARRV_NUM_ARRIVEE</span>
        </label>

        <label className="rig-saisie-champ">
          <span className="rig-saisie-champ__libelle">Nom</span>
          <input className="rig-saisie-champ__saisie" placeholder="expéditeur"
                 value={critNomArrivee} onChange={(e) => setCritNomArrivee(e.target.value)} />
          <span className="rig-saisie-champ__colonne">ARRV_NOM</span>
        </label>

        <label className="rig-saisie-champ">
          <span className="rig-saisie-champ__libelle">Références</span>
          <input className="rig-saisie-champ__saisie" placeholder="n de suivi, référence"
                 value={critReferences} onChange={(e) => setCritReferences(e.target.value)} />
          <span className="rig-saisie-champ__colonne">ARRV_REFERENCES</span>
        </label>

        <label className="rig-saisie-champ">
          <span className="rig-saisie-champ__libelle">Mode d'arrivée</span>
          <select className="rig-saisie-champ__saisie" value={critMode} onChange={(e) => setCritMode(e.target.value)}>
            <option value="">Tous</option>
            {(vue?.modes ?? []).map((m) => (
              <option key={m.code} value={m.code}>{m.libelle}</option>
            ))}
          </select>
          <span className="rig-saisie-champ__colonne">ARRV_MODE_ARRIVEE · dbo.MODE_ARRIVEE</span>
        </label>

        <div className="rig-criteres__bloc">
          <Intitule className="rig-kicker">Date d'arrivée</Intitule>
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

        <label className="rig-saisie-champ">
          <span className="rig-saisie-champ__libelle">Case courrier</span>
          <input className="rig-saisie-champ__saisie" placeholder="C-01"
                 value={critCase} onChange={(e) => setCritCase(e.target.value)} />
          <span className="rig-saisie-champ__colonne">ARRV_CASE_COURRIER</span>
        </label>

        <div className="rig-criteres__bloc">
          <button className={`rig-bascule${critPaiement ? ' rig-bascule--actif' : ''}`}
                  onClick={() => setCritPaiement(!critPaiement)}>
            <span className="rig-bascule__temoin"></span>
            <span>Paiement joint</span>
          </button>
          <button className={`rig-bascule${critNonNumerise ? ' rig-bascule--actif' : ''}`}
                  onClick={() => setCritNonNumerise(!critNonNumerise)}>
            <span className="rig-bascule__temoin"></span>
            <span>Reste à numériser</span>
          </button>
        </div>

        <label className="rig-saisie-champ">
          <span className="rig-saisie-champ__libelle">Nombre maxi. d'arrivées affichées</span>
          <input className="rig-saisie-champ__saisie" type="number" min="1" max="500"
                 value={topMax.texte} onChange={(e) => topMax.saisir(e.target.value)} />
        </label>

        <div className="rig-criteres__actions">
          <button className="rig-bouton" onClick={effacer}>Effacer</button>
        </div>
      </aside>

      <ListeModerne etiquette="Courrier arrivé">
        <EnteteListe titre="Courrier arrivé"
                     synthese={vue && <>{affichees.length}{' affichée(s) sur '}{vue.total}{' · '}<b>{aNumeriser}</b>{' à numériser · '}
                       <b>{avecPaiement}</b>{' avec paiement'}</>}
                     filtre={{ valeur: filtreRapide, changer: setFiltreRapide, indication: 'Aller à une arrivée…',
                               valider: () => { if (affichees.length === 1) ouvrir(affichees[0]!) } }} />

        {vue && <ProvenanceEcran mode={vue.mode} message={vue.message} quoi="Arrivées" />}

        {vue && (
          <CartesChiffrees cartes={[
            { cle: 'modes', titre: 'Modes d\'arrivée', valeur: affichees.length, complement: affichees.length > 1 ? 'arrivées' : 'arrivée',
              ...(critMode !== '' ? { choisir: () => setCritMode(''), indication: 'Tous les modes' } : {}),
              // Seuls les modes presents (ou le mode choisi) : la legende des huit modes noierait la carte.
              segments: modes.filter((m) => parMode(m.libelle) > 0 || m.code === critMode).map((m) => ({
                cle: m.code, libelle: m.libelle, teinte: teinteModeArrivee(m.libelle),
                valeur: parMode(m.libelle), texte: String(parMode(m.libelle)),
                actif: critMode === m.code, choisir: () => setCritMode(critMode === m.code ? '' : m.code),
              })) },
            { cle: 'a-numeriser', titre: 'Reste à numériser', valeur: aNumeriser, complement: `sur ${affichees.length}`,
              teinte: 'orange',
              actif: critNonNumerise, choisir: () => setCritNonNumerise(!critNonNumerise),
              indication: critNonNumerise ? 'Toutes les arrivées' : 'Seulement les arrivées à numériser' },
            { cle: 'paiement', titre: 'Paiement joint', valeur: avecPaiement, complement: `sur ${affichees.length}`,
              teinte: 'vert',
              actif: critPaiement, choisir: () => setCritPaiement(!critPaiement),
              indication: critPaiement ? 'Toutes les arrivées' : 'Seulement les arrivées avec paiement joint' },
          ]} />
        )}

        <VuesListe vues={vues.map((v, i) => ({ cle: v.cle, libelle: v.libelle, compte: comptes?.[i] }))} active={vueActive}
                   choisir={(cle) => { const v = vues.find((x) => x.cle === cle); if (v) poserCriteres(v.criteres) }}
                   enregistrer={enregistrerVue}>
          <button type="button" className="rig-lm-outil rig-lm-outil--fort" disabled={saisie !== null} onClick={ouvrirSaisie}>
            Enregistrer un pli
          </button>
          <button type="button" className="rig-lm-outil" disabled={envoi || trouvees.length === 0} onClick={editerRegistre}
                  title="Le registre des arrivées que les filtres trouvent, en PDF">
            Éditer le registre
          </button>
          <button type="button" className="rig-lm-outil" disabled={affichees.length === 0} onClick={exporter}>Exporter</button>
        </VuesListe>

        {saisie && (
          <div role="group" aria-label="Nouveau pli" className="rig-registre-fiche">
            {choix && choix.mode !== 'serveur' && choix.message && <p className="rig-eg-note" role="note">{choix.message}</p>}
            <MosaiqueDe groupes={[
              { titre: 'Le pli', champs: 2, teinte: 'bleu', contenu: (
                <div className="rig-bloc__champs">
                  <label className="rig-saisie-champ">
                    <span className="rig-saisie-champ__libelle">Mode d'arrivée</span>
                    <select className="rig-saisie-champ__saisie" aria-label="Mode du pli" value={saisie.mode}
                            onChange={(e) => setPli((avant) => avecChamp(avant, 'mode', e.target.value, modePropose))}>
                      {modes.map((m) => <option key={m.code} value={m.code}>{m.libelle}</option>)}
                    </select>
                  </label>
                  <label className="rig-saisie-champ">
                    <span className="rig-saisie-champ__libelle">Date d'arrivée (vide : aujourd'hui)</span>
                    <input className="rig-saisie-champ__saisie" type="date" aria-label="Date du pli" value={saisie.date}
                           onChange={(e) => setPli((avant) => avecChamp(avant, 'date', e.target.value, ''))} />
                  </label>
                </div>
              ) },
              ...saisie.demandes.map((d, i) => ({ titre: `Demande ${i + 1}`, champs: 6, teinte: 'orange' as const, contenu: <>
                <div className="rig-bloc__champs" role="group" aria-label={`Demande ${i + 1} du pli`}>
                  <label className="rig-saisie-champ">
                    <span className="rig-saisie-champ__libelle">Type de demande</span>
                    <select className="rig-saisie-champ__saisie" aria-label={`Type de la demande ${i + 1}`} value={d.typeDemande}
                            onChange={(e) => changerDemande(i, { typeDemande: e.target.value })}>
                      <option value="">—</option>
                      {types.map((t) => <option key={t.reference} value={t.reference}>{t.nom}</option>)}
                    </select>
                  </label>
                  <label className="rig-saisie-champ">
                    <span className="rig-saisie-champ__libelle">Nom de la demande</span>
                    <input className="rig-saisie-champ__saisie" aria-label={`Nom de la demande ${i + 1}`} value={d.nom}
                           onChange={(e) => changerDemande(i, { nom: e.target.value })} />
                  </label>
                  <label className="rig-saisie-champ">
                    <span className="rig-saisie-champ__libelle">N° dossier (gestion)</span>
                    <input className="rig-saisie-champ__saisie" aria-label={`Dossier de la demande ${i + 1}`} placeholder="2020B00030" value={d.dossier}
                           onChange={(e) => changerDemande(i, { dossier: e.target.value })} />
                  </label>
                  <label className="rig-eg-case">
                    <input type="checkbox" aria-label={`Numérisation de la demande ${i + 1}`} checked={d.numerisation}
                           disabled={!numerisable(d.typeDemande)} onChange={(e) => changerDemande(i, { numerisation: e.target.checked })} />
                    <span>Numérisation</span>
                  </label>
                  {d.numerisation && (
                    <label className="rig-saisie-champ">
                      <span className="rig-saisie-champ__libelle">Utilisateur désigné</span>
                      <select className="rig-saisie-champ__saisie" aria-label={`Utilisateur désigné de la demande ${i + 1}`} value={d.utilisateurDesigne}
                              onChange={(e) => changerDemande(i, { utilisateurDesigne: e.target.value })}>
                        <option value="">—</option>
                        {(choix?.agents ?? []).map((a) => <option key={a.idV2} value={String(a.idV2)}>{a.nom}</option>)}
                      </select>
                    </label>
                  )}
                  <label className="rig-eg-case">
                    <input type="checkbox" aria-label={`Attestation de dépôt de la demande ${i + 1}`} checked={d.attestationDepot}
                           onChange={(e) => changerDemande(i, { attestationDepot: e.target.checked })} />
                    <span>Attestation de dépôt</span>
                  </label>
                </div>
                {saisie.demandes.length > 1 && (
                  <div className="rig-registre-gestes rig-gestes-hauts">
                    <button type="button" className="rig-lm-outil" aria-label={`Retirer la demande ${i + 1}`}
                            onClick={() => poserDemandes(saisie.demandes.filter((_, k) => k !== i))}>Retirer</button>
                  </div>
                )}
              </> })),
            ]} />
            <div className="rig-registre-gestes rig-gestes-hauts">
              <button type="button" className="rig-lm-outil" disabled={saisie.demandes.length >= DemandesAuPlus}
                      onClick={() => poserDemandes([...saisie.demandes, DemandeVide])}>Ajouter une demande</button>
              <button type="button" className="rig-lm-outil rig-lm-outil--fort" disabled={envoi} onClick={enregistrer}>Enregistrer</button>
              <button type="button" className="rig-lm-outil" disabled={envoi} onClick={fermerSaisie}>Annuler</button>
            </div>
          </div>
        )}
        <Annonce texte={annonce} />
        <TableauEditionsGeste editions={editions} />

        <div className="rig-table-cadre">
          <table className="rig-table rig-lm-table">
            <colgroup>
              <col style={{ width: 34 }} /><col style={{ width: 30 }} /><col /><col style={{ width: '13%' }} /><col style={{ width: '15%' }} />
              <col style={{ width: '14%' }} /><col style={{ width: '17%' }} /><col style={{ width: 34 }} />
            </colgroup>
            <thead>
              <tr>
                <EnteteCase etat={selection.etat} basculer={selection.basculerToutes} desactive={affichees.length === 0} />
                <th aria-label="Déplier"></th>
                <th>Expéditeur</th>
                <th>Mode</th>
                <th>N° Demande</th>
                <th>Numérisation</th>
                <th>Date et heure</th>
                <th aria-label="Actions"></th>
              </tr>
            </thead>
            <tbody>
              {afficheesAvecCle.map(({ a, cle }) => {
                const liee = a.numDemande.trim() !== ''
                const estOuverte = ouverte === cle
                const cochee = selection.estCochee(cle)
                const classe = [a.numerise ? '' : 'rig-table__ligne--alerte', liee ? '' : 'rig-table__ligne--inerte',
                                estOuverte ? 'rig-lm-ouverte' : '', cochee ? 'rig-lm-cochee' : ''].filter((c) => c !== '').join(' ')
                const actionDemande: ActionLigne = { libelle: 'Ouvrir la demande', fort: true, desactive: !liee, agir: () => ouvrir(a) }
                return (
                  <Fragment key={cle}>
                  <tr className={classe || undefined}
                      title={liee ? `Ouvrir la demande ${a.numDemande}` : 'Aucune demande rattachée à cette arrivée'}
                      onClick={() => ouvrir(a)}>
                    <CelluleCase cochee={cochee} basculer={(plage) => selection.basculer(cle, plage)} libelle={`Cocher l'arrivée ${a.numero}`} />
                    <CelluleChevron ouverte={estOuverte} basculer={() => setOuverte(estOuverte ? null : cle)} />
                    <CelluleIdentite nom={a.nom}
                                     objet={<>{a.typeDemande}{a.typeDemande !== '' ? ' · ' : ''}<span>{a.numero}</span></>} />
                    <td title={a.modeLisible}><Pastille teinte={teinteModeArrivee(a.modeLisible)}>{a.modeLisible}</Pastille></td>
                    <td className="rig-table__mono">
                      {liee ? a.numDemande : <span className="rig-table__sans">non rattachée</span>}
                    </td>
                    <td>{a.numerise ? <PointEtat teinte="vert">faite</PointEtat> : <PointEtat teinte="orange">a faire</PointEtat>}</td>
                    <td className="rig-table__mono">{a.horodatage}</td>
                    <td className="rig-lm-cellule-menu">
                      <MenuLigne libelle={`Actions de l'arrivée ${a.numero}`} actions={[
                        actionDemande,
                        { libelle: estOuverte ? 'Replier la ligne' : 'Déplier la ligne', agir: () => setOuverte(estOuverte ? null : cle) },
                      ]} />
                    </td>
                  </tr>
                  {estOuverte && (
                    <LigneDetail nom={a.nom} precisions={a.numero} fermer={() => setOuverte(null)}
                                 colonnes={NbColonnes} actions={[actionDemande]} champs={[
                      { libelle: 'N° Arrivée', valeur: a.numero },
                      { libelle: 'Références', valeur: a.references },
                      { libelle: 'Case', valeur: a.case },
                      { libelle: 'Paiement joint', valeur: a.paiementJoint ? 'oui' : 'non' },
                      { libelle: 'Type de demande', valeur: a.typeDemande },
                      { libelle: 'Utilisateur désigné', valeur: a.utilisateur },
                      { libelle: 'Attestation', valeur: a.attestation ? 'oui' : 'non' },
                    ]} />
                  )}
                  </Fragment>
                )
              })}
              {vue && trouvees.length === 0 && (
                <tr>
                  <td colSpan={NbColonnes} className="rig-table__vide">
                    Aucune arrivée ne répond à ces filtres.
                  </td>
                </tr>
              )}
              {trouvees.length > 0 && affichees.length === 0 && (
                <tr><td colSpan={NbColonnes} className="rig-table__vide">
                  {`Aucune des ${trouvees.length} arrivées ne contient « ${cherche} ».`}
                </td></tr>
              )}
            </tbody>
          </table>
        </div>

        <BarreSelection nombre={cochees.length} vider={selection.vider}
                        actions={actionsExportCopie({ fichier: 'arrivees-selection.csv', entetes: EntetesArrivees, lignes: () => cochees.map(ligneArriveeCsv) })} />

        <PiedListe aide="Clic sur une arrivée pour ouvrir sa demande.">
          <span><b>{affichees.length}</b>{affichees.length > 1 ? ' arrivées affichées' : ' arrivée affichée'}</span>
          <span>À numériser <b>{aNumeriser}</b></span>
          <span>Paiement joint <b>{avecPaiement}</b></span>
        </PiedListe>
      </ListeModerne>
    </div>
  )
}
