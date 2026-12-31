using System.Globalization;
using System.Text.Json;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Socle.Echanges;
using RigV3.Serveur.Socle.Editions;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Socle.EcransMain;

/// <summary>
/// « Coffre-fort », la liste « À TRANSMETTRE » et son bouton « TRANSMETTRE » (lot 20 du plan-30d57fd7, 31/12/2026) : le second geste qui crée des dépôts au coffre-fort électronique, à côté des
/// éditions cochées « envoi au coffre » (Echanges/CoffreFortDepots.cs). L'envoi lui-même est fait par ce même service.
///
/// SOURCE (RIG v2, PROC_COFFRE_FORT) :
///   - la SÉLECTION, OPE_RECHERCHE_COFFRE.cs : les évènements qui ont une pièce numérisée (reqSqlEP), les décisions rédigées (reqSqlTD) et les décisions numérisées (reqSqlTDPN) de la période,
///     dont le type (pcol.TypeEvenement, pcol.TypeDecision) a des destinataires du coffre ; la période part de la dernière transmission (réglage COFFRE_FORT_DATE_ENVOI) et va à aujourd'hui ;
///   - les DESTINATAIRES (rechercher) : chaque mandataire en mission de l'affaire qui a un coffre et dont la fonction est dans la liste du type (ou, quand cette liste nomme MDJ, CEP, MACO, CON ou MAH,
///     dans RDC, LIQ, LQJ, MDJ, CON, MAH, HUI, MJ), puis chaque institution de la liste qui a un coffre ouvert à cette date (procureur, Trésor, commissaire) ;
///   - ce qui est DÉJÀ PARTI n'y est pas (OPE_TREEVIEW_TRANSMETTRE.remplitTreeview) : un dépôt de la même pièce au même destinataire, ou une édition de la même affaire et de la même nature ;
///   - les lignes en ERREUR, montrées sans pouvoir être cochées : « Document non numérisé », « Pas de copie générée », « Nature Doc Ged non paramétré », « Etat rédaction : n » (sous 5, sauf 9) ;
///   - l'ÉCRITURE (transmettre, DematCFEC.CreateCoffre) : un dépôt à l'état « 2 » par ligne cochée, puis la date de transmission dans le réglage, puis le compte rendu Word.
/// CE QUE LA V3 FAIT MIEUX : RIG v2 cachait par endroits l'institution d'une affaire qui avait déjà un mandataire, et les deux évènements d'une même affaire et d'une même nature (il ne comparait
/// chaque ligne qu'à la précédente) ; ici tout est montré. Les lignes cochées sont relues dans la transaction : deux postes ne déposent pas deux fois la même pièce.
/// NON REPRIS : les documents d'audience et de cabinet (reqSqlAC) : aucune chambre, section ni cabinet du 3801 n'a de destinataire au coffre.
/// </summary>
public static class TransmissionCoffreFort
{
    /// <summary>Le jour de la dernière transmission (« Mar 16 2026 12:00AM » : un datetime que SQL Server a mis en texte).</summary>
    public const string ReglageDate = "COFFRE_FORT_DATE_ENVOI";

