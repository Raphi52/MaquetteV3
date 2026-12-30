// FORME « REFERENTIEL » : une table de reglage (modes de paiement, mandataires, cabinets, articles tarifaires,
// destinataires, imprimantes...). Une GRILLE editable aux colonnes de la fiche RIG v2 : rechercher, ajouter une ligne,
// modifier en ligne (les cellules deviennent des champs), supprimer. Ajouter, Enregistrer et Supprimer vont a l'ecrivain
// de la procedure (types Ajouter, Modifier, Supprimer ; les cellules par libelle de colonne) ; ecrit, la table est relue
// (plan « RIG v3 100 % fonctionnel », lot 2). Sans ecrivain, ils le disent et ne changent rien : la ligne en cours de
// modification reste ouverte, marquee non enregistree.
// LES AUTRES GESTES DE LIGNE (lot 11) : un menu de ligne RIG v2 qui offre plus que modifier et supprimer (« Dupliquer » un
// document océrisé, PROC_NUM_PROC.Dupliquer) les nomme dans descripteur.gestes ; chacun s'ajoute au menu de la ligne et va a
// l'ecrivain (type Agir, son nom, la ligne). fix-ok: mesure par le controle final du lot 11 (27/11/2026) -- le menu n'avait
// que Modifier et Supprimer, si bien qu'un geste V2 de ligne n'atteignait jamais son ecrivain.
// LA BASE (lot 2) : quand le lecteur sait chercher, la recherche part dans la base (useRecherche). Une ligne de la base
// ouverte en modification lit SA fiche (useFiche) : chaque colonne prend la valeur du champ de meme libelle, seules
// celles que l'ecrivain enregistre se saisissent, la fiche entiere se lit dessous, et une ligne que RIG v2 verrouille ne
// s'enregistre pas (son message). Modifier n'envoie que les colonnes CHANGEES (une absente garde la valeur de la base),
// comme Enregistrer d'une Fiche. fix-ok: mesure par le controle final du lot 2 (26/11/2026) -- la grille filtrait ses
// lignes deja lues (texteLigne, jamais chercher) et ne lisait aucune fiche : une ligne de la base s'ouvrait [nom, '', ...].
// LA LIGNE NEUVE (lot 14) : « Ajouter » dans un onglet, ou « Dupliquer » une ligne (descripteur.duplication : RIG v2
// SQLBase_Handler.Copie, PROC_GTABREF), ouvre une ligne de champs ; dessous, les sections que le descripteur fait saisir a
// l'ajout dans ce groupe (sectionsAjout : les champs obligatoires d'une zone, que la grille ne porte pas). Une copie part de
// la ligne copiee : ses cellules sauf la premiere (la cle, que la V2 ne copie pas), et les champs de ses sections lus dans sa
// fiche ; Enregistrer l'envoie en Ajouter, ids = [la ligne copiee], et l'ecrivain recopie le reste. Controle final du lot 14
// (27/11/2026) : « Ajouter une zone » et « Dupliquer » de « Tables de reference » n'avaient aucun chemin, la ligne neuve
// n'envoyant que ses colonnes.
// LA LIGNE MODIFIEE, PAR GROUPE (lot 14, reprise) : quand les lignes n'ont pas toutes le meme formulaire RIG v2
// (descripteur.sectionsParGroupe : un etat de PC, une zone, un type de depot AJMJ dans « Tables de reference »), la ligne ouverte
// ne montre que les sections de SON groupe, et y fait saisir les champs que la fiche lue dit modifiables (hors colonnes) ;
// Enregistrer envoie ceux qui changent en « Section › Libelle ». Les groupes ou RIG v2 ne fait que modifier
// (descripteur.groupesModificationSeule : le type de depot AJMJ, OPE_AFFICHE_REF_CFEC_AJMJ_TYPE_DEPOT.cs:31-33) n'offrent ni
// Ajouter, ni Supprimer, ni Dupliquer. fix-ok: controle final du lot 14 (27/11/2026, 2e reprise) -- la fiche d'une zone montrait les sections des deux
// autres tables « Non lu », Modifier d'une zone n'envoyait que le libelle et la case, et un type AJMJ se supprimait.
// EN ROUGE SOUS LA LIGNE (lot 15 du plan-0b5d53ce, decision du chef : le lot qui se sert d'une forme y ajoute les champs rouges) : un champ
// de section que l'ecrivain refuse (cle « Section › Libelle ») est rouge avec son message, sous une ligne modifiee comme sous une ligne neuve.
// fix-ok: mesure le 04/12/2026 -- les deux <Sections> de cette grille ne recevaient pas rouges.erreurs (Sections l'accepte, commun.tsx:761-766) :
// un refus d'EcrivainArticles sur « Historisation › Ajouter les versions » ne rougissait rien, seul le message du bas le disait.
// LES CONTROLES AVANT L'ENVOI (lot 1 du plan-0b5d53ce, repasse du lot 46, 10/12/2026) : « Enregistrer » controle d'abord la ligne en
// edition -- chaque colonne (exigee vide, format faux), les champs des sections dessous -- et met chaque fautif en ROUGE avec son message
// sous la cellule ; rien ne part, l'agent est amene au premier. Une ligne neuve exige ses colonnes et sections obligatoires ; une ligne
// modifiee, comme une Fiche : un champ que l'ecrivain enregistre, exige et vide, et le format de ce que l'agent a change. « Vérifier »
// controle les formats seuls, puis l'ecrivain joue ses controles sans rien ecrire. fix-ok: cause lue le 10/12/2026 -- enregistrer()
// envoyait la ligne sans aucun controle : une colonne exigee vide partait a l'ecrivain (« Gestion des clients », PROC_GCLIENT).
// PAR LOT (lot 21 du plan-0b5d53ce, 05/12/2026 ; exigence 2 du plan) : « Un dossier | Par lot » au-dessus de la table, comme une Fiche ou une
// Saisie (d.parLot !== false). Par lot, ReferentielParLot.tsx coche des lignes, saisit leurs champs communs une fois et joue le geste sur chacune
// (Modifier, Supprimer, un geste nomme), ou ajoute des lignes neuves (Ajouter). Le mode unitaire reste ici, inchange.
// UNE LIGNE COMMENCEE NE SE PERD PAS (22/12/2026, conv-3074 ; src/brouillons.tsx) : en ouvrir une autre la met de cote, y revenir (ou
// « Ajouter », pour une ligne neuve) la retrouve ; « Annuler » l'oublie. La ligne en edition se retrouve par son OBJET : une recherche
// dans la base renumerote les lignes, la saisie passait alors sous une autre ligne.
// LE PROGRAMME ROUVERT (plan-faba250a, lot 3, 22/12/2026) : l'edition ne porte que la cle de sa ligne et les champs CHANGES ; la ligne est RELUE et ils
// s'y reposent (`valeurs`, calculees a l'affichage), si bien que la correction d'un collegue sur un autre champ reste. Une ligne que la liste ne montre
// pas (au-dela du plafond, ou venue d'une autre recherche) s'ouvre en tete de grille, lue par sa fiche ; si la fiche n'existe plus, l'agent le lit avec
// ce qu'il avait saisi, et rien ne part (SaisieSansLigne).
// LA MEME VALEUR CORRIGEE PAR UN COLLEGUE (lot 11 ; entreTemps.tsx) : signalee sur le champ, rien ne part avant le choix de l'agent. Une liste
// editable se compare cellule par cellule (listeCroisee).

