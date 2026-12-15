using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « VÉRIFICATION DE LA BASE » DE L'EXPRESSO (PROC_VERIFBASE) : ses lignes et « Imprimer » (lot 26 du plan-0b5d53ce, 11/12/2026 ; descripteur :
/// Pont/EcransGeneres/ExpressoExpertises.cs). Mode d'emploi : LecteurEcran.cs et EcrivainEcran.cs.
///
/// SOURCE (ancien RIG) : D:\RigApplication\Source\VB6\Exe\Rig\RIG_Factu_Expresso\frmSupervisionBase.frm (« Supervision de la base de données »,
/// menu « Administration », VERIFBASE, frmLeft.frm:114) : la période « Vérification du … au » (du 1er janvier de l'année à aujourd'hui, Form_Load
/// :211-212) ; « Imprimer » (cmdLancer_Click :154-187, m_RemplirCrystal :345-469) remplit la table ##SUPERVISION_BASE de dix contrôles (numéro,
/// nature, nom, succès « Info », texte SQL, résultat) et l'imprime (Expresso_SupervisionBase.rpt, titre « Supervision de la base de données du
/// &lt;intitulé du greffe&gt; le &lt;maintenant&gt; », m_PreparerRecordset :247-248 pour l'ordre des colonnes). Chaque contrôle parcourt les millésimes des
/// factures (LEFT(FACTU_NUMERO_FACTURE, 2)) égaux à l'année du début ou de la fin, sur les factures ou les articles créés dans la période :
///   1. « Recherche Numéros facture manquants » (m_Trou_Facturation :471-605) : les trous de la numérotation (les 6 derniers chiffres) ;
///   2. « Nombre de factures et d'avoirs » (m_Point_Factures :606-735) : le total, les avoirs (TTC négatif), les factures de doit ;
///   3. « Nombre de facture(s) non comptabilisée(s) » (:746-780) et 4. « Liste des journées non comptabilisées » (:790-827) ;
///   5. « Liste des factures à zéro » (:839-892) ; 6. « Liste des factures sans articles » (:905-963) ;
///   7. « Lignes articles non utilisées pour la Tva » (ARTUT_DATE_TVA vide, :978-1040) ; 8. « Lignes d'articles tarifées » (sans facture, :1053-1107) ;
///   9. « Palmarés des 10 meilleurs Articles » (:1121-1160) ; 10. « Quantité facturée par ligne d'article » (:1174-1212).
/// Les requêtes sont celles de RIG v2, aux tables v2.* et aux dates passées en paramètres ; le texte SQL du contrôle est celui que RIG v2 imprime
/// (dates écrites CONVERT(datetime, …, 111)). « La plage de date sélectionnée n'est pas valide » (:656-660) : la période refusée en rouge.
/// ÉCARTS À RIG v2, nommés (🐞 du code V2, corrigés) : (a) les contrôles 2 et 3 ajoutent le compte du dernier millésime retenu à CHAQUE millésime
/// suivant de la liste, même hors période (lngNombreFact n'est pas remis à zéro, :715 et :769) -- la V3 ne totalise que les millésimes de la
/// période ; (b) les contrôles 3 et 5 à 10 REMPLACENT le résultat à chaque millésime (« strResultat = "Année : " … », :751, :845, :912, :984, :1059,
/// :1127, :1180) -- sur une période à cheval sur deux années, RIG v2 n'imprime que la seconde ; la V3 les met l'une après l'autre ; (c) un numéro de
/// facture dont les 6 derniers caractères ne sont pas un nombre arrête RIG v2 (CLng :538 et :550, erreur, contrôle 1 absent de l'état) : la V3 l'écarte du calcul
/// des trous ; (d) les listes sans ORDER BY de RIG v2 (journées, factures, demandes) sont triées, et le palmarès départage ses ex æquo par code.
/// LIGNES (règle écrite) : un contrôle qui compte des anomalies -> AFaire s'il en trouve, Validee sinon ; un contrôle d'information (nombre de
/// factures, palmarès, quantités) -> EnCours.
/// </summary>
internal static partial class SupervisionBase
{
    internal const string CriterePeriode = "Période";

