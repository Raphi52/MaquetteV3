// La VUE du plan de travail, telle que Pont/PlanTravailVue.cs la calcule
// (records C#, proprietes en camelCase). Un type par record, memes noms de
// champs : un champ renomme d'un cote casse le typecheck de l'autre a la relecture.

import type { MatierePanneaux, VuePlanAccueil } from '../accueil/types'
import type { LigneArbreVue, TriClasseur } from '../composants/ClasseurArbre'
import type { VueKbis } from '../composants/ApercuKbis'
import type { EntreeCatalogue } from '../composants/ChampSuggere'

/** Remonte un geste a SessionPlanTravail.Agir (le rappel « plan » de Home.razor). */
export type GestePlan = (nom: string, valeur?: unknown) => void

export interface VueApplication {
  /** Pourquoi un onglet n'a pas ete sorti ou ferme : il porte une saisie en cours (Pont/PlanTravailSaisies.cs). */
  avisOnglets?: string | null
  theme: string
  /** Le fond uni a la place de l'image du theme (AccueilEtat.FondUni), vide pour l'image : peint par ThemeRig. */
  fondUni: string
  /** La matiere des panneaux choisie a cote du theme (AccueilEtat.Panneaux) : posee sur <html> par ThemeRig. */
  panneaux: MatierePanneaux
  /** Le jeu d'icones choisi (AccueilEtat.Icones) : pose sur <html> par ThemeRig, il habille les onglets et l'icone de chaque vue. */
  icones: string
  /** La taille des textes choisie (AccueilEtat.TailleTextes), en pour cent : posee sur <html> par ThemeRig, tous les ecrans la suivent. */
  tailleTextes: number
  /** Le numero du dernier geste du plan de travail joue par le C# (voir Application.tsx). */
  geste: number
  /** Faux dans la fenetre d'un onglet sorti : ni barre, ni accueil. */
  barre: boolean
  accueil: VuePlanAccueil | null
  onglets: OngletBarreVue[] | null
  finsDeGlisse: number
  proc: ProcVue | null
  dossier: DossierVue | null
  impression: ImpressionVue | null
  envoiMail: EnvoiMailVue | null
  nouveau: NouveauVue | null
  menuNoeud: MenuNoeudVue | null
  pagination: number
  defilement: DefilementVue | null
  /** La palette Ctrl K, quand elle est ouverte (Pont/PlanTravailPalette.cs). */
  palette: PaletteVue | null
  /** Le code de l'ecran « Parametres » (scanners, imprimantes), que la boite a outils de l'accueil ouvre : il vient du C#, seul l'aiguillage nomme les codes. */
  ecranParametres: string
  /** La fenetre « Écrire » d'un courrier de la barre, avant de l'ecrire (lot 24 : Pont/PlanTravailActions.cs) ; absente ou null fermee. */
  ecritureCourrier?: EcritureCourrierVue | null
  /** Imprimer ou envoyer par mail les pieces d'un dossier du greffe (Pont/DossierDuGreffeSortie.cs) ; absente ou null fermee. */
  sortiePieces?: SortiePiecesVue | null
}

/** Un modele de courriel du greffe (v2.EMAIL_MODEL) : son type et son libelle d'ecran. */
export interface ModeleCourrielEdition { type: string, libelle: string }

/** La fenetre « Écrire » : le destinataire, le texte d'un courrier libre, le canal et, par courriel, l'adresse et le modele. */
export interface EcritureCourrierVue {
  /** Change a chaque nouvelle saisie : les champs s'y recalent. */
  numero: number
  libelle: string
  dossier: string
  libre: boolean
  destinataire: string
  adresse: string
  texte: string
  /** « courrier », « courriel », « lrar », « lr » ou « lrar-amitel » (RoutesCourriers.Canal…). */
  canal: string
  courriel: string
  modeleCourriel: string
  modelesCourriel: ModeleCourrielEdition[]
  /** Le courrier vide : ses cases, et rien d'autre a saisir ; null pour un autre courrier. */
  elements?: { code: string, libelle: string, coche: boolean }[] | null
  /** Les autres courriers du dossier, a editer avec lui. */
  aussi?: { code: string, libelle: string, coche: boolean }[]
  /** Le courrier vide seul : RIG calcule son destinataire. */
  sansDestinataire?: boolean
  /** Le greffe fait poster ses lettres recommandees par Amitel. */
  envoiAmitel?: boolean
  /** La saisie est revenue de ce qui etait garde (Pont/PlanTravailSaisies.cs) : ce que l'agent en lit ; null sinon. */
  reprise?: string | null
}

// ---- La palette Ctrl K (Metier/RecherchePalette.cs, Pont/PlanTravailPalette.cs) ----
export interface PaletteVue {
  texte: string
  filtre: string
  filtres: FiltrePaletteVue[]
  moi: AgentPaletteVue
  agents: AgentPaletteVue[]
  travail: TravailPaletteVue[]
  /** Combien de lignes repondent au filtre, montrees ou non. */
  travailTrouve: number
  pieces: PiecePaletteVue[]
  dossierDesPieces: string
  numeroDesPieces: string
  horsGreffe: HorsGreffePaletteVue[]
  bilan: BilanPaletteVue
  sirenInconnu: string | null
  /** Les ecrans du menu dont le nom porte ce qui est tape. */
  ecrans: EcranPaletteVue[]
  /** Les elements de l'arbre dont le libelle porte ce qui est tape (n° de depot, de formalite). */
  elements: ElementPaletteVue[]
  /** Ouverte depuis la barre de l'accueil : elle pend sous la barre, en liste deroulante. */
  ancree: boolean
  /** Les depots de l'affaire cherchee, ou la liseuse peut joindre une piece (page seule). */
  depots: DepotPaletteVue[]
  /** Ce que le dernier « Joindre a ce depot » a fait (page seule). */
  avis: string | null
  /** « Sur ce dossier » : les actions de la barre de l'affaire ouverte pour ce qui est tape,
   *  en tete (RecherchePalette.Actions) ; vide hors affaire. Entree joue « actionDossier ». */
  actions: ActionPaletteVue[]
  /** « Dans tous les greffes » : la recherche nationale du serveur (Pont/RechercheNationale.cs) ;
   *  null sans serveur ou sous deux caracteres. */
  nationale: NationalePaletteVue | null
}
/** La section « Dans tous les greffes » (Pont/RechercheNationale.cs). */
export interface NationalePaletteVue {
  /** Le choix des greffes : « Dans tous les greffes », « Dans 2 greffes », « Dans le greffe DEV ». */
  titre: string
  /** attente : frappe pas encore posee ou reponse pas arrivee ; indisponible : index ou serveur muet. */
  etat: 'attente' | 'pret' | 'indisponible'
  motif: string | null
  cause: string | null
  /** Les greffes visibles, coches ou non ; vide tant que le serveur ne les a pas dits. */
  greffes: GreffeNationalVue[]
  /** Les lignes chargees jusqu'ici, la plus exacte d'abord (l'ordre du serveur) : une par societe
   *  (greffe et SIREN), une par fiche sans SIREN. */
  fiches: FicheNationale[]
  /** Pret : le nombre de lignes qui repondent, toutes pages comprises. */
  total: number
  /** Le total est une estimation du moteur : « environ ». */
  totalEstime: boolean
  /** D'autres lignes peuvent etre chargees (geste « paletteNationaleSuite »). */
  suite: boolean
  /** Elles sont demandees, pas encore arrivees. */
  suiteEnCours: boolean
  /** La derniere suite n'est pas arrivee : pourquoi ; null sinon. */
  motifSuite: string | null
}
export interface GreffeNationalVue { code: string, coche: boolean }
/** Une ligne de la recherche nationale (Contrats/Socle/RechercheNationale.cs, FicheNationale) : une
 *  societe -- les fiches d'un greffe qui portent le meme SIREN, regroupees par le SERVEUR -- ou une
 *  fiche sans SIREN. Ses champs sont ceux de sa fiche de tete (l'entreprise, sinon la mieux placee). */
