using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Data.SqlClient;
using RigV3.Base;
using RigV3.Serveur.Socle.Echanges;

// LA DEMANDE DE CONTRÔLE D'UNE PIÈCE AU LECTEUR AUTOMATIQUE D'AMITEL (lot 31 du plan-9ec7f16d) : « EchangesCheck --demandes-controle [n] ». Un jeu fabriqué tient le choix des pièces,
// les deux fichiers et les refus. Avec RIGV3_FORMALITES_REFERENCE=RIG_DEV (lecture seule) : n contrôles tirés au sort par HASHBYTES depuis 2025. La réponse gardée par RIG v2 redit ce
// qu'il avait DEMANDÉ (valeurAttendue) : la V3 le refait depuis la formalité reçue, et doit dire la même chose. Le fichier JSON entier est ensuite comparé octet par octet à celui que
// le code de RIG v2, compilé tel quel (OracleV2/OracleControle.proj), écrit pour ces données.
internal static partial class BancDemat
{
    public static async Task DemandesControleAsync(string racine, string sourcesV2, Action<bool, string> exiger, int n)
    {
        await using var greffe = await BaseJetable.CreerAsync("DemandesControle");
        await Migrateur.AppliquerAsync(greffe.Connexion, Path.Combine(racine, "Base", "migrations"));
        var cn = greffe.Connexion;
        await using var sql = new SqlConnection(cn);
        await sql.OpenAsync();
        await ControlesFabriquesAsync(cn, sql, exiger);
        if (Environment.GetEnvironmentVariable("RIGV3_FORMALITES_REFERENCE") != "RIG_DEV") { Console.WriteLine("Demandes de contrôle réelles : non jouées, RIGV3_FORMALITES_REFERENCE=RIG_DEV requis."); return; }

        var cas = await Lignes(RigDev, $"""
            SELECT t.id, t.rep, t.nom, RTRIM(d.DMND_NUM_DEMANDE) demande, ISNULL((SELECT TOP (1) m.MAJFO_XML_FONCTIONNEL FROM dbo.DEMAT_MAJFO m WHERE m.MAJFO_ID_DMTLCF = l.DMTLCF_ID_DMTLCF AND m.MAJFO_SENS = 'E' AND m.MAJFO_DATE_CREATION <= t.le
                ORDER BY m.MAJFO_DATE_CREATION DESC, m.MAJFO_ID_MAJFO DESC), l.DMTLCF_XML) xml
            FROM (SELECT TOP ({n}) c.DMCTLPJ_ID_DMCTLPJ id, c.DMCTLPJ_RESULTAT rep, c.DMCTLPJ_DATE_CREATION le, c.DMCTLPJ_ID_DEMAT liasse, p.DMCOPJ_NOM_FICHIER nom FROM dbo.DEMAT_PJ_CONTROLE c JOIN dbo.DEMAT_CREFO_PJ p ON p.DMCOPJ_ID_DMCOPJ = c.DMCTLPJ_ID_DMCOPJ
                WHERE c.DMCTLPJ_DATE_CREATION BETWEEN '20250101' AND '20260325' AND c.DMCTLPJ_RESULTAT LIKE '%valeurAttendue%' ORDER BY HASHBYTES('MD5', CONCAT('lot31', c.DMCTLPJ_ID_DMCTLPJ))) t
            JOIN dbo.DEMAT_LIASSE_CFE l ON l.DMTLCF_ID_DMTLCF = t.liasse LEFT JOIN dbo.DEMANDE d ON d.DMND_ID_DMND = l.DMTLCF_ID_DMND
            """);
        await ReferentielDesLiassesAsync(cn, cas.Select(c => (string)c["xml"]!));
        var demandes = new List<(string Id, string Fichier, string Type, List<List<DemandesControlePieces.Donnee>> Donnees)>();
        var (egales, ecarts) = (0, new List<(string Champs, string Id)>());
        await using (var tx = (SqlTransaction)await sql.BeginTransactionAsync())
        {
            var g = DemandesControlePieces.Geste(sql, tx, new DateTime(2026, 2, 10));
            foreach (var c in cas)
            {
                var reponse = JsonNode.Parse((string)c["rep"]!)!;
                var (id, type) = (c["id"]!.ToString()!, (string)reponse["typePiece"]!);
                List<List<DemandesControlePieces.Donnee>> donnees;
                try { donnees = await DemandesControlePieces.DonneesAsync(g, (string)c["xml"]!, DemandesControlePieces.Types.Single(t => t.Value == type).Key, default); }
                catch (InvalidDataException e) { ecarts.Add(("refusée : " + e.Message, id)); continue; }
                demandes.Add((id, $@"\\GED2\Echange_Conformité_Dépôts$\SEND\3801_{id}_{c["demande"]}_{c["nom"]}", type, donnees));
                // La réponse ne porte qu'une personne, celle que la pièce montre ; la demande les nomme toutes.
                var demandees = reponse["donneesExtraites"]!.AsArray().ToDictionary(d => (string)d!["donneeAExtraire"]!, d => (string?)d!["valeurAttendue"]);
                List<string> Differences(List<DemandesControlePieces.Donnee> x) => [.. x.Where(d => demandees.TryGetValue(d.donneeAExtraire, out var v2) && Net(v2) != Net((string?)d.valeurAttendue)).Select(d => d.donneeAExtraire)];
                static string? Net(string? v) => v?.Replace("; ", ";").Trim();
                var meilleure = donnees.Select(Differences).OrderBy(d => d.Count).FirstOrDefault() ?? ["aucune personne"];
                if (meilleure.Count == 0) egales++; else ecarts.Add((string.Join(", ", meilleure), id));
                if (meilleure.Count > 0 && Environment.GetEnvironmentVariable("RIGV3_ECARTS") == "1")
                    foreach (var champ in meilleure.Where(m => m is "AdresseSiegeSocial" or "FormeJuridique" or "MontantCapital" or "Duree" or "DateClotureExercice" or "Denomination"))
                        Console.WriteLine($"    {id} {champ} : RIG v2 « {demandees[champ] ?? "null"} », V3 « {donnees[0].Single(d => d.donneeAExtraire == champ).valeurAttendue ?? "null"} »");
            }
        }
        foreach (var e in ecarts.GroupBy(e => e.Champs).OrderByDescending(e => e.Count())) Console.WriteLine($"  {e.Count(),4} × {e.Key} (ex. {string.Join(", ", e.Take(4).Select(x => x.Id))})");
        exiger(cas.Count > 0 && egales >= 0.9 * cas.Count, $"demandes de contrôle tirées au sort : {egales} sur {cas.Count} demandent ce que RIG v2 a demandé");

        // --- Le fichier, octet par octet.
        var dossier = Directory.CreateTempSubdirectory("OracleControle-").FullName;
        var (construit, journal) = await LancerAsync("dotnet", "build", Path.Combine(racine, "tests", "EchangesCheck", "OracleV2", "OracleControle.proj"), "--nologo", "-v:q", $"-p:OutputPath={dossier}{Path.DirectorySeparatorChar}", $"-p:SourcesV2={sourcesV2}");
        exiger(construit == 0, "témoin compilé depuis les sources V2 non modifiées (DematPjControle.data, DematPjControle.json, AmiJson)" + (construit == 0 ? "" : " : " + journal));
        if (construit != 0) return;
        static string B(string? v) => v is null ? "-" : Convert.ToBase64String(Encoding.UTF8.GetBytes(v));
        var (entree, sortie) = (Path.Combine(dossier, "cas.txt"), Directory.CreateDirectory(Path.Combine(dossier, "json")).FullName);
        await File.WriteAllLinesAsync(entree, demandes.Select(d => string.Join("\t", new[] { Greffe, d.Id, d.Fichier, DemandesControlePieces.Types.Single(t => t.Value == d.Type).Key }.Select(B)
            .Concat(d.Donnees.SelectMany(p => p.Take(d.Type == "CarteIdentite" ? 4 : 6)).Select(v => B((string?)v.valeurAttendue))))));
        var (code, dit) = await LancerAsync(Path.Combine(dossier, "OracleControle.exe"), entree, sortie);
        var identiques = 0;
        foreach (var d in demandes)
        {
            var fichier = Path.Combine(sortie, d.Id + ".json");
            if (File.Exists(fichier) && (await File.ReadAllBytesAsync(fichier)).AsSpan().SequenceEqual(Encoding.UTF8.GetBytes(DemandesControlePieces.Demande(Greffe, d.Id, d.Fichier, d.Type, d.Donnees)))) identiques++;
            else Console.WriteLine($"  JSON différent : {d.Id} ({d.Type})");
        }
        exiger(code == 0 && demandes.Count > 0 && identiques == demandes.Count, $"fichier de la demande : {identiques} sur {demandes.Count} identiques octet par octet au code de RIG v2 {(code == 0 ? "" : dit)}");
        if (Environment.GetEnvironmentVariable("RIGV3_ECARTS") == "1") Console.WriteLine("  JSON gardés : " + sortie); else Directory.Delete(dossier, true);
    }

