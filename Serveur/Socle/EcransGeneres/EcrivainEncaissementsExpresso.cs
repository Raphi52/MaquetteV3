using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;

namespace RigV3.Serveur.Socle.EcransGeneres;

// ============================================================
// LES GESTES DES ENCAISSEMENTS DE L'EXPRESSO (lot 22 du plan-0b5d53ce, « Expresso 3/6 », 08/12/2026). Descripteurs :
// Pont/EcransGeneres/ExpressoEncaissements.cs ; lignes : LecteurEncaissementsExpresso.cs. Mode d'emploi : EcrivainEcran.cs (une
// transaction par geste, le journal des gestes du socle, les contrôles avant toute écriture, les champs et lignes en rouge).
//
// SOURCE FAISANT FOI : le programme VB6 Expresso, D:\RigApplication\Source\VB6\Exe\Rig\RIG_Factu_Expresso, et le composant de mise à jour
// des encaissements qu'il appelle, D:\RigApplication\Source\VB6\Bin Ult Cliente\CLI_FACTURATION\FrmSaisieEncmtEvol.frm (FSE ci-dessous) ;
// les écritures des objets ENCAISSEMENT et VENTILATION : Source\VB6\Bin Client Serveur Local\RIG_CliSerL_FactMet\ENCAISSEMENT.cls
// (Insertion :518-578) et VENTILATION.cls (Insertion :115-190, MiseAJour :192).
//
// « Gestion commerciale » (PROC_GCOM, FrmGestionGene.frm) :
//   - REJETER LE CHÈQUE (MnuRejetEncmt_Click :4943-5042) : un montant négatif est refusé (« Vous ne pouvez rejeter un encaissement de
//     remboursement ! », :4957-4962) ; frmEncmt_Rejet en mode « AjGes » (motif obligatoire « Le motif du rejet n'a pas été renseigné. »,
//     frmEncmt_Rejet.frm:289-294 ; le client et l'adresse pré-remplis du client de la PREMIÈRE ventilation, « prénom nom » et « ligne suite|cp
//     ville », :4972-4976) écrit ENCAISSEMENT_RECUS_REJETES (:318-330) ; puis la contre-passation (FSE enacm_RejEncmt :897-912,
//     m_AnnulerEncaissement :1034-1111), avec les contrôles d'AllowMiseAJour en mode annulation (FSE :3829-4031 : le droit ENCUPDDEL ou
//     ENCUPDEDU ; un encaissement « déjà utilisé » par une facture exige ENCUPDEDU, :3949-3999) et des affaires libres
//     (m_VerifierLiberteTouteVenti :1275-1320). NF525 : un greffe certifié ne supprime JAMAIS l'encaissement rejeté, il le contre-passe
//     (FrmGestionGene.frm:4966-4969, :4989) ; la V3 certifie tous les greffes (SOC-018 CA06, Base/migrations/SOC-018_chaines.sql:113) : la
//     branche « non comptabilisé et non certifié -> suppression » (:5013-5039) ne se joue donc jamais. La lettre de rejet (case
//     « Éditer la lettre de rejet », EditerLettreRejet, ModGeneral.bas:2350-2373, Expresso_Rejet.rpt) est posée dans la file des éditions.
//   - ANNULER L'ENCAISSEMENT (MnuCancelEncmt_click :5321-5338 -> FSE enacm_CclEncmt :880-895) : la même contre-passation, mode « REG ».
//   - LA CONTRE-PASSATION (m_AnnulerEncaissement) : un ENCAISSEMENT neuf -- montant opposé, date = maintenant, banque, payeur et numéro de
//     titre de l'origine, commentaire « Régul. de l'encmt (<libellé du mode> N° <titre>) du <jj-mm-aa> », l'utilisateur, l'arrivée (celle de
//     l'origine, sinon celle de la demande de la première affaire ventilée, sinon la première arrivée : m_MajEncmtArrv :2356-2406), mode
//     « R » + mode d'origine s'il existe en type REG pour un rejet, sinon « REG » ; ni remis, ni banque, ni date de TVA, ni origine (NULL :
//     DQ/CID de chaînes vides) -- et une VENTILATION opposée par ventilation d'origine (même affaire, même tiers payeur, date = maintenant) ; le
//     client d'attente (compte 99999999) devient « Client Divers Special ANNULATION » sur la ventilation opposée ET sur celle d'origine
//     (:1081-1086). Sans ce client, RIG v2 s'arrête sur une erreur (VENTILATION.Insertion, « ID Client manquant ») : la V3 le refuse en rouge.
//   - MODIFIER LE COMMENTAIRE (MnuModifCommEncmt_Click :4416-4451) : « UPDATE ENCAISSEMENT SET ENCMT_COMMENTAIRE » (199 caractères, frmSaisie),
//     vide = NULL (DQ) ; inchangé : rien n'est écrit (:4434).
//   - ÉDITER LE REÇU (EditerRecu :4325-4408, Expresso_RECU_PROV.rpt, « Reçu de provision ») : posé dans la file des éditions.
// « Chèques rejetés » (PROC_REJET, frmListeEncmtRejet.frm et frmEncmt_Rejet.frm) :
//   - AJOUTER (mnuNouveau_Click :552-584, « AjFrm ») : numéro de titre (« Aucun numéro de titre n'a été saisie. », chiffres seuls :
//     txtNumCheque_KeyPress :428-436), date pas après aujourd'hui (« La date saisie est supérieure à la date du jour. »), montant
//     (« Aucun montant n'a été saisie. », jamais négatif : txtMontant_KeyPress :409-411), motif (« Le motif du rejet n'a pas été renseigné. ») ;
//     INSERT ENCAISSEMENT_RECUS_REJETES (:318-330), date de création = maintenant ;
//   - MODIFIER (cmdModifier_Click :343-389, « ModFrm ») : le motif (obligatoire), le client et son adresse SEULS (:296-302) ;
//   - SUPPRIMER (cmdSupprimer_Click :399-431) : « DELETE ENCAISSEMENT_RECUS_REJETES WHERE ENCRR_ID_ENCRR = … » ;
//   - ÉDITER LA LETTRE DE REJET (EditerLettreRejet) : posée dans la file des éditions.
// « Libérer une affaire » (PROC_LIBAFFAIRE, FrmLibereAffaire.frm, cmdValider_Click :149-179) : « UPDATE AFFAIRE SET AFFRE_ID_UTLST_EN_COURS =
//   NULL » sur chaque affaire cochée ; aucune cochée : « Aucune affaire n'est sélectionnée dans la liste. ».
// « Gestion commerciale », suite : ÉDITER L'ÉTAT DE L'AFFAIRE (MnuEtatAffaire_Click, FrmGestionGene.frm:4261-4298, « Editer un état de cette
//   affaire ») pose l'état Crystal « EtatAffaire » de chaque affaire ventilée par les encaissements cochés (LecteurEtatAffaire.cs,
//   EtatAffaireExpresso) dans la file des éditions. « État d'une affaire » (PROC_ETATAFFAIRE, frmEtatAffaire.frm) : EcrivainEtatAffaire, en fin
//   de fichier ; « Encaissements non utilisés » (PROC_NONUTIL, frm_EncmtNonUtilise.frm) : EcrivainEncaissementsNonUtilises.
//
// PAR LOT : une File joue ses gestes sur toutes les lignes cochées ; chaque ligne refusée est rendue en rouge (IssueGeste.Ligne) et les
// autres sont écrites dans la même transaction (comme EcrivainEcran.cs, Fait.Erreurs). Tous les contrôles passent avant la première écriture.
// NF525 : chaque encaissement écrit (la contre-passation) ou modifié (le commentaire) entre dans la file FILE_TRAITEMENT que le déclencheur
// trg_AfterInsertEncaissement de RIG v2 remplit et que son service de certification signe (SignatureNf525V2.cs).
// LA TRACE NF525 DU REÇU (lot 23, 11/12/2026) : « Éditer le reçu » écrit l'événement JET 156 « reedition recu de provision » (TracerJET,
// FrmGestionGene.frm:4399 ; SignatureNf525V2.TracerJetAsync : SP_INSERT_JET refait dans la transaction, v2.JET_P puisque 156 est purgeable).
// NON REPRIS (nommés) : le verrou que RIG v2 pose puis retire sur les affaires pendant le geste
// (m_AffaireIsLibre, FSE :3102-3170 : la transaction de la V3 en tient lieu) ; les avertissements « encaissement déjà utilisé » de
// l'agent qui a ENCUPDEDU (FSE :3972-3993 : un message, rien d'écrit). La SUPPRESSION d'un encaissement n'est pas un geste : RIG v2 la
// refuse sous certification (MnusupprEncmt_Click, FrmGestionGene.frm:5277-5283), et la V3 certifie tous les greffes.
// LES AUTRES MENUS DE FrmGestionGene (lot 22, 09/12/2026, le soir) : l'arbre d'une affaire (ArbreGestionCommerciale.cs) et ses gestes
// (GestesGestionCommerciale.cs) -- ajouter, modifier, transférer un encaissement ; ses ventilations ; solder une facture ; perte et profit ;
// avoir total ; refacturer ; supprimer une tarification ; déplacer une demande ; la note interne ; vérifier l'affaire ; le commentaire d'une
// facture (CommenterAsync, ci-dessous) ; et les menus qui ouvrent l'éditeur de facture de RIG v2 (10/12/2026) : nouvelle facture, modifier la
// tarification, avoir partiel, consulter la facture, duplicata (sa réimpression reste au moteur d'édition, nommée dans GestesGestionCommerciale.cs).
// ============================================================

/// <summary>Ce que les gestes d'encaissement partagent : la contre-passation, le droit, les éditions posées.</summary>
internal static class EncaissementsExpresso
{
    /// <summary>Un encaissement relu sous verrou, avec ce dont ses gestes ont besoin.</summary>
    internal sealed record Encaissement(int Id, decimal Montant, DateTime Date, string? Payeur, string? Titre, string? Mode, string ModeLibelle,
        string? Banque, DateTime? Comptabilise, int? Remis, int? Arrivee, string? Commentaire);

    /// <summary>Une ventilation d'encaissement.</summary>
    internal sealed record Ventilation(int Id, int? Client, int? Affaire, int? Payeur, decimal Montant);

