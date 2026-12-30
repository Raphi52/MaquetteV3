namespace RigV3Desktop.Pont;

// ============================================================
// LE NOUVEL ACCUEIL (conv-2630, 16/12/2026) : ni menu de gauche, ni grille de
// tuiles. Il s'ouvre sur la grille de widgets de l'agent (WidgetsAccueil.cs,
// conv-2689), au-dessus d'un dock : une pastille par operation du terrain, ses
// ecrans et ce qui y attend. Le total en attente ouvre la liste par famille.
//
// Il ne releve RIEN lui-meme : il range autrement ce que SessionAccueil tient
// deja (alertes, taches, mesures, journal, actualites, menu). Le rendu est
// web/src/accueil/nouveau/. L'ancien accueil reste entier : AccueilEtat.
// AncienAccueil choisit celui que l'agent voit (reglages de l'accueil).
// ============================================================

/// <summary>Un type de dossiers en attente : une alerte du catalogue qui compte au moins un dossier.</summary>
/// <param name="Id">L'identifiant de l'alerte : le geste « alerte » ouvre son ecran.</param>
/// <param name="Nom">Son nom court, qui tient sur une ligne du dock.</param>
/// <param name="Gravite">3 a relancer (un delai est passe), 2 a reprendre (rejet, erreur, regularisation), 1 a traiter.</param>
public sealed record AttenteVue(string Id, string Nom, int Nombre, int Gravite);

/// <summary>Une famille d'alertes (« Corrections ») et ses types en attente.</summary>
public sealed record FamilleVue(string Code, string Nom, AttenteVue[] Attentes)
{
    /// <summary>La categorie du catalogue : ce que renvoie le geste « repli » du widget des alertes.</summary>
    public string Categorie { get; init; } = "";

    /// <summary>Repliee dans le widget des alertes comme dans la tuile « A traiter » (AccueilEtat.CategoriesRepliees) : un seul repli pour les deux accueils.</summary>
    public bool Repliee { get; init; }
}

/// <summary>Un ecran du menu, avec ce qui attend dedans (les alertes dont il est la destination).</summary>
public sealed record EcranAttendVue(string Code, string Nom, string Detail, bool Favori, AttenteVue[] Attentes)
{
    /// <summary>L'operation d'une entree qui ouvre son ecran sur un groupe (EntreeMenu.Groupe, plan-2e5c5f29 lot 1) : son clic la renvoie
    /// avec le code. Null pour une entree ordinaire et pour un favori.</summary>
    public string? Operation { get; init; }
}

/// <summary>Une operation du terrain et ses ecrans visibles pour ce login.</summary>
/// <param name="Domaine">La teinte du menu (rcs, jud, surv, compta) : la couleur de sa pastille.</param>
public sealed record OperationVue(string Nom, string Domaine, EcranAttendVue[] Ecrans);

/// <summary>Tout ce que montre le nouvel accueil ; null dans la vue quand l'agent garde l'ancien.</summary>
/// <param name="Equipe">Les derniers gestes de l'equipe ; null pour un compte qui ne les voit pas (JournalActions.VisiblePour).</param>
public sealed record NouvelAccueilVue(FamilleVue[] Familles, OperationVue[] Operations, EcranAttendVue[] Favoris,
                                      GesteVue[]? Equipe, ActualiteVue[] Actualites, MesureVue[] Mesures)
{
    /// <summary>La grille de l'agent et ce que lisent ses widgets (WidgetsAccueil.cs) ; null hors de SessionAccueil.</summary>
    public WidgetsVue? Widgets { get; init; }

    /// <summary>Les mesures de la performance sont celles de la démonstration (sans serveur) : le widget le dit ; branché, elles sont celles de
    /// la base du greffe (TRA-003, Pont/ChiffresAccueil.cs). Vrai hors de SessionAccueil, comme avant.</summary>
    public bool MesuresExemple { get; init; } = true;

    /// <summary>Ce que l'accueil dit de ses comptes : le widget des alertes montre la note tant qu'ils ne sont pas connus.</summary>
    public ComptesVue Comptes { get; init; } = new(true, null, null);

    /// <summary>Le fond uni a la place de l'image du theme (AccueilEtat.FondUni), vide pour l'image.</summary>
    public string FondUni { get; init; } = string.Empty;

    /// <summary>La matiere des panneaux choisie dans les reglages (AccueilEtat.Panneaux) : « theme », « clair », « sombre » ou « verre ».</summary>
    public string Panneaux { get; init; } = AccueilEtat.PanneauxParDefaut;

    /// <summary>Le jeu d'icones choisi dans la popup des themes (AccueilEtat.Icones).</summary>
    public string Icones { get; init; } = "or";

    /// <summary>La taille des textes, en pour cent de la taille normale (AccueilEtat.TailleTextes).</summary>
    public int TailleTextes { get; init; } = 100;

    /// <summary>Celle des icones, de meme (AccueilEtat.TailleIcones).</summary>
    public int TailleIcones { get; init; } = 100;
}

