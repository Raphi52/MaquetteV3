using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « CORRIGER OU RATTACHER » (écran PROC_XLIENPC ; lot 10 du plan-30d57fd7, 31/12/2026) : ce qui a été mal rattaché ou mal saisi, une chose à la fois. Quatre sortes d'objets, une par groupe :
///   - une AFFAIRE et sa procédure collective ou sa prévention (XLIENPC, XLIENPR) ;
///   - un DÉPÔT et sa société, ou son exercice (CSDA, XXEXE) ;
///   - un PARAPHE (XPARAPH) ;
///   - un NUMÉRO à rendre à sa série (XNUMERO) : il se cherche, aucune liste ne le porte.
/// Le geste : EcrivainCorrections.cs. Écran : Pont/EcransGeneres/Corrections.cs.
/// </summary>
internal sealed class LecteurCorrections : IRechercheEcran, IFicheEcran
{
    public string Procedure => "PROC_XLIENPC";

    internal const string CritereNumero = LecteurSuppressions.CritereNumero, CritereNom = LecteurSuppressions.CritereNom, Section = "Correction", ChampMotif = LecteurSuppressions.ChampMotif,
        ChampLien = "Procédure ou prévention", ChampProcedures = "Au nom de ses parties", ChampDossier = "Dossier du dépôt", ChampExercice = "Exercice du dépôt", ChampExercices = "Exercices du dossier",
        ChampLivre = "Livre", ChampPages = "Nombre de pages", ChampPremier = "Premier numéro", ChampDernier = "Dernier numéro", ChampJour = "Date du paraphe", ChampAuteur = "Auteur du paraphe",
        ChampDesignation = "Désignation", ChampSupprimer = "Supprimer ce paraphe", ChampLiberer = LecteurSuppressions.ChampLiberer, ChampEmpeche = LecteurSuppressions.ChampEmpeche;

    internal const string Lien = "LIE", Depot = "DEP", Paraphe = "PAR", Numero = "NUM";

    /// <summary>Les séries que XNUMERO libère, dans l'ordre de ses champs, et ce qui porte leur numéro. Les 53 demandes depuis 2025 n'en ont libéré que quatre : RC1 (28), RDC (17), RD1 (6), RD2 (2).</summary>
    internal static readonly (string Serie, string Nom, string Usage)[] Series =
    [
        ("RD2", "Dépôt d'actes annexe", DuDepot), ("RD1", "Dépôt d'actes", DuDepot), ("RDC", "Dépôt de comptes annuels", DuDepot), ("RA4", "Dépôt de publicité", DuDepot),
        ("RC1", "Formalité", DeLaFormalite), ("RC6", "Formalité d'agent commercial", DeLaFormalite),
    ];
    private const string DuDepot = "SELECT TOP (1) s.NumeroGestion FROM rcs.Depot AS p LEFT JOIN rcs.Action AS a ON a.IdDepot = p.Id LEFT JOIN rcs.Dossier AS s ON s.Id = a.IdDossier WHERE p.NumeroDepot = @numero",
        DeLaFormalite = "SELECT TOP (1) s.NumeroGestion FROM rcs.InscriptionRegistre AS p LEFT JOIN rcs.Action AS a ON a.IdInscriptionRegistre = p.Id LEFT JOIN rcs.Dossier AS s ON s.Id = a.IdDossier WHERE p.NumeroChrono = @numero";

