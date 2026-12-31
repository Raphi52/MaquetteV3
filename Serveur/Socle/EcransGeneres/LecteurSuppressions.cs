using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « SUPPRIMER UNE AFFAIRE, UNE PROCÉDURE… » (écran PROC_XXAFF ; lot 10 du plan-30d57fd7, 31/12/2026) : un seul écran pour les suppressions de RIG v2 qui se font une à une. La liste mêle les
/// sortes d'objets (<see cref="ObjetsSupprimables"/>), une par groupe ; la fiche dit ce qui disparaît, ce qui reste et ce qui l'empêche. Le geste : EcrivainSuppressions.cs. Écran : Pont/EcransGeneres/Corrections.cs.
/// </summary>
internal sealed class LecteurSuppressions : IRechercheEcran, IFicheEcran
{
    public string Procedure => "PROC_XXAFF";

    internal const string CritereNumero = "Numéro", CritereNom = "Nom",
        Section = "Suppression", ChampMotif = "Motif", ChampLiberer = "Libérer le numéro", ChampEmpeche = "Ce qui l'empêche", ChampDisparait = "Ce qui disparaît", ChampReste = "Ce qui reste",
        ChampNumeros = "Numéros à libérer", SectionObjet = "Ce que le greffe a enregistré", ChampCaracteristiques = "Caractéristiques", ChampParties = "Parties";

    public IReadOnlyCollection<string> Criteres { get; } = [CritereNumero, CritereNom];

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct) => ListerAsync(baseGreffe, null, null, null, plafond, ct);

    public Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
        => ListerAsync(baseGreffe, recherche.Texte, recherche.Critere(CritereNumero), recherche.Critere(CritereNom), plafond, ct);

    /// <summary>Les plus récents de chaque sorte, à parts égales : une recherche précise les donne tous.</summary>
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
        Filtrer(texte, "@texte", "(o.Numero LIKE @texte OR o.Nom LIKE @texte)");
        Filtrer(numero?.Replace(" ", "", StringComparison.Ordinal), "@numero", "o.Numero LIKE @numero");
        Filtrer(nom, "@nom", "o.Nom LIKE @nom");
        var ou = filtres.Count == 0 ? "" : $"WHERE {string.Join(" AND ", filtres)}";
        var lignes = new List<LigneLue>();
        var total = 0;
        foreach (var sorte in ObjetsSupprimables.Toutes)
        {
            var lues = await LectureEcran.LireAsync(cn, $"""
                SELECT l.*, v.NumeroDemande AS Verrou FROM (
                    SELECT TOP (@plafond) o.*, COUNT(*) OVER () AS Total FROM ({sorte.Source}) AS o {ou} ORDER BY o.Id DESC) AS l
                OUTER APPLY (SELECT TOP (1) d.NumeroDemande FROM rcs.DemandeObjet AS x JOIN rcs.Demande AS d ON d.Id = x.IdDemande
                             WHERE x.{DemandesRcs.ColonneDe(sorte.Nature)} = l.Id AND (d.EstEnCours = 1 OR d.Etat IN ('W', 'I', 'N')) ORDER BY d.Id) AS v
                ORDER BY l.Id DESC
                """, r => Ligne(sorte, r), ct, [new("@plafond", Math.Max(1, plafond / ObjetsSupprimables.Toutes.Count)), .. parametres.Select(p => new SqlParameter(p.Nom, p.Valeur))]);
            lignes.AddRange(lues.Lignes);
            total += lues.Total;
        }
        return new LignesLues([.. lignes], total);
    }

    private static LigneLue Ligne(ObjetSupprimable sorte, SqlDataReader r)
    {
        var (numero, nom, verrou) = (FormeLigne.Texte(r, "Numero"), FormeLigne.Texte(r, "Nom"), FormeLigne.Texte(r, "Verrou"));
        return new LigneLue(nom.Length > 0 ? nom : numero.Length > 0 ? numero : "Sans nom",
            FormeLigne.Joindre(numero.Length > 0 ? $"{sorte.Mot} {numero}" : $"{sorte.Mot} sans numéro", FormeLigne.Texte(r, "Precision"), FormeLigne.DateDe(r, "Jour") is { } j ? $"du {FormeLigne.Date(j)}" : null,
                verrou.Length > 0 ? $"tenue par la demande {verrou}" : null),
            sorte.Groupe, verrou.Length > 0 ? "EnAttente" : "AFaire", [])
        { Id = $"{sorte.Prefixe}{FormeLigne.Texte(r, "Id")}" };
    }

    public async Task<FicheEcran?> LireFicheAsync(SqlConnection baseGreffe, string id, DateTime maintenant, CancellationToken ct)
    {
        if (ObjetsSupprimables.De(id) is not var (sorte, n)) return null;
        var examen = await sorte.ExaminerAsync((sql, p) => LectureV2.LireAsync(baseGreffe, sql, ct, p), n, ct);
        if (examen is null) return null;
        var verrou = await VerrouDemandeV2.MotifAsync(baseGreffe, null, sorte.Mot, sorte.Nature, n.ToString(CultureInfo.InvariantCulture), ct);
        string[] empeche = verrou is null ? [.. examen.Raisons] : [verrou, .. examen.Raisons];
        var suppression = new List<ChampFiche>();
        if (empeche.Length > 0) suppression.Add(LecteurGestesInscriptions.Tableau(ChampEmpeche, ["Raison"], empeche.Select(x => new[] { x })));
        else
        {
            suppression.Add(new ChampFiche(ChampMotif, "") { Modifiable = true });
            if (examen.Numeros.Count > 0) suppression.Add(new ChampFiche(ChampLiberer, "oui") { Modifiable = true });
            suppression.Add(LecteurGestesInscriptions.Tableau(ChampDisparait, ["Élément", "Nombre"], [[examen.Quoi, "1"], .. examen.Disparait]));
            if (examen.Numeros.Count > 0) suppression.Add(LecteurGestesInscriptions.Tableau(ChampNumeros, ["Numéro", "Année"], examen.Numeros.Select(x => new[] { x.Numero, examen.Annee.ToString(CultureInfo.InvariantCulture) })));
        }
        if (examen.Reste.Count > 0) suppression.Add(LecteurGestesInscriptions.Tableau(ChampReste, ["Élément", "Ce qu'il devient"], examen.Reste));
        var objet = new List<ChampFiche> { LecteurGestesInscriptions.Tableau(ChampCaracteristiques, ["Rubrique", "Valeur"], examen.Caracteristiques.Where(c => c[1].Length > 0)) };
        if (examen.Parties.Count > 0) objet.Add(LecteurGestesInscriptions.Tableau(ChampParties, ["Qualité", "Nom"], examen.Parties));
        return new FicheEcran(Procedure, id, examen.Nom.Length > 0 ? examen.Nom : examen.Quoi, [new(Section, [.. suppression]), new(SectionObjet, [.. objet])])
        {
            LectureSeule = empeche.Length > 0,
            Motif = empeche.Length > 0 ? $"{examen.Quoi} ne peut pas être supprimée : {(empeche.Length == 1 ? "une raison l'empêche, dite" : $"{empeche.Length} raisons l'empêchent, dites")} ci-dessous." : null,
        };
    }
}

