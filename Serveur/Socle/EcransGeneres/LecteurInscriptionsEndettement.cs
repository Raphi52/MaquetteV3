using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// La liste de « Inscriptions d'endettement » (PROC_CINS) : les demandes CINS du greffe, avec leur inscription et son premier débiteur. Plan-0b5d53ce,
/// lot 13 (03/12/2026). L'écrivain : EcrivainInscriptionsEndettement.cs.
///
/// SOURCE (ancien RIG) : la grille de la saisie en masse, PROC_CINSM.MetierGridData (PROC_CINSM.cs:92-130) -- le numéro et la date de l'inscription,
/// le SIREN et la désignation du débiteur (DesignationDebiteursSansCivilite), le montant de la créance, la date de péremption, le numéro et
/// l'état de la demande. Groupes : « Saisie en masse » pour une demande fille d'une saisie en masse (DMND_ID_DMND_MERE, PROC_CINSM.cs:325-326),
/// « Saisie unitaire » sinon. États : A, Q, R (arrivée, qualifiée, à reprendre) -> À saisir ; V, T -> Inscrite ; N -> Réclamation ; O -> Refusée ;
/// les autres (interrompue I, en attente W) -> En cours. Les demandes à traiter d'abord, puis les plus récentes.
/// LA FORMALITÉ RSM (lot 38, 09/12/2026) : une demande posée par le flux RSM d'Infogreffe (sa ligne DEMAT_RSM, DMTRSM_ID_DMND, DematRsm.cs:51-63) dit
/// « formalité RSM, demande D… » : c'est le numéro que l'agent saisit dans « Inscription › Demande reçue par le flux RSM » pour la valider
/// (EcrivainInscriptionsEndettement.LireDemandeRsmAsync). Une base sans la table DEMAT_RSM n'a aucune formalité RSM.
/// </summary>
internal sealed class LecteurInscriptionsEndettement : ILecteurEcran
{
    public string Procedure => "PROC_CINS";

    /// <summary>Les groupes du descripteur, au mot près.</summary>
    internal const string Unitaire = "Saisie unitaire", EnMasse = "Saisie en masse";

    /// <summary>La requête de la liste ; <paramref name="rsm"/> : la base porte DEMAT_RSM, dont la formalité de chaque demande est lue.</summary>
    private static string Requete(bool rsm) => $"""
        SELECT TOP (@plafond)
               d.DMND_ID_DMND, d.DMND_ETAT_DEMANDE, d.DMND_NUM_DEMANDE, d.DMND_NOM, d.DMND_DATE_CREATION, d.DMND_DATE_VALIDATION, d.DMND_ID_DMND_MERE,
               i.NumeroInscription, i.TypeInscription, i.DateInscription, i.DatePeremption, c.MontantTotal, c.Monnaie,
               db.DBEND_DENOMINATION, db.DBEND_PATRONYME, db.DBEND_PRENOMS, db.DBEND_NUM_SIREN,
               {(rsm ? "CONVERT(bit, CASE WHEN EXISTS (SELECT 1 FROM v2.DEMAT_RSM AS m WHERE m.DMTRSM_ID_DMND = d.DMND_ID_DMND) THEN 1 ELSE 0 END)" : "CONVERT(bit, 0)")} AS Rsm,
               COUNT(*) OVER () AS Total
        FROM v2.DEMANDE AS d
        LEFT JOIN rec.Inscription AS i ON i.Id = d.DMND_ID_INSCR
        LEFT JOIN rec.Creance AS c ON c.Id = i.IdCreance
        OUTER APPLY (SELECT TOP (1) x.DBEND_DENOMINATION, x.DBEND_PATRONYME, x.DBEND_PRENOMS, x.DBEND_NUM_SIREN
                     FROM v2.DEBITEUR_END AS x WHERE x.DBEND_ID_INSCR = i.Id ORDER BY x.DBEND_NUM_ORDRE, x.DBEND_ID_DBEND) AS db
        WHERE d.DMND_CODE_PROSS = 'CINS' AND d.DMND_ETAT_DEMANDE <> 'X'
        ORDER BY CASE WHEN d.DMND_ETAT_DEMANDE IN ('A', 'Q', 'R') THEN 0
                      WHEN d.DMND_ETAT_DEMANDE = 'N' THEN 2
                      WHEN d.DMND_ETAT_DEMANDE IN ('V', 'T', 'O') THEN 3
                      ELSE 1 END,
                 d.DMND_DATE_CREATION DESC, d.DMND_ID_DMND DESC
        """;

