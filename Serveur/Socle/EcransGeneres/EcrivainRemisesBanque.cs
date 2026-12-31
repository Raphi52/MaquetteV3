using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;

namespace RigV3.Serveur.Socle.EcransGeneres;

// ============================================================
// LES GESTES DE LA BANQUE DE L'EXPRESSO (lot 22 du plan-0b5d53ce, « Expresso 3/6 », 08/12/2026) : la remise en banque, les banques, le
// journal de caisse et le journal des ventes. Descripteurs : Pont/EcransGeneres/ExpressoEncaissements.cs ; lignes : LecteurRemisesBanque.cs.
// Mode d'emploi : EcrivainEcran.cs.
//
// SOURCE FAISANT FOI : le programme VB6 Expresso, D:\RigApplication\Source\VB6\Exe\Rig\RIG_Factu_Expresso :
//   « Remise en banque » (PROC_REMBANQ) :
//   - BORDEREAU DÉFINITIF (frmRemiseBanq.frm, cmdValider_Click :1097-1121 puis RemplirCrystal « D » :725-1034 ; même écriture dans
//     frmRemiseBordereau.frm:324) : au moins un encaissement coché (TestCoche :702-723 : « Aucun encaissement n'est sélectionné dans la
//     liste. ») ; en comptabilité de trésorerie (GRPAR_COMPTA_TRESO_USED), un seul mois et un seul exercice (m_ControleDates :1413-1453) et pas
//     de période « dans la zone critique » du décalage de comptabilisation (m_DansZoneCritique :678-699), et un encaissement comptabilisé
//     déjà remis ne se remet pas (SSDBRBanque_Click :1348-1383). Le numéro : le plus grand ENCMT_REMIS de la base, plus un à chaque banque, à
//     chaque mode, et tous les EXPRESSO_REMISELIMITE encaissements (1000 par défaut, :312, :556-565) ; écrit dans ENCMT_REMIS, puis la banque
//     du mode dans ENCMT_ID_BANQU (:567, :640-649). Le bordereau (Expresso_Remise_Banque.rpt, les seuls modes R_MODEPAIEME_REMIS_VISIBLE,
//     :583-586 ; titre « Bordereau de remise en banque du <jour> » ou « … du <jour> au <jour> », :605-609) est posé dans la file des éditions.
//     Un remboursement (RBT) prend pour payeur le nom du client de sa ventilation (l'abrégé DGREFFE : le commentaire), et sans client RIG v2
//     s'arrête (« Le client de la ventilation du remboursement d'id … est introuvable. Ventilation manquante ? », :485-491).
//   - BROUILLON (cmdImprimer_Click :663-676, RemplirCrystal « B ») : la même numérotation, en négatif, sans rien écrire dans ENCAISSEMENT.
//   - RÉÉDITER LE REMIS (frmReeditRemiseBanque.frm, cmdImprimer_Click :166-209) : les encaissements du remis (INNER JOIN BANQUE sur
//     ENCMT_ID_BANQU), « Aucun encaissement ne correspond à ce n° de remis. » ; titre « Bordereau de remise en banque (duplicata) … ».
//   - ANNULER LE REMIS (frmReeditRemiseBanque.frm, cmdAnnule_Click :135-160) : « Le remis n° X est introuvable. », « Le remis n° X a déjà été
//     comptabilisé : il ne peut pas être annulé » ; « UPDATE ENCAISSEMENT SET ENCMT_REMIS = NULL, ENCMT_ID_BANQU = NULL WHERE ENCMT_REMIS = X ».
//   NF525 : un encaissement remis (ou dont le remis est annulé) et pas encore signé entre dans la file FILE_TRAITEMENT, comme le déclencheur
//   trg_AfterInsertEncaissement de RIG v2 le pose à chaque UPDATE (SignatureNf525V2.cs).
//   Écart nommé : RIG v2 titre le bordereau sur la période de l'écran ; une File de la V3 n'envoie que ses lignes cochées : le titre prend
//   le premier et le dernier jour des encaissements remis, et les contrôles de trésorerie portent sur eux.
//   « Banques » (PROC_GESTBANQ) : FrmGestBanq.frm, cmdValider_Click (:416-554) -- le code et le nom obligatoires (« Création ou modification
//   impossible. Le code doit être saisi. », « … Le nom de la banque doit être saisi. »), le code unique (« … Ce code existe déjà. »), le
//   compte obligatoire en comptabilité de trésorerie (« … vous devez choisir un compte. »), un compte du plan (COMPTA_COMPTE, classes 4 à 7 :
//   la liste de Form_Activate :210-221) ; le compteur des lettres-chèques à 1 s'il est vide ; le modèle : son fichier (:88-112) ; INSERT
//   (BANQU_COMPTE '' sans compte) ou UPDATE (BANQU_COMPTE seulement s'il est choisi). Suppression : frmLstBanq.frm, cmdSupprimer_Click
//   (:221-340) -- refusée si un mode de paiement, les paramètres du greffe (GRPAR_ID_BANQU) ou un remis (ENCMT_ID_BANQU) l'utilisent.
//   « Journal de caisse » (PROC_JCAISSE) : frmJournalCaisse.frm, m_LancerCrystal (:346-387) -- titre « Journal de caisse du <du> au <au>
//   (utilisateur : X) » ou « (tout utilisateur) », état Expresso_JCaisse.rpt (par utilisateur), Expresso_JCaisseMode.rpt (par mode),
//   Expresso_JCaisseParMontant.rpt (par montant ou par date) ; aucun encaissement : « Aucun encaissement ne correspond aux critères saisis. ».
//   « Journal des ventes » (PROC_JVENTE) : frmJournalVente.frm, cmdImprimer_Click (:519-638) -- titre « Journal de vente [PC |WEB |hors PC ]
//   [résumé ]du <du> au <au> (Utilisateur : X) » ou « (Tout utilisateur) », suivi de « - Détaillé », « - <taux> », « - Résumé » ou « - Par
//   facture » ; états Expresso_JVente.rpt, Expresso_JVentePC.rpt, Expresso_JVenteResume.rpt, Expresso_JVenteFact.rpt,
//   Expresso_JVenteFactPC.rpt, Expresso_JVenteAnalytique.rpt ; la TVA réelle des factures de la période (:328-356) ; aucun article :
//   « Aucun article ne correspond aux critères saisis. ».
// Les états de RIG v2 s'affichent dans Crystal (FrmCrystal) ; la V3 les pose dans la file des éditions (EditionsEtatsV2.PoserAsync).
// TOUT LE JOURNAL DES CRITÈRES, comme RIG v2 qui relance sa requête à l'impression : l'écrivain relit la requête de l'écran SANS plafond
// (LecteurJournalCaisse.Lecture, LecteurJournalVente.Lecture), dans la transaction -- jamais les seules lignes affichées, que l'écran coupe
// à ModuleEcransGeneres.Plafond (le descripteur porte ParametresCherchent : FormeEtat.tsx laisse partir le geste d'une liste coupée).
// REQUETE du journal de caisse : celle de m_PreparerRecordset au mot près, sur les critères (EcrivainJournalCaisse.RequeteV2) ; du journal
// des ventes (RIG v2 remplit une table ##JOURNAL_VENTES ligne à ligne, :764-1060) : les articles relus, en plages d'identifiants.
// ÉDITIONS PAR TITRE du journal des ventes (optTitre, optResumTitre ; 10/12/2026) : « - Titre seulement » (Expresso_JVente.rpt ou
// Expresso_JVentePC.rpt) et « - Résumé par titre » (Expresso_JVenteResume.rpt) ; les articles liés à un titre sont écartés (:878, :884) et le
// TITRE (TI) porte la somme de sa composition dans la même facture (:963-1052, LecteurJournalVente.Montants, EcrivainJournalVente.RequeteParTitre).
// L'ÉDITION ANALYTIQUE (lot 23, 11/12/2026) : la version d'article EN VIGUEUR seule (:840-843, LecteurJournalVente.VersionEnVigueur) et la requête
// que RIG v2 passe à Expresso_JVenteAnalytique.rpt (:788-843, EcrivainJournalVente.RequeteAnalytique).
// NON REPRIS (nommés) : l'envoi d'un courriel d'erreur
// (EnvoyerMailErreur) ; les banques d'expertise (frmLstBanq en mode binExp : lot 26).
// ============================================================

/// <summary>Ce que les gestes de la banque partagent : la trésorerie, les dates des titres.</summary>
internal static class BanqueExpresso
{
    private static readonly CultureInfo Francais = CultureInfo.GetCultureInfo("fr-FR");

    /// <summary>« dddd d mmmm yyyy » du VB6 (« lundi 8 décembre 2026 »).</summary>
    internal static string JourLong(DateTime d) => d.ToString("dddd d MMMM yyyy", Francais);

    /// <summary>« dd/mm/yyyy », la date d'un DTPicker du VB6 en français.</summary>
    internal static string Jour(DateTime d) => d.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

}

/// <summary>« Remise en banque » (PROC_REMBANQ) : bordereau définitif, brouillon, réédition et annulation d'un remis (voir l'en-tête).</summary>
internal sealed class EcrivainRemiseEnBanque : IEcrivainEcran
{
    public string Procedure => "PROC_REMBANQ";
    public string Ecran => "Remise en banque";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    internal const string Definitif = "Bordereau définitif", Brouillon = "Brouillon", Reediter = "Rééditer le remis", Annuler = "Annuler le remis";
    internal const string Processus = "REMBANQ";

