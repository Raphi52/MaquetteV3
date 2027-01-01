using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.Comptes;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Rôles et droits » (PROC_ROLE, GESTROLE de RIG v2) : les rôles du greffe, ce que chacun ouvre et qui l'a. Lot 26 du plan-30d57fd7 (01/01/2027).
/// SOURCE : RIG v2 2026.6.6, Outils\Exe\Processus\PROC_ROLE (Recherche\OPE_RECHERCHE_ROLE.cs, Edition\OPE_EDITION_ROLE.cs, Processus\OPE_PROC_ROLE.cs, Utilisateur\OPE_UTI_ROLE.cs).
/// Un rôle réservé se lit, avec sa mention ; l'écrivain refuse d'y toucher à qui ne le peut pas.
/// </summary>
internal sealed class LecteurRoles : IRechercheEcran, IFicheEcran, IChoixEcran
{
    public string Procedure => "PROC_ROLE";

    internal const string Neuf = "neuf", Prefixe = "r:";
    internal const string CritereFonction = "Écran ou fonction", CritereAgent = "Agent";
    internal const string GroupeCreer = "Créer", GroupeGreffe = "Rôles du greffe", GroupeReserves = "Rôles réservés";
    internal const string SectionRole = "Rôle", SectionFonctions = "Ce que le rôle ouvre", SectionAgents = "Agents";
    internal const string Nom = "Nom du rôle", Libelle = "Libellé", ReserveAmitel = "Réservé à Amitel", ReserveAdministrateur = "Réservé aux administrateurs", Fonctions = "Écrans et fonctions", Agents = "Agents qui ont ce rôle";

    public IReadOnlyCollection<string> Criteres { get; } = [CritereFonction, CritereAgent];

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => ChercherAsync(baseGreffe, new RechercheEcran(null, new Dictionary<string, string>()), aujourdhui, plafond, ct);

