using System.Data;
using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;
using static RigV3.Serveur.Socle.EcransMain.LectureDemandes;

namespace RigV3.Serveur.Socle.EcransMain;

/// <summary>
/// « Créer une audience » (web/src/ecrans/EcranAudiences.tsx) : les listes de saisie de la creation et les audiences a venir, lues
/// dans la base V3 du greffe. LECTURE SEULE (LectureV2). Plan « RIG v3 100 % fonctionnel », lot 7, 26/11/2026 (marche du lot 17).
///
/// SOURCE (ancien RIG) : PROC_AUDIENCE, Etapes\OPE_CREATION_AUDIENCE.cs -- ses listes sont celles des tables de reference liees a
/// l'audience (:30-36) : le type (AUDNC_TYPE_AUD_CAB -> TYPE_AUD_CAB), la chambre (CHAMBRE), la section (SECTION), et les types de
/// classement admis (OPE_TYPE_CLASSEMENT_ADMIS -> TYPE_CLASSEMENT) ; une liste de saisie ne propose que les valeurs utilisables en
/// saisie (*_UTILISABLE_SAISIE), un type d'AUDIENCE (R_TYPEAUDCAB_AUDIENCE = 1 : un cabinet n'est pas cree ici). Libelles a l'ecran.
/// LES AUDIENCES A VENIR : RIG v2 n'en montre pas a la creation ; l'ecran V3 les liste (il les declarait). Elles sont lues dans
/// AUDIENCE_CABINET comme la recherche d'audience (AudiencesV2.cs) : audiences (AUDNC_AUDIENCE = 1) du jour et apres, par date et
/// heure, avec le nombre d'affaires au role (APPEL_AFFAIRE). « Publiée sur le web » = non AUDNC_NON_DISPONIBLE_WEB (la case de RIG
/// v2 dit « Non disponible dans les choix d'Audience WEB », OPE_CREATION_AUDIENCE.Designer.cs:154).
/// LA CREATION elle-meme : EcritureAudiences.cs (route ModuleAudiences.cs, plan « parcours complet », lot 9, 28/11/2026) ; elle ecrit les
/// CODES des listes, que la lecture rend avec leur libelle (AudiencesProgrammeesLues.Options).
/// </summary>
public static class LectureAudiences
{
    /// <summary>Le nombre d'audiences montrees.</summary>
    public const int Plafond = 200;

    private const string Requete = """
        SELECT TOP (@plafond) a.Id, a.TypeAudience, a.Chambre AS CodeChambre, a.Section AS CodeSection, a.TypesClassementAdmis, a.DateAudience, a.Heure, COALESCE(t.Libelle, a.TypeAudience) AS Type,
               COALESCE(ch.Libelle, a.Chambre) AS Chambre, COALESCE(se.Libelle, a.Section) AS Section,
               CONVERT(bit, ISNULL(a.EstPublique, 0)) AS Publique, CONVERT(bit, ISNULL(a.EstNonDisponibleWeb, 0)) AS NonDisponibleWeb,
               (SELECT COUNT(*) FROM pcol.AppelAffaire AS aa WHERE aa.IdAudience = a.Id) AS Affaires, COUNT(*) OVER () AS Total
        FROM pcol.Audience AS a
        LEFT JOIN pcol.TypeAudience AS t ON t.Code = a.TypeAudience
        LEFT JOIN pcol.Chambre AS ch ON ch.Code = a.Chambre
        LEFT JOIN pcol.Section AS se ON se.Code = a.Section
        WHERE a.EstAudience = 1 AND a.DateAudience >= @jour
        ORDER BY a.DateAudience, a.Heure, a.Id
        """;

    /// <summary>Les audiences a venir a partir de <paramref name="aujourdhui"/>, et les listes de la creation.</summary>
    public static async Task<AudiencesProgrammeesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, CancellationToken ct, int plafond = Plafond)
    {
        var lignes = new List<AudienceProgrammeeLue>();
        var total = 0;
        await using (var lu = await LectureV2.LireAsync(baseGreffe, Requete, ct, new SqlParameter("@plafond", SqlDbType.Int) { Value = plafond },
                         new SqlParameter("@jour", SqlDbType.DateTime) { Value = aujourdhui.Date }))
            while (await lu.ReadAsync(ct))
            {
                total = Convert.ToInt32(lu["Total"], CultureInfo.InvariantCulture);
                lignes.Add(new AudienceProgrammeeLue(lu["DateAudience"] as DateTime?, Chaine(lu, "Heure"), Chaine(lu, "Type"), Chaine(lu, "Chambre"),
                    Chaine(lu, "Section"), lu["Publique"] is true, lu["NonDisponibleWeb"] is true,
                    Convert.ToInt32(lu["Affaires"], CultureInfo.InvariantCulture))
                {
                    Id = Convert.ToInt32(lu["Id"], CultureInfo.InvariantCulture), CodeType = Chaine(lu, "TypeAudience"), CodeChambre = Chaine(lu, "CodeChambre"),
                    CodeSection = Chaine(lu, "CodeSection"), Classements = Chaine(lu, "TypesClassementAdmis"),
                });
            }
        var options = new List<OptionAudience>();
        var types = await ListeAsync(baseGreffe, OptionAudience.Types, ListeDeCodes.ChoixSql("pcol.TypeAudience", "EstAudience = 1"), options, ct);
        var chambres = await ListeAsync(baseGreffe, OptionAudience.Chambres, ListeDeCodes.ChoixSql("pcol.Chambre"), options, ct);
        var sections = await ListeAsync(baseGreffe, OptionAudience.Sections, ListeDeCodes.ChoixSql("pcol.Section"), options, ct);
        var classements = await ListeAsync(baseGreffe, OptionAudience.Classements, """
            SELECT R_TYPECLASSE_VALEUR AS C, R_TYPECLASSE_LIBELLE_ECRAN AS L FROM v2.TYPE_CLASSEMENT WHERE R_TYPECLASSE_UTILISABLE_SAISIE = 1
            ORDER BY R_TYPECLASSE_LIBELLE_ECRAN, R_TYPECLASSE_VALEUR
            """, options, ct);
        return new AudiencesProgrammeesLues([.. lignes], total, types, chambres, sections, classements) { Options = [.. options] };
    }

    /// <summary>Les libelles d'une liste (distincts, a l'ecran) ; chaque valeur et son code vont aussi dans <paramref name="options"/>.</summary>
    private static async Task<string[]> ListeAsync(SqlConnection cn, string liste, string sql, List<OptionAudience> options, CancellationToken ct)
    {
        var valeurs = new List<string>();
        await using var lu = await LectureV2.LireAsync(cn, sql, ct);
        while (await lu.ReadAsync(ct))
        {
            if (Chaine(lu, "L") is not { Length: > 0 } v) continue;
            if (!valeurs.Contains(v)) valeurs.Add(v);
            options.Add(new OptionAudience(liste, Chaine(lu, "C"), v));
        }
        return [.. valeurs];
    }
}
