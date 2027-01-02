using System.Text.RegularExpressions;
using System.Xml;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Socle.Editions;

// LES DONNEES DES MODELES « RIG .html » DES PROCESSUS JUDICIAIRES EXTRAITES PAR LA V3 (lot 10 du plan-e9308773, 19/12/2026 ;
// Serveur/Socle/Editions/FluxEtapesJudiciaires.cs, FluxEpi.cs, FluxIns.cs, FluxEp.cs, FluxEpri.cs). Pour un modele, sur la demande d'edition de
// RIG_DEV que editions.md nomme (celle dont le lot 1 a trouve la fusion de la V3 identique au document de RIG v2) :
//   1. le XML : la V3 lit l'edition dans SA base (copie de dev completee : Outils\Repetition\DonneesDev.cs, ModelesHtmlProcessusDeReference) et
//      en extrait le XML a la minute ou RIG v2 a range le sien en GED ; le banc compare CHAMP PAR CHAMP chaque ULT que le modele lit, dans chaque
//      occurrence de son etape et de son operation, a la valeur du XML que RIG v2 a pose en GED pour la meme demande ;
//   2. le document : la V3 fusionne son modele (base V3) avec SON XML et le contexte lu dans SA base ; le banc compare le texte visible, lu par le
//      meme Word du poste, au document de RIG v2 de la meme demande, mot a mot.
// Sans argument : chaque modele que FluxModelesHtml reprend pour ces processus (ligne « couvert » de editions.md) doit passer les deux.
// Les modeles rares (editions.md : « lot 27 du plan-9ec7f16d », presque tous moins de 50 demandes depuis 2025) : le passage ordinaire rejoue leurs donnees, champ par champ ; leur document,
// douze secondes de Word chacun, se rejoue par « --tirage=<modele> » (TirageModeles.cs). Le moteur de fusion, commun a tous, reste eprouve par les autres modeles.
// « --processus » (ou « --processus=EDIT_EPI,LOT2_IP_PV_OPPO ») : toute la serie de editions.md de ces processus ; resultat par modele dans
// %TEMP%\EditionsCheck\serie-processus.tsv (« couvert » : les deux egaux ; sinon l'ecart nomme).
internal static partial class Programme
{
    private static readonly string[] ProcessusJudiciaires =
        ["EDIT_EPI", "EDIT_INS", "EDIT_EP", "EDIT_EPRI", "EDIT_DJ", "EDIT_DJPR", "EDIT_PC", "EDIT_PUB", "EDIT_BODAC", "EDIT_CAL", "EDIT_RECU", "SURV_DCA", "SURVEILLANCES",
         "ATTES_PROV_LOT_2", "CDAS_LOT2", "EDIT_DEPOT", "ARECLAREJ_LOT2", "ARECLARET_LOT2", "DIVERGENCE_LOT2", "SURV_DBE",
         // Les processus les moins demandes (FluxActesRares.cs, lot 13 du plan-9ec7f16d).
         "EDIT_MESUR", "EDIT_DPTPR", "EDIT_LDEC", "EDIT_PRV", "EDIT_CDIV", "EDIT_EPR", "EDIT_CJ", "EDT_CRTBOD", "EDT_CRTBPR", "EDT_CRTJAL"];

    private static string? ArgumentProcessus => Environment.GetCommandLineArgs().FirstOrDefault(a => a.StartsWith("--processus", StringComparison.OrdinalIgnoreCase));

    private static bool SerieProcessus => ArgumentProcessus is not null;

    private sealed record LigneProcessus(string Modele, string Processus, int Edition, string Statut, bool DonneesSeules = false);

    /// <summary>Les lignes « RIG .html » de editions.md dont les donnees sont celles d'un processus judiciaire et dont la fusion est identique
    /// au document de RIG v2 (lot 1) ou deja couverte : modele, processus, demande d'edition de reference, statut.</summary>
    private static List<LigneProcessus> LignesProcessus()
    {
        var editions = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../docs/reconstruction/couverture-v2/editions.md"));
        var lignes = new List<LigneProcessus>();
        foreach (var l in File.ReadLines(editions))
        {
            var m = Regex.Match(l, @"^\| ([^|]+) \| [^|]*\(RIG \.(?:html|_DIR)\) \| (couvert|partiel) \| (.*)$");
            if (!m.Success) continue;
            if (m.Groups[2].Value == "partiel" && !m.Groups[3].Value.Contains("identique mot à mot", StringComparison.Ordinal)) continue;
            // Un modele que deux processus demandent (3801_ORD_NTAXLIQ : EDIT_EPI et EDIT_INS) a une demande d'edition de reference par processus.
            foreach (Match r in Regex.Matches(m.Groups[3].Value, @"processus ([A-Z]+(?:_[A-Z0-9]+)*)\b.*?demande d'édition (\d+) de RIG_DEV"))
                if (ProcessusJudiciaires.Contains(r.Groups[1].Value))
                    lignes.Add(new(m.Groups[1].Value.Trim(), r.Groups[1].Value, int.Parse(r.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture), m.Groups[2].Value,
                                   m.Groups[2].Value == "couvert" && m.Groups[3].Value.Contains("lot 27 du plan-9ec7f16d", StringComparison.Ordinal)));
        }
        return lignes;
    }

