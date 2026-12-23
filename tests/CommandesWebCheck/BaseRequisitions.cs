using System.IO;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Numerotation.Compteur;
using RigV3.Serveur.Socle.Comptes;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;

// ============================================================ 13. LES RÉQUISITIONS COMPARÉES À RIG v2 (LPLURI, lot 1 du plan-9ec7f16d, 22/12/2026)
// Chaque commande réelle de Temoins/requisitions-v2.txt (une par forme de document commandée dans RIG_DEV depuis 2025) est rejouée par le vrai
// écrivain (EcritureRequisitions.JouerAsync) à la date du témoin, sur la base V3 de la copie de dev, dans une transaction TOUJOURS ANNULÉE ; ses
// lignes, relues par la même requête, doivent être celles de RIG v2 : COMMANDE, articles et prix, montants de la facture, lignes d'édition, demandes
// d'édition, état commandé, demandes. La copie n'a qu'une partie des articles : Temoins/requisitions-tarifs.json (RIG_DEV) la complète, dans la même
// transaction. Sans copie de dev : une NOTE, rien n'est prouvé.
internal static class BancRequisitions
{
    private static SqlConnection _cn = null!;
    private static SqlTransaction _tx = null!;

    /// <summary>La base V3 de la copie de dev (donnees-dev.ps1) et un agent qui a son utilisateur RIG v2 ; null sans copie.</summary>
    internal static async Task<(SqlConnection Base, Appelant Agent, string Greffe)?> OuvrirAsync()
    {
        var fichier = Environment.GetEnvironmentVariable("RIGV3_DONNEES_DEV")
                      ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RigV3", "donnees-dev.json");
        if (!File.Exists(fichier)) return null;
        var jeu = JsonDocument.Parse(File.ReadAllText(fichier)).RootElement;
        string T(string nom) => jeu.GetProperty(nom).GetString()!;
        var cn = new SqlConnection(new SqlConnectionStringBuilder
        {
            DataSource = T("serveur"), InitialCatalog = T("baseV3"), UserID = "sa", Password = Environment.GetEnvironmentVariable("RIGV3_SQL_MDP") ?? "RigV3_dev_2026!",
            TrustServerCertificate = true, ConnectTimeout = 5,
        }.ConnectionString);
        try { await cn.OpenAsync(); }
        catch (SqlException) { return null; }
        await using var cmd = new SqlCommand("""
            SELECT TOP (1) c.Id, c.CompteWindows FROM soc.Compte AS c JOIN soc.Droit AS d ON d.IdCompte = c.Id AND d.Fonction = 'REQUI'
            WHERE c.IdV2 IS NOT NULL AND c.Desactive = 0 AND c.CodeGreffe = @g
              AND NOT EXISTS (SELECT 1 FROM soc.Droit AS x WHERE x.IdCompte = c.Id AND x.Fonction = 'PROC_COMMANDES_WEB') ORDER BY c.Id
            """, cn);
        cmd.Parameters.AddWithValue("@g", T("greffe"));
        await using var r = await cmd.ExecuteReaderAsync();
        if (!await r.ReadAsync()) return null;
        return (cn, new Appelant(r.GetInt32(0), r.GetString(1), "BANC REQUI", false, false, false), T("greffe"));
    }

    private static async Task<List<object[]>> LireAsync(string sql, params (string, object?)[] p)
    {
        await using var cmd = new SqlCommand(sql, _cn, _tx) { CommandTimeout = 120 };
        foreach (var (nom, valeur) in p) cmd.Parameters.AddWithValue(nom, valeur ?? DBNull.Value);
        await using var r = await cmd.ExecuteReaderAsync();
        var lignes = new List<object[]>();
        while (await r.ReadAsync()) { var v = new object[r.FieldCount]; r.GetValues(v); lignes.Add(v); }
        return lignes;
    }

