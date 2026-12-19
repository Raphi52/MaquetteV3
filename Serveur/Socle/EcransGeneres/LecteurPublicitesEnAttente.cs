using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Publicités en attente » (PROC_EPENATTENTE) : les evenements de procedure qu'un delibere a mis EN ATTENTE de publicite
/// (v2.EVENEMENT_PROCEDURE_EN_ATTENTE), a traiter. Mode d'emploi : LecteurEcran.cs ; le geste : EcrivainPublicitesEnAttente.cs. Lot 2 du
/// plan-72560f4a (« Finir la V3 pour couper la base V2 »), 19/12/2026.
///
/// SOURCE (ancien RIG, D:\RigApplication\Source) : RIG\DLL\Processus\PROC_RETAUD\Operation\OPE_LIST_EVE_PRO_EN_ATTENTE.cs, LoadDonneesRequete
/// (:400-720) -- la requete (:418-443) : AUDIENCE_CABINET JOIN APPEL_AFFAIRE JOIN INSTANCE JOIN TYPE_CLASSEMENT JOIN PROCEDURE_COLLECTIVE (une
/// publicite sans PC n'est pas listee), la publicite portee par l'appel DELIBERER ou PRONONCER d'une affaire de l'audience, NON TRAITEE
/// (EVNPA_DATE_TRAITEMENT is NULL). Colonnes reprises : n° de role, n° de PC, le code de l'evenement, sa date (l'audience de l'appel PRONONCER,
/// :436), la date PACT, la presence du texte de mention d'office, du texte BODACC et du journal JAL, le resultat de l'appel, et « evenement deja
/// cree » (EVNPA_ID_EVNPR_INST ou _PC non nul, :612-623). RIG v2 la montre pour UNE audience (PROC_EPENATTENTE.cs:24-29, l'audience de
/// PROC_LIVAUD) ; la V3 liste toutes les publicites non traitees, chacune sous l'audience de son delibere, et « Date de l'audience » (le jour de
/// l'audience du delibere ou du prononce) et « Chambre » ramenent la liste a une audience.
/// ORDRE : audience la plus recente d'abord ; dans une audience, prononce, numero d'appel, puis role (MultiRowComparer, :706).
/// REGLE D'ETAT : evenements a creer = « À publier » (AFaire), groupe « Publicités à traiter » ; evenements deja crees = « Événements créés »
/// (EnCours, une marche faite : la Publicité), groupe « Événements déjà créés ». Une publicite traitee sort de la liste.
/// LIGNE EN ROUGE (LigneLue.Erreur) : une publicite a creer dont l'appel prononcer n'a pas d'audience datee -- RIG v2 ne cree alors aucun
/// evenement (Traiter, EvenementProcedureEnAttente.cs:513-523) ; il fait choisir l'audience du prononce (colRechercherPrononce, :854-887),
/// ce que la V3 ne reprend pas : la ligne le dit, le geste la refuse.
/// NON LU : la decision numerisee absente de la GED (la ligne rouge de RIG v2 en mode numerisation, :670-683) et le nombre d'editions de la
/// ligne (UpdateButtonRowsEdition, :959-1039).
/// </summary>
internal sealed class LecteurPublicitesEnAttente : IRechercheEcran
{
    public string Procedure => "PROC_EPENATTENTE";

    /// <summary>Les groupes du descripteur (Surveiller.cs), au mot pres.</summary>
    internal const string GroupeATraiter = "Publicités à traiter", GroupeCrees = "Événements déjà créés";

    /// <summary>Les criteres du descripteur.</summary>
    internal const string CritereDate = "Date de l'audience", CritereChambre = "Chambre";

    public IReadOnlyCollection<string> Criteres { get; } = [CritereDate, CritereChambre];

    /// <summary>Le message d'une publicite a creer sans date d'evenement (voir l'en-tete, LIGNE EN ROUGE).</summary>
    internal const string SansPrononce = "L'appel du prononcé n'a pas d'audience datée : RIG v2 fait choisir l'audience du prononcé, ce que la V3 ne reprend pas. Rien ne sera créé pour cette publicité.";

