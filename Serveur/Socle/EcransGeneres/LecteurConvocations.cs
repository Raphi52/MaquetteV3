using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Convocations » (PROC_GCONV) : les instances d'un CABINET convoquees par lettre recommandee (LRAR), et ou en est leur citation
/// par huissier. Mode d'emploi : LecteurEcran.cs. Plan « RIG v3 100 % fonctionnel », lot 7, 26/11/2026.
///
/// SOURCE (ancien RIG) : Source\RIG\DLL\Processus\PROC_GCONV\PROC_GCONV\ETP_CITATIONS\OPE_CITATIONS.cs (proc_gconv.md, le Detail
/// OPE fait foi).
///   - LE CABINET : la recherche s'ouvre en type CABINET, un seul a la fois (OPE_CITATIONS.cs:157-162), fenetre [maintenant -
///     INTERV_AUD_DATE_MIN_PREAUD ; maintenant + INTERV_AUD_DATE_MAX_PREAUD], 3 et 3 par defaut (:164-167 ; PARAMETRAGE repris dans
///     soc.Reglage, AudiencesV2.cs) : sans recherche, les cabinets de cette fenetre ; « Date de l'audience » choisit un jour ;
///   - LES INSTANCES (la requete de ChangementMetierBase, :46-67, GROUP BY de tous ses champs) : les appels d'affaire du cabinet,
///     leur instance, un evenement de procedure de l'instance et SA demande d'edition LRAR (la premiere dont la source est
///     l'evenement, DMNED_CODE_ENTITE_SOURCE = 'EVT_PROC'), la LRAR (LRAR_INFOS), la relance RCS de l'instance (RELANCE_RCS,
///     RLCRC_ID_INSTN) et sa diligence (DILIGENCE_RCS) ; l'exercice de la diligence et le dossier de son action en plus (LEFT JOIN).
///     ACTION_RCS et DOSSIER_RCS sont repris en fiches (rcs.Action, rcs.Dossier : Serveur/Recopie/FichesV3.cs) ;
///   - LA CITATION (:83-89) : le premier evenement de l'instance au code SURV_CEP_CITATION_HUISS (« CITATION » par defaut,
///     Surveillances.cs:423-425), la signification au code SURV_CEP_SIGNIFICATION (« SSIGNI », :441-443), son texte ;
///   - REGLE D'ETAT (les noeuds de l'arbre, :91-95) : LRAR « RECEPTION » ou « NPAI » = grisee, non cochee -> « Reçue ou NPAI »
///     (Rejetee) ; sinon une citation existe -> « Citée » (Validee) ; sinon la LRAR porte une solution de citation
///     (LRARI_SLN_CITATION) -> cochee d'office, « À citer » (AFaire) ; sinon -> « Sans retour » (EnCours : pas de retour de LRAR).
///   - LE RETRAIT DU ROLE (tag 2026.6.6, #917 et #2316 ; NodeInstance._GetRetraitDuRole, TreeViewAudience.MasquerRetireesDuRole ; lot 24 du
///     plan-30d57fd7) : les decisions de l'instance au type que la diligence designe (RetraitRoleOrdonnanceNpai, RetraitRoleOrdonnanceDepot).
///     L'instance retiree est masquee ; le critere « Montrer les affaires retirées du rôle » la montre, avec la decision et sa date.
///   ORDRE : cabinet (date, heure), numero de role, date de la LRAR.
///
/// LE GESTE : « Citer par huissier » (l'evenement CITATION, ses editions dans la file, sa facture et l'edition de la facture : lot 16
/// du plan-0b5d53ce), EcrivainConvocations.cs. LA FICHE de la ligne depliee : FichesAudienceV2.cs.
/// </summary>
internal sealed class LecteurConvocations : IRechercheEcran, IFicheEcran
{
    public string Procedure => "PROC_GCONV";

    /// <summary>La fiche de l'instance depliee (FichesAudienceV2.cs : ses sections, ses sources V2, ce qu'elle ne lit pas).</summary>
    public async Task<FicheEcran?> LireFicheAsync(SqlConnection baseGreffe, string id, DateTime maintenant, CancellationToken ct)
        => await FichesAudienceV2.ConvocationAsync(baseGreffe, Procedure, id, (await CodesAsync(baseGreffe, ct)).Citation, ct);

    /// <summary>Les groupes du descripteur (Surveiller.cs), au mot pres.</summary>
    internal const string ACiter = "Citations à envoyer", Citees = "Citées", SansRetour = "LRAR sans retour", RecuesNpai = "Reçues ou NPAI";

    internal const string CritereDate = "Date de l'audience", CritereRetirees = "Montrer les affaires retirées du rôle";

    public IReadOnlyCollection<string> Criteres { get; } = [CritereDate, CritereRetirees];

