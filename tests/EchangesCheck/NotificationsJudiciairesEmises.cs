using System.Text;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using RigV3.Bancs;
using RigV3.Base;
using RigV3.Serveur.Socle.Echanges;

// LES NOTIFICATIONS JUDICIAIRES ÉMISES ET NOS RÉPONSES AUX LEURS (lot 31 du plan-9ec7f16d) : « EchangesCheck --notifications-judiciaires [n] », avec
// RIGV3_FORMALITES_REFERENCE=RIG_DEV (lecture seule). Deux témoins :
//   - RIG v2 lui-même : la référence de TOUS ses flux judiciaires du greffe 3801 gardés par EDI_GREFFE_2025 (il n'en garde plus le XML) ;
//   - son code, compilé tel quel (OracleV2/OracleNotif.proj) et joué sur les mêmes lignes : n notifications et n réponses tirées au sort par HASHBYTES (0 : toutes),
//     comparées octet par octet. Le témoin valide aussi chaque XML contre le schéma de l'échange.
// Les tables de RIG v2 utiles à ces cas sont d'abord recopiées dans une base jetable ; le témoin et la V3 partent de la même copie.
internal static partial class BancDemat
{
    private static readonly string[] TablesNotifications = ["PROCEDURE_COLLECTIVE", "EVENEMENT_PROCEDURE", "ETABLISSEMENT_PC", "CODE_EVE_PRO", "DEMANDE", "DEMAT_NOTIF", "FACTURE", "EDI_MOF", "DOSSIER_DEMANDE",
        "DEBITEUR_AUTRE", "DEMANDE_EDITION"];