/// <summary>Ce que l'examen d'un objet dit avant sa suppression ; le geste le refait dans sa transaction.</summary>
internal sealed record ExamenSuppression(string Processus, string Quoi, string Numero, string Nom)
{
    internal List<string[]> Caracteristiques { get; } = [];
    internal List<string[]> Parties { get; } = [];
    /// <summary>Pourquoi l'objet ne se supprime pas ; vide : il peut l'être.</summary>
    internal List<string> Raisons { get; } = [];
    internal SuppressionEnCascade.Plan? Plan { get; set; }
    /// <summary>Ce qui part en plus du plan (le dossier judiciaire que plus rien ne nomme).</summary>
    internal List<string[]> EnPlus { get; } = [];
    internal IEnumerable<string[]> Disparait => [.. Plan?.Disparait ?? [], .. EnPlus];
    internal List<string[]> Reste { get; } = [];
    /// <summary>Les numéros rendus à leur série, l'année étant celle de l'objet.</summary>
    internal List<(string Serie, string Numero)> Numeros { get; } = [];
    internal int Annee { get; set; }
    internal DateTime? Ouverture { get; init; }
    /// <summary>La demande qui garde la trace : son nom, son numéro indicatif, ses numéros, comme RIG v2.</summary>
    internal (string? Nom, string Indicatif, string Numeros, int? Affaire) Demande { get; set; }
    /// <summary>Le numéro de cette demande, une fois écrite.</summary>
    internal string Trace { get; set; } = "";
    /// <summary>Le motif écrit avec le numéro rendu.</summary>
    internal string Explication { get; init; } = "";
    /// <summary>Le dossier judiciaire à effacer après l'affaire, s'il n'en porte plus d'autre.</summary>
    internal int? DossierJudiciaire { get; set; }

    /// <summary>Les raisons que RIG v2 ne nomme pas : une ligne que rien n'autorise à effacer. Celles déjà dites avec leurs mots ne le sont pas deux fois.</summary>
    internal void CompleterRaisons(params string[] dejaDites)
    {
        foreach (var (element, nombre) in Plan!.Refus.Where(r => !dejaDites.Contains(r.Element))) Raisons.Add($"{element} : {nombre}. À traiter avant la suppression.");
    }
}

/// <summary>Une sorte d'objet que l'écran supprime : sa liste, son examen, et ce que RIG v2 fait autour de la cascade.</summary>
internal abstract class ObjetSupprimable
{
    internal abstract string Prefixe { get; }
    internal abstract string Groupe { get; }
    internal abstract string Mot { get; }
    /// <summary>La nature de l'objet dans les demandes (<see cref="DemandesRcs"/>) : son verrou, ses demandes.</summary>
    internal abstract string Nature { get; }
    internal abstract string Table { get; }
    /// <summary>La liste : Id, Numero, Nom, Precision, Jour.</summary>
    internal abstract string Source { get; }
    internal abstract Task<ExamenSuppression?> ExaminerAsync(SuppressionEnCascade.Lire lire, int id, CancellationToken ct);
    /// <summary>Ce qui se met à jour avant d'effacer : au moins les demandes.</summary>
    internal virtual Task AvantAsync(GesteEnCours geste, int id, ExamenSuppression examen, CancellationToken ct) => MarquerDemandesAsync(geste, id, ct);
    /// <summary>Les rangées des anciennes tables qui nomment l'objet : la table, sa colonne ; avec une mise à jour, la rangée d'une décision est détachée au lieu d'être effacée.</summary>
    internal virtual IReadOnlyList<(string Table, string Colonne, string? Mise)> Anciennes => [];

    private protected static readonly (string, string, string?) DocumentSigne = ("v2.OODRIVE_DOCUMENT_SIGNE", "OODDS_ID_DCJDC", "OODDS_ID_DCJDC = NULL");

    private protected static SqlParameter Id(int id) => new("@id", id);
    private protected static int Entier(SqlDataReader r, string colonne) => r[colonne] is DBNull ? 0 : Convert.ToInt32(r[colonne], CultureInfo.InvariantCulture);
    private protected static bool Oui(SqlDataReader r, string colonne) => Entier(r, colonne) != 0;

    /// <summary>Les tables de l'ancienne organisation que cette base porte.</summary>
    internal static async Task<HashSet<string>> AnciennesTablesAsync(SuppressionEnCascade.Lire lire, CancellationToken ct)
    {
        var noms = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        await using var r = await lire("SELECT t.name FROM sys.tables AS t JOIN sys.schemas AS s ON s.schema_id = t.schema_id WHERE s.name = 'v2'");
        while (await r.ReadAsync(ct)) noms.Add($"v2.{r.GetString(0)}");
        return noms;
    }

