using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;

namespace RigV3.Serveur.Socle.EcransGeneres;

// ============================================================
// « LETTRES-CHÈQUES DES NOTIFICATIONS » (PROC_EDNOTIF, lot 24 du plan-0b5d53ce, « Expresso 5/6 », 10/12/2026). Descripteur :
// Pont/EcransGeneres/ExpressoPc.cs. Mode d'emploi : LecteurEcran.cs et EcrivainEcran.cs.
//
// SOURCE FAISANT FOI : le programme VB6 Expresso, D:\RigApplication\Source\VB6\Exe\Rig\RIG_Factu_Expresso, frmEditionNotification.frm, ouverte
// par les menus EDNOTIF (greffes non EDI) et EDNOTIFEDI (binModeEDI = True, « Paiement des notifications - Greffes EDI ») de frmLeft.frm:764-773.
// Le greffe paie au greffe destinataire chaque notification RCS qu'il lui a envoyée (NOTIFICATION_RCS_XML), par lettre-chèque ou par virement.
// UN SEUL ÉCRAN pour les deux menus : le critère « Greffes EDI » choisit le mode ; chaque notification est d'un mode par son greffe destinataire
// (un client du greffe actif, CLIEN_CODE_GREFFE et CLIEN_STATUT = 'A' : mode EDI ; sinon le mode normal, ChargementDonnees :839-857).
//   - LA LISTE (CmdCharger_Click :778-809, ChargementDonnees :811-967) : les notifications des factures créées dans la période (FACTU_DATE_CREATION,
//     « Du » et « Au », la veille par défaut, six mois en EDI, m_dtpInitialiser :2417-2433 et Form_Activate :2279), à régler (NTFXML_ID_ENCMT
//     NULL, 0 en EDI), plus les rejetées (-1, « Inclure les rejets », coché par défaut), les supprimées (1), les payées (&gt; 1) ; les gratuites
//     (R_TYPENOTIFI_MONTANT = 0) seulement si on les inclut ; un SIREN saisi inclut tout. En EDI, un greffe choisi (son code). Les services
//     (m_VerifService :1020-1064 : une demande de l'affaire d'une catégorie de domaine choisie ; tous par défaut, sans filtre) -- le filtre lit
//     v2.CATEGORIE, que la reprise des bases de la V3 ne recopie pas aujourd'hui : sans elle, il ne filtre pas (comme LecteurLettresCheques.cs).
//     Une notification à plusieurs factures n'a qu'une ligne : la plus grande facture (ORDER BY … FACTU_NUMERO_FACTURE DESC, :862-901).
//     LE MONTANT (RetournerMontantNotif :970-999) : le code tarif du type de notification, sauf s'il est dans « CodesTarifsHorsCorresp »
//     (MetierFactory.GetCodeTarif, RigMetierCom\MetierFactory.cs:817-824, lu dans commun.RIG_PARAMETRE : la ligne du greffe, sinon la ligne
//     commune), à sa correspondance de la date CFE (sinon la date d'arrivée de l'action) -- FacturationV2.CorrespondanceAsync --, puis l'article
//     principal en vigueur AUJOURD'HUI (ARTICLE.ChargementSQL(CodeFinal, Now)) au TAUX DE TVA DU GREFFE DESTINATAIRE (R_CODEGREFFE_TAUX_TVA) :
//     (HT + débours soumis) x (1 + TVA) + BODACC + INPI + débours, au centime (CalculerTTCArticleApresChargement, ARTICLE.cls:1064-1113 ; le
//     calcul des charges est celui de l'édition des tarifs, LecteurEditionTarifs.Prix). Un titre, un code absent : 0 (gratuite).
//     REGLE D'ETAT : à régler, rejetée ou supprimée et payante -> AFaire « À régler » (la rejetée en rouge : refusée par le greffe destinataire,
//     NotificationSESRCS.cs:258-264 -- RIG v2 la coche quand même, :939) ; supprimée -> EnCours « Supprimée ou gratuite » ; gratuite -> EnCours ;
//     payée -> Validee « Réglée ». Id = NTFXML_ID_NTFXML. Ordre : (EDI : le code greffe,) le n° chrono, le greffe, la notification (:903).
//   - LES GESTES (sur les lignes cochées, relues dans la transaction) : une gratuite ou une payée ne se coche pas (lsvNotif_ItemCheck
//     :2397-2415, ses messages) ; une notification de l'autre mode est refusée en rouge (une liste RIG v2 n'en a qu'un).
//       « Récapitulatif de la sélection » (EditListeNotif :1081-1177) : Expresso_ListeNotif.rpt (Expresso_ListeNotifEDI.rpt en EDI), rien
//         n'est écrit ;
//       « Chèques de paiement » (cmdImprimer_Click :1721-1763, EditLettreChq :1265-1719, Solde_Factures :2105-2190, Solde_FacturesEDI
//         :1991-2103) et « Paiement par virement » (GenereVirement :1219-1263) : la banque de remboursement (BANQU_POUR_LC = 1, mode de type
//         RBT, Form_Activate :2259-2275 ; aucune : « Aucune banque de remboursement n'a été spécifiée. Vous ne pouvez pas éditer de lettres
//         chèques. ») et le premier numéro (le compteur de la banque, frmLettresChequesInit), en ordre croissant ou décroissant
//         (EXPRESSO_LC_ORDRE_NUM, C par défaut, :1309-1320).
//         MODE NORMAL, une lettre-chèque PAR NOTIFICATION : le client divers du greffe destinataire, nommé du libellé du greffe et marqué
//         « Client créé automatiquement par les LC des notifications », créé s'il manque (type D, compte 41100100, mode CH, assujetti, relevé
//         de facture, abrégé « DI » + son id sur 8 chiffres) à l'adresse du greffe (CODE_GREFFE, rec.Adresse comme RigInsertAdresseBaseEx :
//         une adresse identique est reprise), sinon son adresse remise à celle du greffe (:1338-1508) ; puis UN ENCAISSEMENT (date du jour
//         sans heure, banque = nom de la banque, payeur « GTC » + la ville du greffe, l'agent, origine NTF, l'arrivée d'une demande de
//         l'affaire, MOINS le montant, numéro de titre = le numéro de la lettre-chèque, le mode de la banque, recup_mode_paiement :1974-1989)
//         et UNE VENTILATION (le même montant, l'affaire, le client du greffe, date du jour) ; la notification porte l'encaissement.
//         MODE EDI, une lettre-chèque PAR GREFFE (CalculLCEDI :1179-1217) : le client « DGREFFE » obligatoire (« Le client spécial pour les
//         notifications EDI 'DGREFFE' est introuvable. ») ; UN ENCAISSEMENT par greffe (moins le cumul, commentaire = le libellé du greffe)
//         et une ventilation par notification (au client DGREFFE).
//         Le compteur de la banque passe au numéro suivant (le dernier + 1, ou - 1 en décroissant), pour les lettres-chèques seulement.
//         LES ÉDITIONS : « &lt;modèle de la banque&gt;_Notif.rpt » (_NotifEDI.rpt en EDI) et, si le greffe le veut
//         (GRPAR_DUPLICATA_LETTRE_CHEQUE, VerifImpression :1956-1970), le duplicata Expresso_CHEQUE_NOTIFD.rpt (Expresso_CHEQUE_NOTIFDEDI.rpt),
//         avec les colonnes de ##CHEQUE_NOTIF (:1548-1563) ; l'ordre du chèque (:1621-1634) : « M. le régisseur du » un TGI, « Tribunal
//         d'instance » un TI, sinon le greffe.
//       « Supprimer » (cmdSupprimer_Click :2192-2233 : NTFXML_ID_ENCMT = 1, seulement une notification à régler -- « les gratuites, rejetées et
//         déjà payées seront ignorées ») et « Rétablir » (cmdRetablir_Click :1838-1879 : une supprimée revient à régler, NULL ou 0 en EDI).
// ÉCARTS NOMMÉS : RIG v2 imprime puis demande si l'impression s'est bien passée (VerifImpression) ; la V3 écrit et pose les éditions dans la
// file : une lettre-chèque mal imprimée s'enregistre dans « Chèques émis perdus » (comme EcrivainLettresCheques.cs). L'état de RIG v2 n'a pas
// de titre ; dans la file, « Lettre-chèque n° N » (« Lettres-chèques n° A à B »). Le titre du récapitulatif ne cite pas la période (une File
// n'envoie que ses lignes cochées). Un client du greffe créé reçoit l'adresse que RIG v2 donne à un client existant : RIG v2 crée le sien en
// écrasant la ligne de voie par le code postal (SubItems(14) au lieu de SubItems(15), :1381-1382). Le virement du mode normal ne touche pas
// au compteur des lettres-chèques (RIG v2 le remet à 1 : Solde_Factures :2178-2184, intLastNum resté à 0). L'adresse n'est pas reformatée
// pour Mediapost (RigFormaterAdresse). Sans « CodesTarifsHorsCorresp », aucun code n'est hors correspondance (RIG v2 s'arrête sur une erreur).
// Sans EXPRESSO_LC_ORDRE_NUM, l'ordre croissant, sans créer le réglage (RIG v2 l'insère ; un geste ne crée pas de réglage). En EDI, l'adresse
// du greffe est celle de son client (première adresse), en lignes ; RIG v2 la met en forme par RigAdresse.RetournerAdresse.
// NF525 : chaque encaissement entre dans la file FILE_TRAITEMENT, comme le pose trg_AfterInsertEncaissement (SignatureNf525V2.cs).
// RIG_DEV : la copie de dev (200 lignes par table) n'a aucune notification jointe à sa demande ni aucun encaissement d'origine NTF ; l'écriture
// se compare au code VB6 ci-dessus et au banc PROC_EDNOTIF.
// ============================================================

