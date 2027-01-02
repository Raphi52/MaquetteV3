using System.Globalization;
using System.Text.Json;
using RigV3.Contrats.Socle;
using RigV3Desktop.Pont.EcransGeneres;

namespace RigV3Desktop.Pont;

// ============================================================
// LA VUE du plan de travail et SES GESTES (lot 2 du plan « finir le passage a
// React », 19/11/2026). Ce que le balisage de Home.razor lisait dans son @code
// est calcule ici, UNE fois par rendu, et rendu par web/src/plan/ ; chaque
// @onclick / @oninput / @onpointer... du .razor devient un geste nomme, joue
// par Agir sur les MEMES methodes (Pont/PlanTravail.cs).
//
// Un record par bloc du balisage, memes noms que web/src/plan/types.ts
// (proprietes en camelCase) : un champ renomme d'un cote casse le typecheck de
// l'autre a la relecture.
// ============================================================

/// <summary>Toute la page : l'accueil (lot 1) et le plan de travail.</summary>
/// <param name="FondUni">Le fond uni choisi au meme endroit (AccueilEtat.FondUni), vide pour l'image du theme : ThemeRig le peint
/// derriere tous les ecrans (30/12/2026, conv-3321).</param>
/// <param name="Panneaux">La matiere des panneaux (AccueilEtat.Panneaux : « theme », « clair », « sombre », « verre »), choisie
/// dans les reglages de l'accueil a cote du theme : la page la pose sur &lt;html&gt; (data-rig-panneaux, web/src/composants/ThemeRig.tsx)
/// et chaque ecran qui pose la portee .rig-panneau (wwwroot/rig-panneaux.css) la suit (19/12/2026, plan-206476cf).</param>
/// <param name="Icones">Le jeu d'icones choisi au meme endroit (AccueilEtat.Icones) : pose sur &lt;html&gt; lui aussi (data-rig-icones),
/// il habille les onglets et l'icone de chaque vue, sur l'accueil comme ailleurs (22/12/2026, conv-3066).</param>
/// <param name="TailleTextes">La taille des textes choisie au meme endroit, en pour cent (AccueilEtat.TailleTextes) : tous les ecrans la
/// suivent (data-rig-textes, wwwroot/rig-tailles.css ; 31/12/2026, conv-3309).</param>
/// <param name="Geste">Le numero du dernier geste du plan de travail joue (GestePlan.Numero) : la
/// page n'affiche jamais une vue plus ancienne que son dernier geste.</param>
/// <param name="Barre">Faux dans la fenetre d'un onglet sorti (ni barre, ni accueil). La barre
/// du haut porte les onglets et les boutons de la fenetre (19/11/2026, « comme Brave »).</param>
/// <param name="Onglets">Nul quand aucun onglet n'est ouvert.</param>
/// <param name="FinsDeGlisse">Avance quand le C# termine lui-meme un glisser d'onglet (onglet arrache).</param>
/// <param name="Pagination">Avance quand l'observateur de defilement des etapes doit etre rebranche.</param>
/// <param name="Defilement">Le dernier defilement de la zone des etapes demande par le C#.</param>
/// <param name="EcranParametres">Le code de l'ecran « Parametres » (scanners, imprimantes : Pont/EcranParametres.cs) que la boite a
/// outils de la barre du bas de l'accueil ouvre (demande du 22/12/2026, conv-3082 ; avant, une roue en haut a droite de la fenetre) ; il vient d'ici, seul l'aiguillage nomme les codes cote page (tests/NomMetierCheck).</param>
public sealed record VueApplication(string Theme, string FondUni, string Panneaux, string Icones, int TailleTextes, int Geste, bool Barre, VuePlanAccueil? Accueil,
                                    OngletBarreVue[]? Onglets, int FinsDeGlisse, ProcVue? Proc,
                                    DossierVue? Dossier, ImpressionVue? Impression, EnvoiMailVue? EnvoiMail,
                                    NouveauVue? Nouveau, MenuNoeudVue? MenuNoeud,
                                    int Pagination, DefilementVue? Defilement, PaletteVue? Palette, string EcranParametres)
{
    /// <summary>La fenetre « Écrire » d'un courrier de la barre, avant de l'ecrire (lot 24, SessionPlanTravail.VueEcritureCourrier) ; null fermee.</summary>
    public EcritureCourrierVue? EcritureCourrier { get; init; }
    /// <summary>Imprimer ou envoyer par mail les pieces d'un dossier du greffe (SessionPlanTravail.VueSortie) ; null fermee.</summary>
    public SortiePiecesVue? SortiePieces { get; init; }

    /// <summary>Pourquoi un onglet n'a pas ete sorti ou ferme (une saisie en cours, Pont/PlanTravailSaisies.cs) ; nul sinon.</summary>
    public string? AvisOnglets { get; init; }
}

/// <summary>Un geste de la page pour le plan de travail, numerote par la page.</summary>
public sealed record GestePlan(string Nom, JsonElement Valeur, int Numero);

/// <param name="Verbe">L'operation du menu qui range la vue, dont l'onglet porte le dessin ; nul hors du menu.</param>
public sealed record OngletBarreVue(string Code, string Libelle, bool Actif, bool Detache, bool Glisse,
                                    VerbeOngletVue? Verbe);
/// <summary>L'operation d'un onglet (MomentMenu) : son <paramref name="Titre"/>, ou son domaine
/// (<paramref name="Teinte"/>) quand la barre du bas le regroupe en un bouton, choisit le dessin de
/// l'onglet, le meme que ce bouton (web/src/accueil/nouveau/illustrationsDock.tsx, cleOnglet).</summary>
public sealed record VerbeOngletVue(string Titre, string Teinte);

public sealed record DefilementVue(int Numero, int Index, bool Doux);

// ---- L'ecran de procedure (div.rig-proc) ----
/// <summary>
/// L'ecran ouvert. Rien n'est affiche au-dessus de lui (19/11/2026, conv-2010) : la
/// ligne du titre (etoile, Fermer) et le bandeau des ecrans voisins ont ete retires
/// de tous les ecrans — l'onglet porte le titre, sa croix ferme, l'etoile est au menu.
/// <c>Libelle</c> sert encore a l'ecran « a venir » (EcranNonMaquette), qui se nomme.
/// </summary>
public sealed record ProcVue(string Code, string Libelle, EcranProcVue Ecran);

/// <summary>Ce que les ecrans recevaient de Home.razor en parametres.</summary>
/// <param name="Valides">Les dossiers des demandes qui ont passe le controle final (EcranDemandes).</param>
/// <param name="CleOuverture">Change avec le SIREN : l'ecran d'ouverture est reconstruit (@key).</param>
/// <param name="Lot">La session de l'ecran des taches en lot, ouverte ici avec l'etat vivant.</param>
/// <param name="Motif">Pourquoi la procedure n'a pas d'ecran (EcranNonMaquette).</param>
/// <param name="Recherche">La page « Recherche » (la palette etalee en page) ; null pour les autres ecrans.</param>
/// <param name="Dossier">L'affaire depuis laquelle l'ecran a ete ouvert (barre d'actions du dossier,
/// Pont/PlanTravailActions.cs) : la puce « ← Dossier » y ramene. Null pour un ecran ouvert d'ailleurs.</param>
/// <param name="Descripteur">Le descripteur d'un ecran generique (Pont/EcransGeneres/), monte par
/// web/src/ecrans/EcranGenere.tsx ; null pour une procedure sans descripteur (EcranNonMaquette).
/// fix-ok: sans ce champ, l'aiguillage React ne recevait jamais de descripteur : EcranProcVue n'en
/// portait aucun (mesure : un seul constructeur, VueProc), donc EcranGenere ne pouvait pas etre monte.</param>
public sealed record EcranProcVue(string[] Valides, string? SirenDemande, string CleOuverture,
                                  SessionEcranVue? Lot, string? Motif, PaletteVue? Recherche,
                                  ContexteDossierVue? Dossier, DescripteurEcran? Descripteur)
{
    /// <summary>La fiche sur laquelle un GESTE a ouvert cet ecran genere (ResultatGeste.Ouvrir : « Envoyer au VGED » ouvre « Dossier RCS » sur
    /// le dossier du depot ; lot 19 du plan-0b5d53ce) ; null pour un ecran ouvert d'ailleurs.</summary>
    public OuvertureEcranVue? Ouverture { get; init; }

    /// <summary>Le groupe sur lequel une entree du menu a ouvert cet ecran genere (« Ordonnances du juge-commissaire ») ; null : ouvert par
    /// son entree sans groupe, ou d'ailleurs.</summary>
    public GroupeEcranVue? Groupe { get; init; }

    /// <summary>La page « Hors du greffe » (Pont/PlanTravailHorsGreffe.cs) ; null pour les autres ecrans.</summary>
    public HorsGreffeVue? HorsGreffe { get; init; }
}

/// <summary>Une ouverture d'ecran par un geste : la fiche a ouvrir aussitot (le groupe et l'identifiant d'une ligne du lecteur de l'ecran, son
/// nom ; Contrats OuvertureEcran), et son numero -- chaque ouverture remonte l'ecran a neuf (web/src/plan/Aiguillage.tsx), meme sur la meme
/// fiche.</summary>
public sealed record OuvertureEcranVue(string Groupe, string Id, string Nom, int Numero);

/// <summary>Le groupe sur lequel une entree du menu a ouvert un ecran genere (EntreeMenu.Groupe, Pont/MenuAccueil.cs ; plan-2e5c5f29, lot 1) :
/// sa liste s'ouvre filtree sur lui, et l'agent peut retirer le filtre. Son numero remonte l'ecran a neuf quand le groupe change.</summary>
public sealed record GroupeEcranVue(string Groupe, int Numero);

/// <summary>Le contexte d'une affaire transmis a l'ecran ouvert pour elle.</summary>
/// <param name="Nom">La denomination (fiche sommaire), sinon l'objet de l'affaire.</param>
public sealed record ContexteDossierVue(string Numero, string Siren, string Objet, string Type, string Nom)
{
    /// <summary>L'ecran s'ouvre SUR l'affaire (Pont/EcranSurDossier.cs) ; faux : l'ecran entier, il n'en garde que le retour (« ← Dossier »).</summary>
    public bool Vise { get; init; } = true;

