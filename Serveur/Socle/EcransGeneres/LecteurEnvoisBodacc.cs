using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.Echanges;
using LigneLue = RigV3.Contrats.EcransGeneres.LigneLue;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Envois au BODACC » (PROC_BORENV, lot 26 du plan-30d57fd7, 01/01/2027) : les quatre écrans de RIG v2 (BORENV, BORCOR, TRANSBOD, XXBORENV) sur une même file.
///   - « À préparer » : une ligne par type d'annonce (« p:AP »), ses annonces jusqu'à la date choisie, son dernier envoi, ses demandes mal facturées ;
///   - « Préparés » (« b:&lt;id&gt; ») : les bordereaux à contrôler, régénérer, transmettre ou supprimer ; « Transmis » : ceux du dernier mois, ou de la période choisie ;
///   - « Envoi automatique » (« r:&lt;réglage&gt; ») : ce que l'échange du soir prépare et transmet seul.
///
/// SOURCE : RIG v2 2026.6.6, RIG\DLL\Processus\BODACC (BORENV\OPE_BORENV.cs, TRANSBOD\OPE_TRANSBOD.cs, BodaccRcsCommun\SelectionBodaccRcs.cs, DernierEnvoiBodacc.cs). Les sélections : BordereauxRegistre.
/// </summary>
internal sealed class LecteurEnvoisBodacc : IRechercheEcran
{
    public string Procedure => "PROC_BORENV";

    internal const string CritereJusquAu = "Formalités jusqu'au", CritereNumero = "N° de bordereau", CritereType = "Type de bordereau", CriterePeriode = "Transmis entre";
    internal const string GroupeAPreparer = "À préparer", GroupePrepares = "Préparés, à transmettre", GroupeTransmis = "Transmis", GroupeAuto = "Envoi automatique";

    public IReadOnlyCollection<string> Criteres { get; } = [CritereJusquAu, CritereNumero, CritereType, CriterePeriode];

    /// <summary>Les quatre réglages de l'envoi automatique, tels que l'agent les lit.</summary>
    internal static readonly IReadOnlyDictionary<string, string> Automatiques = new Dictionary<string, string>
    {
        [BordereauxRegistre.AutoUrgents] = "Urgents : avis préalables, A et B urgents", [BordereauxRegistre.AutoNonUrgents] = "Non urgents : A, B et radiations",
        [BordereauxRegistre.AutoDepots] = "Dépôts de comptes annuels (C)", [BordereauxRegistre.AutoCbc] = "Rapports impôt sur les bénéfices (CBC)",
    };

    internal const string Jamais = "Jamais", ChaqueSoir = "Chaque soir", ChaqueSoirJ7 = "Chaque soir, jusqu'à J-7", LeLundi = "Le lundi, jusqu'au jour même";

    /// <summary>La valeur rangée dans le réglage pour ce choix ; null : ce réglage ne l'offre pas.</summary>
    internal static string? Valeur(string reglage, string choix) => (reglage == BordereauxRegistre.AutoUrgents, choix) switch
    {
        (true, Jamais) => BordereauxRegistre.AutoNon, (true, ChaqueSoir) => BordereauxRegistre.AutoOui,
        (false, Jamais) => BordereauxRegistre.FrequenceNon, (false, ChaqueSoirJ7) => BordereauxRegistre.FrequenceSemaine, (false, LeLundi) => BordereauxRegistre.FrequenceLundi,
        _ => null,
    };

    private static string Choix(string reglage, string? valeur)
        => new[] { ChaqueSoir, ChaqueSoirJ7, LeLundi }.FirstOrDefault(c => Valeur(reglage, c) is { } v && v.Equals(valeur?.Trim(), StringComparison.OrdinalIgnoreCase)) ?? Jamais;

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => ChercherAsync(baseGreffe, new RechercheEcran(null, new Dictionary<string, string>()), aujourdhui, plafond, ct);

