using System.Globalization;
using System.Text.Json;
using RigV3.Contrats.EcransMain;

namespace RigV3Desktop.Pont;

// ---------------------------------------------------------------- la vue rendue a React
// Les enums partent sous leur NOM (« ATraiter », « Rejeter ») : c'est aussi ce que
// le .tsx renvoie avec un geste. Les textes « — » des valeurs vides sont poses ici,
// avec le string.IsNullOrWhiteSpace du .razor.

/// <summary>
/// Une tuile chiffree de l'accueil (direction « Proue », /draft du 19/11/2026), qui CHOISIT le tableau montre (maquette validee le
/// 03/12/2026, plan « Commandes web : automate de traitement + écrans réussies / ratées / manuelles », lot 2) : <c>Etat</c> est le nom
/// du tableau (TableauCommandes : ATraiter, EnAttente, Validee, Manuelles). <c>Part</c> (0-100) remplit l'anneau de la tuile : sa part
/// des commandes de toutes les tuiles. <c>Actif</c> : le tableau montre.
/// </summary>
public sealed record TuileCw(string Etat, string Libelle, int Nombre, bool Actif, int Part, string Detail);

/// <summary>Une etiquette de famille sous les tuiles : elle FILTRE le tableau montre (<c>Famille</c> : le nom de FamilleCommande, vide
/// pour « Toutes ») ; <c>Nombre</c> : ses commandes dans ce tableau.</summary>
public sealed record EtiquetteCw(string Famille, string Libelle, int Nombre, bool Active);

/// <summary>Une raison des ratees de l'automate, combien de commandes elle a laissees, et sa barre (0-100, la plus frequente a 100).</summary>
public sealed record RaisonCw(string Texte, int Nombre, int Part);

/// <summary>
/// Les statistiques de l'automate, au-dessus du tableau « À traiter » : son dernier passage sur chaque commande des criteres (famille,
/// recherche) -- reussies (validees par lui), ratees (laissees, avec leur raison), le taux de reussite (0-100) ; les raisons classees
/// par nombre ; <c>NonPassees</c> : les commandes a traiter qu'il n'a pas encore examinees.
/// </summary>
public sealed record StatistiquesCw(int Reussies, int Ratees, int Taux, RaisonCw[] Raisons, int NonPassees);
public sealed record OptionCw(string Valeur, string Libelle);
public sealed record MessageCw(string Texte, string Severite);

/// <summary>Les criteres tels que saisis dans la carte de recherche (dates : aaaa-mm-jj ou vide).</summary>
public sealed record RechercheCw(string Famille, OptionCw[] Familles, string Du, string Au, string Siren,
                                 string Reference, bool EnAttenteEnvoi, string DateTravail);

/// <summary>
/// Une ligne du tableau ; <c>Id</c> revient avec le clic. <c>Rang</c> porte la couleur de sa famille (<c>Type</c>). <c>Avancement</c> :
/// les marches faites de son escalier (« 2/3 »), nul pour une commande traitee ou en saisie ; <c>Prete</c> quand les trois le sont.
/// Les colonnes : <c>Date</c> (reçue, saisie, ou traitee pour une validee), <c>Reference</c>, <c>Nom</c> (le debiteur, le client d'une
/// saisie au guichet), <c>Raison</c> dans « À traiter » -- celle de l'automate, « pas encore passée », ou le motif d'un rejet
/// (<c>SorteRaison</c> : « automate », « attente », « rejet ») -- et le motif dans « Mise en attente » (« motif »), <c>ValideePar</c>
/// dans « Validée », <c>Etat</c> son libelle.
/// </summary>
public sealed record LigneCw(int Id, int Rang, bool Active, string Nom, string Precisions, string Type, bool Direct,
                             string? Avancement, bool Prete, string Date = "", string Reference = "", string? Raison = null,
                             string? SorteRaison = null, string? ValideePar = null, string Etat = "");

public sealed record EtatCw(string Icone, string Libelle);
public sealed record MembreCw(int Id, string Titre, string Icone, string Libelle);
public sealed record EnveloppeCw(string Reference, MembreCw[] Membres, string Etat, bool EnvoiEnAttente);
public sealed record ChampCw(string Libelle, string Valeur);
public sealed record DocumentCw(string Document, string Bac, string Exemplaires, string Origine);
public sealed record SaisieCw(string Famille, OptionCw[] Familles, string Denomination, string Siren, string Requerant);
// fix-ok: pas un correctif a l'aveugle -- lot 19 (plan-f4fb097f) : la vue des types (NonReconnus), l'etape des types (flux illisible)
// et « Ce qui a été envoyé » (FileEditions) suivent la lecture du flux et des editions ; cause mesuree : captures lot7\commandes-web-7
// (« Aucun document n'a été édité ») et -8 (« Aucun type d'inscription n'a été reçu », Valider 0 / 3).
/// <summary>Une commande traitee ; <c>Rattachement</c> : le dossier et la demande de sa validation, lus en base (nul sinon) ;
/// <c>FileEditions</c> : les documents sont ceux de la file des editions de la base (la demande de la validation, <c>Reference</c>),
/// qui attendent le service d'edition de RIG v2 (lot 19 du plan « RIG v3 complet ») ; faux en demonstration (documents envoyes).</summary>
public sealed record TraiteeCw(bool Rejetee, string Motif, string Reference, DocumentCw[] Envoyes, string? Rattachement = null,
                               bool FileEditions = false);

/// <summary>Distingue : cette adresse departage le dossier des autres (voir EntiteCw.Distinctions).</summary>
public sealed record LigneEntiteCw(string Nature, string Adresse, int NbInscriptions, bool Distingue);
/// <summary>
/// Une entite trouvee. NbAdresses et NbInscriptions comptent TOUTES ses adresses
/// (Lignes n'a que celles que les filtres laissent voir) ; SirenConcorde,
/// RaisonConcorde et GestionConcorde disent si la commande et le dossier
/// concordent (null : rien a comparer). Distinctions : quand plusieurs dossiers
/// trouves concordent TOUS avec la commande, ce qui departage celui-ci des autres
/// (« gestion », « siren », « raison », « adresse ») ; vide sinon.
/// </summary>
public sealed record EntiteCw(string Cle, bool NonInscrit, string Gestion, string Designation, string Siren,
                              string Type, bool Radie, bool Retenue, LigneEntiteCw[] Lignes,
                              string[] Ecarts, int NbAdresses, int NbInscriptions, bool? SirenConcorde,
                              bool? RaisonConcorde, bool? GestionConcorde, string[] Distinctions);
public sealed record RetenueCw(string Code, string Designation, bool Radie, string Detail, string[] Ecarts);

/// <summary>
/// La zone de rapprochement (debiteur ou dossier concerne). CommandeSiren,
/// CommandeRaison et CommandeGestion : ce que la commande a reçu, la colonne
/// « Commande » de la vue « Correspondance » (/draft du 19/11/2026), commune aux
/// deux ; le n° de gestion n'y figure que pour le certificat de non-faillite
/// (Faillite). RechercheOuverte : ses champs de recherche sont montres (le lien
/// « Chercher un autre dossier »). Face : le dossier compare a la commande ;
/// Propositions : celles du champ du dossier, la plus vraisemblable d'abord, pour
/// TexteDossier (ce que l'agent y tape) ; Pourquoi : ce qui a arrete l'automate
/// (EcranCommandesWebPropositions.cs). RienNeCorrespond : aucun dossier ni non-inscrit
/// du greffe pour cette commande en cours -- l'ecran montre l'encart « Que faire ? »
/// (demande du 18/12/2026, conv-2765 ; EcranCommandesWebPropositions.cs, SansDossierConnu).
/// Creation : « Créer le non-inscrit… » de cet encart, sa confirmation et son refus (EcranCommandesWebPropositions.cs) ; nulle sans encart.
/// </summary>
public sealed record RapprochementCw(bool Debiteur, bool Faillite, bool ARetenue, bool Deplie, bool Traitee,
                                     RetenueCw? Retenue, string RechSiren, string RechRaison,
                                     bool TousDebiteurs, bool TousEtablissements, string? Message,
                                     EntiteCw[] Entites, string ResumeRapprochement,
                                     string CommandeSiren, string CommandeRaison, string CommandeGestion,
                                     bool RechercheOuverte, FaceCw? Face, PropositionCw[] Propositions,
                                     string TexteDossier, string? Pourquoi, bool RienNeCorrespond = false,
                                     CreationNonInscritCw? Creation = null);

public sealed record ItemTypeCw(bool Regroupement, string Code, string Libelle, bool Enfant, bool Coche);
/// <summary>Les types commandes ; <c>NonReconnus</c> : les types recus sans case (Inscriptions_NonReconnus de NeoRIG), nul sinon.</summary>
public sealed record TypesCw(string DateTravail, bool ToutCoche, ItemTypeCw[] Items, int Quantite, string? NonReconnus = null);

public sealed record SousTypeCw(string Valeur, string Libelle, bool Inerte, bool Coche);
public sealed record ControleCw(string DerniereFormalite, string Delai, int Seuil, string Issue, string? Motif);
/// <param name="SansControle">Pourquoi le contrôle est absent (type, dossier ou refus du serveur).</param>
/// <param name="Produit">Le code produit recu (« CNO-RC »), et <paramref name="TypeProbable"/>, le type qu'il nomme (une valeur de
/// <paramref name="SousTypes"/>) ; vide et nul quand la commande n'en dit rien.</param>
public sealed record NonOppositionCw(SousTypeCw[] SousTypes, int Quantite, bool QuantiteActive,
                                     bool CertificatDOpposition, ControleCw? Controle, string? SansControle = null,
                                     string Produit = "", string? TypeProbable = null);

public sealed record CertificatCw(string Valeur, string Libelle, int Quantite, bool Actif, bool Bloque, string? Motif);
public sealed record CertificatsCw(string DateTravail, CertificatCw[] Lignes, bool BasculeFaillite, bool CertificatDeFaillite);

public sealed record BandeCw(bool Rejet, string MotifSaisi, bool ConfirmerRefuse, int LongueurMax);
/// <summary>Le pied ; <c>Avancement</c> (« 2 / 3 ») s'ecrit dans Valider tant qu'il est ferme, vide sinon ;
/// <c>Edition</c> : les éditions prévues de la commande, montrées par le panneau Éditions de la vue du dossier (EcranCommandesWebEditions.cs) ;
/// <c>Sortie</c> : ce que le pied dit A LA PLACE de <c>Blocage</c> quand rien ne correspond (la sortie, pas la consigne) ; <c>Blocage</c>
/// reste la regle qui ferme Valider, celle de l'automate (EcranCommandesWebPropositions.cs, SortieDe).</summary>
public sealed record PiedCw(BandeCw? Bande, string Barre, DocumentCw[] Documents, bool AttenteRefusee, string? Blocage, string Avancement,
                            EditionsCw? Edition = null, string? Sortie = null);

