using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

// ============================================================
// « TIERS PAYEURS » DE L'EXPRESSO (PROC_GESTTIERSPAYEURS) : AJOUTER, MODIFIER, SUPPRIMER un payeur principal, dans la grille
// (plan-0b5d53ce, lot 21, « Expresso 2/6 », 04/12/2026). Lecteur : LecteurClientsExpresso.cs (LecteurTiersPayeurs).
//
// SOURCE FAISANT FOI : le programme VB6 Expresso, D:\RigApplication\Source\VB6\Exe\Rig\RIG_Factu_Expresso.
//   - frmPayeurFiche.frm, CmdValider_Click (:317-384) : abrégé obligatoire, « Le nom abrégé du mandataire doit être saisi. »
//     (:317-331), nom obligatoire (:334, « Le nom du mandataire doit être saisi. »), abrégé unique sur TOUTE la table PAYEUR
//     (:346, « Un mandataire ayant cet abrégé existe déjà. ») ; l'abrégé s'écrit en majuscules (UCase, :360 et :364) ;
//     INSERT (:360-362) : PYEUR_DATE_CREATION = maintenant, PYEUR_IS_PRINCIPAL = 1, PYEUR_ID_MNDPC = le mandataire PC ou NULL,
//     PYEUR_EMAIL ; un champ vide s'écrit NULL (DQ("") rend « NULL », modOutilSQL.bas:172-175 ; lot 54) ; UPDATE (:364-377) : les mêmes colonnes, SANS la date de
//     création ; PYEUR_IS_ACTIF n'est jamais écrit (défaut 1 de la base).
//   - frmPayeurFiche.frm, Form_Activate (:386-422) : l'abrégé TPG se verrouille (:407) ; le mandataire PC se choisit dans
//     MANDATAIRE_PC (Form_Load :424-453).
//   - frmPayeurListe.frm, cmdSupprimer_Click (:200-288) : TPG ne se supprime pas (:209-213) ; refus si le payeur est lié à une
//     procédure collective (:218, PRCLL_ID_PYEUR), à une prévention (:232, PREVE_ID_PYEUR), à une facture (:247, FACTU_ID_PYEUR) ou à
//     une ventilation (:261, VENTI_ID_PYEUR), dans cet ordre, au message VB6 de chacun ; puis DELETE PAYEUR (:281).
// CONTROLES DE RIG v2 gardés (la V2 les écrit pour le même objet, OPE_TIERSPAYEURSDETAIL.cs) : l'abrégé « DEBITEUR » n'est pas
// valable (:197-198 à la création, :221-222 à la modification, le texte de la V2 au mot près) ; un abrégé réservé se verrouille
// (ici TPG, comme VB6).
//
// CONTROLES EN ROUGE (lot 1 du plan-0b5d53ce) : chaque champ fautif reçoit son message (IssueGeste.Refuser(ChampEnErreur...)) ; tous
// les contrôles de champ sont joués avant de refuser. Aucune écriture avant la fin des contrôles (EcrivainEcran.cs, point 4).
// LIGNE REFUSEE (suppression) : un refus sans champ met la ligne en rouge.
//
// NON REPRIS (tranché au lot 45, 11/12/2026, nommé au chef) :
//   - la ville déduite du code postal (frmPayeurFiche.frm:455-478, txtCpAdress_Validate) : RIG v2 appelle RigChargerCodePostal
//     (RigDatabase/dbo/Stored Procedures/RigChargerCodePostal.sql), qui lit FIC_HEXCOM de la base MediaPoste (HXCOM_CPSTL LIKE cp + '%',
//     HXCOM_ACTUAL ni 2 ni 3) ; la ville HXCOM_NCMAJ n'est reprise que si UNE seule répond, sinon le champ est vidé. Ni la base du greffe ni la
//     copie de dev ne portent ce référentiel (127.0.0.1,14330 lu le 11/12/2026 : aucune base MediaPoste, aucune table FIC_HEXCOM ;
//     EcrivainIntegrationCreances.cs:62). La V3 garde donc la ville SAISIE ; l'importer serait un référentiel neuf, à décider par l'utilisateur ;
//   - hors périmètre, rien à reprendre : la VB6 ne pré-remplit RIEN depuis un mandataire. frmPayeurFiche.frm:438-451 charge la liste
//     MANDATAIRE_PC dans cboPayeur (« - Aucun - » en tête) et :402-403 relie le payeur à son mandataire ; la V3 fait ce lien par l'abrégé, en rouge sinon.
// ÉCARTS À LA V2, hors VB6 (la fiche VB6 ne fait pas ces gestes, voulu) : le nettoyage du code postal (OPE_TIERSPAYEURSDETAIL.cs:296) et la date
// de création réécrite à chaque enregistrement (Payeur.Sauve, Payeur.cs:242-245).
// REMPLACÉ : la demande « GPAYEUR » créée et clôturée à chaque geste (OPE_TIERSPAYEURSDETAIL.cs:209, :235, :276) : le journal des gestes la remplace (décision du plan).
// TRACE : famille « client », « a cree », « a modifie », « a supprime ».
// ============================================================

