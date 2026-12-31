using System.Globalization;
using System.Xml;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Socle.Editions;

// LES DONNEES DES COURRIERS LES PLUS UTILISES, MESUREES SUR PLUSIEURS VRAIS DOSSIERS (conv-3072, 22/12/2026). ModelesHtmlProcessus.cs juge un modele sur
// UNE demande d'edition ; quand ce dossier a change depuis (une date, une instance supprimee), le modele reste « partiel » alors que la V3 en extrait
// tout : LOT2_JC_COMCC_DR, 7 895 demandes depuis 2025, ne differait que d'une date de document regenere neuf jours plus tard. Ici, sans Word :
//   « --donnees »                     chaque modele RIG .html demande depuis 2025, du plus utilise au moins utilise : ses dernieres editions que la base V3
//                                     porte et dont le XML de RIG v2 se lit, chacune comparee CHAMP PAR CHAMP ; puis les champs qui manquent, par processus,
//                                     au poids des demandes qu'ils bloquent. Detail : %TEMP%\EditionsCheck\<passage>\donnees-modeles.tsv
//   « --donnees=EDIT_DJ,G38DCA… »     ces processus ou ces modeles seulement
//   « --donnees[=…] --documents »      en plus, chaque modele pas encore repris dont les donnees sont egales : son document contre celui de RIG v2, mot a mot
//                                     (Word), sur les memes editions, jusqu'a la premiere identique. Detail : documents-modeles.tsv
//   « --candidats »                   les dernieres editions de RIG_DEV de chaque modele, a donner a la copie de dev (Outils\Repetition\DonneesDev.cs,
//                                     CourriersLesPlusUtilises)
//   « --flux=4448392 »                le XML de RIG v2 et celui de la V3 pour cette edition
//   « --champs[=LOT2_IP_PV_OPPO…] »   les champs qu'un modele, a sa DERNIERE version, ecrit autrement que la donnee (« [adresse] » pour « Adresse ») : la fusion d'un
//                                     modele .html les compare a la lettre pres, ils n'impriment donc rien, sans rien dire. Code 1 s'il en reste dans les modeles demandes
internal static partial class Programme
{
    private static string? ArgumentDonnees => Argument("--donnees");
    private static string? ArgumentFlux => Argument("--flux=");
    private static string? ArgumentChamps => Argument("--champs");
    private static bool SeulementCandidats => Argument("--candidats") is not null;

    private static string? Argument(string debut) => Environment.GetCommandLineArgs().Skip(1).FirstOrDefault(a => a.StartsWith(debut, StringComparison.OrdinalIgnoreCase));

    /// <summary>Un modele RIG .html demande depuis 2025 : son processus, ses demandes, si la V3 le reprend deja.</summary>
    private sealed record ModeleDemande(string Code, string Processus, int Demandes)
    {
        public bool Repris => FluxModelesHtml.SaitExtraire(Processus, Code);
    }

