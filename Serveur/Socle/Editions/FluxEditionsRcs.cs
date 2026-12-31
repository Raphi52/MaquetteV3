using System.Globalization;
using System.Xml;
using Microsoft.Data.SqlClient;

namespace RigV3.Serveur.Socle.Editions;

/// <summary>
/// LES DONNEES DES EDITIONS RCS « LOT 2 » de RIG v2 (lot 1 du plan-e9308773), extraites de la base V3 : la lettre d'envoi (processus EFORMA_LOT2,
/// modele LOT2_ENVOI_FORMA_RCS, 33 957 depuis 2025) et le certificat de depot des comptes (CDAS_LOT2, LOT2_CDCA_CERTIF_DEP, 32 168). RIG v2 les
/// ecrit par les greffons C# de PROC_ProcessusEditionLot2 (Extraction\PlugIn_E_EFORMA_LOT2.cs, PlugIn_E_CDAS_LOT2.cs) et leurs etapes
/// (ProcessusLot1\Etape\CaracteristiquesGreffe.cs, enteteEditionRcs.cs, CaracteristiquesDossierRCSandNI.cs, TexteLettreEndettement.cs (TexteLettre),
/// CaracteristiquesDepotRCS.cs, CaracteristiqueSociete.cs ; Operation\OpeIdentitePM_PP_NI.cs, OpeSiegeSocial.cs, OpeReferencesClient.cs).
/// La V3 ecrit les etapes, operations et ULT que ces deux modeles lisent, telles que RIG v2 les a ecrites dans RIG_DEV (XML des demandes d'edition
/// 4450988 et 4450990, 02/12/2026). ECART DE SOURCE NOMME : le RIG v2 qui a produit ces deux-la etait plus ancien que la source ; il n'ecrit ni
/// DSSRC_SIREN_PROVISOIRE (operation DSSRC_NI), ni DCACO (références desti), que la V3 n'ecrit donc pas. La publicite restreinte et le depot annule
/// (DEPOT_RCS) s'ecrivent : les certificats de 2025 et 2026 tires au sort les portent, 18 sur 20 (lot 21 du plan-30d57fd7, 31/12/2026).
/// Les entites dans la base V3 : la demande (rcs.Demande), son action RCS (rcs.Action, DMND_ID_ACTRC), le dossier (rcs.Dossier), le
/// depot et l'exercice (rcs.Depot, rcs.Exercice), l'inscrit (rcs.InscritMoral, rcs.InscritPhysique), la facture (fac.Facture), l'agent (soc.Compte, IdV2),
/// la categorie (rcs.TypeDemande), le client (fac.ClientNomme), l'adresse (rcs.Adresse).
/// NON REPRIS (le document n'est pas fabrique, RIG v2 reste necessaire) : une demande sans dossier RCS (non-inscrit), et pour le certificat un siege
/// qui n'est pas l'etablissement SPM/HRM d'un dossier de societe principal (dossier secondaire, personne physique, siege a l'etranger).
/// </summary>
internal static partial class FluxEditionsRcs
{
    private sealed record Demande(int Id, string Numero, string Processus, int? IdUtilisateur, int? IdCategorie, int? IdAction, int? IdDossier,
                                  int? IdInscription, int? IdClientExpedition, int? IdAffaire, DateTime? DateArrivee, int? IdDepot, int? IdInscriptionRcs,
                                  int? IdPassageCfe);

    private sealed record Dossier(int Id, string TypeRcs, string NumeroGestion, string Siren, int? IdInscritPm, string Denomination,
                                  string FormeJuridique, bool Pp, string DenominationPp);

    private sealed record Greffe(string Code, string AdresseGreffe, string AdresseDca, string Ville);

    // ------------------------------------------------------------------------------------------------------------- LES DEUX EDITIONS

    /// <summary>PlugIn_E_EFORMA_LOT2.CreateDocument : greffe, en-tete, dossier, texte de la lettre, cas speciaux.</summary>
    public static async Task<XmlDocument?> LettreEnvoiAsync(SqlConnection cn, MoteurModelesHtml.Edition e, CancellationToken ct)
    {
        if (await DemandeAsync(cn, e, ct) is not { } d || await DossierAsync(cn, d.IdDossier, ct) is not { } dossier) return null;
        var g = await GreffeAsync(cn, ct);
        var flux = new FluxXml(e.Maquette);
        EtapeGreffe(flux, g);
        await EnteteAsync(flux, cn, e, d, dossier, g, ct);
        flux.Etape("caractéristiques dossier rcs & NI", false).Operation("DSSRC_NI")
            .Ult("DSSRC_SIREN", dossier.Siren).Ult("RCS_VILLE", g.Ville).Ult("DSSRC_NUM_GESTION", dossier.NumeroGestion);
        await TexteLettreAsync(flux, cn, e, d, ct);
        flux.Etape("cas speciaux RCS", false).Operation("sans SIREN");
        return flux.Document;
    }

