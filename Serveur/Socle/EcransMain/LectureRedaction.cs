using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Socle.EcransMain;

/// <summary>
/// « Rédaction d'une décision » (PROC_REDA, web/src/ecrans/EcranRedaction.tsx) : les décisions judiciaires des instances que
/// RIG v2 rédige, lues dans la base V3 du greffe (pcol.Decision et ses tables recopiées). LECTURE SEULE (LectureV2) :
/// l'écran n'a aucun geste. Plan « RIG v3 100 % fonctionnel », lot 10, 27/11/2026, sur la marche du lot 17.
///
/// SOURCE (ancien RIG) : Source\RIG\DLL\Processus\PROC_REDA (fiche proc_reda.md, le « Détail OPE » fait foi).
///   - QUELLES DÉCISIONS : RIG v2 ouvre une instance des séries « Instance=JRCT, JRPC, JRREF » (PROC_REDA.InitParam, mode par
///     défaut ; « TypeEntite=PC » ne fait que nommer le champ « Num PC » de la recherche, FormRechercheInstance.cs:922-929) et
///     montre TOUTES ses décisions (Instance.ListeDecisionJudiciaire, PROC_REDA.cs:106-110). L'écran fait main n'a pas de
///     recherche d'instance : il montre les décisions de toutes ces instances (série = CODE_AFFAIRE.R_CODEAFFAIR_TYPE_NUM_ROLE,
///     comme LecteurInstanceJudiciaire.cs). Le mode « PR » (préventions, JRPR/JRMC) n'est pas repris.
///   - ORDRE (PROC_REDA.cs:106-110) : sans date d'abord, puis « date ou date prévue » décroissante (DecisionJudiciaire.cs:58-66 :
///     DCJDC_DATE, à défaut DCJDC_DATE_PREVUE), puis identifiant décroissant.
///   - LES CHAMPS (OPE_DECISION_JUDICIAIRE.cs:97-106, Link) : type (TYPE_DECISION), ressort (RESSORT), avant dire droit
///     (AVANT_DIRE_DROIT), contradictoire (CONTRADICTOIRE), exécution provisoire (EXECUTION_PROVISOIRE), sens général
///     (SENS_GENERAL) -- six LISTES (ULT_COMBO_*, Rig_Ult_Metier\COMBO\JUDICIAIRE), lues par leur libellé (le code s'il n'en a
///     pas) ; date, date prévue ; deux cases, débats publics et décision publique (Ult_CheckBox, Designer.cs:51-52).
///   - APPELS D'AFFAIRE (OPE_DECISION_JUDICIAIRE.cs:108-118) : « Mise en délibéré le » et « Prononcé le » portent le titre
///     AppelAffaire.TitreSimplifieREDA (AppelAffaire.cs:162-172) : date d'audience, heure, « - Chambre » et son code ;
///     « &lt;Aucune audience ni cabinet selectionné&gt; » pour un appel sans audience ; vide sans appel (RIG v2 écrit alors
///     « Aucun appel d'affaire délibéré / prononcé »).
///   - MESURE D'INSTRUCTION : RIG v2 montre l'opération « Mesure d'instruction » quand le type de décision porte une mesure liée
///     (R_TYPEDECISI_TYPE_MESURE_LIE, OPE_DECISION_JUDICIAIRE.cs:376-386) ; les mesures de la décision : MESURE.MSINS_ID_DCJDC
///     (Mesure.cs:554), ordre MSINS_NUM_ORDRE, titrées comme DecisionJudiciaire.cs:167-174 (« Expertise n° », ou en attente
///     de numérotation).
///   - DOCUMENTS : « Décision judiciaire liée à N documents numérisés en GED » compte VIDIGED_DJ.VGDDJ_ID_DCJDC
///     (OPE_DECISION_JUDICIAIRE.cs:122-125, VidigedDJ.cs:76-80).
/// </summary>
public static class LectureRedaction
{
    /// <summary>Au plus autant de décisions (le plafond des écrans faits main).</summary>
    public const int Plafond = 500;

    /// <summary>Les séries d'instance de la rédaction (PROC_REDA.InitParam, mode par défaut).</summary>
    internal const string Series = "('JRCT', 'JRPC', 'JRREF')";

    /// <summary>Le titre d'un appel sans audience (AppelAffaire.cs:164, au mot près).</summary>
    public const string AppelSansAudience = "<Aucune audience ni cabinet selectionné>";