/// <summary>
/// Une marche de l'escalier (direction « Escalier », /draft du 19/11/2026, conv-1993) :
/// son nom, faite ou non, son resume d'une ligne quand elle est faite, et sinon ce
/// qui manque — le motif meme qui ferme Valider.
/// </summary>
public sealed record EtapeCw(string Nom, bool Faite, string Resume, string? Manque);

/// <summary>
/// La commande ouverte en panneau. <c>Etapes</c> : les trois marches (dossier, choix,
/// edition), vide pour une commande traitee ou en saisie ; <c>ChoixDeplie</c> : la
/// marche du choix, faite, a ete rouverte par « Modifier ».
/// </summary>
/// <c>Raison</c> : pour une commande du tableau « À traiter » encore a traiter, ce que l'automate en a dit -- la cause de son echec, ou
/// qu'il ne l'a pas encore vue --, en tete du detail ; nul sinon. <c>Consigne</c> : apres la cause, ce qui manque mot pour mot (la marche
/// de l'escalier qui a ferme Valider, ou le refus du serveur) quand il dit plus que la cause ; nul sinon.
public sealed record PanneauCw(int Id, string Titre, int Rang, string Type, EtatCw? Etat, string Nom, string Reference, string SirenConsultation,
                               EnveloppeCw? Enveloppe, SaisieCw? Saisie, ChampCw[] DonneesRecues, TraiteeCw? Traitee,
                               string? MotifAttente, RapprochementCw? Rapprochement, TypesCw? Types,
                               NonOppositionCw? NonOpposition, CertificatsCw? Certificats, PiedCw? Pied,
                               EtapeCw[] Etapes, bool ChoixDeplie, GuichetCw? Guichet = null, string? Raison = null,
                               string? Consigne = null, DecisionCw? Decision = null, bool? PassageReussi = null);

public sealed record ChampAdresseCw(string Cle, string Libelle, bool Large, string Valeur);
public sealed record CoordonneesCw(bool LectureSeule, ChampAdresseCw[] Champs, string[] Lignes, string[] Alertes,
                                   bool AdresseCorrigee, int? Id = null, int Revision = 0, PaysLivraison[]? Pays = null,
                                   LocaliteCommande[]? Localites = null, VoieCommande[]? Voies = null, string? Erreur = null);

/// <summary>
/// Tout ce que web/src/ecrans/EcranCommandesWeb.tsx affiche. <c>Rapide</c> : le
/// texte de la recherche en pilule, applique a chaque frappe. <c>Tableau</c> : celui de la tuile active (ses colonnes) ;
/// <c>Statistiques</c> : celles de l'automate, dans « À traiter » seulement. <c>AutomateEnCours</c> : l'ecran suit la passe de
/// l'automate qu'il a lancee (« passe en cours ») et relit son etat par le geste « SuivreAutomate » jusqu'a sa fin.
/// <c>AutomateAllume</c> : l'interrupteur « Automate : éteint / allumé » a cote de « Lancer l'automate », le reglage du greffe que le
/// geste « BasculerAutomate » ecrit ; null sans base ou illisible (pas d'interrupteur). <c>CriteresAppliques</c> : les criteres
/// appliques entiers (<see cref="TraitementCommandes.Cle"/>), ou l'ecran distingue un filtre d'une commande qui change de tableau.
/// </summary>
public sealed record VueCommandesWeb(string Session, TuileCw[] Tuiles, string Rapide, bool RechercheOuverte,
                                     bool RechercheAffinee, string ResumeCriteres, RechercheCw Recherche, MessageCw? Message,
                                     string Tableau, EtiquetteCw[] Etiquettes, StatistiquesCw? Statistiques, LigneCw[] Lignes,
                                     PanneauCw? Panneau, CoordonneesCw? Coordonnees, string Mode = "demo", string? Provenance = null,
                                     bool AutomateEnCours = false, string? Plafond = null, bool? AutomateAllume = null,
                                     string CriteresAppliques = "", SaisieDeSession? Saisie = null);

/// <summary>
/// Pont de l'ecran PROC_COMMANDES_WEB (web/src/ecrans/EcranCommandesWeb.tsx) :
/// « Traitement des commandes » de NeoRIG, en « Proue » (tuiles de statut, liste et detail),
/// commande en « Escalier » (conv-1993) : <see cref="SessionCommandesWeb"/> calcule ses marches.
///
/// ECRAN A SESSION (web/src/session.tsx) : les commandes de l'ecran sont des
/// CommandeRecue que Metier/TraitementCommandes.cs modifie lui-meme (Appliquer,
/// NouvelleSaisie, EnregistrerSaisie). Le @code d'EcranCommandesWeb.razor est donc
/// deplace TEL QUEL dans <see cref="SessionCommandesWeb"/> : l'ecran joue toujours
/// les regles de TraitementCommandes, il n'en a pas de copie (tests/CommandesWebCheck).
/// </summary>
public static partial class EcranCommandesWeb
{
    internal static readonly SessionsEcran<SessionCommandesWeb> Sessions = new();

    /// <summary>Ouvre l'ecran : les commandes de la base du greffe, ou la demonstration sans serveur (EcranCommandesWebBase.cs).</summary>
    [JSInvokable("EcranCommandesWeb.Ouvrir")]
    public static Task<VueCommandesWeb> Ouvrir() => OuvrirAsync(ClientServeur.Actif, SessionAgent.CodeGreffe);

    /// <summary>Un geste de l'ecran. Branche a la base, « Decider » Mettre en attente, Valider et Rejeter s'ecrivent par le serveur, le
    /// rapprochement est cherche dans la base
    /// (EcranCommandesWebBase.cs, AgirAsync) ; tout autre geste, et la demonstration, se jouent sur la session.</summary>
    [JSInvokable("EcranCommandesWeb.Agir")]
    public static Task<VueCommandesWeb> AgirAsync(string session, string geste, JsonElement valeur)
        => AgirAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, session, geste, valeur);

    /// <summary>Le geste sur la session seule, sans serveur (tests/CommandesWebCheck le joue).</summary>
    public static VueCommandesWeb Agir(string session, string geste, JsonElement valeur)
    {
        var s = Sessions.Lire(session);
        s.Agir(geste, valeur);
        return s.Vue(session);
    }

    [JSInvokable("EcranCommandesWeb.Fermer")]
    public static void Fermer(string session) => Sessions.Fermer(session);
}

/// <summary>
/// L'etat et les regles de l'ecran des commandes web : le @code de
/// EcranCommandesWeb.razor, deplace sans changement de sens. Les RenderFragment
/// (ZoneRapprochement, ZoneTypes...) sont devenus les methodes Vue* qui rendent
/// ce qu'ils lisaient ; les gestes arrivent par <see cref="Agir"/>.
/// </summary>
public sealed partial class SessionCommandesWeb
{
    private readonly List<CommandeRecue> Toutes;

    /// <summary>« serveur » : les commandes viennent de la base du greffe, seuls Mettre en attente, Valider et Rejeter les modifient (par le
    /// serveur), le rapprochement y est cherche (EcranCommandesWebBase.cs) ; « demo » sinon (Pont/LectureEcranMain.cs).
    /// <see cref="Provenance"/> : le motif d'une panne, rien en base ni en demonstration.</summary>
    // fix-ok: cause mesuree -- refus du chef (main bad949c, capture commandes-web-3) : en base, le rapprochement rendait
    // SansRapprochement (aucun dossier) et l'escalier cherchait la cible dans TraitementCommandes.Entites (la demonstration) : Valider
    // restait a 0/3. Les cles d'entites passent maintenant par Entite(cle) de la session, la recherche par la base.
    private readonly string Mode = LectureEcransMain.Demo;
    private readonly string? Provenance;
    private bool EnBase => Mode == "serveur";

    // ------------------------------------------------------------ recherche
    // L'etat ne fait plus partie de la carte de recherche : c'est l'onglet.
    private string FamilleChoisie = string.Empty;
    private DateTime? Du;
    private DateTime? Au;
    private string SirenCherche = string.Empty;
    private string ReferenceCherchee = string.Empty;
    private bool EnAttenteEnvoi;
    private CriteresCommandes Appliques = TraitementCommandes.CriteresParDefaut();
    private bool RechercheOuverte;

    // ------------------------------------------------------------ tuiles et tableau
    // Une tuile = un tableau (TableauCommandes), qu'elle montre ; les etiquettes de famille le filtrent (Appliques.Famille).
    // Decider prend la suivante dans l'Ordre du tableau ACTIF, celui qui est affiche.
    private TableauCommandes OngletActif = TableauCommandes.ATraiter;
    private List<(TableauCommandes Tableau, int Nombre)> Onglets = [];
    private List<CommandeRecue> Ordre = [];
    private CommandeRecue? Selection;
    private bool RapprochementDeplie;

    private (string Texte, string Severite)? Message;

    // ------------------------------------------------------------ detail
    private string RechSiren = string.Empty;
    private string RechRaison = string.Empty;
    private ResultatRapprochement Resultat = new([], null);
    private bool TousDebiteurs;
    private bool TousEtablissements;
    // « Chercher un autre dossier » : la recherche du rapprochement (debiteur ou
    // dossier concerne) reste repliee tant qu'un dossier est trouve ; ce lien la deplie.
    private bool RechercheRapprochementOuverte;
    private readonly HashSet<string> TypesCoches = new(StringComparer.Ordinal);
    private int QuantiteInscriptions = 1;
    private readonly HashSet<SousTypeCno> SousTypes = [];
    private int QuantiteCno = 1;
    private bool CertificatDOpposition;
    private readonly Dictionary<CertificatFaillite, int> Certificats = new();
    private bool CertificatDeFaillite;
    // La marche du choix (types, certificats), faite, se replie en une ligne ;
    // « Modifier » la rouvre. Chaque commande choisie repart repliee.
    private bool ChoixDeplie;
    private string AdresseMail = string.Empty;
    private ActionCommande? BandeOuverte;
    private string MotifSaisi = string.Empty;

    /// <summary>
    /// Ce que l'agent a choisi pour une commande : les champs ci-dessus, ensemble.
    /// L'escalier d'une commande de la liste qui n'est PAS ouverte se calcule sur
    /// <see cref="ParDefaut"/> — ce que <see cref="Choisir"/> poserait en l'ouvrant :
    /// le compte « 2/3 » de la liste est donc celui de l'escalier a l'ouverture.
    /// </summary>
    private sealed record ChoixCommande(IReadOnlySet<string> TypesCoches, int QuantiteInscriptions,
                                        IReadOnlySet<SousTypeCno> SousTypes, int QuantiteCno, bool CertificatDOpposition,
                                        IReadOnlyDictionary<CertificatFaillite, int> Certificats, bool CertificatDeFaillite)
    {
        /// <summary>Les types recus pre-coches, une de chaque, le sous-type recu, la non-faillite pour une commande de faillite.</summary>
        public static ChoixCommande ParDefaut(CommandeRecue c)
        {
            var types = new HashSet<string>(StringComparer.Ordinal);
            foreach (var k in TraitementCommandes.CasesCommandees(c))
                foreach (var code in k.EstRegroupement ? k.Enfants.Select(e => e.Code) : [k.Code])
                    types.Add(code);
            var sousTypes = new HashSet<SousTypeCno>();
            if (c.SousType is { } st && st != SousTypeCno.InjonctionDePayer) sousTypes.Add(st);
            var certificats = new Dictionary<CertificatFaillite, int>
            {
                [CertificatFaillite.NonFaillite] = c.Famille == FamilleCommande.Faillite ? 1 : 0,
                [CertificatFaillite.NonRcs] = 0,
                [CertificatFaillite.NonRsac] = 0,
            };
            return new(types, 1, sousTypes, 1, false, certificats, false);
        }
    }

