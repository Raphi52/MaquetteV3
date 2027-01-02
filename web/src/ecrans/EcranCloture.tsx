// Ecran de la procedure PROC_CLOT.
//
// Sources RIG v2 (D:/RigApplication/Source/RIG/DLL/Processus/PROC_CLOT/PROC_CLOT) :
// v2 ne presente pas UNE grille mais DEUX, a deux etapes differentes, avec
// des colonnes distinctes (HeaderText releves dans les .Designer.cs) :
//
//   - « 1-4-5 Selection PC » : N PC, Nom de l Affaire, Chambre, Date
//     d audience, Heure d appel, Heure de debut, Type de classement,
//     A facturer, Limite Examen, Dernier courrier envoye, Dirigeants,
//     Liquidateurs, Forfait, Huissier, Code Postal - Ville
//   - « 2-3 Enrolement Requete » : N Role, N PC, Demandeur, Defendeur,
//     Acte de saisine, Audience, Depot, Facturation
//
// La maquette montrait une grille unique melangeant les deux. Elle presente
// desormais les deux etapes en onglets, chacune avec SES colonnes.
//
// Porte depuis Components/Ecrans/EcranCloture.razor (lot 4) : meme balisage,
// memes classes CSS. La date du jour (JeuDemo.Aujourdhui), a laquelle se
// compare la limite d'examen, vient de Pont/EcranCloture.cs ; les affaires de
// demonstration etaient declarees dans l'ecran et l'ont suivi. La coquille
// .razor recoit ouvrirDossier.
//
// LISTE MODERNE « Tout reuni » (24/11/2026, plan des listes modernes, lot 4) : la liste prend les briques de
// composants/ListeModerne.tsx. Les deux etapes restent deux onglets (ce sont deux jeux de colonnes, pas des
// criteres). Tete (compte, a facturer, total des forfaits, « Aller a une affaire… » Ctrl K, Entree ouvre le dossier
// reste seul ; ce champ EST le critere « Affaire » de gauche -- nom ou n de role, meme etat, il pose aussi les vues
// et se remplit depuis une affaire : un seul champ pour un seul filtre), trois cartes qui POSENT les criteres
// existants (Forfaits par classement, A facturer, Limite d'examen depassee), des vues = jeux de criteres
// dont « + Nouvelle vue » pour la session. « Selection PC » : une ligne par affaire (nom, N PC · chambre ;
// classement en pastille ; limite en point rouge si depassee ; forfait avec sa mini-barre), heures, courrier,
// dirigeants, liquidateurs, huissier et ville dans la ligne depliee. « Enrolement / requete » : 6 colonnes, N Role
// et N PC sous le defendeur. Criteres, clic qui ouvre le dossier et ligne en alerte ne changent pas.
//
// BRANCHE SUR LA BASE (plan « RIG v3 100 % fonctionnel », lot 20, 27/11/2026) : les affaires viennent du pont
// (Pont/EcranClotureBase.cs) -- en base, les procedures dont l'examen de cloture approche (la grille « Selection PC » de
// RIG v2, Serveur/Socle/EcransMain/LectureCloture.cs), les dates Du / Au portant, comme dans RIG v2, sur la LIMITE
// d'examen (le serveur les applique) ; sans serveur, les affaires d'exemple ci-dessous, marquees ; en panne, le motif et
// aucune ligne. Ce que la base ne porte pas (chambre, audience, classement, huissier : les choix de l'enrolement) reste
// vide ; « Forfait » est alors la case de RIG v2 (au forfait : jamais facture), pas un montant.
//
// LES GESTES (plan « RIG v3 complet, mesuré par le banc du parcours complet », lot 11, 28/11/2026), écrits par
// Serveur/Socle/EcransMain/EcritureCloture.cs sur les PC affichées :
//   - le PRINCIPAL, « Enrôler sur saisine d'office » (mode 1 de RIG v2, celui qu'il présélectionne depuis l'alerte : OPE_EXAMEN_CLOT.cs:
//     57-59 ; OPE_SELECT_PC.cs:1776-1899) : l'audience se choisit par sa date et son heure, comme la grille d'enrôlement de RIG v2
//     (colDateAudience / colHeureAudience, :1180-1300), avec le type de classement (vide : le réglage CLOT_SO_TYPECLA) et l'heure d'appel ;
//     fait, l'onglet « Enrolement / requete » relit en base les instances de clôture (EcranCloture.Enrolements : rôle, PC, parties,
//     acte, audience, convocation, 4CLO survenu) ;
//   - le second, « Courrier aux débiteurs » (mode 5, OPE_SELECT_PC.cs:1761-1775) ; « Dernier courrier envoyé » (ligne dépliée) se relit.
// fix-ok: pas un correctif -- retouches d'un même ajout (bouton, annonce, relecture), mesuré au 28/11 : PROC_CLOT sans geste, puis refus du
// chef du 28/11 (le courrier est secondaire) : le bloc et le bouton de l'enrôlement, l'onglet relu en base.
//
// LA GRILLE D'ENRÔLEMENT (lot 22 du plan, 28/11/2026) : comme RIG v2 (ultDGVEnrolement, OPE_SELECT_PC.cs:311-409), sous la liste « Selection
// PC », UNE LIGNE PAR LIQUIDATEUR des PC affichées (« Nombre d'affaires » n/m, Liquidateurs, Date d'audience, Heure de début, Type de
// classement, Heure d'appel, « Huissier utilisé si vide ci-dessus » : les huissiers du répertoire) ; chaque PC est appelée à l'audience de
// la ligne de SON liquidateur, et une PC sans huissier prend celui de sa ligne. Le serveur refuse comme RIG v2 (:1689-1726). L'onglet
// « Enrolement / requete » relit aussi l'huissier de la convocation.
//
// LES GRILLES COMMENCEES REVIENNENT APRES FERMETURE (22/12/2026, plan-faba250a, lot 5) : celle d'enrôlement par liquidateur, celle des
// requêtes par PC. Seuls les champs remplis et l'identifiant de chaque PC sont tenus ; les PC sont relues. Une requête ÉCRITE n'est plus une
// saisie : elle ne revient ni ne repart (« requêtes écrites »), le reste revient. Une PC, un liquidateur sortis de la liste se disent.
// fix-ok: pas un correctif -- lot 22 du plan-f4fb097f : écart mesuré, une seule audience pour toutes les PC et aucun huissier à choisir
// (en-tête « NON REPRIS » d'EcritureCloture.EnrolerAsync) ; retouches d'un même ajout (grille, envoi, relecture).

import { Fragment, useEffect, useState } from 'react'
import { useBrouillon, useFinDeSaisie, useRepere } from '../brouillons'
import { appeler } from '../pont'
import { contientSansCasse, dateCourte, distinctsTries, estBlanc } from '../criteres'
import {
  BarreSelection, CartesChiffrees, CelluleCase, CelluleChevron, CelluleIdentite, EnteteCase, EnteteListe, LigneDetail, ListeModerne,
  MenuLigne, MontantBarre, Pastille, PiedListe, PointEtat, VuesListe, actionsExportCopie, montant, useSelectionListe, useVuesDeSession,
  type ActionLigne, type Teinte, type VueEnregistree,
} from '../composants/ListeModerne'
import type { ContexteDossierVue } from '../plan/types'
import { ProvenanceEcran, type ModeLecture } from '../provenance'
import { Annonce, type CompteRendu, type ResultatGesteVue } from './formes/commun'
import { Bloc, Mosaique } from '../composants/Mosaique'
import { Intitule } from '../composants/Vignette'

interface LigneClot {
  role: string
  affaire: string
  demandeur: string
  defendeur: string
  chambre: string
  /** aaaa-mm-jj */
  audience: string
  heureAppel: string
  classement: string
  /** aaaa-mm-jj */
  limiteExamen: string
  aFacturer: boolean
  dernierCourrier: string
  dossier: string
  numPc: string
  heureDebut: string
  dirigeants: string
  liquidateurs: string
  forfait: string
  huissier: string
  codePostalVille: string
  acteSaisine: string
  /** aaaa-mm-jj */
  depot: string
  facturation: string
  /** Lue en base : la PC est au forfait (PRCLL_FORFAIT_FACTURE) ; absent ou null en demonstration (le forfait est un montant). */
  auForfait?: boolean | null
  /** Lue en base : l'identifiant de la PC, que le courrier aux debiteurs envoie ; absent en demonstration. */
  id?: number | null
  /** Lus en base : les juges-commissaires en mission, titulaires puis suppléants ; absent en demonstration. */
  juges?: string[] | null
}

/** Une instance de clôture enrôlée, lue en base (Pont/EcranClotureBase.cs, LigneEnrolementCloture) ; dates aaaa-mm-jj, vide = non lu. */
interface LigneEnrol {
  idInstance: number
  role: string
  repertoire: string
  idPc: number
  numPc: string
  demandeur: string
  defendeur: string
  acteSaisine: string
  enrolement: string
  audience: string
  heureAudience: string
  chambre: string
  classement: string
  heureAppel: string
  convocation: string
  dateConvocation: string
  examenSurvenu: string
  /** L'huissier à qui une édition de la convocation est adressée (destinataire « HUI ») ; vide ou absent sinon. */
  huissierConvocation?: string
}

/** Un huissier du répertoire du greffe (Contrats/EcransMain/LectureCloture.cs, HuissierRepertorie). */
interface HuissierRepertorie {
  id: number
  nom: string
}

/** Ce que l'agent saisit sur la ligne d'un liquidateur de la grille d'enrôlement (OPE_SELECT_PC.cs:345-407). */
interface ChampsGrille {
  dateAudience: string
  heureAudience: string
  classement: string
  heureAppel: string
  /** L'identifiant d'un huissier du répertoire, en texte ; vide : aucun. */
  huissier: string
}

/** Une PC de la grille des requêtes : son identifiant (négatif : saisie par son numéro, le serveur la cherche) et son numéro. */
interface PcDeRequete { id: number; numPc: string }

