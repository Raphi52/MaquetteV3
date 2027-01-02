using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using RigV3.Base;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.Echanges;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.Editions;
using RigV3Desktop.Pont;
using UglyToad.PdfPig;

internal static partial class Programme
{
    private const int LettrePremium = 4427122, Imprime = 4435276;
    private const string Notification = "LOT2_JC_NOTIFGAL_LSE", Formulaire = "3801_JLRAR";

    private static bool ExtracteursLrar()
    {
        CompositionOrdonnance();
        Exiger(FluxModelesHtml.SaitExtraire("EDIT_LRAR", Formulaire), "LRAR 4435276 : extraction du formulaire");
        Exiger(FluxModelesHtml.SaitExtraire("EDIT_EPI", Notification), "LRAR 4427122 : extraction de la notification");
        Exiger(!FluxModelesHtml.SaitExtraire("EDIT_EPI", Formulaire) && !FluxModelesHtml.SaitExtraire("EDIT_LRAR", Notification),
            "LRAR : imprimé et notification ne sont pas interchangeables");
        // Numero.cls:949,975,1000-1008 : début B, octet 203, clé (104+98) % 103, fin.
        Exiger(FluxLrar.CodeBarre("\u00cb") == "\u00d1\u00cb\u00cc\u00d3", "LRAR : Code 128, octet 203 et clé V2");
        var refuse = false;
        try { FluxLrar.CodeBarre("\u00cc"); }
        catch (InvalidDataException) { refuse = true; }
        Exiger(refuse, "LRAR : Code 128, octet 204 hors alphabet V2");
        return Echecs.Count == 0;
    }