    public async Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var f = new FiltresRecherche();
        if (!string.IsNullOrWhiteSpace(recherche.Texte)) f.Ajouter("r.Nom LIKE @texte OR r.Libelle LIKE @texte", ("@texte", FormeLigne.Contient(recherche.Texte)));
        if (recherche.Critere(CritereFonction) is { } fonction)
            f.Ajouter("r.Nom IN (SELECT l.Role FROM soc.RoleFonction AS l INNER JOIN soc.Fonction AS p ON p.Code = l.Fonction WHERE p.Code LIKE @fonction OR p.Libelle LIKE @fonction)", ("@fonction", FormeLigne.Contient(fonction)));
        if (recherche.Critere(CritereAgent) is { } agent)
            f.Ajouter("r.Nom IN (SELECT l.Role FROM soc.CompteRole AS l INNER JOIN soc.Compte AS c ON c.Id = l.IdCompte WHERE CONCAT(c.CompteWindows, ' ', c.Prenom, ' ', c.Nom) LIKE @agent)", ("@agent", FormeLigne.Contient(agent)));
        var lues = await LectureEcran.LireAsync(baseGreffe, $"""
            SELECT TOP (@plafond) r.Nom, r.Libelle, r.ReserveAmitel, r.ReserveAdministrateur, COUNT(*) OVER () AS Total,
                   (SELECT COUNT(*) FROM soc.RoleFonction AS l WHERE l.Role = r.Nom) AS Fonctions, (SELECT COUNT(*) FROM soc.CompteRole AS l WHERE l.Role = r.Nom) AS Agents
            FROM soc.Role AS r WHERE 1 = 1{f.EnSuite} ORDER BY r.Nom
            """, Ligne, ct, f.Parametres(new SqlParameter("@plafond", plafond)));
        if (!f.Vide) return lues;
        return new LignesLues([new LigneLue("Nouveau rôle", "ce qu'il ouvre et à qui", GroupeCreer, "AFaire", []) { Id = Neuf }, .. lues.Lignes], lues.Total + 1);
    }

    private static LigneLue Ligne(SqlDataReader r)
    {
        static string Compte(int n, string mot, string aucun) => n == 0 ? aucun : $"{n} {mot}{(n > 1 ? "s" : "")}";
        var (fonctions, agents) = (Convert.ToInt32(r["Fonctions"], CultureInfo.InvariantCulture), Convert.ToInt32(r["Agents"], CultureInfo.InvariantCulture));
        var (amitel, admin) = ((bool)r["ReserveAmitel"], (bool)r["ReserveAdministrateur"]);
        return new LigneLue(FormeLigne.Texte(r, "Nom").Trim(), FormeLigne.Joindre(FormeLigne.Texte(r, "Libelle").Trim(), Compte(fonctions, "fonction", "aucune fonction"), Compte(agents, "agent", "aucun agent"),
            amitel ? "réservé à Amitel" : null, admin ? "réservé aux administrateurs" : null), amitel || admin ? GroupeReserves : GroupeGreffe, fonctions == 0 ? "EnCours" : agents == 0 ? "AFaire" : "Validee", [])
        { Id = Prefixe + FormeLigne.Texte(r, "Nom") };
    }

    public async Task<FicheEcran?> LireFicheAsync(SqlConnection baseGreffe, string id, DateTime maintenant, CancellationToken ct)
    {
        RoleEntier? role = null;
        if (id != Neuf)
        {
            if (!id.StartsWith(Prefixe, StringComparison.Ordinal) || await ServiceRoles.LireAsync(baseGreffe, null, id[Prefixe.Length..], ct) is not { } lu) return null;
            role = lu;
        }
        static ChampFiche Champ(string libelle, string? valeur, bool modifiable = true) => new(libelle, valeur ?? "") { Modifiable = modifiable };
        return new FicheEcran(Procedure, id, role?.Nom ?? "Nouveau rôle",
        [
            new(SectionRole, [Champ(Nom, role?.Nom, role is null), Champ(Libelle, role?.Libelle.Trim()), Champ(ReserveAmitel, FormeLigne.Case(role?.ReserveAmitel == true)), Champ(ReserveAdministrateur, FormeLigne.Case(role?.ReserveAdministrateur == true))]),
            new(SectionFonctions, [Champ(Fonctions, string.Join(", ", role?.Fonctions ?? []))]),
            new(SectionAgents, [Champ(Agents, string.Join(", ", role?.Comptes.Select(c => c.Compte) ?? []))]),
        ])
        {
            Precisions = role is null ? "Le nom ne change plus une fois le rôle créé." : role.Libelle.Trim(),
            GestesInactifs = role is null ? new Dictionary<string, string> { [EcrivainRoles.Supprimer] = "" } : new Dictionary<string, string>(),
        };
    }

    public async Task<ChoixEcran> LireChoixAsync(SqlConnection baseGreffe, string demande, string dossier, CancellationToken ct)
        => new(null, new Dictionary<string, InscritAuDossier[]>(), new Dictionary<string, CodeAChoisir[]>
        {
            ["fonctions"] = await LecteurComptes.CodesAsync(baseGreffe, "SELECT Code, CONCAT(COALESCE(NULLIF(RTRIM(Libelle), ''), Code), CASE WHEN ReserveAmitel = 1 THEN ' (réservé à Amitel)' WHEN ReserveAdministrateur = 1 THEN ' (réservé aux administrateurs)' END), CONVERT(bit, 0) FROM soc.Fonction ORDER BY 2", ct),
            ["agents"] = await LecteurComptes.CodesAsync(baseGreffe, "SELECT CompteWindows, CONCAT(RTRIM(Prenom), ' ', RTRIM(Nom), CASE WHEN Desactive = 1 THEN ' (désactivé)' END), CONVERT(bit, 0) FROM soc.Compte ORDER BY Nom, Prenom", ct),
        });
}