/** Les champs remplis seulement : un champ vidé n'est plus une saisie. */
const remplis = <T extends object>(champs: T): Partial<T> => Object.fromEntries(Object.entries(champs).filter(([, v]) => v !== '')) as Partial<T>
/** <de> sans les clés <cles>. */
const sans = <T,>(de: Record<string, T>, cles: readonly (string | number)[]): Record<string, T> =>
  Object.fromEntries(Object.entries(de).filter(([c]) => !cles.some((x) => String(x) === c)))

const GrilleVide: ChampsGrille = { dateAudience: '', heureAudience: '', classement: '', heureAppel: '', huissier: '' }

/** Ligne de la grille d'enrôlement (ultDGVEnrolement) : un liquidateur, ses PC affichées sur ses PC de la liste, et celles sans huissier. */
interface LigneGrilleEnrolement {
  liquidateur: string
  affichees: number
  total: number
  sansHuissier: number
}

/** La requête d'une PC (« Enrôlement sur requête », mode 2 de RIG v2, OPE_ENROLEMENT_REQUETE.cs) : les champs de sa ligne
 *  (Pont/EcranClotureBase.cs, LigneRequeteCloture) ; dates aaaa-mm-jj ; vides : le défaut du code affaire (acte, nature). */
interface ChampsRequete {
  saisine: string; dateActe: string; acte: string; nature: string; demandeur: string
  dateAudience: string; heureAudience: string; classement: string; heureAppel: string; articles: string
}

/** La clé du refus qui désigne la PC elle-même (inconnue, bloquée : Contrats RoutesCloture.ChampPc) : rouge dans sa cellule « Procédure ». */
const ClePcRequete = 'Requête › Procédure collective'

/** Une ligne de la grille des requêtes pour une PC saisie par son numéro : rien n'en est lu avant l'envoi (le serveur la cherche). */
const LigneSaisieParNumero: LigneClot = {
  role: '', affaire: 'saisie par son numéro', demandeur: '', defendeur: '', chambre: '', audience: '', heureAppel: '', classement: '', limiteExamen: '',
  aFacturer: false, dernierCourrier: '', dossier: '', numPc: '', heureDebut: '', dirigeants: '', liquidateurs: '', forfait: '', huissier: '',
  codePostalVille: '', acteSaisine: '', depot: '', facturation: '', auForfait: null, id: null,
}

const RequeteVide: ChampsRequete = {
  saisine: '', dateActe: '', acte: '', nature: '', demandeur: '', dateAudience: '', heureAudience: '', classement: '', heureAppel: '', articles: '',
}

/** Les colonnes de la grille des requêtes : le champ, son libellé, la clé de son refus (« Section › champ », Contrats RoutesCloture), sa saisie. */
const ColonnesRequete: { champ: keyof ChampsRequete; libelle: string; cle: string; type: 'date' | 'text' | 'lignes'; indication?: string }[] = [
  { champ: 'saisine', libelle: 'Saisine tribunal', cle: 'Requête › Saisine tribunal', type: 'date' },
  { champ: 'dateActe', libelle: "Date de l'acte", cle: "Requête › Date de l'acte", type: 'date' },
  { champ: 'acte', libelle: 'Acte de saisine', cle: 'Requête › Acte de saisine', type: 'text', indication: 'code (QAD…)' },
  { champ: 'nature', libelle: 'Nature affaire', cle: 'Requête › Nature affaire', type: 'text', indication: 'code (EXAMCLOT…)' },
  { champ: 'demandeur', libelle: 'Demandeur', cle: 'Requête › Demandeur', type: 'text', indication: 'n° proposé, n° de gestion RCS ou « civilité nom »' },
  { champ: 'dateAudience', libelle: "Date d'audience", cle: "Audience › Date d'audience", type: 'date' },
  { champ: 'heureAudience', libelle: "Heure d'audience", cle: "Audience › Heure d'audience", type: 'text', indication: '09:30' },
  { champ: 'classement', libelle: 'Type de classement', cle: 'Audience › Type de classement', type: 'text', indication: 'code' },
  { champ: 'heureAppel', libelle: "Heure d'appel", cle: "Audience › Heure d'appel", type: 'text', indication: '09:45' },
  { champ: 'articles', libelle: 'Articles de la facture', cle: 'Facturation › Articles', type: 'lignes', indication: '801 x 2 (un par ligne)' },
]

/** Le résultat d'une requête du lot (Pont/EcranClotureBase.cs, ResultatRequeteCloture) : écrite, refusée (ses champs en rouge), ou démonstration ; et ce qui a été envoyé. */
interface ResultatRequete { etat: 'ecrite' | 'refusee' | 'demonstration'; message: string; erreurs: Record<string, string>; champs: ChampsRequete }

/** Ce que rend le lot des requêtes (Pont/EcranClotureBase.cs, LotRequetesCloture). */
interface LotRequetes { lignes: { idPc: number; resultat: ResultatGesteVue }[]; recapitulatif: ResultatGesteVue | null }

/** « juge M MARTIN Paul (+1) » : la colonne « Juges commissaires » de RIG v2, le premier nommé et le nombre des autres ; vide sans juge lu. */
const jugesEnBref = ({ juges }: LigneClot): string =>
  !juges || juges.length === 0 ? '' : `juge ${juges[0]}${juges.length > 1 ? ` (+${juges.length - 1})` : ''}`

/** Les liquidateurs d'une PC, tels que la grille les nomme (« A/B » s'il y en a plusieurs) ; aucun pour « Pas de liquidateur… ». */
const liquidateursDe = (l: LigneClot): string[] =>
  l.liquidateurs.startsWith('Pas de liquidateur') ? [] : l.liquidateurs.split('/').map((n) => n.trim()).filter((n) => n !== '')

/** La grille d'enrôlement de RIG v2 (LoadDGVEnrolement, OPE_SELECT_PC.cs:760-858) : une ligne par liquidateur des PC affichées, par nom ;
 *  « Nombre d'affaires » = ses PC affichées / ses PC de la liste. */
function grilleEnrolement(affichees: LigneClot[], toutes: LigneClot[]): LigneGrilleEnrolement[] {
  return distinctsTries(affichees.flatMap(liquidateursDe)).map((liquidateur) => {
    const siennes = affichees.filter((l) => liquidateursDe(l).includes(liquidateur))
    return { liquidateur, affichees: siennes.length, total: toutes.filter((l) => liquidateursDe(l).includes(liquidateur)).length,
             sansHuissier: siennes.filter((l) => l.huissier === '').length }
  })
}

/** Les instances de clôture enrôlées (Pont/EcranClotureBase.cs, VueEnrolementsCloture). */
export interface VueEnrolements {
  mode: ModeLecture
  message: string | null
  lignes: LigneEnrol[]
  total: number
}

/** Ce que rend le pont (Pont/EcranClotureBase.cs, VueCloture). */
export interface VueCloture {
  mode: ModeLecture
  message: string | null
  /** Les affaires de la base (mode « serveur ») ; vide sinon. */
  lignes: LigneClot[]
  total: number
  /** aaaa-mm-jj : la date qui dit si une limite d'examen est depassee. */
  aujourdhui: string
  /** Les huissiers du répertoire (la liste du champ « Huissier » de la grille d'enrôlement) ; absent ou vide sans serveur. */
  huissiers?: HuissierRepertorie[]
}

const Classements = ['Insuffisance d\'actif', 'Extinction du passif', 'Conversion en liquidation', 'Report']

const Lignes: LigneClot[] = [
  { role: '2024/00318', affaire: 'SARL BOULANGERIE DUVAL', demandeur: 'Me LEROY', defendeur: 'SARL BOULANGERIE DUVAL', chambre: '1re', audience: '2026-09-15', heureAppel: '09:00', classement: 'Insuffisance d\'actif', limiteExamen: '2026-09-12', aFacturer: true, dernierCourrier: '28/08/2026', dossier: '2024B00318', numPc: 'PC-2024-0118', heureDebut: '08:30', dirigeants: 'DUVAL Marc', liquidateurs: 'Me LEROY', forfait: '450,00', huissier: 'SCP HUISSIERS REIMS', codePostalVille: '51100 Reims', acteSaisine: 'Assignation', depot: '2026-03-04', facturation: 'Facturée' },
  { role: '2024/00407', affaire: 'SAS TRANSPORTS MARNE', demandeur: 'Me BLANC', defendeur: 'SAS TRANSPORTS MARNE', chambre: '2e', audience: '2026-09-15', heureAppel: '09:30', classement: 'Extinction du passif', limiteExamen: '2026-09-05', aFacturer: false, dernierCourrier: '12/08/2026', dossier: '2024B00407', numPc: 'PC-2024-0207', heureDebut: '09:00', dirigeants: 'MARTIN Luc', liquidateurs: 'Me BLANC', forfait: '450,00', huissier: '', codePostalVille: '51000 Chalons', acteSaisine: 'Requête', depot: '2026-05-19', facturation: 'À facturer' },
  { role: '2023/01120', affaire: 'EURL COIFFURE MARIE', demandeur: 'Me LEROY', defendeur: 'EURL COIFFURE MARIE', chambre: '1re', audience: '2026-09-22', heureAppel: '10:15', classement: 'Conversion en liquidation', limiteExamen: '2026-09-20', aFacturer: true, dernierCourrier: '02/09/2026', dossier: '2023B01120', numPc: 'PC-2023-0920', heureDebut: '10:00', dirigeants: 'MARIE Sophie', liquidateurs: 'Me LEROY', forfait: '620,00', huissier: 'SCP HUISSIERS REIMS', codePostalVille: '51100 Reims', acteSaisine: 'Assignation', depot: '2025-11-02', facturation: 'Facturée' },
  { role: '2025/00044', affaire: 'SCI DU MOULIN', demandeur: 'Me PETIT', defendeur: 'SCI DU MOULIN', chambre: '3e', audience: '2026-09-29', heureAppel: '11:00', classement: 'Report', limiteExamen: '2026-10-02', aFacturer: false, dernierCourrier: '', dossier: '2025B00044', numPc: 'PC-2025-0044', heureDebut: '10:45', dirigeants: 'BERTIN Andre', liquidateurs: 'Me PETIT', forfait: '380,00', huissier: '', codePostalVille: '51200 Epernay', acteSaisine: 'Requête', depot: '2024-06-12', facturation: 'À facturer' },
  { role: '2022/00876', affaire: 'SARL PLOMBERIE NORD', demandeur: 'Me BLANC', defendeur: 'SARL PLOMBERIE NORD', chambre: '2e', audience: '2026-10-06', heureAppel: '14:00', classement: 'Insuffisance d\'actif', limiteExamen: '2026-09-30', aFacturer: true, dernierCourrier: '19/07/2026', dossier: '2022B00876', numPc: 'PC-2022-0876', heureDebut: '13:30', dirigeants: 'NOEL Patrick', liquidateurs: 'Me BLANC', forfait: '450,00', huissier: 'SCP HUISSIERS NORD', codePostalVille: '51100 Reims', acteSaisine: 'Assignation', depot: '2022-09-08', facturation: 'Facturée' },
]