import { Fragment, useId, useMemo, useRef, type ReactNode } from 'react'
import { useBrouillon, useRepere } from '../../brouillons'
import {
  BarreSelection, CelluleCase, EnCours, EnteteCase, EnteteListe, ListeModerne, MenuLigne, montant, PiedListe, VuesListe, actionsExportCopie, useSelectionListe,
} from '../../composants/ListeModerne'
import type { ChampEcranVue, DescripteurEcranVue, LigneEcranVue } from '../../plan/types'
import {
  SAISIES,
  Annonce, ChampSaisie, GroupesVides, NoteRecherche, Provenance, SectionsEnBlocs, aCorriger, champLu, cleChamp, clesDesLignes, controleChamp, controlerSaisies,
  controlerSections, deLaBase, enClair, enExemple, Exemple, masque, memeValeur, nombreDe, erreursDeChamps, objetDeCle, refus, sansFichiers, synthese, useAnnonce, useErreurs, useFiche, useGeste, useLignes,
  useRecherche, useRienPourLeDossier, useTexteDeDepart, type Erreurs, type FicheVue, type LigneTenue, type ResultatGesteVue, type Saisies, type VueLignesEcran,
} from './commun'
import { largeurs, useCadre } from './colonnes'
import { poserModifs, versModifs, listeCroisee, vuDeListe } from './ListeEditable'
import { AvisCroises, ChangeEntreTemps, enErreurs, estCroise, noterVus, type ChoixCroise, type ChoixCroises, type Vus } from './entreTemps'
import { ReferentielParLot } from './ReferentielParLot'
import { ChoixMode, ModeParLot } from './SaisieParLot'

const Tous = '\u0000tous'

/**
 * La ligne en cours de modification : sa cle (clesDesLignes, ou « nouvelle ») et ce que l'agent y a CHANGE -- ses colonnes, par libelle, et les
 * champs de ses sections (« Section › Libelle » ; une liste editable : versModifs). Une ligne neuve porte aussi son groupe (l'onglet, ou celui
 * de la ligne copiee) et la cle de la ligne qu'elle copie. `vu` : ce que la base disait de chaque champ change (entreTemps.tsx).
 */
type Edition = { cle: string; colonnes: Saisies; saisies: Saisies; groupe?: string; source?: string; vu?: Vus }
/** Une ligne neuve ; « nouvelle, copie de » + sa ligne pour une copie. */
const NOUVELLE = 'nouvelle'
const estNeuve = (e: Edition | null) => e !== null && e.cle.startsWith(NOUVELLE)
/** L'agent y a change quelque chose : une ligne seulement ouverte n'est pas une saisie. */
const editionCommencee = (e: Edition) => Object.keys(e.colonnes).length > 0 || Object.keys(e.saisies).length > 0
const editionLisible = (e: Edition) => typeof e.cle === 'string' && SAISIES.lisible!(e.colonnes) && SAISIES.lisible!(e.saisies)
/** Le champ prend cette valeur ; remis a celle de la base, il n'est plus une saisie. */
const avecChamp = (saisies: Saisies, cle: string, v: string, lue: string): Saisies =>
  v === lue ? Object.fromEntries(Object.entries(saisies).filter(([c]) => c !== cle)) : { ...saisies, [cle]: v }

/** Le rang d'une ligne que la liste ne montre pas : son objet seul est connu, sa fiche dit le reste. */
const HorsListe = -1

/** Une saisie dont la ligne n'est plus la : l'agent lit ce qu'il avait mis, rien ne s'enregistre sur une autre. */
function SaisieSansLigne({ edition: { colonnes, saisies }, oublier, children }: { edition: Edition; oublier: () => void; children: ReactNode }) {
  // Une liste editable est gardee en modifications : ses seules valeurs se lisent.
  const lisibles = Object.entries({ ...colonnes, ...saisies }).map(([c, v]) => `${c} : ${v.replace(/[[\]{}"]+/g, ' ').trim() || '(vidé)'}`)
  return (
    <div className="rig-eg-annonce" role="alert">
      <span className="rig-etat rig-etat--attente">À vérifier</span>{' '}
      {children}. Vous aviez saisi — {lisibles.join(' ; ') || 'rien encore'}.{' '}
      <button type="button" className="rig-lm-outil" onClick={oublier}>Oublier cette saisie</button>
    </div>
  )
}

/** Aucun critere : la grille ne cherche que son texte. */
const SansCritere: Saisies = {}

/** Le champ de la fiche lue qui porte une colonne : le premier de ce libelle, toutes sections confondues. */
export const champDeColonne = (fiche: FicheVue | null | undefined, libelle: string) =>
  fiche?.sections.flatMap((s) => s.champs).find((c) => c.libelle === libelle)

