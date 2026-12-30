// Ecran de la procedure PROC_DEMANDE.
// Motif de RIG v2 : CRITERES DE RECHERCHE a gauche, RESULTATS a droite
// (PROC_DEMANDE/RECHERCHE/OPE_SEARCH.cs et PROC_DEMANDE/RESULTATS).
// Les colonnes viennent de PROC_DEMANDE/DemandeDataGridView.cs.
//
// Porte depuis Components/Ecrans/EcranDemandes.razor (lot 3) : meme balisage,
// memes classes CSS. Le filtre et l'etat AFFICHE (la validation au controle
// final prime) sont calcules par Pont/EcranDemandes.cs sur JeuDemo.Demandes.
// La coquille .razor passe la liste des dossiers valides (sa fonction EstValide
// ne traverse pas vers React) et recoit ouvrir.
//
// BASE DU GREFFE (plan « RIG v3 100 % fonctionnel », lot 17, 26/11/2026) : branche au serveur, le pont lit les demandes
// dans la base du greffe (Pont/EcranDemandesBase.cs, filtres de RIG v2 cites dans Serveur/Socle/EcransMain/LectureDemandes.cs) ;
// sans serveur, JeuDemo s'affiche marque « exemple » (ProvenanceEcran). La mise en page ne change pas.
//
// LISTE MODERNE « Tout reuni » (24/11/2026, plan des listes modernes, lot 3) : les resultats prennent les briques
// de composants/ListeModerne.tsx. Tete (synthese, « Aller a une demande… » Ctrl K qui filtre la liste affichee,
// Entree ouvre le dossier si une seule demande reste), trois cartes qui POSENT les criteres existants (etats,
// « En cours uniquement », « Alerte uniquement »), des vues = jeux de criteres de gauche, export CSV. Le tableau
// passe a UNE ligne par demande (Demande, Traitement, Etat, Creation, Utilisateur) ; N Demande, N Dossier, Siren,
// Client, En cours et Date de validation sont dans la ligne depliee par le chevron. Les criteres, le clic qui
// ouvre le dossier et la ligne en alerte ne changent pas. Les vues ajoutees vivent le temps de la SESSION
// (decision du lot 1 : aucun reglage d'ecran ne les porte).
//
// SUPPRIMER L'ETAT EN COURS (plan « RIG v3 complet, mesure par le banc du parcours complet », lot 7, 28/11/2026) : le menu de la
// ligne porte le menu de la grille de RIG v2 (OPE_RESULTATS.tsmiDeleteEtatEnCoursDemande_Click), offert pour une demande EN COURS ;
// le pont le fait ecrire par le serveur (Pont/EcranDemandesBase.cs, Serveur/Socle/EcransMain/EcritureDemandes.cs). Fait, la liste est
// RELUE ; refuse, le motif s'affiche en refus.
//
// UNE LIGNE PAR DEMANDE (/draft du 17/12/2026, conv-2696, « La barre » ; la selection vient de celui du 09/12, conv-2427) :
// l'etat en tete, la societe en gras puis « objet · numero », le traitement puis « Dossier N », la date de creation puis
// l'utilisateur ; au bout, le rond
// « ouvrir », le menu « … » et le chevron. Les titres Etat, Demande, Traitement et Creation trient la liste affichee
// (la colonne triee en accent). Une case ronde coche plusieurs demandes ; la barre noire agit alors sur elles :
// « Supprimer l'etat en cours » (sur celles qui sont en cours) et « Exporter la selection ». Le traitement se lit en
// texte, plus en pastille de couleur, comme la maquette choisie.
//
// LE TRAITEMENT D'UNE DEMANDE (plan « Reconstruction de RIG — phase 3 », lot 2, 18/12/2026 ; demandes/TraitementDemande.tsx) : le menu de
// la ligne porte « Modifier la demande » (TRA-001, MDEMANDE), « Corriger la demande » (XDEMANDE), « Rapport de la demande » (TRA-002, RAP_DEM) et « Traiter » (TRA-021, la
// reprise la ou on l'a laissee) du menu de la grille de RIG v2 (OPE_RESULTATS.cs:380-404) ; chacun s'ouvre dans la ligne depliee. Le
// bouton « Activité des agents » des filtres ouvre le controle d'activite (TRA-002, CTRLACT) au-dessus des resultats.
//
// OUVERT SUR UNE DEMANDE (lot 48 du plan-78e3a1ea, TRA-005 CA06, 22/12/2026) : le clic sur une arrivee et la palette (un n° de demande)
// ouvrent cet ecran sur ELLE (propriete demande, Pont/PlanTravailVue.cs OuvrirDemande) : le critere « Demande » la cherche, et des que la
// liste la montre, sa ligne se deplie une fois sur sa fiche (« Modifier la demande », lue par EcranDemandes.Fiche). Aucun ecran a part.
//
// LE PROGRAMME ROUVERT (plan-faba250a, lot 6, 22/12/2026) : la demande en cours de correction revient ouverte avec ses champs changes
// (demandes/TraitementDemande.tsx), dans la meme recherche. Les criteres sont des reperes : ils reviennent avec elle, jamais seuls.