    /// <summary>L'ecran est dans la fenetre d'un onglet SORTI : la page y nomme l'affaire, sans retour -- son onglet est dans la fenetre principale.</summary>
    public bool Sortie { get; init; }

    /// <summary>Le champ de sa saisie qui recoit le numero de l'affaire (« Dossier RCS › Numéro de gestion ») ; null s'il n'en a pas.</summary>
    public string? Champ { get; init; }
}

public sealed record SessionEcranVue(string Session, int Version);

// ---- La visionneuse d'affaire (div.rig-vged) ----
/// <param name="ArbreReplie">L'arbre est replie (au depart) : sa colonne devient un rail etroit a gauche, qui le rouvre
/// (proposition 3 « Colonne de numeros » du /draft du 03/12/2026, conv-2344).</param>
/// <param name="Chemin">Les libelles du numero de l'affaire jusqu'a l'element choisi dans l'arbre.</param>
/// <param name="Pieces">Le nombre de pieces que l'arbre montre a ce login.</param>
/// <param name="Fil">Le fil de l'affaire, du plus ancien au plus recent (en tete de la colonne de droite, au-dessus de l'historique).</param>
/// <param name="SuiviReplie">La colonne de suivi est repliee a droite : un rail la remplace, et sa
/// poignee (la troisieme, qui regle sa largeur) disparait avec elle (demande du 19/11/2026).</param>
/// <param name="TriClasseur">Le classement de la carte ouverte du classeur : « date » ou « dossier »
/// (AccueilEtat.TriClasseur, retenu d'une affaire a l'autre et au redemarrage).</param>
/// <param name="Sortie">L'affaire est montree dans la fenetre de son onglet SORTI (FenetreVue) :
/// il n'y a pas d'accueil derriere elle, la fleche « Retour à l'accueil » disparait.</param>
/// <param name="Actions">La barre d'actions de l'entete, un groupe par verbe (Metier/ActionsDossier.cs,
/// Pont/PlanTravailActions.cs) ; dans la fenetre d'un onglet sorti, sans les ecrans.</param>
/// <param name="Editions">Le tableau des editions de l'affaire, montre par le panneau des editions
/// (Pont/PlanTravailEditions.cs) : une ligne par groupe ou par destinataire, dans l'ordre de RIG v2.</param>
/// <param name="EditionsReplie">Le panneau des editions est replie en bas : une barre le remplace, et sa
/// poignee disparait avec lui.</param>
/// <param name="EditionsHauteur">La hauteur du panneau des editions deplie, en pixels, glissee a sa poignee.</param>
/// <param name="EditionsErreurs">Les erreurs du tableau des editions qui bloquent « Envoyer » (regles de RIG v2).</param>
/// <param name="EditionsFigees">Les cases que la chaine d'edition de RIG v2 ne laisse plus changer, sur les editions lues
/// dans la file de la base ; aucune sur la demonstration.</param>
/// <param name="EditionsVide">Ce que le tableau dit sans edition : la demonstration, la lecture de la file en cours,
/// « Aucune édition en attente », ou le motif du serveur.</param>
/// <param name="EditionsAvis">Ce que la barre des editions dit apres « Envoyer » ; null sinon.</param>
/// <param name="EditionsSuggestions">Ce que chaque champ du tableau des editions suggere pendant la saisie, par canal.</param>
/// <param name="EditionsDestinataires">Les destinataires que le bouton « Ajouter un destinataire » des editions propose ;
/// vide, pas de bouton (Pont/PlanTravailEditions.cs, DestinatairesProposables).</param>
/// <param name="EditionsDocuments">Les documents de l'affaire que la lecture de la file rend, que le choix du document propose apres
/// ceux du tableau ; aucun sur la demonstration (Pont/PlanTravailEditions.cs, DocumentsProposables).</param>
public sealed record DossierVue(string Numero, string Objet, string Siren, string Type, string Statut,
                                bool BoutonDocument, SommaireVue Sommaire, BandeauDefautsVue? Bandeau,
                                string StyleCorps, TacheVue? Tache, string Filtre, LigneArbreVue Arbre,
                                bool Poignee, FicheColonneVue? Fiche, EtapesVue? Etapes, bool Poignee2,
                                ApercuColonneVue? Apercu, bool Voile, PieceHistoriqueVue[] Historique,
                                bool ArbreReplie, string[] Chemin, int Pieces, MessageFilVue[] Fil,
                                bool SuiviReplie, string TriClasseur, bool Sortie,
                                VerbeActionsVue[] Actions, EnCoursDossierVue EnCours,
                                LigneEdition[] Editions, bool EditionsReplie, double EditionsHauteur,
                                EditionErreur[] EditionsErreurs, EditionFigee[] EditionsFigees, string EditionsVide,
                                string? EditionsAvis, SuggestionsEditions EditionsSuggestions,
                                DestinataireEdition[] EditionsDestinataires, DocumentAjoutable[] EditionsDocuments)
{
    /// <summary>Compteur de dossiers valides, code greffe grave et dossier suivant pret a enchainer (Pont/PlanTravailScellement.cs).</summary>
    public ScellementVue? Scellement { get; init; }

    /// <summary>Combien d'envois des editions le serveur a acceptes depuis l'ouverture de la fenetre : l'ecran fait partir ses
    /// enveloppes quand ce nombre monte, et seulement la (web/src/plan/enveloppes/, conv-2687).</summary>
    public int EditionsEnvois { get; init; }

    /// <summary>Ce que l'agent avait change dans les editions est revenu apres une fermeture (Pont/PlanTravailEditions.cs, ReposerEditions) :
    /// ce que le panneau en dit, avec « Repartir à vide » ; null, rien.</summary>
    public string? EditionsReprise { get; init; }

    /// <summary>Ce qu'un dossier du greffe dit a la place de ses informations : lecture en cours, numero inconnu, panne, pas encore lues
    /// (Pont/DossierDuGreffe.cs) ; null sur la demonstration.</summary>
    public AvisDossierVue? Avis { get; init; }

    /// <summary>Ou en est la lecture des pieces d'un dossier du greffe : en cours ou en panne (Pont/DossierDuGreffePieces.cs) ; null quand elles
    /// sont la, et sur la demonstration.</summary>
    public AvisDossierVue? AvisPieces { get; init; }

    /// <summary>L'onglet montre par le ruban de l'entete, et l'element choisi qui a le sien (Pont/PlanTravailRuban.cs).</summary>
    public required RubanVue Ruban { get; init; }

    /// <summary>« Toutes les actions » ouvert sur ce dossier (Pont/PlanTravailToutesActions.cs) ; null, ferme.</summary>
    public ToutesActionsVue? ToutesActions { get; init; }

    /// <summary>Une affaire de demonstration, pas un dossier du greffe : la page le dit (« Exemple »), et son fil garde les valeurs changees
    /// dans le formulaire. Regle commune du plan-000b8029 : sans serveur, la demonstration reste telle quelle, marquee « exemple ».</summary>
    public bool Exemple { get; init; }
}
// fix-ok: champ neuf (EditionsDocuments), pas un correctif -- mesure (plan-b3b4f134 lot 4) : la vue ne portait pas les DocumentsProposables lus.

/// <summary>Un verbe de la barre d'actions et ses actions disponibles.</summary>
public sealed record VerbeActionsVue(string Verbe, ActionDossierVue[] Actions, string? Principale);

/// <summary>Une action de la barre du dossier.</summary>
/// <param name="Code">Ce que la page remonte par le geste « actionDossier ».</param>
/// <param name="Touche">Sa lettre au clavier, menu du verbe ouvert ; nulle si elle n'en a pas.</param>
/// <param name="Ecran">Elle ouvre un ecran dans un onglet (sinon elle agit dans la page).</param>
/// <param name="Copie">Le texte qu'elle met dans le presse-papiers, joue par la page ; nul sinon.</param>
/// <param name="Refus">L'agent n'a pas le droit de RIG v2 qu'elle demande : le motif du serveur (« Vous n'êtes pas autorisé à exécuter le
/// processus 'JREG'. ») ; la barre la montre grisee, ce motif en infobulle, et ne la joue pas. Nul : permise (ou pas encore verifiee).</param>
public sealed record ActionDossierVue(string Code, string Libelle, string? Touche, string Detail,
                                      bool Ecran, string? Copie, string? Refus = null);

/// <summary>
/// Ce qui est EN COURS sur l'affaire, en tete de l'onglet « Suivi » (plan « Vue du dossier =
/// coeur des actions », lot 3) : le travail qui la porte et les derniers gestes poses dessus.
/// </summary>
/// <param name="Travail">Le plus urgent d'abord (RecherchePalette.TravailDuDossier).</param>
/// <param name="HorsDelai">Les lignes dont le delai legal est depasse : le rail replie les montre en alerte.</param>
/// <param name="Activite">Les derniers gestes sur l'affaire, du plus recent au plus ancien (RecherchePalette.Activite).</param>
public sealed record EnCoursDossierVue(TravailDossierVue[] Travail, int HorsDelai, ActivitePaletteVue[] Activite);

/// <summary>Une ligne du travail en cours sur l'affaire.</summary>
/// <param name="Nature">« dem » demande, « cmd » commande web, « cou » courrier, « doc » acte numerise.</param>
/// <param name="Ton">Couleur de la pastille d'etat : « al » (alerte), « ok », ou vide.</param>
/// <param name="Qui">L'agent qui s'en occupe ; nul = personne.</param>
/// <param name="Attribuable">« M'attribuer » : meme regle que la palette (RecherchePalette.Attribuable).</param>
/// <param name="EcranLibelle">L'ecran que la ligne ouvre pour ce dossier (geste « enCoursOuvrir »),
/// nomme comme son onglet ; vide = aucun (hors du perimetre du login, fenetre d'un onglet sorti).</param>
public sealed record TravailDossierVue(string Nature, string Numero, string Titre, string Detail, string Etat,
                                       string Ton, string Filet, AgentPaletteVue? Qui, bool AMoi,
                                       bool Attribuable, string? Delai, string EcranLibelle);

