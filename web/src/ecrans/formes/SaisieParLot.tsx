// LE MODE « PAR LOT » D'UNE SAISIE (lot 2 du plan-0b5d53ce, 03/12/2026). Les agents des greffes veulent tout faire par lot ; une Saisie
// (depot DCA, DAS, DBE, PC, IP, creations) ne traitait qu'un dossier a la fois. Par lot, l'ecran devient une GRILLE : une ligne par objet,
// ses champs PROPRES en colonnes (DescripteurEcran.ChampsParLigne, sinon la premiere etape : « Dossier RCS › Numéro de gestion »), et
// les champs COMMUNS (date d'arrivee, exercice...) saisis UNE fois en tete. Les lignes viennent d'une liste COLLEE (un numero par
// ligne ; plusieurs champs par ligne : separes par une tabulation, comme un copier d'Excel, ou par « ; ») ou des lignes COCHEES de la
// liste du greffe : ce que la ligne APPORTE a la saisie (LigneLue.Saisies, lu par son lecteur : le numero de gestion, le SIREN et l'origine
// d'un depot DCA -- lot 19 du plan-0b5d53ce), sinon le numero de gestion ou le SIREN que la ligne montre.
// « Vérifier » et « Valider le lot » jouent d'abord, sur les champs communs puis sur CHAQUE ligne, les controles de la saisie unitaire
// (controleChamp, etapes obligatoires : lot 1) ; une ligne fautive reste en rouge et ne part pas, les autres partent. Le pont
// (EcranGenere.Lot) joue alors l'ECRIVAIN DE LA SAISIE UNITAIRE ligne par ligne, chacune dans sa transaction (route RoutesEcransGeneres.
// Lots) : aucune regle metier n'est recopiee ici. Chaque ligne rend son resultat : ecrite (verrouillee, son message), ou refusee en
// rouge -- ses champs en rouge quand l'ecrivain les nomme, sinon la ligne avec son message. Les lignes refusees restent dans la grille :
// corrigees, « Valider le lot » ne renvoie qu'elles (une ligne ecrite ne repart jamais).
// LE PROGRAMME ROUVERT (plan-faba250a, lot 3, 22/12/2026) : les champs communs, le collage et les lignes A ECRIRE reviennent, dans le meme lot (son
// identifiant). Une ligne ecrite, un compte rendu, une erreur restent a l'ecran mais ne se gardent pas ; une ligne venue de la liste garde
// l'identifiant de celle-ci, jamais son nom. Parties sans reponse (RIG ferme pendant l'envoi), elles sont « À vérifier », et ne repartent que sur « Renvoyer ».

import { useContext, useEffect, useMemo, useRef, useState, type ReactNode } from 'react'
import { useBrouillon, useFinDeSaisie, useRepere } from '../../brouillons'
import { appeler } from '../../pont'
import { BarreSelection, EnteteListe, ListeModerne, PiedListe, PointEtat, type Teinte } from '../../composants/ListeModerne'
import type { ChampEcranVue, DescripteurEcranVue, LigneEcranVue, MarcheEcranVue } from '../../plan/types'
import { EcranVisible } from '../../plan/visibilite'
import { auSingulier,
  SAISIES_QUI_RESTENT,
  Annonce, ChampSaisie, BlocDeChamps, Provenance, SectionsEnBlocs, TableLignes, actionsCopieLignes, cleChamp, clesDesLignes, controleChamp, controlerSections, estNumeroGestion,
  estSiren, manquantes, objetDeCle, obligatoire, partiesDe, refus, resultatInconnu, saisissable, sansFichiers, useAnnonce, useCocheesVisibles, useEnvois, useErreurs, versLaBase,
  type Erreurs, type LignesTenues, type ResultatGesteVue, type Saisies,
} from './commun'
import { ChoixDuDossier } from './choixDuDossier'
import { etapesSelon, regleChoisie, saisiesMontrees } from './etapesSelon'
import { useRechercheEtFacettes } from './facettes'
import { SANS_CRITERE } from './FicheParLot'
import { Intitule } from '../../composants/Vignette'

/** Le resultat d'une ligne du lot (Contrats ResultatLigneLot) : celui de son geste unitaire. */
export interface ResultatLigneLotVue { cle: string; resultat: ResultatGesteVue }
/** Ce que le pont rend pour un lot (Contrats ResultatLot) : chaque ligne, dans l'ordre. */
export interface ResultatLotVue { lignes: ResultatLigneLotVue[] }

/** Un champ propre a chaque ligne : son etape, le champ, sa cle « Etape › Libelle ». */
export interface ChampLigne { etape: MarcheEcranVue; champ: ChampEcranVue; cle: string }

/** Les champs propres a chaque ligne : ceux que le descripteur nomme (champsParLigne), sinon ceux de la premiere etape. */
export function champsParLigne(d: DescripteurEcranVue): ChampLigne[] {
  const etapes = partiesDe(d)
  const tous = etapes.flatMap((e) => e.champs.filter((c) => c.type !== 'Tableau').map((c) => ({ etape: e, champ: c, cle: cleChamp(e.titre, c.libelle) })))
  const voulues = d.champsParLigne?.length ? d.champsParLigne : tous.filter((x) => x.etape === etapes[0]).map((x) => x.cle)
  return tous.filter((x) => voulues.includes(x.cle))
}

