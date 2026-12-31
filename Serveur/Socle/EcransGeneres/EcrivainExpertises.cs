using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// LES GESTES DES SIX ÉCRANS DES EXPERTISES DE L'EXPRESSO (lot 26 du plan-0b5d53ce, 11/12/2026). Mode d'emploi : EcrivainEcran.cs ; les
/// lignes : LecteurExpertises.cs ; les descripteurs : Pont/EcransGeneres/ExpressoExpertises.cs.
///
/// SOURCE (ancien RIG) : D:\RigApplication\Source\VB6\Exe\Rig\RIG_Factu_Expresso, et la gestion du compte d'une mesure qu'il ouvre
/// (Source\VB6\Bin Ult Cliente\CLI_FACTURATION, CLI_GERE_MESURE.cls LancerGestionCompte :66-101 -> frmMesureInstruction.frm) :
///   - APPROVISIONNER (PROC_EXPERTCOMPTES) : frmRecConsign.frm CmdValider_Click (:308-348 : « Veuillez selectionner une partie valide »,
///     « Veuillez saisir un montant valide ») et m_CreateRC (:637-714) -- INSERT COMPTE_MESURE (CPTME_ID_MSINS, CPTME_ID_PRT, CPTME_DATE,
///     CPTME_MONTANT_TTC, CPTME_TYPE_OPERATION RCI ou RCC, CPTME_LIBELLE, CPTME_NOM_TIREUR, CPTME_BANQUE_TIREUR, CPTME_NUM_TITRE,
///     CPTME_ID_BANQU = la banque d'expertise par défaut, 0 sans elle (Form_Activate :380-386), CPTME_MODE_PAIEMENT), les parties de
///     l'instance de la mesure et des instances qui lui sont rattachées (m_remplirCboPartie :436-467) ; puis frmExpertComptes.frm m_GererEP
///     (:855-918, « C » d'une création) -- l'évènement de procédure du type d'opération (TYPE_OPERATION.R_TYPEOPERAT_CODE_EVE_PRO joint à
///     CODE_EVE_PRO) : INSERT EVENEMENT_PROCEDURE (EVNPR_ID_MSINS, EVNPR_ID_CPTME, EVNPR_CODE_EVE_PRO, EVNPR_DATE = le jour de l'opération,
///     EVNPR_TEXTE « Le jj/mm/aaaa, &lt;texte simplifié&gt; », EVNPR_TYPE_EVE_PRO 'E', EVNPR_SURVENU 1) ; le reçu (chkRecu -> EditerRecu :350-369
///     -> CLI_GERE_MESURE.LancerEditionRecuNew :264-345, Expresso_RECU_PROV.rpt). Dans RIG v2, la réception se fait depuis une demande (les
///     boutons cmdRecCI et cmdRecCC renvoient au menu de la demande, frmMesureInstruction.frm:831-840) : « Réceptionner la consignation » de
///     PROC_EXPERTECRITURES ; « Approvisionner » garde la réception sans demande de m_CreateRC (:647-649, strIDCpteMesure vide) ;
///   - LES AUTRES BOUTONS DE LA GESTION DU COMPTE (PROC_EXPERTCOMPTES) : demander une consignation (frmDemConsign), taxer les frais de l'expert
///     (frmTaxation), saisir un ordre de paiement (frmOrdrePaiement), demander le versement d'un acompte (frmDVA), verser un acompte et payer les
///     frais de l'expert (frmMIAcompteExpert), déconsigner (frmMIDeconsignation), créer une écriture (frmExpAutres) : leurs lignes citées au-dessus
///     de DemanderAsync et d'EcrireAsync ; le compte général « EXPERTISE » n'a que « Créer une écriture » (Form_Load :868-880) ;
///   - LES MENUS DES ÉCRITURES (PROC_EXPERTECRITURES) : réceptionner une ou deux demandes de consignation (m_lancerRC « CreAssist », la liaison
///     CPTME_ID_CPTME_LIE / CPTME_ID_CPTME_2), verser l'acompte demandé (mnuCreatAcompte), modifier une écriture (la fenêtre de son type en
///     « Modif ») et la supprimer (m_SupprimerLigne :2123-2159) : leurs lignes citées dans EcrivainEcrituresExpertises ; « Acquittée » d'une
///     demande, calculée par la répartition des réceptions (ModEcritures.bas, CompteMesure.Repartition) ;
///   - VISUALISER LE COMPTE et IMPRIMER L'ÉTAT DES COMPTES : frmExpertComptes.frm mnuVisuCompte_Click (:919-982, MesureEtatCompte.rpt,
///     « Aucune écriture sur ce compte ») et cmdImprimer_Click (:712-766, Expresso_Expertises.rpt, « Aucun compte n'est sélectionné dans la
///     liste. ») ;
///   - POINTER, DÉPOINTER, ÉTAT DE RAPPROCHEMENT (PROC_EXPERTERB) : frmExpertERB.frm lvwEcritures_DblClick (:385-408, « Référence de
///     pointage absente. »), cmdValider_Click (:59-82 : UPDATE COMPTE_MESURE SET CPTME_REFERENCE_POINTAGE, CPTME_DATE_POINTAGE, ou les deux à
///     NULL), cmdEdition_Click (:464-513, Expresso_ERBExpert.rpt, arrêté au dernier jour du mois choisi ; le solde du relevé = le solde
///     bancaire + les débits non pointés - les crédits non pointés, :471) ;
///   - IMPRIMER (PROC_EXPERTBALANCE) : frmExpertBalance.frm cmdImprimer_Click (:13-180 ; « La date de fin ne peut pas être inférieure à la
///     date de début. ») -- Expresso_ExpertBalance.rpt, JournalExpertises.rpt, Expresso_ExpertiseGL.rpt ;
///   - BANQUES D'EXPERTISES (PROC_GESTBANQEXP) : frmExpertBanque.frm cmdValider_Click (:27-150 : le code et le nom obligatoires, le code
///     unique, la première banque par défaut, « UPDATE BANQUE_EXPERTISE SET BNQEX_DEFAUT = 0 » avant d'en cocher une autre, le compteur à 1
///     par défaut) ; frmLstBanq.frm cmdSupprimer_Click (binExp, :221-280 : « Impossible de supprimer cette banque car elle est associée à
///     une ou plusieurs écritures d'expertises. ») ;
///   - TRANSFÉRER (PROC_EXPERTTRANSFERT) : frmExpertTransfert.frm cmdValider_Click (:17-63) et Form_Activate (:66-150).
/// CONTRÔLES, avant toute écriture, aux messages de RIG v2 et EN ROUGE sur le champ ou la ligne ; un geste sur plusieurs lignes en écrit
///   chacune, une ligne refusée est rendue en rouge sans arrêter les autres.
/// ÉCRITURE : les tables de RIG v2 (v2.COMPTE_MESURE, pcol.Evenement, v2.BANQUE_EXPERTISE) ; CPTME_ACQUITTE et
///   EVNPR_AVEC_PIECE_NUMERISE, obligatoires et que RIG v2 laisse à leur défaut, à 0. Les éditions Crystal sont posées dans la file des
///   éditions (EditionsEtatsV2.PoserAsync : FUSION_CRYSTAL, le processus = la clé du menu Expresso, titre, état, requête), comme les journaux du lot 22.
/// NON REPRIS (nommés) : les paramètres ListeExperts et ListeExpertsSuite de MesureEtatCompte.rpt (la file des éditions ne porte que titre,
///   état, requête et totaux : la liste des experts est dans le message) ; « Création de l'expertise spéciale » (Command1_Click :600-652,
///   réservé au super-administrateur Amitel : l'affaire, l'instance, la décision et la mesure « EXPERTISE ») ; la calculette de la gestion du
///   compte (CmdCalculette_Click, « Shell calc.exe ») ; l'état du compte lancé par le bouton de la gestion du compte (cmdEtatCpte_Click :799-816),
///   qui est « Visualiser le compte ».
/// TRACE : famille « affaire » pour les écritures d'un compte de mesure, « reglage » pour une banque d'expertise, « demande » pour une édition.
/// </summary>
internal static class GestesExpertises
{
    internal static string? Saisie(GesteEnCours geste, string libelle) =>
        geste.Demande.Valeurs.TryGetValue(libelle, out var v) && !string.IsNullOrWhiteSpace(v) ? v.Trim() : null;

    internal static string? Couper(string? s, int n) => s is null ? null : s.Length <= n ? s : s[..n];

    /// <summary>Le jour saisi à l'heure du geste : le DTPicker de RIG v2 garde l'heure de son ouverture (« dtDate = Now ») et CD() l'écrit.</summary>
    internal static DateTime Horodater(DateTime jour, DateTime maintenant) => jour.Date + maintenant.TimeOfDay;

    internal static string Sql(DateTime d) => d.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);

    internal static string Jour(DateTime d) => d.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    internal static async Task<(int Id, EditionGeste Edition)> PoserAsync(GesteEnCours geste, string processus, string titre, string rpt, string requete, int lignes, decimal total, CancellationToken ct)
        => await EncaissementsExpresso.PoserEditionAsync(geste, new EditionsEtatsV2.Etat(processus, titre, rpt, requete, lignes, total), "", ct);

    internal static IssueGeste Refus(List<ChampEnErreur> erreurs, string motif) =>
        erreurs.Count > 0 ? IssueGeste.Refuser(string.Join(" ; ", erreurs.Select(e => e.Message)), erreurs) : IssueGeste.Refuser(motif);

    internal static string Message(List<string> faits, List<ChampEnErreur> erreurs) =>
        string.Join(" ; ", faits) + "." + (erreurs.Count > 0 ? $" {erreurs.Count} ligne{(erreurs.Count > 1 ? "s" : "")} refusée{(erreurs.Count > 1 ? "s" : "")}, en rouge." : "");
}

/// <summary>
/// LA GESTION DU COMPTE D'UNE MESURE de RIG v2 (Source\VB6\Bin Ult Cliente\CLI_FACTURATION\frmMesureInstruction.frm et les fenêtres qu'elle
/// ouvre), partagée par « Comptes d'expertises » (une écriture créée sur une mesure) et « Écritures des comptes d'expertises » (une écriture
/// réceptionnée, versée, modifiée ou supprimée) : les totaux du compte, l'expert et la partie, la banque par défaut, l'évènement de procédure
/// d'une écriture créée, le reçu, la répartition des consignations reçues sur leurs demandes.
/// </summary>
internal static class CompteMesure
{
    /// <summary>La case qui confirme un montant au-delà de ce que RIG v2 attend (ses « Confirmez-vous ? »).</summary>
    internal const string Depassement = "Confirmer le dépassement";

    internal static bool EstDemande(string type) => type is "DCI" or "DCC";

    internal static bool EstTaxation(string type) => type is "TAXE" or "TAXEINF" or "TAXEEGA" or "TAXESUP";

    internal static bool EstPaiement(string type) => type is "PFEINF" or "PFESUP" or "PFEEGA" or "PFE";

    /// <summary>Le cadre d'une écriture dans frmMesureInstruction.frm (m_remplirLvw :886-1078) : les demandes de consignation (lvwDC), les
    /// taxations, ordres de paiement et demandes d'acompte (lvwOP), toutes les autres (lvwRC, « Case Else »).</summary>
    internal static bool DernierCadre(string type) => !EstDemande(type) && !EstTaxation(type) && type is not ("OP" or "DVA");

    /// <summary>Ce qu'est une écriture, aux mots des menus de frmMesureInstruction.frm (:635-744).</summary>
    internal static string Libelle(string type) => type switch
    {
        "DCI" => "demande de consignation initiale",
        "DCC" => "demande de consignation complémentaire",
        "TAXE" or "TAXEINF" or "TAXEEGA" or "TAXESUP" => "taxation des frais",
        "OP" => "ordre de paiement",
        "DVA" => "demande de versement d'acompte",
        "RCI" => "consignation initiale",
        "RCC" => "consignation complémentaire",
        "VA" => "acompte versé",
        "PFEINF" or "PFESUP" or "PFEEGA" or "PFE" => "paiement des frais d'expert",
        "DECONS" => "déconsignation",
        "DEBIT" => "écriture au débit",
        "CREDIT" => "écriture au crédit",
        _ => type,
    };

    internal sealed record Totaux(decimal Demandes, decimal Taxes, decimal Ordres, decimal Receptions, decimal Acomptes, decimal Paiements, decimal Deconsignations, decimal Solde);

