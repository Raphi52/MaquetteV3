// LE SOCLE DES FORMES D'ECRAN GENERE (plan « RIG v3 100 % fonctionnel », lot 1, 25/11/2026).
//
// Chaque procedure decrite dans Pont/EcransGeneres/ porte sa FORME (FormeEcran) ; web/src/ecrans/EcranGenere.tsx
// l'aiguille vers le composant de cette forme (Forme<Nom>.tsx, a cote de ce fichier). Ce qu'elles partagent est ici :
// la lecture des lignes au pont, la provenance (base du greffe ou exemple), le champ type, et le refus honnete des
// gestes. Les listes reprennent le socle des listes modernes (composants/ListeModerne.tsx, wwwroot/rig-listes.css).
//
// LES GESTES (regle du plan) : un geste passe par useGeste, qui l'envoie au pont (EcranGenere.Geste) quand la ligne vient
// de la base (elle porte son id) ; l'ecrivain de la procedure l'ecrit dans la base du greffe (Serveur/Socle/EcransGeneres/
// EcrivainEcran.cs), puis l'ecran RELIT ses lignes et dit ce qui est fait. Un controle de RIG v2 qui refuse : son message,
// rien n'a change. Sans ecrivain, sans serveur, ou sur une ligne d'exemple : « Demonstration : rien n'est enregistre ».
// Jamais un faux succes : une ligne ne change pas d'etat, une saisie reste a l'ecran, marquee non enregistree.
// LA FICHE d'une ligne de la base se lit au pont (useFiche, EcranGenere.Fiche) : ses champs portent leur valeur, et ceux
// que l'ecrivain sait enregistrer seuls se saisissent (Sections, prop fiche). LA RECHERCHE va dans la base quand le
// lecteur sait chercher (useLignes().chercher, EcranGenere.Chercher) ; sinon l'ecran filtre ce qu'il a.
// LES CHAMPS EN ROUGE (lot 1 du plan-0b5d53ce, 03/12/2026) : ce que l'agent doit corriger se montre SUR le champ, en rouge avec son
// message dessous (Sections, ChampSaisie : prop erreur), sur la section ou sur la ligne (TableLignes) -- jamais une seule phrase en bas
// d'ecran. Deux sources : AVANT l'envoi, les controles que RIG v2 fait dans le champ meme (controleChamp : obligatoire vide, date,
// montant, SIREN et sa cle, numero de gestion) ; APRES, ceux de l'ecrivain (ResultatGesteVue.erreurs, champ par champ ou ligne par
// ligne). useErreurs amene l'agent au premier. « Vérifier » (DemandeGeste.verifier, EcranGenere.Verifier) joue les controles de
// l'ecrivain sans rien ecrire. Couleurs : --rig-erreur du theme (wwwroot/rig-ecrans-generes.css).
// fix-ok: pas un correctif -- lu avant l'ajout : un refus n'etait qu'un texte (Annonce, { refus }) et aucun champ ne savait etre en
// erreur ; la Saisie disait « « X » est obligatoire » en bas d'ecran (FormeSaisie.tsx, manquantes). Ajout du socle des champs rouges.
// OUVRIR UN AUTRE ECRAN (lot 19 du plan-0b5d53ce, 04/12/2026) : comme RIG v2 ouvre un autre processus depuis une ligne (« Envoyer au VGED »
// ouvre la GED du depot, OPE_RESULTATS.cs:62-80), un geste FAIT peut rendre l'ecran a ouvrir (ResultatGesteVue.ouvrir) : useGeste demande
// alors son onglet a la page (OuvrirEcran, fourni par EcranGenere), sur la fiche rendue ; l'ecran ouvert recoit cette fiche (OuvertureEcran)
// et l'ouvre aussitot, lue par sa route sans recherche (useFicheOuverte : FormeConsultation, FormeFiche). fix-ok: cause mesuree le 04/12/2026
// par le serveur du lot 19 sur la copie de dev -- la 1re version CHERCHAIT le depot (500 apres 120 s, delai SQL) ; la fiche « D-100 » : 0,09 s.

import { Fragment, createContext, useCallback, useContext, useEffect, useId, useLayoutEffect, useMemo, useRef, useState, type KeyboardEvent as ToucheReact, type ReactNode, type RefObject } from 'react'
import { appeler } from '../../pont'
import { useBrouillon, useDepotImmediat, useFinDeSaisie, useRepere, type OptionsBrouillon } from '../../brouillons'
import { EcranVisible } from '../../plan/visibilite'
import { BoutonRelire } from '../../provenance'
import {
  AuPied, BarreSelection, CelluleCase, CelluleChevron, CelluleIdentite, EnCours, EnteteCase, MenuLigne, PointEtat, actionsExportCopie, normaliser, rouvrirCriteres,
  telechargerTexte, useSelectionListe, type ActionLigne, type Teinte,
} from '../../composants/ListeModerne'
import type { ChampEcranVue, DescripteurEcranVue, EtatEcranVue, FicheAOuvrirVue, LigneEcranVue, MarcheEcranVue } from '../../plan/types'
import { ChampCommune, codePostalDuChamp } from '../../composants/SaisieAdresse'
import { aChoisir, type ChoixCroises } from './entreTemps'
import { ListeEditable, direLignes, ecrireLignes, lireLignes } from './ListeEditable'
import { ChampCode } from './ChampCode'
import { ChampCodes } from './ChampCodes'
import { ChoixClient } from '../endettement/Personnes'
import { ChoixDuDossier, direCode, listeSansObjet } from './choixDuDossier'
import { blocsLarges, famillesDe, tailleDeSection } from '../../composants/blocs'
import { Bloc, Mosaique } from '../../composants/Mosaique'
import { Intitule } from '../../composants/Vignette'

/** Les lignes que le pont rend (Pont/EcranGenere.cs, VueLignesEcran). */
export interface VueLignesEcran {
  /** base : tout vient de la base ; mixte : certains groupes restent en exemple ; exemple ; erreur (exemples + motif). */
  mode: 'base' | 'mixte' | 'exemple' | 'erreur'
  message: string | null
  greffe: string | null
  lignes: LigneEcranVue[]
  /** Les groupes dont les lignes sont des exemples du descripteur. */
  exemples: string[]
  /** Les groupes branches sur la base mais sans aucune ligne : ils restent affiches, avec « Aucune ligne ». */
  vides?: string[]
  /** Les groupes dont les lignes ont ete CHERCHEES dans la base pour la recherche en cours : l'ecran ne les refiltre pas. */
  cherchees?: string[]
  /** Vrai : au moins une procedure de l'ecran cherche dans la base (la recherche y part, EcranGenere.Chercher). */
  recherche?: boolean
  /** Les criteres du descripteur que la base applique (Pont VueLignesEcran.CriteresCherches) : une File ne montre que ceux-la. */
  criteresCherches?: string[]
  /** Les groupes dont les lignes s'arretent au plafond du serveur (message dit combien) : FormeEtat n'imprime pas une liste coupee. */
  plafonnees?: string[]
}

/** Une recherche : le texte du champ et les criteres remplis. */
export interface RechercheVue { texte: string; criteres: Saisies }

/** Une recherche qui ne filtre rien. */
const rechercheVide = (r: RechercheVue | null) => r === null || (r.texte.trim() === '' && Object.values(r.criteres).every((v) => v.trim() === ''))

/** Deux recherches identiques (les lignes cherchees pour l'une valent pour l'autre). */
export const memeRecherche = (a: RechercheVue | null, b: RechercheVue | null) =>
  (rechercheVide(a) && rechercheVide(b)) || JSON.stringify(a) === JSON.stringify(b)

/** Un champ d'une fiche lue (Contrats/EcransGeneres/FicheEcran.cs) : sa valeur, s'il se saisit, sa sous-liste. */
export interface ChampFicheVue {
  libelle: string; valeur: string; modifiable: boolean; colonnes: string[]; lignes: string[][]
  /** Un tableau dont une ligne se COCHE (Contrats/EcransGeneres/FicheEcran.cs, ChampFiche.Choix) : le libelle du champ de la meme section que
   * la ligne cochee remplit de sa premiere cellule (son n°) ; ce champ ne se tape pas. Absent : un tableau en lecture. */
  choix?: string | null
  /** La liste de codes de ce champ pour CET objet (ChampFiche.ListeDeCodes) : les actes qui radient un credit-bail. Absente : celle du descripteur. */
  listeDeCodes?: string | null
  /** Le texte propose selon la valeur d'un autre champ de la section (ChampFiche.ProposeSelon, Propositions). */
  proposeSelon?: string | null
  propositions?: Readonly<Record<string, string>>
}
export interface SectionFicheVue { titre: string; champs: ChampFicheVue[] }
/** Une fiche lue dans la base : ses sections aux titres du descripteur ; en lecture seule avec le motif de RIG v2. */
export interface FicheVue {
  procedure: string; id: string; nom: string; sections: SectionFicheVue[]; lectureSeule: boolean; motif: string | null
  /** Les sections dont le metier de l'objet se sert (Contrats/EcransGeneres/FicheEcran.cs, SectionsUtiles) : montrees d'abord, les autres
   *  repliees sous « Autres étapes » (FicheSommaire.tsx). Absent ou null : toutes. */
  sectionsUtiles?: string[] | null
  /** Les gestes que l'etat de l'objet interdit, et pourquoi (Contrats FicheEcran.GestesInactifs) : leurs boutons sont gris. */
  gestesInactifs?: Readonly<Record<string, string>>
  /** Le numero de la page ou s'ouvrent les pieces et les editions de l'objet ; null : il n'en a pas. */
  numeroDeLaPage?: string | null
  /** Ce qui distingue l'objet, sous son nom, meme ouvert par un autre ecran ; et ce que l'enregistrement fera, annonce avant de valider. */
  precisions?: string | null
  effet?: string | null
}
/** Ce que le pont rend pour une fiche (Pont/EcranGenere.cs, VueFicheEcran). */
export interface VueFicheEcran { mode: 'base' | 'exemple' | 'erreur'; message: string | null; fiche: FicheVue | null }

/** Les types de geste (Contrats/EcransGeneres/GesteEcran.cs, TypeGeste). */
export type TypeGesteVue = 'Enregistrer' | 'Creer' | 'Ajouter' | 'Modifier' | 'Supprimer' | 'Agir' | 'Confirmer' | 'Decider'
/** Ce que le geste a donne (ResultatGeste). */
export interface ResultatGesteVue {
  fait: boolean; message: string; sansEcrivain: boolean; ids: string[]
  /** Le fichier que le geste rend pour le poste (Contrats ResultatGeste.Fichier : un export que RIG v2 ecrit dans un dossier choisi) ;
   *  enBase64 : contenu porte ses OCTETS en base64 (le classeur .xlsx de l'Export Excel), sinon son texte. */
  fichier?: { nom: string; contenu: string; enBase64?: boolean } | null
  /** Un refus : ce que l'agent doit corriger, champ par champ ou ligne par ligne (Contrats ResultatGeste.Erreurs) ; l'ecran les met en rouge. */
  erreurs?: ChampEnErreurVue[]
  /** Un « Vérifier » dont tous les controles passent : rien n'est ecrit (Contrats ResultatGeste.ControlesPasses). */
  controlesPasses?: boolean
  /** Fait : une suite n'a pas abouti. NON fait : la reponse du serveur est perdue, le geste a pu etre ecrit (EcranGenere.ResultatInconnu) --
   *  ni succes ni refus, l'ecran relit sa liste et dit de la verifier (Contrats ResultatGeste.Avertissement). */
  avertissement?: boolean
  /** Ce que RIG v2 pre-remplit pour les champs restes vides, par cle « Section › Libelle » (Contrats ResultatGeste.Propositions). */
  propositions?: Record<string, string>
  /** Ce que le refus REMPLACE dans un champ saisi, par cle « Section › Libelle » (Contrats ResultatGeste.Remplacements, « Compléter ») :
   * la valeur est posee meme si le champ n'est pas vide. */
  remplacements?: Record<string, string>
  /** Les editions qu'un geste fait a mises dans la file (Contrats ResultatGeste.Editions) : le tableau des editions de RIG v2. */
  editions?: EditionGesteVue[]
  /** L'ecran qu'un geste fait ouvre dans son onglet, sur une fiche (Contrats ResultatGeste.Ouvrir, lot 19 du plan-0b5d53ce). */
  ouvrir?: OuvrirEcranVue | null
  /** La saisie qu'un geste fait enchaine (Contrats ResultatGeste.Suivante) : la regularisation suivante d'une validation rapide. */
  suivante?: { nom: string; saisies: Record<string, string> } | null
}

/** Un ecran a ouvrir sur une fiche (Contrats OuvertureEcran) : son code, et la fiche (groupe et identifiant d'une ligne de son lecteur, nom). */
export interface OuvrirEcranVue extends FicheAOuvrirVue { code: string }

/** Ouvre l'onglet d'un ecran genere sur une fiche (le geste « ouvrirEcran » de la page, Pont/PlanTravailVue.cs) : fourni par EcranGenere ;
 *  null hors de la page (un banc qui monte l'ecran seul) -- le geste dit alors ce qu'il aurait ouvert, rien ne s'ouvre. */
export const OuvrirEcran = createContext<((o: OuvrirEcranVue) => void) | null>(null)

/** Ouvre la page d'un dossier par son numero (le geste « ouvrirNumero » de la page, OuvrirParNumero de Pont/PlanTravail.cs) : fourni par
 *  EcranGenere ; null hors de la page (un banc qui monte l'ecran seul) -- aucune ligne ne s'ouvre alors sur son dossier. */
export const OuvrirDossier = createContext<((numero: string) => void) | null>(null)

/**
 * Le dossier RCS qu'une ligne designe dans son nom (LigneLue.Nom : « la denomination et le SIREN ou le numero de gestion ») : son numero
 * de gestion, colle comme la base l'ecrit (« 2000 B 00131 » -> « 2000B00131 »), sinon son SIREN tel qu'il est affiche ; null : aucun.
 */
export function dossierDeLigne(nom: string): { gestion: string } | { siren: string } | null {
  const gestion = /\b(\d{4}) ?([A-Z]) ?(\d{5})\b/.exec(nom)
  if (gestion) return { gestion: `${gestion[1]}${gestion[2]}${gestion[3]}` }
  const siren = /\bSIREN (\d{3}) ?(\d{3}) ?(\d{3})\b/.exec(nom)
  return siren ? { siren: `${siren[1]} ${siren[2]} ${siren[3]}` } : null
}

/** Le dossier qu'un SIREN designe dans la base du greffe (EcranGenere.Dossier, record DossierDeLigne de Pont/EcranGenere.cs). */
interface DossierDeLigneVue { numero: string | null; message: string | null }

/**
 * OUVRIR LE DOSSIER D'UNE LIGNE (conv-3050, 21/12/2026 : « une liste et on consulte et c tout ? ») : une ligne de la base qui nomme son
 * dossier ouvre sa page, par son numero de gestion, ou par son SIREN que la base traduit (la recherche de Ctrl K). Rien a ouvrir : le motif
 * dans le bandeau de l'ecran. Null hors de la page ; une ligne d'exemple, ou qui ne nomme aucun dossier, ne s'ouvre pas (peut : faux).
 */
export function useOuvrirDossier(vue: VueLignesEcran | null, annoncer: (texte: CompteRendu) => void): {
  peut: (l: LigneTenue) => boolean; ouvrir: (l: LigneTenue) => void
  /** Vrai tant que le dossier de cette ligne se cherche par son SIREN : sa roue tourne (TableLignes, `occupee`). */
  cherche: (l: LigneTenue) => boolean
} | null {
  const ouvrirNumero = useContext(OuvrirDossier)
  // LA ROUE (conv-3052, 21/12/2026 : « ya pas de spinner alors qu'elle tourne ») : la ligne dont le SIREN se cherche au serveur (cleLigne),
  // plusieurs secondes sans rien a l'ecran avant. Un second clic sur elle ne relance rien ; un clic sur une autre ligne prend la main, la
  // reponse de la premiere est alors ignoree ; l'ecran ferme entre-temps, rien ne s'ouvre.
  const [cherchee, poserCherchee] = useState<string | null>(null)
  const enCours = useRef<string | null>(null)
  const vivant = useRef(true)
  useEffect(() => { vivant.current = true; return () => { vivant.current = false } }, [])
  if (ouvrirNumero === null) return null
  const deLaBaseDuGreffe = (l: LigneTenue) => vue !== null && (vue.mode === 'base' || vue.mode === 'mixte') && !vue.exemples.includes(l.groupe)
  const cle = (l: LigneTenue) => (deLaBaseDuGreffe(l) ? dossierDeLigne(l.nom) : null)
  const attendre = (k: string | null) => { enCours.current = k; poserCherchee(k) }
  return {
    peut: (l) => cle(l) !== null,
    cherche: (l) => cherchee === cleLigne(l),
    ouvrir: (l) => {
      const c = cle(l)
      if (c === null) return
      if ('gestion' in c) { attendre(null); ouvrirNumero(c.gestion); return }
      const k = cleLigne(l)
      if (enCours.current === k) return
      attendre(k)
      const finir = (agir: () => void) => {
        if (!vivant.current || enCours.current !== k) return
        attendre(null)
        agir()
      }
      void appeler<DossierDeLigneVue>('EcranGenere.Dossier', c.siren).then(
        (r) => finir(() => { if (r.numero) ouvrirNumero(r.numero); else annoncer({ refus: r.message ?? `Aucun dossier RCS au SIREN ${c.siren}.` }) }),
        () => finir(() => annoncer({ refus: `Le dossier au SIREN ${c.siren} n’a pas pu être cherché dans la base du greffe.` })))
    },
  }
}

/** La fiche sur laquelle un geste a ouvert CET ecran (Pont EcranProcVue.Ouverture) ; null : ouvert d'ailleurs. */
export const OuvertureEcran = createContext<FicheAOuvrirVue | null>(null)