/// <summary>
/// Un message du FIL de l'affaire : une note ecrite dans l'onglet « Fil », ou une valeur
/// changee dans le formulaire (la trace des modifications, Modification = vrai).
/// </summary>
/// <param name="Quand">« 10:42 » le jour meme, « hier 16:20 », sinon « 12/03/2024 10:42 ».</param>
/// <param name="Champ">Le champ modifie (vide pour une note).</param>
public sealed record MessageFilVue(string Initiales, string Auteur, string Quand, string Texte,
                                   bool Modification, string Champ, string Avant, string Apres);

/// <summary>
/// Une piece DATEE de l'affaire, dans l'historique sous les donnees (proposition
/// « Historique sous les donnees » du /draft du 19/11/2026) : la plus recente en tete.
/// </summary>
/// <param name="Id">Le meme identifiant que la ligne de l'arbre : le clic ouvre cette piece.</param>
/// <param name="Rubrique">Le dossier qui range la piece dans l'arbre (« Depots d'actes »...).</param>
/// <param name="Judiciaire">La piece est sous la branche « Judiciaire » (point bleu, sinon or).</param>
/// <param name="Actif">La piece est celle ouverte a droite, ou celle choisie dans l'arbre.</param>
/// <param name="Groupe">La teinte du lisere de sa rubrique dans l'arbre (0 hors rubrique) : son
/// point prend la meme couleur, on voit d'un coup d'oeil ce qui va ensemble.</param>
public sealed record PieceHistoriqueVue(string Id, string Date, string Libelle, string Rubrique,
                                        string Origine, int Pages, bool Judiciaire, bool Actif,
                                        int Groupe = 0);

public sealed record SommaireVue(ChampSommaireVue[] Champs, string Mention);
/// <param name="Ouvre">Le numéro qu'un clic sur la puce ouvre (le dossier RCS du débiteur d'une procédure collective, Pont/DossierDuGreffeJudiciaire.cs) ;
/// null : la puce n'est pas un lien.</param>
public sealed record ChampSommaireVue(string Libelle, string Valeur, bool Mono)
{
    public string? Ouvre { get; init; }
}

public sealed record BandeauDefautsVue(int Nombre, bool Erreur, LienDefautVue[] Liens);
/// <param name="Suffixe">« (Dirigeant 2) » quand l'etape a plusieurs fiches, vide sinon.</param>
public sealed record LienDefautVue(int IndexEtape, int Fiche, bool Refuse, string Titre, string Etape,
                                   string Suffixe, int Nombre);

/// <summary>Le mode tache : bandeau au-dessus de l'arbre, lignes, checklists en pied.</summary>
public sealed record TacheVue(string Code, string Titre, bool ToutLeDossier, string TexteTout,
                              int Faits, int Exiges, int Facultatifs, string? Reste, bool Complete,
                              bool PeutClore, string Raison, LignesTacheVue? Lignes,
                              CaseTacheVue[] Cases, int CasesFaites, int CasesExigees,
                              EffetTacheVue[] Effets, int EffetsTraites, int EffetsObligatoires)
{
    /// <summary>Comme <see cref="EnvoiMailVue.Reprise"/>.</summary>
    public string? Reprise { get; init; }
}
public sealed record LignesTacheVue(string Libelle, LigneTacheVue[] Lignes, string TitreAjout, bool Retrait);
public sealed record LigneTacheVue(int Rang, int Trous, bool Courante);
public sealed record CaseTacheVue(string Libelle, bool Exige, bool Rempli, string Valeur, string Titre);
public sealed record EffetTacheVue(string Code, string Libelle, bool Obligatoire, bool Atteste, bool Coche,
                                   bool Cible, string Titre, bool SansPiece, string TitreLibelle, string Piece);

/// <summary>« Informations du dossier / des formalites / des depots » : la fiche a session.</summary>
/// <param name="Branche">Laquelle des trois fiches du .razor (un composant different par branche).</param>
public sealed record FicheColonneVue(string Branche, string Session, int Version);

/// <summary>La saisie guidee en ACCORDEON : une ligne par etape, qui se deplie
/// (proposition 6 « En-tete en bas » du /draft du 19/11/2026, conv-2022).</summary>
/// <param name="Total">Le nombre d'etapes de la LISTE : le controle n'en fait plus partie.</param>
/// <param name="Recap">Le controle du dossier, calcule a chaque rendu : son bilan se
/// deroule sous la pastille des points a corriger de l'entete (proposition 3 du /draft
/// du 03/12/2026, conv-2344).</param>
/// <param name="Controle">Les champs visibles de l'etape CONTROLE (etat du dossier,
/// mention), poses dans le pied a cote de « Valider le dossier » : l'etape n'est plus
/// une ligne de l'accordeon (19/11/2026, conv-2022).</param>
public sealed record EtapesVue(int Courante, int Total, bool Oeil, PasEtapeVue[] Pas,
                               PageEtapeVue[] Pages, RecapVue Recap, ChampSaisieVue[] Controle);
/// <param name="Fiches">« 3 dirigeants » : le nombre, ou 0 quand il ne s'affiche pas.</param>
public sealed record PasEtapeVue(string Etat, bool Courant, string Pastille, string Titre, int Fiches,
                                 string Unite, int Refuses, int Manquants, int Remplis, int Total);
/// <param name="Ouverte">L'etape est depliee dans l'accordeon : seules les etapes
/// ouvertes portent leurs champs (une etape repliee n'est qu'une ligne).</param>
public sealed record PageEtapeVue(string Code, bool Courante, bool Ouverte, string Titre, string Source,
                                  OngletsFichesVue? Fiches, ChampSaisieVue[] Champs);
public sealed record OngletsFichesVue(string Unite, int Nombre, int Actif);
public sealed record ChampSaisieVue(string Libelle, string Colonne, string Type, string Exemple,
                                    bool Obligatoire, string Largeur, string[] Choix, string Valeur,
                                    string? Refus, bool Manque);
/// <summary>Le controle final, dans le pied des etapes : ce qui bloque, par etape.</summary>
public sealed record RecapVue(bool Valide, int Nombre, string Titre, int AManquer, int Refusees,
                              GroupeRecapVue[] Groupes);
public sealed record GroupeRecapVue(int IndexEtape, int Fiche, string Etape, bool Multi, string Unite,
                                    int Nombre, PointRecapVue[] Points);
public sealed record PointRecapVue(string Champ, string Motif, string Colonne, bool Manquant);

/// <summary>La colonne de droite : documents sortis et apercu de la piece.</summary>
public sealed record ApercuColonneVue(int Detachees, ApercuVue? Apercu);
/// <param name="Editable">« Editer » ouvre le formulaire de la piece ; faux pour le courrier produit,
/// qui n'en a aucun (SessionPlanTravail.HorsSaisie).</param>
public sealed record ApercuVue(string Extension, int Pages, string Date, string Libelle, string Message,
                               bool Pdf, string Fichier, int Page, VueKbis? Kbis, FeuilleApercuVue[] Feuilles,
                               bool Editable)
{
    /// <summary>Une piece du greffe : ce qui la situe (« Dépôt n°A2025/008570 du 10/07/2025 ») ; vide sur la demonstration.</summary>
    public string Origine { get; init; } = "";

    /// <summary>Une piece du greffe dont le fichier ne s'affiche pas : ce qui se dit a sa place, et le geste qui l'ouvre ailleurs.</summary>
    public DocumentPiece? Document { get; init; }

    /// <summary>Les gestes grises sur cette piece, avec leur raison ; null sur la demonstration, ou tous sont simules.</summary>
    public RefusGestesVue? Refus { get; init; }
}
/// <summary>Pourquoi un geste sur le document est grise ; null : il agit.</summary>
public sealed record RefusGestesVue(string? Imprimer, string? Detacher, string? Sauvegarder, string? EnvoiMail);
public sealed record FeuilleApercuVue(int Numero, int Total, string Texte, ValeurApercuVue[]? Valeurs);
public sealed record ValeurApercuVue(string Libelle, string Valeur);

// ---- Les modales ----
public sealed record ImpressionVue(string Libelle, string[] Imprimantes, string[] Files, string[] Papiers,
                                   string Imprimante, string File, string Papier, int Exemplaires,
                                   bool RectoVerso);
