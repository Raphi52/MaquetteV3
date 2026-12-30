// Ecran PROC_PARAMETRES « Paramètres » : ecran NEUF de la V3 (demande du 09/12/2026 : « ajoute une vue settings » et y mettre le
// choix du scanner, ceux qui ne marcheront pas en rouge avec la raison). Sans ecran a lui dans RIG v2 : l'ancien RIG reglait le
// scanner par defaut dans la fiche de l'agent (UTILISATEUR.UTLST_SCANNER_DEFAUT).
//
// La liste vient du pont (Pont/EcranParametres.cs) : les scanners du greffe (table SCANNER de RIG v2), puis ceux que Windows connait
// sur ce poste et que le greffe ne declare pas. Un scanner qui ne marchera pas -- desactive pour le greffe, muet sur le reseau, en
// panne pour Windows, inconnu de RIG -- ne se choisit pas, et la raison s'affiche. Le scanner choisi est une preference de l'agent
// (AccueilEtat.Scanner) : il le retrouve sur un autre serveur RDS. Il est aussi ecrit dans sa fiche RIG v2 (UTLST_SCANNER_DEFAUT)
// pour la numerisation de RIG v2 ; si elle ne l'a pas pris, la raison s'affiche sous « Votre scanner ».
//
// LES QUATRE ETAPES ET LA RECHERCHE SUR LE RESEAU (demande du 10/12/2026 : « B plus bouton pour lancer un scan des scanners et
// imprimantes »). Chaque appareil porte ses etapes -- Réseau, Pilote, Déclaré, Activé : franchie, manquante, non verifiable --, le
// conseil pour la premiere qui manque, et le geste qui la franchit quand l'ecran le peut : « Tester » (relit, un appareil muet),
// « Activer » (agent d'Amitel) et « Installer le pilote » (une imprimante sans file Windows : Windows la cree, avec un compte
// administrateur -- demande du 10/12/2026, « faut un bouton pour installer le pilote ») puis « Déclarer à RIG » (une imprimante
// installee que RIG ne connait pas : le serveur l'ajoute aux imprimantes du greffe, agent d'Amitel -- « oui fais ça »). Pareil pour
// les scanners (demande du 10/12/2026) : « Installer le pilote » d'un Canon DR-S installe le pilote de Canon SANS son assistant et
// enregistre le scanner par son adresse (un seul accord administrateur ; « c mieu de passer par CLI sans faire chier le user »),
// puis la liste se relit : l'etape PILOTE y passe au vert ; « Déclarer à RIG » ajoute un scanner
// trouve aux scanners du greffe sous le nom que son pilote lui donne. « Relire la liste » relit aussi ce que la recherche sait du
// poste : un pilote installe entre-temps s'y voit. Le bouton « Rechercher les scanners et imprimantes » parcourt les plages d'adresses (proposees par le
// pont : le reseau de ce poste et celui des scanners du greffe ; modifiables) ; l'ecran relit l'etat toutes les 400 ms et montre les
// appareils au fur et a mesure. « Ajouter par adresse » teste une seule adresse et l'ajoute, meme si ce n'est ni un scanner ni une
// imprimante. Une fois la recherche lancee, la liste ne montre QUE ce qu'elle a trouve sur le reseau (demande du 10/12/2026) : les
// scanners declares au greffe ou installes sur ce poste qu'elle n'a pas trouves sont masques, un bouton les remontre (lignesDe).
// Les multifonctions sont dans les deux onglets, en bas, chacune avec les etapes du role de l'onglet (roleDe).
//
// LA MISE EN PAGE (/draft de conv-2429, 10/12/2026 : « implémenter 3+5 », tour 5 « Anneaux + Accordéon ») :
//   - de la 3 « Bandeau d'anneaux » : une bande sombre au-dessus de la liste porte les deux onglets, Scanners et Imprimantes ;
//     chacun a un ANNEAU qui montre la part reelle de prets (vert), a regler (orange) et introuvables (rouge) -- il se remplit
//     pendant la recherche -- et ses trois compteurs. La liste prend toute la largeur, triee par etat (prets d'abord), chaque
//     ligne alignant a droite ses etapes en initiales (R P D A) et son etat en un mot ;
//   - de la 5 « Frise d'étapes » : la ligne ouverte montre les quatre etapes en FRISE reliee, celle qui bloque en orange, ce qui
//     bloque, le conseil et le geste juste dessous. N ouvre la prochaine ligne a regler (Maj+N la precedente).
// LE HAUT (/draft de conv-2470, 11/12/2026 : « implémente noir mais moderniser les boutons », proposition 4 « Bloc noir ») : le
// scanner choisi (un voyant dit s'il marche), les plages et la recherche passent dans le noir de la bande des onglets, qu'ils
// coiffent : un seul bloc sombre. « Ajouter par adresse » y est un bouton qui ouvre son champ sur place (Echap le referme).
// LA LISTE (meme jour : « j'avais draft des belles listes cette semaine ») prend le style des listes du /draft de conv-2427
// (« Capture resserrée ») : une carte par appareil, deux etages, une icone ronde teintee par l'etat, l'etat en pastille et un
// chevron qui tourne quand la carte s'ouvre.
// Le clavier, sur l'ecran (jamais dans un champ) : S et I changent d'onglet, fleches haut et bas parcourent, Espace ouvre ou
// referme, Entree fait le geste de l'etape qui bloque (choisir un scanner pret), T teste ; F5 et F7 relancent la recherche, comme
// dans l'ancien RIG (TOUCHES_RECHERCHE, web/src/plan/clavier.ts).

import { Fragment, useCallback, useEffect, useMemo, useRef, useState, type KeyboardEvent as ToucheReact } from 'react'
import { appeler } from '../pont'
import { ProvenanceEcran, type ModeLecture } from '../provenance'
import { PointEtat } from '../composants/ListeModerne'
import { dansUneSaisie, toucheDeRecherche } from '../plan/clavier'
import { Bloc, Mosaique } from '../composants/Mosaique'
import { Intitule } from '../composants/Vignette'

export type EtatEtape = 'ok' | 'ko' | 'inconnu'

/** Une etape d'un scanner ou d'une imprimante (Réseau, Pilote, Déclaré, Activé). */
export interface EtapeAppareil {
  nom: string
  etat: EtatEtape
  detail: string
}