    /// <summary>PlugIn_E_CDAS_LOT2.CreateDocument : greffe, en-tete, caracteristiques du depot, de la societe.</summary>
    public static async Task<XmlDocument?> CertificatDepotAsync(SqlConnection cn, MoteurModelesHtml.Edition e, CancellationToken ct)
    {
        if (await DemandeAsync(cn, e, ct) is not { } d || await DossierAsync(cn, d.IdDossier, ct) is not { } dossier) return null;
        var siege = await SiegeAsync(cn, dossier, ct);
        if (siege is null) return null;
        var g = await GreffeAsync(cn, ct);
        var flux = new FluxXml(e.Maquette);
        EtapeGreffe(flux, g);
        await EnteteAsync(flux, cn, e, d, dossier, g, ct);
        if (d.IdDepot is { } idDepot
            && await FluxModelesHtml.LigneAsync(cn, "SELECT NumeroDepot AS DPTRC_NUM_DEPOT, DateDepot AS DPTRC_DATE, IdDepotDemat AS DPTRC_ID_DMTDCA, IdExercice AS DPTRC_ID_EXRCC, NumeroDepotAnnule, "
                                                    + "ISNULL(EstConfidentiel, 0) AS Confidentiel, ISNULL(EstResultatConfidentiel, 0) AS ResultatConfidentiel, ISNULL(EstPresentationSimplifiee, 0) AS Simplifiee FROM rcs.Depot WHERE Id = @id",
                                                ct, ("@id", idDepot)) is { } depot)
        {
            var etape = flux.Etape("caractéristiques depot rcs", false);
            etape.Operation("références desti").Ult("transmission", depot["DPTRC_ID_DMTDCA"] is null ? "" : "par voie électronique");
            etape.Operation("annoncer un champ").Ult("'annoncer évènement'", "Concernant les évènements RCS suivants :").Ult("'annoncer DAS'", "DEPOT D'ACTES DE SOCIETES")
                .Ult("'annoncer DCA'", "DEPOT DES COMPTES ANNUELS");
            // DepotRcs.EvenementsDepot : les evenements de la formalite du depot, ceux d'un depot d'actes ou de comptes seulement.
            await using var cmd = new SqlCommand("""
                SELECT e.Texte, e.TypeEvenement, k.LibelleDeveloppe FROM rcs.EvenementRegistre AS e JOIN rcs.Action AS a ON a.Id = e.IdAction
                JOIN rcs.TypeEvenementRegistre AS k ON k.Code = e.TypeEvenement
                     AND (';' + k.ActivitesCompatibles + ';' LIKE '%;DACT;%' OR ';' + k.ActivitesCompatibles + ';' LIKE '%;DCA;%')
                WHERE a.IdDepot = @d ORDER BY e.Ordre
                """, cn);
            cmd.Parameters.AddWithValue("@d", idDepot);
            await using (var r = await cmd.ExecuteReaderAsync(ct))
                while (await r.ReadAsync(ct))
                    etape.Operation("EVENEMENT_RCS").Ult("EVNRC_TEXTE_EVENEMENT", FluxModelesHtml.Texte(r[0])).Ult("EVNRC_CODE_EVENEMENT_RCS", FluxModelesHtml.Texte(r[1]))
                        .Ult("Developpe edit", FluxModelesHtml.Texte(r[2]));
            var arrivee = d.DateArrivee;
            // OPE_DEPOT_RCS : le depot que celui-ci annule (sa date, par son numero) et la publicite que le deposant a restreinte.
            var annule = FluxModelesHtml.Texte(depot["NumeroDepotAnnule"]);
            var dateAnnule = annule.Length == 0 ? "" : FluxModelesHtml.Texte((await FluxModelesHtml.LigneAsync(cn, "SELECT TOP (1) DateDepot FROM rcs.Depot WHERE NumeroDepot = @n", ct, ("@n", annule)))?["DateDepot"]);
            var restreinte = depot["Confidentiel"] is true || depot["ResultatConfidentiel"] is true ? "" : depot["Simplifiee"] is true ? " alinéa 3" : null;
            etape.Operation("DEPOT_RCS").Ult("DPTRC_NUM_DEPOT", FluxModelesHtml.Texte(depot["DPTRC_NUM_DEPOT"]))
                .Ult("DPTRC_DATE", FluxModelesHtml.Texte(depot["DPTRC_DATE"]))
                .Ult("DPTRC_NUM_DEPOT_ANNULE", annule).Ult("DPTRC_DATE_DEPOT_ANNULE", dateAnnule).Ult("simplifie", depot["Simplifiee"] is true ? "SIMPLIFIE" : "")
                .Ult("Ce dépôt annule", dateAnnule.Length == 0 ? "" : $"Ce dépôt annule et remplace le dépôt N° {annule} du {dateAnnule}.")
                .Ult("Texte diffusion confidentielle", restreinte is null ? "" : $"Selon votre déclaration ce dépôt de comptes annuels aura une publicité restreinte en application de l'article L.232-25{restreinte} du code de commerce.")
                .Ult("DATE_ARRIVEE", arrivee?.ToString("dd/MM/yyyy", FluxModelesHtml.Fr) ?? "")
                .Ult("DATE_HEURE_ARRIVEE", arrivee is not { } a ? "" : a.ToString(a is { Hour: 0, Minute: 0 } ? "dd/MM/yyyy" : "dd/MM/yyyy HH:mm:ss", FluxModelesHtml.Fr));
            if (depot["DPTRC_ID_EXRCC"] is int idExercice
                && await FluxModelesHtml.LigneAsync(cn, "SELECT DateCloture AS EXRCC_DATE_CLOTURE FROM rcs.Exercice WHERE Id = @id", ct, ("@id", idExercice)) is { } ex)
                etape.Operation("EXERCICE").Ult("EXRCC_DATE_CLOTURE", FluxModelesHtml.Texte(ex["EXRCC_DATE_CLOTURE"]));
        }
        Societe(flux, dossier, await AdresseMultiLignesAsync(cn, siege.Value, ct));
        if (d.IdDepot is { } id)
        {
            // CaracteristiquesActeDepose : une etape par acte du depot (« LOT2_CDAS_CERTIF_DEP », le certificat de depot d'actes).
            await using var cmd = new SqlCommand("""
                SELECT Id, TypeActe, Description, Nombre FROM rcs.ActeDepose WHERE IdDepot = @d ORDER BY Id
                """, cn);
            cmd.Parameters.AddWithValue("@d", id);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
                flux.Etape("caractéristiques acte déposé", false).Operation("ACTE_DEPOSE").Ult("code barre", FluxModelesHtml.Texte(r[0])).Ult("ACTDP_ABREGE_PIECE", FluxModelesHtml.Texte(r[1]))
                    .Ult("ACTDP_DESCRIPTION", FluxModelesHtml.Texte(r[2])).Ult("ACTDP_NOMBRE", FluxModelesHtml.Texte(r[3]));
        }
        return flux.Document;
    }

