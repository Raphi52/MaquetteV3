using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Repetition;

/// <summary>
/// REJOUER UNE VRAIE SIGNATURE D'ORDONNANCES (ORDOSIGN) DANS LA V3 et comparer (lot 33 du plan-9ec7f16d, 24/12/2026).
/// L'AVANT : la decision signee (celle de la piece numerisee que la demande joint a ses courriers, sinon la derniere avant la signature) redevient a signer, sans date ni minute ; sa date
/// prevue recule d'autant de jours avant aujourd'hui qu'elle l'etait avant la signature de RIG v2 ; les demandes en cours de l'instance sont fermees.
/// LE GESTE : « Signer la selection » par la route de l'ecran. Une demande mere (« Decisions rendues (n) ») se rejoue avec toutes les decisions de ses demandes.
/// La date de chaque ligne n'est ressaisie que si l'agent de RIG v2 l'a changee (elle differe de la date prevue) : sinon c'est celle que l'ecran pre-remplit qui est jugee. Les
/// destinataires institutionnels que l'agent a retires au tableau des editions le sont par la saisie de l'ecran.
/// COMPARES : la demande, ses dossiers, la date et la minute de la decision, les evenements nes de la signature, les editions. Tous les ecarts sont dits ; ceux que
/// RIG v2 explique lui-meme (<see cref="ExcuserSignatureAsync"/>) le sont avec leur preuve et ne comptent pas (lot 36, 24/12/2026).
/// </summary>
internal static partial class RejouerFormalite
{
    /// <summary>Ce que l'emission ecrit apres une signature : le groupage (RIG v2 le pose a 0, OPE_LISTE_ORDONNANCES.cs:3138, et l'emission a 1), l'apercu, le mode et le numero du recommande, l'envoi au
    /// coffre (remis a 0 par le service, EnvoiCoffreFort.cs:104) ; le lot est celui de l'imprimante de l'agent.</summary>
    private static readonly string[] ApresLaSignature = ["GROUPAGE_AUTOMATIQUE", "AFF_AVANT_IMPRESSION", "MODE_ENVOI", "NUM_LRAR", "HAS_NUMLR", "ENVOI_AU_COFFRE", "DMNED_LOT", "MAIL_ENVOYE"];

    /// <summary>L'ecart d'une colonne d'edition que le rejeu en cours explique : sa cause, ou null (colonne, ligne V2, ligne V3).</summary>
    private static Func<string, Dictionary<string, object?>, Dictionary<string, object?>, Task<string?>>? _excuserEdition;

