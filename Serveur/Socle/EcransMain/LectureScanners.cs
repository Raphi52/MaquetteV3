using System.Data;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Recopie;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Socle.EcransMain;

/// <summary>
/// « Paramètres » (PROC_PARAMETRES, web/src/ecrans/EcranParametres.tsx) : les SCANNERS déclarés pour le greffe, lus dans la base V3 du
/// greffe (v2.SCANNER recopiée). LECTURE SEULE (LectureV2). Demande du 09/12/2026 : choisir son scanner dans une vue « Paramètres »,
/// ceux qui ne marcheront pas en rouge avec la raison.
///
/// SOURCE (ancien RIG) : la table SCANNER (SCANR_NOM, SCANR_LIBELLE, SCANR_ENABLED) que tiennent l'outil « Gestion des scanners »
/// (Outils\Exe\OutilExploit\PROC_GESTION_SCANNER, Classes\Scanner.cs : « SELECT * FROM dbo.SCANNER ») et la numérisation
/// (RIG\DLL\Processus\PROC_NUM\ETP_SCANNER_\OPE_SCANNER.cs:131-141) : un scanner que le poste trouve est INSÉRÉ désactivé
/// (Scanner.CreateScanner : « désactivé par défaut car insertion automatique en attendant un processus de configuration ») et la
/// numérisation ne propose que ceux qui sont ACTIVÉS, sous leur libellé. Cette lecture les rend TOUS, activés ou non : le pont
/// (Pont/EcranParametres.cs) montre en rouge ceux que RIG ne laisserait pas choisir, au lieu de les taire.
/// ORDRE : par ce que l'écran affiche -- le libellé, ou le nom quand le libellé est vide (un NULL se rangerait sinon en tête,
/// mesuré au banc EcransMainBaseCheck) --, puis par nom. Une base sans la table (greffe d'avant la recopie) ne rend aucun scanner.
///
/// LA FICHE RIG v2 DE L'AGENT (10/12/2026) : <see cref="ScannerFicheV2Async"/> lit le scanner que sa fiche tient déjà
/// (UTILISATEUR.UTLST_SCANNER_DEFAUT, dans la base V2 du greffe, là où EcritureScannerDefaut l'écrit) : l'écran le montre choisi tant
/// que l'agent n'en a choisi aucun dans la V3.
/// </summary>
public static class LectureScanners
{
    private const string Requete = """
        SELECT SCANR_NOM, SCANR_LIBELLE, CASE WHEN SCANR_ENABLED = 1 THEN 1 ELSE 0 END AS Actif
        FROM v2.SCANNER
        WHERE SCANR_NOM IS NOT NULL AND LTRIM(RTRIM(SCANR_NOM)) <> ''
        ORDER BY COALESCE(NULLIF(LTRIM(RTRIM(SCANR_LIBELLE)), ''), LTRIM(RTRIM(SCANR_NOM))), SCANR_NOM
        """;

    /// <summary>Les scanners de la table SCANNER du greffe, activés ou non.</summary>
    public static async Task<ScannersGreffeLus> LireAsync(SqlConnection baseGreffe, CancellationToken ct)
    {
        if (await LectureV2.ValeurAsync(baseGreffe, "SELECT OBJECT_ID(N'v2.SCANNER')", ct) is null) return new([]);
        var lus = new List<ScannerGreffeLu>();
        await using var r = await LectureV2.LireAsync(baseGreffe, Requete, ct);
        while (await r.ReadAsync(ct))
        {
            var nom = FormeLigne.Texte(r, "SCANR_NOM").Trim();
            var libelle = FormeLigne.Texte(r, "SCANR_LIBELLE").Trim();
            lus.Add(new ScannerGreffeLu(nom, libelle.Length > 0 ? libelle : nom, Convert.ToInt32(r["Actif"], System.Globalization.CultureInfo.InvariantCulture) == 1));
        }
        return new ScannersGreffeLus([.. lus]);
    }

    /// <summary>
    /// Le scanner que la fiche RIG v2 de <paramref name="login"/> tient (UTLST_SCANNER_DEFAUT, nom de pilote comme SCANR_NOM), dans la
    /// base <paramref name="baseV2"/> de l'instance de <paramref name="baseGreffe"/> ; null sans valeur, sans compte ou sans base.
    /// </summary>
    public static async Task<string?> ScannerFicheV2Async(SqlConnection baseGreffe, string baseV2, string login, CancellationToken ct)
    {
        if (await EcritureScannerDefaut.EtatBaseV2Async(baseGreffe, baseV2, ct) == 0) return null;
        await using var cmd = new SqlCommand($"SELECT UTLST_SCANNER_DEFAUT FROM {Sql.Q(baseV2)}.dbo.UTILISATEUR WHERE UTLST_LOGIN = @login", baseGreffe);
        // La taille du nom lui-même, comme à l'écriture : un paramètre plus court le tronquerait, et lirait un autre compte.
        cmd.Parameters.Add(new SqlParameter("@login", SqlDbType.VarChar, Math.Max(1, login.Length)) { Value = login });
        return (await cmd.ExecuteScalarAsync(ct)) is string nom && nom.Trim().Length > 0 ? nom.Trim() : null;
    }
}