/** Les cellules d'une ligne dans l'ordre des colonnes ; sans valeurs, la premiere colonne porte le nom. */
export const cellules = (d: DescripteurEcranVue, l: LigneTenue): string[] =>
  d.colonnes.map((_, k) => l.valeurs?.[k] ?? (k === 0 ? l.nom : ''))

/**
 * Une ligne SANS cellules : celles que lisent les lecteurs de la base (Serveur/Socle/EcransGeneres/Lecteur*.cs), qui
 * ne rendent que nom, precisions, groupe et etat (Contrats/EcransGeneres/LignesEcran.cs, LigneLue ; le pont envoie
 * des valeurs vides), et les exemples qui n'en ont pas (Mandataires). Ce qui la distingue (abrege, SIREN, CNBF...)
 * est dans ses precisions : etalees sous les colonnes, jamais remplacees par des « — » (controle final du lot 1,
 * 25/11/2026 : « Mandataires » sur la base montrait le nom puis des « — » partout).
 */
export const sansValeurs = (l: LigneEcranVue) => !l.valeurs?.length

/** Les cases d'une ligne sans cellules : le nom dans la premiere colonne, les precisions sur toutes les autres. */
export function CasesSansValeurs({ d, vue, l }: { d: DescripteurEcranVue; vue: VueLignesEcran | null; l: LigneTenue }) {
  const precisions = l.precisions === '' ? '—' : l.precisions
  return (
    <>
      <td title={`${l.nom} — ${l.precisions}`}>
        <b>{l.nom}</b>
        {d.colonnes.length === 1 && <> <span className="rig-eg-precisions">{precisions}</span></>}
        {enExemple(vue, l) && <> <Exemple /></>}
      </td>
      {d.colonnes.length > 1 && <td colSpan={d.colonnes.length - 1} className="rig-eg-precisions"><span className="rig-eg-precisions__texte">{precisions}</span></td>}
    </>
  )
}

/** Une cellule lue : une case en Oui / Non, un montant a la francaise, le reste tel quel (vide : « — »). Une case NON cochee vaut ''
 * (LecteurEcran.Case cote serveur, la case a cocher de commun.tsx quand on la decoche) : c'est « Non », pas une cellule vide
 * (ReferentielCaseNon.test.tsx ; lot 14, ordre du chef msg-cab1a60f). */
export function lisible(c: ChampEcranVue, valeur: string): string {
  if (c.type === 'Case') return valeur === 'oui' ? 'Oui' : 'Non'
  if (c.type === 'Montant') { const n = nombreDe(valeur); return Number.isNaN(n) ? (valeur || '—') : montant(n) }
  if (c.type === 'Date' && /^\d{4}-\d{2}-\d{2}$/.test(valeur)) return valeur.split('-').reverse().join('/')
  return valeur === '' ? '—' : valeur
}