    /// <summary>Le message de RIG v2 quand la fin précède le début (m_Point_Factures :656-660).</summary>
    internal const string PeriodeInvalide = "La plage de date sélectionnée n'est pas valide. Veuillez modifier votre sélection";

    internal const string Succes = "Info", Facture = "FACTURE", ArticleUtilise = "ARTICLE_UTILISE";

    /// <summary>Un contrôle : la ligne de ##SUPERVISION_BASE ; <paramref name="Anomalies"/> : le nombre trouvé, -1 pour une information.</summary>
    internal sealed record Controle(int Numero, string Nature, string Nom, string TexteSql, string Resultat, int Anomalies);

    /// <summary>La période (du 1er janvier de l'année à aujourd'hui par défaut, Form_Load :211-212) ; null : la fin précède le début.</summary>
    internal static (DateTime Du, DateTime Au)? Periode(RechercheEcran r, DateTime aujourdhui)
    {
        var bornes = (r.Critere(CriterePeriode) ?? "").Split('|');
        var du = (CriteresConsultation.Date(bornes[0]) ?? new DateTime(aujourdhui.Year, 1, 1)).Date;
        var au = (CriteresConsultation.Date(bornes.Length > 1 ? bornes[1] : null) ?? aujourdhui).Date;
        return du > au ? null : (du, au);
    }