    private const string Evenements = """
        SELECT 'EVENEMENT_PROCEDURE' AS TypeEntite, e.Id AS IdEntite, t.DestinatairesCoffre AS Liste, COALESCE(i.NumeroRole, p.NumeroProcedure, v.PREVE_NUM_PRV, s.MSINS_NUM_MESURE, '') AS Numero,
               COALESCE(i.NomCourant, p.NomAffaire, v.PREVE_NOM_AFFAIRE, '') AS Affaire, x.VGIDX_NATURE_DOC AS Nature, x.VGIDX_GUID_DOCUMENT AS Document, CONVERT(datetime, e.DateEvenement) AS Jour, 9 AS Redaction,
               t.Libelle AS Objet, COALESCE(e.IdProcedure, i.IdProcedure) AS IdProcedure, COALESCE(e.IdPrevention, i.IdPrevention) AS IdPrevention, k.VGPRM_EXPERIAN_COFFRE AS NatureCoffre
        FROM pcol.Evenement AS e JOIN pcol.TypeEvenement AS t ON t.Code = e.TypeEvenement
        LEFT JOIN pcol.Instance AS i ON i.Id = e.IdInstance LEFT JOIN pcol.ProcedureCollective AS p ON p.Id = COALESCE(e.IdProcedure, i.IdProcedure)
        LEFT JOIN v2.PREVENTION AS v ON v.PREVE_ID_PREVE = COALESCE(e.IdPrevention, i.IdPrevention) LEFT JOIN v2.MESURE AS s ON s.MSINS_ID_MSINS = e.IdMesure
        OUTER APPLY (SELECT TOP (1) VGIDX_NATURE_DOC, VGIDX_GUID_DOCUMENT FROM v2.VIDIGED_INDEX WHERE VGIDX_ID_EVNPR = e.Id AND VGIDX_TYPE_ENTITE <> 'AUDIENCE' AND VGIDX_TYPE_ENTITE <> 'CABINET' ORDER BY VGIDX_ID_VGIDX DESC) AS x
        OUTER APPLY (SELECT TOP (1) VGPRM_EXPERIAN_COFFRE FROM v2.VIDIGED_PARAMETRAGE WHERE VGPRM_TYPE = 'NATURE_DOC' AND VGPRM_CODE = x.VGIDX_NATURE_DOC) AS k
        WHERE e.APieceNumerisee = 1 AND t.DestinatairesCoffre IS NOT NULL AND 
        """;

    private const string Decisions = """
        SELECT 'DECISION_JUDICIAIRE', j.DCJDC_ID_DCJDC, t.DestinatairesCoffre, ISNULL(i.NumeroRole, ''), ISNULL(i.NomCourant, ''), t.Code, x.Document, ISNULL(j.DCJDC_DATE, j.DCJDC_DATE_PREVUE),
               ISNULL(TRY_CONVERT(int, j.DCJDC_ETAT_REDACTION), 0), t.Libelle, i.IdProcedure, i.IdPrevention, t.NaturePieceCoffre
        FROM v2.DECISION_JUDICIAIRE AS j JOIN pcol.TypeDecision AS t ON t.Code = j.DCJDC_TYPE_DECISION LEFT JOIN pcol.Instance AS i ON i.Id = j.DCJDC_ID_INSTN
        OUTER APPLY (SELECT TOP (1) TRY_CONVERT(uniqueidentifier, CONVERT(varchar(40), DMNED_NUM_DOCUMENT_EDITION)) AS Document FROM v2.DEMANDE_EDITION
                     WHERE DMNED_VALEUR_ID_SOURCE = CONVERT(varchar(40), j.DCJDC_ID_DCJDC) AND DMNED_CODE_ENTITE_SOURCE IN ('reda_deci_jud', 'DECISION_JUD') AND DMNED_TYPE_DOCUMENT = 'JGTC' ORDER BY DMNED_ID_DMNED DESC) AS x
        WHERE t.DestinatairesCoffre IS NOT NULL AND 
        """;

