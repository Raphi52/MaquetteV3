using System.Globalization;
using Microsoft.Data.SqlClient;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using RigV3.Base;
using RigV3.Serveur.Import;
using RigV3.Serveur.Recopie;
using RigV3.Serveur.Socle.Echanges;

/// <summary>
/// LES DÉPÔTS REÇUS RANGÉS EN GED (ArchivageDepotsRecus.cs, lot 6 du plan-30d57fd7) contre RIG v2 : de vrais dépôts de RIG_DEV que RIG v2 a archivés en 2026, tirés au hasard, remis à l'état
/// « à archiver » dans une base jetable, puis rangés par la V3. Les PDF d'origine sont dans VidiGED : ils sont remplacés par des PDF blancs du MÊME nombre de pages, dont la largeur de page dit la
/// pièce d'origine. Comparé : quels actes et quels passages reçoivent un document, le bon, avec combien de pages, une page de garde ou non, le numéro de GED, les drapeaux d'envoi.
/// </summary>
internal static partial class BancDemat
{
    private static readonly string[] TablesArchivage = ["DEMAT_DCA", "DEMAT_DAS", "DEMAT_LIASSE_CFE", "DEMAT_CREFO_PJ", "TYPE_PJ_CREFO", "PASSAGE_CFE", "DEMANDE", "FORMALITE_ENDETTEMENT", "EDI_IM_INSCRIPTION",
        "DEMANDE_EDITION", "DEMAT_NOTIF", "DEMAT_NOTIF_FICHIERS", "DEMAT_NOTIF_CT", "DEMAT_NOTIF_CT_FICHIERS", "PASSAGE_CFE_GED_ANNEXES"];

    private static readonly DateTime LeArchivage = new(2026, 12, 25, 9, 0, 0);

    /// <summary>Un PDF blanc de <paramref name="pages"/> pages, larges de 200 points plus le reste de <paramref name="marque"/> par 2 000.</summary>
    private static byte[] Blanc(int pages, int marque)
    {
        using var doc = new PdfDocument();
        for (var i = 0; i < pages; i++) { var p = doc.AddPage(); p.Width = PdfSharp.Drawing.XUnit.FromPoint(200 + marque % 2000); p.Height = PdfSharp.Drawing.XUnit.FromPoint(300); }
        using var m = new MemoryStream();
        doc.Save(m);
        return m.ToArray();
    }

    public static async Task ArchivageDepotsAsync(string racine, Action<bool, string> exiger)
    {
        await using var greffe = await BaseJetable.CreerAsync("ArchivageDepots");
        var cn = greffe.Connexion;
        await Migrateur.AppliquerAsync(cn, Path.Combine(racine, "Base", "migrations"));
        var reelles = await ChoisirSourceAsync();
        if (!reelles) { Console.WriteLine("Archivage des dépôts réels : non joué, RIGV3_FORMALITES_REFERENCE=RIG_DEV requis."); return; }
        await StructureV2Async(cn, TablesArchivage);
        await Jouer(cn, """
            CREATE TABLE v2.GED_RIG (GDRG_ID_GED_RIG int IDENTITY, GDRG_NUM_DOCUMENT varchar(50), GDRG_GUID_VIDIGED uniqueidentifier, GDRG_BASE_VIDIGED varchar(20), GDRG_EXTENSION varchar(10), GDRG_NOM_FICHIER varchar(255),
                GDRG_FICHIER varbinary(max), GDRG_FICHIER_PDF varbinary(max), GDRG_DATE_FICHIER_PDF datetime, GDRG_REFERENCE varchar(255), GDRG_LOGIN_NT_ARCHIVAGE varchar(80), GDRG_DATE_ARCHIVAGE datetime);
            ALTER TABLE rcs.Depot NOCHECK CONSTRAINT ALL; ALTER TABLE rcs.Action NOCHECK CONSTRAINT ALL; ALTER TABLE rcs.ActeDepose NOCHECK CONSTRAINT ALL; ALTER TABLE rcs.Dossier NOCHECK CONSTRAINT ALL;
            ALTER TABLE rcs.InscriptionRegistre NOCHECK CONSTRAINT ALL; ALTER TABLE rec.Inscription NOCHECK CONSTRAINT ALL;
            """);
        await CopierLignes(sourceRegent, cn, "dbo.TYPE_PJ_CREFO", "1 = 1", "v2.TYPE_PJ_CREFO");
        await using var bg = new SqlConnection(cn);
        await bg.OpenAsync();
        var pieces = Path.Combine(Path.GetTempPath(), $"rigv3-archivage-{Guid.NewGuid():N}");
        try
        {
            await DcaArchivesAsync(cn, bg, pieces, exiger);
            await PiecesArchivesAsync(cn, bg, pieces, ArchivageDepotsRecus.Actes, exiger);
            await PiecesArchivesAsync(cn, bg, pieces, ArchivageDepotsRecus.Liasses, exiger);
            await BordereauxArchivesAsync(cn, bg, pieces, exiger);
            await NotificationsArchiveesAsync(cn, bg, pieces, exiger);
            await PurgeAsync(cn, bg, pieces, exiger);
        }
        finally { if (Directory.Exists(pieces)) Directory.Delete(pieces, true); }
    }

    private static Task<IReadOnlyList<string>> Archiver(SqlConnection bg, string nature, string pieces, bool purger = false)
        => ArchivageDepotsRecus.ArchiverAsync(bg, Greffe, nature, pieces, purger, () => LeArchivage, default);

    private static async Task<int> Combien(string cn, string quoi) => Convert.ToInt32(await Scalaire(cn, "SELECT COUNT(*) FROM " + quoi), CultureInfo.InvariantCulture);

    private static async Task<string> IdsAsync(string sql) => string.Join(",", (await Lignes(sourceRegent, sql)).Select(l => l.Values.First()).Append(0));

