// Ecran de la procedure PROC_REQUI - requisitions / commande de documents (fiche 275).
//
// Il porte le PARCOURS de PROC_REQUI/Operations, ecrit par William LIVIO le
// 22/05/2026 sur la branche Feature/RCS/275_Refonte_Requi :
//   OPE_REQUI_RECHERCHE  -> les criteres, la limite de dossiers, le compteur
//   OPE_REQUI_RESULTATS  -> la grille des entreprises trouvees
//   OPE_REQUI_PANIER     -> les commandes groupees par entreprise + adresse
//   OPE_REQUI_ARTICLES   -> les documents et les 37 cases d inscription
// Les libelles, les colonnes et les regles viennent de ces fichiers ; rien n est
// invente. Aucune base n est branchee : les societes sont un jeu d exemple.
//
// Porte depuis Components/Ecrans/EcranRequisitions.razor (lot 2, 18/11/2026) :
// meme balisage, memes classes CSS. ECRAN A SESSION (src/session.tsx) : l'etat
// et les regles de l'ancien @code vivent dans Pont/EcranRequisitions.cs
// (SessionRequisitions) ; cet ecran affiche la vue et remonte chaque geste.
//
// LISTE MODERNE « Tout reuni » (24/11/2026, plan des listes modernes, lot 6) : les deux listes de resultats prennent
// les briques de composants/ListeModerne.tsx.
//   - Zone haute, les commandes web : tete (titre, synthese), vues = la bascule « Masquer les traitees » d'avant
//     (Toutes, A traiter), « Trier » sur les 9 cles du pont et « Marquer traitee » dans la barre ; societe visee en
//     nom en gras, famille en pastille, etat en point colore. Neuf colonnes : origine, demandeur, EDI et SIREN passent
//     dans la ligne depliee par le chevron, avec « Rapprocher d'un dossier » (le double-clic, toujours la).
//     Ni pied ni filtre Ctrl K ici : le compte est deja dans la synthese, il n'y a aucun montant a totaliser, l'aide
//     reste l'infobulle de la ligne, et la bande est bornee a 32vh (rig-accueil.css, .rig-cmdweb) ; Ctrl K appartient
//     a la liste des resultats, un seul champ par ecran.
//   - A droite : les onglets Resultats, Panier, Articles devenus des puces de vues (meme geste « Volet »), tete avec
//     le compteur du pont, « Aller à une société… » Ctrl K qui filtre les resultats affiches. Resultats : societe en
//     nom en gras (gestion et SIREN en gris), type en pastille, etat (radiee, non inscrite, inscrite) en point colore ;
//     l'Id, le SIREN, la gestion et l'adresse detaillee sont dans la ligne depliee, avec « Ajouter au panier » (le
//     double-clic). Panier : meme identite ; pied de liste sous chacun. Le volet Articles est un formulaire, pas une
//     liste : il ne change pas.
// fix-ok: application du socle des listes en plusieurs editions (lot 6), pas un correctif a l'aveugle.
//
// LA BASE DU GREFFE (plan « RIG v3 100 % fonctionnel », lot 6, 26/11/2026 ; moteur de RIG v2, lot 22 du plan-9ec7f16d, 23/12/2026) : « Rechercher »
// cherche les mots de la raison sociale et du dirigeant, l'activite et l'adresse d'un etablissement, avec la phonetique et le debut des mots
// (Pont/EcranRequisitionsBase.cs → Serveur/Socle/EcransMain/RechercheEntreprisesRequi.cs) ; « Approfondir » ajoute les dossiers moins proches. La grande
// barre du haut filtre la liste, et Entree y lance la recherche quand rien n'est affiche. Les actes deposes, les decisions et les navires se choisissent
// dans requisitions/Pieces.tsx (gestes : Pont/EcranRequisitionsPieces.cs). La
// zone des commandes web n'est PAS montree en base (lot 7 du plan « RIG v3 complet », 28/11/2026) : le REQUI de RIG v2 n'en a pas
// (RCS\Exe\PROC_REQUI, branche Feature/RCS/275_Refonte_Requi) et les commandes web se traitent dans l'ecran « Commandes web ». Sans
// serveur, toute la demonstration, zone comprise, marquee « exemple » ; en panne, le motif.
// fix-ok: cause mesuree -- refus du chef (capture requisitions-2, main bad949c) : branchee a la base, la bande « Commandes web a
// traiter » marquee « exemple » restait au-dessus des dossiers lus ; vitest rouge (zoneCommandesWeb: false ignore) avant ce rendu.

import { Fragment, useEffect, useRef, useState, type KeyboardEvent } from 'react'
import { EnteteTriable } from '../composants/EnteteTriable'
import {
  BarreSelection, CelluleCase, CelluleChevron, CelluleIdentite, ChoixTri, EnteteCase, EnteteListe, LigneDetail, ListeModerne, Pastille,
  PiedListe, PointEtat, VuesListe, actionsExportCopie, normaliser, useSelectionListe,
  type Teinte,
} from '../composants/ListeModerne'
import { appeler } from '../pont'
import { ProvenanceEcran, type ModeLecture } from '../provenance'
import { Exemple, TuileLue, ZoneLire, ZoneSaisir } from './formes/commun'
import { Saisie, useSession, type PontDeSession, type VueDeSession } from '../session'
import type { ContexteDossierVue } from '../plan/types'
import { toucheDeRecherche } from '../plan/clavier'
import { ChoixClient, ClientsEtEnvoi, type EnvoiCw } from './commandesWeb/ChoixClient'
import { HorsDossier, PiecesDeLaCommande, type ChoixPieces, type HorsDossierRequi, type PieceCommandeeRequi } from './requisitions/Pieces'
import { Bloc, Mosaique } from '../composants/Mosaique'
import { Intitule } from '../composants/Vignette'

export interface LigneCommandeWebRequi {
  /** Sa place dans le jeu de l'ecran : elle revient avec le clic. */
  rang: number
  classe: string
  origine: string
  numero: string
  recue: string
  demandeur: string
  famille: string
  codeEdi: string
  societe: string
  siren: string
  etat: string
}

export interface LigneEntrepriseRequi {
  rang: number
  radie: boolean
  infobulle: string
  id: string
  siren: string
  gestion: string
  designation: string
  typeAdresse: string
  adresse: string
  type: string
  nonInscrit: boolean
  nbInscriptions: number
}

export interface LignePanierRequi {
  rang: number
  enCours: boolean
  numCommande: number
  siren: string
  gestion: string
  designation: string
  adresse: string
  resume: string
}

export interface CaseArticleRequi {
  libelle: string
  titre: string
  cochee: boolean
  qte: number
}

