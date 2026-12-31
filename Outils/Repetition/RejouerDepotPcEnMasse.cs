using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Repetition;

/// <summary>
/// REJOUER UN VRAI DEPOT PC EN MASSE (DEPPCM) DANS LA V3 et comparer (lot 23 du plan-30d57fd7, 31/12/2026).
/// Une demande DEPPCM de RIG v2 est une ETAPE du lot : sa procedure, son evenement et son depot, fille de la demande du lot. L'ecran la rejoue seule, sans identifiant de lot : la demande du lot
/// et sa liste (LDEPPCM) naissent avec elle. L'AVANT : l'evenement de RIG v2 et l'evenement a venir qu'il a cree sont mis de cote. LA SAISIE : le numero de PC, le code, la date, l'organe
/// deposant a qui le certificat a ete adresse, « Sans facture » quand RIG v2 n'a facture aucun article.
/// COMPARES : la demande fille et ce qu'elle concerne, son arrivee, l'evenement et le depot, la facture et ses articles, ses editions ; de la demande du lot, sa liste.
/// </summary>
internal static partial class RejouerFormalite
{
    /// <summary>Rend 0 sans ecart, 4 avec, 1 si la V3 refuse, 2 pour une demande ou un jeu inutilisable.</summary>
    internal static async Task<int> DepotPcEnMasseAsync(int idDemande, string adresse, string fichier, TextWriter sortie, string? source)
    {
        if (await OuvrirJeuAsync(fichier, sortie, source ?? CopieDuJeu(fichier)) is not { } jeu) return 2;
        await using var v2 = jeu.V2;
        await using var v3 = jeu.V3;
        await using var rigDev = new SqlConnection(Source);
        await rigDev.OpenAsync();
        var d = (await LireAsync(v2, "SELECT * FROM dbo.DEMANDE WHERE DMND_ID_DMND = @d AND DMND_CODE_PROSS = 'DEPPCM' AND DMND_ETAT_DEMANDE = 'V' AND DMND_ID_DMND_MERE IS NOT NULL", ("@d", idDemande))).SingleOrDefault();
        var depot = (await LireAsync(rigDev, "SELECT p.* FROM dbo.DEPOT_PC AS p JOIN dbo.DOSSIER_DEMANDE ON DSSDM_CODE_SEQUENCEUR = '2D' AND TRY_CONVERT(int, DSSDM_VALEUR_SEQUENCEUR) = DPTPC_ID_DPTPC WHERE DSSDM_ID_DMND = @d", ("@d", idDemande))).FirstOrDefault();
        var evenement = depot is null ? null : (await LireAsync(rigDev, "SELECT * FROM dbo.EVENEMENT_PROCEDURE WHERE EVNPR_ID_EVNPR = @e", ("@e", depot["DPTPC_ID_EVNPR"]))).SingleOrDefault();
        if (d is null || depot is null || evenement?["EVNPR_ID_PRCLL"] is not int pc) { sortie.WriteLine($"Refuse : {idDemande} n'est pas une etape de depot en masse, avec son depot."); return 2; }
        var jour = Convert.ToDateTime(d["DMND_DATE_VALIDATION"], CultureInfo.InvariantCulture).Date;
        var procedure = (await LireAsync(rigDev, "SELECT PRCLL_NUM_PC FROM dbo.PROCEDURE_COLLECTIVE WHERE PRCLL_ID_PRCLL = @p", ("@p", pc))).Single();

        await MettreDeCoteAsync(v3, evenement);
        // L'evenement a venir que celui-ci a cree : le rejeu cree le sien.
        foreach (var futur in await LireAsync(rigDev, "SELECT * FROM dbo.EVENEMENT_PROCEDURE WHERE EVNPR_ID_PRCLL = @p AND EVNPR_ID_EVNPR > @e AND ISNULL(EVNPR_SURVENU, 0) = 0 AND EVNPR_ID_EVNPR <= @e + 3", ("@p", pc), ("@e", evenement["EVNPR_ID_EVNPR"])))
            await MettreDeCoteAsync(v3, futur);
        await RemettreAvantAsync(v2, v3, d, "", pc, sortie);

        var valeurs = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [GesteEcran.Cle("Numéro de PC", "Numéro de PC")] = T(procedure, "PRCLL_NUM_PC"),
            [GesteEcran.Cle("Événement", "Code événement")] = T(evenement, "EVNPR_CODE_EVE_PRO"),
            [GesteEcran.Cle("Événement", "Date")] = Decalee(evenement["EVNPR_DATE"], jour),
        };
        if (!(await LireAsync(v3, "SELECT R_CODEEVEPRO_CATEGORIE_DEPOT AS c FROM v2.CODE_EVE_PRO WHERE R_CODEEVEPRO_VALEUR = @c", ("@c", evenement["EVNPR_CODE_EVE_PRO"]))).Any(c => T(c, "c").Length > 0))
            valeurs[GesteEcran.Cle("Événement", "Catégorie de dépôt")] = T(depot, "DPTPC_CATEGORIE_DEPOT");
        var certificat = (await LireAsync(rigDev, "SELECT DMNED_CODE_ENTITE_DESTINATAIRE AS c, TRY_CONVERT(int, DMNED_VALEUR_ID_DESTINATAIRE) AS m FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMND = @d AND DMNED_CODE_ENTITE_SOURCE = 'DEPOT_PC'", ("@d", idDemande))).FirstOrDefault();
        if (certificat is null) valeurs[GesteEcran.Cle("Événement", "Sans certificat de dépôt")] = "oui";
        else if (certificat["m"] is { } mandataire && (await LireAsync(v3, "SELECT Abrege FROM pcol.MandataireNomme WHERE Id = @m", ("@m", mandataire))).FirstOrDefault() is { } organe)
        {
            // Sa mission a pris fin depuis : il etait en fonction ce jour-la.
            await ExecuterSqlAsync(v3, "UPDATE pcol.MandataireDesigne SET EstMissionTerminee = 0 WHERE IdProcedure = @p AND IdMandataireJudiciaire = @m AND FonctionOrgane = @f", ("@p", pc), ("@m", mandataire), ("@f", certificat["c"]));
            valeurs[GesteEcran.Cle("Événement", "Déposant de la pièce numérisée")] = $"{T(certificat, "c")} {T(organe, "Abrege")}";
        }
        if (await PubliciteDeAsync(evenement["EVNPR_ID_EVNPR"]) is { } jal && T(jal, "j").Length > 0) valeurs[GesteEcran.Cle("Événement", "Journal d'annonces légales")] = T(jal, "j");
        var articles = await LireAsync(v2, "SELECT * FROM dbo.ARTICLE_UTILISE WHERE ARTUT_NUM_DEMANDE = @n", ("@n", d["DMND_NUM_DEMANDE"]));
        // Le forfait et le client de ce jour-la, que la facture prouve ; sans facture, une procedure au forfait le reste, une autre a eu sa case « Facturer » decochee.
        if (articles.Count > 0)
        {
            await ExecuterSqlAsync(v3, "UPDATE pcol.ProcedureCollective SET EstAuForfait = 0 WHERE Id = @p", ("@p", pc));
            await ExecuterSqlAsync(v3, "UPDATE fac.Client SET Statut = 'A' WHERE Statut <> 'A' AND Id IN (SELECT FACTU_ID_CLIEN FROM v2.FACTURE WHERE FACTU_NUM_DEMANDE = @n)", ("@n", d["DMND_NUM_DEMANDE"]));
        }
        else if (Environment.GetEnvironmentVariable("RIGV3_REJEU_SANS_CHOIX") != "1") valeurs[GesteEcran.Cle("Facturation", "Sans facture")] = "oui";