/** Les etapes communes : chaque etape sans ses champs par ligne ; une etape qui n'a plus rien a saisir disparait. */
function etapesCommunes(d: DescripteurEcranVue, parLigne: ChampLigne[]): MarcheEcranVue[] {
  const cles = new Set(parLigne.map((x) => x.cle))
  return partiesDe(d)
    .map((e) => ({ ...e, champs: e.champs.filter((c) => !cles.has(cleChamp(e.titre, c.libelle))) }))
    .filter(saisissable)
}

/** Une valeur collee, telle qu'un champ la tient : une date jj/mm/aaaa en aaaa-mm-jj (le champ date), une case en « oui » ou vide. */
function versSaisie(c: ChampEcranVue, brut: string): string {
  const v = brut.trim()
  if (c.type === 'Date') {
    const m = /^(\d{1,2})\/(\d{1,2})\/(\d{4})$/.exec(v)
    return m ? `${m[3]}-${m[2]!.padStart(2, '0')}-${m[1]!.padStart(2, '0')}` : v
  }
  if (c.type === 'Case') return /^(oui|o|x|1|true|vrai)$/i.test(v) ? 'oui' : ''
  return v
}

/** Les lignes d'une liste collee, cellule par cellule. Un seul champ par ligne : une valeur par ligne, ou separees par « , » « ; » ou
 *  une tabulation ; plusieurs : une ligne par objet, ses cellules separees par une tabulation (copier d'Excel) ou par « ; ». */
export function lireCollage(texte: string, colonnes: number): string[][] {
  const lignes = texte.split(/\r?\n/).filter((l) => l.trim() !== '')
  if (colonnes <= 1) return lignes.flatMap((l) => l.split(/[\t,;]/)).map((v) => v.trim()).filter((v) => v !== '').map((v) => [v])
  return lignes.map((l) => l.split(/\t|;/).map((v) => v.trim()))
}

/** Ce qu'une ligne cochee donne au champ par ligne x : ce qu'elle apporte a la saisie (LigneLue.Saisies, lot 19 du plan-0b5d53ce) -- et
 *  rien d'autre : son lecteur a choisi (le numero de gestion d'un depot DCA, pas le SIREN qu'elle montre, qui designe le DERNIER dossier de ce
 *  SIREN) --, sinon le numero de gestion (« 2001B26001 ») ou le SIREN qu'elle MONTRE (nom, precisions, cellules) ; '' sinon. */
const NUMERO_MONTRE = /\b\d{1,4}[A-Za-z]{1,2}\d{1,5}\b/
const SIREN_MONTRE = /\b\d{3} ?\d{3} ?\d{3}\b/
// fix-ok: cause mesuree par vitest (OuvrirEtPreremplir.test.tsx, 04/12/2026) -- une ligne DCA qui apportait son numero de gestion recevait AUSSI
// le SIREN qu'elle montre (repli par champ) : deux valeurs qui peuvent designer deux dossiers ; ce qu'elle apporte vaut seul.
function valeurMontree(x: ChampLigne, l: LigneEcranVue): string {
  if (l.saisies && Object.keys(l.saisies).length > 0) return l.saisies[x.cle]?.trim() ?? ''
  const texte = [l.nom, l.precisions, ...(l.valeurs ?? [])].join(' · ')
  const motif = estNumeroGestion(x.champ.libelle) ? NUMERO_MONTRE : estSiren(x.champ.libelle) ? SIREN_MONTRE : null
  return motif?.exec(texte)?.[0] ?? ''
}

/** Ou en est une ligne du lot. */
type EtatRang = 'a-valider' | 'verifiee' | 'ecrite' | 'refusee' | 'demonstration' | 'interrompue'
const ETATS: Record<EtatRang, { libelle: string; teinte: Teinte }> = {
  'a-valider': { libelle: 'À valider', teinte: 'gris' },
  verifiee: { libelle: 'Contrôles passés', teinte: 'bleu' },
  ecrite: { libelle: 'Écrite', teinte: 'vert' },
  refusee: { libelle: 'À corriger', teinte: 'rouge' },
  demonstration: { libelle: 'Démonstration', teinte: 'orange' },
  interrompue: { libelle: 'À vérifier', teinte: 'orange' },
}

/** Une ligne du lot : son repere (rendu avec son resultat : L1, L2... dans l'ordre d'ajout), ses valeurs propres, la cle de la ligne cochee d'ou
 *  elle vient (clesDesLignes). C'est ce qui se garde. */
interface LigneDuLot { cle: string; valeurs: Saisies; ligne?: string }
/** Ce que le dernier envoi en a dit. erreurs : par cle de champ par ligne, et '' pour la ligne entiere. */
interface CompteRenduLigne { etat: EtatRang; message?: string; erreurs: Erreurs }
/** Une ligne de la grille ; repere : la ligne cochee, telle que la liste la montre. */
interface Rang extends LigneDuLot, CompteRenduLigne { repere?: string }
const numeroDe = (r: LigneDuLot) => Number(r.cle.slice(1))

const remplies = (s: Saisies) => Object.fromEntries(Object.entries(s).filter(([, v]) => v.trim() !== ''))
const pluriel = (n: number, un: string, des: string) => `${n} ${n > 1 ? des : un}`
/** Le premier element en erreur de la grille ou des champs communs (comme useErreurs). */
const PREMIERE_ERREUR = '[aria-invalid="true"], .rig-eg-section--erreur :is(input, select, textarea), tr.rig-eg-ligne--erreur'