    /// <summary>Les listes que la demande lit, prises dans RIG v2 comme l'import les prend ; le fichier postal, pour les seules communes de ces formalités.</summary>
    private static async Task ReferentielDesLiassesAsync(string cn, IEnumerable<string> formalites)
    {
        await Jouer(cn, "ALTER TABLE ref.TypeVoie NOCHECK CONSTRAINT ALL; ALTER TABLE ref.FormeJuridique NOCHECK CONSTRAINT ALL; DELETE FROM ref.TypeVoie; DELETE FROM ref.FormeJuridique; DELETE FROM ref.CommunePostale; DELETE FROM ref.VoiePostale;");
        foreach (var t in await Lignes(RigDev, "SELECT RTRIM(R_TYPEVOIE_VALEUR) c, R_TYPEVOIE_LIBELLE_ECRAN l, NULLIF(R_TYPEVOIE_VALEUR_NFEAI_RECEP, '') r FROM dbo.TYPE_VOIE"))
            await Jouer(cn, "INSERT INTO ref.TypeVoie (Code, Libelle, CodeNfeaiReception) VALUES (@c, @l, @r)", ("@c", t["c"]), ("@l", t["l"]), ("@r", t["r"]));
        foreach (var f in await Lignes(RigDev, "SELECT RTRIM(R_FORMEJURID_VALEUR) c, R_FORMEJURID_DEVELOPPE_EDIT l, NULLIF(R_FORMEJURID_VALEUR_NFEAI_RECEP, '') r, R_FORMEJURID_CAPITAL_VARIABLE v FROM dbo.FORME_JURIDIQUE_UTI"))
            await Jouer(cn, "INSERT INTO ref.FormeJuridique (Code, LibelleDeveloppe, CodeNfeaiReception, EstCapitalVariable) VALUES (@c, @l, @r, @v)", ("@c", f["c"]), ("@l", f["l"]), ("@r", f["r"]), ("@v", f["v"]));
        var codes = formalites.SelectMany(x => System.Text.RegularExpressions.Regex.Matches(x, @"<U11\.8>(\d{5})</U11\.8>").Select(m => m.Groups[1].Value)).Distinct().Select(c => $"'{c}'").DefaultIfEmpty("''").ToList();
        await using var postal = new SqlConnection(new SqlConnectionStringBuilder(RigDev) { InitialCatalog = "MEDIA_POSTE" }.ConnectionString);
        await postal.OpenAsync();
        foreach (var (table, requete) in new[]
        {
            ("ref.CommunePostale", $"SELECT DISTINCT RTRIM(HXCOM_CPSTL) CodePostal, RTRIM(HXCOM_NCMAJ) Nom, RTRIM(HXCOM_INSEE) CodeInsee FROM dbo.FIC_HEXCOM WHERE HXCOM_CPSTL IN ({string.Join(",", codes)}) AND HXCOM_INSEE IS NOT NULL"),
            ("ref.VoiePostale", $"SELECT RTRIM(HXVIA_CODE_INSEE) CodeInsee, NULLIF(RTRIM(HXVIA_CODE_TYPE_VOIE), '') TypeVoie, RTRIM(HXVIA_NOM_VOIE_MIN) Nom FROM dbo.FIC_HEXAVIA WHERE HXVIA_NOM_VOIE_MIN IS NOT NULL AND HXVIA_CODE_INSEE IN (SELECT HXCOM_INSEE FROM dbo.FIC_HEXCOM WHERE HXCOM_CPSTL IN ({string.Join(",", codes)}))")
        })
        {
            await using var cmd = new SqlCommand(requete, postal) { CommandTimeout = 600 };
            await using var r = await cmd.ExecuteReaderAsync();
            using var copie = new SqlBulkCopy(cn) { DestinationTableName = table, BulkCopyTimeout = 600 };
            for (var i = 0; i < r.FieldCount; i++) copie.ColumnMappings.Add(r.GetName(i), r.GetName(i));
            await copie.WriteToServerAsync(r);
        }
    }

