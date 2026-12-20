using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows.Threading;

namespace RigV3Desktop.Pont;

// ============================================================
// LES SONDES DE GEL (conv-2907, 19/12/2026), sur le modele de celles d'Autowin (src/shared/gel-detector.ts,
// src/main/gel/gel-main.ts, src/renderer/src/gel-renderer.ts).
//
// Un gel n'est pas une lenteur : c'est le FIL DE L'INTERFACE (le Dispatcher WPF, qui sert aussi tout le pont de la page)
// tenu assez longtemps pour que les clics, le clavier et le dessin attendent. Aucun journal ne le voyait : Windows n'a
// note aucun « ne repond pas » en 60 jours, et un gel de 600 ms n'y entre jamais.
//
// QUATRE sondes, UN journal (gels.jsonl a cote d'accueil.json ; avec RIGV3_ETAT, celui de la copie) :
//   1. le BATTEMENT : un fil de garde poste un ping au Dispatcher toutes les 100 ms (priorite Input, celle des clics) ;
//      son retard EST la duree du gel -- une soustraction, aucune supposition. La CAUSE se prouve par le temps CPU du
//      fil de l'interface pendant le gel : brule = notre code calculait ; pas brule et le fil de garde a l'heure = il
//      attendait (fichier, verrou, .Result) ; pas brule et le fil de garde en retard = la machine etait saturee.
//   2. les APPELS DU PONT : chaque methode [JSInvokable] declare son nom pendant sa partie synchrone ; celle qui tient
//      le fil au-dela du seuil est ecrite seule (« io:pont:... », chronometree directement).
//   3. l'OPERATION DU DISPATCHER en cours (Dispatcher.Hooks) : nomme ce qui tenait le fil hors du pont, y compris la
//      SUITE d'une methode async apres son await (elle reprend sur le fil de l'interface).
//   4. la PAGE : ses taches longues (web/src/sondeGels.ts, long-animation-frame avec le script fautif) arrivent par
//      « SondeGels.Page » ; un processus de page qui ne repond plus ou disparait arrive par PageWeb (ProcessFailed).
//
// FORMAT : celui d'Autowin, champ pour champ (ts, blocageMs, operation, cause, appelant, temoin), pour que
//   node D:\AutoWinOS\scripts\gels-classement.mjs --journal "%APPDATA%\RigV3\gels.jsonl"
// le classe tel quel : « io: » = appel unitaire (deja compte dans le gel qui le contient), « renderer: » = page,
// le reste = fil de l'interface. Une ligne « temoin » n'est pas un gel : « demarrage » prouve que l'instrument tourne
// (un journal muet sans elle ne prouve rien), « gel-en-cours » est ecrite PENDANT un gel long, pour qu'une application
// tuee laisse une trace.
//
// Purement observationnel : rien n'est annule, rien n'est ralenti ; une sonde en panne se tait, jamais ne casse.
// Banc : tests/GelsCheck.
// ============================================================

/// <summary>La sonde des gels du fil de l'interface et de la page. Une seule par application.</summary>
public static class SondeGels
{
    /// <summary>Un blocage plus court ne s'ecrit pas : en dessous, ni le clic ni le dessin ne se voient attendre.</summary>
    public const int SeuilMs = 200;

    /// <summary>Periode du battement : la resolution de la mesure, pour un cout nul (un ping vide toutes les 100 ms).</summary>
    public const int PeriodeMs = 100;

    /// <summary>Au-dela, le gel est ecrit PENDANT qu'il dure (temoin « gel-en-cours ») : l'agent peut tuer l'application.</summary>
    public const int EnCoursMs = 5000;

    /// <summary>Part du blocage brulee en CPU par le fil de l'interface pour que le gel soit le NOTRE (calcul).</summary>
    public const double PartCpuImputable = 0.5;

    /// <summary>Part du blocage subie aussi par le fil de garde pour accuser la machine plutot que le code.</summary>
    public const double PartTemoinEnRetard = 0.5;

