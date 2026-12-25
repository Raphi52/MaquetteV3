using System.Globalization;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;

namespace RigV3.Serveur.Socle.EcransGeneres;

// ============================================================
// LES GESTES DE LA COMPTABILITÉ GÉNÉRALE DE L'EXPRESSO (lot 23 du plan-0b5d53ce, « Expresso 4/6 », 10/12/2026 ; choix de l'utilisateur du
// 03/12 : l'Expresso EN ENTIER). Descripteurs : Pont/EcransGeneres/ExpressoComptabilite.cs ; lignes : LecteurComptabiliteGenerale.cs ; la TVA :
// EcrivainTvaExpresso.cs. Mode d'emploi : EcrivainEcran.cs. Tout s'écrit dans les tables de RIG v2 (COMPTA_COMPTE, COMPTA_JOURNAL,
// COMPTA_EXERCICE, COMPTA_COMPTEUR, COMPTA_LIGNE_ECRITURE, ENCAISSEMENT), dans la transaction et le journal des gestes du socle.
//
// SOURCE FAISANT FOI : le programme VB6 Expresso, D:\RigApplication\Source\VB6\Exe\Rig\RIG_Factu_Expresso, et la DLL métier qu'il appelle,
// D:\RigApplication\Source\VB6\Bin Client Serveur Local\RIG_CliSerL_FactMet :
//   - UNE PIÈCE (PiecesComptablesV2) : PIECE.cls, Insertion (:161-300) -- EXPRESSO_TYPE_COMPTA (« EXPRESSO » par défaut) ; le journal (« Impossible
//     de trouver de journal avec ce code : X », « Impossible d'insérer une ligne d'écriture sur un journal en sommeil : X. ») ; le compteur du
//     journal pour l'exercice, sous verrou (« with (tablockx) ») ; chaque date comptable dans l'exercice (« La pièce a une date comptable (aaaa-mm-jj)
//     en dehors de l'exercice X ») ; les lignes (COMPTA_LIGNE_ECRITURE.cls, Insertion :113-240 : DATE_CREATION et DATE_DERNIERE_MODIFICATION =
//     maintenant, CLECR_ID_CFOUR_LC NULL pour 0, CLECR_REFERENCE NULL si vide) ; puis le compteur + 1.
//   - « Plan comptable » (PROC_CPTPLAN) : frmComptaCompte.frm, cmdValider_Click (:169-405) et txtNumero_Validate (:784-870) -- le numéro complété
//     de zéros à 8 chiffres, unique (« Le numéro de compte saisie existe déjà. »), jamais un compte de TVA 4455/4456/4457 (« Les comptes de TVA de
//     racine 445, sont à créer avec l'outil de gestion des comptes de TVA ») ; le libellé obligatoire ; la nature proposée par le numéro
//     (cboNature_GotFocus :79-124 : 6 Charge, 7 Produit, 53 Caisse, 512 et 514 Banque, sinon Divers ; un 512 passe Banque, :230), le sens par la
//     nature (:125-136), pointable pour une banque ou une caisse seulement (m_GestionNature :57-78), le report à nouveau jamais en classe 6 ou 7
//     ni pour un compte pointable, coché d'office en classes 1 à 4 à la création (:850-862), le compte de TVA d'un compte de classe 2, 6 (4456…)
//     ou 7 (44571…) (m_RemplirCboTVA :421-450) ; INSERT (CCPTE_ID_TVA 0 sans TVA, comme RIG v2) ou UPDATE (CCPTE_ID_TVA NULL sans TVA ; décoché
//     « Actif » : CCPTE_DATE_SOMMEIL = maintenant). frmComptaPlan.frm : mnuSupprCompte_Click (:598-694), mnuSommeilMultiple_Click (:962-1030),
//     mnuReveilleMultiple_Click (:923-960), l'édition (m_LancerCrystal :848-890, Expresso_PlanComptable.rpt, « PLAN COMPTABLE - … »).
//   - « Journaux comptables » (PROC_COMPTA_JOURNAUX) : frmComptaJournal.frm, cmdValider_Click (:144-363), cboNature_Click (:63-126 : le
//     compteur imposé par la nature), txtCodeJournal_LostFocus (:716-755 : « Le code journal saisie existe déjà dans la base. »), les favoris et
//     interdits exclusifs (:580-668) ; CJOUR_COMPTE_CONTREPARTIE garde l'espace que RIG v2 y laisse (Left(texte, InStr(texte, " / ")), RIG_DEV :
//     « 51200000 »). frmComptaListeJournaux.frm : suppression (:828-880), sommeil et réveil (:762-827).
//   - « Exercices comptables » (PROC_COMPTA_EXERCICE) : FrmComptaExercice1.frm, cmdNouveau_Click (:104-257 : la création, ses compteurs à 0 sur
//     ceux du dernier exercice ; la modification), VerifieDureeExercice (:259-360), txtCodeExercice_LostFocus (:862-905).
//   - « Saisie des écritures » (PROC_COMPTA_ECRITURES) : frmComptaEcritures.frm -- cboJournaux_Validate (:605-702 : le compteur du journal pour
//     l'exercice, « Une erreur dans la base de donnée a été détectée : le compteur de ce journal est introuvable »), GridEX1_BeforeColUpdate et
//     GridEX1_BeforeUpdate (:1573-1999 : la date dans l'exercice, le compte existant, interdit au journal, en sommeil -- confirmé --, bancaire sur
//     un exercice pré-clôturé, le libellé repris de la ligne précédente, le montant au débit ou au crédit), m_VerifCompteDejaUtilise (:2547-2561),
//     cmdValider_Click (:1145-1334 : « La pièce n°N ne semble pas équilibrée. », « Pièce n°N : le compte de contrepartie (X) n'est pas utilisé. »),
//     m_AjouterLignesDsPiece (:2575-2608 : CLECR_MODIFIABLE = non GRPAR_COMPTA_BLOCAGE_AUTO), la lettre-chèque fournisseur d'une ligne de banque
//     au crédit (:1925-1945 : BANQU_POUR_LC_FOUR).
//   - « Passage en comptabilité » (PROC_PASSAGE_COMPTA) : FrmComptaPAssageEnCompta.frm, cmdValider_Click (:44-75), GridRemis_BeforeColUpdate
//     (:302-334 : la date ni future ni avant la dernière TVA validée, un remboursement jamais groupé), Lancertransfert (:357-405) ;
//     COMPTABILISATION.cls, TransfererRemisDeGestCoVersCompta (:333-531 : le compte d'attente 47199999, le journal dont la banque est la
//     contrepartie, sinon EXPRESSO_REMIS_JOURNAL_DEFAUT, sinon OD ; l'exercice de la date ; 47199999 au crédit, la banque au débit, en une ligne
//     si le mode est groupé, sinon une par encaissement, GererCasSpecialRBT :533-644, RenvoiClient :646-659) ; puis ENCMT_DATE_COMPTABILISATION.
//     NF525 : un encaissement modifié et pas encore signé entre dans la file FILE_TRAITEMENT (SignatureNf525V2, comme le déclencheur de RIG v2).
//   - « Rapprochement bancaire » (PROC_ETAT_RAPPROCHEMENT) : frmComptaRapproch.frm, lvwEcritures_DblClick (:1233-1298 : « Référence de pointage
//     absente. », le solde de début de relevé la première fois), cmdValider_Click (:601-668 : CLECR_REFERENCE_POINTAGE et CLECR_DATE_POINTAGE, ou
//     NULL ; CCPTE_SOLDE_EN_BANQUE = le solde calculé, RafraichitMontantDuBas :836-925, négatif au débit), cmdEdition_Click (:151-295 :
//     Expresso_ERB.rpt, « ETAT DE RAPPROCHEMENT » ; GetSoldeCompte :955-1010).
//   - « Clôture des journaux » (PROC_CLOTJOURNAUX) : frmComptaClotureJournaux.frm, cmdFiger_Click (:43-82) -- CLECR_MODIFIABLE = 0 pour le journal
//     et le mois cochés.
//   - « Éditions comptables » (PROC_COMPTA_EDIT) : frmComptaEdition.frm, m_ImprJournal (:570-692, Expresso_Compta_Journal.rpt), m_ImprGrandLivre
//     (:1098-1278, Expresso_Compta_GrandLivre.rpt), m_ImprBalance (:1465-1540, Expresso_Compta_Balance.rpt), leurs titres et leur « Aucune écriture
//     correspondant à vos critères n'a été trouvée. L'édition est annulée. ».
// Les états Crystal de RIG v2 s'affichent dans FrmCrystal ; la V3 les pose dans la file des éditions (EditionsEtatsV2.PoserAsync).
// Les questions de RIG v2 (MsgboxAvance « Confirmez-vous ? ») sont les Confirmations du descripteur ; une question qui dépend de la saisie
// (un compte en sommeil dans une pièce) est une case à cocher, sans elle le champ est en rouge.
// ÉCARTS NOMMÉS : le plan comptable accepte une nature contraire à la classe du compte (RIG v2 la propose et la laisse confirmer ; seul un 512 est
// forcé en Banque) ; un exercice dont la durée n'est pas de douze mois est accepté (RIG v2 le laisse confirmer) ; la V3 complète le titre du plan
// imprimé par « COMPTES TOUS STATUTS » (la grille de la V3 n'envoie pas son filtre de statut).
// NON REPRIS (nommé, au compte rendu du lot 23 ; un manque du socle écran, sans écriture propre) : la saisie
// lancée depuis le rapprochement (frmComptaRapproch.frm cmdSaisie :1220-1250 : un raccourci qui ouvre frmComptaEcritures sur le journal et
// l'exercice de la banque, sans écriture propre ; le socle ouvre un écran sur une fiche existante -- IssueGeste.OuvrirEcran --, pas une saisie
// neuve pré-remplie : « Saisie des écritures » s'ouvre au menu).
// FAITS depuis (lot 23, 10-11/12/2026) : le transfert vers SAGE (PIECE.cls:296-368, PiecesComptablesV2.TransfererSageAsync), le cas SELARL du
// greffe 5902 (FrmComptabilisation.frm:259-262 et GererCasSpecialSELARL :293-420, EcrivainComptabilisationJournees.CasSpecialSelarlAsync),
// l'équilibrage automatique et le contrôle de ventilation de TVA d'une saisie à l'écran, repris d'une
// pièce compris (frmComptaEcritures.frm cmdEquilibrer :988-1114 et m_VerifVentilTVA :3325-3430 : VentilationTvaV2, les cases « Équilibrer la
// pièce » et « Confirmer la TVA ») ; la fiche des fournisseurs (EcrivainFournisseursCompta), la comptabilisation des journées et ses
// affaires bloquantes (EcrivainComptabilisationJournees), la reprise d'une pièce enregistrée -- lignes modifiées, supprimées, ajoutées, la
// pièce copiée, contrepassée, gardée en modèle (EcrivainPiecesComptables) --, les modèles (EcrivainModelesEcritures), la recherche
// (EcrivainRechercheEcritures), l'import (EcrivainImportEcritures), les lettres-chèques des fournisseurs (EcrivainLcFournisseurs), la
// correction d'erreur de FrmTraitement (EcrivainCorrectionErreur), la pré-clôture, le calcul du résultat et la clôture définitive
// (ClotureExerciceV2), le pointage par fichier (PointageFichierV2) ; le calcul et la validation de la TVA (EcrivainTvaExpresso.cs).
// ============================================================

/// <summary>Une pièce comptable écrite comme PIECE.Insertion de RIG v2 (voir l'en-tête).</summary>
internal static class PiecesComptablesV2
{
    /// <summary>Une ligne d'écriture à insérer (LIGNE_ECRITURE de RIG v2).</summary>
    internal sealed record Ligne(string Compte, decimal Debit, decimal Credit, string Libelle, string? Reference, DateTime DateComptable, bool Modifiable)
    {
        public int? FournisseurLc { get; init; }

        /// <summary>Le pointage et la date d'origine d'une ligne de report (FrmComptaExercice1.frm m_MouvementerCompte :1925-1972).</summary>
        public DateTime? DatePointage { get; init; }
        public string? ReferencePointage { get; init; }
        public DateTime? DateOrigine { get; init; }
    }

    /// <summary>EXPRESSO_TYPE_COMPTA (PARAMETRAGE, soc.Reglage) : « EXPRESSO » par défaut (PIECE.cls:193-200).</summary>
    internal static async Task<string> TypeComptaAsync(GesteEnCours geste, CancellationToken ct)
        => (await FacturationV2.ReglageAsync(geste, "EXPRESSO_TYPE_COMPTA", ct))?.Trim() is { Length: > 0 } t ? t : "EXPRESSO";

    /// <summary>Insère la pièce dans <paramref name="exercice"/> et <paramref name="journal"/> et rend son numéro, ou le refus de RIG v2. En
    /// comptabilité SAGE, la pièce n'est pas écrite en base : ses lignes vont au fichier d'import de SAGE (<see cref="TransfererSageAsync"/>), avec
    /// <paramref name="journalSage"/> (CODE_JOURNAL_SAGE, que seuls les transferts automatiques de COMPTABILISATION.cls renseignent), et le
    /// numéro rendu est 0 (RIG v2 rend « OK »).</summary>
    internal static async Task<(int? Piece, string? Refus)> InsererAsync(GesteEnCours geste, string exercice, string journal, IReadOnlyList<Ligne> lignes,
                                                                        CancellationToken ct, string journalSage = "")
    {
        if (lignes.Count == 0) return (null, "La pièce n'a aucune ligne.");
        var typeCompta = await TypeComptaAsync(geste, ct);
        // PIECE.cls:202 et :297-299 : la base pour « EXPRESSO » seulement ; le fichier de SAGE pour « SAGE » ; rien pour un autre type (DUAL...).
        if (typeCompta == "SAGE") return await TransfererSageAsync(geste, lignes, journalSage, ct);
        if (typeCompta != "EXPRESSO")
            return (null, $"Le type de comptabilité du greffe (EXPRESSO_TYPE_COMPTA « {typeCompta} ») n'écrit la pièce ni dans Expresso ni vers SAGE : RIG v2 ne l'enregistre nulle part. Rien n'est écrit.");
        string? compteur = null;
        DateTime? sommeil = null;
        await using (var r = await geste.LireAsync("SELECT CJOUR_CODE_COMPTEUR, CJOUR_DATE_SOMMEIL FROM v2.COMPTA_JOURNAL WHERE CJOUR_CODE_JOURNAL = @j", ct,
                         new SqlParameter("@j", journal)))
            if (await r.ReadAsync(ct))
            {
                compteur = FormeLigne.Texte(r, "CJOUR_CODE_COMPTEUR").Trim();
                sommeil = FormeLigne.DateDe(r, "CJOUR_DATE_SOMMEIL");
            }
        if (compteur is null) return (null, $"Impossible de trouver de journal avec ce code : {journal}.");
        if (sommeil is not null) return (null, $"Impossible d'insérer une ligne d'écriture sur un journal en sommeil : {journal}.");
        long? dernier = null;
        DateTime ouverture = default, cloture = default;
        await using (var r = await geste.LireAsync("""
            SELECT c.CCPTU_DERNIER_CHRONO_AFFECTE, e.CEXER_DATE_OUVERTURE, e.CEXER_DATE_CLOTURE
            FROM v2.COMPTA_COMPTEUR AS c WITH (UPDLOCK, HOLDLOCK)
            INNER JOIN v2.COMPTA_EXERCICE AS e WITH (UPDLOCK, HOLDLOCK) ON e.CEXER_CODE_EXERCICE = c.CCPTU_CODE_EXERCICE
            WHERE c.CCPTU_CODE_COMPTEUR = @compteur AND c.CCPTU_CODE_EXERCICE = @exercice
            """, ct, new SqlParameter("@compteur", compteur), new SqlParameter("@exercice", exercice)))
            if (await r.ReadAsync(ct))
            {
                dernier = r.IsDBNull(0) ? 0 : Convert.ToInt64(r.GetValue(0), CultureInfo.InvariantCulture);
                ouverture = r.GetDateTime(1);
                cloture = r.IsDBNull(2) ? DateTime.MaxValue : r.GetDateTime(2);
            }
        if (dernier is null) return (null, $"Impossible de trouver un bon compteur pour le compteur {compteur} de l'exercice {exercice}.");
        var piece = (int)(dernier.Value + 1);
        foreach (var l in lignes)
            // DateDiff("d", DATE_COMPTABLE, ouverture) > 0 ou DateDiff("d", DATE_COMPTABLE, clôture) < 0 (PIECE.cls:267) : au jour près.
            if (l.DateComptable.Date < ouverture.Date || l.DateComptable.Date > cloture.Date)
                return (null, $"La pièce a une date comptable ({l.DateComptable:yyyy-MM-dd}) en dehors de l'exercice {exercice}");
        var utilisateur = await DemandeClotureeV2.UtilisateurV2Async(geste, ct);
        foreach (var l in lignes)
            await geste.InsererAsync("v2.COMPTA_LIGNE_ECRITURE", "CLECR_ID_LIGNE_ECRITURE", new Dictionary<string, object?>
            {
                ["CLECR_NUMERO_COMPTE"] = l.Compte, ["CLECR_CODE_JOURNAL"] = journal, ["CLECR_CODE_EXERCICE"] = exercice, ["CLECR_NUMERO_PIECE"] = piece,
                ["CLECR_LIBELLE"] = l.Libelle.Length > 255 ? l.Libelle[..255] : l.Libelle, ["CLECR_DEBIT"] = decimal.Round(l.Debit, 2),
                ["CLECR_CREDIT"] = decimal.Round(l.Credit, 2), ["CLECR_MODIFIABLE"] = l.Modifiable,
                ["CLECR_REFERENCE"] = string.IsNullOrEmpty(l.Reference) ? null : l.Reference, ["CLECR_DATE_COMPTABLE"] = l.DateComptable,
                ["CLECR_DATE_CREATION"] = geste.Maintenant, ["CLECR_DATE_DERNIERE_MODIFICATION"] = geste.Maintenant, ["CLECR_DATE_POINTAGE"] = l.DatePointage,
                ["CLECR_REFERENCE_POINTAGE"] = l.ReferencePointage, ["CLECR_ID_UTILISATEUR"] = utilisateur, ["CLECR_ID_CFOUR_LC"] = l.FournisseurLc is > 0 ? l.FournisseurLc : null,
                ["CLECR_DATE_EDITION_LC"] = null, ["CLECR_DATE_ORIGINE"] = l.DateOrigine,
            }, ct);
        await geste.EcrireAsync("UPDATE v2.COMPTA_COMPTEUR SET CCPTU_DERNIER_CHRONO_AFFECTE = @piece WHERE CCPTU_CODE_COMPTEUR = @compteur AND CCPTU_CODE_EXERCICE = @exercice",
            ct, new SqlParameter("@piece", piece), new SqlParameter("@compteur", compteur), new SqlParameter("@exercice", exercice));
        return (piece, null);
    }

    /// <summary>
    /// TransfertSage (PIECE.cls:311-353) et EcritCSV (:356-368) : une ligne par écriture, ajoutée au fichier « Ecritures.csv » du dossier
    /// SAGE_IMPORT_PATH (PARAMETRAGE) que SAGE importe -- « compte;journal SAGE;libellé;débit;crédit;référence;jj/mm/aaaa », les montants
    /// écrits comme VB6 écrit un Double en français (« 12,5 », « 0 »). RIG v2 tait l'erreur (ErrHandler : la pièce n'est pas enregistrée) ; la V3
    /// la dit. Comme dans RIG v2, le fichier ne suit pas la transaction : il est écrit en dernier, après les contrôles (« Vérifier » ne l'écrit pas).
    /// </summary>
    internal static async Task<(int? Piece, string? Refus)> TransfererSageAsync(GesteEnCours geste, IReadOnlyList<Ligne> lignes, string journalSage,
                                                                               CancellationToken ct)
    {
        var chemin = (await FacturationV2.ReglageAsync(geste, "SAGE_IMPORT_PATH", ct))?.Trim() ?? "";
        if (chemin.Length == 0) return (null, "Le chemin d'import SAGE n'est pas paramétré (SAGE_IMPORT_PATH). Rien n'est écrit.");
        if (!Directory.Exists(chemin)) return (null, $"Le chemin d'import SAGE paramètré est introuvable : {chemin}. Rien n'est écrit.");
        if (geste.Demande.Verifier) throw new ControlesPasses();
        var fr = CultureInfo.GetCultureInfo("fr-FR");
        var texte = new System.Text.StringBuilder();
        foreach (var l in lignes)
            texte.Append(l.Compte).Append(';').Append(journalSage).Append(';').Append(l.Libelle).Append(';')
                 .Append(((double)l.Debit).ToString(fr)).Append(';').Append(((double)l.Credit).ToString(fr)).Append(';')
                 .Append(l.Reference ?? "").Append(';').Append(l.DateComptable.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)).Append("\r\n");
        await File.AppendAllTextAsync(Path.Combine(chemin, "Ecritures.csv"), texte.ToString(), System.Text.Encoding.Latin1, ct);
        return (0, null);
    }

    /// <summary>Le montant d'une saisie : « 12,50 », « 12.50 », « 1 234,50 » ; null si vide, faux si illisible.</summary>
    internal static (decimal? Montant, bool Lisible) Montant(string? saisi)
    {
        var t = (saisi ?? "").Trim();
        if (t.Length == 0) return (null, true);
        return CriteresConsultation.Montant(t) is { } m ? (m, true) : (null, false);
    }
}