    /// <summary>Les totaux du compte (m_remplirLvw :897-1067) : lblTotal (DCI, DCC), lblTotTaxes (TAXE*), lbltotOP (OP), dblTotRC (RCI, RCC),
    /// dblTotVA (VA), dblTotPFE (PFE*), dblTotDecons (DECONS) ; lblSolde : RCI, RCC et CREDIT moins toute autre écriture du dernier cadre.</summary>
    internal static async Task<Totaux> TotauxAsync(GesteEnCours geste, int idMesure, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT ISNULL(SUM(CASE WHEN t IN ('DCI', 'DCC') THEN m END), 0), ISNULL(SUM(CASE WHEN t IN ('TAXE', 'TAXEINF', 'TAXEEGA', 'TAXESUP') THEN m END), 0),
                   ISNULL(SUM(CASE WHEN t = 'OP' THEN m END), 0), ISNULL(SUM(CASE WHEN t IN ('RCI', 'RCC') THEN m END), 0),
                   ISNULL(SUM(CASE WHEN t = 'VA' THEN m END), 0), ISNULL(SUM(CASE WHEN t IN ('PFEINF', 'PFESUP', 'PFEEGA', 'PFE') THEN m END), 0),
                   ISNULL(SUM(CASE WHEN t = 'DECONS' THEN m END), 0),
                   ISNULL(SUM(CASE WHEN t IN ('RCI', 'RCC', 'CREDIT') THEN m
                                   WHEN t IN ('DCI', 'DCC', 'TAXE', 'TAXEINF', 'TAXEEGA', 'TAXESUP', 'OP', 'DVA') THEN 0 ELSE -m END), 0)
            FROM (SELECT CPTME_TYPE_OPERATION AS t, CONVERT(decimal(19, 4), ISNULL(CPTME_MONTANT_TTC, 0)) AS m FROM v2.COMPTE_MESURE WHERE CPTME_ID_MSINS = @m) AS c
            """, ct, new SqlParameter("@m", idMesure));
        await r.ReadAsync(ct);
        return new Totaux(r.GetDecimal(0), r.GetDecimal(1), r.GetDecimal(2), r.GetDecimal(3), r.GetDecimal(4), r.GetDecimal(5), r.GetDecimal(6), r.GetDecimal(7));
    }

    internal sealed record Personne(int Id, string Nom);

    /// <summary>L'expert d'une écriture (m_remplirCboExpert, frmTaxation.frm:278-301, le même dans frmOrdrePaiement, frmDVA et
    /// frmMIAcompteExpert) : un participant de la mesure ; sans saisie, le premier actif, sinon le premier ; sans participant, aucun (RIG v2
    /// écrit « CPTME_ID_PRTCP = NULL »). Un nom qui n'est pas celui d'un participant de la mesure est rendu en erreur.</summary>
    internal static async Task<(Personne? Expert, string? Erreur)> ExpertAsync(GesteEnCours geste, int idMesure, string numero, string? saisi, CancellationToken ct)
    {
        var actif = (await EditionsV2.ColonnesAsync(geste, "v2.PARTICIPANT", ct)).Contains("PRTCP_ACTIF");
        var experts = new List<(Personne P, bool Actif, string Nom)>();
        await using (var r = await geste.LireAsync($"""
            SELECT PRTCP_ID_PRTCP, PRTCP_CIVILITE, PRTCP_NOM, {(actif ? "CONVERT(bit, ISNULL(PRTCP_ACTIF, 0))" : "CONVERT(bit, 0)")} AS Actif
            FROM v2.PARTICIPANT WHERE PRTCP_ID_MSINS = @m ORDER BY PRTCP_ID_PRTCP
            """, ct, new SqlParameter("@m", idMesure)))
            while (await r.ReadAsync(ct))
                experts.Add((new Personne(r.GetInt32(0), Expertises.Nom(FormeLigne.Texte(r, "PRTCP_CIVILITE"), FormeLigne.Texte(r, "PRTCP_NOM"))), r.GetBoolean(3),
                    FormeLigne.Texte(r, "PRTCP_NOM").Trim()));
        if (saisi is null) return (experts.FirstOrDefault(e => e.Actif).P ?? experts.FirstOrDefault().P, null);
        var trouves = experts.Where(e => e.P.Nom.Equals(saisi, StringComparison.OrdinalIgnoreCase) || e.Nom.Equals(saisi, StringComparison.OrdinalIgnoreCase)).ToList();
        if (trouves.Count == 1) return (trouves[0].P, null);
        return (null, experts.Count == 0 ? $"La mesure {numero} n'a aucun expert : laissez « Expert » vide."
            : $"« {saisi} » {(trouves.Count == 0 ? "n'est pas un expert" : "désigne plusieurs experts")} de la mesure {numero} : {string.Join(", ", experts.Select(e => e.P.Nom))}.");
    }

    /// <summary>Les parties qui répondent à <paramref name="saisie"/> parmi celles de l'instance de la mesure et des instances qui lui sont
    /// rattachées (m_remplirCboPartie de frmRecConsign.frm:436-467, la même dans frmDemConsign, frmMIDeconsignation et frmOrdrePaiement),
    /// « rôle - nom » pour une instance rattachée. Une seule : la partie ; aucune ou plusieurs : <see cref="PartieInvalide"/>.</summary>
    internal static async Task<List<Personne>> PartiesAsync(GesteEnCours geste, int idInstance, string saisie, CancellationToken ct)
    {
        var trouvees = new List<Personne>();
        await using (var r = await geste.LireAsync("""
            SELECT p.Id AS PRT_ID_PRT, p.Civilite AS PRT_CIVILITE, p.Denomination AS PRT_DESIGNATION, NULL AS Role FROM pcol.PartieNommee AS p WHERE p.IdInstance = @instance
            UNION ALL
            SELECT p.Id, p.Civilite, p.Denomination, i.NumeroRole FROM pcol.PartieNommee AS p INNER JOIN pcol.Instance AS i ON i.Id = p.IdInstance
            WHERE i.IdInstancePrincipale = @instance
            """, ct, new SqlParameter("@instance", idInstance)))
            while (await r.ReadAsync(ct))
            {
                var nom = Expertises.Nom(FormeLigne.Texte(r, "PRT_CIVILITE"), FormeLigne.Texte(r, "PRT_DESIGNATION"));
                var rattachee = FormeLigne.Texte(r, "Role");
                var libelle = rattachee.Length > 0 ? $"{rattachee} - {nom}" : nom;
                if (libelle.Equals(saisie, StringComparison.OrdinalIgnoreCase) || nom.Equals(saisie, StringComparison.OrdinalIgnoreCase)
                    || FormeLigne.Texte(r, "PRT_DESIGNATION").Trim().Equals(saisie, StringComparison.OrdinalIgnoreCase))
                    trouvees.Add(new Personne(r.GetInt32(0), libelle));
            }
        return trouvees;
    }

    /// <summary>Le message de RIG v2 (« Veuillez selectionner une partie valide ») pour une saisie qui désigne <paramref name="trouvees"/> parties.</summary>
    internal static string PartieInvalide(string saisie, string role, int trouvees) => trouvees == 0
        ? $"Veuillez selectionner une partie valide : « {saisie} » n'est pas une partie de l'instance {role}."
        : $"Veuillez selectionner une partie valide : plusieurs parties de l'instance {role} s'appellent « {saisie} ».";

    /// <summary>Le nom d'une partie par son identifiant (une écriture qui la porte déjà).</summary>
    internal static async Task<Personne?> PartieAsync(GesteEnCours geste, int? id, CancellationToken ct)
    {
        if (id is null) return null;
        await using var r = await geste.LireAsync("SELECT Id AS PRT_ID_PRT, Civilite AS PRT_CIVILITE, Denomination AS PRT_DESIGNATION FROM pcol.PartieNommee WHERE Id = @p", ct, new SqlParameter("@p", id.Value));
        return await r.ReadAsync(ct) ? new Personne(r.GetInt32(0), Expertises.Nom(FormeLigne.Texte(r, "PRT_CIVILITE"), FormeLigne.Texte(r, "PRT_DESIGNATION"))) : null;
    }

    /// <summary>Le nom d'un participant par son identifiant.</summary>
    internal static async Task<Personne?> ExpertAsync(GesteEnCours geste, int? id, CancellationToken ct)
    {
        if (id is null) return null;
        await using var r = await geste.LireAsync("SELECT PRTCP_ID_PRTCP, PRTCP_CIVILITE, PRTCP_NOM FROM v2.PARTICIPANT WHERE PRTCP_ID_PRTCP = @p", ct, new SqlParameter("@p", id.Value));
        return await r.ReadAsync(ct) ? new Personne(r.GetInt32(0), Expertises.Nom(FormeLigne.Texte(r, "PRTCP_CIVILITE"), FormeLigne.Texte(r, "PRTCP_NOM"))) : null;
    }

    /// <summary>La banque d'expertise par défaut (Form_Activate de frmRecConsign, frmMIDeconsignation et frmMIAcompteExpert : 0 sans elle).</summary>
    internal static async Task<int> BanqueDefautAsync(GesteEnCours geste, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT TOP (1) BNQEX_ID_BNQEX FROM v2.BANQUE_EXPERTISE WHERE BNQEX_DEFAUT = 1 ORDER BY BNQEX_ID_BNQEX", ct);
        return await r.ReadAsync(ct) ? r.GetInt32(0) : 0;
    }

    /// <summary>L'évènement de procédure d'une écriture créée (frmExpertComptes.frm m_GererEP :855-918, « C ») : le code du type d'opération
    /// (TYPE_OPERATION.R_TYPEOPERAT_CODE_EVE_PRO joint à CODE_EVE_PRO), le jour de l'écriture, « Le jj/mm/aaaa, &lt;texte simplifié&gt; », 'E',
    /// survenu ; aucun sans code. Rend le code et l'identifiant écrits.</summary>
    internal static async Task<(string? Code, int? Id)> EvenementAsync(GesteEnCours geste, int idMesure, int idCompte, string type, DateTime date, CancellationToken ct)
    {
        string? code = null, texte = null;
        await using (var r = await geste.LireAsync("""
            SELECT t.R_TYPEOPERAT_CODE_EVE_PRO, e.LibelleEdition AS R_CODEEVEPRO_SIMPLIFIE_EDIT FROM v2.TYPE_OPERATION AS t
            INNER JOIN pcol.TypeEvenement AS e ON e.Code = t.R_TYPEOPERAT_CODE_EVE_PRO WHERE t.R_TYPEOPERAT_VALEUR = @t
            """, ct, new SqlParameter("@t", type)))
            if (await r.ReadAsync(ct)) (code, texte) = (FormeLigne.Texte(r, "R_TYPEOPERAT_CODE_EVE_PRO").Trim(), FormeLigne.Texte(r, "R_CODEEVEPRO_SIMPLIFIE_EDIT"));
        if (code is not { Length: > 0 }) return (null, null);
        var id = await geste.InsererAsync("pcol.Evenement", "Id", new Dictionary<string, object?>
        {
            ["IdMesure"] = idMesure, ["IdOperationMesure"] = idCompte, ["TypeEvenement"] = code, ["DateEvenement"] = date.Date,
            ["Texte"] = $"Le {GestesExpertises.Jour(date)}, {texte}", ["FamilleEvenement"] = "E", ["EstSurvenu"] = true, ["APieceNumerisee"] = false,
        }, ct);
        return (code, id);
    }

    /// <summary>Le reçu d'une consignation reçue (frmRecConsign.frm chkRecu -> EditerRecu :350-370 -> CLI_GERE_MESURE.cls LancerEditionRecuNew
    /// :264-345, Expresso_RECU_PROV.rpt) : le destinataire (la partie et son adresse), la référence « EXPERTISE n° - libellé ».</summary>
    internal static async Task<EditionGeste> RecuAsync(GesteEnCours geste, int idCompte, decimal montant, CancellationToken ct)
    {
        var requete = "SELECT LTRIM(CASE WHEN PRT_CIVILITE <> 'PM' THEN ISNULL(PRT_CIVILITE, '') ELSE '' END + ' ' + PRT_NOM) AS DESTI_NOM, " +
                      "dbo.ReturnAdresseCompleteMinOuMaj(PRT_ID_ADRBS,0,1) AS DESTI_ADR, 'EXPERTISE ' + MSINS_NUM_MESURE + ' - ' + ISNULL(CPTME_LIBELLE, '') AS REF, " +
                      "CPTME_NUM_TITRE AS NUM_TITRE, CPTME_NOM_TIREUR AS PAYEUR, CPTME_MONTANT_TTC AS MONTANT, " +
                      "CASE CPTME_MODE_PAIEMENT WHEN 'VI' THEN 'Virement' WHEN 'CB' THEN 'Carte bancaire' WHEN 'ES' THEN 'Espèces' WHEN 'REG' THEN 'Régularisation' ELSE 'Chèque' END AS MODE_PAIEMENT, " +
                      "CPTME_BANQUE_TIREUR AS BANQUE FROM PARTIE INNER JOIN COMPTE_MESURE ON CPTME_ID_PRT = PRT_ID_PRT INNER JOIN MESURE ON MSINS_ID_MSINS = CPTME_ID_MSINS " +
                      $"WHERE CPTME_ID_CPTME = {idCompte.ToString(CultureInfo.InvariantCulture)}";
        return (await GestesExpertises.PoserAsync(geste, "EXPERTCOMPTES", "Reçu de consignation", "Expresso_RECU_PROV.rpt", requete, 1, montant, ct)).Edition;
    }

    internal sealed record LigneCompte(int Id, string Type, decimal Montant, int? Lie, int? Lie2);

    /// <summary>
    /// Ce que chaque demande de consignation a reçu (ModEcritures.bas InitColl :2-35 puis CalculRepartition :61-111) : chaque écriture du dernier
    /// cadre, dans l'ordre du compte (CPTME_DATE, CPTME_ID_CPTME), répartit son crédit (RCI, RCC, CREDIT ; 0 pour les autres) sur la demande
    /// liée (CPTME_ID_CPTME_LIE) et la seconde (CPTME_ID_CPTME_2) : la première reçoit d'abord son montant, la seconde le reste ; une demande
    /// déjà servie ne reçoit plus que ce qui lui manque. Les comparaisons de TotalMontantIdReception (:114-126) portent aussi sur les réceptions
    /// sans demande (« idLie2 = "" »), comme en VB6. Une demande est acquittée quand elle a reçu exactement son montant (m_VerifAcquittees,
    /// frmMesureInstruction.frm:1540-1555, VerifAcquit :209-221) : RIG v2 n'écrit jamais CPTME_ACQUITTE ici (ses UPDATE sont en commentaire,
    /// :1575-1662), il la calcule à chaque ouverture.
    /// </summary>
    internal static Dictionary<int, decimal> Repartition(IReadOnlyList<LigneCompte> lignes)
    {
        var demandes = lignes.Where(l => EstDemande(l.Type)).ToDictionary(l => l.Id, l => l.Montant);
        var col = new List<(int? Demande, decimal Montant)>();
        foreach (var l in lignes.Where(l => DernierCadre(l.Type)))
        {
            var montant = Expertises.EstCredit(l.Type) ? l.Montant : 0m;
            var m1 = l.Lie is { } a && demandes.TryGetValue(a, out var x) ? x : 0m;
            var m2 = l.Lie2 is { } b && demandes.TryGetValue(b, out var y) ? y : 0m;
            var total = col.Where(e => e.Demande == l.Lie || e.Demande == l.Lie2).Sum(e => e.Montant);
            if (l.Lie2 is null && total == 0m) col.Add((l.Lie, montant));
            else if (total == 0m)
            {
                if (m1 <= montant)
                {
                    if (montant - m1 == 0m) col.Add((l.Lie, montant));
                    else { col.Add((l.Lie, m1)); col.Add((l.Lie2, montant - m1)); }
                }
                else col.Add((l.Lie, montant));
            }
            else
            {
                var dejaLie = col.Where(e => e.Demande == l.Lie).Sum(e => e.Montant);
                col.Add((l.Lie, m1 - dejaLie <= montant ? m1 - dejaLie : montant));
                if (m2 != 0m && montant - (m1 - dejaLie) <= m2) col.Add((l.Lie2, montant - (m1 - dejaLie)));
            }
        }
        return demandes.Keys.ToDictionary(d => d, d => col.Where(e => e.Demande == d).Sum(e => e.Montant));
    }

    /// <summary>« X » dans la colonne « Acquittée » : la demande a reçu exactement son montant, au centime (Format « 0.00 » des deux côtés).</summary>
    internal static bool Acquittee(decimal montant, decimal recu) => Math.Round(recu, 2, MidpointRounding.AwayFromZero) == Math.Round(montant, 2, MidpointRounding.AwayFromZero);

    /// <summary>Les écritures d'une mesure dans l'ordre du compte (m_remplirLvw :913 : « ORDER BY CPTME_DATE, CPTME_ID_CPTME »).</summary>
    internal static async Task<List<LigneCompte>> LignesAsync(GesteEnCours geste, int idMesure, CancellationToken ct)
    {
        var lignes = new List<LigneCompte>();
        await using var r = await geste.LireAsync("""
            SELECT CPTME_ID_CPTME, CPTME_TYPE_OPERATION, CONVERT(decimal(19, 4), ISNULL(CPTME_MONTANT_TTC, 0)), CPTME_ID_CPTME_LIE, CPTME_ID_CPTME_2
            FROM v2.COMPTE_MESURE WHERE CPTME_ID_MSINS = @m ORDER BY CPTME_DATE, CPTME_ID_CPTME
            """, ct, new SqlParameter("@m", idMesure));
        while (await r.ReadAsync(ct))
            lignes.Add(new LigneCompte(r.GetInt32(0), r.GetString(1).Trim(), r.GetDecimal(2), r.IsDBNull(3) ? null : r.GetInt32(3), r.IsDBNull(4) ? null : r.GetInt32(4)));
        return lignes;
    }

    /// <summary>Le jour saisi (sinon <paramref name="defaut"/>) à l'heure de <paramref name="heure"/> : le DTPicker de RIG v2 garde l'heure.</summary>
    internal static DateTime? Jour(string? saisi, DateTime defaut, DateTime heure)
    {
        if (saisi is null) return defaut;
        return CriteresConsultation.Date(saisi) is { } j ? GestesExpertises.Horodater(j, heure) : null;
    }

    /// <summary>La TVA d'une taxation (frmTaxation.frm txtMontant_LostFocus :397-408) : 19,6 % avant le 01/01/2014, 20 % ensuite, du TTC.</summary>
    internal static decimal Tva(decimal ttc, DateTime date) =>
        Math.Round(date.Date < new DateTime(2014, 1, 1) ? ttc * 0.196m / 1.196m : ttc * 0.2m / 1.2m, 2, MidpointRounding.AwayFromZero);

    /// <summary>Le type d'une taxation (frmTaxation.frm m_Create :335-366, m_Modif :368-395) : TAXESUP au-delà des consignations reçues, TAXEINF
    /// en deçà, TAXEEGA égale.</summary>
    internal static string TypeTaxation(decimal taxes, decimal receptions) => taxes > receptions ? "TAXESUP" : taxes < receptions ? "TAXEINF" : "TAXEEGA";

    /// <summary>
    /// Ce que RIG v2 fait confirmer avant d'écrire un montant (une question Oui / Non), ou null : l'acompte et la demande d'acompte au-delà du
    /// solde (frmMIAcompteExpert.frm CmdValider_Click :304-367, frmDVA.frm :206-236) ; le paiement de l'expert au-delà du solde, puis au-delà
    /// des frais taxés (frmMIAcompteExpert.frm :325-340, quatre messages) ; la déconsignation au-delà du solde, puis du solde après paiement des
    /// frais taxés (frmMIDeconsignation.frm :279-326) ; l'ordre de paiement au-delà de ce qu'il faut pour payer les frais taxés
    /// (frmOrdrePaiement.frm :226-263). <paramref name="t"/> : les totaux SANS l'écriture modifiée (Form_Activate en « Modif »).
    /// </summary>
    internal static string? Avertissement(string type, decimal montant, Totaux t) => type switch
    {
        "VA" or "DVA" when montant > t.Solde => "Le montant saisi est supérieur au solde du compte.",
        "PFE" when montant > t.Solde => "Le montant saisi est supérieur au solde du compte.",
        "PFE" when t.Acomptes + t.Paiements + montant > t.Taxes => (t.Acomptes == 0m, t.Paiements == 0m) switch
        {
            (true, true) => "Le montant saisi est supérieur au montant des frais taxés.",
            (true, false) => "Le montant saisi ajouté aux paiements déjà versés est supérieur au montant des frais taxés.",
            (false, true) => "Le montant saisi ajouté aux acomptes déjà versés est supérieur au montant des frais taxés.",
            _ => "Le montant saisi ajouté aux acomptes et paiements déjà versés est supérieur au montant des frais taxés.",
        },
        "DECONS" when montant > t.Solde => "Le montant saisi est supérieur au solde du compte.",
        "DECONS" when t.Taxes + t.Deconsignations + montant > t.Receptions => "Le montant saisi est supérieur au solde du compte après paiement des frais taxés.",
        "OP" when t.Receptions + t.Ordres + montant > t.Taxes => "Le montant saisi est supérieur au montant nécessaire pour payer les frais taxés.",
        _ => null,
    };

    internal static string Confirmer(string avertissement) => $"{avertissement} Confirmez-vous ? Cochez « {Depassement} ».";

    /// <summary>Les totaux sans l'écriture <paramref name="type"/> de <paramref name="montant"/> (une modification la retire d'abord).</summary>
    internal static Totaux Sans(Totaux t, string type, decimal montant) => t with
    {
        Demandes = EstDemande(type) ? t.Demandes - montant : t.Demandes,
        Taxes = EstTaxation(type) ? t.Taxes - montant : t.Taxes,
        Ordres = type == "OP" ? t.Ordres - montant : t.Ordres,
        Receptions = type is "RCI" or "RCC" ? t.Receptions - montant : t.Receptions,
        Acomptes = type == "VA" ? t.Acomptes - montant : t.Acomptes,
        Paiements = EstPaiement(type) ? t.Paiements - montant : t.Paiements,
        Deconsignations = type == "DECONS" ? t.Deconsignations - montant : t.Deconsignations,
        Solde = !DernierCadre(type) ? t.Solde : Expertises.EstCredit(type) ? t.Solde - montant : t.Solde + montant,
    };
}

/// <summary>« Comptes d'expertises » (PROC_EXPERTCOMPTES) : approvisionner un compte, visualiser un compte, imprimer l'état des comptes.</summary>
internal sealed class EcrivainComptesExpertises : IEcrivainEcran
{
    public string Procedure => "PROC_EXPERTCOMPTES";
    public string Ecran => "Comptes d'expertises";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    internal const string Approvisionner = "Approvisionner", Demander = "Demander une consignation", Visualiser = "Visualiser le compte", Imprimer = "Imprimer l'état des comptes";
    // Les boutons de frmMesureInstruction.frm (cmdTaxation, cmdOP, cmdDVA, cmdAccompte, cmdExpert, cmdDeconsigner, cmdAutres :771-843), au titre de la fenêtre qu'ils ouvrent.
    internal const string Taxer = "Taxer les frais de l'expert", Ordonner = "Saisir un ordre de paiement", DemanderAcompte = "Demander le versement d'un acompte",
                          VerserAcompte = "Verser un acompte", PayerExpert = "Payer les frais de l'expert", Deconsigner = "Déconsigner", CreerEcriture = "Créer une écriture";
    internal const string ParamConsignation = "Consignation", ParamPartie = "Partie", ParamMontant = "Montant", ParamDate = "Date", ParamMode = "Mode de paiement",
                          ParamPayeur = "Payeur", ParamBanque = "Banque du tireur", ParamTitre = "N° de titre", ParamLibelle = "Libellé", ParamRecu = "Éditer le reçu",
                          ParamArrete = "Arrêté au", ParamDateLimite = "Date limite", ParamAcquittee = "Acquittée",
                          ParamMalgre = "Confirmer malgré les demandes non acquittées", ParamExpert = "Expert", ParamTva = "TVA", ParamSens = "Sens",
                          ParamBanqueExpertise = "Banque d'expertise";

    internal sealed record Mesure(int Id, string Numero, int IdInstance, string Role, string Nom);

    /// <summary>Les mesures des identifiants, avec leur instance.</summary>
    internal static async Task<List<Mesure>> MesuresAsync(GesteEnCours geste, IEnumerable<int> ids, CancellationToken ct)
    {
        var mesures = new List<Mesure>();
        foreach (var id in ids)
        {
            await using var r = await geste.LireAsync("""
                SELECT m.MSINS_ID_MSINS, m.MSINS_NUM_MESURE, m.MSINS_ID_INSTN, i.NumeroRole AS INSTN_NUM_ROLE, i.NomCourant AS INSTN_NOM_COURANT
                FROM v2.MESURE AS m INNER JOIN pcol.Instance AS i ON i.Id = m.MSINS_ID_INSTN WHERE m.MSINS_ID_MSINS = @id
                """, ct, new SqlParameter("@id", id));
            if (await r.ReadAsync(ct))
                mesures.Add(new Mesure(r.GetInt32(0), FormeLigne.Texte(r, "MSINS_NUM_MESURE"), r.GetInt32(2), FormeLigne.Texte(r, "INSTN_NUM_ROLE"), FormeLigne.Texte(r, "INSTN_NOM_COURANT")));
        }
        return mesures;
    }

    /// <summary>Le compte général « EXPERTISE » n'a que « Créer une écriture » (frmMesureInstruction.frm Form_Load :868-880 grise les autres boutons).</summary>
    internal static string General(string geste) => $"Le compte général {Expertises.MesureGenerale} ne reçoit que « {CreerEcriture} » : RIG v2 n'y permet pas « {geste} ».";

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        var ids = EncaissementsExpresso.Ids(geste);
        if (ids is null || ids.Length == 0)
            return IssueGeste.Refuser(geste.Demande.Nom == Imprimer ? "Aucun compte n'est sélectionné dans la liste. Sélectionnez au moins un compte." : "Aucun compte n'est sélectionné dans la liste.");
        var nom = geste.Demande.Nom;
        var mesures = await MesuresAsync(geste, ids, ct);
        // Le compte général : refusé en rouge pour tout geste de la gestion du compte sauf « Créer une écriture » (les éditions lui restent).
        var refusees = new List<ChampEnErreur>();
        if (nom is not (CreerEcriture or Visualiser or Imprimer))
        {
            refusees.AddRange(mesures.Where(m => m.Numero == Expertises.MesureGenerale).Select(m => IssueGeste.Ligne(Id(m.Id), General(nom))));
            ids = [.. ids.Where(i => !mesures.Any(m => m.Id == i && m.Numero == Expertises.MesureGenerale))];
            mesures.RemoveAll(m => m.Numero == Expertises.MesureGenerale);
            if (ids.Length == 0) return IssueGeste.Refuser(refusees[0].Message, refusees);
        }
        return nom switch
        {
            Approvisionner => await ApprovisionnerAsync(geste, ids, mesures, refusees, ct),
            Demander => await DemanderAsync(geste, ids, mesures, refusees, ct),
            Taxer or Ordonner or DemanderAcompte or VerserAcompte or PayerExpert or Deconsigner or CreerEcriture
                => await EcrireAsync(geste, ids, mesures, refusees, ct),
            Visualiser => await VisualiserAsync(geste, ids, mesures, ct),
            Imprimer => await ImprimerAsync(geste, mesures, ct),
            _ => IssueGeste.Refuser($"Geste « {nom} » inconnu des comptes d'expertises : RIG v2 a « {Approvisionner} », « {Demander} », « {Taxer} », " +
                                    $"« {Ordonner} », « {DemanderAcompte} », « {VerserAcompte} », « {PayerExpert} », « {Deconsigner} », « {CreerEcriture} », " +
                                    $"« {Visualiser} » et « {Imprimer} »."),
        };
    }

    // ---- Approvisionner : la réception d'une consignation (frmRecConsign.frm, voir l'en-tête).
    private static async Task<IssueGeste> ApprovisionnerAsync(GesteEnCours geste, int[] ids, List<Mesure> mesures, List<ChampEnErreur> refusees, CancellationToken ct)
    {
        var erreurs = new List<ChampEnErreur>();
        var type = (GestesExpertises.Saisie(geste, ParamConsignation) ?? "Initiale") switch
        {
            var c when c.StartsWith("Init", StringComparison.OrdinalIgnoreCase) => "RCI",
            var c when c.StartsWith("Compl", StringComparison.OrdinalIgnoreCase) => "RCC",
            _ => null,
        };
        if (type is null) erreurs.Add(new ChampEnErreur(ParamConsignation, "La consignation est « Initiale » ou « Complémentaire »."));
        var montant = CriteresConsultation.Montant(GestesExpertises.Saisie(geste, ParamMontant) ?? "0");
        if (montant is null || montant.Value == 0m) erreurs.Add(new ChampEnErreur(ParamMontant, "Veuillez saisir un montant valide"));
        else if (montant.Value < 0m) erreurs.Add(new ChampEnErreur(ParamMontant, "Veuillez saisir un montant valide"));   // txtMontant_KeyPress refuse « - » (:251)
        var dateSaisie = GestesExpertises.Saisie(geste, ParamDate);
        var jour = dateSaisie is null ? geste.Maintenant.Date : CriteresConsultation.Date(dateSaisie);
        if (jour is null) erreurs.Add(new ChampEnErreur(ParamDate, $"La date « {dateSaisie} » n'est pas une date."));
        var modeSaisi = GestesExpertises.Saisie(geste, ParamMode) ?? "CH";
        var mode = modeSaisi.Split(' ')[0].ToUpperInvariant();
        if (mode is not ("CH" or "VI" or "CB" or "ES" or "REG"))
            erreurs.Add(new ChampEnErreur(ParamMode, $"Mode de paiement inconnu : {string.Join(", ", RigV3Modes)}."));
        var partieSaisie = GestesExpertises.Saisie(geste, ParamPartie);
        if (partieSaisie is null) erreurs.Add(new ChampEnErreur(ParamPartie, "Veuillez selectionner une partie valide"));
        var recu = Expertises.Coche(GestesExpertises.Saisie(geste, ParamRecu));
        if (erreurs.Count > 0) return IssueGeste.Refuser([.. erreurs]);
        erreurs.AddRange(refusees);

        var banque = await CompteMesure.BanqueDefautAsync(geste, ct);
        var parties = await PartiesAsync(geste, ids, mesures, partieSaisie!, erreurs, ct);
        if (parties.Count == 0) return GestesExpertises.Refus(erreurs, "Veuillez selectionner une partie valide");

        var date = GestesExpertises.Horodater(jour!.Value, geste.Maintenant);
        var traces = new List<TraceGeste>();
        var faits = new List<string>();
        var editions = new List<EditionGeste>();
        var ecrits = new List<string>();
        foreach (var m in mesures.Where(x => parties.ContainsKey(x.Id)))
        {
            var partie = parties[m.Id];
            var idCompte = await geste.InsererAsync("v2.COMPTE_MESURE", "CPTME_ID_CPTME", new Dictionary<string, object?>
            {
                ["CPTME_ID_MSINS"] = m.Id, ["CPTME_ID_PRT"] = partie.Id, ["CPTME_DATE"] = date, ["CPTME_MONTANT_TTC"] = montant!.Value,
                ["CPTME_TYPE_OPERATION"] = type, ["CPTME_LIBELLE"] = GestesExpertises.Couper(GestesExpertises.Saisie(geste, ParamLibelle) ?? "", 255),
                ["CPTME_NOM_TIREUR"] = GestesExpertises.Couper(GestesExpertises.Saisie(geste, ParamPayeur) ?? "", 100),
                ["CPTME_BANQUE_TIREUR"] = GestesExpertises.Couper(GestesExpertises.Saisie(geste, ParamBanque) ?? "", 100),
                ["CPTME_NUM_TITRE"] = GestesExpertises.Couper(GestesExpertises.Saisie(geste, ParamTitre) ?? "", 32),
                ["CPTME_ID_BANQU"] = banque, ["CPTME_MODE_PAIEMENT"] = mode, ["CPTME_ACQUITTE"] = false,
            }, ct);
            var (codeEve, idEve) = await CompteMesure.EvenementAsync(geste, m.Id, idCompte, type!, date, ct);
            var cle = idCompte.ToString(CultureInfo.InvariantCulture);
            traces.Add(new TraceGeste("affaire", $"le compte de la mesure {m.Numero}", cle, "a cree", null,
                new { Mesure = m.Numero, Instance = m.Role, Operation = type, Montant = montant.Value, Partie = partie.Nom, Banque = banque, Evenement = codeEve, IdEvenement = idEve }));
            if (recu) editions.Add(await CompteMesure.RecuAsync(geste, idCompte, montant.Value, ct));
            ecrits.Add(Id(m.Id));
            faits.Add($"Compte de la mesure {m.Numero} approvisionné : consignation {(type == "RCI" ? "initiale" : "complémentaire")} de {CriteresConsultation.Euros(montant.Value)} " +
                      $"reçue de {partie.Nom} le {GestesExpertises.Jour(date)}{(codeEve is { Length: > 0 } ? $" (évènement {codeEve})" : "")}");
        }
        return new IssueGeste.Fait(GestesExpertises.Message(faits, erreurs) + (editions.Count > 0 ? " Le reçu est dans la file des éditions." : ""), [.. traces], [.. ecrits])
            { Editions = [.. editions], Erreurs = [.. erreurs] };
    }

    // ---- Demander une consignation : la demande initiale (DCI) ou complémentaire (DCC) d'une partie, frmDemConsign.frm (ouverte par
    // frmMesureInstruction.frm cmdDemDCI_Click :791 et cmdDemDCC_Click :787) : cmdValider_Click :289-353 (« Veuillez selectionner une partie
    // valide », « Veuillez saisir un montant valide », une seule DCI par mesure et partie : m_RefusDCI :498-500 ; une DCC alors que les demandes de
    // la partie ne sont pas couvertes par ses réceptions, m_VerifAcquittees :553-583, se confirme), m_CreateDC :503-525 (COMPTE_MESURE : la mesure,
    // la partie, la date et la date limite -- maintenant et maintenant + 15 jours par défaut, Form_Activate :386-395 --, le montant, le type,
    // « Acquittée ») ; puis l'évènement de procédure de la demande (EXDCI, EXDCC dans RIG_DEV) : m_CreateDC rend « C » (:526), que
    // frmExpertComptes.frm m_GererEP traite comme toute création (CompteMesure.EvenementAsync).
    private static async Task<IssueGeste> DemanderAsync(GesteEnCours geste, int[] ids, List<Mesure> mesures, List<ChampEnErreur> refusees, CancellationToken ct)
    {
        var erreurs = new List<ChampEnErreur>();
        var type = (GestesExpertises.Saisie(geste, ParamConsignation) ?? "Initiale") switch
        {
            var c when c.StartsWith("Init", StringComparison.OrdinalIgnoreCase) => "DCI",
            var c when c.StartsWith("Compl", StringComparison.OrdinalIgnoreCase) => "DCC",
            _ => null,
        };
        if (type is null) erreurs.Add(new ChampEnErreur(ParamConsignation, "La consignation est « Initiale » ou « Complémentaire »."));
        var montant = CriteresConsultation.Montant(GestesExpertises.Saisie(geste, ParamMontant) ?? "0");   // If txtMontant = "" Then txtMontant = "0,00" (:294)
        if (montant is null || montant.Value <= 0m) erreurs.Add(new ChampEnErreur(ParamMontant, "Veuillez saisir un montant valide"));
        var dateSaisie = GestesExpertises.Saisie(geste, ParamDate);
        var jour = dateSaisie is null ? geste.Maintenant.Date : CriteresConsultation.Date(dateSaisie);
        if (jour is null) erreurs.Add(new ChampEnErreur(ParamDate, $"La date « {dateSaisie} » n'est pas une date."));
        var limiteSaisie = GestesExpertises.Saisie(geste, ParamDateLimite);
        var jourLimite = limiteSaisie is null ? geste.Maintenant.Date.AddDays(15) : CriteresConsultation.Date(limiteSaisie);
        if (jourLimite is null) erreurs.Add(new ChampEnErreur(ParamDateLimite, $"La date « {limiteSaisie} » n'est pas une date."));
        var partieSaisie = GestesExpertises.Saisie(geste, ParamPartie);
        if (partieSaisie is null) erreurs.Add(new ChampEnErreur(ParamPartie, "Veuillez selectionner une partie valide"));
        if (erreurs.Count > 0) return IssueGeste.Refuser([.. erreurs]);
        erreurs.AddRange(refusees);

        var parties = await PartiesAsync(geste, ids, mesures, partieSaisie!, erreurs, ct);
        if (parties.Count == 0) return GestesExpertises.Refus(erreurs, "Veuillez selectionner une partie valide");
        var acquittee =Expertises.Coche(GestesExpertises.Saisie(geste, ParamAcquittee));
        var malgre = Expertises.Coche(GestesExpertises.Saisie(geste, ParamMalgre));
        var date = GestesExpertises.Horodater(jour!.Value, geste.Maintenant);
        var limite = GestesExpertises.Horodater(jourLimite!.Value, geste.Maintenant);
        ChampEnErreur Erreur(int id, string champ, string message) => ids.Length == 1 ? new ChampEnErreur(champ, message) : IssueGeste.Ligne(Id(id), message);
        var traces = new List<TraceGeste>();
        var faits = new List<string>();
        var ecrits = new List<string>();
        foreach (var m in mesures.Where(x => parties.ContainsKey(x.Id)))
        {
            var partie = parties[m.Id];
            if (type == "DCI")
            {
                await using var r = await geste.LireAsync("SELECT COUNT(*) FROM v2.COMPTE_MESURE WHERE CPTME_ID_MSINS = @m AND CPTME_ID_PRT = @p AND CPTME_TYPE_OPERATION = 'DCI'",
                    ct, new SqlParameter("@m", m.Id), new SqlParameter("@p", partie.Id));
                await r.ReadAsync(ct);
                if (r.GetInt32(0) > 0) { erreurs.Add(Erreur(m.Id, ParamPartie, "Il existe déjà une demande de consignation pour cette mesure et cette partie.")); continue; }
            }
            else
            {
                // m_VerifAcquittees : les demandes (DCI, DCC) de la partie moins ses réceptions (RCI, RCC) ; un reste positif se confirme.
                await using var r = await geste.LireAsync("""
                    SELECT ISNULL(SUM(CASE WHEN CPTME_TYPE_OPERATION IN ('DCI','DCC') THEN CPTME_MONTANT_TTC ELSE -CPTME_MONTANT_TTC END), 0)
                    FROM v2.COMPTE_MESURE WHERE CPTME_ID_MSINS = @m AND CPTME_ID_PRT = @p AND CPTME_TYPE_OPERATION IN ('DCI','DCC','RCI','RCC')
                    """, ct, new SqlParameter("@m", m.Id), new SqlParameter("@p", partie.Id));
                await r.ReadAsync(ct);
                if (r.GetDecimal(0) > 0m && !malgre)
                {
                    erreurs.Add(Erreur(m.Id, ParamMalgre, "Les demande de consignation précédentes concernant cette partie ne sont pas acquittées. Confirmez-vous la création d'une " +
                                                          $"nouvelle demande de consignation ? Cochez « {ParamMalgre} »."));
                    continue;
                }
            }
            var idCompte = await geste.InsererAsync("v2.COMPTE_MESURE", "CPTME_ID_CPTME", new Dictionary<string, object?>
            {
                ["CPTME_ID_MSINS"] = m.Id, ["CPTME_ID_PRT"] = partie.Id, ["CPTME_DATE"] = date, ["CPTME_DATE_LIMITE"] = limite, ["CPTME_MONTANT_TTC"] = montant!.Value,
                ["CPTME_TYPE_OPERATION"] = type, ["CPTME_ACQUITTE"] = acquittee,
            }, ct);
            var (codeEve, idEve) = await CompteMesure.EvenementAsync(geste, m.Id, idCompte, type!, date, ct);
            var cle = idCompte.ToString(CultureInfo.InvariantCulture);
            traces.Add(new TraceGeste("affaire", $"le compte de la mesure {m.Numero}", cle, "a cree", null,
                new { Mesure = m.Numero, Instance = m.Role, Operation = type, Montant = montant.Value, Partie = partie.Nom, DateLimite = limite, Acquittee = acquittee,
                      Evenement = codeEve, IdEvenement = idEve }));
            ecrits.Add(Id(m.Id));
            faits.Add($"Demande de consignation {(type == "DCI" ? "initiale" : "complémentaire")} de {CriteresConsultation.Euros(montant.Value)} à {partie.Nom} sur la mesure {m.Numero}, " +
                      $"à consigner avant le {GestesExpertises.Jour(limite)}{(codeEve is { } c ? $" (évènement {c})" : "")}");
        }
        if (ecrits.Count == 0) return GestesExpertises.Refus(erreurs, "Aucune demande de consignation n'est créée.");
        return new IssueGeste.Fait(GestesExpertises.Message(faits, erreurs), [.. traces], [.. ecrits]) { Erreurs = [.. erreurs] };
    }

    /// <summary>La partie <paramref name="partieSaisie"/> de chaque compte coché, parmi celles de l'instance de la mesure et des instances rattachées
    /// (m_remplirCboPartie de frmRecConsign.frm :150-178 et de frmDemConsign.frm, la même requête) ; une partie introuvable ou ambiguë est rendue en
    /// rouge, sur le champ pour un seul compte, sur la ligne sinon.</summary>
    private static async Task<Dictionary<int, (int Id, string Nom)>> PartiesAsync(GesteEnCours geste, int[] ids, List<Mesure> mesures, string partieSaisie,
                                                                               List<ChampEnErreur> erreurs, CancellationToken ct)
    {
        var parties = new Dictionary<int, (int Id, string Nom)>();
        foreach (var id in ids)
        {
            if (mesures.FirstOrDefault(m => m.Id == id) is not { } m) { erreurs.Add(IssueGeste.Ligne(Id(id), "Cette mesure n'existe plus dans la base du greffe : relisez la liste.")); continue; }
            var trouvees = await CompteMesure.PartiesAsync(geste, m.IdInstance, partieSaisie, ct);
            if (trouvees.Count == 1) parties[id] = (trouvees[0].Id, trouvees[0].Nom);
            else
                erreurs.Add(ids.Length == 1
                    ? new ChampEnErreur(ParamPartie, CompteMesure.PartieInvalide(partieSaisie, m.Role, trouvees.Count))
                    : IssueGeste.Ligne(Id(id), $"Veuillez selectionner une partie valide : « {partieSaisie} » {(trouvees.Count == 0 ? "n'est pas une partie" : "désigne plusieurs parties")} de l'instance {m.Role}."));
        }
        return parties;
    }

    /// <summary>Une écriture qu'un geste a écrite sur une mesure : ce que le journal des gestes et le message en retiennent.</summary>
    private sealed record Ecrite(Mesure Mesure, int Id, string Type, decimal Montant, string? Pour, string? Evenement);

    // ---- Les écritures créées sur le compte d'une mesure, au bouton de frmMesureInstruction.frm qui ouvre leur fenêtre (CLI_FACTURATION) :
    //   « Taxer les frais de l'expert » (cmdTaxation -> m_lancerTaxation :1981-2012 -> frmTaxation.frm CmdValider_Click :224-249, m_Create :335-366) :
    //     l'expert, la date, le TTC (par défaut les consignations reçues moins les taxations, :1987-1991), la TVA (txtMontant_LostFocus :397-408),
    //     TAXESUP / TAXEINF / TAXEEGA selon les taxations comparées aux consignations reçues ;
    //   « Saisir un ordre de paiement » (cmdOP -> m_lancerOP :2014-2036 -> frmOrdrePaiement.frm CmdValider_Click :226-263, m_Create :352-379) :
    //     la partie, l'expert, la date, le montant (par défaut les taxations moins les consignations et les ordres, :2019-2023), OP ;
    //   « Demander le versement d'un acompte » (cmdDVA -> m_lancerDVA :2038-2050 -> frmDVA.frm CmdValider_Click :206-236, m_Create :319-339) :
    //     l'expert, la date, le montant, DVA ;
    //   « Verser un acompte » et « Payer les frais de l'expert » (cmdAccompte et cmdExpert -> m_lancerAcExp :1887-1928 -> frmMIAcompteExpert.frm
    //     CmdValider_Click :304-367, m_Create :528-564) : l'expert, la date, le montant (l'acompte : le solde s'il est positif, Form_Activate
    //     :404-410 ; le paiement : les taxations moins les acomptes et paiements, au plus le solde, :1895-1903), le libellé, le payeur, sa banque,
    //     le titre, la banque d'expertise par défaut, le mode ; VA ou PFE ;
    //   « Déconsigner » (cmdDeconsigner -> m_lancerDecons :1930-1962 -> frmMIDeconsignation.frm CmdValider_Click :279-326, m_Create :469-492) :
    //     la partie, la date, le montant (par défaut les consignations moins les taxations et déconsignations, au plus le solde, :1937-1943), le
    //     libellé, le payeur, sa banque, le titre, la banque par défaut ; DECONS ;
    //   « Créer une écriture » (cmdAutres -> m_lancerAutres :1964-1979 -> frmExpAutres.frm CmdValider_Click :305-334, m_Create :480-504) : le
    //     sens (DEBIT ou CREDIT), la date, le montant, le libellé, le payeur, sa banque, le titre, la banque d'expertise (la banque par défaut,
    //     sinon la première, Form_Activate :336-352), le mode.
    // « Veuillez saisir un montant valide » pour un montant nul ; les « Confirmez-vous ? » de RIG v2 (CompteMesure.Avertissement) se confirment
    // par la case « Confirmer le dépassement ». Puis l'évènement de procédure de l'écriture (m_GererEP, CompteMesure.EvenementAsync). Plusieurs
    // comptes cochés : une écriture par compte, ses montants par défaut calculés sur SON compte, chaque refus en rouge sur sa ligne.
    private static async Task<IssueGeste> EcrireAsync(GesteEnCours geste, int[] ids, List<Mesure> mesures, List<ChampEnErreur> refusees, CancellationToken ct)
    {
        var nom = geste.Demande.Nom;
        var champs = new List<ChampEnErreur>();
        var montantSaisi = GestesExpertises.Saisie(geste, ParamMontant);
        var montant = montantSaisi is null ? null : CriteresConsultation.Montant(montantSaisi);
        if (montantSaisi is not null && (montant is null || montant.Value < 0m)) champs.Add(new ChampEnErreur(ParamMontant, "Veuillez saisir un montant valide"));
        var jour = CompteMesure.Jour(GestesExpertises.Saisie(geste, ParamDate), geste.Maintenant, geste.Maintenant);
        if (jour is null) champs.Add(new ChampEnErreur(ParamDate, $"La date « {GestesExpertises.Saisie(geste, ParamDate)} » n'est pas une date."));
        var tvaSaisie = GestesExpertises.Saisie(geste, ParamTva);
        var tva = tvaSaisie is null ? null : CriteresConsultation.Montant(tvaSaisie);
        if (nom == Taxer && tvaSaisie is not null && (tva is null || tva.Value < 0m)) champs.Add(new ChampEnErreur(ParamTva, "La TVA est un montant."));
        string? mode = null;
        if (nom is VerserAcompte or PayerExpert or CreerEcriture)
        {
            mode = (GestesExpertises.Saisie(geste, ParamMode) ?? "CH").Split(' ')[0].ToUpperInvariant();
            if (!RigV3Modes.Contains(mode)) champs.Add(new ChampEnErreur(ParamMode, $"Mode de paiement inconnu : {string.Join(", ", RigV3Modes)}."));
        }
        string? sens = null;
        (int Id, string Code)? banqueChoisie = null;
        if (nom == CreerEcriture)
        {
            sens = (GestesExpertises.Saisie(geste, ParamSens) ?? "Débit") switch
            {
                var s when s.StartsWith("D", StringComparison.OrdinalIgnoreCase) => "DEBIT",
                var s when s.StartsWith("C", StringComparison.OrdinalIgnoreCase) => "CREDIT",
                _ => null,
            };
            if (sens is null) champs.Add(new ChampEnErreur(ParamSens, "Le sens est « Débit » ou « Crédit »."));
            var code = GestesExpertises.Saisie(geste, ParamBanqueExpertise);
            banqueChoisie = await Expertises.BanqueAsync(geste.Base, geste.Transaction, code, ct);
            if (banqueChoisie is null) champs.Add(new ChampEnErreur(ParamBanqueExpertise, code is null ? "Aucune banque d'expertise : créez-en une dans « Banques d'expertises »." : $"Aucune banque d'expertise « {code} »."));
        }
        var partieSaisie = GestesExpertises.Saisie(geste, ParamPartie);
        if (nom is Ordonner or Deconsigner && partieSaisie is null) champs.Add(new ChampEnErreur(ParamPartie, "Veuillez selectionner une partie valide"));
        if (champs.Count > 0) return IssueGeste.Refuser([.. champs]);

        var erreurs = new List<ChampEnErreur>(refusees);
        ChampEnErreur Erreur(int id, string champ, string message) => ids.Length == 1 ? new ChampEnErreur(champ, message) : IssueGeste.Ligne(Id(id), message);
        var malgre = Expertises.Coche(GestesExpertises.Saisie(geste, CompteMesure.Depassement));
        var banqueDefaut = await CompteMesure.BanqueDefautAsync(geste, ct);
        var date = jour!.Value;
        string Texte(string libelle, int n) => GestesExpertises.Couper(GestesExpertises.Saisie(geste, libelle) ?? "", n)!;
        var ecrites = new List<Ecrite>();
        foreach (var m in mesures)
        {
            var t = await CompteMesure.TotauxAsync(geste, m.Id, ct);
            // Le type écrit et le montant proposé par RIG v2 quand l'agent n'en saisit pas.
            var (type, propose) = nom switch
            {
                Taxer => ("TAXE", t.Receptions > t.Taxes ? t.Receptions - t.Taxes : 0m),
                Ordonner => ("OP", t.Taxes > t.Receptions + t.Ordres ? t.Taxes - t.Receptions - t.Ordres : 0m),
                DemanderAcompte => ("DVA", 0m),
                VerserAcompte => ("VA", t.Solde > 0m ? t.Solde : 0m),
                PayerExpert => ("PFE", t.Solde > 0m && t.Taxes > t.Acomptes + t.Paiements ? Math.Min(t.Solde, t.Taxes - t.Acomptes - t.Paiements) : 0m),
                Deconsigner => ("DECONS", t.Solde > 0m && t.Receptions > t.Taxes + t.Deconsignations ? Math.Min(t.Solde, t.Receptions - t.Taxes - t.Deconsignations) : 0m),
                _ => (sens!, 0m),
            };
            var valeur = montant ?? propose;
            if (valeur == 0m) { erreurs.Add(Erreur(m.Id, ParamMontant, "Veuillez saisir un montant valide")); continue; }
            CompteMesure.Personne? partie = null, expert = null;
            if (nom is Ordonner or Deconsigner)
            {
                var trouvees = await CompteMesure.PartiesAsync(geste, m.IdInstance, partieSaisie!, ct);
                if (trouvees.Count != 1) { erreurs.Add(Erreur(m.Id, ParamPartie, CompteMesure.PartieInvalide(partieSaisie!, m.Role, trouvees.Count))); continue; }
                partie = trouvees[0];
            }
            if (nom is Taxer or Ordonner or DemanderAcompte or VerserAcompte or PayerExpert)
            {
                var (e, refus) = await CompteMesure.ExpertAsync(geste, m.Id, m.Numero, GestesExpertises.Saisie(geste, ParamExpert), ct);
                if (refus is not null) { erreurs.Add(Erreur(m.Id, ParamExpert, refus)); continue; }
                expert = e;
            }
            if (CompteMesure.Avertissement(type, valeur, t) is { } avertissement && !malgre)
            {
                erreurs.Add(Erreur(m.Id, CompteMesure.Depassement, CompteMesure.Confirmer(avertissement)));
                continue;
            }
            if (type == "TAXE") type = CompteMesure.TypeTaxation(t.Taxes + valeur, t.Receptions);
            var colonnes = new Dictionary<string, object?>
            {
                ["CPTME_ID_MSINS"] = m.Id, ["CPTME_DATE"] = date, ["CPTME_MONTANT_TTC"] = valeur, ["CPTME_TYPE_OPERATION"] = type, ["CPTME_ACQUITTE"] = false,
            };
            if (partie is not null) colonnes["CPTME_ID_PRT"] = partie.Id;
            if (nom is Taxer or Ordonner or DemanderAcompte or VerserAcompte or PayerExpert) colonnes["CPTME_ID_PRTCP"] = expert?.Id;
            if (nom == Taxer) colonnes["CPTME_MONTANT_TVA"] = tva ?? CompteMesure.Tva(valeur, date);
            if (nom is VerserAcompte or PayerExpert or Deconsigner or CreerEcriture)
            {
                colonnes["CPTME_LIBELLE"] = Texte(ParamLibelle, 255);
                colonnes["CPTME_NOM_TIREUR"] = Texte(ParamPayeur, 100);
                colonnes["CPTME_BANQUE_TIREUR"] = Texte(ParamBanque, 100);
                colonnes["CPTME_NUM_TITRE"] = Texte(ParamTitre, 32);
                colonnes["CPTME_ID_BANQU"] = nom == CreerEcriture ? banqueChoisie!.Value.Id : banqueDefaut;
            }
            if (mode is not null) colonnes["CPTME_MODE_PAIEMENT"] = mode;
            var idCompte = await geste.InsererAsync("v2.COMPTE_MESURE", "CPTME_ID_CPTME", colonnes, ct);
            var (codeEve, _) = await CompteMesure.EvenementAsync(geste, m.Id, idCompte, type, date, ct);
            ecrites.Add(new Ecrite(m, idCompte, type, valeur, partie?.Nom ?? expert?.Nom, codeEve));
        }
        if (ecrites.Count == 0) return GestesExpertises.Refus(erreurs, "Aucune écriture n'est créée.");
        var faits = ecrites.Select(e => $"{char.ToUpperInvariant(CompteMesure.Libelle(e.Type)[0])}{CompteMesure.Libelle(e.Type)[1..]} de {CriteresConsultation.Euros(e.Montant)} " +
                                        $"sur la mesure {e.Mesure.Numero} ({e.Type}{(e.Pour is { Length: > 0 } p ? $", {p}" : "")}) le {GestesExpertises.Jour(date)}" +
                                        (e.Evenement is { } c ? $", évènement {c}" : "")).ToList();
        var traces = ecrites.Select(e => new TraceGeste("affaire", $"le compte de la mesure {e.Mesure.Numero}", e.Id.ToString(CultureInfo.InvariantCulture), "a cree", null,
            new { Mesure = e.Mesure.Numero, Instance = e.Mesure.Role, Operation = e.Type, e.Montant, Pour = e.Pour, Evenement = e.Evenement })).ToArray();
        return new IssueGeste.Fait(GestesExpertises.Message(faits, erreurs), traces, [.. ecrites.Select(e => Id(e.Mesure.Id)).Distinct()]) { Erreurs = [.. erreurs] };
    }

    private static readonly string[] RigV3Modes = ["CH", "VI", "CB", "ES", "REG"];

    private static string Id(int id) => id.ToString(CultureInfo.InvariantCulture);

    // ---- Visualiser le compte (mnuVisuCompte_Click :919-982) : un état par compte coché.
    private static async Task<IssueGeste> VisualiserAsync(GesteEnCours geste, int[] ids, List<Mesure> mesures, CancellationToken ct)
    {
        var erreurs = new List<ChampEnErreur>();
        var traces = new List<TraceGeste>();
        var editions = new List<EditionGeste>();
        var faits = new List<string>();
        var ecrits = new List<string>();
        foreach (var id in ids)
        {
            if (mesures.FirstOrDefault(m => m.Id == id) is not { } m) { erreurs.Add(IssueGeste.Ligne(Id(id), "Cette mesure n'existe plus dans la base du greffe : relisez la liste.")); continue; }
            int n;
            decimal total;
            await using (var r = await geste.LireAsync("""
                SELECT COUNT(*), ISNULL(SUM(CASE WHEN CPTME_TYPE_OPERATION IN ('RCI', 'RCC', 'CREDIT') THEN CPTME_MONTANT_TTC ELSE -CPTME_MONTANT_TTC END), 0)
                FROM v2.COMPTE_MESURE WHERE CPTME_ID_MSINS = @m AND CPTME_TYPE_OPERATION IN ('RCI','RCC','DECONS','PFEINF','PFEEGA','PFESUP','PFE','VA','DEBIT','CREDIT')
                """, ct, new SqlParameter("@m", m.Id)))
            {
                await r.ReadAsync(ct);
                (n, total) = (r.GetInt32(0), r.GetDecimal(1));
            }
            if (n == 0) { erreurs.Add(IssueGeste.Ligne(Id(id), "Aucune écriture sur ce compte")); continue; }
            // La liste des experts liés à la mesure (:933-946), « qualification : nom / ... ».
            var experts = new List<string>();
            await using (var r = await geste.LireAsync("""
                SELECT q.Libelle, p.PRTCP_CIVILITE, p.PRTCP_NOM FROM v2.PARTICIPANT AS p
                LEFT JOIN ref.QualificationProfession AS q ON q.Code = p.PRTCP_QUALIF_PROFESSION
                WHERE p.PRTCP_ID_MSINS = @m AND p.PRTCP_TYPE_PARTICIPANT LIKE 'EXP%'
                """, ct, new SqlParameter("@m", m.Id)))
                while (await r.ReadAsync(ct))
                {
                    var q = FormeLigne.Texte(r, "Libelle");
                    experts.Add((q.Length > 0 ? q + " : " : "") + Expertises.Nom(FormeLigne.Texte(r, "PRTCP_CIVILITE"), FormeLigne.Texte(r, "PRTCP_NOM")));
                }
            var titre = $"Etat du compte de la mesure n° {m.Numero} - instance n° {m.Role}\r\n{m.Nom}";
            var requete = "SELECT CPTME_ID_CPTME, CPTME_ID_MSINS, CPTME_TYPE_OPERATION, CPTME_DATE, CPTME_MONTANT_TTC, CPTME_LIBELLE,PRTCP_CIVILITE , PRTCP_NOM, PRT_CIVILITE, " +
                          "PRT_DESIGNATION, CPTME_NOM_TIREUR FROM COMPTE_MESURE LEFT OUTER JOIN PARTICIPANT ON COMPTE_MESURE.CPTME_ID_PRTCP = PARTICIPANT.PRTCP_ID_PRTCP " +
                          "LEFT OUTER JOIN PARTIE ON COMPTE_MESURE.CPTME_ID_PRT = PARTIE.PRT_ID_PRT " +
                          $"WHERE CPTME_ID_MSINS = {m.Id} AND CPTME_TYPE_OPERATION IN ('RCI','RCC','DECONS','PFEINF','PFEEGA','PFESUP','PFE','VA','DEBIT','CREDIT') ORDER BY CPTME_DATE";
            var (idEdition, edition) = await GestesExpertises.PoserAsync(geste, "EXPERTCOMPTES", titre, "MesureEtatCompte.rpt", requete, n, total, ct);
            editions.Add(edition);
            var cle = idEdition.ToString(CultureInfo.InvariantCulture);
            traces.Add(new TraceGeste("demande", $"l'état du compte de la mesure {m.Numero}", cle, "a cree", null, new { Etat = "MesureEtatCompte.rpt", Ecritures = n, Experts = experts }));
            ecrits.Add(Id(id));
            faits.Add($"État du compte de la mesure {m.Numero} : {n} écriture{(n > 1 ? "s" : "")}, solde {CriteresConsultation.Euros(total)}" +
                      (experts.Count > 0 ? $", experts {string.Join(" / ", experts)}" : ""));
        }
        if (ecrits.Count == 0) return GestesExpertises.Refus(erreurs, "Aucune écriture sur ce compte");
        return new IssueGeste.Fait(GestesExpertises.Message(faits, erreurs) + " Dans la file des éditions.", [.. traces], [.. ecrits]) { Editions = [.. editions], Erreurs = [.. erreurs] };
    }

    // ---- Imprimer l'état des comptes cochés (cmdImprimer_Click :712-766), arrêté à la date.
    private static async Task<IssueGeste> ImprimerAsync(GesteEnCours geste, List<Mesure> mesures, CancellationToken ct)
    {
        if (mesures.Count == 0) return IssueGeste.Refuser("Aucun compte n'est sélectionné dans la liste. Sélectionnez au moins un compte.");
        var arreteSaisi = GestesExpertises.Saisie(geste, ParamArrete);
        var arrete = arreteSaisi is null ? geste.Maintenant.Date : CriteresConsultation.Date(arreteSaisi);
        if (arrete is null) return IssueGeste.Refuser(new ChampEnErreur(ParamArrete, $"La date « {arreteSaisi} » n'est pas une date."));
        var lendemain = arrete.Value.AddDays(1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var liste = string.Join(",", mesures.Select(m => $"'{m.Id}'"));
        decimal debit = 0m, credit = 0m;
        await using (var r = await geste.LireAsync($"""
            SELECT ISNULL(SUM(CASE WHEN CPTME_TYPE_OPERATION IN ({Expertises.Debits}) THEN ROUND(CPTME_MONTANT_TTC, 2) END), 0),
                   ISNULL(SUM(CASE WHEN CPTME_TYPE_OPERATION IN ({Expertises.Credits}) THEN ROUND(CPTME_MONTANT_TTC, 2) END), 0)
            FROM v2.COMPTE_MESURE WHERE CPTME_ID_MSINS IN ({string.Join(",", mesures.Select(m => m.Id))}) AND (CPTME_DATE < @lendemain OR CPTME_DATE IS NULL)
            """, ct, new SqlParameter("@lendemain", arrete.Value.AddDays(1))))
            if (await r.ReadAsync(ct)) (debit, credit) = (r.GetDecimal(0), r.GetDecimal(1));
        // La requête de RIG v2 au mot près (:735-748), sur les comptes cochés.
        var requete = "SELECT mymesure.MSINS_ID_MSINS, mymesure.MSINS_NUM_MESURE, INSTN_NUM_ROLE, INSTN_NOM_COURANT," +
                      "isnull((SELECT SUM(ROUND(CPTME_MONTANT_TTC,2)) FROM COMPTE_MESURE WHERE CPTME_ID_MSINS = mymesure.MSINS_ID_MSINS AND CPTME_TYPE_OPERATION IN ('DECONS', 'PFEINF', 'PFEEGA', 'PFESUP', 'PFE','VA','DEBIT')" +
                      $" AND (CPTME_DATE < '{lendemain} 00:00:00' OR CPTME_DATE IS NULL)),0) AS debit," +
                      "isnull((SELECT SUM(ROUND(CPTME_MONTANT_TTC,2)) FROM COMPTE_MESURE WHERE CPTME_ID_MSINS = mymesure.MSINS_ID_MSINS AND CPTME_TYPE_OPERATION IN ('RCI', 'RCC','CREDIT') " +
                      $" AND (CPTME_DATE < '{lendemain} 00:00:00' OR CPTME_DATE IS NULL)),0) AS credit" +
                      " FROM MESURE mymesure INNER JOIN INSTANCE ON mymesure.MSINS_ID_INSTN = INSTN_ID_INSTN" +
                      $" WHERE mymesure.MSINS_ID_MSINS IN ({liste}) ORDER BY mymesure.MSINS_NUM_MESURE";
        var titre = $"Etat des comptes d'expertises arrêté au {GestesExpertises.Jour(arrete.Value)}";
        var (idEdition, edition) = await GestesExpertises.PoserAsync(geste, "EXPERTCOMPTES", titre, "Expresso_Expertises.rpt", requete, mesures.Count, credit - debit, ct);
        var cle = idEdition.ToString(CultureInfo.InvariantCulture);
        return new IssueGeste.Fait($"{titre} : {mesures.Count} compte{(mesures.Count > 1 ? "s" : "")}, solde {CriteresConsultation.Euros(credit - debit)}, placé dans la file des éditions.",
            [new TraceGeste("demande", $"l'édition « {titre} »", cle, "a cree", null, new { Etat = "Expresso_Expertises.rpt", Comptes = mesures.Select(m => m.Numero), Debit = debit, Credit = credit })],
            [.. mesures.Select(m => Id(m.Id))]) { Editions = [edition] };
    }
}

/// <summary>« Écritures des comptes d'expertises » (PROC_EXPERTECRITURES) : les écritures du compte d'une mesure, les trois cadres de
/// frmMesureInstruction.frm (les lignes : LecteurEcrituresExpertises) -- réceptionner une demande de consignation, verser l'acompte demandé,
/// modifier ou supprimer une écriture (le double clic et le menu droit de chaque cadre).</summary>
internal sealed class EcrivainEcrituresExpertises : IEcrivainEcran
{
    public string Procedure => "PROC_EXPERTECRITURES";
    public string Ecran => "Écritures des comptes d'expertises";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    internal const string Receptionner = "Réceptionner la consignation", Verser = "Verser l'acompte", Modifier = "Modifier l'écriture", Supprimer = "Supprimer l'écriture";

    private sealed record Ecriture(int Id, int IdMesure, string Mesure, int IdInstance, string Role, string Type, DateTime? Date, DateTime? DateLimite, decimal Montant,
        decimal? Tva, int? Partie, int? Expert, bool Acquitte, string Reference, string Libelle, string Payeur, string Banque, string Titre, int? IdBanque, string Mode);

    private static string Id(int id) => id.ToString(CultureInfo.InvariantCulture);

    /// <summary>Un refus sans écriture : chaque ligne en rouge, un même message dit une fois (deux demandes refusées pour la même raison).</summary>
    private static IssueGeste Refus(List<ChampEnErreur> erreurs, string motif) =>
        erreurs.Count > 0 ? IssueGeste.Refuser(string.Join(" ; ", erreurs.Select(e => e.Message).Distinct()), erreurs) : IssueGeste.Refuser(motif);

    private static async Task<Ecriture?> EcritureAsync(GesteEnCours geste, int id, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT c.CPTME_ID_CPTME, c.CPTME_ID_MSINS, m.MSINS_NUM_MESURE, m.MSINS_ID_INSTN, i.NumeroRole AS INSTN_NUM_ROLE, c.CPTME_TYPE_OPERATION, c.CPTME_DATE, c.CPTME_DATE_LIMITE,
                   CONVERT(decimal(19, 4), ISNULL(c.CPTME_MONTANT_TTC, 0)) AS Montant, CONVERT(decimal(19, 4), c.CPTME_MONTANT_TVA) AS Tva, c.CPTME_ID_PRT, c.CPTME_ID_PRTCP,
                   c.CPTME_ACQUITTE, c.CPTME_REFERENCE_POINTAGE, c.CPTME_LIBELLE, c.CPTME_NOM_TIREUR, c.CPTME_BANQUE_TIREUR, c.CPTME_NUM_TITRE, c.CPTME_ID_BANQU,
                   c.CPTME_MODE_PAIEMENT
            FROM v2.COMPTE_MESURE AS c INNER JOIN v2.MESURE AS m ON m.MSINS_ID_MSINS = c.CPTME_ID_MSINS INNER JOIN pcol.Instance AS i ON i.Id = m.MSINS_ID_INSTN
            WHERE c.CPTME_ID_CPTME = @id
            """, ct, new SqlParameter("@id", id));
        if (!await r.ReadAsync(ct)) return null;
        int? Entier(int i) => r.IsDBNull(i) ? null : r.GetInt32(i);
        return new Ecriture(r.GetInt32(0), r.GetInt32(1), FormeLigne.Texte(r, "MSINS_NUM_MESURE"), r.GetInt32(3), FormeLigne.Texte(r, "INSTN_NUM_ROLE"),
            r.GetString(5).Trim(), FormeLigne.DateDe(r, "CPTME_DATE"), FormeLigne.DateDe(r, "CPTME_DATE_LIMITE"), r.GetDecimal(8), r.IsDBNull(9) ? null : r.GetDecimal(9),
            Entier(10), Entier(11), !r.IsDBNull(12) && r.GetBoolean(12), FormeLigne.Texte(r, "CPTME_REFERENCE_POINTAGE").Trim(), FormeLigne.Texte(r, "CPTME_LIBELLE"),
            FormeLigne.Texte(r, "CPTME_NOM_TIREUR"), FormeLigne.Texte(r, "CPTME_BANQUE_TIREUR"), FormeLigne.Texte(r, "CPTME_NUM_TITRE"), Entier(18),
            FormeLigne.Texte(r, "CPTME_MODE_PAIEMENT").Trim());
    }

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        var ids = EncaissementsExpresso.Ids(geste);
        if (ids is null || ids.Length == 0) return IssueGeste.Refuser("Aucune écriture n'est sélectionnée dans la liste.");
        var ecritures = new List<Ecriture>();
        var erreurs = new List<ChampEnErreur>();
        foreach (var id in ids)
            if (await EcritureAsync(geste, id, ct) is { } e) ecritures.Add(e);
            else erreurs.Add(IssueGeste.Ligne(Id(id), "Cette écriture n'existe plus dans la base du greffe : relisez la liste."));
        if (ecritures.Count == 0) return IssueGeste.Refuser(erreurs[0].Message, erreurs);
        return geste.Demande.Nom switch
        {
            Receptionner => await ReceptionnerAsync(geste, ecritures, erreurs, ct),
            Verser => await VerserAsync(geste, ecritures, erreurs, ct),
            Modifier => await ModifierAsync(geste, ecritures, erreurs, ct),
            Supprimer => await SupprimerAsync(geste, ecritures, erreurs, ct),
            _ => IssueGeste.Refuser($"Geste « {geste.Demande.Nom} » inconnu des écritures des comptes d'expertises : RIG v2 a « {Receptionner} », « {Verser} », " +
                                    $"« {Modifier} » et « {Supprimer} »."),
        };
    }

    private static string? Saisie(GesteEnCours geste, string libelle) => GestesExpertises.Saisie(geste, libelle);

    /// <summary>Les saisies communes : le montant (vide = celui que RIG v2 propose), la date (vide = aujourd'hui), le mode de paiement.</summary>
    private static (decimal? Montant, DateTime? Jour, string? Mode, List<ChampEnErreur> Champs) Communes(GesteEnCours geste, string? modeParDefaut)
    {
        var champs = new List<ChampEnErreur>();
        var montantSaisi = Saisie(geste, EcrivainComptesExpertises.ParamMontant);
        var montant = montantSaisi is null ? null : CriteresConsultation.Montant(montantSaisi);
        if (montantSaisi is not null && (montant is null || montant.Value <= 0m)) champs.Add(new ChampEnErreur(EcrivainComptesExpertises.ParamMontant, "Veuillez saisir un montant valide"));
        var dateSaisie = Saisie(geste, EcrivainComptesExpertises.ParamDate);
        DateTime? jour = dateSaisie is null ? null : CriteresConsultation.Date(dateSaisie);
        if (dateSaisie is not null && jour is null) champs.Add(new ChampEnErreur(EcrivainComptesExpertises.ParamDate, $"La date « {dateSaisie} » n'est pas une date."));
        var mode = (Saisie(geste, EcrivainComptesExpertises.ParamMode) ?? modeParDefaut)?.Split(' ')[0].ToUpperInvariant();
        if (mode is not null && mode is not ("CH" or "VI" or "CB" or "ES" or "REG"))
            champs.Add(new ChampEnErreur(EcrivainComptesExpertises.ParamMode, "Mode de paiement inconnu : CH, VI, CB, ES, REG."));
        return (montant, jour, mode, champs);
    }

    private static string Texte(GesteEnCours geste, string libelle, string actuel, int n) => GestesExpertises.Couper(Saisie(geste, libelle) ?? actuel, n)!;

    // ---- Réceptionner la consignation d'une ou deux demandes (menu « Réceptionner la consignation initiale / complémentaire », « Réceptionner les
    // consignations ... » sur deux lignes : mnuRCI_Click et mnuRCC_Click :1727-1756, lvwDC_MouseDown :1172-1287 -- deux demandes au plus, du même
    // type, aucune acquittée -- -> m_lancerRC :1771-1798 en « CreAssist » -> frmRecConsign.frm m_InitChamps :469-613 (la partie et les champs de la
    // demande, le montant = les demandes moins ce qu'elles ont déjà reçu), CmdValider_Click :308-348 (« Veuillez choisir une partie »,
    // « Veuillez saisir un montant valide »), m_CreateRC :637-714 : RCI pour une DCI, RCC pour une DCC, liée aux demandes (CPTME_ID_CPTME_LIE,
    // CPTME_ID_CPTME_2), sur la banque par défaut ; puis l'évènement de procédure (m_GererEP) et le reçu (chkRecu). Plusieurs mesures cochées :
    // une réception par mesure.
    private static async Task<IssueGeste> ReceptionnerAsync(GesteEnCours geste, List<Ecriture> ecritures, List<ChampEnErreur> erreurs, CancellationToken ct)
    {
        var (montant, jour, modeSaisi, champs) = Communes(geste, null);
        if (champs.Count > 0) return IssueGeste.Refuser([.. champs]);
        var partieSaisie = Saisie(geste, EcrivainComptesExpertises.ParamPartie);
        var recu = Expertises.Coche(Saisie(geste, EcrivainComptesExpertises.ParamRecu));
        var unSeul = ecritures.Count == 1;
        ChampEnErreur Erreur(int id, string champ, string message) => unSeul ? new ChampEnErreur(champ, message) : IssueGeste.Ligne(Id(id), message);
        var banque = await CompteMesure.BanqueDefautAsync(geste, ct);
        var faits = new List<string>();
        var traces = new List<TraceGeste>();
        var editions = new List<EditionGeste>();
        var ecrits = new List<string>();
        foreach (var autre in ecritures.Where(e => !CompteMesure.EstDemande(e.Type)))
            erreurs.Add(IssueGeste.Ligne(Id(autre.Id), $"« {Receptionner} » vaut pour une demande de consignation (DCI ou DCC), pas pour une {CompteMesure.Libelle(autre.Type)}."));
        foreach (var groupe in ecritures.Where(e => CompteMesure.EstDemande(e.Type)).GroupBy(e => e.IdMesure))
        {
            var demandes = groupe.OrderBy(e => e.Date ?? DateTime.MinValue).ThenBy(e => e.Id).ToList();
            if (demandes.Count > 2)
            {
                erreurs.AddRange(demandes.Select(d => IssueGeste.Ligne(Id(d.Id), "Attention, vous ne pouvez pas selectionner plus de deux lignes !")));
                continue;
            }
            if (demandes.Select(d => d.Type).Distinct().Count() > 1)
            {
                erreurs.AddRange(demandes.Select(d => IssueGeste.Ligne(Id(d.Id), "Attention, il ne s'agit pas du même type, on ne peut pas selectionner la ligne en multiselection !")));
                continue;
            }
            var lignes = await CompteMesure.LignesAsync(geste, groupe.Key, ct);
            var reparti = CompteMesure.Repartition(lignes);
            var acquittees = demandes.Where(d => CompteMesure.Acquittee(d.Montant, reparti.GetValueOrDefault(d.Id))).ToList();
            if (acquittees.Count > 0)
            {
                erreurs.AddRange(acquittees.Select(d => IssueGeste.Ligne(Id(d.Id), "Cette demande de consignation est acquittée : RIG v2 ne propose plus de la réceptionner.")));
                continue;
            }
            var premiere = demandes[0];
            var valeur = montant ?? demandes.Sum(d => d.Montant) - demandes.Sum(d => reparti.GetValueOrDefault(d.Id));
            if (valeur <= 0m) { erreurs.Add(Erreur(premiere.Id, EcrivainComptesExpertises.ParamMontant, "Veuillez saisir un montant valide")); continue; }
            // La partie : la saisie, sinon celle de la demande (m_InitChamps :490-492, la première lue par son identifiant).
            CompteMesure.Personne? partie;
            if (partieSaisie is not null)
            {
                var trouvees = await CompteMesure.PartiesAsync(geste, premiere.IdInstance, partieSaisie, ct);
                if (trouvees.Count != 1) { erreurs.Add(Erreur(premiere.Id, EcrivainComptesExpertises.ParamPartie, CompteMesure.PartieInvalide(partieSaisie, premiere.Role, trouvees.Count))); continue; }
                partie = trouvees[0];
            }
            else partie = await CompteMesure.PartieAsync(geste, demandes.MinBy(d => d.Id)!.Partie, ct);
            if (partie is null) { erreurs.Add(Erreur(premiere.Id, EcrivainComptesExpertises.ParamPartie, "Veuillez choisir une partie")); continue; }
            var type = premiere.Type == "DCI" ? "RCI" : "RCC";
            var date = jour is { } j ? GestesExpertises.Horodater(j, geste.Maintenant) : geste.Maintenant;
            var source = demandes.MinBy(d => d.Id)!;
            var idCompte = await geste.InsererAsync("v2.COMPTE_MESURE", "CPTME_ID_CPTME", new Dictionary<string, object?>
            {
                ["CPTME_ID_MSINS"] = premiere.IdMesure, ["CPTME_ID_PRT"] = partie.Id, ["CPTME_DATE"] = date, ["CPTME_MONTANT_TTC"] = valeur, ["CPTME_TYPE_OPERATION"] = type,
                ["CPTME_LIBELLE"] = Texte(geste, EcrivainComptesExpertises.ParamLibelle, source.Libelle, 255),
                ["CPTME_NOM_TIREUR"] = Texte(geste, EcrivainComptesExpertises.ParamPayeur, source.Payeur, 100),
                ["CPTME_BANQUE_TIREUR"] = Texte(geste, EcrivainComptesExpertises.ParamBanque, source.Banque, 100),
                ["CPTME_NUM_TITRE"] = Texte(geste, EcrivainComptesExpertises.ParamTitre, source.Titre, 32),
                ["CPTME_ID_BANQU"] = banque, ["CPTME_ID_CPTME_LIE"] = premiere.Id, ["CPTME_ID_CPTME_2"] = demandes.Count > 1 ? demandes[1].Id : null,
                ["CPTME_MODE_PAIEMENT"] = modeSaisi ?? (source.Mode.Length > 0 ? source.Mode : "CH"), ["CPTME_ACQUITTE"] = false,
            }, ct);
            var (codeEve, idEve) = await CompteMesure.EvenementAsync(geste, premiere.IdMesure, idCompte, type, date, ct);
            if (recu) editions.Add(await CompteMesure.RecuAsync(geste, idCompte, valeur, ct));
            // Ce que la réception acquitte, à la manière de la colonne « Acquittée » relue après elle.
            var apres = CompteMesure.Repartition(await CompteMesure.LignesAsync(geste, premiere.IdMesure, ct));
            var etat = string.Join(", ", demandes.Select(d => $"demande {(d.Type == "DCI" ? "initiale" : "complémentaire")} de {CriteresConsultation.Euros(d.Montant)} " +
                (CompteMesure.Acquittee(d.Montant, apres.GetValueOrDefault(d.Id)) ? "acquittée" : $"reçue pour {CriteresConsultation.Euros(apres.GetValueOrDefault(d.Id))}")));
            traces.Add(new TraceGeste("affaire", $"le compte de la mesure {premiere.Mesure}", Id(idCompte), "a cree", null,
                new { Mesure = premiere.Mesure, Operation = type, Montant = valeur, Partie = partie.Nom, Demandes = demandes.Select(d => d.Id), Banque = banque, Evenement = codeEve, IdEvenement = idEve }));
            ecrits.AddRange(demandes.Select(d => Id(d.Id)));
            faits.Add($"Consignation {(type == "RCI" ? "initiale" : "complémentaire")} de {CriteresConsultation.Euros(valeur)} reçue de {partie.Nom} sur la mesure {premiere.Mesure} " +
                      $"le {GestesExpertises.Jour(date)} ({etat}{(codeEve is { } c ? $" ; évènement {c}" : "")})");
        }
        if (ecrits.Count == 0) return Refus(erreurs, "Aucune consignation n'est réceptionnée.");
        return new IssueGeste.Fait(GestesExpertises.Message(faits, erreurs) + (editions.Count > 0 ? " Le reçu est dans la file des éditions." : ""), [.. traces], [.. ecrits])
            { Editions = [.. editions], Erreurs = [.. erreurs] };
    }

    // ---- Verser l'acompte demandé (menu « Verser l'acompte » d'une demande de versement d'acompte : mnuCreatAcompte_Click :1524-1526 ->
    // m_lancerAcExp("CreAssist", "VA") :1887-1928 -> frmMIAcompteExpert.frm Form_Activate :369-430 et m_InitChamps :465-504 -- l'expert, le
    // montant, le libellé, le payeur, la banque, le titre et le mode de la demande --, CmdValider_Click :304-367 -- au-delà du solde, « Confirmez-
    // vous ? » --, m_Create :528-564 : VA liée à la demande (CPTME_ID_CPTME_LIE), sur la banque par défaut) ; puis l'évènement de procédure.
    private static async Task<IssueGeste> VerserAsync(GesteEnCours geste, List<Ecriture> ecritures, List<ChampEnErreur> erreurs, CancellationToken ct)
    {
        var (montant, jour, modeSaisi, champs) = Communes(geste, null);
        if (champs.Count > 0) return IssueGeste.Refuser([.. champs]);
        var unSeul = ecritures.Count == 1;
        ChampEnErreur Erreur(int id, string champ, string message) => unSeul ? new ChampEnErreur(champ, message) : IssueGeste.Ligne(Id(id), message);
        var malgre = Expertises.Coche(Saisie(geste, CompteMesure.Depassement));
        var banque = await CompteMesure.BanqueDefautAsync(geste, ct);
        var faits = new List<string>();
        var traces = new List<TraceGeste>();
        var ecrits = new List<string>();
        foreach (var dva in ecritures)
        {
            if (dva.Type != "DVA") { erreurs.Add(IssueGeste.Ligne(Id(dva.Id), $"« {Verser} » vaut pour une demande de versement d'acompte (DVA), pas pour une {CompteMesure.Libelle(dva.Type)}.")); continue; }
            var valeur = montant ?? dva.Montant;
            if (valeur <= 0m) { erreurs.Add(Erreur(dva.Id, EcrivainComptesExpertises.ParamMontant, "Veuillez saisir un montant valide")); continue; }
            var t = await CompteMesure.TotauxAsync(geste, dva.IdMesure, ct);
            if (CompteMesure.Avertissement("VA", valeur, t) is { } avertissement && !malgre)
            {
                erreurs.Add(Erreur(dva.Id, CompteMesure.Depassement, CompteMesure.Confirmer(avertissement)));
                continue;
            }
            CompteMesure.Personne? expert;
            if (Saisie(geste, EcrivainComptesExpertises.ParamExpert) is { } saisi)
            {
                var (e, refus) = await CompteMesure.ExpertAsync(geste, dva.IdMesure, dva.Mesure, saisi, ct);
                if (refus is not null) { erreurs.Add(Erreur(dva.Id, EcrivainComptesExpertises.ParamExpert, refus)); continue; }
                expert = e;
            }
            else expert = await CompteMesure.ExpertAsync(geste, dva.Expert, ct);
            var date = jour is { } j ? GestesExpertises.Horodater(j, geste.Maintenant) : geste.Maintenant;
            var idCompte = await geste.InsererAsync("v2.COMPTE_MESURE", "CPTME_ID_CPTME", new Dictionary<string, object?>
            {
                ["CPTME_ID_MSINS"] = dva.IdMesure, ["CPTME_ID_PRTCP"] = expert?.Id, ["CPTME_DATE"] = date, ["CPTME_MONTANT_TTC"] = valeur, ["CPTME_TYPE_OPERATION"] = "VA",
                ["CPTME_LIBELLE"] = Texte(geste, EcrivainComptesExpertises.ParamLibelle, dva.Libelle, 255),
                ["CPTME_NOM_TIREUR"] = Texte(geste, EcrivainComptesExpertises.ParamPayeur, dva.Payeur, 100),
                ["CPTME_BANQUE_TIREUR"] = Texte(geste, EcrivainComptesExpertises.ParamBanque, dva.Banque, 100),
                ["CPTME_NUM_TITRE"] = Texte(geste, EcrivainComptesExpertises.ParamTitre, dva.Titre, 32),
                ["CPTME_ID_BANQU"] = banque, ["CPTME_ID_CPTME_LIE"] = dva.Id, ["CPTME_MODE_PAIEMENT"] = modeSaisi ?? (dva.Mode.Length > 0 ? dva.Mode : "CH"),
                ["CPTME_ACQUITTE"] = false,
            }, ct);
            var (codeEve, _) = await CompteMesure.EvenementAsync(geste, dva.IdMesure, idCompte, "VA", date, ct);
            traces.Add(new TraceGeste("affaire", $"le compte de la mesure {dva.Mesure}", Id(idCompte), "a cree", null,
                new { Mesure = dva.Mesure, Operation = "VA", Montant = valeur, Expert = expert?.Nom, Demande = dva.Id, Banque = banque, Evenement = codeEve }));
            ecrits.Add(Id(dva.Id));
            faits.Add($"Acompte de {CriteresConsultation.Euros(valeur)} versé{(expert is null ? "" : $" à {expert.Nom}")} sur la mesure {dva.Mesure} le {GestesExpertises.Jour(date)}" +
                      (codeEve is { } c ? $" (évènement {c})" : ""));
        }
        if (ecrits.Count == 0) return Refus(erreurs, "Aucun acompte n'est versé.");
        return new IssueGeste.Fait(GestesExpertises.Message(faits, erreurs), [.. traces], [.. ecrits]) { Erreurs = [.. erreurs] };
    }

    // ---- Modifier une écriture (le double clic de chaque cadre et les menus « Modifier ... », lvwDC_DblClick :1135-1148, lvwOP_DblClick
    // :1289-1303, lvwRC_DblClick :1327-1355), la fenêtre de son type en « Modif » : ses champs pré-remplis de l'écriture -- un champ laissé vide
    // garde sa valeur --, mêmes contrôles qu'à la création, puis l'UPDATE de RIG v2 :
    //   DCI, DCC : frmDemConsign.frm cmdValider_Click :289-353 (une autre DCI de la même partie : m_RefusDCI), m_ModifDC :528-543 ;
    //   RCI, RCC : frmRecConsign.frm CmdValider_Click :308-348, m_ModifRC :716-741 (la banque par défaut, le mode) ;
    //   TAXE* : frmTaxation.frm m_Modif :368-395 (la TVA recalculée si le TTC change, le type recalculé) ;
    //   OP : frmOrdrePaiement.frm m_Modif :381-405 ; DVA : frmDVA.frm m_Modif :341-357 ;
    //   VA, PFE* : frmMIAcompteExpert.frm m_Modif :566-596 (un paiement redevient « PFE ») ;
    //   DECONS : frmMIDeconsignation.frm m_Modif :494-514 ; DEBIT, CREDIT : frmExpAutres.frm m_Modif :506-526.
    // Une écriture pointée ne se modifie pas (BloquerModif : « Ecriture pointée - non modifiable »). Les « Confirmez-vous ? » portent sur le compte
    // sans l'écriture modifiée (Form_Activate en « Modif »). RIG v2 n'écrit aucun évènement de procédure pour une modification (m_GererEP ne
    // traite que « C » et « S »).
    private static async Task<IssueGeste> ModifierAsync(GesteEnCours geste, List<Ecriture> ecritures, List<ChampEnErreur> erreurs, CancellationToken ct)
    {
        var (montant, jour, modeSaisi, champs) = Communes(geste, null);
        var tvaSaisie = Saisie(geste, EcrivainComptesExpertises.ParamTva);
        var tva = tvaSaisie is null ? null : CriteresConsultation.Montant(tvaSaisie);
        if (tvaSaisie is not null && (tva is null || tva.Value < 0m)) champs.Add(new ChampEnErreur(EcrivainComptesExpertises.ParamTva, "La TVA est un montant."));
        var limiteSaisie = Saisie(geste, EcrivainComptesExpertises.ParamDateLimite);
        var limite = limiteSaisie is null ? null : CriteresConsultation.Date(limiteSaisie);
        if (limiteSaisie is not null && limite is null) champs.Add(new ChampEnErreur(EcrivainComptesExpertises.ParamDateLimite, $"La date « {limiteSaisie} » n'est pas une date."));
        var sensSaisi = Saisie(geste, EcrivainComptesExpertises.ParamSens);
        var sens = sensSaisi switch
        {
            null => null,
            var s when s.StartsWith("D", StringComparison.OrdinalIgnoreCase) => "DEBIT",
            var s when s.StartsWith("C", StringComparison.OrdinalIgnoreCase) => "CREDIT",
            _ => "?",
        };
        if (sens == "?") champs.Add(new ChampEnErreur(EcrivainComptesExpertises.ParamSens, "Le sens est « Débit » ou « Crédit »."));
        (int Id, string Code)? banqueChoisie = null;
        if (Saisie(geste, EcrivainComptesExpertises.ParamBanqueExpertise) is { } code)
        {
            banqueChoisie = await Expertises.BanqueAsync(geste.Base, geste.Transaction, code, ct);
            if (banqueChoisie is null) champs.Add(new ChampEnErreur(EcrivainComptesExpertises.ParamBanqueExpertise, $"Aucune banque d'expertise « {code} »."));
        }
        var acquitteeSaisie = Saisie(geste, EcrivainComptesExpertises.ParamAcquittee) is { } a ? CriteresConsultation.OuiNon(a) : null;
        if (champs.Count > 0) return IssueGeste.Refuser([.. champs]);
        var partieSaisie = Saisie(geste, EcrivainComptesExpertises.ParamPartie);
        var expertSaisi = Saisie(geste, EcrivainComptesExpertises.ParamExpert);
        var malgre = Expertises.Coche(Saisie(geste, CompteMesure.Depassement));
        var unSeul = ecritures.Count == 1;
        ChampEnErreur Erreur(int id, string champ, string message) => unSeul ? new ChampEnErreur(champ, message) : IssueGeste.Ligne(Id(id), message);
        var banqueDefaut = await CompteMesure.BanqueDefautAsync(geste, ct);
        var faits = new List<string>();
        var traces = new List<TraceGeste>();
        var ecrits = new List<string>();
        foreach (var e in ecritures)
        {
            if (e.Reference.Length > 0) { erreurs.Add(IssueGeste.Ligne(Id(e.Id), $"Ecriture pointée - non modifiable (pointée « {e.Reference} »).")); continue; }
            var avecPartie = CompteMesure.EstDemande(e.Type) || e.Type is "RCI" or "RCC" or "DECONS" or "OP";
            var avecExpert = CompteMesure.EstTaxation(e.Type) || CompteMesure.EstPaiement(e.Type) || e.Type is "OP" or "DVA" or "VA";
            var avecTireur = e.Type is "RCI" or "RCC" or "VA" or "DECONS" or "DEBIT" or "CREDIT" || CompteMesure.EstPaiement(e.Type);
            var valeur = montant ?? e.Montant;
            if (valeur <= 0m) { erreurs.Add(Erreur(e.Id, EcrivainComptesExpertises.ParamMontant, "Veuillez saisir un montant valide")); continue; }
            var date = jour is { } j ? GestesExpertises.Horodater(j, e.Date ?? geste.Maintenant) : e.Date;
            var set = new Dictionary<string, object?> { ["CPTME_DATE"] = date, ["CPTME_MONTANT_TTC"] = valeur };
            CompteMesure.Personne? partie = null, expert = null;
            if (avecPartie)
            {
                if (partieSaisie is not null)
                {
                    var trouvees = await CompteMesure.PartiesAsync(geste, e.IdInstance, partieSaisie, ct);
                    if (trouvees.Count != 1) { erreurs.Add(Erreur(e.Id, EcrivainComptesExpertises.ParamPartie, CompteMesure.PartieInvalide(partieSaisie, e.Role, trouvees.Count))); continue; }
                    partie = trouvees[0];
                }
                else partie = await CompteMesure.PartieAsync(geste, e.Partie, ct);
                if (partie is null) { erreurs.Add(Erreur(e.Id, EcrivainComptesExpertises.ParamPartie, "Veuillez selectionner une partie valide")); continue; }
                set["CPTME_ID_PRT"] = partie.Id;
            }
            if (avecExpert)
            {
                if (expertSaisi is not null)
                {
                    var (x, refus) = await CompteMesure.ExpertAsync(geste, e.IdMesure, e.Mesure, expertSaisi, ct);
                    if (refus is not null) { erreurs.Add(Erreur(e.Id, EcrivainComptesExpertises.ParamExpert, refus)); continue; }
                    expert = x;
                }
                else expert = await CompteMesure.ExpertAsync(geste, e.Expert, ct);
                set["CPTME_ID_PRTCP"] = expert?.Id;
            }
            var type = e.Type;
            var t = CompteMesure.Sans(await CompteMesure.TotauxAsync(geste, e.IdMesure, ct), e.Type, e.Montant);
            if (e.Type == "DCI" && partie is not null)
            {
                await using var r = await geste.LireAsync("""
                    SELECT COUNT(*) FROM v2.COMPTE_MESURE WHERE CPTME_ID_CPTME <> @id AND CPTME_ID_MSINS = @m AND CPTME_ID_PRT = @p AND CPTME_TYPE_OPERATION = 'DCI'
                    """, ct, new SqlParameter("@id", e.Id), new SqlParameter("@m", e.IdMesure), new SqlParameter("@p", partie.Id));
                await r.ReadAsync(ct);
                if (r.GetInt32(0) > 0) { erreurs.Add(Erreur(e.Id, EcrivainComptesExpertises.ParamPartie, "Il existe déjà une demande de consignation pour cette mesure et cette partie.")); continue; }
            }
            if (CompteMesure.EstDemande(e.Type))
            {
                set["CPTME_DATE_LIMITE"] = limite is { } l ? GestesExpertises.Horodater(l, e.DateLimite ?? geste.Maintenant) : e.DateLimite;
                set["CPTME_ACQUITTE"] = acquitteeSaisie ?? e.Acquitte;
            }
            else if (CompteMesure.EstTaxation(e.Type))
            {
                set["CPTME_MONTANT_TVA"] = tva ?? (valeur != e.Montant ? CompteMesure.Tva(valeur, date ?? geste.Maintenant) : e.Tva);
                type = CompteMesure.TypeTaxation(t.Taxes + valeur, t.Receptions);
                set["CPTME_TYPE_OPERATION"] = type;
            }
            else if (e.Type is "DEBIT" or "CREDIT")
            {
                type = sens ?? e.Type;
                set["CPTME_TYPE_OPERATION"] = type;
                set["CPTME_ID_BANQU"] = banqueChoisie?.Id ?? e.IdBanque;
                set["CPTME_MODE_PAIEMENT"] = modeSaisi ?? (e.Mode.Length > 0 ? e.Mode : "CH");
            }
            else if (e.Type is "VA" || CompteMesure.EstPaiement(e.Type))
            {
                type = e.Type == "VA" ? "VA" : "PFE";
                set["CPTME_TYPE_OPERATION"] = type;
                set["CPTME_ID_BANQU"] = banqueDefaut;
                set["CPTME_MODE_PAIEMENT"] = modeSaisi ?? (e.Mode.Length > 0 ? e.Mode : "CH");
            }
            else if (e.Type is "RCI" or "RCC")
            {
                set["CPTME_ID_BANQU"] = banqueDefaut;
                set["CPTME_MODE_PAIEMENT"] = modeSaisi ?? (e.Mode.Length > 0 ? e.Mode : "CH");
            }
            else if (e.Type == "DECONS") set["CPTME_ID_BANQU"] = banqueDefaut;
            if (avecTireur)
            {
                set["CPTME_LIBELLE"] = Texte(geste, EcrivainComptesExpertises.ParamLibelle, e.Libelle, 255);
                set["CPTME_NOM_TIREUR"] = Texte(geste, EcrivainComptesExpertises.ParamPayeur, e.Payeur, 100);
                set["CPTME_BANQUE_TIREUR"] = Texte(geste, EcrivainComptesExpertises.ParamBanque, e.Banque, 100);
                set["CPTME_NUM_TITRE"] = Texte(geste, EcrivainComptesExpertises.ParamTitre, e.Titre, 32);
            }
            if (CompteMesure.Avertissement(CompteMesure.EstPaiement(type) ? "PFE" : type, valeur, t) is { } avertissement && !malgre)
            {
                erreurs.Add(Erreur(e.Id, CompteMesure.Depassement, CompteMesure.Confirmer(avertissement)));
                continue;
            }
            var colonnes = set.Keys.ToList();
            await geste.EcrireAsync($"UPDATE v2.COMPTE_MESURE SET {string.Join(", ", colonnes.Select((c, n) => $"{c} = @v{n}"))} WHERE CPTME_ID_CPTME = @id", ct,
                [.. colonnes.Select((c, n) => new SqlParameter($"@v{n}", set[c] ?? DBNull.Value)), new SqlParameter("@id", e.Id)]);
            traces.Add(new TraceGeste("affaire", $"le compte de la mesure {e.Mesure}", Id(e.Id), "a modifie",
                new { Operation = e.Type, Montant = e.Montant, e.Date, e.Partie, e.Expert }, new { Operation = type, Montant = valeur, Date = date, Partie = partie?.Nom, Expert = expert?.Nom }));
            ecrits.Add(Id(e.Id));
            faits.Add($"Écriture modifiée sur la mesure {e.Mesure} : {CompteMesure.Libelle(type)} de {CriteresConsultation.Euros(valeur)}" +
                      (date is { } d ? $" le {GestesExpertises.Jour(d)}" : "") + (type != e.Type ? $" ({e.Type} devient {type})" : $" ({type})"));
        }
        if (ecrits.Count == 0) return Refus(erreurs, "Aucune écriture n'est modifiée.");
        return new IssueGeste.Fait(GestesExpertises.Message(faits, erreurs), [.. traces], [.. ecrits]) { Erreurs = [.. erreurs] };
    }

    // ---- Supprimer une écriture (les menus « Supprimer ... » de chaque cadre -> m_SupprimerLigne :2123-2159) : refusée si une autre écriture la
    // désigne (« Vous ne pouvez pas supprimer cette ligne, car il y a une ligne dans l'état de la mesure. », CPTME_ID_CPTME_LIE ou _2) ; une
    // écriture pointée n'a pas ce menu (lvwRC_MouseDown :1357-1510). Puis UPDATE EVENEMENT_PROCEDURE SET EVNPR_ID_CPTME = NULL et
    // EVNPR_ID_CPTME_LIE = NULL, DELETE COMPTE_MESURE. L'évènement de procédure reste, détaché : m_GererEP (« S », :906-911) le cherche par
    // EVNPR_ID_CPTME, que RIG v2 vient de vider.
    private static async Task<IssueGeste> SupprimerAsync(GesteEnCours geste, List<Ecriture> ecritures, List<ChampEnErreur> erreurs, CancellationToken ct)
    {
        var evenementLie = (await EditionsV2.ColonnesAsync(geste, "pcol.Evenement", ct)).Contains("IdOperationMesureLiee");
        var faits = new List<string>();
        var traces = new List<TraceGeste>();
        var ecrits = new List<string>();
        foreach (var e in ecritures)
        {
            if (e.Reference.Length > 0) { erreurs.Add(IssueGeste.Ligne(Id(e.Id), $"Ecriture pointée - non modifiable (pointée « {e.Reference} ») : RIG v2 ne propose pas de la supprimer.")); continue; }
            await using (var r = await geste.LireAsync("SELECT COUNT(*) FROM v2.COMPTE_MESURE WHERE CPTME_ID_CPTME_LIE = @id OR CPTME_ID_CPTME_2 = @id", ct, new SqlParameter("@id", e.Id)))
            {
                await r.ReadAsync(ct);
                if (r.GetInt32(0) > 0) { erreurs.Add(IssueGeste.Ligne(Id(e.Id), "Vous ne pouvez pas supprimer cette ligne, car il y a une ligne dans l'état de la mesure.")); continue; }
            }
            await geste.EcrireAsync("UPDATE pcol.Evenement SET IdOperationMesure = NULL WHERE IdOperationMesure = @id", ct, new SqlParameter("@id", e.Id));
            if (evenementLie)
                await geste.EcrireAsync("UPDATE pcol.Evenement SET IdOperationMesureLiee = NULL WHERE IdOperationMesureLiee = @id", ct, new SqlParameter("@id", e.Id));
            await geste.EcrireAsync("DELETE FROM v2.COMPTE_MESURE WHERE CPTME_ID_CPTME = @id", ct, new SqlParameter("@id", e.Id));
            traces.Add(new TraceGeste("affaire", $"le compte de la mesure {e.Mesure}", Id(e.Id), "a supprime",
                new { Operation = e.Type, e.Montant, e.Date, e.Partie, e.Expert }, null));
            ecrits.Add(Id(e.Id));
            faits.Add($"Écriture supprimée de la mesure {e.Mesure} : {CompteMesure.Libelle(e.Type)} de {CriteresConsultation.Euros(e.Montant)} ({e.Type})");
        }
        if (ecrits.Count == 0) return Refus(erreurs, "Aucune écriture n'est supprimée.");
        return new IssueGeste.Fait(GestesExpertises.Message(faits, erreurs), [.. traces], [.. ecrits]) { Erreurs = [.. erreurs] };
    }
}