    internal static async Task<Encaissement?> LireAsync(GesteEnCours geste, int id, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT e.ENCMT_ID_ENCMT, e.ENCMT_MONTANT, e.ENCMT_DATE_ENCAISSEMENT, e.ENCMT_DESIGNATION_PAYEUR, e.ENCMT_NUMERO_TITRE, e.ENCMT_MODE_PAIEMENT,
                   mp.Libelle AS ModeLibelle, e.ENCMT_DESIGNATION_BANQUE, e.ENCMT_DATE_COMPTABILISATION, e.ENCMT_REMIS,
                   e.ENCMT_ID_ARRV, e.ENCMT_COMMENTAIRE
            FROM v2.ENCAISSEMENT AS e WITH (UPDLOCK, HOLDLOCK)
            LEFT JOIN fac.ModePaiement AS mp ON mp.Code = e.ENCMT_MODE_PAIEMENT
            WHERE e.ENCMT_ID_ENCMT = @id
            """, ct, new SqlParameter("@id", id));
        if (!await r.ReadAsync(ct)) return null;
        string? T(string c) => FormeLigne.Texte(r, c) is { Length: > 0 } t ? t : null;
        return new Encaissement(id, CriteresConsultation.Decimal(r, "ENCMT_MONTANT") ?? 0m, r.GetDateTime(2), T("ENCMT_DESIGNATION_PAYEUR"),
            T("ENCMT_NUMERO_TITRE"), T("ENCMT_MODE_PAIEMENT"), FormeLigne.Texte(r, "ModeLibelle"), T("ENCMT_DESIGNATION_BANQUE"),
            FormeLigne.DateDe(r, "ENCMT_DATE_COMPTABILISATION"), CriteresConsultation.EntierDe(r, "ENCMT_REMIS"),
            CriteresConsultation.EntierDe(r, "ENCMT_ID_ARRV"), T("ENCMT_COMMENTAIRE"));
    }

    internal static async Task<List<Ventilation>> VentilationsAsync(GesteEnCours geste, int idEncaissement, CancellationToken ct)
    {
        var ventilations = new List<Ventilation>();
        await using var r = await geste.LireAsync("""
            SELECT VENTI_ID_VENTI, VENTI_ID_CLIEN, VENTI_ID_AFFRE, VENTI_ID_PYEUR, VENTI_MONTANT
            FROM v2.VENTILATION WITH (UPDLOCK, HOLDLOCK) WHERE VENTI_ID_ENCMT = @id ORDER BY VENTI_ID_VENTI
            """, ct, new SqlParameter("@id", idEncaissement));
        while (await r.ReadAsync(ct))
            ventilations.Add(new Ventilation(r.GetInt32(0), CriteresConsultation.EntierDe(r, "VENTI_ID_CLIEN"), CriteresConsultation.EntierDe(r, "VENTI_ID_AFFRE"),
                CriteresConsultation.EntierDe(r, "VENTI_ID_PYEUR"), CriteresConsultation.Decimal(r, "VENTI_MONTANT") ?? 0m));
        return ventilations;
    }

    /// <summary>Le droit de mettre à jour les encaissements (FSE AllowMiseAJour :3876-3897) : ENCUPDDEL (non utilisés), ENCUPDEDU (déjà utilisés).</summary>
    internal static async Task<(bool NonUtilises, bool Utilises)> DroitsAsync(GesteEnCours geste, CancellationToken ct)
        => (await EditionsEtatsV2.ProcessusAutoriseAsync(geste, "ENCUPDDEL", ct), await EditionsEtatsV2.ProcessusAutoriseAsync(geste, "ENCUPDEDU", ct));

    /// <summary>L'action d'AllowMiseAJour (FSE :3846-3870) : les mots de ses messages ; seule l'annulation (le rejet l'appelle aussi, :855) passe un
    /// encaissement comptabilisé ou remis (:3907-3933).</summary>
    internal sealed record ActionMiseAJour(string Nom, string Verbe, string Participe)
    {
        internal static readonly ActionMiseAJour Annulation = new("Annulation", "annuler", "annulé"), Modification = new("Modification", "modifier", "modifié"),
                                        Ajout = new("Ajout", "ajouter", "ajouté"), Suppression = new("Suppression", "supprimer", "supprimé");
    }

    /// <summary>
    /// Les contrôles d'AllowMiseAJour (FSE :3829-4031 ; en mode annulation pour le rejet comme pour l'annulation, :837, :855) et des affaires
    /// libres (m_VerifierLiberteTouteVenti :1275-1320) : le message de RIG v2, ou null si le geste passe.
    /// </summary>
    internal static async Task<string?> ControlerMiseAJourAsync(GesteEnCours geste, Encaissement e, IReadOnlyList<Ventilation> ventilations,
        (bool NonUtilises, bool Utilises) droits, CancellationToken ct, ActionMiseAJour? action = null)
    {
        action ??= ActionMiseAJour.Annulation;
        // Les affaires ventilées doivent être libres (personne ne les tient ouvertes).
        var nonLibres = new List<int>();
        foreach (var affaire in ventilations.Where(v => v.Affaire is not null).Select(v => v.Affaire!.Value).Distinct())
        {
            await using var r = await geste.LireAsync("SELECT IdCompteEnCours FROM rcs.Affaire WHERE Id = @a", ct, new SqlParameter("@a", affaire));
            if (await r.ReadAsync(ct) && !r.IsDBNull(0)) nonLibres.Add(affaire);
        }
        if (nonLibres.Count > 0)
            return "Toutes les affaires des ventilations de l'encaissement ne sont pas libre. Vous ne pouvez travailler sur cet encaissements tant que " +
                   $"cette liste d'affaire ne sera pas libérée : {string.Join("", nonLibres.Select(a => a.ToString(CultureInfo.InvariantCulture) + ";"))}";
        if (!droits.NonUtilises && !droits.Utilises)
            return $"Vous n'avez pas les droits de {action.Nom} d'encaissement : votre demande ne peut être accomplie.";
        // Comptabilisé ou remis : seule l'annulation passe (FSE :3907-3933).
        if (action != ActionMiseAJour.Annulation && e.Comptabilise is { } compta)
            return $"Cet encaissement a déjà été comptabilisé le {compta.ToString("dd-MM-yyyy", CultureInfo.InvariantCulture)}, il ne peut donc pas être {action.Participe}.";
        if (action != ActionMiseAJour.Annulation && e.Remis is { } remis && remis != 0)
            return $"Cet encaissement fait partie du remis {remis.ToString(CultureInfo.InvariantCulture)} en attente de transfert en comptabilité, il ne peut donc pas être {action.Participe}.";
        // Une ventilation « utilisée » : les factures du couple affaire / client dépassent ses autres ventilations (FSE :3949-3969).
        if (!droits.Utilises)
            foreach (var v in ventilations.Where(v => v.Affaire is not null && v.Client is not null).DistinctBy(v => v.Affaire))
            {
                await using var r = await geste.LireAsync("""
                    SELECT ISNULL((SELECT SUM(f.FACTU_MONTANT_TTC) FROM v2.FACTURE AS f INNER JOIN rcs.Demande AS d ON d.NumeroDemande = f.FACTU_NUM_DEMANDE
                                   WHERE d.IdAffaire = @a AND f.FACTU_ID_CLIEN = @c), 0)
                         - ISNULL((SELECT SUM(VENTI_MONTANT) FROM v2.VENTILATION WHERE VENTI_ID_AFFRE = @a AND VENTI_ID_ENCMT <> @e AND VENTI_ID_CLIEN = @c), 0)
                    """, ct, new SqlParameter("@a", v.Affaire), new SqlParameter("@c", v.Client), new SqlParameter("@e", e.Id));
                if (await r.ReadAsync(ct) && Convert.ToDecimal(r.GetValue(0), CultureInfo.InvariantCulture) > 0m)
                    return $"Vous n'avez pas le droit de {action.Verbe} un encaissement déjà utilisé.";
            }
        return null;
    }

    /// <summary>Les clients d'attente (compte 99999999, m_RecupererClient99999999) et d'annulation (m_renvoyerIdClientDiversDannulation).</summary>
    internal static async Task<(int? Attente, int? Annulation)> ClientsAnnulationAsync(GesteEnCours geste, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT (SELECT TOP (1) Id FROM fac.ClientNomme WHERE NumeroCompte = '99999999' ORDER BY Id),
                   (SELECT TOP (1) Id FROM fac.ClientNomme WHERE Nom = 'Client Divers Special ANNULATION' AND Type = 'D' ORDER BY Id)
            """, ct);
        await r.ReadAsync(ct);
        return (r.IsDBNull(0) ? null : r.GetInt32(0), r.IsDBNull(1) ? null : r.GetInt32(1));
    }

    /// <summary>Le refus quand une ventilation est au client d'attente et que le client d'annulation manque (VENTILATION.Insertion lève).</summary>
    internal const string SansClientAnnulation =
        "Le client « Client Divers Special ANNULATION » manque dans la base du greffe : une ventilation au client d'attente (compte 99999999) ne peut pas être annulée.";

    /// <summary>Le mode de la contre-passation : « R » + le mode d'origine s'il existe en type REG pour un rejet (FSE :1056-1063), sinon « REG ».</summary>
    internal static async Task<string> ModeContrePassationAsync(GesteEnCours geste, Encaissement e, bool rejet, CancellationToken ct)
    {
        if (!rejet || e.Mode is null) return "REG";
        await using var r = await geste.LireAsync("SELECT Code FROM fac.ModePaiement WHERE Code = 'R' + @m AND TypeMode = 'REG'",
            ct, new SqlParameter("@m", e.Mode));
        return await r.ReadAsync(ct) ? r.GetString(0) : "REG";
    }

    /// <summary>L'arrivée de la contre-passation (m_MajEncmtArrv, FSE :2356-2406) : celle de l'origine (autre que 0 et 1), sinon celle de la
    /// demande de la première affaire ventilée, sinon la première arrivée de la base.</summary>
    internal static async Task<int?> ArriveeAsync(GesteEnCours geste, Encaissement e, IReadOnlyList<Ventilation> ventilations, CancellationToken ct)
    {
        if (e.Arrivee is { } a && a != 0 && a != 1) return a;
        // Sans affaire a la premiere ventilation, RIG v2 garde l'arrivee de l'origine (m_MajEncmtArrv rend Faux, :2368-2371).
        if (ventilations.FirstOrDefault()?.Affaire is not { } affaire) return e.Arrivee;
        await using (var r = await geste.LireAsync("SELECT TOP (1) IdArrivee AS DMND_ID_ARRV FROM rcs.Demande WHERE IdAffaire = @a", ct, new SqlParameter("@a", affaire)))
            if (await r.ReadAsync(ct) && !r.IsDBNull(0)) return Convert.ToInt32(r.GetValue(0), CultureInfo.InvariantCulture);
        // Aucune demande, ou une demande sans arrivee : la premiere arrivee de la base (:2378, :2385).
        if (!await DemandeClotureeV2.TableAsync(geste, "rcs.Arrivee", ct)) return e.Arrivee;
        await using var premiere = await geste.LireAsync("SELECT TOP (1) Id FROM rcs.Arrivee ORDER BY Id", ct);
        return await premiere.ReadAsync(ct) ? Convert.ToInt32(premiere.GetValue(0), CultureInfo.InvariantCulture) : e.Arrivee;
    }

    /// <summary>
    /// La contre-passation (m_AnnulerEncaissement, FSE :1034-1111) : l'encaissement opposé et ses ventilations opposées ; le client d'attente
    /// passe au client d'annulation, sur l'opposée et sur l'origine. Rend l'identifiant de l'encaissement écrit. Les contrôles sont faits.
    /// </summary>
    internal static async Task<int> ContrePasserAsync(GesteEnCours geste, Encaissement e, IReadOnlyList<Ventilation> ventilations, string mode, int? arrivee,
        int? utilisateur, (int? Attente, int? Annulation) clients, CancellationToken ct)
    {
        var commentaire = $"Régul. de l'encmt ({e.ModeLibelle}{(string.IsNullOrWhiteSpace(e.Titre) ? ")" : " N° " + e.Titre + ")")} du " +
                          e.Date.ToString("dd-MM-yy", CultureInfo.InvariantCulture);
        var oppose = await geste.InsererAsync("v2.ENCAISSEMENT", "ENCMT_ID_ENCMT", new Dictionary<string, object?>
        {
            ["ENCMT_ID_ARRV"] = arrivee is 0 ? null : arrivee, ["ENCMT_MONTANT"] = -e.Montant, ["ENCMT_DATE_ENCAISSEMENT"] = geste.Maintenant,
            ["ENCMT_COMPTE_BANCAIRE_REMIS"] = null, ["ENCMT_NUMERO_TITRE"] = Couper(e.Titre, 32), ["ENCMT_DESIGNATION_BANQUE"] = Couper(e.Banque, 99),
            ["ENCMT_DESIGNATION_PAYEUR"] = Couper(e.Payeur, 99), ["ENCMT_ID_UTLST"] = utilisateur, ["ENCMT_MODE_PAIEMENT"] = mode,
            ["ENCMT_ORIGINE"] = null, ["ENCMT_DATE_TVA"] = null, ["ENCMT_REMIS"] = null, ["ENCMT_ID_BANQU"] = null,
            ["ENCMT_COMMENTAIRE"] = Couper(commentaire, 255), ["ENCMT_RECU_ID_ADRBS"] = null, ["ENCMT_GUID"] = null,
        }, ct);
        await SignatureNf525V2.NouvelEncaissementAsync(geste, oppose, ct);
        foreach (var v in ventilations)
        {
            var client = v.Client;
            if (clients.Attente is { } attente && v.Client == attente && clients.Annulation is { } annulation)
            {
                client = annulation;
                await geste.EcrireAsync("UPDATE v2.VENTILATION SET VENTI_ID_CLIEN = @c WHERE VENTI_ID_VENTI = @v", ct,
                    new SqlParameter("@c", annulation), new SqlParameter("@v", v.Id));
            }
            await geste.InsererAsync("v2.VENTILATION", "VENTI_ID_VENTI", new Dictionary<string, object?>
            {
                ["VENTI_ID_PYEUR"] = v.Payeur, ["VENTI_ID_ENCMT"] = oppose, ["VENTI_ID_AFFRE"] = v.Affaire, ["VENTI_ID_CLIEN"] = client,
                ["VENTI_MONTANT"] = -v.Montant, ["VENTI_DATE_DEMANDE_TPG"] = null, ["VENTI_DATE_VENTILATION"] = geste.Maintenant,
            }, ct);
        }
        return oppose;
    }

    /// <summary>Pose l'état <paramref name="etat"/> dans la file des éditions et le rend pour l'écran (ResultatGeste.Editions).</summary>
    internal static async Task<(int Id, EditionGeste Edition)> PoserEditionAsync(GesteEnCours geste, EditionsEtatsV2.Etat etat, string destinataire, CancellationToken ct)
    {
        var id = await EditionsEtatsV2.PoserAsync(geste, etat, ct);
        return (id, new EditionGeste(etat.Titre, destinataire, "", "à générer") { IdEdition = id });
    }

    internal static string? Couper(string? s, int n) => s is null ? null : s.Length <= n ? s : s[..n];

    internal static int[]? Ids(GesteEnCours geste) => EditionsEtatsV2.Entiers(geste.Demande.Ids);
}