    private sealed record Ligne(int Id, DateTime Date, decimal Montant, string Mode, string ModeLibelle, string Type, bool Visible, string? Titre, string? Payeur,
        string? BanquePayeur, int? Remis, DateTime? Comptabilise, int Banque, string BanqueCode, string? Login, string Affaires, string? Client);

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (geste.Demande.Ids.Length == 0) return IssueGeste.Refuser("Aucun encaissement n'est sélectionné dans la liste.");
        if (EditionsEtatsV2.Entiers(geste.Demande.Ids) is not { } ids) return IssueGeste.Refuser("Un encaissement coché ne se lit pas : relisez la liste.");
        return geste.Demande.Nom switch
        {
            Definitif => await RemettreAsync(geste, ids, definitif: true, ct),
            Brouillon => await RemettreAsync(geste, ids, definitif: false, ct),
            Reediter => await ReediterAsync(geste, ids, ct),
            Annuler => await AnnulerAsync(geste, ids, ct),
            var autre => IssueGeste.Refuser($"Geste « {autre} » inconnu de la remise en banque : {Definitif}, {Brouillon}, {Reediter} ou {Annuler}."),
        };
    }

    private static async Task<List<Ligne>> LireAsync(GesteEnCours geste, int[] ids, CancellationToken ct)
    {
        var lignes = new List<Ligne>();
        await using var r = await geste.LireAsync($"""
            SELECT e.ENCMT_ID_ENCMT, e.ENCMT_DATE_ENCAISSEMENT, e.ENCMT_MONTANT, e.ENCMT_MODE_PAIEMENT, mp.Libelle AS LibelleMode, mp.TypeMode,
                   CONVERT(bit, ISNULL(mp.EstRemisVisible, 1)) AS Visible, e.ENCMT_NUMERO_TITRE, e.ENCMT_DESIGNATION_PAYEUR, e.ENCMT_DESIGNATION_BANQUE,
                   e.ENCMT_REMIS, e.ENCMT_DATE_COMPTABILISATION, b.Id AS IdBanque, b.Code AS CodeBanque, u.CompteWindows AS Login,
                   ISNULL(STUFF((SELECT DISTINCT ', ' + CONVERT(varchar(12), v.VENTI_ID_AFFRE) FROM v2.VENTILATION AS v
                                 WHERE v.VENTI_ID_ENCMT = e.ENCMT_ID_ENCMT FOR XML PATH('')), 1, 2, ''), '') AS Affaires,
                   (SELECT TOP (1) CASE WHEN c.Abrege = 'DGREFFE' THEN LEFT(e.ENCMT_COMMENTAIRE, 100) ELSE LEFT(c.Nom, 100) END
                    FROM v2.VENTILATION AS v INNER JOIN fac.ClientNomme AS c ON c.Id = v.VENTI_ID_CLIEN WHERE v.VENTI_ID_ENCMT = e.ENCMT_ID_ENCMT) AS Client
            FROM v2.ENCAISSEMENT AS e WITH (UPDLOCK, HOLDLOCK)
            INNER JOIN fac.ModePaiement AS mp ON mp.Code = e.ENCMT_MODE_PAIEMENT
            INNER JOIN fac.Banque AS b ON b.Id = mp.IdBanque
            LEFT JOIN soc.Compte AS u ON u.IdV2 = e.ENCMT_ID_UTLST
            WHERE e.ENCMT_ID_ENCMT IN ({string.Join(", ", ids)}) AND mp.Code <> 'REG'
            ORDER BY b.Code, CONVERT(varchar(10), e.ENCMT_DATE_ENCAISSEMENT, 10), u.CompteWindows, e.ENCMT_ID_ENCMT
            """, ct);
        while (await r.ReadAsync(ct))
        {
            string? T(string c) => FormeLigne.Texte(r, c) is { Length: > 0 } t ? t : null;
            lignes.Add(new Ligne(r.GetInt32(0), r.GetDateTime(1), CriteresConsultation.Decimal(r, "ENCMT_MONTANT") ?? 0m, FormeLigne.Texte(r, "ENCMT_MODE_PAIEMENT"),
                FormeLigne.Texte(r, "LibelleMode"), FormeLigne.Texte(r, "TypeMode"), r["Visible"] is true, T("ENCMT_NUMERO_TITRE"),
                T("ENCMT_DESIGNATION_PAYEUR"), T("ENCMT_DESIGNATION_BANQUE"), CriteresConsultation.EntierDe(r, "ENCMT_REMIS"),
                FormeLigne.DateDe(r, "ENCMT_DATE_COMPTABILISATION"), Convert.ToInt32(r["IdBanque"], CultureInfo.InvariantCulture), FormeLigne.Texte(r, "CodeBanque"),
                T("Login"), FormeLigne.Texte(r, "Affaires"), T("Client")));
        }
        return lignes;
    }

    /// <summary>Le bordereau définitif ou le brouillon des encaissements cochés.</summary>
    private static async Task<IssueGeste> RemettreAsync(GesteEnCours geste, int[] ids, bool definitif, CancellationToken ct)
    {
        // OPE_MODEPAIEMENT.ControlModePaiementBanque (tag 2026.6.6, #2585) : un mode coché sans banque arrête le bordereau et le brouillon, avant tout.
        var sansBanque = new List<(int Id, string Mode)>();
        await using (var r = await geste.LireAsync($"""
            SELECT e.ENCMT_ID_ENCMT, m.Code FROM v2.ENCAISSEMENT AS e INNER JOIN fac.ModePaiement AS m ON m.Code = e.ENCMT_MODE_PAIEMENT
            WHERE e.ENCMT_ID_ENCMT IN ({string.Join(", ", ids)}) AND m.IdBanque IS NULL AND m.Code <> 'REG' ORDER BY m.Code, e.ENCMT_ID_ENCMT
            """, ct))
            while (await r.ReadAsync(ct)) sansBanque.Add((r.GetInt32(0), r.GetString(1).Trim()));
        if (sansBanque.Count > 0)
        {
            string[] modes = [.. sansBanque.Select(s => s.Mode).Distinct()];
            return IssueGeste.Refuser(modes.Length == 1
                    ? $"Le mode de paiement choisi : {modes[0]} n'a pas de banque associée dans les paramètres globaux !"
                    : $"Les modes de paiement choisis : {string.Join(", ", modes)} n'ont pas de banque associée dans les paramètres globaux !",
                [.. sansBanque.Select(s => IssueGeste.Ligne(s.Id.ToString(CultureInfo.InvariantCulture), $"Le mode {s.Mode} n'a pas de banque associée."))]);
        }
        var lues = await LireAsync(geste, ids, ct);
        var erreurs = new List<ChampEnErreur>();
        foreach (var id in ids.Distinct().Where(i => lues.All(l => l.Id != i)))
            erreurs.Add(IssueGeste.Ligne(id.ToString(CultureInfo.InvariantCulture), "Cet encaissement n'est plus à remettre (sans banque pour son mode, ou supprimé) : relisez la liste."));
        var treso = await DemandeClotureeV2.TresorerieAsync(geste, ct);
        var retenues = new List<Ligne>();
        foreach (var l in lues)
        {
            var cle = l.Id.ToString(CultureInfo.InvariantCulture);
            if (treso && l.Remis is not null && l.Comptabilise is not null)
                erreurs.Add(IssueGeste.Ligne(cle, "Cet encaissement est comptabilisé. Vous ne pouvez pas le remettre à nouveau."));
            else if (l.Type == "RBT" && l.Client is null)
                erreurs.Add(IssueGeste.Ligne(cle, $"Le client de la ventilation du remboursement d'id {l.Id} (n° titre : {l.Titre}) est introuvable. Ventilation manquante ?"));
            else retenues.Add(l);
        }
        if (retenues.Count == 0) return IssueGeste.Refuser(erreurs.Count == 1 ? erreurs[0].Message : "Aucun encaissement coché ne peut être remis.", erreurs);
        var du = retenues.Min(l => l.Date).Date;
        var au = retenues.Max(l => l.Date).Date;
        if (definitif && treso && await RefusTresorerieAsync(geste, du, au, ct) is { } refus) return IssueGeste.Refuser(refus);

        // La numérotation (RemplirCrystal :725-1034, la numérotation :928-957) : banque, mode, puis l'ordre de la grille ; un nouveau numéro à chaque banque, mode, limite.
        var limite = int.TryParse(await FacturationV2.ReglageAsync(geste, "EXPRESSO_REMISELIMITE", ct), NumberStyles.Integer, CultureInfo.InvariantCulture, out var lim) && lim > 0 ? lim : 1000;
        var remis = 0;
        if (definitif)
            await using (var r = await geste.LireAsync("SELECT ISNULL(MAX(ENCMT_REMIS), 0) FROM v2.ENCAISSEMENT WITH (UPDLOCK, HOLDLOCK)", ct))
                if (await r.ReadAsync(ct)) remis = Math.Max(0, Convert.ToInt32(r.GetValue(0), CultureInfo.InvariantCulture));
        var numeros = new Dictionary<int, int>();
        string? banque = null, mode = null;
        var compteur = 0;
        foreach (var l in retenues.Select((l, rang) => (l, rang)).OrderBy(x => x.l.BanqueCode, StringComparer.Ordinal).ThenBy(x => x.l.Mode, StringComparer.Ordinal)
                     .ThenBy(x => x.rang).Select(x => x.l))
        {
            if (l.BanqueCode != banque || l.Mode != mode || compteur >= limite)
            {
                remis++;
                compteur = 1;
                banque = l.BanqueCode;
                mode = l.Mode;
            }
            else compteur++;
            numeros[l.Id] = definitif ? remis : -remis;
        }
        var traces = new List<TraceGeste>();
        if (definitif)
            foreach (var l in retenues)
            {
                await geste.EcrireAsync("UPDATE v2.ENCAISSEMENT SET ENCMT_REMIS = @remis, ENCMT_ID_BANQU = @banque WHERE ENCMT_ID_ENCMT = @id", ct,
                    new SqlParameter("@remis", numeros[l.Id]), new SqlParameter("@banque", l.Banque), new SqlParameter("@id", l.Id));
                traces.Add(new TraceGeste("encaissement", $"l'encaissement n° {l.Id}", l.Id.ToString(CultureInfo.InvariantCulture), "a modifie",
                    new { Remis = l.Remis }, new { Remis = numeros[l.Id], Banque = l.BanqueCode }));
            }
        if (definitif) await SignatureNf525V2.EncaissementsModifiesAsync(geste, [.. retenues.Select(l => l.Id)], ct);

        // Le bordereau : définitif, les seuls modes visibles au remis ; brouillon, tous (RemplirCrystal :578-594).
        var editees = definitif ? retenues.Where(l => l.Visible).ToList() : retenues;
        var editions = new List<EditionGeste>();
        if (editees.Count > 0)
        {
            var titre = du == au ? $"Bordereau de remise en banque du {BanqueExpresso.JourLong(du)}"
                                 : $"Bordereau de remise en banque\ndu {BanqueExpresso.JourLong(du)} au {BanqueExpresso.JourLong(au)}";
            var remisSql = string.Join(" ", editees.Select(l => $"WHEN {l.Id} THEN {numeros[l.Id]}"));
            var requete = "SELECT BANQU_CODE AS BANQUE_CODE, BANQU_NOM AS BANQUE_NOM, ENCMT_DATE_ENCAISSEMENT AS DATE_ENCAISSEMENT, ENCMT_MONTANT AS MONTANT, " +
                          "ENCMT_MODE_PAIEMENT AS MODE_PAIEMENT, R_MODEPAIEME_LIBELLE_ECRAN AS MODE_PAIEMENT_LIBELLE, ENCMT_DESIGNATION_BANQUE AS BANQUE_PAYEUR, " +
                          $"ENCMT_NUMERO_TITRE AS NUMERO_TITRE, ENCMT_DESIGNATION_PAYEUR AS PAYEUR, CASE ENCMT_ID_ENCMT {remisSql} END AS REMIS, ENCMT_ID_ENCMT AS ID_ENCMT, " +
                          "R_MODEPAIEME_TYPE AS MODE_PAIEMENT_TYPE FROM ENCAISSEMENT INNER JOIN MODE_PAIEMENT_BANQUE ON MODBQ_MODE_PAIEMENT = ENCMT_MODE_PAIEMENT " +
                          "INNER JOIN BANQUE ON BANQU_ID_BANQU = MODBQ_ID_BANQU INNER JOIN MODE_PAIEMENT ON R_MODEPAIEME_VALEUR = ENCMT_MODE_PAIEMENT " +
                          $"WHERE ENCMT_ID_ENCMT IN ({string.Join(", ", editees.Select(l => l.Id))}) " +
                          $"ORDER BY BANQUE_CODE, MODE_PAIEMENT, REMIS{(definitif ? "" : " DESC")}, DATE_ENCAISSEMENT, MONTANT";
            var etat = new EditionsEtatsV2.Etat(Processus, titre, "Expresso_Remise_Banque.rpt", requete, editees.Count, editees.Sum(l => l.Montant));
            var (idEdition, edition) = await EncaissementsExpresso.PoserEditionAsync(geste, etat, "", ct);
            editions.Add(edition);
            traces.Add(new TraceGeste("demande", $"l'édition « {titre.Replace('\n', ' ')} »", idEdition.ToString(CultureInfo.InvariantCulture), "a cree", null,
                new { Etat = "Expresso_Remise_Banque.rpt", Encaissements = editees.Count, Total = editees.Sum(l => l.Montant), Definitif = definitif }));
        }
        if (traces.Count == 0)
            return IssueGeste.Refuser("Aucun encaissement coché n'est d'un mode visible au remis : rien n'est édité.");
        var parRemis = retenues.GroupBy(l => numeros[l.Id]).OrderBy(g => Math.Abs(g.Key))
            .Select(g => $"n° {g.Key} : {g.Count()} encaissement{(g.Count() > 1 ? "s" : "")}, {CriteresConsultation.Euros(g.Sum(l => l.Montant))} ({g.First().BanqueCode}, {g.First().Mode})");
        var message = (definitif ? "Remise en banque définitive : " : "Brouillon (rien n'est écrit) : ") + string.Join(" ; ", parRemis) + "."
                      + (editions.Count > 0 ? " Le bordereau est dans la file des éditions." : "")
                      + (erreurs.Count > 0 ? $" {erreurs.Count} encaissement{(erreurs.Count > 1 ? "s" : "")} refusé{(erreurs.Count > 1 ? "s" : "")}, en rouge." : "");
        return new IssueGeste.Fait(message, [.. traces], [.. retenues.Select(l => l.Id.ToString(CultureInfo.InvariantCulture))])
            { Editions = [.. editions], Erreurs = [.. erreurs] };
    }

    /// <summary>Les contrôles de la comptabilité de trésorerie (m_ControleDates :1413-1453, m_DansZoneCritique :678-699) : le message, ou null.</summary>
    private static async Task<string?> RefusTresorerieAsync(GesteEnCours geste, DateTime du, DateTime au, CancellationToken ct)
    {
        if (du.Month != au.Month || du.Year != au.Year)
            return "L'utilisation de la comptabilité de trésorerie ne vous permet pas de mettre des encaissements de mois différents sur le même remis.";
        if (await DemandeClotureeV2.TableAsync(geste, "fac.ExerciceComptable", ct))
        {
            async Task<string> Exercice(DateTime d)
            {
                await using var r = await geste.LireAsync("""
                    SELECT TOP (1) Code FROM fac.ExerciceComptable WHERE DateOuverture <= @d AND DateCloture >= CAST(@d AS date)
                    """, ct, new SqlParameter("@d", d));
                return await r.ReadAsync(ct) && !r.IsDBNull(0) ? Convert.ToString(r.GetValue(0), CultureInfo.InvariantCulture) ?? "" : "";
            }
            var (exeDebut, exeFin) = (await Exercice(du), await Exercice(au));
            if (exeDebut != exeFin)
                return $"La date de début (exercice {exeDebut}) n'appartient pas au même exercice que la date de fin (exercice {exeFin}).";
        }
        var mode = (await DemandeClotureeV2.ParametreGreffeAsync(geste, "GRPAR_MODE_COMPTABILISATION", ct))?.ToString()?.Trim() ?? "";
        if (du != au && mode.StartsWith("DECALE", StringComparison.OrdinalIgnoreCase)
            && int.TryParse(mode[6..], NumberStyles.Integer, CultureInfo.InvariantCulture, out var decalage)
            && (geste.Maintenant.Date.AddDays(-decalage) - au).Days < 1)
            return "Vous avez selectionné une période dont au moins une journée ne peut pas encore être passée en comptabilité du fait du décalage que vous avez choisi.\n" +
                   "Editer le remis définitif correspondant risquerait d'aboutir à des incohérences de comptabilité.";
        return null;
    }

    /// <summary>Les remis des lignes cochées, et les lignes de chacun.</summary>
    private static async Task<Dictionary<int, List<int>>> RemisDesLignesAsync(GesteEnCours geste, int[] ids, List<ChampEnErreur> erreurs, CancellationToken ct)
    {
        var parRemis = new Dictionary<int, List<int>>();
        await using var r = await geste.LireAsync($"SELECT ENCMT_ID_ENCMT, ENCMT_REMIS FROM v2.ENCAISSEMENT WHERE ENCMT_ID_ENCMT IN ({string.Join(", ", ids)})", ct);
        var vus = new HashSet<int>();
        while (await r.ReadAsync(ct))
        {
            var id = r.GetInt32(0);
            vus.Add(id);
            if (CriteresConsultation.EntierDe(r, "ENCMT_REMIS") is { } n)
                (parRemis.TryGetValue(n, out var l) ? l : parRemis[n] = []).Add(id);
            else erreurs.Add(IssueGeste.Ligne(id.ToString(CultureInfo.InvariantCulture), "Cet encaissement n'a pas de remis."));
        }
        foreach (var id in ids.Distinct().Where(i => !vus.Contains(i)))
            erreurs.Add(IssueGeste.Ligne(id.ToString(CultureInfo.InvariantCulture), "Cet encaissement n'existe plus dans la base du greffe : relisez la liste."));
        return parRemis;
    }

    /// <summary>Le duplicata des remis des lignes cochées (frmReeditRemiseBanque.frm, cmdImprimer_Click :166-209 et RemplirCrystal :211-436).</summary>
    private static async Task<IssueGeste> ReediterAsync(GesteEnCours geste, int[] ids, CancellationToken ct)
    {
        var erreurs = new List<ChampEnErreur>();
        var parRemis = await RemisDesLignesAsync(geste, ids, erreurs, ct);
        var traces = new List<TraceGeste>();
        var editions = new List<EditionGeste>();
        foreach (var (remis, lignes) in parRemis.OrderBy(p => p.Key))
        {
            int n = 0;
            decimal total = 0m;
            DateTime? du = null, au = null;
            await using (var r = await geste.LireAsync("""
                SELECT e.ENCMT_DATE_ENCAISSEMENT, e.ENCMT_MONTANT FROM v2.ENCAISSEMENT AS e
                INNER JOIN fac.Banque AS b ON b.Id = e.ENCMT_ID_BANQU
                INNER JOIN fac.ModePaiement AS mp ON mp.Code = e.ENCMT_MODE_PAIEMENT
                WHERE e.ENCMT_REMIS = @remis
                """, ct, new SqlParameter("@remis", remis)))
                while (await r.ReadAsync(ct))
                {
                    n++;
                    total += r.GetDecimal(1);
                    var d = r.GetDateTime(0).Date;
                    du = du is null || d < du ? d : du;
                    au = au is null || d > au ? d : au;
                }
            if (n == 0)
            {
                erreurs.AddRange(lignes.Select(i => IssueGeste.Ligne(i.ToString(CultureInfo.InvariantCulture), "Aucun encaissement ne correspond à ce n° de remis.")));
                continue;
            }
            var titre = du == au ? $"Bordereau de remise en banque (duplicata)\ndu {BanqueExpresso.JourLong(du!.Value)}"
                                 : $"Bordereau de remise en banque (duplicata)\ndu {BanqueExpresso.JourLong(du!.Value)} au {BanqueExpresso.JourLong(au!.Value)}";
            var requete = "SELECT * FROM ENCAISSEMENT INNER JOIN BANQUE ON BANQUE.BANQU_ID_BANQU = ENCAISSEMENT.ENCMT_ID_BANQU INNER JOIN MODE_PAIEMENT " +
                          $"ON MODE_PAIEMENT.R_MODEPAIEME_VALEUR = ENCAISSEMENT.ENCMT_MODE_PAIEMENT WHERE ENCMT_REMIS = {remis} " +
                          "ORDER BY BANQU_CODE, ENCMT_MODE_PAIEMENT, convert(varchar(10),ENCMT_DATE_ENCAISSEMENT,10), ENCMT_MONTANT";
            var (idEdition, edition) = await EncaissementsExpresso.PoserEditionAsync(geste,
                new EditionsEtatsV2.Etat(Processus, titre, "Expresso_Remise_Banque.rpt", requete, n, total), "", ct);
            editions.Add(edition);
            traces.Add(new TraceGeste("demande", $"le duplicata du remis n° {remis}", idEdition.ToString(CultureInfo.InvariantCulture), "a cree", null,
                new { Etat = "Expresso_Remise_Banque.rpt", Remis = remis, Encaissements = n, Total = total }));
        }
        if (traces.Count == 0) return IssueGeste.Refuser(erreurs.Count > 0 ? erreurs[0].Message : "Aucun remis à rééditer.", erreurs);
        return new IssueGeste.Fait($"{editions.Count} duplicata{(editions.Count > 1 ? "s" : "")} de bordereau dans la file des éditions.", [.. traces],
            [.. parRemis.Values.SelectMany(l => l).Select(i => i.ToString(CultureInfo.InvariantCulture))]) { Editions = [.. editions], Erreurs = [.. erreurs] };
    }

    /// <summary>Annuler les remis des lignes cochées (frmReeditRemiseBanque.frm, cmdAnnule_Click :135-160).</summary>
    private static async Task<IssueGeste> AnnulerAsync(GesteEnCours geste, int[] ids, CancellationToken ct)
    {
        var erreurs = new List<ChampEnErreur>();
        var parRemis = await RemisDesLignesAsync(geste, ids, erreurs, ct);
        var annulables = new List<(int Remis, List<int> Lignes)>();
        foreach (var (remis, lignes) in parRemis.OrderBy(p => p.Key))
        {
            await using var r = await geste.LireAsync("SELECT TOP (1) ENCMT_DATE_COMPTABILISATION FROM v2.ENCAISSEMENT WITH (UPDLOCK, HOLDLOCK) WHERE ENCMT_REMIS = @remis",
                ct, new SqlParameter("@remis", remis));
            if (!await r.ReadAsync(ct))
                erreurs.AddRange(lignes.Select(i => IssueGeste.Ligne(i.ToString(CultureInfo.InvariantCulture), $"Le remis n° {remis} est introuvable.")));
            else if (!r.IsDBNull(0))
                erreurs.AddRange(lignes.Select(i => IssueGeste.Ligne(i.ToString(CultureInfo.InvariantCulture),
                    $"Le remis n° {remis} a déjà été comptabilisé : il ne peut pas être annulé")));
            else annulables.Add((remis, lignes));
        }
        if (annulables.Count == 0) return IssueGeste.Refuser(erreurs.Count > 0 ? erreurs[0].Message : "Aucun remis à annuler.", erreurs);
        var traces = new List<TraceGeste>();
        foreach (var (remis, _) in annulables)
        {
            var duRemis = new List<int>();
            await using (var r = await geste.LireAsync("SELECT ENCMT_ID_ENCMT FROM v2.ENCAISSEMENT WHERE ENCMT_REMIS = @remis", ct, new SqlParameter("@remis", remis)))
                while (await r.ReadAsync(ct)) duRemis.Add(r.GetInt32(0));
            var n = await geste.EcrireAsync("UPDATE v2.ENCAISSEMENT SET ENCMT_REMIS = NULL, ENCMT_ID_BANQU = NULL WHERE ENCMT_REMIS = @remis", ct,
                new SqlParameter("@remis", remis));
            await SignatureNf525V2.EncaissementsModifiesAsync(geste, duRemis, ct);
            traces.Add(new TraceGeste("encaissement", $"le remis n° {remis}", remis.ToString(CultureInfo.InvariantCulture), "a supprime",
                new { Remis = remis, Encaissements = n }, null));
        }
        var message = annulables.Count == 1 ? $"Le remis n° {annulables[0].Remis} a été annulé." : $"Les remis n° {string.Join(", ", annulables.Select(a => a.Remis))} ont été annulés.";
        return new IssueGeste.Fait(message, [.. traces], [.. annulables.SelectMany(a => a.Lignes).Select(i => i.ToString(CultureInfo.InvariantCulture))])
            { Erreurs = [.. erreurs] };
    }
}