    /// <summary>Au-dela, le journal est mis de cote (gels.1.jsonl) au demarrage suivant.</summary>
    private const long TailleMaxOctets = 10 * 1024 * 1024;

    private static readonly JsonSerializerOptions Json = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static readonly object Garde = new();
    private static readonly ConcurrentQueue<string> AEcrire = new();
    private static volatile string? journal;
    private static Thread? fil;
    private static CancellationTokenSource? arret;

    /// <summary>Le journal ecrit, ou null tant que la sonde n'est pas demarree.</summary>
    public static string? Journal => journal;

    /// <summary>Le journal de l'application : a cote de ses reglages (une copie avec RIGV3_ETAT a le sien).</summary>
    public static string JournalParDefaut => Path.Combine(AccueilEtat.DossierReglages, "gels.jsonl");

    // ---------------------------------------------------------------------------------------------
    // Ce que le fil de l'interface DECLARE faire (lu par le fil de garde pendant le gel)
    // ---------------------------------------------------------------------------------------------

    private static volatile string? declaree;

    /// <summary>
    /// Declare l'operation que le fil de l'interface commence, jusqu'au Dispose. Rend aussi son chrono : une operation qui
    /// a tenu le fil au-dela du seuil est ecrite seule (« io:&lt;nom&gt; »), mesuree directement, sans heuristique.
    /// </summary>
    public static Portee Operation(string nom) => new(nom);

    /// <summary>Une operation declaree. A disposer sur le fil qui l'a ouverte, dans l'ordre (using).</summary>
    public readonly struct Portee : IDisposable
    {
        private readonly string? precedente;
        private readonly string? nom;
        private readonly long debut;

        internal Portee(string nom)
        {
            this.nom = nom;
            precedente = declaree;
            declaree = nom;
            debut = Stopwatch.GetTimestamp();
        }

        public void Dispose()
        {
            if (nom is null) return;
            declaree = precedente;
            var ms = (int)Stopwatch.GetElapsedTime(debut).TotalMilliseconds;
            if (ms >= SeuilMs && journal is not null)
                Ecrire(new LigneGel { Ts = Maintenant(), BlocageMs = ms, Operation = "io:" + nom });
        }
    }

    // ---------------------------------------------------------------------------------------------
    // L'operation du Dispatcher en cours (Dispatcher.Hooks) : une pile, car une boucle modale en imbrique
    // ---------------------------------------------------------------------------------------------

    private sealed record Noeud(DispatcherOperation Operation, Noeud? Parent);
    private static volatile Noeud? enCours;

    private static void Commencee(object? _, DispatcherHookEventArgs e) => enCours = new Noeud(e.Operation, enCours);

    private static void Finie(object? _, DispatcherHookEventArgs e)
    {
        // Une operation abandonnee avant d'avoir commence n'est pas sur la pile : on ne depile que la sienne.
        if (enCours is { } n && ReferenceEquals(n.Operation, e.Operation)) enCours = n.Parent;
    }

    private static readonly FieldInfo? ChampMethode =
        typeof(DispatcherOperation).GetField("_method", BindingFlags.Instance | BindingFlags.NonPublic);
    private static readonly FieldInfo? ChampArguments =
        typeof(DispatcherOperation).GetField("_args", BindingFlags.Instance | BindingFlags.NonPublic);
    private static readonly FieldInfo? ChampTick =
        typeof(DispatcherTimer).GetField(nameof(DispatcherTimer.Tick), BindingFlags.Instance | BindingFlags.NonPublic);