    /// <summary>Les donnees d'un dossier du registre pour un courrier cree dans l'application (<see cref="CourriersNeufs"/>, conv-3072) : les memes etapes, sans
    /// depot, acte ni relance -- un tel courrier part d'un dossier, pas d'une formalite. Null : le dossier n'est pas dans la base.</summary>
    public static async Task<XmlDocument?> DossierSeulAsync(SqlConnection cn, MoteurModelesHtml.Edition e, int idDossier, CancellationToken ct)
    {
        if (await DossierAsync(cn, idDossier, ct) is not { } dossier) return null;
        var g = await GreffeAsync(cn, ct);
        var flux = new FluxXml(e.Maquette);
        EtapeGreffe(flux, g);
        await EnteteAsync(flux, cn, e, await DemandeAsync(cn, e, ct) ?? new Demande(0, "", "", null, null, null, idDossier, null, null, null, null, null, null, null),
                          dossier, g, ct);
        flux.Etape("caractéristiques dossier rcs & NI", false).Operation("DSSRC_NI")
            .Ult("DSSRC_SIREN", dossier.Siren).Ult("RCS_VILLE", g.Ville).Ult("DSSRC_NUM_GESTION", dossier.NumeroGestion);
        Societe(flux, dossier, await SiegeAsync(cn, dossier, ct) is { } siege ? await AdresseMultiLignesAsync(cn, siege, ct) : "");
        var cv = await FluxModelesHtml.LigneAsync(cn, "SELECT LibelleDeveloppe, PolitesseSimple FROM ref.Civilite WHERE Code = 'ND'", ct);
        flux.Etape("texte lettre", false).Operation("a l’attention de").Ult("R_CIVILITE_DEVELOPPE_EDIT", FluxModelesHtml.Texte(cv?["LibelleDeveloppe"]))
            .Ult("R_CIVILITE_POLITESSE_SIMPLE", FluxModelesHtml.Texte(cv?["PolitesseSimple"]));
        return flux.Document;
    }

    /// <summary>Etape « caractéristiques société » (CaracteristiqueSociete.cs) : le registre, l'identite et le siege.</summary>
    private static void Societe(FluxXml flux, Dossier dossier, string siege)
    {
        var registre = dossier.TypeRcs switch
        {
            "I1" or "I2" => "registre spécial des entrepreneurs individuels à responsabilité limitée de",
            "A1" or "A2" => "registre du commerce et des sociétés de l'entreprise",
            "AC" => "registre spécial des agents commerciaux de",
            _ => "registre du commerce et des sociétés de la société",
        };
        var societe = flux.Etape("caractéristiques société", false);
        societe.Operation("IdentitePMPP").Ult("libellé registre", registre)
            .Ult("identité", dossier.Denomination + " - " + dossier.FormeJuridique).Ult("DenoUsage", dossier.Denomination)
            .Ult("NumGestion", dossier.NumeroGestion).Ult("NumSiren", SirenFormate(dossier.Siren) is { Length: > 0 } s ? s : "Numéro de SIREN en cours d'attribution");
        societe.Operation("Siège social").Ult("Adresse", siege);
    }

