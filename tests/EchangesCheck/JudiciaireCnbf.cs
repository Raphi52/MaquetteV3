using System.Globalization;
using System.Text.Json;
using System.Xml;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Numerotation.Compteur;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.Echanges;

// Section « ECHANGES JUDICIAIRES », L'ANNUAIRE DES AVOCATS PAR CNBF (Serveur\Socle\Echanges\AnnuaireCnbf.cs), nouveaute de RIG v2 2026.6.5, lot 40 du plan-9ec7f16d, 25/12/2026 :
// « EchangesCheck --judiciaire cnbf ».
//   A. LES REQUETES : TOUS les avocats de RIG_DEV qui ont un numero CNBF ; un meme FAUX SERVICE LOCAL recoit la suite des appels de la V3 (jeton, avocat, IDENUM) et celle du code de RIG v2 2026.6.5
//      compile tel quel (OracleV2\OracleCnbf.proj) : memes appels dans le meme ordre, memes en-tetes, meme conclusion. Le faux rend tour a tour l'avocat, un homonyme, un autre avocat, rien, une panne, un jeton perime.
//   B. LES LIGNES : toutes celles que RIG v2 a ecrites avec un CNBF dans RIG_DEV et RIG_RECETTE, recochees par la V3 : SIREN, IDENUM, CNBF, joignable, nature, mode d'envoi.
//   C. L'ENVOI AU PORTAIL : le destinataire et la partie de l'envoi (_CreerTRID extrait de RIG v2 2026.6.5), pour toutes les combinaisons.
//   D. l'interrupteur eteint, le secret jamais montre, un annuaire en panne.
internal static partial class BancJudiciaire
{
    /// <summary>RIG v2 livre le 15/12/2026 : la reference des nouveautes posees apres le 31/08/2026.</summary>
    private static string Sources2026 => Environment.GetEnvironmentVariable("RIGV2_SOURCES_2026") is { Length: > 0 } s ? s : @"D:\Temp\rig-v2-2026.6.5\Source";