    /// <summary>
    /// Le nom lisible d'une operation du Dispatcher : « Classe.Methode », ou « Classe.Methode (suite) » pour la reprise
    /// d'une methode async apres son await (le delegue poste est alors celui du contexte, la methode est dans l'argument).
    /// Null si rien ne se lit : la sonde se tait plutot que d'accuser au hasard.
    /// </summary>
    public static string? NommerOperation(DispatcherOperation operation)
    {
        try
        {
            var argument = ChampArguments?.GetValue(operation);
            if (argument is Delegate suite && NommerDelegue(suite) is { } nomSuite) return nomSuite;
            if (ChampMethode?.GetValue(operation) is not Delegate methode) return null;
            // WPF poste son propre relais pour un minuteur. Avec plusieurs abonnes, impossible
            // de savoir lequel bloque. Ne jamais en accuser un au hasard.
            if (argument is DispatcherTimer minuteur && methode.Method.Module == typeof(DispatcherTimer).Module
                && ChampTick?.GetValue(minuteur) is Delegate tick
                && tick.HasSingleTarget)
                return NommerDelegue(tick);
            return NommerDelegue(methode);
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>« Classe.Methode » d'un delegue, pour declarer une operation sans liste de noms a tenir.</summary>
    public static string Nommer(Delegate d) => NommerDelegue(d) ?? $"{NomCourt(d.Method.DeclaringType)}.{NomDeMethode(d.Method.Name)}";

    private static string? NommerDelegue(Delegate d)
    {
        // La reprise d'une methode async : la cible est la boite de sa machine a etats, dont le DERNIER argument generique
        // est la machine elle-meme (« <ChargerAsync>d__12 », declaree dans la classe de la methode).
        if (d.Target is { } cible && cible.GetType() is { IsGenericType: true } type
            && type.GetGenericArguments() is { Length: > 0 } generiques
            && typeof(System.Runtime.CompilerServices.IAsyncStateMachine).IsAssignableFrom(generiques[^1]))
        {
            var machine = generiques[^1];
            return $"{NomCourt(machine.DeclaringType)}.{NomDeMethode(machine.Name)} (suite)";
        }
        // Le delegue du mecanisme (SynchronizationContext.Post, minuteur du Dispatcher...) ne nomme pas le code :
        // rien plutot qu'un alibi.
        if (d.Method.DeclaringType?.Namespace is { } espace
            && (espace.StartsWith("System", StringComparison.Ordinal) || espace.StartsWith("MS.", StringComparison.Ordinal)))
            return null;
        return $"{NomCourt(d.Method.DeclaringType)}.{NomDeMethode(d.Method.Name)}";
    }

    /// <summary>
    /// Le nom de la methode ecrite dans le code, depuis celui que le compilateur genere : « &lt;Charger&gt;b__3_0 » (lambda) et
    /// « &lt;ChargerAsync&gt;d__12 » (machine async) -> « Charger », « ChargerAsync » ; « &lt;&lt;Main&gt;$&gt;g__Envoyer|0_5 »
    /// (fonction locale) -> « Envoyer ». Les chevrons s'imbriquent : on cherche celui qui ferme le premier.
    /// </summary>
    public static string NomDeMethode(string nom)
    {
        if (!nom.StartsWith('<')) return nom;
        var profondeur = 0;
        for (var i = 0; i < nom.Length; i++)
        {
            if (nom[i] == '<') profondeur++;
            else if (nom[i] == '>' && --profondeur == 0)
            {
                var reste = nom[(i + 1)..];
                if (reste.StartsWith("g__", StringComparison.Ordinal))
                    return reste[3..] is var local && local.IndexOf('|') is > 0 and var barre ? local[..barre] : reste[3..];
                return NomDeMethode(nom[1..i].TrimEnd('$'));
            }
        }
        return nom;
    }

    /// <summary>La classe declarante, sans espace de noms ni classe de fermeture generee (« &lt;&gt;c », « &lt;&gt;c__DisplayClass »).</summary>
    private static string NomCourt(Type? type)
    {
        while (type is not null && type.Name.StartsWith('<') && type.DeclaringType is not null) type = type.DeclaringType;
        return type?.Name ?? "?";
    }

    // ---------------------------------------------------------------------------------------------
    // Demarrage et battement
    // ---------------------------------------------------------------------------------------------

    /// <summary>
    /// Demarre la sonde sur le Dispatcher de l'interface (une fois ; les appels suivants ne font rien) et ecrit le temoin
    /// de demarrage. <paramref name="chemin"/> : le journal (defaut : <see cref="JournalParDefaut"/>).
    /// </summary>
    public static void Demarrer(Dispatcher interfaceUtilisateur, string? chemin = null)
    {
        lock (Garde)
        {
            if (fil is not null) return;
            try
            {
                chemin ??= JournalParDefaut;
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(chemin))!);
                if (File.Exists(chemin) && new FileInfo(chemin).Length > TailleMaxOctets)
                    File.Move(chemin, Path.ChangeExtension(chemin, ".1.jsonl"), overwrite: true);
            }
            catch (Exception erreur) when (erreur is IOException or UnauthorizedAccessException)
            {
                Debug.WriteLine($"[gels] journal indisponible : {erreur.Message}");
                return;
            }

            var idNatif = interfaceUtilisateur.CheckAccess()
                ? GetCurrentThreadId()
                : interfaceUtilisateur.Invoke(GetCurrentThreadId);
            interfaceUtilisateur.Hooks.OperationStarted += Commencee;
            interfaceUtilisateur.Hooks.OperationCompleted += Finie;
            interfaceUtilisateur.Hooks.OperationAborted += Finie;

            journal = chemin;
            arret = new CancellationTokenSource();
            Ecrire(new LigneGel
            {
                Ts = Maintenant(),
                BlocageMs = 0,
                Operation = "demarrage",
                Temoin = "demarrage",
                Version = typeof(SondeGels).Assembly.GetName().Version?.ToString(),
            });
            Vider();
            var jeton = arret.Token;
            fil = new Thread(() => Battre(interfaceUtilisateur, idNatif, jeton))
            {
                IsBackground = true,
                Name = "RigV3 sonde des gels",
                Priority = ThreadPriority.AboveNormal,
            };
            fil.Start();
        }
    }

