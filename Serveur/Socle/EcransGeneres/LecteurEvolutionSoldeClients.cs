using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

// ============================================================
// L'EVOLUTION DU CA DES CLIENTS (PROC_CLIEVOLSOLDE, lot 21 « Expresso 2/6 », 04/12/2026). Menu VB6 : CLIEVOLSOLDEW (comptes WEB) et l'écran de
// frmClientEvolSolde.frm (« Evolution du CA des clients »). SOURCE FAISANT FOI : cmdImprimer_Click (:171-249) : le chiffre TTC des articles de
// chaque client, par année et par mois (SUM(ARTUT_MONTANT_TTC) GROUP BY client, année, mois, :192-206), sur la période du 1er jour du mois de
// début au dernier jour du mois de fin (:197, :200-203). Trois populations :
//   - comptes standard : CLIEN_IS_COMPTE_PC = 0 ET ARTUT_CODE_ARTICLE <> 'WEB' (:195-196) ;
//   - comptes PC : CLIEN_IS_COMPTE_PC = 1 (:198-199) ;
//   - comptes WEB : ARTUT_CODE_ARTICLE = 'WEB' (:200-201), sans filtre sur le client.
// QUIRK VB6 CONSERVEE (nommée) : « ARTUT_CODE_ARTICLE <> 'WEB' » est faux pour un article SANS code (NULL) : un article sans code n'entre
// dans aucune population standard. La V3 le fait de même, comme RIG v2.
// La fenêtre cache les options PC et WEB (Visible = 0, :40, :50, :60) : RIG v2 atteint WEB par sa clé de menu (CLIEVOLSOLDEW, optWeb = True,
// :1006-1010). La V3 garde les trois populations.
// ETAT : la liste ne se calcule qu'à la recherche (rien à l'ouverture). Visualiser pose l'état dans la file des éditions (EcrivainEvolutionSolde).
// AJOUT V3 (non VB6) : la recherche par texte filtre l'affichage sur l'abrégé du client.
// ============================================================

/// <summary>Les critères de l'évolution : la période en mois entiers, et la population (VB6 : optStd, optPC, optWEB).</summary>
internal sealed record CriteresEvolution(DateTime Debut, DateTime Fin, string Population)
{
    internal const string Periode = "Période", PopulationLibelle = "Population";
    internal const string Standard = "Comptes standard", Pc = "Comptes PC", Web = "Comptes WEB";

    /// <summary>Le message de la fenêtre VB6 : la comparaison se fait entre le 1er du mois de début et la fin (:174).</summary>
    internal const string PeriodeInverse = "La date de fin ne peut pas être inférieure à la date de début.";

    /// <summary>Les bornes : le 1er jour du mois de début, le dernier jour du mois de fin à 23:59:59 (:197, :200-203).</summary>
    internal DateTime DebutMois => new(Debut.Year, Debut.Month, 1);
    internal DateTime FinMois => new DateTime(Fin.Year, Fin.Month, 1).AddMonths(1).AddSeconds(-1);

    /// <summary>Le titre de l'état, comme la fenêtre le nomme (:221-230).</summary>
    internal string Titre => (Population switch
    {
        Standard => "Evolution du CA des clients en compte",
        Web => "Evolution du CA des comptes WEB",
        _ => "Evolution du CA des comptes PC",
    }) + " du " + DebutMois.ToString("dd MMMM yyyy", CultureInfo.GetCultureInfo("fr-FR")) + " au "
       + new DateTime(Fin.Year, Fin.Month, 1).AddMonths(1).AddDays(-1).ToString("dd MMMM yyyy", CultureInfo.GetCultureInfo("fr-FR"));

    /// <summary>Les critères lus par une valeur par libellé ; défaut VB6 : le 1er janvier de l'année jusqu'au dernier jour du mois en cours
    /// (Form_Load :326-327), population standard (optStd, :39). Null + motif si la période ne se lit pas ou finit avant son début.</summary>
    internal static (CriteresEvolution? Criteres, string? Motif, string? Champ) Lire(Func<string, string?> valeur, DateTime aujourdhui)
    {
        var debut = new DateTime(aujourdhui.Year, 1, 1);
        var fin = new DateTime(aujourdhui.Year, aujourdhui.Month, 1).AddMonths(1).AddDays(-1);
        var periode = (valeur(Periode) ?? "").Split('|');
        if (periode.Length == 2 && periode[0].Trim().Length > 0)
        {
            if (CriteresConsultation.Date(periode[0]) is not { } d) return (null, "La date de début n'est pas une date.", Periode);
            debut = d;
        }
        if (periode.Length == 2 && periode[1].Trim().Length > 0)
        {
            if (CriteresConsultation.Date(periode[1]) is not { } f) return (null, "La date de fin n'est pas une date.", Periode);
            fin = f;
        }
        var criteres = new CriteresEvolution(debut, fin, valeur(PopulationLibelle) is Standard or Pc or Web ? valeur(PopulationLibelle)! : Standard);
        if (new DateTime(criteres.Fin.Year, criteres.Fin.Month, 1) < criteres.DebutMois) return (null, PeriodeInverse, Periode);
        return (criteres, null, null);
    }

    /// <summary>Une date écrite en dur pour la requête (le SQL des lignes n'a pas de paramètre : l'état relit la même).</summary>
    internal static string Lit(DateTime d) => $"CONVERT(DATETIME, '{d:yyyy-MM-dd'T'HH:mm:ss}', 126)";
}