/** Le groupe sur lequel une entree du menu a ouvert CET ecran (Pont EcranProcVue.Groupe, EntreeMenu.Groupe : « Ordonnances du juge-commissaire »
 *  ouvre « Modifier une instance » sur « Juge-commissaire ») : la puce de ce groupe est posee d'office dans la barre de la liste (facettes.ts),
 *  que l'agent peut retirer. Null : toute la liste. */
export const GroupeOuvert = createContext<string | null>(null)

/**
 * LE DOSSIER D'OU CET ECRAN A ETE OUVERT (conv-3132, 23/12/2026) : depuis la page d'un dossier, l'ecran s'ouvre SUR lui (EcranProcVue.Dossier,
 * Pont/EcranSurDossier.cs). Sa recherche part du numero du dossier ; une saisie en remplit son champ (`champ`) ; une Fiche ou une Consultation
 * qui n'a qu'une ligne pour lui l'ouvre d'elle-meme, UNE fois (`arrive`). Tout s'efface comme une recherche ordinaire. Null : ouvert d'ailleurs.
 */
export interface DossierDeLEcranVue { numero: string; siren: string; champ: string | null; arrive: boolean }
export const DossierDeLEcran = createContext<DossierDeLEcranVue | null>(null)

/** Le texte de depart d'une recherche : le numero du dossier d'ou l'ecran a ete ouvert, sinon rien. */
export const useTexteDeDepart = (): string => useContext(DossierDeLEcran)?.numero ?? ''

/** Les saisies de depart : le numero du dossier dans le champ qui le designe, sinon rien. */
export function useSaisiesDeDepart(): Saisies {
  const dossier = useContext(DossierDeLEcran)
  return useMemo(() => (dossier?.champ ? { [dossier.champ]: dossier.numero } : {}), [dossier])
}

const colle = (t: string) => t.replace(/[\s.\u00a0\u202f]/g, '').toUpperCase()

/** La ligne nomme-t-elle ce dossier ? Par son numero, ecrit colle ou espace (« 2022 B 00004 »), sinon par son SIREN ; ce qu'elle apporte a une
 *  saisie (LigneLue.Saisies) compte aussi. */
function nommeLeDossier(l: LigneEcranVue, dossier: DossierDeLEcranVue): boolean {
  const dit = colle([texteLigne(l), ...Object.values(l.saisies ?? {})].join(' '))
  const siren = colle(dossier.siren)
  return dit.includes(colle(dossier.numero)) || (/^\d{9}$/.test(siren) && dit.includes(siren))
}

/** Ce que dit une liste ouverte sur un dossier quand elle n'a rien pour lui : le dossier, et le chemin vers la liste entiere. Toute autre
 *  recherche sans resultat le dit : le serveur n'a rendu aucune ligne, la base n'est pas vide pour autant. Undefined : pas de recherche, ou elle n'a
 *  pas fini ; la liste garde son message. */
export function useRienPourLeDossier(texte: string, poserTexte: (t: string) => void, etablie: boolean): ReactNode {
  const dossier = useContext(DossierDeLEcran)
  if (!etablie || texte.trim() === '') return undefined
  if (texte.trim() !== dossier?.numero) return 'Rien ne correspond à la recherche.'
  return <>Rien ici pour le dossier <b>{dossier.numero}</b>.{' '}
    <button type="button" className="rig-lm-outil" onClick={() => poserTexte('')}>Voir toute la liste</button></>
}

/**
 * La fiche qu'un geste a fait ouvrir dans CET ecran (OuvertureEcran), en ligne a ouvrir aussitot -- lue par sa route des fiches (useFiche),
 * sans recherche, comme RIG v2 ouvre l'objet de la ligne -- jusqu'a ce que l'agent la ferme (« ← Résultats ») ; la page remonte l'ecran a
 * chaque ouverture, donc fermee elle ne revient pas. Undefined : aucune.
 */
export function useFicheOuverte(): [LigneTenue | undefined, () => void] {
  const ouverture = useContext(OuvertureEcran)
  const [ligne, poserLigne] = useState<LigneTenue | undefined>(() => ouverture === null ? undefined
    : { i: -1, nom: ouverture.nom, precisions: '', groupe: ouverture.groupe, etat: '', faites: [], id: ouverture.id })
  return [ligne, () => poserLigne(undefined)]
}

/** Une edition mise dans la file par un geste (Contrats/EcransGeneres/GesteEcran.cs, EditionGeste). */
export interface EditionGesteVue {
  document: string; destinataire: string; file: string; etat: string
  /** La demande d'edition et si son document est produit (lot 5 du plan-0b5d53ce) : il s'ouvre (EcranGenere.OuvrirEdition). */
  idEdition?: number; produite?: boolean
}
/** Le document d'une visionneuse (Pont/EcranGenereEditions.cs, DocumentFiche) : son type et ses pages en base64 ; sans page, le motif. */
export interface DocumentFicheVue { type: string; pages: string[]; motif: string | null }
/** Le document produit d'une edition (Pont/EcranGenereEditions.cs) : « pdf » a l'ecran, « word » ouvert par Windows, « erreur ». */
export interface VueDocumentEditionVue { mode: 'pdf' | 'word' | 'erreur'; message: string | null; document: DocumentFicheVue | null }

/** Un champ en erreur (Contrats/EcransGeneres/GesteEcran.cs, ChampEnErreur) : la cle du champ (« Section › Libelle », ou le libelle d'un
 *  parametre), le message de RIG v2 ; id : la ligne cochee visee (File), champ vide. */
export interface ChampEnErreurVue { champ: string; message: string; id?: string | null }

/** Les trois etats qui portent les gestes : le descripteur les nomme ainsi (EcransGeneresCheck le verifie). */
export const AFAIRE = 'AFaire'
export const ENCOURS = 'EnCours'
export const VALIDEE = 'Validee'

/** Le refus d'un geste tant qu'aucun ecrivain n'existe : la phrase exacte que tout bouton dit. */
export const DEMONSTRATION = 'Démonstration : rien n’est enregistré'

/** Une ligne de l'ecran, avec son rang dans la liste (cle stable des gestes). */
export interface LigneTenue extends LigneEcranVue { i: number }

/** Une ligne est figee hors « a faire » et « en cours » : aucun geste, une fiche en lecture seule. */
export const figee = (etat: string) => etat !== AFAIRE && etat !== ENCOURS

/** Le geste <geste> de la procedure <d> vaut-il pour une ligne a l'etat <etat> ? Les etats qu'il declare (etatsGestes : RIG v2
 * l'offre sur une ligne envoyee, en erreur...), sinon les lignes a faire et en cours (lot 16, decision du chef). Et, la ligne du groupe
 * <groupe>, les groupes qu'il declare (groupesGestes : « Facturer les ordonnances » ne vise que les ordonnances a facturer, lot 6 du
 * plan-2e5c5f29) ; sans groupe declare, tout groupe. */
export const gesteVaut = (d: DescripteurEcranVue, geste: string, etat: string, groupe?: string): boolean =>
  (d.etatsGestes?.[geste]?.includes(etat) ?? !figee(etat))
  && (groupe === undefined || (d.groupesGestes?.[geste]?.includes(groupe) ?? true))

/** L'ecran declare-t-il les groupes que vise chacun de ses gestes (groupesGestes non vide) ? */
export const gestesParGroupe = (d: DescripteurEcranVue): boolean => Object.keys(d.groupesGestes ?? {}).length > 0

/**
 * Les lignes de l'ecran : celles de la base, ou les exemples. Un appel qui echoue (pont absent, erreur du C#) laisse les
 * exemples, marques comme tels : l'ecran n'est jamais vide sans le dire. Lues UNE fois par procedure ([d.code]) : chaque
 * redessin de la racine renvoie un descripteur neuf (meme contenu), qui ne doit ni relire la base ni refermer la ligne
 * ouverte. null tant que le pont n'a pas repondu : rien n'est affiche avant, jamais un nom fictif sous un ecran branche.
 */
export function useLignes(d: DescripteurEcranVue): {
  vue: VueLignesEcran | null; lignes: LigneTenue[]
  /** Relit les lignes (apres un geste ecrit), pour la recherche en cours. */
  relire: () => void
  /** Cherche dans la base (si un lecteur de l'ecran sait chercher) ; une recherche vide revient a la liste de travail. */
  chercher: (r: RechercheVue) => void
  /** La recherche dont viennent les lignes cherchees (vue.cherchees) ; null : aucune. */
  cherchee: RechercheVue | null
} {
  const [vue, poserVue] = useState<VueLignesEcran | null>(null)
  const [cherchee, poserCherchee] = useState<RechercheVue | null>(null)
  const vivant = useRef(true)
  const enCours = useRef<RechercheVue | null>(null)
  useEffect(() => {
    vivant.current = true
    const recevoir = (v: VueLignesEcran) => { if (vivant.current) poserVue(v) }
    appeler<VueLignesEcran>('EcranGenere.Lignes', d.code).then(recevoir, () => recevoir({
      mode: 'erreur', message: 'Les lignes de la base n’ont pas pu être lues.', greffe: null, lignes: d.lignes, exemples: d.groupes,
    }))
    return () => { vivant.current = false }
  }, [d.code])
  // Une relecture qui echoue garde les lignes deja a l'ecran (jamais remplacees par des exemples en cours de travail).
  const lire = useCallback((r: RechercheVue | null) => {
    const appel = rechercheVide(r)
      ? appeler<VueLignesEcran>('EcranGenere.Lignes', d.code)
      : appeler<VueLignesEcran>('EcranGenere.Chercher', d.code, r!.texte, r!.criteres)
    appel.then((v) => { if (vivant.current && enCours.current === r) { poserVue(v); poserCherchee(rechercheVide(r) ? null : r) } }, () => {})
  }, [d.code])
  const relire = useCallback(() => lire(enCours.current), [lire])
  const chercher = useCallback((r: RechercheVue) => {
    if (memeRecherche(enCours.current, r)) return
    enCours.current = r
    lire(r)
  }, [lire])
  return { vue, lignes: (vue?.lignes ?? []).map((l, i) => ({ ...l, i })), relire, chercher, cherchee }
}

/** Ce que useLignes rend : les lignes, relire, chercher. */
export type LignesTenues = ReturnType<typeof useLignes>

/** Le delai entre la derniere frappe et la recherche dans la base. */
export const DELAI_RECHERCHE = 350

/**
 * LA RECHERCHE d'une forme (Consultation, Fiche, Referentiel, Audience, Operation), la meme pour toutes : quand un lecteur
 * de l'ecran sait chercher (vue.recherche), le texte et les criteres partent au serveur un instant apres la frappe
 * (useLignes().chercher, EcranGenere.Chercher) ; les lignes cherchees pour CETTE recherche (vue.cherchees) ne sont pas
 * refiltrees a l'ecran -- la base a choisi. Les autres groupes, et tout l'ecran sans lecteur qui cherche, se filtrent ICI :
 * le texte, et chaque critere rempli qui doit se lire dans la ligne (sauf criteresALEcran = faux : les parametres d'une
 * audience, une date ou une chambre, choisissent le role dans la base mais ne se lisent pas dans le texte d'une ligne).
 * fix-ok: mesure par le controle final du lot 2 (26/11/2026) -- la recherche en base vivait dans Resultats.tsx seul ;
 * FormeReferentiel.tsx:114, FormeAudience.tsx:51 et FormeOperation filtraient seulement les lignes deja lues, sans
 * jamais appeler chercher : elle est donc ici, commune aux cinq formes.
 */
export function useRecherche(lues: LignesTenues, texte: string, criteres: Saisies, criteresALEcran = true): {
  /** Les lignes a montrer. */
  visibles: LigneTenue[]
  /** Vrai : la recherche part aussi dans la base. */
  enBase: boolean
  /** Une recherche ou un critere filtre la liste. */
  filtre: boolean
  /** Les lignes sont celles de CETTE recherche : une ligne absente l'est vraiment. Faux avant la premiere lecture, tant que la base n'a pas
   *  repondu, et quand elle n'a pas pu etre lue. */
  etablie: boolean
} {
  const { vue, lignes, chercher, cherchee } = lues
  const enBase = vue?.recherche === true
  useEffect(() => {
    if (!enBase) return
    const minuterie = setTimeout(() => chercher({ texte, criteres }), DELAI_RECHERCHE)
    return () => clearTimeout(minuterie)
  }, [enBase, texte, criteres, chercher])
  const cherche = normaliser(texte.trim())
  const dossier = useContext(DossierDeLEcran)
  const surLeDossier = dossier !== null && texte.trim() === dossier.numero ? dossier : null
  const dejaCherchees = memeRecherche(cherchee, { texte, criteres }) ? vue?.cherchees ?? [] : []
  const visibles = lignes.filter((l) => dejaCherchees.includes(l.groupe)
    || ((!criteresALEcran || passeCriteres(l, criteres)) && (cherche === '' || normaliser(texteLigne(l)).includes(cherche)
      || (surLeDossier !== null && nommeLeDossier(l, surLeDossier)))))
  return {
    visibles, enBase, filtre: cherche !== '' || Object.values(criteres).some((v) => v.trim() !== ''),
    etablie: vue !== null && vue.mode !== 'erreur' && (!enBase || memeRecherche(cherchee, { texte, criteres })),
  }
}

/** Ce que dit un ecran dont la recherche part aussi dans la base : au pied de la liste, apres la provenance des lignes. */
export function NoteRecherche({ enBase }: { enBase: boolean }) {
  return enBase ? <AuPied><p className="rig-eg-note" role="note">La recherche et les filtres cherchent aussi dans la base du greffe.</p></AuPied> : null
}

/** La ligne vient-elle de la base (son groupe est branche, et elle porte l'identifiant de son objet) ? */
export const deLaBase = (vue: VueLignesEcran | null, l: { groupe: string; id?: string | null | undefined }) =>
  vue !== null && (vue.mode === 'base' || vue.mode === 'mixte') && !vue.exemples.includes(l.groupe) && !!l.id

/**
 * La fiche de la ligne ouverte, lue dans la base (EcranGenere.Fiche) ; null tant qu'elle n'est pas lue, ou pour une ligne
 * d'exemple (l'ecran garde alors ses champs vides). Relue par relire() apres un enregistrement.
 */
export function useFiche(d: DescripteurEcranVue, l: LigneTenue | undefined, vue: VueLignesEcran | null): {
  fiche: VueFicheEcran | null; relire: () => void
} {
  const [fiche, poserFiche] = useState<VueFicheEcran | null>(null)
  const [tour, poserTour] = useState(0)
  const cle = l && deLaBase(vue, l) ? `${l.groupe}\u0000${l.id}` : null
  useEffect(() => {
    poserFiche(null)
    if (cle === null || !l) return
    let vivant = true
    appeler<VueFicheEcran>('EcranGenere.Fiche', d.code, l.groupe, l.id).then(
      (v) => { if (vivant) poserFiche(v) },
      () => { if (vivant) poserFiche({ mode: 'erreur', message: 'La fiche n’a pas pu être lue dans la base du greffe.', fiche: null }) })
    return () => { vivant = false }
    // l : sa cle suffit (un redessin rend une ligne neuve de meme cle, qui ne relit pas la fiche).
  }, [d.code, cle, tour])
  return { fiche, relire: () => poserTour((t) => t + 1) }
}

/**
 * LA FICHE LUE d'une ligne, en lecture, par sections de SA procedure : le detail deplie d'une affaire au role (Audience),
 * d'un objet a choisir (Operation). Une ligne d'exemple montre ses sections sans valeurs, comme avant le lot 2.
 */
export function FicheLue({ d, l, vue, sections }: {
  d: DescripteurEcranVue; l: LigneTenue; vue: VueLignesEcran | null
  /** Les sections montrees ; par defaut, celles de la procedure de la ligne. */
  sections?: MarcheEcranVue[] | undefined
}) {
  const { fiche } = useFiche(d, l, vue)
  const montrees = d.ficheAuxConsequences && fiche?.fiche ? sectionsDeLaFiche(sections ?? d.sections, fiche.fiche) : sections ?? d.sections
  return (
    <>
      {fiche && fiche.mode !== 'base' && fiche.message && <p className="rig-eg-note" role="note">{fiche.message}</p>}
      {fiche?.fiche?.lectureSeule && fiche.fiche.motif && <p className="rig-eg-note" role="note">Verrouillé : {fiche.fiche.motif}.</p>}
      <SectionsEnBlocs sections={montrees} saisies={{}} changer={() => {}} lecture fiche={fiche?.fiche ?? null} />
    </>
  )
}

/** Un geste demande par une forme : son type, son nom (File, Audience), le groupe (la procedure) et les objets vises. */
export interface DemandeGeste {
  type: TypeGesteVue; nom?: string | undefined; groupe: string; ids: (string | null | undefined)[]; valeurs: Saisies
  /** « Vérifier » : l'ecrivain joue ses controles, rien n'est ecrit (EcranGenere.Verifier). */
  verifier?: boolean | undefined
  /** Un Etat dont la base, lue, ne rend aucune ligne pour ces parametres : il s'edite quand meme (FormeEtat, versLaBase). */
  sansLigne?: boolean | undefined
}

/**
 * Joue un geste : au pont si la ligne vient de la base, sinon la phrase de demonstration, AUSSITOT (sans attendre).
 * Ecrit : le message de l'ecrivain, le FICHIER qu'il rend enregistre sur le poste (un export de RIG v2, lot 16 du plan-f4fb097f :
 * « exportListeExcel_<type>.sql » des Listes Excel, OPE_LISTE.cs:125-136), puis apres() (relire les lignes, la fiche). Refuse : le
 * message de RIG v2 (ses champs en erreur : r.erreurs, que la forme met en rouge). « Vérifier » dont les controles passent : son message,
 * sans badge de refus. Sans ecrivain ou pont en panne : la demonstration. Rend le resultat, null s'il n'est pas alle au serveur.
 */