/// <summary>« Plan comptable » (PROC_CPTPLAN) : ajouter, modifier, supprimer, mettre en sommeil, réveiller un compte, imprimer le plan.</summary>
internal sealed class EcrivainPlanComptable : IEcrivainEcran
{
    public string Procedure => "PROC_CPTPLAN";
    public string Ecran => "Plan comptable";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Ajouter, TypeGeste.Modifier, TypeGeste.Supprimer, TypeGeste.Agir];

    internal const string Sommeil = "Mettre en sommeil", Reveiller = "Réveiller", Imprimer = "Imprimer le plan comptable";

    /// <summary>Les comptes que GREFFE_PARAMETRE utilise (mnuSupprCompte_Click :631-635) : ni supprimés ni mis en sommeil.</summary>
    private static readonly string[] ComptesParametres =
    [
        "GRPAR_COMPTA_EMOL_HT_196", "GRPAR_COMPTA_EMOL_HT_206", "GRPAR_COMPTA_EMOL_HT_186", "GRPAR_COMPTA_TVA_196", "GRPAR_COMPTA_TVA_206",
        "GRPAR_COMPTA_TVA_186", "GRPAR_COMPTA_DEB_BODACC", "GRPAR_COMPTA_DEB_INPI", "GRPAR_COMPTA_DEB_AUTRE_EXO", "GRPAR_COMPTA_COMPTE_BANQUE_PAIEMENT_TVA",
    ];

    private static string? Colonne(GesteEnCours geste, string libelle) => DemandeClotureeV2.Saisi(geste, libelle);

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct) => geste.Demande.Type switch
    {
        TypeGeste.Ajouter => await EnregistrerAsync(geste, null, ct),
        TypeGeste.Modifier when geste.Demande.Ids.Length == 1 => await EnregistrerAsync(geste, geste.Demande.Ids[0], ct),
        TypeGeste.Supprimer when geste.Demande.Ids.Length == 1 => await SupprimerAsync(geste, geste.Demande.Ids[0], ct),
        TypeGeste.Agir when geste.Demande.Nom == Imprimer => await ImprimerAsync(geste, ct),
        TypeGeste.Agir when geste.Demande.Ids.Length >= 1 && geste.Demande.Nom is Sommeil or Reveiller => await SommeilAsync(geste, geste.Demande.Nom == Sommeil, ct),
        _ => IssueGeste.Refuser("Choisissez un compte du plan comptable."),
    };

    private sealed record CompteLu(string Numero, string Libelle, string Nature, string Sens, bool Centralisable, bool Pointable, int? IdTva, DateTime? Sommeil,
        string? Notes, bool Report, bool Prive);

    private static async Task<CompteLu?> LireAsync(GesteEnCours geste, string numero, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT CCPTE_NUMERO_COMPTE, CCPTE_LIBELLE, CCPTE_NATURE, CCPTE_SENS_SAISIE, CCPTE_CENTRALISABLE, CCPTE_POINTABLE, CCPTE_ID_TVA, CCPTE_DATE_SOMMEIL,
                   CCPTE_BLOC_NOTES, CCPTE_REPORT_AUTO, CCPTE_PRIVE
            FROM v2.COMPTA_COMPTE WITH (UPDLOCK) WHERE CCPTE_NUMERO_COMPTE = @n
            """, ct, new SqlParameter("@n", numero));
        if (!await r.ReadAsync(ct)) return null;
        return new CompteLu(FormeLigne.Texte(r, "CCPTE_NUMERO_COMPTE").Trim(), FormeLigne.Texte(r, "CCPTE_LIBELLE"), FormeLigne.Texte(r, "CCPTE_NATURE").Trim(),
            FormeLigne.Texte(r, "CCPTE_SENS_SAISIE").Trim(), CriteresConsultation.Vrai(r, "CCPTE_CENTRALISABLE"), CriteresConsultation.Vrai(r, "CCPTE_POINTABLE"),
            CriteresConsultation.EntierDe(r, "CCPTE_ID_TVA"), FormeLigne.DateDe(r, "CCPTE_DATE_SOMMEIL"), FormeLigne.Texte(r, "CCPTE_BLOC_NOTES") is { Length: > 0 } n ? n : null,
            CriteresConsultation.Vrai(r, "CCPTE_REPORT_AUTO"), CriteresConsultation.Vrai(r, "CCPTE_PRIVE"));
    }

    /// <summary>La nature que RIG v2 propose pour un numéro (cboNature_GotFocus :79-124).</summary>
    internal static string NatureProposee(string numero) => numero switch
    {
        _ when numero.StartsWith('6') => "CHA", _ when numero.StartsWith('7') => "PRO", _ when numero.StartsWith("53", StringComparison.Ordinal) => "CAI",
        _ when numero.StartsWith("512", StringComparison.Ordinal) || numero.StartsWith("514", StringComparison.Ordinal) => "BAN", _ => "DIV",
    };

    private async Task<IssueGeste> EnregistrerAsync(GesteEnCours geste, string? id, CancellationToken ct)
    {
        var nouveau = id is null;
        var avant = nouveau ? null : await LireAsync(geste, id!, ct);
        if (!nouveau && avant is null) return IssueGeste.Refuser($"Le compte {id} est introuvable en base.");
        var erreurs = new List<ChampEnErreur>();
        // Le numéro (txtNumero_Validate :784-870) : complété de zéros à 8 caractères ; il ne change pas en modification.
        var numero = nouveau ? (Colonne(geste, LecteurPlanComptable.ColNumero) ?? "").Replace(" ", "", StringComparison.Ordinal) : avant!.Numero;
        if (numero.Length is > 0 and < 8) numero = numero.PadRight(8, '0');
        if (nouveau)
        {
            if (numero.Length == 0) erreurs.Add(new ChampEnErreur(LecteurPlanComptable.ColNumero, "Le numéro de compte saisie est invalide"));
            else if (numero.Length != 8 || !numero.All(char.IsAsciiDigit))
                erreurs.Add(new ChampEnErreur(LecteurPlanComptable.ColNumero, "Le numéro de compte saisie est invalide (il doit faire 8 caractères)"));
            else if (numero.StartsWith("4456", StringComparison.Ordinal) || numero.StartsWith("4457", StringComparison.Ordinal) || numero.StartsWith("4455", StringComparison.Ordinal))
                erreurs.Add(new ChampEnErreur(LecteurPlanComptable.ColNumero, "Les comptes de TVA de racine 445, sont à créer avec l'outil de gestion des comptes de TVA"));
            else if (await LireAsync(geste, numero, ct) is not null)
                erreurs.Add(new ChampEnErreur(LecteurPlanComptable.ColNumero, "Le numéro de compte saisie existe déjà."));
        }
        var libelle = Colonne(geste, LecteurPlanComptable.ColLibelle) ?? avant?.Libelle ?? "";
        if (libelle.Trim().Length == 0) erreurs.Add(new ChampEnErreur(LecteurPlanComptable.ColLibelle, "Le libellé du compte est une zone obligatoire"));
        else if (libelle.Length > 70) erreurs.Add(new ChampEnErreur(LecteurPlanComptable.ColLibelle, "Le libellé du compte ne peut dépasser 70 caractères."));
        // La nature : saisie, sinon celle du compte, sinon celle que RIG v2 propose ; un 512 est toujours Banque (:230).
        var natureSaisie = Colonne(geste, LecteurPlanComptable.ColNature);
        string nature;
        if (natureSaisie is { Length: > 0 })
        {
            var trouvee = ComptaGenerale.NaturesCompte.FirstOrDefault(n => n.Libelle.Equals(natureSaisie, StringComparison.OrdinalIgnoreCase) || n.Code == natureSaisie);
            if (trouvee.Code is null)
            {
                erreurs.Add(new ChampEnErreur(LecteurPlanComptable.ColNature, "La nature est Divers, Charge, Produit, Banque ou Caisse."));
                nature = "DIV";
            }
            else nature = trouvee.Code;
        }
        else nature = avant?.Nature is { Length: > 0 } n0 ? n0 : NatureProposee(numero);
        if (numero.StartsWith("512", StringComparison.Ordinal)) nature = "BAN";
        // Le sens (m_RemplirSensSuivantNature :125-136) : saisi, sinon par la nature.
        var sensSaisi = Colonne(geste, LecteurPlanComptable.ColSens);
        var sens = sensSaisi is { Length: > 0 } ? sensSaisi.Trim().ToLowerInvariant() switch { "débit" or "debit" or "d" => "D", "crédit" or "credit" or "c" => "C", "mixte" or "m" => "M", _ => "?" }
                 : (natureSaisie is null && avant is not null ? avant.Sens : nature switch { "BAN" or "CAI" or "CHA" => "D", "PRO" => "C", _ => "M" });
        if (sens == "?") erreurs.Add(new ChampEnErreur(LecteurPlanComptable.ColSens, "Le sens de saisie est Débit, Crédit ou Mixte."));
        bool Case(string col, bool defaut) => Colonne(geste, col) is { } v ? CriteresConsultation.OuiNon(v) == true : defaut;
        var centralisable = Case(LecteurPlanComptable.ColCentralisable, avant?.Centralisable ?? false);
        // Pointable : seule une banque ou une caisse (m_GestionNature :57-78 : la case est grisée et décochée pour les autres, cochée d'office).
        var pointable = nature is "BAN" or "CAI" && Case(LecteurPlanComptable.ColPointable, avant is null || natureSaisie is not null ? true : avant.Pointable);
        // Le report à nouveau (:850-862) : jamais en classe 6 ou 7 ni pour un compte pointable ; coché d'office en classes 1 à 4 à la création.
        var report = !(numero.StartsWith('6') || numero.StartsWith('7') || pointable)
                     && Case(LecteurPlanComptable.ColReport, avant?.Report ?? (nouveau && numero.Length > 0 && numero[0] is >= '1' and <= '4'));
        var prive = Case(LecteurPlanComptable.ColPrive, avant?.Prive ?? false);
        var actif = Case(LecteurPlanComptable.ColActif, avant is null || avant.Sommeil is null);
        var notes = Colonne(geste, LecteurPlanComptable.ColNotes) ?? avant?.Notes;
        // Le compte de TVA (m_RemplirCboTVA :421-450) : pour un compte de classe 2 ou 6 (racine 4456) ou 7 (racine 44571), un taux de ARTICLE_TVA.
        int? idTva = avant?.IdTva;
        if (Colonne(geste, LecteurPlanComptable.ColTva) is { } tvaSaisie)
        {
            idTva = null;
            if (tvaSaisie.Length > 0)
            {
                var racine = numero.StartsWith('6') || numero.StartsWith('2') ? "4456" : numero.StartsWith('7') ? "44571" : null;
                if (racine is null) erreurs.Add(new ChampEnErreur(LecteurPlanComptable.ColTva, "Seul un compte de classe 2, 6 ou 7 porte un compte de TVA."));
                else
                {
                    await using var r = await geste.LireAsync("SELECT TOP (1) ARTTV_ID_ARTTV FROM v2.ARTICLE_TVA WHERE ARTTV_COMPTE = @c AND ARTTV_COMPTE LIKE @racine ORDER BY ARTTV_ID_ARTTV", ct,
                        new SqlParameter("@c", tvaSaisie), new SqlParameter("@racine", racine + "%"));
                    if (await r.ReadAsync(ct)) idTva = Convert.ToInt32(r.GetValue(0), CultureInfo.InvariantCulture);
                    else erreurs.Add(new ChampEnErreur(LecteurPlanComptable.ColTva, $"Aucun taux de TVA n'a le compte {tvaSaisie} (racine {racine}) : choisissez-en un de « Taux de TVA »."));
                }
            }
        }
        if (erreurs.Count > 0) return IssueGeste.Refuser(string.Join(" ; ", erreurs.Select(e => e.Message)), erreurs);

        var utilisateur = await DemandeClotureeV2.UtilisateurV2Async(geste, ct);
        if (nouveau)
        {
            await geste.EcrireAsync("""
                INSERT INTO v2.COMPTA_COMPTE (CCPTE_NUMERO_COMPTE, CCPTE_LIBELLE, CCPTE_NATURE, CCPTE_CENTRALISABLE, CCPTE_POINTABLE, CCPTE_SENS_SAISIE, CCPTE_ID_TVA,
                    CCPTE_ID_UTILISATEUR, CCPTE_DATE_MODIF, CCPTE_BLOC_NOTES, CCPTE_REPORT_AUTO, CCPTE_PRIVE)
                VALUES (@numero, @libelle, @nature, @centralisable, @pointable, @sens, @tva, @utilisateur, @maintenant, @notes, @report, @prive)
                """, ct, new SqlParameter("@numero", numero), new SqlParameter("@libelle", libelle), new SqlParameter("@nature", nature),
                new SqlParameter("@centralisable", centralisable), new SqlParameter("@pointable", pointable), new SqlParameter("@sens", sens),
                new SqlParameter("@tva", idTva ?? 0), new SqlParameter("@utilisateur", (object?)utilisateur ?? DBNull.Value),
                new SqlParameter("@maintenant", geste.Maintenant), new SqlParameter("@notes", string.IsNullOrEmpty(notes) ? DBNull.Value : notes),
                new SqlParameter("@report", report), new SqlParameter("@prive", prive));
            var conseil = numero.StartsWith("512", StringComparison.Ordinal) || numero.StartsWith("514", StringComparison.Ordinal) || numero.StartsWith("530", StringComparison.Ordinal)
                ? " Attention, pour être cohérent, la création de ce type de compte implique la création d'un journal associé." : "";
            return IssueGeste.Ecrit($"Compte {numero} créé.{conseil}", [numero],
                new TraceGeste("reglage", $"le compte {numero}", numero, "a cree", null, new { Libelle = libelle, Nature = nature, Sens = sens, Pointable = pointable }));
        }
        await geste.EcrireAsync("""
            UPDATE v2.COMPTA_COMPTE SET CCPTE_LIBELLE = @libelle, CCPTE_NATURE = @nature, CCPTE_CENTRALISABLE = @centralisable, CCPTE_POINTABLE = @pointable,
                   CCPTE_SENS_SAISIE = @sens, CCPTE_ID_TVA = @tva, CCPTE_DATE_SOMMEIL = @sommeil, CCPTE_ID_UTILISATEUR = @utilisateur, CCPTE_DATE_MODIF = @maintenant,
                   CCPTE_BLOC_NOTES = @notes, CCPTE_REPORT_AUTO = @report, CCPTE_PRIVE = @prive
            WHERE CCPTE_NUMERO_COMPTE = @numero
            """, ct, new SqlParameter("@numero", numero), new SqlParameter("@libelle", libelle), new SqlParameter("@nature", nature),
            new SqlParameter("@centralisable", centralisable), new SqlParameter("@pointable", pointable), new SqlParameter("@sens", sens),
            new SqlParameter("@tva", idTva is > 0 ? idTva : DBNull.Value), new SqlParameter("@sommeil", actif ? DBNull.Value : geste.Maintenant),
            new SqlParameter("@utilisateur", (object?)utilisateur ?? DBNull.Value), new SqlParameter("@maintenant", geste.Maintenant),
            new SqlParameter("@notes", string.IsNullOrEmpty(notes) ? DBNull.Value : notes), new SqlParameter("@report", report), new SqlParameter("@prive", prive));
        return IssueGeste.Ecrit($"Compte {numero} modifié.", [numero],
            new TraceGeste("reglage", $"le compte {numero}", numero, "a modifie", new { avant!.Libelle, avant.Nature, avant.Sens, Actif = avant.Sommeil is null },
                new { Libelle = libelle, Nature = nature, Sens = sens, Actif = actif }));
    }

    private static async Task<string?> UtiliseParLesParametresAsync(GesteEnCours geste, string numero, CancellationToken ct)
    {
        foreach (var colonne in ComptesParametres)
            if (Convert.ToString(await DemandeClotureeV2.ParametreGreffeAsync(geste, colonne, ct), CultureInfo.InvariantCulture)?.Trim() == numero) return colonne;
        return null;
    }

    private async Task<IssueGeste> SupprimerAsync(GesteEnCours geste, string numero, CancellationToken ct)
    {
        if (await LireAsync(geste, numero, ct) is not { } compte) return IssueGeste.Refuser($"Le compte {numero} est introuvable en base.");
        if (numero.StartsWith("4456", StringComparison.Ordinal) || numero.StartsWith("4457", StringComparison.Ordinal))
            return IssueGeste.Refuser("Vous ne pouvez pas supprimer un compte de TVA par cet outil");
        if (numero is "44551000" or "44571000")
            return IssueGeste.Refuser("Ce compte n'est pas supprimable. Il s'agit d'un compte indispensable au fonctionnement de l'outil de TVA.");
        if (await UtiliseParLesParametresAsync(geste, numero, ct) is not null) return IssueGeste.Refuser("Le compte sélectionné est utilisé dans les paramètres globaux.");
        await using (var r = await geste.LireAsync("SELECT COUNT(*) FROM v2.COMPTA_LIGNE_ECRITURE WHERE CLECR_NUMERO_COMPTE = @n", ct, new SqlParameter("@n", numero)))
            if (await r.ReadAsync(ct) && r.GetInt32(0) > 0) return IssueGeste.Refuser("Le compte sélectionné est utilisé dans des écritures.");
        await geste.EcrireAsync("DELETE FROM v2.COMPTA_COMPTE WHERE CCPTE_NUMERO_COMPTE = @n", ct, new SqlParameter("@n", numero));
        return IssueGeste.Ecrit($"Compte {numero} supprimé.", [numero],
            new TraceGeste("reglage", $"le compte {numero}", numero, "a supprime", new { compte.Libelle, compte.Nature }, null));
    }

    private async Task<IssueGeste> SommeilAsync(GesteEnCours geste, bool sommeil, CancellationToken ct)
    {
        var erreurs = new List<ChampEnErreur>();
        var traces = new List<TraceGeste>();
        var faits = new List<string>();
        foreach (var numero in geste.Demande.Ids.Distinct(StringComparer.Ordinal))
        {
            if (await LireAsync(geste, numero, ct) is not { } compte) { erreurs.Add(IssueGeste.Ligne(numero, $"Le compte {numero} est introuvable en base.")); continue; }
            if (sommeil && numero is "44551000" or "44571000")
            { erreurs.Add(IssueGeste.Ligne(numero, "Vous ne pouvez pas mettre ce compte en sommeil. Il s'agit d'un compte indispensable au fonctionnement de l'outil de TVA.")); continue; }
            if (sommeil && await UtiliseParLesParametresAsync(geste, numero, ct) is not null)
            { erreurs.Add(IssueGeste.Ligne(numero, "Le compte sélectionné est utilisé dans les paramètres globaux.")); continue; }
            await geste.EcrireAsync("UPDATE v2.COMPTA_COMPTE SET CCPTE_DATE_SOMMEIL = @sommeil WHERE CCPTE_NUMERO_COMPTE = @n", ct,
                new SqlParameter("@sommeil", sommeil ? geste.Maintenant : DBNull.Value), new SqlParameter("@n", numero));
            traces.Add(new TraceGeste("reglage", $"le compte {numero}", numero, "a modifie", new { Actif = compte.Sommeil is null }, new { Actif = !sommeil }));
            faits.Add(numero);
        }
        if (faits.Count == 0) return IssueGeste.Refuser(erreurs.Count == 1 ? erreurs[0].Message : "Aucun compte coché ne peut être traité.", erreurs);
        return new IssueGeste.Fait($"{(faits.Count == 1 ? $"Compte {faits[0]}" : $"{faits.Count} comptes")} {(sommeil ? "mis en sommeil" : "réveillé" + (faits.Count > 1 ? "s" : ""))}.",
            [.. traces], [.. faits]) { Erreurs = [.. erreurs] };
    }

    /// <summary>L'édition du plan (m_LancerCrystal :848-890, m_PreparerRecordset :802-846).</summary>
    private static async Task<IssueGeste> ImprimerAsync(GesteEnCours geste, CancellationToken ct)
    {
        int n;
        await using (var r = await geste.LireAsync("SELECT COUNT(*) FROM v2.COMPTA_COMPTE", ct))
            n = await r.ReadAsync(ct) ? r.GetInt32(0) : 0;
        if (n == 0) return IssueGeste.Refuser(EditionsEtatsV2.AucunElement);
        const string titre = "PLAN COMPTABLE - COMPTES TOUS STATUTS";
        var requete = "SELECT CCPTE_NUMERO_COMPTE, CCPTE_LIBELLE, CCPTE_NATURE, CCPTE_SENS_SAISIE, CCPTE_CENTRALISABLE, CCPTE_POINTABLE, CCPTE_DATE_MODIF, " +
                      "CCPTE_DATE_SOMMEIL, CCPTE_BLOC_NOTES, CCPTE_ID_UTILISATEUR FROM COMPTA_COMPTE ORDER BY CCPTE_NUMERO_COMPTE";
        var (id, edition) = await EncaissementsExpresso.PoserEditionAsync(geste, new EditionsEtatsV2.Etat("CPTPLAN", titre, "Expresso_PlanComptable.rpt", requete, n, 0m), "", ct);
        return new IssueGeste.Fait($"Le plan comptable ({n} comptes) est dans la file des éditions.",
            [new TraceGeste("demande", "le plan comptable", id.ToString(CultureInfo.InvariantCulture), "a cree", null, new { Titre = titre, Comptes = n })], [])
            { Editions = [edition] };
    }
}

/// <summary>« Journaux comptables » (PROC_COMPTA_JOURNAUX) : ajouter, modifier, supprimer, mettre en sommeil, réveiller un journal.</summary>
internal sealed class EcrivainJournauxComptables : IEcrivainEcran
{
    public string Procedure => "PROC_COMPTA_JOURNAUX";
    public string Ecran => "Journaux comptables";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Ajouter, TypeGeste.Modifier, TypeGeste.Supprimer, TypeGeste.Agir];

    internal const string Sommeil = "Mettre en sommeil", Reveiller = "Réveiller";

    private static string? Colonne(GesteEnCours geste, string libelle) => DemandeClotureeV2.Saisi(geste, libelle);

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct) => geste.Demande.Type switch
    {
        TypeGeste.Ajouter => await EnregistrerAsync(geste, null, ct),
        TypeGeste.Modifier when geste.Demande.Ids.Length == 1 => await EnregistrerAsync(geste, geste.Demande.Ids[0], ct),
        TypeGeste.Supprimer when geste.Demande.Ids.Length == 1 => await SupprimerAsync(geste, geste.Demande.Ids[0], ct),
        TypeGeste.Agir when geste.Demande.Ids.Length >= 1 && geste.Demande.Nom is Sommeil or Reveiller => await SommeilAsync(geste, geste.Demande.Nom == Sommeil, ct),
        _ => IssueGeste.Refuser("Choisissez un journal."),
    };

    private sealed record JournalLu(string Code, string Libelle, string Nature, string? Contrepartie, string Compteur, string? Favoris, string? Interdits, DateTime? Sommeil);

    private static async Task<JournalLu?> LireAsync(GesteEnCours geste, string code, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT CJOUR_CODE_JOURNAL, CJOUR_LIBELLE, CJOUR_NATURE, CJOUR_COMPTE_CONTREPARTIE, CJOUR_CODE_COMPTEUR, CJOUR_LISTE_COMPTES_FAVORIS,
                   CJOUR_LISTE_COMPTES_INTERDITS, CJOUR_DATE_SOMMEIL
            FROM v2.COMPTA_JOURNAL WITH (UPDLOCK) WHERE CJOUR_CODE_JOURNAL = @c
            """, ct, new SqlParameter("@c", code));
        if (!await r.ReadAsync(ct)) return null;
        string? T(string c) => FormeLigne.Texte(r, c).Trim() is { Length: > 0 } t ? t : null;
        return new JournalLu(FormeLigne.Texte(r, "CJOUR_CODE_JOURNAL").Trim(), FormeLigne.Texte(r, "CJOUR_LIBELLE"), FormeLigne.Texte(r, "CJOUR_NATURE").Trim(),
            T("CJOUR_COMPTE_CONTREPARTIE"), FormeLigne.Texte(r, "CJOUR_CODE_COMPTEUR").Trim(), T("CJOUR_LISTE_COMPTES_FAVORIS"), T("CJOUR_LISTE_COMPTES_INTERDITS"),
            FormeLigne.DateDe(r, "CJOUR_DATE_SOMMEIL"));
    }

    private static string[] Comptes(string? liste) => [.. (liste ?? "").Split([';', ',', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];

    private async Task<IssueGeste> EnregistrerAsync(GesteEnCours geste, string? id, CancellationToken ct)
    {
        var nouveau = id is null;
        var avant = nouveau ? null : await LireAsync(geste, id!, ct);
        if (!nouveau && avant is null) return IssueGeste.Refuser($"Le journal {id} est introuvable en base.");
        var erreurs = new List<ChampEnErreur>();
        var code = nouveau ? (Colonne(geste, LecteurJournauxComptables.ColCode) ?? "").Trim().ToUpperInvariant() : avant!.Code;
        if (code.Length == 0) erreurs.Add(new ChampEnErreur(LecteurJournauxComptables.ColCode, "La saisie d'un code journal est obligatoire."));
        else if (code.Length > 8) erreurs.Add(new ChampEnErreur(LecteurJournauxComptables.ColCode, "Le code journal compte 8 caractères au plus."));
        else if (nouveau && await LireAsync(geste, code, ct) is not null)
            erreurs.Add(new ChampEnErreur(LecteurJournauxComptables.ColCode, "Le code journal saisie existe déjà dans la base."));
        var libelle = Colonne(geste, LecteurJournauxComptables.ColLibelle) ?? avant?.Libelle ?? "";
        if (libelle.Trim().Length == 0) erreurs.Add(new ChampEnErreur(LecteurJournauxComptables.ColLibelle, "La saisie d'un libellé journal est obligatoire."));
        var natureSaisie = Colonne(geste, LecteurJournauxComptables.ColNature);
        string? nature = avant?.Nature;
        if (natureSaisie is not null)
            nature = ComptaGenerale.NaturesJournal.FirstOrDefault(n => n.Libelle.Equals(natureSaisie, StringComparison.OrdinalIgnoreCase) || n.Code == natureSaisie).Code;
        if (nature is null) erreurs.Add(new ChampEnErreur(LecteurJournauxComptables.ColNature, "Le choix d'une nature de journal est obligatoire."));
        // La contrepartie : obligatoire en trésorerie, sans objet ailleurs (cboNature_Click :63-126 la grise) ; un compte du plan, d'un seul journal.
        var contrepartie = nature == "TRE" ? (Colonne(geste, LecteurJournauxComptables.ColContrepartie) is { } cs ? ComptaGenerale.CodeSaisi(cs) : avant?.Contrepartie ?? "") : "";
        if (nature == "TRE")
        {
            if (contrepartie.Length == 0)
                erreurs.Add(new ChampEnErreur(LecteurJournauxComptables.ColContrepartie, "La sélection d'un compte de contrepartie est obligatoire pour un journal de trésorerie."));
            else
            {
                await using (var r = await geste.LireAsync("SELECT COUNT(*) FROM v2.COMPTA_COMPTE WHERE CCPTE_NUMERO_COMPTE = @c", ct, new SqlParameter("@c", contrepartie)))
                    if (!await r.ReadAsync(ct) || r.GetInt32(0) == 0)
                        erreurs.Add(new ChampEnErreur(LecteurJournauxComptables.ColContrepartie, $"Le compte {contrepartie} n'est pas dans le plan comptable."));
                await using (var r = await geste.LireAsync("SELECT TOP (1) CJOUR_CODE_JOURNAL FROM v2.COMPTA_JOURNAL WHERE CJOUR_COMPTE_CONTREPARTIE = @c AND CJOUR_CODE_JOURNAL <> @j", ct,
                                 new SqlParameter("@c", contrepartie + " "), new SqlParameter("@j", code)))
                    if (await r.ReadAsync(ct))
                        erreurs.Add(new ChampEnErreur(LecteurJournauxComptables.ColContrepartie,
                            $"Le compte de contrepartie choisi est déjà associé au journal : {FormeLigne.Texte(r, "CJOUR_CODE_JOURNAL").Trim()}"));
            }
        }
        // Le compteur : imposé par la nature (TRE GENERAL, ANO A NOUVEAUX, OUV OUVERTURE, CLO CLOTURE) ; une OD choisit le sien (GENERAL par défaut).
        var compteurImpose = ComptaGenerale.NaturesJournal.FirstOrDefault(n => n.Code == nature).Compteur;
        var compteur = compteurImpose ?? (Colonne(geste, LecteurJournauxComptables.ColCompteur) is { Length: > 0 } cp ? cp.Trim().ToUpperInvariant() : avant?.Compteur ?? "GENERAL");
        if (compteurImpose is null)
            await using (var r = await geste.LireAsync("SELECT COUNT(*) FROM v2.COMPTA_COMPTEUR WHERE CCPTU_CODE_COMPTEUR = @c", ct, new SqlParameter("@c", compteur)))
                if (!await r.ReadAsync(ct) || r.GetInt32(0) == 0)
                    erreurs.Add(new ChampEnErreur(LecteurJournauxComptables.ColCompteur, $"Le compteur {compteur} n'existe pour aucun exercice."));
        // Favoris et interdits exclusifs (lvwFavoris_ItemCheck :580-622, lvwInterdits_ItemCheck :624-667), et jamais la contrepartie.
        var favoris = Colonne(geste, LecteurJournauxComptables.ColFavoris) is { } f ? Comptes(f) : Comptes(avant?.Favoris);
        var interdits = Colonne(geste, LecteurJournauxComptables.ColInterdits) is { } i ? Comptes(i) : Comptes(avant?.Interdits);
        if (favoris.FirstOrDefault(interdits.Contains) is { } doublon)
            erreurs.Add(new ChampEnErreur(LecteurJournauxComptables.ColFavoris, $"Le compte coché est déclaré comme une compte interdit pour le journal. ({doublon})"));
        else if (contrepartie.Length > 0 && favoris.Contains(contrepartie))
            erreurs.Add(new ChampEnErreur(LecteurJournauxComptables.ColFavoris, "Le compte coché est déjà déclaré comme compte de contrepartie pour le journal."));
        if (contrepartie.Length > 0 && interdits.Contains(contrepartie))
            erreurs.Add(new ChampEnErreur(LecteurJournauxComptables.ColInterdits, "Le compte coché est déclaré comme compte de contrepartie pour le journal."));
        var actif = Colonne(geste, LecteurJournauxComptables.ColActif) is { } a ? CriteresConsultation.OuiNon(a) == true : avant is null || avant.Sommeil is null;
        if (erreurs.Count > 0) return IssueGeste.Refuser(string.Join(" ; ", erreurs.Select(e => e.Message)), erreurs);

        object Nul(string s) => s.Length == 0 ? DBNull.Value : s;
        // Left(cboContrepartie.Text, InStr(texte, " / ")) : le numéro suivi de l'espace (RIG_DEV « 51200000 ») ; sans contrepartie, NULL.
        var contrepartieV2 = contrepartie.Length == 0 ? (object)DBNull.Value : contrepartie + " ";
        if (nouveau)
        {
            var utilisateur = await DemandeClotureeV2.UtilisateurV2Async(geste, ct);
            await geste.EcrireAsync("""
                INSERT INTO v2.COMPTA_JOURNAL (CJOUR_CODE_JOURNAL, CJOUR_LIBELLE, CJOUR_NATURE, CJOUR_COMPTE_CONTREPARTIE, CJOUR_CODE_COMPTEUR, CJOUR_DATE_CREATION,
                    CJOUR_ID_UTILISATEUR, CJOUR_LISTE_COMPTES_FAVORIS, CJOUR_LISTE_COMPTES_INTERDITS)
                VALUES (@code, @libelle, @nature, @contrepartie, @compteur, @maintenant, @utilisateur, @favoris, @interdits)
                """, ct, new SqlParameter("@code", code), new SqlParameter("@libelle", libelle), new SqlParameter("@nature", nature),
                new SqlParameter("@contrepartie", contrepartieV2), new SqlParameter("@compteur", compteur), new SqlParameter("@maintenant", geste.Maintenant),
                new SqlParameter("@utilisateur", (object?)utilisateur ?? DBNull.Value), new SqlParameter("@favoris", Nul(string.Join(";", favoris))),
                new SqlParameter("@interdits", Nul(string.Join(";", interdits))));
            return IssueGeste.Ecrit($"Journal {code} créé.", [code],
                new TraceGeste("reglage", $"le journal {code}", code, "a cree", null, new { Libelle = libelle, Nature = nature, Contrepartie = contrepartie, Compteur = compteur }));
        }
        await geste.EcrireAsync("""
            UPDATE v2.COMPTA_JOURNAL SET CJOUR_LIBELLE = @libelle, CJOUR_NATURE = @nature, CJOUR_COMPTE_CONTREPARTIE = @contrepartie, CJOUR_CODE_COMPTEUR = @compteur,
                   CJOUR_DATE_SOMMEIL = @sommeil, CJOUR_LISTE_COMPTES_FAVORIS = @favoris, CJOUR_LISTE_COMPTES_INTERDITS = @interdits
            WHERE CJOUR_CODE_JOURNAL = @code
            """, ct, new SqlParameter("@code", code), new SqlParameter("@libelle", libelle), new SqlParameter("@nature", nature),
            new SqlParameter("@contrepartie", contrepartieV2), new SqlParameter("@compteur", compteur), new SqlParameter("@sommeil", actif ? DBNull.Value : geste.Maintenant),
            new SqlParameter("@favoris", Nul(string.Join(";", favoris))), new SqlParameter("@interdits", Nul(string.Join(";", interdits))));
        return IssueGeste.Ecrit($"Journal {code} modifié.", [code],
            new TraceGeste("reglage", $"le journal {code}", code, "a modifie", new { avant!.Libelle, avant.Nature, avant.Contrepartie, Actif = avant.Sommeil is null },
                new { Libelle = libelle, Nature = nature, Contrepartie = contrepartie, Actif = actif }));
    }

    private async Task<IssueGeste> SupprimerAsync(GesteEnCours geste, string code, CancellationToken ct)
    {
        if (await LireAsync(geste, code, ct) is not { } journal) return IssueGeste.Refuser($"Le journal {code} est introuvable en base.");
        await using (var r = await geste.LireAsync("SELECT COUNT(*) FROM v2.COMPTA_LIGNE_ECRITURE WHERE CLECR_CODE_JOURNAL = @c", ct, new SqlParameter("@c", code)))
            if (await r.ReadAsync(ct) && r.GetInt32(0) > 0) return IssueGeste.Refuser("Le journal sélectionné comporte des écritures.");
        await geste.EcrireAsync("DELETE FROM v2.COMPTA_JOURNAL WHERE CJOUR_CODE_JOURNAL = @c", ct, new SqlParameter("@c", code));
        return IssueGeste.Ecrit($"Journal {code} supprimé.", [code],
            new TraceGeste("reglage", $"le journal {code}", code, "a supprime", new { journal.Libelle, journal.Nature }, null));
    }

    private async Task<IssueGeste> SommeilAsync(GesteEnCours geste, bool sommeil, CancellationToken ct)
    {
        var erreurs = new List<ChampEnErreur>();
        var traces = new List<TraceGeste>();
        var faits = new List<string>();
        foreach (var code in geste.Demande.Ids.Distinct(StringComparer.Ordinal))
        {
            if (await LireAsync(geste, code, ct) is not { } journal) { erreurs.Add(IssueGeste.Ligne(code, $"Le journal {code} est introuvable en base.")); continue; }
            await geste.EcrireAsync("UPDATE v2.COMPTA_JOURNAL SET CJOUR_DATE_SOMMEIL = @sommeil WHERE CJOUR_CODE_JOURNAL = @c", ct,
                new SqlParameter("@sommeil", sommeil ? geste.Maintenant : DBNull.Value), new SqlParameter("@c", code));
            traces.Add(new TraceGeste("reglage", $"le journal {code}", code, "a modifie", new { Actif = journal.Sommeil is null }, new { Actif = !sommeil }));
            faits.Add(code);
        }
        if (faits.Count == 0) return IssueGeste.Refuser(erreurs.Count == 1 ? erreurs[0].Message : "Aucun journal coché ne peut être traité.", erreurs);
        return new IssueGeste.Fait($"{(faits.Count == 1 ? $"Journal {faits[0]}" : $"{faits.Count} journaux")} {(sommeil ? "mis en sommeil" : "réveillé" + (faits.Count > 1 ? "s" : ""))}.",
            [.. traces], [.. faits]) { Erreurs = [.. erreurs] };
    }
}

/// <summary>« Exercices comptables » (PROC_COMPTA_EXERCICE) : créer un exercice et ses compteurs, le modifier.</summary>
internal sealed class EcrivainExercicesComptables : IEcrivainEcran
{
    public string Procedure => "PROC_COMPTA_EXERCICE";
    public string Ecran => "Exercices comptables";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Ajouter, TypeGeste.Modifier, TypeGeste.Agir];

    private static string? Colonne(GesteEnCours geste, string libelle) => DemandeClotureeV2.Saisi(geste, libelle);

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        // La pré-clôture, le calcul du résultat, la clôture définitive (FrmComptaExercice1.frm, ClotureExerciceV2).
        if (geste.Demande.Type == TypeGeste.Agir) return await ClotureExerciceV2.JouerAsync(geste, ct);
        var nouveau = geste.Demande.Type == TypeGeste.Ajouter;
        if (!nouveau && geste.Demande.Ids.Length != 1) return IssueGeste.Refuser("Choisissez un exercice.");
        string? code = nouveau ? (Colonne(geste, LecteurExercicesComptables.ColCode) ?? "").Trim().ToUpperInvariant() : geste.Demande.Ids[0];
        (string Libelle, DateTime Ouverture, DateTime? Cloture, string Etat)? avant = null;
        if (!nouveau)
        {
            await using var r = await geste.LireAsync("SELECT CEXER_LIBELLE, CEXER_DATE_OUVERTURE, CEXER_DATE_CLOTURE, CEXER_ETAT_COMPTABLE FROM v2.COMPTA_EXERCICE WITH (UPDLOCK) WHERE CEXER_CODE_EXERCICE = @c",
                ct, new SqlParameter("@c", code));
            if (await r.ReadAsync(ct))
                avant = (FormeLigne.Texte(r, "CEXER_LIBELLE"), r.GetDateTime(1), FormeLigne.DateDe(r, "CEXER_DATE_CLOTURE"), FormeLigne.Texte(r, "CEXER_ETAT_COMPTABLE").Trim());
            else return IssueGeste.Refuser($"L'exercice {code} est introuvable en base.");
        }
        var erreurs = new List<ChampEnErreur>();
        if (nouveau && code.Length == 0) erreurs.Add(new ChampEnErreur(LecteurExercicesComptables.ColCode, "La saisie du code exercice est obligatoire."));
        else if (nouveau && code.Length > 20) erreurs.Add(new ChampEnErreur(LecteurExercicesComptables.ColCode, "Le code exercice compte 20 caractères au plus."));
        else if (nouveau)
            await using (var r = await geste.LireAsync("SELECT COUNT(*) FROM v2.COMPTA_EXERCICE WHERE CEXER_CODE_EXERCICE = @c", ct, new SqlParameter("@c", code)))
                if (await r.ReadAsync(ct) && r.GetInt32(0) > 0)
                    erreurs.Add(new ChampEnErreur(LecteurExercicesComptables.ColCode, "Il existe déjà un exercice avec le code exercice saisie."));
        var libelle = (Colonne(geste, LecteurExercicesComptables.ColLibelle) ?? avant?.Libelle ?? "").Trim();
        if (libelle.Length == 0) erreurs.Add(new ChampEnErreur(LecteurExercicesComptables.ColLibelle, "La saisie du libellé exercice est obligatoire."));
        var ouvertureSaisie = Colonne(geste, LecteurExercicesComptables.ColOuverture);
        var clotureSaisie = Colonne(geste, LecteurExercicesComptables.ColCloture);
        var ouverture = CriteresConsultation.Date(ouvertureSaisie) ?? avant?.Ouverture.Date;
        var cloture = CriteresConsultation.Date(clotureSaisie) ?? avant?.Cloture?.Date;
        if (ouverture is null) erreurs.Add(new ChampEnErreur(LecteurExercicesComptables.ColOuverture, "La date d'ouverture de l'exercice est obligatoire."));
        if (cloture is null) erreurs.Add(new ChampEnErreur(LecteurExercicesComptables.ColCloture, "La date de clôture de l'exercice est obligatoire."));
        // VerifieDureeExercice (:259-360) : à la création, ou quand une date change.
        var datesChangent = nouveau || ouverture != avant?.Ouverture.Date || cloture != avant?.Cloture?.Date;
        if (ouverture is { } du && cloture is { } au && datesChangent && await DureeAsync(geste, code ?? "", du, au, ct) is { } refusDuree)
            erreurs.Add(new ChampEnErreur(LecteurExercicesComptables.ColCloture, refusDuree));
        if (erreurs.Count > 0) return IssueGeste.Refuser(string.Join(" ; ", erreurs.Select(e => e.Message)), erreurs);

        if (nouveau)
        {
            // Les compteurs du DERNIER exercice ouvert (par date d'ouverture), recopiés à 0 (:166-212). RIG v2 ne les trie pas (:566) ; la V3
            // les prend par code, pour que le message qui les nomme ne dépende pas de l'ordre physique de la table.
            var compteurs = new List<string>();
            await using (var r = await geste.LireAsync("""
                SELECT CCPTU_CODE_COMPTEUR FROM v2.COMPTA_COMPTEUR
                WHERE CCPTU_CODE_EXERCICE = (SELECT TOP (1) CEXER_CODE_EXERCICE FROM v2.COMPTA_EXERCICE ORDER BY CEXER_DATE_OUVERTURE DESC)
                ORDER BY CCPTU_CODE_COMPTEUR
                """, ct))
                while (await r.ReadAsync(ct)) compteurs.Add(r.GetString(0).Trim().ToUpperInvariant());
            await geste.EcrireAsync("""
                INSERT INTO v2.COMPTA_EXERCICE (CEXER_CODE_EXERCICE, CEXER_LIBELLE, CEXER_DATE_OUVERTURE, CEXER_DATE_CLOTURE, CEXER_ETAT_COMPTABLE)
                VALUES (@code, @libelle, @ouverture, @cloture, 'Ouvert')
                """, ct, new SqlParameter("@code", code), new SqlParameter("@libelle", libelle.ToUpper(ComptaGenerale.Francais)),
                new SqlParameter("@ouverture", ouverture!.Value.Date), new SqlParameter("@cloture", cloture!.Value.Date.AddDays(1).AddSeconds(-1)));
            foreach (var c in compteurs.Distinct(StringComparer.Ordinal))
                await geste.EcrireAsync("INSERT INTO v2.COMPTA_COMPTEUR (CCPTU_CODE_COMPTEUR, CCPTU_CODE_EXERCICE, CCPTU_DERNIER_CHRONO_AFFECTE) VALUES (@c, @e, 0)", ct,
                    new SqlParameter("@c", c), new SqlParameter("@e", code));
            return IssueGeste.Ecrit($"Exercice {code} ouvert du {FormeLigne.Date(ouverture)} au {FormeLigne.Date(cloture)}" +
                                    (compteurs.Count > 0 ? $", avec ses compteurs ({string.Join(", ", compteurs)})." : "."), [code!],
                new TraceGeste("reglage", $"l'exercice {code}", code, "a cree", null, new { Libelle = libelle, Ouverture = ouverture, Cloture = cloture, Compteurs = compteurs }));
        }
        // La modification (:220-245) : la date de clôture à 00:00:00, comme RIG v2.
        await geste.EcrireAsync("UPDATE v2.COMPTA_EXERCICE SET CEXER_LIBELLE = @libelle, CEXER_DATE_OUVERTURE = @ouverture, CEXER_DATE_CLOTURE = @cloture WHERE CEXER_CODE_EXERCICE = @code",
            ct, new SqlParameter("@code", code), new SqlParameter("@libelle", libelle.ToUpper(ComptaGenerale.Francais)), new SqlParameter("@ouverture", ouverture!.Value.Date),
            new SqlParameter("@cloture", cloture!.Value.Date));
        return IssueGeste.Ecrit($"Exercice {code} modifié.", [code!],
            new TraceGeste("reglage", $"l'exercice {code}", code, "a modifie", new { avant!.Value.Libelle, avant.Value.Ouverture, avant.Value.Cloture },
                new { Libelle = libelle, Ouverture = ouverture, Cloture = cloture }));
    }

    /// <summary>VerifieDureeExercice (:259-360), au mot près ; null si la durée passe. La question « douze mois » de RIG v2 est acceptée (écart nommé).</summary>
    private static async Task<string?> DureeAsync(GesteEnCours geste, string code, DateTime du, DateTime au, CancellationToken ct)
    {
        static int Mois(DateTime a, DateTime b) => (b.Year - a.Year) * 12 + b.Month - a.Month;
        if (au < du) return "La date de clôture est antérieure à la date d'ouverture.";
        var m = Mois(du, au);
        if (m < 1 || (m == 1 && du.Day > au.Day)) return "La durée d'un exercice comptable ne peut être inférieure à un mois.";
        if (m > 23 || (m == 23 && du.Day < au.Day)) return "La durée maximale d'un exercice comptable ne peut excéder 23 mois.";
        await using var r = await geste.LireAsync("""
            SELECT TOP (1) CEXER_CODE_EXERCICE FROM v2.COMPTA_EXERCICE WHERE CEXER_DATE_OUVERTURE <= @au AND CEXER_DATE_OUVERTURE > @du AND CEXER_CODE_EXERCICE <> @code
            """, ct, new SqlParameter("@au", au.Date.AddDays(1).AddSeconds(-1)), new SqlParameter("@du", du.Date), new SqlParameter("@code", code));
        return await r.ReadAsync(ct)
            ? $"La date de clôture de l'exercice est supérieure à la date d'ouverture de l'exercice {FormeLigne.Texte(r, "CEXER_CODE_EXERCICE").Trim()}." : null;
    }
}