    /// <summary>Les demandes du guichet que l'objet a eues : elles restent. Une demande facturée garde son état (RIG v2 2026.6.6, #2619), les autres passent « Supprimée ».</summary>
    private protected async Task DemandesAsync(SuppressionEnCascade.Lire lire, int id, ExamenSuppression examen, CancellationToken ct)
    {
        await using var r = await lire($"""
            SELECT d.NumeroDemande, d.Nom, d.CodeFonction, CASE WHEN {Gardee("d")} THEN 1 ELSE 0 END AS Gardee, CASE WHEN {Facturee("d")} THEN 1 ELSE 0 END AS Facturee
            FROM rcs.Demande AS d WHERE d.Id IN (SELECT IdDemande FROM rcs.DemandeObjet WHERE {DemandesRcs.ColonneDe(Nature)} = @id) ORDER BY d.Id
            """, Id(id));
        while (await r.ReadAsync(ct))
            examen.Reste.Add([FormeLigne.Joindre($"Demande {FormeLigne.Texte(r, "NumeroDemande")}", FormeLigne.Texte(r, "CodeFonction"), FormeLigne.Texte(r, "Nom")),
                Oui(r, "Facturee") ? "Gardée telle quelle : elle est facturée" : Oui(r, "Gardee") ? "Gardée telle quelle : elle porte aussi sur une procédure" : "Marquée « Supprimée »"]);
    }

    private protected static string Facturee(string demande) => $"EXISTS (SELECT 1 FROM v2.FACTURE AS f WHERE f.FACTU_NUM_DEMANDE = {demande}.NumeroDemande)";
    /// <summary>La demande garde son état.</summary>
    private protected virtual string Gardee(string demande) => Facturee(demande);

    /// <summary>Les demandes passent « Supprimée », sauf celles que <see cref="Gardee"/> garde.</summary>
    private protected Task MarquerDemandesAsync(GesteEnCours geste, int id, CancellationToken ct) => geste.EcrireAsync(
        $"UPDATE rcs.Demande SET Etat = 'X', EstEnCours = 0 WHERE Id IN (SELECT IdDemande FROM rcs.DemandeObjet WHERE {DemandesRcs.ColonneDe(Nature)} = @id) AND NOT ({Gardee("rcs.Demande")})", ct, Id(id));

    /// <summary>Un document numérisé porte cet objet (GED).</summary>
    private protected static string Numerise(string type, string id) => $"CASE WHEN EXISTS (SELECT 1 FROM v2.VIDIGED_INDEX AS g WHERE g.VGIDX_TYPE_ENTITE = '{type}' AND g.VGIDX_ID_ENTITE = {id}) THEN 1 ELSE 0 END";
    private protected const string RaisonNumerise = "Un document numérisé lui est rattaché : retirez d'abord ce lien dans « Documents judiciaires ».";

    // Ce qu'une procédure, une prévention et une mesure ont en commun (ULT_KNOTSUPPC, ULT_KNOTSUPPRV, ULT_KNOTSUPMES).

    private protected static ExamenSuppression Neuf(string processus, string quoi, string numero, string nom, DateTime? jour, string serie, string demande, int? affaire = null)
    {
        var e = new ExamenSuppression(processus, quoi, numero, nom)
        {
            // L'année du numéro, celle que RIG v2 rend (AnneeASupprimer = Left(numéro, 4)).
            Annee = numero.Length >= 4 && int.TryParse(numero[..4], NumberStyles.None, CultureInfo.InvariantCulture, out var a) ? a : jour?.Year ?? 0,
            Demande = (demande, numero, "", affaire), Explication = $"{processus}: suppression {numero}", Ouverture = jour,
        };
        if (numero.Length > 0) e.Numeros.Add((serie, numero));
        return e;
    }

    private protected static string FacturesDuClient(string client)
        => $"(SELECT COUNT(*) FROM v2.FACTURE AS f WHERE f.FACTU_ID_CLIEN = {client}) AS Factures, (SELECT COUNT(*) FROM v2.VENTILATION AS v WHERE v.VENTI_ID_CLIEN = {client}) AS Encaissements";

    private protected static void Compter(ExamenSuppression e, SqlDataReader r)
    {
        if (Oui(r, "Factures")) e.Raisons.Add("Son compte client porte une ou plusieurs factures : elles s'annulent d'abord par un avoir.");
        else if (Oui(r, "Encaissements")) e.Raisons.Add("Son compte client porte un ou plusieurs encaissements : ils s'annulent d'abord.");
    }

    private protected static void Dire(ExamenSuppression e, string element, string raison) { if (e.Plan!.Refus.Any(x => x.Element == element)) e.Raisons.Add(raison); }

    private protected static void VerifierAnnee(ExamenSuppression e)
    {
        if (e.Ouverture is { } o && e.Numero.Length >= 4 && o.Year != e.Annee) e.Raisons.Add($"L'année de son ouverture ({o.Year}) n'est pas celle de son numéro {e.Numero}.");
    }
}

internal static class ObjetsSupprimables
{
    internal static readonly IReadOnlyList<ObjetSupprimable> Toutes = [new AffaireSupprimable(), new ProcedureSupprimable(), new PreventionSupprimable(), new MesureSupprimable(), new RelanceSupprimable()];

    /// <summary>La sorte et l'identifiant que porte la ligne « AFF123 » ; null si elle n'en désigne pas.</summary>
    internal static (ObjetSupprimable Sorte, int Id)? De(string id)
        => Toutes.FirstOrDefault(s => id.StartsWith(s.Prefixe, StringComparison.Ordinal)) is { } sorte && int.TryParse(id[sorte.Prefixe.Length..], NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? (sorte, n) : null;
}

/// <summary>
/// Une affaire (XXAFF), une affaire de prévention (XXAFFPR). SOURCE : RIG v2 2026.6.6, Instance.CanDeleteInstance (Instance.cs:4154-4250) et DeleteCascade (:4255-4700), ULT_KNOTSUPPXX.cls (#2242) ;
/// PROC_XXAFF.Designer.cs:75 pour les séries, OPE_INSTANCE_LIBERER_NUM_METIER.cs:44-108 pour les numéros.
/// </summary>
internal sealed class AffaireSupprimable : ObjetSupprimable
{
    internal override string Prefixe => "AFF";
    internal override string Groupe => "Affaires";
    internal override string Mot => "Affaire";
    internal override string Nature => DemandesRcs.Instance;
    internal override string Table => "pcol.Instance";

    private const string Series = "('JRCT', 'JRIP', 'JRJC', 'JROP', 'JRPC', 'JRREF', 'JRDD', 'JRMDE', 'JRORC', 'JRPR', 'JRMC')";

