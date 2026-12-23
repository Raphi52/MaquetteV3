using System.Globalization;
using System.Xml;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Socle.EcransGeneres;

namespace RigV3.Serveur.Socle.Editions;

/// <summary>
/// LES DONNEES DES COURRIERS DE SURVEILLANCE DU REGISTRE (conv-3072, 22/12/2026), extraites de la base V3 : la relance pour comptes annuels non deposes
/// (SURV_DCA, 7 669 demandes depuis 2025), la demande de regularisation avant injonction (SURVEILLANCES, 2 148) et l'attestation provisoire de reception
/// (ATTES_PROV_LOT_2, 1 595). Chaque champ porte de la classe de RIG v2 qui l'ecrit (PROC_ProcessusEditionLot2\ProcessusLot1\Etape), nommee sur place.
/// </summary>
internal static partial class FluxEditionsRcs
{
    /// <summary>PlugIn_E_SURV_DCA.CreateDocument : le cout et les pieces d'un depot de comptes, l'en-tete, les exercices relances (« LstIdExer » de la demande).</summary>
    public static async Task<XmlDocument?> RelanceComptesAsync(SqlConnection cn, MoteurModelesHtml.Edition e, DateTime maintenant, CancellationToken ct)
    {
        if (await DemandeAsync(cn, e, ct) is not { } d || await DossierAsync(cn, d.IdDossier, ct) is not { } dossier) return null;
        var g = await GreffeAsync(cn, ct);
        var parametres = await ParametresDeLaDemandeAsync(cn, d.Id, ct);
        var flux = new FluxXml(e.Maquette);
        EtapeGreffe(flux, g);
        await InformationsDcaAsync(flux, cn, dossier, parametres.GetValueOrDefault("NumRelance", ""), maintenant, ct);
        await EnteteAsync(flux, cn, e, d, dossier, g, ct);
        // CaracteristiquesExercice.OPE_LST_EXER : les exercices dans l'ordre de la liste, au singulier ou au pluriel.
        var clotures = new List<string>();
        foreach (var x in parametres.GetValueOrDefault("LstIdExer", "").Split(','))
            if (int.TryParse(x, out var id) && await FluxModelesHtml.LigneAsync(cn, "SELECT DateCloture FROM rcs.Exercice WHERE Id = @id", ct, ("@id", id)) is { } ex)
                clotures.Add(FluxModelesHtml.Texte(ex["DateCloture"]));
        var plusieurs = clotures.Count > 1;
        flux.Etape("caractéristiques exercice", false).Operation("OPE_LST_EXER").Ult("'Exercice clos le'", plusieurs ? "Exercices clos les" : "Exercice clos le")
            .Ult("'de l'exercice clos le'", plusieurs ? "des exercices clos les" : "de l'exercice clos le")
            .Ult("'ce dépôt aurait dû être effectué'", plusieurs ? "ces dépôts auraient dû être effectués" : "ce dépôt aurait dû être effectué")
            .Ult("'le'", plusieurs ? "le" : "respectivement les").Ult("EXER_DATES_CLOTURES", string.Join(", ", clotures));
        return flux.Document;
    }

