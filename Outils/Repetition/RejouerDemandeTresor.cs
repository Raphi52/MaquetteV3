using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Repetition;

/// <summary>
/// REJOUER UNE VRAIE DEMANDE D'ORDONNANCE AU TRESOR (OTPG) DANS LA V3 et comparer (lot 25 du plan-30d57fd7, 01/01/2027). RIG v2 laisse une demande par geste : la creation et une fille par PC,
/// le retrait, l'annulation, la reedition. Le compte de chaque PC est remis comme ce jour-la (les ecritures que l'ordonnance demandait, au payeur TPG), la demande est creee, puis le geste de la
/// demande tiree est joue. COMPARES : la demande, ce qu'elle concerne, son affaire ; pour une PC, son instance, ses parties, sa decision, ses evenements, son montant et ses editions.
/// </summary>
internal static partial class RejouerFormalite
{
    /// <summary>Rend 0 sans ecart, 4 avec, 1 si la V3 refuse, 2 pour une demande ou un jeu inutilisable.</summary>
    internal static async Task<int> TresorAsync(int idDemande, string adresse, string fichier, TextWriter sortie, string? source)
    {
        if (await OuvrirJeuAsync(fichier, sortie, source ?? CopieDuJeu(fichier)) is not { } jeu) return 2;
        await using var v2 = jeu.V2;
        await using var v3 = jeu.V3;
        await using var origine = new SqlConnection(Source);   // les ecritures de l'ordonnance (TPG_ECRITURE) : la copie ne les a pas
        await origine.OpenAsync();
        var d = (await LireAsync(v2, "SELECT * FROM dbo.DEMANDE WHERE DMND_ID_DMND = @d AND DMND_CODE_PROSS = 'OTPG' AND DMND_ETAT_DEMANDE = 'V'", ("@d", idDemande))).SingleOrDefault();
        if (d is null) { sortie.WriteLine($"OTPG {idDemande} : pas une demande validee de la copie."); return 2; }
        var (nom, mere) = (T(d, "DMND_NOM"), d["DMND_ID_DMND_MERE"] is int m ? m : idDemande);
        var jour = Convert.ToDateTime(d["DMND_DATE_VALIDATION"], CultureInfo.InvariantCulture).Date;
        var (reedition, retrait, annulation) = (nom.StartsWith("Réédition", StringComparison.Ordinal), nom.StartsWith("Retrait", StringComparison.Ordinal), nom.StartsWith("Annulation", StringComparison.Ordinal));
        var fille = T(d, "DMND_NUM_INDICATIF").Length > 0;
        var liberee = fille && !T(d, "DMND_LES_NUMEROS").Contains(T(d, "DMND_NUM_INDICATIF"), StringComparison.Ordinal);

        // Les PC de la demande : celles de ses filles, ou celles que le nom d'une reedition ou d'un retrait cite.
        var filles = await LireAsync(v2, "SELECT f.DMND_NOM, f.DMND_NUM_INDICATIF, s.DSSDM_VALEUR_SEQUENCEUR AS pc FROM dbo.DEMANDE AS f JOIN dbo.DOSSIER_DEMANDE AS s ON s.DSSDM_ID_DMND = f.DMND_ID_DMND AND s.DSSDM_CODE_SEQUENCEUR = '2P' "
            + "WHERE f.DMND_ID_DMND_MERE = @m ORDER BY f.DMND_ID_DMND", ("@m", mere));
        var cites = Regex.Matches(nom, @"\b\d{4}RJ\d{4}\b").Select(x => x.Value).ToList();
        var pcs = new List<Dictionary<string, object?>>();
        foreach (var p in await LireAsync(v3, "SELECT Id, RTRIM(NumeroProcedure) AS Num, IdClient AS Client FROM pcol.ProcedureCollective"))
            if (filles.Count > 0 && !retrait ? filles.Any(f => T(f, "pc") == T(p, "Id")) : cites.Contains(T(p, "Num"))) pcs.Add(p);
        if (pcs.Count == 0 || pcs.Exists(p => p["Client"] is null)) { sortie.WriteLine($"OTPG {idDemande} (« {nom} ») : ses PC ou leur compte ne sont pas dans le jeu."); return 2; }

        // Les reglages du jour de la demande : le demandeur (le nom de la fille : « PC ... - demandeur # debiteur ») et la sorte d'ordonnance.
        if (filles.Select(f => Regex.Match(T(f, "DMND_NOM"), @"PC \S+ - (.+?) # ")).FirstOrDefault(x => x.Success) is { } demandeur)
            await ExecuterSqlAsync(v3, "UPDATE soc.Reglage SET Valeur = @v WHERE Code = 'ORDOTPG_NOM_DEMANDEUR'", ("@v", demandeur.Groups[1].Value));
        if (filles.Count > 0) await ExecuterSqlAsync(v3, "UPDATE soc.Reglage SET Valeur = @v WHERE Code = 'ORDOTPG_TYPE_INSTN'", ("@v", filles.Exists(f => T(f, "DMND_NUM_INDICATIF").Contains("JC", StringComparison.Ordinal)) ? "JC" : "OP"));

        var tpg = (await LireAsync(v3, "SELECT TOP (1) Id FROM fac.PayeurNomme WHERE Abrege = 'TPG' ORDER BY Id")).Single()["Id"];
        var ordonnances = await LireAsync(origine, "SELECT o.* FROM dbo.TPG_ORDONNANCE AS o JOIN dbo.TPG_DEMANDE_TRESOR AS t ON t.TPGDT_ID_TPGDT = o.TPGOR_ID_TPGDT WHERE t.TPGDT_ID_DMND_MERE = @m", ("@m", mere));
        foreach (var p in pcs)
        {
            await ExecuterSqlAsync(v3, """
                UPDATE fac.DemandeTresor SET Etat = 'A' WHERE Etat IN ('E', 'T') AND Id IN (SELECT IdDemandeTresor FROM fac.LigneDemandeTresor WHERE IdProcedure = @pc);
                UPDATE fac.Facture SET IdPayeur = @t, DateDemandeTresor = NULL WHERE IdClient = @c;
                UPDATE fac.Ventilation SET IdPayeur = @t, DateDemandeTresor = '19000101' WHERE IdClient = @c;
                """, ("@pc", p["Id"]), ("@c", p["Client"]), ("@t", tpg));
            if (ordonnances.Find(o => T(o, "TPGOR_ID_PRCLL") == T(p, "Id")) is not { } ordo) continue;
            var ecritures = await LireAsync(origine, "SELECT * FROM dbo.TPG_ECRITURE WHERE TPGEC_ID_TPGOR = @o", ("@o", ordo["TPGOR_ID_TPGOR"]));
            if (ecritures.Count == 0) continue;
            await ExecuterSqlAsync(v3, "UPDATE fac.Facture SET DateDemandeTresor = '19000101' WHERE IdClient = @c", ("@c", p["Client"]));
            foreach (var (c, v) in ecritures.SelectMany(e => e).Where(x => x.Value is not null && x.Key is not ("TPGEC_ID_TPGEC" or "TPGEC_ID_TPGOR")))
                if (c.Contains("FACTU", StringComparison.Ordinal)) await ExecuterSqlAsync(v3, "UPDATE fac.Facture SET DateDemandeTresor = NULL WHERE NumeroFacture = @v AND IdClient = @c", ("@v", v), ("@c", p["Client"]));
                else if (c.Contains("VENTI", StringComparison.Ordinal)) await ExecuterSqlAsync(v3, "UPDATE fac.Ventilation SET DateDemandeTresor = NULL WHERE Id = @v AND IdClient = @c", ("@v", v), ("@c", p["Client"]));
        }
        var decision = (await LireAsync(origine, "SELECT TOP (1) j.DCJDC_ID_GRASS AS g, j.DCJDC_ID_JUG AS j, j.DCJDC_DATE_PREVUE AS le FROM dbo.DEMANDE AS f JOIN dbo.DOSSIER_DEMANDE AS s ON s.DSSDM_ID_DMND = f.DMND_ID_DMND "
            + "AND s.DSSDM_CODE_SEQUENCEUR = '2W' JOIN dbo.DECISION_JUDICIAIRE AS j ON j.DCJDC_ID_DCJDC = TRY_CONVERT(int, s.DSSDM_VALEUR_SEQUENCEUR) WHERE f.DMND_ID_DMND_MERE = @m ORDER BY f.DMND_ID_DMND", ("@m", mere))).FirstOrDefault();
        async Task<string> Abrege(string table, object? id) => (await LireAsync(v3, $"SELECT TOP (1) Abrege FROM {table} WHERE EstActif = 1 ORDER BY CASE WHEN Id = @i THEN 0 ELSE 1 END, Id", ("@i", id ?? 0))).Select(x => T(x, "Abrege")).FirstOrDefault() ?? "";
        var valeurs = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Greffier signataire"] = await Abrege("ref.GreffierAssermente", decision?["g"]), ["Juge affecté"] = await Abrege("pcol.Juge", decision?["j"]),
            ["Date prévue"] = Jj(DateTime.Today.AddDays(decision?["le"] is DateTime le ? (le.Date - jour).Days : 15)), ["Récapitulatif détaillé"] = "oui",
        };