export interface FicheNationale {
  id: string
  greffe: string
  /** entreprise, etablissement, partie, dirigeant, dossier_judiciaire. */
  type: string
  libelle: string
  siren: string | null
  numero: string | null
  ville: string | null
  /** exact, debut ou approchant (pour une societe : celle de sa fiche la mieux placee). */
  correspondance: string
  /** Ce que la ligne regroupe en plus de sa tete, par type : toutes les fiches visibles du groupe,
   *  listees ou non dans `detail` ; vide pour une fiche seule. */
  regroupe: CompteNational[]
  /** Les fiches regroupees : par type, la mieux placee d'abord ; au plus 30. */
  detail: FicheNationale[]
}
/** Un compte de fiches regroupees : 4 etablissements, 11 parties. */
export interface CompteNational { type: string, nombre: number }
/** Une action de la barre du dossier proposee par la palette (Pont/PlanTravailPalette.cs). */
export interface ActionPaletteVue {
  code: string
  /** Son groupe dans la barre (« Facturer »). */
  verbe: string
  libelle: string
  /** Sa lettre : hors de la palette, elle la joue aussi ; null si elle n'en a pas. */
  touche: string | null
  detail: string
  /** Elle ouvre un ecran dans un onglet « pour ce dossier ». */
  ecran: boolean
  /** Le texte qu'elle copie, joue par la page ; nul sinon. */
  copie: string | null
}
export interface DepotPaletteVue { libelle: string, chemin: string[], lieu: string, pieces: string[], choisi: boolean }
export interface EcranPaletteVue { code: string, libelle: string }
export interface ElementPaletteVue { libelle: string, chemin: string[], lieu: string, piece: boolean }
export interface FiltrePaletteVue { code: string, libelle: string, nombre: number }
export interface AgentPaletteVue { signature: string, initiales: string, nom: string }
export interface TravailPaletteVue {
  /** dem | aff | cou | doc */
  nature: string
  numero: string
  /** Le dossier qu'ouvre la ligne ; vide = l'ecran nomme par ecran. */
  cle: string
  ecran: string
  /** Le nom de cet ecran dans le menu ; vide = pas d'ecran a proposer. */
  ecranLibelle: string
  titre: string
  detail: string
  etat: string
  /** al | ok | vide */
  ton: string
  filet: string
  qui: AgentPaletteVue | null
  aMoi: boolean
  enCours: boolean
  attribuable: boolean
  delai: string | null
  /** Les jours passes depuis la date de la ligne. */
  jours: number
  /** Le delai legal en jours quand `delai` est dit, 0 sinon : la jauge de l'apercu, une case par jour. */
  delaiLegal: number
  siren: string
  activite: ActivitePaletteVue[]
}
export interface ActivitePaletteVue { agent: string, verbe: string, objet: string, depuis: string }
export interface PiecePaletteVue {
  libelle: string, chemin: string[], lieu: string, avant: string, trouve: string, apres: string
  passages: number, pages: number, date: string, origine: string, annonce: boolean
  /** Le texte entier de la piece (pages separees par \f ; vide dans la palette), le debut et la
   *  longueur de chaque passage trouve, et sa page (a partir de 1). */
  texte: string, positions: number[], longueurs: number[], pagesDesPassages: number[], nbPages: number
  /** Le PDF de la piece, relatif a la page (vide pour une piece de demonstration). */
  fichier: string
}
/** Une ligne « Hors du greffe » : son fichier et la societe (son nom, vide pour un SIREN tape ; son SIREN ; le dossier qui la
 *  porte dans ce qui est trouve, vide sinon). Le clic ouvre la page « Hors du greffe » (« paletteHorsGreffe »). */
export interface HorsGreffePaletteVue { code: string, source: string, objet: string, sujet: string, nom: string, siren: string, numero: string }
/** La page « Hors du greffe » (Pont/PlanTravailHorsGreffe.cs) : la societe consultee (vide sans societe : onglet rouvert au
 *  demarrage) et chaque fichier hors du greffe. */
export interface HorsGreffeVue { choisie: string, nom: string, siren: string, numero: string, sources: SourceHorsGreffeVue[] }
/** Un fichier hors du greffe ; ecran : l'ecran de RIG qui tient, cote greffe, ce qu'il concerne (vide sans ecran visible). */
export interface SourceHorsGreffeVue { code: string, nom: string, objet: string, ecran: string, ecranLibelle: string }
/** Le bilan du jour. Branchee a un serveur, un chiffre qu'aucune route ne sert est null, et la palette ne le montre pas (lot 46). */
export interface BilanPaletteVue { jour: string, horsDelai: number | null, arriveesDuJour: number | null, mAttendent: number | null, plusAncienne: number | null }

export interface OngletBarreVue {
  code: string, libelle: string, actif: boolean, detache: boolean, glisse: boolean
  /** L'operation du menu qui range la vue (son dessin dans l'onglet) ; nul pour une vue hors du menu. */
  verbe: VerbeOngletVue | null
}
/** L'operation du menu (MomentMenu) qui range la vue : son titre, ou son domaine, choisit le dessin de l'onglet (cleOnglet). */
export interface VerbeOngletVue { titre: string, teinte: string }
export interface DefilementVue { numero: number, index: number, doux: boolean }