    private ChoixCommande ChoixEnCours => new(TypesCoches, QuantiteInscriptions, SousTypes, QuantiteCno,
                                              CertificatDOpposition, Certificats, CertificatDeFaillite);

    // ------------------------------------------------------------ coordonnees
    private bool CoordonneesOuvertes;
    private readonly Dictionary<string, string> Adresse = new(StringComparer.Ordinal);
    private sealed record ChampAdresse(string Cle, string Libelle, bool Large);
    private static readonly ChampAdresse[] ChampsAdresse =
    [
        new("Nom", "Nom", true),
        new("Complement", "Complément (service, contact)", true),
        new("Voie", "N° et voie", true),
        new("LieuDit", "Lieu-dit, bâtiment", false),
        new("BoitePostale", "Boîte postale", false),
        new("CodePostal", "Code postal", false),
        new("Localite", "Localité", false),
        new("Pays", "Pays", true),
    ];

    // OnInitialized du .razor : la liste est lue a l'ouverture.
    public SessionCommandesWeb() : this(null, LectureEcransMain.Demo, null) { }

    /// <summary>
    /// Une session sur <paramref name="commandes"/> lues en base (mode « serveur »), ou sur la demonstration quand elles sont null
    /// en mode « demo » ; dans un autre mode (panne), AUCUNE commande et le motif <paramref name="provenance"/>.
    /// </summary>
    public SessionCommandesWeb(List<CommandeRecue>? commandes, string mode, string? provenance)
    {
        Mode = mode;
        Provenance = provenance;
        Toutes = commandes ?? (mode == LectureEcransMain.Demo ? TraitementCommandes.JeuDemoCommandes() : []);
        Rafraichir();
    }

    // ================================================================ recherche

    // SurToucheRecherche (Entree dans la carte de recherche) est dans le .tsx :
    // il y lance le geste « Rechercher », qui appelle Rechercher() ci-dessous.

    private void Rechercher()
    {
        FamilleCommande? famille = Enum.TryParse<FamilleCommande>(FamilleChoisie, out var f) ? f : null;
        Appliques = new CriteresCommandes(famille, OngletActif, Du, Au,
                                          SirenCherche, ReferenceCherchee, EnAttenteEnvoi, Appliques.Texte);
        Selection = null;
        Message = null;
        Rafraichir();
    }

    /// <summary>
    /// La recherche en pilule : appliquee a chaque frappe, sans bouton. Tuiles et
    /// liste se recomptent ; la commande ouverte reste ouverte (l'agent cherche
    /// souvent la suivante en gardant celle-ci sous les yeux). En base, la relecture
    /// ferme son detail quand le filtre l'exclut (<see cref="Recharger"/>).
    /// </summary>
    private void FiltrerRapide(string texte)
    {
        Appliques = Appliques with { Texte = texte };
        Rafraichir();
    }

    private void ChoisirOnglet(TableauCommandes tableau)
    {
        if (tableau == OngletActif) return;
        PoserOnglet(tableau);
        Selection = null;
        Message = null;
        Rafraichir();
    }

    private void PoserOnglet(TableauCommandes tableau)
    {
        OngletActif = tableau;
        Appliques = TraitementCommandes.SurOnglet(Appliques, tableau);
    }

    /// <summary>
    /// L'etiquette de famille : elle filtre le tableau sur cette famille (le critere « Type » de la recherche, qu'elle pose aussi) ;
    /// la meme une seconde fois, ou « Toutes » (vide), retire le filtre. La commande ouverte le reste, comme avec la pilule (en base, sauf
    /// si le filtre l'exclut : <see cref="Recharger"/>).
    /// </summary>
    private void ChoisirFamille(string famille)
    {
        FamilleCommande? choisie = Enum.TryParse<FamilleCommande>(famille, out var f) && Appliques.Famille != f ? f : null;
        FamilleChoisie = choisie?.ToString() ?? string.Empty;
        Appliques = Appliques with { Famille = choisie };
        Rafraichir();
    }

    // fix-ok: pas un correctif a l'aveugle -- lot 4 du plan-e1519f1d (03/12/2026), comptes et detail ecrits en plusieurs retouches ; cause
    // mesuree : tuiles, etiquettes et statistiques etaient comptees sur les commandes de la session, que le serveur plafonnait aux 500 plus
    // anciennes tous etats confondus (RIG_DEV complet : 3 490 commandes, relu sur SQL-DEV le 03/12/2026). Banc tests/CommandesWebCheck/BaseVolume.cs.
    /// <summary>
    /// Un compte des commandes aux criteres sauf le tableau et la famille : son tableau, sa famille, son etat et le dernier passage de
    /// l'automate (reussi, rate avec sa raison et ses candidats, ou aucun), et si elles sont adressees a un autre greffe. Tuiles, etiquettes, leur petit texte et statistiques en sont
    /// tires (<see cref="Rafraichir"/>) : en base, ceux du serveur, comptes sur TOUTE la base (LectureCommandesWeb.LireTableauAsync) ; sans
    /// base, ceux des commandes de la session.
    /// </summary>
    private sealed record Compte(TableauCommandes Tableau, FamilleCommande Famille, EtatCommande Etat, bool? Reussi, string Raison,
                                 int Candidats, int Nombre, bool AutreGreffe);

    private List<Compte> Comptes = [];

    /// <summary>Une commande de la session, comptee seule.</summary>
    private Compte CompteDe(CommandeRecue c) => Passages.GetValueOrDefault(c.Id) is { Reussi: false } rate
        ? new(TraitementCommandes.Tableau(c), c.Famille, c.Etat, false, rate.Raison, rate.Candidats, 1, c.AutreGreffe.Length > 0)
        : new(TraitementCommandes.Tableau(c), c.Famille, c.Etat, Passages.GetValueOrDefault(c.Id)?.Reussi, "", 0, 1, c.AutreGreffe.Length > 0);

    /// <summary>Les comptes de la famille posee (toutes sans etiquette).</summary>
    private IEnumerable<Compte> DeLaFamille => Comptes.Where(g => Appliques.Famille is null || g.Famille == Appliques.Famille);

    /// <summary>
    /// Relit tuiles et tableau selon les criteres appliques : le compte de chaque tableau (les autres criteres restant ceux de la
    /// recherche) et les lignes du tableau actif, dans son ordre -- en base, celles que le serveur a lues pour ces criteres.
    /// </summary>
    private void Rafraichir()
    {
        var enBase = ComptesEnBase();
        Comptes = enBase ?? [.. TraitementCommandes.Filtrer(Toutes, Appliques with { Famille = null, Tableau = null })
            .Select(CompteDe).GroupBy(g => g).Select(g => g.Key with { Nombre = g.Count() })];
        Onglets = enBase is null ? TraitementCommandes.Onglets(Toutes, Appliques)
            : [.. Enum.GetValues<TableauCommandes>().Select(t => (t, DeLaFamille.Where(g => g.Tableau == t).Sum(g => g.Nombre)))];
        Ordre = OrdreEnBase() ?? TraitementCommandes.Ordonner(TraitementCommandes.Filtrer(Toutes, Appliques), OngletActif);
    }

    /// <summary>
    /// Une commande d'un AUTRE tableau (un membre de son enveloppe) active sa tuile :
    /// elle se voit dans le tableau, et la suivante, apres une decision, se prend
    /// dans l'ordre de ce tableau.
    /// </summary>
    private void ChoisirSurSaTuile(CommandeRecue c)
    {
        if (TraitementCommandes.Tableau(c) is var tableau && tableau != OngletActif)
        {
            PoserOnglet(tableau);
            Rafraichir();
        }
        Choisir(c);
    }

    private static int Rang(CommandeRecue c) => TraitementCommandes.RangGroupe(TraitementCommandes.Groupe(c.Famille));

    // ================================================================ selection

    private void FermerPanneau()
    {
        GarderMotif();
        Selection = null;
        BandeOuverte = null;
        MotifSaisi = string.Empty;
        FermerCoordonnees();
        commandeDuPli = null;
    }

    private void Choisir(CommandeRecue c)
    {
        GarderMotif();
        Selection = c;
        ChangerCible();
        ouverture = true;
        choixExplicite = choixTouche = false;
        publication = "BODACC";
        // Comme NeoRIG, une commande choisie replie la recherche : le panneau
        // garde toute la hauteur (capture en theme clair du 18/11/2026).
        RechercheOuverte = false;
        RapprochementDeplie = false;
        BandeOuverte = null;
        MotifSaisi = string.Empty;
        FermerCoordonnees();
        commandeDuPli = null;
        (CreationOuverte, RefusCreation) = (false, null);

        RechSiren = c.Siren;
        RechRaison = c.Denomination;
        TousDebiteurs = false;
        TousEtablissements = false;
        RechercheRapprochementOuverte = false;
        Resultat = new([], null);
        if (EnBase) RechercheDemandee = (c.Siren, c.Denomination);
        else Resultat = TraitementCommandes.RechercherPour(c);
        RemettrePropositions();

        var choix = ChoixCommande.ParDefaut(c);
        TypesCoches.Clear();
        TypesCoches.UnionWith(choix.TypesCoches);
        QuantiteInscriptions = choix.QuantiteInscriptions;

        SousTypes.Clear();
        SousTypes.UnionWith(choix.SousTypes);
        QuantiteCno = choix.QuantiteCno;
        CertificatDOpposition = choix.CertificatDOpposition;

        Certificats.Clear();
        foreach (var (cert, quantite) in choix.Certificats) Certificats[cert] = quantite;
        CertificatDeFaillite = choix.CertificatDeFaillite;
        ChoixDeplie = false;

        // L'adresse de la commande est l'adresse par defaut de ses documents ; chacun part par mail selon son modele (#2573,
        // EcranCommandesWebEditions.cs), plus par une case unique (#2294).
        AdresseMail = c.Email;
        RemettreEnvois();
    }

