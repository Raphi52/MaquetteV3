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

    /// <summary>QUI VOIT QUOI (lot 4) : GET rend la grille des regles (<see cref="MatriceVisibilite"/>) ; PUT
    /// (<see cref="SaisieVisibilite"/>) en remplace une ou plusieurs, et rend la grille relue. Hors de tout greffe : l'agent est
    /// juge dans la base commune, ou vivent les regles. 403 pour un PUT d'un compte qui n'est ni d'Amitel ni administrateur ;
    /// 400 pour une regle illisible (son propre greffe, un type ou un greffe inconnus), rien n'est ecrit ; 503 si l'index ne
    /// repond pas (il dit quels greffes existent).</summary>
    public const string Visibilite = "/recherche/visibilite";
}

/// <summary>Ce qu'un greffe voit d'un autre dans la recherche nationale (une ligne de soc.VisibiliteRecherche).</summary>
/// <param name="QuiCherche">Le greffe qui cherche, tel que l'index le nomme.</param>
/// <param name="Vu">Le greffe vu.</param>
/// <param name="Types">Les types de fiche visibles (entreprise, etablissement, dirigeant, partie, dossier_judiciaire, dans cet
/// ordre) ; vide = rien.</param>
/// <param name="ModifiePar">Le dernier agent qui l'a reglee (« Prenom Nom »).</param>
/// <param name="ModifieLe">Quand, en UTC (l'ecran la montre a l'heure du poste).</param>
public sealed record RegleVisibilite(string QuiCherche, string Vu, IReadOnlyList<string> Types, string ModifiePar, DateTime ModifieLe);

/// <summary>Un groupe de types de fiche, tel que l'ecran le coche d'un coup : « RCS » (entreprise, etablissement, dirigeant),
/// « Procédures » (dossier judiciaire, partie).</summary>
public sealed record FamilleTypes(string Nom, IReadOnlyList<string> Types);

/// <summary>La reponse de GET et de PUT <see cref="RoutesRechercheNationale.Visibilite"/>.</summary>
/// <param name="Greffes">Les greffes de l'index (et ceux qu'une regle nomme encore), dans l'ordre de leur nom : les lignes et
/// les colonnes de la grille.</param>
/// <param name="Regles">Les paires reglees ; une paire absente (hors diagonale) ne voit rien.</param>
/// <param name="Familles">Les types de fiche, par groupe : tous les types de l'index, chacun une fois.</param>
/// <param name="PeutModifier">L'agent qui lit peut-il modifier (compte d'Amitel ou administrateur) ?</param>
/// <param name="QuiPeutModifier">La regle en clair, pour l'ecran d'un agent qui ne le peut pas.</param>
public sealed record MatriceVisibilite(IReadOnlyList<string> Greffes, IReadOnlyList<RegleVisibilite> Regles,
                                       IReadOnlyList<FamilleTypes> Familles, bool PeutModifier, string QuiPeutModifier);

/// <summary>Une paire a regler : ce que <paramref name="QuiCherche"/> verra de <paramref name="Vu"/>.</summary>
/// <param name="Types">Les types visibles (casse ignoree) ; vide = plus rien.</param>
public sealed record ReglageVisibilite(string QuiCherche, string Vu, IReadOnlyList<string> Types);

/// <summary>Le corps du PUT <see cref="RoutesRechercheNationale.Visibilite"/> : toutes les paires sont ecrites ensemble, ou
/// aucune ; une paire deja reglee ainsi n'est pas reecrite (ni son auteur, ni le journal).</summary>
/// <param name="Ecran">L'ecran de la saisie, ecrit au journal des gestes.</param>
public sealed record SaisieVisibilite(IReadOnlyList<ReglageVisibilite> Regles, string? Ecran = null);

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
