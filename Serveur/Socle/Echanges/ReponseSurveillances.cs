using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Supervision;

namespace RigV3.Serveur.Socle.Echanges;

// ============================================================
// LA RÉPONSE AUX ORGANISMES DE SURVEILLANCE (INS_S, lot 17 du plan-30d57fd7, 29/12/2026). ÉTEINTE PAR DÉFAUT.
//
// La V2 : EdiOld\DLL\EdiExtracteurSurvInscr\ExtracteurSurvInscr.cs, repris à l'identique par Edi\DLL\EdiMetier\EdiSerpent\EdiSerpentEdiSortant.Surveillance.cs (2026.6.5). Chaque soir, tous les lots
// validés (« V ») d'un greffe font un fichier : par lot, une entête 0601 et un pied 0698 ; par surveillance, une entête 0602, cinq lignes 0642 et un pied 0697, de 80 caractères au moins. Le lot passe
// « émis » (« E ») et sa date de clôture s'écrit. Un lot en erreur reste validé, son flux le dit, et les autres partent.
//
// LE FICHIER COMPLET, avec les nantissements et l'enveloppe (lignes 0100 à 0199), est celui d'EnvoiExperian.cs, qui reprend ces lignes. Un lot parti par l'un ne repart pas par l'autre.
//
// ANNULER UNE TRANSMISSION : RIG v2 ne le propose pas à l'agent, seulement à l'administrateur des échanges (EdiOld\EXE\AdminAmiEdi\ctlAmiEdiLogTransmission.vb). Et le geste n'y a pas d'effet : il cherche les
// lots par ISLOT_ID_TRANSMISSION_DEPART, vide sur les 6 691 lots de Grenoble. Non repris.
//
// ÉCART VOULU : une surveillance sans adresse met son lot en erreur ; RIG v2 l'écarte du fichier sans le dire (INNER JOIN d'EdiIsSelectionDebiteur.sql). Aucun cas à Grenoble.
// ============================================================
public static class ReponseSurveillances
{
    public const string Code = InscriptionsRecues.CodeSurveillance;

    internal static async Task<bool> DueAsync(SqlConnection baseGreffe, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("SELECT TOP (1) 1 FROM edi.LotSurveillance WHERE Etat = 'V'", baseGreffe);
        return await cmd.ExecuteScalarAsync(ct) is not null;
    }

    /// <summary>
    /// Un flux par lot validé, UN fichier pour le greffe, puis les lots « émis ». Le fichier d'abord, les lots ensuite : après une coupure entre les deux bases, un lot déjà parti dans un fichier est seulement clos
    /// (_CloturerLotDejaEnvoye). Rend le nom du fichier (null : rien à répondre) et les erreurs.
    /// </summary>
    public static async Task<(string? Nom, IReadOnlyList<string> Erreurs)> EmettreAsync(SqlConnection commune, SqlConnection baseGreffe, string greffe, string? dossier, Func<DateTime> maintenant, CancellationToken ct)
    {
        var (lots, erreurs) = (await LotsAsync(baseGreffe, ct), new List<string>());
        if (lots.Count == 0) return (null, erreurs);

        var le = maintenant();
        var aClore = new List<int>();
        string? nom = null;
        await using (var tx = (SqlTransaction)await commune.BeginTransactionAsync(ct))
        {
            var (flux, contenus) = (new List<int>(), new List<string>());
            foreach (var lot in lots)
            {
                ct.ThrowIfCancellationRequested();
                if (await DejaPartiAsync(commune, tx, greffe, lot.Id, ct)) { aClore.Add(lot.Id); continue; }
                var (lignes, erreur) = await LignesAsync(baseGreffe, greffe, lot, le, ct);
                var contenu = string.Join('\n', lignes);
                var id = await FluxSortants.EcrireAsync(commune, tx, Code, greffe, lot.Id, erreur is null ? EtatsFluxSortant.Extrait : EtatsFluxSortant.ErreurExtraction,
                                                        FluxSortants.Ansi.GetBytes(contenu), "TXT", $"Surveillances, lot {lot.Numero}", erreur, le, ct);
                if (erreur is not null) { erreurs.Add($"{Code} : réponse du lot {lot.Numero} (greffe {greffe}) : {erreur}"); continue; }
                flux.Add(id);
                contenus.Add(contenu);
                aClore.Add(lot.Id);
            }
            if (flux.Count > 0)
            {
                var idFichier = await FluxSortants.InscrireFichierAsync(commune, tx, Code, "TXT", null, le, ct);
                nom = $"{Code}_{greffe}_{idFichier.ToString(CultureInfo.InvariantCulture)}.txt";
                // Chaque ligne est PRÉCÉDÉE d'un saut de ligne (GenererFichier) : le fichier commence par une ligne vide.
                var octets = FluxSortants.Ansi.GetBytes(string.Concat(contenus.Select(c => "\n" + c)));
                await FluxSortants.FinirFichierAsync(commune, tx, idFichier, nom, octets, dossier is null ? null : Path.Combine(dossier, nom), flux, le, ct);
                if (dossier is not null)
                {
                    Directory.CreateDirectory(dossier);
                    await File.WriteAllBytesAsync(Path.Combine(dossier, nom), octets, ct);
                }
            }
            await tx.CommitAsync(ct);
        }
        await CloreAsync(baseGreffe, aClore, le, ct);
        return (nom, erreurs);
    }

