using System.Data;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;
using static RigV3.Serveur.Socle.EcransMain.LectureDemandes;

namespace RigV3.Serveur.Socle.EcransMain;

/// <summary>
/// LE MOTEUR DE RECHERCHE des « Réquisitions » : mots, phonétique, dirigeant, activité, établissements. LECTURE SEULE (LectureV2). Lot 22 du
/// plan-9ec7f16d, 23/12/2026. Il rend des identifiants dans leur ordre ; LectureEntreprisesRequi.cs relit chaque ligne (inscriptions, procédure).
///
/// SOURCE : RIG_CliSerL_Recherche (D:\RigApplication\Source\VB6\Bin Client Serveur Local), le moteur RechercheDossier que frmRechLET.cs:179-305 appelle :
///   - Mots.cls (AnalyseChaine, Standardiser) : la saisie devient des mots, sans accent ni article (modManipChaines.bas, LISTE_INUTILES), avec ses
///     abréviations (« saint » et « st », « societe » et « ste ») ; un nom se trouve donc dans n'importe quel ordre ;
///   - CriteresEntreprise.cls (ConditionMotDirecteur) : mot égal ; « Phonétique » : SOUNDEX égal ; « Étendre » : le début du mot ;
///   - CreerRequeteSQLEtab2 : raison sociale et dirigeant comptent leurs mots trouvés ; numéro de voie, voie, code postal, ville et activité se
///     cherchent sur UN MÊME établissement non supprimé, et tous sont exigés ;
///   - RechercheDossier.cls (RetournerFideliteSuivante) : seuls les dossiers qui portent LE PLUS de mots sortent ; « Approfondir » ajoute le rang suivant.
/// L'INDEX DE MOTS (RIG_MOTS_DIRECTEURS_ENTRP) n'est pas repris (modele-cible.tsv) : les mots se lisent dans ce qu'il indexait (Indexation.cls,
/// IndexRCSFromID, IndexEntrepriseFromID) -- identité, dénominations, sigle, enseignes, noms commerciaux, dirigeants, nom des procédures collectives
/// (souvent l'enseigne ou l'ancien nom : 5 406 sur 28 423 dans RIG_DEV) -- donc toujours à jour.
/// ÉCARTS VOULUS : quand aucun mot entier ne répond, la raison sociale est cherchée telle quelle dans le nom (RIG v2 ne rendait rien) ; l'adresse du
/// siège compte même sans ligne d'établissement. Comparé au moteur V2, requête contre requête : tests/CommandesWebCheck/BaseRechercheRequi.cs.
/// </summary>
public static class RechercheEntreprisesRequi
{
    /// <summary>modManipChaines.bas:4, LISTE_INUTILES ; une lettre seule en est aussi (isArticle).</summary>
    private static readonly HashSet<string> Articles =
        [.. "de du une la les le des et au en aux sur tout tt tous toutes toute tte etc ou se dans avec ses ces ce elle elles il ils on".Split(' ')];

    /// <summary>Mots.cls, Standardiser : RIG v2 remplace la forme longue par la courte des deux côtés ; ici le mot tapé se cherche sous ses deux formes.</summary>
    private static readonly (string Long, string Court)[] Abreviations =
        [("batiment", "bt"), ("saint", "st"), ("sainte", "ste"), ("etablissement", "ets"), ("monsieur", "mr"), ("madame", "mme"), ("mademoiselle", "mlle"), ("societe", "ste"), ("croix", "cx")];

    /// <summary>Les types de voie : la V3 les garde à part du nom de la voie, l'agent tape « rue des bancs ».</summary>
    private static readonly HashSet<string> TypesVoie =
        [.. "rue avenue av boulevard bd bld place pl route rte chemin ch allee allees impasse imp quai cours square passage".Split(' ')];