    private const string DecisionsNumerisees = """
        SELECT 'DECISION_JUDICIAIRE_NUM', j.DCJDC_ID_DCJDC, t.DestinatairesCoffreNumerisation, ISNULL(i.NumeroRole, ''), ISNULL(i.NomCourant, ''), x.VGIDX_NATURE_DOC, x.VGIDX_GUID_DOCUMENT,
               ISNULL(j.DCJDC_DATE, j.DCJDC_DATE_PREVUE), 9, t.Libelle, i.IdProcedure, i.IdPrevention, k.VGPRM_EXPERIAN_COFFRE
        FROM v2.DECISION_JUDICIAIRE AS j JOIN pcol.TypeDecision AS t ON t.Code = j.DCJDC_TYPE_DECISION LEFT JOIN pcol.Instance AS i ON i.Id = j.DCJDC_ID_INSTN
        OUTER APPLY (SELECT TOP (1) VGIDX_NATURE_DOC, VGIDX_GUID_DOCUMENT FROM v2.VIDIGED_INDEX WHERE VGIDX_ID_DCJDC = j.DCJDC_ID_DCJDC ORDER BY VGIDX_ID_VGIDX DESC) AS x
        OUTER APPLY (SELECT TOP (1) VGPRM_EXPERIAN_COFFRE FROM v2.VIDIGED_PARAMETRAGE WHERE VGPRM_TYPE = 'NATURE_DOC' AND VGPRM_CODE = x.VGIDX_NATURE_DOC) AS k
        WHERE j.DCJDC_AVEC_PIECE_NUMERISE = 1 AND t.DestinatairesCoffreNumerisation IS NOT NULL AND 
        """;

    /// <summary>Les lignes dues : <paramref name="cles"/> faux, celles de la période @du-@au ; vrai, celles des pièces de @cles (un tableau JSON de « TYPE|id »), sous verrou jusqu'à la fin du geste.</summary>
    private static string Requete(bool cles)
    {
        string Piece(string type, string id, string jour) => cles
            ? $"{id} IN (SELECT CONVERT(int, SUBSTRING(value, {type.Length + 2}, 20)) FROM OPENJSON(@cles) WHERE value LIKE '{type.Replace("_", "[_]", StringComparison.Ordinal)}|%')"
            : $"{jour} >= @du AND {jour} < DATEADD(day, 1, @au)";
        const string dateDecision = "ISNULL(j.DCJDC_DATE, j.DCJDC_DATE_PREVUE)";
        var verrou = cles ? " WITH (UPDLOCK, HOLDLOCK)" : "";
        return $"""
            WITH Piece AS (
            {Evenements}{Piece("EVENEMENT_PROCEDURE", "e.Id", "e.DateEvenement")}
            UNION ALL
            {Decisions}{Piece("DECISION_JUDICIAIRE", "j.DCJDC_ID_DCJDC", dateDecision)}
            UNION ALL
            {DecisionsNumerisees}{Piece("DECISION_JUDICIAIRE_NUM", "j.DCJDC_ID_DCJDC", dateDecision)}
            ), Remise AS (
            SELECT DISTINCT p.TypeEntite, p.IdEntite, CASE d.FonctionOrgane WHEN 'LIQ' THEN 'MDJ' ELSE d.FonctionOrgane END AS TypeDestinataire, m.Id AS IdDestinataire,
                   {OrganesPc.CiviliteNomPrenom("m.Civilite", "m.Denomination", "m.ComplementDenomination")} AS NomDestinataire, m.NomCoffre
            FROM Piece AS p JOIN pcol.MandataireDesigne AS d ON d.IdProcedure = p.IdProcedure OR d.IdPrevention = p.IdPrevention JOIN pcol.MandataireNomme AS m ON m.Id = d.IdMandataireJudiciaire
            WHERE m.NomCoffre IS NOT NULL AND d.EstMissionTerminee = 0 AND (d.DateDebut IS NULL OR d.DateDebut <= p.Jour)
              AND (CHARINDEX(d.FonctionOrgane, p.Liste) > 0 OR (d.FonctionOrgane IN ('RDC', 'LIQ', 'LQJ', 'MDJ', 'CON', 'MAH', 'HUI', 'MJ')
                   AND (p.Liste LIKE '%MDJ%' OR p.Liste LIKE '%CEP%' OR p.Liste LIKE '%MACO%' OR p.Liste LIKE '%CON%' OR p.Liste LIKE '%MAH%')))
            UNION ALL
            SELECT p.TypeEntite, p.IdEntite, n.DTINS_CODE, 0, n.DTINS_LIBELLE, n.DTINS_NOM_COFFRE
            FROM Piece AS p JOIN v2.DESTINATAIRE_INSTITUTIONNEL AS n ON CHARINDEX(n.DTINS_CODE, p.Liste) > 0 AND n.DTINS_DATE_DEMARRAGE_COFFRE <= p.Jour
            WHERE n.DTINS_NOM_COFFRE IS NOT NULL
            )
            SELECT p.TypeEntite, p.IdEntite, p.Numero, p.Affaire, ISNULL(p.Nature, '') AS Nature, p.Document, p.Jour, p.Redaction, p.Objet,
                   (SELECT TOP (1) CFECP_LIBELLE FROM v2.DEMAT_CFEC_PARAMETRAGE WHERE CFECP_CODE = p.NatureCoffre) AS LibelleNature, r.TypeDestinataire, r.IdDestinataire, r.NomDestinataire, r.NomCoffre
            FROM Piece AS p JOIN Remise AS r ON r.TypeEntite = p.TypeEntite AND r.IdEntite = p.IdEntite
            WHERE NOT EXISTS (SELECT 1 FROM v2.DEMAT_CFEC AS c{verrou} WHERE c.CFEC_ID_ENTITE = p.IdEntite AND c.CFEC_TYPE_ENTITE = p.TypeEntite AND c.CFEC_NATURE_DOC = ISNULL(p.Nature, '')
                                AND (c.CFEC_TYPE_DE_DESTINATAIRE = r.TypeDestinataire OR (r.TypeDestinataire = 'MJ' AND c.CFEC_TYPE_DE_DESTINATAIRE = 'MDJ')) AND ISNULL(c.CFEC_ID_DESTINATAIRE, 0) = r.IdDestinataire)
              AND NOT EXISTS (SELECT 1 FROM v2.DEMAT_CFEC AS c JOIN v2.VIDIGED_PARAMETRAGE AS g ON g.VGPRM_EXPERIAN_COFFRE = c.CFEC_NATURE_DOC WHERE c.CFEC_TYPE_ENTITE = 'EDITION' AND c.CFEC_NUM_ENTITE = p.Numero
                                AND g.VGPRM_CODE = p.Nature AND c.CFEC_TYPE_DE_DESTINATAIRE = r.TypeDestinataire AND (r.IdDestinataire = 0 OR c.CFEC_ID_DESTINATAIRE = r.IdDestinataire))
            ORDER BY p.Jour DESC, p.Numero, p.TypeEntite, p.IdEntite, r.IdDestinataire DESC, r.TypeDestinataire
            """;
    }