    /// <summary>PlugIn_E_SURVEILLANCES.CreateDocument : l'en-tete et ce que le greffe demande de regulariser (Caracteristiques123100 : le chef d'injonction que designe la
    /// nature de la premiere diligence de la formalite).</summary>
    public static async Task<XmlDocument?> SurveillanceAsync(SqlConnection cn, MoteurModelesHtml.Edition e, CancellationToken ct)
    {
        if (await DemandeAsync(cn, e, ct) is not { } d || await DossierAsync(cn, d.IdDossier, ct) is not { } dossier) return null;
        var g = await GreffeAsync(cn, ct);
        var flux = new FluxXml(e.Maquette);
        EtapeGreffe(flux, g);
        await EnteteAsync(flux, cn, e, d, dossier, g, ct);
        var diligence = d.IdAction is { } action ? await FluxModelesHtml.LigneAsync(cn, """
            SELECT TOP (1) dl.NatureDiligence, (SELECT TOP (1) c.R_CODECHEF_TEXTE_DEMANDE FROM v2.NATURE_DILIGENCE_PARAM AS p JOIN v2.CODE_CHEF AS c ON c.R_CODECHEF_VALEUR = p.NADIP_VALEUR_PARAM
                                                WHERE p.NADIP_NATURE_DILIGENCE = dl.NatureDiligence AND p.NADIP_CODE_PARAM = 'CodeChef' AND p.NADIP_TYPE_PARAM = 'CritereMetier') AS Demande
            FROM rcs.Diligence AS dl WHERE dl.IdActionRcs = @a ORDER BY dl.Id
            """, ct, ("@a", action)) : null;
        flux.Etape("info 123100", false).Operation("CodeChefInjonction").Ult("CodeChefLibelle", FluxModelesHtml.Texte(diligence?["Demande"]));
        flux.Etape("caractéristiques diligence rcs", false).Operation("DILIGENCE_RCS").Ult("DLGRC_NATURE_DILIGENCE", FluxModelesHtml.Texte(diligence?["NatureDiligence"]));
        return flux.Document;
    }

    /// <summary>PlugIn_E_ATTES_PROV_LOT_2.CreateDocument : l'attestation porte sur la demande dont le numero est la reference du destinataire.</summary>
    public static async Task<XmlDocument?> AttestationProvisoireAsync(SqlConnection cn, MoteurModelesHtml.Edition e, CancellationToken ct)
    {
        var d = await FluxModelesHtml.LigneAsync(cn, """
            SELECT TOP (1) d.DMND_ID_DMND, d.DMND_NUM_DEMANDE, d.DMND_NOM, ds.NumeroGestion, ds.Siren, p.MDPRC_LIBELLE_ECRAN, x.X_EXPRM_ID_CLIEN
            FROM v2.DEMANDE AS d LEFT JOIN rcs.Dossier AS ds ON ds.Id = d.DMND_ID_DSRCS LEFT JOIN v2.MODELE_PROCESSUS AS p ON p.MDPRC_CODE_PROSS = d.DMND_CODE_PROSS
            LEFT JOIN v2.EXPRIMER AS x ON x.X_EXPRM_ID_DMND = d.DMND_ID_DMND
            WHERE d.DMND_NUM_DEMANDE = @n
            """, ct, ("@n", e.Reference));
        if (d is null) return null;
        string V(string colonne) => FluxModelesHtml.Texte(d[colonne]);
        var flux = new FluxXml(e.Maquette);
        EtapeGreffe(flux, await GreffeAsync(cn, ct));
        flux.Etape("Demande", false).Operation("Demande").Ult("Numéro demande", V("DMND_NUM_DEMANDE")).Ult("Nom demande", V("DMND_NOM"));
        flux.Etape("Dossier RCS", false).Operation("Dossier RCS").Ult("Numéro gestion", V("NumeroGestion")).Ult("Numéro siren", V("Siren"));
        flux.Etape("Texte attestation", false).Operation("Demande arrivée")
            .Ult("Site local", FluxModelesHtml.Texte((await FluxModelesHtml.LigneAsync(cn, "SELECT TOP (1) SiteLocal FROM ref.InformationGreffe", ct))?["SiteLocal"])).Ult("Processus", V("MDPRC_LIBELLE_ECRAN"));
        // CaracteristiquesClientDemande : le client qui a exprime la demande, sa designation et son adresse.
        var client = "";
        if (d["X_EXPRM_ID_CLIEN"] is int idClient && await FluxModelesHtml.LigneAsync(cn, """
                SELECT TOP (1) c.Civilite, c.Nom, c.Prenom, cv.LibelleAbrege, a.IdAdresse FROM rec.Client AS c LEFT JOIN ref.Civilite AS cv ON cv.Code = c.Civilite
                LEFT JOIN rec.ClientAdresse AS a ON a.IdClient = c.Id WHERE c.Id = @c ORDER BY a.ParDefaut DESC, a.Id
                """, ct, ("@c", idClient)) is { } c)
        {
            var civilite = FluxModelesHtml.Texte(c["Civilite"]) is "" or "PM" ? "" : FluxModelesHtml.Texte(c["LibelleAbrege"]) + " ";
            client = civilite + FluxModelesHtml.Texte(c["Nom"]) + (c["Prenom"] is string prenom ? " " + prenom : "") + "|"
                     + (c["IdAdresse"] is int adresse ? await AdresseMultiLignesAsync(cn, adresse, ct) : "");
        }
        flux.Etape("Client", false).Operation("Client demande").Ult("Client", client);
        return flux.Document;
    }

