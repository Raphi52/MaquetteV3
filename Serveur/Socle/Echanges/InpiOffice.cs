using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Runtime.Serialization;
using System.Text;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Supervision;

namespace RigV3.Serveur.Socle.Echanges;

/// <summary>Le JSON d'une inscription d'office, champs dans l'ordre de RIG v2 (RigServiceWeb\InpiInscriptionOffice.Json.cs).</summary>
public static class InpiOfficeModele
{
    [DataContract]
    public sealed class Mention
    {
        [DataMember(Order = 1)] public string dateEffet { get; set; } = "";
        [DataMember(Order = 2)] public string texte { get; set; } = "";
    }

    /// <summary>TOUTES les mentions d'office diffusables du dossier, la plus récente d'abord : l'INPI remplace celles qu'il a.</summary>
    [DataContract]
    public sealed class Mentions
    {
        [DataMember(Order = 1)] public string? dateAjout { get; set; }
        [DataMember(Order = 2)] public string @event { get; set; } = "MO_08";
        [DataMember(Order = 3)] public List<Mention> mentions { get; set; } = [];
        [DataMember(Order = 4)] public string observations { get; set; } = "";
        [DataMember(Order = 5)] public string? piecesJointes { get; set; }
        [DataMember(Order = 6)] public string siren { get; set; } = "";
        [DataMember(Order = 7)] public string numGreffe { get; set; } = "";
    }

    [DataContract]
    public sealed class Radiation
    {
        [DataMember(Order = 1)] public string dateEffetEvenement { get; set; } = "";
        [DataMember(Order = 2)] public string @event { get; set; } = "RA_04";
        [DataMember(Order = 3)] public string observations { get; set; } = "";
        [DataMember(Order = 4)] public string? piecesJointes { get; set; }
        [DataMember(Order = 5)] public string siren { get; set; } = "";
        [DataMember(Order = 6)] public string numGreffe { get; set; } = "";
    }

    [DataContract]
    public sealed class Levee
    {
        [DataMember(Order = 1)] public string dateEffetEvenement { get; set; } = "";
        [DataMember(Order = 2)] public string? dateEffetRadiation { get; set; }
        [DataMember(Order = 3)] public string @event { get; set; } = "RO_01";
        [DataMember(Order = 4)] public string observations { get; set; } = "";
        [DataMember(Order = 5)] public string? piecesJointes { get; set; }
        [DataMember(Order = 6)] public string siren { get; set; } = "";
        [DataMember(Order = 7)] public string numGreffe { get; set; } = "";
    }
}

