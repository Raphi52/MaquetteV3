using System.Data;
using System.Globalization;
using System.Text;
using System.Web;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Numerotation.Compteur;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Supervision;

namespace RigV3.Serveur.Socle.Echanges;

// LES INTERDITS DE GERER (lot 17 du plan-9ec7f16d). SOURCE (RIG v2) :
//   1. LE FICHIER NATIONAL (FNIG) : Edi\DLL\EdiMetier\EdiFnig (EDI « FNIG »). Les demandes « a envoyer » de l'ecran « Demandes FNIG » partent au service web
//      du FNIG, qui rend le numero national du jugement.
//      NON REPRIS : _ExportCasiersJudiciairesToFnig, la demande tiree d'un casier judiciaire d'evenement (aucune depuis 2022 dans RIG_DEV ; les agents
//      saisissent toutes les demandes dans l'ecran).
//   2. LES INTERDICTIONS ECHUES : EdiInterdictionGerer (EDI « INTERDICTION_GERER »). A la fin d'une interdiction, la mention du dossier n'est plus diffusee
//      et le Kbis du dossier est refait.
// Le casier judiciaire national (EdiCasierJudiciaire) est dans CasierJudiciaireNational.cs.

public enum TypeDemandeFnig { Ajout, Modification, Desactivation }

/// <summary>Le service web du FNIG (Socle\Fnig\ConnecteurFnig.cs). Rend le numero national du jugement ; leve InvalidOperationException avec le motif d'un refus.</summary>
public interface IConnecteurFnig
{
    Task<string?> DeclarerAsync(string url, string agent, TypeDemandeFnig type, string? idFnig, string corps, CancellationToken ct);
}

public static class InterditsFnig
{
    public const string CodeEdi = "FNIG";
    private const string AEnvoyer = "AEnvoyer", Envoye = "Envoye", Erreur = "Erreur";

    public static async Task<bool> DemandesDuesAsync(SqlConnection baseGreffe, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("SELECT TOP (1) 1 FROM v2.CASIER_JUDICIAIRE_FNIG WHERE CFNIG_ETAT_FNIG = @e", baseGreffe);
        cmd.Parameters.AddWithValue("@e", AEnvoyer);
        return await cmd.ExecuteScalarAsync(ct) is not null;
    }

    private sealed record Demande(IReadOnlyDictionary<string, object?> Champs)
    {
        public string T(string colonne) => Champs["CFNIG_" + colonne] as string ?? "";
        public DateTime? D(string colonne) => Champs["CFNIG_" + colonne] as DateTime?;
        public int Id => (int)Champs["CFNIG_ID_CFNIG"]!;
        public int? Casier => Champs["CFNIG_ID_CSRJD"] as int?;
    }

    /// <summary>Les controles de DataFnig(CasierJudiciaireFnig), a leurs messages ; la date de naissance en plus (RIG v2 declarerait une naissance en 1800).</summary>
    private static string? Refus(Demande d, TypeDemandeFnig type) => type switch
    {
        TypeDemandeFnig.Desactivation when d.T("RAISON_ANNULATION").Length == 0 => "Aucune raison renseignée pour la désactivation",
        TypeDemandeFnig.Desactivation => d.T("ID_FNIG").Length == 0 ? "Impossible de désactiver car l'idFnig n'est pas renseigné." : null,
        _ when d.D("DATE_DEBUT_INTERDICTION") is null => "Problème de liaison d'évènement, La date de début d'interdiction n'est pas renseignée",
        _ when d.D("DATE_FIN_INTERDICTION") is null => "Problème de liaison d'évènement, La date de fin d'interdiction n'est pas renseignée",
        _ when string.IsNullOrWhiteSpace(d.T("UTILISATEUR")) => "Problème de liaison d'évènement, Le SID de l'utilisateur n'est pas renseignée",
        _ when d.D("DATE_JUGEMENT") is null => "Problème de liaison d'évènement, La date de jugement n'est pas renseignée",
        _ when string.IsNullOrWhiteSpace(d.T("TYPE_PROHIBITION")) => "Problème de liaison d'évènement, Le type de prohibition n'est pas renseignée",
        _ when string.IsNullOrWhiteSpace(d.T("ADRESSE")) && string.IsNullOrWhiteSpace(d.T("VILLE")) => "Adresse non renseignée",
        _ when d.D("DATE_NAISSANCE") is null => "La date de naissance n'est pas renseignée",
        TypeDemandeFnig.Modification when d.T("ID_FNIG").Length == 0 => "Impossible de mettre à jour car l'idFnig n'est pas renseigné.",
        _ => null,
    };