    // ------------------------------------------------------------------------------------------------------------- MODELES REPRIS

    /// <summary>Les modeles que la V3 reprend et que le tirage au sort (lot 21 du plan-30d57fd7, 31/12/2026) laisse « partiel » dans editions.md, avec l'ecart qui reste. Leur edition de
    /// reference reste jouee et doit rester egale ; un modele repris « partiel » qui n'est pas ici est un echec, comme un nom d'ici dont la ligne n'est plus « partiel ».</summary>
    private static readonly Dictionary<string, string> ReprisPartiels = new(StringComparer.Ordinal)
    {
        ["3801_CONVOC_CX_LRAR"] = "1 édition sur 4 égale : la civilité du demandeur",
        ["LOT2_JC_TRESPC"] = "1 édition sur 4 égale : la décision judiciaire",
        ["LOT2_OP_TRESPC"] = "17 éditions sur 44 égales : le numéro de procédure affiché en trop",
        ["SURV_REGUL_123100"] = "1 édition sur 4 égale : le libellé du chef d'injonction",
    };

    private static async Task ModelesHtmlProcessusAsync(SqlConnection v3, SqlConnection v2, string sortie)
    {
        Console.WriteLine();
        Console.WriteLine("=== Modèles RIG .html des processus judiciaires : XML extrait par la V3, document fabriqué depuis ce XML");
        var lignes = LignesProcessus();
        // La notification est éprouvée séparément avec sa réouverture et sa remise (CourrierLrar.cs).
        var references = ReferencesHtml.Select(r => r.Modele).Append(Notification).ToHashSet(StringComparer.Ordinal);
        var repris = FluxModelesHtml.ModelesRepris.Where(r => ProcessusJudiciaires.Contains(r.Processus) && !references.Contains(r.Modele)).ToList();
        var couverts = lignes.Where(l => l.Statut == "couvert" && !references.Contains(l.Modele)).ToList();
        Exiger(repris.Count > 0, $"la V3 reprend des modèles de {string.Join(", ", ProcessusJudiciaires)} ({repris.Count})");
        foreach (var (modele, ecart) in ReprisPartiels)
            Exiger(lignes.Any(l => l.Modele == modele) && lignes.Where(l => l.Modele == modele).All(l => l.Statut == "partiel"), $"{modele} : repris, « partiel » dans editions.md ({ecart})");
        var attendus = couverts.Select(c => c.Modele).Concat(lignes.Where(l => l.Statut == "partiel" && ReprisPartiels.ContainsKey(l.Modele)).Select(l => l.Modele)).ToList();
        Exiger(attendus.OrderBy(x => x, StringComparer.Ordinal).SequenceEqual(repris.Select(r => r.Modele).OrderBy(x => x, StringComparer.Ordinal)),
            $"les lignes « couvert » de editions.md et les {ReprisPartiels.Count} partiels nommés sont les modèles que la V3 reprend ({attendus.Count} lignes, {repris.Count} modèles"
            + $"{(attendus.Count == repris.Count ? "" : $" ; en trop dans editions.md : {string.Join(", ", attendus.Except(repris.Select(r => r.Modele)))} ; manquent : {string.Join(", ", repris.Select(r => r.Modele).Except(attendus))}")})");
        // « --rares » : ceux-la seuls, en quelques minutes ; les autres prennent plus d'une heure de Word.
        var seulementRares = Argument("--rares") is not null;
        using var word = new LecteurWord();
        foreach (var (processus, modele) in repris)
        {
            var ligne = lignes.FirstOrDefault(l => l.Modele == modele && l.Processus == processus);
            if (ligne is null) { Exiger(false, $"{modele} ({processus}) : editions.md nomme sa demande d'édition de référence"); continue; }
            if (seulementRares && !ligne.DonneesSeules) continue;
            var r = ligne.DonneesSeules ? await DonneesSeulesAsync(v3, v2, new(modele, processus, 0), ligne.Edition) : await UnModeleProcessusAsync(v3, v2, word, ligne, sortie);
            Exiger(r.XmlEgal, $"{modele} ({processus}, demande d'édition {ligne.Edition}) : XML de la V3 = XML de RIG v2, {r.Champs} champs lus par le modèle{(r.XmlEgal ? "" : " -- " + r.Ecart)}");
            if (!ligne.DonneesSeules) Exiger(r.DocumentEgal, $"{modele} ({processus}, demande d'édition {ligne.Edition}) : document de la V3 = document de RIG v2 mot à mot ({r.Mots} mots){(r.DocumentEgal ? "" : " -- " + r.Ecart)}");
        }
    }