    /// <summary>Arrete la sonde et ecrit ce qui reste (bancs ; l'application, elle, s'arrete avec son processus).</summary>
    public static void Arreter(Dispatcher interfaceUtilisateur)
    {
        Thread? ancien;
        lock (Garde)
        {
            ancien = fil;
            if (ancien is null) return;
            arret?.Cancel();
            fil = null;
        }
        ancien.Join(2000);
        interfaceUtilisateur.Hooks.OperationStarted -= Commencee;
        interfaceUtilisateur.Hooks.OperationCompleted -= Finie;
        interfaceUtilisateur.Hooks.OperationAborted -= Finie;
        Vider();
        journal = null;
    }

    /// <summary>Le battement, sur son propre fil : il ne partage rien avec l'interface qu'un ping et deux references.</summary>
    private static void Battre(Dispatcher interfaceUtilisateur, uint idNatif, CancellationToken jeton)
    {
        using var poignee = OpenThread(ThreadQueryLimitedInformation, false, idNatif);
        long recu = 0;                       // horodatage (Stopwatch) de la derniere reponse du fil de l'interface
        long poste = 0;                      // horodatage du ping en attente, 0 si aucun
        long cpuAuPoste = 0;
        double retardTemoinMs = 0;           // retard cumule du fil de garde LUI-MEME pendant l'attente
        var vus = new List<string>();        // operations declarees vues pendant le gel, dans l'ordre
        var appelants = new Dictionary<string, int>();
        var signale = false;

        while (!jeton.IsCancellationRequested)
        {
            var avantSommeil = Stopwatch.GetTimestamp();
            if (jeton.WaitHandle.WaitOne(PeriodeMs)) break;
            var maintenant = Stopwatch.GetTimestamp();
            var dormiMs = Stopwatch.GetElapsedTime(avantSommeil, maintenant).TotalMilliseconds;

            if (poste != 0)
            {
                var reponse = Interlocked.Read(ref recu);
                if (reponse >= poste)
                {
                    // Le retard du ping est un MINIMUM : le blocage a pu commencer jusqu'a une periode avant qu'il parte.
                    var blocage = (int)Stopwatch.GetElapsedTime(poste, reponse).TotalMilliseconds;
                    if (blocage >= SeuilMs)
                    {
                        var cpu = (int)((CpuDuFil(poignee) - cpuAuPoste) / TimeSpan.TicksPerMillisecond);
                        Ecrire(Ligne(blocage, cpu, (int)retardTemoinMs, vus, appelants, null));
                    }
                    poste = 0;
                }
                else
                {
                    // Toujours en attente : le fil de l'interface est tenu. On note ce qu'il dit faire, et ce qu'il fait.
                    retardTemoinMs += Math.Max(0, dormiMs - PeriodeMs);
                    var attente = (int)Stopwatch.GetElapsedTime(poste, maintenant).TotalMilliseconds;
                    if (declaree is { } op && (vus.Count == 0 || vus[^1] != op) && vus.Count < 20) vus.Add(op);
                    if (enCours is { } n && NommerOperation(n.Operation) is { } nom)
                        appelants[nom] = appelants.GetValueOrDefault(nom) + 1;
                    if (attente >= EnCoursMs && !signale)
                    {
                        signale = true;
                        var cpu = (int)((CpuDuFil(poignee) - cpuAuPoste) / TimeSpan.TicksPerMillisecond);
                        Ecrire(Ligne(attente, cpu, (int)retardTemoinMs, vus, appelants, "gel-en-cours"));
                    }
                }
            }

            // Le ping suivant part DANS LE MEME battement que la reponse du precedent : aucun battement sans ping, sinon un
            // blocage commence entre les deux etait sous-estime de deux periodes (mesure du banc, conv-2907 : 600 ms -> 408).
            if (poste == 0)
            {
                poste = maintenant;
                cpuAuPoste = CpuDuFil(poignee);
                retardTemoinMs = 0;
                vus.Clear();
                appelants.Clear();
                signale = false;
                try
                {
                    interfaceUtilisateur.BeginInvoke(DispatcherPriority.Input,
                        new Action(() => Interlocked.Exchange(ref recu, Stopwatch.GetTimestamp())));
                }
                catch (Exception) when (interfaceUtilisateur.HasShutdownStarted)
                {
                    break;
                }
            }
            Vider();
        }
    }