    internal override string Source => $"""
        SELECT i.Id, i.NumeroRole AS Numero, i.NomCourant AS Nom, ca.Libelle AS [Precision], CAST(i.DateSaisine AS date) AS Jour
        FROM pcol.Instance AS i JOIN pcol.TypeAffaire AS ca ON ca.Code = i.TypeAffaire WHERE ca.SerieRole IN {Series}
        """;

    internal override IReadOnlyList<(string Table, string Colonne, string? Mise)> Anciennes { get; } =
    [
        DocumentSigne,
        ("v2.DESTINATAIRES_EDITIONS_LOT2", "DESED_ID_INSTN", null), ("v2.DEMEURE_RCS", "DEMRCS_ID_INSTN", null), ("v2.DEMAT_RPJC_ENR", "RPJCE_ID_INSTN", null),
        ("v2.VIDIGED_DJ", "VGDDJ_ID_INSTN", null), ("v2.WEB_DEMANDE", "WDMND_ID_INSTN", null),
    ];

    // La demande porte aussi sur une procédure ou une prévention : elle vit sans l'affaire (Instance.cs:4603-4619).
    private protected override string Gardee(string demande) => $"({Facturee(demande)} OR EXISTS (SELECT 1 FROM rcs.DemandeObjet AS o WHERE o.IdDemande = {demande}.Id AND (o.IdProcedure IS NOT NULL OR o.IdPrevention IS NOT NULL)))";

    private static readonly string Lecture = $"""
        SELECT i.NumeroRole AS Role, i.NomCourant, i.NumeroRepertoire, i.DateSaisine AS Saisine, i.DateEnrolement, i.IdAffaire, ca.Libelle AS TypeAffaire, ca.SerieRole, na.Libelle AS Nature,
               nm.Structure, nm.Separateur, nm.Jour AS Quantieme, nm.Lettre, nm.TailleChrono, nm.CodageAnnee, nm.CodeGreffe,
               i.IdDossierJudiciaire, dj.Numero AS NumeroDossier, (SELECT COUNT(*) FROM pcol.Instance AS o WHERE o.IdDossierJudiciaire = i.IdDossierJudiciaire) AS AffairesDuDossier,
               pc.NumeroProcedure, pr.NumeroPrevention, m.NumeroRole AS RoleMere,
               CASE WHEN EXISTS (SELECT 1 FROM v2.VIDIGED_INDEX AS g WHERE g.VGIDX_TYPE_ENTITE = 'INSTANCE' AND (g.VGIDX_ID_ENTITE = i.Id OR g.VGIDX_ID_ENTITE = i.IdInstancePrincipale
                                 OR g.VGIDX_ID_ENTITE IN (SELECT f.Id FROM pcol.Instance AS f WHERE f.IdInstancePrincipale = i.Id))) THEN 1 ELSE 0 END AS Ged,
               (SELECT COUNT(*) FROM pcol.Decision AS d WHERE d.IdInstance = i.Id AND d.TypeDecision IS NOT NULL AND d.NumeroRepertoire IS NOT NULL) AS AuRepertoire,
               (SELECT COUNT(*) FROM pcol.Decision AS d WHERE d.IdInstance = i.Id AND d.TypeDecision IS NOT NULL AND EXISTS (SELECT 1 FROM v2.DOCUMENT_DOSSIER AS dd WHERE dd.DCMDS_VALEUR_ID_METIER = d.Id)) AS Redigees,
               (SELECT COUNT(*) FROM pcol.Decision AS d JOIN v2.VIDIGED_INDEX AS g ON g.VGIDX_ID_DCJDC = d.Id WHERE d.IdInstance = i.Id AND d.TypeDecision IS NOT NULL) AS DecisionsNumerisees,
               (SELECT COUNT(*) FROM pcol.Decision AS d WHERE d.IdInstance = i.Id AND d.TypeDecision IS NOT NULL AND (d.IdAppelDelibere IS NOT NULL OR d.IdAppelPrononce IS NOT NULL)) AS DecisionsAppelees,
               (SELECT COUNT(*) FROM fac.LigneDemandeTresor AS t JOIN pcol.Decision AS d ON d.Id = t.IdDecision WHERE d.IdInstance = i.Id) AS Tresor,
               (SELECT COUNT(*) FROM pcol.DepotProcedure AS dp JOIN pcol.Evenement AS e ON e.Id = dp.IdEvenement WHERE e.IdInstance = i.Id) AS Depots,
               (SELECT ISNULL(SUM(au.ARTUT_MONTANT_TTC), 0) FROM v2.ARTICLE_UTILISE AS au WHERE au.ARTUT_ID_AFFRE = i.IdAffaire) AS Factures,
               (SELECT ISNULL(SUM(ve.VENTI_MONTANT), 0) FROM v2.VENTILATION AS ve WHERE ve.VENTI_ID_AFFRE = i.IdAffaire) AS Provisions,
               STUFF((SELECT ', ' + f.NumeroRole FROM pcol.Instance AS f WHERE f.IdInstancePrincipale = i.Id ORDER BY f.Id FOR XML PATH(''), TYPE).value('.', 'nvarchar(max)'), 1, 2, '') AS RolesFilles,
               STUFF((SELECT ', ' + ISNULL(ms.NumeroMesure, N'sans numéro') FROM pcol.Mesure AS ms JOIN pcol.Decision AS d ON d.Id = ms.IdDecision WHERE d.IdInstance = i.Id ORDER BY ms.Id FOR XML PATH(''), TYPE).value('.', 'nvarchar(max)'), 1, 2, '') AS Mesures,
               CASE WHEN i.IdCreance IS NULL THEN 0 ELSE 1 END AS Creance
        FROM pcol.Instance AS i JOIN pcol.TypeAffaire AS ca ON ca.Code = i.TypeAffaire LEFT JOIN pcol.NatureAffaire AS na ON na.Code = i.NatureAffaire
        LEFT JOIN pcol.DossierJudiciaire AS dj ON dj.Id = i.IdDossierJudiciaire LEFT JOIN pcol.Instance AS m ON m.Id = i.IdInstancePrincipale
        LEFT JOIN pcol.ProcedureCollective AS pc ON pc.Id = i.IdProcedure LEFT JOIN pcol.Prevention AS pr ON pr.Id = i.IdPrevention
        OUTER APPLY (SELECT TOP (1) c.Structure, c.Separateur, c.Jour, c.Lettre, c.TailleChrono, c.CodageAnnee, c.CodeGreffe FROM num.Compteur AS c WHERE c.Type = ca.SerieRole AND c.Annee = YEAR(i.DateSaisine) ORDER BY c.Id DESC) AS nm
        WHERE i.Id = @id AND ca.SerieRole IN {Series}
        """;

