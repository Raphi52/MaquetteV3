using System.Data;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Socle.Greffes;
using RigV3Desktop;

namespace RigV3.Serveur.Socle.EcransMain;

/// <summary>
/// LES DOSSIERS LES PLUS VRAISEMBLABLES D'UNE COMMANDE WEB que l'automate n'a pas rattachée (demande du 17/12/2026, conv-2688 : un champ qui
/// propose la valeur la plus probable). LECTURE SEULE (LectureV2) ; rien n'est retenu ici, l'agent choisit.
///
/// POURQUOI UNE RECHERCHE À PART : celle du rapprochement (LectureEntreprisesRequi, le REQUI de RIG v2) exige le SIREN exact, puis la raison
/// sociale contenue telle quelle. Une commande qui la met en échec -- 140 des 150 ratées de la copie de dev -- n'a donc AUCUN dossier à
/// comparer. Ici la base rend large (un SIREN à une faute près, le n° de gestion, un nom qui partage le début d'un mot), puis la règle
/// commune à l'écran (Metier/VraisemblanceDossier.cs) classe et écarte ce qui ne ressemble à rien. Les dossiers gardés sont relus par
/// LectureEntreprisesRequi : mêmes adresses, inscriptions et procédures collectives que le rapprochement.
/// LES NON-INSCRITS AUSSI (demande du 17/12/2026), comme le rapprochement de NéoRIG (CibleRattachementRepository.cs:329-332) : sur RIG_DEV,
/// 94 commandes sans aucun dossier RCS ont un non-inscrit à leur SIREN. À ressemblance égale, le dossier RCS passe devant (l'ordre V2).
/// LIMITE : un nom dont le début de CHAQUE mot est faux, sans SIREN proche, n'est pas trouvé ; l'agent le tape dans le champ.
/// </summary>
public static class PropositionsCommandesWeb
{
    /// <summary>Les dossiers rendus : ceux qui ressemblent à la commande, ou ceux du texte tapé.</summary>
    public const int Nombre = 8, NombreTape = 20;

    /// <summary>Ce que la base rend au plus avant le classement.</summary>
    private const int Plafond = 400;

    /// <summary>Les lettres d'un mot que la base compare : son début, pour qu'une graphie voisine passe (« TRANSPORT » / « TRANSPORTS »).</summary>
    private const int Debut = 4;

    private const string SansAccent = "COLLATE SQL_Latin1_General_CP1_CI_AI";

    /// <summary>Les mots cherchés : un paramètre chacun (@m0 à @m5), absent il ne trouve rien. Lus par OPENJSON à chaque dossier, la même
    /// recherche prenait 0,45 s sur les 10 458 dossiers de la copie de dev (mesuré le 17/12/2026).</summary>
    private const int MotsMax = 6;

    private static string ParMot(string joint, Func<string, string> test) => string.Join(joint, Enumerable.Range(0, MotsMax).Select(i => test($"@m{i}")));

    private static string Lues(int nonInscrit, string fiches, string adresse) => $"""
        SELECT {nonInscrit} AS NonInscrit, s.Id, s.Siren, REPLACE(ISNULL(s.NumeroGestion, ''), ' ', '') AS Gestion, {LectureEntreprisesRequi.Nom} AS Designation,
               a.Localite, CASE WHEN s.DateRadiation IS NULL THEN 0 ELSE 1 END AS Radie
        FROM {fiches} AS s JOIN rcs.Identite AS e ON e.Id = s.IdIdentite LEFT JOIN rcs.Adresse AS a ON a.Id = {adresse}
        """;

    /// <summary>Les dossiers RCS et, quand la base en porte, les non-inscrits.</summary>
    private static string Fiches(bool nonInscrits) => $"""
        FROM ({Lues(0, "(SELECT * FROM rcs.Dossier WHERE Genre = 'Rcs')", "e.IdAdresse")}{(nonInscrits ? " UNION ALL " + Lues(1, LectureEntreprisesRequi.FicheNonInscrit, "s.IdAdresse") : "")}) AS d
        CROSS APPLY (SELECT ' ' + d.Designation {SansAccent} AS Nom) AS n
        """;

    private const string Colonnes = "d.NonInscrit, d.Id, d.Siren, d.Gestion, d.Designation, d.Radie";

    /// <summary>Un numéro qui s'approche, ou un nom qui partage le début d'un mot (des lettres et des chiffres : VraisemblanceDossier.Normaliser) ;
    /// d'abord ceux qui en partagent le plus.</summary>
    private static string Ressemblants(bool nonInscrits) => $"""
        SELECT TOP (@plafond) {Colonnes}
        {Fiches(nonInscrits)}
        LEFT JOIN (SELECT DISTINCT j.Siren FROM OPENJSON(@sirens) WITH (Siren varchar(14) '$') AS j) AS p ON p.Siren = d.Siren
        WHERE p.Siren IS NOT NULL OR (@gestion <> '' AND d.Gestion = @gestion) OR {ParMot(" OR ", m => $"n.Nom LIKE '%[^0-9A-Za-z]' + {m} + '%'")}
        ORDER BY CASE WHEN p.Siren IS NOT NULL OR d.Gestion = @gestion THEN 0 ELSE 1 END,
                 {ParMot(" + ", m => $"CASE WHEN n.Nom LIKE '%[^0-9A-Za-z]' + {m} + '%' THEN 1 ELSE 0 END")} DESC, d.NonInscrit, d.Id DESC
        """;