    private static async Task<List<ModeleDemande>> ModelesDemandesAsync(SqlConnection v2)
    {
        await using var cmd = new SqlCommand("""
            SELECT d.DMNED_CODE_MAQUETTE, d.DMNED_CODE_PROCESSUS, COUNT(*)
            FROM dbo.DEMANDE_EDITION AS d JOIN dbo.MAQUETTE AS m ON m.MQTT_CODE_MAQUETTE = d.DMNED_CODE_MAQUETTE AND m.MQTT_TYPE_MAQUETTE = 'RIG'
            WHERE d.DMNED_DATE_CREATION >= '2025-01-01' AND d.DMNED_TYPE_GENERATION IN ('FUSION_RIG', 'INFOGREFFE') AND d.DMNED_CODE_PROCESSUS IS NOT NULL
            GROUP BY d.DMNED_CODE_MAQUETTE, d.DMNED_CODE_PROCESSUS
            """, v2) { CommandTimeout = 300 };
        var tous = new List<ModeleDemande>();
        await using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync()) tous.Add(new(r.GetString(0).Trim(), r.GetString(1).Trim(), r.GetInt32(2)));
        // Un modele demande par deux processus compte pour celui qui le demande le plus.
        return [.. tous.GroupBy(m => m.Code, StringComparer.OrdinalIgnoreCase)
                       .Select(g => g.MaxBy(m => m.Demandes)! with { Demandes = g.Sum(m => m.Demandes) }).OrderByDescending(m => m.Demandes)];
    }

    /// <summary>Les <paramref name="n"/> dernieres editions du modele dans RIG_DEV dont le XML se lit encore, nees avant la copie de dev (01/12/2026).</summary>
    private static async Task<List<int>> DernieresEditionsAsync(SqlConnection v2, ModeleDemande m, int n)
    {
        await using var cmd = new SqlCommand("""
            SELECT TOP (@n) d.DMNED_ID_DMNED
            FROM (SELECT TOP (3000) DMNED_ID_DMNED, DMNED_NUM_DOCUMENT_FLUX FROM dbo.DEMANDE_EDITION
                  WHERE DMNED_CODE_MAQUETTE = @m AND DMNED_CODE_PROCESSUS = @p AND DMNED_DATE_CREATION < '2026-12-01' AND DMNED_NUM_DOCUMENT_FLUX IS NOT NULL
                  ORDER BY DMNED_ID_DMNED DESC) AS d
            JOIN dbo.GED_RIG AS f ON f.GDRG_NUM_DOCUMENT = d.DMNED_NUM_DOCUMENT_FLUX
            WHERE f.GDRG_FICHIER IS NOT NULL ORDER BY d.DMNED_ID_DMNED DESC
            """, v2) { CommandTimeout = 120 };
        cmd.Parameters.AddWithValue("@n", n);
        cmd.Parameters.AddWithValue("@m", m.Code);
        cmd.Parameters.AddWithValue("@p", m.Processus);
        var ids = new List<int>();
        await using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync()) ids.Add(r.GetInt32(0));
        return ids;
    }

    private static async Task<int> CandidatsPourLaCopieAsync(SqlConnection v2)
    {
        var tous = new List<int>();
        foreach (var m in (await ModelesDemandesAsync(v2)).Where(m => !m.Repris && m.Demandes >= 60))
        {
            var ids = await DernieresEditionsAsync(v2, m, m.Demandes >= 800 ? 4 : 2);
            tous.AddRange(ids);
            Console.WriteLine($"{m.Demandes,6} {m.Processus,-22} {m.Code,-24} {string.Join(", ", ids)}");
        }
        Console.WriteLine($"{tous.Count} éditions :");
        Console.WriteLine(string.Join(", ", tous.Order()));
        return 0;
    }

    /// <summary>« --flux= » : ce que RIG v2 a pose en GED pour l'edition, et ce que la V3 en extrait.</summary>
    private static async Task<int> MontrerFluxAsync(SqlConnection v3, SqlConnection v2)
    {
        foreach (var id in ArgumentFlux!.Split('=', 2)[1].Split(',').Select(x => int.Parse(x, CultureInfo.InvariantCulture)))
        {
            Console.WriteLine($"=== {id} : RIG v2");
            Console.WriteLine((await FluxV2Async(v2, id)) is { } a ? Aplati(a) : "illisible");
            Console.WriteLine($"=== {id} : V3");
            if (await MoteurModelesHtml.EditionAsync(v3, id, CancellationToken.None) is not { } e) { Console.WriteLine("édition absente de la base V3"); continue; }
            Console.WriteLine(await FluxModelesHtml.FluxProcessusAsync(v3, e, CancellationToken.None, await DateFluxV2Async(v2, id)) is { } b ? Aplati(b) : $"processus {e.Processus} sans extracteur");
        }
        return 0;

        static string Aplati(XmlDocument x) => string.Join("\n", x.DocumentElement!.ChildNodes.Cast<XmlNode>().SelectMany(etape =>
            etape.ChildNodes.Cast<XmlNode>().SelectMany(op => op.ChildNodes.Cast<XmlNode>().Select(u =>
                $"{etape.Attributes?["LIBELLE"]?.Value} › {op.Attributes?["LIBELLE"]?.Value} › {u.Attributes?["LIBELLE"]?.Value} = {u.Attributes?["VALEUR"]?.Value}"))));
    }

    /// <summary>« --champs » : chaque champ d'un modele que ses donnees n'ont pas sous ce nom mais sous un autre, a la casse, aux accents et aux blancs pres ; sur ses
    /// dernieres editions que la base V3 porte (trois au plus). Le defaut mesure (conv-3072, 23/12/2026) : LOT2_IP_PV_OPPO demandait « [adresse] » depuis janvier 2016. Un modele que RIG v2
    /// imprime avec sa version Word (<see cref="MoteurModelesHtml.Modele.Souple"/>) imprime le champ malgre tout : compte a part.</summary>
    private static async Task<int> ChampsMalEcritsAsync(SqlConnection v3, SqlConnection v2)
    {
        var modeles = await ModelesDemandesAsync(v2);
        if (ArgumentChamps!.Split('=', 2) is [_, var filtre])
        {
            var f = filtre.Split(',').ToHashSet(StringComparer.OrdinalIgnoreCase);
            modeles = [.. modeles.Where(m => f.Contains(m.Code) || f.Contains(m.Processus))];
        }
        int lus = 0, fautifs = 0, souples = 0;
        foreach (var modele in modeles)
        {
            if (await MoteurModelesHtml.ModeleAsync(v3, modele.Code, CancellationToken.None) is not { } m) continue;
            if (m.Souple) { souples++; continue; }
            var donnees = new HashSet<(string Etape, string Operation, string Ult)>();
            foreach (var (id, _, _, _, _) in await MoteurModelesHtml.EditionsDuModeleAsync(v3, modele.Code, 3, CancellationToken.None))
                if (await MoteurModelesHtml.EditionAsync(v3, id, CancellationToken.None) is { } e && await MoteurModelesHtml.DonneesAsync(v3, e, CancellationToken.None) is { } flux)
                    foreach (XmlNode etape in flux.DocumentElement!.ChildNodes)
                        foreach (XmlNode operation in etape.ChildNodes)
                            foreach (XmlNode ult in operation.ChildNodes) donnees.Add((Nom(etape), Nom(operation), Nom(ult)));
            if (donnees.Count == 0) continue;
            lus++;
            var fautes = MoteurModelesHtml.References(m).Distinct().Where(r => !donnees.Contains(r))
                .Select(r => (Champ: r, Donnee: donnees.Where(d => d.Etape == r.Etape && d.Operation == r.Operation && Pareil(d.Ult, r.Ult)).Select(d => d.Ult).FirstOrDefault()))
                .Where(x => x.Donnee is not null).ToList();
            if (fautes.Count == 0) continue;
            fautifs++;
            Console.WriteLine($"  {modele.Demandes,6} demandes  {modele.Code,-24} {string.Join(" ; ", fautes.Select(x => $"{x.Champ.Etape} › {x.Champ.Operation} › [{x.Champ.Ult}] pour « {x.Donnee} »"))}");
        }
        Console.WriteLine($"CHAMPS : {fautifs} modèle(s) sur {lus} écrivent un champ autrement que la donnée, qui ne s'imprime donc pas ; {souples} autre(s) l'impriment quand même (Modele.Souple)");
        return fautifs == 0 && lus + souples > 0 ? 0 : 1;

        static string Nom(XmlNode n) => n.Attributes?["LIBELLE"]?.Value ?? "";
        static bool Pareil(string a, string b) => CultureInfo.InvariantCulture.CompareInfo.Compare(Serre(a), Serre(b), CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) == 0;
        static string Serre(string s) => string.Concat(s.Where(c => !char.IsWhiteSpace(c)));
    }

    private sealed record MesureModele(ModeleDemande Modele, int Essayes, int Egaux, int Edition, List<string> Ecarts, string Motif, List<int>? Egales = null);

    /// <summary>« --documents » : le document de chaque modele pas encore repris aux donnees egales, contre celui de RIG v2.</summary>
    private static async Task DocumentsDesModelesAsync(SqlConnection v3, SqlConnection v2, IEnumerable<MesureModele> mesures, string sortie)
    {
        using var word = new LecteurWord();
        var lignes = new List<string>();
        foreach (var x in mesures.Where(x => x.Egaux > 0 && !x.Modele.Repris))
        {
            ResultatProcessus? r = null;
            var edition = 0;
            foreach (var id in x.Egales!)
            {
                ResultatProcessus essai;
                try { essai = await UnModeleProcessusAsync(v3, v2, word, new(x.Modele.Code, x.Modele.Processus, id, ""), sortie); }
                catch (Exception ex) when (ex is SqlException or IOException or XmlException or InvalidOperationException or InvalidCastException) { essai = new(false, false, 0, 0, "erreur : " + ex.Message); }
                if (r is null || essai is { XmlEgal: true, DocumentEgal: true }) (r, edition) = (essai, id);
                if (r is { XmlEgal: true, DocumentEgal: true }) break;
            }
            var couvert = r is { XmlEgal: true, DocumentEgal: true };
            Console.WriteLine($"  {(couvert ? "couvert" : "écart  ")} {x.Modele.Demandes,6} {x.Modele.Processus,-18} {x.Modele.Code,-22} {edition} {r?.Ecart}");
            lignes.Add($"{x.Modele.Processus}\t{x.Modele.Code}\t{x.Modele.Demandes}\t{edition}\t{(couvert ? "couvert" : "écart")}\t{r?.Champs}\t{r?.Mots}\t{r?.Ecart.Replace('\t', ' ').Replace('\n', ' ')}");
        }
        await File.WriteAllLinesAsync(Path.Combine(sortie, "documents-modeles.tsv"), lignes);
        Console.WriteLine($"DOCUMENTS : {lignes.Count(l => l.Contains("\tcouvert\t", StringComparison.Ordinal))} modèles au document identique sur {lignes.Count}");
    }

    private static async Task<int> DonneesDesModelesAsync(SqlConnection v3, SqlConnection v2, string sortie)
    {
        var modeles = await ModelesDemandesAsync(v2);
        if (ArgumentDonnees!.Split('=', 2) is [_, var filtre])
        {
            var f = filtre.Split(',').ToHashSet(StringComparer.OrdinalIgnoreCase);
            modeles = [.. modeles.Where(m => f.Contains(m.Code) || f.Contains(m.Processus))];
        }
        var mesures = new List<MesureModele>();
        foreach (var m in modeles)
        {
            var mesure = await MesurerAsync(v3, v2, m);
            mesures.Add(mesure);
            Console.WriteLine($"{(mesure.Egaux > 0 ? "égal " : mesure.Essayes > 0 ? "écart" : "-----")} {m.Demandes,6} {(m.Repris ? "repris" : "      ")} {m.Processus,-22} {m.Code,-24} "
                + $"{mesure.Egaux}/{mesure.Essayes} {(mesure.Motif.Length > 0 ? mesure.Motif : string.Join(" ; ", mesure.Ecarts.Take(3)))}");
        }
        await File.WriteAllLinesAsync(Path.Combine(sortie, "donnees-modeles.tsv"), mesures.Select(x =>
            $"{x.Modele.Demandes}\t{x.Modele.Processus}\t{x.Modele.Code}\t{(x.Modele.Repris ? "repris" : "")}\t{x.Egaux}\t{x.Essayes}\t{x.Edition}\t{x.Motif}\t{string.Join(" ; ", x.Ecarts)}"));
        Console.WriteLine();
        Console.WriteLine("Champs qui manquent ou diffèrent (modèles sans aucun dossier égal), au poids des demandes :");
        foreach (var g in mesures.Where(x => x.Egaux == 0 && x.Essayes > 0)
                                 .SelectMany(x => x.Ecarts.Select(e => (Champ: x.Modele.Processus + " · " + SansRang(e), x.Modele))).Distinct()
                                 .GroupBy(x => x.Champ).Select(g => (g.Key, Demandes: g.Sum(x => x.Modele.Demandes), Modeles: g.Count())).OrderByDescending(g => g.Demandes).Take(80))
            Console.WriteLine($"  {g.Demandes,6} demandes, {g.Modeles,3} modèle(s) : {g.Key}");
        Console.WriteLine();
        var total = mesures.Sum(x => x.Modele.Demandes);
        Console.WriteLine($"DONNEES : {mesures.Count} modèles, {total} demandes depuis 2025 ; repris {mesures.Where(x => x.Modele.Repris).Sum(x => x.Modele.Demandes)} demandes ; "
            + $"égaux à RIG v2 sur au moins un dossier : {mesures.Count(x => x.Egaux > 0)} modèles, {mesures.Where(x => x.Egaux > 0).Sum(x => x.Modele.Demandes)} demandes ; "
            + $"non repris et égaux : {mesures.Count(x => x.Egaux > 0 && !x.Modele.Repris)}");
        if (Argument("--documents") is not null) await DocumentsDesModelesAsync(v3, v2, mesures, sortie);
        return 0;

        // « etape #2 › operation #1 › [ult] = … » → « etape › operation › [ult] ».
        static string SansRang(string e) => System.Text.RegularExpressions.Regex.Replace(e.Split(" = ")[0].Split(" absent de")[0].Split(" en trop")[0], @" #\d+", "");
    }

    private static readonly Dictionary<int, DateTime> _datesFlux = [];
    private static async Task<DateTime> DateFluxGardeeAsync(SqlConnection v2, int id)
        => _datesFlux.TryGetValue(id, out var d) ? d : _datesFlux[id] = await DateFluxV2Async(v2, id);

    /// <summary>Le XML de RIG v2, garde d'un passage a l'autre (%TEMP%\EditionsCheck\flux-utf8) : il ne change plus, et chaque lecture de la GED de RIG_DEV prend une seconde.</summary>
    private static async Task<XmlDocument?> FluxV2GardeAsync(SqlConnection v2, int id)
    {
        var fichier = Path.Combine(Path.GetTempPath(), "EditionsCheck", "flux-utf8", $"{id}.xml");
        var doc = new XmlDocument();
        if (File.Exists(fichier))
        {
            if (new FileInfo(fichier).Length == 0) return null;
            doc.Load(fichier);
            return doc;
        }
        Directory.CreateDirectory(Path.GetDirectoryName(fichier)!);
        if (await FluxV2Async(v2, id) is not { } lu) { await File.WriteAllBytesAsync(fichier, []); return null; }
        // En UTF-8 : le XML de RIG v2 se dit ISO-8859-1, et l'ecrire ainsi changeait « l’attention » en « l'attention » -- champ introuvable au passage suivant.
        if (lu.FirstChild is XmlDeclaration declaration) declaration.Encoding = "utf-8";
        lu.Save(fichier);
        return lu;
    }

    /// <summary>Un modele sur ses dernieres editions que la base V3 porte (six au plus) : combien ont des donnees egales, et les ecarts de la meilleure.</summary>
    private static async Task<MesureModele> MesurerAsync(SqlConnection v3, SqlConnection v2, ModeleDemande modele)
    {
        MesureModele Rien(string motif) => new(modele, 0, 0, 0, [], motif);
        if (await MoteurModelesHtml.ModeleAsync(v3, modele.Code, CancellationToken.None, MoteurModelesHtml.Origine) is not { } m) return Rien("modèle absent de la base V3");
        if (MoteurModelesHtml.NonRepris(m) is { } non) return Rien(non);
        var ids = new List<(int Id, int? Demande, DateTime? Creee)>();
        await using (var cmd = new SqlCommand("""
            SELECT TOP (40) DMNED_ID_DMNED, DMNED_ID_DMND, DMNED_DATE_CREATION FROM v2.DEMANDE_EDITION WHERE DMNED_CODE_MAQUETTE = @m AND DMNED_CODE_PROCESSUS = @p ORDER BY DMNED_ID_DMNED DESC
            """, v3))
        {
            cmd.Parameters.AddWithValue("@m", modele.Code);
            cmd.Parameters.AddWithValue("@p", modele.Processus);
            await using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync()) ids.Add((r.GetInt32(0), r.IsDBNull(1) ? null : r.GetInt32(1), r.IsDBNull(2) ? null : r.GetDateTime(2)));
        }
        int essayes = 0, meilleure = 0;
        var egales = new List<int>();
        List<string>? ecarts = null;
        foreach (var (id, demande, creee) in ids)
        {
            if (essayes == 6) break;
            if (!await MemeEditionAsync(v2, id, demande, creee) || await FluxV2GardeAsync(v2, id) is not { } fluxV2 || await MoteurModelesHtml.EditionAsync(v3, id, CancellationToken.None) is not { } e || e.Maquette != modele.Code) continue;
            XmlDocument? fluxV3;
            try { fluxV3 = await FluxModelesHtml.FluxProcessusAsync(v3, e, CancellationToken.None, await DateFluxGardeeAsync(v2, id)); }
            catch (Exception ex) when (ex is SqlException or InvalidCastException or InvalidOperationException) { return Rien($"erreur sur {id} : {ex.Message}"); }
            // Un modele dont ce dossier ne remplit aucun champ ne prouve rien ; celui qui n'en lit aucun (LOT2_RECU : tout vient des parametres de la demande) se juge a son
            // seul document.
            var lus = Champs(m, fluxV2);
            if (lus.Count == 0 && MoteurModelesHtml.References(m).Count > 0) continue;
            essayes++;
            // Sans extracteur, chaque champ que le modele lit manque : la mesure dit alors ce qu'il faut extraire.
            var trouves = EcartsDeChamps(lus, fluxV3 is null ? [] : Champs(m, fluxV3));
            if (trouves.Count == 0) egales.Add(id);
            if (ecarts is not null && trouves.Count >= ecarts.Count) continue;
            (ecarts, meilleure) = (trouves, id);
        }
        return essayes == 0 ? Rien("aucun dossier lisible dans la base V3") : new(modele, essayes, egales.Count, meilleure, ecarts!, "", egales);
    }

    /// <summary>L'edition de la base V3 est encore celle de RIG_DEV : RIG_DEV a ete remise a une date anterieure apres la copie du 01/12/2026, et ses numeros ont resservi a
    /// d'autres demandes (4450988 : un autre destinataire) ; comparer les deux ne prouverait rien.</summary>
    private static async Task<bool> MemeEditionAsync(SqlConnection v2, int id, int? demande, DateTime? creee)
    {
        await using var cmd = new SqlCommand("SELECT DMNED_ID_DMND, DMNED_DATE_CREATION FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMNED = @i", v2);
        cmd.Parameters.AddWithValue("@i", id);
        await using var r = await cmd.ExecuteReaderAsync();
        return await r.ReadAsync() && (r.IsDBNull(0) ? null : r.GetInt32(0)) == demande && (r.IsDBNull(1) ? (DateTime?)null : r.GetDateTime(1)) == creee;
    }

    /// <summary>La typographie que le XML de RIG v2 perd : il s'ecrit en ISO-8859-1, qui n'a ni l'apostrophe courbe, ni les guillemets hauts, ni le tiret demi-cadratin, ni
    /// l'euro ; un saut de ligne y reste brut ou devient « ;cr; » selon le champ ; sa fusion laisse parfois un « ¤ » orphelin. La V3 les garde ; ce n'est pas un ecart de donnees.</summary>
    private static string SansTypographie(string s) => s.Replace('’', '\'').Replace('‘', '\'').Replace('“', '"').Replace('”', '"').Replace('–', '-').Replace('—', '-')
        .Replace("…", "...", StringComparison.Ordinal).Replace('€', '?').Replace('œ', '?').Replace('Œ', '?').Replace('\u00A0', ' ')
        .Replace("\r\n", "\n", StringComparison.Ordinal).Replace(";cr;;lf;", "\n", StringComparison.Ordinal).Replace(";cr;", "\n", StringComparison.Ordinal).Replace('\r', '\n')
        .Replace("¤", "", StringComparison.Ordinal);

    /// <summary>La civilite d'une partie s'ecrit comme dans sa liste (FK_Identite_Civilite, lot 31 du plan-ed72ac5b) : « MR » ; RIG v2 garde le « Mr » tape sur 4 421 parties, a cote de 134 063 « MR » (RIG_DEV,
    /// 31/12/2026 ; 4447475).</summary>
    private static bool CiviliteDeLaListe(string champ, string v2, string v3) => champ.EndsWith("[civilité]", StringComparison.Ordinal) && v2 is ("Mr" or "Mme" or "Mlle" or "Me") && v3 == v2.ToUpperInvariant();

    /// <summary>Les ecarts entre les champs qu'un modele lit dans le XML de RIG v2 et dans celui de la V3.</summary>
    private static List<string> EcartsDeChamps(List<(string Champ, string Valeur)> champsV2, List<(string Champ, string Valeur)> champsV3)
    {
        var ecarts = new List<string>();
        var a = champsV2.GroupBy(c => c.Champ).ToDictionary(g => g.Key, g => g.First().Valeur);
        var b = champsV3.GroupBy(c => c.Champ).ToDictionary(g => g.Key, g => g.First().Valeur);
        foreach (var (champ, valeur) in champsV2)
            if (!b.TryGetValue(champ, out var v)) ecarts.Add($"{champ} absent de la V3 (V2 « {Court(valeur)} »)");
            // Le modele neuf range le sexe d'une demande de casier en « M » ou « F » (RCS-011, CK_DemandeCasier_Sexe) ; RIG v2 garde le « m » que l'agent a tape (4448433).
            else if (champ.EndsWith("[sexe]", StringComparison.Ordinal) && (valeur is "m" or "f") && v == valeur.ToUpperInvariant()) continue;
            else if (CiviliteDeLaListe(champ, valeur, v)) continue;
            else if (v != valeur && SansTypographie(v) != SansTypographie(valeur)) ecarts.Add($"{champ} = « {Court(valeur)} » (V3 « {Court(v)} »)");
        // Un champ vide que RIG v2 n'a pas ecrit n'imprime rien : le document, compare mot a mot (« --documents »), le juge.
        foreach (var (champ, valeur) in champsV3.Where(c => c.Valeur.Length > 0 && !a.ContainsKey(c.Champ))) ecarts.Add($"{champ} en trop dans la V3 (« {Court(valeur)} »)");
        return ecarts;
    }
}
