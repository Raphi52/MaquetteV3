using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;
using RigV3.Bancs;
using RigV3.Base;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur;
using RigV3.Serveur.Socle.EcransMain;
using RigV3.Serveur.Socle.Greffes;
using RigV3Desktop;
using RigV3Desktop.Pont;

/// <summary>
/// UN NUMÉRO QUI N'EST PAS CELUI D'UN DOSSIER RCS (Serveur/Socle/EcransMain/LectureDossierJudiciaire.cs, plan-000b8029, lot 6, 17/12/2026).
///
/// « EcransMainBaseCheck.exe judiciaire-copie », sur les données de développement de ce poste (%LOCALAPPDATA%\RigV3\donnees-dev.json) :
///   1. LA LECTURE FACE À RIG v2 : la procédure collective 2023RJ0021, l'inscription 2024G000001, une instance de la PC et un numéro que le greffe
///      n'a pas. En face de chaque valeur de la page, un SELECT écrit à part sur la copie de RIG_DEV, aux tables de RIG v2. Les listes (décisions,
///      événements, documents, organes) se comparent ligne à ligne sur les lignes de la copie ; celles que RIG V3 a créées depuis se comptent à part
///      (la base V3 est vivante : ses bancs y intègrent des créances).
///   2. LA PASSE DES AGENTS : arthur.lepley, BENIER, pierre.dufour et INTERIM3 (qui n'a aucune demande à son nom : il voit celles « à prendre »).
///      Le vrai serveur, en mémoire, sur les bases de développement ; l'accueil lit leurs widgets « Mes tâches du jour » et « Délais à tenir »
///      (WidgetsAccueil.LireAsync) ; chaque ligne qui porte un numéro s'ouvre dans la vraie page (SessionPlanTravail, geste « ouvrirNumero »), qui ne
///      doit montrer aucun texte de la démonstration (le relevé de tests/DossierReelCheck/TextesDemo.cs). Le tableau dit ce que chacune montre.
/// Lecture seule : les préférences de la page vont dans un fichier jetable (RIGV3_ETAT), aucune n'est envoyée au serveur. Sort 1 s'il y a un écart.
/// </summary>
internal static class BancJudiciaire
{
    private sealed record DonneesDev(string Serveur, string Copie, string BaseV3, string Commune, string Greffe);

    private static readonly string[] Agents = ["arthur.lepley", "BENIER", "pierre.dufour", "INTERIM3"];

    public static async Task<int> ComparerCopieAsync(string[] numeros)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        var d = JsonSerializer.Deserialize<DonneesDev>(
            await File.ReadAllTextAsync(JeuDeDev.Fichier), new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        string Connexion(string nomBase) => new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs()) { DataSource = d.Serveur, InitialCatalog = nomBase }.ConnectionString;
        var ecarts = new List<string>();
        void Exiger(bool ok, string quoi)
        {
            Console.WriteLine((ok ? "OK   " : "ECHEC") + " : " + quoi);
            if (!ok) ecarts.Add(quoi);
        }

        await using (var copie = new SqlConnection(Connexion(d.Copie)))
        await using (var v3 = new SqlConnection(Connexion(d.BaseV3)))
        {
            await copie.OpenAsync();
            await v3.OpenAsync();
            await ComparerAsync(copie, v3, Exiger);
        }
        await PasseAsync(d.Greffe, Connexion(d.Commune), Exiger);