/// <summary>« Banques » (PROC_GESTBANQ) : ajouter, modifier, supprimer une banque (voir l'en-tête).</summary>
internal sealed class EcrivainBanques : IEcrivainEcran
{
    public string Procedure => "PROC_GESTBANQ";
    public string Ecran => "Banques";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Ajouter, TypeGeste.Modifier, TypeGeste.Supprimer];

    private sealed record Banque(int Id, string Code, string Nom, string? Compte);

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        // Une colonne de la grille, ou le champ de même libellé d'une section de la fiche.
        string? V(string libelle) => geste.Demande.Valeurs.TryGetValue(libelle, out var v) ? v.Trim()
            : geste.Demande.Valeurs.FirstOrDefault(p => p.Key.EndsWith(" › " + libelle, StringComparison.Ordinal)).Value?.Trim();
        Banque? avant = null;
        if (geste.Demande.Type is TypeGeste.Modifier or TypeGeste.Supprimer)
        {
            if (geste.Demande.Ids.Length != 1 || !int.TryParse(geste.Demande.Ids[0], NumberStyles.None, CultureInfo.InvariantCulture, out var id))
                return IssueGeste.Refuser("Une seule banque se modifie ou se supprime à la fois.");
            await using var r = await geste.LireAsync("SELECT Id, Code, Nom, NumeroCompte FROM fac.Banque WITH (UPDLOCK, HOLDLOCK) WHERE Usage = 'Greffe' AND Id = @id",
                ct, new SqlParameter("@id", id));
            if (!await r.ReadAsync(ct)) return IssueGeste.Refuser("Cette banque n'existe plus dans la base du greffe : relisez la liste.");
            avant = new Banque(id, FormeLigne.Texte(r, "Code"), FormeLigne.Texte(r, "Nom"), FormeLigne.Texte(r, "NumeroCompte") is { Length: > 0 } c ? c : null);
        }
        if (geste.Demande.Type == TypeGeste.Supprimer) return await SupprimerAsync(geste, avant!, ct);

        var erreurs = new List<ChampEnErreur>();
        var code = V(LecteurBanques.ColCode) ?? avant?.Code ?? "";
        var nom = V(LecteurBanques.ColNom) ?? avant?.Nom ?? "";
        var compteSaisi = V(LecteurBanques.ColCompte);
        if (code.Length == 0) erreurs.Add(new ChampEnErreur(LecteurBanques.ColCode, "Création ou modification impossible. Le code doit être saisi."));
        else if (code.Length > 10) erreurs.Add(new ChampEnErreur(LecteurBanques.ColCode, "Le code : 10 caractères au plus."));
        else
        {
            await using var r = await geste.LireAsync("SELECT TOP (1) Id FROM fac.Banque WHERE Usage = 'Greffe' AND Code = @code", ct, new SqlParameter("@code", code));
            if (await r.ReadAsync(ct) && r.GetInt32(0) != avant?.Id)
                erreurs.Add(new ChampEnErreur(LecteurBanques.ColCode, "Création ou modification impossible. Ce code existe déjà."));
        }
        if (nom.Length == 0) erreurs.Add(new ChampEnErreur(LecteurBanques.ColNom, "Création ou modification impossible. Le nom de la banque doit être saisi."));
        else if (nom.Length > 100) erreurs.Add(new ChampEnErreur(LecteurBanques.ColNom, "Le nom : 100 caractères au plus."));
        var compte = compteSaisi is { Length: > 0 } ? compteSaisi : null;
        if (compte is null && (compteSaisi is not null || avant is null || avant.Compte is null) && await DemandeClotureeV2.TresorerieAsync(geste, ct))
            erreurs.Add(new ChampEnErreur(LecteurBanques.ColCompte,
                "Création ou modification impossible. Vous fonctionnez en mode 'Comptabilité de trésorerie' : vous devez choisir un compte."));
        if (compte is not null)
        {
            // La liste des comptes de FrmGestBanq (Form_Activate :210-221) : un numéro du plan, des classes 4 à 7.
            var connu = false;
            if (await DemandeClotureeV2.TableAsync(geste, "fac.Compte", ct))
                await using (var r = await geste.LireAsync("SELECT COUNT(*) FROM fac.Compte WHERE Code = @c AND EstActif = 1 AND LEFT(Code, 1) IN ('4', '5', '6', '7')",
                                 ct, new SqlParameter("@c", compte)))
                    connu = await r.ReadAsync(ct) && r.GetInt32(0) > 0;
            if (!connu) erreurs.Add(new ChampEnErreur(LecteurBanques.ColCompte, $"Le compte {compte} n'est pas un compte du plan comptable des classes 4 à 7."));
        }
        var compteurSaisi = V(LecteurBanques.ColCompteur);
        long? compteur = null;
        if (compteurSaisi is { Length: > 0 })
        {
            if (long.TryParse(compteurSaisi, NumberStyles.None, CultureInfo.InvariantCulture, out var c) && c > 0) compteur = c;
            else erreurs.Add(new ChampEnErreur(LecteurBanques.ColCompteur, "Le numéro de la prochaine lettre-chèque est un nombre entier positif."));
        }
        var modeleSaisi = V(LecteurBanques.ColModele);
        string? modele = null;
        if (modeleSaisi is { Length: > 0 })
        {
            modele = LecteurBanques.Modeles.FirstOrDefault(m => m.Libelle.Equals(modeleSaisi, StringComparison.OrdinalIgnoreCase)).Fichier;
            if (modele is null) erreurs.Add(new ChampEnErreur(LecteurBanques.ColModele, $"Modèle inconnu : {string.Join(", ", LecteurBanques.Modeles.Select(m => m.Libelle))}."));
        }
        if (erreurs.Count > 0) return IssueGeste.Refuser([.. erreurs]);

        string? Texte(string libelle, int n) => V(libelle) is { Length: > 0 } t ? (t.Length > n ? t[..n] : t) : null;
        bool? Case(string libelle) => V(libelle) is { } t ? CriteresConsultation.OuiNon(t) == true : null;
        if (avant is null)
        {
            var id = await geste.InsererAsync("fac.Banque", "Id", new Dictionary<string, object?>
            {
                ["Usage"] = "Greffe", ["Code"] = code, ["Nom"] = nom, ["LigneAdresse"] = Texte(LecteurBanques.ColAdresse, 255),
                ["SuiteAdresse"] = Texte(LecteurBanques.ColComplement, 255), ["CodePostal"] = Texte(LecteurBanques.ColCp, 32),
                ["Localite"] = Texte(LecteurBanques.ColVille, 255), ["EstPourLettreCheque"] = Case(LecteurBanques.ColLc) ?? false,
                ["CompteurLettreCheque"] = compteur ?? 1, ["ModeleLettreCheque"] = modele, ["NumeroCompte"] = compte,
                ["EstPourLettreChequeNotification"] = Case(LecteurBanques.ColLcNotif) ?? false, ["EstPourLettreChequeFournisseur"] = Case(LecteurBanques.ColLcFour) ?? false,
            }, ct);
            var cle = id.ToString(CultureInfo.InvariantCulture);
            return IssueGeste.Ecrit($"Banque {code} créée.", [cle], new TraceGeste("reglage", $"la banque {code}", cle, "a cree", null, new { Code = code, Nom = nom, Compte = compte }));
        }
        var colonnes = new List<(string Colonne, object? Valeur)> { ("Code", code), ("Nom", nom) };
        void Si(string libelle, string colonne, object? valeur) { if (V(libelle) is not null) colonnes.Add((colonne, valeur)); }
        Si(LecteurBanques.ColAdresse, "LigneAdresse", Texte(LecteurBanques.ColAdresse, 255));
        Si(LecteurBanques.ColComplement, "SuiteAdresse", Texte(LecteurBanques.ColComplement, 255));
        Si(LecteurBanques.ColCp, "CodePostal", Texte(LecteurBanques.ColCp, 32));
        Si(LecteurBanques.ColVille, "Localite", Texte(LecteurBanques.ColVille, 255));
        Si(LecteurBanques.ColLc, "EstPourLettreCheque", Case(LecteurBanques.ColLc) ?? false);
        Si(LecteurBanques.ColCompteur, "CompteurLettreCheque", compteur ?? 1);
        if (modele is not null) colonnes.Add(("ModeleLettreCheque", modele));
        if (compte is not null) colonnes.Add(("NumeroCompte", compte));
        Si(LecteurBanques.ColLcNotif, "EstPourLettreChequeNotification", Case(LecteurBanques.ColLcNotif) ?? false);
        Si(LecteurBanques.ColLcFour, "EstPourLettreChequeFournisseur", Case(LecteurBanques.ColLcFour) ?? false);
        await geste.EcrireAsync($"UPDATE fac.Banque SET {string.Join(", ", colonnes.Select(c => $"{c.Colonne} = @{c.Colonne}"))} WHERE Id = @id", ct,
            [.. colonnes.Select(c => new SqlParameter("@" + c.Colonne, c.Valeur ?? DBNull.Value)), new SqlParameter("@id", avant.Id)]);
        var idTexte = avant.Id.ToString(CultureInfo.InvariantCulture);
        return IssueGeste.Ecrit($"Banque {code} modifiée.", [idTexte], new TraceGeste("reglage", $"la banque {code}", idTexte, "a modifie",
            new { avant.Code, avant.Nom, avant.Compte }, colonnes.ToDictionary(c => c.Colonne, c => c.Valeur)));
    }

    private static async Task<IssueGeste> SupprimerAsync(GesteEnCours geste, Banque b, CancellationToken ct)
    {
        await using (var r = await geste.LireAsync("SELECT COUNT(*) FROM fac.ModePaiement WHERE IdBanque = @id", ct, new SqlParameter("@id", b.Id)))
            if (await r.ReadAsync(ct) && r.GetInt32(0) > 0)
                return IssueGeste.Refuser("Impossible de supprimer cette banque car elle est associée à au moins un mode de paiement.");
        if ((await DemandeClotureeV2.ParametreGreffeAsync(geste, "GRPAR_ID_BANQU", ct))?.ToString()?.Trim() == b.Id.ToString(CultureInfo.InvariantCulture))
            return IssueGeste.Refuser("Impossible de supprimer cette banque car elle est utilisée dans les paramètres globaux.");
        await using (var r = await geste.LireAsync("SELECT COUNT(*) FROM v2.ENCAISSEMENT WHERE ENCMT_ID_BANQU = @id", ct, new SqlParameter("@id", b.Id)))
            if (await r.ReadAsync(ct) && r.GetInt32(0) > 0)
                return IssueGeste.Refuser("Impossible de supprimer cette banque car elle est associée à un ou plusieurs remis.");
        await geste.EcrireAsync("DELETE FROM fac.Banque WHERE Id = @id", ct, new SqlParameter("@id", b.Id));
        var cle = b.Id.ToString(CultureInfo.InvariantCulture);
        return IssueGeste.Ecrit($"Banque {b.Code} supprimée.", [cle], new TraceGeste("reglage", $"la banque {b.Code}", cle, "a supprime", new { b.Code, b.Nom, b.Compte }, null));
    }
}