    private static readonly string Ressorts = ListeDeCodes.Fermees["RESSORT"];

    private static readonly string Requete = $$"""
        SELECT TOP (@plafond) d.Id AS DCJDC_ID_DCJDC, i.NumeroRole AS INSTN_NUM_ROLE, i.NomCourant AS INSTN_NOM_COURANT,
               ISNULL(td.Libelle, ISNULL(d.TypeDecision, '')) AS TypeDecision,
               ISNULL(sg.Libelle, ISNULL(d.SensDecision, '')) AS SensGeneral,
               ISNULL(rs.Libelle, ISNULL(d.Ressort, '')) AS Ressort,
               ISNULL(ad.Libelle, ISNULL(d.AvantDireDroit, '')) AS AvantDireDroit,
               ISNULL(co.Libelle, ISNULL(d.Contradictoire, '')) AS Contradictoire,
               ISNULL(ep.Libelle, ISNULL(d.ExecutionProvisoire, '')) AS ExecutionProvisoire,
               d.DateDecision AS DCJDC_DATE, d.DatePrevue AS DCJDC_DATE_PREVUE, d.EstDebatPublic AS DCJDC_DEBAT_PUBLIC, d.EstPublique AS DCJDC_DECISION_PUBLIQUE, d.EtatRedaction AS DCJDC_ETAT_REDACTION, td.TypeMesure AS R_TYPEDECISI_TYPE_MESURE_LIE,
               d.IdAppelDelibere AS DCJDC_ID_APPAF_DELIBERER, aud.Id AS AudienceDelibere, aud.DateAudience AS DateDelibere, aud.Heure AS HeureDelibere, aud.Chambre AS ChambreDelibere,
               d.IdAppelPrononce AS DCJDC_ID_APPAF_PRONONCER, aup.Id AS AudiencePrononce, aup.DateAudience AS DatePrononce, aup.Heure AS HeurePrononce, aup.Chambre AS ChambrePrononce,
               (SELECT COUNT(*) FROM v2.VIDIGED_DJ AS v WHERE v.VGDDJ_ID_DCJDC = d.Id) AS Documents,
               COUNT(*) OVER () AS Total
        FROM pcol.Decision AS d
        JOIN pcol.Instance AS i ON i.Id = d.IdInstance
        JOIN pcol.TypeAffaire AS ca ON ca.Code = i.TypeAffaire
        LEFT JOIN pcol.TypeDecision AS td ON td.Code = d.TypeDecision
        LEFT JOIN pcol.SensDecision AS sg ON sg.Code = d.SensDecision
        LEFT JOIN {{Ressorts}} AS rs ON rs.Code = d.Ressort
        LEFT JOIN pcol.AvantDireDroit AS ad ON ad.Code = d.AvantDireDroit
        LEFT JOIN pcol.Contradictoire AS co ON co.Code = d.Contradictoire
        LEFT JOIN pcol.ExecutionProvisoire AS ep ON ep.Code = d.ExecutionProvisoire
        LEFT JOIN pcol.AppelAffaire AS apd ON apd.Id = d.IdAppelDelibere
        LEFT JOIN pcol.Audience AS aud ON aud.Id = apd.IdAudience
        LEFT JOIN pcol.AppelAffaire AS app ON app.Id = d.IdAppelPrononce
        LEFT JOIN pcol.Audience AS aup ON aup.Id = app.IdAudience
        WHERE ca.SerieRole IN {{Series}}
        ORDER BY CASE WHEN COALESCE(d.DateDecision, d.DatePrevue) IS NULL THEN 0 ELSE 1 END,
                 COALESCE(d.DateDecision, d.DatePrevue) DESC, d.Id DESC
        """;