public static class NouvelAccueil
{
    /// <summary>Les familles dans l'ordre du catalogue : leur code et leur nom, court et accentue.</summary>
    private static readonly (string Categorie, string Code, string Nom)[] Familles =
    [
        (CatalogueAlertes.Arrivees,      "arrivees",      "Arrivées"),
        (CatalogueAlertes.Formalites,    "formalites",    "Formalités"),
        (CatalogueAlertes.Notifications, "notifications", "Notifications"),
        (CatalogueAlertes.Das,           "das",           "DAS"),
        (CatalogueAlertes.Dca,           "dca",           "DCA"),
        (CatalogueAlertes.Corrections,   "corrections",   "Corrections"),
        (CatalogueAlertes.Surveillances, "surveillances", "Surveillances"),
        (CatalogueAlertes.Divers,        "divers",        "Divers")
    ];

    /// <summary>Le nom court d'une alerte, par son CODE_ALERTE : le titre de la feuille metier (« Condition suspensive
    /// d'immatriculation au RM > 30 jours ») ne tient pas sur une ligne du dock. Une alerte sans nom ici garde son titre
    /// (tests/NouvelAccueilCheck verifie que tout le catalogue en a un).</summary>
    private static readonly Dictionary<int, string> NomsCourts = new()
    {
        [243] = "IMR à numériser",          [236] = "DAS qualifiés",             [245] = "IMR réclamées",
        [235] = "IMR qualifiées",           [270] = "Autres formalités",         [216] = "Sans événements",
        [282] = "Occultation d'adresse",    [217] = "Régularisations",           [251] = "Réclamations payées",
        [33]  = "Réclamations > 15 jours",  [231] = "Radiations d'office 90P",   [165] = "Agréments > 25 jours",
        [37]  = "Entre greffes",            [63]  = "Rejetées ou en erreur",     [191] = "BRIS en attente",
        [261] = "Dépôts d'actes",           [181] = "Régularisations",           [190] = "Commandes web",
        [213] = "Actes non numérisés",      [36]  = "Comptes à déposer",         [59]  = "Régularisations",
        [55]  = "Rejets de chiffres",       [212] = "Bilans non numérisés",      [185] = "Rejets Infogreffe",
        [31]  = "Rejets Bodacc RCS",        [30]  = "Casier judiciaire",         [32]  = "Rejets Kbis",
        [127] = "Contrôles Bodacc",         [223] = "Reprises à valider",        [35]  = "Suspensions > 25 jours",
        [279] = "Suspensions > 30 jours",   [210] = "Divergences > 1 mois",      [38]  = "Demandes interrompues",
        [252] = "Erreurs d'envoi mail"
    };