export interface ScannerPropose {
  /** Le nom de pilote : celui que l'agent retient. */
  nom: string
  /** Ce qui s'affiche (le libelle du greffe, sinon le nom). */
  libelle: string
  groupe: string
  /** Pourquoi il ne marchera pas ; null s'il est utilisable. */
  motif: string | null
  etapes?: EtapeAppareil[] | null
  /** Le conseil pour la premiere etape qui manque. */
  suite?: string | null
  /** Les gestes proposes : 'tester', 'activer', 'installer' (le pilote Canon d'un scanner) ; 'declarer' : les appareils trouves seulement. */
  gestes?: string[] | null
  /** Son adresse reseau, lue dans son nom ; null sans. */
  adresse?: string | null
}

/** L'installation du pilote d'un scanner (Pont/InstallationScanner.cs, ScannerInstalle) : faite, le scanner enregistre (le motif le
 *  dit) ; sinon pourquoi elle ne l'est pas. */
export interface ScannerInstalle {
  installe: boolean
  motif: string | null
}

export interface VueParametres {
  scanners: ScannerPropose[]
  /** Le scanner de l'agent : son choix dans la V3, sinon celui que sa fiche RIG v2 tient deja ; vide s'il n'en a aucun. */
  choisi: string
  mode: ModeLecture
  message: string | null
  /** Pourquoi Windows n'a pas rendu les scanners du poste ; null s'il les a rendus. */
  echecPoste: string | null
  /** Les plages d'adresses que la recherche propose (« 172.20.4.0/22, 172.20.5.0/24 »). */
  plages?: string
  /** L'agent peut activer un scanner (agent d'Amitel). */
  peutActiver?: boolean
}

/** Le choix fait (Pont/EcranParametres.cs, ScannerChoisi). */
export interface ScannerChoisi {
  /** Le scanner retenu pour l'agent. */
  choisi: string
  /** Pourquoi sa fiche RIG v2 ne l'a pas pris (la numerisation de RIG v2 garde l'ancien) ; null s'il y est ecrit. */
  rigV2: string | null
}

/** L'activation d'un scanner (Contrats/EcransMain/LectureScanners.cs, ScannerActive). */
export interface ScannerActive {
  active: boolean
  motif: string | null
}

/** Ce qu'un appareil doit franchir dans un role, scanner ou imprimante (Pont/EcranParametres.cs, RoleAppareil). */
export interface RoleAppareil {
  etapes: EtapeAppareil[]
  suite: string | null
  gestes: string[]
}

/** Un appareil trouve sur le reseau (Pont/EcranParametres.cs, AppareilPropose). */
export interface AppareilPropose {
  adresse: string
  nomReseau: string | null
  /** 'Scanner' | 'Imprimante' | 'Multifonction' | 'Autre'. */
  sorte: string
  libelle: string
  modele: string | null
  services: string[]
  etapes: EtapeAppareil[]
  suite: string | null
  gestes: string[]
  /** Son nom dans les scanners du greffe, s'il y est (celui qu'« Activer » vise). */
  nomGreffe: string | null
  /** Une multifonction : ses etapes comme scanner, et comme imprimante (chaque onglet montre les siennes). */
  commeScanner?: RoleAppareil | null
  commeImprimante?: RoleAppareil | null
}

/** Ou en est la recherche (Pont/EcranParametres.cs, VueRecherche). */
export interface VueRecherche {
  plages: string
  total: number
  faites: number
  appareils: AppareilPropose[]
  /** Les autres appareils trouves, ni scanners ni imprimantes (postes, serveurs), ecartes de la liste. */
  autres: number
  finie: boolean
  echec: string | null
}

/** L'intervalle de relecture de la recherche en cours. */
export const RELECTURE_MS = 400

export type Onglet = 'scanners' | 'imprimantes'

/** Ou en est un appareil : pret (toutes ses etapes franchies), a regler, ou introuvable (muet sur le reseau). */
export type EtatLigne = 'pret' | 'regler' | 'introuvable'

/** Une ligne de la liste : un scanner du pont ou un appareil trouve sur le reseau. */
export interface LigneAppareil {
  cle: string
  libelle: string
  /** Ce qui l'identifie, en petit : le nom de pilote, ou l'adresse, le nom DNS et le modele. */
  detail: string
  etapes: EtapeAppareil[]
  /** Pourquoi il ne marchera pas (scanner du pont) ; null sinon. */
  motif: string | null
  suite: string | null
  gestes: string[]
  etat: EtatLigne
  /** Le scanner du pont, s'il en est un (celui que l'agent choisit). */
  scanner: ScannerPropose | null
  appareil: AppareilPropose | null
  /** Une multifonction (elle scanne et imprime) : dans les deux onglets, en bas de la liste. */
  multifonction: boolean
}

const ORDRE: EtatLigne[] = ['pret', 'regler', 'introuvable']
const TEINTE: Record<EtatEtape, string> = { ok: 'vert', ko: 'rouge', inconnu: 'gris' }
const SIGNE: Record<EtatEtape, string> = { ok: '✓', ko: '✕', inconnu: '?' }
/** La teinte d'une carte (son icone ronde, sa pastille d'etat) : la palette des listes (wwwroot/rig-listes.css, rig-lm-t-*). */
const TEINTE_LIGNE: Record<EtatLigne, string> = { pret: 'vert', regler: 'orange', introuvable: 'rouge' }
const SORTES: Record<Onglet, string[]> = { scanners: ['Scanner', 'Multifonction', 'Autre'], imprimantes: ['Imprimante', 'Multifonction', 'Autre'] }

/** L'etat d'un appareil d'apres ses etapes : muet sur le reseau = introuvable ; une etape manquante ou un motif = a regler. */
export function etatDe(etapes: EtapeAppareil[], motif: string | null): EtatLigne {
  if (etapes.some((e) => e.nom === 'Réseau' && e.etat === 'ko')) return 'introuvable'
  if (motif || etapes.some((e) => e.etat === 'ko')) return 'regler'
  return 'pret'
}

/** L'etat d'un appareil trouve, d'apres les etapes de l'onglet ; un appareil ni scanner ni imprimante (« Autre ») ne sert pas a
 *  RIG : jamais pret. */
function etatAppareil(a: AppareilPropose, etapes: EtapeAppareil[]): EtatLigne {
  const e = etatDe(etapes, null)
  return a.sorte === 'Autre' && e === 'pret' ? 'regler' : e
}