export function useGeste(d: DescripteurEcranVue, vue: VueLignesEcran | null, annoncer: (texte: CompteRendu) => void) {
  const ouvrirEcran = useContext(OuvrirEcran)
  return async (g: DemandeGeste, demonstration: string, apres?: () => void): Promise<ResultatGesteVue | null> => {
    if (!versLaBase(vue, g)) { annoncer(demonstration); return null }
    const r = await envoyerGeste(d, g)
    annoncer(r === null || r.sansEcrivain ? demonstration : r.fait || r.controlesPasses ? r.message
      : resultatInconnu(r) ? { aVerifier: r.message } : { refus: motifDuRefus(r) })
    // fix-ok: cause mesuree (vitest « un geste fait qui rend un fichier », rouge : aucun telechargement) -- le resultat d'un geste n'avait
    // pas de fichier et l'ecran n'en enregistrait aucun : l'export des Listes Excel restait une demande jamais executee (reception lot 2).
    if (r?.fait && r.fichier)
      telechargerTexte(r.fichier.nom, r.fichier.enBase64 ? Uint8Array.from(atob(r.fichier.contenu), (c) => c.charCodeAt(0)) : r.fichier.contenu,
        r.fichier.enBase64 ? 'application/octet-stream' : undefined)
    // Une reponse perdue (lot 17 du plan-5c192605) : la liste est relue AVANT tout nouvel envoi, comme apres un geste fait.
    if (r?.fait || (r !== null && resultatInconnu(r))) apres?.()
    // L'ecran que le geste ouvre (« Envoyer au VGED ») : son onglet, sur la fiche rendue.
    if (r?.fait && r.ouvrir) ouvrirEcran?.(r.ouvrir)
    return r
  }
}

/** Un geste dont la reponse est perdue (EcranGenere.ResultatInconnu) : ni fait ni refuse, il a pu etre ecrit. */
export const resultatInconnu = (r: ResultatGesteVue): boolean => !r.fait && !r.sansEcrivain && r.avertissement === true
/** Ecrit, ou peut-etre : la ligne ne se renvoie pas d'elle-meme. */
export const aPuEcrire = (r: ResultatGesteVue | null): boolean => r !== null && (r.fait || resultatInconnu(r))

/**
 * Ce que le bandeau dit d'un refus du serveur. Un refus qui ne porte QUE sur des champs (r.erreurs, chacun sans ligne) : ces champs sont en
 * rouge avec leur message dessous ; le bandeau les compte et les nomme, sans recopier leur message (la regle du plan-0b5d53ce : « des
 * champs en rouge, pas une phrase »). Mesure au lot 54 (capture a11 du 12/12/2026, Articles tarifaires) : le message du groupe de TVA
 * s'affichait sous son champ ET en entier dans le bandeau. Seul un motif qui RECOPIE les messages des champs est remplace : celui que le
 * serveur fabrique (IssueGeste.Refuser(ChampEnErreur...), EcrivainEcran.cs:144-146 : le message seul, ou les messages joints par « ; »).
 * Un motif qui dit autre chose (« Prix BODACC … proposés comme RIG v2 : vérifiez-les ») reste ; un refus sans champ, ou sur une ligne aussi.
 */
export function motifDuRefus(r: ResultatGesteVue): string {
  const champs = r.erreurs ?? []
  if (champs.length === 0 || champs.some((e) => e.id || !e.champ)) return r.message
  const recopie = champs.length === 1 ? champs[0]!.message : `${champs.map((e) => e.message.replace(/\.+$/, '')).join(' ; ')}.`
  if (r.message.trim() !== recopie.trim()) return r.message
  const noms = [...new Set(champs.map((e) => e.champ.split(' › ').pop() ?? e.champ))]
  return `${champs.length} ${champs.length > 1 ? 'erreurs' : 'erreur'} à corriger, en rouge : ${noms.join(', ')}. Rien n’est enregistré.`
}

/** Le geste peut-il aller a la base : des objets lus dans la base, ou une creation dans un groupe branche (aussi pour un lot : SaisieParLot). */
export function versLaBase(vue: VueLignesEcran | null, g: DemandeGeste): boolean {
  if (g.type === 'Creer' || g.type === 'Ajouter')
    return vue !== null && (vue.mode === 'base' || vue.mode === 'mixte') && !vue.exemples.includes(g.groupe)
  // Un Etat sans ligne (DemandeGeste.sansLigne) : la base, lue, n'en rend aucune ; l'ecrivain l'edite sur ses parametres, ou refuse.
  if (g.ids.length === 0) return g.sansLigne === true && vue !== null && (vue.mode === 'base' || vue.mode === 'mixte')
  return g.ids.every((id) => deLaBase(vue, { groupe: g.groupe, id }))
}

/** Le geste envoye au pont (EcranGenere.Geste, ou EcranGenere.Verifier) ; null si le pont n'a pas repondu (la demonstration vaut alors). */
export async function envoyerGeste(d: DescripteurEcranVue, g: DemandeGeste): Promise<ResultatGesteVue | null> {
  try {
    return await appeler<ResultatGesteVue>(g.verifier ? 'EcranGenere.Verifier' : 'EcranGenere.Geste', d.code, g.groupe, g.type, g.nom ?? null, g.ids, g.valeurs)
  } catch {
    return null
  }
}

/**
 * Un geste EN LOT sur des lignes cochees (File, Audience, Operation) : un envoi par groupe de lignes (des registres
 * distincts). Aucune ligne de la base : la demonstration, aussitot. Sinon chaque groupe dit ce qui a ete fait (ou sa
 * demonstration) ; apres() si l'un a ecrit. Rend les resultats du serveur par groupe (leurs lignes en erreur : erreursDeLignes).
 * `suivi` (useCocheesVisibles) decoche les lignes groupe par groupe, des que le leur est ecrit : un groupe refuse reste coche.
 */
export function useGesteEnLot(d: DescripteurEcranVue, vue: VueLignesEcran | null, annoncer: (texte: CompteRendu) => void) {
  const jouer = useGeste(d, vue, annoncer)
  return async (type: TypeGesteVue, nom: string, visees: LigneTenue[], valeurs: Saisies, demonstration: (n: number) => string,
                apres?: () => void, suivi?: SuiviEnvoi): Promise<ResultatsParGroupe> => {
    const groupes = [...new Set(visees.map((l) => l.groupe))]
    if (groupes.length <= 1) {
      const groupe = groupes[0] ?? d.titre
      const g: DemandeGeste = { type, nom, groupe, ids: visees.map((l) => l.id), valeurs }
      if (versLaBase(vue, g)) suivi?.partir(visees)
      const r = await jouer(g, demonstration(visees.length), apres)
      suivi?.revenir(visees, aPuEcrire(r))
      return r === null ? [] : [{ groupe, resultat: r }]
    }
    const demande = (g: string): DemandeGeste =>
      ({ type, nom, groupe: g, ids: visees.filter((l) => l.groupe === g).map((l) => l.id), valeurs })
    if (!groupes.some((g) => versLaBase(vue, demande(g)))) { annoncer(demonstration(visees.length)); return [] }
    const textes: string[] = []
    const resultats: { groupe: string; resultat: ResultatGesteVue }[] = []
    let unEcrit = false
    let inconnu = false
    for (const g of groupes) {
      const duGroupe = visees.filter((l) => l.groupe === g)
      const n = duGroupe.length
      const enBase = versLaBase(vue, demande(g))
      if (enBase) suivi?.partir(duGroupe)
      const r = enBase ? await envoyerGeste(d, demande(g)) : null
      suivi?.revenir(duGroupe, aPuEcrire(r))
      textes.push(`${g} : ${r === null || r.sansEcrivain ? demonstration(n) : r.message}`)
      if (r !== null) resultats.push({ groupe: g, resultat: r })
      inconnu ||= r !== null && resultatInconnu(r)
      unEcrit ||= aPuEcrire(r)
    }
    // Une reponse perdue sur un seul groupe suffit a mettre tout le compte rendu « À vérifier » (lot 17, banc du 20/12/2026).
    annoncer(inconnu ? { aVerifier: textes.join(' ') } : textes.join(' '))
    if (unEcrit) apres?.()
    return resultats
  }
}

/** Le geste en lot part-il au serveur (useGesteEnLot) : au moins un groupe de lignes de la base. Sinon la demonstration, aussitot :
 *  rien a attendre, pas de roue (FormeFile, l'action en cours). */
export function partAuServeur(d: DescripteurEcranVue, vue: VueLignesEcran | null, type: TypeGesteVue, nom: string, visees: LigneTenue[],
                              valeurs: Saisies): boolean {
  const groupes = visees.length > 0 ? [...new Set(visees.map((l) => l.groupe))] : [d.titre]
  return groupes.some((g) => versLaBase(vue, { type, nom, groupe: g, ids: visees.filter((l) => l.groupe === g).map((l) => l.id), valeurs }))
}

/** Ce qu'un geste en lot a rendu, groupe par groupe (useGesteEnLot). */
export type ResultatsParGroupe = readonly { groupe: string; resultat: ResultatGesteVue }[]

/** La cle d'une ligne pour ses erreurs : son groupe et son id (deux registres peuvent porter le meme id). */
export const cleLigne = (l: { groupe: string; id?: string | null | undefined }) => `${l.groupe}\u0000${l.id ?? ''}`

/** Les lignes qu'un refus met en rouge (ResultatGesteVue.erreurs avec un id), par cleLigne. Plusieurs erreurs sur une ligne se lisent toutes, comme sur
 *  un champ (erreursDeChamps) : la derniere effacait les autres, « 8 points a completer » pour 4 visibles (« Integrer des creances », 24/12/2026). */
export function erreursDeLignes(resultats: ResultatsParGroupe): Erreurs {
  const erreurs: Record<string, string> = {}
  for (const { groupe, resultat } of resultats)
    for (const e of resultat.erreurs ?? []) if (e.id) {
      const cle = cleLigne({ groupe, id: e.id })
      erreurs[cle] = erreurs[cle] ? `${erreurs[cle]} ${e.message}` : e.message
    }
  return erreurs
}

/** Les parties d'une procedure : ses etapes (Saisie), sinon ses sections. */
export const partiesDe = (d: DescripteurEcranVue): MarcheEcranVue[] => (d.marches.length > 0 ? d.marches : d.sections)

/** Les gestes d'une procedure : ceux que la fiche nomme, sinon son bouton final. */
export const gestesDe = (d: DescripteurEcranVue): string[] => (d.gestes.length > 0 ? d.gestes : [d.valider])

/** L'etat d'une ligne, au nom de sa procedure (« A relancer »). */
export function etatDe(d: DescripteurEcranVue, l: { etat: string }): EtatEcranVue | undefined {
  return d.etats.find((e) => e.code === l.etat)
}

/** La teinte de liste de chaque icone d'etat de l'accueil (a-traiter, saisie-manuelle...). */
const TeinteIcone: Record<string, Teinte> = {
  'a-traiter': 'bleu', 'saisie-manuelle': 'orange', validee: 'vert', 'en-attente': 'ardoise', rejetee: 'rouge',
}
export const teinteEtat = (e: EtatEcranVue | undefined): Teinte => (e ? TeinteIcone[e.icone] ?? 'gris' : 'gris')

/** Une teinte stable par groupe : son rang dans les groupes de l'ecran. */
const TeintesGroupe: Teinte[] = ['bleu', 'violet', 'orange', 'vert', 'ardoise', 'rouge']
export const teinteGroupe = (d: DescripteurEcranVue, groupe: string): Teinte =>
  TeintesGroupe[Math.max(0, d.groupes.indexOf(groupe)) % TeintesGroupe.length] ?? 'gris'

/** La mention « exemple » : des lignes du descripteur, aux noms fictifs. */
export function Exemple() {
  return <span className="rig-tcw__pastille rig-tcw__pastille--accent rig-tcw__exemple">exemple</span>
}

/** D'ou viennent les lignes : la base du greffe, ou des exemples (avec la raison et le plafond s'il y en a). */
export function Provenance({ vue }: { vue: VueLignesEcran }) {
  const suite = vue.message ? ` ${vue.message}` : ''
  if (vue.mode === 'base' || vue.mode === 'mixte') {
    return (
      <AuPied>
        <p className="rig-eg-note" role="note">
          Lignes de la base du greffe {vue.greffe}
          {vue.mode === 'mixte' && <>, sauf les groupes marqués <Exemple /></>}.{suite}
        </p>
      </AuPied>
    )
  }
  return (
    <AuPied>
      <p className="rig-eg-note" role="note"><Exemple /> Lignes d’exemple : noms fictifs, aucun dossier réel.{suite}{vue.mode === 'erreur' && <BoutonRelire />}</p>
    </AuPied>
  )
}

/** Une ligne en exemple dans un ecran branche (mode mixte : son groupe n'a pas encore de lecteur). */
export const enExemple = (vue: VueLignesEcran | null, l: { groupe: string }) => vue?.mode === 'mixte' && vue.exemples.includes(l.groupe)

/** Le compte rendu d'un geste : ce que l'ecran a fait, ou pourquoi il n'a rien fait. Annonce aux lecteurs d'ecran. */
export function useAnnonce(): [CompteRendu, (texte: CompteRendu) => void] {
  return useState<CompteRendu>(null)
}
/**
 * Ce qu'un geste a dit : du texte (fait, ou demonstration), ou { refus } quand RIG v2 a refuse et que RIEN n'a ete ecrit.
 * Le refus porte le badge « Refus » et role="alert" (convention de EcranCourriels.tsx, EcranComptes.tsx) ; le reste
 * garde role="status" : sans cela un refus ressemblait a un succes (lot 2, captures du 26/11/2026).
 */
// fix-ok: cause mesuree sur les captures lot2-09/11 : Annonce rendait tout message en <p role="status"> sans distinguer ResultatGesteVue.fait.
/** Ce que dit le bandeau : un texte, un refus, ou un resultat a verifier (la reponse du serveur perdue : ni succes ni refus). */
export type CompteRendu = string | { refus: string; aVerifier?: never } | { aVerifier: string; refus?: never } | null
export function Annonce({ texte }: { texte: CompteRendu }) {
  if (texte === null) return null
  if (typeof texte === 'string') return <p className="rig-eg-annonce" role="status">{texte}</p>
  if (texte.aVerifier !== undefined)
    return <p className="rig-eg-annonce" role="alert"><span className="rig-etat rig-etat--attente">À vérifier</span>{' '}{texte.aVerifier}</p>
  return <p className="rig-eg-annonce" role="alert"><span className="rig-etat rig-etat--alerte">Refus</span>{' '}{texte.refus}</p>
}

/** Le refus d'un geste : la phrase de demonstration, le geste et sa portee. */
export const refus = (geste: string, portee?: string) => `${DEMONSTRATION} — « ${geste} »${portee ? ` ${portee}` : ''}.`

/** Les saisies d'un formulaire : une valeur par champ, cle « section › champ ». */
export type Saisies = Readonly<Record<string, string>>
// Une fonction, pas une constante : endettement/inscription.ts s'en sert a son chargement, et commun.tsx importe cette page (ChoixClient).
export function cleChamp(section: string, champ: string): string { return `${section} › ${champ}` }

/** Des saisies sont commencees des qu'un champ porte quelque chose (useBrouillon, src/brouillons.tsx). */
const commencees = (s: Saisies) => Object.values(s).some((v) => v.trim() !== '')
const lisibles = (s: Saisies) => typeof s === 'object' && s !== null && !Array.isArray(s) && Object.values(s).every((v) => typeof v === 'string')
/** Les saisies que le geste ecrit vide lui-meme. */
export const SAISIES: OptionsBrouillon<Saisies> = { commence: commencees, lisible: lisibles }
/** Celles qui restent a l'ecran apres le geste, pour les lignes suivantes (le motif d'une file, l'audience choisie, le commun d'un lot). */
export const SAISIES_QUI_RESTENT: OptionsBrouillon<Saisies> = { ...SAISIES, resteApresEcriture: true }
/** Les saisies d'une action (File, Audience, Etat) vivent dans le panneau des filtres, replie a chaque demarrage : celles qui reviennent l'ouvrent. */
export function useSaisiesAVue(saisies: Saisies): void {
  useEffect(() => { if (commencees(saisies)) rouvrirCriteres() }, [])
}
/** Un fichier choisi (TypeChamp.Fichier) porte ses octets : il n'est jamais garde a la fermeture du programme. A joindre aux options d'un
 *  useBrouillon dont les champs peuvent en porter. */
export const sansFichiers = (sections: readonly MarcheEcranVue[]): (s: Saisies) => Saisies =>
  sansLesChamps(sections.flatMap((s) => s.champs.filter(estFichier).map((c) => cleChamp(s.titre, c.libelle))))
/** De meme pour les parametres d'une action (File, Audience, Etat), ranges sous leur seul libelle. */
export const sansFichiersParmi = (champs: readonly ChampEcranVue[]): (s: Saisies) => Saisies =>
  sansLesChamps(champs.filter(estFichier).map((c) => c.libelle))

const estFichier = (c: ChampEcranVue) => c.type === 'Fichier'
function sansLesChamps(fichiers: readonly string[]): (s: Saisies) => Saisies {
  return (s) => (fichiers.some((c) => s[c]) ? Object.fromEntries(Object.entries(s).filter(([c]) => !fichiers.includes(c))) : s)
}

/** Un champ se compte rempli : une saisie non blanche, une case cochee. Une sous-liste ne se saisit pas ici. */
const rempli = (c: ChampEcranVue, valeur: string | undefined) => c.type !== 'Tableau' && (valeur ?? '').trim() !== ''

