using System.Data;
using System.Globalization;
using System.Text;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Numerotation.Compteur;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Supervision;

namespace RigV3.Serveur.Socle.Echanges;

/// <summary>
/// LES LISTES D'ENTREPRISES VENDUES SUR LE SITE DU GREFFE (TMS_SWLG_LISTE_ENTRP de RIG v2, VB6\Web\Site Local ; lot 30 du plan-9ec7f16d, 25/12/2026).
///
/// Six listes (entreprises creees, redressements, sauvegardes, liquidations, plans, clotures) sur chaque delai du reglage WEB_LISTES_DELAIS (7, 30, 90, 180 et 365 jours) : un classeur au format
/// SYLK, sous l'extension « .csv » que le site attend, et sa ligne dans la base du site (FICHIERENTREPRISE : l'article vendu, le fichier, le nombre).
/// ECARTS NOMMES : un point-virgule dans un nom est double, comme RIG v2 le fait deja dans les adresses (sinon le classeur se decale) ; la liste des plans annonce « N plans », RIG v2 y ecrit
/// « N sauvegardes » par copie de la fonction voisine. GARDE TEL QUEL : une societe dont l'adresse n'a pas de type de voie, ou dont le premier dirigeant n'est pas une personne physique, n'est
/// pas dans la liste des creations ; une adresse sans numero y est vide.
/// </summary>
public static class ListesSiteWeb
{
    public const string DelaisParDefaut = "7;30;90;180;365";

    /// <summary>Une liste faite : l'article vendu (« REDJ30 »), son fichier, ce que le site annonce, son nombre d'entreprises.</summary>
    public sealed record Liste(string Article, string Nom, string Libelle, int Nombre, byte[] Contenu);

    private const string Organe = """
        (SELECT TOP (1) ISNULL(m.MNDPC_CIVILITE, '') + ' ' + ISNULL(m.MNDPC_NOM, '') + ' ' + ISNULL(m.MNDPC_COMPLEMENT_NOM, '') + ' '
                + LTRIM(ISNULL(x.NumeroVoie, '') + ' ' + ISNULL(x.TypeVoie, '') + ' ' + ISNULL(x.NomVoie, '') + ' ' + ISNULL(x.CodePostal, '') + ' ' + ISNULL(x.Localite, ''))
         FROM v2.GERER_PC AS g JOIN v2.MANDATAIRE_PC AS m ON m.MNDPC_ID_MNDPC = g.GRRPC_ID_MNDPC LEFT JOIN rcs.Adresse AS x ON x.Id = m.MNDPC_ID_ADRBS
         WHERE g.GRRPC_FONCTION_PC IN ({0}) AND g.GRRPC_ID_PRCLL = p.PRCLL_ID_PRCLL ORDER BY g.GRRPC_NUM_ORDRE)
        """;

    private const string Procedures = """
        SELECT p.PRCLL_NUM_PC, p.PRCLL_NOM_AFFAIRE, e.SirenDeclare, LTRIM(ISNULL(a.NumeroVoie, '') + ' ' + ISNULL(a.TypeVoie, '') + ' ' + ISNULL(a.NomVoie, '')), a.CodePostal, a.Localite, t.R_TYPEPC_LIBELLE_ECRAN,
            {dates}, s.R_CODESOLUTI_LIBELLE_ECRAN, p.PRCLL_DATE_SOLUTION, c.R_CODECLOTUR_LIBELLE_ECRAN, p.PRCLL_DATE_CLOTURE{organes}
        FROM v2.PROCEDURE_COLLECTIVE AS p LEFT JOIN rcs.Identite AS e ON e.Id = p.PRCLL_ID_RPRTR LEFT JOIN v2.TYPE_PC AS t ON t.R_TYPEPC_VALEUR = p.PRCLL_TYPE_PC
            LEFT JOIN v2.CODE_SOLUTION AS s ON s.R_CODESOLUTI_VALEUR = p.PRCLL_CODE_SOLUTION LEFT JOIN v2.CODE_CLOTURE AS c ON c.R_CODECLOTUR_VALEUR = p.PRCLL_CODE_CLOTURE LEFT JOIN rcs.Adresse AS a ON a.Id = p.PRCLL_ID_ADRBS
        WHERE {choix} AND p.PRCLL_EXTERIEUR = 0 AND p.{date} >= @depuis AND p.{date} <= @jusque ORDER BY {ordre}
        """;