    /// <summary>Le dépôt (rcs.*) de ces demandes ; les actes que l'archivage remplira sont vidés.</summary>
    private static async Task RegistreAsync(string cn, string demandes, bool toutVider)
    {
        await Jouer(cn, "DELETE FROM sed.DocumentGed; DELETE FROM v2.GED_RIG; DELETE FROM rcs.ActeDepose; DELETE FROM rcs.Action; DELETE FROM rcs.Depot; DELETE FROM rcs.InscriptionRegistre; DELETE FROM rcs.Dossier;"
            + string.Concat(TablesArchivage.Where(t => t != "TYPE_PJ_CREFO").Select(t => $"DELETE FROM v2.{t};")));
        async Task Charger(string v2, string filtre)
        {
            var carte = ModeleNeuf.DeV2(v2)!;
            await VerserAsync(cn, carte.Cible, $"SELECT * FROM ({carte.SourceV2}) s WHERE s.{filtre}");
        }
        await CopierLignes(sourceRegent, cn, "dbo.DEMANDE", $"DMND_ID_DMND IN ({demandes})", "v2.DEMANDE");
        var actions = await IdsAsync($"SELECT DMND_ID_ACTRC FROM dbo.DEMANDE WHERE DMND_ID_DMND IN ({demandes}) AND DMND_ID_ACTRC IS NOT NULL UNION SELECT DMND_ID_ACTION_2 FROM dbo.DEMANDE WHERE DMND_ID_DMND IN ({demandes}) AND DMND_ID_ACTION_2 IS NOT NULL");
        async Task<string> Lies(string colonne) => await IdsAsync($"SELECT DISTINCT {colonne} FROM dbo.ACTION_RCS WHERE ACTRC_ID_ACTRC IN ({actions}) AND {colonne} IS NOT NULL");
        var depots = await Lies("ACTRC_ID_DPTRC");
        await Charger("DOSSIER_RCS", $"Id IN ({await Lies("ACTRC_ID_DSRCS")})");
        await Charger("INSCRIPTION_RCS", $"Id IN ({await Lies("ACTRC_ID_INSRC")})");
        await Charger("DEPOT_RCS", $"Id IN ({depots})");
        await Charger("ACTION_RCS", $"Id IN ({actions})");
        await Charger("ACTE_DEPOSE", $"IdDepot IN ({depots})");
        await CopierLignes(sourceRegent, cn, "dbo.PASSAGE_CFE", $"PSSGC_ID_PSSCF IN ({await Lies("ACTRC_ID_PSSCF")})", "v2.PASSAGE_CFE");
        var recus = toutVider ? "0" : await IdsAsync($"SELECT ACTDP_ID_ACDPS FROM dbo.ACTE_DEPOSE WHERE ACTDP_ID_DPTRC IN ({depots}) AND ACTDP_ID_DMCOPJ IS NOT NULL");
        await Jouer(cn, $"""
            UPDATE rcs.ActeDepose SET GuidDocument = NULL, NombrePages = NULL, TailleDocument = NULL, EmpreinteMd5 = NULL, EstCommandable = 0, EtatInfogreffe = NULL, EtatInpi = NULL, NumeroGed = NULL,
                EstImageATransferer = 0, AvecPageGarde = 0 WHERE {(toutVider ? "1 = 1" : $"Id IN ({recus})")};
            UPDATE rcs.Depot SET GuidBordereauMandataire = NULL, NombrePages = NULL;
            UPDATE v2.PASSAGE_CFE SET PSSGC_VIDI_GUID_LIASSE = NULL, PSSGC_VIDI_NB_PAGE_LIASSE = NULL, PSSGC_VIDI_GUID_LIASSE1 = NULL, PSSGC_VIDI_NB_PAGE_LIASSE1 = NULL, PSSGC_VIDI_GUID_PJ = NULL,
                PSSGC_VIDI_NB_PAGE_PJ = NULL, PSSGC_ENVOI_LIASSE1_ETAT = CASE WHEN PSSGC_ENVOI_LIASSE1_ETAT = 10 THEN 10 END, PSSGC_VIDI_DATE_ARCHIVAGE = NULL;
            """);
    }

    private const string ActesV2 = """
        SELECT a.ACTDP_ID_ACDPS id, a.ACTDP_ID_DPTRC depot, RTRIM(a.ACTDP_ABREGE_PIECE) type, a.ACTDP_NBR_PAGES pages, ISNULL(a.ACTDP_PAGE_GARDE, 0) garde, RTRIM(a.ACTDP_ID_GED) ged, a.ACTDP_ID_DMCOPJ piece,
               CASE WHEN ISNULL(RTRIM(CONVERT(varchar(40), a.ACTDP_GUID_VIDIGED)), '') = '' THEN 0 ELSE 1 END fait FROM dbo.ACTE_DEPOSE a
        """;

    /// <summary>Les actes rangés par la V3, relus dans la GED : pages comptées dans le PDF, première page utile, et l'empreinte et la taille notées sont celles du fichier.</summary>
    private static async Task<Dictionary<int, (int Pages, int Marque, bool Garde, string Ged, bool Drapeaux)>> ActesRangesAsync(SqlConnection bg, string cn)
    {
        var lus = new Dictionary<int, (int, int, bool, string, bool)>();
        foreach (var a in await Lignes(cn, "SELECT Id, GuidDocument, NombrePages, AvecPageGarde, NumeroGed, EstCommandable, EtatInfogreffe, EtatInpi, EstImageATransferer FROM rcs.ActeDepose WHERE GuidDocument IN (SELECT GDRG_GUID_VIDIGED FROM v2.GED_RIG)"))
        {
            var (pdf, garde) = await ReprisePiecesDepot.LireAsync(bg, (int)a["Id"]!, (Guid)a["GuidDocument"]!, default);   // refuse une taille ou une empreinte différente
            using var doc = PdfReader.Open(new MemoryStream(pdf), PdfDocumentOpenMode.Import);
            if (doc.PageCount != Convert.ToInt32(a["NombrePages"])) throw new InvalidOperationException($"acte {a["Id"]} : pages notées fausses");
            lus[(int)a["Id"]!] = (doc.PageCount, (int)Math.Round(doc.Pages[garde ? 1 : 0].Width.Point) - 200, garde, ((string?)a["NumeroGed"] ?? "").Trim(),
                a["EstCommandable"] is true && a["EstImageATransferer"] is true && (string?)a["EtatInfogreffe"] == "1" && (string?)a["EtatInpi"] == "1");
        }
        return lus;
    }

    private static void Ecarts(string quoi, int cas, List<string> ecarts, Action<bool, string> exiger, int tolerance = 0)
    {
        foreach (var e in ecarts.Take(12)) Console.WriteLine("    " + e);
        exiger(cas > 0 && ecarts.Count <= tolerance, $"{quoi} : {cas - ecarts.Count}/{cas} identiques à RIG v2");
    }

