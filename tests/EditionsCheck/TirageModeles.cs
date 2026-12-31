using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Socle.Editions;

// LES COURRIERS JUDICIAIRES SUR DES EDITIONS TIREES AU SORT (lot 13 du plan-9ec7f16d, 23/12/2026). « --donnees » s'arrete a la premiere edition egale parmi les
// dernieres : une edition choisie. Ici cinq editions par modele (moins s'il en existe moins), dans l'ordre de l'empreinte SHA-256 de leur identifiant : au
// hasard quant au contenu, les memes a chaque appel ; les documents que l'agent a repris dans Word ne passent qu'apres les autres. Chacune est jugee deux fois, ses donnees champ par champ et son document mot a mot.
//   « --tirage »                les modeles judiciaires demandes depuis 2025 que editions.md ne dit pas « couvert » ; « --tirage=EDIT_MESUR,LOT2_OJRCS… » : ces processus ou ces modeles, couverts compris
//   « --tirage --word »         ceux que RIG v2 imprime avec leur version Word (ModelesWord.cs), couverts compris : la fusion seule, sur le XML de RIG v2 (DocumentsWordLot2.cs) ; aucune copie
//   « --tirage[=…] --liste »    le tirage seul, a donner a la copie : RigV3.Repetition demandes-a-soi --editions <ids> --fichier <jeu a soi>
//   « --tirage[=…] --sans-document »   les donnees seules, sans Word, le XML de RIG v2 garde d'un passage a l'autre : pour travailler, pas pour prouver
//   « --par-modele=8 »         huit editions par modele au lieu de cinq
//   « --graine=chef5 »         un AUTRE tirage : sans graine, ce sont toujours les memes editions, celles sur lesquelles un lot a travaille
//   « --version-html »        le document sur les éditions .html seules : RIG_DEV a perdu les dépôts de presque toutes les éditions Word de 3801_DEPOT_INS (2 sur 72 gardées)
//   « --garder »              écrit aussi les documents égaux dans serie-processus\, pour lire leur page à côté de celle de RIG v2
//   « --plieuse »              aucune reedition (elle ne va jamais au centre d'impression : CourrierLrar.cs), et d'abord les lettres de ses files « AMI… »
//   detail : %TEMP%\EditionsCheck\<passage>\tirage-modeles.tsv ; les documents qui different, dans serie-processus\
internal static partial class Programme
{
    private static int TirageParModele => Argument("--par-modele")?.Split('=', 2) is [_, var n] ? int.Parse(n, CultureInfo.InvariantCulture) : 5;

    /// <summary>Les editions de RIG_DEV au-dela ont resservi a d'autres demandes que celles de la copie de dev (RIG_DEV remise a une date anterieure).</summary>
    private const int DerniereEditionSure = 4450607;

    private static string? ArgumentTirage => Argument("--tirage");

    /// <summary>Un processus d'edition du judiciaire : les siens propres (EDIT_…, moins les inscriptions et la saisie), et les surveillances.</summary>
    private static bool EstJudiciaire(string processus)
        => Argument("--word") is not null && processus is ("CDAS_LOT2" or "ALL_INSCRIPTIONS_LOT2" or "ARECLAREJ_LOT2" or "ARECLARET_LOT2" or "DIVERGENCE_LOT2" or "SURVEILLANCES") || processus is not ("EDIT_INSCR" or "EDIT_LRAR") && processus.StartsWith("ED", StringComparison.Ordinal) || processus is "SURV_DCA" or "SURV_DBE" or "MODI";

