using RigV3.Contrats.EcransGeneres;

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
/// <param name="Kbis">La section « Extrait Kbis » que l'édition interne d'un Kbis lit déjà (LecteurKbisInterne), aux mêmes libellés.</param>
/// <param name="Complement">Ce que cette section n'a pas : le greffe en tête, la personne physique, l'établissement principal, la radiation.</param>
public sealed record DossierLu(int Id, string Numero, string Siren, string Designation, IdentiteDossierLue Identite, SectionFiche Kbis, ComplementKbisLu Complement);

/// <summary>Les champs du bandeau de la page ; un texte vide ou une date nulle = la base ne l'a pas.</summary>
/// <param name="Adresse">Celle de l'établissement référent de RIG v2 : le siège d'une société, l'établissement d'une personne physique.</param>
/// <param name="GestionAnterieure">Le numéro de gestion d'avant (DSSRC_NUM_ANTERIEUR).</param>
public sealed record IdentiteDossierLue(string FormeJuridique, string Sigle, string NomCommercial, string Civilite, string Adresse, string GestionAnterieure,
                                        DateTime? Immatriculation, DateTime? Cessation, DateTime? Radiation, DateTime? MiseAJour);

/// <summary>Ce que l'extrait d'un vrai dossier imprime en plus de la section « Extrait Kbis ».</summary>
/// <param name="Registre">« RCS », « RSAC » (agent commercial) ou « RSEIRL ».</param>
/// <param name="Secondaire">Une immatriculation secondaire : le siège est dans le ressort d'un autre greffe.</param>
/// <param name="VilleRegistre">La ville du greffe qui a immatriculé le siège ; celle de ce greffe s'il est dans son ressort.</param>
/// <param name="Physique">La personne physique ; null pour une personne morale.</param>
/// <param name="Etablissement">L'établissement principal, dans le ressort du greffe ; null si le dossier n'en a pas.</param>
public sealed record ComplementKbisLu(GreffeLu Greffe, string Registre, bool Secondaire, string VilleRegistre, string AdresseSiege, PersonnePhysiqueLue? Physique,
                                      EtablissementLu? Etablissement);

/// <summary>Le greffe qui tient le dossier, tel que son extrait l'imprime en tête ; textes vides si la base ne le décrit pas.</summary>
public sealed record GreffeLu(string Nom, string Ville, string Adresse);

/// <param name="Naissance">« le 29/06/2008 à GRENOBLE (38) » ; vide si la base n'en sait rien.</param>
public sealed record PersonnePhysiqueLue(string NomPrenoms, string NomUsage, string Naissance, string Nationalite, string Domicile);

/// <param name="Debut">La date de commencement d'activité.</param>
public sealed record EtablissementLu(string Adresse, string NomCommercial, string Enseigne, string Activite, DateTime? Debut, string Origine, string Exploitation);