/// <summary>Les notifications à régler, lues comme ChargementDonnees, et leur montant (voir l'en-tête).</summary>
internal static class NotificationsLcV2
{
    internal const string Processus = "EDNOTIF";
    internal const string GroupeNormal = "Notifications", GroupeEdi = "Notifications EDI";
    internal const string CritereEdi = "Greffes EDI", CritereDu = "Du", CritereAu = "Au", CritereGreffe = "Greffe", CritereSiren = "SIREN",
                          CritereRejets = "Inclure les rejets", CritereSupprimees = "Inclure les supprimées", CriterePayees = "Inclure les payées",
                          CritereGratuites = "Inclure les gratuites", CritereServices = "Services";
    internal const string BlocNotes = "Client créé automatiquement par les LC des notifications";

    internal sealed record Criteres(bool Edi, DateTime Du, DateTime Au, string? Greffe, string Siren, bool Rejets, bool Supprimees, bool Payees,
                                    bool Gratuites, List<string> Services);

    /// <summary>Une notification de la liste (les colonnes de lsvNotif, :886-913) et son montant calculé.</summary>
    internal sealed record Notification(int Id, int Affaire, DateTime? Generation, string Dossier, string Siren, string NomDossier, string Chrono,
        decimal Montant, string Greffe, string NomGreffe, string CodeGreffe, string AbregeClient, string Type, string Facture, int? Encaissement,
        bool Edi, string Contact, string NomEntreprise)
    {
        /// <summary>Cochable (:939 et lsvNotif_ItemCheck) : payante et ni payée (&gt; 1).</summary>
        internal bool Payable => Montant > 0m && (Encaissement ?? 0) <= 1;

        internal string Cle => Id.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>Les critères de la fenêtre ; null si l'un ne se lit pas (rien ne se charge).</summary>
    internal static Criteres? Lire(RechercheEcran recherche, DateTime aujourdhui)
    {
        var edi = CriteresConsultation.OuiNon(recherche.Critere(CritereEdi)) ?? false;
        DateTime du = edi ? aujourdhui.Date.AddMonths(-6) : aujourdhui.Date.AddDays(-1), au = aujourdhui.Date.AddDays(-1);
        if (recherche.Critere(CritereDu) is { } d) { if (CriteresConsultation.Date(d) is { } x) du = x.Date; else return null; }
        if (recherche.Critere(CritereAu) is { } a) { if (CriteresConsultation.Date(a) is { } x) au = x.Date; else return null; }
        var services = LecteurLettresChequesGroupees.ServicesChoisis(recherche.Critere(CritereServices));
        if (services is null || services.Count == 0) return null;
        // txtSiren_LostFocus (:2449-2451) : sans espaces.
        var siren = (recherche.Critere(CritereSiren) ?? "").Replace(" ", "", StringComparison.Ordinal);
        var greffe = edi ? recherche.Critere(CritereGreffe)?.Trim() : null;
        return new Criteres(edi, du, au, string.IsNullOrEmpty(greffe) ? null : greffe, siren,
            CriteresConsultation.OuiNon(recherche.Critere(CritereRejets)) ?? true, CriteresConsultation.OuiNon(recherche.Critere(CritereSupprimees)) ?? false,
            CriteresConsultation.OuiNon(recherche.Critere(CriterePayees)) ?? false, CriteresConsultation.OuiNon(recherche.Critere(CritereGratuites)) ?? false, services);
    }

    // La requête de ChargementDonnees (:820-860) dans la base V3 : ACTION_RCS = rec.ActionRegistre, DOSSIER_RCS = rec.DossierRcs, ENTREPRISE =
    // rec.Entreprise, CLIENT = rec.Client, UTILISATEUR = soc.Compte (IdV2) ; les autres tables sont celles de RIG v2 (v2.*). Rang 1 : la ligne
    // gardée d'une notification (strIDPrec, :872-875).
    private const string Requete = """
        SELECT l.* FROM (
            SELECT n.NTFXML_ID_NTFXML AS Id, n.NTFXML_TYPE_NOTIFICATION AS TypeNotif, n.NTFXML_CODE_GREFFE AS CodeGreffe, d.DMND_ID_AFFRE AS Affaire,
                   d.DMND_NUM_DEMANDE AS NumDemande, f.FACTU_NUMERO_FACTURE AS Facture, i.INSRC_NUM_CHRONO AS Chrono, n.NTFXML_DATE_GENERATION AS Generation,
                   s.NumeroGestion, s.Siren, t.R_TYPENOTIFI_CODE_TARIF AS CodeTarif, a.DateArrivee, p.PSSGC_DATE_CFE AS DateCfe, cn.Abrege AS AbregeClient,
                   cg.R_CODEGREFFE_LIBELLE_ECRAN AS Greffe, cg.R_CODEGREFFE_NOM_GREFFE AS NomGreffe, cg.R_CODEGREFFE_TAUX_TVA AS TauxTva,
                   d.DMND_NOM AS NomDemande, e.Denomination, e.Civilite, n.NTFXML_ID_ENCMT AS Encaissement,
                   CASE WHEN EXISTS (SELECT 1 FROM rec.Client AS g WHERE g.CodeGreffe = n.NTFXML_CODE_GREFFE AND g.Statut = 'A') THEN 1 ELSE 0 END AS Edi,
                   LTRIM(RTRIM(CONCAT(u.Civilite, ' ', u.Nom))) AS Contact,
                   ROW_NUMBER() OVER (PARTITION BY n.NTFXML_ID_NTFXML ORDER BY f.FACTU_NUMERO_FACTURE DESC, cn.Abrege, d.DMND_NUM_DEMANDE) AS Rang
            FROM v2.NOTIFICATION_RCS_XML AS n
            INNER JOIN rec.ActionRegistre AS a ON a.Id = n.NTFXML_ID_ACTRC
            INNER JOIN v2.DEMANDE AS d ON d.DMND_ID_ACTRC = a.Id
            INNER JOIN v2.TYPE_NOTIFICATION AS t ON t.R_TYPENOTIFI_VALEUR = n.NTFXML_TYPE_NOTIFICATION
            INNER JOIN v2.INSCRIPTION_RCS AS i ON i.INSRC_ID_INSRC = a.IdInscriptionRegistre
            INNER JOIN rec.DossierRcs AS s ON s.Id = a.IdDossier AND s.Id = d.DMND_ID_DSRCS
            INNER JOIN v2.EXPRIMER AS x ON x.X_EXPRM_ID_DMND = d.DMND_ID_DMND
            INNER JOIN rec.Client AS cn ON cn.Id = x.X_EXPRM_ID_CLIEN
            INNER JOIN v2.CODE_GREFFE AS cg ON cg.R_CODEGREFFE_VALEUR = n.NTFXML_CODE_GREFFE
            INNER JOIN v2.ARTICLE_UTILISE AS au ON au.ARTUT_NUM_DEMANDE = d.DMND_NUM_DEMANDE
            INNER JOIN v2.FACTURE AS f ON f.FACTU_NUMERO_FACTURE = au.ARTUT_NUMERO_FACTURE
            LEFT JOIN rec.Entreprise AS e ON e.Id = s.IdEntreprise
            LEFT JOIN v2.PASSAGE_CFE AS p ON p.PSSGC_ID_PSSCF = a.IdPassageCfe
            LEFT JOIN v2.AFFAIRE AS af ON af.AFFRE_ID_AFFRE = d.DMND_ID_AFFRE
            LEFT JOIN soc.Compte AS u ON u.IdV2 = af.AFFRE_ID_UTLST_CREATION
            WHERE /*filtres*/
        ) AS l
        WHERE l.Rang = 1
        """;

    /// <summary>Les notifications des critères <paramref name="c"/>, ou celles de <paramref name="ids"/> (les lignes cochées d'un geste, relues dans
    /// sa transaction <paramref name="tx"/>), dans l'ordre de la liste, avec leur montant.</summary>
    internal static async Task<List<Notification>> LireAsync(SqlConnection cnx, SqlTransaction? tx, Criteres? c, IReadOnlyCollection<int>? ids,
        DateTime aujourdhui, CancellationToken ct)
    {
        var filtres = new List<string>();
        var parametres = new List<SqlParameter>();
        if (ids is not null) filtres.Add(ids.Count == 0 ? "1 = 0" : $"n.NTFXML_ID_NTFXML IN ({string.Join(", ", ids.Select(i => i.ToString(CultureInfo.InvariantCulture)))})");
        if (c is not null)
        {
            // Les états inclus (:839-856) : un SIREN saisi les inclut tous.
            var tous = c.Siren.Length > 0;
            var etats = new List<string> { c.Edi ? "n.NTFXML_ID_ENCMT = 0" : "n.NTFXML_ID_ENCMT IS NULL" };
            if (c.Rejets || tous) etats.Add("n.NTFXML_ID_ENCMT = -1");
            if (c.Supprimees || tous) etats.Add("n.NTFXML_ID_ENCMT = 1");
            if (c.Payees || tous) etats.Add("n.NTFXML_ID_ENCMT > 1");
            filtres.Add("(" + string.Join(" OR ", etats) + ")");
            filtres.Add(c.Edi
                ? "EXISTS (SELECT 1 FROM rec.Client AS g WHERE g.CodeGreffe = n.NTFXML_CODE_GREFFE AND g.Statut = 'A')"
                : "(EXISTS (SELECT 1 FROM rec.Client AS g WHERE g.CodeGreffe = n.NTFXML_CODE_GREFFE AND g.Statut <> 'A') " +
                  "OR NOT EXISTS (SELECT 1 FROM rec.Client AS g WHERE g.CodeGreffe = n.NTFXML_CODE_GREFFE))");
            if (c.Edi && c.Greffe is not null) { filtres.Add("n.NTFXML_CODE_GREFFE = @greffe"); parametres.Add(new SqlParameter("@greffe", c.Greffe)); }
            // CDSup / CDInf : du début du jour à 23:59:59 (:863).
            filtres.Add("f.FACTU_DATE_CREATION >= @du AND f.FACTU_DATE_CREATION <= @au");
            parametres.Add(new SqlParameter("@du", System.Data.SqlDbType.DateTime) { Value = c.Du });
            parametres.Add(new SqlParameter("@au", System.Data.SqlDbType.DateTime) { Value = c.Au.AddDays(1).AddSeconds(-1) });
            if (!c.Gratuites && c.Siren.Length == 0) filtres.Add("t.R_TYPENOTIFI_MONTANT > 0");
            if (c.Siren.Length > 0) { filtres.Add("s.Siren = @siren"); parametres.Add(new SqlParameter("@siren", c.Siren)); }
            if (c.Services.Count < LecteurLettresChequesGroupees.Services.Length && await LecteurArticles.TableAsync(cnx, tx, "v2.CATEGORIE", ct))
                filtres.Add("EXISTS (SELECT 1 FROM v2.DEMANDE AS ds INNER JOIN v2.CATEGORIE AS ca ON ca.CTGR_REFERENCE = ds.DMND_CODE_PROSS " +
                            "INNER JOIN v2.CATEGORIE AS cb ON ca.CTGR_ID_CTGR_DOMAINE = cb.CTGR_ID_CTGR WHERE ds.DMND_ID_AFFRE = d.DMND_ID_AFFRE " +
                            $"AND cb.CTGR_REFERENCE IN ({string.Join(", ", c.Services.Select(x => "'" + x + "'"))}))");
        }
        var sql = Requete.Replace("/*filtres*/", filtres.Count == 0 ? "1 = 1" : string.Join(" AND ", filtres), StringComparison.Ordinal);
        var lues = new List<(Notification N, string CodeTarif, DateTime? Cfe, DateTime? Arrivee, decimal Tva)>();
        await using (var r = await LecteurArticles.Lire(cnx, tx, sql, ct, [.. parametres]))
            while (await r.ReadAsync(ct))
            {
                string T(string col) => FormeLigne.Texte(r, col).Trim();
                DateTime? D(string col) => r[col] is DateTime x ? x : null;
                var nomDossier = T("NomDemande").Length > 0 ? T("NomDemande") : T("Denomination");
                var civilite = T("Civilite");
                var entreprise = ((civilite == "PM" ? "" : civilite) + " " + T("Denomination")).Trim();
                var facture = T("Facture").Length > 0 ? T("Facture") : T("NumDemande");
                lues.Add((new Notification(Convert.ToInt32(r["Id"], CultureInfo.InvariantCulture), Convert.ToInt32(r["Affaire"], CultureInfo.InvariantCulture),
                        D("Generation"), T("NumeroGestion"), T("Siren"), nomDossier, T("Chrono"), 0m, T("Greffe"), T("NomGreffe"), T("CodeGreffe"),
                        T("AbregeClient"), T("TypeNotif"), facture, r["Encaissement"] is DBNull ? null : Convert.ToInt32(r["Encaissement"], CultureInfo.InvariantCulture),
                        Convert.ToInt32(r["Edi"], CultureInfo.InvariantCulture) == 1, T("Contact"), entreprise),
                    T("CodeTarif"), D("DateCfe"), D("DateArrivee"), CriteresConsultation.Decimal(r, "TauxTva") ?? 0m));
            }
        var horsCorresp = await HorsCorrespondanceAsync(cnx, tx, ct);
        var prix = new Dictionary<string, Prix?>(StringComparer.Ordinal);
        var notifications = new List<Notification>();
        foreach (var (n, codeTarif, cfe, arrivee, tva) in lues)
            notifications.Add(n with { Montant = await MontantAsync(cnx, tx, codeTarif, cfe ?? arrivee ?? aujourdhui, tva, horsCorresp, aujourdhui, prix, ct) });
        return Trier(notifications);
    }

    /// <summary>L'ordre de la liste (:903) : en EDI le code greffe d'abord, puis le n° chrono, le libellé du greffe, la notification.</summary>
    internal static List<Notification> Trier(IEnumerable<Notification> n) =>
        [.. n.OrderBy(x => x.Edi ? x.CodeGreffe : "", StringComparer.Ordinal).ThenBy(x => x.Chrono, StringComparer.Ordinal)
             .ThenBy(x => x.Greffe, StringComparer.Ordinal).ThenBy(x => x.Id)];

    /// <summary>Les charges de l'article principal en vigueur (ChargementSQL) : son type et ses montants, null sans article.</summary>
    private sealed record Prix(string Type, decimal Ht, decimal Bodacc, decimal Inpi, decimal Debours);

    /// <summary>RetournerMontantNotif (:970-999) : 0 sans code tarif, pour un code hors correspondance ou sans article principal en vigueur.</summary>
    private static async Task<decimal> MontantAsync(SqlConnection cnx, SqlTransaction? tx, string codeTarif, DateTime dateReference, decimal tauxTva,
        string horsCorresp, DateTime aujourdhui, Dictionary<string, Prix?> cache, CancellationToken ct)
    {
        if (codeTarif.Length == 0 || horsCorresp.Contains(codeTarif, StringComparison.Ordinal)) return 0m;
        var code = await FacturationV2.CorrespondanceAsync(cnx, tx, codeTarif, dateReference, ct);
        if (string.IsNullOrEmpty(code)) return 0m;
        if (!cache.TryGetValue(code, out var p))
        {
            await using (var r = await LecteurArticles.Lire(cnx, tx, $"""
                SELECT v.ARTCL_TYPE_ARTICLE, pv.Ht, pv.Bo, pv.Inpi, pv.De
                FROM (SELECT @code AS Code) AS o
                CROSS APPLY {LecteurEditionTarifs.EnVigueur("v2.", "o.Code")} AS v
                {LecteurEditionTarifs.Prix("v2.", "v", "pv")}
                """, ct, new SqlParameter("@code", code), new SqlParameter("@le", System.Data.SqlDbType.DateTime) { Value = aujourdhui.Date.AddDays(1).AddSeconds(-1) }))
                p = await r.ReadAsync(ct)
                    ? new Prix(FormeLigne.Texte(r, "ARTCL_TYPE_ARTICLE").Trim(), CriteresConsultation.Decimal(r, "Ht") ?? 0m, CriteresConsultation.Decimal(r, "Bo") ?? 0m,
                               CriteresConsultation.Decimal(r, "Inpi") ?? 0m, CriteresConsultation.Decimal(r, "De") ?? 0m)
                    : null;
            cache[code] = p;
        }
        // ChargementSQL ne charge les totaux que d'un principal (ARTICLE.cls:153-159) : un autre type vaut 0.
        if (p is null || !string.Equals(p.Type, "PR", StringComparison.OrdinalIgnoreCase)) return 0m;
        return Math.Round((p.Ht != 0m ? p.Ht * (1m + tauxTva / 100m) : 0m) + p.Bodacc + p.Inpi + p.Debours, 2, MidpointRounding.AwayFromZero);
    }

    /// <summary>« CodesTarifsHorsCorresp » de commun.RIG_PARAMETRE (GetRigParametreByNom : la ligne du greffe, sinon la ligne commune) ; vide sans elle.</summary>
    private static async Task<string> HorsCorrespondanceAsync(SqlConnection cnx, SqlTransaction? tx, CancellationToken ct)
    {
        if (!await LecteurArticles.TableAsync(cnx, tx, ArticlesInscriptionV2.Table, ct)) return "";
        var duGreffe = await LecteurArticles.TableAsync(cnx, tx, "v2.INFO_GREFFE", ct)
            ? "OR PARAM_CODE_GREFFE IN (SELECT CODE_GREFFE FROM v2.INFO_GREFFE)" : "";
        await using var r = await LecteurArticles.Lire(cnx, tx, $"""
            SELECT TOP (1) ISNULL(PARAM_VALEUR_STRING, '') FROM {ArticlesInscriptionV2.Table}
            WHERE PARAM_NOM = 'CodesTarifsHorsCorresp' AND (PARAM_CODE_GREFFE IS NULL {duGreffe})
            ORDER BY CASE WHEN PARAM_CODE_GREFFE IS NULL THEN 1 ELSE 0 END, PARAM_ID
            """, ct);
        return await r.ReadAsync(ct) ? r.GetString(0) : "";
    }
}

/// <summary>« Lettres-chèques des notifications » (PROC_EDNOTIF) : la liste de frmEditionNotification (voir l'en-tête d'EcrivainNotificationsLc.cs).
/// RIG v2 ne charge rien à l'ouverture (« Charger », CmdCharger_Click) : la liste s'ouvre vide, la recherche donne les lignes.</summary>
internal sealed class LecteurNotificationsLc : IRechercheEcran
{
    public string Procedure => "PROC_EDNOTIF";

