using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text;
using RigV3.Contrats.EcransGeneres;
using RigV3Desktop.Pont;

// L'APERCU DU VRAI DOCUMENT D'UNE EDITION (Pont/ApercuEditionPlan.cs, plan-5f5dda2c lot 5) : la page entiere de la vue Enveloppes
// montre le document produit d'une edition. Le pont le lit sur le serveur (RoutesEcransGeneres.DocumentEdition) et le rend en pages :
// un PDF ou une image tels quels, un document Word converti en PDF par Word ; sinon le MOTIF du serveur (pas encore produit, pas dans la
// GED), ou le sien. Le serveur est simule (ses reponses sont celles d'EditionsV2.DocumentAsync, au mot pres) ; la conversion aussi, puis
// le VRAI Word du poste convertit un petit RTF, s'il est installe.
// « OUVRIR » (lot 7) : le document ecrit sur le poste sous l'extension de son contenu, puis confie au logiciel que Windows lui associe --
// un PDF au lecteur PDF, un .doc a Word -- et le message dit lequel, ou pourquoi rien ne s'ouvre. L'ouverture est simulee (aucune fenetre
// ne s'ouvre sur l'ecran de l'agent) ; le nom du logiciel est lu pour de vrai dans les associations de Windows.

internal static class Programme
{
    private const string Greffe = "3801";
    private static readonly byte[] Pdf = Encoding.ASCII.GetBytes("%PDF-1.7\n% facture\n");
    private static readonly byte[] DocOle = [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1, 0, 0, 0x42, 0x41, 0x4E, 0x43];
    private static readonly byte[] PdfConverti = Encoding.ASCII.GetBytes("%PDF-1.7\n% converti\n");
    /// <summary>Les motifs d'EditionsV2.DocumentAsync, au mot pres.</summary>
    private const string PasProduit = "Le document n'est pas encore produit : le service d'édition de RIG v2 le produira (l'édition est « à générer »).";
    private const string PasEnGed = "Le document 8687741 n'est pas dans la GED du greffe (GED_RIG).";
    /// <summary>Une minute REDA que le serveur envoie a assembler (MinutesAudience.DocumentAsync) : jugement et gabarits en RTF sans tableau.</summary>
    private static readonly byte[] RtfSansTableau = Encoding.ASCII.GetBytes("{\\rtf1\\ansi Jugement du banc\\par}");
    private static readonly byte[] PaquetSansTableau = new PaquetMinuteReda(1, "minute-banc.doc", RtfSansTableau, RtfSansTableau, RtfSansTableau,
        "NUM_ROLE - NUM_MINUTE/%PAGE%", [], null, null, "2026B00001", [4, 1, 3]).EnJson();
    /// <summary>Une minute que Word assemble (le cas normal, conv-2904) : un en-tete a tableau de deux lignes (la 2e a deux cellules), comme
    /// « $edi_Entete_Minute.doc », un jugement sans tableau de tete (Word le cree) et une fin.</summary>
    private const string MarqueJugement = "Jugement du banc ApercuEditionCheck";
    private static readonly byte[] PaquetValide = new PaquetMinuteReda(2, "$doc_2_2.doc",
        Encoding.ASCII.GetBytes($"{{\\rtf1\\ansi\\deff0{{\\fonttbl{{\\f0 Arial;}}}}\\f0 {MarqueJugement}\\par}}"),
        Encoding.ASCII.GetBytes("{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0 Arial;}}\\trowd\\cellx9000\\pard\\intbl\\f0 TRIBUNAL DE COMMERCE\\cell\\row" +
                                "\\trowd\\cellx3000\\cellx9000\\pard\\intbl\\f0 GREFFE\\cell\\pard\\intbl\\f0 DU 24 MARS 2026\\cell\\row\\pard\\par}"),
        Encoding.ASCII.GetBytes("{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0 Arial;}}\\f0 Le greffier\\par}"),
        "2026B00002 - 2608300099/%PAGE%", [], null, null, "2026B00002", [4, 1, 3]).EnJson();
    /// <summary>Des paquets bien formes mais INCOMPLETS (un serveur d'une autre version) : vide, tableau de tete a deux mesures au lieu de trois,
    /// section sans lignes. Mesure avant la correction (20/12/2026) : le 1er faisait ecrire un jugement null (ArgumentNullException), le 2e
    /// plantait dans le fil de Word (ArgumentOutOfRangeException), aucune des deux entrees de « Visualiser » ne les rattrapait ; le 3e passait
    /// pour un document (un jugement qui porte la balise de cette section l'aurait fait planter sur une reference nulle).</summary>
    private static readonly Dictionary<string, byte[]> PaquetsIncomplets = new()
    {
        ["24"] = "{}"u8.ToArray(),
        ["25"] = (PaquetMinuteReda.DepuisJson(PaquetValide)! with { TableauDeTeteCm = [4, 1] }).EnJson(),
        ["26"] = (PaquetMinuteReda.DepuisJson(PaquetValide)! with { Sections = [new SectionMinuteReda("ENTETE_EDITION", 1, 0, null!)] }).EnJson(),
        ["27"] = AvecAnnexes(null!),
        ["28"] = AvecAnnexes([null!]),
    };