/// <summary>« Gestion commerciale » (PROC_GCOM) : rejeter, annuler, commenter un encaissement, éditer son reçu (voir l'en-tête).</summary>
internal sealed class EcrivainGestionCommerciale : IEcrivainEcran
{
    public string Procedure => "PROC_GCOM";
    public string Ecran => "Gestion commerciale";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    internal const string Rejeter = "Rejeter le chèque", Annuler = "Annuler l'encaissement", Commenter = "Modifier le commentaire", Recu = "Éditer le reçu",
                          EtatAffaire = "Éditer l'état de l'affaire";
    internal const string ParamMotif = "Motif du rejet", ParamClient = "Client du rejet", ParamAdresse = "Adresse du client",
                          ParamLettre = "Éditer la lettre de rejet", ParamCommentaire = "Nouveau commentaire";

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        // Les gestes de l'arbre d'une affaire (GestesGestionCommerciale.cs) : chacun trie lui-même les lignes qu'il vise.
        switch (geste.Demande.Nom)
        {
            case GestesGestionCommerciale.Note: return await GestesGestionCommerciale.NoteAsync(geste, ct);
            case GestesGestionCommerciale.SupprimerTarif: return await GestesGestionCommerciale.SupprimerTarificationAsync(geste, ct);
            case GestesGestionCommerciale.Perte: return await GestesGestionCommerciale.PerteProfitAsync(geste, profit: false, ct);
            case GestesGestionCommerciale.Profit: return await GestesGestionCommerciale.PerteProfitAsync(geste, profit: true, ct);
            case GestesGestionCommerciale.Transferer: return await GestesGestionCommerciale.TransfererAsync(geste, ct);
            case RepriseEncaissementV2.Reprendre: return await RepriseEncaissementV2.ReprendreAsync(geste, ct);
            case GestesGestionCommerciale.AjouterEncaissement: return await GestesGestionCommerciale.AjouterEncaissementAsync(geste, solder: false, ct);
            case GestesGestionCommerciale.Solder: return await GestesGestionCommerciale.AjouterEncaissementAsync(geste, solder: true, ct);
            case GestesGestionCommerciale.ModifierEncaissement: return await GestesGestionCommerciale.ModifierAsync(geste, encaissementAussi: true, ct);
            case GestesGestionCommerciale.Ventiler: return await GestesGestionCommerciale.ModifierAsync(geste, encaissementAussi: false, ct);
            case GestesGestionCommerciale.Verifier: return GestesGestionCommerciale.VerifierAffaire(geste);
            case GestesGestionCommerciale.AvoirTotal: return await GestesGestionCommerciale.AvoirTotalAsync(geste, ct);
            case GestesGestionCommerciale.Refacturer: return await GestesGestionCommerciale.RefacturerAsync(geste, ct);
            case GestesGestionCommerciale.DeplacerVersAffaire: return await GestesGestionCommerciale.DeplacerDemandeAsync(geste, nouvelle: false, ct);
            case GestesGestionCommerciale.DeplacerVersNouvelle: return await GestesGestionCommerciale.DeplacerDemandeAsync(geste, nouvelle: true, ct);
            case GestesGestionCommerciale.AvoirPartiel: return await GestesGestionCommerciale.AvoirPartielAsync(geste, ct);
            case GestesGestionCommerciale.NouvelleFacture: return await GestesGestionCommerciale.NouvelleFactureAsync(geste, ct);
            case GestesGestionCommerciale.ModifierTarif: return await GestesGestionCommerciale.ModifierTarificationAsync(geste, ct);
            case GestesGestionCommerciale.Consulter: return await GestesGestionCommerciale.ConsulterAsync(geste, ct);
            case GestesGestionCommerciale.Document: return await GestesGestionCommerciale.VisualiserDocumentAsync(geste, ct);
            case GestesGestionCommerciale.Duplicata: return await GestesGestionCommerciale.DuplicataAsync(geste, ct);
            case Commenter: return await CommenterAsync(geste, ct);
            case EtatAffaire: return await EtatAffaireAsync(geste, ct);
        }
        if (geste.Demande.Ids.Length == 0) return IssueGeste.Refuser("Aucun encaissement n'est sélectionné dans la liste.");
        // Les gestes d'un encaissement : une autre ligne cochée de l'arbre est rendue en rouge.
        var (visees, horsType) = GestesGestionCommerciale.Trier(geste, ArbreGestionCommerciale.Noeud.Encaissement);
        if (visees.Count == 0)
            return IssueGeste.Refuser(horsType.Count == 1 ? horsType[0].Message : $"{horsType.Count} lignes refusées : rien n'est écrit.", horsType);
        int[] ids = [.. visees.Select(v => int.Parse(v.Cle, CultureInfo.InvariantCulture))];
        var issue = geste.Demande.Nom switch
        {
            Rejeter => await ContrePasserAsync(geste, ids, rejet: true, ct),
            Annuler => await ContrePasserAsync(geste, ids, rejet: false, ct),
            Recu => await RecuAsync(geste, ids, ct),
            var autre => IssueGeste.Refuser($"Geste « {autre} » inconnu de la gestion commerciale."),
        };
        return horsType.Count == 0 ? issue : issue switch
        {
            IssueGeste.Fait f => f with { Erreurs = [.. f.Erreurs, .. horsType] },
            IssueGeste.Refus r => r with { Erreurs = [.. r.Erreurs, .. horsType] },
            _ => issue,
        };
    }

    private static string Valeur(GesteEnCours geste, string libelle) => geste.Demande.Valeurs.GetValueOrDefault(libelle)?.Trim() ?? "";

    /// <summary>Rejeter (avec le rejet enregistré et sa lettre) ou annuler les encaissements cochés : tous les contrôles, puis les écritures.</summary>
    private static async Task<IssueGeste> ContrePasserAsync(GesteEnCours geste, int[] ids, bool rejet, CancellationToken ct)
    {
        var motif = Valeur(geste, ParamMotif);
        if (rejet)
        {
            if (motif.Length == 0) return IssueGeste.Refuser(new ChampEnErreur(ParamMotif, "Le motif du rejet n'a pas été renseigné."));
            if (motif.Length > 150) return IssueGeste.Refuser(new ChampEnErreur(ParamMotif, "Le motif du rejet : 150 caractères au plus."));
        }
        var droits = await EncaissementsExpresso.DroitsAsync(geste, ct);
        var clients = await EncaissementsExpresso.ClientsAnnulationAsync(geste, ct);
        var utilisateur = await DemandeClotureeV2.UtilisateurV2Async(geste, ct);
        var erreurs = new List<ChampEnErreur>();
        var aEcrire = new List<(EncaissementsExpresso.Encaissement E, List<EncaissementsExpresso.Ventilation> V, string Mode, int? Arrivee)>();
        foreach (var id in ids.Distinct())
        {
            var cle = id.ToString(CultureInfo.InvariantCulture);
            if (await EncaissementsExpresso.LireAsync(geste, id, ct) is not { } e)
            {
                erreurs.Add(IssueGeste.Ligne(cle, $"L'encaissement n° {id} n'existe plus dans la base du greffe : relisez la liste."));
                continue;
            }
            if (rejet && e.Montant < 0m)
            {
                erreurs.Add(IssueGeste.Ligne(cle, "Vous ne pouvez rejeter un encaissement de remboursement !"));
                continue;
            }
            var ventilations = await EncaissementsExpresso.VentilationsAsync(geste, id, ct);
            if (await EncaissementsExpresso.ControlerMiseAJourAsync(geste, e, ventilations, droits, ct) is { } refus)
            {
                erreurs.Add(IssueGeste.Ligne(cle, refus));
                continue;
            }
            if (clients.Attente is { } attente && ventilations.Any(v => v.Client == attente) && clients.Annulation is null)
            {
                erreurs.Add(IssueGeste.Ligne(cle, EncaissementsExpresso.SansClientAnnulation));
                continue;
            }
            aEcrire.Add((e, ventilations, await EncaissementsExpresso.ModeContrePassationAsync(geste, e, rejet, ct),
                await EncaissementsExpresso.ArriveeAsync(geste, e, ventilations, ct)));
        }
        if (aEcrire.Count == 0) return IssueGeste.Refuser(erreurs.Count == 1 ? erreurs[0].Message : $"{erreurs.Count} encaissements refusés : rien n'est écrit.", erreurs);

        var lettre = rejet && CriteresConsultation.OuiNon(Valeur(geste, ParamLettre)) == true;
        var traces = new List<TraceGeste>();
        var editions = new List<EditionGeste>();
        var faits = new List<string>();
        var ecrits = new List<string>();
        foreach (var (e, ventilations, mode, arrivee) in aEcrire)
        {
            int? idRejet = null;
            if (rejet)
            {
                var (client, adresse) = await DestinataireAsync(geste, ventilations, ct);
                client = Valeur(geste, ParamClient) is { Length: > 0 } c ? c : client;
                adresse = Valeur(geste, ParamAdresse) is { Length: > 0 } a ? a.Replace("\r\n", "|", StringComparison.Ordinal).Replace("\n", "|", StringComparison.Ordinal) : adresse;
                idRejet = await geste.InsererAsync("v2.ENCAISSEMENT_RECUS_REJETES", "ENCRR_ID_ENCRR", new Dictionary<string, object?>
                {
                    ["ENCRR_NUM_TITRE"] = EncaissementsExpresso.Couper(e.Titre, 32), ["ENCRR_DATE_CREATION"] = geste.Maintenant, ["ENCRR_DATE_ENCMT"] = e.Date,
                    ["ENCRR_MONTANT"] = e.Montant, ["ENCRR_RAISON_REJET"] = motif, ["ENCRR_DESIGNATION_BANQUE"] = EncaissementsExpresso.Couper(e.Banque, 100),
                    ["ENCRR_DESIGNATION_PAYEUR"] = EncaissementsExpresso.Couper(e.Payeur, 100), ["ENCRR_CLIENT"] = EncaissementsExpresso.Couper(client, 255),
                    ["ENCRR_CLIENT_ADRESSE"] = EncaissementsExpresso.Couper(adresse, 255),
                }, ct);
                traces.Add(new TraceGeste("encaissement", $"le rejet n° {idRejet} du chèque {e.Titre ?? e.Id.ToString(CultureInfo.InvariantCulture)}",
                    idRejet.Value.ToString(CultureInfo.InvariantCulture), "a cree", null, new { Encaissement = e.Id, e.Montant, Motif = motif, Client = client, Adresse = adresse }));
            }
            var oppose = await EncaissementsExpresso.ContrePasserAsync(geste, e, ventilations, mode, arrivee, utilisateur, clients, ct);
            traces.Add(new TraceGeste("encaissement", $"l'encaissement n° {oppose}", oppose.ToString(CultureInfo.InvariantCulture), "a cree", null,
                new { ContrePasse = e.Id, Montant = -e.Montant, Mode = mode, Ventilations = ventilations.Count, Geste = rejet ? "rejet" : "annulation" }));
            if (lettre && idRejet is { } r)
                editions.Add((await EncaissementsExpresso.PoserEditionAsync(geste, LettreRejet(r), "", ct)).Edition);
            ecrits.Add(e.Id.ToString(CultureInfo.InvariantCulture));
            faits.Add($"{LecteurGestionCommerciale.NomEncaissement(e.ModeLibelle, e.Titre ?? "", e.Montant)} " +
                      $"{(rejet ? "rejeté" : "annulé")} : encaissement n° {oppose} de {CriteresConsultation.Euros(-e.Montant)} ({mode})" +
                      (idRejet is { } n ? $", rejet n° {n}" : ""));
        }
        var message = string.Join(" ; ", faits) + "." + (editions.Count > 0 ? " La lettre de rejet est dans la file des éditions." : "")
                      + (erreurs.Count > 0 ? $" {erreurs.Count} encaissement{(erreurs.Count > 1 ? "s" : "")} refusé{(erreurs.Count > 1 ? "s" : "")}, en rouge." : "");
        return new IssueGeste.Fait(message, [.. traces], [.. ecrits]) { Editions = [.. editions], Erreurs = [.. erreurs] };
    }

    /// <summary>Le client de la PREMIÈRE ventilation, « prénom nom », et son adresse « ligne suite|code postal ville » (FrmGestionGene.frm:4972-4976 ;
    /// ColClientAdresse(1) : la première adresse du client, celle par défaut d'abord).</summary>
    private static async Task<(string? Client, string? Adresse)> DestinataireAsync(GesteEnCours geste, IReadOnlyList<EncaissementsExpresso.Ventilation> ventilations,
        CancellationToken ct)
    {
        if (ventilations.FirstOrDefault()?.Client is not { } client) return (null, null);
        await using var r = await geste.LireAsync("""
            SELECT TOP (1) c.Nom, c.Prenom, ca.LigneAdresse, ca.SuiteAdresse, ca.CodePostal, ca.Localite
            FROM fac.ClientNomme AS c LEFT JOIN fac.AdresseDeClient AS ca ON ca.IdClient = c.Id
            WHERE c.Id = @c ORDER BY ca.ParDefaut DESC, ca.Id
            """, ct, new SqlParameter("@c", client));
        if (!await r.ReadAsync(ct)) return (null, null);
        string J(params string[] m) => string.Join(" ", m.Where(x => x.Length > 0)).Trim();
        var nom = J(FormeLigne.Texte(r, "Prenom"), FormeLigne.Texte(r, "Nom"));
        var adresse = J(FormeLigne.Texte(r, "LigneAdresse"), FormeLigne.Texte(r, "SuiteAdresse")) + "|" + J(FormeLigne.Texte(r, "CodePostal"), FormeLigne.Texte(r, "Localite"));
        return (nom.Length > 0 ? nom : null, adresse == "|" ? null : adresse);
    }

    /// <summary>La lettre de rejet (EditerLettreRejet, ModGeneral.bas:2350-2373) : Expresso_Rejet.rpt sur le rejet <paramref name="idRejet"/>.</summary>
    internal static EditionsEtatsV2.Etat LettreRejet(int idRejet) => new("ENCREJET", "Lettre de rejet", "Expresso_Rejet.rpt",
        "SELECT ENCRR_NUM_TITRE, ENCRR_DATE_CREATION, ENCRR_DATE_ENCMT, ENCRR_MONTANT, ENCRR_RAISON_REJET, ENCRR_DESIGNATION_BANQUE, ENCRR_DESIGNATION_PAYEUR, " +
        $"ENCRR_CLIENT, ENCRR_CLIENT_ADRESSE FROM ENCAISSEMENT_RECUS_REJETES WHERE ENCRR_ID_ENCRR = {idRejet.ToString(CultureInfo.InvariantCulture)}", 1, 0m);

    /// <summary>Le commentaire d'un encaissement (MnuModifCommEncmt_Click FrmGestionGene.frm:4416-4451) ou d'une facture / d'un avoir
    /// (MnuModCommFact_Click :4453-4485, GestesGestionCommerciale.CommenterFacturesAsync) : les deux menus de RIG v2, un geste dans la V3.</summary>
    private static async Task<IssueGeste> CommenterAsync(GesteEnCours geste, CancellationToken ct)
    {
        var commentaire = Valeur(geste, ParamCommentaire);
        if (commentaire.Length > 199) return IssueGeste.Refuser(new ChampEnErreur(ParamCommentaire, "Le commentaire : 199 caractères au plus."));
        var (visees, erreurs) = GestesGestionCommerciale.Trier(geste, ArbreGestionCommerciale.Noeud.Encaissement, ArbreGestionCommerciale.Noeud.Facture,
            ArbreGestionCommerciale.Noeud.Avoir);
        if (visees.Count == 0) return IssueGeste.Refuser(erreurs.Count == 0 ? "Aucun encaissement n'est sélectionné dans la liste." : erreurs[0].Message, erreurs);
        var traces = new List<TraceGeste>();
        var ecrits = new List<string>();
        var lus = new List<EncaissementsExpresso.Encaissement>();
        foreach (var (idLigne, cle, _) in visees.Where(v => v.Type == ArbreGestionCommerciale.Noeud.Encaissement))
        {
            var id = int.Parse(cle, CultureInfo.InvariantCulture);
            if (await EncaissementsExpresso.LireAsync(geste, id, ct) is { } e) lus.Add(e);
            else erreurs.Add(IssueGeste.Ligne(idLigne, $"L'encaissement n° {id} n'existe plus dans la base du greffe : relisez la liste."));
        }
        var (tracesFactures, faitsFactures, ecritsFactures) = await GestesGestionCommerciale.CommenterFacturesAsync(geste,
            [.. visees.Where(v => v.Type != ArbreGestionCommerciale.Noeud.Encaissement).Select(v => (v.Id, v.Cle))], commentaire, erreurs, ct);
        // Inchangé : RIG v2 n'écrit rien (FrmGestionGene.frm:4434).
        var changes = lus.Where(e => (e.Commentaire ?? "") != commentaire).ToList();
        if (changes.Count == 0 && faitsFactures.Count == 0)
            return IssueGeste.Refuser(erreurs.Count > 0 && lus.Count == 0 ? erreurs[0].Message : "Le commentaire est déjà celui-là : rien n'est modifié.", erreurs);
        foreach (var e in changes)
        {
            await geste.EcrireAsync("UPDATE v2.ENCAISSEMENT SET ENCMT_COMMENTAIRE = @c WHERE ENCMT_ID_ENCMT = @id", ct,
                new SqlParameter("@c", commentaire.Length == 0 ? DBNull.Value : commentaire), new SqlParameter("@id", e.Id));
            var cle = e.Id.ToString(CultureInfo.InvariantCulture);
            ecrits.Add(cle);
            traces.Add(new TraceGeste("encaissement", $"l'encaissement n° {e.Id}", cle, "a modifie", new { Commentaire = e.Commentaire },
                new { Commentaire = commentaire.Length == 0 ? null : commentaire }));
        }
        await SignatureNf525V2.EncaissementsModifiesAsync(geste, [.. changes.Select(e => e.Id)], ct);
        var message = changes.Count switch
        {
            0 => "",
            1 => $"Commentaire de l'encaissement n° {changes[0].Id} modifié.",
            var n => $"Commentaire de {n} encaissements modifié.",
        };
        if (faitsFactures.Count > 0) message = (message.Length > 0 ? message + " " : "") + string.Join(" ; ", faitsFactures) + ".";
        return new IssueGeste.Fait(message, [.. traces, .. tracesFactures], [.. ecrits, .. ecritsFactures]) { Erreurs = [.. erreurs] };
    }

    /// <summary>Le reçu de provision (EditerRecu, FrmGestionGene.frm:4325-4408) : Expresso_RECU_PROV.rpt pour chaque encaissement coché, au client de
    /// sa première ventilation (« Client introuvable » sinon).</summary>
    private static async Task<IssueGeste> RecuAsync(GesteEnCours geste, int[] ids, CancellationToken ct)
    {
        var erreurs = new List<ChampEnErreur>();
        var aPoser = new List<(EncaissementsExpresso.Encaissement E, string Client)>();
        foreach (var id in ids.Distinct())
        {
            var cle = id.ToString(CultureInfo.InvariantCulture);
            if (await EncaissementsExpresso.LireAsync(geste, id, ct) is not { } e) { erreurs.Add(IssueGeste.Ligne(cle, "L'encaissement choisi n'a pas pu être trouvé.")); continue; }
            string? client = null;
            await using (var r = await geste.LireAsync("""
                SELECT TOP (1) LTRIM(RTRIM(CONCAT(c.Civilite, ' ', c.Nom, ' ', c.Prenom))) FROM v2.VENTILATION AS v INNER JOIN fac.ClientNomme AS c ON c.Id = v.VENTI_ID_CLIEN
                WHERE v.VENTI_ID_ENCMT = @id ORDER BY v.VENTI_ID_VENTI
                """, ct, new SqlParameter("@id", id)))
                if (await r.ReadAsync(ct)) client = r.IsDBNull(0) ? "" : r.GetString(0);
            if (client is null) { erreurs.Add(IssueGeste.Ligne(cle, "Le client lié à cet encaissement n'a pas pu être trouvé.")); continue; }
            aPoser.Add((e, client));
        }
        if (aPoser.Count == 0) return IssueGeste.Refuser(erreurs[0].Message, erreurs);
        var traces = new List<TraceGeste>();
        var editions = new List<EditionGeste>();
        foreach (var (e, client) in aPoser)
        {
            var id = e.Id.ToString(CultureInfo.InvariantCulture);
            var etat = new EditionsEtatsV2.Etat("GESTCOMM", "Reçu de provision", "Expresso_RECU_PROV.rpt",
                "SELECT ENCMT_NUMERO_TITRE, ENCMT_DESIGNATION_PAYEUR, ENCMT_MONTANT, R_MODEPAIEME_LIBELLE_ECRAN, ENCMT_DESIGNATION_BANQUE FROM ENCAISSEMENT " +
                $"INNER JOIN MODE_PAIEMENT ON ENCMT_MODE_PAIEMENT = R_MODEPAIEME_VALEUR WHERE ENCMT_ID_ENCMT = {id}", 1, e.Montant);
            var (idEdition, edition) = await EncaissementsExpresso.PoserEditionAsync(geste, etat, client, ct);
            editions.Add(edition);
            // La trace NF525 de la réédition (TracerJET "156", « reedition recu de provision », FrmGestionGene.frm:4399) : un événement par reçu.
            var jet = await SignatureNf525V2.TracerJetAsync(geste, "156", "reedition recu de provision", ct);
            traces.Add(new TraceGeste("demande", $"le reçu de l'encaissement n° {id}", idEdition.ToString(CultureInfo.InvariantCulture), "a cree", null,
                new { Etat = "Expresso_RECU_PROV.rpt", Encaissement = e.Id, Client = client, Jet156 = jet }));
        }
        return new IssueGeste.Fait($"{aPoser.Count} reçu{(aPoser.Count > 1 ? "s" : "")} de provision dans la file des éditions.", [.. traces],
            [.. aPoser.Select(a => a.E.Id.ToString(CultureInfo.InvariantCulture))]) { Editions = [.. editions], Erreurs = [.. erreurs] };
    }

    /// <summary>
    /// « Editer un état de cette affaire » (MnuEtatAffaire_Click, FrmGestionGene.frm:4261-4298) sur les affaires ventilées des encaissements
    /// cochés : un état par affaire (EtatAffaireExpresso, LecteurEtatAffaire.cs), posé dans la file des éditions ; les clients de
    /// ClientsGestionCommercialeAsync (un seul : son état ; plusieurs : tous, la case « Tous » de frmEtatAffaire cochée d'office). Une affaire
    /// déjà éditée par un autre encaissement coché ne l'est pas deux fois. Un encaissement sans affaire, ou dont les affaires n'ont aucun
    /// client ni aucune ligne (RIG v2 : « If intNbClts = 0 Then Exit Sub », :4278), est refusé en rouge ; les autres sont édités.
    /// </summary>
    /// <summary>L'état de chaque affaire cochée (le nœud AFFR, le seul où RIG v2 offre MnuEtatAffaire, FrmGestionGene.frm:5570), ou ventilée par un
    /// encaissement coché (la liste de la V3 s'ouvre sur les encaissements du jour, sans leur affaire).</summary>
    private static async Task<IssueGeste> EtatAffaireAsync(GesteEnCours geste, CancellationToken ct)
    {
        var (visees, erreurs) = GestesGestionCommerciale.Trier(geste, ArbreGestionCommerciale.Noeud.Encaissement, ArbreGestionCommerciale.Noeud.Affaire);
        if (visees.Count == 0) return IssueGeste.Refuser(erreurs.Count == 0 ? "Aucun encaissement n'est sélectionné dans la liste." : erreurs[0].Message, erreurs);
        var traces = new List<TraceGeste>();
        var editions = new List<EditionGeste>();
        var faits = new List<string>();
        var editees = new HashSet<int>();
        foreach (var (cle, idObjet, type) in visees)
        {
            List<int> affaires;
            if (type == ArbreGestionCommerciale.Noeud.Affaire) affaires = [int.Parse(idObjet, CultureInfo.InvariantCulture)];
            else
            {
                var id = int.Parse(idObjet, CultureInfo.InvariantCulture);
                if (await EncaissementsExpresso.LireAsync(geste, id, ct) is null) { erreurs.Add(IssueGeste.Ligne(cle, "L'encaissement choisi n'a pas pu être trouvé.")); continue; }
                affaires = (await EncaissementsExpresso.VentilationsAsync(geste, id, ct)).Select(v => v.Affaire).OfType<int>().Distinct().ToList();
                if (affaires.Count == 0) { erreurs.Add(IssueGeste.Ligne(cle, "Cet encaissement n'est ventilé sur aucune affaire : aucun état d'affaire à éditer.")); continue; }
            }
            var posees = 0;
            foreach (var affaire in affaires)
            {
                if (editees.Contains(affaire)) { posees++; continue; }
                var clients = await EtatAffaireExpresso.ClientsGestionCommercialeAsync(geste.Base, geste.Transaction, affaire, ct);
                if (clients.Count == 0) continue;
                var etat = await EtatAffaireExpresso.CalculerAsync(geste.Base, geste.Transaction, affaire, clients, ct);
                if (etat.Lignes.Count == 0) continue;
                var (idEdition, edition) = await EtatAffaireExpresso.PoserAsync(geste, etat, etat.Lignes, ct);
                editees.Add(affaire);
                posees++;
                editions.Add(edition);
                traces.Add(new TraceGeste("demande", $"l'édition « {etat.Titre} »", idEdition.ToString(CultureInfo.InvariantCulture), "a cree", null,
                    new { Etat = etat.NomRpt, Affaire = affaire, Clients = clients.Count, Lignes = etat.Lignes.Count }));
            }
            if (posees == 0) erreurs.Add(IssueGeste.Ligne(cle, $"{EditionsEtatsV2.AucunElement} : les affaires de cet encaissement n'ont aucun client à éditer."));
            else faits.Add(cle);
        }
        if (faits.Count == 0) return IssueGeste.Refuser(erreurs[0].Message, erreurs);
        var n = editees.Count;
        return new IssueGeste.Fait($"{n} état{(n > 1 ? "s" : "")} d'affaire ({string.Join(", ", editees.Order())}) dans la file des éditions.", [.. traces], [.. faits])
            { Editions = [.. editions], Erreurs = [.. erreurs] };
    }
}

