// Ecran de la procedure PROC_FACTURE.
//
// Sources RIG v2 (D:\RigApplication\Source\RIG\DLL\Processus\PROC_FACTURE) :
//   - FormFacture/OPE_FACTURE_CLIENT   : ult_client_abrege, ult_client_nom,
//                                        ult_client_adresse, btn_Changer_client,
//                                        ult_lblSolde
//   - FormFacture/OPE_FACTURE_MODE     : ult_Facturer_Tarifer (valeur "F" ou "T")
//   - FormFacture/OPE_FACTURE_INFOS    : ult_combo_payeur, ult_References,
//                                        ult_Attention
//   - FormFacture/OPE_FACTURE_ARTICLES : grille ult_DataGridViewArticles,
//                                        colonnes colCodeArtut, colTypeArticle,
//                                        colQte, colPUHT, colTauxTVA, colBODACC,
//                                        colINPI, colAutre, colTTC
//   - FormEncaissement/OPE_FACTU_ENCAISS : cboModePaiement, cboPayeurs, txtBanque,
//                                        txtNumTitre, ultMontant, ultDateEncaissement,
//                                        txtCommentaire, TxtVentilationId
//
// Porte depuis Components/Ecrans/EcranFactures.razor (lot 1) : meme balisage,
// memes classes CSS. Les fiches, le tarif et les tiers payeurs etaient declares
// dans l'ecran lui-meme : ils l'ont suivi ici. La date du jour vient de Metier/,
// par Pont/EcranFactures.cs.
//
// DEUX FACTURES DE DEPART, UN SEUL TARIF (plan « Vue du dossier », lot 8, 20/11/2026) :
//   - depuis l'accueil, la facture de DEMONSTRATION, inchangee (458,63 EUR TTC) ;
//   - depuis la page d'une affaire, une facture DE CETTE AFFAIRE : les articles du
//     tarif qui facturent sa nature, sa demande et son client (Pont/EcranFactures.cs,
//     DemandeDe). Ce que l'affaire ne dit pas reste vide, rien n'est emprunte a la demo.
// fix-ok: constate sur 004182 le 20/11 -- l'etat de depart (client, n de demande,
// articles, encaissement) etait celui de la demo quel que soit le dossier recu.
// fix-ok: constate sur 004151 le 20/11 (chef, exe bf90a8a) -- une facture SANS article
// gardait le mode « Facturer » (facture numerotee a 0 EUR), le total 0,00 et l'encaissement
// « Facture soldee » : l'ecran supposait qu'il y a toujours quelque chose a facturer.
//
// BRANCHE SUR LA BASE (plan « RIG v3 100 % fonctionnel », lot 12, 27/11/2026 ; marche du lot 17). Le pont dit d'ou vient la facture
// (Pont/EcranFactures.cs, DemandeDe ; Serveur/Socle/EcransMain/LectureFactures.cs) :
//   - « serveur », ouverte pour une affaire : la demande, le client de sa facture (nom, abrege, adresse, solde du) et SES articles,
//     lus dans v2.ARTICLE_UTILISE comme la grille de RIG v2 les charge (ceux de la facture, sinon ceux de la tarification) ; le tarif
//     de l'ecran n'y entre plus, « Changer de client » ne propose plus les fiches de demonstration ;
//   - « serveur », ouverte depuis l'accueil : la facture VIDE de RIG v2 (nouvelle demande, PROC_FACTURE.cs:400-424), rien de la demo ;
//   - « demo » (sans serveur, ou tant que le pont n'a pas repondu) : la demonstration ci-dessous, marquee « exemple » ;
//   - une panne : le motif, et ni client ni article (le tarif d'exemple ne la remplace pas).
//
// LISTE MODERNE « Tout reuni » (24/11/2026, plan des listes modernes, lot 4) : les articles prennent les
// briques de composants/ListeModerne.tsx. Tete (nombre d'articles, total TTC, reste a encaisser), trois cartes :
// Total TTC (retenus / retires, le clic filtre), Encaisse (deja ventile sur l'affaire + saisi, anneau sur le du), BODACC · INPI · Autre (le clic
// montre les articles qui portent ces frais). Une ligne par article (Article, Quantite, Etat, Montant TTC avec sa
// mini-barre, Commentaire) ; prix UHT, TVA, BODACC, INPI et Autre sont dans la ligne depliee par le chevron.
// Un article n'est ni un client, ni une entreprise, ni un dossier : sa cellule est la CelluleIdentite du socle SANS
// avatar (lot 8), le libelle en gras et le code en gris -- les anciennes colonnes Code et Libelle, reunies.
// Le clic sur un article le retire du total ou l'y remet, comme avant ; l'encaissement ne change pas.
//
// LE PROGRAMME ROUVERT (lot 4 du plan « les saisies commencees survivent a la fermeture », 22/12/2026) : ne se gardent que les champs
// CHANGES, poses sur la demande RELUE ; le mecanisme commun (src/brouillons.tsx) remplace la memoire que le C# tenait pour cet ecran seul.
// Facturee, reglee ou changee de montant entre-temps : l'agent le lit, « Valider la facture » attend. Jamais de numero de carte.

import { Fragment, useContext, useEffect, useLayoutEffect, useRef, useState } from 'react'
import { EcranVisible } from '../plan/visibilite'
import { useBrouillon, useRepere } from '../brouillons'
import { appeler } from '../pont'
import { ProvenanceEcran, type ModeLecture } from '../provenance'
import { centimes, euros, nombre } from '../format'
import {
  BarreSelection, CartesChiffrees, CelluleCase, CelluleChevron, CelluleIdentite, EnteteCase, EnteteListe, LigneDetail,
  ListeModerne, MenuLigne, MontantBarre, PiedListe, PointEtat, actionsExportCopie, montant, normaliser, useSelectionListe,
  type ActionLigne,
} from '../composants/ListeModerne'
import { PourLeDossier } from '../composants/PourLeDossier'
import type { ContexteDossierVue } from '../plan/types'
import { Annonce, RepliLireEcran, TuileLue, ZoneLire, ZoneSaisir, type CompteRendu, type ResultatGesteVue } from './formes/commun'
import { ChoixArticles, ChoixClient } from './endettement/Personnes'
import { AvisDeChangement, CARTE_A_RETAPER, avecChamp, sansNumeroDeCarte, useSaisieDepliee } from './guichet/saisie'
import { Bloc, Mosaique } from '../composants/Mosaique'

/** Un article du tarif : ses montants POUR UNE UNITE. */
interface ArticleTarif {
  code: string
  libelle: string
  prixUht: number
  tauxTva: number
  bodacc: number
  inpi: number
  autre: number
  ttc: number
  /** Les natures d'affaire RCS que l'article facture : le debut de leur objet
   *  (« Immatriculation - AMIENS BILLARDS »), comme Pont/PlanTravail.cs (SommaireDu) le lit. */
  natures: readonly string[]
}