    public IReadOnlyCollection<string> Criteres { get; } =
    [
        NotificationsLcV2.CritereEdi, NotificationsLcV2.CritereDu, NotificationsLcV2.CritereAu, NotificationsLcV2.CritereGreffe, NotificationsLcV2.CritereSiren,
        NotificationsLcV2.CritereRejets, NotificationsLcV2.CritereSupprimees, NotificationsLcV2.CriterePayees, NotificationsLcV2.CritereGratuites,
        NotificationsLcV2.CritereServices,
    ];

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => Task.FromResult(new LignesLues([], 0));

    public async Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        if (NotificationsLcV2.Lire(recherche, aujourdhui) is not { } criteres) return new LignesLues([], 0);
        var lues = await NotificationsLcV2.LireAsync(baseGreffe, null, criteres, null, aujourdhui, ct);
        if (!string.IsNullOrWhiteSpace(recherche.Texte))
        {
            var t = recherche.Texte.Trim();
            lues = [.. lues.Where(n => new[] { n.Dossier, n.Siren, n.NomDossier, n.Greffe, n.Facture, n.Affaire.ToString(CultureInfo.InvariantCulture) }
                .Any(x => x.Contains(t, StringComparison.OrdinalIgnoreCase)))];
        }
        return new LignesLues([.. lues.Take(plafond).Select(Ligne)], lues.Count);
    }