        using var http = new HttpClient { BaseAddress = new Uri(adresse), Timeout = TimeSpan.FromMinutes(5) };
        http.DefaultRequestHeaders.Add("X-RigV3-Compte", jeu.Compte);
        async Task<bool> Jouer(string geste, string[] ids, Dictionary<string, string> saisies)
        {
            var reponse = await http.PostAsJsonAsync(RoutesEcransGeneres.GestesPour(jeu.Greffe, "PROC_ORDOTPG"), new GesteEcran(TypeGeste.Agir, ids, saisies) { Nom = geste }, new JsonSerializerOptions(JsonSerializerDefaults.Web));
            var texte = Regex.Unescape(await reponse.Content.ReadAsStringAsync());
            sortie.WriteLine($"  {geste} : {(int)reponse.StatusCode} {(texte.Length > 400 ? texte[..400] + "…" : texte)}");
            return reponse.IsSuccessStatusCode;
        }
        var borne = (await LireAsync(v3, "SELECT ISNULL(MAX(Id), 0) AS d FROM rcs.Demande")).Single()["d"];
        sortie.WriteLine($"OTPG {idDemande} (« {nom} », {pcs.Count} PC, validee le {jour:dd/MM/yyyy})");
        if (!await Jouer("Créer la demande", [.. pcs.Select(p => "pc:" + T(p, "Client"))], valeurs)) { sortie.WriteLine($"  OTPG {idDemande} : REFUSEE par la V3"); return 1; }
        var tresor = T((await LireAsync(v3, "SELECT MAX(Id) AS i FROM fac.DemandeTresor")).Single(), "i");
        var laPc = fille ? (await LireAsync(v2, "SELECT DSSDM_VALEUR_SEQUENCEUR AS v FROM dbo.DOSSIER_DEMANDE WHERE DSSDM_ID_DMND = @d AND DSSDM_CODE_SEQUENCEUR = '2P'", ("@d", idDemande))).Select(x => T(x, "v")).Single() : T(pcs[0], "Id");
        var ligne = (await LireAsync(v3, "SELECT Id, TotalDemande FROM fac.LigneDemandeTresor WHERE IdDemandeTresor = @t AND IdProcedure = @p", ("@t", tresor), ("@p", laPc))).Single();
        var suite = reedition ? await Jouer("Rééditer les documents", ["d:" + tresor], new() { ["Récapitulatif détaillé"] = "oui" })
            : retrait ? await Jouer("Retirer de la demande", ["o:" + T(ligne, "Id")], [])
            : !annulation && !liberee || await Jouer("Annuler la demande", ["d:" + tresor], []);
        if (!suite) { sortie.WriteLine($"  OTPG {idDemande} : REFUSEE par la V3"); return 1; }
        var neuve = (await LireAsync(v3, "SELECT * FROM {DEMANDE} WHERE DMND_ID_DMND > @n AND DMND_CODE_PROSS = 'OTPG' ORDER BY DMND_ID_DMND", ("@n", borne)))
            .Find(x => fille ? T(x, "DMND_NUM_INDICATIF").Length > 0 && T(x, "DMND_LES_NUMEROS").Contains(T(pcs.Find(p => T(p, "Id") == laPc)!, "Num"), StringComparison.Ordinal)
                : T(x, "DMND_NOM").StartsWith(nom[..8], StringComparison.Ordinal));
        if (neuve is null) { sortie.WriteLine($"  ECART : la V3 n'a pas ecrit la demande « {nom} »\n  OTPG {idDemande} : 1 ecart(s)"); return 4; }

