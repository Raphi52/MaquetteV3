using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using RigV3.Base;
using RigV3.Serveur.Socle.AnalyseDepots;
using RigV3.Serveur.Socle.Editions;
using RigV3Desktop.Pont;
using UglyToad.PdfPig;

// L'IMPRIMÉ POSTAL 3801_JLRAR (4435276) : le code-barres se lit-il sur la page produite ?
// Ni le texte du DOC ni le flux de fusion ne le prouvent : la page convertie par Word est
// rendue en image par PDFium, puis lue par un décodeur Code 128 écrit d'après la table des
// motifs de la norme (ISO/IEC 15417, recopiée de en.wikipedia.org/wiki/Code_128), sans
// passer par FluxLrar.CodeBarre ni par la police. Le lecteur est étalonné sur un code dessiné
// par Word lui-même (champ DISPLAYBARCODE), d'un numéro fictif.
// Mesuré le 20/12/2026 sur ce poste, V2 et V3 identiques : la police « Code 128 amitel »
// est absente (ni C:\Windows\Fonts ni le registre des polices, ni D:\RigApplication\Source,
// ni C:\RIG, ni l'historique git de RigApplication, ni la GED de RIG_DEV : 276 096 DOC,
// 2 HTML, 0 PDF) ; Word remplace ses 39 caractères (3 codes de 13) par Symbol 48 pt ;
// 0 code lisible. Débordement : la maquette déclare un tableau ajustable de 608,35 pt pour
// une page de 595,3 pt sans marge ; les glyphes Symbol l'étirent jusqu'à 918 pt et poussent
// hors page la colonne de droite (adresse, numéro en clair, code). Même DOC V3, code passé
// dans une police étroite par Word : 0 caractère hors page, texte jusqu'à 543 pt.
// Depuis le 23/12/2026 (lot 8 du plan-9ec7f16d) la V3 dessine les barres elle-même
// (CodeBarre128) : elle est lue 3 fois sur 3, dans le courrier Word et dans le PDF du
// serveur. RIG v2, lui, reste illisible sur ce poste : le contrôle le constate toujours.
internal static partial class Programme
{
    private static bool SeulementImprimeLrar => Environment.GetCommandLineArgs().Contains("--imprime-lrar");

    private const string PoliceCode = "Code 128 amitel";
    // Numéros fictifs : aucun numéro réel n'est écrit ni affiché.
    private const string NumeroFictif = "2C00000000017", AutreNumeroFictif = "2C00000000024";

    private static readonly string[] Motifs128 =
    [
        "212222", "222122", "222221", "121223", "121322", "131222", "122213", "122312", "132212", "221213",
        "221312", "231212", "112232", "122132", "122231", "113222", "123122", "123221", "223211", "221132",
        "221231", "213212", "223112", "312131", "311222", "321122", "321221", "312212", "322112", "322211",
        "212123", "212321", "232121", "111323", "131123", "131321", "112313", "132113", "132311", "211313",
        "231113", "231311", "112133", "112331", "132131", "113123", "113321", "133121", "313121", "211331",
        "231131", "213113", "213311", "213131", "311123", "311321", "331121", "312113", "312311", "332111",
        "314111", "221411", "431111", "111224", "111422", "121124", "121421", "141122", "141221", "112214",
        "112412", "122114", "122411", "142112", "142211", "241211", "221114", "413111", "241112", "134111",
        "111242", "121142", "121241", "114212", "124112", "124211", "411212", "421112", "421211", "212141",
        "214121", "412121", "111143", "111341", "131141", "114113", "114311", "411113", "411311", "113141",
        "114131", "311141", "411131", "211412", "211214", "211232",
    ];
    private const string Arret128 = "2331112";

    internal sealed record CodeLu(string Texte, int Page, int Debut, int Fin);

    internal sealed record LecturePostale(IReadOnlyList<CodeLu> Codes, int HorsPage, IReadOnlyList<string> Raisons)
    {
        public bool Prouvee => Raisons.Count == 0;
    }