    /// <summary>Un mot cherché : son rang dans la saisie, sa famille (« N » nom, « D » dirigeant), une de ses formes.</summary>
    private sealed record Mot(int Rang, string Famille, string Forme)
    {
        /// <summary>« dupont » : un mot en d, puis une lettre de chaque son de son SOUNDEX, dans l'ordre. Un nom qui n'y répond pas ne peut pas sonner pareil.</summary>
        public string Patron => "%[^a-z0-9]" + Forme[0] + "%" + string.Concat(Sons(Forme).Select(s => s + "%"));

        private static IEnumerable<string> Sons(string mot)
        {
            string[] sons = ["[bfpv]", "[cgjkqsxz]", "[dt]", "l", "[mn]", "r"];
            var (avant, combien) = (Array.FindIndex(sons, s => s.Contains(mot[0])), 0);
            foreach (var c in mot.Skip(1).Where(c => c is not ('h' or 'w')))
            {
                var son = Array.FindIndex(sons, s => s.Contains(c));
                if (son >= 0 && son != avant && combien++ < 3) yield return sons[son];
                avant = son;
            }
        }
    }

    /// <summary>« Boulangerie de l'Église Saint-Jean » : boulangerie, eglise, saint, jean.</summary>
    public static string[] MotsDe(string? texte)
    {
        var propre = new StringBuilder();
        foreach (var c in (texte ?? "").Replace(".", "", StringComparison.Ordinal).Normalize(NormalizationForm.FormD))
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) propre.Append(char.IsAsciiLetterOrDigit(c) ? char.ToLowerInvariant(c) : ' ');
        return [.. propre.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(m => !Articles.Contains(m) && (m.Length > 1 || char.IsDigit(m[0]))).Distinct()];
    }

    private static IEnumerable<Mot> Formes(string famille, string? texte, int depart)
        => MotsDe(texte).SelectMany((m, i) => new[] { m }.Concat(Abreviations.Where(a => a.Long == m).Select(a => a.Court)).Concat(Abreviations.Where(a => a.Court == m).Select(a => a.Long))
            .Select(forme => new Mot(depart + i, famille, forme)));

    /// <summary>
    /// Le texte <paramref name="colonnes"/> porte-t-il le mot m.Forme ? Sans accent ni casse, « S.A.R.L. » comme « SARL », et « EZBAT » comme « EZ BAT » :
    /// l'index de RIG v2 garde aussi le nom d'un seul tenant (Indexation.cls). Le classement grec (varchar 1253) ôte les accents ; la comparaison se fait
    /// ensuite octet par octet, six fois plus vite que le classement sans accent (300 000 noms : 0,4 s au lieu de 2,5 s, mesuré le 23/12/2026).
    /// </summary>
    private static string Porte(RechercheEntreprises r, params string[] colonnes)
    {
        const string octets = "COLLATE Latin1_General_BIN2";
        static string Propre(string texte) => $"LOWER(CAST({texte} COLLATE SQL_Latin1_General_CP1253_CI_AI AS varchar(2000))) {octets}";
        static string Colle(string texte) => new[] { ".", " ", ",", "-", "''", "&", "(", ")", "/", "\"" }.Aggregate(texte, (t, c) => $"REPLACE({t}, '{c}', '')");
        var ensemble = Propre(colonnes.Length == 1 ? $"ISNULL({colonnes[0]}, '')" : $"CONCAT({string.Join(", ' ', ", colonnes)})");
        var forme = $"CAST(m.Forme AS varchar(100)) {octets}";
        if (r.Phonetique)
        {
            var mots = $"STRING_SPLIT(TRANSLATE(REPLACE({ensemble}, '.', ''), ',-''()/:&\"', '         '), ' ')";
            string Son(string texte) => $"SOUNDEX({(r.Etendre ? $"LEFT({texte}, LEN(m.Forme))" : texte)}) {octets} = SOUNDEX(m.Forme) {octets}";
            return $"CASE WHEN CONCAT(' ', {ensemble}) {octets} NOT LIKE m.Patron {octets} THEN 0 WHEN EXISTS (SELECT 1 FROM {mots} AS z WHERE {Son("z.value")} AND z.value LIKE '[a-z]%') OR "
                 + string.Join(" OR ", colonnes.Select(c => Son(Colle(Propre($"ISNULL({c}, '')"))))) + " THEN 1 ELSE 0 END = 1";
        }
        var fin = r.Etendre ? "" : "[^a-z0-9]";
        string Mot(string texte) => $"CONCAT(' ', {texte}, ' ') {octets} LIKE '%[^a-z0-9]' + {forme} + '{fin}%'";
        // D'abord les lettres à la suite, presque toujours absentes ; le mot entier ne se vérifie que là où elles y sont.
        return $"CASE WHEN CHARINDEX({forme}, {Colle(ensemble)}) = 0 THEN 0 WHEN {Mot(ensemble)} OR {Mot($"REPLACE({ensemble}, '.', '')")} OR "
             + string.Join(" OR ", colonnes.Select(c => Mot(Colle(Propre($"ISNULL({c}, '')"))))) + " THEN 1 ELSE 0 END = 1";
    }

    /// <summary>Une fiche cherchée : les dossiers ou les non-inscrits « s », leur dossier, et leur numéro d'après leur dossier « o ».</summary>
    private sealed record Fiche(string Source, string Adresse, string Dossier, string Numero, string Genre, string NomsPropres);

    /// <summary>Les dossiers du registre : rcs.Dossier porte aussi les non-inscrits.</summary>
    private const string FicheDossier = "(SELECT * FROM rcs.Dossier WHERE Genre = 'Rcs')";

    private static Fiche Dossiers(RechercheEntreprises r) => new(FicheDossier, "e.IdAdresse", "s.Id", "o.Id", "Rcs", $"""
        UNION ALL SELECT p.IdDossier, m.Rang FROM rcs.InscritMoral AS p JOIN mots AS m ON m.Famille = 'N'
                  AND {Porte(r, "p.Denomination", "p.DenominationAbregee", "p.Sigle", "p.Enseigne", "p.NomCommercial")}
        UNION ALL SELECT p.IdDossier, m.Rang FROM rcs.InscritPhysique AS p JOIN mots AS m ON 1 = 1
                  AND {Porte(r, "p.Patronyme", "p.NomUsage", "p.Prenom", "p.Prenoms")}
        """);

    private static Fiche NonInscrits(RechercheEntreprises r) => new(LectureEntreprisesRequi.FicheNonInscrit, "s.IdAdresse", "s.IdDossier", "o.NumeroNonInscrit", "NonInscrit", $"""
        UNION ALL SELECT p.Id, m.Rang FROM rcs.NonInscrit AS p JOIN mots AS m ON m.Famille = 'N'
                  AND {Porte(r, "p.Denomination", "p.Sigle", "p.Enseigne", "p.NomUsage", "p.Patronyme", "p.Prenoms")}
        """);

    /// <summary>Les mots trouvés par fiche : son identité, ses noms propres, ses établissements, ses dirigeants (et l'inscrit d'un commerçant), ses procédures collectives. La société
    /// qui dirige se trouve aussi par la raison sociale : l'index de RIG v2 range son nom sous les deux types de mot.</summary>
    private static string Trouves(RechercheEntreprises r, Fiche f) => $"""
        SELECT x.Id, COUNT(DISTINCT x.Rang) AS Mots FROM (
            SELECT s.Id, m.Rang FROM {f.Source} AS s JOIN rcs.Identite AS e ON e.Id = s.IdIdentite JOIN mots AS m ON m.Famille = 'N'
                   AND {Porte(r, "e.Denomination", "e.Patronyme", "e.Prenom", "e.NomUsage", "e.Sigle", "e.ComplementDenomination")}
            {f.NomsPropres}
            UNION ALL SELECT {f.Numero}, m.Rang FROM rcs.Etablissement AS t JOIN rcs.Dossier AS o ON o.Id = t.IdDossier AND o.Genre = '{f.Genre}' JOIN mots AS m ON m.Famille = 'N' AND {Porte(r, "t.Enseigne", "t.NomCommercial")}
            UNION ALL SELECT {f.Numero}, m.Rang FROM rcs.DirigeantNomme AS g JOIN rcs.Dossier AS o ON o.Id = g.IdDossier AND o.Genre = '{f.Genre}' JOIN mots AS m ON m.Famille = 'D' AND g.EstPhysique = 1
                   AND {Porte(r, "g.Patronyme", "g.Prenoms", "g.NomUsage", "g.Prenom", "g.Pseudonyme", "g.Surnom")}
            UNION ALL SELECT {f.Numero}, m.Rang FROM rcs.DirigeantNomme AS g JOIN rcs.Dossier AS o ON o.Id = g.IdDossier AND o.Genre = '{f.Genre}' JOIN mots AS m ON g.EstPhysique = 0
                   AND {Porte(r, "g.Denomination", "g.Sigle")}
            UNION ALL SELECT s.Id, m.Rang FROM v2.PROCEDURE_COLLECTIVE AS p JOIN mots AS m ON m.Famille = 'N' AND {Porte(r, "p.PRCLL_NOM_AFFAIRE")}
                   JOIN rcs.Identite AS mp ON mp.Id = p.PRCLL_ID_RPRTR JOIN rcs.Identite AS mc ON mc.IdPersonne = mp.IdPersonne JOIN {f.Source} AS s ON s.IdIdentite = mc.Id
        ) AS x WHERE x.Id IS NOT NULL GROUP BY x.Id
        """;

    /// <summary>Les conditions d'adresse sur l'alias <paramref name="a"/> ; vide sans critère d'adresse. Les mots de la voie : @v0, @v1...</summary>
    private static string Adresse(string a, IReadOnlyList<string> voie, IReadOnlyList<string> ville, bool numero, bool codePostal)
    {
        const string ai = "COLLATE SQL_Latin1_General_CP1_CI_AI";
        var conditions = new List<string>();
        if (numero) conditions.Add($"({a}.NumeroVoie = @numVoie OR {a}.NumeroVoie LIKE '% ' + @numVoie OR {a}.NumeroVoie LIKE @numVoie + ' %')");
        conditions.AddRange(voie.Select((_, i) => $"{a}.NomVoie {ai} LIKE '%' + @v{i} + '%'"));
        if (codePostal) conditions.Add($"{a}.CodePostal LIKE @codePostal + '%'");
        conditions.AddRange(ville.Select((_, i) => $"{a}.Localite {ai} LIKE '%' + @l{i} + '%'"));
        return string.Join(" AND ", conditions);
    }

    /// <summary>Ce que le moteur a trouvé : les fiches dans l'ordre, leur total, les radiées écartées par les critères, et s'il reste un rang à approfondir.</summary>
    internal sealed record Trouvailles(IReadOnlyList<(bool NonInscrit, int Id)> Fiches, int Total, int RadiesEcartes, bool Suite);

    internal static async Task<Trouvailles> ChercherAsync(SqlConnection cn, RechercheEntreprises r, int limite, CancellationToken ct)
    {
        var noms = Formes("N", r.RaisonSociale, 0).ToList();
        var mots = noms.Concat(Formes("D", r.Dirigeant, 100)).ToList();
        if (mots.Count == 0 && (r.RaisonSociale + r.Dirigeant).Trim().Length > 0) mots = [new(0, "N", (r.RaisonSociale + r.Dirigeant).Trim().ToLowerInvariant())];
        var trouvees = await LireAsync(cn, r, mots, false, limite, ct);
        // Aucun mot entier ne répond : le nom tel qu'il est tapé (« TRANSNO »), que RIG v2 ne trouvait qu'avec « Étendre la recherche ».
        if (trouvees.Total == 0 && trouvees.RadiesEcartes == 0 && noms.Count > 0 && !r.Phonetique && string.IsNullOrWhiteSpace(r.Dirigeant)) trouvees = await LireAsync(cn, r, [], true, limite, ct);
        return trouvees;
    }

    private static async Task<Trouvailles> LireAsync(SqlConnection cn, RechercheEntreprises r, IReadOnlyList<Mot> mots, bool contient, int limite, CancellationToken ct)
    {
        string T(string? s) => (s ?? "").Trim();
        var numero = T(r.Siren).Replace(" ", "").ToUpperInvariant();
        string[] voie = [.. MotsDe(r.Adresse)], ville = MotsDe(r.Ville);
        if (voie.Except(TypesVoie).Any()) voie = [.. voie.Except(TypesVoie)];
        var parametres = new List<SqlParameter>
        {
            new("@mots", SqlDbType.NVarChar, -1) { Value = JsonSerializer.Serialize(mots) }, new("@limite", SqlDbType.Int) { Value = limite }, new("@niveau", SqlDbType.Int) { Value = Math.Max(1, r.Niveau) },
            new("@raison", SqlDbType.NVarChar, 512) { Value = T(r.RaisonSociale) }, new("@numero", SqlDbType.NVarChar, 20) { Value = numero }, new("@radies", SqlDbType.Bit) { Value = r.InclureRadies },
            new("@numVoie", SqlDbType.NVarChar, 15) { Value = T(r.NumVoie) }, new("@codePostal", SqlDbType.NVarChar, 10) { Value = T(r.CodePostal) },
            new("@activite", SqlDbType.NVarChar, 200) { Value = T(r.Activite) },
        };
        parametres.AddRange(voie.Select((m, i) => new SqlParameter($"@v{i}", SqlDbType.NVarChar, 70) { Value = m }));
        parametres.AddRange(ville.Select((m, i) => new SqlParameter($"@l{i}", SqlDbType.NVarChar, 70) { Value = m }));
        string Lieu(string a) => Adresse(a, voie, ville, T(r.NumVoie).Length > 0, T(r.CodePostal).Length > 0);

        string Chercher(int nonInscrit, Fiche f)
        {
            var conditions = new List<string>();
            if (contient) conditions.Add($"{LectureEntreprisesRequi.Nom} COLLATE SQL_Latin1_General_CP1_CI_AI LIKE '%' + @raison + '%'");
            if (numero.Length > 0) conditions.Add("(REPLACE(s.Siren, ' ', '') = @numero OR REPLACE(s.NumeroGestion, ' ', '') = @numero)");
            var lieu = Lieu("ae");
            if (lieu.Length > 0 || T(r.Activite).Length > 0)
            {
                var activite = T(r.Activite).Length == 0 ? "" : $"LEFT JOIN rcs.Activite AS ac ON {EtablissementsRcs.DeLEtablissement("ac", "t")} ";
                var surPlace = $"EXISTS (SELECT 1 FROM rcs.Etablissement AS t LEFT JOIN rcs.Adresse AS ae ON ae.Id = t.IdAdresse {activite}WHERE t.IdDossier = {f.Dossier} AND t.EstSupprime = 0"
                    + (lieu.Length > 0 ? " AND " + lieu : "") + (activite.Length > 0 ? " AND ac.ActiviteDeclaree COLLATE SQL_Latin1_General_CP1_CI_AI LIKE '%' + @activite + '%'" : "") + ")";
                conditions.Add(activite.Length > 0 ? surPlace : $"({surPlace} OR ({Lieu("a")}))");
            }
            return $"""
                SELECT {nonInscrit} AS NonInscrit, s.Id, s.NumeroGestion, {LectureEntreprisesRequi.Nom} AS Nom, CASE WHEN s.DateRadiation IS NULL THEN 0 ELSE 1 END AS Radie, {(mots.Count > 0 ? "w.Mots" : "0")} AS Mots
                FROM {f.Source} AS s JOIN rcs.Identite AS e ON e.Id = s.IdIdentite LEFT JOIN rcs.Adresse AS a ON a.Id = {f.Adresse}
                {(mots.Count > 0 ? $"JOIN ({Trouves(r, f)}) AS w ON w.Id = s.Id" : "")}
                {(conditions.Count > 0 ? "WHERE " + string.Join(" AND ", conditions) : "")}
                """;
        }

        var fiches = Chercher(0, Dossiers(r));
        if (r.NonInscrits && await LectureEntreprisesRequi.AvecNonInscritsAsync(cn, ct)) fiches += "\nUNION ALL\n" + Chercher(1, NonInscrits(r));
        // Le rang se compte sur les seules fiches montrées : un dossier radié ne cache pas les autres. La note, elle, ne compte que les radiés aussi proches
        // que la recherche les aurait montrés, pas tous ceux qui portent un « SARL ».
        var sql = $"""
            WITH mots AS (SELECT Rang, Famille, Forme, Patron FROM OPENJSON(@mots) WITH (Rang int, Famille varchar(1), Forme varchar(100), Patron varchar(200))),
                 fiches AS ({fiches}),
                 rangs AS (SELECT f.*, DENSE_RANK() OVER (PARTITION BY CASE WHEN @radies = 1 OR f.Radie = 0 THEN 1 ELSE 0 END ORDER BY f.Mots DESC) AS Rang,
                                  DENSE_RANK() OVER (ORDER BY f.Mots DESC) AS RangAvecRadies FROM fiches AS f)
            SELECT TOP (@limite) NonInscrit, Id, COUNT(*) OVER () AS Total, (SELECT COUNT(*) FROM rangs WHERE Radie = 1 AND @radies = 0 AND RangAvecRadies <= @niveau) AS Ecartes,
                   (SELECT COUNT(*) FROM rangs WHERE Rang > @niveau AND (@radies = 1 OR Radie = 0)) AS Suivants
            FROM (SELECT * FROM rangs WHERE Rang <= @niveau AND (@radies = 1 OR Radie = 0)
                  UNION ALL SELECT -1, 0, NULL, NULL, 0, -1, 0, 0) AS t
            ORDER BY CASE WHEN NonInscrit < 0 THEN 0 ELSE 1 END, Mots DESC,
                     CASE WHEN Nom COLLATE SQL_Latin1_General_CP1_CI_AI = @raison THEN 0 WHEN @raison <> '' AND Nom COLLATE SQL_Latin1_General_CP1_CI_AI LIKE '%' + @raison + '%' THEN 1 ELSE 2 END,
                     Nom, NonInscrit, NumeroGestion
            """;
        parametres.Single(p => p.ParameterName == "@limite").Value = limite + 1;
        var trouvees = new List<(bool, int)>();
        int total = 0, ecartes = 0, suivants = 0;
        await using var lu = await LectureV2.LireAsync(cn, sql, ct, [.. parametres]);
        while (await lu.ReadAsync(ct))
        {
            (total, ecartes, suivants) = (Entier(lu, "Total") - 1, Entier(lu, "Ecartes"), Entier(lu, "Suivants"));
            if (Entier(lu, "NonInscrit") >= 0) trouvees.Add((Entier(lu, "NonInscrit") == 1, Entier(lu, "Id")));
        }
        return new(trouvees, total, ecartes, suivants > 0);
    }

    private static int Entier(SqlDataReader r, string colonne) => Convert.ToInt32(r[colonne], CultureInfo.InvariantCulture);

    /// <summary>
    /// « Tous les établissements » (frmRechLET.cs:638-745) et les adresses des débiteurs (AfficherDebiteurs, :309-420) : une ligne par AUTRE adresse de
    /// la fiche, ses établissements dans leur ordre -- les supprimés avec « Inclure les supprimés » -- puis les adresses où elle ne figure qu'en débitrice.
    /// </summary>
    internal static async Task<List<(bool NonInscrit, int Id, int Adresse, string Type)>> AutresAdressesAsync(SqlConnection cn, IReadOnlyList<(bool NonInscrit, int Id)> fiches, bool supprimes, CancellationToken ct)
    {
        var lues = new List<(bool, int, int, string)>();
        foreach (var sorte in fiches.GroupBy(f => f.NonInscrit, f => f.Id))
        {
            var (source, adresse, dossier) = sorte.Key ? (LectureEntreprisesRequi.FicheNonInscrit, "s.IdAdresse", "s.IdDossier") : (FicheDossier, "e.IdAdresse", "s.Id");
            await using var r = await LectureV2.LireAsync(cn, $"""
                WITH f AS (SELECT s.Id, {dossier} AS Dossier, s.IdIdentite, {adresse} AS Principale FROM {source} AS s JOIN rcs.Identite AS e ON e.Id = s.IdIdentite
                           WHERE s.Id IN (SELECT CAST(j.value AS int) FROM OPENJSON(@ids) AS j)),
                     t AS (SELECT f.Id, x.IdAdresse AS Adresse, CONCAT(CASE WHEN x.EstSupprime = 1 THEN 'Supprimé : ' END, COALESCE(NULLIF(c.LibelleEdition, ''), c.Libelle, x.TypeAdresse)) AS Type,
                                  ROW_NUMBER() OVER (PARTITION BY f.Id, x.IdAdresse ORDER BY x.EstSupprime, x.Ordre) AS Rang, ISNULL(x.Ordre, 0) AS Ordre
                           FROM f JOIN rcs.Etablissement AS x ON x.IdDossier = f.Dossier LEFT JOIN ref.TypeAdresse AS c ON c.Code = x.TypeAdresse
                           WHERE x.IdAdresse IS NOT NULL AND x.IdAdresse <> ISNULL(f.Principale, 0) AND (@supprimes = 1 OR x.EstSupprime = 0)),
                     b AS (SELECT DISTINCT f.Id, d.DBEND_ID_ADRBS AS Adresse FROM f JOIN v2.DEBITEUR_END AS d ON {PersonnesRcs.MemePersonne("d.DBEND_ID_RPRTR", "f.IdIdentite")}
                           JOIN rec.Inscription AS i ON i.Id = d.DBEND_ID_INSCR LEFT JOIN v2.RADIATION_TOTALE AS r ON r.RDTTL_ID_INSCR = i.Id
                           WHERE d.DBEND_ID_ADRBS IS NOT NULL AND d.DBEND_ID_ADRBS <> ISNULL(f.Principale, 0) AND (i.DatePeremption >= GETDATE() OR i.DatePeremption IS NULL)
                             AND (r.RDTTL_ID_RDTTL IS NULL OR r.RDTTL_DATE_RADIATION > GETDATE()) AND i.DateDiffusion <= GETDATE()
                             AND NOT EXISTS (SELECT 1 FROM t WHERE t.Id = f.Id AND t.Adresse = d.DBEND_ID_ADRBS))
                SELECT Id, Adresse, Type, 0 AS Sorte, Ordre FROM t WHERE Rang = 1
                UNION ALL SELECT Id, Adresse, 'Débiteur', 1, 0 FROM b
                ORDER BY Id, Sorte, Ordre, Adresse
                """, ct, new SqlParameter("@ids", SqlDbType.NVarChar, -1) { Value = JsonSerializer.Serialize(sorte) }, new SqlParameter("@supprimes", SqlDbType.Bit) { Value = supprimes });
            while (await r.ReadAsync(ct)) lues.Add((sorte.Key, Entier(r, "Id"), Entier(r, "Adresse"), Chaine(r, "Type")));
        }
        return lues;
    }
}