        var borne = (await LireAsync(v3, "SELECT (SELECT MAX(DMND_ID_DMND) FROM {DEMANDE}) AS d, (SELECT MAX(Id) FROM pcol.Evenement) AS e, (SELECT MAX(Id) FROM pcol.DepotProcedure) AS p")).Single();
        using var http = new HttpClient { BaseAddress = new Uri(adresse), Timeout = TimeSpan.FromMinutes(5) };
        http.DefaultRequestHeaders.Add("X-RigV3-Compte", jeu.Compte);
        var json = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        var reponse = await http.PostAsJsonAsync(RoutesEcransGeneres.GestesPour(jeu.Greffe, "PROC_DEPPCM"), new GesteEcran(TypeGeste.Creer, [], valeurs), json);
        var texte = System.Text.RegularExpressions.Regex.Unescape(await reponse.Content.ReadAsStringAsync());
        sortie.WriteLine($"DEPPCM {idDemande} (PC {T(procedure, "PRCLL_NUM_PC")}, {T(evenement, "EVNPR_CODE_EVE_PRO")}, validee le {jour:dd/MM/yyyy}) : {(int)reponse.StatusCode}");
        sortie.WriteLine("  " + (texte.Length > 600 ? texte[..600] + "…" : texte));
        if (!reponse.IsSuccessStatusCode) { sortie.WriteLine($"  DEPPCM {idDemande} : REFUSEE par la V3"); return 1; }
        var nees = await LireAsync(v3, "SELECT * FROM {DEMANDE} WHERE DMND_ID_DMND > @n AND DMND_CODE_PROSS = 'DEPPCM' ORDER BY DMND_ID_DMND", ("@n", borne["d"]));
        if (nees.SingleOrDefault(n => n["DMND_ID_DMND_MERE"] is not null) is not { } fille || nees.SingleOrDefault(n => n["DMND_ID_DMND_MERE"] is null) is not { } lot)
        { sortie.WriteLine($"  ECART DEMANDE : la demande du lot et sa fille attendues, {nees.Count} demande(s) en V3"); return 4; }