/// <summary>« Chèques rejetés » (PROC_REJET) : ajouter, modifier, supprimer un rejet, éditer sa lettre (voir l'en-tête).</summary>
internal sealed class EcrivainChequesRejetes : IEcrivainEcran
{
    public string Procedure => "PROC_REJET";
    public string Ecran => "Chèques rejetés";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Ajouter, TypeGeste.Modifier, TypeGeste.Supprimer, TypeGeste.Agir];

    internal const string EditerLettre = "Éditer la lettre de rejet";

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        string? V(string colonne) => geste.Demande.Valeurs.TryGetValue(colonne, out var v) ? v.Trim() : null;
        switch (geste.Demande.Type)
        {
            case TypeGeste.Ajouter:
            {
                var erreurs = new List<ChampEnErreur>();
                var titre = V(LecteurChequesRejetes.ColTitre) ?? "";
                if (titre.Length == 0) erreurs.Add(new ChampEnErreur(LecteurChequesRejetes.ColTitre, "Aucun numéro de titre n'a été saisie."));
                else if (!titre.All(char.IsAsciiDigit)) erreurs.Add(new ChampEnErreur(LecteurChequesRejetes.ColTitre, "Le numéro de titre ne se saisit qu'en chiffres."));
                else if (titre.Length > 32) erreurs.Add(new ChampEnErreur(LecteurChequesRejetes.ColTitre, "Le numéro de titre : 32 chiffres au plus."));
                var dateSaisie = V(LecteurChequesRejetes.ColDate);
                var date = CriteresConsultation.Date(dateSaisie);
                if (date is null) erreurs.Add(new ChampEnErreur(LecteurChequesRejetes.ColDate, "La date de l'encaissement est obligatoire (jj/mm/aaaa)."));
                else if (date.Value > geste.Maintenant) erreurs.Add(new ChampEnErreur(LecteurChequesRejetes.ColDate, "La date saisie est supérieure à la date du jour."));
                var montantSaisi = V(LecteurChequesRejetes.ColMontant) ?? "";
                var montant = CriteresConsultation.Montant(montantSaisi);
                if (montantSaisi.Length == 0) erreurs.Add(new ChampEnErreur(LecteurChequesRejetes.ColMontant, "Aucun montant n'a été saisie."));
                else if (montant is null || montant < 0m) erreurs.Add(new ChampEnErreur(LecteurChequesRejetes.ColMontant, "Le montant est un nombre positif (« 120,50 »)."));
                ControlerRejet(V(LecteurChequesRejetes.ColMotif), V(LecteurChequesRejetes.ColClient), V(LecteurChequesRejetes.ColAdresse), erreurs, ajout: true);
                if (erreurs.Count > 0) return IssueGeste.Refuser([.. erreurs]);
                var id = await geste.InsererAsync("v2.ENCAISSEMENT_RECUS_REJETES", "ENCRR_ID_ENCRR", new Dictionary<string, object?>
                {
                    ["ENCRR_NUM_TITRE"] = titre, ["ENCRR_DATE_CREATION"] = geste.Maintenant, ["ENCRR_DATE_ENCMT"] = date!.Value, ["ENCRR_MONTANT"] = decimal.Round(montant!.Value, 2),
                    ["ENCRR_RAISON_REJET"] = V(LecteurChequesRejetes.ColMotif), ["ENCRR_DESIGNATION_BANQUE"] = Vide(V(LecteurChequesRejetes.ColBanque), 100),
                    ["ENCRR_DESIGNATION_PAYEUR"] = Vide(V(LecteurChequesRejetes.ColPayeur), 100), ["ENCRR_CLIENT"] = Vide(V(LecteurChequesRejetes.ColClient), 255),
                    ["ENCRR_CLIENT_ADRESSE"] = Vide(V(LecteurChequesRejetes.ColAdresse), 255),
                }, ct);
                var cle = id.ToString(CultureInfo.InvariantCulture);
                return IssueGeste.Ecrit($"Chèque {titre} rejeté enregistré (rejet n° {id}).", [cle],
                    new TraceGeste("encaissement", $"le rejet n° {id} du chèque {titre}", cle, "a cree", null,
                        new { Titre = titre, Date = date, Montant = montant, Motif = V(LecteurChequesRejetes.ColMotif) }));
            }
            case TypeGeste.Modifier:
            {
                if (await LireAsync(geste, ct) is not { } avant) return IssueGeste.Refuser("Ce rejet n'existe plus dans la base du greffe : relisez la liste.");
                var erreurs = new List<ChampEnErreur>();
                // Les zones grisées de frmEncmt_Rejet en modification (Form_Activate :364-377) : numéro, date, montant, payeur, banque.
                foreach (var (colonne, valeur) in new[] { (LecteurChequesRejetes.ColTitre, avant.Titre), (LecteurChequesRejetes.ColPayeur, avant.Payeur),
                             (LecteurChequesRejetes.ColBanque, avant.Banque) })
                    if (V(colonne) is { } saisi && saisi != valeur) erreurs.Add(new ChampEnErreur(colonne, $"« {colonne} » ne se modifie pas après l'enregistrement du rejet."));
                if (V(LecteurChequesRejetes.ColDate) is { } d && CriteresConsultation.Date(d) != avant.Date.Date)
                    erreurs.Add(new ChampEnErreur(LecteurChequesRejetes.ColDate, "« Date de l'encaissement » ne se modifie pas après l'enregistrement du rejet."));
                if (V(LecteurChequesRejetes.ColMontant) is { } m && CriteresConsultation.Montant(m) != avant.Montant)
                    erreurs.Add(new ChampEnErreur(LecteurChequesRejetes.ColMontant, "« Montant » ne se modifie pas après l'enregistrement du rejet."));
                var motif = V(LecteurChequesRejetes.ColMotif) ?? avant.Motif;
                var client = V(LecteurChequesRejetes.ColClient) ?? avant.Client;
                var adresse = V(LecteurChequesRejetes.ColAdresse) ?? avant.Adresse;
                ControlerRejet(motif, client, adresse, erreurs, ajout: false);
                if (erreurs.Count > 0) return IssueGeste.Refuser([.. erreurs]);
                if (motif == avant.Motif && client == avant.Client && adresse == avant.Adresse)
                    return IssueGeste.Refuser("Rien n'a changé : le motif, le client et l'adresse sont déjà ceux-là.");
                await geste.EcrireAsync("""
                    UPDATE v2.ENCAISSEMENT_RECUS_REJETES SET ENCRR_RAISON_REJET = @motif, ENCRR_CLIENT = @client, ENCRR_CLIENT_ADRESSE = @adresse
                    WHERE ENCRR_ID_ENCRR = @id
                    """, ct, new SqlParameter("@motif", (object?)Vide(motif, 150) ?? DBNull.Value), new SqlParameter("@client", (object?)Vide(client, 255) ?? DBNull.Value),
                    new SqlParameter("@adresse", (object?)Vide(adresse, 255) ?? DBNull.Value), new SqlParameter("@id", avant.Id));
                var cle = avant.Id.ToString(CultureInfo.InvariantCulture);
                return IssueGeste.Ecrit($"Rejet du chèque {avant.Titre} modifié.", [cle],
                    new TraceGeste("encaissement", $"le rejet n° {avant.Id} du chèque {avant.Titre}", cle, "a modifie",
                        new { avant.Motif, avant.Client, avant.Adresse }, new { Motif = motif, Client = client, Adresse = adresse }));
            }
            case TypeGeste.Supprimer:
            {
                if (await LireAsync(geste, ct) is not { } avant) return IssueGeste.Refuser("Ce rejet n'existe plus dans la base du greffe : relisez la liste.");
                await geste.EcrireAsync("DELETE FROM v2.ENCAISSEMENT_RECUS_REJETES WHERE ENCRR_ID_ENCRR = @id", ct, new SqlParameter("@id", avant.Id));
                var cle = avant.Id.ToString(CultureInfo.InvariantCulture);
                return IssueGeste.Ecrit($"Rejet du chèque {avant.Titre} supprimé.", [cle],
                    new TraceGeste("encaissement", $"le rejet n° {avant.Id} du chèque {avant.Titre}", cle, "a supprime",
                        new { avant.Titre, avant.Date, avant.Montant, avant.Motif, avant.Client }, null));
            }
            case TypeGeste.Agir when geste.Demande.Nom == EditerLettre:
            {
                if (EncaissementsExpresso.Ids(geste) is not { Length: > 0 } ids) return IssueGeste.Refuser("Aucun rejet n'est sélectionné dans la liste.");
                var traces = new List<TraceGeste>();
                var editions = new List<EditionGeste>();
                foreach (var id in ids.Distinct())
                {
                    string? client;
                    await using (var r = await geste.LireAsync("SELECT ENCRR_CLIENT FROM v2.ENCAISSEMENT_RECUS_REJETES WHERE ENCRR_ID_ENCRR = @id", ct, new SqlParameter("@id", id)))
                    {
                        if (!await r.ReadAsync(ct)) return IssueGeste.Refuser(IssueGeste.Ligne(id.ToString(CultureInfo.InvariantCulture), "Ce rejet n'existe plus dans la base du greffe."));
                        client = r.IsDBNull(0) ? "" : r.GetString(0);
                    }
                    var (idEdition, edition) = await EncaissementsExpresso.PoserEditionAsync(geste, EcrivainGestionCommerciale.LettreRejet(id), client, ct);
                    editions.Add(edition);
                    traces.Add(new TraceGeste("demande", $"la lettre de rejet n° {id}", idEdition.ToString(CultureInfo.InvariantCulture), "a cree", null,
                        new { Etat = "Expresso_Rejet.rpt", Rejet = id, Client = client }));
                }
                return new IssueGeste.Fait($"{editions.Count} lettre{(editions.Count > 1 ? "s" : "")} de rejet dans la file des éditions.", [.. traces],
                    [.. ids.Distinct().Select(i => i.ToString(CultureInfo.InvariantCulture))]) { Editions = [.. editions] };
            }
            default:
                return IssueGeste.Refuser($"Geste « {geste.Demande.Nom} » inconnu des chèques rejetés.");
        }
    }

    /// <summary>Le motif obligatoire (frmEncmt_Rejet.frm:289-294) et les longueurs des colonnes de RIG_DEV (150, 255, 255).</summary>
    private static void ControlerRejet(string? motif, string? client, string? adresse, List<ChampEnErreur> erreurs, bool ajout)
    {
        if (string.IsNullOrWhiteSpace(motif)) erreurs.Add(new ChampEnErreur(LecteurChequesRejetes.ColMotif, "Le motif du rejet n'a pas été renseigné."));
        else if (motif.Length > 150) erreurs.Add(new ChampEnErreur(LecteurChequesRejetes.ColMotif, "Le motif du rejet : 150 caractères au plus."));
        if (client is { Length: > 255 }) erreurs.Add(new ChampEnErreur(LecteurChequesRejetes.ColClient, "Le client : 255 caractères au plus."));
        if (adresse is { Length: > 255 }) erreurs.Add(new ChampEnErreur(LecteurChequesRejetes.ColAdresse, "L'adresse du client : 255 caractères au plus."));
        _ = ajout;
    }

    private static string? Vide(string? s, int n) => string.IsNullOrWhiteSpace(s) ? null : EncaissementsExpresso.Couper(s.Trim(), n);

    private sealed record Rejet(int Id, string Titre, DateTime Date, decimal Montant, string? Motif, string? Payeur, string? Banque, string? Client, string? Adresse);

    private static async Task<Rejet?> LireAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (geste.Demande.Ids.Length != 1 || !int.TryParse(geste.Demande.Ids[0], NumberStyles.None, CultureInfo.InvariantCulture, out var id)) return null;
        await using var r = await geste.LireAsync("""
            SELECT ENCRR_ID_ENCRR, ENCRR_NUM_TITRE, ENCRR_DATE_ENCMT, ENCRR_MONTANT, ENCRR_RAISON_REJET, ENCRR_DESIGNATION_PAYEUR, ENCRR_DESIGNATION_BANQUE,
                   ENCRR_CLIENT, ENCRR_CLIENT_ADRESSE
            FROM v2.ENCAISSEMENT_RECUS_REJETES WITH (UPDLOCK, HOLDLOCK) WHERE ENCRR_ID_ENCRR = @id
            """, ct, new SqlParameter("@id", id));
        if (!await r.ReadAsync(ct)) return null;
        string? T(string c) => r.IsDBNull(r.GetOrdinal(c)) ? null : r.GetString(r.GetOrdinal(c));
        return new Rejet(id, T("ENCRR_NUM_TITRE") ?? "", r.GetDateTime(2), CriteresConsultation.Decimal(r, "ENCRR_MONTANT") ?? 0m, T("ENCRR_RAISON_REJET"),
            T("ENCRR_DESIGNATION_PAYEUR"), T("ENCRR_DESIGNATION_BANQUE"), T("ENCRR_CLIENT"), T("ENCRR_CLIENT_ADRESSE"));
    }
}