// ---- L'ecran de procedure ----
export interface ProcVue {
  code: string
  libelle: string
  ecran: EcranProcVue
}
export interface SessionEcranVue { session: string, version: number }
export interface EcranProcVue {
  valides: string[]
  sirenDemande: string | null
  cleOuverture: string
  lot: SessionEcranVue | null
  motif: string | null
  /** La page « Recherche » (la palette etalee en page, ecran EcranRecherche) ; null ailleurs. */
  recherche: PaletteVue | null
  /** L'affaire depuis laquelle l'ecran a ete ouvert (barre d'actions du dossier) ; null sinon. */
  dossier: ContexteDossierVue | null
  /** Le descripteur d'un ecran generique (Pont/EcransGeneres/), monte par EcranGenere ; null : ecran « a venir ». */
  descripteur: DescripteurEcranVue | null
  /** La fiche sur laquelle un GESTE a ouvert cet ecran genere (Pont EcranProcVue.Ouverture, ResultatGeste.Ouvrir) ; numero : chaque
   *  ouverture remonte l'ecran a neuf. Absent ou null : un ecran ouvert d'ailleurs. */
  ouverture?: OuvertureEcranVue | null
  /** Le groupe sur lequel une entree du menu a ouvert cet ecran genere (Pont EcranProcVue.Groupe, EntreeMenu.Groupe) ; numero : un autre
   *  groupe remonte l'ecran a neuf. Absent ou null : ouvert par son entree sans groupe, ou d'ailleurs. */
  groupe?: GroupeEcranVue | null
  /** La page « Hors du greffe » ; absente ou null pour les autres ecrans. */
  horsGreffe?: HorsGreffeVue | null
}
/** Une fiche a ouvrir aussitot dans un ecran genere (Contrats OuvertureEcran) : le groupe et l'identifiant d'une ligne de son lecteur, son nom. */
export interface FicheAOuvrirVue { groupe: string; id: string; nom: string }
/** Une ouverture d'ecran par un geste (Pont OuvertureEcranVue) : la fiche a ouvrir, et son numero. */
export interface OuvertureEcranVue extends FicheAOuvrirVue { numero: number }
/** Le groupe sur lequel une entree du menu ouvre un ecran genere (Pont GroupeEcranVue, plan-2e5c5f29 lot 1), et son numero. */
export interface GroupeEcranVue { groupe: string; numero: number }
/** Le contexte d'une affaire transmis a l'ecran ouvert pour elle (Pont/PlanTravailActions.cs). */
export interface ContexteDossierVue {
  numero: string
  siren: string
  objet: string
  type: string
  /** La denomination, sinon l'objet de l'affaire. */
  nom: string
  /** Faux : l'ecran ne designe pas un dossier, il s'ouvre entier ; il n'en garde que le retour (Pont/EcranSurDossier.cs). */
  vise?: boolean
  /** L'ecran est dans la fenetre d'un onglet sorti : l'affaire y est nommee, sans retour. */
  sortie?: boolean
  /** Le champ de sa saisie qui recoit le numero (cle « Etape › Libelle ») ; absent ou null, aucun. */
  champ?: string | null
}