    /// <summary>Les lots validés, dans l'ordre où ils partent (EdiIsSelectionLot.sql).</summary>
    internal static async Task<List<(int Id, string Numero, string Client, string Arrivee, string Nom)>> LotsAsync(SqlConnection baseGreffe, CancellationToken ct)
    {
        var lots = new List<(int, string, string, string, string)>();
        await using var r = await LectureV2.LireAsync(baseGreffe, null, """
            SELECT Id, NumeroEdi, CodeClient, CONVERT(varchar(10), RecuLe, 112) AS Arrivee, NomClient FROM edi.LotSurveillance WHERE Etat = 'V'
            ORDER BY NumeroEdi, Id
            """, ct);
        while (await r.ReadAsync(ct)) lots.Add(((int)r[0], T(r, "NumeroEdi"), T(r, "CodeClient"), T(r, "Arrivee"), T(r, "NomClient")));
        return lots;
    }

    /// <summary>EdiIsCloturerLot.sql.</summary>
    internal static async Task CloreAsync(SqlConnection baseGreffe, List<int> aClore, DateTime le, CancellationToken ct)
    {
        if (aClore.Count == 0) return;
        await using var clore = new SqlCommand("UPDATE edi.LotSurveillance SET Etat = 'E', ClosLe = @le WHERE Etat = 'V' AND Id IN (SELECT CONVERT(int, value) FROM STRING_SPLIT(@lots, ','))", baseGreffe);
        clore.Parameters.Add(new SqlParameter("@le", System.Data.SqlDbType.DateTime) { Value = le });
        clore.Parameters.AddWithValue("@lots", string.Join(',', aClore));
        await clore.ExecuteNonQueryAsync(ct);
    }

    /// <summary>Le lot est-il déjà dans un fichier, seul (INS_S) ou dans l'envoi du soir à Experian (SERPENT) ?</summary>
    internal static async Task<bool> DejaPartiAsync(SqlConnection commune, SqlTransaction tx, string greffe, int lot, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("SELECT TOP (1) 1 FROM edi.FluxSortant WITH (UPDLOCK, HOLDLOCK) WHERE ((CodeEdi = @edi AND RigId = @lot) OR (CodeEdi = @serpent AND RigId = @lotserpent)) AND CodeGreffe = @g AND IdFichier IS NOT NULL", commune, tx);
        cmd.Parameters.AddWithValue("@edi", Code);
        cmd.Parameters.AddWithValue("@g", greffe);
        cmd.Parameters.AddWithValue("@lot", lot);
        cmd.Parameters.AddWithValue("@serpent", EnvoiExperian.Code);
        cmd.Parameters.AddWithValue("@lotserpent", EnvoiExperian.IdFluxDuLot(lot));
        return await cmd.ExecuteScalarAsync(ct) is not null;
    }

