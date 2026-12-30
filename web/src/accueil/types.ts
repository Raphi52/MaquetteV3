// La VUE de l'accueil, telle que Pont/Accueil.cs la calcule (records C#,
// proprietes en camelCase). Un type par record, memes noms de champs : un
// champ renomme d'un cote casse le typecheck de l'autre a la relecture.

/** Remonte un geste a SessionAccueil.Agir (un seul rappel pour les trois iles). */
export type GesteAccueil = (nom: string, valeur?: unknown) => void

/** Ce que React passe au rappel « geste » de la coquille (GesteIle cote C#). */
export interface GesteIle {
  nom: string
  valeur: unknown
}

export interface VueAccueil {
  theme: string
  accueil: VuePlanAccueil
}

export interface ThemeVue { code: string, libelle: string }

export interface CompteVue { login: string, initiales: string, profil: string, domaines: string, actif: boolean }

export interface ProfilVue {
  ouvert: boolean
  initiales: string
  titre: string
  login: string
  comptes: CompteVue[]
}

export interface FavoriVue { code: string, libelle: string, detail: string, actif: boolean }
/** Un ecran d'une operation depliee. `actif` : c'est l'onglet montre. */
/** `groupe` : l'entree ouvre son ecran filtre sur ce groupe (EntreeMenu.Groupe, Pont/MenuAccueil.cs) ; son clic renvoie alors son
 *  operation avec le code. Absent ou null : une entree ordinaire, dont le clic ne renvoie que le code. */
export interface EntreeVue { code: string, libelle: string, detail: string, actif: boolean, favori: boolean, groupe?: string | null }
/** Une operation du terrain (« DCA ») au menu, en accordeon : un clic la deplie (`ouvert`), un clic sur un de ses
 *  `ecrans` (vides tant qu'elle est repliee) l'ouvre dans son onglet. `compte` : ses ecrans que le login voit.
 *  `actif` : l'ecran montre est l'un des siens. */
export interface MomentVue {
  titre: string, teinte: string, signe: string, compte: number, ouvert: boolean, actif: boolean, ecrans: EntreeVue[]
}
/** Un ecran du menu, a plat, avec le titre de son operation (« DCA »), depliee ou non : la recherche du menu
 *  les filtre tous, l'onglet Favoris y lit l'operation de chaque favori. */
export interface EcranMenuVue extends EntreeVue { operation: string }
/** `favorisOuverts` : l'onglet « Favoris » est montre, au lieu de « Tout ». */
/** `interdites` : les ecrans que l'agent n'a pas le droit d'ouvrir (TRA-019), grises ; `refus` : le refus du dernier ecran demande. */
export interface MenuVue { favorisOuverts: boolean, favoris: FavoriVue[], moments: MomentVue[], ecrans: EcranMenuVue[], interdites: string[], refus: string | null }

export interface PhraseVue { horsDelaiConnu: boolean, horsDelai: number, /** Null tant qu'elles ne sont pas comptees. */ arrivees: number | null, traites: string | null }
export interface DispositionVue { id: string, titre: string, aide: string, actif: boolean }
export interface BasculeVue { id: string, libelle: string, titre: string | null, actif: boolean }
export interface PanneauTuilesVue {
  theme: string, /** « #rrggbb », vide pour l'image du theme. */ fondUni: string, panneaux: MatierePanneaux, themes: ThemeVue[], dispositions: DispositionVue[], tuiles: BasculeVue[]
}
export interface EnteteVue {
  date: string
  utilisateur: string
  phrase: PhraseVue
  panneauOuvert: boolean
  panneau: PanneauTuilesVue | null
  profil: ProfilVue | null
  /** Le greffe ouvert par la session (lot 10) ; null en demonstration. */
  greffe?: string | null
}

export interface ChiffresVue {
  deplie: number | null
  /** Null tant qu'elles ne sont pas comptees. */
  arrivees: number | null
  detail1: string
  titreDetail1: string | null
  anneau1: string
  cible2: number
  valeur2: string
  objectif2: string | null
  alerte3: boolean
  cible3: number
  valeur3: string
  objectif3: string | null
  /** « exemple » sans serveur, la lecture en cours, une panne ou l'heure des derniers chiffres (TRA-003) ; null : ceux de la base. */
  note: string | null
  detailNote: string | null
  /** Les alertes adressees a l'agent (TRA-018) ; null sans serveur. */
  alertes: AlertesAgentVue | null
}

