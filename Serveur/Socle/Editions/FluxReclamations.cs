using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Socle.EcransGeneres;

namespace RigV3.Serveur.Socle.Editions;

/// <summary>
/// LES DONNEES DES RECLAMATIONS ET DES RETOURS (lot 6 du plan-9ec7f16d, 23/12/2026), extraites de la base V3.
/// 1. Les modeles RIG .html, dont un greffon C# de RIG v2 ecrit le XML (PROC_ProcessusEditionLot2\Extraction) : la reclamation d'une formalite (ARECLAREJ_LOT2),
///    son refus (ARECLARET_LOT2), la demande de regularisation d'une divergence sur les beneficiaires effectifs (DIVERGENCE_LOT2) et sa relance (SURV_DBE).
///    La V3 ecrit les champs que leurs modeles lisent ; « frais Reclam » (LOT2_ARECLARET_23) n'en est pas un : RIG v2 ecrit « frais reclam », que sa fusion, sensible a
///    la casse, ne trouve pas.
/// 2. Les modeles « lot 1 » (<see cref="ModelesLotUn"/>), dont le moteur C++ de RIG v2 rejoue le processus : ARECLAREJ et ARECLARET (reclamation et retour des comptes
///    annuels), BORDACTE (bordereau d'une inscription). Chaque champ est porte de sa definition M_ULT (relevee dans RIG_DEV le 23/12/2026) et de son programme (VB6\Bin Ult,
///    « Bin Ult Dot Net »), nomme sur place.
/// NON REPRIS, nomme : les montants en francs du greffe de Papeete ; l'interlocuteur d'une correction (demande dont le processus commence par « X » : le dernier
/// agent de l'action, 7INTERLOC) ; le site internet du greffe, troisieme ligne de l'adresse d'en-tete (ref.Greffe ne le porte pas ; vide a Grenoble).
/// </summary>
internal static partial class FluxEditionsRcs
{
    // ------------------------------------------------------------------------------------------------------------- LES MODELES RIG .html

    /// <summary>PlugIn_E_ARECLAREJ_LOT2.CreateDocument : l'en-tete, la mise en attente et ce que le greffe reclame.</summary>
    public static async Task<XmlDocument?> ReclamationAsync(SqlConnection cn, MoteurModelesHtml.Edition e, CancellationToken ct)
    {
        if (await DemandeAsync(cn, e, ct) is not { } d || await DossierAsync(cn, d.IdDossier, ct) is not { } dossier) return null;
        var g = await GreffeAsync(cn, ct);
        var flux = new FluxXml(e.Maquette);
        EtapeGreffe(flux, g);
        await EnteteAsync(flux, cn, e, d, dossier, g, ct);
        var lettre = flux.Etape("texte lettre", false);
        await ALattentionDeAsync(lettre, cn, d, ct);
        lettre.Operation("objet de l'envoi").Ult("texte objet attente", "Suite au contrôle de légalité et de conformité du greffier, nous vous informons que votre demande "
            + await DeCategorieAsync(cn, d, ct) + " a été mise en attente par les services du greffe.");
        if (await AttenduAsync(cn, d.Id, ct) is { } attendu) EtapeAttendu(flux, d, attendu);
        return flux.Document;
    }

    /// <summary>PlugIn_E_ARECLARET_LOT2.CreateDocument : l'en-tete, le refus (avec ou sans reclamation avant lui), ses motifs, les articles cites, le juge.</summary>
    public static async Task<XmlDocument?> RetourAsync(SqlConnection cn, MoteurModelesHtml.Edition e, CancellationToken ct)
    {
        if (await DemandeAsync(cn, e, ct) is not { } d || await DossierAsync(cn, d.IdDossier, ct) is not { } dossier) return null;
        var g = await GreffeAsync(cn, ct);
        var flux = new FluxXml(e.Maquette);
        EtapeGreffe(flux, g);
        await EnteteAsync(flux, cn, e, d, dossier, g, ct);
        var attendu = await AttenduAsync(cn, d.Id, ct);
        var cloture = DateTime.TryParse((await ParametresDeLaDemandeAsync(cn, d.Id, ct)).GetValueOrDefault("DateCloture"), FluxModelesHtml.Fr, DateTimeStyles.None, out var dc)
            ? dc.ToString("dd/MM/yyyy", FluxModelesHtml.Fr) : null;
        var lettre = flux.Etape("texte lettre", false);
        await ALattentionDeAsync(lettre, cn, d, ct);
        lettre.Operation("objet de l'envoi")
            .Ult("objet envoi DCA direct", cloture is null ? "" : $"Suite au contrôle de conformité effectué par le greffe, votre demande de dépôt des comptes annuels de l’exercice clos le {cloture} a été refusée pour les motifs suivants :")
            .Ult("objet envoi DCA apres recla", cloture is null || attendu?.DerniereReclamation is not { } reclamee ? ""
                : $"Dans le cadre de votre demande de dépôts des comptes annuels de l’exercice clos le {cloture}, il vous a été demandé par courrier en date du {reclamee.ToString("dd/MM/yyyy", FluxModelesHtml.Fr)} de fournir les renseignements ou pièces manquants suivants :");
        EtapeAttendu(flux, d, attendu ?? new Attendu("", "", "", null, 0m, 0m, []));
        // DetailArticles.OpeArticles : une liasse d'un centre de formalites (PSSGC_CFE autre que « G »), et l'immatriculation d'une societe (lot « 98M »).
        var liasse = d.IdPassageCfe is { } idCfe ? (await ScalaireAsync(cn, "SELECT PSSGC_CFE FROM v2.PASSAGE_CFE WHERE PSSGC_ID_PSSGC = @p", idCfe, ct)).Trim() : "";
        var boap = d.Processus == "BOAP";   // un depot d'acte : ni avis au centre de formalites, ni juge competent
        var duCentre = !boap && liasse is not ("" or "G");
        var immatriculation = duCentre && d.IdAction is { } idAction
                              && await ScalaireAsync(cn, "SELECT TOP (1) 1 FROM v2.CFE_LOT_ACTION WHERE LOTAC_ID_ACTRC = @p AND LOTAC_LISTE_CODE_EVT = '98M'", idAction, ct) == "1";
        flux.Etape("articles", false).Operation("articles").Ult("Article R.123-97 alinéa 3 et 5 du code de commerce", "Article R.123-97 alinéa 3 et 5 du code de commerce.")
            .Ult("Article 3", duCentre ? "Nous avisons par ailleurs le centre de formalités des entreprises compétent de cette décision de refus, lequel la répercutera à tous les organismes concernés (article R. 123-83 al.2 du code de commerce)" : "")
            .Ult("Article 3 supp", immatriculation ? "Je vous rappelle que la procédure de suppression du numéro SIREN est mise en œuvre et qu'il est interdit à la société, qui ne dispose pas de la personnalité morale, d'utiliser ce numéro et le numéro de TVA intracommunautaire qui vous ont été communiqués" : "");
        // ReferencesARECLARET : la civilite du premier dirigeant (de l'inscrit pour une personne physique), le juge competent selon le type du dossier. Les
        // champs « introduction texte », « d'inscription/de publication », « actes et ou rien » sont vides dans RIG v2 (« todo »).
        flux.Etape("references ARECLARET", false).Operation("références ARECLARET").Ult("civilite", await CiviliteDuDossierAsync(cn, dossier, ct))
            .Ult("type dossier RCS", boap ? "" : dossier.TypeRcs.Length > 0 && dossier.TypeRcs[0] is 'C' or 'D' ? "Président du tribunal judiciaire  " + await VilleDuTribunalAsync(cn, ct) + "."
                : "Juge commis à la surveillance du régistre du commerce et des sociétés  " + await DeNomDuGreffeAsync(cn, ct) + ".")
            .Ult("immat sauf transfert", "des modifications statutaires ");
        // BOAP.OpeCondiBOAP : une operation vide, toujours ecrite ; LOT2_ARECLARET_23 et _24 n'impriment les articles R. 123-139 a R. 123-142 que si elle est la.
        flux.Etape("BOAP", false).Operation("condi BOAP");
        return flux.Document;
    }