// ---- L'ecran generique (Pont/EcransGeneres/DescripteurEcran) : le contenu d'une procedure ----
export interface DescripteurEcranVue {
  code: string
  titre: string
  /** La forme d'interface (Pont/EcransGeneres/Descripteur.cs, FormeEcran) : le composant de web/src/ecrans/formes/. */
  forme: FormeEcranVue
  sujet: string
  recherche: string
  criteres: string[]
  valider: string
  /** La teinte du verbe du menu : la classe rig-tcw__rang-N. */
  rang: number
  etats: EtatEcranVue[]
  groupes: string[]
  /** Les ETAPES, dans l'ordre : la forme Saisie seule. */
  marches: MarcheEcranVue[]
  /** Les SECTIONS : les parties de l'objet, sans ordre a franchir (toutes les autres formes). */
  sections: MarcheEcranVue[]
  /** La grille d'un Referentiel, le tableau de resultats d'un Etat. */
  colonnes: ChampEcranVue[]
  /** La periode d'un Etat, la date et la chambre d'une Audience. */
  parametres: ChampEcranVue[]
  /** Une File : ce que l'agent saisit sur chaque ligne cochee, une colonne par champ (la date de decision d'une ordonnance). La ligne donne sa valeur
   * de depart sous ce libelle (LigneEcranVue.saisies) ; sans lui, elle n'a pas ce champ. Part sous « Libelle › id ». */
  saisiesDeLigne?: ChampEcranVue[]
  /** Une File : cocher une ligne coche aussi les suivantes de meme valeur dans ce champ de saisiesDeLigne, sauf Ctrl enfonce. Vide : une a la fois. */
  cocherSuivantesDeMeme?: string
  /** Les gestes nommes par la fiche RIG v2 (File, Audience, Etat, Document, Consultation ; boutons de confirmation d'une
   * Operation ; menu de ligne d'un Referentiel, en plus de Modifier et Supprimer) ; vide : le bouton « valider » seul. */
  gestes: string[]
  /** Une File : par geste, les etats des lignes qu'il vise quand RIG v2 l'offre hors « a faire » et « en cours » (« Désactiver »
   * une demande FNIG envoyee). Geste absent : les lignes a faire et en cours, les autres sont figees. */
  etatsGestes?: Record<string, string[]>
  /** Une File : les etats des lignes que « Tout cocher » prend, quand RIG v2 n'en coche qu'une partie d'office (PROC_RSURV : pas les « À vérifier ») ;
   * les autres se cochent une a une. Vide ou absent : toutes les lignes qui se cochent. */
  etatsToutCocher?: string[]
  /** Une File dont chaque geste vise un seul genre de ligne : par geste, les groupes des lignes qu'il vise (« Facturer les ordonnances » :
   * « Ordonnance à facturer ») ; une ligne d'un autre groupe le grise, la barre met en avant le premier geste qui vaut pour la selection.
   * Vide ou absent : tout groupe, et la barre met en avant le premier geste (Pont/EcransGeneres/Descripteur.cs, GroupesGestes). */
  groupesGestes?: Record<string, string[]>
  /** Une File : par geste, la question que RIG v2 pose avant de le jouer (« Etes-vous sûr de vouloir annuler les travaux sélectionnés ? ») ;
   * « {Libelle} » cite une saisie de l'action, « {lignes} » les lignes visees. Geste absent : il part sans question. */
  confirmations?: Record<string, string>
  /** Une File : le geste qui AJOUTE a la file sans ligne cochee, avec les saisies de l'action (« Importer un nouveau fichier » de
   * PROC_INTEGCREANCE) ; joue en type Ajouter, sans identifiant. Absent : aucun. */
  gesteAjout?: string | null
  lignes: LigneEcranVue[]
  /** Une Operation qui vise UN seul objet, que la fiche RIG v2 RECOIT d'un autre ecran : aucune liste, il se designe par
   * son numero dans le seul critere. */
  objetUnique?: boolean
  /** Une Operation ou l'objet coche se lit en entier aux consequences, ses champs modifiables s'y corrigent (DescripteurEcran.FicheAuxConsequences). */
  ficheAuxConsequences?: boolean
  /** Un Referentiel dont la fiche RIG v2 n'ajoute pas de ligne (faux) : pas de bouton « Ajouter ». Absent = vrai. */
  ajout?: boolean
  /** Un Referentiel dont la fiche RIG v2 ne supprime pas de ligne (faux) : pas de « Supprimer » au menu de ligne. Absent = vrai. */
  suppression?: boolean
  /** Un Referentiel dont la fiche RIG v2 DUPLIQUE une ligne : « Dupliquer » au menu de ligne ouvre une ligne neuve pre-remplie,
   * sa premiere cellule (la cle) vide ; Enregistrer l'envoie en Ajouter, ids = [la ligne copiee]. Absent = faux. */
  duplication?: boolean
  /** Un Referentiel : par groupe, les titres des sections dont les champs se saisissent sous une ligne neuve de ce groupe
   * (Ajouter dans son onglet, Dupliquer une de ses lignes), envoyes en « Section › Libelle ». Absent : les colonnes seules. */
  sectionsAjout?: Record<string, string[]>
  /** Un Referentiel dont les lignes ont chacune le formulaire de leur groupe : par groupe, les sections montrees sous une ligne
   * ouverte en modification (les champs que la fiche dit modifiables, hors colonnes, s'y saisissent). Groupe absent : toutes. */
  sectionsParGroupe?: Record<string, string[]>
  /** Un Referentiel : les groupes ou RIG v2 ne fait que modifier -- ni Ajouter dans leur onglet, ni Supprimer ni Dupliquer. */
  groupesModificationSeule?: string[]
  /** Le RESULTAT d'une operation sur un objet unique : montre apres le geste, et des l'ouverture d'un objet deja traite. */
  resultat?: MarcheEcranVue[]
  /** Le titre de la section dessinee en EXTRAIT KBIS (composants/ApercuKbis.tsx) au lieu de ses champs ; PROC_XEX seul. */
  apercuKbis?: string | null
  /** Une File dont une ligne s'ouvre chez elle (ecrans/EcranInscriptionsMasse.tsx) : le mot de ce que le lot contient, « inscription » ou « surveillance ». */
  contenuDuLot?: string | null
  /** L'ecran des objets recus par flux que montre le mode « Par lot » d'une Saisie. */
  parFlux?: DescripteurEcranVue | null
  /** Une Saisie dont l'agent lit le document recu avant de decider : le depot au coffre-fort. */
  documentAConsulter?: boolean
  /** Une Saisie ou une Fiche qui se fait aussi PAR LOT (DescripteurEcran.ParLot) : l'ecran offre « Par lot » (formes/SaisieParLot.tsx,
   *  formes/FicheParLot.tsx). Absent = vrai. */
  parLot?: boolean
  /** Par lot : les champs propres a chaque ligne, cle « Etape › Libelle » ; vide ou absent : ceux de la premiere etape. */
  champsParLigne?: string[]
  /** Par lot : le champ par ligne qui designe un objet dont l'ecrivain reprend la saisie (la demande recue de l'INPI) : une ligne qui le
   *  porte part sans les champs obligatoires, l'ecrivain met en rouge ce que l'objet ne porte pas (DescripteurEcran.RepriseParLigne). */
  repriseParLigne?: string | null
  /** Le champ dont la valeur montre, masque ou exige des etapes et des champs (DescripteurEcran.RegleSelon, etapesSelon.ts) ; absent : rien ne change. */
  regleSelon?: string | null
  /** Une File dont les parametres sont aussi les criteres de sa recherche dans la base (Relances comptes annuels, lot 5 du plan-0b5d53ce) ;
   *  un Etat dont l'ecrivain relit toutes les lignes de ses parametres : une liste coupee s'imprime entiere (journaux Expresso, lot 22). */
  parametresCherchent?: boolean
  /** Une File dont les parametres sont des cases montrees au-dessus de l'action, pas dans « Filtres » (formes/ChoixDeLAction.tsx). */
  choixDeLAction?: ChoixDeLActionVue | null
  /** Ce que l'ecran dit avant toute recherche (DescripteurEcran.Invite). */
  invite?: string | null
}

/** Pont/EcransGeneres/Descripteur.cs, ChoixDeLAction : parDefaut est cochee au depart et vaut pour toutes les cases, sauf horsDefaut. */
export type ChoixDeLActionVue = { titre: string; avis: string | null; parDefaut: string; horsDefaut: string[] }
/** Les formes d'ecran, aux noms de FormeEcran (C#). */
export type FormeEcranVue = 'File' | 'Consultation' | 'Fiche' | 'Saisie' | 'Referentiel' | 'Etat' | 'Audience' | 'Operation'
/** Les types de champ, aux noms de TypeChamp (C#). */
export type TypeChampVue = 'Texte' | 'Zone' | 'Date' | 'Periode' | 'Nombre' | 'Montant' | 'Case' | 'Liste' | 'Tableau' | 'Fichier' | 'ListeEditable' | 'Client'
/** Un champ de la fiche RIG v2 : son libelle, son type, les valeurs d'une liste. */
/** visibleSi : le champ ne se montre que quand cette case de sa section est cochee (decochee, il se vide) ; bloqueSi : cette
 * case cochee, il se montre sans se saisir -- les regles d'affichage de la fiche RIG v2 (ChampEcran.VisibleSi / BloqueSi).
 * fix-ok: controle final du lot 14 (27/11/2026, 4e reprise) -- sans elles, « Résolution du plan », « Code clôture » et « À sauver »
 * d'un etat de PC s'affichaient et se saisissaient toujours ; ReferentielParGroupe.test.tsx rouge (3 tests) sans la regle. */