/// <summary>L'écrivain des tiers payeurs principaux (Ajouter, Modifier, Supprimer), joué par la route des gestes.</summary>
internal sealed class EcrivainTiersPayeursExpresso : IEcrivainEcran
{
    public string Procedure => "PROC_GESTTIERSPAYEURS";
    public string Ecran => "Tiers payeurs";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Ajouter, TypeGeste.Modifier, TypeGeste.Supprimer];

    /// <summary>Le message de RIG v2 pour un abrégé « DEBITEUR » à la création (OPE_TIERSPAYEURSDETAIL.cs:197-198).</summary>
    internal const string DebiteurCreation = "L'abrégé débiteur n'est pas valable";

    /// <summary>Le message de RIG v2 pour un abrégé « DEBITEUR » à la modification (OPE_TIERSPAYEURSDETAIL.cs:221-222, sans correction).</summary>
    internal const string DebiteurModification = "L'abregé débiteur n'est pas valable";

    /// <summary>L'abrégé du payeur réservé, verrouillé dans la fiche VB6 (frmPayeurFiche.frm:407) et interdit à la suppression (frmPayeurListe.frm:210).</summary>
    internal const string Reserve = "TPG";

    public Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct) => geste.Demande.Type switch
    {
        TypeGeste.Ajouter => AjouterAsync(geste, ct),
        TypeGeste.Supprimer => SupprimerAsync(geste, ct),
        _ => ModifierAsync(geste, ct),
    };

    /// <summary>Un payeur principal, tel que la fiche VB6 le porte. Mandataire : son abrégé saisi ; IdMandataire : son identifiant
    /// dans MANDATAIRE_PC, null pour « - Aucun - ».</summary>
    private sealed record Payeur(int Id, string Abrege, string Libelle, string Mandataire, int? IdMandataire, string Adresse, string Complement,
                                 string CodePostal, string Ville, string Courriel);

    private static string? Saisi(GesteEnCours geste, string colonne) => geste.Demande.Valeurs.TryGetValue(colonne, out var v) ? v.Trim() : null;

    /// <summary>Une valeur comme DQ de la fiche VB6 l'écrit : NULL si elle est vide (modOutilSQL.bas:172-175), sinon le texte.
    /// fix-ok: cause mesurée (lot 54, 12/12/2026) -- le tiers payeur L54TP de la copie de dev portait '' au complément et au courriel, RIG_DEV
    /// NULL (BARBEY, id 7) : la V3 écrivait la chaîne vide.</summary>
    private static string? Dq(string valeur) => valeur.Length == 0 ? null : valeur;

    private static async Task<IssueGeste> AjouterAsync(GesteEnCours geste, CancellationToken ct)
    {
        var p = new Payeur(0, (Saisi(geste, LecteurTiersPayeurs.ColAbrege) ?? "").ToUpperInvariant(), Saisi(geste, LecteurTiersPayeurs.ColDesignation) ?? "",
            Saisi(geste, LecteurTiersPayeurs.ColMandataire) ?? "", null, Saisi(geste, LecteurTiersPayeurs.ColAdresse) ?? "",
            Saisi(geste, LecteurTiersPayeurs.ColComplement) ?? "", Saisi(geste, LecteurTiersPayeurs.ColCodePostal) ?? "",
            Saisi(geste, LecteurTiersPayeurs.ColVille) ?? "", Saisi(geste, LecteurTiersPayeurs.ColCourriel) ?? "");
        if (await ControlesAsync(geste, p, null, ct) is { } refus) return refus;
        p = p with { IdMandataire = await MandataireAsync(geste, p.Mandataire, ct) };

        // Les DEFAULT de RIG_DEV (PYEUR_IS_ACTIF, PAYEUR.sql:14) que la base V3 ne porte pas : CreationV2.InsererAsync (lot 54).
        var nouveau = await CreationV2.InsererAsync(geste, "v2.PAYEUR", "PYEUR_ID_PYEUR", new Dictionary<string, object?>
        {
            ["PYEUR_ABREGE"] = p.Abrege, ["PYEUR_LIBELLE"] = p.Libelle, ["PYEUR_LIGNE_ADRESSE"] = Dq(p.Adresse), ["PYEUR_SUITE_ADRESSE"] = Dq(p.Complement),
            ["PYEUR_CODE_POSTAL"] = Dq(p.CodePostal), ["PYEUR_LOCALITE_POSTALE"] = Dq(p.Ville), ["PYEUR_DATE_CREATION"] = geste.Maintenant,
            ["PYEUR_IS_PRINCIPAL"] = true, ["PYEUR_ID_MNDPC"] = p.IdMandataire, ["PYEUR_EMAIL"] = Dq(p.Courriel),
        }, ct);
        var id = nouveau.ToString(CultureInfo.InvariantCulture);
        return IssueGeste.Ecrit($"Tiers payeur {p.Abrege} créé : {p.Libelle}.", [id],
            new TraceGeste("client", $"le tiers payeur {p.Abrege}", id, "a cree", null, p with { Id = nouveau }));
    }

    private static async Task<IssueGeste> ModifierAsync(GesteEnCours geste, CancellationToken ct)
    {
        var id = geste.Demande.Ids.FirstOrDefault() ?? "";
        if (CriteresConsultation.Entier(id) is not { } n || await LireAsync(geste, n, ct) is not { } avant)
            return IssueGeste.Refuser($"Tiers payeur introuvable dans la base du greffe ({id}).");

        // Une colonne absente de la demande garde la valeur de la base (GesteEcran : Modifier n'envoie que ses cellules changées).
        var apres = avant with
        {
            Abrege = (Saisi(geste, LecteurTiersPayeurs.ColAbrege) ?? avant.Abrege).ToUpperInvariant(),
            Libelle = Saisi(geste, LecteurTiersPayeurs.ColDesignation) ?? avant.Libelle,
            Mandataire = Saisi(geste, LecteurTiersPayeurs.ColMandataire) ?? avant.Mandataire,
            Adresse = Saisi(geste, LecteurTiersPayeurs.ColAdresse) ?? avant.Adresse,
            Complement = Saisi(geste, LecteurTiersPayeurs.ColComplement) ?? avant.Complement,
            CodePostal = Saisi(geste, LecteurTiersPayeurs.ColCodePostal) ?? avant.CodePostal,
            Ville = Saisi(geste, LecteurTiersPayeurs.ColVille) ?? avant.Ville,
            Courriel = Saisi(geste, LecteurTiersPayeurs.ColCourriel) ?? avant.Courriel,
        };
        if (apres == avant) return IssueGeste.Refuser("Rien à enregistrer : aucune valeur ne change.");
        if (await ControlesAsync(geste, apres, n, ct) is { } refus) return refus;
        apres = apres with { IdMandataire = await MandataireAsync(geste, apres.Mandataire, ct) };

        await geste.EcrireAsync("""
            UPDATE v2.PAYEUR SET PYEUR_ABREGE = @abrege, PYEUR_LIBELLE = @libelle, PYEUR_LIGNE_ADRESSE = @adresse, PYEUR_SUITE_ADRESSE = @complement,
                PYEUR_CODE_POSTAL = @cp, PYEUR_LOCALITE_POSTALE = @ville, PYEUR_IS_PRINCIPAL = 1, PYEUR_EMAIL = @courriel, PYEUR_ID_MNDPC = @mandataire
            WHERE PYEUR_ID_PYEUR = @id
            """, ct, new SqlParameter("@abrege", apres.Abrege), new SqlParameter("@libelle", apres.Libelle),
            new SqlParameter("@adresse", (object?)Dq(apres.Adresse) ?? DBNull.Value), new SqlParameter("@complement", (object?)Dq(apres.Complement) ?? DBNull.Value),
            new SqlParameter("@cp", (object?)Dq(apres.CodePostal) ?? DBNull.Value), new SqlParameter("@ville", (object?)Dq(apres.Ville) ?? DBNull.Value),
            new SqlParameter("@courriel", (object?)Dq(apres.Courriel) ?? DBNull.Value),
            new SqlParameter("@mandataire", (object?)apres.IdMandataire ?? DBNull.Value), new SqlParameter("@id", n));
        return IssueGeste.Ecrit($"Tiers payeur {apres.Abrege} enregistré.", [id],
            new TraceGeste("client", $"le tiers payeur {apres.Abrege}", id, "a modifie", avant with { IdMandataire = null }, apres with { IdMandataire = null }));
    }

    private static async Task<IssueGeste> SupprimerAsync(GesteEnCours geste, CancellationToken ct)
    {
        var id = geste.Demande.Ids.FirstOrDefault() ?? "";
        if (CriteresConsultation.Entier(id) is not { } n || await LireAsync(geste, n, ct) is not { } p)
            return IssueGeste.Refuser($"Tiers payeur introuvable dans la base du greffe ({id}).");
        // frmPayeurListe.frm:209-212 : le TPG ne se supprime pas.
        if (p.Abrege == Reserve) return IssueGeste.Refuser("Il est impossible de supprimer le mandataire 'TPG'.");

        // frmPayeurListe.frm:218-261 : un payeur lié à une PC, une prévention, une facture ou une ventilation ne se supprime pas.
        await using (var r = await geste.LireAsync("""
                         SELECT
                           (SELECT COUNT(*) FROM pcol.ProcedureCollective WHERE IdPayeur = @id),
                           (SELECT COUNT(*) FROM v2.PREVENTION WHERE PREVE_ID_PYEUR = @id),
                           (SELECT COUNT(*) FROM v2.FACTURE WHERE FACTU_ID_PYEUR = @id),
                           (SELECT COUNT(*) FROM v2.VENTILATION WHERE VENTI_ID_PYEUR = @id)
                         """, ct, new SqlParameter("@id", n)))
        {
            await r.ReadAsync(ct);
            if (r.GetInt32(0) > 0) return IssueGeste.Refuser("Impossible de supprimer ce mandataire car il est associé à au moins une procédure collective.");
            if (r.GetInt32(1) > 0) return IssueGeste.Refuser("Impossible de supprimer ce mandataire car il est associé à au moins une prévention.");
            if (r.GetInt32(2) > 0) return IssueGeste.Refuser("Impossible de supprimer ce mandataire car il est associé à au moins une facture.");
            if (r.GetInt32(3) > 0) return IssueGeste.Refuser("Impossible de supprimer ce mandataire car il est associée à au moins une ventilation.");
        }
        await geste.EcrireAsync("DELETE FROM v2.PAYEUR WHERE PYEUR_ID_PYEUR = @id", ct, new SqlParameter("@id", n));
        return IssueGeste.Ecrit($"Suppression réussie : le tiers payeur {p.Abrege} ({p.Libelle}) est supprimé.", [id],
            new TraceGeste("client", $"le tiers payeur {p.Abrege}", id, "a supprime", p with { IdMandataire = null }, null));
    }

    /// <summary>Les contrôles de la fiche VB6 et de RIG v2 : TOUS joués, leurs messages rendus champ par champ. Null : rien à corriger.</summary>
    private static async Task<IssueGeste?> ControlesAsync(GesteEnCours geste, Payeur p, int? idActuel, CancellationToken ct)
    {
        var erreurs = new List<ChampEnErreur>();
        if (await ControleAbregeAsync(geste, p.Abrege, idActuel, ct) is { } abrege) erreurs.Add(new(LecteurTiersPayeurs.ColAbrege, abrege));
        if (p.Libelle.Length == 0) erreurs.Add(new(LecteurTiersPayeurs.ColDesignation, "Le nom du mandataire doit être saisi."));
        else if (p.Libelle.Length > 100) erreurs.Add(new(LecteurTiersPayeurs.ColDesignation, "100 caractères au plus."));
        if (p.Mandataire.Length > 0 && await MandataireAsync(geste, p.Mandataire, ct) is null)
            erreurs.Add(new(LecteurTiersPayeurs.ColMandataire, "Ce mandataire PC n'existe pas."));
        return erreurs.Count == 0 ? null : IssueGeste.Refuser(erreurs.ToArray());
    }

    /// <summary>Le premier contrôle de l'abrégé qui le refuse, ou null : un champ ne porte qu'un message (frmPayeurFiche.frm:322-331,
    /// :346 ; OPE_TIERSPAYEURSDETAIL.cs:197-198, :221-222 ; :407 pour TPG).</summary>
    private static async Task<string?> ControleAbregeAsync(GesteEnCours geste, string abrege, int? idActuel, CancellationToken ct)
    {
        if (abrege.Length == 0) return "Le nom abrégé du mandataire doit être saisi.";
        if (abrege.Length > 10) return "10 caractères au plus.";
        if (abrege is "DEBITEUR" or "DÉBITEUR") return idActuel is null ? DebiteurCreation : DebiteurModification;
        if (idActuel is { } n && await LireAsync(geste, n, ct) is { } avant && avant.Abrege == Reserve && abrege != Reserve)
            return "L'abrégé TPG est réservé : il ne se modifie pas.";
        if (await AbregePrisAsync(geste, abrege, idActuel, ct)) return "Un mandataire ayant cet abrégé existe déjà.";
        return null;
    }

    private static async Task<bool> AbregePrisAsync(GesteEnCours geste, string abrege, int? idActuel, CancellationToken ct)
    {
        // frmPayeurFiche.frm:346 : l'abrégé est unique sur toute la table PAYEUR, payeurs non principaux compris.
        await using var r = await geste.LireAsync("SELECT PYEUR_ID_PYEUR FROM v2.PAYEUR WHERE PYEUR_ABREGE = @a", ct, new SqlParameter("@a", abrege));
        while (await r.ReadAsync(ct))
            if (r.GetInt32(0) != idActuel) return true;
        return false;
    }

    /// <summary>L'identifiant du mandataire PC de cet abrégé (MANDATAIRE_PC), null pour « - Aucun - » (chaîne vide).</summary>
    private static async Task<int?> MandataireAsync(GesteEnCours geste, string abrege, CancellationToken ct)
    {
        if (abrege.Length == 0) return null;
        await using var r = await geste.LireAsync("SELECT Id AS MNDPC_ID_MNDPC FROM pcol.MandataireJudiciaire WHERE Abrege = @m", ct, new SqlParameter("@m", abrege));
        return await r.ReadAsync(ct) ? r.GetInt32(0) : null;
    }

    private static async Task<Payeur?> LireAsync(GesteEnCours geste, int id, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT p.PYEUR_ID_PYEUR, p.PYEUR_ABREGE, p.PYEUR_LIBELLE, p.PYEUR_LIGNE_ADRESSE, p.PYEUR_SUITE_ADRESSE, p.PYEUR_CODE_POSTAL,
                   p.PYEUR_LOCALITE_POSTALE, p.PYEUR_EMAIL, p.PYEUR_ID_MNDPC, m.Abrege AS MNDPC_ABREGE
            FROM v2.PAYEUR AS p WITH (UPDLOCK) LEFT JOIN pcol.MandataireJudiciaire AS m ON m.Id = p.PYEUR_ID_MNDPC
            WHERE p.PYEUR_ID_PYEUR = @id AND p.PYEUR_IS_PRINCIPAL = 1
            """, ct, new SqlParameter("@id", id));
        if (!await r.ReadAsync(ct)) return null;
        return new Payeur(id, FormeLigne.Texte(r, "PYEUR_ABREGE"), FormeLigne.Texte(r, "PYEUR_LIBELLE"), FormeLigne.Texte(r, "MNDPC_ABREGE"),
            r.IsDBNull(r.GetOrdinal("PYEUR_ID_MNDPC")) ? null : r.GetInt32(r.GetOrdinal("PYEUR_ID_MNDPC")),
            FormeLigne.Texte(r, "PYEUR_LIGNE_ADRESSE"), FormeLigne.Texte(r, "PYEUR_SUITE_ADRESSE"), FormeLigne.Texte(r, "PYEUR_CODE_POSTAL"),
            FormeLigne.Texte(r, "PYEUR_LOCALITE_POSTALE"), FormeLigne.Texte(r, "PYEUR_EMAIL"));
    }
}