    private const string ChoixRedressement = "(p.PRCLL_CODE_SOLUTION IS NULL OR p.PRCLL_CODE_SOLUTION NOT LIKE 'LIJI%')";

    private static readonly string[] Debut = ["Procédure", "Dénomination", "SIREN", "Adresse", "CP", "Ville", "Type de procédure"], Organes = ["Commissaire à l'exécution du plan", "Administrateur", "Mandataire judiciaire", "Juge commissaire"];
    private static readonly int[] LargeursDebut = [12, 30, 10, 20, 8, 20, 15], LargeursOrganes = [25, 20, 20, 20];

    /// <summary>Une liste de procedures : ses titres et ses largeurs apres le type de procedure, sa selection, la date qui la borne.</summary>
    private sealed record Procedure(string Article, string Fichier, Func<int, string> Libelle, string[] Titres, int[] Largeurs, string Dates, string Choix, string Date, string Ordre, bool AvecOrganes = true);

    private static readonly Procedure[] Toutes =
    [
        new("REDJ", "Redressement-Judiciaire", n => $"{n} redressements judiciaires", ["Date Procédure", "Solution éventuelle", "Date solution", "Clôture éventuelle", "Date clôture"], [11, 20, 11, 20, 11],
            "p.PRCLL_DATE_OUVERTURE", ChoixRedressement, "PRCLL_DATE_OUVERTURE", "p.PRCLL_DATE_OUVERTURE DESC, p.PRCLL_NUM_PC DESC"),
        new("SAUV", "Sauvegardes", n => $"{n} sauvegardes", ["Date sauvegarde", "Date redressement", "Solution éventuelle", "Date solution", "Clôture éventuelle", "Date clôture"], [11, 11, 20, 11, 20, 11],
            "p.PRCLL_DATE_SAUVEGARDE, p.PRCLL_DATE_OUVERTURE", ChoixRedressement, "PRCLL_DATE_SAUVEGARDE", "p.PRCLL_DATE_SAUVEGARDE, p.PRCLL_NUM_PC DESC"),
        new("LIQJ", "Liquidations", n => $"{n} liquidations judiciaires", ["Date d'ouverture", "Type Solution", "Date solution", "Clôture éventuelle", "Date clôture"], [11, 20, 11, 20, 11],
            "p.PRCLL_DATE_OUVERTURE", "(p.PRCLL_CODE_SOLUTION LIKE 'LIJI%' OR p.PRCLL_CODE_SOLUTION LIKE 'LJ%')", "PRCLL_DATE_SOLUTION", "p.PRCLL_DATE_SOLUTION, p.PRCLL_NUM_PC DESC"),
        new("PLAN", "Derniers-Plans", n => $"{n} plans", ["Date d'ouverture", "Type Solution", "Date solution", "Clôture éventuelle", "Date clôture"], [11, 20, 11, 20, 11],
            "p.PRCLL_DATE_OUVERTURE", "(p.PRCLL_CODE_SOLUTION LIKE 'CS%' OR p.PRCLL_CODE_SOLUTION LIKE 'CT%' OR p.PRCLL_CODE_SOLUTION LIKE 'PLSAU%')", "PRCLL_DATE_SOLUTION", "p.PRCLL_DATE_SOLUTION, p.PRCLL_NUM_PC DESC"),
        new("CLOT", "Cloture", n => $"{n} clôtures", ["Date d'ouverture", "Type Solution", "Date solution", "Type Clôture", "Date clôture"], [11, 20, 11, 20, 11],
            "p.PRCLL_DATE_OUVERTURE", "p.PRCLL_CODE_CLOTURE IS NOT NULL", "PRCLL_DATE_CLOTURE", "p.PRCLL_DATE_CLOTURE, p.PRCLL_NUM_PC DESC", AvecOrganes: false),
    ];