/** exclut : une case qui, cochee, decoche ces cases de sa section (ChampEcran.Exclut ; OPE_AFFICHE_SQLBASE_PC_ETAT.cs:89-108). */
/** obligatoire : la fiche RIG v2 exige le champ (ChampEcran.Obligatoire) -- vide, il passe en rouge avant l'envoi (formes/commun.tsx). */
export interface ChampEcranVue {
  libelle: string; type: TypeChampVue; options: string[]; visibleSi?: string | null; bloqueSi?: string | null; exclut?: string[] | null
  obligatoire?: boolean
  /** sansTotal : une colonne Montant ou Nombre d'un Etat qui ne s'additionne pas (moyenne, maximum) : FormeEtat ne la totalise pas
   * (ChampEcran.SansTotal). */
  sansTotal?: boolean
  /** colonnes : les titres d'une liste editable (ListeEditable, ChampEcran.Colonnes) ; absent sinon. */
  colonnes?: string[]
  /** Ce qu'une ligne deja inscrite au dossier peut remplir dans cette liste (ChampEcran.Inscrits), les listes de codes de ses colonnes et du champ, et ses reglages (Pont/EcransGeneres/Descripteur.cs). */
  inscrits?: GesteInscritVue[]
  listesColonnes?: Record<string, string>
  listeDeCodes?: string | null
  cocheSelon?: string | null
  ajouter?: string | null
  ligneNeuve?: Record<string, string>
  colonnesEnPlus?: string[]
  colonnesCases?: string[]
  plusieurs?: boolean
  colonnesPlusieurs?: string[]
}
/** Ce qui peut arriver a une ligne inscrite : « Part », « Déménage » (GesteInscrit). remplit : par colonne, « @nom » une donnee qui la designe, « ~capital » une donnee que l'agent corrige, sinon une valeur telle quelle. */
export interface GesteInscritVue { source: string; libelle: string; remplit: Record<string, string>; coche?: string | null; cumule?: string | null; si?: string[] | null; demande?: string[] | null }
/** Ce qui est inscrit au dossier d'une saisie, et ses listes de codes (Contrats/EcransGeneres/ChoixEcran.cs). */
export interface InscritVue { qualite: string; nom: string; detail: string; donnees: Record<string, string> }
/** libelleSeul : l'ecran ne montre pas le code (« Acte notarié »). */
export interface CodeVue { code: string; libelle: string; libelleSeul?: boolean }
export interface ChoixEcranVue { dossier: string | null; motif?: string | null; inscrits: Record<string, InscritVue[]>; listes: Record<string, CodeVue[]>; regles?: Record<string, RegleDeSaisieVue> }
/** Ce qu'une valeur choisie impose a la saisie (RegleDeSaisie) ; champs : par etape ou par cle « Étape › Champ ». */
export interface RegleDeSaisieVue { libelle: string; validite?: string | null; multiples: string[]; champs: Record<string, RegleDeChampVue> }
export interface ConditionDeSaisieVue { champ: string; valeurs: string[] }
export interface RegleDeChampVue { etat: 'Masque' | 'Facultatif' | 'Obligatoire'; montreSi?: ConditionDeSaisieVue | null; exigeSi?: ConditionDeSaisieVue | null; saufSi: string[]; liste?: string | null }
/** Une tuile : son code (AFaire, EnCours, Validee, EnAttente, Rejetee) et son icone de l'accueil. */
export interface EtatEcranVue { code: string; libelle: string; icone: string }
/** Une etape (Saisie) ou une section (les autres formes). */
export interface MarcheEcranVue { titre: string; consigne: string; obligatoire: boolean; champs: ChampEcranVue[] }
/** Une ligne ; valeurs : ses cellules dans l'ordre des colonnes (Referentiel, Etat), vide si le descripteur n'en donne pas. */
/** erreur : ce que l'agent doit corriger sur la ligne, lu dans la base (LigneLue.Erreur) -- la ligne est rouge et ne se coche pas. */
/** saisies : ce que la ligne apporte a une saisie quand l'agent la coche (« Par lot »), par cle « Etape › Libelle » (LigneLue.Saisies).
 *  filtres : ce que la ligne donne aux filtres, par colonne -- un critere du descripteur ou « Nature » (LigneLue.Filtres, facettes.ts). */
export interface LigneEcranVue {
  piecesLrar?: readonly ('PreuveDepot' | 'AvisReception')[] | null
  nom: string; precisions: string; groupe: string; etat: string; faites: number[]; valeurs?: string[]; id?: string | null
  erreur?: string | null
  saisies?: Record<string, string>
  /** Le bouton « Validation rapide » de la ligne ouverte (LigneLue.Rapide) : la cle du champ que le geste porte. */
  rapide?: string | null
  /** Les valeurs qu'une saisie de la ligne (saisiesDeLigne, une liste) offre sur cette ligne : les beneficiaires de SON dossier. Absent : celles du descripteur. */
  choix?: Record<string, string[]>
  filtres?: Record<string, string>
}

// ---- La visionneuse d'affaire ----
/** Ce qu'un dossier du greffe dit a la place de ses informations (Pont/DossierDuGreffe.cs, AvisDossierVue). */
export interface AvisDossierVue {
  etat: 'lecture' | 'lu' | 'inconnu' | 'autre' | 'panne'
  titre: string
  texte: string
  /** La page propose « Réessayer », qui relit la base. */
  relire: boolean
}

