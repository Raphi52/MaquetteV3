using System.Data;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Recopie;
using RigV3.Serveur.Socle.EcransMain;

namespace RigV3.Serveur.Socle.Comptes;

/// <summary>
/// TRA-016 (plan « Reconstruction de RIG — phase 3 », lot 10) : LES POSTES DE NUMÉRISATION DU GREFFE -- « Gestion des scanners » de RIG
/// v2 (fonction GESTSCAN, réservée à Amitel ; Outils\Exe\OutilExploit\PROC_GESTION_SCANNER, Etapes\OPE_SCANNER.cs).
/// Ce que l'écran « Paramètres » faisait déjà n'est pas refait : déclarer un scanner trouvé sur le poste (EcritureDeclarationScanner.cs),
/// l'activer (EcritureActivationScanner.cs), choisir le sien (EcritureScannerDefaut.cs). Ce fichier ajoute ce que l'outil de RIG v2
/// fait de plus :
///   - la LISTE filtrée : Actifs / Inactifs / Tous (ult_GroupRadioButton1 « A », « I », « T ») et plein texte sur le libellé et le nom
///     (_InitFulltext : « SCANR_LIBELLE + " " + SCANR_NOM ») ; avec, en plus, le nombre d'agents qui l'ont par défaut ;
///   - RENOMMER et DÉSACTIVER (_SauverChangements : SCANR_LIBELLE et SCANR_ENABLED ; une ligne au libellé vide n'est pas enregistrée --
///     ici refusée avec son motif, plutôt que tue) ;
///   - SUPPRIMER (_Supprimer) : refusé, au mot près, quand un agent l'a par défaut (« Le scanner à supprimer est utilisé comme scanner
///     par défaut. », compte de dbo.UTILISATEUR.UTLST_SCANNER_DEFAUT).
/// OÙ : comme l'activation (EcritureActivationScanner.cs), dans la base V3 du greffe SEULE (v2.SCANNER), dans UNE transaction avec la
/// ligne du journal des gestes. La base V3 fait foi (lot 6 du plan-72560f4a, 19/12/2026 : la V3 vit sans la base V2) ; tant que la base
/// RIG v2 du greffe existe, la RECOPIE y porte le changement (règle de SCANNER, Serveur/Recopie/ReglesParametresGreffe.cs), pour que la
/// numérisation de RIG v2 le voie. Seul le nombre d'agents qui l'ont par défaut se lit encore dans la base V2 : la fiche UTILISATEUR, que
/// la recopie ne porte pas (REC-017 CA03), comme LectureScanners.ScannerFicheV2Async ; sans elle (absente ou hors ligne), personne. Le
/// scanner est désigné par son NOM de pilote (SCANR_NOM, la clé qu'emploient la numérisation, la fiche de l'agent, « Paramètres » et la
/// recopie).
/// </summary>
public static class ScannersGreffe
{
    public const string Famille = "scanner";
    public const string MotifReserveAmitel = "Seul un agent d'Amitel gère les scanners du greffe, comme dans « Gestion des scanners » de RIG v2.";
    public const string MotifLibelle = "Le libellé du scanner est obligatoire : rien n'est enregistré.";
    public const string MotifUtilise = "Le scanner à supprimer est utilisé comme scanner par défaut.";
    public const int LongueurLibelle = 100;   // SCANR_LIBELLE varchar(100) (RIG_DEV, lu le 19/12/2026)

    public static string MotifInconnu(string nom) => $"Le scanner « {nom} » n'est pas dans les scanners du greffe : rien n'est fait.";