    private const string Societes = """
        SELECT d.NumeroGestion, CONVERT(datetime, d.DateImmatriculation), m.Denomination, d.Siren, a.NumeroVoie + ' ' + t.Libelle + ' ' + a.NomVoie, a.CodePostal, a.Localite, n.Code, n.LibelleEcran,
            g.Civilite + ' ' + g.Patronyme + ' ' + g.Prenoms, g.Fonction
        FROM rcs.Dossier AS d JOIN rcs.InscritMoral AS m ON m.IdDossier = d.Id JOIN rcs.Identite AS e ON e.Id = d.IdIdentite JOIN rcs.Adresse AS a ON a.Id = e.IdAdresse JOIN ref.TypeVoie AS t ON t.Code = a.TypeVoie
            JOIN rcs.DirigeantNomme AS g ON g.IdDossier = d.Id AND g.Ordre = 1 AND g.EstPhysique = 1
            LEFT JOIN rcs.Activite AS v ON v.IdDossier = d.Id AND v.Niveau = 'Inscrit' AND v.CodeNaf IN (SELECT Code FROM ref.CodeNaf) LEFT JOIN ref.CodeNaf AS n ON n.Code = v.CodeNaf
        WHERE d.DateImmatriculation >= @depuis ORDER BY d.DateImmatriculation DESC, d.Id DESC
        """;

    private const string Commercants = """
        SELECT d.NumeroGestion, CONVERT(datetime, d.DateImmatriculation), i.Civilite + ' ' + i.Patronyme + ' ' + i.Prenoms, d.Siren, a.NumeroVoie + ' ' + t.Libelle + ' ' + a.NomVoie, a.CodePostal, a.Localite, n.Code, n.LibelleEcran
        FROM rcs.Dossier AS d JOIN rcs.InscritPhysique AS i ON i.IdDossier = d.Id JOIN rcs.Identite AS e ON e.Id = d.IdIdentite AND e.IdAdresse = i.IdAdresseDomicile JOIN rcs.Adresse AS a ON a.Id = e.IdAdresse
            JOIN ref.TypeVoie AS t ON t.Code = a.TypeVoie LEFT JOIN rcs.Activite AS v ON v.IdDossier = d.Id AND v.Niveau = 'Inscrit' AND v.CodeNaf IN (SELECT Code FROM ref.CodeNaf) LEFT JOIN ref.CodeNaf AS n ON n.Code = v.CodeNaf
        WHERE d.DateImmatriculation >= @depuis ORDER BY d.DateImmatriculation DESC, d.Id DESC
        """;

    private static readonly string[] TitresCreations = ["Numéro", "Date", "Dénomination", "SIREN", "Adresse", "CP", "Ville", "Code NAF", "Libellé NAF", "Dirigeant", "Fonction"];

    // ------------------------------------------------------------------------------------------------ faire