export interface DossierVue {
  numero: string
  objet: string
  siren: string
  type: string
  statut: string
  boutonDocument: boolean
  sommaire: SommaireVue
  bandeau: BandeauDefautsVue | null
  styleCorps: string
  tache: TacheVue | null
  filtre: string
  arbre: LigneArbreVue
  poignee: boolean
  fiche: FicheColonneVue | null
  etapes: EtapesVue | null
  poignee2: boolean
  apercu: ApercuColonneVue | null
  voile: boolean
  /** Les pieces datees, la plus recente en tete (l'historique, onglet Suivi). */
  historique: PieceHistoriqueVue[]
  /** L'arbre est replie : sa colonne disparait, le chemin de l'element choisi le remplace. */
  arbreReplie: boolean
  /** Du numero de l'affaire a l'element choisi dans l'arbre. */
  chemin: string[]
  /** Le nombre de pieces que l'arbre montre a ce login. */
  pieces: number
  /** Le fil de l'affaire, du plus ancien au plus recent (onglet Fil). */
  fil: MessageFilVue[]
  /** La colonne de suivi est repliee a droite : un rail la remplace, sa poignee disparait. */
  suiviReplie: boolean
  /** Le classement de la carte ouverte du classeur, retenu d'une affaire a l'autre et au redemarrage. */
  triClasseur: TriClasseur
  /** Montree dans la fenetre de son onglet sorti : pas d'accueil derriere, pas de fleche « Retour ». */
  sortie: boolean
  /** La barre d'actions de l'entete, un groupe par verbe (Metier/ActionsDossier.cs). */
  actions: VerbeActionsVue[]
  /** Ce qui est en cours sur l'affaire, en tete de l'onglet Suivi (Pont/PlanTravailSuivi.cs). */
  enCours: EnCoursDossierVue
  /** Le tableau des editions de l'affaire, montre par le panneau des editions (Pont/PlanTravailEditions.cs). */
  editions: LigneEdition[]
  /** Le panneau des editions est replie en bas : sa barre le remplace, sa poignee disparait. */
  editionsReplie: boolean
  /** La hauteur du panneau des editions deplie, en pixels, glissee a sa poignee. */
  editionsHauteur: number
  /** Les erreurs du tableau des editions qui bloquent « Envoyer » (regles de RIG v2). */
  editionsErreurs: EditionErreur[]
  /** Les cases que la chaine d'edition de RIG v2 ne laisse plus changer (editions lues dans la file de la base). */
  editionsFigees: EditionFigee[]
  /** Ce que le tableau dit sans edition (« Aucune édition en attente », la lecture en cours, le motif du serveur). */
  editionsVide: string
  /** Ce que la barre des editions dit apres « Envoyer » ; null sinon. */
  editionsAvis: string | null
  /** Combien d'envois des editions ont reussi depuis l'ouverture de la fenetre : les enveloppes s'envolent quand il monte. */
  editionsEnvois?: number
  /** Ce que l'agent avait change dans les editions est revenu apres une fermeture : ce que le panneau en dit ; null, rien. */
  editionsReprise?: string | null
  /** Ce que chaque champ du tableau des editions suggere pendant la saisie, par canal. */
  editionsSuggestions: SuggestionsEditions
  /** Les destinataires que le bouton « Ajouter un destinataire » des editions propose ; vide, pas de bouton. */
  editionsDestinataires: DestinataireEdition[]
  /** Les documents de l'affaire lus dans la base, que le choix du document propose apres ceux du tableau ; aucun sur la demonstration. */
  editionsDocuments: DocumentAjoutable[]
  /** Compteur de dossiers valides, code greffe grave et dossier suivant a enchainer (Pont/PlanTravailScellement.cs). */
  scellement?: ScellementVue | null
  /** Un dossier du greffe : ou en est la lecture de ses informations ; absent sur la demonstration. */
  avis?: AvisDossierVue | null
  /** Un dossier du greffe dont les pieces se lisent encore, ou n'ont pas pu l'etre. */
  avisPieces?: AvisDossierVue | null
  /** Une affaire de démonstration (pas un dossier du greffe) : l'en-tête le dit, « Exemple ». */
  exemple?: boolean
  /** « Toutes les actions » ouvert sur ce dossier (Pont/PlanTravailToutesActions.cs) ; absent ou null, ferme. */
  toutesActions?: ToutesActionsVue | null
  /** L'onglet que le ruban de l'entete montre, et l'element choisi qui a le sien (Pont/PlanTravailRuban.cs). */
  ruban: RubanVue
}
/** Le ruban de l'entete : « Dossier », ou l'element que l'agent vient de toucher ; `element` null : rien de choisi, « Dossier » est seul. */
export interface RubanVue { surElement: boolean; element: ElementDossierVue | null }
/** L'element choisi du dossier (Pont/PlanTravailRuban.cs, ElementDossierVue) et ce que ses boutons ont besoin de savoir. */
export interface ElementDossierVue {
  genre: 'piece' | 'rubrique' | 'etape' | 'edition'
  titre: string
  /** L'identifiant de sa ligne dans le classeur ; vide pour une etape ou une edition. */
  id: string
  /** La teinte de sa rubrique (1 a 8), 0 hors rubrique. */
  groupe: number
  /** Une rubrique : ses pieces, sous-dossiers compris ; sa carte et ses sous-dossiers sont tous ouverts. */
  pieces: number
  toutOuvert: boolean
  /** Une piece : elle a un formulaire. */
  editable: boolean
  refus: RefusGestesVue | null
  /** Une etape : son rang dans la liste (-1 sinon) ; elle a plusieurs fiches. */
  etape: number
  multiple: boolean
  /** Une edition : sa place dans le tableau du dossier (-1 sinon). */
  ligne: number
}
/** Le catalogue du greffe vu depuis un dossier : les operations du menu, dans son ordre, sans ce que la barre d'actions montre deja. */
export interface ToutesActionsVue { groupes: GroupeActionsVue[] }
export interface GroupeActionsVue { nom: string; domaine: string; ecrans: EcranActionVue[] }
/** `surLeDossier` : l'ecran s'ouvre sur ce dossier ; `refus` : l'agent n'a pas le droit de l'ouvrir, et pourquoi. */
export interface EcranActionVue { code: string; nom: string; detail: string; surLeDossier: boolean; refus: string | null }
/** Prochain dossier non valide pret a monter de la pile apres scellement. */
export interface DossierSuivantVue {
  numero: string
  objet: string
  siren: string
}
/** Etat du scellement de cire et de l'enchainement (Pont/PlanTravailScellement.cs). */
export interface ScellementVue {
  valides: number
  greffe: string
  suivant: DossierSuivantVue | null
}
/** Un document qu'on peut envoyer a un destinataire ajoute, lu dans la base (Pont/PlanTravailEditions.cs, DocumentAjoutable) :
 *  son code, que le geste « editionAjouterDestinataire » porte, et son libelle, celui que la ligne montrera. */
export interface DocumentAjoutable {
  code: string
  libelle: string
}
/** Un destinataire qu'on peut ajouter au tableau des editions (Metier/ArbreGed.cs, DestinataireEdition) : ce qui l'identifie
 *  pour le C#, son nom tel que la ligne le montrera, s'il est institutionnel (la seconde liste d'OPE_ChoixDestinataire, RIG v2),
 *  et sa fiche (adresse, courriel, coffre-fort). */
export interface DestinataireEdition {
  id: string
  nom: string
  institutionnel: boolean
  detail: DetailEdition
}
/** Les suggestions des champs du tableau des editions (Pont/PlanTravailEditions.cs, SuggestionsEditions) : une liste
 *  par canal -- les valeurs que portent les editions lues et celles que l'agent a ajoutees -- et le catalogue du bouton
 *  « Ajouter » en bas de la liste. */
export interface SuggestionsEditions {
  imp: string[]
  cof: string[]
  mel: string[]
  trib: string[]
  catalogue: CatalogueEditions
  /** Les modeles de courriel du greffe : `valeur` le type, `detail` son libelle (liste « modele » de la case Courriel). */
  modeles?: EntreeCatalogue[]
  /** Les natures de document du Tribunal digital, meme forme (liste « nature » de sa case) ; vide : l'annuaire n'est pas branche. */
  natures?: EntreeCatalogue[]
}
/** Ce que le greffe connait (CatalogueEditions du C#) : ses imprimantes et ses coffres-forts, chacun avec ce qui aide a le
 *  reconnaitre (les titulaires d'un coffre), le titre de son groupe, et pourquoi il ne se choisit pas (ecart, montre en rouge). */
export interface CatalogueEditions {
  imp: EntreeCatalogue[]
  cof: EntreeCatalogue[]
}
/** Une case du tableau des editions qu'on ne peut plus changer (Pont/PlanTravailEditions.cs, EditionFigee) : la ligne,
 *  le canal, `cibleSeule` quand seule sa cible l'est (l'imprimante d'une edition groupee), et pourquoi. */