/** Une alerte adressee a l'agent (Pont/ChiffresAccueil.cs). `niveau` : « erreur », « avertissement », « information ». */
export interface AlerteAgentVue { id: number, libelle: string, texte: string, niveau: string, quand: string, lue: boolean, ouverte: boolean }
/** Ses alertes : `note` dit la lecture en cours, une panne ou un refus ; `niveau` la plus grave des non lues (null : toutes lues). */
export interface AlertesAgentVue { note: string | null, nonLues: number, niveau: string | null, lignes: AlerteAgentVue[] }

export interface AlerteLigneVue { id: string, nombre: number, palier: string, titre: string, detail: string, libelleCible: string }
export interface MesureVue {
  libelle: string
  valeur: string
  part: number
  statut: string
  objectif: number
  objectifTexte: string
  atteinte: number
}
export interface HorsDelaiVue { dossier: string, nom: string, jours: number, numero: string, creation: string }
export interface MorceauVue { texte: string, gras: boolean }
export interface ResumeSpanVue { morceaux: MorceauVue[], blancAvant: boolean }
export interface ResumeTuileVue { id: string, titre: string, ligne: ResumeSpanVue[] }
export interface ProueVue {
  rang: number
  compte: string
  lien: boolean
  arrivees: AlerteLigneVue[]
  mesures: MesureVue[]
  horsDelai: HorsDelaiVue[]
  resumes: ResumeTuileVue[]
}

export interface GroupeAlertesVue { categorie: string, repliee: boolean, charge: number, lignes: AlerteLigneVue[] }
export interface AlertesTuileVue { vide: boolean, afficherDetail: boolean, groupes: GroupeAlertesVue[] }
export interface NouveauteVue {
  module: string
  pictogramme: string
  teinte: string
  action: string
  suite: string
  detail: string
  ouverte: boolean
}
export interface ActualiteVue { filet: string, type: string, titre: string, message: string, auteur: string, horodatage: string }
export interface ActualitesTuileVue { actifs: ActualiteVue[], etat: string }
export interface AgentVue { login: string, nom: string }
export interface CompteActiviteVue { agent: string, nombre: number }
export interface GesteVue { agent: string, verbe: string, objet: string, depuis: string }
export interface ActiviteTuileVue {
  filtre: string
  agents: AgentVue[]
  total: number
  comptes: CompteActiviteVue[]
  gestes: GesteVue[]
}
export interface DemandeVue {
  chrono: string
  societe: string
  siren: string
  type: string
  recuLe: string
  anciennete: number
  etat: string
}
/** `sansListe` : l'accueil ne lit pas ces demandes dans la base du greffe, leur ecran les montre. */
export interface PanneauDemandesVue { ouverte: AlerteLigneVue | null, demandes: DemandeVue[], titreFermer: string, sansListe: boolean }
export interface MetierVue {
  deploye: boolean
  registre: string
  titre: string
  charge: number
  palierCharge: string
  menuOuvert: boolean
  gestes: string[]
  titreOuvrir: string | null
  filtre: string
  filtreActif: boolean
  urgents: number
  demat: number
  lignes: AlerteLigneVue[]
  active: string | null
  panneau: PanneauDemandesVue | null
}
export interface AlertesBisVue { vide: boolean, groupes: GroupeAlertesVue[], active: string | null, panneau: PanneauDemandesVue }
export interface ReglagesVue {
  genre: 'alertes' | 'performance' | 'aucun'
  categories: BasculeVue[]
  alertes: BasculeVue[]
  niveauMini: number
  tri: string
  limite: number
  afficherDetail: boolean
  mesures: BasculeVue[]
}

export interface TuileVue {
  id: string
  titre: string
  maitresse: boolean
  devant: boolean
  colonne: number
  ligne: number
  largeur: number
  hauteur: number
  rang: number
  avecTitre: boolean
  reglagesOuverts: boolean
  reglages: ReglagesVue | null
  performance: MesureVue[] | null
  alertes: AlertesTuileVue | null
  alertesBis: AlertesBisVue | null
  taches: AlerteLigneVue[] | null
  nouveautes: NouveauteVue[] | null
  actualites: ActualitesTuileVue | null
  activite: ActiviteTuileVue | null
  metier: MetierVue | null
  /** Son contenu est un exemple, pas la base du greffe : sa tete le dit. */
  exemple: boolean
}