/** Ce qu'un appareil doit franchir dans l'onglet : une multifonction, les etapes de ce role ; les autres, les leurs. */
export function roleDe(onglet: Onglet, a: AppareilPropose): RoleAppareil {
  return (onglet === 'scanners' ? a.commeScanner : a.commeImprimante) ?? { etapes: a.etapes, suite: a.suite, gestes: a.gestes }
}

/** Les scanners du greffe que la recherche a trouves sur le reseau : le nom de pilote (nomGreffe) des appareils qui repondent. */
export function scannersDetectes(appareils: AppareilPropose[]): Set<string> {
  return new Set(appareils.filter((a) => a.nomGreffe && etatDe(a.etapes, null) !== 'introuvable').map((a) => a.nomGreffe!))
}

/** Les lignes d'un onglet, triees par etat (prets, a regler, introuvables), dans l'ordre du pont a l'interieur d'un etat.
 *  Un appareil trouve qui est deja un scanner du greffe (nomGreffe) n'est pas repete : la ligne du pont le porte.
 *  <seulementDetectes> (apres une recherche) : la liste ne garde que ce que la recherche a trouve sur le reseau -- les scanners du
 *  pont (declares au greffe, installes sur ce poste) ne restent que si elle les a trouves a leur adresse (demande du 10/12/2026 :
 *  « faut que la recherche me ressorte que les trucs détectés dans mon réseau » ; la table SCANNER de RIG_DEV en declare 50).
 *  Une MULTIFONCTION est dans les deux onglets, avec les etapes du role de l'onglet (roleDe), et EN BAS de la liste : chaque onglet
 *  commence par ce qui n'est qu'a lui (demande du 10/12/2026 : « quand je click sur scanners ou imprimantes ca doit filtrer la
 *  liste du dessous », choix 3 -- sur le reseau d'Amitel, 5 des 6 premiers appareils de l'onglet Scanners etaient des multifonctions). */
export function lignesDe(onglet: Onglet, scanners: ScannerPropose[], appareils: AppareilPropose[], seulementDetectes = false): LigneAppareil[] {
  const lignes: LigneAppareil[] = []
  const detectes = seulementDetectes ? scannersDetectes(appareils) : null
  const gardes = detectes ? scanners.filter((s) => detectes.has(s.nom)) : scanners
  // Un scanner du greffe que la recherche a reconnu multifonction : en bas, avec les autres multifonctions.
  const multifonctions = new Set(appareils.filter((a) => a.sorte === 'Multifonction' && a.nomGreffe).map((a) => a.nomGreffe!))
  if (onglet === 'scanners') {
    for (const s of gardes) {
      const etapes = s.etapes ?? []
      lignes.push({
        cle: `s|${s.groupe}|${s.nom}`, libelle: s.libelle, detail: s.libelle !== s.nom ? s.nom : '', etapes, motif: s.motif,
        suite: s.suite ?? null, gestes: s.gestes ?? [], etat: etatDe(etapes, s.motif), scanner: s, appareil: null,
        multifonction: multifonctions.has(s.nom),
      })
    }
  }
  const connus = new Set(gardes.map((s) => s.nom))
  for (const a of appareils) {
    if (!SORTES[onglet].includes(a.sorte)) continue
    if (onglet === 'scanners' && a.nomGreffe && connus.has(a.nomGreffe)) continue
    const role = roleDe(onglet, a)
    lignes.push({
      cle: `a|${a.adresse}`, libelle: a.libelle,
      detail: [a.adresse, a.nomReseau, a.modele !== a.libelle ? a.modele : null].filter(Boolean).join(' · '),
      etapes: role.etapes, motif: null, suite: role.suite, gestes: role.gestes, etat: etatAppareil(a, role.etapes), scanner: null, appareil: a,
      multifonction: a.sorte === 'Multifonction',
    })
  }
  // Les multifonctions en bas (demande du 10/12/2026, choix 3) : chaque onglet commence par ce qui n'est qu'a lui.
  return [false, true].flatMap((m) => ORDRE.flatMap((e) => lignes.filter((l) => l.multifonction === m && l.etat === e)))
}

/** La premiere etape qui manque : celle qui bloque. */
const bloquante = (l: LigneAppareil) => l.etapes.find((e) => e.etat === 'ko') ?? null

export type Geste = 'choisir' | 'activer' | 'tester' | 'installer' | 'declarer'

/** Le geste qu'Entree joue : celui qui franchit l'etape qui bloque ; sur un scanner pret, le choisir. */
export function gestePrincipal(l: LigneAppareil, choisi: string): Geste | null {
  if (bloquante(l)?.nom === 'Réseau' && l.gestes.includes('tester')) return 'tester'
  if (l.gestes.includes('installer')) return 'installer'
  if (l.gestes.includes('declarer')) return 'declarer'
  if (l.gestes.includes('activer')) return 'activer'
  if (l.gestes.includes('tester')) return 'tester'
  if (l.scanner && !l.scanner.motif && l.scanner.nom !== choisi) return 'choisir'
  return null
}

const LIBELLE_GESTE: Record<Geste, string> = {
  choisir: 'Choisir ce scanner', activer: 'Activer', tester: 'Tester', installer: 'Installer le pilote', declarer: 'Déclarer à RIG',
}

/** L'anneau d'un onglet : la part de prets, a regler et introuvables, autour de l'icone de l'onglet. Sans appareil, vide. */
function Anneau({ lignes, onglet }: { lignes: LigneAppareil[]; onglet: Onglet }) {
  const total = lignes.length
  let avant = 0
  const arcs = ORDRE.map((e) => {
    const p = total === 0 ? 0 : (lignes.filter((l) => l.etat === e).length / total) * 100
    const arc = { e, p, debut: avant }
    avant += p
    return arc
  })
  return (
    <svg className="rig-parametres__anneau" viewBox="0 0 36 36" width="42" height="42" aria-hidden="true">
      <circle className="rig-parametres__anneau-fond" cx="18" cy="18" r="15.9155" />
      {arcs.map(({ e, p, debut }) => (
        <circle key={e} className={`rig-parametres__arc rig-parametres__arc--${e}`} cx="18" cy="18" r="15.9155"
                strokeDasharray={`${p.toFixed(2)} ${(100 - p).toFixed(2)}`} strokeDashoffset={(25 - debut).toFixed(2)} />
      ))}
      <g className="rig-parametres__icone" transform="translate(10.5 10.5) scale(.62)">
        {onglet === 'scanners'
          ? <><path d="M4 9h16l-1.5 8h-13z" /><path d="M7 9l2-4h6l2 4" /><path d="M8 13h8" /></>
          : <><path d="M7 8V3h10v5" /><rect x="3" y="8" width="18" height="9" rx="2" /><path d="M7 14h10v7H7z" /></>}
      </g>
    </svg>
  )
}