    // Les requêtes de RIG v2 au mot près ; {M} le millésime, {DU} et {AU} les bornes ; FROM/JOIN FACTURE et ARTICLE_UTILISE deviennent v2.*.
    private const string Millesimes = "select distinct LEFT(FACTU_NUMERO_FACTURE,2) as MILLESIME FROM FACTURE ORDER BY 1 ASC";
    private const string Numeros = "select Right(FACTU_NUMERO_FACTURE,6) as NumFact from FACTURE where LEFT(FACTU_NUMERO_FACTURE,2)={M} AND FACTU_DATE_CREATION BETWEEN  {DU} AND {AU} order by NumFact asc";
    private const string NombreTotal = "SELECT COUNT(*) as NombreFactTot FROM FACTURE WITH (nolock) WHERE LEFT(FACTU_NUMERO_FACTURE,2)={M} AND FACTU_DATE_CREATION BETWEEN {DU} AND {AU}";
    private const string NombreAvoirs = "SELECT COUNT(*) as NombreAvoir FROM FACTURE WITH (nolock) WHERE LEFT(FACTU_NUMERO_FACTURE,2)={M} AND FACTU_MONTANT_TTC<0 AND FACTU_DATE_CREATION BETWEEN {DU} AND {AU}";
    private const string NonComptabilisees = "SELECT COUNT(*) as NombreFactNonCpta FROM FACTURE WITH (nolock)where LEFT(FACTU_NUMERO_FACTURE,2)={M} AND FACTU_DATE_COMPTABILISATION is null AND FACTU_DATE_CREATION BETWEEN  {DU} AND {AU}";
    private const string Journees = "SELECT DISTINCT DAY(FACTU_DATE_CREATION)as JOUR, MONTH(FACTU_DATE_CREATION) as MOIS,YEAR(FACTU_DATE_CREATION)as ANNEE FROM FACTURE WITH (nolock) WHERE LEFT(FACTU_NUMERO_FACTURE,2)={M} AND FACTU_DATE_COMPTABILISATION IS NULL AND FACTU_DATE_CREATION BETWEEN  {DU} AND {AU}";
    private const string NombreAZero = "SELECT COUNT(*) as NombreFactAZero FROM FACTURE WITH (nolock) WHERE LEFT(FACTU_NUMERO_FACTURE,2)={M} AND FACTU_MONTANT_TTC=0 AND FACTU_DATE_CREATION BETWEEN  {DU} AND {AU}";
    private const string ListeAZero = "SELECT FACTU_NUMERO_FACTURE as FACT, FACTU_DATE_CREATION as DATE FROM FACTURE WITH (nolock) WHERE LEFT(FACTU_NUMERO_FACTURE,2)={M} AND FACTU_MONTANT_TTC=0 AND FACTU_DATE_CREATION BETWEEN  {DU} AND {AU}";
    private const string SansArticle = " LEFT(FACTU_NUMERO_FACTURE,2)={M} AND FACTU_NUMERO_FACTURE NOT IN (SELECT FACTU_NUMERO_FACTURE FROM ARTICLE_UTILISE INNER JOIN FACTURE ON ARTICLE_UTILISE.ARTUT_NUMERO_FACTURE = FACTURE.FACTU_NUMERO_FACTURE) AND FACTU_DATE_CREATION BETWEEN  {DU} AND {AU}";
    private const string NombreSansArticle = "SELECT COUNT(*) as NbrFactSansArt FROM FACTURE WITH (nolock) WHERE" + SansArticle;
    private const string ListeSansArticle = "SELECT FACTU_NUMERO_FACTURE as Fact,FACTU_DATE_CREATION as Date FROM FACTURE WITH (nolock) WHERE" + SansArticle;
    private const string NombreNonTva = "SELECT COUNT(*) as NbrLigneArtNonTva FROM ARTICLE_UTILISE WITH (nolock) WHERE LEFT(ARTUT_NUMERO_FACTURE,2)={M} AND (ARTUT_DATE_TVA Is Null) AND ARTUT_DATE_CREATION BETWEEN  {DU} AND {AU}";
    private const string JourneesNonTva = "SELECT DISTINCT day(ARTUT_DATE_CREATION) as Jour,month(ARTUT_DATE_CREATION) as Mois,year(ARTUT_DATE_CREATION) As Annee From ARTICLE_UTILISE WITH (nolock) Where  LEFT(ARTUT_NUMERO_FACTURE,2)={M} AND ARTUT_DATE_TVA Is Null AND ARTUT_NUMERO_FACTURE is NOT NULL AND ARTUT_DATE_CREATION BETWEEN  {DU} AND {AU}";
    private const string NombreTarifees = "SELECT COUNT(*) as NbrLigneTarife FROM ARTICLE_UTILISE WITH (nolock) WHERE right(YEAR(ARTUT_DATE_CREATION),2)={M} AND (ARTUT_NUMERO_FACTURE Is Null) AND ARTUT_DATE_CREATION BETWEEN  {DU} AND {AU}";
    private const string DemandesTarifees = "SELECT DISTINCT ARTUT_NUM_DEMANDE From ARTICLE_UTILISE WITH (nolock) Where  right(YEAR(ARTUT_DATE_CREATION),2)={M} AND ARTUT_NUMERO_FACTURE IS NULL AND ARTUT_DATE_CREATION BETWEEN  {DU} AND {AU}";
    private const string Palmares = "SELECT TOP 10 ARTUT_CODE_ARTICLE AS Article, COUNT(*) as NbreOccur FROM ARTICLE_UTILISE WITH (nolock) WHERE right(YEAR(ARTUT_DATE_CREATION),2)={M} AND ARTUT_DATE_CREATION BETWEEN  {DU} AND {AU} GROUP BY ARTUT_CODE_ARTICLE ORDER BY 2 DESC";
    private const string Quantites = "SELECT  ARTUT_QUANTITE AS QteFacturee, COUNT(*) as NbreLignes FROM ARTICLE_UTILISE WITH (nolock) WHERE right(YEAR(ARTUT_DATE_CREATION),2)={M} AND ARTUT_DATE_CREATION BETWEEN  {DU} AND {AU} GROUP BY ARTUT_QUANTITE ORDER BY 1 DESC";

