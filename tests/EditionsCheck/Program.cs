using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Socle.Editions;
using UglyToad.PdfPig;

// LES EDITIONS DE RIG v2 FABRIQUEES PAR LA V3 (lot 4 du plan-72560f4a, 19/12/2026 ; docs/reconstruction/couverture-v2/editions.md).
// Pour chaque edition, sur la MEME affaire :
//   - la V3 fabrique le PDF depuis SA base (la copie de dev du poste : %LOCALAPPDATA%\RigV3\donnees-dev.json, base V3, lue en lecture seule) ;
//   - le document que RIG v2 a produit est relu dans la GED de RIG_DEV (SQL-DEV\DEV, lecture seule : GED_RIG par DMNED_NUM_DOCUMENT_EDITION,
//     archive ZIP decompressee ; un PDF lu mot a mot avec ses positions, un Word .doc par son texte) ;
//   - le banc compare CHAMP PAR CHAMP (les valeurs que l'edition imprime, lues au meme endroit dans les deux documents), puis MOT A MOT (le
//     multi-ensemble des mots des deux documents : un mot de trop ou de moins, de l'un ou de l'autre cote, est un ecart nomme).
// Les PDF de la V3 sont ecrits dans %TEMP%\EditionsCheck\<instant>-<processus> pour les regarder.
// Puis le CIRCUIT DU DOCUMENT (Production.cs, lot 5 du plan-e7d4ca9f) : une facture, un Kbis et une minute produits par la V3 sont ranges en GED, lies a
// leur demande comme RIG v2, et relus par « Visualiser » sans refabrication, sur une copie ecrivable de la base V3 (RIGV3_SQL).
// Il lui faut le SQL Server Docker et la copie de dev completee des affaires de reference (Outils\Repetition\DonneesDev.cs, EditionsDeReference ;
// « .\donnees-dev.ps1 -Completer »), et l'acces en lecture a RIG_DEV. Sans eux : rouge, avec la raison. 0 = vert.

// fix-ok: causes mesurees le 19/12/2026 -- les debits nuls du releve sont ecrits en blanc dans le .doc (couleur 16777215) : le texte V2 est le
// texte VISIBLE lu par Word ; la regex des lignes du releve consommait le « ¶ » de la ligne suivante (une ligne sur deux) : lookahead ; le
// destinataire d'un avis est un parametre de son edition, lu sur l'edition V2.
internal static partial class Programme
{
    private static readonly List<string> Echecs = [];
    private static int _controles, _sectionsJouees;

    /// <summary>Les deux connexions que toutes les sections partagent (base V3, RIG_DEV).</summary>
    private static SqlConnection[] Connexions = [];

    private static void Exiger(bool ok, string quoi)
    {
        _controles++;
        Console.WriteLine((ok ? "OK   " : "ECHEC") + " : " + quoi);
        if (!ok) Echecs.Add(quoi);
    }

