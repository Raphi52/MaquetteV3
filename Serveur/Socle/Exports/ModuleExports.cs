using System.Globalization;
using System.Text.RegularExpressions;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.Identite;

namespace RigV3.Serveur.Socle.Exports;

/// <summary>
/// TRA-026 : EXPORTER UNE LISTE VERS UN TABLEUR (lot 11 du plan « Reconstruction de RIG — phase 3 », 18/12/2026). Mode d'emploi :
/// docs/reconstruction/transverse-exports.md.
///
/// CE QUE FAIT RIG v2 : toute grille (RigDataGridView.Exporter / ToCsv, Outils\DLL\RigControls\RigDataGridView.cs:1269-1365, Ctrl Maj X
/// :458) ecrit ce que l'agent VOIT -- les colonnes visibles, leurs entetes, les lignes visibles, la valeur affichee de chaque cellule --
/// dans un fichier .csv du poste (« Fichier Excel (*.csv) »), au separateur de colonne du poste.
/// CE QUE FAIT LA V3 : la meme liste (les colonnes et les lignes que l'ecran montre, apres les filtres de l'agent) rendue en un VRAI
/// classeur .xlsx, celui que la V3 ecrit deja pour l'Export Excel et les requetes metier (ClasseurExcel.cs : titre en A1, entetes en
/// ligne 3 en tableau avec sa ligne de total, volets figes) -- un .csv n'est qu'un texte qu'Excel devine. Chaque cellule affichee y
/// retrouve son TYPE (<see cref="Valeur"/>) : un nombre, un montant ou une date se trient et se somment dans le tableur.
///
/// QUI : un agent admis dans le greffe de l'adresse (PolitiquesSocle.AgentAdmis). Aucun droit de plus : RIG v2 n'en demande aucun pour
/// exporter une grille, l'agent exporte ce qu'il voit deja. La route ne lit ni n'ecrit la base du greffe (aucune trace au journal des
/// gestes : rien n'y change).
/// </summary>
internal sealed partial class ModuleExports : IModuleServeur
{
    public void Brancher(IEndpointRouteBuilder routes)
        => routes.MapPost(RoutesExports.Classeur, (ListeAExporter liste) => Exporter(liste))
            .RequireAuthorization(PolitiquesSocle.AgentAdmis);

    /// <summary>Le classeur de <paramref name="liste"/>, ou le refus qui dit pourquoi il n'est pas produit.</summary>
    internal static IResult Exporter(ListeAExporter liste)
    {
        var colonnes = liste.Colonnes ?? [];
        var lignes = liste.Lignes ?? [];
        if (colonnes.Length == 0) return Refus(RoutesExports.SansColonne);
        if (colonnes.Length > RoutesExports.ColonnesAuPlus) return Refus(RoutesExports.TropDeColonnes(colonnes.Length));
        if (lignes.Length == 0) return Refus(RoutesExports.AucuneDonnee);
        if (lignes.Length > RoutesExports.LignesAuPlus) return Refus(RoutesExports.TropDeLignes(lignes.Length));
        for (var i = 0; i < lignes.Length; i++)
            if ((lignes[i]?.Length ?? 0) != colonnes.Length) return Refus(RoutesExports.LigneBoiteuse(i + 1, lignes[i]?.Length ?? 0, colonnes.Length));

        var titre = string.IsNullOrWhiteSpace(liste.Titre) ? "Liste" : liste.Titre.Trim();
        // Un entete vide prend le nom que lui donne l'export des requetes (EcrivainRequetesMetier) : le tableau d'Excel exige des noms.
        var entetes = colonnes.Select((c, k) => string.IsNullOrWhiteSpace(c) ? $"Colonne {k + 1}" : c.Trim()).ToArray();
        var valeurs = lignes.Select(l => l.Select(Valeur).ToArray()).ToList();
        var octets = ClasseurExcel.Ecrire(titre, entetes, valeurs);
        return Results.Ok(new ClasseurExporte(EcrivainRequetesMetier.Fichier(titre), octets, valeurs.Count));
    }