    private static List<(string Libelle, string Valeur)> DonneesRecues(CommandeRecue c)
    {
        var champs = new List<(string, string)>();
        switch (TraitementCommandes.Groupe(c.Famille))
        {
            case FamilleCommande.NonOpposition:
                champs.Add(("Sous-type reçu", c.SousType is { } st ? TraitementCommandes.Libelle(st) : ""));
                champs.Add(("N° affaire", c.NumeroAffaire));
                champs.Add(("Dénomination", c.Denomination));
                champs.Add(("SIREN", TraitementCommandes.FormaterSiren(c.Siren)));
                champs.Add(("Réf. client", c.ReferenceClient));
                champs.Add(("Adresse de livraison", string.Join(", ", c.AdresseLivraison)));
                champs.Add(("Email", c.Email));
                break;
            case FamilleCommande.Faillite:
                champs.Add(("N° de gestion", c.NumeroGestion));
                champs.Add(("Raison sociale", c.Denomination));
                champs.Add(("SIREN", TraitementCommandes.FormaterSiren(c.Siren)));
                break;
            default:
                champs.Add(("Raison sociale", c.Denomination));
                champs.Add(("SIREN", TraitementCommandes.FormaterSiren(c.Siren)));
                champs.Add(("Non Inscrit", c.Famille == FamilleCommande.EtatEndettementNonInscrit ? "Oui" : "Non"));
                champs.Add(("Adresse", ""));
                break;
        }
        champs.Add(("Nom du requérant", c.Requerant));
        return champs;
    }

    // ================================================================ zones

    /// <summary>Le compteur « − n + » ; « Un clic met 1, un autre remet 0 » au clic sur la valeur.
    /// Le .razor posait ces valeurs depuis les boutons du RenderFragment Compteur.</summary>
    private static int Compter(int valeur, string sens) => sens switch
    {
        "moins" => Math.Max(0, valeur - 1),
        "valeur" => valeur == 0 ? 1 : 0,
        "plus" => Math.Min(99, valeur + 1),
        _ => throw new ArgumentException($"Sens de compteur inconnu : « {sens} ».", nameof(sens)),
    };

    private bool TousTypesCoches(List<CaseType> cases) =>
        cases.SelectMany(k => k.EstRegroupement ? k.Enfants : [k]).All(k => TypesCoches.Contains(k.Code));

    private void CocherTous(List<CaseType> cases, bool cocher)
    {
        foreach (var k in cases.SelectMany(k => k.EstRegroupement ? k.Enfants : [k]))
            if (cocher) TypesCoches.Add(k.Code); else TypesCoches.Remove(k.Code);
    }

    private void RelancerRapprochement()
    {
        if (EnBase) RechercheDemandee = (RechSiren, RechRaison);
        else Resultat = TraitementCommandes.Rechercher(RechSiren, RechRaison);
        RemettrePropositions();
    }

    private void Retenir(EntiteRapprochee e)
    {
        if (Selection is null) return;
        Selection.CibleRetenue = e.Cle;
        // En base, le dossier retenu reste connu quand une autre recherche le quitte (EcranCommandesWebBase.cs).
        if (EnBase) Retenues[e.Cle] = e;
        // Le dossier retenu se resume en une ligne ; « Changer de dossier » rouvre la recherche.
        RapprochementDeplie = false;
        RechercheRapprochementOuverte = false;
        // Changer de cible change les certificats : les motifs de la cible quittee n'ont plus cours.
        ChangerCible();
    }

    // ================================================================ edition et decisions

    private List<DocumentEdite> DocumentsEnCours(CommandeRecue c) => DocumentsEnCours(c, ChoixEnCours);

    private List<DocumentEdite> DocumentsEnCours(CommandeRecue c, ChoixCommande choix)
    {
        if (SurCertificat(c))
            return c != Selection || decision is null ? [] : [.. decision.Pieces.Select(p => new DocumentEdite(
                p.Libelle, p.Papier == "SECURISE" ? "Sécurisé" : "Normal", p.Exemplaires, p.Maquette))];
        var cible = Entite(c.CibleRetenue);
        // Un certificat bloque ne se commande pas : son compteur compte pour zero.
        var certificats = choix.Certificats.ToDictionary(kv => kv.Key,
            kv => cible is not null && TraitementCommandes.MotifBlocage(kv.Key, cible) is not null ? 0 : kv.Value);
        if (choix.CertificatDeFaillite)
            certificats[CertificatFaillite.NonFaillite] = Math.Max(1, choix.Certificats[CertificatFaillite.NonFaillite]);
        return TraitementCommandes.Documents(c, TypesCochesCommandes(c, choix), choix.QuantiteInscriptions, certificats,
                                             choix.CertificatDeFaillite, choix.SousTypes, choix.QuantiteCno,
                                             choix.CertificatDOpposition);
    }

    private static IEnumerable<CaseType> TypesCommandes(CommandeRecue c) =>
        TraitementCommandes.CasesCommandees(c).SelectMany(k => k.EstRegroupement ? k.Enfants : [k]);

    private static int TypesCochesCommandes(CommandeRecue c, ChoixCommande choix) =>
        TypesCommandes(c).Count(k => choix.TypesCoches.Contains(k.Code));

    /// <summary>Pourquoi Valider reste ferme ; nul quand la commande se valide.</summary>
    private string? BlocageValider(CommandeRecue c, IReadOnlyList<DocumentEdite> docs) =>
        (EnBase && c.Etat == EtatCommande.SaisieManuelle ? null : TraitementCommandes.Refus(c, ActionCommande.Valider, null))
        ?? Marches(c, ChoixEnCours, docs).Select(m => m.Manque).FirstOrDefault(m => m is not null)
        ?? (pieces.Count > 0 && !docs.Any(d => !Retiree(d) && !Lettre(d)) ? "Rétablissez au moins une pièce à délivrer." : null);

    /// <summary>Une marche de l'escalier ; faite quand rien ne manque.</summary>
    private sealed record Marche(string Nom, string? Manque, string Resume)
    {
        public bool Faite => Manque is null;
    }

    /// <summary>
    /// Les trois marches de l'escalier, dans l'ordre ou Valider les exige : le dossier,
    /// le choix (types, type de certificat ou certificats), l'edition. Leur nom, ce qui
    /// leur manque et leur ordre sont LA REGLE qui ferme Valider, commune a l'ecran et a
    /// l'automate du serveur (Metier/EscalierCommande.cs) : l'ecran lui donne ce que
    /// l'agent a choisi et pose le resume d'une ligne de chaque marche. La premiere marche
    /// non faite donne le motif de <see cref="BlocageValider"/> (tests/CommandesWebCheck).
    /// </summary>
    private Marche[] Marches(CommandeRecue c, ChoixCommande choix, IReadOnlyList<DocumentEdite> docs)
    {
        var groupe = TraitementCommandes.Groupe(c.Famille);
        var retenue = Entite(c.CibleRetenue);
        var regle = EscalierCommande.Marches(new EntreeEscalier(
            groupe switch
            {
                FamilleCommande.Faillite => GroupeEscalier.Faillite,
                FamilleCommande.NonOpposition => GroupeEscalier.NonOpposition,
                _ => GroupeEscalier.EtatEndettement,
            },
            DossierRetenu: retenue is not null,
            // Seule la lettre d'accompagnement (et la facture d'une saisie au guichet) : il ne reste rien a delivrer.
            Produits: SurCertificat(c) ? (c == Selection ? decision?.Pieces.Count(p => !p.Lettre) ?? 0 : 0)
                : docs.Count(d => d.Document != EscalierCommande.DocumentLettre && d.Document != "Facture"),
            TypesCoches: TypesCochesCommandes(c, choix),
            CertificatChoisi: choix.CertificatDeFaillite || choix.Certificats.Values.Any(q => q > 0),
            choix.CertificatDOpposition, choix.SousTypes.Count, EnBase, FluxIllisibles.Contains(c.Id), c.TypesRecus.Length,
            // Hors base seulement : le controle de delivrance lit la demonstration (TraitementCommandes.Entites).
            () => TraitementCommandes.ControlerNonOpposition(c) is { Issue: IssueDelivrance.Rejet } controle ? controle.Motif : null,
            // La meme raison que le cadre « Controle de delivrance » (VueNonOpposition) : sans dossier retenu, le controle n'a rien a lire.
            ControleBase: () => c == Selection && decision is not null ? decision.Refus
                : retenue is null ? EscalierCommande.DossierNonRetenu : SansControleDelivrance));
        if (SurCertificat(c) && retenue is not null)
        {
            var refus = c != Selection || decision is null ? SansControleDelivrance : decision.Refus;
            if (refus is not null) regle[1] = (regle[1].Nom, refus);
        }
        var choixResume = SurCertificat(c) && c == Selection && decision is not null
            ? string.Join(" · ", decision.Pieces.Where(p => !p.Lettre).Select(p => $"{p.Libelle} × {p.Exemplaires}"))
            : groupe switch
        {
            FamilleCommande.NonOpposition => ResumeNonOpposition(choix),
            FamilleCommande.Faillite => ResumeCertificats(choix),
            _ => ResumeTypes(c, choix),
        };
        return [new Marche(regle[0].Nom, regle[0].Manque, retenue?.Designation ?? ""),
                new Marche(regle[1].Nom, regle[1].Manque, choixResume),
                new Marche(regle[2].Nom, regle[2].Manque, TraitementCommandes.BarreEdition(docs))];
    }

    // Les resumes d'une ligne de la marche du choix, repliee quand elle est faite.
    private static string ResumeTypes(CommandeRecue c, ChoixCommande choix) =>
        string.Join(", ", TypesCommandes(c).Where(k => choix.TypesCoches.Contains(k.Code)).Select(k => k.Code))
        + " · Qté " + choix.QuantiteInscriptions;

    private static string ResumeNonOpposition(ChoixCommande choix) => choix.CertificatDOpposition
        ? "Délivrer le certificat d'opposition"
        : string.Join(", ", Enum.GetValues<SousTypeCno>().Where(choix.SousTypes.Contains).Select(TraitementCommandes.Libelle))
          + " · Qté " + choix.QuantiteCno;

    private static string ResumeCertificats(ChoixCommande choix) => string.Join(" · ",
        Enum.GetValues<CertificatFaillite>().Where(cert => choix.Certificats[cert] > 0)
            .Select(cert => $"{TraitementCommandes.Libelle(cert)} × {choix.Certificats[cert]}")
            .Concat(choix.CertificatDeFaillite ? new[] { "Délivrer le certificat de faillite" } : []));

    /// <summary>Les commandes dont on traite les zones : ni traitees, ni en saisie au guichet -- sauf en base, ou la saisie au guichet
    /// se fait dans l'escalier, sans « Enregistrer la saisie » (EcranCommandesWebGuichet.cs).</summary>
    private bool EnCours(CommandeRecue c) => !c.EstTraitee && (c.Etat != EtatCommande.SaisieManuelle || EnBase);

    // LE MOTIF COMMENCE D'UNE COMMANDE L'ATTEND (22/12/2026, conv-3074) : en choisir une autre, ou fermer le panneau, l'effacait. Rouvrir
    // la meme decision sur la meme commande le retrouve ; « Annuler » ou la decision prise l'oublie.
    private readonly Dictionary<(int Commande, ActionCommande Action), string> MotifsCommences = [];

    private void GarderMotif()
    {
        if (Selection is { } c && BandeOuverte is { } action && MotifSaisi.Trim().Length > 0) MotifsCommences[(c.Id, action)] = MotifSaisi;
    }