    private static async Task<int> Main()
    {
        Console.OutputEncoding = Encoding.UTF8;
        if (!ExtracteursLrar()) return 1;
        if (Argument("--pages=")?.Split('=', 2)[1] is { } gardees) return PagesGardees(gardees, Path.Combine(Path.GetTempPath(), "EditionsCheck", $"pages-{Environment.ProcessId}"));
        var dev = DonneesDev.Lire();
        if (dev is null)
        {
            Console.WriteLine("ECHEC : copie de dev absente (RIGV3_DONNEES_DEV ou %LOCALAPPDATA%\\RigV3\\donnees-dev.json).");
            return 1;
        }
        // Un dossier par passage : un Word d'automatisation reste ouvert d'un passage coupe (ou un passage voisin) tient ses fichiers, et le passage
        // suivant mourait sur « being used by another process » (mesure le 21/12/2026 : aspose-4427164-v3.docx, trois WINWORD /Automation des 20 et
        // 21/12 encore vivants).
        var sortie = Path.Combine(Path.GetTempPath(), "EditionsCheck", $"{DateTime.Now:yyyyMMdd-HHmmss}-{Environment.ProcessId}");
        Directory.CreateDirectory(sortie);
        await using var v3 = new SqlConnection(dev.Connexion);
        await using var v2 = new SqlConnection(Rigdev);
        try
        {
            await v3.OpenAsync();
            await v2.OpenAsync();
            Connexions = [v3, v2];
        }
        catch (SqlException e)
        {
            Console.WriteLine($"ECHEC : base injoignable ({e.Message})");
            return 1;
        }
        Console.WriteLine($"Base V3 : {dev.Serveur} / {dev.BaseV3} (greffe {dev.Greffe}) ; documents V2 : RIG_DEV (SQL-DEV\\DEV), lecture seule.");
        if (Argument("--tirage-commande") is not null) return await TirageCommandeAsync(v2, sortie);
        if (Argument("--modele-commande=") is not null) return await ModelesCommandeAsync(v3, v2, sortie);
        if (SerieModelesHtml) return await SerieAsync(v3, v2, sortie);
        if (ArgumentDonnees is not null) return await DonneesDesModelesAsync(v3, v2, sortie);
        if (ArgumentTirage is not null) return await TirageAsync(v3, v2, sortie);
        if (ArgumentFlux is not null) return await MontrerFluxAsync(v3, v2);
        if (ArgumentChamps is not null) return await ChampsMalEcritsAsync(v3, v2);
        if (SeulementCandidats) return await CandidatsPourLaCopieAsync(v2);
        if (SeulementDocumentsWord) return await SeulementDocumentsWordAsync(v3, v2, sortie);
        if (SerieProcessus) return await SerieProcessusAsync(v3, v2, sortie);
        if (SeulementCommandes) { await CommandesAsync(v3, v2, sortie); return Bilan(); }
        if (Argument("--liste-depots-pc") is not null) { await ListeDepotsPcAsync(v2, sortie); return Bilan(); }
        if (Argument("--registre-pc") is not null) { await RegistrePcAsync(v2, sortie); return Bilan(); }
        if (Argument("--creances-contestees") is not null) { await CreancesContesteesAsync(v3, v2, sortie); return Bilan(); }
        if (Argument("--actes-numerises") is not null) { await ActesNumerisesAsync(v2); return Bilan(); }
        if (Argument("--siege-etranger") is not null) { await BordereauSiegeEtrangerAsync(v3, v2); return Bilan(); }
        // Les factures seules (lot 35 du plan-9ec7f16d) : le banc entier dure plus de quarante minutes.
        if (Argument("--factures") is not null) { await FacturesAsync(v3, v2, sortie); return Bilan(); }
        if (SeulementRequisitions) { await RequisitionsAsync(v3, v2, sortie); return Bilan(); }
        if (SeulementReclamations) { await ReclamationsAsync(v3, v2, sortie); return Bilan(); }
        if (Argument("--kbis-de=")?.Split('=', 2)[1].Split(';') is [var numero, var fichier, var greffe]) { await KbisDeAsync(v3, numero, fichier, greffe, sortie); return Bilan(); }
        if (SeulementKbis) { await KbisAsync(v3, v2, sortie); return Echecs.Count == 0 ? 0 : 1; }
        if (SeulementInscriptions) { await InscriptionsAsync(v3, v2, sortie); return Bilan(); }
        if (Environment.GetCommandLineArgs().Contains("--minutes-redaction")) { await MinutesRedactionAsync(v3, v2, sortie); return Bilan(); }
        if (Argument("--a-la-demande") is not null) { await ALaDemandeAsync(v3, v2, sortie); return Bilan(); }
        if (Environment.GetCommandLineArgs().Contains("--copie-conforme")) { CopieConforme(); return Bilan(); }
        if (Argument("--etats-endettement") is not null) { await EtatsEndettementAsync(v3, v2, sortie); return Bilan(); }
        if (Argument("--minutes-tirees=")?.Split('=', 2)[1] is { } typesReda) { await TirageRedaAsync(v3, v2, typesReda, sortie); return Bilan(); }
        if (Argument("--lettres-envoi") is not null) { await LettresEnvoiAsync(v3, v2, sortie); return Bilan(); }
        if (SeulementProduction) { await ProductionAsync(dev, v2, sortie); return Bilan(); }
        await Section("courrier LRAR", () => CourrierLrarAsync(v3, v2));
        if (Environment.GetCommandLineArgs().Contains("--lrar") || SeulementImprimeLrar) return Echecs.Count == 0 ? 0 : 1;

        await Section("fusion Word", () => { ZonesRepetees(); RetraitDesTableaux(); return Task.CompletedTask; });
        await Section("copie conforme", () => { CopieConforme(); return Task.CompletedTask; });
        await Section("avis d'admission", () => AvisAdmissionAsync(v3, v2, sortie));
        await Section("bordereau LRAR", () => BordereauLrarAsync(v3, v2, dev.Greffe, sortie));
        await Section("releve de compte PC", () => ReleveComptePcAsync(v3, v2, sortie));
        await Section("modeles RIG .html", () => ModelesHtmlAsync(v3, v2, sortie));
        await Section("factures", () => FacturesAsync(v3, v2, sortie));
        await Section("documents Word", () => DocumentsWordAsync(v3, v2, sortie));
        await Section("lettres d'envoi", () => LettresEnvoiAsync(v3, v2, sortie));
        await Section("modeles par processus", () => ModelesHtmlProcessusAsync(v3, v2, sortie));
        await Section("reclamations lot 1", () => ReclamationsAsync(v3, v2, sortie));
        await Section("editions a la demande", () => ALaDemandeAsync(v3, v2, sortie));
        await Section("inscriptions et endettement", () => InscriptionsAsync(v3, v2, sortie));
        await Section("registre et statistiques d'endettement", () => EtatsEndettementAsync(v3, v2, sortie));
        await Section("Kbis", () => KbisAsync(v3, v2, sortie));
        await Section("documents de commande", () => CommandesAsync(v3, v2, sortie));
        await Section("documents de requisition", () => RequisitionsAsync(v3, v2, sortie));
        await Section("bordereau au siege etranger", () => BordereauSiegeEtrangerAsync(v3, v2));
        await Section("actes numerises", () => ActesNumerisesAsync(v2));
        await Section("liste des contestations de creances", () => CreancesContesteesAsync(v3, v2, sortie));
        await Section("liste des depots PC", () => ListeDepotsPcAsync(v2, sortie));
        await Section("circuit du document", () => ProductionAsync(dev, v2, sortie));
        if (_sectionsJouees == 0) Exiger(false, "« --section » ne nomme aucune section du banc");
        return Bilan();
    }

    /// <summary>
    /// Une section qui lève (une donnée de la copie de dev absente : « LRAR 4435276 : extraction impossible ») est un ÉCHEC nommé, et les
    /// suivantes se jouent. Avant (lot 26 du plan-78e3a1ea, 21/12/2026), l'exception arrêtait le banc dès la première section (code
    /// -532462766, aucune ligne ECHEC) et cachait les autres. Le banc reste rouge : rien n'est desserré.
    /// « --section=factures,Kbis » : ces seules sections. Le passage entier dépasse deux heures ; par sections, chacune laisse sa trace et son code.
    /// </summary>
    private static async Task Section(string nom, Func<Task> section)
    {
        if (Argument("--section=")?.Split('=', 2)[1].Split(',') is { } choisies && !choisies.Contains(nom, StringComparer.OrdinalIgnoreCase)) return;
        _sectionsJouees++;
        try
        {
            // Une connexion que le serveur a coupée pendant la section d'avant se rouvre : sa coupure reste un ÉCHEC, les suivantes se jouent
            // (25/12/2026 : une seule lecture au-delà du délai, huit sections rouges sur « connexion fermée »).
            foreach (var cn in Connexions.Where(c => c.State != System.Data.ConnectionState.Open))
            {
                await cn.CloseAsync();
                await cn.OpenAsync();
            }
            await section();
        }
        catch (Exception e)
        {
            var lieu = e.StackTrace?.Split('\n').Select(l => l.Trim()).Where(l => l.Contains(" in ", StringComparison.Ordinal)).Take(4) is { } pile
                ? string.Join(" < ", pile) : "";
            Exiger(false, $"section « {nom} » interrompue : {e.GetType().Name} : {e.Message} {lieu}".Trim());
        }
    }

    /// <summary>Le circuit du document seul (Production.cs) : « --production ».</summary>
    private static bool SeulementProduction => Environment.GetCommandLineArgs().Any(a => a.Equals("--production", StringComparison.OrdinalIgnoreCase));

    private static int Bilan()
    {
        Console.WriteLine();
        Console.WriteLine(Echecs.Count == 0 ? $"VERT : {_controles} controles, 0 echec." : $"ROUGE : {Echecs.Count} echec(s) sur {_controles} controles.");
        return Echecs.Count == 0 ? 0 : 1;
    }

