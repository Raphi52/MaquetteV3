using System.Data;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Recopie;

namespace RigV3.Serveur.Socle.EcransMain;

/// <summary>
/// « Paramètres » (PROC_PARAMETRES) : le scanner que l'agent choisit est AUSSI écrit dans SA fiche de RIG v2, pour que la
/// numérisation de RIG v2 le prenne (demande du 10/12/2026 : « enregistre aussi le scanner choisi dans
/// UTILISATEUR.UTLST_SCANNER_DEFAUT de l'agent »).
///
/// SOURCE (ancien RIG) : la fiche de l'agent, Outils\Exe\Processus\PROC_UTILISATEUR\Edition\OPE_EDITION_UTILISATEUR.cs:329-350 --
/// le scanner choisi va dans UTLST_SCANNER_DEFAUT (le NOM de pilote, SCANR_NOM : « DR-S150 JU410922:172.20.5.27 » pour
/// pierre.dufour dans RIG_DEV), et son numéro dans UTLST_ID_SCANNER_DEFAUT (ProfilScanner.GetScannerIdByNom,
/// RigMetier\Divers\ProfilScanner.cs:50 : « SELECT SCANR_ID_SCANR FROM dbo.SCANNER where SCANR_NOM = ... »), NULL s'il n'y est
/// pas. La numérisation relit UTLST_SCANNER_DEFAUT et prend le premier scanner WIA ou TWAIN du poste dont le nom le CONTIENT
/// (PROC_NUM\ETP_SCANNER_\OPE_SCANNER.cs:178-183). Le profil (UTLST_PROFIL_SCANNER_DEFAUT) n'est pas touché, comme dans la fiche.
///
/// POURQUOI PAS PAR LA RECOPIE : le compte de l'agent est une fiche partagée (soc.Compte, Serveur/Recopie/FichesV3.cs, REC-017),
/// mais les réglages du poste de la V2 n'y ont pas de colonne (REC-017 CA03) : la recopie n'écrit jamais ces deux colonnes, et la
/// remontée ne compare que les colonnes de la fiche. Les leur ajouter écraserait, au premier changement d'un compte, le scanner
/// que RIG v2 tient déjà (la V3 n'a jamais repris cette valeur). L'écriture est donc DIRECTE et bornée à ces deux colonnes de la
/// ligne de l'agent, dans la base V2 du greffe, sur l'instance de sa base V3 (Q4) -- comme l'applicateur de la recopie
/// (TableRecopiee.NomV2Sql, Serveur/Recopie/FichesRecopiees.cs:59). L'agent est retrouvé par son nom de session
/// (soc.Compte.CompteWindows = UTLST_LOGIN, la clé de la recopie du compte).
///
/// Rien n'est écrit, et le motif est rendu, quand : le nom dépasse la colonne (varchar(100) dans RIG_DEV, quand SCANR_NOM en
/// prend 200) ; la base V2 du catalogue n'est pas sur cette instance, ou n'a pas la table UTILISATEUR ; le compte n'y est pas.
/// </summary>
public static class EcritureScannerDefaut
{
    /// <summary>La taille de UTLST_SCANNER_DEFAUT (INFORMATION_SCHEMA.COLUMNS de RIG_DEV, lu le 10/12/2026).</summary>
    public const int Longueur = 100;

    public static string MotifTropLong(int longueur)
        => $"Nom de scanner trop long pour votre fiche RIG v2 ({longueur} caractères, {Longueur} au plus) : la numérisation de RIG v2 garde votre ancien scanner.";

    public static string MotifBaseAbsente(string baseV2)
        => $"La base RIG v2 du greffe ({baseV2}) est introuvable sur son serveur : la numérisation de RIG v2 garde votre ancien scanner.";

    public static string MotifCompteAbsent(string login)
        => $"Votre compte ({login}) n'existe pas dans RIG v2 pour ce greffe : la numérisation de RIG v2 ne connaîtra pas votre scanner.";