    private void OuvrirBande(ActionCommande action)
    {
        BandeOuverte = action;
        if (Selection is { } commencee && MotifsCommences.Remove((commencee.Id, action), out var commence)) { MotifSaisi = commence; return; }
        // Rien ne correspond : « Rejeter… » s'ouvre avec un motif PROPOSE (conv-2765), que l'agent relit, change ou efface ; il confirme
        // lui-meme le rejet. La mise en attente, elle, s'ouvre vide.
        MotifSaisi = action == ActionCommande.Rejeter && Selection is { } c && SansDossierConnu(c) ? MotifIntrouvable(c) ?? string.Empty : string.Empty;
    }

    private void FermerBande()
    {
        BandeOuverte = null;
        MotifSaisi = string.Empty;
    }

    private void Decider(ActionCommande action)
    {
        if (Selection is not { } c) return;
        var docs = DocumentsEnCours(c);
        if (action == ActionCommande.Valider && BlocageValider(c, docs) is { } blocage)
        {
            Message = (blocage, "avertissement");
            return;
        }
        if (TraitementCommandes.Refus(c, action, MotifSaisi) is { } refus)
        {
            Message = (refus, "avertissement");
            return;
        }

        var ordre = Ordre;
        var texte = TraitementCommandes.Appliquer(Toutes, c, action, MotifSaisi, docs,
                                                   action == ActionCommande.Valider ? AdressesDuMail(c) : null);
        OublierPreparation(c.Id);
        BandeOuverte = null;
        MotifSaisi = string.Empty;

        // Valider, Mettre en attente et Rejeter enchainent seuls sur la suivante.
        var suivante = TraitementCommandes.Suivante(ordre, c);
        Selection = null;
        Rafraichir();
        if (suivante is not null && Ordre.Any(x => x.Id == suivante.Id))
        {
            Choisir(suivante);
        }
        else
        {
            texte = $"{texte} C'était la dernière commande de la liste.";
        }
        Message = (texte, "succes");
    }

    private void EnvoyerSansAttendre()
    {
        if (Selection is null) return;
        Message = (TraitementCommandes.EnvoyerSansAttendre(Toutes, Selection), "succes");
        Rafraichir();
    }

    private void ConsulterLocalement()
    {
        if (Selection is not { } c) return;
        var cible = Entite(c.CibleRetenue);
        Message = cible is null || cible.NonInscrit
            ? ("Retenez un dossier RCS pour afficher ce document.", "avertissement")
            : ("Kbis et état de synthèse ne sont pas encore portés en V3.", "info");
    }

    // ================================================================ saisie au guichet

    private void NouvelleCommande()
    {
        var c = TraitementCommandes.NouvelleSaisie(Toutes);
        // La saisie en cours est une commande manuelle : on se place sur son tableau pour la voir.
        PoserOnglet(TableauCommandes.Manuelles);
        Rafraichir();
        Choisir(c);
        Message = ($"Commande {c.Reference} créée : complétez les informations saisies, puis enregistrez.", "info");
    }

    /// <summary>Le choix du type d'une saisie au guichet (l'@onchange du select du .razor).</summary>
    private void ChoisirTypeSaisi(string? valeur)
    {
        if (Selection is null || !Enum.TryParse<FamilleCommande>(valeur, out var f)) return;
        Selection.Famille = f;
        if (EstGuichet(Selection)) FamillesGuichet[Selection.Id] = f;
    }

    private void EnregistrerSaisie()
    {
        if (Selection is not { } c) return;
        if (TraitementCommandes.EnregistrerSaisie(c) is { } refus)
        {
            Message = (refus, "avertissement");
            return;
        }
        // Enregistree, elle passe « À traiter » ; commande manuelle, elle reste dans son tableau.
        Rafraichir();
        Choisir(c);
        Message = ($"Commande {c.Reference} enregistrée.", "succes");
    }

    private void AnnulerSaisie()
    {
        if (Selection is not { } c) return;
        Toutes.Remove(c);
        Selection = null;
        Rafraichir();
        Message = ($"Commande {c.Reference} annulée.", "succes");
    }

    // ================================================================ coordonnees

    private void OuvrirCoordonnees()
    {
        if (Selection is null) return;
        RemplirAdresse(Selection.AdresseEnVigueur);
        AdresseLue = new(Adresse);
        CoordonneesOuvertes = true;
    }

    private void FermerCoordonnees()
    {
        CoordonneesOuvertes = saisieAdresse = false;
        adresseLue = null;
        localites = [];
        voies = [];
        erreurAdresse = insee = null;
        revisionAdresse = 0;
    }

    /// <summary>Repartit les lignes d'une adresse dans les champs : nom en tete, code postal et ville en dernier.</summary>
    private void RemplirAdresse(IReadOnlyList<string> lignes)
    {
        foreach (var ch in ChampsAdresse) Adresse[ch.Cle] = string.Empty;
        if (lignes.Count == 0) return;
        Adresse["Nom"] = lignes[0];
        var reste = lignes.Skip(1).ToList();
        var derniere = reste.LastOrDefault() ?? string.Empty;
        var cp = System.Text.RegularExpressions.Regex.Match(derniere, @"^(\d{5})\s+(.+)$");
        if (cp.Success)
        {
            Adresse["CodePostal"] = cp.Groups[1].Value;
            Adresse["Localite"] = cp.Groups[2].Value;
            reste.RemoveAt(reste.Count - 1);
        }
        if (reste.Count >= 2) { Adresse["Complement"] = reste[0]; Adresse["Voie"] = string.Join(" ", reste.Skip(1)); }
        else if (reste.Count == 1) Adresse["Voie"] = reste[0];
    }

    /// <summary>Les lignes que la plieuse imprimera, dans l'ordre de l'enveloppe.</summary>
    private List<string> LignesEnveloppe()
    {
        string V(string cle) => Adresse.TryGetValue(cle, out var v) ? v.Trim() : string.Empty;
        var bp = V("BoitePostale");
        var pays = V("Pays");
        return new[]
        {
            V("Nom"), V("Complement"), V("Voie"), V("LieuDit"), bp.Length > 0 ? "BP " + bp : "",
            $"{V("CodePostal")} {V("Localite")}".Trim(),
            pays.Length > 0 && TraitementCommandes.Normaliser(pays) != "FRANCE" ? pays.ToUpperInvariant() : "",
        }.Where(l => l.Length > 0).ToList();
    }

    private void EnregistrerAdresse()
    {
        if (Selection is null) return;
        Selection.AdresseCorrigee = LignesEnveloppe().ToArray();
        CoordonneesOuvertes = false;
        Message = ("Adresse du destinataire enregistrée.", "succes");
    }

    private void RevenirAdresseRecue()
    {
        if (Selection is null) return;
        Selection.AdresseCorrigee = [];
        CoordonneesOuvertes = false;
        Message = ("Les documents seront envoyés à l'adresse reçue avec la commande.", "succes");
    }

    // ================================================================ gestes (pont React)

    /// <summary>
    /// Un geste de l'ecran React : le nom de la methode ou du champ que le .razor
    /// branchait sur l'element, et sa valeur. Un nom inconnu est une erreur franche
    /// (le .tsx et ce fichier ont diverge), jamais un geste ignore en silence.
    /// </summary>
    internal void Agir(string geste, JsonElement valeur)
    {
        NoterGeste(geste);
        if (EnBase && GestesQuiEcrivent.Contains(geste))
        {
            // Valider s'ecrit par le serveur une fois l'escalier fait (EcranCommandesWebBase.cs, ValidationEnBase) : arrive ici, il
            // lui manque une marche, que le message nomme ; rien n'est envoye.
            Message = Action(geste, valeur) == ActionCommande.Valider && Selection is { } aValider
                      && BlocageValider(aValider, DocumentsEnCours(aValider)) is { } blocage
                ? (blocage, "avertissement") : (SansEcriture, "avertissement");
            return;
        }
        if (AgirGuichet(geste, valeur)) return;
        switch (geste)
        {
            // ---- onglets, recherche, liste
            case "ChoisirOnglet": ChoisirOnglet(Enum.Parse<TableauCommandes>(Texte(valeur))); break;
            case "ChoisirFamille": ChoisirFamille(Texte(valeur)); break;
            // En base, la passe est jouee par le serveur (EcranCommandesWebBase.cs) ; ici, sans base, il n'y a rien a traiter.
            case "LancerAutomate" or "BasculerAutomate": Message = (SansAutomate, "info"); break;
            // Sans base, aucune passe n'est suivie, et aucune ecriture faite ailleurs (Jarvitel) : rien a relire.
            case "SuivreAutomate" or "Relire": break;
            case "Rechercher": Rechercher(); break;
            case "FiltrerRapide": FiltrerRapide(Texte(valeur)); break;
            case "Famille": FamilleChoisie = Texte(valeur); break;
            case "Du": PoserDate(ref Du, Texte(valeur)); break;
            case "Au": PoserDate(ref Au, Texte(valeur)); break;
            case "Texte": PoserTexte(Texte(valeur, "champ"), Texte(valeur, "valeur")); break;
            case "Basculer": Basculer(Texte(valeur)); break;
            case "FermerMessage": Message = null; break;
            case "NouvelleCommande": NouvelleCommande(); break;
            case "Choisir": ChoisirSurSaTuile(Commande(valeur.GetInt32())); break;
            case "FermerPanneau": FermerPanneau(); break;

            // ---- en-tete du panneau
            case "OuvrirCoordonnees" when !EnBase: OuvrirCoordonnees(); break;
            case "OuvrirCoordonnees": Message = (SansEcriture, "avertissement"); break;
            case "Consulter" when Texte(valeur) is "Kbis" or "EtatSynthese": ConsulterLocalement(); break;
            case "EnvoyerSansAttendre": EnvoyerSansAttendre(); break;

            // ---- saisie au guichet
            case "ChoisirTypeSaisi": ChoisirTypeSaisi(Texte(valeur)); break;
            case "AnnulerSaisie": AnnulerSaisie(); break;
            case "EnregistrerSaisie": EnregistrerSaisie(); break;

            // ---- zones
            case "RelancerRapprochement": RelancerRapprochement(); break;
            case "Proposer": Proposer(Texte(valeur)); break;
            case "Comparer": Comparer(Entite(Texte(valeur)) ?? throw new ArgumentException($"Entite inconnue : « {Texte(valeur)} ».")); break;
            case "Retenir": Retenir(Entite(Texte(valeur))
                                    ?? throw new ArgumentException($"Entite inconnue : « {Texte(valeur)} ».")); break;
            // « Créer le non-inscrit… » de l'encart « Que faire ? » : la confirmation, puis « Créer » (EcranCommandesWebPropositions.cs) ;
            // en base, « Créer » part au serveur avant la session (EcranCommandesWebBase.cs, AgirAsync).
            case "OuvrirCreationNonInscrit": OuvrirCreationNonInscrit(); break;
            case "AnnulerCreationNonInscrit": CreationOuverte = false; break;
            case "CreerNonInscrit": CreerNonInscrit(); break;
            case "CocherTous":
                if (Selection is { } s) CocherTous(TraitementCommandes.CasesCommandees(s), valeur.GetBoolean());
                break;
            case "CocherType":
                var code = Texte(valeur, "code");
                if (Coche(valeur)) TypesCoches.Add(code); else TypesCoches.Remove(code);
                break;
            case "SousType":
                var st = Enum.Parse<SousTypeCno>(Texte(valeur, "valeur"));
                if (Coche(valeur)) SousTypes.Add(st); else SousTypes.Remove(st);
                break;
            case "CertificatDOpposition": CertificatDOpposition = valeur.GetBoolean(); break;
            case "CertificatDeFaillite": CertificatDeFaillite = valeur.GetBoolean(); break;
            case "ProjetFusion": projet = Texte(valeur); break;
            case "PublicationTup": publication = Texte(valeur); break;
            case "Etablissement": etablissement = Texte(valeur); break;
            case "Recontroler": break;
            case "Compteur": PoserCompteur(Texte(valeur, "cible"), Texte(valeur, "sens")); break;

            // ---- pied : bande et decisions
            case "OuvrirBande": OuvrirBande(Enum.Parse<ActionCommande>(Texte(valeur))); break;
            case "FermerBande": FermerBande(); break;
            case "Decider": Decider(Enum.Parse<ActionCommande>(Texte(valeur))); break;
            case "Edition": Edition(valeur); break;

            // ---- coordonnees du destinataire
            case "FermerCoordonnees": FermerCoordonnees(); break;
            case "Adresse":
                if (!EnBase && CoordonneesOuvertes && Selection?.EstTraitee == false)
                    Adresse[Texte(valeur, "cle")] = Texte(valeur, "valeur");
                break;
            case "EnregistrerAdresse": EnregistrerAdresse(); break;
            case "RevenirAdresseRecue": RevenirAdresseRecue(); break;

            default: throw new ArgumentException($"Geste inconnu de l'ecran des commandes web : « {geste} ».", nameof(geste));
        }
    }