/// <summary>« Rapprochement des expertises » (PROC_EXPERTERB) : pointer, dépointer, éditer l'état de rapprochement.</summary>
internal sealed class EcrivainRapprochementExpertises : IEcrivainEcran
{
    public string Procedure => "PROC_EXPERTERB";
    public string Ecran => "Rapprochement des expertises";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    internal const string Pointer = "Pointer", Depointer = "Dépointer", Editer = "Éditer l'état de rapprochement";
    internal const string ParamReference = "Référence de pointage", ParamDate = "Date de pointage", ParamMois = "Mois de l'état",
                          ParamBanque = "Banque", ParamEcritures = "Écritures";

    private sealed record Ecriture(int Id, int? Banque, string Type, decimal Montant, string? Reference, DateTime? Pointage, string Mesure);

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (geste.Demande.Nom is not (Pointer or Depointer or Editer))
            return IssueGeste.Refuser($"Geste « {geste.Demande.Nom} » inconnu du rapprochement des expertises : RIG v2 a « {Pointer} », « {Depointer} » et « {Editer} ».");
        if (geste.Demande.Nom == Editer) return await EditerAsync(geste, ct);
        var ids = EncaissementsExpresso.Ids(geste);
        if (ids is null || ids.Length == 0) return IssueGeste.Refuser("Aucune écriture n'est cochée dans la liste.");
        var erreurs = new List<ChampEnErreur>();
        string? reference = null;
        DateTime date = geste.Maintenant.Date;
        if (geste.Demande.Nom == Pointer)
        {
            reference = GestesExpertises.Saisie(geste, ParamReference);
            if (reference is null) erreurs.Add(new ChampEnErreur(ParamReference, "Référence de pointage absente. Veuillez choisir ou saisir une référence de pointage."));
            else if (reference.Length > 255) erreurs.Add(new ChampEnErreur(ParamReference, "La référence de pointage : 255 caractères au plus."));
            if (GestesExpertises.Saisie(geste, ParamDate) is { } d)
            {
                if (CriteresConsultation.Date(d) is { } lue) date = lue.Date;
                else erreurs.Add(new ChampEnErreur(ParamDate, $"La date « {d} » n'est pas une date."));
            }
            if (erreurs.Count > 0) return IssueGeste.Refuser([.. erreurs]);
        }
        var traces = new List<TraceGeste>();
        var faits = new List<string>();
        var ecrits = new List<string>();
        foreach (var id in ids)
        {
            Ecriture? e = null;
            await using (var r = await geste.LireAsync("""
                SELECT c.CPTME_ID_CPTME, c.CPTME_ID_BANQU, c.CPTME_TYPE_OPERATION, ISNULL(c.CPTME_MONTANT_TTC, 0), c.CPTME_REFERENCE_POINTAGE, c.CPTME_DATE_POINTAGE, m.MSINS_NUM_MESURE
                FROM v2.COMPTE_MESURE AS c WITH (UPDLOCK) INNER JOIN v2.MESURE AS m ON m.MSINS_ID_MSINS = c.CPTME_ID_MSINS WHERE c.CPTME_ID_CPTME = @id
                """, ct, new SqlParameter("@id", id)))
                if (await r.ReadAsync(ct))
                    e = new Ecriture(r.GetInt32(0), r.IsDBNull(1) ? null : r.GetInt32(1), r.GetString(2), r.GetDecimal(3), r.IsDBNull(4) ? null : r.GetString(4),
                        r.IsDBNull(5) ? null : r.GetDateTime(5), FormeLigne.Texte(r, "MSINS_NUM_MESURE"));
            var cle = id.ToString(CultureInfo.InvariantCulture);
            if (e is null) { erreurs.Add(IssueGeste.Ligne(cle, "Cette écriture n'existe plus dans la base du greffe : relisez la liste.")); continue; }
            // Un double clic sur une écriture déjà pointée la dépointe (:399-403) ; « Pointer » ne vise que les non pointées, « Dépointer » les pointées.
            if (geste.Demande.Nom == Pointer && e.Pointage is not null) { erreurs.Add(IssueGeste.Ligne(cle, $"Cette écriture est déjà pointée (« {e.Reference} ») : dépointez-la d'abord.")); continue; }
            if (geste.Demande.Nom == Depointer && e.Pointage is null && e.Reference is null) { erreurs.Add(IssueGeste.Ligne(cle, "Cette écriture n'est pas pointée.")); continue; }
            if (geste.Demande.Nom == Pointer)
                await geste.EcrireAsync("UPDATE v2.COMPTE_MESURE SET CPTME_REFERENCE_POINTAGE = @ref, CPTME_DATE_POINTAGE = @date WHERE CPTME_ID_CPTME = @id", ct,
                    new SqlParameter("@ref", reference), new SqlParameter("@date", date), new SqlParameter("@id", id));
            else
                await geste.EcrireAsync("UPDATE v2.COMPTE_MESURE SET CPTME_REFERENCE_POINTAGE = NULL, CPTME_DATE_POINTAGE = NULL WHERE CPTME_ID_CPTME = @id", ct,
                    new SqlParameter("@id", id));
            traces.Add(new TraceGeste("affaire", $"l'écriture {e.Type} de la mesure {e.Mesure}", cle, "a modifie",
                new { Reference = e.Reference, Pointage = e.Pointage }, geste.Demande.Nom == Pointer ? new { Reference = reference, Pointage = (DateTime?)date } : new { Reference = (string?)null, Pointage = (DateTime?)null }));
            ecrits.Add(cle);
            faits.Add($"{e.Type} de {CriteresConsultation.Euros(e.Montant)} (mesure {e.Mesure})");
        }
        if (ecrits.Count == 0) return GestesExpertises.Refus(erreurs, "Aucune écriture n'est modifiée.");
        var verbe = geste.Demande.Nom == Pointer ? $"pointée{(ecrits.Count > 1 ? "s" : "")} « {reference} » le {GestesExpertises.Jour(date)}" : $"dépointée{(ecrits.Count > 1 ? "s" : "")}";
        return new IssueGeste.Fait($"{ecrits.Count} écriture{(ecrits.Count > 1 ? "s" : "")} {verbe} : {string.Join(", ", faits)}." +
                                   (erreurs.Count > 0 ? $" {erreurs.Count} refusée{(erreurs.Count > 1 ? "s" : "")}, en rouge." : ""), [.. traces], [.. ecrits]) { Erreurs = [.. erreurs] };
    }

    // ---- L'état de rapprochement (cmdEdition_Click :464-513), arrêté au dernier jour du mois choisi, sur la banque des lignes ou du critère.
    private async Task<IssueGeste> EditerAsync(GesteEnCours geste, CancellationToken ct)
    {
        var moisSaisi = GestesExpertises.Saisie(geste, ParamMois);
        var mois = moisSaisi is null ? geste.Maintenant.Date : CriteresConsultation.Date(moisSaisi);
        if (mois is null) return IssueGeste.Refuser(new ChampEnErreur(ParamMois, $"La date « {moisSaisi} » n'est pas une date."));
        var arrete = new DateTime(mois.Value.Year, mois.Value.Month, 1).AddMonths(1).AddDays(-1);   // m_RenvoyerDernierJourDuMois
        // La banque : celle du critère (Banque), sinon celle de la première écriture cochée, sinon la banque par défaut.
        (int Id, string Code)? banque = null;
        if (GestesExpertises.Saisie(geste, ParamBanque) is { } code)
        {
            banque = await Expertises.BanqueAsync(geste.Base, geste.Transaction, code, ct);
            if (banque is null) return IssueGeste.Refuser(new ChampEnErreur(ParamBanque, $"Aucune banque d'expertise « {code} »."));
        }
        else if (EncaissementsExpresso.Ids(geste) is { Length: > 0 } ids)
        {
            await using var r = await geste.LireAsync("SELECT b.BNQEX_ID_BNQEX, b.BNQEX_CODE FROM v2.COMPTE_MESURE AS c INNER JOIN v2.BANQUE_EXPERTISE AS b ON b.BNQEX_ID_BNQEX = c.CPTME_ID_BANQU WHERE c.CPTME_ID_CPTME = @id",
                ct, new SqlParameter("@id", ids[0]));
            if (await r.ReadAsync(ct)) banque = (r.GetInt32(0), r.GetString(1));
        }
        banque ??= await Expertises.BanqueAsync(geste.Base, geste.Transaction, null, ct);
        if (banque is null) return IssueGeste.Refuser("Aucune banque d'expertise n'a été trouvée dans votre base de données. Veuillez paramètrer vos banques d'expertises.");
        var ecritures = GestesExpertises.Saisie(geste, ParamEcritures) ?? "Non pointées";
        // Les soldes (GetSoldeExpertises :224-266) : comptable à l'arrêté, bancaire = les écritures pointées ; le relevé (:471) = le solde bancaire
        // + les débits non pointés - les crédits non pointés de la banque.
        decimal soldeCompta, soldeBancaire, debitsNp, creditsNp;
        int n;
        await using (var r = await geste.LireAsync($"""
            SELECT ISNULL(SUM(CASE WHEN CPTME_TYPE_OPERATION IN ({Expertises.Credits}) AND CPTME_DATE <= @arreteSoir THEN ROUND(CPTME_MONTANT_TTC, 2)
                                   WHEN CPTME_TYPE_OPERATION IN ({Expertises.Debits}) AND CPTME_DATE <= @arreteSoir THEN -ROUND(CPTME_MONTANT_TTC, 2) END), 0),
                   ISNULL(SUM(CASE WHEN CPTME_DATE_POINTAGE IS NOT NULL AND CPTME_TYPE_OPERATION IN ({Expertises.Credits}) THEN ROUND(CPTME_MONTANT_TTC, 2)
                                   WHEN CPTME_DATE_POINTAGE IS NOT NULL AND CPTME_TYPE_OPERATION IN ({Expertises.Debits}) THEN -ROUND(CPTME_MONTANT_TTC, 2) END), 0),
                   ISNULL(SUM(CASE WHEN CPTME_DATE_POINTAGE IS NULL AND CPTME_TYPE_OPERATION IN ({Expertises.Debits}) THEN CPTME_MONTANT_TTC END), 0),
                   ISNULL(SUM(CASE WHEN CPTME_DATE_POINTAGE IS NULL AND CPTME_TYPE_OPERATION IN ({Expertises.Credits}) THEN CPTME_MONTANT_TTC END), 0),
                   COUNT(CASE WHEN CPTME_DATE <= @arreteSoir AND CPTME_TYPE_OPERATION IN ({Expertises.Credits}, {Expertises.Debits})
                               AND (@mode = 'T' OR (@mode = 'N' AND (CPTME_DATE_POINTAGE > @arreteSoir OR CPTME_DATE_POINTAGE IS NULL)) OR (@mode = 'P' AND CPTME_DATE_POINTAGE <= @arreteSoir)) THEN 1 END)
            FROM v2.COMPTE_MESURE WHERE CPTME_ID_BANQU = @banque
            """, ct, new SqlParameter("@arreteSoir", arrete.AddHours(23).AddMinutes(59).AddSeconds(59)), new SqlParameter("@banque", banque.Value.Id),
            new SqlParameter("@mode", ecritures.StartsWith("Non", StringComparison.OrdinalIgnoreCase) ? "N" : ecritures.StartsWith("Point", StringComparison.OrdinalIgnoreCase) ? "P" : "T")))
        {
            await r.ReadAsync(ct);
            (soldeCompta, soldeBancaire, debitsNp, creditsNp, n) = (r.GetDecimal(0), r.GetDecimal(1), r.GetDecimal(2), r.GetDecimal(3), r.GetInt32(4));
        }
        var releve = soldeBancaire + debitsNp - creditsNp;
        var soir = $"CONVERT(DATETIME,'{arrete:yyyy-MM-dd} 23:59:59',102)";
        var montant = (decimal m) => m.ToString("0.00", CultureInfo.InvariantCulture);
        var requete = $"SELECT {montant(soldeCompta)} as SoldeCompta,CPTME_DATE, MSINS_NUM_MESURE, CPTME_TYPE_OPERATION, CPTME_MONTANT_TTC, CPTME_LIBELLE, isnull(CPTME_NUM_TITRE,' '), CPTME_ID_CPTME, " +
                      $"{montant(releve)} as SoldeReleve, CPTME_DATE_POINTAGE, {soir} as DateArret, CPTME_REFERENCE_POINTAGE, PRT_NOM, PRTCP_NOM" +
                      " FROM COMPTE_MESURE INNER JOIN MESURE ON CPTME_ID_MSINS = MSINS_ID_MSINS LEFT OUTER JOIN PARTIE ON CPTME_ID_PRT = PRT_ID_PRT LEFT OUTER JOIN PARTICIPANT ON CPTME_ID_PRTCP = PRTCP_ID_PRTCP" +
                      $" WHERE CPTME_ID_BANQU = '{banque.Value.Id}' and CPTME_DATE <= {soir}" +
                      " AND (CPTME_TYPE_OPERATION IN ('DECONS', 'PFEINF', 'PFEEGA', 'PFESUP', 'PFE', 'VA','DEBIT','RCI', 'RCC','CREDIT')) " +
                      (ecritures.StartsWith("Non", StringComparison.OrdinalIgnoreCase) ? $"and (CPTME_DATE_POINTAGE > {soir} or CPTME_DATE_POINTAGE IS NULL)"
                       : ecritures.StartsWith("Point", StringComparison.OrdinalIgnoreCase) ? $"and CPTME_DATE_POINTAGE <= {soir}" : "") +
                      " order by CPTME_DATE,MSINS_NUM_MESURE,CPTME_ID_CPTME";
        var titre = $"ETAT DE RAPPROCHEMENTDES EXPERTISES\nBANQUE {banque.Value.Code}";
        var (idEdition, edition) = await GestesExpertises.PoserAsync(geste, "EXPERTERB", titre, "Expresso_ERBExpert.rpt", requete, n, releve, ct);
        var cle = idEdition.ToString(CultureInfo.InvariantCulture);
        return new IssueGeste.Fait($"État de rapprochement des expertises de la banque {banque.Value.Code} arrêté au {GestesExpertises.Jour(arrete)} : solde comptable " +
                                   $"{CriteresConsultation.Euros(soldeCompta)}, solde du relevé {CriteresConsultation.Euros(releve)}, {n} écriture{(n > 1 ? "s" : "")} ; placé dans la file des éditions.",
            [new TraceGeste("demande", $"l'état de rapprochement des expertises (banque {banque.Value.Code})", cle, "a cree", null,
                new { Etat = "Expresso_ERBExpert.rpt", Arrete = arrete, SoldeCompta = soldeCompta, SoldeReleve = releve, Ecritures = n })], [.. geste.Demande.Ids]) { Editions = [edition] };
    }
}

