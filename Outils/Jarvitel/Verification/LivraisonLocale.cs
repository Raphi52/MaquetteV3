using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Win32.SafeHandles;
using static RigV3.Verification.Preuve;

namespace RigV3.Verification;

// Tout nom variable est soit généré ici soit une empreinte hexadécimale stricte.
// Pas de chemin, d'URL, de commande ni de texte de signalement dans le protocole.
internal sealed class LivraisonLocale : IDisposable
{
    internal static string Racine => Path.Combine(Environment.GetFolderPath(
        Environment.SpecialFolder.LocalApplicationData), "Temp", "RigV3-Jarvitel");
    static readonly UTF8Encoding Utf8 = new(false, true);
    readonly string dossier;
    readonly FileStream verrou;
    readonly string pilote;

    // Un changement de version est un unique renommage dans le même dossier.
    // Tant que le contrôle final n'a pas réussi, une nouvelle ouverture reprend
    // d'abord le retour arrière, y compris après interruption du processus.
    internal record Etat(string Version, string? Repli = null);
    internal record VersionLocale(string Id, string Source, string Page);
    string Active => Path.Combine(dossier, "active.json");
    string Essai(string id) => Path.Combine(dossier, "essais", Identifiant(id));
    string Version(string id) => Path.Combine(dossier, "versions", Identifiant(id));
    internal string Page(string id) => Path.Combine(Version(id), "export.html");

    internal static string Identifiant(string id)
    {
        Exiger(id is not null && Regex.IsMatch(id, @"\A[a-f0-9]{64}\z"), "Identifiant d'essai invalide.");
        return id!;
    }

    static void DossierSur(string chemin, bool creer = false)
    {
        var info = new DirectoryInfo(chemin);
        if (info.Parent is { } parent) DossierSur(parent.FullName, creer);
        else Exiger(new DriveInfo(info.FullName).DriveType == DriveType.Fixed, "Lecteur local fixe requis.");
        if (creer && !info.Exists && info.LinkTarget == null) info.Create();
        Exiger(info.Exists && (info.Attributes & FileAttributes.ReparsePoint) == 0,
            "Dossier manquant, lien ou jonction interdite.");
    }

    // Sur NTFS les liens physiques ne sont pas des points de réanalyse.
    [StructLayout(LayoutKind.Sequential)]
    struct Informations
    {
        public uint Attributs;
        public System.Runtime.InteropServices.ComTypes.FILETIME Creation, Acces, Ecriture;
        public uint Volume, TailleHaute, TailleBasse, Liens, IndexHaut, IndexBas;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool GetFileInformationByHandle(SafeFileHandle fichier, out Informations informations);

    static FileStream Ouvrir(string chemin, FileShare partage)
    {
        DossierSur(Path.GetDirectoryName(chemin)!);
        Exiger((File.GetAttributes(chemin) & (FileAttributes.ReparsePoint | FileAttributes.Directory)) == 0,
            "Fichier lié ou irrégulier.");
        var fichier = File.Open(chemin, FileMode.Open, FileAccess.Read, partage);
        if (GetFileInformationByHandle(fichier.SafeFileHandle, out var info) && info.Liens == 1) return fichier;
        fichier.Dispose();
        throw new Refus("Lien physique ou fichier incontrôlable.");
    }

    internal static string Lire(string chemin)
    {
        using var fichier = Ouvrir(chemin, FileShare.Read);
        Exiger(fichier.Length <= 512 * 1024, "Fichier trop volumineux.");
        var octets = new byte[fichier.Length];
        fichier.ReadExactly(octets);
        return Utf8.GetString(octets);
    }

