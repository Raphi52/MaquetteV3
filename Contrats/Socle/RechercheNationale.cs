namespace RigV3.Contrats.Socle;

/// <summary>
/// LA RECHERCHE NATIONALE (pilote, plan-d1422f81, lot 2, 10/12/2026) : une recherche souple dans les greffes que le greffe
/// de l'agent a le droit de voir, servie par l'index rig-national (Serveur/Socle/RechercheNationale). Mode d'emploi :
/// docs/recherche-nationale.md.
///
/// Le <c>{greffe}</c> de l'adresse est le greffe de la SESSION de l'agent (son code au catalogue, celui des autres routes
/// du greffe) : le serveur y verifie que l'agent est admis dans CE greffe (403 sinon, 404 s'il n'est pas au catalogue), et
/// en deduit ce qu'il voit. L'ecran ne choisit jamais le greffe qui cherche, seulement, parmi les greffes visibles, ceux a
/// interroger.
/// </summary>
public static class RoutesRechercheNationale
{
    /// <summary>GET <c>?q=texte&amp;n=max&amp;greffes=DEV,RECETTE</c> : les fiches visibles qui repondent au texte, la plus
    /// exacte d'abord (<see cref="ResultatRechercheNationale"/>). 503 si l'index ne repond pas, avec sa cause
    /// (<see cref="RefusGreffe"/>) ; 403 si aucun des greffes demandes n'est visible. Adresse : <see cref="Pour"/>.</summary>
    public const string Recherche = "/recherche/nationale/{greffe}";

    /// <summary>GET : les greffes que le greffe de la session voit, et de quels types de fiche
    /// (<see cref="GreffesNationaux"/>) : le choix des greffes offert a l'ecran. Adresse : <see cref="GreffesPour"/>.</summary>
    public const string Greffes = "/recherche/nationale/{greffe}/greffes";

    /// <summary>Fiches rendues quand <c>n</c> est absent.</summary>
    public const int FichesParDefaut = 20;

    /// <summary>Au plus : un <c>n</c> plus grand est ramene a cette borne, un <c>n</c> plus petit que 1 a 1.</summary>
    public const int FichesMax = 100;

    /// <summary>Un texte plus court (vide ou d'un caractere) rend une liste vide, sans interroger l'index.</summary>
    public const int LongueurMin = 2;

    /// <summary>L'adresse d'une recherche depuis le greffe de session <paramref name="greffe"/> ; <paramref name="greffes"/>
    /// null ou vide = tous les greffes visibles.</summary>
    public static string Pour(string greffe, string texte, int? n = null, IEnumerable<string>? greffes = null)
    {
        var adresse = $"{Recherche.Replace("{greffe}", Uri.EscapeDataString(greffe))}?q={Uri.EscapeDataString(texte)}";
        if (n is { } max) adresse += $"&n={max}";
        var liste = greffes is null ? "" : string.Join(",", greffes);
        return liste.Length == 0 ? adresse : $"{adresse}&greffes={Uri.EscapeDataString(liste)}";
    }

    /// <summary>L'adresse de <see cref="Greffes"/> pour le greffe de session <paramref name="greffe"/>.</summary>
    public static string GreffesPour(string greffe) => Greffes.Replace("{greffe}", Uri.EscapeDataString(greffe));
}

/// <summary>Une fiche trouvee.</summary>
/// <param name="Id">Identifiant dans l'index : greffe, table et cle d'origine (« RECETTE-ENTREPRISE-162567 »).</param>
/// <param name="Greffe">Le greffe de la fiche, tel que l'index le nomme (DEV, RECETTE, ST_ETIENNE_QUALIF pour le pilote).</param>
/// <param name="Type">entreprise, etablissement, partie, dirigeant ou dossier_judiciaire.</param>
/// <param name="Libelle">Le nom affiche.</param>
/// <param name="Siren">Le SIREN ; null si la fiche n'en a pas.</param>
/// <param name="Numero">Le numero affiche (n de gestion, n de role, n de dossier) ; null sinon.</param>
/// <param name="Ville">La ville de son adresse ; null sans adresse.</param>
/// <param name="Correspondance">exact (chaque mot tel quel, ou un numero entier), debut (chaque mot est un debut de mot de
/// la fiche) ou approchant (a une ou deux fautes pres).</param>
public sealed record FicheNationale(string Id, string Greffe, string Type, string Libelle, string? Siren, string? Numero,
                                    string? Ville, string Correspondance);

/// <summary>La reponse de <see cref="RoutesRechercheNationale.Recherche"/>.</summary>
/// <param name="Texte">Le texte cherche, sans les espaces des bords.</param>
/// <param name="Greffes">Les greffes interroges : ceux demandes, croises avec les greffes visibles.</param>
/// <param name="Fiches">Au plus n fiches, la plus exacte d'abord ; vide pour un texte de moins de deux caracteres.</param>
public sealed record ResultatRechercheNationale(string Texte, IReadOnlyList<string> Greffes, IReadOnlyList<FicheNationale> Fiches);

/// <summary>Un greffe visible et les types de fiche qu'on en voit.</summary>
public sealed record GreffeVisible(string Greffe, IReadOnlyList<string> Types);

/// <summary>La reponse de <see cref="RoutesRechercheNationale.Greffes"/>.</summary>
/// <param name="Greffe">Le greffe de la session, tel que l'index le nomme.</param>
/// <param name="Visibles">Les greffes qu'il voit : lui-meme d'abord (en entier), puis ceux que la configuration lui ouvre.</param>
public sealed record GreffesNationaux(string Greffe, IReadOnlyList<GreffeVisible> Visibles);