    /// <summary>PlugIn_E_DIVERGENCE_LOT2.CreateDocument : l'en-tete et les points contestes, par beneficiaire (CaracteristiquesDivergence : les beneficiaires dans
    /// l'ordre de leur numero ; une divergence « societe sans declaration » n'a pas de beneficiaire).</summary>
    public static async Task<XmlDocument?> DivergenceAsync(SqlConnection cn, MoteurModelesHtml.Edition e, CancellationToken ct)
    {
        if (await DemandeAsync(cn, e, ct) is not { IdAction: { } idAction } d || await DossierAsync(cn, d.IdDossier, ct) is not { } dossier) return null;
        var g = await GreffeAsync(cn, ct);
        var flux = new FluxXml(e.Maquette);
        EtapeGreffe(flux, g);
        await EnteteAsync(flux, cn, e, d, dossier, g, ct);
        var details = new List<(int Beneficiaire, string Code, string Libelle, string Nom, string Prenom)>();
        await using (var cmd = new SqlCommand("""
            SELECT ISNULL(t.IdBeneficiaireEffectif, 0), t.TypeDivergence, ISNULL(r.Libelle, ''), ISNULL(b.NomUsage, ''), ISNULL(b.Prenoms, '')
            FROM rcs.DivergenceDetail AS t LEFT JOIN rcs.TypeDivergence AS r ON r.Code = t.TypeDivergence
            LEFT JOIN rcs.BeneficiaireNomme AS b ON b.Id = t.IdBeneficiaireEffectif
            WHERE t.IdDivergence = (SELECT TOP (1) Id FROM rcs.Divergence WHERE IdAction = @a ORDER BY Id) ORDER BY t.Id
            """, cn))
        {
            cmd.Parameters.AddWithValue("@a", idAction);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) details.Add((r.GetInt32(0), r.GetString(1).Trim(), r.GetString(2), r.GetString(3), r.GetString(4)));
        }
        const string sansDeclaration = "BE_DIV_ABS";
        var etape = flux.Etape("caractéristiques Divergence", false);
        foreach (var parBeneficiaire in details.GroupBy(x => x.Beneficiaire).OrderBy(x => x.Key))
        {
            if (parBeneficiaire.Key <= 0)
            {
                if (parBeneficiaire.Where(x => x.Code == sansDeclaration).Select(x => x.Libelle).FirstOrDefault() is { } absente)
                    etape.Operation("DETAIL_DIVERGENCE_ABS_BE").Ult("DIVREF_LIBELLE", absente).Ult("Concernant", "Concernant la société :");
                continue;
            }
            var points = parBeneficiaire.Where(x => x.Code != sansDeclaration).ToList();
            if (points.Count == 0) continue;
            etape.Operation("BENEFICIAIRE_EFFECTIF").Ult("Concernant", $"Concernant {points[0].Prenom} {points[0].Nom} :");
            foreach (var x in points) etape.Operation("DETAIL_DIVERGENCE").Ult("DIVREF_CODE_REFERENCE", x.Code).Ult("DIVREF_LIBELLE", x.Libelle);
        }
        return flux.Document;
    }

    /// <summary>PlugIn_E_SURV_DBE.CreateDocument : l'en-tete et le cout de la relance (CaracteristiquesRBE : un rappel « BENH » pour une societe immatriculee avant
    /// le 01/08/2017, une relance « BENM » sinon, au tarif du jour).</summary>
    public static async Task<XmlDocument?> RelanceBeneficiairesAsync(SqlConnection cn, MoteurModelesHtml.Edition e, DateTime maintenant, CancellationToken ct)
    {
        if (await DemandeAsync(cn, e, ct) is not { } d || await DossierAsync(cn, d.IdDossier, ct) is not { } dossier) return null;
        var g = await GreffeAsync(cn, ct);
        var flux = new FluxXml(e.Maquette);
        EtapeGreffe(flux, g);
        await EnteteAsync(flux, cn, e, d, dossier, g, ct);
        var ancienne = await ScalaireAsync(cn, "SELECT CASE WHEN DateImmatriculation < '20170801' THEN 1 ELSE 0 END FROM rcs.Dossier WHERE Id = @p", dossier.Id, ct) == "1";
        var montant = await ArticlesTarifaires.TtcAsync(cn, maintenant, maintenant, [("21-1", 1), (ancienne ? "21-BEHISTO" : "21-84-1", 1), ("801", 1)], ct);
        flux.Etape("info RBE", false).Operation("infos RBE").Ult("MT_RELANCE", montant.ToString("0.##", FluxModelesHtml.Fr));
        return flux.Document;
    }

    // ------------------------------------------------------------------------------------------------------------- CE QUE LE GREFFE RECLAME

    /// <summary>L'evenement attendu d'une demande (Demande.EvenementAttendu : le premier qui n'est pas « RETOURNER ») : son texte, sa date, celle de sa derniere reclamation, ses
    /// frais, et ses motifs que rien n'a encore leves (MTFEV_ETAT_SURVENU = 0).</summary>
    private sealed record Attendu(string Texte, string Transmis, string Rejet, DateTime? DerniereReclamation, decimal Frais, decimal FraisSuite, List<(string Code, string Texte)> Motifs);

    private static async Task<Attendu?> AttenduAsync(SqlConnection cn, int idDemande, CancellationToken ct)
    {
        if (await FluxModelesHtml.LigneAsync(cn, """
                SELECT TOP (1) e.EVNAT_ID_EVNAT, e.EVNAT_DATE_TRANSMIS, e.EVNAT_FRAIS_RECLAMATION, t.R_TYPEEVENEM_DEVELOPPE_EDIT, t.R_TYPEEVENEM_UTILISABLE_SAISIE
                FROM v2.EVENEMENT_ATTENDU AS e LEFT JOIN v2.TYPE_EVENEMENT AS t ON t.R_TYPEEVENEM_VALEUR = e.EVNAT_TYPE_EVENEMENT
                WHERE e.EVNAT_ID_DMND = @d AND ISNULL(e.EVNAT_TYPE_EVENEMENT, '') <> 'RETOURNER' ORDER BY e.EVNAT_ID_EVNAT
                """, ct, ("@d", idDemande)) is not { } e) return null;
        var id = (int)e["EVNAT_ID_EVNAT"]!;
        var motifs = new List<(string, string)>();
        await using (var cmd = new SqlCommand("""
            SELECT ISNULL(MTFEV_CODE_MOTIF, ''), ISNULL(MTFEV_TEXTE_MOTIF, '') FROM v2.MOTIF_EVENEMENT WHERE MTFEV_ID_EVNAT = @e AND MTFEV_ETAT_SURVENU = 0 ORDER BY MTFEV_ID_MTFEV
            """, cn))
        {
            cmd.Parameters.AddWithValue("@e", id);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) motifs.Add((r.GetString(0).Trim(), r.GetString(1)));
        }
        var suites = await FluxModelesHtml.LigneAsync(cn, """
            SELECT (SELECT TOP (1) EVATDT_DATE_TRAITEMENT FROM v2.EVENEMENT_ATTENDU_DETAIL WHERE EVATDT_ID_EVNAT = @e AND EVATDT_ETAT_DEMANDE = 'N' ORDER BY EVATDT_ID_EVATDT DESC) AS Rejet,
                   (SELECT MAX(EVATDT_DATE_TRAITEMENT) FROM v2.EVENEMENT_ATTENDU_DETAIL WHERE EVATDT_ID_EVNAT = @e AND EVATDT_ETAT_DEMANDE = 'N') AS Derniere,
                   (SELECT TOP (1) EVATDT_FRAIS_RECLAMATION FROM v2.EVENEMENT_ATTENDU_DETAIL WHERE EVATDT_ID_EVNAT = @e AND EVATDT_DATE_RECEPTION IS NULL ORDER BY EVATDT_ID_EVATDT) AS Frais
            """, ct, ("@e", id));
        var saisissable = e["R_TYPEEVENEM_UTILISABLE_SAISIE"] is true;
        return new Attendu(saisissable ? FluxModelesHtml.Texte(e["R_TYPEEVENEM_DEVELOPPE_EDIT"]) : "", saisissable ? FluxModelesHtml.Texte(e["EVNAT_DATE_TRANSMIS"]) : "",
            FluxModelesHtml.Texte(suites?["Rejet"]), suites?["Derniere"] as DateTime?, e["EVNAT_FRAIS_RECLAMATION"] as decimal? ?? 0m, suites?["Frais"] as decimal? ?? 0m, motifs);
    }

    /// <summary>EvtAttenduAndMotifEvt : l'evenement, puis un motif par operation, precede d'un tiret, suivi d'un retour a la ligne.</summary>
    private static void EtapeAttendu(FluxXml flux, Demande d, Attendu a)
    {
        var etape = flux.Etape("éditer évènement attendu et motif", false);
        etape.Operation("EVENEMENT_ATTENDU").Ult("EVNAT_TYPE_EVENEMENT", a.Texte).Ult("EVNAT_DATE_TRANSMIS", a.Transmis).Ult("DATE_REJET", a.Rejet).Ult("DMND_NUM_DEMANDE", d.Numero);
        foreach (var (code, texte) in a.Motifs)
            etape.Operation("MOTIF_EVENEMENT").Ult("MTFEV_CODE_MOTIF", code).Ult("MTFEV_TEXTE_MOTIF", (texte.StartsWith('-') ? texte : "- " + texte) + "|");
    }

    /// <summary>La civilite de la lettre de refus : celle du premier dirigeant d'une societe (rcs.Dirigeant.Ordre), de l'inscrit d'une entreprise individuelle ; sinon « Madame, Monsieur ».
    /// RIG v2 ne charge les dirigeants que d'un dossier principal (DossierRCS.isType1).</summary>
    private static async Task<string> CiviliteDuDossierAsync(SqlConnection cn, Dossier dossier, CancellationToken ct)
    {
        var code = dossier.IdInscritPm is not null
            ? dossier.TypeRcs is [_, '1', ..] ? await ScalaireAsync(cn, """
                SELECT TOP (1) ISNULL(Civilite, CASE WHEN EstPhysique = 1 THEN '' ELSE 'PM' END) FROM rcs.DirigeantNomme WHERE IdDossier = @p ORDER BY Ordre
                """, dossier.Id, ct) : ""
            : dossier.Pp ? await ScalaireAsync(cn, "SELECT TOP (1) Civilite FROM rcs.InscritPhysique WHERE IdDossier = @p", dossier.Id, ct) : "";
        return code.Trim() is "" or "PM" ? "Madame, Monsieur" : await FluxModelesHtml.DeveloppeAsync(cn, "CIVILITE", "CIVILITE", code.Trim(), ct);
    }

    private static async Task<string> DeNomDuGreffeAsync(SqlConnection cn, CancellationToken ct) => (await MoteurModelesHtml.GreffeAsync(cn, ct)).GetValueOrDefault("DeNomMin", "");

    private static async Task<string> VilleDuTribunalAsync(SqlConnection cn, CancellationToken ct)
        => FluxModelesHtml.Texte((await FluxModelesHtml.LigneAsync(cn, "SELECT TOP (1) DeVilleTgi FROM ref.InformationGreffe", ct))?["DeVilleTgi"]) is { Length: > 0 } ville
            ? ville : await DeNomDuGreffeAsync(cn, ct);

    // ------------------------------------------------------------------------------------------------------------- LES MODELES « LOT 1 »

    /// <summary>Les donnees d'une edition « lot 1 », dans la forme du XML des modeles RIG .html ; null : la V3 ne reprend pas son processus, ou ses entites manquent.</summary>
    internal static async Task<XmlDocument?> LotUnAsync(SqlConnection cn, ModelesLotUn.Edition e, DateTime maintenant, CancellationToken ct)
    {
        if (!ModelesLotUn.Processus.TryGetValue(e.Maquette, out var processus)) return null;
        if (await FluxModelesHtml.LigneAsync(cn, """
                SELECT d.DMND_NUM_DEMANDE, d.DMND_CODE_PROSS, d.DMND_ID_UTLST, d.DMND_ID_ACTRC, ISNULL(d.DMND_ID_DSRCS, a.IdDossier) AS IdDossier, d.DMND_ID_INSCR, d.DMND_ID_FMEDT, d.DMND_ID_AFFRE,
                       d.DMND_ID_CLIENT_EXPEDITION, d.DMND_NUM_LIAISON, d.DMND_ETAT_DEMANDE, a.DateArrivee, a.IdPassageCfe, u.Prenom, u.Nom, u.Abrege
                FROM v2.DEMANDE AS d LEFT JOIN rcs.Action AS a ON a.Id = d.DMND_ID_ACTRC LEFT JOIN soc.Compte AS u ON u.IdV2 = d.DMND_ID_UTLST
                WHERE d.DMND_ID_DMND = @d
                """, ct, ("@d", e.IdDemande)) is not { } d) return null;
        var flux = new FluxXml(e.Maquette);
        return await (processus switch
        {
            "BORDACTE" => BordereauInscriptionAsync(flux, cn, d, ct),
            "ARECLAREJ" or "ARECLARET" => ComptesAnnuelsAsync(flux, cn, e, processus, d, maintenant, ct),
            _ => RequisitionAsync(flux, cn, e, processus, d, maintenant, ct), // les documents d'une commande (DocumentsRequisition.cs)
        }) ? flux.Document : null;
    }

    /// <summary>ARECLAREJ et ARECLARET : la reclamation et le retour d'un depot de comptes annuels.</summary>
    private static async Task<bool> ComptesAnnuelsAsync(FluxXml flux, SqlConnection cn, ModelesLotUn.Edition e, string processus, Dictionary<string, object?> d, DateTime maintenant, CancellationToken ct)
    {
        if (await DossierAsync(cn, d["IdDossier"] as int?, ct) is not { } dossier) return false;
        string V(string c) => FluxModelesHtml.Texte(d[c]).Trim();
        var g = await GreffeAsync(cn, ct);
        var dest = await DestinataireLotUnAsync(cn, e, ct);
        await ReferencesLotUnAsync(flux, cn, e, d, dossier, dest, g, ct);
        await PolitesseLotUnAsync(flux, cn, dest, ct);

        var attendu = await AttenduAsync(cn, e.IdDemande, ct);
        var motifs = flux.Etape(processus == "ARECLARET" ? "evenement_attendu (retour)" : "évènement, motif", false);
        foreach (var (code, texte) in attendu?.Motifs ?? [])
            motifs.Operation("motif").Ult("code motif", code).Ult("texte motif", texte.Trim() is not { Length: > 0 } t ? "" : t.StartsWith('-') ? t : "- " + t);
        // La declaration de confidentialite a remplir suit la lettre quand elle est reclamee : celle de la micro-entreprise (CONFI) ou de la petite entreprise (CONFIR).
        if (attendu?.Motifs.Any(m => m.Code == "CONFI") == true) motifs.Operation("conditionnelle selon motif");
        if (attendu?.Motifs.Any(m => m.Code == "CONFIR") == true) motifs.Operation("conditionnelle sauf CONFIR");

        var cout = new CoutDuDepot(cn, e.IdDemande, V("DMND_NUM_DEMANDE"), d, dossier.Id, dest?["IdAdresse"] as int?, dest?["IdClient"] as int?, attendu, maintenant);
        var infos = flux.Etape("infos Refus_Reclam", false).Operation("Info DCA")
            .Ult("Date Clot Reclam", (await ParametresDeLaDemandeAsync(cn, e.IdDemande, ct)).GetValueOrDefault("DateCloture", "")).Ult("frais Reclam", await cout.PhraseDesFraisAsync(ct));
        if (processus == "ARECLARET") infos.Ult("montant DCA", await cout.MontantDuRefusAsync(ct)).Ult("NB encaissement", await cout.RemboursementAsync(ct));

        await AdresseLotUnAsync(flux, cn, g, await cout.EstDematerialiseAsync(ct), ct);
        return true;
    }

    /// <summary>INFO_DESTINATAIRE : celui de l'edition ; null si elle n'en porte pas (ce que DemandeEdition.CreateInfoDestinataire en ferait est alors pris dans l'edition).</summary>
    private static async Task<Dictionary<string, object?>?> DestinataireLotUnAsync(SqlConnection cn, ModelesLotUn.Edition e, CancellationToken ct)
        => e.IdDestinataire is { } idDest ? await FluxModelesHtml.LigneAsync(cn, """
            SELECT INFDS_REFERENCES_CLIENT AS Refs, INFDS_CIVILITE AS Civilite, INFDS_ALATTENTION AS Attention, INFDS_BLOC_ADRESSE AS Bloc, INFDS_ID_ADRBS AS IdAdresse, INFDS_ID_CLIEN AS IdClient
            FROM v2.INFO_DESTINATAIRE WHERE INFDS_ID_INFDS = @i
            """, ct, ("@i", idDest)) : null;

    /// <summary>L'etape « références » : celles du client, les notres, celles du dossier (s'il y en a un), l'interlocuteur.</summary>
    /// <param name="bordereau">Le bordereau des actes commandes (DASL) : la civilite de l'inscrit suit les references du dossier, et sans destinataire l'adresse reste blanche.</param>
    private static async Task ReferencesLotUnAsync(FluxXml flux, SqlConnection cn, ModelesLotUn.Edition e, Dictionary<string, object?> d, Dossier? dossier, Dictionary<string, object?>? dest, Greffe g, CancellationToken ct, bool bordereau = false)
    {
        string V(string c) => FluxModelesHtml.Texte(d[c]).Trim();
        string D(string c) => FluxModelesHtml.Texte(dest?[c]).Trim();
        var references = dest is not null ? D("Refs") : await ScalaireAsync(cn, "SELECT TOP (1) FACTU_REFERENCES_CLIENT FROM v2.FACTURE WHERE FACTU_NUM_DEMANDE = @p", V("DMND_NUM_DEMANDE"), ct);
        var bloc = (dest is not null ? D("Bloc") : bordereau ? "" : e.Designation + "|" + e.BlocAdresse).Replace("\r\n", "|", StringComparison.Ordinal);

        var etape = flux.Etape("références", false);
        etape.Operation("références client").Ult("'non indiquées'", references.Length == 0 ? "non indiquées" : "").Ult("références client", references).Ult("adresse destinataire", bloc);
        var liaison = V("DMND_NUM_LIAISON");
        etape.Operation("nos références").Ult("N° de gestion", dossier?.NumeroGestion).Ult("'N° de liaison :'", liaison.Length > 0 ? "N° de liaison :" : "").Ult("N° de liaison", liaison)
            .Ult("'N° de demande :'", "N° de demande :").Ult("N° de demande", V("DMND_NUM_DEMANDE"))
            .Ult("separateur/Liaison", d["DMND_NUM_LIAISON"] is null ? "" : "/"); // 0SINN : la barre suit un numero de liaison renseigne, meme vide
        if (d["DMND_ID_ACTRC"] is int action && await ScalaireAsync(cn, "SELECT i.NumeroChrono FROM rcs.Action AS a JOIN rcs.InscriptionRegistre AS i ON i.Id = a.IdInscriptionRegistre WHERE a.Id = @p", action, ct) is { Length: > 0 } chrono)
            etape.Dernier.Ult("'N° chrono :'", "N° chrono :").Ult("N° chrono", chrono).Ult("separateur/", "/");
        var siren = dossier is null ? "" : SirenFormate(dossier.Siren) is { Length: > 0 } sf ? sf : dossier.Siren;
        var pp = dossier is { Pp: true } ? await FluxModelesHtml.LigneAsync(cn, """
            SELECT TOP (1) c.LibelleDeveloppe AS Civilite, i.Prenoms, i.Patronyme
            FROM rcs.InscritPhysique AS i LEFT JOIN ref.Civilite AS c ON c.Code = i.Civilite WHERE i.IdDossier = @d
            """, ct, ("@d", dossier.Id)) : null;
        etape.Operation("références dossier").Ult("N° SIREN", siren).Ult("RCS_VILLE", siren.Length > 0 ? "RCS " + g.Ville : "").Ult("N° de gestion", dossier?.NumeroGestion)
            .Ult("PM dénomination d'usage", dossier?.Denomination).Ult("PP civilité", Capitale(FluxModelesHtml.Texte(pp?["Civilite"]))).Ult("PP prénoms", FluxModelesHtml.Texte(pp?["Prenoms"]))
            .Ult("PP patronyme", FluxModelesHtml.Texte(pp?["Patronyme"])).Ult("separateur/", siren.Length > 0 ? "/" : "");
        // 7CIVILITE : celle de la personne physique, sinon « ND » (Madame, Monsieur).
        if (bordereau)
            etape.Dernier.Ult("civilité", (FluxModelesHtml.Texte(pp?["Civilite"]) is { Length: > 0 } c ? Capitale(c) : Capitale(await ScalaireAsync(cn, "SELECT LibelleDeveloppe FROM ref.Civilite WHERE Code = @p", "ND", ct))) + ",");
        // 7INTERLOC : l'agent de la demande, ses initiales si le reglage le veut.
        var interlocuteur = await GreffeEditions.ReglageAsync(cn, "INITIALES_POUR_INTERLOCUTEUR", ct) == "1" ? V("Abrege")
            : (V("Prenom").Length > 0 ? PremieresMajuscules(V("Prenom")) + " " : "") + V("Nom").ToUpper(FluxModelesHtml.Fr);
        etape.Operation("interlocuteur").Ult("interlocuteur", interlocuteur).Ult("'Votre interlocuteur :'", interlocuteur.Length > 0 ? "Interlocuteur :" : "");
    }

    /// <summary>L'etape « texte lettre » : la civilite, ou « A l'attention de », et la formule de politesse.</summary>
    private static async Task PolitesseLotUnAsync(FluxXml flux, SqlConnection cn, Dictionary<string, object?>? dest, CancellationToken ct)
    {
        string D(string c) => FluxModelesHtml.Texte(dest?[c]).Trim();
        // 7CIVATTN, 7CIVILITE, 7POLS : a l'attention de quelqu'un, pas de civilite ; sans civilite, « ND » (Madame, Monsieur).
        var (attention, civilite) = (D("Attention"), D("Civilite") is { Length: > 0 } c ? c : "ND");
        var cv = await FluxModelesHtml.LigneAsync(cn, "SELECT LibelleDeveloppe, PolitesseSimple FROM ref.Civilite WHERE Code = @c", ct, ("@c", attention.Length > 0 ? "ND" : civilite));
        flux.Etape("texte lettre", false).Operation("à l'att. de, vocatif et politesse")
            .Ult("civilité", attention.Length > 0 || FluxModelesHtml.Texte(cv?["LibelleDeveloppe"]) is not { Length: > 0 } libelle ? "" : Capitale(libelle) + ",")
            .Ult("'A l'attention de'", attention.Length > 0 ? "A l'attention de" : "").Ult("à l'attention de", attention).Ult("formule politesse", FluxModelesHtml.Texte(cv?["PolitesseSimple"]));
    }

    /// <summary>L'etape « adresse greffe » ; sans courriel pour un depot dematerialise.</summary>
    private static Task AdresseLotUnAsync(FluxXml flux, SqlConnection cn, Greffe g, bool sansCourriel, CancellationToken ct) => AdresseLotUnAsync(flux.Etape("adresse greffe", false), cn, g, sansCourriel, ct);

    /// <summary>Son operation « Adresse greffe », que d'autres processus rangent dans une etape a eux (CNIRC).</summary>
    private static async Task AdresseLotUnAsync(FluxXml.Noeud etape, SqlConnection cn, Greffe g, bool sansCourriel, CancellationToken ct)
    {
        // ADRESGR : les trois lignes de pied de page, et l'adresse de l'expediteur ; le courriel du greffe, sauf pour un depot dematerialise (NOADRMAIL).
        var gr = await FluxModelesHtml.LigneAsync(cn, "SELECT SuiteAdresse, NumeroVoie, TypeVoie, NomVoie, BoitePostale, CodePostal, LocalitePostale, Cedex, Courriel, NomGreffe, LibelleEdition FROM ref.Greffe WHERE Code = @c",
                                                   ct, ("@c", g.Code));
        string A(string col) => FluxModelesHtml.Texte(gr?[col]).Trim();
        var typeVoie = await FluxModelesHtml.DeveloppeAsync(cn, "TYPE_VOIE", "TYPEVOIE", A("TypeVoie"), ct, "SIMPLIFIE_EDIT");
        var expediteur = $"{A("SuiteAdresse")} {A("NumeroVoie")} {typeVoie} {A("NomVoie")} {(A("BoitePostale").Length > 0 ? "BP " + A("BoitePostale") : "")}|{A("CodePostal")} {A("LocalitePostale")} "
                         + A("Cedex") switch { "" => "", "." => "Cedex", var x => "Cedex " + x };
        etape.Operation("Adresse greffe").Ult("Site Local", await ScalaireAsync(cn, "SELECT TOP (1) SiteLocal FROM ref.InformationGreffe WHERE CodeGreffe = @p", g.Code, ct)).Ult("adresse greffe", Regex.Replace(g.AdresseGreffe, @"\|{2,}", "|")).Ult("adresse greffe DCA", Regex.Replace(expediteur, " {2,}", " "))
            .Ult("localité", A("LibelleEdition")).Ult("nom", A("NomGreffe")).Ult("MailRejet", sansCourriel ? "" : A("Courriel"));
    }

    /// <summary>BORDACTE : le bordereau colle au dossier d'une inscription, d'une mention en marge ou d'une radiation.</summary>
    private static async Task<bool> BordereauInscriptionAsync(FluxXml flux, SqlConnection cn, Dictionary<string, object?> d, CancellationToken ct)
    {
        if (d["DMND_ID_INSCR"] is not int idInscription || d["DMND_ID_FMEDT"] is not int idFormalite
            || await FluxModelesHtml.LigneAsync(cn, """
                SELECT i.NumeroInscription, i.DateInscription, t.R_TYPEINSCRI_DEVELOPPE_EDIT AS Type, c.MontantTotal AS Montant, c.Monnaie AS Monnaie
                FROM rec.Inscription AS i LEFT JOIN v2.TYPE_INSCRIPTION AS t ON t.R_TYPEINSCRI_VALEUR = i.TypeInscription LEFT JOIN rec.Creance AS c ON c.Id = i.IdCreance
                WHERE i.Id = @i
                """, ct, ("@i", idInscription)) is not { } inscription
            || await FluxModelesHtml.LigneAsync(cn, """
                SELECT f.FMEDT_ID_INSCR, f.FMEDT_ID_MNMRG, m.MNMRG_DATE, m.MNMRG_TEXTE_MENTION, f.FMEDT_ID_RDTTL, r.RDTTL_DATE_RADIATION
                FROM v2.FORMALITE_ENDETTEMENT AS f LEFT JOIN v2.MENTION_MARGINALE AS m ON m.MNMRG_ID_MNMRG = f.FMEDT_ID_MNMRG LEFT JOIN v2.RADIATION_TOTALE AS r ON r.RDTTL_ID_RDTTL = f.FMEDT_ID_RDTTL
                WHERE f.FMEDT_ID_FMEDT = @f
                """, ct, ("@f", idFormalite)) is not { } formalite) return false;
        string V(string c) => FluxModelesHtml.Texte(d[c]).Trim();
        var g = await GreffeAsync(cn, ct);
        // NINS3LI : l'annee, le type et le rang sur trois lignes ; CONTROLEUR : « L.Cr », la premiere lettre du prenom et les deux premieres du nom.
        var numero = FluxModelesHtml.Texte(inscription["NumeroInscription"]).Trim();
        var type = numero.Length > 11 ? 2 : 1;
        var (prenom, nom) = (V("Prenom"), V("Nom"));
        var etape = flux.Etape("caractéristiques d'une inscription", false);
        etape.Operation("date, type et n° d'inscription").Ult("N° de demande", V("DMND_NUM_DEMANDE")).Ult("code processus", V("DMND_CODE_PROSS"))
            .Ult("Nom controleur", prenom.Length > 0 && nom.Length > 1 ? $"{prenom[..1].ToUpper(FluxModelesHtml.Fr)}.{nom[..1].ToUpper(FluxModelesHtml.Fr)}{nom[1..2].ToLower(FluxModelesHtml.Fr)}" : "")
            .Ult("N° d'inscription 3 lignes", numero.Length > 5 ? $"{numero[..4]}|{numero.Substring(4, type)}|{numero[(4 + type)..]}" : numero);
        etape.Operation("Adresse greffe").Ult("adresse greffe", Regex.Replace(g.AdresseGreffe, @"\|{2,}", "|"));

        // 0SICIVPM : une societe n'a pas de civilite ; 7CDS et 7CDA : la forme simplifiee de la civilite, la forme abregee de la forme juridique.
        var debiteur = await FluxModelesHtml.LigneAsync(cn, """
            SELECT TOP (1) DBEND_CIVILITE, DBEND_DESIGNATION, DBEND_DENOMINATION, DBEND_FORME_JURIDIQUE_UTI FROM v2.DEBITEUR_END WHERE DBEND_ID_INSCR = @i ORDER BY DBEND_NUM_ORDRE, DBEND_ID_DBEND
            """, ct, ("@i", idInscription));
        string B(string c) => FluxModelesHtml.Texte(debiteur?[c]).Trim();
        flux.Etape("caractéristiques du débiteur", false).Operation("identité débiteur")
            .Ult("civilité", B("DBEND_CIVILITE") is "MR" or "MLLE" or "MME" or "ME" ? await FluxModelesHtml.DeveloppeAsync(cn, "CIVILITE", "CIVILITE", B("DBEND_CIVILITE"), ct, "SIMPLIFIE_EDIT") : "")
            .Ult("désignation du débiteur", B("DBEND_DESIGNATION")).Ult("dénomination", B("DBEND_DENOMINATION"))
            .Ult("forme juridique", await FluxModelesHtml.DeveloppeAsync(cn, "FORME_JURIDIQUE_UTI", "FORMEJURID", B("DBEND_FORME_JURIDIQUE_UTI"), ct, "ABREGE_EDIT"));

        // Une operation n'est la que si la formalite porte son objet (0IDLE6) : l'inscription (avec son bien et son montant), la mention ou la radiation.
        var actes = flux.Etape("Formalite endettement", false);
        var id = idFormalite.ToString(CultureInfo.InvariantCulture);
        actes.Operation("Formalite endettement").Ult("Num", id).Ult("code barre", $"AB{g.Code}I{id}");
        if (formalite["FMEDT_ID_MNMRG"] is int)
            actes.Operation("Mention en marge").Ult("Date mention", FluxModelesHtml.Texte(formalite["MNMRG_DATE"])).Ult("Titre mention", FluxModelesHtml.Texte(formalite["MNMRG_TEXTE_MENTION"]));
        // Le modele lit « Radiation totale », que le processus nomme « texte radiation » : cette ligne reste vide chez RIG v2 aussi.
        if (formalite["FMEDT_ID_RDTTL"] is int) actes.Operation("Radiation").Ult("Date radiation", FluxModelesHtml.Texte(formalite["RDTTL_DATE_RADIATION"]));
        if (formalite["FMEDT_ID_INSCR"] is not int) return true;
        actes.Operation("Inscription").Ult("type inscription", FluxModelesHtml.Texte(inscription["Type"])).Ult("date d'inscription", FluxModelesHtml.Texte(inscription["DateInscription"]));
        if (int.TryParse(await ScalaireAsync(cn, "SELECT TOP (1) BNCNC_ID_ADRBS FROM v2.BIEN_CONCERNE WHERE BNCNC_ID_INSCR = @p ORDER BY BNCNC_ID_BNCNC", idInscription, ct), out var idAdresse))
            actes.Operation("Adresse bien").Ult("ETIQUETTE ADRESSE", await EtiquetteAsync(cn, idAdresse, ct));
        // 7MNC : un montant de plus de trois caracteres avec ses milliers et ses centimes (« 1 235,00 »), un plus court tel quel (« 100 »).
        if (inscription["Montant"] is decimal montant)
        {
            var brut = montant.ToString("0.####", FluxModelesHtml.Fr);
            actes.Operation("Montant inscription").Ult("montant total", brut.Length > 3 ? montant.ToString("#,##0.00", FluxModelesHtml.Fr).Replace('\u202F', ' ').Replace('\u00A0', ' ') : brut)
                .Ult("monnaie", FluxModelesHtml.Texte(inscription["Monnaie"]));
        }
        return true;
    }

    // ------------------------------------------------------------------------------------------------------------- LES MONTANTS DU DEPOT

    /// <summary>Ce que coutent une reclamation et un refus de comptes annuels (7FACTRECLM, 7MNTREFUDC, 7TXTREMB de « Bin Ult Dot Net\ULT_RCS_ADMIN_NET »).</summary>
    private sealed class CoutDuDepot(SqlConnection cn, int idDemande, string numero, Dictionary<string, object?> d, int idDossier, int? idAdresse, int? idClientDestinataire, Attendu? attendu,
                                     DateTime maintenant)
    {
        private (bool Lu, string? Origine, bool Inpi) _demat;

        /// <summary>Le tarif de la date de la liasse, a defaut de l'arrivee de la formalite, si elle vient d'un centre de formalites ; sinon celui du jour.</summary>
        private async Task<DateTime> ReferenceAsync(CancellationToken ct)
        {
            if (d["IdPassageCfe"] is not int cfe) return maintenant;
            return (await FluxModelesHtml.LigneAsync(cn, "SELECT PSSGC_DATE_CFE FROM v2.PASSAGE_CFE WHERE PSSGC_ID_PSSGC = @c", ct, ("@c", cfe)))?["PSSGC_DATE_CFE"] as DateTime? ?? d["DateArrivee"] as DateTime? ?? maintenant;
        }

        private async Task<(bool Existe, string Origine, bool Inpi)> DematAsync(CancellationToken ct)
        {
            if (!_demat.Lu)
            {
                var r = await FluxModelesHtml.LigneAsync(cn, "SELECT TOP (1) ISNULL(DMTDCA_ORIGINE, '') AS Origine, ISNULL(DMTDCA_DEPOT_EMETTEUR, '') AS Emetteur FROM v2.DEMAT_DCA WHERE DMTDCA_ID_DMND = @d ORDER BY DMTDCA_ID_DMTDCA",
                                                          ct, ("@d", idDemande));
                _demat = (true, r is null ? null : FluxModelesHtml.Texte(r["Origine"]).Trim(), r is not null && FluxModelesHtml.Texte(r["Emetteur"]).Trim() == "INPI");
            }
            return (_demat.Origine is not null, _demat.Origine ?? "", _demat.Inpi);
        }

        public async Task<bool> EstDematerialiseAsync(CancellationToken ct) => (await DematAsync(ct)).Existe;

        private async Task<string> TypeSpecialAsync(int? adresse, CancellationToken ct)
            => adresse is { } a ? (await ScalaireAsync(cn, "SELECT TypeSpecial FROM rcs.Adresse WHERE Id = @p", a, ct)).Trim() : "";

        private Task<decimal> TtcAsync(IEnumerable<string> codes, DateTime reference, CancellationToken ct)
            => ArticlesTarifaires.TtcAsync(cn, maintenant, reference, codes.Where(c => c.Length > 0).Select(c => (c, 1)), ct);

        /// <summary>« {0:.00} » de .NET : 2,80 ; et « ,00 » pour zero.</summary>
        private static string Montant(decimal m) => m.ToString(".00", FluxModelesHtml.Fr);

        /// <summary>7FACTRECLM : la phrase des frais de la reclamation. Rien pour une mise en attente, ni quand le greffe ne facture pas ses reclamations (reglage « - »).</summary>
        public async Task<string> PhraseDesFraisAsync(CancellationToken ct)
        {
            if (FluxModelesHtml.Texte(d["DMND_ETAT_DEMANDE"]).Trim() == "W") return "";
            var expedition = d["DMND_ID_CLIENT_EXPEDITION"] as int?;
            if ((expedition ?? idClientDestinataire) is not { } idClient
                || await FluxModelesHtml.LigneAsync(cn, """
                    SELECT TOP (1) c.Type, a.IdAdresse FROM rec.Client AS c LEFT JOIN rec.ClientAdresse AS a ON a.IdClient = c.Id WHERE c.Id = @c ORDER BY a.ParDefaut DESC, a.Id
                    """, ct, ("@c", idClient)) is not { } client
                || (expedition is null ? idAdresse : client["IdAdresse"] as int?) is not { } adresse) return "";
            var demat = await DematAsync(ct);
            var frais = await GreffeEditions.ReglageAsync(cn, demat.Inpi ? "DCA_INPI_CODE_ARTICLE_RECLAM" : "MAJFO_RECLAM_CODE_ARTICLE_NEW", ct) is { Length: > 0 } r ? r : "21-1;801";
            if (frais == "-") return "";
            var portefeuille = d["DMND_ID_AFFRE"] is int affaire && await ScalaireAsync(cn, "SELECT CASE WHEN AFFRE_WALLI_MONTANT_TTC > 0 THEN 1 ELSE 0 END FROM v2.AFFAIRE WHERE AFFRE_ID_AFFRE = @p", affaire, ct) == "1";
            decimal montant;
            if (demat.Inpi || portefeuille) montant = attendu?.Frais ?? 0m;
            else
            {
                string[] codes = demat.Origine.StartsWith("CREFO", StringComparison.Ordinal) ? ["16-1", await GreffeEditions.ReglageAsync(cn, "CREFO_RECLAM_FACTURE_CODE", ct) ?? ""]
                    : await TypeSpecialAsync(adresse, ct) is "" or "P" ? ["16-1", "801"] : ["16-1"];
                montant = await TtcAsync(codes, await ReferenceAsync(ct), ct);
            }
            return FluxModelesHtml.Texte(client["Type"]).Trim() == "C" ? $"La somme de {Montant(montant)} € correspondant aux frais de la présente réclamation sera portée à votre compte."
                : $"Un complément de règlement d’un montant de {Montant(montant)} € correspondant aux frais de la présente réclamation.";
        }

        /// <summary>7MNTREFUDC : ce que doit joindre celui qui depose de nouveau ses comptes : le depot, et s'il n'est pas deja facture, le refus, les reclamations et les relances.</summary>
        public async Task<string> MontantDuRefusAsync(CancellationToken ct)
        {
            var demat = await DematAsync(ct);
            if (demat.Inpi) return Montant(attendu?.FraisSuite ?? 0m);
            var postaux = !demat.Origine.StartsWith("CREFO", StringComparison.Ordinal) && await TypeSpecialAsync(idAdresse, ct) is "" or "P";
            List<string> codes = ["16-2", "16-50", "821", "835"];
            if (postaux) codes.Add("801");
            if (postaux || await ScalaireAsync(cn, "SELECT EstEirl FROM rcs.Dossier WHERE Id = @p", idDossier, ct) == "0") codes.Add("16-141");
            if (await ScalaireAsync(cn, "SELECT TOP (1) 1 FROM v2.FACTURE WHERE FACTU_NUM_DEMANDE = @p", numero, ct) != "1")
            {
                codes.Add("16-1");
                if (postaux) codes.Add(await GreffeEditions.ReglageAsync(cn, "DCA_LRAR_REFUS", ct) == "1" ? "809" : "804");
                var reclamations = await ScalaireAsync(cn, "SELECT COUNT(*) FROM v2.LIGNE_RAPP_GENE WHERE LRPGN_ID_DMND = @p AND LRPGN_ETAT_DEMANDE_SORTIE = 'N'", idDemande, ct);
                for (var n = int.Parse(reclamations, CultureInfo.InvariantCulture); n > 0; n--) codes.AddRange(postaux ? ["16-1", "801"] : ["16-1"]);
                codes.AddRange(await RelancesAFacturerAsync(ct));
            }
            return Montant(await TtcAsync(codes, await ReferenceAsync(ct), ct));
        }

        /// <summary>Exercice.GetArticlesFacturationSDCA : les deux premieres relances de l'exercice pas encore facturees, si le greffe les facture et que l'exercice n'est pas depose.</summary>
        private async Task<List<string>> RelancesAFacturerAsync(CancellationToken ct)
        {
            var codes = new List<string>();
            if (!int.TryParse((await ParametresDeLaDemandeAsync(cn, idDemande, ct)).GetValueOrDefault("ID_EXERCICE"), out var exercice)
                || await GreffeEditions.ReglageAsync(cn, "SDCA_FACTURER_RELANCE", ct) != "1") return codes;
            await using var cmd = new SqlCommand("""
                SELECT TOP (2) r.EstFacturee FROM rcs.Exercice AS x JOIN rcs.Relance AS r ON r.IdDiligence = x.IdDiligence WHERE x.Id = @x AND x.EstDepose = 0 ORDER BY r.NumeroOrdre, r.Id
                """, cn);
            cmd.Parameters.AddWithValue("@x", exercice);
            await using var lu = await cmd.ExecuteReaderAsync(ct);
            for (var rang = 1; await lu.ReadAsync(ct); rang++)
                if (!lu.GetBoolean(0)) codes.Add($"RCSDCA{rang.ToString(CultureInfo.InvariantCulture)}");
            return codes;
        }

        /// <summary>7TXTREMB : l'annonce du remboursement, quand la demande est facturee a un client divers dont l'affaire est crediteure.</summary>
        public async Task<string> RemboursementAsync(CancellationToken ct)
        {
            if (d["DMND_ID_AFFRE"] is not int affaire || await FluxModelesHtml.LigneAsync(cn, """
                    SELECT TOP (1) c.Id, c.Type FROM v2.FACTURE AS f JOIN rec.Client AS c ON c.Id = f.FACTU_ID_CLIEN WHERE f.FACTU_NUM_DEMANDE = @n
                    """, ct, ("@n", numero)) is not { } client || FluxModelesHtml.Texte(client["Type"]).Trim() == "C") return "";
            var solde = await GestesGestionCommerciale.SoldeAsync(cn, null, affaire, (int)client["Id"]!, ct);
            return solde <= 0 ? "" : $"NB : un chèque de remboursement de {solde.ToString(".##", FluxModelesHtml.Fr)} euros après déduction des frais de réclamation et du présent refus vous sera adressé dans un délai d'un mois.";
        }
    }

    // ------------------------------------------------------------------------------------------------------------- OUTILS DU LOT 1

    private static string Capitale(string s) => s.Length == 0 ? "" : char.ToUpper(s[0], FluxModelesHtml.Fr) + s[1..];

    /// <summary>ULT_ETIQUETTE : l'adresse sur une ligne, le type de voie en minuscules, la voie et la localite en capitales initiales, le pays en capitales (France comprise).</summary>
    private static async Task<string> EtiquetteAsync(SqlConnection cn, int id, CancellationToken ct)
    {
        if (await FluxModelesHtml.LigneAsync(cn, """
                SELECT a.*, t.Libelle AS LibelleVoie, p.Libelle AS LibellePays FROM rcs.Adresse AS a LEFT JOIN ref.TypeVoie AS t ON t.Code = a.TypeVoie LEFT JOIN ref.Pays AS p ON p.Code = a.Pays WHERE a.Id = @i
                """, ct, ("@i", id)) is not { } a) return "";
        string V(string c) => FluxModelesHtml.Texte(a[c]);
        static string Avec(string prefixe, string v) => v.Trim().Length > 0 ? prefixe + v : "";
        var adresse = string.Join(' ', V("PreAdresse"), V("NumeroVoie"), V("ComplementNumero"), V("LibelleVoie").ToLower(FluxModelesHtml.Fr), MotsEnCapitale(V("NomVoie")), V("SuiteAdresse"),
            Avec("BP ", V("BoitePostale").ToUpper(FluxModelesHtml.Fr)), V("CodePostal").ToUpper(FluxModelesHtml.Fr), MotsEnCapitale(V("Localite")), Avec("Cedex ", V("Cedex")), Avec("Div. terri. ", V("DivisionTerritoriale")),
            V("LibellePays").ToUpper(FluxModelesHtml.Fr));
        return Regex.Replace(adresse, " {2,}", " ").Trim();
    }

    /// <summary>ULT_ETIQUETTE.MiseEnForme : chaque mot de trois lettres et plus prend sa majuscule, les autres restent en minuscules ; les chiffres romains en capitales.</summary>
    private static string MotsEnCapitale(string s) => string.Join(' ', s.Trim().ToLower(FluxModelesHtml.Fr).Split(' ').Select(mot => mot switch
    {
        "i" or "v" or "x" or "ii" or "iv" or "ix" or "vi" or "xi" or "xv" or "xx" => mot.ToUpper(FluxModelesHtml.Fr),
        { Length: <= 2 } => mot,
        _ when mot[..2] is "ii" or "xv" or "xx" or "xl" or "lx" || mot[..3] is "vii" or "xii" or "xiv" or "xix" => mot.ToUpper(FluxModelesHtml.Fr),
        _ => Capitale(mot),
    }));
}
