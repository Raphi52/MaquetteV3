using System.Globalization;
using RigV3.Contrats.Socle;

namespace RigV3Desktop.Pont;

/// <summary>Une alerte adressée à l'agent, telle que l'accueil la montre.</summary>
/// <param name="Niveau">« erreur », « avertissement » ou « information » (ALRTUTIL_CATEGORIE).</param>
/// <param name="Quand">L'heure si elle est d'aujourd'hui, sinon la date et l'heure (FORM_ACCUEIL.cs:1800-1805).</param>
/// <param name="Ouverte">Son texte est déplié.</param>
public sealed record AlerteAgentVue(int Id, string Libelle, string Texte, string Niveau, string Quand, bool Lue, bool Ouverte);

/// <summary>Les alertes de l'agent : la liste, et ce qu'en dit l'en-tête (non lues, la plus grave).</summary>
/// <param name="Note">La panne ou la lecture en cours, à la place de la liste ; null : la liste est celle de la base.</param>
/// <param name="Niveau">La marque de l'accueil tant qu'une alerte n'est pas lue : « erreur », « avertissement », « information » ; null sans.</param>
public sealed record AlertesAgentVue(string? Note, int NonLues, string? Niveau, AlerteAgentVue[] Lignes);

/// <summary>
/// L'ACCUEIL BRANCHÉ SUR LA BASE DU GREFFE (lot 3 du plan-78e3a1ea, 18/12/2026) : les chiffres clés (TRA-003), les alertes adressées à
/// l'agent (TRA-018) et les écrans du menu qu'il peut ouvrir (TRA-019), lus par les routes RoutesAccueil (Serveur/Socle/Accueil/ModuleAccueil.cs)
/// dans le greffe de la session, au démarrage puis chaque minute (SessionAccueil.Demarrer).
/// Sans serveur : les chiffres de la démonstration (MesuresPerf, JeuDemo), marqués « exemple » ; aucune alerte d'agent ; tout le menu.
/// Une panne ne montre jamais la démonstration : les derniers chiffres lus restent, avec leur heure ; sans eux, le motif.
/// </summary>
public sealed class DonneesAccueil
{
    // ---------------- Les sources : le serveur du greffe de la session ; un banc y branche les siennes.

