namespace RigV3Desktop.Pont.EcransGeneres;

// LES ENCAISSEMENTS ET LA BANQUE DE L'EXPRESSO (lot 22 du plan-0b5d53ce, « Expresso 3/6 », 08/12/2026 ; choix de l'utilisateur du 03/12 :
// l'Expresso EN ENTIER). Source faisant foi : le programme VB6 Expresso, D:\RigApplication\Source\VB6\Exe\Rig\RIG_Factu_Expresso (menu :
// frmLeft.frm, Case « GESTCOMM » :548, « ENCREJET » :938, « LIBEREAFFAIRE » :627, « REMBANQ » :740, « REMISBQ »/« BORDEREAU » :746,
// « GESTBANQ » :610, « LCGROUPEES » :759, « JCAISSE » :585, « JVENTE » :910), et le composant d'encaissement qu'il appelle
// (Source\VB6\Bin Ult Cliente\CLI_FACTURATION\FrmSaisieEncmtEvol.frm). Rangés au menu (Pont/MenuAccueil.cs) : opérations « Encaissements »
// et « Banque », domaine comptabilité.
//
// Écrans de ce fichier et leurs fenêtres VB6 :
//   - PROC_GCOM « Gestion commerciale » : FrmGestionGene (les encaissements trouvés et leurs gestes : rejet, annulation, commentaire, reçu ;
//     l'arbre d'une affaire et les menus de ses nœuds -- encaissements, ventilations, factures, avoirs total et partiel, refacturation, nouvelle
//     facture, tarification, duplicata, perte et profit, déplacement de demande, note : GestesGestionCommerciale.cs) ;
//   - PROC_REJET « Chèques rejetés » : frmListeEncmtRejet et frmEncmt_Rejet (ajout, modification, suppression, lettre de rejet) ;
//   - PROC_LIBAFFAIRE « Libérer une affaire » : FrmLibereAffaire ;
//   - PROC_REMBANQ « Remise en banque » : frmRemiseBanq, frmRemiseBordereau et frmReeditRemiseBanque (bordereau définitif, brouillon,
//     réédition et annulation d'un remis) ;
//   - PROC_GESTBANQ « Banques » : frmLstBanq et FrmGestBanq ;
//   - PROC_LCGROUPEES « Lettres-chèques groupées » : frmLCGroupees et frmLettresChequesInit (le numéro de la lettre) ;
//   - PROC_EDCHQEMIS « Chèques émis » : frmListeChequeEmis (remis le 09/12/2026 avec LecteurChequesEmis.cs et EcrivainChequesEmis.cs) ;
//   - PROC_RECHENC « Recherche d'encaissements » : frmEncaissRecherche (export Excel, correction d'anomalie ; remis le 09/12/2026 avec
//     LecteurEncaissements.cs) ; PROC_SUIVIENCAISS « Suivi des encaissements » : frmSuiviEncaiss ; PROC_ENCPERDUS « Chèques émis perdus » :
//     frmEncRemisRates, frmNewEncRates et la question d'après impression frmEncmtRates ;
//   - PROC_LCCLTCPTE « LC des clients en compte » : frmLCCltComptes (et frmLettresChequesInit) ; PROC_NONUTIL « Encaissements non utilisés » :
//     frm_EncmtNonUtilise ; PROC_ETATAFFAIRE « État d'une affaire » : frmEtatAffaire (et le geste « Éditer l'état de l'affaire » de PROC_GCOM,
//     MnuEtatAffaire de FrmGestionGene) ;
//   - PROC_JCAISSE « Journal de caisse » : frmJournalCaisse ; PROC_JVENTE « Journal des ventes » : frmJournalVente.
// Lecteurs et écrivains : Serveur/Socle/EcransGeneres/LecteurEncaissementsExpresso.cs et EcrivainEncaissementsExpresso.cs (gestion
// commerciale, chèques rejetés, affaires ; l'état d'une affaire : LecteurEtatAffaire.cs), LecteurRemisesBanque.cs et EcrivainRemisesBanque.cs (remise, banques, journaux),
// LecteurLettresCheques.cs et EcrivainLettresCheques.cs (lettres-chèques). Les éditions Crystal de RIG v2 sont posées dans la file des
// éditions (EditionsEtatsV2.PoserAsync), comme les autres états de la V3.
//
// Les lignes d'exemple sont ANONYMES (noms fictifs) : la base du greffe les remplace quand le lecteur répond.
public sealed class DomaineExpressoEncaissements : IDomaineEcrans
{
    /// <summary>Les groupes des encaissements : le type de leur mode de paiement (MODE_PAIEMENT.R_MODEPAIEME_TYPE de RIG_DEV : CH, ES, CB,
    /// VI, RBT, REG, DIV).</summary>
    internal static readonly string[] GroupesModes =
        ["Chèques", "Espèces", "Cartes bancaires", "Virements", "Remboursements", "Régularisations", "Autres modes"];