    /// <summary>CaracteristiquesDCA : le cout du depot (les articles des reglages SDCA_ARTICLES_DEPOT et, si le greffe facture la relance, SDCA_ARTICLES_RELANCE_n) et les
    /// pieces qu'il demande pour la forme juridique de la societe (la derniere, le rapport du commissaire aux comptes, seulement si elle en a un).</summary>
    private static async Task InformationsDcaAsync(FluxXml flux, SqlConnection cn, Dossier dossier, string relance, DateTime maintenant, CancellationToken ct)
    {
        var etape = flux.Etape("Informations DCA", false);
        var reglages = new List<string> { "SDCA_ARTICLES_DEPOT" };
        if (await GreffeEditions.ReglageAsync(cn, "SDCA_FACTURER_RELANCE", ct) == "1")
        {
            reglages.Add("SDCA_ARTICLES_RELANCE_1");
            if (relance is "2" or "3") reglages.Add("SDCA_ARTICLES_RELANCE_2");
        }
        var articles = new List<(string, int)>();
        foreach (var r in reglages) articles.AddRange((await GreffeEditions.ReglageAsync(cn, r, ct) ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(a => (a, 1)));
        var montant = await ArticlesTarifaires.TtcAsync(cn, maintenant, maintenant, articles, ct);
        etape.Operation("infos DCA").Ult("COUT_DEPOT", montant == 0 ? "" : montant.ToString("00.00", FluxModelesHtml.Fr));
        await using var cmd = new SqlCommand("""
            SELECT ISNULL(a.R_ABREGEPIEC_DEVELOPPE_EDIT, '') FROM v2.COMPATIBILITE_FJUR_PIECE AS c JOIN v2.INSCRIT_PM AS i ON i.INSPM_FORME_JURIDIQUE_UTI = c.CODE_FORME_JURIDIQUE
            LEFT JOIN v2.ABREGE_PIECE AS a ON a.R_ABREGEPIEC_VALEUR = c.CODE_ABREGE_PIECE
            WHERE i.INSPM_ID_DSRCS = @d AND (c.COMPATIBLE_DCA IN ('4', '6', '7') OR (c.COMPATIBLE_DCA = '5' AND EXISTS (SELECT 1 FROM v2.DIRIGEANT AS g
                  WHERE g.DRGNT_ID_DSRCS = @d AND g.DRGNT_SUPPRIME = 0 AND g.DRGNT_FONCTION_DIRIGEANT IN ('CC', 'CCT', 'CCS')))) ORDER BY c.NUM_ORDRE
            """, cn);
        cmd.Parameters.AddWithValue("@d", dossier.Id);
        await using var lu = await cmd.ExecuteReaderAsync(ct);
        while (await lu.ReadAsync(ct)) etape.Operation("pieces DCA").Ult("PIECE", lu.GetString(0));
    }

    /// <summary>Les parametres d'une demande (DMND_TEXTE_PARAMETRE, ListeParametre de RigTools) : « NumRelance=1;LstIdExer=506620, ».</summary>
    private static async Task<Dictionary<string, string>> ParametresDeLaDemandeAsync(SqlConnection cn, int idDemande, CancellationToken ct)
        => (await ScalaireAsync(cn, "SELECT DMND_TEXTE_PARAMETRE FROM v2.DEMANDE WHERE DMND_ID_DMND = @p", idDemande, ct)).Split(';')
            .Select(p => p.Split('=', 2)).Where(p => p.Length == 2).GroupBy(p => p[0].Trim(), StringComparer.Ordinal).ToDictionary(p => p.Key, p => p.Last()[1], StringComparer.Ordinal);
}