    // ------------------------------------------------------------------------------------------------------------- LES ENTITES

    private static async Task<Demande?> DemandeAsync(SqlConnection cn, MoteurModelesHtml.Edition e, CancellationToken ct)
    {
        if (e.IdDemande is not { } id) return null;
        var r = await FluxModelesHtml.LigneAsync(cn, """
            SELECT d.Id AS DMND_ID_DMND, d.NumeroDemande AS DMND_NUM_DEMANDE, d.CodeFonction AS DMND_CODE_PROSS, d.IdCompte, d.IdTypeDemande AS DMND_ID_CTGR, d.IdAction AS DMND_ID_ACTRC, d.IdDossier AS DMND_ID_DSRCS, d.IdSurete AS DMND_ID_INSCR,
                   d.IdClientExpedition AS DMND_ID_CLIENT_EXPEDITION, d.IdAffaire AS DMND_ID_AFFRE, a.DateArrivee, a.IdDepot, a.IdInscriptionRegistre, a.IdPassageCfe, a.IdDossier
            FROM rcs.DemandeLiee AS d LEFT JOIN rcs.Action AS a ON a.Id = d.IdAction
            WHERE d.Id = @id
            """, ct, ("@id", id));
        if (r is null) return null;
        static int? N(object? v) => v is int i ? i : null;
        return new Demande(id, FluxModelesHtml.Texte(r["DMND_NUM_DEMANDE"]), FluxModelesHtml.Texte(r["DMND_CODE_PROSS"]), N(r["IdCompte"]),
                           N(r["DMND_ID_CTGR"]), N(r["DMND_ID_ACTRC"]), N(r["DMND_ID_DSRCS"]) ?? N(r["IdDossier"]), N(r["DMND_ID_INSCR"]),
                           N(r["DMND_ID_CLIENT_EXPEDITION"]), N(r["DMND_ID_AFFRE"]), r["DateArrivee"] as DateTime?, N(r["IdDepot"]),
                           N(r["IdInscriptionRegistre"]), N(r["IdPassageCfe"]));
    }

    private static async Task<Dossier?> DossierAsync(SqlConnection cn, int? idDossier, CancellationToken ct)
    {
        if (idDossier is not { } id) return null;
        var r = await FluxModelesHtml.LigneAsync(cn, """
            SELECT ds.TypeRcs, ds.NumeroGestion, ds.Siren, pm.IdInscrit AS IdInscritMoral, pm.Denomination,
                   ISNULL(fj.LibelleDeveloppe, pm.FormeJuridique) AS FormeJuridique,
                   pp.IdInscrit AS IdInscritPhysique, pp.Patronyme, pp.Prenoms, cv.LibelleDeveloppe AS CivilitePp
            FROM rcs.Dossier AS ds
            LEFT JOIN rcs.InscritMoral AS pm ON pm.IdDossier = ds.Id
            LEFT JOIN ref.FormeJuridique AS fj ON fj.Code = pm.FormeJuridique
            LEFT JOIN rcs.InscritPhysique AS pp ON pp.IdDossier = ds.Id
            LEFT JOIN ref.Civilite AS cv ON cv.Code = pp.Civilite
            WHERE ds.Id = @id
            """, ct, ("@id", id));
        if (r is null) return null;
        var pp = r["IdInscritPhysique"] is int && r["IdInscritMoral"] is null;
        var denoPp = (r["CivilitePp"] is string c ? c + " " : "") + (FluxModelesHtml.Texte(r["Prenoms"]) is { Length: > 0 } p ? p + " " : "")
                     + FluxModelesHtml.Texte(r["Patronyme"]);
        return new Dossier(id, FluxModelesHtml.Texte(r["TypeRcs"]).Trim(), FluxModelesHtml.Texte(r["NumeroGestion"]), FluxModelesHtml.Texte(r["Siren"]),
                           r["IdInscritMoral"] as int?, FluxModelesHtml.Texte(r["Denomination"]), FluxModelesHtml.Texte(r["FormeJuridique"]), pp, denoPp);
    }

    /// <summary>Le greffe des editions (INFO_GREFFE.CODE_GREFFE) dans CODE_GREFFE : CaracteristiquesGreffe.GetOpeAdresseGreffe et ULT_RCSVille.</summary>
    private static async Task<Greffe> GreffeAsync(SqlConnection cn, CancellationToken ct)
    {
        var code = await GreffeEditions.CodeGreffeAsync(cn, ct);
        var r = await FluxModelesHtml.LigneAsync(cn, """
            SELECT PiedPageLigne1, PiedPageLigne2, PiedPageLigne3, SuiteAdresse, NumeroVoie, TypeVoie, NomVoie, BoitePostale, CodePostal, LocalitePostale, Cedex, Ville
            FROM ref.Greffe WHERE Code = @c
            """, ct, ("@c", code));
        string V(string col) => r is null ? "" : FluxModelesHtml.Texte(r[col]);
        return new Greffe(code, V("PiedPageLigne1") + "|" + V("PiedPageLigne2") + "|" + V("PiedPageLigne3"),
            V("SuiteAdresse") + " " + V("NumeroVoie") + " " + V("TypeVoie") + " " + V("NomVoie") + " " + V("BoitePostale") + "|" + V("CodePostal") + " "
            + V("LocalitePostale") + " " + V("Cedex"),
            V("Ville"));
    }