/// <summary>« Libérer une affaire » (PROC_LIBAFFAIRE) : libérer les affaires cochées (FrmLibereAffaire.frm, cmdValider_Click :149-179).</summary>
internal sealed class EcrivainAffairesVerrouillees : IEcrivainEcran
{
    public string Procedure => "PROC_LIBAFFAIRE";
    public string Ecran => "Libérer une affaire";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (geste.Demande.Ids.Length == 0) return IssueGeste.Refuser("Aucune affaire n'est sélectionnée dans la liste.");
        if (EncaissementsExpresso.Ids(geste) is not { } ids) return IssueGeste.Refuser("Une affaire cochée ne se lit pas : relisez la liste.");
        var erreurs = new List<ChampEnErreur>();
        var liberer = new List<(int Id, string Qui)>();
        foreach (var id in ids.Distinct())
        {
            await using var r = await geste.LireAsync("""
                SELECT a.IdCompteEnCours, c.Civilite, c.Prenom, c.Nom FROM rcs.Affaire AS a WITH (UPDLOCK, HOLDLOCK)
                LEFT JOIN soc.Compte AS c ON c.Id = a.IdCompteEnCours WHERE a.Id = @id
                """, ct, new SqlParameter("@id", id));
            var cle = id.ToString(CultureInfo.InvariantCulture);
            if (!await r.ReadAsync(ct)) { erreurs.Add(IssueGeste.Ligne(cle, $"L'affaire n° {id} n'existe plus dans la base du greffe.")); continue; }
            if (r.IsDBNull(0)) { erreurs.Add(IssueGeste.Ligne(cle, $"L'affaire n° {id} est déjà libre : relisez la liste.")); continue; }
            var qui = string.Join(" ", new[] { FormeLigne.Texte(r, "Civilite"), FormeLigne.Texte(r, "Prenom"), FormeLigne.Texte(r, "Nom") }.Where(m => m.Length > 0));
            liberer.Add((id, qui.Length > 0 ? qui : $"l'utilisateur n° {r.GetValue(0)}"));
        }
        if (liberer.Count == 0) return IssueGeste.Refuser(erreurs[0].Message, erreurs);
        foreach (var (id, _) in liberer)
            await geste.EcrireAsync("UPDATE rcs.Affaire SET IdCompteEnCours = NULL WHERE Id = @id", ct, new SqlParameter("@id", id));
        var message = liberer.Count == 1 ? $"Affaire n° {liberer[0].Id} libérée (elle était tenue par {liberer[0].Qui})."
                                         : $"{liberer.Count} affaires libérées : n° {string.Join(", ", liberer.Select(l => l.Id))}.";
        return new IssueGeste.Fait(message, [.. liberer.Select(l => new TraceGeste("affaire", $"l'affaire n° {l.Id}", l.Id.ToString(CultureInfo.InvariantCulture),
            "a modifie", new { Verrou = l.Qui }, new { Verrou = (string?)null }))], [.. liberer.Select(l => l.Id.ToString(CultureInfo.InvariantCulture))])
            { Erreurs = [.. erreurs] };
    }
}