    internal static LigneLue Ligne(NotificationsLcV2.Notification n)
    {
        var etat = n.Encaissement switch
        {
            > 1 => "réglée",
            1 => "supprimée",
            -1 => "rejetée",
            _ => n.Montant == 0m ? "gratuite" : "à régler",
        };
        if (n.Montant == 0m && n.Encaissement is not > 1) etat = "gratuite";
        return new LigneLue($"Affaire {n.Affaire}",
            FormeLigne.Joindre(n.Generation?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture), $"dossier {n.Dossier}", n.NomDossier,
                $"chrono {n.Chrono}", n.Type, n.Greffe, CriteresConsultation.Euros(n.Montant), $"facture {n.Facture}", n.AbregeClient, etat),
            n.Edi ? NotificationsLcV2.GroupeEdi : NotificationsLcV2.GroupeNormal,
            n.Encaissement > 1 ? "Validee" : !n.Payable || n.Encaissement == 1 ? "EnCours" : "AFaire", [])
        {
            Id = n.Cle,
            Erreur = n.Encaissement == -1 && n.Payable ? "Notification refusée par le greffe destinataire : décochez-la si elle ne se paie pas." : null,
        };
    }
}

/// <summary>« Lettres-chèques des notifications » (PROC_EDNOTIF) : récapitulatif, lettres-chèques, virement, suppression et rétablissement (voir l'en-tête).</summary>
internal sealed class EcrivainNotificationsLc : IEcrivainEcran
{
    public string Procedure => "PROC_EDNOTIF";
    public string Ecran => "Lettres-chèques des notifications";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    internal const string Recapitulatif = "Récapitulatif de la sélection", Cheques = "Chèques de paiement", Virement = "Paiement par virement",
                          Supprimer = "Supprimer", Retablir = "Rétablir";
    internal const string ParamBanque = EcrivainLettresChequesGroupees.ParamBanque, ParamNumero = EcrivainLettresChequesGroupees.ParamNumero;