    [GeneratedRegex(@"(?<=\b(?:FROM|JOIN)\s+)(FACTURE|ARTICLE_UTILISE)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TablesV2();

    /// <summary>ElimineZeroDevant (:315-343) : les zéros de tête retirés.</summary>
    private static string SansZeros(string s) => s.TrimStart('0');

    private static string Jour(object? o) => o is DateTime d ? d.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) : "";

    /// <summary>Les dix contrôles de la période, lus par <paramref name="lire"/> (la base du lecteur, ou la transaction du geste).</summary>
    internal static async Task<Controle[]> CalculerAsync(Func<string, SqlParameter[], Task<SqlDataReader>> lire, DateTime du, DateTime au)
    {
        string Texte(string modele, string m) => modele.Replace("{M}", "'" + m + "'", StringComparison.Ordinal)
            .Replace("{DU}", $"CONVERT(datetime,'{du.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}',111)", StringComparison.Ordinal)
            .Replace("{AU}", $"CONVERT(datetime,'{au.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)} 23:59:59',111)", StringComparison.Ordinal);
        async Task<List<object?[]>> Lire(string modele, string m, string tri = "")
        {
            var sql = TablesV2().Replace(modele.Replace("{M}", "@m", StringComparison.Ordinal).Replace("{DU}", "@du", StringComparison.Ordinal)
                .Replace("{AU}", "@auSoir", StringComparison.Ordinal), "v2.$1") + tri;
            var lues = new List<object?[]>();
            await using var r = await lire(sql, [new SqlParameter("@m", m), new SqlParameter("@du", du), new SqlParameter("@auSoir", au.AddDays(1).AddSeconds(-1))]);
            while (await r.ReadAsync())
            {
                var v = new object?[r.FieldCount];
                for (var i = 0; i < r.FieldCount; i++) v[i] = r.IsDBNull(i) ? null : r.GetValue(i);
                lues.Add(v);
            }
            return lues;
        }
        async Task<int> Compter(string modele, string m) => (await Lire(modele, m)) is [var l, ..] ? Convert.ToInt32(l[0], CultureInfo.InvariantCulture) : 0;
        static string Couper(string s) => s.Length >= 2 ? s[..^2] : "";   // Left(strResultat, Len(strResultat) - 2)

        // Les millésimes des factures égaux à l'année du début ou de la fin (Right(Year(dtDateInf), 2) = vItem Or …).
        var annees = new[] { du.ToString("yy", CultureInfo.InvariantCulture), au.ToString("yy", CultureInfo.InvariantCulture) };
        var millesimes = (await Lire(Millesimes, "")).Select(l => l[0] as string ?? "").Where(m => annees.Contains(m)).ToArray();
        var controles = new List<Controle>();
        var dernier = Millesimes;   // le dernier texte SQL de RIG v2 (strSQL), celui que l'état imprime
        string DernierTexte(string modele) => millesimes.Length > 0 ? Texte(modele, millesimes[^1]) : dernier;

        // 1. Les trous de la numérotation.
        var res = new StringBuilder();
        long manquantes = 0;
        foreach (var m in millesimes)
        {
            res.Append("Année : ").Append(m).Append('\n');
            var numeros = (await Lire(Numeros, m)).Select(l => long.TryParse(SansZeros(l[0] as string ?? ""), NumberStyles.None, CultureInfo.InvariantCulture, out var n)
                ? n : SansZeros(l[0] as string ?? "").Length == 0 ? 0 : -1).Where(n => n >= 0).ToArray();
            res.Append("Manque Facture(s) : \n");
            long parAnnee = 0;
            for (var i = 0; i < numeros.Length; i++)
            {
                if (i == numeros.Length - 1)
                {
                    res.Length -= 2;
                    res.Append(" - Soit ").Append(parAnnee).Append(" Facture(s)").Append('\n');
                    manquantes += parAnnee;
                    break;
                }
                for (var k = 1L; k <= numeros[i + 1] - numeros[i] - 1; k++) { parAnnee++; res.Append(numeros[i] + k).Append("; "); }
            }
        }
        res.Append(" - Soit au total : ").Append(manquantes).Append(" facture(s)");
        controles.Add(new Controle(1, Facture, "Recherche Numéros facture manquants", "Traitement VB dans frmSupervisionBase.m_Trou_Facturation", res.ToString(), (int)manquantes));

        // 2. Le nombre de factures et d'avoirs.
        res.Clear();
        int total = 0, avoirs = 0;
        foreach (var m in millesimes)
        {
            var n = await Compter(NombreTotal, m);
            var a = await Compter(NombreAvoirs, m);
            res.Append("Année : ").Append(m).Append(" - Au total ").Append(n).Append(" facture(s) \n")
               .Append("dont ").Append(a).Append(" facture(s) d'avoir et ").Append(n - a).Append(" facture(s) de doit.\n\n");
            (total, avoirs) = (total + n, avoirs + a);
        }
        res.Append("Soit toutes années confondues : \n").Append(total).Append(" facture(s) dont ").Append(avoirs).Append(" facture(s) d'avoir et ")
           .Append(total - avoirs).Append(" facture(s) de doit.");
        controles.Add(new Controle(2, Facture, "Nombre de factures et d'avoirs", "Traitement VB dans frmSupervisionBase.m_Point_Factures", res.ToString(), -1));
        if (millesimes.Length > 0) dernier = Texte(NombreAvoirs, millesimes[^1]);

        // 3. Les factures non comptabilisées.
        res.Clear();
        var nonCpta = 0;
        foreach (var m in millesimes)
        {
            var n = await Compter(NonComptabilisees, m);
            res.Append("Année : ").Append(m).Append(" - ").Append(n).Append(" factures.\n");
            nonCpta += n;
        }
        res.Append("Soit au total : ").Append(nonCpta).Append(" facture(s)");
        controles.Add(new Controle(3, Facture, "Nombre de facture(s) non comptabilisée(s)", DernierTexte(NonComptabilisees), res.ToString(), nonCpta));
        dernier = DernierTexte(NonComptabilisees);

        // 4. Les journées non comptabilisées.
        res.Clear();
        var journees = 0;
        foreach (var m in millesimes)
        {
            var bloc = new StringBuilder("Année : " + m + " - Journée(s) non comptabilisée(s) : ");
            foreach (var j in await Lire(Journees, m, " ORDER BY ANNEE, MOIS, JOUR"))
            {
                bloc.Append(j[0]).Append('/').Append(j[1]).Append('/').Append(j[2]).Append("; ");
                journees++;
            }
            res.Append(Couper(bloc.ToString())).Append('\n');
        }
        controles.Add(new Controle(4, Facture, "Liste des journées non comptabilisées", DernierTexte(Journees), res.ToString(), journees));
        dernier = DernierTexte(Journees);

        // 5. Les factures à zéro ; 6. les factures sans articles.
        async Task<(string Resultat, int Nombre)> Factures(string compte, string liste, string libelle)
        {
            var blocs = new List<string>();
            var nombre = 0;
            foreach (var m in millesimes)
            {
                var n = await Compter(compte, m);
                var bloc = new StringBuilder("Année : " + m + " - " + n + libelle + "Soit facture(s) : ");
                foreach (var f in await Lire(liste, m, " ORDER BY FACTU_NUMERO_FACTURE"))
                {
                    var numero = f[0] as string ?? "";
                    bloc.Append(SansZeros(numero.Length > 6 ? numero[^6..] : numero)).Append(" du ").Append(Jour(f[1])).Append("; ");
                }
                blocs.Add(Couper(bloc.ToString()));
                nombre += n;
            }
            return (string.Join("\n", blocs), nombre);
        }
        var (aZero, nbAZero) = await Factures(NombreAZero, ListeAZero, " facture(s)\n");
        controles.Add(new Controle(5, Facture, "Liste des factures à zéro", DernierTexte(ListeAZero), aZero, nbAZero));
        var (sansArticles, nbSansArticles) = await Factures(NombreSansArticle, ListeSansArticle, " Factures \n");
        controles.Add(new Controle(6, Facture, "Liste des factures sans articles", "Traitement VB", sansArticles, nbSansArticles));

        // 7. Les lignes d'articles non utilisées pour la TVA ; 8. les lignes tarifées (sans facture).
        res.Clear();
        var nonTva = 0;
        foreach (var m in millesimes)
        {
            var n = await Compter(NombreNonTva, m);
            var bloc = new StringBuilder("- Année : " + m + " - " + n + "  lignes de Facture(s) non utilisée(s).\nSoit les journées : ");
            foreach (var j in await Lire(JourneesNonTva, m, " ORDER BY Annee, Mois, Jour")) bloc.Append(j[0]).Append('/').Append(j[1]).Append('/').Append(j[2]).Append("; ");
            res.Append(Couper(bloc.ToString())).Append('\n');
            nonTva += n;
        }
        controles.Add(new Controle(7, ArticleUtilise, "Lignes articles non utilisées pour la Tva", DernierTexte(JourneesNonTva), res.ToString(), nonTva));
        res.Clear();
        var tarifees = 0;
        foreach (var m in millesimes)
        {
            var n = await Compter(NombreTarifees, m);
            var bloc = new StringBuilder("- Année : " + m + " - " + n + "  ligne(s) de Tarification.\nSoit les Demandes : ");
            foreach (var d in await Lire(DemandesTarifees, m, " ORDER BY ARTUT_NUM_DEMANDE")) bloc.Append(d[0]).Append("; ");
            res.Append(Couper(bloc.ToString())).Append('\n');
            tarifees += n;
        }
        controles.Add(new Controle(8, ArticleUtilise, "Lignes d'articles tarifées ", DernierTexte(DemandesTarifees), res.ToString(), tarifees));

        // 9. Le palmarès des articles ; 10. les quantités facturées.
        res.Clear();
        foreach (var m in millesimes)
        {
            res.Append("- Année : ").Append(m).Append(" -  Soit les Articles : \n");
            foreach (var a in await Lire(Palmares, m, ", 1")) res.Append(a[0]).Append(" -- ").Append(a[1]).Append('\n');
        }
        controles.Add(new Controle(9, ArticleUtilise, "Palmarés des 10 meilleurs Articles ", DernierTexte(Palmares), res.ToString(), -1));
        res.Clear();
        foreach (var m in millesimes)
        {
            res.Append("- Année : ").Append(m).Append(" -  Soit les Articles : \n");
            foreach (var q in await Lire(Quantites, m)) res.Append(q[1]).Append(" ligne(s) d'article avec la quantité facturée de : ").Append(q[0]).Append('\n');
        }
        controles.Add(new Controle(10, ArticleUtilise, "Quantité facturée par ligne d'article ", DernierTexte(Quantites), res.ToString(), -1));
        return [.. controles];
    }

    private static string T(string s) => "'" + s.Replace("'", "''", StringComparison.Ordinal) + "'";

    /// <summary>La requête de l'état : les lignes de ##SUPERVISION_BASE, aux colonnes et dans l'ordre de m_PreparerRecordset (:247-248).</summary>
    internal static string Requete(IEnumerable<Controle> controles) => string.Join(" UNION ALL ", controles.Select(c =>
        $"SELECT {c.Numero} AS SUPER_NUMERO_CONTROLE, {T(c.Nature)} AS SUPER_NATURE_CONTROLE, {T(c.Nom)} AS SUPER_NOM_CONTROLE, {T(Succes)} AS SUPER_SUCCES_CONTROLE, " +
        $"{T(c.TexteSql)} AS SUPER_TEXTE_SQL, {T(c.Resultat)} AS SUPER_TEXTE_RESULTAT")) + " ORDER BY SUPER_NUMERO_CONTROLE";

    internal static string Etat(Controle c) => c.Anomalies < 0 ? "EnCours" : c.Anomalies == 0 ? "Validee" : "AFaire";

    internal static string Groupe(Controle c) => c.Nature == Facture ? "Factures" : "Articles utilisés";
}

/// <summary>« Vérification de la base » (PROC_VERIFBASE) : les dix contrôles de la période (voir l'en-tête).</summary>
internal sealed class LecteurSupervisionBase : IRechercheEcran
{
    public string Procedure => "PROC_VERIFBASE";