    private static string Texte(JsonElement v) => v.ValueKind == JsonValueKind.String ? v.GetString()! : v.ToString();
    private static string Texte(JsonElement v, string propriete) =>
        v.TryGetProperty(propriete, out var p) && p.ValueKind != JsonValueKind.Null ? Texte(p) : string.Empty;
    private static bool Coche(JsonElement v) => v.TryGetProperty("coche", out var p) && p.ValueKind == JsonValueKind.True;

    private CommandeRecue Commande(int id) =>
        Toutes.FirstOrDefault(x => x.Id == id) ?? throw new ArgumentException($"Commande inconnue : {id}.");

    /// <summary>@bind d'un DateTime? : vide = aucune date, illisible = la valeur d'avant.</summary>
    private static void PoserDate(ref DateTime? cible, string texte)
    {
        if (texte.Length == 0) cible = null;
        else if (DateTime.TryParseExact(texte, FormatDate, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)) cible = d;
    }

    /// <summary>Les champs texte que le .razor liait par @bind:event="oninput".</summary>
    private void PoserTexte(string champ, string texte)
    {
        switch (champ)
        {
            case nameof(SirenCherche): SirenCherche = texte; break;
            case nameof(ReferenceCherchee): ReferenceCherchee = texte; break;
            case nameof(RechSiren): RechSiren = texte; break;
            case nameof(RechRaison): RechRaison = texte; break;
            case nameof(MotifSaisi): MotifSaisi = texte; break;
            case nameof(AdresseMail): AdresseMail = texte; break;
            // Les trois champs de la saisie au guichet : c.Denomination, c.Siren, c.Requerant.
            case nameof(CommandeRecue.Denomination): if (Selection is { } d) d.Denomination = texte; break;
            case nameof(CommandeRecue.Siren): if (Selection is { } s) s.Siren = texte; break;
            case nameof(CommandeRecue.Requerant): if (Selection is { } r) r.Requerant = texte; break;
            default: throw new ArgumentException($"Champ inconnu : « {champ} ».", nameof(champ));
        }
    }

    /// <summary>Les bascules que le .razor ecrivait @onclick="() => X = !X".</summary>
    private void Basculer(string champ)
    {
        switch (champ)
        {
            case nameof(RechercheOuverte): RechercheOuverte = !RechercheOuverte; break;
            case nameof(EnAttenteEnvoi): EnAttenteEnvoi = !EnAttenteEnvoi; break;
            case nameof(RapprochementDeplie): RapprochementDeplie = !RapprochementDeplie; break;
            case nameof(ChoixDeplie): ChoixDeplie = !ChoixDeplie; break;
            case nameof(TousDebiteurs): TousDebiteurs = !TousDebiteurs; break;
            case nameof(TousEtablissements): TousEtablissements = !TousEtablissements; break;
            case nameof(RechercheRapprochementOuverte): RechercheRapprochementOuverte = !RechercheRapprochementOuverte; break;
            default: throw new ArgumentException($"Bascule inconnue : « {champ} ».", nameof(champ));
        }
    }

    /// <summary>Les trois usages du compteur du .razor : inscriptions, non-opposition, certificats.</summary>
    private void PoserCompteur(string cible, string sens)
    {
        switch (cible)
        {
            case nameof(QuantiteInscriptions): QuantiteInscriptions = Compter(QuantiteInscriptions, sens); break;
            case nameof(QuantiteCno): QuantiteCno = Compter(QuantiteCno, sens); break;
            default:
                var cert = Enum.Parse<CertificatFaillite>(cible);
                Certificats[cert] = Compter(Certificats[cert], sens);
                break;
        }
    }

    // ================================================================ vue (ce que le balisage lisait)

    /// <summary>Le format d'un &lt;input type="date"&gt;, celui du @bind de Blazor.</summary>
    private const string FormatDate = "yyyy-MM-dd";

    private static string Tiret(string? valeur) => string.IsNullOrWhiteSpace(valeur) ? "—" : valeur;

    private static OptionCw[] Familles() =>
        Enum.GetValues<FamilleCommande>().Select(f => new OptionCw(f.ToString(), TraitementCommandes.Libelle(f))).ToArray();

    private static DocumentCw[] Documents(IEnumerable<DocumentEdite> docs) =>
        docs.Select(d => new DocumentCw(d.Document, d.Bac, d.Exemplaires?.ToString() ?? "—", d.Origine)).ToArray();

    internal VueCommandesWeb Vue(string session)
    {
        var total = Onglets.Sum(o => o.Nombre);
        var tuiles = Onglets.Select(o => new TuileCw(o.Tableau.ToString(), TraitementCommandes.Libelle(o.Tableau), o.Nombre,
            OngletActif == o.Tableau, total == 0 ? 0 : (int)Math.Round(o.Nombre * 100.0 / total),
            DetailTuile(o.Tableau))).ToArray();
        // Les etiquettes du tableau actif : chaque famille et ses commandes, les autres criteres gardes sauf la famille (une etiquette
        // posee ne vide pas les autres).
        var duTableau = Comptes.Where(g => g.Tableau == OngletActif).ToList();
        EtiquetteCw[] etiquettes =
        [
            new("", "Toutes", duTableau.Sum(g => g.Nombre), Appliques.Famille is null),
            .. Enum.GetValues<FamilleCommande>().Select(f => new EtiquetteCw(f.ToString(), TraitementCommandes.Libelle(f),
                duTableau.Where(g => g.Famille == f).Sum(g => g.Nombre), Appliques.Famille == f)),
        ];
        var recherche = new RechercheCw(FamilleChoisie, Familles(),
            Du?.ToString(FormatDate, CultureInfo.InvariantCulture) ?? string.Empty,
            Au?.ToString(FormatDate, CultureInfo.InvariantCulture) ?? string.Empty,
            SirenCherche, ReferenceCherchee, EnAttenteEnvoi,
            DateDeTravail);

        return new VueCommandesWeb(session, tuiles, Appliques.Texte, RechercheOuverte,
            TraitementCommandes.RechercheAffinee(Appliques), TraitementCommandes.Resumer(Appliques), recherche,
            Message is { } m ? new MessageCw(m.Texte, m.Severite) : null,
            OngletActif.ToString(), etiquettes, OngletActif == TableauCommandes.ATraiter ? VueStatistiques() : null,
            Ordre.Select(VueLigne).ToArray(),
            Selection is { } c ? VuePanneau(c) : null,
            CoordonneesOuvertes && Selection is not null ? VueCoordonnees(Selection) : null,
            Mode, Provenance, SuitAutomate, VuePlafond(), AutomateAllume, TraitementCommandes.Cle(Appliques), SaisieEnCours());
    }

    /// <summary>
    /// Le tableau coupe au plafond de la lecture (LectureCommandesWeb.Plafond), dit a l'ecran : combien sont montrees, sur combien, dans
    /// quel ordre, et que la recherche atteint les autres ; nul quand le tableau est entier.
    /// </summary>
    private string? VuePlafond()
    {
        var montrees = Ordre.Count;
        var total = Onglets.FirstOrDefault(o => o.Tableau == OngletActif).Nombre;
        if (!EnBase || montrees >= total) return null;
        var ordre = OngletActif switch
        {
            TableauCommandes.Validee => "les plus récemment traitées d'abord",
            TableauCommandes.Manuelles => "les plus récemment saisies d'abord",
            _ => "les plus anciennes d'abord",
        };
        return $"{Nombre(montrees)} premières sur {Nombre(total)}, {ordre} : la recherche atteint les autres.";
    }

    private static string Nombre(int n) => n.ToString("N0", CultureInfo.GetCultureInfo("fr-FR"));