    /// <summary>Les listes du jour <paramref name="le"/>, pour chaque delai (en jours).</summary>
    public static async Task<IReadOnlyList<Liste>> FaireAsync(SqlConnection baseGreffe, string greffe, IReadOnlyList<int> delais, DateTime le, CancellationToken ct)
    {
        var listes = new List<Liste>();
        foreach (var delai in delais)
        {
            string Nom(string fichier) => $"Greffe_{greffe}_{fichier}_J-{delai.ToString(CultureInfo.InvariantCulture)}_{le.ToString("dd-MM-yyyy_HH_mm_ss", CultureInfo.InvariantCulture)}.csv";
            // L'article vendu : « 6M » et « 1A » pour six mois et un an.
            var duree = delai switch { 180 => "6M", 365 => "1A", _ => delai.ToString("00", CultureInfo.InvariantCulture) };
            listes.Add(await CreationsAsync(baseGreffe, "ENTC" + duree, Nom("Dernieres-Entreprises-Creees"), le.Date.AddDays(-delai), ct));
            foreach (var p in Toutes)
            {
                var organes = !p.AvecOrganes ? "" : ", " + string.Join(", ", new[] { "'CEP'", "'ADJ'", "'LIQ', 'LQJ', 'RDC', 'MDJ'" }.Select(f => string.Format(CultureInfo.InvariantCulture, Organe, f)))
                    + ", (SELECT TOP (1) ISNULL(j.JUG_CIVILITE, '') + ' ' + ISNULL(j.JUG_NOM, '') + ' ' + ISNULL(j.JUG_PRENOM, '') FROM v2.ETRE_JUGE_COMM AS k JOIN v2.JUGE AS j ON j.JUG_ID_JUG = k.ETJCM_ID_JUG WHERE k.ETJCM_FONCTION_PC = 'JCT' AND k.ETJCM_ID_PRCLL = p.PRCLL_ID_PRCLL)";
                var sql = Procedures.Replace("{dates}", p.Dates, StringComparison.Ordinal).Replace("{organes}", organes, StringComparison.Ordinal).Replace("{choix}", p.Choix, StringComparison.Ordinal)
                    .Replace("{date}", p.Date, StringComparison.Ordinal).Replace("{ordre}", p.Ordre, StringComparison.Ordinal);
                var lignes = await LireAsync(baseGreffe, sql, le.Date.AddDays(-delai), le.Date.AddDays(1).AddSeconds(-1), ct);
                var (titres, largeurs) = ((string[])[.. Debut, .. p.Titres, .. p.AvecOrganes ? Organes : []], (int[])[.. LargeursDebut, .. p.Largeurs, .. p.AvecOrganes ? LargeursOrganes : []]);
                var f = new Classeur(largeurs, [1, 3, 5, 8, 10, 12], 1);
                f.Ligne(1, titres);
                for (var i = 0; i < lignes.Count; i++) f.Ligne(i + 2, lignes[i]);
                listes.Add(new Liste(p.Article + duree, Nom(p.Fichier), p.Libelle(lignes.Count), lignes.Count, f.Octets()));
            }
        }
        return listes;
    }

    private static async Task<Liste> CreationsAsync(SqlConnection baseGreffe, string article, string nom, DateTime depuis, CancellationToken ct)
    {
        var (societes, commercants) = (await LireAsync(baseGreffe, Societes, depuis, null, ct), await LireAsync(baseGreffe, Commercants, depuis, null, ct));
        var f = new Classeur([13, 12, 30, 10, 25, 8, 25, 10, 25, 30, 10], [1, 2, 4, 6, 8, 11], 1, 2);
        f.Ligne(1, ["Sociétés"]);
        f.Ligne(2, TitresCreations);
        var y = 3;
        foreach (var l in societes) f.Ligne(y++, l);
        f.Ligne(++y, ["Commerçants"]);
        f.Ligne(++y, TitresCreations[..9]);
        f.Gras(y - 1);
        f.Gras(y);
        foreach (var l in commercants) f.Ligne(++y, l);
        return new Liste(article, nom, $"{societes.Count} sociétés commerciales et {commercants.Count} commerçants en nom", societes.Count + commercants.Count, f.Octets());
    }

