using System.Globalization;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.Comptes;
using static RigV3.Serveur.Socle.EcransGeneres.LecteurComptes;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Comptes des agents » (PROC_UTILISATEUR) : créer un agent, corriger sa fiche, ses rôles et ses postes, le désactiver ou le réactiver, le supprimer s'il n'a jamais agi. Lot 26 du plan-30d57fd7 (01/01/2027).
/// SOURCE : RIG v2 2026.6.6, Outils\Exe\Processus\PROC_UTILISATEUR : Valider (OPE_EDITION_UTILISATEUR.cs:150-172), Supprimer (OPE_SUPPRESSION_UTILISATEUR.cs:38-58), les rôles cochés
/// (OPE_ROLE_UTILISATEUR.cs:273-300) ; chaque geste laisse sa demande GESTUTIL validée (Demande.GestionDemandeForProcessus, Demande.cs:2955-2961).
/// Les règles sont celles de ServiceComptes et PostesAgents, jouées dans la transaction du geste : ici, la fiche devient leurs demandes et leurs refus, des champs rouges.
/// ÉCARTS : un agent qui a agi se désactive au lieu de céder ses demandes à un autre (SOC-004 CA04) ; l'export XML, réservé à Amitel, n'est pas repris : son seul lecteur est l'outil de
/// livraison de RIG v2. RIG v2 réserve le renommage du compte aux administrateurs (:95) ; la V3 le laisse à qui gère les comptes (SOC-004).
/// </summary>
internal sealed class EcrivainComptes : IEcrivainEcran
{
    public string Procedure => "PROC_UTILISATEUR";
    public string Ecran => "Comptes des agents";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Enregistrer];

    internal const string Supprimer = "Supprimer l'agent";
    private const string Fonction = "GESTUTIL";

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        var id = geste.Demande.Ids.FirstOrDefault() ?? "";
        if (id == Neuf) return geste.Demande.Nom == Supprimer ? IssueGeste.Refuser("Aucun agent à supprimer.") : await CreerAsync(geste, ct);
        if (!int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var n) || await ServiceComptes.CompteGerableAsync(geste.Base, geste.Transaction, geste.Agent, n, ct) is not { } compte)
            return IssueGeste.Refuser(ServiceComptes.MessageIntrouvable);
        return geste.Demande.Nom == Supprimer ? await SupprimerAsync(geste, compte, ct) : await EnregistrerAsync(geste, compte, ct);
    }

    private async Task<IssueGeste> CreerAsync(GesteEnCours geste, CancellationToken ct)
    {
        string V(string champ) => geste.Valeur(SectionIdentite, champ)?.Trim() ?? "";
        if (Service(geste, null) is not { } service) return ServiceInconnu(geste);
        await using var greffe = await geste.LireAsync("SELECT TOP (1) CodeGreffe FROM soc.Service ORDER BY CASE WHEN Id = @s THEN 0 ELSE 1 END", ct, new Microsoft.Data.SqlClient.SqlParameter("@s", service.Id ?? 0));
        var codeGreffe = await greffe.ReadAsync(ct) ? greffe.GetString(0).Trim() : "";
        await greffe.CloseAsync();
        var (roles, refusRoles) = await RolesVoulusAsync(geste, ct);
        if (refusRoles is not null) return refusRoles;
        var r = await ServiceComptes.CreerAsync(geste.Base, geste.Transaction, geste.Agent, codeGreffe,
            new DemandeCompte(null, V(Login), V(Nom), V(Prenom), V(Civilite), service.Id, roles ?? [], Ecran, Case(geste, Amitel) ?? false), ct);
        if (!r.Fait) return Refus(r);
        return await FaitAsync(geste, r.Compte!, $"Création/Modification de l'utilisateur : {r.Compte!.CompteWindows}", $"L'agent {NomDe(r.Compte)} est créé{(r.Compte.Roles.Length == 0 ? " sans rôle : RIG ne s'ouvre pas pour lui" : "")}.", "a cree", ct);
    }

    private async Task<IssueGeste> EnregistrerAsync(GesteEnCours geste, CompteAgent compte, CancellationToken ct)
    {
        string V(string champ, string lu) => geste.Valeur(SectionIdentite, champ)?.Trim() ?? lu;
        if (Service(geste, compte.IdService) is not { } service) return ServiceInconnu(geste);
        var (cn, tx, agent) = (geste.Base, geste.Transaction, geste.Agent);
        var demandes = new List<string>();

        // L'identité : seulement si un de ses champs change (un compte ancien sans service garde ses autres réglages modifiables).
        var voulu = compte with { CompteWindows = V(Login, compte.CompteWindows), Nom = V(Nom, compte.Nom), Prenom = V(Prenom, compte.Prenom), Civilite = V(Civilite, compte.Civilite), IdService = service.Id, EstAmitel = Case(geste, Amitel) ?? compte.EstAmitel };
        var identite = voulu != compte;
        if (identite)
        {
            var r = await ServiceComptes.ModifierAsync(cn, tx, agent, new DemandeCompte(compte.Id, voulu.CompteWindows, voulu.Nom, voulu.Prenom, voulu.Civilite, voulu.IdService, null, Ecran, voulu.EstAmitel), ct);
            if (!r.Fait) return Refus(r);
        }
        var desactiver = Case(geste, Desactive) ?? compte.Desactive;
        if (desactiver != compte.Desactive && await ServiceComptes.ActiverAsync(cn, tx, agent, new DemandeSurCompte(compte.Id, Ecran), desactiver, ct) is { Fait: false } refuse) return Refus(refuse);
        if (identite || desactiver != compte.Desactive) demandes.Add($"Création/Modification de l'utilisateur : {voulu.CompteWindows}");

        var (roles, refusRoles) = await RolesVoulusAsync(geste, ct);
        if (refusRoles is not null) return refusRoles;
        if (roles is not null)
        {
            var changes = roles.Except(compte.Roles, StringComparer.OrdinalIgnoreCase).Select(r => (Role: r, Ajouter: true)).Concat(compte.Roles.Except(roles, StringComparer.OrdinalIgnoreCase).Select(r => (Role: r, Ajouter: false))).ToList();
            foreach (var (role, ajouter) in changes)
                if (await ServiceComptes.RoleAsync(cn, tx, agent, new DemandeRole(compte.Id, role, ajouter, Ecran), ct) is { Fait: false } non) return Refus(non);
            if (changes.Count > 0) demandes.Add($"Modification des rôles de l'utilisateur : {voulu.CompteWindows}");
        }

        string[] champsPostes = [Initiales, Scanner, Profil, ImprimanteRcs, ImprimanteJudiciaire, Bac];
        if (champsPostes.Any(c => geste.Valeur(SectionPostes, c) is not null))
        {
            if (await BaseV2Async(cn, tx, ct) is not { } baseV2) return IssueGeste.Refuser("Les postes de l'agent ne s'enregistrent pas : la base RIG v2 du greffe n'est plus tenue.");
            // La fiche RIG v2 porte encore l'ancien compte : un renommage la rejoint par la recopie, après ce geste.
            if (!string.Equals(voulu.CompteWindows, compte.CompteWindows, StringComparison.OrdinalIgnoreCase))
                return IssueGeste.Refuser(IssueGeste.Champ(SectionIdentite, Login, "Renommez le compte d'abord, puis enregistrez ses postes."));
            var lus = await PostesAgents.LireAsync(cn, tx, baseV2, compte, ct);
            string? P(string champ, string? lu) => geste.Valeur(SectionPostes, champ) ?? lu;
            var r = await PostesAgents.ModifierAsync(cn, tx, agent, baseV2, new DemandePostes(compte.Id, P(Initiales, lus.Initiales), P(Scanner, lus.ScannerDefaut), P(Profil, lus.ProfilScanner),
                P(ImprimanteRcs, lus.ImprimanteRcs), P(ImprimanteJudiciaire, lus.ImprimanteJudiciaire), P(Bac, lus.BacSortie), Ecran), ct);
            if (!r.Fait) return IssueGeste.Refuser(r.Message ?? "Les postes de l'agent ne sont pas enregistrés.");
            if (demandes.Count == 0) demandes.Add($"Création/Modification de l'utilisateur : {compte.CompteWindows}");
        }
        if (demandes.Count == 0) return IssueGeste.Refuser($"Rien à enregistrer : la fiche de {NomDe(compte)} ne change pas.");
        var apres = (await ServiceComptes.LireComptesAsync(cn, tx, compte.Id, ct))[0];
        foreach (var d in demandes.Skip(1)) if (await DemandeAsync(geste, d, ct) is { } refus) return refus;
        return await FaitAsync(geste, apres, demandes[0], $"La fiche de {NomDe(apres)} est enregistrée{(apres.Desactive && !compte.Desactive ? " : il n'ouvre plus RIG" : !apres.Desactive && compte.Desactive ? " : il ouvre de nouveau RIG" : "")}.", "a modifie", ct);
    }

    /// <summary>Les rôles que le geste donne à l'agent ; null : il n'y touche pas. « Importer les rôles de » prend ceux d'un autre agent à la place des siens (OPE_ROLE_UTILISATEUR.cs:130-142).</summary>
    private static async Task<(string[]? Roles, IssueGeste? Refus)> RolesVoulusAsync(GesteEnCours geste, CancellationToken ct)
    {
        var saisis = geste.Valeur(SectionRoles, Roles);
        if (geste.Valeur(SectionRoles, ImporterDe)?.Trim() is not { Length: > 0 } autre) return (saisis is null ? null : [.. Codes(saisis)], null);
        if (saisis is not null) return (null, IssueGeste.Refuser(IssueGeste.Champ(SectionRoles, ImporterDe, "Choisissez : les rôles saisis au-dessus, ou ceux d'un autre agent.")));
        var source = int.TryParse(autre, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? (await ServiceComptes.LireComptesAsync(geste.Base, geste.Transaction, n, ct)).FirstOrDefault() : null;
        return source is { Roles.Length: > 0 } ? ([.. source.Roles], null) : (null, IssueGeste.Refuser(IssueGeste.Champ(SectionRoles, ImporterDe, "Cet agent n'existe pas, ou n'a aucun rôle.")));
    }

    private async Task<IssueGeste> SupprimerAsync(GesteEnCours geste, CompteAgent compte, CancellationToken ct)
    {
        var r = await ServiceComptes.SupprimerAsync(geste.Base, geste.Transaction, geste.Agent, new DemandeSurCompte(compte.Id, Ecran), ct);
        if (!r.Fait) return r.ProposerDesactivation ? IssueGeste.Refuser($"{NomDe(compte)} a déjà agi dans RIG : son nom reste sur ses gestes, il ne se supprime pas. Cochez « {Desactive} » pour lui fermer RIG.") : Refus(r);
        return await FaitAsync(geste, compte, $"Suppression de l'utilisateur : {compte.CompteWindows}", $"L'agent {NomDe(compte)} est supprimé.", "a supprime", ct);
    }

    // ---------------------------------------------------------------- communs à « Rôles et droits »

    /// <summary>La demande validée que RIG v2 laisse pour chaque geste ; un refus de la numérotation.</summary>
    internal static async Task<IssueGeste?> DemandeAsync(GesteEnCours geste, string nom, CancellationToken ct, string fonction = Fonction)
        => (await EditionsV2.DemandeProcessusValideeAsync(geste, fonction, nom, ct)).Refus is { } refus ? IssueGeste.Refuser(refus) : null;

    private static async Task<IssueGeste> FaitAsync(GesteEnCours geste, CompteAgent compte, string demande, string message, string verbe, CancellationToken ct)
    {
        if (geste.Demande.Verifier) return Ecrit();
        return await DemandeAsync(geste, demande, ct) ?? Ecrit();
        // Le détail avant/après est déjà au journal (ServiceComptes) : cette ligne dit le geste de l'écran.
        IssueGeste Ecrit() => IssueGeste.Ecrit(message, [compte.Id.ToString(CultureInfo.InvariantCulture)], new TraceGeste("compte", $"la fiche du compte {compte.CompteWindows}", compte.Id.ToString(CultureInfo.InvariantCulture), verbe, null, new { Demande = demande }));
    }

    /// <summary>Les codes d'un champ à plusieurs codes, sans doublon.</summary>
    internal static string[] Codes(string? saisie) => [.. (saisie ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct(StringComparer.OrdinalIgnoreCase)];

    private static bool? Case(GesteEnCours geste, string champ) => geste.Valeur(SectionIdentite, champ) is { } v ? CriteresConsultation.OuiNon(v) ?? false : null;

    private static string NomDe(CompteAgent c) => $"{c.Prenom} {c.Nom}".Trim() is { Length: > 0 } n ? n : c.CompteWindows;

    /// <summary>Le service choisi (son numéro), celui de la fiche s'il n'est pas changé ; null : la saisie n'est pas un service.</summary>
    private static (int? Id, bool Lu)? Service(GesteEnCours geste, int? lu)
        => geste.Valeur(SectionIdentite, LecteurComptes.Service)?.Trim() switch { null => (lu, true), "" => (null, false), var s when int.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out var n) => (n, false), _ => null };

    private static IssueGeste ServiceInconnu(GesteEnCours geste)
        => IssueGeste.Refuser(IssueGeste.Champ(SectionIdentite, LecteurComptes.Service, $"Le service « {geste.Valeur(SectionIdentite, LecteurComptes.Service)} » n'existe pas dans ce greffe."));

    /// <summary>Le refus de ServiceComptes, sur le champ dont il parle.</summary>
    private static IssueGeste Refus(ResultatCompte r)
    {
        var message = r.Message ?? "Le compte n'est pas enregistré.";
        (string Debut, string Section, string Champ)[] champs =
        [
            ("Ce login", SectionIdentite, Login), ("Le compte Windows", SectionIdentite, Login), ("Le nom", SectionIdentite, Nom), ("Le prénom", SectionIdentite, Prenom), ("La civilité", SectionIdentite, Civilite),
            ("Le service", SectionIdentite, LecteurComptes.Service), (ServiceComptes.MessageMarqueAmitel, SectionIdentite, Amitel), ("Le rôle", SectionRoles, Roles),
        ];
        var vise = champs.FirstOrDefault(c => message.StartsWith(c.Debut, StringComparison.Ordinal));
        return vise.Champ is null ? IssueGeste.Refuser(message) : IssueGeste.Refuser(IssueGeste.Champ(vise.Section, vise.Champ, message));
    }
}
