using System.Globalization;
using System.Text;
using Microsoft.Data.SqlClient;

namespace RigV3.Repetition;

/// <summary>Ce que le rejeu d'une modification d'etablissement secondaire (MB2) ou d'une notification (MY) demande de plus que celui d'une MB1 (lot 4 du plan-30d57fd7) : l'etat d'avant des immatriculations hors
/// ressort, que RIG v2 ne relie pas a l'action qui les change (HORS_RESSORT). Le greffe est celui que nomme la mention.</summary>
internal static partial class RejouerFormalite
{
    private static readonly string[] HorsRessort = ["OETSN", "FETSN", "TETSN", "DAN"];

    /// <summary>Un dossier secondaire, ou qui le devient.</summary>
    private static bool EstSecondaire(string code) => code is "MB2" or "MY" or "MC2" or "MD2" or "MA2" or "MD2B2" || DevientSecondaire(code);

    private static bool DevientSecondaire(string code) => code is "MB1B2" or "MD1D2" or "MA1A2";

    /// <summary>Une transformation (« MD1B1 » : de D1 a B1) : le dossier reprend son type de depart et, s'il a change de registre, son numero d'alors.</summary>
    private static async Task TransformationAvantAsync(SqlConnection v2, SqlConnection v3, string code, int dossier)
    {
        if (code.Length != 5 || code[0] != 'M' || Ecran(code) is null) return;
        var anterieur = T((await LireAsync(v2, "SELECT DSSRC_NUM_ANTERIEUR AS n FROM dbo.DOSSIER_RCS WHERE DSSRC_ID_DSRCS = @s", ("@s", dossier))).Single(), "n");
        await ExecuterSqlAsync(v3, "UPDATE rcs.Dossier SET TypeRcs = @t, NumeroGestion = COALESCE(@n, NumeroGestion), NumeroAnterieur = CASE WHEN @n IS NULL THEN NumeroAnterieur END WHERE Id = @s",
            ("@t", code[1..3]), ("@n", code is "MD1B1" or "MB1D1" or "MD2B2" && anterieur.Length > 0 ? anterieur : null), ("@s", dossier));
    }

    /// <summary>Par evenement, le greffe que la demande notifie.</summary>
    private static Dictionary<string, string> _notifies = [];

    /// <summary>Une notification suivante a change d'autres immatriculations du dossier : seule celle de la demande se compare, sans son rang.</summary>
    private static bool _ressortsMelanges;

    /// <summary>La derniere immatriculation que la demande a pu connaitre : une plus recente du meme greffe est d'une suivante (6934846).</summary>
    private static int _ressortsApres;

    private static bool HorsRessortCompare(Dictionary<string, object?> x, bool v2) => (!v2 || _ressortsApres == 0 || !_notifies.ContainsValue(T(x, "HRRSS_CODE_GREFFE")) || Convert.ToInt32(x["HRRSS_ID_HRRSS"], CultureInfo.InvariantCulture) <= _ressortsApres) && (!_ressortsMelanges || _notifies.ContainsValue(T(x, "HRRSS_CODE_GREFFE")));