    public async Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => await LectureEcran.LireAsync(baseGreffe, Requete(await LecteurArticles.TableAsync(baseGreffe, null, "v2.DEMAT_RSM", ct)), Ligne, ct,
                                        new SqlParameter("@plafond", plafond));

    private static LigneLue Ligne(SqlDataReader r)
    {
        var etatV2 = FormeLigne.Texte(r, "DMND_ETAT_DEMANDE");
        var (etat, faites) = etatV2 switch
        {
            "A" or "Q" or "R" => ("AFaire", Array.Empty<int>()),
            "V" or "T" => ("Validee", [0, 1, 2, 3, 4, 5]),
            // fix-ok: extension (lot 28, 05/12/2026) -- cause mesurée à la lecture du switch : l'état W (demande en attente, écrite par la mise en
            // attente) tombait dans `_ => En cours` ; il rejoint N (en attente), libellé « en attente » plus bas.
            "N" or "W" => ("EnAttente", [0, 1, 2]),
            "O" => ("Rejetee", [0, 1]),
            _ => ("EnCours", [0]),
        };
        var denomination = FormeLigne.Texte(r, "DBEND_DENOMINATION");
        var designation = denomination.Length > 0 ? denomination
                        : FormeLigne.Joindre(FormeLigne.Texte(r, "DBEND_PATRONYME"), FormeLigne.Texte(r, "DBEND_PRENOMS")).Replace(" · ", " ", StringComparison.Ordinal);
        var siren = FormeLigne.Siren(FormeLigne.Texte(r, "DBEND_NUM_SIREN"));
        var nomDemande = FormeLigne.Texte(r, "DMND_NOM");
        var nom = designation.Length > 0 ? FormeLigne.Joindre(designation, siren.Length > 0 ? $"SIREN {siren}" : null)
                : nomDemande.Length > 0 ? nomDemande : $"Demande n° {FormeLigne.Texte(r, "DMND_NUM_DEMANDE")}";

        var numero = FormeLigne.Texte(r, "NumeroInscription");
        var montant = r["MontantTotal"] is decimal m ? $"créance de {CriteresConsultation.Euros(m)}{(FormeLigne.Texte(r, "Monnaie") is { Length: > 0 } mo && mo != "EUR" ? $" ({mo})" : "")}" : null;
        var peremption = FormeLigne.DateDe(r, "DatePeremption") is { } p ? $"péremption le {FormeLigne.Date(p)}" : null;
        var quand = etat switch
        {
            "Validee" => FormeLigne.DateDe(r, "DateInscription") is { } d ? $"inscrite le {FormeLigne.Date(d)}" : "inscrite",
            "EnAttente" => $"{(etatV2 == "W" ? "en attente" : "réclamation")} du {FormeLigne.Date(FormeLigne.DateDe(r, "DMND_DATE_VALIDATION") ?? FormeLigne.DateDe(r, "DMND_DATE_CREATION"))}",
            "Rejetee" => $"refusée le {FormeLigne.Date(FormeLigne.DateDe(r, "DMND_DATE_VALIDATION") ?? FormeLigne.DateDe(r, "DMND_DATE_CREATION"))}",
            _ => $"reçue le {FormeLigne.Date(FormeLigne.DateDe(r, "DMND_DATE_CREATION"))}",
        };
        var inconnu = etatV2 is "A" or "Q" or "R" or "I" or "W" or "N" or "V" or "T" or "O" ? null : $"état « {etatV2} » de l'ancien RIG";
        var rsm = r["Rsm"] is true ? $"formalité RSM, demande {FormeLigne.Texte(r, "DMND_NUM_DEMANDE").Trim()}" : null;
        return new LigneLue(nom, FormeLigne.Joindre(numero.Length > 0 ? $"Inscription {numero}" : null, montant, peremption, quand, rsm, inconnu),
                            r["DMND_ID_DMND_MERE"] is DBNull ? Unitaire : EnMasse, etat, faites)
        {
            Id = FormeLigne.Texte(r, "DMND_ID_DMND"),
        };
    }
}