    private LigneCw VueLigne(CommandeRecue cmd)
    {
        // La commande ouverte compte sur ce que l'agent a choisi, les autres sur ce
        // qu'elles montreront a l'ouverture.
        var marches = EnCours(cmd) ? MarchesDe(cmd, cmd.Id == Selection?.Id ? ChoixEnCours : ChoixAOuvrir(cmd)) : [];
        var faites = marches.Count(m => m.Faite);
        var (raison, sorte) = RaisonDe(cmd);
        var date = TraitementCommandes.Tableau(cmd) == TableauCommandes.Validee ? cmd.DateTraitement ?? cmd.Date : cmd.Date;
        return new LigneCw(cmd.Id, Rang(cmd), cmd.Id == Selection?.Id, Tiret(DebiteurDe(cmd)),
                           TraitementCommandes.Precisions(cmd),
                           TraitementCommandes.Libelle(cmd.Famille),
                           !EnBase && TraitementCommandes.EstRapprochementDirect(cmd),
                           marches.Length > 0 ? $"{faites}/{marches.Length}" : null,
                           marches.Length > 0 && faites == marches.Length,
                           date == DateTime.MinValue ? "—" : date.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture), Tiret(cmd.Reference),
                           raison, sorte, ValideeParDe(cmd), TraitementCommandes.Libelle(cmd.Etat));
    }

    /// <summary>Le petit texte d'une tuile, sur les commandes de son tableau (criteres appliques) : les rejetees d'« À traiter », les
    /// validees par l'automate de « Validée ».</summary>
    private string DetailTuile(TableauCommandes tableau)
    {
        var comptes = DeLaFamille.Where(g => g.Tableau == tableau).ToList();
        return tableau switch
        {
            TableauCommandes.ATraiter => $"dont {comptes.Where(g => g.Etat == EtatCommande.Rejetee).Sum(g => g.Nombre)} rejetée(s)",
            TableauCommandes.Validee => $"dont {comptes.Where(g => g.Etat == EtatCommande.Validee && g.Reussi == true).Sum(g => g.Nombre)} par l'automate",
            TableauCommandes.Manuelles => "saisies au guichet",
            _ => "en attente d'un complément",
        };
    }

    /// <summary>Validee par l'automate : son dernier passage sur la commande est reussi (Serveur/Socle/EcransMain/AutomateCommandesWeb.cs).</summary>
    private bool ParLAutomate(CommandeRecue c) => c.Etat == EtatCommande.Validee && Passages.GetValueOrDefault(c.Id) is { Reussi: true };

    /// <summary>« Validée par » d'une commande validee : l'automate, ou l'agent que nomme sa demande ; nul hors du tableau « Validée ».</summary>
    private string? ValideeParDe(CommandeRecue c) => TraitementCommandes.Tableau(c) != TableauCommandes.Validee ? null
        : ParLAutomate(c) ? Automate
        : Tiret(c.ValideePar);

    /// <summary>Le nom de l'automate dans la colonne « Validée par ».</summary>
    public const string Automate = "Automate";

    /// <summary>
    /// La raison d'une commande du tableau « À traiter » et sa sorte : rejetee, son motif (« rejet ») ; a traiter, ce que l'automate
    /// en a dit a son dernier passage (« automate »), ou qu'il ne l'a pas encore examinee (« attente ») -- et avant cela, qu'elle est adressee
    /// a un AUTRE GREFFE (« greffe ») : ni l'automate ni l'agent n'y trouveront son dossier. Dans « Mise en attente », le
    /// motif de la mise en attente (« motif »). Nulle ailleurs, et pour une commande a traiter dont le dernier passage est reussi
    /// (validee puis rouverte hors de l'ecran : rien a en dire).
    /// </summary>
    private (string? Texte, string? Sorte) RaisonDe(CommandeRecue c)
    {
        var tableau = TraitementCommandes.Tableau(c);
        if (tableau == TableauCommandes.EnAttente) return (Tiret(c.Motif), "motif");
        if (tableau != TableauCommandes.ATraiter) return (null, null);
        if (c.Etat == EtatCommande.Rejetee) return (TraitementCommandes.RaisonRejet(c), "rejet");
        if (c.AutreGreffe.Length > 0) return (TraitementCommandes.RaisonAutreGreffe(c), "greffe");
        return Passages.GetValueOrDefault(c.Id) switch
        {
            { Reussi: false } p => (TraitementCommandes.CauseAutomate(p.Raison, p.Candidats), "automate"),
            null => (TraitementCommandes.PasEncorePassee, "attente"),
            _ => (null, null),
        };
    }

    /// <summary>
    /// Les statistiques de l'automate sur les commandes recues des criteres (famille, recherche ; les saisies au guichet, qu'il ne
    /// traite pas, a part) : son dernier passage sur chacune -- reussi ou rate --, le taux de reussite, les raisons des ratees classees
    /// par nombre (puis par texte), « Autre greffe » avant toute autre comme dans la liste (<see cref="RaisonDe"/>) ; et les commandes a
    /// traiter qu'il n'a pas encore examinees.
    /// </summary>
    private StatistiquesCw VueStatistiques()
    {
        // Les commandes recues : une saisie au guichet (« Commandes manuelles ») n'est pas confiee a l'automate.
        var recues = DeLaFamille.Where(g => g.Tableau != TableauCommandes.Manuelles).ToList();
        var reussies = recues.Where(g => g.Reussi == true).Sum(g => g.Nombre);
        var ratees = recues.Where(g => g.Reussi == false).Sum(g => g.Nombre);
        var parRaison = recues.Where(g => g.Reussi == false)
            .GroupBy(g => g.AutreGreffe ? TraitementCommandes.AutreGreffe : TraitementCommandes.CauseAutomate(g.Raison, g.Candidats))
            .Select(g => (Texte: g.Key, Nombre: g.Sum(x => x.Nombre))).OrderByDescending(r => r.Nombre).ThenBy(r => r.Texte, StringComparer.Ordinal).ToList();
        var plus = parRaison.Count == 0 ? 1 : parRaison[0].Nombre;
        var raisons = parRaison.Select(r => new RaisonCw(r.Texte, r.Nombre, (int)Math.Round(r.Nombre * 100.0 / plus))).ToArray();
        return new StatistiquesCw(reussies, ratees, reussies + ratees == 0 ? 0 : (int)Math.Round(reussies * 100.0 / (reussies + ratees)), raisons,
                                  recues.Where(g => g.Etat == EtatCommande.ATraiter && g.Reussi is null).Sum(g => g.Nombre));
    }

    private PanneauCw VuePanneau(CommandeRecue c)
    {
        var enveloppe = Membres(c);
        EnveloppeCw? vueEnveloppe = enveloppe.Count > 1 || EnBase && c.EnvoiGroupeEnAttente
            ? new EnveloppeCw(c.Reference,
                enveloppe.Where(x => x.Id != c.Id).Select(mb => new MembreCw(mb.Id,
                    $"{TraitementCommandes.Libelle(mb.Famille)} : {TraitementCommandes.Libelle(mb.Etat)}",
                    TraitementCommandes.IconeEtat(mb.Etat), TraitementCommandes.Libelle(mb.Famille))).ToArray(),
                EnBase ? EtatPli() : TraitementCommandes.EtatEnveloppe(enveloppe),
                EnBase ? commandeDuPli == c.Id && pli?.PeutEnvoyer == true : enveloppe.Any(x => x.EnvoiGroupeEnAttente))
            : null;

        var saisie = c.Etat == EtatCommande.SaisieManuelle && !EnBase
            ? new SaisieCw(c.Famille.ToString(), Familles(), c.Denomination, c.Siren, c.Requerant)
            : null;
        var donnees = c.Etat == EtatCommande.SaisieManuelle
            ? []
            : DonneesRecues(c).Select(d => new ChampCw(d.Libelle, Tiret(d.Valeur))).ToArray();
        var traitee = c.EstTraitee
            ? new TraiteeCw(c.Etat == EtatCommande.Rejetee, c.Motif,
                            EnBase && Rattachements.TryGetValue(c.Id, out var r) && r.Demande.Length > 0 ? r.Demande : c.Reference,
                            Documents(c.Envoyes), RattachementDe(c), FileEditions: EnBase)
            : null;

        // Les zones du detail, selon le groupe du type (le @switch du .razor).
        var enCours = EnCours(c);
        RapprochementCw? rapprochement = null;
        TypesCw? types = null;
        NonOppositionCw? nonOpposition = null;
        CertificatsCw? certificats = null;
        if (enCours)
        {
            switch (TraitementCommandes.Groupe(c.Famille))
            {
                case FamilleCommande.EtatEndettement:
                    rapprochement = VueRapprochement(c, debiteur: true);
                    types = VueTypes(c);
                    break;
                case FamilleCommande.NonOpposition:
                    rapprochement = VueRapprochement(c, debiteur: false);
                    nonOpposition = VueNonOpposition(c);
                    break;
                case FamilleCommande.Faillite:
                    rapprochement = VueRapprochement(c, debiteur: false);
                    certificats = VueCertificats(c);
                    break;
            }
        }

        PiedCw? pied = null;
        EtapeCw[] etapes = [];
        if (enCours)
        {
            var docs = DocumentsEnCours(c);
            ActualiserPieces(c, docs);
            var blocage = BlocageValider(c, docs);
            var marches = Marches(c, ChoixEnCours, docs);
            etapes = marches.Select(m => new EtapeCw(m.Nom, m.Faite, m.Faite ? m.Resume : "", m.Manque)).ToArray();
            // fix-ok: pas un correctif a l'aveugle -- lot 1 du plan-d8defb72 (trois retouches de ce fichier : deux commentaires, cette
            // ligne). Cause mesuree : en base, « Confirmer le rejet » restait grise sans motif, la ou NéoRIG l'ouvre et repond par
            // MotifRejetRequis (CommandesWebViewModel.cs:3042) ; la regle est EcranCommandesWebBase.cs, ConfirmationFermee.
            var bande = BandeOuverte is { } b
                ? new BandeCw(b == ActionCommande.Rejeter, MotifSaisi,
                              ConfirmationFermee(c, b), TraitementCommandes.LongueurMaxMotif)
                : null;
            pied = new PiedCw(bande, TraitementCommandes.BarreEdition(docs), Documents(docs),
                              TraitementCommandes.Refus(c, ActionCommande.MettreEnAttente, "") is not null, blocage,
                              blocage is null ? "" : $"{marches.Count(m => m.Faite)} / {marches.Length}", VueEditions(c, docs),
                              SortieDe(c, blocage, marches[0], rapprochement?.Debiteur ?? false));
        }

        return new PanneauCw(c.Id, TraitementCommandes.Titre(c), Rang(c), TraitementCommandes.Libelle(c.Famille),
            c.Etat != EtatCommande.ATraiter ? new EtatCw(TraitementCommandes.IconeEtat(c.Etat), TraitementCommandes.Libelle(c.Etat)) : null,
            Tiret(DebiteurDe(c)), TraitementCommandes.LigneReference(c), TraitementCommandes.FormaterSiren(c.Siren), vueEnveloppe, saisie, donnees, traitee,
            enCours && c.Etat == EtatCommande.EnAttente && c.Motif.Length > 0 ? c.Motif : null,
            rapprochement, types, nonOpposition, certificats, pied, etapes, ChoixDeplie, VueGuichet(c),
            c.Etat == EtatCommande.ATraiter ? RaisonDe(c).Texte : null, ConsigneDe(c), VueDecision(c), Passages.GetValueOrDefault(c.Id)?.Reussi);
    }

    /// <summary>La consigne d'une commande a traiter que l'automate a ratee : ce qui manquait a son dernier passage, mot pour mot, quand il
    /// dit plus que sa cause (un refus du serveur est deja sa propre cause) ; nulle sinon.</summary>
    private string? ConsigneDe(CommandeRecue c)
        => Passages.GetValueOrDefault(c.Id) is { Reussi: false } p && TraitementCommandes.CauseAutomate(p.Raison, p.Candidats) != p.Raison
            ? p.Raison : null;

    private Marche[] MarchesDe(CommandeRecue c, ChoixCommande choix) => Marches(c, choix, DocumentsEnCours(c, choix));

    /// <summary>Ce que lisait le RenderFragment ZoneRapprochement du .razor.</summary>
    private RapprochementCw VueRapprochement(CommandeRecue c, bool debiteur)
    {
        var retenue = Entite(c.CibleRetenue);
        var entites = Resultat.Entites;
        var affichees = entites.Select(e => (Entite: e, Lignes: LignesDe(e))).ToList();

        RetenueCw? vueRetenue = null;
        if (retenue is not null)
        {
            // Le dossier retenu en UNE ligne (maquette « Boite de tri ») : son
            // n° de gestion, son nom, la pastille, et l'adresse du siege.
            var siege = TraitementCommandes.LignesVisibles(retenue, false, false).FirstOrDefault();
            vueRetenue = new RetenueCw(retenue.Gestion.Length > 0 ? retenue.Gestion : "NI", retenue.Designation,
                retenue.Radie,
                (siege is null ? "" : $"{siege.Nature} · {siege.Adresse} · ") + TraitementCommandes.ResumeEntite(retenue),
                TraitementCommandes.Ecarts(c, retenue).ToArray());
        }

        // CHAQUE dossier trouve se compare a la commande (son verdict « Aucun
        // écart avec la commande » ou ses ≠), debiteur comme dossier concerne.
        var distinctions = Distinctions(c, affichees);
        EntiteCw Vue(EntiteRapprochee e, List<LigneEntite> lignes, string[] champs, bool[] adresses) =>
            new(e.Cle, e.NonInscrit, e.Gestion, e.Designation, TraitementCommandes.FormaterSiren(e.Siren),
                e.Type, e.Radie, e.Cle == c.CibleRetenue,
                lignes.Select((l, k) => new LigneEntiteCw(l.Nature, l.Adresse, l.NbInscriptions, adresses[k])).ToArray(),
                TraitementCommandes.Ecarts(c, e).ToArray(), e.Lignes.Count, e.NbInscriptions,
                TraitementCommandes.SirenConcorde(c, e), TraitementCommandes.RaisonConcorde(c, e),
                TraitementCommandes.GestionConcorde(c, e), champs);
        var vueEntites = affichees.Select((a, i) => Vue(a.Entite, a.Lignes, distinctions[i].Champs, distinctions[i].Adresses)).ToArray();
        // Le dossier compare : un dossier trouve garde ce qui le distingue ; un dossier propose n'a pas de jumeau a departager.
        List<LigneEntite> LignesDe(EntiteRapprochee e) => debiteur ? TraitementCommandes.LignesVisibles(e, TousDebiteurs, TousEtablissements) : e.Lignes.ToList();
        EntiteCw VueDe(EntiteRapprochee e)
        {
            if (vueEntites.FirstOrDefault(v => v.Cle == e.Cle) is { } trouvee) return trouvee;
            var lignes = LignesDe(e);
            return Vue(e, lignes, [], new bool[lignes.Count]);
        }
        // L'encart « Que faire ? » dit deja que rien ne correspond et ou creer le non-inscrit : la phrase de la recherche qui le redit
        // n'entre pas dans la vue (doublon, conv-2765). Ses autres reponses restent -- champs vides, SIREN mal tape -- : taire toute la
        // ligne rendait muet « Rechercher » sous l'encart (objection du juge final du plan-0bad6f9f).
        var rienNeCorrespond = SansDossierConnu(c);
        var message = PannePropositions ?? Resultat.Message;
        return new RapprochementCw(debiteur, c.Famille == FamilleCommande.Faillite, retenue is not null,
            RapprochementDeplie, c.EstTraitee, vueRetenue, RechSiren, RechRaison, TousDebiteurs, TousEtablissements,
            rienNeCorrespond && message == TraitementCommandes.AucunNeCorrespond ? null : message, vueEntites,
            entites.Count > 0 ? TraitementCommandes.ResumeRapprochement(entites, affichees.Sum(a => a.Lignes.Count)) : "",
            Tiret(TraitementCommandes.FormaterSiren(c.Siren)), Tiret(c.Denomination), Tiret(c.NumeroGestion.Trim()),
            RechercheRapprochementOuverte, VueFace(c, VueDe), VuePropositions(c), TexteDossier, Pourquoi(c), rienNeCorrespond, VueCreation(c));
    }

    /// <summary>Les champs d'identite d'un dossier, sous la forme qui sert a les comparer.</summary>
    private static readonly (string Cle, Func<EntiteRapprochee, string> Valeur)[] ChampsIdentite =
    [
        ("gestion", e => TraitementCommandes.Normaliser(e.Gestion)),
        ("siren", e => TraitementCommandes.Chiffres(e.Siren)),
        ("raison", e => TraitementCommandes.Normaliser(e.Designation)),
    ];

    /// <summary>
    /// Ce qui departage chaque dossier trouve, quand ils sont plusieurs et
    /// concordent TOUS avec la commande : leur verdict, « Aucun écart avec la
    /// commande », ne les distingue plus. Pour chacun : les champs d'identite dont
    /// un autre dossier n'a pas la meme valeur (plus « adresse » si l'une de ses
    /// adresses montrees manque a un autre), et, par adresse montree, si elle le
    /// distingue. Rien a departager sinon (un seul dossier, ou un ecart).
    /// </summary>
    private static (string[] Champs, bool[] Adresses)[] Distinctions(CommandeRecue c,
        List<(EntiteRapprochee Entite, List<LigneEntite> Lignes)> affichees)
    {
        if (affichees.Count < 2 || affichees.Any(a => TraitementCommandes.Ecarts(c, a.Entite).Count > 0))
            return affichees.Select(a => (Array.Empty<string>(), new bool[a.Lignes.Count])).ToArray();

        static string Adresse(LigneEntite l) => TraitementCommandes.Normaliser($"{l.Nature} {l.Adresse}");
        return affichees.Select((a, i) =>
        {
            var autres = affichees.Where((_, j) => j != i).ToList();
            var adresses = a.Lignes
                .Select(l => autres.Any(o => o.Lignes.All(ol => Adresse(ol) != Adresse(l))))
                .ToArray();
            var champs = ChampsIdentite
                .Where(f => autres.Any(o => f.Valeur(o.Entite) != f.Valeur(a.Entite)))
                .Select(f => f.Cle);
            return ((adresses.Any(x => x) ? champs.Append("adresse") : champs).ToArray(), adresses);
        }).ToArray();
    }

    /// <summary>Ce que lisait le RenderFragment ZoneTypes (et CaseCochable) du .razor.</summary>
    private TypesCw? VueTypes(CommandeRecue c)
    {
        var cases = TraitementCommandes.CasesCommandees(c);
        var dt = DateDeTravail;
        var items = new List<ItemTypeCw>();
        foreach (var k in cases)
        {
            if (k.EstRegroupement)
            {
                items.Add(new ItemTypeCw(true, k.Code, k.Libelle, false, false));
                foreach (var enfant in k.Enfants)
                    items.Add(new ItemTypeCw(false, enfant.Code, enfant.Libelle, true, TypesCoches.Contains(enfant.Code)));
            }
            else
            {
                items.Add(new ItemTypeCw(false, k.Code, k.Libelle, false, TypesCoches.Contains(k.Code)));
            }
        }
        return new TypesCw(dt, TousTypesCoches(cases), items.ToArray(), QuantiteInscriptions,
                           TypesSansCase.TryGetValue(c.Id, out var sansCase) ? $"Types reçus sans case correspondante : {string.Join(", ", sansCase)}" : null);
    }

    /// <summary>Ce que lisait le RenderFragment ZoneNonOpposition du .razor.</summary>
    private NonOppositionCw VueNonOpposition(CommandeRecue c)
    {
        var sansControle = SousTypes.Count == 0 ? SansTypeCoche : EnBase
            ? decision?.Refus ?? (Entite(c.CibleRetenue) is null ? EscalierCommande.DossierNonRetenu : SansControleDelivrance) : null;
        var controle = sansControle is null ? TraitementCommandes.ControlerNonOpposition(c) : null;
        if (decision is { Seuil: { } seuil } d)
        {
            sansControle = null;
            controle = new(d.Refus is not null ? IssueDelivrance.Rejet : d.Reserve is not null ? IssueDelivrance.Reserve : IssueDelivrance.Delivrance,
                d.DerniereFormalite, d.Jours, d.Refus ?? d.Reserve, seuil);
        }
        var sousTypes = Enum.GetValues<SousTypeCno>().Select(st => new SousTypeCw(st.ToString(), TraitementCommandes.Libelle(st),
            st == SousTypeCno.InjonctionDePayer, SousTypes.Contains(st))).ToArray();
        var vueControle = controle is null ? null : new ControleCw(
            controle.DerniereFormalite?.ToString("dd/MM/yyyy") ?? "—", TraitementCommandes.Delai(controle),
            controle.Seuil, controle.Issue.ToString(), controle.Motif);
        return new NonOppositionCw(sousTypes, QuantiteCno, !CertificatDOpposition, CertificatDOpposition, vueControle, sansControle,
                                   c.TypeProduit.Trim(), TraitementCommandes.SousTypeDuProduit(c.TypeProduit)?.ToString());
    }

    /// <summary>Ce que lisait le RenderFragment ZoneCertificats du .razor.</summary>
    private CertificatsCw VueCertificats(CommandeRecue c)
    {
        if (SurCertificat(c))
        {
            var offres = Enum.GetValues<CertificatFaillite>().Select(cert =>
            {
                var ferme = cert != CertificatFaillite.NonFaillite && decision is { CertificatsRcsActifs: false };
                return new CertificatCw(cert.ToString(), TraitementCommandes.Libelle(cert), Certificats[cert],
                    !ferme || Certificats[cert] > 0, ferme, ferme ? "Désactivé pour ce greffe" : null);
            }).ToArray();
            return new CertificatsCw(decision?.DateTravail.ToString("dd/MM/yyyy") ?? DateDeTravail, offres,
                decision?.FaillitePossible == true || CertificatDeFaillite, CertificatDeFaillite);
        }
        var cible = Entite(c.CibleRetenue);
        var motifNonFaillite = cible is null ? null : TraitementCommandes.MotifBlocage(CertificatFaillite.NonFaillite, cible);
        var lignes = Enum.GetValues<CertificatFaillite>().Select(cert =>
        {
            var motif = cible is null ? null : TraitementCommandes.MotifBlocage(cert, cible);
            var substitue = cert == CertificatFaillite.NonFaillite && CertificatDeFaillite;
            return new CertificatCw(cert.ToString(), TraitementCommandes.Libelle(cert), Certificats[cert],
                                    motif is null, motif is not null && !substitue, motif);
        }).ToArray();
        return new CertificatsCw(DateDeTravail, lignes,
                                 TraitementCommandes.OuvreLaBasculeFaillite(motifNonFaillite), CertificatDeFaillite);
    }

    private CoordonneesCw VueCoordonnees(CommandeRecue selection)
    {
        var champs = ChampsAdresse.Select(ch => new ChampAdresseCw(ch.Cle, ch.Libelle, ch.Large, Adresse[ch.Cle])).ToArray();
        if (adresseLue is { } fiche) return VueAdresse(fiche, champs);
        var lignes = LignesEnveloppe();
        return new CoordonneesCw(selection.EstTraitee, champs,
            lignes.ToArray(),
            TraitementCommandes.ControlerAdresse(lignes, Adresse["Pays"]).ToArray(),
            selection.AdresseCorrigee.Length > 0);
    }
}
