using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransMain;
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
}