/// <summary>La requête de l'évolution : une ligne par client, par année et par mois ; lue par le lecteur et reprise par l'état.</summary>
internal static class EvolutionSoldeClients
{
    /// <summary>Les lignes (sans tri ni plafond), les dates en dur.</summary>
    internal static string Interne(CriteresEvolution c)
    {
        var d0 = CriteresEvolution.Lit(c.DebutMois);
        var f1 = CriteresEvolution.Lit(c.FinMois);
        var population = c.Population switch
        {
            CriteresEvolution.Standard => "c.EstComptePc = 0 AND a.ARTUT_CODE_ARTICLE <> 'WEB'",
            CriteresEvolution.Pc => "c.EstComptePc = 1",
            _ => "a.ARTUT_CODE_ARTICLE = 'WEB'",
        };
        return $"""
            SELECT q.Id, q.Abrege, q.Nom, q.Prenom, q.Civilite, q.Annee, q.Mois, q.Montant
            FROM (
                SELECT c.Id, UPPER(c.Abrege) AS Abrege, c.Nom, c.Prenom, c.Civilite,
                       YEAR(a.ARTUT_DATE_CREATION) AS Annee, MONTH(a.ARTUT_DATE_CREATION) AS Mois, SUM(a.ARTUT_MONTANT_TTC) AS Montant
                FROM rec.Client AS c
                INNER JOIN v2.ARTICLE_UTILISE AS a ON a.ARTUT_ID_CLIEN = c.Id
                WHERE {population} AND a.ARTUT_DATE_CREATION >= {d0} AND a.ARTUT_DATE_CREATION <= {f1}
                GROUP BY c.Id, c.Abrege, c.Nom, c.Prenom, c.Civilite, YEAR(a.ARTUT_DATE_CREATION), MONTH(a.ARTUT_DATE_CREATION)
            ) AS q
            """;
    }

    /// <summary>La liste plafonnée, numérotée, filtrée par texte (l'abrégé), dans l'ordre de la fenêtre : année, mois, abrégé.</summary>
    internal static string Liste(CriteresEvolution c, bool avecTexte) => $"""
        SELECT TOP (@plafond) r.*, COUNT(*) OVER () AS Total
        FROM ({Interne(c)}) AS r
        WHERE {(avecTexte ? "(@texte IS NULL OR r.Abrege LIKE @texte)" : "1 = 1")}
        ORDER BY r.Annee, r.Mois, r.Abrege, r.Id
        """;

    /// <summary>La requête que l'état relit (REQUETE) : les lignes retenues (<paramref name="filtre"/>), sans plafond, dans l'ordre de la fenêtre.</summary>
    internal static string Etat(CriteresEvolution c, string filtre) => $"SELECT q.* FROM ({Interne(c)}) AS q WHERE {filtre} ORDER BY q.Annee, q.Mois, q.Abrege, q.Id";

    /// <summary>Les lignes que « Visualiser » pose : celles qui sont à l'écran (identifiant du client, FormeEtat.tsx), toutes sans identifiant.</summary>
    internal static string Retenues(IReadOnlyCollection<int> ids) => ids.Count > 0 ? $"q.Id IN ({string.Join(",", ids)})" : "1 = 1";
}

/// <summary>Le lecteur de l'évolution du CA (PROC_CLIEVOLSOLDE) : rien à l'ouverture, la liste à la recherche avec ses critères.</summary>
internal sealed class LecteurEvolutionSoldeClients : IRechercheEcran
{
    public string Procedure => "PROC_CLIEVOLSOLDE";

    /// <summary>Les critères du descripteur (Pont/EcransGeneres/ExpressoClients.cs).</summary>
    public IReadOnlyCollection<string> Criteres { get; } = [CriteresEvolution.Periode, CriteresEvolution.PopulationLibelle];

    /// <summary>Rien n'est calculé avant la recherche (« Imprimer » fait le calcul, :171).</summary>
    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => Task.FromResult(new LignesLues([], 0));

    public async Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var (criteres, _, _) = CriteresEvolution.Lire(recherche.Critere, aujourdhui);
        if (criteres is null) return new LignesLues([], 0);
        var texte = string.IsNullOrWhiteSpace(recherche.Texte) ? null : FormeLigne.Contient(recherche.Texte);
        return await LectureEcran.LireAsync(baseGreffe, EvolutionSoldeClients.Liste(criteres, texte is not null), Ligne(criteres), ct,
            new SqlParameter("@plafond", plafond), new SqlParameter("@texte", (object?)texte ?? DBNull.Value));
    }

    /// <summary>Une ligne : le client, son année et son mois, le montant TTC de ses articles ce mois-là.</summary>
    internal static Func<SqlDataReader, LigneLue> Ligne(CriteresEvolution c) => r =>
    {
        var abrege = FormeLigne.Texte(r, "Abrege");
        var mois = $"{CriteresConsultation.EntierDe(r, "Mois"):00}/{CriteresConsultation.EntierDe(r, "Annee")}";
        var montant = CriteresConsultation.Decimal(r, "Montant") ?? 0m;
        var nom = LecteurEtiquettesClients.Nom(FormeLigne.Texte(r, "Civilite"), FormeLigne.Texte(r, "Nom"), FormeLigne.Texte(r, "Prenom"));
        return new LigneLue(nom.Length > 0 ? nom : abrege, FormeLigne.Joindre($"abrégé {abrege}", $"mois {mois}", $"TTC {CriteresConsultation.Euros(montant)}"),
            c.Population, "Validee", [])
        {
            Id = FormeLigne.Texte(r, "Id"),
            Valeurs = [abrege, mois, montant.ToString("0.00", CultureInfo.InvariantCulture)],
        };
    };
}
