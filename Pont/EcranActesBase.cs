using System.Globalization;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;

namespace RigV3Desktop.Pont;

/// <summary>
/// L'entree de l'ecran « Actes » (web/src/ecrans/EcranActes.tsx). Plan « RIG v3 100 % fonctionnel », lot 6 (26/11/2026), sur
/// la marche du lot 17 (Pont/LectureEcranMain.cs).
///
/// Branche au serveur, l'ecran montre les actes de la base du greffe (Serveur/Socle/EcransMain/LectureActes.cs) : ceux que
/// PROC_ACTES_NUM de RIG v2 liste en mode Acte, deposes depuis 2014 et pas encore ranges dans la GED (la note de l'ecran le
/// dit : son titre reste celui du menu). Les criteres partent a la base : « N Dossier / N Depot », abreges (separes par des
/// virgules ou des espaces), categorie, periode, « Lister actes non numerisables » (ACTDP_SANS_DOCUMENT = 1, la case REMPLACE
/// la liste comme dans la V2), le nombre maxi. « Avec anomalie seulement » vise les bilans (mode Bilan de la V2, vue
/// ViewDcaEnAnomalie) : aucune ligne, COMME RIG v2, dont la requete de ce mode echoue toujours (colonne ACTDP_SANS_DOCUMENT absente
/// de la vue : Msg 207 sur RIG_DEV et RIG_RECETTE, rejoue le 03/12/2026, Serveur/Socle/EcransMain/LectureActes.cs), et la note le
/// dit. La date de cloture, la confidentialite et les anomalies (mode Bilan) restent donc vides. SANS serveur : la demonstration (Trouver, JeuDemo.Actes), marquee « exemple ». En
/// panne : le motif et aucune ligne.
/// Le geste « Définir le document comme (non) numérisable » d'un acte (menu de la grille de RIG v2) s'ecrit dans la base du greffe
/// par le serveur (<see cref="ModifierSansDocumentAsync"/>, Serveur/Socle/EcransMain/EcritureActes.cs) ; sans serveur, rien n'est
/// ecrit (plan « RIG v3 complet, mesuré par le banc du parcours complet », lot 10, 28/11/2026).
/// </summary>
public static partial class EcranActes
{
    /// <summary>La note d'une liste lue en base : ce qu'elle montre au juste.</summary>
    public const string NoteBase = "Base du greffe : les actes déposés depuis 2014 qui ne sont pas encore rangés dans la GED "
                                 + "(« Actes non numérisés ou manquants » de RIG v2).";

    /// <summary>La note de « Avec anomalie seulement » en base.</summary>
    public const string NoteAnomalies = "Les anomalies sont celles des bilans (mode Bilan de RIG v2) : RIG v2 n'en liste aucune, "
                                      + "sa recherche de ce mode échoue sur la base du greffe ; la liste reste vide ici aussi.";

    [JSInvokable("EcranActes.Trouver")]
    public static Task<VueActes> TrouverBase(CriteresActes criteres)
        => TrouverAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, criteres);

    /// <summary>Les actes du greffe <paramref name="greffe"/> (null serveur : la demonstration).</summary>
    public static async Task<VueActes> TrouverAsync(ClientServeur? serveur, string? greffe, CriteresActes c)
    {
        var recherche = new RechercheActes(c.CritActeCritere ?? "",
            (c.CritAbrege ?? "").Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
            c.CritTypeDepot ?? "", c.CritDu?.ToDateTime(TimeOnly.MinValue), c.CritAu?.ToDateTime(TimeOnly.MinValue),
            c.CritNonNumerisables, c.CritTopMax);
        var lu = await LectureEcransMain.LireAsync(serveur, greffe, "les actes", (s, g) =>
            s.EnvoyerAsync<RechercheActes, ActesLus>(RoutesEcransMain.Pour(RoutesActes.Actes, g), recherche));
        if (lu.Mode == LectureEcransMain.Demo) return Trouver(c);
        if (lu.Valeur is not { } v) return new VueActes([], [], lu.Mode, lu.Message);
        var categories = v.Categories.Select(k => new OptionActes(k.Code, k.Libelle)).ToArray();
        if (c.CritAnomalies) return new VueActes(categories, [], lu.Mode, NoteAnomalies, 0);
        return new VueActes(categories, [.. v.Lignes.Select((a, i) => Ligne(i + 1, a))], lu.Mode, NoteBase, v.Total);
    }

    /// <summary>« Définir le document comme non numérisable » (<paramref name="sansDocument"/> vrai) ou « numérisable » l'acte
    /// <paramref name="id"/> (LigneActe.Id).</summary>
    [JSInvokable("EcranActes.ModifierSansDocument")]
    public static Task<ResultatGeste> ModifierSansDocument(string id, bool sansDocument)
        => ModifierSansDocumentAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, id, sansDocument);

    /// <summary>Le geste sur <paramref name="serveur"/> et le greffe <paramref name="greffe"/> : sans eux, « Démonstration ».</summary>
    public static async Task<ResultatGeste> ModifierSansDocumentAsync(ClientServeur? serveur, string? greffe, string id, bool sansDocument)
    {
        if (serveur is null || string.IsNullOrWhiteSpace(greffe))
            return new ResultatGeste(false, $"{EcranGenere.Demonstration} : RIG n'est pas branché sur la base d'un greffe.") { SansEcrivain = true };
        return await EcranGenere.EnvoyerGesteAsync(serveur, greffe, RoutesEcransMain.Pour(RoutesActes.SansDocument, greffe),
            new GesteEcran(TypeGeste.Agir, [id?.Trim() ?? ""], new Dictionary<string, string>())
            {
                Nom = sansDocument ? RoutesActes.NonNumerisable : RoutesActes.Numerisable,
            });
    }

    private static string Jour(DateTime? d) => d?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) ?? "";

    private static LigneActe Ligne(int rang, ActeLu a)
        => new(rang, a.NumeroGestion, a.NumeroDepot, a.Designation, a.CategorieLibelle, a.Abrege, a.Description, Jour(a.DateDepot),
               Jour(a.DateActe), Cloture: "", Confidentiel: false, a.Demat, Anomalie: "", Numerisable: !a.SansDocument,
               Id: a.Id.ToString(CultureInfo.InvariantCulture));
}
