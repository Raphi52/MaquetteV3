using System.Text.Json.Nodes;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using RigV3.Bancs;
using RigV3.Base;
using RigV3.Serveur;
using RigV3.Serveur.Socle.Echanges;
using RigV3.Serveur.Socle.Editions;

// DE VRAIES LETTRES TIREES AU HASARD, AVEC TOUTES LEURS PIECES (lot 3 du plan-30d57fd7, 24/12/2026) :
//   EchangesCheck.exe --lrar-circuit tirer - [graine] [par modele]             le tirage, a donner a « RigV3.Repetition demandes-a-soi --editions <ids> --fichier <jeu a soi> »
//   EchangesCheck.exe --lrar-circuit lettres <jeu.json> [graine] [par modele]  apres « preparer » sur ce jeu a soi (RIGV3_DONNEES_DEV)
// Les huit modeles les plus envoyes en recommande electronique depuis 2025, quatre lettres chacun, dans l'ordre d'une empreinte : au hasard, les memes a chaque appel. Leur demande
// ENTIERE redevient telle que la validation la laisse (lettre, piece numerisee, facture, autres destinataires), puis TOUTES passent ensemble : la numerotation, la fabrication et la mise
// sous pli du serveur. Chaque pli se compare a l'importeur de RIG v2 compile (OraclePlieuse) sur les memes lignes, et a ce que RIG v2 a ecrit en production : numero, pieces, ordre,
// adresse, mode, reference, feuille de garde, pages de chaque piece. Le texte se compare a part, mot a mot : « EditionsCheck --tirage=... --plieuse » (RIG_DEV n'a plus le document
// de la plupart de ces lettres). Les scans sont hors du poste (VidiGED) : des pages fictives, autant que l'index en compte.
internal static partial class BancLrar
{
    private static async Task<List<(string Modele, int Edition, int Demande, string Numero)>> TirerLettresAsync(string graine, int parModele) =>
        [.. (await Brutes(Dev("RIG_DEV"), """
            WITH lettres AS (
                SELECT DMNED_CODE_MAQUETTE m, DMNED_ID_DMNED id, DMNED_ID_DMND d, DMNED_NUM_LRAR n, COUNT(*) OVER (PARTITION BY DMNED_CODE_MAQUETTE) total,
                       ROW_NUMBER() OVER (PARTITION BY DMNED_CODE_MAQUETTE ORDER BY HASHBYTES('SHA2_256', CONCAT(CONVERT(varchar(100), @graine), DMNED_ID_DMNED))) rang
                FROM dbo.DEMANDE_EDITION WHERE DMNED_DATE_CREATION >= '20250101' AND DMNED_MODE_ENVOI = 64 AND DMNED_LOT LIKE 'AMI%' AND DMNED_IMPRESSION = 1
                  AND DMNED_TYPE_GENERATION = 'FUSION_RIG' AND DMNED_NUM_LRAR LIKE 'EDT%'),
            modeles AS (SELECT TOP (8) m FROM lettres GROUP BY m ORDER BY COUNT(*) DESC, m)
            SELECT l.m, l.id, l.d, l.n FROM lettres l JOIN modeles o ON o.m = l.m WHERE l.rang <= @n ORDER BY l.total DESC, l.rang
            """, ("@graine", graine), ("@n", parModele))).Select(l => (((string)l[0]!).Trim(), (int)l[1]!, (int)l[2]!, ((string)l[3]!).Trim()))];

