using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using RigV3.Bancs;
using RigV3.Base;
using RigV3.Serveur.Import;
using RigV3.Serveur.Socle.Editions;

// LES DOCUMENTS DES COMMANDES, DES REQUISITIONS ET LES LISTES (lot 12 du plan-9ec7f16d, 23/12/2026).
internal static partial class Programme
{
    private const int TirageCommande = 5;

    /// <summary>Les codes du lot : BORDEREAU_RIG... jusqu'a LOT2_REG_PC.</summary>
    private static readonly string[] CodesCommande =
    [
        "BORDEREAU_RIG", "RECAP_CMD", "RPT_JUGEMENT", "RPT_ORDONNANCE", "ACNF_1_IMP", "EFORMA1_3_IMP", "ACTE_1_PDF", "DASL_1_IMP", "7CNO_2_IMP", "7CNO_3_IMP", "LDAS_1_IMP", "CDAS_1_IMP",
        "LOT2_CCREAN_LST_CONT", "LOT2_JUG_CO_LST_DOSS", "LOT2_SDCA_1_LST_DOSS", "LOT2_SRBE_1_LST_DOSS", "FIMP_RELFACT_IMP", "3801_LDEPPCM", "ETCREA_Bord_3801", "LRAR_RCS", "LOT2_REG_PC",
    ];