    private static async Task CourrierLrarAsync(SqlConnection v3, SqlConnection v2)
    {
        TaillesDImage();
        // Lire le mode effectif, pas seulement la présence d'un numéro : les copies
        // non imprimées peuvent porter le même numéro que l'envoi dans RIG_DEV.
        await using var preuves = new SqlCommand("""
            SELECT COUNT(*) FROM dbo.DEMANDE_EDITION e JOIN dbo.DEMANDE d ON d.DMND_ID_DMND=e.DMNED_ID_DMND
            JOIN dbo.LRAR_INFOS l ON l.LRARI_NUM_LRAR=e.DMNED_NUM_LRAR
            WHERE e.DMNED_PHASE_TRAITEMENT='E' AND e.DMNED_IMPRESSION=1 AND (
                (e.DMNED_ID_DMNED=@lettre AND d.DMND_CODE_PROSS='ORDOSIGN' AND e.DMNED_LOT='AMIJUD'
                 AND e.DMNED_MODE_ENVOI=64 AND l.LRARI_TYPE='CIPREMIUM_LRAR' AND l.LRARI_ID_ENVELOPPE IS NOT NULL)
                OR (e.DMNED_ID_DMNED=@imprime AND d.DMND_CODE_PROSS='MPC' AND e.DMNED_MODE_ENVOI=8 AND l.LRARI_TYPE='LRAR'))
            """, v2);
        preuves.Parameters.AddWithValue("@lettre", LettrePremium);
        preuves.Parameters.AddWithValue("@imprime", Imprime);
        Exiger((int)(await preuves.ExecuteScalarAsync())! == 2, "LRAR : RIG_DEV, notification Premium émise et imprimé postal distinct");
        foreach (var id in new[] { Imprime, LettrePremium })
        {
            var e = await MoteurModelesHtml.EditionAsync(v3, id, default)
                ?? throw new InvalidDataException($"LRAR {id} : demande locale absente.");
            var modele = id == Imprime ? Formulaire : Notification;
            var m = await MoteurModelesHtml.ModeleAsync(v3, modele, default, MoteurModelesHtml.Origine)
                ?? throw new InvalidDataException($"LRAR {id} : maquette absente.");
            var reference = await FluxV2Async(v2, id) ?? throw new InvalidDataException($"LRAR {id} : témoin XML absent.");
            async Task ComparerChamps(SqlConnection cn, MoteurModelesHtml.Edition demande)
            {
                var flux = await FluxModelesHtml.FluxAsync(cn, demande, default, e.Creation)
                    ?? throw new InvalidDataException($"LRAR {id} : extraction impossible.");
                var attendus = Champs(m, reference);
                var obtenus = Champs(m, flux);
                var ecarts = attendus.Except(obtenus).Concat(obtenus.Except(attendus)).Select(x => x.Champ).Distinct();
                Exiger(attendus.Count > 0 && attendus.SequenceEqual(obtenus),
                    $"LRAR {id} : {attendus.Count} champs du modèle, chaque occurrence, écarts [{string.Join(", ", ecarts)}]");
            }

            var e2 = await MoteurModelesHtml.EditionAsync(v2, id, default, "dbo");
            if (e2?.NumeroDocument is not { } num || await DocumentV2Async(v2, num) is not { } doc)
                throw new InvalidDataException($"LRAR {id} : archive V2 absente.");
            Exiger(e.Maquette == modele && e.Processus == e2.Processus && e.Designation == e2.Designation
                && e.BlocAdresse == e2.BlocAdresse && e.IdSource == e2.IdSource, $"LRAR {id} : processus, source et adresse");
            if (id == Imprime)
            {
                var pdfV2 = await WordProtege.ConvertirAsync(doc, ".doc");
                await ComparerChamps(v3, e);
                var numero = await NumeroAttribueAsync(v3, "SELECT NumeroRecommande FROM edi.Edition WHERE Id=@id");
                var document = (await MoteurModelesHtml.DocumentAsync(v3, e, e.Creation, default, word: false))?.Contenu
                    ?? throw new InvalidDataException("Imprimé non produit.");
                // Le témoin de mise en page : le DOC de RIG v2, ses trois codes (illisibles sans la police) remplacés par les barres de la V3.
                var docTemoin = CodesDessines(doc, numero);
                ComparerDocLrar(id, docTemoin, document);
                var pdfV3 = await WordProtege.ConvertirAsync(document, ".doc");
                ComparerPdfLrar(id, await WordProtege.ConvertirAsync(docTemoin, ".doc"), pdfV3);
                await LectureImprimeAsync(v3, v2, m, numero, pdfV2, pdfV3);
            }
            else if (SeulementImprimeLrar) continue;
            // fix-ok: 4435276 perdait 111 caractères sur 701 avec le HTML direct.
            // 4427122 gardait son texte mais Word décalait 58 positions. Comparer les
            // DOC rouverts avec le moteur de chaque usage, sans tolérance géométrique.
            // Le service V2 rouvre le DOC pour SavePDF (FileTraitementThread.cs:150-155).
            // Le témoin reste hors de la base et de la file d'envoi simulées.
            else
            {
                await PlierAsync(v3, e, doc, ComparerChamps);
                var facture = await TemoinOrdonnanceAsync(v2);
                await PlierAsync(v3, e, doc, ComparerChamps, facture);
            }
        }
    }