    private static async Task<List<string[]>> LireAsync(SqlConnection cn, string sql, DateTime depuis, DateTime? jusque, CancellationToken ct)
    {
        await using var cmd = new SqlCommand(sql, cn) { CommandTimeout = 300 };
        cmd.Parameters.Add(new SqlParameter("@depuis", SqlDbType.DateTime) { Value = depuis });
        cmd.Parameters.Add(new SqlParameter("@jusque", SqlDbType.DateTime) { Value = (object?)jusque ?? DBNull.Value });
        await using var r = await cmd.ExecuteReaderAsync(ct);
        var lignes = new List<string[]>();
        while (await r.ReadAsync(ct))
            lignes.Add([.. Enumerable.Range(0, r.FieldCount).Select(i => r.IsDBNull(i) ? "" : r.GetValue(i) is DateTime d ? d.ToString(d.TimeOfDay == TimeSpan.Zero ? "dd/MM/yyyy" : "dd/MM/yyyy HH:mm:ss", CultureInfo.InvariantCulture)
                : Convert.ToString(r.GetValue(i), CultureInfo.InvariantCulture)!.Trim())]);
        return lignes;
    }

    /// <summary>Le format SYLK d'Excel, ecrit en Windows-1252 : largeurs, colonnes alignees a gauche, lignes de titre en gras, puis une cellule par ligne.</summary>
    private sealed class Classeur
    {
        private static readonly Encoding Windows = CodePagesEncodingProvider.Instance.GetEncoding(1252)!;
        private readonly StringBuilder texte = new("ID;PWXL;N;E\r\n");

        public Classeur(int[] largeurs, int[] aGauche, params int[] enGras)
        {
            for (var i = 0; i < largeurs.Length; i++) texte.Append(CultureInfo.InvariantCulture, $"F;W{i + 1} {i + 1} {largeurs[i]}\r\n");
            foreach (var c in aGauche) texte.Append(CultureInfo.InvariantCulture, $"F;C{c};FD0CF\r\n");
            foreach (var l in enGras) Gras(l);
        }

        public void Gras(int ligne) => texte.Append(CultureInfo.InvariantCulture, $"F;R{ligne};SDM4;FG0C\r\n");

        public void Ligne(int y, string[] cellules)
        {
            for (var x = 0; x < cellules.Length; x++) texte.Append(CultureInfo.InvariantCulture, $"C;Y{y};X{x + 1};K\"{cellules[x].Replace(";", ";;", StringComparison.Ordinal)}\"\r\n");
        }

        public byte[] Octets() => Windows.GetBytes(texte.ToString() + "E\r\n");
    }

    // ------------------------------------------------------------------------------------------------ mettre en vente

    /// <summary>Les listes du jour sont-elles deja en vente ? (le site date lui-meme sa ligne).</summary>
    public static async Task<bool> FaitesAsync(SqlConnection site, DateTime le, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("SELECT TOP (1) 1 FROM dbo.FICHIERENTREPRISE WHERE DateCreation >= @j", site);
        cmd.Parameters.AddWithValue("@j", le.Date);
        return await cmd.ExecuteScalarAsync(ct) is not null;
    }

    /// <summary>Les delais du greffe (WEB_LISTES_DELAIS), en jours.</summary>
    public static async Task<IReadOnlyList<int>> DelaisAsync(SqlConnection baseGreffe, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("SELECT TOP (1) Valeur FROM soc.Reglage WHERE Code = 'WEB_LISTES_DELAIS'", baseGreffe);
        var texte = await cmd.ExecuteScalarAsync(ct) as string;
        return [.. (string.IsNullOrWhiteSpace(texte) ? DelaisParDefaut : texte).Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(t => int.TryParse(t, NumberStyles.None, CultureInfo.InvariantCulture, out var j) && j > 0 ? j : throw new InvalidOperationException($"WEB_LISTES_DELAIS : « {t} » n'est pas un nombre de jours."))];
    }