    /// <summary>Une ligne à transmettre et ce que son dépôt en reprend.</summary>
    private sealed record Due(DepotATransmettre Ligne, Guid? Document);

    private static async Task<List<Due>> LireAsync(SqlConnection cn, SqlTransaction? tx, string sql, CancellationToken ct, params SqlParameter[] p)
    {
        var lignes = new List<Due>();
        await using var r = await LectureV2.LireAsync(cn, tx, sql, ct, p);
        while (await r.ReadAsync(ct))
        {
            string T(string c) => FormeLigne.Texte(r, c).Trim();
            var (type, entite, nature, libelle, redaction) = (T("TypeEntite"), Convert.ToInt32(r["IdEntite"], CultureInfo.InvariantCulture), T("Nature"), T("LibelleNature"), Convert.ToInt32(r["Redaction"], CultureInfo.InvariantCulture));
            var document = r["Document"] as Guid?;
            // remplitTreeview : l'etat de la redaction l'emporte, puis le document, puis la nature.
            var erreur = redaction < 5 ? $"Etat rédaction : {redaction}" : document is null ? type == "DECISION_JUDICIAIRE" ? "Pas de copie générée" : "Document non numérisé" : libelle.Length == 0 ? "Nature Doc Ged non paramétré" : "";
            var (destinataire, id) = (T("TypeDestinataire"), Convert.ToInt32(r["IdDestinataire"], CultureInfo.InvariantCulture));
            lignes.Add(new(new DepotATransmettre(string.Create(CultureInfo.InvariantCulture, $"{type}|{entite}|{destinataire}|{id}"), T("Numero"), T("Affaire"), nature, libelle, T("Objet"), Convert.ToDateTime(r["Jour"], CultureInfo.InvariantCulture),
                destinataire, T("NomDestinataire"), T("NomCoffre"), erreur), document));
        }
        return lignes;
    }

