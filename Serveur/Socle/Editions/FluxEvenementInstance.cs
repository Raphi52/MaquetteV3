using System.Xml;
using Microsoft.Data.SqlClient;

namespace RigV3.Serveur.Socle.Editions;

/// <summary>
/// LES DONNEES DU PROCESSUS D'EDITION EDIT_EPI de RIG v2 (« éditer l'EP d'instance source » : 203 modeles RIG .html, 117 254 demandes depuis 2025),
/// pour le modele 3801_CODE_BARRE (la feuille code-barre d'une piece deposee, 15 828 depuis 2025 ; lot 1 du plan-e9308773). RIG v2 les ecrit par
/// son moteur C++ (MODELE_PROCESSUS EDIT_EPI, MDPRC_ID 1580, sequenceur « R;T;2V;2J;2P; ») : l'evenement de procedure (2V) et l'instance (2J) de la
/// demande (DOSSIER_DEMANDE), puis les ULT de M_ULT, lues dans RIG_DEV le 19/12/2026 :
///   - etape « EP source instance », operation « EP source instance » (ULT_ID_OPRTN 92380001) : « nature doc » = EVNPR_NATURE_DOC_GED,
///     « type deposant » = EVNPR_TYPE_DEPOSANT_GED (ULT A1) ; « nom deposant » (script EV) : selon le type, le juge (JUGE), le mandataire
///     (MANDATAIRE), le mandataire ou l'administrateur de la PC (MANDATAIRE_PC) d'identifiant EVNPR_ID_DEPOSANT_GED en
///     dbo.GetCiviliteNomPrenom, ou EVNPR_NOM_DEPOSANT_GED pour « AUTRE » ; « code barre » (script EV) : « *JUDJ » + l'identifiant de
///     l'evenement sur 9 chiffres + « * » quand la piece est numerisee (EVNPR_AVEC_PIECE_NUMERISE), vide sinon ;
///   - etape « Instance », operation « Instance » (90050001) : « nom courant du dossier » = INSTN_NOM_COURANT, « n° de rôle » = INSTN_NUM_ROLE.
/// L'evenement : celui dont EVNPR_NUMERO_SOURCE est la source de l'edition (EVT_PROC), sinon celui de la demande (DOSSIER_DEMANDE 2V) ;
/// l'instance : DOSSIER_DEMANDE 2J, sinon celle de l'evenement (EVNPR_ID_INSTN).
/// </summary>
internal static class FluxEvenementInstance
{
    public static async Task<XmlDocument?> FluxAsync(SqlConnection cn, MoteurModelesHtml.Edition e, CancellationToken ct)
    {
        var dossier = await FluxModelesHtml.DossierDemandeAsync(cn, e.IdDemande, ct);
        Dictionary<string, object?>? evt = null;
        const string colonnes = """
            SELECT EVNPR_ID_EVNPR, EVNPR_ID_INSTN, EVNPR_AVEC_PIECE_NUMERISE, EVNPR_NATURE_DOC_GED, EVNPR_TYPE_DEPOSANT_GED, EVNPR_ID_DEPOSANT_GED,
                   EVNPR_NOM_DEPOSANT_GED
            FROM v2.EVENEMENT_PROCEDURE
            """;
        // Deux feuilles d'une meme demande (deux pieces deposees) ont chacune leur evenement en source ; DOSSIER_DEMANDE n'en garde qu'un
        // (demande 7036610 de RIG_DEV : 2V = 1718563, l'edition 4435248 imprime l'evenement 1718564, celui de sa source).
        if (e.EntiteSource.Equals("EVT_PROC", StringComparison.OrdinalIgnoreCase) && e.IdSource.Length > 0)
            evt = await FluxModelesHtml.LigneAsync(cn, colonnes + " WHERE EVNPR_NUMERO_SOURCE = @s", ct, ("@s", e.IdSource));
        if (evt is null && dossier.TryGetValue("2V", out var evts) && int.TryParse(evts[0], out var idEvt))
            evt = await FluxModelesHtml.LigneAsync(cn, colonnes + " WHERE EVNPR_ID_EVNPR = @id", ct, ("@id", idEvt));
        if (evt is null) return null;
        var idEvenement = FluxModelesHtml.Texte(evt["EVNPR_ID_EVNPR"]);
        var typeDeposant = FluxModelesHtml.Texte(evt["EVNPR_TYPE_DEPOSANT_GED"]);
        var idDeposant = FluxModelesHtml.Texte(evt["EVNPR_ID_DEPOSANT_GED"]);
        var avecPiece = FluxModelesHtml.Texte(evt["EVNPR_AVEC_PIECE_NUMERISE"]);

        var nomDeposant = "";
        if (idDeposant != "" && int.TryParse(idDeposant, out var idD))
        {
            var requete = typeDeposant switch
            {
                "JUGE" => "SELECT JUG_CIVILITE, JUG_NOM, JUG_PRENOM FROM v2.JUGE WHERE JUG_ID_JUG = @id",
                "MANDATAIRE" => "SELECT MNDTR_CIVILITE, MNDTR_NOM, '' FROM v2.MANDATAIRE WHERE MNDTR_ID_MNDTR = @id",
                "MANDATAIRE_PC" or "ADMINISTRATEUR" => "SELECT MNDPC_CIVILITE, MNDPC_NOM, MNDPC_COMPLEMENT_NOM FROM v2.MANDATAIRE_PC WHERE MNDPC_ID_MNDPC = @id",
                _ => null,
            };
            if (requete is not null)
            {
                await using var cmd = new SqlCommand(requete, cn);
                cmd.Parameters.AddWithValue("@id", idD);
                await using var r = await cmd.ExecuteReaderAsync(ct);
                if (await r.ReadAsync(ct))
                    nomDeposant = FluxModelesHtml.CiviliteNomPrenom(r.IsDBNull(0) ? null : r.GetString(0), r.IsDBNull(1) ? null : r.GetString(1),
                                                                   r.IsDBNull(2) ? null : r.GetString(2));
            }
        }
        if (typeDeposant == "AUTRE") nomDeposant = FluxModelesHtml.Texte(evt["EVNPR_NOM_DEPOSANT_GED"]);
        var codeBarre = avecPiece == "1" ? "*JUDJ" + idEvenement.PadLeft(9, '0') + "*" : "";

        var flux = new FluxXml("EDIT_EPI");
        flux.Etape("EP source instance").Operation("EP source instance")
            .Ult("2V evenement_procedure", idEvenement).Ult("avec pièce numérisée", avecPiece)
            .Ult("nature doc", FluxModelesHtml.Texte(evt["EVNPR_NATURE_DOC_GED"])).Ult("type deposant", typeDeposant)
            .Ult("id deposant GED", idDeposant).Ult("nom deposant", nomDeposant).Ult("code barre", codeBarre);

        var idInstance = dossier.TryGetValue("2J", out var instances) ? instances[0] : FluxModelesHtml.Texte(evt["EVNPR_ID_INSTN"]);
        if (int.TryParse(idInstance, out var idI)
            && await FluxModelesHtml.LigneAsync(cn, "SELECT INSTN_NOM_COURANT, INSTN_NUM_ROLE FROM v2.INSTANCE WHERE INSTN_ID_INSTN = @id", ct, ("@id", idI))
               is { } instance)
            flux.Etape("Instance").Operation("Instance").Ult("2J - INSTANCE", idInstance)
                .Ult("nom courant du dossier", FluxModelesHtml.Texte(instance["INSTN_NOM_COURANT"]))
                .Ult("n° de rôle", FluxModelesHtml.Texte(instance["INSTN_NUM_ROLE"]));
        return flux.Document;
    }
}
