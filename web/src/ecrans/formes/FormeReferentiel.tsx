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

import { Fragment, useEffect, useMemo, useState } from 'react'
import { useBrouillon } from '../../brouillons'
import {
  BarreSelection, CelluleCase, EnCours, EnteteCase, EnteteListe, ListeModerne, MenuLigne, montant, PiedListe, VuesListe, actionsExportCopie, useSelectionListe,
} from '../../composants/ListeModerne'
import type { ChampEcranVue, DescripteurEcranVue, LigneEcranVue } from '../../plan/types'
import {
  Annonce, ChampSaisie, GroupesVides, NoteRecherche, Provenance, Sections, aCorriger, champLu, cleChamp, cleLigne, controleChamp, controlerSaisies,
  controlerSections, enExemple, Exemple, nombreDe, erreursDeChamps, refus, synthese, useAnnonce, useErreurs, useFiche, useGeste, useLignes,
  useRecherche, type Erreurs, type FicheVue, type LigneTenue, type ResultatGesteVue, type Saisies, type VueLignesEcran,
} from './commun'
import { largeurs, useCadre } from './colonnes'
import { ReferentielParLot } from './ReferentielParLot'
import { ChoixMode, ModeParLot } from './SaisieParLot'

const Tous = '\u0000tous'

/**
 * La ligne en cours de modification (son objet, ou « nouvelle »), ses valeurs saisies, et celles qu'elle avait a l'ouverture
 * (lues dans la fiche, sinon ses cellules) : Modifier n'envoie que ce qui en differe. Une ligne neuve porte aussi son groupe
 * (l'onglet, ou celui de la ligne copiee), la ligne qu'elle copie, et les champs saisis de ses sections.
 */