    /// <summary>ConvertionFnigHelper.ConvertToBodyParamFnig : les champs d'AddUpdateJugement dans leur ordre, chacun suivi de « &amp; », un champ vide compris.</summary>
    private static string Corps(Demande d, IReadOnlyList<IReadOnlyDictionary<string, object?>> entreprises)
    {
        var corps = new StringBuilder();
        void A(string cle, string? valeur) => corps.Append(HttpUtility.UrlEncode(cle, Encoding.UTF8)).Append('=').Append(HttpUtility.UrlEncode(valeur ?? "", Encoding.UTF8)).Append('&');
        static string Jour(DateTime? v) => v!.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        A("date", Jour(d.D("DATE_JUGEMENT")));
        A("prohibitionType", d.T("TYPE_PROHIBITION") == "FP" ? "FP" : "IG");
        A("prohibitionStartDate", Jour(d.D("DATE_DEBUT_INTERDICTION")));
        A("prohibitionEndDate", Jour(d.D("DATE_FIN_INTERDICTION")));
        A("sanction", d.T("SANCTION"));
        for (var i = 0; i < entreprises.Count; i++)
            foreach (var (champ, colonne) in new[] { ("siren", "SIREN"), ("corporateName", "DENOMINATION"), ("street", "ADRESSE"), ("zipCode", "CODE_POSTAL"), ("city", "VILLE"), ("country", "PAYS") })
                A($"companies[{i}][{champ}]", entreprises[i]["CFNET_" + colonne] as string);
        A("person[lastname]", d.T("NOM"));
        A("person[usageLastname]", d.T("NOM_USAGE"));
        A("person[firstnames]", d.T("PRENOM"));
        var ne = d.D("DATE_NAISSANCE")!.Value;
        foreach (var (champ, v) in new[] { ("year", ne.Year), ("month", ne.Month), ("day", ne.Day) }) A($"person[birthday][{champ}]", v.ToString(CultureInfo.InvariantCulture));
        foreach (var (champ, colonne) in new[] { ("countryBirthplace", "PAYS_NAISSANCE"), ("cityBirthplace", "LIEU_NAISSANCE"), ("nationality", "NATIONALITE"), ("firstAddressLine", "ADRESSE"),
                     ("secondAddressLine", "SUITE_ADRESSE"), ("zipCode", "CODE_POSTAL"), ("city", "VILLE"), ("country", "PAYS") })
            A($"person[{champ}]", d.T(colonne));
        A("jurisdiction", d.T("JURIDICTION"));
        return corps.ToString();
    }

    private static async Task<List<IReadOnlyDictionary<string, object?>>> LireAsync(SqlConnection cn, string sql, object parametre, CancellationToken ct)
    {
        await using var cmd = new SqlCommand(sql, cn);
        cmd.Parameters.AddWithValue("@p", parametre);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        var lues = new List<IReadOnlyDictionary<string, object?>>();
        while (await r.ReadAsync(ct)) lues.Add(Enumerable.Range(0, r.FieldCount).ToDictionary(r.GetName, i => r.IsDBNull(i) ? null : r.GetValue(i), StringComparer.OrdinalIgnoreCase));
        return lues;
    }

