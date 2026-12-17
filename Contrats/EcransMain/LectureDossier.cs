namespace RigV3.Contrats.EcransMain;

// La page d'un dossier RCS du greffe (Pont/DossierDuGreffe.cs) : son identité et son extrait Kbis, lus par son numéro de gestion
// (plan-000b8029, lot 3, 17/12/2026). Le lecteur, ses sources et ses règles : Serveur/Socle/EcransMain/LectureDossier.cs.

/// <summary>L'adresse de la lecture : GET, le dossier RCS qui porte un numéro de gestion (<see cref="DossierDemande"/>).</summary>
public static class RoutesDossier
{
    public const string Dossier = "/ecrans-main/{greffe}/dossiers/{numero}";

    public static string Pour(string greffe, string numero)
        => RoutesEcransMain.Pour(Dossier, greffe).Replace("{numero}", Uri.EscapeDataString(numero), StringComparison.Ordinal);
}

/// <summary>La réponse : <paramref name="Dossier"/> null = aucun dossier RCS de ce greffe ne porte ce numéro (ce n'est pas une panne).</summary>
public sealed record DossierDemande(DossierLu? Dossier);

/// <summary>Un dossier RCS lu dans la base du greffe.</summary>
/// <param name="Numero">Le numéro de gestion tel que la base l'écrit (« 2022B00004 »).</param>
/// <param name="Siren">Ses chiffres, sans espace ; vide s'il n'en a pas.</param>
/// <param name="Designation">« ZEIT », « ZEGHOUBI Lais » : la dénomination d'usage, ou le nom et le prénom d'une personne physique.</param>
/// <param name="Physique">Une personne physique ; faux pour une personne morale.</param>
/// <param name="Registre">Ce que l'extrait porte en tête : le greffe et le registre du dossier.</param>
/// <param name="Extrait">Les rubriques de son extrait Kbis, dans l'ordre et aux mots de la feuille nationale de RIG v2
/// (Serveur/Socle/EcransMain/FeuilleNationaleKbis.cs).</param>
public sealed record DossierLu(int Id, string Numero, string Siren, string Designation, bool Physique, IdentiteDossierLue Identite, RegistreLu Registre,
                               RubriqueKbisLue[] Extrait);

/// <summary>Les champs du bandeau de la page ; un texte vide ou une date nulle = la base ne l'a pas.</summary>
/// <param name="Adresse">Celle de l'établissement référent de RIG v2 : le siège d'une société, l'établissement d'une personne physique.</param>
/// <param name="GestionAnterieure">Le numéro de gestion d'avant (DSSRC_NUM_ANTERIEUR).</param>
public sealed record IdentiteDossierLue(string FormeJuridique, string Sigle, string NomCommercial, string Civilite, string Adresse, string GestionAnterieure,
                                        DateTime? Immatriculation, DateTime? Cessation, DateTime? Radiation, DateTime? MiseAJour);

/// <summary>Le registre qui tient le dossier, en tête de son extrait.</summary>
/// <param name="Code">« RCS », « RSAC » (agent commercial) ou « RSEIRL ».</param>
/// <param name="Secondaire">Une immatriculation secondaire : le siège est dans le ressort d'un autre greffe.</param>
public sealed record RegistreLu(GreffeLu Greffe, string Code, bool Secondaire);

/// <summary>Le greffe qui tient le dossier, tel que son extrait l'imprime en tête ; textes vides si la base ne le décrit pas.</summary>
public sealed record GreffeLu(string Nom, string Ville, string Adresse);

/// <summary>Une rubrique de l'extrait : « GESTION, DIRECTION, ADMINISTRATION... » et ses lignes.</summary>
public sealed record RubriqueKbisLue(string Titre, LigneKbisLue[] Lignes);

/// <summary>Une ligne de l'extrait.</summary>
/// <param name="Titre">Sa colonne de gauche ; vide hors du genre « ».</param>
/// <param name="Genre">« » : un titre et sa valeur ; « seul » : un texte sur toute la largeur (la qualité d'un dirigeant) ; « suite » : la
/// valeur de la ligne d'avant continue ; « filet » : un trait ; « saut » : une ligne blanche.</param>
/// <param name="Retrait">Décalée d'un centimètre : ce qui décrit le dirigeant nommé au-dessus.</param>
public sealed record LigneKbisLue(string Titre, string Libelle, string Genre = "", bool Gras = false, bool Retrait = false);
