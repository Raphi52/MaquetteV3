using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Socle.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransMain;

/// <summary>
/// « Comptabilisation » (PROC_COMPTABILISATION, écran fait main web/src/ecrans/EcranComptabilisation.tsx) : le geste « Comptabiliser »
/// les FACTURES des journées cochées -- figer leurs écritures (FACTU_DATE_COMPTABILISATION). Joué par la route POST
/// RoutesComptabilisation.Comptabiliser (ModuleComptabilisation.cs) dans la transaction et le journal des gestes du socle
/// (EcrivainsEcrans.JouerAsync) : écritures v2.* seulement. Plan « RIG v3 complet, mesuré par le banc du parcours complet », lot 12,
/// 28/11/2026 ; la lecture : LectureComptabilisation.cs (ses règles d'arbre sont reprises ici pour refuser ce que RIG v2 ne laisse pas
/// cocher).
///
/// SOURCE (ancien RIG, D:\RigApplication\Source) :
///   - PROC_COMPTABILISATION\OPE_COMPTABILISATION.sauve (:253-347) : pour chaque journée dont le nœud des factures est coché,
///     Comptabilisation.ComptabiliserFacturesJour puis Facture.UpdateDateCompta (:271-290), et, la journée faite, les deux demandes
///     closes « Comptabilisation des factures de la journée du : jj/mm/aaaa » (« des journées : …, » au-delà d'une) et
///     « Comptabilisation des encaissements » au code du processus (:316-337 ; la liste des journées d'encaissements n'y est jamais
///     remplie, d'où ce libellé seul) ;
///   - RigMetier\Facture\Facture.cs, UpdateDateCompta (:573-580) : FACTU_DATE_COMPTABILISATION = maintenant pour les factures CRÉÉES ce
///     jour et pas encore comptabilisées ;
///   - RigMetier\Facture\Comptabilisation.cs, ComptabiliserFacturesJour (:24-104) : AUCUN transfert en comptabilité quand le réglage
///     EXPRESSO_TYPE_COMPTA n'est pas « EXPRESSO » (défaut « EXPRESSO »), quand le greffe n'utilise pas la trésorerie
///     (GRPAR_COMPTA_TRESO_USED, DEFAULT 1) ou que sa comptabilité n'est ni SELARL ni TVAFACT, ou que le TTC du jour est nul ;
///   - les cases que RIG v2 ne laisse pas cocher (TreeView\TreeViewJoursCompta.cs, CheckNodeParent :366-390) : les factures d'une
///     journée qui a des affaires en cours (NbAffaire &gt; 0) ; l'arbre vide sur une facture sans demande (le message d'ANOMALIE,
///     OPE_COMPTABILISATION.cs:186-193, :489-501) ; EXPRESSO_FIGERFACTAUTO à « 0 » : cocher la journée ne coche pas ses factures
///     (:380-382) -- le nœud des factures se coche seul, ce que ce geste fait ;
///   - le TRANSFERT en comptabilité quand il est dû (ComptabiliserFacturesJour :33-101, avant UpdateDateCompta : OPE_COMPTABILISATION.cs:276),
///     une pièce équilibrée au journal GRPAR_COMPTA_JOURNAL_ECRITURE_AUTO_TVA : TransfererAsync. Repris au lot 7 du plan « copie de dev
///     enrichie » (30/11/2026) : la copie de RIG_DEV (SELARL, trésorerie utilisée, exercice E2026 ouvert) refusait chaque journée.
/// NON REPRIS (refusé, nommé au compte rendu du lot 12) : le LETTRAGE (EXPRESSO_LETTRAGE_ENABLED à « 1 », Lettrage.LettrerAffaire /
/// LettrerClientCompte / LettrerFacture, :276-288) : le geste est alors refusé, rien n'est figé. Les nœuds d'encaissements (remis, PV, REG : ComptabiliserRemis, ComptabiliserEncaissSpecial) ne
/// sont pas offerts par ce geste.
/// TRACE : famille « facture », « a valide », une ligne par journée.
/// </summary>
public static class EcritureComptabilisation
{
    /// <summary>Le nom de l'écran au journal des gestes.</summary>
    public const string Ecran = "Comptabilisation";

