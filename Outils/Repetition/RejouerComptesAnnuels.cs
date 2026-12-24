using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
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
/// ses motifs, la facture, ses articles, les editions. Tous les ecarts sont dits : aucun n'est excuse ici.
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
        foreach (var rang in articlesV2.Select(a => T(a, "ARTUT_CODE_ARTICLE")).Where(c => c.Contains("-RCSDCA", StringComparison.Ordinal)).Select(c => c[^1..]))
            await ExecuterSqlAsync(v3, "UPDATE rcs.Relance SET EstFacturee = 0 WHERE IdDiligence = @g AND NumeroOrdre = @o", ("@g", x["EXRCC_ID_DLGRC"]), ("@o", rang));
        if (demat)
            await ExecuterSqlAsync(v3, """
                DECLARE @autre int = (SELECT MIN(DMND_ID_DMND) FROM v2.DEMANDE);
                UPDATE v2.ARTICLE_UTILISE SET ARTUT_NUM_DEMANDE = 'D0000000000' WHERE ARTUT_NUM_DEMANDE = @n;
                UPDATE v2.FACTURE SET FACTU_NUM_DEMANDE = 'D0000000000' WHERE FACTU_NUM_DEMANDE = @n;
                UPDATE v2.DEMANDE_EDITION SET DMNED_ID_DMND = @autre WHERE DMNED_ID_DMND = @d;
                DELETE FROM v2.EXPRIMER WHERE X_EXPRM_ID_DMND = @d;
                UPDATE v2.EVENEMENT_ATTENDU SET EVNAT_ID_DMND = @autre WHERE EVNAT_ID_DMND = @d;
                UPDATE v2.DEMAT_DCA SET DMTDCA_ARCHIVAGE_ETAT = NULL WHERE DMTDCA_ID_DMND = @d;
                UPDATE v2.DEMANDE SET DMND_ETAT_DEMANDE = 'Q', DMND_ID_ACTRC = NULL, DMND_LES_NUMEROS = NULL, DMND_FACTURE = 0, DMND_DATE_VALIDATION = NULL, DMND_DATE_MODIFICATION = NULL,
                       DMND_TEXTE_PARAMETRE = NULL, DMND_ID_CLIENT_EXPEDITION = NULL, DMND_NOM_UTILISATEUR = 'AMISERVICE' WHERE DMND_ID_DMND = @d;
                """, ("@n", d["DMND_NUM_DEMANDE"]), ("@d", idDemande));

        // RIG v2 laisse a 0 les confidentialites de DEMAT_DCA et les relit dans DMTDCA_XML (FluxGeneriqueDca.cs:201-206) ; la reception de la V3 les ecrit dans la ligne
        // (DematComptesAnnuels.cs:395). Le flux rejoue porte ce que la V3 aurait ecrit : la confidentialite deposee, quand RIG v2 n'a pas imprime de bordereau (la case etait celle du flux).
        if (demat && (await LireAsync(v2, "SELECT 1 AS n FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMND = @d AND DMNED_CODE_PROCESSUS = 'CDCA'", ("@d", idDemande))).Count == 0)
            await ExecuterSqlAsync(v3, "UPDATE v2.DEMAT_DCA SET DMTDCA_CONFIDENTIALITE = @c, DMTDCA_RESULTAT_CONFI = @r, DMTDCA_PRESENTATION_SIMPLIFIEE = @s WHERE DMTDCA_ID_DMND = @d", ("@d", idDemande),
                ("@c", Vrai(x["DPTRC_DIFFUSABILITE_CONFIDENTIELLE"])), ("@r", Vrai(x["DPTRC_RESULTAT_CONFIDENTIEL"])), ("@s", Vrai(x["DPTRC_PRESENTATION_SIMPLIFIEE"])));

        // LA SAISIE.
        var valeurs = new Dictionary<string, string>(StringComparer.Ordinal);
        void Saisir(string etape, string champ, string valeur) { if (valeur.Length > 0) valeurs[GesteEcran.Cle(etape, champ)] = valeur; }
        Saisir("Dossier RCS", "Numéro de gestion", T(x, "DSSRC_NUM_GESTION"));
        Saisir("Dossier RCS", "Origine", demat ? "Dématérialisé (INPI, CREFO)" : "Guichet");
        Saisir("Exercices", "Date de clôture", ((DateTime)x["EXRCC_DATE_CLOTURE"]!).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        // Autant de jours avant la validation que dans RIG v2.
        var arrivee = DateTime.Today - (jour - ((DateTime)x["ACTRC_DATE_ARRIVEE"]!).Date);
        Saisir("Exercices", "Date d'arrivée", arrivee.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        if (Vrai(x["DPTRC_DIFFUSABILITE_CONFIDENTIELLE"])) Saisir("Exercices", "Bilan confidentiel", "true");
        if (Vrai(x["DPTRC_RESULTAT_CONFIDENTIEL"])) Saisir("Exercices", "Résultat confidentiel", "true");
        if (Vrai(x["DPTRC_PRESENTATION_SIMPLIFIEE"])) Saisir("Exercices", "Présentation simplifiée", "true");
        if (T(x, "EVENEMENT") == "DCACO") Saisir("Exercices", "Comptes consolidés", "true");
        Saisir("Exercices", "Malgré les avertissements", "true");
        var exprime = (await LireAsync(v2, "SELECT * FROM dbo.EXPRIMER WHERE X_EXPRM_ID_DMND = @d", ("@d", idDemande))).FirstOrDefault() ?? [];
        var facture = (await LireAsync(v2, "SELECT * FROM dbo.FACTURE WHERE FACTU_NUM_DEMANDE = @n", ("@n", d["DMND_NUM_DEMANDE"]))).FirstOrDefault();
        Saisir("Facturation", "Client à facturer", await ClientDuJeuAsync(v3, facture?["FACTU_ID_CLIEN"] ?? exprime.GetValueOrDefault("X_EXPRM_ID_CLIEN"), sortie));
        Saisir("Facturation", "Client d'expédition", await ClientDuJeuAsync(v3, d["DMND_ID_CLIENT_EXPEDITION"], sortie));
        Saisir("Facturation", "Références client", T(exprime, "X_EXPRM_REFERENCES"));
        Saisir("Facturation", "À l'attention de", T(exprime, "X_EXPRM_ALATTENTION"));

        // Une case de frais que l'agent a decochee : RIG v2 n'a facture aucune reclamation.
        if (!demat && !articlesV2.Any(a => T(a, "ARTUT_CODE_ARTICLE").EndsWith("-RCDCAREC", StringComparison.Ordinal))) Saisir("Facturation", "Ajout frais réclamation", "non");

        using var http = new HttpClient { BaseAddress = new Uri(adresse), Timeout = TimeSpan.FromMinutes(3) };
        http.DefaultRequestHeaders.Add("X-RigV3-Compte", jeu.Compte);
        var (json, route) = (new JsonSerializerOptions(JsonSerializerDefaults.Web), RoutesEcransGeneres.GestesPour(jeu.Greffe, "PROC_DCA"));

        // LES RECLAMATIONS D'ABORD, avec leur motif.
        var motifs = await LireAsync(v2, "SELECT MTFEV_CODE_MOTIF, MTFEV_TEXTE_MOTIF, MTFEV_MONTANT_MANQUANT FROM dbo.MOTIF_EVENEMENT JOIN dbo.EVENEMENT_ATTENDU ON EVNAT_ID_EVNAT = MTFEV_ID_EVNAT WHERE EVNAT_ID_DMND = @d ORDER BY MTFEV_NUM_ORDRE", ("@d", idDemande));
        var details = await LireAsync(v2, "SELECT EVATDT_DATE_RECEPTION FROM dbo.EVENEMENT_ATTENDU_DETAIL JOIN dbo.EVENEMENT_ATTENDU ON EVNAT_ID_EVNAT = EVATDT_ID_EVNAT WHERE EVNAT_ID_DMND = @d AND EVATDT_ETAT_DEMANDE = 'N' ORDER BY EVATDT_ID_EVATDT", ("@d", idDemande));
        string Reception(int i) => details[i]["EVATDT_DATE_RECEPTION"] is DateTime r ? (DateTime.Today - (jour - r.Date)).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : "";
        for (var i = 0; i < details.Count; i++)
        {
            var decision = valeurs.Where(v => v.Key != "Facturation › Ajout frais réclamation" && !v.Key.StartsWith("Facturation › Réf", StringComparison.Ordinal) && !v.Key.StartsWith("Facturation › À", StringComparison.Ordinal)).ToDictionary(v => v.Key, v => v.Value);
            var m = motifs.ElementAtOrDefault(Math.Min(i, motifs.Count - 1)) ?? [];
            decision["Réclamation ou refus › Décision"] = "Réclamer";
            decision["Réclamation ou refus › Code du motif"] = T(m, "MTFEV_CODE_MOTIF");
            decision["Réclamation ou refus › Motif"] = T(m, "MTFEV_TEXTE_MOTIF");
            if (m.GetValueOrDefault("MTFEV_MONTANT_MANQUANT") is { } manque) decision["Réclamation ou refus › Montant manquant"] = Convert.ToDecimal(manque, CultureInfo.InvariantCulture).ToString("0.00", CultureInfo.InvariantCulture);
            if (i > 0) decision["Réclamation ou refus › Date de réception"] = Reception(i - 1);
            using var r = await http.PostAsJsonAsync(route, new GesteEcran(TypeGeste.Creer, [], decision), json);
            sortie.WriteLine($"  réclamation d'abord : {(int)r.StatusCode} {(r.IsSuccessStatusCode ? "" : await r.Content.ReadAsStringAsync())}");
        }
        if (details.Count > 0) Saisir("Réclamation ou refus", "Date de réception", Reception(details.Count - 1));

        // LE GESTE.
        var reponse = await http.PostAsJsonAsync(route, new GesteEcran(TypeGeste.Creer, [], valeurs), json);
        var texte = await reponse.Content.ReadAsStringAsync();
        sortie.WriteLine($"{code} {idDemande} (validee le {jour:dd/MM/yyyy}) : {(int)reponse.StatusCode}");
        sortie.WriteLine("  " + (texte.Length > 700 ? texte[..700] + "…" : texte));
        if (!reponse.IsSuccessStatusCode) { sortie.WriteLine($"  {code} {idDemande} : REFUSEE par la V3"); return 1; }
        var idNeuve = demat ? idDemande : Convert.ToInt32((await LireAsync(v3, "SELECT MAX(DMND_ID_DMND) AS n FROM v2.DEMANDE WHERE DMND_CODE_PROSS = 'DCA' AND DMND_ID_DSRCS = @s", ("@s", d["DMND_ID_DSRCS"]))).Single()["n"], CultureInfo.InvariantCulture);
        if (!demat && idNeuve == idDemande) { sortie.WriteLine($"  {code} {idDemande} : aucune demande neuve"); return 1; }
        var ecrite = (await LireAsync(v3, "SELECT * FROM v2.DEMANDE WHERE DMND_ID_DMND = @d", ("@d", idNeuve))).Single();

        var ecarts = await ComparerTablesAsync(v2, v3, d, ecrite, TablesComptes, jour, sortie);
        ecarts += await ComparerEditionsAsync(v2, v3, d, ecrite, jour, sortie);
        sortie.WriteLine($"  {code} {idDemande} : {ecarts} ecart(s)");
        return ecarts == 0 ? 0 : 4;
    }

    /// <summary>La chaine de la copie de RIG v2 du jeu a soi : les demandes tirees y sont entieres ; RIG_DEV n'est pas relue a chaque passe.</summary>
    private static string? CopieDuJeu(string fichier) => PreparationDonneesDev.Lire(fichier) is not { } jeu ? null
        : new SqlConnectionStringBuilder(RigV3.Base.BaseJetable.ServeurDesBancs()) { InitialCatalog = jeu.Copie }.ConnectionString;

    /// <summary>L'abrege du client de RIG v2 dans la V3 ; en sommeil depuis, il est reveille : il etait choisi ce jour-la.</summary>
    private static async Task<string> ClientDuJeuAsync(SqlConnection v3, object? id, TextWriter sortie)
    {
        if (id is null) return "";
        var c = (await LireAsync(v3, "SELECT Abrege, Statut FROM rec.Client WHERE Id = @i", ("@i", id))).SingleOrDefault();
        if (c is null) { sortie.WriteLine($"  client {id} absent du jeu : la V3 propose le sien"); return ""; }
        if (T(c, "Statut") != "A") await ExecuterSqlAsync(v3, "UPDATE rec.Client SET Statut = 'A' WHERE Id = @i", ("@i", id));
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
        // Le XML des parametres, que le service d'edition de la V3 fabrique s'il manque (EditionsRcsV2.cs:44) ; les dates d'une reclamation, jouee ici le jour meme.
        "DMNED_PARAMETRE_GENERATION", "EVNAT_DATE_TRANSMIS", "EVATDT_DATE_TRAITEMENT",
        "DMND_EN_COURS", "DMND_FOCUS", "DMND_INTERROMPU", "NUMERO_SOURCE", "DATE_MODIFICATION",
    ];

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
                    // Une date saisie telle quelle (la cloture) est la meme des deux cotes ; une date comptee du geste, autant de jours avant lui.
                    if (avant[i][c] is DateTime da && apres[i][c] is DateTime db && (da.Date == db.Date || (jour - da.Date).Days == (DateTime.Today - db.Date).Days)) continue;
                    ecarts++;
                    sortie.WriteLine($"  ECART {t.Nom}[{i + 1}].{c} : V2 « {p} », V3 « {q} »");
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
                if (c == "DMNED_MODE_ENVOI" && p == "8") p = ""; // Une edition imprimee le recoit du service, comme RejouerAudience.cs le dit.
                if (string.Equals(p, q, StringComparison.OrdinalIgnoreCase)) continue;
                if (_excuserEdition is { } excuser && await excuser(c, nee, paire) is { } cause) { sortie.WriteLine($"  excuse EDITION « {Nom(nee)} ».{c} : V2 « {p} », V3 « {q} » -- {cause}"); continue; }
                ecarts++;
                sortie.WriteLine($"  ECART EDITION « {Nom(nee)} ».{c} : V2 « {p} », V3 « {q} »");
            }
        }
        foreach (var e in neuves) { ecarts++; sortie.WriteLine($"  ECART EDITION « {Nom(e)} » de {T(e, "DMNED_DESIGNATION_DESTINATAIRE")} : en V3 seulement"); }
        sortie.WriteLine($"  EDITIONS : {nees.Count} comparee(s)");
        return ecarts;
    }
}