import { Fragment, useEffect, useState } from 'react'
import { appeler } from '../pont'
// « Rattacher à une affaire… » (TRA-006, plan « Reconstruction de RIG — phase 3 », lot 7) : la recherche d'affaire de RIG v2 (RECHAFF) sur
// la demande cochee ; faite, la liste relit la base.
import { RechercheAffaire } from './affaires/RechercheAffaire'
import { useRepere } from '../brouillons'
import { useNombreRepere } from './guichet/saisie'
import { dateSaisie } from '../saisie'
import type { ContexteDossierVue } from '../plan/types'
import {
  BarreSelection, BoutonOuvrir, CartesChiffrees, CelluleCase, CelluleChevron, CelluleDouble, CelluleIdentite, EnteteCase,
  EnteteListe, LigneDetail, ListeModerne, MenuLigne, PiedListe, PointEtat, VuesListe, actionsExportCopie, exporterCsv, normaliser,
  useSelectionListe,
  useVuesDeSession, type ActionLigne, type Teinte, type VueEnregistree,
} from '../composants/ListeModerne'
import { EnteteTriable } from '../composants/EnteteTriable'
import { ProvenanceEcran, type ModeLecture } from '../provenance'
import { Annonce, type CompteRendu, type ResultatGesteVue } from './formes/commun'
import { PanneauActivite, PanneauModifier, PanneauRapport, PanneauReprise, type RepriseDemande } from './demandes/TraitementDemande'
import { Intitule } from '../composants/Vignette'

export interface LigneDemande {
  numero: string
  nom: string
  dossier: string
  siren: string
  client: string
  traitement: string
  /** L'etat AFFICHE : « Validee » des que le dossier a passe le controle final. */
  etat: string
  statut: string
  enCours: boolean
  creation: string
  validation: string
  utilisateur: string
  alerte: boolean
  /** Le traitement nomme par son ecran (« Depots judiciaires ») : c'est lui qui s'affiche,
   *  jamais le code (Pont/EcranDemandes.cs : LibelleTraitement). */
  traitementLibelle: string
}

export interface VueDemandes {
  /** Les codes des traitements : la valeur du filtre « Processus ». */
  traitements: string[]
  etats: string[]
  lignes: LigneDemande[]
  total: number
  /** Le nom de chaque traitement, dans l'ordre des codes : ce que la liste montre. */
  libellesTraitements: string[]
  /** D'ou viennent les lignes (Pont/LectureEcranMain.cs) ; le motif d'une panne. */
  mode?: ModeLecture
  message?: string | null
}

export interface ProprietesEcranDemandes {
  /** Les dossiers qui ont passe le controle final (EstValide de Home.razor). */
  valides: string[]
  /** Remonte le numero du dossier a ouvrir dans la visionneuse. */
  ouvrir: (numero: string) => void
  /** L'affaire d'ou l'ecran a ete ouvert (page du dossier) ; absent ou null depuis l'accueil. */
  dossier?: ContexteDossierVue | null
  /** La demande sur laquelle l'ecran a ete ouvert (une arrivee, la palette) ; absente ou null sinon. */
  demande?: string | null
}

/** Les criteres de gauche, tels que saisis. « Nombre maxi. » n'en est pas : c'est une limite d'affichage. */
export interface CriteresDemandes {
  critDemande: string
  critClient: string
  critProcessus: string
  critDu: string
  critAu: string
  critEtats: string[]
  critAlerte: boolean
  critEnCours: boolean
}

const SansCritere: CriteresDemandes = {
  critDemande: '', critClient: '', critProcessus: '', critDu: '', critAu: '', critEtats: [], critAlerte: false, critEnCours: false,
}

/** Ce que le pont recoit (Pont/EcranDemandes.cs, CriteresDemandes) : les dates vides deviennent null. */
function pourLePont(c: CriteresDemandes, topMax: number) {
  return {
    critDemande: c.critDemande, critClient: c.critClient, critProcessus: c.critProcessus,
    critDu: dateSaisie(c.critDu), critAu: dateSaisie(c.critAu),
    critEtats: c.critEtats, critAlerte: c.critAlerte, critEnCours: c.critEnCours, critTopMax: topMax,
  }
}

function memesCriteres(a: CriteresDemandes, b: CriteresDemandes): boolean {
  return a.critDemande === b.critDemande && a.critClient === b.critClient && a.critProcessus === b.critProcessus
    && a.critDu === b.critDu && a.critAu === b.critAu && a.critAlerte === b.critAlerte && a.critEnCours === b.critEnCours
    && [...a.critEtats].sort().join('|') === [...b.critEtats].sort().join('|')
}