export interface EditionFigee {
  ligne: number
  canal: string
  cibleSeule: boolean
  motif: string
}
/** Une erreur du tableau des editions (Pont/PlanTravailEditions.cs) : la ligne (sa place dans le tableau,
 *  groupes compris), le canal en faute et le message de RIG v2. */
export interface EditionErreur {
  ligne: number
  canal: string
  message: string
}
/** Une ligne du tableau des editions (Metier/ArbreGed.cs, LigneEdition) : un groupe (processus,
 *  dossier d'edition) ou un destinataire et son document. Colonnes de RIG v2 :
 *  PROC_TABLEAU_LOT3\Processus\TreeviewEditions.cs. */
export interface LigneEdition {
  destinataire: string
  nomDocument: string
  agrafage: boolean
  coffreFort: boolean
  tribunalDigital: boolean
  envoiParMail: boolean
  exemplaires: number
  imprimer: boolean
  imprimante: string
  fileImprimante: string
  affAvantImpression: boolean
  rectoVerso: boolean
  fileDifferee: string
  impressionSupplementaire: boolean
  niveau: number
  estGroupe: boolean
  detail: DetailEdition | null
  /** Ajoutee par « Ajouter un destinataire », pas encore envoyee. */
  nouvelle: boolean
  /** Retiree par sa corbeille : elle reste, barree, jusqu'a « Envoyer » ou « Retablir ». */
  retiree: boolean
  /** Pourquoi RIG v2 refuse de la supprimer (pas de corbeille) ; null quand elle se retire. */
  nonSupprimable: string | null
  /** Le mode d'envoi du courrier imprime (DMNED_MODE_ENVOI de RIG v2) ; absent : simple. */
  modeEnvoi?: ModeEnvoi
  /** La demande d'edition de la base (DMNED_ID_DMNED) : son document produit se montre par EcranGenere.ApercuEdition ; null ou
   *  absent sur la demonstration et pour une ligne ajoutee. */
  idEdition?: number | null
}
/** Lettre simple, recommandee (LR) ou recommandee avec accuse de reception (LRAR) : le choix de la case Impression qui part. */
export type ModeEnvoi = 'simple' | 'lr' | 'lrar'
/** Le destinataire d'une edition (Metier/ArbreGed.cs, DetailEdition) : champs d'OPE_DESTINATAIRE (RIG v2). */
export interface DetailEdition {
  designation: string
  attentionDe: string
  adressePostale: string
  typePapier: string
  telephone: string
  siren: string
  natureCoffreFort: string
  coffreFort: string
  natureTribunalDigital: string
  tribunalDigital: string
  erreurTribunalDigital: string
  courriel: string
  conserverPjOrigine: boolean
  observation: string
  /** Le modele du courriel (type EMAILMOD_TYPE de RIG v2) ; vide sans modele. */
  modeleCourriel?: string
}
/** Le travail en cours sur l'affaire et les derniers gestes poses dessus. */
export interface EnCoursDossierVue {
  /** Le plus urgent d'abord. */
  travail: TravailDossierVue[]
  /** Les lignes dont le delai legal est depasse. */
  horsDelai: number
  /** Du plus recent au plus ancien. */
  activite: ActivitePaletteVue[]
}
export interface TravailDossierVue {
  /** dem | cmd | cou | doc */
  nature: string
  numero: string
  titre: string
  detail: string
  etat: string
  /** al | ok | vide */
  ton: string
  filet: string
  qui: AgentPaletteVue | null
  aMoi: boolean
  /** « M'attribuer » (geste « paletteAttribuer ») : meme regle que la palette. */
  attribuable: boolean
  delai: string | null
  /** L'ecran que la ligne ouvre pour ce dossier (geste « enCoursOuvrir ») ; vide = aucun. */
  ecranLibelle: string
}
/** Un verbe de la barre d'actions du dossier et ses actions disponibles. */
export interface VerbeActionsVue {
  verbe: string
  actions: ActionDossierVue[]
  /** Le code de l'action que le verbe garde en BOUTON quand la barre le replie (le Kbis, les
   *  factures, le courrier ; un verbe d'une seule action, elle) ; null : le verbe entier en menu. */
  principale: string | null
}
export interface ActionDossierVue {
  /** Ce que remonte le geste « actionDossier ». */
  code: string
  libelle: string
  /** Sa lettre au clavier, menu du verbe ouvert ; null si elle n'en a pas (Encaissements). */
  touche: string | null
  detail: string
  /** Elle ouvre un ecran dans un onglet (sinon elle agit dans la page). */
  ecran: boolean
  /** Le texte qu'elle copie dans le presse-papiers, sans remonter au C# ; null sinon. */
  copie: string | null
  /** L'agent n'a pas le droit de RIG v2 qu'elle demande : le motif du serveur (« Vous n'êtes pas autorisé à exécuter le processus 'JREG'. »).
   *  La barre la montre grisee, ce motif en infobulle, et ne la joue pas (TRA-014, lot 37). Absent ou null : permise. */
  refus?: string | null
}
export interface PieceHistoriqueVue {
  id: string
  date: string
  libelle: string
  rubrique: string
  origine: string
  pages: number
  judiciaire: boolean
  actif: boolean
  /** La teinte du lisere de sa rubrique dans l'arbre (1 a 8), 0 hors rubrique. */
  groupe: number
}
/** Une note du fil, ou une valeur changee dans le formulaire (modification = vrai). */
export interface MessageFilVue {
  initiales: string
  auteur: string
  quand: string
  texte: string
  modification: boolean
  champ: string
  avant: string
  apres: string
}
export interface SommaireVue { champs: ChampSommaireVue[], mention: string }
/** ouvre : le numéro qu'un clic ouvre (le dossier RCS du débiteur d'une procédure collective) ; absent, la puce n'est pas un lien. */
export interface ChampSommaireVue { libelle: string, valeur: string, mono: boolean, ouvre?: string | null }
export interface BandeauDefautsVue { nombre: number, erreur: boolean, liens: LienDefautVue[] }
export interface LienDefautVue {
  indexEtape: number
  fiche: number
  refuse: boolean
  titre: string
  etape: string
  suffixe: string
  nombre: number
}