    /// <summary>Les editions tirees au sort parmi celles dont RIG v2 a encore le document en GED : l'ordre est l'empreinte SHA-256 de l'identifiant, la requete se rejoue a l'identique.
    /// Celles des postes du greffe (DMND_NOM_UTILISATEUR « RIGAPP… », comme Outils\Repetition\Tirage.cs) et du service qui recoit les commandes d'Infogreffe (« RIGBAT… ») seulement : RIG_DEV porte aussi les essais des developpeurs.</summary>
    private static async Task<List<int>> TirerEditionsAsync(SqlConnection v2, string code, int nombre, DateTime? avant = null, bool tousPostes = false)
    {
        var tirees = new List<int>();
        await using var cmd = new SqlCommand("""
            SELECT TOP (@n) e.DMNED_ID_DMNED FROM dbo.DEMANDE_EDITION AS e JOIN dbo.GED_RIG AS g ON g.GDRG_NUM_DOCUMENT = e.DMNED_NUM_DOCUMENT_EDITION LEFT JOIN dbo.DEMANDE AS d ON d.DMND_ID_DMND = e.DMNED_ID_DMND
            WHERE (@tous = 1 OR ISNULL(d.DMND_NOM_UTILISATEUR, 'RIGAPP') LIKE 'RIGAPP%' OR d.DMND_NOM_UTILISATEUR LIKE 'RIGBAT%') AND e.DMNED_CODE_MAQUETTE = @c AND e.DMNED_DATE_CREATION >= '20250101' AND e.DMNED_DATE_CREATION < @avant AND (DATALENGTH(g.GDRG_FICHIER) > 0 OR DATALENGTH(g.GDRG_FICHIER_PDF) > 0)
            ORDER BY HASHBYTES('SHA2_256', CONVERT(varchar(12), e.DMNED_ID_DMNED))
            """, v2) { CommandTimeout = 300 };
        cmd.Parameters.AddWithValue("@n", nombre);
        cmd.Parameters.AddWithValue("@tous", tousPostes);
        cmd.Parameters.AddWithValue("@avant", avant ?? new DateTime(2100, 1, 1));
        cmd.Parameters.AddWithValue("@c", code);
        await using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync()) tirees.Add(r.GetInt32(0));
        return tirees;
    }

    private static bool SeulementCommandes => Argument("--commandes") is not null;

    /// <summary>Les documents REPORT_SQL d'une commande : cinq editions tirees au sort de chaque modele, les documents de leur groupe d'impression recopies dans une base jetable. Les donnees (chaque
    /// ligne, chaque colonne) contre le XML de RIG v2 ; le document mot a mot contre celui de la GED.</summary>
    private static async Task CommandesAsync(SqlConnection v3, SqlConnection v2, string sortie)
    {
        Console.WriteLine();
        Console.WriteLine($"=== Bordereaux, listes et etats des commandes : {TirageCommande} éditions tirées au sort par modèle");
        await using var jetable = await BaseJetable.CreerAsync("DocumentsCommande");
        await using var cn = new SqlConnection(jetable.Connexion);
        await cn.OpenAsync();
        await SqlAsync(cn, "CREATE SCHEMA v2");
        var tirage = new List<(string Code, int Id)>();
        foreach (var code in new[] { DocumentsCommande.Bordereau, DocumentsCommande.Liste, "RPT_JUGEMENT", "RPT_ORDONNANCE" })
        {
            var tirees = await TirerEditionsAsync(v2, code, TirageCommande);
            // Un tirage vide se dit : RIG_DEV n'a garde aucun document des deux etats, les deux autres modeles en ont.
            // RPT_JUGEMENT se compare alors dans RIG_RECETTE (JugementsDeRecetteAsync).
            if (tirees.Count == 0) Exiger(code.StartsWith("RPT_", StringComparison.Ordinal), $"{code} : aucun document de RIG v2 à comparer dans RIG_DEV");
            tirage.AddRange(tirees.Select(id => (code, id)));
        }
        var ids = string.Join(", ", tirage.Select(t => t.Id));
        await RecopierAsync(v2, $"""
            SELECT * FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMNED IN ({ids})
               OR DMNED_NUM_GROUPE IN (SELECT DMNED_NUM_GROUPE FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMNED IN ({ids}) AND DMNED_NUM_GROUPE <> '')
            """, cn, "edi.Edition");
        using var word = new LecteurWord();
        foreach (var par in tirage.GroupBy(t => t.Code))
        {
            var identiques = 0;
            foreach (var (code, id) in par) if (await UneCommandeAsync(cn, v3, v2, word, code, id, sortie)) identiques++;
            Exiger(identiques >= par.Count() * 0.9, $"{par.Key} : {identiques}/{par.Count()} éditions tirées au sort identiques à RIG v2, données et document");
        }
        await JugementsDeRecetteAsync(v3, word, sortie);
    }

    private const string RigRecette = "Server=SQL-DEV\\DEV;Database=RIG_RECETTE;Integrated Security=True;TrustServerCertificate=True;ApplicationIntent=ReadOnly;Connect Timeout=20";

    /// <summary>RPT_JUGEMENT : RIG_DEV n'a plus aucun document de ce modele (archives dans EDITION_LOT2, ou jamais produits en 2026) ; RIG_RECETTE, l'autre base de developpement, garde ceux des
    /// commandes de decembre 2024. Son modele, son greffe et ses images viennent d'elle : la V3 fabrique le document du meme greffe, des memes parametres.</summary>
    private static async Task JugementsDeRecetteAsync(SqlConnection v3, LecteurWord word, string sortie)
    {
        const string code = "RPT_JUGEMENT";
        await using var recette = new SqlConnection(RigRecette);
        await recette.OpenAsync();
        // Le numero d'edition dit l'age : seules les dernieres ont encore leur fichier. Le plan de la base ne finit pas en vingt secondes si on lui demande la GED d'abord.
        var ids = new List<int>();
        await using (var cmd = new SqlCommand("""
            SELECT x.Id FROM (SELECT TOP (200) DMNED_ID_DMNED Id, DMNED_NUM_DOCUMENT_EDITION Document FROM dbo.DEMANDE_EDITION WHERE DMNED_CODE_MAQUETTE = @c AND DMNED_NUM_DOCUMENT_EDITION IS NOT NULL ORDER BY DMNED_ID_DMNED DESC) AS x
            JOIN dbo.GED_RIG AS g ON g.GDRG_NUM_DOCUMENT = x.Document WHERE DATALENGTH(g.GDRG_FICHIER) > 0 ORDER BY HASHBYTES('SHA2_256', CONVERT(varchar(12), x.Id))
            """, recette) { CommandTimeout = 180 })
        {
            cmd.Parameters.AddWithValue("@c", code);
            await using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync()) ids.Add(r.GetInt32(0));
        }
        var nombre = ids.Count;
        ids = [.. ids.Take(TirageCommande)];
        if (ids.Count == 0) { Exiger(false, $"{code} : RIG_RECETTE n'a plus de document à comparer"); return; }
        await using var jetable = await BaseJetable.CreerAsync("JugementsRecette");
        await using var cn = new SqlConnection(jetable.Connexion);
        await cn.OpenAsync();
        foreach (var schema in new[] { "v2", "ref", "rcs" }) await SqlAsync(cn, $"CREATE SCHEMA {schema}");
        foreach (var table in new[] { "ref.Greffe", "ref.TypeGreffe", "ref.InformationGreffe" }) await RecopierAsync(v3, $"SELECT * FROM {table}", cn, table);
        await SqlAsync(cn, $"UPDATE ref.InformationGreffe SET CodeGreffe = '{await ScalaireAsync(recette, "SELECT CODE_GREFFE_POURADRESSE FROM dbo.INFO_GREFFE")}'");
        // Colonnes nommees : RIG_RECETTE n'a pas DEMANDE_EDITION_IMPRESSION_DIFFEREE, que l'import joint pour la date voulue.
        await RecopierAsync(recette, $"SELECT {string.Join(", ", RigV3.Serveur.Import.Editions.Edition.Colonnes.Select(c => c.V2))} FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMNED IN ({string.Join(", ", ids)})", cn, "edi.Edition");
        await RecopierDemandesAsync(recette, cn, $"DMND_ID_DMND IN (SELECT DMNED_ID_DMND FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMNED IN ({string.Join(", ", ids)}))");
        await RecopierAsync(recette, LiensDuJeu.NomDuGreffeDeV2, cn, "ref.NomDuGreffe");
        await SqlAsync(cn, $"UPDATE g SET {string.Join(", ", Maquettes.DuGreffe.Select(c => $"{c.V3} = n.{c.V3}"))} FROM ref.InformationGreffe AS g CROSS JOIN ref.NomDuGreffe AS n");
        await RecopierAsync(recette, "SELECT * FROM dbo.ELEMENT_FUSION", cn, "edi.ElementFusion");
        await RecopierAsync(recette, $"SELECT * FROM dbo.MAQUETTE WHERE MQTT_CODE_MAQUETTE = '{code}'", cn, "edi.Maquette");
        await RecopierAsync(recette, $"""
            SELECT GDRG_NUM_DOCUMENT, GDRG_NOM_FICHIER, GDRG_FICHIER FROM dbo.GED_RIG
            WHERE GDRG_NUM_DOCUMENT IN (SELECT ELMFS_NUM_DOCUMENT FROM dbo.ELEMENT_FUSION) OR GDRG_NUM_DOCUMENT IN (SELECT MQTT_NUM_DOCUMENT FROM dbo.MAQUETTE WHERE MQTT_CODE_MAQUETTE = '{code}')
            """, cn, "v2.GED_RIG");
        var identiques = 0;
        foreach (var id in ids) if (await UneCommandeAsync(cn, cn, recette, word, code, id, sortie)) identiques++;
        Exiger(identiques >= ids.Count * 0.9, $"{code} : {identiques}/{ids.Count} éditions de RIG_RECETTE tirées au sort parmi {nombre} identiques à RIG v2, données et document");
    }

    /// <summary>La liste des creances contestees : cinq editions tirees au sort parmi celles dont le flux est encore en GED. L'agent choisit les creances et leur ordre : ce sont les affaires du flux
    /// de RIG v2 ; tout le reste de la ligne (creancier, adresse, montants, observations, page) est relu par la V3 dans une base jetable, puis le document est fait de SON flux.</summary>
    private static async Task CreancesContesteesAsync(SqlConnection v3, SqlConnection v2, string sortie)
    {
        const string code = "LOT2_CCREAN_LST_CONT";
        Console.WriteLine();
        Console.WriteLine($"=== {code} : le flux écrit par la V3 contre celui de RIG v2, éditions tirées au sort");
        var tirees = new List<(int Id, string Flux, List<string> Roles)>();
        foreach (var id in await TirerEditionsAsync(v2, code, 40))
        {
            var numero = await ScalaireAsync(v2, $"SELECT CONVERT(varchar(64), DMNED_NUM_DOCUMENT_FLUX) FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMNED = {id}") as string;
            if (numero is null || await FichierGedAsync(v2, numero) is not { } fichier || FusionAspose.Flux(fichier) is not { } xml) continue;
            // Une affaire supprimee ou renumerotee dans RIG_DEV depuis ne peut plus se relire : l'edition est dite, et la suivante du tirage la remplace.
            var presentes = new List<string>();
            foreach (var ligne in Lignes(xml).Skip(1))
                if (await ScalaireAsync(v2, $"SELECT TOP (1) INSTN_ID_INSTN FROM dbo.INSTANCE WHERE INSTN_NUM_ROLE = '{ligne["NumRole"]}' AND INSTN_ID_CRTRA IS NOT NULL") is not null) presentes.Add(ligne["NumRole"]);
            if (presentes.Count < Lignes(xml).Count - 1)
            {
                Console.WriteLine($"INFO  : {code} {id} : écartée, {Lignes(xml).Count - 1 - presentes.Count} de ses {Lignes(xml).Count - 1} affaires ne sont plus dans RIG_DEV ({string.Join(", ", Lignes(xml).Skip(1).Select(l => l["NumRole"]).Except(presentes).Take(4))})");
                continue;
            }
            tirees.Add((id, xml, [.. Lignes(xml).Skip(1).Select(l => l["NumRole"])]));
            if (tirees.Count == TirageCommande) break;
        }
        await using var jetable = await BaseJetable.CreerAsync("CreancesContestees");
        await using var cn = new SqlConnection(jetable.Connexion);
        await cn.OpenAsync();
        foreach (var schema in new[] { "v2", "ref", "rcs" }) await SqlAsync(cn, $"CREATE SCHEMA {schema}");
        foreach (var table in new[] { "ref.Civilite", "ref.TypeVoie", "ref.Pays", "ref.Greffe", "ref.TypeGreffe", "ref.InformationGreffe" }) await RecopierAsync(v3, $"SELECT * FROM {table}", cn, table);
        var instances = $"SELECT INSTN_ID_INSTN FROM dbo.INSTANCE WHERE INSTN_NUM_ROLE IN ({string.Join(", ", tirees.SelectMany(t => t.Roles).Select(r => $"'{r}'"))})";
        await RecopierAsync(v2, $"SELECT * FROM dbo.INSTANCE WHERE INSTN_ID_INSTN IN ({instances})", cn, "pcol.Instance");
        await RecopierAsync(v2, $"SELECT * FROM dbo.PARTIE WHERE PRT_ID_INSTN IN ({instances})", cn, "pcol.PartieNommee");
        await RecopierAsync(v2, $"SELECT * FROM dbo.CREANCE_TRANSITOIRE WHERE CRTRA_ID_CRTRA IN (SELECT INSTN_ID_CRTRA FROM dbo.INSTANCE WHERE INSTN_ID_INSTN IN ({instances}))", cn, "pcol.CreanceRecue");
        await RecopierAsync(v2, AdressesV2($"SELECT PRT_ID_ADRBS FROM dbo.PARTIE WHERE PRT_ID_INSTN IN ({instances})"), cn, "rcs.Adresse");
        var maquette = (await FusionAspose.MaquetteAsync(v3, code, CancellationToken.None))!;
        using var word = new LecteurWord();
        var identiques = 0;
        foreach (var (id, xmlV2, roles) in tirees)
        {
            var creation = (DateTime)(await ScalaireAsync(v2, $"SELECT DMNED_DATE_CREATION FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMNED = {id}"))!;
            await SqlAsync(cn, $"UPDATE ref.InformationGreffe SET CodeGreffe = '{GreffeDeLEpoque(creation)}'");
            var ids = new List<int>();
            foreach (var role in roles) ids.Add((int)(await ScalaireAsync(cn, $"SELECT TOP (1) Id FROM pcol.Instance WHERE NumeroRole = '{role}' AND IdCreanceTransitoire IS NOT NULL ORDER BY Id DESC"))!);
            var xmlV3 = await ListeCreancesContestees.FluxAsync(cn, null, ids, CancellationToken.None);
            var ecarts = new List<string>();
            var (attendu, lu) = (Lignes(xmlV2), Lignes(xmlV3));
            foreach (var (a, l, rang) in attendu.Zip(lu, Enumerable.Range(1, attendu.Count)))
                ecarts.AddRange(a.Where(c => l.GetValueOrDefault(c.Key) != c.Value).Select(c => $"ligne {rang} {c.Key} V2 « {c.Value} » V3 « {l.GetValueOrDefault(c.Key)} »"));
            if (attendu.Count != lu.Count) ecarts.Add($"{attendu.Count} lignes V2, {lu.Count} V3");
            var numero = (string)(await ScalaireAsync(v2, $"SELECT CONVERT(varchar(64), DMNED_NUM_DOCUMENT_EDITION) FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMNED = {id}"))!;
            var docV2 = (await DocumentV2Async(v2, numero))!;
            var docV3 = FusionAspose.Fusionner(maquette, xmlV3);
            await File.WriteAllBytesAsync(Path.Combine(sortie, $"{code}-{id}-v2.docx"), docV2);
            await File.WriteAllBytesAsync(Path.Combine(sortie, $"{code}-{id}-v3.docx"), docV3);
            var (texteV2, texteV3) = (word.Lire(docV2, Suffixe(docV2)), word.Lire(docV3, ".docx"));
            if (texteV2 is null || texteV3 is null) ecarts.Add("Word ne lit pas un des documents");
            else if (Ecarts(texteV2.SelectMany(Mots), texteV3.SelectMany(Mots)) is var (manquent, deTrop, _) && manquent.Count + deTrop.Count > 0)
                ecarts.Add($"document : manquent {string.Join(", ", manquent.Take(12))} ; en trop {string.Join(", ", deTrop.Take(12))}");
            if (ecarts.Count == 0) identiques++;
            Console.WriteLine($"INFO  : {code} {id} : {(ecarts.Count == 0 ? $"identique ({attendu.Count - 1} créances)" : string.Join(" ; ", ecarts.Take(6)))}");
        }
        Exiger(tirees.Count > 0 && identiques >= tirees.Count * 0.9, $"{code} : {identiques}/{tirees.Count} éditions tirées au sort identiques à RIG v2, flux et document");

        // Les champs de la page d'abord, puis une ligne par creance.
        static List<Dictionary<string, string>> Lignes(string xml)
        {
            var doc = new System.Xml.XmlDocument();
            doc.LoadXml(xml);
            static string Net(string s) => System.Net.WebUtility.HtmlDecode(s).Replace("\r\n", " ", StringComparison.Ordinal).Replace('\n', ' ').Trim();
            var page = doc.SelectNodes("//ChampsSimples/item")!.Cast<System.Xml.XmlElement>().ToDictionary(i => i.GetAttribute("key"), i => Net(i.GetAttribute("value")));
            page["NumRole"] = "";
            return [page, .. doc.SelectNodes("//items/CreanceAspose")!.Cast<System.Xml.XmlElement>().Select(l => l.Attributes.Cast<System.Xml.XmlAttribute>().ToDictionary(a => a.Name, a => Net(a.Value)))];
        }
    }

    /// <summary>La liste des depots PC crees en masse : cinq editions tirees au sort ; ses depots relus par la V3 dans une base jetable, son PDF contre le document Word de RIG v2 (mis en PDF par
    /// Word), ligne a ligne puis mot a mot.</summary>
    private static async Task ListeDepotsPcAsync(SqlConnection v2, string sortie)
    {
        const string code = "3801_LDEPPCM";
        Console.WriteLine();
        Console.WriteLine($"=== {code} : la liste des dépôts PC créés en masse, éditions tirées au sort");
        var ids = await TirerEditionsAsync(v2, code, TirageCommande);
        await using var jetable = await BaseJetable.CreerAsync("ListeDepotsPc");
        await using var cn = new SqlConnection(jetable.Connexion);
        await cn.OpenAsync();
        await SqlAsync(cn, "CREATE SCHEMA v2");
        await RecopierAsync(v2, $"SELECT * FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMNED IN ({string.Join(", ", ids)})", cn, "edi.Edition");
        var editions = new List<MoteurModelesHtml.Edition>();
        foreach (var id in ids) editions.Add((await MoteurModelesHtml.EditionAsync(cn, id, CancellationToken.None, type: "FUSION_CRYSTAL"))!);
        var sources = string.Join(", ", editions.SelectMany(e => Regex.Matches(e.Parametres["SQL"], "'[0-9A-F-]{36}'").Select(m => m.Value)).Distinct());
        await RecopierAsync(v2, $"SELECT * FROM dbo.DEPOT_PC WHERE DPTPC_NUMERO_SOURCE IN ({sources})", cn, "pcol.DepotProcedure");
        await RecopierAsync(v2, $"SELECT * FROM dbo.EVENEMENT_PROCEDURE WHERE EVNPR_ID_EVNPR IN (SELECT DPTPC_ID_EVNPR FROM dbo.DEPOT_PC WHERE DPTPC_NUMERO_SOURCE IN ({sources}))", cn, "pcol.Evenement");
        await RecopierAsync(v2, $"SELECT * FROM dbo.PROCEDURE_COLLECTIVE WHERE PRCLL_ID_PRCLL IN (SELECT e.EVNPR_ID_PRCLL FROM dbo.EVENEMENT_PROCEDURE AS e JOIN dbo.DEPOT_PC AS d ON d.DPTPC_ID_EVNPR = e.EVNPR_ID_EVNPR WHERE d.DPTPC_NUMERO_SOURCE IN ({sources}))", cn, "pcol.ProcedureCollective");
        var identiques = 0;
        foreach (var e in editions)
        {
            var date = await DateDocumentV2Async(v2, e.NumeroDocument!);
            var depots = await ListeDepotsPc.DepotsAsync(cn, e.Parametres["SQL"], CancellationToken.None);
            // « Visualiser » : la meme edition, videe de son document, est offerte et rendue.
            await SqlAsync(cn, $"UPDATE edi.Edition SET NumeroDocument = NULL WHERE Id = {e.Id}");
            var offerte = (await ListeDepotsPc.FabricablesAsync(cn, [e.Id], CancellationToken.None)).Contains(e.Id);
            var pdfV3 = (await ListeDepotsPc.DocumentAsync(cn, e.Id, date, CancellationToken.None))?.Contenu;
            var pdfV2 = PdfParWord((await DocumentV2Async(v2, e.NumeroDocument!))!, sortie);
            if (pdfV2 is null || pdfV3 is null || depots is null) { Console.WriteLine($"INFO  : {code} {e.Id} : un des deux documents manque"); continue; }
            await File.WriteAllBytesAsync(Path.Combine(sortie, $"{code}-{e.Id}-v2.pdf"), pdfV2);
            await File.WriteAllBytesAsync(Path.Combine(sortie, $"{code}-{e.Id}-v3.pdf"), pdfV3);
            var (motsV2, motsV3) = (MotsPdf(pdfV2), MotsPdf(pdfV3));
            // Les lignes du tableau, dans l'ordre : la date, la procedure et le depot sur la meme ligne (sans les espaces : une affaire longue touche la colonne d'a cote dans le document de RIG v2).
            static List<string> Lignes(List<Mot> mots) => [.. LignesDe(mots).Select(l => string.Join(' ', l.Mots.Select(m => m.Texte))).Where(l => Regex.IsMatch(l, @"^\d\d/\d\d/\d{4} \d{4}")).Select(l => l.Replace(" ", ""))];
            var (manquent, deTrop, mots) = Ecarts(motsV2.Select(m => m.Texte), motsV3.Select(m => m.Texte));
            var ecart = (Lignes(motsV2).SequenceEqual(Lignes(motsV3)) ? "" : $"lignes : V2 {Lignes(motsV2).Count}, V3 {Lignes(motsV3).Count}, première différence « {Lignes(motsV2).Except(Lignes(motsV3)).FirstOrDefault()} » ; ")
                        + (manquent.Count + deTrop.Count == 0 ? "" : $"manquent {string.Join(", ", manquent.Take(12))} ; en trop {string.Join(", ", deTrop.Take(12))}") + (offerte ? "" : " ; non offerte à Visualiser");
            if (ecart.Length == 0) identiques++;
            Console.WriteLine($"INFO  : {code} {e.Id} : {(ecart.Length == 0 ? $"identique ({depots.Count} dépôts, {mots} mots)" : ecart)}");
        }
        Exiger(ids.Count > 0 && identiques >= ids.Count * 0.9, $"{code} : {identiques}/{ids.Count} éditions tirées au sort identiques à RIG v2");
    }

    /// <summary>Un document Word de Crystal mis en PDF par le Word du poste : ses cadres ne se lisent pas paragraphe par paragraphe.</summary>
    private static byte[]? PdfParWord(byte[] doc, string dossier)
    {
        var fichier = Path.Combine(dossier, $"v2-{Guid.NewGuid():N}.doc");
        File.WriteAllBytes(fichier, doc);
        byte[]? pdf = null;
        var fil = new Thread(() =>
        {
            dynamic? word = null;
            try
            {
                word = RigV3Desktop.Pont.WordProtege.Creer(Type.GetTypeFromProgID("Word.Application")!);
                dynamic d = RigV3Desktop.Pont.WordProtege.Ouvrir((object)word, fichier);
                d.SaveAs2(Path.ChangeExtension(fichier, ".pdf"), 17);
                d.Close(0);
                pdf = File.ReadAllBytes(Path.ChangeExtension(fichier, ".pdf"));
            }
            catch (System.Runtime.InteropServices.COMException e) { Console.WriteLine($"       (Word : {e.Message})"); }
            finally { try { word?.Quit(0); } catch (System.Runtime.InteropServices.COMException) { } }
        });
        fil.SetApartmentState(ApartmentState.STA);
        fil.Start();
        fil.Join();
        File.Delete(fichier);
        File.Delete(Path.ChangeExtension(fichier, ".pdf"));
        return pdf;
    }

    private static async Task<bool> UneCommandeAsync(SqlConnection cn, SqlConnection v3, SqlConnection v2, LecteurWord word, string code, int id, string sortie)
    {
        var ct = CancellationToken.None;
        var e = (await MoteurModelesHtml.EditionAsync(cn, id, ct, type: EtatsCommande.TypeGeneration))!;
        var modele = (await MoteurModelesHtml.ModeleAsync(v3, code, ct, MoteurModelesHtml.Origine))!;
        var liste = DocumentsCommande.Modeles.Contains(code);
        if ((liste ? await DocumentsCommande.FluxAsync(cn, e, ct) : EtatsCommande.Flux(e)) is not { } flux) { Console.WriteLine($"INFO  : {code} {id} : requête non reconnue"); return false; }
        static List<string> Lignes(System.Xml.XmlDocument x) => [.. x.DocumentElement!.ChildNodes.OfType<System.Xml.XmlElement>().Where(l => l.LocalName != "Schema")
            .Select(l => string.Join(" ; ", l.Attributes.Cast<System.Xml.XmlAttribute>().Where(a => !a.Name.StartsWith("xmlns", StringComparison.Ordinal)).Select(a => $"{a.Name}={a.Value}")))];
        var fluxV2 = await FluxV2Async(v2, id);
        var ecarts = new List<string>();
        if (fluxV2 is null) ecarts.Add("RIG v2 n'a plus le XML");
        else if (!Lignes(fluxV2).SequenceEqual(Lignes(flux))) ecarts.Add($"données : V2 {string.Join(" | ", Lignes(fluxV2).Except(Lignes(flux)))} ; V3 {string.Join(" | ", Lignes(flux).Except(Lignes(fluxV2)))}");
        var docV2 = (await DocumentV2Async(v2, e.NumeroDocument!))!;
        var date = await DateDocumentV2Async(v2, e.NumeroDocument!);
        var rempli = liste ? DocumentsCommande.Remplir(modele, flux, e.Parametres) : EtatsCommande.Remplir(modele, e.Parametres)!;
        var docV3 = MoteurModelesHtml.Fabriquer(rempli, DocumentsCommande.SansEtape, await MoteurModelesHtml.ContexteAsync(v3, e, date, ct)).Octets;
        await File.WriteAllBytesAsync(Path.Combine(sortie, $"{code}-{id}-v2.doc"), docV2);
        await File.WriteAllBytesAsync(Path.Combine(sortie, $"{code}-{id}-v3.doc"), docV3);
        var texteV2 = word.Lire(docV2, ".doc");
        var images = word.Images;
        var texteV3 = word.Lire(docV3, ".doc");
        if (texteV2 is null || texteV3 is null) { Console.WriteLine($"INFO  : {code} {id} : Word ne lit pas un des documents"); return false; }
        var (manquent, deTrop, mots) = Ecarts(texteV2.SelectMany(Mots), texteV3.SelectMany(Mots));
        if (manquent.Count + deTrop.Count > 0) ecarts.Add($"document : manquent {string.Join(", ", manquent.Take(12))} ; en trop {string.Join(", ", deTrop.Take(12))}");
        if (images != word.Images) ecarts.Add($"images : {images} V2, {word.Images} V3");
        Console.WriteLine($"INFO  : {code} {id} : {(ecarts.Count == 0 ? $"identique ({flux.DocumentElement!.ChildNodes.Count} lignes, {mots} mots, {images} images)" : string.Join(" -- ", ecarts))}");
        return ecarts.Count == 0;
    }

    /// <summary>« --tirage-commande[=CODES] » : ce que RIG_DEV garde de chaque code, et ses editions tirees au sort avec leurs documents, ranges dans <paramref name="sortie"/>.</summary>
    private static async Task<int> TirageCommandeAsync(SqlConnection v2, string sortie)
    {
        using var word = new LecteurWord();
        var codes = Argument("--tirage-commande=")?.Split('=', 2)[1].Split(',') ?? CodesCommande;
        foreach (var code in codes)
        {
            Console.WriteLine($"=== {code}");
            await using (var cmd = new SqlCommand("""
                SELECT ISNULL(e.DMNED_TYPE_GENERATION, ''), ISNULL(e.DMNED_CODE_PROCESSUS, ''), ISNULL(d.DMND_CODE_PROSS, ''), LEFT(ISNULL(d.DMND_NOM_UTILISATEUR, ''), 6), COUNT(*),
                       SUM(CASE WHEN e.DMNED_NUM_DOCUMENT_EDITION IS NULL THEN 0 ELSE 1 END), SUM(CASE WHEN DATALENGTH(g.GDRG_FICHIER) > 0 OR DATALENGTH(g.GDRG_FICHIER_PDF) > 0 THEN 1 ELSE 0 END),
                       SUM(CASE WHEN DATALENGTH(x.GDRG_FICHIER) > 0 THEN 1 ELSE 0 END), MIN(e.DMNED_DATE_CREATION), MAX(e.DMNED_DATE_CREATION)
                FROM dbo.DEMANDE_EDITION AS e LEFT JOIN dbo.DEMANDE AS d ON d.DMND_ID_DMND = e.DMNED_ID_DMND LEFT JOIN dbo.GED_RIG AS g ON g.GDRG_NUM_DOCUMENT = e.DMNED_NUM_DOCUMENT_EDITION
                LEFT JOIN dbo.GED_RIG AS x ON x.GDRG_NUM_DOCUMENT = e.DMNED_NUM_DOCUMENT_FLUX
                WHERE e.DMNED_CODE_MAQUETTE = @c AND e.DMNED_DATE_CREATION >= '20250101'
                GROUP BY e.DMNED_TYPE_GENERATION, e.DMNED_CODE_PROCESSUS, d.DMND_CODE_PROSS, LEFT(ISNULL(d.DMND_NOM_UTILISATEUR, ''), 6) ORDER BY COUNT(*) DESC
                """, v2) { CommandTimeout = 300 })
            {
                cmd.Parameters.AddWithValue("@c", code);
                await using var r = await cmd.ExecuteReaderAsync();
                while (await r.ReadAsync())
                    Console.WriteLine($"  {r[4],6} generation « {r[0]} » processus « {r[1]} » demande « {r[2]} » poste « {r[3]} » : {r[5]} produites, {r[6]} document(s) en GED, {r[7]} flux ; {r[8]:dd/MM/yyyy} au {r[9]:dd/MM/yyyy}");
            }
            foreach (var id in await TirerEditionsAsync(v2, code, TirageCommande))
            {
                var texte = new StringBuilder();
                string? document = null, flux = null;
                await using (var cmd = new SqlCommand("SELECT * FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMNED = @i", v2))
                {
                    cmd.Parameters.AddWithValue("@i", id);
                    await using var r = await cmd.ExecuteReaderAsync();
                    if (await r.ReadAsync())
                        for (var i = 0; i < r.FieldCount; i++)
                        {
                            if (r.IsDBNull(i)) continue;
                            texte.AppendLine($"{r.GetName(i)} = {r[i]}");
                            if (r.GetName(i) == "DMNED_NUM_DOCUMENT_EDITION") document = r[i].ToString();
                            if (r.GetName(i) == "DMNED_NUM_DOCUMENT_FLUX") flux = r[i].ToString();
                        }
                }
                var nom = $"{NomSur(code)}-{id}";
                await File.WriteAllTextAsync(Path.Combine(sortie, nom + ".txt"), texte.ToString());
                var octets = document is null ? null : await DocumentV2Async(v2, document);
                if (octets is not null) await File.WriteAllBytesAsync(Path.Combine(sortie, nom + Suffixe(octets)), octets);
                if (octets is not null && (Suffixe(octets) == ".pdf" ? null : word.Lire(octets, Suffixe(octets))) is { } lu)
                    await File.WriteAllLinesAsync(Path.Combine(sortie, nom + ".lu"), lu);
                var donnees = flux is null ? null : await DocumentV2Async(v2, flux);
                if (donnees is not null) await File.WriteAllBytesAsync(Path.Combine(sortie, nom + "-flux.xml"), donnees);
                Console.WriteLine($"  tiree {id} : document {octets?.Length ?? 0} octets {(octets is null ? "" : Suffixe(octets))}, flux {donnees?.Length ?? 0}");
            }
        }
        Console.WriteLine($"Fichiers : {sortie}");
        return 0;
    }

    /// <summary>« --modele-commande=CODES » : les modeles de la base V3, decompresses, et les familles de requetes des editions depuis 2025 (la requete sans son numero de commande).</summary>
    private static async Task<int> ModelesCommandeAsync(SqlConnection v3, SqlConnection v2, string sortie)
    {
        foreach (var code in Argument("--modele-commande=")!.Split('=', 2)[1].Split(','))
        {
            var m = await MoteurModelesHtml.ModeleAsync(v3, code, CancellationToken.None, MoteurModelesHtml.Origine);
            if (m is null) Console.WriteLine($"{code} : modele absent de la base V3");
            else
            {
                await File.WriteAllTextAsync(Path.Combine(sortie, code + ".ht2.htm"), m.Corps);
                if (m.Entete is not null) await File.WriteAllTextAsync(Path.Combine(sortie, code + ".entete.htm"), m.Entete);
                Console.WriteLine($"{code} : {m.Corps.Length} caracteres, entete {m.Entete?.Length ?? 0}, {m.Fichiers.Count} fichier(s)");
            }
            var familles = new Dictionary<string, int>();
            await using var cmd = new SqlCommand("SELECT CONVERT(nvarchar(max), DMNED_PARAMETRE_GENERATION) FROM dbo.DEMANDE_EDITION WHERE DMNED_CODE_MAQUETTE = @c AND DMNED_DATE_CREATION >= '20250101'", v2) { CommandTimeout = 300 };
            cmd.Parameters.AddWithValue("@c", code);
            await using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync())
            {
                var p = MoteurModelesHtml.ListeParametres(r.IsDBNull(0) ? "" : r.GetString(0));
                var cle = string.Join(' ', p.Keys) + "\n" + Regex.Replace(p.GetValueOrDefault("REQUETE_SQL") ?? p.GetValueOrDefault("SQL") ?? "", @"'NUMERO_COMMANDE'\)='[^']*'", "'NUMERO_COMMANDE')='#'", RegexOptions.IgnoreCase);
                familles[cle] = familles.GetValueOrDefault(cle) + 1;
            }
            Console.WriteLine($"  {familles.Count} famille(s)");
            await File.WriteAllLinesAsync(Path.Combine(sortie, code + ".familles.txt"), familles.OrderByDescending(f => f.Value).Select(f => $"{f.Value} : {f.Key}\n"));
        }
        Console.WriteLine($"Fichiers : {sortie}");
        return 0;
    }

    private static string Suffixe(byte[] o) => o.AsSpan().StartsWith("%PDF"u8) ? ".pdf" : o is [(byte)'P', (byte)'K', ..] ? ".docx" : ".doc";
}