    // Une sous-requete dans le FROM (la garde de LectureEcran n'admet qu'une requete qui commence par SELECT : pas de WITH) :
    // les lignes distinctes de RIG v2 (son GROUP BY de tous les champs), puis la LRAR, la citation et la signification.
    private static readonly string Requete = $$"""
        SELECT TOP (@plafond) v.INSTN_ID_INSTN, v.DMNED_ID_DMNED, v.IdRelance, v.EXRCC_ID_EXRCC, v.NumeroRole AS INSTN_NUM_ROLE, v.NomCourant AS INSTN_NOM_COURANT,
               v.DSSRC_NUM_GESTION, v.Numero AS LRARI_NUM_LRAR, v.DMNED_DATE_CREATION, l.EstCitation AS LRARI_SLN_CITATION, l.TypeRetour AS LRARI_TYPE_DATE, pl.Libelle AS PRMLI_LIBELLE,
               cit.DateEvenement AS DateCitation, sig.Texte AS Signification, ret.Retrait, {{AudiencesV2.Libelle}} AS Audience, COUNT(*) OVER () AS Total
        FROM (
            SELECT DISTINCT a.Id, i.Id AS INSTN_ID_INSTN, s.Id AS DSSRC_ID_DSRCS, ar.Id AS ACTRC_ID_ACTRC,
                   g.Id AS IdDiligence, r.Id AS IdRelance, e.Id AS EVNPR_ID_EVNPR, de.DMNED_ID_DMNED, ex.Id AS EXRCC_ID_EXRCC, ex.DateCloture AS EXRCC_DATE_CLOTURE,
                   g.NatureDiligence, i.NumeroRole, s.NumeroGestion AS DSSRC_NUM_GESTION, s.Siren AS DSSRC_SIREN,
                   l.Numero, de.DMNED_DATE_CREATION, i.NomCourant
            FROM pcol.Audience AS a
            JOIN pcol.AppelAffaire AS aa ON aa.IdAudience = a.Id
            JOIN pcol.Instance AS i ON i.Id = aa.IdInstance
            JOIN pcol.Evenement AS e ON e.IdInstance = i.Id
            JOIN v2.DEMANDE_EDITION AS de ON de.DMNED_ID_DMNED =
                (SELECT TOP (1) dd.DMNED_ID_DMNED FROM v2.DEMANDE_EDITION AS dd JOIN edi.LettreRecommandee AS ll ON dd.DMNED_NUM_LRAR = ll.Numero AND ll.TypeLettre IS NOT NULL
                 WHERE dd.DMNED_VALEUR_ID_SOURCE = e.NumeroSource AND dd.DMNED_CODE_ENTITE_SOURCE = 'EVT_PROC')
            JOIN edi.LettreRecommandee AS l ON l.Numero = de.DMNED_NUM_LRAR AND l.TypeLettre IS NOT NULL
            JOIN rcs.Relance AS r ON r.IdInstance = i.Id
            JOIN rcs.Diligence AS g ON g.Id = r.IdDiligence
            LEFT JOIN rcs.Exercice AS ex ON ex.IdDiligence = g.Id
            LEFT JOIN rcs.Action AS ar ON ar.Id = g.IdActionRcs
            LEFT JOIN rcs.Dossier AS s ON s.Id = ar.IdDossier
            {{AudiencesV2.Jointures}}
            WHERE /*filtre*/) AS v
        JOIN pcol.Audience AS a ON a.Id = v.Id
        JOIN edi.LettreRecommandee AS l ON l.Numero = v.Numero AND l.TypeLettre IS NOT NULL
        LEFT JOIN edi.TypeRetourRecommande AS pl ON pl.Code = l.TypeRetour
        OUTER APPLY (SELECT TOP (1) c.DateEvenement FROM pcol.Evenement AS c WHERE c.IdInstance = v.INSTN_ID_INSTN AND c.TypeEvenement = @citation
                     ORDER BY c.NumeroOrdre, c.Id) AS cit
        OUTER APPLY (SELECT TOP (1) c.Texte FROM pcol.Evenement AS c WHERE c.IdInstance = v.INSTN_ID_INSTN AND c.TypeEvenement = @signification
                     ORDER BY c.NumeroOrdre, c.Id) AS sig
        OUTER APPLY (SELECT STRING_AGG(CONCAT(d.TypeDecision, ' ' + CONVERT(varchar(10), COALESCE(d.DateDecision, d.DatePrevue), 103)), ', ')
                            WITHIN GROUP (ORDER BY COALESCE(d.DateDecision, d.DatePrevue), d.Id) AS Retrait
                     FROM rcs.Diligence AS g JOIN rcs.ParametreDiligence AS p ON p.Id = g.IdParametreDiligence
                     JOIN pcol.Decision AS d ON d.IdInstance = v.INSTN_ID_INSTN AND NULLIF(d.TypeDecision, '') IN (p.RetraitRoleOrdonnanceNpai, p.RetraitRoleOrdonnanceDepot)
                     WHERE g.Id = v.IdDiligence) AS ret
        {{AudiencesV2.Jointures}}
        WHERE @retirees = 1 OR ret.Retrait IS NULL
        ORDER BY a.DateAudience, a.Heure, a.Id, v.NumeroRole, v.DMNED_DATE_CREATION, v.DMNED_ID_DMNED, v.IdRelance, v.EXRCC_ID_EXRCC
        """;

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => ChercherAsync(baseGreffe, new RechercheEcran(null, new Dictionary<string, string>()), aujourdhui, plafond, ct);

