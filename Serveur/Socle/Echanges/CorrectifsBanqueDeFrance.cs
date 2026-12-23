using System.Data;
using System.Globalization;
using System.Text;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Numerotation.Compteur;
using RigV3.Serveur.Socle.Comptes;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Supervision;

namespace RigV3.Serveur.Socle.Echanges;

/// <summary>
/// LES DEUX CORRECTIFS À LA DEMANDE DES AVIS RCS DE LA BANQUE DE FRANCE (lot 14 du plan-9ec7f16d, 23/12/2026).
///   - SIREN (EdiCorrSirenBdfRcs.cs) : un avis à envoyer sans SIREN, dont le dossier a le sien, définitif : l'avis le reçoit ;
///   - ÉVÈNEMENTS (EdiCorrEvnEdiBdfRcs.cs, « bug de livraison février 2014 ») : un avis envoyé depuis le 20/02/2014 avec un évènement « libellé inconnu » : ses
///     lignes 27 et 28 sont refaites d'après ses évènements marquants, le nombre de lignes corrigé, et l'avis repart (« 3 » redevient « 2 »).
/// CONSTAT (RIG_DEV et EDI_GREFFE_2025, lus le 23/12/2026) : aucun des deux n'est déclaré dans EDI_SORTANT ; 0 avis « libellé inconnu » sur 271 546 ; 20 avis à
/// envoyer sans SIREN. Ils restent donc ÉTEINTS, greffe par greffe (<see cref="CorrectionsAvisBanqueDeFrance.CleGreffes"/>), jusqu'à ce qu'on en ait besoin.
/// Chaque correction laisse un flux dans la base commune (le texte d'avant pour les évènements) et, pour les évènements, un fichier avec le texte corrigé, comme la V2.
/// ÉCART VOULU : un avis que le correctif ne sait pas lire (évènement inconnu, repères absents) arrête toute la passe dans la V2 ; ici il est signalé et les autres passent.
/// </summary>
public static class CorrectifsBanqueDeFrance
{
    public const string CodeSiren = "CORR_SIREN_BDF_RCS", CodeEvenements = "CORR_EVN_BDF_RCS";

    private const string SansSiren = """
        FROM rcs.Dossier AS d INNER JOIN v2.EDI_BDF_RCS AS e ON d.NumeroGestion = e.DBDRC_NUM_GESTION
        WHERE e.DBDRC_ETAT = '2' AND d.Siren IS NOT NULL AND d.EstSirenProvisoire = 0 AND e.DBDRC_NUM_SIREN IS NULL
        """;

    private const string Inconnus = "FROM v2.EDI_BDF_RCS AS e WHERE e.DBDRC_AVIS LIKE '%libellé inconnu%' AND e.DBDRC_DATE_ENVOI > CONVERT(datetime, '2014-02-20', 102)";