/** Une ligne de facture : un article du tarif, en quelle quantite, avec quel commentaire. */
interface LigneFacture {
  code: string
  quantite: number
  commentaire: string
}

/** Une ligne telle que la grille la montre : les montants de la ligne (unite x quantite),
 *  sauf le prix UHT, qui reste celui d'une unite. `cle` la distingue : le code d'un article du tarif
 *  (une fois par facture de demonstration), l'identifiant ARTUT d'un article lu (un code peut revenir). */
interface ArticleFacture {
  cle: string
  code: string
  libelle: string
  quantite: number
  prixUht: number
  tauxTva: number
  bodacc: number
  inpi: number
  autre: number
  ttc: number
  commentaire: string
}

// v2 : ult_client_abrege (dont le titre indique le type de client),
// ult_client_nom, ult_client_adresse, ult_lblSolde.
interface FicheClient {
  nom: string
  abrege: string
  typeClient: string
  adresse: string
  /** null : solde inconnu (le client nomme par une affaire n'a pas de compte connu ici). */
  solde: number | null
}

const Fiches: readonly FicheClient[] = [
  { nom: 'SELARL LEROY & ASSOCIES', abrege: 'LEROY',  typeClient: 'Client en compte', adresse: '12 rue de la Paix, 51100 Reims',      solde: 812.40 },
  { nom: 'CABINET BLANC',           abrege: 'BLANC',  typeClient: 'Client WEB',       adresse: '4 avenue Jean Jaurès, 51000 Châlons', solde: 326.15 },
  { nom: 'SCP DUPONT-MARTIN',       abrege: 'DUPONT', typeClient: 'Compte PC',        adresse: '9 place d Erlon, 51100 Reims',        solde: 149.00 },
  { nom: 'Client de passage',       abrege: 'DIVERS', typeClient: 'Client divers',    adresse: '',                                    solde: 0 },
]

// Le tarif de l'ecran, celui des formalites RCS. Un « Depot de bilan » n'y a AUCUN
// article : c'est la declaration de cessation des paiements (procedure collective ;
// glossaire du Brain, 50-metier-judiciaire), pas le depot des comptes annuels (DEP03).
// Les « Comptes annuels 2025 » du depot D-2026-1170 de 004151 (Metier/JeuDemo.cs) sont
// les pieces jointes a cette declaration (art. R631-1 du Code de commerce), pas un depot
// des comptes. Aucune affaire de la demo n'est un depot des comptes : DEP03 ne facture
// aucune nature, il ne sert qu'a la facture de demonstration.
const Tarif: readonly ArticleTarif[] = [
  { code: 'IMM01', libelle: 'Immatriculation société',   prixUht: 37.45, tauxTva: 20, bodacc: 105.90, inpi: 0,     autre: 0,    ttc: 194.85, natures: ['Immatriculation'] },
  { code: 'MOD02', libelle: 'Modification statutaire',   prixUht: 45.60, tauxTva: 20, bodacc: 108.00, inpi: 0,     autre: 0,    ttc: 162.72, natures: ['Modification'] },
  { code: 'DEP03', libelle: 'Dépôt des comptes annuels', prixUht: 22.30, tauxTva: 20, bodacc: 0,      inpi: 0,     autre: 0,    ttc: 26.76,  natures: [] },
  { code: 'INP04', libelle: 'Transmission INPI',         prixUht: 12.00, tauxTva: 20, bodacc: 0,      inpi: 18.50, autre: 0,    ttc: 32.90,  natures: [] },
  { code: 'DIV05', libelle: 'Frais divers',              prixUht: 8.00,  tauxTva: 20, bodacc: 0,      inpi: 0,     autre: 4.20, ttc: 14.64,  natures: [] },
]

// Les natures dont le depot ne se facture pas au greffe : RIEN A FACTURER, ce n'est pas
// un trou du tarif. « Depot de bilan » : le greffe n'encaisse rien au depot de la
// declaration de cessation des paiements ; ses emoluments dans la procedure collective
// sont pris sur les fonds du debiteur, ou avances par le Tresor public (Code de commerce,
// art. L663-1, lu sur Legifrance le 20/11/2026). La fiche service-public F22352
// (« Declaration de cessation des paiements (depot de bilan) », verifiee le 01/01/2025)
// decrit la declaration mais ne dit rien de son cout (lue le 20/11/2026).
// Une nature seulement ABSENTE du tarif (Radiation, Depot d actes...) n'est pas dite gratuite.
const NaturesGratuites: readonly string[] = ['Dépôt de bilan']

// La facture de demonstration, celle de l'ecran ouvert depuis l'accueil (capture
// de l'ecran Blazor du 18/11/2026 : 458,63 EUR TTC).
const FactureDemo: readonly LigneFacture[] = [
  { code: 'IMM01', quantite: 1, commentaire: '' },
  { code: 'MOD02', quantite: 1, commentaire: 'Changement de gérant' },
  { code: 'DEP03', quantite: 2, commentaire: '' },
  { code: 'INP04', quantite: 1, commentaire: 'Refacturation INPI' },
  { code: 'DIV05', quantite: 1, commentaire: '' },
]

/** La nature d'une affaire, debut de son objet (« Depot de bilan - TRANSNORD SA » -> « Depot de bilan »). */
const natureDe = (dossier: ContexteDossierVue): string =>
  dossier.objet.includes(' - ') ? dossier.objet.slice(0, dossier.objet.indexOf(' - ')) : ''

/** La facture de depart d'une affaire : une fois chaque article du tarif qui facture sa
 *  nature, aucun si le tarif n'en a pas (depot de bilan, liquidation, toute affaire judiciaire). */
function factureDe(dossier: ContexteDossierVue): LigneFacture[] {
  const nature = natureDe(dossier)
  return Tarif.filter((t) => t.natures.includes(nature))
              .map((t) => ({ code: t.code, quantite: 1, commentaire: '' }))
}

/** Une ligne de facture lue dans le tarif, ses montants calcules en centimes (exacts). */
function article(ligne: LigneFacture): ArticleFacture {
  const t = Tarif.find((a) => a.code === ligne.code)
  if (!t) throw new Error(`Article ${ligne.code} absent du tarif`)
  const fois = (montant: number) => centimes(montant) * ligne.quantite / 100
  return {
    cle: t.code, code: t.code, libelle: t.libelle, quantite: ligne.quantite, prixUht: t.prixUht, tauxTva: t.tauxTva,
    bodacc: fois(t.bodacc), inpi: fois(t.inpi), autre: fois(t.autre), ttc: fois(t.ttc), commentaire: ligne.commentaire,
  }
}

const Payeurs: readonly string[] = ['', 'Débiteur', 'Tiers payeur principal', 'Avocat mandataire']

const FicheVide: FicheClient = { nom: '', abrege: '', typeClient: '', adresse: '', solde: null }