/// <summary>
/// LES INSCRIPTIONS D'OFFICE ENVOYÉES À L'INPI (lot 15 du plan-9ec7f16d, 24/12/2026) : mentions, radiations et levées de radiation, 2 334 envois pour 3801 depuis le 21/10/2025. RIG v2 :
/// EdiFluxGenerique\InpiInscriptionsOffice (InpiInscriptionsOfficeMof / Rof / LRofEdiSortant.cs). Les écrans et le passage de 16 h marquent déjà « AEnvoyer » le dossier (mentions) ou
/// l'inscription (radiation, levée).
///
/// 1. PRÉPARER, le soir : un flux et un fichier JSON par dossier ou inscription. Rien n'est appelé.
/// 2. ENVOYER : POST. Second interrupteur, fermé lui aussi (<see cref="CleEnvoyer"/>). L'INPI ne donne aucun moyen de demander s'il a reçu une inscription d'office : une demande partie sans
///    réponse n'est donc JAMAIS renvoyée seule ; elle passe en erreur en disant de vérifier. Quand rien n'est parti (connexion, jeton, trop de demandes), le passage suivant recommence.
///
/// Une inscription refusée ici (SIREN vide, radiation non diffusable, levée avant sa radiation) va au journal une fois par jour et reste à envoyer. RIG v2 joint aussi au flux un relevé des
/// mentions pour ses développeurs, que l'INPI ne reçoit pas : il n'est pas refait.
/// </summary>
public sealed class InpiOffice(CatalogueGreffes catalogue, BaseRig commune, JournalErreurs journal, ReglagesSupervision supervision, IConfiguration configuration, TimeProvider? horloge = null)
    : EchangePlanifie(catalogue, commune, journal, supervision, configuration, CleGreffes, horloge)
{
    public const string NomTraitement = "echanges-inpi-office", ChargePreparer = "preparer", ChargeEnvoyer = "envoyer",
        CleGreffes = "Echanges:InpiOffice:Greffes", CleEnvoyer = "Echanges:InpiOffice:Envoyer", CleChemin = "Echanges:InpiOffice:Chemin", CleHeure = "Echanges:InpiOffice:Heure", CleFin = "Echanges:InpiOffice:Fin";

    public const string Mof = "INPI_IO_MOF", Rof = "INPI_IO_ROF", Lrof = "INPI_IO_LROF";
    internal static readonly string[] Codes = [Mof, Rof, Lrof];   // l'ordre du soir de RIG v2 : 18 h, 20 h, 22 h

    // _MentionsLrof et _EvenementsLrof (InpiInscriptionsOfficeLRofEdiSortant.cs:19-28).
    private const string MentionsLevee = "'MORAP', 'MORCE', 'MORDI', 'MORBE', 'MORBD'", TypesRcs = "'B1', 'C1', 'D1'", Attente = "AEnvoyer";

    private readonly InpiApi? api = string.Equals(configuration[CleEnvoyer], "oui", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(configuration[CleGreffes])
        ? RecuperationInpi.Connexion(configuration, null) : null;
    private readonly string chemin = configuration[CleChemin] is { } c && !string.IsNullOrWhiteSpace(c) ? c.Trim() : "/api/simplified_formalities";
    private readonly ConcurrentDictionary<(string Greffe, DateOnly Jour), ConcurrentDictionary<(string, int), bool>> refusees = new();

    public override string Nom => NomTraitement;

    private ConcurrentDictionary<(string, int), bool> RefuseesDuJour(string greffe)
    {
        var jour = DateOnly.FromDateTime(Maintenant());
        foreach (var ancien in refusees.Keys.Where(k => k.Jour != jour).ToList()) refusees.TryRemove(ancien, out _);
        return refusees.GetOrAdd((greffe, jour), _ => new());
    }

    protected override async Task<IReadOnlyList<string>> DuesAsync(FicheGreffe greffe, SqlConnection cn, DateTime local, CancellationToken ct)
    {
        if (!Dans(local.TimeOfDay, Heure(CleHeure, new TimeSpan(18, 0, 0)), Heure(CleFin, new TimeSpan(6, 0, 0)))) return [];
        var dues = new List<string>();
        var deja = RefuseesDuJour(greffe.Code);
        await using (var baseGreffe = await Catalogue.OuvrirBaseV3Async(greffe.Code, ct))
            foreach (var code in Codes)
                if ((await APreparerAsync(baseGreffe, code, ct)).Exists(id => !deja.ContainsKey((code, id)))) { dues.Add(ChargePreparer); break; }
        if (api is not null && (await AEnvoyerAsync(cn, greffe.Code, ct)).Count > 0) dues.Add(ChargeEnvoyer);
        return dues;
    }

    protected override async Task<IReadOnlyList<string>> JouerAsync(string greffe, string charge, SqlConnection cn, CancellationToken ct)
    {
        if (charge == ChargeEnvoyer) return api is null ? [] : await EnvoyerAsync(cn, api, greffe, chemin, Maintenant, ct);
        if (charge != ChargePreparer) throw ChargeInconnue(charge);
        await using var baseGreffe = await Catalogue.OuvrirBaseV3Async(greffe, ct);
        return await PreparerAsync(baseGreffe, cn, greffe, Maintenant, RefuseesDuJour(greffe), ct);
    }

    // ------------------------------------------------------------------------------------------------ PRÉPARER

    /// <summary>_InpiMofAExtraire, _InpiRofAExtraire, _InpiLRofAExtraire : les dossiers (mentions), ou les inscriptions, à envoyer.</summary>
    internal static async Task<List<int>> APreparerAsync(SqlConnection baseGreffe, string code, CancellationToken ct)
    {
        await using var cmd = new SqlCommand(code switch
        {
            Mof => $"SELECT d.Id FROM rcs.Dossier d WHERE d.EtatInpi = '{Attente}' AND d.TypeRcs IN ({TypesRcs}) ORDER BY d.Id",
            Rof => $"""
                SELECT DISTINCT i.Id FROM rcs.InscriptionRegistre i JOIN rcs.Action a ON a.IdInscriptionRegistre = i.Id JOIN v2.PASSAGE_CFE p ON p.PSSGC_ID_PSSCF = a.IdPassageCfe JOIN rcs.Dossier d ON d.Id = a.IdDossier
                WHERE i.EtatEnvoiInpi = '{Attente}' AND i.TypeInscription = 'R' AND p.PSSGC_TYPE_LIASSE_CFE = 'O' AND d.TypeRcs IN ({TypesRcs}) ORDER BY i.Id
                """,
            Lrof => $"""
                SELECT DISTINCT i.Id FROM rcs.InscriptionRegistre i JOIN rcs.Action a ON a.IdInscriptionRegistre = i.Id JOIN rcs.Dossier d ON d.Id = a.IdDossier
                WHERE i.EtatEnvoiInpi = '{Attente}' AND i.TypeInscription = 'M' AND a.IdPassageCfe IS NOT NULL AND d.TypeRcs IN ({TypesRcs})
                  AND EXISTS (SELECT 1 FROM rcs.Mention m WHERE m.IdAction = a.Id AND m.IdDossier = d.Id AND m.TypeMention IN ({MentionsLevee})) ORDER BY i.Id
                """,
            _ => throw new InvalidOperationException($"Échange inconnu : {code}.")
        }, baseGreffe) { CommandTimeout = 300 };
        await using var r = await cmd.ExecuteReaderAsync(ct);
        var ids = new List<int>();
        while (await r.ReadAsync(ct)) ids.Add(r.GetInt32(0));
        return ids;
    }

    /// <summary>Le JSON et la référence d'un envoi. <see cref="InvalidDataException"/> : pourquoi il ne part pas.</summary>
    internal static Task<(object Corps, string Reference)> ComposerAsync(SqlConnection baseGreffe, string greffe, string code, int id, CancellationToken ct)
        => code == Mof ? MentionsAsync(baseGreffe, greffe, id, ct) : InscriptionAsync(baseGreffe, greffe, code, id, ct);

    private static async Task<(object, string)> MentionsAsync(SqlConnection baseGreffe, string greffe, int dossier, CancellationToken ct)
    {
        var dossiers = await LireAsync(baseGreffe, "SELECT NumeroGestion, Siren FROM rcs.Dossier WHERE Id = @id", dossier, ct);
        // InscriptionsRcs (par date et numéro de chrono) des formalités d'office, puis OrderByDescending(date), qui garde cet ordre à date égale ; la date d'effet du PREMIER évènement.
        var lues = await LireAsync(baseGreffe, """
            SELECT i.DateFormalite, m.EstDiffusable, m.Texte, m.DateMention, e.Un, e.DateEffet
            FROM rcs.Action a JOIN rcs.InscriptionRegistre i ON i.Id = a.IdInscriptionRegistre JOIN v2.PASSAGE_CFE p ON p.PSSGC_ID_PSSCF = a.IdPassageCfe LEFT JOIN rcs.Mention m ON m.IdAction = a.Id
            OUTER APPLY (SELECT TOP (1) 1 Un, x.DateEffet FROM rcs.EvenementRegistre x WHERE x.IdAction = a.Id ORDER BY x.Ordre, x.Id) e
            WHERE a.IdDossier = @id AND p.PSSGC_TYPE_LIASSE_CFE = 'O' ORDER BY i.DateFormalite DESC, i.NumeroChrono, m.Ordre, m.Id
            """, dossier, ct);
        if (dossiers is not [var d]) throw new InvalidDataException("dossier introuvable.");
        var siren = ExigerSiren(d["Siren"] as string);
        if (lues.Count == 0) throw new InvalidDataException("aucune mention d'office sur le dossier (aucune inscription n'est rattachée à un passage CFE de type « O »).");
        var corps = new InpiOfficeModele.Mentions
        {
            dateAjout = Jour((DateTime)lues[0]["DateFormalite"]!), siren = siren, numGreffe = "G" + greffe,
            mentions = [.. lues.Where(l => l["EstDiffusable"] is true).Select(l => new InpiOfficeModele.Mention
            {
                dateEffet = Jour(l["Un"] is not null ? l["DateEffet"] as DateTime? ?? throw new InvalidDataException("un évènement de la formalité n'a pas de date d'effet.") : l["DateMention"] as DateTime? ?? (DateTime)l["DateFormalite"]!),
                texte = l["Texte"] as string ?? ""
            })]
        };
        return (corps, new ParametresV2().Fixer("Dossier", d["NumeroGestion"] as string ?? "").Fixer("Siren", siren).Fixer("Mentions", corps.mentions.Count.ToString(CultureInfo.InvariantCulture)).ToString());
    }

    private static async Task<(object, string)> InscriptionAsync(SqlConnection baseGreffe, string greffe, string code, int inscription, CancellationToken ct)
    {
        var levee = code == Lrof;
        var trouvees = await LireAsync(baseGreffe, """
            SELECT TOP (1) i.NumeroChrono, i.DateFormalite, i.TypeInscription, a.Id Action, a.IdDossier Dossier, d.NumeroGestion, d.Siren, d.DateRadiation
            FROM rcs.InscriptionRegistre i JOIN rcs.Action a ON a.IdInscriptionRegistre = i.Id JOIN rcs.Dossier d ON d.Id = a.IdDossier WHERE i.Id = @id ORDER BY a.Id
            """, inscription, ct);
        if (trouvees is not [var i]) throw new InvalidDataException("inscription ou dossier introuvable.");
        var siren = ExigerSiren(i["Siren"] as string);
        var mentions = await LireAsync(baseGreffe, "SELECT TypeMention, EstDiffusable, Texte FROM rcs.Mention WHERE IdAction = @id ORDER BY Ordre, Id", (int)i["Action"]!, ct);
        var reference = new ParametresV2().Fixer("CodeMention", levee ? "RO_01" : "RA_04").Fixer("TypeInscription", levee ? "modification" : "radiation").Fixer("NumChrono", (string)i["NumeroChrono"]!)
            .Fixer("DateFormalite", Heure((DateTime)i["DateFormalite"]!)).Fixer("Dossier", i["NumeroGestion"] as string ?? "").Fixer("Siren", siren);
        object corps;
        if (levee)
        {
            var evenement = (await LireAsync(baseGreffe, $"SELECT TOP (1) DateEffet FROM rcs.EvenementRegistre WHERE IdAction = @id AND TypeEvenement IN ({MentionsLevee}, 'RMROF') ORDER BY Ordre, Id", (int)i["Action"]!, ct)).FirstOrDefault()
                ?? throw new InvalidDataException("aucun évènement de levée d'office sur la formalité.");
            var effet = evenement["DateEffet"] as DateTime? ?? throw new InvalidDataException("l'évènement de levée n'a pas de date d'effet.");
            reference.Fixer("DateEffet", Francais(effet));
            // La PREMIÈRE radiation du dossier, pas la dernière : la règle de RIG v2 (ActionsRcs.SelectMany(...).FirstOrDefault).
            var radiation = (await LireAsync(baseGreffe, """
                SELECT TOP (1) e.Id, e.TypeEvenement, e.DateEffet FROM rcs.Action a JOIN rcs.EvenementRegistre e ON e.IdAction = a.Id JOIN rcs.TypeEvenementRegistre t ON t.Code = e.TypeEvenement
                WHERE a.IdDossier = @id AND t.TypeInscription = 'R' ORDER BY a.Id, e.Ordre, e.Id
                """, (int)i["Dossier"]!, ct)).FirstOrDefault();
            var radie = radiation?["DateEffet"] as DateTime?;
            if (radie is { } r) reference.Fixer("DateRadiation", Francais(r)).Fixer("EvenementRcsRadiation", $"{radiation!["Id"]} ({((string)radiation["TypeEvenement"]!).Trim()})");
            var mention = mentions.FirstOrDefault(m => m["TypeMention"] is string t && MentionsLevee.Contains($"'{t.Trim().ToUpperInvariant()}'", StringComparison.Ordinal))
                ?? throw new InvalidDataException("la mention de la levée n'a pas pu être lue.");
            corps = new InpiOfficeModele.Levee { dateEffetEvenement = Jour(effet), dateEffetRadiation = radie is { } x ? Jour(x) : null, observations = mention["Texte"] as string ?? "", siren = siren, numGreffe = "G" + greffe };
        }
        else
        {
            var radie = i["DateRadiation"] as DateTime? ?? throw new InvalidDataException("la date de radiation du dossier est vide.");
            reference.Fixer("DateRadiation", Francais(radie));
            var mention = mentions.FirstOrDefault(m => m["TypeMention"] is string t && t.StartsWith('R')) ?? (mentions.Count == 1 ? mentions[0] : null) ?? throw new InvalidDataException("la mention de la radiation n'a pas pu être lue.");
            if (mention["EstDiffusable"] is not true) throw new InvalidDataException("la mention de la radiation n'est pas diffusable.");
            corps = new InpiOfficeModele.Radiation { dateEffetEvenement = Jour(radie), observations = mention["Texte"] as string ?? "", siren = siren, numGreffe = "G" + greffe };
        }
        // L'INPI doit recevoir la radiation avant sa levée, et la levée avant la radiation suivante.
        await using var cmd = new SqlCommand($"""
            SELECT TOP (1) x.NumeroChrono, x.DateFormalite FROM rcs.Action a JOIN rcs.InscriptionRegistre x ON x.Id = a.IdInscriptionRegistre JOIN v2.PASSAGE_CFE p ON p.PSSGC_ID_PSSCF = a.IdPassageCfe JOIN rcs.Dossier d ON d.Id = a.IdDossier
            WHERE a.IdDossier = @d AND p.PSSGC_TYPE_LIASSE_CFE = 'O' AND x.EtatEnvoiInpi = '{Attente}' AND d.TypeRcs IN ({TypesRcs}) AND x.DateFormalite < @le
              AND {(levee ? "x.TypeInscription = 'R'" : "x.TypeInscription = 'M' AND EXISTS (SELECT 1 FROM rcs.Mention m WHERE m.IdAction = a.Id AND m.TypeMention = 'MORAP')")} ORDER BY x.DateFormalite, x.NumeroChrono
            """, baseGreffe);
        cmd.Parameters.AddWithValue("@d", (int)i["Dossier"]!);
        cmd.Parameters.Add(new SqlParameter("@le", System.Data.SqlDbType.DateTime2) { Value = i["DateFormalite"] });
        await using (var avant = await cmd.ExecuteReaderAsync(ct))
            if (await avant.ReadAsync(ct))
                throw new InvalidDataException($"la {(levee ? "radiation" : "levée de radiation")} d'office {avant.GetString(0)} du {Heure(avant.GetDateTime(1))} est antérieure et en attente d'envoi.");
        return (corps, reference.ToString());
    }

    internal static async Task<IReadOnlyList<string>> PreparerAsync(SqlConnection baseGreffe, SqlConnection cn, string greffe, Func<DateTime> maintenant, ConcurrentDictionary<(string, int), bool>? refusees, CancellationToken ct)
    {
        var erreurs = new List<string>();
        foreach (var code in Codes)
            foreach (var id in (await APreparerAsync(baseGreffe, code, ct)).Where(id => refusees?.ContainsKey((code, id)) != true))
            {
                ct.ThrowIfCancellationRequested();
                try { await UnAsync(baseGreffe, cn, greffe, code, id, maintenant(), ct); }
                catch (Exception e) when (e is InvalidDataException or SqlException)
                {
                    if (refusees is not null) refusees[(code, id)] = true;
                    erreurs.Add($"{code}, {(code == Mof ? "dossier" : "inscription")} {id} du greffe {greffe}, non envoyé à l'INPI : {(e is SqlException sql ? $"SQL {sql.Number}" : e.Message)}");
                }
            }
        return erreurs;
    }

    /// <summary>
    /// ExtraireRig puis ConstruireFichier : le flux et son fichier (le même JSON), puis la ligne du greffe « Envoye ». Les deux bases se valident l'une après l'autre : après une coupure entre les
    /// deux, le même contenu déjà préparé, et non refusé par l'INPI, n'est pas préparé une seconde fois.
    /// </summary>
    private static async Task UnAsync(SqlConnection baseGreffe, SqlConnection cn, string greffe, string code, int id, DateTime le, CancellationToken ct)
    {
        var (corps, reference) = await ComposerAsync(baseGreffe, greffe, code, id, ct);
        var octets = Octets(corps);
        await using (var tx = (SqlTransaction)await cn.BeginTransactionAsync(ct))
        {
            await using var deja = new SqlCommand("""
                SELECT COUNT(*) FROM (SELECT TOP (1) f.Flux, s.Etat FROM edi.FluxSortant f WITH (UPDLOCK, HOLDLOCK) JOIN edi.FichierSortant s ON s.Id = f.IdFichier WHERE f.CodeEdi = @edi AND f.CodeGreffe = @g AND f.RigId = @id ORDER BY f.Id DESC) x
                WHERE x.Etat <> @erreur AND x.Flux = @x
                """, cn, tx);
            deja.Parameters.Add(new SqlParameter("@edi", System.Data.SqlDbType.VarChar, 20) { Value = code });
            deja.Parameters.Add(new SqlParameter("@g", System.Data.SqlDbType.VarChar, 20) { Value = greffe });
            deja.Parameters.AddWithValue("@id", id);
            deja.Parameters.AddWithValue("@erreur", EtatsFichierSortant.EnvoiCftErreur);
            deja.Parameters.Add(new SqlParameter("@x", System.Data.SqlDbType.VarBinary, -1) { Value = octets });
            if (Convert.ToInt32(await deja.ExecuteScalarAsync(ct), CultureInfo.InvariantCulture) == 0)
            {
                var flux = await FluxSortants.EcrireAsync(cn, tx, code, greffe, id, EtatsFluxSortant.Extrait, octets, "TXT", FluxEntrants.Couper(reference, FluxEntrants.LongueurReference), null, le, ct);
                var fichier = await FluxSortants.InscrireFichierAsync(cn, tx, code, "TXT", null, le, ct);
                await FluxSortants.FinirFichierAsync(cn, tx, fichier, $"{greffe}_{code["INPI_".Length..]}_{id}", octets, null, [flux], le, ct);
            }
            await tx.CommitAsync(ct);
        }
        await using var marquer = new SqlCommand(code == Mof ? $"UPDATE rcs.Dossier SET EtatInpi = 'Envoye' WHERE Id = @id AND EtatInpi = '{Attente}'"
            : $"UPDATE rcs.InscriptionRegistre SET EtatEnvoiInpi = 'Envoye' WHERE Id = @id AND EtatEnvoiInpi = '{Attente}'", baseGreffe);
        marquer.Parameters.AddWithValue("@id", id);
        await marquer.ExecuteNonQueryAsync(ct);
    }

    /// <summary>SaveToJson : le JSON mis en page de RIG v2, sans marque d'ordre (File.WriteAllText sans encodage).</summary>
    internal static byte[] Octets(object corps) => Encoding.UTF8.GetBytes(InpiReponses.Formater(InpiReponses.Json(corps)));

    private static string ExigerSiren(string? siren) => string.IsNullOrWhiteSpace(siren) ? throw new InvalidDataException("le SIREN du dossier n'est pas renseigné : corriger le dossier.") : siren.Trim();

    private static string Jour(DateTime d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    private static string Francais(DateTime d) => d.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
    private static string Heure(DateTime d) => d.ToString("dd/MM/yyyy (HH:mm:ss)", CultureInfo.InvariantCulture);

    private static async Task<List<Dictionary<string, object?>>> LireAsync(SqlConnection cn, string sql, int id, CancellationToken ct)
    {
        await using var cmd = new SqlCommand(sql, cn);
        cmd.Parameters.AddWithValue("@id", id);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        var lignes = new List<Dictionary<string, object?>>();
        while (await r.ReadAsync(ct)) lignes.Add(Enumerable.Range(0, r.FieldCount).ToDictionary(r.GetName, i => r.IsDBNull(i) ? null : r.GetValue(i)));
        return lignes;
    }

    // ------------------------------------------------------------------------------------------------ ENVOYER

    internal static async Task<List<(int Fichier, string Code, int Id, bool Tente)>> AEnvoyerAsync(SqlConnection cn, string greffe, CancellationToken ct)
    {
        await using var cmd = new SqlCommand($"""
            SELECT f.Id, f.CodeEdi, x.RigId, CASE WHEN t.IdFichier IS NULL THEN 0 ELSE 1 END FROM edi.FichierSortant f JOIN edi.FluxSortant x ON x.IdFichier = f.Id LEFT JOIN edi.Transport t ON t.IdFichier = f.Id
            WHERE f.CodeEdi IN ({string.Join(", ", Codes.Select(c => $"'{c}'"))}) AND f.Etat = @construit AND x.CodeGreffe = @g ORDER BY f.Id
            """, cn);
        cmd.Parameters.AddWithValue("@construit", EtatsFichierSortant.Construit);
        cmd.Parameters.AddWithValue("@g", greffe);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        var lus = new List<(int, string, int, bool)>();
        while (await r.ReadAsync(ct)) lus.Add((r.GetInt32(0), r.GetString(1), r.GetInt32(2), r.GetInt32(3) == 1));
        return lus;
    }

    private const string SansReponse = "Parti sans réponse de l'INPI : vérifier chez l'INPI s'il l'a reçu avant de le renvoyer.";

    internal static async Task<IReadOnlyList<string>> EnvoyerAsync(SqlConnection cn, InpiApi api, string greffe, string chemin, Func<DateTime> maintenant, CancellationToken ct)
    {
        var erreurs = new List<string>();
        foreach (var f in await AEnvoyerAsync(cn, greffe, ct))
        {
            string? motif;
            var quoi = $"{f.Code}, {(f.Code == Mof ? "dossier" : "inscription")} {f.Id} du greffe {greffe}";
            if (f.Tente) motif = SansReponse;   // le serveur s'est arrêté pendant l'appel
            else
            {
                if (await InpiReponses.ReserverAsync(cn, f.Fichier, false, chemin, maintenant(), ct) is not { } contenu) continue;   // un autre serveur s'en charge
                try
                {
                    await api.RepondreAsync(HttpMethod.Post, chemin, contenu, ct);
                    motif = null;
                }
                catch (InpiInjoignable e) when (RienParti(e))
                {
                    await using var liberer = new SqlCommand("DELETE FROM edi.Transport WHERE IdFichier = @f AND DeposeLe IS NULL", cn);
                    liberer.Parameters.AddWithValue("@f", f.Fichier);
                    await liberer.ExecuteNonQueryAsync(ct);
                    erreurs.Add($"{quoi} : l'INPI est injoignable, rien n'est parti ; le prochain passage recommence ({e.Message})");
                    return erreurs;   // inutile d'essayer les suivants
                }
                catch (InpiInjoignable e) { motif = e.Code is { } c ? $"Refusé par l'INPI ({(int)c}) : {e.Reponse}" : SansReponse; }
            }
            await InpiReponses.FinirAsync(cn, f.Fichier, motif, maintenant(), ct);
            // Le motif de l'INPI peut nommer l'entreprise : il reste sur le fichier.
            if (motif is not null) erreurs.Add($"{quoi} : {(ReferenceEquals(motif, SansReponse) ? SansReponse : "refusé par l'INPI")} Fichier {f.Fichier}.");
        }
        return erreurs;
    }

    /// <summary>La demande n'a pas été prise : jeton refusé, trop de demandes, ou aucune connexion. Un délai dépassé ou une connexion coupée n'en disent rien : elle a pu passer.</summary>
    private static bool RienParti(InpiInjoignable e) => e.Code is HttpStatusCode.Unauthorized or HttpStatusCode.TooManyRequests
        || e.InnerException is InpiInjoignable or HttpRequestException { HttpRequestError: HttpRequestError.ConnectionError or HttpRequestError.NameResolutionError or HttpRequestError.SecureConnectionError };
}