    internal override async Task<ExamenSuppression?> ExaminerAsync(SuppressionEnCascade.Lire lire, int id, CancellationToken ct)
    {
        ExamenSuppression e;
        await using (var r = await lire(Lecture, Id(id)))
        {
            if (!await r.ReadAsync(ct)) return null;
            string T(string colonne) => FormeLigne.Texte(r, colonne);
            var (role, serie, saisine, repertoire) = (T("Role"), T("SerieRole"), FormeLigne.DateDe(r, "Saisine"), T("NumeroRepertoire"));
            var prevention = serie is "JRPR" or "JRMC";
            var processus = prevention ? "XXAFFPR" : "XXAFF";
            e = new ExamenSuppression(processus, $"L'affaire {(role.Length > 0 ? role : "sans numéro")}", role, T("NomCourant"))
            {
                Annee = saisine?.Year ?? 0, Explication = $"{processus}: suppression instance {role}",
                // Le nom de la demande tel que RIG v2 l'écrit : 24 demandes XXAFF et 4 XXAFFPR lues dans RIG_DEV le 31/12/2026.
                Demande = prevention ? ($"Instance {role} supprimee", role, $"{role} {repertoire}".Trim(), null) : ($"Instance  supprimée : {role}", role, "", null),
            };
            e.Caracteristiques.AddRange([["Numéro de rôle", role], ["Répertoire général", repertoire], ["Type d'affaire", T("TypeAffaire")], ["Nature", T("Nature")], ["Saisine du tribunal", FormeLigne.Date(saisine)],
                ["Enrôlement", FormeLigne.Date(FormeLigne.DateDe(r, "DateEnrolement"))], ["Dossier judiciaire", T("NumeroDossier")], ["Procédure collective", T("NumeroProcedure")], ["Prévention", T("NumeroPrevention")]]);
            Raisonner(e, r, role, saisine);
            if (repertoire.Length > 0) e.Numeros.Add(("JGAFF", repertoire));
            if (role.Length > 0) e.Numeros.Add((serie, role));
            if (r["IdDossierJudiciaire"] is int dossier && Entier(r, "AffairesDuDossier") == 1)
            {
                e.DossierJudiciaire = dossier;
                e.EnPlus.Add([$"Dossier judiciaire {T("NumeroDossier")}, qui n'a pas d'autre affaire", "1"]);
                if (T("NumeroDossier") is { Length: > 0 } numero) e.Numeros.Add(("JRDSJ", numero));
            }
        }
        await using (var r = await lire("SELECT ISNULL(q.Libelle, p.QualitePartie) AS Qualite, p.Denomination FROM pcol.PartieNommee AS p LEFT JOIN pcol.QualitePartie AS q ON q.Code = p.QualitePartie WHERE p.IdInstance = @id ORDER BY p.Ordre, p.Id", Id(id)))
            while (await r.ReadAsync(ct)) e.Parties.Add([FormeLigne.Texte(r, "Qualite"), FormeLigne.Texte(r, "Denomination")]);
        // Une injonction de déposer les comptes : sa relance part avec elle (relances IDCA) ; les autres relances restent, sans l'affaire.
        var injonctions = new List<(string, int, string)>();
        await using (var r = await lire("SELECT Id FROM rcs.Relance WHERE IdInstance = @id AND TypeRelance = 'IDCA'", Id(id)))
            while (await r.ReadAsync(ct)) injonctions.Add(("rcs.Relance", r.GetInt32(0), "Relances de l'injonction de déposer les comptes"));
        e.Plan = await SuppressionEnCascade.PreparerAsync(lire, Table, id, ct, [.. injonctions]);
        foreach (var d in e.Plan.Detachees) e.Reste.Add([$"{d.Element} : {d.Ids.Length}", d.Suite]);
        e.CompleterRaisons("Affaires jointes", "Dépôts", "Demande au Trésor", "Mesures");
        await DemandesAsync(lire, id, e, ct);
        return e;
    }

    /// <summary>Les raisons de CanDeleteInstance, dans son ordre, dites avec les mots de la V3 (RIG v2 nomme ses codes : « Vous devez la supprimer en MJUD »).</summary>
    private static void Raisonner(ExamenSuppression e, SqlDataReader r, string role, DateTime? saisine)
    {
        if (Oui(r, "Ged")) e.Raisons.Add(RaisonNumerise);
        if (Oui(r, "Redigees") || Oui(r, "AuRepertoire")) e.Raisons.Add("Elle contient une décision inscrite au répertoire ou déjà rédigée : la décision se supprime d'abord, dans « Modifier une instance ».");
        else if (Oui(r, "DecisionsNumerisees")) e.Raisons.Add("Un document numérisé est rattaché à sa décision : retirez d'abord ce lien dans « Documents judiciaires ».");
        else if (Oui(r, "DecisionsAppelees")) e.Raisons.Add("Elle contient une décision rendue à une audience : la décision se supprime d'abord, dans « Modifier une instance ».");
        if (Oui(r, "Tresor")) e.Raisons.Add("Une de ses décisions est dans une demande de paiement au Trésor : l'affaire ne peut pas être supprimée.");
        if (Oui(r, "Depots")) e.Raisons.Add("Elle contient un ou plusieurs dépôts : ils se suppriment d'abord, dans « Modifier une instance ».");
        var annee = role.Length >= 4 && int.TryParse(role[..4], NumberStyles.None, CultureInfo.InvariantCulture, out var a) ? a : -1;
        if (saisine is { } s && role.Length > 0 && s.Year != annee) e.Raisons.Add($"L'année de saisine du tribunal ({s.Year}) n'est pas celle de son numéro {role} : à corriger d'abord dans « Correction d'instance ».");
        else if (saisine is null || role.Length == 0 || !NumeroConforme(r, role, saisine.Value.Year)) e.Raisons.Add($"Son numéro {(role.Length > 0 ? role : "absent")} n'a pas la forme des numéros de ce type d'affaire.");
        else
        {
            if (FormeLigne.Texte(r, "RoleMere") is { Length: > 0 } mere) e.Raisons.Add($"Elle est jointe à l'affaire {mere} : la jonction se retire d'abord.");
            if (FormeLigne.Texte(r, "RolesFilles") is { Length: > 0 } filles) e.Raisons.Add($"D'autres affaires lui sont jointes ({filles}) : leur jonction se retire d'abord.");
            if (Convert.ToDecimal(r["Factures"], CultureInfo.InvariantCulture) != 0) e.Raisons.Add("Elle porte une ou plusieurs factures : elles s'annulent d'abord par un avoir.");
            if (Convert.ToDecimal(r["Provisions"], CultureInfo.InvariantCulture) != 0) e.Raisons.Add("Elle porte une ou plusieurs provisions : l'encaissement s'annule ou se déplace d'abord.");
            if (FormeLigne.Texte(r, "Mesures") is { Length: > 0 } mesures) e.Raisons.Add($"Elle porte une ou plusieurs mesures ({mesures}) : elles se suppriment d'abord, dans cet écran.");
        }
        if (Oui(r, "Creance")) e.Raisons.Add("Elle est née d'une créance de procédure collective : elle ne se supprime pas ici.");
    }