    // ------------------------------------------------------------------------------------------------------------- LES ETAPES COMMUNES

    private static void EtapeGreffe(FluxXml flux, Greffe g)
        => flux.Etape("greffe", false).Operation("Adresse greffe").Ult("adresse greffe", g.AdresseGreffe).Ult("adresse greffe DCA", g.AdresseDca);

    /// <summary>enteteEditionRcs.EtpEnteteEditionRcs : demande, adresse du greffe, dossier, references et adresse du destinataire, interlocuteur.</summary>
    private static async Task EnteteAsync(FluxXml flux, SqlConnection cn, MoteurModelesHtml.Edition e, Demande d, Dossier dossier, Greffe g, CancellationToken ct)
    {
        var etape = flux.Etape("enteteEditionRcs", false);
        // GetOpeDemande : l'inscription, sinon le depot, sinon l'inscription RCS (precedee de la liaison CFE) ; la facture de la demande.
        var particulier = "";
        if (d.IdInscription is { } idIns)
            particulier = await ScalaireAsync(cn, "SELECT NumeroInscription FROM rcs.Surete WHERE Id = @p", idIns, ct);
        else if (d.IdDepot is { } idDepot)
            particulier = await ScalaireAsync(cn, "SELECT NumeroDepot AS DPTRC_NUM_DEPOT FROM rcs.Depot WHERE Id = @p", idDepot, ct);
        else if (d.IdInscriptionRcs is { } idInsRcs)
            particulier = (d.IdPassageCfe is { } idCfe ? await ScalaireAsync(cn, "SELECT NumeroLiaison FROM rcs.PassageCfe WHERE Id = @p", idCfe, ct) + " / " : "")
                          + await ScalaireAsync(cn, "SELECT NumeroChrono AS INSRC_NUM_CHRONO FROM rcs.InscriptionRegistre WHERE Id = @p", idInsRcs, ct);
        var facture = await FluxModelesHtml.LigneAsync(cn, "SELECT TOP (1) NumeroFacture AS FACTU_NUMERO_FACTURE FROM fac.Facture WHERE NumeroDemande = @n", ct, ("@n", d.Numero));
        etape.Operation("coordonnees").Ult("MailRCS", FluxModelesHtml.Texte((await FluxModelesHtml.LigneAsync(cn, "SELECT TOP (1) CourrielRcs FROM ref.InformationGreffe", ct))?["CourrielRcs"]));
        var demande = etape.Operation("demande").Ult("NumDemande", d.Numero);
        // Une demande sans inscription, ni depot, ni inscription au registre n'a pas de numero particulier (GetOpeDemande : nul, donc pas ecrit).
        if ((d.IdInscription ?? d.IdDepot ?? d.IdInscriptionRcs) is not null) demande.Ult("NumParticulier", particulier);
        demande.Ult("NumFacture", FluxModelesHtml.Texte(facture?["FACTU_NUMERO_FACTURE"]));
        etape.Operation("Adresse greffe").Ult("adresse greffe", g.AdresseGreffe).Ult("adresse greffe DCA", g.AdresseDca);
        // OpeInfosDossierRCS : le SIREN « 930 538 426 », le registre et sa ville (ULT_RCSVille), la denomination.
        var siren = SirenFormate(dossier.Siren) is { Length: > 0 } sf ? sf : dossier.Siren;
        var rcsVille = siren.Length == 0 ? "" : dossier.TypeRcs switch
        {
            "I1" or "I2" => "RSEIRL " + g.Ville,
            "AC" => "RSAC " + g.Ville,
            "" => g.Ville,
            _ => "RCS " + g.Ville,
        };
        etape.Operation("dossier RCS").Ult("NumSIREN", siren).Ult("NumGestion", dossier.NumeroGestion).Ult("GreffeDossier", rcsVille)
            .Ult("DenoDossier", dossier.IdInscritPm is not null ? dossier.Denomination : dossier.Pp ? dossier.DenominationPp : "");
        // OpeReferencesClient : les references de la premiere facture de l'affaire, sinon celles du destinataire, sinon « non indiquées ».
        var references = d.IdAffaire is { } idAffaire
            ? await ScalaireAsync(cn, """
                SELECT TOP (1) f.ReferenceClient AS FACTU_REFERENCES_CLIENT FROM fac.Facture AS f JOIN rcs.Demande AS dm ON dm.NumeroDemande = f.NumeroDemande
                WHERE dm.IdAffaire = @p ORDER BY f.DateFacture, f.NumeroFacture
                """, idAffaire, ct)
            : "";
        if (references == "") references = e.Reference;
        if (references == "") references = "non indiquées";
        etape.Operation("références client").Ult("références client", references)
            .Ult("adresse destinataire", (e.Designation + "|" + e.BlocAdresse).Replace("\r\n", "|", StringComparison.Ordinal));
        // CaracteristiquesIdentiteInterlocuteur.OpeInterlocuteur : l'agent de la demande, « Prénom NOM » (ses initiales si INITIALES_POUR_INTERLOCUTEUR).
        var interlocuteur = "";
        if (d.IdUtilisateur is { } idU
            && await FluxModelesHtml.LigneAsync(cn, "SELECT TOP (1) Prenom, Nom, Abrege FROM soc.Compte WHERE Id = @id", ct, ("@id", idU)) is { } u)
            interlocuteur = await GreffeEditions.ReglageAsync(cn, "INITIALES_POUR_INTERLOCUTEUR", ct) == "1"
                ? FluxModelesHtml.Texte(u["Abrege"])
                : PremieresMajuscules(FluxModelesHtml.Texte(u["Prenom"])) + " " + FluxModelesHtml.Texte(u["Nom"]);
        etape.Operation("interlocuteur").Ult("'Votre interlocuteur :'", "Votre interlocuteur :").Ult("interlocuteur", interlocuteur);
        var mode = await FluxModelesHtml.LigneAsync(cn, "SELECT DMNED_MODE_ENVOI FROM v2.DEMANDE_EDITION WHERE DMNED_ID_DMNED = @e", ct, ("@e", e.Id));
        etape.Operation("Edition").Ult("ModeEnvoi", FluxInscriptions.ModeEnvoi(mode?["DMNED_MODE_ENVOI"] is { } m and not DBNull ? Convert.ToInt32(m, FluxModelesHtml.Fr) : null));
    }

