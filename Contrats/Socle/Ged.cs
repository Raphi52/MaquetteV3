namespace RigV3.Contrats.Socle;

// LA GED DU GREFFE (plan « Reconstruction de RIG -- phase 3 », lot 15, 21/12/2026, fil chef conv-892) : SED-009 ranger chaque document produit
// ou recu dans la GED du greffe et le retrouver ; SED-010 classer, lier et diffuser les documents d'une affaire judiciaire ; SED-011 controler
// que les documents ranges sont presents et lisibles. La GED vit dans la base V3 du greffe : le fichier dans v2.GED_RIG (l'archive ZIP de RIG
// v2, que le moteur commun du lot 1 ecrit deja), son rangement dans sed.DocumentGed (l'affaire, l'origine, l'empreinte), son classement
// judiciaire dans v2.VIDIGED_INDEX / VIDIGED_DJ / VIDIGED_HISTO (les tables de RIG v2, reprises telles quelles). Le serveur :
// Serveur/Socle/Ged (ModuleGed.cs) ; les ecrans : « GED judiciaire » (Pont/EcranGedJud.cs) et « Contrôle des scans »
// (Pont/EcranControleVidiged.cs). Mode d'emploi : docs/reconstruction/editions-ged.md.

/// <summary>Les adresses de la GED du greffe <c>{greffe}</c> (403 : agent non admis, inconnu de la base du greffe, ou sans la fonction de
/// RIG v2 du geste). Un geste rend un ResultatGeste (RigV3.Contrats.EcransGeneres) ; 422 : le refus, rien d'ecrit.</summary>
public static class RoutesGed
{
    /// <summary>GET <c>?type=&amp;id=&amp;affaire=&amp;reference=&amp;source=&amp;numero=</c> -> <see cref="DocumentsGed"/> : les documents ranges
    /// d'une affaire (type et id de son entite, ou son numero), d'une source (la table et la ligne qui le referencent) ou d'un numero.</summary>
    public const string Documents = "/socle/greffes/{greffe}/ged/documents";

    /// <summary>GET -> <see cref="FichierGedLu"/> : le fichier du document <c>{numero}</c>, ou pourquoi il ne s'ouvre pas.</summary>
    public const string Fichier = "/socle/greffes/{greffe}/ged/documents/{numero}/fichier";

    /// <summary>POST <see cref="DepotDocumentGed"/> : ranger un document RECU pour une affaire (fonction <see cref="FonctionDeposer"/>).</summary>
    public const string Deposer = "/socle/greffes/{greffe}/ged/depots";

    /// <summary>GET -> <see cref="DecisionsDuDocument"/> : les decisions judiciaires auxquelles le document <c>{numero}</c> peut etre lie, et
    /// celles auxquelles il l'est.</summary>
    public const string Decisions = "/socle/greffes/{greffe}/ged/documents/{numero}/decisions";

    /// <summary>POST <see cref="LiensDocumentGed"/> : lier le document aux decisions choisies, dans leur ordre (fonction <see cref="FonctionLier"/>).</summary>
    public const string Lier = "/socle/greffes/{greffe}/ged/liens";

    /// <summary>POST <see cref="DiffusionGed"/> : diffuser des documents par courriel (fonction <see cref="FonctionDiffuser"/>).</summary>
    public const string Diffuser = "/socle/greffes/{greffe}/ged/diffusions";

    /// <summary>GET <c>?documents=a;b</c> -> <see cref="DestinataireProposeGed"/>[] : les destinataires que la diffusion propose pour les affaires de ces
    /// documents (OPE_GED_EDITION.DoChargerDonnees de RIG v2), les listes de diffusion de l'agent, puis tous les mandataires et juges du greffe.</summary>
    public const string Destinataires = "/socle/greffes/{greffe}/ged/destinataires";

    /// <summary>GET -> <see cref="ModeleCourrielGed"/>[] : les modeles de courriel du greffe que la diffusion propose (soc.ModeleMessage).</summary>
    public const string Modeles = "/socle/greffes/{greffe}/ged/modeles";

    /// <summary>GET -> <see cref="CopieConformeGed"/>[] : les types de copie conforme que la diffusion propose.</summary>
    public const string CopiesConformes = "/socle/greffes/{greffe}/ged/copies-conformes";

    /// <summary>GET -> <see cref="ControleGedLu"/> (le dernier controle et ses anomalies) ; POST <see cref="DemandeControleGed"/> : controler
    /// (fonction <see cref="FonctionControle"/>).</summary>
    public const string Controle = "/socle/greffes/{greffe}/ged/controle";

    /// <summary>POST <see cref="DemandeRepriseGed"/> : ranger dans la GED du greffe les documents que RIG v2 y a laisses (fonction
    /// <see cref="FonctionControle"/>).</summary>
    public const string Reprise = "/socle/greffes/{greffe}/ged/reprise";

    /// <summary>« Modifier le document » de RIG v2 en mode ajout (PROC_GED_MODIF, MetierCodeProcessus = « GEDMOD »,
    /// PROC_GED_MODIF.Designer.cs:45).</summary>
    public const string FonctionDeposer = "GEDMOD";