/** Le choix du mode d'une Saisie : un dossier, ou par lot. */
export function ChoixMode({ parLot, basculer }: { parLot: boolean; basculer: (parLot: boolean) => void }) {
  return (
    <div className="rig-eg-mode" role="group" aria-label="Mode de saisie">
      <button type="button" className="rig-lm-outil" aria-pressed={!parLot} onClick={() => basculer(false)}>Un dossier</button>
      <button type="button" className="rig-lm-outil" aria-pressed={parLot} onClick={() => basculer(true)}>Par lot</button>
    </div>
  )
}

/**
 * Le mode « Par lot » d'une forme, a cote de son mode « Un dossier » : une fois ouvert il reste monte, cache quand l'agent revient au
 * dossier seul. Son lot (lignes, champs communs, cases, identifiant) l'attend tel quel ; le mode « Un dossier », lui, a son etat dans la forme.
 */
export function ModeParLot({ ouvert, children }: { ouvert: boolean; children: ReactNode }) {
  const visible = useContext(EcranVisible)
  const vu = useRef(false)
  vu.current ||= ouvert
  if (!vu.current) return null
  return (
    <EcranVisible.Provider value={visible && ouvert}>
      <div style={{ display: ouvert ? 'contents' : 'none' }}>{children}</div>
    </EcranVisible.Provider>
  )
}