/// <summary>« Saisie des écritures » (PROC_COMPTA_ECRITURES) : une pièce saisie, contrôlée et numérotée comme RIG v2 (voir l'en-tête).</summary>
internal sealed class EcrivainEcrituresComptables : IEcrivainEcran
{
    public string Procedure => "PROC_COMPTA_ECRITURES";
    public string Ecran => "Saisie des écritures";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Creer];

    internal const string SectionPiece = "Pièce", SectionLignes = "Lignes";
    internal const string ChampJournal = "Journal", ChampExercice = "Exercice", ChampDate = "Date comptable", ChampLibelle = "Libellé", ChampReference = "Référence";
    internal const string ChampLignes = "Lignes", ChampDebite = "Compte débité", ChampCredite = "Compte crédité", ChampMontant = "Montant",
                          ChampSommeil = "Confirmer les comptes en sommeil", ChampEquilibrer = "Équilibrer la pièce", ChampConfirmerTva = "Confirmer la TVA";
    internal const string ColCompte = "Compte", ColLibelle = "Libellé", ColReference = "Référence", ColDebit = "Débit", ColCredit = "Crédit", ColFournisseur = "Fournisseur LC";

    private static string? Valeur(GesteEnCours geste, string section, string libelle) => geste.Valeur(section, libelle)?.Trim();

    private sealed record LigneSaisie(int Rang, string Compte, string Libelle, string? Reference, decimal Debit, decimal Credit, string? Fournisseur);

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        var erreurs = new List<ChampEnErreur>();
        ChampEnErreur Piece(string libelle, string message) => IssueGeste.Champ(SectionPiece, libelle, message);
        ChampEnErreur Lignes(string libelle, string message) => IssueGeste.Champ(SectionLignes, libelle, message);

        // La date (GridEX1_BeforeColUpdate :1580-1615) : obligatoire, valide ; dans l'exercice choisi.
        var dateSaisie = Valeur(geste, SectionPiece, ChampDate);
        var date = CriteresConsultation.Date(dateSaisie);
        if (string.IsNullOrEmpty(dateSaisie)) erreurs.Add(Piece(ChampDate, "Vous n'avez pas saisi de date."));
        else if (date is null) erreurs.Add(Piece(ChampDate, "Vous devez saisir une date valide."));

        // L'exercice : saisi, sinon celui (ouvert ou pré-clôturé) qui contient la date (Form_Load :1410-1430).
        ComptaGenerale.Exercice? exercice = null;
        var exercices = await ComptaGenerale.ExercicesAsync(geste, ct);
        if (Valeur(geste, SectionPiece, ChampExercice) is { Length: > 0 } exSaisi)
        {
            exercice = exercices.FirstOrDefault(e => e.Code.Equals(ComptaGenerale.CodeSaisi(exSaisi), StringComparison.OrdinalIgnoreCase));
            if (exercice is null || exercice.Etat == ComptaGenerale.Cloture)
            { erreurs.Add(Piece(ChampExercice, "Aucun excercie ouvert ne correspond à votre choix. La saisie est impossible.")); exercice = null; }
        }
        else if (date is { } d0)
        {
            exercice = exercices.LastOrDefault(e => e.Etat is ComptaGenerale.Ouvert or ComptaGenerale.PreCloture && e.Ouverture.Date <= d0 && d0 <= (e.Cloture ?? DateTime.MaxValue).Date);
            if (exercice is null) erreurs.Add(Piece(ChampExercice, "Aucun excercie ouvert n'a été trouvé. La saisie est impossible."));
        }
        if (exercice is not null && date is { } d1 && (d1 < exercice.Ouverture.Date || d1 > (exercice.Cloture ?? DateTime.MaxValue).Date))
            erreurs.Add(Piece(ChampDate, "Cette date n'appartient pas à l'exercice choisi."));

        // Le journal (cboJournaux_Validate :605-702) : actif, et son compteur pour l'exercice.
        var journal = ComptaGenerale.CodeSaisi(Valeur(geste, SectionPiece, ChampJournal)).ToUpperInvariant();
        string? contrepartie = null;
        string[] interdits = [];
        long? compteurEnCours = null;
        var journalActif = false;
        if (journal.Length == 0) erreurs.Add(Piece(ChampJournal, "Choisissez un journal."));
        else
        {
            DateTime? sommeilJournal = null;
            var existe = false;
            await using (var r = await geste.LireAsync("SELECT CJOUR_COMPTE_CONTREPARTIE, CJOUR_LISTE_COMPTES_INTERDITS, CJOUR_DATE_SOMMEIL FROM v2.COMPTA_JOURNAL WHERE CJOUR_CODE_JOURNAL = @j", ct,
                             new SqlParameter("@j", journal)))
                if (await r.ReadAsync(ct))
                {
                    existe = true;
                    contrepartie = FormeLigne.Texte(r, "CJOUR_COMPTE_CONTREPARTIE").Trim() is { Length: > 0 } c ? c : null;
                    interdits = [.. FormeLigne.Texte(r, "CJOUR_LISTE_COMPTES_INTERDITS").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];
                    sommeilJournal = FormeLigne.DateDe(r, "CJOUR_DATE_SOMMEIL");
                }
            journalActif = existe && sommeilJournal is null;
            if (!existe) erreurs.Add(Piece(ChampJournal, $"Le journal {journal} est introuvable."));
            else if (sommeilJournal is not null) erreurs.Add(Piece(ChampJournal, $"Impossible d'insérer une ligne d'écriture sur un journal en sommeil : {journal}."));
            else if (exercice is not null)
            {
                await using var r = await geste.LireAsync("""
                    SELECT c.CCPTU_DERNIER_CHRONO_AFFECTE FROM v2.COMPTA_COMPTEUR AS c INNER JOIN v2.COMPTA_JOURNAL AS j ON c.CCPTU_CODE_COMPTEUR = j.CJOUR_CODE_COMPTEUR
                    WHERE j.CJOUR_CODE_JOURNAL = @j AND c.CCPTU_CODE_EXERCICE = @e
                    """, ct, new SqlParameter("@j", journal), new SqlParameter("@e", exercice.Code));
                if (await r.ReadAsync(ct)) compteurEnCours = (r.IsDBNull(0) ? 0 : Convert.ToInt64(r.GetValue(0), CultureInfo.InvariantCulture)) + 1;
                else erreurs.Add(Piece(ChampJournal, "Une erreur dans la base de donnée a été détectée : le compteur de ce journal est introuvable"));
            }
        }

        // Les lignes : la grille (Compte, Libellé, Référence, Débit, Crédit, Fournisseur LC), ou la pièce simple d'un compte débité et d'un compte
        // crédité (le mode « Par lot »).
        var libellePiece = Valeur(geste, SectionPiece, ChampLibelle) ?? "";
        var referencePiece = Valeur(geste, SectionPiece, ChampReference);
        var (saisies, erreurGrille) = LignesSaisies(geste, libellePiece, referencePiece);
        if (erreurGrille is not null) erreurs.Add(erreurGrille);
        var n = compteurEnCours?.ToString(CultureInfo.InvariantCulture) ?? "?";
        var completees = erreurGrille is null && CriteresConsultation.OuiNon(Valeur(geste, SectionLignes, ChampEquilibrer)) == true && saisies.Count > 0 && journalActif
            ? await EquilibrerAsync(geste, saisies, contrepartie, n, referencePiece, erreurs, ct) : [];
        var confirmerSommeil = CriteresConsultation.OuiNon(Valeur(geste, SectionLignes, ChampSommeil)) == true;
        var pointablesBancaires = new HashSet<string>(StringComparer.Ordinal);
        if (saisies.Count == 0 && erreurGrille is null) erreurs.Add(Lignes(ChampLignes, "Vous n'avez pas saisi de compte."));
        var vus = new HashSet<string>(StringComparer.Ordinal);
        var avertissementsSommeil = new List<string>();
        foreach (var l in saisies)
        {
            var champ = l.Rang == 0 ? null : ChampLignes;
            ChampEnErreur Erreur(string libelleSimple, string message) => Lignes(champ ?? libelleSimple, champ is null ? message : $"Ligne {l.Rang} : {message}");
            if (l.Compte.Length == 0) { erreurs.Add(Erreur(ChampDebite, "Vous n'avez pas saisi de compte.")); continue; }
            DateTime? sommeil = null;
            bool trouve = false, pointable = false;
            await using (var r = await geste.LireAsync("SELECT CCPTE_DATE_SOMMEIL, CCPTE_POINTABLE FROM v2.COMPTA_COMPTE WHERE CCPTE_NUMERO_COMPTE = @c", ct, new SqlParameter("@c", l.Compte)))
                if (await r.ReadAsync(ct)) { trouve = true; sommeil = FormeLigne.DateDe(r, "CCPTE_DATE_SOMMEIL"); pointable = CriteresConsultation.Vrai(r, "CCPTE_POINTABLE"); }
            var libelleCompte = l.Rang == 0 ? (l.Debit > 0 ? ChampDebite : ChampCredite) : ChampLignes;
            if (!trouve) { erreurs.Add(Erreur(libelleCompte, "Aucun compte ne correspond à votre saisie.")); continue; }
            if (interdits.Contains(l.Compte)) { erreurs.Add(Erreur(libelleCompte, "Ce compte fait partie de la liste des comptes interdits pour ce journal.")); continue; }
            if (!vus.Add(l.Compte)) { erreurs.Add(Erreur(libelleCompte, "Ce compte a déjà été mouvementé pour cette pièce.")); continue; }
            if (sommeil is { } s && !confirmerSommeil)
                avertissementsSommeil.Add($"Ce compte ({l.Compte}) a été mis en sommeil le {FormeLigne.Date(s)}. Confirmez-vous l'utilisation de ce compte ?");
            if (exercice?.Etat == ComptaGenerale.PreCloture && pointable && (l.Compte.StartsWith("512", StringComparison.Ordinal) || l.Compte.StartsWith("514", StringComparison.Ordinal)))
                erreurs.Add(Erreur(libelleCompte, "L'exercice choisi est pré-clôturé. Vous ne pouvez plus saisir de mouvements bancaires sur cet exercice."));
            if (l.Libelle.Length == 0) erreurs.Add(Erreur(ChampLibelle, "Vous n'avez pas saisi de libellé."));
            if (l.Debit == 0 && l.Credit == 0) erreurs.Add(Erreur(ChampMontant, "Vous n'avez pas saisi de montant pour cette écriture."));
            if (pointable) pointablesBancaires.Add(l.Compte);
        }
        if (avertissementsSommeil.Count > 0)
            erreurs.Add(Lignes(ChampSommeil, string.Join(" ", avertissementsSommeil) + " Cochez « Confirmer les comptes en sommeil »."));
        // La lettre-chèque d'un fournisseur (:1925-1945) : une ligne de banque (classe 5) au crédit, d'une banque qui fait les LC fournisseurs.
        var fournisseurs = new Dictionary<int, int>();
        foreach (var l in saisies.Where(x => x.Fournisseur is { Length: > 0 }))
        {
            if (!l.Compte.StartsWith('5') || l.Credit == 0) { erreurs.Add(Lignes(ChampLignes, $"Ligne {l.Rang} : seule une ligne de banque au crédit paie un fournisseur par lettre-chèque.")); continue; }
            await using (var r = await geste.LireAsync("SELECT TOP (1) BANQU_POUR_LC_FOUR FROM v2.BANQUE WHERE BANQU_COMPTE = @c", ct, new SqlParameter("@c", l.Compte)))
                if (await r.ReadAsync(ct) && !CriteresConsultation.Vrai(r, "BANQU_POUR_LC_FOUR"))
                { erreurs.Add(Lignes(ChampLignes, $"Ligne {l.Rang} : la banque de ce compte n'édite pas de lettres-chèques fournisseurs.")); continue; }
            await using (var r = await geste.LireAsync("SELECT TOP (1) CFOUR_ID_CFOUR FROM v2.COMPTA_FOURNISSEUR WHERE CFOUR_CODE_FOURNISSEUR = @f", ct, new SqlParameter("@f", l.Fournisseur)))
                if (await r.ReadAsync(ct)) fournisseurs[l.Rang] = Convert.ToInt32(r.GetValue(0), CultureInfo.InvariantCulture);
                else erreurs.Add(Lignes(ChampLignes, $"Ligne {l.Rang} : le fournisseur {l.Fournisseur} est introuvable."));
        }
        // L'équilibre et la contrepartie (cmdValider_Click :1176-1199).
        if (erreurs.Count == 0)
        {
            if (decimal.Round(saisies.Sum(l => l.Debit - l.Credit), 2) != 0)
                erreurs.Add(Lignes(saisies.Any(l => l.Rang > 0) ? ChampLignes : ChampMontant, $"La pièce n°{n} ne semble pas équilibrée."));
            else if (contrepartie is not null && saisies.All(l => l.Compte != contrepartie))
                erreurs.Add(Lignes(saisies.Any(l => l.Rang > 0) ? ChampLignes : ChampDebite, $"Pièce n°{n} : le compte de contrepartie ({contrepartie}) n'est pas utilisé."));
            // m_VerifVentilTVA (:1200-1205, :3325-3430) : la TVA d'un compte de charge ou de produit qui a un taux, au montant du taux ; RIG v2 le
            // demande (« Confirmez-vous votre saisie ? ») : sans « Confirmer la TVA », la case est en rouge.
            else if (CriteresConsultation.OuiNon(Valeur(geste, SectionLignes, ChampConfirmerTva)) != true
                     && await VentilationTvaV2.ControleAsync(geste, n, saisies.Select(l => (l.Compte, l.Debit, l.Credit)), ct) is { Count: > 0 } ventilation)
                erreurs.Add(Lignes(ChampConfirmerTva, string.Join(" ", ventilation) + $" Cochez « {ChampConfirmerTva} »."));
        }
        if (erreurs.Count > 0) return IssueGeste.Refuser(string.Join(" ; ", erreurs.Select(e => e.Message)), erreurs);

        // m_AjouterLignesDsPiece (:2575-2608) : CLECR_MODIFIABLE = non GRPAR_COMPTA_BLOCAGE_AUTO ; PIECE.Insertion numérote et écrit.
        var blocage = await DemandeClotureeV2.ParametreGreffeAsync(geste, "GRPAR_COMPTA_BLOCAGE_AUTO", ct) is { } b && Convert.ToBoolean(b, CultureInfo.InvariantCulture);
        var lignes = saisies.Select(l => new PiecesComptablesV2.Ligne(l.Compte, l.Debit, l.Credit, l.Libelle, l.Reference, date!.Value.Date, !blocage)
            { FournisseurLc = fournisseurs.TryGetValue(l.Rang, out var f) ? f : null }).ToList();
        var (piece, refus) = await PiecesComptablesV2.InsererAsync(geste, exercice!.Code, journal, lignes, ct);
        if (piece is null) return IssueGeste.Refuser(refus!);
        var total = saisies.Sum(l => l.Debit);
        var id = $"{exercice.Code}|{journal}|{piece}";
        var equilibrage = completees.Count == 0 ? "" : $" Équilibrée : {string.Join(", ", completees)}.";
        return IssueGeste.Ecrit($"Pièce n° {piece} enregistrée au journal {journal} (exercice {exercice.Code}) : {saisies.Count} lignes, {ComptaGenerale.Euros(total)} au débit et au crédit.{equilibrage}",
            [id], new TraceGeste("facture", $"la pièce n° {piece} du journal {journal}", id, "a cree", null,
                new { Exercice = exercice.Code, Journal = journal, Piece = piece, Date = date, Lignes = saisies.Select(l => new { l.Compte, l.Debit, l.Credit, l.Libelle }) }));
    }

    /// <summary>« Équilibrer » (cmdEquilibrer_Click :988-1114) : une pièce non soldée reçoit, si elle n'a qu'une ligne sur un compte de classe 6, 7
    /// ou 2 qui a un taux de TVA, la ligne de TVA au taux (du côté de la ligne, arrondie au centime), puis la ligne du compte de contrepartie du
    /// journal pour le solde (au crédit si la pièce penche au débit). Les lignes ajoutées sont contrôlées comme les autres. Rend leur description.</summary>
    private static async Task<List<string>> EquilibrerAsync(GesteEnCours geste, List<LigneSaisie> saisies, string? contrepartie, string n, string? reference,
                                                            List<ChampEnErreur> erreurs, CancellationToken ct)
    {
        var faites = new List<string>();
        if (contrepartie is null)
        {
            erreurs.Add(IssueGeste.Champ(SectionLignes, ChampEquilibrer, "Cette opération n'est possible que si un compte de contrepartie est défini pour le journal " +
                "en cours. S'il s'agit d'un journal de banque, veuillez associer un compte de contrepartie au journal. Sinon, saisissez totalement votre pièce."));
            return faites;
        }
        var solde = decimal.Round(saisies.Sum(l => l.Debit - l.Credit), 2);
        if (solde == 0) return faites;
        var premiere = saisies[0];
        // « Si une seule ligne dans la pièce, sur un compte de classe 6 ou 7 » (et 2, :1024) : le taux associé.
        if (saisies.Count == 1 && premiere.Compte is ['6' or '7' or '2', ..] && await VentilationTvaV2.TauxAsync(geste, premiere.Compte, ct) is { } t)
        {
            var taux = Math.Round(t.Taux, 2);
            if (t.Compte.Length == 0 && t.Taux != 0)
            {
                erreurs.Add(IssueGeste.Champ(SectionLignes, ChampEquilibrer, $"Pièce {n} : Le compte {premiere.Compte} est bien associé à un taux de TVA ({t.Taux.ToString(CultureInfo.GetCultureInfo("fr-FR"))}%) " +
                    $"mais ce taux n'est associé à aucun compte. La pièce {n} n'a pas pu être équilibrée. Veuillez associer ce taux à un compte valide (outil Gestion tarif/Taux de TVA)."));
                return faites;
            }
            if (t.Compte.Length > 0 && taux > 0)
            {
                var tva = solde < 0
                    ? new LigneSaisie(saisies.Count + 1, t.Compte, premiere.Libelle, reference, 0m, Math.Abs(VentilationTvaV2.Arrondi((double)premiere.Credit * (taux / 100))), null)
                    : new LigneSaisie(saisies.Count + 1, t.Compte, premiere.Libelle, reference, Math.Abs(VentilationTvaV2.Arrondi((double)premiere.Debit * (taux / 100))), 0m, null);
                saisies.Add(tva);
                faites.Add($"TVA {t.Compte} {ComptaGenerale.Euros(tva.Debit + tva.Credit)} au {(tva.Debit > 0 ? "débit" : "crédit")}");
                solde = decimal.Round(saisies.Sum(l => l.Debit - l.Credit), 2);
            }
        }
        var ligne = new LigneSaisie(saisies.Count + 1, contrepartie, premiere.Libelle, reference, solde < 0 ? -solde : 0m, solde > 0 ? solde : 0m, null);
        saisies.Add(ligne);
        faites.Add($"contrepartie {contrepartie} {ComptaGenerale.Euros(ligne.Debit + ligne.Credit)} au {(ligne.Debit > 0 ? "débit" : "crédit")}");
        return faites;
    }

    /// <summary>Les lignes saisies : la grille (JSON de la ListeEditable, ou « compte ; libellé ; référence ; débit ; crédit » par ligne), sinon la
    /// pièce simple. Un libellé vide reprend celui de la ligne précédente de la pièce, puis celui de la pièce (GridEX1_BeforeUpdate :1897-1906).</summary>
    private static (List<LigneSaisie> Lignes, ChampEnErreur? Erreur) LignesSaisies(GesteEnCours geste, string libellePiece, string? referencePiece)
    {
        var lignes = new List<LigneSaisie>();
        var texte = geste.Valeur(SectionLignes, ChampLignes) ?? "";
        ChampEnErreur Grille(string m) => IssueGeste.Champ(SectionLignes, ChampLignes, m);
        if (texte.Trim().Length > 0)
        {
            List<string[]> brutes;
            if (texte.TrimStart().StartsWith('['))
            {
                try
                {
                    brutes = [.. (JsonSerializer.Deserialize<List<Dictionary<string, string>>>(texte) ?? [])
                        .Select(l => new[] { l.GetValueOrDefault(ColCompte) ?? "", l.GetValueOrDefault(ColLibelle) ?? "", l.GetValueOrDefault(ColReference) ?? "",
                                             l.GetValueOrDefault(ColDebit) ?? "", l.GetValueOrDefault(ColCredit) ?? "", l.GetValueOrDefault(ColFournisseur) ?? "" })
                        .Where(c => c.Any(x => x.Trim().Length > 0))];
                }
                catch (JsonException) { return (lignes, Grille("La grille des lignes ne se lit pas : ressaisissez-la.")); }
            }
            else brutes = [.. texte.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).Select(l => l.Split([';', '|'], StringSplitOptions.TrimEntries))];
            var precedent = "";
            var rang = 0;
            foreach (var p in brutes)
            {
                rang++;
                string C(int i) => i < p.Length ? p[i].Trim() : "";
                var (debit, debitLisible) = PiecesComptablesV2.Montant(C(3));
                var (credit, creditLisible) = PiecesComptablesV2.Montant(C(4));
                if (!debitLisible || !creditLisible || debit < 0 || credit < 0) return (lignes, Grille($"Ligne {rang} : Vous devez saisir un montant valide."));
                if (debit is > 0 && credit is > 0) return (lignes, Grille($"Ligne {rang} : un montant au débit OU au crédit."));
                var libelle = C(1).Length > 0 ? C(1) : precedent.Length > 0 ? precedent : libellePiece;
                precedent = libelle;
                lignes.Add(new LigneSaisie(rang, C(0).Replace(" ", "", StringComparison.Ordinal), libelle, C(2).Length > 0 ? C(2) : referencePiece,
                    debit ?? 0m, credit ?? 0m, C(5).Length > 0 ? C(5) : null));
            }
            return (lignes, null);
        }
        var debite = (geste.Valeur(SectionLignes, ChampDebite) ?? "").Replace(" ", "", StringComparison.Ordinal);
        var credite = (geste.Valeur(SectionLignes, ChampCredite) ?? "").Replace(" ", "", StringComparison.Ordinal);
        var (montant, lisible) = PiecesComptablesV2.Montant(geste.Valeur(SectionLignes, ChampMontant));
        if (debite.Length == 0 && credite.Length == 0 && montant is null) return (lignes, null);
        if (!lisible || montant is <= 0) return (lignes, IssueGeste.Champ(SectionLignes, ChampMontant, "Vous devez saisir un montant valide."));
        if (montant is null) return (lignes, IssueGeste.Champ(SectionLignes, ChampMontant, "Vous n'avez pas saisi de montant pour cette écriture."));
        if (debite.Length == 0) return (lignes, IssueGeste.Champ(SectionLignes, ChampDebite, "Vous n'avez pas saisi de compte."));
        if (credite.Length == 0) return (lignes, IssueGeste.Champ(SectionLignes, ChampCredite, "Vous n'avez pas saisi de compte."));
        lignes.Add(new LigneSaisie(0, debite, libellePiece, referencePiece, montant.Value, 0m, null));
        lignes.Add(new LigneSaisie(0, credite, libellePiece, referencePiece, 0m, montant.Value, null));
        return (lignes, null);
    }
}

/// <summary>La TVA d'un compte de charge ou de produit dans une pièce saisie, comme frmComptaEcritures.frm (cmdEquilibrer_Click :1022-1031,
/// m_VerifVentilTVA :3325-3430) : le taux et le compte de TVA d'ARTICLE_TVA par CCPTE_ID_TVA.</summary>
internal static class VentilationTvaV2
{
    /// <summary>Le taux (ISNULL(ARTTV_TAUX_TVA, 0)) et le compte de TVA (vide s'il n'y en a pas) du compte ; null : le compte n'a pas de taux.</summary>
    internal static async Task<(double Taux, string Compte)?> TauxAsync(GesteEnCours geste, string compte, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT CAST(ISNULL(t.ARTTV_TAUX_TVA, 0) AS float) AS Taux, t.ARTTV_COMPTE FROM v2.COMPTA_COMPTE AS c
            INNER JOIN v2.ARTICLE_TVA AS t ON c.CCPTE_ID_TVA = t.ARTTV_ID_ARTTV WHERE c.CCPTE_NUMERO_COMPTE = @c
            """, ct, new SqlParameter("@c", compte));
        if (!await r.ReadAsync(ct)) return null;
        return (r.GetDouble(0), FormeLigne.Texte(r, "ARTTV_COMPTE").Trim());
    }

    /// <summary>Round(x, 2) de VB : au centime, au pair.</summary>
    internal static decimal Arrondi(double x) => (decimal)Math.Round(x, 2, MidpointRounding.ToEven);

    /// <summary>m_VerifVentilTVA : pour chaque compte de classe 6 ou 7 de la pièce dont le taux a un compte de TVA, ce compte doit être dans la
    /// pièce avec un solde égal au solde du compte fois le taux (au centime). Rend les questions de RIG v2, vide si tout est ventilé.</summary>
    internal static async Task<List<string>> ControleAsync(GesteEnCours geste, string piece, IEnumerable<(string Compte, decimal Debit, decimal Credit)> lignes,
                                                           CancellationToken ct)
    {
        var soldes = new List<(string Compte, decimal Solde)>();
        foreach (var (compte, debit, credit) in lignes)
        {
            var i = soldes.FindIndex(s => s.Compte == compte);
            var montant = debit > 0 ? debit : -credit;
            if (i < 0) soldes.Add((compte, montant)); else soldes[i] = (compte, soldes[i].Solde + montant);
        }
        var questions = new List<string>();
        foreach (var (compte, solde) in soldes.Where(s => s.Compte is ['6' or '7', ..]))
        {
            if (await TauxAsync(geste, compte, ct) is not { Compte.Length: > 0 } t) continue;
            var attendu = Arrondi((double)solde * (Math.Round(t.Taux, 2) / 100));
            var sens = solde < 0 ? "crédit" : "débit";
            var tva = soldes.FindIndex(s => s.Compte == t.Compte);
            if (tva < 0)
                questions.Add($"Pièce {piece} : Le montant de TVA associé au compte {compte} semble incorrect. Le compte de TVA associé ({t.Compte}) est absent de la pièce.");
            else if (decimal.Round(soldes[tva].Solde, 2) != attendu)
                questions.Add($"Pièce {piece} : Le montant de TVA associé au compte {compte} semble incorrect. Montant attendu : {ComptaGenerale.Euros(Math.Abs(attendu))} " +
                              $"au {sens} du compte {t.Compte}.");
        }
        return questions;
    }
}

/// <summary>« Passage en comptabilité » (PROC_PASSAGE_COMPTA) : transférer les remis cochés en comptabilité (voir l'en-tête).</summary>
internal sealed class EcrivainPassageEnCompta : IEcrivainEcran
{
    public string Procedure => "PROC_PASSAGE_COMPTA";
    public string Ecran => "Passage en comptabilité";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    internal const string Transferer = "Transférer en comptabilité";
    internal const string ParamDate = "Date comptable", ParamGrouper = "Grouper les encaissements";
    internal const string CompteAttente = "47199999";

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (geste.Demande.Nom is not (null or Transferer)) return IssueGeste.Refuser($"Geste « {geste.Demande.Nom} » inconnu du passage en comptabilité : {Transferer}.");
        // cmdValider_Click (:44-75) : « Aucun remis n'est sélectionné dans la liste. ».
        if (EditionsEtatsV2.Entiers(geste.Demande.Ids) is not { Length: > 0 } remisCoches) return IssueGeste.Refuser("Aucun remis n'est sélectionné dans la liste.");
        // La date de la grille (GridRemis_BeforeColUpdate :311-333) : ni future, ni avant la dernière période validée en TVA ; vide : la date du
        // dernier encaissement du remis (la colonne « dateMax »).
        var dateSaisie = DemandeClotureeV2.Saisi(geste, ParamDate);
        var date = CriteresConsultation.Date(dateSaisie);
        if (!string.IsNullOrEmpty(dateSaisie) && date is null) return IssueGeste.Refuser(new ChampEnErreur(ParamDate, "La date saisie n'est pas valide."));
        if (date is { } d && d.Date > geste.Maintenant.Date)
            return IssueGeste.Refuser(new ChampEnErreur(ParamDate, "Cette date est supérieure à la date du jour. Cette saisie est interdite."));
        var derniereTva = await DerniereTvaValideeAsync(geste, ct);
        if (date is { } d2 && derniereTva is { } t && d2.Date <= t)
            return IssueGeste.Refuser(new ChampEnErreur(ParamDate, $"Cette date est antérieure à la dernière période validée en TVA ({ComptaGenerale.Mois(t)}). Cette saisie est interdite."));
        var grouperSaisi = DemandeClotureeV2.Saisi(geste, ParamGrouper) is { Length: > 0 } g ? CriteresConsultation.OuiNon(g) : null;

        // TransfererRemisDeGestCoVersCompta (:350-368) : le compte d'attente 47199999.
        if (await PiecesComptablesV2.TypeComptaAsync(geste, ct) == "EXPRESSO")
            await using (var r = await geste.LireAsync("SELECT COUNT(*) FROM v2.COMPTA_COMPTE WHERE CCPTE_NUMERO_COMPTE = @c", ct, new SqlParameter("@c", CompteAttente)))
                if (!await r.ReadAsync(ct) || r.GetInt32(0) == 0)
                    return IssueGeste.Refuser("Erreur le compte d'attente 47199999 n'existe pas ! il m'est impossible de transférer les écritures en compta !");

        var erreurs = new List<ChampEnErreur>();
        var traces = new List<TraceGeste>();
        var faits = new List<string>();
        foreach (var numero in remisCoches)
        {
            var cle = numero.ToString(CultureInfo.InvariantCulture);
            LecteurPassageEnCompta.Remis? remis = null;
            var requete = LecteurPassageEnCompta.Requete.Replace("/*filtres*/", " AND e.ENCMT_REMIS = @numero", StringComparison.Ordinal)
                                                        .Replace("FROM v2.ENCAISSEMENT AS e", "FROM v2.ENCAISSEMENT AS e WITH (UPDLOCK, HOLDLOCK)", StringComparison.Ordinal);
            await using (var r = await geste.LireAsync(requete, ct, new SqlParameter("@au", geste.Maintenant), new SqlParameter("@numero", numero)))
                if (await r.ReadAsync(ct)) remis = LecteurPassageEnCompta.LireRemis(r);
            if (remis is null) { erreurs.Add(IssueGeste.Ligne(cle, $"Le remis {numero} n'a plus d'encaissement à transférer : relisez la liste.")); continue; }
            if (LecteurPassageEnCompta.Anomalie(remis) is { } anomalie) { erreurs.Add(IssueGeste.Ligne(cle, anomalie)); continue; }
            var jour = (date ?? remis.DateMax).Date;
            if (date is null && derniereTva is { } t2 && jour <= t2)
            {
                erreurs.Add(IssueGeste.Ligne(cle, $"Cette date est antérieure à la dernière période validée en TVA ({ComptaGenerale.Mois(t2)}). Cette saisie est interdite."));
                continue;
            }
            // Un remboursement n'est jamais groupé (:302-307 : « Grouper la comptabilisation des remboursements vous empêcherait de faire vos rapprochements. »).
            var grouper = remis.Type != "RBT" && (grouperSaisi ?? remis.Groupe);
            var (piece, journal, exercice, refus) = await TransfererAsync(geste, remis, jour, grouper, ct);
            if (piece is null) { erreurs.Add(IssueGeste.Ligne(cle, refus!)); continue; }
            var ids = new List<int>();
            await using (var r = await geste.LireAsync("SELECT ENCMT_ID_ENCMT FROM v2.ENCAISSEMENT WHERE ENCMT_REMIS = @n AND ENCMT_DATE_COMPTABILISATION IS NULL", ct,
                             new SqlParameter("@n", numero)))
                while (await r.ReadAsync(ct)) ids.Add(r.GetInt32(0));
            // Lancertransfert (:381-385) : tous les encaissements du remis, à maintenant.
            await geste.EcrireAsync("UPDATE v2.ENCAISSEMENT SET ENCMT_DATE_COMPTABILISATION = @maintenant WHERE ENCMT_REMIS = @n", ct,
                new SqlParameter("@maintenant", geste.Maintenant), new SqlParameter("@n", numero));
            await SignatureNf525V2.EncaissementsModifiesAsync(geste, [.. ids], ct);
            traces.Add(new TraceGeste("encaissement", $"le remis n° {numero}", cle, "a valide", null,
                new { Remis = numero, Montant = remis.Montant, Encaissements = ids.Count, Exercice = exercice, Journal = journal, Piece = piece, DateComptable = jour, Groupe = grouper }));
            faits.Add($"remis n° {numero} : pièce n° {piece} au journal {journal} ({ComptaGenerale.Euros(remis.Montant)})");
        }
        if (faits.Count == 0) return IssueGeste.Refuser(erreurs.Count == 1 ? erreurs[0].Message : "Aucun remis coché ne peut être transféré.", erreurs);
        return new IssueGeste.Fait("Transféré en comptabilité : " + string.Join(" ; ", faits) + "." +
                                   (erreurs.Count > 0 ? $" {erreurs.Count} remis refusé{(erreurs.Count > 1 ? "s" : "")}, en rouge." : ""),
            [.. traces], [.. traces.Select(x => x.IdObjet!)]) { Erreurs = [.. erreurs] };
    }

    /// <summary>Le dernier jour du dernier mois validé en TVA (m_RenvoyerDernierMoisTVA, ModGeneral.bas:1622-1638 : PARAMETRE_FACTURATION « Tmmaaaa… »
    /// « Validée », la plus récente) ; null si aucun.</summary>
    internal static async Task<DateTime?> DerniereTvaValideeAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (!await DemandeClotureeV2.TableAsync(geste, "v2.PARAMETRE_FACTURATION", ct)) return null;
        var ordre = await DemandeClotureeV2.ColonneAsync(geste, "v2.PARAMETRE_FACTURATION", "PMFCT_DATE_MISE_A_JOUR", ct) ? "PMFCT_DATE_MISE_A_JOUR DESC, " : "";
        await using var r = await geste.LireAsync($"SELECT TOP (1) PMFCT_IDENTIFIANT FROM v2.PARAMETRE_FACTURATION WHERE PMFCT_VALEUR = 'Validée' ORDER BY {ordre}PMFCT_ID_PMFCT DESC", ct);
        if (!await r.ReadAsync(ct) || r.IsDBNull(0)) return null;
        var t = r.GetString(0).Trim();
        // Mid(PMFCT_IDENTIFIANT, 2, 2) le mois, Mid(…, 4, 4) l'année.
        return t.Length >= 7 && int.TryParse(t.AsSpan(1, 2), NumberStyles.None, CultureInfo.InvariantCulture, out var mois) && mois is >= 1 and <= 12
               && int.TryParse(t.AsSpan(3, 4), NumberStyles.None, CultureInfo.InvariantCulture, out var annee)
            ? new DateTime(annee, mois, 1) : null;
    }

    /// <summary>TransfererRemisDeGestCoVersCompta (COMPTABILISATION.cls:333-531) et GererCasSpecialRBT (:533-644).</summary>
    internal static async Task<(int? Piece, string? Journal, string? Exercice, string? Refus)> TransfererAsync(GesteEnCours geste, LecteurPassageEnCompta.Remis remis,
        DateTime jour, bool grouper, CancellationToken ct)
    {
        var compteBanque = remis.Compte ?? "";
        // Le journal : celui (actif) dont la banque est la contrepartie ; sinon EXPRESSO_REMIS_JOURNAL_DEFAUT (actif) ; sinon OD.
        string? journal = null;
        await using (var r = await geste.LireAsync("SELECT TOP (1) CJOUR_CODE_JOURNAL FROM v2.COMPTA_JOURNAL WHERE (CJOUR_DATE_SOMMEIL IS NULL) AND CJOUR_COMPTE_CONTREPARTIE = @c", ct,
                         new SqlParameter("@c", compteBanque)))
            if (await r.ReadAsync(ct)) journal = FormeLigne.Texte(r, "CJOUR_CODE_JOURNAL").Trim();
        var defaut = "";
        if (journal is null)
        {
            defaut = (await FacturationV2.ReglageAsync(geste, "EXPRESSO_REMIS_JOURNAL_DEFAUT", ct))?.Trim() ?? "";
            if (defaut.Length > 0)
                await using (var r = await geste.LireAsync("SELECT CJOUR_CODE_JOURNAL FROM v2.COMPTA_JOURNAL WHERE (CJOUR_DATE_SOMMEIL IS NULL) AND CJOUR_CODE_JOURNAL = @j", ct,
                                 new SqlParameter("@j", defaut)))
                    if (await r.ReadAsync(ct)) journal = FormeLigne.Texte(r, "CJOUR_CODE_JOURNAL").Trim();
            if (journal is null)
                await using (var r = await geste.LireAsync("SELECT CJOUR_CODE_JOURNAL FROM v2.COMPTA_JOURNAL WHERE CJOUR_CODE_JOURNAL = 'OD'", ct))
                    if (await r.ReadAsync(ct)) journal = FormeLigne.Texte(r, "CJOUR_CODE_JOURNAL").Trim();
            if (journal is null)
                return (null, null, null, $"Le compte de banque utilisé : {compteBanque} n'est la contre partie d'aucun journal ACTIF, le journal par défaut paramétré ({defaut}) et le journal d'OD sont introuvables !!!");
        }
        // L'exercice de la date (:409-428 : ses dates seules, quel que soit son état ; plus de deux : une anomalie).
        var exercices = new List<string>();
        await using (var r = await geste.LireAsync("SELECT CEXER_CODE_EXERCICE FROM v2.COMPTA_EXERCICE WHERE CEXER_DATE_OUVERTURE <= @d AND CEXER_DATE_CLOTURE >= @d ORDER BY CEXER_CODE_EXERCICE", ct,
                         new SqlParameter("@d", jour)))
            while (await r.ReadAsync(ct)) exercices.Add(r.GetString(0).Trim());
        if (exercices.Count == 0) return (null, journal, null, $"Aucun n'exercice ne correpond à la date comptable du {FormeLigne.Date(jour)}, impossible donc de transferer en compta");
        if (exercices.Count > 2)
            return (null, journal, null, $"La date du {FormeLigne.Date(jour)} appartient à plus d'un exercice, ce qui est théoriquement interdit : impossible donc de transferer en compta");
        var exercice = exercices[0];
        // La pièce : 47199999 au crédit (au débit si le remis est négatif), puis la banque au débit, en une ligne ou une par encaissement.
        var reference = $"Remis N° {remis.Numero}";
        const string LibelleRemise = "Transfert auto. (remises en banque)";
        var lignes = new List<PiecesComptablesV2.Ligne>
        {
            new(CompteAttente, remis.Montant < 0 ? -remis.Montant : 0m, remis.Montant >= 0 ? remis.Montant : 0m, LibelleRemise, reference, jour, false),
        };
        if (grouper) lignes.Add(new(compteBanque, remis.Montant >= 0 ? remis.Montant : 0m, remis.Montant < 0 ? -remis.Montant : 0m, LibelleRemise, reference, jour, false));
        else
        {
            var encaissements = new List<(int Id, decimal Montant, string? Payeur, string? Titre, string? Commentaire, string Mode)>();
            await using (var r = await geste.LireAsync("""
                SELECT e.ENCMT_ID_ENCMT, e.ENCMT_MONTANT, e.ENCMT_DESIGNATION_PAYEUR, e.ENCMT_NUMERO_TITRE, e.ENCMT_COMMENTAIRE, e.ENCMT_MODE_PAIEMENT
                FROM v2.ENCAISSEMENT AS e INNER JOIN v2.MODE_PAIEMENT AS mp ON mp.R_MODEPAIEME_VALEUR = e.ENCMT_MODE_PAIEMENT
                WHERE e.ENCMT_REMIS = @n ORDER BY e.ENCMT_NUMERO_TITRE, e.ENCMT_ID_ENCMT
                """, ct, new SqlParameter("@n", remis.Numero)))
                while (await r.ReadAsync(ct))
                {
                    string? T(string c) => FormeLigne.Texte(r, c) is { Length: > 0 } t ? t : null;
                    encaissements.Add((r.GetInt32(0), CriteresConsultation.Decimal(r, "ENCMT_MONTANT") ?? 0m, T("ENCMT_DESIGNATION_PAYEUR"), T("ENCMT_NUMERO_TITRE"),
                        T("ENCMT_COMMENTAIRE"), FormeLigne.Texte(r, "ENCMT_MODE_PAIEMENT").Trim()));
                }
            foreach (var e in encaissements)
            {
                // Le libellé (:620-628) : « Transfert auto. MODE N° titre - payeur », le commentaire sans titre, le client sans payeur (et toujours
                // pour un remboursement, de TYPE « RBT » (RBTVI compris) : Comptabilisation.cs:168, RenvoiClient).
                var libelle = "Transfert auto. " + e.Mode + (e.Titre is null ? " " + e.Commentaire : " N° " + e.Titre)
                              + (remis.Type != "RBT" && e.Payeur is { } p ? " - " + p : await ClientAsync(geste, e.Id, ct));
                lignes.Add(new(compteBanque, e.Montant >= 0 ? e.Montant : 0m, e.Montant < 0 ? -e.Montant : 0m, libelle, reference, jour, false));
            }
        }
        // COMPTABILISATION.cls:440-455 : en SAGE, le journal SAGE de la banque (BANQU_JOURNAL), sans lui rien n'est transféré.
        var journalSage = "";
        if (await PiecesComptablesV2.TypeComptaAsync(geste, ct) == "SAGE")
        {
            await using (var r = await geste.LireAsync("SELECT BANQU_JOURNAL FROM v2.BANQUE WHERE BANQU_COMPTE = @c", ct, new SqlParameter("@c", compteBanque)))
                if (await r.ReadAsync(ct)) journalSage = FormeLigne.Texte(r, "BANQU_JOURNAL").Trim();
            if (journalSage.Length == 0) return (null, journal, exercice, $"Le compte de banque utilisé : {compteBanque} n'a pas de code journal SAGE associé.");
        }
        var (piece, refus) = await PiecesComptablesV2.InsererAsync(geste, exercice, journal, lignes, ct, journalSage);
        return (piece, journal, exercice, refus);
    }

    /// <summary>RenvoiClient (COMPTABILISATION.cls:646-659) : « - commentaire » pour le client DGREFFE, sinon « - NOMPRÉNOM » ; « » sans ventilation.</summary>
    private static async Task<string> ClientAsync(GesteEnCours geste, int encaissement, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT TOP (1) c.Abrege, c.Nom, c.Prenom, e.ENCMT_COMMENTAIRE FROM rec.Client AS c INNER JOIN v2.VENTILATION AS v ON v.VENTI_ID_CLIEN = c.Id
            INNER JOIN v2.ENCAISSEMENT AS e ON e.ENCMT_ID_ENCMT = v.VENTI_ID_ENCMT WHERE v.VENTI_ID_ENCMT = @e
            """, ct, new SqlParameter("@e", encaissement));
        if (!await r.ReadAsync(ct)) return "";
        return FormeLigne.Texte(r, "Abrege").Trim() == "DGREFFE" ? " - " + FormeLigne.Texte(r, "ENCMT_COMMENTAIRE")
            : " - " + (FormeLigne.Texte(r, "Nom") + " " + FormeLigne.Texte(r, "Prenom")).Trim();   // le blanc : RigMetier\Facture\Comptabilisation.cs:191, qui passe les pièces depuis août 2024
    }
}