    private static IResult Refus(string motif) => Results.BadRequest(new RefusGreffe(motif));

    /// <summary>
    /// La valeur TYPEE d'une cellule telle que l'ecran l'affiche (web/src/format.ts, Intl fr-FR) : une date « jj/mm/aaaa » (et son heure
    /// « hh:mm ») devient une date, un entier sans zero de tete un nombre, un montant « 1 234,50 » (ou « 1 234,50 € ») un decimal ; le reste
    /// reste TEXTE. Restent texte, au chiffre pres : un numero a zero de tete (« 004151 », un code postal « 01000 »), un nombre de plus de
    /// 15 chiffres (Excel n'en garde que 15), une date impossible (« 31/02/2026 »), un numero de gestion (« 2026B00490 »).
    /// fix-ok: cause mesuree sur la copie de dev (18/12/2026, liste « Taux de TVA » rouverte dans Excel) -- les lecteurs du serveur ecrivent
    /// leurs decimaux en « 0.00 » a point (LecteurTauxTva.Taux, LecteurTauxTva.cs:44 ; 19 fichiers de Serveur/Socle/EcransGeneres), que
    /// l'ecran montre tels quels, et l'ecran ecrit « — » dans une cellule vide (lisible, web/src/ecrans/formes/FormeReferentiel.tsx:113) :
    /// « 18.60 » restait du texte et « — » un tiret. Un decimal a point a DEUX decimales devient un nombre (« 1.1 », un code, reste texte) ;
    /// un tiret seul est une cellule vide.
    /// </summary>
    internal static object? Valeur(string? affiche)
    {
        if (string.IsNullOrWhiteSpace(affiche)) return null;
        var t = affiche.Trim();
        if (t is "—" or "–") return null;
        if (Entier().IsMatch(t)) return long.Parse(t, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
        if (DecimalAPoint().IsMatch(t)) return decimal.Parse(t, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);
        if (Montant().Match(t) is { Success: true } m)
        {
            // Groupe par milliers sans virgule (« 1 234 ») : un entier ; avec virgule, un decimal (le format « 0.00 » du classeur).
            var chiffres = Regex.Replace(m.Groups["n"].Value, @"[\s\u00A0\u202F]", "").Replace(',', '.');
            if (chiffres.Count(char.IsAsciiDigit) <= 15)
            {
                if (!chiffres.Contains('.')) return long.Parse(chiffres, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
                return decimal.Parse(chiffres, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);
            }
        }
        // Une date avant 1900 reste texte : le calendrier d'un classeur (1900) ne la montre pas.
        if (Date().IsMatch(t)
            && DateTime.TryParseExact(t, t.Length > 10 ? "dd/MM/yyyy HH:mm" : "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            && date.Year >= 1900)
            return date;
        return t;
    }

    /// <summary>Un entier sans zero de tete, 15 chiffres au plus (« 0 » compris).</summary>
    [GeneratedRegex(@"^-?(0|[1-9][0-9]{0,14})$")]
    private static partial Regex Entier();

    /// <summary>Le « 0.00 » des lecteurs du serveur (CultureInfo.InvariantCulture) : deux decimales apres un point, 15 chiffres au plus.</summary>
    [GeneratedRegex(@"^-?(0|[1-9][0-9]{0,12})\.[0-9]{2}$")]
    private static partial Regex DecimalAPoint();

    /// <summary>Un nombre a virgule, ou groupe par milliers (espace, espace insecable, espace fine), suivi ou non de « € ».</summary>
    [GeneratedRegex(@"^(?<n>-?(?:(?:0|[1-9][0-9]{0,2}(?:[ \u00A0\u202F][0-9]{3})+|[1-9][0-9]*)(?:,[0-9]+)?|0,[0-9]+))(?:[ \u00A0\u202F]?€)?$")]
    private static partial Regex Montant();

    [GeneratedRegex(@"^[0-9]{2}/[0-9]{2}/[0-9]{4}( [0-9]{2}:[0-9]{2})?$")]
    private static partial Regex Date();
}