    /// <summary>Les décisions à rédiger, au plus <paramref name="plafond"/>, avec leurs mesures.</summary>
    public static async Task<DecisionsRedactionLues> LireAsync(SqlConnection baseGreffe, CancellationToken ct, int plafond = Plafond)
    {
        var lignes = new List<DecisionRedactionLue>();
        var total = 0;
        await using (var r = await LectureV2.LireAsync(baseGreffe, Requete, ct, new SqlParameter("@plafond", plafond)))
        {
            while (await r.ReadAsync(ct))
            {
                total = Convert.ToInt32(r["Total"], CultureInfo.InvariantCulture);
                lignes.Add(new DecisionRedactionLue(
                    Convert.ToInt32(r["DCJDC_ID_DCJDC"], CultureInfo.InvariantCulture), FormeLigne.Texte(r, "INSTN_NUM_ROLE").Trim(),
                    FormeLigne.Texte(r, "INSTN_NOM_COURANT"), FormeLigne.Texte(r, "TypeDecision"), FormeLigne.Texte(r, "SensGeneral"),
                    FormeLigne.Texte(r, "Ressort"), FormeLigne.DateDe(r, "DCJDC_DATE"), FormeLigne.DateDe(r, "DCJDC_DATE_PREVUE"),
                    TitreAppel(r, "DCJDC_ID_APPAF_DELIBERER", "AudienceDelibere", "DateDelibere", "HeureDelibere", "ChambreDelibere"),
                    TitreAppel(r, "DCJDC_ID_APPAF_PRONONCER", "AudiencePrononce", "DatePrononce", "HeurePrononce", "ChambrePrononce"),
                    FormeLigne.Texte(r, "AvantDireDroit"), FormeLigne.Texte(r, "Contradictoire"), FormeLigne.Texte(r, "ExecutionProvisoire"),
                    r["DCJDC_DEBAT_PUBLIC"] is true, r["DCJDC_DECISION_PUBLIQUE"] is true,
                    FormeLigne.Texte(r, "R_TYPEDECISI_TYPE_MESURE_LIE").Trim().Length > 0,
                    Convert.ToInt32(r["Documents"], CultureInfo.InvariantCulture), [])
                    { ReviseARendre = FormeLigne.Texte(r, "DCJDC_ETAT_REDACTION").Trim() == MinuteRedaction.ReviseARendre,
                      Imprimable = FormeLigne.Texte(r, "DCJDC_ETAT_REDACTION").Trim() is MinuteRedaction.ReviseARendre or MinuteRedaction.RenduAvantSignature,
                      Remettable = FormeLigne.Texte(r, "DCJDC_ETAT_REDACTION").Trim() is MinuteRedaction.RenduAvantSignature or MinuteRedaction.RenduEtSigne,
                      Signee = FormeLigne.Texte(r, "DCJDC_ETAT_REDACTION").Trim() == MinuteRedaction.RenduEtSigne });
            }
        }
        if (lignes.Count == 0) return new DecisionsRedactionLues([], total);

        // Les mesures des décisions lues (Mesure.cs:554). Les identifiants sont des entiers lus ci-dessus : écrits tels quels.
        var mesures = new Dictionary<int, List<string>>();
        var ids = string.Join(", ", lignes.Select(l => l.Id.ToString(CultureInfo.InvariantCulture)));
        await using (var r = await LectureV2.LireAsync(baseGreffe,
            $"SELECT m.IdDecision AS MSINS_ID_DCJDC, m.NumeroMesure AS MSINS_NUM_MESURE FROM pcol.Mesure AS m WHERE m.IdDecision IN ({ids}) ORDER BY m.Ordre, m.Id", ct))
        {
            while (await r.ReadAsync(ct))
            {
                var dj = Convert.ToInt32(r["MSINS_ID_DCJDC"], CultureInfo.InvariantCulture);
                var numero = FormeLigne.Texte(r, "MSINS_NUM_MESURE").Trim();
                (mesures.TryGetValue(dj, out var liste) ? liste : mesures[dj] = []).Add(
                    numero.Length > 0 ? $"Expertise n°{numero}" : "Expertise en attente de numérotation...");
            }
        }
        return new DecisionsRedactionLues(
            [.. lignes.Select(l => mesures.TryGetValue(l.Id, out var m) ? l with { Mesures = [.. m] } : l)], total);
    }

    /// <summary>TitreSimplifieREDA (AppelAffaire.cs:162-172) ; vide sans appel.</summary>
    private static string TitreAppel(SqlDataReader r, string appel, string audience, string date, string heure, string chambre)
    {
        if (r[appel] is DBNull) return "";
        if (r[audience] is DBNull) return AppelSansAudience;
        var titre = $"{FormeLigne.Date(FormeLigne.DateDe(r, date))} {FormeLigne.Texte(r, heure)}".Trim();
        return FormeLigne.Texte(r, chambre) is { Length: > 0 } c ? $"{titre} - Chambre {c}" : titre;
    }
}