    public async Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        // La fenetre de l'OCX de recherche (OPE_CITATIONS.cs:164-167) ; cabinets seulement (:159).
        var (du, au) = await AudiencesV2.FenetreAsync(baseGreffe, aujourdhui, "INTERV_AUD_DATE_MIN_PREAUD", "INTERV_AUD_DATE_MAX_PREAUD", 3, 3, ct);
        var codes = await CodesAsync(baseGreffe, ct);
        var parametres = new List<SqlParameter>
        {
            new("@plafond", plafond), new("@citation", codes.Citation), new("@signification", codes.Signification),
            new("@retirees", CriteresConsultation.OuiNon(recherche.Critere(CritereRetirees)) ?? false),
        };
        var filtre = AudiencesV2.Filtre(recherche, CritereDate, null, null, false, du, au, parametres);
        if (!string.IsNullOrWhiteSpace(recherche.Texte))
        {
            filtre += " AND (REPLACE(i.NumeroRole, ' ', '') LIKE @role OR i.NomCourant LIKE @texte OR s.NumeroGestion LIKE @texte OR l.Numero LIKE @texte)";
            parametres.Add(new SqlParameter("@role", FormeLigne.Contient(recherche.Texte.Replace(" ", "", StringComparison.Ordinal))));
            parametres.Add(new SqlParameter("@texte", FormeLigne.Contient(recherche.Texte)));
        }
        return await LectureEcran.LireAsync(baseGreffe, Requete.Replace("/*filtre*/", filtre), Ligne, ct, [.. parametres]);
    }

    /// <summary>Les codes d'evenement de la citation et de la signification par huissier (Surveillances.cs:423-425, :441-443).</summary>
    private static async Task<(string Citation, string Signification)> CodesAsync(SqlConnection cn, CancellationToken ct)
    {
        var citation = "CITATION";
        var signification = "SSIGNI";
        await using var r = await LectureV2.LireAsync(cn,
            "SELECT Code, Valeur FROM soc.Reglage WHERE Code IN ('SURV_CEP_CITATION_HUISS', 'SURV_CEP_SIGNIFICATION')", ct);
        while (await r.ReadAsync(ct))
            if (FormeLigne.Texte(r, "Valeur") is { Length: > 0 } v)
            {
                if (FormeLigne.Texte(r, "Code") == "SURV_CEP_CITATION_HUISS") citation = v;
                else signification = v;
            }
        return (citation, signification);
    }

    private static LigneLue Ligne(SqlDataReader r)
    {
        var typeDate = FormeLigne.Texte(r, "LRARI_TYPE_DATE");
        var citee = FormeLigne.DateDe(r, "DateCitation");
        var (groupe, etat) = typeDate is "RECEPTION" or "NPAI" ? (RecuesNpai, "Rejetee")
            : citee is not null ? (Citees, "Validee")
            : r["LRARI_SLN_CITATION"] is true ? (ACiter, "AFaire")
            : (SansRetour, "EnCours");
        var role = FormeLigne.Texte(r, "INSTN_NUM_ROLE");
        var retour = FormeLigne.Texte(r, "PRMLI_LIBELLE") is { Length: > 0 } lib ? lib : typeDate;
        var precisions = FormeLigne.Joindre(
            $"Rôle {role}",
            FormeLigne.Texte(r, "DSSRC_NUM_GESTION") is { Length: > 0 } g ? $"dossier {g}" : null,
            $"LRAR {FormeLigne.Texte(r, "LRARI_NUM_LRAR")}" + (FormeLigne.DateDe(r, "DMNED_DATE_CREATION") is { } envoi ? $" du {FormeLigne.Date(envoi)}" : ""),
            retour is { Length: > 0 } ? $"retour : {retour}" : null,
            citee is not null ? $"citée le {FormeLigne.Date(citee)}" : null,
            FormeLigne.Texte(r, "Retrait") is { Length: > 0 } retrait ? $"retirée du rôle : {retrait}" : null,
            FormeLigne.Texte(r, "Signification") is { Length: > 0 } sig ? $"signification : {sig}" : null,
            FormeLigne.Texte(r, "Audience"));
        var nom = FormeLigne.Texte(r, "INSTN_NOM_COURANT") is { Length: > 0 } nc ? nc : $"Instance n° {role}";
        var id = string.Join("-", FormeLigne.Texte(r, "INSTN_ID_INSTN"), FormeLigne.Texte(r, "DMNED_ID_DMNED"), FormeLigne.Texte(r, "IdRelance"),
                                  FormeLigne.Texte(r, "EXRCC_ID_EXRCC"));
        return new LigneLue(nom, precisions, groupe, etat, []) { Id = id };
    }
}