    /// <summary>
    /// Le numéro a la forme de sa série (dbo.VerifTypeMetier de RIG v2) : A année, S séparateur, C numéro d'ordre, L lettre, Q quantième, G greffe, K étoile. Une série sans forme l'accepte ; une affaire sans
    /// date de saisine ou sans numéro est refusée (Instance.VerifierCoherenceNumero).
    /// </summary>
    internal static bool NumeroConforme(SqlDataReader r, string role, int an)
    {
        var annee = an.ToString(CultureInfo.InvariantCulture);
        var (codage, taille) = (Entier(r, "CodageAnnee"), Entier(r, "TailleChrono"));
        var reste = role;
        bool Prendre(string attendu)
        {
            if (!reste.StartsWith(attendu, StringComparison.Ordinal)) return false;
            reste = reste[attendu.Length..];
            return true;
        }
        foreach (var c in FormeLigne.Texte(r, "Structure"))
        {
            var juste = c switch
            {
                'A' => codage is > 0 and <= 4 && Prendre(annee[^codage..]),
                'S' => FormeLigne.Texte(r, "Separateur") is { Length: > 0 } separateur && Prendre(separateur),
                'L' => FormeLigne.Texte(r, "Lettre") is { Length: > 0 } lettre && Prendre(lettre),
                'Q' => Entier(r, "Quantieme") is > 0 and var jour && Prendre(jour.ToString(CultureInfo.InvariantCulture)),
                'G' => Prendre(FormeLigne.Texte(r, "CodeGreffe")),
                'K' => Prendre("*"),
                'C' => reste.Length > 0 && reste[..Math.Min(taille, reste.Length)] is { Length: > 0 } ordre && ordre.All(char.IsAsciiDigit) && Prendre(ordre),
                _ => true,
            };
            if (!juste) return false;
        }
        return true;
    }

    internal override async Task AvantAsync(GesteEnCours geste, int id, ExamenSuppression examen, CancellationToken ct)
    {
        // L'injonction retirée : la surveillance retrouve l'état d'avant (deux par relance qui reste), ses exercices aussi (Fiche Team 12088).
        const string surveillances = "(SELECT IdDiligence FROM rcs.Relance WHERE TypeRelance = 'IDCA' AND IdInstance = @id)";
        await geste.EcrireAsync($"UPDATE rcs.Diligence SET EtatRelance = (SELECT COUNT(*) FROM rcs.Relance AS x WHERE x.IdDiligence = rcs.Diligence.Id AND ISNULL(x.IdInstance, 0) <> @id) * 2 WHERE Id IN {surveillances}", ct, Id(id));
        await geste.EcrireAsync($"UPDATE rcs.Exercice SET EtatDca = (SELECT CONCAT(d.EtatRelance, d.EtatRelance) FROM rcs.Diligence AS d WHERE d.Id = rcs.Exercice.IdDiligence) WHERE IdDiligence IN {surveillances}", ct, Id(id));
        // Une audience d'où l'affaire part se renvoie à la diffusion.
        await geste.EcrireAsync("UPDATE pcol.Audience SET EstDiffusee = 0 WHERE EstDiffusee <> 0 AND Id IN (SELECT IdAudience FROM pcol.AppelAffaire WHERE IdInstance = @id)", ct, Id(id));
        // Ses demandes : le numéro retiré, le nom qui dit la suppression (Instance.cs:4590-4601).
        await geste.EcrireAsync("""
            UPDATE rcs.Demande SET Numeros = CASE WHEN @role = '' THEN Numeros ELSE NULLIF(LTRIM(RTRIM(REPLACE(Numeros, @role, ''))), '') END, Nom = LEFT(N'Instance  supprimée : ' + Nom, 255)
            WHERE Id IN (SELECT IdDemande FROM rcs.DemandeObjet WHERE IdInstance = @id)
            """, ct, Id(id), new SqlParameter("@role", examen.Numero));
        await base.AvantAsync(geste, id, examen, ct);
    }
}

/// <summary>Une procédure collective (XXPC). SOURCE : ULT_KNOTSUPPC.cls (les raisons), ULT_EV_LIBN_PC.cls (numéro et demandes) ; un processus VB6 dans RIG v2.</summary>
internal sealed class ProcedureSupprimable : ObjetSupprimable
{
    internal override string Prefixe => "PC";
    internal override string Groupe => "Procédures collectives";
    internal override string Mot => "Procédure";
    internal override string Nature => DemandesRcs.Procedure;
    internal override string Table => "pcol.ProcedureCollective";
    internal override string Source => """
        SELECT p.Id, p.NumeroProcedure AS Numero, p.NomAffaire AS Nom, t.Libelle AS [Precision], p.DateOuverture AS Jour FROM pcol.ProcedureCollective AS p LEFT JOIN pcol.TypeProcedure AS t ON t.Code = p.TypeProcedure
        """;