    /// <summary>Ce que la commande a écrit, au format des témoins (l'export de Temoins/requisitions-v2.txt).</summary>
    private const string Export = """
        DECLARE @d int = (SELECT DMND_ID_DMND FROM v2.DEMANDE WHERE DMND_NUM_DEMANDE = @n), @a int = (SELECT DMND_ID_AFFRE FROM v2.DEMANDE WHERE DMND_NUM_DEMANDE = @n);
        SELECT l FROM (
        SELECT 1 o, CAST(CMMDE_ID_CMMDE AS bigint) i, CONCAT('CMD ', CMMDE_TYPE, ' ', CMMDE_QTE, ' ', CMMDE_GUICHET) l FROM v2.COMMANDE WHERE CMMDE_ID_DMND = @d
        UNION ALL SELECT 2, ARTUT_ID_ARTUT, CONCAT('ART ', ARTUT_CODE_ARTICLE, ' ', ARTUT_QUANTITE, ' ', CAST(ARTUT_PRIX_UHT AS decimal(9,2)), ' ', CAST(ARTUT_MONTANT_TTC AS decimal(9,2)), ' ', IIF(ARTUT_ID_TITRE_LIE IS NULL, 0, 1)) FROM v2.ARTICLE_UTILISE WHERE ARTUT_NUM_DEMANDE = @n
        UNION ALL SELECT 3, 0, CONCAT('FAC ', CAST(FACTU_MONTANT_TTC AS decimal(9,2)), ' ', CAST(FACTU_MONTANT_TVA AS decimal(9,2)), ' F') FROM v2.FACTURE WHERE FACTU_NUM_DEMANDE = @n
        UNION ALL SELECT 4, IIF(DMND_CODE_PROSS = 'REQUI', 0, 1) * CAST(100000000 AS bigint) + LGEDT_ID_LGEDT, CONCAT('LIG ', DMND_CODE_PROSS, ' ', LGEDT_CODE_MODELE_DOC, ' ', LGEDT_NUM_ORDRE, ' ', LGEDT_NOMBRE, ' ', LGEDT_IMP_BAC, ' ', LGEDT_SCEAU, ' ', LGEDT_RECTO_VERSO, ' ', IIF(LGEDT_ID_INFDS IS NULL, 0, 1)) FROM v2.LIGNE_EDITION JOIN v2.DEMANDE ON DMND_ID_DMND = LGEDT_ID_DMND WHERE DMND_ID_AFFRE = @a
        UNION ALL SELECT 5, 0, CONCAT('EDT ', DMND_CODE_PROSS, ' ', DMNED_CODE_MAQUETTE, ' ', DMNED_CODE_PROCESSUS, ' ', ISNULL(DMNED_CODE_ENTITE_SOURCE, '-'), ' ', DMNED_NOMBRE_EXEMPLAIRE, ' ', DMNED_TYPE_PAPIER, ' ', DMNED_TYPE_GENERATION, ' ', DMNED_RECTO_VERSO) FROM v2.DEMANDE_EDITION JOIN v2.DEMANDE ON DMND_ID_DMND = DMNED_ID_DMND WHERE DMND_ID_AFFRE = @a
        UNION ALL SELECT 6, CMDEND_ID_CMDEND, CONCAT('ETA ', CMDEND_TYPE_INS_CMND, ' ', CMDEND_ORIGINE, ' ', CMDEND_ETAT_TRAITEMENT) FROM v2.COMMANDE_ETAT_ENDETTEMENT JOIN v2.DEMANDE ON DMND_ID_DMND = CMDEND_ID_DMND WHERE DMND_ID_AFFRE = @a
        UNION ALL SELECT 7, DMND_ID_DMND, CONCAT('DEM ', DMND_CODE_PROSS, ' ', DMND_ETAT_DEMANDE, ' ', DMND_EN_COURS, ' ', IIF(DMND_ID_DSRCS IS NULL, 0, 1), IIF(DMND_ID_AUTRE IS NULL, 0, 1), IIF(DMND_ID_UTLST IS NULL, 0, 1), IIF(DMND_ID_ARRV IS NULL, 0, 1), ' ', (SELECT COUNT(*) FROM v2.EXPRIMER WHERE X_EXPRM_ID_DMND = DMND_ID_DMND)) FROM v2.DEMANDE WHERE DMND_ID_AFFRE = @a AND DMND_CODE_PROSS IN ('REQUI', 'LPLURI')
        ) t ORDER BY o, i, l
        """;

    private sealed record Temoin(string Numero, string[] Commandes, string Envoi, string? Prix, List<string> Lignes)
    {
        /// <summary>D26 082 01239 : le 82e jour de 2026.</summary>
        public DateTime Jour => new DateTime(2000 + int.Parse(Numero[1..3]), 1, 1, 10, 0, 0).AddDays(int.Parse(Numero[3..6]) - 1);
    }

