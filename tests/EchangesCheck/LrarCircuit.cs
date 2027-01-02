using RigV3.Bancs;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Data.SqlClient;
using RigV3.Base;
using RigV3.Serveur.Socle.Echanges;

// LE CIRCUIT COMPLET D'UNE LETTRE, DANS LA VRAIE APPLICATION (lot 3 du plan-30d57fd7, 23/12/2026) : ce fichier n'est pas un controle, c'est la DOUBLURE de ce qui
// n'existe pas sur le poste -- le centre d'impression et La Poste. Rien ne sort du poste.
//
//   EchangesCheck.exe --lrar-circuit preparer <jeu.json> <dossier>   une copie A PART du jeu de developpement (base V3 et base commune), ou le centre simule est pose et les
//                                                                    reglages de l'envoi allumes ; <jeu.json> se donne a RIGV3_DONNEES_DEV, <dossier> recoit les ZIP de La Poste ;
//                                                                    affiche les reglages du serveur a poser avant verifier-copie.ps1
//   ... (l'agent signe l'ordonnance a l'ecran ; le serveur met la lettre sous pli)
//   EchangesCheck.exe --lrar-circuit centre <jeu.json> <dossier>     annonce, imprime et affranchit les plis nouveaux, enregistre les statuts de La Poste et depose le ZIP de la
//                                                                    preuve de depot et de l'accuse
//   ... (le serveur les integre ; l'agent ouvre la piece dans le dossier)
//   EchangesCheck.exe --lrar-circuit reposer <jeu.json> <dossier>    La Poste renvoie tout une seconde fois : memes statuts, meme ZIP
//   EchangesCheck.exe --lrar-circuit etat <jeu.json>                 ce que le greffe et le centre portent
//   EchangesCheck.exe --lrar-circuit modeles <jeu.json> [graine]     tous les modeles de lettres, sans ecran (LrarModeles.cs)
//   EchangesCheck.exe --lrar-circuit lettres <jeu.json> [graine]     30 vraies lettres tirees au hasard, avec leurs pieces, comparees a RIG v2 (LrarLettres.cs)
//   EchangesCheck.exe --lrar-circuit retirer <jeu.json>              supprime les deux bases et le jeu
internal static partial class BancLrar
{
    private const string PrefixeCommune = "rigv3_banc_LrarCommune_";

