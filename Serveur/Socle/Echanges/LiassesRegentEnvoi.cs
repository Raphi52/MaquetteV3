using System.Collections.Concurrent;
using System.Data;
using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.Comptes;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Supervision;

namespace RigV3.Serveur.Socle.Echanges;

/// <summary>
/// LE PASSAGE DU SOIR DES LIASSES REGENT (EDI « LIASSE_CFE » de RIG v2, LiasseCfeEdiSortant.cs ; lot 15 du plan-9ec7f16d, 24/12/2026).
/// 1. RÉDIGER : chaque formalité validée qui se transmet et n'a pas encore sa liasse (RIG v2 la rédige dans le poste à la validation ; son batch
///    RegenererLiassesCfeManquantes rattrape les oublis avec la même règle).
/// 2. EXTRAIRE : une liasse « AEnvoyer » devient un flux par organisme, hors chambres de métiers (M), d'agriculture (X) et de commerce (C), que RIG v2 exclut aussi.
/// 3. CONSTRUIRE : un fichier par organisme, qui réunit ses liasses, déposé dans Echanges:DossierSortie. Rien n'est envoyé.
/// Une formalité refusée va au journal une fois par jour et n'arrête pas les autres. ÉTEINT tant que <see cref="CleGreffes"/> est vide.
/// </summary>
public sealed class LiassesRegentEnvoi(CatalogueGreffes catalogue, BaseRig commune, JournalErreurs journal, ReglagesSupervision supervision, IConfiguration configuration, TimeProvider? horloge = null)
    : EchangePlanifie(catalogue, commune, journal, supervision, configuration, CleGreffes, horloge)
{
    public const string CleGreffes = "Echanges:LiassesRegent:Greffes", NomTraitement = "echanges-liasses-regent", Charge = "envoyer", CodeEdi = "LIASSE_CFE";

    /// <summary>Le premier jour dont la V3 rédige les liasses (« 2027-01-04 ») : avant, RIG v2 les a envoyées. Obligatoire.</summary>
    public const string CleDepuis = "Echanges:LiassesRegent:Depuis";

    public const string CleHeure = "Echanges:LiassesRegent:Heure", CleFin = "Echanges:LiassesRegent:Fin";

    // EDI_SORTANT de la base EDI de RIG v2, ligne LIASSE_CFE. Les codes client et abonné du greffe sont des réglages (Echanges:LiassesRegent:3801:CodeClient, :CodeAbonne).
    private const string CodeNumero = "FORMAFORM", TypeFichier = "FORMA", Plateforme = "FORM";

    private readonly BaseRig commune = commune;
    private readonly ConcurrentDictionary<(string Greffe, DateOnly Jour), ConcurrentDictionary<int, bool>> refusees = new();

    public override string Nom => NomTraitement;

    private DateTime Depuis => DateTime.TryParseExact(Configuration[CleDepuis]?.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d
        : throw new InvalidOperationException($"{CleDepuis} doit dire à partir de quel jour (« aaaa-mm-jj ») la V3 émet les liasses.");

    // La formalité validée, transmise par voie électronique, sans liasse, dont un évènement se transmet (« IMPO » : jamais).
    private const string SqlARediger = """
        SELECT a.Id FROM rcs.Action a JOIN v2.PASSAGE_CFE p ON p.PSSGC_ID_PSSCF = a.IdPassageCfe JOIN rcs.InscriptionRegistre i ON i.Id = a.IdInscriptionRegistre
        WHERE a.EtatAction = '2' AND p.PSSGC_EMISSION_EDI = 1 AND p.PSSGC_NUM_LIAISON LIKE 'G%' AND i.DateFormalite >= @depuis
          AND NOT EXISTS (SELECT 1 FROM v2.CFE_LIASSE_XML_FILE f WHERE f.LIAFILE_ID_ACTRC = a.Id)
          AND EXISTS (SELECT 1 FROM rcs.EvenementRegistre e JOIN edi.EquivalenceCode n ON n.Partenaire = 'NfeaiEmission' AND n.Liste = 'rcs.TypeEvenementRegistre' AND n.CodeGreffe = e.TypeEvenement
                      WHERE e.IdAction = a.Id AND n.CodePartenaire <> 'IMPO')
        ORDER BY a.Id;
        """;

    private const string SqlAExtraire = """
        SELECT x.LIAXML_ID_LIAXML FROM v2.CFE_LIASSE_XML x JOIN v2.CFE_LIASSE_XML_FILE f ON f.LIAFILE_ID_LIAFILE = x.LIAXML_ID_LIAFILE
        WHERE x.LIAXML_ETAT = 'AEnvoyer' AND x.LIAXML_DESTINATAIRE NOT LIKE '[MXC]%' AND f.LIAFILE_DATE_CREATION >= @depuis ORDER BY x.LIAXML_ID_LIAXML;
        """;

    private async Task<List<int>> IdsAsync(SqlConnection cn, string sql, CancellationToken ct)
    {
        var ids = new List<int>();
        await using var cmd = new SqlCommand(sql, cn) { CommandTimeout = 300 };
        cmd.Parameters.Add(new SqlParameter("@depuis", SqlDbType.DateTime) { Value = Depuis });
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) ids.Add(r.GetInt32(0));
        return ids;
    }

    private ConcurrentDictionary<int, bool> RefuseesDuJour(string greffe)
    {
        var jour = DateOnly.FromDateTime(Maintenant());
        foreach (var ancien in refusees.Keys.Where(k => k.Jour != jour).ToList()) refusees.TryRemove(ancien, out _);
        return refusees.GetOrAdd((greffe, jour), _ => new());
    }

    protected override async Task<IReadOnlyList<string>> DuesAsync(FicheGreffe greffe, SqlConnection cn, DateTime local, CancellationToken ct)
    {
        if (!Dans(local.TimeOfDay, Heure(CleHeure, new TimeSpan(20, 0, 0)), Heure(CleFin, new TimeSpan(6, 0, 0)))) return [];
        await using var baseGreffe = await Catalogue.OuvrirBaseV3Async(greffe.Code, ct);
        var deja = RefuseesDuJour(greffe.Code);
        return (await IdsAsync(baseGreffe, SqlARediger, ct)).Exists(id => !deja.ContainsKey(id)) || (await IdsAsync(baseGreffe, SqlAExtraire, ct)).Exists(id => !deja.ContainsKey(-id))
               || (await FluxSortants.AReunirAsync(cn, null, CodeEdi, [greffe.Code], ct)).Count > 0 ? [Charge] : [];
    }

    protected override async Task<IReadOnlyList<string>> JouerAsync(string greffe, string charge, SqlConnection cn, CancellationToken ct)
    {
        if (charge != Charge) throw ChargeInconnue(charge);
        var dossier = Dossier(EnvoiAvisRcsBanqueDeFrance.CleDossierSortie)!;
        string Code(string nom) => Configuration[$"Echanges:LiassesRegent:{greffe}:{nom}"] is { Length: > 0 } v ? v.Trim()
            : throw new InvalidOperationException($"Echanges:LiassesRegent:{greffe}:{nom} est vide : il vient de CODE_GREFFE, dans la base EDI de RIG v2 (code abonné de l'EDI LIASSE_CFE : 9031 pour 3801, 9013 pour 0101).");
        var (client, abonne) = (Code("CodeClient"), Code("CodeAbonne"));
        var erreurs = new List<string>();
        var deja = RefuseesDuJour(greffe);
        await using var baseGreffe = await Catalogue.OuvrirBaseV3Async(greffe, ct);
        foreach (var action in (await IdsAsync(baseGreffe, SqlARediger, ct)).Where(id => !deja.ContainsKey(id)))
            await EssayerAsync(action, $"Formalité {action} du greffe {greffe}, liasse non rédigée", () => RedigerAsync(baseGreffe, greffe, action, ct));
        foreach (var liasse in (await IdsAsync(baseGreffe, SqlAExtraire, ct)).Where(id => !deja.ContainsKey(-id)))
            await EssayerAsync(-liasse, $"Liasse {liasse} du greffe {greffe} non extraite", () => ExtraireAsync(baseGreffe, cn, greffe, liasse, ct));
        await ConstruireAsync(cn, greffe, client, abonne, dossier, ct);
        return erreurs;

        async Task EssayerAsync(int cle, string quoi, Func<Task> faire)
        {
            ct.ThrowIfCancellationRequested();
            try { await faire(); }
            catch (Exception e) when (e is SqlException or InvalidOperationException or InvalidDataException or FormatException or XmlException)
            {
                deja[cle] = true;
                erreurs.Add($"{quoi} : {e.Message}");
            }
        }
    }

    /// <summary>_GenereLiasseInitiale (Message_Regent_V2016_02_Xml.cs) : la liasse et une ligne par organisme, ou rien. Une liasse écrite entre-temps n'est pas doublée.</summary>
    private async Task RedigerAsync(SqlConnection baseGreffe, string greffe, int action, CancellationToken ct)
    {
        await using var tx = (SqlTransaction)await baseGreffe.BeginTransactionAsync(ct);
        var g = new GesteEnCours(baseGreffe, tx, new GesteEcran(TypeGeste.Creer, [], new Dictionary<string, string>()), new Appelant(0, NomTraitement, NomTraitement, false, false, false), Maintenant(), null!);
        var l = await LiassesRegent.RedigerAsync(g, greffe, action, Maintenant(), ct) ?? throw new InvalidDataException("aucun de ses évènements ne se transmet.");
        if (l.Destinataires.Count == 0) throw new InvalidDataException("aucun organisme ne reçoit cette liasse.");
        await using var cmd = new SqlCommand("""
            SET XACT_ABORT ON;
            IF EXISTS (SELECT 1 FROM v2.CFE_LIASSE_XML_FILE WITH (UPDLOCK, HOLDLOCK) WHERE LIAFILE_ID_ACTRC = @a) RETURN;
            INSERT INTO v2.CFE_LIASSE_XML_FILE (LIAFILE_DATE_CREATION, LIAFILE_XML, LIAFILE_ID_ACTRC, LIAFILE_LISTE_CODE_EVT) VALUES (@le, @x, @a, @evts);
            DECLARE @f int = CONVERT(int, SCOPE_IDENTITY());
            INSERT INTO v2.CFE_LIASSE_XML (LIAXML_ID_LIAFILE, LIAXML_DATE_CREATION, LIAXML_DESTINATAIRE, LIAXML_ETAT)
            SELECT @f, @le, value, 'AEnvoyer' FROM STRING_SPLIT(@organismes, ';', 1) ORDER BY ordinal;
            """, baseGreffe, tx);
        cmd.Parameters.Add(new SqlParameter("@a", SqlDbType.Int) { Value = action });
        cmd.Parameters.Add(new SqlParameter("@le", SqlDbType.DateTime) { Value = Maintenant() });
        cmd.Parameters.Add(new SqlParameter("@x", SqlDbType.NVarChar, -1) { Value = l.Xml });
        cmd.Parameters.Add(new SqlParameter("@evts", SqlDbType.VarChar, 200) { Value = string.Join(";", l.Evenements) });
        cmd.Parameters.Add(new SqlParameter("@organismes", SqlDbType.VarChar, -1) { Value = string.Join(";", l.Destinataires) });
        await cmd.ExecuteNonQueryAsync(ct);
        await tx.CommitAsync(ct);
    }

    /// <summary>
    /// ExtraireRig(greffe, idCfeLiasseXml) : le flux de l'organisme, puis la liasse « Envoye ». Les deux bases se valident l'une après l'autre : après une coupure entre les deux, le flux
    /// encore libre est repris (FluxSortants.EcrireAsync), et celui qui est déjà dans un fichier n'est jamais écrit une seconde fois.
    /// </summary>
    private async Task ExtraireAsync(SqlConnection baseGreffe, SqlConnection cn, string greffe, int id, CancellationToken ct)
    {
        string xml, destinataire, numero, gestion, evenements;
        int action, fichier;
        bool jamaisEnvoyee;
        await using (var lire = new SqlCommand("""
            SELECT f.LIAFILE_XML, RTRIM(x.LIAXML_DESTINATAIRE), ISNULL(RTRIM(p.PSSGC_NUM_LIAISON), ''), ISNULL(d.NumeroGestion, ''), ISNULL(f.LIAFILE_LISTE_CODE_EVT, ''), f.LIAFILE_ID_ACTRC, f.LIAFILE_ID_LIAFILE,
                CASE WHEN x.LIAXML_DATE_ENVOI IS NULL THEN 1 ELSE 0 END
            FROM v2.CFE_LIASSE_XML x JOIN v2.CFE_LIASSE_XML_FILE f ON f.LIAFILE_ID_LIAFILE = x.LIAXML_ID_LIAFILE JOIN rcs.Action a ON a.Id = f.LIAFILE_ID_ACTRC
            LEFT JOIN v2.PASSAGE_CFE p ON p.PSSGC_ID_PSSCF = a.IdPassageCfe LEFT JOIN rcs.Dossier d ON d.Id = a.IdDossier WHERE x.LIAXML_ID_LIAXML = @id;
            """, baseGreffe))
        {
            lire.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = id });
            await using var r = await lire.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct) || r.IsDBNull(0) || r.GetString(0).Length == 0) throw new InvalidDataException("son XML ou sa formalité est introuvable.");
            (xml, destinataire, numero, gestion, evenements, action, fichier, jamaisEnvoyee) = (r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4), r.GetInt32(5), r.GetInt32(6), r.GetInt32(7) == 1);
        }
        // Liasses.CheckNumeroLiaison : le numéro du XML (C02) est celui du passage, sur 12 caractères.
        var c02 = XDocument.Parse(xml).Descendants("C02").FirstOrDefault()?.Value ?? "";
        if (numero.Length == 0 || c02 != (numero.Length > 12 ? numero[..12] : numero)) throw new InvalidDataException($"le numéro de liaison du XML (« {c02} ») n'est pas celui de la formalité (« {numero} »).");
        var references = new ParametresV2().Fixer("Destinataire", destinataire).Fixer("IdActionRcs", action.ToString(CultureInfo.InvariantCulture)).Fixer("NumeroLiasseInitiale", numero)
            .Fixer("NumDossierRcs", gestion).Fixer("Evts", evenements.Replace(';', '-'));

        await using var tx = (SqlTransaction)await cn.BeginTransactionAsync(ct);
        await using (var parti = new SqlCommand("SELECT COUNT(*) FROM edi.FluxSortant WITH (UPDLOCK, HOLDLOCK) WHERE CodeEdi = @edi AND CodeGreffe = @g AND RigId = @id AND IdFichier IS NOT NULL;", cn, tx))
        {
            parti.Parameters.AddWithValue("@edi", CodeEdi);
            parti.Parameters.AddWithValue("@g", greffe);
            parti.Parameters.AddWithValue("@id", id);
            if (!jamaisEnvoyee || Convert.ToInt32(await parti.ExecuteScalarAsync(ct), CultureInfo.InvariantCulture) == 0)
                await FluxSortants.EcrireAsync(cn, tx, CodeEdi, greffe, id, EtatsFluxSortant.Extrait, Utf8.GetBytes(LiassesRegent.Pour(destinataire, Maintenant(), [xml])), "XML", references.ToString(), null, Maintenant(), ct);
        }
        await tx.CommitAsync(ct);
        await using var marquer = new SqlCommand("""
            UPDATE v2.CFE_LIASSE_XML SET LIAXML_ETAT = 'Envoye', LIAXML_DATE_ENVOI = @le WHERE LIAXML_ID_LIAXML = @id AND LIAXML_ETAT = 'AEnvoyer';
            UPDATE v2.CFE_LIASSE_XML_FILE SET LIAFILE_ETAT = 'E', LIAFILE_DATE_ENVOI = @le WHERE LIAFILE_ID_LIAFILE = @f;
            """, baseGreffe);
        marquer.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = id });
        marquer.Parameters.Add(new SqlParameter("@f", SqlDbType.Int) { Value = fichier });
        marquer.Parameters.Add(new SqlParameter("@le", SqlDbType.DateTime) { Value = Maintenant() });
        await marquer.ExecuteNonQueryAsync(ct);
    }

    private static readonly UTF8Encoding Utf8 = new(false);

    /// <summary>ConstruireFichier(greffe) : un fichier XML par organisme, chacun dans sa transaction.</summary>
    private async Task ConstruireAsync(SqlConnection cn, string greffe, string client, string abonne, string dossier, CancellationToken ct)
    {
        while (true)
        {
            await using var tx = (SqlTransaction)await cn.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
            // Deux passages ne construisent pas le même fichier : le second attend, puis ne trouve plus rien.
            await using (var verrou = new SqlCommand("EXEC sp_getapplock @Resource = @cle, @LockMode = N'Exclusive', @LockOwner = N'Transaction', @LockTimeout = -1;", cn, tx))
            {
                verrou.Parameters.AddWithValue("@cle", $"edi-construire-{CodeEdi}-{greffe}");
                await verrou.ExecuteNonQueryAsync(ct);
            }
            var organismes = new Dictionary<int, string>();
            await using (var lire = new SqlCommand("SELECT Id, Reference FROM edi.FluxSortant WHERE CodeEdi = @edi AND CodeGreffe = @g AND Etat = @extrait;", cn, tx))
            {
                lire.Parameters.AddWithValue("@edi", CodeEdi);
                lire.Parameters.AddWithValue("@g", greffe);
                lire.Parameters.AddWithValue("@extrait", EtatsFluxSortant.Extrait);
                await using var r = await lire.ExecuteReaderAsync(ct);
                while (await r.ReadAsync(ct)) organismes[r.GetInt32(0)] = new ParametresV2(r.IsDBNull(1) ? "" : r.GetString(1)).Lire("Destinataire") ?? "";
            }
            var groupe = (await FluxSortants.AReunirAsync(cn, tx, CodeEdi, [greffe], ct)).GroupBy(f => organismes[f.Id]).FirstOrDefault();
            if (groupe is null) return;
            var le = Maintenant();
            var octets = Utf8.GetBytes(LiassesRegent.Pour(groupe.Key, le, [.. groupe.Select(f => Utf8.GetString(f.Flux))]));
            await TransmissionsInfogreffe.DeposerAsync(cn, tx, commune.OuvrirAsync, greffe, new GreffeInfogreffe(client, abonne, ""), new TypeFichierInfogreffe(CodeEdi, TypeFichier, Plateforme, CodeNumero, ""), "xml",
                _ => (octets, null), [.. groupe], dossier, le, ct);
        }
    }
}