/** Une section a au moins un champ qu'on saisit ici (pas une sous-liste seule). */
export const saisissable = (s: MarcheEcranVue) => s.champs.some((c) => c.type !== 'Tableau')

/** Une section est faite quand l'un de ses champs saisissables est rempli. */
export const sectionFaite = (s: MarcheEcranVue, saisies: Saisies) => s.champs.some((c) => rempli(c, saisies[cleChamp(s.titre, c.libelle)]))

/**
 * Les controles de la fiche RIG v2 a l'enregistrement : chaque section OBLIGATOIRE de la fiche (« Obligatoire pour
 * valider ») doit avoir au moins un champ rempli. Rend les titres des sections qui manquent. Pour ce qu'on CREE (Saisie)
 * ou qu'on ENGAGE (Operation) ; pas pour une Fiche, ou un champ vide garde la valeur de la base (FormeFiche).
 */
export function manquantes(sections: MarcheEcranVue[], saisies: Saisies): string[] {
  return sections.filter((s) => s.obligatoire && saisissable(s) && !sectionFaite(s, saisies)).map((s) => s.titre)
}

// ---------------------------------------------------------------- LES CHAMPS EN ROUGE (lot 1 du plan-0b5d53ce, 03/12/2026)

/** Ce qui est en rouge : le message par cle de champ (« Section › Libelle », le libelle d'un parametre), par titre de section (une
 *  section obligatoire vide), ou par cleLigne (une ligne de liste). */
export type Erreurs = Readonly<Record<string, string>>
/** Ce qui se montre en rouge : ces messages, et les choix d'un champ change entre-temps (entreTemps.tsx, enErreurs). */
export type ErreursMontrees = Readonly<Record<string, ReactNode>>

// LES CONTROLES AVANT L'ENVOI : ceux que RIG v2 fait dans le champ meme, au mot pres de ses messages.
/** Un champ exige vide (MetierObligatoire) : le refus du moteur de RIG v2 (Serveur/Socle/EcransGeneres/CreationV2.cs, Obligatoire). */
export const obligatoire = (libelle: string) => `« ${libelle} » est obligatoire.`
/** Une date qui n'est pas une date du calendrier (OPE_DATE_TRAVAIL.cs:84). */
export const DATE_INVALIDE = 'Date invalide'
/** Un montant illisible (ArticlesDataGridView.cs:666) : RegEx.montant de RigTools (RegEx.cs:7). */
export const MONTANT_INVALIDE = 'Montant invalide'
/** Un SIREN faux (ULT_TEXT_SIREN.cs:38) : RegEx.Siren (RegEx.cs:27) et sa cle de Luhn (Siren.IsValid, Siren.cs:22-35). */
export const SIREN_INVALIDE = 'Numéro de Siren invalide.'
/** Un numero de gestion faux (ULT_TEXT_NUMERO_METIER.cs:211) : RegEx.NumeroMetier (RegEx.cs:37), « 2026B00701 ». */
export const NUMERO_INVALIDE = 'Numéro invalide.'
const MONTANT = /^[+-]?\d*[.,]?\d{0,2}$/
const SIREN = /^[0-9]{3} ?[0-9]{3} ?[0-9]{3}$/
const NUMERO_GESTION = /^[0-9]{1,4}[a-zA-Z]{1,2}[0-9]{1,5}$/

/** Une date du calendrier, aaaa-mm-jj (celle d'un champ date, que l'ecrivain lit : CreationV2.Date). */
export function dateValide(v: string): boolean {
  const m = /^(\d{4})-(\d{2})-(\d{2})$/.exec(v)
  if (!m) return false
  const [a, mo, j] = [Number(m[1]), Number(m[2]), Number(m[3])]
  const d = new Date(Date.UTC(a, mo - 1, j))
  return d.getUTCFullYear() === a && d.getUTCMonth() === mo - 1 && d.getUTCDate() === j
}

/** La cle de Luhn d'un SIREN, comme Siren.IsValid (Siren.cs:22-35) : ses chiffres seuls (DeFormat), neuf, un sur deux double depuis la fin. */
export function sirenValide(v: string): boolean {
  const n = v.replace(/[^0-9]/g, '')
  if (n.length !== 9) return false
  let somme = 0
  for (let i = 0; i < 9; i++) {
    let c = Number(n[8 - i])
    if (i % 2 === 1) { c *= 2; if (c > 9) c -= 9 }
    somme += c
  }
  return somme % 10 === 0
}

/** Le champ porte-t-il UN SIREN (« SIREN », « N° de Siren », « SIREN du dirigeant ») ? Pas « Numéro de gestion ou SIREN », ni un SIRET. */
export const estSiren = (libelle: string) => { const n = normaliser(libelle); return /\bsiren\b/.test(n) && !/\bou\b|gestion|siret|documents/.test(n) }
/** Le champ porte-t-il UN numero de gestion (« Numéro de gestion », « N° de gestion RCS ») ? */
export const estNumeroGestion = (libelle: string) => /^(n°|no|numero) de gestion( rcs)?$/.test(normaliser(libelle).trim())

/** Un champ vide (une periode « du|au » sans aucune date aussi). */
const vide = (c: ChampEcranVue, v: string) => (c.type === 'Periode' ? v.replace('|', '') : v).trim() === ''

/** Le format faux d'une valeur saisie (date, montant, SIREN et sa cle, numero de gestion) : le message de RIG v2 ; null s'il passe. */
export function formatFaux(c: ChampEcranVue, valeur: string): string | null {
  const v = valeur.trim()
  if (vide(c, valeur)) return null
  switch (c.type) {
    case 'Date': return dateValide(v) ? null : DATE_INVALIDE
    case 'Periode': return v.split('|').every((p) => p.trim() === '' || dateValide(p.trim())) ? null : DATE_INVALIDE
    case 'Montant': {
      const m = v.replace(/[\s  ]/g, '').replace(/€$/, '')
      return /\d/.test(m) && MONTANT.test(m) ? null : MONTANT_INVALIDE
    }
    case 'Texte':
      if (estSiren(c.libelle)) return SIREN.test(v) && sirenValide(v) ? null : SIREN_INVALIDE
      if (estNumeroGestion(c.libelle)) return NUMERO_GESTION.test(v) ? null : NUMERO_INVALIDE
      return null
    default: return null
  }
}

/** Le controle d'UN champ avant l'envoi : exige et vide, ou format faux (si la valeur est SAISIE) ; null s'il passe. */
export function controleChamp(c: ChampEcranVue, valeur: string, saisie = true): string | null {
  if (c.type === 'Tableau') return null
  if (vide(c, valeur)) return c.obligatoire && c.type !== 'Case' ? obligatoire(c.libelle) : null
  return saisie ? formatFaux(c, valeur) : null
}

/**
 * Les controles avant l'envoi d'un formulaire par sections (Saisie, Fiche). courante(s, c) : la valeur du champ et si l'agent l'a saisie
 * (le format ne se controle que sur une saisie : une valeur lue dans la base ne bloque pas) ; null : le champ ne se controle pas (en
 * lecture, non modifiable). exiger faux : les formats seuls (une Fiche sans fiche lue, ou un champ vide garde la valeur de la base). Un
 * champ masque par sa case (visibleSi) ne se controle pas.
 */
export function controlerSections(sections: MarcheEcranVue[],
                                  courante: (s: MarcheEcranVue, c: ChampEcranVue) => { valeur: string; saisie: boolean } | null,
                                  exiger = true): Erreurs {
  const erreurs: Record<string, string> = {}
  for (const s of sections) {
    for (const c of s.champs) {
      if (c.visibleSi) {
        const commande = s.champs.find((x) => x.libelle === c.visibleSi)
        if (!commande || courante(s, commande)?.valeur !== 'oui') continue
      }
      const v = courante(s, c)
      if (v === null) continue
      const e = controleChamp(exiger ? c : { ...c, obligatoire: false }, v.valeur, v.saisie)
      if (e) erreurs[cleChamp(s.titre, c.libelle)] = e
    }
  }
  return erreurs
}

/**
 * RECLAMER, REFUSER ou METTRE EN ATTENTE n'enregistre pas l'objet (section « Décision » d'une fiche, EcrivainMentionsEnMarge.LireDecisionAsync) : rien d'autre
 * n'est exige avant l'envoi, l'ecrivain met en rouge ce qui manque a la decision (son motif). La meme regle que FormeSaisie, decisionPrise. Lot 11 du
 * plan-9ec7f16d : sans elle, « Radier une inscription » demandait l'acte de radiation pour reclamer.
 */
export const decideSansValider = (decision: string) => ['Réclamer', 'Refuser', 'Mettre en attente'].includes(decision.trim())

/** Une section (ou etape) est-elle en erreur : elle-meme (obligatoire, rien de rempli), ou l'un de ses champs ? */
export const sectionEnErreur = (titre: string, e: Erreurs) => Object.keys(e).some((cle) => cle === titre || cle.startsWith(`${titre} › `))

/**
 * Les controles avant l'envoi d'un formulaire qu'on CREE ou qu'on ENGAGE (Saisie, Operation, la ligne neuve d'un Referentiel) : chaque champ
 * saisi (exige vide, format faux), puis la regle de la fiche RIG v2 -- une section obligatoire sans aucun champ rempli, en rouge sur la
 * section quand aucun de ses champs ne le dit deja. exiger faux : les formats seuls (une Decision, un « Vérifier » qui laisse l'ecrivain
 * proposer). Un seul calcul pour toutes les formes (FormeSaisie, FormeOperation, FormeReferentiel).
 */
export function controlerSaisies(sections: MarcheEcranVue[], saisies: Saisies, exiger = true): Erreurs {
  const e: Record<string, string> = {
    ...controlerSections(sections, (s, c) => ({ valeur: saisies[cleChamp(s.titre, c.libelle)] ?? '', saisie: true }), exiger),
  }
  if (exiger) for (const titre of manquantes(sections, saisies)) if (!sectionEnErreur(titre, e)) e[titre] = obligatoire(titre)
  return e
}

/** Les controles avant l'envoi de champs a plat (les saisies de l'action d'une File, cle = libelle). */
export function controlerChamps(champs: ChampEcranVue[], saisies: Saisies): Erreurs {
  const erreurs: Record<string, string> = {}
  for (const c of champs) {
    const e = controleChamp(c, saisies[c.libelle] ?? '')
    if (e) erreurs[c.libelle] = e
  }
  return erreurs
}

/** Les champs qu'un refus de l'ecrivain met en rouge (ResultatGesteVue.erreurs sans id), par cle ; deux messages d'un champ se suivent. */
export function erreursDeChamps(r: ResultatGesteVue | null): Erreurs {
  const erreurs: Record<string, string> = {}
  for (const e of r?.erreurs ?? []) if (!e.id && e.champ) erreurs[e.champ] = erreurs[e.champ] ? `${erreurs[e.champ]} ${e.message}` : e.message
  return erreurs
}

/** Le refus AVANT l'envoi : les champs en rouge disent quoi corriger, rien ne part au serveur. */
export const aCorriger = (n: number) => `${n} ${n > 1 ? 'erreurs' : 'erreur'} à corriger, en rouge : rien n’est envoyé.`

/** Le premier element en erreur, dans l'ordre de l'ecran : un champ (aria-invalid), le premier champ d'une section en erreur, une ligne, un choix a
 *  faire hors de son champ (entreTemps.tsx). */
const PREMIERE_ERREUR = '[aria-invalid="true"], .rig-eg-section--erreur :is(input, select, textarea), tr.rig-eg-ligne--erreur, [data-a-choisir] button'

/**
 * Ce qui est en rouge dans une forme, et l'agent amene au PREMIER : poser(e) met les erreurs puis, apres le rendu, le focus va au premier
 * element en erreur VISIBLE de racine (et l'y fait defiler) ; retirer(cle) efface le rouge d'un champ que l'agent corrige. tour compte
 * les poses qui portent un rouge (un refus, un controle) : une section a la fois (FicheSommaire.tsx) ne change de section que sur lui,
 * jamais sur un retrait pendant la frappe.
 * fix-ok: relecture du 11/12/2026 (run judge-implemente-3-saisir-lire-toutes-mxj6q9dg) -- le premier rouge dans l'ordre de la page pouvait
 * etre dans une section cachee : le navigateur n'y met pas le focus, l'agent n'etait amene nulle part (FicheSommaire.test.tsx, « la section
 * montree porte un rouge et une section placee avant elle aussi », rouge sans le filtre).
 */
export function useErreurs(): {
  erreurs: Erreurs; poser: (e: Erreurs) => void; retirer: (...cles: string[]) => void; racine: RefObject<HTMLDivElement | null>; tour: number
  /** Des champs ont change entre-temps (entreTemps.tsx) : vrai, rien ne part, l'agent est amene au premier et lit pourquoi. */
  retenir: (croises: ChoixCroises, annoncer: (texte: { refus: string }) => void, prefixe?: string) => boolean
} {
  const [erreurs, poserErreurs] = useState<Erreurs>({})
  const [tour, poserTour] = useState(0)
  const racine = useRef<HTMLDivElement | null>(null)
  // Le focus part dans LE rendu qui pose le rouge (useLayoutEffect), pas dans un effet differe apres l'affichage : apres un refus du serveur
  // (une reponse asynchrone), le rouge se voyait avant que le curseur n'y soit -- ChampsEnRouge.test.tsx:124 a echoue ainsi une fois sur la
  // suite entiere (repasse du lot 46, essai du 10/12/2026, vitest5.log), le champ rouge et le focus encore ailleurs.
  useLayoutEffect(() => {
    if (tour === 0) return
    const cible = [...racine.current?.querySelectorAll<HTMLElement>(PREMIERE_ERREUR) ?? []].find((e) => !e.closest('[hidden]'))
    cible?.focus()
    cible?.scrollIntoView?.({ block: 'center' })
  }, [tour])
  const poser = useCallback((e: Erreurs) => {
    poserErreurs(e)
    if (Object.keys(e).length > 0) poserTour((t) => t + 1)
  }, [])
  const retirer = useCallback((...cles: string[]) => poserErreurs((avant) => {
    if (!cles.some((c) => c in avant)) return avant
    return Object.fromEntries(Object.entries(avant).filter(([c]) => !cles.includes(c)))
  }), [])
  const retenir = useCallback((croises: ChoixCroises, annoncer: (texte: { refus: string }) => void, prefixe = '') => {
    const n = Object.keys(croises).length
    if (n === 0) return false
    poserErreurs({})
    poserTour((t) => t + 1)
    annoncer({ refus: `${prefixe}${aChoisir(n)}` })
    return true
  }, [])
  return { erreurs, poser, retirer, racine, tour, retenir }
}

/** Un fichier du poste pour un champ Fichier (TypeChamp.Fichier, Pont/EcransGeneres/Descripteur.cs) : « nom|contenu en base64 », comme
 * l'ecrivain le lit (Serveur/Socle/EcransGeneres/ImportFichierCreances.cs). Lot 8 du plan-0b5d53ce. */
export function lireFichier(f: File): Promise<string> {
  return new Promise((resoudre, rejeter) => {
    const lecteur = new FileReader()
    lecteur.onload = () => {
      const url = String(lecteur.result)
      resoudre(`${f.name}|${url.slice(url.indexOf(',') + 1)}`)
    }
    lecteur.onerror = () => rejeter(lecteur.error)
    lecteur.readAsDataURL(f)
  })
}

/** Un champ saisi : son controle selon son type. Une sous-liste (Tableau) se lit avec l'objet, elle ne se saisit pas. erreur : le
 *  champ en rouge, son message dessous (aria-invalid, aria-describedby) -- compact (une cellule de grille : une ligne d'un lot, la ligne
 *  modifiee d'un Referentiel) aussi : le message se lit sous la cellule, pas seulement dans une bulle. */
