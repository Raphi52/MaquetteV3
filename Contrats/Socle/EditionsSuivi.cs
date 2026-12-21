namespace RigV3.Contrats.Socle;

// LE SUIVI DES DOCUMENTS PRODUITS (plan « Reconstruction de RIG -- phase 3 », lot 12, 20/12/2026, fil chef conv-892) : SED-003 suivre, reediter,
// supprimer ou restaurer un document deja produit ; SED-013 afficher un document produit (un PDF ou une image) et en faire pivoter les pages.
// Le serveur : Serveur/Socle/Editions/Suivi (ModuleSuiviEditions.cs) ; l'ecran « Documents produits » (PROC_DOCUMENTS_PRODUITS, ecran NEUF de
// la V3) l'appelle par son pont (Pont/EcranDocumentsProduits.cs, web/src/ecrans/EcranDocumentsProduits.tsx). Le document s'ouvre par la route
// du document produit (RoutesEcransGeneres.DocumentEdition). Mode d'emploi : docs/reconstruction/editions-suivi.md.
//
// SOURCES V2 (D:\RigApplication\Source) : RIG\EXE\Accueil\PROC_PoolEdition (« File des éditions » : PoolEdition.cs, la recherche, supprimer et
// restaurer ; PoolEditionProprietes.cs, la reprise d'une edition) ; Outils\AmiDLL\AmiDocumentViewer (la visionneuse, Rotate) et
// RIG\DLL\Processus\PROC_PDF_WRITER\OPE_ROTATION.cs (90°, -90°, 180° sur les pages choisies, ecrits dans le PDF).

/// <summary>Les adresses du suivi des documents produits, dans la base V3 du greffe <c>{greffe}</c> (403 : agent non admis, inconnu de la
/// base du greffe ou sans la fonction <see cref="Fonction"/>).</summary>
public static class RoutesEditionsSuivi
{
    /// <summary>GET <c>?numero=&amp;libelle=&amp;destinataire=&amp;du=aaaa-mm-jj&amp;au=aaaa-mm-jj&amp;mes=true&amp;supprimees=true</c> ->
    /// <see cref="DocumentsProduits"/> : les editions dont le document est produit, les plus recentes d'abord, et les supprimees si demande.</summary>
    public const string Liste = "/socle/greffes/{greffe}/editions/suivi";

    /// <summary>POST <see cref="ReeditionDocument"/> -> ResultatGeste (RigV3.Contrats.EcransGeneres) dont Ids = [la reedition] et Editions = son
    /// document s'il est produit (422 : le refus, rien d'ecrit).</summary>
    public const string Reediter = "/socle/greffes/{greffe}/editions/suivi/reediter";

    /// <summary>POST <see cref="DocumentSuivi"/> -> ResultatGeste : l'edition supprimee, sa copie dans v2.DEMANDE_EDITION_SUPPRIMEE (422 : le
    /// motif de RIG v2, rien d'ecrit).</summary>
    public const string Supprimer = "/socle/greffes/{greffe}/editions/suivi/supprimer";

    /// <summary>POST <see cref="DocumentSuivi"/> (l'identifiant de l'edition supprimee) -> ResultatGeste dont Ids = [l'edition restauree].</summary>
    public const string Restaurer = "/socle/greffes/{greffe}/editions/suivi/restaurer";

    /// <summary>POST <see cref="RotationPage"/> -> ResultatGeste : la page pivotee, ecrite dans le PDF du document (GED_RIG).</summary>
    public const string Pivoter = "/socle/greffes/{greffe}/editions/suivi/pivoter";

    /// <summary>La fonction de RIG v2 qui ouvre la « File des éditions » : POOL_EDIT (RigConsoleAccueil.PROC_POOL_EDIT,
    /// RIG\EXE\Accueil\RigClientAccueil\RigConsoleAccueil.cs:35), celle de la production des documents (<see cref="RoutesEditions.Fonction"/>).</summary>
    public const string Fonction = RoutesEditions.Fonction;

    /// <summary>Au plus autant de documents par lecture (celui des ecrans faits main).</summary>
    public const int Plafond = 500;

