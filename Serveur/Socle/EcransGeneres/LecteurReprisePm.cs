using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Reprise d'une personne morale » (PROC_REPRIPM, processus REPRIPM de RIG v2) : les demandes de reprise d'un dossier personne morale,
/// à valider (qualifiées) d'abord, puis les reprises validées, la plus récente en tête. Mode d'emploi des lecteurs : LecteurEcran.cs.
/// Plan-0b5d53ce, lot 35 (07/12/2026). Le geste : EcrivainReprisePm.cs.
///
/// SOURCE (ancien RIG) : une demande REPRIPM (v2.DEMANDE, DMND_CODE_PROSS = 'REPRIPM') porte son dossier (DMND_ID_DSRCS, 3 238 sur 3 238 des
/// reprises validées depuis 2025) et son numéro de gestion (DMND_NUM_INDICATIF). REGLE D'ETAT (Demande.cs eEtatDemande) : Q, « qualifiée »,
/// est la reprise à valider (l'alerte 223 de RIG v2, « RBE reprise d'historique - REPRIPM à valider ») : elle est AFaire, et n'a aucune marche
/// faite ; V, « validée », est Validee, avec la marche « Dossier RCS » faite. Les autres états (T, X...) ne sont pas des lignes : une reprise
/// T n'est plus à valider (ULT_RBEHISTO.cs:55) et une X est supprimée.
///
/// RECHERCHE (IRechercheEcran) : « N° de la demande » (DMND_NUM_DEMANDE) et « Numéro de gestion du dossier RCS » (NumeroGestion, blancs
/// retirés), chacun seul ou ensemble ; sans critère, le texte cherche l'un ou l'autre.
///
/// UNE LIGNE = une demande : son nom est la dénomination de l'entreprise du dossier, à défaut le numéro de la demande. Cochée pour « Par lot »,
/// elle apporte le numéro de sa demande à la ligne du lot (LigneLue.Saisies, « Demande reçue › N° de la demande »).
/// GROUPE : « Reprises de personnes morales ».
/// </summary>
internal sealed class LecteurReprisePm : IRechercheEcran
{
    public string Procedure => "PROC_REPRIPM";

    internal const string Groupe = "Reprises de personnes morales";
    internal const string CritereDemande = "N° de la demande", CritereNumero = "Numéro de gestion du dossier RCS";

    /// <summary>Les états de demande de la liste : Q (à valider) et V (validée). Un filtre de recherche s'ajoute à la place de /*filtres*/.</summary>
    private const string Requete = """
        SELECT TOP (@plafond)
               d.DMND_ID_DMND, d.DMND_NUM_DEMANDE, d.DMND_ETAT_DEMANDE, d.DMND_DATE_CREATION, d.DMND_DATE_VALIDATION,
               s.NumeroGestion, s.DateRadiation, e.Denomination, COUNT(*) OVER () AS Total
        FROM v2.DEMANDE AS d
        LEFT JOIN rec.DossierRcs AS s ON s.Id = d.DMND_ID_DSRCS
        LEFT JOIN rec.Entreprise AS e ON e.Id = s.IdEntreprise
        WHERE d.DMND_CODE_PROSS = 'REPRIPM' AND d.DMND_ETAT_DEMANDE IN ('Q', 'V') /*filtres*/
        ORDER BY CASE WHEN d.DMND_ETAT_DEMANDE = 'Q' THEN 0 ELSE 1 END,
                 d.DMND_DATE_CREATION DESC, d.DMND_ID_DMND DESC
        """;

    public IReadOnlyCollection<string> Criteres { get; } = [CritereDemande, CritereNumero];

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => LectureEcran.LireAsync(baseGreffe, Requete.Replace("/*filtres*/", "", StringComparison.Ordinal), Ligne, ct,
            new SqlParameter("@plafond", plafond));