    /// <summary>
    /// Ce que RIG v2 ecrirait aujourd'hui comme la V3, ou que son agent a choisi au tableau des editions : la preuve est lue dans RIG_DEV, jamais supposee.
    ///   - le nom, l'adresse, le courriel, le coffre d'un destinataire : RIG v2 a ecrit la valeur de la V3 a ce meme destinataire, plus tard ;
    ///   - « Instance » en source de la facture : le libelle de secours de DemandeEdition.GetLibelleSource (DemandeEdition.cs:3390-3395), quand le libelle n'est pas dans le cache de l'agent ;
    ///   - le nombre d'exemplaires, l'impression : la V3 a la valeur du reglage de la maquette, et RIG v2 l'a ecrite aussi pour cette maquette ;
    ///   - le type de document : le reglage de la maquette a change, RIG v2 ecrit celui de la V3 depuis.
    /// </summary>
    private static async Task<string?> ExcuserSignatureAsync(SqlConnection rigDev, string colonne, Dictionary<string, object?> nee, Dictionary<string, object?> ecrite, string processus = "ORDOSIGN")
    {
        async Task<string?> Vue(string filtre, string cause)
        {
            var vue = (await LireAsync(rigDev, $"""
                SELECT TOP (1) e.DMNED_ID_DMNED AS i, e.DMNED_DATE_CREATION AS j FROM dbo.DEMANDE_EDITION AS e JOIN dbo.DEMANDE AS d ON d.DMND_ID_DMND = e.DMNED_ID_DMND
                WHERE d.DMND_DATE_CREATION >= '2025-01-01' AND d.DMND_DATE_CREATION < '2026-03-25' AND e.{colonne} = @v AND {filtre} ORDER BY e.DMNED_ID_DMNED
                """, ("@v", ecrite[colonne]), ("@i", nee["DMNED_ID_DMNED"]), ("@d", nee["DMNED_VALEUR_ID_DESTINATAIRE"]), ("@m", nee["DMNED_CODE_MAQUETTE"]), ("@pr", processus))).FirstOrDefault();
            return vue is null ? null : $"{cause} (RIG_DEV, édition {vue["i"]} du {vue["j"]:dd/MM/yyyy})";
        }
        if (ecrite[colonne] is null) return null;
        switch (colonne)
        {
            case "DMNED_DESIGNATION_DESTINATAIRE" or "DMNED_BLOC_ADRESSE_DESTINATAIRE" or "DMNED_ADRESSE_MAIL_DESTINATAIRE" or "DMNED_NOM_COFFRE_FORT"
                when T(nee, "DMNED_VALEUR_ID_DESTINATAIRE").Length > 0 && T(nee, "DMNED_VALEUR_ID_DESTINATAIRE") == T(ecrite, "DMNED_VALEUR_ID_DESTINATAIRE"):
                return await Vue("e.DMNED_VALEUR_ID_DESTINATAIRE = @d AND e.DMNED_ID_DMNED > @i", "changé depuis pour ce destinataire");
            case "DMNED_LIBELLE_SOURCE" when T(nee, colonne) == "Instance" && T(nee, "DMNED_CODE_ENTITE_SOURCE") == "INSTANCE":
                return "libellé de secours de RIG v2 (DemandeEdition.cs:3390-3395)";
            case "DMNED_NOMBRE_EXEMPLAIRE" or "DMNED_IMPRESSION" when T(nee, "DMNED_CODE_MAQUETTE").Length > 0:
                return await Vue("d.DMND_CODE_PROSS = @pr AND e.DMNED_CODE_MAQUETTE = @m", "changé par l'agent au tableau des éditions, le réglage est celui de la V3");
            case "DMNED_IMPRESSION" when T(nee, "DMNED_CODE_ENTITE_SOURCE") == "VIDIGED_INDEX" && T(nee, "DMNED_VALEUR_ID_DESTINATAIRE").Length == 0:
                return await Vue("d.DMND_CODE_PROSS = 'ORDOSIGN' AND e.DMNED_CODE_ENTITE_SOURCE = 'VIDIGED_INDEX' AND e.DMNED_VALEUR_ID_DESTINATAIRE IS NULL",
                                 "décochée par l'agent au tableau des éditions, la signature la crée toujours imprimée (OPE_LISTE_ORDONNANCES.cs:3585, DemandeEdition.cs:2644)");
            case "DMNED_TYPE_DOCUMENT" when T(nee, "DMNED_CODE_MAQUETTE").Length > 0:
                return await Vue("e.DMNED_CODE_MAQUETTE = @m AND e.DMNED_ID_DMNED > @i", "réglage de la maquette changé depuis");
            default: return null;
        }
    }

    /// <summary>Un PDF d'une page vide : ce que la GED du jeu recoit a la place d'une ordonnance numerisee, restee dans VidiGED.</summary>
    private static byte[] PageVide()
    {
        using var document = new PdfSharp.Pdf.PdfDocument();
        document.AddPage();
        using var flux = new MemoryStream();
        document.Save(flux);
        return flux.ToArray();
    }

