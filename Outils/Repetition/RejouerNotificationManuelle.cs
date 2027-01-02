using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Repetition;

/// <summary>
/// REJOUER LES NOTIFICATIONS A LA MAIN DE RIG v2 (NOTIF, lot 32 du plan-30d57fd7, 02/01/2027), par l'ecran PROC_NOTIF : la meme formalite, le meme greffe, le meme client. La notification de la demande est la
/// derniere de son action : la saisie a la main arrive apres celles que la formalite avait faites. L'etat et l'encaissement, que l'echange et la comptabilite changent ensuite, ne se comparent pas ; seul se compare
/// « jamais par lettre-cheque » (0), pose a la saisie.
/// </summary>
internal static partial class RejouerFormalite
{
    // Une propriete : Guichets, dans un autre fichier, la lit pendant l'initialisation de la classe.
    private static Table[] TablesNotification =>
    [
        Meme("DEMANDE", "DMND_ID_DMND = @d", "DMND_ID_DMND"),
        Meme("ARRIVEE", "ARRV_ID_ARRV = (SELECT DMND_ID_ARRV FROM {DEMANDE} WHERE DMND_ID_DMND = @d)", "ARRV_ID_ARRV"),
        Meme("NOTIFICATION", "", "ANNONCE") with
        {
            V2 = "RTRIM(n.NTFXML_TYPE_NOTIFICATION) AS TYPE_NOTIFICATION, RTRIM(n.NTFXML_CODE_GREFFE) AS GREFFE, RTRIM(n.NTFXML_TYPE_DESTINATAIRE) AS QUALITE, CASE WHEN n.NTFXML_ID_ENCMT = 0 THEN 'EDI' ELSE '' END AS REGLEMENT, RTRIM(t.TYPNXL_TYPE_NOTIFICATION_EDI) AS ANNONCE, " +
                 "CONVERT(varchar(10), t.TYPNXL_DATE_EFFET, 120) AS EFFET, RTRIM(m.NTXMDT_NOM_MANDATAIRE) AS MANDATAIRE, RTRIM(m.NTXMDT_CIVILITE) AS CIVILITE, RTRIM(m.NTXMDT_NOM) AS NOM, RTRIM(m.NTXMDT_PRENOM) AS PRENOM, RTRIM(m.NTXMDT_DESTINATAIRE_PAIEMENT) AS PAIEMENT " +
                 "FROM dbo.DEMANDE AS q JOIN dbo.NOTIFICATION_RCS_XML AS n ON n.NTFXML_ID_NTFXML = (SELECT MAX(x.NTFXML_ID_NTFXML) FROM dbo.NOTIFICATION_RCS_XML AS x WHERE x.NTFXML_ID_ACTRC = q.DMND_ID_ACTRC) " +
                 "LEFT JOIN dbo.TYPE_NOTIFICATION_RCS_XML AS t ON t.TYPNXL_ID_NTFXML = n.NTFXML_ID_NTFXML LEFT JOIN dbo.NOTIFICATION_RCS_XML_MANDATAIRE AS m ON m.NTXMDT_ID_NTXMDT = n.NTFXML_ID_NTXMDT WHERE q.DMND_ID_DMND = @d",
            V3 = "n.TypeNotification AS TYPE_NOTIFICATION, n.CodeGreffe AS GREFFE, n.TypeDestinataire AS QUALITE, CASE WHEN n.Reglement = N'AReglerEdi' THEN 'EDI' ELSE '' END AS REGLEMENT, o.Evenement AS ANNONCE, CONVERT(varchar(10), o.DateEffet, 120) AS EFFET, " +
                 "n.Mandataire AS MANDATAIRE, n.CiviliteMandataire AS CIVILITE, n.NomMandataire AS NOM, n.PrenomMandataire AS PRENOM, n.DestinatairePaiement AS PAIEMENT " +
                 "FROM edi.NotificationGreffe AS n LEFT JOIN edi.NotificationObjet AS o ON o.IdNotificationGreffe = n.Id WHERE n.Domaine = N'Rcs' AND n.IdDemande = @d",
        },
        Meme("EXPRIMER", "X_EXPRM_ID_DMND = @d", "X_EXPRM_ID_CLIEN"),
        Meme("FACTURE", "FACTU_NUM_DEMANDE = @n", "FACTU_NUMERO_FACTURE"),
        Meme("ARTICLE_UTILISE", "ARTUT_NUM_DEMANDE = @n", "CASE WHEN ARTUT_CODE_ARTICLE LIKE '__-%' THEN SUBSTRING(ARTUT_CODE_ARTICLE, 4, 20) ELSE ARTUT_CODE_ARTICLE END, ARTUT_ID_ARTUT"),
        Meme("LIGNE_EDITION", "LGEDT_ID_DMND = @d", "LGEDT_CODE_MODELE_DOC"),
        Meme("INFO_DESTINATAIRE", "INFDS_ID_INFDS IN (SELECT LGEDT_ID_INFDS FROM {LIGNE_EDITION} WHERE LGEDT_ID_DMND = @d)", "INFDS_ID_CLIEN, INFDS_ID_INFDS"),
    ];