type Edition = {
  cle: string; valeurs: string[]; ouvertes: string[]
  groupe?: string; source?: LigneTenue; saisies?: Saisies
}
/** Une ligne neuve ; « nouvelle, copie de » + sa ligne pour une copie. */
const NOUVELLE = 'nouvelle'
const estNeuve = (e: Edition | null) => e !== null && e.cle.startsWith(NOUVELLE)
/** La ligne d'une edition : son objet (groupe et id) ; sans id, son rang. */
const cleEdition = (l: LigneTenue) => (l.id ? cleLigne(l) : `rang ${l.i}`)
/** L'agent y a change quelque chose : une ligne seulement ouverte n'est pas une saisie. */
const editionCommencee = (e: Edition) => e.valeurs.some((v, k) => v !== e.ouvertes[k]) || Object.values(e.saisies ?? {}).some((v) => v.trim() !== '')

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
  const [texte, poserTexte] = useState('')
  const [groupe, poserGroupe] = useState(Tous)
  const [edition, poserEdition] = useBrouillon<Edition | null>('ligne en édition', null, { commence: (e) => e !== null && editionCommencee(e) })
  // Les lignes commencees puis quittees pour une autre, par cle.
  const [deCote, poserDeCote] = useBrouillon<Readonly<Record<string, Edition>>>('lignes de côté', {})
  // fix-ok: cause MESUREE (revue du lot 21 : « une fiche client ou tiers payeur ne passe pas par le lot ») : la forme Referentiel n'offrait pas le mode
  // par lot que FormeFiche (lot 12) et FormeSaisie (lot 2) offrent ; ce choix et ReferentielParLot.tsx l'ajoutent, sans toucher au mode unitaire.
  // Le mode « Par lot » (ChoixMode) : une table qui le propose (d.parLot) s'y traite ligne a ligne ou par lot.
  const [parLot, poserParLot] = useState(false)
  const [annonce, annoncer] = useAnnonce()
  // Sur TOUTES les lignes, pas les seules trouvees : chercher ne fait pas bouger les colonnes.
  const [mesurerCadre, cadre] = useCadre()
  const parts = useMemo(() => largeurs(d.colonnes.map((c) => c.libelle), d.colonnes.map((c, k) => lignes.map((l) => lisible(c, l.valeurs?.[k] ?? ''))), cadre),
                        [d, lignes, cadre])
  // En rouge (lot 10 du plan-0b5d53ce, mecanisme du lot 1) : les cellules de la ligne en edition que l'ecrivain refuse, par libelle de colonne.
  const rouges = useErreurs()

  const { visibles: trouvees, enBase, filtre } = useRecherche(lues, texte, SansCritere)
  const visibles = trouvees.filter((l) => groupe === Tous || l.groupe === groupe)
  // La case de chaque ligne (plan-d19f5870, lot 2) : la selection se resserre sur les lignes affichees (recherche, onglet de groupe).
  const selection = useSelectionListe(visibles.map((l) => String(l.i)))
  const nbColonnes = d.colonnes.length + 2
  // Une ligne comme elle s'affiche : la selection l'exporte en CSV, « Exporter » de la barre la met en classeur avec toutes les autres (TRA-026).
  const affichee = (l: (typeof visibles)[number]) => cellules(d, l).map((v, k) => lisible(d.colonnes[k]!, v))
  const lignesCochees = () => visibles.filter((l) => selection.estCochee(String(l.i))).map(affichee)
  const enModification = edition && !estNeuve(edition) ? lignes.find((l) => cleEdition(l) === edition.cle) : undefined
  // La fiche lue : celle de la ligne modifiee, ou de la ligne copiee (ses champs pre-remplissent la copie).
  const { fiche: vueFiche } = useFiche(d, enModification ?? edition?.source, vue)
  const fiche = vueFiche?.fiche ?? null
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
  // La fiche arrive apres l'ouverture : ses valeurs remplacent les cellules que l'agent n'a pas encore changees ; sous une
  // copie, elles remplissent les champs de ses sections que l'agent n'a pas encore saisis.
  useEffect(() => {
    if (!fiche) return
    poserEdition((e) => {
      if (!e) return e
      if (estNeuve(e)) {
        if (!e.source) return e
        const lus = sectionsNeuves(e).flatMap((s) => s.champs.map((c) => [cleChamp(s.titre, c.libelle), champLu(fiche, s.titre, c.libelle)?.valeur ?? '']))
        const saisis = Object.entries(e.saisies ?? {}).filter(([, v]) => v !== '')
        return { ...e, saisies: Object.fromEntries([...lus, ...saisis]) }
      }
      const lus = d.colonnes.map((c, k) => champDeColonne(fiche, c.libelle)?.valeur ?? e.ouvertes[k] ?? '')
      return { ...e, valeurs: e.valeurs.map((v, k) => (v === e.ouvertes[k] ? lus[k]! : v)), ouvertes: lus }
    })
  }, [fiche])
  // Avec la fiche lue, une colonne se saisit si l'ecrivain l'enregistre et que RIG v2 ne verrouille pas la ligne.
  const modifiable = (k: number) => !fiche || (!fiche.lectureSeule && champDeColonne(fiche, d.colonnes[k]!.libelle)?.modifiable === true)
  // Ouvrir une edition : celle qu'on quitte passe de cote si elle est commencee, celle qu'on ouvre en revient si elle l'etait.
  const ouvrir = (neuve: Edition) => {
    if (edition?.cle === neuve.cle) return
    const { [neuve.cle]: gardee, ...autres } = deCote
    poserDeCote(edition && editionCommencee(edition) ? { ...autres, [edition.cle]: edition } : autres)
    poserEdition(gardee ?? neuve)
    rouges.poser({})
    annoncer(gardee ? 'Votre saisie est revenue, elle n’est pas encore enregistrée.' : null)
  }
  const oublierDeCote = (cle: string) => poserDeCote(({ [cle]: _, ...autres }) => autres)
  const modifier = (l: LigneTenue) => ouvrir({ cle: cleEdition(l), valeurs: cellules(d, l), ouvertes: cellules(d, l), saisies: {} })
  const changer = (k: number, v: string) => {
    poserEdition((e) => e && { ...e, valeurs: e.valeurs.map((x, j) => (j === k ? v : x)) })
    if (d.colonnes[k]) rouges.retirer(d.colonnes[k].libelle)
  }
  const jouer = useGeste(d, vue, annoncer)
  const parColonne = (valeurs: string[], garder: (k: number) => boolean = () => true) =>
    Object.fromEntries(d.colonnes.flatMap((c, k) => (garder(k) ? [[c.libelle, valeurs[k] ?? '']] : [])))
  // « Compléter » (ResultatGeste.Remplacements) : le refus pose la valeur dans la colonne ou la section, MEME si l'agent a déjà tapé quelque
  // chose (le préfixe d'un numéro de compte, frmClient.frm cmdCompleteCompte) ; le rouge reste, son message dit quoi vérifier.
  const remplacer = (r: ResultatGesteVue | null) => {
    const rep = r?.remplacements ?? {}
    if (Object.keys(rep).length === 0) return
    poserEdition((e) => e && {
      ...e,
      valeurs: e.valeurs.map((v, k) => {
        const libelle = d.colonnes[k]?.libelle
        const valeur = libelle !== undefined ? rep[libelle] : undefined
        return valeur ?? v
      }),
      saisies: { ...e.saisies, ...Object.fromEntries(Object.entries(rep).filter(([c]) => c.includes(' › '))) },
    })
  }
  // Les controles avant l'envoi de la ligne en edition (voir l'en-tete) : par libelle de colonne, et « Section › Libelle » dessous.
  const controlerLigne = (e: Edition, ligne: LigneTenue | undefined, exiger: boolean): Erreurs => {
    const fautes: Record<string, string> = {}
    d.colonnes.forEach((c, k) => {
      if (ligne && !modifiable(k)) return
      // Une ligne modifiee sans fiche lue : ses cellules viennent de la base, seul ce que l'agent change se controle (comme une Fiche).
      const m = controleChamp(exiger && (!ligne || fiche) ? c : { ...c, obligatoire: false }, e.valeurs[k] ?? '', !ligne || e.valeurs[k] !== e.ouvertes[k])
      if (m) fautes[c.libelle] = m
    })
    if (!ligne) return { ...fautes, ...controlerSaisies(sectionsNeuves(e), e.saisies ?? {}, exiger) }
    if (!saisitSections(ligne) || !ficheSousLigne) return fautes
    return { ...fautes, ...controlerSections(sectionsDe(ligne), (s, c) => {
      const lu = champLu(ficheSousLigne, s.titre, c.libelle)
      if (!lu?.modifiable) return null
      const saisie = e.saisies?.[cleChamp(s.titre, c.libelle)]
      return { valeur: saisie ?? lu.valeur, saisie: saisie !== undefined && saisie !== lu.valeur }
    }, exiger) }
  }
  const enregistrer = (verifier = false) => {
    if (!edition) return
    const ligne = enModification
    if (!estNeuve(edition) && !ligne) return
    // L'ecriture faite ferme SA ligne, pas celle que l'agent a pu ouvrir entre-temps.
    const finir = () => { poserEdition((e) => (e?.cle === edition.cle ? null : e)); oublierDeCote(edition.cle); relire() }
    const fautes = controlerLigne(edition, ligne, !verifier)
    rouges.poser(fautes)
    if (Object.keys(fautes).length > 0) { annoncer({ refus: `${verifier ? 'Vérification : ' : ''}${aCorriger(Object.keys(fautes).length)}` }); return }
    const geste = verifier ? 'Vérifier' : 'Enregistrer'
    if (!ligne) {
      // Les champs de ses sections, saisis ou vides (une copie efface ainsi un champ de la ligne copiee).
      const saisies = sectionsNeuves(edition).flatMap((s) => s.champs.map((c) => cleChamp(s.titre, c.libelle)))
        .map((k) => [k, edition.saisies?.[k] ?? ''] as const)
      void jouer({ type: 'Ajouter', groupe: edition.groupe ?? (groupe !== Tous ? groupe : d.groupes[0] ?? d.titre),
                   ids: edition.source?.id ? [edition.source.id] : [], valeurs: { ...parColonne(edition.valeurs), ...Object.fromEntries(saisies) }, verifier },
        refus(geste, ': la ligne n’est pas ajoutée à la table'), finir)
        .then((r) => { rouges.poser(erreursDeChamps(r)); remplacer(r) })
      return
    }
    const changees = parColonne(edition.valeurs, (k) => modifiable(k) && edition.valeurs[k] !== edition.ouvertes[k])
    // Les champs saisis sous la ligne (sections de son groupe) qui different de la fiche lue.
    const lus = new Map(saisitSections(ligne) && ficheSousLigne
      ? sectionsDe(ligne).flatMap((s) => s.champs.map((c) => [cleChamp(s.titre, c.libelle), champLu(ficheSousLigne, s.titre, c.libelle)] as const))
      : [])
    const champsChanges = Object.fromEntries(Object.entries(edition.saisies ?? {})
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
    refus('Supprimer', `: « ${l.nom} » reste dans la table`), relire)
  const agir = (geste: string, l: LigneTenue) => void jouer({ type: 'Agir', nom: geste, groupe: l.groupe, ids: [l.id], valeurs: {} },
    refus(geste, `: « ${l.nom} » n’est pas modifié dans la table`), relire)
  const annuler = () => { poserEdition(null); annoncer(null); rouges.poser({}) }
  const ajouter = () => {
    const vides = d.colonnes.map(() => '')
    ouvrir({ cle: NOUVELLE, valeurs: vides, ouvertes: vides, groupe: groupe !== Tous ? groupe : d.groupes.find((g) => !modificationSeule(g)) ?? d.titre, saisies: {} })
  }
  // « Dupliquer » (RIG v2 SQLBase_Handler.Copie) : une ligne neuve de son groupe, ses cellules sauf la cle.
  const dupliquer = (l: LigneTenue) => {
    const copiees = cellules(d, l).map((v, k) => (k === 0 ? '' : v))
    ouvrir({ cle: `${NOUVELLE}, copie de ${cleEdition(l)}`, valeurs: copiees, ouvertes: copiees, groupe: l.groupe, source: l, saisies: {} })
  }

  // fix-ok: modifier() ouvre une ligne sans cellules (sansValeurs) en cellules(d, l) = [nom, '', ...] ; rien ne se devine
  // de ses precisions, qui restent donc affichees en lecture sous les champs, avec la raison (sur « Mandataires », Abrege
  // et SIREN s'ouvraient vides et les precisions ne se voyaient plus nulle part ; test « garde ses precisions visibles »).
  const ligneEnEdition = (cle: string, l?: LigneTenue) => edition && (cle === NOUVELLE ? estNeuve(edition) : edition.cle === cle) && (
    <Fragment key={`edition-${cle}`}>
      <tr className="rig-eg-ligne--edition">
        <td />
        {d.colonnes.map((c, k) => (
          <td key={c.libelle}>
            {cle === NOUVELLE || modifiable(k)
              ? <ChampSaisie champ={c} valeur={edition.valeurs[k] ?? ''} changer={(v) => changer(k, v)} erreur={rouges.erreurs[c.libelle]} compact />
              : <span className="rig-eg-lu__valeur" aria-label={c.libelle}>{lisible(c, edition.valeurs[k] ?? '')}</span>}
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
      {l && fiche && (
        <tr className="rig-eg-ligne--edition rig-eg-edition-lu">
          <td colSpan={nbColonnes}>
            {fiche.lectureSeule && fiche.motif
              ? <p className="rig-eg-note" role="note">Ligne en lecture seule : {fiche.motif}.</p>
              : <p className="rig-eg-note" role="note">Fiche lue dans la base du greffe{vue?.greffe ? ` ${vue.greffe}` : ''} : seul{saisitSections(l) ? 's les champs' : 'es les colonnes'} qui s’enregistrent se saisissent.</p>}
            <Sections sections={sectionsDe(l)} saisies={edition.saisies ?? {}} erreurs={rouges.erreurs}
                      changer={(k, v) => { poserEdition((e) => e && { ...e, saisies: { ...e.saisies, [k]: v } }); rouges.retirer(k) }}
                      lecture={!saisitSections(l) || fiche.lectureSeule} fiche={ficheSousLigne} />
          </td>
        </tr>
      )}
      {cle === NOUVELLE && (edition.source || sectionsNeuves(edition).length > 0) && (
        <tr className="rig-eg-ligne--edition rig-eg-edition-ajout">
          <td colSpan={nbColonnes}>
            {edition.source && (
              <p className="rig-eg-note" role="note">Copie de « {edition.source.nom} » : ce qui n’est pas saisi ici est repris de la ligne copiée.</p>
            )}
            <Sections sections={sectionsNeuves(edition)} saisies={edition.saisies ?? {}} erreurs={rouges.erreurs}
                      changer={(k, v) => { poserEdition((e) => e && { ...e, saisies: { ...e.saisies, [k]: v } }); rouges.retirer(k) }} />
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
        <Annonce texte={annonce} />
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
              {visibles.map((l) => ligneEnEdition(cleEdition(l), l) || (
                <tr key={l.i} onDoubleClick={() => modifier(l)}>
                  <CelluleCase cochee={selection.estCochee(String(l.i))} basculer={(plage) => selection.basculer(String(l.i), plage)}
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
                  {vue === null ? <EnCours>Lecture des lignes…</EnCours> : lignes.length === 0 && !filtre ? 'Aucune ligne dans la table du greffe.' : 'Rien ne correspond à la recherche.'}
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