    /// <summary>Le type « @p » d'une demande : son libelle d'edition, puis son libelle.</summary>
    internal const string TypeDeDemande = "SELECT LibelleEdition, Libelle FROM rcs.TypeDemande WHERE Id = @p";

    /// <summary>TexteLettre.EtpTexteLettre (demande principale = la demande, ses demandes filles comprises) : la civilite, l'objet, les pieces jointes.</summary>
    private static async Task TexteLettreAsync(FluxXml flux, SqlConnection cn, MoteurModelesHtml.Edition e, Demande d, CancellationToken ct)
    {
        var etape = flux.Etape("texte lettre", false);
        await ALattentionDeAsync(etape, cn, d, ct);
        // ObjetEnvoi : « Votre demande de <categorie> a été régularisée… » (« d' » devant une voyelle).
        var categorie = await DeCategorieAsync(cn, d, ct);
        etape.Operation("objet de l'envoi").Ult("date arrivee", d.DateArrivee?.ToString("dd/MM/yyyy", FluxModelesHtml.Fr) ?? "")
            .Ult("objet envoi", "Votre demande " + categorie + " a été régularisée par les services du greffe. Vous trouverez sous ce pli :")
            .Ult("objet envoi CINS", "Votre demande " + categorie + " a été régularisée par les services du greffe.");
        // PieceJointe : les autres editions de la demande et de ses filles, du meme groupe d'impression, hors document interne et reclamation,
        // imprimees ou envoyees par courriel (sauf DCA ou DAS dematerialises).
        await using var cmd = new SqlCommand("""
            SELECT de.DMNED_ID_DMNED, ISNULL(de.DMNED_CODE_MAQUETTE, ''), ISNULL(m.MQTT_LIBELLE, de.DMNED_LIBELLE_DOCUMENT), de.DMNED_NOMBRE_EXEMPLAIRE,
                   ISNULL(de.DMNED_IMPRESSION, 0), ISNULL(de.DMNED_ENVOI_PAR_MAIL, 0), ISNULL(de.DMNED_NATURE_EDITION, ''), ISNULL(dm.CodeFonction, ''),
                   ISNULL(de.DMNED_NUM_GROUPE, ''), ISNULL(de.DMNED_DESIGNATION_DESTINATAIRE, ''),
                   (SELECT x.DateCloture FROM rcs.Action AS a JOIN rcs.Depot AS r ON r.Id = a.IdDepot
                    JOIN rcs.Exercice AS x ON x.Id = r.IdExercice WHERE a.Id = dm.IdAction) AS Cloture,
                   CASE WHEN dm.CodeFonction = 'DAS' AND EXISTS (SELECT 1 FROM v2.DEMAT_DAS AS das WHERE das.DMTDAS_ID_DMND = dm.Id) THEN 1 ELSE 0 END AS DasDemat
            FROM v2.DEMANDE_EDITION AS de JOIN rcs.DemandeLiee AS dm ON dm.Id = de.DMNED_ID_DMND
            LEFT JOIN v2.MAQUETTE AS m ON m.MQTT_CODE_MAQUETTE = de.DMNED_CODE_MAQUETTE
            WHERE de.DMNED_ID_DMND = @d OR dm.IdDemandeMere = @d
            ORDER BY CASE WHEN de.DMNED_ID_DMND = @d THEN 0 ELSE 1 END, de.DMNED_ID_DMND, de.DMNED_ID_DMNED
            """, cn);
        cmd.Parameters.AddWithValue("@d", d.Id);
        var groupe = e.Groupe;
        await using var r = await cmd.ExecuteReaderAsync(ct);
        var pieces = new List<(string Modele, string Exemplaires)>();
        while (await r.ReadAsync(ct))
        {
            // Un DCA ou un DAS dematerialise (sa ligne DEMAT_DAS, DemandeExtensions.GetDematDas) garde ses editions non imprimees.
            if (r.GetString(7) != "DCADEMAT" && r.GetInt32(11) == 0 && !r.GetBoolean(4) && !r.GetBoolean(5)) continue;
            if (r.GetString(6) == "RECLAMATION") continue;
            if (r.GetInt32(0) == e.Id || r.GetString(8) != groupe || r.GetString(9) == "Document interne") continue;
            var modele = r.IsDBNull(2) ? "" : r.GetString(2);
            if (r.GetString(1) == "LOT2_CDCA_CERTIF_DEP" && r["Cloture"] is DateTime cloture) modele += " de l'exercice clos le " + cloture.ToString("d", FluxModelesHtml.Fr);
            pieces.Add((modele.Length == 0 ? "" : char.ToUpper(modele[0], FluxModelesHtml.Fr) + modele[1..],
                        r.IsDBNull(3) ? "" : Convert.ToString(r.GetValue(3), CultureInfo.InvariantCulture) ?? ""));
        }
        foreach (var (modele, exemplaires) in pieces) etape.Operation("piece jointe").Ult("code modele doc", modele).Ult("nb exemplaires", exemplaires);
    }

