using System.Data;
using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using RigV3.Bancs;
using RigV3.Base;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Import;
using RigV3.Serveur.Numerotation.Compteur;
using RigV3.Serveur.Socle.Comptes;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;
using RigV3.Serveur.Socle.Editions;

// LES MINUTES DE LA « RÉDACTION DU JUGEMENT » (processus REDA, 5 092 des 8 149 minutes depuis 2025 ; lot 8 du plan-9ec7f16d, 23/12/2026 ;
// Serveur\Socle\EcransMain\MinuteRedaction.cs). Trois preuves :
//   1. LE TIRAGE : vingt minutes REDA de RIG_DEV tirees au sort (l'empreinte SHA-256 de leur identifiant : la requete se rejoue a l'identique), leur
//      decision recopiee dans une base jetable, puis la demande que la V3 poserait comparee colonne a colonne a celle de RIG v2 (hors DMNED_IMPRIMANTE :
//      l'agent la choisit au tableau des editions, quatre files differentes dans ce tirage) ;
//   2. LE DOCUMENT : cinq minutes tirees de meme, tous processus confondus, refaites depuis la base jetable, assemblees par Word et comparees a celles
//      que RIG v2 a rangees, comme les cinq minutes choisies de Minutes.cs ;
//   3. LE GESTE, sur la copie ecrivable de la base V3 (ProductionAsync) : « Imprimer la minute seule » joue comme par l'ecran, ses refus et leurs jumeaux.
internal static partial class Programme
{
    private const int TirageMinutes = 20, TirageDocuments = 5;

    /// <summary>Les tables et colonnes que MinutesAudience.DemandeMinuteAsync lit, et le lien d'une decision vers elles.</summary>
    private static readonly (string Table, string Colonnes, string Filtre)[] SourcesMinute =
    [
        ("DECISION_JUDICIAIRE", "*", "DCJDC_ID_DCJDC IN ({0})"),
        ("INSTANCE", "*", "INSTN_ID_INSTN IN (SELECT DCJDC_ID_INSTN FROM dbo.DECISION_JUDICIAIRE WHERE DCJDC_ID_DCJDC IN ({0}))"),
        ("TYPE_DECISION", "*", "1 = 1"),
        ("DOCUMENT_DOSSIER", "DCMDS_ID_DCMDS, DCMDS_CODE_ENTITE, DCMDS_VALEUR_ID_METIER, DCMDS_ID_JUG", "DCMDS_CODE_ENTITE = 'REDA_DECI_JUD' AND DCMDS_VALEUR_ID_METIER IN ({0})"),
        ("JUGE", "*", "1 = 1"),
    ];