    public static async Task<int> CircuitAsync(string[] args)
    {
        if (args is not [var quoi, var jeu, ..] || quoi is not ("preparer" or "centre" or "reposer" or "etat" or "retirer" or "modeles" or "lettres" or "tirer") || (quoi is "preparer" or "centre" or "reposer" && args.Length < 3))
        {
            Console.WriteLine("Usage : --lrar-circuit preparer|centre|reposer <jeu.json> <dossier des ZIP> ; etat|retirer <jeu.json> ; modeles <jeu.json> [graine] ; lettres <jeu.json> [graine] [par modele] ; tirer - [graine] [par modele]");
            return 2;
        }
        var parModele = int.Parse(args.ElementAtOrDefault(3) ?? "4", CultureInfo.InvariantCulture);
        if (quoi == "tirer")
        {
            Console.WriteLine(string.Join(",", (await TirerLettresAsync(args.ElementAtOrDefault(2) ?? "lot3", parModele)).Select(t => t.Edition)));
            return 0;
        }
        if (quoi == "preparer") return await PreparerCircuitAsync(jeu, args[2]);
        var d = JsonNode.Parse(await File.ReadAllTextAsync(jeu))!;
        string baseV3 = (string)d["baseV3"]!, commune = (string)d["commune"]!;
        if (!baseV3.StartsWith("rigv3_banc_LrarPlieuse_", StringComparison.Ordinal) || !commune.StartsWith(PrefixeCommune, StringComparison.Ordinal))
            throw new InvalidOperationException($"{jeu} ne decrit pas un jeu du circuit : rien n'est touche.");
        var cn = new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs()) { InitialCatalog = baseV3 }.ConnectionString;
        if (quoi != "retirer") await LiensDuJeu.DemandesAsync(cn);
        switch (quoi)
        {
            case "modeles": return await ModelesAsync(cn, (string)d["greffe"]!, args.ElementAtOrDefault(2) ?? "lot3");
            case "lettres": return await LettresAsync(cn, d, args.ElementAtOrDefault(2) ?? "lot3", parModele, args.ElementAtOrDefault(4) == "suite");
            case "centre": await CentreAsync(cn, args[2], (string)d["greffe"]!); break;
            case "reposer":
                foreach (var f in Directory.EnumerateFiles(Path.Combine(args[2], "Traités"), "*.zip")) File.Copy(f, Path.Combine(args[2], Path.GetFileName(f)), overwrite: true);
                // Les memes statuts, enregistres de nouveau par le centre sous d'autres numeros.
                await Sql(cn, """
                    INSERT dbo.SUIVI_ENVELOPPE (SVE_IENV_ID_IMP_ENVELOPPE, SVE_CODE_STATUT, SVE_DATE_HEURE_ENREGISTREMENT_AMITEL, SVE_DATE_DEPOT, SVE_DATE_HEURE_CHANGEMENT_STATUT, SVE_SITE_CHANGEMENT_STATUT)
                    SELECT DISTINCT SVE_IENV_ID_IMP_ENVELOPPE, SVE_CODE_STATUT, SVE_DATE_HEURE_ENREGISTREMENT_AMITEL, SVE_DATE_DEPOT, SVE_DATE_HEURE_CHANGEMENT_STATUT, SVE_SITE_CHANGEMENT_STATUT FROM dbo.SUIVI_ENVELOPPE;
                    """);
                Console.WriteLine("Statuts et ZIP renvoyes une seconde fois.");
                break;
            case "retirer":
                SqlConnection.ClearAllPools();
                foreach (var b in new[] { baseV3, commune })
                    await Sql(BaseJetable.ServeurDesBancs(), $"IF DB_ID('{b}') IS NOT NULL BEGIN ALTER DATABASE [{b}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{b}]; END");
                File.Delete(jeu);
                Console.WriteLine($"Bases {baseV3} et {commune} supprimees.");
                return 0;
        }
        foreach (var (titre, sql) in new[]
        {
            ("lettres du jour (edition, demande, processus, phase, n° de lettre)", "SELECT DMNED_ID_DMNED, NumeroDemande, CodeFonction, DMNED_PHASE_TRAITEMENT, DMNED_NUM_LRAR, DMNED_PLIEUSE_DATE_IMPRESSION, DMNED_PLIEUSE_DATE_REMISE FROM jeu.DemandeEditionV2 JOIN rcs.Demande ON Id = DMNED_ID_DMND WHERE DMNED_MODE_ENVOI & 64 = 64 AND DMNED_DATE_CREATION >= CONVERT(date, DATEADD(DAY, -1, SYSDATETIME()))"),
            ("plis (enveloppe, demande, pli CIP, etat, pieces)", "SELECT IENV_ID_IMP_ENVELOPPE, IENV_NUM_DEMANDE, IENV_CIP_ID_PLI, IENV_ETAT, (SELECT COUNT(*) FROM dbo.IMP_FICHIER WHERE IFIC_ID_IMP_ENVELOPPE = IENV_ID_IMP_ENVELOPPE) FROM dbo.IMP_ENVELOPPE"),
            ("statuts au centre", "SELECT COUNT(*) FROM dbo.SUIVI_ENVELOPPE"),
            ("lettre (n°, date, type, timbre, mode)", "SELECT LRARI_NUM_LRAR, LRARI_DATE_RECEPTION, LRARI_TYPE_DATE, LRARI_SMARTDATA, LRARI_MODE_TRAITEMENT FROM jeu.LettreSuivieV2 WHERE LRARI_ID_ENVELOPPE IN (SELECT IENV_ID_IMP_ENVELOPPE FROM dbo.IMP_ENVELOPPE)"),
            ("statuts au greffe", "SELECT LRDMT_NUM_LRAR, STRING_AGG(LRDMT_CODE_STATUT, ',') FROM jeu.StatutRecommandeV2 WHERE LRDMT_NUM_LRAR IN (SELECT LRARI_NUM_LRAR FROM jeu.LettreSuivieV2 JOIN dbo.IMP_ENVELOPPE ON IENV_ID_IMP_ENVELOPPE = LRARI_ID_ENVELOPPE) GROUP BY LRDMT_NUM_LRAR"),
            ("pieces gardees", "SELECT Numero, Nature, Nom, DATALENGTH(Contenu) FROM edi.PieceLrar"),
            ("classees dans le dossier", "SELECT VGIDX_ID_VGIDX, VGIDX_TYPE_ENTITE, VGIDX_ID_ENTITE, VGIDX_NUM_LRAR, VGIDX_DATE_RECEPTION FROM v2.VIDIGED_INDEX WHERE VGIDX_NUM_LRAR IN (SELECT Numero FROM edi.PieceLrar)"),
        })
        {
            Console.WriteLine(titre + " :");
            foreach (var l in await Lignes(cn, sql)) Console.WriteLine("  " + l);
        }
        return 0;
    }

    private static async Task<int> PreparerCircuitAsync(string jeu, string dossier)
    {
        var source = Environment.GetEnvironmentVariable("RIGV3_DONNEES_DEV") is { Length: > 0 } f ? f
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RigV3", "donnees-dev.json");
        var d = JsonNode.Parse(await File.ReadAllTextAsync(source))!.AsObject();
        if (File.Exists(jeu)) throw new InvalidOperationException($"{jeu} existe : retirer d'abord ce jeu.");
        var serveur = BaseJetable.ServeurDesBancs();
        if (!string.Equals((string)d["serveur"]!, new SqlConnectionStringBuilder(serveur).DataSource, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Le jeu de developpement doit etre sur le serveur local des bancs.");
        var instant = $"{DateTime.UtcNow:yyyyMMdd_HHmmss}_{Guid.NewGuid().ToString("N")[..8]}";
        string baseV3 = "rigv3_banc_LrarPlieuse_" + instant, commune = PrefixeCommune + instant;
        Directory.CreateDirectory(dossier);
        var (deV3, deCommune) = ((string)d["baseV3"]!, (string)d["commune"]!);
        d["baseV3"] = baseV3; d["commune"] = commune;
        await File.WriteAllTextAsync(jeu, d.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));   // avant les bases : « retirer » vaut aussi apres un echec
        foreach (var (de, vers) in new[] { (deV3, baseV3), (deCommune, commune) })
            await Longue(serveur, $"""
                DECLARE @f nvarchar(400) = CONVERT(nvarchar(300), SERVERPROPERTY('InstanceDefaultBackupPath')) + N'/{vers}.bak', @d nvarchar(300) = CONVERT(nvarchar(300), SERVERPROPERTY('InstanceDefaultDataPath')), @s nvarchar(max);
                BACKUP DATABASE [{de}] TO DISK = @f WITH COPY_ONLY, COMPRESSION, INIT;
                SELECT @s = N'RESTORE DATABASE [{vers}] FROM DISK = ''' + @f + N''' WITH ' + STRING_AGG(N'MOVE ''' + name + N''' TO ''' + @d + N'{vers}' + CASE type WHEN 1 THEN N'.ldf' ELSE N'_' + CONVERT(nvarchar(9), file_id) + N'.mdf' END + N'''', N', ')
                FROM [{de}].sys.database_files;
                EXEC (@s);
                EXEC sys.xp_delete_files @f;
                ALTER DATABASE [{vers}] SET RECOVERY SIMPLE;
                """);
        var cn = new SqlConnectionStringBuilder(serveur) { InitialCatalog = baseV3 }.ConnectionString;
        foreach (var b in new[] { baseV3, commune }) await Sql(new SqlConnectionStringBuilder(serveur) { InitialCatalog = b }.ConnectionString, "DECLARE @l sysname = (SELECT name FROM sys.database_files WHERE type = 1); DBCC SHRINKFILE (@l, 64) WITH NO_INFOMSGS;");
        await Sql(new SqlConnectionStringBuilder(serveur) { InitialCatalog = commune }.ConnectionString, "UPDATE soc.Greffe SET BaseV3 = @b, ModifiePar = 'circuit LRAR', ModifieLe = SYSUTCDATETIME() WHERE CodeGreffe = @g", ("@b", baseV3), ("@g", (string)d["greffe"]!));
        await Sql(cn, "DELETE commun.RIG_PARAMETRE WHERE PARAM_NOM IN ('MISE_SOUS_PLI2', 'CI_PREMIUM_DESACTIVATION', 'MODE_ENVOI_LRAR_ACTIF', @a, @b, @c, @d);", ("@a", Delai), ("@b", Ignorer), ("@c", Conserves), ("@d", RetoursLrar.ParametreAttestations));
        await Sql(cn, SchemaPlieuse.Tables);
        await Sql(cn, """
            INSERT commun.RIG_PARAMETRE (PARAM_NOM, PARAM_CODE_GREFFE, PARAM_VALEUR_BOOL) VALUES ('MODE_ENVOI_LRAR_ACTIF', NULL, 1), (@b, NULL, 0);
            INSERT commun.RIG_PARAMETRE (PARAM_NOM, PARAM_VALEUR_INT) VALUES (@a, 48);
            INSERT commun.RIG_PARAMETRE (PARAM_NOM, PARAM_VALEUR_STRING) VALUES (@d, 'ARN;ADD_;BD_');
            UPDATE soc.Reglage SET Valeur = '0', AuteurModif = 'circuit LRAR', DateModif = SYSUTCDATETIME() WHERE Code = 'DELAI_AMIJUD';
            -- L'ordonnance 2026JC00697 (juge-commissaire), signee par RIG v2 le 19/03/2026 avec la vraie lettre EDT0004427122 : elle redevient a signer.
            UPDATE pcol.Decision SET DateDecision = NULL, NumeroRepertoire = NULL WHERE Id = 449812;
            """, ("@g", (string)d["greffe"]!), ("@a", Delai), ("@b", Ignorer), ("@d", RetoursLrar.ParametreAttestations));
        // Le scan de la decision (4 pages) est dans VidiGED, hors du poste : quatre pages fictives prennent sa place.
        using (var scan = new PdfSharp.Pdf.PdfDocument())
        {
            for (var i = 0; i < 4; i++) scan.AddPage();
            using var octets = new MemoryStream();
            scan.Save(octets, false);
            await Sql(cn, """
                INSERT v2.GED_RIG (GDRG_NUM_DOCUMENT, GDRG_EXTENSION, GDRG_NOM_FICHIER, GDRG_FICHIER_PDF, GDRG_DATE_FICHIER_PDF, GDRG_DATE_ARCHIVAGE, GDRG_BASE_VIDIGED, GDRG_LOGIN_NT_ARCHIVAGE, GDRG_VIDIGED_X, GDRG_GUID_VIDIGED)
                SELECT 'SIMULATION-SCAN-449812', 'pdf', 'scan.pdf', @pdf, SYSDATETIME(), '20260319', 'JUDICIAIRE', 'simulation', 0, VGIDX_GUID_DOCUMENT FROM v2.VIDIGED_INDEX WHERE VGIDX_ID_VGIDX = 278395;
                """, ("@pdf", octets.ToArray()));
        }
        Console.WriteLine($"$env:RIGV3_DONNEES_DEV = '{Path.GetFullPath(jeu)}'");
        foreach (var (cle, valeur) in new[]
        {
            (EnvoiLrar.CleGreffe, (string)d["greffe"]!), (EnvoiLrar.CleBase, cn), (RetoursLrarLaPoste.CleGreffes, (string)d["greffe"]!), (RetoursLrarLaPoste.CleBasePlieuse, cn),
            (RetoursLrarLaPoste.CleDepuis, DateTime.Today.AddDays(-30).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)), (RetoursLrarLaPoste.CleDossierPreuves, Path.GetFullPath(dossier)),
        })
            Console.WriteLine($"$env:{cle.Replace(":", "__")} = '{valeur}'");
        return 0;
    }

    /// <summary>Une sauvegarde ou une restauration : sans delai.</summary>
    private static async Task Longue(string connexion, string sql)
    {
        await using var cn = new SqlConnection(connexion);
        await cn.OpenAsync();
        await using var cmd = new SqlCommand(sql, cn) { CommandTimeout = 0 };
        await cmd.ExecuteNonQueryAsync();
    }

    /// <summary>Le centre et La Poste pour les plis pas encore annonces : annonce acceptee, impression, affranchissement, depot il y a quatre jours, remise il y a trois.</summary>
    private static async Task CentreAsync(string cn, string dossier, string greffe)
    {
        var plis = await Brutes(cn, "SELECT IENV_ID_IMP_ENVELOPPE, IENV_CIP_REF_CLIENT, (SELECT TOP (1) LRARI_NUM_LRAR FROM jeu.LettreSuivieV2 WHERE LRARI_ID_ENVELOPPE = IENV_ID_IMP_ENVELOPPE) FROM dbo.IMP_ENVELOPPE WHERE IENV_CODEGREFFE = @g AND IENV_CIP_ID_PLI IS NULL ORDER BY 1", ("@g", greffe));
        var depot = DateTime.Today.AddDays(-4);
        var remise = DateTime.Today.AddDays(-3).AddHours(10).AddMinutes(12);
        // La Poste depose les preuves de depot et les accuses dans deux fichiers : une piece y a son JSON de meme numero.
        using MemoryStream depots = new(), avis = new();
        using (ZipArchive zipDepots = new(depots, ZipArchiveMode.Create, leaveOpen: true), zipAvis = new(avis, ZipArchiveMode.Create, leaveOpen: true))
            foreach (var p in plis)
            {
                var id = (int)p[0]!;
                var cip = "8699" + id.ToString("D10", CultureInfo.InvariantCulture);
                await Sql(cn, """
                    UPDATE dbo.IMP_ENVELOPPE SET IENV_CIP_ID_PLI = @cip, IENV_DATAMATRIX_TIMBRE = @timbre, IENV_CODE_BARRE = 'E' + RIGHT('0000000000' + CONVERT(varchar(10), @id), 10), IENV_POIDS = 20, IENV_PRIX_AFFRANCHISSEMENT = 5.74,
                        IENV_CIP_DATE_HEURE_ANNONCE_PLI = @depot, IENV_CIP_DATE_HEURE_RETOUR_ANNONCE_PLI = @depot, IENV_DATE_IMPRESSION = DATEADD(HOUR, 8, @depot), IENV_DATE_AFFRANCHISSEMENT = DATEADD(HOUR, 11, @depot),
                        IENV_CIP_DATE_HEURE_ANNONCE_DEPOT = DATEADD(HOUR, 12, @depot), IENV_CIP_DATE_HEURE_RETOUR_ANNONCE_DEPOT = DATEADD(HOUR, 13, @depot), IENV_DATE_DISTRIBUTION = @remise WHERE IENV_ID_IMP_ENVELOPPE = @id;
                    INSERT dbo.SUIVI_ENVELOPPE (SVE_IENV_ID_IMP_ENVELOPPE, SVE_CODE_STATUT, SVE_DATE_HEURE_CHANGEMENT_STATUT, SVE_DATE_DEPOT, SVE_SITE_CHANGEMENT_STATUT, SVE_DATE_HEURE_ENREGISTREMENT_AMITEL)
                    SELECT @id, code, le, @depot, site, DATEADD(HOUR, 2, le) FROM (VALUES ('PCHCFM', DATEADD(HOUR, 15, @depot), 'SIMULATION PIC'), ('POCDSP', DATEADD(HOUR, 17, @depot), 'SIMULATION PIC'),
                        ('LIVCFM', @remise, 'SIMULATION PDC'), ('AARCFM', DATEADD(MINUTE, 5, @remise), 'SIMULATION PDC'), ('PODDSP', DATEADD(HOUR, 3, @remise), 'SIMULATION PDC')) AS s (code, le, site);
                    """, ("@id", id), ("@cip", cip), ("@timbre", $"%0038000{cip}601250F03^E{id:D10}"), ("@depot", depot), ("@remise", remise));
                var lettre = new JsonObject { ["compInfo1"] = $"E{id:D10}", ["itemId"] = cip, ["cref1"] = p[1] as string };
                void Ajouter(ZipArchive zip, string nom, byte[] octets) { using var s = zip.CreateEntry(nom).Open(); s.Write(octets); }
                Ajouter(zipDepots, $"PDDNU_{cip}_SIMULATION.pdf", PieceSimulee("PreuveDepot", (string)p[2]!, id, depot));
                Ajouter(zipDepots, $"SPDDNU_{cip}_SIMULATION.json", Encoding.UTF8.GetBytes(new JsonObject { ["letter"] = lettre.DeepClone() }.ToJsonString()));
                Ajouter(zipAvis, $"ARN_{cip}_SIMULATION.pdf", PieceSimulee("AvisReception", (string)p[2]!, id, remise));
                Ajouter(zipAvis, $"SARN_{cip}_SIMULATION.json", Encoding.UTF8.GetBytes(new JsonObject { ["ackReceipt"] = new JsonArray(new JsonObject { ["letter"] = lettre, ["newDeliveryDate"] = remise.ToString("yyyy-MM-dd'T'HH:mm:ss.fff", CultureInfo.InvariantCulture) }) }.ToJsonString()));
            }
        if (plis.Count > 0)
            foreach (var (nom, octets) in new[] { ("PDDNU", depots), ("ARN", avis) })
                await File.WriteAllBytesAsync(Path.Combine(dossier, $"{nom}_SIMULATION_{DateTime.Now:yyyyMMddHHmmss}.zip"), octets.ToArray());
        Console.WriteLine($"{plis.Count} pli(s) annonce(s), affranchi(s) et remis ; ZIP depose dans {dossier}.");
    }

    private static byte[] PieceSimulee(string nature, string numero, int enveloppe, DateTime le)
    {
        var titre = nature == "PreuveDepot" ? "Preuve de dépôt" : "Avis de réception";
        using var pdf = new RigV3.Serveur.Socle.Editions.DocumentPdf(titre, "Simulation LRAR");
        pdf.NouvellePage();
        pdf.Texte(50, 70, titre, RigV3.Serveur.Socle.Editions.DocumentPdf.Police(24, true));
        pdf.Texte(50, 120, $"Lettre {numero}  —  pli {enveloppe}", RigV3.Serveur.Socle.Editions.DocumentPdf.Police(14));
        pdf.Texte(50, 150, $"{(nature == "PreuveDepot" ? "Déposé" : "Remis")} le {le:dd/MM/yyyy HH:mm}  —  SIMULATION, rien n'est parti à La Poste", RigV3.Serveur.Socle.Editions.DocumentPdf.Police(12));
        return pdf.Enregistrer();
    }
}