    // ------------------------------------------------------------------------------------------------------------- LA SERIE

    private static async Task<int> SerieProcessusAsync(SqlConnection v3, SqlConnection v2, string sortie)
    {
        // Les modeles de reference du lot 1 (ReferencesHtml) ont leur propre banc : ModelesHtmlAsync.
        var lignes = LignesProcessus().Where(l => !ReferencesHtml.Any(r => r.Modele == l.Modele)).ToList();
        if (ArgumentProcessus!.Split('=', 2) is [_, var filtre]) lignes = [.. lignes.Where(l => filtre.Split(',').Intersect([l.Processus, l.Modele], StringComparer.Ordinal).Any())];
        Console.WriteLine($"Série : {lignes.Count} modèles des processus {string.Join(", ", ProcessusJudiciaires)} dans editions.md");
        using var word = new LecteurWord();
        var resultats = new List<(LigneProcessus Ligne, ResultatProcessus R)>();
        var n = 0;
        foreach (var l in lignes.OrderBy(l => l.Processus, StringComparer.Ordinal).ThenBy(l => l.Modele, StringComparer.Ordinal))
        {
            ResultatProcessus r;
            try { r = await UnModeleProcessusAsync(v3, v2, word, l, sortie); }
            catch (Exception ex) when (ex is SqlException or IOException or XmlException or InvalidOperationException or InvalidCastException)
            { r = new(false, false, 0, 0, "erreur : " + ex.Message.Replace('\t', ' ').Replace('\n', ' ')); }
            resultats.Add((l, r));
            Console.WriteLine($"  [{++n}/{lignes.Count}] {(r.XmlEgal && r.DocumentEgal ? "couvert" : "écart"),-8} {l.Processus,-9} {l.Modele} ({l.Edition}) {r.Ecart}");
        }
        var tsv = Path.Combine(sortie, "serie-processus.tsv");
        await File.WriteAllLinesAsync(tsv, resultats.Select(x => $"{x.Ligne.Processus}\t{x.Ligne.Modele}\t{x.Ligne.Edition}\t{(x.R.XmlEgal && x.R.DocumentEgal ? "couvert" : "écart")}\t{x.R.Champs}\t{x.R.Mots}\t{x.R.Ecart}"));
        Console.WriteLine();
        foreach (var g in resultats.GroupBy(x => x.Ligne.Processus).OrderBy(g => g.Key, StringComparer.Ordinal))
            Console.WriteLine($"  {g.Key} : {g.Count(x => x.R.XmlEgal && x.R.DocumentEgal)} couverts sur {g.Count()}");
        Console.WriteLine($"SERIE PROCESSUS : {resultats.Count(x => x.R.XmlEgal && x.R.DocumentEgal)} couverts sur {resultats.Count} ; détail : {tsv}");
        return 0;
    }

    private sealed record ResultatProcessus(bool XmlEgal, bool DocumentEgal, int Champs, int Mots, string Ecart, int Remplis = 0);

    /// <summary>Un modele sur sa demande d'edition de reference : le XML de la V3 (base V3) contre celui de RIG v2, champ par champ, puis le document
    /// fabrique depuis ce XML contre celui de RIG v2, mot a mot.</summary>
    private static Task<ResultatProcessus> UnModeleProcessusAsync(SqlConnection v3, SqlConnection v2, LecteurWord word, LigneProcessus l, string sortie)
        => AvecLignesDeRigDevAsync(v3, v2, l.Edition, () => UnModeleAsync(v3, v2, word, l, sortie));