/// <summary>« Éditions des expertises » (PROC_EXPERTBALANCE) : « Imprimer » pose la balance, le journal ou le grand livre des critères.</summary>
internal sealed class EcrivainEditionsExpertises : IEcrivainEcran
{
    public string Procedure => "PROC_EXPERTBALANCE";
    public string Ecran => "Éditions des expertises";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    internal const string Imprimer = "Imprimer";

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (geste.Demande.Nom != Imprimer) return IssueGeste.Refuser($"Geste « {geste.Demande.Nom} » inconnu des éditions des expertises : RIG v2 n'a que « {Imprimer} ».");
        var valeurs = new RechercheEcran(null, geste.Demande.Valeurs);
        var edition = valeurs.Critere(LecteurEditionsExpertises.CritereEdition) ?? LecteurEditionsExpertises.Balance;
        if (edition is not (LecteurEditionsExpertises.Balance or LecteurEditionsExpertises.Journal or LecteurEditionsExpertises.GrandLivre))
            return IssueGeste.Refuser(new ChampEnErreur(LecteurEditionsExpertises.CritereEdition, "« Édition » : Balance, Journal ou Grand livre."));
        // « La date de fin ne peut pas être inférieure à la date de début. » (:20-25 : la fin avant le 1er du mois du début).
        var bornes = (valeurs.Critere(LecteurEditionsExpertises.CriterePeriode) ?? "").Split('|');
        if (CriteresConsultation.Date(bornes[0]) is { } du0 && CriteresConsultation.Date(bornes.Length > 1 ? bornes[1] : null) is { } au0 && au0 < new DateTime(du0.Year, du0.Month, 1))
            return IssueGeste.Refuser(new ChampEnErreur(LecteurEditionsExpertises.CriterePeriode, "La date de fin ne peut pas être inférieure à la date de début. Veuillez vérifier la période saisie."));
        if (await LecteurEditionsExpertises.ChoixAsync(geste.Base, geste.Transaction, valeurs, geste.Maintenant, ct) is not { } c)
            return IssueGeste.Refuser(new ChampEnErreur(LecteurEditionsExpertises.CritereBanque, $"Aucune banque d'expertise « {valeurs.Critere(LecteurEditionsExpertises.CritereBanque)} »."));
        // Toutes les lignes des critères (l'écran s'arrête au plafond) : les volumes de l'état.
        var (lecture, parametres) = LecteurEditionsExpertises.Lecture(c, null, int.MaxValue);
        int n = 0;
        decimal total = 0m;
        await using (var r = await geste.LireAsync(lecture, ct, parametres))
            while (await r.ReadAsync(ct))
            {
                n++;
                total += edition == LecteurEditionsExpertises.Balance
                    ? (CriteresConsultation.Decimal(r, "SoldePrec") ?? 0m) + (CriteresConsultation.Decimal(r, "Credit") ?? 0m) - (CriteresConsultation.Decimal(r, "Debit") ?? 0m)
                    : (Expertises.EstCredit(FormeLigne.Texte(r, "CPTME_TYPE_OPERATION")) ? 1 : -1) * (CriteresConsultation.Decimal(r, "CPTME_MONTANT_TTC") ?? 0m);
            }
        var banque = c.Banque != 0 ? $" (Banque {c.CodeBanque})" : "";
        var francais = CultureInfo.GetCultureInfo("fr-FR");
        string Long(DateTime d) => d.ToString("dd MMMM yyyy", francais);
        var (titre, rpt) = edition switch
        {
            LecteurEditionsExpertises.Journal => ($"Journal des expertises{banque} entre le {Long(c.Du)} et le {Long(c.Au)}", "JournalExpertises.rpt"),
            LecteurEditionsExpertises.GrandLivre => ($"Grand Livre des expertises{banque} du {Long(c.Du)} au {Long(c.Au)}", "Expresso_ExpertiseGL.rpt"),
            _ => ($"Balance des expertises{banque}\ndu {Long(c.Du)} au {Long(c.Au)}", "Expresso_ExpertBalance.rpt"),
        };
        var requete = RequeteV2(c, lecture);
        var (idEdition, ed) = await GestesExpertises.PoserAsync(geste, "EXPERTBALANCE", titre, rpt, requete, n, total, ct);
        var cle = idEdition.ToString(CultureInfo.InvariantCulture);
        return new IssueGeste.Fait($"{titre.Replace('\n', ' ')} : {n} ligne{(n > 1 ? "s" : "")}, {CriteresConsultation.Euros(total)}, placé dans la file des éditions.",
            [new TraceGeste("demande", $"l'édition « {titre.Replace('\n', ' ')} »", cle, "a cree", null, new { Etat = rpt, Lignes = n, Total = total })], [cle]) { Editions = [ed] };
    }

    /// <summary>La requête de l'état aux noms de table de RIG v2 (sans schéma) : celle des lignes relues, sans plafond ni paramètre.</summary>
    private static string RequeteV2(LecteurEditionsExpertises.Choix c, string lecture)
    {
        string D(DateTime d) => $"'{d:yyyy-MM-dd HH:mm:ss}'";
        return lecture.Replace("TOP (@plafond) ", "", StringComparison.Ordinal).Replace(", COUNT(*) OVER () AS Total", "", StringComparison.Ordinal)
            .Replace("v2.", "", StringComparison.Ordinal).Replace("/*texte*/", "", StringComparison.Ordinal)
            .Replace("@du", D(c.Du), StringComparison.Ordinal).Replace("@auSoir", D(c.Au.AddHours(23).AddMinutes(59).AddSeconds(59)), StringComparison.Ordinal)
            .Replace("@lendemain", D(c.Au.AddDays(1)), StringComparison.Ordinal).Replace("@banque", c.Banque.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }
}