    private static async Task DcaArchivesAsync(string cn, SqlConnection bg, string pieces, Action<bool, string> exiger)
    {
        // 40 au hasard, et 10 de chaque confidentialité.
        string Tirage(int n, string filtre) => $"SELECT * FROM (SELECT TOP ({n}) x.DMTDCA_ID_DMTDCA id FROM dbo.DEMAT_DCA x JOIN dbo.DEPOT_RCS p ON p.DPTRC_ID_DMTDCA = x.DMTDCA_ID_DMTDCA WHERE x.DMTDCA_ARCHIVAGE_ETAT = '2' AND x.DMTDCA_DATE_ARCHIVAGE >= '20260101' AND {filtre} ORDER BY HASHBYTES('MD5', CONCAT('{Graine}', x.DMTDCA_ID_DMTDCA))) t";
        var ids = await IdsAsync(string.Join(" UNION ", Tirage(40, "1 = 1"), Tirage(10, "p.DPTRC_DIFFUSABILITE_CONFIDENTIELLE = 1"), Tirage(10, "p.DPTRC_RESULTAT_CONFIDENTIEL = 1"), Tirage(10, "p.DPTRC_PRESENTATION_SIMPLIFIEE = 1")));
        await RegistreAsync(cn, await IdsAsync($"SELECT DMTDCA_ID_DMND FROM dbo.DEMAT_DCA WHERE DMTDCA_ID_DMTDCA IN ({ids})"), true);
        await CopierLignes(sourceRegent, cn, "dbo.DEMAT_DCA", $"DMTDCA_ID_DMTDCA IN ({ids})", "v2.DEMAT_DCA");
        await Jouer(cn, "UPDATE v2.DEMAT_DCA SET DMTDCA_ARCHIVAGE_ETAT = '1', DMTDCA_DATE_ARCHIVAGE = NULL");
        var demats = await Lignes(sourceRegent, $"SELECT x.*, p.DPTRC_ID_DPTRC depot, p.DPTRC_VIDI_NB_PAGE pages, p.DPTRC_RESULTAT_CONFIDENTIEL resultat FROM dbo.DEMAT_DCA x JOIN dbo.DEPOT_RCS p ON p.DPTRC_ID_DMTDCA = x.DMTDCA_ID_DMTDCA WHERE x.DMTDCA_ID_DMTDCA IN ({ids})");
        var actes = await Lignes(sourceRegent, $"{ActesV2} WHERE a.ACTDP_ID_DPTRC IN ({string.Join(",", demats.Select(d => d["depot"]))})");
        foreach (var d in demats)
        {
            var dossier = Directory.CreateDirectory(Path.Combine(pieces, Greffe, ((int)d["DMTDCA_ID_DMTDCA"]!).ToString("D10", CultureInfo.InvariantCulture))).FullName;
            string Nom(string s) => ((string?)d["DMTDCA_NOM_FICHIER" + s] ?? "").Trim();
            int Pages(string type) => Math.Max(1, actes.Where(a => Equals(a["depot"], d["depot"]) && (string)a["type"]! == type).Select(a => Convert.ToInt32(a["pages"] ?? 1) - ((bool)a["garde"]! ? 1 : 0)).DefaultIfEmpty(1).First());
            var cac = Nom("_RAPPORT_CAC").Length > 0;
            void Poser(string nom, int pages, int marque) { if (nom.Length > 0) File.WriteAllBytes(Path.Combine(dossier, nom), Blanc(pages, marque)); }
            Poser(Nom("_PRESENTATION_SIMPLIFIEE"), Pages("BILAS"), 4);
            Poser(Nom(""), Pages("BILA"), 1);
            Poser(Nom("_DECLA_CONFI"), Math.Max(Pages("CONFI"), Pages("SIMPL")), 2);
            Poser(Nom("_RESULTAT_CONFI"), Math.Max(1, Pages("RESUL") - (cac ? 1 : 0)), 3);
            Poser(Nom("_RAPPORT_CAC"), 1, 5);
            Poser(Nom("_BORDEREAU_MANDATAIRE"), Math.Max(1, Convert.ToInt32(d["pages"] ?? 1)), 6);
        }
        // Un dépôt dont le bilan manque : rien d'écrit, état « 6 ».
        var prive = demats.First(d => ((string?)d["DMTDCA_NOM_FICHIER"] ?? "").Trim().Length > 0);
        var retire = Path.Combine(pieces, Greffe, ((int)prive["DMTDCA_ID_DMTDCA"]!).ToString("D10", CultureInfo.InvariantCulture), ((string)prive["DMTDCA_NOM_FICHIER"]!).Trim());
        File.Move(retire, retire + ".x");
        var erreurs = await Archiver(bg, ArchivageDepotsRecus.Dca, pieces);
        exiger(erreurs.Count == 1 && erreurs[0].Contains("introuvable") && await Combien(cn, $"v2.DEMAT_DCA WHERE DMTDCA_ARCHIVAGE_ETAT = '6' AND DMTDCA_ID_DMTDCA = {prive["DMTDCA_ID_DMTDCA"]}") == 1
            && await Combien(cn, $"rcs.ActeDepose WHERE GuidDocument IS NOT NULL AND IdDepot = {prive["depot"]}") == 0, $"comptes annuels, bilan absent du dossier : état « 6 », rien d'écrit, le motif est dit ({string.Join(" | ", erreurs.Take(3))})");
        File.Move(retire + ".x", retire);
        await Jouer(cn, "UPDATE v2.DEMAT_DCA SET DMTDCA_ARCHIVAGE_ETAT = '1' WHERE DMTDCA_ARCHIVAGE_ETAT = '6'");
        erreurs = await Archiver(bg, ArchivageDepotsRecus.Dca, pieces, purger: true);
        exiger(erreurs.Count == 0 && await Combien(cn, "v2.DEMAT_DCA WHERE DMTDCA_ARCHIVAGE_ETAT = '2' AND DMTDCA_DATE_ARCHIVAGE IS NOT NULL") == demats.Count, $"comptes annuels : {demats.Count} dépôts rangés ({string.Join(" | ", erreurs.Take(3))})");
        exiger(!Directory.Exists(Path.GetDirectoryName(retire)) && Directory.EnumerateDirectories(Path.Combine(pieces, Greffe)).Count() == demats.Count - 1, "purge : le dossier de travail part seulement quand elle est demandée, les pièces une fois en GED");

        var lus = await ActesRangesAsync(bg, cn);
        var ecarts = new List<string>();
        foreach (var a in actes)
        {
            var (id, type, fait) = ((int)a["id"]!, (string)a["type"]!, Equals(a["fait"], 1));
            if (!lus.TryGetValue(id, out var v)) { if (fait) ecarts.Add($"acte {id} {type} : rangé par RIG v2 seulement"); continue; }
            var marque = type switch { "BILA" => 1, "CONFI" or "SIMPL" => 2, "RESUL" => 3, _ => 4 };
            if (type == "BILA" && ((string?)demats.First(d => Equals(d["depot"], a["depot"]))["DMTDCA_NOM_FICHIER"] ?? "").Trim().Length == 0) marque = 4;
            if (!fait) ecarts.Add($"acte {id} {type} : rangé par la V3 seulement");
            else if (v.Pages != Convert.ToInt32(a["pages"]) || v.Garde != (bool)a["garde"]! || v.Ged != (string?)a["ged"] || v.Marque != marque || !v.Drapeaux)
                ecarts.Add($"acte {id} {type} : {a["pages"]} pages, garde {a["garde"]}, {a["ged"]} -> {v}");
        }
        Ecarts($"comptes annuels, {demats.Count} dépôts, les actes et leur document", actes.Count, ecarts, exiger);
        var depots = (await Lignes(cn, "SELECT Id, NombrePages, GuidBordereauMandataire g FROM rcs.Depot")).ToDictionary(l => (int)l["Id"]!);
        Ecarts("comptes annuels, le document de synthèse du dépôt", demats.Count, [.. demats.Where(d => !Equals(Convert.ToInt32(d["pages"] ?? 0), Convert.ToInt32(depots[(int)d["depot"]!]["NombrePages"] ?? 0)))
            .Select(d => $"dépôt {d["depot"]} : {d["pages"]} pages -> {depots[(int)d["depot"]!]["NombrePages"]}")], exiger);
        var avant = await Combien(cn, "v2.GED_RIG");
        erreurs = await Archiver(bg, ArchivageDepotsRecus.Dca, pieces);
        exiger(erreurs.Count == 0 && await Combien(cn, "v2.GED_RIG") == avant && await Combien(cn, "sed.DocumentGed WHERE TypeEntite = 'DOSSIER_RCS' AND IdEntite IS NOT NULL") == avant, $"rejoué : aucun doublon, {avant} documents dans la GED de leur dossier");
    }