    /// <summary>Appelé par CourrierLrarAsync sur les deux PDF convertis par le même Word.</summary>
    private static async Task LectureImprimeAsync(SqlConnection v3, SqlConnection v2, MoteurModelesHtml.Modele maquette,
        string numeroAvant, byte[] pdfV2, byte[] pdfV3)
    {
        EtalonnerLecteur();
        // Attribution unique : la fabrication n'a pas tiré de second numéro.
        var numero = await NumeroAttribueAsync(v3, "v2");
        Exiger(numero.Length > 0 && numero == numeroAvant && numero == await NumeroAttribueAsync(v2, "dbo")
               && await LignesLrarAsync(v3, numero) == 1,
            "LRAR 4435276 : numéro attribué inchangé après fabrication, identique à RIG_DEV, une seule ligne LRAR_INFOS");

        var attendus = Regex.Matches(maquette.Corps, Regex.Escape(PoliceCode)).Count - 1; // moins la déclaration @font-face
        Exiger(attendus == 3, $"LRAR 4435276 : {attendus} codes-barres déclarés par la maquette");
        var v3Lu = JugerImprime(pdfV3, numero, attendus);
        var v2Lu = JugerImprime(pdfV2, numero, attendus);
        Console.WriteLine($"LRAR 4435276 : V3 {v3Lu.Codes.Count}/{attendus} codes lus sur l'image, {v3Lu.HorsPage} caractères hors page, refus : {string.Join(" ; ", v3Lu.Raisons)}");
        Console.WriteLine($"LRAR 4435276 : V2 {v2Lu.Codes.Count}/{attendus} codes lus sur l'image, {v2Lu.HorsPage} caractères hors page, refus : {string.Join(" ; ", v2Lu.Raisons)}");
        LocaliserDebordement(maquette, pdfV3);
        Exiger(v3Lu.Prouvee, $"LRAR 4435276 : {v3Lu.Codes.Count}/{attendus} codes lus sur la page, égaux au numéro attribué, rien hors page ({string.Join(" ; ", v3Lu.Raisons)})");
        // RIG v2 dépend de la police : sans elle, son propre document reste illisible ici. Avec elle, il se lit aussi.
        Exiger(v2Lu.Prouvee || v2Lu.Raisons.Any(r => r.StartsWith("police substituée", StringComparison.Ordinal)),
            "LRAR 4435276 : le DOC de RIG v2 se lit, ou la police du poste manque");
        await PdfServeurAsync(v3, numero);
        await TirageImprimesAsync(v3, v2);
        CodesRefuses(numero);
    }

    private const int TirageImprimes = 5;
    private static readonly DateTime PassageDocx = new(2026, 9, 1);

    /// <summary>Ce que l'imprimé lit d'une procédure, recopié de RIG_DEV au modèle de la V3 ; tout le reste (maquette, greffe, références) est la base V3.</summary>
    private static readonly (string Table, string Requete)[] SourcesImprime =
    [
        ("v2.DEMANDE_EDITION", "SELECT * FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMNED IN ({0})"),
        ("v2.DEMANDE", "SELECT * FROM dbo.DEMANDE WHERE DMND_ID_DMND IN (SELECT DMNED_ID_DMND FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMNED IN ({0}))"),
        ("v2.DOSSIER_DEMANDE", "SELECT * FROM dbo.DOSSIER_DEMANDE WHERE DSSDM_ID_DMND IN (SELECT DMNED_ID_DMND FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMNED IN ({0}))"),
        ("v2.EVENEMENT_PROCEDURE", "SELECT * FROM dbo.EVENEMENT_PROCEDURE WHERE EVNPR_NUMERO_SOURCE IN (SELECT DMNED_VALEUR_ID_SOURCE FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMNED IN ({0}))"),
        ("v2.INSTANCE", "SELECT i.* FROM dbo.INSTANCE i WHERE i.INSTN_ID_INSTN IN (SELECT v.EVNPR_ID_INSTN FROM dbo.EVENEMENT_PROCEDURE v JOIN dbo.DEMANDE_EDITION e ON e.DMNED_VALEUR_ID_SOURCE = v.EVNPR_NUMERO_SOURCE WHERE e.DMNED_ID_DMNED IN ({0}))"),
        ("v2.PROCEDURE_COLLECTIVE", "SELECT p.* FROM dbo.PROCEDURE_COLLECTIVE p WHERE p.PRCLL_ID_PRCLL IN (SELECT COALESCE(i.INSTN_ID_PRCLL, v.EVNPR_ID_PRCLL) FROM dbo.EVENEMENT_PROCEDURE v JOIN dbo.DEMANDE_EDITION e ON e.DMNED_VALEUR_ID_SOURCE = v.EVNPR_NUMERO_SOURCE LEFT JOIN dbo.INSTANCE i ON i.INSTN_ID_INSTN = v.EVNPR_ID_INSTN WHERE e.DMNED_ID_DMNED IN ({0}))"),
        ("pcol.AppelAffaire", "SELECT APPAF_ID_APPAF AS Id, APPAF_ID_INSTN AS IdInstance, APPAF_ID_ADNC AS IdAudience, APPAF_HEURE_APPEL AS HeureAppel FROM dbo.APPEL_AFFAIRE WHERE APPAF_ID_INSTN IN (SELECT v.EVNPR_ID_INSTN FROM dbo.EVENEMENT_PROCEDURE v JOIN dbo.DEMANDE_EDITION e ON e.DMNED_VALEUR_ID_SOURCE = v.EVNPR_NUMERO_SOURCE WHERE e.DMNED_ID_DMNED IN ({0}))"),
        ("pcol.Audience", "SELECT AUDNC_ID_ADNC AS Id, AUDNC_DATE AS DateAudience, AUDNC_CHAMBRE AS Chambre, AUDNC_HEURE AS Heure FROM dbo.AUDIENCE_CABINET"),
    ];