    internal override async Task<ExamenSuppression?> ExaminerAsync(SuppressionEnCascade.Lire lire, int id, CancellationToken ct)
    {
        var notifications = (await AnciennesTablesAsync(lire, ct)).Contains("v2.NOTIFICATION_JUD_XML") ? "(SELECT COUNT(*) FROM v2.NOTIFICATION_JUD_XML AS n WHERE n.NTFJUDXML_ID_PRCLL = p.Id)" : "0";
        ExamenSuppression e;
        await using (var r = await lire($"""
            SELECT p.NumeroProcedure, p.NomAffaire, p.DateOuverture, p.EstExterieure, p.DateCloture, t.Libelle AS Type, j.NumeroProcedure AS Jointe,
                   STUFF((SELECT ', ' + i.NumeroRole FROM pcol.Instance AS i WHERE i.IdProcedure = p.Id ORDER BY i.Id FOR XML PATH(''), TYPE).value('.', 'nvarchar(max)'), 1, 2, '') AS Affaires,
                   {Numerise("PROCEDURE_COLLECTIVE", "p.Id")} AS Ged, {notifications} AS Notifications, {FacturesDuClient("p.IdClient")}
            FROM pcol.ProcedureCollective AS p LEFT JOIN pcol.TypeProcedure AS t ON t.Code = p.TypeProcedure LEFT JOIN pcol.ProcedureCollective AS j ON j.Id = p.IdProcedureJointe WHERE p.Id = @id
            """, Id(id)))
        {
            if (!await r.ReadAsync(ct)) return null;
            var (numero, ouverte) = (FormeLigne.Texte(r, "NumeroProcedure"), FormeLigne.DateDe(r, "DateOuverture"));
            e = Neuf("XXPC", $"La procédure {numero}", numero, FormeLigne.Texte(r, "NomAffaire"), ouverte, r["EstExterieure"] is true ? "JPCEX" : "JPC", numero);
            e.Caracteristiques.AddRange([["Numéro", numero], ["Type", FormeLigne.Texte(r, "Type")], ["Ouverture", FormeLigne.Date(ouverte)], ["Clôture", FormeLigne.Date(FormeLigne.DateDe(r, "DateCloture"))]]);
            if (FormeLigne.Texte(r, "Affaires") is { Length: > 0 } affaires) e.Raisons.Add($"Des affaires lui sont liées ({affaires}) : retirez leur lien dans « Corriger ou rattacher », ou supprimez-les dans cet écran.");
            if (Oui(r, "Ged")) e.Raisons.Add(RaisonNumerise);
            if (Oui(r, "Notifications")) e.Raisons.Add("Des notifications ont été échangées pour elle avec un partenaire : elle ne se supprime pas ici.");
            if (FormeLigne.Texte(r, "Jointe") is { Length: > 0 } jointe) e.Raisons.Add($"Elle est jointe à la procédure {jointe} : la jonction se retire d'abord.");
            Compter(e, r);
        }
        e.Plan = await SuppressionEnCascade.PreparerAsync(lire, Table, id, ct);
        Dire(e, "Événements", "Il reste des événements sur la procédure : ils se suppriment d'abord, dans « Procédure collective ».");
        Dire(e, "Affaires nées d'une créance", "Une affaire est née d'une de ses créances : elle ne se supprime pas ici.");
        Dire(e, "Procédures jointes", "Une autre procédure lui est jointe : la jonction se retire d'abord.");
        Dire(e, "Changements de juge", "Son juge-commissaire a été changé par une décision : elle ne se supprime pas ici.");
        VerifierAnnee(e);
        e.CompleterRaisons("Affaires de la procédure", "Événements", "Affaires nées d'une créance", "Procédures jointes", "Changements de juge");
        await DemandesAsync(lire, id, e, ct);
        return e;
    }
}

/// <summary>Une prévention (XXPRV). SOURCE : ULT_KNOTSUPPRV.cls, ULT_EV_LIBN_PR.cls.</summary>
internal sealed class PreventionSupprimable : ObjetSupprimable
{
    internal override string Prefixe => "PRV";
    internal override string Groupe => "Préventions";
    internal override string Mot => "Prévention";
    internal override string Nature => DemandesRcs.Prevention;
    internal override string Table => "pcol.Prevention";
    internal override string Source => """
        SELECT p.Id, p.NumeroPrevention AS Numero, p.NomAffaire AS Nom, t.Libelle AS [Precision], p.DateOuverture AS Jour FROM pcol.Prevention AS p LEFT JOIN pcol.TypePrevention AS t ON t.Code = p.TypePrevention
        """;