    /// <summary>Range les fichiers dans le dossier du site, puis les inscrit tous ensemble dans sa base : une panne avant laisse le site a la veille, et le passage suivant recommence.</summary>
    public static async Task DeposerAsync(SqlConnection site, string dossier, IReadOnlyList<Liste> listes, CancellationToken ct)
    {
        if (!Directory.Exists(dossier)) throw new InvalidOperationException($"Le dossier des listes du site est introuvable : {dossier}.");
        foreach (var l in listes) await File.WriteAllBytesAsync(Path.Combine(dossier, l.Nom), l.Contenu, ct);
        await using var tx = (SqlTransaction)await site.BeginTransactionAsync(ct);
        foreach (var l in listes)
        {
            await using var cmd = new SqlCommand("INSERT INTO dbo.FICHIERENTREPRISE (IdArticle, Nom, Libelle, NBEntreprise) VALUES (@a, @n, @l, @k)", site, tx);
            cmd.Parameters.AddWithValue("@a", l.Article);
            cmd.Parameters.AddWithValue("@n", l.Nom);
            cmd.Parameters.AddWithValue("@l", l.Libelle);
            cmd.Parameters.AddWithValue("@k", l.Nombre);
            await cmd.ExecuteNonQueryAsync(ct);
        }
        await tx.CommitAsync(ct);
    }
}

/// <summary>
/// LES DATES D'IMPRESSION ET D'AFFRANCHISSEMENT RENDUES AU SITE (CommandeWWW.UpdateDateAffranchissement, Edi\DLL\EdiMetier\EdiCmdWeb\EdiCmdLocal) : le client du site y lit le depart de sa commande. Le
/// suivi du centre d'impression (LrarSuivi.cs) les a posees sur les editions du greffe ; ici, celles des sept derniers jours vont aux articles de la commande « SL-GTC&lt;greffe&gt;-&lt;numero&gt; »,
/// avec le numero de la demande. Une date deja rendue n'est jamais changee.
/// </summary>
public static class DatesSiteWeb
{
    public const int Jours = 7;

    /// <summary>Le recapitulatif d'une commande (LIGNE_EDITION, « REFERENCE= ») et l'etat d'endettement (DEMANDE_EDITION, « REFERENCE_COMMANDE ») portent la reference du site.</summary>
    private const string Parties = """
        SELECT CONVERT(nvarchar(max), l.LGEDT_TEXTE_PARAMETRE) AS Parametres, l.LGEDT_PLIEUSE_DATE_IMPRESSION AS Imprimee, l.LGEDT_PLIEUSE_DATE_AFFRANCHISSEMENT AS Affranchie, d.DMND_NUM_DEMANDE AS Demande
        FROM v2.LIGNE_EDITION AS l LEFT JOIN v2.DEMANDE AS d ON d.DMND_ID_DMND = l.LGEDT_ID_DMND
        WHERE l.LGEDT_CODE_MODELE_DOC = 'CMDWEB_1_IMP' AND (l.LGEDT_PLIEUSE_DATE_IMPRESSION > @depuis OR l.LGEDT_PLIEUSE_DATE_AFFRANCHISSEMENT > @depuis) AND l.LGEDT_TEXTE_PARAMETRE LIKE @marque
        UNION ALL SELECT CONVERT(nvarchar(max), e.DMNED_PARAMETRE_GENERATION), e.DMNED_PLIEUSE_DATE_IMPRESSION, e.DMNED_PLIEUSE_DATE_AFFRANCHISSEMENT, d.DMND_NUM_DEMANDE
        FROM v2.DEMANDE_EDITION AS e LEFT JOIN v2.DEMANDE AS d ON d.DMND_ID_DMND = e.DMNED_ID_DMND
        WHERE e.DMNED_TYPE_GENERATION = 'REPORT_SQL' AND e.DMNED_CODE_MAQUETTE LIKE 'RPT_%' AND (e.DMNED_PLIEUSE_DATE_IMPRESSION > @depuis OR e.DMNED_PLIEUSE_DATE_AFFRANCHISSEMENT > @depuis) AND CONVERT(nvarchar(max), e.DMNED_PARAMETRE_GENERATION) LIKE @marque
        """;