    // RIG_DEV est un serveur partagé : une lecture de référence y dépasse parfois les 30 s par défaut (24/12/2026, la même lecture rend aussitôt une
    // fois seule), et la section entière était perdue. La base V3, elle, garde 30 s : une requête de l'application qui les dépasse reste un ÉCHEC.
    private const string Rigdev = "Server=SQL-DEV\\DEV;Database=RIG_DEV;Integrated Security=True;TrustServerCertificate=True;ApplicationIntent=ReadOnly;Connect Timeout=20;Command Timeout=180";

    // ------------------------------------------------------------------------------------------------------------- 1. AVIS D'ADMISSION

    /// <summary>La demande d'admission de reference : « Admissions de 2 créances pour La SEM TRANSPORTS GUILLERMIN RAYMOND » (PC 2023RJ0279,
    /// RIG_DEV, 20/03/2026) : 6 avis ETCREA_Avis_3801 (2 creances AGS × creancier, liquidateur, second liquidateur), chacun un PDF en GED.</summary>
    private const int DemandeAvis = 7024783;

    private static async Task AvisAdmissionAsync(SqlConnection v3, SqlConnection v2, string sortie)
    {
        Console.WriteLine();
        Console.WriteLine($"=== Avis d'admission de créance ({AvisAdmissionCreance.Maquette}), demande {DemandeAvis}");
        // Le destinataire et son adresse sont les PARAMETRES de l'edition (Destinataire, AdrDesti : EditionCreances.cs:863-867) : lus sur
        // l'edition V2, comme la V3 les lit sur l'edition qu'elle pose (MaquettesV3). Tout le reste de l'avis vient de la base V3.
        var editions = new List<(int Id, string Source, DateTime Le, string Document, string Pc, string Designation, string Bloc)>();
        await using (var cmd = new SqlCommand("""
            SELECT de.DMNED_ID_DMNED, ISNULL(de.DMNED_LIBELLE_SOURCE, ''), de.DMNED_DATE_CREATION, CONVERT(varchar(64), de.DMNED_NUM_DOCUMENT_EDITION),
                   ISNULL(d.DMND_LES_NUMEROS, ''), ISNULL(de.DMNED_DESIGNATION_DESTINATAIRE, ''),
                   ISNULL(CONVERT(varchar(5000), de.DMNED_BLOC_ADRESSE_DESTINATAIRE), '')
            FROM dbo.DEMANDE_EDITION AS de JOIN dbo.DEMANDE AS d ON d.DMND_ID_DMND = de.DMNED_ID_DMND
            WHERE de.DMNED_ID_DMND = @d AND de.DMNED_CODE_MAQUETTE LIKE 'ETCREA[_]Avis%' AND de.DMNED_NUM_DOCUMENT_EDITION IS NOT NULL
            ORDER BY de.DMNED_ID_DMNED
            """, v2))
        {
            cmd.Parameters.AddWithValue("@d", DemandeAvis);
            await using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync())
                editions.Add((r.GetInt32(0), r.GetString(1).Trim(), r.GetDateTime(2), r.GetString(3).Trim(), r.GetString(4).Trim(), r.GetString(5).Trim(), r.GetString(6)));
        }
        Exiger(editions.Count == 6, $"RIG_DEV porte les 6 avis produits de la demande {DemandeAvis} ({editions.Count})");

        foreach (var (id, source, le, document, numPc, designation, bloc) in editions)
        {
            // La creance : « AGS (1/2) » = la 1re des creances de ce creancier envoyees avec cette admission (CRNPC_DATE_ENVOI, a la minute de
            // l'edition), dans l'ordre de la PC (TexteOrdre, CreanceToEdit.cs:53-60).
            var m = Regex.Match(source, @"^(.*?)(?: \((\d+)/(\d+)\))?$");
            var creancier = m.Groups[1].Value.Trim();
            var rang = m.Groups[2].Success ? int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture) : 1;
            var creances = new List<int>();
            await using (var cmd = new SqlCommand("""
                SELECT c.Id FROM pcol.CreanceNommee AS c
                JOIN pcol.ProcedureCollective AS p ON p.Id = c.IdProcedure AND p.NumeroProcedure = @pc
                WHERE UPPER(c.Denomination) = UPPER(@nom) AND c.EnvoyeeLe BETWEEN DATEADD(MINUTE, -5, @le) AND @le
                ORDER BY c.Ordre
                """, v3))
            {
                cmd.Parameters.AddWithValue("@pc", numPc);
                cmd.Parameters.AddWithValue("@nom", creancier);
                cmd.Parameters.AddWithValue("@le", le);
                await using var r = await cmd.ExecuteReaderAsync();
                while (await r.ReadAsync()) creances.Add(r.GetInt32(0));
            }
            if (creances.Count < rang)
            {
                Exiger(false, $"edition {id} « {source} » : la creance n'est pas dans la base V3 ({creances.Count} creance(s) de {creancier} envoyee(s) a l'admission ; completer la copie de dev : .\\donnees-dev.ps1 -Completer)");
                continue;
            }
            var destinataire = new AvisAdmissionCreance.Destinataire(designation, Lignes(bloc));
            var pdfV3 = await AvisAdmissionCreance.PdfAsync(v3, creances[rang - 1], destinataire, $"Avis {source}", DateTime.Now, CancellationToken.None);
            if (pdfV3 is null) { Exiger(false, $"edition {id} : la V3 ne fabrique pas l'avis de la creance {creances[rang - 1]}"); continue; }
            await File.WriteAllBytesAsync(Path.Combine(sortie, $"avis-{id}-v3.pdf"), pdfV3);
            var docV2 = await DocumentV2Async(v2, document);
            if (docV2 is null || !docV2.AsSpan().StartsWith("%PDF"u8)) { Exiger(false, $"edition {id} : le document V2 {document} n'est pas un PDF lisible"); continue; }
            await File.WriteAllBytesAsync(Path.Combine(sortie, $"avis-{id}-v2.pdf"), docV2);

            var motsV2 = MotsPdf(docV2);
            var motsV3 = MotsPdf(pdfV3);
            var prefixe = $"avis {id} « {source} » à {designation}, créance {creances[rang - 1]}";
            ComparerChamps(prefixe, ChampsAvis(motsV2), ChampsAvis(motsV3));
            ComparerMots(prefixe, motsV2.Select(w => w.Texte), motsV3.Select(w => w.Texte));