    private static async Task<ResultatProcessus> UnModeleAsync(SqlConnection v3, SqlConnection v2, LecteurWord word, LigneProcessus l, string sortie)
    {
        // Un etat pose par une commande : son XML est vide, son texte vient des parametres de la demande.
        var etat = EtatsCommande.Modeles.Contains(l.Modele);
        var type = etat ? EtatsCommande.TypeGeneration : MoteurModelesHtml.TypeGeneration;
        var e = await MoteurModelesHtml.EditionAsync(v3, l.Edition, CancellationToken.None, type: type);
        if (e is null) return new(false, false, 0, 0, "demande d'édition absente de la base V3 (copie de dev : .\\donnees-dev.ps1 -Completer)");
        var e2 = await MoteurModelesHtml.EditionAsync(v2, l.Edition, CancellationToken.None, "dbo", type);
        var fluxV2 = await FluxV2Async(v2, l.Edition);
        var docV2 = e2?.NumeroDocument is { } num ? await DocumentV2Async(v2, num) : null;
        if (fluxV2 is null || docV2 is null) return new(false, false, 0, 0, "XML ou document de RIG v2 illisible dans RIG_DEV");
        var m = await MoteurModelesHtml.ModeleAsync(v3, l.Modele, CancellationToken.None, MoteurModelesHtml.Origine);
        if (m is not null && etat) m = EtatsCommande.Remplir(m, e.Parametres);
        if (m is null) return new(false, false, 0, 0, etat ? "état à requête ou à nœuds, que la V3 ne fait pas" : "modèle absent de la base V3");

        // 1. Le XML, a la minute ou RIG v2 a range le sien.
        // LOT2_OJRCS nomme le tribunal : son edition de reference date d'avant le nouveau type du greffe d'essai (GreffeDuJourAsync), et celles d'apres n'ont aucune donnee. Le type
        // d'alors ne tient que le temps de l'extraction, dans une transaction annulee ; le tirage le pose lui-meme.
        var dateFlux = await DateFluxV2Async(v2, l.Edition);
        var typeDAlors = ArgumentTirage is null && l.Modele == "LOT2_OJRCS";
        XmlDocument? fluxV3;
        try
        {
            if (typeDAlors) await GreffeDuJourAsync(v3, dateFlux);
            fluxV3 = etat ? EtatsCommande.Flux(e) : await FluxModelesHtml.FluxProcessusAsync(v3, e, CancellationToken.None, dateFlux);
        }
        finally { if (typeDAlors) await ExecuterV3Async(v3, "IF @@TRANCOUNT > 0 ROLLBACK"); }
        if (fluxV3 is null) return new(false, false, 0, 0, $"pas d'extracteur V3 pour le processus {e.Processus}");
        var champsV2 = Champs(m, fluxV2);
        var champsV3 = Champs(m, fluxV3);
        var ecarts = EcartsDeChamps(champsV2, champsV3);
        var xmlEgal = ecarts.Count == 0;

        // 2. Le document, depuis le XML de la V3 et le contexte de la base V3.
        // RIG v2 l'a fait avec la version Word du modele (MQTT_USE_DOCX) : la V3 aussi, et sa mise en page se compare (DocumentsWordLot2.cs).
        var date = await DateDocumentV2Async(v2, e2!.NumeroDocument!);
        // Hors tirage, un modele que l'application garde en .html (absent de ModelesWord.Repris, editions.md nomme son ecart) se compare mot a mot dans cette version, celle qu'elle imprime.
        var docx = m.Souple && (ArgumentTirage is not null || ModelesWord.Repris.Contains(l.Modele)) && await EstVersionWordAsync(v2, e2.NumeroDocument!) ? await ModelesWord.DocumentAsync(v3, e, fluxV3, date, CancellationToken.None, await MaquetteDuJourAsync(v2, l.Modele, e2.NumeroDocument!)) : null;
        var (octetsV3, extension) = docx is not null ? (docx, ".docx") : (MoteurModelesHtml.Fabriquer(m, fluxV3, await MoteurModelesHtml.ContexteAsync(v3, e, date, CancellationToken.None)).Octets, ".doc");
        var texteV2 = word.Lire(docV2, ".doc");
        var imagesV2 = word.Images;
        var texteV3 = word.Lire(octetsV3, extension);
        if (texteV2 is null || texteV3 is null)
        {
            var illisible = Path.Combine(sortie, $"{NomSur(l.Modele)}-{l.Edition}-{(texteV2 is null ? "v2" : "v3")}.doc");
            await File.WriteAllBytesAsync(illisible, texteV2 is null ? docV2 : octetsV3);
            return new(xmlEgal, false, champsV2.Count, 0, $"Word ne lit pas le document de {(texteV2 is null ? "RIG v2" : "la V3")} ({illisible})");
        }
        if (champsV2.Any(c => champsV3.Any(d => d.Champ == c.Champ && CiviliteDeLaListe(c.Champ, c.Valeur, d.Valeur)))) (texteV2, texteV3) = (CivilitesDeLaListe(texteV2), CivilitesDeLaListe(texteV3));
        var (manquent, deTrop, total) = Ecarts(texteV2.Select(SansTypographie).SelectMany(Mots), texteV3.Select(SansTypographie).SelectMany(Mots));
        // Un document que le service Word de RIG v2 a reenregistre colle parfois deux mots (« MONTBONNOT-SAINT-MARTINRCS ») : les memes caracteres dans le meme ordre suffisent.
        static string Colle(string[] lignes) => string.Concat(lignes.Select(SansTypographie).SelectMany(x => x).Where(x => !char.IsWhiteSpace(x)));
        var documentEgal = (manquent.Count == 0 && deTrop.Count == 0 || Colle(texteV2) == Colle(texteV3)) && imagesV2 == word.Images;
        if (!documentEgal)
        {
            ecarts.Add($"document : manquent à la V3 {string.Join(", ", manquent.Take(6))} ; en trop {string.Join(", ", deTrop.Take(6))}"
                       + (imagesV2 == word.Images ? "" : $" ; images {imagesV2} V2, {word.Images} V3"));
        }
        // « --garder » : les documents egaux aussi, pour lire leur page a cote de celle de RIG v2.
        if (!documentEgal || Argument("--garder") is not null)
        {
            var dossier = Path.Combine(sortie, "serie-processus");
            Directory.CreateDirectory(dossier);
            await File.WriteAllBytesAsync(Path.Combine(dossier, $"{NomSur(l.Modele)}-{l.Edition}-v3{extension}"), octetsV3);
            await File.WriteAllBytesAsync(Path.Combine(dossier, $"{NomSur(l.Modele)}-{l.Edition}-v2.doc"), docV2);
            await File.WriteAllLinesAsync(Path.Combine(dossier, $"{NomSur(l.Modele)}-{l.Edition}-v2.txt"), texteV2);
            await File.WriteAllLinesAsync(Path.Combine(dossier, $"{NomSur(l.Modele)}-{l.Edition}-v3.txt"), texteV3);
            fluxV3.Save(Path.Combine(dossier, $"{NomSur(l.Modele)}-{l.Edition}-v3.xml"));
        }
        if (documentEgal && docx is not null && EcartsDeMiseEnPage(word, docV2, docx, Path.Combine(sortie, "word"), $"{NomSur(l.Modele)}-{l.Edition}") is { Count: > 0 } page)
        {
            documentEgal = false;
            ecarts.AddRange(page);
        }
        // Un modele « .html » : ses paragraphes au meme endroit en largeur (PositionHorizontale.cs).
        if (documentEgal && docx is null && ArgumentTirage is not null && word.Lire(docV2, ".doc", null) is { } pageV2 && word.Lire(octetsV3, extension, null) is { } pageV3
            && EcartsHorizontauxHtml(pageV2, pageV3).Ecarts is { Count: > 0 } decales)
        {
            documentEgal = false;
            ecarts.AddRange(decales);
        }
        return new(xmlEgal, documentEgal, champsV2.Count, total, ecarts.Count == 0 ? $"{champsV2.Count} champs, {total} mots{(docx is null ? "" : ", version Word")}" : string.Join(" ; ", ecarts.Take(5)), etat ? e.Parametres.Count : Remplis(champsV2));
    }

