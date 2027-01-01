using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Repetition;

/// <summary>
/// REJOUER UN VRAI DEPOT DE COMPTES ANNUELS (DCA au guichet, DCADEMAT de l'INPI) DANS LA V3 et comparer (lot 33 du plan-9ec7f16d, 24/12/2026).
/// L'AVANT : dans la base V3 du jeu a soi, l'exercice redevient non depose, son depot en est detache, les relances facturees par ce depot redeviennent a facturer ;
/// un flux de l'INPI redevient la demande recue (etat Q, ni action ni facture ni edition), comme les flux en attente de RIG_DEV.
/// LE GESTE : les reclamations d'abord (motif et texte de RIG v2), puis « Valider le depot » par la route de l'ecran, avec les cases du depot, l'exercice, la date
/// d'arrivee et les deux clients de RIG v2.
/// COMPARES : la demande, l'action, l'evenement, le depot, ses pieces, l'exercice, l'annonce BODACC et son texte, la diligence d'avertissement, le client choisi, la reclamation et
/// ses motifs, la facture, ses articles, les editions et leur courriel. Tous les ecarts sont dits ; celui qui ne vient pas de l'ecran est dit « EXCUSE » avec sa raison
/// (ExcuseComptes : reglage ou client change depuis, case de l'agent, numerisation), et compte a part (lot 35).
/// LES REGLAGES DU JOUR : RIG_DEV a perdu la composition des titres et change trois reglages depuis ces depots ; ReglagesDuJourAsync les remet comme ils etaient.
/// </summary>
internal static partial class RejouerFormalite
{
    private const string SonDepotRcs = "(SELECT ACTRC_ID_DPTRC FROM {ACTION_RCS} WHERE ACTRC_ID_ACTRC = @a)";
    private const string SonAttente = "(SELECT EVNAT_ID_EVNAT FROM {EVENEMENT_ATTENDU} WHERE EVNAT_ID_DMND = @d)";

    // Une propriete : un champ statique s'initialiserait avant ceux de RejouerFormalite.cs (l'ordre des fichiers).
    private static Table[] TablesComptes =>
    [
        Meme("DEMANDE", "DMND_ID_DMND = @d", "DMND_ID_DMND"),
        Meme("ACTION_RCS", "ACTRC_ID_ACTRC = @a", "ACTRC_ID_ACTRC"),
        Meme("EVENEMENT_RCS", "EVNRC_ID_ACTRC = @a", "EVNRC_NUM_ORDRE"),
        Meme("DEPOT_RCS", "DPTRC_ID_DPTRC = " + SonDepotRcs, "DPTRC_ID_DPTRC"),
        Meme("ACTE_DEPOSE", "ACTDP_ID_DPTRC = " + SonDepotRcs, "ACTDP_ABREGE_PIECE"),
        Meme("EXERCICE", "EXRCC_ID_EXRCC IN (SELECT DPTRC_ID_EXRCC FROM {DEPOT_RCS} WHERE DPTRC_ID_DPTRC = " + SonDepotRcs + ")", "EXRCC_ID_EXRCC"),
        Meme("BODACC", "BDCCR_ID_BDCRC IN (SELECT ACTRC_ID_BDCRC FROM {ACTION_RCS} WHERE ACTRC_ID_ACTRC = @a)", "BDCCR_ID_BDCRC"),
        Meme("BODACC_RCS_XML", "BDCRCX_ID_BDCRC IN (SELECT ACTRC_ID_BDCRC FROM {ACTION_RCS} WHERE ACTRC_ID_ACTRC = @a)", "BDCRCX_ID_BDCRCX"),
        Meme("DILIGENCE_RCS", "DLGRC_ID_ACTRC = @a", "DLGRC_ID_DLGRC"),
        Meme("RELANCE_RCS", "RLCRC_ID_DLGRC IN (SELECT DLGRC_ID_DLGRC FROM {DILIGENCE_RCS} WHERE DLGRC_ID_ACTRC = @a)", "RLCRC_ID_RLCRC"),
        Meme("DEMAT_DCA", "DMTDCA_ID_DMND = @d", "DMTDCA_ID_DMTDCA"),
        Meme("EXPRIMER", "X_EXPRM_ID_DMND = @d", "X_EXPRM_ID_CLIEN"),
        Meme("EVENEMENT_ATTENDU", "EVNAT_ID_DMND = @d", "EVNAT_ID_EVNAT"),
        Meme("EVENEMENT_ATTENDU_DETAIL", "EVATDT_ID_EVNAT = " + SonAttente, "EVATDT_ID_EVATDT"),
        Meme("MOTIF_EVENEMENT", "MTFEV_ID_EVNAT = " + SonAttente, "MTFEV_NUM_ORDRE"),
        Meme("FACTURE", "FACTU_NUM_DEMANDE = @n", "FACTU_NUMERO_FACTURE"),
        Meme("DEMANDE_EDITION_EMAIL", "DMEEE_ID_DMNED IN (SELECT DMNED_ID_DMNED FROM {DEMANDE_EDITION} WHERE DMNED_ID_DMND = @d)", "DMEEE_ID_DMNED, DMEEE_ID_DMEEE"),
        Meme("ARTICLE_UTILISE", "ARTUT_NUM_DEMANDE = @n", "CASE WHEN ARTUT_CODE_ARTICLE LIKE '__-%' THEN SUBSTRING(ARTUT_CODE_ARTICLE, 4, 20) ELSE ARTUT_CODE_ARTICLE END, ARTUT_ID_ARTUT"),
    ];