    /// <summary>Les actes (GED_DAS) et les liasses (GED_FORMA) : mêmes pièces reçues (DEMAT_CREFO_PJ), même épreuve.</summary>
    private static async Task PiecesArchivesAsync(string cn, SqlConnection bg, string pieces, string nature, Action<bool, string> exiger)
    {
        var liasse = nature == ArchivageDepotsRecus.Liasses;
        var (table, p, lien) = liasse ? ("DEMAT_LIASSE_CFE", "DMTLCF", "DMCOPJ_ID_DMTLCF") : ("DEMAT_DAS", "DMTDAS", "DMCOPJ_ID_DMTDAS");
        string Tirage(int n, string filtre) => $"SELECT * FROM (SELECT TOP ({n}) x.{p}_ID_{p} id FROM dbo.{table} x JOIN dbo.DEMANDE d ON d.DMND_ID_DMND = x.{p}_ID_DMND WHERE x.{p}_ARCHIVAGE_ETAT = '2' AND x.{p}_DATE_ARCHIVAGE >= '20260101' AND x.{p}_NUMERO_NATIONAL_INPI NOT LIKE 'B%' AND {filtre} ORDER BY HASHBYTES('MD5', CONCAT('{Graine}', x.{p}_ID_{p}))) t";
        var ids = await IdsAsync(liasse ? string.Join(" UNION ", Tirage(40, "1 = 1"), Tirage(15, "d.DMND_ID_ACTION_2 IS NOT NULL")) : Tirage(50, "1 = 1"));
        await RegistreAsync(cn, await IdsAsync($"SELECT {p}_ID_DMND FROM dbo.{table} WHERE {p}_ID_{p} IN ({ids})"), false);
        await CopierLignes(sourceRegent, cn, "dbo." + table, $"{p}_ID_{p} IN ({ids})", "v2." + table);
        await CopierLignes(sourceRegent, cn, "dbo.DEMAT_CREFO_PJ", $"{lien} IN ({ids})", "v2.DEMAT_CREFO_PJ");
        await Jouer(cn, $"UPDATE v2.{table} SET {p}_ARCHIVAGE_ETAT = '1', {p}_DATE_ARCHIVAGE = NULL; UPDATE v2.DEMAT_CREFO_PJ SET DMCOPJ_GUID_GED_RIG = NULL;");

        var demats = await Lignes(sourceRegent, $"""
            SELECT x.{p}_ID_{p} id, d.DMND_NUM_DEMANDE demande, a.ACTRC_ID_DPTRC depot, r.DPTRC_VIDI_NB_PAGE pages, a.ACTRC_ID_PSSCF passage, b.ACTRC_ID_PSSCF passage2 FROM dbo.{table} x JOIN dbo.DEMANDE d ON d.DMND_ID_DMND = x.{p}_ID_DMND
            LEFT JOIN dbo.ACTION_RCS a ON a.ACTRC_ID_ACTRC = d.DMND_ID_ACTRC LEFT JOIN dbo.ACTION_RCS b ON b.ACTRC_ID_ACTRC = d.DMND_ID_ACTION_2 LEFT JOIN dbo.DEPOT_RCS r ON r.DPTRC_ID_DPTRC = a.ACTRC_ID_DPTRC WHERE x.{p}_ID_{p} IN ({ids})
            """);
        var recues = await Lignes(sourceRegent, $"""
            SELECT q.DMCOPJ_ID_DMCOPJ id, q.{lien} demat, q.DMCOPJ_NOM_FICHIER nom, RTRIM(t.R_TYPEPJCREF_CATEG_PJ) categorie, t.R_TYPEPJCREF_NUM_ORDRE ordre FROM dbo.DEMAT_CREFO_PJ q
            JOIN dbo.TYPE_PJ_CREFO t ON t.R_TYPEPJCREF_VALEUR = q.DMCOPJ_TYPE_PJ_CREFO WHERE q.{lien} IN ({ids}) AND q.DMCOPJ_SUPPRIME = 0 ORDER BY q.DMCOPJ_NUM_ORDRE, q.DMCOPJ_ID_DMCOPJ
            """);
        var actes = await Lignes(sourceRegent, $"{ActesV2} WHERE a.ACTDP_ID_DPTRC IN ({string.Join(",", demats.Select(d => d["depot"]).OfType<int>().Append(0))}) AND a.ACTDP_ID_DMCOPJ IS NOT NULL");
        const string Passages = """
            SELECT PSSGC_ID_PSSCF id, PSSGC_VIDI_NB_PAGE_LIASSE1 l1, PSSGC_VIDI_NB_PAGE_LIASSE l2, PSSGC_VIDI_NB_PAGE_PJ pj, PSSGC_IS_DEMAT demat, PSSGC_ENVOI_LIASSE1_ETAT etat,
                CASE WHEN PSSGC_VIDI_GUID_LIASSE1 IS NULL THEN 0 ELSE 1 END g1, CASE WHEN PSSGC_VIDI_GUID_LIASSE IS NULL THEN 0 ELSE 1 END g2, CASE WHEN PSSGC_VIDI_GUID_PJ IS NULL THEN 0 ELSE 1 END g3
            FROM
            """;
        var passages = (await Lignes(sourceRegent, $"{Passages} dbo.PASSAGE_CFE WHERE PSSGC_ID_PSSCF IN ({string.Join(",", demats.SelectMany(d => new[] { d["passage"], d["passage2"] }).OfType<int>().Append(0))})")).ToDictionary(l => (int)l["id"]!);

        // Chaque pièce reçoit le nombre de pages qui explique celui de RIG v2.
        foreach (var d in demats)
        {
            var siennes = recues.Where(q => Equals(q["demat"], d["id"])).ToList();
            var pages = siennes.ToDictionary(q => (int)q["id"]!, _ => 1);
            foreach (var a in actes.Where(a => pages.ContainsKey((int)a["piece"]!))) pages[(int)a["piece"]!] = Math.Max(1, Convert.ToInt32(a["pages"] ?? 2) - 1);
            void Repartir(IEnumerable<Dictionary<string, object?>> groupe, int total)
            {
                var g = groupe.Select(q => (int)q["id"]!).ToList();
                if (g.Count > 0) pages[g[^1]] = Math.Max(1, total - g.Take(g.Count - 1).Sum(i => pages[i]));
            }
            if (liasse)
            {
                int Nb(object? passage, string c) => passage is int i && passages.TryGetValue(i, out var l) ? Convert.ToInt32(l[c] ?? 0) : 0;
                var deux = siennes.Where(q => (string?)q["categorie"] == "1-LIASSE2").ToList();
                if (!siennes.Any(q => (string?)q["categorie"] == "1-LIASSE1" && Convert.ToInt32(q["ordre"] ?? 0) == 1) && deux.FirstOrDefault(q => Convert.ToInt32(q["ordre"] ?? 0) == 1) is { } un)
                { pages[(int)un["id"]!] = Math.Max(1, Nb(d["passage"], "l1")); deux.Remove(un); deux.Insert(0, un); }
                Repartir(siennes.Where(q => (string?)q["categorie"] == "1-LIASSE1"), Nb(d["passage"], "l1"));
                if (deux.Count != 1 || Nb(d["passage"], "l1") == 0) Repartir(deux, Nb(d["passage"], "l2") - 1);
                Repartir(siennes.Where(q => (string?)q["categorie"] == "1-LIASSEBE"), Nb(d["passage2"] ?? d["passage"], "l2") - 1);
                Repartir(siennes.Where(q => (string?)q["categorie"] == "3-JUSTIF"), Nb(d["passage"], "pj"));
            }
            else Repartir(siennes.Where(q => !actes.Any(a => Equals(a["piece"], q["id"]))), Convert.ToInt32(d["pages"] ?? 0));
            var dossier = Directory.CreateDirectory(Path.Combine(pieces, Greffe, liasse ? InpiFormalites.Code : DematActes.Code, ((int)d["id"]!).ToString("D10", CultureInfo.InvariantCulture))).FullName;
            foreach (var q in siennes) File.WriteAllBytes(Path.Combine(dossier, ((string)q["nom"]!).Trim()), Blanc(pages[(int)q["id"]!], (int)q["id"]!));
        }
        var titre = liasse ? "liasses" : "dépôts d'actes";
        // Une pièce déjà en GED (DMCOPJ_GUID_GED_RIG) se lit là, son fichier retiré.
        if (actes.FirstOrDefault(a => recues.Any(q => Equals(q["id"], a["piece"]))) is { } enGed)
        {
            var q = recues.First(q => Equals(q["id"], enGed["piece"]));
            var fichier = Path.Combine(pieces, Greffe, liasse ? InpiFormalites.Code : DematActes.Code, ((int)q["demat"]!).ToString("D10", CultureInfo.InvariantCulture), ((string)q["nom"]!).Trim());
            await Jouer(cn, "INSERT INTO v2.GED_RIG (GDRG_NUM_DOCUMENT, GDRG_NOM_FICHIER, GDRG_EXTENSION, GDRG_FICHIER) VALUES ('0A1B2C3D-0000-4000-8000-00000000ACED', 'piece.pdf', 'pdf', @f); UPDATE v2.DEMAT_CREFO_PJ SET DMCOPJ_GUID_GED_RIG = '0A1B2C3D-0000-4000-8000-00000000ACED' WHERE DMCOPJ_ID_DMCOPJ = @i",
                ("@f", RigV3.Serveur.Socle.Ged.GedGreffe.Archive("piece.pdf", File.ReadAllBytes(fichier))), ("@i", q["id"]));
            File.Delete(fichier);
        }
        var dus = (await ArchivageDepotsRecus.AArchiverAsync(bg, nature, default)).Count;
        var erreurs = await Archiver(bg, nature, pieces);
        foreach (var e in erreurs.Take(6)) Console.WriteLine("    " + e);
        exiger(dus == demats.Count && erreurs.Count == 0, $"{titre} : {dus}/{demats.Count} dus, {dus - erreurs.Count} rangés");

        var lus = await ActesRangesAsync(bg, cn);
        var ecarts = new List<string>();
        foreach (var a in actes)
            if (!lus.TryGetValue((int)a["id"]!, out var v)) { if (Equals(a["fait"], 1)) ecarts.Add($"acte {a["id"]} {a["type"]} : rangé par RIG v2 seulement"); }
            else if (v.Pages != Convert.ToInt32(a["pages"] ?? 0) || v.Garde != (bool)a["garde"]! || v.Ged != (string?)a["ged"] || v.Marque != (int)a["piece"]! % 2000 || !v.Drapeaux)
                ecarts.Add($"acte {a["id"]} {a["type"]} : {a["pages"]} pages, garde {a["garde"]}, {a["ged"]}, pièce {(int)a["piece"]! % 2000} -> {v}");
        Ecarts($"{titre}, {demats.Count} dépôts, les actes et leur document", actes.Count, ecarts, exiger);
        if (liasse)
        {
            var v3 = (await Lignes(cn, $"{Passages} v2.PASSAGE_CFE")).ToDictionary(l => (int)l["id"]!);
            static string Dit(Dictionary<string, object?> l) => $"feuillet 1 {l["g1"]}/{l["l1"]}, liasse {l["g2"]}/{l["l2"]}, justificatifs {l["g3"]}/{l["pj"]}, état {l["etat"]}";
            Ecarts("liasses, les documents du passage", passages.Count, [.. passages.Where(l => Dit(l.Value) != Dit(v3[l.Key])).Select(l => $"passage {l.Key} : {Dit(l.Value)} -> {Dit(v3[l.Key])}")], exiger);
        }
        else
        {
            var depots = (await Lignes(cn, "SELECT Id, NombrePages FROM rcs.Depot")).ToDictionary(l => (int)l["Id"]!);
            Ecarts("dépôts d'actes, les pièces sans acte", demats.Count, [.. demats.Where(d => Convert.ToInt32(d["pages"] ?? 0) != Convert.ToInt32(depots[(int)d["depot"]!]["NombrePages"] ?? 0))
                .Select(d => $"dépôt {d["depot"]} : {d["pages"]} pages -> {depots[(int)d["depot"]!]["NombrePages"]}")], exiger);
        }
        var avant = await Combien(cn, "v2.GED_RIG");
        erreurs = await Archiver(bg, nature, pieces);
        exiger(erreurs.Count == 0 && await Combien(cn, "v2.GED_RIG") == avant, $"{titre}, rejoués : aucun doublon ({avant} documents)");
    }