    /// <summary>TexteLettre.OpeALattentionDe : la civilite et la formule de politesse du client.</summary>
    private static async Task ALattentionDeAsync(FluxXml.Noeud etape, SqlConnection cn, Demande d, CancellationToken ct)
    {
        // OpeALattentionDe : le client d'expedition, sinon celui de la facture ; sans civilite ou PM : la civilite « ND ».
        var civilite = "";
        if (d.IdClientExpedition is { } idCli) civilite = await ScalaireAsync(cn, "SELECT Civilite FROM fac.ClientNomme WHERE Id = @p", idCli, ct);
        else if (await ScalaireAsync(cn, "SELECT TOP (1) IdClient AS FACTU_ID_CLIEN FROM fac.Facture WHERE NumeroDemande = @p", d.Numero, ct) is { Length: > 0 } idClient)
            civilite = await ScalaireAsync(cn, "SELECT Civilite FROM fac.ClientNomme WHERE Id = @p", int.Parse(idClient, CultureInfo.InvariantCulture), ct);
        if (civilite is "" or "PM") civilite = "ND";
        var cv = await FluxModelesHtml.LigneAsync(cn, "SELECT LibelleDeveloppe, PolitesseSimple FROM ref.Civilite WHERE Code = @c",
                                                  ct, ("@c", civilite));
        // Les noms des champs sont ceux des modeles de RIG v2 (des donnees : R_CIVILITE_...), lus dans ref.Civilite.
        etape.Operation("a l’attention de").Ult("R_CIVILITE_DEVELOPPE_EDIT", FluxModelesHtml.Texte(cv?["LibelleDeveloppe"]))
            .Ult("R_CIVILITE_POLITESSE_SIMPLE", FluxModelesHtml.Texte(cv?["PolitesseSimple"]));
    }

    /// <summary>TexteLettre.ObjetEnvoi : la categorie de la demande, precedee de « de » (« d' » devant une voyelle).</summary>
    private static async Task<string> DeCategorieAsync(SqlConnection cn, Demande d, CancellationToken ct)
    {
        var categorie = d.IdCategorie is { } idC ? await ScalaireAsync(cn, TypeDeDemande, idC, ct) : "";
        return (categorie.Length > 0 && "AEIOU".Contains(char.ToUpperInvariant(categorie[0]), StringComparison.Ordinal) ? "d'" : "de ") + categorie;
    }

    // ------------------------------------------------------------------------------------------------------------- OUTILS

    /// <summary>Siren.Format de RigMetier : neuf chiffres en « 930 538 426 » ; vide sinon.</summary>
    private static string SirenFormate(string siren)
    {
        var s = siren.Replace(" ", "", StringComparison.Ordinal);
        return s.Length == 9 && s.All(char.IsAsciiDigit) ? $"{s[..3]} {s[3..6]} {s[6..]}" : "";
    }

    /// <summary>AmiString.AllFirstLetterToUpper : la premiere lettre de chaque mot (espace, tiret) en majuscule, le reste en minuscules.</summary>
    internal static string PremieresMajuscules(string s)
    {
        var c = s.ToLower(FluxModelesHtml.Fr).ToCharArray();
        for (var i = 0; i < c.Length; i++)
            if (i == 0 || c[i - 1] is ' ' or '-') c[i] = char.ToUpper(c[i], FluxModelesHtml.Fr);
        return new string(c);
    }