    /// <summary>L'adresse <paramref name="route"/> pour le greffe <paramref name="greffe"/>.</summary>
    public static string Pour(string route, string greffe) => route.Replace("{greffe}", Uri.EscapeDataString(greffe));
}

/// <summary>Les modes de reprise d'une edition, les boutons de PoolEditionProprietes de RIG v2 (rbtnSimpleReemission, rbtnRegenerationDocument,
/// rbtnRegenerationDonnees).</summary>
public static class ModesReedition
{
    /// <summary>« Simple réémission » : la copie de l'edition et de son document, sans le refaire.</summary>
    public const string Simple = "simple";

    /// <summary>« Régénération du document » : le document refait par le moteur commun depuis les memes donnees (le meme flux).</summary>
    public const string Document = "document";

    /// <summary>« Régénération des données » : les donnees relues dans la base, puis le document refait par le moteur commun.</summary>
    public const string Donnees = "donnees";

    public static readonly string[] Tous = [Simple, Document, Donnees];
}

/// <summary>Ce que l'agent cherche (la « File des éditions » de RIG v2, PoolEdition._GetCriteresRecherche) : un numero de demande, de dossier ou
/// d'edition, un libelle, un destinataire (designation ou courriel), la date de creation, ses seules editions, et les supprimees.</summary>
public sealed record CriteresSuivi(string? Numero, string? Libelle, string? Destinataire, DateOnly? Du, DateOnly? Au, bool MesEditions, bool AvecSupprimees);

/// <summary>Un document produit (une ligne de v2.DEMANDE_EDITION qui a son document, ou une edition supprimee).</summary>
/// <param name="IdEdition">DMNED_ID_DMNED (d'une supprimee : celui qu'elle avait, DMNES_ID_DMNED).</param>
/// <param name="Phase">La phase de RIG v2 (E, P, G...) ; <paramref name="Etat"/> la dit en mots.</param>
/// <param name="Reedition">« Originale », « Réédition », suivie de « Rééditée » quand une autre la reedite (PoolEdition.cs:1507-1514).</param>
/// <param name="Type">« application/pdf », « image/png »... : ce que la visionneuse ouvre ; vide quand le format ne s'affiche pas (un .doc).</param>
/// <param name="MotifNonSupprimable">Le refus de RIG v2 au mot pres ; null : elle se supprime (une supprimee : null, elle se restaure).</param>
/// <param name="Courriel">L'envoi du document par courriel et ses gestes (SED-008, lot 14 : Contrats/Socle/EnvoiDocuments.cs) ; null pour une
/// supprimee.</param>
public sealed record DocumentProduit(int IdEdition, string Demande, string Libelle, string Destinataire, string Phase, string Etat, DateTime? Creee,
                                     DateTime? Emise, string Utilisateur, string Reedition, int? IdReeditee, int? IdReeditrice, int? Pages, string Type,
                                     bool Supprimee, string? AuteurSuppression, DateTime? DateSuppression, string? MotifNonSupprimable,
                                     CourrielDuDocument? Courriel = null);

/// <summary>La lecture : au plus <see cref="RoutesEditionsSuivi.Plafond"/> documents ; <paramref name="Total"/> ceux qui repondent.</summary>
public sealed record DocumentsProduits(DocumentProduit[] Documents, int Total);

/// <summary>Reediter l'edition <paramref name="Id"/> selon <paramref name="Mode"/> (<see cref="ModesReedition"/>) ; <paramref name="Remplacer"/> :
/// supprimer l'ancienne (« Voulez-vous supprimer l'ancienne édition ? », PoolEditionProprietes.cs:250).</summary>
public sealed record ReeditionDocument(int Id, string? Mode, bool Remplacer);

/// <summary>L'edition a supprimer, ou l'edition supprimee a restaurer.</summary>
public sealed record DocumentSuivi(int Id);

/// <summary>Pivoter la page <paramref name="Page"/> (a partir de 1) du document de l'edition <paramref name="Id"/> de <paramref name="Angle"/>
/// degres : 90 (sens horaire), -90 (anti-horaire) ou 180, les trois boutons d'OPE_ROTATION.</summary>
public sealed record RotationPage(int Id, int Page, int Angle);