/// <summary>« Rapprochement bancaire » (PROC_ETAT_RAPPROCHEMENT) : pointer, dépointer, éditer l'état de rapprochement (voir l'en-tête).</summary>
internal sealed class EcrivainRapprochementBancaire : IEcrivainEcran
{
    public string Procedure => "PROC_ETAT_RAPPROCHEMENT";
    public string Ecran => "Rapprochement bancaire";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir, TypeGeste.Ajouter];

    internal const string Pointer = "Pointer", Depointer = "Dépointer", Editer = "Éditer l'état de rapprochement";
    internal const string ParamReference = "Référence de pointage", ParamDate = "Date de pointage", ParamSolde = "Solde en banque", ParamSens = "Sens du solde";

    private sealed record LigneLue_(long Id, string Compte, string Exercice, string EtatExercice, decimal Debit, decimal Credit, string? Reference);

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        // « Pointer par fichier » : le geste de la liste sans ligne cochée (GesteAjout, PointageFichierV2).
        if (geste.Demande.Type == TypeGeste.Ajouter || geste.Demande.Nom == PointageFichierV2.Geste) return await PointageFichierV2.JouerAsync(geste, ct);
        var nom = geste.Demande.Nom ?? Pointer;
        if (nom is not (Pointer or Depointer or Editer)) return IssueGeste.Refuser($"Geste « {nom} » inconnu du rapprochement : {Pointer}, {Depointer} ou {Editer}.");
        var ids = new List<long>();
        foreach (var id in geste.Demande.Ids)
            if (long.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var n)) ids.Add(n);
            else return IssueGeste.Refuser("Une écriture cochée ne se lit pas : relisez la liste.");
        if (ids.Count == 0) return IssueGeste.Refuser(nom == Editer ? "Cochez une écriture du compte à éditer." : "Aucune écriture n'est sélectionnée dans la liste.");
        var lignes = new List<LigneLue_>();
        await using (var r = await geste.LireAsync($"""
            SELECT l.CLECR_ID_LIGNE_ECRITURE, l.CLECR_NUMERO_COMPTE, l.CLECR_CODE_EXERCICE, e.CEXER_ETAT_COMPTABLE, l.CLECR_DEBIT, l.CLECR_CREDIT, l.CLECR_REFERENCE_POINTAGE
            FROM v2.COMPTA_LIGNE_ECRITURE AS l WITH (UPDLOCK) LEFT JOIN v2.COMPTA_EXERCICE AS e ON e.CEXER_CODE_EXERCICE = l.CLECR_CODE_EXERCICE
            WHERE l.CLECR_ID_LIGNE_ECRITURE IN ({string.Join(", ", ids.Distinct())})
            """, ct))
            while (await r.ReadAsync(ct))
                lignes.Add(new LigneLue_(Convert.ToInt64(r.GetValue(0), CultureInfo.InvariantCulture), FormeLigne.Texte(r, "CLECR_NUMERO_COMPTE").Trim(),
                    FormeLigne.Texte(r, "CLECR_CODE_EXERCICE").Trim(), FormeLigne.Texte(r, "CEXER_ETAT_COMPTABLE").Trim(),
                    CriteresConsultation.Decimal(r, "CLECR_DEBIT") ?? 0m, CriteresConsultation.Decimal(r, "CLECR_CREDIT") ?? 0m,
                    FormeLigne.Texte(r, "CLECR_REFERENCE_POINTAGE") is { Length: > 0 } rf ? rf : null));
        var erreurs = new List<ChampEnErreur>();
        foreach (var id in ids.Distinct().Where(i => lignes.All(l => l.Id != i)))
            erreurs.Add(IssueGeste.Ligne(id.ToString(CultureInfo.InvariantCulture), "Cette écriture n'existe plus : relisez la liste."));
        // Un rapprochement porte sur UN compte de banque (cboBanqueERB) : les lignes cochées sont celles de l'écran.
        var comptes = lignes.Select(l => l.Compte).Distinct(StringComparer.Ordinal).ToList();
        if (comptes.Count > 1) return IssueGeste.Refuser("Les écritures cochées portent sur plusieurs comptes : un rapprochement porte sur un compte de banque à la fois.");
        if (comptes.Count == 0) return IssueGeste.Refuser(erreurs[0].Message, erreurs);
        var compte = comptes[0];
        if (!compte.StartsWith('5')) return IssueGeste.Refuser($"Le compte {compte} n'est pas un compte de banque (classe 5) : il ne se rapproche pas.");
        return nom == Editer ? await EditerAsync(geste, compte, lignes[0].Exercice, ct) : await PointerAsync(geste, compte, lignes, nom == Pointer, erreurs, ct);
    }

    private static async Task<IssueGeste> PointerAsync(GesteEnCours geste, string compte, List<LigneLue_> lignes, bool pointer, List<ChampEnErreur> erreurs,
                                                       CancellationToken ct)
    {
        // lvwEcritures_DblClick (:1233-1298) : la référence de pointage, et le solde de début de relevé la première fois.
        var reference = DemandeClotureeV2.Saisi(geste, ParamReference) ?? "";
        if (pointer && reference.Length == 0) return IssueGeste.Refuser(new ChampEnErreur(ParamReference, "Référence de pointage absente."));
        if (reference.Length > 255) return IssueGeste.Refuser(new ChampEnErreur(ParamReference, "La référence de pointage compte 255 caractères au plus."));
        decimal? solde = null;
        await using (var r = await geste.LireAsync("SELECT CCPTE_SOLDE_EN_BANQUE FROM v2.COMPTA_COMPTE WITH (UPDLOCK) WHERE CCPTE_NUMERO_COMPTE = @c", ct, new SqlParameter("@c", compte)))
            if (await r.ReadAsync(ct)) solde = CriteresConsultation.Decimal(r, "CCPTE_SOLDE_EN_BANQUE");
        var soldeSaisi = DemandeClotureeV2.Saisi(geste, ParamSolde);
        if (soldeSaisi is { Length: > 0 })
        {
            if (CriteresConsultation.Montant(soldeSaisi) is not { } m || m < 0) return IssueGeste.Refuser(new ChampEnErreur(ParamSolde, "Le solde en banque est un montant positif ; son sens se choisit."));
            var debit = (DemandeClotureeV2.Saisi(geste, ParamSens) ?? "Crédit").StartsWith("D", StringComparison.OrdinalIgnoreCase);
            solde = debit ? -m : m;
        }
        else if (solde is null)
            return IssueGeste.Refuser(new ChampEnErreur(ParamSolde,
                $"C'est la première fois que vous utilisez l'état de rapprochement pour ce compte de banque ({compte}). Saisissez le solde de DEBUT de relevé dans la case solde en banque."));
        var datePointage = CriteresConsultation.Date(DemandeClotureeV2.Saisi(geste, ParamDate)) is { } dp ? dp.Date + geste.Maintenant.TimeOfDay : geste.Maintenant;
        var retenues = new List<LigneLue_>();
        foreach (var l in lignes)
        {
            var cle = l.Id.ToString(CultureInfo.InvariantCulture);
            // L'exercice de la liste de RIG v2 est ouvert (Form_Load :716-760).
            if (l.EtatExercice != ComptaGenerale.Ouvert) erreurs.Add(IssueGeste.Ligne(cle, $"L'exercice {l.Exercice} n'est pas ouvert : ses écritures ne se pointent plus."));
            else if (pointer && l.Reference is not null) erreurs.Add(IssueGeste.Ligne(cle, $"Cette écriture est déjà pointée ({l.Reference})."));
            else if (!pointer && l.Reference is null) erreurs.Add(IssueGeste.Ligne(cle, "Cette écriture n'est pas pointée."));
            else retenues.Add(l);
        }
        if (retenues.Count == 0) return IssueGeste.Refuser(erreurs.Count == 1 ? erreurs[0].Message : "Aucune écriture cochée ne peut être traitée.", erreurs);
        // RafraichitMontantDuBas (:836-925) : le solde en banque, moins le débit et plus le crédit de chaque ligne pointée (l'inverse pour une ligne
        // dépointée) ; négatif = au débit. cmdValider_Click (:601-668) écrit les lignes, puis CCPTE_SOLDE_EN_BANQUE.
        var nouveauSolde = solde!.Value + (pointer ? 1 : -1) * retenues.Sum(l => l.Credit - l.Debit);
        var traces = new List<TraceGeste>();
        foreach (var l in retenues)
        {
            await geste.EcrireAsync("UPDATE v2.COMPTA_LIGNE_ECRITURE SET CLECR_REFERENCE_POINTAGE = @ref, CLECR_DATE_POINTAGE = @date WHERE CLECR_ID_LIGNE_ECRITURE = @id", ct,
                new SqlParameter("@ref", pointer ? reference : DBNull.Value), new SqlParameter("@date", pointer ? datePointage : DBNull.Value), new SqlParameter("@id", l.Id));
            traces.Add(new TraceGeste("facture", $"l'écriture n° {l.Id} du compte {compte}", l.Id.ToString(CultureInfo.InvariantCulture), "a modifie",
                new { Pointage = l.Reference }, new { Pointage = pointer ? reference : null, Date = pointer ? datePointage : (DateTime?)null }));
        }
        await geste.EcrireAsync("UPDATE v2.COMPTA_COMPTE SET CCPTE_SOLDE_EN_BANQUE = @solde WHERE CCPTE_NUMERO_COMPTE = @c", ct,
            new SqlParameter("@solde", decimal.Round(nouveauSolde, 2)), new SqlParameter("@c", compte));
        var sens = nouveauSolde < 0 ? "D" : "C";
        return new IssueGeste.Fait($"{retenues.Count} écriture{(retenues.Count > 1 ? "s" : "")} {(pointer ? $"pointée{(retenues.Count > 1 ? "s" : "")} ({reference})" : $"dépointée{(retenues.Count > 1 ? "s" : "")}")} " +
                                   $"sur le compte {compte} ; solde en banque : {ComptaGenerale.Euros(Math.Abs(nouveauSolde))} {sens}." +
                                   (erreurs.Count > 0 ? $" {erreurs.Count} écriture{(erreurs.Count > 1 ? "s" : "")} refusée{(erreurs.Count > 1 ? "s" : "")}, en rouge." : ""),
            [.. traces], [.. retenues.Select(l => l.Id.ToString(CultureInfo.InvariantCulture))]) { Erreurs = [.. erreurs] };
    }

    /// <summary>cmdEdition_Click (:151-295) : l'état de rapprochement à la date de pointage -- les écritures du compte non pointées à cette date,
    /// avec le solde comptable et le solde du relevé (Expresso_ERB.rpt, « ETAT DE RAPPROCHEMENT » « COMPTE n : libellé »).</summary>
    private static async Task<IssueGeste> EditerAsync(GesteEnCours geste, string compte, string exercice, CancellationToken ct)
    {
        var dateEdition = CriteresConsultation.Date(DemandeClotureeV2.Saisi(geste, ParamDate)) is { } d ? d.Date.AddDays(1).AddSeconds(-1) : geste.Maintenant;
        string libelle = "";
        decimal soldeBanque = 0m;
        await using (var r = await geste.LireAsync("SELECT CCPTE_LIBELLE, CCPTE_SOLDE_EN_BANQUE FROM v2.COMPTA_COMPTE WHERE CCPTE_NUMERO_COMPTE = @c", ct, new SqlParameter("@c", compte)))
            if (await r.ReadAsync(ct)) { libelle = FormeLigne.Texte(r, "CCPTE_LIBELLE"); soldeBanque = CriteresConsultation.Decimal(r, "CCPTE_SOLDE_EN_BANQUE") ?? 0m; }
        // GetSoldeCompte (:955-1010) : crédit - débit de l'exercice jusqu'à la date, hors journal CLOTURE.
        decimal soldeComptable = 0m;
        int n;
        await using (var r = await geste.LireAsync("""
            SELECT ISNULL(SUM(ISNULL(CLECR_CREDIT, 0) - ISNULL(CLECR_DEBIT, 0)), 0) FROM v2.COMPTA_LIGNE_ECRITURE
            WHERE CLECR_NUMERO_COMPTE = @c AND CLECR_CODE_EXERCICE = @e AND CLECR_CODE_JOURNAL <> 'CLOTURE' AND CLECR_DATE_COMPTABLE <= @d
            """, ct, new SqlParameter("@c", compte), new SqlParameter("@e", exercice), new SqlParameter("@d", dateEdition)))
            if (await r.ReadAsync(ct)) soldeComptable = Convert.ToDecimal(r.GetValue(0), CultureInfo.InvariantCulture);
        var filtre = $"CLECR_NUMERO_COMPTE = '{compte.Replace("'", "''", StringComparison.Ordinal)}' AND CLECR_CODE_JOURNAL <> 'CLOTURE' " +
                     $"AND CLECR_CODE_EXERCICE = '{exercice.Replace("'", "''", StringComparison.Ordinal)}' " +
                     $"AND ISNULL(CLECR_DATE_ORIGINE, CLECR_DATE_COMPTABLE) <= '{dateEdition:yyyy-MM-dd HH:mm:ss}' AND CLECR_DATE_CREATION <= '{dateEdition:yyyy-MM-dd HH:mm:ss}' " +
                     $"AND (CLECR_DATE_POINTAGE > '{dateEdition:yyyy-MM-dd HH:mm:ss}' OR CLECR_DATE_POINTAGE IS NULL)";
        await using (var r = await geste.LireAsync($"SELECT COUNT(*) FROM v2.COMPTA_LIGNE_ECRITURE WHERE {filtre}", ct))
            n = await r.ReadAsync(ct) ? r.GetInt32(0) : 0;
        var montantSql = (decimal m) => m.ToString("0.00", CultureInfo.InvariantCulture);
        var requete = $"SELECT {montantSql(soldeComptable)} AS SoldeCompta, CLECR_NUMERO_PIECE, ISNULL(CLECR_DATE_ORIGINE, CLECR_DATE_COMPTABLE) AS DateRecup, CLECR_REFERENCE, " +
                      $"CLECR_LIBELLE, CLECR_DEBIT, CLECR_CREDIT, CLECR_REFERENCE_POINTAGE, CLECR_ID_LIGNE_ECRITURE, {montantSql(soldeBanque)} AS SoldeReleve, CLECR_DATE_POINTAGE, " +
                      $"'{dateEdition:yyyy-MM-dd HH:mm:ss}' AS DateArret FROM COMPTA_LIGNE_ECRITURE WHERE {filtre} ORDER BY DateRecup, CLECR_NUMERO_PIECE, CLECR_ID_LIGNE_ECRITURE";
        var titre = $"ETAT DE RAPPROCHEMENT\nCOMPTE {compte} : {libelle}";
        var (id, edition) = await EncaissementsExpresso.PoserEditionAsync(geste,
            new EditionsEtatsV2.Etat("ETAT_RAPPROCHEMENT", titre, "Expresso_ERB.rpt", requete, n, soldeComptable,
                new Dictionary<string, decimal> { ["SOLDE_RELEVE"] = soldeBanque }), "", ct);
        return new IssueGeste.Fait($"L'état de rapprochement du compte {compte} au {FormeLigne.Date(dateEdition)} ({n} écriture{(n > 1 ? "s" : "")} non pointée{(n > 1 ? "s" : "")}) est dans la file des éditions.",
            [new TraceGeste("demande", $"l'état de rapprochement du compte {compte}", id.ToString(CultureInfo.InvariantCulture), "a cree", null,
                new { Titre = titre, Ecritures = n, SoldeComptable = soldeComptable, SoldeReleve = soldeBanque })], []) { Editions = [edition] };
    }
}

/// <summary>« Clôture des journaux » (PROC_CLOTJOURNAUX) : figer les écritures d'un journal pour un mois (cmdFiger_Click :43-82).</summary>
internal sealed class EcrivainClotureJournaux : IEcrivainEcran
{
    public string Procedure => "PROC_CLOTJOURNAUX";
    public string Ecran => "Clôture des journaux";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    internal const string Cloturer = "Clôturer les périodes";

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (geste.Demande.Nom is not (null or Cloturer)) return IssueGeste.Refuser($"Geste « {geste.Demande.Nom} » inconnu de la clôture des journaux : {Cloturer}.");
        // « Veuillez sélectionner au moins une période. » (:52-56).
        if (geste.Demande.Ids.Length == 0) return IssueGeste.Refuser("Veuillez sélectionner au moins une période.");
        var erreurs = new List<ChampEnErreur>();
        var traces = new List<TraceGeste>();
        var faits = new List<string>();
        foreach (var id in geste.Demande.Ids.Distinct(StringComparer.Ordinal))
        {
            var parts = id.Split('|');
            if (parts.Length != 2 || !DateTime.TryParseExact(parts[1], "yyyy-MM", CultureInfo.InvariantCulture, DateTimeStyles.None, out var mois))
            { erreurs.Add(IssueGeste.Ligne(id, "Cette période ne se lit pas : relisez la liste.")); continue; }
            var journal = parts[0];
            DateTime? sommeil = null;
            var existe = false;
            await using (var r = await geste.LireAsync("SELECT CJOUR_DATE_SOMMEIL FROM v2.COMPTA_JOURNAL WHERE CJOUR_CODE_JOURNAL = @j", ct, new SqlParameter("@j", journal)))
                if (await r.ReadAsync(ct)) { existe = true; sommeil = FormeLigne.DateDe(r, "CJOUR_DATE_SOMMEIL"); }
            if (!existe || sommeil is not null) { erreurs.Add(IssueGeste.Ligne(id, $"Le journal {journal} n'est plus actif : relisez la liste.")); continue; }
            var (debut, fin) = ComptaGenerale.BornesMois(mois);
            // CLECR_DATE_COMPTABLE BETWEEN CDSup(1er du mois) AND CDInf(dernier jour du mois) : de 00:00:00 à 23:59:59.
            var figees = await geste.EcrireAsync("""
                UPDATE v2.COMPTA_LIGNE_ECRITURE SET CLECR_MODIFIABLE = 0
                WHERE CLECR_CODE_JOURNAL = @j AND CLECR_DATE_COMPTABLE BETWEEN @du AND @au AND CLECR_MODIFIABLE = 1
                """, ct, new SqlParameter("@j", journal), new SqlParameter("@du", debut), new SqlParameter("@au", fin.AddDays(1).AddSeconds(-1)));
            if (figees == 0) { erreurs.Add(IssueGeste.Ligne(id, "Cette période n'a plus d'écriture modifiable : relisez la liste.")); continue; }
            traces.Add(new TraceGeste("facture", $"le journal {journal} de {ComptaGenerale.Mois(mois)}", id, "a valide", null, new { Journal = journal, Mois = mois.ToString("yyyy-MM", CultureInfo.InvariantCulture), Ecritures = figees }));
            faits.Add($"{journal} · {ComptaGenerale.Mois(mois)} ({figees} écriture{(figees > 1 ? "s" : "")})");
        }
        if (faits.Count == 0) return IssueGeste.Refuser(erreurs.Count == 1 ? erreurs[0].Message : "Aucune période cochée ne peut être clôturée.", erreurs);
        return new IssueGeste.Fait("Clôturé : " + string.Join(" ; ", faits) + ". Ces écritures ne sont plus modifiables." +
                                   (erreurs.Count > 0 ? $" {erreurs.Count} période{(erreurs.Count > 1 ? "s" : "")} refusée{(erreurs.Count > 1 ? "s" : "")}, en rouge." : ""),
            [.. traces], [.. traces.Select(t => t.IdObjet!)]) { Erreurs = [.. erreurs] };
    }
}

/// <summary>« Éditions comptables » (PROC_COMPTA_EDIT) : le journal des écritures, le grand livre ou la balance, posés dans la file des éditions.</summary>
internal sealed class EcrivainEditionsComptables : IEcrivainEcran
{
    public string Procedure => "PROC_COMPTA_EDIT";
    public string Ecran => "Éditions comptables";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    internal const string Visualiser = "Visualiser";

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (geste.Demande.Nom is not (null or Visualiser)) return IssueGeste.Refuser($"Geste « {geste.Demande.Nom} » inconnu des éditions comptables : {Visualiser}.");
        string? Valeur(string libelle) => DemandeClotureeV2.Saisi(geste, libelle);
        var edition = Valeur(LecteurEditionsComptables.ParamEdition) is { Length: > 0 } e ? e : LecteurEditionsComptables.Balance;
        if (edition is not (LecteurEditionsComptables.Journal or LecteurEditionsComptables.GrandLivre or LecteurEditionsComptables.Balance))
            return IssueGeste.Refuser(new ChampEnErreur(LecteurEditionsComptables.ParamEdition,
                $"L'édition est « {LecteurEditionsComptables.Journal} », « {LecteurEditionsComptables.GrandLivre} » ou « {LecteurEditionsComptables.Balance} »."));
        var (c, refus, champ) = LecteurEditionsComptables.CriteresDe(await ComptaGenerale.ExercicesAsync(geste, ct), Valeur, geste.Maintenant);
        if (c is null) return IssueGeste.Refuser(new ChampEnErreur(champ!, refus!));
        var journal = edition == LecteurEditionsComptables.Journal;
        // La requête de l'état, celle de RIG v2 (m_ImprJournal :589-604, m_ImprBalance :1478-1490, m_ImprGrandLivre), sur les critères saisis.
        var filtre = $"CLECR_CODE_EXERCICE = '{Sql(c.Exercice.Code)}' AND CLECR_DATE_COMPTABLE BETWEEN '{c.Du:yyyy-MM-dd} 00:00:00' AND '{c.Au:yyyy-MM-dd} 23:59:59'" +
                     (journal ? "" : " AND CLECR_CODE_JOURNAL <> 'CLOTURE'") +
                     (c.Journaux.Length > 0 ? $" AND CLECR_CODE_JOURNAL IN ({string.Join(",", c.Journaux.Select(j => $"'{Sql(j)}'"))})" : "") +
                     (c.Comptes.Length > 0 ? " AND (" + string.Join(" OR ", c.Comptes.Select(x => $"CLECR_NUMERO_COMPTE LIKE '{Sql(x)}%'")) + ")" : "");
        int n;
        decimal debit;
        string? libelleJournal = null;
        await using (var r = await geste.LireAsync($"""
            SELECT COUNT(*), ISNULL(SUM(ISNULL(CLECR_DEBIT, 0)), 0), MIN(j.CJOUR_LIBELLE), COUNT(DISTINCT CLECR_CODE_JOURNAL)
            FROM v2.COMPTA_LIGNE_ECRITURE INNER JOIN v2.COMPTA_JOURNAL AS j ON j.CJOUR_CODE_JOURNAL = CLECR_CODE_JOURNAL
            INNER JOIN v2.COMPTA_COMPTE AS cp ON cp.CCPTE_NUMERO_COMPTE = CLECR_NUMERO_COMPTE WHERE {filtre}
            """, ct))
        {
            await r.ReadAsync(ct);
            n = r.GetInt32(0);
            debit = Convert.ToDecimal(r.GetValue(1), CultureInfo.InvariantCulture);
            if (r.GetInt32(3) == 1) libelleJournal = r.IsDBNull(2) ? null : r.GetString(2);
        }
        if (n == 0) return IssueGeste.Refuser("Aucune écriture correspondant à vos critères n'a été trouvée. L'édition est annulée.");
        string Jour(DateTime d) => d.ToString("dd MMMM yyyy", ComptaGenerale.Francais);
        var exercice = c.Exercice.Libelle.Length > 0 ? c.Exercice.Libelle : c.Exercice.Code;
        var comptes = c.Comptes.Length > 0 ? "\r\n(" + string.Join(" / ", c.Comptes) + ")" : "";
        var (titre, rpt, select) = edition switch
        {
            LecteurEditionsComptables.Journal => ("JOURNAL DES ECRITURES" + (c.Journaux.Length == 1 && libelleJournal is not null ? $" ({libelleJournal})" : "") +
                                                  $"\r\ndu {Jour(c.Du)} au {Jour(c.Au)}\r\nExercice : {exercice}", "Expresso_Compta_Journal.rpt",
                "SELECT CLECR_ID_LIGNE_ECRITURE, CLECR_NUMERO_PIECE, CLECR_DATE_COMPTABLE, CLECR_NUMERO_COMPTE, CLECR_REFERENCE, CLECR_LIBELLE, CLECR_DEBIT, CLECR_CREDIT, " +
                "CLECR_CODE_JOURNAL, CJOUR_LIBELLE, CLECR_CODE_EXERCICE, CEXER_LIBELLE FROM COMPTA_LIGNE_ECRITURE INNER JOIN COMPTA_JOURNAL ON CLECR_CODE_JOURNAL = CJOUR_CODE_JOURNAL " +
                $"INNER JOIN COMPTA_EXERCICE ON CLECR_CODE_EXERCICE = CEXER_CODE_EXERCICE WHERE {filtre} ORDER BY CLECR_CODE_JOURNAL, CLECR_DATE_COMPTABLE, CLECR_NUMERO_PIECE"),
            LecteurEditionsComptables.GrandLivre => ($"GRAND LIVRE DES COMPTES\r\ndu {c.Du:dd/MM/yyyy} au {c.Au:dd/MM/yyyy}\r\nExercice : {exercice}{comptes}", "Expresso_Compta_GrandLivre.rpt",
                "SELECT CLECR_ID_LIGNE_ECRITURE, CLECR_NUMERO_PIECE, CLECR_DATE_COMPTABLE, CLECR_NUMERO_COMPTE, CCPTE_LIBELLE, CLECR_REFERENCE, CLECR_LIBELLE, CLECR_DEBIT, CLECR_CREDIT, " +
                "CLECR_CODE_JOURNAL, CJOUR_LIBELLE, CLECR_CODE_EXERCICE, CEXER_LIBELLE FROM COMPTA_LIGNE_ECRITURE INNER JOIN COMPTA_JOURNAL ON CLECR_CODE_JOURNAL = CJOUR_CODE_JOURNAL " +
                "INNER JOIN COMPTA_EXERCICE ON CLECR_CODE_EXERCICE = CEXER_CODE_EXERCICE INNER JOIN COMPTA_COMPTE ON CLECR_NUMERO_COMPTE = CCPTE_NUMERO_COMPTE " +
                $"WHERE {filtre} ORDER BY CLECR_NUMERO_COMPTE, CLECR_DATE_COMPTABLE, CLECR_NUMERO_PIECE"),
            _ => ($"BALANCE GENERALE\r\n du {Jour(c.Du)} au {Jour(c.Au)}\r\nExercice : {exercice}{comptes}", "Expresso_Compta_Balance.rpt",
                "SELECT CLECR_ID_LIGNE_ECRITURE, CLECR_NUMERO_PIECE, CLECR_DATE_COMPTABLE, CLECR_NUMERO_COMPTE, CCPTE_LIBELLE, CLECR_REFERENCE, CLECR_LIBELLE, CLECR_DEBIT, CLECR_CREDIT, " +
                "CLECR_CODE_JOURNAL, CJOUR_LIBELLE, CLECR_CODE_EXERCICE, CEXER_LIBELLE, LEFT(CLECR_NUMERO_COMPTE, 1) AS Classe FROM COMPTA_LIGNE_ECRITURE " +
                "INNER JOIN COMPTA_JOURNAL ON CLECR_CODE_JOURNAL = CJOUR_CODE_JOURNAL INNER JOIN COMPTA_EXERCICE ON CLECR_CODE_EXERCICE = CEXER_CODE_EXERCICE " +
                $"INNER JOIN COMPTA_COMPTE ON CLECR_NUMERO_COMPTE = CCPTE_NUMERO_COMPTE WHERE {filtre} ORDER BY CLECR_NUMERO_COMPTE"),
        };
        var (id, poseeEdition) = await EncaissementsExpresso.PoserEditionAsync(geste, new EditionsEtatsV2.Etat("COMPTA_EDIT", titre, rpt, select, n, debit), "", ct);
        return new IssueGeste.Fait($"{edition} ({n} écriture{(n > 1 ? "s" : "")}, exercice {c.Exercice.Code}, du {FormeLigne.Date(c.Du)} au {FormeLigne.Date(c.Au)}) : dans la file des éditions.",
            [new TraceGeste("demande", $"l'édition « {edition} »", id.ToString(CultureInfo.InvariantCulture), "a cree", null,
                new { Edition = edition, Exercice = c.Exercice.Code, Du = c.Du, Au = c.Au, Ecritures = n, Debit = debit })], []) { Editions = [poseeEdition] };
    }

    private static string Sql(string s) => s.Replace("'", "''", StringComparison.Ordinal);
}