        _excuserAffaire = (colonne, p, _, _) => colonne switch
        {
            "DMND_NOM" when liberee && !p.StartsWith("Instance", StringComparison.Ordinal) => "RIG v2 a reecrit la fille de sa memoire apres l'avoir renommee : le role est retire, le nom est revenu",
            _ => null,
        };
        int ecarts, textes = 0;
        try
        {
            // L'instance supprimee : RIG v2 laisse ses liens dans le vide (pas de cle etrangere), la V3 retire ceux dont l'objet n'existe plus.
            List<Table> tables = [Meme("DEMANDE", "DMND_ID_DMND = @d", "DMND_ID_DMND"), Meme("DOSSIER_DEMANDE", "DSSDM_ID_DMND = @d" + (liberee ? " AND DSSDM_CODE_SEQUENCEUR NOT IN ('2J', '2V', '2W')" : ""), "DSSDM_CODE_SEQUENCEUR"),
                Meme("AFFAIRE", "AFFRE_ID_AFFRE = (SELECT DMND_ID_AFFRE FROM {DEMANDE} WHERE DMND_ID_DMND = @d)", "AFFRE_ID_AFFRE")];
            if (fille && !liberee)
            {
                const string instance = "(SELECT CAST(DSSDM_VALEUR_SEQUENCEUR AS int) FROM {DOSSIER_DEMANDE} WHERE DSSDM_ID_DMND = @d AND DSSDM_CODE_SEQUENCEUR = '2J')";
                tables.AddRange([Meme("INSTANCE", $"INSTN_ID_INSTN = {instance}", "INSTN_ID_INSTN"), Meme("PARTIE", $"PRT_ID_INSTN = {instance}", "PRT_QUALIF_PARTIE, PRT_NUM_ORDRE"),
                    Meme("DECISION_JUDICIAIRE", $"DCJDC_ID_INSTN = {instance}", "DCJDC_NUM_ORDRE"), Meme("EVENEMENT_PROCEDURE", $"EVNPR_ID_INSTN = {instance}", "EVNPR_NUM_ORDRE")]);
            }
            ecarts = await ComparerTablesAsync(v2, v3, d, neuve, [.. tables], jour, sortie);
            if (fille && ordonnances.Find(o => T(o, "TPGOR_ID_PRCLL") == laPc) is { } celle)
            {
                var (avant, apres) = (Convert.ToDecimal(celle["TPGOR_TOTAL_DEMANDE"], CultureInfo.InvariantCulture), Convert.ToDecimal(ligne["TotalDemande"], CultureInfo.InvariantCulture));
                if (avant == apres) sortie.WriteLine($"  TPG_ORDONNANCE : {apres:0.00} demandes des deux cotes");
                else { ecarts++; sortie.WriteLine($"  ECART TPG_ORDONNANCE.TPGOR_TOTAL_DEMANDE : V2 « {avant:0.00} », V3 « {apres:0.00} »"); }
            }
            if (fille)
            {
                // Les documents d'une reedition s'ajoutent a la meme demande : seule la premiere generation est celle de la creation.
                var reedites = await LireAsync(v2, "SELECT COUNT(*) AS n FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMND = @d AND DMNED_DATE_CREATION > DATEADD(MINUTE, 2, (SELECT MIN(DMNED_DATE_CREATION) FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMND = @d))", ("@d", idDemande));
                if (T(reedites[0], "n") != "0")
                {
                    await ExecuterSqlAsync(v2, "DELETE FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMND = @d AND DMNED_DATE_CREATION > DATEADD(MINUTE, 2, (SELECT MIN(DMNED_DATE_CREATION) FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMND = @d))", ("@d", idDemande));
                    sortie.WriteLine($"  {T(reedites[0], "n")} edition(s) d'une reedition, hors de la creation");
                }
                ecarts += await ComparerEditionsAsync(v2, v3, d, neuve, jour, sortie, ApresLaSignature);
                // Le texte de chaque document : meme modele, meme destinataire, dans l'ordre de creation.
                const string imprimes = "SELECT DMNED_CODE_MAQUETTE AS q, DMNED_LIBELLE_DOCUMENT AS l, DMNED_VALEUR_ID_DESTINATAIRE AS i, DMNED_NUM_DOCUMENT_EDITION AS n FROM {DEMANDE_EDITION} WHERE DMNED_ID_DMND = @d ORDER BY DMNED_ID_DMNED";
                var apresEux = await LireAsync(v3, imprimes, ("@d", neuve["DMND_ID_DMND"]));
                foreach (var e in await LireAsync(v2, imprimes, ("@d", idDemande)))
                    if (apresEux.Find(x => GreffeDuModele.Replace(T(x, "q"), "") == GreffeDuModele.Replace(T(e, "q"), "") && T(x, "i") == T(e, "i")) is { } memeDocument)
                    {
                        apresEux.Remove(memeDocument);
                        textes += await ComparerTexteAsync(v3, T(e, "l"), T(e, "n"), T(memeDocument, "n"), jour, sortie);
                    }
            }
        }
        finally { _excuserAffaire = null; }
        sortie.WriteLine($"  OTPG {idDemande} : {ecarts} ecart(s), {textes} document(s) au texte different");
        return ecarts == 0 ? 0 : 4;
    }
}