    /// <summary>Tous les mots tapés, chacun dans le nom, le SIREN, le n° de gestion ou la ville ; les noms avant les villes.</summary>
    private static string Tapes(bool nonInscrits) => $"""
        SELECT TOP (@plafond) {Colonnes}, r.Rang
        {Fiches(nonInscrits)}
        CROSS APPLY (SELECT CASE WHEN n.Nom LIKE ' ' + @debut + '%' THEN 0 WHEN {ParMot(" AND ", m => $"({m} IS NULL OR n.Nom LIKE '%[^0-9A-Za-z]' + {m} + '%')")} THEN 1 ELSE 2 END AS Rang) AS r
        WHERE {ParMot(" AND ", m => $"({m} IS NULL OR n.Nom LIKE '%[^0-9A-Za-z]' + {m} + '%' OR d.Siren LIKE {m} + '%' OR d.Gestion LIKE '%' + {m} + '%' OR ISNULL(d.Localite, '') {SansAccent} LIKE {m} + '%')")}
        ORDER BY r.Rang, d.Designation, d.NonInscrit, d.Id DESC
        """;

    public static async Task<EntreprisesLues> LireAsync(SqlConnection baseGreffe, RecherchePropositions r, CancellationToken ct)
    {
        var tape = VraisemblanceDossier.Normaliser(r.Texte);
        // « 843 922 113 » : un numéro, pas trois mots.
        var compact = tape.Replace(" ", "");
        string[] mots = tape.Length == 0 ? [.. VraisemblanceDossier.MotsUtiles(r.Nom).Select(m => m.Length > Debut ? m[..Debut] : m).Distinct()]
            : compact.All(char.IsAsciiDigit) ? [compact] : tape.Split(' ');
        string[] sirens = [.. VraisemblanceDossier.SirensProches(r.Siren), VraisemblanceDossier.Chiffres(r.Siren)];
        var gestion = VraisemblanceDossier.Compact(r.Gestion);
        if (mots.Length == 0 && gestion.Length == 0 && sirens is [""]) return new EntreprisesLues([], 0);

        // Les mots les plus longs distinguent le mieux, quand il y en a plus que de paramètres.
        var cherches = mots.OrderByDescending(m => m.Length).Take(MotsMax).ToList();
        SqlParameter[] parametres =
        [
            .. Enumerable.Range(0, MotsMax).Select(i => new SqlParameter($"@m{i}", SqlDbType.VarChar, 60) { Value = i < cherches.Count ? cherches[i] : DBNull.Value }),
            new("@plafond", SqlDbType.Int) { Value = Plafond },
            .. tape.Length > 0 ? [new SqlParameter("@debut", SqlDbType.VarChar, 255) { Value = tape }] : new SqlParameter[]
            {
                new("@sirens", SqlDbType.NVarChar, -1) { Value = JsonSerializer.Serialize(sirens.Where(s => s.Length > 0)) },
                new("@gestion", SqlDbType.VarChar, 40) { Value = gestion },
            },
        ];
        var lus = new List<((bool NonInscrit, int Id) Cle, Vraisemblance V, bool Radie, int Rang)>();
        var nonInscrits = await LectureEntreprisesRequi.AvecNonInscritsAsync(baseGreffe, ct);
        await using (var lu = await LectureV2.LireAsync(baseGreffe, tape.Length == 0 ? Ressemblants(nonInscrits) : Tapes(nonInscrits), ct, parametres))
            while (await lu.ReadAsync(ct))
            {
                var radie = Convert.ToInt32(lu["Radie"]) == 1;
                lus.Add(((Convert.ToInt32(lu["NonInscrit"]) == 1, Convert.ToInt32(lu["Id"])),
                         VraisemblanceDossier.Evaluer(r.Siren, r.Nom, r.Gestion, lu["Siren"] as string ?? "", lu["Designation"] as string ?? "",
                                                      lu["Gestion"] as string ?? "", radie), radie, tape.Length == 0 ? 0 : Convert.ToInt32(lu["Rang"])));
            }
        // Les tris sont stables. Pour la commande, du plus au moins ressemblant. Pour ce que l'agent tape, un dossier vraiment probable
        // d'abord, puis ceux dont le NOM porte son texte avant ceux dont c'est la ville, et dans chaque lot le plus ressemblant en tete.
        var gardes = tape.Length > 0 ? lus.OrderByDescending(d => d.V.Probable).ThenBy(d => d.Rang).ThenByDescending(d => d.V.Pourcent).ToList()
            : lus.Where(d => VraisemblanceDossier.AProposer(d.V)).OrderByDescending(d => d.V.Pourcent).ThenBy(d => d.Radie).ThenBy(d => d.Cle.NonInscrit).ToList();
        var ids = gardes.Take(tape.Length == 0 ? Nombre : NombreTape).Select(d => d.Cle).ToList();
        return new EntreprisesLues(await LectureEntreprisesRequi.LireParIdsAsync(baseGreffe, ids, ct), gardes.Count);
    }
}
