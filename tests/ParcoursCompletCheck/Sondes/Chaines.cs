using System.Collections.Concurrent;
using System.Security.Cryptography;
using Microsoft.Extensions.DependencyInjection;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.Chaines;
using RigV3Desktop.Pont;

namespace ParcoursCompletCheck;

/// <summary>
/// « Certification NF525 » (PROC_CERTIF, Pont/EcranChaines.cs) : « Contrôler » l'intégrité et la séquence des 7 chaînes signées (SOC-018
/// CA04, Serveur/Socle/Chaines/ControleIntegrite.cs), joué par le pont (ControlerAsync) puis relu par le pont (l'état et le bilan affichés).
/// Comparé à un SELECT : chaque chaîne contrôlée a autant de maillons que sa table (soc.FactureSignee, soc.EncaissementSigne,
/// soc.GrandTotalFactures, soc.GrandTotalEncaissements, soc.DuplicataSigne, soc.EvenementTechnique), et aucun événement n'attend plus sa
/// signature après le contrôle (il signe d'abord ceux en attente, comme le job de la V2).
///
/// LE REFUS D'ABORD : sur des chaînes fermées (aucune soc.Certification), le contrôle est refusé (409) et n'écrit rien.
/// PUIS L'OUVERTURE, comme au passage d'un greffe : POST RoutesChaines.Ouverture par un agent Amitel (parcours.lecteur), qui crée la clé du
/// greffe et le premier maillon (événement 260). Cette clé vient du coffre du serveur : sans <see cref="CoffreMemoireBanc"/> inscrit par le
/// banc (Program.cs, avant ServeurRig), le serveur en mémoire prendrait celui de production (CoffreClesCng, ModuleChaines.cs:26-30 : « Un banc
/// inscrit la sienne avant (TryAdd) : jamais de clé de banc dans le profil de la personne qui le lance »). La sonde n'ouvre alors RIEN et la
/// ligne reste rouge, cause dite.
/// </summary>
public sealed class SondeChaines : ISondeEcran
{
    private static readonly (string Code, string Table)[] Tables =
    [
        ("FAC", "soc.FactureSignee"), ("ENC", "soc.EncaissementSigne"), ("GTF", "soc.GrandTotalFactures"), ("GTE", "soc.GrandTotalEncaissements"),
        ("DUP", "soc.DuplicataSigne"), ("JNP", "soc.EvenementTechnique WHERE Chaine = 'JNP'"), ("JP", "soc.EvenementTechnique WHERE Chaine = 'JP'"),
    ];

    /// <summary>L'agent Amitel du banc (Program.cs : EstAmitel = 1), seul admis à ouvrir les chaînes.</summary>
    private const string Amitel = "parcours.lecteur";

    public string Code => "PROC_CERTIF";

    public async Task<PreuveSonde> GesteAsync(ContexteSonde c)
    {
        var client = c.ClientDe(JeuComptable.Agent);
        if (await c.Valeur("SELECT COUNT(*) FROM soc.Certification") == "0")
        {
            var fermees = await EcranChaines.ControlerAsync(client, c.Greffe, new FiltreJournal(null, null, null, null));
            if (fermees.Controle is not null || !fermees.Echec)
                return new(false, false, $"Contrôler des chaînes fermées n'a pas été refusé : « {fermees.Message} » ({fermees.Mode}).");
            if (!CoffreMemoireBanc.Inscrit)
                return new(false, false, $"Contrôler les chaînes fermées : refusé « {fermees.Message} ». Les ouvrir créerait la clé du greffe dans le " +
                                         "profil Windows : le banc doit inscrire CoffreMemoireBanc.Inscrire(s.Services) avant ServeurRig (Program.cs).");
            await c.ClientDe(Amitel).EnvoyerAsync<object, EtatCertification>(RoutesChaines.Pour(RoutesChaines.Ouverture, c.Greffe), new { });
        }
        var vue = await EcranChaines.ControlerAsync(client, c.Greffe, new FiltreJournal(null, null, null, null));
        if (vue.Controle is not { } bilan)
            return new(false, false, $"Contrôler les chaînes joué par le pont : {(vue.Echec ? "refusé" : "sans bilan")} « {vue.Message} » ({vue.Mode}).");
        var ecarts = new List<string>();
        foreach (var (code, table) in Tables)
        {
            var enBase = await c.Valeur($"SELECT COUNT(*) FROM {table}");
            var controlee = bilan.Chaines.FirstOrDefault(x => x.Code == code);
            if (controlee is null || controlee.Maillons.ToString() != enBase) ecarts.Add($"{code} : {controlee?.Maillons} maillon(s) contrôlé(s), {enBase} en base");
        }
        var enAttente = await c.Valeur("SELECT COUNT(*) FROM soc.EvenementTechnique WHERE Seq IS NULL");
        var preuve = $"« {vue.Message} » ; {bilan.Chaines.Sum(x => x.Maillons)} maillon(s) dans {bilan.Chaines.Length} chaîne(s), {bilan.SigneesAvant} signé(s) avant, " +
                     $"{vue.Etat?.EnAttente} en attente relu(s) par le pont, {enAttente} en base";
        return vue.Mode == "serveur" && bilan.Integre && bilan.ValeurProbante && ecarts.Count == 0 && vue.Etat is { EnAttente: 0 } && enAttente == "0"
            ? new(true, true, $"Contrôler les chaînes fait, relu par le pont : {preuve}")
            : new(true, false, $"Contrôler les chaînes rendu, mais relu faux : {preuve}{(ecarts.Count > 0 ? " ; " + string.Join(", ", ecarts) : "")}");
    }
}

/// <summary>
/// La clé de signature du banc : en mémoire, une par greffe, jamais dans le magasin de clés de la personne qui lance le banc (comme
/// CoffreMemoire de tests/SocleChainesCheck et CoffreMemoireBanc de tests/RecopieRetourCheck). Le banc l'inscrit AVANT les modules du
/// serveur (ServeurRig.Construire, réglages « avant ») : le TryAdd de ModuleChaines garde alors celle-ci.
/// </summary>
public sealed class CoffreMemoireBanc : ICoffreCles
{
    private readonly ConcurrentDictionary<string, ECDsa> cles = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Vrai une fois inscrit dans les services du serveur du banc : la sonde n'ouvre les chaînes qu'à cette condition.</summary>
    public static bool Inscrit { get; private set; }

    public static void Inscrire(IServiceCollection services)
    {
        services.AddSingleton<ICoffreCles>(new CoffreMemoireBanc());
        Inscrit = true;
    }

    public ECDsa CleDuGreffe(string codeGreffe) => cles.GetOrAdd(codeGreffe, _ => ECDsa.Create(ECCurve.NamedCurves.nistP256));

    public string Conteneur(string codeGreffe) => $"memoire du banc ParcoursCompletCheck ({codeGreffe})";
}