    /// <summary>La liste « À transmettre » de la période ; sans <paramref name="du"/>, depuis la dernière transmission ; sans <paramref name="au"/>, jusqu'à aujourd'hui.</summary>
    public static async Task<DepotsATransmettre> LireAsync(SqlConnection baseGreffe, DateTime? du, DateTime? au, DateTime maintenant, CancellationToken ct, int plafond = LectureCoffreFort.Plafond)
    {
        var fin = (au ?? maintenant).Date;
        if ((du ?? Date(await GreffeEditions.ReglageAsync(baseGreffe, ReglageDate, ct)))?.Date is not { } debut) return new([], 0, null, fin);
        var lignes = await LireAsync(baseGreffe, null, Requete(false), ct, new SqlParameter("@du", debut), new SqlParameter("@au", fin));
        return new([.. lignes.Take(plafond).Select(l => l.Ligne)], lignes.Count, debut, fin);
    }

    /// <summary>Le réglage, écrit par RIG v2 (« Mar 16 2026 12:00AM ») ou à la main (« 16/03/2026 »).</summary>
    internal static DateTime? Date(string? texte)
        => DateTime.TryParseExact(texte, ["MMM d yyyy h:mmtt", "dd/MM/yyyy", "dd/MM/yyyy HH:mm:ss", "yyyy-MM-dd"], CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out var d) ? d : null;