    /// <summary>ExtraireRig : chaque demande a envoyer est declaree, puis porte son numero national (« Envoye ») ou son motif (« Erreur », que l'ecran permet de renvoyer).
    /// Rend ce qui n'est pas parti.</summary>
    public static async Task<IReadOnlyList<string>> DeclarerAsync(SqlConnection commune, SqlConnection baseGreffe, string greffe, string url, IConnecteurFnig connecteur, Func<DateTime> maintenant, CancellationToken ct)
    {
        var aDire = new List<string>();
        foreach (var champs in await LireAsync(baseGreffe, "SELECT * FROM v2.CASIER_JUDICIAIRE_FNIG WHERE CFNIG_ETAT_FNIG = @p ORDER BY CFNIG_ID_CFNIG", AEnvoyer, ct))
        {
            var d = new Demande(champs);
            var idFnig = d.T("ID_FNIG");
            var type = Enum.TryParse<TypeDemandeFnig>(d.T("TYPE_DEMANDE_FNIG"), out var lu) ? lu : (TypeDemandeFnig?)null;
            var erreur = type is null ? $"Type de demande « {d.T("TYPE_DEMANDE_FNIG")} » non géré" : Refus(d, type.Value);
            var reference = $"{d.T("TYPE_DEMANDE_FNIG")} | idCasierJudiciaire : {d.Casier ?? -1}";
            if (erreur is null)
            {
                // Prise avant l'appel : un arret pendant l'appel laisse la demande en erreur, jamais une seconde declaration du meme jugement.
                if (!await EcrireAsync(baseGreffe, d, AEnvoyer, Erreur, idFnig, "Envoi interrompu : vérifiez au FNIG si la demande est passée avant de la renvoyer.", maintenant(), ct)) continue;
                var corps = type == TypeDemandeFnig.Desactivation ? "cancellationReason=" + HttpUtility.UrlEncode(d.T("RAISON_ANNULATION"), Encoding.UTF8)
                    : Corps(d, await LireAsync(baseGreffe, "SELECT * FROM v2.CASIER_JUDICIAIRE_FNIG_ENTREPRISE WHERE CFNET_ID_CFNIG = @p ORDER BY CFNET_ID_CFNET", d.Id, ct));
                try { idFnig = await connecteur.DeclarerAsync(url, d.T("UTILISATEUR"), type!.Value, idFnig, corps, ct) ?? ""; }
                catch (InvalidOperationException e) { erreur = e.Message; }
                static string Jour(DateTime? v) => v?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) ?? "";
                reference = $"{type} | {d.T("TYPE_PROHIBITION")} | {d.T("NOM")} | {d.T("PRENOM")} | {Jour(d.D("DATE_DEBUT_INTERDICTION"))} | {Jour(d.D("DATE_FIN_INTERDICTION"))} ({(idFnig.Length == 0 ? "???" : idFnig)})";
            }
            var le = maintenant();
            // Le resultat s'ecrit meme si le service s'arrete : l'appel est deja fait.
            await EcrireAsync(baseGreffe, d, null, erreur is null ? Envoye : Erreur, idFnig, erreur, le, CancellationToken.None);
            if (d.Casier is { } casier)
            {
                await using var cmd = new SqlCommand("UPDATE v2.CASIER_JUDICIAIRE SET CSRJD_ID_FNIG = @f WHERE CSRJD_ID_CSRJD = @c", baseGreffe);
                cmd.Parameters.Add(new SqlParameter("@f", SqlDbType.VarChar, 16) { Value = idFnig.Length == 0 ? DBNull.Value : idFnig });
                cmd.Parameters.AddWithValue("@c", casier);
                await cmd.ExecuteNonQueryAsync(CancellationToken.None);
            }
            // Un echange sans fichier : RIG v2 en garde la trace dans ses flux sortants, deja « dans un fichier ».
            await using (var tx = (SqlTransaction)await commune.BeginTransactionAsync(CancellationToken.None))
            {
                await FluxSortants.EcrireAsync(commune, tx, CodeEdi, greffe, d.Id, erreur is null ? EtatsFluxSortant.DansFichier : EtatsFluxSortant.ErreurIntegration, null, "TXT",
                    FluxEntrants.Couper(reference, FluxEntrants.LongueurReference), erreur, le, CancellationToken.None);
                await tx.CommitAsync(CancellationToken.None);
            }
            if (erreur is not null) aDire.Add($"FNIG, demande {d.Id} : {erreur}");
        }
        return aDire;
    }

    private static async Task<bool> EcrireAsync(SqlConnection cn, Demande d, string? attendu, string etat, string idFnig, string? erreur, DateTime le, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            UPDATE v2.CASIER_JUDICIAIRE_FNIG SET CFNIG_DATE_ENVOI = @le, CFNIG_ID_FNIG = @f, CFNIG_ETAT_FNIG = @e, CFNIG_ERREUR_ENVOI_FNIG = @m
            WHERE CFNIG_ID_CFNIG = @id AND (@attendu IS NULL OR CFNIG_ETAT_FNIG = @attendu)
            """, cn);
        cmd.Parameters.Add(new SqlParameter("@le", SqlDbType.DateTime) { Value = le });
        cmd.Parameters.Add(new SqlParameter("@f", SqlDbType.VarChar, 16) { Value = idFnig.Length == 0 ? DBNull.Value : idFnig });
        cmd.Parameters.AddWithValue("@e", etat);
        cmd.Parameters.Add(new SqlParameter("@m", SqlDbType.VarChar, -1) { Value = (object?)erreur ?? DBNull.Value });
        cmd.Parameters.AddWithValue("@id", d.Id);
        cmd.Parameters.Add(new SqlParameter("@attendu", SqlDbType.VarChar, 32) { Value = (object?)attendu ?? DBNull.Value });
        return await cmd.ExecuteNonQueryAsync(ct) == 1;
    }
}

public static class InterdictionsEchues
{
    public const string CodeEdi = "INTERDICTION_GERER";
    private const string NomDemande = "Suppression de la diffusion d'interdiction de gérer";

    /// <summary>_InterdictionsDeGererAExtraire : les mentions encore diffusees dont l'interdiction est finie.</summary>
    private const string Echues = """
        FROM rcs.Mention AS m JOIN rcs.Dossier AS d ON d.Id = m.IdDossier
        WHERE m.DureeInterdiction > 0 AND m.DateJugement IS NOT NULL AND (m.EstDiffusable = 1 OR m.EstDiffusableHistorique = 1) AND DATEADD(month, m.DureeInterdiction, CONVERT(datetime2, m.DateJugement)) < @le
        """;

    public static async Task<bool> DuesAsync(SqlConnection baseGreffe, DateTime le, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("SELECT TOP (1) 1 " + Echues, baseGreffe);
        cmd.Parameters.Add(new SqlParameter("@le", SqlDbType.DateTime2) { Value = le });
        return await cmd.ExecuteScalarAsync(ct) is not null;
    }

    public static async Task<IReadOnlyList<string>> CloreAsync(SqlConnection commune, SqlConnection baseGreffe, string greffe, DistributeurNumeros numeros, Func<DateTime> maintenant, CancellationToken ct)
    {
        var (aDire, mentions) = (new List<string>(), new List<(int Id, int Dossier, string Gestion, DateTime Jugement, int Mois, bool Historique, bool Diffusable)>());
        await using (var cmd = new SqlCommand("SELECT m.Id, m.IdDossier, d.NumeroGestion, CONVERT(datetime, m.DateJugement), m.DureeInterdiction, m.EstDiffusableHistorique, m.EstDiffusable " + Echues + " ORDER BY m.DateJugement DESC", baseGreffe))
        {
            cmd.Parameters.Add(new SqlParameter("@le", SqlDbType.DateTime2) { Value = maintenant() });
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) mentions.Add((r.GetInt32(0), r.GetInt32(1), r.GetString(2), r.GetDateTime(3), r.GetInt32(4), r.GetBoolean(5), r.GetBoolean(6)));
        }
        foreach (var m in mentions)
        {
            ct.ThrowIfCancellationRequested();
            var le = maintenant();
            static string Jour(DateTime v) => v.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
            var reference = $"{m.Gestion} | {Jour(m.Jugement)} | {m.Mois} mois  | {m.Historique} | {m.Diffusable} | {Jour(m.Jugement.AddMonths(m.Mois))}";
            string? erreur = null;
            await using (var tx = (SqlTransaction)await baseGreffe.BeginTransactionAsync(ct))
            {
                try
                {
                    var geste = MessagesExtelia.Geste(baseGreffe, tx, le, numeros);
                    await geste.EcrireAsync("UPDATE rcs.Mention SET EstDiffusable = 0, EstDiffusableHistorique = 0 WHERE Id = @m", ct, new SqlParameter("@m", m.Id));
                    var demande = await MessagesExtelia.DemandeAsync(geste, "XEX", m.Gestion, NomDemande, "AUT", ct, etat: "V");
                    await geste.EcrireAsync("UPDATE v2.DEMANDE SET DMND_ID_DSRCS = @dossier WHERE DMND_ID_DMND = @d", ct, new SqlParameter("@dossier", m.Dossier), new SqlParameter("@d", demande.Id));
                    var ligne = await LignesEditionV2.AjouterAsync(geste, demande.Id, "KBISXML_1_PDF", 1, "Brouillon", "sceau-et-signature", ct, bac: "SB", rectoVerso: true);
                    await geste.EcrireAsync("UPDATE v2.LIGNE_EDITION SET LGEDT_EST_PDF = 1 WHERE LGEDT_ID_LGEDT = @l", ct, new SqlParameter("@l", ligne));
                    // _RenvoyerAExtelia : MiseAjourKBisXml(demande, forcer) -- le Kbis du dossier est refait et repart.
                    var (_, refus) = await MessagesBatchV2.EnfilerKbisAsync(geste, m.Dossier, ct, demande.Numero, forcer: true);
                    if (refus is not null) throw new InvalidOperationException(refus);
                    await tx.CommitAsync(ct);
                    reference += $"  ({demande.Numero})";
                }
                catch (Exception e) when (e is SqlException or InvalidOperationException)
                {
                    await tx.RollbackAsync(CancellationToken.None);
                    erreur = e.Message;
                }
            }
            await using (var tx = (SqlTransaction)await commune.BeginTransactionAsync(ct))
            {
                await FluxSortants.EcrireAsync(commune, tx, CodeEdi, greffe, m.Id, erreur is null ? EtatsFluxSortant.DansFichier : EtatsFluxSortant.ErreurIntegration, null, "TXT",
                    FluxEntrants.Couper(reference, FluxEntrants.LongueurReference), erreur, le, ct);
                await tx.CommitAsync(ct);
            }
            if (erreur is not null) aDire.Add($"Interdiction de gérer échue, dossier {m.Gestion} : {erreur}");
        }
        return aDire;
    }
}

/// <summary>Un echange sans fichier recu : il ne fait que preparer.</summary>
public abstract class EchangeSansReception(CatalogueGreffes catalogue, BaseRig commune, DistributeurNumeros numeros, JournalErreurs journal, ReglagesSupervision supervision, IConfiguration configuration, ILogger log)
    : EchangeJudiciaire(catalogue, commune, numeros, journal, supervision, configuration, log)
{
    protected override bool EstDuGreffe(string nomFichier, string greffe) => false;
    protected override Task<bool> AIntegrerAsync(SqlConnection commune, SqlConnection baseGreffe, string greffe, CancellationToken ct) => Task.FromResult(false);
    protected override Task<string?> RecevoirAsync(SqlConnection commune, string greffe, string nom, byte[] contenu, string chemin, CancellationToken ct) => Task.FromResult<string?>("cet échange ne reçoit pas de fichier");
    protected override Task<IReadOnlyList<string>> IntegrerAsync(SqlConnection commune, SqlConnection baseGreffe, string greffe, CancellationToken ct) => Task.FromResult<IReadOnlyList<string>>([]);
}

/// <summary>LE FNIG. ETEINT PAR DEFAUT : a remplir pour l'allumer, « Echanges:Fnig:Greffes » et « Echanges:Fnig:Url » (GRF_URL_FNIG de la base commune de RIG v2).</summary>
public sealed class EchangeFnig(CatalogueGreffes catalogue, BaseRig commune, DistributeurNumeros numeros, JournalErreurs journal, ReglagesSupervision supervision, IConfiguration configuration,
                                IConnecteurFnig connecteur, ILogger<EchangeFnig> log) : EchangeSansReception(catalogue, commune, numeros, journal, supervision, configuration, log)
{
    public const string NomTraitement = "echanges-fnig";
    public override string Nom => NomTraitement;
    protected override string Section => "Fnig";
    protected override Task<bool> APreparerAsync(SqlConnection commune, SqlConnection baseGreffe, string greffe, CancellationToken ct) => InterditsFnig.DemandesDuesAsync(baseGreffe, ct);
    protected override Task<IReadOnlyList<string>> PreparerAsync(SqlConnection commune, SqlConnection baseGreffe, string greffe, CancellationToken ct)
        => InterditsFnig.DeclarerAsync(commune, baseGreffe, greffe, Exige("Url"), connecteur, () => DateTime.Now, ct);
}

/// <summary>LES INTERDICTIONS ECHUES. ETEINT PAR DEFAUT : « Echanges:InterdictionsEchues:Greffes ». Rien ne sort du greffe.</summary>
public sealed class EchangeInterdictionsEchues(CatalogueGreffes catalogue, BaseRig commune, DistributeurNumeros numeros, JournalErreurs journal, ReglagesSupervision supervision, IConfiguration configuration,
                                               ILogger<EchangeInterdictionsEchues> log) : EchangeSansReception(catalogue, commune, numeros, journal, supervision, configuration, log)
{
    public const string NomTraitement = "interdictions-de-gerer-echues";
    public override string Nom => NomTraitement;
    protected override string Section => "InterdictionsEchues";
    protected override Task<bool> APreparerAsync(SqlConnection commune, SqlConnection baseGreffe, string greffe, CancellationToken ct) => InterdictionsEchues.DuesAsync(baseGreffe, DateTime.Now, ct);
    protected override Task<IReadOnlyList<string>> PreparerAsync(SqlConnection commune, SqlConnection baseGreffe, string greffe, CancellationToken ct)
        => InterdictionsEchues.CloreAsync(commune, baseGreffe, greffe, Numeros, () => DateTime.Now, ct);
}