/// <summary>« Journal de caisse » (PROC_JCAISSE) : « Imprimer » pose le journal de TOUS les encaissements des critères (voir l'en-tête).</summary>
internal sealed class EcrivainJournalCaisse : IEcrivainEcran
{
    public string Procedure => "PROC_JCAISSE";
    public string Ecran => "Journal de caisse";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    internal const string Imprimer = "Imprimer";

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (geste.Demande.Nom != Imprimer) return IssueGeste.Refuser($"Geste « {geste.Demande.Nom} » inconnu du journal de caisse : RIG v2 n'a que « {Imprimer} ».");
        var valeurs = new RechercheEcran(null, geste.Demande.Valeurs);
        var tri = valeurs.Critere(LecteurJournalCaisse.CritereTri) ?? LecteurJournalCaisse.TriUtilisateur;
        var nomRpt = tri switch
        {
            LecteurJournalCaisse.TriUtilisateur => "Expresso_JCaisse.rpt", LecteurJournalCaisse.TriMode => "Expresso_JCaisseMode.rpt",
            LecteurJournalCaisse.TriMontant or LecteurJournalCaisse.TriDate => "Expresso_JCaisseParMontant.rpt", _ => null,
        };
        if (nomRpt is null)
            return IssueGeste.Refuser(new ChampEnErreur(LecteurJournalCaisse.CritereTri, $"« Tri » : {LecteurJournalCaisse.TriUtilisateur}, {LecteurJournalCaisse.TriMode}, " +
                                                                                    $"{LecteurJournalCaisse.TriMontant} ou {LecteurJournalCaisse.TriDate}."));
        var (du, au) = CriteresBanque.Periode(valeurs.Critere(LecteurJournalCaisse.CriterePeriode), geste.Maintenant);
        // TOUT le journal des critères, comme m_PreparerRecordset (:390-449) : la requête de l'écran relue sans plafond, dans la transaction ;
        // les lignes affichées (l'écran s'arrête à ModuleEcransGeneres.Plafond) ne bornent pas l'état.
        var (lecture, parametres) = LecteurJournalCaisse.Lecture(valeurs, geste.Maintenant, int.MaxValue);
        var total = 0m;
        var n = 0;
        await using (var r = await geste.LireAsync(lecture, ct, parametres))
            while (await r.ReadAsync(ct)) { n++; total += CriteresConsultation.Decimal(r, "ENCMT_MONTANT") ?? 0m; }
        if (n == 0) return IssueGeste.Refuser("Aucun encaissement ne correspond aux critères saisis.");
        var utilisateur = CriteresBanque.Utilisateur(valeurs.Critere(LecteurJournalCaisse.CritereUtilisateur));
        // L'utilisateur de RIG v2 (« Select UTLST_ID_UTLST from UTILISATEUR WHERE UTLST_LOGIN = », :430-437) : le compte de la V3 (IdV2), -1 inconnu.
        int? idUtilisateur = null;
        if (utilisateur is not null)
            await using (var r = await geste.LireAsync("SELECT TOP (1) IdV2 FROM soc.Compte WHERE CompteWindows = @login AND IdV2 IS NOT NULL", ct, new SqlParameter("@login", utilisateur)))
                idUtilisateur = await r.ReadAsync(ct) ? r.GetInt32(0) : -1;
        var titre = $"Journal de caisse du {BanqueExpresso.Jour(du)} au {BanqueExpresso.Jour(au)}" + (utilisateur is not null ? $" (utilisateur : {utilisateur})" : " (tout utilisateur)");
        var requete = RequeteV2(du, au, valeurs, tri, idUtilisateur);
        var (idEdition, edition) = await EncaissementsExpresso.PoserEditionAsync(geste, new EditionsEtatsV2.Etat("JCAISSE", titre, nomRpt, requete, n, total), "", ct);
        var cle = idEdition.ToString(CultureInfo.InvariantCulture);
        return new IssueGeste.Fait($"{titre} : {n} encaissement{(n > 1 ? "s" : "")}, {CriteresConsultation.Euros(total)}, placé dans la file des éditions.",
            [new TraceGeste("demande", $"l'édition « {titre} »", cle, "a cree", null, new { Etat = nomRpt, Encaissements = n, Total = total })], [cle])
            { Editions = [edition] };
    }

    /// <summary>La requête que RIG v2 donne à son état (m_PreparerRecordset, frmJournalCaisse.frm:390-449), au mot près, sur les critères du
    /// geste : <paramref name="idUtilisateur"/> est l'UTLST_ID_UTLST de l'utilisateur choisi (-1 inconnu), null pour « Tous ».</summary>
    internal static string RequeteV2(DateTime du, DateTime au, RechercheEcran valeurs, string tri, int? idUtilisateur)
    {
        var reg = CriteresBanque.Coche(valeurs.Critere(LecteurJournalCaisse.CritereReg));
        var rbt = CriteresBanque.Coche(valeurs.Critere(LecteurJournalCaisse.CritereRbt));
        var sql = new System.Text.StringBuilder("Select ENCMT_DATE_ENCAISSEMENT,")
            .Append("CASE R_MODEPAIEME_TYPE WHEN 'RBT' THEN dbo.CLIENT.CLIEN_NOM else ENCMT_DESIGNATION_PAYEUR end as test,")
            .Append(" ENCMT_MONTANT,ENCMT_DESIGNATION_BANQUE,").Append(" ENCMT_NUMERO_TITRE,ENCMT_MODE_PAIEMENT,").Append(" AFFRE_ID_AFFRE,UTLST_LOGIN")
            .Append(" ,ENCMT_ID_ENCMT,VENTI_ID_ENCMT").Append(" ,VENTI_ID_AFFRE,ENCMT_ID_UTLST").Append(" ,UTLST_ID_UTLST")
            .Append(" from ENCAISSEMENT").Append(" inner join UTILISATEUR on ENCMT_ID_UTLST = UTLST_ID_UTLST")
            .Append(" inner join ventilation on ENCMT_ID_ENCMT = VENTI_ID_ENCMT").Append(" inner join AFFAIRE on VENTI_ID_AFFRE = AFFRE_ID_AFFRE")
            .Append(" inner join CLIENT on VENTI_ID_CLIEN = CLIEN_ID_CLIEN").Append(" inner join MODE_PAIEMENT on ENCMT_MODE_PAIEMENT = R_MODEPAIEME_VALEUR")
            .Append(CultureInfo.InvariantCulture, $" where  ENCMT_DATE_ENCAISSEMENT <= '{au:yyyy-MM-dd} 23:59:59'")
            .Append((reg, rbt) switch
            {
                (true, true) => " AND (R_MODEPAIEME_TYPE = 'REG' or R_MODEPAIEME_TYPE = 'RBT') ",
                (false, false) => " AND R_MODEPAIEME_TYPE <> 'REG' AND R_MODEPAIEME_TYPE <> 'RBT'",
                (true, false) => " AND R_MODEPAIEME_TYPE = 'REG' AND R_MODEPAIEME_TYPE <> 'RBT'",
                _ => " AND R_MODEPAIEME_TYPE <> 'REG' AND R_MODEPAIEME_TYPE = 'RBT'",
            })
            .Append(CultureInfo.InvariantCulture, $" and ENCMT_DATE_ENCAISSEMENT >= '{du:yyyy-MM-dd} 00:00:00'");
        if (idUtilisateur is { } id) sql.Append(CultureInfo.InvariantCulture, $" and ENCMT_ID_UTLST = {id}");
        if (CriteresBanque.Coche(valeurs.Critere(LecteurJournalCaisse.CritereEspeces)) && !reg && tri is LecteurJournalCaisse.TriUtilisateur or LecteurJournalCaisse.TriMode)
            sql.Append(" AND R_MODEPAIEME_TYPE = 'ES'");
        sql.Append(tri == LecteurJournalCaisse.TriDate
            ? " order by YEAR(ENCMT_DATE_ENCAISSEMENT), MONTH(ENCMT_DATE_ENCAISSEMENT), DAY(ENCMT_DATE_ENCAISSEMENT),encmt_montant"
            : " order by encmt_montant");
        return sql.ToString();
    }
}