    private static byte[] AvecAnnexes(IReadOnlyList<byte[]> pieces, string police = "Arial") =>
        (PaquetMinuteReda.DepuisJson(PaquetValide)! with { Annexes = new(pieces, "ROLE - MIN/", 50, 40, police, 12) }).EnJson();

    private static int Main() => Jouer().GetAwaiter().GetResult();

    private static async Task<int> Jouer()
    {
        var echecs = new List<string>();
        void Exiger(bool ok, string quoi)
        {
            Console.WriteLine((ok ? "OK   " : "ECHEC") + " : " + quoi);
            if (!ok) echecs.Add(quoi);
        }

        var serveur = new FauxServeur();
        var client = new ClientServeur(new Uri("http://faux-serveur/"), serveur);
        var convertis = new List<string>();
        Task<byte[]> Convertir(byte[] contenu, string extension, CancellationToken _)
        {
            convertis.Add(extension);
            return contenu.SequenceEqual(DocOle) ? Task.FromResult(PdfConverti) : throw new ErreurApercu("Word refuse ce document.");
        }
        Task<DocumentFiche> Apercu(int id) => EcranGenere.ApercuEditionAsync(client, Greffe, id, Convertir);

        // 1. Un PDF produit (la facture de 2022B00004 sur la copie de RIG_DEV) part TEL QUEL, en une page (le fichier entier, que la
        // visionneuse pagine) ; Word n'y est pour rien.
        var facture = await Apercu(4435498);
        Exiger(facture is { Type: "application/pdf", Pages: [var page], Motif: null } && page.SequenceEqual(Pdf) && convertis.Count == 0,
            $"un PDF produit part tel quel ({facture.Type}, {facture.Pages.Length} page(s), {facture.Motif}) ; aucune conversion ({convertis.Count})");
        Exiger(serveur.Lectures is ["GET /ecrans-generes/3801/editions/4435498/document"],
            $"il est lu par la route du document d'une edition ({string.Join(" | ", serveur.Lectures)})");

        // 2. Une image produite, de meme.
        var image = await Apercu(12);
        Exiger(image is { Type: "image/png", Pages: [[0x89, ..]], Motif: null }, $"une image part telle quelle ({image.Type})");

        // 3. Un Word .doc (sans type : aucune visionneuse ne l'ouvre) passe par la conversion, sous son format, et revient en PDF.
        var lettre = await Apercu(4435497);
        Exiger(lettre is { Type: "application/pdf", Pages: [var converti], Motif: null } && converti.SequenceEqual(PdfConverti) && convertis is [".doc"],
            $"un .doc est converti en PDF ({lettre.Type}, conversions : {string.Join(", ", convertis)})");
        // Son format se reconnait aussi a ses octets quand son nom n'en dit rien (« maquette » sans extension) ; un RTF de meme.
        Exiger(ConversionWord.Extension("maquette", DocOle) == ".doc" && ConversionWord.Extension("x", Encoding.ASCII.GetBytes("{\\rtf1 a}")) == ".rtf"
               && ConversionWord.Extension("lettre.RTF", [1]) == ".rtf" && ConversionWord.Extension("tableau.xlsx", [0x50, 0x4B]) is null,
            "le format Word se lit a l'extension, a defaut aux premiers octets (OLE, RTF) ; un classeur n'en est pas un");

        // 4. LES MOTIFS. Une edition en phase C n'a pas de document : le motif du serveur, mot pour mot, a la place des pages.
        var cree = await Apercu(4451274);
        Exiger(cree is { Pages: [], Motif: PasProduit }, $"sans document produit : « {cree.Motif} »");
        var horsGed = await Apercu(13);
        Exiger(horsGed is { Pages: [], Motif: PasEnGed }, $"un document absent de la GED : « {horsGed.Motif} »");
        var inconnue = await Apercu(999);
        Exiger(inconnue is { Pages: [], Motif: "Aucune édition ne porte l'identifiant 999 dans la base du greffe 3801." },
            $"une edition inconnue (404) : le motif du serveur ({inconnue.Motif})");
        var classeur = await Apercu(15);
        Exiger(classeur is { Pages: [] } && classeur.Motif!.StartsWith("« tableau.xlsx » n'a pas d'aperçu", StringComparison.Ordinal) && convertis.Count == 1,
            $"un format que Word n'ouvre pas n'y est pas envoye ({classeur.Motif})");
        var refuse = await Apercu(16);
        Exiger(refuse is { Pages: [], Motif: "Word refuse ce document." } && convertis is [".doc", ".rtf"],
            $"une conversion refusee dit pourquoi ({refuse.Motif})");

        // 5. UNE MINUTE REDA QUE RIG v2 N'A PAS PRODUITE (lot 4 du plan-e9308773) : le serveur envoie son paquet (PaquetMinuteReda), le pont le
        // fait assembler par le Word du poste (AssemblageMinuteReda, ApercuEditionPlan.LireDocumentAsync) avant tout apercu. Un paquet illisible :
        // son motif ; un gabarit d'en-tete sans tableau : le refus de RIG v2, mot pour mot, par le VRAI Word du poste (sans Word : son absence).
        // Aucun des deux ne part a la conversion. L'assemblage complet, compare a RIG v2 : tests\EditionsCheck\Minutes.cs.
        var illisible = await Apercu(21);
        Exiger(illisible is { Pages: [], Motif: "La minute reçue du serveur est illisible." } && convertis.Count == 2,
            $"une minute au paquet illisible : « {illisible.Motif} », rien n'est converti ({convertis.Count})");
        var sansTableau = await Apercu(22);
        Exiger(sansTableau is { Pages: [] } && sansTableau.Motif is AssemblageMinuteReda.SansTableauEntete or AssemblageMinuteReda.SansWord && convertis.Count == 2,
            $"une minute dont l'en-tête n'a pas de tableau : le Word du poste refuse avec le message de RIG v2 (« {sansTableau.Motif} »)");
        // Un paquet bien forme mais incomplet : le meme motif que l'illisible, jamais une exception, et rien n'est converti.
        foreach (var id in PaquetsIncomplets.Keys)
        {
            string resultat;
            try { resultat = await Apercu(int.Parse(id)) is { Pages: [], Motif: var m } ? m ?? "(sans motif)" : "(des pages)"; }
            catch (Exception e) { resultat = $"plantage {e.GetType().Name} : {e.Message}"; }
            Exiger(resultat == AssemblageMinuteReda.Illisible && convertis.Count == 2, $"l'aperçu d'une minute au paquet incomplet ({id}) : « {resultat} »");
        }
        var sansBase = await EcranGenere.ApercuEditionAsync(null, Greffe, 4435498, Convertir);
        var sansGreffe = await EcranGenere.ApercuEditionAsync(client, " ", 4435498, Convertir);
        Exiger(sansBase is { Pages: [] } && sansBase.Motif!.StartsWith("RIG n'est pas branché", StringComparison.Ordinal) && sansGreffe.Motif == sansBase.Motif,
            $"sans serveur ou sans greffe, rien n'est demande : « {sansBase.Motif} »");
        serveur.Muet = true;
        var muet = await Apercu(4435498);
        Exiger(muet is { Pages: [] } && muet.Motif!.StartsWith("Le serveur de RIG ne répond pas (http://faux-serveur/)", StringComparison.Ordinal),
            $"un serveur qui ne repond pas : « {muet.Motif} »");
        serveur.Muet = false;

        // 5. LE VRAI WORD du poste (comme RIG v2 ouvre Word) : un RTF devient un PDF, sans fenetre, et Word est quitte apres.
        if (Type.GetTypeFromProgID("Word.Application") is null)
            Console.WriteLine("NOTE  : Word n'est pas installe sur ce poste : la conversion reelle n'est pas jouee ici.");
        else
        {
            var avant = Process.GetProcessesByName("WINWORD").Select(p => p.Id).ToHashSet();
            var rtf = Encoding.ASCII.GetBytes($"{{\\rtf1\\ansi\\deff0{{\\fonttbl{{\\f0 Arial;}}}}\\f0\\fs28 Banc ApercuEditionCheck {Guid.NewGuid():N}\\par}}");
            serveur.Rtf = rtf;
            var chrono = Stopwatch.StartNew();
            var reel = await EcranGenere.ApercuEditionAsync(client, Greffe, 17, ConversionWord.EnPdfAsync);
            var premier = chrono.ElapsedMilliseconds;
            serveur.Piece = reel.Pages.FirstOrDefault() ?? [];
            chrono.Restart();
            var encore = await EcranGenere.ApercuEditionAsync(client, Greffe, 17, ConversionWord.EnPdfAsync);
            var second = chrono.ElapsedMilliseconds;
            Exiger(reel is { Type: "application/pdf", Pages: [var octets], Motif: null } && octets.AsSpan().StartsWith("%PDF-"u8),
                $"Word convertit un RTF en PDF ({reel.Type}, {reel.Pages.FirstOrDefault()?.Length} octets, {premier} ms ; motif : {reel.Motif})");
            Exiger(encore.Pages is [var deja] && deja.SequenceEqual(reel.Pages[0]) && second < 1000,
                $"le meme document ne repasse pas par Word ({second} ms)");
            // Word quitte en quelques instants apres Quit : on le laisse finir, dix secondes au plus.
            int[] restes = [];
            for (var essai = 0; essai < 20; essai++)
            {
                restes = [.. Process.GetProcessesByName("WINWORD").Where(p => !avant.Contains(p.Id)).Select(p => p.Id)];
                if (restes.Length == 0) break;
                await Task.Delay(500);
            }
            Exiger(restes.Length == 0, $"aucun Word laisse ouvert par la conversion ({string.Join(", ", restes)})");
        }

        // 6. « OUVRIR » : le document dans son logiciel Windows, quel que soit son type.
        var dossier = Path.Combine(Path.GetTempPath(), $"ApercuEditionCheck-{Guid.NewGuid():N}");
        var ouverts = new List<string>();
        string Ouvrir(string chemin)
        {
            ouverts.Add(chemin);
            return Path.GetExtension(chemin) switch
            {
                ".pdf" => "Lecteur PDF du banc",
                ".doc" => "Word",
                var autre => throw new ErreurApercu($"Aucun logiciel de ce poste n'ouvre les fichiers {autre} : le document n'est pas ouvert."),
            };
        }
        Task<OuvertureEdition> Ouverture(int id) => EcranGenere.OuvrirDansSonLogicielAsync(client, Greffe, id, Ouvrir, dossier);
        try
        {
            // Un PDF (la facture) n'est plus seulement montre : il part au lecteur PDF du poste, sous son nom, et le message le nomme.
            var conversions = convertis.Count;
            var pdf = await Ouverture(4435498);
            var cheminPdf = Path.Combine(dossier, "4435498-4435498_FACT_3_IMP.pdf");
            Exiger(pdf is { Logiciel: "Lecteur PDF du banc", Message: "« 4435498_FACT_3_IMP.pdf » est ouvert dans Lecteur PDF du banc." }
                   && ouverts is [var premierOuvert] && premierOuvert == cheminPdf && File.ReadAllBytes(cheminPdf).SequenceEqual(Pdf),
                $"un PDF s'ouvre dans son logiciel : « {pdf.Message} » ({string.Join(", ", ouverts)})");
            Exiger(convertis.Count == conversions, "Word ne le convertit pas : il n'y a rien a montrer de plus");
            // Un second clic, le PDF encore ouvert (le lecteur le verrouille en ecriture) : il n'est pas reecrit, il se rouvre.
            using (new FileStream(cheminPdf, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                var encore = await Ouverture(4435498);
                Exiger(encore.Logiciel == "Lecteur PDF du banc" && ouverts.Count == 2, $"rouvert pendant que son lecteur le tient : « {encore.Message} »");
            }
            // Un .doc va a Word, comme RIG v2.
            var courrier = await Ouverture(4435497);
            Exiger(courrier is { Logiciel: "Word", Message: "« 8687741_AMCLOT2_1_IMP.doc » est ouvert dans Word." }
                   && ouverts[^1] == Path.Combine(dossier, "4435497-8687741_AMCLOT2_1_IMP.doc"),
                $"un .doc s'ouvre dans Word : « {courrier.Message} »");
            // L'extension est celle du CONTENU : un PDF nomme sans extension, ou nomme « .doc », part quand meme au lecteur PDF.
            var sansExtension = await Ouverture(18);
            var malNomme = await Ouverture(19);
            Exiger(sansExtension.Logiciel == "Lecteur PDF du banc" && ouverts[^2] == Path.Combine(dossier, "18-facture.pdf")
                   && malNomme.Logiciel == "Lecteur PDF du banc" && ouverts[^1] == Path.Combine(dossier, "19-releve.pdf"),
                $"l'extension suit le contenu ({Path.GetFileName(ouverts[^2])}, {Path.GetFileName(ouverts[^1])})");

            // Les motifs : rien ne s'ouvre, et le message dit pourquoi, au mot pres.
            var avant = ouverts.Count;
            var aProduire = await Ouverture(4451274);
            Exiger(aProduire is { Logiciel: null, Message: PasProduit }, $"sans document produit : « {aProduire.Message} »");
            var inconnu = await Ouverture(20);
            Exiger(inconnu is { Logiciel: null, Message: "« donnees » n'a pas de type connu : Windows ne sait pas quel logiciel l'ouvre." },
                $"un contenu sans type connu n'est pas confie a Windows : « {inconnu.Message} »");
            var sansLogiciel = await Ouverture(15);
            Exiger(sansLogiciel is { Logiciel: null, Message: "Aucun logiciel de ce poste n'ouvre les fichiers .xlsx : le document n'est pas ouvert." }
                   && ouverts.Count == avant + 1, $"un refus de l'ouverture se dit : « {sansLogiciel.Message} »");
            var horsBase = await EcranGenere.OuvrirDansSonLogicielAsync(null, Greffe, 4435498, Ouvrir, dossier);
            Exiger(horsBase is { Logiciel: null, Message: "RIG n'est pas branché sur la base d'un greffe : aucun document à ouvrir." },
                $"sans serveur : « {horsBase.Message} »");
            serveur.Muet = true;
            var silence = await Ouverture(4435498);
            serveur.Muet = false;
            Exiger(silence is { Logiciel: null, Message: "Le serveur de RIG ne répond pas (http://faux-serveur/) : le document ne s'ouvre pas." }
                   && ouverts.Count == avant + 1, $"un serveur qui ne repond pas : « {silence.Message} »");
        }
        finally { Directory.Delete(dossier, recursive: true); }

        // 7. « VISUALISER » DU TABLEAU DES EDITIONS D'UN GESTE (EcranGenere.OuvrirEdition, web/src/ecrans/formes/TableauEditionsGeste.tsx) :
        // une minute REDA non produite y arrive en paquet, comme a l'apercu ; elle doit passer par le Word du poste, jamais partir a l'ecran
        // comme un PDF (le refus du controle final, conv-2904 : la ligne MINUTE ne montrait rien). Cas limites : paquet illisible, en-tete sans
        // tableau ; puis le cas normal (le VRAI Word assemble la minute, ecrite en .doc et confiee a Word, comme RIG v2), deux fois.
        var confies = new List<string>();
        Task<VueDocumentEdition> Visualiser(int id) => EcranGenere.OuvrirEditionAsync(client, Greffe, id, confies.Add);
        var vueIllisible = await Visualiser(21);
        Exiger(vueIllisible is { Mode: "erreur", Message: "La minute reçue du serveur est illisible.", Document: null } && confies.Count == 0,
            $"« Visualiser » d'une minute au paquet illisible : {vueIllisible.Mode}, « {vueIllisible.Message} », rien n'est ouvert ({confies.Count})");
        var vueSansTableau = await Visualiser(22);
        Exiger(vueSansTableau is { Mode: "erreur", Document: null } && vueSansTableau.Message is AssemblageMinuteReda.SansTableauEntete or AssemblageMinuteReda.SansWord
               && confies.Count == 0, $"« Visualiser » d'une minute dont l'en-tête n'a pas de tableau : {vueSansTableau.Mode}, « {vueSansTableau.Message} »");
        foreach (var id in PaquetsIncomplets.Keys)
        {
            string resultat;
            try { resultat = await Visualiser(int.Parse(id)) is { Mode: "erreur", Document: null, Message: var m } ? m : "(un document)"; }
            catch (Exception e) { resultat = $"plantage {e.GetType().Name} : {e.Message}"; }
            Exiger(resultat == AssemblageMinuteReda.Illisible && confies.Count == 0, $"« Visualiser » d'une minute au paquet incomplet ({id}) : « {resultat} »");
        }
        if (Type.GetTypeFromProgID("Word.Application") is null)
        {
            var vueSansWord = await Visualiser(23);
            Exiger(vueSansWord is { Mode: "erreur", Message: AssemblageMinuteReda.SansWord }, $"sans Word, la minute le dit : « {vueSansWord.Message} »");
        }
        else
        {
            var avantMinute = Process.GetProcessesByName("WINWORD").Select(p => p.Id).ToHashSet();
            var vueMinute = await Visualiser(23);
            var minute = confies.Count == 1 && File.Exists(confies[0]) ? File.ReadAllBytes(confies[0]) : [];
            Exiger(vueMinute is { Mode: "word", Document: null } && confies is [var cheminMinute] && Path.GetFileName(cheminMinute) == "23-$doc_2_2.doc"
                   && minute.AsSpan().StartsWith(DocOle.AsSpan(0, 8)) && ContientTexte(minute, MarqueJugement) && ContientTexte(minute, "DU 24 MARS 2026"),
                $"« Visualiser » d'une minute non produite : le Word du poste l'assemble, un Word 97 .doc confié à Word ({vueMinute.Mode}, « {vueMinute.Message} », " +
                $"{minute.Length} octets, {string.Join(", ", confies.Select(Path.GetFileName))})");
            Exiger(serveur.Lectures.Count(l => l.StartsWith("POST ", StringComparison.Ordinal) && l.Contains("/23/", StringComparison.Ordinal)) == 1,
                "la minute assemblée par Word est renvoyée au serveur, qui la range en GED (58059fb3) : un POST pour l'édition 23");
            var vueEncore = await Visualiser(23);
            var encore = confies.Count == 2 && File.Exists(confies[1]) ? File.ReadAllBytes(confies[1]) : [];
            Exiger(vueEncore.Mode == "word" && encore.Length > 0 && ContientTexte(encore, MarqueJugement),
                $"un second clic rassemble la même minute ({vueEncore.Mode}, {encore.Length} octets)");
            var apercuMinute = await EcranGenere.ApercuEditionAsync(client, Greffe, 23, ConversionWord.EnPdfAsync);
            Exiger(apercuMinute is { Type: "application/pdf", Pages: [var pdfMinute], Motif: null } && pdfMinute.AsSpan().StartsWith("%PDF-"u8),
                $"l'aperçu de la même minute : assemblée puis convertie en PDF par Word ({apercuMinute.Type}, motif : {apercuMinute.Motif})");
            var annexe = await Visualiser(29);
            var pdf = annexe.Document?.Pages.SingleOrDefault();
            Exiger(annexe is { Mode: "pdf", Document.Type: "application/pdf", Message: null } && confies.Count == 2 &&
                   pdf is not null && pdf.AsSpan().StartsWith("%PDF-"u8) && NombrePages(pdf) == 2,
                $"« Visualiser » avec pièce : jugement et pièce en PDF dans l'écran, sans ouverture externe ({annexe.Mode}, {annexe.Message})");
            var avecPiece = await AssemblageMinuteReda.DocumentAssembleAsync(new DocumentEdition("minute.doc", PaquetMinuteReda.Type, AvecAnnexes([serveur.Piece])));
            Exiger(avecPiece is { Nom: "$doc_2_2.pdf", Type: "application/pdf", Contenu: { Length: > 0 } },
                $"la minute jointe porte le nom et le type du PDF ({avecPiece.Nom}, {avecPiece.Type})");
            var abime = await Visualiser(30);
            Exiger(abime is { Mode: "erreur", Document: null } && abime.Message?.Contains("pièce numérisée n° 2") == true && confies.Count == 2,
                $"« Visualiser » refuse la pièce 2 illisible sans ouvrir la minute seule ({abime.Mode}, {abime.Message})");
            // fix-ok: avec une pièce valide et une police absente, XFont levait InvalidOperationException
            // dans PdfMinuteReda.Assembler avant la lecture des PDF. Visualiser doit rendre le motif sans ouvrir le Word seul.
            var sansPolice = await Visualiser(31);
            Exiger(sansPolice is { Mode: "erreur", Document: null } && sansPolice.Message?.Contains("police") == true && confies.Count == 2,
                "« Visualiser » indique que la police de numérotation est introuvable");
            int[] restesMinute = [];
            for (var essai = 0; essai < 20; essai++)
            {
                restesMinute = [.. Process.GetProcessesByName("WINWORD").Where(p => !avantMinute.Contains(p.Id)).Select(p => p.Id)];
                if (restesMinute.Length == 0) break;
                await Task.Delay(500);
            }
            Exiger(restesMinute.Length == 0, $"aucun Word laissé ouvert par l'assemblage des minutes ({string.Join(", ", restesMinute)})");
            foreach (var c in confies.Where(File.Exists)) File.Delete(c);
        }

        // Le nom du logiciel, lu dans les associations de Windows du poste (sans rien ouvrir) ; une extension sans logiciel est refusee
        // avant tout lancement.
        var pourPdf = LogicielWindows.Nom(".pdf");
        Console.WriteLine($"NOTE  : sur ce poste, un PDF s'ouvre dans « {pourPdf ?? "aucun logiciel"} », un .doc dans « {LogicielWindows.Nom(".doc") ?? "aucun logiciel"} ».");
        Exiger(LogicielWindows.Nom(".txt") is { Length: > 0 } && LogicielWindows.Nom(".zzz-banc-inconnu") is null,
            $"Windows nomme le logiciel d'un .txt ({LogicielWindows.Nom(".txt")}), aucun pour une extension inconnue");
        string? refusReel = null;
        try { LogicielWindows.Ouvrir(Path.Combine(Path.GetTempPath(), "banc.zzz-banc-inconnu")); }
        catch (ErreurApercu e) { refusReel = e.Message; }
        Exiger(refusReel == "Aucun logiciel de ce poste n'ouvre les fichiers .zzz-banc-inconnu : le document n'est pas ouvert.",
            $"sans logiciel associe, rien n'est lance : « {refusReel} »");

        Console.WriteLine(echecs.Count == 0 ? "ApercuEditionCheck : tout est vert." : $"ApercuEditionCheck : {echecs.Count} echec(s).");
        return echecs.Count == 0 ? 0 : 1;
    }

    private static int NombrePages(byte[] contenu)
    {
        using var flux = new MemoryStream(contenu);
        using var doc = PdfSharp.Pdf.IO.PdfReader.Open(flux, PdfSharp.Pdf.IO.PdfDocumentOpenMode.Import);
        return doc.PageCount;
    }

    /// <summary>Le texte <paramref name="texte"/> dans un document Word 97 : son texte y est range en 8 bits (cp1252) ou en UTF-16.</summary>
    private static bool ContientTexte(byte[] document, string texte)
        => document.AsSpan().IndexOf(Encoding.Latin1.GetBytes(texte)) >= 0 || document.AsSpan().IndexOf(Encoding.Unicode.GetBytes(texte)) >= 0;

    /// <summary>Le serveur de RIG tel que le pont lit le document d'une edition (EditionsV2.DocumentAsync).</summary>
    private sealed class FauxServeur : HttpMessageHandler
    {
        public List<string> Lectures { get; } = [];
        public bool Muet { get; set; }
        public byte[] Rtf { get; set; } = [];
        public byte[] Piece { get; set; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage requete, CancellationToken ct)
        {
            if (Muet) throw new HttpRequestException("connexion refusee");
            var chemin = requete.RequestUri!.AbsolutePath;
            Lectures.Add($"{requete.Method} {chemin}");
            var id = chemin.Split('/')[^2];
            // Depuis 58059fb3 (lot 5 du plan-e7d4ca9f, 21/12/2026), la minute que le Word du poste assemble est RENVOYEE au serveur, qui la range
            // dans la GED et rend le document rangé (POST RoutesEcransGeneres.DocumentEdition, ModuleEcransGeneres.cs, ProductionV3.RangerMinuteAsync).
            // Ce faux serveur répondait au POST par le paquet d'origine : le pont montrait un document vide (lot 26 du plan-78e3a1ea). Il rend
            // maintenant la minute reçue, comme le serveur la relit après l'avoir rangée.
            if (requete.Method == HttpMethod.Post)
            {
                var recue = await requete.Content!.ReadFromJsonAsync<DocumentEdition>(ct);
                return recue is { Contenu.Length: > 0 }
                    ? new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(recue) }
                    : new HttpResponseMessage(HttpStatusCode.BadRequest) { Content = JsonContent.Create(new { motif = "La minute assemblée est vide." }) };
            }
            DocumentEdition? document = id switch
            {
                "4435498" => new("4435498_FACT_3_IMP.pdf", "application/pdf", Pdf),
                "12" => new("kbis.png", "image/png", [0x89, 0x50, 0x4E, 0x47]),
                "4435497" => new("8687741_AMCLOT2_1_IMP.doc", null, DocOle),
                "4451274" => new("edition-4451274.doc", null, null, PasProduit),
                "13" => new("maquette.doc", null, null, PasEnGed),
                "15" => new("tableau.xlsx", null, [0x50, 0x4B, 3, 4]),
                "16" => new("lettre.rtf", null, Encoding.ASCII.GetBytes("{\\rtf1 abime")),
                "17" => new("banc.rtf", null, Rtf),
                "18" => new("facture", "application/pdf", Pdf),
                "19" => new("releve.doc", "application/pdf", Pdf),
                "20" => new("donnees", null, [1, 2, 3]),
                "21" => new("minute.doc", PaquetMinuteReda.Type, Encoding.ASCII.GetBytes("{pas un paquet")),
                "22" => new("minute.doc", PaquetMinuteReda.Type, PaquetSansTableau),
                "23" => new("minute.doc", PaquetMinuteReda.Type, PaquetValide),
                "29" or "30" => new("minute.doc", PaquetMinuteReda.Type, AvecAnnexes(id == "29" ? [Piece] : [Piece, "%PDF-illisible"u8.ToArray()])),
                "31" => new("minute.doc", PaquetMinuteReda.Type, AvecAnnexes([Piece], "PoliceInexistanteRedaBanc")),
                _ when PaquetsIncomplets.TryGetValue(id, out var incomplet) => new("minute.doc", PaquetMinuteReda.Type, incomplet),
                _ => null,
            };
            return document is null
                ? new HttpResponseMessage(HttpStatusCode.NotFound)
                  { Content = JsonContent.Create(new { motif = $"Aucune édition ne porte l'identifiant {id} dans la base du greffe {Greffe}." }) }
                : new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(document) };
        }
    }
}
