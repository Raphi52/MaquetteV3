using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Repetition;

/// <summary>
/// REJOUER UN VRAI DEPOT D'ACTES (DAS, au guichet ou recu de l'INPI) DANS LA V3 et comparer (lot 23 du plan-30d57fd7, 31/12/2026).
/// L'AVANT : une demande arrivee avant l'agent (DMND_ARRIVEE_SAISIE : le flux de l'INPI) redevient la demande recue, etat Q, sans action ni facture ni edition.
/// LE GESTE : les reclamations d'abord, puis « Valider le depot » par la route de l'ecran, avec les evenements, les actes et les clients de RIG v2. Un texte que RIG v2 propose
/// lui-meme (le libelle du code, celui d'autres depots du meme code) n'est PAS saisi : l'ecran doit le retrouver.
/// COMPARES : les tables des comptes annuels, moins les siennes, plus DEMAT_DAS. Chaque ecart est dit ; une excuse porte sa raison.
/// </summary>
internal static partial class RejouerFormalite
{
    private static Table[] TablesDepotActes =>
        [.. TablesComptes.Where(t => t.Nom != "DEMAT_DCA"), Meme("DEMAT_DAS", "DMTDAS_ID_DMND = @d", "DMTDAS_ID_DMTDAS")];

    /// <summary>Rend 0 sans ecart, 4 avec, 1 si la V3 refuse, 2 pour une demande ou un jeu inutilisable.</summary>
    internal static async Task<int> DepotActesAsync(int idDemande, string adresse, string fichier, TextWriter sortie, string? source)
    {
        if (await OuvrirJeuAsync(fichier, sortie, source ?? CopieDuJeu(fichier)) is not { } jeu) return 2;
        await using var v2 = jeu.V2;
        await using var v3 = jeu.V3;
        var d = (await LireAsync(v2, "SELECT * FROM dbo.DEMANDE WHERE DMND_ID_DMND = @d AND DMND_CODE_PROSS = 'DAS' AND DMND_ETAT_DEMANDE = 'V'", ("@d", idDemande))).SingleOrDefault();
        var x = d is null ? null : (await LireAsync(v2, """
            SELECT p.*, a.ACTRC_DATE_ARRIVEE, a.ACTRC_ID_BDCRC, s.DSSRC_NUM_GESTION
            FROM dbo.ACTION_RCS AS a JOIN dbo.DEPOT_RCS AS p ON p.DPTRC_ID_DPTRC = a.ACTRC_ID_DPTRC LEFT JOIN dbo.DOSSIER_RCS AS s ON s.DSSRC_ID_DSRCS = a.ACTRC_ID_DSRCS
            WHERE a.ACTRC_ID_ACTRC = @a
            """, ("@a", d["DMND_ID_ACTRC"]))).SingleOrDefault();
        if (d is null || x is null) { sortie.WriteLine($"Refuse : {idDemande} n'est pas un depot d'actes valide de la copie."); return 2; }
        var jour = Convert.ToDateTime(d["DMND_DATE_VALIDATION"], CultureInfo.InvariantCulture).Date;
        _jourSource = jour;
        var evenements = await LireAsync(v2, "SELECT * FROM dbo.EVENEMENT_RCS WHERE EVNRC_ID_ACTRC = @a ORDER BY EVNRC_NUM_ORDRE, EVNRC_ID_EVNRC", ("@a", d["DMND_ID_ACTRC"]));
        var actes = await LireAsync(v2, "SELECT * FROM dbo.ACTE_DEPOSE WHERE ACTDP_ID_DPTRC = @p ORDER BY ACTDP_NUM_ORDRE, ACTDP_ID_ACDPS", ("@p", x["DPTRC_ID_DPTRC"]));
        var articles = await LireAsync(v2, "SELECT * FROM dbo.ARTICLE_UTILISE WHERE ARTUT_NUM_DEMANDE = @n", ("@n", d["DMND_NUM_DEMANDE"]));
        var motifs = await LireAsync(v2, "SELECT MTFEV_CODE_MOTIF, MTFEV_TEXTE_MOTIF, MTFEV_MONTANT_MANQUANT FROM dbo.MOTIF_EVENEMENT JOIN dbo.EVENEMENT_ATTENDU ON EVNAT_ID_EVNAT = MTFEV_ID_EVNAT WHERE EVNAT_ID_DMND = @d ORDER BY MTFEV_NUM_ORDRE", ("@d", idDemande));
        var details = await LireAsync(v2, "SELECT EVATDT_DATE_RECEPTION, EVATDT_FRAIS_RECLAMATION FROM dbo.EVENEMENT_ATTENDU_DETAIL JOIN dbo.EVENEMENT_ATTENDU ON EVNAT_ID_EVNAT = EVATDT_ID_EVNAT WHERE EVNAT_ID_DMND = @d AND EVATDT_ETAT_DEMANDE = 'N' ORDER BY EVATDT_ID_EVATDT", ("@d", idDemande));
        if (evenements.Count == 0) { sortie.WriteLine($"  DAS {idDemande} : la copie n'a que l'entete de cette demande, ni evenement ni acte : rien a rejouer."); return 2; }
        var recue = Vrai(d.GetValueOrDefault("DMND_ARRIVEE_SAISIE"));

        // L'AVANT.
        if (recue)
            await ExecuterSqlAsync(v3, """
                DECLARE @autre int = (SELECT MIN(Id) FROM rcs.Demande);
                UPDATE v2.ARTICLE_UTILISE SET ARTUT_NUM_DEMANDE = 'D0000000000' WHERE ARTUT_NUM_DEMANDE = @n;
                UPDATE v2.FACTURE SET FACTU_NUM_DEMANDE = 'D0000000000' WHERE FACTU_NUM_DEMANDE = @n;
                UPDATE v2.DEMANDE_EDITION SET DMNED_ID_DMND = @autre WHERE DMNED_ID_DMND = @d;
                DELETE FROM v2.RECLAMATION_REFUS_A_FACTURER WHERE RRAFA_ID_DMND = @d;
                UPDATE rcs.Reclamation SET IdDemande = @autre WHERE IdDemande = @d;
                UPDATE v2.DEMAT_DAS SET DMTDAS_ARCHIVAGE_ETAT = NULL WHERE DMTDAS_ID_DMND = @d;
                UPDATE rcs.Demande SET IdClient = NULL, ReferenceClient = NULL, AttentionClient = NULL, Etat = 'Q', CreeLe = @cree, Numeros = NULL, EstFacturee = 0,
                       ValideeLe = NULL, ModifieeLe = NULL, Parametre = NULL, IdClientExpedition = NULL WHERE Id = @d;
                DELETE FROM rcs.DemandeObjet WHERE IdDemande = @d AND Nature = 'Action' AND Role = 'Principal';
                """, ("@n", d["DMND_NUM_DEMANDE"]), ("@d", idDemande), ("@cree", Convert.ToDateTime(d["DMND_DATE_CREATION"], CultureInfo.InvariantCulture).AddDays((DateTime.Today - jour).Days)));

        // LA SAISIE. Une date du jour du geste devient aujourd'hui, dans le texte aussi ; les autres restent.
        var valeurs = new Dictionary<string, string>(StringComparer.Ordinal);
        void Saisir(string etape, string champ, string valeur) { if (valeur.Length > 0) valeurs[GesteEcran.Cle(etape, champ)] = valeur; }
        string Jour(string t) => t.Replace(jour.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture), DateTime.Today.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture), StringComparison.Ordinal);
        DateTime? Le(object? v) => v is DateTime t ? t.Date == jour ? DateTime.Today : t.Date : null;
        string Champ(object? v) => Le(v)?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "";
        string EnLigne(object? v) => Le(v)?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) ?? "";
        await using var rig = new SqlConnection(Source);
        await rig.OpenAsync();
        // Le texte propose : celui de cinq autres lignes du meme code au moins, a la date pres.
        async Task<string> TapeAsync(string table, string colCode, string colTexte, string code, string texte)
        {
            if (texte.Length == 0) return "";
            var motif = System.Text.RegularExpressions.Regex.Replace(texte.Replace("[", "[[]", StringComparison.Ordinal).Replace("%", "[%]", StringComparison.Ordinal).Replace("_", "[_]", StringComparison.Ordinal), @"\d\d/\d\d/\d{4}", "__/__/____");
            var memes = await LireAsync(rig, $"SELECT TOP (6) 1 AS n FROM dbo.{table} WHERE {colCode} = @c AND {colTexte} LIKE @t", ("@c", code), ("@t", motif));
            return memes.Count > 5 ? "" : Jour(texte).ReplaceLineEndings(" ");
        }
        Saisir("Dossier", "N° de gestion ou de non-inscrit", T(x, "DSSRC_NUM_GESTION") is { Length: > 0 } gestion ? gestion : T(d, "DMND_NUM_INDICATIF"));
        if (recue) Saisir("Dépôt", "N° de la demande reprise", T(d, "DMND_NUM_DEMANDE"));
        // La date de depot : comptee du geste ; un depot regularise apres coup garde son ecart a la validation.
        Saisir("Dépôt", "Date de dépôt", Decalee(x["DPTRC_DATE"], jour));
        Saisir("Dépôt", "Date d'arrivée", Decalee(x["ACTRC_DATE_ARRIVEE"], jour));
        if (Vrai(x["DPTRC_GRATUIT"])) Saisir("Dépôt", "Dépôt gratuit INPI", "true");
        if (recue && (await LireAsync(v2, "SELECT 1 AS n FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMND = @d AND DMNED_CODE_MAQUETTE = 'CDAS_2_IMP'", ("@d", idDemande))).Count > 0) Saisir("Dépôt", "Numérisation manuelle", "true");
        var autres = new List<string>();
        foreach (var e in evenements)
        {
            var (code, texte) = (T(e, "EVNRC_CODE_EVENEMENT_RCS"), await TapeAsync("EVENEMENT_RCS", "EVNRC_CODE_EVENEMENT_RCS", "EVNRC_TEXTE_EVENEMENT", T(e, "EVNRC_CODE_EVENEMENT_RCS"), T(e, "EVNRC_TEXTE_EVENEMENT")));
            if (e != evenements[0]) { autres.Add($"{code} {EnLigne(e["EVNRC_DATE_EFFET"])} {texte}".Replace("  ", " ", StringComparison.Ordinal).Trim()); continue; }
            Saisir("Évènement RCS", "Code de l'évènement", code);
            Saisir("Évènement RCS", "Date d'effet", Champ(e["EVNRC_DATE_EFFET"]));
            Saisir("Évènement RCS", "Texte", texte);
        }
        Saisir("Évènement RCS", "Autres évènements", string.Join('\n', autres));
        autres.Clear();
        foreach (var a in actes)
        {
            var (code, texte) = (T(a, "ACTDP_ABREGE_PIECE"), await TapeAsync("ACTE_DEPOSE", "ACTDP_ABREGE_PIECE", "ACTDP_DESCRIPTION", T(a, "ACTDP_ABREGE_PIECE"), T(a, "ACTDP_DESCRIPTION")));
            if (a != actes[0]) { autres.Add($"{code} {EnLigne(a["ACTDP_DATE"])} {texte}".Trim()); continue; }
            Saisir("Actes déposés", "Pièce", code);
            Saisir("Actes déposés", "Date de l'acte", Champ(a["ACTDP_DATE"]));
            Saisir("Actes déposés", "Description", texte);
        }
        Saisir("Actes déposés", "Autres actes", string.Join('\n', autres));
        var facture = (await LireAsync(v2, "SELECT * FROM dbo.FACTURE WHERE FACTU_NUM_DEMANDE = @n", ("@n", d["DMND_NUM_DEMANDE"]))).FirstOrDefault();
        var exprime = (await LireAsync(v2, "SELECT * FROM dbo.EXPRIMER WHERE X_EXPRM_ID_DMND = @d", ("@d", idDemande))).FirstOrDefault() ?? [];
        Saisir("Facturation", "Client à facturer", await ClientDuJeuAsync(v3, facture?["FACTU_ID_CLIEN"] ?? exprime.GetValueOrDefault("X_EXPRM_ID_CLIEN"), sortie));
        Saisir("Facturation", "Client d'expédition", await ClientDuJeuAsync(v3, d["DMND_ID_CLIENT_EXPEDITION"], sortie));
        Saisir("Facturation", "Références client", T(exprime, "X_EXPRM_REFERENCES"));
        Saisir("Facturation", "À l'attention de", T(exprime, "X_EXPRM_ALATTENTION"));
        // Un courriel qui n'est pas celui du flux, c'est l'agent qui l'a tape ou garde du client.
        if (recue && (await LireAsync(v2, """
                SELECT TOP (1) e.DMNED_ADRESSE_MAIL_DESTINATAIRE AS Tape FROM dbo.DEMANDE_EDITION AS e JOIN dbo.DEMAT_DAS AS m ON m.DMTDAS_ID_DMND = e.DMNED_ID_DMND
                WHERE e.DMNED_ID_DMND = @d AND e.DMNED_CODE_PROCESSUS = 'FACT' AND e.DMNED_ADRESSE_MAIL_DESTINATAIRE > ''
                  AND CHARINDEX('<adresseEmail>' + e.DMNED_ADRESSE_MAIL_DESTINATAIRE + '<', CONVERT(varchar(max), m.DMTDAS_XML_PAIEMENT)) = 0
                ORDER BY e.DMNED_ID_DMNED
                """, ("@d", idDemande))).FirstOrDefault() is { } tape)
            Saisir("Facturation", "Courriel du client", T(tape, "Tape"));
        // Le courrier de reclamation, edite et facture jusqu'a la fin juillet 2025 (DEMAT_EDITER_COURRIER_RECLAMATION, cree le 23/07/2025).
        await ExecuterSqlAsync(v3, "UPDATE soc.Reglage SET Valeur = @v, AuteurModif = N'rejeu', DateModif = SYSDATETIME() WHERE Code = 'DEMAT_EDITER_COURRIER_RECLAMATION'", ("@v", jour < new DateTime(2025, 7, 30) ? "1" : "0"));

        using var http = new HttpClient { BaseAddress = new Uri(adresse), Timeout = TimeSpan.FromMinutes(3) };
        http.DefaultRequestHeaders.Add("X-RigV3-Compte", jeu.Compte);
        var (json, route) = (new JsonSerializerOptions(JsonSerializerDefaults.Web), RoutesEcransGeneres.GestesPour(jeu.Greffe, "PROC_DAS"));

        // LES RECLAMATIONS D'ABORD. RIG v2 garde le depot en attente : seul le motif compte, l'agent n'a encore rien verifie.
        for (var i = 0; i < details.Count; i++)
        {
            var decision = valeurs.Where(v => !v.Key.StartsWith("Facturation › Réf", StringComparison.Ordinal) && !v.Key.StartsWith("Facturation › À", StringComparison.Ordinal)).ToDictionary(v => v.Key, v => v.Value);
            var m = motifs.ElementAtOrDefault(Math.Min(i, motifs.Count - 1)) ?? [];
            if (i == details.Count - 1 && motifs.Count > details.Count)
                decision["Réclamation ou refus › Autres motifs"] = string.Join('\n', motifs.Skip(details.Count).Select(a => T(a, "MTFEV_CODE_MOTIF") + " : " + T(a, "MTFEV_TEXTE_MOTIF").ReplaceLineEndings(" ")));
            decision["Réclamation ou refus › Décision"] = "Réclamer";
            decision["Réclamation ou refus › Code du motif"] = T(m, "MTFEV_CODE_MOTIF");
            decision["Réclamation ou refus › Motif"] = T(m, "MTFEV_TEXTE_MOTIF");
            if (m.GetValueOrDefault("MTFEV_MONTANT_MANQUANT") is { } manque) decision["Réclamation ou refus › Montant manquant"] = Convert.ToDecimal(manque, CultureInfo.InvariantCulture).ToString("0.00", CultureInfo.InvariantCulture);
            // Les frais de ce jour-la : le reglage DCA_INPI_CODE_ARTICLE_RECLAM est passe a « - » depuis (0 aujourd'hui).
            if (recue && details[i]["EVATDT_FRAIS_RECLAMATION"] is { } frais) decision["Réclamation ou refus › Frais de réclamation"] = Convert.ToDecimal(frais, CultureInfo.InvariantCulture).ToString("0.00", CultureInfo.InvariantCulture);
            if (i > 0) decision["Réclamation ou refus › Date de réception"] = Decalee(details[i - 1]["EVATDT_DATE_RECEPTION"], jour);
            using var r = await http.PostAsJsonAsync(route, new GesteEcran(TypeGeste.Creer, [], decision), json);
            sortie.WriteLine($"  réclamation d'abord : {(int)r.StatusCode} {(r.IsSuccessStatusCode ? "" : await r.Content.ReadAsStringAsync())}");
        }
        if (details.Count > 0) Saisir("Réclamation ou refus", "Date de réception", Decalee(details[^1]["EVATDT_DATE_RECEPTION"], jour));

        // LE GESTE.
        var reponse = await http.PostAsJsonAsync(route, new GesteEcran(TypeGeste.Creer, [], valeurs), json);
        var retour = await reponse.Content.ReadAsStringAsync();
        sortie.WriteLine($"DAS {idDemande} ({(recue ? "INPI" : "guichet")}, validee le {jour:dd/MM/yyyy}) : {(int)reponse.StatusCode}");
        sortie.WriteLine("  " + (retour.Length > 700 ? retour[..700] + "…" : retour));
        if (!reponse.IsSuccessStatusCode) { sortie.WriteLine($"  DAS {idDemande} : REFUSEE par la V3"); return 1; }
        var idNeuve = recue ? idDemande : Convert.ToInt32((await LireAsync(v3, "SELECT MAX(DMND_ID_DMND) AS n FROM {DEMANDE} WHERE DMND_CODE_PROSS = 'DAS'")).Single()["n"], CultureInfo.InvariantCulture);
        if (!recue && idNeuve == idDemande) { sortie.WriteLine($"  DAS {idDemande} : aucune demande neuve"); return 1; }
        var ecrite = (await LireAsync(v3, "SELECT * FROM {DEMANDE} WHERE DMND_ID_DMND = @d", ("@d", idNeuve))).Single();

        var clientModifie = (await LireAsync(v2, "SELECT CLIEN_DATE_DERNIERE_MODIF AS m FROM dbo.CLIENT WHERE CLIEN_ID_CLIEN IN (@c, @e)", ("@c", facture?["FACTU_ID_CLIEN"] ?? 0), ("@e", d["DMND_ID_CLIENT_EXPEDITION"] ?? 0))).Any(c => c["m"] is DateTime m && m.Date > jour);
        var pm = (await LireAsync(v2, "SELECT TOP (1) INSPM_FORME_JURIDIQUE_UTI AS Forme FROM dbo.INSCRIT_PM WHERE INSPM_ID_DSRCS = @s ORDER BY INSPM_ID_INSPM DESC", ("@s", d["DMND_ID_DSRCS"]))).FirstOrDefault() ?? [];
        (_excuse, _excusesComptes) = (new(recue, jour, clientModifie, Renumerote: T(x, "DSSRC_NUM_GESTION") != T(d, "DMND_NUM_INDICATIF"), FormeActuelle: T(pm, "Forme"),
            NomActuel: d["DMND_ID_DSRCS"] is null ? "" : await NomDepuisAsync(d, jour), FactureRefaite: false, CourrielAuDepot: false, Depot: true), 0);
        var ecarts = await ComparerTablesAsync(v2, v3, d, ecrite, TablesDepotActes, jour, sortie);
        ecarts += await ComparerEditionsAsync(v2, v3, d, ecrite, jour, sortie);
        sortie.WriteLine($"  DAS {idDemande} : {ecarts} ecart(s), {_excusesComptes} excuse(s), articles de RIG v2 : {string.Join(' ', articles.Select(a => T(a, "ARTUT_CODE_ARTICLE")))}");
        _excuse = null;
        return ecarts == 0 ? 0 : 4;
    }
}
