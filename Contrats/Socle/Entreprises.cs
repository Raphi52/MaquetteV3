namespace RigV3.Contrats.Socle;

/// <summary>
/// TRA-015 (plan « Reconstruction de RIG — phase 3 », lot 10) : RAPPROCHER deux entreprises, DISSOCIER une entreprise, CORRIGER une
/// entreprise. Les trois processus de RIG v2 : RCS_RAPP « Rapprocher un dossier RCS à une entreprise » (« rapprochement de deux
/// entreprises », ULT_1RAPPROCHE.cls), RCS_DISS « Dissociation d'entreprise » (ULT_9PRE_DISS.cls, ULT_9DISS.cls) et XENTREP
/// « Correction d'une entreprise » (ULT_XENTREP.cls). Chaque route porte le code du greffe, <c>{greffe}</c> : l'entreprise est celle de
/// la base V3 de CE greffe (rcs.Personne sous son nom courant, rcs.Identite ; ses dossiers, rcs.Dossier). Toutes exigent un agent admis ; les gestes exigent EN PLUS la
/// fonction de RIG v2 du processus (<see cref="FonctionRapprocher"/>, <see cref="FonctionDissocier"/>, <see cref="FonctionCorriger"/>) :
/// 403 sinon. Un refus de RIG v2 = 422 avec son motif (<see cref="ResultatEntreprise"/>), rien n'est écrit. L'adresse : <see cref="Pour"/>.
/// </summary>
public static class RoutesEntreprises
{
    /// <summary>POST <see cref="RechercheEntreprisesDuGreffe"/> -> <see cref="EntrepriseTrouvee"/>[] (lecture, sans fonction).</summary>
    public const string Rechercher = "/socle/greffes/{greffe}/entreprises/rechercher";

    /// <summary>POST <see cref="EntrepriseVisee"/> -> <see cref="FicheEntreprise"/> (lecture, sans fonction) ; 404 si elle n'existe pas.</summary>
    public const string Fiche = "/socle/greffes/{greffe}/entreprises/fiche";

    /// <summary>POST <see cref="DemandeRapprochement"/> -> <see cref="ResultatEntreprise"/> (fonction <see cref="FonctionRapprocher"/>).</summary>
    public const string Rapprocher = "/socle/greffes/{greffe}/entreprises/rapprocher";

    /// <summary>POST <see cref="DemandeDissociation"/> -> <see cref="ResultatEntreprise"/> (fonction <see cref="FonctionDissocier"/>).</summary>
    public const string Dissocier = "/socle/greffes/{greffe}/entreprises/dissocier";

    /// <summary>POST <see cref="CorrectionEntreprise"/> -> <see cref="ResultatEntreprise"/> (fonction <see cref="FonctionCorriger"/>).</summary>
    public const string Corriger = "/socle/greffes/{greffe}/entreprises/corriger";

    /// <summary>RIG v2 : PROCESSUS_ET_FONCTIONALITE « RCS_RAPP » (PROCVB6), « Rapprocher un dossier RCS à une entreprise ».</summary>
    public const string FonctionRapprocher = "RCS_RAPP";

    /// <summary>RIG v2 : « RCS_DISS » (PROCVB6), « Dissociation d'entreprise ».</summary>
    public const string FonctionDissocier = "RCS_DISS";

    /// <summary>RIG v2 : « XENTREP » (PROCVB6), « Correction d'une entreprise ».</summary>
    public const string FonctionCorriger = "XENTREP";

    /// <summary>L'adresse d'une de ces routes pour le greffe <paramref name="greffe"/> (son code au catalogue).</summary>
    public static string Pour(string route, string greffe) => route.Replace("{greffe}", Uri.EscapeDataString(greffe));
}

/// <summary>Chercher des entreprises : chaque mot dans la dénomination, le nom, le prénom, le sigle, le SIREN ou le numéro de gestion
/// d'un de ses dossiers (insensible à la casse) ; 200 au plus.</summary>
public sealed record RechercheEntreprisesDuGreffe(string? Texte);