const TeinteClassement: Record<string, Teinte> = {
  'Insuffisance d\'actif': 'orange', 'Extinction du passif': 'vert', 'Conversion en liquidation': 'rouge', Report: 'ardoise',
}
const TeinteSaisine: Record<string, Teinte> = { Assignation: 'orange', 'Requête': 'bleu' }
const TeinteFacturation: Record<string, Teinte> = { 'Facturée': 'vert', 'À facturer': 'orange' }

/** Le forfait en euros (« 450,00 » -> 450). */
const forfaitDe = (l: LigneClot): number => Number(l.forfait.replace(/\s/g, '').replace(',', '.')) || 0

/** Les criteres de gauche, tels que saisis. Une vue en est un jeu complet. */
export interface CriteresCloture {
  critAffaire: string
  critChambre: string
  critDu: string
  critAu: string
  critAFacturer: boolean
  critExamenDepasse: boolean
  critTypes: ReadonlySet<string>
}

const SansCritere: CriteresCloture = {
  critAffaire: '', critChambre: '', critDu: '', critAu: '', critAFacturer: false, critExamenDepasse: false, critTypes: new Set(),
}

/** La limite d'examen est-elle depassee ? Jamais tant que la date du jour n'est pas connue. */
const enRetardLe = (aujourdhui: string | null) => (l: LigneClot) => aujourdhui !== null && l.limiteExamen < aujourdhui

/**
 * Les affaires de <lignes> qui repondent aux criteres (le filtre de l'ecran, inchange). En base (<enBase>), Du / Au ont deja
 * ete appliques par le serveur, sur la limite d'examen : ils ne filtrent pas une seconde fois sur l'audience (vide en base).
 */
function filtrer(c: CriteresCloture, aujourdhui: string | null, lignes: LigneClot[] = Lignes, enBase = false): LigneClot[] {
  let trouvees = lignes
  if (!estBlanc(c.critAffaire)) {
    const t = c.critAffaire.trim()
    trouvees = trouvees.filter((l) => contientSansCasse(l.affaire, t) || contientSansCasse(l.role, t))
  }
  if (!estBlanc(c.critChambre)) trouvees = trouvees.filter((l) => l.chambre === c.critChambre)
  if (!enBase && c.critDu !== '') trouvees = trouvees.filter((l) => l.audience >= c.critDu)
  if (!enBase && c.critAu !== '') trouvees = trouvees.filter((l) => l.audience <= c.critAu)
  if (c.critTypes.size > 0) trouvees = trouvees.filter((l) => c.critTypes.has(l.classement))
  if (c.critAFacturer) trouvees = trouvees.filter((l) => l.aFacturer)
  if (c.critExamenDepasse) trouvees = trouvees.filter(enRetardLe(aujourdhui))
  return trouvees
}

const memeEnsemble = (a: ReadonlySet<string>, b: ReadonlySet<string>) => a.size === b.size && [...a].every((v) => b.has(v))
const memesCriteres = (a: CriteresCloture, b: CriteresCloture) =>
  a.critAffaire === b.critAffaire && a.critChambre === b.critChambre && a.critDu === b.critDu && a.critAu === b.critAu
  && a.critAFacturer === b.critAFacturer && a.critExamenDepasse === b.critExamenDepasse && memeEnsemble(a.critTypes, b.critTypes)

/** Les vues toujours la : les criteres de facturation, d'examen et de classement de l'ecran. */
export const VuesPrereglees: VueEnregistree<CriteresCloture>[] = [
  { cle: 'toutes', libelle: 'Toutes', criteres: SansCritere },
  { cle: 'a-facturer', libelle: 'À facturer', criteres: { ...SansCritere, critAFacturer: true } },
  { cle: 'examen-depasse', libelle: 'Limite d\'examen dépassée', criteres: { ...SansCritere, critExamenDepasse: true } },
  { cle: 'insuffisance', libelle: 'Insuffisance d\'actif', criteres: { ...SansCritere, critTypes: new Set(['Insuffisance d\'actif']) } },
]

/** Colonnes de « Selection PC » : case, chevron, Affaire, Audience, Classement, Limite, A facturer, Forfait, menu. */
const NbColonnesSelection = 9
/** Colonnes de « Enrolement / requete » : case, Defendeur, Demandeur, Acte de saisine, Audience, Depot (ou Convocation),
 *  Facturation (ou Examen survenu). */
const NbColonnesEnrolement = 7

export interface ProprietesEcranCloture {
  /** Remonte le dossier a ouvrir dans la visionneuse. */
  ouvrirDossier: (dossier: string) => void
  /** L'affaire d'ou l'ecran a ete ouvert (page du dossier) ; absent ou null depuis l'accueil. */
  dossier?: ContexteDossierVue | null
}

