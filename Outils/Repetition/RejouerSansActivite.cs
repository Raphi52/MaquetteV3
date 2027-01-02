using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Repetition;

/// <summary>
/// REJOUER LES RELANCES DES SOCIETES SANS ACTIVITE DE RIG v2 (SSAC2A, lot 32 du plan-30d57fd7, 02/01/2027), par l'ecran PROC_SSAC2A. Le dossier revient a la veille de sa relance dans la base V3 du jeu : la
/// relance close, et la cessation, la radiation, la dissolution, l'activite ou la procedure survenues depuis defaites ; l'ecran doit alors le PROPOSER (sinon : refuse), puis le relancer.
/// Se comparent la demande du dossier, l'action, la diligence, la relance, la lettre recommandee (--source RIG_DEV : elle n'est pas dans la copie) et les deux editions ; le lot, sur sa premiere societe.
/// </summary>
internal static partial class RejouerFormalite
{
    // Une propriete : Guichets, dans un autre fichier, la lit pendant l'initialisation de la classe.
    private static Table[] TablesSansActivite =>
    [
        Meme("DEMANDE", "DMND_ID_DMND = @d", "DMND_ID_DMND"),
        Meme("ACTION_RCS", "ACTRC_ID_ACTRC = (SELECT DMND_ID_ACTRC FROM {DEMANDE} WHERE DMND_ID_DMND = @d)", "ACTRC_ID_ACTRC"),
        Meme("DILIGENCE_RCS", "DLGRC_ID_ACTRC = (SELECT DMND_ID_ACTRC FROM {DEMANDE} WHERE DMND_ID_DMND = @d)", "DLGRC_ID_DLGRC"),
        Meme("RELANCE_RCS", "RLCRC_ID_DLGRC IN (SELECT DLGRC_ID_DLGRC FROM {DILIGENCE_RCS} WHERE DLGRC_ID_ACTRC = (SELECT DMND_ID_ACTRC FROM {DEMANDE} WHERE DMND_ID_DMND = @d))", "RLCRC_ID_RLCRC"),
        // Le numero de La Poste vient d'une serie : il ne se compare pas ; la lettre se retrouve par son dossier et son jour.
        Meme("LETTRE", "", "REFERENCE1") with
        {
            V2 = "l.LTREC_ID_ADRBS AS ADRESSE, l.LTREC_DENOMINATION AS DENOMINATION, l.LTREC_REFERENCES_1 AS REFERENCE1, l.LTREC_REFERENCES_2 AS REFERENCE2, CAST(l.LTREC_AVEC_ACCUSE_RECEPTION AS int) AS ACCUSE, l.LTREC_TAUX_RECOMMANDATION AS TAUX, " +
                 "DATEDIFF(day, q.DMND_DATE_CREATION, l.LTREC_DATE) AS JOUR FROM dbo.DEMANDE AS q JOIN dbo.LETTRE_RECOMMANDEE AS l ON l.LTREC_ID_DSRCS = q.DMND_ID_DSRCS AND l.LTREC_DATE = CONVERT(date, q.DMND_DATE_CREATION) WHERE q.DMND_ID_DMND = @d",
            V3 = "l.IdAdresse AS ADRESSE, l.Denomination AS DENOMINATION, l.Reference1 AS REFERENCE1, l.Reference2 AS REFERENCE2, CAST(l.EstAvecAccuse AS int) AS ACCUSE, l.TauxRecommandation AS TAUX, DATEDIFF(day, q.CreeLe, l.DateEnvoi) AS JOUR " +
                 "FROM rcs.DemandeLiee AS q JOIN edi.LettreRecommandee AS l ON l.IdDossier = q.IdDossier AND l.DateEnvoi = CONVERT(date, q.CreeLe) WHERE q.Id = @d",
        },
        Meme("LIGNE_EDITION", "LGEDT_ID_DMND = @d", "LGEDT_NUM_ORDRE, LGEDT_CODE_MODELE_DOC"),
        Meme("INFO_DESTINATAIRE", "INFDS_ID_INFDS IN (SELECT LGEDT_ID_INFDS FROM {LIGNE_EDITION} WHERE LGEDT_ID_DMND = @d)", "INFDS_ID_INFDS"),
    ];