    private const string Rendre = """
        UPDATE dbo.COMMANDEARTICLE SET DateEdition = ISNULL(DateEdition, @imprimee), DateAffranchissement = ISNULL(DateAffranchissement, @affranchie), RIG_NUM_DEMANDE = ISNULL(RIG_NUM_DEMANDE, @demande)
        WHERE IDCommande = @commande AND ((DateEdition IS NULL AND @imprimee IS NOT NULL) OR (DateAffranchissement IS NULL AND @affranchie IS NOT NULL) OR (RIG_NUM_DEMANDE IS NULL AND @demande IS NOT NULL));
        """;

    private static async Task<List<(int Commande, DateTime? Imprimee, DateTime? Affranchie, string? Demande)>> PartiesAsync(SqlConnection baseGreffe, string greffe, DateTime le, CancellationToken ct)
    {
        var marque = $"SL-GTC{greffe}-";
        await using var cmd = new SqlCommand(Parties, baseGreffe) { CommandTimeout = 120 };
        cmd.Parameters.Add(new SqlParameter("@depuis", SqlDbType.DateTime) { Value = le.AddDays(-Jours) });
        cmd.Parameters.AddWithValue("@marque", $"%{marque}%");
        await using var r = await cmd.ExecuteReaderAsync(ct);
        var lues = new List<(int, DateTime?, DateTime?, string?)>();
        while (await r.ReadAsync(ct))
        {
            var texte = r.GetString(0);
            var numero = new string([.. texte[(texte.IndexOf(marque, StringComparison.OrdinalIgnoreCase) + marque.Length)..].TakeWhile(char.IsAsciiDigit)]);
            if (int.TryParse(numero, NumberStyles.None, CultureInfo.InvariantCulture, out var commande))
                lues.Add((commande, r.IsDBNull(1) ? null : r.GetDateTime(1), r.IsDBNull(2) ? null : r.GetDateTime(2), r.IsDBNull(3) ? null : Convert.ToString(r.GetValue(3), CultureInfo.InvariantCulture)!.Trim()));
        }
        return lues;
    }

    /// <summary>Rend le nombre d'articles du site mis a jour (0 : tout etait deja rendu).</summary>
    public static async Task<int> RendreAsync(SqlConnection site, SqlConnection baseGreffe, string greffe, DateTime le, CancellationToken ct)
    {
        var rendus = 0;
        foreach (var p in await PartiesAsync(baseGreffe, greffe, le, ct))
        {
            await using var cmd = new SqlCommand(Rendre, site);
            cmd.Parameters.AddWithValue("@commande", p.Commande);
            cmd.Parameters.Add(new SqlParameter("@imprimee", SqlDbType.DateTime) { Value = (object?)p.Imprimee ?? DBNull.Value });
            cmd.Parameters.Add(new SqlParameter("@affranchie", SqlDbType.DateTime) { Value = (object?)p.Affranchie ?? DBNull.Value });
            cmd.Parameters.Add(new SqlParameter("@demande", SqlDbType.VarChar, 50) { Value = (object?)p.Demande ?? DBNull.Value });
            rendus += await cmd.ExecuteNonQueryAsync(ct);
        }
        return rendus;
    }
}

