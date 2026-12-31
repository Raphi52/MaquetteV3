using System.Globalization;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;

namespace RigV3Desktop.Pont;

/// <summary>
/// Un depot, aux champs de l'ecran (web/src/ecrans/EcranCoffreFort.tsx, DepotCoffre) ; dates aaaa-mm-jj, null sans date.
/// <paramref name="ATransmettre"/> : faux pour un depot de l'historique de RIG v2 (DEMAT_CFEC : il est parti) ; null en
/// demonstration (l'ecran le deduit de ses exemples).
/// </summary>
public sealed record DepotCoffre(string Code, string Abrege, string Destinataire, string Coffre, string TypeDecision, string Etat,
                                 string Statut, string? EnvoiInfogreffe, string? ArInfogreffe, string? ArDestinataire,
                                 string? LectureDestinataire, string? TraitementRig, string? AvisDepotCoffre, string CodeDepot,
                                 string Erreur, string[] Historique, string NomDocument, bool? ATransmettre)
{
    /// <summary>« A transmettre » : le nom de l'affaire, et le jour de l'evenement ou de la decision ; vides dans l'historique.</summary>
    public string Affaire { get; init; } = "";
    public string? Jour { get; init; }
}

/// <summary>La liste « A transmettre » du <paramref name="Du"/> au <paramref name="Au"/> (aaaa-mm-jj ; null : aucune transmission n'a encore eu lieu, la date est a dire).</summary>
public sealed record VueATransmettre(string Mode, string? Message, DepotCoffre[] Depots, int Total, string? Du, string? Au);

/// <summary>Ce que l'ecran Coffre-fort affiche, et d'ou (Pont/LectureEcranMain.cs).</summary>
public sealed record VueCoffreFort(string Mode, string? Message, DepotCoffre[] Depots, int Total);

/// <summary>
/// L'entree de l'ecran « Coffre-fort » (PROC_COFFRE_FORT). Plan « RIG v3 100 % fonctionnel », lot 20 (27/11/2026), sur la marche
/// du lot 17. L'ecran n'avait pas de pont : ses depots de demonstration sont dans le .tsx.
///
/// Branche au serveur, « Deja transmis » montre l'HISTORIQUE des depots de RIG v2 (DEMAT_CFEC, Serveur/Socle/EcransMain/
/// LectureCoffreFort.cs : requete, colonnes et couleurs d'OPE_RECHERCHE_HISTORIQUE / OPE_RESULTAT_HISTORIQUE citees).
/// « A transmettre » montre les documents du greffe que leurs destinataires n'ont pas encore (TransmissionCoffreFort.cs, lot 20 du
/// plan-30d57fd7, 31/12/2026), et « Transmettre » en cree les depots. « Date envoi infogreffe » et l'historique : les envois de la V3
/// (base commune) et les dates du depot. L'ecran n'appelle jamais le coffre-fort, un SERVICE EXTERNE : l'envoi est au service du serveur, eteint
/// par defaut. Le geste « Re-transmettre » de RIG v2 (des depots deja transmis) s'ecrit dans la
/// base du greffe par le serveur (<see cref="RelancerTransmissionAsync"/>, Serveur/Socle/EcransMain/EcritureCoffreFort.cs : etat « 2 -
/// Traite par le greffe », que le service du coffre-fort reprend) ; sans serveur, rien n'est ecrit (plan « RIG v3 complet, mesuré par
/// le banc du parcours complet », lot 10, 28/11/2026). SANS serveur : mode « demo », aucun depot (l'ecran garde ses exemples,
/// marques). En panne : le motif et aucun depot.
/// </summary>
public static class EcranCoffreFort
{
    [JSInvokable("EcranCoffreFort.Depots")]
    public static Task<VueCoffreFort> Depots() => DepotsAsync(ClientServeur.Actif, SessionAgent.CodeGreffe);

