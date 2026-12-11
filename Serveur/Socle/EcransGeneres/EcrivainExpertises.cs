using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// LES GESTES DES CINQ ÉCRANS DES EXPERTISES DE L'EXPRESSO (lot 26 du plan-0b5d53ce, 11/12/2026). Mode d'emploi : EcrivainEcran.cs ; les
/// lignes : LecteurExpertises.cs ; les descripteurs : Pont/EcransGeneres/ExpressoExpertises.cs.
///
/// SOURCE (ancien RIG) : D:\RigApplication\Source\VB6\Exe\Rig\RIG_Factu_Expresso, et la gestion du compte d'une mesure qu'il ouvre
/// (Source\VB6\Bin Ult Cliente\CLI_FACTURATION, CLI_GERE_MESURE.cls LancerGestionCompte :66-101 -> frmMesureInstruction.frm) :
///   - APPROVISIONNER (PROC_EXPERTCOMPTES) : frmRecConsign.frm CmdValider_Click (:40-66 : « Veuillez selectionner une partie valide »,
///     « Veuillez saisir un montant valide ») et m_CreateRC (:265-330) -- INSERT COMPTE_MESURE (CPTME_ID_MSINS, CPTME_ID_PRT, CPTME_DATE,
///     CPTME_MONTANT_TTC, CPTME_TYPE_OPERATION RCI ou RCC, CPTME_LIBELLE, CPTME_NOM_TIREUR, CPTME_BANQUE_TIREUR, CPTME_NUM_TITRE,
///     CPTME_ID_BANQU = la banque d'expertise par défaut, 0 sans elle (Form_Activate :111-118), CPTME_MODE_PAIEMENT), les parties de
///     l'instance de la mesure et des instances qui lui sont rattachées (m_remplirCboPartie :150-178) ; puis frmExpertComptes.frm m_GererEP
///     (:855-917, « C » d'une création) -- l'évènement de procédure du type d'opération (TYPE_OPERATION.R_TYPEOPERAT_CODE_EVE_PRO joint à
///     CODE_EVE_PRO) : INSERT EVENEMENT_PROCEDURE (EVNPR_ID_MSINS, EVNPR_ID_CPTME, EVNPR_CODE_EVE_PRO, EVNPR_DATE = le jour de l'opération,
///     EVNPR_TEXTE « Le jj/mm/aaaa, &lt;texte simplifié&gt; », EVNPR_TYPE_EVE_PRO 'E', EVNPR_SURVENU 1) ; le reçu (chkRecu -> EditerRecu :67-82
///     -> CLI_GERE_MESURE.LancerEditionRecuNew :264-345, Expresso_RECU_PROV.rpt) ;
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
/// ÉCRITURE : les tables de RIG v2 (v2.COMPTE_MESURE, v2.EVENEMENT_PROCEDURE, v2.BANQUE_EXPERTISE) ; CPTME_ACQUITTE et
///   EVNPR_AVEC_PIECE_NUMERISE, obligatoires et que RIG v2 laisse à leur défaut, à 0. Les éditions Crystal sont posées dans la file des
///   éditions (EditionsEtatsV2.PoserAsync : FUSION_CRYSTAL, le processus = la clé du menu Expresso, titre, état, requête), comme les journaux du lot 22.
/// NON REPRIS (nommés) : la gestion du compte d'une mesure AU-DELÀ de la réception de consignation -- demandes de consignation (DCI, DCC :
///   frmDemConsign), déconsignation (frmMIDeconsignation), taxation (frmTaxation), acompte de l'expert (frmMIAcompteExpert), ordre de
///   paiement (frmOrdrePaiement), demande de versement d'acompte (frmDVA), autres écritures (frmExpAutres), modification et suppression
///   d'une écriture, répartition d'une réception sur ses demandes liées (CalculRepartition) : 3 700 lignes VB6 du composant
///   CLI_FACTURATION, signalées au chef du plan ; les paramètres ListeExperts et ListeExpertsSuite de MesureEtatCompte.rpt (la file des
///   éditions ne porte que titre, état, requête et totaux : la liste des experts est dans le message) ; « Création de l'expertise spéciale »
///   (Command1_Click :600-652, réservé au super-administrateur Amitel : l'affaire, l'instance, la décision et la mesure « EXPERTISE »).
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