    /// <summary>Le code du processus de RIG v2 (Processus.MetierCodeProcessus de PROC_COMPTABILISATION), celui des demandes écrites.</summary>
    public const string CodeProcessus = "COMPTABILISATION";

    /// <summary>Les gestes écrits : tout autre type est refusé par la route (rien d'écrit).</summary>
    public static readonly IReadOnlyCollection<TypeGeste> Gestes = [TypeGeste.Confirmer];

    private static readonly CultureInfo Francais = CultureInfo.GetCultureInfo("fr-FR");

    /// <summary>Comptabilise les factures des journées « aaaa-mm-jj » du geste (Ids), de la plus ancienne à la plus récente.</summary>
    public static async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        var jours = new SortedSet<DateTime>();
        foreach (var id in geste.Demande.Ids)
        {
            if (!DateTime.TryParseExact(id, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var jour))
                return IssueGeste.Refuser($"Journée illisible : « {id} » (aaaa-mm-jj attendu).");
            jours.Add(jour.Date);
        }
        // « Aucune case n'a été cochée » (OPE_COMPTABILISATION.cs:341-344).
        if (jours.Count == 0) return IssueGeste.Refuser("Aucune case n'a été cochée");

        // L'arbre vide de RIG v2 : une facture non comptabilisée sans demande bloque tout (:186-193).
        await using (var r = await geste.LireAsync("""
            SELECT COUNT(*) FROM v2.FACTURE AS f LEFT JOIN v2.DEMANDE AS d ON d.DMND_NUM_DEMANDE = f.FACTU_NUM_DEMANDE
            WHERE f.FACTU_DATE_COMPTABILISATION IS NULL AND d.DMND_NUM_DEMANDE IS NULL
            """, ct))
            if (await r.ReadAsync(ct) && r.GetInt32(0) is var sansDemande && sansDemande > 0)
                return IssueGeste.Refuser($"ANOMALIE : {sansDemande} facture(s) ne sont rattachées à aucune demande. Merci de contacter Amitel.");

        if (await ReglageAsync(geste, "EXPRESSO_LETTRAGE_ENABLED", ct) is "1")
            return IssueGeste.Refuser("Le lettrage est activé dans ce greffe (EXPRESSO_LETTRAGE_ENABLED) : la V3 ne lettre pas encore les factures " +
                                      "qu'elle comptabilise. Rien n'est comptabilisé ; comptabilisez ces journées dans RIG v2.");
        var transfertPossible = (await ReglageAsync(geste, "EXPRESSO_TYPE_COMPTA", ct) ?? "EXPRESSO") == "EXPRESSO" && await TresorerieSelarlOuTvaAsync(geste, ct);

