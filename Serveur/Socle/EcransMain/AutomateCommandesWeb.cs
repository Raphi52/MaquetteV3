using System.Collections.Concurrent;
using System.Data;
using System.Globalization;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Numerotation.Compteur;
using RigV3.Serveur.Socle.Comptes;
using RigV3.Serveur.Socle.Courriels;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;
using RigV3Desktop;

namespace RigV3.Serveur.Socle.EcransMain;

/// <summary>Le passage de l'automate sur une commande : réussi (validée par lui) ou raté (laissée à traiter), avec sa raison ;
/// <c>DejaNote</c> : raté pour la MÊME raison que son passage précédent, rien n'est réécrit au journal ; <c>Avertissement</c> : validée,
/// mais Valider a dit, comme à l'agent, que ses documents n'ont pas été édités ou son mail pas demandé (sa raison est ce message).</summary>
public sealed record PassageAutomate(int Commande, string Reference, string Famille, bool Reussi, string Raison, bool DejaNote = false,
                                     bool Avertissement = false);

/// <summary>Une passe de l'automate sur un greffe : allumé ou non, ses passages, et le message qui les résume.</summary>
public sealed record BilanAutomate(string Greffe, bool Allume, PassageAutomate[] Passages, int Erreurs, string Message)
{
    /// <summary>Une commande n'a pas pu être traitée, ou une validation n'a pas édité ses documents (ou demandé son mail) : personne ne
    /// regarde l'écran pendant une passe, son bilan le dit en avertissement.</summary>
    public bool Avertissement => Erreurs > 0 || Passages.Any(p => p.Avertissement);
}

/// <summary>Le DERNIER passage noté pour une commande (soc.Journal) : quand, sa famille (CMDWB_FAMILLE et son libellé), réussi ou
/// raté, la raison, et combien de dossiers le rapprochement a trouvés (1 = rapprochement direct).</summary>
public sealed record PassageLu(long Id, DateTime InstantUtc, int Commande, string Reference, int CodeFamille, string Famille, bool Reussi,
                               string Raison, int Candidats);

