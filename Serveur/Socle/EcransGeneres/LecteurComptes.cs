using System.Data;
using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.Comptes;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Comptes des agents » (PROC_UTILISATEUR, GESTUTIL de RIG v2) : les agents du greffe et leur fiche -- identité, rôles, postes. Lot 26 du plan-30d57fd7 (01/01/2027).
/// SOURCE : RIG v2 2026.6.6, Outils\Exe\Processus\PROC_UTILISATEUR (Recherche\OPE_RECHERCHE_UTILISATEUR.cs, Edition\OPE_EDITION_UTILISATEUR.cs, Role\OPE_ROLE_UTILISATEUR.cs).
/// Les règles et les écritures sont celles de ServiceComptes et de PostesAgents ; ici, la lecture pour l'écran. Un compte d'Amitel ou administrateur se lit, avec sa mention ; RIG v2
/// cache l'administrateur aux agents du greffe (:276), la lecture d'un écran ne connaît pas l'agent : l'écrivain refuse d'y toucher.
/// </summary>
internal sealed class LecteurComptes : IRechercheEcran, IFicheEcran, IChoixEcran
{
    public string Procedure => "PROC_UTILISATEUR";

    internal const string Neuf = "neuf";
    internal const string CritereStatut = "Statut", CritereComptes = "Comptes";
    internal const string GroupeCreer = "Créer", GroupeGreffe = "Agents du greffe", GroupeAmitel = "Agents d'Amitel";
    internal const string SectionIdentite = "Identité", SectionRoles = "Rôles", SectionPostes = "Postes";
    internal const string Login = "Compte Windows", Civilite = "Civilité", Nom = "Nom", Prenom = "Prénom", Service = "Service", Desactive = "Désactivé", Amitel = "Agent d'Amitel",
        DerniereDemande = "Dernière demande", Roles = "Rôles de l'agent", ImporterDe = "Importer les rôles de";
    internal const string Initiales = "Initiales", Scanner = "Scanner par défaut", Profil = "Profil de numérisation", ImprimanteRcs = "Imprimante du RCS",
        ImprimanteJudiciaire = "Imprimante du judiciaire", Bac = "Bac de sortie";

    public IReadOnlyCollection<string> Criteres { get; } = [CritereStatut, CritereComptes];

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => ChercherAsync(baseGreffe, new RechercheEcran(null, new Dictionary<string, string>()), aujourdhui, plafond, ct);

    public async Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var f = new FiltresRecherche();
        var mots = (recherche.Texte ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        for (var i = 0; i < mots.Length; i++) f.Ajouter($"CONCAT(c.CompteWindows, ' ', c.Prenom, ' ', c.Nom) LIKE @m{i}", ($"@m{i}", FormeLigne.Contient(mots[i])));
        switch ((recherche.Critere(CritereStatut) ?? "").Trim().ToLowerInvariant())
        {
            case "tous": break;
            case "désactivés" or "désactivé" or "inactifs" or "inactif": f.Ajouter("c.Desactive = 1"); break;
            default: f.Ajouter("c.Desactive = 0"); break;
        }
        switch ((recherche.Critere(CritereComptes) ?? "").Trim().ToLowerInvariant())
        {
            case "greffe": f.Ajouter("c.EstAmitel = 0"); break;
            case "amitel": f.Ajouter("c.EstAmitel = 1"); break;
        }
        var lues = await LectureEcran.LireAsync(baseGreffe, $"""
            SELECT TOP (@plafond) c.Id, c.CompteWindows, c.Nom, c.Prenom, c.Desactive, c.EstAmitel, c.EstAdministrateur, COALESCE(NULLIF(RTRIM(s.Nom), ''), s.Abrege, '') AS Service,
                   (SELECT COUNT(*) FROM soc.CompteRole AS r WHERE r.IdCompte = c.Id) AS Roles, COUNT(*) OVER () AS Total
            FROM soc.Compte AS c LEFT JOIN soc.Service AS s ON s.Id = c.IdService
            WHERE 1 = 1{f.EnSuite}
            ORDER BY c.EstAmitel, c.Nom, c.Prenom, c.CompteWindows
            """, Ligne, ct, f.Parametres(new SqlParameter("@plafond", plafond)));
        if (mots.Length > 0) return lues;
        return new LignesLues([new LigneLue("Nouvel agent", "compte Windows, service et rôles", GroupeCreer, "AFaire", []) { Id = Neuf }, .. lues.Lignes], lues.Total + 1);
    }

