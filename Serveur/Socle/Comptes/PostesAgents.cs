using System.Data;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Recopie;
using RigV3.Serveur.Socle.EcransMain;

namespace RigV3.Serveur.Socle.Comptes;

/// <summary>
/// TRA-016 (plan « Reconstruction de RIG — phase 3 », lot 10) : LA LISTE DES AGENTS et LEURS POSTES, ce que « Gestion des utilisateurs »
/// de RIG v2 (fonction GESTUTIL, Outils\Exe\Processus\PROC_UTILISATEUR) fait de plus que la création, la modification, la désactivation,
/// la suppression et les rôles d'un compte, déjà faits par SOC-004 (ServiceComptes.cs) -- qui ne sont pas refaits ici.
///
/// LA LISTE (Recherche\OPE_RECHERCHE_UTILISATEUR.cs) : un agent hors Amitel ne voit pas les comptes administrateurs (LoadLstUtilisateur,
/// « !x.UTLST_ISADMIN ») ; filtre Actif / Inactif / Tous (Rechercher, GroupRadioButtonActif) ; filtre Amitel / Greffe / Tous, offert aux
/// seuls agents d'Amitel (ConstructGroupRadioButton : masqué sinon) ; recherche plein texte sur le compte et le prénom
/// (ConstructFullText : « UTLST_LOGIN + " " + UTLST_PRENOM », chaque mot doit s'y trouver -- FindIntersect) ; colonne « Dernière demande »
/// sur demande (CheckBoxLoadDateDerniereDemande ; Utilisateur.GetDateDerniereDemande -> Demande.GetLastDemandeOfUtilisateur,
/// Demande.cs:1059 : « SELECT TOP 1 * FROM DEMANDE WHERE DMND_ID_UTLST = ... ORDER BY DMND_ID_DMND DESC », sa date de création).
///
/// LES POSTES (Edition\OPE_EDITION_UTILISATEUR.cs, LinkDonnees) : initiales (UTLST_INITIALES), imprimante par défaut du RCS
/// (UTLST_IMPRIMANTE_DEFAUT_LOT1) et du judiciaire (UTLST_IMPRIMANTE_DEFAUT), bac de sortie (UTLST_BAC_SORTIE), scanner par défaut
/// (UTLST_SCANNER_DEFAUT, son numéro UTLST_ID_SCANNER_DEFAUT résolu par le nom : UlT_COMBO_SCANNER1_ChangementValeur,
/// ProfilScanner.GetScannerIdByNom) et profil de numérisation (UTLST_PROFIL_SCANNER_DEFAUT, parmi les profils de l'agent ou partagés,
/// PROFIL_SCANNER.PSCAN_ID_UTLST / PSCAN_PARTAGE). Un agent hors Amitel ne touche pas une fiche Amitel (userNonAmitelAndUtilOnlyAmitel) :
/// la règle de SOC-004 (ServiceComptes.CompteGerableAsync). Ces colonnes sont PROPRES À LA V2 : le compte V3 (soc.Compte) ne les a pas
/// et la recopie ne les porte pas (REC-017 CA03) ; comme le scanner choisi dans « Paramètres » (EcritureScannerDefaut.cs), elles sont
/// lues et écrites dans la fiche RIG v2 de l'agent (UTILISATEUR, par son compte de session), base V2 du greffe sur l'instance de sa base
/// V3 (Q4) -- dans la MÊME transaction que la ligne du journal des gestes de la base V3. Une valeur trop longue pour sa colonne
/// (INFORMATION_SCHEMA de RIG_DEV, lu le 19/12/2026) est refusée.
/// </summary>
public static class PostesAgents
{
    public const string Famille = "compte";