// fix-ok: cause lue le 10/12/2026 (repasse du lot 46) -- en compact, le message n'etait qu'un title (bulle au survol) : une cellule refusee
// d'un Referentiel etait rouge sans dire pourquoi, et SaisieParLot recopiait le message a la main sous sa cellule.
export function ChampSaisie({ champ, valeur, changer, lecture = false, compact = false, erreur, decritPar, invite }: {
  champ: ChampEcranVue; valeur: string; changer: (valeur: string) => void; lecture?: boolean; compact?: boolean
  /** Ce que dit une liste de codes encore vide (« Choisir »). */
  invite?: string
  erreur?: ReactNode
  /** En rouge aussi, mais son message se lit ailleurs, sous cet id : une cellule est trop etroite pour un choix (FormeReferentiel). */
  decritPar?: string | undefined
}) {
  const idErreur = useId()
  const codes = useContext(ChoixDuDossier)?.listes[champ.listeDeCodes ?? ''] ?? []
  const enErreur = erreur || decritPar ? { 'aria-invalid': true as const, 'aria-describedby': decritPar ?? idErreur } : {}
  const message = erreur ? <span className="rig-saisie-champ__erreur" id={idErreur}>{erreur}</span> : null
  const commun = { 'aria-label': champ.libelle, disabled: lecture, className: 'rig-saisie-champ__saisie', ...enErreur }
  // Un client se cherche et se lit par son nom ; plusieurs commandes, donc pas dans un <label>. Dans une cellule, son abrege se saisit.
  if (champ.type === 'Client' && !compact) return <ChoixClient libelle={champ.libelle} abrege={valeur} erreur={erreur} changer={changer} lecture={lecture} />
  let controle: ReactNode
  switch (champ.type) {
    case 'Zone':
      // Assez de lignes pour lire ce qui y est pose (les articles proposes d'une facture : une ligne par article), douze au plus.
      controle = <textarea {...commun} rows={compact ? 1 : Math.min(12, Math.max(3, valeur.split('\n').length))} value={valeur}
                           onChange={(e) => changer(e.target.value)} />
      break
    case 'Date':
      controle = <input {...commun} type="date" value={valeur} onChange={(e) => changer(e.target.value)} />
      break
    case 'Periode': {
      const [du = '', au = ''] = valeur.split('|')
      controle = (
        <span className="rig-eg-periode">
          <input {...commun} aria-label={`${champ.libelle} : du`} type="date" value={du} onChange={(e) => changer(`${e.target.value}|${au}`)} />
          <span aria-hidden="true">au</span>
          <input {...commun} aria-label={`${champ.libelle} : au`} type="date" value={au} onChange={(e) => changer(`${du}|${e.target.value}`)} />
        </span>
      )
      break
    }
    case 'Nombre':
      controle = <input {...commun} type="number" value={valeur} onChange={(e) => changer(e.target.value)} />
      break
    case 'Montant':
      controle = <input {...commun} inputMode="decimal" placeholder="0,00 €" value={valeur} onChange={(e) => changer(e.target.value)} />
      break
    case 'Case':
      return (
        <label className={`rig-eg-case${erreur ? ' rig-eg-case--erreur' : ''}`}>
          <input type="checkbox" aria-label={champ.libelle} disabled={lecture} checked={valeur === 'oui'} {...enErreur}
                 onChange={(e) => changer(e.target.checked ? 'oui' : '')} />
          {!compact && <span>{champ.libelle}</span>}
          {message}
        </label>
      )
    case 'Liste': {
      // Une liste lue dans la base du greffe (ChampEcran.ListeDeCodes) remplace celle du descripteur : l'agent lit le libelle, la saisie garde « code · libellé » ; le code seul designe le choix.
      const code = (v: string) => v.split(' · ')[0]!.trim()
      const options = codes.length > 0 ? codes.map((c) => ({ valeur: `${c.code} · ${c.libelle}`, libelle: c.libelle })) : champ.options.map((o) => ({ valeur: o, libelle: o }))
      const choisie = codes.length > 0 && valeur !== '' ? options.find((o) => code(o.valeur) === code(valeur))?.valeur ?? valeur : valeur
      if (codes.length > 0 && choisie !== '' && !options.some((o) => o.valeur === choisie)) options.push({ valeur: choisie, libelle: choisie })
      controle = (
        <select {...commun} value={choisie} onChange={(e) => changer(e.target.value)}>
          <option value="">—</option>
          {options.map((o) => <option key={o.valeur} value={o.valeur}>{o.libelle}</option>)}
        </select>
      )
      break
    }
    case 'Tableau':
      controle = <div className="rig-eg-tableau" role="note">Liste lue avec l’objet dans la base du greffe.</div>
      break
    case 'ListeEditable':
      // Une liste de lignes saisie (TypeChamp.ListeEditable, les contacts d'un client) : son tableau JSON se lit et s'écrit par ListeEditable.tsx.
      controle = <ListeEditable champ={champ} valeur={valeur} changer={changer} lecture={lecture} />
      break
    case 'Fichier': {
      // Un fichier du poste (TypeChamp.Fichier) : « nom|contenu en base64 » ; vide (Effacer), le choix du poste se remet a zero.
      const nom = valeur.includes('|') ? valeur.slice(0, valeur.indexOf('|')) : ''
      controle = (
        <span className="rig-eg-fichier">
          <input {...commun} key={nom === '' ? 'vide' : 'choisi'} type="file"
                 onChange={(e) => { const f = e.target.files?.[0]; if (f) void lireFichier(f).then(changer); else changer('') }} />
          {nom !== '' && <span className="rig-eg-fichier__nom">{nom}</span>}
        </span>
      )
      break
    }
    default:
      // Un champ a code (ChampEcran.ListeDeCodes) : l'agent choisit le libelle, la saisie garde le code.
      controle = codes.length > 0 && champ.plusieurs ? <ChampCodes {...commun} codes={codes} valeur={valeur} changer={changer} />
        : codes.length > 0 ? <ChampCode {...commun} {...(invite ? { placeholder: invite } : {})} codes={codes} valeur={valeur} changer={changer} />
        : <input {...commun} type="text" value={valeur} onChange={(e) => changer(e.target.value)} />
  }
  if (compact) return <>{controle}{message}</>
  // Une liste editable porte plusieurs commandes (ses cellules, « Ajouter une ligne ») : elle ne se met pas dans un <label>, qui lierait
  // toutes ces commandes a son libelle (le bouton prendrait le libelle pour nom).
  if (champ.type === 'ListeEditable')
    return (
      <div className={`rig-saisie-champ rig-saisie-champ--pleine${erreur ? ' rig-saisie-champ--erreur' : ''}`}>
        <span className="rig-saisie-champ__libelle">{champ.libelle}</span>
        {controle}
        {message}
      </div>
    )
  return (
    <label className={`rig-saisie-champ${champ.type === 'Zone' || champ.type === 'Tableau' ? ' rig-saisie-champ--pleine' : ''}${erreur ? ' rig-saisie-champ--erreur' : ''}${champ.obligatoire && !lecture && valeur.trim() === '' ? ' rig-saisie-champ--attendu' : ''}`}>
      <span className="rig-saisie-champ__libelle">
        {champ.libelle}{champ.obligatoire && !lecture && <> <span className="rig-saisie-champ__requis">requis</span></>}
      </span>
      {controle}
      {message}
    </label>
  )
}

/** Les sections et les champs que la fiche porte, elle seule : ce que l'objet n'a pas (un warrant, des parts nanties) ne se montre pas. */
export const sectionsDeLaFiche = (sections: MarcheEcranVue[], fiche: FicheVue): MarcheEcranVue[] =>
  sections.map((s) => ({ ...s, champs: s.champs.filter((c) => champLu(fiche, s.titre, c.libelle)) })).filter((s) => s.champs.length > 0)

/** Le champ lu d'une fiche, a la section et au libelle du descripteur ; undefined si la V3 ne le lit pas. */
export const champLu = (fiche: FicheVue | null | undefined, section: string, libelle: string) =>
  fiche?.sections.find((s) => s.titre === section)?.champs.find((c) => c.libelle === libelle)

/** Une valeur lue, comme l'agent l'ecrit : une date en jj/mm/aaaa, une case en Oui / Non, le vide en « — ». Une case NON cochee vaut ''
 * (LecteurEcran.Case cote serveur) : c'est « Non », comme dans la grille (lisible, FormeReferentiel.tsx), pas une valeur vide
 * (FicheCaseNon.test.tsx ; lot 14, refus du chef du 27/11/2026). */
const lue = (c: ChampEcranVue, valeur: string) =>
  c.type === 'Case' ? (valeur === 'oui' ? 'Oui' : 'Non')
    : valeur === '' ? '—'
      : c.type === 'Date' && /^\d{4}-\d{2}-\d{2}$/.test(valeur) ? valeur.split('-').reverse().join('/')
        : c.type === 'Montant' && /^-?\d+(\.\d+)?$/.test(valeur) ? Number(valeur).toLocaleString('fr-FR', { minimumFractionDigits: 2 }) : valeur

/** Ce que la base dit d'un champ croise (entreTemps.tsx) ; une liste editable, ligne a ligne. */
export const enClair = (c: ChampEcranVue, valeur: string): string =>
  valeur === '' ? '' : c.type === 'ListeEditable' ? direLignes(lireLignes(valeur))
    : c.type === 'Periode' ? valeur.split('|').map((d) => lue({ ...c, type: 'Date' }, d)).join(' au ') : lue(c, valeur)
/** Deux valeurs d'un champ : une liste editable se compare lue, le serveur n'ecrit pas son JSON comme la page. */
export const memeValeur = (c: ChampEcranVue) => (a: string, b: string): boolean =>
  a === b || (c.type === 'ListeEditable' && ecrireLignes(lireLignes(a)) === ecrireLignes(lireLignes(b)))

/** Une liste editable d'une fiche en lecture (une inscription radiee), en tableau : ses colonnes remplies, ses codes a leur libelle.
 *  Sans cela la tuile montrait le JSON de la liste (vu a l'ecran le 31/12/2026, « Renouveler » et « Radier »). */
function listeLue(c: ChampEcranVue, lu: ChampFicheVue, listes: Record<string, readonly { code: string; libelle: string }[]> | undefined): ChampFicheVue {
  const lignes = lireLignes(lu.valeur)
  const colonnes = [...new Set(lignes.flatMap((l) => Object.keys(l)))].filter((k) => k !== 'id' && lignes.some((l) => l[k]))
  const dire = (k: string, v: string) => listes?.[c.listesColonnes?.[k] ?? '']?.find((x) => x.code === v)?.libelle ?? v
  return { ...lu, colonnes, lignes: lignes.map((l) => colonnes.map((k) => dire(k, l[k] ?? ''))) }
}

/**
 * Une sous-liste lue avec l'objet (Tableau) : ses colonnes et ses lignes. Avec choix (ChampFicheVue.choix, lot 48 du plan-0b5d53ce,
 * 10/12/2026 : l'evenement, l'etablissement ou l'intervenant a modifier se choisit dans la grille, pas par un numero tape) : une case par
 * ligne, une seule cochee a la fois ; la cocher pose son n° (sa premiere cellule) au champ choisi, et la barre noire de selection, sous la
 * liste (ListeModerne.BarreSelection, regle d'interface du 09/12/2026), le dit et la decoche.
 */
function TableauLu({ champ, choix }: { champ: ChampFicheVue; choix?: { valeur: string; choisir: (v: string) => void } | undefined }) {
  if (champ.lignes.length === 0) return <div className="rig-eg-tableau" role="note">Néant.</div>
  if (!choix && champ.lignes.length > 1) return <TableauLuEnLot champ={champ} />
  return (
    <>
      <table className="rig-table rig-eg-tableau-lu" aria-label={champ.libelle}>
        <thead><tr>{choix && <th aria-label="Choisir" />}{champ.colonnes.map((c) => <th key={c}>{c}</th>)}</tr></thead>
        <tbody>
          {champ.lignes.map((l, k) => (
            <tr key={k} aria-selected={choix ? l[0] === choix.valeur : undefined}>
              {choix && (
                <td><input type="checkbox" aria-label={`Choisir la ligne n° ${l[0]}`} checked={l[0] === choix.valeur}
                           onChange={(e) => choix.choisir(e.target.checked ? l[0] ?? '' : '')} /></td>
              )}
              {l.map((v, j) => <td key={j}>{v === '' ? '—' : v}</td>)}
            </tr>
          ))}
        </tbody>
      </table>
      {choix && (
        <BarreSelection nombre={choix.valeur === '' ? 0 : 1} actions={[]} vider={() => choix.choisir('')}>
          {`Ligne n° ${choix.valeur} : les champs ci-dessous s’appliquent à elle.`}
        </BarreSelection>
      )}
    </>
  )
}

/** Le nombre de lignes a partir duquel une sous-liste lue montre son champ de filtre. */
const FILTRE_DES = 5

/**
 * Une sous-liste lue de plusieurs lignes, sans choix unique (plan-d19f5870, lot 2) : un filtre texte des 5 lignes (sans casse ni accents,
 * sur toutes les cellules), une case par ligne et « Tout cocher », et la barre noire qui copie ou exporte les lignes cochees. La selection
 * se resserre sur les lignes affichees (useSelectionListe) : une ligne sortie par le filtre n'est plus copiee.
 */
function TableauLuEnLot({ champ }: { champ: ChampFicheVue }) {
  const [filtre, poserFiltre] = useState('')
  const cherche = normaliser(filtre.trim())
  const visibles = champ.lignes.map((l, k) => ({ l, cle: String(k) }))
    .filter(({ l }) => cherche === '' || l.some((v) => normaliser(v).includes(cherche)))
  const selection = useSelectionListe(visibles.map((v) => v.cle))
  const cochees = () => visibles.filter((v) => selection.estCochee(v.cle)).map((v) => v.l)
  return (
    <>
      {champ.lignes.length >= FILTRE_DES && (
        <div className="rig-choix-multiples">
          <input type="text" className="rig-choix-multiples__filtre" placeholder="Filtrer…" aria-label={`Filtrer ${champ.libelle}`}
                 spellCheck={false} autoComplete="off" value={filtre} onChange={(e) => poserFiltre(e.target.value)} />
        </div>
      )}
      <table className="rig-table rig-eg-tableau-lu" aria-label={champ.libelle}>
        <thead>
          <tr>
            <EnteteCase etat={selection.etat} basculer={selection.basculerToutes} desactive={visibles.length === 0} />
            {champ.colonnes.map((c) => <th key={c}>{c}</th>)}
          </tr>
        </thead>
        <tbody>
          {visibles.map(({ l, cle }) => (
            <tr key={cle} aria-selected={selection.estCochee(cle)}>
              <CelluleCase cochee={selection.estCochee(cle)} basculer={(plage) => selection.basculer(cle, plage)}
                           libelle={`Cocher la ligne ${l[0] === '' ? Number(cle) + 1 : l[0]}`} />
              {l.map((v, j) => <td key={j}>{v === '' ? '—' : v}</td>)}
            </tr>
          ))}
          {visibles.length === 0 && (
            <tr><td colSpan={champ.colonnes.length + 1} className="rig-table__vide">Rien ne correspond au filtre.</td></tr>
          )}
        </tbody>
      </table>
      <BarreSelection nombre={selection.cochees.length} vider={selection.vider}
                      actions={actionsExportCopie({ fichier: `${champ.libelle}.csv`, entetes: champ.colonnes, lignes: cochees })} />
    </>
  )
}

/** Ce que dit un champ que la V3 ne lit pas encore dans la base (il n'est pas dans la fiche). */
export const NON_LU = 'Non lu dans la base par la V3'

const pluriel = (n: number, mot: string) => `${n} ${mot}${n > 1 ? 's' : ''}`

// LES REGLES D'UN CHAMP DE SECTION, une seule fois pour Sections (sa tuile « À saisir », son anneau) et le passeport (FicheSommaire.tsx).
/** La valeur courante d'un champ de la section : saisie, sinon lue dans la fiche. */
const courante = (s: MarcheEcranVue, libelle: string, saisies: Saisies, fiche: FicheVue | null) =>
  saisies[cleChamp(s.titre, libelle)] ?? champLu(fiche, s.titre, libelle)?.valeur ?? ''
/** Masque : sa case visibleSi n'est pas cochee. */
export const masque = (s: MarcheEcranVue, c: ChampEcranVue, saisies: Saisies, fiche: FicheVue | null) =>
  !!c.visibleSi && courante(s, c.visibleSi, saisies, fiche) !== 'oui'
/** Bloque : sa case bloqueSi est cochee (il se montre sans se saisir). */
const bloque = (s: MarcheEcranVue, c: ChampEcranVue, saisies: Saisies, fiche: FicheVue | null) =>
  !!c.bloqueSi && courante(s, c.bloqueSi, saisies, fiche) === 'oui'
/** Le tableau de la section dont une ligne cochee remplit ce champ (ChampFicheVue.choix, lot 48 du plan-0b5d53ce). */
const choisiPar = (s: MarcheEcranVue, c: ChampEcranVue, fiche: FicheVue | null) =>
  fiche?.sections.find((x) => x.titre === s.titre)?.champs.find((x) => x.choix === c.libelle)
/** A saisir (tuile « À saisir ») : une vue en saisie, pas une sous-liste ; avec la fiche lue, un champ que l'ecrivain enregistre et
 *  qu'aucune ligne cochee ne remplit. */
const aSaisir = (s: MarcheEcranVue, c: ChampEcranVue, fiche: FicheVue | null, lecture: boolean) =>
  !lecture && c.type !== 'Tableau' && (!fiche || (champLu(fiche, s.titre, c.libelle)?.modifiable === true && !choisiPar(s, c, fiche)))

/**
 * Les champs requis d'une section que l'agent peut remplir -- exiges, a saisir, ni masques ni bloques -- et ceux qui le sont : l'anneau
 * « Champs requis » de la section et le compte du passeport. fix-ok: relecture du 11/12/2026 (run judge-implemente-3-saisir-lire-toutes-
 * mxj6q9dg) -- le passeport comptait aussi les champs masques ou bloques, l'anneau non : « 3 requis » dans le passeport, « 1 / 1 » dans la
 * section (FicheSommaire.test.tsx, « le passeport et l'anneau comptent les memes champs requis », rouge sans ce calcul commun).
 */
export function requisDeSection(s: MarcheEcranVue, saisies: Saisies, fiche: FicheVue | null, lecture: boolean): { total: number; faits: number } {
  let total = 0
  let faits = 0
  for (const c of s.champs) {
    if (!c.obligatoire || masque(s, c, saisies, fiche) || !aSaisir(s, c, fiche, lecture) || bloque(s, c, saisies, fiche)) continue
    total++
    if (courante(s, c.libelle, saisies, fiche).trim() !== '') faits++
  }
  return { total, faits }
}

/** L'anneau des champs requis d'une section : remplis sur exiges, le cercle se ferme a mesure. */
function RequisSection({ faits, total }: { faits: number; total: number }) {
  return (
    <span className="rig-eg-requis" title={`${faits} des ${pluriel(total, 'champ')} requis rempli${faits > 1 ? 's' : ''}`}>
      <svg viewBox="0 0 20 20" aria-hidden="true">
        <circle cx="10" cy="10" r="8" className="rig-eg-requis__fond" />
        <circle cx="10" cy="10" r="8" pathLength={100} className="rig-eg-requis__plein" strokeDasharray={`${Math.round((faits / total) * 100)} 100`} />
      </svg>
      Champs requis <b>{faits} / {total}</b>
    </span>
  )
}

/** Le repli de « À lire » d'un ECRAN, partage par toutes ses Sections (RepliLireEcran). */
interface RepliLireVue { replie: boolean; poser: (replie: boolean) => void; inscrire: (zone: HTMLElement) => () => void }
const RepliLire = createContext<RepliLireVue | null>(null)

