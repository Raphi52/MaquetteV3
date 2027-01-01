using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;
using static RigV3.Serveur.Socle.EcransGeneres.ArbreGestionCommerciale;

namespace RigV3.Serveur.Socle.EcransGeneres;

// ============================================================
// LES GESTES DE L'ARBRE D'UNE AFFAIRE DE LA « GESTION COMMERCIALE » (PROC_GCOM), lot 22 du plan-0b5d53ce (« Expresso 3/6 », 09/12/2026). Joués
// par EcrivainGestionCommerciale (EcrivainEncaissementsExpresso.cs), dans la transaction et le journal des gestes du socle ; lignes :
// ArbreGestionCommerciale.cs. Chaque geste ne vise que les nœuds où RIG v2 offre son menu (treMaintenance_MouseDown, FrmGestionGene.frm
// :5546-5856) : une autre ligne cochée est rendue en rouge (« « Passer en perte » vise une facture : cette ligne est un encaissement. »).
//
// SOURCE FAISANT FOI : D:\RigApplication\Source\VB6\Exe\Rig\RIG_Factu_Expresso\FrmGestionGene.frm (FGG ci-dessous) ; le composant
// d'encaissement qu'il ouvre, Source\VB6\Bin Ult Cliente\CLI_FACTURATION\FrmSaisieEncmtEvol.frm (FSE) ; les écritures des objets
// Source\VB6\Bin Client Serveur Local\RIG_CliSerL_FactMet : ENCAISSEMENT.cls (Insertion :518-578, MiseAJour :607-636), VENTILATION.cls
// (Insertion :115-190, MiseAJour :192-215, Suppression :217-225), ARTICLE_UTILISE.cls (Suppression :542-570).
//
//   - MODIFIER LA NOTE INTERNE (MnuModNote_Click FGG:4732-4765, nœud AFFR) : frmSaisie (199 caractères), « UPDATE AFFAIRE SET
//     AFFRE_NOTE_INTERNE = DQ(note) » ; inchangée : rien n'est écrit (:4747) ; vide = NULL (DQ).
//   - MODIFIER LE COMMENTAIRE D'UNE FACTURE (MnuModCommFact_Click FGG:4453-4485, nœuds FACT et AVOI) : « UPDATE FACTURE SET
//     FACTU_COMMENTAIRE » (199 caractères, vide = NULL), inchangé : rien ; NF525 : trg_AfterInsertFacture est aussi AFTER UPDATE
//     (SignatureNf525V2.FacturesModifieesAsync). Le commentaire d'un encaissement : EcrivainGestionCommerciale.
//   - SUPPRIMER LA TARIFICATION (MnuSupprTarif_Click FGG:4693-4730, nœud TARI) : déjà facturée (« MAIS facturée »), « Cette tarification a
//     été facturée. La suppression est impossible. » ; sinon chaque article de la demande : « DELETE FROM ARTICLE_UTILISE_CHARGE WHERE
//     ARTUC_ID_ARTUT », puis « delete ARTICLE_UTILISE where ARTUT_ID_ARTUT ». ÉCART NOMMÉ : RIG v2 charge TOUS les articles de la demande
//     (colARTICLE_UTILISE.ChargementSQL("ARTUT_NUM_DEMANDE = …"), :4717) alors que son commentaire dit « On supprime les articles non facturés
//     de cette tarification » (:4715) ; la V3 ne supprime que les articles sans facture : un article facturé appartient à une facture
//     certifiée NF525, qu'aucune suppression ne doit toucher.
//   - PASSER EN PERTE / EN PROFIT (MnuPerte_Click :5045, MnuProfit_Click :4065 -> SolderPerteProfit FGG:5049-5132, nœud FACT) : RIG v2 n'offre
//     le menu (AffichageMenuPerteProfit FGG:5858-5923) que si le réglage EXPRESSO_MODE_PAIEMENT_PERTE (PROFIT) est posé, la facture
//     comptabilisée, son client pas en compte (CLIEN_TYPE « C »), et le solde de l'affaire pour ce client (RetournerSoldeAffaire :1711-1743)
//     négatif (perte) ou positif (profit) ; la V3 refuse en rouge la ligne qui ne le remplit pas. L'écriture : un ENCAISSEMENT (commentaire
//     « Passage en perte automatique » / « Passage en profit automatique », le mode du réglage, maintenant, payeur = l'intitulé du greffe,
//     montant = -solde, l'arrivée de la demande de la facture, l'utilisateur) et sa VENTILATION (maintenant, l'affaire et le client de la
//     facture, le même montant). NF525 : l'encaissement entre dans la file.
//   - TRANSFÉRER SUR UN AUTRE CLIENT (MnuEncmtChangeClient_click FGG:5340-5470, nœud ENCA comptabilisé, le seul où RIG v2 offre le menu,
//     :5658-5662) : plusieurs ventilations, « Cet encaissement contient plusieurs ventilations. L'opération est impossible. » ; le client de
//     destination (CLI_RECH_CLI : un client existant) différent du client initial (« Le client de destination est identique au client
//     initial. ») ; une ventilation au client d'attente (compte 99999999) passe au client « Client Divers Special ANNULATION » (:5379-5388) ;
//     puis DEUX régularisations du jour, mode « REG », même banque, payeur, titre et arrivée : -montant au client initial, commentaire
//     « Régul. de l'encmt du jj-mm-aaaa », et +montant au client de destination, « Transfert de l'encmt du jj-mm-aaaa », chacune avec sa
//     ventilation (même affaire, même tiers payeur, datée du jour) -- les dates sans heure (Format(Now, "DD-MM-YYYY")).
//   - AJOUTER UN ENCAISSEMENT (MnuAjoutEncmt_Click FGG:2863-3110 -> FSE enacm_AddEncmt) : l'affaire et le client du nœud (facture ou avoir :
//     son client ; tarification : le client de son premier article, sinon celui de sa demande ; demande : le client de sa facture, sinon
//     le sien ; encaissement : le client de sa ventilation s'il n'en a qu'une ; affaire : son client s'il n'en a qu'un ; sinon le client
//     d'attente, compte 99999999) ; une affaire sans demande, « L'ajout d'encaissement est impossible si l'affaire ne contient aucune
//     demande. ». Les saisies de FSE et leurs contrôles (m_VerifierSaisie :1861-1922, m_TesterDate :2479-2524, m_TesterReleveClient
//     :2550-2568) : le mode (un mode de MODE_PAIEMENT utilisable en saisie, m_cboInit :1377-1398 ; par défaut celui du client, sinon « CH »),
//     le payeur (obligatoire hors espèces ; par défaut « civilité nom prénom » du client), le montant (obligatoire ; un remboursement
//     négatif, un montant négatif seulement en remboursement, régularisation ou « PV »), la banque, le numéro de titre, le commentaire,
//     la date (pas après aujourd'hui, pas avant le mois qui suit la dernière TVA validée, pas avant le dernier relevé du client). L'écriture
//     (CmdValiderGlobal_Click :2034-2354) : l'ENCAISSEMENT (ENCAISSEMENT.Insertion) et UNE ventilation de tout le montant sur l'affaire et le
//     client (m_GererObjEncmt :1823-1859), son arrivée m_MajEncmtArrv (:2356-2406). NF525 : l'encaissement entre dans la file.
//   - SOLDER LA FACTURE (MnuSolder_Click FGG:5134-5272, nœud FACT) : l'ajout d'un encaissement du montant qui solde l'affaire pour le client
//     de la facture (-RetournerSoldeAffaire), « Cette facture est déjà soldée. » s'il n'est pas positif ; mêmes saisies et mêmes écritures.
//   - MODIFIER L'ENCAISSEMENT (MnuModifEncmt_Click FGG:4487-4531 -> FSE enacm_UpdEncmt) et MODIFIER LES VENTILATIONS (MnuAjoutVentil :3154,
//     MnuModifVentil :4624, MnuSupprVentil :5495 -> enacm_AddProvi / UpdProvi / DelProvi, nœuds ENCA et VENT) : la grille des ventilations
//     de FSE, que la V3 reçoit en lignes « affaire ; client (abrégé) ; montant ». Les contrôles d'AllowMiseAJour (FSE :3829-4031 : droit
//     ENCUPDDEL ou ENCUPDEDU, pas comptabilisé, pas dans un remis, ENCUPDEDU pour un encaissement déjà utilisé), des affaires libres
//     (m_VerifierLiberteTouteVenti :1275-1320), des ventilations (CmdValiderGlobal_Click :2048-2149 : aucun montant nul, le signe de
//     l'encaissement, une affaire et un client, pas de client en sommeil, le total égal au montant), de ValideActionEncaissExterieur
//     (FGG:5304-5319 : un encaissement d'une source extérieure ne se modifie pas). NF525 : montant et date figés (FSE Initialiser :1006-1013) ;
//     le mode d'un encaissement remis ne change pas (:1000-1002) et « PV » ne se choisit pas en modification (cboReglement_Validate :1495-1500).
//     L'écriture : ENCAISSEMENT.MiseAJour (mode, titre, banque, payeur, commentaire) ; par ventilation, VENTILATION.MiseAJour (montant changé),
//     Suppression (retirée) ou Insertion (ajoutée, datée de l'encaissement, le tiers payeur de la PC d'un client compte PC, :2276-2286).
//     NF525 : un encaissement modifié et non signé entre dans la file.
//   - VÉRIFIER L'AFFAIRE (MnuVerifAffaire_Click FGG:4078-4189, nœud AFFR) : sous certification NF525, RIG v2 s'arrête aussitôt
//     (« Sous certification NF525, une facture ne peut plus changer de demande. », :4089-4092) ; la V3 certifie tous les greffes (SOC-018
//     CA06) : le geste rend ce refus, rien n'est écrit.
//   - FAIRE UN AVOIR TOTAL (MnuAvoir_Click FGG:3180-3184 -> AvoirDeLaFacture :3186-3457, nœud FACT) : les contrôles de RIG v2 -- le client actif
//     (:3214-3226), les articles de la facture ni introuvables ni en sommeil (:3231-3260), un reste à annuler (le montant de la facture moins
//     ses avoirs, rattachés par le nom de leur demande ou leur référence client, :3270-3299), le droit EXPAVOIR (:3326-3333) ; certifié, RIG v2
//     appelle MetierFactory.CreerAvoirTotalSansEcran (Outils\DLL\RigMetierCom\MetierFactory.cs:856-874) -> Facture.CreateAndSauveFactureAvoirDuReste
//     (Outils\DLL\RigMetier\Facture\Facture.cs:120-200) : chaque article en négatif (CreerAvoir :354-395 ; un article de catalogue disparu passe
//     en LIBRE), moins les quantités qu'un avoir précédent a déjà contre-passées, par code article et au prorata (CreerAvoirDuReste :316-351) ;
//     chaque article doit exister (sinon rien : « L'avoir n'a pu etre cree », :3415-3421) ; puis la demande AVOIR « Avoir de la facture N° … »
//     close (Demande.CreateDemande, DMND_ETAT_PROSS 1, DMND_FOCUS, DMND_EDITION, DMND_FACTURE), ses articles (ArticleUtilise.CreateArticleUtilise,
//     ArticleUtilise.cs:200-225 : le libellé de l'article, le commentaire « Avoir de la facture N° … », les montants recopiés), la facture de ces
//     seuls articles (EcritureFactures.FacturerDemandeAsync, seulementLaDemande ; série V3) et l'affaire libérée. Comparé aux 149 avoirs de
//     RIG_DEV (copie de dev du 04/12/2026, demande D2630400180 : code AVOIR, état V, ETAT_PROSS 1, FOCUS, EDITION et FACTURE à 1, référence client
//     vide, articles à quantité négative et à ce commentaire).
//   - REFACTURER (MnuRefact_Click FGG:4796-4865 -> m_CreerRefact :4867-4941, nœud FACT) : un avoir sur la facture (« Vous ne pouvez re-facturer
//     une demande n'ayant pas donnée lieu à un Avoir. »), aucune refacturation non supprimée (:4841-4848), la facture comptabilisée (:4888-4904),
//     pas remontée du VAX (:4925-4931) ; puis l'éditeur de RIG v2 en mode Refacturation (Facture.Refacturer, Facture.cs:548-584) validé tel quel :
//     la demande FACT « Refact de la facture N° … » (le code de la refacturation de RIG_DEV), les articles recopiés (un article disparu en LIBRE,
//     son code en commentaire), la facture de ces articles, la référence et l'adresse de facturation de l'origine recopiées.
//   - DÉPLACER UNE DEMANDE vers une autre affaire ou une nouvelle (MnudeplaceDmnd_Click / MnudeplaceDmndNew_Click FGG:3791-3797 -> MoveDemande
//     :3799-3991, nœud DMND) : pas une demande d'une facture groupée (:3829-3848) ni comptabilisée (:3852-3864) ; une affaire liée à l'INPI (un
//     montant INPI, IsAffINPI :3993-4006) exige le droit EXPCOMPTA (:3898-3909). Une nouvelle affaire (OutilsAffaire.Creer, :3925-3934 : « Nouvelle
//     affaire créée par Expresso ») ; une autre affaire (Source\VB6\Bin Client\RIG_Client_FactGfx\frmFusion.frm, Fusionner :1180-1316 : pas la
//     même affaire, les ventilations suivent quand l'affaire quittée n'avait que cette demande) ; puis « UPDATE ARTICLE_UTILISE SET
//     ARTUT_ID_AFFRE » et « UPDATE DEMANDE SET DMND_ID_AFFRE » de la demande.
//   - LES MENUS QUI OUVRENT L'ÉDITEUR DE FACTURE de RIG v2 (PROC_FACTURE_EXE, RIG\DLL\Processus\PROC_FACTURE), sur UN nœud : son tableau
//     d'articles, son client, Facturer ou Tarifer sont les champs « Articles », « Client à facturer », « Mode de facturation » de la liste, tarifés
//     par le socle (FacturationV2.PreparerAsync : versions en vigueur, TVA, charges, titres et leur composition) :
//     · NOUVELLE FACTURE (MnuNewFact_Click :4767-4793 -> m_CreerNewFact, ModGeneral.bas:1479-1511 -> LancerFactureFromExpresso « NouvelleDansAffaire »,
//       MetierFactory.cs:762-764) : une demande FACT neuve sur l'affaire et l'arrivée de la demande d'origine (PROC_FACTURE.cs:559-571), nommée du
//       client facturé -- par défaut celui de la facture (ClientOrigine) --, état V, sa catégorie ; ses articles, puis SA facture (seulementLaDemande).
//     · MODIFIER LA TARIFICATION (MnuModiTarif_Click :4644-4691 -> LancerFacturation) : les articles tarifés de la demande remplacés par ceux saisis
//       (l'éditeur part de CreateFactureFromTarification, PROC_FACTURE.cs:614-622, au client de la tarification), puis « Tarifer » (rien de plus)
//       ou « Facturer » (la facture de la demande). ÉCART NOMMÉ : l'éditeur met à jour les lignes en place, la V3 les supprime et les réécrit
//       (identifiants neufs) ; un article déjà facturé n'est jamais touché.
//     · FAIRE UN AVOIR PARTIEL (MnuAvoirPartiel_Click :3175-3178 -> AvoirDeLaFacture(False) : les contrôles de l'avoir total, puis LancerFacture
//       « Avoir », lignes modifiables -- « l'utilisateur retire les lignes qui doivent rester facturées », :2789-2791) : les articles à annuler et
//       leur quantité, au plus le facturé moins ce qu'un avoir a déjà annulé ; chaque ligne en négatif au prorata (TTC et charges) ; la demande
//       AVOIR « Avoir de la facture N° … » et sa facture comme l'avoir total. ÉCART NOMMÉ : l'éditeur laisse aussi changer le PRIX d'une ligne et
//       dépasser la facture d'origine après une confirmation (PROC_FACTURE.cs:741-760) ; la V3 annule au prix facturé et refuse en rouge une
//       quantité au-delà du reste à annuler.
//     · CONSULTER LA FACTURE (MnuModifFact_Click :4533-4642 ; certifié NF525, « Consulter cette facture », :2785-2787, l'éditeur en lecture seule,
//       PROC_FACTURE.cs:681-690) : la facture et ses articles dans le message ; rien d'écrit hors du journal des gestes (« a ouvert »).
//     · ÉDITER UN DUPLICATA (MnuDuplicata_Click :4028-4062 -> LancerDuplicataFacture, ModGeneral.bas:2264-2330) : la ligne d'édition FACT_3_IMP de
//       la demande, créée avec son destinataire si elle manque (frmGenererLigneEdition.frm Generer_Ligne_Edition, insertion_lgedition,
//       insertion_infodest), sinon passée en « Proximité ». NON REPRIS (nommé) : la réimpression elle-même (trtVISU.LancerDuplicataFromAccueil ->
//       GFXTarif.AfficherTableauEdition, sur le poste) et sa trace NF525 (FACTURE_DUPLICATA, JET 155 : RigMetier\Certification\FactureDuplicata.cs,
//       « à appeler UNIQUEMENT après la production effective du document ») -- le moteur d'édition de RIG v2 les écrit quand il produit le document.
// NON REPRIS (nommés) : la question de RIG v2 quand l'affaire attend un paiement de l'INPI (FGG:3058-3074, une confirmation, rien d'écrit) ;
// le client compte de procédure collective dans l'ajout d'un encaissement (FSE m_Compte_PC : la liste des tiers payeurs et la création du
// payeur « DEBITEUR », :2163-2217) -- refusé en rouge, il se saisit dans les comptes des PC (lot 24) ; le reçu coché dans FSE (EditerRecu
// :1950-2032 : « Éditer le reçu » de la gestion commerciale le pose).
// L'ENCAISSEMENT REPRIS « PV » (lot 23, 11/12/2026) : ajouté avec le mode PV, son numéro de titre désigne une provision reprise non consommée
// (rec.ProvisionReprise, la table ENCAISSEMENT_REPRIS de RIG v2, REC-013) dont le montant, le nom de dossier et la banque remplacent la saisie
// (FrmSaisieEncmtEvol.frm txtNumTitre_Validate :3562-3612, m_ChargerEncmtRepris :4117-4170) ; elle est consommée dans la transaction
// (Encaissement.cs:708-713) ; un encaissement repris ne se modifie plus, seules ses ventilations (Initialiser :720-729).
// ============================================================

/// <summary>Les gestes de l'arbre d'une affaire (voir l'en-tête), appelés par <see cref="EcrivainGestionCommerciale"/>.</summary>
internal static class GestesGestionCommerciale
{
    internal const string Note = "Modifier la note interne", SupprimerTarif = "Supprimer la tarification", Perte = "Passer en perte",
                          Profit = "Passer en profit", Transferer = "Transférer sur un autre client", AjouterEncaissement = "Ajouter un encaissement",
                          Solder = "Solder la facture", ModifierEncaissement = "Modifier l'encaissement", Ventiler = "Modifier les ventilations",
                          Verifier = "Vérifier l'affaire", AvoirTotal = "Faire un avoir total", Refacturer = "Refacturer",
                          DeplacerVersAffaire = "Déplacer vers une autre affaire", DeplacerVersNouvelle = "Déplacer vers une nouvelle affaire",
                          AvoirPartiel = "Faire un avoir partiel", NouvelleFacture = "Nouvelle facture", ModifierTarif = "Modifier la tarification",
                          Consulter = "Consulter la facture", Document = "Visualiser le document", Duplicata = "Éditer un duplicata";

    /// <summary>VisualisationFacture.MESSAGE_AUCUNE_EDITION (RigAutomate\VisualisationFacture.cs:24 du tag 2026.6.6).</summary>
    internal const string AucuneEdition = "Aucune édition n'a été trouvée pour cette facture";

    internal const string ParamNote = "Nouvelle note interne", ParamClientDestination = "Client de destination", ParamMode = "Mode de paiement",
                          ParamMontant = "Montant", ParamDate = "Date d'encaissement", ParamPayeur = "Payeur", ParamBanque = "Banque",
                          ParamTitre = "N° de titre", ParamVentilations = "Ventilations", ParamAffaireDestination = "Affaire de destination";

    /// <summary>Les saisies de l'éditeur de facture de RIG v2 que la liste reprend (le tableau des articles, le client, le mode Facturer ou Tarifer) :
    /// les champs de l'étape « Facturation » du socle (FacturationV2), au même libellé.</summary>
    internal const string ParamArticles = FacturationV2.ChampArticles, ParamClientFacture = FacturationV2.ChampClient,
                          ParamModeFacturation = FacturationV2.ChampModeFacturation,
                          ParamSansImpression = "Garder la facture sans l'imprimer";

    /// <summary>Les colonnes de la grille des ventilations (FSE GridVentilation : affaire, client, montant).</summary>
    internal const string ColonneAffaire = "Affaire", ColonneClient = "Client", ColonneMontant = "Montant";

    private static readonly CultureInfo Francais = CultureInfo.GetCultureInfo("fr-FR");

    private static string Valeur(GesteEnCours geste, string libelle) => geste.Demande.Valeurs.GetValueOrDefault(libelle)?.Trim() ?? "";

    private static bool Saisi(GesteEnCours geste, string libelle) => geste.Demande.Valeurs.TryGetValue(libelle, out var v) && !string.IsNullOrWhiteSpace(v);

    /// <summary>Les lignes cochées du type <paramref name="types"/>, et une erreur rouge pour chaque autre ligne.</summary>
    internal static (List<(string Id, string Cle, Noeud Type)> Visees, List<ChampEnErreur> Erreurs) Trier(GesteEnCours geste, params Noeud[] types)
    {
        var visees = new List<(string, string, Noeud)>();
        var erreurs = new List<ChampEnErreur>();
        var attendu = string.Join(" ou ", types.Select(Nom));
        foreach (var id in geste.Demande.Ids.Distinct())
        {
            var (type, cle) = Lire(id);
            if (types.Contains(type)) visees.Add((id, cle, type));
            else erreurs.Add(IssueGeste.Ligne(id, $"« {geste.Demande.Nom} » vise {attendu} : cette ligne est {Nom(type)}."));
        }
        return (visees, erreurs);
    }

    /// <summary>Rien d'écrit : le message d'une ligne seule, sinon le compte des lignes refusées.</summary>
    private static IssueGeste Refus(List<ChampEnErreur> erreurs, string sansLigne)
        => erreurs.Count == 0 ? IssueGeste.Refuser(sansLigne)
         : IssueGeste.Refuser(erreurs.Count == 1 ? erreurs[0].Message : $"{erreurs.Count} lignes refusées : rien n'est écrit.", erreurs);