    /// <summary>Les colonnes de UTILISATEUR et leur taille dans RIG_DEV.</summary>
    internal static readonly (string Libelle, string Colonne, int Max, Func<DemandePostes, string?> Lire)[] Colonnes =
    [
        ("Les initiales", "UTLST_INITIALES", 50, d => d.Initiales),
        ("Le scanner par défaut", "UTLST_SCANNER_DEFAUT", 100, d => d.ScannerDefaut),
        ("Le profil de numérisation", "UTLST_PROFIL_SCANNER_DEFAUT", 1000, d => d.ProfilScanner),
        ("L'imprimante du RCS", "UTLST_IMPRIMANTE_DEFAUT_LOT1", 50, d => d.ImprimanteRcs),
        ("L'imprimante du judiciaire", "UTLST_IMPRIMANTE_DEFAUT", 255, d => d.ImprimanteJudiciaire),
        ("Le bac de sortie", "UTLST_BAC_SORTIE", 256, d => d.BacSortie),
    ];

    public static string MotifBaseAbsente(string baseV2) => $"La base RIG v2 du greffe ({baseV2}) est introuvable sur son serveur : les postes de l'agent ne s'y lisent pas.";
    public static string MotifFicheAbsente(string login) => $"Le compte {login} n'a pas de fiche dans RIG v2 pour ce greffe : ses postes ne s'y enregistrent pas.";
    public static string MotifScannerInconnu(string nom) => $"Le scanner « {nom} » n'est pas un scanner actif du greffe : il ne peut pas être donné par défaut.";
    public static string MotifProfilInconnu(string nom) => $"Le profil « {nom} » n'est ni un profil de cet agent ni un profil partagé.";

    // ---------------------------------------------------------------- la liste

    /// <summary>La liste des agents que <paramref name="appelant"/> voit, filtrée comme RIG v2.</summary>
    public static async Task<AgentTrouve[]> RechercherAsync(SqlConnection cn, Appelant appelant, RechercheAgents q, CancellationToken ct)
    {
        var comptes = (await ServiceComptes.LireComptesAsync(cn, null, null, ct)).Where(c => appelant.EstAmitel || !c.EstAdministrateur);
        comptes = (q.Etat?.Trim() ?? "Tous") switch
        {
            "Actif" => comptes.Where(c => !c.Desactive),
            "Inactif" => comptes.Where(c => c.Desactive),
            _ => comptes,
        };
        if (appelant.EstAmitel)
            comptes = (q.Origine?.Trim() ?? "Tous") switch
            {
                "Amitel" => comptes.Where(c => c.EstAmitel),
                "Greffe" => comptes.Where(c => !c.EstAmitel),
                _ => comptes,
            };
        var mots = (q.Texte ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        comptes = comptes.Where(c => mots.All(m => $"{c.CompteWindows} {c.Prenom}".Contains(m, StringComparison.OrdinalIgnoreCase)));
        var retenus = comptes.ToArray();
        var dates = q.DerniereDemande ? await DernieresDemandesAsync(cn, ct) : [];
        return [.. retenus.Select(c => new AgentTrouve(c, dates.TryGetValue(c.Id, out var d) ? d : null))];
    }

    /// <summary>Par compte V3 : la date de création de la dernière demande (par numéro) de son compte V2 (soc.Compte.IdV2).</summary>
    private static async Task<Dictionary<int, DateTime>> DernieresDemandesAsync(SqlConnection cn, CancellationToken ct)
    {
        var dates = new Dictionary<int, DateTime>();
        await using (var existe = new SqlCommand("SELECT OBJECT_ID(N'v2.DEMANDE', N'U');", cn))
            if (await existe.ExecuteScalarAsync(ct) is not int) return dates;
        await using var cmd = new SqlCommand("""
            SELECT c.Id, d.DMND_DATE_CREATION
            FROM soc.Compte AS c
            CROSS APPLY (SELECT TOP (1) DMND_DATE_CREATION FROM v2.DEMANDE WHERE DMND_ID_UTLST = c.IdV2 ORDER BY DMND_ID_DMND DESC) AS d
            WHERE c.IdV2 IS NOT NULL AND d.DMND_DATE_CREATION IS NOT NULL;
            """, cn);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) dates[r.GetInt32(0)] = r.GetDateTime(1);
        return dates;
    }

    // ---------------------------------------------------------------- les postes

