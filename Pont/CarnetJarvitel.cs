using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Windows.Media.Imaging;

namespace RigV3Desktop.Pont;

/// <summary>Un message de la barre Jarvitel, tel que le carnet l'inscrit.</summary>
/// <param name="Fil">Le fil Autowin de l'echange (« conv-123 ») : c'est aussi la marque des commits de sa correction.</param>
/// <param name="Capture">Le chemin de la capture de l'ecran prise au debut de l'echange, ou null.</param>
public sealed record MessageDuChat(string Fil, DateTimeOffset Instant, string Ecran, string? CodeEcran, string Agent,
                                   string? Greffe, string Texte, string? Capture);

[JsonConverter(typeof(JsonStringEnumConverter<NatureDemande>))]
public enum NatureDemande { Bug, Envie }

/// <summary>AAccorder : une envie attend l'accord d'Amitel. Lancee : la correction est demandee a Autowin.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<EtatDemande>))]
public enum EtatDemande { AAccorder, Lancee, Refusee, Annulee }

public sealed record DecisionCarnet(DateTimeOffset Instant, string Auteur, string Action, string? Motif);

/// <summary>Une demande du chat au carnet. <paramref name="Annulation"/> : les commits qui l'ont annulee.</summary>
public sealed record DemandeCarnet(MessageDuChat Message, NatureDemande Nature, string Pourquoi, EtatDemande Etat,
                                   DecisionCarnet[] Decisions, string[] Annulation);

public sealed record CommitCarnet(string Sha, string Court, DateTimeOffset Instant, string Sujet, string[] Fichiers);

/// <summary>Une demande et ce qu'elle a change dans le depot : ses commits, et ceux qui les ont annules.</summary>
public sealed record VueDemande(DemandeCarnet Demande, CommitCarnet[] Commits, CommitCarnet[] Annulations);

/// <summary><paramref name="Message"/> : le resultat du dernier geste, ou pourquoi il n'a pas abouti ; null sinon.</summary>
public sealed record VueCarnet(string? Message, VueDemande[] Demandes);

public sealed record ActionCarnet(string Fil, string? Motif);

/// <summary>
/// LE CARNET DES DEMANDES DU CHAT JARVITEL (demande du 14/12/2026, conv-2487) : « ou je vois ce qui a ete fait,
/// pourquoi, avec option de revert ? ». Un bug ou une envie reconnu par Autowin dans la barre Jarvitel
/// (Pont/ChatJarvitel.cs) y entre, avec la phrase de l'agent, l'ecran, la capture et le pourquoi d'Autowin.
///  - un BUG : la correction est demandee aussitot a Autowin, dans le fil de l'echange ;
///  - une ENVIE : elle attend l'accord de l'equipe Amitel (Accepter lance la correction, Refuser la clot).
/// Ce qui a change se lit dans git, jamais sur parole : les commits dont le titre porte « (conv-N) », la marque
/// qu'Autowin pose sur le travail d'un fil. Annuler les defait par git revert, en commits nouveaux : rien n'est
/// reecrit, et l'annulation s'annule a son tour.
///
/// Le carnet est un fichier a cote des reglages (AccueilEtat.DossierReglages) : avec RIGV3_ETAT, celui de la copie.
/// L'ecran est celui du carnet Jarvitel (web/src/ecrans/EcranJarvitel.tsx), ouvert par la barre dans sa fenetre ;
/// il appelle ces gestes par ses propres methodes (EcranJarvitel.Demandes, Accepter, Refuser, Annuler : Pont/EcranJarvitel.cs).
///
/// UNE DEMO INTERNE, PAS UN CHEMIN DU GREFFE (decision du chef, plan-9741df71, lot 3, 19/12/2026) : le chat passe par le serveur
/// RIG V3 (Pont/ChatJarvitel.cs), le carnet garde SON lien avec l'Autowin de ce poste (son client scripts/autowin-client.mjs,
/// <see cref="PosterAsync"/>) et le depot de RIG qui fait tourner l'application (<see cref="Depot"/>, pour git). Il n'existe que
/// sur un poste d'Amitel qui a les deux (<see cref="Disponible"/>) ; ailleurs, la barre est la meme, sans le bouton « Carnet ».
/// Il deviendra un programme a part, lance a cote d'Autowin.
/// </summary>
public static class CarnetJarvitel
{
    public const string Fichier = "jarvitel-carnet.json";
    public const int MotifAuPlus = 500;