    private static List<Temoin> Temoins(string dossier)
    {
        var lus = new List<Temoin>();
        foreach (var ligne in File.ReadLines(Path.Combine(dossier, "requisitions-v2.txt")).Where(l => l.Length > 0 && !l.StartsWith("//")))
            if (ligne.StartsWith("# "))
            {
                var p = ligne[2..].Split('|', StringSplitOptions.TrimEntries);
                lus.Add(new(p[0], p[1].Split('+', StringSplitOptions.TrimEntries), p[2], p.ElementAtOrDefault(3), []));
            }
            else lus[^1].Lignes.Add(ligne);
        return lus;
    }

    public static async Task JouerAsync(Action<bool, string> exiger, Action<string> note, string racine)
    {
        void Exiger(bool ok, string quoi) => exiger(ok, "réquisitions comparées à RIG v2 : " + quoi);
        if (await OuvrirAsync() is not { } ouverte)
        {
            note("réquisitions comparées à RIG v2 : pas de copie de dev joignable (.\\donnees-dev.ps1), rien n'est prouvé ici");
            return;
        }
        await using var _ = ouverte.Base;
        _cn = ouverte.Base;
        var agent = ouverte.Agent;
        var temoins = Path.Combine(racine, "tests", "CommandesWebCheck", "Temoins");

        async Task<IssueGeste> Terminer(DateTime jour, Dictionary<string, string> valeurs)
            => await EcritureRequisitions.JouerAsync(new GesteEnCours(_cn, _tx, new GesteEcran(TypeGeste.Creer, [], valeurs), agent, jour, new DistributeurNumeros()), default);
        static string Cle(int n, string champ) => RoutesTerminerRequisitions.Cle(n, champ);

        // Les cibles et les clients de la copie : un dossier de société au siège connu, deux non-inscrits, un client à adresse postale, un à toque.
        async Task<int[]> Ids(string sql) => [.. (await LireAsync(sql)).Select(l => Convert.ToInt32(l[0]))];
        var dossiers = await Ids("""
            SELECT TOP (2) s.Id FROM rcs.Dossier AS s JOIN rcs.Identite AS e ON e.Id = s.IdIdentite
            WHERE s.TypeRcs NOT IN ('I1', 'I2', 'AC') AND s.DateRadiation IS NULL AND e.IdAdresse IS NOT NULL AND e.Denomination <> '' ORDER BY s.Id
            """);
        var nonInscrits = await Ids("""
            SELECT TOP (2) n.NINSC_ID_NINSC FROM v2.NON_INSCRIT AS n JOIN rcs.Identite AS e ON e.Id = n.NINSC_ID_RPRTR WHERE e.IdAdresse IS NOT NULL ORDER BY n.NINSC_ID_NINSC
            """);
        const string Client = """
            SELECT TOP (1) c.Id FROM rec.Client AS c JOIN rec.ClientAdresse AS ca ON ca.IdClient = c.Id AND ca.ParDefaut = 1 JOIN rcs.Adresse AS a ON a.Id = ca.IdAdresse
            WHERE c.EstComptePc = 0 AND a.CodePostal IS NOT NULL AND
            """;
        var postal = await Ids(Client + " ISNULL(a.TypeSpecial, '') = '' AND NOT EXISTS (SELECT 1 FROM rec.ClientAdresse AS t WHERE t.IdClient = c.Id AND t.TypeAdresse IN ('T', 'B')) ORDER BY c.Id");
        var toque = await Ids(Client + " ISNULL(a.TypeSpecial, '') <> '' ORDER BY c.Id");
        if (dossiers.Length < 2 || nonInscrits.Length < 2 || postal.Length == 0 || toque.Length == 0)
        {
            Exiger(false, $"la copie de dev n'a pas les cibles attendues ({dossiers.Length} dossier(s), {nonInscrits.Length} non-inscrit(s), {postal.Length} client postal, {toque.Length} à toque)");
            return;
        }

        async Task Preparer()
        {
            await using var tarifs = new SqlCommand("""
                SET IDENTITY_INSERT v2.ARTICLE ON;
                INSERT INTO v2.ARTICLE (ARTCL_ID_ARTCL, ARTCL_CODE_ARTICLE_RIG, ARTCL_CODE_ARTICLE_GREFFE, ARTCL_LIBELLE, ARTCL_PRIX_UHT, ARTCL_TYPE_ARTICLE, ARTCL_DATE_APPLICATION,
                    ARTCL_STATUT, ARTCL_DATE_CREATION, ARTCL_ID_UTLST, ARTCL_ID_ARTGR, ARTCL_HUISSIER, ARTCL_REGROUPE_FACTURE)
                SELECT j.id, j.code, j.code, j.libelle, j.prix, j.type, j.date, j.statut, j.date, 0, j.groupe, 0, 0
                FROM OPENJSON(@json, '$.articles') WITH (id int, code varchar(30), libelle varchar(255), prix money, type varchar(10), date datetime, statut varchar(1), groupe int) AS j
                WHERE NOT EXISTS (SELECT 1 FROM v2.ARTICLE AS a WHERE a.ARTCL_ID_ARTCL = j.id);
                SET IDENTITY_INSERT v2.ARTICLE OFF;
                INSERT INTO v2.ARTICLE_COMPOSITION (X_ARTCP_ID_ARTCL_PERE, X_ARTCP_ID_ARTCL_FILS, X_ARTCP_QUANTITE, X_ARTCP_CLASSEMENT)
                SELECT j.pere, j.fils, j.quantite, j.classement FROM OPENJSON(@json, '$.compositions') WITH (pere int, fils int, quantite int, classement int) AS j
                WHERE NOT EXISTS (SELECT 1 FROM v2.ARTICLE_COMPOSITION AS c WHERE c.X_ARTCP_ID_ARTCL_PERE = j.pere AND c.X_ARTCP_ID_ARTCL_FILS = j.fils);
                SET IDENTITY_INSERT v2.ARTICLE_CORRESP ON;
                INSERT INTO v2.ARTICLE_CORRESP (ARTCO_ID_ARTCO, ARTCO_CODE_ARTICLE_BASE, ARTCO_CODE_ARTICLE_CORRESP, ARTCO_REGROUPEMENT, ARTCO_ID_ARCOP, ARTCO_DATE_DEBUT)
                SELECT j.id, j.base, j.corresp, j.regroupement, j.periode, '19000101'
                FROM OPENJSON(@json, '$.correspondances') WITH (id int, base varchar(30), corresp varchar(30), regroupement varchar(100), periode int) AS j
                WHERE NOT EXISTS (SELECT 1 FROM v2.ARTICLE_CORRESP AS c WHERE c.ARTCO_ID_ARTCO = j.id);
                SET IDENTITY_INSERT v2.ARTICLE_CORRESP OFF;
                """, _cn, _tx);
            tarifs.Parameters.AddWithValue("@json", File.ReadAllText(Path.Combine(temoins, "requisitions-tarifs.json")));
            await tarifs.ExecuteNonQueryAsync();
        }

        Dictionary<string, string> Valeurs(string[] commandes, string envoi)
        {
            var valeurs = new Dictionary<string, string>();
            for (var n = 1; n <= commandes.Length; n++)
            {
                var mots = commandes[n - 1].Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
                var nonInscrit = mots.Remove("NI");
                valeurs[Cle(n, nonInscrit ? RoutesTerminerRequisitions.NonInscrit : RoutesTerminerRequisitions.Dossier)] = (nonInscrit ? nonInscrits : dossiers)[n - 1].ToString();
                if (mots.Remove("TOUT")) mots.AddRange("SS PT PN PV PNOM CB L F W IN HF D PECN K U Q G SC JF NP SF SM SP WA".Split(' ').Select(c => c + "=1"));
                var cases = mots.Where(m => char.IsUpper(m[0]) && m.Split('=')[0] is var c && c.Length <= 4 && c is not ("Kbis" or "CNF" or "CNO2" or "CNO3" or "CNO4" or "CNO5" or "DAS" or "BEE" or "BEI")).ToList();
                foreach (var m in mots.Except(cases)) valeurs[Cle(n, m.Split('=')[0])] = m.Split('=')[1];
                if (cases.Count > 0) valeurs[Cle(n, RoutesTerminerRequisitions.Inscriptions)] = string.Join(";", cases);
            }
            var client = new ClientChoisiGuichet((envoi.Contains("Toque") ? toque : postal)[0]);
            var guichet = envoi.Contains("Guichet");
            valeurs[RoutesTerminerRequisitions.ChampGuichet] = guichet ? "1" : "0";
            valeurs[RoutesTerminerRequisitions.ChampClients] = JsonSerializer.Serialize(
                new ClientsGuichet(envoi == "Guichet" ? null : client, null, false, !envoi.Contains("Facture"), guichet), JsonSerializerOptions.Web);
            return valeurs;
        }

        foreach (var t in Temoins(temoins))
        {
            _tx = (SqlTransaction)await _cn.BeginTransactionAsync();
            try
            {
                await Preparer();
                if (t.Prix?.Split('=') is [var article, var prix])
                    await LireAsync("UPDATE v2.ARTICLE SET ARTCL_PRIX_UHT = CAST(@p AS money) WHERE ARTCL_CODE_ARTICLE_RIG = @a", ("@p", prix), ("@a", article));
                var issue = await Terminer(t.Jour, Valeurs(t.Commandes, t.Envoi));
                if (issue is not IssueGeste.Fait fait) { Exiger(false, $"{t.Numero} ({string.Join(" + ", t.Commandes)}, {t.Envoi}) refusée : {(issue as IssueGeste.Refus)?.Motif}"); continue; }
                var lues = (await LireAsync(Export, ("@n", fait.Ids[0]))).Select(l => (string)l[0]).ToList();
                var manque = t.Lignes.Except(lues).Concat(t.Lignes.GroupBy(x => x).Where(g => g.Count() != lues.Count(l => l == g.Key)).Select(g => $"{g.Key} x{g.Count()} (V3 : {lues.Count(l => l == g.Key)})")).Distinct().ToList();
                var trop = lues.Except(t.Lignes).ToList();
                Exiger(lues.SequenceEqual(t.Lignes), $"{t.Numero} ({string.Join(" + ", t.Commandes)}, {t.Envoi}) : {t.Lignes.Count} lignes de RIG v2, les mêmes par RIG v3, dans le même ordre"
                    + (lues.SequenceEqual(t.Lignes) ? "" : $" ; manque [{string.Join(" | ", manque)}], en trop [{string.Join(" | ", trop)}]"
                       + (manque.Count + trop.Count == 0 ? $", ordre V3 [{string.Join(" | ", lues)}]" : "")));
            }
            catch (Exception e) { Exiger(false, $"{t.Numero} : {e.Message}"); }
            finally { await _tx.RollbackAsync(); await _tx.DisposeAsync(); }
        }

        // LES REFUS, chacun à côté de son jumeau accepté ci-dessus ; rien n'est écrit : le nombre de demandes de la transaction ne bouge pas.
        async Task Refus(string quoi, string attendu, Action<Dictionary<string, string>> changer, string commande = "Kbis=1", string envoi = "Facture Guichet")
        {
            _tx = (SqlTransaction)await _cn.BeginTransactionAsync();
            try
            {
                await Preparer();
                var valeurs = Valeurs([commande], envoi);
                changer(valeurs);
                var issue = await Terminer(new DateTime(2026, 3, 23), valeurs);
                Exiger(issue is IssueGeste.Refus r && r.Motif.Contains(attendu), $"{quoi} : refusé, « {(issue as IssueGeste.Refus)?.Motif ?? (issue as IssueGeste.Fait)?.Message} »");
            }
            finally { await _tx.RollbackAsync(); await _tx.DisposeAsync(); }
        }
        void Clients(Dictionary<string, string> v, ClientsGuichet c) => v[RoutesTerminerRequisitions.ChampClients] = JsonSerializer.Serialize(c, JsonSerializerOptions.Web);
        await Refus("sans client ni « Non facturable »", EcritureRequisitions.SansClientFacture, v => Clients(v, new(null, null, false, false, true)));
        await Refus("sans client, ni guichet", EcritureRequisitions.SansClient, v => Clients(v, new(null, null, false, true, false)), envoi: "Envoi");
        await Refus("une commande vide", EcritureRequisitions.SansDocument(1), v => v[Cle(1, RoutesTerminerRequisitions.Kbis)] = "0");
        await Refus("aucune commande", EcritureRequisitions.SansCommande, v => v.Remove(Cle(1, RoutesTerminerRequisitions.Dossier)));
        await Refus("un Kbis de non-inscrit", "KBIS interdit", _ => { }, "NI Kbis=1");
        await Refus("une décision judiciaire", "décisions judiciaires", v => v[Cle(1, RoutesTerminerRequisitions.AutresDocuments)] = "1");
        await Refus("un type d'inscription inconnu", "« ZZ »", v => v[Cle(1, RoutesTerminerRequisitions.Inscriptions)] = "ZZ=1");
        await Refus("un dossier absent", "n'est pas dans la base", v => v[Cle(1, RoutesTerminerRequisitions.Dossier)] = "999999999");
    }
}