/** Les filtres des cartes : articles retenus ou retires, articles qui portent un frais. */
type FiltreArticles = 'retenus' | 'retires' | 'bodacc' | 'inpi' | 'autre'

/** Les colonnes du tableau : case, chevron, Article (libelle et code), Quantite, Etat, Montant TTC, Commentaire, menu. */
const NbColonnes = 8

/** Un article lu dans la base (Contrats/EcransMain/LectureFactures.cs, ArticleDeFacture) : les montants de la LIGNE, sauf le prix
 *  UHT (une unite), comme la grille de RIG v2 (ArticlesDataGridView.cs:597-622). */
interface ArticleLu {
  id: number
  code: string
  libelle: string
  quantite: number
  prixUht: number
  tauxTva: number
  bodacc: number
  inpi: number
  autre: number
  ttc: number
  commentaire: string
}

const articleLu = (a: ArticleLu): ArticleFacture => ({
  cle: String(a.id), code: a.code, libelle: a.libelle, quantite: a.quantite, prixUht: a.prixUht, tauxTva: a.tauxTva,
  bodacc: a.bodacc, inpi: a.inpi, autre: a.autre, ttc: a.ttc, commentaire: a.commentaire,
})

/** Le TTC, en centimes, d'une facture faite d'articles lus dans la base, tel que RIG v2 le montre (ArticlesDataGridView.cs:787-805)
 *  et que « Valider la facture » l'écrit (Facture.Sauve, Facture.cs:776-788 ; Serveur/Socle/EcransMain/EcritureFactures.cs) :
 *  HT + débours + la TVA arrondie au centime sur le TOTAL, au pair (Math.Round). Pas la somme des TTC de ligne, arrondis chacun :
 *  fix-ok: mesuré le 01/12/2026 sur la copie de dev, facture 26-022834 (11,16 HT à 20 %) facturée et encaissée 13,39 €, montrée
 *  13,40 € par l'écran (6,06 + 1,24 + 4,84 + 1,26). Calcul en entiers : prix en centimes x quantité x taux en centièmes de point. */
function ttcFactureV2(articles: readonly ArticleFacture[]): number {
  let ht = 0
  let debours = 0
  let tvaDixMilliemes = 0
  for (const a of articles) {
    const htLigne = centimes(a.prixUht) * a.quantite
    ht += htLigne
    debours += centimes(a.bodacc) + centimes(a.inpi) + centimes(a.autre)
    tvaDixMilliemes += htLigne * Math.round(a.tauxTva * 100)
  }
  return ht + debours + Math.sign(tvaDixMilliemes) * arrondiAuPair(Math.abs(tvaDixMilliemes), 10000)
}

/** valeur / pas arrondi à l'entier, une moitié tombant sur l'entier pair (MidpointRounding.ToEven) ; valeur positive. */
function arrondiAuPair(valeur: number, pas: number): number {
  const entier = Math.floor(valeur / pas)
  const reste = valeur - entier * pas
  if (reste * 2 > pas) return entier + 1
  if (reste * 2 < pas) return entier
  return entier % 2 === 0 ? entier : entier + 1
}

/** Le numero de la demande de la facture de demonstration. */
const DemandeDemo = 'D2026-04118'

/** La demande d'une affaire, telle que Pont/EcranFactures.cs (DemandeDe) la rend. */
interface DemandeFacturee {
  numero: string
  /** L'abrege du client de la demande, vide si elle n'en nomme pas. */
  client: string
  /** Lue dans la base (lot 12) : le nom, l'adresse et le solde du du client de sa facture, et d'ou vient la demande. */
  nom?: string | null
  adresse?: string | null
  solde?: number | null
  mode?: ModeLecture
  message?: string | null
  /** Lus dans la base : le numero de sa facture (vide si elle n'est que tarifee) et ses articles. */
  facture?: string
  articles?: readonly ArticleLu[] | null
  /** Lus dans la base, la synthese de l'affaire de RIG v2 pour le client de la facture (Facture.GetSynthesisTab) : ce qui est DEJA
   *  encaisse (le credit, ventilations de l'affaire pour ce client ou le client d'attente) et le TTC de ses AUTRES factures sur
   *  l'affaire (au debit avec celle-ci). Absents : rien (demonstration, panne). */
  encaisse?: number | null
  autresFactures?: number | null
}

/** Ce que l'agent a CHANGE ; un champ absent montre la valeur proposee. */
interface SaisieFacture {
  client?: string; numDemande?: string; tarifer?: boolean; payeur?: string; references?: string; attention?: string; mode?: string; banque?: string
  numTitre?: string; commentaire?: string; date?: string
  encaisse?: { texte: string; valeur: number }
  /** Les articles retires du total. */
  retires?: string[]
  /** La facture d'une affaire neuve : l'abrege du client, ses articles (« code x quantite » par ligne), gardee sans impression. */
  nouveauClient?: string; nouveauxArticles?: string; sansImpression?: boolean
}

/** Le mode de paiement dont le n de titre est un numero de carte. */
const ParCarte = 'Carte bancaire'

/** Ou en est la facture dans la base ; reste : ce qu'il reste a encaisser, en centimes. */
interface EtatFacture { demande: string; facture: string; reste: number }

/** Ce qui a change entre la saisie et la relecture, en clair ; null : rien. */
function changementDeLaFacture(avant: EtatFacture, apres: EtatFacture): string | null {
  const euro = (c: number) => montant(c / 100)
  const phrases = [
    avant.demande !== apres.demande && `la demande est maintenant ${apres.demande || 'absente'} (${avant.demande || 'aucune'} avant)`,
    avant.facture !== apres.facture && (apres.facture === '' ? `la facture ${avant.facture} a été annulée`
      : avant.facture === '' ? `la facture ${apres.facture} a été émise` : `la facture ${avant.facture} est remplacée par ${apres.facture}`),
    avant.reste !== apres.reste && (apres.reste <= 0 ? `déjà réglé, plus rien à encaisser (${euro(avant.reste)} avant)`
      : `il restait ${euro(avant.reste)} à encaisser, il reste ${euro(apres.reste)}`),
  ].filter((p) => p !== false)
  return phrases.length > 0 ? `Cette facture a changé depuis votre saisie : ${phrases.join(' ; ')}. Vérifiez votre saisie avant de continuer.` : null
}

export interface ProprietesEcranFactures {
  /** L'affaire d'ou l'ecran a ete ouvert (page du dossier) : la facture est pour elle,
   *  deja choisie (bloc « Pour le dossier »). Absent ou null depuis l'accueil. */
  dossier?: ContexteDossierVue | null
}

/** « Replier » (Alt+L) vaut pour toutes les zones « À lire » de l'ecran (RepliLireEcran, formes/commun.tsx). */
export function EcranFactures(props: ProprietesEcranFactures) {
  return <RepliLireEcran><Factures key={props.dossier?.numero} {...props} /></RepliLireEcran>
}

