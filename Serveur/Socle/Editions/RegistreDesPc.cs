using System.Data;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using PdfSharp.Drawing;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.Editions;

/// <summary>
/// LE REGISTRE DES PROCEDURES COLLECTIVES (processus LISTEPC de RIG v2, parametre d'edition LOT2_REG_PC, maquette Crystal ; lot 39 du plan-9ec7f16d, 25/12/2026) : les procedures ouvertes, jugees ou
/// closes entre deux dates, toutes ou celles d'un juge ou d'un mandataire. RIG v2 (Source\VB6\Bin Ult\ULT_JGUIMBERT_JUD\ULT_LISTEPC_D.cls:200-390) ecrit dans la demande d'edition le greffe, le titre
/// et la requete des procedures ; son service la joue et la fusionne. La V3 ecrit la meme demande (EcrivainRegistreDesPc) ; elle ne JOUE pas cette requete : elle y reconnait le type et les dates
/// (<see cref="Lire"/>), et relit elle-meme les procedures. La maquette n'est plus dans les sources : la mise en page est relevee sur quatre registres gardes par RIG v2 (tests/EditionsCheck --registre-pc).
/// </summary>
public static partial class RegistreDesPc
{
    public const string Maquette = "LOT2_REG_PC";
    private const string TypeGeneration = "FUSION_CRYSTAL";

    /// <summary>Ce qu'un registre couvre. <paramref name="Fonction"/> et <paramref name="Abrege"/> : l'organe, vides pour toutes les procedures.</summary>
    public sealed record Choix(string Type, DateTime Du, DateTime Au, string Fonction = "", string Abrege = "");

    // ---------------------------------------------------------------------------------------------------------------------------------- LES TYPES, COMME RIG v2 LES ECRIT

    private const string Ouvertes = "(PRCLL_CODE_SOLUTION LIKE 'LIJI%' AND PRCLL_DATE_SOLUTION {e} and PRCLL_DATE_SOLUTION = PRCLL_DATE_OUVERTURE) OR (PRCLL_DATE_OUVERTURE {e} and (PRCLL_CODE_SOLUTION IS NULL OR NOT (PRCLL_CODE_SOLUTION LIKE 'LIJI%'))",
        Liquidees = "PRCLL_CODE_SOLUTION LIKE 'LJ%' AND PRCLL_DATE_SOLUTION {e}",
        Plans = "((PRCLL_CODE_SOLUTION LIKE 'CS%' OR PRCLL_CODE_SOLUTION LIKE 'CT%' OR PRCLL_CODE_SOLUTION = 'PLSAU') AND PRCLL_DATE_SOLUTION {e})";

    /// <summary>Les types de la liste LISTEPC_DATE et leur condition ({e} : « BETWEEN la premiere date and la derniere »), mot pour mot (ULT_LISTEPC_D.cls:200-283).</summary>
    private static readonly Dictionary<string, string> Conditions = new(StringComparer.Ordinal)
    {
        ["TOUS"] = "(PRCLL_DATE_OUVERTURE {e} OR PRCLL_DATE_SOLUTION {e} OR PRCLL_DATE_SAUVEGARDE {e} OR PRCLL_DATE_CLOTURE {e} OR PRCLL_DATE_RETABL_PROF {e} OR PRCLL_DATE_TRAITEMENT_SORTIE_CRISE {e})",
        ["LJ"] = Liquidees,
        ["RJ-LIJI"] = $"({Ouvertes}))",
        ["PLAN"] = Plans,
        ["CLOT"] = "(PRCLL_DATE_CLOTURE {e})",
        ["RJ-LIJI-LJ"] = $"({Ouvertes}) OR ({Liquidees}))",
        ["RJ-LIJI-LJ-PLAN"] = $"({Ouvertes}) OR ({Liquidees})  OR ({Plans}))",
        ["SAUV"] = "PRCLL_DATE_SAUVEGARDE {e}",
        ["RJ-LIJI-SAUV"] = $"({Ouvertes} and PRCLL_DATE_SAUVEGARDE is null) OR (PRCLL_DATE_SAUVEGARDE {{e}}))",
        ["RP"] = "PRCLL_DATE_RETABL_PROF {e}",
        ["TSC"] = "PRCLL_DATE_TRAITEMENT_SORTIE_CRISE {e}",
    };