/// <summary>
/// L'AUTOMATE DES COMMANDES WEB (plan « Commandes web : automate de traitement + écrans réussies / ratées / manuelles », lot 1,
/// 03/12/2026) : il traite SEUL les commandes à traiter (CMDWB_ETAT = 'A') reçues d'Infogreffe ou du site local (origines IG et SL ;
/// jamais une saisie au guichet, MAN), comme un agent qui laisserait à l'écran tous les choix proposés :
///   1. LE RAPPROCHEMENT DIRECT : la recherche du débiteur ou du dossier de l'écran (EcranCommandesWeb.RechercherAsync, le SIREN puis la
///      raison sociale, sur LectureEntreprisesRequi) ; un SEUL dossier trouvé est retenu (TraitementCommandes.EstRapprochementDirect),
///      aucun ou plusieurs : rien n'est retenu ;
///   2. LES CHOIX PAR DÉFAUT de l'écran (SessionCommandesWeb.ChoixCommande.ParDefaut) : les types reçus cochés, une de chaque ; un
///      certificat de non-faillite pour une commande de faillite (zéro s'il est bloqué sur le dossier retenu) ; les documents délivrés
///      par mail au modèle du greffe quand il les envoie d'office (EscalierCommande.EnvoisParDefaut) ;
///   3. LA RÈGLE QUI FERME VALIDER, la même que l'écran (Metier/EscalierCommande.cs) : s'il manque quelque chose, la commande RESTE À
///      TRAITER et le passage est noté RATÉ avec ce qui manque, mot pour mot ; sinon il joue LA MÊME écriture que le geste Valider
///      (EcritureCommandesWeb.ValiderAsync, éditions et mails compris), dans la transaction et le journal des gestes du socle, au nom de
///      SON compte (<see cref="CompteWindows"/>, « Automate des commandes web » : la demande de la validation le porte en
///      DMND_NOM_UTILISATEUR ; sans identifiant RIG v2, CMDWB_ID_UTLST reste vide comme pour un agent qui n'en a pas). Un refus de
///      Valider est noté RATÉ avec son message. Une validation écrite avec l'avertissement de Valider (documents non édités, mail non
///      demandé : « Éditez-les depuis RIG V2 ») est RÉUSSIE comme chez l'agent, et le bilan de la passe la compte à part, en avertissement.
/// LE JOURNAL DES PASSAGES est le journal des gestes du socle (soc.Journal), sans table neuve : une ligne par passage, écran
/// <see cref="Ecran"/>, famille « demande », l'objet la commande (IdObjet = son identifiant), « a validé » (réussi) ou « a ouvert »
/// (raté), et en Apres { reussi, famille, codeFamille, reference, raison, candidats }. Une ligne réussie est écrite DANS la transaction de la
/// validation. Un raté pour la même raison que le passage précédent n'est pas réécrit : le journal est en ajout seul et gardé six ans,
/// une passe toutes les dix minutes y empilerait la même ligne. L'écran les relit par <see cref="LirePassagesAsync"/>.
/// ÉTEINT PAR DÉFAUT : il ne passe que sur un greffe dont le réglage <see cref="Reglage"/> vaut « 1 » (soc.Reglage) ; absent ou autre,
/// il ne lit pas les commandes et n'écrit rien. Allumé, il passe toutes les <see cref="CleMinutes"/> minutes (10 par défaut), et la route
/// « Lancer l'automate » (RoutesTraitementCommandesWeb.LancerAutomate, ModuleCommandesWeb.cs) en LANCE une tout de suite
/// (<see cref="Lancer"/>) : la route répond aussitôt, la passe tourne sur le serveur jusqu'à sa fin (une passe dure 0,2 s par commande,
/// mesuré sur la copie de dev le 03/12/2026 : l'attendre dans la requête faisait dépasser le délai de l'application dès 150 commandes, et
/// l'abandon de la requête annulait la passe) ; seul l'arrêt du serveur l'interrompt. Deux passes sur un même greffe se suivent, jamais en
/// même temps ; « Lancer l'automate » pendant une passe n'en lance pas une seconde. L'écran suit la passe par <see cref="Etat"/>.
/// </summary>
public sealed class AutomateCommandesWeb(CatalogueGreffes catalogue, DistributeurNumeros numeros, OptionsCourriels courriels,
                                         IConfiguration configuration, ILogger<AutomateCommandesWeb> journal) : BackgroundService
{
    /// <summary>Le réglage du greffe qui l'allume : « 1 » ; absent ou autre valeur, éteint. Réglage propre à la V3, déclaré dans
    /// <see cref="ReglagesV3"/> : la route des réglages le montre et le crée, la reprise V2 le garde.</summary>
    public static ReglageV3 Reglage => ReglagesV3.AutomateCommandesWeb;

    /// <summary>La période des passes, en minutes (configuration du serveur).</summary>
    public const string CleMinutes = "CommandesWeb:AutomateMinutes";

    public const int MinutesParDefaut = 10;

    /// <summary>L'écran de ses lignes au journal des gestes, et son nom d'agent.</summary>
    public const string Ecran = "Automate des commandes web";

    /// <summary>Son compte dans la base du greffe (soc.Compte, créé au premier passage, désactivé : personne ne s'y connecte).</summary>
    public const string CompteWindows = "rigv3.automate-commandes-web";

    public static readonly string Eteint = "L'automate des commandes web est éteint pour ce greffe (réglage " + Reglage.Code + " absent ou différent de « 1 ») : "
                                 + "aucune commande n'est traitée.";

    /// <summary>L'évènement de journal d'une commande ou d'un greffe que la passe n'a pas pu traiter.</summary>
    public static readonly EventId EvenementPasseImpossible = new(51071, "AutomateCommandesWebImpossible");

    private const string VerbeReussi = "a valide", VerbeRate = "a ouvert";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly ConcurrentDictionary<string, SemaphoreSlim> verrous = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>L'état de chaque greffe : sa passe en cours, le bilan de la dernière finie. Écrit sous le verrou du greffe.</summary>
    private readonly ConcurrentDictionary<string, EtatAutomateLu> etats = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Les passes lancées par la route, en cours : l'arrêt du serveur les annule et les attend.</summary>
    private readonly ConcurrentDictionary<Task, bool> lancees = new();

    private readonly CancellationTokenSource arret = new();

    /// <summary>La passe en cours sur le greffe <paramref name="greffe"/> et le bilan de la dernière finie.</summary>
    public EtatAutomateLu Etat(string greffe) => etats.GetValueOrDefault(greffe) ?? new EtatAutomateLu(false, null, null, null, false);

    /// <summary>Une passe sur le greffe <paramref name="greffe"/>, sa base déjà ouverte : attend la passe en cours sur ce greffe.</summary>
    public async Task<BilanAutomate> PasserAsync(string greffe, SqlConnection baseGreffe, CancellationToken ct)
    {
        var verrou = verrous.GetOrAdd(greffe, _ => new SemaphoreSlim(1, 1));
        await verrou.WaitAsync(ct);
        try
        {
            Commencer(greffe);
            return await PasserCommenceeAsync(greffe, baseGreffe, ct);
        }
        finally { verrou.Release(); }
    }

    /// <summary>
    /// « Lancer l'automate » : une passe sur le greffe <paramref name="greffe"/>, LANCÉE sur le serveur et non attendue -- elle ouvre sa
    /// propre base et ne dépend que de l'arrêt du serveur, jamais de la requête qui l'a demandée. Une passe déjà en cours sur ce greffe (la
    /// passe régulière, ou un autre poste) : rien n'est lancé, son état est rendu (<c>Lancee</c> faux). L'état rendu dit la passe en cours
    /// dès le retour : l'écran qui relit <see cref="Etat"/> ne la voit jamais « finie » avant qu'elle ait commencé.
    /// </summary>
    public EtatAutomateLu Lancer(string greffe)
    {
        var verrou = verrous.GetOrAdd(greffe, _ => new SemaphoreSlim(1, 1));
        // Le verrou tenu : une passe tient le greffe (ou va noter son début) -- en cours, quel que soit l'état noté.
        if (!verrou.Wait(0)) return Etat(greffe) with { EnCours = true };
        Commencer(greffe);
        var passe = Task.Run(async () =>
        {
            try
            {
                await using var cn = await catalogue.OuvrirBaseV3Async(greffe, arret.Token);
                await PasserCommenceeAsync(greffe, cn, arret.Token);
            }
            catch (OperationCanceledException) when (arret.IsCancellationRequested)
            {
                Finir(greffe, "La passe de l'automate a été interrompue par l'arrêt du serveur ; la passe régulière reprendra les commandes.", true);
            }
            catch (Exception e)
            {
                // La base injoignable (ou toute panne avant la passe) : notée au journal du serveur, et dans le bilan que l'écran lit.
                journal.LogError(EvenementPasseImpossible, e, "Automate des commandes web, greffe {Greffe} : {Cause}", greffe, e.Message);
                if (Etat(greffe).EnCours) Finir(greffe, $"La passe de l'automate n'a pas pu se faire : {e.Message}", true);
            }
            finally { verrou.Release(); }
        });
        lancees[passe] = true;
        _ = passe.ContinueWith(t => lancees.TryRemove(t, out _), TaskScheduler.Default);
        return Etat(greffe) with { Lancee = true };
    }

    private void Commencer(string greffe)
        => etats.AddOrUpdate(greffe, _ => new EtatAutomateLu(true, DateTime.UtcNow, null, null, false),
                             (_, avant) => avant with { EnCours = true, DebutUtc = DateTime.UtcNow, Lancee = false });

    private void Finir(string greffe, string bilan, bool avertissement)
        => etats[greffe] = Etat(greffe) with { EnCours = false, FinUtc = DateTime.UtcNow, Bilan = bilan, Avertissement = avertissement };

    /// <summary>La passe, son début déjà noté et le verrou du greffe tenu : son bilan est noté à sa fin, comme sa panne.</summary>
    private async Task<BilanAutomate> PasserCommenceeAsync(string greffe, SqlConnection baseGreffe, CancellationToken ct)
    {
        BilanAutomate? bilan = null;
        try
        {
            return bilan = await PasserAsync(baseGreffe, greffe, courriels.Production, numeros, () => DateTime.Now,
                (id, e) => journal.LogError(EvenementPasseImpossible, e, "Automate des commandes web, greffe {Greffe}, commande {Commande} : {Cause}",
                                            greffe, id, e.Message), ct);
        }
        finally
        {
            if (bilan is not null) Finir(greffe, bilan.Message, bilan.Avertissement);
            else Finir(greffe, "La passe de l'automate s'est arrêtée en cours de route (voir le journal du serveur) : ce qu'elle a validé "
                               + "l'est vraiment, les autres commandes restent à traiter.", true);
        }
    }

    /// <summary>L'arrêt du serveur annule les passes lancées par la route et les attend (leur transaction en cours est annulée).</summary>
    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await arret.CancelAsync();
        await base.StopAsync(cancellationToken);
        try { await Task.WhenAll(lancees.Keys).WaitAsync(cancellationToken); }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Le délai d'arrêt de l'hôte est passé : il n'attend plus les passes (annulées, leur transaction en cours ne s'écrit pas).
        }
    }

    public override void Dispose()
    {
        arret.Dispose();
        base.Dispose();
    }

    /// <summary>
    /// LA PASSE, sur la base <paramref name="baseGreffe"/> du greffe : éteint, rien n'est lu ni écrit ; allumé, chaque commande à traiter
    /// d'Infogreffe ou du site local passe l'escalier. Une erreur imprévue sur une commande (la base, l'écriture) passe à
    /// <paramref name="signaler"/> et n'arrête pas les autres : sa transaction est annulée, rien n'est noté pour elle.
    /// </summary>
    internal static async Task<BilanAutomate> PasserAsync(SqlConnection baseGreffe, string greffe, bool production, DistributeurNumeros numeros,
                                                          Func<DateTime> maintenant, Action<int, Exception> signaler, CancellationToken ct)
    {
        if (!await AllumeAsync(baseGreffe, ct)) return new BilanAutomate(greffe, false, [], 0, Eteint);
        var aTraiter = await ATraiterAsync(baseGreffe, ct);
        if (aTraiter.Length == 0) return new BilanAutomate(greffe, true, [], 0, "Automate des commandes web : aucune commande à traiter.");

        var automate = await AgentAsync(baseGreffe, ct);
        var envois = await EnvoisCommandesWeb.LireAsync(baseGreffe, production, ct);
        var passages = new List<PassageAutomate>();
        var erreurs = 0;
        foreach (var commande in aTraiter)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                if (await TraiterAsync(baseGreffe, commande, automate, envois, numeros, maintenant(), ct) is { } passage) passages.Add(passage);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                ++erreurs;
                signaler(commande.Id, e);
            }
        }
        return new BilanAutomate(greffe, true, [.. passages], erreurs, Resumer(aTraiter.Length, passages, erreurs));
    }

    private static string Resumer(int examinees, List<PassageAutomate> passages, int erreurs)
    {
        var ratees = passages.Count(p => !p.Reussi);
        var dejaNotees = passages.Count(p => p.DejaNote);
        var sansDocuments = passages.Count(p => p.Avertissement);
        return $"Automate des commandes web : {examinees} commande(s) à traiter examinée(s), {passages.Count(p => p.Reussi)} validée(s)"
               + (sansDocuments > 0 ? $" (dont {sansDocuments} sans ses documents ou son mail : à reprendre depuis RIG V2)" : "") + ", "
               + $"{ratees} laissée(s) à traiter{(dejaNotees > 0 ? $" (dont {dejaNotees} pour la même raison qu'au passage précédent)" : "")}"
               + (erreurs > 0 ? $", {erreurs} en erreur (voir le journal du serveur)." : ".");
    }

    /// <summary>Toutes les commandes que l'automate examine : à traiter (A), reçues d'Infogreffe ou du site local -- jamais une saisie au
    /// guichet (MAN) --, sans le plafond de l'écran : il lit les plus anciennes, tous états confondus, et un greffe qui en a plus en
    /// historique n'y montrerait jamais les nouvelles. La passe et la préparation de Jarvitel (<c>PreparerAsync</c>, la route « Préparer ») les lisent ainsi.</summary>
    private static async Task<CommandeWebLue[]> ATraiterAsync(SqlConnection cn, CancellationToken ct)
        => [.. (await LectureCommandesWeb.LireAsync(cn, ct, int.MaxValue, etat: "A")).Lignes.Where(c => c.Etat == "A" && c.Origine is ("IG" or "SL"))];

    /// <summary>
    /// Ce que l'automate décide pour une commande, SANS RIEN ÉCRIRE : le rattachement, les choix par défaut, la règle qui ferme Valider et,
    /// quand rien ne manque, les valeurs du geste Valider (<paramref name="Valeurs"/>). <paramref name="Trouves"/> : les dossiers du
    /// rapprochement direct (ou le seul choisi par l'agent).
    /// </summary>
    private sealed record Preparation(CommandeWebLue Commande, string Famille, EntrepriseLue[] Trouves, EntrepriseLue? Cible, string[] Codes,
                                      string[] Documents, EnvoiDocument[] Envois, (string Nom, string? Manque)[] Marches, string? Manque,
                                      Dictionary<string, string>? Valeurs);

    /// <summary>
    /// LA PRÉPARATION D'UNE COMMANDE, la même pour la passe et pour Jarvitel (lot 2 du plan « Jarvitel agit dans RIG », 18/12/2026) : rien
    /// n'est écrit. <paramref name="choisi"/> : le dossier (ou le non-inscrit) que l'agent a choisi à la place du rapprochement direct ;
    /// l'automate n'en choisit jamais (null).
    /// </summary>
    private static async Task<Preparation> PreparerAsync(SqlConnection cn, CommandeWebLue c, EnvoisCommandesWebLus envois, EntrepriseLue? choisi,
                                                         CancellationToken ct)
    {
        var groupe = EscalierCommande.GroupeFamille(c.Famille);
        var famille = EscalierCommande.LibelleFamille(c.Famille);

        // 1. Le rapprochement direct : un seul dossier possible -- ou celui que l'agent a choisi.
        var trouves = choisi is not null ? [choisi] : await RapprocherAsync(cn, c.Siren, c.Denomination, ct);
        var cible = trouves.Length == 1 ? trouves[0] : null;

        // 2. Les choix par défaut de l'écran : les types reçus (ceux qui ont une case), tous cochés, une de chaque ; un certificat de
        //    non-faillite, à zéro s'il est bloqué sur le dossier retenu ; aucun sous-type de non-opposition (il n'est pas lu en base).
        //    Le rapprochement direct ne trouve que des dossiers RCS (NonInscrit faux) : seul un choix de l'agent retient un non-inscrit.
        var codes = (c.Types ?? []).SelectMany(t => t.CodesRig).Where(code => EscalierCommande.CasePour(code) is not null)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var cases = codes.Select(code => EscalierCommande.CasePour(code)!).Distinct(StringComparer.Ordinal).Count();
        var nonInscrit = cible?.NonInscrit ?? false;
        var nonFailliteBloque = cible is not null
            && EscalierCommande.BlocageNonFaillite(cible.ProcedureCollective, cible.Radie, nonInscrit, aSiege: true) is not null;
        string[] documents = groupe switch
        {
            GroupeEscalier.EtatEndettement when cases > 0 => [EscalierCommande.DocumentEtat],
            GroupeEscalier.Faillite when !nonFailliteBloque => [EscalierCommande.DocumentNonFaillite],
            _ => [],
        };

        // 3. La règle qui ferme Valider.
        var entree = new EntreeEscalier(groupe, DossierRetenu: cible is not null, Produits: documents.Length,
            TypesCoches: cases, CertificatChoisi: groupe == GroupeEscalier.Faillite, CertificatDOpposition: false, SousTypesCoches: 0,
            EnBase: true, c.FluxIllisible, TypesRecus: cases);
        var manque = EscalierCommande.Manque(entree);
        var marches = EscalierCommande.Marches(entree);
        if (manque is not null) return new Preparation(c, famille, trouves, cible, codes, documents, [], marches, manque, null);

        var valeurs = new Dictionary<string, string>
        {
            [nonInscrit ? RoutesTraitementCommandesWeb.ChampNonInscrit : RoutesTraitementCommandesWeb.ChampDossier]
                = cible!.Id.ToString(CultureInfo.InvariantCulture),
        };
        if (groupe == GroupeEscalier.EtatEndettement)
        {
            valeurs[RoutesTraitementCommandesWeb.ChampTypes] = string.Join(",", codes);
            valeurs[RoutesTraitementCommandesWeb.ChampQuantite] = "1";
        }
        else
        {
            valeurs[RoutesTraitementCommandesWeb.ChampCertificats] = "NonFaillite=1;NonRcs=0;NonRsac=0";
            valeurs[RoutesTraitementCommandesWeb.ChampCertificatDeFaillite] = "0";
        }
        var mails = EscalierCommande.EnvoisParDefaut([.. documents, EscalierCommande.DocumentLettre], envois, nonInscrit).ToArray();
        if (mails.Length > 0)
        {
            valeurs[RoutesEnvoisCommandesWeb.ChampAdresseMail] = c.Email.Trim();
            valeurs[RoutesEnvoisCommandesWeb.ChampEnvois] = JsonSerializer.Serialize(mails, Json);
        }
        return new Preparation(c, famille, trouves, cible, codes, documents, mails, marches, null, valeurs);
    }

    /// <summary>
    /// « Préparer » (RoutesTraitementCommandesWeb.Preparer) : ce que la passe ferait des commandes <c>Commandes</c> -- la MÊME préparation
    /// (<c>PreparerAsync</c> d'une commande), sur les mêmes
    /// commandes (<see cref="ATraiterAsync"/>) --, avec à la place du rapprochement direct les dossiers que l'agent a choisis
    /// (<c>Rattachements</c>). RIEN n'est écrit ni noté au journal, et le réglage de l'automate n'y est pas lu : c'est l'agent qui validera,
    /// par le geste Valider, avec les valeurs rendues. Une commande hors de la passe (plus à traiter, saisie au guichet, inconnue) le dit
    /// (<see cref="HorsDeLaPasse"/>), comme un dossier choisi introuvable (<see cref="ChoixIntrouvable"/>).
    /// </summary>
    internal static async Task<CommandesPreparees> PreparerAsync(SqlConnection cn, PreparationCommandesWeb demande, bool production, CancellationToken ct)
    {
        var aTraiter = (await ATraiterAsync(cn, ct)).ToDictionary(c => c.Id);
        var envois = await EnvoisCommandesWeb.LireAsync(cn, production, ct);
        var rattachements = new Dictionary<int, RattachementCommandeWeb>();
        foreach (var r in demande.Rattachements ?? []) rattachements[r.Commande] = r;
        var choisis = rattachements.Count == 0 ? []
            : await LectureEntreprisesRequi.LireParIdsAsync(cn, [.. rattachements.Values.Select(r => (r.NonInscrit, r.Dossier)).Distinct()], ct);
        var preparees = new List<CommandePreparee>();
        foreach (var id in (demande.Commandes ?? []).Distinct())
        {
            ct.ThrowIfCancellationRequested();
            if (!aTraiter.TryGetValue(id, out var c))
            {
                preparees.Add(new CommandePreparee(id, "", "", 0, null, false, [], [], [], HorsDeLaPasse, [], null));
                continue;
            }
            EntrepriseLue? choisi = null;
            if (rattachements.TryGetValue(id, out var r)
                && (choisi = choisis.FirstOrDefault(e => e.Id == r.Dossier && e.NonInscrit == r.NonInscrit)) is null)
            {
                preparees.Add(new CommandePreparee(id, c.Reference, EscalierCommande.LibelleFamille(c.Famille), 0, null, true, [], [], [],
                                                   ChoixIntrouvable, [], null));
                continue;
            }
            var p = await PreparerAsync(cn, c, envois, choisi, ct);
            preparees.Add(new CommandePreparee(id, c.Reference, p.Famille, p.Trouves.Length, p.Cible, choisi is not null, p.Codes, p.Documents,
                                               p.Envois, p.Manque, [.. p.Marches.Select(m => new MarcheValider(m.Nom, m.Manque))], p.Valeurs));
        }
        return new CommandesPreparees([.. preparees], envois.Imprimante);
    }

    /// <summary>Une commande que la passe n'examine pas : plus à traiter, saisie au guichet, ou inconnue.</summary>
    public const string HorsDeLaPasse = "Cette commande n'est pas à traiter par l'automate : elle n'est plus « à traiter », c'est une saisie au "
                                        + "guichet, ou elle n'existe plus.";

    /// <summary>Le dossier (ou le non-inscrit) choisi pour la commande n'est pas dans la base du greffe.</summary>
    public const string ChoixIntrouvable = "Le dossier choisi pour cette commande n'est pas dans la base du greffe : choisissez-en un parmi les "
                                           + "propositions.";

    /// <summary>Le passage sur une commande ; null quand elle n'est plus à traiter (traitée entre-temps, sur un autre poste).</summary>
    private static async Task<PassageAutomate?> TraiterAsync(SqlConnection cn, CommandeWebLue c, Appelant automate, EnvoisCommandesWebLus envois,
                                                            DistributeurNumeros numeros, DateTime maintenant, CancellationToken ct)
    {
        // 1 à 3 : le rapprochement direct, les choix par défaut, la règle qui ferme Valider (PreparerAsync, partagée avec Jarvitel).
        var p = await PreparerAsync(cn, c, envois, choisi: null, ct);
        var (famille, trouves) = (p.Famille, p.Trouves);
        if (p.Manque is { } manque) return await NoterRateAsync(cn, automate, c, famille, manque, trouves.Length, ct);

        // La même écriture que le geste Valider ; le passage réussi s'écrit dans SA transaction.
        var geste = new GesteEcran(TypeGeste.Decider, [c.Id.ToString(CultureInfo.InvariantCulture)], p.Valeurs!) { Nom = "Valider" };
        var resultat = await EcrivainsEcrans.JouerAsync(EcritureCommandesWeb.Ecran, nameof(AutomateCommandesWeb), async (g, jeton) =>
        {
            var issue = await EcritureCommandesWeb.ValiderAsync(g, jeton);
            if (issue is IssueGeste.Fait fait)
                await NoterAsync(g.Base, g.Transaction, g.Agent, c, famille, true, fait.Message, trouves.Length, jeton);
            return issue;
        }, cn, geste, automate, maintenant, numeros, ct);
        // Validée mais documents non édités (ou mail non demandé) : écrite comme chez l'agent, et l'avertissement de Valider gardé pour le bilan.
        // fix-ok: mesure du 03/12/2026 (banc CommandesWebCheck, partie I2, rouge avant) -- une non-faillite sans flux : l'agent lit
        // « ses documents n'ont pas été édités », l'automate ne lisait que resultat.Fait et rendait « 1 validée(s) » sans avertissement.
        if (resultat.Fait) return new PassageAutomate(c.Id, c.Reference, famille, true, resultat.Message, Avertissement: resultat.Avertissement);
        // Traitée entre-temps (ou disparue) : elle n'est plus à traiter, il n'y a rien à noter.
        if (resultat.Message is EcritureCommandesWeb.DejaTraitee or EcritureCommandesWeb.Introuvable) return null;
        return await NoterRateAsync(cn, automate, c, famille, resultat.Message, trouves.Length, ct);
    }

    /// <summary>
    /// La recherche du débiteur ou du dossier concerné de l'écran (EcranCommandesWeb.RechercherAsync) : le SIREN d'abord (seulement des
    /// chiffres, neuf au plus), la raison sociale ensuite, dossiers radiés compris, à la limite de l'écran (50).
    /// </summary>
    private static async Task<EntrepriseLue[]> RapprocherAsync(SqlConnection cn, string siren, string raison, CancellationToken ct)
    {
        const int limite = LectureEntreprisesRequi.LimiteMin;
        var brut = siren.Trim();
        var chiffres = new string([.. brut.Where(char.IsAsciiDigit)]);
        if (chiffres.Length > 0 && chiffres.Length == brut.Replace(" ", "").Length && chiffres.Length <= 9)
        {
            var parSiren = await LectureEntreprisesRequi.LireAsync(cn, new RechercheEntreprises("", chiffres, "", "", "", "", true, limite), ct);
            if (parSiren.Lignes.Length > 0) return parSiren.Lignes;
        }
        if (string.IsNullOrWhiteSpace(raison)) return [];
        return (await LectureEntreprisesRequi.LireAsync(cn, new RechercheEntreprises(raison.Trim(), "", "", "", "", "", true, limite), ct)).Lignes;
    }

    /// <summary>Note un passage RATÉ, sauf s'il l'est déjà pour la même raison au passage précédent.</summary>
    private static async Task<PassageAutomate> NoterRateAsync(SqlConnection cn, Appelant automate, CommandeWebLue c, string famille, string raison,
                                                              int candidats, CancellationToken ct)
    {
        await using var tx = (SqlTransaction)await cn.BeginTransactionAsync(ct);
        if (await DernierAsync(cn, tx, c.Id, ct) is { Reussi: false } dernier && dernier.Raison == raison)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return new PassageAutomate(c.Id, c.Reference, famille, false, raison, DejaNote: true);
        }
        await NoterAsync(cn, tx, automate, c, famille, false, raison, candidats, ct);
        await tx.CommitAsync(ct);
        return new PassageAutomate(c.Id, c.Reference, famille, false, raison);
    }

    private static Task NoterAsync(SqlConnection cn, SqlTransaction tx, Appelant automate, CommandeWebLue c, string famille, bool reussi,
                                   string raison, int candidats, CancellationToken ct)
        => JournalGestes.EcrireAsync(cn, tx, automate, Ecran, "demande",
                                     $"la commande web {(c.Reference.Length > 0 ? c.Reference : c.Id.ToString(CultureInfo.InvariantCulture))}",
                                     c.Id.ToString(CultureInfo.InvariantCulture), reussi ? VerbeReussi : VerbeRate, null,
                                     new { Reussi = reussi, Famille = famille, CodeFamille = c.Famille, c.Reference, Raison = raison, Candidats = candidats }, ct);

    /// <summary>LE DERNIER PASSAGE sur chaque commande, en SQL (paramètre @ecran = <see cref="Ecran"/>) : une table dérivée que
    /// <see cref="LirePassagesAsync"/> lit, et que la lecture de l'écran compte (LectureCommandesWeb.LireTableauAsync).</summary>
    internal const string DerniersPassages = $"""
        SELECT j.Id, j.Instant, j.IdObjet, j.Apres
        FROM soc.Journal AS j
        WHERE j.Ecran = @ecran AND j.Famille = 'demande' AND j.Verbe IN ('{VerbeReussi}', '{VerbeRate}')
          AND j.Id = (SELECT MAX(k.Id) FROM soc.Journal AS k
                      WHERE k.Ecran = j.Ecran AND k.Famille = 'demande' AND k.Verbe IN ('{VerbeReussi}', '{VerbeRate}') AND k.IdObjet = j.IdObjet)
        """;

    // fix-ok: cause mesuree (lot 4 du plan-e1519f1d, copie privee de 3 490 commandes, 03/12/2026) -- une seule requete « toutes, ou
    // @commande » (@commande IS NULL OR ...) : l'automate la compile pour UNE commande (DernierAsync, a chaque commande), et l'ecran, qui
    // demande toutes les commandes, reutilisait ce plan : 18 s au lieu de 31 ms (meme texte avec OPTION (RECOMPILE)). Deux requetes, deux plans.
    /// <summary>Les derniers passages de toutes les commandes (l'écran).</summary>
    private const string RequetePassages = $"""
        {DerniersPassages}
        ORDER BY j.Id
        """;

    /// <summary>Le dernier passage d'une commande @commande (l'automate, avant de noter un raté).</summary>
    private const string RequetePassageDe = $"""
        {DerniersPassages}
          AND j.IdObjet = @commande
        ORDER BY j.Id
        """;

    /// <summary>Le DERNIER passage de l'automate sur chaque commande, du plus ancien au plus récent : ce que l'écran montre (réussies,
    /// ratées et leur raison).</summary>
    public static async Task<PassageLu[]> LirePassagesAsync(SqlConnection baseGreffe, CancellationToken ct)
        => await LirePassagesAsync(baseGreffe, null, null, ct);

    private static async Task<PassageLu?> DernierAsync(SqlConnection cn, SqlTransaction tx, int commande, CancellationToken ct)
        => (await LirePassagesAsync(cn, tx, commande, ct)).LastOrDefault();

    private static async Task<PassageLu[]> LirePassagesAsync(SqlConnection cn, SqlTransaction? tx, int? commande, CancellationToken ct)
    {
        await using var cmd = new SqlCommand(commande is null ? RequetePassages : RequetePassageDe, cn, tx);
        cmd.Parameters.Add(new SqlParameter("@ecran", SqlDbType.VarChar, 80) { Value = Ecran });
        if (commande is { } vise)
            cmd.Parameters.Add(new SqlParameter("@commande", SqlDbType.VarChar, 40) { Value = vise.ToString(CultureInfo.InvariantCulture) });
        var lus = new List<PassageLu>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            if (!int.TryParse(r.GetString(2), NumberStyles.None, CultureInfo.InvariantCulture, out var id) || r.IsDBNull(3)) continue;
            var apres = JsonSerializer.Deserialize<Apres>(r.GetString(3), Json);
            if (apres is null) continue;
            lus.Add(new PassageLu(r.GetInt64(0), DateTime.SpecifyKind(r.GetDateTime(1), DateTimeKind.Utc), id, apres.Reference ?? "",
                                  apres.CodeFamille, apres.Famille ?? "", apres.Reussi, apres.Raison ?? "", apres.Candidats));
        }
        return [.. lus];
    }

    private sealed record Apres(bool Reussi, string? Famille, int CodeFamille, string? Reference, string? Raison, int Candidats);

    /// <summary>Allumé : le réglage du greffe vaut « 1 ».</summary>
    internal static async Task<bool> AllumeAsync(SqlConnection cn, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("SELECT Valeur FROM soc.Reglage WHERE Code = @code", cn);
        cmd.Parameters.Add(new SqlParameter("@code", SqlDbType.VarChar, 100) { Value = Reglage.Code });
        return await cmd.ExecuteScalarAsync(ct) is string valeur && valeur.Trim() == RoutesTraitementCommandesWeb.AutomateAllume;
    }

    /// <summary>Le compte de l'automate dans la base du greffe, créé désactivé au premier passage (soc.Compte : le journal des gestes
    /// n'écrit qu'au nom d'un compte).</summary>
    private static async Task<Appelant> AgentAsync(SqlConnection cn, CancellationToken ct)
    {
        // Une seule ligne de résultat, la dernière requête : un SELECT vide avant l'INSERT ferait lire 0 à ExecuteScalar.
        await using var cmd = new SqlCommand("""
            IF NOT EXISTS (SELECT 1 FROM soc.Compte WHERE CompteWindows = @compte)
                INSERT INTO soc.Compte (IdV2, CompteWindows, Nom, Prenom, Abrege, Civilite, CodeGreffe, IdService, Desactive)
                VALUES (NULL, @compte, 'des commandes web', 'Automate', 'AUTOMATE', '', NULL, NULL, 1);
            SELECT Id FROM soc.Compte WHERE CompteWindows = @compte;
            """, cn);
        cmd.Parameters.Add(new SqlParameter("@compte", SqlDbType.VarChar, 35) { Value = CompteWindows });
        var id = Convert.ToInt32(await cmd.ExecuteScalarAsync(ct), CultureInfo.InvariantCulture);
        return new Appelant(id, CompteWindows, Ecran, EstAmitel: false, MarqueAdministrateur: false, GereLesDroits: false);
    }

    /// <summary>La passe périodique : tous les greffes du catalogue, chacun selon son réglage. Un greffe en panne est noté au journal du
    /// serveur et n'arrête ni les autres ni le serveur.</summary>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var periode = TimeSpan.FromMinutes(Math.Max(1, configuration.GetValue(CleMinutes, MinutesParDefaut)));
        while (!stoppingToken.IsCancellationRequested)
        {
            try { await Task.Delay(periode, stoppingToken); }
            catch (OperationCanceledException) { return; }
            IReadOnlyList<RigV3.Contrats.Socle.FicheGreffe> greffes;
            try { greffes = await catalogue.ListerAsync(stoppingToken); }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                journal.LogError(EvenementPasseImpossible, e, "Automate des commandes web : catalogue des greffes illisible : {Cause}", e.Message);
                continue;
            }
            foreach (var fiche in greffes)
            {
                try
                {
                    await using var cn = await catalogue.OuvrirBaseV3Async(fiche.Code, stoppingToken);
                    var bilan = await PasserAsync(fiche.Code, cn, stoppingToken);
                    if (bilan.Allume && bilan.Passages.Length + bilan.Erreurs > 0)
                        journal.Log(bilan.Avertissement ? LogLevel.Warning : LogLevel.Information, "Greffe {Greffe} : {Bilan}", fiche.Code, bilan.Message);
                }
                catch (OperationCanceledException) { return; }
                catch (Exception e)
                {
                    // Un greffe dont la base ne répond pas (ou toute autre panne) : noté, la passe continue sur les autres greffes.
                    journal.LogError(EvenementPasseImpossible, e, "Automate des commandes web, greffe {Greffe} : {Cause}", fiche.Code, e.Message);
                }
            }
        }
    }
}