/** Les vues toujours la : les criteres d'etat de l'ecran, preposes. */
export const VuesPrereglees: VueEnregistree<CriteresDemandes>[] = [
  { cle: 'toutes', libelle: 'Toutes', criteres: SansCritere },
  { cle: 'en-cours', libelle: 'En cours', criteres: { ...SansCritere, critEnCours: true } },
  { cle: 'alerte', libelle: 'En alerte', criteres: { ...SansCritere, critAlerte: true } },
  { cle: 'validees', libelle: 'Validees', criteres: { ...SansCritere, critEtats: ['Validee'] } },
]

/**
 * La teinte d'un etat de demande : la meme dans la ligne et dans la carte des etats. Les cles sont les libelles sans casse
 * ni accents (normaliser) : la demonstration ecrit « Validee » (JeuDemo.EtatsDemande), la base « Validée » (ETAT_DEMANDE).
 */
const TeinteEtat: Record<string, Teinte> = { 'en saisie': 'bleu', 'en controle': 'orange', validee: 'vert', rejetee: 'rouge' }
const teinteDEtat = (etat: string): Teinte => TeinteEtat[normaliser(etat)] ?? 'gris'

/** Les vues preposees, la vue « Validees » sur le libelle de l'etat valide tel que le pont le rend (« Validée » en base). */
function vuesPreposees(etats: readonly string[]): VueEnregistree<CriteresDemandes>[] {
  const validee = etats.find((e) => normaliser(e) === 'validee')
  return validee === undefined ? VuesPrereglees
    : VuesPrereglees.map((v) => (v.cle === 'validees' ? { ...v, criteres: { ...v.criteres, critEtats: [validee] } } : v))
}

/** Les colonnes qui trient la liste affichee, et la valeur comparee de chacune. */
type CleTri = 'etat' | 'demande' | 'traitement' | 'creation'
/** « 01/09/2026 » se compare en « 20260901 » ; un texte d'une autre forme, tel quel. */
const dateTriable = (jour: string) => jour.replace(/^(\d{2})\/(\d{2})\/(\d{4})/, '$3$2$1')
const ValeurDeTri: Record<CleTri, (d: LigneDemande) => string> = {
  etat: (d) => normaliser(d.etat),
  demande: (d) => normaliser(identiteDemande(d.nom).societe),
  traitement: (d) => normaliser(d.traitementLibelle),
  creation: (d) => dateTriable(d.creation),
}
const ColonnesTriables: ReadonlyArray<readonly [libelle: string, cle: CleTri]> =
  [['Etat', 'etat'], ['Demande', 'demande'], ['Traitement', 'traitement'], ['Creation', 'creation']]

/** La societe et l'objet d'une demande : « Modification - SCI DU PARC » -> SCI DU PARC, Modification. */
export function identiteDemande(nom: string): { societe: string; objet: string } {
  const tiret = nom.indexOf(' - ')
  return tiret < 0 ? { societe: nom, objet: '' } : { societe: nom.slice(tiret + 3), objet: nom.slice(0, tiret) }
}

/** Les colonnes de la carte : case, Etat, Demande, Traitement, Creation (et utilisateur), actions, chevron. */
const NbColonnes = 7