    /// <summary>« Représentant, Mandataire ou Liquidateur » de RIG v2 : une seule des quatre fonctions suffit.</summary>
    public const string FonctionMandataires = "RDC-MDJ-LIQ";
    private static bool Juge(string fonction) => fonction is "JC" or "JCT" or "JCS";

    private static string Jour(DateTime d) => d.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    /// <summary>La requete que RIG v2 met dans sa demande d'edition pour ce choix.</summary>
    public static string Requete(Choix c)
    {
        var entre = $"BETWEEN convert(datetime,'{Jour(c.Du)}',103) and convert(datetime,'{Jour(c.Au)}',103)";
        var (de, ou) = c.Fonction.Length == 0 ? ("From PROCEDURE_COLLECTIVE ", "where ")
            : Juge(c.Fonction) ? ("FROM PROCEDURE_COLLECTIVE INNER JOIN ETRE_JUGE_COMM ON PRCLL_ID_PRCLL = ETJCM_ID_PRCLL INNER JOIN JUGE ON ETJCM_ID_JUG = JUG_ID_JUG ",
                                  $"Where ETJCM_Fonction_PC = '{Texte(c.Fonction)}' and JUG_ABREGE = '{Texte(c.Abrege)}' and ")
            : ("FROM PROCEDURE_COLLECTIVE inner join gerer_pc on prcll_id_prcll = GRRPC_ID_PRCLL INNER JOIN MANDATAIRE_PC ON GRRPC_ID_MNDPC = MNDPC_ID_MNDPC ",
               "Where " + (c.Fonction == FonctionMandataires ? "(GRRPC_Fonction_PC = 'RDC' OR GRRPC_Fonction_PC = 'MDJ' OR GRRPC_Fonction_PC = 'LQJ' OR GRRPC_Fonction_PC = 'LIQ')" : $"GRRPC_Fonction_PC = '{Texte(c.Fonction)}'")
               + $" AND MNDPC_ABREGE = '{Texte(c.Abrege)}' and ");
        var mission = c.Fonction.Length == 0 ? "" : Juge(c.Fonction) ? " and ETJCM_FIN_MISSION = 0" : " and GRRPC_FIN_MISSION = 0";
        return "SELECT distinct(PRCLL_ID_PRCLL), PRCLL_NUM_PC, PRCLL_TYPE_PC, PRCLL_ETAT_PC, PRCLL_DATE_OUVERTURE,PRCLL_NOM_AFFAIRE, ADRBS_CODE_POSTAL, ADRBS_LOCALITE_POSTALE, "
               + "IsNull(PRCLL_CODE_SOLUTION,'') as PRCLL_CODE_SOLUTION, PRCLL_DATE_SOLUTION, IsNull(PRCLL_CODE_CLOTURE,'') as PRCLL_CODE_CLOTURE, PRCLL_DATE_CLOTURE, ENTRP_SIREN, ADRBS_NUM_VOIE, ADRBS_COMPLEMENT_NO, "
               + "ADRBS_NOM_VOIE, R_TYPEVOIE_ABREGE_EDIT, (SELECT TOP 1 AUDNC_DATE FROM INSTANCE INNER JOIN APPEL_AFFAIRE ON INSTN_ID_INSTN = APPAF_ID_INSTN INNER JOIN AUDIENCE_CABINET ON APPAF_ID_ADNC = AUDNC_ID_ADNC "
               + "WHERE (INSTN_NUM_ROLE LIKE '%[0-9]J[0-9]%' OR INSTN_NUM_ROLE LIKE '%F%') AND INSTN_ID_PRCLL = PRCLL_ID_PRCLL AND AUDNC_DATE > getdate() ORDER BY audnc_date DESC) AS DATEAAFUTUR,CHFPC_CHIFFRE_AFFAIRE, "
               + "CHFPC_SALARIES_OUVERTURE, PRCLL_DATE_SAUVEGARDE,IsNull(PRCLL_CODE_SOLUTION_2,'') as PRCLL_CODE_SOLUTION2, PRCLL_DATE_SOLUTION_2 as PRCLL_DATE_SOLUTION2,PRCLL_DATE_RETABL_PROF,PRCLL_DATE_TRAITEMENT_SORTIE_CRISE  "
               + de + "LEFT OUTER JOIN ADRESSE_BASE ON PROCEDURE_COLLECTIVE.PRCLL_ID_ADRBS = ADRESSE_BASE.ADRBS_ID_ADRBS LEFT OUTER JOIN TYPE_VOIE ON R_TYPEVOIE_VALEUR = ADRBS_TYPE_VOIE "
               + "INNER JOIN ENTREPRISE ON PRCLL_ID_RPRTR = ENTRP_ID_RPRTR LEFT OUTER JOIN CHIFFRES_PC ON CHFPC_ID_PRCLL = PRCLL_ID_PRCLL "
               + $"{ou}PRCLL_EXTERIEUR = 0{mission}  AND {Conditions[c.Type].Replace("{e}", entre, StringComparison.Ordinal)}ORDER BY PRCLL_NUM_PC";

        static string Texte(string s) => s.Replace("'", "''", StringComparison.Ordinal);
    }