export function SaisieParLot({ d, lues, mode }: { d: DescripteurEcranVue; lues: LignesTenues; mode: ReactNode }) {
  const { vue, lignes, relire } = lues
  const toutes = partiesDe(d)
  const groupe = d.groupes[0] ?? d.titre
  const [communes, poserCommunes] = useBrouillon<Saisies>('lot : champs communs', {}, { ...SAISIES_QUI_RESTENT, jamaisGarde: sansFichiers(toutes) })
  // Ce que montre et exige la valeur commune choisie (d.regleSelon, etapesSelon.ts) ; sans regle, l'ecran du descripteur.
  const regle = regleChoisie(d, useContext(ChoixDuDossier), (k) => communes[k])
  const montre = useMemo(() => (regle ? { ...d, marches: etapesSelon(partiesDe(d), regle, (k) => communes[k]) } : d), [d, regle, communes])
  const etapes = partiesDe(montre)
  const parLigne = useMemo(() => champsParLigne(montre), [montre])
  const communesEtapes = useMemo(() => etapesCommunes(montre, parLigne), [montre, parLigne])
  const [aEcrire, poserAEcrire] = useBrouillon<LigneDuLot[]>('lot : lignes', [])
  // Les lignes ecrites restent sous les yeux de l'agent, verrouillees ; elles ne reviennent pas.
  const [ecritesIci, poserEcrites] = useState<LigneDuLot[]>([])
  const [comptesRendus, poserComptesRendus] = useState<Readonly<Record<string, CompteRenduLigne>>>({})
  const envois = useEnvois('lot : lignes : envoi')
  const finir = useFinDeSaisie()
  const [collage, poserCollage] = useBrouillon('lot : collage', '')
  // La liste du greffe se filtre comme celle de la fiche par lot (plan-d19f5870, lot 7) : les lignes cochees sont resserrees sur les
  // lignes affichees, un filtre ne laisse jamais une ligne masquee partir dans le lot.
  const [texte, poserTexte] = useRepere('lot : recherche', '')
  const { visibles, filtre, etablie, facettes } = useRechercheEtFacettes(d, lues, texte, SANS_CRITERE, { garde: 'lot : filtres' })
  // Toute ligne se coche (voir la liste, plus bas). Cocher ne commence pas la saisie : c'est l'ajouter au lot.
  const coches = useCocheesVisibles('lot : lignes à ajouter', lues, visibles, etablie, { cochable: () => true, commence: false })
  const { choisies } = coches
  // Ce que montre la ligne cochee d'ou vient une ligne du lot : relue dans la liste, ou telle que l'agent l'a cochee.
  const reperesIci = useRef(new Map<string, string>())
  const repereDe = (l: LigneEcranVue) => (l.precisions ? `${l.nom} · ${l.precisions}` : l.nom)
  const cles = clesDesLignes(vue, lignes)
  const repere = (cle: string): string => {
    const lue = lignes.find((l) => cles.get(l.i) === cle)
    if (lue) reperesIci.current.set(cle, repereDe(lue))
    return reperesIci.current.get(cle) ?? (etablie ? `${objetDeCle(cle)?.id ?? 'Ligne cochée'}, plus dans la liste` : '…')
  }
  const interrompu = (r: LigneDuLot) => envois.interrompues.includes(r.cle)
  const rangs: Rang[] = [
    ...aEcrire.map((r): Rang => ({ ...r, ...(interrompu(r)
      ? { etat: 'interrompue', erreurs: {}, message: 'Envoi resté sans réponse : vérifiez dans les saisies du greffe si elle est écrite, puis retirez-la ou renvoyez-la.' }
      : comptesRendus[r.cle] ?? { etat: 'a-valider', erreurs: {} }) })),
    ...ecritesIci.map((r): Rang => ({ ...r, erreurs: {}, ...comptesRendus[r.cle], etat: 'ecrite' })),
  ].sort((a, b) => numeroDe(a) - numeroDe(b)).map((r) => (r.ligne === undefined ? r : { ...r, repere: repere(r.ligne) }))
  const [occupe, poserOccupe] = useState(false)
  const [facultativesOuvertes, poserFacultativesOuvertes] = useState(false)
  const [annonce, annoncer] = useAnnonce()
  const rouges = useErreurs()
  const suivant = useRef(0)
  // L'IDENTIFIANT DU LOT (lot 52 du plan-0b5d53ce, 12/12/2026) : le meme pour chaque envoi tant que le lot n'est pas ferme, si bien qu'une ligne
  // rouge corrigee puis revalidee rejoint les lignes deja ecrites (la demande mere et la facture uniques d'un lot d'inscriptions, PROC_CINSM.cs:
  // 382-438). Avant, le pont en tirait un a chaque clic (Pont/EcranGenere.cs, Guid.NewGuid) : la ligne corrigee partait dans un autre lot. Un envoi
  // FERME le lot quand l'ecran ne retient aucune ligne en rouge ; toutes ses lignes ecrites, le lot suivant prend un nouvel identifiant.
  // Il est garde : rouvert apres une fermeture, le lot commence est toujours le meme. Vide : aucun envoi n'est encore parti.
  const [identifiantLot, poserIdentifiantLot] = useRepere('lot : identifiant', '')
  // Apres un envoi qui laisse des lignes en rouge : l'agent sur la premiere (useErreurs ne suit que les champs communs).
  const [tour, poserTour] = useState(0)
  useEffect(() => {
    if (tour === 0) return
    const cible = rouges.racine.current?.querySelector<HTMLElement>(PREMIERE_ERREUR)
    cible?.focus()
    cible?.scrollIntoView?.({ block: 'center' })
  }, [tour, rouges.racine])

  const neuf = (valeurs: Saisies, ligne?: string): LigneDuLot => {
    // Apres celles qui sont revenues : deux lignes de meme repere se corrigeraient ensemble.
    suivant.current = Math.max(suivant.current, ...rangs.map(numeroDe)) + 1
    return { cle: `L${suivant.current}`, valeurs, ...(ligne ? { ligne } : {}) }
  }
  const memesValeurs = (a: Saisies, b: Saisies) => parLigne.every((x) => (a[x.cle] ?? '').trim() === (b[x.cle] ?? '').trim())
  // Ajoute des lignes au lot ; une ligne identique a une ligne deja la (memes champs par ligne) n'est pas ajoutee deux fois.
  const ajouter = (neuves: LigneDuLot[]): number => {
    const gardees: LigneDuLot[] = []
    for (const r of neuves)
      if (![...rangs, ...gardees].some((x) => memesValeurs(x.valeurs, r.valeurs) && x.ligne === r.ligne)) gardees.push(r)
    poserAEcrire((avant) => [...avant, ...gardees])
    return neuves.length - gardees.length
  }

  const ajouterCollage = () => {
    const lus = lireCollage(collage, parLigne.length)
    if (lus.length === 0) { annoncer({ refus: 'Rien à ajouter : collez une valeur par ligne.' }); return }
    const doublons = ajouter(lus.map((cellules) =>
      neuf(Object.fromEntries(parLigne.map((x, k) => [x.cle, versSaisie(x.champ, cellules[k] ?? '')]).filter(([, v]) => v !== '')))))
    poserCollage('')
    annoncer(`${pluriel(lus.length - doublons, 'ligne ajoutée', 'lignes ajoutées')} au lot${doublons > 0 ? ` ; ${pluriel(doublons, 'doublon ignoré', 'doublons ignorés')}` : ''}.`)
  }
  const ajouterCochees = () => {
    const doublons = ajouter(choisies.map((l) =>
      neuf(Object.fromEntries(parLigne.map((x) => [x.cle, valeurMontree(x, l)]).filter(([, v]) => v !== '')),
        cles.get(l.i))))
    coches.vider()
    annoncer(`${pluriel(choisies.length - doublons, 'ligne cochée ajoutée', 'lignes cochées ajoutées')} au lot${doublons > 0 ? ` ; ${pluriel(doublons, 'doublon ignoré', 'doublons ignorés')}` : ''}.`)
  }
  // Corriger une ligne efface son rouge (le champ, et le refus de la ligne entiere) : elle repart au prochain envoi.
  const changerRang = (cle: string, champ: string, v: string) => {
    poserAEcrire((avant) => avant.map((r) => (r.cle === cle ? { ...r, valeurs: { ...r.valeurs, [champ]: v } } : r)))
    poserComptesRendus((avant) => ({ ...avant, [cle]: {
      ...avant[cle], etat: 'a-valider', erreurs: Object.fromEntries(Object.entries(avant[cle]?.erreurs ?? {}).filter(([k]) => k !== champ && k !== '')),
    } }))
  }
  const changerCommun = (cle: string, v: string) => {
    poserCommunes((avant) => ({ ...avant, [cle]: v }))
    rouges.retirer(cle, cle.split(' › ')[0]!)
  }

  // LES CONTROLES AVANT L'ENVOI, ceux de la saisie unitaire (FormeSaisie.tsx) : les champs communs, puis chaque ligne -- ses champs, et
  // une etape obligatoire sans aucun champ rempli (communs et siens reunis). Une etape toute commune se controle sur les champs communs.
  const avecLigne = (e: MarcheEcranVue) => parLigne.some((x) => x.etape.titre === e.titre)
  // UNE DECISION N'EST PAS UNE VALIDATION (FormeSaisie.tsx, lot 11 du plan-0b5d53ce) : une Décision commune (réclamer, refuser, mettre
  // en attente plusieurs demandes d'un coup) n'exige pas les champs de la validation, ni communs ni par ligne ; les formats se controlent,
  // et chaque ligne garde son premier champ a saisir (la demande visee). L'ecrivain met en rouge ce qui lui manque, ligne par ligne.
  const decision = (communes[cleChamp('Réclamation ou refus', 'Décision')] ?? '').trim() !== ''
  // fix-ok: lu le 03/12/2026 (lot 11, 3e reprise) -- une ligne INPI ne partait jamais par lot : controlerCommunes et controlerRang exigeaient
  // la vingtaine de champs obligatoires que le flux INPI a deja poses dans la demande (route /lots : RepriseAsync les prend, bloc du banc).
  // UNE LIGNE QUI PORTE SON OBJET REPRIS (d.repriseParLigne, lot 11 : la demande recue de l'INPI, deja saisie par le flux du guichet
  // unique) part sans les champs obligatoires, ni siens ni communs (les formats se controlent) : l'ecrivain prend ceux de l'objet et met en
  // rouge, sur la ligne, ce qu'il ne porte pas. Les champs communs ne s'allegent que si TOUTES les lignes a envoyer portent leur objet.
  const reprise = d.repriseParLigne ?? null
  const reprend = (r: Rang) => reprise !== null && (r.valeurs[reprise] ?? '').trim() !== ''
  const controlerCommunes = (allegees: boolean): Erreurs => {
    const e: Record<string, string> = {
      ...controlerSections(communesEtapes, (s, c) => ({ valeur: communes[cleChamp(s.titre, c.libelle)] ?? '', saisie: true }), !allegees),
    }
    if (!allegees)
      for (const titre of manquantes(etapes.filter((x) => !avecLigne(x)), communes))
        if (!Object.keys(e).some((k) => k.startsWith(`${titre} › `))) e[titre] = obligatoire(titre)
    return e
  }
  const vide = (r: Rang) => r.ligne === undefined && parLigne.every((x) => (r.valeurs[x.cle] ?? '').trim() === '')
  const controlerRang = (r: Rang): Erreurs => {
    const e: Record<string, string> = {}
    const allegee = decision || reprend(r)
    for (const x of parLigne) {
      // Un champ masque par sa case (visibleSi : la case de son etape, commune ou de la ligne) ne se controle pas, comme dans la saisie
      // unitaire (controlerSections, commun.tsx). fix-ok: mesure sur le bureau cache (lot 56, 12/12/2026) -- une MB1 de capital par lot
      // refusait chaque ligne « « Nouvelle dénomination » est obligatoire. » sans la case DENO cochee (SaisieParLot.test, rouge puis vert).
      if (x.champ.visibleSi) {
        const commande = cleChamp(x.etape.titre, x.champ.visibleSi)
        if ((r.valeurs[commande] ?? communes[commande] ?? '') !== 'oui') continue
      }
      const m = controleChamp(allegee ? { ...x.champ, obligatoire: false } : x.champ, r.valeurs[x.cle] ?? '')
      if (m) e[x.cle] = m
    }
    // Une ligne venue d'une ligne cochee sans valeur lisible : son premier champ est a saisir.
    if (parLigne.every((x) => (r.valeurs[x.cle] ?? '').trim() === '') && parLigne[0]) e[parLigne[0].cle] ??= obligatoire(parLigne[0].champ.libelle)
    if (!allegee)
      for (const titre of manquantes(etapes.filter(avecLigne), { ...communes, ...r.valeurs }))
        if (!Object.keys(e).some((k) => k.startsWith(`${titre} › `))) e[''] = obligatoire(titre)
    return e
  }

  /** Ce qu'un refus de l'ecrivain met en rouge sur la ligne : ses champs par ligne, sinon la ligne (un champ commun y est cite). */
  const clesParLigne = new Set(parLigne.map((x) => x.cle))
  const repartir = (r: ResultatGesteVue): { ligne: Erreurs; communes: Erreurs } => {
    const ligne: Record<string, string> = {}
    const communesFautives: Record<string, string> = {}
    const joindre = (o: Record<string, string>, k: string, m: string) => { o[k] = o[k] ? `${o[k]} ${m}` : m }
    for (const x of r.erreurs ?? []) {
      if (!x.id && clesParLigne.has(x.champ)) joindre(ligne, x.champ, x.message)
      else {
        joindre(ligne, '', x.champ ? `« ${x.champ} » : ${x.message}` : x.message)
        if (!x.id && x.champ) communesFautives[x.champ] = x.message
      }
    }
    if (Object.keys(ligne).length === 0) ligne[''] = r.message
    return { ligne, communes: communesFautives }
  }

  const envoyer = async (verifier: boolean) => {
    const geste = verifier ? 'Vérifier' : 'Valider le lot'
    const aJouer = rangs.filter((r) => r.etat !== 'ecrite' && r.etat !== 'interrompue' && !vide(r))
    const aVerifier = rangs.filter((r) => r.etat === 'interrompue').length
    if (aJouer.length === 0 && aVerifier > 0) {
      annoncer({ refus: `${geste} : ${pluriel(aVerifier, 'ligne à vérifier', 'lignes à vérifier')} d’abord, dans les saisies du greffe ; rien n’est envoyé.` })
      return
    }
    if (aJouer.length === 0) {
      annoncer({ refus: `${geste} : aucune ligne à envoyer — collez des numéros, ajoutez une ligne ou cochez des lignes de la liste.` })
      return
    }
    const fautesCommunes = controlerCommunes(decision || aJouer.every(reprend))
    rouges.poser(fautesCommunes)
    if (Object.keys(fautesCommunes).length > 0) {
      annoncer({ refus: `${geste} : ${pluriel(Object.keys(fautesCommunes).length, 'champ commun', 'champs communs')} à corriger, en rouge : rien n’est envoyé.` })
      return
    }
    const fautives = new Map<string, Erreurs>()
    for (const r of aJouer) {
      const e = controlerRang(r)
      if (Object.keys(e).length > 0) fautives.set(r.cle, e)
    }
    const parties = aJouer.filter((r) => !fautives.has(r.cle))
    poserComptesRendus((avant) => ({ ...avant, ...Object.fromEntries([...fautives].map(([cle, erreurs]) =>
      [cle, { etat: 'refusee', erreurs, message: 'À corriger avant l’envoi.' } satisfies CompteRenduLigne])) }))
    const nonParties = fautives.size > 0 ? ` ; ${pluriel(fautives.size, 'ligne à corriger', 'lignes à corriger')}, en rouge, non ${fautives.size > 1 ? 'envoyées' : 'envoyée'}` : ''
    if (parties.length === 0) {
      annoncer({ refus: `${geste} : ${pluriel(fautives.size, 'ligne à corriger', 'lignes à corriger')}, en rouge : rien n’est envoyé.` })
      poserTour((t) => t + 1)
      return
    }
    if (!versLaBase(vue, { type: 'Creer', groupe, ids: [], valeurs: {} })) {
      annoncer(refus(geste, ': rien n’est enregistré dans la base, le lot reste à l’écran'))
      return
    }
    poserOccupe(true)
    // Cet envoi ferme le lot si l'ecran ne retient aucune ligne : le serveur le dit a la derniere ligne, si toutes celles d'avant sont ecrites.
    const fin = fautives.size === 0 && aVerifier === 0
    const identifiant = identifiantLot || crypto.randomUUID()
    if (!verifier) { poserIdentifiantLot(identifiant); envois.partir(parties.map((r) => r.cle)) }
    let lot: ResultatLotVue | null
    try {
      lot = await appeler<ResultatLotVue>('EcranGenere.Lot', d.code, groupe, 'Creer', null, remplies(saisiesMontrees(toutes, etapes, communes)),
        parties.map((r) => ({ cle: r.cle, ids: [], valeurs: remplies(saisiesMontrees(toutes, etapes, r.valeurs)) })), verifier, identifiant, fin)
    } catch {
      lot = null
    } finally {
      poserOccupe(false)
    }
    const ecritesDuLot = new Set(verifier ? [] : lot?.lignes.filter((x) => x.resultat.fait).map((x) => x.cle))
    if (ecritesDuLot.size > 0) {
      finir()
      poserAEcrire((avant) => avant.filter((r) => !ecritesDuLot.has(r.cle)))
      poserEcrites((avant) => [...avant, ...parties.filter((r) => ecritesDuLot.has(r.cle)).map(({ cle, valeurs, ligne }) => ({ cle, valeurs, ...(ligne ? { ligne } : {}) }))])
    }
    const enDoute = lot?.lignes.filter((x) => resultatInconnu(x.resultat)).map((x) => x.cle) ?? []
    if (!verifier) { envois.revenir(parties.map((r) => r.cle).filter((c) => !enDoute.includes(c))); envois.douter(enDoute) }
    if (lot === null) { annoncer(refus(geste, ': le pont n’a pas répondu, rien n’est enregistré')); return }

    const parCle = new Map(lot.lignes.map((x) => [x.cle, x.resultat]))
    const communesFautives: Record<string, string> = {}
    let ecrites = 0, verifiees = 0, refusees = 0, demonstrations = 0
    const apres = (r: Rang): CompteRenduLigne => {
      const res = parCle.get(r.cle)
      if (!res) return { etat: r.etat, erreurs: r.erreurs, ...(r.message ? { message: r.message } : {}) }
      if (res.sansEcrivain) { demonstrations++; return { etat: 'demonstration', message: res.message, erreurs: {} } }
      if (res.fait) { ecrites++; return { etat: 'ecrite', message: res.message, erreurs: {} } }
      if (res.controlesPasses) { verifiees++; return { etat: 'verifiee', message: res.message, erreurs: {} } }
      refusees++
      const { ligne, communes: c } = repartir(res)
      Object.assign(communesFautives, c)
      return { etat: 'refusee', message: res.message, erreurs: ligne }
    }
    const rendus = Object.fromEntries(parties.map((r) => [r.cle, apres(r)]))
    poserComptesRendus((avant) => ({ ...avant, ...rendus }))
    if (Object.keys(communesFautives).length > 0) rouges.poser(Object.fromEntries(
      Object.entries(communesFautives).filter(([cle]) => communesEtapes.some((e) => cle.startsWith(`${e.titre} › `)))))
    const faits = verifier
      ? `${pluriel(verifiees, 'ligne passe', 'lignes passent')} les contrôles`
      : `${pluriel(ecrites, 'ligne écrite', 'lignes écrites')}`
    const refusDuLot = refusees > 0 ? ` ; ${pluriel(refusees, 'ligne refusée', 'lignes refusées')}, en rouge` : ''
    const demo = demonstrations > 0 ? ` ; ${pluriel(demonstrations, 'ligne', 'lignes')} en démonstration, rien d’enregistré` : ''
    const texte = `${geste} : ${faits}${refusDuLot}${nonParties}${demo}.${verifier ? ' Rien n’est écrit.' : ''}`
    annoncer(refusees + fautives.size + demonstrations > 0 ? { refus: texte } : texte)
    // Le lot est ferme : toutes ses lignes ecrites. Les lignes ajoutees ensuite forment un nouveau lot.
    if (!verifier && fin && ecrites > 0 && refusees + demonstrations === 0) poserIdentifiantLot('')
    if (refusees + fautives.size > 0) poserTour((t) => t + 1)
    if (ecrites > 0) relire()
  }

  const retirer = (cle: string) => { poserAEcrire((avant) => avant.filter((r) => r.cle !== cle)); envois.revenir([cle]) }
  // Les etapes communes FACULTATIVES (Pieces jointes, Facturation... de PROC_DCA) se replient. fix-ok: mesure sur le bureau cache le
  // 03/12/2026 (fenetre 1500 x 1000, PROC_DCA par lot) : depliees, elles mettaient la liste a coller a y = 1 370 px (arbre
  // d'accessibilite, « Liste à coller » hors ecran) et la grille plus bas encore, rien du lot a la vue. Elles s'ouvrent d'elles-memes quand l'une a un champ rempli ou en
  // rouge : ce qui part avec le lot, et ce que l'agent doit corriger, restent a la vue.
  const requises = communesEtapes.filter((e) => e.obligatoire)
  const facultatives = communesEtapes.filter((e) => !e.obligatoire)
  const facultativeAMontrer = facultatives.some((e) => [...Object.keys(rouges.erreurs), ...Object.keys(remplies(communes))]
    .some((k) => k === e.titre || k.startsWith(`${e.titre} › `)))
  const ecrites = rangs.filter((r) => r.etat === 'ecrite').length
  const aCorrigerN = rangs.filter((r) => r.etat === 'refusee').length
  const avecRepere = rangs.some((r) => r.repere)
  const nbColonnes = 3 + (avecRepere ? 1 : 0) + parLigne.length
  const libelles = parLigne.map((x) => x.champ.libelle)

  // ROUGE SUR SON CHAMP, PAS LA LIGNE ENTIERE (demande d'origine du lot 2) : un refus qui nomme un champ par ligne ne rougit que sa
  // cellule (le champ et son message dessous) ; seule une erreur de la ligne entiere (erreurs[''] : un refus sans champ, une etape
  // commune manquante) teinte la rangee et ecrit son message dessous.
  // fix-ok: cause lue le 10/12/2026 (repasse du lot 46) -- la rangee prenait rig-eg-ligne--erreur des que la ligne etait refusee, si bien
  // qu'un numero de gestion refuse teintait toute la ligne (fond rouge sur chaque cellule, rig-ecrans-generes.css).
  const rangee = (r: Rang, k: number) => {
    const ecrite = r.etat === 'ecrite'
    const erreurLigne = r.etat === 'refusee' ? r.erreurs[''] ?? null : null
    return [
      <tr key={r.cle} className={`${erreurLigne ? 'rig-eg-ligne--erreur' : ''}${ecrite ? ' rig-eg-parlot__ecrite' : ''}`.trim() || undefined}
          data-etat={r.etat} tabIndex={erreurLigne ? -1 : undefined} aria-label={`Ligne ${k + 1}`}>
        <td className="rig-eg-parlot__rang">{k + 1}</td>
        {avecRepere && <td className="rig-eg-parlot__repere" title={r.repere}>{r.repere ?? ''}</td>}
        {parLigne.map((x) => (
          <td key={x.cle} className={r.erreurs[x.cle] ? 'rig-eg-parlot__cellule rig-eg-parlot__cellule--erreur' : 'rig-eg-parlot__cellule'}>
            <ChampSaisie compact champ={{ ...x.champ, libelle: `${x.champ.libelle}, ligne ${k + 1}` }} valeur={r.valeurs[x.cle] ?? ''}
                         lecture={ecrite || occupe || r.etat === 'interrompue'} erreur={r.erreurs[x.cle]} changer={(v) => changerRang(r.cle, x.cle, v)} />
          </td>
        ))}
        <td><PointEtat teinte={ETATS[r.etat].teinte}>{ETATS[r.etat].libelle}</PointEtat></td>
        <td className="rig-lm-cellule-menu">
          {r.etat === 'interrompue' && <button type="button" className="rig-lm-outil" aria-label={`Renvoyer la ligne ${k + 1}`} title="Elle repartira avec le lot"
                                               disabled={occupe} onClick={() => envois.revenir([r.cle])}>Renvoyer</button>}
          {!ecrite && <button type="button" className="rig-lm-outil" aria-label={`Retirer la ligne ${k + 1}`} title="Retirer du lot"
                              disabled={occupe} onClick={() => retirer(r.cle)}>✕</button>}
        </td>
      </tr>,
      erreurLigne
        ? <tr key={`${r.cle}-erreur`} className="rig-eg-ligne-erreur"><td colSpan={nbColonnes}><span className="rig-eg-ligne__erreur">{erreurLigne}</span></td></tr>
        : null,
      (ecrite || r.etat === 'verifiee' || r.etat === 'demonstration' || r.etat === 'interrompue') && r.message
        ? <tr key={`${r.cle}-message`} className="rig-eg-parlot__message"><td colSpan={nbColonnes}>{r.message}</td></tr>
        : null,
    ]
  }

  return (
    <div className="rig-proc__corps rig-eg" data-forme="Saisie" data-mode="lot" ref={rouges.racine}>
      <ListeModerne etiquette={`${d.titre} — par lot`}>
        <EnteteListe titre={d.titre}
                     synthese={<>Par lot · <b>{rangs.length}</b> {rangs.length > 1 ? 'lignes' : 'ligne'}{ecrites > 0 && <> · {ecrites} écrite{ecrites > 1 ? 's' : ''}</>}
                       {aCorrigerN > 0 && <> · À corriger : {aCorrigerN}</>}</>} mode={mode} />
        <div className="rig-eg-parlot">
          <section className="rig-eg-parlot__communs" aria-label="Champs communs du lot">
            <Intitule balise="h3" className="rig-eg-parlot__titre">Saisis une fois pour tout le lot</Intitule>
            <SectionsEnBlocs sections={requises} saisies={communes} erreurs={rouges.erreurs} changer={changerCommun} />
            {facultatives.length > 0 && (
              <details className="rig-eg-parlot__facultatives" open={facultativesOuvertes || facultativeAMontrer}
                       onToggle={(e) => poserFacultativesOuvertes(e.currentTarget.open)}>
                <summary>Champs communs facultatifs : {facultatives.map((e) => e.titre).join(', ')}</summary>
                <SectionsEnBlocs sections={facultatives} saisies={communes} erreurs={rouges.erreurs} changer={changerCommun} />
              </details>
            )}
          </section>
          <BlocDeChamps titre="Ajouter des lignes au lot"><div className="rig-eg-parlot__coller">
            <label className="rig-saisie-champ rig-saisie-champ--pleine">
              <span className="rig-saisie-champ__libelle">Coller {parLigne.length === 1 ? `des « ${libelles[0]} »` : 'des lignes'}</span>
              <textarea className="rig-saisie-champ__saisie" aria-label="Liste à coller" rows={3} value={collage}
                        placeholder={parLigne.length === 1 ? 'Une valeur par ligne' : `Une ligne par dossier : ${libelles.join(' ; ')} (séparés par une tabulation ou « ; »)`}
                        onChange={(e) => poserCollage(e.target.value)} />
            </label>
            <button type="button" className="rig-lm-outil" disabled={collage.trim() === ''} onClick={ajouterCollage}>Ajouter au lot</button>
          </div></BlocDeChamps>
          <div className="rig-table-cadre">
            <table className="rig-table rig-lm-table rig-eg-table rig-eg-parlot__grille" aria-label="Lignes du lot">
              <thead>
                <tr>
                  <th className="rig-eg-parlot__rang">#</th>
                  {avecRepere && <th>Ligne cochée</th>}
                  {parLigne.map((x) => <th key={x.cle}>{x.champ.libelle}</th>)}
                  <th>Résultat</th>
                  <th aria-label="Retirer" />
                </tr>
              </thead>
              <tbody>
                {rangs.flatMap(rangee)}
                {rangs.length === 0 && (
                  <tr><td colSpan={nbColonnes} className="rig-table__vide">Aucune ligne : collez une liste, ajoutez une ligne, ou cochez des lignes de la liste du greffe.</td></tr>
                )}
              </tbody>
            </table>
          </div>
          <Annonce texte={annonce} />
          <PiedListe>
            <button type="button" className="rig-lm-outil" disabled={occupe} onClick={() => { const ligne = neuf({}); poserAEcrire((avant) => [...avant, ligne]) }}>Ajouter une ligne</button>
            {ecrites > 0 && (
              <button type="button" className="rig-lm-outil" disabled={occupe}
                      onClick={() => poserEcrites([])}>Retirer les lignes écrites</button>
            )}
            <span className="rig-eg-espace" />
            <button type="button" className="rig-lm-outil" disabled={occupe} onClick={() => void envoyer(true)}
                    title="Joue les contrôles de RIG v2 sur chaque ligne, sans rien écrire">Vérifier</button>
            <button type="button" className="rig-lm-outil rig-lm-outil--fort" disabled={occupe} onClick={() => void envoyer(false)}
                    title={`Dans RIG v2 : « ${d.valider} », pour chaque ligne`}>{occupe ? 'Envoi…' : 'Valider le lot'}</button>
          </PiedListe>
        </div>
      </ListeModerne>

      <ListeModerne etiquette={`Saisies du greffe — ${d.titre}`}>
        <EnteteListe titre="Saisies du greffe"
                     synthese={<><b>{filtre ? `${visibles.length} sur ${lignes.length}` : lignes.length}</b> {auSingulier(d.sujet, lignes.length)}
                       {choisies.length > 0 && <> · {choisies.length} cochée{choisies.length > 1 ? 's' : ''}</>}</>}
                     filtre={{ valeur: texte, changer: poserTexte, indication: d.recherche }} facettes={facettes} />
        {vue && <Provenance vue={vue} />}
        {/* Ici une ligne cochee n'est pas la cible d'un geste : elle APPORTE son dossier au lot (valeurMontree). Toute ligne se coche donc, deposee,
            en reclamation ou refusee comprise -- un autre exercice du meme dossier, la reponse a une reclamation : l'ecrivain controle chaque
            ligne. fix-ok: mesure sur le bureau cache le 04/12/2026 (PROC_DCA, copie de dev 3801) -- les 829 demandes DCA etaient toutes figees
            (reclamation, depose, refuse) : aucune ne se cochait, le pre-remplissage ne servait jamais. */}
        <TableLignes d={d} vue={vue} lignes={visibles} total={lignes.length}
                     cases={coches} />
        {coches.reprise}
        {/* La barre noire de selection sous la liste, a la place du bouton du pied (decision du 09/12/2026 avec le chef du plan-0b5d53ce,
            conv-2427). */}
        <BarreSelection nombre={choisies.length} vider={coches.vider}
                        actions={[{ libelle: 'Ajouter les lignes cochées au lot', fort: true, agir: ajouterCochees },
                                  ...actionsCopieLignes(d, () => choisies)]} />
      </ListeModerne>
    </div>
  )
}