/// <summary>« Journal des ventes » (PROC_JVENTE) : « Imprimer » pose le journal de TOUS les articles des critères (voir l'en-tête).</summary>
internal sealed class EcrivainJournalVente : IEcrivainEcran
{
    public string Procedure => "PROC_JVENTE";
    public string Ecran => "Journal des ventes";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (geste.Demande.Nom != EcrivainJournalCaisse.Imprimer)
            return IssueGeste.Refuser($"Geste « {geste.Demande.Nom} » inconnu du journal des ventes : RIG v2 n'a que « {EcrivainJournalCaisse.Imprimer} ».");
        var valeurs = new RechercheEcran(null, geste.Demande.Valeurs);
        var edition = valeurs.Critere(LecteurJournalVente.CritereEdition) ?? LecteurJournalVente.EditionDetaillee;
        var clients = valeurs.Critere(LecteurJournalVente.CritereClients) ?? "Standard";
        if (edition is not (LecteurJournalVente.EditionDetaillee or LecteurJournalVente.EditionResumee or LecteurJournalVente.EditionFacture
                         or LecteurJournalVente.EditionAnalytique or LecteurJournalVente.EditionTitre or LecteurJournalVente.EditionResumeTitre))
            return IssueGeste.Refuser(new ChampEnErreur(LecteurJournalVente.CritereEdition,
                "« Édition » : Détaillée, Résumée, Par facture, Analytique, Titre seulement ou Résumé par titre."));
        var pc = clients == "PC";
        var nomRpt = edition switch
        {
            LecteurJournalVente.EditionAnalytique => "Expresso_JVenteAnalytique.rpt",
            LecteurJournalVente.EditionResumee or LecteurJournalVente.EditionResumeTitre => "Expresso_JVenteResume.rpt",
            LecteurJournalVente.EditionFacture => pc ? "Expresso_JVenteFactPC.rpt" : "Expresso_JVenteFact.rpt",
            _ => pc ? "Expresso_JVentePC.rpt" : "Expresso_JVente.rpt",
        };
        var (du, au) = CriteresBanque.Periode(valeurs.Critere(LecteurJournalVente.CriterePeriode), geste.Maintenant);
        // TOUS les articles des critères, comme m_PreparerRecordset (:711-1064) : la requête de l'écran relue sans plafond, dans la transaction ;
        // les lignes affichées (l'écran s'arrête à ModuleEcransGeneres.Plafond) ne bornent pas l'état.
        var (lecture, parametres) = LecteurJournalVente.Lecture(valeurs, geste.Maintenant, int.MaxValue);
        var ids = new List<int>();
        decimal ttc = 0m, ht = 0m;
        await using (var r = await geste.LireAsync(lecture, ct, parametres))
            while (await r.ReadAsync(ct))
            {
                ids.Add(Convert.ToInt32(r["ARTUT_ID_ARTUT"], CultureInfo.InvariantCulture));
                ttc += CriteresConsultation.Decimal(r, "ARTUT_MONTANT_TTC") ?? 0m;
                ht += CriteresConsultation.Decimal(r, "HtLigne") ?? 0m;
            }
        var n = ids.Count;
        if (n == 0) return IssueGeste.Refuser("Aucun article ne correspond aux critères saisis.");
        // La TVA réelle des factures de la période (:328-356), sur les mêmes clients et le même utilisateur.
        decimal tvaReelle = 0m;
        await using (var r = await geste.LireAsync($"""
            SELECT ISNULL(SUM(f.FACTU_MONTANT_TVA), 0) FROM v2.FACTURE AS f INNER JOIN fac.ClientNomme AS c ON c.Id = f.FACTU_ID_CLIEN
            WHERE f.FACTU_DATE_CREATION >= @du AND f.FACTU_DATE_CREATION < @auExclu
              {(pc ? "AND c.EstComptePc = 1" : clients == "WEB" ? "AND c.EstCompteWeb = 1" : clients == "Hors PC" ? "AND c.EstComptePc = 0" : "")}
              {(CriteresBanque.Coche(valeurs.Critere(LecteurJournalVente.CritereInternes)) ? "AND ISNULL(c.Groupe, '') <> 'IN'" : "")}
            """, ct, new SqlParameter("@du", du), new SqlParameter("@auExclu", au.AddDays(1))))
            if (await r.ReadAsync(ct)) tvaReelle = Convert.ToDecimal(r.GetValue(0), CultureInfo.InvariantCulture);
        var utilisateur = CriteresBanque.Utilisateur(valeurs.Critere(LecteurJournalVente.CritereUtilisateur));
        var titre = "Journal de vente " + clients switch { "PC" => "PC ", "WEB" => "WEB ", "Hors PC" => "hors PC ", _ => "" }
                    + (edition == LecteurJournalVente.EditionResumee ? "résumé " : "") + $"du {BanqueExpresso.Jour(du)} au {BanqueExpresso.Jour(au)}"
                    + (utilisateur is not null ? $" (Utilisateur : {utilisateur})" : " (Tout utilisateur)")
                    + (edition == LecteurJournalVente.EditionDetaillee ? " - Détaillé" : "")
                    + (valeurs.Critere(LecteurJournalVente.CritereTva) is { } tva && !tva.Equals("Tous", StringComparison.OrdinalIgnoreCase) ? $" - {tva}" : "")
                    + (edition == LecteurJournalVente.EditionTitre ? " - Titre seulement" : "")
                    + (edition == LecteurJournalVente.EditionResumee ? " - Résumé" : "") + (edition == LecteurJournalVente.EditionResumeTitre ? " - Résumé par titre" : "")
                    + (edition == LecteurJournalVente.EditionFacture ? " - Par facture" : "");
        var requete = LecteurJournalVente.ParTitre(edition)
            ? RequeteParTitre(edition == LecteurJournalVente.EditionTitre, ids)
            : edition == LecteurJournalVente.EditionAnalytique ? RequeteAnalytique(pc, tvaReelle, ids)
            : $"SELECT * FROM ARTICLE_UTILISE INNER JOIN CLIENT ON ARTUT_ID_CLIEN = CLIEN_ID_CLIEN LEFT OUTER JOIN FACTURE ON ARTUT_NUMERO_FACTURE = FACTU_NUMERO_FACTURE " +
              $"WHERE {Plages("ARTUT_ID_ARTUT", ids)}";
        var etat = new EditionsEtatsV2.Etat("JVENTE", titre, nomRpt, requete, n, ttc, new Dictionary<string, decimal> { ["TOTAL_HT"] = ht, ["TVA_REELLE"] = tvaReelle });
        var (idEdition, editionPosee) = await EncaissementsExpresso.PoserEditionAsync(geste, etat, "", ct);
        var cle = idEdition.ToString(CultureInfo.InvariantCulture);
        return new IssueGeste.Fait($"{titre} : {n} article{(n > 1 ? "s" : "")}, {CriteresConsultation.Euros(ht)} HT, {CriteresConsultation.Euros(ttc)} TTC, placé dans la file des éditions.",
            [new TraceGeste("demande", $"l'édition « {titre} »", cle, "a cree", null, new { Etat = nomRpt, Articles = n, TotalHt = ht, TotalTtc = ttc, TvaReelle = tvaReelle })], [cle])
            { Editions = [editionPosee] };
    }

    /// <summary>
    /// La REQUETE de l'édition ANALYTIQUE (Expresso_JVenteAnalytique.rpt) : celle que RIG v2 passe telle quelle à l'état (« GoTo Direct »,
    /// frmJournalVente.frm:946), colonnes et alias de :788-843 et :923 -- TTC, prix x quantité (:793-794), code greffe, date, INPI, BODACC, autres,
    /// commentaire, libellé, client, TVA réelle (:819-823), le numéro de la PC et l'abrégé du payeur des clients PC (:826-831, :846-850), le type et
    /// la NOMENCLATURE de la version d'article EN VIGUEUR (:840-843), triée par type, nomenclature, code (:931) ; sur les articles des critères,
    /// en plages d'identifiants.
    /// </summary>
    private static string RequeteAnalytique(bool pc, decimal tvaReelle, IEnumerable<int> ids)
    {
        var tva = tvaReelle.ToString("#,##0.00", CultureInfo.GetCultureInfo("fr-FR")).Replace("\u202F", " ", StringComparison.Ordinal).Replace("\u00A0", " ", StringComparison.Ordinal);
        return "SELECT ARTUT_MONTANT_TTC AS TTC, (ARTUT_PRIX_UHT * ARTUT_QUANTITE) AS PrixUht, ISNULL(ARTCL_CODE_ARTICLE_GREFFE, ARTUT_CODE_ARTICLE) AS Code_ARTICLE, " +
               "ARTUT_DATE_CREATION AS DATE_SQL, ARTUT_NUMERO_FACTURE, ARTUT_MONTANT_INPI AS INPI, ARTUT_MONTANT_BODACC AS BODACC, ARTUT_MONTANT_AUTRE AS AUTRE, " +
               "ARTUT_COMMENTAIRE, ARTUT_LIBELLE, ARTUT_ID_CLIEN, ARTUT_ID_UTLST, ARTUT_QUANTITE, ARTUT_TAUX_TVA, CLIENT.CLIEN_ID_CLIEN, CLIENT.CLIEN_NOM, " +
               $"'{tva}' AS TVA_REELLE, ARTUT_ID_ARTUT, " +
               (pc ? "ISNULL(PRCLL_NUM_PC, PREVE_NUM_PRV) AS PRCLL_NUM_PC, PYEUR_ABREGE, " : "'' AS PRCLL_NUM_PC, '' AS PYEUR_ABREGE, ") +
               "ARTCL_TYPE_ARTICLE, ARTCL_NOMENCLATURE AS NOMENCLATURE, 0 AS MONTANT_TVA " +
               "FROM ARTICLE_UTILISE INNER JOIN CLIENT ON ARTUT_ID_CLIEN = CLIENT.CLIEN_ID_CLIEN " +
               "LEFT OUTER JOIN ARTICLE ON ARTCL_CODE_ARTICLE_RIG = ARTUT_CODE_ARTICLE" + LecteurJournalVente.VersionEnVigueur(null, null) + " " +
               "LEFT OUTER JOIN FACTURE ON ARTUT_NUMERO_FACTURE = FACTU_NUMERO_FACTURE " +
               (pc ? "LEFT OUTER JOIN PAYEUR ON FACTU_ID_PYEUR = PYEUR_ID_PYEUR LEFT OUTER JOIN PROCEDURE_COLLECTIVE ON CLIEN_ID_CLIEN = PRCLL_ID_CLIEN " +
                     "LEFT OUTER JOIN PREVENTION ON CLIEN_ID_CLIEN = PREVE_ID_CLIEN " : "") +
               $"WHERE {Plages("ARTUT_ID_ARTUT", ids)} ORDER BY ARTCL_TYPE_ARTICLE, NOMENCLATURE, ARTUT_CODE_ARTICLE";
    }

    /// <summary>
    /// La REQUETE des éditions par titre : les lignes de la table ##JOURNAL_VENTES de RIG v2 (m_PreparerRecordset :963-1052), sous ses noms de
    /// colonnes -- un TITRE (TI) porte la somme des articles liés de la même facture (TTC, prix x quantité, INPI, BODACC, autres, le plus fort
    /// taux, le montant de TVA), « Titre seulement » une quantité de 1 ; un autre article, ses montants (PRIX_UHT = prix x quantité).
    /// </summary>
    private static string RequeteParTitre(bool titreSeulement, IEnumerable<int> ids)
        => "SELECT CASE WHEN ar.ARTCL_TYPE_ARTICLE = 'TI' THEN ISNULL(t.TTC, 0) ELSE au.ARTUT_MONTANT_TTC END AS TTC, " +
           "CASE WHEN ar.ARTCL_TYPE_ARTICLE = 'TI' THEN ISNULL(t.PUHT, 0) ELSE au.ARTUT_PRIX_UHT * au.ARTUT_QUANTITE END AS PRIX_UHT, " +
           "ISNULL(ar.ARTCL_CODE_ARTICLE_GREFFE, au.ARTUT_CODE_ARTICLE) AS CODE_ARTICLE, au.ARTUT_DATE_CREATION AS DATE_CREATION, au.ARTUT_NUMERO_FACTURE AS NUM_FACTURE, " +
           "CASE WHEN ar.ARTCL_TYPE_ARTICLE = 'TI' THEN ISNULL(t.INPI, 0) ELSE au.ARTUT_MONTANT_INPI END AS INPI, " +
           "CASE WHEN ar.ARTCL_TYPE_ARTICLE = 'TI' THEN ISNULL(t.BODACC, 0) ELSE au.ARTUT_MONTANT_BODACC END AS BODACC, " +
           "CASE WHEN ar.ARTCL_TYPE_ARTICLE = 'TI' THEN ISNULL(t.AUTRE, 0) ELSE au.ARTUT_MONTANT_AUTRE END AS AUTRE, " +
           "LEFT(ISNULL(au.ARTUT_COMMENTAIRE, ''), 255) AS COMMENTAIRE, LEFT(ISNULL(au.ARTUT_LIBELLE, ''), 255) AS LIBELLE, au.ARTUT_ID_CLIEN AS ID_CLIEN, " +
           $"au.ARTUT_ID_UTLST AS ID_UTLST, {(titreSeulement ? "1" : "au.ARTUT_QUANTITE")} AS QUANTITE, " +
           "CASE WHEN ar.ARTCL_TYPE_ARTICLE = 'TI' THEN ISNULL(t.TAUX, 0) ELSE au.ARTUT_TAUX_TVA END AS TAUX_TVA, CLIEN_ID_CLIEN, CLIEN_NOM, au.ARTUT_ID_ARTUT AS ID_ARTUT, " +
           "ar.ARTCL_TYPE_ARTICLE AS TYPE_ARTICLE, CASE WHEN ar.ARTCL_TYPE_ARTICLE = 'TI' THEN ISNULL(t.TVA, 0) ELSE 0 END AS MONTANT_TVA " +
           "FROM ARTICLE_UTILISE AS au INNER JOIN CLIENT ON au.ARTUT_ID_CLIEN = CLIEN_ID_CLIEN " +
           "OUTER APPLY (SELECT TOP (1) ARTCL_TYPE_ARTICLE, ARTCL_CODE_ARTICLE_GREFFE FROM ARTICLE WHERE ARTCL_CODE_ARTICLE_RIG = au.ARTUT_CODE_ARTICLE ORDER BY ARTCL_DATE_APPLICATION DESC) AS ar " +
           "OUTER APPLY (SELECT SUM(x.ARTUT_MONTANT_TTC) AS TTC, SUM(x.ARTUT_PRIX_UHT * x.ARTUT_QUANTITE) AS PUHT, SUM(x.ARTUT_MONTANT_INPI) AS INPI, " +
           "SUM(x.ARTUT_MONTANT_BODACC) AS BODACC, SUM(x.ARTUT_MONTANT_AUTRE) AS AUTRE, MAX(x.ARTUT_TAUX_TVA) AS TAUX, " +
           "SUM(x.ARTUT_PRIX_UHT * x.ARTUT_QUANTITE * (x.ARTUT_TAUX_TVA / 100)) AS TVA FROM ARTICLE_UTILISE AS x " +
           "WHERE x.ARTUT_ID_TITRE_LIE = au.ARTUT_ID_ARTUT AND x.ARTUT_NUMERO_FACTURE = au.ARTUT_NUMERO_FACTURE) AS t " +
           $"WHERE {Plages("au.ARTUT_ID_ARTUT", ids)}";

    /// <summary>Les identifiants <paramref name="ids"/> en plages (« col BETWEEN a AND b OR col IN (…) ») : les articles d'un journal se suivent,
    /// et la REQUETE d'un mois reste courte là où une liste IN de dizaines de milliers de valeurs épuise SQL Server (erreur 8623).</summary>
    internal static string Plages(string colonne, IEnumerable<int> ids)
    {
        var tries = ids.Distinct().Order().ToArray();
        var plages = new List<string>();
        var seuls = new List<int>();
        for (var i = 0; i < tries.Length;)
        {
            var j = i;
            while (j + 1 < tries.Length && tries[j + 1] == tries[j] + 1) j++;
            if (j - i >= 2) plages.Add(string.Create(CultureInfo.InvariantCulture, $"{colonne} BETWEEN {tries[i]} AND {tries[j]}"));
            else for (var k = i; k <= j; k++) seuls.Add(tries[k]);
            i = j + 1;
        }
        if (seuls.Count > 0) plages.Add($"{colonne} IN ({string.Join(", ", seuls.Select(s => s.ToString(CultureInfo.InvariantCulture)))})");
        return "(" + string.Join(" OR ", plages) + ")";
    }
}