    /// <summary>Les depots du greffe <paramref name="greffe"/> (null serveur : la demonstration).</summary>
    public static async Task<VueCoffreFort> DepotsAsync(ClientServeur? serveur, string? greffe)
    {
        var lu = await LectureEcransMain.LireAsync(serveur, greffe, "les dépôts au coffre-fort", (s, g) =>
            s.LireAsync<DepotsCoffreLus>(RoutesEcransMain.Pour(RoutesCoffreFort.Depots, g)));
        if (lu.Valeur is not { } v) return new VueCoffreFort(lu.Mode, lu.Message, [], 0);
        return new VueCoffreFort(lu.Mode, null, [.. v.Lignes.Select(Depot)], v.Total);
    }

    /// <summary>Les documents a transmettre ; sans date, depuis la derniere transmission jusqu'a aujourd'hui.</summary>
    [JSInvokable("EcranCoffreFort.ATransmettre")]
    public static Task<VueATransmettre> ATransmettre(string? du, string? au) => ATransmettreAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, du, au);

    public static async Task<VueATransmettre> ATransmettreAsync(ClientServeur? serveur, string? greffe, string? du, string? au)
    {
        var bornes = string.Join('&', new[] { ("du", du), ("au", au) }.Where(b => !string.IsNullOrWhiteSpace(b.Item2)).Select(b => $"{b.Item1}={Uri.EscapeDataString(b.Item2!.Trim())}"));
        var lu = await LectureEcransMain.LireAsync(serveur, greffe, "les documents à transmettre au coffre-fort", (s, g) =>
            s.LireAsync<DepotsATransmettre>(RoutesEcransMain.Pour(RoutesCoffreFort.ATransmettre, g) + (bornes.Length > 0 ? "?" + bornes : "")));
        if (lu.Valeur is not { } v) return new VueATransmettre(lu.Mode, lu.Message, [], 0, null, null);
        return new VueATransmettre(lu.Mode, null, [.. v.Lignes.Select(l => new DepotCoffre(l.Cle, l.Numero, l.NomDestinataire, l.Coffre, l.Nature,
            l.Erreur.Length > 0 ? "Ne peut pas partir" : "À transmettre", l.Erreur.Length > 0 ? "alerte" : "attente", null, null, null, null, null, null, "", l.Erreur, [],
            string.Join(" - ", new[] { l.LibelleNature, l.Objet }.Where(t => t.Length > 0)), ATransmettre: true) { Affaire = l.Affaire, Jour = Iso(l.Jour) })], v.Total, Iso(v.Du), Iso(v.Au));
    }

    /// <summary>« Transmettre » les documents <paramref name="cles"/> (DepotCoffre.Code de la liste « A transmettre »).</summary>
    [JSInvokable("EcranCoffreFort.Transmettre")]
    public static Task<ResultatGeste> Transmettre(string[] cles) => TransmettreAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, cles);

    public static Task<ResultatGeste> TransmettreAsync(ClientServeur? serveur, string? greffe, string[] cles)
        => EnvoyerAsync(serveur, greffe, cles, RoutesCoffreFort.ATransmettre, RoutesCoffreFort.Transmettre);

    /// <summary>« Re-transmettre » les depots <paramref name="ids"/> (DepotCoffre.Code) de l'historique.</summary>
    [JSInvokable("EcranCoffreFort.RelancerTransmission")]
    public static Task<ResultatGeste> RelancerTransmission(string[] ids)
        => RelancerTransmissionAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, ids);

    /// <summary>Le geste sur <paramref name="serveur"/> et le greffe <paramref name="greffe"/> : sans eux, « Démonstration ».</summary>
    public static Task<ResultatGeste> RelancerTransmissionAsync(ClientServeur? serveur, string? greffe, string[] ids)
        => EnvoyerAsync(serveur, greffe, ids, RoutesCoffreFort.Retransmission, RoutesCoffreFort.Retransmettre);

    private static async Task<ResultatGeste> EnvoyerAsync(ClientServeur? serveur, string? greffe, string[] ids, string route, string nom)
    {
        if (serveur is null || string.IsNullOrWhiteSpace(greffe))
            return new ResultatGeste(false, $"{EcranGenere.Demonstration} : RIG n'est pas branché sur la base d'un greffe.") { SansEcrivain = true };
        return await EcranGenere.EnvoyerGesteAsync(serveur, greffe, RoutesEcransMain.Pour(route, greffe),
            new GesteEcran(TypeGeste.Agir, [.. (ids ?? []).Select(i => i?.Trim() ?? "")], new Dictionary<string, string>())
            {
                Nom = nom,
            });
    }

    private static DepotCoffre Depot(DepotCoffreLu d)
    {
        // L'etat comme la grille de RIG v2 : code, puis « - libelle » ou « - erreur » (OPE_RESULTAT_HISTORIQUE.cs:310-314).
        var etat = d.Etat + " - " + (d.Erreur.Length > 0 ? d.Erreur : d.LibelleEtat);
        var destinataire = string.Join(" - ", new[] { d.TypeDestinataire, d.AbregeDestinataire }.Where(t => t.Length > 0));
        return new DepotCoffre(d.Id.ToString(CultureInfo.InvariantCulture), d.Entite,
            d.NomDestinataire.Length > 0 ? d.NomDestinataire : destinataire, d.Coffre, TypeDecision: d.Nature, etat, Statut(d),
            Iso(d.Envois.FirstOrDefault(e => e.PartiLe is not null)?.PartiLe), Iso(d.ReceptionAr), Iso(d.AccuseReception), Iso(d.Lecture), Iso(d.TraitementRig), Iso(d.Depot),
            d.IdentifiantDepot, d.Erreur, Historique(d), d.NomDocument, ATransmettre: false);
    }

    /// <summary>Ce qui est arrive au depot, du plus recent au plus ancien ; le meme jour, l'ordre du circuit.</summary>
    internal static string[] Historique(DepotCoffreLu d)
    {
        var faits = new List<(DateTime Le, int Rang, string Texte)>();
        void Fait(DateTime? le, int rang, string texte) { if (le is { } l) faits.Add((l, rang, texte)); }
        Fait(d.TraitementRig, 0, "traité par le greffe");
        foreach (var e in d.Envois)
        {
            Fait(e.PrepareLe, 1, e.Erreur.Length > 0 ? $"préparation refusée : {e.Erreur}" : e.Fichier.Length > 0 ? $"mis dans le fichier {e.Fichier}" : "prêt à partir");
            Fait(e.PartiLe, 2, "parti chez Infogreffe");
        }
        Fait(d.ReceptionAr, 3, "accusé de réception d'Infogreffe");
        Fait(d.Depot, 4, "déposé dans le coffre");
        Fait(d.AccuseReception, 5, "accusé de réception du destinataire");
        Fait(d.Lecture, 6, "lu par le destinataire");
        return [.. faits.OrderByDescending(f => f.Le.Date).ThenByDescending(f => f.Rang).ThenByDescending(f => f.Le)
            .Select(f => $"{f.Le.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)} — {f.Texte}")];
    }

    /// <summary>
    /// La couleur de la ligne dans RIG v2 (OPE_RESULTAT_HISTORIQUE.cs:356-358), dans son ordre : 8 ou 9 rouge ; 3 ou 4 vert ; puis,
    /// si elle n'est pas rouge, sans date de depot orange (meme un 3 ou 4). Les autres restent sans couleur (« » : point gris).
    /// </summary>
    internal static string Statut(DepotCoffreLu d)
    {
        var code = d.Etat.Length > 0 ? d.Etat[0] : ' ';
        if (code is '8' or '9') return "alerte";
        if (d.Depot is null) return "attente";
        return code is '3' or '4' ? "ok" : "";
    }

    private static string? Iso(DateTime? d) => d?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