    private static async Task ControlesFabriquesAsync(string cn, SqlConnection sql, Action<bool, string> exiger)
    {
        foreach (var t in new[] { "DEMAT_PJ_CONTROLE", "DEMAT_LIASSE_CFE", "DEMAT_CREFO_PJ", "DEMAT_MAJFO", "DEMANDE" }) await CopierStructure(RigDev, cn, "dbo." + t);
        await Jouer(cn, "DECLARE @s nvarchar(max) = N''; SELECT @s += N'ALTER SCHEMA v2 TRANSFER dbo.' + QUOTENAME(name) + N';' FROM sys.tables WHERE schema_id = SCHEMA_ID('dbo'); EXEC (@s);");
        var racine = Directory.CreateTempSubdirectory("DemandesControle-").FullName;
        var (pieces, envoi, le) = (Directory.CreateDirectory(Path.Combine(racine, "pieces")).FullName, Path.Combine(racine, "SEND"), new DateTime(2026, 2, 10, 9, 0, 0));
        await File.WriteAllBytesAsync(Path.Combine(pieces, "11-statuts.pdf"), Pdf("statuts"));
        await File.WriteAllBytesAsync(Path.Combine(pieces, "12-carte.pdf"), Pdf("carte"));
        const string Formalite = """
            <REGENT-XML><ServiceApplicatif><Liasse><PersonneMorale><ICM><M01><M01.1>ESSAI "Nord/Sud"</M01.1></M01></ICM><FJM><M21><M21.1>5499</M21.1></M21></FJM><CSM><M24><M24.2>150050</M24.2></M24><M25>99 ans</M25><M26>--12-31</M26></CSM></PersonneMorale>
            <Entreprise><SIU><U11><U11.3>38185</U11.3><U11.5>004</U11.5><U11.6>B</U11.6><U11.8>38000</U11.8><U11.11>RUE</U11.11><U11.12>du test</U11.12><U11.13>Grenoble</U11.13></U11></SIU>
            <PersonnePhysiqueDirigeante><IPD><D01><D01.1>2</D01.1><D01.2>MARTIN</D01.2><D01.3>Anne</D01.3><D01.3>Lise</D01.3></D01><D03><D03.1>1991-05-09</D03.1></D03></IPD></PersonnePhysiqueDirigeante></Entreprise></Liasse></ServiceApplicatif></REGENT-XML>
            """;
        await Jouer(cn, """
            DECLARE @s nvarchar(max) = N'';
            SELECT @s += N'ALTER TABLE v2.' + QUOTENAME(OBJECT_NAME(c.object_id)) + N' ADD DEFAULT ' + CASE WHEN TYPE_NAME(c.system_type_id) IN ('bit', 'int', 'smallint', 'tinyint', 'decimal', 'numeric', 'money', 'float') THEN N'0' ELSE N'''''' END + N' FOR ' + QUOTENAME(c.name) + N';'
                FROM sys.columns c WHERE OBJECT_SCHEMA_NAME(c.object_id) = 'v2' AND c.is_nullable = 0 AND c.is_identity = 0 AND c.default_object_id = 0 AND TYPE_NAME(c.system_type_id) NOT IN ('timestamp', 'varbinary', 'uniqueidentifier', 'image');
            EXEC (@s);
            INSERT INTO ref.TypeVoie (Code, Libelle) VALUES ('R', 'Rue');
            INSERT INTO ref.FormeJuridique (Code, LibelleDeveloppe, CodeNfeaiReception, EstCapitalVariable) VALUES ('RL', N'Société à responsabilité limitée', '5400;5499', 0), ('RL_V', N'La même à capital variable', '5499', 1);
            INSERT INTO ref.CommunePostale (CodePostal, Nom, CodeInsee) VALUES ('38000', 'GRENOBLE', '38185'); INSERT INTO ref.VoiePostale (CodeInsee, TypeVoie, Nom) VALUES ('38185', 'R', N'du Test');
            SET IDENTITY_INSERT v2.DEMANDE ON; INSERT INTO v2.DEMANDE (DMND_ID_DMND, DMND_NUM_DEMANDE) VALUES (1, 'D2600100001'); SET IDENTITY_INSERT v2.DEMANDE OFF;
            SET IDENTITY_INSERT v2.DEMAT_LIASSE_CFE ON; INSERT INTO v2.DEMAT_LIASSE_CFE (DMTLCF_ID_DMTLCF, DMTLCF_ORIGINE, DMTLCF_DATE_CREATION, DMTLCF_XML, DMTLCF_ID_DMND) VALUES (1, 'INPI_FORMA', '20260209', @x, 1), (2, 'INPI_FORMA', '20250101', @x, 1); SET IDENTITY_INSERT v2.DEMAT_LIASSE_CFE OFF;
            SET IDENTITY_INSERT v2.DEMAT_CREFO_PJ ON; INSERT INTO v2.DEMAT_CREFO_PJ (DMCOPJ_ID_DMCOPJ, DMCOPJ_ID_DMTLCF, DMCOPJ_TYPE_PJ_CREFO, DMCOPJ_NOM_FICHIER) VALUES (11, 1, 'ACTST-S1', '11-statuts.pdf'), (12, 1, 'PJ_11', '12-carte.pdf'), (13, 1, 'PJ_99', '13-autre.pdf'), (14, 1, 'PJ_11', '14-perdue.pdf'), (21, 2, 'PJ_11', '12-carte.pdf');
            SET IDENTITY_INSERT v2.DEMAT_CREFO_PJ OFF;
            """, ("@x", Formalite));
        async Task<List<DemandesControlePieces.PieceAControler>> Dues(bool sansIdentite = false) => await DemandesControlePieces.ADemanderAsync(sql, new DateTime(2026, 1, 1), sansIdentite, default);
        async Task<int> N(string filtre) => (int)(await Scalaire(cn, "SELECT COUNT(*) FROM v2.DEMAT_PJ_CONTROLE WHERE " + filtre))!;
        var dues = await Dues();
        exiger(dues.Select(d => d.Id).SequenceEqual([11, 12, 14]) && (await Dues(true)).Select(d => d.Id).SequenceEqual([11]), "contrôle des pièces : les statuts et les pièces d'identité des formalités reçues depuis la date choisie, rien d'autre");
        Task<string?> Demander(DemandesControlePieces.PieceAControler p) => DemandesControlePieces.DemanderAsync(sql, Greffe, p, pieces, envoi, le, default);
        exiger((await Demander(dues[0]))?.Contains("--domaines ref") == true && await N("1 = 1") == 0 && !Directory.Exists(envoi), "contrôle des pièces : types de voie pas encore repris, la demande est refusée et le dit");
        await Jouer(cn, "UPDATE ref.TypeVoie SET CodeNfeaiReception = 'RUE'");
        var refus = await Demander(dues[0]);
        var id = (await Lignes(cn, "SELECT DMCTLPJ_ID_DMCTLPJ id FROM v2.DEMAT_PJ_CONTROLE")).Select(l => l["id"]).SingleOrDefault();
        var nom = $"{Greffe}_{id}_D2600100001_11-statuts";
        exiger(refus is null && await N("DMCTLPJ_ETAT_TRAITEMENT = '1' AND DMCTLPJ_ID_DMCOPJ = 11 AND DMCTLPJ_ID_DEMAT = 1 AND DMCTLPJ_TYPE_DEMAT = '1'") == 1 && Directory.GetFiles(envoi).Select(Path.GetFileName).Order().SequenceEqual([nom + ".json", nom + ".pdf"]),
            "contrôle des pièces : la ligne « en cours », la pièce et sa demande au nom de RIG v2 " + refus);
        var json = File.Exists(Path.Combine(envoi, nom + ".json")) ? JsonNode.Parse(await File.ReadAllTextAsync(Path.Combine(envoi, nom + ".json")))! : null;
        exiger(json is not null && json["donneesAExtraire"]![0]!.AsArray().Select(d => (string?)d!["valeurAttendue"]).SequenceEqual(["Société à responsabilité limitée", "99", "ESSAI \"Nord/Sud\"", "4 B Rue du Test 38000 GRENOBLE", "1500,5", "3112"]),
            "contrôle des pièces : la forme au capital de la formalité, le siège à l'orthographe postale, le capital et la clôture");
        refus = await Demander(dues[1]);
        exiger(refus is null && JsonNode.Parse(await File.ReadAllTextAsync(Directory.GetFiles(envoi, "*12-carte.json").Single()))!["donneesAExtraire"]![0]!.AsArray().Take(4).Select(d => (string?)d!["valeurAttendue"]).SequenceEqual(["MARTIN", "Anne; Lise", "F", "09/05/1991"]),
            "contrôle des pièces : la personne d'une pièce d'identité " + refus);
        exiger((await Demander(dues[2]))?.Contains("14-perdue.pdf") == true && await N("1 = 1") == 2 && Directory.GetFiles(envoi).Length == 4, "contrôle des pièces : un fichier absent est dit, aucune ligne ni fichier n'en reste");
        exiger((await Dues()).Select(d => d.Id).SequenceEqual([14]), "contrôle des pièces : une pièce demandée ne l'est pas deux fois");
        // Une régularisation arrive pendant que les statuts sont en cours, la carte déjà contrôlée.
        await Jouer(cn, "UPDATE v2.DEMAT_PJ_CONTROLE SET DMCTLPJ_ETAT_TRAITEMENT = '2', DMCTLPJ_DATE_TRAITEMENT = '20260210 10:00' WHERE DMCTLPJ_ID_DMCOPJ = 12; INSERT INTO v2.DEMAT_MAJFO (MAJFO_ID_DMTLCF, MAJFO_SENS, MAJFO_DATE_CREATION, MAJFO_XML_FONCTIONNEL) VALUES (1, 'E', '20260211', @x)", ("@x", Formalite.Replace("MARTIN", "DURAND")));
        dues = await Dues();
        exiger(dues.Select(d => d.Id).SequenceEqual([12, 14]) && await Demander(dues[0]) is null && Directory.GetFiles(envoi, "*12-carte.json").Any(f => File.ReadAllText(f).Contains("DURAND")), "contrôle des pièces : une régularisation redemande la carte, avec la formalité corrigée ; les statuts en cours attendent leur réponse");
        await Jouer(cn, "UPDATE v2.DEMAT_PJ_CONTROLE SET DMCTLPJ_ETAT_TRAITEMENT = '2', DMCTLPJ_DATE_TRAITEMENT = '20260212' WHERE DMCTLPJ_ID_DMCOPJ = 11");
        exiger((await Dues()).Select(d => d.Id).SequenceEqual([14]), "contrôle des pièces : la réponse arrivée après la régularisation ne relance pas les statuts, comme dans RIG v2");
        Directory.Delete(racine, true);
    }
}