    private static readonly Regex Dates = new(@"BETWEEN convert\(datetime,'(?<d>\d\d/\d\d/\d{4})',103\) and convert\(datetime,'(?<a>\d\d/\d\d/\d{4})',103\)", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase),
        Organe = new(@"(?:ETJCM|GRRPC)_Fonction_PC = '(?<f>[A-Z]+)'.*?(?:JUG|MNDPC)_ABREGE = '(?<a>(?:[^']|'')*)'", RegexOptions.CultureInvariant | RegexOptions.Singleline);

    /// <summary>Le choix que porte la requete d'une demande d'edition, de RIG v2 ou de la V3 : celui dont la requete, reecrite, est la meme. Null : une autre recherche de LISTEPC (audience, cabinet...).</summary>
    public static Choix? Lire(string sql)
    {
        if (Dates.Match(sql) is not { Success: true } m || !Date(m.Groups["d"].Value, out var du) || !Date(m.Groups["a"].Value, out var au)) return null;
        var (fonction, abrege) = ("", "");
        if (Organe.Match(sql) is { Success: true } o)
            (fonction, abrege) = (sql.Contains("GRRPC_Fonction_PC = 'RDC' OR", StringComparison.Ordinal) ? FonctionMandataires : o.Groups["f"].Value, o.Groups["a"].Value.Replace("''", "'", StringComparison.Ordinal));
        return Conditions.Keys.Select(t => new Choix(t, du, au, fonction, abrege)).FirstOrDefault(c => Net(Requete(c)) == Net(sql));

        static bool Date(string s, out DateTime d) => DateTime.TryParseExact(s, "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out d);
        static string Net(string s) => Regex.Replace(s, @"\s+", "").ToUpperInvariant();
    }

    // ---------------------------------------------------------------------------------------------------------------------------------- LES PROCEDURES

    /// <summary>Un organe : sa fonction, sa civilite et son nom.</summary>
    public sealed record Membre(string Fonction, string Nom);

    public sealed record Procedure(int Id, string Numero, string Affaire, string CodePostal, string Localite, string Ouverture, DateTime? DateOuverture, string Solution, DateTime? DateSolution,
                                   decimal? ChiffreAffaires, string Salaries, DateTime? ProchaineAudience, IReadOnlyList<Membre> Juges, IReadOnlyList<Membre> Plan, IReadOnlyList<Membre> Mandataires, IReadOnlyList<Membre> Administrateurs);

    // Les conditions sont le texte de RIG v2 : leurs colonnes prennent leur nom V3 par la carte de l'import, ici seulement.
    private static string ConditionV3(string type) => ColonneV2().Replace(Conditions[type].Replace("{e}", "BETWEEN @du AND @au", StringComparison.Ordinal),
        m => "p." + Import.Procedures.ColonneV3(m.Value));

    [GeneratedRegex(@"\bPRCLL_[A-Z0-9_]+\b", RegexOptions.CultureInvariant)]
    private static partial Regex ColonneV2();

    private static (string Sql, SqlParameter[] Parametres) Filtre(Choix c)
    {
        var organe = c.Fonction.Length == 0 ? ""
            : Juge(c.Fonction) ? " AND EXISTS (SELECT 1 FROM v2.ETRE_JUGE_COMM AS o JOIN v2.JUGE AS j ON j.JUG_ID_JUG = o.ETJCM_ID_JUG WHERE o.ETJCM_ID_PRCLL = p.Id AND o.ETJCM_FIN_MISSION = 0 AND o.ETJCM_FONCTION_PC = @fonction AND j.JUG_ABREGE = @abrege)"
            : $" AND EXISTS (SELECT 1 FROM v2.GERER_PC AS o JOIN v2.MANDATAIRE_PC AS j ON j.MNDPC_ID_MNDPC = o.GRRPC_ID_MNDPC WHERE o.GRRPC_ID_PRCLL = p.Id AND o.GRRPC_FIN_MISSION = 0 AND o.GRRPC_FONCTION_PC {(c.Fonction == FonctionMandataires ? "IN ('RDC', 'MDJ', 'LQJ', 'LIQ')" : "= @fonction")} AND j.MNDPC_ABREGE = @abrege)";
        return ($"p.EstExterieure = 0 AND ({ConditionV3(c.Type)}){organe}",
                [new("@du", SqlDbType.DateTime) { Value = c.Du }, new("@au", SqlDbType.DateTime) { Value = c.Au }, new("@fonction", c.Fonction), new("@abrege", c.Abrege)]);
    }

    /// <summary>« Nombre d'occurrences » de RIG v2 : combien de procedures ce choix prend.</summary>
    public static async Task<int> CompterAsync(SqlConnection cn, SqlTransaction? tx, Choix c, CancellationToken ct)
    {
        var (sql, parametres) = Filtre(c);
        await using var cmd = new SqlCommand($"SELECT COUNT(*) FROM pcol.ProcedureCollective AS p WHERE {sql}", cn, tx);
        cmd.Parameters.AddRange(parametres);
        return (int)(await cmd.ExecuteScalarAsync(ct))!;
    }

    /// <summary>Les procedures du choix, par numero. <paramref name="maintenant"/> : la prochaine audience est la derniere fixee apres cet instant (requete de RIG v2, TOP 1 ... DESC).</summary>
    public static async Task<IReadOnlyList<Procedure>> ProceduresAsync(SqlConnection cn, Choix c, DateTime maintenant, CancellationToken ct)
    {
        var (filtre, parametres) = Filtre(c);
        var organes = new Dictionary<int, List<Membre>>();
        await using (var cmd = new SqlCommand($"""
            SELECT x.P, x.Fonction, x.Civilite, x.Nom FROM (
                SELECT e.ETJCM_ID_PRCLL AS P, e.ETJCM_FONCTION_PC AS Fonction, j.JUG_CIVILITE AS Civilite, j.JUG_NOM AS Nom, 0 AS T, e.ETJCM_NUM_ORDRE AS Ordre, e.ETJCM_ID_ETJCM AS Id
                FROM v2.ETRE_JUGE_COMM AS e JOIN v2.JUGE AS j ON j.JUG_ID_JUG = e.ETJCM_ID_JUG WHERE e.ETJCM_FIN_MISSION = 0 AND e.ETJCM_FONCTION_PC IN ('JC', 'JCT')
                UNION ALL
                SELECT g.GRRPC_ID_PRCLL, g.GRRPC_FONCTION_PC, m.MNDPC_CIVILITE, m.MNDPC_NOM, 1, g.GRRPC_NUM_ORDRE, g.GRRPC_ID_GRRPC
                FROM v2.GERER_PC AS g JOIN v2.MANDATAIRE_PC AS m ON m.MNDPC_ID_MNDPC = g.GRRPC_ID_MNDPC WHERE g.GRRPC_FIN_MISSION = 0 AND g.GRRPC_FONCTION_PC IN ('COP', 'CEP', 'RDC', 'MDJ', 'LQJ', 'LIQ', 'ADJ')) AS x
            WHERE x.P IN (SELECT p.Id FROM pcol.ProcedureCollective AS p WHERE {filtre}) ORDER BY x.P, x.T, x.Fonction DESC, x.Ordre, x.Id
            """, cn))
        {
            cmd.Parameters.AddRange(parametres);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                if (!organes.TryGetValue(r.GetInt32(0), out var liste)) organes[r.GetInt32(0)] = liste = [];
                // Mr, Mme, Me ; une personne morale n'en a pas.
                var civilite = FluxModelesHtml.Texte(r[2]).Trim();
                civilite = civilite is "" or "PM" or "ND" ? "" : char.ToUpperInvariant(civilite[0]) + civilite[1..].ToLowerInvariant() + " ";
                liste.Add(new Membre(FluxModelesHtml.Texte(r[1]).Trim(), civilite + FluxModelesHtml.Texte(r[3]).Trim()));
            }
        }
        var procedures = new List<Procedure>();
        var (_, memes) = Filtre(c);
        await using (var cmd = new SqlCommand($"""
            SELECT p.Id AS PRCLL_ID_PRCLL, p.NumeroProcedure AS PRCLL_NUM_PC, p.NomAffaire AS PRCLL_NOM_AFFAIRE, a.CodePostal, a.Localite AS LocalitePostale, p.TypeProcedure AS PRCLL_TYPE_PC, p.DateOuverture AS PRCLL_DATE_OUVERTURE, p.DateSauvegarde AS PRCLL_DATE_SAUVEGARDE, p.DateRetablissementProfessionnel AS PRCLL_DATE_RETABL_PROF,
                   p.DateSortieCrise AS PRCLL_DATE_TRAITEMENT_SORTIE_CRISE, p.Solution AS PRCLL_CODE_SOLUTION, p.DateSolution AS PRCLL_DATE_SOLUTION, p.SecondeSolution AS PRCLL_CODE_SOLUTION_2, p.DateSecondeSolution AS PRCLL_DATE_SOLUTION_2, p.MotifCloture AS PRCLL_CODE_CLOTURE, p.DateCloture AS PRCLL_DATE_CLOTURE,
                   h.CHFPC_CHIFFRE_AFFAIRE, h.CHFPC_SALARIES_OUVERTURE,
                   (SELECT TOP (1) u.AUDNC_DATE FROM v2.INSTANCE AS i JOIN v2.APPEL_AFFAIRE AS f ON f.APPAF_ID_INSTN = i.INSTN_ID_INSTN JOIN v2.AUDIENCE_CABINET AS u ON u.AUDNC_ID_ADNC = f.APPAF_ID_ADNC
                    WHERE (i.INSTN_NUM_ROLE LIKE '%[0-9]J[0-9]%' OR i.INSTN_NUM_ROLE LIKE '%F%') AND i.INSTN_ID_PRCLL = p.Id AND u.AUDNC_DATE > @maintenant ORDER BY u.AUDNC_DATE DESC) AS Prochaine
            FROM pcol.ProcedureCollective AS p LEFT JOIN rcs.Adresse AS a ON a.Id = p.IdAdresse
            OUTER APPLY (SELECT TOP (1) * FROM v2.CHIFFRES_PC WHERE CHFPC_ID_PRCLL = p.Id) AS h WHERE {filtre} ORDER BY p.NumeroProcedure, p.Id
            """, cn))
        {
            cmd.Parameters.AddRange(memes);
            cmd.Parameters.AddWithValue("@maintenant", maintenant);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                string T(string colonne) => FluxModelesHtml.Texte(r[colonne]).Trim();
                DateTime? D(string colonne) => r[colonne] as DateTime?;
                // L'ouverture : une sauvegarde, un retablissement ou un traitement de sortie de crise n'a pas de date d'ouverture ; une liquidation directe se dit par son jugement (LIJI, LIJIR).
                var (ouverture, date) = D("PRCLL_DATE_OUVERTURE") is { } o ? (T("PRCLL_TYPE_PC") is "3" or "5" && T("PRCLL_CODE_SOLUTION").Length > 0 ? T("PRCLL_CODE_SOLUTION") : "RJ", (DateTime?)o)
                    : D("PRCLL_DATE_SAUVEGARDE") is { } s ? ("SAUV", s) : D("PRCLL_DATE_RETABL_PROF") is { } p ? ("RETABL P", p) : D("PRCLL_DATE_TRAITEMENT_SORTIE_CRISE") is { } t ? ("TSC", t) : ("", null);
                // Solution ou cloture : la derniere des trois.
                var (solution, dateSolution) = D("PRCLL_DATE_CLOTURE") is { } k ? (T("PRCLL_CODE_CLOTURE"), (DateTime?)k) : D("PRCLL_DATE_SOLUTION_2") is { } n ? (T("PRCLL_CODE_SOLUTION_2"), n) : (T("PRCLL_CODE_SOLUTION"), D("PRCLL_DATE_SOLUTION"));
                var membres = organes.GetValueOrDefault(r.GetInt32(0), []);
                procedures.Add(new Procedure(r.GetInt32(0), T("PRCLL_NUM_PC"), T("PRCLL_NOM_AFFAIRE"), T("CodePostal"), T("LocalitePostale"), ouverture, date, solution, dateSolution,
                    r["CHFPC_CHIFFRE_AFFAIRE"] is DBNull ? null : Convert.ToDecimal(r["CHFPC_CHIFFRE_AFFAIRE"], CultureInfo.InvariantCulture), T("CHFPC_SALARIES_OUVERTURE"), D("Prochaine"),
                    [.. membres.Where(m => m.Fonction is "JC" or "JCT")], [.. membres.Where(m => m.Fonction is "COP" or "CEP")], [.. membres.Where(m => m.Fonction is "RDC" or "MDJ" or "LQJ" or "LIQ")],
                    [.. membres.Where(m => m.Fonction == "ADJ")]));
            }
        }
        return procedures;
    }

    // ---------------------------------------------------------------------------------------------------------------------------------- LE DOCUMENT

    /// <summary>Le registre en PDF, A4 couche, a la mise en page de la maquette ; les deux en-tetes reviennent sur chaque page.</summary>
    public static byte[] Pdf(IReadOnlyList<Procedure> procedures, string greffe, string titre, DateTime date)
    {
        using var pdf = new DocumentPdf(titre, $"{procedures.Count.ToString(CultureInfo.InvariantCulture)} procédures collectives", couche: true);
        XFont F(double taille, XFontStyleEx style = XFontStyleEx.Regular) => new("Times New Roman", taille, style);
        var (normal, petit, gras, italique, grasItalique) = (F(10), F(9), F(10, XFontStyleEx.Bold), F(9, XFontStyleEx.Italic), F(10, XFontStyleEx.BoldItalic));
        double[] col = [26.5, 83, 300, 444.5, 589, 656, 714, 766, 820];
        const double entete = 56, haut = 84, bas = 564, interligne = 10.35;

        pdf.NouvellePage();
        var lignes = procedures.Select(p => (P: p, Affaire: pdf.Couper(p.Affaire, petit, col[2] - col[1] - 4),
            Plan: p.Plan.SelectMany(m => pdf.Couper($"{m.Fonction} - {m.Nom}", italique, 126)).ToList(),
            Mandataires: p.Mandataires.SelectMany(m => pdf.Couper(m.Nom, petit, 141)).ToList(), Administrateurs: p.Administrateurs.SelectMany(m => pdf.Couper(m.Nom, italique, 141)).ToList())).ToList();
        var hauteurs = lignes.Select(l => Math.Max(28.5, 4 + interligne * new[] { l.Mandataires.Count + l.Administrateurs.Count, l.Affaire.Count + 1, -0.1 + l.P.Juges.Count * 1.3 + l.Plan.Count }.Max())).ToList();
        var pages = new List<List<int>> { new() };
        var y = haut;
        for (var i = 0; i < lignes.Count; i++)
        {
            if (y + hauteurs[i] > bas && pages[^1].Count > 0) { pages.Add([]); y = haut; }
            pages[^1].Add(i);
            y += hauteurs[i];
        }
        for (var n = 0; n < pages.Count; n++)
        {
            if (n > 0) pdf.NouvellePage();
            pdf.Cadre(col[0], 16, col[^1] - col[0], 31, 1.5);
            pdf.Texte(28.7, 19.2, greffe, gras);
            pdf.Texte(703.2, 19.2, Jour(date), gras);
            pdf.Texte(col[0], 19.2, $"{(n + 1).ToString(CultureInfo.InvariantCulture)} / {pages.Count.ToString(CultureInfo.InvariantCulture)}", gras, 815.5 - col[0], XStringAlignment.Far);
            pdf.Texte(col[0], 33, titre, gras, col[^1] - col[0], XStringAlignment.Center);
            Cellules(entete, haut - entete);
            foreach (var (c, h, texte) in new[] { (0, 7.5, "n° de PC"), (1, 7.5, "nom"), (5, 7, "ouverture"), (6, 3, "solution"), (6, 14.5, "ou clôture"), (7, 3, "prochaine"), (7, 14.5, "audience") })
                pdf.Texte(col[c], entete + h, texte, gras, col[c + 1] - col[c], XStringAlignment.Center);
            pdf.Texte(303.3, entete + 1.5, "juge com.", gras);
            pdf.Texte(300, entete + 15, "com. pris./com.plan", grasItalique, 142, XStringAlignment.Far);
            pdf.Texte(447.3, entete + 1, "rep. créan. / liqu. / mand. j.", gras);
            pdf.Texte(446, entete + 13.5, "admin. judiciaire", grasItalique, 141, XStringAlignment.Far);
            pdf.Texte(594.3, entete + 2, "CA", gras);
            pdf.Texte(589, entete + 15.5, "nb sal. ouv.", gras, 65.2, XStringAlignment.Far);
            y = haut;
            foreach (var i in pages[n])
            {
                var (l, h) = (lignes[i], hauteurs[i]);
                Cellules(y, h);
                pdf.Texte(29.9, y + h / 2 - 6.5, l.P.Numero, normal);
                for (var k = 0; k < l.Affaire.Count; k++) pdf.Texte(85.3, y + 1.5 + interligne * k, l.Affaire[k], petit);
                pdf.Texte(103.3, y + 1.5 + interligne * l.Affaire.Count, l.P.CodePostal, petit);
                pdf.Texte(139.3, y + 1.5 + interligne * l.Affaire.Count, l.P.Localite, petit);
                var v = y + 2.7;
                foreach (var j in l.P.Juges)
                {
                    pdf.Texte(302, v, $"{j.Fonction} - ", normal);
                    pdf.Texte(j.Fonction == "JCT" ? 326.9 : 320.8, v + 0.9, j.Nom, petit);
                    v += interligne * 1.3;
                }
                foreach (var t in l.Plan) { pdf.Texte(300, v, t, italique, 142.3, XStringAlignment.Far); v += interligne; }
                v = y + 2.5;
                foreach (var t in l.Mandataires) { pdf.Texte(446.5, v, t, petit); v += interligne; }
                foreach (var t in l.Administrateurs) { pdf.Texte(446, v, t, italique, 141, XStringAlignment.Far); v += interligne; }
                if (l.P.ChiffreAffaires is { } ca) pdf.Texte(595.5, y + 1.8, $"{Milliers(ca)} K€", normal);
                pdf.Texte(589, y + 16, l.P.Salaries, normal, 64, XStringAlignment.Far);
                pdf.Texte(660.3, y + 2.5, l.P.Ouverture, normal);
                pdf.Texte(660.3, y + 16.6, l.P.DateOuverture is { } o ? Jour(o) : "", normal);
                pdf.Texte(717.3, y + 2.5, l.P.Solution, normal);
                pdf.Texte(718.8, y + 16, l.P.DateSolution is { } s ? Jour(s) : "", normal);
                pdf.Texte(col[7], y + 9, l.P.ProchaineAudience is { } a ? Jour(a) : "", normal, col[8] - col[7], XStringAlignment.Center);
                y += h;
            }
        }
        return pdf.Enregistrer();

        static string Milliers(decimal m) => Math.Round(m, MidpointRounding.AwayFromZero).ToString("#,0", new NumberFormatInfo { NumberGroupSeparator = " ", NumberGroupSizes = [3], NegativeSign = "-" });
        void Cellules(double h, double hauteur)
        {
            pdf.Cadre(col[0], h, col[^1] - col[0], hauteur, 0.8);
            for (var i = 1; i < col.Length - 1; i++) pdf.Trait(col[i], h, col[i], h + hauteur, 0.8);
        }
    }

    /// <summary>Les parametres de la demande d'edition, comme RIG v2 les serialise (cles en majuscules, triees).</summary>
    public static string Parametres(Choix c, string greffe, string titre, string numeroDemande)
        => new XElement("PARAMETRES", new XAttribute("GREFFENOM", greffe + "\n"), new XAttribute("NUM_DEMANDE", numeroDemande), new XAttribute("SQL", Requete(c)), new XAttribute("TITREETAT", titre + "\n")).ToString(SaveOptions.DisableFormatting);

    /// <summary>« Visualiser » d'un de ces registres ; null : la V3 ne le fabrique pas.</summary>
    public static async Task<DocumentEdition?> DocumentAsync(SqlConnection cn, int id, DateTime maintenant, CancellationToken ct)
    {
        if (await MoteurModelesHtml.EditionAsync(cn, id, ct, type: TypeGeneration) is not { } e || e.Maquette.Trim() != Maquette || Lire(P("SQL")) is not { } choix) return null;
        return new DocumentEdition(Path.ChangeExtension(MoteurModelesHtml.NomFichier(e.Libelle.Length > 0 ? e.Libelle : e.Maquette), ".pdf"), "application/pdf",
            Pdf(await ProceduresAsync(cn, choix, maintenant, ct), P("GREFFENOM"), P("TITREETAT"), maintenant));

        string P(string cle) => (e.Parametres.FirstOrDefault(p => p.Key.Equals(cle, StringComparison.OrdinalIgnoreCase)).Value ?? "").Trim();
    }

    /// <summary>Parmi <paramref name="ids"/>, les registres non produits que la V3 fabrique.</summary>
    public static async Task<IReadOnlyCollection<int>> FabricablesAsync(SqlConnection cn, IReadOnlyCollection<int> ids, CancellationToken ct)
    {
        var fabricables = new List<int>();
        if (ids.Count == 0) return fabricables;
        var marques = ids.Select((_, i) => $"@e{i}").ToArray();
        await using var cmd = new SqlCommand($"""
            SELECT DMNED_ID_DMNED, CONVERT(nvarchar(max), DMNED_PARAMETRE_GENERATION) FROM v2.DEMANDE_EDITION
            WHERE DMNED_ID_DMNED IN ({string.Join(", ", marques)}) AND DMNED_NUM_DOCUMENT_EDITION IS NULL AND DMNED_TYPE_GENERATION = '{TypeGeneration}' AND DMNED_CODE_MAQUETTE = '{Maquette}'
            """, cn);
        var n = 0;
        foreach (var id in ids) cmd.Parameters.AddWithValue(marques[n++], id);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
            if (Lire(MoteurModelesHtml.ListeParametres(r.IsDBNull(1) ? "" : r.GetString(1)).FirstOrDefault(p => p.Key.Equals("SQL", StringComparison.OrdinalIgnoreCase)).Value ?? "") is not null) fabricables.Add(r.GetInt32(0));
        return fabricables;
    }
}