    private static readonly string Requete = $$"""
        SELECT TOP (@plafond) p.EVNPA_ID_EVNPA AS Id, i.INSTN_NUM_ROLE AS Role, i.INSTN_NOM_COURANT AS NomCourant, pc.PRCLL_NUM_PC AS NumPc,
               p.EVNPA_CODE_EVE_PRO AS Code, ap.AUDNC_DATE AS DateEp, p.EVNPA_DATE_PACT AS DatePact,
               CONVERT(bit, CASE WHEN p.EVNPA_TEXTE_MOF IS NULL THEN 0 ELSE 1 END) AS Mof,
               CONVERT(bit, CASE WHEN p.EVNPA_TEXTE_BODACC IS NULL THEN 0 ELSE 1 END) AS Bodacc, p.EVNPA_NOM_JAL AS Jal,
               CONVERT(bit, CASE WHEN p.EVNPA_ID_EVNPR_INST IS NULL AND p.EVNPA_ID_EVNPR_PC IS NULL THEN 0 ELSE 1 END) AS Cree,
               ad.APPAF_CODE_PLUMITIF AS Resultat, {{AudiencesV2.Libelle}} AS Audience,
               COUNT(*) OVER () AS Total
        FROM v2.EVENEMENT_PROCEDURE_EN_ATTENTE AS p
        JOIN v2.APPEL_AFFAIRE AS ad ON ad.APPAF_ID_APPAF = p.EVNPA_ID_APPAF_DELIBERER
        JOIN v2.INSTANCE AS i ON i.INSTN_ID_INSTN = ad.APPAF_ID_INSTN
        JOIN v2.PROCEDURE_COLLECTIVE AS pc ON pc.PRCLL_ID_PRCLL = i.INSTN_ID_PRCLL
        JOIN v2.AUDIENCE_CABINET AS a ON a.AUDNC_ID_ADNC = ad.APPAF_ID_ADNC
        LEFT JOIN v2.TYPE_CLASSEMENT AS tc ON tc.R_TYPECLASSE_VALEUR = ad.APPAF_TYPE_CLASSEMENT
        LEFT JOIN v2.APPEL_AFFAIRE AS apr ON apr.APPAF_ID_APPAF = p.EVNPA_ID_APPAF_PRONONCER
        LEFT JOIN v2.AUDIENCE_CABINET AS ap ON ap.AUDNC_ID_ADNC = apr.APPAF_ID_ADNC
        {{AudiencesV2.Jointures}}
        WHERE p.EVNPA_DATE_TRAITEMENT IS NULL /*filtre*/
        ORDER BY a.AUDNC_DATE DESC, a.AUDNC_ID_ADNC, ISNULL(tc.R_TYPECLASSE_PRONONCE, 0), ad.APPAF_NUM_APPEL, i.INSTN_NUM_ROLE, p.EVNPA_ID_EVNPA
        """;

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => ChercherAsync(baseGreffe, new RechercheEcran(null, new Dictionary<string, string>()), aujourdhui, plafond, ct);

    public async Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var parametres = new List<SqlParameter> { new("@plafond", plafond) };
        var filtre = "";
        // Le jour de l'audience : celle du delibere ou celle du prononce (la publicite est montree aux deux audiences par RIG v2, :442-443).
        if (AudiencesV2.Date(recherche.Critere(CritereDate)) is { } jour)
        {
            filtre += " AND ((a.AUDNC_DATE >= @du AND a.AUDNC_DATE < @au) OR (ap.AUDNC_DATE >= @du AND ap.AUDNC_DATE < @au))";
            parametres.Add(new SqlParameter("@du", jour.Date));
            parametres.Add(new SqlParameter("@au", jour.Date.AddDays(1)));
        }
        if (recherche.Critere(CritereChambre) is { Length: > 0 } chambre)
        {
            filtre += " AND (a.AUDNC_CHAMBRE = @chambre OR a.AUDNC_SECTION = @chambre OR ch.R_CHAMBRE_LIBELLE_ECRAN LIKE @chambreLike OR se.R_SECTION_LIBELLE_ECRAN LIKE @chambreLike)";
            parametres.Add(new SqlParameter("@chambre", chambre));
            parametres.Add(new SqlParameter("@chambreLike", FormeLigne.Contient(chambre)));
        }
        if (!string.IsNullOrWhiteSpace(recherche.Texte))
        {
            filtre += " AND (REPLACE(i.INSTN_NUM_ROLE, ' ', '') LIKE @role OR pc.PRCLL_NUM_PC LIKE @texte OR i.INSTN_NOM_COURANT LIKE @texte)";
            parametres.Add(new SqlParameter("@role", FormeLigne.Contient(recherche.Texte.Replace(" ", "", StringComparison.Ordinal))));
            parametres.Add(new SqlParameter("@texte", FormeLigne.Contient(recherche.Texte)));
        }
        return await LectureEcran.LireAsync(baseGreffe, Requete.Replace("/*filtre*/", filtre), Ligne, ct, [.. parametres]);
    }

    private static LigneLue Ligne(SqlDataReader r)
    {
        var role = FormeLigne.Texte(r, "Role");
        var cree = r["Cree"] is true;
        var dateEp = FormeLigne.DateDe(r, "DateEp");
        var precisions = FormeLigne.Joindre(
            role.Length > 0 ? $"Rôle {role}" : null,
            FormeLigne.Texte(r, "NumPc") is { Length: > 0 } pc ? $"PC {pc}" : null,
            $"événement {FormeLigne.Texte(r, "Code").Trim()}" + (dateEp is null ? "" : $" du {FormeLigne.Date(dateEp)}"),
            FormeLigne.DateDe(r, "DatePact") is { } pact ? $"PACT {FormeLigne.Date(pact)}" : null,
            r["Mof"] is true ? "mention d'office" : null,
            r["Bodacc"] is true ? "BODACC" : null,
            FormeLigne.Texte(r, "Jal") is { Length: > 0 } jal ? $"JAL {jal.Trim()}" : null,
            cree ? "événements créés" : null,
            FormeLigne.Texte(r, "Audience"));
        var nom = FormeLigne.Texte(r, "NomCourant") is { Length: > 0 } nc ? nc : $"Instance n° {role}";
        return new LigneLue(nom, precisions, cree ? GroupeCrees : GroupeATraiter, cree ? "EnCours" : "AFaire", cree ? [0] : [])
        {
            Id = Convert.ToString(r["Id"], CultureInfo.InvariantCulture),
            Erreur = !cree && dateEp is null ? SansPrononce : null,
        };
    }
}