    /// <summary>« Lier à une décision » (PROC_GED_LIER_DJ.Designer.cs:41).</summary>
    public const string FonctionLier = "GED_LIER_DJ";

    /// <summary>« Envoyer par e-mail » de la GED judiciaire (PROC_GEDJUD_EDITION.Designer.cs:46).</summary>
    public const string FonctionDiffuser = "GEDJUD_EDITION";

    /// <summary>La GED judiciaire, d'ou RIG v2 ouvre « Envoyer par e-mail », « Lier à une décision » et « Insérer un document » : elle suffit pour les trois.</summary>
    public const string FonctionGedJudiciaire = "GEDJUD";

    /// <summary>« Contrôle des scans » (PROC_CONTROLE_VIDIGED_PROC.Designer.cs:42).</summary>
    public const string FonctionControle = "PROC_CONTROLE_VIDIGED";

    /// <summary>Au plus autant de documents par lecture (celui des ecrans faits main).</summary>
    public const int Plafond = 500;

    /// <summary>L'adresse <paramref name="route"/> pour le greffe <paramref name="greffe"/> et le document <paramref name="numero"/>.</summary>
    public static string Pour(string route, string greffe, string? numero = null)
    {
        var adresse = route.Replace("{greffe}", Uri.EscapeDataString(greffe), StringComparison.Ordinal);
        return numero is null ? adresse : adresse.Replace("{numero}", Uri.EscapeDataString(numero), StringComparison.Ordinal);
    }
}

/// <summary>Les types d'entite d'une affaire (VGIDX_TYPE_ENTITE de RIG v2, enumEntite d'OPE_RECHERCHE_DOC.cs:26), plus le dossier RCS.</summary>
public static class EntitesGed
{
    public const string Instance = "INSTANCE";
    public const string ProcedureCollective = "PROCEDURE_COLLECTIVE";
    public const string Prevention = "PREVENTION";
    public const string Mesure = "MESURE";
    public const string Audience = "AUDIENCE";
    public const string DossierRcs = "DOSSIER_RCS";

    /// <summary>Les entites d'une affaire JUDICIAIRE : leurs documents sont classes dans la GED judiciaire (VIDIGED_INDEX).</summary>
    public static readonly string[] Judiciaires = [Instance, ProcedureCollective, Prevention, Mesure, Audience];

    public static readonly string[] Toutes = [.. Judiciaires, DossierRcs];
}

/// <summary>D'ou vient un document range : produit par le moteur commun, recu (depose), ou repris de RIG v2.</summary>
public static class OriginesGed
{
    public const string Produit = "PRODUIT";
    public const string Recu = "RECU";
    public const string Repris = "REPRIS";
}

/// <summary>Un document range dans la GED du greffe.</summary>
/// <param name="Numero">Son numero de document (GDRG_NUM_DOCUMENT de v2.GED_RIG, un GUID comme RIG v2).</param>
/// <param name="Reference">La table et la colonne qui le referencent (« DEMANDE_EDITION.DMNED_NUM_DOCUMENT_EDITION »), comme GDRG_REFERENCE.</param>
/// <param name="IdSource">La ligne qui le reference (l'edition, l'index judiciaire...).</param>
/// <param name="Affaire">Le numero de l'affaire (role, PC, prevention, mesure, numero de gestion) ; vide s'il ne se lit pas.</param>
/// <param name="DansVidiged">Son fichier est encore dans VidiGED (repris de RIG v2 sans son contenu) : il ne s'ouvre pas.</param>
/// <param name="Nature">La nature de la GED judiciaire (libelle de VIDIGED_PARAMETRAGE) ; vide hors judiciaire.</param>
public sealed record DocumentGed(int Id, string Numero, string Libelle, string Extension, int? Pages, int? Taille, string Origine,
                                 string? Reference, int? IdSource, string? TypeEntite, int? IdEntite, string Affaire, DateTime Date,
                                 DateTime RangeLe, string RangePar, bool DansVidiged, string Nature, string Etat);

/// <summary>Les documents trouves (au plus <see cref="RoutesGed.Plafond"/>), les plus recents d'abord.</summary>
public sealed record DocumentsGed(DocumentGed[] Documents, int Total);

/// <summary>Le fichier d'un document : <paramref name="Contenu"/> (le fichier, pas l'archive) et son type MIME ; sans contenu, le motif.</summary>
public sealed record FichierGedLu(string Nom, string? Type, byte[]? Contenu, int Pages, string? Motif = null);

/// <summary>Ranger un document recu pour l'affaire (<paramref name="TypeEntite"/>, <paramref name="IdEntite"/>) : <paramref name="Contenu"/>
/// est le fichier, <paramref name="Nom"/> son nom (son extension dit son type). <paramref name="Nature"/> : le code NATURE_DOC de la GED
/// judiciaire (vide : celle par defaut du greffe).</summary>
public sealed record DepotDocumentGed(string TypeEntite, int IdEntite, string Nom, byte[] Contenu, string? Libelle = null, string? Nature = null);