    public static string Chemin => Path.Combine(AccueilEtat.DossierReglages, Fichier);

    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    private static readonly Regex NomDeFil = new(@"\Aconv-\d{1,12}\z", RegexOptions.CultureInvariant);
    private static readonly Regex FilDuSujet = new(@"\((conv-\d{1,12})\)", RegexOptions.CultureInvariant);

    /// <summary>Le carnet ne sert que sur un poste d'Amitel : celui ou Autowin est installe, et qui fait tourner l'application
    /// depuis le depot de RIG (ses commits se lisent et s'annulent dans git).</summary>
    [JSInvokable("CarnetJarvitel.Disponible")]
    public static bool Disponible() => File.Exists(CheminDuClient()) && Depot() is not null;

    /// <summary>Ouvre l'ecran du carnet dans sa fenetre, dans l'application ouverte (FenetreCarnet), ou ramene celle qui l'est.</summary>
    [JSInvokable("CarnetJarvitel.Ouvrir")]
    public static void Ouvrir() => FenetreCarnet.Ouvrir();

    public static VueCarnet Lire() => Vue(null);

    /// <summary>Amitel accepte une envie : la correction est demandee a Autowin, dans le fil de l'echange.</summary>
    public static async Task<VueCarnet> Accepter(ActionCarnet action)
    {
        var fil = Fil(action);
        var auteur = Auteur();
        var refus = Modifier(liste => Changer(liste, fil, EtatDemande.AAccorder, d => d with
        {
            Etat = EtatDemande.Lancee,
            Decisions = [.. d.Decisions, new DecisionCarnet(DateTimeOffset.Now, auteur, "Acceptée", Motif(action))],
        }));
        if (refus is not null) return Vue(refus);
        var erreur = await LancerAsync(fil, auteur);
        return Vue(erreur is null ? "Accordé : Autowin lance la modification." : "Autowin n'a pas reçu l'ordre : " + erreur);
    }

    /// <summary>Amitel refuse une envie : rien n'est modifie, la demande est close.</summary>
    public static VueCarnet Refuser(ActionCarnet action)
    {
        var fil = Fil(action);
        var refus = Modifier(liste => Changer(liste, fil, EtatDemande.AAccorder, d => d with
        {
            Etat = EtatDemande.Refusee,
            Decisions = [.. d.Decisions, new DecisionCarnet(DateTimeOffset.Now, Auteur(), "Refusée", Motif(action))],
        }));
        return Vue(refus ?? "Refusé : rien n'a été modifié.");
    }

    /// <summary>
    /// Annule ce qu'une demande a change : git revert de ses commits, du plus recent au plus ancien, chacun en un
    /// commit nouveau. Une annulation qui ne passe pas (lignes retouchees depuis, fichier modifie en cours) est
    /// abandonnee entiere : le depot reste tel quel, et le carnet le dit.
    /// </summary>
    public static VueCarnet Annuler(ActionCarnet action) => AnnulerDans(Depot(), action);