    private static void ComparerDocLrar(int id, byte[] temoin, byte[] produit, bool parasite = false)
    {
        using var word = new LecteurWord();
        var original = word.Lire(temoin, ".doc");
        var archive = word.Lire(produit, ".doc");
        // La ligne parasite de RIG v2 (TirageImprimesAsync) est un paragraphe chez lui, un saut de ligne dans la copie qui la reproduit : le texte suivi se compare.
        static string Suivi(string[]? p) => Regex.Replace(string.Concat(p ?? []), @"\s", "");
        Exiger(original is { Length: > 0 } && archive != null && (parasite ? Suivi(original) == Suivi(archive) : original.SequenceEqual(archive)),
            $"LRAR {id} : DOC rouvert, {(parasite ? "même texte suivi" : $"{original?.Length}/{archive?.Length} paragraphes dans le même ordre")}");
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr fenetre);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr fenetre, IntPtr dc);
    [System.Runtime.InteropServices.DllImport("gdi32.dll")] private static extern int GetDeviceCaps(IntPtr dc, int mesure);

    /// <summary>L'image d'une zone de texte reprend la taille que son modèle déclare, quel que soit l'écran du passage ; une autre image et la zone gardent la leur.</summary>
    private static void TaillesDImage()
    {
        static string Image(long l, long h) => $"<w:drawing><wp:extent cx=\"{l}\" cy=\"{h}\"/><pic:pic><a:ext cx=\"{l}\" cy=\"{h}\"/></pic:pic></w:drawing>";
        static string Zone(string interieur) => $"<w:drawing><wp:extent cx=\"3138805\" cy=\"857250\"/><wps:wsp>{interieur}</wps:wsp></w:drawing>";
        var html = Convert.ToBase64String(Encoding.Latin1.GetBytes("<html><img src=\"logo.gif\" width=329 height=90></html>"));
        var fusion = Encoding.ASCII.GetBytes($"Content-Location: a\r\nContent-Type: text/html; charset=\"windows-1252\"\r\n\r\n{html}\r\n\r\n--fin--\r\n");
        string Rendu(string xml)
        {
            using var flux = new MemoryStream();
            using (var zip = new System.IO.Compression.ZipArchive(flux, System.IO.Compression.ZipArchiveMode.Create, leaveOpen: true))
            using (var e = zip.CreateEntry("word/header3.xml").Open()) e.Write(Encoding.UTF8.GetBytes(xml));
            using var rendu = new System.IO.Compression.ZipArchive(new MemoryStream(WordProtege.TaillesDeclarees(fusion, flux.ToArray())));
            using var lecture = new StreamReader(rendu.GetEntry("word/header3.xml")!.Open());
            return lecture.ReadToEnd();
        }
        Exiger(Rendu(Zone(Image(3138805, 857250))) == Zone(Image(3133725, 857250)), "LRAR : un logo élargi par un écran à 192 points par pouce reprend ses 329 × 90 pixels, sa zone de texte garde sa taille");
        Exiger(Rendu(Zone(Image(3133725, 857250))) == Zone(Image(3133725, 857250)), "LRAR : le même logo, rendu à 96 points par pouce, ne change pas");
        Exiger(Rendu(Image(3150000, 857250)) == Image(3150000, 857250), "LRAR : une image d'une autre taille n'est pas touchée");
    }

    /// <summary>La finesse réelle de l'écran de la session : un processus qui ne la gère pas en lit toujours 96, le rapport des largeurs la rend.</summary>
    private static int PointsParPouce()
    {
        const int Largeur = 8, PointsLogiques = 88, LargeurReelle = 118;
        var dc = GetDC(IntPtr.Zero);
        try { return GetDeviceCaps(dc, PointsLogiques) * GetDeviceCaps(dc, LargeurReelle) / Math.Max(1, GetDeviceCaps(dc, Largeur)); }
        finally { _ = ReleaseDC(IntPtr.Zero, dc); }
    }

    // Les horodatages et identifiants internes des PDF varient. Comparer les glyphes dans
    // l'ordre, leur police et leur emplacement sur chaque page, y compris les codes-barres.
    // Word arrondit la largeur d'une image au pixel de l'écran : une session à 192 points par pouce (ouverte depuis un téléphone) rend 247,15 pt là où
    // RIG v2, à 96, en rend 246,75 (24/12/2026, conv-3147). L'égalité reste exigée ; l'échec dit la finesse de la session.
    private static void ComparerPdfLrar(int id, byte[] temoin, byte[] produit)
    {
        using var a = PdfDocument.Open(temoin);
        using var b = PdfDocument.Open(produit);
        Exiger(a.NumberOfPages > 0 && a.NumberOfPages == b.NumberOfPages,
            $"LRAR {id} : {a.NumberOfPages} pages V2, {b.NumberOfPages} V3");
        for (int i = 1; i <= Math.Min(a.NumberOfPages, b.NumberOfPages); i++)
        {
            var x = a.GetPage(i);
            var y = b.GetPage(i);
            // L'imprimé : Word ne garde pas l'espace qui suivait le code devenu image (trois blancs de fin de ligne) ; rien d'imprimé n'est écarté.
            var lettresA = x.Letters.Where(l => id == LettrePremium || !string.IsNullOrWhiteSpace(l.Value)).ToArray();
            var lettresB = y.Letters.Where(l => id == LettrePremium || !string.IsNullOrWhiteSpace(l.Value)).ToArray();
            var texte = lettresA.Length > 0 && lettresA.Select(l => l.Value).SequenceEqual(lettresB.Select(l => l.Value));
            // Le témoin de l'imprimé est réenregistré par Word, le document V3 par Aspose : au plus un dixième de point d'arrondi.
            bool MemePlace(UglyToad.PdfPig.Core.PdfPoint p, UglyToad.PdfPig.Core.PdfPoint q)
                => id != LettrePremium ? Math.Abs(p.X - q.X) < 0.15 && Math.Abs(p.Y - q.Y) < 0.15 : p.Equals(q);
            var positions = lettresA.Zip(lettresB).Count(p => MemePlace(p.First.Location, p.Second.Location)
                && p.First.FontSize == p.Second.FontSize && p.First.FontName == p.Second.FontName);
            var geometrie = x.Width == y.Width && x.Height == y.Height && lettresA.Length == lettresB.Length
                && positions == lettresA.Length;
            Exiger(texte && geometrie, $"LRAR {id} : page {i}, {lettresA.Length}/{lettresB.Length} glyphes, texte={texte}, positions et polices={geometrie}");
            var images = x.GetImages().ToArray();
            var recues = y.GetImages().ToArray();
            Exiger(images.Length == recues.Length && (id != LettrePremium || images.Length > 0)
                && images.Zip(recues).All(p => p.First.BoundingBox.Equals(p.Second.BoundingBox)
                    && p.First.RawBytes.SequenceEqual(p.Second.RawBytes)),
                $"LRAR {id} : {images.Length}/{recues.Length} images, contenu et emplacement" + string.Concat(images.Zip(recues)
                    .Where(p => !p.First.BoundingBox.Equals(p.Second.BoundingBox) || !p.First.RawBytes.SequenceEqual(p.Second.RawBytes))
                    .Select(p => $" ; {p.First.WidthInSamples}×{p.First.HeightInSamples} {p.First.RawBytes.Length} o {p.First.BoundingBox} dans RIG v2, "
                        + $"{p.Second.WidthInSamples}×{p.Second.HeightInSamples} {p.Second.RawBytes.Length} o {p.Second.BoundingBox} dans la V3 (session à {PointsParPouce()} points par pouce, RIG v2 : 96)")));
            var horsPage = y.Letters.Where(l => l.Location.X < 0 || l.Location.X > y.Width
                || l.Location.Y < 0 || l.Location.Y > y.Height).ToArray();
            // L'imprimé : police, débordements et lecture du code jugés par LectureImprimeAsync.
            if (id == LettrePremium)
                Exiger(horsPage.All(l => string.IsNullOrWhiteSpace(l.Value)), "LRAR : texte de la lettre dans la page");
            if (!texte || !geometrie)
            {
                var ecarts = lettresA.Zip(lettresB).Select(p => (X: p.Second.Location.X - p.First.Location.X, Y: p.Second.Location.Y - p.First.Location.Y)).ToArray();
                if (ecarts.Length > 0)
                    Console.WriteLine($"LRAR {id} : écarts de place, en points : x {ecarts.Min(e => e.X):0.0} à {ecarts.Max(e => e.X):0.0}, y {ecarts.Min(e => e.Y):0.0} à {ecarts.Max(e => e.Y):0.0}");
                Console.WriteLine($"LRAR : {positions} positions et polices identiques sur {lettresA.Length}.");
                foreach (var page in new[] { x, y })
                    Console.WriteLine("LRAR par police : " + string.Join(" / ", page.Letters.GroupBy(l => l.FontName).Select(g => $"{g.Key}×{g.Count()}")));
            }
        }
    }

    private static async Task PlierAsync(SqlConnection v3, MoteurModelesHtml.Edition e, byte[] docV2,
        Func<SqlConnection, MoteurModelesHtml.Edition, Task> comparerChamps, byte[]? factureTemoin = null)
    {
        await using var simulation = await BaseJetable.CreerAsync("LrarPlieuse");
        await using var cn = new SqlConnection(simulation.Connexion);
        await cn.OpenAsync();
        if (cn.DataSource != v3.DataSource || cn.Database == v3.Database)
            throw new InvalidOperationException("La simulation exige une copie V3 distincte sur le même serveur local.");
        var baseV3 = new SqlCommandBuilder().QuoteIdentifier(v3.Database);
        async Task Sql(string sql, params SqlParameter[] p)
        {
            await using var cmd = new SqlCommand(sql, cn);
            cmd.Parameters.AddRange(p);
            await cmd.ExecuteNonQueryAsync();
        }
        async Task<int> Nombre(string sql)
        {
            await using var cmd = new SqlCommand(sql, cn);
            return Convert.ToInt32(await cmd.ExecuteScalarAsync());
        }

        // La GED ne reçoit que les ressources de fusion de la V3, sans courrier ni XML.
        // Rejouer le greffe 3801 du 20 mars dans la seule simulation. INFO_GREFFE de
        // RIG_DEV est depuis passé à 9995, dont le type et l'adresse sont différents.
        await Sql("CREATE SCHEMA v2");
        await Sql("CREATE SCHEMA soc");
        await Sql("CREATE SCHEMA rec");
        await Sql("CREATE SCHEMA fac");   // les clients et leurs adresses (FAC-005, lot 23 du plan-ed72ac5b)
        await Sql("CREATE SCHEMA rcs");   // le registre : personnes, adresses, dossiers (RCS-003 a RCS-005, lots 17 et 18 du plan-ed72ac5b)
        await Sql(await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "../../../../../Base/migrations/REC-018_pli-ordonnance.sql")));
        await Sql("CREATE SCHEMA commun");
        await Sql("CREATE SCHEMA ref");
        await Sql("CREATE SCHEMA edi");   // les versions des modeles ecrites dans la V3 (EDI-075), que la fabrication du courrier cherche d'abord
        await Sql("CREATE SCHEMA pcol");   // les audiences et les appels (PCOL-001, lot 6 du plan-ed72ac5b), lus par le flux judiciaire
        // Le greffe de la base : ref.InformationGreffe (REF-001, rempli par l'import du domaine des referentiels), recopie pour etre change.
        await Sql($"""
            SELECT TOP (0) * INTO edi.Edition FROM {baseV3}.edi.Edition;
            SELECT * INTO ref.InformationGreffe FROM {baseV3}.ref.InformationGreffe;
            UPDATE ref.InformationGreffe SET CodeGreffe=@greffe;
            SELECT * INTO v2.GED_RIG FROM {baseV3}.v2.GED_RIG
            WHERE GDRG_NUM_DOCUMENT IN (
                SELECT MQTT_NUM_DOCUMENT FROM {baseV3}.v2.MAQUETTE WHERE MQTT_CODE_MAQUETTE=@modele
                UNION SELECT ELMFS_NUM_DOCUMENT FROM {baseV3}.v2.ELEMENT_FUSION);
            SELECT * INTO edi.FileImpression FROM {baseV3}.edi.FileImpression;
            SELECT TOP (0) * INTO edi.Impression FROM {baseV3}.edi.Impression;
            ALTER TABLE edi.Impression ADD DEFAULT N'I' FOR Etat;   -- fix-ok: SELECT INTO ne recopie pas les valeurs par defaut d'EDI-040
            SELECT TOP (0) * INTO edi.LettreRecommandee FROM {baseV3}.edi.LettreRecommandee;
            ALTER TABLE edi.LettreRecommandee ADD DEFAULT 1 FOR EstAvecAccuse, DEFAULT 0 FOR EstCitation;   -- fix-ok: SELECT INTO ne recopie pas les valeurs par defaut d'EDI-024
            SELECT TOP (0) * INTO commun.RIG_PARAMETRE FROM {baseV3}.commun.RIG_PARAMETRE;
            DECLARE @sql nvarchar(max)='';
            SELECT @sql += 'ALTER TABLE edi.Edition ADD DEFAULT '+d.definition+' FOR '+QUOTENAME(c.name)+';'   -- SELECT INTO ne recopie pas les valeurs par defaut
            FROM {baseV3}.sys.default_constraints d JOIN {baseV3}.sys.columns c ON c.object_id=d.parent_object_id AND c.column_id=d.parent_column_id
            WHERE d.parent_object_id=OBJECT_ID(@db+'.edi.Edition');
            SELECT @sql += 'CREATE SYNONYM '+QUOTENAME(s.name)+'.'+QUOTENAME(t.name)+' FOR '+QUOTENAME(@db)+'.'+QUOTENAME(s.name)+'.'+QUOTENAME(t.name)+';'
            FROM {baseV3}.sys.objects t JOIN {baseV3}.sys.schemas s ON s.schema_id=t.schema_id
            WHERE t.type IN ('U','V') AND ((s.name='v2' AND t.name <> 'GED_RIG')
               OR (s.name='ref' AND t.name <> 'InformationGreffe')
               OR s.name='pcol'
               OR (s.name='soc' AND t.name IN ('Compte','Reglage','ParametreGreffe'))
               OR (s.name='edi' AND t.name NOT IN ('Edition','LettreRecommandee','FileImpression','Impression'))
               OR s.name IN ('fac','rcs'));   -- ses vues aussi : rcs.InscritMoral, que l'edition lit (lot 26)
            -- L'extraction résout aussi les références par nom de table. Une seule
            -- validation pour toutes ces relations, sans recopier les documents.
            SET XACT_ABORT ON;
            BEGIN TRANSACTION;
            EXEC sp_executesql @sql;
            COMMIT;
            """, new SqlParameter("@db", v3.Database), new SqlParameter("@modele", Notification), new SqlParameter("@greffe", "3801"));
        var ressources = await Nombre("SELECT COUNT(*) FROM v2.GED_RIG");
        await Sql(SchemaPlieuse.Tables);
        await Sql("INSERT commun.RIG_PARAMETRE(PARAM_NOM,PARAM_CODE_GREFFE,PARAM_VALEUR_BOOL) VALUES ('MODE_ENVOI_LRAR_ACTIF',NULL,1),('MODE_ENVOI_LRAR_ACTIF','3801',0)");
        await using var original = new SqlCommand("""
            SELECT e.EntiteDestinataire,e.ValeurDestinataire,e.Numeros,d.NumeroDemande,
                   e.TypePapier,e.EstRectoVerso,e.TypeDocument
            FROM edi.Edition e JOIN rcs.Demande d ON d.Id=e.IdDemande
            WHERE e.Id=@id AND d.CodeFonction='ORDOSIGN' AND e.ModeEnvoi & 64=64 AND e.NomFile='AMIJUD'
            """, v3);
        original.Parameters.AddWithValue("@id", e.Id);
        await using var r = await original.ExecuteReaderAsync();
        if (!await r.ReadAsync()) throw new InvalidDataException("Notification ORDOSIGN Premium absente.");
        var edition = new EditionsEvenementV2.Edition
        {
            Lot = "AMIJUD", Impression = true, TypeGeneration = MoteurModelesHtml.TypeGeneration,
            Cible = new() { Code = r[0].ToString()!, Valeur = r[1].ToString()!, Libelle = e.Designation, Adresse = e.BlocAdresse },
            Parametres = new()
            {
                ["CODE_MAQUETTE"] = e.Maquette, ["CODE_PROCESSUS"] = e.Processus, ["CODE_ENTITE_SOURCE"] = e.EntiteSource,
                ["VALEUR_ENTITE_SOURCE"] = e.IdSource, ["MODE_ENVOI"] = e.Parametres["MODE_ENVOI"], ["LIBELLE_DOCUMENT"] = e.Libelle,
                ["TYPE_PAPIER"] = r[4].ToString()!, ["RECTO_VERSO"] = r[5] is true ? "1" : "0", ["TYPE_DOCUMENT"] = r[6].ToString()!
            }
        };
        var numeros = r[2].ToString()!;
        var demande = r[3].ToString()!;
        await r.CloseAsync();
        async Task<int> Deposer(bool reedition, bool essai = false)
        {
            await using var tx = (SqlTransaction)await cn.BeginTransactionAsync();
            var geste = new GesteEnCours(cn, tx, new GesteEcran(TypeGeste.Agir, [], new Dictionary<string, string>())
                { Nom = reedition ? EcrivainOrdonnancesASigner.Reediter : EcrivainOrdonnancesASigner.Signer },
                new(1, "test", "test", false, false, false), e.Creation, new());
            var lettres = new List<EditionsEvenementV2.Edition> { edition.Copie() };
            await EcrivainOrdonnancesASigner.ReglerLrarAsync(geste, lettres, default);
            var id = (await EcrivainOrdonnancesASigner.DeposerEditionsAsync(geste, e.IdDemande!.Value, demande, numeros, lettres, null, default)).Single();
            if (essai)
            {
                await using var mode = new SqlCommand("SELECT ModeEnvoi FROM edi.Edition WHERE Id=@id", cn, tx);
                mode.Parameters.AddWithValue("@id", id);
                Exiger(await mode.ExecuteScalarAsync() is DBNull, "LRAR : désactivation du greffe prioritaire sur le réglage commun");
                await tx.RollbackAsync();
            }
            else await tx.CommitAsync();
            return id;
        }
        await Deposer(false, essai: true);
        await Sql("UPDATE commun.RIG_PARAMETRE SET PARAM_VALEUR_BOOL=1 WHERE PARAM_CODE_GREFFE='3801'");
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            [EnvoiLrar.CleBase] = simulation.Connexion, [EnvoiLrar.CleGreffe] = "3801"
        }).Build();
        var envoi = new EnvoiLrar(config, new RigV3.Serveur.BaseRig(cn.ConnectionString), NullLogger<EnvoiLrar>.Instance);
        if (factureTemoin != null)
        {
            await PliCompletAsync(cn, simulation.Connexion, envoi, e, edition, demande, numeros, docV2, factureTemoin);
            return;
        }
        var id = await Deposer(false);
        await comparerChamps(cn, await MoteurModelesHtml.EditionAsync(cn, id, default)
            ?? throw new InvalidDataException("Notification déposée illisible."));
        var passage = e.Creation.AddMonths(1);
        await Sql("UPDATE edi.Edition SET BlocAdresse=NULL");
        var ko = await envoi.PasserAsync(passage, default);
        Exiger(ko is { Recus: 0, Attente.Count: 1 } && await Nombre("""
            SELECT COUNT(*) FROM edi.Edition WHERE Etat='C' AND NumeroDocument IS NULL
              AND NOT EXISTS (SELECT 1 FROM dbo.IMP_ENVELOPPE)
            """) == 1 && await Nombre("SELECT COUNT(*) FROM v2.GED_RIG") == ressources,
            "LRAR : demande enregistrée, adresse absente signalée, aucune archive ni remise");
        await Sql("UPDATE edi.Edition SET BlocAdresse=@a", new SqlParameter("@a", e.BlocAdresse));
        // Provoquer la panne après les deux écritures en GED, au dernier changement
        // d'état. Ni un succès apparent ni une archive orpheline ne doivent survivre.
        await Sql("""
            CREATE TRIGGER edi.RefusPassageP ON edi.Edition AFTER UPDATE AS
            IF EXISTS (SELECT 1 FROM inserted WHERE Etat='P')
                THROW 51004,'Passage en P interrompu par le test',1;
            """);
        var refus = false;
        var lu = "";
        try { lu = "aucune erreur : " + string.Join(" ; ", (await envoi.PasserAsync(e.Creation, default)).Attente); }
        catch (SqlException ex) { refus = ex.Number == 51004; lu = ex.Message; }
        Exiger(refus && await Nombre("""
            SELECT COUNT(*) FROM edi.Edition WHERE Etat='C' AND NumeroDocument IS NULL
              AND NOT EXISTS (SELECT 1 FROM edi.Impression) AND NOT EXISTS (SELECT 1 FROM dbo.IMP_ENVELOPPE)
            """) == 1 && await Nombre("SELECT COUNT(*) FROM v2.GED_RIG") == ressources,
            $"LRAR : échec après archivage remonté, demande en C, aucune archive ni groupe orphelin{(refus ? "" : $" ({lu})")}");
        await Sql("DROP TRIGGER edi.RefusPassageP");
        // La validation du témoin suit la création de 1 013 secondes. Au premier
        // passage le DOC et son PDF sont durables, le délai de remise court encore.
        var reprise = await envoi.PasserAsync(e.Creation, default);
        Exiger(reprise is { Recus: 0, Attente.Count: 0 }, "LRAR : reprise automatique avant l'heure de remise");
        await using var lecture = new SqlConnection(simulation.Connexion);
        await lecture.OpenAsync();
        await using var archive = new SqlCommand("""
            SELECT g.GDRG_FICHIER,g.GDRG_NOM_FICHIER,g.GDRG_FICHIER_PDF,e.BlocAdresse
            FROM edi.Edition e JOIN v2.GED_RIG g ON e.NumeroDocument=g.GDRG_NUM_DOCUMENT
            JOIN edi.Impression p ON p.NumeroGroupe=e.NumeroGroupe JOIN edi.FileImpression f ON f.Id=p.IdFileImpression
            WHERE e.Id=@id AND e.Etat='P' AND f.Nom='AMIJUD'
              AND g.GDRG_DATE_FICHIER_PDF>g.GDRG_DATE_ARCHIVAGE AND g.GDRG_EXTENSION='doc'
            """, lecture);
        archive.Parameters.AddWithValue("@id", id);
        await using var a = await archive.ExecuteReaderAsync();
        if (!await a.ReadAsync()) throw new InvalidDataException("LRAR : aucune archive en phase P.");
        var rouvert = FichierGed.Extraire((byte[])a[0], a.GetString(1), out var motif) ?? throw new InvalidDataException(motif);
        var pdf = (byte[])a[2];
        Exiger(a.GetString(3) == e.BlocAdresse && !await a.ReadAsync(), "LRAR : une archive rouverte sur une autre connexion, adresse exacte");
        await a.CloseAsync();
        ComparerDocLrar(e.Id, docV2, rouvert);
        ComparerPdfLrar(e.Id, await CourrierLrar.PdfAsync(docV2, default), pdf);
        ComparerPdfLrar(e.Id, pdf, await CourrierLrar.PdfAsync(rouvert, default));
        // fix-ok: en conservant AMIJUD, la réédition en C compte parmi les
        // pièces attendues et empêche le départ de l'original déjà prêt.
        var avant = await Deposer(true);
        var resultats = await Task.WhenAll(envoi.PasserAsync(passage, default), envoi.PasserAsync(passage, default));
        var copie = await Deposer(true);
        var relance = await envoi.PasserAsync(passage, default);
        Exiger(await Nombre($"""
            SELECT COUNT(*) FROM edi.Edition
            WHERE Id IN ({avant},{copie}) AND NomFile IS NULL AND NumeroRecommande IS NULL
            """) == 2, "LRAR : rééditions avant et après remise sans lot ni numéro");
        Exiger(resultats.Sum(x => x.Recus) == 1 && resultats.All(x => x.Attente.Count == 0)
            && relance is { Recus: 0, Attente.Count: 0 } && await Nombre($"SELECT COUNT(*) FROM edi.Edition WHERE Id={copie} AND ModeEnvoi & 64=0") == 1,
            "LRAR : deux passages concurrents, réédition et relance, une seule remise");
        await using var remise = new SqlCommand("""
            SELECT COUNT(*) FROM dbo.IMP_FICHIER f JOIN dbo.IMP_ENVELOPPE p ON p.IENV_ID_IMP_ENVELOPPE=f.IFIC_ID_IMP_ENVELOPPE
            JOIN edi.LettreRecommandee l ON l.IdEnveloppe=p.IENV_ID_IMP_ENVELOPPE
            JOIN edi.Edition e ON e.NumeroRecommande=l.Numero AND e.Id=f.IFIC_FICHIER_ID
            WHERE e.Id=@id AND e.Etat='E' AND l.TypeLettre='CIPREMIUM_LRAR'
              AND l.Numero=@numero AND f.IFIC_FICHIER_PDF=@pdf AND p.IENV_BLOC_ADRESSE=@adresse
              AND (SELECT COUNT(*) FROM dbo.IMP_ENVELOPPE)=1 AND (SELECT COUNT(*) FROM dbo.IMP_FICHIER)=1 AND (SELECT COUNT(*) FROM v2.GED_RIG)=@total
            """, cn);
        remise.Parameters.AddWithValue("@id", id);
        remise.Parameters.AddWithValue("@total", ressources + 1);
        remise.Parameters.AddWithValue("@numero", $"EDT{id:D10}");
        remise.Parameters.AddWithValue("@pdf", pdf);
        remise.Parameters.AddWithValue("@adresse", $"{id}#|3801#|{e.Designation.TrimEnd()}|{e.BlocAdresse.TrimEnd()}");
        Exiger((int)(await remise.ExecuteScalarAsync())! == 1, "LRAR : lettre seule, phase E, un pli EDT, un PDF identique, adresse et référence liées");
    }
}