    private static LigneGel Ligne(int blocage, int cpuMs, int retardTemoinMs, List<string> vus,
                                  Dictionary<string, int> appelants, string? temoin)
    {
        var appelant = appelants.Count == 0 ? null : appelants.MaxBy(a => a.Value).Key;
        return new LigneGel
        {
            Ts = Maintenant(),
            BlocageMs = blocage,
            // L'operation declaree nomme le geste (« pont:EcranX.Methode ») ; a defaut, ce que le Dispatcher executait. Avec
            // une operation declaree, l'operation du Dispatcher n'est que le relais du pont (PageWeb) : elle n'est pas ecrite.
            Operation = vus.Count > 0 ? vus[0] : appelant is not null ? "fil:" + appelant : "inconnu",
            Cause = Classer(blocage, cpuMs, retardTemoinMs),
            CpuMs = cpuMs,
            Appelant = vus.Count > 0 ? null : appelant,
            Operations = vus.Count > 1 ? [.. vus] : null,
            Temoin = temoin,
        };
    }

    /// <summary>
    /// La cause d'un gel, prouvee et non devinee (memes mots qu'Autowin) :
    /// <list type="bullet">
    /// <item>« boucle-tenue » : le fil de l'interface a brule le CPU -- notre code calculait ;</item>
    /// <item>« process-prive-de-cpu » : ni lui ni le fil de garde n'ont tourne -- machine saturee, mise en veille ;</item>
    /// <item>« entree-sortie-bloquante » : le fil de garde etait a l'heure, l'interface ne calculait pas -- elle ATTENDAIT
    /// (fichier, reseau, verrou, .Result) : c'est notre code aussi.</item>
    /// </list>
    /// </summary>
    public static string Classer(int blocageMs, int cpuMs, int retardTemoinMs)
    {
        if (blocageMs <= 0 || cpuMs >= blocageMs * PartCpuImputable) return "boucle-tenue";
        if (retardTemoinMs >= blocageMs * PartTemoinEnRetard) return "process-prive-de-cpu";
        return "entree-sortie-bloquante";
    }