/// <summary>
/// « Comptabilisation des journées » (PROC_FIGER_EXP) : figer les factures et les encaissements des journées cochées, et transférer en
/// comptabilité les factures du jour d'un greffe en SELARL. Source : FrmComptabilisation.frm, cmdValider_Click (:120-150 : « Aucune période n'est
/// sélectionnée dans la liste. »), LancerCompta (:156-300 : m_verifierCompta, les affaires en cours qui arrêtent tout et FrmBloquageCompta, puis
/// ComptabiliserPeriode journée par journée) ; COMPTABILISATION.cls (RIG_CliSerL_FactMet), ComptabiliserPeriode (:14-92) et
/// m_TransfererFactureEnCompta (:93-296), m_MouvementerCompte (:297-332). Comparé à RIG_DEV le 10/12/2026 (chef du plan, lot23.txt) : la pièce
/// « Transfert auto. factures du 31/01/2026 » au journal TVA, 41100000 D « TTC facturé », 70600003 C « Emoluments facturés31/01/2026 » (un
/// blanc en tête), 44580000 C « TVA facturée », non modifiables, datées du jour à 00:00.
/// </summary>
internal sealed class EcrivainComptabilisationJournees : IEcrivainEcran
{
    public string Procedure => "PROC_FIGER_EXP";
    public string Ecran => "Comptabilisation des journées";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    internal const string Comptabiliser = "Comptabiliser";

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (geste.Demande.Nom is not (null or Comptabiliser)) return IssueGeste.Refuser($"Geste « {geste.Demande.Nom} » inconnu de la comptabilisation : {Comptabiliser}.");
        var cochees = new SortedSet<DateTime>();
        foreach (var id in geste.Demande.Ids)
            if (DateTime.TryParseExact(id, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var jour)) cochees.Add(jour.Date);
            else return IssueGeste.Refuser($"Journée illisible : « {id} » (aaaa-mm-jj attendu).");
        // cmdValider_Click (:126-133).
        if (cochees.Count == 0) return IssueGeste.Refuser("Aucune période n'est sélectionnée dans la liste. Sélectionnez au moins une période.");

        var lecture = new LectureJournees((sql, p) => geste.LireAsync(sql, ct, p));
        var tresorerie = await lecture.TresorerieAsync();
        var journees = await lecture.JourneesAsync(geste.Maintenant, tresorerie);
        var erreurs = new List<ChampEnErreur>();
        foreach (var jour in cochees.Where(j => journees.All(x => x.Jour != j)))
            erreurs.Add(IssueGeste.Ligne(LectureJournees.Id(jour), "Cette journée n'a plus rien à comptabiliser : relisez la liste."));
        // m_verifierCompta (:400-420) : une journée cochée dont une journée PRÉCÉDENTE de la liste ne l'est pas -- rien n'est comptabilisé.
        for (var i = 0; i < journees.Count; i++)
        {
            if (!cochees.Contains(journees[i].Jour)) continue;
            var avant = journees.Take(i).LastOrDefault(j => !cochees.Contains(j.Jour));
            if (avant is null) continue;
            erreurs.Add(IssueGeste.Ligne(LectureJournees.Id(journees[i].Jour),
                $"Vous avez demandé la comptabilisation de la journée du {journees[i].Jour:dd-MM-yyyy}. Mais la journée du {avant.Jour:dd-MM-yyyy} n'est pas " +
                "encore comptabilisée ! Comptabilisez d'abord toutes les périodes précédentes."));
            break;
        }
        if (erreurs.Count > 0) return IssueGeste.Refuser(erreurs.Count == 1 ? erreurs[0].Message : "Rien n'est comptabilisé : les journées en rouge ne se comptabilisent pas.", erreurs);

        // LancerCompta (:177-235) : une affaire en cours sur une journée cochée arrête TOUT, et FrmBloquageCompta les nomme.
        var blocages = (await lecture.BlocagesAsync(cochees.Min, cochees.Max, tresorerie)).Where(b => cochees.Contains(b.Jour)).ToList();
        if (blocages.Count > 0)
        {
            foreach (var parJour in blocages.GroupBy(b => b.Jour))
            {
                var affaires = new List<string>();
                foreach (var b in parJour) affaires.Add(await lecture.AffaireAsync(b));
                erreurs.Add(IssueGeste.Ligne(LectureJournees.Id(parJour.Key),
                    $"Affaires bloquant la comptabilisation de la journée du {parJour.Key:dd-MM-yyyy} : {string.Join(" ; ", affaires)}."));
            }
            return IssueGeste.Refuser(LectureJournees.Rappel, erreurs);
        }
        // LancerCompta (:259-262) : GererCasSpecialSELARL, propre au greffe 5902 en trésorerie, avant chaque journée.
        var selarl5902 = tresorerie && (await BodaccV2.CodeGreffeAsync(geste, ct))?.Trim() == "5902";

        var typeCompta = tresorerie ? Convert.ToString(await DemandeClotureeV2.ParametreGreffeAsync(geste, "GRPAR_COMPTA_TYPE_COMPTA", ct), CultureInfo.InvariantCulture)?.Trim() : null;
        var traces = new List<TraceGeste>();
        var faits = new List<string>();
        foreach (var jour in cochees)
        {
            var cle = LectureJournees.Id(jour);
            int? piece = null;
            string? journal = null;
            var piecesSelarl = new List<int>();
            if (selarl5902)
            {
                var (pieces, refusSelarl) = await CasSpecialSelarlAsync(geste, jour, ct);
                if (refusSelarl is not null)
                {
                    // ÉCART NOMMÉ (contrôle) : RIG v2 affiche « Le traitement est interrompu », sort de GererCasSpecialSELARL (Exit Sub, :316) et
                    // comptabilise QUAND MÊME la journée (LancerCompta :263) -- ses factures sortent du cas et leur pièce SELARL n'est jamais passée.
                    // La V3 laisse la journée et les suivantes en rouge, non comptabilisées : l'exercice ouvert, la pièce se passe.
                    erreurs.Add(IssueGeste.Ligne(cle, refusSelarl));
                    foreach (var suivante in cochees.Where(d => d > jour))
                        erreurs.Add(IssueGeste.Ligne(LectureJournees.Id(suivante), $"Non comptabilisée : la journée du {jour:dd-MM-yyyy} a échoué."));
                    break;
                }
                piecesSelarl.AddRange(pieces);
            }
            // ComptabiliserPeriode (:30-38) : en trésorerie SELARL, le transfert des factures du jour d'abord.
            if (typeCompta == "SELARL")
            {
                var (p, j, refus) = await TransfererFacturesAsync(geste, jour, ct);
                if (refus is not null)
                {
                    // L'erreur remonte à LancerCompta (ErrHandler :302-313) : les journées suivantes ne sont pas faites.
                    erreurs.Add(IssueGeste.Ligne(cle, "Une erreur inattendue s'est produite : " + refus));
                    foreach (var suivante in cochees.Where(d => d > jour))
                        erreurs.Add(IssueGeste.Ligne(LectureJournees.Id(suivante), $"Non comptabilisée : la journée du {jour:dd-MM-yyyy} a échoué."));
                    break;
                }
                (piece, journal) = (p, j);
            }
            var (factures, encaissements) = await FigerAsync(geste, jour, tresorerie, ct);
            traces.Add(new TraceGeste("facture", $"la journée du {jour:dd/MM/yyyy}", cle, "a valide", null,
                new { Journee = jour, Factures = factures, Encaissements = encaissements, Tresorerie = tresorerie, TypeCompta = typeCompta, Journal = journal, Piece = piece,
                      PiecesSelarl = piecesSelarl }));
            faits.Add($"journée du {jour:dd-MM-yyyy} : {factures} facture{(factures > 1 ? "s" : "")}, {encaissements} encaissement{(encaissements > 1 ? "s" : "")}" +
                      (piece is { } n ? $", pièce n° {n} au journal {journal}" : "") +
                      (piecesSelarl.Count > 0 ? $", transfert SELARL : pièce{(piecesSelarl.Count > 1 ? "s" : "")} n° {string.Join(", ", piecesSelarl)} au journal OD" : ""));
        }
        if (faits.Count == 0) return IssueGeste.Refuser(erreurs.Count == 1 ? erreurs[0].Message : "Aucune journée cochée n'est comptabilisée.", erreurs);
        return new IssueGeste.Fait("Comptabilisé : " + string.Join(" ; ", faits) + "." +
                                   (erreurs.Count > 0 ? $" {erreurs.Count} journée{(erreurs.Count > 1 ? "s" : "")} non comptabilisée{(erreurs.Count > 1 ? "s" : "")}, en rouge." : ""),
            [.. traces], [.. traces.Select(t => t.IdObjet!)]) { Erreurs = [.. erreurs] };
    }

    /// <summary>ComptabiliserPeriode (COMPTABILISATION.cls:39-73) : fige les factures créées le <paramref name="jour"/> et ses encaissements, à maintenant ; rend leur nombre.
    /// Partagé avec la facturation de nuit (Exploitation/FacturationDeNuit.cs), qui appelle la même méthode que l'écran dans RIG v2.</summary>
    internal static async Task<(int Factures, int Encaissements)> FigerAsync(GesteEnCours geste, DateTime jour, bool tresorerie, CancellationToken ct)
    {
        var (debut, fin) = (jour, jour.AddDays(1).AddSeconds(-1));
        var factures = await geste.EcrireAsync("""
            UPDATE v2.FACTURE SET FACTU_DATE_COMPTABILISATION = @maintenant
            WHERE FACTU_DATE_COMPTABILISATION IS NULL AND FACTU_DATE_CREATION <= @fin AND FACTU_DATE_CREATION >= @debut
            """, ct, new SqlParameter("@maintenant", geste.Maintenant), new SqlParameter("@debut", debut), new SqlParameter("@fin", fin));
        // Les encaissements (:44-58) : ceux du jour ; en trésorerie, les REG et PV encaissés au plus tard ce jour.
        var filtre = tresorerie
            ? "ENCMT_DATE_COMPTABILISATION IS NULL AND ENCMT_DATE_ENCAISSEMENT <= @fin AND (ENCMT_MODE_PAIEMENT = 'REG' OR ENCMT_MODE_PAIEMENT = 'PV')"
            : "ENCMT_DATE_COMPTABILISATION IS NULL AND ENCMT_DATE_ENCAISSEMENT <= @fin AND ENCMT_DATE_ENCAISSEMENT >= @debut";
        var ids = new List<int>();
        await using (var r = await geste.LireAsync($"SELECT ENCMT_ID_ENCMT FROM v2.ENCAISSEMENT WITH (UPDLOCK) WHERE {filtre}", ct,
                         new SqlParameter("@debut", debut), new SqlParameter("@fin", fin)))
            while (await r.ReadAsync(ct)) ids.Add(r.GetInt32(0));
        if (ids.Count > 0)
        {
            await geste.EcrireAsync($"UPDATE v2.ENCAISSEMENT SET ENCMT_DATE_COMPTABILISATION = @maintenant WHERE {filtre}", ct,
                new SqlParameter("@maintenant", geste.Maintenant), new SqlParameter("@debut", debut), new SqlParameter("@fin", fin));
            // Le déclencheur NF525 de RIG v2 (AFTER UPDATE) : un encaissement modifié et pas encore signé entre dans la file.
            await SignatureNf525V2.EncaissementsModifiesAsync(geste, [.. ids], ct);
        }
        return (factures, ids.Count);
    }

    /// <summary>La date du passage en SELARL du greffe 5902, écrite en dur dans RIG v2 (FrmComptabilisation.frm:324).</summary>
    internal static readonly DateTime PassageSelarl5902 = new(2020, 4, 16);

    /// <summary>
    /// GererCasSpecialSELARL (FrmComptabilisation.frm:293-420), greffe 5902 en trésorerie : pour chaque affaire d'un client divers (CLIEN_TYPE « D »)
    /// facturée ce <paramref name="jour"/>, encore non comptabilisée, qui avait un trop-perçu avant le passage en SELARL et dont c'est la première
    /// facture depuis, une pièce au journal OD de l'exercice ouvert du jour : 41100000 au crédit du solde, 70600000 au débit de solde / 1,2 et
    /// 44581000 au débit de solde - solde / 1,2 (arrondis à 2 décimales), libellé « Transfert auto. (SELARL) », référence « Affaire N », modifiables.
    /// RIG v2 l'écrit sur une connexion à part ; la V3 l'écrit dans la transaction du geste, avec le reste de la journée.
    /// </summary>
    private static async Task<(List<int> Pieces, string? Refus)> CasSpecialSelarlAsync(GesteEnCours geste, DateTime jour, CancellationToken ct)
    {
        var pieces = new List<int>();
        var finJour = jour.AddDays(1).AddSeconds(-1);
        // (:303-318) : l'exercice OUVERT du jour ; CDInf : la clôture au plus tôt le jour à 23:59:59.
        string? exercice = null;
        await using (var r = await geste.LireAsync("""
            SELECT CEXER_CODE_EXERCICE FROM v2.COMPTA_EXERCICE
            WHERE CEXER_DATE_OUVERTURE <= @jour AND CEXER_DATE_CLOTURE >= @finJour AND CEXER_ETAT_COMPTABLE = 'Ouvert'
            """, ct, new SqlParameter("@jour", jour), new SqlParameter("@finJour", finJour)))
            if (await r.ReadAsync(ct)) exercice = r.GetString(0).Trim();
        if (exercice is null)
            return (pieces, $"Aucun exercice ouvert n'a pu être trouvé au {jour:dd/MM/yyyy}. Le traitement est interrompu. Veuillez vérifier ou ouvrir l'exercice correspondant.");
        // (:322-340) : la requête de RIG v2 (CD = la date à 00:00:00, CDInf = à 23:59:59, CDSup = à 00:00:00) ; CLIENT de RIG v2 est rec.Client
        // dans la base V3 (CLIEN_ID_CLIEN = Id, CLIEN_TYPE = Type).
        var cas = new List<(int Affaire, decimal Solde)>();
        await using (var r = await geste.LireAsync("""
            SELECT DISTINCT myDmnd.DMND_ID_AFFRE,
                   (SELECT ISNULL(SUM(VENTI_MONTANT), 0) FROM v2.VENTILATION WHERE VENTI_DATE_VENTILATION < @selarl AND VENTI_ID_CLIEN = myFact.FACTU_ID_CLIEN
                    AND VENTI_ID_AFFRE = myDmnd.DMND_ID_AFFRE) AS EncaissAvSELARL,
                   (SELECT ISNULL(SUM(SFact.FACTU_MONTANT_TTC), 0) FROM v2.FACTURE AS SFact INNER JOIN v2.DEMANDE AS sDem ON sDem.DMND_NUM_DEMANDE = SFact.FACTU_NUM_DEMANDE
                    WHERE sDem.DMND_ID_AFFRE = myDmnd.DMND_ID_AFFRE AND SFact.FACTU_DATE_CREATION < @selarl AND SFact.FACTU_ID_CLIEN = myFact.FACTU_ID_CLIEN) AS FactAvSELARL
            FROM v2.FACTURE AS myFact INNER JOIN rec.Client AS c ON c.Id = myFact.FACTU_ID_CLIEN
            INNER JOIN v2.DEMANDE AS myDmnd ON myDmnd.DMND_NUM_DEMANDE = myFact.FACTU_NUM_DEMANDE
            WHERE myFact.FACTU_DATE_COMPTABILISATION IS NULL AND myFact.FACTU_DATE_CREATION <= @finJour AND myFact.FACTU_DATE_CREATION >= @jour
              AND c.Type = 'D'
              AND NOT EXISTS (SELECT * FROM v2.ARTICLE_UTILISE INNER JOIN v2.FACTURE AS f2 ON f2.FACTU_NUM_DEMANDE = ARTUT_NUM_DEMANDE
                              WHERE ARTUT_NUMERO_FACTURE IS NOT NULL AND ARTUT_ID_AFFRE = myDmnd.DMND_ID_AFFRE
                                AND f2.FACTU_DATE_CREATION < @jour AND f2.FACTU_DATE_CREATION >= @selarl)
              AND EXISTS (SELECT * FROM v2.VENTILATION WHERE VENTI_DATE_VENTILATION < @selarl AND VENTI_ID_CLIEN = myFact.FACTU_ID_CLIEN
                          AND VENTI_ID_AFFRE = myDmnd.DMND_ID_AFFRE)
            """, ct, new SqlParameter("@selarl", PassageSelarl5902), new SqlParameter("@jour", jour), new SqlParameter("@finJour", finJour)))
            while (await r.ReadAsync(ct))
                cas.Add((Convert.ToInt32(r.GetValue(0), CultureInfo.InvariantCulture),
                         Convert.ToDecimal(r.GetValue(1), CultureInfo.InvariantCulture) - Convert.ToDecimal(r.GetValue(2), CultureInfo.InvariantCulture)));
        const string libelle = "Transfert auto. (SELARL)";
        foreach (var (affaire, solde) in cas)
        {
            // (:344-346) : un solde positif seulement ; Format(Abs(Round(x, 2)), "0.00").
            if (solde <= 0) continue;
            var reference = "Affaire " + affaire.ToString(CultureInfo.InvariantCulture);
            var (n, refus) = await PiecesComptablesV2.InsererAsync(geste, exercice, "OD",
            [
                new("41100000", 0m, decimal.Round(solde, 2), libelle, reference, jour, true),
                new("70600000", Math.Abs(decimal.Round(solde / 1.2m, 2)), 0m, libelle, reference, jour, true),
                new("44581000", Math.Abs(decimal.Round(solde - solde / 1.2m, 2)), 0m, libelle, reference, jour, true),
            ], ct);
            // (:405-408) : « L'écriture comptable n'a pas pu être créée. Le traitement est interrompu. »
            if (refus is not null) return (pieces, $"L'écriture comptable n'a pas pu être créée ({refus}). Le traitement est interrompu.");
            if (n is { } piece) pieces.Add(piece);
        }
        return (pieces, null);
    }

    /// <summary>Le libellé des lignes de la pièce (m_TransfererFactureEnCompta :210-245), celui de RIG_DEV.</summary>
    internal static string LibelleTransfert(DateTime jour) => "Transfert auto. factures du " + jour.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    /// <summary>m_TransfererFactureEnCompta (:93-296) : la pièce des factures non comptabilisées créées le <paramref name="jour"/>, au journal
    /// GRPAR_COMPTA_JOURNAL_ECRITURE_AUTO_TVA ; rien quand le TTC du jour est nul. Rend la pièce et son journal, ou le texte de l'erreur de RIG v2.</summary>
    internal static async Task<(int? Piece, string? Journal, string? Refus)> TransfererFacturesAsync(GesteEnCours geste, DateTime jour, CancellationToken ct)
    {
        var (debut, fin) = (jour, jour.AddDays(1).AddSeconds(-1));
        decimal ttc = 0, emol = 0, inpi = 0, bodacc = 0, autres = 0;
        await using (var r = await geste.LireAsync("""
            SELECT ISNULL((SELECT SUM(FACTU_MONTANT_TTC) FROM v2.FACTURE WHERE FACTU_DATE_COMPTABILISATION IS NULL AND FACTU_DATE_CREATION <= @fin
                           AND FACTU_DATE_CREATION >= @debut), 0) AS Ttc,
                   ISNULL(SUM(a.ARTUT_PRIX_UHT * a.ARTUT_QUANTITE), 0) AS Emol, ISNULL(SUM(a.ARTUT_MONTANT_INPI), 0) AS Inpi,
                   ISNULL(SUM(a.ARTUT_MONTANT_BODACC), 0) AS Bodacc, ISNULL(SUM(a.ARTUT_MONTANT_AUTRE), 0) AS Autre
            FROM v2.FACTURE AS f INNER JOIN v2.ARTICLE_UTILISE AS a ON f.FACTU_NUMERO_FACTURE = a.ARTUT_NUMERO_FACTURE
            WHERE f.FACTU_DATE_COMPTABILISATION IS NULL AND f.FACTU_DATE_CREATION <= @fin AND f.FACTU_DATE_CREATION >= @debut
            """, ct, new SqlParameter("@debut", debut), new SqlParameter("@fin", fin)))
            if (await r.ReadAsync(ct))
            {
                decimal D(int i) => r.IsDBNull(i) ? 0m : Convert.ToDecimal(r.GetValue(i), CultureInfo.InvariantCulture);
                (ttc, emol, inpi, bodacc, autres) = (D(0), D(1), D(2), D(3), D(4));
            }
        if (ttc == 0) return (null, null, null);
        var tva = ttc - emol - inpi - bodacc - autres;
        async Task<string> Parametre(string colonne)
            => Convert.ToString(await DemandeClotureeV2.ParametreGreffeAsync(geste, colonne, ct), CultureInfo.InvariantCulture)?.Trim() ?? "";
        var (cptEmol196, cptEmol20, cptTva, cptBodacc, cptInpi, cptAutre, journal, cptCollectif) =
            (await Parametre("GRPAR_COMPTA_EMOL_HT_196"), await Parametre("GRPAR_COMPTA_EMOL_HT_20"), await Parametre("GRPAR_COMPTA_TVA_ATTENTE"),
             await Parametre("GRPAR_COMPTA_DEB_BODACC"), await Parametre("GRPAR_COMPTA_DEB_INPI"), await Parametre("GRPAR_COMPTA_DEB_AUTRE_EXO"),
             await Parametre("GRPAR_COMPTA_JOURNAL_ECRITURE_AUTO_TVA"), await Parametre("GRPAR_COMPTE_COLLECTIF_CLT"));
        // (:151-155) : un seul compte vide, et rien n'est transféré.
        if (new[] { cptEmol196, cptTva, cptBodacc, cptInpi, cptAutre, journal, cptCollectif, cptEmol20 }.Any(c => c.Length == 0))
            return (null, null, "Paramétrage de transfert des factures vide");
        // L'exercice qui chevauche la période (:166-187), quel que soit son état ; plus de deux : une anomalie.
        var exercices = new List<string>();
        await using (var r = await geste.LireAsync("""
            SELECT DISTINCT CEXER_CODE_EXERCICE FROM v2.COMPTA_EXERCICE WHERE CEXER_DATE_OUVERTURE <= @debut AND CEXER_DATE_CLOTURE >= @debut
            """, ct, new SqlParameter("@debut", debut)))
            while (await r.ReadAsync(ct)) exercices.Add(r.GetString(0).Trim());
        if (exercices.Count == 0) return (null, null, "L'exercice correspondant à la période choisi n'a pu être trouvé. Transfert en comptabilité annulé.");
        if (exercices.Count > 2) return (null, null, $"La requete des exercices du {jour:dd/MM/yyyy} renvoie plus d'un exercice : anormal");
        var libelle = LibelleTransfert(jour);
        var jourFr = jour.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
        var lignes = new List<PiecesComptablesV2.Ligne>
        {
            new(cptCollectif, ttc >= 0 ? decimal.Round(ttc, 2) : 0m, ttc < 0 ? decimal.Round(-ttc, 2) : 0m, libelle, "TTC facturé", jour, false),
        };
        // m_MouvementerCompte (:297-332), au crédit : un montant arrondi nul ne fait pas de ligne, un négatif passe au débit.
        foreach (var (montant, compte, reference) in new[]
                 {
                     (emol, cptEmol20, " Emoluments facturés" + jourFr), (bodacc, cptBodacc, "BODACC facturé"), (inpi, cptInpi, "INPI facturé"),
                     (autres, cptAutre, "Débours facturé"), (tva, cptTva, "TVA facturée"),
                 })
        {
            var m = decimal.Round(montant, 2);
            if (m != 0) lignes.Add(new(compte, m < 0 ? -m : 0m, m > 0 ? m : 0m, libelle, reference, jour, false));
        }
        var solde = decimal.Round(lignes.Sum(l => l.Credit - l.Debit), 2);
        if (solde != 0) return (null, null, $"La pièce créé n'est pas équilibrée. Solde : {solde.ToString(CultureInfo.GetCultureInfo("fr-FR"))}.");
        // COMPTABILISATION.cls:237 et :307 : CODE_JOURNAL_SAGE = le journal du transfert.
        var (piece, refus) = await PiecesComptablesV2.InsererAsync(geste, exercices[0], journal, lignes, ct, journal);
        return (piece, journal, refus);
    }
}