    public static async Task NotificationsJudiciairesAsync(string racine, string sourcesV2, Action<bool, string> exiger, int parSorte)
    {
        await using var commune = await BaseJetable.CreerAsync("NotifJudEdi");
        await using var greffe = await BaseJetable.CreerAsync("NotifJudGreffe");
        await using var temoin = await BaseJetable.CreerAsync("NotifJudTemoin");
        foreach (var b in new[] { commune, greffe }) await Migrateur.AppliquerAsync(b.Connexion, Path.Combine(racine, "Base", "migrations"));
        var (cn, edi, v2) = (greffe.Connexion, commune.Connexion, temoin.Connexion);
        await using var communeSql = new SqlConnection(edi);
        await using var greffeSql = new SqlConnection(cn);
        await communeSql.OpenAsync();
        await greffeSql.OpenAsync();
        foreach (var t in TablesNotifications.Concat(["GED_RIG"])) await CopierStructure(RigDev, cn, "dbo." + t);
        await Jouer(cn, "DECLARE @s nvarchar(max) = N''; SELECT @s += N'ALTER SCHEMA v2 TRANSFER dbo.' + QUOTENAME(name) + N';' FROM sys.tables WHERE schema_id = SCHEMA_ID('dbo'); EXEC (@s);");
        await LiensDuJeu.DemandesDUnExtraitAsync(cn);
        await FabriqueesAsync(cn, edi, communeSql, greffeSql, exiger);
        if (Environment.GetEnvironmentVariable("RIGV3_FORMALITES_REFERENCE") != "RIG_DEV") { Console.WriteLine("Notifications judiciaires réelles : non jouées, RIGV3_FORMALITES_REFERENCE=RIG_DEV requis."); return; }

        // --- Les cas : chaque flux émis par RIG v2, sa ligne du greffe, sa référence.
        var flux = await Lignes(EdiDev, "SELECT FLUSOR_ID_FLUSOR id, FLUSOR_CODE_EDI edi, FLUSOR_RIG_ID rig, FLUSOR_REFERENCE r, FLUSOR_DATE_CREATION le FROM dbo.FLUX_SORTANT WHERE FLUSOR_CODE_EDI IN ('NOTIFICATIONS_JUD', 'NOTIFICATIONS_REPJUD') AND FLUSOR_CODE_GREFFE = '3801' AND FLUSOR_ETAT = 2 ORDER BY FLUSOR_ID_FLUSOR");
        static string Liste(IEnumerable<object?> ids) => string.Join(",", ids.Where(i => i is not null).Distinct().DefaultIfEmpty(0));
        var jud = Liste(flux.Where(f => (string)f["edi"]! == "NOTIFICATIONS_JUD").Select(f => f["rig"]));
        var rep = Liste(flux.Where(f => (string)f["edi"]! == "NOTIFICATIONS_REPJUD").Select(f => f["rig"]));
        await TemoinAsync(v2, jud, rep);
        await RepriseAsync(cn, temoin.Nom);
        Console.WriteLine($"  {flux.Count} flux judiciaires émis par RIG v2 pour 3801, du {flux[0]["le"]:dd/MM/yyyy} au {flux[^1]["le"]:dd/MM/yyyy}");

        // --- 1. La référence de chaque flux.
        var emetteurs = (await Lignes(v2, "SELECT DMTNTF_ID_DMTNTF id, RTRIM(DMTNTF_CODE_GREFFE_EMETTEUR) g FROM dbo.DEMAT_NOTIF")).ToDictionary(l => (int)l["id"]!, l => NotificationsGreffes.GreffeEchange((string)l["g"]!));
        foreach (var f in flux.Where(f => (string)f["edi"]! == "NOTIFICATIONS_REPJUD"))
            await Jouer(edi, "INSERT INTO edi.FluxEntrant (CodeEdi, CodeGreffe, Etat, RigId, CreeLe, Flux) SELECT 'NOTIFICATIONS_JUD', '3801', 2, @r, '20260101', @x WHERE NOT EXISTS (SELECT 1 FROM edi.FluxEntrant WHERE RigId = @r)",
                ("@r", f["rig"]), ("@x", Encoding.UTF8.GetBytes($"<DEMAT_NOTIF_XML><notification><identificationNotification><codeGreffeEmetteur>{emetteurs[Convert.ToInt32(f["rig"])]}</codeGreffeEmetteur></identificationNotification></notification></DEMAT_NOTIF_XML>")));
        var refusees = (await Lignes(v2, "SELECT DMTNTF_ID_DMTNTF id FROM dbo.DEMAT_NOTIF n JOIN dbo.DEMANDE d ON d.DMND_ID_DMND = n.DMTNTF_ID_DMND WHERE d.DMND_ETAT_DEMANDE = 'O'")).Select(l => (int)l["id"]!).ToHashSet();
        // L'évènement d'une notification a pu être supprimé après l'envoi : RIG v2 vide alors NTFJUDXML_ID_EVNPR. Il n'est plus dans RIG_DEV, le flux garde son numéro.
        var supprimes = (await Lignes(v2, "SELECT NTFJUDXML_ID_NTFJUDXML id FROM dbo.NOTIFICATION_JUD_XML WHERE NTFJUDXML_ID_EVNPR IS NULL AND NTFJUDXML_ID_EVNPR_SUPPR IS NULL")).Select(l => (int)l["id"]!).ToHashSet();
        var dits = flux.Where(f => (string)f["edi"]! == "NOTIFICATIONS_JUD" && supprimes.Contains(Convert.ToInt32(f["rig"]))).ToDictionary(f => Convert.ToInt32(f["rig"]), f => new ParametresV2((string)f["r"]!).Lire("IdGroupNotif")!);
        var encore = (await Lignes(RigDev, $"SELECT EVNPR_ID_EVNPR id FROM dbo.EVENEMENT_PROCEDURE WHERE EVNPR_ID_EVNPR IN ({Liste(dits.Values)})")).Count;
        exiger(encore == 0, $"{dits.Count} notifications ont perdu leur évènement depuis l'envoi : aucun des {dits.Count} n'est encore dans RIG_DEV ({encore} trouvés)");
        async Task<(XElement? Xml, string Texte)> Refaire(bool reponse, int id, int idFlux, IReadOnlyList<(string, string)> pieces)
        {
            try
            {
                return reponse ? await NotificationsEmises.ReponseJudiciaireAsync(greffeSql, communeSql, null, Greffe, id, refusees.Contains(id), pieces, default)
                    : await NotificationsEmises.NotificationJudiciaireAsync(greffeSql, Greffe, id, idFlux, pieces, default);
            }
            catch (InvalidDataException e) { return (null, e.Message); }
        }
        foreach (var sorte in new[] { "NOTIFICATIONS_JUD", "NOTIFICATIONS_REPJUD" })
        {
            var (cas, egales, motifs) = (flux.Where(f => (string)f["edi"]! == sorte).ToList(), 0, new List<(string Motif, object? Id)>());
            foreach (var f in cas)
            {
                var (xml, texte) = await Refaire(sorte == "NOTIFICATIONS_REPJUD", Convert.ToInt32(f["rig"]), Convert.ToInt32(f["id"]), []);
                if (xml is not null && sorte == "NOTIFICATIONS_JUD" && dits.TryGetValue(Convert.ToInt32(f["rig"]), out var evenement)) texte = new ParametresV2(texte).Fixer("IdGroupNotif", evenement).ToString();
                if (xml is not null && EcartDeReference((string)f["r"]!, texte) is var ecart && ecart == "") egales++;
                else motifs.Add((xml is null ? "refusée : " + texte : EcartDeReference((string)f["r"]!, texte), f["rig"]));
            }
            foreach (var g in motifs.GroupBy(m => System.Text.RegularExpressions.Regex.Replace(m.Motif, @"\d{4}[A-Z]\w*|\d+", "#")).OrderByDescending(g => g.Count()))
                Console.WriteLine($"  {g.Count(),4} × {g.Key} (ex. {string.Join(", ", g.Take(4).Select(m => m.Id))})");
            exiger(cas.Count > 0 && egales >= 0.9 * cas.Count, $"{sorte} : {egales} références sur {cas.Count} comme RIG v2 (tous ses flux gardés pour 3801{(sorte == "NOTIFICATIONS_JUD" ? $" ; pour {dits.Count}, l'évènement supprimé depuis est relu dans le flux" : "")})");
        }

        // --- 2. Le XML, octet par octet, contre le code de RIG v2.
        static string Nommer(int rang) => DepotsInpi.NomExtelia("0007", "0031", 1, new DateTime(2026, 2, 10, 9, 8, 7), $"PIJTES{rang:D3}", -1, "NIGD", "pdf");
        var tires = new List<(bool Reponse, int Id, int Flux, string Greffe, (string Type, string Nom)[] Pieces)>();
        foreach (var (table, cle, liste, greffeDe) in new[] { ("NOTIFICATION_JUD_XML", "NTFJUDXML_ID_NTFJUDXML", jud, "NTFJUDXML_CODE_GREFFE"), ("DEMAT_NOTIF", "DMTNTF_ID_DMTNTF", rep, "DMTNTF_CODE_GREFFE_EMETTEUR") })
            foreach (var l in await Lignes(v2, $"SELECT {(parSorte > 0 ? $"TOP ({parSorte})" : "")} {cle} id, RTRIM({greffeDe}) g FROM dbo.{table} WHERE {cle} IN ({liste}) ORDER BY HASHBYTES('MD5', CONCAT('lot31', {cle}))"))
                tires.Add((table == "DEMAT_NOTIF", (int)l["id"]!, 181000000 + (int)l["id"]!, NotificationsGreffes.GreffeEchange((string)l["g"]!), [("KB", Nommer(2)), (table == "DEMAT_NOTIF" ? "FA" : "NOT", Nommer(3))]));
        var dossier = Directory.CreateTempSubdirectory("OracleNotif-").FullName;
        var (construit, journal) = await LancerAsync("dotnet", "build", Path.Combine(racine, "tests", "EchangesCheck", "OracleV2", "OracleNotif.proj"), "--nologo", "-v:q", $"-p:OutputPath={dossier}{Path.DirectorySeparatorChar}", $"-p:SourcesV2={sourcesV2}");
        exiger(construit == 0, "témoin compilé depuis les sources V2 non modifiées (NotificationXmlSES, NotificationXmlSESReponse, nigd_notification)" + (construit == 0 ? "" : " : " + journal));
        if (construit != 0) return;
        var (entree, sortie) = (Path.Combine(dossier, "cas.txt"), Directory.CreateDirectory(Path.Combine(dossier, "xml")).FullName);
        await File.WriteAllLinesAsync(entree, tires.Select(t => string.Join("|", t.Reponse ? "REP" : "JUD", t.Id, t.Reponse ? t.Greffe : t.Flux, t.Reponse ? refusees.Contains(t.Id) ? 1 : 0 : t.Greffe, string.Join(";", t.Pieces.Select(p => p.Type + ":" + p.Nom)))));
        var (code, dit) = await LancerAsync(Path.Combine(dossier, "OracleNotif.exe"), PourNet48(v2), Greffe, @"\\ged2\Schema_RIG_XSD$", entree, sortie);
        exiger(code == 0, "témoin joué : " + dit.Trim());
        foreach (var sorte in tires.GroupBy(t => t.Reponse))
        {
            var (egaux, refus) = (0, 0);
            foreach (var t in sorte)
            {
                var base_ = Path.Combine(sortie, $"{(t.Reponse ? "REP" : "JUD")}_{t.Id}");
                var (xml, texte) = await Refaire(t.Reponse, t.Id, t.Flux, t.Pieces);
                var refusV2 = File.Exists(base_ + ".err") ? await File.ReadAllTextAsync(base_ + ".err") : null;
                if (refusV2 is not null || xml is null)
                {
                    if (refusV2 is not null && xml is null) { egaux++; refus++; Console.WriteLine($"  refusée par les deux {Path.GetFileName(base_)} : RIG v2 « {refusV2.ReplaceLineEndings(" ")} », V3 « {texte} »"); } else Console.WriteLine($"  écart {Path.GetFileName(base_)} : RIG v2 « {refusV2?.ReplaceLineEndings(" ") ?? "émise"} », V3 « {(xml is null ? texte : "émise")} »");
                    continue;
                }
                var attendu = await File.ReadAllBytesAsync(base_ + ".xml");
                var racineV2 = XElement.Load(new MemoryStream(attendu));
                var obtenu = NotificationsEmises.Octets(NotificationsEmises.Enveloppe(racineV2.Name.LocalName, new("0007", "0031"), DateTime.Parse(racineV2.Element("dateHeureGenerationXml")!.Value), xml));
                if (attendu.AsSpan().SequenceEqual(obtenu)) { egaux++; continue; }
                await File.WriteAllBytesAsync(base_ + ".v3.xml", obtenu);
                // Le nom des éléments seulement, jamais leur valeur (données de personnes).
                static HashSet<string> Feuilles(byte[] o) => [.. XElement.Load(new MemoryStream(o), LoadOptions.PreserveWhitespace).Descendants().Where(e => !e.HasElements).Select(e => $"{e.Parent!.Name.LocalName}/{e.Name.LocalName}={e.Value}")];
                var (a, b) = (Feuilles(attendu), Feuilles(obtenu));
                Console.WriteLine($"  écart {Path.GetFileName(base_)} : {string.Join(", ", a.Except(b).Select(x => "RIG v2 " + x.Split('=')[0]).Concat(b.Except(a).Select(x => "V3 " + x.Split('=')[0])).DefaultIfEmpty($"octets {Encoding.UTF8.GetString(attendu)[..60].ReplaceLineEndings("|")} / {Encoding.UTF8.GetString(obtenu)[..60].ReplaceLineEndings("|")}"))}");
            }
            exiger(egaux >= 0.9 * sorte.Count(), $"{(sorte.Key ? "réponses" : "notifications")} judiciaires émises, {(parSorte > 0 ? "tirées au sort" : "toutes")} : {egaux} sur {sorte.Count()} identiques octet par octet au code de RIG v2{(refus > 0 ? $", dont {refus} refusées par les deux" : "")}");
        }
        // Données de personnes : gardées seulement si on demande à regarder un écart (RIGV3_ECARTS=1).
        if (Environment.GetEnvironmentVariable("RIGV3_ECARTS") == "1") Console.WriteLine("  XML gardés : " + sortie); else Directory.Delete(dossier, true);
    }

    /// <summary>« » si les deux références disent la même chose ; sinon le nom des morceaux qui diffèrent. Le nom de la demande a pu être corrigé depuis.</summary>
    private static string EcartDeReference(string rig, string v3)
    {
        if (rig.Trim() == v3.Trim()) return "";
        string[] Morceaux(string r) => r.StartsWith("Greffe Destinataire", StringComparison.Ordinal) ? r.Split(" / ") : r.Split(';');
        var (a, b) = (Morceaux(rig.Trim()), Morceaux(v3.Trim()));
        return "référence, " + string.Join(", ", a.Except(b).Select(x => "RIG v2 " + Cle(x)).Concat(b.Except(a).Select(x => "V3 " + Cle(x))));
        static string Cle(string x) => x.Split('=', 2) is { Length: 2 } p ? p[0] : x.Split(" : ", 2) is { Length: 2 } q ? q[0] : "nom de la demande";
    }

    private static string PourNet48(string connexion)
    {
        var c = new SqlConnectionStringBuilder(connexion);
        return $"Server={c.DataSource};Database={c.InitialCatalog};User ID={c.UserID};Password={c.Password};TrustServerCertificate=True";
    }

    private static async Task<(int Code, string Sortie)> LancerAsync(string exe, params string[] arguments)
    {
        var info = new System.Diagnostics.ProcessStartInfo(exe) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (var a in arguments) info.ArgumentList.Add(a);
        using var p = System.Diagnostics.Process.Start(info)!;
        var (sortie, erreur) = (p.StandardOutput.ReadToEndAsync(), p.StandardError.ReadToEndAsync());
        await p.WaitForExitAsync();
        return (p.ExitCode, await sortie + await erreur);
    }

    /// <summary>Les tables de RIG v2 utiles à ces cas, recopiées de RIG_DEV dans la base du témoin.</summary>
    private static async Task TemoinAsync(string v2, string jud, string rep)
    {
        async Task Copier(string table, string filtre) { await CopierStructure(RigDev, v2, "dbo." + table); await CopierLignes(RigDev, v2, "dbo." + table, filtre); }
        async Task<string> Ids(string sql) => string.Join(",", (await Lignes(v2, sql)).Select(l => l["id"]).Where(i => i is not null).Distinct().DefaultIfEmpty(0));
        foreach (var t in new[] { "CODE_EVE_PRO", "CODE_MENTION", "CODE_GREFFE", "PAYS", "FORME_JURIDIQUE_UTI", "INFO_GREFFE" }) await Copier(t, "1 = 1");
        await Copier("NOTIFICATION_JUD_XML", $"NTFJUDXML_ID_NTFJUDXML IN ({jud})");
        await Copier("DEMAT_NOTIF", $"DMTNTF_ID_DMTNTF IN ({rep})");
        await Copier("EDI_MOF", $"EDIMOF_ID_DMTNTF IN ({rep})");
        await Copier("DEMANDE", $"DMND_ID_DMND IN ({await Ids("SELECT NTFJUDXML_ID_DMND id FROM dbo.NOTIFICATION_JUD_XML UNION SELECT DMTNTF_ID_DMND FROM dbo.DEMAT_NOTIF")})");
        await Copier("DOSSIER_DEMANDE", $"DSSDM_CODE_SEQUENCEUR = '2P' AND DSSDM_ID_DMND IN ({await Ids("SELECT DMTNTF_ID_DMND id FROM dbo.DEMAT_NOTIF")})");
        await Copier("FACTURE", $"FACTU_NUM_DEMANDE IN (SELECT DMND_NUM_DEMANDE FROM dbo.DEMANDE WHERE DMND_ID_DMND IN ({await Ids("SELECT DMTNTF_ID_DMND id FROM dbo.DEMAT_NOTIF")}))");
        var procedures = await Ids("SELECT NTFJUDXML_ID_PRCLL id FROM dbo.NOTIFICATION_JUD_XML UNION SELECT TRY_CONVERT(int, DSSDM_VALEUR_SEQUENCEUR) FROM dbo.DOSSIER_DEMANDE");
        await Copier("PROCEDURE_COLLECTIVE", $"PRCLL_ID_PRCLL IN ({procedures})");
        await Copier("DEBITEUR_AUTRE", $"DBTAT_ID_PRCLL IN ({procedures})");
        await Copier("ETABLISSEMENT_PC", $"ETBPC_ID_PRCLL IN ({procedures})");
        await Copier("EVENEMENT_PROCEDURE", $"EVNPR_ID_EVNPR IN ({await Ids("SELECT NTFJUDXML_ID_EVNPR id FROM dbo.NOTIFICATION_JUD_XML")})");
        var gestions = string.Join(",", (await Lignes(v2, "SELECT DISTINCT RTRIM(EDIMOF_NUM_GESTION) id FROM dbo.EDI_MOF WHERE EDIMOF_NUM_GESTION <> ''")).Select(l => $"'{l["id"]}'").DefaultIfEmpty("''"));
        await Copier("DOSSIER_RCS", $"DSSRC_ID_DSRCS IN ({await Ids("SELECT NTFJUDXML_ID_DSRCS id FROM dbo.NOTIFICATION_JUD_XML UNION SELECT DMND_ID_DSRCS FROM dbo.DEMANDE UNION SELECT PRCLL_ID_DSRCS FROM dbo.PROCEDURE_COLLECTIVE")}) OR DSSRC_NUM_GESTION IN ({gestions})");
        await Copier("NON_INSCRIT", $"NINSC_ID_NINSC IN ({await Ids("SELECT NTFJUDXML_ID_NINSC id FROM dbo.NOTIFICATION_JUD_XML UNION SELECT PRCLL_ID_NINSC FROM dbo.PROCEDURE_COLLECTIVE")})");
        var (dossiers, nonInscrits) = (await Ids("SELECT DSSRC_ID_DSRCS id FROM dbo.DOSSIER_RCS"), await Ids("SELECT NINSC_ID_NINSC id FROM dbo.NON_INSCRIT"));
        await Copier("INSCRIT_PM", $"INSPM_ID_DSRCS IN ({dossiers})");
        await Copier("INSCRIT_PP", $"INSPP_ID_DSRCS IN ({dossiers})");
        await Copier("AFFECTATION_PATRIMOINE", $"AFFPA_ID_DSRCS IN ({dossiers})");
        await Copier("ETABLISSEMENT", $"ETBLS_ID_DSRCS IN ({dossiers}) OR ETBLS_ID_NINSC IN ({nonInscrits})");
        await Copier("ADRESSE_BASE", $"ADRBS_ID_ADRBS IN ({await Ids("SELECT ETBLS_ID_ADRBS id FROM dbo.ETABLISSEMENT")})");
    }

    /// <summary>Les mêmes lignes données à la V3 : les tables v2 telles quelles, le registre rangé dans son modèle comme le fait l'import.</summary>
    private static async Task RepriseAsync(string cn, string temoin)
    {
        await Jouer(cn, "DECLARE @s nvarchar(max) = N''; SELECT @s += N'ALTER TABLE ' + QUOTENAME(SCHEMA_NAME(schema_id)) + N'.' + QUOTENAME(name) + N' NOCHECK CONSTRAINT ALL;' FROM sys.tables WHERE schema_id IN (SCHEMA_ID('rcs'), SCHEMA_ID('ref'), SCHEMA_ID('pcol'), SCHEMA_ID('fac'), SCHEMA_ID('edi')); EXEC (@s);");
        await Jouer(cn, "DELETE FROM edi.NotificationGreffe; ALTER TABLE edi.NotificationGreffe NOCHECK CONSTRAINT ALL;");
        foreach (var t in TablesNotifications.Where(t => t is not "DEMANDE_EDITION")) await Jouer(cn, $"DELETE FROM {LiensDuJeu.CibleDe("v2." + t)};");

        async Task PoserAsync(string t)
        {
            var cible = LiensDuJeu.CibleDe("v2." + t);
            await Jouer(cn, $"""
                DELETE FROM {cible};
                DECLARE @c nvarchar(max) = (SELECT STRING_AGG(CONVERT(nvarchar(max), QUOTENAME(name)), N', ') FROM sys.columns WHERE object_id = OBJECT_ID('{cible}') AND is_computed = 0 AND TYPE_NAME(system_type_id) <> 'sql_variant');
                DECLARE @i bit = OBJECTPROPERTY(OBJECT_ID('{cible}'), 'TableHasIdentity');
                DECLARE @s nvarchar(max) = CASE WHEN @i = 1 THEN N'SET IDENTITY_INSERT {cible} ON; ' ELSE N'' END + N'INSERT INTO {cible} (' + @c + N') SELECT ' + @c + N' FROM [{temoin}].dbo.{t};' + CASE WHEN @i = 1 THEN N' SET IDENTITY_INSERT {cible} OFF;' ELSE N'' END;
                EXEC (@s);
                """);
        }
        await Jouer(cn, $"""
            DELETE FROM rcs.Etablissement; DELETE FROM rcs.DossierMorale; DELETE FROM rcs.DossierPhysique; DELETE FROM rcs.PatrimoineAffecte; DELETE FROM rcs.Dossier; DELETE FROM rcs.Identite; DELETE FROM rcs.Personne; DELETE FROM rcs.Adresse;
            DELETE FROM rcs.TypeMention; DELETE FROM ref.Greffe; DELETE FROM ref.Pays; DELETE FROM ref.FormeJuridique; DELETE FROM ref.InformationGreffe;
            INSERT INTO rcs.TypeMention (Code, CodeInfogreffe) SELECT RTRIM(R_CODEMENTIO_VALEUR), NULLIF(RTRIM(R_CODEMENTIO_INFOGREFFE), '') FROM [{temoin}].dbo.CODE_MENTION;
            INSERT INTO ref.Greffe (Code) SELECT RTRIM(R_CODEGREFFE_VALEUR) FROM [{temoin}].dbo.CODE_GREFFE;
            INSERT INTO ref.Pays (Code, CodeInfogreffe) SELECT RTRIM(R_PAYS_VALEUR), NULLIF(RTRIM(R_PAYS_INFOGREFFE), '') FROM [{temoin}].dbo.PAYS;
            INSERT INTO ref.FormeJuridique (Code, CodeInfogreffe) SELECT RTRIM(R_FORMEJURID_VALEUR), NULLIF(RTRIM(R_FORMEJURID_INFOGREFFE), '') FROM [{temoin}].dbo.FORME_JURIDIQUE_UTI;
            SET IDENTITY_INSERT rcs.Adresse ON;
            INSERT INTO rcs.Adresse (Id, NumeroVoie, ComplementNumero, TypeVoie, NomVoie, CodePostal, Localite, Pays, PreAdresse, SuiteAdresse, BoitePostale, Cedex, CodeInsee)
                SELECT ADRBS_ID_ADRBS, NULLIF(ADRBS_NUM_VOIE, ''), NULLIF(ADRBS_COMPLEMENT_NO, ''), NULLIF(ADRBS_TYPE_VOIE, ''), NULLIF(ADRBS_NOM_VOIE, ''), NULLIF(ADRBS_CODE_POSTAL, ''), NULLIF(ADRBS_LOCALITE_POSTALE, ''), NULLIF(ADRBS_PAYS, ''),
                    NULLIF(ADRBS_PRE_ADRESSE, ''), NULLIF(ADRBS_SUITE_ADRESSE, ''), NULLIF(ADRBS_BOITE_POSTALE, ''), NULLIF(ADRBS_CEDEX, ''), NULLIF(ADRBS_CODE_INSEE, '') FROM [{temoin}].dbo.ADRESSE_BASE;
            SET IDENTITY_INSERT rcs.Adresse OFF;
            SET IDENTITY_INSERT rcs.Dossier ON;
            INSERT INTO rcs.Dossier (Id, Genre, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, ModifieLe, EtatDossier, EstEirl)
                SELECT DSSRC_ID_DSRCS, N'Rcs', DSSRC_TYPE_RCS, RTRIM(DSSRC_NUM_GESTION), NULLIF(RTRIM(DSSRC_SIREN), ''), '20200101', '1', '20250101', '1', ISNULL(DSSRC_EIRL, 0) FROM [{temoin}].dbo.DOSSIER_RCS;
            SET IDENTITY_INSERT rcs.Dossier OFF;
            INSERT INTO rcs.Dossier (Genre, IdV2, NumeroGestion, Siren) SELECT N'NonInscrit', NINSC_ID_NINSC, ISNULL(NULLIF(RTRIM(NINSC_NUM_NON_INSCRIT), ''), CONCAT('N', NINSC_ID_NINSC)), NULLIF(RTRIM(NINSC_NUM_SIREN), '') FROM [{temoin}].dbo.NON_INSCRIT;
            SELECT r.Id AS IdDossier, CONVERT(bit, 1) AS Morale, m.INSPM_DENOMINATION_USAGE AS Denomination, m.INSPM_SIGLE AS Sigle, RTRIM(m.INSPM_FORME_JURIDIQUE_UTI) AS Forme, CONVERT(nvarchar(200), NULL) AS Patronyme, CONVERT(nvarchar(200), NULL) AS Prenoms,
                    CONVERT(nvarchar(200), NULL) AS Prenom, CONVERT(nvarchar(200), NULL) AS NomUsage, CONVERT(nvarchar(200), NULL) AS Pseudonyme INTO #i FROM rcs.Dossier r JOIN [{temoin}].dbo.INSCRIT_PM m ON m.INSPM_ID_DSRCS = r.Id WHERE r.Genre = N'Rcs'
                UNION ALL SELECT r.Id, 0, NULL, NULL, NULL, p.INSPP_PATRONYME, p.INSPP_PRENOMS_ETAT_CIVIL, p.INSPP_PRENOM_USAGE, p.INSPP_NOM_USAGE, p.INSPP_PSEUDONYME FROM rcs.Dossier r JOIN [{temoin}].dbo.INSCRIT_PP p ON p.INSPP_ID_DSRCS = r.Id WHERE r.Genre = N'Rcs'
                UNION ALL SELECT r.Id, n.NINSC_PM, n.NINSC_DENOMINATION, n.NINSC_SIGLE, RTRIM(n.NINSC_FORME_JURIDIQUE_UTI), n.NINSC_PATRONYME, n.NINSC_PRENOMS, NULL, n.NINSC_NOM_USAGE, NULL FROM rcs.Dossier r JOIN [{temoin}].dbo.NON_INSCRIT n ON n.NINSC_ID_NINSC = r.IdV2 WHERE r.Genre = N'NonInscrit';
            SET IDENTITY_INSERT rcs.Personne ON; INSERT INTO rcs.Personne (Id, Nature) SELECT IdDossier, CASE Morale WHEN 1 THEN N'Morale' ELSE N'Physique' END FROM #i; SET IDENTITY_INSERT rcs.Personne OFF;
            SET IDENTITY_INSERT rcs.Identite ON;
            INSERT INTO rcs.Identite (Id, IdPersonne, Denomination, Sigle, FormeJuridique, Patronyme, Prenoms, Prenom, NomUsage, Pseudonyme) SELECT IdDossier, IdDossier, NULLIF(Denomination, ''), NULLIF(Sigle, ''), NULLIF(Forme, ''), NULLIF(Patronyme, ''), NULLIF(Prenoms, ''),
                NULLIF(Prenom, ''), NULLIF(NomUsage, ''), NULLIF(Pseudonyme, '') FROM #i;
            SET IDENTITY_INSERT rcs.Identite OFF;
            INSERT INTO rcs.DossierMorale (IdDossier, IdIdentite) SELECT IdDossier, IdDossier FROM #i WHERE Morale = 1;
            INSERT INTO rcs.DossierPhysique (IdDossier, IdIdentite) SELECT IdDossier, IdDossier FROM #i WHERE Morale = 0;
            INSERT INTO rcs.Etablissement (IdDossier, Ordre, TypeAdresse, IdAdresse, EstSupprime, CodeGreffe)
                SELECT r.Id, ISNULL(e.ETBLS_NUM_ORDRE, 0), RTRIM(e.ETBLS_TYPE_ADRESSE), e.ETBLS_ID_ADRBS, ISNULL(e.ETBLS_SUPPRIME, 0), NULLIF(RTRIM(e.ETBLS_CODE_GREFFE), '') FROM [{temoin}].dbo.ETABLISSEMENT e
                JOIN rcs.Dossier r ON r.Genre = N'Rcs' AND r.Id = e.ETBLS_ID_DSRCS OR r.Genre = N'NonInscrit' AND r.IdV2 = e.ETBLS_ID_NINSC WHERE e.ETBLS_TYPE_ADRESSE IS NOT NULL ORDER BY e.ETBLS_ID_ETBLS;
            INSERT INTO rcs.PatrimoineAffecte (IdDossier, Ordre, Registre, Denomination, LieuRegistre, DateDepotInitial, NumeroDepotInitial, IdV2) SELECT AFFPA_ID_DSRCS, 1, 'RCS', AFFPA_DENOMINATION, AFFPA_LIEU_REGISTRE, AFFPA_DATE_DEPOT_INITIAL, AFFPA_NUM_DEPOT_INITIAL, AFFPA_ID_AFFPA
                FROM [{temoin}].dbo.AFFECTATION_PATRIMOINE;
            """);
        // Une procedure cherche son non-inscrit en entrant : le registre d'abord, elle ensuite, sa notification la derniere.
        foreach (var t in TablesNotifications.Where(t => t is not "DEMANDE_EDITION").Append("NOTIFICATION_JUD_XML")) await PoserAsync(t);
        await CopierLignes(PourNet48(cn), cn, "ref.InformationGreffe", "1 = 0");
        await Jouer(cn, $"""
            IF NOT EXISTS (SELECT 1 FROM ref.InformationGreffe)
            BEGIN
                DECLARE @c nvarchar(max) = N'', @v nvarchar(max) = N'';
                SELECT @c += N', ' + QUOTENAME(name), @v += CASE WHEN TYPE_NAME(system_type_id) LIKE 'date%' THEN N', ''20250101''' WHEN TYPE_NAME(system_type_id) LIKE '%char' THEN N', N''1''' ELSE N', 0' END
                    FROM sys.columns WHERE object_id = OBJECT_ID('ref.InformationGreffe') AND is_nullable = 0 AND is_identity = 0 AND default_object_id = 0 AND is_computed = 0 AND name <> 'CodeGreffePourAdresse';
                DECLARE @s nvarchar(max) = N'INSERT INTO ref.InformationGreffe (CodeGreffePourAdresse' + @c + N') SELECT TOP (1) RTRIM(CODE_GREFFE_POURADRESSE)' + @v + N' FROM [{temoin}].dbo.INFO_GREFFE';
                EXEC (@s);
            END
            """);
    }

    /// <summary>Le jeu fabriqué : la sélection, la clôture sans envoi, les pièces, l'attente, la réponse.</summary>
    private static async Task FabriqueesAsync(string cn, string edi, SqlConnection commune, SqlConnection greffe, Action<bool, string> exiger)
    {
        var le = new DateTime(2026, 2, 10, 9, 8, 7);
        var sortie = Directory.CreateTempSubdirectory("NotificationsJud-").FullName;
        async Task<string> Preparer() => string.Join(" ", await NotificationsEmises.PreparerAsync(greffe, commune, async ct => { var c = new SqlConnection(edi); await c.OpenAsync(ct); return c; }, Greffe,
            new("0007", "0031"), sortie, 0, () => le, default, _ => Task.FromResult<byte[]?>(Pdf("kbis"))));
        async Task<int> N(string cx, string table) => (int)(await Scalaire(cx, "SELECT COUNT(*) FROM " + table))!;
        async Task<string> Etat(int id) => (string)(await Scalaire(cn, $"SELECT RTRIM(NTFJUDXML_ETAT_TRAITMENT) FROM jeu.NotificationJudiciaireV2 WHERE NTFJUDXML_ID_NTFJUDXML = {id}"))!;
        // Les cases sans valeur du jeu fabriqué valent 0 ou vide.
        await Jouer(cn, """
            DECLARE @s nvarchar(max) = N'';
            SELECT @s += N'ALTER TABLE v2.' + QUOTENAME(OBJECT_NAME(c.object_id)) + N' ADD DEFAULT ' + CASE WHEN TYPE_NAME(c.system_type_id) IN ('bit', 'int', 'smallint', 'tinyint', 'decimal', 'numeric', 'money', 'float') THEN N'0' ELSE N'''''' END + N' FOR ' + QUOTENAME(c.name) + N';'
                FROM sys.columns c WHERE OBJECT_SCHEMA_NAME(c.object_id) = 'v2' AND c.is_nullable = 0 AND c.is_identity = 0 AND c.default_object_id = 0 AND TYPE_NAME(c.system_type_id) NOT IN ('timestamp', 'varbinary', 'uniqueidentifier', 'image');
            EXEC (@s);
            SELECT @s = STRING_AGG(CONVERT(nvarchar(max), N'ALTER TABLE rcs.' + QUOTENAME(name) + N' NOCHECK CONSTRAINT ALL'), N';') FROM sys.tables WHERE schema_id = SCHEMA_ID('rcs'); EXEC (@s);
            INSERT INTO rcs.TypeMention (Code, CodeInfogreffe) VALUES ('LJ', 'JOLJ');
            INSERT INTO ref.FormeJuridique (Code, CodeInfogreffe) VALUES ('SARL', '5499');
            SET IDENTITY_INSERT rcs.Personne ON; INSERT INTO rcs.Personne (Id, Nature) VALUES (1, N'Morale'); SET IDENTITY_INSERT rcs.Personne OFF;
            SET IDENTITY_INSERT rcs.Identite ON; INSERT INTO rcs.Identite (Id, IdPersonne, Denomination, FormeJuridique) VALUES (1, 1, N'ESSAI', N'SARL'); SET IDENTITY_INSERT rcs.Identite OFF;
            SET IDENTITY_INSERT rcs.Adresse ON; INSERT INTO rcs.Adresse (Id, NumeroVoie, NomVoie, Localite, CodePostal, CodeInsee) VALUES (1, '4', 'DU TEST', 'GRENOBLE', '38000', '38185'); SET IDENTITY_INSERT rcs.Adresse OFF;
            SET IDENTITY_INSERT rcs.Dossier ON; INSERT INTO rcs.Dossier (Id, Genre, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, ModifieLe, EtatDossier) VALUES (1, N'Rcs', 'B1', '2020B00001', '123456789', '20200101', '1', '20250101', '1'); SET IDENTITY_INSERT rcs.Dossier OFF;
            INSERT INTO rcs.DossierMorale (IdDossier, IdIdentite) VALUES (1, 1);
            INSERT INTO rcs.Etablissement (IdDossier, TypeAdresse, IdAdresse, Ordre) VALUES (1, 'SPM', 1, 1);
            INSERT INTO jeu.ProcedureCollectiveV2 (PRCLL_ID_PRCLL, PRCLL_NUM_PC, PRCLL_DATE_OUVERTURE, PRCLL_FORFAIT_FACTURE, PRCLL_ID_DSRCS) VALUES (1, '2026RJ0001', '20260110', 1, 1);
            INSERT INTO jeu.EtablissementProcedureV2 (ETBPC_ID_PRCLL, ETBPC_CODE_GREFFE, ETBPC_TYPE_ADRESSE) VALUES (1, '9101', 'ESM');
            INSERT INTO jeu.TypeEvenementV2 (R_CODEEVEPRO_VALEUR, R_CODEEVEPRO_CODE_MENTION, R_CODEEVEPRO_NOTIF_GREFFE_EXTERIEUR, R_CODEEVEPRO_AVEC_BODACC) VALUES ('1LJ', 'LJ', 1, 1);
            INSERT INTO jeu.EvenementV2 (EVNPR_ID_EVNPR, EVNPR_ID_PRCLL, EVNPR_CODE_EVE_PRO, EVNPR_DATE, EVNPR_MOF_ENREGISTRE) VALUES (1, 1, '1LJ', '20260205', 0), (2, 1, '1LJ', '20260206', 1);
            INSERT INTO jeu.DemandeV2 (DMND_ID_DMND, DMND_NUM_DEMANDE, DMND_NOM, DMND_ETAT_DEMANDE, DMND_ID_DSRCS) VALUES (1, 'D2600100001', 'PC ESSAI', 'V', 1), (2, 'D2600100002', 'Notification ESSAI', 'V', 1);
            INSERT INTO jeu.NotificationJudiciaireV2 (NTFJUDXML_ID_NTFJUDXML, NTFJUDXML_ID_DMND, NTFJUDXML_ID_EVNPR, NTFJUDXML_ID_PRCLL, NTFJUDXML_ID_DSRCS, NTFJUDXML_CODE_GREFFE, NTFJUDXML_TYPE_NOTIFICATION, NTFJUDXML_TYPE_DESTINATAIRE, NTFJUDXML_CODE_EVE_PRO, NTFJUDXML_TEXTE_NARRATIF, NTFJUDXML_ETAT_TRAITMENT, NTFJUDXML_DATE_GENERATION, NTFJUDXML_ID_NTFJUDXML_SUPPR, NTFJUDXML_ID_EVNPR_SUPPR) VALUES
                (1, 1, 1, 1, 1, '9101', 'PCL', 'SEC', '1LJ', 'Liquidation', '2', '20260205', NULL, NULL),
                (2, 1, NULL, 1, 1, '9101', 'PCS', 'SEC', '1LJ', 'Suppression', '2', '20260206', 1, 1);
            """);
        exiger(await Preparer() == "" && Directory.GetFiles(sortie).Length == 0 && await Etat(1) == "10" && await Etat(2) == "10", "judiciaire : un évènement supprimé avant l'envoi se clôture avec son annulation, rien ne part");
        await Jouer(cn, "UPDATE jeu.NotificationJudiciaireV2 SET NTFJUDXML_ETAT_TRAITMENT = '2', NTFJUDXML_ERREUR = NULL WHERE NTFJUDXML_ID_NTFJUDXML = 1");
        exiger(await Preparer() == "" && Directory.GetFiles(sortie).Length == 0 && await Etat(1) == "2", "judiciaire : tant que la mention d'office n'est pas passée, la notification attend");
        await Jouer(cn, """
            UPDATE jeu.EvenementV2 SET EVNPR_MOF_ENREGISTRE = 1;
            INSERT INTO jeu.DemandeEditionV2 (DMNED_ID_DMND, DMNED_CODE_ENTITE_DESTINATAIRE, DMNED_VALEUR_ID_DESTINATAIRE, DMNED_PHASE_TRAITEMENT, DMNED_NUM_DOCUMENT_EDITION) VALUES (1, 'ETSEXT', '9101', 'A', 'lettre'), (1, 'ETSEXT', '6901', 'E', 'autre');
            """);
        exiger((await Preparer()).Contains("pas prête") && Directory.GetFiles(sortie).Length == 0 && await N(edi, "edi.FluxSortant") == 0, "judiciaire : une lettre pas finie fait attendre, et se dit");
        await Jouer(cn, "UPDATE jeu.DemandeEditionV2 SET DMNED_PHASE_TRAITEMENT = 'P' WHERE DMNED_NUM_DOCUMENT_EDITION = 'lettre'; INSERT INTO v2.GED_RIG (GDRG_NUM_DOCUMENT, GDRG_NOM_FICHIER, GDRG_EXTENSION, GDRG_FICHIER, GDRG_LOGIN_NT_ARCHIVAGE, GDRG_DATE_ARCHIVAGE) VALUES ('lettre', 'l.pdf', 'pdf', @pdf, 'essai', '20260209');", ("@pdf", Pdf("lettre")));
        var erreur = await Preparer();
        var zips = Directory.GetFiles(sortie);
        exiger(erreur == "" && zips.Length == 1 && Path.GetFileName(zips[0]) == "C0007A0031L000001D20260210H090807TNOTIFPNIGD.zip" && await Etat(1) == "2" && (string)(await Scalaire(edi, "SELECT Reference FROM edi.FluxSortant"))! == "GreffeDesti=7801;TypeNotif=PCL;IdGroupNotif=1;PC=2026RJ0001;Demande=D2600100001;Siren=123456789",
            "judiciaire : un zip au nom Extelia, la référence de RIG v2, la ligne reste « à envoyer » " + erreur + string.Join(" ", zips.Select(Path.GetFileName)));
        if (zips.Length == 1)
        {
            using var zip = System.IO.Compression.ZipFile.OpenRead(zips[0]);
            var x = XElement.Load(zip.Entries.Single(e => e.Name.EndsWith(".xml")).Open());
            exiger(zip.Entries.Count == 3 && x.Descendants("typeDocument").Select(e => e.Value).SequenceEqual(["KB", "NOT"]) && x.Descendants("typePcl").Single().Value == "FORFAIT" && x.Descendants("typeMention").Single().Value == "JOLJ" && x.Descendants("codeGreffeDestinataire").Single().Value == "7801",
                "judiciaire : le zip porte le Kbis et la seule lettre du greffe notifié ; Évry à son code d'échange");
        }
        // La suppression arrive après le zip : elle part à son tour, puisque l'autre greffe recevra la première.
        await Jouer(cn, "UPDATE jeu.NotificationJudiciaireV2 SET NTFJUDXML_ETAT_TRAITMENT = '2', NTFJUDXML_ERREUR = NULL, NTFJUDXML_ID_EVNPR = NULL WHERE NTFJUDXML_ID_NTFJUDXML = 2");
        erreur = await Preparer();
        exiger(erreur == "" && Directory.GetFiles(sortie, "*.zip").Length == 2 && await Etat(1) == "2" && await Etat(2) == "2" && await N(edi, "edi.FluxSortant WHERE Reference LIKE '%TypeNotif=PCS;IdGroupNotif=1;%'") == 1, "judiciaire : la suppression d'un évènement déjà préparé part à son tour " + erreur);
        exiger(await Preparer() == "" && Directory.GetFiles(sortie, "*.zip").Length == 2, "judiciaire : pas deux fois la même");
        // Notre réponse à la notification d'un autre greffe.
        await Jouer(cn, "SET IDENTITY_INSERT v2.DEMAT_NOTIF ON; INSERT INTO v2.DEMAT_NOTIF (DMTNTF_ID_DMTNTF, DMTNTF_ID_DMND, DMTNTF_TYPE_NOTIF, DMTNTF_ETAT_TRAITEMENT, DMTNTF_CODE_GREFFE_EMETTEUR, DMTNTF_IDENTIFIANT, DMTNTF_REFERENCE_FORMALITE, DMTNTF_DATE_TRAITEMENT_RIG) VALUES (5, 2, 'PCL', '2', '9501', '777', '2026J1', '20260209 12:00'); SET IDENTITY_INSERT v2.DEMAT_NOTIF OFF;");
        exiger(await Preparer() == "" && Directory.GetFiles(sortie, "*TARREP*").Length == 0, "réponse judiciaire : traitée depuis moins d'un jour, elle attend");
        await Jouer(cn, "UPDATE v2.DEMAT_NOTIF SET DMTNTF_DATE_TRAITEMENT_RIG = '20260201'");
        exiger((await Preparer()).Contains("introuvable") && Directory.GetFiles(sortie, "*TARREP*").Length == 0, "réponse judiciaire : sans la notification reçue, elle est dite et ne part pas");
        await Jouer(edi, "INSERT INTO edi.FluxEntrant (CodeEdi, CodeGreffe, Etat, RigId, CreeLe, Flux) VALUES ('NOTIFICATIONS_JUD', '3801', 2, 5, '20260201', @x)", ("@x", Encoding.UTF8.GetBytes("<DEMAT_NOTIF_XML><notification><identificationNotification><codeGreffeEmetteur>7802</codeGreffeEmetteur></identificationNotification></notification></DEMAT_NOTIF_XML>")));
        erreur = await Preparer();
        exiger(erreur == "" && Directory.GetFiles(sortie, "*TARREPPNIGD.zip").Length == 1 && (string)(await Scalaire(edi, "SELECT Reference FROM edi.FluxSortant WHERE CodeEdi = 'NOTIFICATIONS_REPJUD'"))! == "Greffe Destinataire : 7802 / Type notif : PCL / Identifiant : 777 / ESSAI / Référence : 2026J1 / Siren : 123456789",
            "réponse judiciaire : un zip de réponse avec le Kbis, la référence de RIG v2 " + erreur);
        // Une mention d'office dont l'évènement a disparu : la réponse ne partira jamais, elle le dit.
        await Jouer(cn, "SET IDENTITY_INSERT v2.DEMAT_NOTIF ON; INSERT INTO v2.DEMAT_NOTIF (DMTNTF_ID_DMTNTF, DMTNTF_ID_DMND, DMTNTF_TYPE_NOTIF, DMTNTF_ETAT_TRAITEMENT, DMTNTF_CODE_GREFFE_EMETTEUR, DMTNTF_IDENTIFIANT) VALUES (6, 2, 'PCL', '2', '9501', '778'); SET IDENTITY_INSERT v2.DEMAT_NOTIF OFF; INSERT INTO pcol.TypeEvenement (Code, Libelle, EstActif) SELECT 'BANCMOF', 'banc', 1 WHERE NOT EXISTS (SELECT 1 FROM pcol.TypeEvenement WHERE Code = 'BANCMOF'); INSERT INTO edi.MentionTransmise (IdNotification, NumeroProcedure, NumeroGestion, TypeEvenement, TypeMention, Texte, DateEffet) VALUES (6, '', '', 'BANCMOF', 'C', '', '20260101')");
        exiger(await Preparer() == "" && await N(cn, "v2.DEMAT_NOTIF WHERE DMTNTF_ID_DMTNTF = 6 AND DMTNTF_ETAT_TRAITEMENT = '8' AND DMTNTF_MOTIF_REJET LIKE '%supprimé%'") == 1, "réponse judiciaire : l'évènement supprimé la passe en erreur, avec le motif de RIG v2");
        await Jouer(edi, "DELETE FROM edi.PieceJointeSortant; DELETE FROM edi.FluxSortant; DELETE FROM edi.FluxEntrant");
        Directory.Delete(sortie, true);
    }
}