    /// <summary>EdiIsSelectionDebiteur.sql et GenererFichier. Une surveillance rejetée n'a pas d'adresse retenue : on renvoie l'adresse reçue.</summary>
    internal static async Task<(List<string> Lignes, string? Erreur)> LignesAsync(SqlConnection baseGreffe, string greffe, (int Id, string Numero, string Client, string Arrivee, string Nom) lot, DateTime le, CancellationToken ct)
    {
        var (lignes, dossiers, sansAdresse) = (new List<string>(), 0, new List<string>());
        void L(string ligne) => lignes.Add(ligne.PadRight(80));
        static string A(string valeur, int longueur) => FluxSortants.Alphanumerique(valeur, longueur);
        var suite = le.ToString("yyyyMMdd", CultureInfo.InvariantCulture) + "51" + greffe + "NAN";
        L("0601" + suite);
        await using var r = await LectureV2.LireAsync(baseGreffe, null, """
            SELECT d.NumeroSurveillance, d.ReferenceClient, d.Siren, d.CodeCatalogue, d.TypeMouvement, ISNULL(d.IdSocieteSurveillee, 0) AS Surveille, d.Denomination, a.Id AS IdAdresse,
                a.NumeroVoie, a.ComplementNumero, a.TypeVoie, a.NomVoie, ISNULL(a.PreAdresse + ' ', '') + ISNULL(a.SuiteAdresse, '') AS Suite, a.CodePostal, a.Localite
            FROM edi.DebiteurSurveille AS d LEFT JOIN rcs.Adresse AS a ON a.Id = ISNULL(d.IdAdresseSurveillee, d.IdAdresse) WHERE d.IdLotSurveillance = @lot ORDER BY d.Id
            """, ct, new SqlParameter("@lot", lot.Id));
        while (await r.ReadAsync(ct))
        {
            var numero = T(r, "NumeroSurveillance");
            if (r["IdAdresse"] is DBNull) { sansAdresse.Add(numero); continue; }
            dossiers++;
            L("0602" + suite + lot.Numero + numero);
            L("0642001" + lot.Client + lot.Arrivee + "  " + T(r, "ReferenceClient").PadRight(15) + T(r, "Siren").PadLeft(10) + T(r, "CodeCatalogue").PadRight(6) + "  " + T(r, "TypeMouvement")
              + new string(' ', 8) + T(r, "Surveille").PadLeft(8, '0'));
            L("0642010" + T(r, "Denomination").PadRight(64));
            L("0642011");
            L("0642012" + A(T(r, "NumeroVoie") + T(r, "ComplementNumero"), 8) + A(T(r, "TypeVoie"), 4) + A(T(r, "NomVoie"), 20) + A(T(r, "Suite"), 32));
            L("0642013" + A(T(r, "CodePostal"), 5) + A(T(r, "Localite"), 26) + lot.Nom.PadRight(42));
            L("0697" + suite + lot.Numero + numero + " 000005");
        }
        L("0698" + suite + new string(' ', 19) + (dossiers * 7).ToString("000000", CultureInfo.InvariantCulture) + dossiers.ToString("000000", CultureInfo.InvariantCulture));
        return (lignes, sansAdresse.Count == 0 ? null : $"surveillance sans adresse : {string.Join(", ", sansAdresse)}.");
    }

    /// <summary>La valeur telle quelle, vide si absente ; un saut de ligne devient un espace, pour qu'une ligne reste une ligne (_LireLignes, EdiSerpent).</summary>
    private static string T(SqlDataReader r, string colonne)
        => Convert.ToString(r[colonne], CultureInfo.InvariantCulture)!.Replace("\r\n", " ", StringComparison.Ordinal).Replace('\r', ' ').Replace('\n', ' ');
}

/// <summary>L'échange, éteint tant que <see cref="CleGreffes"/> est vide : le soir (<see cref="CleHeure"/>, 20 h 30 comme les clôtures de RIG_DEV), la réponse des lots validés du greffe va au dossier de sortie.</summary>
public sealed class EchangeReponseSurveillances(CatalogueGreffes catalogue, BaseRig commune, JournalErreurs journal, ReglagesSupervision supervision, IConfiguration configuration, TimeProvider? horloge = null)
    : EchangePlanifie(catalogue, commune, journal, supervision, configuration, CleGreffes, horloge)
{
    public const string Section = "Echanges:ReponseSurveillances", CleGreffes = Section + ":Greffes", CleHeure = Section + ":Heure", NomTraitement = "echanges-reponse-surveillances", ChargeEmettre = "emettre";

    public override string Nom => NomTraitement;

    protected override async Task<IReadOnlyList<string>> DuesAsync(FicheGreffe greffe, SqlConnection cn, DateTime local, CancellationToken ct)
    {
        var heure = Heure(CleHeure, new TimeSpan(20, 30, 0));
        if (!Dans(local.TimeOfDay, heure, heure + TimeSpan.FromMinutes(60))) return [];
        await using var baseGreffe = await Catalogue.OuvrirBaseV3Async(greffe.Code, ct);
        return await ReponseSurveillances.DueAsync(baseGreffe, ct) ? [ChargeEmettre] : [];
    }

    protected override async Task<IReadOnlyList<string>> JouerAsync(string greffe, string charge, SqlConnection cn, CancellationToken ct)
    {
        if (charge != ChargeEmettre) throw ChargeInconnue(charge);
        await using var baseGreffe = await Catalogue.OuvrirBaseV3Async(greffe, ct);
        return (await ReponseSurveillances.EmettreAsync(cn, baseGreffe, greffe, Dossier(EnvoiAvisRcsBanqueDeFrance.CleDossierSortie), Maintenant, ct)).Erreurs;
    }
}