/// <summary>« Banques d'expertises » (PROC_GESTBANQEXP) : ajouter, modifier, supprimer une banque d'expertise.</summary>
internal sealed class EcrivainBanquesExpertises : IEcrivainEcran
{
    public string Procedure => "PROC_GESTBANQEXP";
    public string Ecran => "Banques d'expertises";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Ajouter, TypeGeste.Modifier, TypeGeste.Supprimer];

    private sealed record Banque(int Id, string Code, string Nom, bool Defaut);

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        string? V(string libelle) => geste.Demande.Valeurs.TryGetValue(libelle, out var v) ? v.Trim()
            : geste.Demande.Valeurs.FirstOrDefault(p => p.Key.EndsWith(" › " + libelle, StringComparison.Ordinal)).Value?.Trim();
        Banque? avant = null;
        if (geste.Demande.Type is TypeGeste.Modifier or TypeGeste.Supprimer)
        {
            if (geste.Demande.Ids.Length != 1 || !int.TryParse(geste.Demande.Ids[0], NumberStyles.None, CultureInfo.InvariantCulture, out var id))
                return IssueGeste.Refuser("Une seule banque d'expertise se modifie ou se supprime à la fois.");
            await using var r = await geste.LireAsync("SELECT BNQEX_ID_BNQEX, BNQEX_CODE, BNQEX_NOM, BNQEX_DEFAUT FROM v2.BANQUE_EXPERTISE WITH (UPDLOCK, HOLDLOCK) WHERE BNQEX_ID_BNQEX = @id",
                ct, new SqlParameter("@id", id));
            if (!await r.ReadAsync(ct)) return IssueGeste.Refuser("Cette banque d'expertise n'existe plus dans la base du greffe : relisez la liste.");
            avant = new Banque(id, FormeLigne.Texte(r, "BNQEX_CODE"), FormeLigne.Texte(r, "BNQEX_NOM"), CriteresConsultation.Vrai(r, "BNQEX_DEFAUT"));
        }
        if (geste.Demande.Type == TypeGeste.Supprimer) return await SupprimerAsync(geste, avant!, ct);

        var erreurs = new List<ChampEnErreur>();
        var code = V(LecteurBanquesExpertises.ColCode) ?? avant?.Code ?? "";
        var nom = V(LecteurBanquesExpertises.ColNom) ?? avant?.Nom ?? "";
        if (code.Length == 0) erreurs.Add(new ChampEnErreur(LecteurBanquesExpertises.ColCode, "Création ou modification impossible. Le code doit être saisi."));
        else if (code.Length > 10) erreurs.Add(new ChampEnErreur(LecteurBanquesExpertises.ColCode, "Le code : 10 caractères au plus."));
        else
        {
            await using var r = await geste.LireAsync("SELECT TOP (1) BNQEX_ID_BNQEX FROM v2.BANQUE_EXPERTISE WHERE BNQEX_CODE = @code", ct, new SqlParameter("@code", code));
            if (await r.ReadAsync(ct) && r.GetInt32(0) != avant?.Id)
                erreurs.Add(new ChampEnErreur(LecteurBanquesExpertises.ColCode, "Création ou modification impossible. Ce code existe déjà."));
        }
        if (nom.Length == 0) erreurs.Add(new ChampEnErreur(LecteurBanquesExpertises.ColNom, "Création ou modification impossible. Le nom de la banque doit être saisi."));
        else if (nom.Length > 100) erreurs.Add(new ChampEnErreur(LecteurBanquesExpertises.ColNom, "Le nom : 100 caractères au plus."));
        long? compteur = null;
        if (V(LecteurBanquesExpertises.ColCompteur) is { Length: > 0 } cs)
        {
            if (long.TryParse(cs, NumberStyles.None, CultureInfo.InvariantCulture, out var c) && c > 0) compteur = c;
            else erreurs.Add(new ChampEnErreur(LecteurBanquesExpertises.ColCompteur, "Le numéro de la prochaine lettre-chèque est un nombre entier positif."));
        }
        string? modele = null;
        if (V(LecteurBanquesExpertises.ColModele) is { Length: > 0 } ms)
        {
            modele = LecteurBanquesExpertises.Modeles.FirstOrDefault(m => m.Libelle.Equals(ms, StringComparison.OrdinalIgnoreCase)).Fichier;
            if (modele is null) erreurs.Add(new ChampEnErreur(LecteurBanquesExpertises.ColModele, $"Modèle inconnu : {string.Join(", ", LecteurBanquesExpertises.Modeles.Select(m => m.Libelle))}."));
        }
        if (erreurs.Count > 0) return IssueGeste.Refuser([.. erreurs]);

        string? Texte(string libelle, int n) => V(libelle) is { Length: > 0 } t ? (t.Length > n ? t[..n] : t) : "";
        bool? Case(string libelle) => V(libelle) is { } t ? CriteresConsultation.OuiNon(t.Length == 0 ? "non" : t) == true : null;
        // La première banque est la banque par défaut (:44-50) ; une banque cochée « par défaut » décoche les autres (:53-55). Une banque déjà
        // par défaut le reste (chkDefaut_Click :10-12 : la case ne se décoche pas).
        var defaut = Case(LecteurBanquesExpertises.ColDefaut) ?? avant?.Defaut ?? false;
        if (avant?.Defaut == true) defaut = true;
        if (avant is null)
        {
            await using var r = await geste.LireAsync("SELECT COUNT(*) FROM v2.BANQUE_EXPERTISE WHERE BNQEX_DEFAUT = 1", ct);
            if (await r.ReadAsync(ct) && r.GetInt32(0) == 0) defaut = true;
        }
        if (defaut && avant?.Defaut != true) await geste.EcrireAsync("UPDATE v2.BANQUE_EXPERTISE SET BNQEX_DEFAUT = 0", ct);
        // La V2 écrit le modèle de la liste (« Standard » sinon) ; le compteur 1 par défaut (:57).
        if (avant is null)
        {
            var id = await geste.InsererAsync("v2.BANQUE_EXPERTISE", "BNQEX_ID_BNQEX", new Dictionary<string, object?>
            {
                ["BNQEX_CODE"] = code, ["BNQEX_NOM"] = nom, ["BNQEX_LIGNE_ADRESSE"] = Texte(LecteurBanquesExpertises.ColAdresse, 255),
                ["BNQEX_SUITE_ADRESSE"] = Texte(LecteurBanquesExpertises.ColComplement, 255), ["BNQEX_CODE_POSTAL"] = Texte(LecteurBanquesExpertises.ColCp, 32),
                ["BNQEX_LOCALITE_POSTALE"] = Texte(LecteurBanquesExpertises.ColVille, 255), ["BNQEX_POUR_LC"] = Case(LecteurBanquesExpertises.ColLc) ?? false,
                ["BNQEX_LC_COMPTEUR"] = compteur ?? 1, ["BNQEX_LC_MODELE"] = modele ?? "Expresso_LC_Standard", ["BNQEX_DEFAUT"] = defaut,
            }, ct);
            var cle = id.ToString(CultureInfo.InvariantCulture);
            return IssueGeste.Ecrit($"Banque d'expertise {code} créée{(defaut ? ", banque par défaut" : "")}.", [cle],
                new TraceGeste("reglage", $"la banque d'expertise {code}", cle, "a cree", null, new { Code = code, Nom = nom, Defaut = defaut }));
        }
        var colonnes = new List<(string Colonne, object? Valeur)> { ("BNQEX_CODE", code), ("BNQEX_NOM", nom), ("BNQEX_DEFAUT", defaut) };
        void Si(string libelle, string colonne, object? valeur) { if (V(libelle) is not null) colonnes.Add((colonne, valeur)); }
        Si(LecteurBanquesExpertises.ColAdresse, "BNQEX_LIGNE_ADRESSE", Texte(LecteurBanquesExpertises.ColAdresse, 255));
        Si(LecteurBanquesExpertises.ColComplement, "BNQEX_SUITE_ADRESSE", Texte(LecteurBanquesExpertises.ColComplement, 255));
        Si(LecteurBanquesExpertises.ColCp, "BNQEX_CODE_POSTAL", Texte(LecteurBanquesExpertises.ColCp, 32));
        Si(LecteurBanquesExpertises.ColVille, "BNQEX_LOCALITE_POSTALE", Texte(LecteurBanquesExpertises.ColVille, 255));
        Si(LecteurBanquesExpertises.ColLc, "BNQEX_POUR_LC", Case(LecteurBanquesExpertises.ColLc) ?? false);
        Si(LecteurBanquesExpertises.ColCompteur, "BNQEX_LC_COMPTEUR", compteur ?? 1);
        if (modele is not null) colonnes.Add(("BNQEX_LC_MODELE", modele));
        await geste.EcrireAsync($"UPDATE v2.BANQUE_EXPERTISE SET {string.Join(", ", colonnes.Select(c => $"{c.Colonne} = @{c.Colonne}"))} WHERE BNQEX_ID_BNQEX = @id", ct,
            [.. colonnes.Select(c => new SqlParameter("@" + c.Colonne, c.Valeur ?? DBNull.Value)), new SqlParameter("@id", avant.Id)]);
        var idTexte = avant.Id.ToString(CultureInfo.InvariantCulture);
        return IssueGeste.Ecrit($"Banque d'expertise {code} modifiée.", [idTexte], new TraceGeste("reglage", $"la banque d'expertise {code}", idTexte, "a modifie",
            new { avant.Code, avant.Nom, avant.Defaut }, colonnes.ToDictionary(c => c.Colonne, c => c.Valeur)));
    }

    // frmLstBanq.frm cmdSupprimer_Click (binExp, :221-280) : refusée si la banque porte des écritures d'expertise.
    private static async Task<IssueGeste> SupprimerAsync(GesteEnCours geste, Banque b, CancellationToken ct)
    {
        await using (var r = await geste.LireAsync("SELECT COUNT(*) FROM v2.COMPTE_MESURE WHERE CPTME_ID_BANQU = @id", ct, new SqlParameter("@id", b.Id)))
            if (await r.ReadAsync(ct) && r.GetInt32(0) > 0)
                return IssueGeste.Refuser(IssueGeste.Ligne(b.Id.ToString(CultureInfo.InvariantCulture),
                    "Impossible de supprimer cette banque car elle est associée à une ou plusieurs écritures d'expertises."));
        await geste.EcrireAsync("DELETE FROM v2.BANQUE_EXPERTISE WHERE BNQEX_ID_BNQEX = @id", ct, new SqlParameter("@id", b.Id));
        var cle = b.Id.ToString(CultureInfo.InvariantCulture);
        return IssueGeste.Ecrit($"Banque d'expertise {b.Code} supprimée.", [cle], new TraceGeste("reglage", $"la banque d'expertise {b.Code}", cle, "a supprime", new { b.Code, b.Nom, b.Defaut }, null));
    }
}