/// <summary>
/// « Suivi des encaissements » (PROC_SUIVIENCAISS) : « Imprimer » pose l'état des encaissements non remis des comptes affichés. Lignes :
/// LecteurSuiviEncaissements (LecteurRemisesBanque.cs). Lot 22 du plan-0b5d53ce, 09/12/2026.
///
/// SOURCE (VB6 Expresso) : frmSuiviEncaiss.frm, cmdImprimer_Click (:11-88). Contrôles, avant toute écriture : un compte au moins (« Aucun
/// compte n'est sélectionné. », :36-41) ; un exercice en cours (Form_Activate :90-94, au mot près) ; chaque compte est à la liste de
/// l'agent (un compte privé sans l'habilitation EXPBANKSPE est refusé, comme la liste qui ne le montre pas) ; au moins un encaissement non
/// remis (« Aucun mouvements non remis n'a été trouvé concernant le(s) compte(s) selectionné(s) », :70-73, au mot près). L'ÉTAT :
/// Expresso_SuiviEncaiss.rpt, titre « SUIVI DES ENCAISSEMENTS » (:55-58) ; REQUETE : l'UNION de RIG v2 (:20-33, ORDER BY :42), un SELECT par
/// compte (son numéro, son libellé, le « solde après remise » de la liste en SoldePrecedent, puis ENCAISSEMENT x VENTILATION de ses modes,
/// non remis et non comptabilisés), posé dans la file des éditions (EditionsEtatsV2.PoserAsync). TOTAL : la somme des ENCMT_MONTANT des
/// lignes de l'état (une par ventilation, comme la requête).
/// NON REPRIS (nommé) : « Editer le Grand Livre des comptes concernés à la suite » (chkGrandLivre, :76-86, frmComptaEdition) -- le grand livre
/// est l'édition de la comptabilité générale (lot 23 du plan). Les comptes imprimés sont ceux qu'affiche la liste (filtrée par la recherche),
/// pas des cases cochées : la forme État de la V3 envoie ses lignes affichées.
/// TRACE : famille « demande », l'état posé.
/// </summary>
internal sealed class EcrivainSuiviEncaissements : IEcrivainEcran
{
    public string Procedure => "PROC_SUIVIENCAISS";
    public string Ecran => "Suivi des encaissements";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    internal const string AucunCompte = "Aucun compte n'est sélectionné.";
    internal const string SansExercice = "Aucun exercice ouvert n'a pu être trouvé. Le traitement est annulé.";
    internal const string SansMouvement = "Aucun mouvements non remis n'a été trouvé concernant le(s) compte(s) selectionné(s)";

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (geste.Demande.Nom != EcrivainJournalCaisse.Imprimer)
            return IssueGeste.Refuser($"Geste « {geste.Demande.Nom} » inconnu du suivi des encaissements : RIG v2 n'a que « {EcrivainJournalCaisse.Imprimer} ».");
        var comptes = geste.Demande.Ids.Select(i => i.Trim()).Where(i => i.Length > 0).Distinct(StringComparer.Ordinal).ToArray();
        if (comptes.Length == 0) return IssueGeste.Refuser(AucunCompte);
        await using (var r = await geste.LireAsync(LecteurSuiviEncaissements.Exercice, ct, new SqlParameter("@maintenant", geste.Maintenant)))
            if (!await r.ReadAsync(ct)) return IssueGeste.Refuser(SansExercice);