    /// <summary>Les notifications des autres greffes (GED_NOTIF) et leurs réponses (GED_NOTIF_CT) : 50 et 50 au hasard parmi celles que RIG v2 a archivées en 2026.</summary>
    private static async Task NotificationsArchiveesAsync(string cn, SqlConnection bg, string pieces, Action<bool, string> exiger)
    {
        void Poser(string dossier, int id, string nom, int pages, int marque)
            => File.WriteAllBytes(Path.Combine(Directory.CreateDirectory(Path.Combine(pieces, Greffe, dossier, id.ToString("D10", CultureInfo.InvariantCulture))).FullName, nom), Blanc(pages, marque));
        // Un passage repris ensuite à la main par un agent (PSSGC_IS_DEMAT = 0) ne dit plus ce que l'archivage a posé.
        var notifs = await Lignes(sourceRegent, $"""
            SELECT TOP (50) n.DMTNTF_ID_DMTNTF id, n.DMTNTF_ID_DMND demande, c.PSSGC_ID_PSSCF passage, c.PSSGC_VIDI_NB_PAGE_LIASSE bordereau, ISNULL(c.PSSGC_VIDI_NB_PAGE_PJ, 0) pj, c.PSSGC_IS_DEMAT demat,
                CASE WHEN c.PSSGC_VIDI_GUID_PJ IS NULL THEN 0 ELSE 1 END g FROM dbo.DEMAT_NOTIF n JOIN dbo.PASSAGE_CFE c ON c.PSSGC_ID_PSSCF = n.DMTNTF_ID_PSSCF
            WHERE n.DMTNTF_ARCHIVAGE_ETAT = '2' AND n.DMTNTF_DATE_ARCHIVAGE >= '20260101' AND c.PSSGC_IS_DEMAT = 1 ORDER BY HASHBYTES('MD5', CONCAT('{Graine}', n.DMTNTF_ID_DMTNTF))
            """);
        var ids = string.Join(",", notifs.Select(n => n["id"]));
        await RegistreAsync(cn, string.Join(",", notifs.Select(n => n["demande"])), true);
        await CopierLignes(sourceRegent, cn, "dbo.DEMAT_NOTIF", $"DMTNTF_ID_DMTNTF IN ({ids})", "v2.DEMAT_NOTIF");
        await CopierLignes(sourceRegent, cn, "dbo.DEMAT_NOTIF_FICHIERS", $"DTNFIC_ID_DMTNTF IN ({ids})", "v2.DEMAT_NOTIF_FICHIERS");
        // Comme à la réception par la V3 : ni état d'archivage ni passage.
        await Jouer(cn, "UPDATE v2.DEMAT_NOTIF SET DMTNTF_ARCHIVAGE_ETAT = NULL, DMTNTF_DATE_ARCHIVAGE = NULL, DMTNTF_ID_PSSCF = NULL, DMTNTF_ETAT_TRAITEMENT = '1'; UPDATE v2.PASSAGE_CFE SET PSSGC_IS_DEMAT = NULL");
        var fichiers = await Lignes(cn, "SELECT DTNFIC_ID_DMTNTF id, RTRIM(DTNFIC_NOM_FICHIER) nom, ROW_NUMBER() OVER (PARTITION BY DTNFIC_ID_DMTNTF ORDER BY DTNFIC_TYPE_DOCUMENT DESC, DTNFIC_ID_DTNFIC) rang, COUNT(*) OVER (PARTITION BY DTNFIC_ID_DMTNTF) nb FROM v2.DEMAT_NOTIF_FICHIERS");
        foreach (var f in fichiers)
        {
            var (rang, nb) = (Convert.ToInt32(f["rang"]), Convert.ToInt32(f["nb"]));
            Poser(NotificationsGreffes.Reception, (int)f["id"]!, (string)f["nom"]!, rang < nb ? 1 : Math.Max(1, Convert.ToInt32(notifs.First(n => Equals(n["id"], f["id"]))["pj"]) - nb + 1), rang);
        }
        await Jouer(cn, $"UPDATE v2.DEMANDE SET DMND_ETAT_DEMANDE = 'Q' WHERE DMND_ID_DMND = {notifs[0]["demande"]}");
        var erreurs = await Archiver(bg, ArchivageDepotsRecus.Notifications, pieces);
        exiger(erreurs.Count == 0 && await Combien(cn, "v2.DEMAT_NOTIF WHERE DMTNTF_ARCHIVAGE_ETAT IS NULL") == 1, $"notifications : celle dont la demande n'est pas validée attend ({string.Join(" | ", erreurs.Take(3))})");
        await Jouer(cn, $"UPDATE v2.DEMANDE SET DMND_ETAT_DEMANDE = 'V' WHERE DMND_ID_DMND = {notifs[0]["demande"]}");
        erreurs = await Archiver(bg, ArchivageDepotsRecus.Notifications, pieces);
        var v3 = (await Lignes(cn, """
            SELECT n.DMTNTF_ID_DMTNTF id, c.PSSGC_ID_PSSCF passage, c.PSSGC_VIDI_NB_PAGE_LIASSE bordereau, ISNULL(c.PSSGC_VIDI_NB_PAGE_PJ, 0) pj, c.PSSGC_IS_DEMAT demat, CASE WHEN g.GDRG_ID_GED_RIG IS NULL THEN 0 ELSE 1 END g
            FROM v2.DEMAT_NOTIF n JOIN v2.PASSAGE_CFE c ON c.PSSGC_ID_PSSCF = n.DMTNTF_ID_PSSCF LEFT JOIN v2.GED_RIG g ON g.GDRG_GUID_VIDIGED = TRY_CONVERT(uniqueidentifier, c.PSSGC_VIDI_GUID_PJ)
            WHERE n.DMTNTF_ARCHIVAGE_ETAT = '2' AND n.DMTNTF_ETAT_TRAITEMENT = '2'
            """)).ToDictionary(l => (int)l["id"]!);
        static string Dit(Dictionary<string, object?>? l) => l is null ? "rien" : $"passage {l["passage"]}, bordereau {l["bordereau"]}, pièces {l["g"]}/{l["pj"]}, {l["demat"]}";
        Ecarts("notifications reçues, les documents du passage", notifs.Count, [.. notifs.Where(n => Dit(n) != Dit(v3.GetValueOrDefault((int)n["id"]!))).Select(n => $"notification {n["id"]} : {Dit(n)} -> {Dit(v3.GetValueOrDefault((int)n["id"]!))}")], exiger);
        var avant = await Combien(cn, "v2.GED_RIG");
        exiger((await Archiver(bg, ArchivageDepotsRecus.Notifications, pieces)).Count == 0 && await Combien(cn, "v2.GED_RIG") == avant, $"notifications, rejouées : aucun doublon ({avant} documents)");

        // L'annexe porte la date de l'archivage de sa réponse, à la minute près.
        var reponses = await Lignes(sourceRegent, $"""
            SELECT TOP (50) n.DMTCT_ID_DMTCT id, n.DMTCT_ID_PSSCF passage, (SELECT TOP (1) a.ACTRC_ID_ACTRC FROM dbo.ACTION_RCS a WHERE a.ACTRC_ID_PSSCF = n.DMTCT_ID_PSSCF ORDER BY 1) action, RTRIM(x.PSSDT_LIBELLE_PIECE) libelle,
                x.PSSDT_VIDI_NB_PAGE pages, RTRIM(x.PSSDT_VIDI_EXTENTION) ext, x.PSSDT_IS_DEMAT demat FROM dbo.DEMAT_NOTIF_CT n
            CROSS APPLY (SELECT TOP (1) * FROM dbo.PASSAGE_CFE_GED_ANNEXES p WHERE p.PSSDT_ID_PSSCF = n.DMTCT_ID_PSSCF ORDER BY ABS(DATEDIFF(second, p.PSSDT_VIDI_DATE_ARCHIVAGE, n.DMTCT_DATE_ARCHIVAGE))) x
            WHERE n.DMTCT_ARCHIVAGE_ETAT = '2' AND n.DMTCT_DATE_ARCHIVAGE >= '20260101' ORDER BY HASHBYTES('MD5', CONCAT('{Graine}', n.DMTCT_ID_DMTCT))
            """);
        ids = string.Join(",", reponses.Select(n => n["id"]));
        await RegistreAsync(cn, "0", true);
        var actions = ModeleNeuf.DeV2("ACTION_RCS")!;
        await VerserAsync(cn, actions.Cible, $"SELECT * FROM ({actions.SourceV2}) s WHERE s.Id IN ({string.Join(",", reponses.Select(x => x["action"]).Distinct())})");
        await CopierLignes(sourceRegent, cn, "dbo.DEMAT_NOTIF_CT", $"DMTCT_ID_DMTCT IN ({ids})", "v2.DEMAT_NOTIF_CT");
        await CopierLignes(sourceRegent, cn, "dbo.DEMAT_NOTIF_CT_FICHIERS", $"DTCTFIC_ID_DMTCT IN ({ids})", "v2.DEMAT_NOTIF_CT_FICHIERS");
        await Jouer(cn, "UPDATE v2.DEMAT_NOTIF_CT SET DMTCT_ARCHIVAGE_ETAT = '1', DMTCT_DATE_ARCHIVAGE = NULL");
        foreach (var f in await Lignes(cn, "SELECT DTCTFIC_ID_DMTCT id, RTRIM(DTCTFIC_NOM_FICHIER) nom, ROW_NUMBER() OVER (PARTITION BY DTCTFIC_ID_DMTCT ORDER BY DTCTFIC_TYPE_DOCUMENT, DTCTFIC_ID_DTCTFIC) rang, COUNT(*) OVER (PARTITION BY DTCTFIC_ID_DMTCT) nb FROM v2.DEMAT_NOTIF_CT_FICHIERS"))
        {
            var (rang, nb) = (Convert.ToInt32(f["rang"]), Convert.ToInt32(f["nb"]));
            Poser(NotificationsReponses.PiecesRcs, (int)f["id"]!, (string)f["nom"]!, rang < nb ? 1 : Math.Max(1, Convert.ToInt32(reponses.First(n => Equals(n["id"], f["id"]))["pages"]) - nb + 1), rang);
        }
        erreurs = await Archiver(bg, ArchivageDepotsRecus.ReponsesNotifications, pieces);
        exiger(erreurs.Count == 0, $"réponses aux notifications : {reponses.Count} rangées ({string.Join(" | ", erreurs.Take(3))})");
        static string Annexe(Dictionary<string, object?> l) => $"{l["passage"]} « {l["libelle"]} » {l["pages"]} pages {l["ext"]} {l["demat"]}";
        var restantes = (await Lignes(cn, "SELECT x.PSSDT_ID_PSSCF passage, RTRIM(x.PSSDT_LIBELLE_PIECE) libelle, x.PSSDT_VIDI_NB_PAGE pages, RTRIM(x.PSSDT_VIDI_EXTENTION) ext, x.PSSDT_IS_DEMAT demat FROM v2.PASSAGE_CFE_GED_ANNEXES x JOIN v2.GED_RIG g ON g.GDRG_GUID_VIDIGED = x.PSSDT_VIDI_GUID"))
            .Select(Annexe).ToList();
        Ecarts("réponses aux notifications, l'annexe du passage", reponses.Count, [.. reponses.Select(Annexe).Where(a => !restantes.Remove(a)).Select(a => $"{a} : pas dans la V3"), .. restantes.Select(a => $"{a} : V3 seulement")], exiger);
        avant = await Combien(cn, "v2.PASSAGE_CFE_GED_ANNEXES");
        exiger((await Archiver(bg, ArchivageDepotsRecus.ReponsesNotifications, pieces)).Count == 0 && await Combien(cn, "v2.PASSAGE_CFE_GED_ANNEXES") == avant, $"réponses, rejouées : aucun doublon ({avant} annexes)");
    }

