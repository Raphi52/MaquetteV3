namespace RigV3.Contrats.Socle;

/// <summary>
/// Les adresses des MODELES DE COURRIERS du greffe (ecran « Modèles de courriers », conv-3072) : les modeles « RIG .html » de RIG v2 (table
/// MAQUETTE), modifies dans l'application, sans Word. Le serveur les publie (Serveur/Socle/Editions/ModuleModelesCourriers.cs) ; l'ecran
/// (Pont/EcranModelesCourriers.cs) les lit, les remplit avec de vraies editions et enregistre des versions (table edi.VersionModele).
/// Le code d'un modele passe en parametre (<c>?code=</c>) : il peut porter des blancs (« 3801_NOTIF_JC1 avoca »).
/// </summary>
public static class RoutesModelesCourriers
{
    /// <summary>GET : les modeles du greffe (<see cref="ModeleCourrierResume"/>[]), les plus utilises d'abord.</summary>
    public const string Modeles = "/socle/greffes/{greffe}/modeles-courriers";

    /// <summary>GET <c>?code=&amp;version=</c> : un modele (<see cref="ModeleDeCourrier"/>), a sa derniere version ou a celle demandee ; 404 inconnu.</summary>
    public const string Modele = "/socle/greffes/{greffe}/modeles-courriers/modele";

    /// <summary>GET <c>?code=</c> : les paragraphes du modele qu'utilisent aussi d'autres modeles (<see cref="PassageCommun"/>[]).</summary>
    public const string Passages = "/socle/greffes/{greffe}/modeles-courriers/passages";

    /// <summary>POST : le modele, tel que l'agent est en train de l'ecrire, rempli avec de vraies editions (<see cref="DemandeRemplissage"/> ->
    /// <see cref="LettreRemplie"/>[]). Rien n'est ecrit.</summary>
    public const string Remplissage = "/socle/greffes/{greffe}/modeles-courriers/remplissage";

    /// <summary>POST : enregistre une version (<see cref="SaisieVersionModele"/> -> <see cref="VersionEnregistree"/>, 201) ; reserve a
    /// <see cref="Fonction"/> ; 409 si un collegue a enregistre entre-temps.</summary>
    public const string Versions = "/socle/greffes/{greffe}/modeles-courriers/versions";

    /// <summary>La fonction (droit) qu'exige l'enregistrement : MAQUETTE, « Modification des maquettes et des paramètres éditions du
    /// judiciaire » de RIG v2 (soc.Fonction, lue le 22/12/2026). Sans elle : 403, l'ecran garde la lecture.</summary>
    public const string Fonction = "MAQUETTE";

    public static string Pour(string adresse, string greffe) => adresse.Replace("{greffe}", Uri.EscapeDataString(greffe), StringComparison.Ordinal);

    public static string Pour(string adresse, string greffe, string code, int? version = null)
        => Pour(adresse, greffe) + "?code=" + Uri.EscapeDataString(code) + (version is { } v ? "&version=" + v : "");
}

/// <summary>Un modele dans la liste.</summary>
/// <param name="Editions">Le nombre de courriers demandes avec ce modele dans la base du greffe.</param>
/// <param name="Version">Sa derniere version : 1 = le modele repris de RIG v2.</param>
public sealed record ModeleCourrierResume(string Code, string Libelle, int Editions, int Version, DateTime? ModifieLe);

/// <summary>Une version d'un modele ; la version 1 est le modele repris de RIG v2, sans auteur ni date.</summary>
public sealed record VersionModeleCourrier(int Numero, string Auteur, DateTime? Le, string Resume);

/// <summary>Une image du modele ou du greffe, en adresse « data: » (elle ne quitte jamais la base que pour l'ecran).</summary>
public sealed record ImageCourrier(string Nom, string Donnees);

/// <summary>Une vraie edition du modele, avec laquelle le remplir.</summary>
public sealed record DossierCourrier(int Edition, string Libelle, string Demande, DateTime Le);

/// <summary>Un modele ouvert.</summary>
/// <param name="Styles">Les styles du modele (le contenu de sa balise style : page, polices, paragraphes).</param>
/// <param name="Corps">Le contenu de sa balise body : le texte, les champs et les passages repetes.</param>
/// <param name="Version">La version rendue ; <paramref name="Derniere"/> : la plus recente.</param>
/// <param name="Images">Les images du modele, par leur nom (« image004.gif »).</param>
/// <param name="Fusion">Les images du greffe qu'un modele peut poser (%%REFERENCE%% : logo, sceau, signatures).</param>
/// <param name="Dossiers">De vraies editions du modele dont les donnees sont lisibles, les plus recentes d'abord.</param>
public sealed record ModeleDeCourrier(string Code, string Libelle, string Styles, string Corps, int Version, int Derniere, VersionModeleCourrier[] Versions,
                                    ImageCourrier[] Images, ImageCourrier[] Fusion, DossierCourrier[] Dossiers, bool PeutModifier);

/// <summary>Un paragraphe du modele (son rang parmi les paragraphes du corps, 0 le premier) que <paramref name="Modeles"/> autres modeles
/// portent aussi, au meme texte.</summary>
public sealed record PassageCommun(int Paragraphe, int Modeles);

/// <summary>Le corps en cours d'ecriture, a remplir avec chaque edition de <paramref name="Editions"/> (vide : sans dossier, les champs gardent
/// leur nom). <paramref name="Corps"/> null : la version enregistree.</summary>
public sealed record DemandeRemplissage(string Code, string? Corps, int[] Editions);

/// <summary>Une donnee du dossier que l'agent peut poser dans la lettre : « [Ult] » de l'operation, dans l'etape.</summary>
public sealed record ChampDossier(string Etape, string Operation, string Ult, string Valeur);

/// <summary>Le modele rempli avec une edition.</summary>
/// <param name="Motif">Pourquoi il n'a pas pu l'etre ; null s'il l'est.</param>
/// <param name="Entete">L'en-tete et le pied du modele, remplis (le contenu de la balise body de header.html).</param>
public sealed record LettreRemplie(int Edition, string? Motif, string Corps, string? Entete, ImageCourrier[] Images, ChampDossier[] Champs);

/// <summary>Un paragraphe commun modifie : son rang dans la version de depart et son nouveau contenu, a poser aussi dans les autres modeles.</summary>
public sealed record PassageChange(int Paragraphe, string Html);

/// <summary>Une version a enregistrer.</summary>
/// <param name="Base">La version de depart : la plus recente au moment ou l'agent a ouvert le modele.</param>
/// <param name="Communs">Les paragraphes communs a changer AUSSI dans les autres modeles qui les portent (vide : ce courrier seulement).</param>
public sealed record SaisieVersionModele(string Code, int Base, string Corps, string Resume, PassageChange[] Communs, string? Ecran = null);

/// <summary>Ce que l'enregistrement a fait : la version creee, et les autres modeles changes (une version neuve chacun).</summary>
public sealed record VersionEnregistree(int Numero, string[] AutresModeles);