    public Func<Task<LectureEcranMain<ChiffresAccueil>>> SourceChiffres { get; init; } = () => LireChiffresAsync(ClientServeur.Actif, SessionAgent.CodeGreffe);
    public Func<Task<LectureEcranMain<AlertesAgent>>> SourceAlertes { get; init; } = () => LireAlertesAsync(ClientServeur.Actif, SessionAgent.CodeGreffe);
    public Func<string[], Task<LectureEcranMain<DroitsDuMenu>>> SourceDroits { get; init; } = codes => LireDroitsAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, codes);
    public Func<int, bool, Task<LectureEcranMain<AlerteAgent>>> SourceMarque { get; init; } = (id, lue) => MarquerAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, id, lue);
    public Func<int, Task<LectureEcranMain<AlerteAgent>>> SourceAcquittement { get; init; } = id => AcquitterAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, id);

    public static Task<LectureEcranMain<ChiffresAccueil>> LireChiffresAsync(ClientServeur? s, string? greffe)
        => LectureEcransMain.LireAsync(s, greffe, "les chiffres du greffe", (c, g) => c.LireAsync<ChiffresAccueil>(RoutesAccueil.Pour(RoutesAccueil.Chiffres, g)));

    public static Task<LectureEcranMain<AlertesAgent>> LireAlertesAsync(ClientServeur? s, string? greffe)
        => LectureEcransMain.LireAsync(s, greffe, "vos alertes", (c, g) => c.LireAsync<AlertesAgent>(RoutesAccueil.Pour(RoutesAccueil.Alertes, g)));

    public static Task<LectureEcranMain<DroitsDuMenu>> LireDroitsAsync(ClientServeur? s, string? greffe, string[] codes)
        => LectureEcransMain.LireAsync(s, greffe, "vos droits sur le menu",
            (c, g) => c.EnvoyerAsync<FonctionsDuMenu, DroitsDuMenu>(RoutesAccueil.Pour(RoutesAccueil.Menu, g), new FonctionsDuMenu(codes)));

    public static Task<LectureEcranMain<AlerteAgent>> MarquerAsync(ClientServeur? s, string? greffe, int id, bool lue)
        => LectureEcransMain.LireAsync(s, greffe, "votre alerte",
            (c, g) => c.EnvoyerAsync<MarqueAlerte, AlerteAgent>(RoutesAccueil.Pour(RoutesAccueil.Lue, g, id), new MarqueAlerte(lue)));

    public static Task<LectureEcranMain<AlerteAgent>> AcquitterAsync(ClientServeur? s, string? greffe, int id)
        => LectureEcransMain.LireAsync(s, greffe, "votre alerte",
            (c, g) => c.EnvoyerAsync<object, AlerteAgent>(RoutesAccueil.Pour(RoutesAccueil.Acquitter, g, id), new { }));

    // ---------------- Ce qui a été lu

    private static LectureEcranMain<T> EnLecture<T>() where T : class => new("lecture", null, null, null);

    public LectureEcranMain<ChiffresAccueil> Chiffres { get; private set; } = EnLecture<ChiffresAccueil>();
    /// <summary>Quand <see cref="Chiffres"/> a été lu dans la base.</summary>
    public DateTime ChiffresLe { get; private set; }
    public LectureEcranMain<AlertesAgent> Alertes { get; private set; } = EnLecture<AlertesAgent>();
    public LectureEcranMain<DroitsDuMenu> Droits { get; private set; } = EnLecture<DroitsDuMenu>();

    /// <summary>L'alerte dont le texte est déplié ; null : aucune.</summary>
    public int? Ouverte { get; private set; }

    /// <summary>Le motif du dernier refus d'un geste (écran interdit, alerte introuvable) ; null : aucun.</summary>
    public string? Refus { get; private set; }

    /// <summary>La dernière relève, lancée au démarrage et chaque minute ; la vue suit à sa fin.</summary>
    public Task Releve { get; private set; } = Task.CompletedTask;

    public event Action? Change;

    public bool Demo => Chiffres.Mode == LectureEcransMain.Demo;

    /// <summary>Relit les chiffres, les alertes et les droits du menu (<paramref name="codesMenu"/>).</summary>
    public Task Relever(string[] codesMenu) => Releve = ReleverAsync(codesMenu);

    private async Task ReleverAsync(string[] codesMenu)
    {
        var (chiffres, alertes, droits) = (SourceChiffres(), SourceAlertes(), SourceDroits(codesMenu));
        Garder(await chiffres, l => Chiffres = l, Chiffres, () => ChiffresLe = DateTime.Now);
        Garder(await alertes, l => Alertes = l, Alertes, () => { });
        Garder(await droits, l => Droits = l, Droits, () => { });
        Change?.Invoke();
    }

    /// <summary>Une lecture qui échoue dans le même greffe garde la précédente et dit seulement sa panne.</summary>
    private static void Garder<T>(LectureEcranMain<T> lu, Action<LectureEcranMain<T>> poser, LectureEcranMain<T> avant, Action lue) where T : class
    {
        if (lu.Mode is not ("serveur" or LectureEcransMain.Demo) && avant.DuServeur && avant.Greffe == lu.Greffe)
        {
            poser(avant with { Mode = lu.Mode, Message = lu.Message });
            return;
        }
        poser(lu);
        if (lu.DuServeur) lue();
    }

    // ---------------- TRA-019 : le menu

    /// <summary>Les écrans du menu que l'agent n'a pas le droit d'ouvrir. Sans serveur ou tant que ses droits ne sont pas lus : aucun.</summary>
    public string[] Interdites => Droits.Valeur is { } d ? [.. d.Fonctions.Where(f => !f.Autorisee).Select(f => f.Code)] : [];

    /// <summary>L'agent peut-il ouvrir <paramref name="code"/> ? Sinon, le refus de RIG v2 est retenu pour la vue.</summary>
    public bool PeutOuvrir(string code)
    {
        Refus = Interdites.Contains(code, StringComparer.OrdinalIgnoreCase) ? DroitsDuMenu.Refus(code) : null;
        return Refus is null;
    }

    // ---------------- TRA-018 : les alertes de l'agent

    /// <summary>L'agent ouvre l'alerte : son texte se déplie et elle devient lue (_ExecuteAlerte, FORM_ACCUEIL.cs:1979-1985) ; la rouvrir la replie.</summary>
    public async Task OuvrirAlerteAsync(int id)
    {
        if (Ouverte == id) { Ouverte = null; Change?.Invoke(); return; }
        Ouverte = id;
        if (Trouver(id) is { LueLe: null }) await AppliquerAsync(SourceMarque(id, true), id);
        else Change?.Invoke();
    }

    /// <summary>« Marquer comme lue / non lue ».</summary>
    public Task BasculerLueAsync(int id) => AppliquerAsync(SourceMarque(id, Trouver(id)?.LueLe is null), id);

    /// <summary>« Marquer comme traitée » : l'alerte est acquittée et quitte la liste.</summary>
    public Task AcquitterAsync(int id) => AppliquerAsync(SourceAcquittement(id), id);

    private AlerteAgent? Trouver(int id) => Alertes.Valeur?.Alertes.FirstOrDefault(a => a.Id == id);

    private async Task AppliquerAsync(Task<LectureEcranMain<AlerteAgent>> geste, int id)
    {
        var lu = await geste;
        if (lu.Valeur is not { } alerte)
            Refus = lu.Message ?? "Cette alerte ne vous est plus adressée.";
        else if (Alertes.Valeur is { } liste)
        {
            Refus = null;
            Alertes = Alertes with
            {
                Valeur = new AlertesAgent([.. liste.Alertes.Where(a => a.Id != id || alerte.AcquitteeLe is null).Select(a => a.Id == id ? alerte : a)])
            };
            if (alerte.AcquitteeLe is not null && Ouverte == id) Ouverte = null;
        }
        Change?.Invoke();
    }

    public AlertesAgentVue? AlertesVue(DateTime maintenant)
    {
        if (Alertes.Mode == LectureEcransMain.Demo) return null;
        if (Alertes.Valeur is not { } v)
            return new AlertesAgentVue(Alertes.Mode == "lecture" ? "Lecture de vos alertes…" : Alertes.Message, 0, null, []);
        var nonLues = v.Alertes.Where(a => a.LueLe is null).ToArray();
        var niveau = nonLues.Length == 0 ? null
            : nonLues.Any(a => a.Categorie == CategoriesAlerteAgent.Erreur) ? "erreur"
            : nonLues.Any(a => a.Categorie == CategoriesAlerteAgent.Avertissement) ? "avertissement" : "information";
        return new AlertesAgentVue(Alertes.Mode == "serveur" ? Refus : Alertes.Message, nonLues.Length, niveau,
            [.. v.Alertes.Select(a => new AlerteAgentVue(a.Id, a.Libelle, a.Texte, Niveau(a.Categorie), Quand(a.CreeeLe, maintenant), a.LueLe is not null, Ouverte == a.Id))]);
    }

    private static string Niveau(string categorie) => categorie switch
    {
        CategoriesAlerteAgent.Erreur => "erreur",
        CategoriesAlerteAgent.Avertissement => "avertissement",
        _ => "information",
    };

    /// <summary>L'heure de l'alerte, précédée de sa date si elle n'est pas d'aujourd'hui ; sans heure, minuit ne s'écrit pas (FORM_ACCUEIL.cs:1800-1805).</summary>
    public static string Quand(DateTime le, DateTime maintenant)
    {
        var heure = le.TimeOfDay == TimeSpan.Zero ? "" : le.ToString("HH:mm", CultureInfo.InvariantCulture);
        return le.Date < maintenant.Date ? $"{le:dd/MM/yyyy} {heure}".Trim() : heure;
    }

    // ---------------- TRA-003 : les chiffres clés

    /// <summary>Ce que l'accueil dit de ses chiffres : « exemple » sans serveur, la lecture en cours, une panne, ou l'heure des derniers lus.</summary>
    public (string? Note, string? Detail) NoteChiffres()
        => Chiffres switch
        {
            { Mode: LectureEcransMain.Demo } => ("exemple", "Sans serveur, l'accueil montre des chiffres d'exemple."),
            { Mode: "lecture" } => ("Lecture des chiffres du greffe…", null),
            { Valeur: null } => ("Chiffres du greffe non lus", Chiffres.Message),
            { Mode: not "serveur" } => ($"chiffres de {ChiffresLe:HH} h {ChiffresLe:mm}", Chiffres.Message),
            _ => (null, null),
        };

    /// <summary>Les mesures de la tuile Performance et des chiffres « Dossiers traités » et « Hors délai légal ».</summary>
    public MesurePerf[] Mesures(Func<MesurePerf[]> demonstration)
        => Demo ? demonstration() : Chiffres.Valeur is { } c ? MesuresDe(c) : [];

    /// <summary>La liste du chiffre « Hors délai légal ».</summary>
    public HorsDelaiVue[] HorsDelai()
        => Demo
            ? [.. JeuDemo.DemandesHorsDelai().Select(d => new HorsDelaiVue(d.Dossier, d.Nom, JeuDemo.JoursDepuis(d), d.Numero, d.Creation))]
            : [.. (Chiffres.Valeur?.PlusAnciennes ?? []).Select(d => new HorsDelaiVue(d.Dossier, d.Nom, d.Jours, d.Numero, d.Creation.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)))];

    /// <summary>Le nombre de demandes hors délai ; null tant qu'il n'est pas lu.</summary>
    public int? NombreHorsDelai => Demo ? JeuDemo.DemandesHorsDelai().Length : Chiffres.Valeur?.HorsDelai;

    /// <summary>
    /// Le tableau de bord en mesures (MesurePerf : la valeur, la part de la barre, l'objectif, la couleur). RIG v2 montre à l'agent ses
    /// propres chiffres, ceux de tout le greffe au service CDG (<see cref="ChiffresAccueil.TousLesAgents"/>).
    ///   - « Dossiers traités » : les demandes validées depuis minuit ; la barre, la part de l'agent dans celles du greffe ;
    ///   - « Hors délai légal » : objectif 0 ; la barre, sa part des demandes à traiter ;
    ///   - une jauge par famille : la barre monte jusqu'au haut de la jauge de RIG v2 (son réglage), et sa couleur suit ses tranches, du rouge
    ///     (bas) au vert (haut) ; sous les formalités et les DCA, les réclamations et refus du jour.
    /// </summary>
    public static MesurePerf[] MesuresDe(ChiffresAccueil c)
    {
        var tous = c.TousLesAgents;
        int Pour(ChiffreAgentGreffe n) => tous ? n.Greffe : n.Agent;
        static int Part(int valeur, int plafond) => plafond <= 0 ? 0 : (int)Math.Clamp(valeur * 100.0 / plafond, 0, 100);

        var traites = Pour(c.Traites);
        var part = tous ? (c.Traites.Greffe > 0 ? 100 : 0) : Part(c.Traites.Agent, c.Traites.Greffe);
        var mesures = new List<MesurePerf>
        {
            new(MesuresPerf.LibelleTraites, traites.ToString("N0", Fr), part, "ok", part,
                tous ? "tout le greffe aujourd'hui" : $"greffe : {c.Traites.Greffe.ToString("N0", Fr)} aujourd'hui", part),
            new(MesuresPerf.LibelleHorsDelai, c.HorsDelai.ToString("N0", Fr), Part(c.HorsDelai, Math.Max(c.ATraiter, 1)),
                c.HorsDelai == 0 ? "ok" : "alerte", 0, "obj. 0", c.HorsDelai == 0 ? 100 : 0),
        };
        foreach (var f in c.Familles)
        {
            var valeur = tous ? f.Greffe : f.Agent;
            var echelle = tous ? f.EchelleGreffe : f.EchelleAgent;
            // La tranche de la jauge de RIG v2 (GraphiqueTableauDeBord._SetRanges) : rouge, orange, jaune, puis vert.
            var tranche = echelle <= 0 ? 0 : Math.Min(f.Tranches - 1, valeur * f.Tranches / echelle);
            var statut = tranche switch { 0 => "alerte", 1 => "action", 2 => "attente", _ => "ok" };
            var suite = f.Reclamations is { } r && f.Refus is { } o ? $" · réclamations {Pour(r)} · refus {Pour(o)}" : "";
            mesures.Add(new MesurePerf(f.Libelle, valeur.ToString("N0", Fr), Part(valeur, echelle), statut, 100, $"sur {echelle}{suite}", Part(valeur, echelle)));
        }
        return [.. mesures];
    }

    private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
}