    /// <summary>Le siege du certificat (OpeSiegeSocial : DossierRCS.EtablissementReferent) : pour un dossier de societe principal (type « x1 », inscrit
    /// PM), l'etablissement SPM ou HRM non supprime ; null pour les autres cas, non repris.</summary>
    private static async Task<int?> SiegeAsync(SqlConnection cn, Dossier dossier, CancellationToken ct)
    {
        if (dossier.IdInscritPm is null || dossier.TypeRcs.Length < 2 || dossier.TypeRcs[1] != '1' || dossier.TypeRcs == "AC") return null;
        var etranger = await ScalaireAsync(cn, """
            SELECT CONVERT(varchar(1), fj.SiegeEtranger) FROM rcs.InscritMoral AS pm
            JOIN ref.FormeJuridique AS fj ON fj.Code = pm.FormeJuridique WHERE pm.IdInscrit = @p
            """, dossier.IdInscritPm.Value, ct);
        if (etranger == "1") return null;
        var id = await ScalaireAsync(cn, """
            SELECT TOP (1) IdAdresse AS IdAdresse FROM rcs.Etablissement
            WHERE TypeAdresse IN ('SPM', 'HRM') AND EstSupprime = 0 AND IdDossier = @p
            """, dossier.Id, ct);
        return int.TryParse(id, out var i) ? i : null;
    }

    /// <summary>AdresseBase.AdresseMultiLignesPourEdition (RigMetier\ADRESSE\AdresseBase.cs:1087 et ReturnAdresseCompleteMinouMaj, :980-1040) :
    /// les lignes de l'adresse separees par « | », ou par <paramref name="separateur"/> (type special, pre-adresse, voie avec le type en clair, boite postale et suite, code postal et
    /// localite et cedex, pays hors France), espaces doubles reduits.</summary>
    internal static async Task<string> AdresseMultiLignesAsync(SqlConnection cn, int id, CancellationToken ct, string separateur = "|")
    {
        var a = await FluxModelesHtml.LigneAsync(cn, """
            SELECT ad.*, tv.Libelle AS LibelleVoie, py.Libelle AS LibellePays
            FROM rcs.Adresse AS ad LEFT JOIN ref.TypeVoie AS tv ON tv.Code = ad.TypeVoie LEFT JOIN ref.Pays AS py ON py.Code = ad.Pays
            WHERE ad.Id = @id
            """, ct, ("@id", id));
        return a is null ? "" : AdresseMultiLignes(c => FluxModelesHtml.Texte(a[c]), separateur);
    }

    /// <summary>La meme adresse, d'une ligne deja lue : ses colonnes de rcs.Adresse, LibelleVoie et LibellePays.</summary>
    internal static string AdresseMultiLignes(Func<string, string> V, string separateur)
    {
        var retour = "";
        var special = V("TypeSpecial") switch { "T" => "Toque", "C" => "Case", "B" => "Boîte Greffe", "O" => "Boîte Ordre", _ => "" };
        if (special != "") retour += (special + (V("ValeurSpecial") != "" ? " n° " + V("ValeurSpecial") : "")).Trim() + separateur;
        if (V("PreAdresse") != "") retour += V("PreAdresse") + separateur;
        var temp = (V("NumeroVoie") != "" ? V("NumeroVoie") + " " : "") + (V("ComplementNumero") != "" ? V("ComplementNumero") + " " : "")
                   + (V("LibelleVoie") != "" ? V("LibelleVoie") + " " : "") + V("NomVoie");
        if (temp != "") retour += temp.Trim() + separateur;
        temp = (V("BoitePostale") != "" ? "BP " + V("BoitePostale") + " " : "") + V("SuiteAdresse");
        if (temp != "") retour += temp.Trim() + separateur;
        temp = (V("CodePostal") != "" ? V("CodePostal") + " " : "") + (V("Localite") != "" ? V("Localite") + " " : "") + (V("Cedex") != "" ? "CEDEX " : "")
               + (V("Cedex") != "." ? V("Cedex") + " " : "");
        if (temp != "") retour += temp.Trim() + separateur;
        if (V("Pays") is not ("" or "FRA")) retour += V("LibellePays");
        retour = retour.Trim();
        while (retour.Contains("  ", StringComparison.Ordinal)) retour = retour.Replace("  ", " ", StringComparison.Ordinal);
        return retour.TrimEnd('|');
    }

    /// <summary>La premiere colonne de la premiere ligne de <paramref name="sql"/>, dont le seul parametre est « @p », en texte (vide sans ligne).</summary>
    private static async Task<string> ScalaireAsync(SqlConnection cn, string sql, object valeur, CancellationToken ct)
    {
        await using var cmd = new SqlCommand(sql, cn);
        cmd.Parameters.AddWithValue("@p", valeur);
        return FluxModelesHtml.Texte(await cmd.ExecuteScalarAsync(ct));
    }
}
