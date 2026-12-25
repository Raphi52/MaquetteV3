using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Repetition;

/// <summary>
/// REJOUER UNE VRAIE MODIFICATION DE PROCEDURE COLLECTIVE (MPC) DANS LA V3 et comparer (lot 33 du plan-9ec7f16d, 24/12/2026).
/// RIG v2 ouvre MPC sur la procedure (2P seule) ou sur une de ses instances (2J et 2P). Sur une instance, la V3 ouvre la fiche de l'instance depuis la procedure (« Instances liees ») : son identifiant
/// porte la marque de la procedure (« 491548@MPC », EcrivainInstanceJudiciaire.MarqueProcedure) et la demande est une MPC. Un evenement DE LA PROCEDURE saisi depuis une instance (369 demandes depuis
/// 2025) se rejoue sur la fiche de la procedure, l'instance de travail cochee.
/// Sur la procedure : l'evenement que la demande nomme (2V, ou celui de son depot 2D) ; quand elle ne nomme rien, la date de cessation des paiements, alteree d'abord puis ressaisie telle que RIG v2 l'a laissee.
/// </summary>
internal static partial class RejouerFormalite
{
    /// <summary>Rend 0 sans ecart, 4 avec, 1 si la V3 refuse, 2 pour une demande ou un jeu inutilisable.</summary>
    internal static async Task<int> ProcedureCollectiveAsync(int idDemande, string adresse, string fichier, TextWriter sortie, string? source)
    {
        if (await OuvrirJeuAsync(fichier, sortie, source ?? CopieDuJeu(fichier)) is not { } jeu) return 2;
        await using var v2 = jeu.V2;
        await using var v3 = jeu.V3;
        var d = (await LireAsync(v2, "SELECT * FROM dbo.DEMANDE WHERE DMND_ID_DMND = @d AND DMND_CODE_PROSS = 'MPC' AND DMND_ETAT_DEMANDE = 'V'", ("@d", idDemande))).SingleOrDefault();
        if (d is null) { sortie.WriteLine($"Refuse : {idDemande} n'est pas une modification de procedure validee de la copie."); return 2; }
        var jour = Convert.ToDateTime(d["DMND_DATE_VALIDATION"], CultureInfo.InvariantCulture).Date;
        async Task<int?> Lie(string sequenceur) => (await LireAsync(v2, "SELECT TRY_CONVERT(int, DSSDM_VALEUR_SEQUENCEUR) AS i FROM dbo.DOSSIER_DEMANDE WHERE DSSDM_ID_DMND = @d AND DSSDM_CODE_SEQUENCEUR = @c", ("@d", idDemande), ("@c", sequenceur))).FirstOrDefault()?["i"] as int?;
        var depot = await Lie("2D") is { } idDepot ? (await LireAsync(v2, "SELECT * FROM dbo.DEPOT_PC WHERE DPTPC_ID_DPTPC = @p", ("@p", idDepot))).SingleOrDefault() : null;
        var evenements = await EvenementsAsync(d, await Lie("2P"));
        var evenement = Principal(evenements, await Lie("2V") ?? depot?["DPTPC_ID_EVNPR"] as int?, deLInstance: false);
        if (depot is not null && !Equals(depot["DPTPC_ID_EVNPR"], evenement?["EVNPR_ID_EVNPR"])) depot = null;
        // Le depot sans certificat : la demande n'en porte aucun lien (100 des 131 depots de CONVOC_LJ, CONVPLAN et CONV_SANCT), son evenement si.
        if (depot is null && evenement is not null) depot = await DepotDeAsync(evenement["EVNPR_ID_EVNPR"]);
        // Le geste porte sur l'instance quand elle est nommee et que l'evenement, s'il y en a un, n'est pas celui de la procedure.
        if (await Lie("2J") is not null && (evenement is null || evenements.Any(e => e["EVNPR_ID_INSTN"] is not null))) return await ModifierInstanceAsync(jeu, d, adresse, sortie);
        if (await Lie("2P") is not { } pc) { sortie.WriteLine($"MPC {idDemande} : ni instance ni procedure."); return 2; }
        var p = (await LireAsync(v2, "SELECT * FROM dbo.PROCEDURE_COLLECTIVE WHERE PRCLL_ID_PRCLL = @p", ("@p", pc))).Single();

        var valeurs = new Dictionary<string, string>(StringComparer.Ordinal);
        await RemettreAvantAsync(v2, v3, d, "", pc, sortie);
        string quoi;
        var pieces = await PiecesAsync(v2, d);
        if (evenement is not null)
        {
            await MettreDeCoteAsync(v3, evenement);
            var autres = await AutresEvenementsAsync(v3, d, evenements.Where(e => e != evenement), deLInstance: false, jour);
            valeurs[GesteEcran.Cle("Événements", "Autres évènements survenus")] = autres;
            valeurs[GesteEcran.Cle("Événements", "Code de l'évènement survenu")] = T(evenement, "EVNPR_CODE_EVE_PRO");
            valeurs[GesteEcran.Cle("Événements", "Date de l'évènement survenu")] = Decalee(evenement["EVNPR_DATE"], jour);
            valeurs[GesteEcran.Cle("Événements", "Auteur de l'évènement survenu")] = T(evenement, "EVNPR_AUTEUR");
            valeurs[GesteEcran.Cle("Événements", "Texte de l'évènement survenu")] = TexteAuJour(evenement, jour);
            if (depot is not null)
            {
                if (!(await LireAsync(v2, "SELECT R_CODEEVEPRO_CATEGORIE_DEPOT AS c FROM dbo.CODE_EVE_PRO WHERE R_CODEEVEPRO_VALEUR = @c", ("@c", evenement["EVNPR_CODE_EVE_PRO"]))).Any(c => T(c, "c").Length > 0))
                    valeurs[GesteEcran.Cle("Événements", "Catégorie de dépôt")] = T(depot, "DPTPC_CATEGORIE_DEPOT");
                await CertificatAsync(v2, d, depot, (champ, valeur) => valeurs[GesteEcran.Cle("Événements", champ)] = valeur);
            }
            valeurs[GesteEcran.Cle("Événements", "Texte de la mention d'office")] = T(evenement, "EVNPR_TEXTE_NARRATIF");
            valeurs[GesteEcran.Cle("Événements", "Destinataires des éditions")] = await GardesAsync(v2, d, evenement);
            if (await Lie("2J") is { } travail && (await LireAsync(v2, "SELECT INSTN_NUM_ROLE AS r FROM dbo.INSTANCE WHERE INSTN_ID_INSTN = @i", ("@i", travail))).SingleOrDefault() is { } deTravail)
                valeurs[GesteEcran.Cle("Instances liées", "Instance à ouvrir")] = T(deTravail, "r");
            if (await PubliciteDeAsync(evenement["EVNPR_ID_EVNPR"]) is { } jal)
            {
                // Le journal choisi ce jour-la, sorti de la liste depuis (« ES »).
                await ExecuterSqlAsync(v3, "UPDATE v2.DESTINATAIRE_INSTITUTIONNEL SET DTINS_ACTIF = 1 WHERE DTINS_TYPE = 'JAL' AND DTINS_CODE = @j", ("@j", jal["j"]));
                (valeurs[GesteEcran.Cle("Événements", "Journal d'annonces légales")], valeurs[GesteEcran.Cle("Événements", "Texte de la publicité JAL")]) = (T(jal, "j"), T(jal, "t"));
            }
            quoi = $"{(autres.Length > 0 ? $"{autres.Split('\n').Length} autre(s) evenement(s) + " : "")}evenement {T(evenement, "EVNPR_CODE_EVE_PRO")}{(depot is null ? "" : $" et son depot {T(depot, "DPTPC_CATEGORIE_DEPOT")}")}";
        }
        else if (await CourriersAsync(v2, d, "PROC_COLL") is { Length: > 0 } courriers)
        {
            valeurs[GesteEcran.Cle("Courrier", "Autres courriers")] = courriers;
            quoi = "courrier(s)";
        }
        else if (pieces.Length > 0) quoi = "";
        else
        {
            await ExecuterSqlAsync(v3, "UPDATE v2.PROCEDURE_COLLECTIVE SET PRCLL_DATE_CESS_PAIEMENT = ISNULL(DATEADD(day, 1, PRCLL_DATE_CESS_PAIEMENT), PRCLL_DATE_OUVERTURE) WHERE PRCLL_ID_PRCLL = @p", ("@p", pc));
            valeurs[GesteEcran.Cle("Procédure", "Date de cessation des paiements")] = p["PRCLL_DATE_CESS_PAIEMENT"] is DateTime c ? c.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : "";
            quoi = "rien de nomme par la demande : la date de cessation des paiements est ressaisie";
        }
        if (pieces.Length > 0) { valeurs[GesteEcran.Cle("Courrier", "Pièces à envoyer")] = pieces; quoi += (quoi.Length > 0 ? " + " : "") + "piece(s) de la GED"; }
        // La facturation : les articles de RIG v2 ; sans article, « Rien à facturer » (sans effet au forfait).
        var articles = await LireAsync(v2, "SELECT * FROM dbo.ARTICLE_UTILISE WHERE ARTUT_NUM_DEMANDE = @n ORDER BY ARTUT_ID_ARTUT", ("@n", d["DMND_NUM_DEMANDE"]));
        if (articles.Count == 0) valeurs[GesteEcran.Cle("Facturation", "Rien à facturer")] = "oui";
        else
        {
            var facture = (await LireAsync(v2, "SELECT FACTU_ID_CLIEN FROM dbo.FACTURE WHERE FACTU_NUM_DEMANDE = @n", ("@n", d["DMND_NUM_DEMANDE"]))).FirstOrDefault();
            valeurs[GesteEcran.Cle("Facturation", "Articles")] = await ArticlesASaisirAsync(v3, articles, sortie);
            valeurs[GesteEcran.Cle("Facturation", "Mode de facturation")] = facture is null ? "Tarifer" : "Facturer";
            valeurs[GesteEcran.Cle("Facturation", "Client à facturer")] = await ClientDuJeuAsync(v3, facture?["FACTU_ID_CLIEN"], sortie);
            valeurs[GesteEcran.Cle("Facturation", "Impression de la facture")] = await ImpressionAsync(v2, d);
            // Une procedure rouverte ou sortie du forfait depuis : le forfait de ce jour-la, que la demande facturee prouve.
            await ExecuterSqlAsync(v3, "UPDATE v2.PROCEDURE_COLLECTIVE SET PRCLL_FORFAIT_FACTURE = 0 WHERE PRCLL_ID_PRCLL = @p", ("@p", pc));
            quoi += $" + facture de {articles.Count} article(s)";
        }
        foreach (var vide in valeurs.Where(x => x.Value.Length == 0 && x.Key != GesteEcran.Cle("Procédure", "Date de cessation des paiements")).Select(x => x.Key).ToList()) valeurs.Remove(vide);
        await ExecuterSqlAsync(v3, """
            UPDATE v2.DEMANDE SET DMND_EN_COURS = 0, DMND_ETAT_DEMANDE = CASE WHEN DMND_ETAT_DEMANDE IN ('W', 'I', 'N') THEN 'V' ELSE DMND_ETAT_DEMANDE END
            WHERE DMND_ID_DMND IN (SELECT DSSDM_ID_DMND FROM v2.DOSSIER_DEMANDE WHERE DSSDM_CODE_SEQUENCEUR = '2P' AND DSSDM_VALEUR_SEQUENCEUR = CONVERT(varchar(20), @p))
            """, ("@p", pc));
        var borne = (await LireAsync(v3, "SELECT (SELECT MAX(DMND_ID_DMND) FROM v2.DEMANDE) AS d, (SELECT MAX(EVNPR_ID_EVNPR) FROM v2.EVENEMENT_PROCEDURE) AS e, (SELECT MAX(DPTPC_ID_DPTPC) FROM v2.DEPOT_PC) AS p")).Single();

        using var http = new HttpClient { BaseAddress = new Uri(adresse), Timeout = TimeSpan.FromMinutes(5) };
        http.DefaultRequestHeaders.Add("X-RigV3-Compte", jeu.Compte);
        var reponse = await http.PostAsJsonAsync(RoutesEcransGeneres.GestesPour(jeu.Greffe, "PROC_MPC"), new GesteEcran(TypeGeste.Enregistrer, [$"P-{pc}"], valeurs), new JsonSerializerOptions(JsonSerializerDefaults.Web));
        var texte = System.Text.RegularExpressions.Regex.Unescape(await reponse.Content.ReadAsStringAsync());
        sortie.WriteLine($"MPC {idDemande} (procedure {T(p, "PRCLL_NUM_PC")}, {quoi}, validee le {jour:dd/MM/yyyy}) : {(int)reponse.StatusCode}");
        sortie.WriteLine("  " + (texte.Length > 700 ? texte[..700] + "…" : texte));
        if (!reponse.IsSuccessStatusCode) { sortie.WriteLine($"  MPC {idDemande} : REFUSEE par la V3"); return 1; }
        var ecarts = 0;
        using var excuses = await ExcuserAffaireAsync(v2, v3, d, jour, pc: pc);
        var neuve = (await LireAsync(v3, "SELECT TOP (1) * FROM v2.DEMANDE WHERE DMND_ID_DMND > @n AND DMND_CODE_PROSS = 'MPC' ORDER BY DMND_ID_DMND", ("@n", borne["d"]))).SingleOrDefault();
        if (neuve is null) { ecarts++; sortie.WriteLine("  ECART DEMANDE : 1 ligne(s) en V2, 0 en V3"); }
        else
        {
            ecarts += await ComparerTablesAsync(v2, v3, d, neuve,
            [
                Meme("DEMANDE", "DMND_ID_DMND = @d", "DMND_ID_DMND"),
                Meme("DOSSIER_DEMANDE", "", "DSSDM_CODE_SEQUENCEUR") with { V2 = "DSSDM_CODE_SEQUENCEUR FROM dbo.DOSSIER_DEMANDE WHERE DSSDM_ID_DMND = @d", V3 = "DSSDM_CODE_SEQUENCEUR FROM v2.DOSSIER_DEMANDE WHERE DSSDM_ID_DMND = @d" },
                Meme("ARRIVEE", "ARRV_ID_ARRV = (SELECT DMND_ID_ARRV FROM {DEMANDE} WHERE DMND_ID_DMND = @d)", "ARRV_ID_ARRV"),
                FactureDuGeste(), Meme("ARTICLE_UTILISE", "ARTUT_NUM_DEMANDE = @n", "ARTUT_CODE_ARTICLE, ARTUT_QUANTITE"),
            ], jour, sortie);
            ecarts += await ComparerEditionsAsync(v2, v3, d, neuve, jour, sortie, ApresLaSignature);
        }
        if (evenement is not null) ecarts += await ComparerEvenementAsync(v2, v3, evenement, depot, borne, jour, sortie, evenements.Count > 1);
        sortie.WriteLine($"  MPC {idDemande} : {ecarts} ecart(s)");
        return ecarts == 0 ? 0 : 4;
    }
}