    public IReadOnlyCollection<string> Criteres { get; } = [CritereNumero, CritereNom];

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct) => ListerAsync(baseGreffe, null, null, null, plafond, ct);

    public Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
        => ListerAsync(baseGreffe, recherche.Texte, recherche.Critere(CritereNumero), recherche.Critere(CritereNom), plafond, ct);

    // Id, Numero, Autre (un second numero qui se cherche), Nom, Detail, Jour ; la nature du verrou.
    private static readonly (string Prefixe, string Groupe, string? Nature, string Source)[] _sources =
    [
        (Lien, "Affaires", DemandesRcs.Instance, """
            SELECT i.Id, i.NumeroRole AS Numero, ISNULL(p.NumeroProcedure, v.NumeroPrevention) AS Autre, i.NomCourant AS Nom,
                   CASE WHEN p.Id IS NOT NULL THEN CONCAT(N'liée à la procédure ', p.NumeroProcedure) WHEN v.Id IS NOT NULL THEN CONCAT(N'liée à la prévention ', v.NumeroPrevention) ELSE N'sans procédure ni prévention' END AS Detail,
                   CAST(i.DateSaisine AS date) AS Jour
            FROM pcol.Instance AS i LEFT JOIN pcol.ProcedureCollective AS p ON p.Id = i.IdProcedure LEFT JOIN pcol.Prevention AS v ON v.Id = i.IdPrevention
            """),
        (Depot, "Dépôts", null, """
            SELECT d.Id, d.NumeroDepot AS Numero, s.NumeroGestion AS Autre, ISNULL(n.Denomination, CONCAT(n.Patronyme, N' ', n.Prenom)) AS Nom,
                   CONCAT(N'dossier ', s.NumeroGestion, CASE WHEN x.Id IS NOT NULL THEN N' · exercice clos le ' + CONVERT(nvarchar(10), x.DateCloture, 103) END) AS Detail, d.DateDepot AS Jour
            FROM rcs.Depot AS d JOIN rcs.Action AS a ON a.IdDepot = d.Id JOIN rcs.Dossier AS s ON s.Id = a.IdDossier LEFT JOIN rcs.Identite AS n ON n.Id = s.IdIdentite LEFT JOIN rcs.Exercice AS x ON x.Id = d.IdExercice
            """),
        (Paraphe, "Paraphes", null, """
            SELECT p.PRPH_ID_PRPH AS Id, p.PRPH_NUM_PARAPHE AS Numero, CAST(NULL AS nvarchar(20)) AS Autre, p.PRPH_DESIGNATION AS Nom, p.PRPH_LIBELLE AS Detail, CAST(p.PRPH_DATE_PARAPHE AS date) AS Jour FROM v2.PARAPHE AS p
            """),
    ];

    private static async Task<LignesLues> ListerAsync(SqlConnection cn, string? texte, string? numero, string? nom, int plafond, CancellationToken ct)
    {
        var filtres = new List<string>();
        var parametres = new List<(string Nom, string Valeur)>();
        void Filtrer(string? valeur, string parametre, string filtre)
        {
            if (string.IsNullOrWhiteSpace(valeur)) return;
            filtres.Add(filtre);
            parametres.Add((parametre, FormeLigne.Contient(valeur.Trim())));
        }
        Filtrer(texte, "@texte", "(o.Numero LIKE @texte OR o.Autre LIKE @texte OR o.Nom LIKE @texte)");
        Filtrer(Colle(numero), "@numero", "(o.Numero LIKE @numero OR o.Autre LIKE @numero)");
        Filtrer(nom, "@nom", "o.Nom LIKE @nom");
        var ou = filtres.Count == 0 ? "" : $"WHERE {string.Join(" AND ", filtres)}";
        var lignes = new List<LigneLue>();
        // Un numero entier d'abord : c'est lui que l'agent a tape.
        foreach (var n in await NumerosAsync((sql, p) => LectureV2.LireAsync(cn, sql, ct, p), Colle(numero) ?? Colle(texte), ct))
            lignes.Add(new LigneLue(n.Numero, FormeLigne.Joindre(n.Nom, n.Porteur is null ? "à libérer" : "encore utilisé"), "Numéros", n.Porteur is null ? "AFaire" : "EnAttente", []) { Id = $"{Numero}{n.Serie}:{n.Numero}" });
        var total = lignes.Count;
        foreach (var (prefixe, groupe, nature, source) in _sources)
        {
            var verrou = nature is null ? "" : $"""
                OUTER APPLY (SELECT TOP (1) d.NumeroDemande FROM rcs.DemandeObjet AS x JOIN rcs.Demande AS d ON d.Id = x.IdDemande
                             WHERE x.{DemandesRcs.ColonneDe(nature)} = l.Id AND (d.EstEnCours = 1 OR d.Etat IN ('W', 'I', 'N')) ORDER BY d.Id) AS v
                """;
            var lues = await LectureEcran.LireAsync(cn, $"""
                SELECT l.*, {(nature is null ? "NULL" : "v.NumeroDemande")} AS Verrou FROM (SELECT TOP (@plafond) o.*, COUNT(*) OVER () AS Total FROM ({source}) AS o {ou} ORDER BY o.Id DESC) AS l
                {verrou} ORDER BY l.Id DESC
                """, r =>
                {
                    var (num, titre, tenue) = (FormeLigne.Texte(r, "Numero"), FormeLigne.Texte(r, "Nom"), FormeLigne.Texte(r, "Verrou"));
                    return new LigneLue(titre.Length > 0 ? titre : num, FormeLigne.Joindre($"{groupe[..^1]} {num}", FormeLigne.Texte(r, "Detail"), FormeLigne.DateDe(r, "Jour") is { } j ? $"du {FormeLigne.Date(j)}" : null,
                        tenue.Length > 0 ? $"tenue par la demande {tenue}" : null), groupe, tenue.Length > 0 ? "EnAttente" : "AFaire", [])
                    { Id = $"{prefixe}{FormeLigne.Texte(r, "Id")}" };
                }, ct, [new("@plafond", Math.Max(1, plafond / _sources.Length)), .. parametres.Select(p => new SqlParameter(p.Nom, p.Valeur))]);
            lignes.AddRange(lues.Lignes);
            total += lues.Total;
        }
        return new LignesLues([.. lignes], total);
    }

    private static string? Colle(string? texte) => texte?.Replace(" ", "", StringComparison.Ordinal) is { Length: > 0 } t ? t : null;

    /// <summary>L'année que porte un numéro : ses quatre ou deux premiers chiffres (B2025/000385, F25/000878).</summary>
    internal static int AnneeDe(string numero)
    {
        var tete = new string([.. numero.SkipWhile(c => !char.IsAsciiDigit(c)).TakeWhile(char.IsAsciiDigit)]);
        return tete.Length is 2 or 4 ? int.Parse(tete, CultureInfo.InvariantCulture) + (tete.Length == 2 ? 2000 : 0) : 0;
    }

    /// <summary>Les séries dont <paramref name="numero"/> a exactement la forme, et le dossier qui le porte encore ; vide si aucune.</summary>
    internal static async Task<List<(string Serie, string Numero, string Nom, string? Porteur)>> NumerosAsync(SuppressionEnCascade.Lire lire, string? numero, CancellationToken ct)
    {
        var trouves = new List<(string, string, string, string?)>();
        if (numero is null || AnneeDe(numero = numero.ToUpperInvariant()) is not (> 0 and var annee)) return trouves;
        var conformes = new HashSet<string>();
        await using (var r = await lire($"SELECT c.Type, c.Structure, c.Separateur, c.Jour AS Quantieme, c.Lettre, c.TailleChrono, c.CodageAnnee, c.CodeGreffe FROM num.Compteur AS c WHERE c.Annee = @annee AND c.Type IN ('{string.Join("', '", Series.Select(s => s.Serie))}')",
            new SqlParameter("@annee", annee)))
            while (await r.ReadAsync(ct))
                if (FormeLigne.Texte(r, "Structure").Length > 0 && AffaireSupprimable.NumeroConforme(r, numero, annee) && LongueurJuste(r, numero)) conformes.Add(FormeLigne.Texte(r, "Type"));
        foreach (var (serie, nom, usage) in Series.Where(s => conformes.Contains(s.Serie)))
        {
            await using var r = await lire(usage, new SqlParameter("@numero", numero));
            trouves.Add((serie, numero, nom, await r.ReadAsync(ct) ? FormeLigne.Texte(r, "NumeroGestion") : null));
        }
        return trouves;
    }

    // FonctionMoteur.TailleNumero : un numero plus court que sa serie n'est pas « correct » (ULT_VERXNUM.cls).
    private static bool LongueurJuste(SqlDataReader r, string numero)
        => numero.Length == FormeLigne.Texte(r, "Structure").Sum(c => c switch
        {
            'A' => Convert.ToInt32(r["CodageAnnee"], CultureInfo.InvariantCulture), 'C' => Convert.ToInt32(r["TailleChrono"], CultureInfo.InvariantCulture),
            'S' => FormeLigne.Texte(r, "Separateur").Length, 'L' => FormeLigne.Texte(r, "Lettre").Length, 'G' => FormeLigne.Texte(r, "CodeGreffe").Length, 'K' => 1, 'Q' => FormeLigne.Texte(r, "Quantieme").Length, _ => 0,
        });

    // ---- La fiche

    /// <summary>L'affaire et ce à quoi elle est liée.</summary>
    internal sealed record AffaireLiee(int Id, string Role, string Repertoire, string Nom, int? IdAffaire, string Procedure, string Prevention, string TypeAffaire, string Nature, DateTime? Saisine)
    {
        internal string Lien => Procedure.Length > 0 ? Procedure : Prevention;
    }

    internal static async Task<AffaireLiee?> AffaireAsync(SuppressionEnCascade.Lire lire, int id, CancellationToken ct)
    {
        await using var r = await lire("""
            SELECT i.NumeroRole, i.NumeroRepertoire, i.NomCourant, i.IdAffaire, p.NumeroProcedure, v.NumeroPrevention, ca.Libelle AS TypeAffaire, na.Libelle AS Nature, i.DateSaisine
            FROM pcol.Instance AS i LEFT JOIN pcol.ProcedureCollective AS p ON p.Id = i.IdProcedure LEFT JOIN pcol.Prevention AS v ON v.Id = i.IdPrevention
            LEFT JOIN pcol.TypeAffaire AS ca ON ca.Code = i.TypeAffaire LEFT JOIN pcol.NatureAffaire AS na ON na.Code = i.NatureAffaire WHERE i.Id = @id
            """, new SqlParameter("@id", id));
        if (!await r.ReadAsync(ct)) return null;
        string T(string c) => FormeLigne.Texte(r, c);
        return new(id, T("NumeroRole"), T("NumeroRepertoire"), T("NomCourant"), r["IdAffaire"] as int?, T("NumeroProcedure"), T("NumeroPrevention"), T("TypeAffaire"), T("Nature"), FormeLigne.DateDe(r, "DateSaisine"));
    }

    /// <summary>Le dépôt, son dossier et son exercice.</summary>
    internal sealed record DepotRattache(int Id, int IdAction, int IdDossier, int? IdExercice, string Numero, DateTime? Jour, string Gestion, string Nom, int Actes);

    internal static async Task<DepotRattache?> DepotAsync(SuppressionEnCascade.Lire lire, int id, CancellationToken ct)
    {
        await using var r = await lire("""
            SELECT TOP (1) a.Id AS IdAction, a.IdDossier, d.IdExercice, d.NumeroDepot, d.DateDepot, s.NumeroGestion, ISNULL(n.Denomination, CONCAT(n.Patronyme, N' ', n.Prenom)) AS Nom, (SELECT COUNT(*) FROM rcs.ActeDepose AS t WHERE t.IdDepot = d.Id) AS Actes
            FROM rcs.Depot AS d JOIN rcs.Action AS a ON a.IdDepot = d.Id JOIN rcs.Dossier AS s ON s.Id = a.IdDossier LEFT JOIN rcs.Identite AS n ON n.Id = s.IdIdentite WHERE d.Id = @id ORDER BY a.Id
            """, new SqlParameter("@id", id));
        return !await r.ReadAsync(ct) ? null : new(id, (int)r["IdAction"], (int)r["IdDossier"], r["IdExercice"] as int?, FormeLigne.Texte(r, "NumeroDepot"), FormeLigne.DateDe(r, "DateDepot"), FormeLigne.Texte(r, "NumeroGestion"),
            FormeLigne.Texte(r, "Nom"), (int)r["Actes"]);
    }

    /// <summary>Les exercices d'un dossier, du plus récent ; le nom que l'agent choisit est la date de clôture, avec l'ordre si deux exercices la partagent.</summary>
    internal static async Task<List<(int Id, string Nom, string Etat)>> ExercicesAsync(SuppressionEnCascade.Lire lire, int dossier, CancellationToken ct)
    {
        var exercices = new List<(int, string, string)>();
        await using var r = await lire("""
            SELECT x.Id, x.DateCloture, x.Ordre, COUNT(*) OVER (PARTITION BY x.DateCloture) AS Memes, STUFF((SELECT ', ' + d.NumeroDepot FROM rcs.Depot AS d WHERE d.IdExercice = x.Id ORDER BY d.Id FOR XML PATH(''), TYPE).value('.', 'nvarchar(max)'), 1, 2, '') AS Depots
            FROM rcs.Exercice AS x WHERE x.IdDossier = @dossier ORDER BY x.DateCloture DESC, x.Id DESC
            """, new SqlParameter("@dossier", dossier));
        while (await r.ReadAsync(ct))
            exercices.Add((r.GetInt32(0), $"{FormeLigne.Date(FormeLigne.DateDe(r, "DateCloture"))}{((int)r["Memes"] > 1 ? $" (n° {r.GetInt32(0)})" : "")}", FormeLigne.Texte(r, "Depots") is { Length: > 0 } d ? $"dépôt {d}" : "aucun dépôt"));
        return exercices;
    }

    internal const string LectureParaphe = """
        SELECT p.PRPH_NUM_PARAPHE AS Numero, p.PRPH_LIBELLE AS Livre, p.PRPH_NOMBRES_PAGES AS Pages, p.PRPH_NUMRO_PREMIERE AS Premier, p.PRPH_NUMERO_DERNIERE AS Dernier, p.PRPH_DATE_PARAPHE AS Jour, p.PRPH_AUTEUR_PARAPHE AS Auteur,
               p.PRPH_DESIGNATION AS Designation, d.NumeroDemande, d.Id AS IdDemande FROM v2.PARAPHE AS p LEFT JOIN rcs.Demande AS d ON d.Id = p.PRPH_ID_DMND WHERE p.PRPH_ID_PRPH = @id
        """;

    private static ChampFiche Saisie(string libelle, string valeur) => new(libelle, valeur) { Modifiable = true };

    public async Task<FicheEcran?> LireFicheAsync(SqlConnection baseGreffe, string id, DateTime maintenant, CancellationToken ct)
    {
        Task<SqlDataReader> Lire(string sql, params SqlParameter[] p) => LectureV2.LireAsync(baseGreffe, sql, ct, p);
        FicheEcran Fiche(string nom, IEnumerable<ChampFiche> correction, IEnumerable<string[]> enregistre, string? empeche = null)
            => new(Procedure, id, nom,
                [new(Section, empeche is null ? [Saisie(ChampMotif, ""), .. correction] : [LecteurGestesInscriptions.Tableau(ChampEmpeche, ["Raison"], [[empeche]])]),
                 new(LecteurSuppressions.SectionObjet, [LecteurGestesInscriptions.Tableau(LecteurSuppressions.ChampCaracteristiques, ["Rubrique", "Valeur"], enregistre.Where(c => c[1].Length > 0))])])
            { LectureSeule = empeche is not null, Motif = empeche };

        if (id.StartsWith(Numero, StringComparison.Ordinal))
        {
            var numeros = await NumerosAsync(Lire, id[(id.IndexOf(':', StringComparison.Ordinal) + 1)..], ct);
            if (numeros.FirstOrDefault(n => id == $"{Numero}{n.Serie}:{n.Numero}") is not { Serie: not null } n) return null;
            return Fiche(n.Numero, [], [["Numéro", n.Numero], ["Série", n.Nom]], n.Porteur is null ? null : $"Le numéro {n.Numero} est encore utilisé{(n.Porteur.Length > 0 ? $" par le dossier {n.Porteur}" : "")} : il ne se libère pas.");
        }
        if (id.Length <= 3 || !int.TryParse(id[3..], NumberStyles.None, CultureInfo.InvariantCulture, out var cle)) return null;
        switch (id[..3])
        {
            case Lien:
            {
                if (await AffaireAsync(Lire, cle, ct) is not { } a) return null;
                var proches = new List<string[]>();
                await using (var r = await Lire("""
                    SELECT TOP (20) t.Numero, t.Sorte, t.Nom, t.Jour FROM (
                        SELECT p.NumeroProcedure AS Numero, N'Procédure collective' AS Sorte, p.NomAffaire AS Nom, p.DateOuverture AS Jour FROM pcol.ProcedureCollective AS p
                        UNION ALL SELECT p.NumeroPrevention, N'Prévention', p.NomAffaire, p.DateOuverture FROM pcol.Prevention AS p) AS t
                    WHERE t.Nom IN (SELECT n.Denomination FROM pcol.PartieNommee AS n WHERE n.IdInstance = @id) ORDER BY t.Jour DESC, t.Numero DESC
                    """, new SqlParameter("@id", cle)))
                    while (await r.ReadAsync(ct)) proches.Add([FormeLigne.Texte(r, "Numero"), FormeLigne.Texte(r, "Sorte"), FormeLigne.Texte(r, "Nom"), FormeLigne.Date(FormeLigne.DateDe(r, "Jour"))]);
                return Fiche(a.Nom.Length > 0 ? a.Nom : a.Role, [Saisie(ChampLien, a.Lien), LecteurGestesInscriptions.Tableau(ChampProcedures, ["Numéro", "Nature", "Nom", "Ouverture"], proches)],
                    [["Numéro de rôle", a.Role], ["Répertoire général", a.Repertoire], ["Type d'affaire", a.TypeAffaire], ["Nature", a.Nature], ["Saisine du tribunal", FormeLigne.Date(a.Saisine)], ["Procédure collective", a.Procedure], ["Prévention", a.Prevention]],
                    await VerrouDemandeV2.MotifAsync(baseGreffe, null, "Affaire", DemandesRcs.Instance, cle.ToString(CultureInfo.InvariantCulture), ct));
            }
            case Depot:
            {
                if (await DepotAsync(Lire, cle, ct) is not { } d) return null;
                var exercices = await ExercicesAsync(Lire, d.IdDossier, ct);
                var actuel = exercices.FirstOrDefault(x => x.Id == d.IdExercice).Nom ?? "";
                return Fiche(d.Nom.Trim().Length > 0 ? d.Nom : d.Numero,
                    [Saisie(ChampDossier, d.Gestion), .. d.IdExercice is null ? Array.Empty<ChampFiche>() : [Saisie(ChampExercice, actuel),
                        LecteurGestesInscriptions.Tableau(ChampExercices, ["Clôture", "Dépôt"], exercices.Select(x => new[] { x.Nom, x.Etat })) with { Choix = ChampExercice }]],
                    [["Numéro de dépôt", d.Numero], ["Déposé le", FormeLigne.Date(d.Jour)], ["Dossier", d.Gestion], ["Exercice clos le", actuel], ["Pièces déposées", d.Actes.ToString(CultureInfo.InvariantCulture)]]);
            }
            case Paraphe:
            {
                await using var r = await Lire(LectureParaphe, new SqlParameter("@id", cle));
                if (!await r.ReadAsync(ct)) return null;
                string T(string c) => FormeLigne.Texte(r, c);
                return Fiche(T("Designation").Length > 0 ? T("Designation") : T("Numero"),
                    [Saisie(ChampLivre, T("Livre")), Saisie(ChampPages, T("Pages")), Saisie(ChampPremier, T("Premier")), Saisie(ChampDernier, T("Dernier")), Saisie(ChampJour, FormeLigne.DateFiche(FormeLigne.DateDe(r, "Jour"))),
                     Saisie(ChampAuteur, T("Auteur")), Saisie(ChampDesignation, T("Designation")), Saisie(ChampSupprimer, ""), Saisie(ChampLiberer, "")],
                    [["Numéro de paraphe", T("Numero")], ["Demande", T("NumeroDemande")]]);
            }
            default: return null;
        }
    }
}