    /// <summary><see cref="Annuler"/> dans un depot donne : le banc (tests/ChatJarvitelCheck) le joue sur un depot jetable.</summary>
    public static VueCarnet AnnulerDans(string? depot, ActionCarnet action)
    {
        var fil = Fil(action);
        if (depot is null) return Vue("Annulation impossible : le dépôt de RIG est introuvable.", depot);
        var vue = Vue(null, depot).Demandes.FirstOrDefault(v => v.Demande.Message.Fil == fil);
        if (vue is null) return Vue("Cette demande n'est pas au carnet.", depot);
        if (vue.Demande.Etat != EtatDemande.Lancee) return Vue("Seule une modification lancée peut être annulée.", depot);
        if (vue.Commits.Length == 0) return Vue("Rien à annuler : aucune modification n'est encore enregistrée pour cette demande.", depot);

        var avant = Git(depot, "rev-parse", "HEAD");
        if (avant.Code != 0) return Vue("Annulation impossible : " + PremiereLigne(avant.Erreur), depot);
        // git log rend les commits du plus recent au plus ancien : l'ordre dans lequel les defaire.
        var revert = Git(depot, ["revert", "--no-edit", .. vue.Commits.Select(c => c.Sha)]);
        if (revert.Code != 0)
        {
            Git(depot, "revert", "--abort");
            return Vue(RaisonDuRefus(revert.Erreur + "\n" + revert.Sortie) + " Le dépôt n'a pas changé.", depot);
        }
        var nouveaux = Git(depot, "rev-list", avant.Sortie.Trim() + "..HEAD").Sortie
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var refus = Modifier(liste => Changer(liste, fil, EtatDemande.Lancee, d => d with
        {
            Etat = EtatDemande.Annulee,
            Annulation = nouveaux,
            Decisions = [.. d.Decisions, new DecisionCarnet(DateTimeOffset.Now, Auteur(), "Annulée", Motif(action))],
        }));
        return Vue(refus ?? $"Annulé : {vue.Commits.Length} modification(s) défaite(s) dans le dépôt local.", depot);
    }

    /// <summary>
    /// Inscrit un bug ou une envie reconnu par Autowin, une fois par echange. Un bug part aussitot en correction ;
    /// si Autowin ne recoit pas l'ordre, la demande attend l'accord d'Amitel, qui pourra le relancer.
    /// </summary>
    public static void Inscrire(MessageDuChat message, NatureDemande nature, string pourquoi)
    {
        var bug = nature == NatureDemande.Bug;
        var inscrite = Modifier(liste =>
        {
            if (liste.Any(d => d.Message.Fil == message.Fil)) return false;
            liste.Add(new DemandeCarnet(message, nature, Borner(pourquoi, MotifAuPlus),
                bug ? EtatDemande.Lancee : EtatDemande.AAccorder,
                bug ? [new DecisionCarnet(DateTimeOffset.Now, "Jarvitel", "Correction lancée (bug)", null)] : [], []));
            return true;
        });
        if (inscrite && bug) _ = LancerAsync(message.Fil, null);
    }

    /// <summary>
    /// L'ordre de correction envoye dans le fil de l'echange. La correction se fait DANS ce fil (pas d'orchestrate) :
    /// ses commits portent la marque « (conv-N) » qui permet au carnet de les retrouver et de les annuler.
    /// </summary>
    public static string OrdreCorrection(string fil, string? auteur, string? depot)
    {
        var b = new StringBuilder();
        b.Append("[JARVITEL · correction ")
         .Append(auteur is null ? "lancée automatiquement : c'est un bug" : "acceptée par " + auteur + " (équipe Amitel)").AppendLine("]");
        b.Append("Corrige maintenant ce que l'agent a demandé plus haut dans ce fil");
        if (depot is not null) b.Append(", dans le dépôt ").Append(depot);
        b.AppendLine(". Fais-le dans CE fil, avec tes outils : ne lance ni orchestrate ni plan de lots.");
        b.AppendLine("Reproduis d'abord, corrige au plus juste, compile avec .\\compiler.ps1 et rejoue les tests touchés.");
        b.Append("Le titre de chaque commit de cette correction se termine par « (").Append(fil)
         .AppendLine(") » : c'est ainsi que le carnet Jarvitel de RIG retrouve ce qui a changé et sait l'annuler.");
        b.AppendLine("Si la correction est impossible ou demande un choix, ne modifie rien et écris une ligne JARVITEL_BLOCAGE: <raison>.");
        b.AppendLine("Pas de bloc [RIG] : l'agent ne lit pas cette réponse.");
        return b.ToString();
    }

