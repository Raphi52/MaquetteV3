using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Échéances des procédures collectives » (PROC_SURVPC ; SURVPC de RIG v2, « Surveillance des procédures collectives », lot 32 du plan-30d57fd7, 02/01/2027) : ce qui est attendu entre deux
/// dates et n'est pas encore survenu. En lecture ; « Éditer la liste » : EcrivainSurveillancePc.cs.
///
/// SOURCE : le processus VB6 SURVPC (modèle 1603), ses scripts (ADAPTATEUR_ULT) et les classes ULT_STHEVENON_JUD\{ULT_SFP_CHRG,ULT_SEP_CHRG,ULT_SEPD_CHRG}.cls. Ses trois listes :
///   - « Fin de période d'observation » (opérations 9334, 9337, affichage 9331) : les procédures du greffe (PRCLL_EXTERIEUR = 0) dont un 1RJFINPO non survenu a sa date fixe ou maximale dans la
///     période, une ligne par procédure, et au choix celles d'un mandataire EN MISSION (GERER_PC : fonction, abrégé, GRRPC_FIN_MISSION = 0 : ULT_SFP_CHRG.cls:187 et 195 ; le seul comptage et l'état imprimé de RIG v2
///     oublient ce dernier filtre et rendent plus de procédures que l'écran : ici le document est la liste affichée). La date est la plus grande de tous ses 1RJFINPO
///     (COALESCE de la date, la date fixe, la minimale, la maximale) ; l'instance, la dernière enrôlée dont le rôle porte un « F », avec sa dernière audience ;
///   - « Evènement pour édition liste » (9363, 9364, 9362) : les évènements d'un code, ni survenus ni expirés, dont une des trois dates est dans la période, portés par une procédure, une mesure, ou
///     une instance qui n'est pas celle d'une prévention ;
///   - « Tous les évènements par date » (10183, 10181, 10182) : les mêmes de tous les codes, sans les procédures clôturées (la case « non clôturées » de RIG v2, cochée au départ).
/// Sans date de fin, le jour de début seul ; une date de fin sans date de début, ou avant elle, est refusée : aucune ligne.
/// EN PLUS : une période vide prend les trente jours à venir ; toutes les lignes (RIG v2 en affiche 50) ; l'organe filtre aussi les deux autres listes, sur les procédures.
/// SES TROIS AUTRES CHOIX SONT AILLEURS : « Evènement pour MAJ » à la procédure (Procédures collectives), « Bodacc » et « Journal d'annonce » aux écrans des annonces.
/// </summary>
internal sealed class LecteurSurveillancePc : IRechercheEcran
{
    public string Procedure => "PROC_SURVPC";

    internal const string CritereEvenement = "Évènement attendu", CritereAutre = "Autre évènement (code ou libellé)", CriterePeriode = "Période (trente jours par défaut)",
                          CritereFonction = "Mandataire désigné comme", CritereMandataire = "Mandataire (abrégé ou nom)", CritereCloturees = "Procédures clôturées aussi";
    internal const string FinPeriode = "Fin de période d'observation", Tous = "Tous les évènements";
    private const string CodeFinPeriode = "1RJFINPO";