    public IReadOnlyCollection<string> Criteres { get; } = [SupervisionBase.CriterePeriode];

    // RIG v2 ouvre cet écran sans liste (frmSupervisionBase.frm : la période, « Imprimer ») : la liste vient des critères (ChercherAsync).
    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct) => Task.FromResult(new LignesLues([], 0));

    public async Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        if (SupervisionBase.Periode(recherche, aujourdhui) is not { } p) return new LignesLues([], 0);
        var controles = await SupervisionBase.CalculerAsync((sql, prm) => LectureV2.LireAsync(baseGreffe, sql, ct, prm), p.Du, p.Au);
        return new LignesLues([.. controles.Take(plafond).Select(c => new LigneLue(c.Nom.TrimEnd(),
            FormeLigne.Joindre(c.Nature, c.Anomalies < 0 ? "information" : $"{c.Anomalies} trouvé{(c.Anomalies > 1 ? "s" : "")}"),
            SupervisionBase.Groupe(c), SupervisionBase.Etat(c), [])
            {
                Id = c.Numero.ToString(CultureInfo.InvariantCulture),
                Valeurs = [c.Numero.ToString(CultureInfo.InvariantCulture), c.Nature, c.Nom.TrimEnd(), SupervisionBase.Succes, c.Resultat, c.TexteSql],
            })], controles.Length);
    }
}