    // ---------------------------------------------------------------------------------------------
    // La page : ses taches longues (web/src/sondeGels.ts)
    // ---------------------------------------------------------------------------------------------

    /// <summary>Une tache longue de la page, telle que web/src/sondeGels.ts l'envoie.</summary>
    public sealed record TacheLongue(string? Ts, double DureeMs, double? BloquantMs, string? Ile, string? Ecran,
                                     ScriptLong[]? Scripts);

    /// <summary>Un script qui a tourne pendant la tache longue (long-animation-frame), le plus long d'abord.</summary>
    public sealed record ScriptLong(string? Fonction, string? Source, string? Invocateur, double DureeMs);

    /// <summary>
    /// Les taches longues de la page, envoyees par lots. Nommees par le script qui a dure le plus (sa fonction, sinon ce
    /// qui l'a lance), sinon par l'ecran monte : « renderer:&lt;nom&gt; », la famille « rendu » d'Autowin.
    /// </summary>
    [JSInvokable("SondeGels.Page")]
    public static void Page(TacheLongue[] taches)
    {
        if (journal is null || taches is null) return;
        foreach (var t in taches.Take(50))
        {
            if (t is null || t.DureeMs < SeuilMs) continue;
            var scripts = (t.Scripts ?? []).Where(s => s is not null).OrderByDescending(s => s.DureeMs).Take(5).ToArray();
            var tete = scripts.FirstOrDefault();
            var nom = NomDeTache(Borner(tete?.Fonction), Borner(tete?.Invocateur), Borner(t.Ecran) ?? Borner(t.Ile));
            Ecrire(new LigneGel
            {
                Ts = DateTimeOffset.TryParse(t.Ts, out var ts) ? ts.ToUniversalTime().ToString("o") : Maintenant(),
                BlocageMs = (int)Math.Round(t.DureeMs),
                Operation = "renderer:" + nom,
                BloquantMs = t.BloquantMs is { } b ? (int)Math.Round(b) : null,
                Ile = Borner(t.Ile),
                Ecran = Borner(t.Ecran),
                Appelant = tete is null ? null : $"{Borner(tete.Fonction) ?? "?"} @ {Borner(tete.Source) ?? "?"}",
                Scripts = scripts.Length == 0 ? null : scripts
                    .Select(s => new ScriptLong(Borner(s.Fonction), Borner(s.Source), Borner(s.Invocateur), Math.Round(s.DureeMs)))
                    .ToArray(),
            });
        }
    }

    /// <summary>
    /// Les fonctions du MOTEUR de React (son ordonnanceur, sa distribution des evenements) : en developpement, ce sont elles
    /// que le navigateur nomme pour presque toute tache longue (mesure du 19/12/2026 : 5 sur 6, « performWorkUntilDeadline »).
    /// Elles ne disent pas quel ecran coutait : la tache prend alors le nom de l'ecran affiche.
    /// </summary>
    private static readonly HashSet<string> MoteurReact = new(StringComparer.Ordinal)
    {
        "performWorkUntilDeadline", "flushWork", "workLoop", "workLoopSync", "workLoopConcurrent", "performWorkOnRoot",
        "dispatchEvent", "dispatchDiscreteEvent", "dispatchContinuousEvent", "batchedUpdates",
    };

    /// <summary>Le nom d'une tache longue : la fonction qui a dure, sinon l'ecran affiche (« FACT (React) »), sinon ce qui l'a lancee.</summary>
    public static string NomDeTache(string? fonction, string? invocateur, string? ecran)
    {
        if (fonction is not null && !MoteurReact.Contains(fonction)) return fonction;
        if (ecran is not null) return fonction is null ? ecran : ecran + " (React)";
        return fonction ?? invocateur ?? "tache-longue";
    }

    /// <summary>Le processus de la page ne repond plus, ou a disparu (PageWeb, CoreWebView2.ProcessFailed).</summary>
    public static void PageEnEchec(string sorte, string? raison)
    {
        if (journal is null) return;
        Ecrire(new LigneGel
        {
            Ts = Maintenant(),
            BlocageMs = 0,
            Operation = "renderer:processus-" + sorte,
            Temoin = "page-" + sorte,
            Raison = Borner(raison),
        });
    }