        Console.WriteLine();
        Console.WriteLine(ecarts.Count == 0 ? "judiciaire-copie : aucun écart." : $"judiciaire-copie : {ecarts.Count} écart(s).");
        return ecarts.Count == 0 ? 0 : 1;
    }

    // ================= 1. La lecture face à RIG v2 =================

    private static async Task<List<Dictionary<string, string>>> SelectAsync(SqlConnection cn, string sql, params (string Nom, object Valeur)[] p)
    {
        await using var cmd = new SqlCommand(sql, cn) { CommandTimeout = 120 };
        foreach (var (nom, valeur) in p) cmd.Parameters.AddWithValue(nom, valeur);
        await using var r = await cmd.ExecuteReaderAsync();
        var lignes = new List<Dictionary<string, string>>();
        while (await r.ReadAsync())
            lignes.Add(Enumerable.Range(0, r.FieldCount).ToDictionary(r.GetName, i => r.IsDBNull(i) ? "" : r.GetValue(i) switch
            {
                DateTime j => j.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture),
                var v => Convert.ToString(v, CultureInfo.InvariantCulture)!.Trim(),
            }));
        return lignes;
    }

    private static string Champ(AffaireJudiciaireLue a, string libelle) => a.Champs.FirstOrDefault(c => c.Libelle == libelle)?.Valeur ?? "";

    private static void Tableau(string titre, IEnumerable<(string Champ, string V2, string V3)> lignes, Action<bool, string> exiger)
    {
        Console.WriteLine($"\n### {titre}\n\n| Champ | SELECT RIG v2 sur la copie | La page de RIG V3 | |\n|---|---|---|---|");
        // Les espaces des milliers : insécable chez SQL Server (FORMAT), fine insécable chez .NET ; le même blanc à l'écran.
        static string Blancs(string s) => s.Replace('\u202F', ' ').Replace('\u00A0', ' ');
        foreach (var (champ, v2, v3) in lignes)
        {
            var egal = Blancs(v2) == Blancs(v3);
            Console.WriteLine($"| {champ} | {v2} | {v3} | {(egal ? "égal" : "ÉCART")} |");
            exiger(egal, $"{titre} — {champ}");
        }
    }

    /// <summary>Une liste de la page face à celle de RIG v2, par identité : les lignes de la copie doivent toutes y être, égales ; les autres sont celles
    /// que RIG V3 a créées depuis la copie (aucune ne doit avoir un identifiant de la copie).</summary>
    private static void Liste(string titre, IReadOnlyDictionary<string, string> v2, IReadOnlyDictionary<string, string> v3, Action<bool, string> exiger)
    {
        var manquantes = v2.Keys.Where(k => !v3.ContainsKey(k)).ToArray();
        var differentes = v2.Keys.Where(k => v3.TryGetValue(k, out var x) && x != v2[k]).ToArray();
        var creees = v3.Keys.Count(k => !v2.ContainsKey(k));
        Console.WriteLine($"| {titre} | {v2.Count} | {v2.Count - manquantes.Length - differentes.Length} / {v2.Count}{(creees > 0 ? $", plus {creees} créée(s) dans RIG V3" : "")} |");
        exiger(manquantes.Length == 0 && differentes.Length == 0,
            $"{titre} : {v2.Count} lignes de RIG v2 retrouvées à l'identique{(manquantes.Length + differentes.Length > 0 ? $" ; manquantes {string.Join(", ", manquantes.Take(5))} ; différentes {string.Join(" | ", differentes.Take(3).Select(k => $"{k} : « {v2[k]} » / « {v3[k]} »"))}" : "")}");
    }

    private static async Task ComparerAsync(SqlConnection copie, SqlConnection v3, Action<bool, string> exiger)
    {
        var ct = CancellationToken.None;

        // ---- La procédure collective 2023RJ0021 (ETP_PROCCOLL_READONLY, MetierTitreBase).
        var pc = await LectureDossierJudiciaire.LireAsync(v3, "2023 rj 0021", ct);
        exiger(pc is { Nature: NaturesAffaire.ProcedureCollective, Numero: "2023RJ0021" }, $"2023RJ0021 est une procédure collective, lue en base ({pc?.Nature ?? "rien"})");
        var p = (await SelectAsync(copie, """
            SELECT p.PRCLL_ID_PRCLL, p.PRCLL_NOM_AFFAIRE, tp.R_TYPEPC_LIBELLE_ECRAN AS TypePc, p.PRCLL_DATE_OUVERTURE, p.PRCLL_DATE_CESS_PAIEMENT,
                   so.R_CODESOLUTI_LIBELLE_ECRAN AS Solution, p.PRCLL_DATE_SOLUTION, rg.R_REGIMEPC_LIBELLE_ECRAN AS Regime, cj.R_CATEGORIEJ_LIBELLE_ECRAN AS Categorie,
                   d.DSSRC_NUM_GESTION, d.DSSRC_SIREN
            FROM dbo.PROCEDURE_COLLECTIVE AS p
            LEFT JOIN dbo.TYPE_PC AS tp ON tp.R_TYPEPC_VALEUR = p.PRCLL_TYPE_PC
            LEFT JOIN dbo.CODE_SOLUTION AS so ON so.R_CODESOLUTI_VALEUR = p.PRCLL_CODE_SOLUTION
            LEFT JOIN dbo.REGIME_PC AS rg ON rg.R_REGIMEPC_VALEUR = p.PRCLL_REGIME_PC
            LEFT JOIN dbo.CATEGORIE_JURIDIQUE AS cj ON cj.R_CATEGORIEJ_VALEUR = p.PRCLL_CATEGORIE_JURIDIQUE
            LEFT JOIN dbo.DOSSIER_RCS AS d ON d.DSSRC_ID_DSRCS = p.PRCLL_ID_DSRCS
            WHERE p.PRCLL_NUM_PC = '2023RJ0021'
            """)).Single();
        static string M(string s) => s.Length == 0 ? "" : char.ToUpper(s[0], CultureInfo.GetCultureInfo("fr-FR")) + s[1..];
        var idPc = int.Parse(p["PRCLL_ID_PRCLL"], CultureInfo.InvariantCulture);
        if (pc is not null)
        {
            Tableau("Procédure collective 2023RJ0021",
            [
                ("Débiteur (nom de l'affaire)", p["PRCLL_NOM_AFFAIRE"], pc.Nom), ("Type de procédure", M(p["TypePc"]), Champ(pc, "Type de procédure")),
                ("Ouverture", p["PRCLL_DATE_OUVERTURE"], Champ(pc, "Ouverture")), ("Cessation des paiements", p["PRCLL_DATE_CESS_PAIEMENT"], Champ(pc, "Cessation des paiements")),
                ("Solution", $"{M(p["Solution"])} du {p["PRCLL_DATE_SOLUTION"]}", Champ(pc, "Solution")), ("Régime", M(p["Regime"]), Champ(pc, "Régime")),
                ("Catégorie juridique", M(p["Categorie"]), Champ(pc, "Catégorie juridique")),
                ("Dossier RCS du débiteur", p["DSSRC_NUM_GESTION"], pc.Dossier?.Numero ?? ""), ("SIREN", p["DSSRC_SIREN"], pc.Siren),
            ], exiger);
            // Les juges-commissaires en mission (OPE_PROCCOLL_READONLY.cs:233-244), « civilité abrégée nom prénom » (Outils.FormerNomComplet).
            var juges = await SelectAsync(copie, """
                SELECT f.R_FONCTIONPC_LIBELLE_ECRAN AS Fonction, LTRIM(RTRIM(CONCAT(c.R_CIVILITE_ABREGE_EDIT, ' ', g.JUG_NOM, ' ', g.JUG_PRENOM))) AS Nom
                FROM dbo.ETRE_JUGE_COMM AS j JOIN dbo.JUGE AS g ON g.JUG_ID_JUG = j.ETJCM_ID_JUG
                LEFT JOIN dbo.FONCTION_PC AS f ON f.R_FONCTIONPC_VALEUR = j.ETJCM_FONCTION_PC LEFT JOIN dbo.CIVILITE AS c ON c.R_CIVILITE_VALEUR = g.JUG_CIVILITE
                WHERE j.ETJCM_ID_PRCLL = @id AND j.ETJCM_FIN_MISSION = 0 AND j.ETJCM_FONCTION_PC IN ('JCT', 'JC')
                ORDER BY CASE j.ETJCM_FONCTION_PC WHEN 'JCT' THEN 1 ELSE 2 END, j.ETJCM_NUM_ORDRE, j.ETJCM_ID_ETJCM
                """, ("@id", idPc));
            Tableau("Procédure collective 2023RJ0021, juges-commissaires",
                juges.GroupBy(j => M(j["Fonction"])).Select(g => (g.Key, string.Join(" ; ", g.Select(j => j["Nom"]).Distinct()), Champ(pc, g.Key))), exiger);

            Console.WriteLine("\n| Liste | RIG v2 (copie) | Retrouvées dans la page |\n|---|---|---|");
            var decisionsV2 = (await SelectAsync(copie, """
                SELECT d.DCJDC_ID_DCJDC, d.DCJDC_DATE, d.DCJDC_DATE_PREVUE, td.R_TYPEDECISI_LIBELLE_ECRAN AS Type, i.INSTN_NUM_ROLE
                FROM dbo.DECISION_JUDICIAIRE AS d JOIN dbo.INSTANCE AS i ON i.INSTN_ID_INSTN = d.DCJDC_ID_INSTN
                LEFT JOIN dbo.TYPE_DECISION AS td ON td.R_TYPEDECISI_VALEUR = d.DCJDC_TYPE_DECISION
                WHERE i.INSTN_ID_PRCLL = @id
                """, ("@id", idPc))).ToDictionary(x => "decision-" + x["DCJDC_ID_DCJDC"], x => $"{x["DCJDC_DATE"]}|{x["DCJDC_DATE_PREVUE"]}|{M(x["Type"])}|{x["INSTN_NUM_ROLE"]}");
            Liste("Décisions (instances de la PC)", decisionsV2, pc.Decisions.ToDictionary(x => x.Cle, x => $"{J(x.Date)}|{J(x.Prevue)}|{x.Type}|{x.Instance}"), exiger);
            var evenementsV2 = (await SelectAsync(copie, """
                SELECT v.EVNPR_ID_EVNPR, v.EVNPR_CODE_EVE_PRO, v.EVNPR_SURVENU, v.EVNPR_DATE, v.EVNPR_DATE_FIXE
                FROM dbo.EVENEMENT_PROCEDURE AS v
                WHERE v.EVNPR_ID_PRCLL = @id AND v.EVNPR_CODE_EVE_PRO IS NOT NULL AND (v.EVNPR_SURVENU = 1 OR ISNULL(v.EVNPR_DELAI_EXPIRE, 0) = 0)
                """, ("@id", idPc))).ToDictionary(x => "evenement-" + x["EVNPR_ID_EVNPR"], x => $"{x["EVNPR_CODE_EVE_PRO"]}|{x["EVNPR_SURVENU"] == "True"}|{x["EVNPR_DATE"]}|{x["EVNPR_DATE_FIXE"]}");
            Liste("Événements de la PC (survenus et à venir)", evenementsV2, pc.Evenements.ToDictionary(x => x.Cle, x => $"{x.Code}|{x.Survenu}|{J(x.Date)}|{J(x.Fixe)}"), exiger);
            var gedV2 = (await SelectAsync(copie, """
                SELECT x.VGIDX_ID_VGIDX, x.VGIDX_DATE_RECEPTION FROM dbo.VIDIGED_INDEX AS x
                WHERE x.VGIDX_TYPE_ENTITE = 'PROCEDURE_COLLECTIVE' AND x.VGIDX_ID_ENTITE = @id AND ISNULL(x.VGIDX_ETAT, '') <> 'R'
                  AND CONVERT(varchar(36), x.VGIDX_GUID_DOCUMENT) NOT IN (SELECT e.DMNED_NUM_DOCUMENT_EDITION FROM dbo.DEMANDE_EDITION AS e WHERE e.DMNED_NUM_DOCUMENT_EDITION IS NOT NULL
                      AND e.DMNED_ID_DMND IN (SELECT l.DSSDM_ID_DMND FROM dbo.DOSSIER_DEMANDE AS l WHERE l.DSSDM_CODE_SEQUENCEUR = '2P' AND l.DSSDM_VALEUR_SEQUENCEUR = CONVERT(varchar(20), @id)))
                """, ("@id", idPc))).ToDictionary(x => "ged-" + x["VGIDX_ID_VGIDX"], x => x["VGIDX_DATE_RECEPTION"]);
            Liste("Documents de la GED judiciaire", gedV2, pc.Documents.ToDictionary(x => x.Cle, x => J(x.Date)), exiger);
            // Ses courriers et autres editions (conv-3072) : celles des demandes que DOSSIER_DEMANDE rattache a la PC (sequenceur 2P).
            var editionsV2 = (await SelectAsync(copie, """
                SELECT e.DMNED_ID_DMNED, COALESCE(e.DMNED_DATE_PRE_GENERATION, e.DMNED_DATE_CREATION) AS Du FROM dbo.DEMANDE_EDITION AS e
                WHERE e.DMNED_ID_DMND IN (SELECT l.DSSDM_ID_DMND FROM dbo.DOSSIER_DEMANDE AS l WHERE l.DSSDM_CODE_SEQUENCEUR = '2P' AND l.DSSDM_VALEUR_SEQUENCEUR = CONVERT(varchar(20), @id))
                """, ("@id", idPc))).ToDictionary(x => "edition-" + x["DMNED_ID_DMNED"], x => x["Du"]);
            Liste("Courriers et éditions", editionsV2, pc.Editions.ToDictionary(x => x.Cle, x => J(x.Date)), exiger);
            exiger(pc.Editions.Length > 0 && pc.Editions.All(x => x.Libelle.Length > 0 && x.Origine.StartsWith("Édition", StringComparison.Ordinal))
                   && pc.Editions.Select(x => x.Date).SequenceEqual(pc.Editions.Select(x => x.Date).OrderByDescending(x => x)),
                $"éditions : un libellé, un destinataire et une demande chacune, la plus récente d'abord ({pc.Editions.FirstOrDefault()?.Libelle} ; {pc.Editions.FirstOrDefault()?.Origine})");
            exiger(pc.Documents.All(x => x.Document is { Etat: EtatDocument.VidiGed or EtatDocument.NonNumerise }), "ses documents sont dans VidiGED : la page le dit, elle ne les ouvre pas");
            exiger(pc.Decisions.Select(x => x.Date ?? x.Prevue).SequenceEqual(pc.Decisions.Select(x => x.Date ?? x.Prevue).OrderByDescending(x => x)), "décisions : la plus récente d'abord");
        }

        // ---- Une instance de la PC : la première enrôlée, ses parties et son dossier RCS (la partie qui en a un, PROC_VGED.cs:258-262).
        var role = (await SelectAsync(copie, "SELECT TOP (1) INSTN_NUM_ROLE FROM dbo.INSTANCE WHERE INSTN_ID_PRCLL = @id ORDER BY INSTN_DATE_ENROLEMENT, INSTN_ID_INSTN", ("@id", idPc))).Single()["INSTN_NUM_ROLE"];
        var instance = await LectureDossierJudiciaire.LireAsync(v3, role, ct);
        exiger(instance is { Nature: NaturesAffaire.Instance }, $"{role} est une instance, lue en base ({instance?.Nature ?? "rien"})");
        if (instance is not null)
        {
            var i = (await SelectAsync(copie, """
                SELECT i.INSTN_NOM_COURANT, na.R_NATUREAFFA_LIBELLE_ECRAN AS Nature, i.INSTN_DATE_ENROLEMENT, p.PRCLL_NUM_PC,
                       (SELECT TOP (1) d.DSSRC_NUM_GESTION FROM dbo.PARTIE AS x JOIN dbo.DOSSIER_RCS AS d ON d.DSSRC_ID_DSRCS = x.PRT_ID_DSRCS
                        WHERE x.PRT_ID_INSTN = i.INSTN_ID_INSTN ORDER BY x.PRT_QUALIF_PARTIE, x.PRT_NUM_ORDRE, x.PRT_ID_PRT) AS Dossier,
                       (SELECT COUNT(*) FROM dbo.DECISION_JUDICIAIRE AS d WHERE d.DCJDC_ID_INSTN = i.INSTN_ID_INSTN) AS Decisions,
                       (SELECT STRING_AGG(q.Nom, ' ; ') WITHIN GROUP (ORDER BY q.PRT_NUM_ORDRE, q.PRT_ID_PRT)
                        FROM (SELECT x.PRT_NUM_ORDRE, x.PRT_ID_PRT, COALESCE(NULLIF(LTRIM(RTRIM(x.PRT_DESIGNATION)), ''), x.PRT_NOM) AS Nom FROM dbo.PARTIE AS x
                              WHERE x.PRT_ID_INSTN = i.INSTN_ID_INSTN AND x.PRT_QUALIF_PARTIE = 'D') AS q) AS Demandeurs
                FROM dbo.INSTANCE AS i
                LEFT JOIN dbo.NATURE_AFFAIRE AS na ON na.R_NATUREAFFA_VALEUR = i.INSTN_NATURE_AFFAIRE
                LEFT JOIN dbo.PROCEDURE_COLLECTIVE AS p ON p.PRCLL_ID_PRCLL = i.INSTN_ID_PRCLL
                WHERE i.INSTN_NUM_ROLE = @role
                """, ("@role", role))).Single();
            Tableau($"Instance {role}",
            [
                ("Nom courant", i["INSTN_NOM_COURANT"], instance.Nom), ("Nature de l'affaire", M(i["Nature"]), Champ(instance, "Nature de l'affaire")),
                ("Enrôlement", i["INSTN_DATE_ENROLEMENT"], Champ(instance, "Enrôlement")), ("Procédure collective", i["PRCLL_NUM_PC"], Champ(instance, "Procédure collective")),
                ("Demandeur(s)", i["Demandeurs"], Champ(instance, "Demandeur")), ("Dossier RCS d'une partie", i["Dossier"], instance.Dossier?.Numero ?? ""),
                ("Décisions", i["Decisions"], instance.Decisions.Length.ToString(CultureInfo.InvariantCulture)),
            ], exiger);
        }

        // ---- L'inscription 2024G000001 (PROC_VINS ; Inscription.cs).
        var ins = await LectureDossierJudiciaire.LireAsync(v3, "2024G000001", ct);
        exiger(ins is { Nature: NaturesAffaire.Inscription }, $"2024G000001 est une inscription, lue en base ({ins?.Nature ?? "rien"})");
        if (ins is not null)
        {
            var x = (await SelectAsync(copie, """
                SELECT t.R_TYPEINSCRI_LIBELLE_ECRAN AS Type, i.INEDT_DATE_INSCRIPTION, i.INEDT_DATE_EFFET, i.INEDT_DATE_PEREMPTION,
                       FORMAT(c.CNEND_MONTANT_TOTAL, 'N2', 'fr-FR') + ' ' + ISNULL(c.CNEND_MONNAIE, 'EUR') AS Creance,
                       (SELECT STRING_AGG(COALESCE(NULLIF(LTRIM(RTRIM(b.DBEND_DENOMINATION)), ''), NULLIF(LTRIM(RTRIM(b.DBEND_DESIGNATION)), ''), LTRIM(RTRIM(CONCAT(b.DBEND_PATRONYME, ' ', b.DBEND_PRENOMS)))), ' ; ')
                               WITHIN GROUP (ORDER BY b.DBEND_NUM_ORDRE, b.DBEND_ID_DBEND) FROM dbo.DEBITEUR_END AS b WHERE b.DBEND_ID_INSCR = i.INEDT_ID_INSCR) AS Debiteurs,
                       (SELECT TOP (1) b.DBEND_NUM_SIREN FROM dbo.DEBITEUR_END AS b WHERE b.DBEND_ID_INSCR = i.INEDT_ID_INSCR ORDER BY b.DBEND_NUM_ORDRE) AS Siren,
                       (SELECT STRING_AGG(LTRIM(RTRIM(CONCAT(r.CREND_NOM, ' ', r.CREND_PRENOMS))), ' ; ') WITHIN GROUP (ORDER BY r.CREND_NUM_ORDRE, r.CREND_ID_CREND)
                        FROM dbo.CREANCIER AS r WHERE r.CREND_ID_INSCR = i.INEDT_ID_INSCR) AS Creanciers,
                       (SELECT TOP (1) d.DSSRC_NUM_GESTION FROM dbo.DEBITEUR_END AS b JOIN dbo.DOSSIER_RCS AS d ON d.DSSRC_ID_RPRTR = b.DBEND_ID_RPRTR
                        WHERE b.DBEND_ID_INSCR = i.INEDT_ID_INSCR ORDER BY CASE WHEN d.DSSRC_DATE_RADIATION IS NULL THEN 0 ELSE 1 END, d.DSSRC_ID_DSRCS DESC) AS Dossier,
                       i.INEDT_ID_INSCR
                FROM dbo.INSCRIPTION AS i
                LEFT JOIN dbo.TYPE_INSCRIPTION AS t ON t.R_TYPEINSCRI_VALEUR = i.INEDT_TYPE_INSCRIPTION
                LEFT JOIN dbo.CREANCE_END AS c ON c.CNEND_ID_CNEND = i.INEDT_ID_CNEND
                WHERE i.INEDT_NUM_INSCRIPTION = '2024G000001'
                """)).Single();
            Tableau("Inscription 2024G000001",
            [
                ("Type d'inscription", M(x["Type"]), Champ(ins, "Type d'inscription")), ("Débiteur", x["Debiteurs"], Champ(ins, "Débiteur")), ("SIREN du débiteur", x["Siren"], ins.Siren),
                ("Inscription", x["INEDT_DATE_INSCRIPTION"], Champ(ins, "Inscription")), ("Effet", x["INEDT_DATE_EFFET"], Champ(ins, "Effet")),
                ("Péremption", x["INEDT_DATE_PEREMPTION"], Champ(ins, "Péremption")), ("Créance", x["Creance"], Champ(ins, "Créance")),
                ("Créancier", x["Creanciers"], Champ(ins, "Créancier")), ("Dossier RCS du débiteur", x["Dossier"], ins.Dossier?.Numero ?? ""),
            ], exiger);
            Console.WriteLine("\n| Liste | RIG v2 (copie) | Retrouvées dans la page |\n|---|---|---|");
            var mentionsV2 = (await SelectAsync(copie, "SELECT m.MNMRG_ID_MNMRG, m.MNMRG_DATE, m.MNMRG_TYPE_MMA FROM dbo.MENTION_MARGINALE AS m WHERE m.MNMRG_ID_INSCR = @id",
                ("@id", int.Parse(x["INEDT_ID_INSCR"], CultureInfo.InvariantCulture)))).ToDictionary(m => "mention-" + m["MNMRG_ID_MNMRG"], m => $"{m["MNMRG_DATE"]}|{m["MNMRG_TYPE_MMA"]}");
            Liste("Mentions en marge", mentionsV2, ins.Evenements.ToDictionary(e => e.Cle, e => $"{J(e.Date)}|{e.Code}"), exiger);
        }

        // ---- Un numéro que le greffe n'a nulle part : rien, et ce n'est pas une panne.
        exiger(await LectureDossierJudiciaire.LireAsync(v3, "2099RJ9999", ct) is null, "2099RJ9999 : ni procédure, ni instance, ni inscription");
        exiger(await LectureDossierJudiciaire.LireAsync(v3, "2022B00004", ct) is null, "2022B00004 (un dossier RCS) : pas une affaire judiciaire");
    }

    private static string J(DateTime? d) => d?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) ?? "";

    /// <summary>Tout ce que le serveur rend pour un numéro, par les routes que la page lit : dossier, informations, pièces, affaire judiciaire, éditions.</summary>
    private static async Task<HashSet<string>> TextesDuServeurAsync(HttpClient http, string greffe, string numero, string siren)
    {
        IEnumerable<string> Feuilles(System.Text.Json.Nodes.JsonNode? n) => n switch
        {
            System.Text.Json.Nodes.JsonObject o => o.SelectMany(p => Feuilles(p.Value)),
            System.Text.Json.Nodes.JsonArray a => a.SelectMany(Feuilles),
            System.Text.Json.Nodes.JsonValue v when v.TryGetValue<string>(out var s) => [s.Trim()],
            _ => [],
        };
        var textes = new HashSet<string>(StringComparer.Ordinal);
        foreach (var route in new[] { RoutesDossier.Pour(greffe, numero), RoutesInformationsDossier.Pour(greffe, numero), RoutesPiecesDossier.Pour(greffe, numero),
                                      RoutesDossierJudiciaire.Pour(greffe, numero), RigV3.Contrats.Socle.RoutesEditionsAttente.Pour(greffe, numero, new string([.. siren.Where(char.IsAsciiDigit)])) })
            if (await http.GetAsync(route) is { IsSuccessStatusCode: true } reponse)
                textes.UnionWith(Feuilles(System.Text.Json.Nodes.JsonNode.Parse(await reponse.Content.ReadAsStringAsync())));
        return textes;
    }

    /// <summary>Où la page montre ce texte : le chemin de ses champs dans la vue (« editions[3].imprimante »), pour dire d'où il vient.</summary>
    private static IEnumerable<string> Chemins(DossierVue d, string texte)
    {
        IEnumerable<string> Dans(System.Text.Json.Nodes.JsonNode? n, string chemin) => n switch
        {
            System.Text.Json.Nodes.JsonObject o => o.SelectMany(p => Dans(p.Value, chemin.Length == 0 ? p.Key : chemin + "." + p.Key)),
            System.Text.Json.Nodes.JsonArray a => a.SelectMany((x, i) => Dans(x, $"{chemin}[{i}]")),
            System.Text.Json.Nodes.JsonValue v when v.TryGetValue<string>(out var s) && s.Trim() == texte => [chemin],
            _ => [],
        };
        return Dans(JsonSerializer.SerializeToNode(d, new JsonSerializerOptions(JsonSerializerDefaults.Web)), "");
    }

    // ================= 2. La passe des agents =================

    private static async Task PasseAsync(string greffe, string commune, Action<bool, string> exiger)
    {
        var authentification = new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs());
        authentification.Remove("Data Source");   // le serveur et la base viennent du catalogue
        await using var app = ServeurRig.Construire(["--environment", "Development"], s =>
        {
            s.WebHost.UseTestServer();
            s.Logging.SetMinimumLevel(LogLevel.Warning);
            s.Configuration["ConnectionStrings:RigV3"] = commune;
            s.Configuration[CatalogueGreffes.CleAuthentification] = authentification.ConnectionString;
        });
        await app.StartAsync();

        // Bac à sable : JAMAIS l'état réel de l'utilisateur (onglets, affaires récentes).
        var avant = Environment.GetEnvironmentVariable("RIGV3_ETAT");
        var etat = Path.Combine(Path.GetTempPath(), "rigv3-judiciaire-" + Guid.NewGuid().ToString("N") + ".json");
        Environment.SetEnvironmentVariable("RIGV3_ETAT", etat);
        try
        {
            AffairesOuvertes.Relire();
            AffairesOuvertes.Oublier();
            // Ce que la démonstration écrit, relevé sur elle-même (DossierReelCheck) : aucune page ouverte ne peut en montrer.
            var sans = new SessionPlanTravail(null, null) { BaseDuGreffe = () => (null, null) };
            sans.Initialiser();
            static DossierVue Page(SessionPlanTravail s) => s.Vue().Dossier ?? throw new InvalidOperationException("aucun dossier ouvert");
            sans.Agir("ouvrirNumero", JsonSerializer.SerializeToElement("2022B00004"));
            var exemple = Page(sans);
            sans.Agir("ouvrirNumero", JsonSerializer.SerializeToElement("2026B01067"));
            var interdits = Programme.TextesDeLaDemonstration(exemple, Page(sans));
            await sans.DisposeAsync();
            string[] Fautifs(DossierVue d, HashSet<string> lus)
                => [.. Programme.Textes(d).Where(t => !lus.Contains(t) && (t != d.Numero && interdits.Contains(t) || Programme.Societes.Any(s => t.Contains(s, StringComparison.OrdinalIgnoreCase)))).Distinct()];
            // Témoin : le relevé voit la démonstration quand elle est là.
            exiger(Fautifs(exemple, []).Length > 20, $"témoin : la page de démonstration en est pleine ({Fautifs(exemple, []).Length} textes)");

            var http = app.GetTestClient();
            Console.WriteLine("\n### Les tâches et les délais des agents, ouverts depuis l'accueil\n\n| Agent | Widget | Ligne | Numéro | Ce que la page montre | Démonstration |\n|---|---|---|---|---|---|");
            foreach (var agent in Agents)
            {
                http.DefaultRequestHeaders.Remove(RigV3.Contrats.Socle.RoutesIdentite.EnTeteCompte);
                http.DefaultRequestHeaders.Add(RigV3.Contrats.Socle.RoutesIdentite.EnTeteCompte, agent);
                Environment.SetEnvironmentVariable(ClientServeur.VariableCompte, agent);
                ClientServeur client;
                try { client = new ClientServeur(new Uri("http://localhost/"), app.GetTestServer().CreateHandler()); }
                finally { Environment.SetEnvironmentVariable(ClientServeur.VariableCompte, null); }
                var widgets = await WidgetsAccueil.LireAsync(client, greffe, _ => true, agent);
                exiger(widgets.Taches is { Mode: "serveur" } && widgets.Delais is { Mode: "serveur" }, $"{agent} : ses tâches et ses délais sont lus dans la base ({widgets.Taches?.Mode}, {widgets.Delais?.Mode})");
                foreach (var (widget, ligne) in (widgets.Taches?.Lignes ?? []).Select(l => ("Mes tâches du jour", l)).Concat((widgets.Delais?.Lignes ?? []).Select(l => ("Délais à tenir", l))))
                {
                    var quoi = $"{ligne.Nom} — {ligne.Detail}".Replace("|", "/", StringComparison.Ordinal);
                    if (ligne.Numero is not { } numero)
                    {
                        Console.WriteLine($"| {agent} | {widget} | {quoi} | — | l'écran « {CatalogueEcrans.Nom(ligne.Ecran ?? "PROC_DEMANDE")} » | — |");
                        continue;
                    }
                    var page = new SessionPlanTravail(null, null) { BaseDuGreffe = () => (client, greffe) };
                    page.Initialiser();
                    page.Agir("ouvrirNumero", JsonSerializer.SerializeToElement(numero));
                    await page.LectureDuDossier;
                    await page.EchangeEditions;
                    var d = Page(page);
                    // Un texte que la base a rendu pour CE numéro est une donnée du greffe, même quand la démonstration l'a emprunté (un coffre-fort de
                    // Grenoble, un lieu de naissance à Amiens) : seul ce qui ne vient pas du serveur peut être de la démonstration.
                    var lus = await TextesDuServeurAsync(http, greffe, numero, d.Siren);
                    var fautifs = Fautifs(d, lus);
                    var montre = d.Avis is { } avis && d.Pieces == 0 && d.Sommaire.Champs.Length <= 1
                        ? $"« {avis.Titre} » : {avis.Texte}"
                        : $"{d.Type} « {d.Objet} », {d.Sommaire.Champs.Length} champs, {d.Pieces} pièces";
                    Console.WriteLine($"| {agent} | {widget} | {quoi} | {numero} | {montre.Replace("|", "/", StringComparison.Ordinal)} | {(fautifs.Length == 0 ? "aucune" : string.Join(" / ", fautifs.Take(5)))} |");
                    exiger(fautifs.Length == 0, $"{agent}, {widget}, {numero} : aucun texte de la démonstration{(fautifs.Length > 0 ? " ; trouvés : " + string.Join(" | ", fautifs.Take(8).Select(f => $"{f} (à {string.Join(", ", Chemins(d, f).Take(2))})")) : "")}");
                    exiger(d.Avis is not { Etat: "panne" or "lecture" }, $"{agent}, {numero} : la page est lue ({d.Avis?.Etat ?? "lu"} {d.Avis?.Texte})");
                    await page.DisposeAsync();
                }
            }
        }
        finally
        {
            AffairesOuvertes.Oublier();
            Environment.SetEnvironmentVariable("RIGV3_ETAT", avant);
            try { File.Delete(etat); } catch (IOException) { }
            await app.StopAsync();
        }
    }
}