    /// <summary>Rend 0 sans ecart, 4 avec, 1 si la V3 refuse, 2 pour une demande ou un jeu inutilisable.</summary>
    internal static async Task<int> SignatureAsync(int idDemande, string adresse, string fichier, TextWriter sortie, string? source)
    {
        if (await OuvrirJeuAsync(fichier, sortie, source ?? CopieDuJeu(fichier)) is not { } jeu) return 2;
        await using var v2 = jeu.V2;
        await using var v3 = jeu.V3;
        var d = (await LireAsync(v2, "SELECT * FROM dbo.DEMANDE WHERE DMND_ID_DMND = @d AND DMND_CODE_PROSS = 'ORDOSIGN' AND DMND_ETAT_DEMANDE = 'V'", ("@d", idDemande))).SingleOrDefault();
        if (d is null) { sortie.WriteLine($"Refuse : {idDemande} n'est pas une signature validee de la copie."); return 2; }
        var jour = Convert.ToDateTime(d["DMND_DATE_VALIDATION"], CultureInfo.InvariantCulture).Date;
        var mere = d["DMND_ID_DMND_MERE"] is null;
        var filles = mere ? await LireAsync(v2, "SELECT * FROM dbo.DEMANDE WHERE DMND_ID_DMND_MERE = @d AND DMND_CODE_PROSS = 'ORDOSIGN' ORDER BY DMND_ID_DMND", ("@d", idDemande)) : [d];

        var paires = new List<(Dictionary<string, object?> Demande, int Instance, int Decision)>();
        foreach (var f in filles)
        {
            var instance = (await LireAsync(v2, "SELECT TRY_CONVERT(int, DSSDM_VALEUR_SEQUENCEUR) AS i FROM dbo.DOSSIER_DEMANDE WHERE DSSDM_ID_DMND = @d AND DSSDM_CODE_SEQUENCEUR = '2J'", ("@d", f["DMND_ID_DMND"]))).FirstOrDefault()?["i"];
            var decision = instance is null ? null : ((await LireAsync(v2, """
                SELECT TOP (1) v.VGIDX_ID_DCJDC AS j FROM dbo.DEMANDE_EDITION AS e JOIN dbo.VIDIGED_INDEX AS v ON v.VGIDX_ID_VGIDX = TRY_CONVERT(int, e.DMNED_VALEUR_ID_SOURCE)
                WHERE e.DMNED_ID_DMND = @d AND e.DMNED_CODE_ENTITE_SOURCE = 'VIDIGED_INDEX' AND v.VGIDX_ID_DCJDC IS NOT NULL
                """, ("@d", f["DMND_ID_DMND"]))).FirstOrDefault()
                ?? (await LireAsync(v2, "SELECT TOP (1) DCJDC_ID_DCJDC AS j FROM dbo.DECISION_JUDICIAIRE WHERE DCJDC_ID_INSTN = @i AND DCJDC_DATE <= @j ORDER BY DCJDC_DATE DESC, DCJDC_ID_DCJDC DESC", ("@i", instance), ("@j", jour))).FirstOrDefault())?["j"];
            if (decision is not null) paires.Add((f, Convert.ToInt32(instance, CultureInfo.InvariantCulture), Convert.ToInt32(decision, CultureInfo.InvariantCulture)));
        }
        if (paires.Count == 0) { sortie.WriteLine($"ORDOSIGN {idDemande} (du {jour:dd/MM/yyyy}) : aucune decision retrouvee."); return 2; }

        await using var rigDev = new SqlConnection(Source);
        await rigDev.OpenAsync();
        // Une ordonnance deja signee par une demande precedente : l'agent la REEDITAIT (« N° rôle d'une ordonnance à rééditer »), sa date et sa minute restent.
        var reeditee = (await LireAsync(rigDev, $"""
            SELECT TOP (1) 1 AS r FROM dbo.DOSSIER_DEMANDE AS s JOIN dbo.DEMANDE AS x ON x.DMND_ID_DMND = s.DSSDM_ID_DMND
            JOIN dbo.DEMANDE AS moi ON moi.DMND_ID_DMND = {paires[0].Demande["DMND_ID_DMND"]} JOIN dbo.DECISION_JUDICIAIRE AS j ON j.DCJDC_ID_DCJDC = {paires[0].Decision}
            WHERE s.DSSDM_CODE_SEQUENCEUR = '2J' AND s.DSSDM_VALEUR_SEQUENCEUR = '{paires[0].Instance}' AND x.DMND_CODE_PROSS = 'ORDOSIGN' AND x.DMND_ETAT_DEMANDE = 'V'
              AND x.DMND_DATE_VALIDATION < moi.DMND_DATE_CREATION AND x.DMND_DATE_VALIDATION >= j.DCJDC_DATE
            """)).Count > 0;
        if (reeditee) sortie.WriteLine("  ordonnance deja signee par une demande precedente : c'est une reedition");

        // L'AVANT.
        foreach (var (_, instance, decision) in paires)
        {
            // Depuis la date de RIG v2, pas celle du jeu : une decision rejouee avec sa mere puis seule reculait deux fois.
            var prevue = (await LireAsync(v2, "SELECT DATEDIFF(day, @jour, DCJDC_DATE_PREVUE) AS e FROM dbo.DECISION_JUDICIAIRE WHERE DCJDC_ID_DCJDC = @j", ("@jour", jour), ("@j", decision))).Single()["e"];
            await ExecuterSqlAsync(v3, """
                UPDATE pcol.Decision SET DateDecision = NULL, NumeroRepertoire = NULL, DatePrevue = DATEADD(day, CONVERT(int, @prevue), CONVERT(date, GETDATE())) WHERE Id = @j;
                UPDATE rcs.Demande SET EstEnCours = 0, Etat = CASE WHEN Etat IN ('W', 'I', 'N') THEN 'V' ELSE Etat END WHERE Id IN (SELECT IdDemande FROM rcs.DemandeObjet WHERE IdInstance = @i);
                """, ("@prevue", prevue), ("@j", decision), ("@i", instance));
        }
        foreach (var (f, instance, decision) in paires)
        {
            // La minute d'une decision suivante de la meme instance (le retrait du role d'une injonction, des mois apres) n'existait pas encore.
            await ExecuterSqlAsync(v3, "UPDATE pcol.Decision SET NumeroRepertoire = NULL WHERE IdInstance = @i AND Id > @j", ("@i", instance), ("@j", decision));
            // Le type de la decision a perdu dans RIG_DEV sa nature de depot au coffre-fort et sa nature du Tribunal digital (NULL le 24/12/2026) : celles que RIG v2 a ecrites sur les courriers de cette signature.
            await ExecuterSqlAsync(v3, "UPDATE t SET NaturePieceCoffre = @c, NaturePieceTribunalDigital = @t FROM pcol.TypeDecision AS t JOIN {DECISION_JUDICIAIRE} AS j ON j.DCJDC_TYPE_DECISION = t.Code WHERE j.DCJDC_ID_DCJDC = @j",
                ("@j", decision), ("@c", await ReglageDAlorsAsync("DMNED_CODE_CFECP", f)), ("@t", await NatureDAlorsAsync(f)));
            // Un changement de juge : le changement redevient en attente, l'ancien juge en mission, le nouveau pas encore la.
            await ExecuterSqlAsync(v3, """
                DECLARE @pc int, @ancien int, @neuf int, @fonction varchar(10), @jour date = (SELECT DCJDC_DATE_PREVUE FROM {DECISION_JUDICIAIRE} WHERE DCJDC_ID_DCJDC = @j);
                SELECT @pc = IdProcedure, @ancien = IdMagistratAncien, @neuf = IdMagistratNouveau, @fonction = Nature FROM pcol.ChangementJuge WHERE IdDecision = @j;
                IF @pc IS NOT NULL
                BEGIN
                    UPDATE pcol.ChangementJuge SET SigneLe = NULL, SignePar = NULL WHERE IdDecision = @j;
                    DELETE FROM pcol.OrganeProcedure WHERE IdProcedure = @pc AND IdMagistrat = @neuf AND FonctionOrgane = @fonction;
                    UPDATE pcol.OrganeProcedure SET EstMissionTerminee = 0, DateFin = NULL WHERE IdProcedure = @pc AND IdMagistrat = @ancien AND FonctionOrgane = @fonction;
                END
                """, ("@j", decision));
        }
        // La nature du type va a TOUTES les pieces de la signature (_RemplirDemandeEditionEtAjouter, OPE_LISTE_ORDONNANCES.cs:3653-3670) : une seule piece sans elle, et la valeur vient
        // du reglage d'un courrier (OP_PROC_INJDBE « NOTIF », 6600464), pas du type.
        async Task<object?> NatureDAlorsAsync(Dictionary<string, object?> f) =>
            (await LireAsync(v2, "SELECT TOP (1) 1 AS v FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMND = @d AND DMNED_CODE_ENTITE_SOURCE = 'VIDIGED_INDEX' AND ISNULL(DMNED_TRIBUNAL_DIGITAL_NATURE_DOC, '') = ''", ("@d", f["DMND_ID_DMND"]))).Count > 0
                ? null : await ReglageDAlorsAsync("DMNED_TRIBUNAL_DIGITAL_NATURE_DOC", f);
        async Task<object?> ReglageDAlorsAsync(string colonne, Dictionary<string, object?> f) =>
            (await LireAsync(v2, $"SELECT TOP (1) {colonne} AS v FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMND = @d AND {colonne} <> ''", ("@d", f["DMND_ID_DMND"]))).FirstOrDefault()?["v"];
        foreach (var (_, instance, decision) in paires)
        {
            // Les organes de la procedure au jour de la signature : un mandataire nomme depuis n'y est pas encore, celui qui a fini depuis y est toujours.
            await ExecuterSqlAsync(v3, """
                DECLARE @pc int = (SELECT IdProcedure FROM pcol.Instance WHERE Id = @i);
                DELETE FROM pcol.OrganeProcedure WHERE IdProcedure = @pc AND IdMandataireJudiciaire IS NOT NULL AND DateDebut > @jour;
                -- Un evenement deja survenu ce jour (la meme decision rejouee avec sa mere) ne se referait pas (_DoGenererEvenementsProcedure, :2546).
                UPDATE pcol.Evenement SET DateEvenement = DATEADD(day, -1, DateEvenement) WHERE IdInstance = @i AND EstSurvenu = 1 AND DateEvenement >= CONVERT(date, GETDATE());
                UPDATE pcol.OrganeProcedure SET EstMissionTerminee = 0, DateFin = NULL WHERE IdProcedure = @pc AND IdMandataireJudiciaire IS NOT NULL AND DateFin > @jour;
                """, ("@i", instance), ("@jour", jour));
            // L'ordonnance numerisee est restee dans VidiGED : une page vide sous son GUID, pour que la copie executoire du premier demandeur se fasse.
            await ExecuterSqlAsync(v3, """
                INSERT INTO v2.GED_RIG (GDRG_NUM_DOCUMENT, GDRG_GUID_VIDIGED, GDRG_EXTENSION, GDRG_FICHIER_PDF, GDRG_DATE_ARCHIVAGE, GDRG_LOGIN_NT_ARCHIVAGE, GDRG_VIDIGED_X)
                SELECT CONVERT(varchar(36), NEWID()), v.VGIDX_GUID_DOCUMENT, 'pdf', @pdf, GETDATE(), 'rejeu', 0
                FROM (SELECT TOP (1) VGIDX_GUID_DOCUMENT FROM v2.VIDIGED_INDEX WHERE VGIDX_ID_DCJDC = @j AND VGIDX_GUID_DOCUMENT IS NOT NULL ORDER BY VGIDX_ID_VGIDX) AS v
                WHERE NOT EXISTS (SELECT 1 FROM v2.GED_RIG AS g WHERE g.GDRG_GUID_VIDIGED = v.VGIDX_GUID_DOCUMENT AND (g.GDRG_FICHIER IS NOT NULL OR g.GDRG_FICHIER_PDF IS NOT NULL))
                """, ("@j", decision), ("@pdf", PageVide()));
        }
        // Le reglage « pas de facture pour une injonction » (SURV_NO_FACT_BY_TYPE_DEC) vaut 1 dans RIG_DEV depuis le 18/04/2025, mais les 3 691 injonctions DCA signees de juin 2025 a
        // mars 2026 ont leur facture (24/12/2026) : il ne s'appliquait pas au greffe. Celui d'alors se lit dans ce que RIG v2 a ecrit.
        var avecFacture = (await LireAsync(v2, $"SELECT TOP (1) 1 AS f FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMND IN ({string.Join(", ", paires.Select(p => p.Demande["DMND_ID_DMND"]))}) AND DMNED_CODE_MAQUETTE LIKE 'FACT%'")).Count > 0;
        await ExecuterSqlAsync(v3, "UPDATE soc.Reglage SET Valeur = @v, AuteurModif = 'rejeu', DateModif = GETDATE() WHERE Code = 'SURV_NO_FACT_BY_TYPE_DEC'", ("@v", avecFacture ? "0" : "1"));
        if (reeditee)
            foreach (var (_, _, decision) in paires)
            {
                var signee = (await LireAsync(v2, "SELECT DATEDIFF(day, @jour, DCJDC_DATE) AS e, DCJDC_NUM_REPERTOIRE AS m FROM dbo.DECISION_JUDICIAIRE WHERE DCJDC_ID_DCJDC = @j", ("@jour", jour), ("@j", decision))).Single();
                await ExecuterSqlAsync(v3, "UPDATE pcol.Decision SET DateDecision = DATEADD(day, @e, CONVERT(date, GETDATE())), NumeroRepertoire = @m WHERE Id = @j", ("@e", signee["e"]), ("@m", signee["m"]), ("@j", decision));
            }
        // CE QUE L'AGENT A SAISI : la date d'une ligne, si ce n'est pas la date prevue ; les destinataires institutionnels qu'il a retires.
        var saisies = new Dictionary<string, string>();
        foreach (var (_, _, decision) in reeditee ? [] : paires)
        {
            var j = (await LireAsync(v2, "SELECT DCJDC_DATE, DCJDC_DATE_PREVUE FROM dbo.DECISION_JUDICIAIRE WHERE DCJDC_ID_DCJDC = @j", ("@j", decision))).Single();
            var rendue = ((DateTime)j["DCJDC_DATE"]!).Date;
            if (j["DCJDC_DATE_PREVUE"] is DateTime prevue && prevue.Date == rendue) continue;
            saisies[GesteEcran.Cle("Date de décision", decision.ToString(CultureInfo.InvariantCulture))] = DateTime.Today.AddDays((rendue - jour).Days).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            sortie.WriteLine($"  date saisie par l'agent : {(jour - rendue).Days} jour(s) avant la signature, prevue {(j["DCJDC_DATE_PREVUE"] is DateTime q ? $"{(jour - q.Date).Days}" : "non renseignee")}");
        }
        var retires = await LireAsync(v3, $"""
            SELECT DISTINCT RTRIM(di.DTINS_CODE) AS c FROM pcol.Decision AS j JOIN pcol.TypeDecision AS t ON t.Code = j.TypeDecision
            JOIN v2.CEP_EDITION AS ce ON ce.CEPED_CODE_EVE_PRO = t.TypeEvenement CROSS APPLY STRING_SPLIT(REPLACE(ce.CEPED_DESTI_MODE_ENVOI, ';', ','), ',') AS s
            JOIN v2.DESTINATAIRE_INSTITUTIONNEL AS di ON di.DTINS_TYPE = LTRIM(RTRIM(s.value)) AND di.DTINS_ACTIF = 1 WHERE j.Id IN ({string.Join(", ", paires.Select(p => p.Decision))})
            """);
        var gardes = (await LireAsync(v2, $"SELECT DISTINCT RTRIM(DMNED_VALEUR_ID_DESTINATAIRE) AS c FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMND IN ({string.Join(", ", paires.Select(p => p.Demande["DMND_ID_DMND"]))}) AND DMNED_CODE_ENTITE_DESTINATAIRE LIKE 'INST%'"))
            .Select(x => T(x, "c")).ToHashSet(StringComparer.Ordinal);
        if (retires.Select(x => T(x, "c")).Where(c => !gardes.Contains(c)).ToList() is { Count: > 0 } absents)
        {
            saisies["Destinataires retirés"] = string.Join(";", absents);
            sortie.WriteLine($"  destinataires retires par l'agent : {saisies["Destinataires retirés"]}");
        }
        var borne = (await LireAsync(v3, "SELECT ISNULL(MAX(DMND_ID_DMND), 0) AS d, (SELECT ISNULL(MAX(Id), 0) FROM pcol.Evenement) AS e FROM {DEMANDE}")).Single();

        // LE GESTE.
        using var http = new HttpClient { BaseAddress = new Uri(adresse), Timeout = TimeSpan.FromMinutes(5) };
        http.DefaultRequestHeaders.Add("X-RigV3-Compte", jeu.Compte);
        var ids = paires.Select(p => p.Decision.ToString(CultureInfo.InvariantCulture)).Distinct().ToArray();
        Task<HttpResponseMessage> Signer() => http.PostAsJsonAsync(RoutesEcransGeneres.GestesPour(jeu.Greffe, "PROC_ORDOSIGN"), new GesteEcran(TypeGeste.Agir, ids, saisies) { Nom = reeditee ? "Rééditer la sélection" : "Signer la sélection" },
            new JsonSerializerOptions(JsonSerializerDefaults.Web));
        var reponse = await Signer();
        var texte = System.Text.RegularExpressions.Regex.Unescape(await reponse.Content.ReadAsStringAsync());
        // Un destinataire que cette ordonnance ne vise pas (une maquette sous condition) n'est pas a retirer.
        while (System.Text.RegularExpressions.Regex.Match(texte, "« ([^»]+) » n'est destinataire d'aucune édition") is { Success: true } inutile && saisies.TryGetValue("Destinataires retirés", out var codes)
               && codes.Split(';') is var liste && liste.Contains(inutile.Groups[1].Value))
        {
            saisies["Destinataires retirés"] = string.Join(";", liste.Where(c => c != inutile.Groups[1].Value));
            reponse = await Signer();
            texte = System.Text.RegularExpressions.Regex.Unescape(await reponse.Content.ReadAsStringAsync());
        }
        sortie.WriteLine($"ORDOSIGN {idDemande} (validee le {jour:dd/MM/yyyy}, {ids.Length} decision(s)) : {(int)reponse.StatusCode}");
        sortie.WriteLine("  " + (texte.Length > 700 ? texte[..700] + "…" : texte));
        var neuves = await LireAsync(v3, "SELECT * FROM {DEMANDE} WHERE DMND_ID_DMND > @n AND DMND_CODE_PROSS = 'ORDOSIGN' ORDER BY DMND_ID_DMND", ("@n", borne["d"]));
        if (!reponse.IsSuccessStatusCode || neuves.Count == 0) { sortie.WriteLine($"  ORDOSIGN {idDemande} : REFUSEE par la V3"); return 1; }

        var ecarts = 0;
        if (mere)
        {
            var neuveMere = neuves.Single(n => n["DMND_ID_DMND_MERE"] is null);
            ecarts += await ComparerTablesAsync(v2, v3, d, neuveMere, [Meme("DEMANDE", "DMND_ID_DMND = @d", "DMND_ID_DMND")], jour, sortie);
        }
        foreach (var (fille, instance, decision) in paires)
        {
            var neuve = neuves.FirstOrDefault(n => n["DMND_ID_DMND_MERE"] is not null && T(n, "DMND_NUM_INDICATIF") == T(fille, "DMND_NUM_INDICATIF") && T(n, "DMND_NOM") == T(fille, "DMND_NOM"))
                        ?? neuves.FirstOrDefault(n => n["DMND_ID_DMND_MERE"] is not null && T(n, "DMND_NUM_INDICATIF") == T(fille, "DMND_NUM_INDICATIF"));
            if (neuve is null) { ecarts++; sortie.WriteLine($"  ECART DEMANDE : {T(fille, "DMND_ID_DMND")} ({T(fille, "DMND_NUM_INDICATIF")}) sans demande en V3"); continue; }
            ecarts += await ComparerTablesAsync(v2, v3, fille, neuve,
            [
                Meme("DEMANDE", "DMND_ID_DMND = @d", "DMND_ID_DMND"),
                Meme("DOSSIER_DEMANDE", "DSSDM_ID_DMND = @d", "DSSDM_CODE_SEQUENCEUR") with { V2 = "DSSDM_CODE_SEQUENCEUR FROM dbo.DOSSIER_DEMANDE WHERE DSSDM_ID_DMND = @d", V3 = "DSSDM_CODE_SEQUENCEUR FROM {DOSSIER_DEMANDE} WHERE DSSDM_ID_DMND = @d" },
            ], jour, sortie);
            const string colonnes = "SELECT DCJDC_DATE, DCJDC_NUM_REPERTOIRE, DCJDC_TYPE_DECISION, DCJDC_ETAT_REDACTION, DCJDC_ETAT_DIFFUSION, DCJDC_ETAT_STABILITE FROM";
            var (avant, apres) = ((await LireAsync(v2, $"{colonnes} dbo.DECISION_JUDICIAIRE WHERE DCJDC_ID_DCJDC = @j", ("@j", decision))).Single(), (await LireAsync(v3, $"{colonnes} {{DECISION_JUDICIAIRE}} WHERE DCJDC_ID_DCJDC = @j", ("@j", decision))).Single());
            var (retardV2, retardV3) = ((jour - ((DateTime)avant["DCJDC_DATE"]!).Date).Days, (DateTime.Today - ((DateTime)apres["DCJDC_DATE"]!).Date).Days);
            if (retardV2 != retardV3) { ecarts++; sortie.WriteLine($"  ECART DECISION_JUDICIAIRE.DCJDC_DATE : V2 « {retardV2} jour(s) avant la signature », V3 « {retardV3} »"); }
            var (minuteV2, minuteV3) = (T(avant, "DCJDC_NUM_REPERTOIRE"), T(apres, "DCJDC_NUM_REPERTOIRE"));
            // La minute porte l'annee et le quantieme de la date de decision (AAQQQ) : chacune, ceux de la sienne.
            bool DeSaDate(string minute, object? date) => minute.Length != 10 || minute[..5] == $"{(DateTime)date!:yy}{((DateTime)date).DayOfYear:000}";
            if (!reeditee && DeSaDate(minuteV2, avant["DCJDC_DATE"]) != DeSaDate(minuteV3, apres["DCJDC_DATE"])) { ecarts++; sortie.WriteLine($"  ECART DECISION_JUDICIAIRE.DCJDC_NUM_REPERTOIRE : V2 « {minuteV2} » du {avant["DCJDC_DATE"]:dd/MM/yyyy}, V3 « {minuteV3} » du {apres["DCJDC_DATE"]:dd/MM/yyyy}"); }
            if (minuteV2.Length != minuteV3.Length) { ecarts++; sortie.WriteLine($"  ECART DECISION_JUDICIAIRE.DCJDC_NUM_REPERTOIRE : V2 « {minuteV2} », V3 « {minuteV3} »"); }
            // Les evenements de la signature : ceux que ses courriers citent, et ceux du jour lies a eux.
            var evenementsV2 = await LireAsync(v2, """
                SELECT * FROM dbo.EVENEMENT_PROCEDURE WHERE EVNPR_SURVENU = 1 AND EVNPR_NUMERO_SOURCE IN (SELECT DMNED_VALEUR_ID_SOURCE FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMND = @d AND DMNED_CODE_ENTITE_SOURCE = 'EVT_PROC')
                ORDER BY EVNPR_CODE_EVE_PRO
                """, ("@d", fille["DMND_ID_DMND"]));
            var evenementsV3 = await LireAsync(v3, "SELECT * FROM {EVENEMENT_PROCEDURE} WHERE EVNPR_SURVENU = 1 AND EVNPR_ID_EVNPR > @e AND (EVNPR_ID_INSTN = @i OR EVNPR_NUMERO_SOURCE IN (SELECT DMNED_VALEUR_ID_SOURCE FROM v2.DEMANDE_EDITION WHERE DMNED_ID_DMND = @d AND DMNED_CODE_ENTITE_SOURCE = 'EVT_PROC')) ORDER BY EVNPR_CODE_EVE_PRO",
                ("@e", borne["e"]), ("@i", instance), ("@d", neuve["DMND_ID_DMND"]));
            if (evenementsV2.Count == 0) { sortie.WriteLine("  EVENEMENT_PROCEDURE : aucun courrier ne cite d'evenement en V2, non compare"); }
            else ecarts += await ComparerLignesAsync(v2, v3, jour, "EVENEMENT_PROCEDURE", evenementsV2, evenementsV3, sortie);
            _excuserEdition = (colonne, nee, ecrite) => ExcuserSignatureAsync(rigDev, colonne, nee, ecrite);
            try { ecarts += await ComparerEditionsAsync(v2, v3, fille, neuve, jour, sortie, ApresLaSignature); }
            finally { _excuserEdition = null; }
        }
        sortie.WriteLine($"  ORDOSIGN {idDemande} : {ecarts} ecart(s)");
        return ecarts == 0 ? 0 : 4;
    }
}