    /// <summary>La purge hebdomadaire : seuls les dossiers vides, refusés depuis assez longtemps ou terminés partent.</summary>
    private static async Task PurgeAsync(string cn, SqlConnection bg, string pieces, Action<bool, string> exiger)
    {
        await RegistreAsync(cn, "0", true);
        var racine = Path.Combine(pieces, "purge");
        async Task Cas(int id, string etat, int mois)
        {
            await Jouer(cn, $"INSERT INTO v2.DEMAT_DCA (DMTDCA_ID_DMTDCA, DMTDCA_ID_DMND) VALUES ({id}, {id}); INSERT INTO v2.DEMANDE (DMND_ID_DMND, DMND_ETAT_DEMANDE, DMND_DATE_MODIFICATION) VALUES ({id}, '{etat}', @d)", ("@d", LeArchivage.AddMonths(-mois)));
            File.WriteAllText(Path.Combine(Directory.CreateDirectory(Path.Combine(racine, Greffe, id.ToString("D10", CultureInfo.InvariantCulture))).FullName, "a.pdf"), "x");
        }
        await Cas(1, "O", 7); await Cas(2, "O", 5); await Cas(3, "T", 4); await Cas(4, "V", 40); await Cas(5, "Q", 40);
        File.WriteAllText(Path.Combine(Directory.CreateDirectory(Path.Combine(racine, Greffe, "0000000009")).FullName, "sans-depot.pdf"), "x");
        Directory.SetLastWriteTime(Directory.CreateDirectory(Path.Combine(racine, Greffe, DematActes.Code, "0000000010")).FullName, LeArchivage.AddDays(-3));
        var erreurs = await ArchivageDepotsRecus.PurgerAsync(bg, Greffe, racine, LeArchivage, default);
        var restent = string.Join(",", Directory.EnumerateDirectories(Path.Combine(racine, Greffe)).Concat(Directory.EnumerateDirectories(Path.Combine(racine, Greffe, DematActes.Code))).Select(Path.GetFileName).Order());
        exiger(erreurs.Count == 0 && restent == $"0000000002,0000000004,0000000005,0000000009,{DematActes.Code}", $"purge : refus de 7 mois, terminé de 4 mois et vide effacés ; refus récent, validé, en cours et sans dépôt gardés ({restent})");
    }