/// <summary>
/// « Recherche d'encaissements » (PROC_RECHENC) : exporter les lignes cochées vers Excel, corriger un encaissement en anomalie. Lignes :
/// LecteurEncaissements.cs (Id = l'encaissement ; une ligne par ventilation). Lot 22 du plan-0b5d53ce, 09/12/2026.
///
/// SOURCE (VB6 Expresso, D:\RigApplication\Source\VB6\Exe\Rig\RIG_Factu_Expresso) : le menu ENCAISSRECH (frmLeft.frm:982-985) et le bouton
/// de la gestion commerciale (FrmGestionGene.frm:1039-1052) ouvrent frmEncaissRecherche.frm ; RIG v2 .NET l'a porté en PROC_RECHENC (la
/// recherche : LecteurEncaissements.cs).
///   - « Exporter vers Excel » (cmdImprimer_Click :13-115) : un classeur « Recherche d'encaissements », une ligne par ventilation, les 17
///     colonnes de RIG v2 (Date … Ventilation), la somme des montants et des ventilations au pied. Sans ligne : RIG v2 ne fait rien (:21) --
///     la V3 le dit. Le classeur est rendu au poste (ResultatGeste.Fichier), sans écriture en base, comme RIG v2 ; le geste est au journal.
///   - « Corriger l'anomalie » (lvwEncaissements_DblClick :614-672) : un encaissement SANS ventilation ne se supprime pas sous la
///     certification NF525 (:620-624, au mot près : la V3 est certifiée, EncaissementsExpresso en tête) ; une ventilation À 0 se corrige au
///     montant de l'encaissement s'il n'a qu'UNE ventilation (UPDATE VENTILATION SET VENTI_MONTANT, :636-649), sinon « Cet encaissement a
///     plusieurs ventilations. La correction automatique est impossible. » (:650-652). Un encaissement sans anomalie est refusé (RIG v2
///     ouvre alors la gestion commerciale sur son affaire, :655-668 : la V3 a l'écran « Gestion commerciale » au menu).
/// RIG v2 2026.6.6 (lot 24, 31/12/2026) : l'export gagne la colonne « Instance » (les numéros de rôle de l'affaire de la ventilation), des
/// montants en nombres et la ligne « Total général » ; la suppression d'un encaissement rattaché à un reversement INPI, qu'il refuse
/// désormais, est sans objet ici : aucune suppression, certification NF525 active (ci-dessus).
/// NON REPRIS (nommé) : « Mise à jour des encaissements externes » (MAJEncaissExterne_Click :343-466), l'outil d'administration qui recopie
/// la source et l'identifiant des paiements internet, RPVA, IPDEMAT et INPI depuis leur commentaire (ENCMT_EXT_*) -- un rattrapage de
/// données de RIG v2, pas un geste d'agent du greffe.
/// TRACE : « Corriger » : famille « encaissement », la ventilation, « a modifie » ; l'export : « a ouvert ».
/// </summary>
internal sealed class EcrivainRechercheEncaissements : IEcrivainEcran
{
    public string Procedure => "PROC_RECHENC";
    public string Ecran => "Recherche d'encaissements";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    internal const string Exporter = "Exporter vers Excel", Corriger = "Corriger l'anomalie";
    internal const string SansVentilationNf525 = "Cet encaissement est en anomalie : il n'y a aucune ventilation associée. Certification NF525 active : la suppression d'un encaissement est interdite.";
    internal const string Multiples = "Cet encaissement a plusieurs ventilations. La correction automatique est impossible.";
    internal const string SansAnomalie = "Cet encaissement n'est pas en anomalie (ses ventilations ne sont pas à 0) : rien n'est corrigé.";