    /// <summary>Rend 0 sans ecart, 4 avec, 1 si la V3 refuse, 2 pour une demande ou un jeu inutilisable.</summary>
    internal static async Task<int> ComptesAnnuelsAsync(int idDemande, string adresse, string fichier, TextWriter sortie, string? source)
    {
        if (await OuvrirJeuAsync(fichier, sortie, source ?? CopieDuJeu(fichier)) is not { } jeu) return 2;
        await using var v2 = jeu.V2;
        await using var v3 = jeu.V3;
        var d = (await LireAsync(v2, "SELECT * FROM dbo.DEMANDE WHERE DMND_ID_DMND = @d AND DMND_CODE_PROSS IN ('DCA', 'DCADEMAT') AND DMND_ETAT_DEMANDE = 'V'", ("@d", idDemande))).SingleOrDefault();
        var x = d is null ? null : (await LireAsync(v2, """
            SELECT p.*, a.ACTRC_DATE_ARRIVEE, e.EXRCC_DATE_CLOTURE, e.EXRCC_ID_DLGRC, s.DSSRC_NUM_GESTION,
                   (SELECT TOP (1) EVNRC_CODE_EVENEMENT_RCS FROM dbo.EVENEMENT_RCS WHERE EVNRC_ID_ACTRC = a.ACTRC_ID_ACTRC ORDER BY EVNRC_NUM_ORDRE) AS EVENEMENT
            FROM dbo.ACTION_RCS AS a JOIN dbo.DEPOT_RCS AS p ON p.DPTRC_ID_DPTRC = a.ACTRC_ID_DPTRC JOIN dbo.EXERCICE AS e ON e.EXRCC_ID_EXRCC = p.DPTRC_ID_EXRCC
            JOIN dbo.DOSSIER_RCS AS s ON s.DSSRC_ID_DSRCS = a.ACTRC_ID_DSRCS WHERE a.ACTRC_ID_ACTRC = @a
            """, ("@a", d["DMND_ID_ACTRC"]))).SingleOrDefault();
        if (d is null || x is null) { sortie.WriteLine($"Refuse : {idDemande} n'est pas un depot de comptes valide de la copie, avec son exercice."); return 2; }
        var (code, demat) = (T(d, "DMND_CODE_PROSS"), T(d, "DMND_CODE_PROSS") == "DCADEMAT");
        var jour = Convert.ToDateTime(d["DMND_DATE_VALIDATION"], CultureInfo.InvariantCulture).Date;
        _jourSource = jour;
        var articlesV2 = await LireAsync(v2, "SELECT * FROM dbo.ARTICLE_UTILISE WHERE ARTUT_NUM_DEMANDE = @n", ("@n", d["DMND_NUM_DEMANDE"]));

        // L'AVANT.
        await ExecuterSqlAsync(v3, """
            UPDATE rcs.Exercice SET EstDepose = 0, IdDemandeReclamation = NULL WHERE Id = @e;
            UPDATE rcs.Depot SET IdExercice = NULL WHERE Id = @p;
            UPDATE rcs.Diligence SET DateRegularisation = NULL, EtatDiligence = CASE WHEN EtatDiligence = '9' THEN '1' ELSE EtatDiligence END WHERE Id = @g;
            """, ("@e", x["DPTRC_ID_EXRCC"]), ("@p", x["DPTRC_ID_DPTRC"]), ("@g", x["EXRCC_ID_DLGRC"]));
        // L'exercice de la premiere decision, quand le depot en a finalement pris un autre : il attendait encore son propre depot, fait depuis.
        if (Regex.Match(T(d, "DMND_TEXTE_PARAMETRE"), @"ID_EXERCICE=(\d+)") is { Success: true } reclame && int.Parse(reclame.Groups[1].Value, CultureInfo.InvariantCulture) is var autre && autre != Convert.ToInt32(x["DPTRC_ID_EXRCC"], CultureInfo.InvariantCulture))
            await ExecuterSqlAsync(v3, "UPDATE rcs.Exercice SET EstDepose = 0, IdDemandeReclamation = NULL WHERE Id = @e; UPDATE rcs.Depot SET IdExercice = NULL WHERE IdExercice = @e;", ("@e", autre));
        foreach (var rang in articlesV2.Select(a => T(a, "ARTUT_CODE_ARTICLE")).Where(c => c.Contains("-RCSDCA", StringComparison.Ordinal)).Select(c => c[^1..]))
            await ExecuterSqlAsync(v3, "UPDATE rcs.Relance SET EstFacturee = 0 WHERE IdDiligence = @g AND NumeroOrdre = @o", ("@g", x["EXRCC_ID_DLGRC"]), ("@o", rang));
        await ReglagesDuJourAsync(v3, demat, jour);
        var motifs = await LireAsync(v2, "SELECT MTFEV_CODE_MOTIF, MTFEV_TEXTE_MOTIF, MTFEV_MONTANT_MANQUANT FROM dbo.MOTIF_EVENEMENT JOIN dbo.EVENEMENT_ATTENDU ON EVNAT_ID_EVNAT = MTFEV_ID_EVNAT WHERE EVNAT_ID_DMND = @d ORDER BY MTFEV_NUM_ORDRE", ("@d", idDemande));
        var details = await LireAsync(v2, "SELECT EVATDT_DATE_RECEPTION, EVATDT_FRAIS_RECLAMATION, EVATDT_DATE_TRAITEMENT FROM dbo.EVENEMENT_ATTENDU_DETAIL JOIN dbo.EVENEMENT_ATTENDU ON EVNAT_ID_EVNAT = EVATDT_ID_EVNAT WHERE EVNAT_ID_DMND = @d AND EVATDT_ETAT_DEMANDE = 'N' ORDER BY EVATDT_ID_EVATDT", ("@d", idDemande));
        // Au guichet, la demande attendait deja quand l'arrivee l'avait posee (« Q »), ou qu'un agent l'avait interrompue la veille (« I ») : elle redevient cette demande ouverte.
        var arrivee1 = !demat && Vrai(d.GetValueOrDefault("DMND_ARRIVEE_SAISIE"));
        var ouverte = arrivee1 || (!demat && details.Count == 0 && Convert.ToDateTime(d["DMND_DATE_CREATION"], CultureInfo.InvariantCulture).Date < jour);
        if (demat || ouverte)
            await ExecuterSqlAsync(v3, """
                DECLARE @autre int = (SELECT MIN(Id) FROM rcs.Demande);
                UPDATE fac.LigneFacture SET NumeroDemande = 'D0000000000' WHERE NumeroDemande = @n;
                UPDATE fac.Facture SET NumeroDemande = 'D0000000000' WHERE NumeroDemande = @n;
                UPDATE v2.DEMANDE_EDITION SET DMNED_ID_DMND = @autre WHERE DMNED_ID_DMND = @d;
                UPDATE rcs.Demande SET IdClient = NULL, ReferenceClient = NULL, AttentionClient = NULL WHERE Id = @d AND @etat <> 'I' AND CodeFonction = 'DCADEMAT';
                DELETE FROM fac.FraisAFacturer WHERE IdDemande = @d;
                UPDATE rcs.Reclamation SET IdDemande = @autre WHERE IdDemande = @d;
                UPDATE v2.DEMAT_DCA SET DMTDCA_ARCHIVAGE_ETAT = NULL WHERE DMTDCA_ID_DMND = @d;
                UPDATE rcs.Demande SET Etat = @etat, CreeLe = @cree, Numeros = NULL, EstFacturee = 0, ValideeLe = NULL, ModifieeLe = NULL,
                       Parametre = NULL, IdClientExpedition = NULL, NomAgent = CASE WHEN CodeFonction = 'DCADEMAT' THEN 'AMISERVICE' ELSE NomAgent END WHERE Id = @d;
                DELETE FROM rcs.DemandeObjet WHERE IdDemande = @d AND Nature = 'Action' AND Role = 'Principal';
                """, ("@n", d["DMND_NUM_DEMANDE"]), ("@d", idDemande), ("@etat", demat || arrivee1 ? "Q" : "I"), ("@cree", Convert.ToDateTime(d["DMND_DATE_CREATION"], CultureInfo.InvariantCulture).AddDays(ouverte ? (DateTime.Today - jour).Days : 0)));

        // Les confidentialites de DEMAT_DCA restent telles que RIG v2 les laisse, a 0 : la V3 relit le flux (FluxDepotDcaV2, lot 35).
        // LA SAISIE.
        var valeurs = new Dictionary<string, string>(StringComparer.Ordinal);
        void Saisir(string etape, string champ, string valeur) { if (valeur.Length > 0) valeurs[GesteEcran.Cle(etape, champ)] = valeur; }
        Saisir("Dossier RCS", "Numéro de gestion", T(x, "DSSRC_NUM_GESTION"));
        Saisir("Dossier RCS", "Origine", demat ? "Dématérialisé (INPI, CREFO)" : "Guichet");
        Saisir("Exercices", "Date de clôture", ((DateTime)x["EXRCC_DATE_CLOTURE"]!).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        // Autant de jours avant la validation que dans RIG v2.
        var arrivee = DateTime.Today - (jour - ((DateTime)x["ACTRC_DATE_ARRIVEE"]!).Date);
        Saisir("Exercices", "Date d'arrivée", arrivee.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        // Un flux : aucune case, l'ecran les prend dans le flux -- sauf si RIG v2 a imprime un bordereau, la preuve que l'agent a coche autre chose que son flux.
        var casesDuFlux = demat && (await LireAsync(v2, "SELECT 1 AS n FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMND = @d AND DMNED_CODE_PROCESSUS = 'CDCA'", ("@d", idDemande))).Count == 0;
        if (!casesDuFlux)
        {
        if (Vrai(x["DPTRC_DIFFUSABILITE_CONFIDENTIELLE"])) Saisir("Exercices", "Bilan confidentiel", "true");
        if (Vrai(x["DPTRC_RESULTAT_CONFIDENTIEL"])) Saisir("Exercices", "Résultat confidentiel", "true");
        if (Vrai(x["DPTRC_PRESENTATION_SIMPLIFIEE"])) Saisir("Exercices", "Présentation simplifiée", "true");
        if (T(x, "EVENEMENT") == "DCACO") Saisir("Exercices", "Comptes consolidés", "true");
        }
        Saisir("Exercices", "Malgré les avertissements", "true");
        var exprime = (await LireAsync(v2, "SELECT * FROM dbo.EXPRIMER WHERE X_EXPRM_ID_DMND = @d", ("@d", idDemande))).FirstOrDefault() ?? [];
        var facture = (await LireAsync(v2, "SELECT * FROM dbo.FACTURE WHERE FACTU_NUM_DEMANDE = @n", ("@n", d["DMND_NUM_DEMANDE"]))).FirstOrDefault();
        Saisir("Facturation", "Client à facturer", await ClientDuJeuAsync(v3, facture?["FACTU_ID_CLIEN"] ?? exprime.GetValueOrDefault("X_EXPRM_ID_CLIEN"), sortie));
        Saisir("Facturation", "Client d'expédition", await ClientDuJeuAsync(v3, d["DMND_ID_CLIENT_EXPEDITION"], sortie));
        // « - » : l'agent a vide les references que le paiement du flux proposait.
        Saisir("Facturation", "Références client", T(exprime, "X_EXPRM_REFERENCES") is { Length: > 0 } saisies ? saisies : demat ? "-" : "");
        Saisir("Facturation", "À l'attention de", T(exprime, "X_EXPRM_ALATTENTION"));
        // Un courriel qui n'est pas celui du flux, c'est l'agent qui l'a tape ou garde du client.
        if (demat && (await LireAsync(v2, """
                SELECT TOP (1) e.DMNED_ADRESSE_MAIL_DESTINATAIRE AS Tape FROM dbo.DEMANDE_EDITION AS e JOIN dbo.DEMAT_DCA AS m ON m.DMTDCA_ID_DMND = e.DMNED_ID_DMND
                WHERE e.DMNED_ID_DMND = @d AND e.DMNED_CODE_PROCESSUS = 'FACT' AND e.DMNED_ADRESSE_MAIL_DESTINATAIRE > ''
                  AND CHARINDEX('<adresseEmail>' + e.DMNED_ADRESSE_MAIL_DESTINATAIRE + '<', CONVERT(varchar(max), m.DMTDCA_XML_PAIEMENT)) = 0
                ORDER BY e.DMNED_ID_DMNED
                """, ("@d", idDemande))).FirstOrDefault() is { } tape)
            Saisir("Facturation", "Courriel du client", T(tape, "Tape"));

        // Une case de frais que l'agent a decochee : RIG v2 n'a facture aucune reclamation.
        if (!demat && !articlesV2.Any(a => T(a, "ARTUT_CODE_ARTICLE").EndsWith("-RCDCAREC", StringComparison.Ordinal))) Saisir("Facturation", "Ajout frais réclamation", "non");

        using var http = new HttpClient { BaseAddress = new Uri(adresse), Timeout = TimeSpan.FromMinutes(3) };
        http.DefaultRequestHeaders.Add("X-RigV3-Compte", jeu.Compte);
        var (json, route) = (new JsonSerializerOptions(JsonSerializerDefaults.Web), RoutesEcransGeneres.GestesPour(jeu.Greffe, "PROC_DCA"));

        // LES RECLAMATIONS D'ABORD, avec leur motif.
        string Reception(int i) => details[i]["EVATDT_DATE_RECEPTION"] is DateTime r ? (DateTime.Today - (jour - r.Date)).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : "";
        // La demande garde l'exercice de sa premiere decision (DMND_TEXTE_PARAMETRE) : le deposant s'etait trompe, l'agent a depose sur un autre (42 depots depuis juin 2025).
        var clotureReclamee = Regex.Match(T(d, "DMND_TEXTE_PARAMETRE"), @"^DateCloture=(\d\d/\d\d/\d{4})") is { Success: true } declaree
            ? DateTime.ParseExact(declaree.Groups[1].Value, "dd/MM/yyyy", CultureInfo.InvariantCulture).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : "";
        for (var i = 0; i < details.Count; i++)
        {
            if (details[i]["EVATDT_DATE_TRAITEMENT"] is DateTime decidee) await ReglagesDuJourAsync(v3, demat, decidee.Date);
            var decision = valeurs.Where(v => v.Key != "Facturation › Ajout frais réclamation" && !v.Key.StartsWith("Facturation › Réf", StringComparison.Ordinal) && !v.Key.StartsWith("Facturation › À", StringComparison.Ordinal)).ToDictionary(v => v.Key, v => v.Value);
            var m = motifs.ElementAtOrDefault(Math.Min(i, motifs.Count - 1)) ?? [];
            // Les motifs de trop (RIG v2 n'ecrit pas lesquels allaient avec quelle reclamation) : ceux de la derniere, dans « Autres motifs ».
            if (i == details.Count - 1 && motifs.Count > details.Count)
                decision["Réclamation ou refus › Autres motifs"] = string.Join('\n', motifs.Skip(details.Count).Select(a =>
                    T(a, "MTFEV_CODE_MOTIF") + (a["MTFEV_MONTANT_MANQUANT"] is { } montant ? " " + Convert.ToDecimal(montant, CultureInfo.InvariantCulture).ToString("0.00", CultureInfo.InvariantCulture) : "") + " : " + T(a, "MTFEV_TEXTE_MOTIF").ReplaceLineEndings(" ")));
            decision["Réclamation ou refus › Décision"] = "Réclamer";
            if (clotureReclamee.Length > 0) decision["Exercices › Date de clôture"] = clotureReclamee;
            decision["Réclamation ou refus › Code du motif"] = T(m, "MTFEV_CODE_MOTIF");
            decision["Réclamation ou refus › Motif"] = T(m, "MTFEV_TEXTE_MOTIF");
            if (m.GetValueOrDefault("MTFEV_MONTANT_MANQUANT") is { } manque) decision["Réclamation ou refus › Montant manquant"] = Convert.ToDecimal(manque, CultureInfo.InvariantCulture).ToString("0.00", CultureInfo.InvariantCulture);
            if (demat && details[i]["EVATDT_FRAIS_RECLAMATION"] is { } frais) decision["Réclamation ou refus › Frais de réclamation"] = Convert.ToDecimal(frais, CultureInfo.InvariantCulture).ToString("0.00", CultureInfo.InvariantCulture);
            if (i > 0) decision["Réclamation ou refus › Date de réception"] = Reception(i - 1);
            using var r = await http.PostAsJsonAsync(route, new GesteEcran(TypeGeste.Creer, [], decision), json);
            sortie.WriteLine($"  réclamation d'abord : {(int)r.StatusCode} {(r.IsSuccessStatusCode ? "" : await r.Content.ReadAsStringAsync())}");
        }
        if (details.Count > 0) { Saisir("Réclamation ou refus", "Date de réception", Reception(details.Count - 1)); await ReglagesDuJourAsync(v3, demat, jour); }
        // La reclamation est jouee le jour meme : la demande qu'elle a creee vieillit d'autant de jours que dans RIG v2.
        if (details.Count > 0 && !demat && !ouverte)
            await ExecuterSqlAsync(v3, "UPDATE rcs.Demande SET CreeLe = @c WHERE Id = (SELECT MAX(Id) FROM rcs.DemandeLiee WHERE CodeFonction = 'DCA' AND Etat = 'N' AND IdDossier = @s)",
                ("@c", DateTime.Today - (jour - Convert.ToDateTime(d["DMND_DATE_CREATION"], CultureInfo.InvariantCulture).Date)), ("@s", d["DMND_ID_DSRCS"]));

        // CE QUE L'AGENT CHANGE APRES « Vérifier » : la case « Imprimer » et les lignes du tableau des editions, une reclamation retiree du tableau de facturation.
        await CommeLAgentAsync(v2, http, route, json, valeurs, d, articlesV2, sortie);

        // LE GESTE.
        var reponse = await http.PostAsJsonAsync(route, new GesteEcran(TypeGeste.Creer, [], valeurs), json);
        var texte = await reponse.Content.ReadAsStringAsync();
        sortie.WriteLine($"{code} {idDemande} (validee le {jour:dd/MM/yyyy}) : {(int)reponse.StatusCode}");
        sortie.WriteLine("  " + (texte.Length > 700 ? texte[..700] + "…" : texte));
        if (!reponse.IsSuccessStatusCode) { sortie.WriteLine($"  {code} {idDemande} : REFUSEE par la V3"); return 1; }
        var idNeuve = demat || ouverte ? idDemande : Convert.ToInt32((await LireAsync(v3, "SELECT MAX(DMND_ID_DMND) AS n FROM {DEMANDE} WHERE DMND_CODE_PROSS = 'DCA' AND DMND_ID_DSRCS = @s", ("@s", d["DMND_ID_DSRCS"]))).Single()["n"], CultureInfo.InvariantCulture);
        if (!demat && !ouverte && idNeuve == idDemande) { sortie.WriteLine($"  {code} {idDemande} : aucune demande neuve"); return 1; }
        var ecrite = (await LireAsync(v3, "SELECT * FROM {DEMANDE} WHERE DMND_ID_DMND = @d", ("@d", idNeuve))).Single();

        var clientModifie = (await LireAsync(v2, "SELECT CLIEN_DATE_DERNIERE_MODIF AS m FROM dbo.CLIENT WHERE CLIEN_ID_CLIEN IN (@c, @e)", ("@c", facture?["FACTU_ID_CLIEN"] ?? 0), ("@e", d["DMND_ID_CLIENT_EXPEDITION"] ?? 0))).Any(c => c["m"] is DateTime m && m.Date > jour);
        var dossierV2 = (await LireAsync(v2, """
            SELECT TOP (1) s.DSSRC_NUM_GESTION AS Numero, pm.INSPM_FORME_JURIDIQUE_UTI AS Forme FROM dbo.DOSSIER_RCS AS s LEFT JOIN dbo.INSCRIT_PM AS pm ON pm.INSPM_ID_DSRCS = s.DSSRC_ID_DSRCS
            WHERE s.DSSRC_ID_DSRCS = @s ORDER BY pm.INSPM_ID_INSPM DESC
            """, ("@s", d["DMND_ID_DSRCS"]))).FirstOrDefault() ?? [];
        (_excuse, _excusesComptes) = (new(demat, jour, clientModifie, Renumerote: T(dossierV2, "Numero") != T(d, "DMND_NUM_INDICATIF"), FormeActuelle: T(dossierV2, "Forme"),
            NomActuel: await NomDepuisAsync(d, jour),
            FactureRefaite: (await LireAsync(v2, "SELECT 1 AS n FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMND = @d AND DMNED_CODE_MAQUETTE LIKE 'FACT[_]%' AND DMNED_DATE_CREATION > DATEADD(minute, 30, @v)", ("@d", idDemande), ("@v", d["DMND_DATE_VALIDATION"]))).Count > 0,
            CourrielAuDepot: (await LireAsync(v2, "SELECT 1 AS n FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMND = @d AND DMNED_CODE_PROCESSUS = 'FACT' AND DMNED_ADRESSE_MAIL_DESTINATAIRE > ''", ("@d", idDemande))).Count > 0), 0);
        var ecarts = await ComparerTablesAsync(v2, v3, d, ecrite, TablesComptes, jour, sortie);
        ecarts += await ComparerEditionsAsync(v2, v3, d, ecrite, jour, sortie);
        sortie.WriteLine($"  {code} {idDemande} : {ecarts} ecart(s), {_excusesComptes} excuse(s)");
        _excuse = null;
        return ecarts == 0 ? 0 : 4;
    }

    /// <summary>
    /// Les reglages du greffe au jour du depot, que RIG_DEV n'a plus (mesures du 24/12/2026, tirages-lot33.md) :
    ///   - la composition des titres (ARTICLE_COMPOSITION) : une relance 1 a 3 = l'acte de greffe et la lettre 801, une reclamation = l'acte, une injonction deposee = 23 et 801. 100 % des titres
    ///     factures de 2025 a juillet 2026, y compris par des essais sur RIG_DEV ; RIG_RECETTE garde encore le 801 ;
    ///   - les editions d'un depot de l'INPI s'imprimaient jusqu'au 28/07/2025 (187 factures sur 187 ce jour-la, 11 sur 184 le lendemain) ; la lettre de reclamation du guichet, en deux exemplaires ;
    ///   - la lettre de reclamation d'un depot de l'INPI etait facturee (DEMAT_EDITER_COURRIER_RECLAMATION) jusqu'au 29/07/2025 (31 titres sur 58 ce jour-la, tous la veille, aucun a partir du 01/08), et partait sans courriel jusqu'au 23/07/2025 (INPI_MODELE_EMAIL_DCA_RECLA : 646 lettres sans, puis 204 avec).
    /// </summary>
    private static async Task ReglagesDuJourAsync(SqlConnection v3, bool demat, DateTime jour)
    {
        foreach (var (pere, fils, rang) in new[] { ("RCSDCA1", "1", 1), ("RCSDCA1", "801", 2), ("RCSDCA2", "1", 1), ("RCSDCA2", "801", 2), ("RCSDCA3", "1", 1), ("RCSDCA3", "801", 2), ("RCDCAREC", "1", 1), ("DCAINJF_DEPO", "801", 9) })
            await ExecuterSqlAsync(v3, """
                INSERT INTO fac.ArticleComposant (IdArticle, IdArticleCompris, Quantite, Ordre)
                SELECT p.Id, f.Id, 1, @r FROM fac.Article AS p JOIN fac.Article AS f ON f.Id = (SELECT MAX(u.Id) FROM fac.Article AS u WHERE u.CodeArticle = CASE WHEN @f = '801' THEN @f ELSE LEFT(p.CodeArticle, 3) + @f END)
                WHERE p.CodeArticle IN ('24-' + @p, '26-' + @p)
                  AND NOT EXISTS (SELECT 1 FROM fac.ArticleComposant AS c WHERE c.IdArticle = p.Id AND c.IdArticleCompris = f.Id)
                """, ("@p", pere), ("@f", fils), ("@r", rang));
        await ExecuterSqlAsync(v3, "UPDATE v2.PARAMETRE_EDITION SET PRMED_IMPRESSION = @i WHERE PRMED_CODE IN ('LOT2_ENVOI_FORMA_RCS_DEMAT', 'DCA_FACTURE_DCA_DEMAT', 'LOT2_CDCA_CERTIF_DEP_DEMAT', 'LOT1_AMCLOT2_DEMAT')", ("@i", jour < new DateTime(2025, 7, 29)));
        await ExecuterSqlAsync(v3, "UPDATE v2.PARAMETRE_EDITION SET PRMED_IMPRESSION = 1, PRMED_NOMBRE_EXEMPLAIRES = 2 WHERE PRMED_CODE = 'LOT1_ARECLAREJ_6_IMP'");
        await ExecuterSqlAsync(v3, "UPDATE soc.Reglage SET Valeur = @v, AuteurModif = N'rejeu', DateModif = SYSDATETIME() WHERE Code = 'INPI_MODELE_EMAIL_DCA_RECLA'", ("@v", jour < new DateTime(2025, 7, 24) ? "" : "INPI_DCA_RECLA"));
        if (demat) await ExecuterSqlAsync(v3, "UPDATE soc.Reglage SET Valeur = @v, AuteurModif = N'rejeu', DateModif = SYSDATETIME() WHERE Code = 'DEMAT_EDITER_COURRIER_RECLAMATION'", ("@v", jour < new DateTime(2025, 7, 30) ? "1" : "0"));
    }

    /// <summary>Ce qui explique les ecarts d'un depot de comptes sans venir de l'ecran : son origine, son jour, un client modifie depuis. Null pour les autres rejeux : rien n'y est excuse.</summary>
    private sealed record ExcuseComptes(bool Demat, DateTime Jour, bool ClientModifie, bool Renumerote, string FormeActuelle, string NomActuel, bool FactureRefaite, bool CourrielAuDepot, bool Depot = false)
    {
        /// <summary>La raison de l'ecart de la colonne <paramref name="c"/> (<paramref name="p"/> en V2, <paramref name="q"/> en V3) sur la ligne <paramref name="ligne"/> de RIG v2 ; null : un vrai ecart.</summary>
        public string? Raison(string c, string p, string q, Dictionary<string, object?> ligne) => c switch
        {
            // DossierRCS.AddDCA la cree non commandable (RESUL, false) ; les 11 depots faits sur RIG_DEV sans numerisation l'ont a 0, 2 770 depots du greffe sur 2 776 a 1.
            "ACTDP_COMMANDABLE" when p == "1" && T(ligne, "ACTDP_ABREGE_PIECE") == "RESUL" => "la numerisation du resultat l'a rendu commandable apres le depot",
            "EVNAT_FRAIS_RECLAMATION" or "EVATDT_FRAIS_RECLAMATION" when Depot && p.Length > 0 && q.Length > 0 => "tarif de l'annee du depot",
            // Mesure du 31/12/2026 sur les 1 676 factures et 663 lettres de reclamation des depots d'actes de l'INPI valides depuis janvier 2025 (RIG_DEV).
            "DMNED_RECTO_VERSO" when Depot && q == "1" && p.Length == 0 && Jour < new DateTime(2025, 8, 1) && T(ligne, "DMNED_CODE_PROCESSUS") == "FACT" => "la facture est en recto verso depuis juillet 2025 seulement",
            "DMNED_NATURE_EDITION" when Depot && q == "RECLAMATION" && p.Length == 0 && Jour < new DateTime(2026, 12, 1) => "RIG v2 n'ecrit la nature de la lettre d'un depot d'actes que depuis decembre 2026",
            "DMNED_EMAIL_TYPE" or "DMNED_EMAIL_SUJET" or "DMNED_EMAIL_CORPS" or "DMNED_MAIL_ENVOYE_VALIDATION" or "DMNED_MODE_ENVOI" when Depot && p.Length == 0 && Jour < new DateTime(2025, 8, 1) && T(ligne, "DMNED_CODE_PROCESSUS") == "ARECLAREJ"
                => "la reclamation d'un depot d'actes part par courriel depuis juillet 2025 seulement",
            "DMNED_AGRAFAGE" => "reglage PRMED_AGRAFAGE passe a 0 dans RIG_DEV depuis ; RIG v2 agrafait tous les bordereaux du guichet (production a verifier)",
            "DMNED_IMPRESSION" => "case « Imprimer » du tableau des editions, changee par l'agent",
            "DMNED_NOMBRE_EXEMPLAIRE" => "nombre d'exemplaires du tableau des editions, change par l'agent",
            "DMNED_MODE_ENVOI" when Math.Abs((int.TryParse(p, out var a) ? a : 0) - (int.TryParse(q, out var b) ? b : 0)) == 8 => "suit la case « Imprimer »",
            "DMEEE_COPY_TO" when q.StartsWith('[') || T(ligne, "DMEEE_TYPE").EndsWith("_RECLA", StringComparison.Ordinal) => "l'envoi remplace l'etiquette du greffe par son adresse ; la V3 n'envoie pas",
            "DMEEE_FROM" when Regex.Replace(p, @"\s+", " ") == Regex.Replace(q, @"\s+", " ") => "blancs du modele de courriel, reecrit depuis",
            "DMEEE_DATE_CREATION" when T(ligne, "DMEEE_TYPE").EndsWith("_RECLA", StringComparison.Ordinal) => "reclamation rejouee le jour meme",
            "ARTUT_COMMENTAIRE" when p.StartsWith("le ", StringComparison.Ordinal) && q == "le JOUR" => "reclamation rejouee le jour meme",
            "DMND_NUM_INDICATIF" or "DMNED_LES_NUMEROS" or "DMNED_LIBELLE_SOURCE" or "BDCRCX_STATUT_RCS" when Renumerote => "dossier renumerote depuis",
            "BDCRCX_FORME_JURIDIQUE_UTI" when q == FormeActuelle => "forme juridique changee depuis",
            "DMND_TEXTE_PARAMETRE" when q.Length > 0 && Regex.IsMatch(p, "^" + Regex.Escape(q) + @"(;DateCloture=\d\d/\d\d/\d{4})+$") => "une decision commencee puis abandonnee par l'agent",
            "DMEEE_CORPS_HTML" => "modele de courriel passe en HTML depuis",
            "DMNED_EMAIL_SUJET" or "DMNED_EMAIL_CORPS" or "DMEEE_SUJET" or "DMEEE_CORPS" when (T(ligne, "DMNED_EMAIL_TYPE") + T(ligne, "DMEEE_TYPE")).EndsWith("_RECLA", StringComparison.Ordinal) => "modele INPI_DCA_RECLA reecrit depuis",
            "DMND_NOM" when Jour < new DateTime(2025, 7, 28) && q.StartsWith(p + " (", StringComparison.OrdinalIgnoreCase) => "RIG v2 ne mettait pas encore la cloture dans le nom",
            "DMND_NOM" or "BDCRCX_DENOMINATION_USAGE" or "ARTUT_COMMENTAIRE" when NomActuel.Length > 0 && q.StartsWith(NomActuel, StringComparison.OrdinalIgnoreCase) && !p.StartsWith(NomActuel, StringComparison.OrdinalIgnoreCase)
                => "societe renommee depuis",
            "DMND_FACTURE" when FactureRefaite && p.Length == 0 => "facture refaite apres coup par un agent (126 des 150 depots factures sans la marque depuis juin 2025)",
            "DMNED_ADRESSE_MAIL_DESTINATAIRE" when CourrielAuDepot && p.Length == 0 && T(ligne, "DMNED_CODE_PROCESSUS") == "ARECLAREJ" => "courriel du client saisi entre la reclamation et le depot",
            // Les 5 depots valides entre avril et le 8 novembre 2026 n'ont aucun commentaire ; avant et depuis, tous l'ont comme la V3 l'ecrit (ExerciceDca.cs:336-353).
            "ARTUT_COMMENTAIRE" when p.Length == 0 && Jour >= new DateTime(2026, 4, 1) && Jour < new DateTime(2026, 11, 9) => "une version intermediaire de RIG v2 n'ecrivait pas ce commentaire (avril au 8 novembre 2026)",
            "FACTU_EDITEE" when p == "1" => "posee par la premiere impression de la facture (Facture.cs:848-871), pas par la validation",
            "FACTU_NUMERO_GED_DONNEES_XML" when p.Length == 0 && Jour < new DateTime(2026, 3, 17) => "RIG v2 ne range le XML de ses factures que depuis mars 2026",
            _ when ClientModifie && c is "FACTU_DESIGNATION_FACTURATION" or "FACTU_LIGNE_ADRESSE_FACTURATION" or "FACTU_SUITE_ADRESSE_FACTURATION" or "FACTU_CODE_POSTAL_FACTURATION" or "FACTU_LOCALITE_POSTALE_FACTURATION"
                or "DMNED_DESIGNATION_DESTINATAIRE" or "DMNED_BLOC_ADRESSE_DESTINATAIRE" => "fiche du client modifiee depuis",
            "DMNED_ADRESSE_MAIL_DESTINATAIRE" when ClientModifie && !Demat => "fiche du client modifiee depuis",
            _ => null,
        };
    }

    /// <summary>Le nom que le dossier a pris APRES le depot : celui d'une demande plus recente de RIG_DEV, si ce n'est plus celui du depot ; vide sinon.</summary>
    private static async Task<string> NomDepuisAsync(Dictionary<string, object?> d, DateTime jour)
    {
        await using var source = new SqlConnection(Source);
        await source.OpenAsync();
        var pm = (await LireAsync(source, "SELECT TOP (1) INSPM_DENOMINATION_USAGE AS Usage, INSPM_DENOMINATION_STATUT AS Statut FROM dbo.INSCRIT_PM WHERE INSPM_ID_DSRCS = @s ORDER BY INSPM_ID_INSPM DESC", ("@s", d["DMND_ID_DSRCS"]))).FirstOrDefault() ?? [];
        var actuel = T(pm, "Statut");
        if (T(pm, "Usage").Length > 0) actuel = T(pm, "Usage");
        if (actuel.Length == 0 || T(d, "DMND_NOM").StartsWith(actuel, StringComparison.OrdinalIgnoreCase)) return "";
        return (await LireAsync(source, "SELECT TOP (1) 1 AS n FROM dbo.DEMANDE WHERE DMND_ID_DSRCS = @s AND DMND_DATE_CREATION > @j AND DMND_NOM LIKE @n + '%'", ("@s", d["DMND_ID_DSRCS"]), ("@j", jour), ("@n", actuel))).Count > 0 ? actuel : "";
    }

    /// <summary>« Vérifier », puis les retouches de l'agent que RIG v2 a gardees : une edition retiree ou sa case « Imprimer », une ligne de reclamation retiree. Rien a retoucher : la
    /// saisie ne change pas.</summary>
    private static async Task CommeLAgentAsync(SqlConnection v2, HttpClient http, string route, JsonSerializerOptions json, Dictionary<string, string> valeurs, Dictionary<string, object?> d,
                                               List<Dictionary<string, object?>> articlesV2, TextWriter sortie)
    {
        var reponse = await http.PostAsJsonAsync(route, new GesteEcran(TypeGeste.Creer, [], valeurs) { Verifier = true }, json);
        if (!reponse.IsSuccessStatusCode) return;
        using var lu = JsonDocument.Parse(await reponse.Content.ReadAsStringAsync());
        if (!lu.RootElement.TryGetProperty("propositions", out var propositions) || propositions.ValueKind != JsonValueKind.Object) return;
        string Propose(string champ) => propositions.EnumerateObject().Where(p => p.Name.EndsWith(champ, StringComparison.Ordinal)).Select(p => p.Value.GetString() ?? "").FirstOrDefault() ?? "";
        if (Propose("Tableau des éditions") is { Length: > 0 } tableau)
        {
            var editions = await LireAsync(v2, """
                SELECT DMNED_CODE_PROCESSUS, DMNED_IMPRESSION FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMND = @d AND DMNED_CODE_PROCESSUS <> 'ARECLAREJ'
                """, ("@d", d["DMND_ID_DMND"]));
            var processus = (await LireAsync(v2, "SELECT PRMED_CODE, PRMED_CODE_PROCESSUS FROM dbo.PARAMETRE_EDITION WHERE PRMED_CODE IS NOT NULL")).GroupBy(p => T(p, "PRMED_CODE")).ToDictionary(g => g.Key, g => T(g.First(), "PRMED_CODE_PROCESSUS"));
            var lignes = JsonSerializer.Deserialize<List<Dictionary<string, string>>>(tableau)!;
            var retouche = false;
            foreach (var ligne in lignes.ToList())
            {
                var edition = editions.FirstOrDefault(e => T(e, "DMNED_CODE_PROCESSUS") == processus.GetValueOrDefault(ligne["code"]));
                if (edition is null) { lignes.Remove(ligne); retouche = true; sortie.WriteLine($"  l'agent a retire « {ligne["Document"]} » du tableau des editions"); continue; }
                var imprimer = Vrai(edition["DMNED_IMPRESSION"]) ? "oui" : "non";
                if (ligne["Imprimer"] == imprimer) continue;
                ligne["Imprimer"] = imprimer;
                retouche = true;
                sortie.WriteLine($"  l'agent a mis « Imprimer » a « {imprimer} » pour « {ligne["Document"]} »");
            }
            if (retouche) valeurs[GesteEcran.Cle("Éditions", "Tableau des éditions")] = JsonSerializer.Serialize(lignes);
        }
        // L'injonction deposee (« 24-DCAINJF_DEPO ») : aucun code de RIG v2 ne l'ajoute, l'agent la tape -- 1 fois au guichet en sept mois ; depots de l'INPI : 11 sur 58 en septembre 2025, 69 sur 72 en janvier 2026, 45 sur 92 en fevrier.
        if (articlesV2.Any(a => T(a, "ARTUT_CODE_ARTICLE").EndsWith("-DCAINJF_DEPO", StringComparison.Ordinal)) && !Propose("Articles").Contains("-DCAINJF_DEPO", StringComparison.Ordinal))
        {
            valeurs[GesteEcran.Cle("Facturation", "Articles")] = $"{Propose("Articles").TrimEnd()}\n{DateTime.Today:yy}-DCAINJF_DEPO";
            sortie.WriteLine("  l'agent a ajoute l'article de l'injonction deposee");
        }
        // Les reclamations facturees : RIG v2 en propose une par ligne a facturer, l'agent en retire (13 depots du guichet sur 62 a deux reclamations n'en facturent qu'une).
        var facturees = articlesV2.Count(a => T(a, "ARTUT_CODE_ARTICLE").EndsWith("-RCDCAREC", StringComparison.Ordinal));
        var articles = (valeurs.GetValueOrDefault(GesteEcran.Cle("Facturation", "Articles")) ?? Propose("Articles")).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        int Titre(int depuis) => articles.FindIndex(depuis, a => Regex.IsMatch(a, @"^\d\d-RCDCAREC\b"));
        var proposees = articles.Count(a => Regex.IsMatch(a, @"^\d\d-RCDCAREC\b"));
        if (proposees <= facturees) return;
        for (var n = proposees; n > facturees; n--)
        {
            var i = -1;
            for (var j = 0; j < n; j++) i = Titre(i + 1);
            var fin = i + 1;
            while (fin < articles.Count && !Regex.IsMatch(articles[fin], @"^\d\d-[A-Z]")) fin++;
            articles.RemoveRange(i, fin - i);
        }
        sortie.WriteLine($"  l'agent n'a facture que {facturees} reclamation(s) sur {proposees}");
        valeurs[GesteEcran.Cle("Facturation", "Articles")] = string.Join('\n', articles);
    }

    private static ExcuseComptes? _excuse;
    private static int _excusesComptes;

    /// <summary>Dit l'ecart, ou son excuse ; rend 1 pour un ecart, 0 pour une excuse.</summary>
    private static int Compter(TextWriter sortie, string quoi, string c, string p, string q, Dictionary<string, object?> ligne)
    {
        if ((_excuse?.Raison(c, p, q, ligne) ?? _excuserAffaire?.Invoke(c, p, q, ligne)) is not { } raison) { sortie.WriteLine($"  ECART {quoi}.{c} : V2 « {p} », V3 « {q} »"); return 1; }
        _excusesComptes++;
        sortie.WriteLine($"  EXCUSE {quoi}.{c} : V2 « {p} », V3 « {q} » -- {raison}");
        return 0;
    }

    /// <summary>La chaine de la copie de RIG v2 du jeu a soi : les demandes tirees y sont entieres ; RIG_DEV n'est pas relue a chaque passe.</summary>
    private static string? CopieDuJeu(string fichier) => PreparationDonneesDev.Lire(fichier) is not { } jeu ? null
        : new SqlConnectionStringBuilder(RigV3.Base.BaseJetable.ServeurDesBancs()) { InitialCatalog = jeu.Copie }.ConnectionString;

    /// <summary>L'abrege du client de RIG v2 dans la V3 ; en sommeil depuis, il est reveille : il etait choisi ce jour-la.</summary>
    private static async Task<string> ClientDuJeuAsync(SqlConnection v3, object? id, TextWriter sortie)
    {
        if (id is null) return "";
        var c = (await LireAsync(v3, "SELECT Abrege, Statut FROM fac.ClientNomme WHERE Id = @i", ("@i", id))).SingleOrDefault();
        if (c is null) { sortie.WriteLine($"  client {id} absent du jeu : la V3 propose le sien"); return ""; }
        if (T(c, "Statut") != "A") await ExecuterSqlAsync(v3, "UPDATE fac.Client SET Statut = 'A' WHERE Id = @i", ("@i", id));
        return T(c, "Abrege");
    }

    /// <summary>Colonnes qu'un service ou l'impression remplit apres le geste, ou propres a l'agent qui l'a fait (celui du rejeu n'est pas le meme) : jamais une regle de l'ecran.</summary>
    private static readonly string[] HorsDuGeste =
    [
        "UTLST", "NOM_UTILISATEUR", "DMNED_UTILISATEUR", "INTERLOCUTEUR", "IMPRIMANTE", "PLIEUSE", "NUM_DOCUMENT_", "NUM_GROUPE", "ETAT_EMISSION", "PHASE_TRAITEMENT", "PRE_EMISSION", "PRE_GENERATION", "NB_TENTATIVES", "LIBELLE_ERREUR",
        "COMPTABILISATION", "SIGN_", "DATE_TVA", "TRANSFER", "NIVEAU_RELANCE", "VIDI", "GUID", "ARCHIVAGE_ETAT", "ETAT_TRANSMISSION", "FLAG_TRANS", "DATE_MAJ_VAX", "NUMERISE", "INPI_ETAT", "ETAT_INPI",
        "DATE_ENVOI", "BORDEREAU", "PARUTION", "DMTDCA_CONFIDENTIALITE", "DMTDCA_RESULTAT_CONFI", "DMTDCA_PRESENTATION", "DATE_PUBLICITE", "ETAT_ELECT", "NUMERO_ANNONCE", "FLUX_XML", "ETAT_XML", "DATE_CREA_XML", "URL_ANNONCE", "INFOG_", "DATE_FACTURE", "MONTANT_FACTURE", "BDCCR_NUM_FACTURE", "DEVISE_FACTURE", "ETAT_BODACC",
        // La numerisation de la piece, la saisie du bilan et son envoi a Infogreffe ; l'identifiant que l'envoi au BODACC donne a l'annonce.
        "FORME_PIECE", "NBR_PAGES", "SAISIE_BILAN", "INFOGREFFE", "EMPREINTE_MD5", "PAGE_GARDE", "BDCCR_IDENTIFIANT_CLIENT",
        // PHASE_TRAITEMENT reste hors comparaison : RIG_DEV est relue apres le passage du service d'edition, qui laisse toujours « E »
        // (editee) ; la V3 est lue juste apres la validation, « P » (prete) ou « G » (a generer). Comparer mesurerait le service, pas l'ecran.
        // Le XML des parametres, que le service d'edition de la V3 fabrique s'il manque (EditionsRcsV2.cs:44) ; les dates d'une reclamation, jouee ici le jour meme.
        "DMNED_PARAMETRE_GENERATION", "EVNAT_DATE_TRANSMIS", "EVATDT_DATE_TRAITEMENT",
 "DMEEE_RETRY", "DMEEE_ERREUR", "DATE_RETRY",
        "DMND_EN_COURS", "DMND_FOCUS", "DMND_INTERROMPU", "NUMERO_SOURCE", "DATE_MODIFICATION",
    ];

    private static readonly System.Text.RegularExpressions.Regex Millesime = new(@"^\d\d-");

    /// <summary>Compare les tables, colonne par colonne ; les prix au tarif de leur jour. Rend le nombre d'ecarts.</summary>
    private static async Task<int> ComparerTablesAsync(SqlConnection v2, SqlConnection v3, Dictionary<string, object?> d, Dictionary<string, object?> ecrite, Table[] tables, DateTime jour, TextWriter sortie)
    {
        var ecarts = 0;
        // Le prix que le greffe facturait ce jour-la se lit sur les lignes voisines : RIG_DEV entiere, la copie du jeu n'en a que quelques-unes.
        await using var tarifs = new SqlConnection(Source);
        await tarifs.OpenAsync();
        foreach (var t in tables)
        {
            var (avant, apres) = (await LignesAsync(v2, t.V2, t.Ordre, d), await LignesAsync(v3, t.V3, t.Ordre, ecrite));
            static decimal N(Dictionary<string, object?> x, string c) => x.GetValueOrDefault(c) is { } v and not DBNull ? Convert.ToDecimal(v, CultureInfo.InvariantCulture) : 0;
            List<Dictionary<string, object?>> bruts2 = [], bruts3 = [];
            if (t.Nom == "ARTICLE_UTILISE")
            {
                // Le meme code deux fois : chaque quantite a la sienne. Le titre lie se compare par son code.
                static List<Dictionary<string, object?>> Ranger(List<Dictionary<string, object?>> l)
                {
                    foreach (var a in l.Where(a => a.ContainsKey("ARTUT_ID_TITRE_LIE")))
                        a["ARTUT_TITRE"] = l.Find(x => Equals(x["ARTUT_ID_ARTUT"], a["ARTUT_ID_TITRE_LIE"])) is { } titre ? Millesime.Replace(T(titre, "ARTUT_CODE_ARTICLE"), "") : "";
                    return [.. l.OrderBy(a => T(a, "ARTUT_CODE_ARTICLE"), StringComparer.OrdinalIgnoreCase).ThenBy(a => N(a, "ARTUT_QUANTITE")).ThenBy(a => T(a, "ARTUT_TITRE"), StringComparer.OrdinalIgnoreCase)];
                }
                (avant, apres) = (Ranger(avant), Ranger(apres));
                (bruts2, bruts3) = ([.. avant.Select(a => new Dictionary<string, object?>(a))], [.. apres.Select(a => new Dictionary<string, object?>(a))]);
            }
            if (t.Nom == "FACTURE")
            {
                await AuTarifAsync(tarifs, await LignesAsync(v2, "* FROM dbo.ARTICLE_UTILISE WHERE ARTUT_NUM_DEMANDE = @n", "ARTUT_ID_ARTUT", d), avant, jour, vraie: true);
                await AuTarifAsync(tarifs, await LignesAsync(v3, $"* FROM {Cote("ARTICLE_UTILISE")} WHERE ARTUT_NUM_DEMANDE = @n", "ARTUT_ID_ARTUT", ecrite), apres, DateTime.Today, vraie: false);
            }
            if (t.Nom == "ARTICLE_UTILISE") { await AuTarifAsync(tarifs, avant, [], jour, vraie: true); await AuTarifAsync(tarifs, apres, [], DateTime.Today, vraie: false); }
            if (avant.Count != apres.Count)
            {
                ecarts++;
                string Codes(List<Dictionary<string, object?>> l) => t.Nom == "ARTICLE_UTILISE" ? $" ({string.Join(" ", l.Select(a => T(a, "ARTUT_CODE_ARTICLE")))})" : "";
                sortie.WriteLine($"  ECART {t.Nom} : {avant.Count} ligne(s) en V2{Codes(avant)}, {apres.Count} en V3{Codes(apres)}");
                continue;
            }
            for (var i = 0; i < avant.Count; i++)
                foreach (var c in avant[i].Keys.Where(c => apres[i].ContainsKey(c) && !(c.Contains("_ID_", StringComparison.Ordinal) && !c.Contains("ID_ADRBS", StringComparison.Ordinal)) && !HorsDuGeste.Any(h => c.Contains(h, StringComparison.OrdinalIgnoreCase))))
                {
                    var (p, q) = (await NormaliserAsync(v2, "dbo", c, avant[i][c], jour), await NormaliserAsync(v3, "v3", c, apres[i][c], DateTime.Today));
                    if (string.Equals(p, q, StringComparison.OrdinalIgnoreCase)) continue;
                    // Le meme prix des deux cotes, que la comparaison au tarif du jour ne nomme que d'un cote.
                    if (c is "ARTUT_PRIX_UHT" or "ARTUT_MONTANT_TTC" && bruts2.Count > i && N(bruts2[i], c) == N(bruts3[i], c)) continue;
                    // « le 25/11/2025 » des deux cotes : la relance du jour meme, que la normalisation des dates ne cache que d'un cote.
                    if (avant[i][c] is string ta && apres[i][c] is string tb && ta.Trim().Equals(tb.Trim(), StringComparison.OrdinalIgnoreCase)) continue;
                    // Une date saisie telle quelle (la cloture) est la meme des deux cotes ; une date comptee du geste, autant de jours avant lui.
                    if (avant[i][c] is DateTime da && apres[i][c] is DateTime db && (da.Date == db.Date || (jour - da.Date).Days == (DateTime.Today - db.Date).Days)) continue;
                    // Le numero du XML range en GED : un identifiant neuf a chaque facture, il est la des deux cotes ou d'un seul.
                    if (c == "FACTU_NUMERO_GED_DONNEES_XML" && p.Length > 0 && q.Length > 0) continue;
                    ecarts += Compter(sortie, $"{t.Nom}[{i + 1}]", c, p, q, avant[i]);
                }
            if (avant.Count > 0) sortie.WriteLine($"  {t.Nom} : {avant.Count} ligne(s) comparee(s)");
        }
        return ecarts;
    }

    /// <summary>Les editions de la demande, une a une : la maquette et le libelle les nomment, leur destinataire et leurs reglages se comparent.</summary>
    private static async Task<int> ComparerEditionsAsync(SqlConnection v2, SqlConnection v3, Dictionary<string, object?> d, Dictionary<string, object?> ecrite, DateTime jour, TextWriter sortie, params string[] ensuite)
    {
        const string ordre = "DMNED_CODE_MAQUETTE, DMNED_LIBELLE_DOCUMENT, DMNED_DESIGNATION_DESTINATAIRE, DMNED_ID_DMNED";
        var nees = await LignesAsync(v2, "* FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMND = @d", ordre, d);
        // Un depot de comptes : les editions qu'un agent a refaites une demi-heure ou plus apres la validation (« Reprise d'édition ») ne sont pas celles du geste.
        if (_excuse is not null && nees.RemoveAll(e => e["DMNED_DATE_CREATION"] is DateTime cree && cree > Convert.ToDateTime(d["DMND_DATE_VALIDATION"], CultureInfo.InvariantCulture).AddMinutes(30)) is > 0 and var refaites)
            sortie.WriteLine($"  {refaites} edition(s) refaite(s) apres coup par un agent, hors du geste");
        // La facture reeditee depuis le tableau des factures (source FACTURE), apres la validation d'une modification d'affaire.
        if (_excuserAffaire is not null && nees.RemoveAll(e => T(e, "DMNED_CODE_ENTITE_SOURCE") == "FACTURE" && e["DMNED_DATE_CREATION"] is DateTime le && le > Convert.ToDateTime(d["DMND_DATE_VALIDATION"], CultureInfo.InvariantCulture)) is > 0 and var reeditees)
            sortie.WriteLine($"  {reeditees} facture(s) reeditee(s) apres la validation, hors du geste");
        var neuves = await LignesAsync(v3, "* FROM v2.DEMANDE_EDITION WHERE DMNED_ID_DMND = @d", ordre, ecrite);
        var ecarts = 0;
        static string Nom(Dictionary<string, object?> e) => $"{T(e, "DMNED_CODE_PROCESSUS")} {T(e, "DMNED_LIBELLE_DOCUMENT")}";
        // D'abord les paires sures (le meme courrier au meme destinataire), puis par qualite du destinataire, puis par courrier : un mandataire a change de nom depuis.
        var paires = new Dictionary<Dictionary<string, object?>, Dictionary<string, object?>>();
        bool MemeNom(Dictionary<string, object?> a, Dictionary<string, object?> b) => Nom(a).Equals(Nom(b), StringComparison.OrdinalIgnoreCase);
        foreach (var egales in new Func<Dictionary<string, object?>, Dictionary<string, object?>, bool>[]
                 {
                     (a, b) => MemeNom(a, b) && T(a, "DMNED_DESIGNATION_DESTINATAIRE").Equals(T(b, "DMNED_DESIGNATION_DESTINATAIRE"), StringComparison.OrdinalIgnoreCase),
                     (a, b) => MemeNom(a, b) && T(a, "DMNED_CODE_ENTITE_DESTINATAIRE") == T(b, "DMNED_CODE_ENTITE_DESTINATAIRE"),
                     (a, b) => MemeNom(a, b) && T(a, "DMNED_CODE_ENTITE_DESTINATAIRE").Length == 0,
                     (a, b) => T(a, "DMNED_CODE_MAQUETTE").Length > 0 && T(a, "DMNED_CODE_MAQUETTE") == T(b, "DMNED_CODE_MAQUETTE") && T(a, "DMNED_CODE_ENTITE_DESTINATAIRE") == T(b, "DMNED_CODE_ENTITE_DESTINATAIRE"),
                 })
            foreach (var nee in nees.Where(n => !paires.ContainsKey(n)))
                if (neuves.FirstOrDefault(e => !paires.ContainsValue(e) && egales(nee, e)) is { } trouvee) paires[nee] = trouvee;
        foreach (var nee in nees)
        {
            if (!paires.TryGetValue(nee, out var paire)) { ecarts++; sortie.WriteLine($"  ECART EDITION « {Nom(nee)} » de {T(nee, "DMNED_DESIGNATION_DESTINATAIRE")} : absente de la V3"); continue; }
            neuves.Remove(paire);
            foreach (var c in nee.Keys.Where(c => paire.ContainsKey(c) && !c.Contains("_ID_", StringComparison.Ordinal) && !HorsDuGeste.Any(h => c.Contains(h, StringComparison.OrdinalIgnoreCase)) && !ensuite.Any(h => c.Contains(h, StringComparison.Ordinal)) && c is not ("DMNED_DATE_CREATION" or "DMNED_NUM_ORDRE_GROUPE")))
            {
                var (p, q) = (await NormaliserAsync(v2, "dbo", c, nee[c], jour), await NormaliserAsync(v3, "v3", c, paire[c], DateTime.Today));
                if (c is "DMNED_PARAMETRE_GENERATION" or "DMNED_LES_NUMEROS" or "DMNED_LIBELLE_SOURCE" or "DMNED_VALEUR_ID_SOURCE" or "DMNED_LIBELLE_DOCUMENT")
                    (p, q) = (Chiffres.Replace(p.Replace("JOUR", "9/9/9", StringComparison.Ordinal), "9").Replace(" />", "/>", StringComparison.Ordinal), Chiffres.Replace(q.Replace("JOUR", "9/9/9", StringComparison.Ordinal), "9").Replace(" />", "/>", StringComparison.Ordinal));
                // Un etat Crystal porte le greffe de la base (ETCREA_Avis_3801, RigGreffe.GetRapportCrystal) ; RIG_DEV se dit 9995.
                if (c == "DMNED_CODE_MAQUETTE") (p, q) = (GreffeDuModele.Replace(p, ""), GreffeDuModele.Replace(q, ""));
                if (c == "DMNED_MODE_ENVOI" && p == "8") p = ""; // Une edition imprimee le recoit du service, comme RejouerAudience.cs le dit.
                if (string.Equals(p, q, StringComparison.OrdinalIgnoreCase)) continue;
                if (_excuserEdition is { } excuser && await excuser(c, nee, paire) is { } cause) { sortie.WriteLine($"  excuse EDITION « {Nom(nee)} ».{c} : V2 « {p} », V3 « {q} » -- {cause}"); continue; }
                ecarts += Compter(sortie, $"EDITION « {Nom(nee)} »", c, p, q, nee);
            }
        }
        foreach (var e in neuves) { ecarts++; sortie.WriteLine($"  ECART EDITION « {Nom(e)} » de {T(e, "DMNED_DESIGNATION_DESTINATAIRE")} : en V3 seulement"); }
        sortie.WriteLine($"  EDITIONS : {nees.Count} comparee(s)");
        return ecarts;
    }

    private static readonly System.Text.RegularExpressions.Regex GreffeDuModele = new("(?<=^ETCREA_[A-Za-z]+)_[0-9]{4}$");
}