            // « Visualiser » dans la V3 : un avis pose par CreancesPcV2.AvisAsync (FUSION_CRYSTAL, NOMRPT, REQUETE sur la creance, Destinataire,
            // AdrDesti) rend ce meme document par MaquettesV3, et non plus le tableau generique d'ApercuEtatV2.
            var liste = new System.Xml.Linq.XElement("PARAMETRES",
                new System.Xml.Linq.XAttribute("TitreEtat", $"Avis {source}"), new System.Xml.Linq.XAttribute("Destinataire", designation),
                new System.Xml.Linq.XAttribute("AdrDesti", string.Join("\r\n", Lignes(bloc))),
                new System.Xml.Linq.XAttribute("NOMRPT", AvisAdmissionCreance.Maquette),
                new System.Xml.Linq.XAttribute("REQUETE", $"SELECT c.*, cr.* FROM CREANCE_PC AS c JOIN CREANCIER_PC AS cr ON cr.CREPC_ID_CREPC = c.CRNPC_ID_CREPC WHERE c.CRNPC_ID_CRNPC = {creances[rang - 1]}")).ToString();
            var vue = await MaquettesV3.DocumentAsync(v3, liste, DateTime.Now, CancellationToken.None);
            Exiger(vue is { Type: "application/pdf", Contenu: { } octets } && MotsPdf(octets).Select(w => w.Texte).SequenceEqual(motsV3.Select(w => w.Texte)),
                $"{prefixe} : « Visualiser » de l'avis posé par la V3 rend ce document ({vue?.Nom ?? "rien"})");
        }
    }

    /// <summary>Les champs qu'un avis imprime, lus a leur place (lignes de meme ligne de base, grille des montants par colonne).</summary>
    private static List<(string Champ, string Valeur)> ChampsAvis(List<Mot> mots)
    {
        var lignes = LignesDe(mots);
        var champs = new List<(string, string)>();
        var expediteur = lignes.FindIndex(l => l.Texte.StartsWith("Expéditeur", StringComparison.Ordinal));
        champs.Add(("Expéditeur", expediteur < 0 ? "(absent)" : string.Join(" | ", lignes.Skip(expediteur + 1).TakeWhile(l => l.Y - lignes[expediteur].Y < 45).Select(l => l.Texte))));
        // Les lignes du destinataire : a droite (x >= 300), entre le haut des references et la ligne de la date.
        var date = lignes.FirstOrDefault(l => Regex.IsMatch(l.Texte, @"^\S+, le \d{2}/\d{2}/\d{4}$"));
        champs.Add(("Lieu et date", date?.Texte ?? "(absent)"));
        var nosRef = mots.FirstOrDefault(w => w.X < 300 && w.Texte == "Nos");
        champs.Add(("Destinataire", nosRef is null || date is null ? "(absent)"
            : string.Join(" | ", LignesDe([.. mots.Where(w => w.X >= 300 && w.Y > nosRef.Y - 12 && w.Y < date.Y - 5)]).Select(l => l.Texte))));
        // Les references, a gauche (x < 300) : leur ligne de base croise celle du destinataire, a droite.
        string AGauche(string debut) => mots.FirstOrDefault(w => w.X < 300 && w.Texte == debut.Split(' ')[0]) is { } m0
            ? string.Join(" ", mots.Where(w => w.X < 300 && Math.Abs(w.Y - m0.Y) < 3).OrderBy(w => w.X).Select(w => w.Texte)) is var t && t.StartsWith(debut, StringComparison.Ordinal)
                ? t[debut.Length..].Trim() : "(absent)"
            : "(absent)";
        champs.Add(("Nos réf", AGauche("Nos réf :")));
        champs.Add(("Vos réf", AGauche("Vos réf :")));
        var corps = string.Join(" ", lignes.Select(l => l.Texte));
        string Groupe(string motif) => Regex.Match(corps, motif) is { Success: true } x ? x.Groups[1].Value : "(absent)";
        champs.Add(("Mandataire", Groupe(@"Je vous informe que (.+?) a établi")));
        champs.Add(("Procédure", Groupe(@"procédure collective de (.+?)\. Vous trouverez")));
        champs.Add(("Créancier", Groupe(@"l'intéressé\(e\) (.+?) soit :")));
        // La grille : chaque montant sous l'intitule de colonne le plus proche, sur la ligne de son rang.
        var entetes = new[] { "échu", "échoir", "provisionnel" }.Select(e => mots.FirstOrDefault(w => w.Texte == e)).ToArray();
        foreach (var rangLib in new[] { "chirographaire", "privilégié", "super-privilégié", "Rejeté" })
        {
            var etiquette = mots.FirstOrDefault(w => w.Texte == rangLib);
            if (etiquette is null || entetes.Any(e => e is null)) { champs.Add(($"Montants {rangLib}", "(absent)")); continue; }
            var valeurs = mots.Where(w => Math.Abs(w.Y - etiquette.Y) < 3 && w.X > etiquette.X + 40 && w.X < 370).OrderBy(w => w.X).ToList();
            var cellules = new string[entetes.Length];
            foreach (var groupe in Regrouper(valeurs))
            {
                var centre = (groupe[0].X + groupe[^1].X) / 2;
                var colonne = Enumerable.Range(0, entetes.Length).MinBy(i => Math.Abs(entetes[i]!.X - centre));
                cellules[colonne] = string.Join(" ", groupe.Select(w => w.Texte));
            }
            champs.Add(($"Montants {rangLib} (échu | à échoir | provisionnel)", string.Join(" | ", cellules.Select(c => c ?? "—"))));
            if (rangLib == "privilégié")
                champs.Add(("Nature", string.Join(" ", mots.Where(w => Math.Abs(w.Y - etiquette.Y) < 3 && w.X >= 370).OrderBy(w => w.X).Select(w => w.Texte)) is { Length: > 0 } n ? n : "—"));
        }
        return champs;
    }

    /// <summary>Les mots voisins (moins de 8 points entre eux) d'une meme ligne, regroupes : « 10 » et « 280,69 » forment un montant.</summary>
    private static List<List<Mot>> Regrouper(List<Mot> mots)
    {
        var groupes = new List<List<Mot>>();
        foreach (var w in mots)
            if (groupes.Count > 0 && w.X - groupes[^1][^1].Fin < 8) groupes[^1].Add(w); else groupes.Add([w]);
        return groupes;
    }

    // ------------------------------------------------------------------------------------------------------------- 2. BORDEREAU LRAR

    /// <summary>Le bordereau de reference : 37 lettres recommandees du lot LRAR_MIGNEMI, RIG_DEV, 24/03/2026, 3 pages (Word .doc en GED).</summary>
    private const int BordereauReference = 4431521;

    private static async Task BordereauLrarAsync(SqlConnection v3, SqlConnection v2, string greffe, string sortie)
    {
        Console.WriteLine();
        Console.WriteLine($"=== Bordereau des lettres recommandées avec AR ({BordereauLrar.Maquette}), édition {BordereauReference}");
        string? groupe = null, document = null;
        var le = DateTime.MinValue;
        await using (var cmd = new SqlCommand("""
            SELECT DMNED_NUM_GROUPE, CONVERT(varchar(64), DMNED_NUM_DOCUMENT_EDITION), DMNED_DATE_CREATION FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMNED = @id
            """, v2))
        {
            cmd.Parameters.AddWithValue("@id", BordereauReference);
            await using var r = await cmd.ExecuteReaderAsync();
            if (await r.ReadAsync()) (groupe, document, le) = (r.GetString(0).Trim(), r.GetString(1).Trim(), r.GetDateTime(2));
        }
        if (groupe is null || document is null) { Exiger(false, $"RIG_DEV ne porte plus le bordereau {BordereauReference}"); return; }
        var docV2 = await DocumentV2Async(v2, document);
        var paragraphesV2 = docV2 is null ? null : ParagraphesVisibles(docV2, sortie);
        if (paragraphesV2 is null) { Exiger(false, $"le document V2 {document} n'est pas un Word lisible par le Word du poste"); return; }
        var texteV2 = string.Join("\r", paragraphesV2);

        // Le greffe de l'adresse : celui d'INFO_GREFFE.CODE_GREFFE le 24/03/2026. RIG_DEV (et la copie de dev) le portent depuis a 9995, un code
        // d'essai sans adresse (GreffeEditions.CodeGreffeAsync) ; le document de ce jour-la porte l'adresse de la ligne 3801 de CODE_GREFFE, le
        // greffe de la copie : le banc refait le bordereau de ce jour-la.
        var pdfV3 = await BordereauLrar.PdfAsync(v3, groupe, le.Date, CancellationToken.None, codeGreffe: greffe);
        var depuisV3 = pdfV3 is not null;
        Exiger(depuisV3, $"la V3 fabrique le bordereau du groupe {groupe} depuis sa base"
                         + (depuisV3 ? "" : " -- aucune lettre du groupe dans la base V3 : completer la copie de dev (.\\donnees-dev.ps1 -Completer)"));
        if (pdfV3 is null)
        {
            // La MISE EN PAGE seule, sans la base V3 : les memes lettres lues dans RIG_DEV, rendues par BordereauLrar.Pdf avec l'expediteur de la
            // base V3. Ce n'est pas l'edition « depuis la base V3 » (le controle ci-dessus reste rouge) : c'est la preuve que le document a les
            // memes champs et les memes mots que celui de RIG v2, en attendant les lettres dans la copie.
            var plis = new List<BordereauLrar.Pli>();
            await using (var cmd = new SqlCommand("""
                SELECT de.DMNED_ID_DMNED, l.LRARI_NUM_LRAR, ISNULL(de.DMNED_DESIGNATION_DESTINATAIRE, ''), ISNULL(CONVERT(varchar(5000), de.DMNED_BLOC_ADRESSE_DESTINATAIRE), '')
                FROM dbo.DEMANDE_EDITION AS de INNER JOIN dbo.LRAR_INFOS AS l ON l.LRARI_NUM_LRAR = de.DMNED_NUM_LRAR
                WHERE de.DMNED_NUM_GROUPE = @g AND de.DMNED_RESUME = 0 ORDER BY de.DMNED_ID_DMNED
                """, v2))
            {
                cmd.Parameters.AddWithValue("@g", groupe);
                await using var r = await cmd.ExecuteReaderAsync();
                while (await r.ReadAsync()) plis.Add(new BordereauLrar.Pli(r.GetInt32(0), r.GetString(1).Trim(), r.GetString(2).Trim(), r.GetString(3).Trim()));
            }
            pdfV3 = BordereauLrar.Pdf(plis, await GreffeEditions.ExpediteurLrarAsync(v3, greffe, CancellationToken.None), le.Date);
            Console.WriteLine($"       (mise en page seule : les {plis.Count} lettres du groupe lues dans RIG_DEV)");
        }
        await File.WriteAllBytesAsync(Path.Combine(sortie, $"bordereau-{BordereauReference}-v3.pdf"), pdfV3);
        var motsV3 = MotsPdf(pdfV3);
        var prefixe = $"bordereau {BordereauReference} (groupe {groupe}{(depuisV3 ? "" : ", lettres lues dans RIG_DEV")})";

        // Les plis, dans l'ordre : identifiant, destinataire, adresse, reference, niveau de garantie.
        var plisV2 = Regex.Matches(texteV2, @"(2C \d{3} \d{3} \d{4} \d)\r([^\r]*)\r([^\r]*)\r(\d+)\r(R\d)")
            .Select(x => (Id: x.Groups[1].Value, Dest: Norme(x.Groups[2].Value), Adr: Norme(x.Groups[3].Value), Ref: x.Groups[4].Value, Ng: x.Groups[5].Value)).ToList();
        var lignesV3 = LignesDe(motsV3);
        var plisV3 = new List<(string Id, string Dest, string Adr, string Ref, string Ng)>();
        for (var i = 0; i < lignesV3.Count; i++)
        {
            var ligne = lignesV3[i];
            var debut = ligne.Mots.Take(5).Select(w => w.Texte).ToArray();
            if (debut.Length < 5 || !Regex.IsMatch(string.Join(" ", debut), @"^2C \d{3} \d{3} \d{4} \d$")) continue;
            var reste = ligne.Mots.Skip(5).ToList();
            var ng = reste.Count > 0 ? reste[^1].Texte : "";
            var reference = reste.Count > 1 ? reste[^2].Texte : "";
            var dest = string.Join(" ", reste.Take(Math.Max(0, reste.Count - 2)).Select(w => w.Texte));
            var adresse = i + 1 < lignesV3.Count && lignesV3[i + 1].Page == ligne.Page ? lignesV3[i + 1].Texte : "";
            plisV3.Add((string.Join(" ", debut), dest, adresse, reference, ng));
        }
        Exiger(plisV2.Count == 37, $"{prefixe} : le document V2 décrit 37 plis ({plisV2.Count})");
        Exiger(plisV3.Count == plisV2.Count, $"{prefixe} : la V3 décrit autant de plis ({plisV3.Count})");
        var ecarts = plisV2.Zip(plisV3).Where(p => p.First != p.Second).Select(p => $"V2 {p.First} / V3 {p.Second}").ToList();
        Exiger(plisV3.Count == plisV2.Count && ecarts.Count == 0,
            $"{prefixe} : chaque pli (identifiant, destinataire, adresse, référence, garantie) est le même, dans le même ordre"
            + (ecarts.Count > 0 ? " -- écarts : " + string.Join(" ; ", ecarts.Take(3)) : ""));

        // L'en-tete : expediteur, client, date, nombre de lettres.
        var champsV2 = ChampsBordereau(texteV2.Split('\r').Select(Norme).ToList());
        // Cote V3, un intitule et sa valeur, ou deux colonnes, partagent une ligne : les morceaux de ligne (mots a moins de 15 points).
        var champsV3 = ChampsBordereau([.. lignesV3.SelectMany(Morceaux)]);
        ComparerChamps(prefixe, champsV2, champsV3);
        ComparerMots(prefixe, Mots(texteV2), motsV3.Select(w => w.Texte));
    }

    /// <summary>Les champs fixes d'un bordereau : chaque valeur attendue est cherchee telle quelle parmi les lignes, la date et le nombre de pages.</summary>
    private static List<(string Champ, string Valeur)> ChampsBordereau(List<string> lignes)
    {
        string Present(string motif) => lignes.Select(l => Regex.Match(l, motif)).FirstOrDefault(x => x.Success) is { } x ? x.Value : "(absent)";
        return
        [
            ("Raison sociale de l'expéditeur", Present(@"GREFFE DU TRIBUNAL DE COMMERCE\b.*")),
            ("Adresse de l'expéditeur", Present(@"\bPlace Firmin Gautier.*|\bPL Firmin.*")),
            ("Code postal", Present(@"\b38019$")),
            ("Ville", Present(@"GRENOBLE Cedex 1$")),
            ("Site de dépôt", Present(@"SASSENAGE CTC$")),
            ("N° Coclico / compte de suivi", string.Join(" ", lignes.Where(l => Regex.IsMatch(l, @"(^| )(00632639|401136)$")).Select(l => l.Split(' ')[^1]).Distinct().Order())),
            ("Date", Present(@"\b\d{2}/\d{2}/\d{4}$")),
            ("Pages", string.Join(" ", lignes.Select(l => Regex.Match(l, @"Page\s+(\d+) / (\d+)")).Where(x => x.Success).Select(x => x.Groups[1].Value + "/" + x.Groups[2].Value).Distinct())),
        ];
    }

    // ------------------------------------------------------------------------------------------------------------- 3. RELEVE DE COMPTE PC

    /// <summary>Le releve de reference : compte PC 23RJ0576 (KERIA, client 518009), releve partiel du payeur 2 (TPG) arrete au 16/10/2026, avec
    /// la lettre au payeur (AVEC_LETTRE 2), produit par l'Expresso le 16/10/2026 (RIG_DEV, Word .doc en GED, 2 pages).</summary>
    private const int ReleveReference = 4438116;

    private static async Task ReleveComptePcAsync(SqlConnection v3, SqlConnection v2, string sortie)
    {
        Console.WriteLine();
        Console.WriteLine($"=== Relevé de compte PC ({ReleveComptePc.Maquette}), édition {ReleveReference}");
        string? parametres = null, document = null;
        var le = DateTime.MinValue;
        await using (var cmd = new SqlCommand("""
            SELECT CONVERT(nvarchar(max), DMNED_PARAMETRE_GENERATION), CONVERT(varchar(64), DMNED_NUM_DOCUMENT_EDITION), DMNED_DATE_CREATION
            FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMNED = @id
            """, v2))
        {
            cmd.Parameters.AddWithValue("@id", ReleveReference);
            await using var r = await cmd.ExecuteReaderAsync();
            if (await r.ReadAsync()) (parametres, document, le) = (r.GetString(0), r.GetString(1).Trim(), r.GetDateTime(2));
        }
        if (parametres is null || document is null) { Exiger(false, $"RIG_DEV ne porte plus le relevé {ReleveReference}"); return; }
        // La demande, lue dans les parametres de l'edition V2 : le client, le titre, le payeur et la lettre de sa requete (« PYEUR_ID_PYEUR = n »,
        // « SELECT 'n' AS AVEC_LETTRE », « '1' AS PARTIEL », arrete « <= 'aaaammjj' »).
        var racine = System.Xml.Linq.XElement.Parse(parametres);
        var sql = (string?)racine.Attribute("SQL") ?? "";
        int Entier(string motif) => int.Parse(Regex.Match(sql, motif).Groups[1].Value, CultureInfo.InvariantCulture);
        var demande = new ReleveComptePc.Demande(int.Parse((string)racine.Attribute("ID_CLIENT")!, CultureInfo.InvariantCulture),
            Entier(@"Y\.PYEUR_ID_PYEUR = (\d+)"), Regex.IsMatch(sql, @"'1' AS PARTIEL"),
            DateTime.ParseExact(Regex.Match(sql, @"<= '(\d{8})'").Groups[1].Value, "yyyyMMdd", CultureInfo.InvariantCulture),
            Regex.Match(sql, @"SELECT '(\d)' AS AVEC_LETTRE").Groups[1].Value, ((string?)racine.Attribute("TitreEtat") ?? "").Trim());
        var docV2 = await DocumentV2Async(v2, document);
        var paragraphesV2 = docV2 is null ? null : ParagraphesVisibles(docV2, sortie);
        if (paragraphesV2 is null) { Exiger(false, $"le document V2 {document} n'est pas un Word lisible par le Word du poste"); return; }

        var pdfV3 = await ReleveComptePc.PdfAsync(v3, demande, CancellationToken.None);
        if (pdfV3 is null) { Exiger(false, $"la V3 ne fabrique pas le relevé du client {demande.Client} : absent de sa base (completer la copie de dev)"); return; }
        await File.WriteAllBytesAsync(Path.Combine(sortie, $"releve-{ReleveReference}-v3.pdf"), pdfV3);
        var motsV3 = MotsPdf(pdfV3);
        var prefixe = $"relevé {ReleveReference} (client {demande.Client}, payeur {demande.Payeur}, arrêté au {demande.Arrete:dd/MM/yyyy})";

        // Les champs : chaque objet de la maquette est un paragraphe du .doc ; dans le PDF de la V3, un morceau de ligne (les mots separes de
        // moins de 15 points). Les deux deviennent un texte « ¶ objet ¶ objet ¶ ».
        var texteV2 = " ¶ " + string.Join(" ¶ ", paragraphesV2) + " ¶ ";
        var texteV3 = " ¶ " + string.Join(" ¶ ", LignesDe(motsV3).SelectMany(Morceaux)) + " ¶ ";
        string Champ(string texte, string motif) => Regex.Match(texte, motif) is { Success: true } x ? Norme(x.Groups[1].Value) : "(absent)";
        (string Champ, string Motif)[] champs =
        [
            ("Ville et date de la lettre", @"¶ ([^¶]*, le \d{1,2} \S+ \d{4}) ¶"),
            ("Compte", @"¶ Compte : ([^¶]+?) ¶"),
            ("Objet", @"¶ Objet : (Relevé de compte arrêté au [^¶]+?) ¶"),
            ("Solde annoncé par la lettre", @"¶ A cette date, ce compte est ([^¶]+?) ¶"),
            ("Solde du relevé", @"¶ Ce compte est ([^¶]+?) ¶"),
            ("Coupon : client", @"¶ Client : ([^¶]+?) ¶"),
            ("Coupon : à payer", @"¶ A payer : ([^¶]+?) ¶"),
            ("Compte du relevé", @"¶ Relevé du compte (PC [^¶]+?) ¶"),
            ("Titre", @"¶ (Relevé partiel[^¶]*|Relevé de compte PC) ¶"),
            ("Date du relevé", @"¶ ((?:lundi|mardi|mercredi|jeudi|vendredi|samedi|dimanche) \d{1,2} \S+ \d{4}) ¶"),
        ];
        ComparerChamps(prefixe, [.. champs.Select(c => (c.Champ, Champ(texteV2, c.Motif)))], [.. champs.Select(c => (c.Champ, Champ(texteV3, c.Motif)))]);
        // Les lignes : date, libelle, affectation, montant (le .doc range le libelle avant la date ; la V3 les imprime dans l'ordre des colonnes).
        var lignesV2 = Regex.Matches(texteV2, @"¶ ([^¶]+?) ¶ (\d{2}/\d{2}/\d{2}) ¶ (\S+) ¶ (-?\d{1,3}(?: \d{3})*,\d{2})(?= ¶)")
            .Select(x => $"{x.Groups[2].Value} | {x.Groups[1].Value} | {x.Groups[3].Value} | {x.Groups[4].Value}").ToList();
        var lignesV3 = Regex.Matches(texteV3, @"¶ (\d{2}/\d{2}/\d{2}) ¶ ([^¶]+?) ¶ (\S+) ¶ (-?\d{1,3}(?: \d{3})*,\d{2})(?= ¶)")
            .Select(x => $"{x.Groups[1].Value} | {x.Groups[2].Value} | {x.Groups[3].Value} | {x.Groups[4].Value}").ToList();
        Exiger(lignesV2.Count > 0 && lignesV2.SequenceEqual(lignesV3),
            $"{prefixe} : les {lignesV2.Count} lignes (date | libellé | affectation | montant) sont les mêmes, dans le même ordre"
            + (lignesV2.SequenceEqual(lignesV3) ? "" : $" -- V2 : {string.Join(" ; ", lignesV2)} -- V3 : {string.Join(" ; ", lignesV3)}"));
        ComparerMots(prefixe, paragraphesV2.SelectMany(Mots), motsV3.Select(w => w.Texte));
    }

    /// <summary>Les morceaux d'une ligne : les mots separes de moins de 15 points.</summary>
    private static IEnumerable<string> Morceaux(Ligne l)
    {
        var courant = new List<Mot>();
        foreach (var w in l.Mots)
        {
            if (courant.Count > 0 && w.X - courant[^1].Fin > 15)
            {
                yield return string.Join(" ", courant.Select(m => m.Texte));
                courant.Clear();
            }
            courant.Add(w);
        }
        if (courant.Count > 0) yield return string.Join(" ", courant.Select(m => m.Texte));
    }

    // ------------------------------------------------------------------------------------------------------------- COMPARAISONS

    private static void ComparerChamps(string prefixe, List<(string Champ, string Valeur)> v2, List<(string Champ, string Valeur)> v3)
    {
        foreach (var ((champ, attendu), (_, lu)) in v2.Zip(v3))
            Exiger(attendu == lu && !attendu.Contains("(absent)", StringComparison.Ordinal), $"{prefixe} : {champ} = « {attendu} » (V3 : « {lu} »)");
    }

    /// <summary>Le meme multi-ensemble de mots dans les deux documents.</summary>
    private static void ComparerMots(string prefixe, IEnumerable<string> v2, IEnumerable<string> v3)
    {
        var a = v2.Select(Norme).Where(m => m.Length > 0).GroupBy(m => m).ToDictionary(g => g.Key, g => g.Count());
        var b = v3.Select(Norme).Where(m => m.Length > 0).GroupBy(m => m).ToDictionary(g => g.Key, g => g.Count());
        var manquent = a.Where(p => p.Value > b.GetValueOrDefault(p.Key)).Select(p => $"{p.Key}×{p.Value - b.GetValueOrDefault(p.Key)}").ToList();
        var deTrop = b.Where(p => p.Value > a.GetValueOrDefault(p.Key)).Select(p => $"{p.Key}×{p.Value - a.GetValueOrDefault(p.Key)}").ToList();
        Exiger(manquent.Count == 0 && deTrop.Count == 0,
            $"{prefixe} : mot à mot, les deux documents portent les mêmes mots ({a.Values.Sum()} mots V2, {b.Values.Sum()} mots V3)"
            + (manquent.Count > 0 ? " -- manquent à la V3 : " + string.Join(", ", manquent.Take(20)) : "")
            + (deTrop.Count > 0 ? " -- en trop dans la V3 : " + string.Join(", ", deTrop.Take(20)) : ""));
    }

    private static string Norme(string s)
        => Regex.Replace(s.Normalize(NormalizationForm.FormC).Replace('\u00A0', ' ').Replace('\u202F', ' ').Replace('\u2019', '\''), @"\s+", " ").Trim();

    private static IEnumerable<string> Mots(string texte) => Regex.Split(texte, @"[\s\u00A0\u202F]+").Where(m => m.Length > 0);

    private static string[] Lignes(string bloc) => [.. bloc.Replace("\r\n", "|", StringComparison.Ordinal).Replace('\n', '|').Split('|').Select(l => l.Trim()).Where(l => l.Length > 0)];

    // ------------------------------------------------------------------------------------------------------------- LECTURES

    private sealed record Mot(int Page, double X, double Fin, double Y, string Texte);

    private sealed record Ligne(int Page, double Y, List<Mot> Mots)
    {
        public string Texte => string.Join(" ", Mots.Select(w => w.Texte));
    }

    /// <summary>Les mots d'un PDF : page, gauche, droite, haut (depuis le haut de la page), texte.</summary>
    private static List<Mot> MotsPdf(byte[] pdf)
    {
        using var doc = PdfDocument.Open(pdf);
        var mots = new List<Mot>();
        foreach (var page in doc.GetPages())
            foreach (var w in page.GetWords())
                mots.Add(new Mot(page.Number, w.BoundingBox.Left, w.BoundingBox.Right, page.Height - w.BoundingBox.Bottom, Norme(w.Text)));
        return mots;
    }

    /// <summary>Les lignes : les mots d'une meme page dont la ligne de base est a moins de 2,5 points, de gauche a droite.</summary>
    private static List<Ligne> LignesDe(List<Mot> mots)
    {
        var lignes = new List<Ligne>();
        foreach (var w in mots.OrderBy(w => w.Page).ThenBy(w => w.Y).ThenBy(w => w.X))
        {
            var l = lignes.LastOrDefault(x => x.Page == w.Page && Math.Abs(x.Y - w.Y) < 2.5);
            if (l is null) lignes.Add(new Ligne(w.Page, w.Y, [w])); else l.Mots.Add(w);
        }
        foreach (var l in lignes) l.Mots.Sort((p, q) => p.X.CompareTo(q.X));
        return lignes;
    }

    /// <summary>Le document V2 de la GED de RIG_DEV : GDRG_FICHIER (une archive ZIP d'un fichier) decompresse, sinon sa version PDF.</summary>
    private static async Task<byte[]?> DocumentV2Async(SqlConnection v2, string numero)
    {
        await using var cmd = new SqlCommand("SELECT GDRG_FICHIER, GDRG_FICHIER_PDF FROM dbo.GED_RIG WHERE GDRG_NUM_DOCUMENT = @n", v2);
        cmd.Parameters.AddWithValue("@n", numero);
        await using var r = await cmd.ExecuteReaderAsync();
        if (!await r.ReadAsync()) return null;
        if (!r.IsDBNull(0))
        {
            var archive = (byte[])r[0];
            if (archive is [(byte)'P', (byte)'K', ..])
            {
                using var zip = new ZipArchive(new MemoryStream(archive), ZipArchiveMode.Read);
                var entree = zip.Entries.FirstOrDefault(e => e.Length > 0);
                if (entree is null) return null;
                using var flux = entree.Open();
                using var copie = new MemoryStream();
                await flux.CopyToAsync(copie);
                return copie.ToArray();
            }
            return archive;
        }
        return r.IsDBNull(1) ? null : (byte[])r[1];
    }

    /// <summary>
    /// Le TEXTE VISIBLE d'un document Word 97-2003 (.doc) que la generation Crystal de RIG v2 produit, paragraphe par paragraphe, lu par le Word
    /// du poste (invisible, sur un fil STA, comme la conversion de l'apercu : ConversionWord) : un paragraphe ecrit en blanc ou masque n'est pas
    /// imprime et n'est pas garde (le releve de compte PC ecrit ainsi les debits nuls de ses lignes, couleur 16777215, mesure le 19/12/2026).
    /// Null si Word n'est pas installe ou ne lit pas le fichier.
    /// </summary>
    private static string[]? ParagraphesVisibles(byte[] doc, string dossier)
    {
        var fichier = Path.Combine(dossier, $"v2-{Guid.NewGuid():N}.doc");
        File.WriteAllBytes(fichier, doc);
        string[]? resultat = null;
        var fil = new Thread(() =>
        {
            dynamic? word = null;
            try
            {
                if (Type.GetTypeFromProgID("Word.Application") is not { } type) return;
                word = RigV3Desktop.Pont.WordProtege.Creer(type);
                dynamic d = RigV3Desktop.Pont.WordProtege.Ouvrir((object)word, fichier);
                var liste = new List<string>();
                foreach (dynamic p in d.Paragraphs)
                {
                    dynamic r = p.Range;
                    if ((int)r.Font.Color == 16777215 || (int)r.Font.Hidden == -1) continue;
                    var t = Regex.Replace((string)r.Text, @"[\x00-\x1F]", " ").Trim();
                    if (t.Length > 0) liste.Add(Norme(t));
                }
                d.Close(0);
                resultat = [.. liste];
            }
            catch (Exception e) when (e is System.Runtime.InteropServices.COMException or MissingMemberException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException)
            {
                Console.WriteLine($"       (Word : {e.Message})");
            }
            finally
            {
                try { word?.Quit(0); } catch (System.Runtime.InteropServices.COMException) { }
            }
        });
        fil.SetApartmentState(ApartmentState.STA);
        fil.Start();
        fil.Join();
        File.Delete(fichier);
        return resultat;
    }
}