public sealed record EnvoiMailVue(string Libelle, string[] Destinataires, string[] Messages, int Message,
                                  string Corps, string Destinataire, bool PeutEnvoyer)
{
    /// <summary>La saisie est revenue de ce qui etait garde (Pont/PlanTravailSaisies.cs) : ce que l'agent en lit ; null sinon.</summary>
    public string? Reprise { get; init; }
}
/// <summary>La fenetre « Écrire » d'un courrier de la barre (lot 24) : le courrier et son dossier, le destinataire, le texte d'un courrier libre,
/// le canal (RoutesCourriers.CanalCourrier ou CanalCourriel) et, par courriel, l'adresse et le modele choisi parmi ceux du greffe.</summary>
/// <param name="Numero">Change a chaque nouvelle saisie : la page y recale ses champs.</param>
public sealed record EcritureCourrierVue(int Numero, string Libelle, string Dossier, bool Libre, string Destinataire, string Adresse, string Texte,
                                         string Canal, string Courriel, string ModeleCourriel, ModeleCourrielEdition[] ModelesCourriel)
{
    /// <summary>Comme <see cref="EnvoiMailVue.Reprise"/>.</summary>
    public string? Reprise { get; init; }

    /// <summary>Le courrier vide : ses cases, et rien d'autre a saisir ; null pour un autre courrier.</summary>
    public ElementCourrierVue[]? Elements { get; init; }

    /// <summary>Les autres courriers du dossier, a editer avec lui sur la meme demande.</summary>
    public ElementCourrierVue[] Aussi { get; init; } = [];

    /// <summary>Le courrier vide seul : RIG calcule son destinataire, rien a saisir.</summary>
    public bool SansDestinataire { get; init; }

    /// <summary>Le greffe fait poster ses lettres recommandees par Amitel (CourriersProposes.EnvoiAmitel).</summary>
    public bool EnvoiAmitel { get; init; }
}
public sealed record ElementCourrierVue(string Code, string Libelle, bool Coche);
public sealed record NouveauVue(string Cible, NatureVue[] Natures);
public sealed record NatureVue(string Code, string Titre, string Extension);
/// <summary>Le menu du clic droit sur un noeud du classeur (SessionPlanTravail.VueMenuNoeud).</summary>
/// <param name="Pieces">Un dossier : les pieces qu'il range, sous-dossiers compris (« Imprimer », « Envoyer
/// par mail » les annoncent) ; 0 pour une piece ou une fiche.</param>
/// <param name="Copie">Ce que « Copier » met dans le presse-papiers, joue par la page : le numero d'un
/// dossier numerote (<paramref name="CopieNumero"/>), sinon le libelle.</param>
public sealed record MenuNoeudVue(string Titre, double X, double Y, bool EstPiece,
                                  int Pieces, string Copie, bool CopieNumero)
{
    /// <summary>Les gestes grises sur cet element d'un dossier du greffe, avec leur raison ; null sur la demonstration.</summary>
    public RefusGestesVue? Refus { get; init; }
}

