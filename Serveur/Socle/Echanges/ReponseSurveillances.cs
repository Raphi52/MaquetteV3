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
// CE QUI RESTE À EDI SERPENT : chez RIG v2 ces lignes sont ensuite insérées dans la transmission « Serpent » du greffe (lignes 0100 à 0199), avec ses nantissements. La V3 prépare la réponse, pas cette enveloppe.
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
        await using var cmd = new SqlCommand("SELECT TOP (1) 1 FROM v2.EDI_IS_LOT WHERE ISLOT_ETAT_TRAITEMENT = 'V'", baseGreffe);
        return await cmd.ExecuteScalarAsync(ct) is not null;
    }

    /// <summary>
    /// Un flux par lot validé, UN fichier pour le greffe, puis les lots « émis ». Le fichier d'abord, les lots ensuite : après une coupure entre les deux bases, un lot déjà parti dans un fichier est seulement clos
    /// (_CloturerLotDejaEnvoye). Rend le nom du fichier (null : rien à répondre) et les erreurs.
    /// </summary>
    public static async Task<(string? Nom, IReadOnlyList<string> Erreurs)> EmettreAsync(SqlConnection commune, SqlConnection baseGreffe, string greffe, string? dossier, Func<DateTime> maintenant, CancellationToken ct)
    {
        var (lots, erreurs) = (new List<(int Id, string Numero, string Client, string Arrivee, string Nom)>(), new List<string>());
        await using (var r = await LectureV2.LireAsync(baseGreffe, null, """
            SELECT ISLOT_ID_ISLOT, ISLOT_NUMERO_EDI, ISLOT_CODE_CLIENT, CONVERT(varchar(10), ISLOT_DATE_ARRIVEE, 112) AS Arrivee, ISLOT_NOM_CLIENT FROM v2.EDI_IS_LOT WHERE ISLOT_ETAT_TRAITEMENT = 'V'
            ORDER BY ISLOT_NUMERO_EDI, ISLOT_ID_ISLOT
            """, ct))
            while (await r.ReadAsync(ct)) lots.Add(((int)r[0], T(r, "ISLOT_NUMERO_EDI"), T(r, "ISLOT_CODE_CLIENT"), T(r, "Arrivee"), T(r, "ISLOT_NOM_CLIENT")));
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
        // EdiIsCloturerLot.sql.
        await using var clore = new SqlCommand("UPDATE v2.EDI_IS_LOT SET ISLOT_ETAT_TRAITEMENT = 'E', ISLOT_DATE_CLOTURE = @le WHERE ISLOT_ETAT_TRAITEMENT = 'V' AND ISLOT_ID_ISLOT IN (SELECT CONVERT(int, value) FROM STRING_SPLIT(@lots, ','))", baseGreffe);
        clore.Parameters.Add(new SqlParameter("@le", System.Data.SqlDbType.DateTime) { Value = le });
        clore.Parameters.AddWithValue("@lots", string.Join(',', aClore));
        if (aClore.Count > 0) await clore.ExecuteNonQueryAsync(ct);
        return (nom, erreurs);
    }

    private static async Task<bool> DejaPartiAsync(SqlConnection commune, SqlTransaction tx, string greffe, int lot, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("SELECT TOP (1) 1 FROM edi.FluxSortant WITH (UPDLOCK, HOLDLOCK) WHERE CodeEdi = @edi AND CodeGreffe = @g AND RigId = @lot AND IdFichier IS NOT NULL", commune, tx);
        cmd.Parameters.AddWithValue("@edi", Code);
        cmd.Parameters.AddWithValue("@g", greffe);
        cmd.Parameters.AddWithValue("@lot", lot);
        return await cmd.ExecuteScalarAsync(ct) is not null;
    }

    /// <summary>EdiIsSelectionDebiteur.sql et GenererFichier. Une surveillance rejetée n'a pas d'adresse retenue : on renvoie l'adresse reçue.</summary>
    private static async Task<(List<string> Lignes, string? Erreur)> LignesAsync(SqlConnection baseGreffe, string greffe, (int Id, string Numero, string Client, string Arrivee, string Nom) lot, DateTime le, CancellationToken ct)
    {
        var (lignes, dossiers, sansAdresse) = (new List<string>(), 0, new List<string>());
        void L(string ligne) => lignes.Add(ligne.PadRight(80));
        static string A(string valeur, int longueur) => FluxSortants.Alphanumerique(valeur, longueur);
        var suite = le.ToString("yyyyMMdd", CultureInfo.InvariantCulture) + "51" + greffe + "NAN";
        L("0601" + suite);
        await using var r = await LectureV2.LireAsync(baseGreffe, null, """
            SELECT d.ISDEB_NUM_SURVEILLANCE, d.ISDEB_REF_CLIENT, d.ISDEB_SIREN, d.ISDEB_CODE_CATALOGUE_IP, d.ISDEB_TYPE_MOUVEMENT, ISNULL(d.ISDEB_ID_TRSCOD, 0) AS Surveille, d.ISDEB_DENOMINATION, a.Id AS IdAdresse,
                a.NumeroVoie, a.ComplementNumero, a.TypeVoie, a.NomVoie, ISNULL(a.PreAdresse + ' ', '') + ISNULL(a.SuiteAdresse, '') AS Suite, a.CodePostal, a.Localite
            FROM v2.EDI_IS_DEBITEUR AS d LEFT JOIN rcs.Adresse AS a ON a.Id = ISNULL(d.ISDEB_ID_ADRBS_CIBLE, d.ISDEB_ID_ADRBS) WHERE d.ISDEB_ID_ISLOT = @lot ORDER BY d.ISDEB_ID_ISDEB
            """, ct, new SqlParameter("@lot", lot.Id));
        while (await r.ReadAsync(ct))
        {
            var numero = T(r, "ISDEB_NUM_SURVEILLANCE");
            if (r["IdAdresse"] is DBNull) { sansAdresse.Add(numero); continue; }
            dossiers++;
            L("0602" + suite + lot.Numero + numero);
            L("0642001" + lot.Client + lot.Arrivee + "  " + T(r, "ISDEB_REF_CLIENT").PadRight(15) + T(r, "ISDEB_SIREN").PadLeft(10) + T(r, "ISDEB_CODE_CATALOGUE_IP").PadRight(6) + "  " + T(r, "ISDEB_TYPE_MOUVEMENT")
              + new string(' ', 8) + T(r, "Surveille").PadLeft(8, '0'));
            L("0642010" + T(r, "ISDEB_DENOMINATION").PadRight(64));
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