    private static string SansAccent(string texte) => new([.. texte.Normalize(NormalizationForm.FormD).Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant)]);

    /// <summary>Un etablissement secondaire se designe par son NIC, ou par sa voie quand il n'en a pas.</summary>
    private static async Task<string> DesignationAsync(SqlConnection v2, Dictionary<string, object?> e)
        => T(e, "ETBLS_NIC") is { Length: > 0 } nic ? nic : T(await AdresseAsync(v2, e["ETBLS_ID_ADRBS"]), "ADRBS_NOM_VOIE");

    /// <summary>Une fois l'etat d'avant remis dans la V3 : le NIC ou la voie que portent plusieurs secondaires ouverts se precise de son rang, comme le fait le choix a l'ecran (6810824, 6795521).</summary>
    private static async Task PreciserAsync(SqlConnection v3, List<Dictionary<string, string>> lignes, List<Dictionary<string, object?>> anciens, int dossier)
    {
        foreach (var l in lignes.Where(x => x.GetValueOrDefault("Établissement", "") is not ("" or "principal" or "siège")))
        {
            var memes = await LireAsync(v3, "SELECT e.Id, e.Ordre FROM rcs.Etablissement AS e LEFT JOIN rcs.Adresse AS a ON a.Id = e.IdAdresse WHERE e.IdDossier = @s AND e.EstSupprime = 0 AND e.TypeAdresse IN ('EC', 'EPAM') AND (e.Nic = @c OR a.NomVoie = @c)",
                ("@s", dossier), ("@c", l["Établissement"]));
            if (memes.Count > 1 && memes.FirstOrDefault(m => anciens.Any(a => Convert.ToInt32(a["ETBLS_ID_ETBLS"], CultureInfo.InvariantCulture) == Convert.ToInt32(m["Id"], CultureInfo.InvariantCulture))) is { } sien)
            {
                // Rouverts par l'outil, deux secondaires portent parfois le meme rang ; au dossier, chacun a le sien (6795521).
                if (memes.Count(m => Equals(m["Ordre"], sien["Ordre"])) > 1)
                {
                    sien["Ordre"] = memes.Max(m => Convert.ToInt32(m["Ordre"], CultureInfo.InvariantCulture)) + 1;
                    await ExecuterSqlAsync(v3, "UPDATE rcs.Etablissement SET Ordre = @r WHERE Id = @i", ("@r", sien["Ordre"]), ("@i", sien["Id"]));
                }
                l["Établissement"] += $" (rang {sien["Ordre"]})";
            }
        }
    }

    private static async Task HorsRessortAvantAsync(SqlConnection v3, Func<string, Task<List<Dictionary<string, object?>>>> q, HashSet<string> coches, Dictionary<string, string> textes, int dossier)
    {
        (_notifies, _ressortsMelanges) = ([], false);
        if (!coches.Overlaps(["OETSN", "FETSN"])) return;
        _ressortsApres = 0;
        _ressortsMelanges = _suivantes.Count > 0 && (await q($"SELECT TOP (1) 1 AS n FROM dbo.EVENEMENT_RCS WHERE EVNRC_CODE_EVENEMENT_RCS IN ('OETSN', 'FETSN') AND EVNRC_ID_ACTRC IN ({string.Join(", ", _suivantes)})")).Count > 0;
        var lignes = await q("SELECT h.*, R_CODEGREFFE_SIMPLIFIE_EDIT AS Nom FROM dbo.HORS_RESSORT AS h LEFT JOIN dbo.CODE_GREFFE ON R_CODEGREFFE_VALEUR = HRRSS_CODE_GREFFE WHERE HRRSS_ID_DSRCS = @s ORDER BY HRRSS_ID_HRRSS DESC");
        int Id(Dictionary<string, object?> x) => Convert.ToInt32(x["HRRSS_ID_HRRSS"], CultureInfo.InvariantCulture);
        foreach (var c in new[] { "FETSN", "OETSN" }.Where(coches.Contains))
        {
            var texte = SansAccent(textes.TryGetValue(c, out var sien) ? sien : string.Join(" ", textes.Values));
            // Celle qu'on ferme est fermee aujourd'hui ; celle qu'on ouvre ne l'est que si une suivante l'a fermee.
            var candidates = lignes.Where(x => SansAccent(T(x, "Nom")) is { Length: > 0 } nom && texte.Contains(nom, StringComparison.Ordinal)).OrderByDescending(x => Vrai(x["HRRSS_SUPPRIME"]) == (c == "FETSN")).ThenByDescending(x => SansAccent(T(x, "Nom")).Length);
            if ((c == "FETSN" ? candidates.ThenByDescending(x => Convert.ToInt32(x["HRRSS_NUM_ORDRE"], CultureInfo.InvariantCulture)) : candidates.ThenByDescending(Id)).FirstOrDefault() is not { } ligne) continue;
            var greffe = _notifies[c] = T(ligne, "HRRSS_CODE_GREFFE");
            if (coches.Contains("OETSN") != coches.Contains("FETSN")) _ressortsApres = Math.Max(_ressortsApres, c == "OETSN" ? 0 : Id(ligne));
            // Ouverte par cette demande, fermee depuis (6851534) : son rang et sa fermeture sont d'une suivante, meme quand RIG v2 n'en garde pas l'action.
            if (c == "OETSN" && !coches.Contains("FETSN") && Vrai(ligne["HRRSS_SUPPRIME"])) _ressortsMelanges = true;
            await ExecuterSqlAsync(v3, c == "OETSN" ? "DELETE FROM rcs.ImmatriculationExterieure WHERE IdDossier = @s AND CodeGreffe = @g AND Id >= @i"
                : """
                  DELETE FROM rcs.ImmatriculationExterieure WHERE IdDossier = @s AND CodeGreffe = @g AND Id > @i;
                  UPDATE rcs.ImmatriculationExterieure SET EstSupprimee = 0, DateFin = NULL, Ordre = 1 + (SELECT ISNULL(MAX(Ordre), 0) FROM rcs.ImmatriculationExterieure WHERE IdDossier = @s AND EstSupprimee = 0) WHERE Id = @i
                  """, ("@s", dossier), ("@g", greffe), ("@i", Id(ligne)));
        }
    }
}
