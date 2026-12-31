using System.Data;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using RigV3.Base;
using RigV3.Contrats.Socle;
using RigV3.Serveur;
using RigV3.Serveur.Numerotation.Compteur;
using RigV3.Serveur.Socle.Echanges;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Supervision;

// Section « ECHANGES JUDICIAIRES », LES DOCUMENTS DU GREFFE VERS LE TRIBUNAL DIGITAL (Serveur\Socle\Echanges\TribunalDigitalDocuments.cs) et LES ACCUSES
// renvoyes aux plateformes, lot 29 du plan-9ec7f16d :
//   A. tous les envois et tous les fichiers dont l'archive des echanges garde les octets (cinq greffes), refaits par la V3 : memes octets ;
//   B. l'affaire de vingt editions tirees au sort par origine (RIG_DEV) : le numero que RIG v2 a ecrit sur l'edition, le nom de l'affaire ;
//   C. les editions que RIG_DEV destine au tribunal digital, prises par le planificateur : un zip valide, depose et non envoye ;
//   D. l'accuse, le compte rendu du fichier, le compte rendu de chaque document, un refus, un envoi inconnu, une piece absente ;
//   E. les accuses de reception que le greffe renvoie (avocats, saisines, retours) : memes octets que RIG v2.
internal static partial class BancJudiciaire
{
    /// <summary>Un courrier Word sans version PDF (tous ceux que RIG_DEV destine au portail). RIG_DEV ne garde aucun PDF tire d'un Word, mais RIG v2 y a compte les pages de chacun :
    /// vingt courriers d'une page et vingt de plusieurs, tires au sort ; le PDF de la V3 a le meme nombre de pages et porte du texte.</summary>
    private static async Task WordAsync(Banc b, Action<bool, string> exiger)
    {
        async Task<List<Dictionary<string, object?>>> Tirer(string pages) => await Lire(b.Rig, $"""
            SELECT TOP ({Tirage}) GDRG_ID_GED_RIG i, GDRG_FICHIER f, GDRG_NOM_FICHIER n, GDRG_NB_PAGE p FROM GED_RIG WHERE GDRG_NUM_DOCUMENT IN
              (SELECT TOP (20000) DMNED_NUM_DOCUMENT_EDITION FROM DEMANDE_EDITION WHERE DMNED_NUM_DOCUMENT_EDITION <> '' ORDER BY DMNED_ID_DMNED DESC)
              AND GDRG_EXTENSION = 'doc' AND GDRG_FICHIER IS NOT NULL AND GDRG_NB_PAGE {pages} ORDER BY HASHBYTES('SHA2_256', CONVERT(varchar(12), GDRG_ID_GED_RIG))
            """);
        List<Dictionary<string, object?>> tires = [.. await Tirer("= 1"), .. await Tirer("> 1")];
        var (memes, ecarts) = (0, new List<string>());
        foreach (var t in tires)
            try
            {
                using var pdf = UglyToad.PdfPig.PdfDocument.Open(await DocumentsTribunalDigital.PdfDuDocumentAsync((byte[])t["f"]!, (string)t["n"]!, null, default));
                var (voulues, lettres) = (Convert.ToInt32(t["p"], CultureInfo.InvariantCulture), pdf.GetPages().Sum(p => p.Letters.Count));
                if (pdf.NumberOfPages == voulues && lettres > 100) memes++; else ecarts.Add($"{t["i"]} ({voulues} et {pdf.NumberOfPages} pages, {lettres} lettres)");
            }
            catch (InvalidDataException e) { ecarts.Add($"{t["i"]} : {e.Message}"); }
        exiger(tires.Count == 2 * Tirage && memes == tires.Count, $"{memes}/{tires.Count} documents Word tirés au sort donnent un PDF au nombre de pages compté par RIG v2" + (ecarts.Count == 0 ? "" : " ; " + string.Join(" ; ", ecarts.Take(12))));
    }