export interface TacheVue {
  /** La saisie est revenue de ce qui etait garde (Pont/PlanTravailSaisies.cs) : ce que l'agent en lit ; null sinon. */
  reprise?: string | null
  code: string
  titre: string
  toutLeDossier: boolean
  texteTout: string
  faits: number
  exiges: number
  facultatifs: number
  reste: string | null
  complete: boolean
  peutClore: boolean
  raison: string
  lignes: LignesTacheVue | null
  cases: CaseTacheVue[]
  casesFaites: number
  casesExigees: number
  effets: EffetTacheVue[]
  effetsTraites: number
  effetsObligatoires: number
}
export interface LignesTacheVue { libelle: string, lignes: LigneTacheVue[], titreAjout: string, retrait: boolean }
export interface LigneTacheVue { rang: number, trous: number, courante: boolean }
export interface CaseTacheVue { libelle: string, exige: boolean, rempli: boolean, valeur: string, titre: string }
export interface EffetTacheVue {
  code: string
  libelle: string
  obligatoire: boolean
  atteste: boolean
  coche: boolean
  cible: boolean
  titre: string
  sansPiece: boolean
  titreLibelle: string
  piece: string
}

export interface FicheColonneVue { branche: string, session: string, version: number }

export interface EtapesVue {
  courante: number
  /** Le nombre d'etapes de la liste : le controle n'en fait plus partie. */
  total: number
  oeil: boolean
  pas: PasEtapeVue[]
  pages: PageEtapeVue[]
  /** Le controle du dossier, calcule a chaque rendu : il vit dans le pied du panneau. */
  recap: RecapVue
  /** Les champs de l'etape CONTROLE (etat du dossier, mention), dans le pied a cote de « Valider le dossier ». */
  controle: ChampSaisieVue[]
}
export interface PasEtapeVue {
  etat: string
  courant: boolean
  pastille: string
  titre: string
  fiches: number
  unite: string
  refuses: number
  manquants: number
  remplis: number
  total: number
}
export interface PageEtapeVue {
  code: string
  courante: boolean
  /** Depliee dans l'accordeon : seules les etapes ouvertes portent leurs champs. */
  ouverte: boolean
  titre: string
  source: string
  fiches: OngletsFichesVue | null
  champs: ChampSaisieVue[]
}
export interface OngletsFichesVue { unite: string, nombre: number, actif: number }
export interface ChampSaisieVue {
  libelle: string
  colonne: string
  type: string
  exemple: string
  obligatoire: boolean
  largeur: string
  choix: string[]
  valeur: string
  refus: string | null
  manque: boolean
}
export interface RecapVue {
  valide: boolean
  nombre: number
  titre: string
  aManquer: number
  refusees: number
  groupes: GroupeRecapVue[]
}
export interface GroupeRecapVue {
  indexEtape: number
  fiche: number
  etape: string
  multi: boolean
  unite: string
  nombre: number
  points: PointRecapVue[]
}
export interface PointRecapVue { champ: string, motif: string, colonne: string, manquant: boolean }

export interface ApercuColonneVue { detachees: number, apercu: ApercuVue | null }
export interface ApercuVue {
  extension: string
  pages: number
  date: string
  libelle: string
  message: string
  pdf: boolean
  fichier: string
  /** La page ou le PDF s'ouvre : 1, ou celle du passage lu quand la page Recherche l'ouvre. */
  page: number
  kbis: VueKbis | null
  feuilles: FeuilleApercuVue[]
  /** « Editer » ouvre le formulaire de la piece ; faux pour un courrier ecrit pour l'affaire, qui n'en a aucun. */
  editable: boolean
  /** Une piece du greffe : ce qui la situe (son depot, sa formalite, le destinataire d'une edition) ; vide sur la demonstration. */
  origine?: string
  /** Une piece du greffe dont le fichier ne s'affiche pas : ce qui se dit a sa place. */
  document?: DocumentPiece | null
  /** Les gestes grises, avec leur raison ; null sur la demonstration. */
  refus?: RefusGestesVue | null
}
/** Ou en est le document d'une piece du greffe (Metier/DocumentPartage.cs, DocumentPiece). */
export interface DocumentPiece {
  etat: 'lecture' | 'affiche' | 'externe' | 'web' | 'absent' | 'panne'
  titre: string
  texte: string
  adresse: string
  /** Le geste « documentOuvrir » : l'ouvrir dans son logiciel ou sur son site, ou le relire. */
  bouton: string | null
}
/** Pourquoi un geste sur le document est grise ; null : il agit. */
export interface RefusGestesVue {
  imprimer: string | null
  detacher: string | null
  sauvegarder: string | null
  envoiMail: string | null
}
export interface FeuilleApercuVue { numero: number, total: number, texte: string, valeurs: ValeurApercuVue[] | null }
export interface ValeurApercuVue { libelle: string, valeur: string }

// ---- Les modales ----
export interface ImpressionVue {
  libelle: string
  imprimantes: string[]
  files: string[]
  papiers: string[]
  imprimante: string
  file: string
  papier: string
  exemplaires: number
  rectoVerso: boolean
}
export interface EnvoiMailVue {
  libelle: string
  destinataires: string[]
  messages: string[]
  message: number
  corps: string
  destinataire: string
  peutEnvoyer: boolean
  /** La saisie est revenue de ce qui etait garde (Pont/PlanTravailSaisies.cs) : ce que l'agent en lit ; null sinon. */
  reprise?: string | null
}
/** La fenetre d'impression ou d'envoi d'un dossier du greffe (Pont/DossierDuGreffeSortie.cs, SortiePiecesVue). */
export interface SortiePiecesVue {
  /** Change quand les champs repartent de la session : une ouverture, un modele choisi. */
  numero: number
  mail: boolean
  titre: string
  pieces: number
  sansFichier: number
  etat: 'lecture' | 'saisie' | 'envoi' | 'fait' | 'ferme'
  message: string
  pret: boolean
  imprimantes: string[]
  imprimante: string
  exemplaires: number
  /** Aucune feuille ne sort : le serveur ecrit un fichier PDF. */
  simulee: boolean
  modeles: { type: string, libelle: string }[]
  modele: string
  destinataires: string
  sujet: string
  corps: string
  texteFige: boolean
  confidentiel: boolean
  accepte: boolean
  reprise?: string | null
}
export interface NouveauVue { cible: string, natures: NatureVue[] }
export interface NatureVue { code: string, titre: string, extension: string }
/** Le menu du clic droit (Pont/PlanTravailVue.cs, MenuNoeudVue). */
export interface MenuNoeudVue {
  titre: string
  x: number
  y: number
  estPiece: boolean
  /** Un dossier : les pieces qu'il range, sous-dossiers compris ; 0 pour une piece ou une fiche. */
  pieces: number
  /** Ce que « Copier » met dans le presse-papiers : le numero d'un dossier numerote, sinon le libelle. */
  copie: string
  copieNumero: boolean
  /** Les gestes grises sur cet element d'un dossier du greffe, avec leur raison ; null sur la demonstration. */
  refus?: RefusGestesVue | null
}