    public Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var demande = (recherche.Critere(CritereDemande) ?? "").Trim();
        var numero = CriteresConsultation.Numero(recherche.Critere(CritereNumero) ?? "");
        var parametres = new List<SqlParameter> { new("@plafond", plafond) };
        var filtres = "";
        if (demande.Length > 0)
        {
            filtres += " AND d.DMND_NUM_DEMANDE = @demande";
            parametres.Add(new SqlParameter("@demande", demande));
        }
        if (numero.Length > 0)
        {
            filtres += " AND s.NumeroGestion = @numero";
            parametres.Add(new SqlParameter("@numero", numero));
        }
        if (demande.Length == 0 && numero.Length == 0 && recherche.Texte is { Length: > 0 } texte)
        {
            var t = CriteresConsultation.Numero(texte);
            filtres += " AND (d.DMND_NUM_DEMANDE = @texte OR s.NumeroGestion = @texte)";
            parametres.Add(new SqlParameter("@texte", t));
        }
        return LectureEcran.LireAsync(baseGreffe, Requete.Replace("/*filtres*/", filtres, StringComparison.Ordinal), Ligne, ct, [.. parametres]);
    }

    private static LigneLue Ligne(SqlDataReader r)
    {
        var etatV2 = FormeLigne.Texte(r, "DMND_ETAT_DEMANDE");
        var validee = etatV2 == "V";
        var etat = validee ? "Validee" : "AFaire";
        var gestion = FormeLigne.NumeroGestion(FormeLigne.Texte(r, "NumeroGestion"));
        var radie = FormeLigne.DateDe(r, "DateRadiation");
        var numeroDemande = FormeLigne.Texte(r, "DMND_NUM_DEMANDE");
        var quand = validee
            ? $"validée le {FormeLigne.Date(FormeLigne.DateDe(r, "DMND_DATE_VALIDATION"))}"
            : $"à valider depuis le {FormeLigne.Date(FormeLigne.DateDe(r, "DMND_DATE_CREATION"))}";
        var precisions = FormeLigne.Joindre(
            gestion.Length > 0 ? $"Dossier {gestion}" : null,
            $"Demande {numeroDemande}",
            radie is { } d ? $"radié le {FormeLigne.Date(d)}" : null,
            quand);
        var nom = FormeLigne.Texte(r, "Denomination") is { Length: > 0 } denomination ? denomination : $"Demande {numeroDemande}";
        // Une reprise validée a son dossier fait (marche 1) ; une reprise à valider n'a encore aucune marche.
        // Cochée pour « Par lot », la ligne apporte le numéro de SA demande (LigneLue.Saisies, lot 19) : l'écrivain en prend le dossier. Sans lui,
        // la ligne du lot restait vide (l'écran ne reconnaît ni « D2600731 » ni « 2018 B 70006 », blancs compris, comme un numéro à reprendre).
        return new LigneLue(nom, precisions, Groupe, etat, validee ? [1] : [])
        {
            Id = FormeLigne.Texte(r, "DMND_ID_DMND"),
            Saisies = new Dictionary<string, string> { [GesteEcran.Cle(EcrivainReprisePm.SectionDemande, EcrivainReprisePm.ChampDemande)] = numeroDemande },
        };
    }
}

/// <summary>
/// Le COMPTE RÉEL de l'alerte 223 de RIG v2, « RBE reprise d'historique - REPRIPM à valider » (Metier/AlertesGreffe.cs, CatalogueAlertes.Types) :
/// le nombre de demandes REPRIPM à valider, état Q, c'est-à-dire la liste « À valider » de LecteurReprisePm. Valider une reprise (état V) la
/// sort de l'alerte. L'accueil lit ce compte au serveur (RoutesEcransGeneres.ReprisesAValider, Pont/CompteReprisesPm.cs) et l'affiche à la place de
/// la démonstration (CatalogueAlertes.NombreDemo) ; les autres alertes gardent la démonstration, leur branchement reste commun. Plan-0b5d53ce, lot 35 (08/12/2026).
/// </summary>
public static class AlerteReprisePm
{
    /// <summary>Le compte : les demandes REPRIPM à l'état Q, dans la base du greffe.</summary>
    public const string RequeteNombre = "SELECT COUNT(*) FROM v2.DEMANDE WHERE DMND_CODE_PROSS = 'REPRIPM' AND DMND_ETAT_DEMANDE = 'Q'";

    /// <summary>Le nombre de reprises à valider du greffe de <paramref name="cnx"/>.</summary>
    public static async Task<int> NombreAValiderAsync(SqlConnection cnx, CancellationToken ct)
    {
        await using var commande = new SqlCommand(RequeteNombre, cnx);
        return Convert.ToInt32(await commande.ExecuteScalarAsync(ct), System.Globalization.CultureInfo.InvariantCulture);
    }
}