export interface CriteresRequi {
  raisonSociale: string
  siren: string
  dirigeant: string
  activite: string
  numVoie: string
  adresse: string
  codePostal: string
  ville: string
  phonetique: boolean
  etendre: boolean
  tousEtb: boolean
  supprCompris: boolean
  guichet: boolean
  limiteDossiers: number
}

/** La commande en cours ; les dates sont au format d'un <input type="date">. */
export interface ArticlesRequi {
  numCommande: number
  designation: string
  kBisPossible: boolean
  nbKBis: number
  nbHistorique: number
  nbDAS: number
  cnfPossible: boolean
  nbCertifNonFaillite: number
  dateCnf: string
  nbCertifNonRcs: number
  dateCnRcs: string
  nbCertifNonRsac: number
  dateCnRsac: string
  nbCertifNonOppo: number
  nbNonOppoFusion: number
  nbNonOppoTup: number
  nbNonOppoTupBodacc: number
  dateCnOppo: string
  nbDjCopie: number
  nbDjExpedition: number
  nbNavire: number
  nbBeInterne: number
  nbBeExterne: number
  nomSci: string
  nomRequi: string
  dateTravail: string
  travailFrais: boolean
  ageTravailJours: number
  joursFraicheur: number
  toutCoche: boolean
  cases: CaseArticleRequi[]
  nbInscr: number
  /** « dossier » (defaut), « decision » ou « navire » : ce que la commande porte. */
  genre?: string
  pieces?: PieceCommandeeRequi[]
  piecesPossibles?: boolean
  choixPieces?: ChoixPieces | null
}

export interface VueRequisitions extends VueDeSession {
  nbATraiter: number
  masquerTraitees: boolean
  cleTri: string | null
  triAscendant: boolean
  commandesWeb: LigneCommandeWebRequi[]
  commandeWebChoisie: boolean
  criteres: CriteresRequi
  raisonSocialeInvalide: boolean
  volet: string
  nbPanier: number
  compteur: string
  message: string
  trouvees: LigneEntrepriseRequi[]
  aRecherche: boolean
  interrompue: boolean
  limiteRetenue: number
  panier: LignePanierRequi[]
  articles: ArticlesRequi | null
  /** D'ou viennent les entreprises trouvees (Pont/EcranRequisitionsBase.cs) ; absent : la demonstration d'avant le lot 6. */
  modeResultats?: ModeLecture
  /** En base : ce que la recherche reprend ou non de RIG v2 ; en panne : le motif. */
  messageResultats?: string | null
  /** La zone haute des commandes web : false quand la session est branchee a la base (le REQUI de RIG v2 n'en a pas) ;
   *  absent : la demonstration d'avant le lot 7, qui la montre. */
  zoneCommandesWeb?: boolean
  /** Les clients et l'envoi (fenetre d'impression de RIG v2), en base seulement. */
  envoi?: EnvoiCw | null
  /** Il reste des dossiers moins proches : « Approfondir » (btnApprofondir_Click de RIG v2). */
  approfondir?: boolean
  /** Le volet des decisions ou des navires ; null quand il n'est pas ouvert. */
  horsDossier?: HorsDossierRequi | null
}

const pont: PontDeSession<VueRequisitions> = {
  ouvrir: () => appeler<VueRequisitions>('EcranRequisitions.Ouvrir'),
  rouvrir: (saisie) => appeler<VueRequisitions>('EcranRequisitions.Rouvrir', saisie),
  agir: (session, geste, valeur) => appeler<VueRequisitions>('EcranRequisitions.Agir', session, geste, valeur),
  fermer: (session) => appeler<void>('EcranRequisitions.Fermer', session),
  // Le panier part au serveur ; ecrit, la session le vide et n'a plus rien a garder.
  finit: (geste, vue) => geste === 'Terminer' && vue.nbPanier === 0,
  ecrit: (geste) => geste === 'Terminer',
}

/** Les colonnes triables de la zone haute : libelle, cle (celle du pont), classe. */
const colonnesCommandesWeb: ReadonlyArray<readonly [string, string, string?]> = [
  ['Origine', 'Origine'],
  ['N° commande', 'Numero'],
  ['Reçue le', 'Recue'],
  ['Demandeur', 'Demandeur'],
  ['Famille', 'Famille'],
  ['EDI', 'CodeEdi', 'rig-table__centre'],
  ['Société visée', 'Societe'],
  ['Siren', 'Siren'],
  ['État', 'Etat', 'rig-table__centre'],
]

const bascule = (actif: boolean) => `rig-bascule ${actif ? 'rig-bascule--actif' : ''}`

/** Les colonnes de la zone haute restees au tableau, dans leur ordre ; les autres sont dans la ligne depliee
 *  (et toutes dans « Trier »). */
const entetesCommandesWeb = ['Societe', 'Numero', 'Recue', 'Famille', 'Etat']
  .map((cle) => colonnesCommandesWeb.find(([, c]) => c === cle)!)
/** Case, chevron, Societe visee, N commande, Recue le, Famille, Etat. */
const NbColonnesWeb = 7
/** Case, chevron, Societe, Adresse, Type, Etat, Nb inscriptions. */
const NbColonnesResultats = 7
/** Case, N, Designation, Adresse, Articles commandes. */
const NbColonnesPanier = 5

const TeinteFamille: Record<string, Teinte> = { Endettement: 'orange', Faillite: 'rouge', 'Non opposition': 'bleu' }
const TeinteTypeSociete: Record<string, Teinte> = { PM: 'bleu', PP: 'violet' }
const TitreVolet: Record<string, string> = { resultats: 'Résultats', panier: 'Panier', articles: 'Articles commandés', decisions: 'Décisions judiciaires', navires: 'Navires' }

/** L'objet gris d'une societe : « 2001B00042 · 412 345 678 », sans « · » quand l'un des deux manque. */
function GestionSiren({ gestion, siren }: { gestion: string; siren: string }) {
  return <>{gestion !== '' && <span>{gestion}</span>}{gestion !== '' && siren !== '' && ' · '}{siren}</>
}

export interface ProprietesEcranRequisitions {
  /** L'affaire d'ou l'ecran a ete ouvert (page du dossier) ; absent ou null depuis l'accueil. */
  dossier?: ContexteDossierVue | null
}