    private static async Task<string?> LancerAsync(string fil, string? auteur)
    {
        string? erreur;
        try { erreur = await PosterAsync(fil, OrdreCorrection(fil, auteur, Depot())); }
        catch (Exception e) when (e is IOException or InvalidOperationException) { erreur = e.Message; }
        if (erreur is null) return null;
        try
        {
            Modifier(liste => Changer(liste, fil, EtatDemande.Lancee, d => d with
            {
                Etat = EtatDemande.AAccorder,
                Decisions = [.. d.Decisions, new DecisionCarnet(DateTimeOffset.Now, "Jarvitel", "Ordre non reçu par Autowin", erreur)],
            }));
        }
        catch (IOException) { /* Le carnet reste « lancee » : l'equipe le verra sans commit et pourra relancer depuis Autowin. */ }
        return erreur;
    }

    // --- Le lien avec l'Autowin de ce poste : celui du carnet seul (le chat passe par le serveur). ---

    /// <summary>Le dossier du depot d'Autowin sur ce poste : RIGV3_AUTOWIN, sinon son emplacement sur les postes d'Amitel.</summary>
    public static string DossierAutowin()
    {
        var choisi = Environment.GetEnvironmentVariable("RIGV3_AUTOWIN");
        return string.IsNullOrWhiteSpace(choisi) ? @"D:\AutoWinOS" : choisi.Trim();
    }

    private static string CheminDuClient() => Path.Combine(DossierAutowin(), "scripts", "autowin-client.mjs");

