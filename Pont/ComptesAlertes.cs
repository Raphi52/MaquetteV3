using RigV3.Contrats.EcransMain;

namespace RigV3Desktop.Pont;

/// <summary>Ce que l'accueil dit de ses comptes, à côté du total.</summary>
/// <param name="Connus">Il y a des comptes à montrer ; faux : la note les remplace, jamais un zéro ni un exemple.</param>
/// <param name="Note">« exemple », « lecture… », « non comptés », de quand datent les comptes ; null : rien à dire.</param>
/// <param name="Detail">Le motif, en infobulle.</param>
public sealed record ComptesVue(bool Connus, string? Note, string? Detail);

/// <summary>
/// LES COMPTES DE L'ACCUEIL : « 182 dossiers attendent », la liste par famille, les pastilles de la barre du bas (plan-000b8029,
/// 17/12/2026). Lus dans la base du greffe de la session (RoutesAlertes, Serveur/Socle/EcransMain/LectureAlertes.cs) au démarrage puis
/// chaque minute (SessionAccueil.ReleveComptes). Sans serveur : la démonstration (CatalogueAlertes.NombreDemo), marquée « exemple ».
/// Une panne ne montre jamais un chiffre de démonstration : l'accueil garde ses derniers comptes et dit de quand ils datent.
/// </summary>
/// <param name="Mode">Celui de LectureEcransMain, ou « lecture » tant que la première n'est pas revenue.</param>
/// <param name="Lus">Les derniers comptes lus dans ce greffe ; null : aucun.</param>
/// <param name="Le">Quand ils l'ont été.</param>
public sealed record ComptesAlertes(string Mode, string? Message, string? Greffe, AlertesLues? Lus, DateTime Le)
{
    /// <summary>Rien n'est encore revenu.</summary>
    public static readonly ComptesAlertes EnLecture = new("lecture", null, null, null, default);

    /// <summary>Les comptes du greffe de la session.</summary>
    public static Task<LectureEcranMain<AlertesLues>> Lire() => LireAsync(ClientServeur.Actif, SessionAgent.CodeGreffe);

    public static Task<LectureEcranMain<AlertesLues>> LireAsync(ClientServeur? serveur, string? greffe)
        => LectureEcransMain.LireAsync(serveur, greffe, "les dossiers en attente", (s, g) => s.LireAsync<AlertesLues>(RoutesEcransMain.Pour(RoutesAlertes.Alertes, g)));

    /// <summary>L'état après la lecture <paramref name="lu"/>. Un serveur qui ne répond plus ne retire pas les comptes déjà lus dans ce greffe.
    /// Les comptes datent de leur calcul par le serveur (EXP-013, AlertesLues.CalculesLe), sinon de leur lecture.</summary>
    public ComptesAlertes Apres(LectureEcranMain<AlertesLues> lu, DateTime maintenant)
        => lu.Mode == "erreur" && Lus is not null && lu.Greffe == Greffe
            ? this with { Mode = lu.Mode, Message = lu.Message }
            : new(lu.Mode, lu.Message, lu.Greffe, lu.Valeur, lu.Valeur?.CalculesLe?.ToLocalTime() ?? maintenant);

    public bool Demo => Mode == LectureEcransMain.Demo;

    /// <summary>Les alertes à montrer. Celle des reprises à valider n'a jamais eu d'exemple : sans serveur, elle ne s'affiche pas.</summary>
    public AlerteGreffe[] Alertes(AlertesGreffe sonde)
        => Demo ? [.. sonde.Relever().Where(a => a.Id != IdReprises)]
         : Lus is null ? []
         : sonde.Relever(Lus.Comptes.Where(c => c.Nombre is not null).ToDictionary(c => c.Code, c => c.Nombre!.Value));

    private static readonly string IdReprises = CatalogueAlertes.IdentifiantDe(CatalogueAlertes.Types.Single(t => t.Code == CatalogueAlertes.CodeReprisesAValider));

    public ComptesVue Vue()
    {
        if (Demo) return new(true, "exemple", "Sans serveur, l'accueil montre des chiffres d'exemple.");
        if (Mode == "lecture") return new(false, "Lecture des dossiers en attente…", null);
        if (Lus is null) return new(false, "Dossiers en attente non comptés", Message);
        if (Mode != "serveur") return new(true, $"comptés à {Le:HH} h {Le:mm}", Message);
        string[] sans = [.. Lus.Comptes.Where(c => c.Nombre is null).Select(c => CatalogueAlertes.Types.First(t => t.Code == c.Code)).Select(t => NouvelAccueil.NomCourt(t) ?? t.Titre)];
        return sans.Length == 0 ? new(true, null, null)
            : new(true, sans.Length == 1 ? "1 liste non comptée" : $"{sans.Length} listes non comptées", $"La base du greffe n'a pas répondu à temps pour : {string.Join(", ", sans)}. Nouvel essai dans une minute.");
    }
}