/// <summary>« Transfert compte à compte » (PROC_EXPERTTRANSFERT) : un débit et un crédit entre deux banques d'expertises.</summary>
internal sealed class EcrivainTransfertsExpertises : IEcrivainEcran
{
    public string Procedure => "PROC_EXPERTTRANSFERT";
    public string Ecran => "Transfert compte à compte";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Creer];

    internal const string Etape = "Transfert";
    internal const string ChampDepart = "Banque de départ", ChampDestination = "Banque de destination", ChampMontant = "Montant", ChampDate = "Date",
                          ChampLibelle = "Libellé", ChampTitre = "N° de titre";

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        string? V(string libelle) => geste.Valeur(Etape, libelle) is { } v && !string.IsNullOrWhiteSpace(v) ? v.Trim() : null;
        // Form_Activate (:74-107) : au moins deux banques d'expertises ; l'expertise générale (:133-147).
        var banques = new List<(int Id, string Code)>();
        await using (var r = await geste.LireAsync("SELECT BNQEX_ID_BNQEX, BNQEX_CODE FROM v2.BANQUE_EXPERTISE", ct))
            while (await r.ReadAsync(ct)) banques.Add((r.GetInt32(0), r.GetString(1)));
        if (banques.Count == 0)
            return IssueGeste.Refuser("Aucune banque d'expertise n'a été trouvée dans votre base de données. Veuillez paramètrer vos banques d'expertises.");
        if (banques.Count == 1)
            return IssueGeste.Refuser("Vous n'avez paramètré qu'une seule banque d'expertise. Aucun transfert n'est donc possible. Veuillez paramètrer au moins 2 banques d'expertises.");
        int? mesure = null;
        await using (var r = await geste.LireAsync("SELECT TOP (1) MSINS_ID_MSINS FROM v2.MESURE WHERE MSINS_NUM_MESURE = 'EXPERTISE' ORDER BY MSINS_ID_MSINS", ct))
            if (await r.ReadAsync(ct)) mesure = r.GetInt32(0);
        if (mesure is null)
            return IssueGeste.Refuser("L'expertise générale est introuvable dans votre base de données. Veuillez contacter AMITEL pour créer cette expertise particulière.");

        var erreurs = new List<ChampEnErreur>();
        (int Id, string Code)? Banque(string champ)
        {
            var saisi = V(champ);
            if (saisi is null) { erreurs.Add(IssueGeste.Champ(Etape, champ, $"« {champ} » est obligatoire.")); return null; }
            var b = banques.FirstOrDefault(x => x.Code.Equals(saisi, StringComparison.OrdinalIgnoreCase));
            if (b.Code is null) { erreurs.Add(IssueGeste.Champ(Etape, champ, $"Aucune banque d'expertise « {saisi} » : {string.Join(", ", banques.Select(x => x.Code))}.")); return null; }
            return b;
        }
        var depart = Banque(ChampDepart);
        var destination = Banque(ChampDestination);
        if (depart is { } d1 && destination is { } d2 && d1.Id == d2.Id)
            erreurs.Add(IssueGeste.Champ(Etape, ChampDestination, "La banque de départ et la banque de destination sont identiques. Transfert impossible. Veuillez selectionner 2 banques différentes pour le transfert."));
        var montant = CriteresConsultation.Montant(V(ChampMontant) ?? "0");
        if (montant is null || montant.Value == 0m)
            erreurs.Add(IssueGeste.Champ(Etape, ChampMontant, "Le montant n'est pas rempli. Transfert impossible. Veuillez saisir un montant valide."));
        else if (montant.Value < 0m) erreurs.Add(IssueGeste.Champ(Etape, ChampMontant, "Veuillez saisir un montant valide."));   // txtMontant_KeyPress refuse « - » (:155)
        var jour = geste.Maintenant.Date;
        if (V(ChampDate) is { } ds)
        {
            if (CriteresConsultation.Date(ds) is { } lue) jour = lue.Date;
            else erreurs.Add(IssueGeste.Champ(Etape, ChampDate, $"La date « {ds} » n'est pas une date."));
        }
        if (erreurs.Count > 0) return IssueGeste.Refuser([.. erreurs]);

        var date = GestesExpertises.Horodater(jour, geste.Maintenant);
        var libelle = GestesExpertises.Couper(V(ChampLibelle) ?? "", 255);
        var titre = GestesExpertises.Couper(V(ChampTitre) ?? "", 32);
        var ids = new List<int>();
        foreach (var (type, banque) in new[] { ("DEBIT", depart!.Value.Id), ("CREDIT", destination!.Value.Id) })
            ids.Add(await geste.InsererAsync("v2.COMPTE_MESURE", "CPTME_ID_CPTME", new Dictionary<string, object?>
            {
                ["CPTME_ID_MSINS"] = mesure.Value, ["CPTME_DATE"] = date, ["CPTME_MONTANT_TTC"] = montant!.Value, ["CPTME_TYPE_OPERATION"] = type,
                ["CPTME_LIBELLE"] = libelle, ["CPTME_NOM_TIREUR"] = "", ["CPTME_BANQUE_TIREUR"] = "", ["CPTME_NUM_TITRE"] = titre, ["CPTME_ID_BANQU"] = banque,
                ["CPTME_ACQUITTE"] = false,
            }, ct));
        var cle = ids[0].ToString(CultureInfo.InvariantCulture);
        return IssueGeste.Ecrit($"L'opération a été correctement enregistrée : transfert de {CriteresConsultation.Euros(montant.Value)} de la banque {depart.Value.Code} vers la banque " +
                                $"{destination.Value.Code} le {GestesExpertises.Jour(date)}.", [cle],
            new TraceGeste("affaire", $"le transfert de la banque d'expertise {depart.Value.Code} vers {destination.Value.Code}", cle, "a cree", null,
                new { Debit = ids[0], Credit = ids[1], Montant = montant.Value, Depart = depart.Value.Code, Destination = destination.Value.Code, Libelle = libelle, Titre = titre }));
    }
}
