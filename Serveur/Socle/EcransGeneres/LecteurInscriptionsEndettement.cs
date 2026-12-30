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
internal sealed class LecteurInscriptionsEndettement : IChoixEcran
{
    public string Procedure => "PROC_CINS";

    /// <summary>Les groupes du descripteur, au mot près.</summary>
    internal const string Unitaire = "Saisie unitaire", EnMasse = "Saisie en masse";

    /// <summary>La requête de la liste ; <paramref name="rsm"/> : la base porte DEMAT_RSM, dont la formalité de chaque demande est lue.</summary>
    private static string Requete(bool rsm) => $"""
        SELECT TOP (@plafond)
               d.Id AS DMND_ID_DMND, d.Etat AS DMND_ETAT_DEMANDE, d.NumeroDemande AS DMND_NUM_DEMANDE, d.Nom AS DMND_NOM, d.CreeLe AS DMND_DATE_CREATION, d.ValideeLe AS DMND_DATE_VALIDATION, d.IdDemandeMere AS DMND_ID_DMND_MERE,
               i.NumeroInscription, i.TypeSurete, i.DateInscription, i.DatePeremption, i.MontantTotal, i.Monnaie,
               db.Denomination, db.Patronyme, db.Prenoms, db.Siren,
               {(rsm ? "CONVERT(bit, CASE WHEN EXISTS (SELECT 1 FROM v2.DEMAT_RSM AS m WHERE m.DMTRSM_ID_DMND = d.Id) THEN 1 ELSE 0 END)" : "CONVERT(bit, 0)")} AS Rsm,
               COUNT(*) OVER () AS Total
        FROM rcs.DemandeLiee AS d
        LEFT JOIN rcs.Surete AS i ON i.Id = d.IdSurete
        OUTER APPLY (SELECT TOP (1) x.Denomination, x.Patronyme, x.Prenoms, x.Siren FROM rcs.PartieSureteNommee AS x WHERE x.IdSurete = i.Id AND x.Qualite = N'Debiteur' ORDER BY x.Ordre, x.Id) AS db
        WHERE d.CodeFonction = 'CINS' AND d.Etat <> 'X'
        ORDER BY CASE WHEN d.Etat IN ('A', 'Q', 'R') THEN 0
                      WHEN d.Etat = 'N' THEN 2
                      WHEN d.Etat IN ('V', 'T', 'O') THEN 3
                      ELSE 1 END,
                 d.CreeLe DESC, d.Id DESC
        """;

    public async Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => await LectureEcran.LireAsync(baseGreffe, Requete(await LecteurArticles.TableAsync(baseGreffe, null, "v2.DEMAT_RSM", ct)), Ligne, ct,
                                        new SqlParameter("@plafond", plafond));

    /// <summary>Les listes de choix et la règle de chaque type (ReglesInscription.cs) ; rien n'y dépend d'un dossier.</summary>
    public Task<ChoixEcran> LireChoixAsync(SqlConnection baseGreffe, string demande, string dossier, CancellationToken ct) => ReglesInscription.ChoixAsync(baseGreffe, ct);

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
        var denomination = FormeLigne.Texte(r, "Denomination");
        var designation = denomination.Length > 0 ? denomination
                        : FormeLigne.Joindre(FormeLigne.Texte(r, "Patronyme"), FormeLigne.Texte(r, "Prenoms")).Replace(" · ", " ", StringComparison.Ordinal);
        var siren = FormeLigne.Siren(FormeLigne.Texte(r, "Siren"));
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