/** Le nouvel accueil (Pont/NouvelAccueil.cs). Un type de dossiers en attente : le geste « alerte » ouvre son ecran. */
export interface AttenteVue { id: string, nom: string, nombre: number, gravite: number }
/** `categorie` : ce que renvoie le geste « repli » ; `repliee` : le widget des alertes n'en montre que le total. */
export interface FamilleVue { code: string, nom: string, attentes: AttenteVue[], categorie: string, repliee: boolean }
/** `operation` : celle d'une entree qui ouvre son ecran sur un groupe (EntreeMenu.Groupe), renvoyee avec le code ; null sinon. */
export interface EcranAttendVue { code: string, nom: string, detail: string, favori: boolean, attentes: AttenteVue[], operation?: string | null }
export interface OperationVue { nom: string, domaine: string, ecrans: EcranAttendVue[] }
/** Une ligne d'un widget. `numero` : le dossier qu'un clic ouvre ; `heure` : 10.25 = 10 h 15, une audience du jour. */
export interface LigneWidgetVue { nom: string, detail: string, repere: string, gravite: number, numero: string | null, heure: number | null, nombre: number, /** Ce qui reconnait une tache, pour la cocher. */ id: string, /** L'ecran d'une ligne sans dossier ; null : celui du widget. */ ecran: string | null }
/** Ce qu'un widget lit dans la base. `mode` : « serveur », « demo » (exemple), « lecture » (en cours) ; sinon une panne, dite par `message`. */
export interface ListeWidgetVue { mode: string, message: string | null, ecran: string, total: number, lignes: LigneWidgetVue[], heures: number[] }
/** Une lecture null : le profil de l'agent n'a pas cet ecran, le widget ne lui est pas propose. */
export interface LecturesWidgetsVue {
  taches: ListeWidgetVue | null
  delais: ListeWidgetVue | null
  audiences: ListeWidgetVue | null
  ordonnances: ListeWidgetVue | null
  collegues: ListeWidgetVue | null
  arrivees: ListeWidgetVue | null
}
/** La grille de l'agent (Pont/WidgetsAccueil.cs). `grille` vide : rien de range, la page montre la grille de depart du `metier`. */
export interface WidgetsVue {
  metier: string
  grille: { id: string, x: number, y: number, l: number, h: number }[]
  note: string
  /** « 2026-12-17T16:00 », vide sans rappel. */
  rappel: string
  /** Les taches cochees aujourd'hui. */
  cochees: string[]
  lectures: LecturesWidgetsVue
}
/** `equipe` : null pour un compte qui ne voit pas les gestes des autres. */
export interface NouvelAccueilVue {
  familles: FamilleVue[]
  operations: OperationVue[]
  favoris: EcranAttendVue[]
  equipe: GesteVue[] | null
  actualites: ActualiteVue[]
  mesures: MesureVue[]
  /** Les mesures sont celles de la demonstration (sans serveur) ; sinon celles de la base du greffe (TRA-003). */
  mesuresExemple: boolean
  widgets: WidgetsVue
  comptes: ComptesVue
  /** Le fond uni a la place de l'image du theme (AccueilEtat.FondUni) : « #rrggbb », vide pour l'image. */
  fondUni: string
  /** La matiere des panneaux, choisie a cote du theme (AccueilEtat.Panneaux). */
  panneaux: MatierePanneaux
  /** Le jeu d'icones choisi dans la popup des themes (AccueilEtat.Icones ; nouveau/jeux.ts). */
  icones: string
  /** La taille des textes, en pour cent de la taille normale (AccueilEtat.TailleTextes). */
  tailleTextes: number
  /** Celle des icones, de meme (AccueilEtat.TailleIcones). */
  tailleIcones: number
}

/** « theme » garde les panneaux du theme ; les autres l'imposent, quel que soit le theme (conv-2845). */
export type MatierePanneaux = 'theme' | 'clair' | 'sombre' | 'verre'

export interface SignalVue { id: string, numero: number }

/** Ce que l'accueil dit de ses comptes (Pont/ComptesAlertes.cs). `connus` faux : la note remplace le total, jamais un zero. */
export interface ComptesVue { connus: boolean, note: string | null, detail: string | null }

export interface VuePlanAccueil {
  comptes: ComptesVue
  menuReduit: boolean
  menu: MenuVue
  entete: EnteteVue
  chiffres: ChiffresVue
  proue: ProueVue | null
  tuiles: TuileVue[]
  signal: SignalVue | null
  /** Le nouvel accueil et ses widgets ; absent ou null : l'agent garde l'ancien (menu de gauche et tuiles). */
  nouveau?: NouvelAccueilVue | null
}

/** Arrete la propagation d'un appui : le `@onmousedown:stopPropagation` de Razor. */
export function arreter(e: { stopPropagation: () => void }): void {
  e.stopPropagation()
}