    internal static void Creer(string chemin, string contenu)
    {
        DossierSur(Path.GetDirectoryName(chemin)!, creer: true);
        using var fichier = File.Open(chemin, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        fichier.Write(Utf8.GetBytes(contenu));
        fichier.Flush(true);
    }

    static void Remplacer(string cible, string contenu)
    {
        var temporaire = cible + "." + Guid.NewGuid().ToString("N");
        Creer(temporaire, contenu);
        if (File.Exists(cible)) _ = Lire(cible);
        File.Move(temporaire, cible, overwrite: true);
    }

    internal LivraisonLocale(string pilote, bool creation = false)
    {
        Exiger(OperatingSystem.IsWindows(), "Pilote Windows local uniquement.");
        this.pilote = Identifiant(pilote);
        dossier = Path.Combine(Racine, pilote);
        DossierSur(dossier, creation);
        string marque = Path.Combine(dossier, "pilote.lock");
        if (creation) Creer(marque, "");
        verrou = Ouvrir(marque, FileShare.None);
    }

    public void Dispose() => verrou.Dispose();

    internal static Instance Initialiser(string source)
    {
        _ = Commit(verifierDepot: true);
        var page = Construire(source);
        var pilote = Sha(Guid.NewGuid().ToString("N"));
        using var local = new LivraisonLocale(pilote, creation: true);
        local.Poser(pilote, source, page);
        Creer(local.Active, Json(new Etat(pilote)));
        return new(pilote, Sha(source), Sha(page));
    }

    internal void Poser(string id, string source, string page)
    {
        Creer(Path.Combine(Version(id), "source.tsx"), source);
        Creer(Page(id), page);
        Exiger(Relire(id) == new VersionLocale(id, source, page), "Copie incomplète.");
    }

    internal VersionLocale Relire(string id)
    {
        var source = Lire(Path.Combine(Version(id), "source.tsx"));
        var page = Lire(Page(id));
        Exiger(Construire(source) == page, "La page ne correspond pas à sa source.");
        return new(id, source, page);
    }

    internal Etat EtatActuel() => LireJson<Etat>(Lire(Active));
    internal void Activer(Etat etat) => Remplacer(Active, Json(etat));

    internal VersionLocale Courante()
    {
        var etat = EtatActuel();
        if (etat.Repli == null) return Relire(etat.Version);
        var ancienne = Relire(etat.Repli);
        Activer(new(ancienne.Id));
        Exiger(Relire(EtatActuel().Version) == ancienne, "Reprise de la version précédente impossible.");
        return ancienne;
    }

    static void DossierSuivi(string suivi, int revision)
    {
        // Forme canonique de Suivis.Normaliser (Serveur/Socle/Supervision/JournalErreurs.cs).
        Exiger(Regex.IsMatch(suivi, @"\A[0-9A-HJKMNP-TV-Z]{4}-[0-9A-HJKMNP-TV-Z]{4}\z")
            && revision > 0, "Suivi SOC-022 ou révision invalide.");
    }

    string Dernier(string suivi) => Path.Combine(dossier, suivi + ".txt");

    internal static Demande Preparer(string pilote, string suivi, int revision)
    {
        DossierSuivi(suivi, revision);
        using var local = new LivraisonLocale(pilote);
        var version = local.Courante();
        var dernier = local.Dernier(suivi);
        if (File.Exists(dernier))
        {
            var ancienne = local.LirePreparation(Lire(dernier));
            Exiger(ancienne.Revision <= revision, "Révision du suivi périmée.");
        }
        var demande = new Preparation(pilote, suivi, revision, Commit(verifierDepot: true), Controle,
            Sha(version.Source), Sha(version.Page), version.Id, DateTimeOffset.UtcNow);
        string description = Json(demande), essai = Sha(description);
        string chemin = local.Essai(essai), copie = Path.Combine(chemin, "copie");
        Creer(Path.Combine(chemin, "base.json"), description);
        Creer(Path.Combine(copie, Composant), version.Source);
        Remplacer(dernier, essai);
        return new(essai, copie, demande);
    }

    Preparation LirePreparation(string essai)
    {
        string contenu = Lire(Path.Combine(Essai(essai), "base.json"));
        Exiger(Sha(contenu) == essai, "Empreinte de préparation invalide.");
        return LireJson<Preparation>(contenu);
    }

    internal Preparation VerifierBase(string suivi, int revision, string essai, List<Mesure>? journal = null)
    {
        DossierSuivi(suivi, revision);
        var b = LirePreparation(essai);
        Exiger(b.Pilote == pilote && b.Suivi == suivi && b.Revision == revision &&
            Lire(Dernier(suivi)) == essai && b.Controle == Controle && b.Commit == Commit(journal: journal),
            "Tentative remplacée, suivi, révision ou contrôle périmé.");
        return b;
    }

    internal string Fichier(string essai, string nom) => Path.Combine(Essai(essai), nom);

    internal void VerifierDossier(string essai, params string[] preuves)
    {
        string dossierEssai = Essai(essai);
        DossierSur(dossierEssai);
        var attendus = new HashSet<string>(preuves, StringComparer.Ordinal) { "base.json", "copie" };
        Exiger(attendus.SetEquals(Directory.EnumerateFileSystemEntries(dossierEssai)
            .Take(attendus.Count + 1).Select(c => Path.GetFileName(c))), "Fichier de contrôle absent ou inattendu.");
    }

    internal string Proposition(string essai)
    {
        // Liste fermée à chaque niveau, fichiers cachés et dossiers vides compris.
        var chemin = Fichier(essai, "copie");
        foreach (var nom in Composant.Split('/'))
        {
            DossierSur(chemin);
            Exiger(Directory.EnumerateFileSystemEntries(chemin).Take(2).Select(Path.GetFileName)
                .SequenceEqual([nom]), "Ajout, suppression ou changement hors liste autorisée.");
            chemin = Path.Combine(chemin, nom);
        }
        return Lire(chemin);
    }

    // Serveur éphémère, sans fichiers statiques, résolution de chemin, redirection
    // ou écoute externe. Le GET rouvre le fichier désigné par l'instance active.
    // L'aperçu manuel lit l'instance à chaque GET. Il ne retient pas le verrou
    // pendant deux minutes et ne montre jamais une livraison encore provisoire.
    internal static Task<WebApplication> Apercu(string pilote)
    {
        using (var local = new LivraisonLocale(pilote)) _ = local.Courante();
        return Servir(() =>
        {
            using var local = new LivraisonLocale(pilote);
            return local.Courante().Page;
        });
    }

    static async Task<WebApplication> Servir(Func<string> lirePage)
    {
        var b = WebApplication.CreateEmptyBuilder(new WebApplicationOptions());
        b.WebHost.UseKestrelCore().UseSockets().ConfigureKestrel(k => k.Listen(IPAddress.Loopback, 0));
        var app = b.Build();
        app.Run(async contexte =>
        {
            if (contexte.Request.Method != "GET" || contexte.Request.Path != "/" ||
                contexte.Request.Host.Host != "127.0.0.1" || contexte.Request.QueryString.HasValue)
            {
                contexte.Response.StatusCode = 404;
                return;
            }
            var page = lirePage();
            contexte.Response.ContentType = "text/html; charset=utf-8";
            contexte.Response.Headers.CacheControl = "no-store";
            await contexte.Response.WriteAsync(page);
        });
        await app.StartAsync();
        return app;
    }

    internal async Task<string> OuvrirPage(List<Mesure> journal)
    {
        await using var app = await Servir(() => Relire(EtatActuel().Version).Page);
        using var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false })
            { Timeout = TimeSpan.FromSeconds(5) };
        using var reponse = await client.GetAsync(app.Urls.Single());
        var octets = await reponse.Content.ReadAsByteArrayAsync();
        journal.Add(new("GET http://127.0.0.1:{port}/", (int)reponse.StatusCode, Sha(octets)));
        Exiger(reponse.StatusCode == HttpStatusCode.OK, "Page d'essai indisponible.");
        return Utf8.GetString(octets);
    }
}
