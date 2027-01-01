using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Repetition;

/// <summary>
/// REJOUER UNE VRAIE INTEGRATION DE CREANCE (INTCREA) DANS LA V3 et comparer (lot 33 du plan-9ec7f16d, 24/12/2026).
/// L'AVANT : la creance recue du mandataire (CREANCE_TRANSITOIRE) redevient a integrer ; celle de la demande est celle du meme creancier integree au meme instant.
/// LE GESTE : « Integrer les creances selectionnees » par la route de l'ecran. Une contestation se rejoue AVEC SON LOT, comme l'agent l'a integree : RIG v2 ne convoque le debiteur qu'une fois
/// par lot (lot 37 du plan-9ec7f16d). Une contestation arrivee sans la date de son acte la recoit dans le champ de l'ecran, celle du jour, que RIG v2 lui ecrit.
/// COMPARES : la demande et ses dossiers ; pour une admission, la creance, son creancier et la transitoire ; pour une contestation, l'instance, ses parties, ses evenements et ses editions.
/// </summary>
internal static partial class RejouerFormalite
{
    /// <summary>Rend 0 sans ecart, 4 avec, 1 si la V3 refuse, 2 pour une demande ou un jeu inutilisable.</summary>
    internal static async Task<int> CreanceAsync(int idDemande, string adresse, string fichier, TextWriter sortie, string? source)
    {
        if (await OuvrirJeuAsync(fichier, sortie, source ?? CopieDuJeu(fichier)) is not { } jeu) return 2;
        await using var v2 = jeu.V2;
        await using var v3 = jeu.V3;
        var d = (await LireAsync(v2, "SELECT * FROM dbo.DEMANDE WHERE DMND_ID_DMND = @d AND DMND_CODE_PROSS = 'INTCREA' AND DMND_ETAT_DEMANDE = 'V'", ("@d", idDemande))).SingleOrDefault();
        if (d is null) { sortie.WriteLine($"Refuse : {idDemande} n'est pas une integration validee de la copie."); return 2; }
        var jour = Convert.ToDateTime(d["DMND_DATE_VALIDATION"], CultureInfo.InvariantCulture).Date;
        var nom = T(d, "DMND_NOM");
        var lot = nom.StartsWith("Contestations de", StringComparison.Ordinal) || nom.StartsWith("Admissions de", StringComparison.Ordinal);
        var contestation = nom.StartsWith("Contestation", StringComparison.Ordinal);
        // La demande du lot : elle encadre celles de ses creances (creee avant la premiere, validee juste apres la derniere). Lue dans la base entiere : la copie du jeu n'a que les demandes tirees.
        await using var entiere = new SqlConnection(source ?? Source);
        await entiere.OpenAsync();
        var duLot = lot ? d : !contestation ? null : (await LireAsync(entiere, "SELECT TOP (1) * FROM dbo.DEMANDE WHERE DMND_CODE_PROSS = 'INTCREA' AND DMND_ETAT_DEMANDE = 'V' AND DMND_NOM LIKE 'Contestations de%' " +
            "AND DMND_NUM_INDICATIF = LEFT(@p, 10) AND DMND_DATE_CREATION <= @c AND DMND_DATE_VALIDATION >= @v ORDER BY DMND_DATE_VALIDATION", ("@p", d["DMND_LES_NUMEROS"]), ("@c", d["DMND_DATE_CREATION"]), ("@v", d["DMND_DATE_VALIDATION"]))).SingleOrDefault();
        var creancier = nom[(nom.IndexOf("créance", StringComparison.Ordinal) + 7)..].Trim();
        var transitoires = duLot is not null
            ? await LireAsync(v2, "SELECT * FROM dbo.CREANCE_TRANSITOIRE WHERE CRTRA_NUM_PC = @p AND ISNULL(CRTRA_CREANCE_IS_CONTESTE, 0) = @k AND CRTRA_NATURE_ERREUR IS NULL AND CRTRA_DATE_INSERTION_RIG BETWEEN @c AND DATEADD(second, 10, @v) ORDER BY CRTRA_ID_CRTRA",
                ("@p", duLot["DMND_NUM_INDICATIF"]), ("@k", contestation), ("@c", duLot["DMND_DATE_CREATION"]), ("@v", duLot["DMND_DATE_VALIDATION"]))
            : [.. (await LireAsync(v2, "SELECT TOP (1) * FROM dbo.CREANCE_TRANSITOIRE WHERE CRTRA_NUM_PC = LEFT(@p, 10) AND CRTRA_DATE_INSERTION_RIG IS NOT NULL AND @n LIKE LEFT(LTRIM(CRTRA_NOM_CR), 200) + '%' " +
                "AND ABS(DATEDIFF(second, CRTRA_DATE_INSERTION_RIG, @c)) < 60 ORDER BY ABS(DATEDIFF(millisecond, CRTRA_DATE_INSERTION_RIG, @c))", ("@p", d["DMND_LES_NUMEROS"]), ("@c", d["DMND_DATE_CREATION"]), ("@n", creancier)))];
        if (transitoires.Count == 0) { sortie.WriteLine($"INTCREA {idDemande} ({nom}) : sa creance recue n'est plus dans RIG_DEV."); return 2; }
        // Le rang de la demande parmi celles du meme creancier dans le lot : un creancier y a parfois plusieurs creances.
        var rang = duLot is null || lot ? 0 : (await LireAsync(entiere, "SELECT DMND_ID_DMND FROM dbo.DEMANDE WHERE DMND_CODE_PROSS = 'INTCREA' AND DMND_NOM = @n AND DMND_DATE_CREATION BETWEEN @c AND @v AND LEFT(DMND_LES_NUMEROS, 10) = @p ORDER BY DMND_ID_DMND",
            ("@n", nom), ("@c", duLot["DMND_DATE_CREATION"]), ("@v", duLot["DMND_DATE_VALIDATION"]), ("@p", duLot["DMND_NUM_INDICATIF"]))).FindIndex(x => Convert.ToInt32(x["DMND_ID_DMND"], CultureInfo.InvariantCulture) == idDemande);
        var t = transitoires[0];
        var contestee = Vrai(t["CRTRA_CREANCE_IS_CONTESTE"]);
        var ids = transitoires.Select(x => T(x, "CRTRA_ID_CRTRA")).ToArray();

        // L'AVANT. Une creance dont la contestation a cree l'instance l'avait encore a creer.
        await ExecuterSqlAsync(v3, $"UPDATE pcol.CreanceRecue SET IntegreeLe = NULL, NatureErreur = NULL WHERE Id IN ({string.Join(",", ids)}); UPDATE pcol.Instance SET IdCreanceTransitoire = NULL WHERE IdCreanceTransitoire IN ({string.Join(",", ids)})");
        var borne = (await LireAsync(v3, "SELECT (SELECT ISNULL(MAX(DMND_ID_DMND), 0) FROM {DEMANDE}) AS d, (SELECT ISNULL(MAX(Id), 0) FROM pcol.Creance) AS c, (SELECT ISNULL(MAX(Id), 0) FROM pcol.Instance) AS i")).Single();

        using var http = new HttpClient { BaseAddress = new Uri(adresse), Timeout = TimeSpan.FromMinutes(20) };
        http.DefaultRequestHeaders.Add("X-RigV3-Compte", jeu.Compte);
        var ecarts = 0;
        sortie.WriteLine($"INTCREA {idDemande} ({(lot ? contestation ? "lot de contestations" : "lot d'admissions" : contestee ? "contestation" : "admission")}, validee le {jour:dd/MM/yyyy}, {ids.Length} creance(s))");
        // L'agent saisit la date de l'acte quand une creance du lot ne l'a pas ; saisie, elle vaut pour le lot (RIG v2 : _ReplaceDateActe). Un lot ou les deux se melent se date creance par creance.
        var saisies = new Dictionary<string, string>();
        // Le controle de la civilite « ND » date de 2026.6.6 (#1652) : l'agent d'alors integrait sans qu'on le lui demande.
        if (contestee && transitoires.Any(x => T(x, "CRTRA_CIVILITE_CR") == "ND" || T(x, "CRTRA_CIVILITE_MAND") == "ND")) saisies["Intégrer malgré une civilité ND"] = "oui";
        var sansDate = transitoires.Where(x => x["CRTRA_DATE_ACTE"] is null or DBNull).Select(x => T(x, "CRTRA_ID_CRTRA")).ToArray();
        if (contestee && sansDate.Length == ids.Length) saisies["Date de l'acte introductif (pour les contestations)"] = DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        else if (contestee && sansDate.Length > 0)
            await ExecuterSqlAsync(v3, $"UPDATE pcol.CreanceRecue SET DateActe = CONVERT(date, GETDATE()) WHERE Id IN ({string.Join(",", sansDate)})");
        // Ce que l'agent a laisse coche dans le tableau des editions, relu sur les demandes du lot : le debiteur, son dirigeant, ou aucun courrier.
        if (contestee && duLot is not null)
        {
            var destinataires = (await LireAsync(entiere, "SELECT DISTINCT ISNULL(e.DMNED_CODE_ENTITE_DESTINATAIRE, '') AS c FROM dbo.DEMANDE_EDITION AS e JOIN dbo.DEMANDE AS x ON x.DMND_ID_DMND = e.DMNED_ID_DMND WHERE x.DMND_CODE_PROSS = 'INTCREA' " +
                "AND x.DMND_NOM LIKE 'Contestation créance%' AND LEFT(x.DMND_LES_NUMEROS, 10) = @p AND x.DMND_DATE_CREATION BETWEEN @c AND @v", ("@p", duLot["DMND_NUM_INDICATIF"]), ("@c", duLot["DMND_DATE_CREATION"]), ("@v", duLot["DMND_DATE_VALIDATION"]))).Select(x => T(x, "c")).ToHashSet();
            if (destinataires.Count == 0) saisies["Sans aucune édition"] = "oui";
            else if (destinataires.Contains("DIR") != destinataires.Contains("PART_AVF")) saisies["Convocation du débiteur"] = destinataires.Contains("DIR") ? "Le dirigeant seul" : "Le débiteur seul";
            var siens = lot ? [] : (await LireAsync(v2, "SELECT DISTINCT DMNED_CODE_ENTITE_DESTINATAIRE AS c FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMND = @d", ("@d", idDemande))).Select(x => T(x, "c")).ToHashSet();
            if (siens.Contains("PART_D") != siens.Contains("PART_POD")) saisies["Convocation du créancier"] = siens.Contains("PART_POD") ? "Le mandataire seul" : "Le créancier seul";
            sortie.WriteLine($"  saisi : {string.Join(" ; ", saisies.Select(x => $"{x.Key} = {x.Value}"))}");
        }
        Task<HttpResponseMessage> Integrer() => http.PostAsJsonAsync(RoutesEcransGeneres.GestesPour(jeu.Greffe, "PROC_INTEGCREANCE"), new GesteEcran(TypeGeste.Agir, ids, saisies) { Nom = "Intégrer les créances sélectionnées" },
            new JsonSerializerOptions(JsonSerializerDefaults.Web));
        var reponse = await Integrer();
        var texte = System.Text.RegularExpressions.Regex.Unescape(await reponse.Content.ReadAsStringAsync());
        sortie.WriteLine($"  reponse {(int)reponse.StatusCode}");
        sortie.WriteLine("  " + (texte.Length > 4000 ? texte[..4000] + "…" : texte));
        var neuves = await LireAsync(v3, "SELECT * FROM {DEMANDE} WHERE DMND_ID_DMND > @n ORDER BY DMND_ID_DMND", ("@n", borne["d"]));
        if (!reponse.IsSuccessStatusCode || neuves.Count == 0) { sortie.WriteLine($"  INTCREA {idDemande} : REFUSEE par la V3"); return 1; }
        foreach (var n in neuves.Where(n => lot || T(n, "DMND_NOM").Equals(nom, StringComparison.OrdinalIgnoreCase) || T(n, "DMND_NOM").StartsWith("Contestations de", StringComparison.Ordinal) || T(n, "DMND_NOM").StartsWith("Admissions de", StringComparison.Ordinal))) sortie.WriteLine($"  demande de la V3 : {T(n, "DMND_CODE_PROSS")} « {T(n, "DMND_NOM")} » ({T(n, "DMND_NUM_INDICATIF")})");
        var debut = lot ? nom[..nom.IndexOf(" de ", StringComparison.Ordinal)] + " de" : nom[..nom.IndexOf(" créance", StringComparison.Ordinal)] + " ";
        var memeNom = neuves.Where(n => T(n, "DMND_CODE_PROSS") == "INTCREA" && T(n, "DMND_NOM").Equals(nom, StringComparison.OrdinalIgnoreCase)).ToList();
        var neuve = memeNom.ElementAtOrDefault(Math.Max(rang, 0)) ?? neuves.FirstOrDefault(n => T(n, "DMND_CODE_PROSS") == "INTCREA" && T(n, "DMND_NOM").StartsWith(debut, StringComparison.Ordinal));
        if (neuve is null) { sortie.WriteLine($"  ECART DEMANDE : aucune demande INTCREA « {debut}… » en V3"); sortie.WriteLine($"  INTCREA {idDemande} : {ecarts + 1} ecart(s)"); return 4; }

        // Les dossiers de la demande ; celui de l'evenement (2V) : une des deux convocations de la contestation. Laquelle ne se compare pas : RIG v2 le pose en fabriquant les courriers, et a editions
        // egales il a retenu l'une (6531368) ou l'autre (6531379) ; sur 433 premieres de lot depuis 2025, 289 fois celle du debiteur, 144 fois celle du creancier.
        static string Lien(string liens, string evenements) => $"DSSDM_CODE_SEQUENCEUR, CASE WHEN DSSDM_CODE_SEQUENCEUR = '2V' THEN (SELECT LEFT(EVNPR_CODE_EVE_PRO, 7) FROM {evenements} WHERE EVNPR_ID_EVNPR = TRY_CONVERT(int, DSSDM_VALEUR_SEQUENCEUR)) END AS EVENEMENT_LIE FROM {liens} WHERE DSSDM_ID_DMND = @d AND DSSDM_CODE_SEQUENCEUR IS NOT NULL";
        string[] rangs = ["CRNPC_NUM_ORDRE"]; // Le rang d'une creance est le nombre de creances de la procedure : celles arrivees depuis comptent.
        ecarts += await ComparerTablesAsync(v2, v3, d, neuve,
        [
            Meme("DEMANDE", "DMND_ID_DMND = @d", "DMND_ID_DMND"),
            Meme("DOSSIER_DEMANDE", "", "DSSDM_CODE_SEQUENCEUR") with { V2 = Lien("dbo.DOSSIER_DEMANDE", "dbo.EVENEMENT_PROCEDURE"), V3 = Lien(Cote("DOSSIER_DEMANDE"), Cote("EVENEMENT_PROCEDURE")) },
            Meme("FACTURE", "FACTU_NUM_DEMANDE = @n", "FACTU_NUMERO_FACTURE"), Meme("ARTICLE_UTILISE", "ARTUT_NUM_DEMANDE = @n", "ARTUT_CODE_ARTICLE"),
        ], jour, sortie);
        if (!contestee && !lot)
        {
            static string Montants(string p) => string.Join(" AND ", new[] { "ADMIS_PRIVI_ECHU", "ADMIS_PRIVI_NONECHU", "ADMIS_CHIRO_ECHU", "ADMIS_CHIRO_NONECHU" }.Select(m => $"ISNULL({p}{m}, 0) = ISNULL(t.CRTRA_{m}, 0)"));
            var avant = (await LireAsync(v2, $"""
                SELECT TOP (1) c.*, x.* FROM dbo.CREANCE_TRANSITOIRE AS t JOIN dbo.PROCEDURE_COLLECTIVE AS p ON p.PRCLL_NUM_PC = t.CRTRA_NUM_PC JOIN dbo.CREANCE_PC AS c ON c.CRNPC_ID_PRCLL = p.PRCLL_ID_PRCLL
                JOIN dbo.CREANCIER_PC AS x ON x.CREPC_ID_CREPC = c.CRNPC_ID_CREPC WHERE t.CRTRA_ID_CRTRA = @t AND LTRIM(RTRIM(x.CREPC_NOM)) = LTRIM(RTRIM(t.CRTRA_NOM_CR)) AND {Montants("c.CRNPC_")}
                ORDER BY CASE WHEN ISNULL(c.CRNPC_ADMIS_CHIRO_PROVISIONNEL, 0) = ISNULL(t.CRTRA_ADMIS_CHIRO_PROVISIONNEL, 0) AND ISNULL(c.CRNPC_ADMIS_PRIVI_PROVISIONNEL, 0) = ISNULL(t.CRTRA_ADMIS_PRIVI_PROVISIONNEL, 0) THEN 0 ELSE 1 END, c.CRNPC_ID_CRNPC
                """, ("@t", ids[0]))).SingleOrDefault();
            var apres = (await LireAsync(v3, "SELECT TOP (1) CREANCE_PC.*, n.IdMandataire AS CREPC_ID_MNDTR, n.IdAdresse AS CREPC_ID_ADRBS, n.Civilite AS CREPC_CIVILITE, n.Denomination AS CREPC_NOM, n.Siren AS CREPC_SIREN, n.ReferencesCreancier AS CREPC_REFERENCES, " +
                "n.ReferencesMandataire AS CREPC_REFERENCES_MAND, n.ModePresentation AS CREPC_MODE_PRESENTATION FROM {CREANCE_PC} JOIN pcol.CreanceNommee AS n ON n.Id = CRNPC_ID_CRNPC WHERE CRNPC_ID_CRNPC > @c ORDER BY CRNPC_ID_CRNPC", ("@c", borne["c"]))).SingleOrDefault();
            if (avant is null) sortie.WriteLine("  CREANCE_PC : la creance de RIG v2 a change depuis (montants ou creancier) : non comparee");
            else if (apres is null) { ecarts++; sortie.WriteLine("  ECART CREANCE_PC : 1 ligne(s) en V2, 0 en V3"); }
            else
            {
                foreach (var r in rangs) avant.Remove(r);
                // La reference du mandataire ne passe au creancier que depuis octobre 2025 (RIG_DEV : vide 981 fois sur 981 d'octobre 2024 a septembre 2025, 3 fois sur 296 ensuite ; IntegrationCreances.cs:186).
                if (jour < new DateTime(2025, 11, 1) && T(avant, "CREPC_REFERENCES_MAND").Length == 0 && T(apres, "CREPC_REFERENCES_MAND") == T(t, "CRTRA_REF_MAND") && avant.Remove("CREPC_REFERENCES_MAND"))
                    sortie.WriteLine("  EXCUSE CREANCE_PC.CREPC_REFERENCES_MAND : RIG v2 ne recopie la reference du mandataire que depuis octobre 2025");
                ecarts += await ComparerLignesAsync(v2, v3, jour, "CREANCE_PC", [avant], [apres], sortie);
            }
            var apresT = (await LireAsync(v3, "SELECT * FROM {CREANCE_TRANSITOIRE} WHERE CRTRA_ID_CRTRA = @t", ("@t", ids[0]))).Single();
            ecarts += await ComparerLignesAsync(v2, v3, jour, "CREANCE_TRANSITOIRE", [t], [apresT], sortie);
        }
        else if (contestee && !lot)
        {
            var i2 = (await LireAsync(v2, "SELECT * FROM dbo.INSTANCE WHERE INSTN_NUM_ROLE = @r", ("@r", d["DMND_NUM_INDICATIF"]))).FirstOrDefault();
            var i3 = (await LireAsync(v3, "SELECT * FROM {INSTANCE} WHERE INSTN_ID_INSTN > @i AND INSTN_NUM_ROLE = @r ORDER BY INSTN_ID_INSTN", ("@i", borne["i"]), ("@r", neuve["DMND_NUM_INDICATIF"]))).FirstOrDefault();
            if (i2 is null) sortie.WriteLine("  INSTANCE : supprimee depuis de RIG_DEV, non comparee");
            else if (i3 is null) { ecarts++; sortie.WriteLine("  ECART INSTANCE : 1 ligne(s) en V2, 0 en V3"); }
            else
            {
                // L'etat, la date de mise a jour et le repertoire suivent la vie de l'instance ; la jonction, la note aussi.
                foreach (var c in i2.Keys.Where(c => c.Contains("ETAT", StringComparison.Ordinal) || c.Contains("DATE_MAJ", StringComparison.Ordinal) || c.Contains("EXPERIAN", StringComparison.Ordinal) || c.Contains("JONCTION", StringComparison.Ordinal) || c is "INSTN_NUM_REP_GENERAL" or "INSTN_NUM_ROLE").ToList()) i2.Remove(c);
                // Le nom courant etait remplace par le creancier seul ; RIG v2 2026.6.6 garde le nom calcule, « creancier # debiteur » (IntegrationCreances.cs:235, :305).
                if (T(i3, "INSTN_NOM_COURANT").StartsWith(T(i2, "INSTN_NOM_COURANT") + " # ", StringComparison.Ordinal) && i2.Remove("INSTN_NOM_COURANT"))
                    sortie.WriteLine("  EXCUSE INSTANCE.INSTN_NOM_COURANT : RIG v2 garde « creancier # debiteur » depuis 2026.6.6");
                ecarts += await ComparerLignesAsync(v2, v3, jour, "INSTANCE", [i2], [i3], sortie);
                var parties = await LireAsync(v2, "SELECT * FROM dbo.PARTIE WHERE PRT_ID_INSTN = @i ORDER BY PRT_QUALIF_PARTIE, PRT_NUM_ORDRE", ("@i", i2["INSTN_ID_INSTN"]));
                // L'integration ne presente jamais le debiteur par un avocat (IntegrationCreances.cs:281 : le demandeur seul) ; RIG_DEV : les 508 debiteurs « RA » depuis 2025 ont un avocat constitue depuis.
                foreach (var p in parties.Where(p => T(p, "PRT_QUALIF_PARTIE") == "F" && T(p, "PRT_MODE_PRESENTATION") == "RA" && T(p, "PRT_ID_MNDTR_POS").Length > 0))
                {
                    p.Remove("PRT_MODE_PRESENTATION");
                    sortie.WriteLine("  EXCUSE PARTIE.PRT_MODE_PRESENTATION : l'avocat du debiteur s'est constitue apres l'integration");
                }
                ecarts += await ComparerLignesAsync(v2, v3, jour, "PARTIE", parties,
                    await LireAsync(v3, "SELECT * FROM {PARTIE} WHERE PRT_ID_INSTN = @i ORDER BY PRT_QUALIF_PARTIE, PRT_NUM_ORDRE", ("@i", i3["INSTN_ID_INSTN"])), sortie);
                ecarts += await ComparerLignesAsync(v2, v3, jour, "EVENEMENT_PROCEDURE", await LireAsync(v2, "SELECT * FROM dbo.EVENEMENT_PROCEDURE WHERE EVNPR_ID_INSTN = @i AND EVNPR_SURVENU = 1 AND CONVERT(date, EVNPR_DATE) = @j ORDER BY EVNPR_CODE_EVE_PRO", ("@i", i2["INSTN_ID_INSTN"]), ("@j", jour)),
                    await LireAsync(v3, "SELECT * FROM {EVENEMENT_PROCEDURE} WHERE EVNPR_ID_INSTN = @i AND EVNPR_SURVENU = 1 ORDER BY EVNPR_CODE_EVE_PRO", ("@i", i3["INSTN_ID_INSTN"])), sortie);
            }
        }
        ecarts += await ComparerEditionsAsync(v2, v3, d, neuve, jour, sortie, ApresLaSignature);
        sortie.WriteLine($"  INTCREA {idDemande} : {ecarts} ecart(s)");
        return ecarts == 0 ? 0 : 4;
    }
}