    public static async Task<bool> ACorrigerAsync(SqlConnection baseGreffe, CancellationToken ct)
    {
        await using var cmd = new SqlCommand($"SELECT CASE WHEN EXISTS (SELECT 1 {SansSiren}) OR EXISTS (SELECT 1 {Inconnus}) THEN 1 ELSE 0 END;", baseGreffe) { CommandTimeout = 300 };
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct), CultureInfo.InvariantCulture) == 1;
    }

    private static async Task<List<int>> IdsAsync(SqlConnection cn, string sql, CancellationToken ct)
    {
        var ids = new List<int>();
        await using var cmd = new SqlCommand(sql, cn) { CommandTimeout = 300 };
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) ids.Add(r.GetInt32(0));
        return ids;
    }

    private static async Task<BilanExtraction> CorrigerAsync(SqlConnection baseGreffe, string greffe, string sql, Func<int, SqlTransaction, Task> corriger, CancellationToken ct)
    {
        var ids = await IdsAsync(baseGreffe, sql, ct);
        var (erreurs, faits) = (new List<string>(), 0);
        foreach (var id in ids)
        {
            ct.ThrowIfCancellationRequested();
            await using var tx = (SqlTransaction)await baseGreffe.BeginTransactionAsync(ct);
            try { await corriger(id, tx); await tx.CommitAsync(ct); faits++; }
            catch (Exception e) when (e is SqlException or InvalidOperationException or InvalidDataException)
            {
                erreurs.Add($"Correctif Banque de France, greffe {greffe}, avis {id} non corrigé : {e.Message}");
            }
        }
        return new BilanExtraction(greffe, ids.Count, faits, erreurs);
    }

    /// <summary>EdiCorrSirenBdfRcs.ExtraireRig : l'avis reçoit le SIREN de son dossier ; un flux le dit.</summary>
    public static Task<BilanExtraction> SirensAsync(SqlConnection baseGreffe, SqlConnection commune, string greffe, Func<DateTime> maintenant, CancellationToken ct)
        => CorrigerAsync(baseGreffe, greffe, $"SELECT e.DBDRC_ID_DBDRC {SansSiren} ORDER BY d.DateImmatriculation DESC, e.DBDRC_ID_DBDRC;", async (id, tx) =>
        {
            var l = await AvisJudiciairesBanqueDeFrance.LireAsync(baseGreffe, tx, """
                SELECT TOP (1) e.DBDRC_NUM_GESTION AS Gestion, d.Siren, d.DateImmatriculation AS Immat
                FROM v2.EDI_BDF_RCS AS e INNER JOIN rcs.Dossier AS d ON d.NumeroGestion = e.DBDRC_NUM_GESTION
                WHERE e.DBDRC_ID_DBDRC = @id AND e.DBDRC_NUM_SIREN IS NULL AND e.DBDRC_ETAT = '2' ORDER BY d.Id;
                """, ct, ("@id", id));
            if (l is null) return;   // corrigé par un autre passage
            var reference = $"{l.T("Gestion")} | Siren : ??? (EDI_BDF_RCS) - {l.T("Siren")} (DOSSIER_RCS) | Immat. : {l.D("Immat"):dd/MM/yyyy} | Etat : A envoyer";
            await ExecuterAsync(baseGreffe, tx, "UPDATE v2.EDI_BDF_RCS SET DBDRC_NUM_SIREN = @v WHERE DBDRC_ID_DBDRC = @id;", id, l.T("Siren"), ct);
            var le = maintenant();
            await using var edi = (SqlTransaction)await commune.BeginTransactionAsync(ct);
            var flux = await FluxSortants.EcrireAsync(commune, edi, CodeSiren, greffe, id, EtatsFluxSortant.DansFichier, null, "TXT", reference, null, le, ct);
            await using (var maj = new SqlCommand("UPDATE edi.FluxSortant SET FichierLe = @le WHERE Id = @f;", commune, edi))
            {
                maj.Parameters.Add(new SqlParameter("@le", SqlDbType.DateTime2) { Value = le });
                maj.Parameters.AddWithValue("@f", flux);
                await maj.ExecuteNonQueryAsync(ct);
            }
            await edi.CommitAsync(ct);
        }, ct);

    /// <summary>EdiCorrEvnEdiBdfRcs : l'extraction (le texte d'avant en flux) puis la construction (le texte corrigé en fichier, l'avis à renvoyer), avis par avis.</summary>
    public static Task<BilanExtraction> EvenementsAsync(SqlConnection baseGreffe, SqlConnection commune, string greffe, Func<DateTime> maintenant, CancellationToken ct)
        => CorrigerAsync(baseGreffe, greffe, $"SELECT e.DBDRC_ID_DBDRC {Inconnus} ORDER BY e.DBDRC_ID_DBDRC;", async (id, tx) =>
        {
            var l = await AvisJudiciairesBanqueDeFrance.LireAsync(baseGreffe, tx,
                "SELECT DBDRC_NUM_GESTION AS Gestion, DBDRC_AVIS AS Avis FROM v2.EDI_BDF_RCS WHERE DBDRC_ID_DBDRC = @id;", ct, ("@id", id));
            if (l is null) return;
            var corrige = await CorrigeAsync(baseGreffe, tx, l.T("Gestion"), l.T("Avis"), maintenant(), ct);
            await ExecuterAsync(baseGreffe, tx, "UPDATE v2.EDI_BDF_RCS SET DBDRC_AVIS = @v, DBDRC_ETAT = CASE WHEN DBDRC_ETAT = '3' THEN '2' ELSE DBDRC_ETAT END WHERE DBDRC_ID_DBDRC = @id;",
                id, corrige, ct);
            var le = maintenant();
            await using var edi = (SqlTransaction)await commune.BeginTransactionAsync(ct);
            var flux = await FluxSortants.EcrireAsync(commune, edi, CodeEvenements, greffe, id, EtatsFluxSortant.Extrait, FluxSortants.Ansi.GetBytes(l.T("Avis")), "TXT",
                $"Greffe {greffe} / {l.T("Gestion").Trim()}", null, le, ct);
            var fichier = await FluxSortants.InscrireFichierAsync(commune, edi, CodeEvenements, "TXT", null, le, ct);
            // Le fichier n'est qu'une trace du texte corrigé : la V2 le note « envoyé » sans l'envoyer. Ici sans nom ni dépôt, il ne peut pas partir.
            await FluxSortants.FinirFichierAsync(commune, edi, fichier, $"CORR_EVN_{fichier.ToString(CultureInfo.InvariantCulture)}.txt", FluxSortants.Ansi.GetBytes(corrige), null, [flux], le, ct);
            await using (var maj = new SqlCommand("UPDATE edi.FichierSortant SET Etat = @etat WHERE Id = @f;", commune, edi))
            {
                maj.Parameters.AddWithValue("@etat", EtatsFichierSortant.EnvoiCftSucces);
                maj.Parameters.AddWithValue("@f", fichier);
                await maj.ExecuteNonQueryAsync(ct);
            }
            await edi.CommitAsync(ct);
        }, ct);

    private static async Task ExecuterAsync(SqlConnection cn, SqlTransaction tx, string sql, int id, string valeur, CancellationToken ct)
    {
        await using var cmd = new SqlCommand(sql, cn, tx);
        cmd.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = id });
        cmd.Parameters.Add(new SqlParameter("@v", SqlDbType.VarChar, -1) { Value = valeur });
        await cmd.ExecuteNonQueryAsync(ct);
    }

    /// <summary>« Traitement correctif de l'avis BDF » de la V2 : les lignes 27 et 28 entre le repère « 279990000 » et la ligne 90.</summary>
    private static async Task<string> CorrigeAsync(SqlConnection cn, SqlTransaction tx, string gestion, string avis, DateTime le, CancellationToken ct)
    {
        var debut = avis.IndexOf("279990000", StringComparison.Ordinal);
        var fin = debut < 0 ? -1 : avis.IndexOf("\r\n9000", debut, StringComparison.Ordinal);
        if (fin < 0 || avis.Length < fin + 8 || debut < 127) throw new InvalidDataException("repères « 279990000 » et « 9000 » absents de l'avis");
        var ligne90 = avis.Substring(fin, 8);
        var geste = new GesteEnCours(cn, tx, new GesteEcran(TypeGeste.Agir, [], new Dictionary<string, string>()),
            new Appelant(0, "AMISERVICE", "AMISERVICE", false, false, false), le, new DistributeurNumeros());
        var dossier = await AvisJudiciairesBanqueDeFrance.LireAsync(cn, tx, """
            SELECT TOP (1) d.Id, i.DateFormalite FROM rcs.Dossier AS d
            LEFT JOIN rcs.Action AS a ON a.IdDossier = d.Id LEFT JOIN rcs.InscriptionRegistre AS i ON i.Id = a.IdInscriptionRegistre
            WHERE d.NumeroGestion = @g ORDER BY i.Id DESC;
            """, ct, ("@g", gestion.Trim())) ?? throw new InvalidDataException($"dossier {gestion.Trim()} introuvable");
        var designation = (await SuitesSuppressionPcV2.DebiteurAsync(geste, (int)dossier["Id"]!, null, ct)).Designation;
        var formalite = dossier.D("DateFormalite");
        var lignes = new List<string>();
        foreach (var code in avis.Substring(27, 100).Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var e = await AvisJudiciairesBanqueDeFrance.LireAsync(cn, tx, """
                SELECT EstMarquantBanqueFrance AS Marquant, NumeroBanqueFrance AS Numero, AvecNarratifBanqueFrance AS Narratif, LibelleDeveloppe AS Libelle
                FROM rcs.TypeEvenementRegistre WHERE Code = @c;
                """, ct, ("@c", code)) ?? throw new InvalidDataException($"évènement « {code} » inconnu du greffe");
            if (e["Marquant"] is not true) continue;
            lignes.Add(FichierBanqueDeFrance.Ligne("27" + e.T("Numero") + (formalite?.ToString("yyyyMMdd", CultureInfo.InvariantCulture) ?? "00000000") + "00000000C"));
            var texte = "2801" + designation + ":" + e.T("Libelle") + ":" + (formalite?.ToString("dd/MM/yyyy HH:mm:ss", CultureInfo.InvariantCulture) ?? "");
            if (e["Narratif"] is not true) { lignes.Add(texte.PadRight(AvisRcsBanqueDeFrance.Largeur)); continue; }
            var mention = await AvisJudiciairesBanqueDeFrance.LireAsync(cn, tx, """
                SELECT TOP (1) m.Texte FROM rcs.Mention AS m INNER JOIN rcs.Dossier AS d ON d.Id = m.IdDossier
                WHERE d.NumeroGestion = @g AND m.Texte IS NOT NULL ORDER BY m.IdAction DESC, m.Id DESC;
                """, ct, ("@g", gestion.Trim()));
            texte += ":" + (mention?.T("Texte") ?? "").Replace("\r\n", " ");
            for (var n = 2; texte.Length > AvisRcsBanqueDeFrance.Largeur; n++)
            {
                lignes.Add(texte[..AvisRcsBanqueDeFrance.Largeur]);
                texte = "280" + n.ToString(CultureInfo.InvariantCulture) + texte[AvisRcsBanqueDeFrance.Largeur..];
            }
            lignes.Add(texte.PadRight(AvisRcsBanqueDeFrance.Largeur));
        }
        var corrige = avis[..debut] + string.Join("\r\n", lignes) + avis[fin..];
        return corrige.Replace(ligne90, "\r\n90" + (corrige.Length / AvisRcsBanqueDeFrance.Largeur - 2).ToString("0000", CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }
}

/// <summary>Les correctifs, pour les greffes de <see cref="CleGreffes"/> seulement : dus à toute heure s'il y a un avis à corriger.</summary>
public sealed class CorrectionsAvisBanqueDeFrance(CatalogueGreffes catalogue, BaseRig commune, JournalErreurs journal, ReglagesSupervision supervision,
                                                  IConfiguration configuration, TimeProvider? horloge = null)
    : EchangePlanifie(catalogue, commune, journal, supervision, configuration, CleGreffes, horloge)
{
    public const string CleGreffes = "Echanges:BanqueDeFrance:Correctifs:Greffes", NomTraitement = "echanges-bdf-correctifs", Charge = "corriger";

    public override string Nom => NomTraitement;

    protected override async Task<IReadOnlyList<string>> DuesAsync(FicheGreffe greffe, SqlConnection cn, DateTime local, CancellationToken ct)
    {
        await using var baseGreffe = await Catalogue.OuvrirBaseV3Async(greffe.Code, ct);
        return await CorrectifsBanqueDeFrance.ACorrigerAsync(baseGreffe, ct) ? [Charge] : [];
    }

    protected override async Task<IReadOnlyList<string>> JouerAsync(string greffe, string charge, SqlConnection cn, CancellationToken ct)
    {
        if (charge != Charge) throw ChargeInconnue(charge);
        await using var baseGreffe = await Catalogue.OuvrirBaseV3Async(greffe, ct);
        var sirens = await CorrectifsBanqueDeFrance.SirensAsync(baseGreffe, cn, greffe, Maintenant, ct);
        var evenements = await CorrectifsBanqueDeFrance.EvenementsAsync(baseGreffe, cn, greffe, Maintenant, ct);
        return [.. sirens.Erreurs, .. evenements.Erreurs];
    }
}