    private static async Task<string?> JouerNotificationAsync(SqlConnection v2, SqlConnection v3, HttpClient http, string greffe, Dictionary<string, object?> d, TextWriter sortie)
    {
        var id = Convert.ToInt32(d["DMND_ID_DMND"], CultureInfo.InvariantCulture);
        var n = (await LireAsync(v2, "SELECT TOP (1) " + TablesNotification.Single(t => t.Nom == "NOTIFICATION").V2, ("@d", id))).SingleOrDefault();
        var formalite = (await LireAsync(v2, "SELECT i.INSRC_NUM_CHRONO AS c, s.DSSRC_NUM_GESTION AS g FROM dbo.ACTION_RCS AS a JOIN dbo.INSCRIPTION_RCS AS i ON i.INSRC_ID_INSRC = a.ACTRC_ID_INSRC JOIN dbo.DOSSIER_RCS AS s ON s.DSSRC_ID_DSRCS = a.ACTRC_ID_DSRCS WHERE a.ACTRC_ID_ACTRC = @a",
            ("@a", d["DMND_ID_ACTRC"]))).SingleOrDefault();
        var client = (await LireAsync(v2, "SELECT TOP (1) X_EXPRM_ID_CLIEN AS c FROM dbo.EXPRIMER WHERE X_EXPRM_ID_DMND = @d", ("@d", id))).SingleOrDefault()?["c"];
        if (n is null || formalite is null || client is null) { sortie.WriteLine($"NOTIF {id} : sa notification, sa formalite ou son client n'est pas dans le jeu"); return null; }
        // Mis en sommeil depuis, le client etait actif ce jour-la.
        await ExecuterSqlAsync(v3, "UPDATE fac.Client SET Statut = 'A' WHERE Id = @c AND Statut <> 'A'", ("@c", client));
        var s = new Dictionary<string, string>
        {
            ["Dossier RCS › Numéro de gestion"] = T(formalite, "g"), ["Dossier RCS › Formalité à notifier"] = T(formalite, "c"), ["Notification › Greffe à prévenir"] = T(n, "GREFFE"),
            ["Notification › Qualité de ce greffe"] = T(n, "QUALITE"), ["Notification › Type de notification"] = T(n, "TYPE_NOTIFICATION"),
            ["Facturation › Client à facturer"] = T((await LireAsync(v3, "SELECT Abrege AS a FROM fac.ClientNomme WHERE Id = @c", ("@c", client))).FirstOrDefault() ?? d, "a"),
        };
        var json = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        async Task<(int Code, string Texte)> Poster(bool verifier)
        {
            var r = await http.PostAsJsonAsync(RoutesEcransGeneres.GestesPour(greffe, "PROC_NOTIF"), new GesteEcran(TypeGeste.Creer, [], s) { Verifier = verifier }, json);
            return ((int)r.StatusCode, await r.Content.ReadAsStringAsync());
        }
        // « Vérifier » propose l'annonce et les articles ; l'agent garde ou choisit l'annonce, et ajoute l'affranchissement.
        var (verifie, propose) = await Poster(true);
        var propositions = verifie < 300 ? JsonSerializer.Deserialize<ResultatGeste>(propose, json)!.Propositions : new Dictionary<string, string>();
        var annonce = propositions.GetValueOrDefault("Notification › Évènement annoncé", "");
        s["Notification › Évènement annoncé"] = T(n, "ANNONCE");
        var ajoutes = await LireAsync(v2, "SELECT ARTUT_CODE_ARTICLE AS c, ARTUT_QUANTITE AS q FROM dbo.ARTICLE_UTILISE WHERE ARTUT_NUM_DEMANDE = @n AND ARTUT_CODE_ARTICLE LIKE '80%' ORDER BY ARTUT_ID_ARTUT", ("@n", d["DMND_NUM_DEMANDE"]));
        if (ajoutes.Count > 0) s["Facturation › Articles"] = string.Join("\n", new[] { propositions.GetValueOrDefault("Facturation › Articles", "") }.Concat(ajoutes.Select(x => $"{T(x, "c")} x {T(x, "q")}")));
        var (code, brut) = await Poster(false);
        var texte = Regex.Unescape(brut);
        sortie.WriteLine($"NOTIF {id} du {d["DMND_DATE_CREATION"]:dd/MM/yyyy}, {T(n, "TYPE_NOTIFICATION")} au greffe {T(n, "GREFFE")} ({T(n, "QUALITE")}), annonce proposee « {annonce} », choisie « {T(n, "ANNONCE")} »{(ajoutes.Count > 0 ? ", articles ajoutes " + string.Join(", ", ajoutes.Select(x => T(x, "c"))) : "")} : {code}");
        if (code < 300 && Regex.Match(texte, @": demande (D\d+) validée") is { Success: true } m) return m.Groups[1].Value;
        sortie.WriteLine("  REFUSE par la V3 : " + texte);
        return null;
    }
}