    /// <summary>Ce que MinutesAudience.PreparerAsync lit de plus, au modele de la V3.</summary>
    private static readonly (string Table, string Requete)[] SourcesDocument =
    [
        ("pcol.Decision", "SELECT * FROM dbo.DECISION_JUDICIAIRE WHERE DCJDC_ID_DCJDC IN ({0})"),
        ("pcol.Instance", "SELECT * FROM dbo.INSTANCE WHERE INSTN_ID_INSTN IN (SELECT DCJDC_ID_INSTN FROM dbo.DECISION_JUDICIAIRE WHERE DCJDC_ID_DCJDC IN ({0}))"),
        ("pcol.TypeDecision", "SELECT * FROM dbo.TYPE_DECISION"),
        ("v2.DOCUMENT_DOSSIER", "SELECT * FROM dbo.DOCUMENT_DOSSIER WHERE DCMDS_CODE_ENTITE = 'REDA_DECI_JUD' AND DCMDS_VALEUR_ID_METIER IN ({0})"),
        ("v2.GED_RIG", "SELECT GDRG_ID_GED_RIG, GDRG_NUM_DOCUMENT, GDRG_NOM_FICHIER, GDRG_FICHIER, GDRG_FICHIER_PDF, GDRG_DATE_ARCHIVAGE, GDRG_DATE_FICHIER_PDF, GDRG_GUID_VIDIGED, GDRG_BASE_VIDIGED FROM dbo.GED_RIG "
                       + "WHERE GDRG_NUM_DOCUMENT IN (SELECT DCMDS_NUM_DOCUMENT_1 FROM dbo.DOCUMENT_DOSSIER WHERE DCMDS_CODE_ENTITE = 'REDA_DECI_JUD' AND DCMDS_VALEUR_ID_METIER IN ({0}))"),
        ("v2.SECTION_MAQUETTE", "SELECT * FROM dbo.SECTION_MAQUETTE"), ("v2.PARAM_EDITIONS", "SELECT * FROM dbo.PARAM_EDITIONS"),
        ("edi.ModeleEdition", "SELECT PRMED_CODE AS Code, PRMED_CODE_MAQUETTE AS CodeMaquette FROM dbo.PARAMETRE_EDITION"), ("v2.MAQUETTE", "SELECT MQTT_CODE_MAQUETTE, MQTT_NUM_DOCUMENT FROM dbo.MAQUETTE"),
        ("pcol.Annotation", "SELECT * FROM dbo.ANNOTATION WHERE ANNOT_ID_DCJDC IN ({0})"),
        ("pcol.Juge", "SELECT * FROM dbo.JUGE"), ("pcol.Siege", "SELECT * FROM dbo.SIEGER"), ("pcol.Composition", "SELECT * FROM dbo.COMPOSITION"),
        ("v2.VIDIGED_DJ", "SELECT * FROM dbo.VIDIGED_DJ WHERE VGDDJ_ID_DCJDC IN ({0})"),
        ("v2.VIDIGED_INDEX", "SELECT VGIDX_GUID_DOCUMENT, VGIDX_NB_PAGES FROM dbo.VIDIGED_INDEX WHERE VGIDX_GUID_DOCUMENT IN (SELECT VGDDJ_GUID_DOCUMENT FROM dbo.VIDIGED_DJ WHERE VGDDJ_ID_DCJDC IN ({0}))"),
        ("pcol.AppelAffaire", "SELECT APPAF_ID_APPAF AS Id, APPAF_ID_ADNC AS IdAudience, APPAF_ID_CMAUD AS IdComposition FROM dbo.APPEL_AFFAIRE WHERE APPAF_ID_INSTN IN (SELECT DCJDC_ID_INSTN FROM dbo.DECISION_JUDICIAIRE WHERE DCJDC_ID_DCJDC IN ({0}))"),
        ("pcol.Audience", "SELECT AUDNC_ID_ADNC AS Id, AUDNC_DATE AS DateAudience FROM dbo.AUDIENCE_CABINET"),
        ("ref.Civilite", "SELECT R_CIVILITE_VALEUR AS Code FROM dbo.CIVILITE"),
        ("ref.GreffierAssermente", "SELECT GRASS_ID_GRASS AS Id, GRASS_PRENOM AS Prenom, GRASS_NOM AS Nom, GRASS_CIVILITE AS Civilite FROM dbo.GREFFIER_ASSERMENTE"),
        ("soc.Reglage", "SELECT RTRIM(PARAM_CODE) AS Code, RTRIM(PARAM_VALEUR) AS Valeur, PARAM_DATE_CREATION AS DateCreation FROM dbo.PARAMETRAGE WHERE PARAM_CODE LIKE 'REDA[_]%'"),
    ];

    /// <summary>« --minutes-tirees=JGTE,JGTC,JGTG [--par-modele=N] [--graine=…] » : les expeditions, copies et grosses, que l'impression legale fait du meme jugement avec l'en-tete et
    /// la fin de leur type, tirees au sort et comparees comme les minutes (lot 21 du plan-30d57fd7, 31/12/2026).</summary>
    private static async Task TirageRedaAsync(SqlConnection v3, SqlConnection v2, string types, string sortie)
    {
        foreach (var type in types.Split(',')) await MinutesTireesAsync(v3, v2, sortie, type, TirageParModele);
    }