/// <summary>
/// « Fournisseurs » (PROC_COMPTAFOURN) : créer, modifier, supprimer un fournisseur payé par lettre-chèque. Source : frmComptaFournisseurs.frm,
/// CmdMiseAjour_Click (:355-465 : « Ce code fournisseur existe déjà. », le code en majuscules, le compte associé « » quand il n'y en a pas -- ce
/// que RIG_DEV porte, CPRO le 10/12/2026), cmdSupprimer_Click (:553-600 : un fournisseur d'une écriture ou d'une ligne de modèle ne se supprime
/// pas), Form_Load (:615 : le compte associé parmi les comptes de classe 4, 6 ou 7), txtCP_Validate (:735-758 : la localité d'un code postal à
/// une seule commune, RigChargerCodePostal).
/// </summary>
internal sealed class EcrivainFournisseursCompta : IEcrivainEcran
{
    public string Procedure => "PROC_COMPTAFOURN";
    public string Ecran => "Fournisseurs";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Ajouter, TypeGeste.Modifier, TypeGeste.Supprimer];

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct) => geste.Demande.Type switch
    {
        TypeGeste.Ajouter => await EnregistrerAsync(geste, null, ct),
        TypeGeste.Modifier when geste.Demande.Ids.Length == 1 && int.TryParse(geste.Demande.Ids[0], out var id) => await EnregistrerAsync(geste, id, ct),
        TypeGeste.Supprimer when geste.Demande.Ids.Length == 1 && int.TryParse(geste.Demande.Ids[0], out var id) => await SupprimerAsync(geste, id, ct),
        _ => IssueGeste.Refuser("Choisissez un fournisseur."),
    };

    private sealed record Fournisseur(string Code, string Designation, string Adresse, string Suite, string CodePostal, string Ville, string Compte);

    private static async Task<Fournisseur?> LireAsync(GesteEnCours geste, int id, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT CFOUR_CODE_FOURNISSEUR, CFOUR_DESIGNATION, CFOUR_LIGNE_ADRESSE, CFOUR_SUITE_ADRESSE, CFOUR_CODE_POSTAL, CFOUR_VILLE, CFOUR_NUMERO_COMPTE_ASSOCIE
            FROM v2.COMPTA_FOURNISSEUR WITH (UPDLOCK) WHERE CFOUR_ID_CFOUR = @id
            """, ct, new SqlParameter("@id", id));
        if (!await r.ReadAsync(ct)) return null;
        string T(string c) => FormeLigne.Texte(r, c);
        return new Fournisseur(T("CFOUR_CODE_FOURNISSEUR").Trim(), T("CFOUR_DESIGNATION"), T("CFOUR_LIGNE_ADRESSE"), T("CFOUR_SUITE_ADRESSE"),
            T("CFOUR_CODE_POSTAL"), T("CFOUR_VILLE"), T("CFOUR_NUMERO_COMPTE_ASSOCIE").Trim());
    }

    private static async Task<IssueGeste> EnregistrerAsync(GesteEnCours geste, int? id, CancellationToken ct)
    {
        var avant = id is { } i ? await LireAsync(geste, i, ct) : null;
        if (id is not null && avant is null) return IssueGeste.Refuser($"Le fournisseur {id} est introuvable en base.");
        string Saisi(string col, string? defaut) => DemandeClotureeV2.Saisi(geste, col) ?? defaut ?? "";
        var code = Saisi(LecteurFournisseursCompta.ColCode, avant?.Code).Trim().ToUpperInvariant();
        var designation = Saisi(LecteurFournisseursCompta.ColDesignation, avant?.Designation);
        var adresse = Saisi(LecteurFournisseursCompta.ColAdresse, avant?.Adresse);
        var suite = Saisi(LecteurFournisseursCompta.ColSuite, avant?.Suite);
        var codePostal = Saisi(LecteurFournisseursCompta.ColCodePostal, avant?.CodePostal).Trim();
        var ville = Saisi(LecteurFournisseursCompta.ColLocalite, avant?.Ville);
        var compte = ComptaGenerale.CodeSaisi(Saisi(LecteurFournisseursCompta.ColCompte, avant?.Compte));
        var erreurs = new List<ChampEnErreur>();
        // Le code : la clé de la liste (lvwListeFournisseurs), 8 caractères (COMPTA_FOURNISSEUR.CFOUR_CODE_FOURNISSEUR varchar(8) NOT NULL).
        if (code.Length == 0) erreurs.Add(new ChampEnErreur(LecteurFournisseursCompta.ColCode, "Le code du fournisseur est obligatoire."));
        else if (code.Length > 8) erreurs.Add(new ChampEnErreur(LecteurFournisseursCompta.ColCode, "Le code du fournisseur compte 8 caractères au plus."));
        else
            await using (var r = await geste.LireAsync("SELECT COUNT(*) FROM v2.COMPTA_FOURNISSEUR WHERE CFOUR_ID_CFOUR <> @id AND CFOUR_CODE_FOURNISSEUR = @code", ct,
                             new SqlParameter("@id", id ?? -1), new SqlParameter("@code", code)))
                if (await r.ReadAsync(ct) && r.GetInt32(0) > 0)
                    erreurs.Add(new ChampEnErreur(LecteurFournisseursCompta.ColCode, "Ce code fournisseur existe déjà. Veuillez choisir un autre code pour ce fournisseur."));
        foreach (var (valeur, col, max) in new[] { (designation, LecteurFournisseursCompta.ColDesignation, 100), (adresse, LecteurFournisseursCompta.ColAdresse, 255),
                     (suite, LecteurFournisseursCompta.ColSuite, 255), (codePostal, LecteurFournisseursCompta.ColCodePostal, 30), (ville, LecteurFournisseursCompta.ColLocalite, 100) })
            if (valeur.Length > max) erreurs.Add(new ChampEnErreur(col, $"{col} compte {max} caractères au plus."));
        // Le compte associé : un compte de classe 4, 6 ou 7 du plan (Form_Load :615, la liste cboComptes).
        if (compte.Length > 0)
        {
            if (compte[0] is not ('4' or '6' or '7'))
                erreurs.Add(new ChampEnErreur(LecteurFournisseursCompta.ColCompte, "Le compte associé est un compte de classe 4, 6 ou 7 du plan comptable."));
            else
                await using (var r = await geste.LireAsync("SELECT COUNT(*) FROM v2.COMPTA_COMPTE WHERE CCPTE_NUMERO_COMPTE = @c", ct, new SqlParameter("@c", compte)))
                    if (await r.ReadAsync(ct) && r.GetInt32(0) == 0)
                        erreurs.Add(new ChampEnErreur(LecteurFournisseursCompta.ColCompte, $"Le compte {compte} n'est pas dans le plan comptable."));
        }
        if (erreurs.Count > 0) return IssueGeste.Refuser(string.Join(" ; ", erreurs.Select(e => e.Message)), erreurs);
        var valeurs = new Dictionary<string, object?>
        {
            ["CFOUR_CODE_FOURNISSEUR"] = code, ["CFOUR_DESIGNATION"] = designation, ["CFOUR_LIGNE_ADRESSE"] = adresse, ["CFOUR_SUITE_ADRESSE"] = suite,
            ["CFOUR_CODE_POSTAL"] = codePostal, ["CFOUR_VILLE"] = ville, ["CFOUR_NUMERO_COMPTE_ASSOCIE"] = compte,
        };
        if (avant is null)
        {
            var nouveau = await geste.InsererAsync("v2.COMPTA_FOURNISSEUR", "CFOUR_ID_CFOUR", valeurs, ct);
            return IssueGeste.Ecrit($"Fournisseur {code} créé.", [nouveau.ToString(CultureInfo.InvariantCulture)],
                new TraceGeste("reglage", $"le fournisseur {code}", nouveau.ToString(CultureInfo.InvariantCulture), "a cree", null, valeurs));
        }
        await geste.EcrireAsync("""
            UPDATE v2.COMPTA_FOURNISSEUR SET CFOUR_CODE_FOURNISSEUR = @code, CFOUR_DESIGNATION = @designation, CFOUR_LIGNE_ADRESSE = @adresse,
                   CFOUR_SUITE_ADRESSE = @suite, CFOUR_CODE_POSTAL = @cp, CFOUR_VILLE = @ville, CFOUR_NUMERO_COMPTE_ASSOCIE = @compte
            WHERE CFOUR_ID_CFOUR = @id
            """, ct, new SqlParameter("@code", code), new SqlParameter("@designation", designation), new SqlParameter("@adresse", adresse),
            new SqlParameter("@suite", suite), new SqlParameter("@cp", codePostal), new SqlParameter("@ville", ville), new SqlParameter("@compte", compte),
            new SqlParameter("@id", id!.Value));
        return IssueGeste.Ecrit($"Fournisseur {code} modifié.", [id.Value.ToString(CultureInfo.InvariantCulture)],
            new TraceGeste("reglage", $"le fournisseur {code}", id.Value.ToString(CultureInfo.InvariantCulture), "a modifie", avant, valeurs));
    }

    private static async Task<IssueGeste> SupprimerAsync(GesteEnCours geste, int id, CancellationToken ct)
    {
        if (await LireAsync(geste, id, ct) is not { } fournisseur) return IssueGeste.Refuser($"Le fournisseur {id} est introuvable en base.");
        await using (var r = await geste.LireAsync("SELECT COUNT(*) FROM v2.COMPTA_LIGNE_ECRITURE WHERE CLECR_ID_CFOUR_LC = @id", ct, new SqlParameter("@id", id)))
            if (await r.ReadAsync(ct) && r.GetInt32(0) > 0)
                return IssueGeste.Refuser("Ce fournisseur est déjà associé à une ou plusieurs lignes d'écritures. Sa suppression est interdite.");
        if (await DemandeClotureeV2.TableAsync(geste, "v2.COMPTA_LIGNE_MODELE", ct))
            await using (var r = await geste.LireAsync("SELECT COUNT(*) FROM v2.COMPTA_LIGNE_MODELE WHERE CLMOD_ID_CFOUR_LC = @id", ct, new SqlParameter("@id", id)))
                if (await r.ReadAsync(ct) && r.GetInt32(0) > 0)
                    return IssueGeste.Refuser("Ce fournisseur est déjà associé à une ou plusieurs lignes de modèle. Sa suppression est interdite.");
        await geste.EcrireAsync("DELETE FROM v2.COMPTA_FOURNISSEUR WHERE CFOUR_ID_CFOUR = @id", ct, new SqlParameter("@id", id));
        return IssueGeste.Ecrit($"Fournisseur {fournisseur.Code} supprimé.", [id.ToString(CultureInfo.InvariantCulture)],
            new TraceGeste("reglage", $"le fournisseur {fournisseur.Code}", id.ToString(CultureInfo.InvariantCulture), "a supprime", fournisseur, null));
    }
}

// ============================================================
// LES GESTES AJOUTÉS LE 11/12/2026 (lot 23, reprise après le contrôle final du 10/12) : la reprise d'une pièce enregistrée, les modèles, la
// recherche, l'import, les lettres-chèques des fournisseurs, la correction d'erreur, la clôture d'exercice et le pointage par fichier.
// SOURCE (numéros de ligne du fichier, D:\RigApplication\Source\VB6\Exe\Rig\RIG_Factu_Expresso) :
//   - « Pièces comptables » (PROC_COMPTA_PIECES) : frmComptaEcritures.frm -- CmdCharger_Click (:830-970, une pièce rechargée), cmdValider_Click
//     (:1145-1334 : chaque ligne d'une pièce de la base modifiée (LIGNE_ECRITURE.MiseAJour), supprimée ou ajoutée au même numéro),
//     GridEX1_BeforeColEdit (:1553-1571 : « Cette ligne d'écriture n'est pas modifiable. » pour une ligne figée ou pointée), TestSuppression
//     (:1776-1815 : « La suppression de cette ligne d'écriture est interdite. », « Cette pièce est déjà enregistrée. Sa suppression est
//     interdite. »), mnuCopiePiece_Click (:2778-2880), mnuInvPiece_Click (:2882-2974 : « (Annulation pièce N) »), mnuAddModele_Click
//     (:2726-2776 : COMPTA_MODELE et COMPTA_LIGNE_MODELE).
//   - « Modèles d'écritures » (PROC_COMPTA_MODELES) : frmComptaModele.frm -- cmdMAJ_Click (:353-403 : le titre, l'automatisation complète, la
//     prochaine écriture après aujourd'hui, la fin après elle), cmdSuppAuto_Click (:405-426), cmdSuppModele_Click (:428-443). Les pièces
//     automatiques sont écrites par le service RIG_TMS_Facturation (ModGene.bas:109-147) : la V3 pose l'automatisation qu'il reprend.
//   - « Recherche d'écritures » (PROC_COMPTA_RECHERCHE) : frmComptaRecherche.frm -- cmdRechercher_Click (:671-905), cmdExporter_Click
//     (:914-1015, la feuille « Ecritures comptables »), lvwEcritures_DblClick (:1184-1219 : la pièce rouverte, sauf exercice clôturé ou CLOTURE).
//   - « Import d'écritures » (PROC_COMPTA_IMPORT) : frmComptaImport.frm -- cmdIntegration_Click (:275-332, format « Macon » : des pièces séparées
//     par une ligne vide, au journal OD de l'exercice trouvé), m_lecturefichier (:393-766 : un seul exercice ouvert, les comptes connus, pas de
//     compte bancaire sur un exercice pré-clôturé ; « Le Havre » et le FEC créent journaux et comptes : CreateJournal :880-892, CreateCompte
//     :894-925), CreerPiece (:775-833 : « La pièce n°N n'est pas équilibrée »).
//   - « Lettres-chèques des fournisseurs » (PROC_COMPTA_LCFOURN) : frmComptaLCFournisseurs.frm -- CmdCharger_Click (:426-484), cmdImprimer_Click
//     (:499-535), EditLettreChq (:612-788 : « <modèle>_Fournisseurs.rpt », duplicata « Expresso_CHEQUE_FOURNISSEURSD.rpt »), MaJCompteur
//     (:844-874 : CLECR_DATE_EDITION_LC, « CH N°n » en référence si demandé, BODACC_PAIEMENT, BANQU_LC_COMPTEUR), EditListeEcritures
//     (:876-965, « Expresso_ListeLCFourn.rpt »).
//   - « Correction d'erreur » (PROC_MOULINETTEPC, menu MOULINETTEPC, frmLeft.frm:977-980) : FrmTraitement.frm -- cmdLancer_Click (:391-459) et
//     m_CreeCLiCompteFromEntreprise (:760-860 : le compte client d'une PC sans client), cmdLancer2_Click (:461-600 : la demande d'une facture
//     sans demande, « Récupération facture sans demande »).
//   - « Exercices comptables », la clôture : FrmComptaExercice1.frm -- cmdPreCloture_Click (:832-874) et m_LancerPreCLoture (:1383-1636 : les
//     écritures bancaires non pointées reportées sur l'exercice suivant), cmdOpeCloture_Click (:784-830) et m_LancerCLoture (:1776-1923 : le
//     résultat au compte 88000000), cmdCloture_Click (:414-475) et m_LancerCLotureDefinitive (:1638-1774 : les reports à nouveaux) ;
//     m_MouvementerCompte (:1925-1972), m_verifPieceEquilibree (:1974-1996).
//   - « Rapprochement bancaire », le pointage par fichier : frmComptaRapproch.frm -- m_lecturefichier et m_PointerAuto (:1080-1218 : une
//     écriture non pointée du même n° de pièce, de même référence et de même libellé, sinon de même référence, et du même montant).
// ÉCARTS NOMMÉS : le format « Macon » et le relevé de pointage se lisent en CSV (« ; ») : la V3 ne lit pas les classeurs .xls que RIG v2 ouvre
// par Excel ; les colonnes sont celles de RIG v2. La lettre-chèque est écrite et posée dans la file sans la question « L'impression s'est-elle
// bien déroulée ? » (comme le lot 22) : une lettre mal imprimée s'enregistre dans « Chèques émis perdus ». RappBourg_Click
// (FrmComptaExercice1.frm:1137-1215) et AjoutEcritures (frmComptaRapproch.frm:980-1029) sont des corrections ponctuelles d'un greffe
// (fichier « C:\partage\ERBCIC.csv », comptes et exercices écrits en dur) que l'agent ne peut pas lancer dans RIG v2 : le bouton « Spe Bourg »
// est invisible (Visible = False, jamais rendu visible) et l'appel d'AjoutEcritures est en commentaire (:974). Code mort, sans geste à refaire.
// ============================================================

/// <summary>Une ligne de pièce relue (LIGNE_ECRITURE.ChargementSQL).</summary>
internal sealed record LigneEnBase(long Id, string Compte, decimal Debit, decimal Credit, string Libelle, string? Reference, DateTime Date, bool Modifiable,
                                   DateTime? Pointage, int? Fournisseur);

/// <summary>Ce que les pièces partagent : relire une pièce, l'exercice du jour, le blocage de la comptabilité.</summary>
internal static class PiecesV2
{
    internal static (string Exercice, string Journal, int Piece)? Cle(string? id)
    {
        var p = (id ?? "").Split('|');
        return p.Length == 3 && int.TryParse(p[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? (p[0], p[1], n) : null;
    }

    internal static async Task<List<LigneEnBase>> LignesAsync(GesteEnCours geste, string exercice, string journal, int piece, CancellationToken ct)
    {
        var lignes = new List<LigneEnBase>();
        await using var r = await geste.LireAsync("""
            SELECT CLECR_ID_LIGNE_ECRITURE, CLECR_NUMERO_COMPTE, ISNULL(CLECR_DEBIT, 0), ISNULL(CLECR_CREDIT, 0), CLECR_LIBELLE, CLECR_REFERENCE,
                   CLECR_DATE_COMPTABLE, CLECR_MODIFIABLE, CLECR_DATE_POINTAGE, CLECR_ID_CFOUR_LC
            FROM v2.COMPTA_LIGNE_ECRITURE WITH (UPDLOCK, HOLDLOCK)
            WHERE CLECR_CODE_EXERCICE = @e AND CLECR_CODE_JOURNAL = @j AND CLECR_NUMERO_PIECE = @p ORDER BY CLECR_ID_LIGNE_ECRITURE
            """, ct, new SqlParameter("@e", exercice), new SqlParameter("@j", journal), new SqlParameter("@p", piece));
        while (await r.ReadAsync(ct))
            lignes.Add(new LigneEnBase(Convert.ToInt64(r.GetValue(0), CultureInfo.InvariantCulture), FormeLigne.Texte(r, "CLECR_NUMERO_COMPTE").Trim(),
                r.GetDecimal(2), r.GetDecimal(3), FormeLigne.Texte(r, "CLECR_LIBELLE"), r.IsDBNull(5) ? null : r.GetString(5), r.IsDBNull(6) ? DateTime.MinValue : r.GetDateTime(6),
                !r.IsDBNull(7) && r.GetBoolean(7), r.IsDBNull(8) ? null : r.GetDateTime(8), r.IsDBNull(9) ? null : Convert.ToInt32(r.GetValue(9), CultureInfo.InvariantCulture)));
        return lignes;
    }

    /// <summary>m_RetournerCodeExoChoisi(jour, True) : l'exercice ouvert ou pré-clôturé qui contient le jour.</summary>
    internal static async Task<ComptaGenerale.Exercice?> ExerciceDuJourAsync(GesteEnCours geste, DateTime jour, CancellationToken ct)
        => ComptaGenerale.ExerciceDuJour(await ComptaGenerale.ExercicesAsync(geste, ct), jour, true);

    internal static async Task<bool> BlocageAsync(GesteEnCours geste, CancellationToken ct)
        => await DemandeClotureeV2.ParametreGreffeAsync(geste, "GRPAR_COMPTA_BLOCAGE_AUTO", ct) is { } b && Convert.ToBoolean(b, CultureInfo.InvariantCulture);

    internal static long[] Ids(GesteEnCours geste)
        => [.. geste.Demande.Ids.Select(i => long.TryParse(i, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : -1).Where(n => n > 0)];
}

/// <summary>« Pièces comptables » (PROC_COMPTA_PIECES) : une pièce enregistrée reprise -- ses lignes modifiées, retirées, ajoutées ; copiée,
/// contrepassée, ou gardée en modèle (voir l'en-tête du 11/12).</summary>
internal sealed class EcrivainPiecesComptables : IEcrivainEcran
{
    public string Procedure => "PROC_COMPTA_PIECES";
    public string Ecran => "Pièces comptables";
    // Les gestes nommés d'une Fiche partent en Enregistrer, sous leur nom (FormeFiche.tsx:141-142).
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Enregistrer];

    internal const string SectionPiece = "Pièce", SectionLignes = "Lignes", SectionModele = "Modèle";
    internal const string ChampJournal = "Journal", ChampExercice = "Exercice", ChampPiece = "N° de pièce", ChampLignes = "Lignes", ChampTitre = "Titre du modèle";
    internal const string ColDate = "Date", ColCompte = "Compte", ColLibelle = "Libellé", ColReference = "Référence", ColDebit = "Débit", ColCredit = "Crédit";
    internal const string Copier = "Copier la pièce", Contrepasser = "Contrepasser la pièce", CreerModele = "Créer un modèle";

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (PiecesV2.Cle(geste.Demande.Ids.FirstOrDefault()) is not { } cle) return IssueGeste.Refuser("Choisissez une pièce.");
        var (exercice, journal, piece) = cle;
        var lignes = await PiecesV2.LignesAsync(geste, exercice, journal, piece, ct);
        if (lignes.Count == 0) return IssueGeste.Refuser($"La pièce n°{piece} du journal {journal} est introuvable en base : relisez la liste.");
        var exo = (await ComptaGenerale.ExercicesAsync(geste, ct)).FirstOrDefault(e => e.Code == exercice);
        // lvwEcritures_DblClick (frmComptaRecherche.frm:1194) : une pièce d'un exercice clôturé ou du journal CLOTURE ne se rouvre pas.
        if (exo is null || exo.Etat == ComptaGenerale.Cloture || journal == "CLOTURE")
            return IssueGeste.Refuser($"La pièce n°{piece} est sur un exercice clôturé ou au journal de clôture : elle ne se reprend pas.");
        return geste.Demande.Nom is null
            ? await EnregistrerAsync(geste, exo, journal, piece, lignes, ct)
            : geste.Demande.Nom switch
            {
                Copier => await CopierAsync(geste, exo, journal, piece, lignes, false, ct),
                Contrepasser => await CopierAsync(geste, exo, journal, piece, lignes, true, ct),
                CreerModele => await ModeleAsync(geste, journal, piece, lignes, ct),
                _ => IssueGeste.Refuser($"Geste « {geste.Demande.Nom} » inconnu des pièces comptables : {Copier}, {Contrepasser}, {CreerModele}."),
            };
    }

    private sealed record Saisie(string? Id, string Date, string Compte, string Libelle, string Reference, string Debit, string Credit);

    private static List<Saisie>? LignesSaisies(string? texte)
    {
        if (string.IsNullOrWhiteSpace(texte)) return null;
        try
        {
            return [.. (JsonSerializer.Deserialize<List<Dictionary<string, string>>>(texte) ?? [])
                .Select(l => new Saisie(l.GetValueOrDefault("id"), l.GetValueOrDefault(ColDate) ?? "", (l.GetValueOrDefault(ColCompte) ?? "").Replace(" ", "", StringComparison.Ordinal),
                    (l.GetValueOrDefault(ColLibelle) ?? "").Trim(), (l.GetValueOrDefault(ColReference) ?? "").Trim(), l.GetValueOrDefault(ColDebit) ?? "", l.GetValueOrDefault(ColCredit) ?? ""))
                .Where(l => l.Id is not null || l.Compte.Length > 0 || l.Debit.Trim().Length > 0 || l.Credit.Trim().Length > 0)];
        }
        catch (JsonException) { return null; }
    }

    /// <summary>cmdValider_Click (:1210-1305) : une pièce de la base, ligne par ligne -- MODIF (MiseAJour), SUPPR (Suppression), ECRAN (Insertion au même n°).</summary>
    private static async Task<IssueGeste> EnregistrerAsync(GesteEnCours geste, ComptaGenerale.Exercice exo, string journal, int piece, List<LigneEnBase> enBase, CancellationToken ct)
    {
        ChampEnErreur Rouge(string m) => IssueGeste.Champ(SectionLignes, ChampLignes, m);
        var saisies = LignesSaisies(geste.Valeur(SectionLignes, ChampLignes));
        if (saisies is null) return IssueGeste.Refuser("Rien n'a changé dans les lignes de la pièce.");
        var erreurs = new List<ChampEnErreur>();
        var parId = enBase.ToDictionary(l => l.Id.ToString(CultureInfo.InvariantCulture));
        var gardees = saisies.Where(s => s.Id is not null).Select(s => s.Id!).ToHashSet(StringComparer.Ordinal);
        var supprimees = enBase.Where(l => !gardees.Contains(l.Id.ToString(CultureInfo.InvariantCulture))).ToList();
        // TestSuppression (:1776-1815).
        foreach (var l in supprimees.Where(l => !l.Modifiable || l.Pointage is not null))
            erreurs.Add(Rouge($"Ligne {l.Compte} : La suppression de cette ligne d'écriture est interdite."));
        if (saisies.Count == 0) erreurs.Add(Rouge("Cette pièce est déjà enregistrée. Sa suppression est interdite."));
        string? contrepartie = null;
        string[] interdits = [];
        await using (var r = await geste.LireAsync("SELECT CJOUR_COMPTE_CONTREPARTIE, CJOUR_LISTE_COMPTES_INTERDITS FROM v2.COMPTA_JOURNAL WHERE CJOUR_CODE_JOURNAL = @j", ct, new SqlParameter("@j", journal)))
            if (await r.ReadAsync(ct))
            {
                contrepartie = FormeLigne.Texte(r, "CJOUR_COMPTE_CONTREPARTIE").Trim() is { Length: > 0 } c ? c : null;
                interdits = [.. FormeLigne.Texte(r, "CJOUR_LISTE_COMPTES_INTERDITS").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];
            }
        var retenues = new List<(Saisie S, LigneEnBase? Base, DateTime Date, decimal Debit, decimal Credit)>();
        var vus = new HashSet<string>(StringComparer.Ordinal);
        var rang = 0;
        foreach (var s in saisies)
        {
            rang++;
            LigneEnBase? b = null;
            if (s.Id is not null && !parId.TryGetValue(s.Id, out b)) { erreurs.Add(Rouge($"Ligne {rang} : elle n'est plus dans la pièce, relisez-la.")); continue; }
            var (debit, lisD) = PiecesComptablesV2.Montant(s.Debit);
            var (credit, lisC) = PiecesComptablesV2.Montant(s.Credit);
            if (!lisD || !lisC || debit < 0 || credit < 0) { erreurs.Add(Rouge($"Ligne {rang} : Vous devez saisir un montant valide.")); continue; }
            var date = s.Date.Trim().Length == 0 ? b?.Date : CriteresConsultation.Date(s.Date);
            var change = b is null || b.Compte != s.Compte || b.Debit != (debit ?? 0) || b.Credit != (credit ?? 0) || b.Libelle != s.Libelle
                         || (b.Reference ?? "") != s.Reference || (date is { } d0 && d0.Date != b.Date.Date);
            if (b is not null && change && (!b.Modifiable || b.Pointage is not null)) { erreurs.Add(Rouge($"Ligne {rang} : Cette ligne d'écriture n'est pas modifiable.")); continue; }
            if (date is null) { erreurs.Add(Rouge($"Ligne {rang} : Vous devez saisir une date valide.")); continue; }
            if (date.Value.Date < exo.Ouverture.Date || date.Value.Date > (exo.Cloture ?? DateTime.MaxValue).Date) { erreurs.Add(Rouge($"Ligne {rang} : Cette date n'appartient pas à l'exercice choisi.")); continue; }
            if (s.Compte.Length == 0) { erreurs.Add(Rouge($"Ligne {rang} : Vous n'avez pas saisi de compte.")); continue; }
            if (change)
            {
                bool existe;
                await using (var r = await geste.LireAsync("SELECT 1 FROM v2.COMPTA_COMPTE WHERE CCPTE_NUMERO_COMPTE = @c", ct, new SqlParameter("@c", s.Compte)))
                    existe = await r.ReadAsync(ct);
                if (!existe) { erreurs.Add(Rouge($"Ligne {rang} : Aucun compte ne correspond à votre saisie.")); continue; }
                if (interdits.Contains(s.Compte)) { erreurs.Add(Rouge($"Ligne {rang} : Ce compte fait partie de la liste des comptes interdits pour ce journal.")); continue; }
            }
            if (!vus.Add(s.Compte)) { erreurs.Add(Rouge($"Ligne {rang} : Ce compte a déjà été mouvementé pour cette pièce.")); continue; }
            if ((debit ?? 0) == 0 && (credit ?? 0) == 0) { erreurs.Add(Rouge($"Ligne {rang} : Vous n'avez pas saisi de montant pour cette écriture.")); continue; }
            if (debit is > 0 && credit is > 0) { erreurs.Add(Rouge($"Ligne {rang} : un montant au débit OU au crédit.")); continue; }
            if (s.Libelle.Length == 0) { erreurs.Add(Rouge($"Ligne {rang} : Vous n'avez pas saisi de libellé.")); continue; }
            retenues.Add((s, b, date.Value.Date, debit ?? 0, credit ?? 0));
        }
        if (erreurs.Count == 0)
        {
            if (decimal.Round(retenues.Sum(l => l.Debit - l.Credit), 2) != 0) erreurs.Add(Rouge($"La pièce n°{piece} ne semble pas équilibrée."));
            else if (contrepartie is not null && retenues.All(l => l.S.Compte != contrepartie))
                erreurs.Add(Rouge($"Pièce n°{piece} : le compte de contrepartie ({contrepartie}) n'est pas utilisé."));
            // m_VerifVentilTVA (:1200-1205) : sur une pièce dont une ligne est modifiée ou ajoutée, comme à la saisie.
            else if (CriteresConsultation.OuiNon(geste.Valeur(SectionLignes, EcrivainEcrituresComptables.ChampConfirmerTva)) != true
                     && retenues.Any(l => l.Base is not { } b || b.Compte != l.S.Compte || b.Debit != l.Debit || b.Credit != l.Credit)
                     && await VentilationTvaV2.ControleAsync(geste, piece.ToString(CultureInfo.InvariantCulture), retenues.Select(l => (l.S.Compte, l.Debit, l.Credit)), ct)
                        is { Count: > 0 } ventilation)
                erreurs.Add(IssueGeste.Champ(SectionLignes, EcrivainEcrituresComptables.ChampConfirmerTva,
                    string.Join(" ", ventilation) + $" Cochez « {EcrivainEcrituresComptables.ChampConfirmerTva} »."));
        }
        if (erreurs.Count > 0) return IssueGeste.Refuser(string.Join(" ; ", erreurs.Select(e => e.Message)), erreurs);
        var aModifier = retenues.Where(l => l.Base is { } b && !(b.Compte == l.S.Compte && b.Debit == l.Debit && b.Credit == l.Credit && b.Libelle == l.S.Libelle
                                                                && (b.Reference ?? "") == l.S.Reference && b.Date.Date == l.Date)).ToList();
        var aAjouter = retenues.Where(l => l.Base is null).ToList();
        if (aModifier.Count + aAjouter.Count + supprimees.Count == 0) return IssueGeste.Refuser("Rien n'a changé dans les lignes de la pièce.");
        var utilisateur = await DemandeClotureeV2.UtilisateurV2Async(geste, ct);
        var blocage = await PiecesV2.BlocageAsync(geste, ct);
        foreach (var l in supprimees)
            await geste.EcrireAsync("DELETE FROM v2.COMPTA_LIGNE_ECRITURE WHERE CLECR_ID_LIGNE_ECRITURE = @id", ct, new SqlParameter("@id", l.Id));
        foreach (var (s, b, date, debit, credit) in aModifier)
            await geste.EcrireAsync("""
                UPDATE v2.COMPTA_LIGNE_ECRITURE SET CLECR_NUMERO_COMPTE = @c, CLECR_DEBIT = @d, CLECR_CREDIT = @cr, CLECR_LIBELLE = @l, CLECR_REFERENCE = @r,
                       CLECR_DATE_COMPTABLE = @date, CLECR_DATE_DERNIERE_MODIFICATION = @m, CLECR_ID_UTILISATEUR = @u
                WHERE CLECR_ID_LIGNE_ECRITURE = @id
                """, ct, new SqlParameter("@c", s.Compte), new SqlParameter("@d", debit), new SqlParameter("@cr", credit), new SqlParameter("@l", s.Libelle),
                new SqlParameter("@r", s.Reference.Length == 0 ? DBNull.Value : s.Reference), new SqlParameter("@date", date), new SqlParameter("@m", geste.Maintenant),
                new SqlParameter("@u", (object?)utilisateur ?? DBNull.Value), new SqlParameter("@id", b!.Id));
        foreach (var (s, _, date, debit, credit) in aAjouter)
            await geste.InsererAsync("v2.COMPTA_LIGNE_ECRITURE", "CLECR_ID_LIGNE_ECRITURE", new Dictionary<string, object?>
            {
                ["CLECR_NUMERO_COMPTE"] = s.Compte, ["CLECR_CODE_JOURNAL"] = journal, ["CLECR_CODE_EXERCICE"] = exo.Code, ["CLECR_NUMERO_PIECE"] = piece,
                ["CLECR_LIBELLE"] = s.Libelle, ["CLECR_DEBIT"] = debit, ["CLECR_CREDIT"] = credit, ["CLECR_MODIFIABLE"] = !blocage,
                ["CLECR_REFERENCE"] = s.Reference.Length == 0 ? null : s.Reference, ["CLECR_DATE_COMPTABLE"] = date, ["CLECR_DATE_CREATION"] = geste.Maintenant,
                ["CLECR_DATE_DERNIERE_MODIFICATION"] = geste.Maintenant, ["CLECR_ID_UTILISATEUR"] = utilisateur,
            }, ct);
        var id = $"{exo.Code}|{journal}|{piece}";
        static string N(int n, string mot) => $"{n} {mot}{(n > 1 ? "s" : "")}";
        return IssueGeste.Ecrit($"Pièce n° {piece} du journal {journal} enregistrée : {N(aModifier.Count, "ligne modifiée")}, {N(aAjouter.Count, "ajoutée")}, {N(supprimees.Count, "supprimée")}.", [id],
            new TraceGeste("facture", $"la pièce n° {piece} du journal {journal}", id, "a modifie", new { Lignes = enBase.Select(l => new { l.Compte, l.Debit, l.Credit }) },
                new { Lignes = retenues.Select(l => new { l.S.Compte, l.Debit, l.Credit }), Supprimees = supprimees.Count }));
    }

    /// <summary>mnuCopiePiece_Click (:2778-2880) et mnuInvPiece_Click (:2882-2974) : une pièce neuve, la même ou à l'envers.</summary>
    private static async Task<IssueGeste> CopierAsync(GesteEnCours geste, ComptaGenerale.Exercice exo, string journal, int piece, List<LigneEnBase> lignes, bool inverser,
                                                      CancellationToken ct)
    {
        var duJour = await PiecesV2.ExerciceDuJourAsync(geste, geste.Maintenant.Date, ct);
        DateTime date;
        if (inverser)
        {
            if (duJour?.Code != exo.Code) return IssueGeste.Refuser("Vous ne pouvez pas contrepasser automatiquement une pièce d'un exercice terminé.");
            date = geste.Maintenant.Date;
        }
        else if (duJour?.Code != exo.Code)
        {
            if (exo.Etat != ComptaGenerale.Ouvert) return IssueGeste.Refuser("L'exercice choisi est terminé. La copie a été annulée.");
            date = (exo.Cloture ?? geste.Maintenant).Date;
        }
        else date = geste.Maintenant.Date;
        var blocage = await PiecesV2.BlocageAsync(geste, ct);
        var nouvelles = lignes.Select(l =>
        {
            var auDebit = l.Debit > 0;
            var libelle = inverser ? EncaissementsExpresso.Couper(l.Libelle + $" (Annulation pièce {piece})", 255)! : l.Libelle;
            var montant = auDebit ? l.Debit : l.Credit;
            return new PiecesComptablesV2.Ligne(l.Compte, auDebit != inverser ? montant : 0, auDebit != inverser ? 0 : montant, libelle, l.Reference, date, !blocage);
        }).ToList();
        var (nouvelle, refus) = await PiecesComptablesV2.InsererAsync(geste, exo.Code, journal, nouvelles, ct);
        if (nouvelle is null) return IssueGeste.Refuser(refus!);
        var id = $"{exo.Code}|{journal}|{nouvelle}";
        return IssueGeste.Ecrit($"{(inverser ? $"Pièce n° {piece} contrepassée" : $"Pièce n° {piece} copiée")} : pièce n° {nouvelle} du journal {journal} au {FormeLigne.Date(date)}, " +
                                $"{nouvelles.Count} lignes.", [id],
            new TraceGeste("facture", $"la pièce n° {nouvelle} du journal {journal}", id, "a cree", null, new { Origine = piece, Contrepassee = inverser, Date = date }));
    }

    /// <summary>mnuAddModele_Click (:2726-2776) : le modèle titré et ses lignes.</summary>
    private static async Task<IssueGeste> ModeleAsync(GesteEnCours geste, string journal, int piece, List<LigneEnBase> lignes, CancellationToken ct)
    {
        var titre = (geste.Valeur(SectionModele, ChampTitre) ?? "").Trim();
        if (titre.Length == 0 || titre == "^")
            return IssueGeste.Refuser(IssueGeste.Champ(SectionModele, ChampTitre, "Le titre du modèle est obligatoire. La création du modèle a été annulée."));
        if (titre.Length > 128) titre = titre[..128];
        var idModele = await geste.InsererAsync("v2.COMPTA_MODELE", "CMODL_ID_CMODL", new Dictionary<string, object?> { ["CMODL_LIBELLE"] = titre }, ct);
        foreach (var l in lignes)
            await geste.InsererAsync("v2.COMPTA_LIGNE_MODELE", "CLMOD_ID_CLMOD", new Dictionary<string, object?>
            {
                ["CLMOD_NUMERO_COMPTE"] = l.Compte, ["CLMOD_CODE_JOURNAL"] = journal, ["CLMOD_LIBELLE"] = l.Libelle, ["CLMOD_DEBIT"] = l.Debit, ["CLMOD_CREDIT"] = l.Credit,
                ["CLMOD_REFERENCE"] = l.Reference ?? "", ["CLMOD_DATE_CREATION"] = geste.Maintenant, ["CLMOD_ID_CMODL"] = idModele, ["CLMOD_ID_CFOUR_LC"] = l.Fournisseur,
            }, ct);
        var id = idModele.ToString(CultureInfo.InvariantCulture);
        return IssueGeste.Ecrit($"Modèle « {titre} » créé depuis la pièce n° {piece} du journal {journal} : {lignes.Count} lignes.", [id],
            new TraceGeste("reglage", $"le modèle de pièce « {titre} »", id, "a cree", null, new { Journal = journal, Piece = piece, Lignes = lignes.Count }));
    }
}

/// <summary>« Modèles d'écritures » (PROC_COMPTA_MODELES) : le titre, l'automatisation, sa suppression, la suppression du modèle (frmComptaModele.frm).</summary>
internal sealed class EcrivainModelesEcritures : IEcrivainEcran
{
    public string Procedure => "PROC_COMPTA_MODELES";
    public string Ecran => "Modèles d'écritures";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Modifier, TypeGeste.Supprimer, TypeGeste.Agir];

    internal const string ColTitre = "Titre", ColJournal = "Journal", ColProchaine = "Prochaine écriture", ColFin = "Date de fin", ColNombre = "Tous les",
                          ColPeriode = "Période";
    internal const string SupprimerAuto = "Supprimer l'automatisation";
    internal static readonly string[] Periodes = ["-", "Jour(s)", "Semaine(s)", "Mois(s)", "Année(s)"];
    private const string Incomplet = "Tous les paramètres ne sont pas remplis : il est impossible de créer l'automatisation. Pour supprimer une automatisation, utilisez « Supprimer l'automatisation ».";

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (!int.TryParse(geste.Demande.Ids.FirstOrDefault(), NumberStyles.None, CultureInfo.InvariantCulture, out var id)) return IssueGeste.Refuser("Choisissez un modèle.");
        string? titre = null; DateTime? prochaine = null, fin = null; int? nombre = null; string? periode = null;
        await using (var r = await geste.LireAsync("SELECT CMODL_LIBELLE, CMODL_DATE_PROCHAINE, CMODL_DATE_FIN, CMODL_PERIODE_NOMBRE, CMODL_PERIODE_TYPE FROM v2.COMPTA_MODELE WITH (UPDLOCK) WHERE CMODL_ID_CMODL = @id",
                         ct, new SqlParameter("@id", id)))
            if (await r.ReadAsync(ct))
            {
                titre = FormeLigne.Texte(r, "CMODL_LIBELLE"); prochaine = FormeLigne.DateDe(r, "CMODL_DATE_PROCHAINE"); fin = FormeLigne.DateDe(r, "CMODL_DATE_FIN");
                nombre = r.IsDBNull(3) ? null : Convert.ToInt32(r.GetValue(3), CultureInfo.InvariantCulture);
                periode = r.IsDBNull(4) ? null : Convert.ToString(r.GetValue(4), CultureInfo.InvariantCulture)?.Trim();
            }
        if (titre is null) return IssueGeste.Refuser($"Le modèle {id} est introuvable en base : relisez la liste.");
        var cle = id.ToString(CultureInfo.InvariantCulture);
        if (geste.Demande.Type == TypeGeste.Supprimer)
        {
            // cmdSuppModele_Click (:428-443) : ses lignes, puis le modèle (et son automatisation avec lui).
            await geste.EcrireAsync("DELETE FROM v2.COMPTA_LIGNE_MODELE WHERE CLMOD_ID_CMODL = @id", ct, new SqlParameter("@id", id));
            await geste.EcrireAsync("DELETE FROM v2.COMPTA_MODELE WHERE CMODL_ID_CMODL = @id", ct, new SqlParameter("@id", id));
            return IssueGeste.Ecrit($"Modèle « {titre} » supprimé, avec son automatisation.", [cle], new TraceGeste("reglage", $"le modèle de pièce « {titre} »", cle, "a supprime", new { Titre = titre }, null));
        }
        if (geste.Demande.Type == TypeGeste.Agir)
        {
            if (geste.Demande.Nom != SupprimerAuto) return IssueGeste.Refuser($"Geste « {geste.Demande.Nom} » inconnu des modèles : {SupprimerAuto}.");
            // cmdSuppAuto_Click (:405-426) : seulement s'il en a une.
            if (prochaine is null && fin is null && nombre is null && string.IsNullOrEmpty(periode)) return IssueGeste.Refuser($"Le modèle « {titre} » n'a pas d'automatisation.");
            await geste.EcrireAsync("UPDATE v2.COMPTA_MODELE SET CMODL_DATE_PROCHAINE = NULL, CMODL_DATE_FIN = NULL, CMODL_PERIODE_NOMBRE = NULL, CMODL_PERIODE_TYPE = NULL WHERE CMODL_ID_CMODL = @id",
                ct, new SqlParameter("@id", id));
            return IssueGeste.Ecrit($"Automatisation du modèle « {titre} » supprimée ; le modèle est gardé.", [cle],
                new TraceGeste("reglage", $"le modèle de pièce « {titre} »", cle, "a modifie", new { Prochaine = prochaine, Fin = fin, Nombre = nombre, Periode = periode }, new { Automatisation = false }));
        }
        // cmdMAJ_Click (:353-403) : l'automatisation se remplit en entier ou pas du tout.
        string? Lu(string col) => DemandeClotureeV2.Saisi(geste, col);
        var nouveauTitre = Lu(ColTitre)?.Trim() ?? titre;
        var sProchaine = Lu(ColProchaine) ?? (prochaine is { } p0 ? FormeLigne.Date(p0) : "");
        var sFin = Lu(ColFin) ?? (fin is { } f0 ? FormeLigne.Date(f0) : "");
        var sNombre = Lu(ColNombre) ?? nombre?.ToString(CultureInfo.InvariantCulture) ?? "";
        var sPeriode = Lu(ColPeriode) ?? (int.TryParse(periode, out var ip) && ip is > 0 and < 5 ? Periodes[ip] : "");
        var dProchaine = CriteresConsultation.Date(sProchaine);
        var dFin = CriteresConsultation.Date(sFin);
        var n = CriteresConsultation.Entier(sNombre);
        var typePeriode = Array.IndexOf(Periodes, sPeriode.Trim());
        var erreurs = new List<ChampEnErreur>();
        var auto = sProchaine.Trim().Length > 0;
        if (nouveauTitre.Length == 0) erreurs.Add(new ChampEnErreur(ColTitre, "Le titre du modèle est obligatoire."));
        if (auto)
        {
            if (dProchaine is null) erreurs.Add(new ChampEnErreur(ColProchaine, "Saisissez une date valide."));
            if (sFin.Trim().Length == 0) erreurs.Add(new ChampEnErreur(ColFin, Incomplet));
            else if (dFin is null) erreurs.Add(new ChampEnErreur(ColFin, "Saisissez une date valide."));
            if (n is not (>= 1 and <= 12)) erreurs.Add(new ChampEnErreur(ColNombre, "De 1 à 12. " + Incomplet));
            if (typePeriode <= 0) erreurs.Add(new ChampEnErreur(ColPeriode, "Jour(s), Semaine(s), Mois(s) ou Année(s). " + Incomplet));
            if (dProchaine is { } dp && dp.Date <= geste.Maintenant.Date)
                erreurs.Add(new ChampEnErreur(ColProchaine, "La date de la prochaine écriture ne peut pas être inférieure à la date du jour."));
            else if (dProchaine is { } dp2 && dFin is { } df && df.Date < dp2.Date)
                erreurs.Add(new ChampEnErreur(ColFin, "La date de fin ne peut pas être inférieure à la date de la prochaine écriture."));
        }
        else if (sFin.Trim().Length > 0 || sNombre.Trim().Length > 0 || (sPeriode.Trim().Length > 0 && sPeriode.Trim() != "-"))
            erreurs.Add(new ChampEnErreur(ColProchaine, Incomplet));
        if (erreurs.Count > 0) return IssueGeste.Refuser(erreurs[0].Message, erreurs);
        await geste.EcrireAsync("""
            UPDATE v2.COMPTA_MODELE SET CMODL_LIBELLE = @t, CMODL_DATE_PROCHAINE = @p, CMODL_DATE_FIN = @f, CMODL_PERIODE_NOMBRE = @n, CMODL_PERIODE_TYPE = @type
            WHERE CMODL_ID_CMODL = @id
            """, ct, new SqlParameter("@t", nouveauTitre.Length > 128 ? nouveauTitre[..128] : nouveauTitre), new SqlParameter("@p", auto ? dProchaine!.Value.Date : DBNull.Value),
            new SqlParameter("@f", auto ? dFin!.Value.Date : DBNull.Value), new SqlParameter("@n", auto ? n!.Value : DBNull.Value),
            new SqlParameter("@type", auto ? typePeriode.ToString(CultureInfo.InvariantCulture) : DBNull.Value), new SqlParameter("@id", id));
        return IssueGeste.Ecrit(auto
                ? $"Modèle « {nouveauTitre} » : écrit automatiquement tous les {n} {Periodes[typePeriode].ToLowerInvariant()} du {FormeLigne.Date(dProchaine)} au {FormeLigne.Date(dFin)}."
                : $"Modèle « {nouveauTitre} » enregistré, sans automatisation.", [cle],
            new TraceGeste("reglage", $"le modèle de pièce « {nouveauTitre} »", cle, "a modifie", new { Titre = titre, Prochaine = prochaine, Fin = fin, Nombre = nombre, Periode = periode },
                new { Titre = nouveauTitre, Prochaine = dProchaine, Fin = dFin, Nombre = n, Periode = typePeriode }));
    }
}

/// <summary>« Recherche d'écritures » (PROC_COMPTA_RECHERCHE) : l'export de la recherche et l'ouverture d'une pièce (frmComptaRecherche.frm).</summary>
internal sealed class EcrivainRechercheEcritures : IEcrivainEcran
{
    public string Procedure => "PROC_COMPTA_RECHERCHE";
    public string Ecran => "Recherche d'écritures";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    internal const string Exporter = "Éditer la recherche", Ouvrir = "Ouvrir la pièce";
    private static readonly string[] Entetes = ["Pièce", "Date", "Journal", "Compte", "Référence", "Libellé", "Débit", "Crédit", "Exercice", "Date pointage", "Date édition LC", "Date création"];

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        var ids = PiecesV2.Ids(geste);
        if (ids.Length == 0) return IssueGeste.Refuser("Aucune écriture n'est sélectionnée dans la liste.");
        if (geste.Demande.Nom == Ouvrir)
        {
            if (ids.Length != 1) return IssueGeste.Refuser("Cochez une seule écriture : sa pièce s'ouvre dans « Pièces comptables ».");
            string? exercice = null, journal = null, etat = null, nature = null; int piece = 0;
            await using (var r = await geste.LireAsync("""
                SELECT l.CLECR_CODE_EXERCICE, l.CLECR_CODE_JOURNAL, l.CLECR_NUMERO_PIECE, e.CEXER_ETAT_COMPTABLE, j.CJOUR_NATURE FROM v2.COMPTA_LIGNE_ECRITURE AS l
                LEFT JOIN v2.COMPTA_EXERCICE AS e ON e.CEXER_CODE_EXERCICE = l.CLECR_CODE_EXERCICE LEFT JOIN v2.COMPTA_JOURNAL AS j ON j.CJOUR_CODE_JOURNAL = l.CLECR_CODE_JOURNAL
                WHERE l.CLECR_ID_LIGNE_ECRITURE = @id
                """, ct, new SqlParameter("@id", ids[0])))
                if (await r.ReadAsync(ct))
                {
                    exercice = FormeLigne.Texte(r, "CLECR_CODE_EXERCICE").Trim(); journal = FormeLigne.Texte(r, "CLECR_CODE_JOURNAL").Trim();
                    piece = Convert.ToInt32(r.GetValue(2), CultureInfo.InvariantCulture); etat = r.IsDBNull(3) ? null : r.GetString(3).Trim();
                    nature = r.IsDBNull(4) ? "" : r.GetString(4);
                }
            if (exercice is null) return IssueGeste.Refuser("L'écriture cochée n'est plus en base : relancez la recherche.");
            if (etat is null) return IssueGeste.Refuser("L'exercice auquel appartient cette écriture est introuvable.");
            if (etat == ComptaGenerale.Cloture || journal == "CLOTURE") return IssueGeste.Refuser("Cette écriture est sur un exercice clôturé ou au journal de clôture : sa pièce ne se rouvre pas.");
            var id = $"{exercice}|{journal}|{piece}";
            return IssueGeste.OuvrirEcran($"Pièce n° {piece} du journal {journal} ouverte.", [ids[0].ToString(CultureInfo.InvariantCulture)],
                new OuvertureEcran("PROC_COMPTA_PIECES", ComptaGenerale.GroupeJournal(nature ?? ""), id, $"Pièce n° {piece} · {journal}"),
                new TraceGeste("facture", $"la pièce n° {piece} du journal {journal}", id, "a ouvert", null, null));
        }
        if (geste.Demande.Nom is not (null or Exporter)) return IssueGeste.Refuser($"Geste « {geste.Demande.Nom} » inconnu de la recherche d'écritures : {Exporter}, {Ouvrir}.");
        var lignes = new List<object?[]>();
        foreach (var lot in ids.Chunk(1000))
            await using (var r = await geste.LireAsync($"""
                SELECT CLECR_NUMERO_PIECE, CLECR_DATE_COMPTABLE, CLECR_CODE_JOURNAL, CLECR_NUMERO_COMPTE, CLECR_REFERENCE, CLECR_LIBELLE,
                       CASE WHEN CLECR_DEBIT <> 0 THEN CLECR_DEBIT END, CASE WHEN CLECR_CREDIT <> 0 THEN CLECR_CREDIT END, CLECR_CODE_EXERCICE,
                       CLECR_DATE_POINTAGE, CLECR_DATE_EDITION_LC, CLECR_DATE_CREATION
                FROM v2.COMPTA_LIGNE_ECRITURE WHERE CLECR_ID_LIGNE_ECRITURE IN ({string.Join(",", lot)})
                ORDER BY CLECR_DATE_COMPTABLE, CLECR_NUMERO_PIECE, CLECR_NUMERO_COMPTE
                """, ct))
                while (await r.ReadAsync(ct))
                {
                    var l = new object?[r.FieldCount];
                    for (var k = 0; k < r.FieldCount; k++) l[k] = r.IsDBNull(k) ? DBNull.Value : r.GetValue(k) is DateTime d ? d.Date : r.GetValue(k);
                    lignes.Add(l);
                }
        if (lignes.Count == 0) return IssueGeste.Refuser("Les écritures cochées ne sont plus en base : relancez la recherche.");
        const string nom = "Ecritures comptables";
        var classeur = ClasseurExcel.Ecrire(nom, Entetes, lignes);
        const string fichier = "Ecritures-comptables.xlsx";
        return new IssueGeste.Fait($"« {nom} » : {lignes.Count} écriture{(lignes.Count > 1 ? "s" : "")}, classeur enregistré sur le poste ({fichier}).",
            [new TraceGeste("facture", "l'export de la recherche d'écritures", null, "a ouvert", null, new { Lignes = lignes.Count, Fichier = fichier })],
            [.. ids.Select(i => i.ToString(CultureInfo.InvariantCulture))])
        { Fichier = new FichierGeste(fichier, Convert.ToBase64String(classeur)) { EnBase64 = true } };
    }
}

/// <summary>« Import d'écritures » (PROC_COMPTA_IMPORT) : un fichier de pièces intégré, aux formats de RIG v2 (frmComptaImport.frm).</summary>
internal sealed class EcrivainImportEcritures : IEcrivainEcran
{
    public string Procedure => "PROC_COMPTA_IMPORT";
    public string Ecran => "Import d'écritures";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Ajouter, TypeGeste.Agir];

    internal const string ParamFichier = "Fichier d'écritures", ParamType = "Format";
    internal const string Macon = "Macon", LeHavre = "Le Havre", Fec = "FEC";

    private static IssueGeste Rouge(string champ, string message) => IssueGeste.Refuser(new ChampEnErreur(champ, message));

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        var saisie = geste.Demande.Valeurs.GetValueOrDefault(ParamFichier)?.Trim() ?? "";
        if (saisie.Length == 0) return Rouge(ParamFichier, CreationV2.Obligatoire(ParamFichier));
        var barre = saisie.IndexOf('|', StringComparison.Ordinal);
        var nomFichier = barre > 0 ? saisie[..barre] : "fichier";
        string texte;
        try { texte = System.Text.Encoding.Latin1.GetString(Convert.FromBase64String(barre > 0 ? saisie[(barre + 1)..] : saisie)); }
        catch (FormatException) { return Rouge(ParamFichier, "Le fichier choisi ne semble pas être au format attendu. Intégration impossible."); }
        var type = (geste.Demande.Valeurs.GetValueOrDefault(ParamType) ?? "").Trim();
        if (type.Length == 0) type = nomFichier.Contains("FEC", StringComparison.OrdinalIgnoreCase) ? Fec : Macon;
        var lignes = texte.Replace("\r", "", StringComparison.Ordinal).Split('\n');
        var exercices = await ComptaGenerale.ExercicesAsync(geste, ct);
        return type switch
        {
            Macon => await MaconAsync(geste, lignes, exercices, ct),
            LeHavre or Fec => await AvecCreationAsync(geste, lignes, exercices, type == Fec, nomFichier, ct),
            _ => Rouge(ParamType, $"Format « {type} » inconnu : {Macon}, {LeHavre} ou {Fec}."),
        };
    }

    /// <summary>Le format « Macon » (m_lecturefichier :399-498, cmdIntegration_Click :275-332) : colonne 1 vide = fin de pièce ; 3 la date, 4 le compte,
    /// 6 la référence, 9 le libellé, 11 le débit, 12 le crédit ; un seul exercice ouvert, des comptes connus, pas de banque sur un exercice pré-clôturé.</summary>
    private static async Task<IssueGeste> MaconAsync(GesteEnCours geste, string[] lignes, List<ComptaGenerale.Exercice> exercices, CancellationToken ct)
    {
        var pieces = new List<List<PiecesComptablesV2.Ligne>>();
        var courante = new List<PiecesComptablesV2.Ligne>();
        string? exercice = null;
        var inconnus = new List<string>();
        var bancaire = false;
        foreach (var brute in lignes.Skip(1))
        {
            var c = brute.Split(';');
            string C(int i) => i - 1 < c.Length ? c[i - 1].Trim() : "";
            if (C(1).Length == 0) { if (courante.Count > 0) { pieces.Add(courante); courante = []; } continue; }
            var compte = C(4);
            bool connu;
            await using (var r = await geste.LireAsync("SELECT 1 FROM v2.COMPTA_COMPTE WHERE CCPTE_NUMERO_COMPTE = @c", ct, new SqlParameter("@c", compte)))
                connu = await r.ReadAsync(ct);
            if (!connu)
            {
                inconnus.Add(compte);
                if (compte.StartsWith("512", StringComparison.Ordinal) || compte.StartsWith("530", StringComparison.Ordinal) || compte.StartsWith("514", StringComparison.Ordinal)) bancaire = true;
            }
            if (CriteresConsultation.Date(C(3)) is not { } date) return Rouge(ParamFichier, $"La date « {C(3)} » ne se lit pas. Le fichier choisi ne semble pas être au format attendu.");
            var exo = ComptaGenerale.ExerciceDuJour(exercices, date, true);
            if (exo is null) return Rouge(ParamFichier, "Le fichier choisi contient des écritures qui concernent un exercice fermé. Le traitement est annulé.");
            if (exercice is not null && exo.Code != exercice) return Rouge(ParamFichier, "Le fichier choisi contient des écritures qui concernent plusieurs exercices. Le traitement est annulé.");
            exercice = exo.Code;
            var (debit, _) = PiecesComptablesV2.Montant(C(11));
            var (credit, _) = PiecesComptablesV2.Montant(C(12));
            // m_MouvementerCompte (:334-368) : au débit si la colonne 11 est remplie et non nulle, sinon au crédit ; un montant nul n'écrit rien.
            var auDebit = debit is { } d && d != 0;
            var montant = decimal.Round(auDebit ? debit!.Value : credit ?? 0m, 2);
            if (montant == 0) continue;
            var debitFinal = auDebit == (montant > 0);
            courante.Add(new PiecesComptablesV2.Ligne(compte, debitFinal ? Math.Abs(montant) : 0, debitFinal ? 0 : Math.Abs(montant), C(9), C(6), date.Date, true));
        }
        if (courante.Count > 0) pieces.Add(courante);
        if (inconnus.Count > 0)
            return Rouge(ParamFichier, $"Le(s) compte(s) suivant(s) n'existe(nt) pas dans votre plan comptable : {string.Join(", ", inconnus.Distinct())}. Le traitement est annulé.");
        if (pieces.Count == 0) return Rouge(ParamFichier, "Le fichier ne contient aucune pièce.");
        if (bancaire && exercices.First(e => e.Code == exercice).Etat == ComptaGenerale.PreCloture)
            return Rouge(ParamFichier, "L'exercice concerné est pré-clôturé et le fichier contient des écritures ventilant des comptes bancaires. Le traitement est annulé.");
        var numeros = new List<int>();
        foreach (var p in pieces)
        {
            var (n, refus) = await PiecesComptablesV2.InsererAsync(geste, exercice!, "OD", p, ct);
            if (n is null) return Rouge(ParamFichier, refus!);
            numeros.Add(n.Value);
        }
        return IssueGeste.Ecrit($"L'intégration s'est correctement déroulée. {pieces.Count} pièces ont été créées au journal OD (exercice {exercice}, n° {numeros.Min()} à {numeros.Max()}).",
            [.. numeros.Select(n => $"{exercice}|OD|{n}")], new TraceGeste("facture", "l'import d'écritures (format Macon)", null, "a cree", null, new { Pieces = numeros, Exercice = exercice }));
    }

    /// <summary>« Le Havre » (« ; », 8 champs : journal, date, compte, libellé du compte, -, libellé, débit, crédit : :545-620) et le FEC (tabulation ou
    /// « | » : :622-720) : journaux et comptes créés s'ils manquent (CreateJournal, CreateCompte), une pièce par solde nul (Le Havre) ou par numéro
    /// (FEC), au compteur du journal ; chaque pièce équilibrée (CreerPiece), non modifiable.</summary>
    private static async Task<IssueGeste> AvecCreationAsync(GesteEnCours geste, string[] lignes, List<ComptaGenerale.Exercice> exercices, bool fec, string nomFichier,
                                                            CancellationToken ct)
    {
        ComptaGenerale.Exercice? exoFec = null;
        if (fec)
        {
            var i = nomFichier.IndexOf("FEC", StringComparison.OrdinalIgnoreCase);
            if (i < 0 || nomFichier.Length < i + 11 || !DateTime.TryParseExact(nomFichier.Substring(i + 3, 8), "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var finFec))
                return Rouge(ParamFichier, "Le nom d'un fichier FEC porte sa date de clôture (…FECaaaammjj…) : exercice introuvable !");
            exoFec = exercices.FirstOrDefault(e => (e.Cloture ?? DateTime.MaxValue) >= finFec && e.Ouverture < finFec);
            if (exoFec is null) return Rouge(ParamFichier, "Exercice introuvable !");
        }
        var pieces = new List<(string Journal, ComptaGenerale.Exercice Exo, List<PiecesComptablesV2.Ligne> Lignes)>();
        List<PiecesComptablesV2.Ligne>? courante = null;
        string? journalCourant = null, pieceLue = null;
        ComptaGenerale.Exercice? exoCourant = null;
        decimal solde = 0;
        var journauxCrees = new List<string>();
        var comptesCrees = new List<string>();
        static decimal Mt(string s) { var v = s.Trim().Replace(" ", "", StringComparison.Ordinal); return v is "" or "-" ? 0 : CriteresConsultation.Montant(v) ?? 0; }
        foreach (var brute in lignes)
        {
            if (brute.Trim().Length == 0) continue;
            var t = fec ? brute.Replace('\t', '|').Split('|') : brute.Split(';');
            if (fec && (t.Length < 13 || t[0].Trim().Length == 0 || t[0].Trim() == "JournalCode")) continue;
            if (!fec && t.Length != 8) return Rouge(ParamFichier, $"Erreur de format sur la ligne {brute}");
            string journal, libelleJournal, compte, libelleCompte, libelle, reference; DateTime date; decimal debit, credit; string? numero = null;
            if (fec)
            {
                journal = t[0].Trim(); libelleJournal = t[1].Trim(); compte = t[4].Trim(); libelleCompte = t[5].Trim(); reference = t[8].Trim(); libelle = t[10].Trim();
                numero = t[2].Contains('.', StringComparison.Ordinal) ? t[2][..t[2].IndexOf('.', StringComparison.Ordinal)] : t[2];
                if (!DateTime.TryParseExact(t[3].Trim(), "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out date)) return Rouge(ParamFichier, $"Date illisible sur la ligne {brute}");
                debit = Mt(t[11]); credit = Mt(t[12]);
            }
            else
            {
                journal = t[0].Trim(); libelleJournal = journal; compte = t[2].Trim(); libelleCompte = t[3].Trim(); reference = t[3].Trim(); libelle = t[5].Trim();
                if (CriteresConsultation.Date(t[1]) is not { } d) return Rouge(ParamFichier, $"Erreur de format sur la ligne {brute}");
                date = d; debit = Mt(t[6]); credit = Mt(t[7]);
            }
            var exo = exoFec ?? exercices.FirstOrDefault(e => (e.Cloture ?? DateTime.MaxValue) >= date.Date && e.Ouverture < date.Date.AddDays(1));
            if (exo is null) return Rouge(ParamFichier, "Exercice introuvable !");
            if (await CreerJournalAsync(geste, journal, libelleJournal, ct)) journauxCrees.Add(journal);
            var (numeroCompte, cree) = await CreerCompteAsync(geste, compte, libelleCompte, ct);
            if (cree) comptesCrees.Add(numeroCompte);
            var nouvelle = fec ? numero != pieceLue || journal != journalCourant : courante is { Count: > 0 } && solde == 0;
            if (courante is null || nouvelle)
            {
                if (courante is { Count: > 0 }) pieces.Add((journalCourant!, exoCourant!, courante));
                courante = [];
                solde = 0;
            }
            journalCourant = journal; exoCourant = exo; pieceLue = numero;
            courante.Add(new PiecesComptablesV2.Ligne(numeroCompte, debit, credit, libelle, reference, date.Date, false));
            solde = decimal.Round(solde + debit - credit, 2);
        }
        if (courante is { Count: > 0 }) pieces.Add((journalCourant!, exoCourant!, courante));
        if (pieces.Count == 0) return Rouge(ParamFichier, "Le fichier ne contient aucune pièce.");
        var faites = new List<string>();
        foreach (var (journal, exo, p) in pieces)
        {
            var s = p.Sum(l => l.Credit - l.Debit);
            if (decimal.Round(s, 2) != 0)
                return Rouge(ParamFichier, $"La pièce n°{faites.Count + 1} n'est pas équilibrée (Solde de la pièce : {s.ToString("0.00", ComptaGenerale.Francais)}. La validation est interrompue.");
            var (n, refus) = await PiecesComptablesV2.InsererAsync(geste, exo.Code, journal, p, ct);
            if (n is null) return Rouge(ParamFichier, refus!);
            faites.Add($"{exo.Code}|{journal}|{n}");
        }
        return IssueGeste.Ecrit($"L'intégration du fichier {nomFichier} est terminée : {faites.Count} pièces créées" +
                                (journauxCrees.Count > 0 ? $", journaux créés : {string.Join(", ", journauxCrees.Distinct())}" : "") +
                                (comptesCrees.Count > 0 ? $", comptes créés : {string.Join(", ", comptesCrees.Distinct())}" : "") + ".",
            [.. faites], new TraceGeste("facture", $"l'import d'écritures ({(fec ? "FEC" : "Le Havre")})", null, "a cree", null, new { Pieces = faites, Journaux = journauxCrees, Comptes = comptesCrees }));
    }

    /// <summary>CreateJournal (:880-892) : un journal d'OD au compteur GENERAL s'il n'existe pas.</summary>
    private static async Task<bool> CreerJournalAsync(GesteEnCours geste, string code, string libelle, CancellationToken ct)
    {
        await using (var r = await geste.LireAsync("SELECT 1 FROM v2.COMPTA_JOURNAL WHERE CJOUR_CODE_JOURNAL = @c", ct, new SqlParameter("@c", code)))
            if (await r.ReadAsync(ct)) return false;
        await geste.EcrireAsync("""
            INSERT INTO v2.COMPTA_JOURNAL (CJOUR_CODE_JOURNAL, CJOUR_CODE_COMPTEUR, CJOUR_LIBELLE, CJOUR_COMPTE_CONTREPARTIE, CJOUR_NATURE, CJOUR_DATE_CREATION, CJOUR_ID_UTILISATEUR)
            VALUES (@c, 'GENERAL', @l, NULL, 'OD', @d, @u)
            """, ct, new SqlParameter("@c", code), new SqlParameter("@l", libelle.Length > 0 ? libelle : code), new SqlParameter("@d", geste.Maintenant),
            new SqlParameter("@u", (object?)await DemandeClotureeV2.UtilisateurV2Async(geste, ct) ?? DBNull.Value));
        return true;
    }

    /// <summary>CreateCompte (:894-925) : le numéro complété de zéros à 8 chiffres (coupé au-delà), sa nature par la classe, pointable en 51.</summary>
    private static async Task<(string Numero, bool Cree)> CreerCompteAsync(GesteEnCours geste, string code, string libelle, CancellationToken ct)
    {
        var numero = code.PadRight(8, '0');
        if (numero.Length > 8) numero = numero[..8];
        await using (var r = await geste.LireAsync("SELECT 1 FROM v2.COMPTA_COMPTE WHERE CCPTE_NUMERO_COMPTE = @c", ct, new SqlParameter("@c", numero)))
            if (await r.ReadAsync(ct)) return (numero, false);
        await geste.EcrireAsync("""
            INSERT INTO v2.COMPTA_COMPTE (CCPTE_NUMERO_COMPTE, CCPTE_LIBELLE, CCPTE_NATURE, CCPTE_CENTRALISABLE, CCPTE_POINTABLE, CCPTE_SENS_SAISIE, CCPTE_DATE_MODIF)
            VALUES (@c, @l, @n, 0, @p, 'M', @d)
            """, ct, new SqlParameter("@c", numero), new SqlParameter("@l", (libelle.Length > 70 ? libelle[..70] : libelle) is { Length: > 0 } l ? l : numero),
            new SqlParameter("@n", EcrivainPlanComptable.NatureProposee(numero)), new SqlParameter("@p", numero.StartsWith("51", StringComparison.Ordinal)), new SqlParameter("@d", geste.Maintenant));
        return (numero, true);
    }
}

/// <summary>« Lettres-chèques des fournisseurs » (PROC_COMPTA_LCFOURN) : les lettres-chèques et la liste des écritures (frmComptaLCFournisseurs.frm).</summary>
internal sealed class EcrivainLcFournisseurs : IEcrivainEcran
{
    public string Procedure => "PROC_COMPTA_LCFOURN";
    public string Ecran => "LC des fournisseurs";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    internal const string Imprimer = "Imprimer les lettres-chèques", Liste = "Liste des écritures";
    internal const string ParamNumero = "N° de la première lettre-chèque", ParamReporter = "Reporter le n° du chèque en référence";
    private const string Processus = "COMPTAFOURN";

    private sealed record Ecriture(long Id, int Piece, DateTime Date, string Reference, string Libelle, decimal Montant, string Code, string Nom, string Adresse, int Banque,
                                   string? Modele, long? Compteur);

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        var nom = geste.Demande.Nom ?? Imprimer;
        if (nom is not (Imprimer or Liste)) return IssueGeste.Refuser($"Geste « {nom} » inconnu des lettres-chèques fournisseurs : {Imprimer}, {Liste}.");
        var ids = PiecesV2.Ids(geste);
        if (ids.Length == 0) return IssueGeste.Refuser("Aucune écriture n'est sélectionnée dans la liste.");
        var lues = new List<Ecriture>();
        await using (var r = await geste.LireAsync($"""
            SELECT l.CLECR_ID_LIGNE_ECRITURE, l.CLECR_NUMERO_PIECE, l.CLECR_DATE_COMPTABLE, l.CLECR_REFERENCE, l.CLECR_LIBELLE, l.CLECR_CREDIT,
                   f.CFOUR_CODE_FOURNISSEUR, f.CFOUR_DESIGNATION, f.CFOUR_LIGNE_ADRESSE, f.CFOUR_SUITE_ADRESSE, f.CFOUR_CODE_POSTAL, f.CFOUR_VILLE,
                   b.BANQU_ID_BANQU, b.BANQU_LC_MODELE, b.BANQU_LC_COMPTEUR
            FROM v2.COMPTA_LIGNE_ECRITURE AS l WITH (UPDLOCK) INNER JOIN v2.COMPTA_FOURNISSEUR AS f ON l.CLECR_ID_CFOUR_LC = f.CFOUR_ID_CFOUR
            INNER JOIN v2.BANQUE AS b ON l.CLECR_NUMERO_COMPTE = b.BANQU_COMPTE
            WHERE l.CLECR_ID_LIGNE_ECRITURE IN ({string.Join(",", ids)}) AND l.CLECR_DATE_EDITION_LC IS NULL AND b.BANQU_POUR_LC_FOUR = 1
            ORDER BY l.CLECR_DATE_COMPTABLE, l.CLECR_ID_LIGNE_ECRITURE
            """, ct))
            while (await r.ReadAsync(ct))
            {
                string T(int i) => r.IsDBNull(i) ? "" : Convert.ToString(r.GetValue(i), CultureInfo.InvariantCulture)!.Trim();
                lues.Add(new Ecriture(Convert.ToInt64(r.GetValue(0), CultureInfo.InvariantCulture), Convert.ToInt32(r.GetValue(1), CultureInfo.InvariantCulture), r.GetDateTime(2),
                    T(3), T(4), r.IsDBNull(5) ? 0 : r.GetDecimal(5), T(6), T(7), $"{$"{T(8)} {T(9)}".Trim()}\r\n{$"{T(10)} {T(11)}".Trim()}",
                    Convert.ToInt32(r.GetValue(12), CultureInfo.InvariantCulture), r.IsDBNull(13) ? null : T(13), r.IsDBNull(14) ? null : Convert.ToInt64(r.GetValue(14), CultureInfo.InvariantCulture)));
            }
        var erreurs = ids.Where(i => lues.All(l => l.Id != i)).Select(i => IssueGeste.Ligne(i.ToString(CultureInfo.InvariantCulture),
            "Cette écriture n'a plus de lettre-chèque à éditer (déjà éditée, ou sa banque ne fait plus les lettres-chèques fournisseurs) : relisez la liste.")).ToList();
        if (lues.Count == 0) return IssueGeste.Refuser(erreurs[0].Message, erreurs);
        if (lues.Select(l => l.Banque).Distinct().Count() > 1) return IssueGeste.Refuser("Les écritures cochées sont sur plusieurs banques : éditez-les banque par banque.");
        static string Sql(string s) => s.Replace("'", "''", StringComparison.Ordinal);
        static string Mt(decimal m) => m.ToString("0.00", CultureInfo.InvariantCulture);
        if (nom == Liste)
        {
            // EditListeEcritures (:876-965) : « Expresso_ListeLCFourn.rpt », sans écriture.
            var valeurs = string.Join(", ", lues.Select(l => $"({l.Id}, {l.Piece}, '{l.Date:yyyyMMdd}', '{Sql(l.Reference)}', '{Sql(l.Libelle)}', {Mt(l.Montant)}, '{Sql(l.Code)}', '{Sql(l.Nom)}')"));
            var requete = "SELECT ID_ECRITURE, NUM_PIECE, DATE, REFERENCES_LIGNE, LIBELLE, MONTANT, CODE_FOURN, NOM_FOURN FROM (VALUES " + valeurs +
                          ") AS T(ID_ECRITURE, NUM_PIECE, DATE, REFERENCES_LIGNE, LIBELLE, MONTANT, CODE_FOURN, NOM_FOURN)";
            var (_, edition) = await EncaissementsExpresso.PoserEditionAsync(geste, new EditionsEtatsV2.Etat(Processus, "Liste des lettres chèques fournisseurs à éditer",
                "Expresso_ListeLCFourn.rpt", requete, lues.Count, lues.Sum(l => l.Montant)), "", ct);
            return new IssueGeste.Fait($"« Liste des lettres chèques fournisseurs à éditer » : {lues.Count} écriture{(lues.Count > 1 ? "s" : "")}, dans la file des éditions.",
                [new TraceGeste("facture", "la liste des lettres-chèques fournisseurs", null, "a ouvert", null, new { Lignes = lues.Count })], [.. lues.Select(l => l.Id.ToString(CultureInfo.InvariantCulture))])
            { Editions = [edition], Erreurs = [.. erreurs] };
        }
        var banque = lues[0];
        var saisi = (DemandeClotureeV2.Saisi(geste, ParamNumero) ?? "").Trim();
        long numero;
        if (saisi.Length == 0) numero = banque.Compteur ?? 1;
        else if (saisi.All(char.IsAsciiDigit) && saisi.Length <= 9) numero = long.Parse(saisi, CultureInfo.InvariantCulture);
        else return IssueGeste.Refuser(new ChampEnErreur(ParamNumero, "Le numéro de la lettre-chèque ne se saisit qu'en chiffres."));
        var reporter = CriteresConsultation.OuiNon(DemandeClotureeV2.Saisi(geste, ParamReporter)) == true;
        var lignesEtat = new List<string>();
        var n = numero;
        var traces = new List<TraceGeste>();
        var bodacc = await DemandeClotureeV2.TableAsync(geste, "v2.BODACC_PAIEMENT", ct);
        foreach (var l in lues)
        {
            lignesEtat.Add($"({l.Id}, '{Sql(l.Nom)}', '{Sql(l.Adresse)}', '{Sql(l.Libelle)}', '{Sql(l.Reference)}', '{n} ', '{Sql(l.Montant.ToString("# ### ###.00", ComptaGenerale.Francais).Trim())}', " +
                            $"'{Sql(NombreEnLettres.Euros(l.Montant))}', '{l.Date:yyyyMMdd}', {Mt(l.Montant)})");
            // MaJCompteur (:844-874).
            await geste.EcrireAsync($"UPDATE v2.COMPTA_LIGNE_ECRITURE SET CLECR_DATE_EDITION_LC = @d{(reporter ? ", CLECR_REFERENCE = @ref" : "")} WHERE CLECR_ID_LIGNE_ECRITURE = @id", ct,
                new SqlParameter("@d", geste.Maintenant.Date), new SqlParameter("@ref", $"CH N°{n}"), new SqlParameter("@id", l.Id));
            if (bodacc)
                await geste.EcrireAsync("UPDATE v2.BODACC_PAIEMENT SET BODPA_NUM_TITRE = @t WHERE BODPA_NUMERO_PIECE = @p AND BODPA_DATE_PAIEMENT = @d", ct,
                    new SqlParameter("@t", n.ToString(CultureInfo.InvariantCulture)), new SqlParameter("@p", l.Piece), new SqlParameter("@d", l.Date.Date));
            traces.Add(new TraceGeste("facture", $"la lettre-chèque n° {n} de {l.Nom}", l.Id.ToString(CultureInfo.InvariantCulture), "a valide", null,
                new { Numero = n, l.Montant, Fournisseur = l.Code, Reference = reporter ? $"CH N°{n}" : l.Reference }));
            n++;
        }
        await geste.EcrireAsync("UPDATE v2.BANQUE SET BANQU_LC_COMPTEUR = @n WHERE BANQU_ID_BANQU = @b", ct, new SqlParameter("@n", n), new SqlParameter("@b", banque.Banque));
        var requeteLc = $"SELECT ID_LIGNE, NOM_FOURNISSEUR, ADRESSE_FOURNISSEUR, LIBELLE, REFERENCE, NUM_CHEQUE, MONTANTCHEQUE, MONTANTLETTRES, DATE, MONTANT FROM (VALUES {string.Join(", ", lignesEtat)}) " +
                        "AS T(ID_LIGNE, NOM_FOURNISSEUR, ADRESSE_FOURNISSEUR, LIBELLE, REFERENCE, NUM_CHEQUE, MONTANTCHEQUE, MONTANTLETTRES, DATE, MONTANT)";
        var editions = new List<EditionGeste>
        {
            (await EncaissementsExpresso.PoserEditionAsync(geste, new EditionsEtatsV2.Etat(Processus, $"Lettres-chèques fournisseurs n° {numero} à {n - 1}", $"{banque.Modele}_Fournisseurs.rpt",
                requeteLc, lues.Count, lues.Sum(l => l.Montant)), "", ct)).Edition,
        };
        if (await DemandeClotureeV2.ParametreGreffeAsync(geste, "GRPAR_DUPLICATA_LETTRE_CHEQUE", ct) is { } dup && Convert.ToBoolean(dup, CultureInfo.InvariantCulture))
            editions.Add((await EncaissementsExpresso.PoserEditionAsync(geste, new EditionsEtatsV2.Etat(Processus, $"Lettres-chèques fournisseurs n° {numero} à {n - 1} (duplicata)",
                "Expresso_CHEQUE_FOURNISSEURSD.rpt", requeteLc, lues.Count, lues.Sum(l => l.Montant)), "", ct)).Edition);
        return new IssueGeste.Fait($"Lettres-chèques fournisseurs n° {numero} à {n - 1} ({lues.Count}, {ComptaGenerale.Euros(lues.Sum(l => l.Montant))}) : écritures marquées éditées le " +
                                   $"{FormeLigne.Date(geste.Maintenant)}{(reporter ? ", n° du chèque reporté en référence" : "")} ; prochaine lettre-chèque : n° {n}. " +
                                   $"{(editions.Count > 1 ? "Les lettres et leur duplicata sont" : "Les lettres sont")} dans la file des éditions." +
                                   (erreurs.Count > 0 ? $" {erreurs.Count} écriture{(erreurs.Count > 1 ? "s" : "")} refusée{(erreurs.Count > 1 ? "s" : "")}, en rouge." : ""),
            [.. traces], [.. lues.Select(l => l.Id.ToString(CultureInfo.InvariantCulture))]) { Editions = [.. editions], Erreurs = [.. erreurs] };
    }
}

/// <summary>« Correction d'erreur » (PROC_MOULINETTEPC) : le compte client d'une PC qui n'en a pas, la demande d'une facture qui n'en a pas (FrmTraitement.frm).</summary>
internal sealed class EcrivainCorrectionErreur : IEcrivainEcran
{
    public string Procedure => "PROC_MOULINETTEPC";
    public string Ecran => "Correction d'erreur";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    internal const string CreerClient = "Créer le compte client", CreerDemande = "Créer la demande";
    internal const string GroupePc = "PC sans compte client", GroupeFacture = "Factures sans demande";

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        var nom = geste.Demande.Nom;
        if (nom is not (CreerClient or CreerDemande)) return IssueGeste.Refuser($"Geste « {nom} » inconnu de la correction d'erreur : {CreerClient}, {CreerDemande}.");
        if (geste.Demande.Ids.Length == 0) return IssueGeste.Refuser(nom == CreerClient ? "Cochez au moins une PC sans compte client." : "Cochez au moins une facture sans demande.");
        return nom == CreerClient ? await ClientsAsync(geste, ct) : await DemandesAsync(geste, ct);
    }

    /// <summary>cmdLancer_Click (:391-459) et m_CreeCLiCompteFromEntreprise (:760-860), PC par PC.</summary>
    private static async Task<IssueGeste> ClientsAsync(GesteEnCours geste, CancellationToken ct)
    {
        // Form_Load (:634-641) : le client « N_AFFECT » vaut « sans compte ».
        var nonAffecte = 0;
        await using (var r = await geste.LireAsync("SELECT TOP (1) Id FROM rec.Client WHERE Abrege = 'N_AFFECT'", ct))
            if (await r.ReadAsync(ct)) nonAffecte = r.GetInt32(0);
        var erreurs = new List<ChampEnErreur>();
        var traces = new List<TraceGeste>();
        foreach (var cle in geste.Demande.Ids)
        {
            if (!int.TryParse(cle, NumberStyles.None, CultureInfo.InvariantCulture, out var idPc)) { erreurs.Add(IssueGeste.Ligne(cle, "Cette ligne ne se lit pas : relisez la liste.")); continue; }
            string? numeroPc = null; int? entreprise = null; int? client = null;
            await using (var r = await geste.LireAsync("SELECT PRCLL_NUM_PC, PRCLL_ID_RPRTR, PRCLL_ID_CLIEN FROM v2.PROCEDURE_COLLECTIVE WITH (UPDLOCK) WHERE PRCLL_ID_PRCLL = @id", ct,
                             new SqlParameter("@id", idPc)))
                if (await r.ReadAsync(ct))
                {
                    numeroPc = FormeLigne.Texte(r, "PRCLL_NUM_PC").Trim(); entreprise = r.IsDBNull(1) ? null : Convert.ToInt32(r.GetValue(1), CultureInfo.InvariantCulture);
                    client = r.IsDBNull(2) ? null : Convert.ToInt32(r.GetValue(2), CultureInfo.InvariantCulture);
                }
            if (numeroPc is null) { erreurs.Add(IssueGeste.Ligne(cle, "Cette procédure n'est plus en base : relisez la liste.")); continue; }
            if (client is { } c0 && c0 != nonAffecte) { erreurs.Add(IssueGeste.Ligne(cle, $"La PC {numeroPc} a déjà un compte client.")); continue; }
            string? civilite = null, designation = null; int? adresse = null;
            if (entreprise is { } e)
                await using (var r = await geste.LireAsync("SELECT Civilite, Denomination, IdAdresse FROM rcs.Identite WHERE Id = @e", ct, new SqlParameter("@e", e)))
                    if (await r.ReadAsync(ct)) { civilite = FormeLigne.Texte(r, "Civilite").Trim(); designation = FormeLigne.Texte(r, "Denomination").Trim(); adresse = r.IsDBNull(2) ? null : r.GetInt32(2); }
            if (designation is null) { erreurs.Add(IssueGeste.Ligne(cle, $"Erreur grave : on ne trouve pas l'entreprise correspondant à l'id passé : {entreprise}")); continue; }
            if (adresse is null) { erreurs.Add(IssueGeste.Ligne(cle, $"Impossible de trouver l'adresse de la PC, pas d'adresse dans l'entreprise. NumPC : {numeroPc}")); continue; }
            var nomClient = civilite!.ToUpperInvariant() == "PM" ? designation : $"{civilite} {designation}".Trim();
            var abrege = numeroPc.Length > 8 ? numeroPc[^8..] : numeroPc;
            var id = await geste.InsererAsync("rec.Client", "Id", new Dictionary<string, object?>
            {
                ["Abrege"] = abrege, ["NumeroCompte"] = "41100199", ["Nom"] = nomClient.Length > 255 ? nomClient[..255] : nomClient, ["Type"] = "C", ["Civilite"] = "",
                ["Statut"] = "A", ["Groupe"] = "PC", ["ModePaiement"] = "CH", ["AssujettiTva"] = true, ["ReleveFacture"] = true, ["EstComptePc"] = true,
                ["EstCompteWeb"] = false, ["DateDerniereModification"] = geste.Maintenant.Date, ["BlocNotes"] = "Client crée automatiquement par la moulinette PC",
            }, ct);
            await CreationPcV2.AjouterAdresseClientAsync(geste, id, adresse.Value, ct);
            await geste.EcrireAsync("UPDATE v2.PROCEDURE_COLLECTIVE SET PRCLL_ID_CLIEN = @c WHERE PRCLL_ID_PRCLL = @id", ct, new SqlParameter("@c", id), new SqlParameter("@id", idPc));
            traces.Add(new TraceGeste("client", $"le compte client {abrege} de la PC {numeroPc}", id.ToString(CultureInfo.InvariantCulture), "a cree", null,
                new { Pc = numeroPc, Client = id, Abrege = abrege, Nom = nomClient }));
        }
        if (traces.Count == 0) return IssueGeste.Refuser(erreurs[0].Message, erreurs);
        return new IssueGeste.Fait($"TRAITEMENT TERMINE AVEC SUCCES : {traces.Count} compte{(traces.Count > 1 ? "s" : "")} client créé{(traces.Count > 1 ? "s" : "")} pour les PC sans client." +
                                   (erreurs.Count > 0 ? $" {erreurs.Count} PC refusée{(erreurs.Count > 1 ? "s" : "")}, en rouge." : ""),
            [.. traces], [.. traces.Select(t => t.IdObjet!)]) { Erreurs = [.. erreurs] };
    }

    /// <summary>cmdLancer2_Click (:461-600), facture par facture : l'arrivée et la demande FACT validée « Récupération facture sans demande » de son
    /// affaire, puis ARTUT_NUM_DEMANDE et FACTU_NUM_DEMANDE.</summary>
    private static async Task<IssueGeste> DemandesAsync(GesteEnCours geste, CancellationToken ct)
    {
        var erreurs = new List<ChampEnErreur>();
        var traces = new List<TraceGeste>();
        var faites = new List<string>();
        var colonnes = await EditionsV2.ColonnesAsync(geste, "v2.DEMANDE", ct);
        foreach (var numero in geste.Demande.Ids)
        {
            int? affaire = null;
            var trouvee = false;
            await using (var r = await geste.LireAsync("""
                SELECT TOP (1) a.ARTUT_ID_AFFRE FROM v2.FACTURE AS f WITH (UPDLOCK) INNER JOIN v2.ARTICLE_UTILISE AS a ON f.FACTU_NUMERO_FACTURE = a.ARTUT_NUMERO_FACTURE
                LEFT JOIN v2.DEMANDE AS d ON f.FACTU_NUM_DEMANDE = d.DMND_NUM_DEMANDE WHERE f.FACTU_NUMERO_FACTURE = @n AND d.DMND_NUM_DEMANDE IS NULL
                """, ct, new SqlParameter("@n", numero)))
                if (await r.ReadAsync(ct)) { trouvee = true; affaire = r.IsDBNull(0) ? null : Convert.ToInt32(r.GetValue(0), CultureInfo.InvariantCulture); }
            if (!trouvee) { erreurs.Add(IssueGeste.Ligne(numero, $"La facture {numero} a déjà une demande, ou n'a pas d'article : relisez la liste.")); continue; }
            var (num, refusNumero) = await CreationV2.NumeroAsync(geste, "DMD", geste.Maintenant.Year, ct);
            if (num is null) return IssueGeste.Refuser("Votre demande n'a pu aboutir : une erreur bloquante s'est produite. " + refusNumero);
            var valeurs = new Dictionary<string, object?>
            {
                ["DMND_NUM_DEMANDE"] = num, ["DMND_ETAT_DEMANDE"] = "V", ["DMND_CODE_PROSS"] = "FACT", ["DMND_ID_AFFRE"] = affaire, ["DMND_DATE_CREATION"] = geste.Maintenant,
                ["DMND_EN_COURS"] = false, ["DMND_NOM_UTILISATEUR"] = geste.Agent.NomAffiche, ["DMND_NOM"] = "Récupération facture sans demande", ["DMND_FACTURE"] = true,
                ["DMND_FOCUS"] = 1, ["DMND_ETAT_PROCESSUS"] = 1,
            };
            var (idDemande, refus) = await CreationV2.InsererDemandeAvecArriveeAsync(geste, "FACT", "V",
                valeurs.Where(v => colonnes.Contains(v.Key)).ToDictionary(v => v.Key, v => v.Value), ct);
            if (idDemande is null) return IssueGeste.Refuser("Votre demande n'a pu aboutir : une incompatibilité a été détectée dans la base de donnée. " + refus);
            await geste.EcrireAsync("UPDATE v2.ARTICLE_UTILISE SET ARTUT_NUM_DEMANDE = @d WHERE ARTUT_NUMERO_FACTURE = @n", ct, new SqlParameter("@d", num), new SqlParameter("@n", numero));
            await geste.EcrireAsync("UPDATE v2.FACTURE SET FACTU_NUM_DEMANDE = @d WHERE FACTU_NUMERO_FACTURE = @n", ct, new SqlParameter("@d", num), new SqlParameter("@n", numero));
            await SignatureNf525V2.FacturesModifieesAsync(geste, [numero], ct);
            faites.Add(numero);
            traces.Add(new TraceGeste("demande", $"la demande {num} de la facture {numero}", num, "a cree", null, new { Facture = numero, Affaire = affaire, Demande = num }));
        }
        if (traces.Count == 0) return IssueGeste.Refuser(erreurs[0].Message, erreurs);
        return new IssueGeste.Fait($"TRAITEMENT TERMINE AVEC SUCCES : {traces.Count} demande{(traces.Count > 1 ? "s" : "")} créée{(traces.Count > 1 ? "s" : "")} pour les factures sans demande." +
                                   (erreurs.Count > 0 ? $" {erreurs.Count} facture{(erreurs.Count > 1 ? "s" : "")} refusée{(erreurs.Count > 1 ? "s" : "")}, en rouge." : ""),
            [.. traces], [.. faites]) { Erreurs = [.. erreurs] };
    }
}

/// <summary>La clôture d'un exercice (FrmComptaExercice1.frm, voir l'en-tête du 11/12) : la pré-clôture, le calcul du résultat, la clôture définitive.</summary>
internal static class ClotureExerciceV2
{
    internal const string PreCloturer = "Pré-clôturer", CalculerResultat = "Calculer le résultat", Cloturer = "Clôturer définitivement";
    /// <summary>Les réponses « Oui » des questions de cmdOpeCloture_Click (:802-806) et cmdCloture_Click (:436-449) : un geste de ligne ne porte ni case
    /// ni question (FormeReferentiel.tsx), la réponse est donc son propre geste.</summary>
    internal const string CalculerSansPreCloture = "Calculer le résultat sans pré-clôture", CloturerALaMain = "Clôturer, opérations faites à la main";
    private const string JournalANouveau = "ANOUVEAU", JournalCloture = "CLOTURE", CompteBilan = "89000000", CompteResultat = "88000000";

    public static async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        var confirme = geste.Demande.Nom is CalculerSansPreCloture or CloturerALaMain;
        var nom = geste.Demande.Nom switch { CalculerSansPreCloture => CalculerResultat, CloturerALaMain => Cloturer, var n => n };
        if (nom is not (PreCloturer or CalculerResultat or Cloturer))
            return IssueGeste.Refuser($"Geste « {nom} » inconnu des exercices : {PreCloturer}, {CalculerResultat}, {Cloturer}, {CalculerSansPreCloture}, {CloturerALaMain}.");
        var code = geste.Demande.Ids.FirstOrDefault();
        var exercices = await ComptaGenerale.ExercicesAsync(geste, ct);
        if (exercices.FirstOrDefault(e => e.Code == code) is not { } exo) return IssueGeste.Refuser("Choisissez un exercice.");
        bool resultatFait;
        await using (var r = await geste.LireAsync("SELECT TOP (1) 1 FROM v2.COMPTA_LIGNE_ECRITURE WHERE CLECR_CODE_EXERCICE = @e AND CLECR_NUMERO_COMPTE = @c AND CLECR_LIBELLE = @l", ct,
                         new SqlParameter("@e", exo.Code), new SqlParameter("@c", CompteResultat), new SqlParameter("@l", "Calcul automatique du résultat de l'exercice")))
            resultatFait = await r.ReadAsync(ct);
        if (exo.Etat == ComptaGenerale.Cloture) return IssueGeste.Refuser($"L'exercice {exo.Code} est clôturé.");
        if (nom == PreCloturer && exo.Etat == ComptaGenerale.PreCloture) return IssueGeste.Refuser($"L'exercice {exo.Code} est déjà pré-clôturé.");
        if (nom == CalculerResultat && resultatFait) return IssueGeste.Refuser($"Le résultat de l'exercice {exo.Code} est déjà calculé.");
        var fermeture = (exo.Cloture ?? DateTime.MaxValue).Date;
        if (geste.Maintenant.Date < fermeture)
            return IssueGeste.Refuser("La date de clôture de cet exercice n'est pas atteinte. Vous ne pouvez pas changer son état pour l'instant.");
        if (nom == CalculerResultat && exo.Etat == ComptaGenerale.Ouvert && !confirme)
            return IssueGeste.Refuser($"ATTENTION : Vous n'avez pas effectué de pré-clôture. Vous devrez donc effectuer manuellement les reports des écritures bancaires. Pour poursuivre, choisissez « {CalculerSansPreCloture} ».");
        if (nom == Cloturer && !resultatFait && !confirme)
            return IssueGeste.Refuser(exo.Etat == ComptaGenerale.Ouvert
                ? $"ATTENTION : Vous n'avez pas effectué de pré-clôture, ni procédé aux opérations de fin d'exercice. Si vous avez effectué manuellement toutes les opérations requises pour cette clôture, choisissez « {CloturerALaMain} »."
                : $"ATTENTION : Vous n'avez pas effectué les opérations de clôture. Si vous avez effectué manuellement toutes les opérations requises (report à nouveaux des comptes, calcul du résultat...) pour cette clôture, choisissez « {CloturerALaMain} ».");
        // Les contrôles communs (:1383-1460, :1638-1700, :1776-1830).
        var compte = nom == PreCloturer ? CompteBilan : CompteResultat;
        await using (var r = await geste.LireAsync("SELECT COUNT(*) FROM v2.COMPTA_COMPTE WHERE CCPTE_NUMERO_COMPTE = @c", ct, new SqlParameter("@c", compte)))
            if (!await r.ReadAsync(ct) || r.GetInt32(0) != 1)
                return IssueGeste.Refuser(nom == PreCloturer
                    ? $"Le compte {CompteBilan} nécessaire au report des écritures n'existe pas. Le traitement en cours est annulé."
                    : $"Un compte nécessaire au calcul du résultat de l'exercice n'existe pas. Le traitement en cours est annulé. (Vérifiez le compte {CompteResultat}.)");
        var suivant = ComptaGenerale.ExerciceDuJour(exercices, fermeture.AddDays(1), true);
        if (suivant is null)
            return IssueGeste.Refuser($"Aucun exercice ouvert suivant cet exercice n'a pu être trouvé. Le traitement en cours est annulé. (Vérifiez qu'un exercice ouvert suivant l'exercice {exo.Code} existe.)");
        foreach (var (journal, libelle) in new[] { (JournalANouveau, "Le journal des 'à nouveaux' est introuvable."), (JournalCloture, "Le journal de 'clôture' est introuvable.") })
            await using (var r = await geste.LireAsync("SELECT 1 FROM v2.COMPTA_JOURNAL WHERE CJOUR_CODE_JOURNAL = @j", ct, new SqlParameter("@j", journal)))
                if (!await r.ReadAsync(ct)) return IssueGeste.Refuser(libelle + " Le traitement en cours est annulé.");
        var nouveau = fermeture.AddDays(1);
        var pieces = new List<string>();
        async Task<string?> Inserer(string exercice, string journal, List<PiecesComptablesV2.Ligne> lignes, string quoi)
        {
            // m_verifPieceEquilibree (:1974-1996) : équilibrée, puis insérée.
            if (decimal.Round(lignes.Sum(l => l.Credit - l.Debit), 2) != 0) return $"{quoi} n'a pu créer une pièce équilibrée. La validation est interrompue.";
            if (lignes.Count == 0) return null;
            var (n, refus) = await PiecesComptablesV2.InsererAsync(geste, exercice, journal, lignes, ct);
            if (n is null) return refus;
            pieces.Add($"n° {n} au journal {journal} ({exercice})");
            return null;
        }
        if (nom == PreCloturer)
        {
            // Tous les encaissements de l'exercice remis et comptabilisés (:1462-1475).
            await using (var r = await geste.LireAsync("""
                SELECT COUNT(*) FROM v2.ENCAISSEMENT AS e INNER JOIN v2.MODE_PAIEMENT AS mp ON e.ENCMT_MODE_PAIEMENT = mp.R_MODEPAIEME_VALEUR
                WHERE e.ENCMT_DATE_ENCAISSEMENT BETWEEN @du AND @au
                  AND (e.ENCMT_DATE_COMPTABILISATION IS NULL OR (e.ENCMT_REMIS IS NULL AND e.ENCMT_MODE_PAIEMENT <> 'PV' AND e.ENCMT_MODE_PAIEMENT <> 'REG'))
                """, ct, new SqlParameter("@du", exo.Ouverture.Date), new SqlParameter("@au", fermeture.AddDays(1).AddTicks(-1))))
                if (await r.ReadAsync(ct) && r.GetInt32(0) > 0)
                    return IssueGeste.Refuser("Tous les encaissements de l'exercice doivent être remis en banque et comptabilisés. Le traitement en cours est annulé.");
            var banques = new List<string>();
            await using (var r = await geste.LireAsync("SELECT CCPTE_NUMERO_COMPTE FROM v2.COMPTA_COMPTE WHERE CCPTE_NUMERO_COMPTE LIKE '5%' AND CCPTE_POINTABLE = 1 ORDER BY CCPTE_NUMERO_COMPTE", ct))
                while (await r.ReadAsync(ct)) banques.Add(r.GetString(0).Trim());
            foreach (var banque in banques)
            {
                var cloture = new List<PiecesComptablesV2.Ligne>();
                var report = new List<PiecesComptablesV2.Ligne>();
                decimal solde = 0;
                await using (var r = await geste.LireAsync("""
                    SELECT CLECR_DATE_COMPTABLE, CLECR_REFERENCE, CLECR_LIBELLE, ISNULL(CLECR_DEBIT, 0), ISNULL(CLECR_CREDIT, 0), CLECR_DATE_ORIGINE
                    FROM v2.COMPTA_LIGNE_ECRITURE WHERE CLECR_NUMERO_COMPTE = @b AND CLECR_REFERENCE_POINTAGE IS NULL AND CLECR_CODE_EXERCICE = @e
                    ORDER BY CLECR_DATE_COMPTABLE, CLECR_NUMERO_PIECE, CLECR_ID_LIGNE_ECRITURE
                    """, ct, new SqlParameter("@b", banque), new SqlParameter("@e", exo.Code)))
                    while (await r.ReadAsync(ct))
                    {
                        var debit = r.GetDecimal(3); var credit = r.GetDecimal(4);
                        DateTime? origine = r.IsDBNull(5) ? (r.IsDBNull(0) ? null : r.GetDateTime(0)) : r.GetDateTime(5);
                        var reference = r.IsDBNull(1) ? "" : r.GetString(1); var libelle = r.IsDBNull(2) ? "" : r.GetString(2);
                        if (debit > 0) { Mouvementer(report, debit, banque, 'D', reference, libelle, nouveau, origine: origine); solde += debit; }
                        else { Mouvementer(report, credit, banque, 'C', reference, libelle, nouveau, origine: origine); solde -= credit; }
                    }
                Mouvementer(cloture, solde, banque, 'C', "Solde des écritures non pointées", "Report à nouveau automatique", fermeture);
                decimal pointees = 0;
                await using (var r = await geste.LireAsync("""
                    SELECT ISNULL(SUM(CLECR_DEBIT - CLECR_CREDIT), 0) FROM v2.COMPTA_LIGNE_ECRITURE WHERE CLECR_NUMERO_COMPTE = @b AND CLECR_REFERENCE_POINTAGE IS NOT NULL AND CLECR_CODE_EXERCICE = @e
                    """, ct, new SqlParameter("@b", banque), new SqlParameter("@e", exo.Code)))
                    if (await r.ReadAsync(ct)) pointees = r.GetDecimal(0);
                if (pointees > 0)
                {
                    Mouvementer(cloture, pointees, banque, 'C', "Solde des écritures pointées", "Report à nouveau automatique", fermeture);
                    Mouvementer(report, pointees, banque, 'D', "Solde des écritures pointées", "Report à nouveau automatique", nouveau, nouveau, "auto");
                }
                else
                {
                    Mouvementer(cloture, -pointees, banque, 'D', "Solde des écritures pointées", "Report à nouveau automatique", fermeture);
                    Mouvementer(report, -pointees, banque, 'C', "Solde des écritures pointées", "Report à nouveau automatique", nouveau, nouveau, "auto");
                }
                solde += pointees;
                if (solde > 0)
                {
                    Mouvementer(cloture, solde, CompteBilan, 'D', "Compte de Bilan", "Report à nouveau automatique", fermeture);
                    Mouvementer(report, solde, CompteBilan, 'C', "Compte de Bilan", "Report à nouveau automatique", nouveau);
                }
                else
                {
                    Mouvementer(cloture, -solde, CompteBilan, 'C', "Compte de Bilan", "Report à nouveau automatique", fermeture);
                    Mouvementer(report, -solde, CompteBilan, 'D', "Compte de Bilan", "Report à nouveau automatique", nouveau);
                }
                if (await Inserer(exo.Code, JournalCloture, cloture, "Le report automatique") is { } r1) return IssueGeste.Refuser(r1);
                if (await Inserer(suivant.Code, JournalANouveau, report, "Le report automatique sur le nouvel exercice") is { } r2) return IssueGeste.Refuser(r2);
            }
            await geste.EcrireAsync("UPDATE v2.COMPTA_EXERCICE SET CEXER_ETAT_COMPTABLE = @etat WHERE CEXER_CODE_EXERCICE = @e", ct,
                new SqlParameter("@etat", ComptaGenerale.PreCloture), new SqlParameter("@e", exo.Code));
        }
        else if (nom == CalculerResultat)
        {
            // m_LancerCLoture (:1830-1913) : les comptes 6, 7, 86 et 87 soldés au journal CLOTURE, le résultat au 88000000.
            var piece = new List<PiecesComptablesV2.Ligne>();
            decimal solde = 0;
            await using (var r = await geste.LireAsync("""
                SELECT l.CLECR_NUMERO_COMPTE, SUM(l.CLECR_DEBIT - l.CLECR_CREDIT), c.CCPTE_LIBELLE FROM v2.COMPTA_LIGNE_ECRITURE AS l INNER JOIN v2.COMPTA_COMPTE AS c ON l.CLECR_NUMERO_COMPTE = c.CCPTE_NUMERO_COMPTE
                WHERE (l.CLECR_NUMERO_COMPTE LIKE '6%' OR l.CLECR_NUMERO_COMPTE LIKE '7%' OR l.CLECR_NUMERO_COMPTE LIKE '86%' OR l.CLECR_NUMERO_COMPTE LIKE '87%')
                  AND l.CLECR_DATE_COMPTABLE >= @du AND l.CLECR_DATE_COMPTABLE <= @au
                GROUP BY l.CLECR_NUMERO_COMPTE, c.CCPTE_LIBELLE HAVING SUM(l.CLECR_DEBIT - l.CLECR_CREDIT) <> 0 ORDER BY l.CLECR_NUMERO_COMPTE
                """, ct, new SqlParameter("@du", exo.Ouverture.Date), new SqlParameter("@au", fermeture)))
                while (await r.ReadAsync(ct))
                {
                    var s = r.GetDecimal(1);
                    Mouvementer(piece, s, r.GetString(0).Trim(), 'C', r.IsDBNull(2) ? "" : r.GetString(2), "Résultat de l'exercice", fermeture);
                    solde += s;
                }
            Mouvementer(piece, solde, CompteResultat, 'D', "Résultat en attente d'affectation", "Calcul automatique du résultat de l'exercice", fermeture);
            if (await Inserer(exo.Code, JournalCloture, piece, "Le calcul du résultat de l'exercice") is { } r1) return IssueGeste.Refuser(r1);
        }
        else
        {
            // m_LancerCLotureDefinitive (:1700-1765) : les comptes à report automatique (non pointables) reportés à nouveau.
            var cloture = new List<PiecesComptablesV2.Ligne>();
            var report = new List<PiecesComptablesV2.Ligne>();
            decimal solde = 0;
            await using (var r = await geste.LireAsync("""
                SELECT l.CLECR_NUMERO_COMPTE, c.CCPTE_LIBELLE, SUM(l.CLECR_DEBIT - l.CLECR_CREDIT) FROM v2.COMPTA_COMPTE AS c INNER JOIN v2.COMPTA_LIGNE_ECRITURE AS l ON c.CCPTE_NUMERO_COMPTE = l.CLECR_NUMERO_COMPTE
                WHERE c.CCPTE_REPORT_AUTO = 1 AND l.CLECR_CODE_EXERCICE = @e AND c.CCPTE_POINTABLE <> 1 GROUP BY l.CLECR_NUMERO_COMPTE, c.CCPTE_LIBELLE ORDER BY l.CLECR_NUMERO_COMPTE
                """, ct, new SqlParameter("@e", exo.Code)))
                while (await r.ReadAsync(ct))
                {
                    var s = r.IsDBNull(2) ? 0 : r.GetDecimal(2);
                    var libelle = r.IsDBNull(1) ? "" : r.GetString(1);
                    Mouvementer(cloture, s, r.GetString(0).Trim(), 'C', libelle, "Report à nouveaux", fermeture);
                    Mouvementer(report, s, r.GetString(0).Trim(), 'D', libelle, "Report à nouveaux", nouveau);
                    solde += s;
                }
            Mouvementer(cloture, solde, CompteBilan, 'D', "Compte de Bilan", "Report à nouveau automatique", fermeture);
            Mouvementer(report, solde, CompteBilan, 'C', "Compte de Bilan", "Report à nouveau automatique", nouveau);
            if (await Inserer(exo.Code, JournalCloture, cloture, "Le report automatique") is { } r1) return IssueGeste.Refuser(r1);
            if (await Inserer(suivant.Code, JournalANouveau, report, "Le report automatique sur le nouvel exercice") is { } r2) return IssueGeste.Refuser(r2);
            await geste.EcrireAsync("UPDATE v2.COMPTA_EXERCICE SET CEXER_ETAT_COMPTABLE = @etat WHERE CEXER_CODE_EXERCICE = @e", ct,
                new SqlParameter("@etat", ComptaGenerale.Cloture), new SqlParameter("@e", exo.Code));
        }
        var quoi = nom switch { PreCloturer => "pré-clôturé", CalculerResultat => "résultat calculé", _ => "clôturé définitivement" };
        return IssueGeste.Ecrit($"Exercice {exo.Code} {quoi}" + (pieces.Count > 0 ? $" : pièces {string.Join(", ", pieces)}." : " : aucune écriture à reporter."), [exo.Code],
            new TraceGeste("reglage", $"l'exercice {exo.Code}", exo.Code, "a modifie", new { Etat = exo.Etat }, new { Geste = nom, Pieces = pieces }));
    }

    /// <summary>m_MouvementerCompte (FrmComptaExercice1.frm:1925-1972) : arrondi au centime, au sens dit, non modifiable ; le pointage et la date d'origine
    /// d'une ligne de report ; rien pour zéro.</summary>
    private static void Mouvementer(List<PiecesComptablesV2.Ligne> piece, decimal montant, string compte, char sens, string reference, string libelle, DateTime date,
                                    DateTime? pointage = null, string? referencePointage = null, DateTime? origine = null)
    {
        var m = decimal.Round(montant, 2, MidpointRounding.ToEven);
        if (m == 0) return;
        var auDebit = sens == 'D' ? m > 0 : m < 0;
        piece.Add(new PiecesComptablesV2.Ligne(compte, auDebit ? Math.Abs(m) : 0, auDebit ? 0 : Math.Abs(m), libelle, reference, date.Date, false)
        {
            DatePointage = pointage?.Date, ReferencePointage = pointage is null ? null : referencePointage ?? "X", DateOrigine = origine,
        });
    }
}

/// <summary>Le pointage par fichier du rapprochement (frmComptaRapproch.frm m_lecturefichier, m_PointerAuto :1080-1218), sur un relevé CSV : n° de
/// pièce ; date ; référence ; libellé ; débit ; crédit -- chaque ligne pointe une écriture non pointée du compte, de même pièce, référence (et
/// libellé d'abord) et montant.</summary>
internal static class PointageFichierV2
{
    internal const string Geste = "Pointer par fichier", ParamFichier = "Relevé de pointage", ParamCompte = "Compte de banque";

    public static async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        var reference = (DemandeClotureeV2.Saisi(geste, EcrivainRapprochementBancaire.ParamReference) ?? "").Trim();
        var compte = ComptaGenerale.CodeSaisi(DemandeClotureeV2.Saisi(geste, ParamCompte));
        var saisie = geste.Demande.Valeurs.GetValueOrDefault(ParamFichier)?.Trim() ?? "";
        var erreurs = new List<ChampEnErreur>();
        if (saisie.Length == 0) erreurs.Add(new ChampEnErreur(ParamFichier, CreationV2.Obligatoire(ParamFichier)));
        if (reference.Length == 0) erreurs.Add(new ChampEnErreur(EcrivainRapprochementBancaire.ParamReference, "Aucune référence de pointage choisie. Veuillez saisir une référence de pointage."));
        if (compte.Length == 0) erreurs.Add(new ChampEnErreur(ParamCompte, "Choisissez le compte de banque à pointer (critère « Compte de banque »)."));
        if (erreurs.Count > 0) return IssueGeste.Refuser(erreurs[0].Message, erreurs);
        var barre = saisie.IndexOf('|', StringComparison.Ordinal);
        string texte;
        try { texte = System.Text.Encoding.Latin1.GetString(Convert.FromBase64String(barre > 0 ? saisie[(barre + 1)..] : saisie)); }
        catch (FormatException) { return IssueGeste.Refuser(new ChampEnErreur(ParamFichier, "Le fichier choisi ne semble pas être au format attendu. Intégration impossible.")); }
        var nonPointees = new List<(long Id, int Piece, string Reference, string Libelle, decimal Debit, decimal Credit)>();
        await using (var r = await geste.LireAsync("""
            SELECT l.CLECR_ID_LIGNE_ECRITURE, l.CLECR_NUMERO_PIECE, ISNULL(l.CLECR_REFERENCE, ''), ISNULL(l.CLECR_LIBELLE, ''), ISNULL(l.CLECR_DEBIT, 0), ISNULL(l.CLECR_CREDIT, 0)
            FROM v2.COMPTA_LIGNE_ECRITURE AS l WITH (UPDLOCK) INNER JOIN v2.COMPTA_EXERCICE AS e ON e.CEXER_CODE_EXERCICE = l.CLECR_CODE_EXERCICE
            WHERE l.CLECR_NUMERO_COMPTE = @c AND l.CLECR_REFERENCE_POINTAGE IS NULL AND e.CEXER_ETAT_COMPTABLE <> 'Clôturé'
            ORDER BY l.CLECR_DATE_COMPTABLE, l.CLECR_NUMERO_PIECE, l.CLECR_ID_LIGNE_ECRITURE
            """, ct, new SqlParameter("@c", compte)))
            while (await r.ReadAsync(ct))
                nonPointees.Add((Convert.ToInt64(r.GetValue(0), CultureInfo.InvariantCulture), Convert.ToInt32(r.GetValue(1), CultureInfo.InvariantCulture), r.GetString(2).Trim(),
                    r.GetString(3).Trim(), r.GetDecimal(4), r.GetDecimal(5)));
        var pointees = new List<long>();
        var introuvables = 0;
        foreach (var brute in texte.Replace("\r", "", StringComparison.Ordinal).Split('\n').Where(l => l.Trim().Length > 0))
        {
            var c = brute.Split(';');
            if (c.Length < 6 || !int.TryParse(c[0].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var piece)) continue; // l'en-tête
            var refL = c[2].Trim(); var lib = c[3].Trim();
            var debit = CriteresConsultation.Montant(c[4]) ?? 0; var credit = CriteresConsultation.Montant(c[5]) ?? 0;
            bool Meme((long Id, int Piece, string Reference, string Libelle, decimal Debit, decimal Credit) e) => (debit > 0 && e.Debit == debit) || (credit > 0 && e.Credit == credit);
            var trouvee = nonPointees.FirstOrDefault(e => !pointees.Contains(e.Id) && e.Piece == piece && e.Reference == refL && e.Libelle == lib && Meme(e));
            if (trouvee.Id == 0) trouvee = nonPointees.FirstOrDefault(e => !pointees.Contains(e.Id) && e.Piece == piece && e.Reference == refL && Meme(e));
            if (trouvee.Id == 0) { introuvables++; continue; }
            pointees.Add(trouvee.Id);
        }
        if (pointees.Count == 0)
            return IssueGeste.Refuser(new ChampEnErreur(ParamFichier, $"Aucune ligne du fichier ne correspond à une écriture non pointée du compte {compte} ({introuvables} ligne{(introuvables > 1 ? "s" : "")} introuvable{(introuvables > 1 ? "s" : "")})."));
        var date = CriteresConsultation.Date(DemandeClotureeV2.Saisi(geste, EcrivainRapprochementBancaire.ParamDate)) ?? geste.Maintenant;
        foreach (var lot in pointees.Chunk(500))
            await geste.EcrireAsync($"UPDATE v2.COMPTA_LIGNE_ECRITURE SET CLECR_REFERENCE_POINTAGE = @r, CLECR_DATE_POINTAGE = @d WHERE CLECR_ID_LIGNE_ECRITURE IN ({string.Join(",", lot)})", ct,
                new SqlParameter("@r", reference), new SqlParameter("@d", date));
        return IssueGeste.Ecrit($"Le pointage automatique s'est correctement déroulé. {pointees.Count} lignes ont été pointées (référence {reference})." +
                                (introuvables > 0 ? $" Attention : {introuvables} lignes n'ont pas pu être pointées (déjà pointées ou introuvables dans la liste)." : ""),
            [.. pointees.Select(i => i.ToString(CultureInfo.InvariantCulture))],
            new TraceGeste("facture", $"le pointage du compte {compte} par fichier", compte, "a valide", null, new { Reference = reference, Pointees = pointees.Count, Introuvables = introuvables }));
    }
}