/// <summary>Un dossier du registre rattaché à une entreprise (rcs.Dossier).</summary>
/// <param name="TypeRcs">DSSRC_TYPE_RCS (A1, A2 : personne physique ; AC agent commercial ; I1, I2 EIRL...).</param>
/// <param name="Etat">DSSRC_ETAT_DOSSIER (« 5 » : radié).</param>
public sealed record DossierDeLEntreprise(int Id, string NumeroGestion, string? TypeRcs, string? Etat, bool Radie, bool PersonnePhysique);

/// <summary>Une entreprise trouvée.</summary>
public sealed record EntrepriseTrouvee(int Id, string Denomination, string Civilite, string? Siren, DossierDeLEntreprise[] Dossiers);

/// <summary>L'entreprise à lire.</summary>
public sealed record EntrepriseVisee(int Id);

/// <summary>Ce qui cite une entreprise dans la base du greffe : ce que le rapprochement reporte sur l'entreprise gardée.</summary>
public sealed record CitationsEntreprise(int ProceduresCollectives, int Preventions, int Parties, int DebiteursInscriptions, int NonInscrits);

/// <summary>La fiche d'une entreprise.</summary>
/// <param name="Dissociable">Au moins deux dossiers, deux non-inscrits ou un dossier et un non-inscrit (ULT_G0DISS.cls).</param>
public sealed record FicheEntreprise(
    int Id,
    string Civilite,
    string Denomination,
    string? Patronyme,
    string? Prenom,
    string? NomUsage,
    string? Sigle,
    string? Siren,
    string? FormeJuridique,
    string? CodeNaf,
    DossierDeLEntreprise[] Dossiers,
    CitationsEntreprise Citations,
    bool Dissociable);

/// <summary>
/// Rapprocher (RCS_RAPP) : le dossier <paramref name="IdDossier"/> -- et avec lui son entreprise et tout ce qui la cite -- passe sur
/// l'entreprise du dossier <paramref name="IdDossierDestination"/> ; l'entreprise rapprochée est ensuite supprimée, comme dans RIG v2.
/// </summary>
/// <param name="Ecran">L'écran d'où part le geste, pour le journal.</param>
public sealed record DemandeRapprochement(int IdDossier, int? IdDossierDestination, string? Ecran);

/// <summary>
/// Dissocier (RCS_DISS) : le dossier <paramref name="IdDossier"/> quitte son entreprise et en reçoit une NOUVELLE, avec ses procédures
/// collectives. Sans <paramref name="Identite"/>, la nouvelle entreprise reprend l'identité de l'ancienne (à corriger ensuite).
/// </summary>
public sealed record DemandeDissociation(int IdDossier, IdentiteEntreprise? Identite, string? Ecran);

/// <summary>L'identité d'une entreprise telle qu'on la corrige (colonnes de rcs.Identite ; ENTREPRISE de RIG v2).</summary>
public sealed record IdentiteEntreprise(
    string? Civilite,
    string? Denomination,
    string? Patronyme,
    string? Prenom,
    string? NomUsage,
    string? Sigle,
    string? Siren,
    string? FormeJuridique,
    string? CodeNaf);

/// <summary>Corriger (XENTREP) l'entreprise <paramref name="Id"/>.</summary>
public sealed record CorrectionEntreprise(int Id, IdentiteEntreprise Identite, string? Ecran);

/// <summary>La réponse d'un geste sur une entreprise.</summary>
/// <param name="Fait">Le geste est enregistré (et journalisé).</param>
/// <param name="Message">Le motif d'un refus (textes de RIG v2) ; null si fait.</param>
/// <param name="Entreprise">L'entreprise après le geste, relue : la gardée (rapprocher), la NOUVELLE (dissocier), la corrigée.</param>
/// <param name="Avertissements">Ce que RIG v2 signalait sans refuser (« Attention : les parties ne seront pas reportées... »).</param>
public sealed record ResultatEntreprise(bool Fait, string? Message, FicheEntreprise? Entreprise, string[] Avertissements);
