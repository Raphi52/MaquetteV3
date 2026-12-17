namespace RigV3.Contrats.EcransMain;

// « Informations du dossier » d'un dossier RCS du greffe (Pont/DossierDuGreffeInformations.cs) : les valeurs de chaque bloc de la fiche
// (plan-000b8029, lot 4, 17/12/2026). Le lecteur, ses sources et ses règles : Serveur/Socle/EcransMain/LectureInformationsDossier.cs.

/// <summary>L'adresse de la lecture : GET, les informations du dossier qui porte un numéro de gestion.</summary>
public static class RoutesInformationsDossier
{
    public const string Informations = RoutesDossier.Dossier + "/informations";

    public static string Pour(string greffe, string numero) => RoutesDossier.Pour(greffe, numero) + "/informations";
}

/// <summary>La réponse : <paramref name="Informations"/> null = aucun dossier RCS de ce greffe ne porte ce numéro (ce n'est pas une panne).</summary>
public sealed record InformationsDossierDemande(InformationsDossierLues? Informations);

/// <summary>Les blocs de la fiche, un par table de RIG v2 (Metier/InformationsDossier.cs, Sections).</summary>
/// <param name="Id">DSSRC_ID_DSRCS.</param>
public sealed record InformationsDossierLues(int Id, string Numero, BlocInformationsLu[] Blocs);

/// <summary>Les lignes d'une table rattachées au dossier ; aucune = le dossier n'en a pas.</summary>
/// <param name="Table">Le nom de la table dans RIG v2 (« DIRIGEANT »).</param>
/// <param name="Absente">La base de ce greffe n'a pas cette table : rien n'y a été lu, et ce n'est pas « aucune ligne ».</param>
public sealed record BlocInformationsLu(string Table, LigneInformationsLue[] Lignes, bool Absente = false);

/// <summary>Une ligne de la table : un dirigeant, un établissement, une mention.</summary>
/// <param name="Id">Sa clé dans la base : deux lignes de même nom restent deux lignes.</param>
/// <param name="Nom">« administrateur — FAUCHER Pascal » ; vide pour la seule ligne d'un bloc qui décrit le dossier lui-même.</param>
/// <param name="Valeurs">Colonne SANS le préfixe de sa table -> ce que l'agent lit : libellé, jj/mm/aaaa, « Oui » ou « Non » ; vide si la base
/// n'en sait rien. Une colonne que la base n'a pas n'y est pas.</param>
public sealed record LigneInformationsLue(int Id, string Nom, Dictionary<string, string> Valeurs);