        var traces = new List<TraceGeste>();
        var faites = new List<DateTime>();
        var total = 0;
        foreach (var jour in jours)
        {
            int nombre, enCours;
            decimal ttc;
            await using (var r = await geste.LireAsync("""
                SELECT COUNT(*) AS Nombre, ISNULL(SUM(f.FACTU_MONTANT_TTC), 0) AS Ttc,
                       SUM(CASE WHEN a.AFFRE_ID_UTLST_EN_COURS > 0 THEN 1 ELSE 0 END) AS EnCours
                FROM v2.FACTURE AS f WITH (UPDLOCK)
                LEFT JOIN v2.DEMANDE AS d ON d.DMND_NUM_DEMANDE = f.FACTU_NUM_DEMANDE
                LEFT JOIN v2.AFFAIRE AS a ON a.AFFRE_ID_AFFRE = d.DMND_ID_AFFRE
                WHERE f.FACTU_DATE_CREATION >= @jour AND f.FACTU_DATE_CREATION < DATEADD(day, 1, @jour) AND f.FACTU_DATE_COMPTABILISATION IS NULL
                """, ct, new SqlParameter("@jour", jour)))
            {
                await r.ReadAsync(ct);
                nombre = r.GetInt32(0);
                ttc = Convert.ToDecimal(r.GetValue(1), CultureInfo.InvariantCulture);
                enCours = r.IsDBNull(2) ? 0 : r.GetInt32(2);
            }
            var libelleJour = jour.ToString("dd/MM/yyyy", Francais);
            if (nombre == 0) return IssueGeste.Refuser($"Aucune facture à comptabiliser le {libelleJour}.");
            if (enCours > 0)
                return IssueGeste.Refuser($"Les factures du {libelleJour} ne se comptabilisent pas : {enCours} affaire(s) sont en cours de traitement " +
                                          "(RIG v2 décoche ce nœud). Rien n'est comptabilisé.");
            int? piece = null;
            if (transfertPossible && ttc != 0)
            {
                var (numero, refusTransfert) = await TransfererAsync(geste, jour, libelleJour, ttc, ct);
                if (numero is null) return IssueGeste.Refuser(refusTransfert!);
                piece = numero;
            }

            var figees = await geste.EcrireAsync("""
                UPDATE v2.FACTURE SET FACTU_DATE_COMPTABILISATION = @maintenant
                WHERE FACTU_DATE_CREATION >= @jour AND FACTU_DATE_CREATION < DATEADD(day, 1, @jour) AND FACTU_DATE_COMPTABILISATION IS NULL
                """, ct, new SqlParameter("@maintenant", geste.Maintenant), new SqlParameter("@jour", jour));
            faites.Add(jour);
            total += figees;

            // Les deux demandes de RIG v2, la journée faite (:316-337).
            var message = "Comptabilisation des factures" + (faites.Count == 1
                ? " de la journée du : " + faites[0].ToString("dd/MM/yyyy", Francais)
                : " des journées : " + string.Concat(faites.Select(d => d.ToString("dd/MM/yyyy", Francais) + ", ")));
            var (demande, refus) = await DemandeClotureeV2.EcrireAsync(geste, CodeProcessus, message, null, ct);
            if (demande is null) return IssueGeste.Refuser(refus!);
            var (demandeEnc, refusEnc) = await DemandeClotureeV2.EcrireAsync(geste, CodeProcessus, "Comptabilisation des encaissements", null, ct);
            if (demandeEnc is null) return IssueGeste.Refuser(refusEnc!);

            traces.Add(new TraceGeste("facture", $"les factures de la journée du {libelleJour}", jour.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                "a valide", null, new { Journee = libelleJour, Factures = figees, MontantTtc = ttc, Demande = demande.Numero, PieceComptable = piece }));
        }
        return IssueGeste.Ecrit($"{total} facture(s) comptabilisée(s) sur {faites.Count} journée(s).",
            [.. faites.Select(d => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))], [.. traces]);
    }

    /// <summary>Le libellé des lignes de la pièce de transfert, celui de RIG v2 (Comptabilisation.cs:84-93).</summary>
    public static string LibelleTransfert(DateTime jour) => "Transfert auto.factures du " + jour.ToString("dd/MM/yyyy", Francais);

    /// <summary>
    /// Le TRANSFERT en comptabilité des factures du <paramref name="jour"/> non comptabilisées (RigMetier\Facture\Comptabilisation.cs,
    /// ComptabiliserFacturesJour :33-101 ; Compta\Compta_Ligne_Ecriture.cs, CreerLigneEcriture :49-68 et SauvePiece :70-150). Les montants :
    /// prix HT x quantité de chaque article des factures du jour (ARTUT_NUMERO_FACTURE), rangés par taux de TVA (20,6 / 19,6 / 18,6, tout
    /// autre taux sur le compte « 20 % ») ; débours BODACC, INPI, autres ; la TVA = TTC - tout le reste. La pièce : le TTC au DÉBIT du
    /// compte collectif client, chaque autre montant non nul au CRÉDIT de son compte (un montant négatif passe de l'autre côté), au
    /// journal GRPAR_COMPTA_JOURNAL_ECRITURE_AUTO_TVA, dans l'exercice qui couvre la journée, numérotée par le compteur du journal pour
    /// cet exercice (COMPTA_COMPTEUR, dernier numéro + 1). Rend le numéro de la pièce, ou le refus : les « Erreur : … » de RIG v2 mot pour
    /// mot (exercice absent ou fermé, compte manquant). Là où SauvePiece de RIG v2 ne fait que journaliser et sort sans rien écrire
    /// (journal introuvable ou en sommeil, compteur absent) -- puis fige quand même les factures --, la V3 REFUSE : rien n'est figé sans
    /// sa pièce. Rejoué au banc EcransMainBaseCheck (CopieDevLot7.cs).
    /// </summary>
    private static async Task<(int? Piece, string? Refus)> TransfererAsync(GesteEnCours geste, DateTime jour, string libelleJour, decimal ttc,
                                                                           CancellationToken ct)
    {
        async Task<string> Parametre(string colonne)
            => Convert.ToString(await DemandeClotureeV2.ParametreGreffeAsync(geste, colonne, ct), CultureInfo.InvariantCulture)?.Trim() ?? "";
        var cptEmol196 = await Parametre("GRPAR_COMPTA_EMOL_HT_196");
        var cptEmol20 = await Parametre("GRPAR_COMPTA_EMOL_HT_20");
        var cptEmol186 = await Parametre("GRPAR_COMPTA_EMOL_HT_186");
        var cptEmol206 = await Parametre("GRPAR_COMPTA_EMOL_HT_206");
        var cptTvaAttente = await Parametre("GRPAR_COMPTA_TVA_ATTENTE");
        var cptBodacc = await Parametre("GRPAR_COMPTA_DEB_BODACC");
        var cptInpi = await Parametre("GRPAR_COMPTA_DEB_INPI");
        var cptAutre = await Parametre("GRPAR_COMPTA_DEB_AUTRE_EXO");
        var codeJournal = await Parametre("GRPAR_COMPTA_JOURNAL_ECRITURE_AUTO_TVA");
        var cptCollectif = await Parametre("GRPAR_COMPTE_COLLECTIF_CLT");

        // Compta_Exercice.GetExerciceOuvertParDate (:29-37) : l'exercice dont les dates couvrent la journée, quel que soit son état.
        string? exercice = null, etat = null;
        await using (var r = await geste.LireAsync("""
            SELECT TOP (1) CEXER_CODE_EXERCICE, CEXER_ETAT_COMPTABLE FROM v2.COMPTA_EXERCICE
            WHERE CEXER_DATE_OUVERTURE <= @jour AND CEXER_DATE_CLOTURE >= @jour
            """, ct, new SqlParameter("@jour", jour)))
            if (await r.ReadAsync(ct))
            {
                exercice = Convert.ToString(r.GetValue(0), CultureInfo.InvariantCulture)?.Trim();
                etat = r.IsDBNull(1) ? null : Convert.ToString(r.GetValue(1), CultureInfo.InvariantCulture)?.Trim();
            }
        if (string.IsNullOrEmpty(exercice)) return (null, $"Erreur : Aucun exercice ouvert au {libelleJour}");
        if (etat != "Ouvert") return (null, $"Erreur : L'exercice concerné n'est plus ouvert au {libelleJour}");

        decimal emol196 = 0, emol186 = 0, emol206 = 0, emol20 = 0, bodacc = 0, inpi = 0, autre = 0;
        await using (var r = await geste.LireAsync("""
            SELECT a.ARTUT_TAUX_TVA AS Taux, ISNULL(a.ARTUT_PRIX_UHT, 0) * ISNULL(a.ARTUT_QUANTITE, 0) AS Ht,
                   ISNULL(a.ARTUT_MONTANT_BODACC, 0) AS Bodacc, ISNULL(a.ARTUT_MONTANT_INPI, 0) AS Inpi, ISNULL(a.ARTUT_MONTANT_AUTRE, 0) AS Autre
            FROM v2.ARTICLE_UTILISE AS a JOIN v2.FACTURE AS f ON f.FACTU_NUMERO_FACTURE = a.ARTUT_NUMERO_FACTURE
            WHERE f.FACTU_DATE_CREATION >= @jour AND f.FACTU_DATE_CREATION < DATEADD(day, 1, @jour) AND f.FACTU_DATE_COMPTABILISATION IS NULL
            """, ct, new SqlParameter("@jour", jour)))
            while (await r.ReadAsync(ct))
            {
                var ht = Convert.ToDecimal(r["Ht"], CultureInfo.InvariantCulture);
                // Comparé comme RIG v2 : DBFloat.SetObj (RigTools\SQL\DBObject.cs) lit un real en (double)(float), puis « == 19.6 ». Sur
                // RIG_DEV (ARTUT_TAUX_TVA real), 19,6 lu vaut 19.600000381... : aucun des trois cas ne répond et tout l'HT va au compte
                // « 20 % », ce que fait RIG v2 ; une colonne float (double) répondrait.
                switch (r.IsDBNull(0) ? 0d : Convert.ToDouble(r.GetValue(0), CultureInfo.InvariantCulture))
                {
                    case 20.6: emol206 += ht; break;
                    case 19.6: emol196 += ht; break;
                    case 18.6: emol186 += ht; break;
                    default: emol20 += ht; break;
                }
                bodacc += Convert.ToDecimal(r["Bodacc"], CultureInfo.InvariantCulture);
                inpi += Convert.ToDecimal(r["Inpi"], CultureInfo.InvariantCulture);
                autre += Convert.ToDecimal(r["Autre"], CultureInfo.InvariantCulture);
            }
        var tva = ttc - emol186 - emol196 - emol206 - emol20 - bodacc - inpi - autre;

        // Les comptes manquants (:68-77), dans l'ordre de RIG v2.
        const string Manquant = "Erreur : paramétrages manquants ({0}) pour le transfert en comptabilité.";
        foreach (var (montant, compte, quoi) in new[]
                 {
                     (emol186, cptEmol186, "émolument à 18.6%"), (emol196, cptEmol196, "émolument à 19.6%"), (emol206, cptEmol206, "émolument à 20.6%"),
                     (emol20, cptEmol20, "compte émolument"), (bodacc, cptBodacc, "compte BODACC"), (inpi, cptInpi, "compte INPI"),
                     (autre, cptAutre, "compte débours autres"), (tva, cptTvaAttente, "compte TVA attente"),
                 })
            if (montant != 0 && compte.Length == 0) return (null, string.Format(CultureInfo.InvariantCulture, Manquant, quoi));
        if (codeJournal.Length == 0) return (null, string.Format(CultureInfo.InvariantCulture, Manquant, "Journal"));
        if (cptCollectif.Length == 0) return (null, string.Format(CultureInfo.InvariantCulture, Manquant, "compte collectif"));

        // SauvePiece (:70-133) : le journal, actif ; le compteur du journal pour l'exercice, lu sous verrou dans la transaction du geste.
        string? compteur = null;
        var enSommeil = false;
        await using (var r = await geste.LireAsync("SELECT CJOUR_CODE_COMPTEUR, CJOUR_DATE_SOMMEIL FROM v2.COMPTA_JOURNAL WHERE CJOUR_CODE_JOURNAL = @j", ct,
                         new SqlParameter("@j", codeJournal)))
            if (await r.ReadAsync(ct))
            {
                compteur = Convert.ToString(r.GetValue(0), CultureInfo.InvariantCulture)?.Trim();
                enSommeil = !r.IsDBNull(1);
            }
        if (compteur is null)
            return (null, $"Le code journal {codeJournal} est introuvable. Impossible d'enregistrer la pièce : rien n'est comptabilisé.");
        if (enSommeil) return (null, $"Le journal {codeJournal} est en sommeil. Impossible d'enregistrer la pièce : rien n'est comptabilisé.");
        int? dernier = null;
        await using (var r = await geste.LireAsync("""
            SELECT CCPTU_DERNIER_CHRONO_AFFECTE FROM v2.COMPTA_COMPTEUR WITH (UPDLOCK, HOLDLOCK)
            WHERE CCPTU_CODE_COMPTEUR = @compteur AND CCPTU_CODE_EXERCICE = @exercice
            """, ct, new SqlParameter("@compteur", compteur), new SqlParameter("@exercice", exercice)))
            if (await r.ReadAsync(ct)) dernier = r.IsDBNull(0) ? 0 : Convert.ToInt32(r.GetValue(0), CultureInfo.InvariantCulture);
        if (dernier is null)
            return (null, $"Le compteur du journal {codeJournal} est introuvable pour l'exercice {exercice}. Impossible d'enregistrer la pièce : rien n'est comptabilisé.");
        var piece = dernier.Value + 1;
        await geste.EcrireAsync("""
            UPDATE v2.COMPTA_COMPTEUR SET CCPTU_DERNIER_CHRONO_AFFECTE = @piece WHERE CCPTU_CODE_COMPTEUR = @compteur AND CCPTU_CODE_EXERCICE = @exercice
            """, ct, new SqlParameter("@piece", piece), new SqlParameter("@compteur", compteur), new SqlParameter("@exercice", exercice));

        // Les lignes (:84-93) : le collectif, puis les contreparties non nulles dans l'ordre de RIG v2.
        var utilisateur = await DemandeClotureeV2.UtilisateurV2Async(geste, ct);
        var libelle = LibelleTransfert(jour);
        async Task Ligne(string compte, decimal debit, decimal credit, string reference)
            => await geste.InsererAsync("v2.COMPTA_LIGNE_ECRITURE", "CLECR_ID_LIGNE_ECRITURE", new Dictionary<string, object?>
            {
                ["CLECR_CODE_EXERCICE"] = exercice, ["CLECR_CODE_JOURNAL"] = codeJournal, ["CLECR_NUMERO_COMPTE"] = compte,
                ["CLECR_NUMERO_PIECE"] = piece, ["CLECR_LIBELLE"] = libelle, ["CLECR_REFERENCE"] = reference,
                ["CLECR_DEBIT"] = debit > 0 ? debit : 0m, ["CLECR_CREDIT"] = credit > 0 ? credit : 0m, ["CLECR_DATE_COMPTABLE"] = jour,
                ["CLECR_DATE_CREATION"] = geste.Maintenant, ["CLECR_DATE_DERNIERE_MODIFICATION"] = geste.Maintenant, ["CLECR_MODIFIABLE"] = false,
                ["CLECR_ID_UTILISATEUR"] = utilisateur,
            }, ct);
        await Ligne(cptCollectif, ttc > 0 ? ttc : 0, ttc > 0 ? 0 : -ttc, "TTC facturé");
        foreach (var (montant, compte, reference) in new[]
                 {
                     (emol20, cptEmol20, "Emoluments facturé"), (emol196, cptEmol196, "Emoluments facturé"), (emol206, cptEmol206, "Emoluments facturé"),
                     (emol186, cptEmol186, "Emoluments facturé"), (bodacc, cptBodacc, "BODACC facturé"), (inpi, cptInpi, "INPI facturé"),
                     (autre, cptAutre, "Débours facturé"), (tva, cptTvaAttente, "TVA facturée"),
                 })
            if (montant != 0) await Ligne(compte, montant > 0 ? 0 : -montant, montant > 0 ? montant : 0, reference);
        return (piece, null);
    }

    /// <summary>Un réglage du greffe (PARAMETRAGE de RIG v2, repris dans soc.Reglage) ; null s'il est absent.</summary>
    private static async Task<string?> ReglageAsync(GesteEnCours geste, string code, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT Valeur FROM soc.Reglage WHERE Code = @c", ct, new SqlParameter("@c", code));
        return await r.ReadAsync(ct) && r["Valeur"] is string v ? v.Trim() : null;
    }

    /// <summary>ComptabiliserFacturesJour (:30-31) : le greffe utilise la trésorerie (GRPAR_COMPTA_TRESO_USED, DEFAULT 1) ET sa comptabilité
    /// est SELARL ou TVAFACT (GRPAR_COMPTA_TYPE_COMPTA) ; les colonnes de GREFFE_PARAMETRE sont dans soc.ParametreGreffe (SOC-003).</summary>
    private static async Task<bool> TresorerieSelarlOuTvaAsync(GesteEnCours geste, CancellationToken ct)
        => await DemandeClotureeV2.TresorerieAsync(geste, ct)
           && Convert.ToString(await DemandeClotureeV2.ParametreGreffeAsync(geste, "GRPAR_COMPTA_TYPE_COMPTA", ct), CultureInfo.InvariantCulture)?.Trim()
               is "SELARL" or "TVAFACT";
}