    internal static readonly string[] Entetes =
        ["Date", "Titre", "Mode", "Banque", "Payeur", "N° remis", "Commentaire", "Source", "ID externe", "Date externe", "Utilisateur", "Abrégé",
         "Client", "T.P.", "Affaire", "Montant", "Ventilé", "Date comptabilisation", "Id encaissement", "Id ventilation", "Instance"];

    /// <summary>La derniere ligne de l'export (OPE_RESULTAT.GetExportTotalRow, RIG v2 2026.6.6).</summary>
    internal const string TotalGeneral = "Total général";
    private static readonly int ColMontant = Array.IndexOf(Entetes, "Montant"), ColVentile = Array.IndexOf(Entetes, "Ventilé"),
                                ColId = Array.IndexOf(Entetes, "Id encaissement");

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (geste.Demande.Nom is not (Exporter or Corriger))
            return IssueGeste.Refuser($"Geste « {geste.Demande.Nom} » inconnu de la recherche d'encaissements : « {Exporter} » ou « {Corriger} ».");
        if (geste.Demande.Ids.Length == 0) return IssueGeste.Refuser("Aucun encaissement n'est coché dans la liste.");
        if (EncaissementsExpresso.Ids(geste) is not { } ids) return IssueGeste.Refuser("Un encaissement coché ne se lit pas : relisez la liste.");
        return geste.Demande.Nom == Exporter ? await ExporterAsync(geste, ids.Distinct().ToArray(), ct) : await CorrigerAsync(geste, ids.Distinct().ToArray(), ct);
    }

    private static async Task<IssueGeste> ExporterAsync(GesteEnCours geste, int[] ids, CancellationToken ct)
    {
        var lignes = new List<object?[]>();
        // Des entiers relus ci-dessus : la liste IN ne porte aucun texte saisi. L'ordre de la recherche (LecteurEncaissements.Requete).
        await using (var r = await geste.LireAsync($"""
            SELECT e.ENCMT_DATE_ENCAISSEMENT, e.ENCMT_NUMERO_TITRE, e.ENCMT_MODE_PAIEMENT, e.ENCMT_DESIGNATION_BANQUE, e.ENCMT_DESIGNATION_PAYEUR,
                   e.ENCMT_REMIS, e.ENCMT_COMMENTAIRE, e.ENCMT_EXT_SOURCE, e.ENCMT_EXT_ID, e.ENCMT_EXT_DATE, u.CompteWindows, c.Abrege, c.Nom,
                   CASE WHEN p.EstPrincipal = 0 THEN p.Libelle END AS TiersPayeur, v.VENTI_ID_AFFRE, e.ENCMT_MONTANT, v.VENTI_MONTANT,
                   NULLIF(e.ENCMT_DATE_COMPTABILISATION, '18000101') AS Compta, e.ENCMT_ID_ENCMT,
                   CASE WHEN v.VENTI_ID_AFFRE IS NOT NULL THEN v.VENTI_ID_VENTI END AS IdVentilation,
                   {LecteurEncaissements.RolesAffaire} AS Roles
            FROM v2.ENCAISSEMENT AS e
            LEFT JOIN v2.VENTILATION AS v ON v.VENTI_ID_ENCMT = e.ENCMT_ID_ENCMT
            LEFT JOIN fac.ClientNomme AS c ON c.Id = v.VENTI_ID_CLIEN
            LEFT JOIN fac.PayeurNomme AS p ON p.Id = v.VENTI_ID_PYEUR
            LEFT JOIN soc.Compte AS u ON u.IdV2 = e.ENCMT_ID_UTLST
            WHERE e.ENCMT_ID_ENCMT IN ({string.Join(", ", ids)})
            ORDER BY e.ENCMT_DATE_ENCAISSEMENT DESC, e.ENCMT_MONTANT, e.ENCMT_NUMERO_TITRE, e.ENCMT_ID_ENCMT, v.VENTI_ID_VENTI
            """, ct))
            while (await r.ReadAsync(ct))
            {
                var ligne = new object?[r.FieldCount];
                for (var k = 0; k < r.FieldCount; k++) ligne[k] = r.IsDBNull(k) ? DBNull.Value : r.GetValue(k);
                lignes.Add(ligne);
            }
        if (lignes.Count == 0) return IssueGeste.Refuser("Les encaissements cochés ne sont plus dans la base du greffe : relancez la recherche.");
        // La derniere ligne, « Total général » : la colonne Montant repete l'encaissement sur chacune de ses ventilations, il n'y compte qu'une
        // fois ; Ventilé est la somme des ventilations.
        static decimal Somme(IEnumerable<object?[]> l, int colonne) => l.Sum(x => x[colonne] is decimal d ? Math.Round(d, 2) : 0m);
        var total = new object?[Entetes.Length];
        Array.Fill(total, DBNull.Value);
        total[0] = TotalGeneral;
        var (encaisse, ventile) = (Somme(lignes.DistinctBy(l => l[ColId]), ColMontant), Somme(lignes, ColVentile));
        (total[ColMontant], total[ColVentile]) = (encaisse, ventile);
        const string nom = "Recherche d'encaissements";
        var classeur = ClasseurExcel.Ecrire(nom, Entetes, [.. lignes, total]);
        const string fichier = "Recherche-encaissements.xlsx";
        var n = lignes.Count;
        return new IssueGeste.Fait($"« {nom} » : {n} ligne{(n > 1 ? "s" : "")} ({ids.Length} encaissement{(ids.Length > 1 ? "s" : "")}), {CriteresConsultation.Euros(encaisse)} encaissés, {CriteresConsultation.Euros(ventile)} ventilés, classeur enregistré sur le poste ({fichier}).",
            [new TraceGeste("encaissement", $"l'export « {nom} »", null, "a ouvert", null, new { Encaissements = ids.Length, Lignes = n, Fichier = fichier })],
            [.. ids.Select(i => i.ToString(CultureInfo.InvariantCulture))])
        { Fichier = new FichierGeste(fichier, Convert.ToBase64String(classeur)) { EnBase64 = true } };
    }

    private static async Task<IssueGeste> CorrigerAsync(GesteEnCours geste, int[] ids, CancellationToken ct)
    {
        var erreurs = new List<ChampEnErreur>();
        var traces = new List<TraceGeste>();
        var corriges = new List<string>();
        foreach (var id in ids)
        {
            var cle = id.ToString(CultureInfo.InvariantCulture);
            decimal? montant = null;
            var ventilations = new List<(int Id, decimal Montant)>();
            await using (var r = await geste.LireAsync("""
                SELECT e.ENCMT_MONTANT, v.VENTI_ID_VENTI, v.VENTI_MONTANT FROM v2.ENCAISSEMENT AS e WITH (UPDLOCK, HOLDLOCK)
                LEFT JOIN v2.VENTILATION AS v WITH (UPDLOCK, HOLDLOCK) ON v.VENTI_ID_ENCMT = e.ENCMT_ID_ENCMT
                WHERE e.ENCMT_ID_ENCMT = @id ORDER BY v.VENTI_ID_VENTI
                """, ct, new SqlParameter("@id", id)))
                while (await r.ReadAsync(ct))
                {
                    montant = r.GetDecimal(0);
                    if (!r.IsDBNull(1)) ventilations.Add((r.GetInt32(1), r.IsDBNull(2) ? 0m : r.GetDecimal(2)));
                }
            if (montant is null) { erreurs.Add(IssueGeste.Ligne(cle, "Cet encaissement n'est plus dans la base du greffe.")); continue; }
            // RIG v2 lit l'affaire de la ligne (SubItems(15)) : une ventilation sans affaire compte comme aucune (:617-619).
            if (ventilations.Count == 0) { erreurs.Add(IssueGeste.Ligne(cle, SansVentilationNf525)); continue; }
            if (ventilations.All(v => v.Montant != 0m)) { erreurs.Add(IssueGeste.Ligne(cle, SansAnomalie)); continue; }
            if (ventilations.Count > 1) { erreurs.Add(IssueGeste.Ligne(cle, Multiples)); continue; }
            var (idVenti, avant) = ventilations[0];
            await geste.EcrireAsync("UPDATE v2.VENTILATION SET VENTI_MONTANT = @montant WHERE VENTI_ID_ENCMT = @id", ct,
                new SqlParameter("@montant", montant.Value), new SqlParameter("@id", id));
            traces.Add(new TraceGeste("encaissement", $"la ventilation n° {idVenti} de l'encaissement n° {id}", idVenti.ToString(CultureInfo.InvariantCulture),
                "a modifie", new { Montant = avant }, new { Montant = montant.Value }));
            corriges.Add(cle);
        }
        if (corriges.Count == 0) return IssueGeste.Refuser(erreurs[0].Message, erreurs);
        var message = corriges.Count == 1 ? $"Encaissement n° {corriges[0]} corrigé : sa ventilation porte son montant."
                                          : $"{corriges.Count} encaissements corrigés : n° {string.Join(", ", corriges)}.";
        return new IssueGeste.Fait(message + (erreurs.Count > 0 ? $" {erreurs.Count} refusé{(erreurs.Count > 1 ? "s" : "")}, en rouge." : ""), [.. traces], [.. corriges])
            { Erreurs = [.. erreurs] };
    }
}