    private static async Task<string?> JouerSansActiviteAsync(SqlConnection v2, SqlConnection v3, HttpClient http, string greffe, Dictionary<string, object?> d, TextWriter sortie)
    {
        var (id, dossier) = (T(d, "DMND_ID_DMND"), d["DMND_ID_DSRCS"]);
        if (dossier is null or DBNull) { sortie.WriteLine($"SSAC2A {id} : la demande du lot, rejouee avec ses societes"); return null; }
        await ExecuterSqlAsync(v3, """
            UPDATE g SET EtatDiligence = N'9' FROM rcs.Diligence AS g JOIN rcs.Action AS a ON a.Id = g.IdActionRcs WHERE a.IdDossier = @s AND g.NatureDiligence = N'SSAC2A' AND g.EtatDiligence = N'1';
            UPDATE rcs.Dossier SET EstSansActivite = 1, DateRadiation = CASE WHEN DateRadiation >= @le THEN NULL ELSE DateRadiation END, DateCessation = CASE WHEN DateFormaliteCessation >= @le THEN NULL ELSE DateCessation END,
                DateFormaliteCessation = CASE WHEN DateFormaliteCessation >= @le THEN NULL ELSE DateFormaliteCessation END, ProcedureCollective = NULL WHERE Id = @s;
            UPDATE rcs.DossierMorale SET EstDissoute = 0 WHERE IdDossier = @s AND DateFormaliteDissolution >= @le;
            """, ("@s", dossier), ("@le", Convert.ToDateTime(d["DMND_DATE_CREATION"], CultureInfo.InvariantCulture).Date));
        var valeurs = new Dictionary<string, string>();
        if (T(d, "DMND_TEXTE_PARAMETRE").Contains("IDUtilisateur", StringComparison.Ordinal)) valeurs["Me nommer comme interlocuteur"] = "true";
        var reponse = await http.PostAsJsonAsync(RoutesEcransGeneres.GestesPour(greffe, "PROC_SSAC2A"), new GesteEcran(TypeGeste.Agir, [T(d, "DMND_ID_DSRCS")], valeurs) { Nom = "Relancer" }, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        var texte = Regex.Unescape(await reponse.Content.ReadAsStringAsync());
        sortie.WriteLine($"SSAC2A {id} du {d["DMND_DATE_CREATION"]:dd/MM/yyyy}, dossier {T(d, "DMND_NUM_INDICATIF")} : {(int)reponse.StatusCode}");
        if (!reponse.IsSuccessStatusCode || Regex.Match(texte, @": lot (D\d+)") is not { Success: true } m) { sortie.WriteLine("  REFUSE par la V3 : " + texte); return null; }

        var mere = Regex.Match(T(d, "DMND_TEXTE_PARAMETRE"), @"IDDemandeSDCA=(\d+)").Groups[1].Value;
        var (avant, apres) = ((await LireAsync(v2, "SELECT * FROM dbo.DEMANDE WHERE DMND_ID_DMND = @d", ("@d", mere))).SingleOrDefault(), (await LireAsync(v3, "SELECT * FROM {DEMANDE} WHERE DMND_NUM_DEMANDE = @n", ("@n", m.Groups[1].Value))).Single());
        string Nom(string n) => Regex.Replace(n, @"\d+$", "N");
        sortie.WriteLine(avant is null ? "  lot : absent du jeu" : Nom(T(avant, "DMND_NOM")) == Nom(T(apres, "DMND_NOM")) && T(avant, "DMND_ETAT_DEMANDE") == T(apres, "DMND_ETAT_DEMANDE") ? "  lot : meme nom, meme etat" : $"  ECART lot : V2 « {T(avant, "DMND_NOM")} » {T(avant, "DMND_ETAT_DEMANDE")}, V3 « {T(apres, "DMND_NOM")} » {T(apres, "DMND_ETAT_DEMANDE")}");
        return T((await LireAsync(v3, "SELECT TOP (1) DMND_NUM_DEMANDE AS n FROM {DEMANDE} WHERE DMND_ID_DSRCS = @s AND DMND_CODE_PROSS = 'SSAC2A' ORDER BY DMND_ID_DMND DESC", ("@s", dossier))).Single(), "n");
    }
}