    public async Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var numero = recherche.Critere(CritereNumero) ?? recherche.Texte;
        var type = BordereauxRegistre.Lignes.FirstOrDefault(l => l.Libelle == recherche.Critere(CritereType));
        var lignes = new List<LigneLue>();
        if (string.IsNullOrWhiteSpace(numero)) lignes.AddRange(await APreparerAsync(baseGreffe, CriteresConsultation.Date(recherche.Critere(CritereJusquAu)) ?? aujourdhui.Date, type, ct));
        var avant = lignes.Count;
        var (bordereaux, total) = await BordereauxAsync(baseGreffe, numero, type, recherche.Critere(CriterePeriode), aujourdhui, plafond, ct);
        lignes.AddRange(bordereaux);
        if (string.IsNullOrWhiteSpace(numero) && type is null)
        {
            var reglages = await AutomatiquesAsync(baseGreffe, ct);
            (avant, lignes) = (avant + reglages.Count, [.. lignes, .. reglages]);
        }
        return new LignesLues(lignes, avant + total);
    }

    private static async Task<IReadOnlyList<LigneLue>> APreparerAsync(SqlConnection cn, DateTime jusquAu, BordereauxRegistre.Ligne? type, CancellationToken ct)
    {
        var parLigne = new Dictionary<string, (int Nombre, DateTime Du, DateTime Au, int[] Ids)>();
        await LectureEcran.LireAsync(cn, $"""
            SELECT s.Ligne, COUNT(*) AS Nombre, MIN(s.Jour) AS Du, MAX(s.Jour) AS Au, STRING_AGG(CONVERT(nvarchar(max), s.Id), N',') AS Ids, 0 AS Total
            FROM ({BordereauxRegistre.AEnvoyer()}) AS s WHERE s.Jour <= @au GROUP BY s.Ligne
            """, r =>
            {
                parLigne[r.GetString(0)] = (r.GetInt32(1), r.GetDateTime(2), r.GetDateTime(3), [.. r.GetString(4).Split(',').Select(int.Parse)]);
                return new LigneLue("", "", "", "", []);
            }, ct, new SqlParameter("@au", jusquAu));
        var voulues = BordereauxRegistre.Lignes.Where(l => parLigne.ContainsKey(l.Code) && (type is null || type == l)).ToList();
        if (voulues.Count == 0) return [];

        var fautives = new Dictionary<int, string>();
        await LectureEcran.LireAsync(cn, BordereauxRegistre.MalFacturees, r =>
        {
            fautives.TryAdd(r.GetInt32(0), BordereauxRegistre.PhraseFacturation(r));
            return new LigneLue("", "", "", "", []);
        }, ct, new SqlParameter("@ids", string.Join(',', voulues.SelectMany(l => parLigne[l.Code].Ids))));
        var derniers = new Dictionary<string, string>();
        await LectureEcran.LireAsync(cn, $"""
            SELECT l.Ligne, d.TransmisLe, 0 AS Total
            FROM (VALUES {string.Join(", ", BordereauxRegistre.Lignes.Select(l => $"('{l.Code}', '{l.Type}')"))}) AS l(Ligne, Type)
            CROSS APPLY (SELECT TOP (1) r.TransmisLe FROM edi.Bordereau AS r WHERE {BordereauxRegistre.DuRegistre} AND r.TransmisLe IS NOT NULL AND {TypeActuel} = l.Type
                AND (l.Type <> 'B' OR EXISTS (SELECT 1 FROM edi.Annonce AS b WHERE b.IdBordereau = r.Id AND CASE WHEN b.TypeAnnonce = '{BordereauxRegistre.TypeBUrgent}' THEN '{BordereauxRegistre.BUrgent}' ELSE 'B' END = l.Ligne))
                ORDER BY r.Id DESC) AS d
            """, r => { derniers[r.GetString(0)] = Jour(r.GetDateTime(1)); return new LigneLue("", "", "", "", []); }, ct);

        return [.. voulues.Select(l =>
        {
            var a = parLigne[l.Code];
            var siennes = a.Ids.Where(fautives.ContainsKey).Select(i => fautives[i]).ToList();
            return new LigneLue(l.Libelle, string.Join(" · ", new[]
            {
                Annonces(a.Nombre), a.Du == a.Au ? $"du {Jour(a.Du)}" : $"du {Jour(a.Du)} au {Jour(a.Au)}", derniers.TryGetValue(l.Code, out var le) ? $"dernier envoi le {le}" : "jamais envoyé",
                siennes.Count == 0 ? "" : $"{siennes.Count} facturation{(siennes.Count > 1 ? "s" : "")} à vérifier : {string.Join(", ", siennes.Take(3))}{(siennes.Count > 3 ? "…" : "")}",
            }.Where(s => s.Length > 0)), GroupeAPreparer, "AFaire", []) { Id = "p:" + l.Code };
        })];
    }

    private const string TypeActuel = "CASE r.TypeBordereau WHEN 'A' THEN 'ANU' WHEN 'AUI' THEN 'AU' WHEN 'B_R' THEN 'BR' ELSE r.TypeBordereau END";

    private static async Task<(IReadOnlyList<LigneLue>, int)> BordereauxAsync(SqlConnection cn, string? numero, BordereauxRegistre.Ligne? type, string? periode, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var f = new FiltresRecherche();
        if (!string.IsNullOrWhiteSpace(numero)) f.Ajouter("r.Numero LIKE @numero", ("@numero", FormeLigne.Contient(numero)));
        else
        {
            var (du, au) = LecteurDemandesTresor.Periode(periode);
            if (du is null && au is null) du = aujourdhui.Date.AddMonths(-1);
            f.Ajouter($"{BordereauxRegistre.NonTransmis} OR r.TransmisLe >= @du AND r.TransmisLe < @au", ("@du", du ?? new DateTime(1900, 1, 1)), ("@au", (au ?? new DateTime(9000, 1, 1)).AddDays(1)));
        }
        if (type is not null) f.Ajouter($"{TypeActuel} = @type", ("@type", type.Type));
        var lus = await LectureEcran.LireAsync(cn, $"""
            SELECT TOP (@plafond) r.Id, r.Numero, {TypeActuel} AS Type, r.BorneFin, r.CreeLe, r.XmlCreeLe, r.TransmisLe, r.IdFluxSortant, CASE WHEN {BordereauxRegistre.NonTransmis} THEN 0 ELSE 1 END AS Transmis,
                   n.Nombre, n.SansAvis, n.Urgentes, v.NumeroDemande, COUNT(*) OVER () AS Total
            FROM edi.Bordereau AS r LEFT JOIN rcs.Demande AS v ON v.Id = r.IdDemande
            CROSS APPLY (SELECT COUNT(*) AS Nombre, ISNULL(SUM(CASE WHEN b.FluxXml IS NULL THEN 1 ELSE 0 END), 0) AS SansAvis, ISNULL(SUM(CASE WHEN b.TypeAnnonce = '{BordereauxRegistre.TypeBUrgent}' THEN 1 ELSE 0 END), 0) AS Urgentes
                         FROM edi.Annonce AS b WHERE b.IdBordereau = r.Id) AS n
            WHERE {BordereauxRegistre.DuRegistre}{f.EnSuite}
            ORDER BY CASE WHEN {BordereauxRegistre.NonTransmis} THEN 0 ELSE 1 END, r.Id DESC
            """, LigneBordereau, ct, f.Parametres(new SqlParameter("@plafond", plafond)));
        return (lus.Lignes, lus.Total);
    }

    private static LigneLue LigneBordereau(SqlDataReader r)
    {
        var transmis = r.GetInt32(r.GetOrdinal("Transmis")) == 1;
        var (nombre, sansAvis, urgentes) = ((int)r["Nombre"], (int)r["SansAvis"], (int)r["Urgentes"]);
        var cree = (r["CreeLe"] as DateTime?) ?? (r["XmlCreeLe"] as DateTime?);
        var fin = FormeLigne.Texte(r, "BorneFin").Trim();
        var precisions = new[]
        {
            BordereauxRegistre.Libelle((string)r["Type"]) + ((string)r["Type"] == "B" && urgentes > 0 ? urgentes == nombre ? " (urgents)" : $" (dont {urgentes} urgent{(urgentes > 1 ? "s" : "")})" : ""), Annonces(nombre),
            fin.Length > 0 ? $"formalités jusqu'au {fin}" : "", cree is { } c ? $"préparé le {Jour(c)}" : "", transmis && r["TransmisLe"] is DateTime t ? $"transmis le {Jour(t)}" : "",
            transmis && r["IdFluxSortant"] is not DBNull ? "parti au BODACC" : "", !transmis && nombre > 0 && sansAvis > 0 ? $"{sansAvis} sans avis, à régénérer" : "",
            FormeLigne.Texte(r, "NumeroDemande") is { Length: > 0 } d ? $"demande {d.Trim()}" : "",
        };
        return new LigneLue($"Bordereau {FormeLigne.Texte(r, "Numero").Trim()}", string.Join(" · ", precisions.Where(s => s.Length > 0)), transmis ? GroupeTransmis : GroupePrepares, transmis ? "Validee" : "EnCours", [])
        {
            Id = "b:" + ((int)r["Id"]).ToString(CultureInfo.InvariantCulture),
        };
    }

    private static async Task<IReadOnlyList<LigneLue>> AutomatiquesAsync(SqlConnection cn, CancellationToken ct)
    {
        var valeurs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        await LectureEcran.LireAsync(cn, "SELECT Code, Valeur, 0 AS Total FROM soc.Reglage WHERE Code IN (@u, @n, @d, @c)", r =>
        {
            valeurs[FormeLigne.Texte(r, "Code").Trim()] = FormeLigne.Texte(r, "Valeur");
            return new LigneLue("", "", "", "", []);
        }, ct, [new("@u", BordereauxRegistre.AutoUrgents), new("@n", BordereauxRegistre.AutoNonUrgents), new("@d", BordereauxRegistre.AutoDepots), new("@c", BordereauxRegistre.AutoCbc)]);
        return [.. Automatiques.Where(a => valeurs.ContainsKey(a.Key)).Select(a => new LigneLue(a.Value, Choix(a.Key, valeurs[a.Key]), GroupeAuto, "EnAttente", []) { Id = "r:" + a.Key })];
    }

    private static string Jour(DateTime d) => d.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
    private static string Annonces(int n) => $"{n} annonce{(n > 1 ? "s" : "")}";
}
