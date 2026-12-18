using System.Diagnostics;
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

internal static class Programme
{
    private const string Greffe = "3801";
    private static readonly byte[] Pdf = Encoding.ASCII.GetBytes("%PDF-1.7\n% facture\n");
    private static readonly byte[] DocOle = [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1, 0, 0, 0x42, 0x41, 0x4E, 0x43];
    private static readonly byte[] PdfConverti = Encoding.ASCII.GetBytes("%PDF-1.7\n% converti\n");
    /// <summary>Les motifs d'EditionsV2.DocumentAsync, au mot pres.</summary>
    private const string PasProduit = "Le document n'est pas encore produit : le service d'édition de RIG v2 le produira (l'édition est « à générer »).";
    private const string PasEnGed = "Le document 8687741 n'est pas dans la GED du greffe (GED_RIG).";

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

        Console.WriteLine(echecs.Count == 0 ? "ApercuEditionCheck : tout est vert." : $"ApercuEditionCheck : {echecs.Count} echec(s).");
        return echecs.Count == 0 ? 0 : 1;
    }

    /// <summary>Le serveur de RIG tel que le pont lit le document d'une edition (EditionsV2.DocumentAsync).</summary>
    private sealed class FauxServeur : HttpMessageHandler
    {
        public List<string> Lectures { get; } = [];
        public bool Muet { get; set; }
        public byte[] Rtf { get; set; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage requete, CancellationToken ct)
        {
            if (Muet) throw new HttpRequestException("connexion refusee");
            var chemin = requete.RequestUri!.AbsolutePath;
            Lectures.Add($"{requete.Method} {chemin}");
            var id = chemin.Split('/')[^2];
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
                _ => null,
            };
            return Task.FromResult(document is null
                ? new HttpResponseMessage(HttpStatusCode.NotFound)
                  { Content = JsonContent.Create(new { motif = $"Aucune édition ne porte l'identifiant {id} dans la base du greffe {Greffe}." }) }
                : new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(document) });
        }
    }
}