    private static string Message(IReadOnlyList<string> faits, IReadOnlyCollection<ChampEnErreur> erreurs)
        => string.Join(" ; ", faits) + "." + (erreurs.Count > 0 ? $" {erreurs.Count} ligne{(erreurs.Count > 1 ? "s" : "")} refusée{(erreurs.Count > 1 ? "s" : "")}, en rouge." : "");

    // ---- La note interne d'une affaire (MnuModNote_Click FGG:4732-4765). ----
    internal static async Task<IssueGeste> NoteAsync(GesteEnCours geste, CancellationToken ct)
    {
        var note = Valeur(geste, ParamNote);
        if (note.Length > 199) return IssueGeste.Refuser(new ChampEnErreur(ParamNote, "La note interne : 199 caractères au plus."));
        var (visees, erreurs) = Trier(geste, Noeud.Affaire);
        var traces = new List<TraceGeste>();
        var faits = new List<string>();
        var ecrits = new List<string>();
        foreach (var (id, cle, _) in visees)
        {
            string? avant;
            await using (var r = await geste.LireAsync("SELECT NoteInterne FROM rcs.Affaire WITH (UPDLOCK) WHERE Id = @a", ct, new SqlParameter("@a", cle)))
            {
                if (!await r.ReadAsync(ct)) { erreurs.Add(IssueGeste.Ligne(id, $"L'affaire n° {cle} n'existe plus dans la base du greffe : relisez la liste.")); continue; }
                avant = r.IsDBNull(0) ? null : r.GetString(0);
            }
            if ((avant ?? "") == note) { erreurs.Add(IssueGeste.Ligne(id, "La note interne est déjà celle-là : rien n'est modifié.")); continue; }
            await geste.EcrireAsync("UPDATE rcs.Affaire SET NoteInterne = @n WHERE Id = @a", ct,
                new SqlParameter("@n", note.Length == 0 ? DBNull.Value : note), new SqlParameter("@a", cle));
            traces.Add(new TraceGeste("affaire", $"l'affaire n° {cle}", cle, "a modifie", new { NoteInterne = avant }, new { NoteInterne = note.Length == 0 ? null : note }));
            faits.Add($"Note interne de l'affaire n° {cle} {(note.Length == 0 ? "effacée" : "modifiée")}");
            ecrits.Add(id);
        }
        if (ecrits.Count == 0) return Refus(erreurs, "Aucune affaire n'est sélectionnée dans la liste.");
        return new IssueGeste.Fait(Message(faits, erreurs), [.. traces], [.. ecrits]) { Erreurs = [.. erreurs] };
    }

    // ---- Le commentaire d'une facture ou d'un avoir (MnuModCommFact_Click FGG:4453-4485). ----
    internal static async Task<(List<TraceGeste> Traces, List<string> Faits, List<string> Ecrits)> CommenterFacturesAsync(GesteEnCours geste,
        IReadOnlyList<(string Id, string Numero)> factures, string commentaire, List<ChampEnErreur> erreurs, CancellationToken ct)
    {
        var traces = new List<TraceGeste>();
        var faits = new List<string>();
        var ecrits = new List<string>();
        var modifiees = new List<string>();
        foreach (var (id, numero) in factures)
        {
            string? avant;
            await using (var r = await geste.LireAsync("SELECT FACTU_COMMENTAIRE FROM v2.FACTURE WITH (UPDLOCK) WHERE FACTU_NUMERO_FACTURE = @n", ct, new SqlParameter("@n", numero)))
            {
                if (!await r.ReadAsync(ct)) { erreurs.Add(IssueGeste.Ligne(id, $"La facture n° {numero} n'existe plus dans la base du greffe : relisez la liste.")); continue; }
                avant = r.IsDBNull(0) ? null : r.GetString(0);
            }
            if ((avant ?? "") == commentaire) { erreurs.Add(IssueGeste.Ligne(id, "Le commentaire est déjà celui-là : rien n'est modifié.")); continue; }
            await geste.EcrireAsync("UPDATE v2.FACTURE SET FACTU_COMMENTAIRE = @c WHERE FACTU_NUMERO_FACTURE = @n", ct,
                new SqlParameter("@c", commentaire.Length == 0 ? DBNull.Value : commentaire), new SqlParameter("@n", numero));
            traces.Add(new TraceGeste("facture", $"la facture n°{numero}", numero, "a modifie", new { Commentaire = avant }, new { Commentaire = commentaire.Length == 0 ? null : commentaire }));
            faits.Add($"Commentaire de la facture n° {numero} modifié");
            ecrits.Add(id);
            modifiees.Add(numero);
        }
        await SignatureNf525V2.FacturesModifieesAsync(geste, modifiees, ct);
        return (traces, faits, ecrits);
    }

    // ---- Supprimer une tarification (MnuSupprTarif_Click FGG:4693-4730). ----
    internal static async Task<IssueGeste> SupprimerTarificationAsync(GesteEnCours geste, CancellationToken ct)
    {
        var (visees, erreurs) = Trier(geste, Noeud.Tarification);
        var charges = await DemandeClotureeV2.TableAsync(geste, "v2.ARTICLE_UTILISE_CHARGE", ct);
        var traces = new List<TraceGeste>();
        var faits = new List<string>();
        var ecrits = new List<string>();
        foreach (var (id, demande, _) in visees)
        {
            var articles = new List<(int Id, int? Affaire, decimal Ttc)>();
            var factures = 0;
            await using (var r = await geste.LireAsync("""
                SELECT ARTUT_ID_ARTUT, ARTUT_ID_AFFRE, ARTUT_MONTANT_TTC, ARTUT_NUMERO_FACTURE FROM v2.ARTICLE_UTILISE WITH (UPDLOCK)
                WHERE ARTUT_NUM_DEMANDE = @d ORDER BY ARTUT_ID_ARTUT
                """, ct, new SqlParameter("@d", demande)))
                while (await r.ReadAsync(ct))
                {
                    if (!r.IsDBNull(3) && r.GetString(3).Trim().Length > 0) { factures++; continue; }
                    articles.Add((r.GetInt32(0), CriteresConsultation.EntierDe(r, "ARTUT_ID_AFFRE"), CriteresConsultation.Decimal(r, "ARTUT_MONTANT_TTC") ?? 0m));
                }
            if (articles.Count == 0)
            {
                erreurs.Add(IssueGeste.Ligne(id, factures > 0 ? "Cette tarification a été facturée. La suppression est impossible."
                                                               : $"La demande {demande} n'a plus d'article tarifé : relisez la liste."));
                continue;
            }
            foreach (var a in articles)
            {
                if (charges)
                    await geste.EcrireAsync("DELETE FROM v2.ARTICLE_UTILISE_CHARGE WHERE ARTUC_ID_ARTUT = @a", ct, new SqlParameter("@a", a.Id));
                await geste.EcrireAsync("DELETE FROM v2.ARTICLE_UTILISE WHERE ARTUT_ID_ARTUT = @a", ct, new SqlParameter("@a", a.Id));
            }
            var total = articles.Sum(a => a.Ttc);
            traces.Add(new TraceGeste("facture", $"la tarification de la demande {demande}", demande, "a supprime",
                new { Demande = demande, Articles = articles.Select(a => a.Id).ToArray(), MontantTtc = total }, null));
            faits.Add($"Tarification de la demande {demande} supprimée ({articles.Count} article{(articles.Count > 1 ? "s" : "")}, {CriteresConsultation.Euros(total)})");
            ecrits.Add(id);
        }
        if (ecrits.Count == 0) return Refus(erreurs, "Aucune tarification n'est sélectionnée dans la liste.");
        return new IssueGeste.Fait(Message(faits, erreurs), [.. traces], [.. ecrits]) { Erreurs = [.. erreurs] };
    }

    /// <summary>Le solde de l'affaire pour un client (RetournerSoldeAffaire FGG:1711-1743) : ses ventilations moins ses factures rattachées par un article
    /// de l'affaire (chaque facture une fois), arrondi au centime (Format "0.00").</summary>
    internal static Task<decimal> SoldeAsync(GesteEnCours geste, int affaire, int client, CancellationToken ct) => SoldeAsync(geste.Base, geste.Transaction, affaire, client, ct);

    internal static async Task<decimal> SoldeAsync(SqlConnection cnx, SqlTransaction? tx, int affaire, int client, CancellationToken ct)
    {
        await using var r = await LecteurArticles.Lire(cnx, tx, """
            SELECT ISNULL((SELECT SUM(VENTI_MONTANT) FROM v2.VENTILATION WHERE VENTI_ID_AFFRE = @a AND VENTI_ID_CLIEN = @c), 0)
                 - ISNULL((SELECT SUM(x.Ttc) FROM (SELECT DISTINCT f.FACTU_NUMERO_FACTURE, ISNULL(f.FACTU_MONTANT_TTC, 0) AS Ttc FROM v2.FACTURE AS f
                           INNER JOIN v2.ARTICLE_UTILISE AS au ON au.ARTUT_NUMERO_FACTURE = f.FACTU_NUMERO_FACTURE
                           WHERE au.ARTUT_ID_AFFRE = @a AND f.FACTU_ID_CLIEN = @c) AS x), 0)
            """, ct, new SqlParameter("@a", affaire), new SqlParameter("@c", client));
        return await r.ReadAsync(ct) ? decimal.Round(Convert.ToDecimal(r.GetValue(0), CultureInfo.InvariantCulture), 2, MidpointRounding.AwayFromZero) : 0m;
    }

    /// <summary>Une facture et ce dont ses gestes ont besoin (la demande, l'affaire, l'arrivée, le client).</summary>
    internal sealed record FactureLue(string Numero, string Demande, int? Affaire, int? Arrivee, int Client, string? TypeClient, DateTime? Comptabilisee,
        decimal Ttc, string? NomDemande, string? Abrege);