/// <summary>
/// « Encaissements non utilisés » (PROC_NONUTIL) : « Imprimer » (le « Visualiser » de frm_EncmtNonUtilise.frm, cmdImprimer_Click :543-559) pose
/// l'état des encaissements affichés. Lignes : LecteurEncaissementsNonUtilises (LecteurEncaissementsExpresso.cs). Lot 22 du plan-0b5d53ce, 09/12/2026.
/// EditListeNonUtil (:421-541) : aucune ligne -> « Aucun encaissement non utilisé n'a pu être retrouvé sur la période choisie. » ; le rompu saisi
/// doit être un nombre (txtRompu_Validate :696-706, « Votre saisie n'est pas compatible avec le type de la zone. ») ; l'état
/// Expresso_EncmtNonUtil.rpt, ou Expresso_EncmtNonUtilDetail.rpt avec « Affichage détaillé » (chkCodeProc, :510-514), titre « Encaissements non
/// utilisés le &lt;jour&gt; » ou « … entre le &lt;du&gt; et le &lt;au&gt; » (jours en toutes lettres, :518-522) ; ses colonnes (la table ##ENCMT_NON_UTIL,
/// :439-454 et :494-500) : l'affaire, le nom (dans ABREGE_CLIEN), le compte, la date de la ventilation, le titre, le mode, le montant, la part non
/// utilisée, « X » à rembourser, les deux premières demandes de l'affaire (hors état X) et, détaillé, leurs codes de processus
/// (m_RenvoieDemandes :618-645), la référence : le rôle de l'instance de l'affaire, sinon ses deux premiers dossiers RCS hors REQUI
/// (m_RenvoieReference :647-680). Sans écriture en base (la table temporaire de RIG v2 est sa seule écriture). L'état porte TOUTES les
/// ventilations des critères, relues dans la transaction, pas les seules lignes affichées (l'écran les coupe à ModuleEcransGeneres.Plafond ;
/// son descripteur porte ParametresCherchent, pour que FormeEtat.tsx laisse partir le geste d'une liste coupée).
/// TRACE : famille « demande », l'état posé.
/// </summary>
internal sealed class EcrivainEncaissementsNonUtilises : IEcrivainEcran
{
    public string Procedure => "PROC_NONUTIL";
    public string Ecran => "Encaissements non utilisés";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    internal const string Imprimer = "Imprimer";

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (geste.Demande.Nom != Imprimer)
            return IssueGeste.Refuser($"Geste « {geste.Demande.Nom} » inconnu des encaissements non utilisés : RIG v2 n'a que « Visualiser » ({Imprimer}).");
        var criteres = new RechercheEcran(null, geste.Demande.Valeurs);
        var saisi = criteres.Critere(LecteurEncaissementsNonUtilises.CritereRompu);
        var rompu = LecteurEncaissementsNonUtilises.Rompu(saisi);
        if (saisi is not null && (rompu is null || rompu < 0m))
            return IssueGeste.Refuser(new ChampEnErreur(LecteurEncaissementsNonUtilises.CritereRompu, "Votre saisie n'est pas compatible avec le type de la zone."));
        var (du, au) = LecteurEncaissementsNonUtilises.Periode(criteres.Critere(LecteurEncaissementsNonUtilises.CriterePeriode), geste.Maintenant);
        var detail = CriteresBanque.Coche(criteres.Critere(LecteurEncaissementsNonUtilises.CritereDetail));
        var lus = await LecteurEncaissementsNonUtilises.CalculerAsync(geste.Base, geste.Transaction, du, au,
            CriteresBanque.Coche(criteres.Critere(LecteurEncaissementsNonUtilises.CritereDateAffaire)),
            rompu ?? await LecteurEncaissementsNonUtilises.RompuGreffeAsync(geste.Base, geste.Transaction, ct),
            CriteresBanque.Coche(criteres.Critere(LecteurEncaissementsNonUtilises.CriterePasARembourser)), ct);
        // TOUTES les ventilations des critères, comme EditListeNonUtil (:421-541) : jamais les seules lignes affichées, que l'écran coupe à
        // ModuleEcransGeneres.Plafond.
        var retenues = lus;
        if (retenues.Count == 0) return IssueGeste.Refuser("Aucun encaissement non utilisé n'a pu être retrouvé sur la période choisie.");

        // m_RenvoieDemandes et m_RenvoieReference, une fois par affaire.
        var rcs = await DemandeClotureeV2.TableAsync(geste, "rcs.Dossier", ct);
        var parAffaire = new Dictionary<int, (string Demandes, string Codes, string Reference)>();
        foreach (var affaire in retenues.Select(l => l.Affaire).Distinct())
        {
            var demandes = new List<(string Numero, string Code)>();
            await using (var r = await geste.LireAsync("SELECT TOP (2) NumeroDemande AS DMND_NUM_DEMANDE, CodeFonction AS DMND_CODE_PROSS FROM rcs.Demande WHERE IdAffaire = @a AND Etat <> 'X' ORDER BY NumeroDemande",
                             ct, new SqlParameter("@a", affaire)))
                while (await r.ReadAsync(ct)) demandes.Add((FormeLigne.Texte(r, "DMND_NUM_DEMANDE"), FormeLigne.Texte(r, "DMND_CODE_PROSS")));
            string? reference = null;
                await using (var r = await geste.LireAsync("SELECT TOP (1) NumeroRole AS INSTN_NUM_ROLE FROM pcol.Instance WHERE IdAffaire = @a", ct, new SqlParameter("@a", affaire)))
                    if (await r.ReadAsync(ct)) reference = FormeLigne.Texte(r, "INSTN_NUM_ROLE");
            if (reference is null && rcs)
            {
                var gestions = new List<string>();
                await using var r = await geste.LireAsync("""
                    SELECT TOP (2) rc.NumeroGestion AS DSSRC_NUM_GESTION FROM rcs.DemandeLiee AS d INNER JOIN rcs.Dossier AS rc ON rc.Id = d.IdDossier
                    WHERE d.IdAffaire = @a AND d.Etat <> 'X' AND d.CodeFonction <> 'REQUI' ORDER BY d.NumeroDemande
                    """, ct, new SqlParameter("@a", affaire));
                while (await r.ReadAsync(ct)) gestions.Add(FormeLigne.Texte(r, "DSSRC_NUM_GESTION"));
                reference = string.Join(", ", gestions);
            }
            parAffaire[affaire] = (string.Join(", ", demandes.Select(d => d.Numero)), detail ? string.Join(", ", demandes.Select(d => d.Code)) : "", reference ?? "");
        }

        static string Sql(string s) => "'" + s.Replace("'", "''", StringComparison.Ordinal) + "'";
        static string Montant(decimal m) => m.ToString("0.00", CultureInfo.InvariantCulture);
        var requete = string.Join(" UNION ALL ", retenues.Select(l =>
            $"SELECT {l.Affaire.ToString(CultureInfo.InvariantCulture)} AS ID_AFFAIRE, {Sql(l.Nom.Length > 255 ? l.Nom[..255] : l.Nom)} AS ABREGE_CLIEN, {Sql(l.Compte)} AS NUMERO_CLIEN, " +
            $"{(l.Date is { } d ? $"CONVERT(datetime, '{d:yyyyMMdd}', 112)" : "CAST(NULL AS datetime)")} AS DATE_AFFAIRE, {Sql(l.Titre)} AS NUM_TITRE, {Sql(l.Mode)} AS TYPE_PAIEMENT, " +
            $"{Montant(l.Encaisse)} AS MONTANT_ENCMT, {Montant(l.NonUtil)} AS MONTANT_NON_UTIL, {Sql(l.ARembourser ? "X" : "")} AS FINAFFAIRE, " +
            $"{Sql(parAffaire[l.Affaire].Demandes)} AS DEMANDES, {Sql(parAffaire[l.Affaire].Codes)} AS CODE_PROC, {Sql(parAffaire[l.Affaire].Reference)} AS REFERENCE"))
            + " ORDER BY DATE_AFFAIRE, ID_AFFAIRE, ABREGE_CLIEN, MONTANT_ENCMT";
        var titre = du == au
            ? $"Encaissements non utilisés le {BanqueExpresso.JourLong(du)}"
            : $"Encaissements non utilisés \nentre le {BanqueExpresso.JourLong(du)} et le {BanqueExpresso.JourLong(au)}";
        var nomRpt = detail ? "Expresso_EncmtNonUtilDetail.rpt" : "Expresso_EncmtNonUtil.rpt";
        var total = retenues.Sum(l => l.NonUtil);
        var (idEdition, edition) = await EncaissementsExpresso.PoserEditionAsync(geste, new EditionsEtatsV2.Etat("NONUTIL", titre, nomRpt, requete, retenues.Count, total), "", ct);
        var cle = idEdition.ToString(CultureInfo.InvariantCulture);
        var pluriel = retenues.Count > 1 ? "s" : "";
        return new IssueGeste.Fait($"{titre.Replace(" \n", " ", StringComparison.Ordinal)} : {retenues.Count} encaissement{pluriel}, {CriteresConsultation.Euros(total)} non utilisé{pluriel}, " +
                                   "placé dans la file des éditions.",
            [new TraceGeste("demande", $"l'édition « {titre.Replace(" \n", " ", StringComparison.Ordinal)} »", cle, "a cree", null,
                new { Etat = nomRpt, Ventilations = retenues.Count, Total = total })], [cle]) { Editions = [edition] };
    }
}

/// <summary>
/// « État d'une affaire » (PROC_ETATAFFAIRE) : « Imprimer » (le « Visualiser » de frmEtatAffaire.frm, cmdImprimer_Click :180-205) pose l'état
/// des lignes affichées. Lignes et calcul : LecteurEtatAffaire.cs (EtatAffaireExpresso). Lot 22 du plan-0b5d53ce, 09/12/2026.
/// Les contrôles de RIG v2, au mot près, sur le champ en rouge : la saisie vide (« Cette affaire est invalide. », :184-188), la saisie qui ne
/// désigne ni demande, ni facture, ni affaire, ou une affaire sans client (txtID_Validate :232-317) ; le client choisi hors de l'affaire
/// (« Ce client est invalide. », :189-193). L'état porte TOUTES les lignes de l'affaire relues dans la transaction, pas les seules lignes
/// affichées (l'écran les coupe à ModuleEcransGeneres.Plafond ; son descripteur porte ParametresCherchent, FormeEtat.tsx).
/// Sans écriture en base (la table ##ETAT_AFFAIRE de RIG v2 est sa seule écriture). TRACE : famille « demande », l'état posé.
/// </summary>
internal sealed class EcrivainEtatAffaire : IEcrivainEcran
{
    public string Procedure => "PROC_ETATAFFAIRE";
    public string Ecran => "État d'une affaire";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    internal const string Imprimer = "Imprimer";

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (geste.Demande.Nom != Imprimer)
            return IssueGeste.Refuser($"Geste « {geste.Demande.Nom} » inconnu de l'état d'une affaire : RIG v2 n'a que « Visualiser » ({Imprimer}).");
        var criteres = new RechercheEcran(null, geste.Demande.Valeurs);
        var lu = await LecteurEtatAffaire.LireAsync(geste.Base, geste.Transaction, criteres.Critere(LecteurEtatAffaire.CritereNumero),
            criteres.Critere(LecteurEtatAffaire.CritereClient), geste.Maintenant, ct);
        if (lu.Etat is not { } etat) return IssueGeste.Refuser(new ChampEnErreur(lu.Critere ?? LecteurEtatAffaire.CritereNumero, lu.Refus ?? EtatAffaireExpresso.Vide));
        // TOUTES les lignes de l'état relu (LancerEtatAffaireMulti), jamais les seules lignes affichées, que l'écran coupe au plafond.
        var retenues = etat.Lignes;
        if (retenues.Count == 0) return IssueGeste.Refuser(EditionsEtatsV2.AucunElement);
        var (idEdition, edition) = await EtatAffaireExpresso.PoserAsync(geste, etat, retenues, ct);
        var cle = idEdition.ToString(CultureInfo.InvariantCulture);
        var clients = etat.Clients.Count;
        return new IssueGeste.Fait($"{etat.Titre} : {retenues.Count} ligne{(retenues.Count > 1 ? "s" : "")}, {clients} client{(clients > 1 ? "s" : "")} " +
                                   $"({etat.NomRpt}), placé dans la file des éditions.",
            [new TraceGeste("demande", $"l'édition « {etat.Titre} »", cle, "a cree", null,
                new { Etat = etat.NomRpt, etat.Affaire, Clients = clients, Lignes = retenues.Count })], [cle]) { Editions = [edition] };
    }
}