/// <summary>
/// LE SITE WEB DU GREFFE, en dehors de ses commandes (ReceptionSiteWeb) : les enrolements au fil de la journee, les dates de depart rendues aux clients (trois fois par jour) et les listes
/// d'entreprises, une fois par jour. Eteint tant que <see cref="CleGreffes"/> est vide. La base du site est celle des commandes, « Echanges:SiteWeb:&lt;greffe&gt;:Connexion » (coffre du serveur) ;
/// « Echanges:SiteWeb:&lt;greffe&gt;:DossierListes » vide : pas de listes.
/// </summary>
public sealed class EchangeSiteWeb(CatalogueGreffes catalogue, BaseRig commune, DistributeurNumeros numeros, JournalErreurs journal, ReglagesSupervision supervision, IConfiguration configuration, TimeProvider? horloge = null)
    : EchangePlanifie(catalogue, commune, journal, supervision, configuration, CleGreffes, horloge)
{
    public const string CleGreffes = "Echanges:SiteWeb:EnrolementsGreffes", ClePieces = "Echanges:SiteWeb:DossierAssignations", CleHeureListes = "Echanges:SiteWeb:HeureListes", NomTraitement = "echanges-site-enrolements",
        ChargeEnrolements = "enrolements", ChargeListes = "listes", ChargeDates = "dates";

    private readonly TimeSpan heureListes = Lue(configuration[CleHeureListes]);

    private static TimeSpan Lue(string? v) => string.IsNullOrWhiteSpace(v) ? new TimeSpan(5, 0, 0) : TimeSpan.TryParseExact(v.Trim(), @"h\:mm", CultureInfo.InvariantCulture, out var h) ? h
        : throw new InvalidOperationException($"{CleHeureListes} = « {v} » : une heure « hh:mm » est attendue.");

    public override string Nom => NomTraitement;

    private string? DossierListes(string greffe) => Configuration[$"Echanges:SiteWeb:{greffe}:DossierListes"] is { } d && !string.IsNullOrWhiteSpace(d) ? d.Trim() : null;

    private async Task<SqlConnection> SiteAsync(string greffe, CancellationToken ct)
    {
        var cle = $"Echanges:SiteWeb:{greffe}:Connexion";
        var cn = new SqlConnection(Configuration[cle] is { Length: > 0 } c ? c : throw new InvalidOperationException($"{cle} est vide alors que {CleGreffes} = « {Configuration[CleGreffes]} »."));
        try { await cn.OpenAsync(ct); return cn; }
        catch { await cn.DisposeAsync(); throw; }
    }

    protected override async Task<IReadOnlyList<string>> DuesAsync(FicheGreffe greffe, SqlConnection cn, DateTime local, CancellationToken ct)
    {
        await using var site = await SiteAsync(greffe.Code, ct);
        var dues = new List<string>();
        if ((await EnrolementsSiteWeb.APrendreAsync(site, ct)).Count > 0 || await FluxEntrants.FluxAIntegrerAsync(cn, EnrolementsSiteWeb.CodeEdi, greffe.Code, ct)) dues.Add(ChargeEnrolements);
        // Le suivi du centre d'impression descend dans la journee : trois passages suffisent a RIG v2 comme ici, l'ecriture ne se refait pas.
        if (local.Hour is 8 or 13 or 18 && local.Minute < 15) dues.Add(ChargeDates);
        if (DossierListes(greffe.Code) is not null && local.TimeOfDay >= heureListes && !await ListesSiteWeb.FaitesAsync(site, local, ct)) dues.Add(ChargeListes);
        return dues;
    }

    protected override async Task<IReadOnlyList<string>> JouerAsync(string greffe, string charge, SqlConnection cn, CancellationToken ct)
    {
        if (charge is not (ChargeEnrolements or ChargeListes or ChargeDates)) throw ChargeInconnue(charge);
        await using var site = await SiteAsync(greffe, ct);
        await using var baseGreffe = await Catalogue.OuvrirBaseV3Async(greffe, ct);
        switch (charge)
        {
            case ChargeDates:
                await DatesSiteWeb.RendreAsync(site, baseGreffe, greffe, Maintenant(), ct);
                return [];
            case ChargeListes:
                await ListesSiteWeb.DeposerAsync(site, DossierListes(greffe) ?? throw ChargeInconnue(charge), await ListesSiteWeb.FaireAsync(baseGreffe, greffe, await ListesSiteWeb.DelaisAsync(baseGreffe, ct), Maintenant(), ct), ct);
                return [];
            default:
                var (_, prises) = await EnrolementsSiteWeb.PrendreAsync(site, baseGreffe, cn, greffe, Dossier(ClePieces)!, Maintenant(), ct);
                var (_, ouvertes) = await EnrolementsSiteWeb.IntegrerAsync(cn, baseGreffe, greffe, numeros, Maintenant, ct);
                return [.. prises, .. ouvertes];
        }
    }
}
