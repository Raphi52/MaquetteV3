using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.Comptes;
using static RigV3.Serveur.Socle.EcransGeneres.LecteurRoles;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Rôles et droits » (PROC_ROLE) : créer un rôle, changer son libellé, ce qu'il ouvre et qui l'a, le supprimer avec ses liens. Lot 26 du plan-30d57fd7 (01/01/2027).
/// SOURCE : RIG v2 2026.6.6, Outils\Exe\Processus\PROC_ROLE : les trois « Valider » (OPE_EDITION_ROLE.cs:125-150, OPE_PROC_ROLE.cs:280-299, OPE_UTI_ROLE.cs:278-298) et Supprimer
/// (OPE_EDITION_ROLE.cs:154-171), chacun avec sa demande GESTROLE. Trois écrans de RIG v2, une fiche ici. L'export XML n'est pas repris (EcrivainComptes.cs). Écritures : ServiceRoles, ServiceComptes.RoleAsync.
/// </summary>
internal sealed class EcrivainRoles : IEcrivainEcran
{
    public string Procedure => "PROC_ROLE";
    public string Ecran => "Rôles et droits";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Enregistrer];

    internal const string Supprimer = "Supprimer le rôle";
    private const string Fonction = "GESTROLE";

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        var (cn, tx, agent) = (geste.Base, geste.Transaction, geste.Agent);
        var id = geste.Demande.Ids.FirstOrDefault() ?? "";
        RoleEntier? avant = null;
        if (id != Neuf)
        {
            if (!id.StartsWith(Prefixe, StringComparison.Ordinal) || await ServiceRoles.LireAsync(cn, tx, id[Prefixe.Length..], ct) is not { } lu) return IssueGeste.Refuser("Ce rôle n'existe plus.");
            if (!agent.Voit(lu.ReserveAmitel, lu.ReserveAdministrateur)) return IssueGeste.Refuser(ServiceRoles.MessageReserve);
            avant = lu;
        }
        if (geste.Demande.Nom == Supprimer)
        {
            if (avant is null) return IssueGeste.Refuser("Aucun rôle à supprimer.");
            await ServiceRoles.SupprimerAsync(cn, tx, agent, Ecran, avant, ct);
            return await FaitAsync(geste, avant.Nom, ["Suppression du rôle"], $"Le rôle {avant.Nom} est supprimé{(avant.Comptes.Length > 0 ? $", {avant.Comptes.Length} agent{(avant.Comptes.Length > 1 ? "s" : "")} ne l'{(avant.Comptes.Length > 1 ? "ont" : "a")} plus" : "")}.", "a supprime", ct);
        }

        var erreurs = new List<ChampEnErreur>();
        string V(string champ, string? lu) => geste.Valeur(SectionRole, champ)?.Trim() ?? lu ?? "";
        bool Case(string champ, bool lu) => geste.Valeur(SectionRole, champ) is { } v ? CriteresConsultation.OuiNon(v) ?? false : lu;
        var nom = avant?.Nom ?? V(Nom, null);
        if (nom.Length is 0 or > 40) erreurs.Add(IssueGeste.Champ(SectionRole, Nom, "Le nom du rôle est obligatoire (40 caractères au plus)."));
        else if (nom.Contains(',')) erreurs.Add(IssueGeste.Champ(SectionRole, Nom, "Le nom du rôle s'écrit sans virgule."));
        else if (avant is null && await ServiceRoles.LireAsync(cn, tx, nom, ct) is not null) erreurs.Add(IssueGeste.Champ(SectionRole, Nom, $"Ce nom de rôle existe déjà : {nom}"));
        var libelle = V(Libelle, avant?.Libelle);
        if (libelle.Length is 0 or > 80) erreurs.Add(IssueGeste.Champ(SectionRole, Libelle, "Le libellé est obligatoire (80 caractères au plus)."));
        var (amitel, administrateur) = (Case(ReserveAmitel, avant?.ReserveAmitel ?? false), Case(ReserveAdministrateur, avant?.ReserveAdministrateur ?? false));
        if (amitel && !agent.Voit(true, false)) erreurs.Add(IssueGeste.Champ(SectionRole, ReserveAmitel, "Seul un agent d'Amitel réserve un rôle à Amitel."));
        if (administrateur && !agent.Voit(false, true)) erreurs.Add(IssueGeste.Champ(SectionRole, ReserveAdministrateur, "Seul un administrateur d'Amitel réserve un rôle aux administrateurs."));

        var fonctions = geste.Valeur(SectionFonctions, Fonctions) is { } f ? await FonctionsAsync(geste, EcrivainComptes.Codes(f), avant?.Fonctions ?? [], erreurs, ct) : avant?.Fonctions ?? [];
        var comptes = await ServiceComptes.LireComptesAsync(cn, tx, null, ct);
        var anciens = avant?.Comptes.Select(c => c.Id).ToHashSet() ?? [];
        var voulus = anciens;
        if (geste.Valeur(SectionAgents, Agents) is { } a)
        {
            var parNom = comptes.ToDictionary(c => c.CompteWindows.Trim(), StringComparer.OrdinalIgnoreCase);
            voulus = [];
            foreach (var code in EcrivainComptes.Codes(a))
                if (parNom.TryGetValue(code, out var c)) voulus.Add(c.Id); else erreurs.Add(IssueGeste.Champ(SectionAgents, Agents, $"Aucun agent « {code} » dans ce greffe."));
        }
        if (erreurs.Count > 0) return IssueGeste.Refuser([.. erreurs]);

        var voulu = new RoleEntier(nom, libelle, amitel, administrateur, fonctions, avant?.Comptes ?? []);
        var role = avant is null || (avant.Libelle.Trim(), avant.ReserveAmitel, avant.ReserveAdministrateur) != (libelle, amitel, administrateur);
        var droits = !fonctions.ToHashSet(StringComparer.OrdinalIgnoreCase).SetEquals(avant?.Fonctions ?? []);
        var agents = voulus.Except(anciens).Select(i => (Id: i, Ajouter: true)).Concat(anciens.Except(voulus).Select(i => (Id: i, Ajouter: false))).ToList();
        if (!role && !droits && agents.Count == 0) return IssueGeste.Refuser($"Rien à enregistrer : le rôle {nom} ne change pas.");
        if (role || droits) await ServiceRoles.EcrireAsync(cn, tx, agent, Ecran, avant, voulu, ct);
        foreach (var (compte, ajouter) in agents)
            if (await ServiceComptes.RoleAsync(cn, tx, agent, new DemandeRole(compte, nom, ajouter, Ecran), ct) is { Fait: false } refus)
                return IssueGeste.Refuser(IssueGeste.Champ(SectionAgents, Agents, $"{comptes.First(c => c.Id == compte).CompteWindows} : {refus.Message}"));
        string[] demandes = [.. role ? ["Création/Modification du rôle"] : Array.Empty<string>(), .. droits ? ["Modification des processus du rôle"] : Array.Empty<string>(), .. agents.Count > 0 ? ["Modification des utilisateurs du rôle"] : Array.Empty<string>()];
        return await FaitAsync(geste, nom, demandes, $"Le rôle {nom} est {(avant is null ? "créé" : "enregistré")} : {fonctions.Length} fonction{(fonctions.Length > 1 ? "s" : "")}, {voulus.Count} agent{(voulus.Count > 1 ? "s" : "")}.", avant is null ? "a cree" : "a modifie", ct);
    }

    /// <summary>Les fonctions choisies, à leur code de la base ; celles que l'agent ajoute ou retire doivent lui être visibles.</summary>
    private static async Task<string[]> FonctionsAsync(GesteEnCours geste, string[] codes, string[] avant, List<ChampEnErreur> erreurs, CancellationToken ct)
    {
        var connues = new Dictionary<string, (string Code, bool Visible)>(StringComparer.OrdinalIgnoreCase);
        await using (var r = await geste.LireAsync("SELECT Code, ReserveAmitel, ReserveAdministrateur FROM soc.Fonction", ct))
            while (await r.ReadAsync(ct)) connues[r.GetString(0)] = (r.GetString(0), geste.Agent.Voit(r.GetBoolean(1), r.GetBoolean(2)));
        foreach (var code in codes.Where(c => !connues.ContainsKey(c))) erreurs.Add(IssueGeste.Champ(SectionFonctions, Fonctions, $"La fonction « {code} » n'existe pas."));
        var changees = codes.Except(avant, StringComparer.OrdinalIgnoreCase).Concat(avant.Except(codes, StringComparer.OrdinalIgnoreCase));
        foreach (var code in changees.Where(c => connues.TryGetValue(c, out var f) && !f.Visible)) erreurs.Add(IssueGeste.Champ(SectionFonctions, Fonctions, $"La fonction « {code} » est réservée : ce compte ne la donne ni ne la retire."));
        return [.. codes.Where(connues.ContainsKey).Select(c => connues[c].Code)];
    }

    private static async Task<IssueGeste> FaitAsync(GesteEnCours geste, string nom, string[] demandes, string message, string verbe, CancellationToken ct)
    {
        if (!geste.Demande.Verifier)
            foreach (var d in demandes)
                if (await EcrivainComptes.DemandeAsync(geste, $"{d} : {nom}", ct, Fonction) is { } refus) return refus;
        return IssueGeste.Ecrit(message, [Prefixe + nom], new TraceGeste("compte", $"la fiche du rôle {nom}", nom, verbe, null, new { demandes }));
    }
}