/** Les quatre etapes en frise reliee : franchie, non verifiable, celle qui bloque (en avant), puis celles a venir. */
function Frise({ etapes }: { etapes: EtapeAppareil[] }) {
  const premiere = etapes.findIndex((e) => e.etat === 'ko')
  return (
    <ol className="rig-parametres__frise" aria-label="Étapes">
      {etapes.map((e, j) => {
        const sorte = j === premiere ? 'bloque' : e.etat === 'ko' ? 'avenir' : e.etat
        return (
          <li key={e.nom} className={`rig-parametres__pas rig-parametres__pas--${sorte}`} title={e.detail} aria-label={`${e.nom} : ${e.detail}`}>
            <span className="rig-parametres__rond" aria-hidden="true">{sorte === 'bloque' ? '!' : sorte === 'avenir' ? '' : SIGNE[e.etat]}</span>
            <span className="rig-parametres__pas-nom">{e.nom}</span>
          </li>
        )
      })}
    </ol>
  )
}

/** Les icones des boutons du haut : un trait de la couleur du bouton, jamais lues par un lecteur d'ecran (le libelle suffit). */
function Icone({ nom }: { nom: 'relire' | 'chercher' | 'ajouter' | 'tester' | 'fermer' }) {
  return (
    <svg className="rig-parametres__ico" viewBox="0 0 16 16" aria-hidden="true">
      {nom === 'relire' && <path d="M13.5 8A5.5 5.5 0 1 1 11.9 4.1M13.5 1.8v2.9h-2.9" />}
      {nom === 'chercher' && <><circle cx="7" cy="7" r="4.6" /><path d="M10.4 10.4 14 14" /></>}
      {nom === 'ajouter' && <path d="M8 3v10M3 8h10" />}
      {nom === 'tester' && <path d="M1.5 8h3l2-4.5 3 9 2-4.5h3" />}
      {nom === 'fermer' && <path d="M4 4l8 8M12 4l-8 8" />}
    </svg>
  )
}

type SorteIcone = 'scanner' | 'imprimante' | 'autre'

/** L'icone ronde d'une carte : ce qu'est l'appareil ; une multifonction prend le role de l'onglet. */
function sorteIcone(l: LigneAppareil, onglet: Onglet): SorteIcone {
  const sorte = l.appareil?.sorte
  if (sorte === 'Autre') return 'autre'
  if (sorte === 'Multifonction') return onglet === 'imprimantes' ? 'imprimante' : 'scanner'
  if (sorte === 'Imprimante') return 'imprimante'
  if (sorte === 'Scanner' || l.scanner) return 'scanner'
  return onglet === 'imprimantes' ? 'imprimante' : 'scanner'
}

/** Les memes dessins que les anneaux des onglets (scanner, imprimante), et un ecran pour un appareil non reconnu. */
function IconeAppareil({ sorte }: { sorte: SorteIcone }) {
  return (
    <svg viewBox="0 0 24 24">
      {sorte === 'scanner' && <><path d="M4 9h16l-1.5 8h-13z" /><path d="M7 9l2-4h6l2 4" /><path d="M8 13h8" /></>}
      {sorte === 'imprimante' && <><path d="M7 8V3h10v5" /><rect x="3" y="8" width="18" height="9" rx="2" /><path d="M7 14h10v7H7z" /></>}
      {sorte === 'autre' && <><rect x="3" y="4" width="18" height="12" rx="2" /><path d="M8 20h8M12 16v4" /></>}
    </svg>
  )
}