/// <summary>« Comptes d'expertises » (PROC_EXPERTCOMPTES) : approvisionner un compte, visualiser un compte, imprimer l'état des comptes.</summary>
internal sealed class EcrivainComptesExpertises : IEcrivainEcran
{
    public string Procedure => "PROC_EXPERTCOMPTES";
    public string Ecran => "Comptes d'expertises";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    internal const string Approvisionner = "Approvisionner", Visualiser = "Visualiser le compte", Imprimer = "Imprimer l'état des comptes";
    internal const string ParamConsignation = "Consignation", ParamPartie = "Partie", ParamMontant = "Montant", ParamDate = "Date", ParamMode = "Mode de paiement",
                          ParamPayeur = "Payeur", ParamBanque = "Banque du tireur", ParamTitre = "N° de titre", ParamLibelle = "Libellé", ParamRecu = "Éditer le reçu",
                          ParamArrete = "Arrêté au";

    private sealed record Mesure(int Id, string Numero, int IdInstance, string Role, string Nom);

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        var ids = EncaissementsExpresso.Ids(geste);
        if (ids is null || ids.Length == 0)
            return IssueGeste.Refuser(geste.Demande.Nom == Imprimer ? "Aucun compte n'est sélectionné dans la liste. Sélectionnez au moins un compte." : "Aucun compte n'est sélectionné dans la liste.");
        var mesures = new List<Mesure>();
        foreach (var id in ids)
        {
            await using var r = await geste.LireAsync("""
                SELECT m.MSINS_ID_MSINS, m.MSINS_NUM_MESURE, m.MSINS_ID_INSTN, i.INSTN_NUM_ROLE, i.INSTN_NOM_COURANT
                FROM v2.MESURE AS m INNER JOIN v2.INSTANCE AS i ON i.INSTN_ID_INSTN = m.MSINS_ID_INSTN WHERE m.MSINS_ID_MSINS = @id
                """, ct, new SqlParameter("@id", id));
            if (await r.ReadAsync(ct))
                mesures.Add(new Mesure(r.GetInt32(0), FormeLigne.Texte(r, "MSINS_NUM_MESURE"), r.GetInt32(2), FormeLigne.Texte(r, "INSTN_NUM_ROLE"), FormeLigne.Texte(r, "INSTN_NOM_COURANT")));
        }
        return geste.Demande.Nom switch
        {
            Approvisionner => await ApprovisionnerAsync(geste, ids, mesures, ct),
            Visualiser => await VisualiserAsync(geste, ids, mesures, ct),
            Imprimer => await ImprimerAsync(geste, mesures, ct),
            _ => IssueGeste.Refuser($"Geste « {geste.Demande.Nom} » inconnu des comptes d'expertises : RIG v2 a « {Approvisionner} », « {Visualiser} » et « {Imprimer} »."),
        };
    }

    // ---- Approvisionner : la réception d'une consignation (frmRecConsign.frm, voir l'en-tête).
    private static async Task<IssueGeste> ApprovisionnerAsync(GesteEnCours geste, int[] ids, List<Mesure> mesures, CancellationToken ct)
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

        // La banque d'expertise par défaut (Form_Activate :111-118 : 0 sans banque par défaut).
        var banque = 0;
        await using (var r = await geste.LireAsync("SELECT TOP (1) BNQEX_ID_BNQEX FROM v2.BANQUE_EXPERTISE WHERE BNQEX_DEFAUT = 1 ORDER BY BNQEX_ID_BNQEX", ct))
            if (await r.ReadAsync(ct)) banque = r.GetInt32(0);
        // L'évènement de procédure du type d'opération (m_GererEP :872-887 : TYPE_OPERATION joint à CODE_EVE_PRO).
        string? codeEve = null, texteEve = null;
        await using (var r = await geste.LireAsync("""
            SELECT t.R_TYPEOPERAT_CODE_EVE_PRO, e.R_CODEEVEPRO_SIMPLIFIE_EDIT FROM v2.TYPE_OPERATION AS t
            INNER JOIN v2.CODE_EVE_PRO AS e ON e.R_CODEEVEPRO_VALEUR = t.R_TYPEOPERAT_CODE_EVE_PRO WHERE t.R_TYPEOPERAT_VALEUR = @t
            """, ct, new SqlParameter("@t", type)))
            if (await r.ReadAsync(ct)) (codeEve, texteEve) = (FormeLigne.Texte(r, "R_TYPEOPERAT_CODE_EVE_PRO").Trim(), FormeLigne.Texte(r, "R_CODEEVEPRO_SIMPLIFIE_EDIT"));

        // Chaque compte coché : sa partie, parmi celles de l'instance de la mesure et des instances rattachées (m_remplirCboPartie :150-178).
        var parties = new Dictionary<int, (int Id, string Nom)>();
        foreach (var id in ids)
        {
            if (mesures.FirstOrDefault(m => m.Id == id) is not { } m) { erreurs.Add(IssueGeste.Ligne(Id(id), "Cette mesure n'existe plus dans la base du greffe : relisez la liste.")); continue; }
            var trouvees = new List<(int Id, string Nom)>();
            await using (var r = await geste.LireAsync("""
                SELECT p.PRT_ID_PRT, p.PRT_CIVILITE, p.PRT_NOM, NULL AS Role FROM v2.PARTIE AS p WHERE p.PRT_ID_INSTN = @instance
                UNION ALL
                SELECT p.PRT_ID_PRT, p.PRT_CIVILITE, p.PRT_NOM, i.INSTN_NUM_ROLE FROM v2.PARTIE AS p INNER JOIN v2.INSTANCE AS i ON i.INSTN_ID_INSTN = p.PRT_ID_INSTN
                WHERE i.INSTN_ID_INSTN_INSTANCE_PRINCIPA = @instance
                """, ct, new SqlParameter("@instance", m.IdInstance)))
                while (await r.ReadAsync(ct))
                {
                    var nom = Expertises.Nom(FormeLigne.Texte(r, "PRT_CIVILITE"), FormeLigne.Texte(r, "PRT_NOM"));
                    var role = FormeLigne.Texte(r, "Role");
                    var libelle = role.Length > 0 ? $"{role} - {nom}" : nom;
                    if (libelle.Equals(partieSaisie, StringComparison.OrdinalIgnoreCase) || nom.Equals(partieSaisie, StringComparison.OrdinalIgnoreCase)
                        || FormeLigne.Texte(r, "PRT_NOM").Trim().Equals(partieSaisie, StringComparison.OrdinalIgnoreCase))
                        trouvees.Add((r.GetInt32(0), libelle));
                }
            if (trouvees.Count == 1) parties[id] = trouvees[0];
            else
                erreurs.Add(ids.Length == 1
                    ? new ChampEnErreur(ParamPartie, trouvees.Count == 0 ? $"Veuillez selectionner une partie valide : « {partieSaisie} » n'est pas une partie de l'instance {m.Role}."
                                                                        : $"Veuillez selectionner une partie valide : plusieurs parties de l'instance {m.Role} s'appellent « {partieSaisie} ».")
                    : IssueGeste.Ligne(Id(id), $"Veuillez selectionner une partie valide : « {partieSaisie} » {(trouvees.Count == 0 ? "n'est pas une partie" : "désigne plusieurs parties")} de l'instance {m.Role}."));
        }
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
            int? idEve = null;
            if (codeEve is { Length: > 0 })
            {
                var jourTexte = GestesExpertises.Jour(date);
                idEve = await geste.InsererAsync("v2.EVENEMENT_PROCEDURE", "EVNPR_ID_EVNPR", new Dictionary<string, object?>
                {
                    ["EVNPR_ID_MSINS"] = m.Id, ["EVNPR_ID_CPTME"] = idCompte, ["EVNPR_CODE_EVE_PRO"] = codeEve, ["EVNPR_DATE"] = date.Date,
                    ["EVNPR_TEXTE"] = $"Le {jourTexte}, {texteEve}", ["EVNPR_TYPE_EVE_PRO"] = "E", ["EVNPR_SURVENU"] = true, ["EVNPR_AVEC_PIECE_NUMERISE"] = false,
                }, ct);
            }
            var cle = idCompte.ToString(CultureInfo.InvariantCulture);
            traces.Add(new TraceGeste("affaire", $"le compte de la mesure {m.Numero}", cle, "a cree", null,
                new { Mesure = m.Numero, Instance = m.Role, Operation = type, Montant = montant.Value, Partie = partie.Nom, Banque = banque, Evenement = codeEve, IdEvenement = idEve }));
            if (recu)
            {
                // CLI_GERE_MESURE.LancerEditionRecuNew (:264-345) : le destinataire (la partie et son adresse), la référence « EXPERTISE n° - libellé ».
                var requete = "SELECT LTRIM(CASE WHEN PRT_CIVILITE <> 'PM' THEN ISNULL(PRT_CIVILITE, '') ELSE '' END + ' ' + PRT_NOM) AS DESTI_NOM, " +
                              "dbo.ReturnAdresseCompleteMinOuMaj(PRT_ID_ADRBS,0,1) AS DESTI_ADR, 'EXPERTISE ' + MSINS_NUM_MESURE + ' - ' + ISNULL(CPTME_LIBELLE, '') AS REF, " +
                              "CPTME_NUM_TITRE AS NUM_TITRE, CPTME_NOM_TIREUR AS PAYEUR, CPTME_MONTANT_TTC AS MONTANT, " +
                              "CASE CPTME_MODE_PAIEMENT WHEN 'VI' THEN 'Virement' WHEN 'CB' THEN 'Carte bancaire' WHEN 'ES' THEN 'Espèces' WHEN 'REG' THEN 'Régularisation' ELSE 'Chèque' END AS MODE_PAIEMENT, " +
                              "CPTME_BANQUE_TIREUR AS BANQUE FROM PARTIE INNER JOIN COMPTE_MESURE ON CPTME_ID_PRT = PRT_ID_PRT INNER JOIN MESURE ON MSINS_ID_MSINS = CPTME_ID_MSINS " +
                              $"WHERE CPTME_ID_CPTME = {cle}";
                editions.Add((await GestesExpertises.PoserAsync(geste, "EXPERTCOMPTES", "Reçu de consignation", "Expresso_RECU_PROV.rpt", requete, 1, montant.Value, ct)).Edition);
            }
            ecrits.Add(Id(m.Id));
            faits.Add($"Compte de la mesure {m.Numero} approvisionné : consignation {(type == "RCI" ? "initiale" : "complémentaire")} de {CriteresConsultation.Euros(montant.Value)} " +
                      $"reçue de {partie.Nom} le {GestesExpertises.Jour(date)}{(codeEve is { Length: > 0 } ? $" (évènement {codeEve})" : "")}");
        }
        return new IssueGeste.Fait(GestesExpertises.Message(faits, erreurs) + (editions.Count > 0 ? " Le reçu est dans la file des éditions." : ""), [.. traces], [.. ecrits])
            { Editions = [.. editions], Erreurs = [.. erreurs] };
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
                SELECT q.R_QUALIFPROF_LIBELLE_ECRAN, p.PRTCP_CIVILITE, p.PRTCP_NOM FROM v2.PARTICIPANT AS p
                LEFT JOIN v2.QUALIF_PROFESSION AS q ON q.R_QUALIFPROF_VALEUR = p.PRTCP_QUALIF_PROFESSION
                WHERE p.PRTCP_ID_MSINS = @m AND p.PRTCP_TYPE_PARTICIPANT LIKE 'EXP%'
                """, ct, new SqlParameter("@m", m.Id)))
                while (await r.ReadAsync(ct))
                {
                    var q = FormeLigne.Texte(r, "R_QUALIFPROF_LIBELLE_ECRAN");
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