        // Les comptes de la liste de l'agent (sans les comptes privés s'il n'a pas l'habilitation), relus dans la transaction.
        bool prives;
        await using (var r = await geste.LireAsync("SELECT COUNT(*) FROM soc.Droit WHERE IdCompte = @agent AND Fonction = @fonction", ct,
                         new SqlParameter("@agent", geste.Agent.Id), new SqlParameter("@fonction", LecteurSuiviEncaissements.Habilitation)))
            prives = await r.ReadAsync(ct) && r.GetInt32(0) > 0;
        var lus = new Dictionary<string, (string Libelle, string Modes, decimal Solde, decimal Remis)>(StringComparer.Ordinal);
        await using (var r = await geste.LireAsync(LecteurSuiviEncaissements.AvecPrive(LecteurSuiviEncaissements.Requete, prives).Replace("/*filtres*/", "", StringComparison.Ordinal),
                         ct, new SqlParameter("@plafond", int.MaxValue), new SqlParameter("@maintenant", geste.Maintenant)))
            while (await r.ReadAsync(ct))
                lus[FormeLigne.Texte(r, "Compte")] = (FormeLigne.Texte(r, "Libelle"), FormeLigne.Texte(r, "Modes"),
                    CriteresConsultation.Decimal(r, "Solde") ?? 0m, CriteresConsultation.Decimal(r, "Remis") ?? 0m);
        var erreurs = comptes.Where(c => !lus.ContainsKey(c))
            .Select(c => IssueGeste.Ligne(c, $"Le compte {c} n'est pas à votre suivi des encaissements (compte privé, ou sans mode de paiement) : relisez la liste.")).ToArray();
        if (erreurs.Length > 0) return IssueGeste.Refuser(erreurs[0].Message, erreurs);