    /// <summary>Les évènements les plus attendus (RIG_DEV, 02/01/2027 : 4CLO, 1RJFINPO, 1RJFINPLAN, 1RJSUPPRCS, INJLIMITE, IPOPOS, 4SIGJGT font 9 échéances à venir sur 10) ; les autres, par leur code ou leur libellé.</summary>
    internal static readonly IReadOnlyDictionary<string, string> Courants = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["Examen de la clôture"] = "4CLO", ["Fin de plan"] = "1RJFINPLAN", ["Suppression de la mention du plan"] = "1RJSUPPRCS", ["Date limite après une injonction"] = "INJLIMITE",
        ["Opposition à une injonction de payer"] = "IPOPOS", ["Retour de la signification du jugement"] = "4SIGJGT",
    };

    /// <summary>Les fonctions de la liste de RIG v2 et leurs codes ; la dernière en prend quatre (« RDC-MDJ-LIQ »).</summary>
    internal static readonly IReadOnlyDictionary<string, string[]> Fonctions = new Dictionary<string, string[]>(StringComparer.Ordinal)
    {
        ["Administrateur judiciaire"] = ["ADJ"], ["Commissaire à l'exécution du plan"] = ["CEP"], ["Mandataire judiciaire"] = ["MDJ"], ["Représentant des créanciers"] = ["RDC"],
        ["Liquidateur"] = ["LIQ"], ["Liquidateur judiciaire"] = ["LQJ"], ["Représentant, mandataire ou liquidateur"] = ["RDC", "MDJ", "LIQ", "LQJ"],
    };

    internal const string GroupeProcedures = "Procédures collectives", GroupeInstances = "Instances", GroupeMesures = "Mesures";

    public IReadOnlyCollection<string> Criteres { get; } = [CritereEvenement, CritereAutre, CriterePeriode, CritereFonction, CritereMandataire, CritereCloturees];

    private const string DansLaPeriode = "BETWEEN @du AND @au";

    // La dernière instance enrôlée de la procédure dont le rôle porte un « F », et sa dernière audience (9331).
    private const string DerniereInstance = """
        OUTER APPLY (SELECT TOP (1) i.Id, i.NumeroRole FROM pcol.Instance AS i WHERE i.IdProcedure = l.IdProcedure AND i.NumeroRole LIKE N'%F%' ORDER BY i.DateEnrolement DESC, i.Id DESC) AS d
        OUTER APPLY (SELECT MAX(a.DateAudience) AS Le FROM pcol.AppelAffaire AS ap JOIN pcol.Audience AS a ON a.Id = ap.IdAudience WHERE ap.IdInstance = d.Id) AS au
        """;

    private const string LignesFinPeriode = $"""
        SELECT N'P' + CONVERT(nvarchar(12), p.Id) AS Cle, N'{GroupeProcedures}' AS Groupe, p.NumeroProcedure AS Numero, p.NomAffaire AS Nom, N'{CodeFinPeriode}' AS Code,
               (SELECT MAX(COALESCE(e.DateEvenement, e.DateFixe, e.DateMinimale, e.DateMaximale)) FROM pcol.Evenement AS e WHERE e.IdProcedure = p.Id AND e.TypeEvenement = N'{CodeFinPeriode}') AS Echeance,
               p.Id AS IdProcedure
        FROM pcol.ProcedureCollective AS p
        WHERE p.EstExterieure = 0 AND EXISTS (SELECT 1 FROM pcol.Evenement AS e WHERE e.IdProcedure = p.Id AND e.TypeEvenement = N'{CodeFinPeriode}' AND e.EstSurvenu = 0
                                              AND (e.DateFixe {DansLaPeriode} OR e.DateMaximale {DansLaPeriode}))
        """;

    private const string LignesEvenements = $"""
        SELECT N'E' + CONVERT(nvarchar(12), e.Id) AS Cle, CASE WHEN e.IdProcedure IS NOT NULL THEN N'{GroupeProcedures}' WHEN e.IdMesure IS NOT NULL THEN N'{GroupeMesures}' ELSE N'{GroupeInstances}' END AS Groupe,
               COALESCE(p.NumeroProcedure, m.NumeroMesure, i.NumeroRole) AS Numero, COALESCE(p.NomAffaire, i.NomCourant) AS Nom, e.TypeEvenement AS Code,
               COALESCE(e.DateFixe, e.DateMaximale, e.DateMinimale) AS Echeance, e.IdProcedure
        FROM pcol.Evenement AS e LEFT JOIN pcol.ProcedureCollective AS p ON p.Id = e.IdProcedure LEFT JOIN pcol.Mesure AS m ON m.Id = e.IdMesure
             LEFT JOIN pcol.Instance AS i ON i.Id = COALESCE(e.IdInstance, m.IdInstance)
        WHERE e.EstSurvenu = 0 AND e.EstDelaiExpire = 0 AND (e.IdProcedure IS NOT NULL OR e.IdMesure IS NOT NULL OR (e.IdInstance IS NOT NULL AND i.IdPrevention IS NULL))
              AND (e.DateFixe {DansLaPeriode} OR e.DateMaximale {DansLaPeriode} OR e.DateMinimale {DansLaPeriode})
        """;

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => ChercherAsync(baseGreffe, new RechercheEcran(null, new Dictionary<string, string>()), aujourdhui, plafond, ct);

    public async Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var (sql, parametres, refus) = Requete(c => recherche.Critere(c), recherche.Texte, aujourdhui, plafond);
        return refus is not null ? new LignesLues([], 0) : await LectureEcran.LireAsync(baseGreffe, sql, Ligne, ct, parametres);
    }

    /// <summary>La période saisie : « début|fin » ; vide, les trente jours à venir. Les deux refus de RIG v2.</summary>
    internal static (DateTime Du, DateTime Au, string? Refus) Periode(string? saisie, DateTime aujourdhui)
    {
        var bornes = (saisie ?? "").Split('|');
        var (duTexte, auTexte) = (bornes[0].Trim(), bornes.Length > 1 ? bornes[1].Trim() : "");
        if (duTexte.Length == 0 && auTexte.Length == 0) return (aujourdhui.Date, aujourdhui.Date.AddDays(30), null);
        var (du, au) = (CriteresConsultation.Date(duTexte), CriteresConsultation.Date(auTexte));
        if (duTexte.Length > 0 && du is null || auTexte.Length > 0 && au is null) return (aujourdhui, aujourdhui, "Cette date n'est pas valide.");
        if (du is not { } debut) return (aujourdhui, aujourdhui, "Saisissez la date de début avec la date de fin.");
        return au < debut ? (debut, debut, "La date de fin est avant la date de début.") : (debut, au ?? debut, null);
    }

    /// <summary>La requête de la liste pour ces critères, la même à l'écran et dans le document édité.</summary>
    internal static (string Sql, SqlParameter[] Parametres, string? Refus) Requete(Func<string, string?> critere, string? texte, DateTime aujourdhui, int plafond)
    {
        var (du, au, refus) = Periode(critere(CriterePeriode), aujourdhui);
        if (refus is not null) return ("", [], refus);
        var (choix, autre) = (critere(CritereEvenement)?.Trim() ?? "", critere(CritereAutre)?.Trim() ?? "");
        var finPeriode = autre.Length == 0 && choix is "" or FinPeriode;
        var filtres = new FiltresRecherche();
        if (autre.Length > 0)
            filtres.Ajouter("l.Code = @autre OR l.Code IN (SELECT t.Code FROM pcol.TypeEvenement AS t WHERE t.Libelle LIKE @autreLibelle)", ("@autre", autre), ("@autreLibelle", FormeLigne.Contient(autre)));
        else if (!finPeriode && choix != Tous)
            filtres.Ajouter("l.Code = @code", ("@code", Courants.GetValueOrDefault(choix, choix)));
        else if (!finPeriode && CriteresConsultation.OuiNon(critere(CritereCloturees)) != true)
            filtres.Ajouter("l.IdProcedure IS NULL OR EXISTS (SELECT 1 FROM pcol.ProcedureCollective AS p WHERE p.Id = l.IdProcedure AND p.MotifCloture IS NULL)");

        var (fonction, mandataire) = (critere(CritereFonction)?.Trim() ?? "", critere(CritereMandataire)?.Trim() ?? "");
        if (fonction.Length > 0 || mandataire.Length > 0)
        {
            var codes = Fonctions.GetValueOrDefault(fonction, fonction.Length == 0 ? [] : [fonction]);
            var conditions = "";
            var valeurs = new List<(string, object?)>();
            if (codes.Length > 0)
            {
                conditions += $" AND o.FonctionOrgane IN ({string.Join(", ", codes.Select((_, k) => $"@fonction{k}"))})";
                valeurs.AddRange(codes.Select((c, k) => ($"@fonction{k}", (object?)c)));
            }
            if (mandataire.Length > 0)
            {
                conditions += " AND EXISTS (SELECT 1 FROM pcol.MandataireNomme AS n WHERE n.Id = o.IdMandataireJudiciaire AND (n.Abrege = @mandataire OR n.Denomination LIKE @nomMandataire))";
                valeurs.AddRange([("@mandataire", mandataire), ("@nomMandataire", FormeLigne.Contient(mandataire))]);
            }
            filtres.Ajouter($"EXISTS (SELECT 1 FROM pcol.MandataireDesigne AS o WHERE o.IdProcedure = l.IdProcedure AND o.EstMissionTerminee = 0{conditions})", [.. valeurs]);
        }
        if (!string.IsNullOrWhiteSpace(texte)) filtres.Ajouter("l.Numero LIKE @texte OR l.Nom LIKE @texte", ("@texte", FormeLigne.Contient(texte)));

        var sql = $"""
            SELECT TOP (@plafond) l.Cle, l.Groupe, l.Numero, l.Nom, l.Code, l.Echeance, ISNULL(t.Libelle, l.Code) AS Evenement, d.NumeroRole AS Instance, au.Le AS Audience, COUNT(*) OVER () AS Total
            FROM ({(finPeriode ? LignesFinPeriode : LignesEvenements)}) AS l LEFT JOIN pcol.TypeEvenement AS t ON t.Code = l.Code
            {DerniereInstance}
            WHERE 1 = 1{filtres.EnSuite}
            ORDER BY l.Echeance, l.Numero, l.Cle
            """;
        return (sql, filtres.Parametres([new SqlParameter("@plafond", plafond), new SqlParameter("@du", du), new SqlParameter("@au", au)]), null);
    }

    /// <summary>Les colonnes du descripteur, dans son ordre : numéro, affaire, évènement, échéance, dernière instance, sa dernière audience.</summary>
    internal static string[] Cellules(SqlDataReader r, Func<DateTime?, string> date)
        => [FormeLigne.Texte(r, "Numero"), FormeLigne.Texte(r, "Nom"), FormeLigne.Texte(r, "Evenement"), date(FormeLigne.DateDe(r, "Echeance")), FormeLigne.Texte(r, "Instance"), date(FormeLigne.DateDe(r, "Audience"))];

    private static LigneLue Ligne(SqlDataReader r)
    {
        var (numero, nom) = (FormeLigne.Texte(r, "Numero"), FormeLigne.Texte(r, "Nom"));
        return new LigneLue(nom.Length > 0 ? nom : numero, FormeLigne.Joindre(numero, FormeLigne.Texte(r, "Evenement")), FormeLigne.Texte(r, "Groupe"), "AFaire", [])
        { Id = FormeLigne.Texte(r, "Cle"), Valeurs = Cellules(r, FormeLigne.DateFiche) };
    }
}