    // lsvNotif_ItemCheck (:2402-2411) : ce qui ne se coche pas.
    internal const string Gratuite = "Cette notification est gratuite et ne peut pas être sélectionnée. Elle n'est affichée qu'à titre d'information.",
                          Payee = "Cette notification a déjà été réglée et ne peut pas être sélectionnée. Elle n'est affichée qu'à titre d'information.";

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        var nom = geste.Demande.Nom;
        if (nom is not (Recapitulatif or Cheques or Virement or Supprimer or Retablir))
            return IssueGeste.Refuser($"Geste « {nom} » inconnu des lettres-chèques des notifications : {Recapitulatif}, {Cheques}, {Virement}, {Supprimer} ou {Retablir}.");
        var lettres = nom is Supprimer or Retablir;
        var aucune = lettres ? "Aucune lettre-chèque n'est sélectionnée dans la liste." : "Aucune affaire n'est sélectionnée dans la liste.";
        var erreurs = new List<ChampEnErreur>();
        var ids = new List<int>();
        foreach (var id in geste.Demande.Ids.Distinct(StringComparer.Ordinal))
            if (int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var n)) ids.Add(n);
            else erreurs.Add(IssueGeste.Ligne(id, "Cette ligne ne se lit pas : relisez la liste."));
        if (ids.Count == 0) return IssueGeste.Refuser(aucune, erreurs);

        var lues = await NotificationsLcV2.LireAsync(geste.Base, geste.Transaction, null, ids, geste.Maintenant, ct);
        foreach (var id in ids.Where(i => lues.All(l => l.Id != i)))
            erreurs.Add(IssueGeste.Ligne(id.ToString(CultureInfo.InvariantCulture), "Cette notification n'est plus à régler dans la base du greffe : relisez la liste."));
        if (lues.Count == 0) return IssueGeste.Refuser(erreurs.Count == 1 ? erreurs[0].Message : aucune, erreurs);
        // Une liste de RIG v2 est d'un seul mode (EDNOTIF ou EDNOTIFEDI) : celui de la première ligne cochée.
        var edi = lues[0].Edi;
        var retenues = new List<NotificationsLcV2.Notification>();
        foreach (var l in lues)
        {
            if (l.Edi != edi)
                erreurs.Add(IssueGeste.Ligne(l.Cle, edi ? "Cette notification n'est pas d'un greffe EDI : cochez-la dans la liste des autres greffes."
                                                       : "Cette notification est d'un greffe EDI : cochez-la dans la liste des greffes EDI."));
            else if (l.Montant == 0m) erreurs.Add(IssueGeste.Ligne(l.Cle, Gratuite));
            else if (l.Encaissement > 1) erreurs.Add(IssueGeste.Ligne(l.Cle, Payee));
            else retenues.Add(l);
        }
        if (nom == Supprimer) return await SupprimerAsync(geste, retenues, erreurs, ct);
        if (nom == Retablir) return await RetablirAsync(geste, retenues, edi, erreurs, ct);
        if (retenues.Count == 0) return IssueGeste.Refuser(erreurs.Count == 1 ? erreurs[0].Message : aucune, erreurs);
        if (nom == Recapitulatif) return await RecapitulatifAsync(geste, retenues, edi, erreurs, ct);
        return await PayerAsync(geste, nom == Cheques, retenues, edi, erreurs, ct);
    }

    private static string Valeur(GesteEnCours geste, string libelle) => geste.Demande.Valeurs.GetValueOrDefault(libelle)?.Trim() ?? "";

    /// <summary>cmdSupprimer_Click (:2192-2233) : NTFXML_ID_ENCMT = 1 pour une notification à régler (NULL ou 0) ; une rejetée ou déjà supprimée est
    /// ignorée, comme RIG v2 (« … rejetées et déjà payées seront ignorées »), en rouge.</summary>
    private static async Task<IssueGeste> SupprimerAsync(GesteEnCours geste, List<NotificationsLcV2.Notification> retenues, List<ChampEnErreur> erreurs,
        CancellationToken ct)
    {
        var faites = new List<NotificationsLcV2.Notification>();
        foreach (var l in retenues)
            if (l.Encaissement is null or 0) faites.Add(l);
            else erreurs.Add(IssueGeste.Ligne(l.Cle, l.Encaissement == 1 ? "Cette lettre-chèque est déjà supprimée." : "Une notification rejetée n'est pas supprimée : elle est ignorée."));
        if (faites.Count == 0) return IssueGeste.Refuser(erreurs.Count == 1 ? erreurs[0].Message : "Aucune lettre-chèque n'est sélectionnée dans la liste.", erreurs);
        foreach (var l in faites)
            await geste.EcrireAsync("UPDATE v2.NOTIFICATION_RCS_XML SET NTFXML_ID_ENCMT = 1 WHERE NTFXML_ID_NTFXML = @id AND (NTFXML_ID_ENCMT IS NULL OR NTFXML_ID_ENCMT = 0)",
                ct, new SqlParameter("@id", l.Id));
        return new IssueGeste.Fait($"{Nombre(faites.Count, "lettre-chèque supprimée", "lettres-chèques supprimées")} : {string.Join(", ", faites.Select(l => $"affaire {l.Affaire}"))}."
                                   + Rouges(erreurs),
            [.. faites.Select(l => new TraceGeste("dossier", $"la notification n° {l.Id} de l'affaire {l.Affaire}", l.Cle, "a modifie", new { Encaissement = l.Encaissement }, new { Encaissement = 1 }))],
            [.. faites.Select(l => l.Cle)]) { Erreurs = [.. erreurs] };
    }

    /// <summary>cmdRetablir_Click (:1838-1879) : une supprimée (1) revient à régler, NULL (0 pour un greffe EDI) ; les autres sont ignorées.</summary>
    private static async Task<IssueGeste> RetablirAsync(GesteEnCours geste, List<NotificationsLcV2.Notification> retenues, bool edi, List<ChampEnErreur> erreurs,
        CancellationToken ct)
    {
        var faites = new List<NotificationsLcV2.Notification>();
        foreach (var l in retenues)
            if (l.Encaissement == 1) faites.Add(l);
            else erreurs.Add(IssueGeste.Ligne(l.Cle, "Seules les lettres-chèques en état supprimé sont rétablies."));
        if (faites.Count == 0) return IssueGeste.Refuser(erreurs.Count == 1 ? erreurs[0].Message : "Aucune lettre-chèque n'est sélectionnée dans la liste.", erreurs);
        foreach (var l in faites)
            await geste.EcrireAsync($"UPDATE v2.NOTIFICATION_RCS_XML SET NTFXML_ID_ENCMT = {(edi ? "0" : "NULL")} WHERE NTFXML_ID_NTFXML = @id AND NTFXML_ID_ENCMT = 1",
                ct, new SqlParameter("@id", l.Id));
        return new IssueGeste.Fait($"{Nombre(faites.Count, "lettre-chèque rétablie", "lettres-chèques rétablies")} : {string.Join(", ", faites.Select(l => $"affaire {l.Affaire}"))}."
                                   + Rouges(erreurs),
            [.. faites.Select(l => new TraceGeste("dossier", $"la notification n° {l.Id} de l'affaire {l.Affaire}", l.Cle, "a modifie", new { Encaissement = 1 }, new { Encaissement = edi ? (int?)0 : null }))],
            [.. faites.Select(l => l.Cle)]) { Erreurs = [.. erreurs] };
    }

    /// <summary>EditListeNotif (:1081-1177) : la liste des notifications cochées dans la file des éditions, sans écriture.</summary>
    private static async Task<IssueGeste> RecapitulatifAsync(GesteEnCours geste, List<NotificationsLcV2.Notification> retenues, bool edi,
        List<ChampEnErreur> erreurs, CancellationToken ct)
    {
        var lignes = string.Join(" UNION ALL ", retenues.Select((l, i) =>
            $"SELECT {i + 1} AS ID, {l.Affaire} AS AFFAIRE, {Jour(l.Generation)} AS DATE, {Sql(l.Dossier)} AS DOSSIER, {Sql(l.Chrono)} AS NUM_CHRONO, " +
            $"{Decimal(l.Montant)} AS MONTANT, {Sql(l.Greffe)} AS GREFFE, {Sql(l.AbregeClient)} AS ABREGE_CLIENT, {Sql(l.Type)} AS TYPE_NOTIF, " +
            $"{Sql(l.Facture)} AS DEMANDE, {Sql(l.Siren)} AS SIREN"));
        var total = retenues.Sum(l => l.Montant);
        var titre = $"Liste des notifications {(edi ? "EDI " : "")}à régler";
        var (id, edition) = await EncaissementsExpresso.PoserEditionAsync(geste, new EditionsEtatsV2.Etat(NotificationsLcV2.Processus, titre,
            edi ? "Expresso_ListeNotifEDI.rpt" : "Expresso_ListeNotif.rpt", lignes + " ORDER BY ID", retenues.Count, total), "", ct);
        return new IssueGeste.Fait($"{titre} ({Nombre(retenues.Count, "notification", "notifications")}, {CriteresConsultation.Euros(total)}) dans la file des éditions." + Rouges(erreurs),
            [new TraceGeste("demande", $"la {char.ToLowerInvariant(titre[0])}{titre[1..]}", id.ToString(CultureInfo.InvariantCulture), "a cree", null,
                new { Etat = edi ? "Expresso_ListeNotifEDI.rpt" : "Expresso_ListeNotif.rpt", Notifications = retenues.Select(l => l.Id).ToArray(), Total = total })],
            [.. retenues.Select(l => l.Cle)]) { Editions = [edition], Erreurs = [.. erreurs] };
    }

    /// <summary>Une lettre-chèque : sa notification, son numéro, le montant qu'elle paie (le cumul du greffe en EDI), le client à ventiler.</summary>
    private sealed record Ligne(NotificationsLcV2.Notification N, long? Numero, decimal Montant, int Client, string Adresse);

    /// <summary>« Chèques de paiement » et « Paiement par virement » (voir l'en-tête) : tous les contrôles avant la première écriture.</summary>
    private static async Task<IssueGeste> PayerAsync(GesteEnCours geste, bool cheques, List<NotificationsLcV2.Notification> retenues, bool edi,
        List<ChampEnErreur> erreurs, CancellationToken ct)
    {
        var banques = await EcrivainLettresChequesGroupees.BanquesAsync(geste, ct);
        if (banques.Count == 0) return IssueGeste.Refuser("Aucune banque de remboursement n'a été spécifiée. Vous ne pouvez pas éditer de lettres chèques.");
        var champs = new List<ChampEnErreur>();
        var banque = EcrivainLettresChequesGroupees.Choisir(banques, Valeur(geste, ParamBanque));
        if (banque is null)
            champs.Add(new ChampEnErreur(ParamBanque, $"« {Valeur(geste, ParamBanque)} » n'est pas une banque de remboursement : {string.Join(", ", banques.Select(b => b.Libelle))}."));
        long premier = 0;
        if (cheques && banque is not null)
        {
            var saisi = Valeur(geste, ParamNumero);
            if (saisi.Length == 0) premier = banque.Compteur ?? 1;
            else if (saisi.All(char.IsAsciiDigit) && saisi.Length <= 9) premier = long.Parse(saisi, CultureInfo.InvariantCulture);
            else champs.Add(new ChampEnErreur(ParamNumero, "Le numéro de la lettre-chèque ne se saisit qu'en chiffres."));
        }
        if (champs.Count > 0) return IssueGeste.Refuser(champs[0].Message, champs);
        int? dgreffe = null;
        if (edi)
        {
            // Solde_FacturesEDI (:2004-2014) : le client spécial des notifications EDI.
            await using (var r = await geste.LireAsync("SELECT TOP (1) Id FROM rec.Client WHERE Abrege = 'DGREFFE' ORDER BY Id", ct))
                if (await r.ReadAsync(ct)) dgreffe = r.GetInt32(0);
            if (dgreffe is null) return IssueGeste.Refuser("Le client spécial pour les notifications EDI 'DGREFFE' est introuvable. Veuillez contacter AMITEL pour demander la création de ce client.");
        }
        var decroissant = string.Equals(await FacturationV2.ReglageAsync(geste, "EXPRESSO_LC_ORDRE_NUM", ct), "D", StringComparison.OrdinalIgnoreCase);
        var pas = decroissant ? -1 : 1;

        // Les lettres et leurs numéros (EditLettreChq :1543-1667) : une par notification, ou une par greffe en EDI (CalculLCEDI).
        var traces = new List<TraceGeste>();
        var lignes = new List<Ligne>();
        if (edi)
        {
            var numero = premier;
            foreach (var g in retenues.GroupBy(l => l.CodeGreffe))
            {
                var cumul = g.Sum(l => l.Montant);
                var adresse = await AdresseClientGreffeAsync(geste, g.Key, ct);
                foreach (var l in g) lignes.Add(new Ligne(l, cheques ? numero : null, cumul, dgreffe!.Value, adresse));
                numero += pas;
            }
        }
        else
        {
            var clients = new Dictionary<string, (int Id, string Adresse)>(StringComparer.Ordinal);
            var numero = premier;
            foreach (var l in retenues)
            {
                if (!clients.TryGetValue(l.CodeGreffe, out var client))
                {
                    client = await ClientGreffeAsync(geste, l, traces, ct);
                    clients[l.CodeGreffe] = client;
                }
                lignes.Add(new Ligne(l, cheques ? numero : null, l.Montant, client.Id, client.Adresse));
                numero += pas;
            }
        }

        // Les encaissements (Solde_Factures :2105-2190 ; Solde_FacturesEDI :1991-2103).
        var utilisateur = await DemandeClotureeV2.UtilisateurV2Async(geste, ct);
        var payeur = "GTC " + await VilleGreffeAsync(geste, ct);
        var jour = geste.Maintenant.Date;
        var encaissements = new List<int>();
        foreach (var lot in edi ? lignes.GroupBy(l => l.N.CodeGreffe).Select(g => g.ToList()) : lignes.Select(l => new List<Ligne> { l }))
        {
            var premiere = lot[0];
            var arrivee = await EcrivainLettresChequesGroupees.ArriveeAsync(geste, premiere.N.Affaire, ct);
            var idEncaissement = await CreationV2.InsererAsync(geste, "v2.ENCAISSEMENT", "ENCMT_ID_ENCMT", new Dictionary<string, object?>
            {
                ["ENCMT_ID_ARRV"] = arrivee is 0 ? null : arrivee, ["ENCMT_MONTANT"] = -premiere.Montant, ["ENCMT_DATE_ENCAISSEMENT"] = jour,
                ["ENCMT_COMPTE_BANCAIRE_REMIS"] = null, ["ENCMT_NUMERO_TITRE"] = premiere.Numero?.ToString(CultureInfo.InvariantCulture),
                ["ENCMT_DESIGNATION_BANQUE"] = EncaissementsExpresso.Couper(banque!.Nom.Trim(), 99), ["ENCMT_DESIGNATION_PAYEUR"] = EncaissementsExpresso.Couper(payeur.Trim(), 99),
                ["ENCMT_ID_UTLST"] = utilisateur, ["ENCMT_MODE_PAIEMENT"] = banque.Mode, ["ENCMT_ORIGINE"] = "NTF", ["ENCMT_DATE_TVA"] = null, ["ENCMT_REMIS"] = null,
                ["ENCMT_ID_BANQU"] = null, ["ENCMT_COMMENTAIRE"] = edi ? EncaissementsExpresso.Couper(premiere.N.Greffe, 255) : null, ["ENCMT_RECU_ID_ADRBS"] = null,
                ["ENCMT_GUID"] = null,
            }, ct);
            await SignatureNf525V2.NouvelEncaissementAsync(geste, idEncaissement, ct);
            foreach (var l in lot)
            {
                await CreationV2.InsererAsync(geste, "v2.VENTILATION", "VENTI_ID_VENTI", new Dictionary<string, object?>
                {
                    ["VENTI_ID_PYEUR"] = null, ["VENTI_ID_ENCMT"] = idEncaissement, ["VENTI_ID_AFFRE"] = l.N.Affaire, ["VENTI_ID_CLIEN"] = l.Client,
                    ["VENTI_MONTANT"] = -l.N.Montant, ["VENTI_DATE_DEMANDE_TPG"] = null, ["VENTI_DATE_VENTILATION"] = jour,
                }, ct);
                await geste.EcrireAsync("UPDATE v2.NOTIFICATION_RCS_XML SET NTFXML_ID_ENCMT = @e WHERE NTFXML_ID_NTFXML = @id", ct,
                    new SqlParameter("@e", idEncaissement), new SqlParameter("@id", l.N.Id));
            }
            encaissements.Add(idEncaissement);
            var cle = idEncaissement.ToString(CultureInfo.InvariantCulture);
            traces.Add(new TraceGeste("encaissement", $"l'encaissement n° {cle}", cle, "a cree", null,
                new { Montant = -premiere.Montant, Mode = banque.Mode, Banque = banque.Code, Titre = premiere.Numero, Origine = "NTF", Notifications = lot.Select(l => l.N.Id).ToArray() }));
        }

        var editions = new List<EditionGeste>();
        var duplicata = false;
        var numeros = lignes.Where(l => l.Numero is not null).Select(l => l.Numero!.Value).Distinct().ToList();
        if (cheques)
        {
            // Le compteur : le dernier numéro imprimé, + 1 (- 1 en décroissant) (:2091-2097, :2178-2184).
            var suivant = (decroissant ? numeros.Min() : numeros.Max()) + pas;
            await geste.EcrireAsync("UPDATE v2.BANQUE SET BANQU_LC_COMPTEUR = @n WHERE BANQU_ID_BANQU = @b", ct,
                new SqlParameter("@n", suivant), new SqlParameter("@b", banque.Id));
            traces.Add(new TraceGeste("reglage", $"le compteur des lettres-chèques de la banque {banque.Code}", banque.Id.ToString(CultureInfo.InvariantCulture),
                "a modifie", new { Compteur = banque.Compteur }, new { Compteur = suivant }));
            var requete = RequeteLettres(lignes, edi);
            var titre = numeros.Count == 1 ? $"Lettre-chèque n° {numeros[0]}" : $"Lettres-chèques n° {numeros[0]} à {numeros[^1]}";
            var total = lignes.GroupBy(l => l.Numero).Sum(g => g.First().Montant);
            editions.Add((await EncaissementsExpresso.PoserEditionAsync(geste, new EditionsEtatsV2.Etat(NotificationsLcV2.Processus, titre,
                $"{banque.Modele}_{(edi ? "NotifEDI" : "Notif")}.rpt", requete, lignes.Count, total), lignes[0].N.NomGreffe, ct)).Edition);
            duplicata = await DemandeClotureeV2.ParametreGreffeAsync(geste, "GRPAR_DUPLICATA_LETTRE_CHEQUE", ct) is { } d && Convert.ToBoolean(d, CultureInfo.InvariantCulture);
            if (duplicata)
                editions.Add((await EncaissementsExpresso.PoserEditionAsync(geste, new EditionsEtatsV2.Etat(NotificationsLcV2.Processus, titre + " (duplicata)",
                    edi ? "Expresso_CHEQUE_NOTIFDEDI.rpt" : "Expresso_CHEQUE_NOTIFD.rpt", requete, lignes.Count, total), lignes[0].N.NomGreffe, ct)).Edition);
        }
        var payees = lignes.Count;
        var somme = retenues.Sum(l => l.Montant);
        var message = (cheques
                          ? $"{(numeros.Count == 1 ? $"Lettre-chèque n° {numeros[0]}" : $"{numeros.Count} lettres-chèques, n° {numeros[0]} à {numeros[^1]}")} ({banque.Libelle})"
                          : $"Virement ({banque.Libelle})")
                      + $" : {Nombre(payees, "notification réglée", "notifications réglées")} pour {CriteresConsultation.Euros(somme)}, "
                      + $"{(encaissements.Count == 1 ? "encaissement n° " : "encaissements n° ")}{string.Join(", ", encaissements)}."
                      + (cheques ? $" Prochaine lettre-chèque : n° {(decroissant ? numeros.Min() : numeros.Max()) + pas}." : "")
                      + (editions.Count > 0 ? $" {(numeros.Count == 1 ? "La lettre-chèque" : "Les lettres-chèques")}{(duplicata ? " et le duplicata sont" : numeros.Count == 1 ? " est" : " sont")} dans la file des éditions." : "")
                      + Rouges(erreurs);
        return new IssueGeste.Fait(message, [.. traces], [.. retenues.Select(l => l.Cle)]) { Editions = [.. editions], Erreurs = [.. erreurs] };
    }

    /// <summary>
    /// Le client divers du greffe destinataire d'une notification du mode normal (EditLettreChq :1338-1508) : le client nommé du libellé du greffe
    /// et marqué <see cref="NotificationsLcV2.BlocNotes"/>, qui a une adresse ; créé s'il manque, sinon sa première adresse remise à celle du greffe.
    /// Rend son id et l'adresse de la lettre (ADRESSE_GREFFE, :1597-1600).
    /// </summary>
    private static async Task<(int Id, string Adresse)> ClientGreffeAsync(GesteEnCours geste, NotificationsLcV2.Notification n, List<TraceGeste> traces,
        CancellationToken ct)
    {
        int? idClient = null;
        await using (var r = await geste.LireAsync("""
            SELECT TOP (1) c.Id FROM rec.Client AS c INNER JOIN rec.ClientAdresse AS a ON a.IdClient = c.Id
            WHERE c.Nom = @nom AND c.BlocNotes = @bloc ORDER BY c.Id
            """, ct, new SqlParameter("@nom", n.Greffe), new SqlParameter("@bloc", NotificationsLcV2.BlocNotes)))
            if (await r.ReadAsync(ct)) idClient = r.GetInt32(0);

        // L'adresse du greffe (CODE_GREFFE LEFT JOIN TYPE_VOIE) : la voie, le code postal, la localité (« CEDEX »), la suite, la boîte postale.
        string? numVoie = null, complement = null, typeVoie = null, nomVoie = null, cp = null, localite = null, suite = null, bp = null, ligne = " ", ville = "";
        var typesVoie = await LecteurArticles.TableAsync(geste.Base, geste.Transaction, "v2.TYPE_VOIE", ct);
        var trouve = false;
        await using (var r = await geste.LireAsync($"""
            SELECT cg.R_CODEGREFFE_NUM_VOIE, cg.R_CODEGREFFE_COMPLEMENT_NO, cg.R_CODEGREFFE_TYPE_VOIE, cg.R_CODEGREFFE_NOM_VOIE, cg.R_CODEGREFFE_CODE_POSTAL,
                   cg.R_CODEGREFFE_LOCALITE_POSTALE, cg.R_CODEGREFFE_CEDEX, cg.R_CODEGREFFE_SUITE_ADRESSE, cg.R_CODEGREFFE_BOITE_POSTALE,
                   {(typesVoie ? "(SELECT TOP (1) tv.R_TYPEVOIE_LIBELLE_ECRAN FROM v2.TYPE_VOIE AS tv WHERE tv.R_TYPEVOIE_VALEUR = cg.R_CODEGREFFE_TYPE_VOIE)" : "CAST(NULL AS varchar(35))")} AS LibelleVoie
            FROM v2.CODE_GREFFE AS cg WHERE cg.R_CODEGREFFE_VALEUR = @g
            """, ct, new SqlParameter("@g", n.CodeGreffe)))
            if (await r.ReadAsync(ct))
            {
                trouve = true;
                string? T(int i) => r.IsDBNull(i) ? null : Convert.ToString(r.GetValue(i), CultureInfo.InvariantCulture)?.Trim();
                (numVoie, complement, typeVoie, nomVoie, cp, localite, suite, bp) = (T(0), T(1), T(2), T(3), T(4), T(5), T(7), T(8));
                ligne = $"{$"{$"{numVoie} {complement}".Trim()} {T(9)}".Trim()} {nomVoie}".Trim();
                if (ligne.Length == 0) ligne = " ";
                ville = (localite ?? "") + (string.IsNullOrWhiteSpace(T(6)) ? "" : " CEDEX " + T(6));
                if (!string.IsNullOrWhiteSpace(bp)) ligne = $"{ligne.Trim()}{(ligne.Trim().Length > 0 ? "\r\n" : "")}B.P. {bp}".Trim();
            }
        int? idAdresse = trouve ? await AdresseBaseAsync(geste, numVoie, complement, typeVoie, nomVoie, cp, localite, suite, bp, ct) : null;
        var valeurs = new Dictionary<string, object?>
        {
            ["LigneAdresse"] = ligne, ["CodePostal"] = cp ?? "", ["Localite"] = ville, ["SuiteAdresse"] = suite ?? "", ["Pays"] = "FRA", ["IdAdresse"] = idAdresse,
        };
        if (idClient is null)
        {
            var id = await geste.InsererAsync("rec.Client", "Id", new Dictionary<string, object?>
            {
                ["Abrege"] = "TEMPO", ["NumeroCompte"] = "41100100", ["Nom"] = n.Greffe, ["Type"] = "D", ["Statut"] = "A", ["ModePaiement"] = "CH",
                ["AssujettiTva"] = true, ["ReleveFacture"] = true, ["BlocNotes"] = NotificationsLcV2.BlocNotes, ["EstComptePc"] = false, ["EstCompteWeb"] = false,
                ["DateDerniereModification"] = geste.Maintenant, ["IdCompteRattachement"] = geste.Agent.Id,
            }, ct);
            var abrege = "DI" + id.ToString("D8", CultureInfo.InvariantCulture);
            await geste.EcrireAsync("UPDATE rec.Client SET Abrege = @a WHERE Id = @id", ct, new SqlParameter("@a", abrege), new SqlParameter("@id", id));
            if (trouve)
                await geste.InsererAsync("rec.ClientAdresse", "Id", new Dictionary<string, object?>(valeurs) { ["IdClient"] = id, ["ParDefaut"] = true, ["TypeAdresse"] = "P" }, ct);
            traces.Add(new TraceGeste("client", $"le client {abrege} ({n.Greffe})", id.ToString(CultureInfo.InvariantCulture), "a cree", null,
                new { Abrege = abrege, Nom = n.Greffe, Greffe = n.CodeGreffe }));
            idClient = id;
        }
        else if (trouve)
        {
            await geste.EcrireAsync("""
                UPDATE rec.ClientAdresse SET LigneAdresse = @ligne, CodePostal = @cp, Localite = @localite, SuiteAdresse = @suite, Pays = 'FRA', IdAdresse = @adresse
                WHERE Id = (SELECT TOP (1) x.Id FROM rec.ClientAdresse AS x WHERE x.IdClient = @c ORDER BY x.Id)
                """, ct, new SqlParameter("@ligne", ligne), new SqlParameter("@cp", cp ?? ""), new SqlParameter("@localite", ville), new SqlParameter("@suite", suite ?? ""),
                new SqlParameter("@adresse", (object?)idAdresse ?? DBNull.Value), new SqlParameter("@c", idClient.Value));
            traces.Add(new TraceGeste("client", $"l'adresse du client du greffe {n.Greffe}", idClient.Value.ToString(CultureInfo.InvariantCulture), "a modifie", null,
                new { Ligne = ligne, CodePostal = cp, Localite = ville }));
        }
        var adresse = ligne + "\r\n" + (string.IsNullOrWhiteSpace(suite) ? "" : suite + "\r\n") + (cp ?? "") + " " + ville;
        return (idClient.Value, adresse);
    }

    /// <summary>RigInsertAdresseBaseEx (RigDatabase\dbo\Stored Procedures\RigInsertAdresseBaseEx.sql) dans rec.Adresse : null pour une adresse
    /// incomplète (ni voie ni ville, sans code postal en France, sans ville, un numéro sans voie) ; une adresse identique est reprise.
    /// Aussi celle du non-inscrit créé depuis une commande web (CreationNonInscritCommandesWeb.cs, AdresseBaseProcedure de NéoRIG).</summary>
    internal static async Task<int?> AdresseBaseAsync(GesteEnCours geste, string? numVoie, string? complement, string? typeVoie, string? nomVoie, string? cp,
        string? ville, string? suite, string? bp, CancellationToken ct)
    {
        static string? V(string? s) => string.IsNullOrEmpty(s) ? null : s;
        (numVoie, complement, typeVoie, nomVoie, cp, ville, suite, bp) = (V(numVoie), V(complement), V(typeVoie), V(nomVoie), V(cp), V(ville), V(suite), V(bp));
        if ((numVoie is null && complement is null && typeVoie is null && nomVoie is null && cp is null && ville is null) || cp is null || ville is null
            || ((numVoie is not null || complement is not null) && nomVoie is null))
            return null;
        await using (var r = await geste.LireAsync("""
            SELECT TOP (1) Id FROM rec.Adresse
            WHERE ISNULL(NumeroVoie, '') = ISNULL(@num, '') AND ISNULL(ComplementNumero, '') = ISNULL(@compl, '') AND ISNULL(TypeVoie, '') = ISNULL(@type, '')
              AND ISNULL(NomVoie, '') = ISNULL(@voie, '') AND ISNULL(CodePostal, '') = ISNULL(@cp, '') AND ISNULL(Localite, '') = ISNULL(@ville, '')
              AND ISNULL(Pays, '') = 'FRA' AND ISNULL(PreAdresse, '') = '' AND ISNULL(SuiteAdresse, '') = ISNULL(@suite, '') AND ISNULL(BoitePostale, '') = ISNULL(@bp, '')
              AND ISNULL(Cedex, '') = '' AND ISNULL(TypeSpecial, '') = '' AND ISNULL(ValeurSpecial, '') = ''
            ORDER BY Id
            """, ct, P("@num", numVoie), P("@compl", complement), P("@type", typeVoie), P("@voie", nomVoie), P("@cp", cp), P("@ville", ville), P("@suite", suite), P("@bp", bp)))
            if (await r.ReadAsync(ct)) return r.GetInt32(0);
        return await geste.InsererAsync("rec.Adresse", "Id", new Dictionary<string, object?>
        {
            ["NumeroVoie"] = numVoie, ["ComplementNumero"] = complement, ["TypeVoie"] = typeVoie, ["NomVoie"] = nomVoie, ["CodePostal"] = cp, ["Localite"] = ville,
            ["Pays"] = "FRA", ["EtatInfo"] = "1", ["SuiteAdresse"] = suite, ["BoitePostale"] = bp,
        }, ct);
    }

    private static SqlParameter P(string nom, string? valeur) => new(nom, System.Data.SqlDbType.VarChar, 255) { Value = (object?)valeur ?? DBNull.Value };

    /// <summary>RemplirAdresseGreffe (:1001-1018), mode EDI : l'adresse du client du greffe (sa première adresse), en lignes ; vide sans lui.</summary>
    private static async Task<string> AdresseClientGreffeAsync(GesteEnCours geste, string codeGreffe, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT TOP (1) a.LigneAdresse, a.SuiteAdresse, a.CodePostal, a.Localite FROM rec.Client AS c INNER JOIN rec.ClientAdresse AS a ON a.IdClient = c.Id
            WHERE c.CodeGreffe = @g ORDER BY c.Id, a.Id
            """, ct, new SqlParameter("@g", codeGreffe));
        if (!await r.ReadAsync(ct)) return "\r\n ";
        string T(int i) => r.IsDBNull(i) ? "" : r.GetString(i).Trim();
        var lignes = new[] { T(0), T(1), $"{T(2)} {T(3)}".Trim() }.Where(x => x.Length > 0);
        // strGreffeAdresse (:1597-1600) : l'adresse, puis le code postal et la ville, vides en EDI.
        return string.Join("\r\n", lignes) + "\r\n ";
    }

    /// <summary>La ville du greffe (g_Greffe_Ville, ModGeneral.bas:607-619 : R_CODEGREFFE_VILLE du code du greffe, INFO_GREFFE) ; vide sans elle.</summary>
    private static async Task<string> VilleGreffeAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (!await LecteurArticles.TableAsync(geste.Base, geste.Transaction, "v2.INFO_GREFFE", ct)
            || !(await EditionsV2.ColonnesAsync(geste, "v2.CODE_GREFFE", ct)).Contains("R_CODEGREFFE_VILLE")) return "";
        await using var r = await geste.LireAsync("""
            SELECT TOP (1) ISNULL(cg.R_CODEGREFFE_VILLE, '') FROM v2.INFO_GREFFE AS ig INNER JOIN v2.CODE_GREFFE AS cg ON cg.R_CODEGREFFE_VALEUR = ig.CODE_GREFFE
            """, ct);
        return await r.ReadAsync(ct) ? r.GetString(0).Trim() : "";
    }

    /// <summary>Les lignes de ##CHEQUE_NOTIF (EditLettreChq :1548-1659), dans l'ordre de la liste : en EDI le dossier porte le SIREN, le montant et
    /// le numéro sont ceux de la lettre du greffe.</summary>
    private static string RequeteLettres(List<Ligne> lignes, bool edi) => string.Join(" UNION ALL ", lignes.Select((l, i) =>
    {
        var n = l.N;
        var dossier = edi && n.Siren.Length > 0 ? $"{n.Dossier} ({n.Siren})" : n.Dossier;
        // L'ordre du chèque (:1621-1634).
        var ordre = n.Greffe.StartsWith("TGI", StringComparison.OrdinalIgnoreCase) ? "M. le régisseur du " + n.Greffe
                  : n.Greffe.StartsWith("TI", StringComparison.OrdinalIgnoreCase) ? "Tribunal d'instance" + n.Greffe[2..]
                  : n.Greffe;
        return $"SELECT {i + 1} AS ID, {n.Affaire} AS AFFAIRE, {Jour(n.Generation)} AS DATE, {Sql(dossier)} AS DOSSIER, {Sql(n.Chrono)} AS NUM_CHRONO, " +
               $"{Decimal(l.Montant)} AS MONTANT, {Sql(n.NomGreffe)} AS GREFFE, {Sql(l.Adresse)} AS ADRESSE_GREFFE, {Sql(n.AbregeClient)} AS ABREGE_CLIENT, " +
               $"{Sql(n.Type)} AS TYPE_NOTIF, {Sql(n.Facture)} AS DEMANDE, {Sql(NombreEnLettres.Euros(l.Montant))} AS MONTANTLETTRES, " +
               $"{Sql(l.Numero?.ToString(CultureInfo.InvariantCulture) ?? "")} AS NUM_CHEQUE, {Sql(ordre)} AS ORDRE_CHEQUE, {Sql(n.NomEntreprise)} AS NOM_ENTREPRISE, " +
               $"{Sql(n.Contact)} AS NOM_CONTACT";
    })) + " ORDER BY ID";

    private static string Sql(string s) => "'" + s.Replace("'", "''", StringComparison.Ordinal) + "'";

    private static string Decimal(decimal m) => m.ToString("0.00", CultureInfo.InvariantCulture);

    private static string Jour(DateTime? d) => d is { } x ? $"CAST('{x.ToString("yyyyMMdd", CultureInfo.InvariantCulture)}' AS datetime)" : "CAST(NULL AS datetime)";

    private static string Nombre(int n, string un, string plusieurs) => $"{n} {(n > 1 ? plusieurs : un)}";

    private static string Rouges(List<ChampEnErreur> erreurs)
        => erreurs.Count > 0 ? $" {Nombre(erreurs.Count, "ligne refusée", "lignes refusées")}, en rouge." : "";
}