    /// <summary>Des minutes (ou un autre type de l'impression legale) tirees au sort parmi toutes celles que RIG v2 a rangees en Word depuis 2025, refaites et comparees mot a mot.</summary>
    private static async Task MinutesTireesAsync(SqlConnection v3, SqlConnection v2, string sortie, string type = MinutesAudience.TypeDocument, int nombre = TirageDocuments)
    {
        var decisions = new List<int>();
        await using (var cmd = new SqlCommand($"""
            SELECT TOP ({nombre}) CAST(LTRIM(RTRIM(e.DMNED_VALEUR_ID_SOURCE)) AS int) FROM dbo.DEMANDE_EDITION AS e
            JOIN dbo.GED_RIG AS g ON g.GDRG_NUM_DOCUMENT = e.DMNED_NUM_DOCUMENT_EDITION
            WHERE e.DMNED_TYPE_DOCUMENT = @type AND e.DMNED_CODE_ENTITE_SOURCE = 'DECISION_JUD' AND e.DMNED_DATE_CREATION >= '20250101' AND g.GDRG_NOM_FICHIER LIKE '%.doc' AND DATALENGTH(g.GDRG_FICHIER) > 0
              AND (@type = 'JGTM' OR EXISTS (SELECT 1 FROM dbo.DOCUMENT_DOSSIER AS dd JOIN dbo.GED_RIG AS j ON j.GDRG_NUM_DOCUMENT = dd.DCMDS_NUM_DOCUMENT_1 AND DATALENGTH(j.GDRG_FICHIER) > 0
                   WHERE dd.DCMDS_CODE_ENTITE = 'REDA_DECI_JUD' AND dd.DCMDS_VALEUR_ID_METIER = TRY_CONVERT(int, e.DMNED_VALEUR_ID_SOURCE)))
            ORDER BY HASHBYTES('SHA2_256', @graine + CONVERT(varchar(12), e.DMNED_ID_DMNED))
            """, v2) { CommandTimeout = 300 })
        {
            cmd.Parameters.AddWithValue("@type", type);
            cmd.Parameters.Add("@graine", SqlDbType.VarChar, 40).Value = Argument("--graine=")?.Split('=', 2)[1] ?? "";
            await using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync()) if (r.GetInt32(0) is var dj && !decisions.Contains(dj)) decisions.Add(dj);
        }
        Console.WriteLine();
        Console.WriteLine($"=== {MinutesAudience.Gabarits[type]} REDA tirées au sort, document entier : décisions {string.Join(", ", decisions)}");
        await using (var cmd = new SqlCommand("""
            SELECT COUNT(*), SUM(CASE WHEN DATALENGTH(g.GDRG_FICHIER) > 0 THEN 1 ELSE 0 END), SUM(CASE WHEN DATALENGTH(j.GDRG_FICHIER) > 0 THEN 1 ELSE 0 END),
                   SUM(CASE WHEN DATALENGTH(g.GDRG_FICHIER) > 0 AND DATALENGTH(j.GDRG_FICHIER) > 0 THEN 1 ELSE 0 END)
            FROM dbo.DEMANDE_EDITION AS e
            LEFT JOIN dbo.GED_RIG AS g ON g.GDRG_NUM_DOCUMENT = e.DMNED_NUM_DOCUMENT_EDITION
            OUTER APPLY (SELECT TOP (1) DCMDS_NUM_DOCUMENT_1 FROM dbo.DOCUMENT_DOSSIER WHERE DCMDS_CODE_ENTITE = 'REDA_DECI_JUD'
                         AND DCMDS_VALEUR_ID_METIER = TRY_CONVERT(int, e.DMNED_VALEUR_ID_SOURCE) ORDER BY DCMDS_ID_DCMDS DESC) AS dd
            LEFT JOIN dbo.GED_RIG AS j ON j.GDRG_NUM_DOCUMENT = dd.DCMDS_NUM_DOCUMENT_1
            WHERE e.DMNED_TYPE_DOCUMENT = @type AND e.DMNED_DATE_CREATION >= '20250101'
            """, v2) { CommandTimeout = 300 })
        {
            cmd.Parameters.AddWithValue("@type", type);
            await using var r = await cmd.ExecuteReaderAsync();
            if (await r.ReadAsync()) Console.WriteLine($"INFO  : RIG_DEV, {r[0]} documents {type} depuis 2025 : {r[1]} ont encore leur document en GED, {r[2]} leur jugement rédigé, {r[3]} les deux");
        }
        await using var jetable = await BaseJetable.CreerAsync("MinutesTirees");
        await using var cn = new SqlConnection(jetable.Connexion);
        await cn.OpenAsync();
        foreach (var schema in new[] { "v2", "soc", "pcol", "ref", "edi" }) await new SqlCommand($"CREATE SCHEMA {schema}", cn).ExecuteNonQueryAsync();
        foreach (var (table, requete) in SourcesDocument)
            await RecopierAsync(v2, string.Format(CultureInfo.InvariantCulture, requete, string.Join(", ", decisions)), cn, table);
        await RecopierAsync(v3, "SELECT TypeEdition, Partie, Version, Fichier, Origine FROM soc.GabaritReda", cn, "soc.GabaritReda");
        var identiques = 0;
        foreach (var dj in decisions)
        {
            var avant = Echecs.Count;
            await MinuteAsync(cn, v2, dj, sortie, type);
            if (Echecs.Count == avant) identiques++;
        }
        Console.WriteLine($"INFO  : {type} tirées au sort : {identiques}/{decisions.Count} documents identiques à ceux de RIG v2");
    }

    private static async Task MinutesRedactionAsync(SqlConnection v3, SqlConnection v2, string sortie)
    {
        await MinutesTireesAsync(v3, v2, sortie);
        Console.WriteLine();
        Console.WriteLine($"=== Minutes de la « Rédaction du jugement » : {TirageMinutes} minutes REDA de RIG_DEV tirées au sort");
        var v2Lignes = new List<(int Edition, int Decision, Dictionary<string, string> Colonnes)>();
        await using (var cmd = new SqlCommand($"""
            SELECT TOP ({TirageMinutes}) e.DMNED_ID_DMNED, CAST(LTRIM(RTRIM(e.DMNED_VALEUR_ID_SOURCE)) AS int) AS Decision, {string.Join(", ", ColonnesMinuteComparees.Select(c => "e." + c))}
            FROM dbo.DEMANDE_EDITION AS e JOIN dbo.DEMANDE AS d ON d.DMND_ID_DMND = e.DMNED_ID_DMND
            WHERE e.DMNED_TYPE_DOCUMENT = 'JGTM' AND d.DMND_CODE_PROSS = 'REDA' AND e.DMNED_CODE_ENTITE_SOURCE = 'DECISION_JUD' AND e.DMNED_DATE_CREATION >= '20250101'
            ORDER BY HASHBYTES('SHA2_256', CONVERT(varchar(12), e.DMNED_ID_DMNED))
            """, v2) { CommandTimeout = 180 })
        await using (var r = await cmd.ExecuteReaderAsync())
            while (await r.ReadAsync())
            {
                var colonnes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                for (var i = 2; i < r.FieldCount; i++) colonnes[r.GetName(i)] = Valeur(r.IsDBNull(i) ? null : r.GetValue(i));
                v2Lignes.Add((r.GetInt32(0), r.GetInt32(1), colonnes));
            }
        Exiger(v2Lignes.Count == TirageMinutes, $"tirage : {v2Lignes.Count} minutes REDA depuis 2025 ({string.Join(", ", v2Lignes.Select(l => l.Edition))})");
        if (v2Lignes.Count == 0) return;

        await using var jetable = await BaseJetable.CreerAsync("MinutesRedaction");
        await using var cn = new SqlConnection(jetable.Connexion);
        await cn.OpenAsync();
        await new SqlCommand("CREATE SCHEMA v2", cn).ExecuteNonQueryAsync();
        await new SqlCommand("CREATE SCHEMA soc", cn).ExecuteNonQueryAsync();
        var decisions = string.Join(", ", v2Lignes.Select(l => l.Decision).Distinct());
        foreach (var (table, colonnes, filtre) in SourcesMinute)
            await RecopierAsync(v2, $"SELECT {colonnes} FROM dbo.{table} WHERE {string.Format(CultureInfo.InvariantCulture, filtre, decisions)}", cn, Organes.Roles.Concat<CarteTable>(Instances.Tables).FirstOrDefault(r => r.V2 == table)?.Cible ?? $"v2.{table}");
        await RecopierAsync(v2, "SELECT RTRIM(PARAM_CODE) AS Code, RTRIM(PARAM_VALEUR) AS Valeur FROM dbo.PARAMETRAGE WHERE PARAM_CODE LIKE 'REDA[_]%'", cn, "soc.Reglage");

        var identiques = 0;
        foreach (var (edition, decision, attendu) in v2Lignes)
        {
            var posee = await MinutesAudience.DemandeMinuteAsync(cn, null, decision, default, seule: true);
            string Obtenu(string colonne) => Valeur(posee.Colonnes.GetValueOrDefault(RigV3.Serveur.Import.Editions.ColonnesDeLEdition()[colonne["DMNED_".Length..]]!));
            var ecarts = attendu.Where(c => Obtenu(c.Key) != c.Value)
                .Select(c => $"{c.Key} V2 « {c.Value} » V3 « {Obtenu(c.Key)} »").ToList();
            if (ecarts.Count == 0 && posee.Garder) identiques++;
            else Console.WriteLine($"INFO  : minute {edition} (décision {decision}) : {(posee.Garder ? "" : "non gardée ; ")}{string.Join(" ; ", ecarts)}");
        }
        Exiger(identiques >= v2Lignes.Count * 0.9, $"minutes REDA tirées au sort : {identiques}/{v2Lignes.Count} identiques à RIG v2 sur {ColonnesMinuteComparees.Length} colonnes");
    }

    /// <summary>Le resultat de <paramref name="sql"/> dans une table neuve de la base jetable, aux memes types.</summary>
    private static async Task RecopierAsync(SqlConnection source, string sql, SqlConnection cible, string table)
    {
        (sql, table) = await LiensDuJeu.EnTableNeuveAsync(sql, cible, table);
        var lignes = new DataTable();
        await using (var cmd = new SqlCommand(sql, source) { CommandTimeout = 180 })
        await using (var r = await cmd.ExecuteReaderAsync()) lignes.Load(r);
        static string Type(Type t) => t == typeof(int) ? "int" : t == typeof(short) ? "smallint" : t == typeof(bool) ? "bit" : t == typeof(DateTime) ? "datetime" : t == typeof(byte[]) ? "varbinary(max)" : t == typeof(Guid) ? "uniqueidentifier"
            : t == typeof(byte) ? "tinyint" : t == typeof(long) ? "bigint" : t == typeof(decimal) ? "decimal(18, 4)" : t == typeof(double) ? "float" : "nvarchar(max)";
        await new SqlCommand($"CREATE TABLE {table} ({string.Join(", ", lignes.Columns.Cast<DataColumn>().Select(c => $"{c.ColumnName} {Type(c.DataType)} NULL"))})", cible).ExecuteNonQueryAsync();
        using var copie = new SqlBulkCopy(cible) { DestinationTableName = table };
        await copie.WriteToServerAsync(lignes);
    }

    /// <summary>« Imprimer la minute seule » sur la copie ecrivable : une decision a jugement redige, mise « révisé à rendre » comme apres la validation greffe.</summary>
    private static async Task GesteMinuteRedactionAsync(SqlConnection cn)
    {
        const int decision = 449921;
        const string prefixe = "rédaction, minute seule";
        // Le journal des gestes nomme un compte de la base.
        var agent = new Appelant((int)(await new SqlCommand("SELECT MIN(Id) FROM soc.Compte", cn).ExecuteScalarAsync())!, "BANC", "BANC", false, false, false);
        Task<ResultatGeste> Jouer(int id) => EcrivainsEcrans.JouerAsync(EcritureRedaction.Ecran, nameof(MinuteRedaction), MinuteRedaction.JouerAsync, cn,
            new GesteEcran(TypeGeste.Agir, [id.ToString(CultureInfo.InvariantCulture)], new Dictionary<string, string>()), agent, DateTime.Now, new DistributeurNumeros(), default);
        async Task<int> Minutes()
        {
            await using var cmd = new SqlCommand("SELECT COUNT(*) FROM edi.Edition WHERE TypeDocument = 'JGTM' AND ValeurSource = '449921'", cn);
            return (int)(await cmd.ExecuteScalarAsync())!;
        }
        const string jugement = "(SELECT DCMDS_NUM_DOCUMENT_1 FROM v2.DOCUMENT_DOSSIER WHERE DCMDS_CODE_ENTITE = 'REDA_DECI_JUD' AND DCMDS_VALEUR_ID_METIER = @e)";
        var avant = await Minutes();

        await Ecrire(cn, "UPDATE pcol.Decision SET EtatRedaction = '4' WHERE Id = @e", decision);
        var rendue = await Jouer(decision);
        await Ecrire(cn, "UPDATE pcol.Decision SET EtatRedaction = '3' WHERE Id = @e", decision);
        await Ecrire(cn, $"UPDATE v2.GED_RIG SET GDRG_LOGIN_NT_EXTRACTION = 'UN AGENT' WHERE GDRG_NUM_DOCUMENT IN {jugement}", decision);
        var ouverte = await Jouer(decision);
        await Ecrire(cn, $"UPDATE v2.GED_RIG SET GDRG_LOGIN_NT_EXTRACTION = NULL WHERE GDRG_NUM_DOCUMENT IN {jugement}", decision);
        Exiger(!rendue.Fait && rendue.Message.Contains("révisé à rendre") && !ouverte.Fait && ouverte.Message.Contains("bloquée") && await Minutes() == avant,
            $"{prefixe} : une décision déjà rendue, ou dont le jugement est ouvert par un agent, est refusée sans rien écrire ({rendue.Message} | {ouverte.Message})");

        var fait = await Jouer(decision);
        Exiger(fait is { Fait: true, Editions: [{ IdEdition: > 0 }] } && await Minutes() == avant + 1, $"{prefixe} : une minute de plus au tableau des éditions ({fait.Message})");
        if (fait.Editions is not [{ IdEdition: var edition }]) return;
        var ligne = await LigneAsync(cn, "jeu.DemandeEditionV2", "DMNED_ID_DMNED", edition);
        var demande = await LigneAsync(cn, "jeu.DemandeV2", "DMND_ID_DMND", ligne!["DMNED_ID_DMND"]!);
        var dossier = await LigneAsync(cn, "jeu.DossierDemandeV2", "DSSDM_ID_DMND", ligne["DMNED_ID_DMND"]!);
        Exiger((string)demande!["DMND_CODE_PROSS"]! == "REDA" && (string)demande["DMND_ETAT_DEMANDE"]! == "V" && Regex.IsMatch((string)demande["DMND_LES_NUMEROS"]!, @"^\S+ \S+")
               && ((string)dossier!["DSSDM_CODE_SEQUENCEUR"]!).Trim() == "2J",
            $"{prefixe} : sur une demande REDA validée de l'instance, rôle et minute dans ses numéros (« {demande["DMND_LES_NUMEROS"]} »)");
        Exiger(await LigneAsync(cn, "pcol.Decision", "Id", decision) is { } d && ((string)d["EtatRedaction"]!).Trim() == "3", $"{prefixe} : la décision garde son état");
        var vue = await EditionsV2.DocumentAsync(cn, edition, DateTime.Now, default);
        Exiger(vue is { Type: PaquetMinuteReda.Type, Contenu.Length: > 0 }, $"{prefixe} : « Visualiser » donne la minute au Word du poste ({vue?.Motif ?? "paquet complet"})");
    }
}