        using var excuses = await ExcuserAffaireAsync(v2, v3, d, jour, pc: pc);
        var ecarts = await ComparerTablesAsync(v2, v3, d, fille,
        [
            Meme("DEMANDE", "DMND_ID_DMND = @d", "DMND_ID_DMND"),
            Meme("DOSSIER_DEMANDE", "", "DSSDM_CODE_SEQUENCEUR") with { V2 = "DSSDM_CODE_SEQUENCEUR FROM dbo.DOSSIER_DEMANDE WHERE DSSDM_ID_DMND = @d", V3 = "DSSDM_CODE_SEQUENCEUR FROM {DOSSIER_DEMANDE} WHERE DSSDM_ID_DMND = @d" },
            Meme("ARRIVEE", "ARRV_ID_ARRV = (SELECT DMND_ID_ARRV FROM {DEMANDE} WHERE DMND_ID_DMND = @d)", "ARRV_ID_ARRV"),
            FactureDuGeste(), Meme("ARTICLE_UTILISE", "ARTUT_NUM_DEMANDE = @n", "ARTUT_CODE_ARTICLE, ARTUT_QUANTITE"),
        ], jour, sortie);
        ecarts += await ComparerEditionsAsync(v2, v3, d, fille, jour, sortie, ApresLaSignature);
        ecarts += await ComparerEvenementAsync(v2, v3, evenement, depot, borne, jour, sortie);
        var liste = await LireAsync(v3, "SELECT DMNED_CODE_MAQUETTE AS m, DMNED_LIBELLE_SOURCE AS s FROM v2.DEMANDE_EDITION WHERE DMNED_ID_DMND = @d", ("@d", lot["DMND_ID_DMND"]));
        if (liste.Count != 1 || !T(liste[0], "m").EndsWith("LDEPPCM", StringComparison.Ordinal) || T(liste[0], "s") != T(procedure, "PRCLL_NUM_PC"))
        { ecarts++; sortie.WriteLine($"  ECART liste du lot : {string.Join(", ", liste.Select(l => $"{T(l, "m")} « {T(l, "s")} »"))}"); }
        sortie.WriteLine($"  DEPPCM {idDemande} : {ecarts} ecart(s)");
        return ecarts == 0 ? 0 : 4;
    }
}