    /// <summary>Le geste « Transmettre » des lignes cochées (<see cref="DepotATransmettre.Cle"/>) : un dépôt par ligne, ou aucun si l'une d'elles ne peut pas partir.</summary>
    public static async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (geste.Demande.Nom != RoutesCoffreFort.Transmettre)
            return IssueGeste.Refuser($"« {geste.Demande.Nom} » n'est pas un geste de cette liste : seul « {RoutesCoffreFort.Transmettre} » s'enregistre.");
        var cles = geste.Demande.Ids.Select(i => i?.Trim() ?? "").Where(i => i.Length > 0).Distinct(StringComparer.Ordinal).ToArray();
        if (cles.Length == 0) return IssueGeste.Refuser("Cochez au moins un document à transmettre : rien n'est transmis.");
        if (cles.Any(c => c.Split('|') is not [_, var id, _, _] || !int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out _))) return IssueGeste.Refuser("Un document coché n'est pas de cette liste : rien n'est transmis.");

        var dues = (await LireAsync(geste.Base, geste.Transaction, Requete(true), ct, new SqlParameter("@cles", JsonSerializer.Serialize(cles.Select(c => string.Join('|', c.Split('|')[..2])).Distinct()))))
            .ToDictionary(d => d.Ligne.Cle, StringComparer.Ordinal);
        if (cles.Count(c => !dues.ContainsKey(c)) is > 0 and var partis)
            return IssueGeste.Refuser($"{(partis == 1 ? "Un document coché n'est plus" : $"{partis} documents cochés ne sont plus")} à transmettre (déjà transmis, ou retiré) : rien n'est transmis. Relisez la liste.");
        if (cles.Select(c => dues[c].Ligne).FirstOrDefault(l => l.Erreur.Length > 0) is { } fautive)
            return IssueGeste.Refuser($"{fautive.Numero} {fautive.Objet} pour {fautive.NomDestinataire} : {fautive.Erreur}. Rien n'est transmis.");

        var traces = new List<TraceGeste>();
        var ids = new List<string>();
        var tableau = new XElement("TABLEAU");
        foreach (var (ligne, document) in cles.Select(c => dues[c]))
        {
            var (type, entite) = (ligne.Cle.Split('|')[0], int.Parse(ligne.Cle.Split('|')[1], CultureInfo.InvariantCulture));
            // DematCFEC.CreateCoffre puis transmettre : la nature et l'agent tels quels, « test » en description, l'institution au numero 0, aucun lien d'evenement ni de decision.
            var id = Convert.ToString(await geste.InsererAsync("v2.DEMAT_CFEC", "CFEC_ID_CFEC", new Dictionary<string, object?>
            {
                ["CFEC_DATE_CREATION"] = geste.Maintenant, ["CFEC_DATE_TRAITEMENT_RIG"] = geste.Maintenant, ["CFEC_USER_TRAITEMENT_RIG"] = geste.Agent.CompteWindows, ["CFEC_ETAT"] = EcritureCoffreFort.EtatTraite,
                ["CFEC_GUID_DOCUMENT"] = document, ["CFEC_NATURE_DOC"] = ligne.Nature, ["CFEC_ID_ENTITE"] = entite, ["CFEC_TYPE_ENTITE"] = type, ["CFEC_NUM_ENTITE"] = ligne.Numero, ["CFEC_DESCRIPTION"] = "test",
                ["CFEC_TYPE_DE_DESTINATAIRE"] = ligne.TypeDestinataire, ["CFEC_ID_DESTINATAIRE"] = int.Parse(ligne.Cle.Split('|')[3], CultureInfo.InvariantCulture), ["CFEC_DOC_PRIORITAIRE"] = false,
                ["CFEC_NOM_DOCUMENT_DS_COFFRE"] = FluxEntrants.Couper($"{ligne.Numero} {ligne.LibelleNature} du {ligne.Jour.ToString("dd-MM-yyyy", CultureInfo.InvariantCulture)}", 255), ["CFEC_DATE_DOCUMENT"] = ligne.Jour,
            }, ct), CultureInfo.InvariantCulture)!;
            ids.Add(id);
            traces.Add(new TraceGeste("affaire", $"le dépôt {ligne.Numero} {ligne.Nature}", id, "a cree", null, new { Etat = EcritureCoffreFort.EtatTraite, Piece = ligne.Cle, Document = document }));
            tableau.Add(new XElement("LIGNE", new XAttribute("NUMERO_ENTITE", ligne.Numero), new XAttribute("TYPE_DOCUMENT", $"{ligne.Nature} - {ligne.LibelleNature}"), new XAttribute("NOM_ENTITE", ligne.Affaire),
                new XAttribute("DESTINATAIRE", ligne.NomDestinataire)));
        }
        // Un greffe sans ce reglage : RIG v2 ne l'ecrit pas non plus (un UPDATE sans ligne).
        var jour = geste.Maintenant;
        if (await geste.ModifierReglageAsync(ReglageDate, string.Create(CultureInfo.InvariantCulture, $"{jour:MMM} {jour.Day,2} {jour:yyyy} 12:00AM"), ct) is ReglageEcrit.Modifie m) traces.Add(m.Trace);
        var (fichier, trace) = await EcritureCoffreFort.CompteRenduAsync(geste, tableau, geste.Agent.CompteWindows.Replace(".", "_", StringComparison.Ordinal).Trim(), ct);
        traces.Add(trace);
        return IssueGeste.Ecrit((ids.Count == 1 ? "1 document transmis : il part au prochain envoi du coffre-fort." : $"{ids.Count} documents transmis : ils partent au prochain envoi du coffre-fort.")
            + $" Compte rendu « {fichier} » placé dans la file des éditions.", [.. ids], [.. traces]);
    }
}