    /// <summary>Cinq imprimés tirés au sort (l'empreinte SHA-256 de leur identifiant : le tirage se rejoue) parmi tous ceux que RIG_DEV garde avec leurs
    /// données : mêmes champs, même page que le document de RIG v2, trois codes lus égaux à leur numéro. La procédure de chacun est recopiée dans une base
    /// jetable, la copie de dev n'en ayant qu'une partie.</summary>
    private static async Task TirageImprimesAsync(SqlConnection copieDev, SqlConnection v2)
    {
        var tires = new List<int>();
        var possibles = 0;
        await using (var cmd = new SqlCommand($"""
            SELECT e.DMNED_ID_DMNED FROM dbo.DEMANDE_EDITION e JOIN dbo.GED_RIG d ON d.GDRG_NUM_DOCUMENT = e.DMNED_NUM_DOCUMENT_EDITION
            JOIN dbo.GED_RIG f ON f.GDRG_NUM_DOCUMENT = e.DMNED_NUM_DOCUMENT_FLUX
            WHERE e.DMNED_CODE_MAQUETTE = @m AND e.DMNED_CODE_PROCESSUS = 'EDIT_LRAR' AND e.DMNED_DATE_CREATION >= '20250101' AND e.DMNED_ID_DMNED <= 4450607
              AND DATALENGTH(d.GDRG_FICHIER) > 0 AND DATALENGTH(f.GDRG_FICHIER) > 0
            ORDER BY HASHBYTES('SHA2_256', CONVERT(varchar(12), e.DMNED_ID_DMNED))
            """, v2) { CommandTimeout = 300 })
        {
            cmd.Parameters.AddWithValue("@m", Formulaire);
            await using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync()) { possibles++; if (tires.Count < TirageImprimes) tires.Add(r.GetInt32(0)); }
        }
        Console.WriteLine($"INFO  : tirage {Formulaire} : {possibles} imprimés depuis 2025 dont RIG_DEV garde le document et ses données ; tirés : {string.Join(", ", tires)}");
        Exiger(tires.Count == TirageImprimes, $"tirage {Formulaire} : {tires.Count} imprimés à comparer");
        await using var jetable = await BaseJetable.CreerAsync("ImprimesTires");
        await using var v3 = new SqlConnection(jetable.Connexion);
        await v3.OpenAsync();
        foreach (var schema in new[] { "v2", "soc", "pcol", "ref", "edi", "rcs", "rec" }) await new SqlCommand($"CREATE SCHEMA {schema}", v3).ExecuteNonQueryAsync();
        foreach (var (table, requete) in SourcesImprime) await RecopierAsync(v2, string.Format(CultureInfo.InvariantCulture, requete, string.Join(", ", tires)), v3, table);
        var baseV3 = new SqlCommandBuilder().QuoteIdentifier(copieDev.Database);
        await new SqlCommand($"""
            DECLARE @sql nvarchar(max) = '';
            SELECT @sql += 'CREATE SYNONYM ' + QUOTENAME(s.name) + '.' + QUOTENAME(t.name) + ' FOR {baseV3}.' + QUOTENAME(s.name) + '.' + QUOTENAME(t.name) + ';'
            FROM {baseV3}.sys.objects t JOIN {baseV3}.sys.schemas s ON s.schema_id = t.schema_id
            WHERE t.type IN ('U', 'V') AND s.name IN ('v2', 'soc', 'pcol', 'ref', 'edi', 'rcs', 'rec')
              AND s.name + '.' + t.name NOT IN ({string.Join(", ", SourcesImprime.Select(x => $"'{x.Table}'"))});
            EXEC sp_executesql @sql;
            """, v3).ExecuteNonQueryAsync();
        var m = (await MoteurModelesHtml.ModeleAsync(v3, Formulaire, default, MoteurModelesHtml.Origine))!;
        foreach (var id in tires)
        {
            var avant = Echecs.Count;
            var e = (await MoteurModelesHtml.EditionAsync(v3, id, default))!;
            // RIG v2 écrit deux sauts pour un retour « \r\n » de l'adresse depuis le passage au .docx (« \n » seul devient « <br/> », FusionPartage.FiltrerValue2 ;
            // le « \r » reste, et Aspose en fait un paragraphe) : une ligne blanche coupe l'adresse. La V3 n'écrit pas cette ligne parasite. Pour prouver que
            // c'est la seule différence, l'imprimé comparé reçoit l'adresse avec ses deux sauts.
            var parasite = e.Creation >= PassageDocx && e.BlocAdresse.Contains("\r\n");
            if (parasite)
            {
                e = e with { BlocAdresse = e.BlocAdresse.Replace("\r\n", "\n\n") };
                Console.WriteLine($"INFO  : LRAR {id} : écart excusé, RIG v2 coupe l'adresse d'une ligne blanche que la V3 n'écrit pas");
            }
            var numero = e.Parametres.GetValueOrDefault("NUMLRAR") ?? "";
            var e2 = (await MoteurModelesHtml.EditionAsync(v2, id, default, "dbo"))!;
            var reference = Champs(m, (await FluxV2Async(v2, id))!);
            var flux = await FluxModelesHtml.FluxAsync(v3, e, default, e.Creation);
            var obtenus = flux is null ? [] : Champs(m, flux);
            Exiger(reference.Count > 0 && reference.SequenceEqual(obtenus),
                $"LRAR {id} : {reference.Count} champs, écarts [{string.Join(", ", reference.Except(obtenus).Concat(obtenus.Except(reference)).Select(x => x.Champ).Distinct())}]");
            // RIG v2 fusionne la maquette .docx depuis le 31/08/2026 : chaque imprimé se compare avec la maquette de sa date.
            if ((await MoteurModelesHtml.DocumentAsync(v3, e, e.Creation, default, word: e.Creation >= PassageDocx))?.Contenu is not { } document) { Exiger(false, $"LRAR {id} : imprimé produit"); continue; }
            var lu = obtenus.FirstOrDefault(x => x.Champ.EndsWith("num LRAR", StringComparison.Ordinal)).Valeur ?? numero;
            var temoin = CodesDessines((await DocumentV2Async(v2, e2.NumeroDocument!))!, lu);
            ComparerDocLrar(id, temoin, document, parasite);
            var pdf = await WordProtege.ConvertirAsync(document, ".doc");
            ComparerPdfLrar(id, await WordProtege.ConvertirAsync(temoin, ".doc"), pdf);
            var verdict = JugerImprime(pdf, lu, 3);
            Exiger(verdict.Prouvee, $"LRAR {id} : {verdict.Codes.Count}/3 codes lus, égaux au numéro ({string.Join(" ; ", verdict.Raisons)})");
            Console.WriteLine($"INFO  : LRAR {id} : {(Echecs.Count == avant ? "identique à RIG v2" : "écart")}");
        }
    }

    /// <summary>L'autre chemin du même imprimé : la maquette .docx mise en PDF par le serveur (MoteurEditions, écran « Lettres recommandées »).</summary>
    private static async Task PdfServeurAsync(SqlConnection v3, string numero)
    {
        foreach (var maquette in new[] { Formulaire, "3801_JLR" })
        {
            var (docx, motif) = await DonneesEdition.MaquetteAsync(v3, null, maquette, default);
            if (docx is null) { Exiger(false, $"{maquette} : maquette .docx dans la copie de dev ({motif})"); continue; }
            foreach (var n in new[] { numero, NumeroFictif, AutreNumeroFictif })
            {
                var greffe = await DonneesEdition.GreffeAsync(v3, null, "3801", new DateTime(2026, 8, 26), "Destinataire", "1 rue du Banc", "", default);
                var flux = DonneesEdition.Document("EDIT_LRAR");
                flux.Add(DonneesEdition.Etape("LRAR", DonneesEdition.Operation("LRAR", ("num LRAR", n),
                    ("code barre", FluxLrar.CodeBarre(n)))));
                var (pdf, pages) = MoteurEditions.Fabriquer(docx, new DonneesFusion(greffe, flux));
                var lu = JugerImprime(pdf, n, 3);
                Exiger(pages == 1 && lu.Prouvee, $"{maquette} en PDF par le serveur, {(n == numero ? "numéro attribué" : "numéro fictif")} : "
                    + $"{lu.Codes.Count}/3 codes lus et égaux, {pages} page ({string.Join(" ; ", lu.Raisons)})");
            }
        }
    }

    /// <summary>Un code incomplet ou à la clé fausse arrête la fabrication ; son jumeau juste et un texte vide passent.</summary>
    private static void CodesRefuses(string numero)
    {
        string Html(string code) => $"<span style='font-size:48.0pt;mso-bidi-font-size:12.0pt;font-family:\"{PoliceCode}\"'>{code}</span>";
        string? Refus(string code)
        {
            try { CodeBarre128.DansHtml(Html(code), false, [], "x"); return null; }
            catch (InvalidDataException e) { return e.Message; }
        }
        var juste = FluxLrar.CodeBarre(numero);
        var decode = System.Net.WebUtility.HtmlDecode(juste);
        var faux = decode[..^2] + (decode[^2] == '!' ? '"' : '!') + decode[^1];
        Exiger(Refus(juste) is null && Refus(System.Net.WebUtility.HtmlEncode(faux)) is not null && Refus(System.Net.WebUtility.HtmlEncode(decode[..^1])) is not null,
            "LRAR négatif : clé fausse ou arrêt manquant refusés à la fabrication, code juste accepté");
        // Le code porte n'importe quel caractère (« | », « + », « % », « & »...) : aucun ne se perd dans la fusion de la maquette .docx.
        var perdus = Enumerable.Range(0, 20000).Select(i => $"2C{i * 4999999L:00000000000}").Where(n =>
            CodeBarre128.Lire(FusionMaquette.ValeurUlt(new System.Xml.Linq.XElement("ULT", new System.Xml.Linq.XAttribute("LIBELLE", "code barre"),
                new System.Xml.Linq.XAttribute("VALEUR", FluxLrar.CodeBarre(n))))) is null).ToList();
        Exiger(perdus.Count == 0, $"LRAR : 20 000 numéros fictifs, {perdus.Count} codes perdus dans la fusion .docx {perdus.FirstOrDefault()}");
        Exiger(CodeBarre128.DansHtml(Html(""), false, [], "x") == Html(""), "LRAR : sans code, la maquette reste telle quelle");
    }

    /// <summary>Le DOC de RIG v2 dont chaque code écrit dans la police absente est remplacé, au même endroit, par les barres de la V3.</summary>
    private static byte[] CodesDessines(byte[] doc, string numero)
    {
        var fichiers = new List<MoteurModelesHtml.Fichier>();
        var balise = CodeBarre128.DansHtml($"<span style='font-size:48.0pt;font-family:\"{PoliceCode}\"'>{FluxLrar.CodeBarre(numero)}</span>", false, fichiers, "x");
        float Pt(string cote) => float.Parse(Regex.Match(balise, cote + @":([\d.]+)pt").Groups[1].Value, CultureInfo.InvariantCulture);
        var dossier = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "EditionsCheck", Guid.NewGuid().ToString("N"))).FullName;
        string source = Path.Combine(dossier, "v2.doc"), sortie = Path.Combine(dossier, "temoin.doc"), image = Path.Combine(dossier, "code.png");
        File.WriteAllBytes(source, doc);
        File.WriteAllBytes(image, fichiers[0].Octets);
        Exception? echec = null;
        var remplaces = 0;
        var fil = new Thread(() =>
        {
            dynamic? word = null;
            try
            {
                word = WordProtege.Creer(Type.GetTypeFromProgID("Word.Application") ?? throw new IOException("Word n'est pas installé sur ce poste"));
                dynamic d = WordProtege.Ouvrir((object)word, source);
                foreach (dynamic p in d.Paragraphs)
                {
                    int debut = -1, fin = -1;
                    foreach (dynamic c in p.Range.Characters)
                        if ((string)c.Font.Name == PoliceCode && (float)c.Font.Size == 48f) { if (debut < 0) debut = c.Start; fin = c.End; }
                    if (debut < 0) continue;
                    dynamic zone = d.Range(debut, fin);
                    zone.Text = "";
                    dynamic posee = d.InlineShapes.AddPicture(image, false, true, d.Range(debut, debut));
                    posee.LockAspectRatio = 0;
                    posee.Width = Pt("width");
                    posee.Height = Pt("height");
                    remplaces++;
                }
                d.SaveAs2(sortie, 0, AddToRecentFiles: false);
                d.Close(0);
            }
            catch (Exception e) { echec = e; }
            finally { word?.Quit(0); }
        });
        fil.SetApartmentState(ApartmentState.STA);
        fil.Start();
        fil.Join();
        try
        {
            if (echec is not null) throw new InvalidDataException($"Témoin V2 non préparé : {echec.Message}");
            Exiger(remplaces == 3, $"LRAR : {remplaces} codes de RIG v2 trouvés dans la police « {PoliceCode} »");
            return File.ReadAllBytes(sortie);
        }
        finally { Directory.Delete(dossier, true); }
    }

    /// <summary>Le verdict sur une page produite : police du code, caractères hors page, codes lus sur l'image.</summary>
    private static LecturePostale JugerImprime(byte[] pdf, string numero, int attendus, Func<OcrPages.Image, OcrPages.Image>? alterer = null)
    {
        var raisons = new List<string>();
        if (PoliceSubstituee(pdf) is { } police && !BarresDessinees(pdf)) raisons.Add(police);
        var hors = HorsPage(pdf);
        if (hors.Count > 0) raisons.Add($"{hors.Count} caractères hors page");
        var codes = LireCodes(pdf, alterer);
        raisons.AddRange(ComparerCodes(codes, numero, attendus));
        return new LecturePostale(codes, hors.Count, raisons);
    }

    private static IEnumerable<string> ComparerCodes(IReadOnlyList<CodeLu> codes, string numero, int attendus)
    {
        var attendu = numero.Replace(" ", "");
        if (codes.Count == 0) yield return "aucun code-barres lisible sur l'image";
        else
        {
            if (codes.Any(c => c.Texte != attendu)) yield return "numéro lu différent du numéro attribué";
            if (codes.Count != attendus) yield return $"{codes.Count}/{attendus} codes lus";
        }
    }

    private static string Police(string? nom) => nom is null ? "" : nom[(nom.IndexOf('+') + 1)..];

    /// <summary>Null si le code est écrit dans sa police ; sinon la raison. Une page produite sans « Code 128 amitel »
    /// ou avec une police de remplacement symbole ne prouve rien, même si des barres apparaissaient.</summary>
    private static string? PoliceSubstituee(byte[] pdf)
    {
        using var p = PdfDocument.Open(pdf);
        var polices = p.GetPages().SelectMany(g => g.Letters).Select(l => Police(l.FontName)).Distinct().ToArray();
        var code = polices.Any(n => n.Replace(" ", "").Contains("Code128amitel", StringComparison.OrdinalIgnoreCase));
        var symboles = polices.Where(n => n.Contains("Symbol", StringComparison.OrdinalIgnoreCase)).ToArray();
        return code && symboles.Length == 0 ? null
            : $"police substituée ({PoliceCode} {(code ? "présente" : "absente")}{(symboles.Length > 0 ? ", " + string.Join(", ", symboles) : "")})";
    }

    /// <summary>Le code n'est écrit dans aucune police : ni celle des barres, ni sa remplaçante.</summary>
    private static bool BarresDessinees(byte[] pdf)
    {
        using var p = PdfDocument.Open(pdf);
        return !p.GetPages().SelectMany(g => g.Letters).Select(l => Police(l.FontName).Replace(" ", ""))
            .Any(n => n.Contains("Symbol", StringComparison.OrdinalIgnoreCase) || n.Contains("Code128", StringComparison.OrdinalIgnoreCase));
    }

    private static List<(string Police, double X, double Y, double Taille)> HorsPage(byte[] pdf)
    {
        using var p = PdfDocument.Open(pdf);
        return [.. p.GetPages().SelectMany(g => g.Letters.Where(l => !string.IsNullOrWhiteSpace(l.Value)
                && (l.Location.X < 0 || l.Location.X > g.Width || l.Location.Y < 0 || l.Location.Y > g.Height))
            .Select(l => (Police(l.FontName), l.Location.X, l.Location.Y, l.FontSize)))];
    }

    /// <summary>Ce qui déborde, par police et par ligne, et la largeur que la maquette déclare (aucun texte réel).</summary>
    private static void LocaliserDebordement(MoteurModelesHtml.Modele maquette, byte[] pdf)
    {
        using var p = PdfDocument.Open(pdf);
        var page = p.GetPage(1);
        var largeurs = Regex.Split(maquette.Corps, "<tr", RegexOptions.IgnoreCase).Skip(1)
            .Select(tr => Regex.Matches(tr[..Math.Max(0, tr.IndexOf("</tr", StringComparison.OrdinalIgnoreCase))], @"<td[^>]*?width:([\d.]+)pt", RegexOptions.IgnoreCase)
                .Sum(m => double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture)))
            .DefaultIfEmpty().Max();
        var droite = page.Letters.Where(l => !string.IsNullOrWhiteSpace(l.Value)).Max(l => l.GlyphRectangle.Right);
        Console.WriteLine($"LRAR 4435276 : maquette, tableau déclaré de {largeurs.ToString("0.##", CultureInfo.InvariantCulture)} pt pour une page de "
            + $"{page.Width.ToString("0.#", CultureInfo.InvariantCulture)} pt ; texte rendu jusqu'à {droite.ToString("0", CultureInfo.InvariantCulture)} pt.");
        foreach (var g in HorsPage(pdf).GroupBy(h => (h.Police, Math.Round(h.Y))).OrderByDescending(g => g.Key.Item2))
            Console.WriteLine($"LRAR 4435276 : hors page, {g.Count()} en {g.Key.Police} {g.First().Taille:0} pt, ligne y={g.Key.Item2}, "
                + $"x {g.Min(h => h.X).ToString("0", CultureInfo.InvariantCulture)} à {g.Max(h => h.X).ToString("0", CultureInfo.InvariantCulture)}");
    }

    private static async Task<string> NumeroAttribueAsync(SqlConnection cn, string schema)
    {
        await using var cmd = new SqlCommand($"SELECT ISNULL(LTRIM(RTRIM(DMNED_NUM_LRAR)), '') FROM {schema}.DEMANDE_EDITION WHERE DMNED_ID_DMNED=@id", cn);
        cmd.Parameters.AddWithValue("@id", Imprime);
        return (await cmd.ExecuteScalarAsync()) as string ?? "";
    }

    private static async Task<int> LignesLrarAsync(SqlConnection v3, string numero)
    {
        await using var cmd = new SqlCommand("SELECT COUNT(*) FROM v2.LRAR_INFOS WHERE LRARI_NUM_LRAR=@n", v3);
        cmd.Parameters.AddWithValue("@n", numero);
        return (int)(await cmd.ExecuteScalarAsync())!;
    }

    // ---------------------------------------------------------------------------------------- LECTEUR

    /// <summary>Les codes Code 128 lus sur chaque page rendue à 600 points par pouce, un par emplacement.</summary>
    private static List<CodeLu> LireCodes(byte[] pdf, Func<OcrPages.Image, OcrPages.Image>? alterer = null)
    {
        if (OcrPages.Pdfium.Initialisation.Value is { } absente) throw new InvalidOperationException(absente);
        var (doc, raison) = OcrPages.Pdfium.Ouvrir(pdf);
        if (doc is null) throw new InvalidDataException(raison);
        var codes = new List<CodeLu>();
        using (doc)
        {
            using var p = PdfDocument.Open(pdf);
            for (var i = 0; i < p.NumberOfPages; i++)
            {
                var (image, erreur) = doc.Rendre(i, 600, 8000);
                if (image is null) throw new InvalidDataException(erreur);
                if (alterer is not null) image = alterer(image);
                foreach (var c in LireImage(image, i + 1))
                    if (!codes.Any(d => d.Page == c.Page && Math.Abs(d.Debut - c.Debut) < 40 && Math.Abs(d.Fin - c.Fin) < 40)) codes.Add(c);
            }
        }
        return codes;
    }

    private static IEnumerable<CodeLu> LireImage(OcrPages.Image image, int page)
    {
        for (var y = 0; y < image.Hauteur; y += 3)
        {
            // Plages alternées noir / blanc de la ligne y, la première noire.
            var plages = new List<(int X, int Largeur)>();
            int x0 = -1;
            bool noir = false;
            for (var x = 0; x <= image.Largeur; x++)
            {
                var n = x < image.Largeur && image.Gris[y * image.Largeur + x] < 128;
                if (x0 < 0) { if (n) { x0 = x; noir = true; } continue; }
                if (n == noir) continue;
                plages.Add((x0, x - x0));
                x0 = x;
                noir = n;
            }
            for (var i = 0; i + 6 < plages.Count; i += 2)
            {
                if (DecoderDepuis(plages, i) is { } lu)
                {
                    yield return new CodeLu(lu.Texte, page, plages[i].X, plages[lu.Fin].X + plages[lu.Fin].Largeur);
                    i = lu.Fin;
                }
            }
        }
    }

    private static string? Motif(List<(int X, int Largeur)> plages, int i, int n, int modules)
    {
        if (i + n > plages.Count) return null;
        var total = 0;
        for (var k = 0; k < n; k++) total += plages[i + k].Largeur;
        var module = total / (double)modules;
        var sb = new StringBuilder();
        var somme = 0;
        for (var k = 0; k < n; k++)
        {
            var m = (int)Math.Round(plages[i + k].Largeur / module);
            if (m is < 1 or > 4) return null;
            somme += m;
            sb.Append((char)('0' + m));
        }
        return somme == modules ? sb.ToString() : null;
    }

    private static (string Texte, int Fin)? DecoderDepuis(List<(int X, int Largeur)> plages, int i)
    {
        // Zone de silence d'au moins 10 modules avant le départ.
        if (Motif(plages, i, 6, 11) is not { } depart || Array.IndexOf(Motifs128, depart) is not (103 or 104 or 105) || i > 0
            && plages[i - 1].Largeur < 10 * (plages[i].Largeur + plages[i + 1].Largeur + plages[i + 2].Largeur + plages[i + 3].Largeur + plages[i + 4].Largeur + plages[i + 5].Largeur) / 11.0)
            return null;
        var valeurs = new List<int>();
        var j = i;
        while (true)
        {
            var v = Motif(plages, j, 6, 11) is { } m ? Array.IndexOf(Motifs128, m) : -1;
            if (v >= 0)
            {
                valeurs.Add(v);
                j += 6;
                continue;
            }
            if (Motif(plages, j, 7, 13) != Arret128 || valeurs.Count < 3) return null;
            break;
        }
        var somme = valeurs[0];
        for (var k = 1; k < valeurs.Count - 1; k++) somme += valeurs[k] * k;
        if (somme % 103 != valeurs[^1]) return null;
        return Texte(valeurs) is { } texte ? (texte, j + 6) : null;
    }

    /// <summary>Les caractères des jeux A, B et C (changements 99, 100, 101 ; décalage 98 ; FNC ignorés).</summary>
    private static string? Texte(List<int> valeurs)
    {
        var jeu = valeurs[0] - 103; // 0 = A, 1 = B, 2 = C
        var sb = new StringBuilder();
        var decale = false;
        for (var k = 1; k < valeurs.Count - 1; k++)
        {
            var v = valeurs[k];
            var courant = decale ? 1 - jeu : jeu;
            decale = false;
            if (courant == 2)
            {
                if (v < 100) sb.Append(v.ToString("00", CultureInfo.InvariantCulture));
                else if (v is 100 or 101) jeu = v == 100 ? 1 : 0;
                else if (v != 102) return null;
                continue;
            }
            if (v == 99) jeu = 2;
            else if (v == 98) decale = true;
            else if (v == (courant == 0 ? 100 : 101)) jeu = 1 - courant;
            else if (v is 96 or 97 or 100 or 101 or 102) { }
            else if (v > 102) return null;
            else sb.Append(courant == 1 ? (char)(v + 32) : (char)(v < 64 ? v + 32 : v - 64));
        }
        return sb.ToString();
    }

    // ---------------------------------------------------------------------------------------- ÉTALONNAGE ET CAS NÉGATIFS

    private static bool _etalonne;

    /// <summary>Le lecteur lit un code dessiné par Word (DISPLAYBARCODE), refuse un code abîmé, un autre numéro et une
    /// police de remplacement ; chaque refus a son jumeau accepté.</summary>
    private static void EtalonnerLecteur()
    {
        if (_etalonne) return;
        _etalonne = true;
        Exiger(Motifs128.Distinct().Count() == 106 && Motifs128.All(m => m.Sum(c => c - '0') == 11) && !Motifs128.Contains(Arret128[..6]),
            "LRAR lecteur : 106 motifs Code 128 distincts de 11 modules, arrêt hors table");
        var temoin = WordProtege.ConvertirAsync(CodeWord(NumeroFictif), ".rtf").GetAwaiter().GetResult();
        var lus = LireCodes(temoin);
        Exiger(lus.Count == 1 && !ComparerCodes(lus, NumeroFictif, 1).Any(), "LRAR lecteur : code Word d'un numéro fictif lu et égal");
        var autre = LireCodes(WordProtege.ConvertirAsync(CodeWord(AutreNumeroFictif), ".rtf").GetAwaiter().GetResult());
        Exiger(autre.Count == 1 && ComparerCodes(autre, NumeroFictif, 1).SequenceEqual(["numéro lu différent du numéro attribué"]),
            "LRAR négatif : numéro différent refusé");
        Exiger(lus.Count == 1 && ComparerCodes(LireCodes(temoin, img => Abimer(img, lus[0])), NumeroFictif, 1).SequenceEqual(["aucun code-barres lisible sur l'image"]),
            "LRAR négatif : code abîmé illisible refusé");
        Exiger(PoliceSubstituee(PdfTexte("ABCDEF+SymbolMT")) is { } refus && refus.Contains("absente") && PoliceSubstituee(PdfTexte("ABCDEF+Code128amitel")) is null
               && PoliceSubstituee(PdfTexte("ABCDEF+Code128amitel", "GHIJKL+SymbolMT")) is not null,
            "LRAR négatif : police de remplacement refusée, police d'origine acceptée");
    }

    /// <summary>Un document RTF dont le seul code-barres est dessiné par Word.</summary>
    private static byte[] CodeWord(string numero) => Encoding.ASCII.GetBytes(
        "{\\rtf1\\ansi{\\fonttbl{\\f0 Times New Roman;}}\\paperw11906\\paperh16838\\f0\\fs24 Temoin\\par"
        + "{\\field{\\*\\fldinst DISPLAYBARCODE \"" + numero + "\" CODE128 \\\\h 1440}{\\fldrslt }}\\par}");

    /// <summary>Une bande blanche verticale au milieu du code lu : un dixième de sa largeur.</summary>
    private static OcrPages.Image Abimer(OcrPages.Image image, CodeLu code)
    {
        var gris = (byte[])image.Gris.Clone();
        var milieu = (code.Debut + code.Fin) / 2;
        var demi = Math.Max(2, (code.Fin - code.Debut) / 20);
        for (var y = 0; y < image.Hauteur; y++)
            for (var x = Math.Max(0, milieu - demi); x < Math.Min(image.Largeur, milieu + demi); x++)
                gris[y * image.Largeur + x] = 255;
        return image with { Gris = gris };
    }

    /// <summary>Un PDF d'une page A4 dont le texte est écrit dans les polices nommées (non incorporées).</summary>
    private static byte[] PdfTexte(params string[] polices)
    {
        var objets = new List<string>
        {
            "<</Type/Catalog/Pages 2 0 R>>",
            "<</Type/Pages/Kids[3 0 R]/Count 1>>",
            "<</Type/Page/Parent 2 0 R/MediaBox[0 0 595 842]/Resources<</Font<<"
                + string.Concat(polices.Select((_, k) => $"/F{k} {5 + k} 0 R")) + ">>>>/Contents 4 0 R>>",
        };
        var contenu = string.Concat(polices.Select((_, k) => $"BT /F{k} 24 Tf 50 {700 - 40 * k} Td (ABC) Tj ET\n"));
        objets.Add($"<</Length {contenu.Length}>>\nstream\n{contenu}endstream");
        objets.AddRange(polices.Select((p, k) => $"<</Type/Font/Subtype/TrueType/BaseFont/{p}/FirstChar 65/LastChar 67/Widths[600 600 600]"
            + $"/Encoding/WinAnsiEncoding/FontDescriptor {5 + polices.Length + k} 0 R>>"));
        objets.AddRange(polices.Select(p => $"<</Type/FontDescriptor/FontName/{p}/Flags 32/FontBBox[0 0 600 700]/ItalicAngle 0"
            + "/Ascent 700/Descent 0/CapHeight 700/StemV 80>>"));
        var sb = new StringBuilder("%PDF-1.4\n");
        var positions = new List<int>();
        for (var k = 0; k < objets.Count; k++)
        {
            positions.Add(sb.Length);
            sb.Append($"{k + 1} 0 obj\n{objets[k]}\nendobj\n");
        }
        var xref = sb.Length;
        sb.Append($"xref\n0 {objets.Count + 1}\n0000000000 65535 f \n");
        foreach (var p in positions) sb.Append($"{p:D10} 00000 n \n");
        sb.Append($"trailer\n<</Size {objets.Count + 1}/Root 1 0 R>>\nstartxref\n{xref}\n%%EOF\n");
        return Encoding.ASCII.GetBytes(sb.ToString());
    }
}