    /// <summary>Le nom d'une mesure de la performance, accentue : son libelle (MesuresPerf) est aussi la CLE des mesures
    /// masquees dans accueil.json, il ne change donc pas.</summary>
    private static readonly Dictionary<string, string> NomsMesures = new()
    {
        [MesuresPerf.LibelleTraites]   = "Dossiers traités",
        [MesuresPerf.LibelleHorsDelai] = "Hors délai légal",
        ["Pieces numerisees"]          = "Pièces numérisées",
        ["Delai moyen"]                = "Délai moyen"
    };

    /// <summary>Le nom court d'un type d'alerte du catalogue, ou null s'il n'en a pas.</summary>
    public static string? NomCourt(TypeAlerte type)
        => type.Code is int code && NomsCourts.TryGetValue(code, out var nom) ? nom : null;

    /// <summary>Par identifiant d'alerte ; l'alerte des fiches en conflit vient du serveur, pas du catalogue.</summary>
    private static readonly Dictionary<string, string> NomParId = CatalogueAlertes.Types
        .Where(t => NomCourt(t) is not null)
        .Select(t => (Id: CatalogueAlertes.IdentifiantDe(t), Nom: NomCourt(t)!))
        .Append((Id: SessionAccueil.IdAlerteConflits, Nom: "Fiches en conflit"))
        .ToDictionary(x => x.Id, x => x.Nom);

    private static AttenteVue Attente(AlerteGreffe a)
        => new(a.Id, NomParId.GetValueOrDefault(a.Id, a.Titre), a.Nombre, Math.Max(1, a.Gravite));

    /// <summary>Ce qui attend dans une liste d'alertes : celles qui comptent au moins un dossier, la plus grave puis la plus lourde en tete.</summary>
    private static AttenteVue[] Attentes(IEnumerable<AlerteGreffe> alertes)
        => alertes.Where(a => a.Nombre > 0).OrderByDescending(a => a.Gravite).ThenByDescending(a => a.Nombre)
                  .Select(Attente).ToArray();

    /// <summary>La vue du nouvel accueil, rangee depuis ce que la session tient deja.</summary>
    /// <param name="repliee">La categorie d'alertes est-elle repliee ; sans lui, aucune ne l'est.</param>
    public static NouvelAccueilVue Vue(AlerteGreffe[] alertes, IEnumerable<MomentMenu> operations,
        Func<MomentMenu, EntreeMenu[]> ecransVisibles, IReadOnlyList<EntreeMenu> favoris, GesteVue[]? equipe,
        ActualiteVue[] actualites, MesureVue[] mesures, Func<string, bool>? repliee = null)
    {
        var codesFavoris = favoris.Select(f => f.Code).ToHashSet(StringComparer.Ordinal);
        // Les alertes d'un ecran attendent sous son entree sans groupe : une entree a groupe (« Ordonnances du juge-commissaire ») ne les
        // compte pas une seconde fois dans son operation.
        EcranAttendVue Ecran(EntreeMenu e, string? operation)
            => new(e.Code, e.Libelle, e.Detail, codesFavoris.Contains(e.Code), e.Groupe is null ? Attentes(alertes.Where(a => a.Cible == e.Code)) : [])
               { Operation = e.Groupe is null ? null : operation };

        return new NouvelAccueilVue(
            Familles.Select(f => new FamilleVue(f.Code, f.Nom, Attentes(alertes.Where(a => a.Categorie == f.Categorie))) { Categorie = f.Categorie, Repliee = repliee?.Invoke(f.Categorie) ?? false })
                    .Where(f => f.Attentes.Length > 0)
                    .OrderByDescending(f => f.Attentes.Sum(a => a.Nombre))
                    .ToArray(),
            operations.Select(o => new OperationVue(o.Titre, o.Teinte, ecransVisibles(o).Select(e => Ecran(e, o.Titre)).ToArray())).ToArray(),
            favoris.Select(e => Ecran(e, null)).ToArray(),
            equipe, actualites,
            mesures.Select(m => m with { Libelle = NomsMesures.GetValueOrDefault(m.Libelle, m.Libelle) }).ToArray());
    }
}