    private static string? Borner(string? texte)
        => string.IsNullOrWhiteSpace(texte) ? null : texte.Length <= 160 ? texte : texte[..160];

    // ---------------------------------------------------------------------------------------------
    // Le journal : une file, videe par le fil de garde -- jamais une ecriture disque sur le fil de l'interface
    // ---------------------------------------------------------------------------------------------

    private static void Ecrire(LigneGel ligne)
    {
        if (journal is null) return;
        ligne.Pid = Environment.ProcessId;
        AEcrire.Enqueue(JsonSerializer.Serialize(ligne, Json));
    }

    /// <summary>Ecrit les lignes en attente. Appele par le fil de garde a chaque battement (et par les bancs).</summary>
    public static void Vider()
    {
        if (journal is not { } chemin || AEcrire.IsEmpty) return;
        lock (AEcrire)
        {
            var lignes = new List<string>();
            while (AEcrire.TryDequeue(out var l)) lignes.Add(l);
            if (lignes.Count == 0) return;
            try
            {
                using var flux = new FileStream(chemin, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
                using var ecrivain = new StreamWriter(flux, new System.Text.UTF8Encoding(false));
                foreach (var l in lignes) ecrivain.WriteLine(l);
            }
            catch (Exception erreur) when (erreur is IOException or UnauthorizedAccessException)
            {
                Debug.WriteLine($"[gels] ecriture impossible : {erreur.Message}");
            }
        }
    }

    private static string Maintenant() => DateTimeOffset.UtcNow.ToString("o");

    /// <summary>Une ligne de gels.jsonl : les noms d'Autowin (gel-detector.ts), les champs vides omis.</summary>
    private sealed class LigneGel
    {
        [JsonPropertyName("ts")] public string Ts { get; init; } = "";
        [JsonPropertyName("blocageMs")] public int BlocageMs { get; init; }
        [JsonPropertyName("operation")] public string Operation { get; init; } = "inconnu";
        [JsonPropertyName("cause")] public string? Cause { get; init; }
        [JsonPropertyName("cpuMs")] public int? CpuMs { get; init; }
        [JsonPropertyName("appelant")] public string? Appelant { get; init; }
        [JsonPropertyName("operations")] public string[]? Operations { get; init; }
        [JsonPropertyName("bloquantMs")] public int? BloquantMs { get; init; }
        [JsonPropertyName("ile")] public string? Ile { get; init; }
        [JsonPropertyName("ecran")] public string? Ecran { get; init; }
        [JsonPropertyName("scripts")] public ScriptLong[]? Scripts { get; init; }
        [JsonPropertyName("temoin")] public string? Temoin { get; init; }
        [JsonPropertyName("raison")] public string? Raison { get; init; }
        [JsonPropertyName("version")] public string? Version { get; init; }
        [JsonPropertyName("pid")] public int Pid { get; set; }
    }

    // ---------------------------------------------------------------------------------------------
    // Le temps CPU du fil de l'interface (kernel32) : la preuve « calcul » contre « attente »
    // ---------------------------------------------------------------------------------------------

    private const uint ThreadQueryLimitedInformation = 0x0800;

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern Microsoft.Win32.SafeHandles.SafeWaitHandle OpenThread(uint acces, bool heriter, uint id);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetThreadTimes(Microsoft.Win32.SafeHandles.SafeWaitHandle fil, out long creation,
                                              out long sortie, out long noyau, out long utilisateur);

    /// <summary>Temps CPU cumule du fil (noyau + utilisateur), en ticks de 100 ns ; 0 si illisible (la cause penche alors
    /// vers « attente » : une sonde aveugle n'accuse pas le calcul).</summary>
    private static long CpuDuFil(Microsoft.Win32.SafeHandles.SafeWaitHandle poignee)
        => !poignee.IsInvalid && GetThreadTimes(poignee, out _, out _, out var noyau, out var utilisateur) ? noyau + utilisateur : 0;
}