function Factures({ dossier = null }: ProprietesEcranFactures) {
  const numeroAffaire = dossier?.numero
  const nomAffaire = dossier?.nom ?? ''
  const [demande, setDemande] = useState<DemandeFacturee | null>()
  const champMontant = useRef<HTMLInputElement>(null)
  const [focusMontant, setFocusMontant] = useRepere('montant en cours de frappe', false)
  const visible = useContext(EcranVisible)
  // D'ou vient la facture : la demonstration tant que le pont n'a rien dit (ou sans serveur), la base, ou une panne.
  const provenance: ModeLecture = demande?.mode ?? 'demo'
  const demonstration = provenance === 'demo'
  const enBase = provenance === 'serveur'

  const [dateDuJour, setDateDuJour] = useState('')
  const ventilationId = dossier || !demonstration ? '' : 'V-2026-8801'
  const [saisie, setSaisie] = useBrouillon<SaisieFacture>('facture', {}, { jamaisGarde: (s) => sansNumeroDeCarte(s, s.mode === ParCarte), ecarte: CARTE_A_RETAPER })
  // La facture telle que l'agent l'avait sous les yeux en commencant : relue differente, il l'apprend.
  const [vueAuDebut, setVueAuDebut] = useRepere<EtatFacture | null>('facture au début de la saisie', null)
  // La ligne depliee par son chevron, le filtre pose par une carte, le filtre rapide de l'en-tete et les cases cochees.
  const [ouverte, setOuverte] = useRepere<string | null>('article déplié', null)
  const [filtre, setFiltre] = useRepere<FiltreArticles | null>('filtre', null)
  const [filtreRapide, setFiltreRapide] = useRepere('filtre rapide', '')
  const [cochesGardes, setCochesGardes] = useRepere<string[]>('articles cochés', [])
  // « Valider la facture » (le geste de RIG v2, écrit par le serveur : Pont/EcranFactures.cs, Facturer) : son compte rendu, et la
  // relecture de la demande qu'il déclenche (elle porte alors SA facture).
  const [annonce, setAnnonce] = useState<CompteRendu>(null)
  const [envoi, setEnvoi] = useState(false)
  const [relecture, setRelecture] = useState(0)

  useEffect(() => {
    let perime = false
    void appeler<string>('EcranFactures.DateDuJour')
      .then((d) => { if (!perime) setDateDuJour(d) })
    return () => { perime = true }
  }, [])

  useEffect(() => {
    let perime = false
    // Depuis l'accueil aussi (null) : avec un serveur, la facture vide de RIG v2 remplace la demonstration.
    appeler<DemandeFacturee | null>('EcranFactures.DemandeDe', numeroAffaire ?? null)
      .then((d) => { if (!perime) setDemande(d) })
      .catch(() => { /* pas de pont (page hors WebView2) : la demonstration reste, marquee « exemple » */ })
    return () => { perime = true }
  }, [numeroAffaire, relecture])

  // Le client nomme par l'affaire : l'abrege de sa demande, la societe de l'affaire
  // (toutes les demandes du jeu de demonstration abregent la denomination de leur
  // dossier). Ni type, ni adresse, ni solde : l'affaire ne les dit pas.
  // Lue dans la base : la fiche du client de sa facture, seule (les fiches de demonstration ne sont pas des clients du greffe).
  // Hors demonstration (base ou panne), aucune fiche d'exemple n'est proposee.
  const ficheAffaire: FicheClient | null = dossier
    ? (enBase && demande?.client
        ? { ...FicheVide, nom: demande.nom || nomAffaire, abrege: demande.client, adresse: demande.adresse ?? '', solde: demande.solde ?? null }
        : demande?.client ? { ...FicheVide, nom: nomAffaire, abrege: demande.client } : FicheVide)
    : null
  const fiches: readonly FicheClient[] = !demonstration ? [ficheAffaire ?? FicheVide]
    : ficheAffaire ? [ficheAffaire, ...Fiches] : Fiches

  // Les valeurs proposees : pour une affaire, son client et sa demande, vides tant qu'ils ne sont pas lus, et rien d'encaisse ; depuis
  // l'accueil, l'exemple en demonstration, rien sur la base. La saisie ne porte que ce que l'agent a change (guichet/saisie.tsx).
  const exemple = !dossier && demonstration
  const depart = {
    client: ficheAffaire ? ficheAffaire.nom : exemple ? (Fiches[0] ?? FicheVide).nom : '',
    numDemande: dossier ? demande?.numero ?? '' : exemple ? DemandeDemo : '',
    encaisse: exemple ? { texte: '200', valeur: 200 } : { texte: '', valeur: 0 },
  }
  const client = saisie.client ?? depart.client
  const numDemande = saisie.numDemande ?? depart.numDemande
  const tarifer = saisie.tarifer ?? false   // v2 : ult_Facturer_Tarifer, "F" par defaut.
  const payeur = saisie.payeur ?? ''
  const references = saisie.references ?? ''
  const attention = saisie.attention ?? ''
  const mode = saisie.mode ?? 'Compte'
  const banque = saisie.banque ?? ''
  const numTitre = saisie.numTitre ?? ''
  const commentaire = saisie.commentaire ?? ''
  // Le texte saisi et la derniere valeur LISIBLE : comme le @bind d'un decimal, une saisie illisible ne remet pas le montant a zero.
  const { texte: encaisseTexte, valeur: encaisse } = saisie.encaisse ?? depart.encaisse
  const dateEncaissement = saisie.date ?? dateDuJour
  const retires: ReadonlySet<string> = new Set(saisie.retires ?? [])
  const fiche = fiches.find((f) => f.nom === client) ?? fiches[0] ?? FicheVide

  // v2 : btn_Changer_client fait defiler les clients rattachables a la facture.
  function changerClient() {
    const i = fiches.indexOf(fiche)
    saisir('client', (fiches[(i + 1) % fiches.length] ?? FicheVide).nom, depart.client)
  }

  function retirer(maj: (avant: readonly string[]) => string[]) {
    changer(({ retires: avant = [], ...reste }) => {
      const apres = maj(avant)
      return apres.length > 0 ? { ...reste, retires: apres } : reste
    })
  }
  const retirerArticles = (cles: readonly string[]) => retirer((avant) => [...new Set([...avant, ...cles])])
  const remettreArticles = (cles: readonly string[]) => retirer((avant) => avant.filter((c) => !cles.includes(c)))
  const basculer = (cle: string) => (retires.has(cle) ? remettreArticles : retirerArticles)([cle])

  function saisirEncaisse(texte: string) {
    setFocusMontant(true)
    const valeur = Number.parseFloat(texte)
    changer(({ encaisse: avant, ...reste }) => texte === depart.encaisse.texte ? reste
      : { ...reste, encaisse: { texte, valeur: Number.isFinite(valeur) ? valeur : (avant ?? depart.encaisse).valeur } })
  }

  /** « Valider la facture » de la demande tarifée : numérotée et écrite par le serveur ; faite, la demande est relue (sa facture, ses
   *  articles rattachés) ; refusée, le motif de RIG v2 s'affiche et rien n'est écrit. */
  async function validerFacture() {
    if (!demande?.numero) return
    setEnvoi(true)
    try {
      const r = await appeler<ResultatGesteVue>('EcranFactures.Facturer', demande.numero, references, attention)
      setAnnonce(r.fait || r.sansEcrivain ? r.message : { refus: r.message })
      if (r.fait) { setSaisie({}); setRelecture((n) => n + 1) }
    } catch {
      setAnnonce({ refus: "Le pont n'a pas répondu : rien n'est enregistré." })
    } finally {
      setEnvoi(false)
    }
  }

  // Ouvert depuis l'accueil, sur la base : l'agent choisit le client et les articles, RIG cree l'affaire, la demande et la facture
  // (RIG v2 : PROC_FACTURE.cs:400-424 ; Pont/EcranFactures.cs, CreerDansAffaireNeuve).
  const affaireNeuve = enBase && !dossier
  const nouveauClient = saisie.nouveauClient ?? ''
  const nouveauxArticles = saisie.nouveauxArticles ?? ''
  const imprimer = !(saisie.sansImpression ?? false)
  async function creerFacture() {
    setEnvoi(true)
    try {
      const r = await appeler<ResultatGesteVue>('EcranFactures.CreerDansAffaireNeuve', nouveauClient, nouveauxArticles, imprimer, references, attention)
      setAnnonce(r.fait || r.sansEcrivain ? r.message : { refus: r.message })
      if (r.fait) setSaisie({})
    } catch {
      setAnnonce({ refus: "Le pont n'a pas répondu : rien n'est enregistré." })
    } finally {
      setEnvoi(false)
    }
  }

  // La demonstration : la facture de l'accueil, ou celle d'une affaire tiree du tarif d'exemple. La base : les articles lus, seuls.
  // Une panne : aucun article.
  const articles: readonly ArticleFacture[] = demonstration
    ? (dossier ? factureDe(dossier) : FactureDemo).map(article)
    : (demande?.articles ?? []).map(articleLu)
  // En base, le TTC de la facture de RIG v2 ; la démonstration additionne les TTC de son tarif d'exemple.
  const ttcDe = (liste: readonly ArticleFacture[]) => demonstration ? liste.reduce((s, a) => s + centimes(a.ttc), 0) : ttcFactureV2(liste)
  const total = ttcDe(articles.filter((a) => !retires.has(a.cle)))
  // Ce que RIG v2 montre d'une facture émise (synthèse, OPE_ENCAISSEMENT_SYNTHESE.LoadSynthesis ; « Total encaissements »,
  // OPE_ENCAISS_GLOBAL.RefreshMontantEncaissement) : l'encaissé est ce qui est DÉJÀ ventilé sur l'affaire plus le nouvel encaissement
  // tapé, et le reste le solde débit (cette facture + les autres du client sur l'affaire) - crédit. Le champ « Montant encaisse »
  // reste celui d'un NOUVEL encaissement : seul, il laissait une facture payée « à encaisser ».
  // fix-ok: mesuré le 01/12/2026 (26-022834, copie de dev, chèque de 13,39 € ventilé) -- l'écran ne lisait aucune ventilation, son
  // « Encaisse » était le seul champ tapé (0 au départ) : test rouge « reste a encaisser 13,39 € » avant ce correctif.
  const dejaEncaisse = enBase ? centimes(demande?.encaisse ?? 0) : 0
  const du = total + (enBase ? centimes(demande?.autresFactures ?? 0) : 0)
  const encaisseTotal = dejaEncaisse + centimes(encaisse)
  const reste = Math.max(0, du - encaisseTotal)
  const etat: EtatFacture | null = enBase
    ? { demande: demande?.numero ?? '', facture: demande?.facture ?? '', reste: ttcDe(articles) + centimes(demande?.autresFactures ?? 0) - dejaEncaisse } : null
  const commencee = Object.keys(saisie).length > 0
  useSaisieDepliee(commencee)
  function changer(maj: (avant: SaisieFacture) => SaisieFacture) {
    if (!commencee) setVueAuDebut(etat)
    setSaisie(maj)
  }
  function saisir<C extends keyof SaisieFacture>(champ: C, valeur: SaisieFacture[C], propose: SaisieFacture[C]) {
    changer((avant) => avecChamp(avant, champ, valeur, propose))
  }
  // Commencee avant la reponse du pont : le premier etat lu fait foi.
  useEffect(() => { if (commencee && vueAuDebut === null && etat !== null) setVueAuDebut(etat) })
  const changement = commencee && vueAuDebut !== null && etat !== null ? changementDeLaFacture(vueAuDebut, etat) : null
  // Une facture d'affaire SANS article n'est ni a emettre (une facture numerotee a 0 EUR)
  // ni a encaisser, et n'est pas « soldee » : l'ecran dit pourquoi il n'y a rien.
  const nature = dossier ? natureDe(dossier) : ''
  const sansArticle = articles.length === 0
  const pourquoiRien = !demonstration && !enBase
    ? 'Aucun article : la base du greffe n\'a pas été lue (motif ci-dessus).'
    : enBase
      ? (!dossier ? 'Aucun article enregistré : choisissez le client et les articles ci-dessus.'
        : !demande?.numero ? 'Aucune demande pour ce dossier dans la base du greffe : rien à facturer.'
        : demande.facture ? `Facture ${demande.facture} : aucun article dans la base du greffe.`
        : `Demande ${demande.numero} : ni facture ni article tarifé dans la base du greffe.`)
      : NaturesGratuites.includes(nature)
        ? `Rien à facturer : ${nature}, dépôt gratuit au greffe.`
        : `Aucun article du tarif pour cette affaire${nature ? ` (${nature})` : ''}.`

  // Les chiffres des cartes et du pied, en centimes. Les frais sont ceux des articles RETENUS, comme le total.
  const retenus = articles.filter((a) => !retires.has(a.cle))
  const totalRetires = ttcDe(articles.filter((a) => retires.has(a.cle)))
  const frais = (champ: 'bodacc' | 'inpi' | 'autre') => retenus.reduce((s, a) => s + centimes(a[champ]), 0)
  const cherche = filtreRapide.trim()
  const chercheNormal = normaliser(cherche)
  const affiches = articles.filter((a) => {
    switch (filtre) {
      case 'retenus': if (retires.has(a.cle)) return false; break
      case 'retires': if (!retires.has(a.cle)) return false; break
      case 'bodacc': case 'inpi': case 'autre': if (a[filtre] <= 0) return false; break
      default: break
    }
    return cherche === '' || normaliser([a.code, a.libelle, a.commentaire].join(' ')).includes(chercheNormal)
  })
  const selection = useSelectionListe(affiches.map((a) => a.cle))
  // Le retour depuis l'accueil révèle le même champ. Le détachement et la réouverture le recréent.
  useLayoutEffect(() => {
    if (visible && focusMontant) champMontant.current?.focus()
  }, [visible, focusMontant])

  // Les cases cochees reviennent une fois les articles relus.
  const reprises = useRef(false)
  const clesCochees = JSON.stringify(selection.cochees)
  useEffect(() => {
    if (demande === undefined) return
    if (reprises.current) { setCochesGardes(JSON.parse(clesCochees) as string[]); return }
    reprises.current = true
    for (const cle of cochesGardes) selection.basculer(cle)
  }, [demande, clesCochees])   // eslint-disable-line react-hooks/exhaustive-deps
  const cochees = affiches.filter((a) => selection.estCochee(a.cle))
  const cocheesRetenues = cochees.filter((a) => !retires.has(a.cle))
  const cocheesRetirees = cochees.filter((a) => retires.has(a.cle))
  const ttcMax = affiches.reduce((m, a) => Math.max(m, a.ttc), 0)
  const basculerFiltre = (f: FiltreArticles) => () => setFiltre(filtre === f ? null : f)
  const filtreFrais = filtre === 'bodacc' || filtre === 'inpi' || filtre === 'autre'

  return (
    <div className="rig-proc__corps" data-factures="" data-saisie-tenue="" onFocusCapture={(e) => setFocusMontant(e.target === champMontant.current)}>
      {/* Sur écran étroit, le volet fixe recouvrait la sélection et les champs sous la grille. */}
      <style>{`
        [data-factures] .rig-lm-selection { --rig-or-texte: var(--rig-surface); }
        @media (max-width: 1100px) {
          [data-factures] .rig-lm-fiche {
            position: static;
            width: auto;
            display: grid;
            grid-template-columns: 1fr auto;
            padding: 8px 12px;
            gap: 6px;
          }
          [data-factures] .rig-lm-fiche__corps { grid-area: 2 / 1 / 3 / -1; }
          [data-factures] .rig-lm-fiche__champs { grid-template-columns: repeat(auto-fit, minmax(100px, 1fr)); }
        }
      `}</style>

      <aside className="rig-criteres rig-panneau">
        <Mosaique>
          {dossier && <PourLeDossier dossier={dossier} />}

          <Bloc titre="Informations client" teinte="violet">
            <ZoneSaisir titre="Informations client" nombre={2}>
              <label className="rig-saisie-champ rig-saisie-champ--pleine">
                <span className="rig-saisie-champ__libelle">Nom du client</span>
                <select className="rig-saisie-champ__saisie" value={client} onChange={(e) => saisir('client', e.target.value, depart.client)}>
                  {fiches.map((c) => (
                    <option key={c.nom} value={c.nom}>{c.nom}</option>
                  ))}
                </select>
              </label>
              <label className="rig-saisie-champ rig-saisie-champ--pleine">
                <span className="rig-saisie-champ__libelle">N° de demande</span>
                <input className="rig-saisie-champ__saisie" value={numDemande} onChange={(e) => saisir('numDemande', e.target.value, depart.numDemande)} />
              </label>
            </ZoneSaisir>
            <ZoneLire titre="Informations client">
              <TuileLue libelle="Abrégé" valeur={fiche.abrege} />
              <TuileLue libelle="Type de client" valeur={fiche.typeClient} />
              <TuileLue libelle="Adresse" valeur={fiche.adresse} pleine />
            </ZoneLire>

            {/* Bloc NON flex : bouton et pastille sont en ligne, l'espace qui les
                separe se voit. Razor le gardait ; JSX supprime un blanc qui contient
                un retour a la ligne, d'ou le {' '} explicite (capture du 18/11 :
                pastille decalee de la largeur d'une espace sans lui). */}
            <div className="rig-criteres__actions">
              <button className="rig-bouton" onClick={changerClient}>Changer de client</button>{' '}
              {fiche.solde !== null && (
                <span className={`rig-etat rig-etat--${fiche.solde > 0 ? 'attente' : 'ok'}`}>
                  Solde client {nombre(fiche.solde, 2)} EUR
                </span>
              )}
            </div>
          </Bloc>

          {/* v2 : ult_Facturer_Tarifer, un choix exclusif dont la valeur vaut
              « F » (facturer) ou « T » (tarifer). */}
          <Bloc titre="Mode" teinte="cyan" sujet="Facture">
            {!sansArticle && (
              <div className="rig-onglets">
                <button className={`rig-onglet${tarifer ? '' : ' rig-onglet--actif'}`}
                        onClick={() => saisir('tarifer', false, false)}>Facturer</button>
                <button className={`rig-onglet${tarifer ? ' rig-onglet--actif' : ''}`}
                        onClick={() => saisir('tarifer', true, false)}>Tarifer</button>
              </div>
            )}
            <p className="rig-nonmaq__texte rig-nonmaq__texte--sourd">
              {sansArticle
                ? 'Aucune facture ne sera émise.'
                : tarifer
                  ? 'Tarifer : le montant est calculé sans émettre de facture.'
                  : 'Facturer : une facture numérotée sera émise.'}
            </p>
          </Bloc>

          <Bloc titre="Infos complémentaires" teinte="orange">
            <ZoneSaisir titre="Infos complémentaires" nombre={3}>
              <label className="rig-saisie-champ rig-saisie-champ--pleine">
                <span className="rig-saisie-champ__libelle">Tiers payeur</span>
                <select className="rig-saisie-champ__saisie" value={payeur} onChange={(e) => saisir('payeur', e.target.value, '')}>
                  {Payeurs.map((p) => (
                    <option key={p} value={p}>{p}</option>
                  ))}
                </select>
              </label>
              <label className="rig-saisie-champ rig-saisie-champ--pleine">
                <span className="rig-saisie-champ__libelle">Références client</span>
                <input className="rig-saisie-champ__saisie" maxLength={100} value={references} onChange={(e) => saisir('references', e.target.value, '')} />
              </label>
              <label className="rig-saisie-champ rig-saisie-champ--pleine">
                <span className="rig-saisie-champ__libelle">A l'attention de</span>
                <input className="rig-saisie-champ__saisie" maxLength={100} value={attention} onChange={(e) => saisir('attention', e.target.value, '')} />
              </label>
            </ZoneSaisir>
          </Bloc>
        </Mosaique>
      </aside>

      <ListeModerne etiquette="Articles de la facture">
        <EnteteListe titreMontre titre={demande?.facture ? `Articles de la facture ${demande.facture}` : 'Articles de la facture'}
                     synthese={sansArticle ? 'Aucun article' : <>
                       {articles.length}{articles.length > 1 ? ' articles' : ' article'}
                       {retires.size > 0 && ` · ${retires.size} retiré${retires.size > 1 ? 's' : ''}`}
                       {' · total TTC '}<b>{montant(total / 100)}</b>{' · reste à encaisser '}<b>{montant(reste / 100)}</b></>}
                     filtre={{ valeur: filtreRapide, changer: setFiltreRapide, indication: 'Aller à un article…' }} />
        <ProvenanceEcran mode={provenance} message={demande?.message} quoi="Lignes de facture" />
        {changement && <AvisDeChangement texte={changement} verifier={() => setVueAuDebut(etat)} />}

        {/* fix-ok: ajout du geste, cause constatée par le chef à la réception du lot 12 (29/11/2026) : aucun appel à
            « EcranFactures.Facturer » dans cet écran, la facture ne se validait que par le banc. Base seulement, une demande tarifée
            sans facture : le serveur facture TOUS ses articles non facturés (CreateFactureFromTarification, Facture.cs:154-158),
            d'où le bouton éteint tant qu'un article est retiré du total. Sous la tête de liste et non dans le panneau de gauche,
            replié au départ (ListeModerne.tsx). */}
        {enBase && demande?.numero && !demande.facture && !sansArticle && !tarifer && (
          <div className="rig-criteres__actions" style={{ padding: '0 var(--rig-esp-3)' }}>
            <button type="button" className="rig-bouton rig-bouton--fort" disabled={envoi || retires.size > 0 || changement !== null}
                    title={retires.size > 0 ? 'Tous les articles tarifés de la demande sont facturés : remettez les articles retirés.' : undefined}
                    onClick={() => { void validerFacture() }}>
              Valider la facture
            </button>
          </div>
        )}
        {affaireNeuve && (
          <div className="rig-criteres__bloc" style={{ padding: '0 var(--rig-esp-3)' }}>
            <Mosaique>
              <Bloc titre="Nouvelle facture" teinte="bleu" sujet="Facture" large>
                <div style={{ display: 'grid', gap: 'var(--rig-esp-3)' }}>
                  <ChoixClient libelle="Client à facturer" abrege={nouveauClient} changer={(v) => saisir('nouveauClient', v, '')} />
                  <ChoixArticles texte={nouveauxArticles} changer={(v) => saisir('nouveauxArticles', v, '')} />
                  <div className="rig-criteres__actions">
                    <label><input type="checkbox" checked={imprimer} onChange={(e) => saisir('sansImpression', !e.target.checked, false)} /> Imprimer la facture</label>{' '}
                    <button type="button" className="rig-bouton rig-bouton--fort" disabled={envoi || nouveauClient === '' || nouveauxArticles.trim() === ''}
                            title={nouveauClient === '' ? 'Choisissez le client à facturer.' : nouveauxArticles.trim() === '' ? 'Ajoutez au moins un article.' : undefined}
                            onClick={() => { void creerFacture() }}>
                      Créer la facture
                    </button>
                  </div>
                </div>
              </Bloc>
            </Mosaique>
          </div>
        )}
        <Annonce texte={annonce} />

        {!sansArticle && (
          <CartesChiffrees cartes={[
            { cle: 'total', titre: 'Total TTC', valeur: montant(total / 100),
              ...(filtre === 'retenus' || filtre === 'retires' ? { choisir: () => setFiltre(null), indication: 'Tous les articles' } : {}),
              segments: [
                { cle: 'retenus', libelle: 'Retenus', valeur: total, teinte: 'vert', texte: montant(total / 100),
                  actif: filtre === 'retenus', choisir: basculerFiltre('retenus') },
                { cle: 'retires', libelle: 'Retirés', valeur: totalRetires, teinte: 'gris', texte: montant(totalRetires / 100),
                  actif: filtre === 'retires', choisir: basculerFiltre('retires') },
              ] },
            { cle: 'encaisse', titre: 'Encaissé', valeur: montant(encaisseTotal / 100), complement: `sur ${montant(du / 100)}`,
              teinte: 'vert' },
            { cle: 'frais', titre: 'BODACC · INPI · Autre', valeur: montant((frais('bodacc') + frais('inpi') + frais('autre')) / 100),
              ...(filtreFrais ? { choisir: () => setFiltre(null), indication: 'Tous les articles' } : {}),
              segments: [
                { cle: 'bodacc', libelle: 'BODACC', valeur: frais('bodacc'), teinte: 'bleu', texte: montant(frais('bodacc') / 100),
                  actif: filtre === 'bodacc', choisir: basculerFiltre('bodacc') },
                { cle: 'inpi', libelle: 'INPI', valeur: frais('inpi'), teinte: 'violet', texte: montant(frais('inpi') / 100),
                  actif: filtre === 'inpi', choisir: basculerFiltre('inpi') },
                { cle: 'autre', libelle: 'Autre', valeur: frais('autre'), teinte: 'ardoise', texte: montant(frais('autre') / 100),
                  actif: filtre === 'autre', choisir: basculerFiltre('autre') },
              ] },
          ]} />
        )}

        <div className="rig-table-cadre">
          <table className="rig-table rig-lm-table">
            <colgroup>
              <col style={{ width: 34 }} /><col style={{ width: 30 }} /><col /><col style={{ width: '9%' }} />
              <col style={{ width: '12%' }} /><col style={{ width: '18%' }} /><col style={{ width: '20%' }} /><col style={{ width: 34 }} />
            </colgroup>
            <thead>
              <tr>
                <EnteteCase etat={selection.etat} basculer={selection.basculerToutes} desactive={affiches.length === 0} />
                <th aria-label="Déplier"></th>
                <th>Article</th>
                <th className="rig-table__centre">Quantité</th>
                <th>État</th>
                <th className="rig-lm-droite">Montant TTC</th>
                <th>Commentaire</th>
                <th aria-label="Actions"></th>
              </tr>
            </thead>
            <tbody>
              {sansArticle && (
                <tr>
                  <td colSpan={NbColonnes} className="rig-table__vide">{pourquoiRien}</td>
                </tr>
              )}
              {affiches.map((art) => {
                const retire = retires.has(art.cle)
                const estOuverte = ouverte === art.cle
                const cochee = selection.estCochee(art.cle)
                const action: ActionLigne = { libelle: retire ? 'Remettre dans le total' : 'Retirer du total', agir: () => basculer(art.cle) }
                const classes = [retire ? 'rig-table__ligne--inerte' : '', estOuverte ? 'rig-lm-ouverte' : '', cochee ? 'rig-lm-cochee' : ''].filter(Boolean).join(' ')
                return (
                  <Fragment key={art.cle}>
                  <tr className={classes || undefined} onClick={() => basculer(art.cle)}>
                    <CelluleCase cochee={cochee} basculer={(plage) => selection.basculer(art.cle, plage)} libelle={`Cocher l'article ${art.code}`} />
                    <CelluleChevron ouverte={estOuverte} basculer={() => setOuverte(estOuverte ? null : art.cle)} />
                    <CelluleIdentite nom={art.libelle} objet={art.code} titre={`${art.libelle} · ${art.code}`} />
                    <td className="rig-table__centre">{art.quantite}</td>
                    <td><PointEtat teinte={retire ? 'gris' : 'vert'}>{retire ? 'Retiré' : 'Retenu'}</PointEtat></td>
                    <td className="rig-lm-droite" title={montant(art.ttc)}>
                      <MontantBarre valeur={art.ttc} max={ttcMax} texte={montant(art.ttc)} />
                    </td>
                    <td title={art.commentaire}>{art.commentaire}</td>
                    <td className="rig-lm-cellule-menu">
                      <MenuLigne libelle={`Actions de l'article ${art.code}`} actions={[
                        action,
                        { libelle: estOuverte ? 'Replier la ligne' : 'Déplier la ligne', agir: () => setOuverte(estOuverte ? null : art.cle) },
                      ]} />
                    </td>
                  </tr>
                  {estOuverte && (
                    <LigneDetail nom={art.libelle} precisions={art.code} fermer={() => setOuverte(null)}
                                 colonnes={NbColonnes} actions={[{ ...action, fort: true }]} champs={[
                      { libelle: 'Prix UHT', valeur: nombre(art.prixUht, 2) },
                      { libelle: 'Taux TVA', valeur: `${nombre(art.tauxTva, 1)} %` },
                      { libelle: 'BODACC', valeur: nombre(art.bodacc, 2) },
                      { libelle: 'INPI', valeur: nombre(art.inpi, 2) },
                      { libelle: 'Autre', valeur: nombre(art.autre, 2) },
                    ]} />
                  )}
                  </Fragment>
                )
              })}
              {!sansArticle && affiches.length === 0 && (
                <tr><td colSpan={NbColonnes} className="rig-table__vide">
                  {cherche !== '' ? `Aucun des ${articles.length} articles ne contient « ${cherche} ».` : 'Aucun article ne répond à ce filtre.'}
                </td></tr>
              )}
            </tbody>
          </table>
        </div>

        <BarreSelection nombre={cochees.length} vider={selection.vider} actions={[
          ...(cocheesRetenues.length > 0 ? [{
            libelle: 'Retirer du total',
            agir: () => retirerArticles(cocheesRetenues.map((a) => a.cle)),
          }] : []),
          ...(cocheesRetirees.length > 0 ? [{
            libelle: 'Remettre dans le total',
            agir: () => remettreArticles(cocheesRetirees.map((a) => a.cle)),
          }] : []),
          ...actionsExportCopie({
            fichier: 'facture-articles-selection.csv',
            entetes: ['Code', 'Article', 'Quantité', 'État', 'Prix UHT', 'TVA', 'BODACC', 'INPI', 'Autre', 'Montant TTC', 'Commentaire'],
            lignes: () => cochees.map((a) => [
              a.code, a.libelle, String(a.quantite), retires.has(a.cle) ? 'Retiré' : 'Retenu',
              nombre(a.prixUht, 2), `${nombre(a.tauxTva, 1)} %`, nombre(a.bodacc, 2), nombre(a.inpi, 2), nombre(a.autre, 2),
              montant(a.ttc), a.commentaire,
            ]),
          }),
        ]} />

        {!sansArticle && <div className="rig-criteres__bloc" style={{ padding: 'var(--rig-esp-3)' }}>
          <Mosaique>
            <Bloc titre="Encaissement" teinte="cyan" large>
              <ZoneSaisir titre="Encaissement" nombre={6}>
                <label className="rig-saisie-champ">
                  <span className="rig-saisie-champ__libelle">Montant encaissé</span>
                  <input ref={champMontant} className="rig-saisie-champ__saisie" type="number" step="0.01"
                         value={encaisseTexte} onChange={(e) => saisirEncaisse(e.target.value)} />
                </label>
                <label className="rig-saisie-champ">
                  <span className="rig-saisie-champ__libelle">Date d'encaissement</span>
                  <input className="rig-saisie-champ__saisie" type="date"
                         value={dateEncaissement} onChange={(e) => saisir('date', e.target.value, dateDuJour)} />
                </label>
                <label className="rig-saisie-champ">
                  <span className="rig-saisie-champ__libelle">Mode de paiement</span>
                  <select className="rig-saisie-champ__saisie" value={mode} onChange={(e) => saisir('mode', e.target.value, 'Compte')}>
                    <option>Compte</option>
                    <option>Chèque</option>
                    <option>{ParCarte}</option>
                    <option>Virement</option>
                    <option>Espèces</option>
                  </select>
                </label>
                <label className="rig-saisie-champ">
                  <span className="rig-saisie-champ__libelle">Banque</span>
                  <input className="rig-saisie-champ__saisie" value={banque} onChange={(e) => saisir('banque', e.target.value, '')} />
                </label>
                <label className="rig-saisie-champ">
                  <span className="rig-saisie-champ__libelle">N° de titre</span>
                  <input className="rig-saisie-champ__saisie" value={numTitre} onChange={(e) => saisir('numTitre', e.target.value, '')} />
                </label>
                <label className="rig-saisie-champ rig-saisie-champ--pleine">
                  <span className="rig-saisie-champ__libelle">Commentaire</span>
                  <textarea className="rig-saisie-champ__saisie" rows={2} value={commentaire}
                            onChange={(e) => saisir('commentaire', e.target.value, '')}></textarea>
                </label>
              </ZoneSaisir>
              <ZoneLire titre="Encaissement">
                <TuileLue libelle="Identifiant de ventilation" valeur={ventilationId} />
              </ZoneLire>
              {/* alignSelf : le bloc est une colonne flex qui ETIRE ses enfants ; la pastille courait sur toute la largeur
                  de la carte (capture orange a 900x700, lot 8 des listes modernes ; meme correction qu'Experts au lot 2). */}
              <span className={`rig-etat rig-etat--${reste <= 0 ? 'ok' : 'attente'}`} style={{ alignSelf: 'flex-start', marginTop: 'var(--rig-esp-2)' }}>
                {reste <= 0 ? 'Facture soldée' : `Solde restant ${euros(reste)} EUR`}
              </span>
            </Bloc>
          </Mosaique>
        </div>}

        {!sansArticle && (
          <PiedListe aide="Clic sur un article pour le retirer du total ou l'y remettre.">
            <span><b>{affiches.length}</b>{affiches.length > 1 ? ' articles affichés' : ' article affiché'}</span>
            <span>Total TTC <b>{montant(total / 100)}</b></span>
            <span>Encaissé <b>{montant(encaisseTotal / 100)}</b></span>
            <span>Reste <b>{montant(reste / 100)}</b></span>
          </PiedListe>
        )}
      </ListeModerne>
    </div>
  )
}