    /// <summary>Les lignes de RIG_DEV absentes de la copie, colonnes communes, telles quelles.</summary>
    private static async Task CompleterAsync(string cn, string table, string cle, string filtre, string? vue = null)
    {
        var cible = vue ?? $"v2.[{table}]";
        if (vue is not null) await LiensDuJeu.DemandesDUnExtraitAsync(cn);
        await using var v3 = new SqlConnection(cn);
        await v3.OpenAsync();
        async Task<List<string>> Colonnes(SqlConnection c, string objet)
        {
            var l = new List<string>();
            await using var cmd = new SqlCommand("SELECT name FROM sys.columns WHERE object_id = OBJECT_ID(@t) AND is_computed = 0 AND system_type_id <> 189", c);
            cmd.Parameters.AddWithValue("@t", objet);
            await using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync()) l.Add(r.GetString(0));
            return l;
        }
        await using var v2 = new SqlConnection(Dev("RIG_DEV"));
        await v2.OpenAsync();
        var communes = (await Colonnes(v2, "dbo." + table)).Intersect(await Colonnes(v3, cible), StringComparer.OrdinalIgnoreCase).ToList();
        if (communes.Count == 0) { Console.WriteLine($"  note : {cible} n'existe plus dans la base V3, rien a completer"); return; }
        var liste = string.Join(", ", communes.Select(c => $"[{c}]"));
        await using (var cmd = new SqlCommand($"SELECT {liste} INTO #a FROM {cible} WHERE 1 = 0 UNION ALL SELECT {liste} FROM {cible} WHERE 1 = 0;", v3)) await cmd.ExecuteNonQueryAsync();
        await using (var lire = new SqlCommand($"SELECT {liste} FROM dbo.[{table}] WHERE {filtre}", v2) { CommandTimeout = 300 })
        await using (var r = await lire.ExecuteReaderAsync())
        {
            using var copie = new SqlBulkCopy(v3) { DestinationTableName = "#a", BulkCopyTimeout = 300 };
            foreach (var c in communes) copie.ColumnMappings.Add(c, c);
            await copie.WriteToServerAsync(r);
        }
        await using var poser = new SqlCommand($"""
            DECLARE @i bit = ISNULL((SELECT 1 FROM sys.identity_columns WHERE object_id = OBJECT_ID('v2.{table}')), 0);
            IF @i = 1 SET IDENTITY_INSERT {cible} ON;
            INSERT {cible} ({liste}) SELECT {liste} FROM #a a WHERE NOT EXISTS (SELECT 1 FROM {cible} t WHERE t.[{cle}] = a.[{cle}]);
            IF @i = 1 SET IDENTITY_INSERT {cible} OFF;
            """, v3) { CommandTimeout = 300 };
        await poser.ExecuteNonQueryAsync();
    }

    private static async Task<int> LettresAsync(string cn, JsonNode jeu, string graine, int parModele, bool suite)
    {
        string greffe = (string)jeu["greffe"]!, copie = (string)jeu["copie"]!;
        var tirees = await TirerLettresAsync(graine, parModele);
        var demandes = string.Join(",", tirees.Select(t => t.Demande).Distinct());
        // 1. Ce que RIG v2 a ecrit en production.
        static string Pieces(string a) => $"{a}DMNED_LOT LIKE 'AMI%' AND {a}DMNED_IMPRESSION = 1 AND {a}DMNED_ID_DMNED_REEDITEE IS NULL";
        var pieces = Pieces("");
        var production = (await Brutes(Dev("RIG_DEV"), $"""
            SELECT e.DMNED_NUM_LRAR, e.DMNED_ID_DMNED, e.DMNED_DESIGNATION_DESTINATAIRE, e.DMNED_BLOC_ADRESSE_DESTINATAIRE, e.DMNED_MODE_ENVOI, g.GDRG_NB_PAGE, x.VGIDX_NB_PAGES, e.DMNED_CODE_MAQUETTE
            FROM dbo.DEMANDE_EDITION e LEFT JOIN dbo.GED_RIG g ON g.GDRG_NUM_DOCUMENT = e.DMNED_NUM_DOCUMENT_EDITION
            LEFT JOIN dbo.VIDIGED_INDEX x ON e.DMNED_CODE_ENTITE_SOURCE = 'VIDIGED_INDEX' AND x.VGIDX_ID_VGIDX = TRY_CONVERT(int, e.DMNED_VALEUR_ID_SOURCE)
            WHERE e.DMNED_ID_DMND IN ({demandes}) AND {Pieces("e.")} AND e.DMNED_NUM_LRAR LIKE 'EDT%' ORDER BY e.DMNED_NUM_LRAR, e.DMNED_ID_DMNED
            """)).GroupBy(l => ((string)l[0]!).Trim()).ToDictionary(g => g.Key, g => g.ToList());
        var demandeDe = (await Brutes(Dev("RIG_DEV"), $"SELECT DMNED_ID_DMNED, DMNED_ID_DMND FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMND IN ({demandes})")).ToDictionary(l => (int)l[0]!, l => (int)l[1]!);
        // 2. La copie : ces demandes telles que leur validation les laisse, le reste de la file au repos.
        var annexes = $"SELECT TRY_CONVERT(int, DMNED_VALEUR_ID_SOURCE) FROM dbo.DEMANDE_EDITION WHERE DMNED_CODE_ENTITE_SOURCE = 'VIDIGED_INDEX' AND DMNED_ID_DMND IN ({demandes}) AND {pieces}";
        var facturees = $"SELECT CONVERT(xml, DMNED_PARAMETRE_GENERATION).value('(/PARAMETRES/@NUM_DEMANDE)[1]', 'varchar(40)') FROM dbo.DEMANDE_EDITION WHERE DMNED_CODE_MAQUETTE = 'FACT_3_IMP' AND DMNED_ID_DMND IN ({demandes}) AND {pieces}";
        var factures = $"SELECT FACTU_NUMERO_FACTURE FROM dbo.FACTURE WHERE FACTU_NUM_DEMANDE IN ({facturees})";
        var clients = $"SELECT FACTU_ID_CLIEN FROM dbo.FACTURE WHERE FACTU_NUM_DEMANDE IN ({facturees})";
        var lots = string.Join(',', (await Brutes(Dev("RIG_DEV"), $"SELECT DISTINCT RTRIM(DMNED_LOT) FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMND IN ({demandes}) AND {pieces}")).Select(l => (string)l[0]!));
        // « suite » : reprendre apres la fabrication d'un passage interrompu (une centaine de lettres par Word).
        if (!suite) await PoserAsync();
        else
            await Sql(cn, $"""
                UPDATE jeu.LettreSuivieV2 SET LRARI_ID_ENVELOPPE = NULL WHERE LRARI_ID_ENVELOPPE IN (SELECT IENV_ID_IMP_ENVELOPPE FROM dbo.IMP_ENVELOPPE);
                DELETE dbo.IMP_FICHIER; DELETE dbo.IMP_ENVELOPPE;
                IF NOT EXISTS (SELECT 1 FROM jeu.GroupeImpressionV2 WHERE GPIMP_NUM_GROUPE = 'BANC-SUITE')
                    INSERT jeu.GroupeImpressionV2 (GPIMP_NUM_GROUPE, GPIMP_NOM_LOT, GPIMP_PHASE_TRAITEMENT) VALUES ('BANC-SUITE', 'AMIJUD', 'I');
                UPDATE jeu.DemandeEditionV2 SET DMNED_PHASE_TRAITEMENT = 'P', DMNED_NUM_GROUPE = 'BANC-SUITE' WHERE DMNED_ID_DMND IN ({demandes}) AND {pieces} AND DMNED_NUM_DOCUMENT_EDITION IS NOT NULL;
                """);
        // Les initiales des agents, comme la reprise du greffe les pose (Recopie/FichesV3.cs) : la base de dev est anterieure a leur colonne.
        await Sql(cn, $"UPDATE c SET Initiales = u.UTLST_INITIALES FROM soc.Compte c JOIN [{copie}].dbo.UTILISATEUR u ON u.UTLST_ID_UTLST = c.IdV2");
        async Task PoserAsync()
        {
            await CompleterAsync(cn, "DEMANDE_EDITION", "DMNED_ID_DMNED", $"DMNED_ID_DMND IN ({demandes}) AND {pieces}");
            await CompleterAsync(cn, "VIDIGED_INDEX", "VGIDX_ID_VGIDX", $"VGIDX_ID_VGIDX IN ({annexes})");
            await CompleterAsync(cn, "DEMANDE", "DMND_ID_DMND", $"DMND_NUM_DEMANDE IN ({facturees})", "jeu.DemandeV2");
            await CompleterAsync(cn, "FACTURE", "FACTU_NUMERO_FACTURE", $"FACTU_NUM_DEMANDE IN ({facturees})");
            await CompleterAsync(cn, "ARTICLE_UTILISE", "ARTUT_ID_ARTUT", $"ARTUT_NUMERO_FACTURE IN ({factures})");
            await CompleterAsync(cn, "CLIENT", "CLIEN_ID_CLIEN", $"CLIEN_ID_CLIEN IN ({clients})");
            await CompleterAsync(cn, "CLIENT_ADRESSE", "CLIAD_ID_CLIAD", $"CLIAD_ID_CLIEN IN ({clients})");
            await Sql(cn, $"""
                DELETE dbo.IMP_FICHIER; DELETE dbo.IMP_ENVELOPPE;
                DELETE commun.RIG_PARAMETRE WHERE PARAM_NOM = 'MISE_SOUS_PLI2';
                INSERT commun.RIG_PARAMETRE (PARAM_NOM, PARAM_CODE_GREFFE, PARAM_VALEUR_STRING, PARAM_VALEUR_INT, PARAM_VALEUR_TEXT)
                SELECT 'MISE_SOUS_PLI2', @g, value, 2, 'BLOC_ADRESSE_DESTINATAIRE' FROM STRING_SPLIT(@lots, ',');
                UPDATE soc.Reglage SET Valeur = '0', AuteurModif = 'circuit LRAR', DateModif = SYSUTCDATETIME() WHERE Code LIKE 'DELAI[_]%';
                UPDATE jeu.DemandeEditionV2 SET DMNED_PHASE_TRAITEMENT = 'E' WHERE DMNED_LOT LIKE 'AMI%' AND DMNED_PHASE_TRAITEMENT <> 'E';
                UPDATE jeu.DemandeEditionV2 SET DMNED_PHASE_TRAITEMENT = 'C', DMNED_NUM_GROUPE = NULL, DMNED_NUM_LRAR = NULL, DMNED_AFF_AVANT_IMPRESSION = 0,
                    DMNED_NUM_DOCUMENT_EDITION = IIF(DMNED_CODE_ENTITE_SOURCE = 'VIDIGED_INDEX' AND DMNED_TYPE_GENERATION = 'EMISSION_SIMPLE', 'BANC-LIEN-' + CONVERT(varchar(12), DMNED_ID_DMNED), NULL)
                WHERE DMNED_ID_DMND IN ({demandes}) AND {pieces};
                DELETE jeu.LettreSuivieV2 WHERE LRARI_NUM_LRAR IN (SELECT value FROM STRING_SPLIT(@numeros, ','));
                -- Le lien que la signature pose entre la lettre et chacune de ses pieces : la lettre du meme destinataire qui la precede.
                DELETE rec.AnnexeOrdonnance;
                INSERT rec.AnnexeOrdonnance (IdNotification, IdEdition, Nature)
                SELECT Lettre, Id, Nature FROM (SELECT l.Lettre, a.DMNED_ID_DMNED AS Id, IIF(a.DMNED_CODE_MAQUETTE = 'FACT_3_IMP', 'Facture', 'Scan') AS Nature,
                        ROW_NUMBER() OVER (PARTITION BY l.Lettre, IIF(a.DMNED_CODE_MAQUETTE = 'FACT_3_IMP', 1, 0) ORDER BY a.DMNED_ID_DMNED) AS Rang
                    FROM jeu.DemandeEditionV2 a CROSS APPLY (SELECT MAX(n.DMNED_ID_DMNED) AS Lettre FROM jeu.DemandeEditionV2 n WHERE n.DMNED_ID_DMND = a.DMNED_ID_DMND AND n.DMNED_TYPE_GENERATION = 'FUSION_RIG'
                        AND n.DMNED_ID_DMNED < a.DMNED_ID_DMNED AND n.DMNED_BLOC_ADRESSE_DESTINATAIRE = a.DMNED_BLOC_ADRESSE_DESTINATAIRE AND {Pieces("n.")}) l
                    WHERE a.DMNED_ID_DMND IN ({demandes}) AND a.DMNED_TYPE_GENERATION <> 'FUSION_RIG' AND {Pieces("a.")} AND l.Lettre IS NOT NULL) x WHERE Rang = 1;
                IF OBJECT_ID('v2.UTILISATEUR') IS NULL EXEC('SELECT UTLST_ID_UTLST, UTLST_INITIALES INTO v2.UTILISATEUR FROM [{copie}].dbo.UTILISATEUR');
                """, ("@g", greffe), ("@lots", lots), ("@numeros", string.Join(',', production.Keys)));
            foreach (var s in await Brutes(cn, $"""
                SELECT e.DMNED_ID_DMNED, x.VGIDX_GUID_DOCUMENT, x.VGIDX_NB_PAGES FROM jeu.DemandeEditionV2 e JOIN v2.VIDIGED_INDEX x ON x.VGIDX_ID_VGIDX = TRY_CONVERT(int, e.DMNED_VALEUR_ID_SOURCE)
                WHERE e.DMNED_ID_DMND IN ({demandes}) AND e.DMNED_CODE_ENTITE_SOURCE = 'VIDIGED_INDEX' AND {Pieces("e.")}
                """))
            {
                using var scan = new PdfSharp.Pdf.PdfDocument();
                for (var i = 0; i < Math.Max(1, Convert.ToInt32(s[2] ?? 1)); i++) scan.AddPage();
                using var octets = new MemoryStream();
                scan.Save(octets, false);
                await Sql(cn, """
                    DELETE v2.GED_RIG WHERE GDRG_NUM_DOCUMENT IN (@lien, @scan);
                    INSERT v2.GED_RIG (GDRG_NUM_DOCUMENT, GDRG_EXTENSION, GDRG_NOM_FICHIER, GDRG_FICHIER_PDF, GDRG_DATE_FICHIER_PDF, GDRG_DATE_ARCHIVAGE, GDRG_BASE_VIDIGED, GDRG_LOGIN_NT_ARCHIVAGE, GDRG_VIDIGED_X, GDRG_GUID_VIDIGED)
                    VALUES (@lien, 'pdf', 'scan.pdf', NULL, NULL, '20260101', 'JUDICIAIRE', 'simulation', 0, @guid), (@scan, 'pdf', 'scan.pdf', @pdf, SYSDATETIME(), '20250101', 'JUDICIAIRE', 'simulation', 0, @guid);
                    """, ("@lien", $"BANC-LIEN-{s[0]}"), ("@scan", $"BANC-SCAN-{s[0]}"), ("@guid", s[1]), ("@pdf", octets.ToArray()));
            }
        }
        // 3. La preparation de la V3, l'importeur de RIG v2 sur les memes lignes, puis la mise sous pli de la V3.
        var maintenant = DateTime.Now;
        var depart = System.Diagnostics.Stopwatch.StartNew();
        await using var ouverte = new SqlConnection(cn);
        await ouverte.OpenAsync();
        var attente = await CourrierLrar.PreparerAsync(ouverte, greffe, maintenant, default);
        foreach (var a in attente) Console.WriteLine("  attente : " + a);
        Console.WriteLine($"  fabrication : {depart.Elapsed.TotalMinutes:0.0} min");
        TemoinPlieuse.SousNomsDuJeu = LiensDuJeu.SurLesVues;
        var v2 = lots.Split(',').SelectMany(l => TemoinPlieuse.Importer(ouverte, greffe, 2, l, "BLOC_ADRESSE_DESTINATAIRE")).GroupBy(p => p.Numero).ToDictionary(g => g.Key, g => g.ToList());
        var envoi = new EnvoiLrar(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { [EnvoiLrar.CleBase] = cn, [EnvoiLrar.CleGreffe] = greffe }).Build(), new BaseRig(cn), NullLogger<EnvoiLrar>.Instance);
        var bilan = await envoi.PasserAsync(maintenant, default);
        foreach (var a in bilan.Attente.Except(attente)) Console.WriteLine("  attente : " + a);
        var second = await envoi.PasserAsync(maintenant, default);
        var v3 = (await Brutes(cn, """
            SELECT l.LRARI_NUM_LRAR, f.IFIC_FICHIER_ID, IENV_BLOC_ADRESSE, IENV_TYPE_TIMBRE, IENV_CIP_TYPE_ENVOI, IENV_CIP_REF_CLIENT, IENV_AJOUTER_FEUILLE_DE_GARDE_ADRESSE, f.IFIC_NB_PAGE, e.DMNED_NUM_LRAR, e.DMNED_MODE_ENVOI
            FROM dbo.IMP_ENVELOPPE JOIN dbo.IMP_FICHIER f ON f.IFIC_ID_IMP_ENVELOPPE = IENV_ID_IMP_ENVELOPPE JOIN jeu.LettreSuivieV2 l ON l.LRARI_ID_ENVELOPPE = IENV_ID_IMP_ENVELOPPE
            JOIN jeu.DemandeEditionV2 e ON e.DMNED_ID_DMNED = f.IFIC_FICHIER_ID ORDER BY l.LRARI_NUM_LRAR, f.IFIC_NUM_ORDRE
            """)).GroupBy(l => ((string)l[0]!).Trim()).ToDictionary(g => g.Key, g => g.ToList());
        // 4. Pli par pli.
        int bonnes = 0, pagesLues = 0, pagesEgales = 0;
        List<string> Ecarts(string numero)
        {
            var e = new List<string>();
            var p = production[numero];
            if (!v3.TryGetValue(numero, out var n)) return ["aucun pli de ce numero dans la V3"];
            var ids = n.Select(l => (int)l[1]!).ToArray();
            if (!ids.SequenceEqual(p.Select(l => (int)l[1]!))) e.Add($"pieces {string.Join(",", ids)} (production {string.Join(",", p.Select(l => l[1]))})");
            if ((string)n[0][2]! != $"{p[0][1]}#|{greffe}#|{p[0][2]}|{p[0][3]}") e.Add("adresse differente de la production");
            if (n.Any(l => (string?)l[8] != numero)) e.Add("numero d'une piece");
            if (p.Any(l => Convert.ToInt32(l[4]) != 64) || n.Any(l => Convert.ToInt32(l[9]) != 64) || (string)n[0][3]! != "3") e.Add("mode");
            if (!v2.TryGetValue(numero, out var o) || o.Count != 1) e.Add($"RIG v2 : {o?.Count ?? 0} pli de ce numero");
            else
            {
                if (!o[0].Ids.SequenceEqual(ids)) e.Add($"ordre de RIG v2 {string.Join(",", o[0].Ids)}");
                if (o[0].Adresse != (string)n[0][2]!) e.Add("adresse de RIG v2");
                if (o[0].Mode.ToString() != (string)n[0][3]! || o[0].Cip != ((string)n[0][4]! == "1")) e.Add("mode de RIG v2");
                if (o[0].Reference != n[0][5] as string) e.Add($"reference « {n[0][5]} » (RIG v2 « {o[0].Reference} »)");
                if (o[0].Garde != (bool)n[0][6]!) e.Add("feuille de garde");
            }
            foreach (var (l, q) in n.Zip(p))
                if ((q[5] ?? q[6]) is { } pages)
                {
                    pagesLues++;
                    if (Convert.ToInt32(pages) == (int)l[7]!) pagesEgales++; else e.Add($"{(q[7] as string)?.Trim() ?? "scan"} : {l[7]} page(s), {pages} en production");
                }
            return e;
        }
        foreach (var t in tirees)
        {
            var e = Ecarts(t.Numero);
            if (e.Count == 0) bonnes++;
            Console.WriteLine($"  {(e.Count == 0 ? "egale" : "ECART")} {t.Modele} {t.Numero} ({production[t.Numero].Count} piece(s)){(e.Count == 0 ? "" : " : " + string.Join(" ; ", e))}");
        }
        var voisines = production.Keys.Except(tirees.Select(t => t.Numero)).ToList();
        var voisinesEgales = 0;
        foreach (var n in voisines) if (Ecarts(n) is { Count: > 0 } e) Console.WriteLine($"  ECART (meme demande) {n} : {string.Join(" ; ", e)}"); else voisinesEgales++;
        // 5. Un destinataire en lettre simple dans la meme demande (54 demandes de RIG_DEV depuis 2025) : son recommande voisin part quand meme.
        var mixte = tirees.First(t => production.Values.Count(p => p.Any(l => demandeDe[(int)l[1]!] == t.Demande)) == 2);
        await Sql(cn, $"""
            DELETE f FROM dbo.IMP_FICHIER f JOIN jeu.DemandeEditionV2 e ON e.DMNED_ID_DMNED = f.IFIC_FICHIER_ID WHERE e.DMNED_ID_DMND = @d;
            DELETE jeu.LettreSuivieV2 WHERE LRARI_NUM_LRAR IN (SELECT DMNED_NUM_LRAR FROM jeu.DemandeEditionV2 WHERE DMNED_ID_DMND = @d);
            DELETE rec.AnnexeOrdonnance WHERE IdNotification IN (SELECT DMNED_ID_DMNED FROM jeu.DemandeEditionV2 WHERE DMNED_ID_DMND = @d AND DMNED_NUM_LRAR <> @n);
            UPDATE jeu.DemandeEditionV2 SET DMNED_PHASE_TRAITEMENT = IIF(DMNED_NUM_LRAR <> @n AND DMNED_CODE_ENTITE_SOURCE = 'VIDIGED_INDEX', 'E', 'C'), DMNED_MODE_ENVOI = IIF(DMNED_NUM_LRAR = @n, 64, 8),
                DMNED_NUM_LRAR = NULL, DMNED_NUM_GROUPE = NULL, DMNED_NUM_DOCUMENT_EDITION = IIF(DMNED_CODE_ENTITE_SOURCE = 'VIDIGED_INDEX', DMNED_NUM_DOCUMENT_EDITION, NULL)
            WHERE DMNED_ID_DMND = @d AND {pieces};
            """, ("@d", mixte.Demande), ("@n", mixte.Numero));
        var simple = await envoi.PasserAsync(maintenant, default);
        var mixteBon = simple is { Recus: 1, Attente.Count: 0 } && await Scalaire(cn, "SELECT COUNT(*) FROM jeu.LettreSuivieV2 WHERE LRARI_NUM_LRAR = @n AND LRARI_ID_ENVELOPPE IS NOT NULL", ("@n", mixte.Numero)) is 1
            && await Scalaire(cn, "SELECT COUNT(*) FROM jeu.DemandeEditionV2 WHERE DMNED_ID_DMND = @d AND DMNED_MODE_ENVOI = 8 AND DMNED_NUM_LRAR IS NOT NULL", ("@d", mixte.Demande)) is 0;
        Console.WriteLine($"  {(mixteBon ? "bon" : "ECART")} : demande {mixte.Demande}, un destinataire en lettre simple, le recommande {mixte.Numero} part seul ({simple.Recus} pli) {string.Join(" ; ", simple.Attente)}");
        var ok = mixteBon && tirees.Count >= 30 && bonnes >= tirees.Count * 0.9 && second.Recus == 0;
        Console.WriteLine($"{(ok ? "OK   " : "ECHEC")} : tirage « {graine} », {tirees.Count} vraies lettres de {tirees.Select(t => t.Modele).Distinct().Count()} modeles, passees ensemble : {bonnes} sans ecart avec RIG v2 "
            + $"(numero, pieces, ordre, adresse, mode, reference, garde, pages) ; {voisinesEgales} sur {voisines.Count} autres plis des memes demandes ; pages de production {pagesEgales} sur {pagesLues} ; second passage : {second.Recus} pli");
        return ok ? 0 : 1;
    }
}