/// <summary>« Vérification de la base » (PROC_VERIFBASE) : « Imprimer » pose l'état des dix contrôles dans la file des éditions.</summary>
internal sealed class EcrivainSupervisionBase : IEcrivainEcran
{
    public string Procedure => "PROC_VERIFBASE";
    public string Ecran => "Vérification de la base";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    internal const string Imprimer = "Imprimer";

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (geste.Demande.Nom != Imprimer) return IssueGeste.Refuser($"Geste « {geste.Demande.Nom} » inconnu de la vérification de la base : RIG v2 n'a que « {Imprimer} ».");
        var valeurs = new RechercheEcran(null, geste.Demande.Valeurs);
        if (SupervisionBase.Periode(valeurs, geste.Maintenant) is not { } p)
            return IssueGeste.Refuser(new ChampEnErreur(SupervisionBase.CriterePeriode, SupervisionBase.PeriodeInvalide));
        var controles = await SupervisionBase.CalculerAsync((sql, prm) => geste.LireAsync(sql, ct, prm), p.Du, p.Au);
        var intitule = await EcrivainLettresChequesGroupees.IntituleGreffeAsync(geste, ct) ?? "";
        var titre = $"Supervision de la base de données du {intitule} le {geste.Maintenant.ToString("dd/MM/yyyy HH:mm:ss", CultureInfo.InvariantCulture)}";
        var anomalies = controles.Where(c => c.Anomalies > 0).Sum(c => c.Anomalies);
        var (idEdition, edition) = await EncaissementsExpresso.PoserEditionAsync(geste,
            new EditionsEtatsV2.Etat("VERIFBASE", titre, "Expresso_SupervisionBase.rpt", SupervisionBase.Requete(controles), controles.Length, anomalies), "", ct);
        var cle = idEdition.ToString(CultureInfo.InvariantCulture);
        var periode = $"du {p.Du.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)} au {p.Au.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}";
        var aVerifier = controles.Count(c => c.Anomalies > 0);
        return new IssueGeste.Fait($"Vérification de la base {periode} : {controles.Length} contrôles, {aVerifier} à vérifier ; l'état est placé dans la file des éditions.",
            [new TraceGeste("demande", $"la vérification de la base {periode}", cle, "a cree", null,
                new { Etat = "Expresso_SupervisionBase.rpt", Controles = controles.Select(c => new { c.Numero, c.Nom, c.Anomalies }) })], [cle]) { Editions = [edition] };
    }
}