/**
 * LE REPLI DE « À LIRE », PAR ECRAN (EcranGenere.tsx en pose un par onglet, un ecran fait main a plusieurs sections aussi : EcranFicheClient,
 * EcranActeurs, EcranFactures ; sans lui, chaque Sections ou ZoneLire porte le sien) : toutes les Sections de l'ecran le partagent -- un mode « par lot » en monte deux, et un bloc monte apres coup (une autre fiche ouverte) demarre sur
 * le choix en cours --, celles d'un autre onglet non. Alt+L le bascule si l'ecran est MONTRE (EcranVisible, plan/visibilite.ts : les
 * ecrans des onglets caches restent montes, Application.tsx) et MONTRE une zone « À lire » -- hors des sections repliees (« Autres étapes »,
 * FicheSommaire.tsx).
 * fix-ok: relecture du 11/12/2026 (run judge-1-corrige-defaut-majeur-fiche-mxj8gqig) -- le repli etait annonce a toute la fenetre : « Replier »
 * repliait les onglets caches, Alt+L decidait sur eux, et une fiche ouverte apres un repli demarrait depliee (FicheSommaire.test.tsx, « un
 * onglet cache ne ressent ni le repli de « À lire » ni Ctrl+chiffre », rouge sans ce repli par ecran). fix-ok: relecture suivante (run
 * judge-1-corrige-repli-lire-doit-mxj939ju) -- Alt+L comptait les zones des sections cachees de la fiche : sur une section sans valeur a lire,
 * il basculait le choix sans rien changer a l'ecran (FicheSommaire.test.tsx, « Alt+L ne joue que sur ce que la fiche montre »,
 * rouge sans le filtre [hidden]).
 */
export function RepliLireEcran({ children }: { children: ReactNode }) {
  const visible = useContext(EcranVisible)
  const [replie, poser] = useState(false)
  const zones = useRef(new Set<HTMLElement>())
  useEffect(() => {
    if (!visible) return
    const touche = (e: KeyboardEvent) => {
      if (!e.altKey || e.ctrlKey || e.metaKey || e.shiftKey || e.key.toLowerCase() !== 'l') return
      if (![...zones.current].some((z) => !z.closest('[hidden]'))) return
      e.preventDefault()
      poser((r) => !r)
    }
    window.addEventListener('keydown', touche)
    return () => window.removeEventListener('keydown', touche)
  }, [visible])
  const inscrire = useCallback((zone: HTMLElement) => {
    zones.current.add(zone)
    return () => { zones.current.delete(zone) }
  }, [])
  const valeur = useMemo(() => ({ replie, poser, inscrire }), [replie, inscrire])
  return <RepliLire.Provider value={valeur}>{children}</RepliLire.Provider>
}

/**
 * LES DEUX ZONES D'UNE VUE, une seule fois pour les ecrans generes (Sections) et les ecrans faits main (web/src/ecrans/Ecran*.tsx, demande
 * d'un agent de greffe du 15/12/2026, conv-2576) : « À saisir », les champs a remplir dans la tuile sombre ; puis « À lire », chaque valeur
 * que l'agent ne change pas ici, dans une tuile grise (TuileLue) -- jamais un champ bloque, qui a l'air d'attendre une saisie
 * (web/src/regles.test.ts le tient). titre nomme la section pour les lecteurs d'ecran. nombre : combien de champs la zone porte.
 */
export function ZoneSaisir({ titre, nombre, requis, children }: {
  titre: string; nombre?: number; requis?: { faits: number; total: number }; children: ReactNode
}) {
  return (
    <div className="rig-eg-zone rig-eg-zone--saisir" role="group" aria-label={`${titre} : à saisir`}>
      <div className="rig-eg-zone__bande">
        <span className="rig-eg-zone__nom">À saisir</span>
        {nombre !== undefined && <span className="rig-eg-zone__detail">{pluriel(nombre, 'champ')}</span>}
        <i className="rig-eg-zone__trait" />
        {requis && requis.total > 0 && <RequisSection faits={requis.faits} total={requis.total} />}
      </div>
      <div className="rig-champs rig-eg-champs rig-eg-saisir">{children}</div>
    </div>
  )
}

/** Une section d'une vue en saisie qui n'a rien a remplir : elle le dit. */
export function RienASaisir() {
  return (
    <div className="rig-eg-zone__bande rig-eg-zone__bande--rien">
      <span className="rig-eg-zone__nom">À saisir</span><span className="rig-eg-zone__detail">rien dans cette section</span>
      <i className="rig-eg-zone__trait" />
    </div>
  )
}

type ProprietesZoneLire = { titre: string; enRouge?: boolean; children: ReactNode }

/** « À lire » : les tuiles d'une section. Elles se replient ensemble dans tout l'ecran (RepliLireEcran), sauf celles qui portent un rouge. */
export function ZoneLire(props: ProprietesZoneLire) {
  // Hors d'un ecran qui porte son repli (un ecran a une seule zone, un test), la zone porte le sien.
  return useContext(RepliLire) ? <ZoneLireDeLEcran {...props} /> : <RepliLireEcran><ZoneLireDeLEcran {...props} /></RepliLireEcran>
}

function ZoneLireDeLEcran({ titre, enRouge = false, children }: ProprietesZoneLire) {
  const repli = useContext(RepliLire)!
  // La zone s'inscrit pour qu'Alt+L sache si l'ecran en montre.
  const racine = useRef<HTMLDivElement | null>(null)
  const { inscrire } = repli
  useEffect(() => (racine.current ? inscrire(racine.current) : undefined), [inscrire])
  const replie = repli.replie && !enRouge
  return (
    <div className="rig-eg-zone rig-eg-zone--lire" role="group" aria-label={`${titre} : à lire`} ref={racine}>
      <div className="rig-eg-zone__bande">
        <span className="rig-eg-zone__nom">À lire</span>
        {/* Le bouton dit ce que montrent les tuiles : une zone gardee ouverte par un rouge, repli demande, est depliee et ne se replie pas. */}
        <button type="button" className="rig-eg-zone__replier" aria-expanded={!replie} disabled={repli.replie && enRouge}
                title={repli.replie && enRouge ? 'Une valeur en rouge garde ces tuiles visibles' : 'Alt+L : replier ou déplier « À lire »'}
                onClick={() => repli.poser(!repli.replie)}>
          {replie ? 'Déplier' : 'Replier'} <kbd>Alt</kbd><kbd>L</kbd>
        </button>
        <i className="rig-eg-zone__trait" />
      </div>
      <div className="rig-eg-lire" hidden={replie}>{children}</div>
    </div>
  )
}

/** Une valeur lue, en tuile : son libelle, puis sa valeur (le vide en « — ») ou ce que la section montre a sa place (children : une
 *  sous-liste, « non lu ») ; un rouge de l'ecrivain dessous. pleine : toute la largeur. */
export function TuileLue({ libelle, valeur = '', pleine = false, titre, erreur, children }: {
  libelle: string; valeur?: string | number; pleine?: boolean; titre?: string | undefined; erreur?: ReactNode; children?: ReactNode
}) {
  return (
    <div className={`rig-saisie-champ rig-eg-lu rig-eg-tuile${pleine ? ' rig-saisie-champ--pleine' : ''}${erreur ? ' rig-saisie-champ--erreur' : ''}`}
         title={titre}>
      <span className="rig-saisie-champ__libelle">{libelle}</span>
      {children ?? <span className="rig-eg-lu__valeur" aria-label={libelle}>{valeur === '' ? '—' : valeur}</span>}
      {erreur && <span className="rig-saisie-champ__erreur">{erreur}</span>}
    </div>
  )
}

type ProprietesSections = {
  sections: MarcheEcranVue[]; saisies: Saisies; changer: (cle: string, valeur: string) => void; lecture?: boolean
  fiche?: FicheVue | null
  /** Ce qui est en rouge (useErreurs) : un champ par sa cle, une section par son titre. */
  erreurs?: ErreursMontrees | undefined
  /** Le contenu des sections, sans leur cadre ni leur titre : l'appelant le pose dans ses blocs (FicheSommaire.tsx, FicheParLot.tsx). */
  sansCadre?: boolean
  /** Ce qui se montre avant les champs d'une section : les inscrits du dossier (InscritsDuDossier.tsx). */
  avant?: (s: MarcheEcranVue) => ReactNode
  /** Une Saisie : toutes ses sections en blocs teintes, deux par deux quand elles sont petites (FormeSaisie.tsx). */
  mosaique?: MosaiqueDeSaisie | undefined
}

/** LA MOSAÏQUE d'une Saisie (/draft du 29/12/2026, conv-3290, proposition 4) : le bloc actif et ce que chaque bloc porte de sa section. */
export interface MosaiqueDeSaisie {
  active: number; teintes: readonly Teinte[]; larges: readonly boolean[]
  /** L'agent entre dans un bloc : un clic, ou le curseur dans l'un de ses champs. */
  entrer: (rang: number) => void
  /** Ce qui se montre apres les champs d'une section : l'analyse des pieces d'un depot de comptes. */
  apres?: (s: MarcheEcranVue) => ReactNode
}

/** Ou en est une section dans une Saisie : faite (quelque chose de rempli, rien d'exige qui manque) et ce que l'agent en lit. */
export function etatDeSection(s: MarcheEcranVue, saisies: Saisies): { faite: boolean; reste: number; dit: string } {
  const { total, faits } = requisDeSection(s, saisies, null, false)
  const remplie = saisissable(s) && sectionFaite(s, saisies)
  if (total > 0) return { faite: remplie && faits === total, reste: total - faits, dit: faits === 0 ? `${total} requis` : `${faits} / ${total}` }
  // Obligatoire sans champ exige : l'un de ses champs, au choix.
  const attendue = !!s.obligatoire && saisissable(s) && !remplie
  return { faite: remplie, reste: attendue ? 1 : 0, dit: attendue ? 'requis' : '' }
}

/** La consigne d'un bloc : deux lignes, puis la suite a la demande -- certaines font plusieurs paragraphes. */
function ConsigneRepliee({ texte }: { texte: string }) {
  const [entiere, poser] = useState(false)
  if (!texte) return null
  const longue = texte.length > 150
  return (
    <div className="rig-bloc__aide">
      <p className={`rig-bloc__consigne${longue && !entiere ? ' rig-bloc__consigne--courte' : ''}`}>{texte}</p>
      {longue && <button type="button" className="rig-bloc__suite" aria-expanded={entiere} onClick={() => poser(!entiere)}>{entiere ? 'Réduire' : 'Lire la suite'}</button>}
    </div>
  )
}

/**
 * Les sections d'une fiche : en formulaire (saisies), ou en lecture (lecture = vrai). Avec la fiche LUE (fiche) : chaque
 * champ porte sa valeur de la base ; seuls ceux que l'ecrivain sait enregistrer se saisissent ; un champ absent de la
 * fiche le dit (NON_LU). Sans fiche (ligne d'exemple) : les champs vides, comme avant.
 * « À SAISIR / À LIRE » (/draft du 11/12/2026, conv-2477 : Raphael a choisi la proposition 3 du tour 3, pour toutes les vues de saisie et
 * de lecture) : chaque section se coupe en deux. D'abord « À saisir » : les champs a remplir dans une tuile sombre, habillee comme le menu
 * de gauche (jetons --rig-rail-*), et l'anneau de ses champs requis. Puis « À lire » : chaque valeur lue (champ que l'ecrivain n'enregistre
 * pas, sous-liste, fiche en lecture seule) dans une tuile grise ; « Replier » ou Alt+L les cache dans toutes les sections de l'ECRAN
 * (RepliLireEcran), sauf une qui porte un rouge : son bouton le dit (« Replier », deplie, inactif). Une section qui ne se saisit pas le dit
 * (« rien dans cette section ») ; une vue en lecture n'a que « À lire ».
 * Maquette : D:\AutoWinOS\.autowin-tmp\conv-2477\generer3.mjs (v3) ; preuve : SaisirLire.test.tsx.
 * fix-ok: relecture du 11/12/2026 (run judge-implemente-3-saisir-lire-toutes-mxj6q9dg) -- deux blocs de Sections (mode « par lot ») avaient
 * chacun leur repli : apres « Replier » dans l'un, Alt+L repliait l'un et depliait l'autre (SaisirLire.test.tsx, « le repli de « À lire »
 * vaut pour toute la vue », rouge sans un repli partage). fix-ok: relecture suivante (run judge-1-corrige-defaut-majeur-fiche-mxj8gqig) --
 * repli demande, le bouton d'une zone gardee ouverte par un rouge disait « Déplier » (SaisirLire.test.tsx, « le bouton de « À lire » dit ce
 * que montrent ses tuiles », rouge sans le libelle suivant l'etat montre).
 * LES REGLES D'AFFICHAGE DE LA FICHE RIG v2 (descripteur : visibleSi, bloqueSi, exclut) se jouent sur la valeur COURANTE de la
 * case qui commande (saisie, sinon lue) : un champ visibleSi ne se montre que case cochee, et se vide quand elle se decoche (en
 * chaine : ce qu'il commande se vide aussi) ; un champ bloqueSi, case cochee, se montre sans se saisir ; une case exclut, cochee,
 * decoche au clic celles qu'elle nomme. PROC_GTABREF, un etat de PC (OPE_AFFICHE_SQLBASE_PC_ETAT.cs:89-108, :116-119, :135-156).
 * fix-ok: controle final du lot 14 (27/11/2026, 5e reprise) -- cocher « Clôture » laissait « Ouverture » cochee a l'ecran
 * (capture lot14-captures-reprise5\08) : aucune regle d'exclusion n'atteignait la grille ; test « cocher « Clôture » décoche
 * « Ouverture » au clic » rouge sans elle. fix-ok: controle final du lot 14 (27/11/2026, 4e reprise) -- « Résolution
 * du plan », « Code clôture » et « À sauver » s'affichaient toujours et se saisissaient, quand la V2 les masque ou les bloque :
 * aucune regle d'affichage n'atteignait la grille (test « Sections : les regles d'affichage de la fiche RIG v2 », rouge sans elles).
 */
export function Sections(props: ProprietesSections) {
  // Hors d'un ecran qui porte son repli (un test, une vue isolee), ces Sections portent le leur, commun a leurs zones.
  return useContext(RepliLire) ? <SectionsDeLEcran {...props} /> : <RepliLireEcran><SectionsDeLEcran {...props} /></RepliLireEcran>
}

/** Les sections d'une forme qui n'a pas de parcours (operation, ligne de referentiel, etapes communes d'un lot, fiche sous une ligne), en blocs
 *  teintes : ceux de la Saisie, sans bloc choisi ni liste a gauche. */
export function SectionsEnBlocs(props: Omit<ProprietesSections, 'mosaique' | 'sansCadre'>) {
  return props.sections.length > 0 && <div className="rig-eg-sections"><Sections {...props} /></div>
}

/** Un groupe seul, en pleine largeur : le numero d'une operation, une question a confirmer, la zone ou coller une liste. */
export function BlocDeChamps({ titre, children }: { titre: string; children: ReactNode }) {
  return <div className="rig-eg-sections"><Mosaique><Bloc titre={titre} teinte={famillesDe([titre])[0]!.teinte} large>{children}</Bloc></Mosaique></div>
}

