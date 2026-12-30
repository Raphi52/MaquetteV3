using RigV3.Serveur.Socle.EcransGeneres;
using System.Xml;
using Microsoft.Data.SqlClient;

namespace RigV3.Serveur.Socle.Editions;

/// <summary>
/// LES DONNEES DU PROCESSUS D'EDITION EDIT_DEPOT de RIG v2 (« Processus Edition Depot », MDPRC_ID 1567, sequenceur « R;T;2P;2D;2J;2F; »), pour le
/// modele 3801_DEPOT_PC (le certificat de depot d'une piece de procedure collective, 12 831 depuis 2025 ; lot 1 du plan-e9308773). RIG v2 les
/// ecrit par son moteur C++ ; les ULT que ce modele lit, relues dans M_ULT de RIG_DEV le 19/12/2026 :
///   - « Info general sur la demande » / « Info general sur la demande » : « Numero Demande » = DMND_NUM_DEMANDE ;
///   - « Affichage Depot PC » / « Infos Depot PC » : « N° du dépôt » = DPTPC_NUM_DEPOT, « Lib Code Eve Pro » = le libelle d'edition
///     (R_CODEEVEPRO_DEVELOPPE_EDIT) du code de l'evenement du depot (DPTPC_ID_EVNPR), « Date » = EVNPR_DATE, « code barre » = « *JUDJ » +
///     l'evenement sur 9 chiffres + « * » si la piece est numerisee (meme script qu'EDIT_EPI) ;
///   - « Affichage PC » / « Infos PC » (la PC de l'evenement) : « Num PC » = PRCLL_NUM_PC, « Nom Affaire » = PRCLL_NOM_AFFAIRE, « Lib Type PC » =
///     R_TYPEPC_DEVELOPPE_EDIT ; « Entreprise de la PC » (PRCLL_ID_RPRTR) : la macro « Gestion Affichage PP-PM » n'ecrit que « Designation
///     Entreprise » pour une civilite PM ou ND, sinon « Civilite entreprise » (le code), « Nom » et « Prénom » ; « Inscrit PM » / « Inscrit PP » (le
///     dossier RCS de la PC, PRCLL_ID_DSRCS) et « Non Inscrit PM » / « Non Inscrit PP » (PRCLL_ID_NINSC, selon sa civilite) : « Nom commercial » ;
///   - « Affichage établissement » / « Premier établissement » (le premier ETABLISSEMENT_PC de la PC, sequenceur 2P5) : « Nom commercial » et
///     « Adresse Ligne » (format FORMATADR : pre-adresse, numero, complement, type de voie en clair, voie, suite, boite postale, code postal,
///     localite, cedex, division territoriale, pays hors France, separes d'un espace).
/// Le depot : la source de l'edition (DEPOT_PC, DPTPC_NUMERO_SOURCE), sinon DOSSIER_DEMANDE 2D. Dans la base V3, l'entreprise est rcs.Identite et
/// l'adresse rcs.Adresse (memes identifiants que RIG v2 : rec.Correspondance).
/// </summary>
internal static class FluxDepotPc
{
    public static async Task<XmlDocument?> FluxAsync(SqlConnection cn, MoteurModelesHtml.Edition e, CancellationToken ct)
    {
        const string colonnesDepot = "SELECT DPTPC_ID_DPTPC, DPTPC_ID_EVNPR, DPTPC_NUM_DEPOT FROM v2.DEPOT_PC";
        Dictionary<string, object?>? depot = null;
        if (e.EntiteSource.Equals("DEPOT_PC", StringComparison.OrdinalIgnoreCase) && e.IdSource.Length > 0)
            depot = await FluxModelesHtml.LigneAsync(cn, colonnesDepot + " WHERE DPTPC_NUMERO_SOURCE = @s", ct, ("@s", e.IdSource));
        var dossier = await FluxModelesHtml.DossierDemandeAsync(cn, e.IdDemande, ct);
        if (depot is null && dossier.TryGetValue(DemandesRcs.DepotProcedure, out var depots) && int.TryParse(depots[0], out var idDepot))
            depot = await FluxModelesHtml.LigneAsync(cn, colonnesDepot + " WHERE DPTPC_ID_DPTPC = @id", ct, ("@id", idDepot));
        if (depot is null || depot["DPTPC_ID_EVNPR"] is not int idEvt) return null;
        var evt = await FluxModelesHtml.LigneAsync(cn, """
            SELECT Id AS EVNPR_ID_EVNPR, IdProcedure AS EVNPR_ID_PRCLL, TypeEvenement AS EVNPR_CODE_EVE_PRO, DateEvenement AS EVNPR_DATE, APieceNumerisee AS EVNPR_AVEC_PIECE_NUMERISE FROM pcol.Evenement WHERE Id = @id
            """, ct, ("@id", idEvt));
        if (evt is null) return null;

        var flux = new FluxXml("EDIT_DEPOT");
        var numero = e.IdDemande is { } d
            ? FluxModelesHtml.Texte(await FluxModelesHtml.LigneAsync(cn, "SELECT NumeroDemande AS DMND_NUM_DEMANDE FROM rcs.Demande WHERE Id = @d", ct, ("@d", d)) is { } dm ? dm["DMND_NUM_DEMANDE"] : null)
            : "";
        flux.Etape("Info general sur la demande").Operation("Info general sur la demande").Ult("Numero Demande", numero);

        var avecPiece = FluxModelesHtml.Texte(evt["EVNPR_AVEC_PIECE_NUMERISE"]);
        flux.Etape("Affichage Depot PC").Operation("Infos Depot PC")
            .Ult("N° du dépôt", FluxModelesHtml.Texte(depot["DPTPC_NUM_DEPOT"]))
            .Ult("Lib Code Eve Pro", await FluxModelesHtml.DeveloppeAsync(cn, "CODE_EVE_PRO", "CODEEVEPRO", FluxModelesHtml.Texte(evt["EVNPR_CODE_EVE_PRO"]), ct))
            .Ult("Date", FluxModelesHtml.Texte(evt["EVNPR_DATE"])).Ult("avec pièce numérisée", avecPiece)
            .Ult("code barre", avecPiece == "1" ? "*JUDJ" + idEvt.ToString(FluxModelesHtml.Fr).PadLeft(9, '0') + "*" : "");

        if (evt["EVNPR_ID_PRCLL"] is int idPc && await FluxModelesHtml.LigneAsync(cn, $"""
                SELECT NumeroProcedure AS PRCLL_NUM_PC, NomAffaire AS PRCLL_NOM_AFFAIRE, TypeProcedure AS PRCLL_TYPE_PC, IdIdentite AS PRCLL_ID_RPRTR, {DebiteurPc.Dossier("pcol.ProcedureCollective")} AS PRCLL_ID_DSRCS, {DebiteurPc.NonInscrit("pcol.ProcedureCollective")} AS PRCLL_ID_NINSC FROM pcol.ProcedureCollective WHERE Id = @id
                """, ct, ("@id", idPc)) is { } pc)
        {
            var etape = flux.Etape("Affichage PC");
            etape.Operation("Infos PC").Ult("ID procedure_collective", idPc.ToString(FluxModelesHtml.Fr))
                .Ult("Num PC", FluxModelesHtml.Texte(pc["PRCLL_NUM_PC"])).Ult("Nom Affaire", FluxModelesHtml.Texte(pc["PRCLL_NOM_AFFAIRE"]))
                .Ult("Lib Type PC", await FluxModelesHtml.DeveloppeAsync(cn, "TYPE_PC", "TYPEPC", FluxModelesHtml.Texte(pc["PRCLL_TYPE_PC"]), ct));
            if (pc["PRCLL_ID_RPRTR"] is int idEntreprise
                && await FluxModelesHtml.LigneAsync(cn, "SELECT Civilite, Denomination, Patronyme, Prenom FROM rcs.Identite WHERE Id = @id", ct, ("@id", idEntreprise)) is { } ent)
            {
                var op = etape.Operation("Entreprise de la PC");
                var civilite = FluxModelesHtml.Texte(ent["Civilite"]);
                if (civilite is "PM" or "ND") op.Ult("Designation Entreprise", FluxModelesHtml.Texte(ent["Denomination"]));
                else op.Ult("Civilite entreprise", civilite).Ult("Nom", FluxModelesHtml.Texte(ent["Patronyme"])).Ult("Prénom", FluxModelesHtml.Texte(ent["Prenom"]));
            }
            if (pc["PRCLL_ID_DSRCS"] is int idDossier)
            {
                if (await FluxModelesHtml.LigneAsync(cn, "SELECT TOP (1) NomCommercial AS INSPM_NOM_COMMERCIAL FROM rcs.InscritMoral WHERE IdDossier = @id", ct, ("@id", idDossier)) is { } pm)
                    etape.Operation("Inscrit PM").Ult("Nom commercial", FluxModelesHtml.Texte(pm["INSPM_NOM_COMMERCIAL"]));
                if (await FluxModelesHtml.LigneAsync(cn, "SELECT TOP (1) NomCommercial AS INSPP_NOM_COMMERCIAL FROM rcs.InscritPhysique WHERE IdDossier = @id", ct, ("@id", idDossier)) is { } pp)
                    etape.Operation("Inscrit PP").Ult("Nom commercial", FluxModelesHtml.Texte(pp["INSPP_NOM_COMMERCIAL"]));
            }
            if (pc["PRCLL_ID_NINSC"] is int idNi
                && await FluxModelesHtml.LigneAsync(cn, "SELECT Civilite, NomCommercial FROM rcs.NonInscrit WHERE Id = @id", ct, ("@id", idNi)) is { } ni)
                etape.Operation(FluxModelesHtml.Texte(ni["Civilite"]) == "PM" ? "Non Inscrit PM" : "Non Inscrit PP")
                    .Ult("Nom commercial", FluxModelesHtml.Texte(ni["NomCommercial"]));

            if (await FluxModelesHtml.LigneAsync(cn, """
                    SELECT TOP (1) ETBPC_NOM_COMMERCIAL, ETBPC_ID_ADRBS FROM v2.ETABLISSEMENT_PC WHERE ETBPC_ID_PRCLL = @id ORDER BY ETBPC_NUM_ORDRE, ETBPC_ID_ETBPC
                    """, ct, ("@id", idPc)) is { } etb)
                flux.Etape("Affichage établissement").Operation("Premier établissement")
                    .Ult("Nom commercial", FluxModelesHtml.Texte(etb["ETBPC_NOM_COMMERCIAL"]))
                    .Ult("Adresse Ligne", etb["ETBPC_ID_ADRBS"] is int idAdr ? await FluxModelesHtml.AdresseLigneAsync(cn, idAdr, ct) : "");
        }
        return flux.Document;
    }
}