    private static async Task DocumentsAsync(Banc b, Action<bool, string> exigerBrut)
    {
        void Exiger(bool ok, string quoi) => exigerBrut(ok, "Documents au tribunal digital : " + quoi);
        await using var edi = new SqlConnection(Serveur + "EDI_GREFFE_2025");
        await edi.OpenAsync();
        var greffes = (await Lire(edi, "SELECT CodeGreffeRIG g, CodeClientExperian c, CodeAbonneExperian a, CodeGreffeExtelia x FROM CODE_GREFFE WHERE CodeGreffeRIG IS NOT NULL AND CodeClientExperian IS NOT NULL AND CodeAbonneExperian IS NOT NULL"))
            .GroupBy(g => ((string)g["g"]!).Trim()).ToDictionary(g => g.Key, g => new GreffeInfogreffe(((string)g.First()["c"]!).Trim(), ((string)g.First()["a"]!).Trim(), (g.First()["x"] as string)?.Trim() ?? g.Key));
        static string V(System.Xml.XmlNode? n, string chemin) => MessagesExtelia.Valeur(n, chemin);
        static DateTime Le(System.Xml.XmlNode? racine) => DateTime.Parse(V(racine, "dateHeureGenerationXml"), CultureInfo.InvariantCulture);
        foreach (var v in await Lire(edi, "SELECT FLUSOR_CODE_GREFFE g, COUNT(*) n FROM FLUX_SORTANT WHERE FLUSOR_CODE_EDI = 'FLUX_TRID' GROUP BY FLUSOR_CODE_GREFFE ORDER BY 2 DESC"))
            Console.WriteLine($"INFO  : documents envoyés au tribunal digital par le greffe {v["g"]} : {v["n"]}");

        // --- A. Les envois et les fichiers de l'archive. L'envoi est relu en donnees, puis reecrit par la V3.
        static DocumentTransmis Relire(System.Xml.XmlNode envoi)
        {
            string? D(string code) => envoi.SelectNodes("donneeFonctionnelle")!.Cast<System.Xml.XmlNode>().Where(d => V(d, "codeDonnee") == code).Select(d => V(d, "valeurDonnee")).FirstOrDefault();
            var (role, nature, coffre, nom) = (D("NUMERO_AFFAIRE")!, V(envoi, "envoiPieceJointe/typePieceJointe"), V(envoi, "envoiPieceJointe/action") == "DEPOSE_COFFRE", V(envoi, "envoiPieceJointe/nomPieceJointeDansCoffre"));
            return new(role, D("NOM_AFFAIRE")!, nature, coffre, nom.Length > 0 ? nom[$"{role}_{nature}_".Length..^4] : "", D(coffre ? "DESTINATAIRE_SIREN" : "PARTIE_SIREN"), D(coffre ? "DESTINATAIRE_IDENUM" : "PARTIE_IDENUM"), D("PARTIE_SIREN"));
        }
        var envoyes = await Lire(edi, "SELECT FLUSOR_ID_FLUSOR i, FLUSOR_CODE_GREFFE g, FLUSOR_FLUX f, FLUSOR_REFERENCE r, FLUSOR_DATE_CREATION d FROM FLUX_SORTANT WHERE FLUSOR_CODE_EDI = 'FLUX_TRID' AND FLUSOR_FLUX IS NOT NULL AND FLUSOR_ETAT = 2");
        var (justes, ecarts) = (0, new List<string>());
        foreach (var e in envoyes)
        {
            var (octets, codes) = ((byte[])e["f"]!, greffes[((string)e["g"]!).Trim()]);
            var racine = MessagesExtelia.Lire(octets).DocumentElement;
            var d = Relire(racine!.SelectSingleNode("envoi")!);
            var v3 = MessagesExtelia.Ecrire(DocumentsTribunalDigital.Composer([(d, (int)e["i"]!, DocumentsTribunalDigital.NomPiece(codes, 1, (DateTime)e["d"]!, 2, "pdf"))], codes, V(racine, "destinataire"), Le(racine)));
            if (v3.AsSpan().SequenceEqual(octets) && DocumentsTribunalDigital.Reference(d) == (string)e["r"]!) justes++; else ecarts.Add($"{e["i"]} ({PremierEcart(octets, v3)})");
        }
        Exiger(envoyes.Count >= 20 && ecarts.Count == 0, $"{justes}/{envoyes.Count} envois de {envoyes.Select(e => e["g"]).Distinct().Count()} greffes aux octets que RIG v2 a envoyés{(ecarts.Count == 0 ? "" : " ; écarts : " + string.Join(" ; ", ecarts.Take(5)))}");
        var fichiers = await Lire(edi, "SELECT FICSOR_NOM_FICHIER n, FICSOR_FICHIER_XMLT_NOM x, FICSOR_FICHIER_XMLT f FROM FICHIER_SORTANT WHERE FICSOR_CODE_EDI = 'FLUX_TRID' AND FICSOR_FICHIER_XMLT IS NOT NULL");
        (justes, ecarts) = (0, []);
        foreach (var f in fichiers)
        {
            var (octets, nom) = ((byte[])f["f"]!, MessagesExtelia.Decoder((string)f["n"]!)!);
            var racine = MessagesExtelia.Lire(octets).DocumentElement!;
            var codes = greffes.First(g => g.Value.CodeClient == nom.Client && g.Value.CodeAbonne == nom.Abonne).Value;
            var numero = int.Parse(nom.Transmission, CultureInfo.InvariantCulture);
            var v3 = MessagesExtelia.Ecrire(DocumentsTribunalDigital.Composer([.. racine.SelectNodes("envoi")!.Cast<System.Xml.XmlNode>().Select((e, i) =>
                (Relire(e), int.Parse(V(e, "identifiantEnvoi/numeroEnvoi"), CultureInfo.InvariantCulture), DocumentsTribunalDigital.NomPiece(codes, numero, nom.Le, i + 2, "PDF")))], codes, V(racine, "destinataire"), Le(racine)));
            var memeNom = DepotsInpi.NomExtelia(codes.CodeClient, codes.CodeAbonne, numero, nom.Le, "XMLTC", 1, "TRID", "xml") == (string)f["x"]!;
            if (memeNom && v3.AsSpan().SequenceEqual(octets)) justes++; else ecarts.Add($"{f["n"]} ({(memeNom ? PremierEcart(octets, v3) : "nom")})");
        }
        Exiger(fichiers.Count >= 20 && ecarts.Count == 0, $"{justes}/{fichiers.Count} fichiers réunis, aux octets et aux noms de RIG v2{(ecarts.Count == 0 ? "" : " ; écarts : " + string.Join(" ; ", ecarts.Take(5)))}");

        // --- B. L'affaire de chaque origine d'edition.
        foreach (var t in new[] { "INSTANCE", "TRIBUNAL_DIGITAL_ENVOI", "DEMANDE_EDITION_TRIBUNAL_DIGITAL", "DEMANDE_EDITION", "GED_RIG", "PARTIE", "VIDIGED_INDEX", "EVENEMENT_PROCEDURE", "DEPOT_PC", "PROCEDURE_COLLECTIVE", "PREVENTION", "MESURE", "BODACC", "PUBLICITE" })
            await Lire(b.Greffe, $"DROP TABLE IF EXISTS v2.{t}");
        var tirees = new List<Dictionary<string, object?>>();
        foreach (var source in new[] { "INSTANCE", "EVT_PROC", "DEPOT_PC", "DECISION_JUD", "DECI_JUDICIAIRE", "VIDIGED_INDEX" })
            tirees.AddRange(await Lire(b.Rig, $"SELECT TOP ({Tirage}) DMNED_ID_DMNED i, DMNED_CODE_ENTITE_SOURCE c, DMNED_VALEUR_ID_SOURCE v, DMNED_LES_NUMEROS n FROM DEMANDE_EDITION WHERE DMNED_DATE_CREATION >= '{Depuis}' AND DMNED_TRIBUNAL_DIGITAL_NATURE_DOC IS NOT NULL "
                + "AND DMNED_CODE_ENTITE_SOURCE = @c AND DMNED_LES_NUMEROS <> '' ORDER BY HASHBYTES('SHA2_256', CONVERT(varchar(12), DMNED_ID_DMNED))", ("@c", source)));
        const string td = "SELECT DETD_ID_DMNED FROM dbo.DEMANDE_EDITION_TRIBUNAL_DIGITAL";
        var editions = $"SELECT * FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMNED IN ({string.Join(",", tirees.Select(t => t["i"]))}) OR DMNED_ID_DMNED IN ({td})";
        await Copier(b, editions, "v2.DEMANDE_EDITION");
        string Vers(string origine) => $"SELECT DMNED_VALEUR_ID_SOURCE FROM ({editions}) e WHERE DMNED_CODE_ENTITE_SOURCE IN ({origine})";
        await Copier(b, $"SELECT * FROM dbo.DEPOT_PC WHERE DPTPC_NUMERO_SOURCE IN ({Vers("'DEPOT_PC'")})", "jeu.DepotProcedureV2");
        await Copier(b, $"SELECT * FROM dbo.EVENEMENT_PROCEDURE WHERE EVNPR_NUMERO_SOURCE IN ({Vers("'EVT_PROC'")}) OR EVNPR_ID_EVNPR IN (SELECT DPTPC_ID_EVNPR FROM dbo.DEPOT_PC WHERE DPTPC_NUMERO_SOURCE IN ({Vers("'DEPOT_PC'")}))", "jeu.EvenementV2");
        await Copier(b, $"SELECT * FROM dbo.DECISION_JUDICIAIRE WHERE DCJDC_NUMERO_SOURCE IN ({Vers("'DECI_JUDICIAIRE'")}) OR CONVERT(varchar(12), DCJDC_ID_DCJDC) IN ({Vers("'DECISION_JUD'")})", "jeu.DecisionV2");
        await Copier(b, $"SELECT * FROM dbo.VIDIGED_INDEX WHERE CONVERT(varchar(12), VGIDX_ID_VGIDX) IN ({Vers("'VIDIGED_INDEX'")})", "v2.VIDIGED_INDEX");
        // Une procédure ou une prévention dont le dossier est un non-inscrit : ce dossier se pose avant elle.
        await Copier(b, "SELECT NINSC_ID_NINSC AS Id, CONVERT(bit, 1) AS EstMorale, 'NON-INSCRIT ' + CONVERT(varchar(12), NINSC_ID_NINSC) AS Denomination FROM dbo.NON_INSCRIT WHERE NINSC_ID_NINSC IN (SELECT PRCLL_ID_NINSC FROM dbo.PROCEDURE_COLLECTIVE WHERE PRCLL_ID_DSRCS IS NULL) OR NINSC_ID_NINSC IN (SELECT PREVE_ID_NINSC FROM dbo.PREVENTION WHERE PREVE_ID_DSRCS IS NULL)", "jeu.NonInscrit");
        await Copier(b, "SELECT * FROM dbo.PROCEDURE_COLLECTIVE", "jeu.ProcedureCollectiveV2");
        await Copier(b, "SELECT * FROM dbo.PREVENTION", "jeu.PreventionV2");
        await Copier(b, "SELECT * FROM dbo.MESURE", "jeu.MesureV2");
        await Copier(b, "SELECT INSTN_ID_INSTN, INSTN_NUM_ROLE, INSTN_NUMERO_SOURCE, INSTN_NOM_COURANT, INSTN_ID_PRCLL, INSTN_ID_PREVE, INSTN_DATE_ENROLEMENT FROM dbo.INSTANCE", "jeu.InstanceV2");
        await Copier(b, "SELECT PRT_ID_PRT, PRT_ID_INSTN, PRT_QUALIF_PARTIE, PRT_NUM_ORDRE, PRT_DESIGNATION FROM dbo.PARTIE WHERE PRT_NUM_ORDRE <= 3 OR PRT_QUALIF_PARTIE NOT LIKE '%1'", "jeu.PartieNommeeV2");
        await Copier(b, "SELECT * FROM dbo.TRIBUNAL_DIGITAL_NATURE_DOC", "v2.TRIBUNAL_DIGITAL_NATURE_DOC");
        int memesNumeros = 0, memesNoms = 0;
        var refuses = new List<string>();
        var parOrigine = new Dictionary<string, int>();
        await using (var tx = (SqlTransaction)await b.Greffe.BeginTransactionAsync())
        {
            var geste = MessagesExtelia.Geste(b.Greffe, tx, DateTime.Now, new DistributeurNumeros());
            foreach (var t in tirees)
                try
                {
                    var (role, nom, _) = await DocumentsTribunalDigital.AffaireAsync(geste, (string)t["c"]!, ((string)t["v"]!).Trim(), default);
                    var numeros = ((string)t["n"]!).Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    if (numeros.Contains(role)) { memesNumeros++; parOrigine[(string)t["c"]!] = parOrigine.GetValueOrDefault((string)t["c"]!) + 1; } else refuses.Add($"{t["c"]} {t["i"]} : {role} au lieu de {string.Join(' ', numeros)}");
                    await using var r = await geste.LireAsync("""
                        SELECT 1 FROM (SELECT INSTN_NOM_COURANT n FROM jeu.InstanceV2 WHERE INSTN_NUM_ROLE = @r UNION ALL SELECT PRCLL_NOM_AFFAIRE FROM jeu.ProcedureCollectiveV2 WHERE PRCLL_NUM_PC = @r
                            UNION ALL SELECT PREVE_NOM_AFFAIRE FROM jeu.PreventionV2 WHERE PREVE_NUM_PRV = @r) x WHERE n = @n
                        """, default, new SqlParameter("@r", role), new SqlParameter("@n", nom));
                    if (await r.ReadAsync()) memesNoms++;
                }
                catch (InvalidOperationException e) { refuses.Add($"{t["c"]} {t["i"]} : {e.Message}"); }
        }
        foreach (var r in refuses.Take(8)) Console.WriteLine("INFO  : " + r);
        Exiger(tirees.Count >= 100 && refuses.Count == 0, $"l'affaire de {memesNumeros}/{tirees.Count} éditions tirées au sort est celle que RIG v2 a écrite dessus ({string.Join(", ", parOrigine.Select(p => $"{p.Value} {p.Key}"))}) ; {memesNoms} portent encore le nom courant de l'affaire (les autres ont été renommées à la main)");

        // --- C. Les editions destinees au tribunal digital, au fil du planificateur ; leur PDF est celui de la GED, ou fabrique quand elle ne le garde pas.
        await Copier(b, "SELECT * FROM dbo.DEMANDE_EDITION_TRIBUNAL_DIGITAL", "v2.DEMANDE_EDITION_TRIBUNAL_DIGITAL");
        await Lire(b.Greffe, "UPDATE v2.DEMANDE_EDITION_TRIBUNAL_DIGITAL SET DETD_ID_TDE = NULL");
        await Copier(b, "SELECT TOP (0) * FROM dbo.TRIBUNAL_DIGITAL_ENVOI", "v2.TRIBUNAL_DIGITAL_ENVOI");
        await Copier(b, $"SELECT * FROM dbo.GED_RIG WHERE GDRG_NUM_DOCUMENT IN (SELECT DMNED_NUM_DOCUMENT_EDITION FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMNED IN ({td}))", "v2.GED_RIG");
        await Lire(b.Greffe, "UPDATE v2.GED_RIG SET GDRG_FICHIER_PDF = @p, GDRG_DATE_FICHIER_PDF = DATEADD(day, 1, GDRG_DATE_ARCHIVAGE) WHERE GDRG_FICHIER IS NULL AND GDRG_FICHIER_PDF IS NULL", ("@p", PdfFabrique));
        await WordAsync(b, Exiger);
        var attendus = (int)(await Lire(b.Greffe, "SELECT COUNT(*) n FROM v2.DEMANDE_EDITION_TRIBUNAL_DIGITAL"))[0]["n"]!;
        var (reception, sortie) = (Path.Combine(b.Dossier, "trid-recus"), Path.Combine(b.Dossier, "trid-sortie"));
        Directory.CreateDirectory(reception);
        var nous = greffes[Greffe];
        (string, string?)[] cles = [("Echanges:TribunalDigital:Greffes", Greffe), ("Echanges:TribunalDigital:DossierReception", reception), ("Echanges:TribunalDigital:DossierSchemas", Schemas),
            ("Echanges:TribunalDigital:Destinataire", "10200001"), ($"Echanges:TribunalDigital:{Greffe}:CodeClient", nous.CodeClient), ($"Echanges:TribunalDigital:{Greffe}:CodeAbonne", nous.CodeAbonne),
            ($"Echanges:TribunalDigital:{Greffe}:CodeGreffeExtelia", nous.CodeGreffeExtelia), ($"Echanges:TribunalDigital:{Greffe}:Nom", "Grenoble"), (EnvoiAvisRcsBanqueDeFrance.CleDossierSortie, sortie)];
        var commune = new BaseRig(b.ChaineCommune);
        EchangeTribunalDigital Echange(IConfiguration c) => new(new CatalogueGreffes(commune, c), commune, new DistributeurNumeros(), new JournalErreurs(commune, NullLogger<JournalErreurs>.Instance), new ReglagesSupervision(), c, NullLogger<EchangeTribunalDigital>.Instance);
        await Lire(b.Greffe, "IF OBJECT_ID('v2.DEMAT_TRIBUNAL_DIGITAL_CREFO') IS NOT NULL DELETE FROM v2.DEMAT_TRIBUNAL_DIGITAL_CREFO");
        await Copier(b, "SELECT TOP (0) * FROM dbo.DEMAT_TRIBUNAL_DIGITAL_CREFO", "v2.DEMAT_TRIBUNAL_DIGITAL_CREFO");
        var sans = Configuration(cles);
        await TourAsync(Echange(sans), new CatalogueGreffes(commune, sans));
        Exiger((await Lire(b.Greffe, "SELECT COUNT(*) n FROM v2.TRIBUNAL_DIGITAL_ENVOI"))[0]["n"] is 0, "éteint par défaut : sans Echanges:TribunalDigital:DestinataireDocuments, aucun document n'est préparé");
        var configuration = Configuration([.. cles, ("Echanges:TribunalDigital:DestinataireDocuments", "10220001")]);
        var (echange, catalogue) = (Echange(configuration), new CatalogueGreffes(commune, configuration));
        var deja = (await JournalAsync(b)).Count;
        await TourAsync(echange, catalogue, EchangeJudiciaire.ChargeEnvoyer);
        string[] Zips() => Directory.Exists(sortie) ? [.. Directory.GetFiles(sortie, "*TENVOIPTRID.zip").Order()] : [];
        var zips = Zips();
        var (valides, pieces, nomZip) = (0, 0, zips.Length == 1 ? Path.GetFileName(zips[0]) : "");
        var numeros3 = new List<string>();
        if (zips.Length == 1)
        {
            using var zip = ZipFile.OpenRead(zips[0]);
            var technique = MessagesExtelia.Octets(MessagesExtelia.XmlTechnique(zip)!);
            if (MessagesExtelia.Valider(technique, Path.Combine(Schemas, "EdiTRID", "trid_envoi.xsd")) is null) valides = 1;
            foreach (System.Xml.XmlNode e in MessagesExtelia.Lire(technique).DocumentElement!.SelectNodes("envoi")!)
            {
                numeros3.Add(V(e, "identifiantEnvoi/numeroEnvoi"));
                if (zip.GetEntry(V(e, "envoiPieceJointe/fichierPieceJointe")) is { } p && MessagesExtelia.Octets(p).AsSpan().StartsWith("%PDF"u8)) pieces++;
            }
        }
        var dits = (await JournalAsync(b)).Skip(deja).Select(j => j.Split('\n')[0]).ToList();
        var partis = (int)(await Lire(b.Greffe, "SELECT COUNT(*) n FROM v2.TRIBUNAL_DIGITAL_ENVOI WHERE TDE_ETAT = '3' AND TDE_NUM_AFFAIRE <> '' AND TDE_NUMEROS_ENVOI <> '' AND TDE_DATE_ENVOI IS NOT NULL"))[0]["n"]!;
        Exiger(attendus > 0 && partis == attendus && valides == 1 && pieces == attendus, $"{pieces}/{attendus} éditions de RIG_DEV destinées au portail réunies en un zip valide par son schéma, déposé et non envoyé, suivies à l'état 3{(dits.Count == 0 ? "" : " ; journal : " + string.Join(" | ", dits.Take(3)))}");
        await TourAsync(echange, catalogue, EchangeJudiciaire.ChargeEnvoyer);
        Exiger(Zips().Length == 1, "un second passage ne renvoie rien");

        // --- D. Ce que le portail repond, sur les vrais messages de l'archive dont seul le numero change.
        string Reponse(string type, int n) => Path.Combine(reception, $"C{nous.CodeClient}A{nous.CodeAbonne}L{n:D6}D20261225H090000T{type}PTRID.xml");
        string Message(string racine, string suite) => $"<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<{racine}><version>V2014.01</version><emetteur>10220001</emetteur><destinataire>{nous.CodeClient}{nous.CodeAbonne}</destinataire><dateHeureGenerationXml>2026-12-25T09:00:00</dateHeureGenerationXml>"
            + $"<nomFichierRecu>{nomZip}</nomFichierRecu><dateHeureFichierRecu>2026-12-25T08:59:00</dateHeureFichierRecu>{suite}</{racine}>";
        await File.WriteAllTextAsync(Reponse("ARGEN", 1), Message("ARGEN", ""));
        await File.WriteAllTextAsync(Reponse("CTGEN", 2), Message("CTGEN", $"<traitementFichier><accepte><nombreFormalitesAcceptees>{attendus}</nombreFormalitesAcceptees></accepte></traitementFichier>"));
        var vrais = await Lire(edi, "SELECT FLUENT_FLUX f FROM FLUX_ENTRANT WHERE FLUENT_CODE_EDI = 'FLUX_TRID_CR' AND FLUENT_FLUX IS NOT NULL ORDER BY FLUENT_ID_FLUENT");
        var refuse = 0;
        for (var i = 0; i < numeros3.Count; i++)
        {
            var texte = Regex.Replace(Encoding.UTF8.GetString((byte[])vrais[i % vrais.Count]["f"]!), "<numeroEnvoi>[^<]*", "<numeroEnvoi>" + numeros3[i]);
            if (i == 0)
            {
                refuse = 1;
                texte = Regex.Replace(Regex.Replace(texte, "<codeEtat>[^<]*</codeEtat>", "<codeEtat>KO</codeEtat><erreurEnvoi><codeErreur>ERREUR</codeErreur><libelleErreur>Motif du banc</libelleErreur></erreurEnvoi>"), "<action>[^<]*", "<action>ERREUR");
            }
            await File.WriteAllTextAsync(Reponse("CRENV", 10 + i), texte);
        }
        deja = (await JournalAsync(b)).Count;
        await TourAsync(echange, catalogue, EchangeJudiciaire.ChargeRecevoir, EchangeJudiciaire.ChargeIntegrer);
        dits = [.. (await JournalAsync(b)).Skip(deja).Select(j => j.Split('\n')[0])];
        var suivi = (await Lire(b.Greffe, "SELECT SUM(CASE WHEN TDE_ETAT = '4' AND TDE_ACTION = 'DEPOSE_COFFRE' AND TDE_DATE_CR IS NOT NULL THEN 1 ELSE 0 END) ok, SUM(CASE WHEN TDE_ETAT = '9' AND TDE_ERREUR_SES = 'Erreur SES : Motif du banc' THEN 1 ELSE 0 END) ko, SUM(CASE WHEN TDE_DATE_SES_AR = '2026-12-25T08:59:00' THEN 1 ELSE 0 END) ar FROM v2.TRIBUNAL_DIGITAL_ENVOI"))[0];
        var fichier3 = (await Lire(b.Commune, "SELECT EtatCompteRendu e, AccuseRecuLe a, Etat s FROM edi.FichierSortant WHERE Nom = @n", ("@n", nomZip)))[0];
        Exiger(suivi["ok"] is int ok && ok == attendus - refuse && suivi["ko"] is 1 && suivi["ar"] is int ar && ar == attendus && (string?)fichier3["e"] == "TC" && fichier3["a"] is not null && dits.Count == 0,
            $"le fichier accusé et traité, {suivi["ok"]} documents déposés au coffre (état 4), 1 refusé avec son motif (état 9){(dits.Count == 0 ? "" : " ; journal : " + string.Join(" | ", dits.Take(3)))}");
        await File.WriteAllTextAsync(Reponse("CRENV", 90), Regex.Replace(Encoding.UTF8.GetString((byte[])vrais[0]["f"]!), "<numeroEnvoi>[^<]*", "<numeroEnvoi>999999999"));
        await File.WriteAllTextAsync(Reponse("CTGEN", 91), Message("CTGEN", "<traitementFichier><rejetFichier><codeErreur>AUTRE_ERREUR</codeErreur><libelleErreur>Rejet du banc</libelleErreur></rejetFichier></traitementFichier>"));
        deja = (await JournalAsync(b)).Count;
        await TourAsync(echange, catalogue, EchangeJudiciaire.ChargeRecevoir, EchangeJudiciaire.ChargeIntegrer);
        var journal = string.Join(" ", (await JournalAsync(b)).Skip(deja));
        var rejete = (await Lire(b.Commune, "SELECT EtatCompteRendu e, Etat s FROM edi.FichierSortant WHERE Nom = @n", ("@n", nomZip)))[0];
        Exiger(journal.Contains("numéro d'envoi 999999999", StringComparison.Ordinal) && journal.Contains("Rejet du banc", StringComparison.Ordinal) && (string?)rejete["e"] == "RT" && rejete["s"] is 7,
            $"un envoi inconnu et un fichier rejeté se disent au journal, le fichier rejeté passe en erreur (état {rejete["s"]}{(rejete["s"] is 7 ? "" : " ; journal : " + journal[..Math.Min(400, journal.Length)])})");
        // Un document sans PDF ne part pas, l'autre part.
        await Lire(b.Greffe, "UPDATE v2.DEMANDE_EDITION_TRIBUNAL_DIGITAL SET DETD_ID_TDE = NULL WHERE DETD_ID_DETD <= 2; DELETE FROM v2.GED_RIG WHERE GDRG_NUM_DOCUMENT = (SELECT DMNED_NUM_DOCUMENT_EDITION FROM v2.DEMANDE_EDITION JOIN v2.DEMANDE_EDITION_TRIBUNAL_DIGITAL ON DETD_ID_DMNED = DMNED_ID_DMNED WHERE DETD_ID_DETD = 1)");
        await TourAsync(echange, catalogue, EchangeJudiciaire.ChargeEnvoyer);
        var absent = (await Lire(b.Greffe, "SELECT (SELECT TDE_ETAT FROM v2.TRIBUNAL_DIGITAL_ENVOI JOIN v2.DEMANDE_EDITION_TRIBUNAL_DIGITAL ON DETD_ID_TDE = TDE_ID_TDE WHERE DETD_ID_DETD = 1) a, (SELECT TDE_ETAT FROM v2.TRIBUNAL_DIGITAL_ENVOI JOIN v2.DEMANDE_EDITION_TRIBUNAL_DIGITAL ON DETD_ID_TDE = TDE_ID_TDE WHERE DETD_ID_DETD = 2) b"))[0];
        Exiger((string?)absent["a"] == "8" && (string?)absent["b"] == "3" && (await JournalAsync(b)).Any(j => j.Contains("n'est pas dans la GED", StringComparison.Ordinal)), $"un document absent de la GED reste à l'état 8 et se dit, l'autre part ({absent["a"]}, {absent["b"]})");

        // --- E. Les accuses renvoyes par le greffe, compares a l'archive (tous greffes, un par fichier recu).
        var accuses = await Lire(edi, """
            SELECT s.FICSOR_NOM_FICHIER n, s.FICSOR_FICHIER f, e.FICENT_NOM_FICHIER r, e.FICENT_DATE_CREATION d, e.FICENT_CODE_EDI c, s.FICSOR_CODE_EDI x FROM FICHIER_SORTANT AS s JOIN FICHIER_ENTRANT AS e ON e.FICENT_ID_FICENT = s.FICSOR_ID_FICENT_AR
            WHERE s.FICSOR_CODE_EDI IN ('DEMAT_RPJC_AR', 'CREFO_JUD_AR', 'MAJFO_JUD_AR', 'FLUX_TRID_AR', 'DEMAT_COFFRE_FORT_AR') AND s.FICSOR_FICHIER IS NOT NULL ORDER BY s.FICSOR_ID_FICSOR
            """);
        (justes, ecarts) = (0, []);
        await using var baseAccuses = await BaseJetable.CreerAsync("JudiciaireAccuses");
        await Migrateur.AppliquerAsync(baseAccuses.Connexion, Path.Combine(RacineDepot(), "Base", "migrations"));
        await using var cn = new SqlConnection(baseAccuses.Connexion);
        await cn.OpenAsync();
        async Task<SqlConnection> Ouvrir(CancellationToken ct) { var c = new SqlConnection(baseAccuses.Connexion); await c.OpenAsync(ct); return c; }
        foreach (var a in accuses)
        {
            var (octets, nom) = ((byte[])a["f"]!, MessagesExtelia.Decoder((string)a["n"]!)!);
            var racine = MessagesExtelia.Lire(octets).DocumentElement;
            var codes = greffes.First(g => g.Value.CodeClient == nom.Client && g.Value.CodeAbonne == nom.Abonne);
            var type = new TypeFichierInfogreffe((string)a["x"]!, nom.Type, nom.Plateforme, nom.Type + nom.Plateforme, V(racine, "destinataire"));
            await Lire(cn, """
                UPDATE edi.FichierEntrant SET IdAccuseEnvoye = NULL; DELETE FROM edi.FichierSortant; DELETE FROM edi.FichierEntrant; DELETE FROM edi.NumTransmission;
                INSERT INTO edi.FichierEntrant (CodeEdi, Etat, Nom, Type, Contenu, CreeLe) VALUES (@e, 2, @n, 'XML', 0x00, @le); INSERT INTO edi.NumTransmission (CodeNumTransmission, CodeGreffe, Numero) VALUES (@c, @g, @x);
                """, ("@e", a["c"]), ("@n", a["r"]), ("@le", a["d"]), ("@c", type.CodeNumTransmission), ("@g", codes.Key), ("@x", int.Parse(nom.Transmission, CultureInfo.InvariantCulture) - 1));
            var types = new Dictionary<string, TypeFichierInfogreffe> { [(string)a["c"]!] = type };
            var refait = await TransmissionsInfogreffe.AccuserAsync(cn, Ouvrir, codes.Key, codes.Value, Schemas, Path.Combine(b.Dossier, "accuses"), () => nom.Le, default, types);
            if (refait.Count == 1 && refait[0].Erreur is null && refait[0].Nom == (string)a["n"]! && (await File.ReadAllBytesAsync(refait[0].Chemin)).AsSpan().SequenceEqual(octets)) justes++;
            else ecarts.Add($"{a["n"]} ({(refait.Count == 1 ? refait[0].Erreur ?? PremierEcart(octets, await File.ReadAllBytesAsync(refait[0].Chemin)) : refait.Count + " accusés")})");
        }
        Exiger(accuses.Count >= 20 && ecarts.Count == 0, $"accusés renvoyés aux plateformes : {justes}/{accuses.Count} aux octets de RIG v2 ({string.Join(", ", accuses.GroupBy(a => a["x"]).Select(g => $"{g.Count()} {g.Key}"))}){(ecarts.Count == 0 ? "" : " ; écarts : " + string.Join(" ; ", ecarts.Take(5)))}");
        var rendus = Directory.GetFiles(sortie, "*TARGENPTRID.xml").Length;
        Exiger(rendus > 0, $"les comptes rendus du portail reçus ici ont chacun leur accusé déposé ({rendus})");
    }

    private static string RacineDepot()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (!Directory.Exists(Path.Combine(d!.FullName, "Base", "migrations"))) d = d.Parent!;
        return d.FullName;
    }
}