function SectionsDeLEcran({ sections, saisies, changer, lecture = false, fiche = null, erreurs = {}, sansCadre = false, avant, mosaique }: ProprietesSections) {
  const choix = useContext(ChoixDuDossier)
  // Une section en erreur (obligatoire, aucun champ rempli) : son cadre en rouge, son message sous le titre.
  const classeSection = (s: MarcheEcranVue) => `rig-eg-section${erreurs[s.titre] ? ' rig-eg-section--erreur' : ''}`
  const bloc = (m: MosaiqueDeSaisie, s: MarcheEcranVue, i: number) => {
    // En lecture, rien n'est exige : ni rang, ni compte. Avec une fiche lue, ce qui est deja rempli dans la base compte.
    const lus = lecture || fiche ? requisDeSection(s, saisies, fiche, lecture) : null
    const { faite, dit } = lus ? { faite: lus.total > 0 && lus.faits === lus.total, dit: lus.total > 0 ? `${lus.faits} / ${lus.total}` : '' } : etatDeSection(s, saisies)
    return (
      <Bloc key={s.titre} titre={s.titre} teinte={m.teintes[i]!} rang={lecture ? undefined : i} faite={faite} compte={dit} large={m.larges[i]} actif={m.active === i}
            enErreur={!!erreurs[s.titre]} entrer={m.entrer} classe={classeSection(s)}>
        {corps(s)}{m.apres?.(s)}
      </Bloc>
    )
  }
  const erreurSection = (s: MarcheEcranVue) => erreurs[s.titre] ? <p className="rig-eg-section__erreur">{erreurs[s.titre]}</p> : null
  // Une case cochee decoche celles qu'elle exclut (si elles le sont) ; une case decochee vide les champs qu'elle montre, et
  // ceux qu'ils montrent a leur tour (une fois chacun) : decochee par exclusion, « Ouverture » vide aussi ce qu'elle montre.
  const changerSuivi = (s: MarcheEcranVue, libelle: string, valeur: string, vus = new Set<string>()) => {
    vus.add(libelle)
    changer(cleChamp(s.titre, libelle), valeur)
    if (valeur === 'oui') {
      for (const e of s.champs.find((x) => x.libelle === libelle)?.exclut ?? [])
        if (!vus.has(e) && courante(s, e, saisies, fiche) === 'oui') changerSuivi(s, e, '', vus)
      return
    }
    for (const d of s.champs) if (d.visibleSi === libelle && !vus.has(d.libelle)) changerSuivi(s, d.libelle, '', vus)
  }
  const tuile = (c: ChampEcranVue, cle: string, valeur: ReactNode) => (
    <TuileLue key={c.libelle} libelle={c.libelle} pleine={c.type === 'Tableau' || c.type === 'Zone' || c.type === 'ListeEditable'} erreur={erreurs[cle]}>{valeur}</TuileLue>
  )
  // Un code lu se dit a son libelle, comme dans l'apercu (Resultats.tsx).
  const lireChamp = (c: ChampEcranVue, lu: ChampFicheVue) => {
    const code = choix?.listes[lu.listeDeCodes ?? c.listeDeCodes ?? '']?.find((x) => x.code === lu.valeur)
    return code ? direCode(code) : lue(c, lu.valeur)
  }
  // Le partage d'une section : ses champs a saisir, ses valeurs a lire.
  const partager = (s: MarcheEcranVue) => {
    const champs: ReactNode[] = []
    const valeurs: ReactNode[] = []
    let lireEnRouge = false
    for (const c of s.champs) {
      if (masque(s, c, saisies, fiche)) continue
      const cle = cleChamp(s.titre, c.libelle)
      // Une liste qui ne se remplit que par les inscrits du dossier, encore vide : ils sont montres au-dessus (InscritsDuDossier.tsx).
      if (listeSansObjet(c, courante(s, c.libelle, saisies, fiche), choix) && !erreurs[cle]) continue
      const lu = champLu(fiche, s.titre, c.libelle)
      if (!aSaisir(s, c, fiche, lecture)) {
        lireEnRouge ||= !!erreurs[cle]
        valeurs.push(tuile(c, cle, !fiche
          ? (c.type === 'Tableau' ? <div className="rig-eg-tableau" role="note">Liste lue avec l’objet dans la base du greffe.</div>
            : <span className="rig-eg-lu__valeur" aria-label={c.libelle}>—</span>)
          : !lu ? <span className="rig-eg-non-lu">{NON_LU}</span>
            : c.type === 'Tableau'
              ? <TableauLu champ={lu} choix={lu.choix && !lecture
                  ? { valeur: courante(s, lu.choix, saisies, fiche), choisir: (v) => changerSuivi(s, lu.choix!, v) } : undefined} />
              // Le champ qu'une ligne cochee remplit (ChampFicheVue.choix, lot 48) : il se lit, il ne se tape pas.
              : c.type === 'ListeEditable' ? <TableauLu champ={listeLue(c, lu, choix?.listes)} />
              : choisiPar(s, c, fiche) && !lecture && lu.modifiable
                ? <span className="rig-eg-lu__valeur" aria-label={c.libelle}>
                    {courante(s, c.libelle, saisies, fiche) || `— (cochez une ligne de « ${choisiPar(s, c, fiche)!.libelle} »)`}
                  </span>
                : <span className="rig-eg-lu__valeur" aria-label={c.libelle}>{lireChamp(c, lu)}</span>))
        continue
      }
      // Une commune que suit le code postal de sa section : la liste postale du composant commun (TRA-023, SaisieAdresse.tsx).
      const cp = c.type === 'Texte' ? codePostalDuChamp(s.champs.map((x) => x.libelle), c.libelle) : null
      if (cp) {
        const pays = s.champs.some((x) => x.libelle === 'Pays') ? courante(s, 'Pays', saisies, fiche) : undefined
        champs.push(<ChampCommune key={c.libelle} libelle={c.libelle} requis={!!c.obligatoire} lecture={bloque(s, c, saisies, fiche)} erreur={erreurs[cle]}
                                  codePostal={courante(s, cp, saisies, fiche)} pays={pays} valeur={courante(s, c.libelle, saisies, fiche)}
                                  changer={(v) => changerSuivi(s, c.libelle, v)}
                                  choisir={(commune, codePostal) => { changerSuivi(s, c.libelle, commune); changerSuivi(s, cp, codePostal) }} />)
        continue
      }
      champs.push(<ChampSaisie key={c.libelle} champ={lu?.listeDeCodes ? { ...c, listeDeCodes: lu.listeDeCodes } : c} valeur={courante(s, c.libelle, saisies, fiche)} lecture={bloque(s, c, saisies, fiche)}
                               erreur={erreurs[cle]} changer={(v) => changerSuivi(s, c.libelle, v)} />)
    }
    return { champs, valeurs, lireEnRouge }
  }
  const corps = (s: MarcheEcranVue) => {
    const { champs, valeurs, lireEnRouge } = partager(s)
    return <>
      <ConsigneRepliee texte={s.consigne} />
      {erreurSection(s)}
      {avant?.(s)}
      {champs.length > 0 && (
        <ZoneSaisir titre={s.titre} nombre={champs.length} requis={requisDeSection(s, saisies, fiche, lecture)}>{champs}</ZoneSaisir>
      )}
      {champs.length === 0 && !lecture && valeurs.length > 0 && <RienASaisir />}
      {valeurs.length > 0 && <ZoneLire titre={s.titre} enRouge={lireEnRouge}>{valeurs}</ZoneLire>}
    </>
  }
  if (sansCadre) return <>{sections.map((s) => <Fragment key={s.titre}>{corps(s)}</Fragment>)}</>
  // Sans parcours (operation, ligne de referentiel, fiche sous une ligne) : les memes blocs, sans bloc choisi.
  const m = mosaique ?? { active: -1, entrer: () => undefined, teintes: famillesDe(sections.map((s) => s.titre)).map((f) => f.teinte), larges: blocsLarges(sections.map(tailleDeSection)) }
  return <Mosaique>{sections.map((s, i) => bloc(m, s, i))}</Mosaique>
}

/** Le texte d'une ligne pour la recherche : nom, precisions, groupe et cellules. */
export const texteLigne = (l: LigneEcranVue) => [l.nom, l.precisions, l.groupe, ...(l.valeurs ?? [])].join(' ')

/** Un montant ou un nombre lu dans une cellule (« 180.00 », « 1 234,50 ») ; NaN s'il n'y en a pas. */
export function nombreDe(texte: string | undefined): number {
  if (texte === undefined || texte.trim() === '') return Number.NaN
  return Number(texte.replace(/[\s  €]/g, '').replace(',', '.'))
}

/** Une ligne passe-t-elle les criteres remplis ? Chaque critere rempli doit se lire dans la ligne (sans casse ni accents). */
export function passeCriteres(l: LigneEcranVue, criteres: Saisies): boolean {
  const texte = normaliser(texteLigne(l))
  return Object.values(criteres).every((v) => v.trim() === '' || texte.includes(normaliser(v.trim())))
}

/** Le second mot d'un filtre a deux bornes, par le premier : « Date du » et « Date au », « Montant entre » et « Montant et ». */
const BORNES: Record<string, string> = { du: 'au', entre: 'et', minimum: 'maximum', 'début': 'fin' }

/** Les filtres d'un ecran, deux bornes qui se suivent en une seule ligne. */
export function enPaires(criteres: readonly string[]): (readonly [string] | readonly [string, string])[] {
  const lignes: (readonly [string] | readonly [string, string])[] = []
  for (let i = 0; i < criteres.length; i++) {
    const c = criteres[i]!, suivant = criteres[i + 1], dernier = c.lastIndexOf(' ')
    const fin = BORNES[c.slice(dernier + 1)]
    if (dernier > 0 && fin !== undefined && suivant === `${c.slice(0, dernier)} ${fin}`) { lignes.push([c, suivant]); i++ } else lignes.push([c])
  }
  return lignes
}

/** Le panneau des criteres de la fiche RIG v2 (aside.rig-criteres), que la liste moderne range dans sa barre. */
export function PanneauCriteres({ d, criteres, changer, effacer, children }: {
  d: DescripteurEcranVue; criteres: Saisies; changer: (critere: string, valeur: string) => void; effacer: () => void
  children?: ReactNode
}) {
  const champ = (c: string, montre = c) => (
    <label key={c} className="rig-saisie-champ">
      <span className="rig-saisie-champ__libelle">{montre}</span>
      <input className="rig-saisie-champ__saisie" aria-label={c} value={criteres[c] ?? ''} onChange={(e) => changer(c, e.target.value)} />
    </label>
  )
  return (
    <aside className="rig-criteres rig-panneau" aria-label={`Filtres — ${d.titre}`}>
      <Intitule className="rig-kicker">Filtres</Intitule>
      {enPaires(d.criteres).map(([c, fin]) => (fin === undefined ? champ(c)
        : <div key={c} className="rig-criteres__paire">{champ(c)}{champ(fin, fin.slice(fin.lastIndexOf(' ') + 1))}</div>))}
      {children}
      <div className="rig-criteres__actions">
        <button type="button" className="rig-bouton rig-bouton--plat" onClick={effacer}>Effacer</button>
      </div>
    </aside>
  )
}

/** Ce qu'une table de lignes sait faire en plus de lister : cocher, deplier, ouvrir. */
export interface ProprietesTableLignes {
  d: DescripteurEcranVue
  vue: VueLignesEcran | null
  /** Les lignes a montrer (deja filtrees). */
  lignes: LigneTenue[]
  /** Toutes les lignes de l'ecran : pour dire « aucune ligne » ou « rien ne correspond ». */
  total: number
  /** Les cases a cocher (File, Audience, Operation) ; absent, pas de case. Sans « toutes », une seule ligne se choisit
   * (Operation sur UN objet) : pas de case « Tout cocher ». « cochable » : une ligne qu'au moins un geste vise (File, gesteVaut) ;
   * absent, les lignes a faire et en cours. */
  cases?: {
    cochees: ReadonlySet<number>; basculer: (i: number) => void; toutes?: ((cocher: boolean) => void) | undefined
    cochable?: ((l: LigneTenue) => boolean) | undefined
    /** Cocher cette ligne et les suivantes qui vont avec elle (File, cocherSuivantesDeMeme) ; absent, une a la fois. */
    avecSuivantes?: ((i: number) => void) | undefined
    /** Les lignes que « Tout cocher » prend, parmi les cochables (File, etatsToutCocher) ; absent, toutes. */
    enTout?: ((l: LigneTenue) => boolean) | undefined
  } | undefined
  /** Ce qui se saisit sur la ligne meme (File, saisiesDeLigne) : une colonne par champ. `valeur` : null, la ligne n'a pas ce champ. */
  saisies?: {
    champs: ChampEcranVue[]; valeur: (l: LigneTenue, champ: ChampEcranVue) => string | null
    changer: (l: LigneTenue, champ: ChampEcranVue, valeur: string) => void
  } | undefined
  /** Le detail d'une ligne depliee (chevron) ; absent, pas de chevron. */
  detail?: ((l: LigneTenue) => ReactNode) | undefined
  /** Clic sur la ligne : montrer sa fiche (Fiche, Consultation), rouvrir son document (Saisie). Absent : le clic deplie son detail, sinon
   * coche sa case (voir TableLignes, « le clic sur la rangee »). */
  ouvrir?: ((l: LigneTenue) => void) | undefined
  /** Les lignes que `ouvrir` sait ouvrir (File : celles qui nomment leur dossier) ; absent, toutes. Les autres font ce que fait leur chevron. */
  ouvrable?: ((l: LigneTenue) => boolean) | undefined
  /** La ligne dont l'ouverture attend une reponse (File : son dossier se cherche par SIREN) : une roue apres son nom, aria-busy. */
  occupee?: ((l: LigneTenue) => boolean) | undefined
  /** Double-clic : la fiche entiere. */
  ouvrirEntiere?: ((l: LigneTenue) => void) | undefined
  /** La liste au clavier, une fois le curseur dessus (un clic l'y met) : fleches, Entree, et Echap tant qu'une fiche est montree. */
  clavier?: { parcourir: (sens: 1 | -1) => void; valider: () => void; fermer?: (() => void) | undefined } | undefined
  /** La ligne dont la fiche est montree. */
  ouverte?: number | null | undefined
  /** Les actions du menu « … » de la ligne. */
  actions?: ((l: LigneTenue) => ActionLigne[]) | undefined
  /** Ce qu'un geste refuse a rendu sur une ligne (erreursDeLignes, par cleLigne) ; il passe devant celle de la lecture (l.erreur). */
  erreurs?: Erreurs | undefined
  /** Ce que dit la liste sans ligne, une fois lue (useRienPourLeDossier) ; absent, son message habituel. */
  rien?: ReactNode
  /** Les vraies colonnes du descripteur (ResultatsEnColonnes.tsx, useColonnes) a la place de l'identite ; absent, l'identite et ses precisions. */
  colonnes?: { nombre: number; entetes: ReactNode; cellules: (l: LigneTenue) => ReactNode } | undefined
}

/** Ce que l'agent doit corriger sur une ligne : le refus d'un geste, sinon l'erreur lue avec elle (LigneLue.Erreur). */
const erreurDeLigne = (l: LigneTenue, erreurs: Erreurs) => erreurs[cleLigne(l)] ?? l.erreur ?? null

/**
 * La table des lignes d'un ecran genere : identite (nom, precisions, puis la procedure ou le groupe quand l'ecran en reunit plusieurs) et
 * etat. Une ligne EN ERREUR (lue avec son erreur, ou refusee par un geste) est rouge, son message sur une rangee dessous ; lue en erreur,
 * elle ne se coche pas (CanSignature de RIG v2). L'etat a la largeur de son contenu (rig-eg-ajuste), l'identite prend le reste
 * (rig-eg-lignes, wwwroot/rig-ecrans-generes.css). Deux colonnes se lisent sans titre : l'en-tete n'est montre que s'il porte « Tout cocher ».
 */
export function TableLignes({ d, vue, lignes, total, cases, saisies, detail, ouvrir, ouvrable, occupee, ouvrirEntiere, clavier, ouverte, actions, erreurs = {}, rien, colonnes }: ProprietesTableLignes) {
  const [depliees, poserDepliees] = useState<ReadonlySet<number>>(() => new Set())
  const avecGroupe = d.groupes.length > 1
  const nbColonnes = (cases ? 1 : 0) + (detail ? 1 : 0) + 1 + (colonnes?.nombre ?? 1) + (saisies?.champs.length ?? 0) + (actions ? 1 : 0)
  const cochable = cases?.cochable ?? ((l: LigneTenue) => !figee(l.etat) && !l.erreur)
  const cochables = cases ? lignes.filter((l) => cochable(l) && (cases.enTout?.(l) ?? true)) : []
  const toutesCochees = cases !== undefined && cochables.length > 0 && cochables.every((l) => cases.cochees.has(l.i))
  const basculerDepliee = (i: number) => poserDepliees((avant) => {
    const apres = new Set(avant)
    if (!apres.delete(i)) apres.add(i)
    return apres
  })
  // LE CLIC SUR LA RANGEE (conv-3050, 21/12/2026 ; ClicLigne.test.tsx) : `ouvrir` d'abord (Fiche, Consultation, Saisie ; File, sur le
  // dossier de la ligne qui le nomme) ; sinon ce que fait son chevron, deplier son detail (File, Audience, Operation) ; sans detail, cocher
  // sa case (formes par lot). Une rangee qu'aucun ne vise est inerte. fix-ok: cause lue -- seul `ouvrir` etait branche, que File, Audience,
  // Operation et les formes par lot ne passaient pas : la main et le voile du survol (.rig-table tbody tr, rig-accueil.css) promettaient un
  // clic qui ne faisait rien.
  const clicDe = (l: LigneTenue): (() => void) | undefined =>
    ouvrir && (ouvrable?.(l) ?? true) ? () => ouvrir(l)
      : detail ? () => basculerDepliee(l.i)
        : cases && cochable(l) ? () => cases.basculer(l.i)
          : undefined
  const aucuneLigne = `Aucune ligne dans la base du greffe${vue?.greffe ? ` ${vue.greffe}` : ''}.`
  const videTable = (
    <tr>
      <td colSpan={nbColonnes} className="rig-table__vide">
        {vue === null ? <EnCours>Lecture des lignes…</EnCours> : rien ?? (total === 0 ? aucuneLigne : 'Rien ne correspond à la recherche.')}
      </td>
    </tr>
  )
  const rangee = (l: LigneTenue) => {
    const etat = etatDe(d, l)
    const ouverteIci = depliees.has(l.i)
    const erreur = erreurDeLigne(l, erreurs)
    // « BANDE JAUNE · SIREN 984 398 883 » : le nom seul est en gras, ses numeros se lisent avec les precisions.
    const [nom = '', ...numeros] = l.nom.split(' · ')
    const clic = clicDe(l)
    const attend = occupee?.(l) ?? false
    const classes = [clic ? 'rig-eg-ligne--ouvrable' : ouvrirEntiere ? '' : 'rig-table__ligne--inerte',
                     ouverte === l.i ? 'rig-eg-ligne--ouverte' : '', erreur ? 'rig-eg-ligne--erreur' : '', attend ? 'rig-eg-ligne--occupee' : '']
    return [
      <tr key={l.i} className={classes.join(' ').trim() || undefined} tabIndex={erreur ? -1 : undefined}
          aria-current={ouverte === l.i ? 'true' : undefined} aria-busy={attend ? 'true' : undefined}
          onClick={clic ? (e) => { if (e.detail < 2) clic() } : undefined} onDoubleClick={ouvrirEntiere ? () => ouvrirEntiere(l) : undefined}>
        {cases && (
          <td className="rig-eg-case-cellule" onClick={(e) => e.stopPropagation()}>
            <input type="checkbox" aria-label={`Cocher ${l.nom}`} checked={cases.cochees.has(l.i)} disabled={!cochable(l)}
                   title={cochable(l) ? undefined : l.erreur ? `À corriger : ${l.erreur}` : `Ligne figée (${etat?.libelle ?? l.etat}) : aucun geste`}
                   // Ctrl enfonce, elle seule ; sinon, les suivantes que la file coche avec elle (cocherSuivantesDeMeme).
                   onChange={(e) => ((e.nativeEvent as MouseEvent).ctrlKey || cases.cochees.has(l.i) || !cases.avecSuivantes ? cases.basculer : cases.avecSuivantes)(l.i)} />
          </td>
        )}
        {detail && <CelluleChevron ouverte={ouverteIci} basculer={() => basculerDepliee(l.i)} />}
        {colonnes ? colonnes.cellules(l) : <CelluleIdentite nom={nom} objet={[...numeros, l.precisions, avecGroupe ? l.groupe : ''].filter((t) => t !== '').join(' · ')}
                         apres={<>{avecGroupe && enExemple(vue, l) && <Exemple />}{attend && <EnCours>Ouverture du dossier…</EnCours>}</>}
                         titre={`${l.nom} — ${l.precisions}`} />}
        {saisies?.champs.map((c) => {
          const valeur = saisies.valeur(l, c)
          const cochee = cases?.cochees.has(l.i) ?? false
          return (
            <td key={c.libelle} className="rig-eg-ajuste rig-eg-saisie-ligne" onClick={(e) => e.stopPropagation()} title={valeur === null || cochee ? undefined : 'Cochez la ligne pour la modifier'}>
              {valeur !== null && <ChampSaisie champ={l.choix?.[c.libelle] ? { ...c, options: l.choix[c.libelle]! } : c} valeur={valeur} lecture={!cochee} compact changer={(v) => saisies.changer(l, c, v)} />}
            </td>
          )
        })}
        <td className="rig-eg-ajuste"><PointEtat teinte={teinteEtat(etat)}>{etat?.libelle ?? l.etat}</PointEtat></td>
        {actions && <td className="rig-lm-cellule-menu"><MenuLigne actions={actions(l)} libelle={`Actions — ${l.nom}`} /></td>}
      </tr>,
      erreur
        ? <tr key={`${l.i}-erreur`} className="rig-eg-ligne-erreur"><td colSpan={nbColonnes}><span className="rig-eg-ligne__erreur">{erreur}</span></td></tr>
        : null,
      detail && ouverteIci ? <tr key={`${l.i}-detail`} className="rig-eg-detail"><td colSpan={nbColonnes}>{detail(l)}</td></tr> : null,
    ]
  }
  const auClavier = clavier && ((e: ToucheReact<HTMLDivElement>) => {
    if (e.key === 'ArrowDown' || e.key === 'ArrowUp') clavier.parcourir(e.key === 'ArrowDown' ? 1 : -1)
    else if (e.key === 'Enter') clavier.valider()
    else if (e.key === 'Escape' && clavier.fermer) clavier.fermer()
    else return
    e.preventDefault()
  })
  return (
    <div className="rig-table-cadre" tabIndex={clavier ? 0 : undefined} onKeyDown={auClavier}>
      <table className={`rig-table rig-lm-table rig-eg-table ${colonnes ? 'rig-eg-colonnes' : 'rig-eg-lignes'}${cases ? '' : ' rig-lm-table--sans-titres'}`}>
        <colgroup>
          {cases && <col style={{ width: '34px' }} />}
          {detail && <col style={{ width: '30px' }} />}
          {colonnes ? <col span={colonnes.nombre} /> : <col />}
          {saisies?.champs.map((c) => <col key={c.libelle} />)}
          <col />
          {actions && <col style={{ width: '40px' }} />}
        </colgroup>
        <thead>
          <tr>
            {cases && (
              <th className="rig-eg-case-cellule">
                {cases.toutes && (
                  <CaseToutCocher toutes={toutesCochees} partielle={!toutesCochees && lignes.some((l) => cases.cochees.has(l.i))}
                                  desactive={cochables.length === 0} cocher={cases.toutes} />
                )}
              </th>
            )}
            {detail && <th aria-label="Déplier" />}
            {colonnes ? colonnes.entetes : <th>{d.sujet.charAt(0).toUpperCase() + d.sujet.slice(1)}</th>}
            {saisies?.champs.map((c) => <th key={c.libelle} className="rig-eg-ajuste">{c.libelle}</th>)}
            <th className="rig-eg-ajuste">État</th>
            {actions && <th aria-label="Actions" />}
          </tr>
        </thead>
        <tbody>
          {lignes.flatMap(rangee)}
          {lignes.length === 0 && videTable}
        </tbody>
      </table>
    </div>
  )
}