    /// <summary>
    /// Écrit <paramref name="nom"/> (vide : aucun scanner) dans la fiche RIG v2 de <paramref name="login"/>, base
    /// <paramref name="baseV2"/> de l'instance de <paramref name="baseGreffe"/>.
    /// </summary>
    public static async Task<ScannerDefautV2> EcrireAsync(SqlConnection baseGreffe, string baseV2, string login, string nom, CancellationToken ct)
    {
        nom = (nom ?? "").Trim();
        if (nom.Length > Longueur) return new(false, null, MotifTropLong(nom.Length));

        var b = Sql.Q(baseV2);
        var etat = await EtatBaseV2Async(baseGreffe, baseV2, ct);
        if (etat == 0) return new(false, null, MotifBaseAbsente(baseV2));

        // Le numéro du scanner : celui de SCANNER au même nom (ProfilScanner.GetScannerIdByNom) ; NULL sans nom ou sans la table.
        var numero = etat == 2
            ? $"(SELECT TOP (1) SCANR_ID_SCANR FROM {b}.dbo.SCANNER WHERE LTRIM(RTRIM(SCANR_NOM)) = @nom ORDER BY SCANR_ID_SCANR)"
            : "CAST(NULL AS int)";
        await using var ecrire = new SqlCommand($"""
            DECLARE @id int = CASE WHEN @nom IS NULL THEN NULL ELSE {numero} END;
            UPDATE {b}.dbo.UTILISATEUR SET UTLST_SCANNER_DEFAUT = @nom, UTLST_ID_SCANNER_DEFAUT = @id WHERE UTLST_LOGIN = @login;
            SELECT @@ROWCOUNT AS Lignes, @id AS Id;
            """, baseGreffe);
        ecrire.Parameters.Add(new SqlParameter("@nom", SqlDbType.VarChar, 200) { Value = nom.Length == 0 ? DBNull.Value : nom });
        // La taille du nom lui-même (UTLST_LOGIN est varchar(35)) : un paramètre plus court le tronquerait, et viserait un autre compte.
        ecrire.Parameters.Add(new SqlParameter("@login", SqlDbType.VarChar, Math.Max(1, login.Length)) { Value = login });
        await using var r = await ecrire.ExecuteReaderAsync(ct);
        await r.ReadAsync(ct);
        var lignes = r.GetInt32(0);
        int? id = r.IsDBNull(1) ? null : r.GetInt32(1);
        return lignes == 0 ? new(false, null, MotifCompteAbsent(login)) : new(true, id, null);
    }

    /// <summary>
    /// Ce que l'instance de <paramref name="baseGreffe"/> tient de la base V2 <paramref name="baseV2"/> : 0 = ni la base ni sa table
    /// UTILISATEUR, 1 = UTILISATEUR sans SCANNER, 2 = les deux. Partagé avec la lecture de la fiche (LectureScanners.ScannerFicheV2Async).
    /// Une base hors ligne (le jour J coupe la V2 ainsi) compte comme absente : DB_ID la trouve, mais la lire lève l'erreur 942 -- d'où le
    /// test de son état AVANT tout OBJECT_ID, dans une autre branche du IF (mesuré le 19/12/2026, lot 7 du plan-72560f4a : 500 sur la liste
    /// des scanners de la copie de dev, base V2 hors ligne ; tests/SansV2Check, section 5). Une base en lecture seule aussi : c'est l'archive d'un greffe passe (SOC-208).
    /// </summary>
    internal static async Task<int> EtatBaseV2Async(SqlConnection baseGreffe, string baseV2, CancellationToken ct, SqlTransaction? tx = null)
    {
        var b = Sql.Q(baseV2);
        await using var cmd = new SqlCommand($"""
            IF DB_ID(@base) IS NULL OR DATABASEPROPERTYEX(@base, 'Status') <> N'ONLINE' OR DATABASEPROPERTYEX(@base, 'Updateability') = N'READ_ONLY' SELECT 0;
            ELSE SELECT CASE WHEN OBJECT_ID(N'{b}.dbo.UTILISATEUR') IS NULL THEN 0
                             WHEN OBJECT_ID(N'{b}.dbo.SCANNER') IS NULL THEN 1 ELSE 2 END;
            """, baseGreffe, tx);
        cmd.Parameters.Add(new SqlParameter("@base", SqlDbType.NVarChar, 128) { Value = baseV2 });
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct), System.Globalization.CultureInfo.InvariantCulture);
    }
}