    /// <summary>Les postes de <paramref name="compte"/>, lus dans sa fiche RIG v2 (base <paramref name="baseV2"/>).</summary>
    public static async Task<PostesAgent> LireAsync(SqlConnection cn, SqlTransaction? tx, string baseV2, CompteAgent compte, CancellationToken ct)
    {
        var scanners = await ScannersActifsAsync(cn, tx, ct);
        // Dans une transaction (relecture après l'écriture), la base a déjà été vérifiée : EtatBaseV2Async n'en prend pas.
        if (tx is null && await EcritureScannerDefaut.EtatBaseV2Async(cn, baseV2, ct) == 0)
            return Vide(compte, MotifBaseAbsente(baseV2), scanners);
        var b = Sql.Q(baseV2);
        await using var cmd = new SqlCommand($"""
            SELECT UTLST_ID_UTLST, UTLST_INITIALES, UTLST_SCANNER_DEFAUT, UTLST_PROFIL_SCANNER_DEFAUT, UTLST_IMPRIMANTE_DEFAUT_LOT1,
                   UTLST_IMPRIMANTE_DEFAUT, UTLST_BAC_SORTIE
            FROM {b}.dbo.UTILISATEUR WHERE UTLST_LOGIN = @login;
            """, cn, tx);
        cmd.Parameters.Add(new SqlParameter("@login", SqlDbType.VarChar, Math.Max(1, compte.CompteWindows.Length)) { Value = compte.CompteWindows });
        int idV2;
        string?[] v;
        await using (var r = await cmd.ExecuteReaderAsync(ct))
        {
            if (!await r.ReadAsync(ct)) return Vide(compte, MotifFicheAbsente(compte.CompteWindows), scanners);
            idV2 = r.GetInt32(0);
            v = [.. Enumerable.Range(1, 6).Select(i => r.IsDBNull(i) ? null : NulSiVide(r.GetString(i)))];
        }
        return new PostesAgent(compte.Id, compte.CompteWindows, true, null, v[0], v[1], v[2], v[3], v[4], v[5], scanners,
            await ProfilsAsync(cn, tx, baseV2, idV2, ct));
    }

    /// <summary>Donne ses postes à l'agent, dans sa fiche RIG v2, avec la ligne du journal, en une transaction ; le motif d'un refus sinon.</summary>
    public static async Task<ResultatPostes> ModifierAsync(SqlConnection cn, Appelant appelant, string baseV2, DemandePostes d, CancellationToken ct)
    {
        if (await ServiceComptes.CompteGerableAsync(cn, appelant, d.IdCompte, ct) is not { } compte) return new(false, ServiceComptes.MessageIntrouvable, null);
        foreach (var (libelle, _, max, lire) in Colonnes)
            if ((lire(d)?.Trim().Length ?? 0) is var n && n > max) return new(false, $"{libelle} dépasse {max} caractères ({n} saisis) : rien n'est enregistré.", null);
        var avant = await LireAsync(cn, null, baseV2, compte, ct);
        if (!avant.Disponible) return new(false, avant.Motif, avant);
        var scanner = NulSiVide(d.ScannerDefaut);
        if (scanner is not null && !avant.Scanners.Contains(scanner, StringComparer.Ordinal)) return new(false, MotifScannerInconnu(scanner), avant);
        var profil = NulSiVide(d.ProfilScanner);
        if (profil is not null && !avant.Profils.Contains(profil, StringComparer.Ordinal)) return new(false, MotifProfilInconnu(profil), avant);

        var b = Sql.Q(baseV2);
        // Le numéro du scanner : celui de SCANNER au même nom dans RIG v2 (ProfilScanner.GetScannerIdByNom) ; NULL sans nom ou sans table.
        var numero = await EcritureScannerDefaut.EtatBaseV2Async(cn, baseV2, ct) == 2
            ? $"(SELECT TOP (1) SCANR_ID_SCANR FROM {b}.dbo.SCANNER WHERE LTRIM(RTRIM(SCANR_NOM)) = @UTLST_SCANNER_DEFAUT ORDER BY SCANR_ID_SCANR)"
            : "CAST(NULL AS int)";
        await using var tx = (SqlTransaction)await cn.BeginTransactionAsync(ct);
        try
        {
            await using (var cmd = new SqlCommand($"""
                UPDATE {b}.dbo.UTILISATEUR SET {string.Join(", ", Colonnes.Select(c => $"{c.Colonne} = @{c.Colonne}"))},
                    UTLST_ID_SCANNER_DEFAUT = CASE WHEN @UTLST_SCANNER_DEFAUT IS NULL THEN NULL ELSE {numero} END
                WHERE UTLST_LOGIN = @login;
                """, cn, tx))
            {
                foreach (var (_, colonne, max, lire) in Colonnes)
                    cmd.Parameters.Add(new SqlParameter("@" + colonne, SqlDbType.VarChar, max) { Value = (object?)NulSiVide(lire(d)) ?? DBNull.Value });
                cmd.Parameters.Add(new SqlParameter("@login", SqlDbType.VarChar, Math.Max(1, compte.CompteWindows.Length)) { Value = compte.CompteWindows });
                await cmd.ExecuteNonQueryAsync(ct);
            }
            var apres = await LireAsync(cn, tx, baseV2, compte, ct);
            await JournalGestes.EcrireAsync(cn, tx, appelant, d.Ecran, Famille, $"les postes du compte {compte.CompteWindows}", compte.Id.ToString(),
                "a modifie", Instantane(avant), Instantane(apres), ct);
            await tx.CommitAsync(ct);
            return new(true, null, apres);
        }
        catch
        {
            await tx.RollbackAsync(CancellationToken.None);
            throw;
        }
    }