    /// <summary>Les scanners du greffe (v2.SCANNER de la base V3), filtrés.</summary>
    public static async Task<ScannerDuGreffe[]> RechercherAsync(SqlConnection cn, string baseV2, RechercheScanners q, CancellationToken ct)
    {
        var tous = await LireAsync(cn, null, await FicheV2Async(cn, baseV2, ct), null, ct);
        var mots = (q.Texte ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return [.. tous.Where(s => (q.Etat?.Trim() ?? "Tous") switch { "Actif" => s.Actif, "Inactif" => !s.Actif, _ => true })
                       .Where(s => mots.All(m => $"{s.Libelle} {s.Nom}".Contains(m, StringComparison.OrdinalIgnoreCase)))];
    }

    /// <summary>Renommer, activer ou désactiver le scanner <see cref="DemandeScanner.Nom"/>.</summary>
    public static async Task<ResultatScanner> ModifierAsync(SqlConnection cn, Appelant appelant, string baseV2, DemandeScanner d, CancellationToken ct)
    {
        var nom = (d.Nom ?? "").Trim();
        var libelle = (d.Libelle ?? "").Trim();
        if (libelle.Length == 0) return new(false, MotifLibelle, null);
        if (libelle.Length > LongueurLibelle) return new(false, $"Le libellé dépasse {LongueurLibelle} caractères ({libelle.Length} saisis) : rien n'est enregistré.", null);
        var fiche = await FicheV2Async(cn, baseV2, ct);
        if (await LireAsync(cn, null, fiche, nom, ct) is not [var avant]) return new(false, MotifInconnu(nom), null);
        return await JouerAsync(cn, appelant, d.Ecran, nom, "a modifie", avant,
            "UPDATE v2.SCANNER SET SCANR_LIBELLE = @libelle, SCANR_ENABLED = @actif WHERE LTRIM(RTRIM(SCANR_NOM)) = @nom;",
            fiche, ct, ("@libelle", libelle), ("@actif", d.Actif));
    }

    /// <summary>Supprimer le scanner <see cref="ScannerVise.Nom"/>, que personne n'a par défaut.</summary>
    public static async Task<ResultatScanner> SupprimerAsync(SqlConnection cn, Appelant appelant, string baseV2, ScannerVise d, CancellationToken ct)
    {
        var nom = (d.Nom ?? "").Trim();
        var fiche = await FicheV2Async(cn, baseV2, ct);
        if (await LireAsync(cn, null, fiche, nom, ct) is not [var avant]) return new(false, MotifInconnu(nom), null);
        if (avant.Utilisateurs > 0) return new(false, MotifUtilise, avant);
        return await JouerAsync(cn, appelant, d.Ecran, nom, "a supprime", avant,
            "DELETE FROM v2.SCANNER WHERE LTRIM(RTRIM(SCANR_NOM)) = @nom;", fiche, ct);
    }

    /// <summary>La base V2 du greffe si sa fiche UTILISATEUR se lit (EcritureScannerDefaut.EtatBaseV2Async) ; null sinon : personne n'y a
    /// de scanner par défaut. Lue avant toute transaction (la requête d'état n'en prend pas).</summary>
    private static async Task<string?> FicheV2Async(SqlConnection cn, string baseV2, CancellationToken ct)
        => await EcritureScannerDefaut.EtatBaseV2Async(cn, baseV2, ct) > 0 ? baseV2 : null;

    private static async Task<ResultatScanner> JouerAsync(SqlConnection cn, Appelant appelant, string? ecran, string nom, string verbe,
                                                          ScannerDuGreffe avant, string sql, string? ficheV2, CancellationToken ct,
                                                          params (string Nom, object Valeur)[] parametres)
    {
        await using var tx = (SqlTransaction)await cn.BeginTransactionAsync(ct);
        try
        {
            await using (var cmd = new SqlCommand(sql, cn, tx))
            {
                cmd.Parameters.Add(new SqlParameter("@nom", SqlDbType.VarChar, 200) { Value = nom });
                foreach (var (n, v) in parametres)
                    cmd.Parameters.Add(v is bool b ? new SqlParameter(n, SqlDbType.Bit) { Value = b } : new SqlParameter(n, SqlDbType.VarChar, LongueurLibelle) { Value = v });
                await cmd.ExecuteNonQueryAsync(ct);
            }
            var apres = (await LireAsync(cn, tx, ficheV2, nom, ct)).FirstOrDefault();
            await JournalGestes.EcrireAsync(cn, tx, appelant, ecran, Famille, $"le scanner {avant.Libelle}", avant.Id.ToString(), verbe, avant, apres, ct);
            await tx.CommitAsync(ct);
            return new(true, null, apres);
        }
        catch
        {
            await tx.RollbackAsync(CancellationToken.None);
            throw;
        }
    }

    /// <summary>Les scanners de v2.SCANNER (un seul si <paramref name="nom"/> est donné ; aucun pour un nom vide), avec le nombre d'agents qui
    /// l'ont par défaut dans la fiche RIG v2 <paramref name="ficheV2"/> (UTILISATEUR.UTLST_SCANNER_DEFAUT, la règle de _Supprimer) ; zéro
    /// sans elle.</summary>
    private static async Task<ScannerDuGreffe[]> LireAsync(SqlConnection cn, SqlTransaction? tx, string? ficheV2, string? nom, CancellationToken ct)
    {
        if (nom is { Length: 0 }) return [];
        await using (var existe = new SqlCommand("SELECT OBJECT_ID(N'v2.SCANNER', N'U');", cn, tx))
            if (await existe.ExecuteScalarAsync(ct) is not int) return [];
        var utilisateurs = ficheV2 is not null
            ? $"(SELECT COUNT(*) FROM {Sql.Q(ficheV2)}.dbo.UTILISATEUR AS u WHERE LTRIM(RTRIM(u.UTLST_SCANNER_DEFAUT)) = LTRIM(RTRIM(s.SCANR_NOM)))"
            : "0";
        await using var cmd = new SqlCommand($"""
            SELECT s.SCANR_ID_SCANR, LTRIM(RTRIM(s.SCANR_NOM)), LTRIM(RTRIM(ISNULL(s.SCANR_LIBELLE, ''))), s.SCANR_ENABLED, {utilisateurs}
            FROM v2.SCANNER AS s
            WHERE s.SCANR_NOM IS NOT NULL AND LTRIM(RTRIM(s.SCANR_NOM)) <> '' {(nom is null ? "" : "AND LTRIM(RTRIM(s.SCANR_NOM)) = @nom")}
            ORDER BY COALESCE(NULLIF(LTRIM(RTRIM(s.SCANR_LIBELLE)), ''), LTRIM(RTRIM(s.SCANR_NOM))), s.SCANR_NOM;
            """, cn, tx);
        if (nom is not null) cmd.Parameters.Add(new SqlParameter("@nom", SqlDbType.VarChar, 200) { Value = nom });
        var lus = new List<ScannerDuGreffe>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            var n = r.GetString(1);
            var l = r.GetString(2);
            lus.Add(new ScannerDuGreffe(r.GetInt32(0), n, l.Length > 0 ? l : n, r.GetBoolean(3), r.GetInt32(4)));
        }
        return [.. lus];
    }
}