export function EcranRequisitions({ dossier = null }: ProprietesEcranRequisitions) {
  const [vue, geste, reprise] = useSession(pont)
  // Les lignes depliees par leur chevron (une par liste), par rang ; reglage d'affichage, hors session.
  const [webOuverte, setWebOuverte] = useState<number | null>(null)
  const [societeOuverte, setSocieteOuverte] = useState<number | null>(null)
  // « Aller à une société… » (Ctrl K) : filtre les resultats AFFICHES, sans geste vers la session.
  const [rapide, setRapide] = useState('')
  // Les filtres rapides des commandes web et du panier, et celui des cases d'inscriptions : affichage seul, aucun geste.
  const [rapideWeb, setRapideWeb] = useState('')
  const [rapidePanier, setRapidePanier] = useState('')
  const [filtreInscriptions, setFiltreInscriptions] = useState('')
  // La hauteur de la grille des inscriptions avec toutes ses cases, prise a la premiere lettre tapee : tant que le filtre resserre les
  // cases, la grille la garde et la page ne remonte plus sous le champ (captures du lot 10 du plan-d19f5870 : 120 px de saut en bas de page).
  const grilleInscriptions = useRef<HTMLDivElement>(null)
  const [hauteurInscriptions, setHauteurInscriptions] = useState<number | null>(null)
  const filtrerInscriptions = (texte: string) => {
    if (filtreInscriptions.trim() === '' && texte.trim() !== '') setHauteurInscriptions(grilleInscriptions.current?.offsetHeight ?? null)
    setFiltreInscriptions(texte)
  }

  // Les lignes affichees de chaque liste, et leurs cases cochees (avant le premier rendu de la session aussi : les hooks ne
  // dependent pas de la reponse du pont). Une ligne sortie par un filtre quitte la selection.
  const cherche = normaliser(rapide.trim())
  const trouvees = (vue?.trouvees ?? []).filter((soc) => cherche === '' || normaliser(
    `${soc.designation} ${soc.siren} ${soc.siren.replace(/\s/g, '')} ${soc.gestion} ${soc.id} ${soc.adresse}`).includes(cherche))
  const chercheWeb = normaliser(rapideWeb.trim())
  const commandesWeb = (vue?.commandesWeb ?? []).filter((w) => chercheWeb === '' || normaliser(
    `${w.societe} ${w.siren} ${w.numero} ${w.demandeur} ${w.famille} ${w.origine} ${w.codeEdi} ${w.etat}`).includes(chercheWeb))
  const cherchePanier = normaliser(rapidePanier.trim())
  const panier = (vue?.panier ?? []).filter((cmd) => cherchePanier === '' || normaliser(
    `${cmd.numCommande} ${cmd.designation} ${cmd.siren} ${cmd.gestion} ${cmd.adresse} ${cmd.resume}`).includes(cherchePanier))
  const selWeb = useSelectionListe(commandesWeb.map((w) => String(w.rang)))
  const selSoc = useSelectionListe(trouvees.map((soc) => String(soc.rang)))
  const selPanier = useSelectionListe(panier.map((cmd) => String(cmd.rang)))
  const webCochees = commandesWeb.filter((w) => selWeb.estCochee(String(w.rang)))
  const socCochees = trouvees.filter((soc) => selSoc.estCochee(String(soc.rang)))
  const panierCoche = panier.filter((cmd) => selPanier.estCochee(String(cmd.rang)))

  // Ouvert depuis une affaire : des que la session repond, son entreprise est
  // cherchee par son SIREN -- les gestes de l'agent qui le saisit puis clique
  // « Rechercher ». Une seule fois : ensuite, les criteres sont les siens. Sans
  // SIREN (affaire de test), rien n'est pose : le critere reste a saisir. Rouvert
  // avec un panier commence, ses criteres sont deja ceux de l'agent.
  const preRempli = useRef(false)
  const ouverte = vue !== null
  useEffect(() => {
    if (!ouverte || dossier === null || dossier.siren.length === 0 || preRempli.current || reprise) return
    preRempli.current = true
    geste('Critere', { champ: 'CritSiren', valeur: dossier.siren })
    geste('Rechercher')
  }, [ouverte, dossier, geste, reprise])

  // Avant la premiere reponse du pont : le cadre seul, sans aucune valeur fausse.
  if (!vue) return <div className="rig-proc__corps rig-proc__corps--cmdweb"></div>

  const crit = vue.criteres
  const a = vue.articles
  const genre = a?.genre ?? 'dossier'
  const critere = (champ: string) => (valeur: string) => geste('Critere', { champ, valeur })
  const article = (champ: string) => (valeur: string) => geste('Article', { champ, valeur })
  const rechercher = () => geste('Rechercher')
  // Entree dans la grande barre : tant qu'aucune ligne n'y repond, le texte devient la recherche (son critere le montre ensuite).
  const chercherDepuisLaBarre = () => {
    if (rapide.trim() === '' || trouvees.length > 0) return
    geste('RechercheRapide', rapide)
    setRapide('')
  }
  const surToucheCritere = (e: KeyboardEvent) => {
    // F5 efface les criteres et la liste, comme RAZ dans RIG v2 (frmREQUI.cs:421) : le bouton Reinitialiser.
    if (e.key === 'F5') { e.preventDefault(); geste('Effacer'); return }
    // Entree ou F7 dans le bloc des criteres = clic sur Rechercher : le geste de RIG v2 (frmREQUI.cs:424-425).
    if (toucheDeRecherche(e)) rechercher()
  }

  /** Un champ nombre de la commande en cours (@bind d'un int : remonte au « change »). */
  const nombre = (champ: string, valeur: number, desactive = false) => (
    <Saisie className="rig-saisie-champ__saisie" type="number" min="0" disabled={desactive}
            quand="change" valeur={String(valeur)} changer={article(champ)} />
  )
  const date = (champ: string, valeur: string) => (
    <Saisie className="rig-saisie-champ__saisie" type="date" quand="change" valeur={valeur} changer={article(champ)} />
  )
  const radiees = trouvees.filter((soc) => soc.radie).length

  // La zone haute n'est montree que sur la demonstration : le REQUI de RIG v2 n'en a pas (Pont/EcranRequisitionsBase.cs).
  const zoneWeb = vue.zoneCommandesWeb !== false
  return (
    <div className={zoneWeb ? 'rig-proc__corps rig-proc__corps--cmdweb' : 'rig-proc__corps'} data-saisie-tenue="">

      {/* Zone HAUTE : les commandes passees sur le web et arrivees par EDI.
          C est le raccordement demande par la fiche 275 : choisir une commande
          remplit les criteres et lance la recherche pour rapprocher un dossier. */}
      {zoneWeb && <section className="rig-cmdweb rig-panneau" style={{ margin: 'var(--rig-esp-3) var(--rig-esp-3) 0', borderBottom: 0 }}>
        <EnteteListe titreMontre titre="Commandes web à traiter"
                     synthese={<><b>{vue.nbATraiter}</b>{' à traiter · '}{commandesWeb.length}{' affichée(s)'}</>}
                     filtre={{ valeur: rapideWeb, changer: setRapideWeb, indication: 'Filtrer les commandes web…', ctrlK: false }} />
        {/* Lot 6 du plan « RIG v3 100 % fonctionnel » : les commandes web restent la demonstration (elles se lisent avec
            l'ecran « Commandes web », hors de ce lot) ; seule la recherche des entreprises lit la base du greffe. */}
        <p className="rig-eg-note" role="note"><Exemple /> Commandes web de démonstration : elles ne sont pas encore lues dans la base du greffe.</p>
        <VuesListe vues={[{ cle: 'toutes', libelle: 'Toutes' }, { cle: 'a-traiter', libelle: 'À traiter', compte: vue.nbATraiter }]}
                   active={vue.masquerTraitees ? 'a-traiter' : 'toutes'}
                   choisir={(cle) => { if ((cle === 'a-traiter') !== vue.masquerTraitees) geste('MasquerTraitees') }}>
          {/* Le pont ne connait que la bascule d'une cle : l'ordre d'arrivee se retrouve en rouvrant l'ecran. */}
          <ChoixTri cles={colonnesCommandesWeb.map(([libelle, cle]) => [libelle, cle] as const)} cleActive={vue.cleTri}
                    ascendant={vue.triAscendant} origine="Ordre d'arrivée"
                    choisir={(cle) => { if (cle !== null && cle !== vue.cleTri) geste('BasculerTri', cle) }}
                    inverser={() => { if (vue.cleTri !== null) geste('BasculerTri', vue.cleTri) }} />
          <button type="button" className="rig-lm-outil" disabled={!vue.commandeWebChoisie}
                  onClick={() => geste('MarquerTraitee')}>Marquer traitée</button>
        </VuesListe>
        <div className="rig-table-cadre">
          <table className="rig-table rig-lm-table">
            <colgroup>
              <col style={{ width: '34px' }} /><col style={{ width: '30px' }} /><col /><col style={{ width: '14%' }} />
              <col style={{ width: '16%' }} /><col style={{ width: '15%' }} /><col style={{ width: '13%' }} />
            </colgroup>
            <thead>
              <tr>
                <EnteteCase etat={selWeb.etat} basculer={selWeb.basculerToutes} desactive={commandesWeb.length === 0} />
                <th aria-label="Déplier"></th>
                {entetesCommandesWeb.map(([libelle, cle]) => (
                  <EnteteTriable key={cle} libelle={libelle} cle={cle} cleActive={vue.cleTri}
                                 ascendant={vue.triAscendant} trier={(c) => geste('BasculerTri', c)} />
                ))}
              </tr>
            </thead>
            <tbody>
              {commandesWeb.map((web) => {
                const ouverte = webOuverte === web.rang
                const classes = [web.classe, ouverte ? 'rig-lm-ouverte' : ''].filter(Boolean).join(' ')
                return (
                  <Fragment key={web.rang}>
                    <tr className={classes || undefined}
                        title="Double-cliquez pour rapprocher cette commande d'un dossier."
                        onClick={() => geste('ChoisirCommandeWeb', web.rang)}
                        onDoubleClick={() => geste('RapprocherCommandeWeb', web.rang)}>
                      <CelluleCase cochee={selWeb.estCochee(String(web.rang))} basculer={(plage) => selWeb.basculer(String(web.rang), plage)}
                                   libelle={`Cocher la commande web ${web.numero}`} />
                      <CelluleChevron ouverte={ouverte} basculer={() => setWebOuverte(ouverte ? null : web.rang)} />
                      <CelluleIdentite nom={web.societe} objet={web.siren} titre={`${web.societe} · ${web.siren}`} />
                      <td className="rig-table__mono">{web.numero}</td>
                      <td className="rig-table__mono">{web.recue}</td>
                      <td title={web.famille}><Pastille teinte={TeinteFamille[web.famille] ?? 'ardoise'}>{web.famille}</Pastille></td>
                      <td>
                        <PointEtat teinte={web.etat === 'Traitée' ? 'vert' : 'orange'}>{web.etat}</PointEtat>
                      </td>
                    </tr>
                    {ouverte && (
                      <LigneDetail nom={web.societe} precisions={web.numero} fermer={() => setWebOuverte(null)}
                                   colonnes={NbColonnesWeb} champs={[
                        { libelle: 'Origine', valeur: <>{web.origine}</> },
                        { libelle: 'Demandeur', valeur: web.demandeur },
                        { libelle: 'EDI', valeur: <span className="rig-table__mono">{web.codeEdi}</span> },
                        { libelle: 'Siren', valeur: <span className="rig-table__mono">{web.siren}</span> },
                      ]} actions={[
                        { libelle: 'Rapprocher d\'un dossier', fort: true, agir: () => geste('RapprocherCommandeWeb', web.rang) },
                      ]} />
                    )}
                  </Fragment>
                )
              })}
              {commandesWeb.length === 0 && (
                <tr><td colSpan={NbColonnesWeb} className="rig-table__vide">
                  {vue.commandesWeb.length > 0 ? `Aucune des ${vue.commandesWeb.length} commandes ne contient « ${rapideWeb.trim()} ».`
                                               : 'Aucune commande web en attente.'}
                </td></tr>
              )}
            </tbody>
          </table>
        </div>
        <BarreSelection nombre={webCochees.length} vider={selWeb.vider} actions={[
          { libelle: 'Marquer traitées', fort: true, titre: 'Marque traitée chaque commande web cochée',
            agir: () => {
              for (const w of webCochees) { geste('ChoisirCommandeWeb', w.rang); geste('MarquerTraitee') }
              selWeb.vider()
            } },
          ...actionsExportCopie({
            fichier: 'commandes-web-requi.csv',
            entetes: colonnesCommandesWeb.map(([libelle]) => libelle),
            lignes: () => webCochees.map((w) => [w.origine, w.numero, w.recue, w.demandeur, w.famille, w.codeEdi, w.societe, w.siren, w.etat]),
          }),
        ]} />
      </section>}


      <aside className="rig-criteres rig-panneau" onKeyDown={surToucheCritere}>
        <Intitule className="rig-kicker" style={{ marginBottom: 'var(--rig-esp-3)' }}>Filtres</Intitule>

        <label className="rig-saisie-champ">
          <span className="rig-saisie-champ__libelle">Raison sociale</span>
          <Saisie className="rig-saisie-champ__saisie" placeholder="nom de la société"
                  valeur={crit.raisonSociale} changer={critere('CritRaisonSociale')} />
        </label>
        {vue.raisonSocialeInvalide && (
          <div className="rig-saisie-champ__refus">Désignation invalide : saisissez autre chose que des chiffres.</div>
        )}

        <label className="rig-saisie-champ">
          <span className="rig-saisie-champ__libelle">N° d'identification</span>
          <Saisie className="rig-saisie-champ__saisie" placeholder="siren"
                  valeur={crit.siren} changer={critere('CritSiren')} />
        </label>

        <label className="rig-saisie-champ">
          <span className="rig-saisie-champ__libelle">Dirigeant</span>
          <Saisie className="rig-saisie-champ__saisie" valeur={crit.dirigeant} changer={critere('CritDirigeant')} />
        </label>

        <label className="rig-saisie-champ">
          <span className="rig-saisie-champ__libelle">Activité</span>
          <Saisie className="rig-saisie-champ__saisie" valeur={crit.activite} changer={critere('CritActivite')} />
        </label>

        <div className="rig-criteres__bloc">
          <Intitule className="rig-kicker">Adresse</Intitule>
          <div className="rig-criteres__paire">
            <label className="rig-saisie-champ">
              <span className="rig-saisie-champ__libelle">N° de voie</span>
              <Saisie className="rig-saisie-champ__saisie" valeur={crit.numVoie} changer={critere('CritNumVoie')} />
            </label>
            <label className="rig-saisie-champ">
              <span className="rig-saisie-champ__libelle">Adresse</span>
              <Saisie className="rig-saisie-champ__saisie" valeur={crit.adresse} changer={critere('CritAdresse')} />
            </label>
          </div>
          <div className="rig-criteres__paire">
            <label className="rig-saisie-champ">
              <span className="rig-saisie-champ__libelle">Code postal</span>
              <Saisie className="rig-saisie-champ__saisie" valeur={crit.codePostal} changer={critere('CritCodePostal')} />
            </label>
            <label className="rig-saisie-champ">
              <span className="rig-saisie-champ__libelle">Ville</span>
              <Saisie className="rig-saisie-champ__saisie" valeur={crit.ville} changer={critere('CritVille')} />
            </label>
          </div>
        </div>

        <div className="rig-criteres__bloc">
          <button className={bascule(crit.phonetique)} onClick={() => geste('BasculerCritere', 'CritPhonetique')}>
            <span className="rig-bascule__temoin"></span><span>Phonétique</span>
          </button>
          <button className={bascule(crit.etendre)} onClick={() => geste('BasculerCritere', 'CritEtendre')}>
            <span className="rig-bascule__temoin"></span><span>Étendre la recherche</span>
          </button>
          <button className={bascule(crit.tousEtb)} onClick={() => geste('BasculerCritere', 'CritTousEtb')}>
            <span className="rig-bascule__temoin"></span><span>Tous les établissements</span>
          </button>
          <button className={bascule(crit.supprCompris)} onClick={() => geste('BasculerCritere', 'CritSupprCompris')}>
            <span className="rig-bascule__temoin"></span><span>Inclure les supprimés</span>
          </button>
          <button className={bascule(crit.guichet)} onClick={() => geste('BasculerCritere', 'CritGuichet')}>
            <span className="rig-bascule__temoin"></span><span>Guichet</span>
          </button>
        </div>

        <label className="rig-saisie-champ">
          <span className="rig-saisie-champ__libelle">Limite max dossiers (50 à 500)</span>
          <Saisie className="rig-saisie-champ__saisie" type="number" min="50" max="500" quand="change"
                  valeur={String(crit.limiteDossiers)} changer={(v) => geste('LimiteDossiers', v)} />
        </label>

        <div className="rig-criteres__actions">
          {/* .rig-criteres__actions n'est pas en colonne souple : le blanc que
              Razor gardait entre les deux boutons les espace (web/README.md). */}
          <button className="rig-bouton rig-bouton--fort" onClick={rechercher}>Rechercher</button>{' '}
          <button className="rig-bouton" onClick={() => geste('Effacer')}>Réinitialiser</button>
        </div>

        <div className="rig-criteres__bloc">
          <Intitule className="rig-kicker">Commandes particulières</Intitule>
          <button className="rig-bouton rig-bouton--plat" onClick={() => geste('NonPorte', "L'édition de l'État de synthèse")}>État de synthèse</button>
          <button className="rig-bouton rig-bouton--plat" onClick={() => geste('NonPorte', 'La visualisation du KBIS')}>Voir le KBIS</button>
          <button className="rig-bouton rig-bouton--plat" onClick={() => geste('OuvrirHorsDossier', 'decisions')}>Commander des décisions</button>
          <button className="rig-bouton rig-bouton--plat" onClick={() => geste('OuvrirHorsDossier', 'navires')}>Commander par navire</button>
        </div>
      </aside>

      <ListeModerne etiquette={TitreVolet[vue.volet] ?? 'Résultats'}>
        <EnteteListe titreMontre titre={TitreVolet[vue.volet] ?? 'Résultats'} synthese={vue.compteur}
                     filtre={vue.volet === 'resultats'
                       ? { valeur: rapide, changer: setRapide, indication: 'Aller à une société…', valider: chercherDepuisLaBarre }
                       : vue.volet === 'panier' ? { valeur: rapidePanier, changer: setRapidePanier, indication: 'Filtrer le panier…' } : undefined} />
        {vue.volet === 'resultats' && vue.aRecherche && (
          <>
            <ProvenanceEcran mode={vue.modeResultats} message={vue.messageResultats} quoi="Entreprises" />
            {vue.modeResultats === 'serveur' && vue.messageResultats && <p className="rig-eg-note" role="note">{vue.messageResultats}</p>}
          </>
        )}
        <VuesListe vues={[
                     { cle: 'resultats', libelle: 'Résultats', compte: vue.aRecherche ? vue.trouvees.length : undefined },
                     { cle: 'panier', libelle: 'Panier', compte: vue.nbPanier },
                     { cle: 'articles', libelle: 'Articles commandés' },
                   ]}
                   active={vue.volet} choisir={(cle) => geste('Volet', cle)} />

        {vue.message !== '' && (
          <div className="rig-nonmaq__texte" style={{ padding: '0 var(--rig-esp-4) var(--rig-esp-3)' }}>{vue.message}</div>
        )}

        {vue.volet === 'resultats' ? (
          <>
            <div className="rig-table-cadre">
              <table className="rig-table rig-lm-table">
                <colgroup>
                  <col style={{ width: '34px' }} /><col style={{ width: '30px' }} /><col style={{ width: '34%' }} /><col /><col style={{ width: '9%' }} />
                  <col style={{ width: '15%' }} /><col style={{ width: '12%' }} />
                </colgroup>
                <thead>
                  <tr>
                    <EnteteCase etat={selSoc.etat} basculer={selSoc.basculerToutes} desactive={trouvees.length === 0} />
                    <th aria-label="Déplier"></th><th>Désignation</th><th>Adresse</th>
                    <th>Type</th><th>État</th>
                    <th className="rig-lm-droite">Nb Inscriptions</th>
                  </tr>
                </thead>
                <tbody>
                  {trouvees.map((soc) => {
                    const ouverte = societeOuverte === soc.rang
                    const classes = [soc.radie ? 'rig-table__ligne--inerte' : '', ouverte ? 'rig-lm-ouverte' : ''].filter(Boolean).join(' ')
                    return (
                      <Fragment key={soc.rang}>
                        <tr className={classes || undefined}
                            title={soc.infobulle}
                            onDoubleClick={() => geste('AjouterAuPanier', soc.rang)}>
                          <CelluleCase cochee={selSoc.estCochee(String(soc.rang))} basculer={(plage) => selSoc.basculer(String(soc.rang), plage)}
                                       libelle={`Cocher la société ${soc.designation}`} />
                          <CelluleChevron ouverte={ouverte} basculer={() => setSocieteOuverte(ouverte ? null : soc.rang)} />
                          <CelluleIdentite nom={soc.designation}
                                           objet={<GestionSiren gestion={soc.gestion} siren={soc.siren} />} />
                          <td title={`${soc.typeAdresse} · ${soc.adresse}`}>{soc.adresse}</td>
                          <td><Pastille teinte={TeinteTypeSociete[soc.type] ?? 'ardoise'}>{soc.type}</Pastille></td>
                          <td>
                            {soc.radie ? <PointEtat teinte="rouge">Radiée</PointEtat>
                              : soc.nonInscrit ? <PointEtat teinte="gris">Non inscrite</PointEtat>
                              : <PointEtat teinte="vert">Inscrite</PointEtat>}
                          </td>
                          <td className="rig-lm-droite">{soc.nbInscriptions}</td>
                        </tr>
                        {ouverte && (
                          <LigneDetail nom={soc.designation} precisions={soc.gestion} fermer={() => setSocieteOuverte(null)}
                                       colonnes={NbColonnesResultats} champs={[
                            { libelle: 'Id', valeur: <span className="rig-table__mono">{soc.id}</span> },
                            { libelle: 'Siren', valeur: <span className="rig-table__mono">{soc.siren}</span> },
                            { libelle: 'Gestion', valeur: <span className="rig-table__mono">{soc.gestion}</span> },
                            { libelle: 'Type Adresse', valeur: soc.typeAdresse },
                            { libelle: 'Adresse', valeur: soc.adresse },
                            { libelle: 'Non Inscrit', valeur: soc.nonInscrit ? 'oui' : 'non' },
                          ]} actions={[{ libelle: 'Ajouter au panier', fort: true, agir: () => geste('AjouterAuPanier', soc.rang) }]} />
                        )}
                      </Fragment>
                    )
                  })}
                  {vue.trouvees.length === 0 && (
                    <tr><td colSpan={NbColonnesResultats} className="rig-table__vide">
                      {vue.aRecherche ? 'Aucune société ne répond à ces filtres.' : 'Remplissez un filtre puis lancez la recherche.'}
                    </td></tr>
                  )}
                  {vue.trouvees.length > 0 && trouvees.length === 0 && (
                    <tr><td colSpan={NbColonnesResultats} className="rig-table__vide">
                      {`Aucune des ${vue.trouvees.length} sociétés ne contient « ${rapide.trim()} ».`}
                    </td></tr>
                  )}
                </tbody>
              </table>
            </div>
            {vue.interrompue && (
              <div className="rig-nonmaq__texte" style={{ padding: 'var(--rig-esp-3) var(--rig-esp-4)' }}>
                Votre recherche a été interrompue à {vue.limiteRetenue} dossiers.
                Veuillez préciser votre recherche pour réduire le nombre de résultats.
              </div>
            )}
            <PiedListe aide="Double-clic sur une ligne pour l'ajouter au panier.">
              <span><b>{trouvees.length}</b>{' société(s) affichée(s)'}</span>
              <span>Radiées <b>{radiees}</b></span>
              {vue.approfondir && (
                <button type="button" className="rig-bouton rig-bouton--plat" title="Ajoute les dossiers qui répondent à moins de mots"
                        onClick={() => geste('Approfondir')}>Approfondir</button>
              )}
            </PiedListe>
            <BarreSelection nombre={socCochees.length} vider={selSoc.vider} actions={[
              { libelle: 'Ajouter au panier', fort: true, titre: 'Ajoute chaque société cochée au panier, comme son double-clic',
                agir: () => { for (const soc of socCochees) geste('AjouterAuPanier', soc.rang); selSoc.vider() } },
              ...actionsExportCopie({
                fichier: 'requisitions-resultats.csv',
                entetes: ['Désignation', 'Id', 'Siren', 'Gestion', 'Type Adresse', 'Adresse', 'Type', 'État', 'Nb Inscriptions'],
                lignes: () => socCochees.map((soc) => [soc.designation, soc.id, soc.siren, soc.gestion, soc.typeAdresse, soc.adresse, soc.type,
                                                       soc.radie ? 'Radiée' : soc.nonInscrit ? 'Non inscrite' : 'Inscrite', String(soc.nbInscriptions)]),
              }),
            ]} />
          </>
        ) : vue.volet === 'panier' ? (
          <>
            <div className="rig-table-cadre">
              <table className="rig-table rig-lm-table">
                <colgroup>
                  <col style={{ width: '34px' }} /><col style={{ width: '44px' }} /><col style={{ width: '32%' }} /><col style={{ width: '26%' }} /><col />
                </colgroup>
                <thead>
                  <tr>
                    <EnteteCase etat={selPanier.etat} basculer={selPanier.basculerToutes} desactive={panier.length === 0} />
                    <th>N°</th><th>Désignation</th><th>Adresse</th><th>Articles commandés</th>
                  </tr>
                </thead>
                <tbody>
                  {panier.map((cmd) => (
                    <tr key={cmd.rang} className={cmd.enCours ? 'rig-table__ligne--alerte' : ''}
                        onClick={() => geste('Selectionner', cmd.rang)}
                        onDoubleClick={() => geste('Supprimer', cmd.rang)}>
                      <CelluleCase cochee={selPanier.estCochee(String(cmd.rang))} basculer={(plage) => selPanier.basculer(String(cmd.rang), plage)}
                                   libelle={`Cocher la commande ${cmd.numCommande}`} />
                      <td className="rig-table__mono">{cmd.numCommande}</td>
                      <CelluleIdentite nom={cmd.designation} objet={<GestionSiren gestion={cmd.gestion} siren={cmd.siren} />} />
                      <td title={cmd.adresse}>{cmd.adresse}</td>
                      <td title={cmd.resume}>{cmd.resume}</td>
                    </tr>
                  ))}
                  {vue.panier.length === 0 && (
                    <tr><td colSpan={NbColonnesPanier} className="rig-table__vide">
                      Le panier est vide : double-cliquez une ligne des résultats pour l'y ajouter.
                    </td></tr>
                  )}
                  {vue.panier.length > 0 && panier.length === 0 && (
                    <tr><td colSpan={NbColonnesPanier} className="rig-table__vide">
                      {`Aucune des ${vue.panier.length} commandes du panier ne contient « ${rapidePanier.trim()} ».`}
                    </td></tr>
                  )}
                </tbody>
              </table>
            </div>
            {vue.envoi && (
              <div style={{ padding: '0 var(--rig-esp-4) var(--rig-esp-3)' }}>
                <Mosaique>
                  <Bloc titre="Client et envoi" teinte="violet" large>
                    <ZoneSaisir titre="Client et envoi">
                      <ClientsEtEnvoi g={vue.envoi} geste={geste} />
                    </ZoneSaisir>
                  </Bloc>
                </Mosaique>
              </div>
            )}
            {vue.envoi?.choix && <ChoixClient c={vue.envoi.choix} geste={geste} />}
            <div className="rig-criteres__actions" style={{ padding: 'var(--rig-esp-3) var(--rig-esp-4)' }}>
              <button className="rig-bouton" onClick={() => geste('Valider')}>Valider</button>{' '}
              <button className="rig-bouton rig-bouton--fort" onClick={() => geste('Terminer')}>Terminer</button>
            </div>
            <PiedListe aide="Clic : ses articles ; double-clic : la retirer du panier.">
              <span><b>{vue.panier.length}</b>{' commande(s) au panier'}</span>
            </PiedListe>
            <BarreSelection nombre={panierCoche.length} vider={selPanier.vider} actions={[
              { libelle: 'Retirer du panier', fort: true, titre: 'Retire chaque commande cochée du panier, comme son double-clic',
                // Le pont renumerote le panier a chaque retrait : du dernier au premier, les rangs suivants restent justes.
                agir: () => { for (const cmd of [...panierCoche].reverse()) geste('Supprimer', cmd.rang); selPanier.vider() } },
              ...actionsExportCopie({
                fichier: 'requisitions-panier.csv',
                entetes: ['N°', 'Désignation', 'Siren', 'Gestion', 'Adresse', 'Articles commandés'],
                lignes: () => panierCoche.map((cmd) => [String(cmd.numCommande), cmd.designation, cmd.siren, cmd.gestion, cmd.adresse, cmd.resume]),
              }),
            ]} />
          </>
        ) : vue.horsDossier ? (
          <HorsDossier h={vue.horsDossier} geste={geste} />
        ) : a === null ? (
          <div className="rig-table__vide" style={{ padding: 'var(--rig-esp-4)' }}>
            Sélectionnez une commande dans le panier pour choisir ses articles.
          </div>
        ) : (
          <div style={{ padding: '0 var(--rig-esp-4) var(--rig-esp-4)', overflowY: 'auto' }}>
            <Intitule className="rig-kicker" style={{ marginBottom: 'var(--rig-esp-3)' }}>
              Commande {a.numCommande} - {a.designation}
            </Intitule>

            {genre !== 'dossier' ? (
              <Mosaique><Bloc titre="Exemplaires" teinte="orange" sujet="Document" large>
              <ZoneSaisir titre="Exemplaires">
                {(genre === 'decision' ? [['Copies', 'NbDjCopie', a.nbDjCopie], ['Expéditions', 'NbDjExpedition', a.nbDjExpedition]] as const
                                       : [['États des inscriptions du navire', 'NbNavire', a.nbNavire]] as const).map(([libelle, champ, valeur]) => (
                  <label key={champ} className="rig-saisie-champ">
                    <span className="rig-saisie-champ__libelle">{libelle}</span>
                    {nombre(champ, valeur)}
                  </label>
                ))}
              </ZoneSaisir>
              </Bloc></Mosaique>
            ) : <>
            <Mosaique>
              <Bloc titre="Documents" teinte="bleu">
                <ZoneSaisir titre="Documents">
                  <div className="rig-criteres__paire">
                    <label className={`rig-saisie-champ ${a.kBisPossible ? '' : 'rig-saisie-champ--refuse'}`}>
                      <span className="rig-saisie-champ__libelle">KBIS</span>
                      {nombre('NbKBis', a.nbKBis, !a.kBisPossible)}
                    </label>
                    <label className="rig-saisie-champ">
                      <span className="rig-saisie-champ__libelle">Histo</span>
                      {nombre('NbHistorique', a.nbHistorique)}
                    </label>
                    <label className="rig-saisie-champ">
                      <span className="rig-saisie-champ__libelle" title="Liste des actes déposés">Liste des actes</span>
                      {nombre('NbDAS', a.nbDAS)}
                    </label>
                  </div>
                  {!a.kBisPossible && (
                    <div className="rig-saisie-champ__refus">KBIS interdit : cette ligne n'est pas inscrite au registre.</div>
                  )}
                </ZoneSaisir>
              </Bloc>
              <Bloc titre="Certificats" teinte="vert">
                <ZoneSaisir titre="Certificats">
                  <div className="rig-criteres__paire">
                    <label className={`rig-saisie-champ ${a.cnfPossible ? '' : 'rig-saisie-champ--refuse'}`}>
                      <span className="rig-saisie-champ__libelle">Certif. Non Faillite</span>
                      {nombre('NbCertifNonFaillite', a.nbCertifNonFaillite, !a.cnfPossible)}
                    </label>
                    <label className="rig-saisie-champ">
                      <span className="rig-saisie-champ__libelle">Date CNF</span>
                      {date('DateCnf', a.dateCnf)}
                    </label>
                  </div>
                  {!a.cnfPossible && (
                    <div className="rig-saisie-champ__refus">
                      Certificat de non faillite bloqué : procédure collective en cours ou dossier radié.
                    </div>
                  )}
                  <div className="rig-criteres__paire">
                    <label className="rig-saisie-champ">
                      <span className="rig-saisie-champ__libelle">Certif. Non RCS</span>
                      {nombre('NbCertifNonRcs', a.nbCertifNonRcs)}
                    </label>
                    <label className="rig-saisie-champ">
                      <span className="rig-saisie-champ__libelle">Date CN RCS</span>
                      {date('DateCnRcs', a.dateCnRcs)}
                    </label>
                  </div>
                  <div className="rig-criteres__paire">
                    <label className="rig-saisie-champ">
                      <span className="rig-saisie-champ__libelle">Certif. Non RSAC</span>
                      {nombre('NbCertifNonRsac', a.nbCertifNonRsac)}
                    </label>
                    <label className="rig-saisie-champ">
                      <span className="rig-saisie-champ__libelle">Date CN RSAC</span>
                      {date('DateCnRsac', a.dateCnRsac)}
                    </label>
                  </div>
                </ZoneSaisir>
              </Bloc>
              <Bloc titre="Non-opposition" teinte="orange">
                <ZoneSaisir titre="Non-opposition">
                  <div className="rig-criteres__paire">
                    <label className="rig-saisie-champ">
                      <span className="rig-saisie-champ__libelle" title="Réduction de capital">Certif. Non Opposition</span>
                      {nombre('NbCertifNonOppo', a.nbCertifNonOppo)}
                    </label>
                    <label className="rig-saisie-champ">
                      <span className="rig-saisie-champ__libelle">Date CN Opposition</span>
                      {date('DateCnOppo', a.dateCnOppo)}
                    </label>
                  </div>
                  <div className="rig-criteres__paire">
                    <label className="rig-saisie-champ">
                      <span className="rig-saisie-champ__libelle">Non oppo. fusion</span>
                      {nombre('NbNonOppoFusion', a.nbNonOppoFusion)}
                    </label>
                    <label className="rig-saisie-champ">
                      <span className="rig-saisie-champ__libelle">Non oppo. TUP</span>
                      {nombre('NbNonOppoTup', a.nbNonOppoTup)}
                    </label>
                    <label className="rig-saisie-champ">
                      <span className="rig-saisie-champ__libelle">Non oppo. TUP BODACC</span>
                      {nombre('NbNonOppoTupBodacc', a.nbNonOppoTupBodacc)}
                    </label>
                  </div>
                </ZoneSaisir>
              </Bloc>
              <Bloc titre="BE et SCI" teinte="violet" sujet="Bénéficiaire">
                <ZoneSaisir titre="BE et SCI">
                  <div className="rig-criteres__paire">
                    <label className="rig-saisie-champ">
                      <span className="rig-saisie-champ__libelle">BE Interne</span>
                      {nombre('NbBeInterne', a.nbBeInterne)}
                    </label>
                    <label className="rig-saisie-champ">
                      <span className="rig-saisie-champ__libelle">BE Externe</span>
                      {nombre('NbBeExterne', a.nbBeExterne)}
                    </label>
                    <label className="rig-saisie-champ">
                      <span className="rig-saisie-champ__libelle">Nom de la SCI</span>
                      <Saisie className="rig-saisie-champ__saisie" quand="change" valeur={a.nomSci} changer={article('NomSci')} />
                    </label>
                  </div>
                </ZoneSaisir>
              </Bloc>
              <Bloc titre="Travail" teinte="cyan">
                <ZoneSaisir titre="Travail">
                  <div className="rig-criteres__paire">
                    <label className="rig-saisie-champ">
                      <span className="rig-saisie-champ__libelle">Nom du requi</span>
                      <Saisie className="rig-saisie-champ__saisie" quand="change" valeur={a.nomRequi} changer={article('NomRequi')} />
                    </label>
                    <label className="rig-saisie-champ">
                      <span className="rig-saisie-champ__libelle">Date de travail</span>
                      {date('DateTravail', a.dateTravail)}
                    </label>
                  </div>
                </ZoneSaisir>
              </Bloc>
              <Bloc titre={`Commande ${a.numCommande}`} teinte="ardoise" sujet="Commande">
                <ZoneLire titre={`Commande ${a.numCommande}`}>
                  <TuileLue libelle="Qté inscriptions (total)" valeur={a.nbInscr} />
                  <TuileLue libelle="Âge du travail" valeur={`${a.ageTravailJours} jour(s), limite ${a.joursFraicheur} jours`} />
                </ZoneLire>
                {!a.travailFrais && (
                  <div className="rig-saisie-champ__refus" style={{ marginTop: 'var(--rig-esp-2)' }}>
                    Travail périmé : {a.ageTravailJours} jour(s), au-delà des {a.joursFraicheur} jours. Pièces à refaire.
                  </div>
                )}
              </Bloc>
              {a.piecesPossibles && (
                <Bloc titre="Actes et bilans déposés" teinte="orange" large>
                  <PiecesDeLaCommande pieces={a.pieces ?? []} choix={a.choixPieces ?? null} geste={geste} />
                </Bloc>
              )}
              <Bloc titre="Inscriptions" teinte="orange" large>
                <ZoneSaisir titre="Inscriptions">
                  <div className="rig-eg-groupe">
                    {/* Le filtre ne resserre que les cases montrees : « Tout cocher » et chaque case gardent leur geste. */}
                    <div className="rig-choix-multiples">
                      <input type="text" className="rig-choix-multiples__filtre" placeholder="Filtrer…" aria-label="Filtrer les inscriptions"
                             spellCheck={false} autoComplete="off" value={filtreInscriptions} onChange={(e) => filtrerInscriptions(e.target.value)}
                             onKeyDown={(e) => {
                               if (e.key === 'Escape' && filtreInscriptions !== '') { e.preventDefault(); e.stopPropagation(); setFiltreInscriptions('') }
                             }} />
                    </div>
                    <div className="rig-inscriptions" ref={grilleInscriptions}
                         style={filtreInscriptions.trim() !== '' && hauteurInscriptions
                           ? { minHeight: hauteurInscriptions, alignContent: 'start' } : undefined}>
                      <button className={bascule(a.toutCoche)} onClick={() => geste('ToutCocher')}>
                        <span className="rig-bascule__temoin"></span><span>Tout cocher</span>
                      </button>
                      {a.cases.filter((cas) => filtreInscriptions.trim() === ''
                        || normaliser(`${cas.libelle} ${cas.titre}`).includes(normaliser(filtreInscriptions.trim()))).map((cas) => (
                        <button key={cas.libelle} className={bascule(cas.cochee)} title={cas.titre}
                                onClick={() => geste('BasculerInscription', cas.libelle)}>
                          <span className="rig-bascule__temoin"></span><span>{cas.libelle}</span>
                        </button>
                      ))}
                    </div>
                    {a.cases.some((cas) => cas.cochee) && (
                      <div className="rig-criteres__paire">
                        {a.cases.filter((cas) => cas.cochee).map((cas) => (
                          <label key={cas.libelle} className="rig-saisie-champ">
                            <span className="rig-saisie-champ__libelle">Qté {cas.libelle}</span>
                            <Saisie className="rig-saisie-champ__saisie" type="number" min="0" quand="change"
                                    valeur={String(cas.qte)}
                                    changer={(saisie) => geste('ChangerQteInscription', { libelle: cas.libelle, saisie })} />
                          </label>
                        ))}
                      </div>
                    )}
                  </div>
                </ZoneSaisir>
              </Bloc>
            </Mosaique>
            </>}
          </div>
        )}
      </ListeModerne>
    </div>
  )
}