export function EcranCloture({ ouvrirDossier, dossier = null }: ProprietesEcranCloture) {
  // v2 presente ces affaires a deux etapes distinctes, avec des colonnes
  // differentes : « Selection PC » puis « Enrolement / requete ».
  const [etapeSelection, setEtapeSelection] = useRepere('étape sélection', true)
  // Ouvert depuis une affaire : cherchee par son NOM, ce que prend le critere
  // « Affaire » (nom ou n de role) -- son numero de dossier n'est pas un n de role.
  const [critAffaire, setCritAffaire] = useRepere('affaire cherchée', dossier?.nom ?? '')
  const [critChambre, setCritChambre] = useRepere('chambre', '')
  const [critDu, setCritDu] = useRepere('du', '')
  const [critAu, setCritAu] = useRepere('au', '')
  const [critAFacturer, setCritAFacturer] = useRepere('à facturer', false)
  const [critExamenDepasse, setCritExamenDepasse] = useRepere('examen dépassé', false)
  const [critTypes, setCritTypes] = useRepere<ReadonlySet<string>>('classements', new Set())
  // La vue du pont : null tant qu'il n'a pas repondu (aucune ligne, aucune n'est en retard).
  const [vue, setVue] = useState<VueCloture | null>(null)
  // La ligne depliee par son chevron (etape « Selection PC »).
  const [ouverte, setOuverte] = useRepere<string | null>('ligne dépliée', null)
  // Ce que le courrier aux debiteurs a repondu ; un geste fait relit les procedures (leur dernier courrier).
  const [annonce, setAnnonce] = useState<CompteRendu>(null)
  const [relecture, setRelecture] = useState(0)
  const [envoi, setEnvoi] = useState(false)
  // Les lignes de la grille d'enrôlement de RIG v2 (OPE_SELECT_PC.cs:345-407), par liquidateur : l'audience par sa date et son heure,
  // le type de classement (vide : CLOT_SO_TYPECLA), l'heure d'appel, l'huissier pris pour ses PC sans huissier.
  const [grille, setGrille] = useBrouillon<Record<string, Partial<ChampsGrille>>>('grille d’enrôlement', {})
  const champsDe = (liquidateur: string): ChampsGrille => ({ ...GrilleVide, ...grille[liquidateur] })
  const changerChamp = (liquidateur: string, champ: keyof ChampsGrille, valeur: string) =>
    setGrille((avant) => {
      const champs = remplis({ ...avant[liquidateur], [champ]: valeur })
      return Object.keys(champs).length > 0 ? { ...avant, [liquidateur]: champs } : sans(avant, [liquidateur])
    })
  // Les instances de clôture enrôlées, lues quand l'onglet « Enrolement / requete » s'ouvre en base.
  const [enrolements, setEnrolements] = useState<VueEnrolements | null>(null)
  // fix-ok: pas un correctif -- lot 25 (plan-0b5d53ce, 04/12/2026) : AJOUT du sous-choix « A imprimer en convocation » (mode 3 de RIG v2 :
  // état, relecture, cases, geste « Imprimer les convocations ») sur l'onglet « Enrolement / requete » ; trois ajouts d'un même écran, aucun défaut corrigé.
  // « A imprimer en convocation » (mode 3 de RIG v2, OPE_RESULTATS.cs:546-600) : les instances sur requête à convoquer, cochées pour l'impression.
  const [convocations, setConvocations] = useRepere('convocations', false)
  const [aConvoquer, setAConvoquer] = useState<VueEnrolements | null>(null)
  // fix-ok: ajout, pas un correctif -- lot 36 (plan-0b5d53ce, 08/12/2026) : le mode 2 « Enrôlement sur requête » n'existait pas à l'écran.
  // « Enrôlement sur requête » (mode 2 de RIG v2) : une requête par PC affichée, PAR LOT ; chaque ligne garde son résultat (écrite, ou refusée
  // avec ses champs en rouge). La grille garde les PC affichées à son ouverture : une PC enrôlée quitte la sélection relue, sa ligne reste
  // avec son résultat.
  const [requetesOuvertes, setRequetesOuvertes] = useRepere('requêtes ouvertes', false)
  const [pcsRequetes, setPcsRequetes] = useRepere<PcDeRequete[]>('PC des requêtes', [])
  const [requetes, setRequetes] = useBrouillon<Record<string, Partial<ChampsRequete>>>('requêtes', {})
  // Les PC dont la requête est ÉCRITE : jamais renvoyées, et absentes de la grille rouverte.
  const [requetesEcrites, setRequetesEcrites] = useRepere<number[]>('requêtes écrites', [])
  // Les requêtes parties dont la réponse n'est pas revenue (programme coupé pendant l'envoi, pont muet) : le serveur accepte une seconde
  // instance sur la même PC (EcritureCloture.cs:916), donc aucune ne repart sans que l'agent ait vérifié.
  const [requetesParties, setRequetesParties] = useRepere<number[]>('requêtes parties', [])
  // Les PC lues depuis l'ouverture de l'écran : une PC de la grille y reste connue quand les dates cherchées changent.
  const [pcsLues, setPcsLues] = useState<Record<string, LigneClot>>({})
  const finirSaisie = useFinDeSaisie()
  const [resultatsRequetes, setResultatsRequetes] = useState<Record<number, ResultatRequete>>({})
  const [facturerRequetes, setFacturerRequetes] = useRepere('facturer les requêtes', true)
  const requeteDe = (id: number): ChampsRequete => ({ ...RequeteVide, ...requetes[id] })
  // Une PC hors de la grille, saisie par son NUMÉRO (la recherche de PC d'OPE_ENROLEMENT_REQUETE, :129-232) : une ligne de plus, d'id négatif.
  const [pcAjoutee, setPcAjoutee] = useBrouillon('PC à ajouter', '')
  function ajouterPcRequete() {
    const numero = pcAjoutee.trim()
    const deja = pcsRequetes.find((l) => l.numPc.trim().toUpperCase() === numero.toUpperCase())
    if (deja && requetesEcrites.includes(deja.id)) setAnnonce({ refus: `La requête de la PC ${numero} est déjà enrôlée.` })
    if (!numero || deja) return
    const id = Math.min(0, ...pcsRequetes.map((l) => l.id), ...requetesEcrites) - 1
    setPcsRequetes((avant) => [...avant, { id, numPc: numero }])
    setRequetes((avant) => ({ ...avant, [id]: {} }))   // la PC ajoutée est déjà une saisie, même sans champ rempli
    setPcAjoutee('')
  }
  const changerRequete = (id: number, champ: keyof ChampsRequete, valeur: string) =>
    setRequetes((avant) => {
      const champs = remplis({ ...avant[id], [champ]: valeur })
      return id < 0 || Object.keys(champs).length > 0 ? { ...avant, [id]: champs } : sans(avant, [id])
    })
  function retirerRequete(id: number) {
    setPcsRequetes((avant) => avant.filter((l) => l.id !== id))
    setRequetes((avant) => sans(avant, [id]))
  }

  // Du / Au sont les dates de la recherche de RIG v2 : en base, chaque changement relit les procedures.
  useEffect(() => {
    let perime = false
    void appeler<VueCloture>('EcranCloture.Affaires', critDu, critAu).then((v) => {
      if (perime) return
      setVue(v)
      if (v.mode === 'serveur') setPcsLues((avant) => ({ ...avant, ...Object.fromEntries(v.lignes.filter((l) => typeof l.id === 'number').map((l) => [l.id, l])) }))
    })
    return () => { perime = true }
  }, [critDu, critAu, relecture])
  const aujourdhui = vue?.aujourdhui ?? null
  const enBase = vue?.mode === 'serveur'
  const ongletEnrolementsEnBase = enBase && !etapeSelection
  useEffect(() => {
    if (!ongletEnrolementsEnBase) return
    let perime = false
    void appeler<VueEnrolements>('EcranCloture.Enrolements', '', '').then((v) => { if (!perime) setEnrolements(v) },
      () => { if (!perime) setEnrolements({ mode: 'erreur', message: "Le pont n'a pas rendu les enrôlements.", lignes: [], total: 0 }) })
    return () => { perime = true }
  }, [ongletEnrolementsEnBase, relecture])
  // Le sous-choix « A imprimer en convocation » relit les instances à convoquer, à chaque geste fait.
  useEffect(() => {
    if (!ongletEnrolementsEnBase || !convocations) return
    let perime = false
    void appeler<VueEnrolements>('EcranCloture.ConvocationsAImprimer').then((v) => { if (!perime) setAConvoquer(v) },
      () => { if (!perime) setAConvoquer({ mode: 'erreur', message: "Le pont n'a pas rendu les convocations à imprimer.", lignes: [], total: 0 }) })
    return () => { perime = true }
  }, [ongletEnrolementsEnBase, convocations, relecture])
  const source = convocations ? aConvoquer : enrolements
  const lignesEnrol = ongletEnrolementsEnBase ? source?.lignes ?? [] : []
  // « Aller a une affaire… » cherche aussi parmi les instances relues : défendeur, n° de rôle ou n° de PC.
  const instancesAffichees = estBlanc(critAffaire) ? lignesEnrol : lignesEnrol.filter((e) =>
    contientSansCasse(e.defendeur, critAffaire.trim()) || contientSansCasse(e.role, critAffaire.trim()) || contientSansCasse(e.numPc, critAffaire.trim()))
  // La base en mode « serveur », les exemples en demonstration ; rien quand la base n'a pas repondu.
  const lignes: LigneClot[] = vue === null ? [] : enBase ? vue.lignes : vue.mode === 'demo' ? Lignes : []
  const Chambres = distinctsTries(lignes.map((l) => l.chambre).filter((c) => c !== ''))

  const enRetard = enRetardLe(aujourdhui)
  const criteres: CriteresCloture = { critAffaire, critChambre, critDu, critAu, critAFacturer, critExamenDepasse, critTypes }

  /** « Enrôler sur saisine d'office » (mode de clôture 1 de RIG v2) des PC affichées, selon la grille d'enrôlement (une ligne par
   *  liquidateur) : écrit par le serveur ; fait, les procédures sont relues (une PC enrôlée quitte la sélection) et l'onglet
   *  « Enrolement / requete » montre les instances. */
  async function enroler() {
    setEnvoi(true)
    try {
      const ids = trouvees.map((l) => l.id).filter((id): id is number => typeof id === 'number')
      const lignesGrille = lignesEnrolement.map((g) => ({ liquidateur: g.liquidateur, ...champsDe(g.liquidateur) }))
      const r = await appeler<ResultatGesteVue>('EcranCloture.EnrolerSurSaisineOffice', ids, lignesGrille, false)
      setAnnonce(r.fait || r.sansEcrivain ? r.message : { refus: r.message })
      if (r.fait) { setGrille((avant) => sans(avant, lignesGrille.map((g) => g.liquidateur))); setRelecture((n) => n + 1); setEtapeSelection(false) }
    } catch {
      setAnnonce({ refus: "Le pont n'a pas répondu : rien n'est enregistré." })
    } finally {
      setEnvoi(false)
    }
  }

  /** « Enrôlement sur requête » (mode 2 de RIG v2) des PC de la grille des requêtes, PAR LOT : une requête par PC, chacune enregistrée seule
   *  (une PC refusée n'empêche pas les autres) ; chaque ligne montre son résultat, ses champs fautifs en rouge ; puis le récapitulatif. */
  async function enrolerRequetes(envoyees: PcDeRequete[]) {
    setEnvoi(true)
    setRequetesParties(envoyees.map((l) => l.id))
    finirSaisie()   // noté tout de suite, avant que l'envoi parte
    try {
      const lot = await appeler<LotRequetes>('EcranCloture.EnrolerSurRequete',
        // Une PC ajoutée par son numéro (id négatif à l'écran) part par son numéro : le serveur la cherche comme la recherche de PC de RIG v2.
        envoyees.map((l) => ({ idPc: l.id, numPc: l.id < 0 ? l.numPc : null, ...requeteDe(l.id), articles: facturerRequetes ? requeteDe(l.id).articles : '' })),
        facturerRequetes)
      const resultats: Record<number, ResultatRequete> = { ...resultatsRequetes }
      for (const { idPc, resultat } of lot.lignes) {
        const erreurs: Record<string, string> = {}
        for (const e of resultat.erreurs ?? []) erreurs[e.champ] = erreurs[e.champ] ? `${erreurs[e.champ]} ${e.message}` : e.message
        resultats[idPc] = { etat: resultat.fait ? 'ecrite' : resultat.sansEcrivain ? 'demonstration' : 'refusee', message: resultat.message, erreurs, champs: requeteDe(idPc) }
      }
      setResultatsRequetes(resultats)
      setRequetesParties([])
      const ecrites = lot.lignes.filter((l) => l.resultat.fait).map((l) => l.idPc)
      if (ecrites.length > 0) {
        setRequetesEcrites((avant) => [...avant, ...ecrites])
        setRequetes((avant) => sans(avant, ecrites))
        finirSaisie()   // garde tout de suite : un arrêt brutal ne doit pas les faire revenir
      }
      const faites = ecrites.length
      const refusees = lot.lignes.length - faites
      const bilan = `Enrôlement sur requête : ${faites} requête(s) enrôlée(s), ${refusees} à corriger (en rouge dans la grille).`
      const recap = lot.recapitulatif ? ` ${lot.recapitulatif.message}` : ''
      setAnnonce(refusees > 0 ? { refus: bilan + recap } : bilan + recap)
      if (faites > 0) setRelecture((n) => n + 1)
    } catch {
      setAnnonce({ aVerifier: "Le pont n'a pas répondu : des requêtes ont pu être enrôlées. Vérifiez-les avant de les renvoyer." })
    } finally {
      setEnvoi(false)
    }
  }

  /** « Courrier aux débiteurs » (mode de clôture 5 de RIG v2, cases cochées par défaut : les PC affichées) : écrit par le serveur ;
   *  fait, les procédures sont relues (leur dernier courrier). */
  async function courrierDebiteurs() {
    setEnvoi(true)
    try {
      const ids = trouvees.map((l) => l.id).filter((id): id is number => typeof id === 'number')
      const r = await appeler<ResultatGesteVue>('EcranCloture.CourrierDebiteurs', ids, false)
      setAnnonce(r.fait || r.sansEcrivain ? r.message : { refus: r.message })
      if (r.fait) setRelecture((n) => n + 1)
    } catch {
      setAnnonce({ refus: "Le pont n'a pas répondu : rien n'est enregistré." })
    } finally {
      setEnvoi(false)
    }
  }

  /** « Convocations à imprimer » (mode 3 de RIG v2) des instances cochées : écrit par le serveur ; fait, la liste est relue et les
   *  cases se vident. */
  async function imprimerConvocations() {
    setEnvoi(true)
    try {
      const r = await appeler<ResultatGesteVue>('EcranCloture.ConvoquerRequetes', idsConvocation)
      setAnnonce(r.fait || r.sansEcrivain ? r.message : { refus: r.message })
      if (r.fait) { selection.vider(); setRelecture((n) => n + 1) }
    } catch {
      setAnnonce({ refus: "Le pont n'a pas répondu : rien n'est enregistré." })
    } finally {
      setEnvoi(false)
    }
  }

  /** « Liste préparatoire à l'enrôlement » (mode 4 de RIG v2) des PC affichées : écrit par le serveur (une édition par liquidateur) ; aucune
   *  procédure n'est modifiée, donc pas de relecture. */
  async function listePreparatoire() {
    setEnvoi(true)
    try {
      const ids = trouvees.map((l) => l.id).filter((id): id is number => typeof id === 'number')
      const r = await appeler<ResultatGesteVue>('EcranCloture.ListePreparatoire', ids)
      setAnnonce(r.fait || r.sansEcrivain ? r.message : { refus: r.message })
    } catch {
      setAnnonce({ refus: "Le pont n'a pas répondu : rien n'est enregistré." })
    } finally {
      setEnvoi(false)
    }
  }

  function basculer(t: string) {
    setCritTypes((avant) => {
      const s = new Set(avant)
      if (!s.delete(t)) s.add(t)
      return s
    })
  }

  /** Pose un jeu complet de criteres : une vue choisie, ou « Effacer ». */
  function poserCriteres(c: CriteresCloture) {
    setCritAffaire(c.critAffaire); setCritChambre(c.critChambre)
    setCritDu(c.critDu); setCritAu(c.critAu)
    setCritAFacturer(c.critAFacturer); setCritExamenDepasse(c.critExamenDepasse)
    setCritTypes(new Set(c.critTypes))
  }

  function effacer() {
    poserCriteres(SansCritere)
  }

  const trouvees = filtrer(criteres, aujourdhui, lignes, enBase)
  // La grille d'enrôlement des PC affichées (en base seulement : le geste est écrit par le serveur).
  const lignesEnrolement = enBase ? grilleEnrolement(trouvees, lignes) : []
  const huissiers = vue?.huissiers ?? []
  // Une ligne remplie dont le liquidateur n'a plus aucune PC dans la liste : elle ne part pas, et se dit.
  const liquidateursAbsents = enBase ? Object.keys(grille).filter((nom) => !lignes.some((l) => liquidateursDe(l).includes(nom))) : []
  // La grille des requêtes : chaque PC relue. `lue` absente : pas encore relue, ou (disparue) sortie de la sélection depuis la fermeture.
  const lignesRequetes = pcsRequetes.map(({ id, numPc }) => {
    const lue = id < 0 ? { ...LigneSaisieParNumero, numPc } : pcsLues[id]
    return { id, numPc, lue, resultat: resultatsRequetes[id], ecrite: requetesEcrites.includes(id), disparue: enBase && !lue,
             sansReponse: !envoi && requetesParties.includes(id) }
  }).filter((l) => !l.ecrite || l.resultat)
  const requetesAEnvoyer = lignesRequetes.filter((l) => l.lue && !l.ecrite && !l.sansReponse)

  function basculerRequetes() {
    if (!requetesOuvertes) {
      // Les PC affichées, et celles dont une requête est déjà commencée.
      const affichees = trouvees.flatMap((l) => (typeof l.id === 'number' && !requetesEcrites.includes(l.id) ? [{ id: l.id, numPc: l.numPc }] : []))
      setPcsRequetes((avant) => [...affichees, ...avant.filter((p) => requetes[p.id] !== undefined && !affichees.some((a) => a.id === p.id))])
      setResultatsRequetes({})
    }
    setRequetesOuvertes(!requetesOuvertes)
  }

  const { vues, active: vueActive, enregistrer: enregistrerVue } = useVuesDeSession('Cloture', VuesPrereglees, criteres, memesCriteres)

  // Les chiffres de la tete, des cartes et du pied : sur la liste affichee.
  const forfaits = trouvees.reduce((s, l) => s + forfaitDe(l), 0)
  const forfaitMax = trouvees.reduce((m, l) => Math.max(m, forfaitDe(l)), 0)
  // En base, aucun montant de forfait : la seule donnee est la case « Forfait » de RIG v2 (PRCLL_FORFAIT_FACTURE,
  // Pont/EcranClotureBase.cs). La tete, la carte et le pied la COMPTENT, au lieu d'un « 0,00 € » qui serait faux.
  const auForfait = trouvees.filter((l) => l.auForfait === true).length
  const aFacturer = trouvees.filter((l) => l.aFacturer).length
  const depassees = trouvees.filter(enRetard).length
  const parClassement = (c: string) => trouvees.filter((l) => l.classement === c)
  const nbColonnes = etapeSelection ? NbColonnesSelection : NbColonnesEnrolement

  // Les lignes cochées de la liste affichée ; la clé porte la liste (PC, enrôlement, instances, convocations) : changer d'onglet
  // ne garde aucune case d'une autre liste. Les convocations cochées sont celles qu'imprime « Imprimer les convocations ».
  const liste = etapeSelection ? 'pc' : !ongletEnrolementsEnBase ? 'enr' : convocations ? 'conv' : 'inst'
  const cleInstance = (e: LigneEnrol) => `${liste}:${e.idInstance}`
  const clePc = (l: LigneClot) => `${liste}:${l.role}`
  const selection = useSelectionListe(ongletEnrolementsEnBase ? instancesAffichees.map(cleInstance) : trouvees.map(clePc))
  const instancesCochees = ongletEnrolementsEnBase ? instancesAffichees.filter((e) => selection.estCochee(cleInstance(e))) : []
  const pcCochees = ongletEnrolementsEnBase ? [] : trouvees.filter((l) => selection.estCochee(clePc(l)))
  const idsConvocation = convocations ? instancesCochees.map((e) => e.idInstance) : []
  const exportCoches = ongletEnrolementsEnBase
    ? actionsExportCopie({
        fichier: convocations ? 'convocations-a-imprimer.csv' : 'instances-enrolees.csv',
        entetes: ['Défendeur', 'Role', 'PC', 'Demandeur', 'Acte de saisine', 'Audience', 'Convocation', 'Examen survenu'],
        lignes: () => instancesCochees.map((e) => [e.defendeur, e.role, e.numPc, e.demandeur, e.acteSaisine,
                                                   `${dateCourte(e.audience)} ${e.heureAudience}`.trim(),
                                                   `${e.convocation} ${dateCourte(e.dateConvocation)}`.trim(), dateCourte(e.examenSurvenu)]),
      })
    : etapeSelection
      ? actionsExportCopie({
          fichier: 'selection-pc.csv',
          entetes: ["Nom de l'Affaire", 'PC', 'Chambre', "Date d'audience", 'Type de classement', 'Limite Examen', 'À facturer', 'Forfait'],
          lignes: () => pcCochees.map((l) => [l.affaire, l.numPc, l.chambre, `${dateCourte(l.audience)} ${l.heureAppel}`.trim(), l.classement,
                                              dateCourte(l.limiteExamen), l.aFacturer ? 'oui' : '',
                                              l.auForfait === undefined || l.auForfait === null ? montant(forfaitDe(l)) : l.auForfait ? 'au forfait' : '']),
        })
      : actionsExportCopie({
          fichier: 'enrolement-requete.csv',
          entetes: ['Défendeur', 'Role', 'PC', 'Demandeur', 'Acte de saisine', 'Audience', 'Dépôt', 'Facturation'],
          lignes: () => pcCochees.map((l) => [l.defendeur, l.role, l.numPc, l.demandeur, l.acteSaisine, dateCourte(l.audience),
                                              dateCourte(l.depot), l.facturation]),
        })

  return (
    <div className="rig-proc__corps" data-saisie-tenue="">

      <aside className="rig-criteres rig-panneau">
        <Intitule className="rig-kicker" style={{ marginBottom: 'var(--rig-esp-3)' }}>Filtres d'examen</Intitule>

        <label className="rig-saisie-champ">
          <span className="rig-saisie-champ__libelle">Chambre</span>
          <select className="rig-saisie-champ__saisie" value={critChambre} onChange={(e) => setCritChambre(e.target.value)}>
            <option value="">Toutes</option>
            {Chambres.map((c) => <option key={c} value={c}>{c}</option>)}
          </select>
        </label>

        <div className="rig-criteres__bloc">
          <Intitule className="rig-kicker">{enBase ? "Limite d'examen" : "Date d'audience"}</Intitule>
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
          <Intitule className="rig-kicker">Type de classement</Intitule>
          {Classements.map((v) => (
            <button key={v} className={`rig-bascule${critTypes.has(v) ? ' rig-bascule--actif' : ''}`}
                    onClick={() => basculer(v)}>
              <span className="rig-bascule__temoin"></span>
              <span>{v}</span>
            </button>
          ))}
        </div>

        <div className="rig-criteres__bloc">
          <button className={`rig-bascule${critAFacturer ? ' rig-bascule--actif' : ''}`}
                  onClick={() => setCritAFacturer(!critAFacturer)}>
            <span className="rig-bascule__temoin"></span>
            <span>À facturer uniquement</span>
          </button>
          <button className={`rig-bascule${critExamenDepasse ? ' rig-bascule--actif' : ''}`}
                  onClick={() => setCritExamenDepasse(!critExamenDepasse)}>
            <span className="rig-bascule__temoin"></span>
            <span>Limite d'examen dépassée</span>
          </button>
        </div>

        <div className="rig-criteres__actions">
          <button className="rig-bouton" onClick={effacer}>Effacer</button>
          {enBase && (
            <button className="rig-bouton rig-bouton--fort" disabled={envoi || trouvees.length === 0}
                    title="Mode de clôture « Enrôlement sur saisine d'office » de RIG v2 : une instance de clôture par PC affichée, appelée à l'audience de la ligne de son liquidateur (grille d'enrôlement), sa convocation, l'examen de clôture survenu, le récapitulatif"
                    onClick={() => void enroler()}>Enrôler sur saisine d'office</button>
          )}
          {enBase && etapeSelection && (
            <button className="rig-bouton" disabled={envoi || (!requetesOuvertes && trouvees.length === 0)} aria-pressed={requetesOuvertes}
                    title="Mode de clôture « Enrôlement sur requête » de RIG v2 : une requête saisie par PC affichée (saisine, acte, nature, demandeur, audience facultative), par lot ; chaque PC reçoit son instance de clôture, sa demande, sa facture et son examen de clôture survenu"
                    onClick={basculerRequetes}>Enrôler sur requête</button>
          )}
          {enBase && (
            <button className="rig-bouton" disabled={envoi || trouvees.length === 0}
                    title="Mode de clôture « Courrier aux débiteurs » de RIG v2 : l'évènement, la demande et le courrier de chaque PC affichée"
                    onClick={() => void courrierDebiteurs()}>Courrier aux débiteurs</button>
          )}
          {enBase && etapeSelection && (
            <button className="rig-bouton" disabled={envoi || trouvees.length === 0}
                    title="Mode de clôture « Liste préparatoire à l'enrôlement » de RIG v2 : une édition à imprimer par liquidateur, avec les PC de sa liste ; aucune procédure n'est modifiée"
                    onClick={() => void listePreparatoire()}>Liste préparatoire</button>
          )}
          {enBase && ongletEnrolementsEnBase && convocations && (
            <button className="rig-bouton rig-bouton--fort" disabled={envoi || idsConvocation.length === 0}
                    title="Mode de clôture « Convocations à imprimer » de RIG v2 : pour chaque instance cochée, sa convocation (évènement survenu à la date d'enrôlement, demande d'impression, éditions dans la file)"
                    onClick={() => void imprimerConvocations()}>Imprimer les convocations ({idsConvocation.length})</button>
          )}
        </div>
        <Annonce texte={annonce} />
      </aside>

      <ListeModerne etiquette="Procédures collectives à clôturer">
        <EnteteListe titreMontre titre={etapeSelection ? 'Sélection des procédures collectives' : convocations ? 'Convocations à imprimer' : 'Enrôlement et requête'}
                     synthese={ongletEnrolementsEnBase
                       ? <>{instancesAffichees.length}{convocations
                             ? (instancesAffichees.length > 1 ? ' instances à imprimer en convocation' : ' instance à imprimer en convocation')
                             : (instancesAffichees.length > 1 ? ' instances de clôture enrôlées' : ' instance de clôture enrôlée')}
                           {` sur ${source?.total ?? 0}, les plus recentes d'abord`}</>
                       : <>{trouvees.length}{trouvees.length > 1 ? ' affaires' : ' affaire'}{` sur ${enBase ? vue.total : lignes.length} · `}
                       <b>{aFacturer}</b>{' à facturer · '}
                       {enBase ? <><b>{auForfait}</b>{' au forfait'}</> : <>{'forfaits '}<b>{montant(forfaits)}</b></>}</>}
                     filtre={{ valeur: critAffaire, changer: setCritAffaire, indication: 'Aller à une affaire…',
                               // Une instance relue ne porte pas son dossier : Entrée n'ouvre rien dans cet onglet.
                               valider: () => { if (!ongletEnrolementsEnBase && trouvees.length === 1) ouvrirDossier(trouvees[0]!.dossier) } }} />
        <ProvenanceEcran mode={vue?.mode} message={vue?.message} quoi="Affaires" />
        <div className="rig-onglets" style={{ margin: 'var(--rig-esp-3) var(--rig-esp-4) 0' }}>
          <button className={`rig-onglet${etapeSelection ? ' rig-onglet--actif' : ''}`}
                  onClick={() => setEtapeSelection(true)}>Sélection PC</button>
          <button className={`rig-onglet${etapeSelection ? '' : ' rig-onglet--actif'}`}
                  onClick={() => setEtapeSelection(false)}>Enrôlement / requête</button>
        </div>

        {/* Les cartes et les vues chiffrent la sélection de PC : absentes de l'onglet des instances relues en base. */}
        {!ongletEnrolementsEnBase && <CartesChiffrees cartes={[
          enBase ? { cle: 'au-forfait', titre: 'Au forfait', valeur: auForfait, complement: `sur ${trouvees.length}`,
                     teinte: 'ardoise' } :
          { cle: 'forfaits', titre: 'Forfaits', valeur: montant(forfaits),
            ...(critTypes.size > 0 ? { choisir: () => setCritTypes(new Set()), indication: 'Tous les classements' } : {}),
            segments: Classements.map((c) => {
              const somme = parClassement(c).reduce((s, l) => s + forfaitDe(l), 0)
              return { cle: c, libelle: c, valeur: somme, texte: montant(somme), teinte: TeinteClassement[c] ?? 'gris',
                       actif: critTypes.has(c), choisir: () => basculer(c) }
            }) },
          { cle: 'a-facturer', titre: 'À facturer', valeur: aFacturer, complement: `sur ${trouvees.length}`,
            teinte: 'orange',
            actif: critAFacturer, choisir: () => setCritAFacturer(!critAFacturer),
            indication: critAFacturer ? 'Toutes les affaires' : 'Seulement les affaires à facturer' },
          { cle: 'examen', titre: 'Limite d\'examen dépassée', valeur: depassees, complement: `sur ${trouvees.length}`,
            teinte: 'rouge',
            actif: critExamenDepasse, choisir: () => setCritExamenDepasse(!critExamenDepasse),
            indication: critExamenDepasse ? 'Toutes les affaires' : 'Seulement les limites depassees' },
        ]} />}

        {!ongletEnrolementsEnBase && (
          <VuesListe vues={vues.map((v) => ({ cle: v.cle, libelle: v.libelle, compte: filtrer(v.criteres, aujourdhui, lignes, enBase).length }))}
                     active={vueActive} enregistrer={enregistrerVue}
                     choisir={(cle) => { const v = vues.find((x) => x.cle === cle); if (v) poserCriteres(v.criteres) }} />
        )}

        {ongletEnrolementsEnBase && (
          // Le sous-choix de l'onglet : les instances enrôlées (relecture), ou celles qui restent à imprimer en convocation (mode 3).
          <div className="rig-onglets" style={{ margin: 'var(--rig-esp-3) var(--rig-esp-4) 0' }}>
            <button className={`rig-onglet${convocations ? '' : ' rig-onglet--actif'}`}
                    onClick={() => setConvocations(false)}>Instances enrôlées</button>
            <button className={`rig-onglet${convocations ? ' rig-onglet--actif' : ''}`}
                    onClick={() => setConvocations(true)}>À imprimer en convocation</button>
          </div>
        )}

        <div className="rig-table-cadre">
          <table className="rig-table rig-lm-table">
            {etapeSelection ? (
              <colgroup>
                <col style={{ width: 34 }} /><col style={{ width: 30 }} /><col /><col style={{ width: '15%' }} /><col style={{ width: '19%' }} />
                <col style={{ width: '13%' }} /><col style={{ width: '10%' }} /><col style={{ width: '14%' }} /><col style={{ width: 34 }} />
              </colgroup>
            ) : (
              <colgroup>
                <col style={{ width: 34 }} />
                <col /><col style={{ width: '13%' }} /><col style={{ width: '15%' }} /><col style={{ width: '12%' }} />
                <col style={{ width: '12%' }} /><col style={{ width: '14%' }} />
              </colgroup>
            )}
            <thead>
              {etapeSelection ? (
                // Colonnes de « 1-4-5 Selection PC » (RIG v2) : les secondaires sont dans la ligne depliee.
                <tr>
                  <EnteteCase etat={selection.etat} basculer={selection.basculerToutes} desactive={trouvees.length === 0} />
                  <th aria-label="Déplier"></th>
                  <th>Nom de l'Affaire</th>
                  <th>Date d'audience</th>
                  <th>Type de classement</th>
                  <th>Limite Examen</th>
                  <th>À facturer</th>
                  <th className="rig-lm-droite">Forfait</th>
                  <th aria-label="Actions"></th>
                </tr>
              ) : ongletEnrolementsEnBase ? (
                // En base, les instances de clôture enrôlées (étape « Résultats » de RIG v2, OPE_RESULTATS.cs:267-299) : N Role et N PC
                // sous le défendeur, puis ce que l'enrôlement a posé (appel, convocation, 4CLO de la PC survenu).
                <tr>
                  <EnteteCase etat={selection.etat} basculer={selection.basculerToutes} desactive={instancesAffichees.length === 0} />
                  <th>Défendeur</th>
                  <th>Demandeur</th>
                  <th>Acte de saisine</th>
                  <th>Audience</th>
                  <th>Convocation</th>
                  <th>Examen survenu</th>
                </tr>
              ) : (
                // Colonnes de « 2-3 Enrolement Requete » (RIG v2) : N Role et N PC sous le defendeur.
                <tr>
                  <EnteteCase etat={selection.etat} basculer={selection.basculerToutes} desactive={trouvees.length === 0} />
                  <th>Défendeur</th>
                  <th>Demandeur</th>
                  <th>Acte de saisine</th>
                  <th>Audience</th>
                  <th>Dépôt</th>
                  <th>Facturation</th>
                </tr>
              )}
            </thead>
            <tbody>
              {ongletEnrolementsEnBase && instancesAffichees.map((e) => (
                <tr key={e.idInstance}>
                  <CelluleCase cochee={selection.estCochee(cleInstance(e))} basculer={(plage) => selection.basculer(cleInstance(e), plage)}
                               libelle={convocations ? `Imprimer la convocation — ${e.role} · ${e.numPc}` : `Cocher l'instance ${e.role} · ${e.numPc}`} />
                  <CelluleIdentite nom={e.defendeur} objet={`${e.role} · ${e.numPc}`}
                                   titre={`${e.defendeur} — role ${e.role} (répertoire ${e.repertoire}) · ${e.numPc}`} />
                  <td title={e.demandeur}>{e.demandeur}</td>
                  <td title={e.acteSaisine}>{e.acteSaisine}</td>
                  <td className="rig-table__mono" title={[e.chambre && `chambre ${e.chambre}`, e.classement && `classement ${e.classement}`,
                                                          e.heureAppel && `appel a ${e.heureAppel}`].filter(Boolean).join(' · ')}>
                    {dateCourte(e.audience)} {e.heureAudience}
                  </td>
                  <td className="rig-table__mono" title={e.huissierConvocation ? `convocation adressée a l'huissier ${e.huissierConvocation}` : undefined}>
                    {e.convocation} {dateCourte(e.dateConvocation)}
                    {e.huissierConvocation ? <div className="rig-lm-identite__objet">huissier {e.huissierConvocation}</div> : null}
                  </td>
                  <td>{e.examenSurvenu !== '' && <PointEtat teinte="vert">{dateCourte(e.examenSurvenu)}</PointEtat>}</td>
                </tr>
              ))}
              {ongletEnrolementsEnBase && instancesAffichees.length === 0 && (
                <tr><td colSpan={NbColonnesEnrolement} className="rig-table__vide">
                  {lignesEnrol.length > 0 ? 'Aucune instance ne répond à ce filtre.'
                                          : enrolements?.message ?? 'Aucune instance de clôture enrôlée.'}
                </td></tr>
              )}
              {!ongletEnrolementsEnBase && trouvees.map((ligne) => {
                const retard = enRetard(ligne)
                const estOuverte = etapeSelection && ouverte === ligne.role
                const ouvrir: ActionLigne = { libelle: 'Ouvrir le dossier', agir: () => ouvrirDossier(ligne.dossier) }
                const classes = [retard ? 'rig-table__ligne--alerte' : '', estOuverte ? 'rig-lm-ouverte' : ''].filter(Boolean).join(' ')
                return (
                  <Fragment key={ligne.role}>
                  <tr className={classes} onClick={() => ouvrirDossier(ligne.dossier)}>
                    <CelluleCase cochee={selection.estCochee(clePc(ligne))} basculer={(plage) => selection.basculer(clePc(ligne), plage)}
                                 libelle={`Cocher l'affaire ${ligne.numPc}`} />
                    {etapeSelection ? (
                      <>
                        <CelluleChevron ouverte={estOuverte} basculer={() => setOuverte(estOuverte ? null : ligne.role)} />
                        <CelluleIdentite nom={ligne.affaire} objet={[ligne.numPc, ligne.chambre, jugesEnBref(ligne)].filter((t) => t !== '').join(' · ')}
                                         titre={`${ligne.affaire} — ${ligne.numPc} · chambre ${ligne.chambre}${ligne.juges ? `\nJuges commissaires : ${ligne.juges.join(', ') || 'aucun juge associé'}` : ''}`} />
                        <td className="rig-table__mono">{dateCourte(ligne.audience)} {ligne.heureAppel}</td>
                        <td title={ligne.classement}>
                          {ligne.classement ? <Pastille teinte={TeinteClassement[ligne.classement] ?? 'gris'}>{ligne.classement}</Pastille> : null}
                        </td>
                        <td>
                          <PointEtat teinte={aujourdhui === null ? 'gris' : retard ? 'rouge' : 'vert'}>{dateCourte(ligne.limiteExamen)}</PointEtat>
                        </td>
                        <td>{ligne.aFacturer && <PointEtat teinte="orange">oui</PointEtat>}</td>
                        {ligne.auForfait === undefined || ligne.auForfait === null ? (
                          <td className="rig-lm-droite" title={`${ligne.forfait} €`}>
                            <MontantBarre valeur={forfaitDe(ligne)} max={forfaitMax} texte={montant(forfaitDe(ligne))} />
                          </td>
                        ) : (
                          <td className="rig-lm-droite" title="Case « Forfait » de RIG v2 (PRCLL_FORFAIT_FACTURE)">
                            {ligne.auForfait && <PointEtat teinte="ardoise">au forfait</PointEtat>}
                          </td>
                        )}
                        <td className="rig-lm-cellule-menu">
                          <MenuLigne libelle={`Actions de l'affaire ${ligne.numPc}`} actions={[
                            ouvrir,
                            { libelle: estOuverte ? 'Replier la ligne' : 'Déplier la ligne', agir: () => setOuverte(estOuverte ? null : ligne.role) },
                          ]} />
                        </td>
                      </>
                    ) : (
                      <>
                        <CelluleIdentite nom={ligne.defendeur} objet={`${ligne.role} · ${ligne.numPc}`}
                                         titre={`${ligne.defendeur} — role ${ligne.role} · ${ligne.numPc}`} />
                        <td title={ligne.demandeur}>{ligne.demandeur}</td>
                        <td title={ligne.acteSaisine}><Pastille teinte={TeinteSaisine[ligne.acteSaisine] ?? 'gris'}>{ligne.acteSaisine}</Pastille></td>
                        <td className="rig-table__mono">{dateCourte(ligne.audience)}</td>
                        <td className="rig-table__mono">{dateCourte(ligne.depot)}</td>
                        <td><PointEtat teinte={TeinteFacturation[ligne.facturation] ?? 'gris'}>{ligne.facturation}</PointEtat></td>
                      </>
                    )}
                  </tr>
                  {estOuverte && (
                    <LigneDetail nom={ligne.affaire} precisions={ligne.numPc} fermer={() => setOuverte(null)}
                                 colonnes={NbColonnesSelection} actions={[{ ...ouvrir, fort: true }]} champs={[
                      { libelle: 'Heure de début', valeur: ligne.heureDebut },
                      { libelle: 'Dernier courrier envoyé', valeur: ligne.dernierCourrier },
                      { libelle: 'Dirigeants', valeur: ligne.dirigeants },
                      { libelle: 'Liquidateurs', valeur: ligne.liquidateurs },
                      { libelle: 'Juges commissaires', valeur: (ligne.juges ?? []).join(' / ') },
                      { libelle: 'Huissier', valeur: ligne.huissier },
                      { libelle: 'Code Postal - Ville', valeur: ligne.codePostalVille },
                    ]} />
                  )}
                  </Fragment>
                )
              })}
              {!ongletEnrolementsEnBase && trouvees.length === 0 && (
                <tr><td colSpan={nbColonnes} className="rig-table__vide">Aucune affaire ne répond à ces filtres.</td></tr>
              )}
            </tbody>
          </table>
        </div>

        {ongletEnrolementsEnBase ? (
          // Les instances affichées et, parmi elles, celles dont le 4CLO de la PC est survenu ; une instance relue n'ouvre pas de dossier.
          <PiedListe>
            <span><b>{instancesAffichees.length}</b>{instancesAffichees.length > 1 ? ' instances affichées' : ' instance affichée'}</span>
            <span>Examen survenu <b>{instancesAffichees.filter((e) => e.examenSurvenu !== '').length}</b></span>
          </PiedListe>
        ) : (
          <PiedListe aide="Clic sur une ligne pour ouvrir le dossier.">
            <span><b>{trouvees.length}</b>{trouvees.length > 1 ? ' affaires affichées' : ' affaire affichée'}</span>
            {enBase ? <span>Au forfait <b>{auForfait}</b></span> : <span>Forfaits <b>{montant(forfaits)}</b></span>}
            <span>À facturer <b>{aFacturer}</b></span>
            <span>Limite dépassée <b>{depassees}</b></span>
          </PiedListe>
        )}

        <BarreSelection nombre={ongletEnrolementsEnBase ? instancesCochees.length : pcCochees.length} vider={selection.vider}
                        actions={convocations && ongletEnrolementsEnBase
                          ? [{ libelle: 'Imprimer les convocations', fort: true, desactive: envoi,
                               titre: 'Mode de clôture « Convocations à imprimer » de RIG v2, pour les instances cochées',
                               agir: () => void imprimerConvocations() }, ...exportCoches]
                          : exportCoches} />

        {etapeSelection && liquidateursAbsents.length > 0 && (
          <p className="rig-eg-note" role="note">
            Vous avez rempli l’enrôlement d’un liquidateur qui n’a plus de procédure à clôturer dans cette liste : {liquidateursAbsents.join(', ')}.{' '}
            <button type="button" className="rig-bouton rig-bouton--plat" onClick={() => setGrille((avant) => sans(avant, liquidateursAbsents))}>Retirer cette saisie</button>
          </p>
        )}

        {etapeSelection && lignesEnrolement.length > 0 && (
          // La grille d'enrôlement de RIG v2 (ultDGVEnrolement, OPE_SELECT_PC.cs:311-409) : une ligne par liquidateur des PC affichées.
          <section aria-label="Grille d'enrôlement" style={{ margin: 'var(--rig-esp-3) var(--rig-esp-4)' }}>
            <Mosaique>
              <Bloc titre="Enrôlement sur saisine d'office : une ligne par liquidateur" teinte="orange" large>
                <div className="rig-table-cadre">
                <table className="rig-table">
                  <thead>
                    <tr>
                      <th>Nombre d'affaires</th>
                      <th>Liquidateurs</th>
                      <th>Date d'audience</th>
                      <th>Heure de début</th>
                      <th>Type de classement</th>
                      <th>Heure d'appel</th>
                      <th>Huissier utilisé si vide ci-dessus</th>
                    </tr>
                  </thead>
                  <tbody>
                    {lignesEnrolement.map((g) => {
                      const c = champsDe(g.liquidateur)
                      return (
                        <tr key={g.liquidateur}>
                          <td className="rig-table__mono">{g.affichees}/{g.total}</td>
                          <td title={g.liquidateur}>{g.liquidateur}</td>
                          <td>
                            <input className="rig-saisie-champ__saisie" type="date" aria-label={`Date d'audience — ${g.liquidateur}`} value={c.dateAudience}
                                   onChange={(e) => changerChamp(g.liquidateur, 'dateAudience', e.target.value)} />
                          </td>
                          <td>
                            <input className="rig-saisie-champ__saisie" aria-label={`Heure de début — ${g.liquidateur}`} value={c.heureAudience}
                                   placeholder="09:30" maxLength={5} size={5} onChange={(e) => changerChamp(g.liquidateur, 'heureAudience', e.target.value)} />
                          </td>
                          <td>
                            <input className="rig-saisie-champ__saisie" aria-label={`Type de classement — ${g.liquidateur}`} value={c.classement}
                                   placeholder="par défaut" maxLength={5} size={8} onChange={(e) => changerChamp(g.liquidateur, 'classement', e.target.value)} />
                          </td>
                          <td>
                            <input className="rig-saisie-champ__saisie" aria-label={`Heure d'appel — ${g.liquidateur}`} value={c.heureAppel}
                                   placeholder="09:45" maxLength={5} size={5} onChange={(e) => changerChamp(g.liquidateur, 'heureAppel', e.target.value)} />
                          </td>
                          <td>
                            {/* Le choix et, dessous, les PC du liquidateur sans huissier : une liste à toute la largeur cachait la note (capture
                                00-ouverture du lot 22, « … »). */}
                            <select className="rig-saisie-champ__saisie" style={{ width: 'auto', maxWidth: '100%' }}
                                    aria-label={`Huissier utilisé si vide ci-dessus — ${g.liquidateur}`} value={c.huissier}
                                    onChange={(e) => changerChamp(g.liquidateur, 'huissier', e.target.value)}>
                              <option value="">(aucun)</option>
                              {c.huissier !== '' && !huissiers.some((h) => String(h.id) === c.huissier) && <option value={c.huissier}>n° {c.huissier} (n’est plus au répertoire)</option>}
                              {huissiers.map((h) => <option key={h.id} value={String(h.id)}>{h.nom}</option>)}
                            </select>
                            {g.sansHuissier > 0 && (
                              <div>
                                <PointEtat teinte={c.huissier === '' ? 'orange' : 'vert'}>
                                  {g.sansHuissier}{g.sansHuissier > 1 ? ' affaires sans huissier' : ' affaire sans huissier'}
                                </PointEtat>
                              </div>
                            )}
                          </td>
                        </tr>
                      )
                    })}
                  </tbody>
                </table>
                </div>
              </Bloc>
            </Mosaique>
          </section>
        )}

        {etapeSelection && requetesOuvertes && (
          // L'« Enrôlement sur requête » de RIG v2 (2-3 Enrolement Requete\OPE_ENROLEMENT_REQUETE.cs) : une requête PAR PC, par lot. Chaque ligne
          // part seule (son refus n'empêche pas les autres) ; un champ refusé est rouge avec son message, une ligne écrite montre ce qu'elle a fait.
          <section aria-label="Enrôlement sur requête" style={{ margin: 'var(--rig-esp-3) var(--rig-esp-4)' }}>
            <Mosaique>
              <Bloc titre={`Enrôlement sur requête : une requête par procédure (${lignesRequetes.length})`} teinte="violet" large>
                <div className="rig-table-cadre">
                  <table className="rig-table rig-eg-table rig-eg-parlot__grille">
                    <thead>
                      <tr>
                        <th>Procédure</th>
                        {ColonnesRequete.filter((c) => facturerRequetes || c.champ !== 'articles').map((c) => <th key={c.champ}>{c.libelle}</th>)}
                        <th>Résultat</th>
                      </tr>
                    </thead>
                    <tbody>
                      {lignesRequetes.map(({ id, numPc, lue, resultat: r, ecrite, disparue, sansReponse }) => {
                        const champs = ecrite && r ? r.champs : requeteDe(id)
                        const colonnes = ColonnesRequete.filter((c) => facturerRequetes || c.champ !== 'articles')
                        // Un refus sans champ de la grille (la PC bloquée, le client de la facture…) : sous la ligne.
                        const autres = r ? Object.entries(r.erreurs).filter(([cle]) => cle !== ClePcRequete && !colonnes.some((c) => c.cle === cle)).map(([, m]) => m) : []
                        const erreurLigne = r?.etat === 'refusee' && (Object.keys(r.erreurs).length === 0 || autres.length > 0)
                          ? (autres.length > 0 ? autres.join(' ') : r.message)
                          : disparue ? `${numPc} n’est plus à clôturer : enrôlée ou sortie de la sélection depuis. Sa requête ne part pas.`
                          : sansReponse ? `${numPc} est partie sans réponse : vérifiez dans « Enrôlement / requête » si elle est enrôlée.` : null
                        return (
                          <Fragment key={id}>
                            <tr className={r?.etat === 'refusee' ? 'rig-eg-ligne--erreur' : ecrite ? 'rig-eg-parlot__ecrite' : undefined} data-etat={r?.etat ?? 'a-faire'}>
                              <td title={lue?.affaire} className={r?.erreurs[ClePcRequete] ? 'rig-eg-parlot__cellule rig-eg-parlot__cellule--erreur' : undefined}
                                  aria-invalid={r?.erreurs[ClePcRequete] ? true : undefined}>
                                {numPc}<div className="rig-lm-identite__objet">{lue?.affaire}{lue?.auForfait ? ' · au forfait' : ''}</div>
                                {r?.erreurs[ClePcRequete] && <span className="rig-saisie-champ__erreur">{r.erreurs[ClePcRequete]}</span>}
                              </td>
                              {colonnes.map((c) => {
                                const message = r?.erreurs[c.cle]
                                const valeur = champs[c.champ]
                                const libelle = `${c.libelle} — ${numPc}`
                                return (
                                  <td key={c.champ} className={message ? 'rig-eg-parlot__cellule rig-eg-parlot__cellule--erreur' : 'rig-eg-parlot__cellule'}>
                                    {c.type === 'lignes'
                                      ? <textarea className="rig-saisie-champ__saisie" rows={2} aria-label={libelle} aria-invalid={message ? true : undefined}
                                                  placeholder={c.indication} value={valeur} readOnly={ecrite || !lue} onChange={(e) => changerRequete(id, c.champ, e.target.value)} />
                                      : <input className="rig-saisie-champ__saisie" type={c.type} aria-label={libelle} aria-invalid={message ? true : undefined}
                                               title={c.indication} placeholder={c.indication} value={valeur} readOnly={ecrite || !lue} onChange={(e) => changerRequete(id, c.champ, e.target.value)} />}
                                    {message && <span className="rig-saisie-champ__erreur">{message}</span>}
                                  </td>
                                )
                              })}
                              <td>{r ? <PointEtat teinte={ecrite ? 'vert' : r.etat === 'refusee' ? 'rouge' : 'gris'}>
                                         {ecrite ? 'enrôlée' : r.etat === 'refusee' ? 'à corriger' : 'démonstration'}</PointEtat>
                                     : <PointEtat teinte={disparue || sansReponse ? 'orange' : 'gris'}>{disparue ? 'ne part pas' : sansReponse ? 'à vérifier' : lue ? 'à enrôler' : 'pas encore relue'}</PointEtat>}</td>
                            </tr>
                            {erreurLigne && (
                              <tr className="rig-eg-ligne-erreur"><td colSpan={colonnes.length + 2}><span className="rig-eg-ligne__erreur">{erreurLigne}</span>
                                {sansReponse && !disparue && <>{' '}<button type="button" className="rig-bouton rig-bouton--plat"
                                  onClick={() => setRequetesParties((avant) => avant.filter((x) => x !== id))}>{numPc} n’est pas enrôlée : la renvoyer</button></>}
                                {(disparue || sansReponse) && <>{' '}<button type="button" className="rig-bouton rig-bouton--plat" onClick={() => retirerRequete(id)}>Retirer {numPc} de la grille</button></>}
                              </td></tr>
                            )}
                            {ecrite && <tr className="rig-eg-parlot__message"><td colSpan={colonnes.length + 2}>{r?.message}</td></tr>}
                          </Fragment>
                        )
                      })}
                    </tbody>
                  </table>
                </div>
                <div style={{ display: 'flex', gap: 'var(--rig-esp-2)', alignItems: 'center', margin: 'var(--rig-esp-2) 0' }}>
                  <input className="rig-saisie-champ__saisie" aria-label="N° de la procédure collective à ajouter" placeholder="n° de PC hors de la liste (2023RJ0102…)"
                         value={pcAjoutee} disabled={envoi} onChange={(e) => setPcAjoutee(e.target.value)}
                         onKeyDown={(e) => { if (e.key === 'Enter') { e.preventDefault(); ajouterPcRequete() } }} />
                  <button className="rig-bouton" disabled={envoi || pcAjoutee.trim().length === 0} onClick={ajouterPcRequete}
                          title="RIG v2 prend la PC de la requête par sa recherche, toute PC du greffe : une PC hors de la sélection des clôtures s'ajoute ici par son numéro.">
                    Ajouter la PC
                  </button>
                </div>
                <label className="rig-eg-case">
                  <input type="checkbox" checked={facturerRequetes} onChange={(e) => setFacturerRequetes(e.target.checked)} />
                  <span>Facturation : la facture de chaque enrôlement, au compte de la PC hors forfait (articles saisis, sinon ceux des évènements)</span>
                </label>
                <div>
                  <button className="rig-bouton rig-bouton--fort" disabled={envoi || requetesAEnvoyer.length === 0}
                          onClick={() => void enrolerRequetes(requetesAEnvoyer)}>
                    Enrôler les requêtes ({requetesAEnvoyer.length})
                  </button>
                </div>
              </Bloc>
            </Mosaique>
          </section>
        )}
      </ListeModerne>
    </div>
  )
}