/// <summary>Une decision judiciaire (v2.DECISION_JUDICIAIRE) d'une instance de l'affaire du document.</summary>
/// <param name="Ordre">Son rang parmi les decisions liees (VGDDJ_NUM_ORDRE) ; null si le document n'y est pas lie.</param>
public sealed record DecisionGed(int Id, int IdInstance, string Role, string Libelle, DateTime? Date, int? Ordre);

/// <summary>Les decisions liables du document et son affaire ; <paramref name="Motif"/> : pourquoi il ne se lie pas (aucune decision...).</summary>
public sealed record DecisionsDuDocument(string Numero, string Libelle, DecisionGed[] Decisions, string? Motif);

/// <summary>Le document <paramref name="Numero"/> lie aux decisions <paramref name="Decisions"/>, dans cet ordre (une liste vide delie tout).</summary>
public sealed record LiensDocumentGed(string Numero, int[] Decisions);

/// <summary>Un destinataire d'une diffusion : sa designation et son adresse de courriel.</summary>
public sealed record DestinataireGed(string Designation, string Adresse);

/// <summary>Un destinataire propose : le groupe ou RIG v2 le range (<see cref="GroupesDestinatairesGed"/>), sa designation, son adresse.</summary>
public sealed record DestinataireProposeGed(string Groupe, string Designation, string Adresse);

/// <summary>Les groupes de destinataires de la diffusion, dans l'ordre de l'ecran de RIG v2 (ses deux cases « ajouter tous les ... » ferment la liste).</summary>
public static class GroupesDestinatairesGed
{
    public const string Affaire = "Affaire";
    public const string Listes = "Listes de diffusion";
    public const string Mandataires = "Mandataires du greffe";
    public const string Juges = "Juges du greffe";
}

/// <summary>Diffuser les documents <paramref name="Documents"/> (numeros) par courriel aux <paramref name="Destinataires"/>, avec cet objet et ce
/// texte (« Envoyer par e-mail » de RIG v2) ; <paramref name="Modele"/> : le modele de courriel (EMAIL_MODEL, soc.ModeleMessage.Type), qui donne
/// l'expediteur, la copie, et l'objet et le texte laisses vides ; <paramref name="CopieConforme"/> : le type de copie conforme dont le tampon
/// revet les documents (<see cref="CopieConformeGed.Valeur"/>), null pour les envoyer tels quels.</summary>
public sealed record DiffusionGed(string[] Documents, DestinataireGed[] Destinataires, string Objet, string Texte, string? Modele = null, string? CopieConforme = null);

/// <summary>Un type de copie conforme du greffe (VIDIGED_PARAMETRAGE_COPIE_CONFORME) ; <paramref name="ParDefaut"/> : propose d'emblee.</summary>
public sealed record CopieConformeGed(string Valeur, string Libelle, bool ParDefaut);

/// <summary>Un modele de courriel que la diffusion propose : son code, son libelle, son objet et son texte (ult_cbb_modele_mail de RIG v2 :
/// choisi, il remplit l'objet et le texte, OPE_GED_EDITION.cs:399-432).</summary>
public sealed record ModeleCourrielGed(string Type, string Libelle, string Sujet, string Corps);

/// <summary>Controler le stockage : <paramref name="Reprendre"/> = « Reprendre de zéro » (depuis le premier document), sinon « Poursuivre »
/// apres le dernier document controle ; au plus <paramref name="Plafond"/> documents.</summary>
public sealed record DemandeControleGed(bool Reprendre = false, int Plafond = 2000);

/// <summary>La reprise de la GED de RIG v2 : au plus <paramref name="Plafond"/> documents par appel.</summary>
public sealed record DemandeRepriseGed(int Plafond = 10000);

/// <summary>Les natures d'anomalie d'un controle du stockage.</summary>
public static class AnomaliesGed
{
    /// <summary>La base n'a pas le fichier (aucune ligne GED_RIG, ou une ligne sans fichier).</summary>
    public const string Absent = "ABSENT";
    /// <summary>Le fichier ne se lit pas : archive illisible, ou contenu qui n'est pas du type annonce.</summary>
    public const string Illisible = "ILLISIBLE";
    /// <summary>Le fichier a change depuis son rangement (son empreinte SHA-256 n'est plus la meme).</summary>
    public const string Altere = "ALTERE";
    /// <summary>Repris de RIG v2, son fichier est encore dans VidiGED : a reprendre.</summary>
    public const string Vidiged = "VIDIGED";
}

/// <summary>Une anomalie d'un controle : le document, sa nature et le detail.</summary>
public sealed record AnomalieGed(int IdDocument, string Numero, string Libelle, string Nature, string Detail);

/// <summary>Un controle du stockage : quand, par qui, combien de documents lus, presents, lisibles, le dernier controle (« Poursuivre »
/// reprend apres lui), s'il reste des documents a controler, et ses anomalies. <paramref name="Id"/> 0 : aucun controle encore.</summary>
public sealed record ControleGedLu(int Id, DateTime? Le, string Par, int Documents, int Presents, int Lisibles, int DernierDocument, bool Reste,
                                   int DocumentsRanges, AnomalieGed[] Anomalies);