        // L'UNION de RIG v2 (:20-33) : un SELECT par compte, ses modes (MODBQ_MODE_PAIEMENT) en IN ; les textes sont doublés (DQ).
        static string Dq(string s) => "'" + s.Replace("'", "''", StringComparison.Ordinal) + "'";
        var francais = CultureInfo.GetCultureInfo("fr-FR");
        var selects = comptes.Select(c =>
        {
            var (libelle, modes, solde, remis) = lus[c];
            var listeModes = string.Join(", ", modes.Split(", ", StringSplitOptions.RemoveEmptyEntries).Select(Dq));
            return $"(SELECT {Dq(c)} as Compte,{Dq(libelle)} as Libelle,{Dq((solde + remis).ToString("0.00", francais))} as SoldePrecedent," +
                   "ENCMT_DATE_ENCAISSEMENT, ENCMT_DESIGNATION_PAYEUR, ENCMT_MONTANT, ENCMT_DESIGNATION_BANQUE, ENCMT_NUMERO_TITRE, ENCMT_MODE_PAIEMENT , VENTI_ID_AFFRE, ENCMT_ID_ENCMT " +
                   $"FROM ENCAISSEMENT INNER JOIN VENTILATION ON ENCMT_ID_ENCMT = VENTI_ID_ENCMT WHERE ENCMT_MODE_PAIEMENT IN ({listeModes}) " +
                   "AND ENCMT_REMIS IS NULL AND ENCMT_DATE_COMPTABILISATION IS NULL)";
        }).ToArray();
        var requete = string.Join(" UNION ", selects) + " ORDER BY Compte, ENCMT_DATE_ENCAISSEMENT, ENCMT_MONTANT, ENCMT_ID_ENCMT";

        // Les lignes de l'état, lues dans la base V3 (v2.*) : leur nombre et leur total.
        var n = 0;
        var total = 0m;
        var modesV3 = comptes.SelectMany(c => lus[c].Modes.Split(", ", StringSplitOptions.RemoveEmptyEntries)).Distinct(StringComparer.Ordinal).ToArray();
        var parametres = modesV3.Select((m, k) => new SqlParameter($"@m{k}", m)).ToArray();
        // Une ligne par encaissement et affaire ventilée (UNION dédoublonne, les autres colonnes sont celles de l'encaissement), et par compte
        // du mode : un mode de deux comptes y figure deux fois, sous chacun.
        foreach (var c in comptes)
        {
            var siens = lus[c].Modes.Split(", ", StringSplitOptions.RemoveEmptyEntries);
            var noms = siens.Select(m => "@m" + Array.IndexOf(modesV3, m).ToString(CultureInfo.InvariantCulture));
            await using var r = await geste.LireAsync($"""
                SELECT COUNT(*), ISNULL(SUM(x.ENCMT_MONTANT), 0) FROM (
                    SELECT DISTINCT e.ENCMT_ID_ENCMT, v.VENTI_ID_AFFRE, e.ENCMT_MONTANT FROM v2.ENCAISSEMENT AS e INNER JOIN v2.VENTILATION AS v ON v.VENTI_ID_ENCMT = e.ENCMT_ID_ENCMT
                    WHERE e.ENCMT_MODE_PAIEMENT IN ({string.Join(", ", noms)}) AND e.ENCMT_REMIS IS NULL AND e.ENCMT_DATE_COMPTABILISATION IS NULL) AS x
                """, ct, [.. parametres.Select(p => new SqlParameter(p.ParameterName, p.Value))]);
            if (await r.ReadAsync(ct)) { n += r.GetInt32(0); total += Convert.ToDecimal(r.GetValue(1), CultureInfo.InvariantCulture); }
        }
        if (n == 0) return IssueGeste.Refuser(SansMouvement);

        const string titre = "SUIVI DES ENCAISSEMENTS";
        var (idEdition, edition) = await EncaissementsExpresso.PoserEditionAsync(geste,
            new EditionsEtatsV2.Etat("SUIVIENCAISS", titre, "Expresso_SuiviEncaiss.rpt", requete, n, total), "", ct);
        var cle = idEdition.ToString(CultureInfo.InvariantCulture);
        var nc = comptes.Length;
        return new IssueGeste.Fait($"{titre} : {nc} compte{(nc > 1 ? "s" : "")}, {n} ligne{(n > 1 ? "s" : "")} non remise{(n > 1 ? "s" : "")}, " +
                                   $"{CriteresConsultation.Euros(total)}, placé dans la file des éditions.",
            [new TraceGeste("demande", $"l'édition « {titre} »", cle, "a cree", null, new { Etat = "Expresso_SuiviEncaiss.rpt", Comptes = comptes, Lignes = n, Total = total })], [cle])
            { Editions = [edition] };
    }
}