export function EcranParametres() {
  // null pendant la lecture : les pings peuvent prendre une seconde et demie, on ne dit pas « aucun scanner » avant.
  const [vue, setVue] = useState<VueParametres | null>(null)
  const [choisi, setChoisi] = useState('')
  // Ce que RIG v2 n'a pas retenu du dernier choix ; null avant tout choix ou quand sa fiche l'a pris.
  const [rigV2, setRigV2] = useState<string | null>(null)
  const [recherche, setRecherche] = useState<VueRecherche | null>(null)
  const [plages, setPlages] = useState('')
  const [adresse, setAdresse] = useState('')
  // « Ajouter par adresse » est un bouton qui ouvre son champ sur place ; Echap le referme et rend le focus au bouton.
  const [ajoutOuvert, setAjoutOuvert] = useState(false)
  const boutonAjout = useRef<HTMLButtonElement>(null)
  const rendreFocusAjout = useRef(false)
  const [geste, setGeste] = useState<string | null>(null)
  // Ce qu'un geste (Activer, Tester une adresse) n'a pas pu faire ; null sinon.
  const [refus, setRefus] = useState<string | null>(null)
  // Ce qu'un geste qui a reussi a fait hors de l'ecran (le pilote Canon installe), dans la fiche de sa ligne.
  const [avis, setAvis] = useState<{ cle: string; texte: string } | null>(null)
  const [onglet, setOnglet] = useState<Onglet>('scanners')
  // La ligne selectionnee et la ligne ouverte (une seule a la fois), par leur cle.
  const [selection, setSelection] = useState<string | null>(null)
  const [ouverte, setOuverte] = useState<string | null>(null)
  const plagesTouchees = useRef(false)
  // Tant que l'agent n'a rien ouvert ni ferme dans l'onglet, la premiere ligne a regler s'ouvre d'elle-meme.
  const [ouvertureLibre, setOuvertureLibre] = useState(true)
  const tetes = useRef(new Map<string, HTMLButtonElement>())
  const onglets = useRef(new Map<Onglet, HTMLButtonElement>())

  const lire = useCallback(() => {
    setVue(null)
    let perime = false
    void appeler<VueParametres>('EcranParametres.Scanners').then((v) => {
      if (perime) return
      setVue(v)
      setChoisi(v.choisi)
      if (!plagesTouchees.current) setPlages(v.plages ?? '')
    })
    return () => { perime = true }
  }, [])

  useEffect(() => lire(), [lire])

  /** « Relire la liste » : les scanners du pont, et ce que la recherche sait du poste (un pilote installe entre-temps). */
  const relire = () => {
    setAvis(null)
    lire()
    if (recherche) void appeler<VueRecherche>('EcranParametres.RelireRecherche').then((r) => { if (r.plages || r.appareils.length) setRecherche(r) })
  }

  // La derniere recherche (elle survit a la fermeture de l'ecran), puis sa relecture tant qu'elle tourne.
  useEffect(() => {
    let perime = false
    void appeler<VueRecherche>('EcranParametres.EtatRecherche').then((r) => { if (!perime && r.plages) setRecherche(r) })
    return () => { perime = true }
  }, [])
  const tourne = recherche !== null && !recherche.finie
  useEffect(() => {
    if (!tourne) return
    const minuteur = setInterval(() => {
      void appeler<VueRecherche>('EcranParametres.EtatRecherche').then(setRecherche)
    }, RELECTURE_MS)
    return () => clearInterval(minuteur)
  }, [tourne])

  const scanners = useMemo(() => vue?.scanners ?? [], [vue])
  const appareils = useMemo(() => recherche?.appareils ?? [], [recherche])
  // Une recherche lancee (ou en cours) : la liste ne montre que ce qu'elle a trouve sur le reseau, sauf si l'agent demande le reste.
  const [toutMontrer, setToutMontrer] = useState(false)
  const rechercheFaite = (recherche?.total ?? 0) > 0
  const filtre = rechercheFaite && !toutMontrer
  const parOnglet = useMemo(() => ({
    scanners: lignesDe('scanners', scanners, appareils, filtre),
    imprimantes: lignesDe('imprimantes', scanners, appareils, filtre),
  }), [scanners, appareils, filtre])
  // Les scanners du pont que la recherche n'a pas trouves (declares au greffe, installes sur ce poste) : masques par le filtre.
  const nonDetectes = useMemo(() => {
    if (!rechercheFaite) return 0
    const detectes = scannersDetectes(appareils)
    return scanners.filter((s) => !detectes.has(s.nom)).length
  }, [rechercheFaite, scanners, appareils])
  const lignes = parOnglet[onglet]
  const actuel = scanners.find((s) => s.nom === choisi)

  // La premiere ligne a regler s'ouvre d'elle-meme (et se selectionne), tant que l'agent n'a pas pris la main : calculee au
  // rendu, elle suit la liste pendant la recherche, sans rendu de plus.
  const ouverteDOffice = ouvertureLibre ? (lignes.find((l) => l.etat !== 'pret')?.cle ?? null) : null
  const ouverteVue = ouvertureLibre ? ouverteDOffice : ouverte
  const selectionVue = selection ?? ouverteDOffice

  const choisir = (s: ScannerPropose) => {
    if (s.motif) return
    void appeler<ScannerChoisi>('EcranParametres.ChoisirScanner', s.nom).then((r) => {
      setChoisi(r.choisi)
      setRigV2(r.rigV2)
    })
  }

  const rechercher = () => {
    if (tourne || plages.trim() === '') return
    setRefus(null)
    void appeler<VueRecherche>('EcranParametres.LancerRecherche', plages).then(setRecherche)
  }

  /** Un geste sur une ligne (`cle`) : la liste attend sa reponse (`geste` bloque les autres), puis `suite` la lit. Un appel qui
   *  echoue -- le pont leve, ou ne connait pas encore la methode -- libere aussi la liste et dit pourquoi en haut : sans cela,
   *  `geste` restait pose et plus aucun bouton de la liste ne repondait, sans un mot (conv-2467, « le bouton marche pas ? »). */
  const geler = <T,>(cle: string, appel: () => Promise<T>, suite: (r: T) => void) => {
    setRefus(null)
    setAvis(null)
    setGeste(cle)
    void appel().then(
      (r) => { setGeste(null); suite(r) },
      (e: unknown) => { setGeste(null); setRefus(e instanceof Error ? e.message : String(e)) },
    )
  }

  const fermerAjout = () => {
    rendreFocusAjout.current = true
    setAjoutOuvert(false)
  }
  useEffect(() => {
    if (ajoutOuvert || !rendreFocusAjout.current) return
    rendreFocusAjout.current = false
    boutonAjout.current?.focus()
  }, [ajoutOuvert])

  const tester = (cible: string) => {
    if (!cible.trim()) return
    geler(cible, () => appeler<VueRecherche>('EcranParametres.TesterAdresse', cible), (r) => {
      // Une adresse illisible ne change pas la liste : la raison seule s'affiche.
      if (r.echec) { setRefus(r.echec); return }
      setRecherche(r)
      setAdresse('')
    })
  }

  const activer = (nom: string) => {
    geler(nom, () => appeler<ScannerActive>('EcranParametres.ActiverScanner', nom), (r) => {
      if (!r.active) { setRefus(r.motif); return }
      lire()
      void appeler<VueRecherche>('EcranParametres.EtatRecherche').then((v) => { if (v.plages || v.appareils.length) setRecherche(v) })
    })
  }

  /** Un geste du pont sur un appareil trouve, qui rend la recherche relue : « Installer le pilote » d'une imprimante (Windows cree
   *  sa file, avec un compte administrateur), « Déclarer à RIG » une imprimante (sa file) ou un scanner (le nom que son pilote lui
   *  donne) -- la liste relue montre l'etape franchie ; ce qui n'a pas ete fait s'affiche. */
  const surAppareil = (cible: string, methode = 'EcranParametres.InstallerImprimante') => {
    geler(cible, () => appeler<VueRecherche>(methode, cible), (r) => {
      // La raison passe au refus : elle s'efface au geste suivant, sans revenir avec la recherche.
      setRecherche({ ...r, echec: null })
      if (r.echec) setRefus(r.echec)
    })
  }

  /** « Installer le pilote » d'un scanner : le pont installe le pilote de Canon sans assistant et enregistre le scanner (la reponse
   *  vient une fois sa source creee), puis la liste se relit -- PILOTE au vert -- et ce qui a ete fait s'affiche dans sa fiche ; un
   *  refus en haut. */
  const installerScanner = (l: LigneAppareil) => {
    const adresse = l.scanner?.adresse ?? l.appareil?.adresse
    const nom = l.scanner?.nom ?? l.appareil?.modele ?? l.appareil?.libelle
    if (!adresse || !nom) return
    geler(l.cle, () => appeler<ScannerInstalle>('EcranParametres.InstallerScanner', nom, adresse), (r) => {
      if (!r.installe) { setRefus(r.motif); return }
      relire()
      if (r.motif) setAvis({ cle: l.cle, texte: r.motif })
    })
  }

  /** Joue un geste sur une ligne : un scanner du pont se relit (« Tester »), un appareil trouve se reteste par son adresse. La
   *  ligne reste ouverte : l'agent y voit ce que son geste a change, meme si elle passe dans les prets. Dans l'onglet Scanners,
   *  « Installer le pilote » et « Déclarer à RIG » visent le scanner (une multifonction y montre son role de scanner). */
  const jouer = (l: LigneAppareil, g: Geste) => {
    if (geste !== null) return
    ouvrir(l.cle)
    if (g === 'choisir' && l.scanner) choisir(l.scanner)
    else if (g === 'installer') {
      if (onglet === 'scanners') installerScanner(l)
      else if (l.appareil) surAppareil(l.appareil.adresse)
    } else if (g === 'declarer') {
      if (l.appareil) surAppareil(l.appareil.adresse, onglet === 'scanners' ? 'EcranParametres.DeclarerScanner' : 'EcranParametres.DeclarerImprimante')
    } else if (g === 'activer') {
      const nom = l.scanner?.nom ?? l.appareil?.nomGreffe
      if (nom) activer(nom)
    } else if (g === 'tester') {
      if (l.appareil) tester(l.appareil.adresse)
      else lire()
    }
  }

  const ouvrir = (cle: string | null) => {
    setOuvertureLibre(false)
    setOuverte(cle)
  }

  const selectionner = (cle: string, focaliser = true) => {
    setSelection(cle)
    if (focaliser) tetes.current.get(cle)?.focus()
  }

  // Le focus passe sur l'onglet choisi : la ligne qui l'avait part avec l'ancien onglet, et le clavier sortirait de l'ecran
  // (F5, N, S, I n'y arriveraient plus).
  const changerOnglet = (o: Onglet) => {
    onglets.current.get(o)?.focus()
    if (o === onglet) return
    setOnglet(o)
    setSelection(null)
    setOuverte(null)
    setOuvertureLibre(true)
  }

  /** N : la prochaine ligne a regler (Maj+N : la precedente), ouverte ; on fait le tour de la liste. */
  const suivanteARegler = (sens: 1 | -1) => {
    const aRegler = lignes.filter((l) => l.etat !== 'pret')
    if (aRegler.length === 0) return
    const ici = aRegler.findIndex((l) => l.cle === (selectionVue ?? ouverteVue))
    const j = ici < 0 ? (sens === 1 ? 0 : aRegler.length - 1) : (ici + sens + aRegler.length) % aRegler.length
    const cible = aRegler[j]!
    ouvrir(cible.cle)
    selectionner(cible.cle)
  }

  const surTouche = (e: ToucheReact<HTMLDivElement>) => {
    if (e.defaultPrevented) return
    // F5 et F7 relancent la recherche, d'ou que vienne la frappe dans l'ecran (Entree reste au champ des plages).
    if (e.key !== 'Enter' && toucheDeRecherche(e)) { rechercher(); return }
    if (e.ctrlKey || e.altKey || e.metaKey || e.repeat || dansUneSaisie(e.target)) return
    const ici = lignes.findIndex((l) => l.cle === selectionVue)
    const ligne = ici >= 0 ? lignes[ici]! : null
    // Sur un bouton de geste, Espace et Entree le jouent lui (le navigateur s'en charge).
    const surUnGeste = e.target instanceof HTMLButtonElement && !e.target.classList.contains('rig-parametres__tete')
    switch (e.key) {
      case 'ArrowDown':
      case 'ArrowUp': {
        if (lignes.length === 0) return
        const j = ici < 0 ? 0 : Math.min(lignes.length - 1, Math.max(0, ici + (e.key === 'ArrowDown' ? 1 : -1)))
        selectionner(lignes[j]!.cle)
        break
      }
      case ' ':
        if (!ligne || surUnGeste) return
        ouvrir(ouverteVue === ligne.cle ? null : ligne.cle)
        break
      case 'Enter': {
        if (!ligne || surUnGeste) return
        const g = gestePrincipal(ligne, choisi)
        if (!g) return
        jouer(ligne, g)
        break
      }
      case 's': case 'S': changerOnglet('scanners'); break
      case 'i': case 'I': changerOnglet('imprimantes'); break
      case 'n': case 'N': suivanteARegler(e.shiftKey ? -1 : 1); break
      case 't': case 'T':
        if (!ligne || !ligne.gestes.includes('tester')) return
        jouer(ligne, 'tester')
        break
      default: return
    }
    e.preventDefault()
  }

  const compte = (o: Onglet, etat: EtatLigne) => parOnglet[o].filter((l) => l.etat === etat).length
  const enCours = geste !== null || vue === null

  const motEtat = (l: LigneAppareil) => {
    if (l.scanner && l.scanner.nom === choisi) return 'votre scanner'
    if (l.appareil?.sorte === 'Autre') return 'non reconnu'
    if (l.etat === 'pret') return onglet === 'imprimantes' ? 'prête' : 'prêt'
    return l.etat === 'regler' ? 'à régler' : 'introuvable'
  }
  /** La teinte de la pastille d'etat : celle de l'etat, gris pour un appareil ni scanner ni imprimante. */
  const teinteMot = (l: LigneAppareil) => (l.appareil?.sorte === 'Autre' ? 'gris' : TEINTE_LIGNE[l.etat])

  // Le voyant devant « Votre scanner » : vert s'il est utilisable, rouge s'il ne marchera pas (ou plus), gris sans scanner ou
  // pendant la lecture.
  const voyant = choisi === '' || vue === null ? 'neutre' : actuel && !actuel.motif ? 'ok' : 'alerte'

  return (
    <div className="rig-proc__corps rig-proc__corps--simple rig-parametres" onKeyDown={surTouche}>
      <ProvenanceEcran classe="rig-panneau" mode={vue?.mode} message={vue?.message} quoi="Scanners" />
      {vue?.echecPoste && (
        <p className="rig-eg-note rig-panneau" role="alert"><PointEtat teinte="rouge">Ce poste</PointEtat>{' '}{vue.echecPoste}</p>
      )}

      <div className="rig-parametres__entete rig-panneau">
        <div className="rig-parametres__haut"><Mosaique>
          <Bloc titre="Votre scanner" teinte="cyan"><div className="rig-parametres__actuel">
            <span className={`rig-parametres__voyant rig-parametres__voyant--${voyant}`} aria-hidden="true" />
            {choisi === ''
              ? <span className="rig-parametres__vide">Aucun scanner choisi</span>
              : (
                <>
                  <b className={actuel?.motif ? 'rig-parametres__nom--alerte' : undefined}>{actuel?.libelle ?? choisi}</b>
                  {actuel?.motif && <span className="rig-parametres__alerte">{actuel.motif}</span>}
                  {vue && !actuel && <span className="rig-parametres__alerte">Introuvable : ni le greffe ni ce poste ne le connaissent plus.</span>}
                </>
              )}
            {rigV2 && <span className="rig-parametres__alerte" role="alert">{rigV2}</span>}
            <button className="rig-parametres__btn rig-parametres__btn--fantome rig-parametres__relire" onClick={relire} disabled={vue === null}>
              <Icone nom="relire" />Relire la liste
            </button>
          </div></Bloc>

          <Bloc titre="Chercher sur le réseau" sujet="Recherche" teinte="bleu">
          <div className="rig-parametres__recherche">
            <input className="rig-saisie-champ__saisie rig-parametres__plages" value={plages} placeholder="172.20.4.0/22, 172.20.5.10-60"
                   aria-label="Plages d'adresses" title="Plages d'adresses"
                   onChange={(e) => { plagesTouchees.current = true; setPlages(e.target.value) }}
                   onKeyDown={(e) => { if (e.key === 'Enter') rechercher() }} />
            <button className={'rig-parametres__btn rig-parametres__btn--principal' + (tourne ? ' rig-parametres__btn--occupe' : '')}
                    onClick={rechercher} disabled={tourne || plages.trim() === ''}>
              {tourne ? <span className="rig-parametres__rouet" aria-hidden="true" /> : <Icone nom="chercher" />}
              {tourne ? 'Recherche en cours…' : 'Rechercher les scanners et imprimantes'}
              {!tourne && <kbd className="rig-touche" aria-hidden="true">F5</kbd>}
            </button>
            {ajoutOuvert
              ? (
                <span className="rig-parametres__ajout">
                  <input className="rig-saisie-champ__saisie" value={adresse} placeholder="172.20.5.27 ou nom" aria-label="Ajouter par adresse"
                         autoFocus
                         onChange={(e) => setAdresse(e.target.value)}
                         onKeyDown={(e) => {
                           if (e.key === 'Enter') tester(adresse)
                           else if (e.key === 'Escape') { e.preventDefault(); fermerAjout() }
                         }} />
                  <button className="rig-parametres__btn rig-parametres__btn--verre" onClick={() => tester(adresse)}
                          disabled={geste !== null || adresse.trim() === ''}>
                    <Icone nom="tester" />Tester
                  </button>
                  <button className="rig-parametres__btn rig-parametres__btn--icone" onClick={fermerAjout} aria-label="Fermer" title="Fermer (Échap)">
                    <Icone nom="fermer" />
                  </button>
                </span>
              )
              : (
                <button ref={boutonAjout} className="rig-parametres__btn rig-parametres__btn--verre" onClick={() => setAjoutOuvert(true)}>
                  <Icone nom="ajouter" />Ajouter par adresse
                </button>
              )}
          </div>
          {refus && <p className="rig-parametres__alerte rig-parametres__refus" role="alert">{refus}</p>}
          {recherche?.echec && recherche.echec !== refus && <p className="rig-parametres__alerte rig-parametres__refus" role="alert">{recherche.echec}</p>}

          {recherche && recherche.total > 0 && (
            <div className="rig-parametres__progression">
              <span className="rig-parametres__barre" role="progressbar" aria-valuemin={0} aria-valuemax={recherche.total}
                    aria-valuenow={recherche.faites} aria-label="Adresses parcourues">
                <b style={{ width: `${Math.round((recherche.faites / recherche.total) * 100)}%` }} />
              </span>
              <span className="rig-parametres__avancement">
                {recherche.finie ? `Terminée · ${recherche.total} adresse(s) parcourue(s)` : `Recherche en cours · ${recherche.faites} / ${recherche.total} adresses`}
                {` · ${appareils.length} appareil(s)`}
                {recherche.autres > 0 && ` · ${recherche.autres} autre(s) écarté(s) (postes, serveurs)`}
              </span>
              {nonDetectes > 0 && (
                <button className="rig-parametres__btn rig-parametres__btn--verre rig-parametres__non-detectes" aria-pressed={toutMontrer}
                        onClick={() => setToutMontrer((t) => !t)}>
                  {toutMontrer ? 'Seulement ce qui est détecté' : `Montrer les ${nonDetectes} scanner(s) non détecté(s)`}
                </button>
              )}
            </div>
          )}
          </Bloc>
        </Mosaique></div>

        <div className="rig-parametres__bande">
          <div className="rig-parametres__onglets" role="tablist" aria-label="Appareils">
            {(['scanners', 'imprimantes'] as const).map((o) => (
              <button key={o} role="tab" aria-selected={onglet === o} className="rig-parametres__onglet" onClick={() => changerOnglet(o)}
                      ref={(b) => { if (b) onglets.current.set(o, b); else onglets.current.delete(o) }}>
                <Anneau lignes={parOnglet[o]} onglet={o} />
                <span className="rig-parametres__onglet-textes">
                  <Intitule balise="span" className="rig-parametres__onglet-titre">
                    {o === 'scanners' ? 'Scanners' : 'Imprimantes'}<kbd className="rig-touche" aria-hidden="true">{o === 'scanners' ? 'S' : 'I'}</kbd>
                  </Intitule>
                  <span className="rig-parametres__compteurs">
                    <span><b className="rig-parametres__n--pret">{compte(o, 'pret')}</b>{o === 'scanners' ? ' prêts' : ' prêtes'}</span>
                    <span><b className="rig-parametres__n--regler">{compte(o, 'regler')}</b>{' à régler'}</span>
                    <span><b className="rig-parametres__n--introuvable">{compte(o, 'introuvable')}</b>{' introuv.'}</span>
                  </span>
                </span>
              </button>
            ))}
          </div>
          <span className="rig-parametres__aide">
            <kbd className="rig-touche">↑</kbd> <kbd className="rig-touche">↓</kbd> parcourir · <kbd className="rig-touche">Espace</kbd> ouvrir
            {' · '}<kbd className="rig-touche">N</kbd> suivante à régler · <kbd className="rig-touche">Entrée</kbd> agir
            {' · '}<kbd className="rig-touche">T</kbd> tester · <kbd className="rig-touche">F5</kbd> rechercher
          </span>
        </div>
      </div>

      <div className="rig-parametres__liste rig-panneau" role="tabpanel" aria-label={onglet === 'scanners' ? 'Scanners' : 'Imprimantes'}>
        {onglet === 'scanners' && vue === null && <p className="rig-vide">Recherche des scanners…</p>}
        {lignes.length === 0 && (onglet === 'imprimantes' || vue !== null) && (
          <p className="rig-vide">
            {onglet === 'imprimantes'
              ? (recherche === null ? 'Lancez la recherche (F5) : les imprimantes se trouvent sur le réseau.'
                : tourne ? 'Recherche en cours…' : 'Aucune imprimante trouvée sur ces plages.')
              : filtre
                ? (tourne ? 'Recherche en cours…' : 'Aucun scanner trouvé sur ces plages.')
                : 'Aucun scanner : le greffe n\'en déclare pas et Windows n\'en connaît aucun sur ce poste.'}
          </p>
        )}
        {lignes.map((l, j) => {
          const ouvert = ouverteVue === l.cle
          const bloque = bloquante(l)
          const principal = gestePrincipal(l, choisi)
          const reseau = l.etapes.find((e) => e.nom === 'Réseau')
          // Les multifonctions, en bas : un intertitre dit pourquoi elles sont aussi dans l'autre onglet.
          const intertitre = l.multifonction && !lignes[j - 1]?.multifonction
          return (
            <Fragment key={l.cle}>
              {intertitre && (
                <Intitule balise="p" className="rig-kicker rig-parametres__groupe">
                  Multifonctions · aussi dans l'onglet {onglet === 'scanners' ? 'Imprimantes' : 'Scanners'}
                </Intitule>
              )}
              <div className={`rig-parametres__ligne rig-parametres__ligne--${l.etat}`
                                           + (selectionVue === l.cle ? ' rig-parametres__ligne--selection' : '')
                                           + (ouvert ? ' rig-parametres__ligne--ouverte' : '')}>
                <button className="rig-parametres__tete" aria-expanded={ouvert}
                        ref={(b) => { if (b) tetes.current.set(l.cle, b); else tetes.current.delete(l.cle) }}
                        onClick={() => { selectionner(l.cle, false); ouvrir(ouvert ? null : l.cle) }}
                        onFocus={() => setSelection(l.cle)}>
                  <span className={`rig-parametres__avatar rig-lm-t-${TEINTE_LIGNE[l.etat]}`} aria-hidden="true">
                    <IconeAppareil sorte={sorteIcone(l, onglet)} />
                  </span>
                  <span className="rig-parametres__textes">
                    <span className="rig-parametres__nom">{l.libelle}</span>
                    <span className="rig-parametres__detail">
                      {l.etat === 'introuvable' && reseau ? reseau.detail : l.detail}
                    </span>
                  </span>
                  {l.etapes.length > 0 && (
                    <span className="rig-parametres__initiales" aria-hidden="true">
                      {l.etapes.map((e) => <i key={e.nom} className={`rig-lm-t-${TEINTE[e.etat]}`} title={e.detail}>{e.nom.charAt(0)}</i>)}
                    </span>
                  )}
                  <span className={`rig-parametres__mot rig-lm-t-${teinteMot(l)}`}><i aria-hidden="true" />{motEtat(l)}</span>
                  <span className="rig-parametres__chevron" aria-hidden="true">
                    <svg viewBox="0 0 16 16"><path d="M4 6l4 4 4-4" /></svg>
                  </span>
                </button>
                {ouvert && (
                  <div className="rig-parametres__corps-ligne">
                    {l.etapes.length > 0 && <Frise etapes={l.etapes} />}
                    {bloque
                      ? <p className="rig-parametres__bloque">Bloque à <b>{bloque.nom}</b>{' — '}{bloque.detail}</p>
                      : l.motif
                        ? <p className="rig-parametres__bloque">{l.motif}</p>
                        : l.etapes.length > 0 && <p className="rig-parametres__pret">Les quatre étapes sont franchies.</p>}
                    {l.suite && l.suite !== bloque?.detail && <p className="rig-parametres__suite">{l.suite}</p>}
                    {avis?.cle === l.cle && <p className="rig-parametres__avis" role="status">{avis.texte}</p>}
                    <div className="rig-parametres__gestes">
                      {principal && (
                        <button className="rig-bouton rig-bouton--fort" disabled={enCours} onClick={() => jouer(l, principal)}>
                          {(principal === 'installer' || principal === 'declarer') && geste !== null && (geste === l.appareil?.adresse || geste === l.cle)
                            ? principal === 'installer' ? 'Installation en cours…' : 'Déclaration en cours…'
                            : <>{LIBELLE_GESTE[principal]} <kbd className="rig-touche" aria-hidden="true">Entrée</kbd></>}
                        </button>
                      )}
                      {l.gestes.filter((g) => g !== principal).map((g) => (
                        <button key={g} className="rig-bouton rig-bouton--plat" disabled={enCours} onClick={() => jouer(l, g as Geste)}>
                          {LIBELLE_GESTE[g as Geste] ?? g}{g === 'tester' && <> <kbd className="rig-touche" aria-hidden="true">T</kbd></>}
                        </button>
                      ))}
                      {l.scanner && l.scanner.nom === choisi && <span className="rig-parametres__choisi">Votre scanner</span>}
                      <span className="rig-parametres__indice">
                        <kbd className="rig-touche">N</kbd> suivante à régler · <kbd className="rig-touche">Espace</kbd> refermer
                      </span>
                    </div>
                  </div>
                )}
              </div>
            </Fragment>
          )
        })}
      </div>
    </div>
  )
}