export function FormeReferentiel({ d }: { d: DescripteurEcranVue }) {
  const lues = useLignes(d)
  const { vue, lignes, relire } = lues
  const [texte, poserTexte] = useRepere('recherche', useTexteDeDepart())
  const [groupe, poserGroupe] = useRepere('onglet', Tous)
  const sansFichier = (e: Edition): Edition => { const saisies = sansFichiers(d.sections)(e.saisies); return saisies === e.saisies ? e : { ...e, saisies } }
  const [edition, poserEdition] = useBrouillon<Edition | null>('ligne en édition', null,
    { commence: (e) => e !== null && editionCommencee(e), lisible: (e) => e === null || editionLisible(e), jamaisGarde: (e) => e && sansFichier(e) })
  // Les lignes commencees puis quittees pour une autre, par cle.
  const [deCote, poserDeCote] = useBrouillon<Readonly<Record<string, Edition>>>('lignes de côté', {}, {
    lisible: (lignes) => Object.values(lignes).every(editionLisible),
    jamaisGarde: (lignes) => (Object.values(lignes).every((e) => sansFichier(e) === e) ? lignes
      : Object.fromEntries(Object.entries(lignes).map(([c, e]) => [c, sansFichier(e)]))),
  })
  // fix-ok: cause MESUREE (revue du lot 21 : « une fiche client ou tiers payeur ne passe pas par le lot ») : la forme Referentiel n'offrait pas le mode
  // par lot que FormeFiche (lot 12) et FormeSaisie (lot 2) offrent ; ce choix et ReferentielParLot.tsx l'ajoutent, sans toucher au mode unitaire.
  // Le mode « Par lot » (ChoixMode) : une table qui le propose (d.parLot) s'y traite ligne a ligne ou par lot.
  const [parLot, poserParLot] = useRepere('par lot', false)
  const [annonce, annoncer] = useAnnonce()
  // Sur TOUTES les lignes, pas les seules trouvees : chercher ne fait pas bouger les colonnes.
  const [mesurerCadre, cadre] = useCadre()
  const parts = useMemo(() => largeurs(d.colonnes.map((c) => c.libelle), d.colonnes.map((c, k) => lignes.map((l) => lisible(c, l.valeurs?.[k] ?? ''))), cadre),
                        [d, lignes, cadre])
  // En rouge (lot 10 du plan-0b5d53ce, mecanisme du lot 1) : les cellules de la ligne en edition que l'ecrivain refuse, par libelle de colonne.
  const rouges = useErreurs()

  const { visibles: trouvees, enBase, filtre, etablie } = useRecherche(lues, texte, SansCritere)
  const rien = useRienPourLeDossier(texte, poserTexte, etablie)
  const visibles = trouvees.filter((l) => groupe === Tous || l.groupe === groupe)
  // La case de chaque ligne (plan-d19f5870, lot 2) : la selection se resserre sur les lignes affichees (recherche, onglet de groupe).
  // Par la cle de chaque ligne, pas son rang : elle revient avec la saisie.
  const cles = clesDesLignes(vue, lignes)
  const cleDe = (l: LigneTenue) => cles.get(l.i) ?? ''
  const tenues = useRepere<ReadonlySet<string>>('lignes cochées', new Set())
  const selection = useSelectionListe(visibles.map(cleDe), { tenues, etablie })
  const nbColonnes = d.colonnes.length + 2
  // Une ligne comme elle s'affiche : la selection l'exporte en CSV, « Exporter » de la barre la met en classeur avec toutes les autres (TRA-026).
  const affichee = (l: (typeof visibles)[number]) => cellules(d, l).map((v, k) => lisible(d.colonnes[k]!, v))
  const lignesCochees = () => visibles.filter((l) => selection.estCochee(cleDe(l))).map(affichee)
  // La ligne de l'edition, ou celle qu'elle copie. Elle a pu quitter la liste depuis (une autre recherche) : celle que l'agent a ouverte, sinon, au
  // programme rouvert et la recherche faite, son objet seul (horsListe), que sa fiche dit.
  const cleVisee = edition ? (estNeuve(edition) ? edition.source : edition.cle) : undefined
  const ouvertesIci = useRef(new Map<string, LigneTenue>())
  const visee = useMemo(() => {
    if (cleVisee === undefined) return undefined
    const lue = lignes.find((l) => cleDe(l) === cleVisee) ?? ouvertesIci.current.get(cleVisee)
    const objet = objetDeCle(cleVisee)
    return lue ?? (etablie && objet && deLaBase(vue, objet) ? { ...objet, nom: '', precisions: '', etat: '', faites: [], i: HorsListe } : undefined)
  }, [cleVisee, vue, etablie])
  // La fiche lue : celle de la ligne modifiee, ou de la ligne copiee (ses champs pre-remplissent la copie).
  const { fiche: vueFiche } = useFiche(d, visee, vue)
  const fiche = vueFiche?.fiche ?? null
  const horsListe = visee?.i === HorsListe
  const enModification = edition && !estNeuve(edition) && (!horsListe || fiche) ? visee : undefined
  // Ni la liste ni la fiche ne la connaissent plus. Une panne de lecture ne le dit pas : vueFiche porte alors son message.
  const disparue = cleVisee !== undefined && etablie && (visee === undefined || (horsListe && vueFiche !== null && !fiche && vueFiche.mode !== 'erreur'))
  // Les sections saisies sous une ligne neuve : celles que le descripteur fait saisir a l'ajout dans son groupe, sans leurs champs
  // qui sont des colonnes -- saisis dans la ligne, jamais deux fois (lot 15 : Code et Libellé d'une entree du glossaire, en double).
  const sectionsNeuves = (e: Edition) =>
    (e.groupe === undefined ? [] : d.sectionsAjout?.[e.groupe] ?? []).flatMap((t) => d.sections.filter((s) => s.titre === t))
      .map((s) => ({ ...s, champs: s.champs.filter((c) => !estColonne(c.libelle)) }))
  // Les groupes ou RIG v2 ne fait que modifier : ni Ajouter dans leur onglet, ni Supprimer, ni Dupliquer.
  const modificationSeule = (g: string) => (d.groupesModificationSeule ?? []).includes(g)
  // Les sections d'une ligne ouverte : celles de son groupe (sectionsParGroupe), qui se saisissent ; sinon toutes celles de sa
  // procedure, en lecture.
  const saisitSections = (l: LigneTenue) => d.sectionsParGroupe?.[l.groupe] !== undefined
  const sectionsDe = (l: LigneTenue) => saisitSections(l)
    ? d.sectionsParGroupe![l.groupe]!.flatMap((t) => d.sections.filter((s) => s.titre === t))
    : d.sections
  // Un champ de section qui porte une colonne se saisit dans la ligne, jamais deux fois : sous elle, il se lit.
  const estColonne = (libelle: string) => d.colonnes.some((c) => c.libelle === libelle)
  const ficheSousLigne = fiche && {
    ...fiche, sections: fiche.sections.map((s) => ({ ...s, champs: s.champs.map((c) => (estColonne(c.libelle) ? { ...c, modifiable: false } : c)) })),
  }
  // Ce que la base dit de la ligne en edition, colonne par colonne : la fiche des qu'elle est lue, sinon ses cellules. Une copie part des cellules de
  // sa source sauf la premiere (la cle) ; une ligne neuve, de rien. L'agent voit cela sous ce qu'il a change.
  const ouvertes = d.colonnes.map((c, k) => {
    if (!edition || !visee || (estNeuve(edition) && k === 0)) return ''
    const lu = champDeColonne(fiche, c.libelle)?.valeur
    return (estNeuve(edition) && !horsListe ? undefined : lu) ?? cellules(d, visee)[k] ?? ''
  })
  const valeurs = d.colonnes.map((c, k) => edition?.colonnes[c.libelle] ?? ouvertes[k]!)
  // De meme pour les champs de ses sections : `lues` sous la ligne modifiee ou la copie, `saisies` ce qui s'affiche et part.
  const sectionsEnEdition = !edition ? [] : estNeuve(edition) ? sectionsNeuves(edition) : enModification ? sectionsDe(enModification) : []
  const champsEnEdition = new Map(sectionsEnEdition.flatMap((s) => s.champs.map((c) =>
    [cleChamp(s.titre, c.libelle), { liste: c.type === 'ListeEditable', lue: champLu(fiche, s.titre, c.libelle)?.valeur ?? '' }] as const)))
  let contactsDisparus = 0
  const saisies = Object.fromEntries(Object.entries(edition?.saisies ?? {}).map(([cle, v]) => {
    const c = champsEnEdition.get(cle)
    if (!c?.liste) return [cle, v]
    const { valeur, disparues } = poserModifs(c.lue, v)
    contactsDisparus += disparues
    return [cle, valeur]
  }))
  // La base fait foi pour comparer : la fiche de la ligne, ou ses cellules quand la procedure n'en lit pas. Une ligne neuve n'ecrase rien.
  const deReference = enModification !== undefined && (fiche !== null || !deLaBase(vue, enModification) || (vueFiche !== null && vueFiche.mode !== 'erreur'))
  const lueDe = (cle: string): string | undefined => {
    const k = d.colonnes.findIndex((c) => c.libelle === cle)
    return !deReference ? undefined : k >= 0 ? ouvertes[k] : champsEnEdition.get(cle)?.lue
  }
  /** Change l'edition, et note ce que l'agent avait sous les yeux pour chaque champ qu'il vient de changer. */
  const changerEdition = (maj: (e: Edition) => Edition) => poserEdition((e) => {
    if (!e) return e
    const suite = maj(e)
    const vu: Record<string, unknown> = { ...noterVus(e.vu ?? {}, { ...e.colonnes, ...e.saisies }, { ...suite.colonnes, ...suite.saisies }, lueDe) }
    for (const [cle, c] of champsEnEdition) if (c.liste && cle in vu) vu[cle] = vuDeListe(c.lue, suite.saisies[cle]!, e.vu?.[cle] as string | undefined)
    return { ...suite, vu }
  })
  const changerSection = (cle: string, v: string) => {
    const c = champsEnEdition.get(cle)
    const lue = c?.lue ?? ''
    changerEdition((e) => ({ ...e, saisies: c?.liste ? avecChamp(e.saisies, cle, versModifs(lue, v), '') : avecChamp(e.saisies, cle, v, lue) }))
    rouges.retirer(cle)
  }
  // Avec la fiche lue, une colonne se saisit si l'ecrivain l'enregistre et que RIG v2 ne verrouille pas la ligne.
  const modifiable = (k: number) => !fiche || (!fiche.lectureSeule && champDeColonne(fiche, d.colonnes[k]!.libelle)?.modifiable === true)
  // Les champs qu'un collegue a corriges aussi, parmi ceux qui partiraient : l'agent choisit, champ par champ.
  const croiser = (e: Edition, ligne: LigneTenue): ChoixCroises => {
    const choix: Record<string, ChoixCroise> = {}
    const proposer = (cle: string, partiel: Pick<ChoixCroise, 'libelle' | 'base' | 'cache'>, vu: string, sans: (e: Edition) => Edition) => {
      choix[cle] = {
        ...partiel,
        garder: () => { poserEdition((x) => x && { ...x, vu: { ...x.vu, [cle]: vu } }); annoncer(null) },
        prendre: () => { changerEdition(sans); annoncer(null) },
      }
    }
    d.colonnes.forEach((c, k) => {
      const lue = ouvertes[k]!
      if (c.libelle in e.colonnes && modifiable(k) && estCroise(e.colonnes[c.libelle], e.vu?.[c.libelle], lue, memeValeur(c)))
        proposer(c.libelle, { libelle: c.libelle, base: lue === '' ? '' : lisible(c, lue) }, lue, (x) => ({ ...x, colonnes: avecChamp(x.colonnes, c.libelle, lue, lue) }))
    })
    if (!saisitSections(ligne) || !ficheSousLigne || ficheSousLigne.lectureSeule) return choix
    for (const s of sectionsDe(ligne)) for (const c of s.champs) {
      const cle = cleChamp(s.titre, c.libelle)
      const base = champLu(ficheSousLigne, s.titre, c.libelle)
      const [gardee, vu] = [e.saisies[cle], e.vu?.[cle]]
      if (!base?.modifiable || gardee === undefined || typeof vu !== 'string') continue
      const partiel = { libelle: c.libelle, cache: masque(s, c, saisies, ficheSousLigne) }
      const liste = c.type === 'ListeEditable' ? listeCroisee(base.valeur, gardee, vu) : null
      if (liste) proposer(cle, { ...partiel, base: liste.base }, liste.vu, (x) => ({ ...x, saisies: avecChamp(x.saisies, cle, liste.sans, '') }))
      // Une liste gardee en modifications ne se compare que cellule par cellule.
      else if (!(c.type === 'ListeEditable' && gardee.startsWith('{')) && estCroise(gardee, vu, base.valeur, memeValeur(c)))
        proposer(cle, { ...partiel, base: enClair(c, base.valeur) }, base.valeur, (x) => ({ ...x, saisies: avecChamp(x.saisies, cle, '', '') }))
    }
    return choix
  }
  const choix = edition && enModification && deReference ? croiser(edition, enModification) : {}
  // Ouvrir une edition : celle qu'on quitte passe de cote si elle est commencee, celle qu'on ouvre en revient si elle l'etait.
  const ouvrir = (neuve: Edition, l?: LigneTenue) => {
    if (edition?.cle === neuve.cle) return
    if (l) ouvertesIci.current.set(cleDe(l), l)
    const { [neuve.cle]: gardee, ...autres } = deCote
    poserDeCote(edition && editionCommencee(edition) ? { ...autres, [edition.cle]: edition } : autres)
    poserEdition(gardee ?? neuve)
    rouges.poser({})
    annoncer(gardee ? 'Votre saisie est revenue, elle n’est pas encore enregistrée.' : null)
  }
  const oublierDeCote = (cle: string) => poserDeCote(({ [cle]: _, ...autres }) => autres)
  const modifier = (l: LigneTenue) => ouvrir({ cle: cleDe(l), colonnes: {}, saisies: {} }, l)
  const changer = (k: number, v: string) => {
    const { libelle } = d.colonnes[k]!
    changerEdition((e) => ({ ...e, colonnes: avecChamp(e.colonnes, libelle, v, ouvertes[k]!) }))
    rouges.retirer(libelle)
  }
  const jouer = useGeste(d, vue, annoncer)
  const parColonne = (garder: (k: number) => boolean = () => true) =>
    Object.fromEntries(d.colonnes.flatMap((c, k) => (garder(k) ? [[c.libelle, valeurs[k] ?? '']] : [])))
  // « Compléter » (ResultatGeste.Remplacements) : le refus pose la valeur dans la colonne ou la section, MEME si l'agent a déjà tapé quelque
  // chose (le préfixe d'un numéro de compte, frmClient.frm cmdCompleteCompte) ; le rouge reste, son message dit quoi vérifier.
  const remplacer = (r: ResultatGesteVue | null) => {
    const rep = r?.remplacements ?? {}
    if (Object.keys(rep).length === 0) return
    const deSection = (c: string) => c.includes(' › ')
    changerEdition((e) => ({
      ...e,
      colonnes: { ...e.colonnes, ...Object.fromEntries(Object.entries(rep).filter(([c]) => !deSection(c) && estColonne(c))) },
      saisies: { ...e.saisies, ...Object.fromEntries(Object.entries(rep).filter(([c]) => deSection(c))) },
    }))
  }
  // Les champs de section d'une ligne neuve, saisis ou vides ; sous une copie, ce que l'agent n'a pas touche vient de la fiche copiee.
  const saisiesNeuves = Object.fromEntries([...champsEnEdition].map(([cle, c]) => [cle, saisies[cle] ?? c.lue]))
  // Les controles avant l'envoi de la ligne en edition (voir l'en-tete) : par libelle de colonne, et « Section › Libelle » dessous.
  const controlerLigne = (e: Edition, ligne: LigneTenue | undefined, exiger: boolean): Erreurs => {
    const fautes: Record<string, string> = {}
    d.colonnes.forEach((c, k) => {
      if (ligne && !modifiable(k)) return
      // Une ligne modifiee sans fiche lue : ses cellules viennent de la base, seul ce que l'agent change se controle (comme une Fiche).
      const m = controleChamp(exiger && (!ligne || fiche) ? c : { ...c, obligatoire: false }, valeurs[k]!, !ligne || valeurs[k] !== ouvertes[k])
      if (m) fautes[c.libelle] = m
    })
    if (!ligne) return { ...fautes, ...controlerSaisies(sectionsNeuves(e), saisiesNeuves, exiger) }
    if (!saisitSections(ligne) || !ficheSousLigne) return fautes
    return { ...fautes, ...controlerSections(sectionsDe(ligne), (s, c) => {
      const lu = champLu(ficheSousLigne, s.titre, c.libelle)
      if (!lu?.modifiable) return null
      const saisie = saisies[cleChamp(s.titre, c.libelle)]
      return { valeur: saisie ?? lu.valeur, saisie: saisie !== undefined && saisie !== lu.valeur }
    }, exiger) }
  }
  const enregistrer = (verifier = false) => {
    if (!edition) return
    const ligne = enModification
    if (!estNeuve(edition) && !ligne) return
    // L'ecriture faite ferme SA ligne, pas celle que l'agent a pu ouvrir entre-temps.
    const finir = () => { poserEdition((e) => (e?.cle === edition.cle ? null : e)); oublierDeCote(edition.cle); relire() }
    if (rouges.retenir(choix, annoncer, verifier ? 'Vérification : ' : '')) return
    const fautes = controlerLigne(edition, ligne, !verifier)
    rouges.poser(fautes)
    if (Object.keys(fautes).length > 0) { annoncer({ refus: `${verifier ? 'Vérification : ' : ''}${aCorriger(Object.keys(fautes).length)}` }); return }
    const geste = verifier ? 'Vérifier' : 'Enregistrer'
    if (!ligne) {
      // Les champs de ses sections, saisis ou vides (une copie efface ainsi un champ de la ligne copiee).
      void jouer({ type: 'Ajouter', groupe: edition.groupe ?? (groupe !== Tous ? groupe : d.groupes[0] ?? d.titre),
                   ids: visee?.id ? [visee.id] : [], valeurs: { ...parColonne(), ...saisiesNeuves }, verifier },
        refus(geste, ': la ligne n’est pas ajoutée à la table'), finir)
        .then((r) => { rouges.poser(erreursDeChamps(r)); remplacer(r) })
      return
    }
    const changees = parColonne((k) => modifiable(k) && valeurs[k] !== ouvertes[k])
    // Les champs saisis sous la ligne (sections de son groupe) qui different de la fiche lue.
    const lus = new Map(saisitSections(ligne) && ficheSousLigne
      ? sectionsDe(ligne).flatMap((s) => s.champs.map((c) => [cleChamp(s.titre, c.libelle), champLu(ficheSousLigne, s.titre, c.libelle)] as const))
      : [])
    const champsChanges = Object.fromEntries(Object.entries(saisies)
      .filter(([k, v]) => lus.get(k)?.modifiable === true && v !== lus.get(k)?.valeur))
    if (Object.keys(changees).length === 0 && Object.keys(champsChanges).length === 0) {
      annoncer(fiche
        ? `Aucune ${saisitSections(ligne) ? 'valeur' : 'colonne'} n’est modifiée : « ${ligne.nom} » garde les valeurs de la base.`
        : refus(geste, ': aucune colonne n’est modifiée, la ligne garde les valeurs de la table'))
      return
    }
    void jouer({ type: 'Modifier', groupe: ligne.groupe, ids: [ligne.id], valeurs: { ...changees, ...champsChanges }, verifier },
      refus(geste, ': la ligne n’est pas modifiée dans la table'), finir)
      .then((r) => { rouges.poser(erreursDeChamps(r)); remplacer(r) })
  }
  const supprimer = (l: LigneTenue) => void jouer({ type: 'Supprimer', groupe: l.groupe, ids: [l.id], valeurs: {} },
    refus('Supprimer', `: « ${l.nom} » reste dans la table`), () => {
      poserEdition((e) => (e?.cle === cleDe(l) ? null : e))
      oublierDeCote(cleDe(l))
      ouvertesIci.current.delete(cleDe(l))
      relire()
    })
  const agir = (geste: string, l: LigneTenue) => void jouer({ type: 'Agir', nom: geste, groupe: l.groupe, ids: [l.id], valeurs: {} },
    refus(geste, `: « ${l.nom} » n’est pas modifié dans la table`), relire)
  const enRouge = { ...rouges.erreurs, ...enErreurs(choix) }
  const prefixe = useId()
  const idCroise = (k: number) => `${prefixe}-${k}`
  const annuler = () => { poserEdition(null); annoncer(null); rouges.poser({}) }
  const ajouter = () => {
    ouvrir({ cle: NOUVELLE, colonnes: {}, saisies: {}, groupe: groupe !== Tous ? groupe : d.groupes.find((g) => !modificationSeule(g)) ?? d.titre })
  }
  // « Dupliquer » (RIG v2 SQLBase_Handler.Copie) : une ligne neuve de son groupe, ses cellules sauf la cle.
  const dupliquer = (l: LigneTenue) =>
    ouvrir({ cle: `${NOUVELLE}, copie de ${cleDe(l)}`, colonnes: {}, saisies: {}, groupe: l.groupe, source: cleDe(l) }, l)

  // fix-ok: modifier() ouvre une ligne sans cellules (sansValeurs) en cellules(d, l) = [nom, '', ...] ; rien ne se devine
  // de ses precisions, qui restent donc affichees en lecture sous les champs, avec la raison (sur « Mandataires », Abrege
  // et SIREN s'ouvraient vides et les precisions ne se voyaient plus nulle part ; test « garde ses precisions visibles »).
  const ligneEnEdition = (cle: string, l?: LigneTenue) => edition && !disparue && (cle === NOUVELLE ? estNeuve(edition) : edition.cle === cle) && (
    <Fragment key={`edition-${cle}`}>
      <tr className="rig-eg-ligne--edition">
        <td />
        {d.colonnes.map((c, k) => (
          <td key={c.libelle}>
            {cle === NOUVELLE || modifiable(k)
              ? <ChampSaisie champ={c} valeur={valeurs[k]!} changer={(v) => changer(k, v)} erreur={rouges.erreurs[c.libelle]} compact
                            decritPar={choix[c.libelle] && idCroise(k)} />
              : <span className="rig-eg-lu__valeur" aria-label={c.libelle}>{lisible(c, valeurs[k]!)}</span>}
          </td>
        ))}
        <td className="rig-eg-edition-actions">
          <button type="button" className="rig-lm-outil rig-lm-outil--fort" disabled={cle !== NOUVELLE && fiche?.lectureSeule === true}
                  onClick={() => enregistrer()}>Enregistrer</button>
          <button type="button" className="rig-lm-outil" disabled={cle !== NOUVELLE && fiche?.lectureSeule === true}
                  title="Joue les contrôles de RIG v2 sur la ligne, sans rien écrire" onClick={() => enregistrer(true)}>Vérifier</button>
          <button type="button" className="rig-lm-outil" onClick={annuler}>Annuler</button>
        </td>
      </tr>
      {/* Une cellule est trop etroite pour le choix : il se fait sous la ligne, colonne par colonne. */}
      {cle !== NOUVELLE && d.colonnes.some((c) => choix[c.libelle]) && (
        <tr className="rig-eg-ligne--edition rig-eg-edition-lu">
          <td colSpan={nbColonnes}>
            {d.colonnes.map((c, k) => choix[c.libelle] && (
              <div key={c.libelle} className="rig-saisie-champ__erreur" style={{ marginBottom: 'var(--rig-esp-2)' }}>
                <b>{c.libelle}</b>
                <div id={idCroise(k)}><ChangeEntreTemps choix={choix[c.libelle]!} /></div>
              </div>
            ))}
          </td>
        </tr>
      )}
      {l && fiche && (
        <tr className="rig-eg-ligne--edition rig-eg-edition-lu">
          <td colSpan={nbColonnes}>
            {fiche.lectureSeule && fiche.motif
              ? <p className="rig-eg-note" role="note">Ligne en lecture seule : {fiche.motif}.</p>
              : <p className="rig-eg-note" role="note">Fiche lue dans la base du greffe{vue?.greffe ? ` ${vue.greffe}` : ''} : seul{saisitSections(l) ? 's les champs' : 'es les colonnes'} qui s’enregistrent se saisissent.</p>}
            {contactsDisparus > 0 && <Annonce texte={{ aVerifier: contactsDisparus > 1
              ? `${contactsDisparus} lignes que vous aviez modifiées dans cette fiche n’existent plus : vos modifications n’y sont pas reprises.`
              : 'Une ligne que vous aviez modifiée dans cette fiche n’existe plus : votre modification n’y est pas reprise.' }} />}
            <SectionsEnBlocs sections={sectionsDe(l)} saisies={saisies} erreurs={enRouge} changer={changerSection}
                      lecture={!saisitSections(l) || fiche.lectureSeule} fiche={ficheSousLigne} />
          </td>
        </tr>
      )}
      {cle === NOUVELLE && (edition.source || sectionsNeuves(edition).length > 0) && (
        <tr className="rig-eg-ligne--edition rig-eg-edition-ajout">
          <td colSpan={nbColonnes}>
            {edition.source && (
              <p className="rig-eg-note" role="note">Copie de « {visee?.nom || fiche?.nom || '…'} » : ce qui n’est pas saisi ici est repris de la ligne copiée.</p>
            )}
            <SectionsEnBlocs sections={sectionsNeuves(edition)} saisies={saisiesNeuves} erreurs={rouges.erreurs} changer={changerSection} />
          </td>
        </tr>
      )}
      {l && !fiche && sansValeurs(l) && (
        <tr className="rig-eg-ligne--edition rig-eg-edition-lu">
          <td colSpan={nbColonnes}>
            Précisions de la ligne : <span className="rig-eg-precisions">{l.precisions === '' ? '—' : l.precisions}</span>
            {' '}— les colonnes de cette ligne ne sont pas encore lues une à une : seul son nom est repris dans les champs.
          </td>
        </tr>
      )}
    </Fragment>
  )

  // Une ligne mise de cote a l'ouverture precedente que la liste ne montre plus : l'agent ne la retrouverait pas en l'ouvrant.
  const deCoteSansLigne = !etablie ? [] : Object.values(deCote).filter((e) => {
    const cle = estNeuve(e) ? e.source : e.cle
    return cle !== undefined && !ouvertesIci.current.has(cle) && !lignes.some((l) => cleDe(l) === cle)
  })
  const enTete = horsListe ? enModification : undefined

  // Le mode par lot (ReferentielParLot) : apres tous les hooks de la grille, qui restent en place pour le mode unitaire.
  const lot = d.parLot !== false && <ModeParLot ouvert={parLot}><ReferentielParLot d={d} lues={lues} mode={<ChoixMode parLot basculer={poserParLot} />} /></ModeParLot>
  if (d.parLot !== false && parLot) return <>{null}{lot}</>

  return (
    <><div className="rig-proc__corps rig-eg" data-forme="Referentiel" ref={rouges.racine}>
      <ListeModerne etiquette={d.titre}>
        <EnteteListe titre={d.titre}
                     synthese={synthese(d, vue, lignes, { enPlus: edition && Object.keys(rouges.erreurs).length > 0 ? 1 : 0,
                                                          montrees: filtre || groupe !== Tous ? visibles.length : undefined })}
                     filtre={{ valeur: texte, changer: poserTexte, indication: d.recherche }}
                     exporter={{ entetes: d.colonnes.map((c) => c.libelle), lignes: () => visibles.map(affichee) }}
                     mode={d.parLot !== false && <ChoixMode parLot={false} basculer={poserParLot} />} />
        {vue && <Provenance vue={vue} />}
        <NoteRecherche enBase={enBase} />
        <VuesListe vues={[{ cle: Tous, libelle: 'Toutes', compte: lignes.length },
                          ...d.groupes.map((g) => ({ cle: g, libelle: g, compte: lignes.filter((l) => l.groupe === g).length }))]}
                   active={groupe} choisir={poserGroupe}>
          {/* Sans « Ajouter » quand la fiche RIG v2 n'ajoute pas de ligne (descripteur.ajout faux : Dates de travail). */}
          {d.ajout !== false && !modificationSeule(groupe) && (
            <button type="button" className="rig-lm-outil rig-lm-outil--fort" disabled={estNeuve(edition)}
                    onClick={ajouter}>Ajouter</button>
          )}
        </VuesListe>
        <AvisCroises choix={choix} />
        <Annonce texte={annonce} />
        {edition && disparue && <SaisieSansLigne edition={edition} oublier={annuler}>
          {estNeuve(edition) ? 'La ligne que vous copiiez n’est plus dans la table' : 'La ligne que vous modifiiez n’est plus dans la table'}
        </SaisieSansLigne>}
        {edition && horsListe && vueFiche?.mode === 'erreur' && <Annonce texte={{ aVerifier: `Votre saisie est gardée, mais sa ligne n’a pas pu être relue. ${vueFiche.message ?? ''}` }} />}
        {deCoteSansLigne.map((e) => (
          <SaisieSansLigne key={e.cle} edition={e} oublier={() => oublierDeCote(e.cle)}>Une ligne commencée, mise de côté, n’est pas dans cette liste</SaisieSansLigne>
        ))}
        <div className="rig-table-cadre" ref={mesurerCadre}>
          <table className="rig-table rig-lm-table rig-eg-table rig-eg-grille">
            {/* En saisie, chaque champ garde la meme largeur : c'est la mise en page fixe, boutons dans le cadre (rig-ecrans-generes.css). */}
            {!edition && <colgroup><col style={{ width: '34px' }} />{parts.map((width, k) => <col key={d.colonnes[k]!.libelle} style={{ width }} />)}<col /></colgroup>}
            <thead>
              <tr>
                <EnteteCase etat={selection.etat} basculer={selection.basculerToutes} desactive={visibles.length === 0} />
                {d.colonnes.map((c) => <th key={c.libelle} title={c.libelle} className={c.type === 'Montant' ? 'rig-lm-droite' : undefined}>{c.libelle}</th>)}
                <th aria-label="Actions" style={{ width: edition ? '270px' : '40px' }} />
              </tr>
            </thead>
            <tbody>
              {ligneEnEdition(NOUVELLE)}
              {enTete && ligneEnEdition(edition!.cle, enTete)}
              {visibles.map((l) => ligneEnEdition(cleDe(l), l) || (
                <tr key={l.i} onDoubleClick={() => modifier(l)}>
                  <CelluleCase cochee={selection.estCochee(cleDe(l))} basculer={(plage) => selection.basculer(cleDe(l), plage)}
                               libelle={`Cocher ${l.nom}`} />
                  {sansValeurs(l) ? <CasesSansValeurs d={d} vue={vue} l={l} /> : cellules(d, l).map((v, k) => {
                    const c = d.colonnes[k]!
                    return (
                      <td key={c.libelle} title={k === 0 ? `${l.nom} — ${l.precisions}` : v}
                          className={c.type === 'Montant' ? 'rig-lm-droite' : undefined}>
                        {k === 0 ? <b>{lisible(c, v)}</b> : lisible(c, v)}
                        {k === 0 && enExemple(vue, l) && <> <Exemple /></>}
                      </td>
                    )
                  })}
                  <td className="rig-lm-cellule-menu">
                    <MenuLigne libelle={`Actions — ${l.nom}`} actions={[
                      { libelle: 'Modifier', agir: () => modifier(l) },
                      // Sans « Supprimer » quand la fiche RIG v2 ne supprime pas (descripteur.suppression faux : Cabinets).
                      ...(d.suppression !== false && !modificationSeule(l.groupe) ? [{ libelle: 'Supprimer', agir: () => supprimer(l) }] : []),
                      // « Dupliquer » une ligne quand la fiche RIG v2 le fait (descripteur.duplication : Tables de reference).
                      // Ni l'un ni l'autre sur un groupe ou RIG v2 ne fait que modifier (groupesModificationSeule).
                      ...(d.duplication && !modificationSeule(l.groupe) ? [{ libelle: 'Dupliquer', agir: () => dupliquer(l) }] : []),
                      ...d.gestes.map((g) => ({ libelle: g, agir: () => agir(g, l) })),
                    ]} />
                  </td>
                </tr>
              ))}
              {visibles.length === 0 && !estNeuve(edition) && (
                <tr><td colSpan={nbColonnes} className="rig-table__vide">
                  {vue === null ? <EnCours>Lecture des lignes…</EnCours> : rien ? rien : lignes.length === 0 && !filtre ? 'Aucune ligne dans la table du greffe.' : 'Rien ne correspond à la recherche.'}
                </td></tr>
              )}
            </tbody>
          </table>
        </div>
        <BarreSelection nombre={selection.cochees.length} vider={selection.vider}
                        actions={actionsExportCopie({ fichier: `${d.titre}.csv`, entetes: d.colonnes.map((c) => c.libelle), lignes: lignesCochees })} />
        <GroupesVides vue={vue} />
        <PiedListe aide="Double-cliquez une ligne pour la modifier.">
          <span><b>{visibles.length}</b> ligne{visibles.length > 1 ? 's' : ''}</span>
        </PiedListe>
      </ListeModerne>
    </div>{lot}</>
  )
}