    /// <summary>Le depot de RIG qui fait tourner cette application (le dossier de RigV3Desktop.csproj), ou null.</summary>
    public static string? Depot()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
            if (File.Exists(Path.Combine(d.FullName, "RigV3Desktop.csproj"))) return d.FullName;
        return null;
    }

    /// <summary>
    /// Envoie l'ordre de correction dans le fil Autowin de l'echange, SANS attendre la reponse, par le client de l'Autowin de ce
    /// poste. Rend null quand il est parti, sinon pourquoi il n'est pas parti, dit pour l'equipe Amitel.
    /// </summary>
    internal static async Task<string?> PosterAsync(string fil, string message)
    {
        if (!NomDeFil.IsMatch(fil)) throw new ArgumentException("Fil Autowin illisible.", nameof(fil));
        var client = CheminDuClient();
        if (!File.Exists(client)) return "Autowin n'est pas installé sur ce poste.";
        var info = new ProcessStartInfo("node")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            WorkingDirectory = DossierAutowin(),
        };
        foreach (var a in (string[])[client, "--fil", fil, "--message", message]) info.ArgumentList.Add(a);
        try
        {
            using var processus = Process.Start(info) ?? throw new System.ComponentModel.Win32Exception("node n'a pas démarré.");
            var sortie = processus.StandardOutput.ReadToEndAsync();
            var journal = processus.StandardError.ReadToEndAsync();
            // Sans --attendre, le client rend la main des que le message est parti : cette marge ne sert qu'a un client fige.
            using var garde = new CancellationTokenSource(TimeSpan.FromSeconds(60));
            try { await processus.WaitForExitAsync(garde.Token); }
            catch (OperationCanceledException)
            {
                processus.Kill(entireProcessTree: true);
                return "le client d'Autowin ne répond pas (60 s).";
            }
            await Task.WhenAll(sortie, journal);
            return processus.ExitCode switch
            {
                0 => null,
                3 or 4 => "Autowin n'est pas lancé sur ce poste.",
                5 => "le fil a déjà un tour en cours.",
                var code => "le client d'Autowin a rendu le code " + code + ".",
            };
        }
        catch (System.ComponentModel.Win32Exception) { return "Node.js est introuvable sur ce poste."; }
    }

    private const int LargeurCapture = 1000;

    /// <summary>
    /// La capture d'une demande, en image JPEG de <see cref="LargeurCapture"/> points de large au plus (« data:image/jpeg;base64,... ») :
    /// l'original pese 300 Ko, pour une planete et un bandeau. Null si la demande n'en a pas ou si le fichier n'est plus
    /// la (le dossier temporaire se vide). La page donne un fil, jamais un chemin, et seul le dossier des captures se lit.
    /// </summary>
    public static string? Capture(string fil)
    {
        try
        {
            var capture = LireFichier().FirstOrDefault(d => d.Message.Fil == fil)?.Message.Capture;
            if (ChatJarvitel.CheminDeCapture(Path.GetFileName(capture)) is not { } chemin) return null;
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.DecodePixelWidth = LargeurCapture;
            image.UriSource = new Uri(chemin);
            image.EndInit();
            var encodeur = new JpegBitmapEncoder { QualityLevel = 82 };
            encodeur.Frames.Add(BitmapFrame.Create(image));
            using var flux = new MemoryStream();
            encodeur.Save(flux);
            return "data:image/jpeg;base64," + Convert.ToBase64String(flux.ToArray());
        }
        catch (Exception e) when (e is IOException or JsonException or NotSupportedException or FileFormatException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>Le carnet tel que l'ecran le montre : les demandes, la plus recente d'abord, et leurs commits lus dans git.</summary>
    public static VueCarnet Vue(string? message) => Vue(message, Depot());

    /// <summary><see cref="Vue(string?)"/> sur un depot donne (le banc lit un depot jetable).</summary>
    public static VueCarnet Vue(string? message, string? depot)
    {
        List<DemandeCarnet> liste;
        try { liste = LireFichier(); }
        catch (Exception e) when (e is IOException or JsonException)
        { return new VueCarnet("Le carnet est illisible : " + e.Message, []); }
        var commits = Commits(depot, liste);
        var vues = liste.OrderByDescending(d => d.Message.Instant).Select(d =>
        {
            var duFil = commits.TryGetValue(d.Message.Fil, out var c) ? c : [];
            var annulations = duFil.Where(x => d.Annulation.Contains(x.Sha) || x.Sujet.StartsWith("Revert \"", StringComparison.Ordinal)).ToArray();
            return new VueDemande(d, duFil.Except(annulations).ToArray(), annulations);
        }).ToArray();
        return new VueCarnet(message, vues);
    }

    /// <summary>
    /// Les commits de chaque fil du carnet, lus dans le depot : ceux dont le titre porte « (conv-N) ». Sans fusions
    /// (la reunion d'une copie de travail ne change rien a elle seule), depuis la veille de la plus ancienne demande.
    /// </summary>
    public static Dictionary<string, List<CommitCarnet>> Commits(string? depot, IReadOnlyCollection<DemandeCarnet> liste)
    {
        var parFil = new Dictionary<string, List<CommitCarnet>>(StringComparer.Ordinal);
        if (depot is null || liste.Count == 0) return parFil;
        var fils = liste.Select(d => d.Message.Fil).ToHashSet(StringComparer.Ordinal);
        var depuis = liste.Min(d => d.Message.Instant).AddDays(-1).ToString("yyyy-MM-ddTHH:mm:sszzz", System.Globalization.CultureInfo.InvariantCulture);
        var log = Git(depot, "log", "--no-merges", "--since=" + depuis, "--fixed-strings", "--grep=(conv-",
                      "--format=%x1e%H%x1f%h%x1f%aI%x1f%s", "--name-only");
        if (log.Code != 0) return parFil;
        foreach (var bloc in log.Sortie.Split('\x1e', StringSplitOptions.RemoveEmptyEntries))
        {
            var lignes = bloc.Replace("\r\n", "\n").Split('\n');
            var champs = lignes[0].Split('\x1f');
            if (champs.Length != 4 || FilDuSujet.Match(champs[3]) is not { Success: true } m || !fils.Contains(m.Groups[1].Value)) continue;
            if (!DateTimeOffset.TryParse(champs[2], System.Globalization.CultureInfo.InvariantCulture,
                                         System.Globalization.DateTimeStyles.None, out var instant)) continue;
            var fichiers = lignes.Skip(1).Select(l => l.Trim()).Where(l => l.Length > 0).ToArray();
            if (!parFil.TryGetValue(m.Groups[1].Value, out var liste2)) parFil[m.Groups[1].Value] = liste2 = [];
            liste2.Add(new CommitCarnet(champs[0], champs[1], instant, champs[3], fichiers));
        }
        return parFil;
    }

    // --- Le fichier du carnet : verrou entre les deux fenetres (barre et carnet), ecriture par remplacement. ---

    private static T Modifier<T>(Func<List<DemandeCarnet>, T> changement) => FichierPartage.Modifier(Chemin, Options, changement);

    private static List<DemandeCarnet> LireFichier() => FichierPartage.Lire<DemandeCarnet>(Chemin, Options);

    /// <summary>Applique un changement a la demande d'un fil si elle est dans l'etat attendu ; rend sinon pourquoi non.</summary>
    private static string? Changer(List<DemandeCarnet> liste, string fil, EtatDemande attendu, Func<DemandeCarnet, DemandeCarnet> changement)
    {
        var i = liste.FindIndex(d => d.Message.Fil == fil);
        if (i < 0) return "Cette demande n'est pas au carnet.";
        if (liste[i].Etat != attendu)
            return "Cette demande a changé entre-temps (" + Libelle(liste[i].Etat) + ") : rien n'a été fait.";
        liste[i] = changement(liste[i]);
        return null;
    }

    private static string Libelle(EtatDemande etat) => etat switch
    {
        EtatDemande.AAccorder => "en attente d'accord",
        EtatDemande.Lancee => "modification lancée",
        EtatDemande.Refusee => "refusée",
        _ => "annulée",
    };

    private static string Fil(ActionCarnet action) =>
        action?.Fil is { } fil && NomDeFil.IsMatch(fil) ? fil : throw new ArgumentException("Fil Autowin illisible.", nameof(action));

    private static string? Motif(ActionCarnet action) =>
        string.IsNullOrWhiteSpace(action.Motif) ? null : Borner(action.Motif.Trim(), MotifAuPlus);

    private static string Auteur() => Environment.UserName;

    private static string Borner(string texte, int auPlus) => texte.Length <= auPlus ? texte : texte[..auPlus].TrimEnd() + "…";

    /// <summary>Pourquoi git a refuse d'annuler, dit pour l'equipe Amitel : les deux cas courants, sinon la ligne de git.</summary>
    public static string RaisonDuRefus(string git)
    {
        if (git.Contains("local changes", StringComparison.OrdinalIgnoreCase) || git.Contains("would be overwritten", StringComparison.OrdinalIgnoreCase))
            return "Annulation impossible pour l'instant : des fichiers concernés sont en cours de modification sur ce poste, " +
                   "pas encore enregistrés. Réessayez quand ce travail est enregistré.";
        if (git.Contains("could not revert", StringComparison.OrdinalIgnoreCase) || git.Contains("conflict", StringComparison.OrdinalIgnoreCase))
            return "Annulation impossible sans intervention : des modifications plus récentes touchent les mêmes lignes. " +
                   "Demandez à Autowin de l'annuler dans le fil de l'échange.";
        return "Annulation impossible sans intervention : " + PremiereLigne(git);
    }

    private static string PremiereLigne(string texte) =>
        texte.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault() ?? "erreur inconnue.";

    private static (int Code, string Sortie, string Erreur) Git(string depot, params string[] arguments)
    {
        var info = new ProcessStartInfo("git")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var a in (string[])["-C", depot, "-c", "core.quotepath=false", "-c", "i18n.logOutputEncoding=UTF-8", .. arguments])
            info.ArgumentList.Add(a);
        try
        {
            using var p = Process.Start(info) ?? throw new InvalidOperationException("git n'a pas démarré.");
            var sortie = p.StandardOutput.ReadToEndAsync();
            var erreur = p.StandardError.ReadToEndAsync();
            if (!p.WaitForExit(60_000)) { p.Kill(entireProcessTree: true); return (-1, string.Empty, "git ne répond pas."); }
            return (p.ExitCode, sortie.Result, erreur.Result);
        }
        catch (System.ComponentModel.Win32Exception) { return (-1, string.Empty, "git est introuvable sur ce poste."); }
    }
}
