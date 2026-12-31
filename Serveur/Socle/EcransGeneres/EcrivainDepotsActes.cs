using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.Numerotation;
using RigV3.Serveur.Numerotation.Series;
using RigV3.Serveur.Socle.EcransMain;
using static RigV3.Serveur.Socle.EcransGeneres.CreationV2;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Dépôts d'actes RCS » (PROC_DAS) : ENREGISTRER un depot d'actes sur un dossier RCS ou un non-inscrit -- le VALIDER (depot numerote, ses
/// evenements et ses actes, l'exercice qu'il modifie, sa facture, ses editions, son annonce BODACC), le REFUSER ou le mettre en RECLAMATION.
/// Mode d'emploi : EcrivainEcran.cs ; la liste : LecteurDepotsActes.cs ; le commun : DepotsRcsV2.cs (depot, refus sans depot), FacturationV2.cs
/// (facture), EditionsRcsV2.cs (courriers et certificat), BodaccV2.cs (annonce). Plan « RIG v3 100 % fonctionnel », lot 5, 26/11/2026 ;
/// complete au lot 6 du plan-0b5d53ce (03/12/2026) sur le modele du DCA (EcrivainComptesAnnuels.cs). Toute saisie se fait aussi PAR LOT
/// (route /lots, une transaction par ligne : lot 2 du plan-0b5d53ce).
///
/// SOURCE (ancien RIG) : D:\RigApplication\Source\RIG\DLL\Processus\PROC_DAS (fiche proc_das.md). Chemins relatifs a ce dossier.
///   SAISIES (les etapes de RIG v2) : « Dossier » (etpRcs) ; « Dépôt » (OPE_DEPOT : dates, depot gratuit INPI) ; « Évènement RCS » (OPE_EVENEMENT,
///   jusqu'a 99 : le premier, puis « Autres évènements », un par ligne « CODE [date d'effet] [texte] ») ; « Actes déposés » (OPE_ACTE_DEPOSE,
///   jusqu'a 99 : le premier, puis « Autres actes », un par ligne « PIECE date [description] ») ; « Comptes annuels » (OPE_EXERCICES_NONDEPOSES :
///   l'exercice que NACO, PEEXE, PEXE ou EXER modifie) ; « Facturation » (etpFactuGestcom, FacturationV2) ; « Réclamation ou refus »
///   (etpReclamRefus, ReclamationRefusV2.cs du lot 5 : la decision -- les boutons RECLAMER et REFUSER de RIG v2 --, le code et le texte du motif) ; « BODACC » (OPE_BODACC :
///   la description des modifications) ; « Éditions » (le tableau des editions : une case « Sans ... » par edition).
///   CONTROLES, avant toute ecriture (un refus n'ecrit rien), CHAMP PAR CHAMP (le champ passe en rouge avec le message de RIG v2) :
///     1. le dossier : obligatoire (sans entite rien ne se valide, PROC_DAS.cs:458-459) ; un dossier RCS ou un non-inscrit de la base
///        (OpeRechercheDossierRcs, PROC_DAS.cs:409-414) ; seuls les types B1, C1, D1, I1, A1, AC (CheckTypeDossier, PROC_DAS.cs:1245-1251,
///        message au mot pres) ;
///     2. les dates (OPE_DEPOT.DoVerifier, OPE_DEPOT.cs:149-180) : date de depot obligatoire, ni apres le jour ni a plus d'un an ; date
///        d'arrivee ni apres le jour (vide : le jour, pre-remplie dans RIG v2) ; AVERTISSEMENTS non bloquants, au mot pres dans le message : une
///        arrivee de plus de 6 mois, de plus de 120 jours, un depot de plus de 4 jours ;
///     3. les evenements : le code obligatoire, dans la liste de l'etape (CODE_EVENEMENT_RCS utilisable en saisie, du type RCS du dossier, de
///        compatibilite DACT -- ou autre que DCA pour A1/A2 --, sauf les codes des beneficiaires effectifs : OPE_EVENEMENT.FiltrerComboEvenement,
///        OPE_EVENEMENT.cs:113-148) ; jamais deux fois le meme, deux codes d'exercice, ni deux codes BODACC (ETP_DEPOT.OnCodeEvenementChanged,
///        ETP_DEPOT.cs:624-671, messages au mot pres) ; un code de beneficiaires effectifs (BEN, BENH, BENM) se depose par « Dépôts
///        bénéficiaires » (PROC_DASBEN, son ecran V3 : EcrivainDepotsBeneficiaires.cs) ;
///     4. les actes : piece obligatoire (rcs.TypeActe) et date de l'acte obligatoire -- sauf en refus et reclamation (OPE_ACTE_DEPOSE.cs:182-183) ;
///     5. l'exercice (ETP_DEPOT.DoVerifier, ETP_DEPOT.cs:484-503) : NACO exige la case « Non-approbation des comptes » sur l'exercice designe ;
///        PEEXE, PEXE et EXER, une date de cloture modifiee ; l'exercice designe par sa date de cloture est un exercice non depose du dossier
///        (vide : l'exercice neuf de la grille, ETP_DEPOT._InitExercices, :776-783) ; un non-inscrit n'a pas d'exercice ;
///     6. le BODACC (OPE_BODACC : ultDescriptionModifs MetierObligatoire, OPE_BODACC.Designer.cs:139) : un code PSCIS, PFUTR, PFUS, APAF ou
///        PTRAT exige la description des modifications ;
///     7. le refus et la reclamation (etpReclamRefus) : un motif obligatoire (DoDoitEtreTraitee, ETP_RECLAM_REFUS.cs:291), du referentiel
///        CODE_MOTIF ; en reclamation, pas de motif de type refus, en refus au moins un (OPE_MOTIF_EVT.DoVerifier, OPE_MOTIF_EVT.cs:218-297,
///        messages au mot pres) ;
///     8. la facture (FacturationV2.PreparerAsync), les editions (EditionsRcsV2.ParametresAsync) et l'annonce (BodaccV2.PreparerDepotActesAsync) ;
///     9. la numerotation (RA1, puis la serie du depot, puis la facture) : un numero refuse, rien d'ecrit.
///   CE QUI S'ECRIT A LA VALIDATION (ETP_DEPOT.DoAfterSauveBeforeOperation, ETP_DEPOT.cs:321-455) :
///     - le depot (DepotsRcsV2.EcrireAsync) : l'action validee, le depot numerote selon le type RCS (_GenererNumeroDepot, :524-573) avec les
///       valeurs de OPE_DEPOT.DoChargerDonnees (OPE_DEPOT.cs:107-129 : saisie simplifiee, etat info 1, etat VAX 0101, dates de mise a jour du
///       jour, sans BODACC a non, diffusabilite confidentielle a non hors beneficiaires) et gratuit INPI (coche, ou d'office un code NANT,
///       NANTD, MNP, DAP ou une immatriculation de motif C, E ou vide : _GestionDepotInpiGratuit, ETP_DEPOT.cs:846-862), TOUS ses evenements
///       (objet du depot, :415-420) et TOUS ses actes (ordre 1..n, :431-436), la demande validee ;
///     - l'exercice modifie (Exercice.Sauve, :423-428 ; OpeExercicesOnExerciceChanged, :786-809) : la non-approbation des comptes ; la date de
///       cloture modifiee, ses limites d'AGO (+6 mois) et de depot (+8 mois), derogatoire (type 3) pour PEXE et PEEXE ; un exercice neuf (type 2,
///       etat DCA 00, etat info 1) ; le depot lui est lie (DPTRC_ID_EXRCC) ;
///     - LA FACTURE (FacturationV2 ; ETP_DEPOT.GetArticlesDepotEtRelances, ETP_DEPOT.cs:1099-1210, a la date d'arrivee) : 21-RCDAS (« numero
///       designation »), la lettre 801, l'annonce 21-140 et sa lettre 801 « Publication au BODACC », l'EIRL (252, 232, 242 selon le type) ou
///       sinon la taxe INPI 822 (hors Papeete, hors depot gratuit) ; les reclamations et refus non factures du dossier (cases de l'etape) ; les
///       reclamations et refus du dossier non factures recoivent le numero de la facture (ETP_DEPOT.cs:324-341) ;
///     - LES EDITIONS (PROC_DAS._DoGenererLesEditions, PROC_DAS.cs:1069-1100, et ETP_DEPOT._DoGenererLesEditions, ETP_DEPOT.cs:1213-1272) : la
///       lettre d'envoi LOT2_ENVOI_FORMA_RCS et le certificat LOT2_CDAS_CERTIF_DEP « (numero de la demande) » au client d'expedition, la facture
///       DCA_FACTURE_DCA au client facture, differes dans la file du reglage DAS_EDITION (PROC_DAS.FileDiffereeClientExpedition, :264-290) ; le
///       bordereau de numerisation LOT1_CDAS_2_IMP si DAS_IMP_BNUM vaut 1 ; le Kbis LOT1_KBISXML_1_PDF d'un dossier, sans impression ;
///     - L'ANNONCE BODACC d'un code PSCIS, PFUTR, PFUS, APAF ou PTRAT (BodaccV2.PreparerDepotActesAsync, ETP_DEPOT.cs:437-443), liee a l'action.
///   CE QUI S'ECRIT AU REFUS ET A LA RECLAMATION (ETP_DEPOT.cs:343-401, ETP_RECLAM_REFUS, PROC_DAS.cs:1012-1060 et :1101-1127) :
///     - l'action SANS depot, en etat 1, numerotee RA1, et la demande refusee (O) ou reclamee (N) (DepotsRcsV2.EcrireSansDepotAsync) ;
///     - l'evenement attendu RINFO de la demande, son motif (MOTIF_EVENEMENT, non survenu) et son detail (EVENEMENT_ATTENDU_DETAIL : la date de
///       traitement, l'etat de la demande, frais de reclamation 0) ; au refus, l'evenement attendu RETOURNER (OPE_EVT_ATTENDU.cs:74-82) ;
///     - la ligne a facturer plus tard (RECLAMATION_REFUS_A_FACTURER, DossierRCS.AddReclamationRefus, DossierRCS.cs:329-340) : toujours en
///       reclamation ; au refus seulement s'il n'est pas facture -- lettre simple LS, ou LRAR selon DAS_REFUS_LRAR, DAS_RECLAM_LRAR ;
///     - le refus FACTURE si DAS_GENERE_FACTURE_REFUS vaut 1 (PROC_DAS.DoGenererLesArticles, :928-934 ; _GetArticlesRefusDAS, :850-862) :
///       21-RCDASRET (la designation) et sa lettre, plus les cases de l'etape ;
///     - la lettre de refus LOT2_ARECLARET_24 (LOT2_ARECLARET_23 apres une reclamation) et la facture, ou la lettre de reclamation
///       LOT2_RECLAM_RCS (non imprimee si DEMAT_EDITER_COURRIER_RECLAMATION vaut 0), au client d'expedition.
///   LA DEMANDE REPRISE (« Dépôt › N° de la demande reprise », PROC_DAS._ChargerDonnees, PROC_DAS.cs:458-496 : RIG v2 ouvre le processus sur
///   une demande de la liste) -- le depot DEMATERIALISE (une demande DAS qualifiee portant un DEMAT_DAS : flux de l'INPI J0001, d'Infogreffe,
///   d'un annonceur, ou arrivee papier ARRIVEE) et la REPONSE A UNE RECLAMATION (une demande DAS en etat N) : la demande reprise est validee,
///   refusee ou de nouveau reclamee AU LIEU d'en creer une, une nouvelle action RA1 la porte (ETP_DEPOT.cs:357-362) ; sur le dossier de la
///   demande seulement. En dematerialise (PROC_DAS.cs:476-496) : la date d'arrivee vide est celle du flux (:483) ; la lettre facturee est 902
///   hors INPI, 801 pour l'INPI si DAS_DEMAT_EDITER_COURRIER_VALIDATION vaut 1, sans 822 pour l'INPI (ETP_DEPOT.cs:1144-1184) ; un refus EDI
///   n'a pas de frais postaux (ToolsRcs.GetArticlesPostaux) et s'enregistre a facturer en envoi « D » (ETP_DEPOT.cs:374-391) ; les editions
///   d'une demande de l'INPI sont LOT2_ENVOI_FORMA_RCS_DEMAT, DCA_FACTURE_DCA_DEMAT et LOT2_ARECLARET_2x_DEMAT (PROC_DAS.cs:1028, :1036-1040,
///   :1062-1067), sans file differee (RIG_DEV : DMNED_LOT nul), le certificat imprime selon DAS_DEMAT_EDITER_COURRIER_RECLAMATION ; celles
///   d'un flux EDI hors INPI ne s'impriment pas (elles partent par l'EDI : ETP_DEPOT.cs:1276-1283, PROC_DAS.cs:1201-1205) ; le bordereau de
///   numerisation suit la case « Numérisation manuelle » (ETP_DEPOT.cs:1252-1258) ; les lettres de refus et de reclamation sont differees si
///   DAS_COURRIER_REFUS_DIFFERE vaut 1 (PROC_DAS.cs:1017-1023, :1086-1091). La reponse a une reclamation exige la date de reception, posee sur
///   le dernier detail, ses motifs passent survenus (ReclamationRefusV2.ReceptionAsync ; ETP_RECLAM_REFUS.cs:290-303). Le flux DEMAT_DAS n'est
///   pas modifie : son service (MAJFO) reprend la demande validee (RIG_DEV : DMTDAS_ETAT_TRAITEMENT inchange a la validation).
///   Traces : famille « dossier » -- le depot ou l'action (« a cree »), l'exercice (« a modifie » ou « a cree ») ; la facture, les editions,
///   l'annonce.
///   L'ENVOI EN RECOMMANDE (DAS_REFUS_LRAR pour un refus, DAS_RECLAM_LRAR pour une reclamation, PROC_DAS.cs:152-162) : la lettre de refus ou
///   de reclamation, immediate, sans suffixe _DEMAT ni facture DEMAT (:1020, :1031, :1044, :1086) ; l'edition JLRAR de source la demande et
///   sa LETTRE_RECOMMANDEE au client d'expedition, numerotees a la creation (RecommandeeAsync, _DoAddDemandeEditionLrar :1148-1182 ;
///   EditionsRcsV2.NumeroLrarAsync, LRAR_INFOS) -- aucune si ce client n'a pas d'adresse par defaut, comme RIG v2, et le message le dit ; la
///   lettre 806 du refus facture et l'envoi « LRAR » de la ligne a facturer plus tard (ToolsRcs.GetArticlesPostaux ; ETP_DEPOT.cs:374-391).
///   RIG_DEV a les deux reglages a 0 : le banc pose les deux (PROC_DAS.gestes) ; la forme comparee est l'edition 3801_JLRAR des inscriptions
///   (source DEMANDE, papier LRAR, EDIT_LRAR, DMNED_NUM_LRAR = LTREC_NUM_RECOMMANDE = LRARI_NUM_LRAR). Le parametre MODE_ENVOI « LRAR » pose
///   sur la lettre (SetParametre, :1038, :1106) va dans DMNED_PARAMETRE_GENERATION, que le socle des editions n'ecrit pour aucune edition
///   (EditionsV2.cs, en-tete). Le client d'une lettre de reclamation non facturee est celui saisi dans « Facturation » (RIG v2 : le client
///   propose par l'etape, this.facture.clientexpe).
///   RELU CONTRE RIG v2 (reprise Opus, lot 49 du plan-0b5d53ce, 12/12/2026 ; la source du 02/12/2026, WI 1156 et 2439 compris) -- ce qui
///   s'ecartait et ce qui est corrige :
///     - le TYPE BODACC de l'annonce est celui du code (R_CODEEVENEM_BODACC_PM1, A0107 s'il n'en a pas : ETP_DEPOT.cs:750-754, PR 1641 du
///       13/11/2026) -- table des codes de RIG_DEV : APAF B0003 (116 EUR), RIMPO C0399 ; les DAS APAF de RIG_DEV anterieurs a cette regle
///       (D2604301593, D2608301332) portent encore A0107 ; PFUTR a les oppositions « Art. L.236-15 » de PFUS (:771) (BodaccV2.PreparerDepotActesAsync) ;
///     - le RAPPORT RELATIF A L'IMPOT SUR LES BENEFICES (RIMPO, WI 1156) : code BODACC, titre 26-RIMPO au lieu de 21-RCDAS et taxe BODACC 836
///       hors titre (ETP_DEPOT.cs:1169-1177), ni 21-140 ni la lettre « Publication au BODACC » (:1206) ; l'annonce sans categorie ni
///       oppositions, son descriptif pre-rempli de l'avis R. 232-24 (OPE_BODACC.cs:14, :93-95) ;
///     - WI 2439 (TaxeBodaccInpi.cs) : une demande de l'INPI validee a partir de DATE_DEBUT_BODACC_INPI n'a ni taxe 836 ni cout d'annonce
///       (OPE_BODACC.DoBeforeSauve, :82-88) ; avant cette date, RIG v2 lit le panier du greffe dans le flux, la V3 non (cout et taxe gardes) ;
///     - le mode « TARIFER » du tableau de facturation (visible au DAS : OPE_FACTU_GESTCOM.cs:449) : les articles sans facture
///       (FacturationV2.TarifierAsync), sans edition de la facture au depot (PROC_DAS.cs:1081) ni au refus facture (:1052), les refus non
///       factures du dossier sans numero (ETP_DEPOT.cs:324-341) ; une reclamation, ou un refus que le greffe ne facture pas, n'a rien a tarifer ;
///     - l'IMPRESSION LOCALE D'UN REMBOURSEMENT (PROC_DAS._IsImpressionLocaleSiRemboursement, :191-208 : DAS_REMBOURSEMENT_IMPR_LOCAL, client
///       autre qu'en compte, encaissement negatif au-dela du rompu, sans lettre-cheque) : lettre d'envoi, facture, certificat et Kbis immediats ;
///     - la civilite « Me » retiree du commentaire des articles (DesignationSansCivilite, DossierRCS.cs:606-620) ;
///     - LA RECLAMATION NON FACTUREE DE LA DEMANDE REPRISE (DossierRCS.ReclamationsNonFacturees, DossierRCS.cs:1754-1756) : cochee d'office
///       (PROC_DAS.cs:927) et facturee a la validation comme au refus, le refus APRES elle (PROC_DAS.cs:953-962, :988-991 ; RIG_DEV, refus
///       D2607700078, facture 26-018282 : 26-RCDASREJ « le 18/03/2026 », puis 26-RCDASRET et le 801) -- la V3 ne passait pas la demande
///       reprise au socle de la facture, qui ne la trouvait pas. Pour une demande de l'INPI, la case se coche selon
///       les frais de reclamation envoyes a l'INPI (EVATDT_FRAIS_RECLAMATION, PROC_DAS.cs:827-844) ; le 801 des frais d'un flux EDI est
///       retire quand DEMAT_EDITER_COURRIER_RECLAMATION vaut 0 (fiche 18051, :991-994) -- lot 23 du plan-30d57fd7, 31/12/2026.
///   NON REPRIS, dit au chef : le depot de beneficiaires d'un flux Infogreffe « BENh » dans le DAS (IsBenX, ETP_DEPOT.cs:935-955 : 21-BENxxx,
///   facture des relances SRBE, certificat LOT2_CDAS_CERTIF_BEN, lettres LOT2_ARECLARET_20 / LOT2_RECLAM_BEN) -- au guichet, RIG v2 ne propose
///   pas BEN, BENH ni BENM (R_CODEEVENEM_UTILISABLE_SAISIE 0 dans RIG_DEV), la V3 renvoie a « Dépôts bénéficiaires » ; la suppression de
///   l'annonce par l'agent (_opeBodacc.Deleted, :1207) ; le code SUBST d'une piece confidentielle d'un flux (fiche 18175, ETP_DEPOT.cs:957-970).
///   CE QUE RIG v2 ECRIT SANS QUE L'AGENT LE TAPE (lot 23 du plan-30d57fd7, 31/12/2026, 32 depots de RIG_DEV rejoues) :
///     - le TEXTE d'un evenement (OPE_EVENEMENT.cs:93-95) et la DESCRIPTION d'un acte (« libelle du jj/mm/aaaa », OPE_ACTE_DEPOSE.cs:131-150) laisses vides : ceux du
///       code, montres a « Vérifier » ; l'acte porte le nombre 1 et se commande (DepotsRcsV2.EcrireAsync) ;
///     - le DEMANDEUR (EXPRIMER, OPE_FACTU_RCS.cs:234-255) avec ses references et son « à l'attention de » ; pour un flux, le PAYEUR est le client propose, au courriel du flux ;
///     - le COURRIEL au deposant de l'INPI (PROC_DAS.cs:1126-1160 : INPI_MODELE_EMAIL_DAS, _RECLA ; _REFUS selon DAS_REFUS_MAIL_INPI, DAS_REFUS_MAIL au guichet), prepare et
///       range, jamais envoye d'ici (FluxDepotDcaV2.PreparerCourrielAsync).
/// </summary>
// fix-ok: reprise Opus (lot 49 du plan-0b5d53ce, 12/12/2026) -- cause mesuree en relisant RIG v2 : type BODACC fige a A0107, RIMPO, WI 2439,
// « Tarifer » et l'impression locale d'un remboursement absents (en-tete ci-dessus, chaque ecart cite a son fichier:ligne).
// fix-ok: extension, pas un correctif (lot 6 du plan-0b5d53ce, 03/12/2026) -- mesure : le depot s'ecrivait sans facture, editions, BODACC,
// exercice, refus ni reclamation, un seul evenement et un seul acte (l'ancien en-tete le nommait, le message du bloc 5 de PROC_DAS.gestes le disait) ;
// ses titres 21-RCDAS et 21-RCDASRET se developpent en 26-52 et 26-1 comme les factures de RIG_DEV (TraiterCodeTitre, FacturationV2.cs).
internal sealed class EcrivainDepotsActes : IEcrivainEcran
{
    internal const string NomEcran = "Dépôts d'actes RCS";
    internal const string CodeProcessus = "DAS";

    /// <summary>Le parametre d'edition de la lettre recommandee d'un refus ou d'une reclamation (CreateDemandeEditionByParametreGeneration(...,
    /// "JLRAR", ...), PROC_DAS.cs:1149).</summary>
    internal const string Recommande = "JLRAR";

    /// <summary>Les etapes et champs du descripteur PROC_DAS (Ouvrir.cs), au mot pres.</summary>
    internal const string EtapeDossier = "Dossier", EtapeDepot = "Dépôt", EtapeEvenement = "Évènement RCS", EtapeActes = "Actes déposés",
                          EtapeComptes = "Comptes annuels", EtapeDecision = ReclamationRefusV2.Etape, EtapeBodacc = "BODACC";

    internal const string ChampNumero = "N° de gestion ou de non-inscrit", ChampDateDepot = "Date de dépôt", ChampDateArrivee = "Date d'arrivée",
                          ChampGratuit = "Dépôt gratuit INPI", ChampCode = "Code de l'évènement", ChampDateEffet = "Date d'effet",
                          ChampTexte = "Texte", ChampAutresEvenements = "Autres évènements", ChampPiece = "Pièce", ChampDateActe = "Date de l'acte",
                          ChampDescription = "Description", ChampAutresActes = "Autres actes", ChampExercice = "Exercice clos le",
                          ChampNouvelleCloture = "Nouvelle date de clôture", ChampNonApprobation = "Non-approbation des comptes",
                          ChampDescriptionModifs = "Description des modifications", ChampDemandeReprise = "N° de la demande reprise",
                          ChampNumerisation = "Numérisation manuelle";

    /// <summary>L'emetteur d'un flux DEMAT_DAS venu de l'INPI (DematDAS.IsInpi, Outils\DLL\RigMetier\RCS\Demat\DematDAS.cs:234-238) et celui
    /// d'une arrivee papier numerisee, qui n'est pas de l'EDI (PROC_DAS.cs:479-481).</summary>
    internal const string EmetteurInpi = "J0001", EmetteurArrivee = "ARRIVEE";

    /// <summary>Les cases de l'etape « Éditions » (EditionsRcsV2.Etape).</summary>
    internal const string SansLettreEnvoi = "Sans lettre d'envoi", SansFacture = "Sans facture", SansCertificat = "Sans certificat de dépôt",
                          SansBordereau = "Sans bordereau de numérisation", SansKbis = "Sans Kbis", SansLettreRefus = "Sans lettre de refus",
                          SansLettreReclamation = "Sans lettre de réclamation", SansLettreRecommandee = "Sans lettre recommandée";

    internal static readonly string[] CasesEditions =
        [SansLettreEnvoi, SansFacture, SansCertificat, SansBordereau, SansKbis, SansLettreRefus, SansLettreReclamation, SansLettreRecommandee];

    /// <summary>Les codes evenement qui portent un exercice (ETP_DEPOT._codesEvenementsExercice, ETP_DEPOT.cs:607).</summary>
    private static readonly HashSet<string> CodesExercice = new(StringComparer.Ordinal) { "EXER", "PEXE", "PEEXE", "NACO" };

    /// <summary>Les codes des beneficiaires effectifs (ETP_DEPOT.CodesEvenementsBenX, ETP_DEPOT.cs:605).</summary>
    private static readonly HashSet<string> CodesBen = new(StringComparer.Ordinal) { "BEN", "BENH", "BENM" };

    /// <summary>Les codes d'un depot gratuit cote INPI (_GestionDepotInpiGratuit, ETP_DEPOT.cs:847).</summary>
    private static readonly HashSet<string> CodesInpiGratuit = new(StringComparer.Ordinal) { "NANT", "NANTD", "MNP", "DAP" };

    /// <summary>Les seules saisies que le geste lit ; toute autre saisie remplie le refuse (jamais un depot qui ignore une saisie).</summary>
    private static readonly HashSet<string> SaisiesLues =
    [
        GesteEcran.Cle(EtapeDossier, ChampNumero), GesteEcran.Cle(EtapeDepot, ChampDateDepot), GesteEcran.Cle(EtapeDepot, ChampDateArrivee),
        GesteEcran.Cle(EtapeDepot, ChampGratuit), GesteEcran.Cle(EtapeDepot, ChampDemandeReprise), GesteEcran.Cle(EtapeDepot, ChampNumerisation),
        GesteEcran.Cle(EtapeEvenement, ChampCode), GesteEcran.Cle(EtapeEvenement, ChampDateEffet),
        GesteEcran.Cle(EtapeEvenement, ChampTexte), GesteEcran.Cle(EtapeEvenement, ChampAutresEvenements), GesteEcran.Cle(EtapeActes, ChampPiece),
        GesteEcran.Cle(EtapeActes, ChampDateActe), GesteEcran.Cle(EtapeActes, ChampDescription), GesteEcran.Cle(EtapeActes, ChampAutresActes),
        GesteEcran.Cle(EtapeComptes, ChampExercice), GesteEcran.Cle(EtapeComptes, ChampNouvelleCloture), GesteEcran.Cle(EtapeComptes, ChampNonApprobation),
        .. ReclamationRefusV2.Saisies, GesteEcran.Cle(EtapeDecision, ReclamationRefusV2.ChampAutresMotifs), GesteEcran.Cle(EtapeDecision, EcrivainComptesAnnuels.ChampFrais), GesteEcran.Cle(EtapeBodacc, ChampDescriptionModifs), .. FacturationV2.Saisies,
        GesteEcran.Cle(FacturationV2.Etape, FacturationV2.ChampModeFacturation), .. EditionsRcsV2.Saisies(CasesEditions),
    ];

    public string Procedure => "PROC_DAS";
    public string Ecran => NomEcran;
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Creer];

    private static bool Coche(string valeur) => valeur is "true" or "1" or "oui" or "Oui";

    /// <summary>Une date de l'ecran (« 2026-03-31 ») ou d'une ligne saisie (« 31/03/2026 »).</summary>
    private static DateTime? DateLue(string valeur) => Date(valeur)
        ?? (DateTime.TryParseExact(valeur, "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null);

    private sealed record ExerciceLu(int Id, DateTime Cloture, string Type, bool Derogation);

    /// <summary>
    /// La demande DAS deja en base que l'agent reprend (PROC_DAS._ChargerDonnees, PROC_DAS.cs:458-496) : celle d'un flux dematerialise
    /// (<paramref name="Emetteur"/> du DEMAT_DAS, la date de son flux) ou celle d'un depot en reclamation (etat N, son evenement attendu
    /// RINFO, <paramref name="Reclamee"/> : un detail N, d'ou la lettre de refus LOT2_ARECLARET_23, PROC_DAS.cs:1025).
    /// </summary>
    private sealed record DemandeReprise(int Id, string Numero, string Etat, int? IdDossier, int? IdNonInscrit, string? Emetteur, DateTime? DateFlux,
                                         int? Evenement, bool Reclamee)
    {
        public bool Demat => Emetteur is not null;
        public bool Edi => Demat && Emetteur != EmetteurArrivee;
        public bool Inpi => Emetteur == EmetteurInpi;
        public bool EnReclamation => Etat == "N";
        public bool Concerne(DepotsRcsV2.EntiteRcs e)
            => !(IdDossier is { } d && (!e.EstDossier || e.Id != d)) && !(IdNonInscrit is { } n && (e.EstDossier || e.IdDossier != n));
    }

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        string S(string etape, string champ) => Saisi(geste, etape, champ);
        var erreurs = new List<ChampEnErreur>();
        void Erreur(string etape, string champ, string message) => erreurs.Add(IssueGeste.Champ(etape, champ, message));

        if (geste.Demande.Valeurs.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v.Value) && !SaisiesLues.Contains(v.Key)) is { Key: { } nonLue })
            return IssueGeste.Refuser($"« {nonLue} » n'est pas lu par « Enregistrer le dépôt » de la V3 : le dépôt l'ignorerait, rien n'est enregistré.");
        var decision = ReclamationRefusV2.Decision(geste);
        var valider = decision.Length == 0;
        var refus = decision == ReclamationRefusV2.Refuser;

        // 1. Le dossier ou le non-inscrit.
        var numero = S(EtapeDossier, ChampNumero).Replace(" ", "", StringComparison.Ordinal);
        DepotsRcsV2.EntiteRcs? entite = null;
        if (numero.Length == 0) Erreur(EtapeDossier, ChampNumero, Obligatoire($"{EtapeDossier} › {ChampNumero}"));
        else if (await DepotsRcsV2.TrouverAsync(geste, numero, ct) is not { } trouvee) Erreur(EtapeDossier, ChampNumero, DepotsRcsV2.Introuvable(numero));
        else if (trouvee.TypeRcs is not ("B1" or "D1" or "I1" or "C1" or "A1" or "AC"))
            Erreur(EtapeDossier, ChampNumero, $"Seuls les dossiers de type B1, C1, D1, I1, A1, AC peuvent faire l’objet d’un {CodeProcessus}");
        else entite = trouvee;

        // 1 bis. La demande reprise : d'un flux dematerialise ou d'un depot en reclamation (PROC_DAS.cs:458-496), sur CE dossier ; la date de
        //        reception de la reponse, obligatoire pour enregistrer le depot d'une demande en reclamation (ETP_RECLAM_REFUS.cs:290-303).
        DemandeReprise? reprise = null;
        if (S(EtapeDepot, ChampDemandeReprise).Replace(" ", "", StringComparison.Ordinal) is { Length: > 0 } numeroReprise)
        {
            reprise = await DemandeRepriseAsync(geste, numeroReprise, ct);
            if (reprise is null)
                Erreur(EtapeDepot, ChampDemandeReprise, $"Aucune demande de dépôt d'actes dématérialisée en attente ou en réclamation ne porte le numéro « {numeroReprise} » dans la base du greffe.");
            else if (entite is not null && !reprise.Concerne(entite))
                Erreur(EtapeDossier, ChampNumero, $"La demande {reprise.Numero} porte sur un autre dossier : seul le dossier de la demande reprise se traite.");
        }
        if (Coche(S(EtapeDepot, ChampNumerisation)) && reprise?.Demat != true)
            Erreur(EtapeDepot, ChampNumerisation, "« Numérisation manuelle » ne vaut que pour un dépôt dématérialisé : au guichet, le bordereau de numérisation suit le réglage du greffe (DAS_IMP_BNUM).");
        DateTime? reception = null;
        var texteReception = Saisi(geste, EtapeDecision, ReclamationRefusV2.ChampDateReception);
        if (texteReception.Length > 0)
        {
            if (reprise is { EnReclamation: false } || reprise is null && S(EtapeDepot, ChampDemandeReprise).Length == 0)
                Erreur(EtapeDecision, ReclamationRefusV2.ChampDateReception, "La date de réception ne sert qu'à la réponse à une réclamation : saisissez le numéro de la demande en réclamation dans « Dépôt › N° de la demande reprise ».");
            else if (Date(texteReception) is not { } lue || lue.Date > geste.Maintenant.Date)
                Erreur(EtapeDecision, ReclamationRefusV2.ChampDateReception, $"« {texteReception} » n'est pas une date de réception antérieure ou égale à la date du jour.");
            else reception = lue.Date;
        }
        else if (reprise is { EnReclamation: true } && valider)
            Erreur(EtapeDecision, ReclamationRefusV2.ChampDateReception, $"La demande {reprise.Numero} est en réclamation : la date de réception de la réponse est obligatoire pour enregistrer le dépôt.");

        // 2. Les dates (OPE_DEPOT.DoVerifier) ; la date d'arrivee d'un depot dematerialise est celle de son flux (PROC_DAS.cs:483).
        var jour = geste.Maintenant.Date;
        var avertissements = new List<string>();
        DateTime? dateDepot = null, dateArrivee = reprise?.DateFlux ?? jour;
        if (S(EtapeDepot, ChampDateDepot).Length == 0) Erreur(EtapeDepot, ChampDateDepot, Obligatoire($"{EtapeDepot} › {ChampDateDepot}"));
        else if (Date(S(EtapeDepot, ChampDateDepot)) is not { } dd) Erreur(EtapeDepot, ChampDateDepot, $"Date illisible ({S(EtapeDepot, ChampDateDepot)}).");
        else if (dd > jour) Erreur(EtapeDepot, ChampDateDepot, "La date de dépôt doit être antérieure ou égale à la date du jour.");
        else if (dd < jour.AddYears(-1)) Erreur(EtapeDepot, ChampDateDepot, "La date de dépôt ne doit pas dater de plus d'un an.");
        else { dateDepot = dd; if (dd < jour.AddDays(-4)) avertissements.Add("Attention, la date de dépôt est inférieur de 4 jours à la date du jour."); }
        if (S(EtapeDepot, ChampDateArrivee).Length > 0)
        {
            if (Date(S(EtapeDepot, ChampDateArrivee)) is not { } da) { Erreur(EtapeDepot, ChampDateArrivee, $"Date illisible ({S(EtapeDepot, ChampDateArrivee)})."); dateArrivee = null; }
            else if (da > jour) { Erreur(EtapeDepot, ChampDateArrivee, "La date d'arrivée doit être antérieure ou égale à la date du jour."); dateArrivee = null; }
            else dateArrivee = da;
        }
        if (dateArrivee is { } arr)
        {
            if (arr < jour.AddMonths(-6)) avertissements.Add("La date d'arrivée ne doit pas dater de plus de 6 mois.");
            if (arr < jour.AddDays(-120)) avertissements.Add("Attention, la date de dépôt est inférieur de 4 mois (120 jours exactement) à la date du jour.");
        }

        // 3. Les evenements : le premier, puis les autres (un par ligne : « CODE [date d'effet] [texte] »).
        var evenements = new List<DepotsRcsV2.EvenementDepose>();
        if (S(EtapeEvenement, ChampCode).Length == 0) Erreur(EtapeEvenement, ChampCode, Obligatoire($"{EtapeEvenement} › {ChampCode}"));
        else if (S(EtapeEvenement, ChampDateEffet).Length > 0 && Date(S(EtapeEvenement, ChampDateEffet)) is null)
            Erreur(EtapeEvenement, ChampDateEffet, $"Date illisible ({S(EtapeEvenement, ChampDateEffet)}).");
        else evenements.Add(new(S(EtapeEvenement, ChampCode), Date(S(EtapeEvenement, ChampDateEffet)), S(EtapeEvenement, ChampTexte)));
        foreach (var ligne in Lignes(S(EtapeEvenement, ChampAutresEvenements)))
        {
            var mots = ligne.Split(' ', 3, StringSplitOptions.RemoveEmptyEntries);
            var effet = mots.Length > 1 ? DateLue(mots[1]) : null;
            evenements.Add(new(mots[0], effet, effet is null ? string.Join(' ', mots.Skip(1)) : mots.Length > 2 ? mots[2] : null));
        }
        var refuses = new HashSet<int>();
        foreach (var (e, i) in evenements.Select((e, i) => (e, i)))
        {
            var champ = i == 0 ? ChampCode : ChampAutresEvenements;
            var avant = erreurs.Count;
            if (evenements.Take(i).Any(x => x.Code == e.Code)) Erreur(EtapeEvenement, champ, "Attention, un dépôt ne peut contenir deux évènements identiques.");
            else if (CodesExercice.Contains(e.Code) && evenements.Take(i).Any(x => CodesExercice.Contains(x.Code)))
                Erreur(EtapeEvenement, champ, "Il est impossible de saisir deux codes évènements qui impactent les exercices sociaux dans le même dépôt d'acte(s).");
            else if (BodaccV2.CodesDepotActes.Contains(e.Code) && evenements.Take(i).Any(x => BodaccV2.CodesDepotActes.Contains(x.Code)))
                Erreur(EtapeEvenement, champ, "Il est impossible de saisir deux codes évènements qui générent un bodacc dans le même dépôt d'acte(s).");
            else if (CodesBen.Contains(e.Code))
                Erreur(EtapeEvenement, champ, $"Le code « {e.Code} » dépose les bénéficiaires effectifs : il se saisit dans « Dépôts bénéficiaires ».");
            else if (await CodeUtilisableAsync(geste, e.Code, entite, ct) is { } refusCode) Erreur(EtapeEvenement, champ, refusCode);
            if (erreurs.Count > avant) refuses.Add(i);
        }

        // 4. Les actes : le premier, puis les autres (un par ligne : « PIECE date [description] »). La date n'est pas exigee en refus et
        //    reclamation (OPE_ACTE_DEPOSE.cs:182-183).
        var actes = new List<DepotsRcsV2.ActeSaisi>();
        if (S(EtapeActes, ChampPiece).Length == 0) Erreur(EtapeActes, ChampPiece, Obligatoire($"{EtapeActes} › {ChampPiece}"));
        if (S(EtapeActes, ChampDateActe).Length == 0 && valider) Erreur(EtapeActes, ChampDateActe, Obligatoire($"{EtapeActes} › {ChampDateActe}"));
        else if (S(EtapeActes, ChampDateActe).Length > 0 && Date(S(EtapeActes, ChampDateActe)) is null)
            Erreur(EtapeActes, ChampDateActe, $"Date illisible ({S(EtapeActes, ChampDateActe)}).");
        if (S(EtapeActes, ChampPiece).Length > 0)
            actes.Add(new(S(EtapeActes, ChampPiece), Date(S(EtapeActes, ChampDateActe)), S(EtapeActes, ChampDescription)));
        foreach (var ligne in Lignes(S(EtapeActes, ChampAutresActes)))
        {
            var mots = ligne.Split(' ', 3, StringSplitOptions.RemoveEmptyEntries);
            var date = mots.Length > 1 ? DateLue(mots[1]) : null;
            if (date is null && valider)
                Erreur(EtapeActes, ChampAutresActes, $"« {ligne} » : la date de l'acte est obligatoire (« PIÈCE jj/mm/aaaa description »).");
            actes.Add(new(mots[0], date, date is null ? string.Join(' ', mots.Skip(1)) : mots.Length > 2 ? mots[2] : null));
        }
        foreach (var (a, i) in actes.Select((a, i) => (a, i)))
            if (!await DepotsRcsV2.PieceExisteAsync(geste, a.Abrege, ct))
                Erreur(EtapeActes, i == 0 && S(EtapeActes, ChampPiece).Length > 0 ? ChampPiece : ChampAutresActes, $"Pièce inconnue dans la base du greffe : « {a.Abrege} ».");

        // 5. L'exercice qu'un code d'exercice modifie (validation seulement : le refus n'ecrit pas d'exercice).
        var acceptes = evenements.Where((_, i) => !refuses.Contains(i)).Select(e => e.Code).ToList();
        var codeExercice = acceptes.FirstOrDefault(CodesExercice.Contains);
        ExerciceLu? exercice = null;
        DateTime? nouvelleCloture = null, clotureExercice = null;
        var nonApprobation = Coche(S(EtapeComptes, ChampNonApprobation));
        if (codeExercice is not null && valider && entite is not null)
        {
            if (!entite.EstDossier) Erreur(EtapeComptes, ChampExercice, $"Un non-inscrit n'a pas d'exercice social : le code « {codeExercice} » ne s'y dépose pas.");
            else
            {
                if (S(EtapeComptes, ChampExercice).Length > 0 && Date(S(EtapeComptes, ChampExercice)) is not { } c)
                    Erreur(EtapeComptes, ChampExercice, $"Date illisible ({S(EtapeComptes, ChampExercice)}).");
                else if (Date(S(EtapeComptes, ChampExercice)) is { } cl)
                {
                    clotureExercice = cl;
                    exercice = await ExerciceNonDeposeAsync(geste, entite.Id, cl, ct);
                    if (exercice is null) Erreur(EtapeComptes, ChampExercice, $"Le dossier n'a pas d'exercice non déposé clos le {cl:dd/MM/yyyy}.");
                }
                if (S(EtapeComptes, ChampNouvelleCloture).Length > 0 && Date(S(EtapeComptes, ChampNouvelleCloture)) is not { } nc)
                    Erreur(EtapeComptes, ChampNouvelleCloture, $"Date illisible ({S(EtapeComptes, ChampNouvelleCloture)}).");
                else nouvelleCloture = Date(S(EtapeComptes, ChampNouvelleCloture));
                var modifiee = nouvelleCloture is { } n && n != (exercice?.Cloture ?? clotureExercice);
                if (codeExercice == "NACO" && (!nonApprobation || (exercice is null && clotureExercice is null && nouvelleCloture is null)))
                    Erreur(EtapeComptes, ChampNonApprobation, "La case 'non approbation des comptes' doit être cochée sur l'exercice concerné");
                if (codeExercice is "PEEXE" or "PEXE" or "EXER" && !modifiee)
                    Erreur(EtapeComptes, ChampNouvelleCloture, "La date de clôture de l'exercice doit être modifiée sur l'exercice concerné");
            }
        }

        // 6. Le BODACC.
        var codeBodacc = acceptes.FirstOrDefault(BodaccV2.CodesDepotActes.Contains);
        var descriptionModifs = S(EtapeBodacc, ChampDescriptionModifs);
        // Exigee SEULEMENT quand un evenement du depot est publie au BODACC : RIG v2 n'ouvre l'etape BODACC que pour lui, et la
        // description y est obligatoire (OPE_BODACC.Designer.cs:139, MetierObligatoire). Le refus dit cette condition : l'ecran ne peut
        // pas l'exiger d'office (un depot sans annonce n'en a pas), le champ passe en rouge au retour du serveur. Celle du rapport relatif a
        // l'impot sur les benefices (RIMPO) est pre-remplie de l'avis R. 232-24 (OPE_BODACC.cs:93-95) : vide, elle le prend (ValiderAsync).
        if (codeBodacc is not null && codeBodacc != BodaccV2.RapportImpotBenefices && valider && descriptionModifs.Length == 0)
            Erreur(EtapeBodacc, ChampDescriptionModifs, $"L'évènement {codeBodacc} est publié au BODACC : la description des modifications de l'annonce est obligatoire.");
        // Le mode du tableau de facturation (ULTGroupRadioModeFactu, visible au DAS : OPE_FACTU_GESTCOM.cs:449, Processus.MetierFacture).
        var modeFacturation = Saisi(geste, FacturationV2.Etape, FacturationV2.ChampModeFacturation);
        if (modeFacturation.Length > 0 && modeFacturation is not (FacturationV2.ModeFacturer or FacturationV2.ModeTarifer))
            erreurs.Add(IssueGeste.Champ(FacturationV2.Etape, FacturationV2.ChampModeFacturation,
                $"« {modeFacturation} » n'est pas un mode de facturation : « {FacturationV2.ModeFacturer} » ou « {FacturationV2.ModeTarifer} »."));

        // 7. Le motif d'un refus ou d'une reclamation.
        // Le motif (ReclamationRefusV2.MotifAsync : les colonnes du depot d'actes, R_CODEMOTIF_DAS_RECL et R_CODEMOTIF_DAS_REF).
        ReclamationRefusV2.MotifSaisi? motif = null;
        IReadOnlyList<ReclamationRefusV2.MotifSaisi> autresMotifs = [];
        if (!valider)
        {
            var (lu, erreursMotif) = await ReclamationRefusV2.MotifAsync(geste, "EstReclamationActes", "EstRefusActes", ct);
            erreurs.AddRange(erreursMotif);
            motif = lu;
            (autresMotifs, var refusAutres) = await ReclamationRefusV2.AutresMotifsAsync(geste, "EstReclamationActes", "EstRefusActes", ct);
            if (refusAutres is not null) erreurs.Add(IssueGeste.Champ(EtapeDecision, ReclamationRefusV2.ChampAutresMotifs, refusAutres));
        }
        else if (Saisi(geste, EtapeDecision, ReclamationRefusV2.ChampAutresMotifs).Length > 0)
            erreurs.Add(IssueGeste.Champ(EtapeDecision, ReclamationRefusV2.ChampAutresMotifs, "Un dépôt enregistré n'a pas de motif : choisissez « Réclamer » ou « Refuser », ou videz ce champ."));
        if (Saisi(geste, EtapeDecision, ReclamationRefusV2.ChampDecision).Length == 0 && Saisi(geste, EtapeDecision, EcrivainComptesAnnuels.ChampFrais).Length > 0)
            erreurs.Add(IssueGeste.Champ(EtapeDecision, EcrivainComptesAnnuels.ChampFrais, "Un dépôt enregistré n'a pas de frais de réclamation à saisir : choisissez « Réclamer » ou « Refuser », ou videz ce champ."));
        if (erreurs.Count > 0 || entite is null || dateArrivee is null) return IssueGeste.Refuser([.. erreurs]);

        if (valider && reprise is { Inpi: true } && await RapportFiscalSansPieceAsync(geste, reprise.Id, ct))
            avertissements.Add("L'INPI indique un dépôt de rapport relatif à l'impôt sur les bénéfices, mais aucune pièce PJ_253 n'est jointe.");
        var tarifer = modeFacturation == FacturationV2.ModeTarifer;
        if (valider) await ProposerTextesAsync(geste, evenements, actes, ct);
        return valider
            ? await ValiderAsync(geste, entite, dateDepot!.Value, dateArrivee.Value, evenements, actes, codeExercice, exercice, clotureExercice,
                nouvelleCloture, nonApprobation, codeBodacc, descriptionModifs, avertissements, reprise, reception, tarifer, ct)
            : await RefuserOuReclamerAsync(geste, entite, dateArrivee.Value, refus, motif!, autresMotifs, reprise, reception, tarifer, ct);
    }

    private static IEnumerable<string> Lignes(string zone)
        => zone.Split(['\n', '\r'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(l => l.Length > 0);

    // ------------------------------------------------------------ LA VALIDATION

    /// <summary>Le texte de chaque evenement et la description de chaque acte laisses vides : ceux que RIG v2 pose au choix du code (OPE_EVENEMENT.cs:93-95, OPE_ACTE_DEPOSE.cs:131-150).
    /// Les premiers remplissent leur zone a « Vérifier ».</summary>
    private static async Task ProposerTextesAsync(GesteEnCours geste, List<DepotsRcsV2.EvenementDepose> evenements, List<DepotsRcsV2.ActeSaisi> actes, CancellationToken ct)
    {
        async Task<string?> LibelleAsync(string table, string code)
        {
            await using var r = await geste.LireAsync($"SELECT NULLIF(RTRIM(LibelleDeveloppe), '') FROM {table} WHERE Code = @c", ct, new SqlParameter("@c", code));
            return await r.ReadAsync(ct) && !r.IsDBNull(0) ? r.GetString(0).Trim() : null;
        }
        for (var i = 0; i < evenements.Count; i++)
        {
            if (!string.IsNullOrWhiteSpace(evenements[i].Texte) || await LibelleAsync("rcs.TypeEvenementRegistre", evenements[i].Code) is not { } texte) continue;
            evenements[i] = evenements[i] with { Texte = texte };
            if (i == 0) geste.Proposer(EtapeEvenement, ChampTexte, texte);
        }
        for (var i = 0; i < actes.Count; i++)
        {
            if (!string.IsNullOrWhiteSpace(actes[i].Description) || await LibelleAsync("rcs.TypeActe", actes[i].Abrege) is not { } libelle) continue;
            var description = actes[i].Date is { } date ? $"{libelle} du {date:dd/MM/yyyy}" : libelle;
            actes[i] = actes[i] with { Description = description };
            if (i == 0) geste.Proposer(EtapeActes, ChampDescription, description);
        }
    }

    private static async Task<IssueGeste> ValiderAsync(GesteEnCours geste, DepotsRcsV2.EntiteRcs entite, DateTime dateDepot, DateTime dateArrivee,
        List<DepotsRcsV2.EvenementDepose> evenements, List<DepotsRcsV2.ActeSaisi> actes, string? codeExercice, ExerciceLu? exercice,
        DateTime? clotureExercice, DateTime? nouvelleCloture, bool nonApprobation, string? codeBodacc, string descriptionModifs,
        List<string> avertissements, DemandeReprise? reprise, DateTime? reception, bool tarifer, CancellationToken ct)
    {
        string S(string etape, string champ) => Saisi(geste, etape, champ);
        var gratuit = Coche(S(EtapeDepot, ChampGratuit)) || await GratuitInpiAsync(geste, evenements, ct);
        var demat = DematDe(reprise);
        var rimpo = codeBodacc == BodaccV2.RapportImpotBenefices;

        // 8. La facture, les editions, l'annonce : lues et controlees avant toute ecriture.
        var courrierInpi = demat.Inpi && await FacturationV2.ReglageAsync(geste, "DAS_DEMAT_EDITER_COURRIER_VALIDATION", ct) == "1";
        var taxeBodaccRimpo = rimpo && !await BodaccV2.EncaisseeParInpiAsync(geste, demat.Inpi, ct);
        var articles = await ArticlesAsync(geste, entite, gratuit, codeBodacc is not null && !rimpo, rimpo, taxeBodaccRimpo, demat, courrierInpi, ct);
        // La demande reprise est la demande en cours de RIG v2 : ses reclamations non facturees entrent dans « Ajout frais réclamation »
        // (DossierRCS.ReclamationsNonFacturees, DossierRCS.cs:1754-1756 ; PROC_DAS.cs:927, :988-991 ; RIG_DEV D2608200456, facture 26-019079).
        var payeur = reprise is { Demat: true } ? await FluxDepotDcaV2.PayeurDepotActesAsync(geste, reprise.Id, ct) : null;
        var (facturation, refusFacturation) = await FacturationV2.PreparerAsync(geste, entite, CodeProcessus, articles, dateArrivee, demat.Inpi, ct,
            idDemandeEnCours: reprise?.Id, demat: demat.Demat, edi: demat.Edi, clientPropose: await EcrivainComptesAnnuels.ClientDuFluxAsync(geste, payeur, ct));
        if (facturation is null) return refusFacturation!;
        facturation = facturation with { Interlocuteur = await EcrivainComptesAnnuels.InterlocuteurDuFluxAsync(geste, payeur, facturation.Client, facturation.Interlocuteur, reprise?.Evenement is not null, ct) };
        var courriel = demat.Inpi ? await FluxDepotDcaV2.ModeleAsync(geste, "INPI_MODELE_EMAIL_DAS", ct) : null;
        if (tarifer) geste.Calculer($"Mode « {FacturationV2.ModeTarifer} » : ces articles seront tarifés sans facture ni édition de la facture, facturés plus tard.");
        var reglageEdition = await FacturationV2.ReglageAsync(geste, "DAS_EDITION", ct);
        // Le bordereau : la case « Numérisation manuelle » d'un depot dematerialise, sinon le reglage DAS_IMP_BNUM (ETP_DEPOT.cs:1252-1258).
        var bordereau = demat.Demat ? Coche(S(EtapeDepot, ChampNumerisation)) : await FacturationV2.ReglageAsync(geste, "DAS_IMP_BNUM", ct) == "1";
        // Le certificat d'une demande de l'INPI s'imprime selon DAS_DEMAT_EDITER_COURRIER_RECLAMATION (ETP_DEPOT.cs:1239-1246).
        var certificatInpi = demat.Inpi && await FacturationV2.ReglageAsync(geste, "DAS_DEMAT_EDITER_COURRIER_RECLAMATION", ct) == "1";
        // L'impression locale d'un remboursement (_IsImpressionLocaleSiRemboursement, PROC_DAS.cs:191-208) : la lettre d'envoi, la facture et
        // le certificat partent en immediat, le Kbis aussi (PROC_DAS.cs:1066-1086, ETP_DEPOT.cs:1270).
        var immediat = await EcrivainDepotsBeneficiaires.RemboursementLocalAsync(geste, facturation, ct, "DAS_REMBOURSEMENT_IMPR_LOCAL", t => t != "C");
        var (parametres, refusEdition) = await EditionsRcsV2.ParametresAsync(geste,
            EditionsRcsV2.Retenues(geste, EditionsValidation(0, "", entite.EstDossier, bordereau, demat, certificatInpi, null, null, null, immediat, tarifer)), ct);
        if (parametres is null) return refusEdition!;
        BodaccV2.Annonce? annonce = null;
        if (codeBodacc is not null)
        {
            var (lue, refusBodacc) = await BodaccV2.PreparerDepotActesAsync(geste, entite, codeBodacc, dateArrivee, demat.Inpi, ct);
            if (lue is null) return IssueGeste.Refuser(IssueGeste.Champ(EtapeBodacc, ChampDescriptionModifs, refusBodacc!));
            annonce = lue;
            if (rimpo && descriptionModifs.Length == 0) descriptionModifs = await BodaccV2.DescriptifRapportImpotAsync(geste, entite, ct);
        }

        // L'exercice (validation seulement) : modifie, ou neuf (la ligne vide de la grille).
        var jour = geste.Maintenant.Date;
        int? idExercice = null;
        TraceGeste? traceExercice = null;
        if (codeExercice is not null)
            (idExercice, traceExercice) = await EcrireExerciceAsync(geste, entite, codeExercice, exercice, clotureExercice, nouvelleCloture, nonApprobation, ct);

        var (categorie, serie, inpi) = DepotsRcsV2.NumerotationDepotActes(entite);
        var enPlus = new Dictionary<string, object?>
        {

            ["EstSansBodacc"] = false, ["EstConfidentiel"] = false, ["EstDispenseAnnexe"] = false,
            ["EstResultatConfidentiel"] = false,
        };
        if (idExercice is { } ex) enPlus["IdExercice"] = ex;
        var colonnesDepot = await EditionsV2.ColonnesAsync(geste, "rcs.Depot", ct);
        var (depot, refus) = await DepotsRcsV2.EcrireAsync(geste, new DepotsRcsV2.DepotSaisi(CodeProcessus, entite, dateArrivee, dateDepot, categorie, serie,
            inpi, gratuit, SaisieSimplifiee: true, evenements[0].Code, evenements[0].DateEffet, evenements[0].Texte, actes[0].Abrege,
            actes[0].Date, actes[0].Description)
        {
            DepotEnPlus = enPlus.Where(c => colonnesDepot.Contains(c.Key)).ToDictionary(c => c.Key, c => c.Value),
            Evenements = evenements, Actes = actes, IdDemandeExistante = reprise?.Id,
        }, ct);
        if (depot is null) return IssueGeste.Refuser(refus!);
        // La reponse a une reclamation : la date de reception sur le dernier detail, ses motifs survenus (ETP_RECLAM_REFUS.cs:290-303).
        if (reprise is { EnReclamation: true, Evenement: { } evenementReclame } && reception is { } dateReception)
            await ReclamationRefusV2.ReceptionAsync(geste, evenementReclame, dateReception, survenus: true, ct);

        // La facture (FacturationV2.EcrireAsync), qui donne son numero aux reclamations non facturees de la demande et aux refus non factures du
        // dossier (ETP_DEPOT.cs:324-341 : « s'il y a eu une facture ») ; en « Tarifer », les articles sans facture (FacturationV2.TarifierAsync,
        // Facture.isTarife), les frais restent a facturer.
        var (numeroDemande, idAffaire, idAction) = await DemandeAsync(geste, depot.IdDemande, ct);
        FacturationV2.Facturation? facture = null;
        FacturationV2.Tarification? tarification = null;
        int? idClientCree;
        int idClientFacture;
        if (tarifer)
        {
            (tarification, idClientCree) = await FacturationV2.TarifierAsync(geste, facturation,
                new FacturationV2.DemandeAFacturer(depot.IdDemande, numeroDemande, idAffaire), ct);
            idClientFacture = facturation.Client.Id ?? idClientCree!.Value;
        }
        else
        {
            (facture, idClientCree, var refusFacture) = await FacturationV2.EcrireAsync(geste, facturation,
                new FacturationV2.DemandeAFacturer(depot.IdDemande, numeroDemande, idAffaire), ct);
            if (facture is null) return IssueGeste.Refuser(refusFacture!);
            idClientFacture = facture.Facture.Client;
        }

        await FluxDepotDcaV2.ExprimerAsync(geste, depot.IdDemande, idClientFacture, facturation.Interlocuteur, ct);

        // Les editions, au client d'expedition (la facture au client facture), dans la file du reglage DAS_EDITION. Le client d'expedition garde son courriel, a la difference du depot de comptes :
        // 27 lettres sur 28 (clients divers, juin 2025 a mars 2026, RIG_DEV).
        var clientFacture = EcrivainComptesAnnuels.CourrielDuFlux(geste, payeur, facturation.Client, await EditionsRcsV2.DestinataireAsync(geste, idClientFacture, null, ct));
        var expedition = facturation.Expedition?.Id is { } idExpedition && idExpedition != idClientFacture
            ? await EditionsRcsV2.DestinataireAsync(geste, idExpedition, null, ct) : clientFacture;
        // La file differee : celle du client d'expedition (PROC_DAS.FileDiffereeClientExpedition, :264-290, :1232), demande de l'INPI comprise -- 403 certificats de
        // l'INPI sur 445 depuis decembre 2025 sont dans AMIDCA ; les deux lus en novembre (D2630200120, D2630200109) etaient l'exception.
        var editions = await EditionsRcsV2.EcrireAsync(geste, entite,
            [.. EditionsRcsV2.Retenues(geste, EditionsValidation(depot.IdDemande, numeroDemande, entite.EstDossier, bordereau, demat, certificatInpi, clientFacture, expedition, parametres, immediat, tarifer))],
            parametres, EditionsRcsV2.FileDifferee(reglageEdition, expedition), ct);
        var deposants = courriel is null ? [] : await FluxDepotDcaV2.PreparerCourrielAsync(geste, [.. editions.Select(e => e.Id)], courriel, ct);
        int? idAnnonce = annonce is null ? null : await BodaccV2.EcrireAsync(geste, annonce, idAction, null, descriptionModifs, ct);

        var origine = reprise is null ? "" : reprise.EnReclamation
            ? $", réponse à la réclamation {reprise.Numero} reçue le {reception:dd/MM/yyyy}"
            : $", demande dématérialisée {reprise.Numero} ({reprise.Emetteur}) validée pour la réponse au portail";
        var message = $"Dépôt {depot.NumeroDepot} enregistré dans la base du greffe pour {entite.Designation} ({entite.Numero}){origine}, arrivée {depot.NumeroArrivee}, " +
                      $"{evenements.Count} évènement{(evenements.Count > 1 ? "s" : "")} ({string.Join(", ", evenements.Select(e => e.Code))}), " +
                      $"{actes.Count} acte{(actes.Count > 1 ? "s" : "")} ({string.Join(", ", actes.Select(a => a.Abrege))})" +
                      (traceExercice is null ? "" : $", {traceExercice.Objet}") +
                      $" ; {(facture is not null ? facture.Message() : tarification!.Message())} ; {EditionsRcsV2.Message(editions)}{EcrivainComptesAnnuels.CourrielPrepare(deposants)}" +
                      (annonce is null ? "." : $" ; {BodaccV2.Message(annonce)}.");
        foreach (var a in avertissements) message += " " + a;
        var traces = new List<TraceGeste> { DepotsRcsV2.Trace("dépôt d'actes", depot, entite, string.Join(",", evenements.Select(e => e.Code))) };
        if (traceExercice is not null) traces.Add(traceExercice);
        traces.AddRange(facture is not null ? facture.Traces(idClientCree) : tarification!.Traces(idClientCree));
        traces.AddRange(EditionsRcsV2.Traces(editions));
        if (annonce is not null && idAnnonce is { } idA)
            traces.Add(new TraceGeste("dossier", $"l'annonce BODACC {annonce.Type} de {entite.Numero}", idA.ToString(CultureInfo.InvariantCulture), "a cree",
                null, new Dictionary<string, string> { ["Type"] = annonce.Type, ["État"] = annonce.Etat, ["Oppositions"] = annonce.Oppositions }));
        return IssueGeste.Ecrit(message, [depot.IdDemande.ToString(CultureInfo.InvariantCulture)], [.. traces]);
    }

    /// <summary>
    /// Les editions d'un depot valide, dans l'ordre du tableau des editions de RIG v2 (lu sur RIG_DEV, D2605700500, guichet) : la lettre d'envoi
    /// et la facture (PROC_DAS.cs:1069-1100, libelle de la source masque « »), le certificat « (demande) » et le bordereau de numerisation
    /// (ETP_DEPOT.cs:1233-1265, numero du dossier), le Kbis d'un dossier (sans impression). <paramref name="idDemande"/> 0 et destinataires
    /// nuls : la liste des parametres a controler avant toute ecriture. En DEMATERIALISE (<paramref name="circuit"/>) : la lettre d'envoi et la
    /// facture d'une demande de l'INPI sont LOT2_ENVOI_FORMA_RCS_DEMAT et DCA_FACTURE_DCA_DEMAT (PROC_DAS.cs:1062-1067, :1077-1083), son
    /// certificat s'imprime si <paramref name="certificatInpi"/> (ETP_DEPOT.cs:1239-1246) ; un flux EDI hors INPI n'imprime rien, ses editions
    /// partent par l'EDI (_PreparerDemandeEdition, ETP_DEPOT.cs:1276-1283 ; PROC_DAS.cs:1201-1205). <paramref name="immediat"/> : l'impression
    /// locale d'un remboursement -- lettre d'envoi, facture et certificat immediats, le Kbis aussi (PROC_DAS.cs:1066-1086, ETP_DEPOT.cs:1270).
    /// <paramref name="tarifer"/> : « Tarifer » coche, pas d'edition de la facture (PROC_DAS.cs:1081).
    /// </summary>
    internal static IEnumerable<EditionsRcsV2.EditionPrevue> EditionsValidation(int idDemande, string numeroDemande, bool dossier, bool bordereau,
        Circuit circuit, bool certificatInpi, EditionsRcsV2.Destinataire? clientFacture, EditionsRcsV2.Destinataire? expedition,
        IReadOnlyDictionary<string, EditionsRcsV2.ParametreLu>? parametres = null, bool immediat = false, bool tarifer = false)
    {
        // Le libelle du document « (demande) » (ETP_DEPOT.cs:1250, :1264), pose sur le libelle du parametre (EditionPrevue.LibelleDocument).
        string? Libelle(string code) => parametres is not null && parametres.TryGetValue(code, out var lu) ? $"{lu.Libelle} ({numeroDemande})" : null;
        bool? parEdi = circuit.Edi && !circuit.Inpi ? false : null;
        var differe = immediat ? EditionsRcsV2.TypeEdition.Immediat : EditionsRcsV2.TypeEdition.Differe;
        yield return new(SansLettreEnvoi, circuit.Inpi ? "LOT2_ENVOI_FORMA_RCS_DEMAT" : "LOT2_ENVOI_FORMA_RCS", idDemande, differe, " ", expedition)
            { Imprimer = parEdi };
        if (!tarifer)
            yield return new(SansFacture, circuit.Inpi ? "DCA_FACTURE_DCA_DEMAT" : "DCA_FACTURE_DCA", idDemande, differe, " ", clientFacture)
                { Imprimer = parEdi };
        yield return new(SansCertificat, "LOT2_CDAS_CERTIF_DEP", idDemande, differe, null, expedition)
            { LibelleDocument = Libelle("LOT2_CDAS_CERTIF_DEP"), Imprimer = circuit.Inpi ? certificatInpi : parEdi };
        if (bordereau)
            yield return new(SansBordereau, "LOT1_CDAS_2_IMP", idDemande, EditionsRcsV2.TypeEdition.Immediat, null, null)
                { LibelleDocument = Libelle("LOT1_CDAS_2_IMP"), Imprimer = parEdi };
        if (dossier)
            yield return new(SansKbis, "LOT1_KBISXML_1_PDF", idDemande, immediat ? EditionsRcsV2.TypeEdition.Immediat : EditionsRcsV2.TypeEdition.Aucune, null, null)
                { Imprimer = parEdi };
    }

    /// <summary>Le circuit d'une demande : dematerialisee (un DEMAT_DAS), par EDI (emetteur autre qu'ARRIVEE), de l'INPI (J0001).</summary>
    internal sealed record Circuit(bool Demat, bool Edi, bool Inpi)
    {
        internal static readonly Circuit Guichet = new(false, false, false);
    }

    private static Circuit DematDe(DemandeReprise? reprise) => reprise is { Demat: true } r ? new(true, r.Edi, r.Inpi) : Circuit.Guichet;

    /// <summary>
    /// Les articles d'un depot valide (ETP_DEPOT.GetArticlesDepotEtRelances, ETP_DEPOT.cs:1099-1190, hors beneficiaires) : 21-RCDAS (« numero
    /// designation sans civilite », _GetCommentaireArticle, :1093-1097), la lettre 801 (guichet), 21-140 et 801 « Publication au BODACC » pour
    /// une annonce, puis l'EIRL (I1, I2 → 252 ; A1, A2 → 232 ; AC → 242) ou la taxe INPI 822 (hors Papeete, hors depot gratuit, hors
    /// demande de l'INPI). La lettre d'un depot DEMATERIALISE (ETP_DEPOT.cs:1144-1160, fiche 18051) : 902 (envoi dematerialise) hors INPI ;
    /// pour l'INPI, 801 si le greffe edite le courrier de validation (<paramref name="courrierInpi"/>), sinon aucune.
    /// Le RAPPORT RELATIF A L'IMPOT SUR LES BENEFICES (<paramref name="rimpo"/>, WI 1156, ETP_DEPOT.cs:1169-1177) : le titre 26-RIMPO porte le depot
    /// a la place de 21-RCDAS, et la taxe BODACC 836 hors titre (<paramref name="taxeBodacc"/> : TaxeBodaccInpi.IsAFacturer, WI 2439) ; ni 21-140
    /// ni la lettre « Publication au BODACC » (:1206).
    /// </summary>
    private static async Task<List<FacturationV2.ArticleDemande>> ArticlesAsync(GesteEnCours geste, DepotsRcsV2.EntiteRcs e, bool gratuit, bool bodacc,
        bool rimpo, bool taxeBodacc, Circuit circuit, bool courrierInpi, CancellationToken ct)
    {
        var commentaire = $"{e.Numero} {SansCivilite(e.Designation)}";
        var articles = new List<FacturationV2.ArticleDemande> { new(rimpo ? "26-RIMPO" : "21-RCDAS", 1, commentaire) };
        if (rimpo && taxeBodacc) articles.Add(new("836", 1));
        if (!circuit.Demat || circuit.Inpi && courrierInpi) articles.Add(new("801", 1));
        else if (!circuit.Inpi) articles.Add(new("902", 1));
        if (bodacc) articles.AddRange([new("21-140", 1), new("801", 1, "Publication au BODACC")]);
        if (e.EstDossier && e.Eirl)
        {
            if (e.TypeRcs is "I1" or "I2") articles.Add(new("252", 1));
            else if (e.TypeRcs is "A1" or "A2") articles.Add(new("232", 1));
            else if (e.TypeRcs == "AC") articles.Add(new("242", 1));
        }
        else if (!gratuit && !circuit.Inpi && !await FacturationV2.PapeeteAsync(geste, ct)) articles.Add(new("822", 1));
        return articles;
    }

    /// <summary>DesignationSansCivilite (DossierRCS.cs:606-620) : la designation sans la civilite abregee d'une personne physique en tete
    /// (« M., Mme, Mlle ou Me »). Le DASBEN la prend aussi (_commentaireArticle, PROC_DASBEN.cs:125-133).</summary>
    internal static string SansCivilite(string designation)
        => designation.Split(' ', 2) is [var civilite, var reste] && civilite is "M." or "Mme" or "MME" or "Mlle" or "MLLE" or "Melle" or "Me" ? reste : designation;

    /// <summary>
    /// Le depot gratuit d'office (_GestionDepotInpiGratuit, ETP_DEPOT.cs:846-862) : un evenement NANT, NANTD, MNP ou DAP, ou une immatriculation
    /// (R_CODEEVENEM_TYPE_INS_RCS « I ») de motif C, E ou vide.
    /// </summary>
    private static async Task<bool> GratuitInpiAsync(GesteEnCours geste, IEnumerable<DepotsRcsV2.EvenementDepose> evenements, CancellationToken ct)
    {
        if (evenements.Any(e => CodesInpiGratuit.Contains(e.Code))) return true;
        if (!await DemandeClotureeV2.ColonneAsync(geste, "rcs.TypeEvenementRegistre", "TypeInscription", ct)
            || !await DemandeClotureeV2.ColonneAsync(geste, "rcs.TypeEvenementRegistre", "MotifImmatriculation", ct))
            return false;
        foreach (var e in evenements)
        {
            await using var r = await geste.LireAsync("""
                SELECT 1 FROM rcs.TypeEvenementRegistre WHERE Code = @c AND TypeInscription = 'I'
                       AND ISNULL(MotifImmatriculation, '') IN ('C', 'E', '')
                """, ct, new SqlParameter("@c", e.Code));
            if (await r.ReadAsync(ct)) return true;
        }
        return false;
    }

    /// <summary>
    /// Le code est-il dans la liste de l'etape (OPE_EVENEMENT.FiltrerComboEvenement, OPE_EVENEMENT.cs:120-131) : il existe, utilisable en saisie ;
    /// pour un dossier, de son type RCS et compatible DACT (autre que DCA pour A1, A2). Rend le refus, ou null. Une colonne absente de la base
    /// ne filtre pas.
    /// </summary>
    private static async Task<string?> CodeUtilisableAsync(GesteEnCours geste, string code, DepotsRcsV2.EntiteRcs? entite, CancellationToken ct)
    {
        if (!await DepotsRcsV2.CodeEvenementExisteAsync(geste, code, ct)) return $"Code de l'évènement inconnu dans la base du greffe : « {code} ».";
        var colonnes = await EditionsV2.ColonnesAsync(geste, "rcs.TypeEvenementRegistre", ct);
        var filtres = new List<string>();
        if (colonnes.Contains("EstActif")) filtres.Add("ISNULL(EstActif, 0) = 1");
        if (entite is { EstDossier: true } d)
        {
            if (colonnes.Contains("TypesRcs")) filtres.Add("ISNULL(TypesRcs, '') LIKE '%' + @t + '%'");
            if (colonnes.Contains("ActivitesCompatibles"))
                filtres.Add(d.TypeRcs is "A1" or "A2" ? "ISNULL(ActivitesCompatibles, '') <> 'DCA'" : "ISNULL(ActivitesCompatibles, '') LIKE '%DACT%'");
        }
        if (filtres.Count == 0) return null;
        await using var r = await geste.LireAsync($"SELECT 1 FROM rcs.TypeEvenementRegistre WHERE Code = @c AND {string.Join(" AND ", filtres)}", ct,
            new SqlParameter("@c", code), new SqlParameter("@t", entite?.TypeRcs ?? ""));
        return await r.ReadAsync(ct) ? null
            : $"Le code « {code} » n'est pas proposé pour ce dépôt (utilisable en saisie, du type RCS {entite?.TypeRcs}, compatible avec l'activité du dossier).";
    }

    /// <summary>L'exercice NON depose du dossier clos a la date <paramref name="cloture"/> (la grille des exercices non deposes, ETP_DEPOT.cs:776).</summary>
    private static async Task<ExerciceLu?> ExerciceNonDeposeAsync(GesteEnCours geste, int dossier, DateTime cloture, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT TOP (1) Id AS EXRCC_ID_EXRCC, DateCloture AS EXRCC_DATE_CLOTURE, ISNULL(TypeExercice, '') AS Type,
                   CONVERT(bit, ISNULL(EstClotureDerogatoire, 0)) AS Derogation
            FROM rcs.Exercice WITH (UPDLOCK) WHERE IdDossier = @d AND DateCloture = @c AND ISNULL(EstDepose, 0) = 0
            ORDER BY Id
            """, ct, new SqlParameter("@d", dossier), new SqlParameter("@c", cloture.Date));
        return await r.ReadAsync(ct) ? new ExerciceLu(r.GetInt32(0), r.GetDateTime(1).Date, FormeLigne.Texte(r, "Type"), r["Derogation"] is true) : null;
    }

    /// <summary>
    /// ECRIT l'exercice que le code modifie (Exercice.Sauve, ETP_DEPOT.cs:423-428) : la case de non-approbation (NACO) ; la date de cloture
    /// modifiee, ses limites (+6 mois d'AGO, +8 mois de depot : FT 16700, ETP_DEPOT.cs:805-808), derogatoire type 3 pour PEXE et PEEXE
    /// (:786-799) ; l'exercice neuf de la grille (type 2, etat DCA 00, etat info 1, ETP_DEPOT.cs:778-781). Rend son id et sa trace.
    /// </summary>
    private static async Task<(int Id, TraceGeste Trace)> EcrireExerciceAsync(GesteEnCours geste, DepotsRcsV2.EntiteRcs dossier, string code,
        ExerciceLu? exercice, DateTime? cloture, DateTime? nouvelle, bool nonApprobation, CancellationToken ct)
    {
        var colonnes = await EditionsV2.ColonnesAsync(geste, "rcs.Exercice", ct);
        var date = nouvelle ?? exercice?.Cloture ?? cloture!.Value;
        var modifiee = nouvelle is { } n && n != (exercice?.Cloture ?? cloture);
        var derogatoire = modifiee && code is "PEXE" or "PEEXE";
        var valeurs = new Dictionary<string, object?>();
        if (modifiee)
        {
            valeurs["DateCloture"] = date;
            valeurs["DateLimiteAssemblee"] = date.AddMonths(6);
            valeurs["DateLimiteDepot"] = date.AddMonths(8);
        }
        if (derogatoire) { valeurs["EstClotureDerogatoire"] = true; valeurs["TypeExercice"] = "3"; }
        if (code == "NACO") valeurs["EstNonApprouve"] = nonApprobation;
        var objet = $"l'exercice clos le {date:dd/MM/yyyy} du dossier {FormeLigne.NumeroGestion(dossier.Numero)}";
        var apres = valeurs.ToDictionary(v => v.Key.Replace("EXRCC_", "", StringComparison.Ordinal),
            v => v.Value switch { DateTime d => d.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture), bool b => b ? "oui" : "non", _ => v.Value?.ToString() ?? "" });
        if (exercice is null)
        {
            valeurs["IdDossier"] = dossier.Id;
            valeurs["DateCloture"] = date;
            valeurs["Ordre"] = (short)1;
            valeurs.TryAdd("TypeExercice", "2");
            valeurs["EtatDca"] = "00";
            valeurs["EstDepose"] = false;
            var id = await geste.InsererAsync("rcs.Exercice", "Id",
                valeurs.Where(v => colonnes.Contains(v.Key)).ToDictionary(v => v.Key, v => v.Value), ct);
            return (id, new TraceGeste("dossier", objet, id.ToString(CultureInfo.InvariantCulture), "a cree", null, apres));
        }
        var aEcrire = valeurs.Where(v => colonnes.Contains(v.Key)).ToList();
        if (aEcrire.Count > 0)
            await geste.EcrireAsync($"UPDATE rcs.Exercice SET {string.Join(", ", aEcrire.Select((v, i) => $"{v.Key} = @v{i}"))} WHERE Id = @id", ct,
                [.. aEcrire.Select((v, i) => new SqlParameter($"@v{i}", v.Value ?? DBNull.Value)), new SqlParameter("@id", exercice.Id)]);
        return (exercice.Id, new TraceGeste("dossier", objet, exercice.Id.ToString(CultureInfo.InvariantCulture), "a modifie",
            new Dictionary<string, string> { ["DATE_CLOTURE"] = exercice.Cloture.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) }, apres));
    }

    private static async Task<(string Numero, int Affaire, int Action)> DemandeAsync(GesteEnCours geste, int idDemande, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT NumeroDemande AS DMND_NUM_DEMANDE, IdAffaire AS DMND_ID_AFFRE, IdAction AS DMND_ID_ACTRC FROM rcs.DemandeLiee WHERE Id = @id", ct,
            new SqlParameter("@id", idDemande));
        await r.ReadAsync(ct);
        return (r.GetString(0).Trim(), r.GetInt32(1), r.GetInt32(2));
    }

    // ------------------------------------------------------------ LE REFUS ET LA RECLAMATION

    /// <summary>Le destinataire d'une lettre non facturee : le client saisi dans l'etape « Facturation » (son abrege), sinon aucun (document
    /// interne, comme une edition de RIG v2 sans client d'expedition).</summary>
    internal static async Task<EditionsRcsV2.Destinataire?> ClientSaisiAsync(GesteEnCours geste, string champ, CancellationToken ct)
    {
        if (Saisi(geste, FacturationV2.Etape, champ) is not { Length: > 0 } abrege) return null;
        int id;
        await using (var r = await geste.LireAsync("SELECT TOP (1) Id FROM fac.ClientNomme WHERE Abrege = @a ORDER BY Id", ct, new SqlParameter("@a", abrege)))
        {
            if (!await r.ReadAsync(ct)) return null;
            id = r.GetInt32(0);
        }
        return await EditionsRcsV2.DestinataireAsync(geste, id, null, ct);
    }

    private static async Task<IssueGeste> RefuserOuReclamerAsync(GesteEnCours geste, DepotsRcsV2.EntiteRcs entite, DateTime dateArrivee, bool refus,
        ReclamationRefusV2.MotifSaisi motif, IReadOnlyList<ReclamationRefusV2.MotifSaisi> autresMotifs, DemandeReprise? reprise, DateTime? reception, bool tarifer, CancellationToken ct)
    {
        var etat = refus ? "O" : "N";
        var circuit = DematDe(reprise);
        // Les frais de reclamation envoyes a l'INPI (OPE_EVT_ATTENDU.cs:40-64, OPE_EVT_ATTENDU_DETAIL.cs:93-98 : la zone est commune a DCA et DAS).
        var (fraisInpi, refusFrais) = await EcrivainComptesAnnuels.FraisInpiAsync(geste, circuit.Inpi, ct);
        if (refusFrais is not null) return IssueGeste.Refuser(IssueGeste.Champ(EtapeDecision, EcrivainComptesAnnuels.ChampFrais, refusFrais));
        // L'envoi en recommande (PROC_DAS.IsRefusLrar / IsReclamationLrar, PROC_DAS.cs:152-162 : DAS_REFUS_LRAR, DAS_RECLAM_LRAR).
        var lrar = await FacturationV2.ReglageAsync(geste, refus ? "DAS_REFUS_LRAR" : "DAS_RECLAM_LRAR", ct) == "1";
        // Le refus facture (DAS_GENERE_FACTURE_REFUS) : 21-RCDASRET et sa lettre (_GetArticlesRefusDAS, PROC_DAS.cs:850-862) -- 806 en
        // recommande, 801 sinon, aucune pour un flux EDI (ToolsRcs.GetArticlesPostaux, Rig_Etape_Dossier_Rcs\ToolsRcs.cs:157-164) --,
        // controles avant toute ecriture.
        var facturer = refus && await FacturationV2.ReglageAsync(geste, "DAS_GENERE_FACTURE_REFUS", ct) == "1";
        // « Tarifer » n'a de sens qu'avec le tableau de facturation du refus facture (MetierFacture = _IsFacturerRefus, PROC_DAS.cs:186-189).
        if (tarifer && !facturer)
            return FacturationV2.Erreur(FacturationV2.ChampModeFacturation, refus
                ? "Le greffe ne facture pas les refus de dépôt d'actes (DAS_GENERE_FACTURE_REFUS) : il n'y a rien à tarifer ; videz « Mode de facturation »."
                : "Une réclamation n'a pas de facturation : il n'y a rien à tarifer ; videz « Mode de facturation ».");
        FacturationV2.Preparation? facturation = null;
        var payeur = reprise is { Demat: true } ? await FluxDepotDcaV2.PayeurDepotActesAsync(geste, reprise.Id, ct) : null;
        // Le courriel au deposant (PROC_DAS.cs:1131-1146) : une reclamation de l'INPI ; un refus, si le greffe refuse par courriel.
        var courriel = !refus ? circuit.Inpi ? await FluxDepotDcaV2.ModeleAsync(geste, "INPI_MODELE_EMAIL_DAS_RECLA", ct) : null
            : await FacturationV2.ReglageAsync(geste, circuit.Inpi ? "DAS_REFUS_MAIL_INPI" : "DAS_REFUS_MAIL", ct) == "1" ? await FluxDepotDcaV2.ModeleAsync(geste, "INPI_MODELE_EMAIL_DAS_REFUS", ct) : null;
        if (facturer)
        {
            List<FacturationV2.ArticleDemande> articles = [new("21-RCDASRET", 1, entite.Designation)];
            if (!(circuit.Demat && circuit.Edi)) articles.Add(new(lrar ? "806" : "801", 1));
            // PROC_DAS.DoGenererLesArticles (PROC_DAS.cs:953-962) : les frais des cases d'abord -- dont les reclamations non facturees de la
            // demande reprise, cochees d'office (:927) --, PUIS ceux du refus (RIG_DEV, refus D2607700078, facture 26-018282 : 26-RCDASREJ
            // « le 18/03/2026 », puis 26-RCDASRET et sa lettre).
            var (prep, refusFacturation) = await FacturationV2.PreparerAsync(geste, entite, CodeProcessus, [], dateArrivee, circuit.Inpi, ct,
                idDemandeEnCours: reprise?.Id, apresFrais: articles, demat: circuit.Demat, edi: circuit.Edi, clientPropose: await EcrivainComptesAnnuels.ClientDuFluxAsync(geste, payeur, ct));
            if (prep is null) return refusFacturation!;
            facturation = prep;
        }
        // Sans facture, la lettre part au client que l'etape « Facturation » propose (this.facture.clientexpe) : saisi, payeur du flux, dernier depot, siege, dirigeant.
        // Aucun : le refus s'enregistre quand meme, sa lettre sans destinataire.
        var (client, expeditionChoisie) = (facturation?.Client, facturation?.Expedition);
        if (facturation is null)
        {
            (client, expeditionChoisie, var sansClient) = await FacturationV2.ClientsAsync(geste, entite, CodeProcessus, ct, await EcrivainComptesAnnuels.ClientDuFluxAsync(geste, payeur, ct), demat: circuit.Demat);
            if (client is null && Saisi(geste, FacturationV2.Etape, FacturationV2.ChampClient).Length > 0) return sansClient!;
        }
        // La lettre (PROC_DAS._DoGenererLesEditions, PROC_DAS.cs:1012-1099) : de refus LOT2_ARECLARET_24, _23 apres une reclamation, suffixee
        // _DEMAT pour une demande de l'INPI hors recommande (:1031) ; de reclamation LOT2_RECLAM_RCS, non imprimee si
        // DEMAT_EDITER_COURRIER_RECLAMATION vaut 0 ; differees en dematerialise hors recommande si DAS_COURRIER_REFUS_DIFFERE vaut 1 (et, pour la
        // reclamation, si le courrier s'edite : :1020, :1086-1087) ; un flux EDI hors INPI n'imprime rien (PROC_DAS.cs:1201-1205). La facture
        // d'une demande de l'INPI hors recommande : DCA_FACTURE_DCA_DEMAT (:1044-1048).
        var differeDemat = !lrar && circuit.Demat && await FacturationV2.ReglageAsync(geste, "DAS_COURRIER_REFUS_DIFFERE", ct) == "1";
        var editerReclamation = await FacturationV2.ReglageAsync(geste, "DEMAT_EDITER_COURRIER_RECLAMATION", ct);
        var type = differeDemat && (refus || editerReclamation == "1") ? EditionsRcsV2.TypeEdition.Differe : EditionsRcsV2.TypeEdition.Immediat;
        var demat = circuit.Inpi && !lrar ? "_DEMAT" : "";
        var lettre = refus ? (reprise?.Reclamee == true ? "LOT2_ARECLARET_23" : "LOT2_ARECLARET_24") + demat : "LOT2_RECLAM_RCS";
        var factureEdition = $"DCA_FACTURE_DCA{demat}";
        bool? parEdi = circuit.Edi && !circuit.Inpi ? false : null;
        bool? impressionLettre = !refus && editerReclamation == "0" ? false : parEdi;
        var caseLettre = refus ? SansLettreRefus : SansLettreReclamation;
        var prevues = new List<EditionsRcsV2.EditionPrevue> { new(caseLettre, lettre, 0, type, " ", null) };
        // La facture du refus, sauf en « Tarifer » (PROC_DAS.cs:1052 : TarifOuFact == "F").
        if (facturer && !tarifer) prevues.Add(new(SansFacture, factureEdition, 0, type, " ", null));
        // La lettre recommandee (_DoAddDemandeEditionLrar, PROC_DAS.cs:1148-1182) : l'edition JLRAR et sa LETTRE_RECOMMANDEE ; la base doit
        // porter la table, controle avant toute ecriture (la case « Sans lettre recommandée » enregistre le refus sans elle).
        if (lrar) prevues.Add(new(SansLettreRecommandee, Recommande, 0, EditionsRcsV2.TypeEdition.Immediat, " ", null));
        var (parametres, refusEdition) = await EditionsRcsV2.ParametresAsync(geste, EditionsRcsV2.Retenues(geste, prevues), ct);
        if (parametres is null) return refusEdition!;
        if (lrar && parametres.ContainsKey(Recommande) && (await EditionsV2.ColonnesAsync(geste, "v2.LETTRE_RECOMMANDEE", ct)).Count == 0)
            return IssueGeste.Refuser(IssueGeste.Champ(EditionsRcsV2.Etape, SansLettreRecommandee,
                $"La base du greffe n'a pas la table des lettres recommandées (LETTRE_RECOMMANDEE) : l'envoi en recommandé ne peut pas être posé. Cochez « {SansLettreRecommandee} » pour enregistrer sans elle."));

        // L'action sans depot ; la demande reprise (flux ou reclamation) est cloturee au lieu d'en creer une (ETP_DEPOT.cs:357-362).
        var (action, refusAction) = await DepotsRcsV2.EcrireSansDepotAsync(geste, CodeProcessus, entite, dateArrivee, etat, ct, reprise?.Id);
        if (action is null) return IssueGeste.Refuser(refusAction!);

        // L'evenement attendu RINFO de la demande (TypeEvenement « RINFO » de PROC_DAS.DoInitObject, PROC_DAS.cs:381), son detail et son motif
        // (ReclamationRefusV2.EcrireAsync : apres une reclamation, la date de reception sur son detail) ; au refus, l'evenement attendu
        // RETOURNER (OPE_EVT_ATTENDU.DoAfterSauve, OPE_EVT_ATTENDU.cs:74-82 ; RIG_DEV, refus D2607700078 : RINFO 278385 et RETOURNER 278473).
        await ReclamationRefusV2.EcrireAsync(geste, action.IdDemande, "RINFO", etat, motif, reception, ct, fraisInpi, autresMotifs);
        if (refus) await ReclamationRefusV2.RetournerAsync(geste, action.IdDemande, geste.Maintenant, ct);

        // La facture du refus, sinon la ligne a facturer plus tard (ETP_DEPOT.cs:366-401 : envoi « D » d'un flux EDI, sinon lettre simple).
        FacturationV2.Facturation? facture = null;
        FacturationV2.Tarification? tarification = null;
        int? idClientCree = null;
        var modeEnvoi = circuit.Demat && circuit.Edi ? "D" : lrar ? "LRAR" : "LS";
        if (facturation is not null && tarifer)
            (tarification, idClientCree) = await FacturationV2.TarifierAsync(geste, facturation,
                new FacturationV2.DemandeAFacturer(action.IdDemande, action.NumeroDemande, action.IdAffaire), ct);
        else if (facturation is not null)
        {
            (facture, idClientCree, var refusFacture) = await FacturationV2.EcrireAsync(geste, facturation,
                new FacturationV2.DemandeAFacturer(action.IdDemande, action.NumeroDemande, action.IdAffaire), ct);
            if (facture is null) return IssueGeste.Refuser(refusFacture!);
            await geste.EcrireAsync("UPDATE rcs.Demande SET EstFacturee = 1 WHERE Id = @id", ct, new SqlParameter("@id", action.IdDemande));
        }
        else
            await ReclamationRefusV2.AFacturerAsync(geste, entite, action.IdDemande, null, CodeProcessus, etat, modeEnvoi, ct);

        // Les editions, au client d'expedition (le client facture sans facture : celui que la facturation propose) ; la file differee comme a
        // la validation. Le demandeur (EXPRIMER) porte ce client : les 330 refus et reclamations de RIG_DEV depuis 2025 l'ont tous.
        int? idClient = facture?.Facture.Client ?? facturation?.Client.Id ?? idClientCree;
        if (idClient is null && client is not null)
        {
            (idClient, var cree) = await FacturationV2.ClientAsync(geste, client, ct);
            if (cree is not null) idClientCree = idClient;
        }
        var interlocuteur = client is null ? null : await EcrivainComptesAnnuels.InterlocuteurDuFluxAsync(geste, payeur, client, facturation?.Interlocuteur, reprise?.Reclamee == true, ct);
        if (idClient is { } demandeur) await FluxDepotDcaV2.ExprimerAsync(geste, action.IdDemande, demandeur, interlocuteur, ct);
        var destinataire = idClient is not { } facturee ? null
            : EcrivainComptesAnnuels.CourrielDuFlux(geste, payeur, client!, await EditionsRcsV2.DestinataireAsync(geste, facturee, null, ct));
        var expedition = expeditionChoisie?.Id is { } idExpedition && idExpedition != idClient
            ? await EditionsRcsV2.DestinataireAsync(geste, idExpedition, null, ct) : destinataire;
        var aEcrire = new List<EditionsRcsV2.EditionPrevue>
            { new(caseLettre, lettre, action.IdDemande, type, " ", expedition) { Imprimer = impressionLettre } };
        if (facture is not null) aEcrire.Add(new(SansFacture, factureEdition, action.IdDemande, type, " ", destinataire) { Imprimer = parEdi });
        // La lettre recommandee, apres la lettre (PROC_DAS.cs:1036-1040, :1104-1108), au client d'expedition s'il a une adresse par defaut
        // (client.GetPremiereAdresseParDefaut, PROC_DAS.cs:1151-1152 : sans elle RIG v2 n'en pose pas, le message le dit).
        var sansAdresse = false;
        if (lrar && parametres.ContainsKey(Recommande))
        {
            if (expedition?.IdAdresse is { } adresse)
                aEcrire.Insert(1, await RecommandeeAsync(geste, entite, action.IdDemande, expedition, adresse, ct));
            else sansAdresse = true;
        }
        var file = type == EditionsRcsV2.TypeEdition.Differe
            ? EditionsRcsV2.FileDifferee(await FacturationV2.ReglageAsync(geste, "DAS_EDITION", ct), expedition) : "";
        var editions = await EditionsRcsV2.EcrireAsync(geste, entite, [.. EditionsRcsV2.Retenues(geste, aEcrire)], parametres, file, ct);
        var deposants = courriel is null ? [] : await FluxDepotDcaV2.PreparerCourrielAsync(geste, [.. editions.Select(e => e.Id)], courriel, ct);

        var quoi = refus ? "Refus" : "Réclamation";
        var origine = reprise is null ? "" : $" (demande {reprise.Numero}{(reprise.Demat ? $", flux {reprise.Emetteur}" : "")}" +
                                             (reception is { } r ? $", réponse reçue le {r:dd/MM/yyyy})" : ")");
        var message = $"{quoi} du dépôt enregistré dans la base du greffe pour {entite.Designation} ({entite.Numero}){origine}, arrivée {action.NumeroArrivee}, " +
                      $"motif {string.Join(", ", autresMotifs.Prepend(motif).Select(m => m.Code))} ; " + (facture is not null ? facture.Message() : tarification is not null ? tarification.Message()
                          : $"frais à facturer au prochain dépôt ({(modeEnvoi switch { "D" => "envoi dématérialisé", "LRAR" => "lettre recommandée", _ => "lettre simple" })})") +
                      $" ; {EditionsRcsV2.Message(editions)}{EcrivainComptesAnnuels.CourrielPrepare(deposants)}" +
                      (editions.FirstOrDefault(e => e.Recommandee) is { } lr
                          ? lr.NumeroLrar is { } n ? $" ; lettre recommandée n° {n}" : " ; lettre recommandée sans numéro (la numérotation LRARN n'en a pas donné)" : "") +
                      (sansAdresse ? " ; lettre recommandée non posée : le client d'expédition n'a pas d'adresse par défaut (RIG v2 n'en pose pas non plus)" : "") + ".";
        var traces = new List<TraceGeste>
        {
            new("dossier", $"{(refus ? "le refus" : "la réclamation")} du dépôt d'actes de {entite.Numero}", action.IdAction.ToString(CultureInfo.InvariantCulture),
                "a cree", null, new Dictionary<string, string> { ["Arrivée"] = action.NumeroArrivee, ["État"] = etat, ["Motif"] = motif.Code, ["Demande"] = action.NumeroDemande }),
        };
        if (facture is not null) traces.AddRange(facture.Traces(idClientCree));
        if (tarification is not null) traces.AddRange(tarification.Traces(idClientCree));
        traces.AddRange(EditionsRcsV2.Traces(editions));
        return IssueGeste.Ecrit(message, [action.IdDemande.ToString(CultureInfo.InvariantCulture)], [.. traces]);
    }

    /// <summary>
    /// L'edition JLRAR et sa LETTRE RECOMMANDEE d'un refus ou d'une reclamation envoye en recommande (_DoAddDemandeEditionLrar,
    /// PROC_DAS.cs:1148-1182) : l'edition au client d'expedition (sa designation en libelle de source et en destinataire, son adresse par
    /// defaut), de source la DEMANDE (:1171-1172) ; la lettre (LettreRecommandee.CreateAndInsertLettreRecommandee, RigMetier Edition
    /// LettreRecommandee.cs:41-47 : LTREC_LETTRE) du dossier par son id et son numero de gestion -- ou du non-inscrit (:1157-1162) --, du jour,
    /// avec accuse de reception, references 2 « Surveillance », taux R1, la demande, l'adresse par defaut du client et sa designation sur 70
    /// caracteres (:1163-1169). Son numero : celui que l'edition tire a sa creation (EditionsRcsV2.NumeroLrarAsync, DemandeEdition.cs:1145-1149,
    /// recopie dans la lettre :1316-1321) ; le numero que _DoAddDemandeEditionLrar tire d'abord (Numerotation.GenererLR(true), :1164) est
    /// ecrase par celui-la : RIG v2 consomme deux numeros LRARN par lettre, la V3 aussi.
    /// </summary>
    private static async Task<EditionsRcsV2.EditionPrevue> RecommandeeAsync(GesteEnCours geste, DepotsRcsV2.EntiteRcs entite, int idDemande,
        EditionsRcsV2.Destinataire expedition, int adresse, CancellationToken ct)
    {
        await geste.AttribuerNumeroAsync(new DemandeNumero("LRARN", NumerosSpeciaux.AnneeLettresRecommandees), ct);
        var designation = expedition.Designation.Length > 70 ? expedition.Designation[..70] : expedition.Designation;
        var lettre = new Dictionary<string, object?>
        {
            [entite.EstDossier ? "LTREC_ID_DSRCS" : "LTREC_ID_NINSC"] = entite.Id, ["LTREC_REFERENCES_1"] = entite.Numero,
            ["LTREC_DATE"] = geste.Maintenant.Date, ["LTREC_AVEC_ACCUSE_RECEPTION"] = true, ["LTREC_REFERENCES_2"] = "Surveillance",
            ["LTREC_TAUX_RECOMMANDATION"] = "R1", ["LTREC_LETTRE"] = true, ["LTREC_ID_DMND"] = idDemande, ["LTREC_ID_ADRBS"] = adresse,
            ["LTREC_DENOMINATION"] = designation,
        };
        return new(SansLettreRecommandee, Recommande, idDemande, EditionsRcsV2.TypeEdition.Immediat, expedition.Designation, expedition)
            { SourceDemande = true, LettreRecommandee = lettre };
    }

    /// <summary>Le dépôt annonce un rapport pays par pays sans sa pièce PJ_253 (WI 1156, PROC_DAS.cs:655-662) ; la réponse de l'INPI est gardée en XML dans DMTDAS_XML_TECHNIQUE.</summary>
    private static async Task<bool> RapportFiscalSansPieceAsync(GesteEnCours geste, int demande, CancellationToken ct)
    {
        await using (var r = await geste.LireAsync("SELECT 1 FROM v2.DEMAT_DAS WHERE DMTDAS_ID_DMND = @d AND DMTDAS_XML_TECHNIQUE LIKE '%<isCountryByCountryReport>true<%'", ct, new SqlParameter("@d", demande)))
            if (!await r.ReadAsync(ct)) return false;
        await using var p = await geste.LireAsync("""
            SELECT 1 FROM v2.DEMAT_CREFO_PJ AS p JOIN v2.DEMAT_DAS AS x ON x.DMTDAS_ID_DMTDAS = p.DMCOPJ_ID_DMTDAS
            WHERE x.DMTDAS_ID_DMND = @d AND p.DMCOPJ_SUPPRIME = 0 AND p.DMCOPJ_TYPE_PJ_CREFO = 'PJ_253'
            """, ct, new SqlParameter("@d", demande));
        return !await p.ReadAsync(ct);
    }

    /// <summary>
    /// La demande DAS reprise par son numero (PROC_DAS._ChargerDonnees, PROC_DAS.cs:458-496) : en reclamation (N), ou qualifiee (Q) avec le
    /// flux DEMAT_DAS que son service a pose (DematDAS.GetDematDASBy, :476) ; son evenement attendu RINFO et s'il porte deja une reclamation
    /// (un detail N). Null : aucune. Sans table DEMAT_DAS, seules les reclamations.
    /// </summary>
    private static async Task<DemandeReprise?> DemandeRepriseAsync(GesteEnCours geste, string numero, CancellationToken ct)
    {
        var flux = await DemandeClotureeV2.TableAsync(geste, "v2.DEMAT_DAS", ct);
        DemandeReprise lue;
        await using (var r = await geste.LireAsync(flux
            ? """
              SELECT TOP (1) d.Id, d.NumeroDemande, d.Etat, d.IdDossier, d.IdNonInscrit, x.DMTDAS_CODE_EMETTEUR, x.DMTDAS_DATE_CREATION
              FROM rcs.DemandeLiee AS d WITH (UPDLOCK) LEFT JOIN v2.DEMAT_DAS AS x ON x.DMTDAS_ID_DMND = d.Id
              WHERE d.NumeroDemande = @n AND d.CodeFonction = 'DAS'
                    AND (d.Etat = 'N' OR d.Etat = 'Q' AND x.DMTDAS_ID_DMTDAS IS NOT NULL)
              ORDER BY x.DMTDAS_ID_DMTDAS DESC
              """
            : """
              SELECT TOP (1) d.Id, d.NumeroDemande, d.Etat, d.IdDossier, d.IdNonInscrit, CONVERT(varchar(20), NULL), CONVERT(datetime, NULL)
              FROM rcs.DemandeLiee AS d WITH (UPDLOCK) WHERE d.NumeroDemande = @n AND d.CodeFonction = 'DAS' AND d.Etat = 'N'
              """, ct, new SqlParameter("@n", numero)))
        {
            if (!await r.ReadAsync(ct)) return null;
            int? Id(int i) => r.IsDBNull(i) ? null : Convert.ToInt32(r.GetValue(i), CultureInfo.InvariantCulture);
            lue = new DemandeReprise(r.GetInt32(0), r.GetString(1).Trim(), r.GetString(2).Trim(), Id(3), Id(4),
                r.IsDBNull(5) ? null : r.GetString(5).Trim(), r.IsDBNull(6) ? null : r.GetDateTime(6).Date, null, false);
        }
        if (await ReclamationRefusV2.EvenementAsync(geste, lue.Id, "RINFO", ct) is not { } evenement) return lue;
        await using var d = await geste.LireAsync("SELECT 1 FROM rcs.ReclamationSuite WHERE IdReclamation = @e AND EtatDemande = 'N'", ct,
            new SqlParameter("@e", evenement));
        return lue with { Evenement = evenement, Reclamee = await d.ReadAsync(ct) };
    }
}
