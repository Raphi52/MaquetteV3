namespace RigV3Desktop.Pont;

// ============================================================
// LA PAGE « HORS DU GREFFE » : ce que la recherche ouvre quand on clique une ligne « Hors du greffe » (FIBEN,
// Interdits de gerer, Beneficiaires effectifs), dans la palette ou la page « Recherche » (10/12/2026).
//
// Avant, ces lignes ne faisaient que copier le SIREN (palette) ou rien (page). Aucun de ces fichiers n'est branche :
// RIG V3 n'interroge ni la Banque de France, ni le fichier national des interdits de gerer, ni le registre national
// des beneficiaires. La page le dit pour chaque fichier, sans rien inventer, et donne ce qui se fait deja pour la
// societe : ouvrir son dossier quand la recherche le connait, chercher son SIREN partout, et l'ecran de RIG qui tient,
// cote greffe, ce que le fichier concerne (RecherchePalette.HorsGreffe, SourceExterne.Ecran) quand le profil le voit.
//
// La societe vit pour la session : l'onglet rouvert au demarrage (OuvrirCode) n'en a plus, et la page le dit.
// ============================================================

/// <summary>La page « Hors du greffe » : la societe consultee et les fichiers hors du greffe.</summary>
/// <param name="Choisie">Le code du fichier clique (FIBEN, IDG, RBE) ; vide sans societe.</param>
/// <param name="Nom">La societe ; vide pour un SIREN tape seul, ou sans societe.</param>
/// <param name="Siren">Son SIREN ; vide sans societe (l'onglet rouvert au demarrage).</param>
/// <param name="Numero">Le dossier qui la porte dans ce que la recherche a trouve ; vide sinon.</param>
/// <param name="Sources">Les fichiers hors du greffe, dans l'ordre de la recherche.</param>
public sealed record HorsGreffeVue(string Choisie, string Nom, string Siren, string Numero, SourceHorsGreffeVue[] Sources);

/// <summary>Un fichier hors du greffe.</summary>
/// <param name="Ecran">L'ecran de RIG qui tient, cote greffe, ce que ce fichier concerne (geste « ouvrirCode ») ; vide s'il n'y
/// en a pas, ou si le profil ne le voit pas.</param>
/// <param name="EcranLibelle">Son nom au menu ; vide sans ecran.</param>
public sealed record SourceHorsGreffeVue(string Code, string Nom, string Objet, string Ecran, string EcranLibelle);

public sealed partial class SessionPlanTravail
{
    /// <summary>Le code de la page (hors du menu, comme la page « Recherche ») : seul l'aiguillage le lit.</summary>
    private const string CodeHorsGreffe = "HORS_GREFFE";

    private const string LibelleHorsGreffe = "Hors du greffe";

    /// <summary>Une ligne « Hors du greffe » cliquee : son fichier, et la societe telle que la ligne la porte.</summary>
    private sealed record GesteHorsGreffe(string Code, string Nom, string Siren, string Numero);

    /// <summary>La consultation ouverte ; null tant qu'aucune ligne n'a ete cliquee dans la session.</summary>
    private GesteHorsGreffe? HorsGreffeOuvert;

    /// <summary>« paletteHorsGreffe » : la page, sur la societe de la ligne. Un fichier inconnu ou une ligne sans SIREN
    /// n'ouvrent rien.</summary>
    private void OuvrirHorsGreffe(GesteHorsGreffe g)
    {
        var siren = (g.Siren ?? "").Trim();
        if (siren.Length == 0 || RecherchePalette.HorsGreffe.All(s => s.Code != g.Code)) return;
        HorsGreffeOuvert = g with { Nom = (g.Nom ?? "").Trim(), Siren = siren, Numero = (g.Numero ?? "").Trim() };
        OuvrirProc(new Proc(CodeHorsGreffe, LibelleHorsGreffe));
    }

    /// <summary>La vue de la page : la societe ouverte (ou aucune), et chaque fichier avec l'ecran de RIG qui s'y rapporte.</summary>
    private HorsGreffeVue VueHorsGreffe()
    {
        var g = HorsGreffeOuvert;
        return new HorsGreffeVue(g?.Code ?? "", g?.Nom ?? "", g?.Siren ?? "", g?.Numero ?? "",
            [.. RecherchePalette.HorsGreffe.Select(s =>
            {
                var ecran = s.Ecran.Length > 0 && PerimetreProfil.Visible(s.Ecran, Domaines) && LibelleEcran(s.Ecran) is { Length: > 0 } nom
                    ? (Code: s.Ecran, Libelle: nom) : (Code: "", Libelle: "");
                return new SourceHorsGreffeVue(s.Code, s.Nom, s.Objet, ecran.Code, ecran.Libelle);
            })]);
    }

    /// <summary>Deux SIREN ecrits l'un avec, l'autre sans separateurs (« 318 552 007 », « 318552007 ») : le meme.</summary>
    private static bool MemeSiren(string a, string b) => RecherchePalette.Plier(a) == RecherchePalette.Plier(b);
}