    private static async Task CnbfAsync(Banc b, string racine, Action<bool, string> exigerBrut)
    {
        void Exiger(bool ok, string quoi) => exigerBrut(ok, "Annuaire des avocats (CNBF) : " + quoi);
        static string T(object? v) => Convert.ToString(v, CultureInfo.InvariantCulture)?.Trim() ?? "";
        if (!Directory.Exists(Sources2026)) { Exiger(false, $"les sources de RIG v2 2026.6.5 manquent ({Sources2026} ; RIGV2_SOURCES_2026)"); return; }
        using var faux = new FauxFnig { Entetes = ["Authorization", "Accept", "Accept-Encoding"] };
        const string s = ReglagesAnnuaireCnbf.Section, i = ReglagesAnnuaireIdenum.Section;
        (string, string?)[] cles = [(s + ":Url", faux.Url + "/apollon/utilisateur/"), (s + ":Identifiant", "ext_banc_01"), (s + ":Secret", "secret/du banc+1"), (i + ":Url", faux.Url + "/idenum"), (i + ":Service", "GRP_BANC"), (i + ":Cle", "cle/du banc"), (i + ":Version", "1.0")];
        var annuaires = AnnuairesTribunalDigital.Depuis(Configuration(cles))!;
        Exiger(AnnuairesTribunalDigital.Depuis(Configuration()) is null && ReglagesAnnuaireCnbf.Depuis(Configuration([.. cles.Where(c => c.Item1 != s + ":Secret")])) is null, "éteint par défaut, et sans secret");
        Exiger(!annuaires.ToString().Contains("secret/du", StringComparison.Ordinal), "son secret ne s'écrit jamais");
        Exiger(ReglagesAnnuaireCnbf.Depuis(Configuration([.. cles, (s + ":IdentifiantJeton", "seul")]))!.Identifiant == "ext_banc_01"
            && ReglagesAnnuaireCnbf.Depuis(Configuration([.. cles, (s + ":IdentifiantJeton", "autre"), (s + ":SecretJeton", "x")]))!.Identifiant == "autre", "le compte propre au jeton : tout ou rien");

        // --- A. Tous les avocats.
        var avocats = (await Lire(b.Rig, "SELECT DISTINCT ISNULL(MNDTR_SIREN, '') s, ISNULL(MNDTR_NOM, '') n, MNDTR_NUMERO_CNBF c FROM MANDATAIRE WHERE MNDTR_NUMERO_CNBF <> '' ORDER BY 3, 1, 2"))
            .Select(l => (Siren: T(l["s"]), Nom: T(l["n"]), Cnbf: T(l["c"]))).Where(l => !(l.Siren + l.Nom + l.Cnbf).Contains('\t', StringComparison.Ordinal)).ToList();
        var reels = avocats.Count;
        avocats.AddRange([("306214487", "Me Élodie LÉGER", "12 34"), ("306214487", "BANC", "ABCDEF"), ("", "SELARL LÉGER", "000101"), ("", "", "000102"), ("12345", "BANC", "000103"), ("306214487", "BANC", "")]);
        var parCnbf = avocats.GroupBy(a => a.Cnbf.Replace(" ", "", StringComparison.Ordinal)).ToDictionary(g => g.Key, g => g.First());
        var (perimes, rang) = (new HashSet<string>(), 0);
        faux.Repondre = requete =>
        {
            if (requete.StartsWith("POST /apollon/keycloak/", StringComparison.Ordinal)) return (200, $$"""{"access_token":"J{{++rang}}","token_type":"Bearer","expires_in":3600}""");
            if (requete.StartsWith("POST /idenum", StringComparison.Ordinal))
            {
                var sirens = JsonDocument.Parse(requete[requete.IndexOf('{', StringComparison.Ordinal)..(requete.LastIndexOf('}') + 1)]).RootElement.GetProperty("demande").GetProperty("sirens").EnumerateArray().Select(x => x.GetProperty("siren").GetString()!);
                return (200, JsonSerializer.Serialize(new { acquitement = new { statut = "1000", message = "OK" }, reponse = new { sirens = sirens.Select(x => new { siren = x, has_user_account = x.Sum(c => c - '0') % 2 == 0 }), personnes = Array.Empty<string>() } }));
            }
            var cnbf = Uri.UnescapeDataString(requete.Split("cnb_id=")[1].Split(' ')[0]);
            var a = parCnbf.GetValueOrDefault(cnbf, ("306214487", "BANC", cnbf));
            string Rendre(string nom, string siren, string numero) => JsonSerializer.Serialize(new { count = 1, has_resultats_avocats = "true", data = new[] { new { nom_avocat = nom, prenom_avocat = "Jean", numero_cnbf_avocat = numero, siren_structure_exercice = siren } } });
            switch (cnbf.Sum(c => c) % 8)
            {
                case 0: return (200, Rendre("UN AUTRE NOM", a.Item1, cnbf));
                case 1: return (200, Rendre(a.Item2.ToUpperInvariant() + " ", "999999999", cnbf));
                case 2: return (200, Rendre("ZZZ TIERS", "999999999", cnbf));
                case 3: return (200, """{"count":0,"has_resultats_avocats":"false","data":[]}""");
                case 4: return (200, Rendre(a.Item2, a.Item1, "999999"));
                case 5: return (200, Rendre("", a.Item1, " " + cnbf[..1] + " " + cnbf[1..]));
                case 6: return (500, "{}");
                default: return perimes.Add(cnbf) ? (401, "{}") : (200, Rendre("", "", cnbf).Replace("\"true\"", "true", StringComparison.Ordinal));
            }
        };
        AnnuaireCnbf.OublierJetons();
        var reponsesV3 = new List<string>();
        foreach (var a in avocats)
        {
            var c = await annuaires.ChercherAsync(Greffe, new DestinataireAnnuaire(a.Siren) { Cnbf = a.Cnbf, Designation = a.Nom }, default);
            reponsesV3.Add($"{(c.ParCnbf is null ? "?" : c.ParCnbf.Value ? 1 : 0)}|{(c.Motif is null ? 1 : 0)}");
        }
        var requetesV3 = faux.Requetes.ToList();
        var temoin = Path.Combine(racine, "tests", "EchangesCheck", "binverif", "oracle-cnbf") + Path.DirectorySeparatorChar;
        Directory.CreateDirectory(temoin);
        // _CreerTRID et _GetSirenPartie, tels quels : le reste de TRIDEdiSortant.cs lit les bases de RIG v2.
        var trid = (await File.ReadAllTextAsync(Path.Combine(Sources2026, @"Edi\DLL\EdiMetier\EdiFluxTRID\TRIDEdiSortant.cs"))).Replace("\r\n", "\n", StringComparison.Ordinal);
        var (debut, fin) = (trid.IndexOf("\t\tprivate TRID_ENVOI _CreerTRID(", StringComparison.Ordinal), trid.IndexOf("\t\tprivate string _GetNumeroRole(", StringComparison.Ordinal));
        var extrait = Path.Combine(b.Dossier, "ExtraitTrid.cs");
        await File.WriteAllTextAsync(extrait, "using System;\nnamespace RIG.EDI.EdiFluxTRID {\n\tpublic partial class ExtraitTrid {\n" + trid[debut..fin] + "\t}\n}\n");
        var (construit, dit) = await Lancer("dotnet", "build", Path.Combine(racine, "tests", "EchangesCheck", "OracleV2", "OracleCnbf.proj"), "--nologo", "-v:q", $"-p:OutputPath={temoin}", $"-p:SourcesV2={Sources2026}", $"-p:ExtraitTrid={extrait}");
        Exiger(construit == 0, "témoin : les annuaires et l'envoi de RIG v2 2026.6.5 se compilent tels quels (net48)" + (construit == 0 ? "" : " : " + string.Join(" | ", dit.Split('\n').Where(l => l.Contains("error")).Take(3))));
        if (construit != 0) return;
        var (liste, sortie) = (Path.Combine(b.Dossier, "cnbf.txt"), Path.Combine(b.Dossier, "cnbf-v2.txt"));
        await File.WriteAllLinesAsync(liste, avocats.Select(a => string.Join('\t', a.Siren, a.Nom, a.Cnbf)));
        faux.Requetes.Clear(); perimes.Clear(); rang = 0;
        var (code, erreurs) = await Lancer(temoin + "OracleCnbf.exe", "annuaire", faux.Url, liste, sortie);
        if (code != 0) { Exiger(false, "témoin : " + erreurs.Split('\n')[0]); return; }
        var requetesV2 = faux.Requetes.ToList();
        // Joignable : par son CNBF, sinon par IDENUM.
        var reponsesV2 = (await File.ReadAllLinesAsync(sortie)).Select(l => l.Split('|')).Select(l => $"{l[0]}|{(l[0] == "1" || l[1] == "1" ? 1 : 0)}").ToList();
        var ecarts = Enumerable.Range(0, avocats.Count).Where(n => reponsesV2[n] != reponsesV3[n]).ToList();
        var premier = requetesV2.Zip(requetesV3).TakeWhile(p => p.First == p.Second).Count();
        if (premier < Math.Max(requetesV2.Count, requetesV3.Count)) Console.WriteLine($"       appel {premier}/{requetesV2.Count}/{requetesV3.Count} : {requetesV2.ElementAtOrDefault(premier)}\n         / {requetesV3.ElementAtOrDefault(premier)}");
        Exiger(premier == requetesV2.Count && requetesV2.Count == requetesV3.Count && requetesV3.Count > reels, $"{premier}/{requetesV2.Count} appels identiques dans le même ordre, en-têtes compris, pour les {reels} avocats de RIG_DEV et 6 cas bancals ({requetesV3.Count(r => r.StartsWith("GET", StringComparison.Ordinal))} avocats demandés, {requetesV3.Count(r => r.Contains("keycloak", StringComparison.Ordinal))} jetons, {requetesV3.Count(r => r.Contains("/idenum", StringComparison.Ordinal))} IDENUM)");
        Exiger(ecarts.Count == 0, $"{avocats.Count - ecarts.Count}/{avocats.Count} conclusions identiques (« par CNBF|joignable » : {string.Join(", ", reponsesV3.GroupBy(r => r).OrderBy(g => g.Key).Select(g => $"{g.Key} {g.Count()} fois"))}){(ecarts.Count == 0 ? "" : " ; écarts, classes du faux service : " + string.Join(", ", ecarts.Take(10).Select(n => $"{avocats[n].Cnbf.Sum(c => c) % 8} {reponsesV2[n]} et {reponsesV3[n]}")))}");
        Exiger(requetesV3.FindIndex(r => r.StartsWith("GET", StringComparison.Ordinal)) < requetesV3.FindIndex(r => r.Contains("/idenum", StringComparison.Ordinal)), "l'annuaire des avocats est interrogé avant IDENUM");

        // --- B. Les lignes que RIG v2 a vraiment ecrites avec un CNBF.
        faux.Repondre = requete => requete.Contains("keycloak", StringComparison.Ordinal) ? (200, """{"access_token":"J","expires_in":3600}""")
            : requete.StartsWith("GET", StringComparison.Ordinal) ? (200, JsonSerializer.Serialize(new { count = 1, has_resultats_avocats = "true", data = new[] { new { numero_cnbf_avocat = requete.Split("cnb_id=")[1].Split(' ')[0] } } }))
            : (200, """{"acquitement":{"statut":"1000"},"reponse":{"sirens":[],"personnes":[]}}""");
        await using var recette = new SqlConnection(Serveur + "RIG_RECETTE");
        await recette.OpenAsync();
        var colonnes = new HashSet<string>(["DMNED_MODE_ENVOI"], StringComparer.OrdinalIgnoreCase);
        async Task<string?> Cocher(int id, string nature)
        {
            await using var tx = (SqlTransaction)await b.Greffe.BeginTransactionAsync();
            var geste = MessagesExtelia.Geste(b.Greffe, tx, DateTime.Now, new DistributeurNumeros());
            var (prevu, refus) = await EditionTribunalDigital.ControlerAsync(geste, id, "Document", false, true, nature, (d, ct) => annuaires.ChercherAsync(Greffe, d, ct), default);
            if (prevu is not null) await EditionTribunalDigital.EcrireAsync(geste, id, prevu, colonnes, default);
            await tx.CommitAsync();
            return refus;
        }
        static string Lignes(string schema) => $"SELECT t.DETD_ID_DMNED i, t.DETD_SIREN s, t.DETD_IDENUM_ID g, t.DETD_CNBF c, t.DETD_IS_TD_CNBF j, e.DMNED_TRIBUNAL_DIGITAL_NATURE_DOC n, e.DMNED_MODE_ENVOI m FROM {schema}.DEMANDE_EDITION_TRIBUNAL_DIGITAL t JOIN {schema}.DEMANDE_EDITION e ON e.DMNED_ID_DMNED = t.DETD_ID_DMNED WHERE ";
        var (memes, total, refuses) = (0, 0, new List<string>());
        foreach (var (nom, rig) in new[] { ("RIG_DEV", b.Rig), ("RIG_RECETTE", recette) })
        {
            var source = new Banc(rig, b.Commune, b.Greffe, b.ChaineCommune, b.ChaineGreffe, b.Dossier);
            var v2 = await Lire(rig, Lignes("dbo") + "t.DETD_CNBF IS NOT NULL ORDER BY 1");
            var editions = string.Join(",", v2.Select(l => l["i"]));
            async Task Neuve(string table, string sql) { await Lire(b.Greffe, $"IF OBJECT_ID('v2.{table}') IS NOT NULL DROP TABLE v2.{table}"); await Copier(source, sql, "v2." + table); }
            await Neuve("DEMANDE_EDITION", $"SELECT * FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMNED IN ({editions})");
            await Neuve("DEMANDE_EDITION_TRIBUNAL_DIGITAL", "SELECT TOP (0) * FROM dbo.DEMANDE_EDITION_TRIBUNAL_DIGITAL");
            await Neuve("TRIBUNAL_DIGITAL_NATURE_DOC", "SELECT * FROM dbo.TRIBUNAL_DIGITAL_NATURE_DOC");
            await Neuve("MANDATAIRE", $"SELECT * FROM dbo.MANDATAIRE WHERE CONVERT(varchar(12), MNDTR_ID_MNDTR) IN (SELECT DMNED_VALEUR_ID_DESTINATAIRE FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMNED IN ({editions}))");
            await Lire(b.Greffe, "UPDATE v2.DEMANDE_EDITION SET DMNED_TRIBUNAL_DIGITAL_NATURE_DOC = NULL, DMNED_MODE_ENVOI = DMNED_MODE_ENVOI & ~256");
            foreach (var l in v2)
            {
                total++;
                // Meme sans compte IDENUM : le CNBF suffit.
                if (await Cocher((int)l["i"]!, T(l["n"])) is { } refus) { refuses.Add($"{nom} {l["i"]} : {refus}"); continue; }
                var v3 = (await Lire(b.Greffe, Lignes("v2") + "t.DETD_ID_DMNED = @i", ("@i", l["i"])))[0];
                var differents = l.Keys.Where(k => !Memes(l[k], v3[k])).ToList();
                if (differents.Count == 0) memes++; else refuses.Add($"{nom} {l["i"]} : {string.Join(", ", differents)}");
            }
            if (nom != "RIG_RECETTE") continue;
            // --- D. Les refus : ni l'un ni l'autre, l'un en panne.
            var (id, nature) = ((int)v2[0]["i"]!, T(v2[0]["n"]));
            async Task Decocher() => await Lire(b.Greffe, "DELETE FROM v2.DEMANDE_EDITION_TRIBUNAL_DIGITAL; UPDATE v2.DEMANDE_EDITION SET DMNED_TRIBUNAL_DIGITAL_NATURE_DOC = NULL");
            await Decocher();
            faux.Repondre = requete => requete.Contains("keycloak", StringComparison.Ordinal) ? (200, """{"access_token":"J","expires_in":3600}""") : requete.StartsWith("GET", StringComparison.Ordinal) ? (503, "{}") : (200, """{"acquitement":{"statut":"1000"},"reponse":{"sirens":[],"personnes":[]}}""");
            var dit2 = await Cocher(id, nature) ?? "";
            Exiger(dit2.Contains("n'a pas de compte", StringComparison.Ordinal) && dit2.Contains("HTTP 503", StringComparison.Ordinal) && (await Lire(b.Greffe, "SELECT 1 x FROM v2.DEMANDE_EDITION_TRIBUNAL_DIGITAL")).Count == 0, "annuaire des avocats en panne et aucun compte IDENUM : refusé, les deux motifs sont dits, rien d'écrit");
            faux.Repondre = requete => requete.Contains("keycloak", StringComparison.Ordinal) ? (500, "{}") : (200, "{\"acquitement\":{\"statut\":\"1000\"},\"reponse\":{\"sirens\":[{\"siren\":\"" + T(v2[0]["s"]) + "\",\"has_user_account\":true}],\"personnes\":[]}}");
            AnnuaireCnbf.OublierJetons();
            Exiger(await Cocher(id, nature) is null && (await Lire(b.Greffe, "SELECT DETD_CNBF c, DETD_IS_TD_CNBF j FROM v2.DEMANDE_EDITION_TRIBUNAL_DIGITAL"))[0] is var ligne && T(ligne["c"]) == T(v2[0]["c"]) && ligne["j"] is null, "annuaire des avocats en panne, compte IDENUM trouvé : destiné, « joignable par CNBF » reste inconnu");
        }
        Exiger(total >= 17 && memes == total, $"{memes}/{total} lignes de RIG_DEV et RIG_RECETTE refaites comme RIG v2 : SIREN, IDENUM, CNBF, joignable, nature, mode d'envoi{(refuses.Count == 0 ? "" : " ; " + string.Join(" ; ", refuses.Take(6)))}");

        // --- C. L'envoi au portail. Ni SIREN ni IDENUM : RIG v2 refuse l'envoi avant de l'ecrire (ExtraireRig), la V3 aussi (LireAsync) ; le cas n'est pas compare.
        var envois = (from coffre in new[] { true, false } from siren in new[] { null, "306214487" } from idenum in new[] { null, "11111111-2222-3333-4444-555555555555" } where siren is not null || idenum is not null
                      from joignable in new bool?[] { null, false, true } from partie in new[] { null, "056502248" }
                      select new DocumentTransmis("2026J00016", "BANC / ESSAI: UN", "CONVOC", coffre, "Convocation", siren, idenum, partie) { Cnbf = joignable is null ? null : "999012", ParCnbf = joignable }).ToList();
        var dossierTrid = Directory.CreateDirectory(Path.Combine(b.Dossier, "trid")).FullName;
        await File.WriteAllLinesAsync(liste, envois.Select(d => string.Join('\t', d.Role, d.NomAffaire, d.Nature, d.Coffre ? "1" : "0", d.Libelle, d.Siren, d.Idenum, d.Cnbf, d.ParCnbf is null ? "" : d.ParCnbf.Value ? "1" : "0", d.SirenPartie)));
        (code, erreurs) = await Lancer(temoin + "OracleCnbf.exe", "trid", liste, dossierTrid);
        if (code != 0) { Exiger(false, "témoin de l'envoi : " + erreurs.Split('\n')[0]); return; }
        static string Donnees(XmlDocument x) => string.Join(";", x.SelectNodes("//envoi//*[not(*)]")!.Cast<XmlNode>().Select(n => $"{n.Name}={n.InnerText}"));
        var codes = new GreffeInfogreffe("CLIENT", "ABONNE", "3801");
        var differentsTrid = new List<string>();
        for (var n = 0; n < envois.Count; n++)
        {
            var attendu = new XmlDocument();
            attendu.Load(Path.Combine(dossierTrid, n + ".xml"));
            var obtenu = Donnees(DocumentsTribunalDigital.Composer([(envois[n], n, "piece.pdf")], codes, "SES", DateTime.Now));
            if (Donnees(attendu) != obtenu) differentsTrid.Add($"{Donnees(attendu)} / {obtenu}");
        }
        Exiger(differentsTrid.Count == 0, $"{envois.Count - differentsTrid.Count}/{envois.Count} envois au portail aux données de RIG v2 2026.6.5, dont {envois.Count(e => e.Coffre && e.ParCnbf == true)} destinés par CNBF{(differentsTrid.Count == 0 ? "" : " ; " + string.Join(" ; ", differentsTrid.Take(3)))}");
    }
}
