using Microsoft.Data.SqlClient;
using RigV3.Serveur.Socle.Courriels;

namespace RigV3.Serveur.Socle.EnvoiDocuments;

/// <summary>
/// Les reglages de l'envoi des documents, section « EnvoiDocuments » de la configuration du serveur :
///  - <c>Liens</c> : HORS PRODUCTION, le dossier du poste ou le document d'un courriel est publie (par defaut %TEMP%\RigV3\liens) ;
///  - <c>IntervalleMinutes</c> : l'intervalle des passages de la file des courriels (<see cref="PassageEnvoiDocuments"/>) ; 0 les eteint. Par
///    defaut 5 minutes sur un serveur de production (Courriels:Production), 0 ailleurs : un serveur de developpement n'envoie un document que
///    quand un agent le demande, ou quand on lance un passage (RoutesEnvoiDocuments.Passage).
/// </summary>
public sealed class OptionsEnvoiDocuments
{
    public const string Section = "EnvoiDocuments";

    /// <summary>Le dossier de publication hors production.</summary>
    public string Liens { get; init; } = Path.Combine(Path.GetTempPath(), "RigV3", "liens");

    /// <summary>L'intervalle des passages de la file, en minutes ; 0 : aucun passage automatique.</summary>
    public int IntervalleMinutes { get; init; }

    /// <summary>Lit la section ; un intervalle negatif arrete le demarrage.</summary>
    public static OptionsEnvoiDocuments Lire(IConfiguration configuration, OptionsCourriels courriels)
    {
        var s = configuration.GetSection(Section);
        var defaut = new OptionsEnvoiDocuments();
        var options = new OptionsEnvoiDocuments
        {
            Liens = string.IsNullOrWhiteSpace(s["Liens"]) ? defaut.Liens : s["Liens"]!.Trim(),
            IntervalleMinutes = s.GetValue("IntervalleMinutes", courriels.Production ? 5 : 0),
        };
        if (options.IntervalleMinutes < 0)
            throw new InvalidOperationException($"EnvoiDocuments:IntervalleMinutes vaut {options.IntervalleMinutes} : un nombre de minutes, 0 pour aucun passage.");
        return options;
    }
}

/// <summary>
/// LE LIEN DU DOCUMENT D'UN COURRIEL. RIG v2 ne joint pas le document : il le publie et met son lien dans le courriel (EmailEnvoye._getLienHttp,
/// EmailEnvoye.cs:857-892) -- copie sous &lt;PARAM_VALEUR_STRING&gt;yyyyMMdd\&lt;guid&gt;.pdf (un partage du serveur web) et lien
/// &lt;PARAM_VALEUR_TEXT&gt;yyyyMMdd/&lt;guid&gt;.pdf, du parametre LIEN_PIECE_JOINTE_MAIL_GREFFE (celui du greffe, sinon le commun).
///
/// La regle « jamais de vrai envoi hors production » de SOC-006 vaut pour le document : HORS PRODUCTION (Courriels:Production faux), il est
/// publie dans un dossier du poste (<see cref="OptionsEnvoiDocuments.Liens"/>) et son lien est l'adresse de ce fichier (file:///…), qu'on ouvre
/// depuis le courriel range dans la boite de depot. EN PRODUCTION, la regle de RIG v2, le parametre lu dans commun.RIG_PARAMETRE de la base du
/// greffe (REC-016) ; absent, l'envoi echoue (« Le parametre (LIEN_PIECE_JOINTE_MAIL_GREFFE) n'existe pas »).
/// </summary>
internal static class PublicationDocuments
{
    internal const string Parametre = "LIEN_PIECE_JOINTE_MAIL_GREFFE";

    /// <summary>Publie <paramref name="pdf"/> et rend le document du courriel (le fichier publie et son lien), ou le motif de l'echec.</summary>
    internal static async Task<(DocumentCourriel? Document, string? Erreur)> PublierAsync(SqlConnection cn, SqlTransaction tx, string greffe, bool production,
                                                                                         string dossierLocal, byte[] pdf, DateTime maintenant, CancellationToken ct)
    {
        string dossier;
        string? baseHttp = null;
        if (production)
        {
            await using var cmd = new SqlCommand("""
                SELECT TOP (1) PARAM_VALEUR_STRING, PARAM_VALEUR_TEXT FROM commun.RIG_PARAMETRE
                WHERE PARAM_NOM = @nom AND (PARAM_CODE_GREFFE = @g OR PARAM_CODE_GREFFE IS NULL OR PARAM_CODE_GREFFE = '')
                ORDER BY CASE WHEN PARAM_CODE_GREFFE = @g THEN 0 ELSE 1 END, PARAM_ID
                """, cn, tx);
            cmd.Parameters.AddWithValue("@nom", Parametre);
            cmd.Parameters.AddWithValue("@g", greffe);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct) || r.IsDBNull(0) || r.IsDBNull(1)) return (null, $"Le parametre ({Parametre}) n'existe pas");
            dossier = r.GetString(0);
            baseHttp = r.GetString(1);
        }
        else dossier = dossierLocal;

        var jour = maintenant.ToString("yyyyMMdd", System.Globalization.CultureInfo.InvariantCulture);
        var nom = Guid.NewGuid().ToString() + ".pdf";
        var fichier = Path.Combine(dossier, jour, nom);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(fichier)!);
            await File.WriteAllBytesAsync(fichier, pdf, ct);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return (null, $"Le document ne se publie pas sous {dossier} ({e.Message})");
        }
        var lien = baseHttp is null ? new Uri(Path.GetFullPath(fichier)).AbsoluteUri : baseHttp + jour + "/" + nom;
        return (new DocumentCourriel(fichier, lien), null);
    }
}