    private static async Task BordereauxArchivesAsync(string cn, SqlConnection bg, string pieces, Action<bool, string> exiger)
    {
        var tires = await Lignes(sourceRegent, """
            SELECT TOP (30) f.FMEDT_ID_FMEDT id, f.FMEDT_ID_INSCR inscription, f.FMEDT_VIDI_NB_PAGE pages, m.IMINS_ID_IMINS masse, (SELECT MAX(DMNED_ID_DMNED) FROM dbo.DEMANDE_EDITION WHERE DMNED_CODE_ENTITE_SOURCE = 'IM_INSCR'
                AND DMNED_VALEUR_ID_SOURCE = CONVERT(varchar(12), m.IMINS_ID_IMINS) AND DMNED_CODE_MAQUETTE LIKE 'IM[_]BORD[_]INS%') edition
            FROM dbo.FORMALITE_ENDETTEMENT f JOIN dbo.EDI_IM_INSCRIPTION m ON m.IMINS_ID_INSCR = f.FMEDT_ID_INSCR WHERE f.FMEDT_VIDI_SOURCE = 'EdiArchivageGedDemat' AND f.FMEDT_VIDI_DATE_ARCHIVAGE >= '20260101'
            ORDER BY HASHBYTES('MD5', CONCAT('x', f.FMEDT_ID_FMEDT))
            """);
        await RegistreAsync(cn, "0", true);
        string Ids(string c) => string.Join(",", tires.Select(t => t[c]).OfType<int>().Append(0));
        await CopierLignes(sourceRegent, cn, "dbo.FORMALITE_ENDETTEMENT", $"FMEDT_ID_FMEDT IN ({Ids("id")})", "v2.FORMALITE_ENDETTEMENT");
        await CopierLignes(sourceRegent, cn, "dbo.EDI_IM_INSCRIPTION", $"IMINS_ID_IMINS IN ({Ids("masse")})", "v2.EDI_IM_INSCRIPTION");
        await CopierLignes(sourceRegent, cn, "dbo.DEMANDE_EDITION", $"DMNED_ID_DMNED IN ({Ids("edition")})", "v2.DEMANDE_EDITION");
        await VerserAsync(cn, "rec.Inscription", $"SELECT INEDT_ID_INSCR Id, INEDT_NUM_INSCRIPTION NumeroInscription, RTRIM(INEDT_TYPE_INSCRIPTION) TypeInscription, INEDT_DATE_INSCRIPTION DateInscription, INEDT_ID_CNEND IdCreance, INEDT_PAR_TRANSFERT ParTransfert, INEDT_RENOUVELABLE Renouvelable, INEDT_ETAT_INFO EtatInfo, ISNULL(INEDT_DATE_DIFFUSION, INEDT_DATE_INSCRIPTION) DateDiffusion FROM dbo.INSCRIPTION WHERE INEDT_ID_INSCR IN ({Ids("inscription")})");
        await Jouer(cn, "UPDATE v2.FORMALITE_ENDETTEMENT SET FMEDT_VIDI_ARCHIVAGE_ETAT = '1', FMEDT_VIDI_GUID = NULL, FMEDT_VIDI_NB_PAGE = NULL, FMEDT_VIDI_DATE_ARCHIVAGE = NULL, FMEDT_VIDI_SOURCE = NULL, FMEDT_VIDI_EXTENSION = NULL; UPDATE v2.DEMANDE_EDITION SET DMNED_NUM_DOCUMENT_EDITION = CONCAT('BORD-', DMNED_ID_DMNED)");
        foreach (var t in tires)
            await Jouer(cn, "INSERT INTO v2.GED_RIG (GDRG_NUM_DOCUMENT, GDRG_NOM_FICHIER, GDRG_EXTENSION, GDRG_FICHIER) VALUES (@n, 'b.pdf', 'pdf', @f)", ("@n", $"BORD-{t["edition"]}"),
                ("@f", RigV3.Serveur.Socle.Ged.GedGreffe.Archive("b.pdf", Blanc(Math.Max(1, Convert.ToInt32(t["pages"]) - 1), 7))));
        // Un bordereau pas encore produit attend.
        await Jouer(cn, $"UPDATE v2.DEMANDE_EDITION SET DMNED_NUM_DOCUMENT_EDITION = NULL WHERE DMNED_ID_DMNED = {tires[0]["edition"]}");
        var erreurs = await Archiver(bg, ArchivageDepotsRecus.Bordereaux, pieces);
        exiger(erreurs.Count == 0 && await Combien(cn, "v2.FORMALITE_ENDETTEMENT WHERE FMEDT_VIDI_ARCHIVAGE_ETAT = '1'") == 1, $"bordereaux : celui que le moteur n'a pas encore produit attend ({string.Join(" | ", erreurs.Take(3))})");
        await Jouer(cn, $"UPDATE v2.DEMANDE_EDITION SET DMNED_NUM_DOCUMENT_EDITION = 'BORD-{tires[0]["edition"]}' WHERE DMNED_ID_DMNED = {tires[0]["edition"]}");
        erreurs = await Archiver(bg, ArchivageDepotsRecus.Bordereaux, pieces);
        var v3 = (await Lignes(cn, "SELECT f.FMEDT_ID_FMEDT id, f.FMEDT_VIDI_NB_PAGE pages, RTRIM(f.FMEDT_VIDI_SOURCE) source, RTRIM(f.FMEDT_VIDI_EXTENSION) ext, f.FMEDT_VIDI_ARCHIVAGE_ETAT etat FROM v2.FORMALITE_ENDETTEMENT f JOIN v2.GED_RIG g ON g.GDRG_GUID_VIDIGED = TRY_CONVERT(uniqueidentifier, f.FMEDT_VIDI_GUID)"))
            .ToDictionary(l => (int)l["id"]!, l => $"{l["pages"]} {l["source"]} {l["ext"]} {Convert.ToString(l["etat"])?.Trim()}");
        Ecarts("bordereaux d'inscription", tires.Count, [.. tires.Where(t => v3.GetValueOrDefault((int)t["id"]!) != $"{t["pages"]} EdiArchivageGedDemat .PDF 2").Select(t => $"formalité {t["id"]} : {t["pages"]} pages -> {v3.GetValueOrDefault((int)t["id"]!)}")], exiger);
    }
}