/// <summary>La copie de dev du poste (%LOCALAPPDATA%\RigV3\donnees-dev.json, ecrit par donnees-dev.ps1), en lecture seule.</summary>
internal sealed record DonneesDev(string Serveur, string BaseV3, string Greffe, string MotDePasse)
{
    public string Connexion => new SqlConnectionStringBuilder($"Server={Serveur};Database={BaseV3};User ID=sa;Password={MotDePasse};TrustServerCertificate=True")
    { ConnectTimeout = 15, ApplicationIntent = ApplicationIntent.ReadOnly }.ConnectionString;

    public static DonneesDev? Lire()
    {
        var fichier = Environment.GetEnvironmentVariable("RIGV3_DONNEES_DEV") is { Length: > 0 } copie
            ? copie : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RigV3", "donnees-dev.json");
        if (!File.Exists(fichier)) return null;
        using var d = JsonDocument.Parse(File.ReadAllText(fichier));
        string T(string cle) => d.RootElement.GetProperty(cle).GetString()!;
        var mdp = Environment.GetEnvironmentVariable("RIGV3_SQL_MDP") is { Length: > 0 } m ? m : "RigV3_dev_2026!";
        return new DonneesDev(T("serveur"), T("baseV3"), T("greffe"), mdp);
    }
}