export function EcranDemandes({ valides, ouvrir, dossier = null, demande = null }: ProprietesEcranDemandes) {
  // Ouvert depuis une affaire : ses demandes, cherchees par son numero dans le
  // critere « Demande » (une demande RCS porte le numero de son dossier,
  // JeuDemo.Demandes), sans saisie. Ouvert sur une demande : elle, par son numero.
  // « Effacer » le vide, comme tout critere.
  const [critDemande, setCritDemande] = useRepere('demande cherchée', demande ?? dossier?.numero ?? '')
  const [critClient, setCritClient] = useRepere('client', '')
  const [critProcessus, setCritProcessus] = useRepere('processus', '')
  const [critDu, setCritDu] = useRepere('du', '')
  const [critAu, setCritAu] = useRepere('au', '')
  const [critAlerte, setCritAlerte] = useRepere('alerte', false)
  const [critEnCours, setCritEnCours] = useRepere('en cours', false)
  const [critEtats, setCritEtats] = useRepere<string[]>('états', [])
  const topMax = useNombreRepere('nombre maxi.', 50)
  // null tant que le pont n'a pas repondu : ni ligne ni « aucune demande ».
  const [vue, setVue] = useState<VueDemandes | null>(null)
  // La ligne depliee par son chevron (une a la fois), par sa cle stable (cles, plus bas).
  const [ouverte, setOuverte] = useRepere<string | null>('ligne dépliée', null)
  // « Supprimer l'etat en cours » : son compte rendu, et la relecture de la liste apres un geste fait.
  const [annonce, setAnnonce] = useState<CompteRendu>(null)
  const [relecture, setRelecture] = useState(0)
  // Le traitement ouvert dans une ligne depliee (« Modifier la demande », « Rapport », « Traiter ») ; le controle d'activite.
  // Ce que « Traiter » a rendu n'est pas garde : le programme rouvert ne le rejoue pas.
  const [traitement, setTraitement] = useRepere<{ cle: string; numero: string; mode: 'modifier' | 'corriger' | 'rapport' | 'reprise' } | null>('traitement', null)
  const [reprise, setReprise] = useState<RepriseDemande | null>(null)
  const [activite, setActivite] = useRepere('activité des agents', false)

  const criteres: CriteresDemandes = { critDemande, critClient, critProcessus, critDu, critAu, critEtats, critAlerte, critEnCours }
  function poserCriteres(c: CriteresDemandes) {
    setCritDemande(c.critDemande)
    setCritClient(c.critClient)
    setCritProcessus(c.critProcessus)
    setCritDu(c.critDu)
    setCritAu(c.critAu)
    setCritEtats(c.critEtats)
    setCritAlerte(c.critAlerte)
    setCritEnCours(c.critEnCours)
  }

  // La liste des valides est comparee par son CONTENU : la coquille la
  // recalcule a chaque rendu de l'accueil, sans qu'elle ait change.
  const clefValides = valides.join('|')

  useEffect(() => {
    let perime = false
    void appeler<VueDemandes>('EcranDemandes.Trouver', pourLePont({
      critDemande, critClient, critProcessus, critDu, critAu, critEtats, critAlerte, critEnCours,
    }, topMax.valeur), clefValides === '' ? [] : clefValides.split('|')).then((v) => { if (!perime) setVue(v) })
    return () => { perime = true }
  }, [critDemande, critClient, critProcessus, critDu, critAu, critEtats, critAlerte, critEnCours, topMax.valeur, clefValides, relecture])

  /**
   * Le geste du menu, ou de la barre de selection sur plusieurs demandes : ecrit par le serveur, une demande apres
   * l'autre ; une demande faite au moins, la liste relit la base. Un refus s'affiche en refus, avec son motif.
   */
  async function supprimerEtatEnCours(numeros: readonly string[]) {
    const dits: string[] = []
    const refus: string[] = []
    let faits = 0
    for (const numero of numeros) {
      try {
        const r = await appeler<ResultatGesteVue>('EcranDemandes.SupprimerEtatEnCours', numero)
        if (r.fait) faits++
        if (r.fait || r.sansEcrivain) dits.push(r.message)
        else refus.push(r.message)
      } catch {
        refus.push(numeros.length === 1 ? "Le pont n'a pas répondu : rien n'est modifié."
                                        : `${numero} : le pont n'a pas répondu, rien n'est modifié.`)
      }
    }
    if (refus.length > 0) setAnnonce({ refus: refus.join(' ') })
    else setAnnonce(faits > 1 ? `${faits} demandes ne sont plus en cours.` : dits[0] ?? null)
    if (faits > 0) setRelecture((n) => n + 1)
  }

  /** « Traiter » (RIG v2 : _ReprendreProcessus) : la reprise, montree dans la ligne ; faite, la liste relit la base. */
  async function traiter(cle: string, numero: string) {
    setOuverte(cle)
    try {
      const r = await appeler<RepriseDemande>('EcranDemandes.Reprendre', numero)
      setReprise(r)
      setTraitement({ cle, numero, mode: 'reprise' })
      if (r.fait) setRelecture((n) => n + 1)
    } catch {
      setAnnonce({ refus: "Le pont n'a pas répondu : rien n'est repris." })
    }
  }
  function ouvrirTraitement(cle: string, numero: string, mode: 'modifier' | 'corriger' | 'rapport') {
    setOuverte(cle)
    setTraitement({ cle, numero, mode })
  }

  const trouvees = vue?.lignes ?? []

  // « Aller a une demande… » (Ctrl K) : filtre la liste AFFICHEE, sans toucher aux criteres du pont.
  const [filtreRapide, setFiltreRapide] = useRepere('filtre rapide', '')
  const cherche = filtreRapide.trim()
  const chercheNormal = normaliser(cherche)
  const affichees = cherche === '' ? trouvees : trouvees.filter((d) => normaliser(
    [d.numero, d.nom, d.dossier, d.siren, d.siren.replace(/\s/g, ''), d.client, d.traitementLibelle, d.utilisateur].join(' ')).includes(chercheNormal))

  // Les vues : les preposees, puis celles de la session. Leur compte est demande au pont, critere par critere,
  // avec la meme limite d'affichage : c'est le nombre de lignes que la vue MONTRERAIT.
  const { vues, active: vueActive, enregistrer: enregistrerVue } = useVuesDeSession('Demandes', vuesPreposees(vue?.etats ?? []), criteres, memesCriteres)
  const [comptes, setComptes] = useState<number[] | null>(null)
  const cleVues = JSON.stringify(vues.map((v) => v.criteres))
  useEffect(() => {
    let perime = false
    const listeValides = clefValides === '' ? [] : clefValides.split('|')
    Promise.all((JSON.parse(cleVues) as CriteresDemandes[]).map((c) =>
      appeler<VueDemandes>('EcranDemandes.Trouver', pourLePont(c, topMax.valeur), listeValides).then((v) => v.lignes.length))).then(
      (c) => { if (!perime) setComptes(c) },
      // Sans reponse, les puces restent sans compte.
      () => { if (!perime) setComptes(null) })
    return () => { perime = true }
  }, [cleVues, clefValides, topMax.valeur])

  function basculerEtat(etat: string) {
    setCritEtats((avant) => (avant.includes(etat) ? avant.filter((e) => e !== etat) : [...avant, etat]))
  }

  function effacer() {
    setCritDemande('')
    setCritClient('')
    setCritProcessus('')
    setCritDu('')
    setCritAu('')
    setCritAlerte(false)
    setCritEnCours(false)
    topMax.poser(50)
    setCritEtats([])
  }

  // Les chiffres de la tete, des cartes et du pied : sur la liste AFFICHEE.
  const enCours = affichees.filter((d) => d.enCours).length
  const alertes = affichees.filter((d) => d.alerte).length
  const etats = vue?.etats ?? []

  // Le tri par les titres de colonnes : sur la liste AFFICHEE ; null = l'ordre rendu par le pont.
  const [tri, setTri] = useRepere<{ cle: CleTri; ascendant: boolean } | null>('tri', null)
  const trier = (cle: string) => setTri((avant) => (avant?.cle === cle ? { cle, ascendant: !avant.ascendant }
                                                                         : { cle: cle as CleTri, ascendant: true }))
  const rangees = tri === null ? affichees : [...affichees].sort((a, b) => {
    const ecart = ValeurDeTri[tri.cle](a).localeCompare(ValeurDeTri[tri.cle](b))
    return tri.ascendant ? ecart : -ecart
  })

  // Ouvert sur une demande : sa ligne se deplie sur sa fiche des que la liste la montre, une seule fois (l'agent replie ensuite a sa guise).
  const [demandeMontree, setDemandeMontree] = useState(false)
  const rangDemande = demande === null || demandeMontree ? -1 : rangees.findIndex((d) => d.numero === demande)
  useEffect(() => {
    if (demande === null || rangDemande < 0) return
    setDemandeMontree(true)
    ouvrirTraitement(demande, demande, 'modifier')   // la cle de sa premiere ligne : son numero (cles, plus bas)
  }, [demande, rangDemande])

  // Les demandes cochees, dans l'ordre affiche.
  const selection = useSelectionListe(rangees.map((d) => d.numero),
    { tenues: useRepere<ReadonlySet<string>>('demandes cochées', new Set()), etablie: vue !== null })
  const cochees = rangees.filter((d) => selection.estCochee(d.numero))
  const cocheesEnCours = cochees.filter((d) => d.enCours)
  // La cle d'une ligne : son numero, pas son rang -- la liste rouverte n'est plus dans le meme ordre --, et son rang parmi les siens s'il revient.
  const rencontres = new Map<string, number>()
  const cles = rangees.map(({ numero }) => {
    const deja = rencontres.get(numero) ?? 0
    rencontres.set(numero, deja + 1)
    return deja === 0 ? numero : `${numero}:${deja}`
  })
  const fermerDetail = () => { setOuverte(null); setTraitement(null) }
  // La demande en cours de correction n'est plus dans la liste (depassee par de plus recentes, sortie du filtre) : sa saisie se montre au-dessus.
  const corrige = traitement?.mode === 'corriger'
  const horsListe = vue !== null && (traitement?.mode === 'modifier' || corrige) && ouverte === traitement.cle
    && !trouvees.some((d) => d.numero === traitement.numero) ? traitement.numero : null
  const panneauModifier = (numero: string) => (
    <PanneauModifier key={`${numero} ${corrige}`} numero={numero} correction={corrige} traitements={vue?.traitements ?? []} libellesTraitements={vue?.libellesTraitements ?? []}
                     corrigee={() => setRelecture((n) => n + 1)} />
  )
  // La demande dont on cherche l'affaire (« Rattacher à une affaire… »), ou null.
  const [aRattacher, setARattacher] = useState<string | null>(null)

  const entetesExport = ['N Demande', 'Nom de la demande', 'N Dossier', 'Siren', 'Client', 'Traitement', 'Etat', 'En cours',
                         'Date de creation', 'Date de validation', 'Utilisateur']
  const ligneExport = (d: LigneDemande) => [d.numero, d.nom, d.dossier, d.siren, d.client, d.traitementLibelle, d.etat,
                                            d.enCours ? 'oui' : '', d.creation, d.validation, d.utilisateur]
  function exporter(lignes: readonly LigneDemande[], fichier: string) {
    exporterCsv(fichier, entetesExport, lignes.map(ligneExport))
  }
  // « Copier » de la barre de selection (texte tabule collable dans Excel) : les memes colonnes que l'export.
  const [copier] = actionsExportCopie({ fichier: 'demandes-selection.csv', entetes: entetesExport, lignes: () => cochees.map(ligneExport) })

  return (
    <div className="rig-proc__corps" data-saisie-tenue="">

      <aside className="rig-criteres rig-panneau">
        <Intitule className="rig-kicker" style={{ marginBottom: 'var(--rig-esp-3)' }}>Filtres</Intitule>

        <label className="rig-saisie-champ">
          <span className="rig-saisie-champ__libelle">Demande</span>
          <input className="rig-saisie-champ__saisie" placeholder="numero ou nom"
                 value={critDemande} onChange={(e) => setCritDemande(e.target.value)} />
        </label>

        <label className="rig-saisie-champ">
          <span className="rig-saisie-champ__libelle">Client</span>
          <input className="rig-saisie-champ__saisie" placeholder="nom ou numero de compte"
                 value={critClient} onChange={(e) => setCritClient(e.target.value)} />
        </label>

        <label className="rig-saisie-champ">
          <span className="rig-saisie-champ__libelle">Processus</span>
          <select className="rig-saisie-champ__saisie" value={critProcessus} onChange={(e) => setCritProcessus(e.target.value)}>
            <option value="">Tous</option>
            {(vue?.traitements ?? []).map((trait, i) => (
              <option key={trait} value={trait}>{vue?.libellesTraitements[i] ?? trait}</option>
            ))}
          </select>
        </label>

        <div className="rig-criteres__bloc">
          <Intitule className="rig-kicker">Dates de la demande</Intitule>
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
          <Intitule className="rig-kicker">Etats de la demande</Intitule>
          {(vue?.etats ?? []).map((e) => (
            <button key={e} className={`rig-bascule${critEtats.includes(e) ? ' rig-bascule--actif' : ''}`}
                    onClick={() => basculerEtat(e)}>
              <span className="rig-bascule__temoin"></span>
              <span>{e}</span>
            </button>
          ))}
        </div>

        <div className="rig-criteres__bloc">
          <button className={`rig-bascule${critAlerte ? ' rig-bascule--actif' : ''}`}
                  onClick={() => setCritAlerte(!critAlerte)}>
            <span className="rig-bascule__temoin"></span>
            <span>Alerte uniquement</span>
          </button>
          <button className={`rig-bascule${critEnCours ? ' rig-bascule--actif' : ''}`}
                  onClick={() => setCritEnCours(!critEnCours)}>
            <span className="rig-bascule__temoin"></span>
            <span>En cours uniquement</span>
          </button>
        </div>

        <label className="rig-saisie-champ">
          <span className="rig-saisie-champ__libelle">Nombre maxi. de demandes affichees</span>
          <input className="rig-saisie-champ__saisie" type="number" min="1" max="500"
                 value={topMax.texte} onChange={(e) => topMax.saisir(e.target.value)} />
        </label>

        <div className="rig-criteres__actions">
          <button className="rig-bouton" onClick={effacer}>Effacer</button>
          <button className={`rig-bouton${activite ? ' rig-bouton--fort' : ''}`} aria-pressed={activite}
                  onClick={() => setActivite(!activite)}>Activité des agents</button>
        </div>
      </aside>

      <ListeModerne etiquette="Demandes">
        <EnteteListe titre="Resultats de la recherche"
                     synthese={vue && <>{affichees.length}{' affichee(s) sur '}{vue.total}{' · '}<b>{enCours}</b>{' en cours · '}
                       <b>{alertes}</b>{' en alerte'}</>}
                     filtre={{ valeur: filtreRapide, changer: setFiltreRapide, indication: 'Aller a une demande…',
                               valider: () => { if (affichees.length === 1) ouvrir(affichees[0]!.dossier) } }} />

        {vue && <ProvenanceEcran mode={vue.mode} message={vue.message} quoi="Demandes" />}
        <Annonce texte={annonce} />

        {activite && (
          <PanneauActivite traitements={vue?.traitements ?? []} libellesTraitements={vue?.libellesTraitements ?? []}
                           fermer={() => setActivite(false)} />
        )}

        {horsListe !== null && (
          <section aria-label="Demande hors de la liste">
            <p className="rig-eg-annonce" role="status">{`La demande ${horsListe} n’est plus dans la liste affichée : votre correction est ici.`}</p>
            {panneauModifier(horsListe)}
            <button type="button" className="rig-bouton" onClick={fermerDetail}>Fermer</button>
          </section>
        )}

        {vue && (
          <CartesChiffrees cartes={[
            { cle: 'etats', titre: 'Etats', valeur: affichees.length, complement: affichees.length > 1 ? 'demandes' : 'demande',
              ...(critEtats.length > 0 ? { choisir: () => setCritEtats([]), indication: 'Tous les etats' } : {}),
              segments: etats.map((e) => ({
                cle: e, libelle: e, teinte: teinteDEtat(e),
                valeur: affichees.filter((d) => d.etat === e).length,
                texte: String(affichees.filter((d) => d.etat === e).length),
                actif: critEtats.includes(e), choisir: () => basculerEtat(e),
              })) },
            { cle: 'en-cours', titre: 'En cours', valeur: enCours, complement: `sur ${affichees.length}`,
              teinte: 'bleu',
              actif: critEnCours, choisir: () => setCritEnCours(!critEnCours),
              indication: critEnCours ? 'Toutes les demandes' : 'Seulement les demandes en cours' },
            { cle: 'alerte', titre: 'En alerte', valeur: alertes, complement: `sur ${affichees.length}`,
              teinte: 'rouge',
              actif: critAlerte, choisir: () => setCritAlerte(!critAlerte),
              indication: critAlerte ? 'Toutes les demandes' : 'Seulement les demandes en alerte' },
          ]} />
        )}

        <VuesListe vues={vues.map((v, i) => ({ cle: v.cle, libelle: v.libelle, compte: comptes?.[i] }))} active={vueActive}
                   choisir={(cle) => { const v = vues.find((x) => x.cle === cle); if (v) poserCriteres(v.criteres) }}
                   enregistrer={enregistrerVue}>
          <button type="button" className="rig-lm-outil" disabled={affichees.length === 0}
                  onClick={() => exporter(affichees, 'demandes.csv')}>Exporter</button>
        </VuesListe>

        <div className="rig-table-cadre">
          <table className="rig-table rig-lm-table">
            <colgroup>
              <col style={{ width: 34 }} /><col style={{ width: '13%' }} /><col /><col style={{ width: '22%' }} />
              <col style={{ width: '14%' }} /><col style={{ width: 62 }} /><col style={{ width: 38 }} />
            </colgroup>
            <thead>
              <tr>
                <EnteteCase etat={selection.etat} basculer={selection.basculerToutes} />
                {ColonnesTriables.map(([libelle, cle]) => (
                  <EnteteTriable key={cle} libelle={libelle} cle={cle} cleActive={tri?.cle ?? null} ascendant={tri?.ascendant ?? true}
                                 trier={trier} />
                ))}
                <th aria-label="Actions"></th>
                <th aria-label="Deplier"></th>
              </tr>
            </thead>
            <tbody>
              {rangees.map((dem, i) => {
                const cle = cles[i]!
                const estOuverte = ouverte === cle
                const cochee = selection.estCochee(dem.numero)
                const { societe, objet } = identiteDemande(dem.nom)
                const ouvrirDossier: ActionLigne = { libelle: 'Ouvrir le dossier', fort: true, agir: () => ouvrir(dem.dossier) }
                const classes = [dem.alerte ? 'rig-table__ligne--alerte' : '', estOuverte ? 'rig-lm-ouverte' : '', cochee ? 'rig-lm-cochee' : '']
                  .filter(Boolean).join(' ')
                return (
                  <Fragment key={cle}>
                  <tr className={classes || undefined} onClick={() => ouvrir(dem.dossier)}>
                    <CelluleCase cochee={cochee} basculer={() => selection.basculer(dem.numero)} libelle={`Cocher la demande ${dem.numero}`} />
                    <td title={dem.etat}><PointEtat teinte={teinteDEtat(dem.etat)}>{dem.etat}</PointEtat></td>
                    <CelluleIdentite nom={societe} titre={`${dem.nom} · ${dem.numero}`}
                                     objet={<>{objet}{objet !== '' ? ' · ' : ''}<span>{dem.numero}</span></>} />
                    {/* Une demande sans dossier (fiche article, mode de paiement : vu en base le 09/12/2026) n'a ni
                        « Dossier » vide dessous ni rond « ouvrir » : il n'y a rien a ouvrir. */}
                    <CelluleDouble haut={dem.traitementLibelle} bas={dem.dossier !== '' ? `Dossier ${dem.dossier}` : undefined}
                                       titre={dem.traitementLibelle} />
                    <CelluleDouble mono haut={dem.creation} bas={dem.utilisateur !== '' ? dem.utilisateur : undefined}
                                       titre={dem.utilisateur !== '' ? `${dem.creation} · ${dem.utilisateur}` : dem.creation} />
                    <td className="rig-lm-cellule-actions">
                      <div className="rig-lm-actions">
                        {dem.dossier !== '' && <BoutonOuvrir libelle={`Ouvrir le dossier ${dem.dossier}`} agir={() => ouvrir(dem.dossier)} />}
                        <MenuLigne libelle={`Actions de la demande ${dem.numero}`} actions={[
                          ouvrirDossier,
                          { libelle: estOuverte ? 'Replier la ligne' : 'Deplier la ligne', agir: () => setOuverte(estOuverte ? null : cle) },
                          { libelle: 'Modifier la demande', agir: () => ouvrirTraitement(cle, dem.numero, 'modifier') },
                          { libelle: 'Corriger la demande', agir: () => ouvrirTraitement(cle, dem.numero, 'corriger') },
                          { libelle: 'Rapport de la demande', agir: () => ouvrirTraitement(cle, dem.numero, 'rapport') },
                          { libelle: 'Traiter', desactive: dem.enCours, agir: () => { void traiter(cle, dem.numero) } },
                          { libelle: 'Supprimer l’état en cours', desactive: !dem.enCours, agir: () => { void supprimerEtatEnCours([dem.numero]) } },
                        ]} />
                      </div>
                    </td>
                    <CelluleChevron aDroite ouverte={estOuverte} basculer={() => setOuverte(estOuverte ? null : cle)} />
                  </tr>
                  {estOuverte && (
                    <LigneDetail nom={societe} precisions={dem.numero} fermer={fermerDetail}
                                 colonnes={NbColonnes} actions={[ouvrirDossier]} champs={[
                      { libelle: 'N Demande', valeur: dem.numero },
                      { libelle: 'N Dossier', valeur: dem.dossier },
                      { libelle: 'Siren', valeur: dem.siren },
                      { libelle: 'Client', valeur: dem.client },
                      { libelle: 'En cours', valeur: dem.enCours ? 'oui' : 'non' },
                      { libelle: 'Date de validation', valeur: dem.validation },
                    ]}>
                      {traitement?.cle === cle && (traitement.mode === 'modifier' || corrige) && panneauModifier(dem.numero)}
                      {traitement?.cle === cle && traitement.mode === 'rapport' && <PanneauRapport numero={dem.numero} />}
                      {traitement?.cle === cle && traitement.mode === 'reprise' && reprise && (
                        <PanneauReprise reprise={reprise} ouvrir={ouvrir}
                                        qualifier={() => ouvrirTraitement(cle, dem.numero, 'modifier')} />
                      )}
                    </LigneDetail>
                  )}
                  </Fragment>
                )
              })}
              {vue && trouvees.length === 0 && (
                <tr>
                  <td colSpan={NbColonnes} className="rig-table__vide">
                    Aucune demande ne repond a ces filtres.
                  </td>
                </tr>
              )}
              {trouvees.length > 0 && affichees.length === 0 && (
                <tr><td colSpan={NbColonnes} className="rig-table__vide">
                  {`Aucune des ${trouvees.length} demandes ne contient « ${cherche} ».`}
                </td></tr>
              )}
            </tbody>
          </table>
        </div>

        {/* « Rattacher à une affaire… » : une fenetre au-dessus de la liste (lot 24 du plan-78e3a1ea). Glissee dans la liste, elle la tassait a
            trois lignes et son titre chevauchait la troisieme (capture phase-3-parcours-05). Un clic sur le voile la ferme, comme « Fermer ». */}
        {aRattacher && (
          <div className="rig-voile rig-voile--haut" onClick={() => setARattacher(null)}>
            <div className="rig-impression rig-impression--rattacher rig-panneau" onClick={(e) => e.stopPropagation()}>
              <RechercheAffaire demande={aRattacher} fermer={() => setARattacher(null)}
                                rattachee={(message) => { setAnnonce(message); setRelecture((n) => n + 1) }} />
            </div>
          </div>
        )}

        <BarreSelection nombre={cochees.length} vider={selection.vider} actions={[
          { libelle: 'Supprimer l’état en cours', desactive: cocheesEnCours.length === 0,
            icone: <svg viewBox="0 0 16 16" aria-hidden="true"><path d="M3 4.5h10M6.5 7v4.5M9.5 7v4.5M4.5 4.5l.7 9h5.6l.7-9M6.2 4.5V2.8h3.6v1.7" /></svg>,
            agir: () => { void supprimerEtatEnCours(cocheesEnCours.map((d) => d.numero)) } },
          copier!,
          { libelle: 'Exporter la selection',
            icone: <svg viewBox="0 0 16 16" aria-hidden="true"><path d="M8 2.5v7.5M5 7l3 3 3-3M3 12.5h10" /></svg>,
            agir: () => exporter(cochees, 'demandes-selection.csv') },
          { libelle: 'Rattacher à une affaire…', desactive: cochees.length !== 1,
            icone: <svg viewBox="0 0 16 16" aria-hidden="true"><path d="M2 5h4l1.5 1.5H14V13H2z" /><path d="M8 8.5v3M6.5 10h3" /></svg>,
            agir: () => { if (cochees.length === 1) setARattacher(cochees[0]!.numero) } },
        ]} />

        <PiedListe aide="Clic sur une demande pour ouvrir son dossier.">
          <span><b>{affichees.length}</b>{affichees.length > 1 ? ' demandes affichees' : ' demande affichee'}</span>
          <span>En cours <b>{enCours}</b></span>
          <span>En alerte <b>{alertes}</b></span>
        </PiedListe>
      </ListeModerne>
    </div>
  )
}