public sealed partial class SessionPlanTravail
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    // ================= LA VUE =================

    /// <summary>
    /// La page entiere, calculee UNE fois par rendu de la coquille. Ce que le
    /// .razor faisait apres le rendu (amener la frise sur l'etape d'une piece
    /// ouverte) part avec la vue : la page le joue apres avoir rendu la zone.
    /// </summary>
    public VueApplication Vue()
    {
        var vueAccueil = ModeFenetreVue ? null : Accueil.Vue(ContexteDeLAccueil());

        // Ouvrir une piece amene la frise sur SON etape (OnAfterRenderAsync du .razor).
        if (EtapeADefiler && EtapesAffichees)
        {
            EtapeADefiler = false;
            Defiler(EtapeCourante, doux: false);
        }

        var proc = VueProc();
        // L'ecran des taches en lot et la fiche d'informations sont des ecrans a
        // SESSION ouverts ici, comme leur coquille le faisait : quand ils quittent
        // la page, leur session est fermee.
        if (proc is null || proc.Ecran.Lot is null) FermerSessionLot();
        var dossier = VueDossier();
        if (dossier?.Fiche is null) QuitterSessionFiche();

        return new VueApplication(
            Theme,
            Etat.FondUni,
            Etat.Panneaux,
            Etat.Icones,
            Etat.TailleTextes,
            DernierGeste,
            vueAccueil is not null,
            vueAccueil?.Accueil,
            !ModeFenetreVue && Onglets.Onglets.Count > 0
                ? Onglets.Onglets.Select(o => new OngletBarreVue(
                      o.Code, o.Libelle, ReferenceEquals(Onglets.Actuel, o), o.Detache,
                      GlisseEnCours && GlisseCode == o.Code,
                      VerbeDeLOnglet(o.Code) is { } v ? new VerbeOngletVue(v.Titre, v.Teinte) : null)).ToArray()
                : null,
            FinsDeGlisse,
            proc,
            dossier,
            // La piece ouverte, ou ce que la barre d'actions du dossier vise (l'arborescence, le dossier entier).
            ImpressionOuverte && (ImpressionDe ?? ApercuNoeud?.Libelle) is { } aImprimer
                // L'imprimante de l'agent peut venir d'un autre poste ou de la V2 (« Production ») : la liste la propose.
                ? new ImpressionVue(aImprimer,
                                    ArbreDemo.Imprimantes.Contains(ImprImprimante) ? ArbreDemo.Imprimantes : [ImprImprimante, .. ArbreDemo.Imprimantes],
                                    ArbreDemo.FilesDifferees,
                                    ArbreDemo.TypesPapier, ImprImprimante, ImprFileDifferee, ImprTypePapier,
                                    ImprExemplaires, ImprRectoVerso)
                : null,
            EnvoiMailOuvert && (EnvoiDe ?? ApercuNoeud?.Libelle) is { } aEnvoyer
                ? new EnvoiMailVue(aEnvoyer, MailDestinatairesDemo,
                                   MailMessagesDemo.Select(m => m.Titre).ToArray(), MailMessageIndex,
                                   MailMessagesDemo[MailMessageIndex].Corps, MailDestinataire,
                                   MailDestinataire.Trim().Length > 0) { Reprise = RepriseMail }
                : null,
            NouveauOuvert
                ? new NouveauVue(Libelle(DossierCible),
                                 AccesGed.Natures.Select(n => new NatureVue(n.Code, n.Titre, n.Extension)).ToArray())
                : null,
            MenuNoeud is not null ? VueMenuNoeud(MenuNoeud) : null,
            Pagination,
            Defilement,
            VuePalette(),
            EcranParametres.Code)
        {
            EcritureCourrier = VueEcritureCourrier(),
            SortiePieces = VueSortie(),
            AvisOnglets = AvisOnglets,
        };
    }

    private ProcVue? VueProc()
    {
        if (ProcOuverte is not { } p) return null;

        return new ProcVue(p.Code, p.Libelle,
            new EcranProcVue(
                JeuDemo.Demandes.Select(d => d.Dossier).Distinct().Where(EstValide).ToArray(),
                SirenAImmatriculer, CleOuverture.ToString() ?? "",
                p.Code == "PROC_TACHES_LOT" ? VueSessionLot() : null,
                MotifNonMaquette(p.Code),
                p.Code == CodePageRecherche ? VuePageRecherche() : null,
                ContexteDeLEcran(p.Code),
                CatalogueGenere.Descripteur(p.Code))
            {
                Ouverture = p.Code == ProcDemandes ? DemandeOuverte : OuverturesDesEcrans.GetValueOrDefault(p.Code),
                Groupe = GroupesDesEcrans.GetValueOrDefault(p.Code),
                HorsGreffe = p.Code == CodeHorsGreffe ? VueHorsGreffe() : null,
            });
    }

    // ---- Taches en lot : la session que Components/Ecrans/EcranTachesLot.razor ouvrait ----
    private string? SessionLot;
    private int VersionLot;

    private SessionEcranVue VueSessionLot()
    {
        if (SessionLot is null)
            SessionLot = EcranTachesLot.Ouvrir(Etat, Utilisateur, LotDemande);
        else if (EcranTachesLot.Parametrer(SessionLot, Etat, Utilisateur, LotDemande))
            VersionLot++;
        return new SessionEcranVue(SessionLot, VersionLot);
    }

    private void FermerSessionLot()
    {
        if (SessionLot is null) return;
        EcranTachesLot.Fermer(SessionLot);
        SessionLot = null;
        VersionLot = 0;
    }

    /// <summary>Les noeuds de l'arbre rendus au dernier calcul, par identifiant :
    /// un geste de la page les nomme ainsi (l'Index de ArbreGedNoeud.razor).</summary>
    private Dictionary<string, NoeudGed> IndexArbre = new(StringComparer.Ordinal);

    private DossierVue? VueDossier()
    {
        if (DossierOuvert is not { } d) { ToutesActionsDe = null; return null; }

        var reel = Reel(d.Numero);
        var fs = SommaireDu(d);
        // UN SEUL FLUX, pas de grille : chaque champ VIDE disparait --
        // libelle compris (demande du 17/09/2026). Les champs passent en puces
        // dans l'entete, SOUS le numero de gestion qui en est le titre : il n'y
        // figure donc plus une seconde fois (proposition 5 du /draft du 19/11/2026).
        var champs = reel is not null ? ChampsDuGreffe(reel, fs) : new (string Libelle, string Valeur, bool Mono)[]
        {
            ("SIREN", d.Siren, true),
            ("Type", d.Type, false),
            ("Type de dossier", d.TypeDossier, true),
            ("Forme juridique", fs.FormeJuridique, false),
            ("Sigle", fs.Sigle, false),
            ("Nom commercial", fs.NomCommercial, false),
            ("Civilité", fs.Civilite, false),
            ("Désignation", fs.Designation, false),
            ("Adresse", fs.Adresse.Replace("\n", " - "), false),
            ("Immat.", fs.Immatriculation, true),
            ("Cessation", fs.Cessation, true),
            ("Date MAJ", fs.DateMaj, true)
        };
        var sommaire = AvecSesLiens(reel, new SommaireVue(
            champs.Where(c => c.Valeur is { Length: > 0 })
                  .Select(c => new ChampSommaireVue(c.Libelle, c.Valeur, c.Mono)).ToArray(),
            fs.Mention));

        BandeauDefautsVue? bandeau = null;
        if (reel is null && !DossierValide && TousLesDefauts() is { Count: > 0 } defautsBandeau)
        {
            bandeau = new BandeauDefautsVue(defautsBandeau.Count, defautsBandeau.Any(x => !x.EstManquant),
                defautsBandeau.GroupBy(x => (x.IndexEtape, x.Etape, x.Fiche, x.Unite))
                              .OrderByDescending(x => x.Count(y => !y.EstManquant))
                              .ThenByDescending(x => x.Count())
                              .ThenBy(x => x.Key.IndexEtape)
                              .Select(g =>
                              {
                                  var refuses = g.Count(y => !y.EstManquant);
                                  var multi = Fiches(Etapes[g.Key.IndexEtape].Code).Count > 1;
                                  return new LienDefautVue(g.Key.IndexEtape, g.Key.Fiche, refuses > 0,
                                      string.Join(" · ", g.Select(y => $"{y.Champ} : {y.Motif}")),
                                      g.Key.Etape, multi ? $" ({g.Key.Unite} {g.Key.Fiche + 1})" : "", g.Count());
                              }).ToArray());
        }

        var index = new Dictionary<string, NoeudGed>(StringComparer.Ordinal);
        var groupes = GroupesArbre();
        var arbre = ArbreGedNoeud.Vue(Arbre, 0, OuvertsDuClasseur(), NoeudSelectionne, Domaines, AjoutsArbre,
                                      MasquesArbre, LibellesArbre, RecetteArbre, NoeudRenomme,
                                      FiltreDeLArbre, index, groupes: groupes, replies: SousDossiersReplies);
        var historique = VueHistorique(index, groupes);
        IndexArbre = index;

        FicheColonneVue? fiche = null;
        EtapesVue? etapes = null;
        // Un dossier du greffe n'a pas le formulaire de la demonstration : sa colonne montre sa fiche, remplie par la base
        // (DossierDuGreffeInformations.cs), ou dit ou en est la lecture (Avis).
        var donnees = DonneesVisible && reel is null;
        if (donnees && NoeudSelectionne is { EstFiche: true })
        {
            fiche = NoeudSelectionne.Libelle == InformationsFormalite.LibelleNoeud
                ? VueSessionFiche("formalites", new ParametresFiche(d.Numero, "Formalités",
                      InformationsFormalite.LibelleNoeud, InformationsFormalite.Sections,
                      InformationsFormalite.ProcessusSources, null, 1, Etat, false))
                : NoeudSelectionne.Libelle == InformationsDepots.LibelleNoeud
                ? VueSessionFiche("depots", new ParametresFiche(d.Numero, "Dépôts d'actes",
                      InformationsDepots.LibelleNoeud, InformationsDepots.Sections,
                      InformationsDepots.ProcessusSources, null, 1, Etat, false))
                : VueSessionFiche("dossier", new ParametresFiche(d.Numero, "Dossier RCS",
                      InformationsDossier.LibelleNoeud, InformationsDossier.Sections,
                      InformationsDossier.ProcessusSources, RecetteActive, LigneCourante, Etat,
                      RecetteActive is null));
        }
        else if (donnees)
        {
            etapes = VueEtapes(d);
        }
        else if (DonneesVisible && reel is not null) fiche = FicheDuGreffe(reel);

        return new DossierVue(d.Numero, d.Objet, d.Siren, d.Type, d.Statut,
            !GuideVisible && DocumentAReafficher is not null, sommaire, bandeau, StyleCorps, VueTache(),
            FiltreDeLArbre, arbre, !ArbreReplie && (ColonneDonnees || GuideVisible), fiche, etapes,
            ColonneDonnees && GuideVisible,
            GuideVisible ? new ApercuColonneVue(FenetresDetachees.Count, VueApercu(d)) : null,
            Redimensionne, historique,
            ArbreReplie, CheminSelection(d.Numero), NbPiecesVisibles(), VueFil(d.Numero, reel is not null),
            SuiviReplie, Etat.TriClasseur == AccueilEtat.TriClasseurParDossier
                ? AccueilEtat.TriClasseurParDossier : AccueilEtat.TriClasseurParDate,
            ModeFenetreVue,
            BarreMontree(reel) ? VueActions(d) : [], reel is null ? VueEnCours(d) : new EnCoursDossierVue([], 0, []), Editions, EditionsReplie, HauteurEditions,
            ErreursEditions(), FigeesEditions(), VideEditions, AvisEditions, SuggestionsDesEditions(d),
            DestinatairesProposables(d), DocumentsProposables(d))
        {
            Scellement = reel is null ? VueScellement(d) : null,
            Avis = DonneesVisible ? AvisDuGreffe(reel) : null,
            AvisPieces = AvisDesPieces(reel),
            EditionsEnvois = EnvoisReussis,
            EditionsReprise = RepriseEditions,
            Exemple = reel is null,
            ToutesActions = VueToutesActions(d),
            Ruban = VueRuban(etapes is not null),
        };
    }

    /// <summary>
    /// L'HISTORIQUE sous les donnees : chaque piece DATEE que l'arbre montre a ce
    /// login, la plus recente en tete (a date egale, l'ordre de l'arbre). Memes
    /// regles de visibilite que l'arbre (droits du domaine, ajouts, masques, repli
    /// du mode tache) : l'historique ne revele aucune piece que l'arbre cache. Le
    /// filtre texte de l'arbre ne s'y applique pas : l'historique reste entier.
    /// Chaque piece entre dans <paramref name="index"/> : son clic la retrouve meme
    /// quand sa branche est repliee dans l'arbre.
    /// </summary>
    private PieceHistoriqueVue[] VueHistorique(IDictionary<string, NoeudGed> index,
                                               IReadOnlyDictionary<NoeudGed, int> groupes)
    {
        var pieces = new List<(DateTime Quand, NoeudGed Piece, string Rubrique, bool Judiciaire, int Groupe)>();
        void Parcourir(NoeudGed dossier, bool judiciaire, int groupe)
        {
            foreach (var e in AccesGed.EnfantsVisibles(dossier, Domaines, AjoutsArbre, MasquesArbre, RecetteArbre))
            {
                var jud = judiciaire || e.DomaineRequis == ArbreDemo.DomaineJudiciaire;
                if (!e.EstPiece) { Parcourir(e, jud, groupes.TryGetValue(e, out var g) ? g : groupe); continue; }
                if (DateTime.TryParseExact(e.Date, "dd/MM/yyyy", CultureInfo.InvariantCulture,
                                           DateTimeStyles.None, out var quand))
                    pieces.Add((quand, e, LibelleAffiche(dossier), jud, groupe));
            }
        }
        Parcourir(Arbre, false, 0);

        return pieces
            // OrderByDescending est STABLE : a date egale, l'ordre de l'arbre reste.
            .OrderByDescending(p => p.Quand)
            .Select(p =>
            {
                var id = ArbreGedNoeud.Identifiant(p.Piece);
                index[id] = p.Piece;
                return new PieceHistoriqueVue(id, p.Piece.Date, LibelleAffiche(p.Piece), p.Rubrique,
                    p.Piece.Origine, p.Piece.Pages, p.Judiciaire,
                    ReferenceEquals(p.Piece, ApercuNoeud) || ReferenceEquals(p.Piece, NoeudSelectionne),
                    p.Groupe);
            })
            .ToArray();
    }

    /// <summary>Le libelle que l'arbre affiche : celui donne par un renommage, sinon l'original.</summary>
    private string LibelleAffiche(NoeudGed n) => LibellesArbre.TryGetValue(n, out var l) ? l : n.Libelle;

    /// <summary>
    /// Un clic dans l'historique : la piece s'ouvre comme depuis l'arbre, et les
    /// dossiers qui la contiennent se deplient pour qu'on l'y voie choisie.
    /// </summary>
    private void OuvrirDepuisHistorique(NoeudGed piece)
    {
        var chemin = new List<NoeudGed>();
        bool Chercher(NoeudGed n)
        {
            if (ReferenceEquals(n, piece)) return true;
            chemin.Add(n);
            foreach (var e in AccesGed.EnfantsVisibles(n, Domaines, AjoutsArbre, MasquesArbre, RecetteArbre))
                if (Chercher(e)) return true;
            chemin.RemoveAt(chemin.Count - 1);
            return false;
        }
        if (!Chercher(Arbre)) return;
        // Classeur : la rubrique de la piece s'ouvre (chemin = racine, domaine, rubrique,
        // sous-dossiers...), sans refermer les autres cartes ouvertes.
        foreach (var dossier in chemin) NoeudsOuverts.Add(dossier);
        OuvrirApercu(piece);
    }

    private TacheVue? VueTache()
    {
        if (RecetteActive is null) return null;
        var trous = TrousDeLaTache();
        var exiges = CasesExigees();
        var faits = exiges - trous.Length;
        var facultatifs = RecetteActive.Champs.Length - RecetteActive.ChampsObligatoires.Length;

        LignesTacheVue? lignes = null;
        if (RecetteActive.ARepetition)
        {
            var liste = new List<LigneTacheVue>();
            for (var i = 1; i <= NbLignesTache; i++)
                liste.Add(new LigneTacheVue(i, TrousDeLaLigne(i), i == LigneCourante));
            lignes = new LignesTacheVue(RecetteActive.LibelleLigne, liste.ToArray(),
                $"Ajouter un {RecetteActive.LibelleLigne.ToLowerInvariant()} a cette tache", NbLignesTache > 1);
        }

        var cases = CasesDeSaisie().Select(c => new CaseTacheVue(c.Libelle, c.Exige, c.Rempli, c.Valeur,
            $"{c.Champ.Table}.{c.Champ.Colonne}"
            + (c.Rempli
               ? $" -- coche par la valeur écrite : {c.Valeur}"
               : " -- se cochera dès que la valeur sera saisie dans la fiche"))).ToArray();

        var effets = RecetteActive.Effets.Select(e =>
        {
            var atteste = EffetAtteste(e);
            var coche = EffetCoche(e.Canal);
            var cible = EffetCible == e.Canal;
            return new EffetTacheVue(e.Code, e.Libelle, e.Obligatoire, atteste, coche, cible,
                $"Déclare en base : {e.Source}"
                + (e.Piece.Length > 0
                   ? atteste
                       ? $" -- coche par la pièce déposée : {e.Piece}"
                       : $" -- se cochera dès que la pièce « {e.Piece} » sera déposée"
                   : " -- aucun document ne l'atteste : à cocher à la main"),
                e.Piece.Length == 0,
                e.Piece.Length == 0
                    ? "Aucune pièce à montrer pour cet effet"
                    : cible ? "Revenir à la tache entière"
                            : $"Montrer dans l'arbre : {e.Piece}",
                e.Piece);
        }).ToArray();

        return new TacheVue(RecetteActive.Code, RecetteActive.Titre, ToutLeDossier,
            ToutLeDossier
                ? "Revenir à la tache"
                : $"Afficher tout le dossier ({BranchesMasquees} branches, {PiecesMasquees} pièces masquées)",
            faits, exiges, facultatifs, trous.Length > 0 ? NommerTrous(trous) : null, trous.Length == 0,
            TachePeutSeClore(), RaisonBlocage(), lignes,
            cases, CasesExigees() - TrousDeLaTache().Length, CasesExigees(),
            effets, RecetteActive.EffetsObligatoires.Length - EffetsRestants().Length,
            RecetteActive.EffetsObligatoires.Length) { Reprise = RepriseTache };
    }

    private EtapesVue VueEtapes(Dossier d)
    {
        // La LISTE : les etapes avant le controle, sous leurs index du modele ;
        // le controle part dans le pied (voir IndexControle).
        var nombre = IndexControle;
        var pas = new PasEtapeVue[nombre];
        for (var i = 0; i < nombre; i++)
        {
            var etape = Etapes[i];
            var (remplis, total) = Avancement(etape);
            var nbFiches = Fiches(etape.Code).Count;
            var (manquants, refuses) = Defauts(etape);
            var etat = refuses > 0 ? "refuse"
                     : total > 0 && remplis == total ? "complet"
                     : i == EtapeCourante ? "encours"
                     : remplis > 0 ? "partiel" : "vide";
            pas[i] = new PasEtapeVue(etat, i == EtapeCourante,
                refuses > 0 ? "!" : total > 0 && remplis == total ? "OK" : (i + 1).ToString(),
                etape.Titre, etape.Multiple && nbFiches > 1 ? nbFiches : 0, etape.Unite.ToLower(),
                refuses, manquants, remplis, total);
        }

        var pages = new PageEtapeVue[nombre];
        for (var i = 0; i < nombre; i++)
        {
            var courante = Etapes[i];
            var ouverte = EtapesOuvertes.Contains(i);
            if (!ouverte)
            {
                pages[i] = new PageEtapeVue(courante.Code, i == EtapeCourante, false, courante.Titre,
                                            courante.Source, null, []);
                continue;
            }
            var fiches = Fiches(courante.Code);
            pages[i] = new PageEtapeVue(courante.Code, i == EtapeCourante, true, courante.Titre, courante.Source,
                courante.Multiple ? new OngletsFichesVue(courante.Unite, fiches.Count, IndexFiche(courante)) : null,
                ChampsVue(courante));
        }

        return new EtapesVue(EtapeCourante, nombre, !GuideVisible && DocumentAReafficher is not null,
                             pas, pages, VueRecap(), ChampsVue(Etapes[IndexControle]));
    }

    /// <summary>Les champs visibles d'une etape, sur sa fiche affichee
    /// (ChampsSaisie du .razor : memes regles, meme ordre).</summary>
    private ChampSaisieVue[] ChampsVue(Etape courante)
    {
        var liste = new List<ChampSaisieVue>();
        foreach (var c in courante.Champs)
        {
            if (!Visible(courante, c)) continue;
            liste.Add(new ChampSaisieVue(c.Libelle, c.Colonne, c.Type, c.Exemple, c.Obligatoire, c.Largeur,
                c.Choix, Valeur(courante, c), RefusDe(courante, c), RequisManquant(courante, c)));
        }
        return liste.ToArray();
    }

    private RecapVue VueRecap()
    {
        if (DossierValide) return new RecapVue(true, 0, "", 0, 0, []);
        var defauts = TousLesDefauts();
        return new RecapVue(false, defauts.Count,
            defauts.Count == 0
                ? "Rien ne bloque la validation"
                : defauts.Count == 1
                    ? "1 point bloque la validation"
                    : $"{defauts.Count} points bloquent la validation",
            defauts.Count(x => x.EstManquant), defauts.Count(x => !x.EstManquant),
            defauts.GroupBy(x => (x.IndexEtape, x.Etape, x.Fiche, x.Unite))
                   .Select(g => new GroupeRecapVue(g.Key.IndexEtape, g.Key.Fiche, g.Key.Etape,
                       Fiches(Etapes[g.Key.IndexEtape].Code).Count > 1, g.Key.Unite, g.Count(),
                       g.Select(x => new PointRecapVue(x.Champ, x.Motif, x.Colonne, x.EstManquant)).ToArray()))
                   .ToArray());
    }

    private ApercuVue? VueApercu(Dossier d)
    {
        if (ApercuNoeud is not { } n) return null;
        if (Reel(d.Numero) is { } reel) return ApercuDuGreffe(reel, n);
        VueKbis? kbis = null;
        var feuilles = new List<FeuilleApercuVue>();
        if (!n.APdf && EstKbis(n))
        {
            kbis = ApercuKbis.Vue(d.Numero, d.Siren, DenominationAffaire(), SommaireDu(d).FormeJuridique, LireSaisie);
        }
        else if (!n.APdf)
        {
            var total = Math.Max(1, n.Pages);
            for (var feuille = 1; feuille <= total; feuille++)
            {
                feuilles.Add(new FeuilleApercuVue(feuille, total, TextePage(n, feuille),
                    // Un courrier produit (PlanTravailActions.cs) n'est la piece d'aucune etape de saisie.
                    feuille == 1 && !HorsSaisie(n)
                        ? ValeursDocument(n).Select(v => new ValeurApercuVue(v.Libelle, v.Valeur)).ToArray()
                        : null));
            }
        }
        return new ApercuVue(n.Extension, n.Pages, n.Date, n.Libelle, ApercuMessage, n.APdf, n.Fichier, ApercuPage,
                             kbis, feuilles.ToArray(), !HorsSaisie(n));
    }

    // ================= LES GESTES =================

    private sealed record GestePoint(double X, double Y);
    private sealed record GesteDebutGlisse(string Code, double X, double Y, MesureBarre? Mesure);
    private sealed record GesteNoeud(string Id, string? Texte, double ClientX, double ClientY);
    /// <summary>« Tout ouvrir » / « Tout fermer » du classeur : le domaine montre, et le sens.</summary>
    private sealed record GesteRubriques(string Domaine, bool Ouvrir);
    /// <param name="Largeur">La largeur rendue de la colonne saisie, mesuree par l'ecran (poignee 3).</param>
    private sealed record GesteRedim(int Colonne, double X, double Largeur = 0);
    private sealed record GesteFiche(string Etape, int Index);
    private sealed record GesteOuvrirEcran(string Code, string Groupe, string Id, string Nom);

    /// <summary>Les ecrans generes ouverts par un geste (ResultatGeste.Ouvrir), avec la fiche a ouvrir, par code (lot 19 du plan-0b5d53ce).</summary>
    private readonly Dictionary<string, OuvertureEcranVue> OuverturesDesEcrans = new(StringComparer.Ordinal);
    private int NumeroOuverture;

    /// <summary>Un geste d'un ecran genere ouvre l'ecran <paramref name="g"/> dans SON onglet, sur la fiche qu'il nomme, comme RIG v2 ouvre un
    /// autre processus sur l'objet de la ligne (Processus.Executer(eCodeProcessus.VGED, depot), OPE_RESULTATS.cs:62-80). Un code sans
    /// descripteur, ou une fiche sans identifiant, n'ouvre rien.</summary>
    // fix-ok: lot 19 (plan-0b5d53ce), cause mesuree le 04/12/2026 par mon serveur sur la copie de dev : l'ouverture par RECHERCHE du depot dans
    // « Dossier RCS » rendait 500 apres 120 s (delai SQL, erreur -2) quand la fiche « D-100 » se lit en 0,09 s -- l'onglet montrait les exemples ;
    // l'ouverture porte donc la fiche (groupe, id, nom), plus une recherche.
    private void OuvrirEcranSurFiche(GesteOuvrirEcran g)
    {
        if (CatalogueGenere.Descripteur(g.Code) is null || string.IsNullOrWhiteSpace(g.Id)) return;
        OuverturesDesEcrans[g.Code] = new OuvertureEcranVue(g.Groupe, g.Id, g.Nom, ++NumeroOuverture);
        OuvrirCode(g.Code);
    }

    /// <summary>L'ecran « Demandes » (web/src/ecrans/EcranDemandes.tsx) et le groupe de la fiche qu'il ouvre pour une demande.</summary>
    private const string ProcDemandes = "PROC_DEMANDE", GroupeDemande = "Demande";

    /// <summary>La demande sur laquelle l'ecran « Demandes » a ete ouvert (OuvrirDemande) ; null s'il a ete ouvert d'ailleurs. OuvrirProc l'oublie :
    /// rouvert par le menu, la palette ou depuis une affaire, l'ecran est celui d'avant.</summary>
    private OuvertureEcranVue? DemandeOuverte;

    /// <summary>
    /// OUVRIR UNE DEMANDE (lot 48 du plan-78e3a1ea, TRA-005 CA06, 22/12/2026) : le clic sur une arrivee, son action « Ouvrir la demande », et
    /// Entree sur une demande de la palette. Avec le serveur, l'ecran « Demandes » s'ouvre sur ELLE : son critere « Demande » la cherche et sa
    /// ligne se deplie sur sa fiche (TRA-001 : panneau « Modifier la demande », web/src/ecrans/demandes/TraitementDemande.tsx, lu par la route
    /// RoutesSocleDemandes.Fiche). Un numero de demande n'est pas un dossier : passe a OuvrirParNumero, il etait cherche parmi les dossiers de
    /// la base (VientDuGreffe) et la page disait « Dossier introuvable » (vu par le lot 47). Sans serveur, la demonstration d'avant : une
    /// demande du jeu porte le numero de son dossier (JeuDemo.Demandes), que OuvrirParNumero ouvre. Un numero vide n'ouvre rien.
    /// </summary>
    private void OuvrirDemande(string numero)
    {
        if (string.IsNullOrWhiteSpace(numero)) return;
        if (Base() is null) { OuvrirParNumero(numero); return; }
        OuvrirCode(ProcDemandes);
        if (ProcOuverte?.Code == ProcDemandes)
            DemandeOuverte = new OuvertureEcranVue(GroupeDemande, numero.Trim(), numero.Trim(), ++NumeroOuverture);
    }

    /// <summary>Les ecrans generes ouverts par une entree du menu a groupe (EntreeMenu.Groupe), avec ce groupe, par code ; et l'operation de
    /// cette entree, dont l'onglet porte la pastille (plan-2e5c5f29, lot 1). Vides pour un ecran ouvert d'ailleurs (OuvrirCode).</summary>
    private readonly Dictionary<string, GroupeEcranVue> GroupesDesEcrans = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> OperationsDesOnglets = new(StringComparer.Ordinal);

    /// <summary>Le clic sur une entree de l'operation <paramref name="operation"/> : une entree qui porte un groupe (« Ordonnances du
    /// juge-commissaire ») ouvre l'onglet de son ecran DEJA FILTRE sur ce groupe, sous son libelle, avec la pastille de son operation ;
    /// l'ecran se remonte quand le groupe change. Toute autre entree ouvre l'ecran comme d'ailleurs (OuvrirCode).</summary>
    private void OuvrirEntree(string operation, string code)
    {
        if (MenuAccueil.EntreeDe(operation, code) is not { Groupe: { } groupe } entree || CatalogueGenere.Descripteur(code) is null)
        {
            OuvrirCode(code);
            return;
        }
        if (GroupesDesEcrans.GetValueOrDefault(code)?.Groupe != groupe)
            GroupesDesEcrans[code] = new GroupeEcranVue(groupe, ++NumeroOuverture);
        OperationsDesOnglets[code] = operation;
        OuvrirProc(new Proc(code, entree.Libelle));
    }

    /// <summary>L'operation dont l'onglet de <paramref name="code"/> porte la pastille : celle de l'entree a groupe qui l'a ouvert, sinon celle
    /// qui range l'ecran (MenuAccueil.VerbeDe : son entree sans groupe) ; null pour un ecran hors operation.</summary>
    private MomentMenu? VerbeDeLOnglet(string code)
        => OperationsDesOnglets.TryGetValue(code, out var operation) && MenuAccueil.Moments.FirstOrDefault(m => m.Titre == operation) is { } m
            ? m : MenuAccueil.VerbeDe(code);

    private sealed record GesteDefaut(int Etape, int Fiche);
    private sealed record GesteSaisie(string Etape, string Colonne, string? Valeur);

    private static T Lire<T>(JsonElement valeur)
        => valeur.Deserialize<T>(Json) ?? throw new InvalidOperationException($"Geste sans valeur ({typeof(T).Name}).");

    private static string Texte(JsonElement valeur)
        => valeur.ValueKind == JsonValueKind.String ? valeur.GetString() ?? "" : valeur.ToString();

    private static int Entier(JsonElement valeur)
        => valeur.ValueKind == JsonValueKind.Number ? valeur.GetInt32() : int.Parse(Texte(valeur));

    private Etape EtapeDe(string code)
        => Etapes.FirstOrDefault(x => x.Code == code)
           ?? throw new InvalidOperationException($"Étape inconnue : {code}.");

    private Champ ChampDe(Etape e, string colonne)
        => e.Champs.FirstOrDefault(x => x.Colonne == colonne)
           ?? throw new InvalidOperationException($"Champ inconnu : {e.Code}.{colonne}.");

    private NoeudGed? NoeudDe(string? id) => id is not null && IndexArbre.TryGetValue(id, out var n) ? n : null;

    private EffetRecette? EffetDe(JsonElement valeur)
    {
        var i = Entier(valeur);
        return RecetteActive is not null && i >= 0 && i < RecetteActive.Effets.Length ? RecetteActive.Effets[i] : null;
    }

    /// <summary>Le numero du dernier geste recu de la page (voir VueApplication.Geste).</summary>
    private int DernierGeste;

    /// <summary>Un geste numerote par la page. Le numero est retenu AVANT le geste :
    /// un geste en echec ne laisse pas la page attendre une vue qui ne viendrait pas.</summary>
    public void Jouer(GestePlan g)
    {
        DernierGeste = Math.Max(DernierGeste, g.Numero);
        Agir(g.Nom, g.Valeur);
    }

    /// <summary>
    /// Un geste du plan de travail : chaque @onclick / @oninput / @onpointer...
    /// du .razor, nomme, appelle la MEME methode. La page redessine ensuite (la
    /// coquille relit la vue). Un geste inconnu est une erreur franche.
    /// </summary>
    public void Agir(string geste, JsonElement valeur)
    {
        OublierAvisOnglets(geste, valeur);
        switch (geste)
        {
            // La page dit quels onglets portent une saisie qui n'est pas finie (Pont/PlanTravailSaisies.cs).
            case "saisiesEnCours": SaisiesEnCours = new(Lire<string[]>(valeur), StringComparer.Ordinal); break;

            // ---- Clavier et barre d'onglets ----
            case "echap": ToucheEchap(); break;
            case "ongletDebut":
            {
                var g = Lire<GesteDebutGlisse>(valeur);
                if (Onglets.Onglets.FirstOrDefault(o => o.Code == g.Code) is { } onglet)
                    DebutGlisse(onglet, g.X, g.Y, g.Mesure);
                break;
            }
            case "ongletGlisse": { var p = Lire<GestePoint>(valeur); GlisseOnglet(p.X, p.Y); break; }
            case "ongletFin": { var p = Lire<GestePoint>(valeur); FinGlisse(p.X, p.Y); break; }
            case "ongletActiver":
            {
                var code = Texte(valeur);
                if (Onglets.Onglets.FirstOrDefault(o => o.Code == code) is { } onglet) ActiverOnglet(onglet);
                break;
            }
            case "ongletFermer": FermerOnglet(Texte(valeur)); break;
            case "accueil": AllerALAccueil(); break;

            // ---- Ecran de procedure et ouvertures demandees par les ecrans ----
            case "ouvrirCode": OuvrirCode(Texte(valeur)); break;
            case "ouvrirNumero": OuvrirParNumero(Texte(valeur)); break;
            case "ouvrirDemande": OuvrirDemande(Texte(valeur)); break;
            case "ouvrirEcran": OuvrirEcranSurFiche(Lire<GesteOuvrirEcran>(valeur)); break;

            // ---- La palette Ctrl K (PlanTravailPalette.cs) ----
            case "paletteOuvrir":
            case "paletteFermer":
            case "paletteTexte":
            case "paletteFiltre":
            case "paletteAller":
            case "palettePiece":
            case "paletteAttribuer":
            case "paletteEnPage":
            case "paletteNationale":
            case "paletteGreffes":
            case "paletteNationaleSuite":
            case "rechercheTexte":
            case "paletteFiche":
            case "paletteHorsGreffe":
            case "rechercheJoindre":
            case "rechercheOuvrir": AgirPalette(geste, valeur); break;

            // ---- Visionneuse : entete, bandeau des defauts, colonnes ----
            case "fermerDossier": FermerAffaire(); break;
            // La barre d'actions du dossier et la puce « ← Dossier » d'un ecran (PlanTravailActions.cs).
            case "actionDossier": AgirSurDossier(Texte(valeur)); break;
            case "retourDossier": RetournerAuDossierDeLEcran(); break;
            // Le ruban : l'onglet montre, l'element choisi et ses boutons (PlanTravailRuban.cs).
            case "rubanOnglet":
            case "etapeChoisir":
            case "editionChoisir":
            case "elementAgir": AgirRuban(geste, valeur); break;
            // « Toutes les actions » (PlanTravailToutesActions.cs).
            case "toutesActionsOuvrir": OuvrirToutesActions(); break;
            case "toutesActionsFermer": ToutesActionsDe = null; break;
            case "ecranDuDossier": OuvrirEcranDuDossier(Lire<GesteEcranDuDossier>(valeur)); break;
            case "afficherDocument": ReafficherDocument(); break;
            case "allerAuDefautBandeau":
            {
                var g = Lire<GesteDefaut>(valeur);
                AllerAuDefautDepuisBandeau(new Defaut(g.Etape, "", g.Fiche, "", "", "", "", true));
                RetenirEtape(g.Etape);
                break;
            }
            case "redimDebut":
            {
                var g = Lire<GesteRedim>(valeur);
                if (g.Colonne == 3) DebutRedimSuivi(g.X, g.Largeur);
                else if (g.Colonne == 2) DebutRedim2(g.X);
                else DebutRedim(g.X);
                break;
            }
            case "redim": PendantRedim(Lire<GestePoint>(valeur).X); break;
            case "redimFin": Redimensionne = false; break;

            // ---- Arbre ----
            case "arbreReplier": ArbreReplie = true; break;
            case "arbreDeplier": ArbreReplie = false; break;
            case "suiviReplier": SuiviReplie = true; break;
            case "suiviDeplier": SuiviReplie = false; break;
            // Le panneau des editions (PlanTravailEditions.cs), en bas de la vue.
            case "editionsReplier": EditionsReplie = true; break;
            case "editionsDeplier": EditionsReplie = false; break;
            case "editionsHauteur": RegleHauteurEditions(valeur.GetDouble()); break;
            case "editionModifier": ModifierEdition(Lire<GesteEdition>(valeur)); break;
            case "editionAjouterValeur": AjouterValeurEdition(Lire<GesteValeurEdition>(valeur)); break;
            // fix-ok: pas un correctif -- trois gestes neufs (plan-b3b4f134 lot 1), branches avec le champ EditionsDestinataires de la vue.
            case "editionAjouterDestinataire": AjouterDestinataireEdition(Lire<GesteAjoutDestinataire>(valeur)); break;
            case "editionSupprimer": RetirerEdition(Lire<GesteLigneEdition>(valeur), retiree: true); break;
            case "editionRetablir": RetirerEdition(Lire<GesteLigneEdition>(valeur), retiree: false); break;
            case "editionsValider": ValiderEditions(); break;
            case "editionsRepartir": RepartirEditions(); break;
            // « En cours » de la colonne de suivi (PlanTravailSuivi.cs) ; « M'attribuer » y est « paletteAttribuer ».
            case "enCoursOuvrir": OuvrirTravailDuDossier(Lire<GesteTravailDossier>(valeur)); break;
            case "ouvrirNouveau": OuvrirNouveau(); break;
            case "filtre": FiltreDeLArbre = Texte(valeur); break;
            case "effacerFiltre": FiltreDeLArbre = string.Empty; break;
            case "arbreActiver":
                // Un dossier se replie/se deplie ; une piece se selectionne
                // (ArbreGedNoeud.razor), puis Selectionner = OuvrirApercu.
                if (NoeudDe(Texte(valeur)) is { } active)
                {
                    ArbreGedNoeud.Activer(active, NoeudsOuverts, Domaines, AjoutsArbre, MasquesArbre, RecetteArbre);
                    OuvrirApercu(active);
                    RetenirNoeud(active);
                }
                break;
            case "arbreRubrique":
                if (NoeudDe(Texte(valeur)) is { EstPiece: false, EstFiche: false } rubrique) { BasculerRubrique(rubrique); RetenirNoeud(rubrique); }
                break;
            case "arbreRubriques":
            {
                var g = Lire<GesteRubriques>(valeur);
                if (NoeudDe(g.Domaine) is { } domaine) BasculerLesRubriques(domaine, g.Ouvrir);
                break;
            }
            case "arbreTri": ClasserLeClasseur(Texte(valeur)); break;
            case "arbreReplierDossier":
                if (NoeudDe(Texte(valeur)) is { } sousDossier) { BasculerSousDossier(sousDossier); RetenirNoeud(sousDossier); }
                break;
            case "historiqueOuvrir":
                if (NoeudDe(Texte(valeur)) is { EstPiece: true } piece) { OuvrirDepuisHistorique(piece); RetenirNoeud(piece); }
                break;
            case "filEcrire": EcrireAuFil(Texte(valeur)); break;
            case "arbreRenommer":
            {
                var g = Lire<GesteNoeud>(valeur);
                if (NoeudDe(g.Id) is { } n) ValiderRenommage((n, g.Texte ?? ""));
                break;
            }
            case "arbreMenu":
            {
                var g = Lire<GesteNoeud>(valeur);
                if (NoeudDe(g.Id) is { } n) OuvrirMenuNoeud((n, g.ClientX, g.ClientY));
                break;
            }

            // ---- Mode tache ----
            case "basculerTout": BasculerToutLeDossier(); break;
            case "terminerTache": TerminerTache(); break;
            case "fermerTache": FermerTache(); break;
            case "ligneTache": LigneCourante = Entier(valeur); GarderTache(); break;
            case "ajouterLigne": AjouterLigneTache(); GarderTache(); break;
            case "retirerLigne": RetirerLigneTache(); GarderTache(); break;
            case "basculerEffet": if (EffetDe(valeur) is { } eb) { BasculerEffet(eb); GarderTache(); } break;
            case "tacheRepartir": OublierTache(); break;
            case "viserEffet": if (EffetDe(valeur) is { } ev) ViserEffet(ev); break;

            // ---- Fiche d'informations (rappels du composant) ----
            case "ficheFermer": DonneesVisible = false; break;
            case "toutAffiche": CompterToutAffiche(); break;
            case "champModifie": GarderTache(); break; // la vue qui porte la tache recompte au rendu qui suit

            // ---- Saisie guidee ----
            case "fermerEtapes": DonneesVisible = false; break;
            case "allerEtape": AllerEtape(Entier(valeur)); RetenirEtape(Entier(valeur)); break;
            case "basculerEtape": BasculerEtape(Entier(valeur)); RetenirEtape(Entier(valeur)); break;
            case "etapeVisible": EtapeVisible(Entier(valeur)); break;
            case "choisirFiche": { var g = Lire<GesteFiche>(valeur); ChoisirFiche(EtapeDe(g.Etape), g.Index); break; }
            case "ajouterFiche": AjouterFiche(EtapeDe(Texte(valeur))); break;
            case "supprimerFiche": SupprimerFiche(EtapeDe(Texte(valeur))); break;
            case "valider": ValiderDossier(); break;
            case "rouvrir": RouvrirDossier(); break;
            case "dossierSuivant": OuvrirDossierSuivant(Texte(valeur)); break;
            case "allerAuDefaut":
            {
                var g = Lire<GesteDefaut>(valeur);
                AllerAuDefaut(new Defaut(g.Etape, "", g.Fiche, "", "", "", "", true));
                RetenirEtape(g.Etape);
                break;
            }
            case "saisie":
            {
                var g = Lire<GesteSaisie>(valeur);
                var e = EtapeDe(g.Etape);
                EcrireEnDirect(e, ChampDe(e, g.Colonne), g.Valeur);
                break;
            }
            case "ecrire":
            {
                var g = Lire<GesteSaisie>(valeur);
                var e = EtapeDe(g.Etape);
                Ecrire(e, ChampDe(e, g.Colonne), g.Valeur);
                break;
            }

            // ---- Apercu de la piece ----
            case "rattacher": RattacherDocument(); break;
            case "imprimer": if (!SortirLesPieces(ApercuNoeud, mail: false)) OuvrirImpression(); break;
            case "editer": EditerPiece(); break;
            case "detacher": DetacherDocument(); break;
            case "documentOuvrir": OuvrirLeDocumentAilleurs(); break;
            case "sauvegarder": Sauvegarder(); break;
            case "envoiMail": if (!SortirLesPieces(ApercuNoeud, mail: true)) OuvrirEnvoiMail(); break;
            case "fermerApercu": FermerApercu(); break;

            // ---- Impression ----
            case "fermerImpression": ImpressionOuverte = false; break;
            case "imprimante":
                // SOC-013 CA05 : la derniere imprimante choisie devient celle de l'agent (V2 : UTLST_IMPRIMANTE_DEFAUT).
                ImprImprimante = Texte(valeur);
                AccueilEtat.MemoriserImprimante(ImprImprimante);
                break;
            case "fileDifferee": ImprFileDifferee = Texte(valeur); break;
            case "papier": ImprTypePapier = Texte(valeur); break;
            case "exemplaires":
                // @bind d'un int : une saisie illisible ne change pas la valeur.
                if (int.TryParse(Texte(valeur), out var exemplaires)) ImprExemplaires = exemplaires;
                break;
            case "rectoVerso": ImprRectoVerso = !ImprRectoVerso; break;
            case "lancerImpression": LancerImpression(); break;

            // ---- Envoi par mail ----
            case "fermerMail": EnvoiMailOuvert = false; break;
            case "destinataire": MailDestinataire = Texte(valeur); GarderMail(); break;
            case "message":
                if (int.TryParse(Texte(valeur), out var message)) { MailMessageIndex = message; GarderMail(); }
                break;
            case "envoyerMail": EnvoyerMail(); break;
            case "mailRepartir": OublierMail(); break;

            // ---- La fenetre « Écrire » d'un courrier de la barre (lot 24) ----
            case "courrierDestinataire": ChangerSaisieCourrier("destinataire", Texte(valeur)); break;
            case "courrierAdresse": ChangerSaisieCourrier("adresse", Texte(valeur)); break;
            case "courrierTexte": ChangerSaisieCourrier("texte", Texte(valeur)); break;
            case "courrierCanal": ChangerSaisieCourrier("canal", Texte(valeur)); break;
            case "courrierCourriel": ChangerSaisieCourrier("courriel", Texte(valeur)); break;
            case "courrierModeleCourriel": ChangerSaisieCourrier("modeleCourriel", Texte(valeur)); break;
            case "courrierElement": CocherElementCourrier(Texte(valeur)); break;
            case "courrierAussi": CocherCourrierAussi(Texte(valeur)); break;
            case "courrierEcrire": ValiderSaisieCourrier(); break;
            case "fermerCourrier": CourrierEnSaisie = null; break;
            case "courrierRepartir": RepartirCourrier(); break;

            // ---- Imprimer ou envoyer les pieces d'un dossier du greffe (DossierDuGreffeSortie.cs) ----
            case "sortieImprimante" or "sortieExemplaires" or "sortieDestinataires" or "sortieModele" or "sortieSujet" or "sortieCorps" or "sortieConfidentiel"
                or "sortieLancer" or "sortieRepartir" or "sortieFermer": AgirSortie(geste, valeur); break;

            // ---- Nouvel element ----
            case "fermerNouveau": NouveauOuvert = false; break;
            case "ajouterElement": AjouterElement(Texte(valeur)); break;

            // ---- Clic droit dans l'arbre ----
            case "fermerMenu": FermerMenu(); break;
            case "menuRenommer": if (MenuNoeud is { } mr) DemarrerRenommage(mr); break;
            case "menuNouveauSous": if (MenuNoeud is { } mn) NouveauSous(mn); break;
            case "menuDeplier": if (MenuNoeud is { } md) ToutDeplier(md); break;
            case "menuReplier": if (MenuNoeud is { } mp) ToutReplier(mp); break;
            case "menuDupliquer": if (MenuNoeud is { } mu) Dupliquer(mu); break;
            case "menuSupprimer": if (MenuNoeud is { } ms) SupprimerNoeud(ms); break;
            // Les pieces du classeur (lot 4) : imprimer ou envoyer une piece ou un dossier entier,
            // l'ouvrir dans une fenetre ; « Copier » se joue dans la page (MenuNoeudVue.Copie).
            case "menuImprimer": if (MenuNoeud is { } mi) ImprimerNoeud(mi); break;
            case "menuEnvoyer": if (MenuNoeud is { } me) EnvoyerNoeud(me); break;
            case "menuFenetre": if (MenuNoeud is { } mf) OuvrirNoeudDansUneFenetre(mf); break;
            case "arbreJoindre":
            {
                var g = Lire<GesteJoindreFichier>(valeur);
                if (NoeudDe(g.Id) is { } cible) JoindreFichier(cible, g.Nom, Convert.FromBase64String(g.Contenu));
                break;
            }

            default: throw new InvalidOperationException($"Geste inconnu du plan de travail : {geste}.");
        }
        // Les cartes ouvertes du classeur, retenues avec l'affaire si le geste les a changees.
        RetenirLesCartes();
    }
}