    /// <summary>Les scanners ACTIFS du greffe, par leur nom de pilote (v2.SCANNER de la base V3, comme LectureScanners).</summary>
    private static async Task<string[]> ScannersActifsAsync(SqlConnection cn, SqlTransaction? tx, CancellationToken ct)
    {
        await using (var existe = new SqlCommand("SELECT OBJECT_ID(N'v2.SCANNER', N'U');", cn, tx))
            if (await existe.ExecuteScalarAsync(ct) is not int) return [];
        await using var cmd = new SqlCommand("""
            SELECT DISTINCT LTRIM(RTRIM(SCANR_NOM)) FROM v2.SCANNER
            WHERE SCANR_ENABLED = 1 AND SCANR_NOM IS NOT NULL AND LTRIM(RTRIM(SCANR_NOM)) <> '' ORDER BY 1;
            """, cn, tx);
        var noms = new List<string>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) noms.Add(r.GetString(0));
        return [.. noms];
    }

    /// <summary>Les profils de numérisation de l'agent <paramref name="idV2"/> et les profils partagés (PROFIL_SCANNER de RIG v2).</summary>
    private static async Task<string[]> ProfilsAsync(SqlConnection cn, SqlTransaction? tx, string baseV2, int idV2, CancellationToken ct)
    {
        var b = Sql.Q(baseV2);
        await using (var existe = new SqlCommand($"SELECT OBJECT_ID(N'{b}.dbo.PROFIL_SCANNER', N'U');", cn, tx))
            if (await existe.ExecuteScalarAsync(ct) is not int) return [];
        await using var cmd = new SqlCommand($"""
            SELECT DISTINCT LTRIM(RTRIM(PSCAN_NOM_PROFIL)) FROM {b}.dbo.PROFIL_SCANNER
            WHERE (PSCAN_ID_UTLST = @id OR PSCAN_PARTAGE = 1) AND LTRIM(RTRIM(PSCAN_NOM_PROFIL)) <> '' ORDER BY 1;
            """, cn, tx);
        cmd.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = idV2 });
        var noms = new List<string>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) noms.Add(r.GetString(0));
        return [.. noms];
    }

    private static PostesAgent Vide(CompteAgent c, string motif, string[] scanners)
        => new(c.Id, c.CompteWindows, false, motif, null, null, null, null, null, null, scanners, []);

    private static object Instantane(PostesAgent p)
        => new { p.Initiales, p.ScannerDefaut, p.ProfilScanner, p.ImprimanteRcs, p.ImprimanteJudiciaire, p.BacSortie };

    private static string? NulSiVide(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