    internal static async Task<FactureLue?> FactureAsync(GesteEnCours geste, string numero, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT f.FACTU_NUMERO_FACTURE, f.FACTU_NUM_DEMANDE, d.IdAffaire AS DMND_ID_AFFRE, d.IdArrivee AS DMND_ID_ARRV, f.FACTU_ID_CLIEN, c.Type, f.FACTU_DATE_COMPTABILISATION,
                   f.FACTU_MONTANT_TTC, d.Nom AS DMND_NOM, c.Abrege
            FROM v2.FACTURE AS f INNER JOIN rcs.Demande AS d ON d.NumeroDemande = f.FACTU_NUM_DEMANDE
            INNER JOIN fac.ClientNomme AS c ON c.Id = f.FACTU_ID_CLIEN
            WHERE f.FACTU_NUMERO_FACTURE = @n
            """, ct, new SqlParameter("@n", numero));
        if (!await r.ReadAsync(ct)) return null;
        string? T(string col) => FormeLigne.Texte(r, col) is { Length: > 0 } t ? t : null;
        return new FactureLue(numero, FormeLigne.Texte(r, "FACTU_NUM_DEMANDE"), CriteresConsultation.EntierDe(r, "DMND_ID_AFFRE"),
            CriteresConsultation.EntierDe(r, "DMND_ID_ARRV"), Convert.ToInt32(r["FACTU_ID_CLIEN"], CultureInfo.InvariantCulture), T("Type"),
            FormeLigne.DateDe(r, "FACTU_DATE_COMPTABILISATION"), CriteresConsultation.Decimal(r, "FACTU_MONTANT_TTC") ?? 0m, T("DMND_NOM"), T("Abrege"));
    }

    /// <summary>Insère un encaissement comme ENCAISSEMENT.Insertion (:518-578 : les chaînes vides en NULL, DQ ; titre 32, banque et payeur 99,
    /// commentaire 255 caractères) et le pose dans la file NF525.</summary>
    internal static async Task<int> InsererEncaissementAsync(GesteEnCours geste, decimal montant, DateTime date, string mode, string? titre, string? banque,
        string? payeur, string? commentaire, int? arrivee, int? utilisateur, CancellationToken ct)
    {
        static object? Dq(string? s, int n) => string.IsNullOrWhiteSpace(s) ? null : EncaissementsExpresso.Couper(s.Trim(), n);
        var id = await geste.InsererAsync("v2.ENCAISSEMENT", "ENCMT_ID_ENCMT", new Dictionary<string, object?>
        {
            ["ENCMT_ID_ARRV"] = arrivee is null or 0 ? null : arrivee, ["ENCMT_MONTANT"] = montant, ["ENCMT_DATE_ENCAISSEMENT"] = date,
            ["ENCMT_COMPTE_BANCAIRE_REMIS"] = null, ["ENCMT_NUMERO_TITRE"] = Dq(titre, 32), ["ENCMT_DESIGNATION_BANQUE"] = Dq(banque, 99),
            ["ENCMT_DESIGNATION_PAYEUR"] = Dq(payeur, 99), ["ENCMT_ID_UTLST"] = utilisateur, ["ENCMT_MODE_PAIEMENT"] = mode, ["ENCMT_ORIGINE"] = null,
            ["ENCMT_DATE_TVA"] = null, ["ENCMT_REMIS"] = null, ["ENCMT_ID_BANQU"] = null, ["ENCMT_COMMENTAIRE"] = Dq(commentaire, 255),
            ["ENCMT_RECU_ID_ADRBS"] = null, ["ENCMT_GUID"] = null,
        }, ct);
        await SignatureNf525V2.NouvelEncaissementAsync(geste, id, ct);
        return id;
    }

    /// <summary>Insère une ventilation comme VENTILATION.Insertion (:115-190).</summary>
    internal static Task<int> InsererVentilationAsync(GesteEnCours geste, int encaissement, int affaire, int client, int? payeur, decimal montant, DateTime date,
        CancellationToken ct)
        => geste.InsererAsync("v2.VENTILATION", "VENTI_ID_VENTI", new Dictionary<string, object?>
        {
            ["VENTI_ID_PYEUR"] = payeur, ["VENTI_ID_ENCMT"] = encaissement, ["VENTI_ID_AFFRE"] = affaire, ["VENTI_ID_CLIEN"] = client,
            ["VENTI_MONTANT"] = montant, ["VENTI_DATE_DEMANDE_TPG"] = null, ["VENTI_DATE_VENTILATION"] = date,
        }, ct);

    // ---- Passer en perte ou en profit (SolderPerteProfit FGG:5049-5132, AffichageMenuPerteProfit :5858-5923). ----
    internal static async Task<IssueGeste> PerteProfitAsync(GesteEnCours geste, bool profit, CancellationToken ct)
    {
        var mot = profit ? "profit" : "perte";
        var reglage = profit ? "EXPRESSO_MODE_PAIEMENT_PROFIT" : "EXPRESSO_MODE_PAIEMENT_PERTE";
        if (await FacturationV2.ReglageAsync(geste, reglage, ct) is not { Length: > 0 } mode)
            return IssueGeste.Refuser($"Le mode de paiement du passage en {mot} n'est pas paramétré ({reglage}, « Facturation Expresso ») : RIG v2 n'offre alors pas ce geste.");
        var (visees, erreurs) = Trier(geste, Noeud.Facture);
        var payeur = await EcrivainLettresChequesGroupees.IntituleGreffeAsync(geste, ct);
        var utilisateur = await DemandeClotureeV2.UtilisateurV2Async(geste, ct);
        var aEcrire = new List<(string Id, FactureLue F, decimal Montant)>();
        foreach (var (id, numero, _) in visees)
        {
            if (await FactureAsync(geste, numero, ct) is not { Affaire: { } affaire } f)
            {
                erreurs.Add(IssueGeste.Ligne(id, $"La facture n° {numero} ou sa demande n'existe plus dans la base du greffe : relisez la liste."));
                continue;
            }
            if (f.Comptabilisee is null) { erreurs.Add(IssueGeste.Ligne(id, $"La facture n° {numero} n'est pas comptabilisée : RIG v2 n'offre le passage en {mot} que sur une facture comptabilisée.")); continue; }
            if (f.TypeClient == "C") { erreurs.Add(IssueGeste.Ligne(id, $"Le client {f.Abrege} est un client en compte : RIG v2 n'offre pas le passage en {mot} à ses factures.")); continue; }
            var solde = await SoldeAsync(geste, affaire, f.Client, ct);
            if (profit ? solde <= 0m : solde >= 0m)
            {
                erreurs.Add(IssueGeste.Ligne(id, $"Le solde de l'affaire {affaire} pour le client {f.Abrege} est de {CriteresConsultation.Euros(solde)} : le passage en {mot} " +
                                                 $"vise un solde {(profit ? "créditeur (positif)" : "débiteur (négatif)")}."));
                continue;
            }
            aEcrire.Add((id, f, -solde));
        }
        if (aEcrire.Count == 0) return Refus(erreurs, "Aucune facture n'est sélectionnée dans la liste.");
        var traces = new List<TraceGeste>();
        var faits = new List<string>();
        foreach (var (_, f, montant) in aEcrire)
        {
            var encaissement = await InsererEncaissementAsync(geste, montant, geste.Maintenant, mode, null, null, payeur, $"Passage en {mot} automatique",
                f.Arrivee, utilisateur, ct);
            await InsererVentilationAsync(geste, encaissement, f.Affaire!.Value, f.Client, null, montant, geste.Maintenant, ct);
            traces.Add(new TraceGeste("encaissement", $"l'encaissement n° {encaissement}", encaissement.ToString(CultureInfo.InvariantCulture), "a cree", null,
                new { Geste = $"passage en {mot}", Facture = f.Numero, Affaire = f.Affaire, Client = f.Abrege, Montant = montant, Mode = mode }));
            faits.Add($"Facture n° {f.Numero} passée en {mot} : encaissement n° {encaissement} de {CriteresConsultation.Euros(montant)} ({mode})");
        }
        return new IssueGeste.Fait(Message(faits, erreurs), [.. traces], [.. aEcrire.Select(a => a.Id)]) { Erreurs = [.. erreurs] };
    }

    /// <summary>Un client par son abrégé : son id, son type, son statut, son compte et son mode de paiement ; null s'il n'existe pas.</summary>
    internal sealed record ClientLu(int Id, string Abrege, string? Type, string? Statut, string? NumeroCompte, string? ModePaiement, bool ComptePc, string Designation);

    internal static async Task<ClientLu?> ClientAsync(GesteEnCours geste, string? abrege, int? id, CancellationToken ct)
    {
        await using var r = await geste.LireAsync($"""
            SELECT TOP (1) Id, Abrege, Type, Statut, NumeroCompte, ModePaiement, EstComptePc,
                   LTRIM(RTRIM(CONCAT(Civilite, ' ', Nom, ' ', Prenom))) AS Designation
            FROM fac.ClientNomme WHERE {(id is null ? "Abrege = @x" : "Id = @x")}
            """, ct, new SqlParameter("@x", (object?)id ?? abrege ?? ""));
        if (!await r.ReadAsync(ct)) return null;
        string? T(string c) => FormeLigne.Texte(r, c) is { Length: > 0 } t ? t : null;
        return new ClientLu(r.GetInt32(0), FormeLigne.Texte(r, "Abrege"), T("Type"), T("Statut"), T("NumeroCompte"), T("ModePaiement"),
            !r.IsDBNull(6) && r.GetBoolean(6), FormeLigne.Texte(r, "Designation"));
    }

    // ---- Transférer un encaissement comptabilisé sur un autre client (MnuEncmtChangeClient_click FGG:5340-5470). ----
    internal static async Task<IssueGeste> TransfererAsync(GesteEnCours geste, CancellationToken ct)
    {
        var abrege = Valeur(geste, ParamClientDestination);
        if (abrege.Length == 0) return IssueGeste.Refuser(new ChampEnErreur(ParamClientDestination, "Choisissez le client de destination (son abrégé)."));
        if (await ClientAsync(geste, abrege, null, ct) is not { } destination)
            return IssueGeste.Refuser(new ChampEnErreur(ParamClientDestination, $"Aucun client d'abrégé « {abrege} » dans la base du greffe."));
        var (visees, erreurs) = Trier(geste, Noeud.Encaissement);
        var clients = await EncaissementsExpresso.ClientsAnnulationAsync(geste, ct);
        var utilisateur = await DemandeClotureeV2.UtilisateurV2Async(geste, ct);
        var traces = new List<TraceGeste>();
        var faits = new List<string>();
        var ecrits = new List<string>();
        foreach (var (id, cle, _) in visees)
        {
            var idEncaissement = int.Parse(cle, CultureInfo.InvariantCulture);
            if (await EncaissementsExpresso.LireAsync(geste, idEncaissement, ct) is not { } e)
            { erreurs.Add(IssueGeste.Ligne(id, $"L'encaissement n° {cle} n'existe plus dans la base du greffe : relisez la liste.")); continue; }
            if (e.Comptabilise is null)
            { erreurs.Add(IssueGeste.Ligne(id, "RIG v2 ne transfère qu'un encaissement comptabilisé : celui-ci se modifie (« Modifier les ventilations »).")); continue; }
            var ventilations = await EncaissementsExpresso.VentilationsAsync(geste, idEncaissement, ct);
            if (ventilations.Count != 1)
            { erreurs.Add(IssueGeste.Ligne(id, "Cet encaissement contient plusieurs ventilations. L'opération est impossible.")); continue; }
            var v = ventilations[0];
            if (v.Client == destination.Id) { erreurs.Add(IssueGeste.Ligne(id, "Le client de destination est identique au client initial.")); continue; }
            if (v.Affaire is not { } affaire || v.Client is not { } client)
            { erreurs.Add(IssueGeste.Ligne(id, "La ventilation de cet encaissement n'a pas d'affaire ou de client : l'opération est impossible.")); continue; }
            var courant = client;
            if (clients.Attente is { } attente && client == attente && clients.Annulation is { } annulation)
            {
                courant = annulation;
                await geste.EcrireAsync("UPDATE v2.VENTILATION SET VENTI_ID_CLIEN = @c WHERE VENTI_ID_VENTI = @v", ct, new SqlParameter("@c", annulation), new SqlParameter("@v", v.Id));
            }
            var jour = geste.Maintenant.Date;
            var du = e.Date.ToString("dd-MM-yyyy", CultureInfo.InvariantCulture);
            var regul = await InsererEncaissementAsync(geste, -e.Montant, jour, "REG", e.Titre, e.Banque, e.Payeur, $"Régul. de l'encmt du {du}", e.Arrivee, utilisateur, ct);
            await InsererVentilationAsync(geste, regul, affaire, courant, v.Payeur, -e.Montant, jour, ct);
            var transfert = await InsererEncaissementAsync(geste, e.Montant, jour, "REG", e.Titre, e.Banque, e.Payeur, $"Transfert de l'encmt du {du}", e.Arrivee, utilisateur, ct);
            await InsererVentilationAsync(geste, transfert, affaire, destination.Id, v.Payeur, e.Montant, jour, ct);
            traces.Add(new TraceGeste("encaissement", $"l'encaissement n° {regul}", regul.ToString(CultureInfo.InvariantCulture), "a cree", null,
                new { Geste = "transfert", Encaissement = e.Id, Montant = -e.Montant, Client = courant, Affaire = affaire }));
            traces.Add(new TraceGeste("encaissement", $"l'encaissement n° {transfert}", transfert.ToString(CultureInfo.InvariantCulture), "a cree", null,
                new { Geste = "transfert", Encaissement = e.Id, Montant = e.Montant, Client = destination.Abrege, Affaire = affaire }));
            faits.Add($"Encaissement n° {e.Id} transféré au client {destination.Abrege} : régularisations n° {regul} ({CriteresConsultation.Euros(-e.Montant)}) et n° {transfert} " +
                      $"({CriteresConsultation.Euros(e.Montant)})");
            ecrits.Add(id);
        }
        if (ecrits.Count == 0) return Refus(erreurs, "Aucun encaissement n'est sélectionné dans la liste.");
        return new IssueGeste.Fait(Message(faits, erreurs), [.. traces], [.. ecrits]) { Erreurs = [.. erreurs] };
    }

    /// <summary>L'affaire et le client que RIG v2 donne à l'ajout d'un encaissement depuis un nœud (MnuAjoutEncmt_Click FGG:2887-3020) ; client null :
    /// le client d'attente.</summary>
    internal static async Task<(int? Affaire, int? Client, string? Refus)> AffaireClientAsync(GesteEnCours geste, Noeud type, string cle, CancellationToken ct)
    {
        async Task<int?> Entier(string sql, object valeur)
        {
            await using var r = await geste.LireAsync(sql, ct, new SqlParameter("@x", valeur));
            return await r.ReadAsync(ct) && !r.IsDBNull(0) ? Convert.ToInt32(r.GetValue(0), CultureInfo.InvariantCulture) : null;
        }
        const string Incompatible = "Votre demande n'a pu aboutir : une incompatibilité a été détectée dans la base de donnée ";
        switch (type)
        {
            case Noeud.Facture or Noeud.Avoir:
                return await FactureAsync(geste, cle, ct) is { } f ? (f.Affaire, f.Client, null) : (null, null, Incompatible);
            case Noeud.Encaissement:
            {
                var ventilations = await EncaissementsExpresso.VentilationsAsync(geste, int.Parse(cle, CultureInfo.InvariantCulture), ct);
                if (ventilations.Count == 0) return (null, null, Incompatible);
                return (ventilations[0].Affaire, ventilations.Count > 1 ? null : ventilations[0].Client, null);
            }
            case Noeud.Demande:
            {
                var affaire = await Entier("SELECT IdAffaire AS DMND_ID_AFFRE FROM rcs.Demande WHERE Id = @x", cle);
                var client = await Entier("SELECT TOP (1) f.FACTU_ID_CLIEN FROM v2.FACTURE AS f INNER JOIN rcs.Demande AS d ON d.NumeroDemande = f.FACTU_NUM_DEMANDE WHERE d.Id = @x", cle)
                             ?? await Entier("SELECT IdClient FROM rcs.Demande WHERE Id = @x", cle);
                return (affaire, client, affaire is null ? Incompatible : null);
            }
            case Noeud.Tarification:
            {
                var affaire = await Entier("SELECT TOP (1) IdAffaire AS DMND_ID_AFFRE FROM rcs.Demande WHERE NumeroDemande = @x", cle);
                var client = await Entier("SELECT TOP (1) ARTUT_ID_CLIEN FROM v2.ARTICLE_UTILISE WHERE ARTUT_NUM_DEMANDE = @x ORDER BY ARTUT_ID_ARTUT", cle)
                             ?? await Entier("SELECT TOP (1) IdClient FROM rcs.Demande WHERE NumeroDemande = @x AND IdClient IS NOT NULL ORDER BY Id", cle);
                return client is null || affaire is null ? (null, null, Incompatible) : (affaire, client, null);
            }
            case Noeud.Affaire:
            {
                var affaire = int.Parse(cle, CultureInfo.InvariantCulture);
                var clientsAffaire = new List<int>();
                await using (var r = await geste.LireAsync("""
                    SELECT ARTUT_ID_CLIEN FROM v2.ARTICLE_UTILISE WHERE ARTUT_ID_AFFRE = @a AND ARTUT_ID_CLIEN IS NOT NULL
                    UNION SELECT v.VENTI_ID_CLIEN FROM v2.VENTILATION AS v INNER JOIN v2.ENCAISSEMENT AS e ON e.ENCMT_ID_ENCMT = v.VENTI_ID_ENCMT
                          WHERE v.VENTI_ID_AFFRE = @a AND v.VENTI_ID_CLIEN IS NOT NULL AND ISNULL(e.ENCMT_ORIGINE, '') <> 'NTF'
                    """, ct, new SqlParameter("@a", affaire)))
                    while (await r.ReadAsync(ct)) clientsAffaire.Add(Convert.ToInt32(r.GetValue(0), CultureInfo.InvariantCulture));
                return (affaire, clientsAffaire.Count == 1 ? clientsAffaire[0] : null, null);
            }
            default:
                return (null, null, Incompatible);
        }
    }

    /// <summary>Le mode saisi et son type (MODE_PAIEMENT utilisable en saisie, m_cboInit FSE:1377-1398 ; RecupTypePaiement :1416-1432).</summary>
    internal static async Task<(string? Mode, string? Type)> ModeAsync(GesteEnCours geste, string saisi, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT TOP (1) Code, TypeMode FROM fac.ModePaiement
            WHERE (Code = @m OR Libelle = @m) AND EstActif = 1
            """, ct, new SqlParameter("@m", saisi));
        return await r.ReadAsync(ct) ? (r.GetString(0).Trim(), r.IsDBNull(1) ? null : r.GetString(1).Trim()) : (null, null);
    }

    /// <summary>La date d'encaissement saisie et ses contrôles (m_TesterDate FSE:2479-2524) ; null et l'erreur du champ si elle est refusée.</summary>
    private static async Task<(DateTime? Date, ChampEnErreur? Erreur)> DateAsync(GesteEnCours geste, IEnumerable<int> clients, CancellationToken ct)
    {
        // fix-ok: mesuré le 10/12/2026 sur la copie de dev -- l'encaissement 1049316 ajouté par l'écran portait 04:39:33 ; banc rouge (PROC_GCOM bloc 35,
        // date exacte) puis vert après cette correction.
        // La date de FSE est un jour sans heure : dtDate.Value = Format(Now, "DD/MM/YYYY") à l'ouverture (FrmSaisieEncmtEvol.frm:657), recopiée
        // dans l'encaissement et ses ventilations (:1830, :1850) -- minuit, comme les encaissements saisis de RIG_DEV.
        var date = geste.Maintenant.Date;
        if (Saisi(geste, ParamDate))
        {
            if (CriteresConsultation.Date(Valeur(geste, ParamDate)) is not { } d) return (null, new ChampEnErreur(ParamDate, "La date d'encaissement ne se lit pas (jj/mm/aaaa)."));
            date = d.Date;
        }
        return await TesterDateAsync(geste, date, clients, ParamDate, ct) is { } erreur ? (null, erreur) : (date, null);
    }

    /// <summary>m_TesterDate (FSE:2479-2524), sur la date <paramref name="date"/> : rien à contrôler le jour même ; sinon pas après aujourd'hui, pas
    /// avant le mois qui suit la dernière période de TVA validée, pas avant le dernier relevé validé d'un client ventilé. L'erreur va au champ
    /// <paramref name="champ"/>.</summary>
    internal static async Task<ChampEnErreur?> TesterDateAsync(GesteEnCours geste, DateTime date, IEnumerable<int> clients, string champ, CancellationToken ct)
    {
        if (date.Date == geste.Maintenant.Date) return null;
        if (date.Date > geste.Maintenant.Date) return new ChampEnErreur(champ, "La date de l'encaissement ne peut être supérieure à la date du jour.");
        await using (var r = await geste.LireAsync("SELECT TOP (1) Code FROM fac.ReglageFacturation WHERE Code LIKE 'T%4' ORDER BY DateEffet DESC, Id DESC", ct))
        {
            if (await r.ReadAsync(ct) && r.GetString(0) is { Length: >= 7 } ident
                && int.TryParse(ident.AsSpan(1, 2), CultureInfo.InvariantCulture, out var mois) && int.TryParse(ident.AsSpan(3, 4), CultureInfo.InvariantCulture, out var annee)
                && mois is >= 1 and <= 12 && date.Date < new DateTime(annee, mois, 1).AddMonths(1))
                return new ChampEnErreur(champ, "La date de l'encaissement ne peut être inférieure à la dernière période de TVA validée.");
        }
        if (await DemandeClotureeV2.TableAsync(geste, "fac.SoldeClient", ct))
            foreach (var client in clients.Distinct())
            {
                await using var r = await geste.LireAsync("""
                    SELECT TOP (1) c.Abrege, s.DateSolde AS CLISO_DATE_SOLDE FROM fac.SoldeClient AS s INNER JOIN fac.ClientNomme AS c ON c.Id = s.IdClient
                    WHERE s.IdClient = @c ORDER BY s.DateSolde DESC
                    """, ct, new SqlParameter("@c", client));
                if (await r.ReadAsync(ct) && FormeLigne.DateDe(r, "CLISO_DATE_SOLDE") is { } solde && date.Date < solde.Date)
                    return new ChampEnErreur(champ, $"La date de l'encaissement ne peut être inférieure à date du dernier relevé validé (client {FormeLigne.Texte(r, "Abrege")}).");
            }
        return null;
    }

    /// <summary>L'arrivée d'un encaissement ajouté (m_MajEncmtArrv FSE:2356-2406) : celle de la première demande de l'affaire, sinon la première arrivée.</summary>
    private static async Task<int?> ArriveeAffaireAsync(GesteEnCours geste, int affaire, CancellationToken ct)
    {
        await using (var r = await geste.LireAsync("SELECT TOP (1) IdArrivee AS DMND_ID_ARRV FROM rcs.Demande WHERE IdAffaire = @a ORDER BY Id", ct, new SqlParameter("@a", affaire)))
            if (await r.ReadAsync(ct) && !r.IsDBNull(0) && Convert.ToInt32(r.GetValue(0), CultureInfo.InvariantCulture) is var a && a != 0 && a != 1) return a;
        if (!await DemandeClotureeV2.TableAsync(geste, "rcs.Arrivee", ct)) return null;
        await using var premiere = await geste.LireAsync("SELECT TOP (1) Id FROM rcs.Arrivee ORDER BY Id", ct);
        return await premiere.ReadAsync(ct) ? Convert.ToInt32(premiere.GetValue(0), CultureInfo.InvariantCulture) : null;
    }

    // ---- Ajouter un encaissement depuis un nœud (MnuAjoutEncmt_Click FGG:2863-3110), ou solder une facture (MnuSolder_Click FGG:5134-5272). ----
    internal static async Task<IssueGeste> AjouterEncaissementAsync(GesteEnCours geste, bool solder, CancellationToken ct)
    {
        var (visees, erreurs) = solder ? Trier(geste, Noeud.Facture)
                                       : Trier(geste, Noeud.Affaire, Noeud.Demande, Noeud.Tarification, Noeud.Facture, Noeud.Avoir, Noeud.Encaissement);
        if (visees.Count == 0) return Refus(erreurs, solder ? "Aucune facture n'est sélectionnée dans la liste." : "Cochez la ligne de l'affaire à encaisser.");
        if (visees.Count > 1)
            return IssueGeste.Refuser("Un encaissement se saisit depuis une seule ligne de l'arbre (une affaire) : cochez-en une seule.",
                [.. visees.Skip(1).Select(v => IssueGeste.Ligne(v.Id, "Cochez une seule ligne pour ajouter un encaissement.")), .. erreurs]);
        var (id, cle, type) = visees[0];
        var (affaire, idClient, refus) = await AffaireClientAsync(geste, type, cle, ct);
        if (refus is not null || affaire is null) return IssueGeste.Refuser(refus ?? "L'affaire de la ligne cochée est introuvable.", [IssueGeste.Ligne(id, refus ?? "Affaire introuvable.")]);
        await using (var r = await geste.LireAsync("SELECT COUNT(*) FROM rcs.Demande WHERE IdAffaire = @a", ct, new SqlParameter("@a", affaire)))
            if (await r.ReadAsync(ct) && r.GetInt32(0) == 0)
                return IssueGeste.Refuser(new[] { IssueGeste.Ligne(id, solder ? "Solder la facture est impossible si l'affaire ne contient aucune demande."
                                                                              : "L'ajout d'encaissement est impossible si l'affaire ne contient aucune demande.") });
        var clients = await EncaissementsExpresso.ClientsAnnulationAsync(geste, ct);
        var client = idClient is { } c ? await ClientAsync(geste, null, c, ct) : clients.Attente is { } att ? await ClientAsync(geste, null, att, ct) : null;
        if (client is null) return IssueGeste.Refuser(new[] { IssueGeste.Ligne(id, "Le client de cette ligne est introuvable (ni client, ni client d'attente de compte 99999999).") });
        if (client.ComptePc)
            return IssueGeste.Refuser(new[] { IssueGeste.Ligne(id, $"Le client {client.Abrege} est un compte de procédure collective : son encaissement se saisit avec ses tiers payeurs " +
                                                                   "(comptes des procédures collectives), pas ici.") });
        // Le mode : celui saisi, sinon celui du client, sinon « CH » (FSE Initialiser :868-884). Lu avant le montant : en mode PV, le montant
        // est celui de la provision reprise.
        var modeSaisi = Saisi(geste, ParamMode) ? Valeur(geste, ParamMode) : client.ModePaiement ?? "CH";
        var (mode, typeMode) = await ModeAsync(geste, modeSaisi, ct);
        if (mode is null) return IssueGeste.Refuser(new ChampEnErreur(ParamMode, $"Le mode de réglement « {modeSaisi} » n'est pas un mode de paiement utilisable en saisie."));
        if (string.IsNullOrEmpty(typeMode))
            return IssueGeste.Refuser(new ChampEnErreur(ParamMode, "Le type de paiement associé au mode de paiement séléctionné est introuvable."));
        var repris = mode == "PV" ? await EncaissementReprisAsync(geste, ct) : null;
        if (repris is { Erreur: { } erreurRepris }) return IssueGeste.Refuser(erreurRepris);
        decimal montant;
        decimal? solde = null;
        if (repris is { } r0) montant = r0.Montant;
        else if (solder)
        {
            solde = await SoldeAsync(geste, affaire.Value, client.Id, ct);
            montant = -solde.Value;
            if (montant <= 0m) return IssueGeste.Refuser(new[] { IssueGeste.Ligne(id, "Cette facture est déjà soldée.") });
        }
        else
        {
            if (!Saisi(geste, ParamMontant)) return IssueGeste.Refuser(new ChampEnErreur(ParamMontant, "Le montant de l'encaissement n'est pas saisi."));
            if (CriteresConsultation.Montant(Valeur(geste, ParamMontant)) is not { } m) return IssueGeste.Refuser(new ChampEnErreur(ParamMontant, "Le montant ne se lit pas."));
            montant = decimal.Round(m, 2);
            if (montant == 0m) return IssueGeste.Refuser(new ChampEnErreur(ParamMontant, "Au moins une de vos ventilations avait un montant à ZERO, ce qui est interdit."));
        }
        var payeur = repris is { } r1 ? r1.Payeur : Saisi(geste, ParamPayeur) ? Valeur(geste, ParamPayeur) : client.Id == clients.Attente ? "" : client.Designation;
        if (typeMode != "ES" && payeur.Length == 0) return IssueGeste.Refuser(new ChampEnErreur(ParamPayeur, "Le payeur n'est pas renseigné."));
        if (typeMode == "RBT" && montant >= 0m)
            return IssueGeste.Refuser(new ChampEnErreur(ParamMontant, "Le mode de paiement choisi est de type 'Remboursement'. Il ne peut être associé qu'à un montant négatif."));
        if (montant < 0m && typeMode != "RBT" && typeMode != "REG" && mode != "PV")
            return IssueGeste.Refuser(new ChampEnErreur(ParamMontant, "Vous avez saisi un encaissement avec un montant négatif.  Pourtant le mode de réglement choisi n'est ni un remboursement ni une régularisation !"));
        if (client.Statut == "S")
            return IssueGeste.Refuser(new[] { IssueGeste.Ligne(id, $"La ventilation sur l'affaire {affaire} est affectée à un client en sommeil.") });
        var (date, erreurDate) = await DateAsync(geste, [client.Id], ct);
        if (erreurDate is not null) return IssueGeste.Refuser(erreurDate);
        var utilisateur = await DemandeClotureeV2.UtilisateurV2Async(geste, ct);
        var arrivee = await ArriveeAffaireAsync(geste, affaire.Value, ct);
        var encaissement = await InsererEncaissementAsync(geste, montant, date!.Value, mode, repris?.Titre ?? Valeur(geste, ParamTitre),
            repris is { } r2 ? r2.Banque : Valeur(geste, ParamBanque), payeur, Valeur(geste, EcrivainGestionCommerciale.ParamCommentaire), arrivee, utilisateur, ct);
        await InsererVentilationAsync(geste, encaissement, affaire.Value, client.Id, null, montant, date.Value, ct);
        // La provision reprise est consommée (Encaissement.Sauve, RigMetier\Facture\Encaissement.cs:708-713 : « Update ENCAISSEMENT_REPRIS Set
        // ENRPS_CONSOMMER=1 Where ENRPS_NUMERO_TITRE= ... AND ENRPS_CONSOMMER = 0 ») -- ici dans la transaction du geste, sous le verrou de sa lecture.
        if (repris is { } r3)
            await geste.EcrireAsync("UPDATE rec.ProvisionReprise SET Consommee = 1 WHERE NumeroTitre = @t AND Consommee = 0", ct, new SqlParameter("@t", r3.Titre));
        var trace = new TraceGeste("encaissement", $"l'encaissement n° {encaissement}", encaissement.ToString(CultureInfo.InvariantCulture), "a cree", null,
            new { Geste = solder ? "solde de la facture" : "ajout", Ligne = id, Affaire = affaire, Client = client.Abrege, Montant = montant, Mode = mode, Payeur = payeur,
                  ProvisionReprise = repris?.Titre });
        // En mode PV, le montant est celui de la provision (FSE txtNumTitre_Validate :3590-3600) : la facture n'est dite soldée que s'il la solde.
        var soldee = solder && solde is not null;
        return IssueGeste.Ecrit($"Encaissement n° {encaissement} de {CriteresConsultation.Euros(montant)} ({mode}) ventilé sur l'affaire {affaire}, client {client.Abrege}" +
                                (repris is { } r4 ? $" ; la provision reprise {r4.Titre} est consommée" : "") +
                                (soldee ? $" : la facture n° {cle} est soldée." : "."), [id], trace);
    }

    /// <summary>Une provision reprise d'un ancien logiciel (ENCAISSEMENT_REPRIS, rec.ProvisionReprise dans la V3, REC-013), ou le champ en rouge.</summary>
    private sealed record ProvisionReprise(string Titre, decimal Montant, string Payeur, string Banque, ChampEnErreur? Erreur);

    /// <summary>
    /// L'ENCAISSEMENT REPRIS (mode PV) : FrmSaisieEncmtEvol.frm txtNumTitre_Validate (:3562-3612) et m_ChargerEncmtRepris (:4117-4170). Le numéro de
    /// titre désigne une provision reprise NON consommée (« ENRPS_CONSOMMER = 0 ») ; son montant (converti des francs : FRF / 6.55957, « 0.00 »),
    /// son nom de dossier et sa banque remplacent la saisie (RIG v2 les verrouille). Sans provision : « L'encaissement X à reprendre n'existe pas
    /// ou est déjà utilisé, vous ne pouvez pas en créer de nouveau » (:3576-3579). Le titre est exigé : sans lui, RIG v2 ne cherche aucune
    /// provision (:3571) et enregistrerait un « PV » sans reprise (frmEncmnt.frm:663, le contrôle « Un encaissement repris doit obligatoirement
    /// comporter un numéro de titre », que la V3 rétablit). La ligne est lue sous verrou : deux gestes ne consomment pas la même provision.
    /// </summary>
    private static async Task<ProvisionReprise> EncaissementReprisAsync(GesteEnCours geste, CancellationToken ct)
    {
        var titre = Valeur(geste, ParamTitre).Trim();
        if (titre.Length == 0)
            return new ProvisionReprise("", 0m, "", "", new ChampEnErreur(ParamTitre,
                "Un encaissement repris doit obligatoirement comporter un numéro de titre : saisissez le numéro de la provision reprise, ou choisissez un autre mode de paiement."));
        await using var r = await geste.LireAsync("""
            SELECT Montant, NomDossier, Banque, Devise FROM rec.ProvisionReprise WITH (UPDLOCK, HOLDLOCK)
            WHERE NumeroTitre = @t AND Consommee = 0
            """, ct, new SqlParameter("@t", titre));
        if (!await r.ReadAsync(ct))
            return new ProvisionReprise(titre, 0m, "", "", new ChampEnErreur(ParamTitre,
                $"L'encaissement {titre} à reprendre n'existe pas ou est déjà utilisé, vous ne pouvez pas en créer de nouveau. Vérifiez votre saisie du numéro de titre ou changez le mode de paiement."));
        var brut = r.IsDBNull(0) ? null : r.GetString(0);
        if (CriteresConsultation.Montant(brut) is not { } m)
            return new ProvisionReprise(titre, 0m, "", "", new ChampEnErreur(ParamTitre, $"Le montant de la provision reprise {titre} ne se lit pas (« {brut} »)."));
        var devise = r.IsDBNull(3) ? "" : r.GetString(3);
        var montant = decimal.Round(string.Equals(devise.Trim(), "FRF", StringComparison.OrdinalIgnoreCase) ? m / 6.55957m : m, 2, MidpointRounding.AwayFromZero);
        return new ProvisionReprise(titre, montant, r.GetString(1).Trim(), r.IsDBNull(2) ? "" : r.GetString(2).Trim(), null);
    }

    /// <summary>Une ventilation saisie : « affaire ; client (abrégé) ; montant ».</summary>
    private sealed record VentilationSaisie(int Affaire, ClientLu Client, decimal Montant);

    private static async Task<(List<VentilationSaisie>? Lignes, ChampEnErreur? Erreur)> VentilationsSaisiesAsync(GesteEnCours geste, CancellationToken ct)
    {
        var lignes = new List<VentilationSaisie>();
        var n = 0;
        // La grille de l'écran (TypeChamp.ListeEditable, web/src/ecrans/formes/ListeEditable.tsx) : un tableau JSON d'objets, une clé par colonne ; à
        // défaut, une ligne de texte « affaire ; client ; montant » par ventilation.
        var texte = Valeur(geste, ParamVentilations);
        List<string[]> brutes;
        if (texte.StartsWith('['))
        {
            try
            {
                brutes = [.. (System.Text.Json.JsonSerializer.Deserialize<List<Dictionary<string, string>>>(texte) ?? [])
                    .Select(l => new[] { l.GetValueOrDefault(ColonneAffaire) ?? "", l.GetValueOrDefault(ColonneClient) ?? "", l.GetValueOrDefault(ColonneMontant) ?? "" })
                    .Where(c => c.Any(x => x.Trim().Length > 0))];
            }
            catch (System.Text.Json.JsonException)
            {
                return (null, new ChampEnErreur(ParamVentilations, "La grille des ventilations ne se lit pas : ressaisissez-la."));
            }
        }
        else brutes = [.. texte.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).Select(l => l.Split([';', '|'], StringSplitOptions.TrimEntries))];
        foreach (var parts in brutes)
        {
            n++;
            var ligne = string.Join(" ; ", parts);
            if (parts.Length != 3)
                return (null, new ChampEnErreur(ParamVentilations, $"Ligne {n} : « affaire ; client (abrégé) ; montant » attendus ({ligne})."));
            if (CriteresConsultation.Entier(parts[0]) is not { } affaire || affaire == 0)
                return (null, new ChampEnErreur(ParamVentilations, "La ventilation suivante n'est pas correctement remplie : N° identifiant manquant."));
            if (parts[1].Length == 0 || await ClientAsync(geste, parts[1], null, ct) is not { } client)
                return (null, new ChampEnErreur(ParamVentilations, $"La ventilation sur l'affaire {affaire} n'est pas correctement remplie : client manquant."));
            if (CriteresConsultation.Montant(parts[2]) is not { } montant)
                return (null, new ChampEnErreur(ParamVentilations, $"Ligne {n} : le montant ne se lit pas ({parts[2]})."));
            if (decimal.Round(montant, 2) == 0m)
                return (null, new ChampEnErreur(ParamVentilations, $"La ventilation sur l'affaire {affaire} n'est pas correctement remplie : Montant Nul."));
            lignes.Add(new VentilationSaisie(affaire, client, decimal.Round(montant, 2)));
        }
        return (lignes, null);
    }

    // ---- Modifier un encaissement (FSE enacm_UpdEncmt) ou ses ventilations (enacm_AddProvi / UpdProvi / DelProvi). ----
    internal static async Task<IssueGeste> ModifierAsync(GesteEnCours geste, bool encaissementAussi, CancellationToken ct)
    {
        var (visees, erreurs) = Trier(geste, Noeud.Encaissement, Noeud.Ventilation);
        // Une ventilation cochée désigne son encaissement (m_RecupererObjEncmt FGG:3128-3152 : le nœud parent).
        var encaissements = new List<(string Id, int Encaissement)>();
        foreach (var (id, cle, type) in visees)
        {
            if (type == Noeud.Encaissement) { encaissements.Add((id, int.Parse(cle, CultureInfo.InvariantCulture))); continue; }
            await using var r = await geste.LireAsync("SELECT VENTI_ID_ENCMT FROM v2.VENTILATION WHERE VENTI_ID_VENTI = @v", ct, new SqlParameter("@v", cle));
            if (await r.ReadAsync(ct) && !r.IsDBNull(0)) encaissements.Add((id, r.GetInt32(0)));
            else erreurs.Add(IssueGeste.Ligne(id, $"La ventilation n° {cle} n'existe plus dans la base du greffe : relisez la liste."));
        }
        if (encaissements.Select(e => e.Encaissement).Distinct().Count() > 1)
            return IssueGeste.Refuser("La grille des ventilations porte sur un seul encaissement : cochez un encaissement (ou une de ses ventilations).",
                [.. encaissements.Skip(1).Select(e => IssueGeste.Ligne(e.Id, "Cochez un seul encaissement.")), .. erreurs]);
        if (encaissements.Count == 0) return Refus(erreurs, "Aucun encaissement n'est sélectionné dans la liste.");
        var (idLigne, idEncaissement) = encaissements[0];
        if (await EncaissementsExpresso.LireAsync(geste, idEncaissement, ct) is not { } e)
            return IssueGeste.Refuser(new[] { IssueGeste.Ligne(idLigne, $"L'encaissement n° {idEncaissement} n'existe plus dans la base du greffe : relisez la liste.") });
        // ValideActionEncaissExterieur (FGG:5304-5319) : un encaissement d'une source extérieure ne se modifie pas.
        if (await DemandeClotureeV2.ColonneAsync(geste, "v2.ENCAISSEMENT", "ENCMT_EXT_SOURCE", ct))
        {
            await using var r = await geste.LireAsync("SELECT ENCMT_EXT_SOURCE FROM v2.ENCAISSEMENT WHERE ENCMT_ID_ENCMT = @e", ct, new SqlParameter("@e", idEncaissement));
            if (await r.ReadAsync(ct) && !r.IsDBNull(0) && r.GetString(0).Trim() is { Length: > 0 } source)
                return IssueGeste.Refuser(new[] { IssueGeste.Ligne(idLigne, $"Cet encaissement provient d'une source extérieure ({source}). Sa suppression ou modification est interdite.") });
        }
        var avant = await EncaissementsExpresso.VentilationsAsync(geste, idEncaissement, ct);
        List<VentilationSaisie>? nouvelles = null;
        if (!encaissementAussi || Saisi(geste, ParamVentilations))
        {
            var (saisies, erreurSaisie) = await VentilationsSaisiesAsync(geste, ct);
            if (erreurSaisie is not null) return IssueGeste.Refuser(erreurSaisie);
            if (saisies!.Count == 0) return IssueGeste.Refuser(new ChampEnErreur(ParamVentilations, "Saisissez les ventilations de l'encaissement : « affaire ; client (abrégé) ; montant », une par ligne."));
            nouvelles = saisies;
        }
        // L'action d'AllowMiseAJour : ajout seul, suppression seule, sinon modification.
        var action = encaissementAussi || nouvelles is null ? EncaissementsExpresso.ActionMiseAJour.Modification
            : nouvelles.Count > avant.Count && avant.All(a => nouvelles.Any(s => s.Affaire == a.Affaire && s.Client.Id == a.Client && s.Montant == a.Montant))
                ? EncaissementsExpresso.ActionMiseAJour.Ajout
            : nouvelles.Count < avant.Count && nouvelles.All(s => avant.Any(a => s.Affaire == a.Affaire && s.Client.Id == a.Client && s.Montant == a.Montant))
                ? EncaissementsExpresso.ActionMiseAJour.Suppression : EncaissementsExpresso.ActionMiseAJour.Modification;
        var droits = await EncaissementsExpresso.DroitsAsync(geste, ct);
        if (await EncaissementsExpresso.ControlerMiseAJourAsync(geste, e, avant, droits, ct, action) is { } refus)
            return IssueGeste.Refuser(new[] { IssueGeste.Ligne(idLigne, refus) });
        // Les saisies de l'encaissement (FSE m_VerifierSaisie :1861-1922) : montant et date figés sous NF525 (Initialiser :1006-1013).
        string mode = e.Mode ?? "", titre = e.Titre ?? "", banque = e.Banque ?? "", payeur = e.Payeur ?? "", commentaire = e.Commentaire ?? "";
        if (encaissementAussi)
        {
            // Un encaissement repris (mode PV) ne se modifie pas, seules ses ventilations (FrmSaisieEncmtEvol.frm Initialiser :720-729 : le cadre de
            // l'encaissement désactivé, « Encaissement repris - Ne peut être modifié »).
            if (e.Mode == "PV" && new[] { (ParamMode, mode), (ParamTitre, titre), (ParamBanque, banque), (ParamPayeur, payeur),
                    (EcrivainGestionCommerciale.ParamCommentaire, commentaire) }.FirstOrDefault(c => Saisi(geste, c.Item1) && Valeur(geste, c.Item1).Trim() != c.Item2.Trim())
                    is { Item1: { } champRepris })
                return IssueGeste.Refuser(new ChampEnErreur(champRepris, "Encaissement repris - Ne peut être modifié : seules ses ventilations se modifient."));
            if (Saisi(geste, ParamMontant) && CriteresConsultation.Montant(Valeur(geste, ParamMontant)) is { } m && decimal.Round(m, 2) != e.Montant)
                return IssueGeste.Refuser(new ChampEnErreur(ParamMontant, "Certification NF525 : le montant d'un encaissement enregistré ne se modifie pas (annulez-le, puis saisissez-en un autre)."));
            if (Saisi(geste, ParamDate) && CriteresConsultation.Date(Valeur(geste, ParamDate)) is { } d && d.Date != e.Date.Date)
                return IssueGeste.Refuser(new ChampEnErreur(ParamDate, "Certification NF525 : la date d'un encaissement enregistré ne se modifie pas."));
            if (Saisi(geste, ParamMode))
            {
                var (modeSaisi, typeMode) = await ModeAsync(geste, Valeur(geste, ParamMode), ct);
                if (modeSaisi is null) return IssueGeste.Refuser(new ChampEnErreur(ParamMode, $"Le mode de réglement « {Valeur(geste, ParamMode)} » n'est pas un mode de paiement utilisable en saisie."));
                if (modeSaisi == "PV" && mode != "PV") return IssueGeste.Refuser(new ChampEnErreur(ParamMode, "Ce mode de paiement ne peut être sélectionné"));
                if (modeSaisi != mode && e.Remis is > 0) return IssueGeste.Refuser(new ChampEnErreur(ParamMode, $"L'encaissement fait partie du remis {e.Remis} : son mode ne change pas."));
                if (typeMode == "RBT" && e.Montant >= 0m)
                    return IssueGeste.Refuser(new ChampEnErreur(ParamMode, "Le mode de paiement choisi est de type 'Remboursement'. Il ne peut être associé qu'à un montant négatif."));
                if (e.Montant < 0m && typeMode != "RBT" && typeMode != "REG")
                    return IssueGeste.Refuser(new ChampEnErreur(ParamMode, "Vous avez saisi un encaissement avec un montant négatif.  Pourtant le mode de réglement choisi n'est ni un remboursement ni une régularisation !"));
                mode = modeSaisi;
                if (typeMode != "ES" && (Saisi(geste, ParamPayeur) ? Valeur(geste, ParamPayeur) : payeur).Length == 0)
                    return IssueGeste.Refuser(new ChampEnErreur(ParamPayeur, "Le payeur n'est pas renseigné."));
            }
            if (Saisi(geste, ParamTitre)) titre = Valeur(geste, ParamTitre);
            if (Saisi(geste, ParamBanque)) banque = Valeur(geste, ParamBanque);
            if (Saisi(geste, ParamPayeur)) payeur = Valeur(geste, ParamPayeur);
            if (Saisi(geste, EcrivainGestionCommerciale.ParamCommentaire)) commentaire = Valeur(geste, EcrivainGestionCommerciale.ParamCommentaire);
        }
        // Les contrôles de la grille (CmdValiderGlobal_Click FSE:2048-2149).
        if (nouvelles is not null)
        {
            if (nouvelles.Any(v => e.Montant > 0m ? v.Montant < 0m : v.Montant > 0m))
                return IssueGeste.Refuser(new ChampEnErreur(ParamVentilations, e.Montant > 0m
                    ? "Vous essayez de ventiler un encaissement positif avec une ventilation négative. Ceci n'est pas autorisé."
                    : "Vous essayez de ventiler un encaissement négatif avec une ventilation positive. Ceci n'est pas autorisé."));
            if (nouvelles.FirstOrDefault(v => v.Client.Statut == "S") is { } sommeil)
                return IssueGeste.Refuser(new ChampEnErreur(ParamVentilations, $"La ventilation sur l'affaire {sommeil.Affaire} est affectée à un client en sommeil."));
            foreach (var affaire in nouvelles.Select(v => v.Affaire).Distinct())
            {
                await using var r = await geste.LireAsync("SELECT COUNT(*) FROM rcs.Affaire WHERE Id = @a", ct, new SqlParameter("@a", affaire));
                if (await r.ReadAsync(ct) && r.GetInt32(0) == 0) return IssueGeste.Refuser(new ChampEnErreur(ParamVentilations, $"L'affaire {affaire} n'existe pas dans la base du greffe."));
            }
            var total = nouvelles.Sum(v => v.Montant);
            if (total != e.Montant)
                return IssueGeste.Refuser(new ChampEnErreur(ParamVentilations, $"Le total de vos ventilations représente : {total.ToString("0.##", Francais)} €, alors que votre encaissement " +
                                                                               $"est de : {e.Montant.ToString("0.##", Francais)} € !"));
        }
        // m_TesterDate (CmdValiderGlobal_Click FSE:2151) sur la date de l'encaissement, figée : la TVA validée et le relevé d'un client ventilé la refusent.
        if (await TesterDateAsync(geste, e.Date, (nouvelles?.Select(v => v.Client.Id) ?? avant.Where(a => a.Client is not null).Select(a => a.Client!.Value)),
                nouvelles is not null ? ParamVentilations : ParamDate, ct) is { } erreurDate)
            return IssueGeste.Refuser(erreurDate);
        // Les écritures.
        var traces = new List<TraceGeste>();
        var changes = new List<string>();
        if (encaissementAussi && (mode != (e.Mode ?? "") || titre != (e.Titre ?? "") || banque != (e.Banque ?? "") || payeur != (e.Payeur ?? "") || commentaire != (e.Commentaire ?? "")))
        {
            static object Dq(string s, int n) => s.Trim().Length == 0 ? DBNull.Value : EncaissementsExpresso.Couper(s.Trim(), n)!;
            await geste.EcrireAsync("""
                UPDATE v2.ENCAISSEMENT SET ENCMT_MODE_PAIEMENT = @m, ENCMT_NUMERO_TITRE = @t, ENCMT_DESIGNATION_BANQUE = @b, ENCMT_DESIGNATION_PAYEUR = @p,
                       ENCMT_COMMENTAIRE = @c WHERE ENCMT_ID_ENCMT = @e
                """, ct, new SqlParameter("@m", Dq(mode, 8)), new SqlParameter("@t", Dq(titre, 32)), new SqlParameter("@b", Dq(banque, 99)),
                new SqlParameter("@p", Dq(payeur, 99)), new SqlParameter("@c", Dq(commentaire, 255)), new SqlParameter("@e", idEncaissement));
            traces.Add(new TraceGeste("encaissement", $"l'encaissement n° {idEncaissement}", idEncaissement.ToString(CultureInfo.InvariantCulture), "a modifie",
                new { e.Mode, e.Titre, e.Banque, e.Payeur, e.Commentaire }, new { Mode = mode, Titre = titre, Banque = banque, Payeur = payeur, Commentaire = commentaire }));
            changes.Add("encaissement modifié");
        }
        if (nouvelles is not null)
        {
            var restantes = avant.ToList();
            var gardees = new List<(EncaissementsExpresso.Ventilation Avant, VentilationSaisie Apres)>();
            var ajoutees = new List<VentilationSaisie>();
            foreach (var s in nouvelles)
                if (restantes.FirstOrDefault(a => a.Affaire == s.Affaire && a.Client == s.Client.Id) is { } meme)
                { gardees.Add((meme, s)); restantes.Remove(meme); }
                else ajoutees.Add(s);
            foreach (var (a, s) in gardees.Where(g => g.Avant.Montant != g.Apres.Montant))
            {
                await geste.EcrireAsync("UPDATE v2.VENTILATION SET VENTI_MONTANT = @m WHERE VENTI_ID_VENTI = @v", ct, new SqlParameter("@m", s.Montant), new SqlParameter("@v", a.Id));
                traces.Add(new TraceGeste("encaissement", $"la ventilation n° {a.Id}", a.Id.ToString(CultureInfo.InvariantCulture), "a modifie",
                    new { a.Montant }, new { s.Montant }));
            }
            foreach (var a in restantes)
            {
                await geste.EcrireAsync("DELETE FROM v2.VENTILATION WHERE VENTI_ID_VENTI = @v", ct, new SqlParameter("@v", a.Id));
                traces.Add(new TraceGeste("encaissement", $"la ventilation n° {a.Id}", a.Id.ToString(CultureInfo.InvariantCulture), "a supprime",
                    new { a.Affaire, a.Client, a.Montant, Encaissement = idEncaissement }, null));
            }
            foreach (var s in ajoutees)
            {
                int? payeurPc = null;
                if (s.Client.ComptePc && await DemandeClotureeV2.TableAsync(geste, "pcol.ProcedureCollective", ct))
                {
                    await using var r = await geste.LireAsync("SELECT TOP (1) IdPayeur AS PRCLL_ID_PYEUR FROM pcol.ProcedureCollective WHERE IdClient = @c", ct, new SqlParameter("@c", s.Client.Id));
                    if (await r.ReadAsync(ct) && !r.IsDBNull(0)) payeurPc = Convert.ToInt32(r.GetValue(0), CultureInfo.InvariantCulture);
                }
                var nouvelle = await InsererVentilationAsync(geste, idEncaissement, s.Affaire, s.Client.Id, payeurPc, s.Montant, e.Date, ct);
                traces.Add(new TraceGeste("encaissement", $"la ventilation n° {nouvelle}", nouvelle.ToString(CultureInfo.InvariantCulture), "a cree", null,
                    new { s.Affaire, Client = s.Client.Abrege, s.Montant, Encaissement = idEncaissement }));
            }
            if (gardees.Any(g => g.Avant.Montant != g.Apres.Montant) || restantes.Count > 0 || ajoutees.Count > 0)
                changes.Add($"{nouvelles.Count} ventilation{(nouvelles.Count > 1 ? "s" : "")} ({ajoutees.Count} ajoutée{(ajoutees.Count > 1 ? "s" : "")}, " +
                            $"{restantes.Count} supprimée{(restantes.Count > 1 ? "s" : "")}, {gardees.Count(g => g.Avant.Montant != g.Apres.Montant)} modifiée" +
                            $"{(gardees.Count(g => g.Avant.Montant != g.Apres.Montant) > 1 ? "s" : "")})");
        }
        if (traces.Count == 0) return IssueGeste.Refuser("Rien n'a changé : l'encaissement et ses ventilations sont déjà ceux-là.");
        if (encaissementAussi) await SignatureNf525V2.EncaissementsModifiesAsync(geste, [idEncaissement], ct);
        return new IssueGeste.Fait($"Encaissement n° {idEncaissement} : {string.Join(", ", changes)}.", [.. traces], [idLigne]) { Erreurs = [.. erreurs] };
    }

    /// <summary>Un article d'une facture (ARTICLE_UTILISE) et ce que l'avoir ou la refacturation en recopie.</summary>
    private sealed record ArticleFacture(int Id, string Code, int Quantite, decimal PrixUht, double Taux, decimal Ttc, decimal Inpi, decimal Bodacc, decimal Autre,
        int? Client, string? Commentaire, string? Libelle);

    private static async Task<List<ArticleFacture>> ArticlesFactureAsync(GesteEnCours geste, string numero, CancellationToken ct)
    {
        var colonnes = await EditionsV2.ColonnesAsync(geste, "v2.ARTICLE_UTILISE", ct);
        string Col(string c, string defaut) => colonnes.Contains(c) ? c : defaut;
        var articles = new List<ArticleFacture>();
        await using var r = await geste.LireAsync($"""
            SELECT ARTUT_ID_ARTUT, ISNULL(ARTUT_CODE_ARTICLE, 'LIBRE'), ISNULL(ARTUT_QUANTITE, 0), ISNULL(ARTUT_PRIX_UHT, 0), ISNULL({Col("ARTUT_TAUX_TVA", "0")}, 0),
                   ISNULL(ARTUT_MONTANT_TTC, 0), ISNULL(ARTUT_MONTANT_INPI, 0), ISNULL(ARTUT_MONTANT_BODACC, 0), ISNULL(ARTUT_MONTANT_AUTRE, 0), ARTUT_ID_CLIEN,
                   {Col("ARTUT_COMMENTAIRE", "NULL")}, {Col("ARTUT_LIBELLE", "NULL")}
            FROM v2.ARTICLE_UTILISE WHERE ARTUT_NUMERO_FACTURE = @n ORDER BY ARTUT_ID_ARTUT
            """, ct, new SqlParameter("@n", numero));
        while (await r.ReadAsync(ct))
            articles.Add(new ArticleFacture(r.GetInt32(0), r.GetString(1).Trim(), Convert.ToInt32(r.GetValue(2), CultureInfo.InvariantCulture), r.GetDecimal(3),
                Convert.ToDouble(r.GetValue(4), CultureInfo.InvariantCulture), r.GetDecimal(5), r.GetDecimal(6), r.GetDecimal(7), r.GetDecimal(8),
                r.IsDBNull(9) ? null : r.GetInt32(9), r.IsDBNull(10) ? null : r.GetString(10), r.IsDBNull(11) ? null : r.GetString(11)));
        return articles;
    }

    /// <summary>Le libellé de l'article en vigueur (Article.GetArticle(code), Article.cs:187-202 : ARTCL_CODE_ARTICLE_RIG, appliqué, actif) ; null s'il
    /// n'existe pas.</summary>
    private static async Task<string?> LibelleArticleAsync(GesteEnCours geste, string code, CancellationToken ct) => (await ArticleEnVigueurAsync(geste, code, ct))?.Libelle;

    private static async Task<(string Libelle, bool Titre)?> ArticleEnVigueurAsync(GesteEnCours geste, string code, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT TOP (1) ISNULL(Libelle, ''), ISNULL(TypeArticle, '') FROM fac.Article
            WHERE CodeArticle = @c AND DateApplication <= @le AND Statut = 'A' ORDER BY DateApplication DESC
            """, ct, new SqlParameter("@c", code), new SqlParameter("@le", geste.Maintenant));
        return await r.ReadAsync(ct) ? (r.GetString(0), r.GetString(1).Trim() == "TI") : null;
    }

    /// <summary>Écrit les articles d'une facture neuve (ArticleUtilise.CreateArticleUtilise, ArticleUtilise.cs:200-225, puis les montants recopiés). Un article de composition se rattache au dernier
    /// titre qui le précède (Facture.SaveArticleUtilise, Facture.cs:1225-1245) ; un article disparu du tarif, à aucun.</summary>
    private static async Task EcrireArticlesAsync(GesteEnCours geste, IEnumerable<ArticleFacture> lignes, int affaire, string demande, CancellationToken ct)
    {
        var colonnes = await EditionsV2.ColonnesAsync(geste, "v2.ARTICLE_UTILISE", ct);
        var utilisateur = await DemandeClotureeV2.UtilisateurV2Async(geste, ct);
        int? titre = null;
        foreach (var l in lignes)
        {
            var article = await ArticleEnVigueurAsync(geste, l.Code, ct);
            var valeurs = new Dictionary<string, object?>
            {
                ["ARTUT_ID_AFFRE"] = affaire, ["ARTUT_NUM_DEMANDE"] = demande, ["ARTUT_CODE_ARTICLE"] = l.Code, ["ARTUT_DATE_CREATION"] = geste.Maintenant,
                ["ARTUT_ID_CLIEN"] = l.Client, ["ARTUT_QUANTITE"] = (short)l.Quantite, ["ARTUT_PRIX_UHT"] = l.PrixUht, ["ARTUT_MONTANT_BODACC"] = l.Bodacc,
                ["ARTUT_MONTANT_INPI"] = l.Inpi, ["ARTUT_MONTANT_AUTRE"] = l.Autre, ["ARTUT_MONTANT_TTC"] = l.Ttc,
            };
            if (colonnes.Contains("ARTUT_TAUX_TVA")) valeurs["ARTUT_TAUX_TVA"] = (float)l.Taux;
            if (colonnes.Contains("ARTUT_LIBELLE")) valeurs["ARTUT_LIBELLE"] = l.Libelle;
            if (colonnes.Contains("ARTUT_COMMENTAIRE") && l.Commentaire is { Length: > 0 } c) valeurs["ARTUT_COMMENTAIRE"] = c;
            if (colonnes.Contains("ARTUT_ID_UTLST")) valeurs["ARTUT_ID_UTLST"] = utilisateur;
            if (colonnes.Contains("ARTUT_ID_TITRE_LIE") && article is { Titre: false } && titre is { } lie) valeurs["ARTUT_ID_TITRE_LIE"] = lie;
            var id = await geste.InsererAsync("v2.ARTICLE_UTILISE", "ARTUT_ID_ARTUT", valeurs, ct);
            if (article is { Titre: true }) titre = id;
        }
    }

    // ---- Faire un avoir total (MnuAvoir_Click FGG:3180-3184 -> AvoirDeLaFacture :3186-3457, certifié : MetierFactory.CreerAvoirTotalSansEcran,
    //      RigMetierCom\MetierFactory.cs:856-874 -> Facture.CreateAndSauveFactureAvoirDuReste, RigMetier\Facture\Facture.cs:120-200). ----
    internal static async Task<IssueGeste> AvoirTotalAsync(GesteEnCours geste, CancellationToken ct)
    {
        var (visees, erreurs) = Trier(geste, Noeud.Facture);
        var aEcrire = new List<(string Id, FactureLue F, List<ArticleFacture> Lignes)>();
        foreach (var (id, numero, _) in visees)
        {
            if (await FactureAsync(geste, numero, ct) is not { Affaire: { } } f)
            { erreurs.Add(IssueGeste.Ligne(id, "Votre demande n'a pu aboutir : une incompatibilité a été détectée dans la base de donnée ")); continue; }
            // Le client actif (:3214-3226).
            if (await ClientAsync(geste, null, f.Client, ct) is { Statut: not "A" } sommeil)
            { erreurs.Add(IssueGeste.Ligne(id, $"Vous voulez créer un avoir sur une facture dont le client ({sommeil.Abrege}) n'est pas actif).")); continue; }
            var origine = await ArticlesFactureAsync(geste, numero, ct);
            // Les articles de la facture d'origine, ni introuvables ni en sommeil (:3231-3260).
            var introuvables = new List<string>();
            var enSommeil = new List<string>();
            foreach (var code in origine.Select(a => a.Code))
            {
                await using var r = await geste.LireAsync("SELECT TOP (1) Statut AS ARTCL_STATUT FROM fac.Article WHERE CodeArticle = @c", ct, new SqlParameter("@c", code));
                if (!await r.ReadAsync(ct)) introuvables.Add(code);
                else if (!r.IsDBNull(0) && r.GetString(0).Trim() == "S") enSommeil.Add(code);
            }
            if (introuvables.Count > 0 || enSommeil.Count > 0)
            {
                erreurs.Add(IssueGeste.Ligne(id, string.Join(" ", new[]
                {
                    introuvables.Count > 0 ? $"Les articles suivants de la facture d'origine sont introuvables : {string.Join(",", introuvables)}." : "",
                    enSommeil.Count > 0 ? $"Les articles suivants de la facture d'origine sont en sommeil : {string.Join(",", enSommeil)}." : "",
                }.Where(t => t.Length > 0))));
                continue;
            }
            // Le reste à annuler (:3270-3299) : le montant de la facture moins ses avoirs, rattachés par DMND_NOM ou la référence client.
            var reference = Rattachement.PrefixeAvoir + numero;
            decimal reste;
            await using (var r = await geste.LireAsync("""
                SELECT ABS(ISNULL(f.FACTU_MONTANT_TTC, 0)) - ISNULL((SELECT SUM(ABS(ISNULL(a.FACTU_MONTANT_TTC, 0))) FROM v2.FACTURE AS a
                         LEFT JOIN rcs.Demande AS da ON da.NumeroDemande = a.FACTU_NUM_DEMANDE
                         WHERE LTRIM(RTRIM(ISNULL(da.Nom, ''))) = @ref OR LTRIM(RTRIM(ISNULL(a.FACTU_REFERENCES_CLIENT, ''))) = @ref), 0)
                FROM v2.FACTURE AS f WHERE f.FACTU_NUMERO_FACTURE = @n
                """, ct, new SqlParameter("@ref", reference), new SqlParameter("@n", numero)))
                reste = await r.ReadAsync(ct) ? r.GetDecimal(0) : 0m;
            if (reste <= 0m) { erreurs.Add(IssueGeste.Ligne(id, "Cette facture est deja entierement annulee par un ou plusieurs avoirs.")); continue; }
            // CreerAvoir (Facture.cs:354-395) : chaque article en négatif ; un article de catalogue disparu passe en LIBRE.
            var lignes = new List<ArticleFacture>();
            foreach (var a in origine)
            {
                var code = a.Code != "LIBRE" && await LibelleArticleAsync(geste, a.Code, ct) is null ? "LIBRE" : a.Code;
                lignes.Add(a with { Code = code, Quantite = -a.Quantite, Ttc = -a.Ttc, Inpi = -a.Inpi, Bodacc = -a.Bodacc, Autre = -a.Autre, Client = a.Client ?? f.Client });
            }
            // CreerAvoirDuReste (Facture.cs:316-351) : les quantités déjà contre-passées par les avoirs de l'affaire, par code article.
            var deja = await DejaAnnuleAsync(geste, f, reference, ct);
            if (deja.Count > 0)
            {
                var restants = new List<ArticleFacture>();
                foreach (var l in lignes)
                {
                    var aContrePasser = (decimal)Math.Abs(l.Quantite);
                    var dejaCode = deja.GetValueOrDefault(l.Code);
                    var resteLigne = aContrePasser - dejaCode;
                    deja[l.Code] = Math.Max(0m, dejaCode - aContrePasser);
                    if (resteLigne <= 0m) continue;
                    if (resteLigne < aContrePasser && aContrePasser > 0m)
                    {
                        var entier = (int)decimal.Truncate(resteLigne);
                        if (entier <= 0) continue;
                        var ratio = entier / aContrePasser;
                        restants.Add(l with { Quantite = -entier, Ttc = decimal.Round(l.Ttc * ratio, 2), Inpi = decimal.Round(l.Inpi * ratio, 2),
                                              Bodacc = decimal.Round(l.Bodacc * ratio, 2), Autre = decimal.Round(l.Autre * ratio, 2) });
                    }
                    else restants.Add(l);
                }
                lignes = restants;
            }
            // _CreateAndSauveAvoir (Facture.cs:149-158) : chaque article doit exister (LIBRE compris), sinon rien n'est écrit -- RIG v2 rend alors
            // le message générique de l'avoir impossible (AvoirDeLaFacture :3415-3421).
            string? manquant = null;
            foreach (var l in lignes)
                if (await LibelleArticleAsync(geste, l.Code, ct) is null) { manquant = l.Code; break; }
            if (lignes.Count == 0 || manquant is not null)
            {
                erreurs.Add(IssueGeste.Ligne(id, "L'avoir n'a pu etre cree : il ne reste peut-etre plus rien a annuler sur cette facture." +
                                                 (manquant is null ? "" : $" (L'article {manquant} de la facture n'existe plus. Faites un avoir partiel.)")));
                continue;
            }
            // Le libellé facturé, pas celui du catalogue d'aujourd'hui (m_CreerAvoir, FrmGestionGene.frm:3560 ; lot 7 du plan-9ec7f16d).
            for (var i = 0; i < lignes.Count; i++)
                lignes[i] = lignes[i] with { Libelle = lignes[i].Libelle ?? await LibelleArticleAsync(geste, lignes[i].Code, ct), Commentaire = reference };
            aEcrire.Add((id, f, lignes));
        }
        if (aEcrire.Count == 0) return Refus(erreurs, "Aucune facture n'est sélectionnée dans la liste.");
        // Le droit EXPAVOIR (:3326-3333).
        if (!await EditionsEtatsV2.ProcessusAutoriseAsync(geste, "EXPAVOIR", ct))
            return IssueGeste.Refuser("Vous n'avez pas les droits suffisants pour faire un avoir.",
                [.. aEcrire.Select(a => IssueGeste.Ligne(a.Id, "Vous n'avez pas les droits suffisants pour faire un avoir.")), .. erreurs]);
        var traces = new List<TraceGeste>();
        var faits = new List<string>();
        foreach (var (_, f, lignes) in aEcrire)
        {
            var (demande, refus) = await DemandeClotureeV2.EcrireAsync(geste, "AVOIR", Rattachement.PrefixeAvoir + f.Numero, f.Affaire, ct, idArrivee: f.Arrivee, categorieDe: "FACT");
            if (demande is null) return IssueGeste.Refuser(refus ?? "La demande de l'avoir n'a pas pu être écrite.");
            // dmnd.EtatDemande = Validee, DMND_ETAT_PROSS « 1 », DMND_FOCUS, DMND_EDITION (Facture.cs:184-190 ; les 149 avoirs de RIG_DEV).
            await DrapeauxDemandeAsync(geste, demande.Id, ct);
            await EcrireArticlesAsync(geste, lignes, f.Affaire!.Value, demande.Numero, ct);
            var (avoir, refusFacture) = await EcritureFactures.FacturerDemandeAsync(geste, demande.Numero, ct, seulementLaDemande: true);
            if (avoir is null) return IssueGeste.Refuser(refusFacture ?? "L'avoir n'a pas pu être écrit.");
            var avertissement = await AvoirV2.CompleterAsync(geste, f.Numero, avoir.Numero, demande.Id, ct);
            // aff.AFFRE_ID_UTLST_EN_COURS = null ; aff.Sauve (Facture.cs:191-192).
            await geste.EcrireAsync("UPDATE rcs.Affaire SET IdCompteEnCours = NULL WHERE Id = @a", ct, new SqlParameter("@a", f.Affaire));
            traces.Add(EcritureFactures.Trace(avoir));
            faits.Add($"Avoir n° {avoir.Numero} de {CriteresConsultation.Euros(avoir.Ttc)} sur la facture n° {f.Numero} (demande {demande.Numero}, {lignes.Count} article{(lignes.Count > 1 ? "s" : "")})" +
                      (avertissement is null ? "" : $". {avertissement}"));
        }
        return new IssueGeste.Fait(Message(faits, erreurs), [.. traces], [.. aEcrire.Select(a => a.Id)]) { Erreurs = [.. erreurs] };
    }

    /// <summary>Les quantités déjà contre-passées par les avoirs d'une facture, par code article (Facture._QuantitesDejaAnnulees, Facture.cs:298-310 ;
    /// AvoirsExistants :237-283 : les factures de l'affaire rattachées par leur référence client ou le nom de leur demande).</summary>
    private static async Task<Dictionary<string, decimal>> DejaAnnuleAsync(GesteEnCours geste, FactureLue f, string reference, CancellationToken ct)
    {
        var deja = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
        var references = await DemandeClotureeV2.ColonneAsync(geste, "v2.FACTURE", "FACTU_REFERENCES_CLIENT", ct);
        await using var r = await geste.LireAsync($"""
            SELECT ISNULL(au.ARTUT_CODE_ARTICLE, ''), ABS(ISNULL(au.ARTUT_QUANTITE, 0))
            FROM v2.FACTURE AS a INNER JOIN rcs.Demande AS d ON d.NumeroDemande = a.FACTU_NUM_DEMANDE
            INNER JOIN v2.ARTICLE_UTILISE AS au ON au.ARTUT_NUMERO_FACTURE = a.FACTU_NUMERO_FACTURE
            WHERE d.IdAffaire = @affaire AND (LTRIM(RTRIM(ISNULL(d.Nom, ''))) = @ref{(references ? " OR LTRIM(RTRIM(ISNULL(a.FACTU_REFERENCES_CLIENT, ''))) = @ref" : "")})
            """, ct, new SqlParameter("@affaire", f.Affaire), new SqlParameter("@ref", reference));
        while (await r.ReadAsync(ct))
            deja[r.GetString(0).Trim()] = deja.GetValueOrDefault(r.GetString(0).Trim()) + Convert.ToDecimal(r.GetValue(1), CultureInfo.InvariantCulture);
        return deja;
    }

    /// <summary>Une demande d'avoir est éditée, et modifiée à sa création (Facture.cs:184-190).</summary>
    private static Task<int> DrapeauxDemandeAsync(GesteEnCours geste, int idDemande, CancellationToken ct)
        => geste.EcrireAsync("UPDATE rcs.Demande SET EstEditee = 1, ModifieeLe = CreeLe WHERE Id = @d", ct, new SqlParameter("@d", idDemande));

    /// <summary>Les libellés qui rattachent un avoir ou une refacturation à sa facture (Facture.PREFIXE_AVOIR, Facture.cs:203 ; Refacturer :563).</summary>
    private static class Rattachement
    {
        internal const string PrefixeAvoir = "Avoir de la facture N° ", PrefixeRefact = "Refact de la facture N° ";
    }

    // ---- Refacturer (MnuRefact_Click FGG:4796-4865 -> m_CreerRefact :4867-4941 -> l'éditeur de facture en mode Refacturation :
    //      Facture.Refacturer, Facture.cs:548-584). L'éditeur y laisse changer le client et les articles : dans RIG_DEV, 8 des 11 refacturations tirées
    //      au sort (lot 24 du plan-30d57fd7) partent au nom d'un autre client ou sur d'autres articles que l'origine. Une saisie vaut pour UNE facture. ----
    internal static async Task<IssueGeste> RefacturerAsync(GesteEnCours geste, CancellationToken ct)
    {
        var (visees, erreurs) = Trier(geste, Noeud.Facture);
        var aEcrire = new List<(string Id, FactureLue F, List<ArticleFacture> Lignes)>();
        foreach (var (id, numero, _) in visees)
        {
            if (await FactureAsync(geste, numero, ct) is not { Affaire: { } affaire } f)
            { erreurs.Add(IssueGeste.Ligne(id, "Votre demande n'a pu aboutir : une incompatibilité a été détectée dans la base de donnée ")); continue; }
            // Un avoir, et pas de refacturation non supprimée, sur cette facture (:4818-4849).
            bool avoir = false, refact = false;
            await using (var r = await geste.LireAsync("SELECT Nom AS DMND_NOM, Etat AS DMND_ETAT_DEMANDE FROM rcs.Demande WHERE IdAffaire = @a", ct, new SqlParameter("@a", affaire)))
                while (await r.ReadAsync(ct))
                {
                    var nom = r.IsDBNull(0) ? "" : r.GetString(0);
                    if (string.Equals(nom, Rattachement.PrefixeAvoir + numero, StringComparison.OrdinalIgnoreCase)) avoir = true;
                    if (string.Equals(nom, Rattachement.PrefixeRefact + numero, StringComparison.OrdinalIgnoreCase)
                        && !string.Equals(r.IsDBNull(1) ? "" : r.GetString(1), "x", StringComparison.OrdinalIgnoreCase)) refact = true;
                }
            if (!avoir) { erreurs.Add(IssueGeste.Ligne(id, "Vous ne pouvez re-facturer une demande n'ayant pas donnée lieu à un Avoir.")); continue; }
            if (refact) { erreurs.Add(IssueGeste.Ligne(id, "Cette facture a déjà donnée lieu à une re-facturation. Vous ne pouvez la re-facturer une seconde fois.")); continue; }
            // m_CreerRefact : la facture comptabilisée (:4888-4904), pas une facture remontée du VAX (:4925-4931).
            if (f.Comptabilisee is null) { erreurs.Add(IssueGeste.Ligne(id, "Vous ne pouvez re-facturer une facture non comptabilisée !")); continue; }
            if (f.NomDemande == "Remontée LOT2") { erreurs.Add(IssueGeste.Ligne(id, "Vous ne pouvez pas refacturer une facture remontée du VAX.")); continue; }
            // Refacturer : les articles recopiés tels quels ; un article de catalogue disparu passe en LIBRE, son code dans le commentaire.
            var lignes = new List<ArticleFacture>();
            foreach (var a in await ArticlesFactureAsync(geste, numero, ct))
                lignes.Add(await ArticleEnVigueurAsync(geste, a.Code, ct) is not { } tarif
                    ? a with { Code = "LIBRE", Commentaire = a.Commentaire is null ? a.Code : a.Code + " - " + a.Commentaire, Client = a.Client ?? f.Client }
                    : a with { Client = a.Client ?? f.Client, Taux = tarif.Titre ? 0 : a.Taux }); // Un titre n'a pas de taux au tableau (ArticlesDataGridView.cs:601).
            if (lignes.Count == 0) { erreurs.Add(IssueGeste.Ligne(id, $"La facture n° {numero} n'a aucun article à refacturer.")); continue; }
            aEcrire.Add((id, f, lignes));
        }
        if (aEcrire.Count == 0) return Refus(erreurs, "Aucune facture n'est sélectionnée dans la liste.");
        var (autresArticles, autreClient) = (Saisi(geste, ParamArticles), Saisi(geste, ParamClientFacture));
        FacturationV2.Preparation? saisie = null;
        if (autresArticles || autreClient)
        {
            if (aEcrire.Count > 1)
                return IssueGeste.Refuser("Un autre client ou d'autres articles se saisissent pour une seule facture à refacturer : cochez-en une.",
                    [new ChampEnErreur(autreClient ? ParamClientFacture : ParamArticles, "Cochez une seule facture, ou videz ce champ pour les refacturer telles quelles.")]);
            // Sans articles saisis, ceux de l'origine : seul le client saisi compte alors.
            var pour = PourFacturation(geste, aEcrire[0].F.Abrege);
            if (!autresArticles)
                pour = geste.Pour(pour.Demande with { Valeurs = new Dictionary<string, string>(pour.Demande.Valeurs)
                    { [GesteEcran.Cle(FacturationV2.Etape, ParamArticles)] = string.Join("\n", aEcrire[0].Lignes.Select(l => $"{l.Code} x {l.Quantite}")) } });
            var (p, refusSaisie) = await FacturationV2.PreparerAsync(pour, null, "FACT", [], geste.Maintenant, false, ct);
            if (p is null) return VersLaListe(refusSaisie!, erreurs);
            if (p.Client.Id is null)
                return IssueGeste.Refuser("Le client à facturer doit exister dans la base du greffe.", [new ChampEnErreur(ParamClientFacture, "Saisissez l'abrégé d'un client existant."), .. erreurs]);
            if (autresArticles && p.Ignores.Count > 0)
            {
                var motif = $"Absents ou en sommeil dans les tarifs du greffe : {string.Join(", ", p.Ignores)}.";
                return IssueGeste.Refuser(motif, [new ChampEnErreur(ParamArticles, motif)]);
            }
            await ReactiverAsync(geste, p.Client, ct);
            saisie = p;
        }
        var traces = new List<TraceGeste>();
        var faits = new List<string>();
        foreach (var (_, f, lignes) in aEcrire)
        {
            var (demande, refus) = await DemandeClotureeV2.EcrireAsync(geste, "FACT", Rattachement.PrefixeRefact + f.Numero, f.Affaire, ct);
            if (demande is null) return IssueGeste.Refuser(refus ?? "La demande de la refacturation n'a pas pu être écrite.");
            if (autresArticles) await EcrireLignesTarifeesAsync(geste, AuxPrixDeLOrigine(saisie!.Lignes, lignes), f.Affaire!.Value, demande.Numero, saisie.Client.Id!.Value, ct);
            else await EcrireArticlesAsync(geste, saisie is null ? lignes : [.. lignes.Select(l => l with { Client = saisie.Client.Id })], f.Affaire!.Value, demande.Numero, ct);
            var (facture, refusFacture) = await EcritureFactures.FacturerDemandeAsync(geste, demande.Numero, ct, seulementLaDemande: true, marquerFacturee: false);
            if (facture is null) return IssueGeste.Refuser(refusFacture ?? "La refacturation n'a pas pu être écrite.");
            // Refacturer recopie la référence « Refact de la facture N° » et l'adresse de facturation de l'origine (Facture.cs:553-565).
            await RecopierEnTeteAsync(geste, f.Numero, facture.Numero, Rattachement.PrefixeRefact + f.Numero, ct, memeClient: facture.Client == f.Client);
            await DemanderEditionFactureAsync(geste, demande.Id, demande.Numero, facture.Client, !Coche(geste, ParamSansImpression), ct);
            traces.Add(EcritureFactures.Trace(facture));
            faits.Add($"Facture n° {f.Numero} refacturée : facture n° {facture.Numero} de {CriteresConsultation.Euros(facture.Ttc)} (demande {demande.Numero})");
        }
        return new IssueGeste.Fait(Message(faits, erreurs), [.. traces], [.. aEcrire.Select(a => a.Id)]) { Erreurs = [.. erreurs] };
    }

    /// <summary>Un article que l'agent garde de la facture d'origine en garde le prix (le tableau s'ouvre sur ses lignes, Facture.cs:566-584) ; un article ajouté est au tarif du jour -- RIG_DEV,
    /// refacturation de 23-031338 le 16/12/2025 : le 801 gardé à 0,97, les articles ajoutés au tarif de 2021 en vigueur.</summary>
    private static List<FacturationV2.LigneTarifee> AuxPrixDeLOrigine(IReadOnlyList<FacturationV2.LigneTarifee> saisies, IEnumerable<ArticleFacture> origine)
    {
        var gardes = origine.ToList();
        return [.. saisies.Select(l =>
        {
            if ((gardes.Find(a => a.Code == l.Code && a.Quantite == l.Quantite) ?? gardes.Find(a => a.Code == l.Code)) is not { } o) return l;
            gardes.Remove(o);
            return o.PrixUht == l.PrixUht ? l : l with
            {
                PrixUht = o.PrixUht,
                Ttc = decimal.Round(o.PrixUht * l.Quantite * (decimal)(1 + l.Taux / 100), 2, MidpointRounding.ToEven) + l.Bodacc + l.Inpi + l.Autre,
            };
        })];
    }

    /// <summary>L'en-tête que Refacturer recopie de la facture d'origine (Facture.cs:553-565) : la référence, la désignation et l'adresse de
    /// facturation, le tiers payeur -- les colonnes que la base porte. <paramref name="reference"/> null : celle de l'origine, comme l'avoir (AvoirV2.cs).
    /// Un autre client garde les siennes, que sa facture vient de recevoir.</summary>
    internal static async Task RecopierEnTeteAsync(GesteEnCours geste, string origine, string neuve, string? reference, CancellationToken ct, bool memeClient = true)
    {
        var colonnes = await EditionsV2.ColonnesAsync(geste, "v2.FACTURE", ct);
        // La garde d'écriture du socle lit la table visée après UPDATE (EcrivainEcran.cs, ExigerEcritureV2) : pas d'alias, une sous-requête par colonne.
        var recopiees = new[] { "FACTU_DESIGNATION_FACTURATION", "FACTU_LIGNE_ADRESSE_FACTURATION", "FACTU_SUITE_ADRESSE_FACTURATION", "FACTU_CODE_POSTAL_FACTURATION",
                                "FACTU_LOCALITE_POSTALE_FACTURATION", "FACTU_PAYS_FACTURATION", "FACTU_ID_PYEUR", "FACTU_ALATTENTION", "FACTU_ID_ADRBS" }
            .Where(c => memeClient && colonnes.Contains(c)).Select(c => $"{c} = (SELECT o.{c} FROM v2.FACTURE AS o WHERE o.FACTU_NUMERO_FACTURE = @origine)").ToList();
        if (colonnes.Contains("FACTU_REFERENCES_CLIENT"))
            recopiees.Add("FACTU_REFERENCES_CLIENT = " + (reference is null ? "(SELECT o.FACTU_REFERENCES_CLIENT FROM v2.FACTURE AS o WHERE o.FACTU_NUMERO_FACTURE = @origine)" : "@ref"));
        if (recopiees.Count == 0) return;
        await geste.EcrireAsync($"UPDATE v2.FACTURE SET {string.Join(", ", recopiees)} WHERE FACTU_NUMERO_FACTURE = @neuve", ct,
            new SqlParameter("@ref", (object?)reference ?? DBNull.Value), new SqlParameter("@neuve", neuve), new SqlParameter("@origine", origine));
    }

    // ---- Déplacer une demande vers une autre affaire ou une nouvelle (MnudeplaceDmnd_Click / MnudeplaceDmndNew_Click FGG:3791-3797 -> MoveDemande
    //      :3799-3991 ; l'autre affaire : frmFusion.frm Fusionner, Source\VB6\Bin Client\RIG_Client_FactGfx\frmFusion.frm:1180-1316). ----
    internal static async Task<IssueGeste> DeplacerDemandeAsync(GesteEnCours geste, bool nouvelle, CancellationToken ct)
    {
        int? destination = null;
        if (!nouvelle)
        {
            var saisie = Valeur(geste, ParamAffaireDestination);
            if (saisie.Length == 0) return IssueGeste.Refuser(new ChampEnErreur(ParamAffaireDestination, "Choisissez l'affaire de destination (son numéro)."));
            if (CriteresConsultation.Entier(saisie) is not { } numero)
                return IssueGeste.Refuser(new ChampEnErreur(ParamAffaireDestination, $"« {saisie} » n'est pas un numéro d'affaire."));
            await using var r = await geste.LireAsync("SELECT COUNT(*) FROM rcs.Affaire WHERE Id = @a", ct, new SqlParameter("@a", numero));
            if (await r.ReadAsync(ct) && r.GetInt32(0) == 0)
                return IssueGeste.Refuser(new ChampEnErreur(ParamAffaireDestination, $"L'affaire n° {numero} n'existe pas dans la base du greffe."));
            destination = numero;
        }
        var (visees, erreurs) = Trier(geste, Noeud.Demande);
        var droitCompta = await EditionsEtatsV2.ProcessusAutoriseAsync(geste, "EXPCOMPTA", ct);
        var aDeplacer = new List<(string Id, string Numero, int Source)>();
        foreach (var (id, cle, _) in visees)
        {
            string? numero = null;
            int? source = null;
            await using (var r = await geste.LireAsync("SELECT NumeroDemande AS DMND_NUM_DEMANDE, IdAffaire AS DMND_ID_AFFRE FROM rcs.Demande WHERE Id = @d", ct, new SqlParameter("@d", cle)))
                if (await r.ReadAsync(ct)) { numero = r.GetString(0).Trim(); source = r.IsDBNull(1) ? null : r.GetInt32(1); }
            if (numero is null || source is null) { erreurs.Add(IssueGeste.Ligne(id, $"La demande n° {cle} ou son affaire n'existe plus dans la base du greffe : relisez la liste.")); continue; }
            // Une facture groupée (:3829-3848) : ses articles sont facturés par une facture qui en porte d'autres demandes.
            string? groupee = null;
            await using (var r = await geste.LireAsync("""
                SELECT TOP (1) au.ARTUT_NUMERO_FACTURE FROM v2.ARTICLE_UTILISE AS au
                WHERE au.ARTUT_NUM_DEMANDE <> @d AND au.ARTUT_NUMERO_FACTURE = (SELECT TOP (1) ARTUT_NUMERO_FACTURE FROM v2.ARTICLE_UTILISE WHERE ARTUT_NUM_DEMANDE = @d)
                """, ct, new SqlParameter("@d", numero)))
                if (await r.ReadAsync(ct) && !r.IsDBNull(0)) groupee = r.GetString(0);
            if (groupee is not null)
            { erreurs.Add(IssueGeste.Ligne(id, $"La demande que vous essayez de déplacer fait partie d'une facture groupée ({groupee})")); continue; }
            // Une facture comptabilisée (:3852-3864, :3970-3975).
            await using (var r = await geste.LireAsync("SELECT TOP (1) FACTU_DATE_COMPTABILISATION FROM v2.FACTURE WHERE FACTU_NUM_DEMANDE = @d", ct, new SqlParameter("@d", numero)))
                if (await r.ReadAsync(ct) && !r.IsDBNull(0))
                { erreurs.Add(IssueGeste.Ligne(id, "La demande que vous essayez de déplacer est associée à une facture déjà comptabilisée !")); continue; }
            if (destination == source) { erreurs.Add(IssueGeste.Ligne(id, $"La demande {numero} appartient déjà à l'affaire sélectionnée")); continue; }
            // Une affaire liée à l'INPI (IsAffINPI :3993-4006 : un montant INPI) ne se quitte ni ne se rejoint sans le droit EXPCOMPTA (:3898-3909 ;
            // frmFusion :1200-1235).
            if (!droitCompta && (await AffaireInpiAsync(geste, source.Value, ct) || (destination is { } d && await AffaireInpiAsync(geste, d, ct))))
            { erreurs.Add(IssueGeste.Ligne(id, "La demande en cours est liée à l'INPI. Vous n'avez pas les droits nécessaires pour faire ce déplacement.")); continue; }
            aDeplacer.Add((id, numero, source.Value));
        }
        if (aDeplacer.Count == 0) return Refus(erreurs, "Aucune demande n'est sélectionnée dans la liste.");
        var utilisateur = await DemandeClotureeV2.UtilisateurV2Async(geste, ct);
        var traces = new List<TraceGeste>();
        var faits = new List<string>();
        foreach (var (_, numero, source) in aDeplacer)
        {
            var cible = destination ?? 0;
            if (nouvelle)
            {
                // OutilsAffaire.Creer (:3925-3934) : la date, l'utilisateur, le libellé « Nouvelle affaire créée par Expresso ».
                var colonnes = await EditionsV2.ColonnesAsync(geste, "rcs.Affaire", ct);
                var valeurs = new Dictionary<string, object?> { ["CreeLe"] = geste.Maintenant, ["Libelle"] = "Nouvelle affaire créée par Expresso" };
                if (colonnes.Contains("IdCompteCreateur")) valeurs["IdCompteCreateur"] = await DemandesRcs.CompteAsync(geste, ct);
                cible = await geste.InsererAsync("rcs.Affaire", "Id", valeurs, ct);
            }
            else
            {
                // frmFusion Fusionner (:1276-1281) : l'affaire quittée n'avait que cette demande -- ses ventilations suivent la demande.
                int demandes;
                await using (var r = await geste.LireAsync("SELECT COUNT(*) FROM rcs.Demande WHERE IdAffaire = @a", ct, new SqlParameter("@a", source)))
                    demandes = await r.ReadAsync(ct) ? r.GetInt32(0) : 0;
                if (demandes == 1)
                    await geste.EcrireAsync("UPDATE v2.VENTILATION SET VENTI_ID_AFFRE = @n WHERE VENTI_ID_AFFRE = @a", ct, new SqlParameter("@n", cible), new SqlParameter("@a", source));
                await geste.EcrireAsync("UPDATE rcs.Affaire SET IdCompteEnCours = NULL WHERE Id IN (@a, @n)", ct,
                    new SqlParameter("@a", source), new SqlParameter("@n", cible));
            }
            await geste.EcrireAsync("UPDATE v2.ARTICLE_UTILISE SET ARTUT_ID_AFFRE = @n WHERE ARTUT_NUM_DEMANDE = @d", ct, new SqlParameter("@n", cible), new SqlParameter("@d", numero));
            await geste.EcrireAsync("UPDATE rcs.Demande SET IdAffaire = @n WHERE NumeroDemande = @d", ct, new SqlParameter("@n", cible), new SqlParameter("@d", numero));
            traces.Add(new TraceGeste("demande", $"la demande {numero}", numero, "a modifie", new { Affaire = source }, new { Affaire = cible, NouvelleAffaire = nouvelle }));
            faits.Add($"Demande {numero} déplacée de l'affaire {source} vers {(nouvelle ? "la nouvelle affaire" : "l'affaire")} {cible}");
        }
        return new IssueGeste.Fait(Message(faits, erreurs), [.. traces], [.. aDeplacer.Select(a => a.Id)]) { Erreurs = [.. erreurs] };
    }

    private static async Task<bool> AffaireInpiAsync(GesteEnCours geste, int affaire, CancellationToken ct)
    {
        if (!await DemandeClotureeV2.ColonneAsync(geste, "rcs.Affaire", "MontantInpi", ct)) return false;
        await using var r = await geste.LireAsync("SELECT MontantInpi FROM rcs.Affaire WHERE Id = @a", ct, new SqlParameter("@a", affaire));
        return await r.ReadAsync(ct) && !r.IsDBNull(0);
    }

    // ---- Vérifier l'affaire (MnuVerifAffaire_Click FGG:4078-4189). ----
    internal static IssueGeste VerifierAffaire(GesteEnCours geste)
    {
        var (visees, erreurs) = Trier(geste, Noeud.Affaire);
        if (visees.Count == 0) return Refus(erreurs, "Aucune affaire n'est sélectionnée dans la liste.");
        // FGG:4089-4092 : sous certification NF525 (la V3 certifie tous les greffes, SOC-018 CA06), RIG v2 s'arrête avant toute correction.
        return IssueGeste.Refuser("Sous certification NF525, une facture ne peut plus changer de demande. La vérification de l'affaire est annulée.",
            [.. visees.Select(v => IssueGeste.Ligne(v.Id, "Sous certification NF525, une facture ne peut plus changer de demande. La vérification de l'affaire est annulée.")), .. erreurs]);
    }

    // ============================================================ LES MENUS QUI OUVRENT L'ÉDITEUR DE FACTURE DE RIG v2 (PROC_FACTURE_EXE)
    // L'éditeur de RIG v2 (RIG\DLL\Processus\PROC_FACTURE) montre un tableau d'articles que l'agent remplit ; la V3 le reprend par les champs de
    // l'étape « Facturation » du socle (FacturationV2 : « Articles », un code par ligne, « 801 x 2 » ; « Client à facturer » ; « Mode de
    // facturation »), au même libellé dans la liste. Un seul nœud à la fois, comme le menu de RIG v2 : une autre ligne cochée passe en rouge.

    private const string Incompatibilite = "Votre demande n'a pu aboutir : une incompatibilité a été détectée dans la base de donnée ";

    /// <summary>La première ligne visée ; les suivantes en rouge (le menu de RIG v2 s'ouvre sur UN nœud).</summary>
    private static ((string Id, string Cle, Noeud Type)? Visee, List<ChampEnErreur> Erreurs) Une(GesteEnCours geste, params Noeud[] types)
    {
        var (visees, erreurs) = Trier(geste, types);
        if (visees.Count == 0) return (null, erreurs);
        erreurs.AddRange(visees.Skip(1).Select(v => IssueGeste.Ligne(v.Id, $"« {geste.Demande.Nom} » s'ouvre sur une seule ligne, comme le menu de RIG v2 : cochez-en une.")));
        return (visees[0], erreurs);
    }

    /// <summary>La saisie de la liste sous les clés de l'étape « Facturation » que FacturationV2 lit (« Facturation › Articles »...), avec le
    /// client sur lequel l'éditeur de RIG v2 s'ouvre quand l'agent n'en saisit pas (ClientOrigine, PROC_FACTURE.cs:559-576 ; la tarification :
    /// le client de ses articles, CreateFactureFromTarification :614-622).</summary>
    private static GesteEnCours PourFacturation(GesteEnCours geste, string? clientPropose)
    {
        var valeurs = new Dictionary<string, string>(geste.Demande.Valeurs);
        foreach (var champ in new[] { ParamArticles, ParamClientFacture })
            if (geste.Demande.Valeurs.TryGetValue(champ, out var v)) valeurs[GesteEcran.Cle(FacturationV2.Etape, champ)] = v;
        if (Valeur(geste, ParamClientFacture).Length == 0 && clientPropose is { Length: > 0 })
            valeurs[GesteEcran.Cle(FacturationV2.Etape, ParamClientFacture)] = clientPropose;
        return geste.Pour(geste.Demande with { Valeurs = valeurs });
    }

    /// <summary>Un refus du socle de facture, ses champs (« Facturation › Articles ») ramenés à ceux de la liste (« Articles »).</summary>
    private static IssueGeste VersLaListe(IssueGeste refus, List<ChampEnErreur> erreurs)
    {
        if (refus is not IssueGeste.Refus r) return refus;
        var prefixe = GesteEcran.Cle(FacturationV2.Etape, "");
        return r with
        {
            Motif = r.Motif.Replace(prefixe, "", StringComparison.Ordinal),
            Erreurs = [.. r.Erreurs.Select(e => e.Champ.StartsWith(prefixe, StringComparison.Ordinal) ? e with { Champ = e.Champ[prefixe.Length..] } : e), .. erreurs],
        };
    }

    /// <summary>Les articles tarifés par le socle (FacturationV2.PreparerAsync) écrits dans la demande, comme Facture.SaveArticleUtilise
    /// (Facture.cs:858-900 ; FacturationV2.EcrireLignesAsync) : sans numéro de facture ; le titre (TI) n'est lié à rien, tout article qui le suit
    /// lui est lié.</summary>
    private static async Task EcrireLignesTarifeesAsync(GesteEnCours geste, IReadOnlyList<FacturationV2.LigneTarifee> lignes, int affaire,
        string demande, int client, CancellationToken ct)
    {
        var colonnes = await EditionsV2.ColonnesAsync(geste, "v2.ARTICLE_UTILISE", ct);
        var utilisateur = await DemandeClotureeV2.UtilisateurV2Async(geste, ct);
        int? titre = null;
        foreach (var l in lignes)
        {
            var valeurs = new Dictionary<string, object?>
            {
                ["ARTUT_ID_AFFRE"] = affaire, ["ARTUT_NUM_DEMANDE"] = demande, ["ARTUT_CODE_ARTICLE"] = l.Code, ["ARTUT_DATE_CREATION"] = geste.Maintenant,
                ["ARTUT_ID_CLIEN"] = client, ["ARTUT_QUANTITE"] = (short)l.Quantite, ["ARTUT_PRIX_UHT"] = l.PrixUht, ["ARTUT_MONTANT_BODACC"] = l.Bodacc,
                ["ARTUT_MONTANT_INPI"] = l.Inpi, ["ARTUT_MONTANT_AUTRE"] = l.Autre, ["ARTUT_MONTANT_TTC"] = l.Ttc,
            };
            if (colonnes.Contains("ARTUT_TAUX_TVA")) valeurs["ARTUT_TAUX_TVA"] = (float)l.Taux;
            if (colonnes.Contains("ARTUT_LIBELLE")) valeurs["ARTUT_LIBELLE"] = l.Libelle;
            if (colonnes.Contains("ARTUT_COMMENTAIRE") && l.Commentaire is { Length: > 0 } c) valeurs["ARTUT_COMMENTAIRE"] = c;
            if (colonnes.Contains("ARTUT_ID_UTLST")) valeurs["ARTUT_ID_UTLST"] = utilisateur;
            if (colonnes.Contains("ARTUT_ID_TITRE_LIE") && l.Type != "TI" && titre is { } lie) valeurs["ARTUT_ID_TITRE_LIE"] = lie;
            var id = await geste.InsererAsync("v2.ARTICLE_UTILISE", "ARTUT_ID_ARTUT", valeurs, ct);
            if (l.Type == "TI") titre = id;
        }
    }

    /// <summary>Le client remis en activité quand l'agent facture un client en sommeil (Client.Sauve, Client.cs:505-506 ; FacturationV2).</summary>
    private static async Task ReactiverAsync(GesteEnCours geste, FacturationV2.ClientChoisi client, CancellationToken ct)
    {
        if (client.Reactiver && client.Id is { } id)
            await geste.EcrireAsync("UPDATE fac.Client SET Statut = 'A', ModifieLe = @m WHERE Id = @id", ct,
                new SqlParameter("@m", geste.Maintenant), new SqlParameter("@id", id));
    }

    /// <summary>
    /// La demande FACT d'une nouvelle facture dans l'affaire : l'éditeur de RIG v2 la crée sur l'affaire et l'ARRIVÉE de la demande d'origine
    /// (PROC_FACTURE.cs:559-571, DemandeOrigine). Mesuré dans la copie de RIG_DEV du 04/12/2026 (D2632600005 après D2632600004 ; D2632700089 et
    /// D2632700090 dans l'affaire du DCA D2632700087) : code FACT, état V, nommée du NOM du client facturé, la catégorie de FACT (910), l'arrivée de
    /// la demande d'origine, aucune ligne de rapport général -- d'où une écriture ici plutôt que DemandeClotureeV2 (une arrivée neuve et sa ligne).
    /// </summary>
    private static async Task<(int Id, string Numero)?> DemandeDansAffaireAsync(GesteEnCours geste, string nom, int affaire, int? arrivee, CancellationToken ct)
    {
        var (numero, _) = await CreationV2.NumeroAsync(geste, "DMD", geste.Maintenant.Year, ct);
        if (numero is null) return null;
        var valeurs = new Dictionary<string, object?>
        {
            ["NumeroDemande"] = numero, ["Etat"] = "V", ["CodeFonction"] = "FACT", ["CreeLe"] = geste.Maintenant,
            ["ValideeLe"] = geste.Maintenant, ["EstEnCours"] = false, ["NomAgent"] = geste.Agent.AuteurV2, // « POSTE/login » (Demande.cs:608, lot 54)
            ["Nom"] = nom.Length > 255 ? nom[..255] : nom, ["IdAffaire"] = affaire, ["IdArrivee"] = arrivee,
        };
        var id = await DemandesRcs.CreerAsync(geste, valeurs, ct);
        await DemandesRcs.TyperAsync(geste, id, "FACT", ct);
        return (id, numero);
    }

    // ---- Nouvelle facture (MnuNewFact_Click FGG:4767-4793, nœud FACT : « c'est une NOUVELLE FACTURE dans l'affaire avec le client de la facture
    //      sélectionnée » -> m_CreerNewFact, ModGeneral.bas:1479-1511 -> MetierFactory.LancerFactureFromExpresso(…, « NouvelleDansAffaire »),
    //      RigMetierCom\MetierFactory.cs:762-764 : l'éditeur sur une demande neuve de l'affaire, le client de la facture d'origine). ----
    internal static async Task<IssueGeste> NouvelleFactureAsync(GesteEnCours geste, CancellationToken ct)
    {
        var (visee, erreurs) = Une(geste, Noeud.Facture);
        if (visee is not { } v) return Refus(erreurs, "Aucune facture n'est sélectionnée dans la liste.");
        if (await FactureAsync(geste, v.Cle, ct) is not { Affaire: { } affaire } f)
            return IssueGeste.Refuser(Incompatibilite, [IssueGeste.Ligne(v.Id, Incompatibilite), .. erreurs]);
        if (Valeur(geste, ParamArticles).Length == 0)
            return IssueGeste.Refuser("Saisissez les articles de la nouvelle facture.", [new ChampEnErreur(ParamArticles,
                "Les articles de la nouvelle facture : un code article par ligne, suivi s'il le faut de « x » et de la quantité (« 801 x 2 »)."), .. erreurs]);
        var (p, refus) = await FacturationV2.PreparerAsync(PourFacturation(geste, f.Abrege), null, "FACT", [], geste.Maintenant, false, ct,
            tarifDeLAnnee: (saisis, idClient) => MillesimeArticles.ConvertirAsync(geste, saisis, [], idClient, ct));
        if (p is null) return VersLaListe(refus!, erreurs);
        if (p.Client.Id is not { } client)
            return IssueGeste.Refuser("Le client à facturer doit exister dans la base du greffe.", [new ChampEnErreur(ParamClientFacture, "Saisissez l'abrégé d'un client existant."), .. erreurs]);
        if (await DemandeDansAffaireAsync(geste, p.Client.Nom, affaire, f.Arrivee, ct) is not { } demande)
            return IssueGeste.Refuser("La demande de la nouvelle facture n'a pas pu être numérotée : rien n'est enregistré.");
        await ReactiverAsync(geste, p.Client, ct);
        await EcrireLignesTarifeesAsync(geste, p.Lignes, affaire, demande.Numero, client, ct);
        // La facture de SES articles seuls (CreateFactureFromTarification sur la demande neuve, PROC_FACTURE.cs:614-622) : une tarification d'une autre
        // demande de l'affaire n'y entre pas.
        var (facture, refusFacture) = await EcritureFactures.FacturerDemandeAsync(geste, demande.Numero, ct, seulementLaDemande: true, marquerFacturee: false);
        if (facture is null) return IssueGeste.Refuser(refusFacture ?? "La nouvelle facture n'a pas pu être écrite.");
        await DemanderEditionFactureAsync(geste, demande.Id, demande.Numero, client, !Coche(geste, ParamSansImpression), ct);
        return new IssueGeste.Fait($"Nouvelle facture n° {facture.Numero} de {CriteresConsultation.Euros(facture.Ttc)} dans l'affaire {affaire} pour le client " +
                                   $"{p.Client.Abrege} (demande {demande.Numero}, {p.Lignes.Count} article{(p.Lignes.Count > 1 ? "s" : "")}).",
            [EcritureFactures.Trace(facture)], [v.Id]) { Erreurs = [.. erreurs] };
    }

    // ---- La facture d'une affaire NEUVE (PROC_FACTURE ouvert depuis l'accueil : CreateEmptyFacture sur une demande neuve, le client choisi par
    //      « Changer de client », PROC_FACTURE.cs:400-424, :646-668 ; tag 2026.6.6), jouée par l'écran « Factures » (EcritureFactures.JouerAsync).
    //      L'affaire « Affaire créée le jj-MM-aaaa », sans client (Affaire.CreateAffaire, RigMetier\Facture\Affaire.cs:122-134) ; la demande FACT,
    //      état V, au nom du client, son arrivée neuve ; la facture de ses articles ; puis son édition. RIG_DEV : 6705048, 7023207, 6998254. ----
    /// <summary>La facture d'une affaire neuve : le client et les articles saisis sous <see cref="ParamClientFacture"/> et <see cref="ParamArticles"/>.</summary>
    internal static async Task<IssueGeste> FactureNouvelleAffaireAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (Valeur(geste, ParamClientFacture).Length == 0)
            return IssueGeste.Refuser("Choisissez le client à facturer.", [new ChampEnErreur(ParamClientFacture, "Le client à facturer est obligatoire.")]);
        if (Valeur(geste, ParamArticles).Length == 0)
            return IssueGeste.Refuser("Saisissez les articles de la facture.", [new ChampEnErreur(ParamArticles,
                "Un code article par ligne, suivi s'il le faut de « x » et de la quantité (« 801 x 2 »).")]);
        var (p, refus) = await FacturationV2.PreparerAsync(PourFacturation(geste, null), null, "FACT", [], geste.Maintenant, false, ct,
            tarifDeLAnnee: (saisis, idClient) => MillesimeArticles.ConvertirAsync(geste, saisis, [], idClient, ct));
        if (p is null) return VersLaListe(refus!, []);
        if (p.Client.Id is not { } client)
            return IssueGeste.Refuser("Le client à facturer doit exister dans la base du greffe.", [new ChampEnErreur(ParamClientFacture, "Saisissez l'abrégé d'un client existant.")]);
        if (p.Ignores.Count > 0)
        {
            var motif = $"Absents ou en sommeil dans les tarifs du greffe : {string.Join(", ", p.Ignores)}.";
            return IssueGeste.Refuser(motif, [new ChampEnErreur(ParamArticles, motif)]);
        }
        var valeurs = new Dictionary<string, object?>
        {
            ["CreeLe"] = geste.Maintenant, ["Libelle"] = "Affaire créée le " + geste.Maintenant.ToString("dd-MM-yyyy", CultureInfo.InvariantCulture),
        };
        if (await DemandeClotureeV2.ColonneAsync(geste, "rcs.Affaire", "IdCompteCreateur", ct)) valeurs["IdCompteCreateur"] = await DemandesRcs.CompteAsync(geste, ct);
        var affaire = await geste.InsererAsync("rcs.Affaire", "Id", valeurs, ct);
        var (demande, refusDemande) = await DemandeClotureeV2.EcrireAsync(geste, "FACT", await EcritureFactures.DesignationClientAsync(geste, client, ct), affaire, ct);
        if (demande is null) return IssueGeste.Refuser(refusDemande ?? "La demande de la facture n'a pas pu être écrite.");
        await ReactiverAsync(geste, p.Client, ct);
        await EcrireLignesTarifeesAsync(geste, p.Lignes, affaire, demande.Numero, client, ct);
        var (facture, refusFacture) = await EcritureFactures.FacturerDemandeAsync(geste, demande.Numero, ct, seulementLaDemande: true, marquerFacturee: false,
            zones: EcritureFactures.ZonesSaisies(geste));
        if (facture is null) return IssueGeste.Refuser(refusFacture ?? "La facture n'a pas pu être écrite.");
        await DemanderEditionFactureAsync(geste, demande.Id, demande.Numero, client, !Coche(geste, ParamSansImpression), ct);
        return IssueGeste.Ecrit($"Facture n° {facture.Numero} de {CriteresConsultation.Euros(facture.Ttc)} enregistrée pour {p.Client.EnClair}, dans la nouvelle affaire {affaire}.",
            [facture.Numero, affaire.ToString(CultureInfo.InvariantCulture)], EcritureFactures.Trace(facture));
    }

    private static bool Coche(GesteEnCours geste, string libelle) => Valeur(geste, libelle).ToUpperInvariant() is "OUI" or "TRUE" or "1";

    /// <summary>
    /// L'édition « Facture » que PROC_FACTURE dépose avec la facture (DoGenererLesDemandesEditions, PROC_FACTURE.cs:463-516) : le réglage LOT2_FACTURE,
    /// source FACTURE, « Facture à numéroter » -- la facture n'a pas encore son numéro quand RIG v2 l'écrit, et RIG_DEV le garde --, recto verso, adressée
    /// au client et à sa première adresse par défaut, avec son INFO_DESTINATAIRE. Aucune pour un client « compte PC » si le greffe ne l'édite pas
    /// (GRPAR_EDIT_FACT_COMPTE_PC, AffichageTableauEdition :324-336), ni sans le réglage. Le destinataire est « LIBRE » (DemandeEdition.cs:3421 ; toutes
    /// celles de RIG_DEV depuis le 26/12/2025). L'impression est le choix de l'agent au tableau des éditions (RIG_DEV, 2025-2026 : oui 3 neuves sur 4,
    /// 1 refacturation sur 5).
    /// </summary>
    private static async Task DemanderEditionFactureAsync(GesteEnCours geste, int idDemande, string numeroDemande, int client, bool imprimer, CancellationToken ct)
    {
        const string reglage = "LOT2_FACTURE";
        bool comptePc;
        await using (var r = await geste.LireAsync("SELECT EstComptePc FROM fac.ClientNomme WHERE Id = @c", ct, new SqlParameter("@c", client)))
        {
            if (!await r.ReadAsync(ct)) return;
            comptePc = r.GetBoolean(0);
        }
        var designation = await EcritureFactures.DesignationClientAsync(geste, client, ct);
        if (comptePc && !await EcrivainProceduresCollectives.ImprimerAuCompteAsync(geste, ct)) return;
        if (await EditionsV2.ParametreAsync(geste, reglage, ct) is not { } parametre) return;
        int? idAdresse = null;
        await using (var r = await geste.LireAsync("SELECT TOP (1) IdAdresse FROM fac.AdresseDeClient WHERE IdClient = @c ORDER BY ParDefaut DESC, Id", ct, new SqlParameter("@c", client)))
            if (await r.ReadAsync(ct) && !r.IsDBNull(0)) idAdresse = r.GetInt32(0);
        var nom = designation.Length > 75 ? designation[..75] : designation;
        var bloc = idAdresse is { } a ? await EditionsEvenement.BlocAdresseAsync(geste, a, ct) : "";
        int? destinataire = await DemandeClotureeV2.TableAsync(geste, "v2.INFO_DESTINATAIRE", ct)
            ? await EditionsALaDemande.DestinataireAsync(geste, new Dictionary<string, object?>
            {
                ["INFDS_NOM_DESTINATAIRE"] = designation, ["INFDS_BLOC_ADRESSE"] = bloc.Length == 0 ? nom : nom + "|" + bloc,
                ["INFDS_ID_ADRBS"] = idAdresse, ["INFDS_ID_CLIEN"] = client,
            }, ct)
            : null;
        var edition = new EditionsEvenementV2.Edition
        {
            Parametres = (await EditionsEvenementV2.ReglageEditionAsync(geste, reglage, ct))?.Parametres ?? new SortedDictionary<string, string>(StringComparer.Ordinal),
            TypeGeneration = "RIG_LOT_UN", LibelleImpose = "Facture", SansListeDestinataires = true, Impression = imprimer, LibelleSource = "Facturation",
        };
        edition.Colonnes["DMNED_CODE_ENTITE_SOURCE"] = "FACTURE";
        edition.Colonnes["DMNED_VALEUR_ID_SOURCE"] = "Facture à numéroter";
        edition.Colonnes["DMNED_RECTO_VERSO"] = true;
        edition.Colonnes["DMNED_IMPRESSION"] = imprimer;
        edition.Colonnes["DMNED_TYPE_DESTINATAIRE"] = "LIBRE";
        edition.Colonnes["DMNED_DESIGNATION_DESTINATAIRE"] = designation;
        edition.Colonnes["DMNED_BLOC_ADRESSE_DESTINATAIRE"] = bloc;
        edition.Colonnes["DMNED_VALEUR_ID_DESTINATAIRE"] = destinataire?.ToString(CultureInfo.InvariantCulture);
        edition.Colonnes["DMNED_ID_INFDS"] = destinataire;
        edition.Colonnes["DMNED_CODE_CFECP"] = parametre.Cfecp;
        edition.Colonnes["DMNED_GROUPAGE_AUTOMATIQUE"] = true;
        edition.Colonnes["DMNED_PARAMETRE_GENERATION"] = DepotsPcV2.Generation(new Dictionary<string, string>
        {
            ["HAS_OBSERVATION"] = await DepotsPcV2.ObservationAsync(geste, reglage, ct), ["NUM_DEMANDE"] = numeroDemande,
        });
        await EditionsEvenementV2.DeposerAsync(geste, idDemande, edition, ct);
    }

    // ---- Modifier la tarification (MnuModiTarif_Click FGG:4644-4691, nœud TARI -> MetierFactory.LancerFacturation(greffe, demande) : l'éditeur sur
    //      les articles tarifés de la demande, au client de la tarification -- PROC_FACTURE.cs:614-622 ; l'agent les change, puis tarife ou facture
    //      (ULTGroupRadioModeFactu « Facturer » / « Tarifer », OPE_FACTU_GESTCOM.Designer.cs:157)). ----
    internal static async Task<IssueGeste> ModifierTarificationAsync(GesteEnCours geste, CancellationToken ct)
    {
        var (visee, erreurs) = Une(geste, Noeud.Tarification);
        if (visee is not { } v) return Refus(erreurs, "Aucune tarification n'est sélectionnée dans la liste.");
        var demande = v.Cle;
        int? affaire = null;
        await using (var r = await geste.LireAsync("SELECT IdAffaire AS DMND_ID_AFFRE FROM rcs.Demande WHERE NumeroDemande = @d", ct, new SqlParameter("@d", demande)))
            if (await r.ReadAsync(ct) && !r.IsDBNull(0)) affaire = r.GetInt32(0);
        if (affaire is not { } idAffaire) return IssueGeste.Refuser(Incompatibilite, [IssueGeste.Ligne(v.Id, Incompatibilite), .. erreurs]);
        var anciens = new List<(int Id, string Code, int Quantite, int? Client)>();
        var factures = 0;
        await using (var r = await geste.LireAsync("""
            SELECT ARTUT_ID_ARTUT, ISNULL(ARTUT_CODE_ARTICLE, ''), ISNULL(ARTUT_QUANTITE, 0), ARTUT_ID_CLIEN, ARTUT_NUMERO_FACTURE
            FROM v2.ARTICLE_UTILISE WITH (UPDLOCK) WHERE ARTUT_NUM_DEMANDE = @d ORDER BY ARTUT_ID_ARTUT
            """, ct, new SqlParameter("@d", demande)))
            while (await r.ReadAsync(ct))
            {
                if (!r.IsDBNull(4) && r.GetString(4).Trim().Length > 0) { factures++; continue; }
                anciens.Add((r.GetInt32(0), r.GetString(1).Trim(), Convert.ToInt32(r.GetValue(2), CultureInfo.InvariantCulture), r.IsDBNull(3) ? null : r.GetInt32(3)));
            }
        if (anciens.Count == 0)
        {
            var motif = factures > 0 ? "Cette tarification a été facturée : elle ne se modifie plus." : $"La demande {demande} n'a plus d'article tarifé : relisez la liste.";
            return IssueGeste.Refuser(motif, [IssueGeste.Ligne(v.Id, motif), .. erreurs]);
        }
        var mode = Valeur(geste, ParamModeFacturation) is { Length: > 0 } m ? m : FacturationV2.ModeTarifer;
        if (mode is not (FacturationV2.ModeFacturer or FacturationV2.ModeTarifer))
            return IssueGeste.Refuser("Le mode de facturation : « Facturer » ou « Tarifer ».",
                [new ChampEnErreur(ParamModeFacturation, "« Facturer » ou « Tarifer »."), .. erreurs]);
        var portes = string.Join(", ", anciens.Select(a => $"{a.Code} x {a.Quantite}"));
        if (Valeur(geste, ParamArticles).Length == 0)
            return IssueGeste.Refuser("Saisissez les articles de la tarification.", [new ChampEnErreur(ParamArticles,
                $"Les articles de la tarification, un par ligne (« 801 x 2 ») ; elle porte aujourd'hui : {portes}."), .. erreurs]);
        string? abrege = null;
        if (anciens[0].Client is { } idClientTarif && await ClientAsync(geste, null, idClientTarif, ct) is { } c) abrege = c.Abrege;
        var (p, refus) = await FacturationV2.PreparerAsync(PourFacturation(geste, abrege), null, "FACT", [], geste.Maintenant, false, ct,
            tarifDeLAnnee: (saisis, idClient) => MillesimeArticles.ConvertirAsync(geste, saisis, [.. anciens.Select(a => a.Code)], idClient, ct));
        if (p is null) return VersLaListe(refus!, erreurs);
        if (p.Client.Id is not { } client)
            return IssueGeste.Refuser("Le client à facturer doit exister dans la base du greffe.", [new ChampEnErreur(ParamClientFacture, "Saisissez l'abrégé d'un client existant."), .. erreurs]);
        // Les articles tarifés de la demande remplacés par ceux du tableau (les articles facturés n'y sont pas : ils appartiennent à une facture
        // certifiée NF525), puis la facture de la demande quand l'agent facture.
        var charges = await DemandeClotureeV2.TableAsync(geste, "v2.ARTICLE_UTILISE_CHARGE", ct);
        foreach (var a in anciens)
        {
            if (charges) await geste.EcrireAsync("DELETE FROM v2.ARTICLE_UTILISE_CHARGE WHERE ARTUC_ID_ARTUT = @a", ct, new SqlParameter("@a", a.Id));
            await geste.EcrireAsync("DELETE FROM v2.ARTICLE_UTILISE WHERE ARTUT_ID_ARTUT = @a", ct, new SqlParameter("@a", a.Id));
        }
        await ReactiverAsync(geste, p.Client, ct);
        await EcrireLignesTarifeesAsync(geste, p.Lignes, idAffaire, demande, client, ct);
        var nouveaux = string.Join(", ", p.Lignes.Where(l => !l.Composant).Select(l => $"{l.Code} x {l.Quantite}"));
        var traces = new List<TraceGeste>
        {
            new("facture", $"la tarification de la demande {demande}", demande, "a modifie", new { Articles = portes },
                new { Articles = nouveaux, Client = p.Client.Abrege, MontantTtc = p.Ttc }),
        };
        var message = $"Tarification de la demande {demande} modifiée : {nouveaux} ({CriteresConsultation.Euros(p.Ttc)} TTC, client {p.Client.Abrege})";
        if (mode == FacturationV2.ModeFacturer)
        {
            var (facture, refusFacture) = await EcritureFactures.FacturerDemandeAsync(geste, demande, ct, seulementLaDemande: true);
            if (facture is null) return IssueGeste.Refuser(refusFacture ?? "La facture de la tarification n'a pas pu être écrite.");
            traces.Add(EcritureFactures.Trace(facture));
            message += $", facturée : facture n° {facture.Numero} de {CriteresConsultation.Euros(facture.Ttc)}";
        }
        return new IssueGeste.Fait(message + ".", [.. traces], [v.Id]) { Erreurs = [.. erreurs] };
    }

    /// <summary>Les articles de la facture d'origine introuvables ou en sommeil dans les tarifs (AvoirDeLaFacture :3231-3260) ; null s'il n'y en
    /// a aucun.</summary>
    private static async Task<string?> ArticlesInvalidesAsync(GesteEnCours geste, IEnumerable<ArticleFacture> origine, CancellationToken ct)
    {
        var introuvables = new List<string>();
        var enSommeil = new List<string>();
        foreach (var code in origine.Select(a => a.Code))
        {
            await using var r = await geste.LireAsync("SELECT TOP (1) Statut AS ARTCL_STATUT FROM fac.Article WHERE CodeArticle = @c", ct, new SqlParameter("@c", code));
            if (!await r.ReadAsync(ct)) introuvables.Add(code);
            else if (!r.IsDBNull(0) && r.GetString(0).Trim() == "S") enSommeil.Add(code);
        }
        if (introuvables.Count == 0 && enSommeil.Count == 0) return null;
        return string.Join(" ", new[]
        {
            introuvables.Count > 0 ? $"Les articles suivants de la facture d'origine sont introuvables : {string.Join(",", introuvables)}." : "",
            enSommeil.Count > 0 ? $"Les articles suivants de la facture d'origine sont en sommeil : {string.Join(",", enSommeil)}." : "",
        }.Where(t => t.Length > 0));
    }

    // ---- Faire un avoir partiel (MnuAvoirPartiel_Click FGG:3175-3178 -> AvoirDeLaFacture(False) :3186-3457 : les contrôles de l'avoir total -- le
    //      client actif, les articles valides, un reste à annuler, le droit EXPAVOIR -- puis MetierFactory.LancerFacture(…, « Avoir ») : l'éditeur
    //      en mode Avoir, lignes modifiables ; « l'utilisateur retire les lignes qui doivent rester facturées » (FGG:2789-2791). PROC_FACTURE.cs:730-760 :
    //      l'avoir doit être négatif ; au-delà de la facture d'origine, une confirmation). ----
    internal static async Task<IssueGeste> AvoirPartielAsync(GesteEnCours geste, CancellationToken ct)
    {
        var (visee, erreurs) = Une(geste, Noeud.Facture);
        if (visee is not { } v) return Refus(erreurs, "Aucune facture n'est sélectionnée dans la liste.");
        var numero = v.Cle;
        if (await FactureAsync(geste, numero, ct) is not { Affaire: { } affaire } f)
            return IssueGeste.Refuser(Incompatibilite, [IssueGeste.Ligne(v.Id, Incompatibilite), .. erreurs]);
        IssueGeste Ligne(string message) => IssueGeste.Refuser(message, [IssueGeste.Ligne(v.Id, message), .. erreurs]);
        if (await ClientAsync(geste, null, f.Client, ct) is { Statut: not "A" } sommeil)
            return Ligne($"Vous voulez créer un avoir sur une facture dont le client ({sommeil.Abrege}) n'est pas actif).");
        var origine = await ArticlesFactureAsync(geste, numero, ct);
        if (await ArticlesInvalidesAsync(geste, origine, ct) is { } invalides) return Ligne(invalides);
        var reference = Rattachement.PrefixeAvoir + numero;
        var deja = await DejaAnnuleAsync(geste, f, reference, ct);
        var disponibles = origine.GroupBy(a => a.Code, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Sum(a => (decimal)Math.Abs(a.Quantite)) - deja.GetValueOrDefault(g.Key), StringComparer.OrdinalIgnoreCase);
        if (disponibles.Values.All(q => q <= 0m)) return Ligne("Cette facture est deja entierement annulee par un ou plusieurs avoirs.");
        var porte = string.Join(", ", disponibles.Where(d => d.Value > 0m).Select(d => $"{d.Key} x {d.Value:0}"));
        // Le tableau de l'avoir : les articles à annuler et leur quantité (ceux qui restent facturés n'y sont pas).
        var texte = Valeur(geste, ParamArticles);
        if (texte.Length == 0)
            return IssueGeste.Refuser("Saisissez les articles de l'avoir partiel.", [new ChampEnErreur(ParamArticles,
                $"Les articles à annuler, un par ligne (« 801 x 2 ») ; ceux qui restent facturés n'y figurent pas. Reste à annuler sur la facture : {porte}."), .. erreurs]);
        var demandes = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var ligne in texte.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var m = System.Text.RegularExpressions.Regex.Match(ligne, @"^(?<code>[^\s×·]+)(?:(?:\s+[xX]\s+|\s*×\s*)(?<q>\d+))?$");
            if (!m.Success)
                return IssueGeste.Refuser($"La ligne « {ligne} » est illisible.", [new ChampEnErreur(ParamArticles,
                    $"La ligne « {ligne} » est illisible : un code article par ligne, suivi s'il le faut de « x » et de la quantité (« 801 x 2 »)."), .. erreurs]);
            var code = m.Groups["code"].Value;
            var q = m.Groups["q"].Success ? int.Parse(m.Groups["q"].Value, CultureInfo.InvariantCulture) : 1;
            if (!disponibles.TryGetValue(code, out var dispo))
                return IssueGeste.Refuser($"L'article {code} n'est pas sur la facture n° {numero}.",
                    [new ChampEnErreur(ParamArticles, $"L'article {code} n'est pas sur la facture n° {numero} (reste à annuler : {porte})."), .. erreurs]);
            var total = demandes.GetValueOrDefault(code) + q;
            if (q <= 0 || total > dispo)
                return IssueGeste.Refuser($"L'article {code} : {dispo:0} au plus à annuler.", [new ChampEnErreur(ParamArticles,
                    $"L'article {code} : {dispo:0} au plus à annuler sur cette facture (facturé moins ce qu'un avoir a déjà annulé), {total} demandé{(total > 1 ? "s" : "")}."), .. erreurs]);
            demandes[code] = total;
        }
        // CreerAvoir (Facture.cs:354-395) sur les seules lignes retenues : chaque article en négatif, au prorata de la quantité annulée (les charges
        // et le TTC aussi) ; un article de catalogue disparu passe en LIBRE.
        var lignes = new List<ArticleFacture>();
        foreach (var (code, quantite) in demandes)
        {
            var reste = quantite;
            foreach (var a in origine.Where(a => string.Equals(a.Code, code, StringComparison.OrdinalIgnoreCase) && a.Quantite != 0))
            {
                if (reste <= 0) break;
                var prise = Math.Min(reste, Math.Abs(a.Quantite));
                reste -= prise;
                var ratio = (decimal)prise / Math.Abs(a.Quantite);
                var codeAvoir = a.Code != "LIBRE" && await LibelleArticleAsync(geste, a.Code, ct) is null ? "LIBRE" : a.Code;
                lignes.Add(a with
                {
                    Code = codeAvoir, Quantite = -prise, Ttc = -decimal.Round(a.Ttc * ratio, 2), Inpi = -decimal.Round(a.Inpi * ratio, 2),
                    Bodacc = -decimal.Round(a.Bodacc * ratio, 2), Autre = -decimal.Round(a.Autre * ratio, 2), Client = a.Client ?? f.Client,
                    Libelle = a.Libelle ?? await LibelleArticleAsync(geste, codeAvoir, ct), Commentaire = reference,
                });
            }
        }
        if (lignes.Any(l => l.Code == "LIBRE") && await LibelleArticleAsync(geste, "LIBRE", ct) is null)
            return Ligne("L'avoir n'a pu etre cree : un article de la facture n'existe plus dans les tarifs du greffe, ni l'article LIBRE.");
        // Le droit EXPAVOIR (:3326-3333).
        if (!await EditionsEtatsV2.ProcessusAutoriseAsync(geste, "EXPAVOIR", ct)) return Ligne("Vous n'avez pas les droits suffisants pour faire un avoir.");
        var (demande, refus) = await DemandeClotureeV2.EcrireAsync(geste, "AVOIR", reference, affaire, ct, idArrivee: f.Arrivee, categorieDe: "FACT");
        if (demande is null) return IssueGeste.Refuser(refus ?? "La demande de l'avoir n'a pas pu être écrite.");
        await DrapeauxDemandeAsync(geste, demande.Id, ct);
        await EcrireArticlesAsync(geste, lignes, affaire, demande.Numero, ct);
        var (avoir, refusFacture) = await EcritureFactures.FacturerDemandeAsync(geste, demande.Numero, ct, seulementLaDemande: true);
        if (avoir is null) return IssueGeste.Refuser(refusFacture ?? "L'avoir n'a pas pu être écrit.");
        var avertissement = await AvoirV2.CompleterAsync(geste, numero, avoir.Numero, demande.Id, ct);
        await geste.EcrireAsync("UPDATE rcs.Affaire SET IdCompteEnCours = NULL WHERE Id = @a", ct, new SqlParameter("@a", affaire));
        return new IssueGeste.Fait($"Avoir partiel n° {avoir.Numero} de {CriteresConsultation.Euros(avoir.Ttc)} sur la facture n° {numero} (demande {demande.Numero} ; " +
                                   $"{string.Join(", ", demandes.Select(d => $"{d.Key} x {d.Value}"))}).{(avertissement is null ? "" : " " + avertissement)}", [EcritureFactures.Trace(avoir)], [v.Id]) { Erreurs = [.. erreurs] };
    }

    // ---- Consulter la facture (MnuModifFact_Click FGG:4533-4642, nœuds FACT et AVOI ; certifié, le menu devient « Consulter cette facture »,
    //      :2785-2787 -- l'éditeur en lecture seule, PROC_FACTURE.cs:681-690 et :724-726 : rien ne s'enregistre). La V3 rend la facture et ses
    //      articles dans le message ; seul le journal des gestes garde la consultation (« a ouvert »). ----
    internal static async Task<IssueGeste> ConsulterAsync(GesteEnCours geste, CancellationToken ct)
    {
        var (visees, erreurs) = Trier(geste, Noeud.Facture, Noeud.Avoir);
        var traces = new List<TraceGeste>();
        var faits = new List<string>();
        var ids = new List<string>();
        foreach (var (id, numero, type) in visees)
        {
            string? demande = null, abrege = null, commentaire = null;
            DateTime? creee = null, comptabilisee = null;
            decimal ttc = 0m, tva = 0m;
            await using (var r = await geste.LireAsync("""
                SELECT f.FACTU_NUM_DEMANDE, f.FACTU_DATE_CREATION, f.FACTU_DATE_COMPTABILISATION, ISNULL(f.FACTU_MONTANT_TTC, 0), ISNULL(f.FACTU_MONTANT_TVA, 0),
                       f.FACTU_COMMENTAIRE, c.Abrege
                FROM v2.FACTURE AS f LEFT JOIN fac.ClientNomme AS c ON c.Id = f.FACTU_ID_CLIEN WHERE f.FACTU_NUMERO_FACTURE = @n
                """, ct, new SqlParameter("@n", numero)))
                if (await r.ReadAsync(ct))
                {
                    demande = FormeLigne.Texte(r, "FACTU_NUM_DEMANDE");
                    creee = FormeLigne.DateDe(r, "FACTU_DATE_CREATION");
                    comptabilisee = FormeLigne.DateDe(r, "FACTU_DATE_COMPTABILISATION");
                    ttc = r.GetDecimal(3);
                    tva = r.GetDecimal(4);
                    commentaire = FormeLigne.Texte(r, "FACTU_COMMENTAIRE") is { Length: > 0 } t ? t : null;
                    abrege = FormeLigne.Texte(r, "Abrege");
                }
            if (demande is null) { erreurs.Add(IssueGeste.Ligne(id, Incompatibilite)); continue; }
            var articles = await ArticlesFactureAsync(geste, numero, ct);
            var titre = type == Noeud.Avoir ? "Avoir" : "Facture";
            faits.Add($"{titre} n° {numero} du {FormeLigne.Date(creee)} (demande {demande}, client {abrege}) : {CriteresConsultation.Euros(ttc)} TTC dont " +
                      $"{CriteresConsultation.Euros(tva)} de TVA{(comptabilisee is { } le ? $", comptabilisée le {FormeLigne.Date(le)}" : "")}" +
                      $"{(commentaire is null ? "" : $", « {commentaire} »")} -- " +
                      string.Join(" ; ", articles.Select(a => $"{a.Code}{(a.Libelle is { Length: > 0 } l ? " " + l : "")} : {a.Quantite} × " +
                                                              $"{CriteresConsultation.Euros(a.PrixUht)} HT = {CriteresConsultation.Euros(a.Ttc)} TTC")));
            traces.Add(new TraceGeste("facture", $"la facture n°{numero}", numero, "a ouvert", null, null));
            ids.Add(id);
        }
        if (ids.Count == 0) return Refus(erreurs, "Aucune facture n'est sélectionnée dans la liste.");
        return new IssueGeste.Fait(Message(faits, erreurs), [.. traces], [.. ids]) { Erreurs = [.. erreurs] };
    }

    // ---- Visualiser le document (lot 24 du plan-30d57fd7, 31/12/2026 ; MenuFacture.cs, tsi3bVisualiserDocument, et VisualisationFacture.cs du tag
    //      2026.6.6 ; nœuds FACT et AVOI) : la dernière édition de facture de sa demande (Demande.GetEditionFacture, Demande.cs:1681-1697 :
    //      DMNED_CODE_PROCESSUS LIKE '%FACT%') s'ouvre depuis la réponse du geste ; jamais produite, la V3 la fabrique à cette ouverture
    //      (EditionsV2.DocumentAsync). Sans édition, le motif de RIG v2 en rouge. Rien n'est écrit hors du journal des gestes. ÉCART NOMMÉ : une demande
    //      à plusieurs factures ouvre le document de la demande (RIG v2 en extrait la facture cliquée, FusionFacture.GenererPdfFacture). ----
    internal static async Task<IssueGeste> VisualiserDocumentAsync(GesteEnCours geste, CancellationToken ct)
    {
        var (visees, erreurs) = Trier(geste, Noeud.Facture, Noeud.Avoir);
        var traces = new List<TraceGeste>();
        var editions = new List<EditionGeste>();
        var faits = new List<string>();
        var ids = new List<string>();
        foreach (var (id, numero, type) in visees)
        {
            EditionGeste? edition = null;
            await using (var r = await geste.LireAsync("""
                SELECT TOP (1) e.DMNED_ID_DMNED, ISNULL(e.DMNED_DESIGNATION_DESTINATAIRE, '') AS Destinataire, ISNULL(e.DMNED_LOT, '') AS Lot,
                       ISNULL(e.DMNED_PHASE_TRAITEMENT, '') AS Phase
                FROM v2.FACTURE AS f INNER JOIN rcs.Demande AS d ON d.NumeroDemande = f.FACTU_NUM_DEMANDE
                INNER JOIN v2.DEMANDE_EDITION AS e ON e.DMNED_ID_DMND = d.Id
                WHERE f.FACTU_NUMERO_FACTURE = @n AND e.DMNED_CODE_PROCESSUS LIKE '%FACT%' ORDER BY e.DMNED_ID_DMNED DESC
                """, ct, new SqlParameter("@n", numero)))
                if (await r.ReadAsync(ct))
                    edition = new EditionGeste($"{(type == Noeud.Avoir ? "Avoir" : "Facture")} n° {numero}", FormeLigne.Texte(r, "Destinataire").Trim(),
                                               FormeLigne.Texte(r, "Lot").Trim(), EditionsV2.Phase(FormeLigne.Texte(r, "Phase").Trim())) { IdEdition = r.GetInt32(0), Produite = true };
            if (edition is null) { erreurs.Add(IssueGeste.Ligne(id, $"{AucuneEdition} (n° {numero}).")); continue; }
            editions.Add(edition);
            faits.Add($"{edition.Document} : son document s'ouvre par « Visualiser »");
            traces.Add(new TraceGeste("facture", $"la facture n°{numero}", numero, "a ouvert", null, null));
            ids.Add(id);
        }
        if (ids.Count == 0) return Refus(erreurs, "Aucune facture n'est sélectionnée dans la liste.");
        return new IssueGeste.Fait(Message(faits, erreurs), [.. traces], [.. ids]) { Erreurs = [.. erreurs], Editions = [.. editions] };
    }

    // ---- Éditer un duplicata (MnuDuplicata_Click FGG:4028-4062, nœuds FACT et AVOI -> LancerDuplicataFacture, ModGeneral.bas:2264-2330) : la
    //      ligne d'édition FACT_3_IMP de la demande de la facture, créée si elle manque (frmGenererLigneEdition.frm Generer_Ligne_Edition :128-170,
    //      insertion_lgedition, insertion_infodest), sinon mise en « Proximité » ; puis le tableau des éditions de la demande, où l'agent la
    //      réimprime (trtVISU.LancerDuplicataFromAccueil -> GFXTarif.AfficherTableauEdition). ----
    internal static async Task<IssueGeste> DuplicataAsync(GesteEnCours geste, CancellationToken ct)
    {
        var (visees, erreurs) = Trier(geste, Noeud.Facture, Noeud.Avoir);
        var traces = new List<TraceGeste>();
        var faits = new List<string>();
        var ids = new List<string>();
        foreach (var (id, numero, _) in visees)
        {
            int? idDemande = null, idClient = null;
            string demande = "";
            DateTime? creee = null;
            await using (var r = await geste.LireAsync("""
                SELECT d.Id AS DMND_ID_DMND, f.FACTU_NUM_DEMANDE, f.FACTU_ID_CLIEN, f.FACTU_DATE_CREATION
                FROM v2.FACTURE AS f INNER JOIN rcs.Demande AS d ON d.NumeroDemande = f.FACTU_NUM_DEMANDE WHERE f.FACTU_NUMERO_FACTURE = @n
                """, ct, new SqlParameter("@n", numero)))
                if (await r.ReadAsync(ct))
                {
                    idDemande = r.GetInt32(0);
                    demande = FormeLigne.Texte(r, "FACTU_NUM_DEMANDE");
                    idClient = CriteresConsultation.EntierDe(r, "FACTU_ID_CLIEN");
                    creee = FormeLigne.DateDe(r, "FACTU_DATE_CREATION");
                }
            if (idDemande is null || demande.Length == 0) { erreurs.Add(IssueGeste.Ligne(id, Incompatibilite)); continue; }
            int? ligne = null;
            string? destination = null;
            await using (var r = await geste.LireAsync("""
                SELECT TOP (1) LGEDT_ID_LGEDT, LGEDT_DESTINATION_PHYSIQUE FROM v2.LIGNE_EDITION
                WHERE LGEDT_ID_DMND = @d AND LGEDT_CODE_MODELE_DOC = 'FACT_3_IMP' ORDER BY LGEDT_ID_LGEDT
                """, ct, new SqlParameter("@d", idDemande)))
                if (await r.ReadAsync(ct)) { ligne = r.GetInt32(0); destination = r.IsDBNull(1) ? null : r.GetString(1); }
            if (ligne is { } existante)
            {
                // « La ligne existe... On force à Proximité si ce n'est pas le cas » (ModGeneral.bas:2299-2302).
                if (destination != "Proximité")
                {
                    await geste.EcrireAsync("UPDATE v2.LIGNE_EDITION SET LGEDT_DESTINATION_PHYSIQUE = N'Proximité' WHERE LGEDT_ID_LGEDT = @l", ct,
                        new SqlParameter("@l", existante));
                    traces.Add(new TraceGeste("facture", $"la ligne d'édition de la facture n°{numero}", existante.ToString(CultureInfo.InvariantCulture),
                        "a modifie", new { Destination = destination }, new { Destination = "Proximité" }));
                }
                else traces.Add(new TraceGeste("facture", $"le duplicata de la facture n°{numero}", numero, "a ouvert", null, null));
            }
            else
            {
                if (await DestinataireFactureAsync(geste, idClient, creee, ct) is not { } info)
                {
                    erreurs.Add(IssueGeste.Ligne(id, "Erreur à la création de la ligne d'édition : le client de la facture n'a pas d'adresse par défaut."));
                    continue;
                }
                var idLigne = await LigneEditionFactureAsync(geste, idDemande.Value, info, ct);
                traces.Add(new TraceGeste("facture", $"la ligne d'édition de la facture n°{numero}", idLigne.ToString(CultureInfo.InvariantCulture),
                    "a cree", null, new { Demande = demande, Modele = "FACT_3_IMP", Destination = "Proximité", Destinataire = info }));
            }
            faits.Add($"Duplicata de la facture n° {numero} : sa ligne d'édition FACT_3_IMP (demande {demande}) est prête en « Proximité », à réimprimer " +
                      "depuis le tableau des éditions de la demande");
            ids.Add(id);
        }
        if (ids.Count == 0) return Refus(erreurs, "Aucune facture n'est sélectionnée dans la liste.");
        return new IssueGeste.Fait(Message(faits, erreurs), [.. traces], [.. ids]) { Erreurs = [.. erreurs] };
    }

    /// <summary>
    /// insertion_infodest (frmGenererLigneEdition.frm:192-262) : le destinataire de la facture -- le client, son adresse PAR DÉFAUT (sinon rien : la
    /// ligne d'édition n'est pas créée, « Erreur à la création de la ligne d'édition »), le bloc « désignation|adresse » (GenererLigneDesignation :
    /// civilité, nom, prénom), le type d'adresse (« P », ou le type spécial d'une boîte, case ou toque), non structuré, client, transmission IMP.
    /// ÉCART NOMMÉ : RIG v2 écrit la date d'en-tête sans guillemets (Format(FACTU_DATE_CREATION, "DD/MM/YYYY") lu par SQL Server comme une
    /// division entière, soit le 01/01/1900) ; la V3 y écrit la date de la facture.
    /// </summary>
    internal static async Task<int?> DestinataireFactureAsync(GesteEnCours geste, int? idClient, DateTime? dateFacture, CancellationToken ct)
    {
        if (idClient is not { } client) return null;
        string designation, typeAdresse, lignes;
        int? idAdresse;
        await using (var r = await geste.LireAsync("""
            SELECT TOP (1) c.Civilite, c.Nom, c.Prenom, ca.IdAdresse, a.TypeSpecial, a.ValeurSpecial, ca.LigneAdresse, ca.SuiteAdresse, ca.CodePostal,
                   ca.Localite, ca.Pays
            FROM fac.ClientNomme AS c INNER JOIN fac.AdresseDeClient AS ca ON ca.IdClient = c.Id LEFT JOIN rcs.Adresse AS a ON a.Id = ca.IdAdresse
            WHERE c.Id = @c AND ca.ParDefaut = 1 ORDER BY ca.Id
            """, ct, new SqlParameter("@c", client)))
        {
            if (!await r.ReadAsync(ct)) return null;
            string T(string col) => FormeLigne.Texte(r, col).Trim();
            designation = string.Join(" ", new[] { T("Civilite"), T("Nom"), T("Prenom") }.Where(x => x.Length > 0));
            idAdresse = r.IsDBNull(3) ? null : r.GetInt32(3);
            typeAdresse = T("ValeurSpecial").Length > 0 && T("TypeSpecial").Length > 0 ? T("TypeSpecial") : "P";
            // Une adresse que la V3 a recopiée sans adresse de base (CreationPcV2.AjouterAdresseClientAsync) : ses lignes, comme FacturationV2.
            var pays = T("Pays");
            lignes = string.Join("|", new[] { T("LigneAdresse"), T("SuiteAdresse"), $"{T("CodePostal")} {T("Localite")}".Trim(), pays is "" or "FRA" ? "" : pays }
                .Where(l => l.Length > 0));
        }
        if (idAdresse is { } deBase && await EditionsEvenement.BlocAdresseAsync(geste, deBase, ct) is { Length: > 0 } bloc0) lignes = bloc0;
        var bloc = designation + "|" + lignes;
        var presentes = await EditionsV2.ColonnesAsync(geste, "v2.INFO_DESTINATAIRE", ct);
        var valeurs = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
        {
            ["INFDS_TRANSMISSION"] = "IMP", ["INFDS_DATE_EN_TETE"] = (dateFacture ?? geste.Maintenant).Date,
            ["INFDS_NOM_DESTINATAIRE"] = designation.Length > 99 ? designation[..99] : designation, ["INFDS_FORMAT_NON_STRUCTURE"] = true,
            ["INFDS_BLOC_ADRESSE"] = bloc.Length > 799 ? bloc[..799] : bloc, ["INFDS_CLIENT"] = true, ["INFDS_LOT_PRET"] = false,
            ["INFDS_LOT_TRANSMIS"] = false, ["INFDS_ID_CLIEN"] = client, ["INFDS_TYPE_ADRESSE"] = typeAdresse,
        };
        return await geste.InsererAsync("v2.INFO_DESTINATAIRE", "INFDS_ID_INFDS",
            valeurs.Where(x => x.Key == "INFDS_TRANSMISSION" || presentes.Contains(x.Key)).ToDictionary(x => x.Key, x => x.Value), ct);
    }

    /// <summary>insertion_lgedition (frmGenererLigneEdition.frm:171-190), au mot près : FACT_3_IMP, transmission IMP, « Proximité », ordre 1, un
    /// exemplaire, ni différée ni retenue, personnalisation et sceau vides, diagnostic 0, état « 1 », recto verso.</summary>
    /// <paramref name="autres"/> : les colonnes qu'un avoir reprend de la ligne de sa facture (AvoirV2.cs).
    internal static async Task<int> LigneEditionFactureAsync(GesteEnCours geste, int idDemande, int? idDestinataire, CancellationToken ct, IReadOnlyDictionary<string, object?>? autres = null)
    {
        var presentes = await EditionsV2.ColonnesAsync(geste, "v2.LIGNE_EDITION", ct);
        var valeurs = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
        {
            ["LGEDT_ID_DMND"] = idDemande, ["LGEDT_ID_INFDS"] = idDestinataire, ["LGEDT_CODE_MODELE_DOC"] = "FACT_3_IMP", ["LGEDT_TRANSMISSION"] = "IMP",
            ["LGEDT_DESTINATION_PHYSIQUE"] = "Proximité", ["LGEDT_NUM_ORDRE"] = (short)1, ["LGEDT_NOMBRE"] = (short)1, ["LGEDT_DIFFERE"] = false,
            ["LGEDT_RETENTION"] = false, ["LGEDT_PERSONNALISATION"] = "", ["LGEDT_NUM_DIAGNOSTIQUE"] = 0, ["LGEDT_SCEAU"] = "",
            ["LGEDT_NOMBRE_MODIF"] = false, ["LGEDT_WORD_VISIBLE"] = false, ["LGEDT_ETAT"] = "1", ["LGEDT_RECTO_VERSO"] = true,
            // Les colonnes NOT NULL que RIG v2 laisse à leur DEFAULT (LIGNE_EDITION de RIG_DEV, lu le 10/12/2026 sur sa copie : LGEDT_IMPRIMER ((1)),
            // les autres ((0))), que la base V3 ne recopie pas (LignesEditionV2).
            ["LGEDT_TRAITEE"] = false, ["LGEDT_HORS_EDITION_MQT"] = false, ["LGEDT_EN_COURS"] = false, ["LGEDT_A_EDITER"] = false,
            ["LGEDT_A_TRANSMETTRE"] = false, ["LGEDT_FICHIER_SOURCE"] = false, ["LGEDT_CERTIFICAT_ELECTRONIQUE"] = false, ["LGEDT_EST_PDF"] = false,
            ["LGEDT_IMPRIMER"] = true, ["LGEDT_NON_SUPPRESSIBLE"] = false, ["LGEDT_NON_MODIFIABLE"] = false,
        };
        foreach (var (colonne, valeur) in autres ?? new Dictionary<string, object?>()) valeurs[colonne] = valeur;
        string[] essentielles = ["LGEDT_ID_DMND", "LGEDT_CODE_MODELE_DOC", "LGEDT_TRANSMISSION"];
        return await geste.InsererAsync("v2.LIGNE_EDITION", "LGEDT_ID_LGEDT",
            valeurs.Where(x => essentielles.Contains(x.Key) || presentes.Contains(x.Key)).ToDictionary(x => x.Key, x => x.Value), ct);
    }
}