/** Une ligne de la base sans identifiant : rien ne la designe d'un demarrage a l'autre. Sa cle ne vaut que pour cette page, si bien qu'une
 *  saisie gardee ne peut pas viser la ligne qui aurait pris son rang. */
const CettePage = crypto.randomUUID()

/**
 * La cle de chaque ligne, par son rang (l.i), stable d'un demarrage a l'autre : son groupe et son identifiant (cleLigne) ; deux lignes du meme
 * objet (une instance deux fois au role) se distinguent par leur ordre ; une ligne d'exemple, qui ne change pas, par son rang.
 */
export function clesDesLignes(vue: VueLignesEcran | null, lignes: readonly LigneTenue[]): ReadonlyMap<number, string> {
  const vues = new Map<string, number>()
  const exemple = (l: LigneTenue) => vue === null || vue.mode === 'exemple' || vue.mode === 'erreur' || vue.exemples.includes(l.groupe)
  return new Map(lignes.map((l) => {
    const cle = l.id ? cleLigne(l) : `rang ${l.i}${exemple(l) ? '' : ` ${CettePage}`}`
    const deja = vues.get(cle) ?? 0
    vues.set(cle, deja + 1)
    return [l.i, deja === 0 ? cle : `${cle}\u0000${deja}`]
  }))
}

/** L'objet que designe une cle de clesDesLignes ; null : une ligne sans identifiant. */
export function objetDeCle(cle: string): { groupe: string; id: string } | null {
  const [groupe = '', id] = cle.split('\u0000')
  return id ? { groupe, id } : null
}

/**
 * CE QUI EST PARTI ET N'A PAS REPONDU (plan-faba250a, lot 3) : une ligne ecrite ne se rejoue jamais, or le programme peut se fermer entre l'envoi et
 * la reponse. Chaque cle est notee AVANT l'envoi (partir) et retiree a la reponse (revenir) ; celles que l'ouverture precedente a laissees sont
 * `interrompues` : la forme ne les renvoie pas d'elle-meme et demande a l'agent de verifier (EnvoiInterrompu). `cle` : ou les garder.
 */
export function useEnvois(cle: string): {
  interrompues: readonly string[]; partir: (cles: readonly string[]) => void; revenir: (cles: readonly string[]) => void
  /** Le serveur n'a pas repondu (resultatInconnu) : elles ont pu etre ecrites, et deviennent `interrompues`. */
  douter: (cles: readonly string[]) => void
} {
  const [parties, poser] = useRepere<readonly string[]>(cle, [])
  const deCettePage = useRef(new Set<string>())
  const deposerAussitot = useDepotImmediat()
  return {
    interrompues: parties.filter((c) => !deCettePage.current.has(c)),
    partir: (cles) => {
      for (const c of cles) deCettePage.current.add(c)
      deposerAussitot()
      poser((avant) => [...new Set([...avant, ...cles])])
    },
    revenir: (cles) => {
      poser((avant) => (avant.some((c) => cles.includes(c)) ? avant.filter((c) => !cles.includes(c)) : avant))
      for (const c of cles) deCettePage.current.delete(c)
    },
    douter: (cles) => {
      for (const c of cles) deCettePage.current.delete(c)
      poser((avant) => [...avant])
    },
  }
}

/** Ce que l'agent doit verifier avant de renvoyer : parti sans reponse (RIG ferme pendant l'envoi, serveur muet). `renvoyer` : elles repartiront au prochain geste. */
export function EnvoiInterrompu({ noms, geste, renvoyer }: { noms: readonly string[]; geste: string; renvoyer: () => void }) {
  if (noms.length === 0) return null
  return (
    <div className="rig-eg-annonce" role="alert">
      <span className="rig-etat rig-etat--attente">À vérifier</span>{' '}
      Envoi resté sans réponse : {noms.join(', ')}. Vérifiez si c’est écrit : rien ne repart sans vous.{' '}
      <button type="button" className="rig-lm-outil" onClick={renvoyer}>{geste}</button>
    </div>
  )
}

/** Le suivi des lignes d'un geste : parties, puis revenues (ecrites : elles se decochent aussitot ; refusees : elles restent cochees). */
export interface SuiviEnvoi { partir: (lignes: readonly LigneTenue[]) => void; revenir: (lignes: readonly LigneTenue[], ecrites: boolean) => void }

/**
 * Les lignes cochees d'une forme (File, Audience, Operation, et les formes par lot), resserrees sur les lignes AFFICHEES, comme
 * useSelectionListe (composants/ListeModerne.tsx) : cocher puis filtrer ne laisse jamais une ligne masquee dans la selection, et elle ne
 * revient pas cochee quand le filtre s'enleve (plan-d19f5870, lot 2).
 *
 * Elles se gardent sous `cle`, par leur objet et non leur rang (plan-faba250a, lot 3). A la reouverture, elles attendent que la recherche soit
 * `etablie` ; une ligne qui n'y est plus, ou qui ne se coche plus, est decochee et DITE (`reprise`, a montrer dans l'ecran) ; une ligne partie sans
 * reponse attend que l'agent la recoche. `commence` faux : cocher ne commence pas une saisie (des lignes a ajouter ou a copier). `enTout` : les
 * lignes que « Tout cocher » prend ; les autres cochables se cochent une a une.
 */
export function useCocheesVisibles(cle: string, { vue, lignes }: Pick<LignesTenues, 'vue' | 'lignes'>, visibles: readonly LigneTenue[], etablie: boolean,
                                   { cochable = (l) => !figee(l.etat) && !l.erreur, enTout = () => true, commence = true }:
                                   { cochable?: (l: LigneTenue) => boolean; enTout?: (l: LigneTenue) => boolean; commence?: boolean } = {}) {
  const [tenues, poser] = useBrouillon<ReadonlySet<string>>(cle, new Set(), { commence: () => commence })
  const envois = useEnvois(`${cle} : envoi`)
  const finir = useFinDeSaisie()
  const cles = clesDesLignes(vue, lignes)
  const cleDe = (l: LigneTenue) => cles.get(l.i) ?? ''
  // Cochees a l'ouverture precedente, tant que la liste n'a pas dit si elles y sont encore ; null ensuite.
  const revenues = useRef<ReadonlySet<string> | null>(tenues.size > 0 ? tenues : null)
  const [perdues, poserPerdues] = useState(0)
  const montrees = new Set(visibles.filter(cochable).map(cleDe))
  const restantes = [...tenues].filter((c) => montrees.has(c))
  useEffect(() => {
    if (revenues.current && !etablie) return
    if (restantes.length !== tenues.size) {
      if (revenues.current) poserPerdues([...revenues.current].filter((c) => tenues.has(c) && !montrees.has(c)).length)
      poser(new Set(restantes))
    }
    revenues.current = null
  })
  const deLaTable = visibles.filter((l) => tenues.has(cleDe(l)) && montrees.has(cleDe(l)))
  const interrompues = deLaTable.filter((l) => envois.interrompues.includes(cleDe(l)))
  const choisies = deLaTable.filter((l) => !interrompues.includes(l))
  const changer = (maj: (avant: Set<string>) => ReadonlySet<string>) => { poserPerdues(0); poser((avant) => maj(new Set(avant))) }
  return {
    choisies,
    /** Leurs rangs, pour TableLignes. */
    cochees: new Set(choisies.map((l) => l.i)) as ReadonlySet<number>,
    cochable, enTout, cleDe,
    /** Coche ou decoche la ligne de rang i ; `seule` : les autres se decochent. */
    basculer: (i: number, seule = false) => {
      const c = cles.get(i)
      if (c === undefined) return
      const interrompue = envois.interrompues.includes(c)
      if (interrompue) envois.revenir([c])
      changer((avant) => {
        const apres = seule ? new Set<string>() : avant
        if (interrompue || !apres.delete(c)) apres.add(c)
        return apres
      })
    },
    /** « Tout cocher » : ces lignes, ou aucune. */
    toutes: (cocher: boolean, parmi: readonly LigneTenue[] = visibles) => changer(() => new Set(cocher ? parmi.filter((l) => cochable(l) && enTout(l)).map(cleDe) : [])),
    vider: () => changer(() => new Set()),
    suivi: {
      partir: (l) => { poserPerdues(0); envois.partir(l.map(cleDe)) },
      revenir: (l, ecrites) => {
        const parties = l.map(cleDe)
        // finir : les saisies de l'action sont enregistrees, meme apres un premier refus que l'agent n'a eu qu'a rejouer (repondue, src/brouillons.tsx).
        if (ecrites) { finir(); poser((avant) => new Set([...avant].filter((c) => !parties.includes(c)))) }
        envois.revenir(parties)
      },
    } satisfies SuiviEnvoi as SuiviEnvoi,
    reprise: (
      <>
        {perdues > 0 && <Annonce texte={{ aVerifier: perdues > 1
          ? `${perdues} lignes que vous aviez cochées ne sont plus à traiter dans cette liste : elles ne sont plus cochées.`
          : '1 ligne que vous aviez cochée n’est plus à traiter dans cette liste : elle n’est plus cochée.' }} />}
        <EnvoiInterrompu noms={interrompues.map((l) => l.nom)} geste={interrompues.length > 1 ? 'Les recocher' : 'La recocher'}
                         renvoyer={() => envois.revenir(interrompues.map(cleDe))} />
      </>
    ),
  }
}

/** Copier et Exporter des lignes d'une TableLignes : les colonnes qu'elle montre (le sujet, ses precisions, le groupe quand l'ecran en
 *  reunit plusieurs, l'etat), lues au clic. */
export function actionsCopieLignes(d: DescripteurEcranVue, lignes: () => readonly LigneTenue[]): ActionLigne[] {
  const avecGroupe = d.groupes.length > 1
  return actionsExportCopie({
    fichier: `${d.titre}.csv`,
    entetes: [d.sujet.charAt(0).toUpperCase() + d.sujet.slice(1), 'Précisions', ...(avecGroupe ? ['Groupe'] : []), 'État'],
    lignes: () => lignes().map((l) => [l.nom, l.precisions, ...(avecGroupe ? [l.groupe] : []), etatDe(d, l)?.libelle ?? l.etat]),
  })
}

/** La case « Tout cocher » d'une TableLignes : a demi cochee (indeterminate, aria-checked « mixed ») quand une partie seulement des lignes
 *  cochables l'est ; la cocher coche toutes les lignes affichees, la decocher les decoche (plan-d19f5870, lot 2). */
function CaseToutCocher({ toutes, partielle, desactive, cocher }: {
  toutes: boolean; partielle: boolean; desactive: boolean; cocher: (cocher: boolean) => void
}) {
  const ref = useRef<HTMLInputElement>(null)
  useEffect(() => { if (ref.current) ref.current.indeterminate = partielle }, [partielle])
  return (
    <input ref={ref} type="checkbox" aria-label="Tout cocher" checked={toutes} disabled={desactive}
           aria-checked={partielle ? 'mixed' : toutes} onChange={(e) => cocher(e.target.checked)} />
  )
}

/** L'ecran branche mais vide : dit sous la table, pour que l'agent ne croie pas la fonction absente. */
export function GroupesVides({ vue }: { vue: VueLignesEcran | null }) {
  const vides = vue?.vides ?? []
  if (vides.length === 0) return null
  return <p className="rig-eg-note">Aucune ligne dans la base du greffe{vue?.greffe ? ` ${vue.greffe}` : ''} pour : {vides.join(' · ')}.</p>
}

/** Les pluriels que « ôter le s » ne rend pas. */
const Singuliers: Record<string, string> = { journaux: 'journal', bateaux: 'bateau', dus: 'dû', taux: 'taux', avis: 'avis', remis: 'remis', émis: 'émis' }

/** Le sujet d'un écran, écrit au pluriel (« lots de surveillances »), accordé au nombre : les mots jusqu'au premier complément
 *  (« de », « à », « en »…), « et » compris (« mentions et radiations d'office »). */
export function auSingulier(sujet: string, nombre: number): string {
  if (nombre >= 2) return sujet
  const mots = sujet.split(' ')
  const fin = mots.findIndex((m) => /^(de|des|du|à|au|aux|en|sur|par|avec|dans|non)$|^d['’]/.test(m))
  const un = (m: string) => Singuliers[m] ?? (/[sx]$/.test(m) ? m.slice(0, -1) : m)
  return mots.map((m, k) => (fin >= 0 && k >= fin && !(mots[k - 1] === 'non') ? m : m.split('-').map(un).join('-'))).join(' ')
}

/** La synthese d'une liste : les lignes reelles, et a part celles en exemple ; puis « À corriger : N », les lignes en rouge -- lues en
 *  erreur ou refusees par un geste (erreurs, par ligne), plus enPlus (la ligne en edition d'un Referentiel dont une cellule est refusee) :
 *  decision du chef du plan-0b5d53ce, « une liste avec des lignes rouges montre aussi leur nombre » (lot 10, 03/12/2026).
 *  montrees : une recherche ou un filtre est pose, le compte devient « 9 sur 200 ». */
export function synthese(d: DescripteurEcranVue, vue: VueLignesEcran | null, lignes: LigneTenue[],
                         { erreurs = {}, enPlus = 0, montrees }: { erreurs?: Erreurs; enPlus?: number; montrees?: number | undefined } = {}): ReactNode {
  const exemples = lignes.filter((l) => enExemple(vue, l)).length
  const rouges = lignes.filter((l) => !enExemple(vue, l) && erreurDeLigne(l, erreurs)).length + enPlus
  return (
    <>
      {montrees !== undefined ? <><b>{montrees}</b> sur {lignes.length}</> : <><b>{lignes.length - exemples}</b> {auSingulier(d.sujet, lignes.length - exemples)}</>}
      {exemples > 0 && <> · {exemples} en exemple</>}{rouges > 0 && <> · À corriger : {rouges}</>}
    </>
  )
}