    private static string[] CivilitesDeLaListe(string[] lignes) => [.. lignes.Select(l => Regex.Replace(l, @"\b(Mr|Mme|Mlle|Me)\b", m => m.Value.ToUpperInvariant()))];

    /// <summary>Un code de modele en nom de fichier (« 3801_FICHE_CON/MAH »).</summary>
    private static string NomSur(string code) => string.Join("_", code.Split(Path.GetInvalidFileNameChars()));

    private static string Court(string s) => s.Length > 60 ? s[..60] + "…" : s;

    /// <summary>Le moment ou RIG v2 a range le XML de donnees de l'edition en GED : celui ou son moteur l'a ecrit (la date du jour de ses
    /// ULT DATECLAIR).</summary>
    private static async Task<DateTime> DateFluxV2Async(SqlConnection v2, int id)
    {
        await using var cmd = new SqlCommand("""
            SELECT g.GDRG_DATE_ARCHIVAGE FROM dbo.DEMANDE_EDITION AS d JOIN dbo.GED_RIG AS g ON g.GDRG_NUM_DOCUMENT = d.DMNED_NUM_DOCUMENT_FLUX WHERE d.DMNED_ID_DMNED = @id
            """, v2);
        cmd.Parameters.AddWithValue("@id", id);
        return await cmd.ExecuteScalarAsync() is DateTime d ? d : DateTime.Now;
    }
}