    private static LigneLue Ligne(SqlDataReader r)
    {
        string T(string c) => FormeLigne.Texte(r, c).Trim();
        var (roles, desactive) = (Convert.ToInt32(r["Roles"], CultureInfo.InvariantCulture), (bool)r["Desactive"]);
        var nom = $"{T("Prenom")} {T("Nom")}".Trim();
        return new LigneLue(nom.Length > 0 ? nom : T("CompteWindows"), FormeLigne.Joindre(T("CompteWindows"), T("Service"), roles == 0 ? "aucun rôle : RIG ne s'ouvre pas" : $"{roles} rôle{(roles > 1 ? "s" : "")}",
            (bool)r["EstAdministrateur"] ? "administrateur" : null, desactive ? "désactivé" : null), (bool)r["EstAmitel"] ? GroupeAmitel : GroupeGreffe, desactive ? "EnCours" : roles == 0 ? "AFaire" : "Validee", [])
        { Id = T("Id") };
    }

    public async Task<FicheEcran?> LireFicheAsync(SqlConnection baseGreffe, string id, DateTime maintenant, CancellationToken ct)
    {
        CompteAgent? compte = null;
        if (id != Neuf)
        {
            if (!int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var n) || (await ServiceComptes.LireComptesAsync(baseGreffe, null, n, ct)).FirstOrDefault() is not { } lu) return null;
            compte = lu;
        }
        static ChampFiche Champ(string libelle, string? valeur) => new(libelle, valeur ?? "") { Modifiable = true };
        var identite = new List<ChampFiche>
        {
            Champ(Login, compte?.CompteWindows), Champ(Civilite, compte?.Civilite.Trim()), Champ(Nom, compte?.Nom.Trim()), Champ(Prenom, compte?.Prenom.Trim()),
            Champ(Service, compte?.IdService?.ToString(CultureInfo.InvariantCulture)), Champ(Amitel, FormeLigne.Case(compte?.EstAmitel == true)),
        };
        var sections = new List<SectionFiche> { new(SectionIdentite, []), new(SectionRoles, [Champ(Roles, string.Join(", ", compte?.Roles ?? [])), Champ(ImporterDe, null)]) };
        if (compte is not null)
        {
            identite.AddRange([Champ(Desactive, FormeLigne.Case(compte.Desactive)), new(DerniereDemande, await DerniereDemandeAsync(baseGreffe, compte.Id, ct))]);
            var postes = await BaseV2Async(baseGreffe, null, ct) is { } baseV2 ? await PostesAgents.LireAsync(baseGreffe, null, baseV2, compte, ct) : null;
            ChampFiche Poste(string libelle, string? valeur) => new(libelle, valeur ?? "") { Modifiable = postes?.Disponible == true };
            sections.Add(new(SectionPostes, [Poste(Initiales, postes?.Initiales), Poste(Scanner, postes?.ScannerDefaut), Poste(Profil, postes?.ProfilScanner), Poste(ImprimanteRcs, postes?.ImprimanteRcs),
                Poste(ImprimanteJudiciaire, postes?.ImprimanteJudiciaire), Poste(Bac, postes?.BacSortie)]));
        }
        sections[0] = new(SectionIdentite, [.. identite]);
        var nom = $"{compte?.Prenom} {compte?.Nom}".Trim();
        return new FicheEcran(Procedure, id, compte is null ? "Nouvel agent" : nom.Length > 0 ? nom : compte.CompteWindows, [.. sections])
        {
            Precisions = compte is null ? "Le compte s'ouvre dès l'enregistrement, avec ses rôles." : FormeLigne.Joindre(compte.CompteWindows, compte.Service, compte.EstAdministrateur ? "administrateur" : null, compte.Desactive ? "désactivé" : null),
            GestesInactifs = compte is null ? new Dictionary<string, string> { [EcrivainComptes.Supprimer] = "" } : new Dictionary<string, string>(),
        };
    }

    private static async Task<string> DerniereDemandeAsync(SqlConnection cn, int id, CancellationToken ct)
    {
        await using var r = await LectureV2.LireAsync(cn, "SELECT TOP (1) CreeLe FROM rcs.Demande WHERE IdCompte = @id ORDER BY Id DESC", ct, new SqlParameter("@id", id));
        return await r.ReadAsync(ct) && !r.IsDBNull(0) ? r.GetDateTime(0).ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) : "";
    }

    /// <summary>La base RIG v2 du greffe, tant qu'elle est tenue à jour avec la V3 : les postes d'un agent n'existent que dans sa fiche RIG v2 (PostesAgents). Null après le passage.</summary>
    internal static async Task<string?> BaseV2Async(SqlConnection cn, SqlTransaction? tx, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("SELECT TOP (1) BaseV2 FROM rec.Correspondance WHERE TableV2 = N'UTILISATEUR' AND TableV3 = N'soc.Compte';", cn, tx);
        return (await cmd.ExecuteScalarAsync(ct) as string)?.Trim();
    }

    public async Task<ChoixEcran> LireChoixAsync(SqlConnection baseGreffe, string demande, string dossier, CancellationToken ct)
        => new(null, new Dictionary<string, InscritAuDossier[]>(), new Dictionary<string, CodeAChoisir[]>
        {
            ["civilites"] = await InscritsDuDossier.ReferenceAsync(baseGreffe, ListesReference.Civilites, ct), ["roles"] = await RolesAsync(baseGreffe, ct),
            ["services"] = await CodesAsync(baseGreffe, "SELECT CONVERT(varchar(12), Id), COALESCE(NULLIF(RTRIM(Nom), ''), Abrege), CONVERT(bit, 1) FROM soc.Service ORDER BY 2", ct),
            // OPE_ROLE_UTILISATEUR.Designer.cs:71, « Importer les rôles de : ».
            ["agentsARoles"] = await CodesAsync(baseGreffe, "SELECT CONVERT(varchar(12), c.Id), CONCAT(RTRIM(c.Nom), ' ', RTRIM(c.Prenom), ' (', c.CompteWindows, ')'), CONVERT(bit, 1) FROM soc.Compte AS c WHERE c.Desactive = 0 AND EXISTS (SELECT 1 FROM soc.CompteRole AS r WHERE r.IdCompte = c.Id) ORDER BY 2", ct),
            ["scanners"] = await CodesAsync(baseGreffe, "SELECT DISTINCT RTRIM(LTRIM(SCANR_NOM)), RTRIM(LTRIM(SCANR_NOM)), CONVERT(bit, 1) FROM v2.SCANNER WHERE SCANR_ENABLED = 1 AND SCANR_NOM > '' ORDER BY 2", ct),
        });

    internal static Task<CodeAChoisir[]> RolesAsync(SqlConnection cn, CancellationToken ct)
        => CodesAsync(cn, "SELECT Nom, CONCAT(COALESCE(NULLIF(RTRIM(Libelle), ''), Nom), CASE WHEN ReserveAmitel = 1 THEN ' (réservé à Amitel)' WHEN ReserveAdministrateur = 1 THEN ' (réservé aux administrateurs)' END), CONVERT(bit, 0) FROM soc.Role ORDER BY 2", ct);

    /// <summary>Des codes tels quels (le nom d'un rôle, d'une fonction) ; la troisième colonne dit si le libellé suffit.</summary>
    internal static async Task<CodeAChoisir[]> CodesAsync(SqlConnection cn, string sql, CancellationToken ct)
    {
        var codes = new List<CodeAChoisir>();
        await using var r = await LectureV2.LireAsync(cn, sql, ct);
        while (await r.ReadAsync(ct)) codes.Add(new CodeAChoisir(r.GetString(0), r.GetString(1)) { LibelleSeul = r.GetBoolean(2) });
        return [.. codes];
    }
}