    public IEnumerable<DescripteurEcran> Ecrans() =>
    [
        // ---- Gestion commerciale (FrmGestionGene.frm) : la recherche (cmdRechercher_Click :1080-1240, m_ConstruireRequete2 :1364) et les
        // gestes du menu d'un encaissement (treMaintenance_MouseDown :5546) : « Rejeter » (MnuRejetEncmt_Click :4943-5042), « Annuler »
        // (MnuCancelEncmt_click :5321-5338), « Modifier le commentaire » (MnuModifCommEncmt_Click :4416-4451), « Reçu » (EditerRecu :4325-4408).
        new DescripteurEcran
        {
            Code = "PROC_GCOM", Titre = "Gestion commerciale", Sujet = "encaissements",
            Forme = FormeEcran.File,
            Recherche = "Rechercher un payeur, un numéro de chèque, une banque…",
            Criteres = ["N° d'affaire", "N° de facture", "N° de demande", "N° d'instance", "Payeur", "N° de chèque", "Montant", "Client", "Mode de paiement",
                        "Encaissé du", "Encaissé au"],
            Valider = "Rejeter le chèque",
            // Les menus de l'arbre (treMaintenance_MouseDown :5546-5856 ; GestesGestionCommerciale.cs) : chaque geste ne vise que les lignes où RIG v2
            // offre son menu, une autre ligne cochée est rendue en rouge.
            Gestes = ["Rejeter le chèque", "Annuler l'encaissement", "Ajouter un encaissement", "Modifier l'encaissement", "Modifier les ventilations",
                      "Transférer sur un autre client", "Reprendre un encaissement", "Modifier le commentaire", "Éditer le reçu", "Solder la facture", "Passer en perte", "Passer en profit",
                      "Faire un avoir total", "Faire un avoir partiel", "Refacturer", "Nouvelle facture", "Consulter la facture", "Visualiser le document", "Éditer un duplicata",
                      "Modifier la tarification", "Supprimer la tarification", "Déplacer vers une autre affaire",
                      "Déplacer vers une nouvelle affaire", "Modifier la note interne", "Vérifier l'affaire", "Éditer l'état de l'affaire"],
            // Les saisies des gestes : celles de frmEncmt_Rejet (le motif, le client et son adresse, la case de la lettre), de frmSaisie (le
            // commentaire, la note interne : 199 caractères au plus), de la recherche d'un client (CLI_RECH_CLI : le client de destination d'un
            // transfert) et de FrmSaisieEncmtEvol (le mode, le montant, la date, le payeur, la banque, le numéro de titre, la grille des ventilations).
            Parametres = [Champ.Zone("Motif du rejet"), Champ.Texte("Client du rejet"), Champ.Zone("Adresse du client"),
                          Champ.Case("Éditer la lettre de rejet"), Champ.Texte("Nouveau commentaire"), Champ.Texte("Nouvelle note interne"),
                          Champ.Texte("Client de destination"), Champ.Texte("Mode de paiement"), Champ.Montant("Montant"), Champ.Date("Date d'encaissement"),
                          Champ.Texte("Payeur"), Champ.Texte("Banque"), Champ.Texte("N° de titre"),
                          Champ.ListeEditable("Ventilations", "Affaire", "Client", "Montant"), Champ.Texte("Affaire de destination"), Champ.Texte("Affaire de l'encaissement"),
                          // L'éditeur de facture de RIG v2 (PROC_FACTURE_EXE) : son tableau d'articles, son client, Facturer ou Tarifer
                          // (GestesGestionCommerciale.cs, les champs de l'étape « Facturation » du socle FacturationV2).
                          Champ.Zone("Articles"), Champ.Texte("Client à facturer"), Champ.Liste("Mode de facturation", "Tarifer", "Facturer")],
            // Les questions de RIG v2 avant le geste (FrmSaisieEncmtEvol.frm:859-860 pour le rejet, :838-839 pour l'annulation).
            Confirmations = new Dictionary<string, string>
            {
                ["Rejeter le chèque"] = "Le fait de rejeter {lignes} créera automatiquement un encaissement de signe et de montant opposé. " +
                                        "Confirmez vous le rejet de cet encaissement ?",
                ["Annuler l'encaissement"] = "Le fait d'annuler {lignes} créera automatiquement un encaissement de signe et de montant opposé. " +
                                             "Confirmez vous l'annulation de cet encaissement ?",
                // Les questions de FrmGestionGene.frm : SolderPerteProfit (:5061-5065), MnuSupprTarif_Click (:4710), MnuEncmtChangeClient_click (:5357).
                ["Passer en perte"] = "Confirmez-vous le passage en perte du solde de cette facture ?",
                ["Passer en profit"] = "Confirmez-vous le passage en profit du solde de cette facture ?",
                ["Supprimer la tarification"] = "Confirmez-vous la suppression de cette tarification ?",
                ["Transférer sur un autre client"] = "Vous allez transférer (via 2 régularisations) cet encaissement comptabilisé vers un autre client.",
                // AvoirDeLaFacture (:3335-3338), MoveDemande (:3913-3914) et frmFusion.frm Fusionner (:1240-1241).
                ["Faire un avoir total"] = "Vous avez demandé la création d'un avoir sur la : {lignes}. Validez pour confirmer votre demande d'avoir.",
                ["Faire un avoir partiel"] = "Vous avez demandé la création d'un avoir sur la : {lignes}. Validez pour confirmer votre demande d'avoir.",
                ["Déplacer vers une nouvelle affaire"] = "Cette action va créer une nouvelle affaire et y déplacer la demande sélectionnée. Confirmez-vous votre action ?",
                ["Déplacer vers une autre affaire"] = "Confirmez-vous le déplacement de la demande en cours {lignes} vers l'Affaire {Affaire de destination}",
            },
            Rang = 4,
            // « Non comptabilisé » : un encaissement ni remis ni comptabilisé, une facture non comptabilisée, une affaire, une demande, une
            // tarification à facturer ; « Comptabilisé » : un encaissement, une facture ou un avoir comptabilisé, une tarification déjà facturée.
            Etats = EtatsEcran.Trois("Non comptabilisé", "Remis en banque", "Comptabilisé"),
            // Les gestes visent toute ligne de leur type, quel que soit son état : leurs écrivains refusent en rouge ce que RIG v2 refuse
            // (AllowMiseAJour, FrmSaisieEncmtEvol.frm:3907-3933 : seule l'annulation passe un encaissement comptabilisé ou remis ; le rejet
            // appelle l'annulation, :855 ; le passage en perte vise une facture comptabilisée, AffichageMenuPerteProfit :5858-5923).
            EtatsGestes = new Dictionary<string, string[]>
            {
                ["Rejeter le chèque"] = ["AFaire", "EnCours", "Validee"], ["Annuler l'encaissement"] = ["AFaire", "EnCours", "Validee"],
                ["Ajouter un encaissement"] = ["AFaire", "EnCours", "Validee"], ["Modifier l'encaissement"] = ["AFaire", "EnCours", "Validee"],
                ["Modifier les ventilations"] = ["AFaire", "EnCours", "Validee"], ["Transférer sur un autre client"] = ["AFaire", "EnCours", "Validee"],
                ["Reprendre un encaissement"] = ["AFaire", "EnCours", "Validee"],
                ["Modifier le commentaire"] = ["AFaire", "EnCours", "Validee"], ["Éditer le reçu"] = ["AFaire", "EnCours", "Validee"],
                ["Solder la facture"] = ["AFaire", "EnCours", "Validee"], ["Passer en perte"] = ["AFaire", "EnCours", "Validee"],
                ["Passer en profit"] = ["AFaire", "EnCours", "Validee"], ["Supprimer la tarification"] = ["AFaire", "EnCours", "Validee"],
                ["Modifier la note interne"] = ["AFaire", "EnCours", "Validee"], ["Vérifier l'affaire"] = ["AFaire", "EnCours", "Validee"],
                ["Éditer l'état de l'affaire"] = ["AFaire", "EnCours", "Validee"], ["Faire un avoir total"] = ["AFaire", "EnCours", "Validee"],
                ["Refacturer"] = ["AFaire", "EnCours", "Validee"], ["Déplacer vers une autre affaire"] = ["AFaire", "EnCours", "Validee"],
                ["Déplacer vers une nouvelle affaire"] = ["AFaire", "EnCours", "Validee"], ["Faire un avoir partiel"] = ["AFaire", "EnCours", "Validee"],
                ["Nouvelle facture"] = ["AFaire", "EnCours", "Validee"], ["Consulter la facture"] = ["AFaire", "EnCours", "Validee"],
                ["Visualiser le document"] = ["AFaire", "EnCours", "Validee"],
                ["Éditer un duplicata"] = ["AFaire", "EnCours", "Validee"], ["Modifier la tarification"] = ["AFaire", "EnCours", "Validee"],
            },
            // Les modes de paiement des encaissements, puis les nœuds de l'arbre d'une affaire (ArbreGestionCommerciale.cs).
            Groupes = [.. GroupesModes, "Affaires", "Demandes", "Tarifications", "Factures", "Avoirs", "Ventilations"],
            Sections =
            [
                Marche("Filtres", "Un filtre au moins (FrmGestionGene.frm:1105-1160) : un numéro (affaire, facture, demande, instance -- « J2 » pour le rôle J 2 de l'année --, chèque), un payeur, un " +
                    "montant, un mode, ou une période d'encaissement ; un client se cherche avec une période. Sans filtre : les encaissements du jour.",
                    true, "N° d'affaire", "N° de facture", "Payeur", "Encaissé du", "Encaissé au"),
                Marche("Rejet d'un chèque", "Seul un chèque positif se rejette (« Vous ne pouvez rejeter un encaissement de remboursement ! »). " +
                    "Le motif est obligatoire. Le rejet est enregistré (chèques rejetés), puis l'encaissement est contre-passé : un encaissement " +
                    "opposé de régularisation et une ventilation opposée par ventilation ; la V3 étant certifiée NF525, il n'est jamais supprimé. " +
                    "Il faut le droit de modifier les encaissements, et que les affaires ventilées soient libres. Plusieurs chèques cochés : un rejet " +
                    "par chèque, chacun refusé en rouge s'il ne passe pas.", false,
                    "Motif du rejet", "Client du rejet", "Adresse du client", "Éditer la lettre de rejet"),
                Marche("Annulation", "Un encaissement opposé, de régularisation, daté du jour, et une ventilation opposée par ventilation ; le client " +
                    "d'attente (compte 99999999) passe au client « Client Divers Special ANNULATION ».", false),
                Marche("Commentaire et reçu", "Le commentaire (199 caractères au plus) remplace celui de l'encaissement ; vide, il l'efface. Le reçu " +
                    "de provision est posé dans la file des éditions.", false, "Nouveau commentaire"),
                Marche("État de l'affaire", "L'état de chaque affaire cochée, ou ventilée par les encaissements cochés (factures, avoirs, versements et " +
                    "tarifs non facturés de ses clients, comme l'écran « État d'une affaire ») est posé dans la file des éditions ; une affaire cochée " +
                    "deux fois n'est éditée qu'une fois.", false),
                Marche("Arbre d'une affaire", "Un numéro d'affaire, de facture ou de demande montre l'arbre de l'affaire, comme RIG v2 : l'affaire (solde " +
                    "de ses clients, note interne), ses demandes, leurs factures, avoirs et tarifications, ses encaissements et leurs ventilations. Chaque " +
                    "geste ne vise que les lignes où RIG v2 offre son menu : une autre ligne cochée passe en rouge.", false),
                Marche("Ajouter un encaissement, solder une facture", "Depuis une affaire, une demande, une tarification, une facture, un avoir ou un " +
                    "encaissement : un encaissement ventilé en entier sur l'affaire et le client de la ligne (le client d'attente s'il y en a plusieurs). " +
                    "Le mode (par défaut celui du client), le payeur (obligatoire hors espèces), le montant (« Solder » le calcule : ce qui reste dû " +
                    "par le client sur l'affaire), la date (pas après aujourd'hui, ni avant la dernière TVA validée ou le dernier relevé du client).", false,
                    "Mode de paiement", "Montant", "Date d'encaissement", "Payeur", "Banque", "N° de titre", "Nouveau commentaire"),
                Marche("Modifier un encaissement et ses ventilations", "Un encaissement ni comptabilisé ni remis (sinon : son annulation), aux affaires " +
                    "libres, avec le droit de modifier les encaissements. Certification NF525 : son montant et sa date ne changent pas. La grille " +
                    "remplace ses ventilations (affaire, client abrégé, montant) : aucune nulle, du signe de l'encaissement, leur total égal à son montant.", false,
                    "Mode de paiement", "Payeur", "Banque", "N° de titre", "Nouveau commentaire", Champ.ListeEditable("Ventilations", "Affaire", "Client", "Montant")),
                Marche("Transférer, perte et profit", "Le transfert d'un encaissement comptabilisé, à une seule ventilation, vers le client choisi : deux " +
                    "régularisations du jour. Le passage en perte (en profit) d'une facture comptabilisée, hors client en compte, quand le solde de son " +
                    "client sur l'affaire est débiteur (créditeur) : un encaissement du mode paramétré dans « Facturation Expresso ».", false,
                    "Client de destination"),
                Marche("Reprendre un encaissement", "Sur l'affaire, la demande, la tarification ou la facture à payer : l'encaissement reçu sur une autre " +
                    "affaire y est repris, au client de la ligne. L'affaire d'origine n'a qu'un encaissement, une seule ventilation et rien à facturer. " +
                    "Sans article, l'encaissement entier (deux régularisations du jour s'il est comptabilisé) ; déjà facturée, son seul trop-perçu.", false,
                    "Affaire de l'encaissement"),
                Marche("Avoir et refacturation", "L'avoir total d'une facture (droit d'avoir, client actif, articles ni introuvables ni en sommeil) : " +
                    "une demande « Avoir de la facture N° … » et la facture de ses articles en négatif, moins ce qu'un avoir précédent a déjà annulé ; plus " +
                    "rien à annuler, il est refusé. La refacturation d'une facture comptabilisée qui a son avoir, une fois : ses articles recopiés ; pour une seule facture, « Client à facturer » et « Articles » de l'éditeur de facture ci-dessous les remplacent.", false),
                Marche("Éditeur de facture", "Les menus qui ouvrent l'éditeur de facture de RIG v2, sur une seule ligne. « Nouvelle facture » (une " +
                    "facture) : une demande neuve dans l'affaire, au client de la facture (ou au client saisi), facturée de ses seuls articles. " +
                    "« Modifier la tarification » (une tarification non facturée) : ses articles remplacés par ceux saisis, puis tarifée ou facturée. " +
                    "« Faire un avoir partiel » (une facture) : les articles à annuler et leur quantité, au plus ce qui reste à annuler ; ceux qui restent " +
                    "facturés n'y figurent pas. « Consulter la facture » : la facture et ses articles, rien n'est modifié (certification NF525). « Visualiser le document » : le PDF de la facture ou de l'avoir. " +
                    "« Éditer un duplicata » : la ligne d'édition de la facture, créée si elle manque, prête à réimprimer en « Proximité ».", false,
                    Champ.Zone("Articles"), Champ.Texte("Client à facturer"), Champ.Liste("Mode de facturation", "Tarifer", "Facturer"),
                    Champ.Case("Garder la facture sans l'imprimer")),
                Marche("Déplacer une demande", "Vers une autre affaire (son numéro) ou une nouvelle affaire : la demande et ses articles changent " +
                    "d'affaire ; pas une demande d'une facture comptabilisée ou groupée ; une affaire liée à l'INPI exige le droit de comptabilité.", false,
                    "Affaire de destination"),
                Marche("Tarification, note et vérification", "Une tarification non facturée se supprime (ses articles) ; déjà facturée, non. La note " +
                    "interne de l'affaire (199 caractères) remplace la précédente ; vide, elle l'efface. Sous certification NF525, RIG v2 ne vérifie plus " +
                    "une affaire : le geste le dit.", false, "Nouvelle note interne"),
            ],
            Lignes =
            [
                Ligne("Chèque n° 0045871 · 850,00 €", "encaissé le 05/03/2026 · Alpha Services SARL · affaire 100101 · non remis", "Chèques", "AFaire"),
                Ligne("Chèque n° 0045902 · 1 240,00 €", "encaissé le 09/03/2026 · Gamma Conseil SARL · affaire 100104 · remis n° 14", "Chèques", "EnCours"),
                Ligne("Espèces · 56,00 €", "encaissé le 10/03/2026 · Thêta Import SAS · affaire 100107 · comptabilisé", "Espèces", "Validee"),
                Ligne("Carte bancaire · 211,00 €", "encaissé le 20/03/2026 · Êta Boulangerie SARL · affaire 100109 · non remis", "Cartes bancaires", "AFaire"),
                Ligne("Virement · 99,00 €", "encaissé le 21/03/2026 · Zêta Commerce SAS · affaire 100110 · comptabilisé", "Virements", "Validee"),
                Ligne("Remboursement n° 7806 · -41,50 €", "émis le 02/03/2026 · Epsilon Habitat SARL · affaire 100111 · remis n° 15", "Remboursements", "EnCours"),
            ],
        },

        // ---- Recherche d'encaissements (frmEncaissRecherche.frm, porté par RIG v2 .NET en PROC_RECHENC : la recherche, LecteurEncaissements.cs ;
        // l'export Excel cmdImprimer_Click :13-115 ; la correction d'anomalie lvwEncaissements_DblClick :614-672). Remis le 09/12/2026 (lot 22) : retiré
        // le 03/12 (4beff5fb) avec son lecteur, repris tel quel ; la liste se coche (File) pour ses deux gestes.
        new DescripteurEcran
        {
            Code = "PROC_RECHENC", Titre = "Recherche d'encaissements", Sujet = "encaissements",
            Forme = FormeEcran.File,
            Recherche = "Rechercher un encaissement : titre, payeur, banque, commentaire, client…",
            Criteres = ["Date de début", "Date de fin", "Numéro de titre", "Mode de paiement", "Banque", "Payeur", "Numéro de remise", "Commentaire",
                        "Source", "Identifiant externe", "Utilisateur", "Abrégé client", "Nom du client", "Tiers payeur", "Montant minimum",
                        "Montant maximum", "Affaire"],
            Valider = "Exporter vers Excel",
            Gestes = ["Exporter vers Excel", "Corriger l'anomalie"],
            Rang = 4,
            // États : la mise en rouge d'un encaissement non ventilé (OPE_RESULTAT, proc_rechenc.md:327) -- règle en tête du lecteur.
            Etats = EtatsEcran.Trois("Sans ventilation", "En cours", "Ventilé"),
            EtatsGestes = new Dictionary<string, string[]>
            {
                ["Exporter vers Excel"] = ["AFaire", "EnCours", "Validee"], ["Corriger l'anomalie"] = ["AFaire"],
            },
            Groupes = ["Encaissement ventilé", "Encaissement sans ventilation"],
            Sections =
            [
                // Les sections de la fiche d'un encaissement (LecteurEncaissements.LireFicheAsync) : les colonnes de la grille de RIG v2.
                Marche("Encaissement", "Les encaissements du jour à l'ouverture, une ligne par ventilation ; un filtre pour chercher ailleurs. " +
                    "« Exporter vers Excel » rend au poste le classeur des lignes cochées (les colonnes de RIG v2, l'instance de l'affaire comprise, et une ligne « Total général ») ; « Corriger l'anomalie » : " +
                    "une ventilation à 0 prend le montant de l'encaissement s'il n'en a qu'une, un encaissement sans ventilation ne se supprime " +
                    "pas (certification NF525).", true,
                    "Numéro de titre", "Date d'encaissement", "Montant", "Mode de paiement", "Banque", "Payeur", "Numéro de remise", "Commentaire",
                    "Saisi par", "Date de comptabilisation"),
                Marche("Ventilations", "Ses ventilations : client, tiers payeur, affaire, montant ventilé. Sans ventilation réelle, la V2 l'affiche en rouge.", true,
                    Champ.Tableau("Ventilations")),
            ],
            Lignes =
            [
                Ligne("Encaissement 2026E0101 · Psi Paiement SAS", "Chèque · 1 200,00 € · le 03/03/2026 · ventilé 1 200,00 €", "Encaissement ventilé", "Validee"),
                Ligne("Encaissement 2026E0102 · Chi Pêche SARL", "Virement · 850,00 € · le 04/03/2026 · sans ventilation", "Encaissement sans ventilation", "AFaire"),
                Ligne("Encaissement 2026E0103 · Sigma Transports SARL", "Prélèvement · 2 400,00 € · le 05/03/2026 · ventilé 2 400,00 €", "Encaissement ventilé", "Validee"),
                Ligne("Encaissement 2026E0104 · Tau Commerce SAS", "Carte bancaire · 310,00 € · le 06/03/2026 · sans ventilation", "Encaissement sans ventilation", "AFaire"),
                Ligne("Encaissement 2026E0105 · Upsilon Import SARL", "Chèque · 95,00 € · le 09/03/2026 · ventilé 95,00 €", "Encaissement ventilé", "Validee"),
                Ligne("Encaissement 2026E0106 · Phi Bâtiment SAS", "Virement · 640,00 € · le 10/03/2026 · sans ventilation", "Encaissement sans ventilation", "AFaire"),
                Ligne("Encaissement 2026E0107 · Rho Habitat SAS", "Prélèvement · 1 050,00 € · le 11/03/2026 · ventilé 1 050,00 €", "Encaissement ventilé", "Validee"),
            ],
        },

        // ---- Chèques rejetés (frmListeEncmtRejet.frm : ChargeList :468-526, cmdModifier_Click :343-389, cmdSupprimer_Click :399-431,
        // mnuNouveau_Click :552-584) et la fenêtre de saisie frmEncmt_Rejet.frm (cmdValider_Click :254-360) ; la lettre : EditerLettreRejet
        // (ModGeneral.bas:2350-2373, Expresso_Rejet.rpt).
        new DescripteurEcran
        {
            Code = "PROC_REJET", Titre = "Chèques rejetés", Sujet = "chèques rejetés",
            Forme = FormeEcran.Referentiel,
            Colonnes =
            [
                Champ.Requis("N° de titre"), Champ.Date("Date de l'encaissement").Requis(), Champ.Montant("Montant").Requis(),
                Champ.Zone("Motif du rejet").Requis(), Champ.Texte("Payeur"), Champ.Texte("Banque"), Champ.Texte("Client"), Champ.Zone("Adresse du client"),
            ],
            Recherche = "Rechercher un numéro de titre, un payeur, un motif, un client…",
            Criteres = ["N° de titre", "Payeur", "Motif du rejet", "Client"],
            Valider = "Valider",
            Gestes = ["Éditer la lettre de rejet"],
            Rang = 4,
            Etats = EtatsEcran.Trois("Destinataire à saisir", "Adresse à compléter", "Prêt pour la lettre"),
            Groupes = ["Chèques rejetés"],
            Sections =
            [
                Marche("Chèque", "Ajout : le numéro de titre (des chiffres), la date (pas après aujourd'hui) et le montant sont obligatoires. " +
                    "Ils ne se modifient plus ensuite (zones grisées de frmEncmt_Rejet).", true,
                    "N° de titre", "Date de l'encaissement", "Montant", "Payeur", "Banque"),
                Marche("Rejet", "Le motif est obligatoire (150 caractères au plus). Le client et son adresse (lignes séparées par « | ») vont sur la " +
                    "lettre de rejet, posée dans la file des éditions.", true, "Motif du rejet", "Client", "Adresse du client"),
            ],
            Lignes =
            [
                Ligne("Chèque 0045960", "rejeté le 23/03/2026 · 560,00 € · Thêta Import SAS · provision insuffisante", "Chèques rejetés", "Validee"),
                Ligne("Chèque 0045801", "rejeté le 02/03/2026 · 415,00 € · Epsilon Habitat SARL · opposition", "Chèques rejetés", "Validee"),
                Ligne("Chèque 0045811", "rejeté le 04/03/2026 · 92,00 € · Alpha Services SARL · signature manquante", "Chèques rejetés", "EnCours"),
                Ligne("Chèque 0045820", "rejeté le 06/03/2026 · 1 500,00 € · Bêta Transports · compte clos", "Chèques rejetés", "AFaire"),
                Ligne("Chèque 0045833", "rejeté le 11/03/2026 · 66,00 € · Gamma Conseil SARL · montant illisible", "Chèques rejetés", "Validee"),
                Ligne("Chèque 0045840", "rejeté le 12/03/2026 · 39,00 € · Delta Services · date absente", "Chèques rejetés", "EnCours"),
            ],
        },

        // ---- Libérer une affaire (FrmLibereAffaire.frm : m_RemplirLsv :181-240, cmdValider_Click :149-179).
        new DescripteurEcran
        {
            Code = "PROC_LIBAFFAIRE", Titre = "Libérer une affaire", Sujet = "affaires verrouillées",
            Forme = FormeEcran.File,
            Recherche = "Rechercher une affaire, un utilisateur, une demande…",
            Criteres = ["N° d'affaire", "Utilisateur", "Demande"],
            Valider = "Libérer",
            Gestes = ["Libérer"],
            Rang = 4,
            Etats = EtatsEcran.Trois("Verrouillée", "Verrouillée sans demande", "Libérée"),
            Groupes = ["Avec une demande", "Sans demande"],
            Sections =
            [
                Marche("Affaires verrouillées", "Les affaires qu'un utilisateur tient ouvertes. « Libérer » les rend " +
                    "libres, sans autre contrôle (FrmLibereAffaire.frm:149-179) ; libérée, une affaire sort de la liste.", true, "N° d'affaire", "Utilisateur"),
            ],
            Lignes =
            [
                Ligne("Affaire n° 100101 par M. Jean Alpha", "demandes 26010000101, 26010000102", "Avec une demande", "AFaire"),
                Ligne("Affaire n° 100104 par Mme Anne Bêta", "demande 26010000104", "Avec une demande", "AFaire"),
                Ligne("Affaire n° 100107 par M. Paul Gamma", "aucune demande", "Sans demande", "EnCours"),
                Ligne("Affaire n° 100109 par Mme Lise Delta", "demande 26010000109", "Avec une demande", "AFaire"),
                Ligne("Affaire n° 100110 par M. Marc Epsilon", "aucune demande", "Sans demande", "EnCours"),
                Ligne("Affaire n° 100111 par Mme Rose Zêta", "demandes 26010000111, 26010000112", "Avec une demande", "AFaire"),
            ],
        },

        // ---- Remise en banque (frmRemiseBanq.frm : CmdCharger_Click :532-657, cmdValider_Click :1097-1121 et RemplirCrystal « D » :725-1034,
        // cmdImprimer_Click « B » :663-676) ; même écriture dans frmRemiseBordereau.frm (LancerImpression :386-472, :631) ; réédition et
        // annulation d'un remis : frmReeditRemiseBanque.frm (cmdImprimer_Click :166-209, cmdAnnule_Click :135-160).
        new DescripteurEcran
        {
            Code = "PROC_REMBANQ", Titre = "Remise en banque", Sujet = "encaissements à remettre",
            Forme = FormeEcran.File,
            Recherche = "Rechercher un payeur, un numéro de chèque, une affaire…",
            Criteres = ["Encaissé du", "Encaissé au", "Banque", "Mode de paiement", "Utilisateur", "Déjà remis inclus", "N° de remis"],
            Valider = "Bordereau définitif",
            Gestes = ["Bordereau définitif", "Brouillon", "Rééditer le remis", "Annuler le remis"],
            Confirmations = new Dictionary<string, string>
            {
                // frmRemiseBanq.frm:1110-1112, au mot près (« conrrespondants » compris).
                ["Bordereau définitif"] = "Vous êtes sur le point de valider une remise en banque. Les bordereaux conrrespondants seront créés. Confirmez-vous ?",
                // frmReeditRemiseBanque.frm:24.
                ["Annuler le remis"] = "Confirmez-vous l'annulation du remis de {lignes} ?",
            },
            Rang = 5,
            Etats = EtatsEcran.Trois("À remettre", "Remis", "Remis et comptabilisé"),
            EtatsGestes = new Dictionary<string, string[]>
            {
                // Un encaissement déjà remis se remet de nouveau (un nouveau numéro, frmRemiseBanq.frm:1001-1011), sauf comptabilisé en
                // comptabilité de trésorerie (:996-999) : l'écrivain le refuse en rouge.
                ["Bordereau définitif"] = ["AFaire", "EnCours", "Validee"], ["Brouillon"] = ["AFaire", "EnCours", "Validee"],
                ["Rééditer le remis"] = ["EnCours", "Validee"], ["Annuler le remis"] = ["EnCours"],
            },
            Groupes = ["Chèques", "Espèces", "Cartes bancaires", "Virements", "Remboursements", "Autres modes"],
            Sections =
            [
                Marche("Filtres", "Les encaissements du jour, de tous les utilisateurs, de toutes les banques, hors régularisations (REG) et " +
                    "provisions reprises (PV) ; ceux dont le mode n'a pas de banque sont en fin de liste et le disent. « Déjà remis inclus » (oui) " +
                    "ajoute ceux qui ont un remis, avec le total du remis ; « N° de remis » le trouve quelle que soit la période.", true,
                    "Encaissé du", "Encaissé au", "Banque", "Mode de paiement", "Utilisateur"),
                Marche("Bordereau définitif", "Un numéro de remis par banque et par mode (le suivant du plus grand), coupé tous les " +
                    "EXPRESSO_REMISELIMITE encaissements (1000 par défaut) ; la banque du mode est posée sur l'encaissement. Le bordereau " +
                    "(Expresso_Remise_Banque.rpt) est posé dans la file des éditions. En comptabilité de trésorerie : un seul mois, un seul " +
                    "exercice, et aucun encaissement comptabilisé.", false),
                Marche("Brouillon, réédition, annulation", "Le brouillon édite sans rien écrire. Rééditer pose le duplicata du remis des lignes " +
                    "cochées. Annuler un remis retire son numéro et sa banque de tous ses encaissements ; un remis comptabilisé ne s'annule pas.", false),
            ],
            Lignes =
            [
                Ligne("Chèque n° 0045871 · 480,00 €", "banque LCL · encaissé le 11/03/2026 · Alpha Services · affaire 100101 · à remettre", "Chèques", "AFaire"),
                Ligne("Chèque n° 0045902 · 1 120,00 €", "banque LCL · encaissé le 11/03/2026 · Bêta Conseil · affaire 100104 · remis n° 15", "Chèques", "EnCours"),
                Ligne("Carte bancaire · 215,00 €", "banque LCL · encaissé le 12/03/2026 · Gamma SAS · affaire 100107 · à remettre", "Cartes bancaires", "AFaire"),
                Ligne("Carte bancaire · 89,00 €", "banque LCL · encaissé le 13/03/2026 · Delta SARL · affaire 100109 · à remettre", "Cartes bancaires", "AFaire"),
                Ligne("Espèces · 300,00 €", "banque ESPECE · encaissé le 14/03/2026 · Epsilon · affaire 100110 · remis n° 14 · comptabilisé", "Espèces", "Validee"),
                Ligne("Espèces · 46,50 €", "banque ESPECE · encaissé le 14/03/2026 · Zêta · affaire 100111 · à remettre", "Espèces", "AFaire"),
            ],
        },

        // ---- Banques (frmLstBanq.frm : ChargeList :158-211, cmdSupprimer_Click :221-337 ; FrmGestBanq.frm : cmdValider_Click :416-554).
        new DescripteurEcran
        {
            Code = "PROC_GESTBANQ", Titre = "Banques", Sujet = "banques",
            Forme = FormeEcran.Referentiel,
            Colonnes =
            [
                Champ.Requis("Code"), Champ.Requis("Nom"), Champ.Texte("Compte"), Champ.Texte("Adresse"), Champ.Texte("Complément"),
                Champ.Texte("Code postal"), Champ.Texte("Ville"), Champ.Case("Lettres-chèques"), Champ.Nombre("N° de la prochaine lettre-chèque"),
                Champ.Liste("Modèle de lettre-chèque", "Standard", "Banque Populaire", "Banque Rhône-Alpes", "CDC", "CIC", "Crédit Agricole",
                    "Crédit Mutuel", "HSBC", "La Poste", "SMC", "BNP"),
                Champ.Case("Lettres-chèques des notifications"), Champ.Case("Lettres-chèques des fournisseurs"),
            ],
            Recherche = "Rechercher une banque, un code, un compte…",
            Criteres = ["Code", "Nom", "Compte"],
            Valider = "Valider",
            Rang = 5,
            Etats = EtatsEcran.Trois("Sans compte", "Sans mode de paiement", "Utilisée"),
            Groupes = ["Banques"],
            Sections =
            [
                Marche("Banque", "Le code (unique) et le nom sont obligatoires ; en comptabilité de trésorerie, le compte aussi.", true,
                    "Code", "Nom", "Compte"),
                Marche("Lettres-chèques", "Le compteur (1 s'il est vide) et le modèle des lettres-chèques de remboursement.", false,
                    "Lettres-chèques", "N° de la prochaine lettre-chèque", "Modèle de lettre-chèque"),
                Marche("Suppression", "Refusée tant que la banque sert à un mode de paiement, aux paramètres du greffe ou à un remis.", false),
            ],
            Lignes =
            [
                Ligne("LCL", "LCL · compte 51200000 · lettres-chèques n° 7806514", "Banques", "Validee") with
                    { Valeurs = ["LCL", "LCL", "51200000", "", "", "", "", "oui", "7806514", "Crédit Agricole", "", ""] },
                Ligne("CCP", "LA POSTE · compte 51400000", "Banques", "Validee") with
                    { Valeurs = ["CCP", "LA POSTE", "51400000", "", "", "", "", "oui", "50126", "La Poste", "", ""] },
                Ligne("ESPECE", "ESPECE · compte 53000000", "Banques", "Validee") with
                    { Valeurs = ["ESPECE", "ESPECE", "53000000", "", "", "", "", "", "1", "", "", ""] },
                Ligne("BRA", "BANQUE RHONE ALPES · sans mode de paiement", "Banques", "EnCours") with
                    { Valeurs = ["BRA", "BANQUE RHONE ALPES", "51210000", "", "", "", "", "", "112", "Banque Rhône-Alpes", "", ""] },
                Ligne("CIC", "CIC LYONNAISE DE BANQUE · sans compte", "Banques", "AFaire") with
                    { Valeurs = ["CIC", "CIC LYONNAISE DE BANQUE", "", "", "", "", "", "", "9468842", "CIC", "", ""] },
                Ligne("PERTE", "Passage en perte", "Banques", "Validee") with
                    { Valeurs = ["PERTE", "Passage en perte", "65800000", "", "", "", "", "", "1", "", "", ""] },
            ],
        },

        // ---- Lettres-chèques groupées (frmLCGroupees.frm : CmdCharger_Click :639-704, CalculerAffairesRemb :706-794, TraiterAffaire :796-894,
        // cmdImprimer_Click :1475-1541, EditLettreChq :1170-1461, Solde_Factures :1665-1752, EditListeRemb :1007-1168) et le numéro de la
        // première lettre (frmLettresChequesInit.frm).
        new DescripteurEcran
        {
            Code = "PROC_LCGROUPEES", Titre = "Lettres-chèques groupées", Sujet = "affaires à rembourser",
            Forme = FormeEcran.File,
            Recherche = "Rechercher une affaire, une facture…",
            Criteres = ["Client divers", "Du", "Au", "Rompu", "Services"],
            Valider = "Lettre-chèque",
            Gestes = ["Lettre-chèque", "Virement", "Liste des remboursements"],
            Parametres = [Champ.Texte("Banque de remboursement"), Champ.Nombre("N° de la lettre-chèque")],
            Confirmations = new Dictionary<string, string>
            {
                // frmLCGroupees.frm:575-577 et :872-874.
                ["Lettre-chèque"] = "Vous êtes sur le point de lancer l'impression d'UNE lettre-chèque globale pour {lignes}. Voulez-vous continuer ?",
                ["Virement"] = "Vous êtes sur le point de lancer la génération d'UN virement global pour {lignes}. Voulez-vous continuer ?",
            },
            Rang = 5,
            Etats = EtatsEcran.Trois("À rembourser", "Bénéficiaire à compléter", "Remboursée"),
            Groupes = ["Trop-perçus"],
            Sections =
            [
                Marche("Filtres", "Un client divers (abrégé) est obligatoire. Les affaires terminées dont les encaissements du client dépassent ses " +
                    "factures d'au moins le rompu (EXPRESSO_REMBOURSEMENT, sinon GRPAR_ROMPU), ventilées ou facturées dans la période, des services " +
                    "choisis (ADM, ENDETT, LEGAL, JUDIC, PROCOLL, RCS ; tous par défaut).", true, "Client divers", "Du", "Au", "Rompu"),
                Marche("Lettre-chèque ou virement", "UN encaissement de remboursement pour toutes les affaires cochées (montant négatif, payeur = le " +
                    "greffe, banque de remboursement, mode de la banque, numéro de la lettre-chèque), une ventilation négative par affaire ; le " +
                    "compteur de la banque avance. La lettre-chèque (et son duplicata si le greffe le veut) est posée dans la file des éditions. " +
                    "Le virement n'a ni numéro ni compteur.", false, "Banque de remboursement", "N° de la lettre-chèque"),
                Marche("Liste des remboursements", "La liste des trop-perçus (Expresso_TropPercu.rpt) est posée dans la file des éditions, sans écriture.", false),
            ],
            Lignes =
            [
                Ligne("Affaire 100101", "du 05/03/2026 · encaissé 120,00 € · facturé 98,80 € · à rembourser 21,20 € · M. Jean Alpha", "Trop-perçus", "AFaire"),
                Ligne("Affaire 100104", "du 06/03/2026 · encaissé 75,00 € · facturé 60,00 € · à rembourser 15,00 € · Mme Anne Bêta", "Trop-perçus", "AFaire"),
                Ligne("Affaire 100107", "du 09/03/2026 · encaissé 50,00 € · facturé 0,00 € · à rembourser 50,00 € · sans nom", "Trop-perçus", "EnCours"),
                Ligne("Affaire 100109", "du 10/03/2026 · encaissé 30,00 € · facturé 21,60 € · à rembourser 8,40 € · M. Paul Gamma", "Trop-perçus", "AFaire"),
                Ligne("Affaire 100110", "du 12/03/2026 · encaissé 200,00 € · facturé 190,00 € · à rembourser 10,00 € · Mme Lise Delta", "Trop-perçus", "AFaire"),
                Ligne("Affaire 100111", "du 13/03/2026 · encaissé 42,00 € · facturé 39,00 € · à rembourser 3,00 € · M. Marc Epsilon", "Trop-perçus", "AFaire"),
            ],
        },

        // ---- Lettres-chèques des clients en compte (frmLCCltComptes.frm : LancerRecherche :550-707, m_CalculSoldeCltCompte :1780-1831,
        // AfficheDetails :1833-1922, cmdImprimer_Click :1024-1083, Solde_Factures_Comptes :1230-1305, m_Creation_Demande :1671-1778,
        // EditLettreChq :830-1022, EditListeRemb :713-828). Lot 22, 09/12/2026.
        new DescripteurEcran
        {
            Code = "PROC_LCCLTCPTE", Titre = "LC des clients en compte", Sujet = "comptes à rembourser",
            Forme = FormeEcran.File,
            Recherche = "Rechercher un compte, un ordre…",
            Criteres = ["Du compte", "Au compte", "Montant minimum"],
            Valider = "Récapitulatif",
            Gestes = ["Récapitulatif", "Lettres-chèques", "Virement"],
            Parametres = [Champ.Texte("Banque de remboursement"), Champ.Nombre("N° de la première lettre-chèque"), Champ.Texte("À l'ordre de"),
                          Champ.Zone("Adresse de l'ordre"), Champ.Montant("Montant à rembourser")],
            Confirmations = new Dictionary<string, string>
            {
                // frmLCCltComptes.frm:859-861 et :1056-1058.
                ["Lettres-chèques"] = "Vous êtes sur le point de lancer l'impression des lettres-chèques pour {lignes}. Voulez-vous continuer ?",
                ["Virement"] = "Vous allez générer des écritures de virement pour le remboursement de {lignes}. Voulez-vous continuer ?",
            },
            Rang = 6,
            Etats = EtatsEcran.Trois("À rembourser", "Ordre à compléter", "Remboursé"),
            Groupes = ["Clients en compte", "Comptes PC"],
            Sections =
            [
                Marche("Filtres", "« Charger » : les clients en compte actifs dont le crédit dépasse le débit de plus que le montant minimum " +
                    "(EXPRESSO_REMBOURSEMENT, sinon GRPAR_ROMPU) ; un compte standard part de son dernier solde, un compte PC de toutes ses " +
                    "ventilations et factures. Les comptes se bornent par abrégé, ou par deux numéros de PC. Sans filtre : tous les clients.",
                    true, "Du compte", "Au compte", "Montant minimum"),
                Marche("Lettres-chèques ou virement", "Pour CHAQUE compte coché : une demande « LC Comptes » (affaire, arrivée, demande FACT " +
                    "validée), un encaissement de remboursement (montant négatif, payeur = le greffe, banque de remboursement, numéro de la " +
                    "lettre-chèque) et sa ventilation au client. Les lettres prennent des numéros consécutifs depuis le compteur de la banque, qui " +
                    "avance ; elles (et leur duplicata si le greffe le veut) sont posées dans la file des éditions. Le virement n'a ni numéro ni " +
                    "compteur. L'ordre, son adresse et le montant se corrigent pour un seul compte coché.", false,
                    "Banque de remboursement", "N° de la première lettre-chèque", "À l'ordre de", "Adresse de l'ordre", "Montant à rembourser"),
                Marche("Récapitulatif de la sélection", "La liste des remboursements de clients en compte (Expresso_LCCpteRecap.rpt) est posée dans " +
                    "la file des éditions, sans écriture.", false),
            ],
            Lignes =
            [
                Ligne("Compte C0012", "à l'ordre de M. Jean Alpha · débit 120,00 € · crédit 180,00 € · à rembourser 60,00 €", "Clients en compte", "AFaire"),
                Ligne("Compte C0047", "à l'ordre de SARL BETA · débit 0,00 € · crédit 25,50 € · à rembourser 25,50 €", "Clients en compte", "AFaire"),
                Ligne("Compte C0101", "sans ordre · débit 40,00 € · crédit 52,00 € · à rembourser 12,00 €", "Clients en compte", "EnCours"),
                Ligne("Compte 21PC0034", "à l'ordre de Maître Gamma, mandataire · débit 310,00 € · crédit 395,00 € · à rembourser 85,00 €", "Comptes PC", "AFaire"),
                Ligne("Compte 22PC0102", "à l'ordre de SELARL DELTA · débit 0,00 € · crédit 18,00 € · à rembourser 18,00 €", "Comptes PC", "AFaire"),
                Ligne("Compte C0233", "à l'ordre de Mme Lise Epsilon · débit 75,00 € · crédit 90,00 € · à rembourser 15,00 €", "Clients en compte", "AFaire"),
            ],
        },

        // ---- Chèques émis (frmListeChequeEmis.frm : EditChqEmis :246-480, l'état Expresso_EMIS_TROPPERCU.rpt :448-457). Remis le 09/12/2026 (lot 22) :
        // retiré le 03/12 (4beff5fb) avec son lecteur et son écrivain, qui lisaient déjà la même requête (EmisTropPercus.cs, le portage C# de
        // RIG v2) ; « Voir » pose l'état des remboursements affichés dans la file des éditions (EcrivainChequesEmis.cs).
        new DescripteurEcran
        {
            Code = "PROC_EDCHQEMIS", Titre = "Chèques émis", Sujet = "remboursements émis",
            Forme = FormeEcran.Etat,
            Parametres = [Champ.Periode("Période"), Champ.Case("Trop-perçus"), Champ.Case("Notifications")],
            Colonnes = ["Remboursement", Champ.Montant("Montant")],
            Gestes = ["Voir"],
            Recherche = "Rechercher un remboursement, une période…",
            Criteres = ["Période", "Trop-perçus", "Notifications"],
            Valider = "Voir",
            Rang = 5,
            Etats = EtatsEcran.Trois("À contrôler", "En contrôle", "Contrôlé"),
            Groupes = ["Trop-perçus", "Notifications"],
            Sections =
            [
                Marche("Période et origine", "Du jour au jour par défaut. Trop-perçus et notifications se cochent ensemble ou seuls (frmListeChequeEmis.frm:" +
                    "289-298) : les remboursements (mode de type RBT) encaissés dans la période.", true, "Période", "Trop-perçus", "Notifications"),
                Marche("Voir l'état", "« Chèques émis entre le … et le … » (Expresso_EMIS_TROPPERCU.rpt), posé dans la file des éditions.", true),
            ],
            Lignes =
            [
                Ligne("Remboursement 7806514", "Trop-perçu · 31,00 € · le 05/03/2026 · Alpha Services · 2026 B 00041", "Trop-perçus", "AFaire") with
                    { Valeurs = ["Remboursement 7806514", "-31.00"] },
                Ligne("Remboursement 7806515", "Trop-perçu · 7,72 € · le 06/03/2026 · Bêta Conseil", "Trop-perçus", "AFaire") with
                    { Valeurs = ["Remboursement 7806515", "-7.72"] },
                Ligne("Remboursement 7806516", "Notification · 150,00 € · le 09/03/2026 · Gamma Conseil SARL", "Notifications", "AFaire") with
                    { Valeurs = ["Remboursement 7806516", "-150.00"] },
                Ligne("Remboursement 7806517", "Trop-perçu · 12,40 € · le 10/03/2026 · Delta Services · 2026 B 00052", "Trop-perçus", "AFaire") with
                    { Valeurs = ["Remboursement 7806517", "-12.40"] },
                Ligne("Remboursement 7806518", "Notification · 66,00 € · le 12/03/2026 · Epsilon Habitat SARL", "Notifications", "AFaire") with
                    { Valeurs = ["Remboursement 7806518", "-66.00"] },
                Ligne("Remboursement 7806519", "Trop-perçu · 5,42 € · le 13/03/2026 · Zêta Commerce SAS", "Trop-perçus", "AFaire") with
                    { Valeurs = ["Remboursement 7806519", "-5.42"] },
            ],
        },

        // ---- Chèques émis perdus (frmEncRemisRates.frm : ChargeList :283-396, cmdSupprimer_Click :167-221, cmdImprimer_Click :35-144 ; la saisie
        // frmNewEncRates.frm, cmdValider_Click :91-210 ; la question d'après impression frmEncmtRates.frm, cmdOK_Click :20-110). Lot 22, 09/12/2026.
        new DescripteurEcran
        {
            Code = "PROC_ENCPERDUS", Titre = "Chèques émis perdus", Sujet = "chèques perdus",
            Forme = FormeEcran.Referentiel,
            Colonnes =
            [
                Champ.Requis("N° de titre"), Champ.Date("Date"), Champ.Montant("Montant").Requis(), Champ.Zone("Motif de la perte").Requis(),
                Champ.Requis("Abrégé client"), Champ.Texte("Nom client"), Champ.Requis("N° d'affaire"), Champ.Texte("Banque"),
            ],
            Recherche = "Rechercher un numéro de titre, un motif, un client…",
            Criteres = ["Du", "Au", "N° de titre", "Motif de la perte", "Abrégé client"],
            Valider = "Valider",
            Gestes = ["Imprimer la liste"],
            Rang = 5,
            Etats = EtatsEcran.Trois("Sans client", "Lettre-chèque fournisseur", "Enregistré"),
            Groupes = ["Chèques perdus", "Lettres-chèques fournisseurs"],
            Sections =
            [
                Marche("Chèque", "Le numéro de titre (des chiffres), le montant (positif), l'affaire (qui existe) et le client (son abrégé, ou son " +
                    "nom) sont obligatoires ; la date, aujourd'hui par défaut, pas après aujourd'hui ; la banque, celle des paramètres du greffe par " +
                    "défaut. Ils ne se modifient plus ensuite.", true, "N° de titre", "Date", "Montant", "Abrégé client", "Nom client", "N° d'affaire",
                    "Banque"),
                Marche("Perte", "Le motif est obligatoire (150 caractères au plus) ; seul lui se corrige, sauf pour une lettre-chèque de " +
                    "fournisseur. « Imprimer la liste » pose le document Word des lignes cochées dans la file des éditions.", true, "Motif de la perte"),
            ],
            Lignes =
            [
                Ligne("Chèque n° 7806514 · 38,87 €", "perdu le 05/03/2026 · Problème lors de l'impression (Lettres chèques des trop perçus) · Alpha Services · affaire 100101 · banque LCL",
                    "Chèques perdus", "Validee") with
                    { Valeurs = ["7806514", "2026-03-05", "38.87", "Problème lors de l'impression (Lettres chèques des trop perçus)", "ALPHA", "Alpha Services", "100101", "LCL"] },
                Ligne("Chèque n° 7806520 · 12,40 €", "perdu le 09/03/2026 · Chèque déchiré · Bêta Conseil · affaire 100104 · banque LCL", "Chèques perdus", "Validee") with
                    { Valeurs = ["7806520", "2026-03-09", "12.40", "Chèque déchiré", "BETA", "Bêta Conseil", "100104", "LCL"] },
                Ligne("Chèque n° 7806533 · 150,00 €", "perdu le 12/03/2026 · Problème lors de l'impression (Lettres chèques des notifications) · client introuvable · affaire 100107",
                    "Chèques perdus", "AFaire") with
                    { Valeurs = ["7806533", "2026-03-12", "150.00", "Problème lors de l'impression (Lettres chèques des notifications)", "", "", "100107", "LCL"] },
                Ligne("Chèque n° 0045120 · 420,00 €", "perdu le 13/03/2026 · Problème lors de l'impression (Lettres chèques des fournisseurs) · Gamma Fournitures · fournisseur",
                    "Lettres-chèques fournisseurs", "EnCours") with
                    { Valeurs = ["0045120", "2026-03-13", "420.00", "Problème lors de l'impression (Lettres chèques des fournisseurs)", "", "Gamma Fournitures", "", "LCL"] },
                Ligne("Chèque n° 7806541 · 7,72 €", "perdu le 16/03/2026 · Erreur de montant · Delta Services · affaire 100109 · banque CCP", "Chèques perdus", "Validee") with
                    { Valeurs = ["7806541", "2026-03-16", "7.72", "Erreur de montant", "DELTA", "Delta Services", "100109", "CCP"] },
                Ligne("Chèque n° 7806552 · 66,00 €", "perdu le 20/03/2026 · Chèque non parvenu · Epsilon Habitat · affaire 100110 · banque LCL", "Chèques perdus", "Validee") with
                    { Valeurs = ["7806552", "2026-03-20", "66.00", "Chèque non parvenu", "EPSILON", "Epsilon Habitat", "100110", "LCL"] },
            ],
        },

        // ---- Suivi des encaissements (frmSuiviEncaiss.frm : m_RemplirLsv :106-155, GetSommeEnAttente :178-200, cmdImprimer_Click :11-88). Lot 22,
        // 09/12/2026.
        new DescripteurEcran
        {
            Code = "PROC_SUIVIENCAISS", Titre = "Suivi des encaissements", Sujet = "comptes bancaires",
            Forme = FormeEcran.Etat,
            Parametres = [Champ.Texte("Compte"), Champ.Texte("Libellé")],
            Colonnes = ["Compte", "Libellé", "Modes", Champ.Montant("Solde comptable"), Champ.Montant("Remis à comptabiliser"), Champ.Montant("Non remis"),
                        Champ.Montant("Solde après remise"), Champ.Montant("Solde prévisionnel")],
            Gestes = ["Imprimer"],
            Recherche = "Rechercher un compte, un libellé, un mode…",
            Criteres = ["Compte", "Libellé"],
            Valider = "Imprimer",
            Rang = 5,
            Etats = EtatsEcran.Trois("À remettre", "À comptabiliser", "À jour"),
            Groupes = ["Comptes bancaires", "Comptes privés"],
            Sections =
            [
                Marche("Comptes", "Les comptes bancaires des modes de paiement, sur l'exercice en cours : le solde comptable, les encaissements " +
                    "remis non comptabilisés et ceux non remis ; les comptes privés seulement avec l'habilitation EXPBANKSPE.", true, "Compte", "Libellé"),
                Marche("Imprimer", "« SUIVI DES ENCAISSEMENTS » (Expresso_SuiviEncaiss.rpt) : les encaissements non remis des comptes affichés, " +
                    "posé dans la file des éditions. Il faut un exercice ouvert.", true),
            ],
            Lignes =
            [
                Ligne("Compte 51200000 · LCL", "modes CB, CH · solde 12 400,00 € · remis à comptabiliser 1 120,00 € · non remis 480,00 €", "Comptes bancaires", "AFaire") with
                    { Valeurs = ["51200000", "LCL", "CB, CH", "12400.00", "1120.00", "480.00", "13520.00", "14000.00"] },
                Ligne("Compte 51400000 · LA POSTE", "modes CP · solde 3 210,50 € · remis à comptabiliser 215,00 € · non remis 0,00 €", "Comptes bancaires", "EnCours") with
                    { Valeurs = ["51400000", "LA POSTE", "CP", "3210.50", "215.00", "0.00", "3425.50", "3425.50"] },
                Ligne("Compte 53000000 · CAISSE", "modes ES · solde 300,00 € · remis à comptabiliser 0,00 € · non remis 46,50 €", "Comptes bancaires", "AFaire") with
                    { Valeurs = ["53000000", "CAISSE", "ES", "300.00", "0.00", "46.50", "300.00", "346.50"] },
                Ligne("Compte 51210000 · BANQUE RHONE ALPES", "modes VI · solde 8 950,00 € · remis à comptabiliser 0,00 € · non remis 0,00 €", "Comptes bancaires", "Validee") with
                    { Valeurs = ["51210000", "BANQUE RHONE ALPES", "VI", "8950.00", "0.00", "0.00", "8950.00", "8950.00"] },
                Ligne("Compte 51220000 · CIC", "modes CHQ · solde 1 040,00 € · remis à comptabiliser 89,00 € · non remis 0,00 €", "Comptes bancaires", "EnCours") with
                    { Valeurs = ["51220000", "CIC", "CHQ", "1040.00", "89.00", "0.00", "1129.00", "1129.00"] },
                Ligne("Compte 51290000 · CDC (privé)", "modes RBT · solde 25 000,00 € · remis à comptabiliser 0,00 € · non remis 0,00 €", "Comptes privés", "Validee") with
                    { Valeurs = ["51290000", "CDC", "RBT", "25000.00", "0.00", "0.00", "25000.00", "25000.00"] },
            ],
        },

        // ---- Encaissements non utilisés (frm_EncmtNonUtilise.frm : CalculerAffaires :244-336, TraitNonUtil :338-415, EditListeNonUtil :421-541).
        // Lot 22, 09/12/2026.
        new DescripteurEcran
        {
            Code = "PROC_NONUTIL", Titre = "Encaissements non utilisés", Sujet = "encaissements non utilisés",
            Forme = FormeEcran.Etat,
            Parametres =
            [
                Champ.Periode("Période"), Champ.Case("Sur date d'affaire"), Champ.Montant("Montant des rompus"),
                Champ.Case("Seulement ceux qui ne sont pas à rembourser"), Champ.Case("Affichage détaillé"),
            ],
            Colonnes = ["Affaire", Champ.Date("Ventilé le"), "Client", "Compte", "N° de titre", "Mode", Champ.Montant("Encaissé"), Champ.Montant("Non utilisé"),
                        "À rembourser"],
            Gestes = ["Imprimer"],
            Recherche = "Rechercher un client, un titre, une affaire…",
            Criteres = ["Période", "Sur date d'affaire", "Montant des rompus", "Seulement ceux qui ne sont pas à rembourser", "Affichage détaillé"],
            Valider = "Imprimer",
            ParametresCherchent = true, // l'écrivain relit TOUTES les lignes de ses paramètres : une liste coupée au plafond s'imprime entière
            Rang = 5,
            Etats = EtatsEcran.Trois("À rembourser", "Affaire en cours", "Utilisé"),
            Groupes = ["À rembourser", "Non utilisés"],
            Sections =
            [
                Marche("Filtres", "Du 1er du mois à aujourd'hui par défaut, sur la date d'encaissement (la ventilation) ou sur la date d'affaire (ses " +
                    "factures). Les clients qui ne sont pas en compte, et le client d'attente ; au-dessus du rompu (GRPAR_ROMPU). « Seulement ceux qui ne " +
                    "sont pas à rembourser » écarte les affaires terminées.", true, "Période", "Sur date d'affaire", "Montant des rompus"),
                Marche("Imprimer", "« Encaissements non utilisés » (Expresso_EncmtNonUtil.rpt, ou Expresso_EncmtNonUtilDetail.rpt avec l'affichage détaillé : " +
                    "codes de processus et référence) est posé dans la file des éditions, sans écriture.", true, "Affichage détaillé"),
            ],
            Lignes =
            [
                Ligne("Affaire 100101", "M. Jean Alpha · ventilé le 03/03/2026 · encaissé 120,00 € · non utilisé 21,20 € · titre 0046120 · CH", "À rembourser", "AFaire") with
                    { Valeurs = ["100101", "2026-03-03", "M. Jean Alpha", "411ALPHA", "0046120", "CH", "120.00", "21.20", "X"] },
                Ligne("Affaire 100104", "Mme Anne Bêta · ventilé le 05/03/2026 · encaissé 75,00 € · non utilisé 75,00 € · ES", "Non utilisés", "EnCours") with
                    { Valeurs = ["100104", "2026-03-05", "Mme Anne Bêta", "411BETA", "", "ES", "75.00", "75.00", ""] },
                Ligne("Affaire 100107", "CLIENT ATTENTE (Payeur : SCP Gamma) · ventilé le 06/03/2026 · encaissé 50,00 € · non utilisé 50,00 € · titre 0046124 · CH",
                    "Non utilisés", "EnCours") with
                    { Valeurs = ["100107", "2026-03-06", "CLIENT ATTENTE (Payeur : SCP Gamma)", "99999999", "0046124", "CH", "50.00", "50.00", ""] },
                Ligne("Affaire 100109", "M. Paul Delta · ventilé le 09/03/2026 · encaissé 30,00 € · non utilisé 8,40 € · CB", "À rembourser", "AFaire") with
                    { Valeurs = ["100109", "2026-03-09", "M. Paul Delta", "411DELTA", "", "CB", "30.00", "8.40", "X"] },
                Ligne("Affaire 100110", "Mme Lise Epsilon · ventilé le 12/03/2026 · encaissé 200,00 € · non utilisé 10,00 € · titre 0046131 · CH", "Non utilisés", "EnCours") with
                    { Valeurs = ["100110", "2026-03-12", "Mme Lise Epsilon", "411EPSI", "0046131", "CH", "200.00", "10.00", ""] },
                Ligne("Affaire 100111", "M. Marc Zêta · ventilé le 13/03/2026 · encaissé 42,00 € · non utilisé 3,00 € · VI", "À rembourser", "AFaire") with
                    { Valeurs = ["100111", "2026-03-13", "M. Marc Zêta", "411ZETA", "", "VI", "42.00", "3.00", "X"] },
            ],
        },

        // ---- État d'une affaire (frmEtatAffaire.frm : txtID_Validate :232-317, ClientAffaire :319-374, cmdImprimer_Click :180-205 ; l'état :
        // CLI_EDIT_CRYSTAL.cls, LancerEtatAffaireMulti :213-668). Lot 22, 09/12/2026. Ouvert aussi depuis la gestion commerciale (« Éditer l'état
        // de l'affaire »).
        new DescripteurEcran
        {
            Code = "PROC_ETATAFFAIRE", Titre = "État d'une affaire", Sujet = "lignes de l'affaire",
            Forme = FormeEcran.Etat,
            Parametres = [Champ.Texte("N° d'affaire, de facture ou de demande"), Champ.Texte("Nom abrégé du client")],
            Colonnes = [Champ.Date("Date"), "Numéro", "Type", "Référence", "Commentaire", "Mode de paiement", Champ.Montant("Montant"), "Client"],
            Gestes = ["Imprimer"],
            Recherche = "Rechercher un numéro, une référence, un client…",
            Criteres = ["N° d'affaire, de facture ou de demande", "Nom abrégé du client"],
            Valider = "Imprimer",
            ParametresCherchent = true, // l'écrivain relit TOUTES les lignes de ses paramètres : une liste coupée au plafond s'imprime entière
            Rang = 5,
            Etats = EtatsEcran.Trois("Tarif non facturé", "Versement", "Facturé"),
            Groupes = ["Factures", "Avoirs", "Versements", "Tarifs non facturés"],
            Sections =
            [
                Marche("Affaire", "Un numéro de demande (D…), de facture (avec un tiret, complété comme dans RIG v2) ou d'affaire. Les clients : ceux " +
                    "des articles de l'affaire, puis ceux de ses versements ; un nom abrégé n'en garde qu'un, vide : tous (la case « Tous » de RIG v2).",
                    true, "N° d'affaire, de facture ou de demande", "Nom abrégé du client"),
                Marche("Imprimer", "« Etat de l'affaire n° … » (Expresso_Etat_Affaire.rpt pour un client, Expresso_Etat_AffaireMulti.rpt pour " +
                    "plusieurs) est posé dans la file des éditions, sans écriture.", true),
            ],
            Lignes =
            [
                Ligne("Facture 26-000412", "le 03/03/2026 · 120,00 € · ALPHA · réf. dossier 1 · Dépôt d'acte", "Factures", "Validee") with
                    { Valeurs = ["2026-03-03", "26-000412", "Facture", "réf. dossier 1", "Dépôt d'acte", "", "120.00", "ALPHA"] },
                Ligne("Avoir 26-000415", "le 05/03/2026 · -20,00 € · ALPHA", "Avoirs", "Validee") with
                    { Valeurs = ["2026-03-05", "26-000415", "Avoir", "", "", "", "-20.00", "ALPHA"] },
                Ligne("Versement Chèque n° 0046120", "le 02/03/2026 · 120,00 € · ALPHA · SCP Alpha", "Versements", "EnCours") with
                    { Valeurs = ["2026-03-02", "0046120", "Versement", "SCP Alpha", "", "Chèque", "120.00", "ALPHA"] },
                Ligne("Versement Espèces", "le 04/03/2026 · 15,00 € · BETA · Bêta Conseil", "Versements", "EnCours") with
                    { Valeurs = ["2026-03-04", "NO", "Versement", "Bêta Conseil", "", "Espèces", "15.00", "BETA"] },
                Ligne("Demande D2634300031 tarifée", "le 09/03/2026 · 39,00 € · BETA", "Tarifs non facturés", "AFaire") with
                    { Valeurs = ["2026-03-09", "D2634300031", "Tarif", "", "", "", "39.00", "BETA"] },
                Ligne("Demande D2634300032 tarifée", "le 10/03/2026 · 7,10 € · ALPHA", "Tarifs non facturés", "AFaire") with
                    { Valeurs = ["2026-03-10", "D2634300032", "Tarif", "", "", "", "7.10", "ALPHA"] },
            ],
        },

        // ---- Journal de caisse (frmJournalCaisse.frm : m_PreparerRecordset :390-449, m_LancerCrystal :346-387, cmdImprimer_Click :336-344).
        new DescripteurEcran
        {
            Code = "PROC_JCAISSE", Titre = "Journal de caisse", Sujet = "encaissements",
            Forme = FormeEcran.Etat,
            Parametres =
            [
                Champ.Periode("Période"), Champ.Texte("Utilisateur"), Champ.Case("Régularisations"), Champ.Case("Remboursements"),
                Champ.Case("Espèces seulement"), Champ.Liste("Tri", "Par utilisateur", "Par mode de paiement", "Par montant", "Par date"),
            ],
            Colonnes = [Champ.Date("Date"), "Payeur", Champ.Montant("Montant"), "Banque", "N° de titre", "Mode", "Affaires", "Utilisateur"],
            Gestes = ["Imprimer"],
            Recherche = "Rechercher un payeur, un numéro de titre, une banque…",
            Criteres = ["Période", "Utilisateur", "Régularisations", "Remboursements", "Espèces seulement", "Tri"],
            Valider = "Imprimer",
            ParametresCherchent = true, // l'écrivain relit TOUTES les lignes de ses paramètres : une liste coupée au plafond s'imprime entière
            Rang = 5,
            Etats = EtatsEcran.Trois("Non remis", "Remis en banque", "Comptabilisé"),
            Groupes = GroupesModes,
            Sections =
            [
                Marche("Filtres", "Du jour au jour par défaut, l'utilisateur ou « Tous ». Sans case cochée : ni régularisations ni remboursements ; " +
                    "« Espèces seulement » ne vaut que sans régularisation, trié par utilisateur ou par mode.", true,
                    "Période", "Utilisateur", "Régularisations", "Remboursements", "Espèces seulement"),
                Marche("Tri et impression", "Par utilisateur (Expresso_JCaisse.rpt), par mode (Expresso_JCaisseMode.rpt), par montant ou par date " +
                    "(Expresso_JCaisseParMontant.rpt). Le journal est posé dans la file des éditions.", true, "Tri"),
            ],
            Lignes =
            [
                Ligne("Encaissement 0312-01", "Espèces · 180,00 € · utilisateur A", "Espèces", "Validee") with
                    { Valeurs = ["2026-03-12", "Alpha Services", "180.00", "", "", "ES", "100101", "UTIL.A"] },
                Ligne("Encaissement 0312-02", "Espèces · 42,50 € · utilisateur B", "Espèces", "AFaire") with
                    { Valeurs = ["2026-03-12", "Bêta Conseil", "42.50", "", "", "ES", "100104", "UTIL.B"] },
                Ligne("Encaissement 0312-03", "Chèque n° 0046120 · 950,00 €", "Chèques", "EnCours") with
                    { Valeurs = ["2026-03-12", "Gamma SAS", "950.00", "LCL", "0046120", "CH", "100107", "UTIL.A"] },
                Ligne("Encaissement 0312-04", "Carte bancaire · 320,00 €", "Cartes bancaires", "Validee") with
                    { Valeurs = ["2026-03-12", "Delta SARL", "320.00", "", "", "CB", "100109", "UTIL.B"] },
                Ligne("Encaissement 0313-01", "Virement · 2 410,00 €", "Virements", "AFaire") with
                    { Valeurs = ["2026-03-13", "Epsilon", "2410.00", "", "", "VI", "100110", "UTIL.A"] },
                Ligne("Encaissement 0313-02", "Chèque n° 0046124 · 128,00 €", "Chèques", "EnCours") with
                    { Valeurs = ["2026-03-13", "Zêta", "128.00", "LCL", "0046124", "CH", "100111", "UTIL.B"] },
            ],
        },

        // ---- Journal des ventes (frmJournalVente.frm : m_PreparerRecordset :711-1064, cmdImprimer_Click :519-638).
        new DescripteurEcran
        {
            Code = "PROC_JVENTE", Titre = "Journal des ventes", Sujet = "articles vendus",
            Forme = FormeEcran.Etat,
            Parametres =
            [
                Champ.Periode("Période"), Champ.Texte("Utilisateur"), Champ.Texte("Client (abrégé)"),
                Champ.Liste("Clients", "Standard", "PC", "WEB", "Hors PC"), Champ.Case("Exclure les clients internes"),
                Champ.Case("Articles tarifés inclus"), Champ.Case("Articles WEB seulement"),
                Champ.Liste("Taux de TVA", "Tous", "0%", "8,5%", "18,6%", "19,6%", "20%", "20,6%"),
                Champ.Liste("Édition", "Détaillée", "Résumée", "Par facture", "Analytique", "Titre seulement", "Résumé par titre"), Champ.Liste("Tri", "Par date", "Par article"),
            ],
            Colonnes = [Champ.Date("Date"), "Facture", "Code article", "Libellé", "Client", Champ.Nombre("Quantité"), Champ.Montant("Montant HT"),
                        Champ.Montant("Montant TTC")],
            Gestes = ["Imprimer"],
            Recherche = "Rechercher un article, une facture, un client…",
            Criteres = ["Période", "Utilisateur", "Client (abrégé)", "Clients", "Exclure les clients internes", "Articles tarifés inclus",
                        "Articles WEB seulement", "Taux de TVA", "Édition", "Tri"],
            Valider = "Imprimer",
            ParametresCherchent = true, // l'écrivain relit TOUTES les lignes de ses paramètres : une liste coupée au plafond s'imprime entière
            Rang = 5,
            Etats = EtatsEcran.Trois("Tarifé non facturé", "Facturé", "Facture comptabilisée"),
            Groupes = ["Articles facturés", "Articles tarifés"],
            Sections =
            [
                Marche("Filtres", "Les articles facturés dans la période (date de la facture), et ceux seulement tarifés (date de l'article) si la " +
                    "case est cochée ; clients standard par défaut (ni PC, ni WEB : « Standard » ne filtre pas, comme RIG v2), sauf un client choisi.",
                    true, "Période", "Utilisateur", "Client (abrégé)", "Clients"),
                Marche("Édition", "Détaillée (Expresso_JVente.rpt, ou Expresso_JVentePC.rpt pour les comptes PC), résumée, par facture, " +
                    "analytique, titre seulement ou résumé par titre (un titre porte la somme des articles qui lui sont liés, ces articles ne " +
                    "s'affichent plus) ; triée par date ou par article. Le journal est posé dans la file des éditions.", true, "Édition", "Tri"),
            ],
            Lignes =
            [
                Ligne("KBIS · Extrait Kbis", "facture 26-000412 · le 03/03/2026 · Client A · 2 × 2,96 € HT", "Articles facturés", "EnCours") with
                    { Valeurs = ["2026-03-03", "26-000412", "KBIS", "Extrait Kbis", "Client A", "2", "5.92", "7.10"] },
                Ligne("DEPACT · Dépôt d'acte", "facture 26-000413 · le 04/03/2026 · Client B · 1 × 32,50 € HT", "Articles facturés", "Validee") with
                    { Valeurs = ["2026-03-04", "26-000413", "DEPACT", "Dépôt d'acte", "Client B", "1", "32.50", "39.00"] },
                Ligne("WEB · Commande en ligne", "facture 26-000415 · le 09/03/2026 · Client C · 1 × 10,00 € HT", "Articles facturés", "EnCours") with
                    { Valeurs = ["2026-03-09", "26-000415", "WEB", "Commande en ligne", "Client C", "1", "10.00", "12.00"] },
                Ligne("IMMAT · Immatriculation", "facture 26-000418 · le 12/03/2026 · Client D · 1 × 25,10 € HT", "Articles facturés", "EnCours") with
                    { Valeurs = ["2026-03-12", "26-000418", "IMMAT", "Immatriculation", "Client D", "1", "25.10", "30.12"] },
                Ligne("COPIE · Copie d'acte", "tarifé le 16/03/2026 · Client A · 3 × 7,80 € HT · non facturé", "Articles tarifés", "AFaire") with
                    { Valeurs = ["2026-03-16", "", "COPIE", "Copie d'acte", "Client A", "3", "23.40", "28.08"] },
                Ligne("RADIAT · Radiation", "facture 26-000430 · le 27/03/2026 · Client B · 1 × 14,30 € HT", "Articles facturés", "Validee") with
                    { Valeurs = ["2026-03-27", "26-000430", "RADIAT", "Radiation", "Client B", "1", "14.30", "17.16"] },
            ],
        },
    ];

    private static MarcheEcran Marche(string titre, string consigne, bool obligatoire, params ChampEcran[] champs) =>
        new(titre, consigne, obligatoire, champs);

    private static LigneEcran Ligne(string nom, string precisions, string groupe, string etat, params int[] faites) =>
        new(nom, precisions, groupe, etat, faites);
}