    /// <summary>Les editions tirees de chaque modele (code et processus), en une lecture : une requete par modele prenait plus de huit minutes sur RIG_DEV.</summary>
    private static async Task<ILookup<(string Code, string Processus), int>> TirerEditionsAsync(SqlConnection v2, IReadOnlyCollection<string>? nommes = null)
    {
        await using var cmd = new SqlCommand("""
            SELECT x.Code, x.Processus, x.Id, ISNULL(g.GDRG_NOM_FICHIER, ''), ISNULL(g.GDRG_DATE_ARCHIVAGE, '19000101'), ISNULL((SELECT TOP (1) m.MQTT_USE_DOCX FROM dbo.MAQUETTE AS m WHERE m.MQTT_CODE_MAQUETTE = x.Code), 0) FROM (SELECT d.DMNED_ID_DMNED AS Id, d.DMNED_CODE_MAQUETTE AS Code, ISNULL(d.DMNED_CODE_PROCESSUS, '') AS Processus, CASE WHEN d.DMNED_LOT LIKE 'AMI%' THEN 0 ELSE 1 END AS HorsCentre, d.DMNED_NUM_DOCUMENT_FLUX AS Flux, d.DMNED_NUM_DOCUMENT_EDITION AS Document,
                    ROW_NUMBER() OVER (PARTITION BY d.DMNED_CODE_MAQUETTE, d.DMNED_CODE_PROCESSUS ORDER BY HASHBYTES('SHA2_256', @graine + CONVERT(varchar(12), d.DMNED_ID_DMNED))) AS Rang
                FROM dbo.DEMANDE_EDITION AS d WHERE d.DMNED_DATE_CREATION >= @depuis AND d.DMNED_ID_DMNED <= @x AND (@codes <> '' OR d.DMNED_CODE_PROCESSUS LIKE 'ED%' OR d.DMNED_CODE_PROCESSUS IN ('SURV_DCA', 'SURV_DBE', 'MODI', 'CDAS_LOT2', 'ALL_INSCRIPTIONS_LOT2', 'ARECLAREJ_LOT2', 'ARECLARET_LOT2', 'DIVERGENCE_LOT2', 'SURVEILLANCES'))
                AND d.DMNED_NUM_DOCUMENT_FLUX IS NOT NULL AND d.DMNED_NUM_DOCUMENT_EDITION IS NOT NULL
                -- Une reedition recopie le document et le XML de l'edition d'origine (GestesDocumentsProduits.cs) : elle ne dit rien de ce que la V3 fabrique.
                AND d.DMNED_ID_DMNED_REEDITEE IS NULL
                AND (@codes = '' OR d.DMNED_CODE_MAQUETTE IN (SELECT value FROM STRING_SPLIT(@codes, ',')))) AS x
            INNER LOOP JOIN dbo.GED_RIG AS f ON f.GDRG_NUM_DOCUMENT = x.Flux INNER LOOP JOIN dbo.GED_RIG AS g ON g.GDRG_NUM_DOCUMENT = x.Document
            WHERE (x.Rang <= 400 OR @codes <> '') AND f.GDRG_FICHIER IS NOT NULL AND g.GDRG_FICHIER IS NOT NULL
            -- D'abord les documents que RIG v2 a laisses tels qu'il les a produits, avec le XML du meme passage : un document que l'agent a rouvert dans Word (« RigAffichageDoc ») porte
            -- son texte a lui, et le XML d'un essai de maquette (« testMaquette ») n'est pas celui du document.
            ORDER BY CASE WHEN @plieuse = 1 THEN x.HorsCentre ELSE 0 END, CASE WHEN g.GDRG_APPLICATION_ARCHIVAGE <> 'RigAffichageDoc' AND ABS(DATEDIFF(minute, f.GDRG_DATE_ARCHIVAGE, g.GDRG_DATE_ARCHIVAGE)) < 60 THEN 0 ELSE 1 END, x.Rang
            """, v2) { CommandTimeout = 600 };
        cmd.Parameters.AddWithValue("@x", DerniereEditionSure);
        // varchar, comme l'identifiant : en nvarchar, l'empreinte sans graine ne serait plus la meme, ni le tirage de toujours.
        cmd.Parameters.Add("@graine", System.Data.SqlDbType.VarChar, 40).Value = Argument("--graine=")?.Split('=', 2)[1] ?? "";
        // RIG v2 imprime ses versions Word depuis le 28/08/2026 : sans ce jour, un modele tres demande n'en aurait aucune parmi ses 400 premieres.
        cmd.Parameters.AddWithValue("@depuis", Argument("--word") is not null ? new DateTime(2026, 8, 28) : new DateTime(2025, 1, 1));
        cmd.Parameters.AddWithValue("@plieuse", Argument("--plieuse") is null ? 0 : 1);
        // Des modeles nommes se cherchent quel que soit leur processus et dans TOUTES leurs editions : RIG_DEV n'a garde qu'un document des 7 337 de LOT2_JC_NOTIFCC_DR, hors des 400 premieres.
        cmd.Parameters.AddWithValue("@codes", string.Join(',', nommes ?? []));
        var versions = await VersionsWordAsync(v2);
        var tirees = new List<((string, string) Modele, int Id, bool DuJour, bool Word)>();
        await using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync())
        {
            var word = EstVersionWord(r.GetString(3), r.GetDateTime(4), versions);
            tirees.Add(((r.GetString(0).Trim().ToUpperInvariant(), r.GetString(1).Trim()), r.GetInt32(2), word == r.GetBoolean(5), word));
        }
        // Un modele a deux versions, .html et Word : seuls comptent les documents de celle que RIG v2 imprime aujourd'hui (MQTT_USE_DOCX), s'il en a deja fait.
        // « --sans-document » ne juge que les donnees : le XML vaut quelle que soit la version imprimee (les recepisses de mars 2026 n'ont que la version .html).
        if (Argument("--sans-document") is not null) return tirees.ToLookup(t => t.Modele, t => t.Id);
        if (Argument("--version-html") is not null) return tirees.Where(t => !t.Word).ToLookup(t => t.Modele, t => t.Id);
        return tirees.GroupBy(t => t.Modele).SelectMany(g => Argument("--word") is not null || g.Any(t => t.DuJour) ? g.Where(t => t.DuJour) : g).ToLookup(t => t.Modele, t => t.Id);
    }

    private static async Task<int> TirageAsync(SqlConnection v3, SqlConnection v2, string sortie)
    {
        string[] nommes = [];
        // Un modele NOMME se tire quel que soit son processus : le recepisse d'inscription (ALL_INSCRIPTIONS_LOT2) n'etait tirable qu'avec « --word », donc jamais sur ses donnees.
        var demandes = ArgumentTirage!.Split('=', 2) is [_, var codes] ? codes.Split(',').ToHashSet(StringComparer.OrdinalIgnoreCase) : [];
        var modeles = (await ModelesDemandesAsync(v2)).Where(m => EstJudiciaire(m.Processus) || demandes.Contains(m.Code)).ToList();
        // Les etats poses par une commande (RPT_…) n'ont ni processus ni donnees extraites, les parametres de la demande seulement (EtatsCommande.cs) : ils se tirent par leur nom, sur leur document.
        modeles.AddRange(EtatsCommande.Modeles.Where(demandes.Contains).Select(c => new ModeleDemande(c, "", 0)));
        if (ArgumentTirage!.Split('=', 2) is [_, var filtre])
        {
            var f = filtre.Split(',').ToHashSet(StringComparer.OrdinalIgnoreCase);
            modeles = [.. modeles.Where(m => f.Contains(m.Code) || f.Contains(m.Processus))];
            if (modeles.All(m => f.Contains(m.Code))) nommes = [.. modeles.Select(m => m.Code)];
        }
        else if (Argument("--word") is not null)
        {
            // « --tirage --word » : tous les modeles que RIG v2 imprime avec leur version Word, couverts compris (ModelesWord.cs).
            await using var cmd = new SqlCommand("SELECT MQTT_CODE_MAQUETTE FROM dbo.MAQUETTE WHERE MQTT_USE_DOCX = 1", v2);
            var versionsWord = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            await using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync()) versionsWord.Add(r.GetString(0).Trim());
            modeles = [.. modeles.Where(m => versionsWord.Contains(m.Code))];
        }
        else
        {
            var editions = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../docs/reconstruction/couverture-v2/editions.md"));
            var couverts = File.ReadLines(editions).Select(l => Regex.Match(l, @"^\| ([^|]+) \| [^|]* \| couvert \|")).Where(x => x.Success).Select(x => x.Groups[1].Value.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
            modeles = [.. modeles.Where(m => !couverts.Contains(m.Code))];
        }
        var tirage = new List<(ModeleDemande Modele, List<int> Editions)>();
        var editionsDe = await TirerEditionsAsync(v2, nommes);
        foreach (var m in modeles) tirage.Add((m, [.. editionsDe[(m.Code.ToUpperInvariant(), m.Processus)].Take(TirageParModele)]));
        if (Argument("--liste") is not null)
        {
            Console.WriteLine($"TIRAGE : {tirage.Count} modèles, {tirage.Sum(t => t.Editions.Count)} éditions");
            Console.WriteLine(string.Join(",", tirage.SelectMany(t => t.Editions).Order()));
            return 0;
        }
        var sansDocument = Argument("--sans-document") is not null;
        // Le greffe du jour s'ecrit (puis s'annule) dans la base V3 : jamais dans le jeu que tout le poste lit.
        if (Environment.GetEnvironmentVariable("RIGV3_DONNEES_DEV") is not { Length: > 0 })
        {
            Console.WriteLine("Refusé : --tirage se joue sur un jeu à soi (RIGV3_DONNEES_DEV ; RigV3.Repetition demandes-a-soi --editions), pas sur la copie de dev de tous.");
            return 2;
        }
        using var word = new LecteurWord();
        var tsv = new List<string>();
        int identiques = 0, jugees = 0;
        foreach (var (m, ids) in tirage)
        {
            var resultats = new List<(int Edition, ResultatProcessus R)>();
            foreach (var id in ids)
            {
                ResultatProcessus r;
                try
                {
                    await GreffeDuJourAsync(v3, await DateFluxGardeeAsync(v2, id));
                    r = Argument("--word") is not null ? await FusionWordSeuleAsync(v3, v2, word, m.Code, id, sortie) : sansDocument ? await DonneesSeulesAsync(v3, v2, m, id) : await UnModeleProcessusAsync(v3, v2, word, new(m.Code, m.Processus, id, ""), sortie);
                }
                catch (Exception ex) when (ex is SqlException or IOException or XmlException or InvalidOperationException or InvalidCastException)
                { r = new(false, false, 0, 0, "erreur : " + ex.Message.Replace('\n', ' ').Replace('\r', ' ')); }
                finally { await ExecuterV3Async(v3, "IF @@TRANCOUNT > 0 ROLLBACK"); }
                resultats.Add((id, r));
                tsv.Add(string.Join('\t', m.Processus, m.Code, m.Demandes.ToString(CultureInfo.InvariantCulture), id.ToString(CultureInfo.InvariantCulture),
                    r.XmlEgal ? "données égales" : "données", r.DocumentEgal ? "document égal" : "document", r.Champs.ToString(CultureInfo.InvariantCulture), r.Mots.ToString(CultureInfo.InvariantCulture), r.Remplis.ToString(CultureInfo.InvariantCulture),
                    r.Ecart.Replace('\t', ' ').Replace('\n', ' ').Replace('\r', ' ')));
            }
            var egales = resultats.Count(x => x.R is { XmlEgal: true, DocumentEgal: true });
            (identiques, jugees) = (identiques + egales, jugees + resultats.Count);
            Console.WriteLine($"{(resultats.Count > 0 && egales == resultats.Count ? "égal " : egales > 0 ? "en partie" : resultats.Count == 0 ? "rien" : "écart")} {m.Demandes,6} {m.Processus,-12} {m.Code,-22} {egales}/{resultats.Count}");
            foreach (var (id, r) in resultats.Where(x => x.R is not { XmlEgal: true, DocumentEgal: true })) Console.WriteLine($"      {id} {(r.XmlEgal ? "données égales" : "données différentes")}, {(r.DocumentEgal ? "document égal" : "document différent")} : {r.Ecart}");
        }
        await File.WriteAllLinesAsync(Path.Combine(sortie, "tirage-modeles.tsv"), tsv);
        Console.WriteLine($"TIRAGE : {identiques} éditions identiques (données et document) sur {jugees}, {tirage.Count} modèles ; détail : {Path.Combine(sortie, "tirage-modeles.tsv")}");
        return 0;
    }

    /// <summary>LE GREFFE DU JOUR. RIG_DEV a change de greffe d'edition deux fois en 2026, et la copie n'en porte que le dernier etat : Grenoble (3801) jusqu'au 24/04 ; 9995, un greffe
    /// d'essai sans adresse, encore « tribunal de commerce », le 28/04 au plus tard ; 9995 passe au type « tribunal des activites economiques » le 08/09/2026 a 10 h 27
    /// (R_CODEGREFFE_DATE_MODIF). Lu le 23/12/2026 sur les 400 XML du tirage : l'adresse d'expediteur et le nom du greffe n'y prennent que ces trois formes, a ces dates. C'est
    /// un reglage de la base ce jour-la, pas une donnee du dossier ni une regle du document : la V3 est jouee avec le meme, dans une transaction annulee aussitot.</summary>
    private static async Task GreffeDuJourAsync(SqlConnection v3, DateTime le)
    {
        var etat = "";
        if (le < new DateTime(2026, 4, 28)) etat = "UPDATE ref.InformationGreffe SET CodeGreffe = '3801'; ";
        else if (le < new DateTime(2026, 9, 8, 10, 27, 0)) etat = "UPDATE g SET TypeGreffe = (SELECT TypeGreffe FROM ref.Greffe WHERE Code = '3801') FROM ref.Greffe AS g WHERE g.Code = '9995'; ";
        // Les inscriptions a jour la veille de l'edition ; RIG_DEV, copiee le 24/03/2026, est restee au 23/03 jusqu'au 20/10/2026, puis a cette date (Inscriptions.cs, EtatDuGreffe).
        if (le < new DateTime(2026, 10, 21))
        {
            var fraicheur = le.Date.AddDays(-1) < new DateTime(2026, 3, 23) ? le.Date.AddDays(-1) : new DateTime(2026, 3, 23);
            etat += DatesWins(fraicheur.AddDays(1).ToString("yyyyMMdd", CultureInfo.InvariantCulture), fraicheur.ToString("yyyyMMdd", CultureInfo.InvariantCulture));
        }
        // Le courriel du greffe imprime sur les lettres : « rcs@… » jusqu'a la copie du 24/03/2026, l'adresse d'essai de RIG_DEV depuis (lu sur les XML du tirage du 31/12/2026).
        if (le < new DateTime(2026, 3, 24)) etat += "UPDATE ref.InformationGreffe SET CourrielRcs = 'rcs@greffe-tc-grenoble.fr'; ";
        if (etat.Length > 0) await ExecuterV3Async(v3, "BEGIN TRAN; " + etat);
    }

    private static async Task ExecuterV3Async(SqlConnection v3, string sql)
    {
        // Le SQL d'essai partage le disque du poste avec ceux des autres lots : trente secondes n'y suffisent pas toujours (passage de 451 modeles perdu au 437e, 25/12/2026).
        await using var cmd = new SqlCommand(sql, v3) { CommandTimeout = 600 };
        await cmd.ExecuteNonQueryAsync();
    }

    /// <summary>Les donnees seules : le document compte alors comme juge egal, le passage complet le dira.</summary>
    private static async Task<ResultatProcessus> DonneesSeulesAsync(SqlConnection v3, SqlConnection v2, ModeleDemande modele, int id)
    {
        if (EtatsCommande.Modeles.Contains(modele.Code)) return new(true, true, 0, 0, "état d'une commande : aucune donnée à extraire, son document seul le juge");
        if (await MoteurModelesHtml.EditionAsync(v3, id, CancellationToken.None) is not { } e) return new(false, true, 0, 0, "demande d'édition absente de la base V3");
        if (await FluxV2GardeAsync(v2, id) is not { } fluxV2) return new(false, true, 0, 0, "XML de RIG v2 illisible");
        if (await MoteurModelesHtml.ModeleAsync(v3, modele.Code, CancellationToken.None, MoteurModelesHtml.Origine) is not { } m) return new(false, true, 0, 0, "modèle absent de la base V3");
        var fluxV3 = await FluxModelesHtml.FluxProcessusAsync(v3, e, CancellationToken.None, await DateFluxGardeeAsync(v2, id));
        var lus = Champs(m, fluxV2);
        var ecarts = EcartsDeChamps(lus, fluxV3 is null ? [] : Champs(m, fluxV3));
        return new(ecarts.Count == 0, true, lus.Count, 0, (fluxV3 is null ? $"pas d'extracteur V3 pour {e.Processus} ; " : "") + string.Join(" ; ", ecarts), Remplis(lus));
    }

    /// <summary>Les champs que RIG v2 a remplis : une edition qui n'en a presque aucun est egale sans rien prouver (3801_DEPOT_INS, 4450594, reference jusqu'au 25/12/2026).</summary>
    private static int Remplis(List<(string Champ, string Valeur)> champs) => champs.Count(c => c.Valeur.Length > 0);
}