    internal override async Task<ExamenSuppression?> ExaminerAsync(SuppressionEnCascade.Lire lire, int id, CancellationToken ct)
    {
        ExamenSuppression e;
        await using (var r = await lire($"""
            SELECT p.NumeroPrevention, p.NomAffaire, p.DateOuverture, p.DateCloture, t.Libelle AS Type, j.NumeroPrevention AS Jointe,
                   STUFF((SELECT ', ' + i.NumeroRole FROM pcol.Instance AS i WHERE i.IdPrevention = p.Id ORDER BY i.Id FOR XML PATH(''), TYPE).value('.', 'nvarchar(max)'), 1, 2, '') AS Affaires,
                   {Numerise("PREVENTION", "p.Id")} AS Ged, {FacturesDuClient("p.IdClient")}
            FROM pcol.Prevention AS p LEFT JOIN pcol.TypePrevention AS t ON t.Code = p.TypePrevention LEFT JOIN pcol.Prevention AS j ON j.Id = p.IdPreventionJointe WHERE p.Id = @id
            """, Id(id)))
        {
            if (!await r.ReadAsync(ct)) return null;
            var (numero, ouverte) = (FormeLigne.Texte(r, "NumeroPrevention"), FormeLigne.DateDe(r, "DateOuverture"));
            e = Neuf("XXPRV", $"La prévention {numero}", numero, FormeLigne.Texte(r, "NomAffaire"), ouverte, "JPRV", numero);
            e.Caracteristiques.AddRange([["Numéro", numero], ["Type", FormeLigne.Texte(r, "Type")], ["Ouverture", FormeLigne.Date(ouverte)], ["Clôture", FormeLigne.Date(FormeLigne.DateDe(r, "DateCloture"))]]);
            if (FormeLigne.Texte(r, "Affaires") is { Length: > 0 } affaires) e.Raisons.Add($"Des affaires lui sont liées ({affaires}) : retirez leur lien dans « Corriger ou rattacher », ou supprimez-les dans cet écran.");
            if (Oui(r, "Ged")) e.Raisons.Add(RaisonNumerise);
            if (FormeLigne.Texte(r, "Jointe") is { Length: > 0 } jointe) e.Raisons.Add($"Elle est jointe à la prévention {jointe} : la jonction se retire d'abord.");
            Compter(e, r);
        }
        e.Plan = await SuppressionEnCascade.PreparerAsync(lire, Table, id, ct);
        Dire(e, "Événements", "Il reste des événements sur la prévention : ils se suppriment d'abord, dans « Procédure collective ».");
        Dire(e, "Préventions jointes", "Une autre prévention lui est jointe : la jonction se retire d'abord.");
        VerifierAnnee(e);
        e.CompleterRaisons("Affaires de la prévention", "Événements", "Préventions jointes");
        await DemandesAsync(lire, id, e, ct);
        return e;
    }
}

/// <summary>
/// Une mesure d'instruction (XXMESURE). SOURCE : ULT_KNOTSUPMES.cls, ULT_EV_LIBNMES.cls : la décision qui l'ordonne part avec elle quand rien ne l'a encore écrite (ni répertoire, ni document rédigé, ni
/// document numérisé) ; sinon elle reste, et il faut la corriger.
/// </summary>
internal sealed class MesureSupprimable : ObjetSupprimable
{
    internal override string Prefixe => "MES";
    internal override string Groupe => "Mesures";
    internal override string Mot => "Mesure";
    internal override string Nature => DemandesRcs.Mesure;
    internal override string Table => "pcol.Mesure";
    internal override IReadOnlyList<(string Table, string Colonne, string? Mise)> Anciennes { get; } = [DocumentSigne];
    internal override string Source => """
        SELECT m.Id, m.NumeroMesure AS Numero, i.NomCourant AS Nom, CONCAT(t.Libelle + N', ', N'affaire ', i.NumeroRole) AS [Precision], m.DateOuverture AS Jour
        FROM pcol.Mesure AS m JOIN pcol.Decision AS d ON d.Id = m.IdDecision JOIN pcol.Instance AS i ON i.Id = d.IdInstance LEFT JOIN pcol.TypeMesure AS t ON t.Code = m.TypeMesure
        """;

    internal override async Task<ExamenSuppression?> ExaminerAsync(SuppressionEnCascade.Lire lire, int id, CancellationToken ct)
    {
        ExamenSuppression e;
        (string, int, string)[] decision = [];
        await using (var r = await lire("""
            SELECT m.NumeroMesure, m.DateOuverture, m.IdDecision, t.Libelle AS Type, i.NumeroRole, i.NomCourant, i.IdAffaire, td.Libelle AS TypeDecision, ISNULL(d.DateDecision, d.DatePrevue) AS JourDecision,
                   CASE WHEN d.NumeroRepertoire IS NULL AND NOT EXISTS (SELECT 1 FROM v2.DOCUMENT_DOSSIER AS x WHERE x.DCMDS_VALEUR_ID_METIER = d.Id) AND NOT EXISTS (SELECT 1 FROM v2.VIDIGED_DJ AS x WHERE x.VGDDJ_ID_DCJDC = d.Id)
                             AND NOT EXISTS (SELECT 1 FROM pcol.Mesure AS x WHERE x.IdDecision = d.Id AND x.Id <> m.Id) THEN 1 ELSE 0 END AS AvecDecision
            FROM pcol.Mesure AS m JOIN pcol.Decision AS d ON d.Id = m.IdDecision JOIN pcol.Instance AS i ON i.Id = d.IdInstance LEFT JOIN pcol.TypeMesure AS t ON t.Code = m.TypeMesure
            LEFT JOIN pcol.TypeDecision AS td ON td.Code = d.TypeDecision WHERE m.Id = @id
            """, Id(id)))
        {
            if (!await r.ReadAsync(ct)) return null;
            var (numero, role) = (FormeLigne.Texte(r, "NumeroMesure"), FormeLigne.Texte(r, "NumeroRole"));
            e = Neuf("XXMESURE", numero.Length > 0 ? $"La mesure {numero}" : "La mesure sans numéro", numero, FormeLigne.Texte(r, "NomCourant"), FormeLigne.DateDe(r, "DateOuverture"), "JMEXP", numero, r["IdAffaire"] as int?);
            e.Caracteristiques.AddRange([["Numéro", numero], ["Type", FormeLigne.Texte(r, "Type")], ["Ouverture", FormeLigne.Date(e.Ouverture)], ["Affaire", role]]);
            var ordonne = $"Décision qui l'ordonne ({FormeLigne.Texte(r, "TypeDecision")} du {FormeLigne.Date(FormeLigne.DateDe(r, "JourDecision"))}, affaire {role})";
            if (Oui(r, "AvecDecision")) decision = [("pcol.Decision", r.GetInt32(r.GetOrdinal("IdDecision")), ordonne)];
            else e.Reste.Add([ordonne, "Gardée : elle est au répertoire, rédigée ou numérisée, ou ordonne une autre mesure. Pensez à la corriger"]);
        }
        e.Plan = await SuppressionEnCascade.PreparerAsync(lire, Table, id, ct, decision);
        Dire(e, "Événements", "Il reste des événements sur la mesure : ils se suppriment d'abord, dans « Modifier une instance ».");
        Dire(e, "Écritures au compte de la mesure", "Son compte porte des écritures (consignation, versement) : elle ne se supprime pas.");
        e.CompleterRaisons("Événements", "Écritures au compte de la mesure");
        await DemandesAsync(lire, id, e, ct);
        return e;
    }
}
