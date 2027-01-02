using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;
using static RigV3.Serveur.Socle.EcransGeneres.CreationV2;
using static RigV3.Serveur.Socle.EcransGeneres.DirigeantsV2;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Modification d'une société » (PROC_MB1) : « Valider la modification » d'une société commerciale immatriculée à titre principal (processus
/// MB1 de RIG v2, MODELE_PROCESSUS 1181 « Modification société commerciale principale ») DEPUIS UNE DEMANDE REÇUE (guichet ou guichet unique) ;
/// la réclamation, la mise en attente et le refus de cette demande. Mode d'emploi des écrivains : EcrivainEcran.cs. Plan-0b5d53ce, lot 32
/// (07/12/2026 : DSTE, TSSEP, CAPI) et lot 44 (09/12/2026 : DOMID, CESM, DISS et le dirigeant qui change de fonction ; 10/12/2026 : DENO).
///
/// SOURCE (ancien RIG) : le MODÈLE du processus MB1 du moteur VB6, 44 étapes (extrait RIG_DEV du chef conv-687, etapes-processus-1181-964-875.txt :
/// E_RCS, 1GDMN1, 1CLIENTN, 1RMABCD, 2RDAS, 2RACT, 2RIPM_1, 2RDIR_S1, BEEFFECTIF, ETB_SIEGE, 2RMOB_1, RM0, 4R1, 4RBOD, 4RLRAR, 5RCR_1, 9RMJ21,
/// RCSMOPMP22, REJETRCS, RCSMOPMR22, FactuBE…) ; l'annonce BODACC de D:\RigApplication\Source\VB6\Bin Ult\ULT_CPETIOT\ULT_GERBODIMR.cls (CAPI
/// :753-760, TSSEP :850-858, DSTE :951-971 ; BodaccCapital :1950-2010, BodaccTransfertSiege :2296-2314, BodaccDirigeant :2350-2436,
/// BodaccDirigeantPP :2450-2531) ; et ce qu'une MB1 VALIDÉE a écrit dans RIG_DEV, table par table (lu le 07/12/2026, SELECT seul) : DSTE
/// D2608301583 (demande 7030115, action 1549904), TSSEP D2604900963 (6990824, action 1542442), CAPI D2605101633 (6994912, action 1543005),
/// DSTE avec départ et arrivée de l'action 1537853. Le DÉCOMPTE des évènements des 11 597 MB1 validées depuis 2025 est en tête du NON REPRIS.
/// LOT 44 : ULT_GERBODIMR.cls (DescriptifBodacc CESM :611, DISS :615 ; CESM :806-815, BodaccCessation :2072-2087 : publiée si DATE_CESSATION,
/// avec le capital, PublierCapital :3021-3069 ; DISS :891-901, BodaccDissolution :2116-2134 : publiée si DATE_DISSOLUTION, puis les dirigeants
/// modifiés ; « Modification de l'administration. » une seule fois, :2424-2427) ; modFctBodacc.bas:1130-1139 (PaysCEE : le capital n'est pas
/// publié pour un siège dans un autre pays de la CEE) ; ULT_EHEURTIER\ULT_EHEURTIER_SURV\ULT_R0MOBDIFFU.cls:43-52 (la mention est diffusable
/// au Kbis et à l'historique selon CODE_MENTION) ; DOMID n'a pas de type BODACC dans CODE_EVENEMENT_RCS (aucune annonce : 0 sur 381). Et les
/// MB1 VALIDÉES de RIG_DEV relevées par le chef conv-687 le 09/12/2026 (SELECT seul : chef687-rigdev\lot44-mb1.txt et lot44-mb1-b.txt) : DOMID
/// D2608201517 (action 1549633), CESM D2607601747 (1548406) et D2606500664 (1546064, annonce 742353), DISS D2521300943 (1496229, annonce
/// 717083), DISS+DSTE D2606100800 (1544799, annonce 741424), CESM+DISS+DSTE D2607200294 (1547695, annonce 743457).
/// DENO (10/12/2026) : ULT_GERBODIMR.cls (PublierCodeEvenement DENO :665-673 ; BodaccDeno :1676-1700 : publiée si INSCRIT_PM.DENOMINATION_USAGE
/// change, la nouvelle dénomination dans l'annonce et « Modification de la dénomination. » au descriptif) ; les DENO seuls de RIG_DEV relevés
/// par le chef conv-687 le 10/12/2026 (SELECT seul : chef687-rigdev\lot44-deno.txt) : D2604700617 (action 1541932, annonce 742313, « ROSIN
/// GROUPE » -> « ROSIN GROUP »), D2604300395 (1541330, annonce 741895), D2603701519 (1540171, annonce 740442), et D2628600015 (1550543, sans
/// annonce) de lot44-mb1.txt. La fiche ENTREPRISE suit la nouvelle dénomination dans les 46 DENO seuls (D1) : aucune ligne de la source VB6 ne
/// l'écrit (ULT_G0PM_PP.cls, ULT_CPID_RPRTR.cls lus) ; c'est le modèle de l'étape 2RIPM_1, en base, qui la porte.
///
/// CE QUE « Valider la modification » CONTRÔLE (avant toute écriture ; chaque erreur met son champ en rouge, toutes à la fois) :
///   1. la demande : une MB1 du greffe, ni validée, ni refusée, ni supprimée ; la date d'arrivée (vide : la création de la demande) pas après le jour ;
///   2. le dossier : celui de la demande (DMND_ID_DSRCS), ou le numéro de gestion saisi, de type B1 (MB1 modifie une société principale) ;
///   3. les évènements : au moins un ; la date d'effet obligatoire, pas après le jour ; un champ d'un évènement non coché est refusé ;
///   4. DSTE (2RDIR_S1) : chaque dirigeant qui part est un dirigeant actif du dossier, désigné par sa fonction et son nom (une ligne de grille) ; le
///      nouveau dirigeant personne physique : fonction connue de FONCTION_DIRIGEANT, civilité, nom, prénoms, date et lieu de naissance, domicile ; la
///      naissance avant le jour (ULT_CPETIOT\ULT_VRFAGEPP.cls:67-71) -- moins de 18 ou 90 ans et plus est signalé sans bloquer (:73-80) ; chaque
///      nouveau dirigeant PERSONNE MORALE (RDPM_1C, lot 56) : fonction, forme (FORME_JURIDIQUE_UTI), SIREN s'il est saisi (clé), siège, et son
///      représentant permanent facultatif (DirigeantsV2.LirePmAsync) ;
///   5. TSSEP (ETB_SIEGE, ETB_PCPEC) : voie, code postal (cinq chiffres) et commune ; le dossier a un siège ; l'adresse n'est pas déjà la sienne
///      (BodaccTransfertEtab ne publie qu'une adresse changée, :2336) ; le NIC, s'il est saisi, a cinq chiffres ;
///   6. CAPI (RCAP_1C) : le capital numérique, positif, différent de l'inscrit (BodaccCapital ne publie qu'un capital changé, :1985-1989) ;
///   6b. le dirigeant qui CHANGE DE FONCTION (DSTE, « fonction ; nom ; nouvelle fonction ») : un dirigeant actif du dossier, une fonction connue
///      de FONCTION_DIRIGEANT, différente de la sienne ; il ne part pas aussi ;
///   6c. DOMID : le dirigeant actif désigné (« fonction ; nom »), qui ne part ni ne change de fonction ; sa nouvelle adresse (voie, code postal à
///      cinq chiffres, commune) différente de la sienne ;
///   6d. CESM : l'activité n'a pas déjà cessé (DSSRC_DATE_CESSATION vide) ; un établissement principal ouvert (EPM) ; pas de transfert du siège
///      dans la même modification (il recopie l'établissement que la cessation ferme) ; le devenir de l'établissement (DESTINATION_ETBLS_CFE) ;
///   6e. DISS : un inscrit PM pas déjà dissous (INSPM_DATE_DISSOLUTION vide) ; le journal d'annonces légales, connu de JOURNAL_ANNONCES, et la
///      date de parution, pas après le jour (remplis dans 1 207 DISS sur 1 207) ; le lieu de liquidation (LIEU_LIQUIDATION_CFE) : le siège, qui
///      doit exister, l'adresse du liquidateur, qui doit être nommé (fonction LIQ), ou une autre adresse saisie ;
///   6f. DENO : un inscrit PM ; la nouvelle dénomination obligatoire, différente de l'actuelle (comparaison exacte : BodaccDeno :1689), 512
///      caractères au plus (ENTRP_DESIGNATION) ;
///   7. la facturation : le client obligatoire (1CLIENTN), puis FacturationV2.PreparerAsync -- les articles de RCSMOPMP22 lus sur les factures de
///      RIG_DEV (26-019364, 26-018563, 26-019169) : le titre RCMPM « Modification d'une personne morale » (commentaire : la dénomination ; titre
///      sans composition dans les tarifs de RIG_DEV), l'inscription modificative 44, la taxe BODACC de l'annonce (BodaccV2.ArticleTaxe : 833 pour
///      B0003), le dépôt d'actes 52 quand un évènement est « objet du dépôt » (R_CODEEVENEM_OBJET_DEPOT : DOMID et CESM ne le sont pas -- 10
///      sur 381 et 5 sur 151 avec un 52 dans RIG_DEV ; DSTE 833 sur 867, TSSEP 391 sur 392, CAPI 370 sur 374, DISS 1 207 sur 1 207 le sont) ;
///      RCREJ en plus pour la réponse à une réclamation (facture 26-018563 : 24-RCREJ x 4) ;
///   8. l'annonce BODACC (4RBOD, conditionnelle) : décidée par RIG v2 selon l'inscrit PM quand il le fait (PublicationAsync, 11/12/2026 :
///      jamais pour BODACC_PUBLIER 0, 2 ou 3 ; pour 6, associé unique dirigeant, seulement si un évènement saisi est publié pour un associé
///      unique, ULT_GESTBTNBOD.cs:41-78), sinon par la case « Sans annonce BODACC » de l'agent (BODACC_PUBLIER 1) ; le type du premier
///      évènement publiable (B0003, catégorie MODIF ; aucune pour un DOMID seul) -- BodaccV2.PreparerAsync.
///
/// CE QUE LA VALIDATION ÉCRIT (4R1, 4RBOD, 9VAL_RCS ; colonnes et valeurs des MB1 lues) :
///   - les numéros : arrivée RA1 (seulement si la demande n'a pas d'action), chronologique RC1 (l'inscription, la mention), dépôt RD1 (s'il y a
///     un dépôt d'actes) ;
///   - l'INSCRIPTION_RCS de type M (F26/009921), le DÉPÔT quand un évènement est objet du dépôt (DEPOT_RCS catégorie A, saisie simplifiée, état
///     VAX 0101 : A2026/004024 ; aucun pour la CESM D2607601747 : « F26/009275- »), l'ACTION de la demande complétée (dossier, dépôt,
///     inscription) ou créée ; la date de mise à jour du dossier (DSSRC_DATE_MAJ : le jour de la validation dans chaque MB1 relevée) ;
///   - un EVENEMENT_RCS par évènement, dans l'ordre CESM, DISS, DSTE, DOMID, TSSEP, CAPI, DENO (celui des combinaisons de RIG_DEV : CESM+DISS+
///     DSTE 1 064, DISS+DSTE 140, DOMID+TSSEP 144, DSTE+DOMID 73 ; DENO en dernier, sans combinaison de 20 demandes ou plus), rang 1, 2…, date
///     d'effet, objet du dépôt, texte « <libellé développé de
///     CODE_EVENEMENT_RCS> du <date> » (« Modification relative aux dirigeants d'une société du 08/11/2024 », « Modification adresse personnelle
///     dirigeant du 22/01/2026 ») et sa MENTION_OBSERVATION (code = l'évènement, numéro = le chronologique, rang suivant du dossier ; diffusable
///     au Kbis et à l'historique selon CODE_MENTION : CESM, DISS et TSSEP 1/1, DSTE, DOMID et CAPI 0/1, comme les mentions relevées) ;
///   - le dirigeant qui CHANGE DE FONCTION (DISS avec DSTE : 1 175 « Z » LIQ dans RIG_DEV, contre 47 nouveaux liquidateurs « N ») : sa ligne close
///     (« F », supprimée à la date d'effet, rang + 100000, l'action ; sa date d'effet de modification gardée) et une ligne neuve recopiée (« Z »,
///     la nouvelle fonction, l'ancienne dans DRGNT_ANC_FONCTION_DIRIGEANT, rang suivant, numéro Infogreffe suivant, date d'effet, l'action) avec
///     son DIRIGEANT_PP recopié (actions 1496229 et 1544799), sans casier judiciaire (aucun dans les 3 DISS seules) ;
///   - DOMID : la ligne du dirigeant modifiée sur place (« M », la nouvelle adresse, la date d'effet, l'action : 327 « M » sur 340 lignes des
///     DOMID seules ; le dirigeant 365654 de l'action 1549633), sans annonce ;
///   - CESM : le dossier « en sommeil » (DSSRC_ETAT_DOSSIER 2, DATE_CESSATION = la date d'effet, DATE_FORMALITE_CESS = le jour) ; l'établissement
///     principal fermé sur place (AEPM, supprimé à l'instant du geste, rang + 100000, fermé par l'action, état CFE F, destination F
///     par défaut : 852 F, 358 S, 31 V, 2 A sur 1 243 AEPM fermés par une CESM) ;
///   - DISS : l'inscrit PM (DATE_DISSOLUTION = la date d'effet, DATE_FORMALITE_DISSOLUTION = le jour, le lieu de liquidation et son adresse, le
///     journal et la date de parution ; INSPM_DISSOLUTION n'est pas touché) ; le dossier « dissolution » (état 3), sauf avec une CESM qui le
///     laisse « en sommeil » (D2607200294 : 2 ; D2606100800 : 3) ;
///   - DSTE : le dirigeant qui part (DRGNT_SUPPRIME 1, fin à la date d'effet, MODIF_DIRIGEANT_CFE « P », action, rang + 100000 : 315445 de
///     l'action 1537853) ; le nouveau (DIRIGEANT « N », entrée et effet à la date d'effet, rang suivant ; DIRIGEANT_PP ; CASIER_JUDICIAIRE motif
///     IRC : 1 205 sur 1 205 des MB1 validées depuis 2025) ; le nouveau dirigeant personne morale (DIRIGEANT « N » au siège de la personne morale,
///     DIRIGEANT_PM, REPRESENTANT_PM rang 1 ; sans casier ; phrase « <forme> <dénomination> devient <fonction> représenté(e) par … »,
///     ULT_GERBODIMR.cls:2559-2563) -- son écriture n'est pas encore comparée à une MB1 de RIG_DEV (SELECT envoyé au chef conv-687) ;
///   - TSSEP : l'ancien siège et l'ancien établissement principal passent ASM et AEPM, supprimés à l'instant du geste, rang + 100000 (516348,
///     516349) ; le nouveau siège SPM et le nouvel établissement principal EPM, copies des anciens à la nouvelle adresse (rcs.Adresse), avec
///     l'action, rang 1, le NIC saisi (00025), l'activité de l'établissement recopiée (452920 -> 459554) ;
///   - CAPI : le capital de l'inscrit PM modifié sur place (rcs.DossierMorale ; CAPITAL 118075 : une ligne, 139 776 EUR) ;
///   - DENO : l'inscrit PM modifié sur place, la nouvelle dénomination dans INSPM_DENOMINATION_USAGE et l'ancienne dans
///     INSPM_DENOMINATION_USAGE_ANC (ULT_MLEGER_RCS\ULT_CTR_ANCIEN.cls:75-80 : la valeur initiale recopiée quand la dénomination change ;
///     « ADBO Group » -> « ADDAD GROUP », action 1550543) ; la fiche entreprise du dossier à la nouvelle (ENTRP_DESIGNATION : 46 DENO seuls sur
///     46) ; un dépôt d'actes (DENO est objet du dépôt : 44 DENO seuls sur 46 en ont un) ; ni le sigle ni la forme (INSPM_SIGLE_ANC vide dans les 46) ;
///   - la DEMANDE validée (V, dossier, action, numéro indicatif = le numéro de gestion, numéros « chrono-dépôt », date de validation) et la ligne
///     de la session au rapport général ; la réponse à une réclamation (réception, motifs survenus, frais RCREJ) ;
///   - la FACTURE ; les ÉDITIONS « lot un » différées d'une MB1 validée (11 597 MB1 depuis 2025) : EFORMA1_1_IMP rang 1 (11 597), FACT_3_IMP
///     rang 2 (11 588), KBISXML_1_PDF rang 3 en trois exemplaires (10 234), CDAS_1_IMP rang 6 (8 264) s'il y a un dépôt d'actes ;
///   - l'ANNONCE BODACC (BodaccV2.EcrireModificationAsync) : le descriptif de chaque évènement publié, dans l'ordre (« Cessation d'activité de
///     la société. », « Dissolution de la société. », « Modification de l'administration. » une fois si un dirigeant part, arrive ou change de
///     fonction, « Nouveau siège. », « Modification du capital. », « Modification de la dénomination. ») ; la nouvelle dénomination après une
///     DENO (BODACC 742313 : « ROSIN GROUP ») ; le capital modifié, ou le capital inscrit avec une cessation ; le nouveau
///     siège ; une phrase « DIRI » par dirigeant qui part (« n'est plus »), change de fonction (« n'est plus » puis « devient ») ou arrive.
///
/// CE QU'ÉCRIT UNE DÉCISION (5RCR_1, 9RMJ21 ; MB1 de RIG_DEV depuis 2025 : 6 157 évènements RINFO, 1 535 refus et autant de RETOURNER) : comme
/// l'immatriculation (EcrivainImmatriculation.DeciderAsync, même étape du moteur), aux valeurs mesurées sur les MB1 -- l'évènement attendu RINFO,
/// son détail N, W ou O et le motif (ReclamationRefusV2) ; la demande N, W ou O et sa ligne au rapport ; la lettre de réclamation
/// ARECLAREJ_9_IMP ; au refus : RETOURNER, la facture (RCSMOPMR22 : le titre RCRET, commentaire la dénomination, et REJETRCS : RCREJ après une
/// réclamation -- 1 495 et 1 404 refus), la lettre choisie (ARECLARET_23_IMP rang 1 : 1 087, _22_ rang 3 : 361, _24_ rang 5 : 92), la facture
/// FACT_3_IMP rang 8 (1 535) et la lettre recommandée ILRARRET_1_IMP rang 7 (1 528) avec sa LETTRE_RECOMMANDEE.
///
/// LA RÉPONSE AU GUICHET UNIQUE (lot 56, 12/12/2026) : RIG v2 ne l'écrit pas pendant la formalité. Son service EDI la construit seul
/// (Edi\DLL\EdiMetier\EdiFluxGenerique\InpiFormalite\InpiFormaFinEdiSortant.cs:155-191) : il choisit chaque demande de l'INPI (DEMAT_LIASSE_CFE
/// d'origine INPI_FORMA, posée à l'arrivée) VALIDÉE (« V ») ou REFUSÉE (« O ») sans réponse DEMAT_MAJFO, par son action (DMND_ID_ACTRC, de même
/// code processus que la demande) et l'inscription de cette action (« V » : IdInscriptionRegistre), ou le dernier détail de son évènement attendu
/// (« O » : IdReclamationSuite) ; la réclamation (« N ») de même, par InpiFormaReclamEdiSortant.cs. La V3 pose exactement ces données (la demande
/// V/O/N, son action reprise avec son code et son inscription, l'évènement attendu et son détail) : le service de RIG v2 envoie la réponse.
/// NON REPRIS (nommés, le message du geste les répète). DÉCOMPTE des 11 597 MB1 validées depuis 2025 dans RIG_DEV (relevé du 09/12/2026, Q0
/// de lot44-mb1.txt) : un évènement au moins par demande, DSTE 3 826, MSTA 1 761, DOMID 1 267, CESM 1 261, TSSEP 1 252, DISS 1 251, CAPI
/// 1 040, MBE 856, PERT 680, MACTM 648, RLUNI 589, AACT 531, FORM 503, CPAR 488, CAC 357, EXER 304, UNIRL 281, DENO 268 (puis 85 autres codes,
/// 3 766 évènements ; 20 929 en tout). FAITS ici depuis le lot 1 du plan-30d57fd7 (23/12/2026) : 18 968 évènements sur 19 589 (EcrivainModificationRcs.Societe.cs,
/// .Beneficiaires.cs, .Mentions.cs), 25 MB1 et 13 MD1 réelles rejouées sans écart (Outils/Repetition/RejouerModification.cs).
/// NON FAITS, refusés par leur nom : les mutations de fonds (DAAC, OETSA, AFDC, ABDA, ABDAC, ACHA, DALG…) et les fusions (FUSI, APAF). Pour les évènements faits : la liasse CFE XML d'un
/// passage du guichet (le passage CFE lui-même, RM0, est écrit : PassageCfeV2.cs, lot 56), l'adresse de la fiche entreprise après un
/// transfert, un liquidateur nommé sans évènement DSTE (3 DISS seules sur 1 207 : la V3 nomme le liquidateur dans « Dirigeants », donc avec un DSTE) ; au refus, la RÈGLE qui coche d'office la copie CFE de
/// la lettre (ARECLARET_33_IMP rang 2 : 739 refus « non régularisée » INPI sur 1 063, ARECLARET_34_IMP : 30) -- la V3 la fait poser par la case
/// « Copie de la lettre au CFE » (lot 56), décochée par défaut ; l'annonce d'une société dispensée (BODACC_PUBLIER 6) sans évènement publié
/// pour un associé unique, que l'agent de RIG v2 publie en décochant la case que ULT_GESTBTNBOD.cs a cochée (elle ne la repose qu'au
/// changement des évènements, :44-46) : 16 MB1 sur 980 dans RIG_DEV (R4 de lot44-bodacc6.txt) ; la V3 suit la règle (PublicationAsync).
/// </summary>
internal sealed partial class EcrivainModificationRcs : IEcrivainEcran
{
    internal const string NomEcran = "Modification d'une société";
    internal const string CodeProcessus = LecteurModificationRcs.CodeProcessus;

    /// <summary>Le type de dossier que modifie chaque processus : MB1 une société commerciale principale (B1), MD1 (MODELE_PROCESSUS 1209, les mêmes
    /// étapes) une société civile principale (D1). Lot 4 du plan-9ec7f16d, 23/12/2026.</summary>
    private static readonly Dictionary<string, (string Type, string Libelle)> Processus = new(StringComparer.Ordinal)
    {
        [CodeProcessus] = ("B1", "une société commerciale immatriculée à titre principal"), [LecteurModificationRcs.CodeCivile] = ("D1", "une société civile immatriculée à titre principal"),
        // Lot 4 du plan-30d57fd7, 26/12/2026 : les personnes physiques, par le même moteur (EcrivainModificationRcs.Commercant.cs).
        [LecteurModificationCommercant.CodeCommercant] = ("A1", "un commerçant"), [LecteurModificationCommercant.CodeAgent] = ("AC", "un agent commercial"),
        // Un établissement secondaire, et la notification d'un autre greffe (EcrivainModificationRcs.Secondaire.cs).
        [LecteurModificationRcs.CodeSecondaire] = ("B2", "une société immatriculée à titre secondaire"), [LecteurModificationRcs.CodeNotification] = ("B1;C1;D1;A1", "un inscrit à titre principal, sur la notification d'un autre greffe"),
        // Lot 11 du plan-30d57fd7, 30/12/2026 : les formes rares, et les transformations (EcrivainTransformationRcs.cs).
        [LecteurModificationRcs.CodeGroupement] = ("C1", "un groupement (GIE) immatriculé à titre principal"), [LecteurModificationRcs.CodeGroupementSecondaire] = ("C2", "un groupement (GIE) immatriculé à titre secondaire"),
        [LecteurModificationRcs.CodeCivileSecondaire] = ("D2", "une société civile immatriculée à titre secondaire"), [LecteurModificationCommercant.CodeSecondaire] = ("A2", "un commerçant immatriculé à titre secondaire"),
        [LecteurModificationCommercant.CodeEirl] = ("I1", "un entrepreneur individuel à responsabilité limitée"),
        ["MD1B1"] = ("D1", "une société civile qui devient commerciale"), ["MB1D1"] = ("B1", "une société commerciale qui devient civile"), ["MD2B2"] = ("D2", "une société civile secondaire qui devient commerciale"),
        ["MB1B2"] = ("B1", "une société commerciale dont le siège part dans un autre ressort"), ["MD1D2"] = ("D1", "une société civile dont le siège part dans un autre ressort"),
        ["MA1A2"] = ("A1", "un commerçant dont l'établissement principal part dans un autre ressort"),
    };

    // Les étapes et champs du descripteur PROC_MB1 (Pont/EcransGeneres/Formalites.cs), au mot près.
    internal const string EtapeDemande = "Demande reçue", EtapeDossier = "Dossier RCS", EtapeEvenements = "Évènements", EtapeDirigeants = "Dirigeants",
                          EtapeSiege = "Nouveau siège", EtapeCapital = "Capital", EtapeDomicile = "Adresse d'un dirigeant", EtapeCessation = "Cessation d'activité",
                          EtapeDissolution = "Dissolution", EtapeDenomination = "Dénomination", EtapeReclamation = ReclamationRefusV2.Etape;

    internal const string ChampDemande = "N° de la demande", ChampArrivee = "Date d'arrivée", ChampGestion = "Numéro de gestion",
                          ChampDste = "Modification des dirigeants (DSTE)", ChampTssep = "Transfert du siège (TSSEP)", ChampCapi = "Modification du capital (CAPI)",
                          ChampAsci = "Modification des associés (ASCI)", ChampAsso = "Modification des associés en nom (ASSO)", ChampDgie = "Modification des dirigeants du groupement (DGIE)", ChampMgie = "Modification des membres du groupement (MGIE)", ChampAutresNouveaux = "Nouveaux dirigeants", ChampEffetDirigeants = "Date d'effet, si elle diffère", ChampAutresDomiciles = "Dirigeants qui déménagent", ChampSansEffet = "Sans date d'effet",
                          ChampEffet = "Date d'effet", ChampPartants = "Dirigeants qui partent", ChampFonction = "Fonction", ChampCivilite = "Civilité",
                          ChampNom = "Nom", ChampPrenoms = "Prénoms", ChampNomUsage = "Nom d'usage", ChampNaissance = "Date de naissance",
                          ChampLieu = "Lieu de naissance", ChampDepartement = "Département de naissance", ChampPays = "Pays de naissance",
                          ChampNationalite = "Nationalité", ChampDomVoie = "Domicile — voie", ChampDomCp = "Domicile — code postal",
                          ChampDomCommune = "Domicile — commune", ChampPiece = "Pièce d'identité", ChampPieceDate = "Date de la pièce", ChampPieceNumero = "N° de la pièce",
                          ChampEntree = "Date d'entrée", ChampNumeroVoie = "N° de voie", ChampTypeVoie = "Type de voie", ChampVoie = "Voie",
                          ChampComplement = "Complément d'adresse", ChampCodePostal = "Code postal", ChampCommune = "Commune", ChampNic = "NIC",
                          ChampCapital = "Nouveau capital", ChampMonnaie = "Monnaie", ChampVariable = "Capital variable", ChampCapitalMinimum = "Capital minimum statutaire",
                          ChampLettreRefus = "Lettre de refus", LettreNonRegularisee = "Réclamation non régularisée", LettreNonConformite = "Non-conformité",
                          LettreDemandeClient = "Demande du client",
                          ChampChangements = "Dirigeants qui changent de fonction", ChampDomid = "Adresse d'un dirigeant (DOMID)", ChampDirigeant = "Dirigeant",
                          ChampCesm = "Cessation totale d'activité (CESM)", ChampDevenir = "Devenir de l'établissement principal",
                          ChampDiss = "Dissolution (DISS)", ChampJal = "Journal d'annonces légales", ChampDateJal = "Date de parution au JAL",
                          ChampLieuLiquidation = "Lieu de liquidation", LieuSiege = "Siège", LieuLiquidateur = "Adresse du liquidateur", LieuAutre = "Autre adresse",
                          ChampDeno = "Modification de la dénomination (DENO)", ChampNouvelleDenomination = "Nouvelle dénomination";

    /// <summary>Les grilles de l'étape « Dirigeants » (lot 56, 12/12/2026 : TypeChamp.ListeEditable, ListeSaisie.cs) -- les dirigeants qui partent
    /// (fonction, nom), ceux qui changent de fonction (fonction, nom, nouvelle fonction), les nouveaux dirigeants personnes morales et leurs
    /// représentants permanents (DirigeantsV2.cs) ; une ligne par personne, plus de texte « fonction ; nom ».</summary>
    internal const string ChampNouveauxPm = "Nouveaux dirigeants personnes morales", ChampRepresentants = "Représentants permanents",
                          ColonneNouvelleFonction = "Nouvelle fonction", ChampDomPays = "Domicile — pays", ColonnePaysAdresse = "Pays", ColonneAvantVoie = "Avant la voie (lieu-dit, bâtiment)";

    /// <summary>Un dirigeant ou un associé qui PREND UNE FONCTION DE PLUS sans quitter la sienne (« C », cumul : 645 personnes dans 566 MD1 et MB1 depuis 2025 --
    /// l'associé nommé gérant, le gérant devenu aussi liquidateur) : la ligne de la personne recopiée ; avec la fonction ajoutée, « devient » dans la mention et l'annonce ; sa date
    /// d'effet reste vide si l'agent ne la saisit pas (350 fois sur 710). Une CORRECTION INTERNE (« X », modif interne : ULT_CMPMNTOBS.cls:1567, ULT_GERBODIMR.cls:2378)
    /// s'inscrit au dossier sans phrase dans la mention ni dans l'annonce.</summary>
    internal const string ChampCumuls = "Fonctions ajoutées à un dirigeant", ColonneFonctionAjoutee = "Fonction ajoutée", ColonneInterne = "Correction interne (oui)";

    /// <summary>Le rang que l'agent choisit pour une ligne de dirigeant (vide : la suite de ceux de sa fonction, 98 fois sur 100 ; 7011120 : le liquidateur après les associés).</summary>
    internal const string ColonneRangDirigeant = DirigeantsV2.ColonneRang;

    /// <summary>L'occupation du nouveau siège (STATUT_LOCAL ; TSSEP et TSSM depuis 2025 : 71 contrats de domiciliation, 281 au domicile du représentant, 8 provisoires) : celle de
    /// l'ancien siège ne se recopie jamais. Un contrat de domiciliation nomme son domiciliataire et son SIREN (71 sur 71), sa date s'il est connu (36).</summary>
    // fix-ok: cause mesurée (6980710) -- la copie de l'ancien siège portait son domiciliataire à la nouvelle adresse : une donnée fausse au registre.
    internal const string ChampStatutLocal = "Occupation du local", ChampDomiciliataire = "Domiciliataire", ChampSirenDomiciliataire = "SIREN du domiciliataire", ChampDateDomiciliation = "Date de domiciliation", ChampGreffeDomiciliataire = "Greffe du domiciliataire";
    /// <summary>Ce que le transfert du siège change aussi à l'établissement principal qu'il emmène (ETB_PCPEC).</summary>
    internal const string ChampActiviteSiege = "Activité de l'établissement principal", ChampNatureSiege = "Nature de l'activité", ChampOrigineSiege = "Origine du fonds", ChampNafSiege = "Code NAF",
                          ChampDevenirSiege = "Devenir de l'ancien établissement", ChampNicAncien = "NIC de l'ancien établissement", ChampPrecisionSiege = "Précision du devenir", ChampFinSalaries = "Fin d'emploi des salariés", ChampMemeActiviteSiege = "Même activité que la société", ChampSalariesSiege = "Emploie des salariés",
                          ChampDebutSiege = "Date de début d'activité", ChampEnseigneSiege = "Enseigne", ChampNomCommercialSiege = "Nom commercial";
    /// <summary>Les autres greffes à prévenir, où la société a un établissement (47 et 49 par greffe, ANOTIF_1_IMP : 20 demandes de 2026, au choix de l'agent).</summary>
    internal const string ChampNotifies = "Autres greffes à notifier (nombre)";
    /// <summary>« Modification de la désignation d'un dirigeant » (« M ») : il garde sa fonction, son nom ou sa forme change (174 mentions depuis 2025).</summary>
    /// <summary>La fiche d'un dirigeant que l'agent a rouverte sans rien y changer : RIG v2 marque sa ligne (« M », « X » en correction interne) et n'en dit rien pour une personne (TexteDirigeantPP, R1CC12 :
    /// ULT_CMPMNTOBS.cls ; 6837916, 6965352, 6994595). Son rang peut changer (6982842). Ni case ni evenement : 9 demandes depuis le 01/09/2025 n'en ont aucun de dirigeant.</summary>
    internal const string ChampRevus = "Dirigeants revus sans changement";
    internal const string ChampIdentites = "Dirigeants dont l'identité change", ColonneNouveauNom = "Nouveau nom", ColonneNouveauxPrenoms = "Nouveaux prénoms", ColonneNouvelUsage = "Nouveau nom d'usage", ColonneNouvelleForme = "Nouvelle forme juridique";
    private static readonly string[] ChampsDomiciliation = [ChampStatutLocal, ChampDomiciliataire, ChampSirenDomiciliataire, ChampGreffeDomiciliataire, ChampDateDomiciliation];
    internal static readonly (string Libelle, string Code)[] StatutsLocal =
        [("Contrat de domiciliation", "D"), ("Au domicile du représentant", "R"), ("Provisoirement au domicile du représentant", "P"), ("Siège d'une société du même groupe", "G"), ("Jouissance privative", "J")];

    /// <summary>L'étape « Actes déposés » (2RACT, lot 56, 12/12/2026) : les pièces du dépôt d'actes, une ligne de grille chacune -- son abrégé
    /// (ABREGE_PIECE : STMJ statuts mis à jour, AGE procès-verbal d'assemblée extraordinaire, DASU décision de l'associé unique…) et la date de
    /// l'acte, facultative comme dans RIG v2 (ACTE_DEPOSE de RIG_DEV : STMJ sans date, DASU « du 08/09/2025 »).</summary>
    internal const string EtapeActes = "Actes déposés", ChampActes = "Actes déposés", ColonnePiece = "Pièce", ColonneDateActe = "Date de l'acte", ColonneNatureActe = "Nature", ColonneFormePiece = "Forme", ColonneIntitule = "Intitulé";

    /// <summary>La plus longue dénomination que la fiche entreprise garde (ENTREPRISE.ENTRP_DESIGNATION, varchar(512) ; rcs.Identite.Denomination).</summary>
    private const int LongueurDenomination = 512;

    /// <summary>Le devenir de l'établissement principal qu'une cessation ferme (DESTINATION_ETBLS_CFE de RIG v2 ; vide : fermé, 852 sur 1 243).</summary>
    private static readonly (string Libelle, string Code)[] Devenirs = [("Fermé", "F"), ("Supprimé", "S"), ("Vendu", "V"), ("Autre", "A")];

    /// <summary>Ce que devient l'ancien siège transféré : les mêmes, ou il reste un établissement secondaire de la société (« SEC », 21 transferts sur 874 depuis le 01/09/2025 ; fermé 811, vendu 23, autre 12).</summary>
    internal static readonly (string Libelle, string Code)[] DevenirsSiege = [.. Devenirs, ("Devient un établissement secondaire", "SEC")];

    /// <summary>La fonction du liquidateur (FONCTION_DIRIGEANT « LIQ », celle des 1 175 « Z » et 47 « N » des dissolutions de RIG_DEV).</summary>
    private const string FonctionLiquidateur = "LIQ";

    /// <summary>Les cases de l'étape « Éditions ».</summary>
    internal const string SansLettre = "Sans lettre d'envoi", SansFacture = "Sans facture", SansKbis = "Sans Kbis", SansCertificat = "Sans certificat de dépôt",
                          SansBodacc = "Sans annonce BODACC";

    /// <summary>Les colonnes d'un nouveau dirigeant personne physique.</summary>
    private static readonly string[] ChampsNouveau =
        [ChampFonction, ChampCivilite, ChampNom, ChampPrenoms, ChampNomUsage, ChampNaissance, ChampLieu, ChampDepartement, ChampPays, ChampNationalite,
         ChampDomVoie, ChampDomCp, ChampDomCommune, ChampDomPays, ChampPiece, ChampPieceDate, ChampPieceNumero, ChampEntree];

    private static readonly string[] ChampsSiege = [ColonneAvantVoie, ChampNumeroVoie, ChampTypeVoie, ChampVoie, ChampComplement, ChampCodePostal, ChampCommune, ChampNic, .. ChampsDomiciliation, ChampActiviteSiege, ChampNafSiege, ChampNatureSiege, ChampOrigineSiege, ChampDevenirSiege, ChampPrecisionSiege, ChampFinSalaries, ChampNicAncien, ChampMemeActiviteSiege, ChampSalariesSiege, ChampDebutSiege, ChampEnseigneSiege, ChampNomCommercialSiege];
    private static readonly string[] ChampsCapital = [ChampCapital, ChampMonnaie, ChampVariable, ChampCapitalMinimum];
    /// <summary>Une adresse saisie : la nouvelle adresse d'un dirigeant (DOMID), l'autre adresse de liquidation (DISS).</summary>
    private static readonly string[] ChampsAdresse = [ChampNumeroVoie, ChampTypeVoie, ChampVoie, ChampComplement, ChampCodePostal, ChampCommune, ColonnePaysAdresse, ColonneAvantVoie];
    private static readonly string[] ChampsDissolution = [ChampJal, ChampDateJal, ChampLieuLiquidation, .. ChampsAdresse];

    private static readonly string[] Facturation =
        [FacturationV2.ChampClient, FacturationV2.ChampExpedition, FacturationV2.ChampArticles, FacturationV2.ChampMode, FacturationV2.ChampMontant,
         FacturationV2.ChampTitre, FacturationV2.ChampBanque, FacturationV2.ChampPayeur];

    /// <summary>Les seules saisies que « Valider la modification » lit : toute autre saisie remplie refuse le geste.</summary>
    private static readonly HashSet<string> SaisiesLues =
    [
        .. new[] { ChampDemande, ChampArrivee }.Select(c => GesteEcran.Cle(EtapeDemande, c)),
        GesteEcran.Cle(EtapeDossier, ChampGestion),
        GesteEcran.Cle(EtapeEvenements, ChampEffet), GesteEcran.Cle(EtapeEvenements, ChampSansEffet),
        .. new[] { ChampDste, ChampAsci, ChampAsso, ChampDgie, ChampMgie, ChampEffetDirigeants, ChampPartants, ChampChangements, ChampCumuls, ChampIdentites, ChampRevus, ChampChangementsRepresentant, ChampAutresNouveaux, ChampNouveauxPm, ChampRepresentants }.Select(c => GesteEcran.Cle(EtapeDirigeants, c)), GesteEcran.Cle(EtapeDirigeants, ChampCac), GesteEcran.Cle(EtapeActes, ChampSansDepot),
        .. ChampsSociete.Append(ChampNomsDomaine).Select(c => GesteEcran.Cle(EtapeSociete, c)), GesteEcran.Cle(EtapeEtablissements, ChampEtablissements), GesteEcran.Cle(EtapeDissolution, ChampTupa),
        .. EcrivainImmatriculation.SaisiesFonds, .. ChampsFusion.Select(c => GesteEcran.Cle(EtapeFusion, c)),
        GesteEcran.Cle(EtapeDomicile, ChampOccultes), GesteEcran.Cle(EtapeDirigeants, ChampConjoints), GesteEcran.Cle(EtapeDomicile, ChampRuedi),
        .. new[] { ChampNatureBe, ChampEffetBe, ChampNouveauxBe, ChampModifiesBe, ChampPartantsBe, ChampDetentions, ChampDivergences }.Select(c => GesteEcran.Cle(EtapeBeneficiaires, c)),
        .. ChampsSiege.Prepend(ChampTssep).Select(c => GesteEcran.Cle(EtapeSiege, c)),
        .. ChampsCapital.Prepend(ChampCapi).Select(c => GesteEcran.Cle(EtapeCapital, c)),
        .. new[] { ChampDomid, ChampAutresDomiciles }.Select(c => GesteEcran.Cle(EtapeDomicile, c)),
        .. new[] { ChampCesm, ChampDevenir, ChampFinSalaries }.Select(c => GesteEcran.Cle(EtapeCessation, c)),
        .. ChampsDissolution.Prepend(ChampDiss).Select(c => GesteEcran.Cle(EtapeDissolution, c)),
        .. new[] { ChampDeno, ChampNouvelleDenomination }.Select(c => GesteEcran.Cle(EtapeDenomination, c)),
        GesteEcran.Cle(EtapeActes, ChampActes), GesteEcran.Cle(EtapeAutres, ChampAutres), GesteEcran.Cle(EtapeAutres, ChampObservations), GesteEcran.Cle(EtapeDomicile, ChampAutresDomiciles),
        .. Facturation.Select(c => GesteEcran.Cle(FacturationV2.Etape, c)),
        .. ChampsCommercant.Select(c => GesteEcran.Cle(EtapeCommercant, c)),
        GesteEcran.Cle(EditionsRcsV2.Etape, ChampNotifies),
        .. EditionsRcsV2.Saisies([SansLettre, SansFacture, SansKbis, SansCertificat, SansBodacc]),
        .. ReclamationRefusV2.Saisies,
        GesteEcran.Cle(EtapeReclamation, ChampLettreRefus), GesteEcran.Cle(EtapeReclamation, EcrivainImmatriculation.ChampCopieCfe),
        .. PassageCfeV2.Saisies,
    ];

    /// <summary>Les liasses CFE d'une modification de société (TYPE_LIASSE_CFE de RIG v2 utilisables en saisie, compatibles B et modification) ;
    /// M2 la plus fréquente des MB1 du guichet (PassageCfeV2, MESURE).</summary>
    internal static readonly string[] LiassesCfe = ["M2", "M3", "M3RL"];

    /// <summary>Les liasses du passage CFE de chaque processus, la plus frequente d'abord (PASSAGE_CFE de RIG_DEV depuis 2025 : MA1 35 P2 sur 35 ; MAC AC2).</summary>
    private static string[] LiassesPermises(string code) => code switch
    {
        LecteurModificationCommercant.CodeCommercant => ["P2", "P2pl"],
        LecteurModificationCommercant.CodeAgent => ["AC2", "M2"],
        _ when Secondaire(code) => ["M2", "N"], LecteurModificationRcs.CodeNotification => ["N"],
        _ => LiassesCfe,
    };

    /// <summary>L'évènement attendu d'une demande réclamée, mise en attente ou refusée (RINFO : 6 157 des MB1 de RIG_DEV depuis 2025) et celui
    /// qu'un refus ajoute (RETOURNER : 1 535 sur 1 535 refus).</summary>
    internal const string TypeEvenementAttendu = "RINFO", TypeEvenementRetour = "RETOURNER";

    /// <summary>Ce que le message d'une validation rappelle de ce que la V3 ne fait pas encore (voir NON REPRIS).</summary>
    internal const string NonRepris = "Non repris par la V3 : la liasse CFE (XML) d'un passage du guichet, que le générateur de RIG v2 produit.";

    /// <summary>La phrase du descriptif BODACC d'une modification des dirigeants (ULT_GERBODIMR.cls:2424-2427), publiée une seule fois.</summary>
    private const string DescriptifAdministration = "Modification de l'administration.";

    /// <summary>Les codes d'évènement que la V3 écrit, dans l'ordre où RIG v2 les inscrit (voir l'en-tête), avec leur phrase du descriptif BODACC
    /// (ULT_GERBODIMR.cls : CESM :611, DISS :615, DSTE :2426, TSSEP :2310, CAPI :1993, DENO :1690) ; DOMID n'est pas publié (pas de type BODACC).
    /// DENO en dernier : RIG_DEV n'a aucune combinaison avec un DENO de 20 demandes ou plus (Q1 de lot44-mb1.txt : 46 DENO seuls).</summary>
    private static readonly (string Code, string Etape, string Champ, string? Descriptif)[] Evenements =
    [
        ("CESM", EtapeCessation, ChampCesm, "Cessation d'activité de la société."), ("DISS", EtapeDissolution, ChampDiss, "Dissolution de la société."),
        ("DSTE", EtapeDirigeants, ChampDste, DescriptifAdministration), ("ASCI", EtapeDirigeants, ChampAsci, null), ("ASSO", EtapeDirigeants, ChampAsso, DescriptifAdministration), ("CAC", EtapeDirigeants, ChampCac, DescriptifAdministration),
        ("DGIE", EtapeDirigeants, ChampDgie, DescriptifAdministration), ("MGIE", EtapeDirigeants, ChampMgie, null),
        ("DOMID", EtapeDomicile, ChampDomid, null), ("RUEDI", EtapeDomicile, ChampRuedi, null),
        ("TSSEP", EtapeSiege, ChampTssep, "Nouveau siège."), ("CAPI", EtapeCapital, ChampCapi, "Modification du capital."),
        ("DENO", EtapeDenomination, ChampDeno, "Modification de la dénomination."),
    ];

    /// <summary>Les évènements des dirigeants, des associés et des membres : une seule saisie, les mêmes grilles.</summary>
    private static readonly string[] DesPersonnes = ["DSTE", "ASCI", "ASSO", "CAC", "DGIE", "MGIE"];

    public string Procedure => "PROC_MB1";
    public string Ecran => NomEcran;
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Creer];

    private static bool Coche(string valeur) => valeur is "true" or "1" or "oui" or "Oui";
    private static string? NulSiVide(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
    private static Dictionary<string, object?> Present(HashSet<string> colonnes, Dictionary<string, object?> valeurs)
        => valeurs.Where(v => colonnes.Contains(v.Key)).ToDictionary(v => v.Key, v => v.Value);

    /// <summary>Un montant à la française, espace simple entre les milliers (« 10 000,00 ») : le séparateur de fr-FR (espace fine insécable
    /// selon la version d'ICU) ne rendrait pas le même message d'un poste à l'autre.</summary>
    private static string Montant(decimal m) => m.ToString("#,##0.00", new NumberFormatInfo { NumberGroupSeparator = " ", NumberDecimalSeparator = "," });

    /// <summary>La demande reçue : son id, son numéro, son nom, son affaire, sa création, le guichet unique, son état, son numéro de liaison,
    /// l'action de son arrivée et son dossier (posé dès l'arrivée d'une MB1).</summary>
    private sealed record DemandeRecue(int Id, string Code, string Numero, string Nom, int? IdAffaire, DateTime? Creation, bool Inpi, string Etat, string Liaison,
                                       int? IdAction, int? IdDossier);

    /// <summary>Le dossier modifié : son id, son numéro de gestion, son type, sa dénomination.</summary>
    private sealed record DossierModifie(int Id, string Gestion, string TypeRcs, string Denomination)
    {
        /// <summary>Une société civile (dossier de type D1).</summary>
        public bool Civile => TypeRcs.StartsWith('D');

        /// <summary>Une société civile ou un groupement (C1, C2) : ses établissements ne sont pas commerciaux, sauf le siège (32 sur 32 des MC1, MC2 et MD2 depuis 2022).</summary>
        public bool NonCommerciale => TypeRcs[0] is 'C' or 'D';

        /// <summary>Une personne physique : un commerçant (A1, A2), un entrepreneur individuel à responsabilité limitée (I1) ou un agent commercial (AC).</summary>
        public bool Physique => TypeRcs[..1] is "A" or "I";

        /// <summary>Ce que le dossier devient (EcrivainTransformationRcs.cs) ; null : il garde son type.</summary>
        public Transformation? Vers { get; init; }

        /// <summary>Les types dont les évènements se saisissent : le sien, et celui d'arrivée (les associés d'une société civile qui le devient).</summary>
        public string Types => Vers is null ? TypeRcs : $"{TypeRcs};{Vers.Arrivee}";

        /// <summary>Un inscrit à titre secondaire (B2, D2, A2) : son siège est tenu par un autre greffe.</summary>
        public bool Secondaire => TypeRcs.EndsWith('2');

        public DepotsRcsV2.EntiteRcs Entite => new(true, Id, Gestion, TypeRcs, false, false, Denomination, null);
    }

    /// <summary>Un dirigeant actif du dossier (rcs.DirigeantNomme) : son id, sa fonction, son identité, son domicile. Une personne
    /// morale : sa dénomination dans Patronyme, sa forme dans FormePm.</summary>
    private sealed record DirigeantInscrit(int Id, string Fonction, string Patronyme, string Prenoms, string? NomUsage, int? IdAdresse, string? PrenomUsage = null,
                                           string? Civilite = null, string? FormePm = null);

    /// <summary>Une adresse saisie (rcs.Adresse) : numéro, type de voie, voie, complément, code postal, commune.</summary>
    private sealed record AdresseSaisie(string Numero, string TypeVoie, string Voie, string Complement, string CodePostal, string Commune, string Pays = "FRA", string Avant = "");

    /// <summary>L'occupation saisie du nouveau siège : son code (null : rien), le domiciliataire, son SIREN, la date du contrat.</summary>
    private sealed record Domiciliation(string? Statut, string? Nom, string? Siren, DateTime? Date, string? Greffe);

    /// <summary>Le nouveau dirigeant personne physique saisi (RDIR_1S, RDPP_1C, RCJU_1C).</summary>
    private sealed record NouveauDirigeant(string Fonction, string Civilite, string Nom, string Prenoms, string? NomUsage, DateTime Naissance, string Lieu,
                                           string? Departement, string? Pays, string? Nationalite, string Voie, string CodePostal, string Commune,
                                           EcrivainImmatriculation.PieceIdentite? Piece, DateTime? Entree, string PaysDomicile = "FRA", bool Interne = false, bool SansEntree = false, DateTime? Effet = null);

    /// <summary>Le dirigeant dont l'identité change, et ses nouvelles valeurs (vide : inchangée).</summary>
    private sealed record NouvelleIdentite(DirigeantInscrit Dirigeant, string Nom, string Prenoms, string Usage, string Forme);

    /// <summary>La fonction qu'un dirigeant ajoute aux siennes ; <paramref name="Dirigeant"/> null : il arrive dans cette modification, sa ligne se retrouve à l'écriture.</summary>
    private sealed record Cumul(DirigeantInscrit? Dirigeant, string Actuelle, string Nom, string Prenoms, string Fonction, DateTime? Effet, bool Interne, EcrivainImmatriculation.PieceIdentite? Piece);

    /// <summary>Un établissement actif du dossier (SPM, EPM) et son adresse.</summary>
    private sealed record Etablissement(int Id, string Type, int? IdAdresse, string Voie, string CodePostal, string Commune, int? IdActivite);

    public Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct) => JouerAsync(geste, LecteurModificationRcs.Codes, ct);

    /// <summary>Valide, réclame ou refuse la demande saisie ; <paramref name="codesAdmis"/> : les processus de l'écran qui la montre.</summary>
    private static async Task<IssueGeste> JouerAsync(GesteEnCours geste, string[] codesAdmis, CancellationToken ct)
    {
        string S(string etape, string champ) => Saisi(geste, etape, champ);
        // 0. Une saisie non lue.
        if (geste.Demande.Valeurs.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v.Value) && !SaisiesLues.Contains(v.Key)) is { Key: { } nonLue })
            return IssueGeste.Refuser($"« {nonLue} » n'est pas lu par « Valider la modification » de la V3 : la modification l'ignorerait, rien n'est enregistré.");

        // 1. La demande reçue (une MB1 arrive toujours en demande : 12 795 des 13 318 depuis 2025 par le guichet unique, le reste au guichet).
        var numeroDemande = S(EtapeDemande, ChampDemande);
        if (numeroDemande.Length == 0)
            return IssueGeste.Refuser(IssueGeste.Champ(EtapeDemande, ChampDemande, Obligatoire($"{EtapeDemande} › {ChampDemande}")));
        var (demande, refusDemande) = await DemandeAsync(geste, numeroDemande, ct);
        if (demande is null) return IssueGeste.Refuser(IssueGeste.Champ(EtapeDemande, ChampDemande, refusDemande!));
        if (!codesAdmis.Contains(demande.Code))
            return IssueGeste.Refuser(IssueGeste.Champ(EtapeDemande, ChampDemande, $"La demande {demande.Numero} ({demande.Code}) modifie {Processus[demande.Code].Libelle} : elle se saisit dans l'autre écran de modification."));
        // 2. Le dossier modifié.
        var (dossier, refusDossier) = await DossierAsync(geste, demande, S(EtapeDossier, ChampGestion), ct);
        if (dossier is null) return IssueGeste.Refuser(IssueGeste.Champ(EtapeDossier, ChampGestion, refusDossier!));
        // La décision de l'étape « Réclamation ou refus » : la modification n'est pas validée.
        if (ReclamationRefusV2.Decision(geste).Length > 0)
        {
            if (PassageCfeV2.Rempli(geste))
                return IssueGeste.Refuser(IssueGeste.Champ(PassageCfeV2.Etape, PassageCfeV2.ChampCentre, PassageCfeV2.SansValidation));
            return await DeciderAsync(geste, demande, dossier, ct);
        }
        if (S(EtapeReclamation, ChampLettreRefus).Length > 0)
            return IssueGeste.Refuser(IssueGeste.Champ(EtapeReclamation, ChampLettreRefus,
                $"La lettre de refus ne sert qu'à un refus : choisissez « {ReclamationRefusV2.Refuser} », ou videz-la pour valider la modification."));
        if (Coche(S(EtapeReclamation, EcrivainImmatriculation.ChampCopieCfe)))
            return IssueGeste.Refuser(IssueGeste.Champ(EtapeReclamation, EcrivainImmatriculation.ChampCopieCfe,
                $"La copie au CFE accompagne la lettre d'un refus : choisissez « {ReclamationRefusV2.Refuser} », ou décochez-la pour valider la modification."));
        if (S(EtapeReclamation, ReclamationRefusV2.ChampCodeMotif).Length > 0 || S(EtapeReclamation, ReclamationRefusV2.ChampMotif).Length > 0)
            return IssueGeste.Refuser(IssueGeste.Champ(EtapeReclamation, ReclamationRefusV2.ChampDecision,
                $"Un motif est saisi sans décision : choisissez « {ReclamationRefusV2.Reclamer} », « {ReclamationRefusV2.Refuser} » ou « {ReclamationRefusV2.Attendre} », ou videz le motif pour valider la modification."));
        // La réponse à une réclamation (ou à une mise en attente) : la date de réception est obligatoire, les motifs passent survenus.
        var evenementEnAttente = demande is { Etat: "N" or "W" } ? await ReclamationRefusV2.EvenementAsync(geste, demande.Id, TypeEvenementAttendu, ct) : null;
        var jour = geste.Maintenant.Date;
        DateTime? reception = null;
        if (S(EtapeReclamation, ReclamationRefusV2.ChampDateReception) is { Length: > 0 } texteReception)
        {
            if (evenementEnAttente is null)
                return IssueGeste.Refuser(IssueGeste.Champ(EtapeReclamation, ReclamationRefusV2.ChampDateReception,
                    "La demande n'est ni en réclamation ni en attente : la date de réception ne sert qu'à la réponse à une réclamation."));
            if (Date(texteReception) is not { } lueReception || lueReception.Date > jour)
                return IssueGeste.Refuser(IssueGeste.Champ(EtapeReclamation, ReclamationRefusV2.ChampDateReception,
                    $"« {texteReception} » n'est pas une date de réception antérieure ou égale à la date du jour."));
            reception = lueReception.Date;
        }
        else if (evenementEnAttente is not null)
            return IssueGeste.Refuser(IssueGeste.Champ(EtapeReclamation, ReclamationRefusV2.ChampDateReception,
                $"La demande {demande.Numero} est {(demande.Etat == "N" ? "en réclamation" : "en attente")} : la date de réception de la réponse est obligatoire pour valider la modification."));

        var erreurs = new List<ChampEnErreur>();
        var avertissements = new List<string>();
        void Rouge(string etape, string champ, string message) => erreurs.Add(IssueGeste.Champ(etape, champ, message));
        DateTime? LireDate(string etape, string champ, bool obligatoire)
        {
            var texte = S(etape, champ);
            if (texte.Length == 0) { if (obligatoire) Rouge(etape, champ, Obligatoire($"{etape} › {champ}")); return null; }
            if (Date(texte) is { } d) return d.Date;
            Rouge(etape, champ, $"« {etape} › {champ} » : date illisible ({texte}).");
            return null;
        }
        string Requis(string etape, string champ)
        {
            var v = S(etape, champ);
            if (v.Length == 0) Rouge(etape, champ, Obligatoire($"{etape} › {champ}"));
            return v;
        }

        var arrivee = S(EtapeDemande, ChampArrivee).Length > 0 ? LireDate(EtapeDemande, ChampArrivee, false) : demande.Creation?.Date ?? jour;
        if (arrivee > jour) Rouge(EtapeDemande, ChampArrivee, "La date d'arrivée doit être antérieure ou égale à la date du jour.");

        // 3. Les évènements et leur date d'effet ; un champ d'un évènement non coché est refusé (il serait ignoré).
        var coches = Evenements.Where(e => Coche(S(e.Etape, e.Champ))).Select(e => e.Code).ToHashSet();
        var (dste, tssep, capi, domid, cesm, diss) = (coches.Contains("DSTE"), coches.Contains("TSSEP"), coches.Contains("CAPI"), coches.Contains("DOMID") || coches.Contains("RUEDI"),
                                                      coches.Contains("CESM"), coches.Contains("DISS"));
        var deno = coches.Contains("DENO");
        // Les associés d'une société civile (ASCI) sont des dirigeants de fonction ASSO… : ils entrent, partent et changent dans les mêmes grilles.
        var personnes = dste || coches.Overlaps(DesPersonnes);
        foreach (var e in Evenements.Where(e => coches.Contains(e.Code)))
            if (await CompatibleAsync(geste, e.Code, dossier.Types, ct) is { } horsType) Rouge(e.Etape, e.Champ, char.ToUpperInvariant(horsType[0]) + horsType[1..]);
        string[] horsCases = [GesteEcran.Cle(EtapeAutres, ChampAutres), GesteEcran.Cle(EtapeEtablissements, ChampEtablissements), GesteEcran.Cle(EtapeDissolution, ChampTupa), GesteEcran.Cle(EtapeDomicile, ChampOccultes), GesteEcran.Cle(EtapeDirigeants, ChampConjoints),
            .. ChampsSociete.Append(ChampNomsDomaine).Select(c => GesteEcran.Cle(EtapeSociete, c)), .. ChampsFusion.Select(c => GesteEcran.Cle(EtapeFusion, c)), GesteEcran.Cle(EtapeBeneficiaires, ChampNatureBe), GesteEcran.Cle(EtapeBeneficiaires, ChampNouveauxBe), GesteEcran.Cle(EtapeBeneficiaires, ChampModifiesBe),
            GesteEcran.Cle(EtapeBeneficiaires, ChampPartantsBe), .. ChampsCommercant.Select(c => GesteEcran.Cle(EtapeCommercant, c))];
        if (dossier.Physique && horsCases.All(c => string.IsNullOrWhiteSpace(geste.Demande.Valeurs.GetValueOrDefault(c))))
            Rouge(EtapeCommercant, ChampVoie, "Saisissez au moins une modification : le domicile, le nom d'usage, le conjoint collaborateur ou la cessation temporaire dans « Commerçant » ; l'activité, le nom commercial, l'enseigne, " +
                                              "le nom de domaine ou l'adresse dans « Établissements » ; une mention d'office rapportée ou une reprise d'activité dans « Autres évènements ».");
        else if (!dossier.Physique && coches.Count == 0 && horsCases.All(c => string.IsNullOrWhiteSpace(geste.Demande.Valeurs.GetValueOrDefault(c))))
            Rouge(EtapeDirigeants, ChampDste, "Cochez au moins une modification : la V3 valide la modification des dirigeants (DSTE), le transfert du siège (TSSEP), " +
                                              "la modification du capital (CAPI), l'adresse d'un dirigeant (DOMID), la cessation d'activité (CESM), la dissolution " +
                                              "(DISS), la dénomination (DENO), les associés d'une société civile (ASCI), et, dans « Autres évènements », les statuts (MSTA), " +
                                              "les cessions, donations et transmissions de parts (CPAR, DONA, DEVO, PART), les apports (APPO), les pertes (PERT) et leurs suites. La forme, l'objet, " +
                                              "le sigle, la durée et l'exercice se saisissent dans « Société », les activités, enseignes et adresses dans « Établissements », et " +
                                              "les bénéficiaires effectifs dans leur section. L'achat d'un fonds et la location-gérance se saisissent dans « Établissements » et « Fonds repris », les fusions dans « Fusion, apport ».");
        var sansDateCommune = Coche(S(EtapeEvenements, ChampSansEffet));
        var effet = LireDate(EtapeEvenements, ChampEffet, !sansDateCommune);
        // RIG v2 admet qu'un commerçant déclare d'avance ce qu'il change (6901066, 6906127, 6916269 et 6877352 : la date d'effet suit la validation).
        if (effet > jour && dossier.Physique) avertissements.Add($"la date d'effet du {effet:dd/MM/yyyy} est après aujourd'hui.");
        else if (effet > jour) Rouge(EtapeEvenements, ChampEffet, "La date d'effet doit être antérieure ou égale à la date du jour.");
        // Les dirigeants peuvent changer à une autre date que le reste (MB1 6771682 : dénomination du 17/04/2025, administrateur parti le 01/04/2025).
        var effetPersonnes = LireDate(EtapeDirigeants, ChampEffetDirigeants, false) ?? effet;
        if (effetPersonnes > jour) Rouge(EtapeDirigeants, ChampEffetDirigeants, "La date d'effet doit être antérieure ou égale à la date du jour.");
        foreach (var (coche, etape, champs, libelle) in new[] { (personnes, EtapeDirigeants, new[] { ChampIdentites }.Prepend(ChampCumuls).Prepend(ChampChangements).Prepend(ChampPartants).Append(ChampEffetDirigeants).Append(ChampAutresNouveaux).Append(ChampNouveauxPm).Append(ChampRepresentants).Append(ChampChangementsRepresentant).ToArray(), ChampDste),
                                                                (tssep, EtapeSiege, ChampsSiege, ChampTssep), (capi, EtapeCapital, ChampsCapital, ChampCapi),
                                                                (domid || personnes, EtapeDomicile, new[] { ChampAutresDomiciles }, ChampDomid), (cesm, EtapeCessation, new[] { ChampDevenir, ChampFinSalaries }, ChampCesm),
                                                                (diss, EtapeDissolution, ChampsDissolution, ChampDiss),
                                                                (deno, EtapeDenomination, new[] { ChampNouvelleDenomination }, ChampDeno) })
            if (!coche && champs.FirstOrDefault(c => S(etape, c).Length > 0) is { } rempli)
                Rouge(etape, rempli, $"« {libelle} » n'est pas cochée : cochez-la, ou videz ce champ.");

        // Le dirigeant actif du dossier désigné par « fonction ; nom » ; null (et le champ en rouge) s'il n'y en a pas un et un seul.
        async Task<DirigeantInscrit?> DesignerAsync(string etape, string champ, string fonctionSaisie, string nomSaisi, string lequel, string prenomsSaisis = "")
        {
            var trouves = await DirigeantsAsync(geste, dossier.Id, fonctionSaisie.ToUpperInvariant(), nomSaisi, ct);
            // Deux associés d'une même famille : les prénoms les départagent.
            if (prenomsSaisis.Length > 0)
                trouves = [.. trouves.Where(t => string.Equals(t.Prenoms, prenomsSaisis, StringComparison.OrdinalIgnoreCase) || string.Equals(t.PrenomUsage, prenomsSaisis, StringComparison.OrdinalIgnoreCase))];
            if (trouves.Count == 1) return trouves[0];
            Rouge(etape, champ, trouves.Count == 0
                ? $"Aucun dirigeant actif « {fonctionSaisie.ToUpperInvariant()} » nommé « {nomSaisi} » n'est inscrit au dossier " +
                  $"{FormeLigne.NumeroGestion(dossier.Gestion)} : saisissez sa fonction et son nom tels qu'ils sont inscrits."
                : $"Deux dirigeants actifs « {fonctionSaisie.ToUpperInvariant()} » s'appellent « {nomSaisi} » au dossier : la V3 ne sait pas lequel {lequel}. Saisissez aussi ses prénoms.");
            return null;
        }

        // 4. DSTE : les dirigeants qui partent, ceux qui changent de fonction, le nouveau dirigeant.
        var partants = new List<DirigeantInscrit>();
        // La date de départ propre à une personne (28 demandes sur 2 574 depuis le 01/09/2025 en ont plusieurs : 6899224) ; sans elle, celle de la modification.
        var departs = new Dictionary<int, DateTime>();
        var changements = new List<(DirigeantInscrit Dirigeant, string Fonction, bool Interne)>();
        // La date d'effet propre à celui qui change de fonction (34 sur 1 153 depuis le 01/09/2025) ; vide : la date commune.
        var effetsChangement = new Dictionary<int, DateTime>();
        var cumuls = new List<Cumul>();
        var identites = new List<NouvelleIdentite>();
        var rangsChoisis = new List<(string Fonction, string Nom, string Prenoms, int Rang)>();
        List<Representants> representants = [];
        var saisisIdentites = 0;
        var saisisCumuls = 0;
        var nouveaux = new List<NouveauDirigeant>();
        var lignesNouveaux = 0;
        List<DirigeantPm> nouveauxPm = [];
        var saisisPm = 0;
        if (personnes)
        {
            // Le rang saisi sur la ligne d'une fonction prise ou ajoutée ; faux (et la grille en rouge) s'il n'est pas un nombre.
            bool RangChoisi(ListeSaisie.Ligne l, string champ, string fonction)
            {
                if (l[ColonneRangDirigeant].Length == 0) return true;
                if (!int.TryParse(l[ColonneRangDirigeant], NumberStyles.None, CultureInfo.InvariantCulture, out var rang) || rang is < 1 or > 999) { Rouge(EtapeDirigeants, champ, $"Ligne {l.Rang} : le rang « {l[ColonneRangDirigeant]} » doit être un nombre (1 pour le premier dirigeant)."); return false; }
                rangsChoisis.Add((fonction, l[ChampNom], l[ChampPrenoms], rang));
                return true;
            }
            // Une ligne de grille par dirigeant qui part : sa fonction (code de RIG v2) et son nom, tels qu'ils sont inscrits au dossier.
            var lignes = ListeSaisie.Lire(S(EtapeDirigeants, ChampPartants), EtapeDirigeants, ChampPartants, erreurs);
            foreach (var ligne in lignes)
            {
                if (new[] { ChampFonction, ChampNom }.Where(c => ligne[c].Length == 0).ToList() is { Count: > 0 } manquants)
                {
                    Rouge(EtapeDirigeants, ChampPartants, $"Ligne {ligne.Rang} : {Manquent(manquants)}");
                    continue;
                }
                if (await DesignerAsync(EtapeDirigeants, ChampPartants, ligne[ChampFonction], ligne[ChampNom], "part", ligne[ChampPrenoms]) is not { } partant) continue;
                if (partants.Any(p => p.Id == partant.Id)) { Rouge(EtapeDirigeants, ChampPartants, $"Ligne {ligne.Rang} : {ligne[ChampFonction]} {ligne[ChampNom]} est saisi deux fois."); continue; }
                if (ligne[ColonneDepart].Length > 0)
                {
                    if (ListeSaisie.Date(ligne[ColonneDepart]) is not { } depart || depart > jour) { Rouge(EtapeDirigeants, ChampPartants, $"Ligne {ligne.Rang} : « {ligne[ColonneDepart]} » n'est pas une date de départ (jj/mm/aaaa) antérieure ou égale à la date du jour."); continue; }
                    departs[partant.Id] = depart;
                }
                partants.Add(partant);
            }
            // Le dirigeant qui change de fonction (« fonction ; nom ; nouvelle fonction ») : le gérant qui devient liquidateur d'une dissolution.
            // Une ligne de grille par dirigeant qui change de fonction : sa fonction et son nom inscrits, sa nouvelle fonction.
            var lignesChangement = ListeSaisie.Lire(S(EtapeDirigeants, ChampChangements), EtapeDirigeants, ChampChangements, erreurs);
            foreach (var l in lignesChangement)
            {
                if (new[] { ChampFonction, ChampNom, ColonneNouvelleFonction }.Where(c => l[c].Length == 0).ToList() is { Count: > 0 } manquants)
                {
                    Rouge(EtapeDirigeants, ChampChangements, $"Ligne {l.Rang} : {Manquent(manquants)}");
                    continue;
                }
                var (fonctionActuelle, nomChange, ligne) = (l[ChampFonction], l[ChampNom], $"Ligne {l.Rang}");
                var nouvelle = l[ColonneNouvelleFonction].ToUpperInvariant();
                if (await FonctionAsync(geste, nouvelle, ct) is null)
                {
                    Rouge(EtapeDirigeants, ChampChangements, $"{ligne} : la fonction « {nouvelle} » n'existe pas dans RIG v2 (FONCTION_DIRIGEANT) : saisissez son code (LIQ, PRPM, DG, GERAN…).");
                    continue;
                }
                if (await DesignerAsync(EtapeDirigeants, ChampChangements, fonctionActuelle, nomChange, "change de fonction", l[ChampPrenoms]) is not { } change) continue;
                if (change.Fonction == nouvelle)
                    Rouge(EtapeDirigeants, ChampChangements, $"{ligne} : ce dirigeant est déjà « {nouvelle} ».");
                else if (partants.Any(p => p.Id == change.Id))
                    Rouge(EtapeDirigeants, ChampChangements, $"{ligne} : ce dirigeant part (« {ChampPartants} ») ; il ne change pas aussi de fonction.");
                else if (changements.Any(c => c.Dirigeant.Id == change.Id))
                    Rouge(EtapeDirigeants, ChampChangements, $"{ligne} : ce dirigeant change déjà de fonction sur une autre ligne.");
                else if (l[ChampEffet].Length > 0 && (ListeSaisie.Date(l[ChampEffet]) is not { } sonEffet || sonEffet > jour))
                    Rouge(EtapeDirigeants, ChampChangements, $"{ligne} : « {l[ChampEffet]} » n'est pas une date d'effet (jj/mm/aaaa) antérieure ou égale à la date du jour.");
                else if (RangChoisi(l, ChampChangements, nouvelle))
                {
                    if (ListeSaisie.Date(l[ChampEffet]) is { } effetPropre) effetsChangement[change.Id] = effetPropre;
                    changements.Add((change, nouvelle, Coche(l[ColonneInterne].ToLowerInvariant())));
                }
            }
            // Les nouveaux dirigeants personnes physiques (une cession ou une donation à plusieurs enfants), une ligne de grille chacun.
            foreach (var l in ListeSaisie.Lire(S(EtapeDirigeants, ChampAutresNouveaux), EtapeDirigeants, ChampAutresNouveaux, erreurs))
            {
                lignesNouveaux++;
                void RougeAutre(string message) => Rouge(EtapeDirigeants, ChampAutresNouveaux, $"Ligne {l.Rang} : {message}");
                var (domPays, refusPays) = await PaysAsync(geste, l[ChampDomPays], ct);
                if (refusPays is not null) { RougeAutre(refusPays); continue; }
                if (ChampsNouveau.Except([ChampNomUsage, ChampDepartement, ChampPays, ChampNationalite, ChampPiece, ChampPieceDate, ChampPieceNumero, ChampEntree, ChampDomPays]).Where(c => l[c].Length == 0 && !(c == ChampDomCp && domPays != "FRA")).ToList() is { Count: > 0 } manquants)
                { RougeAutre(Manquent(manquants)); continue; }
                if (await FonctionAsync(geste, l[ChampFonction].ToUpperInvariant(), ct) is null) { RougeAutre($"la fonction « {l[ChampFonction]} » n'existe pas dans RIG v2 (FONCTION_DIRIGEANT)."); continue; }
                if (ListeSaisie.Date(l[ChampNaissance]) is not { } nee || nee >= jour)
                { RougeAutre($"« {l[ChampNaissance]} » n'est pas une date de naissance (jj/mm/aaaa) antérieure à la date du jour."); continue; }
                // ULT_VRFAGEPP.cls:76-80 : l'âge révolu, 90 ans ou plus (le jour des 90 ans compte : intAge >= lcintAgeMax), ou moins de 18.
                if (nee.AddYears(18) > jour || nee.AddYears(90) <= jour) avertissements.Add($"le nouveau dirigeant a {(nee.AddYears(18) > jour ? "moins de 18" : "plus de 90")} ans (ULT_VRFAGEPP).");
                if (await PersonnesRcs.EtatCivilInconnuAsync(geste, l[ChampCivilite].ToUpperInvariant(), l[ChampPays].ToUpperInvariant(), l[ChampNationalite].ToUpperInvariant(), ct) is { } codeInconnu)
                { RougeAutre(codeInconnu); continue; }
                var (piece, _, erreurPiece) = EcrivainImmatriculation.LirePiece(l[ChampPiece], l[ChampPieceDate], l[ChampPieceNumero], ListeSaisie.Date, jour);
                if (erreurPiece is not null) { RougeAutre(erreurPiece); continue; }
                var entree = ListeSaisie.Date(l[ChampEntree]);
                // « - » : il est là depuis longtemps, sa date d'entrée n'est pas dite (29 arrivées sur 1 221 depuis le 01/09/2025).
                if (entree is null && l[ChampEntree].Length > 0 && l[ChampEntree] != Retiree) { RougeAutre($"« {l[ChampEntree]} » n'est pas une date d'entrée (jj/mm/aaaa)."); continue; }
                if (l[ChampEffet].Length > 0 && (ListeSaisie.Date(l[ChampEffet]) is not { } sonEffet || sonEffet > jour)) { RougeAutre($"« {l[ChampEffet]} » n'est pas une date d'effet (jj/mm/aaaa) antérieure ou égale à la date du jour."); continue; }
                if (!RangChoisi(l, ChampAutresNouveaux, l[ChampFonction].ToUpperInvariant())) continue;
                nouveaux.Add(new NouveauDirigeant(l[ChampFonction].ToUpperInvariant(), l[ChampCivilite].ToUpperInvariant(), l[ChampNom].ToUpperInvariant(), l[ChampPrenoms],
                    NulSiVide(l[ChampNomUsage]), nee, l[ChampLieu], NulSiVide(l[ChampDepartement]), NulSiVide(l[ChampPays].ToUpperInvariant()),
                    NulSiVide(l[ChampNationalite].ToUpperInvariant()), l[ChampDomVoie], l[ChampDomCp], l[ChampDomCommune], piece, entree, domPays, Coche(l[ColonneInterne].ToLowerInvariant()), l[ChampEntree] == Retiree, ListeSaisie.Date(l[ChampEffet])));
            }
            // Une société dirigeante peut changer de siège sous le seul évènement des dirigeants (6990781, 6944744) : sa nouvelle adresse suffit.
            var demenageAussi = S(EtapeDomicile, ChampAutresDomiciles).Length > 0;
            // Un évènement dont l'agent écrit lui-même la mention peut ne nommer personne ici (6946315 : le nouveau siège d'un associé personne morale).
            var texteSaisi = ListeSaisie.Lire(S(EtapeAutres, ChampAutres), EtapeAutres, ChampAutres, []).Any(l => l[ColonneEvenement].ToUpperInvariant() is "DSTE" or "ASCI" or "ASSO" or "CAC" or "DGIE" or "MGIE" && l[ColonneTexteMention].Length > 0);
            // Les nouveaux dirigeants personnes morales (RDPM_1C) et leurs représentants permanents, une ligne de grille chacun (DirigeantsV2.cs).
            (nouveauxPm, saisisPm) = await LirePmAsync(geste, EtapeDirigeants, ChampNouveauxPm, S(EtapeDirigeants, ChampNouveauxPm), ChampRepresentants,
                S(EtapeDirigeants, ChampRepresentants), jour, erreurs, ct);
            // Les fonctions ajoutées (« C ») : d'un dirigeant inscrit, ou d'une personne qui arrive dans cette modification (6986501 : directeur général, et aussi administrateur).
            foreach (var l in ListeSaisie.Lire(S(EtapeDirigeants, ChampCumuls), EtapeDirigeants, ChampCumuls, erreurs))
            {
                saisisCumuls++;
                void RougeCumul(string message) => Rouge(EtapeDirigeants, ChampCumuls, $"Ligne {l.Rang} : {message}");
                if (new[] { ChampFonction, ChampNom, ColonneFonctionAjoutee }.Where(c => l[c].Length == 0).ToList() is { Count: > 0 } manquants) { RougeCumul(Manquent(manquants)); continue; }
                var (actuelle, ajoutee) = (l[ChampFonction].ToUpperInvariant(), l[ColonneFonctionAjoutee].ToUpperInvariant());
                if (await FonctionAsync(geste, ajoutee, ct) is null) { RougeCumul($"la fonction « {ajoutee} » n'existe pas dans RIG v2 (FONCTION_DIRIGEANT)."); continue; }
                DateTime? effetCumul = null;
                if (l[ChampEffet].Length > 0 && ((effetCumul = ListeSaisie.Date(l[ChampEffet])) is null || effetCumul > jour)) { RougeCumul($"« {l[ChampEffet]} » n'est pas une date d'effet (jj/mm/aaaa) antérieure ou égale à la date du jour."); continue; }
                var arrive = nouveaux.Any(n => n.Fonction == actuelle && string.Equals(n.Nom, l[ChampNom], StringComparison.OrdinalIgnoreCase)) || nouveauxPm.Any(p => p.Fonction == actuelle && string.Equals(p.Denomination, l[ChampNom], StringComparison.OrdinalIgnoreCase));
                var inscrit = arrive ? null : await DesignerAsync(EtapeDirigeants, ChampCumuls, actuelle, l[ChampNom], "ajoute une fonction", l[ChampPrenoms]);
                if (!arrive && inscrit is null) continue;
                if (actuelle == ajoutee) { RougeCumul($"ce dirigeant est déjà « {ajoutee} »."); continue; }
                if ((await DirigeantsAsync(geste, dossier.Id, ajoutee, l[ChampNom], ct)).Any(d => partants.All(p => p.Id != d.Id) && string.Equals(d.Prenoms, inscrit?.Prenoms ?? l[ChampPrenoms], StringComparison.OrdinalIgnoreCase)))
                { RougeCumul($"« {l[ChampNom]} » est déjà inscrit « {ajoutee} » au dossier."); continue; }
                if (!RangChoisi(l, ChampCumuls, ajoutee)) continue;
                var (pieceCumul, _, erreurPieceCumul) = EcrivainImmatriculation.LirePiece(l[ChampPiece], l[ChampPieceDate], l[ChampPieceNumero], ListeSaisie.Date, jour);
                if (erreurPieceCumul is not null) { RougeCumul(erreurPieceCumul); continue; }
                cumuls.Add(new Cumul(inscrit, actuelle, l[ChampNom], l[ChampPrenoms], ajoutee, effetCumul, Coche(l[ColonneInterne].ToLowerInvariant()), pieceCumul));
            }
            foreach (var l in ListeSaisie.Lire(S(EtapeDirigeants, ChampIdentites), EtapeDirigeants, ChampIdentites, erreurs))
            {
                saisisIdentites++;
                void RougeIdentite(string message) => Rouge(EtapeDirigeants, ChampIdentites, $"Ligne {l.Rang} : {message}");
                if (new[] { ChampFonction, ChampNom }.Where(c => l[c].Length == 0).ToList() is { Count: > 0 } manquants) { RougeIdentite(Manquent(manquants)); continue; }
                if (l.Vide(ColonneNouveauNom, ColonneNouveauxPrenoms, ColonneNouvelUsage, ColonneNouvelleForme)) { RougeIdentite("saisissez ce qui change : son nom, ses prénoms, son nom d'usage, ou la forme juridique d'une personne morale."); continue; }
                if (await DesignerAsync(EtapeDirigeants, ChampIdentites, l[ChampFonction], l[ChampNom], "change d'identité", l[ChampPrenoms]) is not { } d) continue;
                if (d.FormePm is null && l[ColonneNouvelleForme].Length > 0) { RougeIdentite("une personne physique n'a pas de forme juridique."); continue; }
                if (l[ColonneNouvelleForme].Length > 0 && await FormeAsync(geste, l[ColonneNouvelleForme].ToUpperInvariant(), ct) is null) { RougeIdentite($"la forme juridique « {l[ColonneNouvelleForme]} » n'existe pas dans RIG v2 (FORME_JURIDIQUE_UTI)."); continue; }
                if (partants.Any(p => p.Id == d.Id) || changements.Any(c => c.Dirigeant.Id == d.Id)) { RougeIdentite("ce dirigeant part ou change de fonction dans cette modification."); continue; }
                identites.Add(new NouvelleIdentite(d, l[ColonneNouveauNom].ToUpperInvariant(), l[ColonneNouveauxPrenoms], l[ColonneNouvelUsage], l[ColonneNouvelleForme].ToUpperInvariant()));
            }
            representants = await LireRepresentantsAsync(geste, dossier.Id, S(EtapeDirigeants, ChampChangementsRepresentant), jour, erreurs, DesignerAsync, ct);
            if (S(EtapeDirigeants, ChampChangementsRepresentant).Length == 0 && !demenageAussi && lignesNouveaux == 0 && saisisCumuls == 0 && saisisIdentites == 0 && !texteSaisi && lignes.Count == 0 && lignesChangement.Count == 0 && saisisPm == 0)
                Rouge(EtapeDirigeants, ChampPartants, "Une modification des dirigeants nomme au moins un dirigeant qui part, un dirigeant qui change de fonction ou en prend une de plus, " +
                                                      "un nouveau dirigeant ou un nouveau dirigeant personne morale.");
        }

        // 4 bis. La société, ses établissements, les adresses confidentielles, les bénéficiaires effectifs ; puis les autres évènements, qui peuvent donner à chacun sa date et son texte.
        List<(string Fonction, string Nom)> arrivants = [.. nouveaux.Select(n => (n.Fonction, n.Nom)), .. changements.Select(c => (c.Fonction, c.Dirigeant.Patronyme)), .. cumuls.Select(c => (c.Fonction, c.Dirigeant?.Patronyme ?? c.Nom))];
        var societe = await LireSocieteAsync(geste, dossier, demande.Code, arrivants, tssep, jour, erreurs, avertissements, capi, ct);
        if (RefusTransformation(dossier, societe) is { } incomplete) Rouge(incomplete.Etape, incomplete.Champ, incomplete.Message);
        if (tssep && dossier.Vers is { DevientSecondaire: true }) Rouge(EtapeSiege, ChampTssep, $"Le siège part dans un autre ressort : décochez-le, et saisissez TSSEP à l'étape « {EtapeEtablissements} » avec le greffe qui le reçoit.");
        var commercant = await LireCommercantAsync(geste, dossier, societe, erreurs, ct);
        var beneficiaires = await LireBeneficiairesAsync(geste, dossier, arrivants, jour, erreurs, avertissements, ct);
        var observations = await EcrivainImmatriculation.LireObservationsAsync(geste, EtapeAutres, S(EtapeAutres, ChampObservations), erreurs, ct);
        var autres = await LireAutresAsync(geste, dossier, jour, [.. coches, .. societe.Evenements.Select(e => e.Code)], erreurs, ct);
        // Seule une déclaration de bénéficiaires, avec ce qui l'accompagne, se passe de date d'effet.
        if (sansDateCommune)
        {
            if (effet is not null || beneficiaires is null || coches.Count > 0 || societe.Evenements.Count > 0 || !autres.All(a => AvecBeneficiaires.Contains(a.Code)))
                Rouge(EtapeEvenements, ChampSansEffet, "Seule une déclaration de bénéficiaires s'inscrit sans date d'effet : décochez cette case, et donnez la date.");
            effet = jour;
        }
        var historiques = autres.Where(a => a.Historique is not null).DistinctBy(a => a.Code).ToDictionary(a => a.Code, a => a.Historique!.Value);
        var diffusions = autres.Where(a => a.Diffusee is not null).DistinctBy(a => a.Code).ToDictionary(a => a.Code, a => a.Diffusee);
        var precisions = autres.Where(a => a.Precise).ToDictionary(a => a.Code);

        // 5. TSSEP : la nouvelle adresse du siège. Le siège et l'établissement principal actifs servent aussi à la cessation (CESM) et à la
        // dissolution (DISS, liquidation au siège).
        var etablissementsActifs = tssep || cesm || diss ? await EtablissementsAsync(geste, dossier.Id, ct) : [];
        Etablissement? siegeActuel = etablissementsActifs.FirstOrDefault(e => EstSiege(e.Type)), principalActuel = etablissementsActifs.FirstOrDefault(e => EstPrincipal(e.Type));
        string voie = "", codePostal = "", commune = "", nic = "", devenirSiege = "F";
        DateTime? finSalaries = null;
        DateTime? debutSiege = null;
        Domiciliation? domiciliation = null;
        if (tssep)
        {
            voie = Requis(EtapeSiege, ChampVoie);
            codePostal = Requis(EtapeSiege, ChampCodePostal);
            commune = Requis(EtapeSiege, ChampCommune);
            if (codePostal.Length > 0 && !(codePostal.Length == 5 && codePostal.All(char.IsAsciiDigit)))
                Rouge(EtapeSiege, ChampCodePostal, $"« {codePostal} » n'est pas un code postal : cinq chiffres.");
            nic = S(EtapeSiege, ChampNic);
            if (S(EtapeSiege, ChampOrigineSiege) != Retiree && await OrigineInconnueAsync(geste, S(EtapeSiege, ChampOrigineSiege).ToUpperInvariant(), ct) is { } origineInconnue) Rouge(EtapeSiege, ChampOrigineSiege, char.ToUpperInvariant(origineInconnue[0]) + origineInconnue[1..]);
            if (S(EtapeSiege, ChampNatureSiege) != Retiree && await EtablissementsRcs.NatureInconnueAsync(geste, S(EtapeSiege, ChampNatureSiege), ct) is { } natureInconnue) Rouge(EtapeSiege, ChampNatureSiege, natureInconnue);
            if (S(EtapeSiege, ChampNafSiege) != Retiree && await EtablissementsRcs.NafInconnuAsync(geste, S(EtapeSiege, ChampNafSiege).ToUpperInvariant(), ct) is { } nafInconnu) Rouge(EtapeSiege, ChampNafSiege, nafInconnu);
            domiciliation = LireDomiciliation(c => S(EtapeSiege, c), jour, (champ, message) => Rouge(EtapeSiege, champ, message));
            debutSiege = LireDate(EtapeSiege, ChampDebutSiege, false);
            if (S(EtapeSiege, ChampDevenirSiege) is { Length: > 0 } texteDevenirSiege)
            {
                if (DevenirsSiege.FirstOrDefault(x => string.Equals(x.Libelle, texteDevenirSiege, StringComparison.OrdinalIgnoreCase)) is { Code: { } sien }) devenirSiege = sien;
                else Rouge(EtapeSiege, ChampDevenirSiege, $"« {texteDevenirSiege} » n'est pas un devenir de l'ancien établissement : {string.Join(", ", DevenirsSiege.Select(x => $"« {x.Libelle} »"))}.");
            }
            finSalaries = LireDate(EtapeSiege, ChampFinSalaries, false);
            if (S(EtapeSiege, ChampPrecisionSiege).Length > 0 && S(EtapeSiege, ChampDevenirSiege).Length > 0 && devenirSiege != "A") Rouge(EtapeSiege, ChampPrecisionSiege, "La précision du devenir ne se donne que pour « Autre ».");
            else if (S(EtapeSiege, ChampPrecisionSiege).Length > 0) devenirSiege = "A";
            if (S(EtapeSiege, ChampNicAncien) is { Length: > 0 } nicAncien)
            {
                if (devenirSiege != "SEC") Rouge(EtapeSiege, ChampNicAncien, "L'ancien établissement ne reprend un NIC que s'il devient un établissement secondaire.");
                else if (!(nicAncien.Length == 5 && nicAncien.All(char.IsAsciiDigit))) Rouge(EtapeSiege, ChampNicAncien, $"« {nicAncien} » n'est pas un NIC : cinq chiffres.");
            }
            if (nic.Length > 0 && nic != Retiree && !(nic.Length == 5 && nic.All(char.IsAsciiDigit)))
                Rouge(EtapeSiege, ChampNic, $"« {nic} » n'est pas un NIC : cinq chiffres.");
            if (siegeActuel is null)
                Rouge(EtapeSiege, ChampVoie, $"Le dossier {FormeLigne.NumeroGestion(dossier.Gestion)} n'a pas de siège inscrit (SPM) : son transfert ne peut pas être enregistré.");
            else if (voie.Length > 0 && string.Equals(siegeActuel.Voie, voie, StringComparison.OrdinalIgnoreCase) && siegeActuel.CodePostal == codePostal
                     && string.Equals(siegeActuel.Commune, commune, StringComparison.OrdinalIgnoreCase)
                     && string.Equals((await AdresseLueAsync(geste, siegeActuel.IdAdresse, ct)).Numero, S(EtapeSiege, ChampNumeroVoie), StringComparison.OrdinalIgnoreCase))
                Rouge(EtapeSiege, ChampVoie, "Le siège est déjà à cette adresse : un transfert change l'adresse du siège.");
        }

        // 6. CAPI : le nouveau capital.
        (bool EstPm, decimal? Montant, string? Monnaie, bool Variable, decimal? Minimum) capitalActuel = (false, null, null, false, null);
        decimal? capital = null, minimum = null;
        var variable = Coche(S(EtapeCapital, ChampVariable));
        var monnaie = S(EtapeCapital, ChampMonnaie).ToUpperInvariant();
        if (capi)
        {
            capitalActuel = await CapitalAsync(geste, dossier.Id, ct);
            if (monnaie.Length == 0) monnaie = capitalActuel.Monnaie ?? "EUR";
            if (S(EtapeCapital, ChampCapital) is { Length: > 0 } texteCapital)
            {
                if (!decimal.TryParse(texteCapital.Replace(" ", "", StringComparison.Ordinal).Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out var c))
                    Rouge(EtapeCapital, ChampCapital, $"« {texteCapital} » n'est pas un montant.");
                else if (c <= 0) Rouge(EtapeCapital, ChampCapital, "Le capital doit être positif.");
                else capital = decimal.Round(c, 2);
            }
            else if (!variable) Rouge(EtapeCapital, ChampCapital, Obligatoire($"{EtapeCapital} › {ChampCapital}"));
            // Le minimum statutaire d'un capital variable (les 30 capitaux variables modifiés depuis 2025 en portent un, sans montant) ; sans saisie, celui du dossier reste.
            if (S(EtapeCapital, ChampCapitalMinimum) is { Length: > 0 } texteMinimum)
            {
                if (!variable) Rouge(EtapeCapital, ChampCapitalMinimum, "Le capital minimum statutaire ne se saisit que pour un capital variable : cochez « Capital variable », ou videz-le.");
                else if (!decimal.TryParse(texteMinimum.Replace(" ", "", StringComparison.Ordinal).Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out var mini) || mini <= 0)
                    Rouge(EtapeCapital, ChampCapitalMinimum, "Le capital minimum statutaire n'est pas un montant positif.");
                else minimum = decimal.Round(mini, 2);
            }
            else if (variable) minimum = capitalActuel.Minimum;
            if (!capitalActuel.EstPm)
                Rouge(EtapeCapital, ChampCapital, $"Le dossier {FormeLigne.NumeroGestion(dossier.Gestion)} n'a pas d'inscrit personne morale (INSCRIT_PM) : son capital ne peut pas être modifié.");
            else if (capital is not null && capital == capitalActuel.Montant && variable == capitalActuel.Variable && minimum == (variable ? capitalActuel.Minimum : null) && monnaie == (capitalActuel.Monnaie ?? monnaie))
                Rouge(EtapeCapital, ChampCapital, $"Le capital inscrit est déjà de {Montant(capital.Value)} {monnaie} : une modification du capital le change.");
        }

        // Une adresse saisie dans l'étape <paramref name="etape"/> : la voie, le code postal (cinq chiffres) et la commune obligatoires.
        async Task<AdresseSaisie?> LireAdresseAsync(string etape)
        {
            var (pays, refusPays) = await PaysAsync(geste, S(etape, ColonnePaysAdresse), ct);
            if (refusPays is not null) { Rouge(etape, ColonnePaysAdresse, char.ToUpperInvariant(refusPays[0]) + refusPays[1..]); return null; }
            var (voieSaisie, cpSaisi, communeSaisie) = (Requis(etape, ChampVoie), pays == "FRA" ? Requis(etape, ChampCodePostal) : S(etape, ChampCodePostal), Requis(etape, ChampCommune));
            if (pays == "FRA" && cpSaisi.Length > 0 && !(cpSaisi.Length == 5 && cpSaisi.All(char.IsAsciiDigit)))
            {
                Rouge(etape, ChampCodePostal, $"« {cpSaisi} » n'est pas un code postal : cinq chiffres.");
                return null;
            }
            return voieSaisie.Length > 0 && (cpSaisi.Length > 0 || pays != "FRA") && communeSaisie.Length > 0
                ? new AdresseSaisie(S(etape, ChampNumeroVoie), S(etape, ChampTypeVoie), voieSaisie, S(etape, ChampComplement), cpSaisi, communeSaisie, pays, S(etape, ColonneAvantVoie)) : null;
        }

        // 6c. DOMID (2RDIR_S1, type « M ») : le dirigeant qui déménage et sa nouvelle adresse personnelle.
        var demenagements = new List<(DirigeantInscrit Dirigeant, AdresseSaisie Adresse, DateTime? Effet, bool Interne)>();
        if (domid || S(EtapeDomicile, ChampAutresDomiciles).Length > 0 && personnes)
        {
            var lignesDomicile = ListeSaisie.Lire(S(EtapeDomicile, ChampAutresDomiciles), EtapeDomicile, ChampAutresDomiciles, erreurs);
            if (lignesDomicile.Count == 0) Rouge(EtapeDomicile, ChampAutresDomiciles, "Dites qui déménage : choisissez la personne inscrite, puis sa nouvelle adresse.");
            // Une ligne par fonction qui déménage (un couple d'associés : MD1 6513105, trois lignes « M »).
            foreach (var l in lignesDomicile)
            {
                void RougeLigne(string message) => Rouge(EtapeDomicile, ChampAutresDomiciles, $"Ligne {l.Rang} : {message}");
                var (pays, refusPays) = await PaysAsync(geste, l[ColonnePaysAdresse], ct);
                if (refusPays is not null) { RougeLigne(refusPays); continue; }
                DateTime? sonEffet = null;
                if (l[ChampEffet].Length > 0 && ((sonEffet = ListeSaisie.Date(l[ChampEffet])) is null || sonEffet > jour)) { RougeLigne($"« {l[ChampEffet]} » n'est pas une date d'effet (jj/mm/aaaa) antérieure ou égale à la date du jour."); continue; }
                if (new[] { ChampFonction, ChampNom, ChampVoie, ChampCodePostal, ChampCommune }.Where(c => l[c].Length == 0 && !(c == ChampCodePostal && pays != "FRA") && !(c == ChampVoie && l[ChampComplement].Length > 0) /* l'adresse tenue dans son complément : 6928246 */).ToList() is { Count: > 0 } manquants)
                { RougeLigne(Manquent(manquants)); continue; }
                if (pays == "FRA" && !(l[ChampCodePostal].Length == 5 && l[ChampCodePostal].All(char.IsAsciiDigit))) { RougeLigne($"« {l[ChampCodePostal]} » n'est pas un code postal : cinq chiffres."); continue; }
                if (await PersonnesRcs.TypeVoieInconnuAsync(geste, l[ChampTypeVoie], ct) is { } typeVoieInconnu) { RougeLigne(typeVoieInconnu); continue; }
                if (await DesignerAsync(EtapeDomicile, ChampAutresDomiciles, l[ChampFonction], l[ChampNom], "déménage", l[ChampPrenoms]) is not { } autre) continue;
                var adresse = new AdresseSaisie(l[ChampNumeroVoie], l[ChampTypeVoie], l[ChampVoie], l[ChampComplement], l[ChampCodePostal], l[ChampCommune], pays, l[ColonneAvantVoie]);
                if (demenagements.Any(d => d.Dirigeant.Id == autre.Id)) RougeLigne("ce dirigeant déménage déjà sur une autre ligne.");
                else if (partants.Any(p => p.Id == autre.Id)) RougeLigne("ce dirigeant part : sa nouvelle adresse ne s'inscrit pas.");
                else if (await MemeAdresseAsync(geste, autre.IdAdresse, adresse, ct)) RougeLigne("ce dirigeant habite déjà à cette adresse.");
                else demenagements.Add((autre, adresse, sonEffet, Coche(l[ColonneInterne].ToLowerInvariant())));
            }
        }

        // La fiche rouverte sans rien y changer (ChampRevus).
        var revus = new List<(DirigeantInscrit Dirigeant, DateTime? Effet, bool Interne)>();
        foreach (var l in ListeSaisie.Lire(S(EtapeDirigeants, ChampRevus), EtapeDirigeants, ChampRevus, erreurs))
        {
            void RougeRevu(string message) => Rouge(EtapeDirigeants, ChampRevus, $"Ligne {l.Rang} : {message}");
            if (new[] { ChampFonction, ChampNom }.Where(c => l[c].Length == 0).ToList() is { Count: > 0 } manquants) { RougeRevu(Manquent(manquants)); continue; }
            DateTime? sonEffet = null;
            if (l[ChampEffet].Length > 0 && ((sonEffet = ListeSaisie.Date(l[ChampEffet])) is null || sonEffet > jour)) { RougeRevu($"« {l[ChampEffet]} » n'est pas une date d'effet (jj/mm/aaaa) antérieure ou égale à la date du jour."); continue; }
            var sonRang = 0;
            if (l[ColonneRangDirigeant].Length > 0 && !(int.TryParse(l[ColonneRangDirigeant], NumberStyles.None, CultureInfo.InvariantCulture, out sonRang) && sonRang is >= 1 and <= 999)) { RougeRevu($"le rang « {l[ColonneRangDirigeant]} » doit être un nombre (1 pour le premier dirigeant)."); continue; }
            if (await DesignerAsync(EtapeDirigeants, ChampRevus, l[ChampFonction], l[ChampNom], "a été revu", l[ChampPrenoms]) is not { } revu) continue;
            if (revus.Any(r => r.Dirigeant.Id == revu.Id)) { RougeRevu($"{l[ChampFonction]} {l[ChampNom]} est saisi deux fois."); continue; }
            if (partants.Any(p => p.Id == revu.Id) || changements.Any(c => c.Dirigeant.Id == revu.Id) || identites.Any(i => i.Dirigeant.Id == revu.Id) || demenagements.Any(d => d.Dirigeant.Id == revu.Id) || representants.Any(r => r.Societe.Id == revu.Id))
            { RougeRevu($"{l[ChampNom]} change déjà dans cette modification : sa fiche n'est pas « sans changement ». Retirez cette ligne."); continue; }
            if (sonRang > 0) rangsChoisis.Add((revu.Fonction, l[ChampNom], l[ChampPrenoms], sonRang));
            revus.Add((revu, sonEffet, Coche(l[ColonneInterne].ToLowerInvariant())));
        }

        // L'adresse confidentielle d'un représentant permanent : il est inscrit pour cette société, ou il arrive dans cette modification.
        foreach (var o in societe.Occultes.Where(o => o.Representant.Length > 0))
        {
            var connus = new List<Representant>(representants.Where(r => r.Societe.Fonction == o.Fonction && string.Equals(r.Societe.Patronyme, o.Nom, StringComparison.OrdinalIgnoreCase)).SelectMany(r => r.Nouveaux));
            foreach (var d in await DirigeantsAsync(geste, dossier.Id, o.Fonction, o.Nom, ct)) connus.AddRange((await RepresentantsInscritsAsync(geste, d.Id, ct)).Select(r => r.Qui));
            if (!connus.Any(q => EstNomme(q, o.Representant))) Rouge(EtapeDomicile, ChampOccultes, $"« {o.Representant} » n'est pas un représentant permanent de {o.Nom}, et n'arrive pas dans cette modification.");
        }

        // Sans DOMID ni RUEDI, une personne qui déménage n'aurait ni évènement ni mention ; une société dirigeante a la sienne dans celle des dirigeants.
        if (!domid && demenagements.FirstOrDefault(d => d.Dirigeant.FormePm is null) is { Dirigeant: { } sansMention })
            Rouge(EtapeDomicile, ChampAutresDomiciles, $"{sansMention.Patronyme} {sansMention.Prenoms} déménage : cochez « {ChampDomid} », sa nouvelle adresse a sa mention.");

        // 6d. CESM : la cessation totale d'activité, sans transfert du siège ; l'établissement principal fermé et son devenir.
        var devenir = "F";
        if (cesm)
        {
            if (await CessationAsync(geste, dossier.Id, ct) is { } dejaCesse)
                Rouge(EtapeCessation, ChampCesm, $"L'activité de la société a déjà cessé le {dejaCesse:dd/MM/yyyy} (dossier {FormeLigne.NumeroGestion(dossier.Gestion)}) : " +
                                                 "une cessation d'activité ne s'inscrit qu'une fois.");
            else if (principalActuel is null)
                Rouge(EtapeCessation, ChampCesm, $"Le dossier {FormeLigne.NumeroGestion(dossier.Gestion)} n'a pas d'établissement principal ouvert (EPM) : la cessation " +
                                                 "d'activité ferme l'établissement principal.");
            if (tssep)
                Rouge(EtapeCessation, ChampCesm, "La cessation d'activité ferme l'établissement principal que le transfert du siège recopie à la nouvelle adresse : " +
                                                 "validez le transfert dans une autre modification.");
            finSalaries = LireDate(EtapeCessation, ChampFinSalaries, false);
            if (S(EtapeCessation, ChampDevenir) is { Length: > 0 } texteDevenir)
            {
                if (Devenirs.FirstOrDefault(x => string.Equals(x.Libelle, texteDevenir, StringComparison.OrdinalIgnoreCase)) is { Code: { } code }) devenir = code;
                else Rouge(EtapeCessation, ChampDevenir, $"« {texteDevenir} » n'est pas un devenir de l'établissement : {string.Join(", ", Devenirs.Select(x => $"« {x.Libelle} »"))}.");
            }
        }

        // 6e. DISS : l'inscrit PM pas encore dissous, le journal d'annonces légales, le lieu de liquidation.
        (bool EstPm, DateTime? Dissolution) inscritPm = (false, null);
        string journal = "", lieuLiquidation = LieuSiege;
        DateTime? dateJal = null;
        AdresseSaisie? autreAdresse = null;
        if (diss)
        {
            inscritPm = await DissolutionAsync(geste, dossier.Id, ct);
            if (!inscritPm.EstPm)
                Rouge(EtapeDissolution, ChampDiss, $"Le dossier {FormeLigne.NumeroGestion(dossier.Gestion)} n'a pas d'inscrit personne morale (INSCRIT_PM) : sa dissolution ne " +
                                                   "peut pas être inscrite.");
            else if (inscritPm.Dissolution is { } dejaDissoute)
                Rouge(EtapeDissolution, ChampDiss, $"La société est déjà dissoute depuis le {dejaDissoute:dd/MM/yyyy} : une dissolution ne s'inscrit qu'une fois.");
            // Une société immatriculée ici à titre secondaire est dissoute sur la foi de son greffe principal : son journal n'est pas exigé (6999548).
            journal = (dossier.Secondaire ? S(EtapeDissolution, ChampJal) : Requis(EtapeDissolution, ChampJal)).ToUpperInvariant();
            if (journal.Length > 0 && !await JournalAsync(geste, journal, ct))
                Rouge(EtapeDissolution, ChampJal, $"Le journal « {journal} » n'existe pas dans RIG v2 (JOURNAL_ANNONCES) : saisissez son code (AF.FR, INFO…).");
            dateJal = LireDate(EtapeDissolution, ChampDateJal, !dossier.Secondaire);
            // fix-ok: cause mesurée -- RIG v2 inscrit une dissolution dont l'avis est programmé (5 des 17 relues : 7001515, 7002988, 7003059, 7003928, 7005778) ; la V3 les refusait.
            if (dateJal > jour) avertissements.Add($"l'avis au journal d'annonces légales est daté du {dateJal:dd/MM/yyyy}, après aujourd'hui.");
            // Ni lieu ni adresse de liquidation tant que l'agent ne les dit pas (7 MB2 DISS sur 8 depuis 2025).
            if (dossier.Secondaire && S(EtapeDissolution, ChampLieuLiquidation).Length == 0) lieuLiquidation = "";
            if (S(EtapeDissolution, ChampLieuLiquidation) is { Length: > 0 } texteLieu)
            {
                if (new[] { LieuSiege, LieuLiquidateur, LieuAutre }.FirstOrDefault(l => string.Equals(l, texteLieu, StringComparison.OrdinalIgnoreCase)) is { } lu) lieuLiquidation = lu;
                else Rouge(EtapeDissolution, ChampLieuLiquidation, $"« {texteLieu} » n'est pas un lieu de liquidation : « {LieuSiege} », « {LieuLiquidateur} » ou « {LieuAutre} ».");
            }
            if (lieuLiquidation == LieuAutre) autreAdresse = await LireAdresseAsync(EtapeDissolution);
            // L'adresse du liquidateur que l'agent écrit autrement que la sienne (7005778).
            else if (lieuLiquidation == LieuLiquidateur && S(EtapeDissolution, ChampVoie).Length > 0) autreAdresse = await LireAdresseAsync(EtapeDissolution);
            else if (ChampsAdresse.FirstOrDefault(c => S(EtapeDissolution, c).Length > 0) is { } adresseRemplie)
                Rouge(EtapeDissolution, adresseRemplie, $"L'adresse de liquidation ne se saisit que pour « {LieuAutre} » ou « {LieuLiquidateur} » : choisissez-la, ou videz ce champ.");
            if (lieuLiquidation == LieuSiege && siegeActuel is null)
                Rouge(EtapeDissolution, ChampLieuLiquidation, $"Le dossier {FormeLigne.NumeroGestion(dossier.Gestion)} n'a pas de siège inscrit (SPM) : choisissez " +
                                                             $"« {LieuLiquidateur} » ou « {LieuAutre} ».");
            if (lieuLiquidation == LieuLiquidateur && !changements.Any(c => c.Fonction == FonctionLiquidateur) && !cumuls.Any(c => c.Fonction == FonctionLiquidateur) && !nouveaux.Any(n => n.Fonction == FonctionLiquidateur))
                Rouge(EtapeDissolution, ChampLieuLiquidation, $"Aucun liquidateur (fonction {FonctionLiquidateur}) n'est nommé dans « {EtapeDirigeants} » : nommez-le, ou " +
                                                             $"choisissez « {LieuSiege} » ou « {LieuAutre} ».");
        }

        // 6f. DENO : l'inscrit PM du dossier et sa dénomination, la nouvelle obligatoire et différente (BodaccDeno, ULT_GERBODIMR.cls:1689 :
        // RIG v2 ne publie qu'une dénomination changée ; comparaison exacte, comme VB6), pas plus longue que la fiche entreprise ne la garde.
        (bool EstPm, string Denomination) inscritDeno = (false, "");
        var nouvelleDenomination = "";
        if (deno)
        {
            inscritDeno = await DenominationAsync(geste, dossier.Id, ct);
            nouvelleDenomination = Requis(EtapeDenomination, ChampNouvelleDenomination);
            if (!inscritDeno.EstPm)
                Rouge(EtapeDenomination, ChampDeno, $"Le dossier {FormeLigne.NumeroGestion(dossier.Gestion)} n'a pas d'inscrit personne morale (INSCRIT_PM) : sa " +
                                                   "dénomination ne peut pas être modifiée.");
            else if (nouvelleDenomination.Length > 0 && string.Equals(nouvelleDenomination, inscritDeno.Denomination, StringComparison.Ordinal))
                Rouge(EtapeDenomination, ChampNouvelleDenomination, $"La société s'appelle déjà « {inscritDeno.Denomination} » : saisissez sa nouvelle dénomination.");
            if (nouvelleDenomination.Length > LongueurDenomination)
                Rouge(EtapeDenomination, ChampNouvelleDenomination, $"La dénomination a {nouvelleDenomination.Length} caractères : la fiche entreprise de RIG v2 en " +
                                                                    $"garde {LongueurDenomination} au plus (ENTRP_DESIGNATION).");
        }

        // 6g. Les actes déposés (2RACT), une ligne de grille chacun : la pièce connue de ABREGE_PIECE (combo ultAbregePiece, comme le dépôt
        // d'actes : DepotsRcsV2.PieceExisteAsync), la date de l'acte facultative mais lisible et pas après le jour. Leur description est celle
        // de RIG v2 : le libellé développé de la pièce, suivi de « du <date> » quand elle est datée (RIG_DEV, dépôt A2025/012461 : « Décision(s) de
        // L'agent de RIG v2 peut le corriger (6817525 : « Décision(s) de l'actionnaire du 21/10/2024 ») : la colonne « Intitulé », inscrite telle quelle.
        // l'associé unique   du 08/09/2025 », R_ABREGEPIEC_DEVELOPPE_EDIT gardé tel quel, ses blancs compris ; A2026/004028 : « Statuts mis à jour »).
        var actes = new List<(string Piece, DateTime? Date, string Description, string? Nature, string? Forme)>();
        foreach (var l in ListeSaisie.Lire(S(EtapeActes, ChampActes), EtapeActes, ChampActes, erreurs))
        {
            void RougeActe(string message) => Rouge(EtapeActes, ChampActes, $"Ligne {l.Rang} : {message}");
            var piece = l[ColonnePiece].ToUpperInvariant();
            if (piece.Length == 0) { RougeActe(Manquent([ColonnePiece])); continue; }
            if (await PieceAsync(geste, piece, ct) is not { } developpe)
            {
                RougeActe($"la pièce « {l[ColonnePiece]} » n'existe pas dans RIG v2 (ABREGE_PIECE) : saisissez son abrégé (STMJ statuts mis à jour, AGE procès-verbal d'assemblée générale extraordinaire, DASU décision de l'associé unique…).");
                continue;
            }
            DateTime? dateActe = null;
            if (l[ColonneDateActe].Length > 0)
            {
                if (ListeSaisie.Date(l[ColonneDateActe]) is not { } lue || lue > jour)
                {
                    RougeActe($"« {l[ColonneDateActe]} » n'est pas une date d'acte (jj/mm/aaaa) antérieure ou égale à la date du jour.");
                    continue;
                }
                dateActe = lue;
            }
            actes.Add((piece, dateActe, l[ColonneIntitule].Length > 0 ? l[ColonneIntitule] : dateActe is { } da ? $"{developpe} du {da:dd/MM/yyyy}" : developpe, NulSiVide(l[ColonneNatureActe].ToUpperInvariant()), NulSiVide(l[ColonneFormePiece].ToUpperInvariant())));
        }
        if (actes.Count > 99) Rouge(EtapeActes, ChampActes, $"{actes.Count} actes : un dépôt de RIG v2 en porte 99 au plus (OPE_ACTE_DEPOSE.cs:9).");

        // Le passage CFE d'une demande du guichet (étape RM0 : PassageCfeV2), contrôlé avant toute écriture.
        var passageCfe = await PassageCfeV2.LireAsync(geste, demande.Numero, demande.Inpi, demande.IdAction, LiassesPermises(demande.Code), LiassesPermises(demande.Code)[0], erreurs, ct);

        var notifies = 0;
        if (S(EditionsRcsV2.Etape, ChampNotifies) is { Length: > 0 } nombreSaisi && !(int.TryParse(nombreSaisi, NumberStyles.None, CultureInfo.InvariantCulture, out notifies) && notifies is > 0 and < 100))
            Rouge(EditionsRcsV2.Etape, ChampNotifies, $"« {nombreSaisi} » n'est pas un nombre de greffes (1, 2…) ; vide : aucun.");

        // 7. Le client à facturer (étape 1CLIENTN « Sélection du client », obligatoire).
        // Une personne physique ne paie pas toujours (ArticlesCommercant) : le client n'est alors pas demandé.
        var micro = dossier.Physique && await MicroAsync(geste, dossier.Id, ct);
        var reclamee = demande.Etat == "N" && evenementEnAttente is not null;
        string[] codesSaisis = [.. coches, .. societe.Evenements.Select(e => e.Code), .. autres.Select(a => a.Code)];
        // Un commerçant secondaire ne paie pas (5 MA2 et MA1A2 sur 5 depuis 2025).
        var facturee = !dossier.Physique || S(FacturationV2.Etape, FacturationV2.ChampArticles).Length > 0 || ArticlesCommercant(demande.Code, codesSaisis, micro, reclamee, null, actes.Count > 0, demande.Inpi, "").Count > 0;
        if (facturee && S(FacturationV2.Etape, FacturationV2.ChampClient).Length == 0)
            Rouge(FacturationV2.Etape, FacturationV2.ChampClient,
                "Le client à facturer est obligatoire : une modification se facture au client choisi à l'étape « Sélection du client » de RIG v2 (son abrégé).");
        foreach (var etapeVoie in new[] { EtapeSiege, EtapeDissolution })
            if (await PersonnesRcs.TypeVoieInconnuAsync(geste, S(etapeVoie, ChampTypeVoie), ct) is { } typeInconnu) Rouge(etapeVoie, ChampTypeVoie, typeInconnu);
        if (erreurs.Count > 0) return IssueGeste.Refuser([.. erreurs]);

        // 8. L'annonce BODACC (4RBOD) et le texte de chaque évènement, avant toute écriture.
        var codes = Evenements.Where(e => coches.Contains(e.Code)).ToList();
        var textes = new List<(string Code, string? Texte, bool ObjetDepot, DateTime Effet, string? Mention)>();
        var evenements = codes.Select(e => (e.Code, e.Etape, e.Champ, Effet: (e.Code is "DSTE" or "ASCI" or "ASSO" or "CAC" or "DGIE" or "MGIE" ? effetPersonnes : effet)!.Value, Mention: (string?)null))
            .Concat(societe.Evenements.Select(e => (e.Code, e.Etape, e.Champ, Effet: effet!.Value, Mention: (string?)null)))
            .Concat(autres.Where(a => !a.Precise).Select(a => (a.Code, Etape: EtapeAutres, Champ: ChampAutres, Effet: a.Effet ?? effet!.Value, Mention: a.Texte)))
            .Select((e, i) => precisions.TryGetValue(e.Code, out var p) && e.Etape != EtapeAutres ? e with { Effet = p.Effet ?? e.Effet, Mention = p.Texte } : e).ToList();
        // Le deuxième évènement d'un même code suit le premier.
        evenements = [.. evenements.OrderBy(e => evenements.FindIndex(x => x.Code == e.Code))];
        // Les bénéficiaires en tête de la seule action, quand le reste n'a pas de mention (EcrivainModificationRcs.Beneficiaires.cs) : ces évènements ne sont alors plus objet du dépôt.
        var enTete = beneficiaires is not null && evenements.All(e => AvecBeneficiaires.Contains(e.Code));
        if (enTete) evenements.Insert(0, (beneficiaires!.Code, EtapeBeneficiaires, ChampNouveauxBe, beneficiaires.Effet ?? effet!.Value, null));
        // Une déclaration de bénéficiaires sans date d'effet n'en invente pas (7020232 : « Bénéficiaire effectif », sans date).
        // Les évènements qui l'accompagnent non plus, quand l'agent n'en donne aucune (29 demandes sur 139 depuis le 01/09/2025 ; 6959390).
        bool SansDate(string code) => enTete && (code == beneficiaires!.Code ? beneficiaires.Effet is null : sansDateCommune && autres.All(a => a.Code != code || a.Effet is null));
        var objetsDuDepot = new HashSet<string>(StringComparer.Ordinal);
        // Le dépôt d'une déclaration en tête : elle le porte seule, avec les statuts (128 sur 131) ou avec deux autres évènements (donation et partage, 6788700) ; avec une cession, une donation seules, c'est elles (57 sur 73, toutes les récentes).
        var porteBe = enTete && (evenements.Count != 2 || evenements.Any(e => e.Code == "MSTA"));
        foreach (var (code, etape, champ, dateEvenement, mention) in evenements)
        {
            var (developpe, objetDepot) = await CodeEvenementAsync(geste, code, ct);
            if (developpe is null)
                return IssueGeste.Refuser(IssueGeste.Champ(etape, champ,
                    $"L'événement RCS « {code} » n'existe pas dans la base du greffe (CODE_EVENEMENT_RCS) : RIG v2 ne peut pas l'inscrire, rien n'est enregistré."));
            if (objetDepot) objetsDuDepot.Add(code);
            textes.Add((code, code == "MBE" ? null : SansDate(code) ? developpe : $"{developpe} du {dateEvenement:dd/MM/yyyy}", objetDepot && (!enTete || (code == beneficiaires!.Code) == porteBe), dateEvenement, mention));
        }
        // Le dépôt d'actes (2RDAS, RD1, article 52, certificat CDAS) : quand un évènement est objet du dépôt (voir l'en-tête, 7) et que RIG v2 en dépose d'habitude, ou dès
        // que l'agent saisit les actes (SansDepotHabituel) ; jamais si la case le retire.
        var sansDepot = Coche(S(EtapeActes, ChampSansDepot));
        if (sansDepot && actes.Count > 0) return IssueGeste.Refuser(IssueGeste.Champ(EtapeActes, ChampSansDepot, "Des actes sont saisis : ils se déposent. Videz la liste, ou décochez « Sans dépôt d'actes »."));
        var depotActes = !sansDepot && (objetsDuDepot.Any(c => actes.Count > 0 || (!enTete && !SansDepotHabituel.Contains(c) && !Secondaire(demande.Code))) || dossier.Physique && actes.Count > 0);
        // Des actes sans dépôt : aucun évènement coché n'en dépose (DOMID, CESM seuls), RIG v2 n'a pas de dépôt où les porter.
        if (actes.Count > 0 && objetsDuDepot.Count == 0 && !dossier.Physique)
            return IssueGeste.Refuser(IssueGeste.Champ(EtapeActes, ChampActes,
                $"Aucun évènement coché ({string.Join(", ", textes.Select(t => t.Code))}) n'est objet d'un dépôt d'actes (CODE_EVENEMENT_RCS) : la modification " +
                "n'a pas de dépôt où porter ces actes. Videz la liste, ou cochez l'évènement que les actes déposent."));
        // L'annonce : RIG v2 la décide d'abord selon l'inscrit PM, sans l'agent (PublicationAsync : une société jamais publiée, ou dispensée
        // sans évènement publié pour un associé unique) ; sinon la case « Sans annonce BODACC ». Puis le type BODACC du premier évènement publié
        // (DOMID n'en a pas : un DOMID seul n'a pas d'annonce, 0 sur 381).
        var (publicationImposee, motifPublication) = await PublicationAsync(geste, dossier.Id, [.. textes.Select(t => t.Code)], ct);
        // Ni un établissement secondaire ni une notification ne se publient (0 annonce sur 1 195 demandes depuis 2025).
        // Sauf la vente d'un fonds, que nul avis préalable n'a annoncée.
        var publier = (!Secondaire(demande.Code) || societe.Vente && demande.Code != LecteurModificationRcs.CodeNotification) && (publicationImposee ?? !Coche(S(EditionsRcsV2.Etape, SansBodacc)));
        if (motifPublication is not null && !Secondaire(demande.Code))
            geste.Calculer($"{(publier ? "Annonce BODACC posée" : "Sans annonce BODACC")}, comme RIG v2 : {motifPublication}.");
        BodaccV2.Annonce? annonce = null;
        // « Modification de l'administration. » ne se dit que si l'annonce nomme un dirigeant (RIG_DEV depuis 2025 : 3 929 annonces qui la disent en nomment toutes un ; sur les 141 qui n'en nomment
        // aucun, 0 la dit) : une société dirigeante qui ne change que de siège, un associé d'une société civile, n'y sont pas (6897413, 6877087).
        var formeSociete = await FormeSocieteAsync(geste, dossier.Id, ct);
        var nommes = partants.Select(p => p.Fonction).Concat(changements.SelectMany(c => c.Interne ? [c.Dirigeant.Fonction] : new[] { c.Dirigeant.Fonction, c.Fonction })).Concat(cumuls.Where(c => !c.Interne).Select(c => c.Fonction))
            .Concat(nouveaux.Where(n => !n.Interne).Select(n => n.Fonction)).Concat(nouveauxPm.Select(p => p.Fonction)).Concat(representants.Where(r => r.Partants.Count + r.Nouveaux.Count > 0).Select(r => r.Societe.Fonction))
            .Concat(identites.Where(i => i.Dirigeant.FormePm is null || i.Nom.Length > 0 && i.Nom != i.Dirigeant.Patronyme).Select(i => i.Dirigeant.Fonction));
        var administrationPubliee = nommes.Any(f => Publiable(f, formeSociete));
        // Le descriptif de chaque évènement publié, une seule fois (« Modification de l'administration. » pour des dirigeants et des commissaires).
        var descriptifs = textes.Select(t => (t.Code, Phrase: Evenements.FirstOrDefault(e => e.Code == t.Code) is { Code: not null } e ? e.Descriptif : Descriptif(t.Code, societe)))
            .Where(d => d.Phrase is not null && (d.Phrase != DescriptifAdministration || administrationPubliee)).DistinctBy(d => d.Phrase).ToList();
        // Le registre des agents commerciaux ne se publie pas (0 annonce sur 82 MAC depuis 2025).
        if (publier && demande.Code == LecteurModificationCommercant.CodeCommercant && descriptifs.FirstOrDefault() is { Code: { } publieA })
        {
            if (societe.Vente) publieA = PremierPublie(descriptifs, societe);
            var (preparee, refusBodacc) = await BodaccV2.EvenementAsync(geste, publieA, ct, personnePhysique: true);
            if (preparee is null) return IssueGeste.Refuser(IssueGeste.Champ(EditionsRcsV2.Etape, SansBodacc, refusBodacc!));
            annonce = preparee with { Etat = await Radiation.AvecSirenAsync(geste, dossier.Id, ct) ? BodaccV2.AEnvoyer : BodaccV2.AttenteSiren, StatutRcs = "A", CodeGreffe = await BodaccV2.CodeGreffeAsync(geste, ct) };
            // Le tarif 9, « Modif Micro-entrepreneur inscrit au RCS Gratuite » (CODE_TARIF_BODACC) : sans montant.
            if (micro) annonce = annonce with { Cout = null, Tarif = "9" };
        }
        else if (publier && !dossier.Physique && descriptifs.Count > 0)
        {
            var (preparee, refusBodacc) = await BodaccV2.PreparerAsync(geste, dossier.Entite, PremierPublie(descriptifs, societe), ct, Secondaire(demande.Code) ? "SecondeRubriqueBodaccMorale" : null);
            if (preparee is null) return IssueGeste.Refuser(IssueGeste.Champ(EditionsRcsV2.Etape, SansBodacc, refusBodacc!));
            // DENO : l'annonce publie la NOUVELLE dénomination (BodaccDeno, ULT_GERBODIMR.cls:1692-1693 ; BODACC 742313 de RIG_DEV : « ROSIN GROUP »),
            // coupée à 200 caractères comme le reste de l'annonce (BodaccV2.CompleterDossierAsync). La nouvelle forme, le nouveau sigle aussi.
            if (societe.Forme.Length > 0) preparee = preparee with { Forme = societe.Forme };
            if (societe.Sigle.Length > 0) preparee = preparee with { Sigle = societe.Sigle == Retiree ? null : societe.Sigle };
            annonce = deno ? preparee with { Denomination = nouvelleDenomination.Length > 200 ? nouvelleDenomination[..200] : nouvelleDenomination } : preparee;
            // L'annonce dit le registre d'arrivée (MD1B1 : B ; MB1D1 : D).
            if (dossier.Vers is { } devenu) annonce = annonce with { StatutRcs = devenu.Arrivee[..1] };
        }
        // Le capital publié : le nouveau d'une CAPI ; l'inscrit avec une cessation (CESM :806-815, PublierCapital :3021-3069 : pas pour un siège
        // dans un autre pays de la CEE ; le minimum statutaire d'un capital variable). CESM D2606500664 : 5 000 EUR ; DISS+DSTE : aucun.
        (decimal? Montant, string? Monnaie, bool Variable) capitalPublie = capi ? (minimum ?? capital, monnaie, variable) : (null, null, false);
        if (annonce is not null && cesm && !capi && siegeActuel is not null && !await PaysCeeAsync(geste, siegeActuel.IdAdresse, ct))
            capitalPublie = await CapitalPublieAsync(geste, dossier.Id, ct);
        // 9. La facture (RCSMOPMP22), tarifée à la date d'arrivée.
        var taxe = annonce is null ? null : BodaccV2.ArticleTaxe(annonce);
        var nomme = dossier.Physique ? await Radiation.NommeAsync(geste, dossier.Id, ct) ?? dossier.Denomination : dossier.Denomination;
        var (facturation, refusFacturation) = !facturee ? (null, null) : await FacturationV2.PreparerAsync(geste, dossier.Entite, demande.Code,
        [
            .. Secondaire(demande.Code) && !dossier.Physique || demande.Code == LecteurModificationRcs.CodeNotification ? ArticlesSecondaire(demande.Code, [.. textes.Select(t => t.Code)], societe.OrigineFonds, demande.Liaison.StartsWith('G'), depotActes, dossier.Denomination + await FormaliteNotifieeAsync(geste, demande.Id, ct), taxe)
                : dossier.Physique ? ArticlesCommercant(demande.Code, [.. textes.Select(t => t.Code)], micro, reclamee, taxe, depotActes, demande.Inpi, nomme)
                                : dossier.Vers is { ChangeRegistre: true } ? ArticlesTransformation(taxe, depotActes, dossier.Denomination)
                                : ArticlesModification([.. textes.Select(t => t.Code)], societe.OrigineFonds, enTete, taxe, depotActes, demande.Inpi, dossier.Denomination),
            .. notifies > 0 ? [new FacturationV2.ArticleDemande("21-47", notifies), new FacturationV2.ArticleDemande("21-49", notifies)] : Array.Empty<FacturationV2.ArticleDemande>(),
            .. ArticlesBeneficiaires(beneficiaires, demande.Inpi, enTete ? dossier.Denomination : null),
            .. demande.Etat == "N" && evenementEnAttente is not null ? EcrivainImmatriculation.FraisReclamations(await EcrivainImmatriculation.NombreReclamationsAsync(geste, evenementEnAttente.Value, ct)) : Array.Empty<FacturationV2.ArticleDemande>(),
        ], arrivee!.Value, demande.Inpi, ct);
        if (facturee && facturation is null) return refusFacturation!;
        var interroges = new List<Fnig.ConsultationFnig.Personne>();
        foreach (var d in nouveaux)
            if (await EcrivainImmatriculation.AuCasierAsync(geste, d.Fonction, ct)) interroges.Add(new(d.Civilite, d.Nom, d.Prenoms, d.Naissance, d.Lieu, d.Pays));
        await Fnig.ConsultationFnig.SignalerAsync(geste, interroges, ct);

        // ------------------------------------------------ LES ÉCRITURES (4R1, 9VAL_RCS)
        var (numArrivee, r1) = demande.IdAction is { } actionArrivee ? (await NumeroArriveeAsync(geste, actionArrivee, ct), null)
                                                                     : await NumeroAsync(geste, "RA1", arrivee.Value.Year, ct);
        if (numArrivee is null) return IssueGeste.Refuser(r1 ?? $"L'action du registre {demande.IdAction} de la demande {demande.Numero} est introuvable.");
        var (chrono, r2) = await NumeroAsync(geste, FormaliteOfficeV2.TypeNumeroMetier(dossier.TypeRcs), jour.Year, ct);
        if (chrono is null) return IssueGeste.Refuser(r2!);
        string? numDepot = null;
        // La série d'un dépôt suit le registre : A et RD1 pour une société, D et RD2 pour un commerçant, F et RD3 pour un agent commercial.
        var (categorieDepot, seriePiece, _) = DepotsRcsV2.NumerotationDepotActes(dossier.Entite);
        if (depotActes)
        {
            (numDepot, var r3) = await NumeroAsync(geste, seriePiece, jour.Year, ct);
            if (numDepot is null) return IssueGeste.Refuser(r3!);
        }

        // La deuxième action, celle des bénéficiaires : son arrivée et son numéro chronologique, après ceux de la modification (F26/009774 puis F26/009775).
        if (beneficiaires is not null && !enTete)
        {
            (beneficiaires.Arrivee, var r4) = await NumeroAsync(geste, "RA1", arrivee.Value.Year, ct);
            if (beneficiaires.Arrivee is null) return IssueGeste.Refuser(r4!);
            (beneficiaires.Chrono, var r5) = await NumeroAsync(geste, "RC1", jour.Year, ct);
            if (beneficiaires.Chrono is null) return IssueGeste.Refuser(r5!);
        }

        var idInscription = await geste.InsererAsync("rcs.InscriptionRegistre", "Id", Present(await EditionsV2.ColonnesAsync(geste, "rcs.InscriptionRegistre", ct),
            new Dictionary<string, object?>
            {
                // « B » pour des bénéficiaires seuls (1 047 sur 1 047), « C » pour un établissement ouvert (246 sur 246), « M » sinon.
                ["NumeroChrono"] = chrono, ["TypeInscription"] = enTete ? "B" : textes.Any(t => Ouvertures.Contains(t.Code)) ? "C" : "M", ["DateFormalite"] = geste.Maintenant,
                // Une notification n'y part pas non plus : 351 MB2 et MY sur 351 depuis le 01/09/2025.
                // La mention d'office rapportée part par son avis (AINPI_1), pas par le flux (7026476, 7014068, 7029348).
                ["EstEnvoyeeInpi"] = !textes.Any(t => EstRapportOffice(t.Code)) && (demande.Inpi || !dossier.Physique && !Secondaire(demande.Code)),
                ["EtatInpi"] = "0",
            }), ct);
        int? idDepot = numDepot is null ? null : await InsererAsync(geste, "rcs.Depot", "Id", new Dictionary<string, object?>
        {
            ["NumeroDepot"] = numDepot, ["DateDepot"] = jour, ["CategorieDepot"] = categorieDepot,
            ["EstSaisieSimplifiee"] = true, ["EstEnvoyeInpi"] = demande.Inpi,
            // fix-ok: cause mesurée (rejeu de 7 MB1 et MD1, 23/12/2026) -- la V3 disait gratuit le dépôt d'une demande de l'INPI ; RIG v2 : 0 sur 23.
            ["EstGratuit"] = false,

            // #SANS_BODACC est une case du moteur, pas une colonne (ULT_GERBODIMR.cls:4108-4128) : le dépôt d'une MB1 garde le défaut 0
            // (DEPOT_RCS.sql:21), avec ou sans annonce (D2628600015 DENO et D2604900964 DISS+DSTE sans annonce : 0 ; R2 de lot44-bodacc6.txt).
            ["EstSansBodacc"] = false,
        }, ct);
        // Les actes du dépôt (2RACT) : ordre, pièce, nombre « 1 », date, description, commandables (ACTE_DEPOSE de RIG_DEV : 691 actes sur les 365
        // MB1 validées avec un dépôt dans la copie de dev, 7 dépôts sans acte ; A2026/004028 : STMJ puis AGE, commandables, nombre 1).
        if (idDepot is { } depotEcrit)
            for (var i = 0; i < actes.Count; i++)
                await InsererAsync(geste, "rcs.ActeDepose", "Id", new Dictionary<string, object?>
                {
                    ["IdDepot"] = depotEcrit, ["Ordre"] = i + 1, ["TypeActe"] = actes[i].Piece, ["Nombre"] = "1",
                    ["DateActe"] = actes[i].Date, ["Description"] = actes[i].Description, ["EstCommandable"] = true,
                    ["NatureActe"] = actes[i].Nature, ["FormePiece"] = actes[i].Forme,
                }, ct);
        int idAction;
        if (demande.IdAction is { } actionExistante)
        {
            idAction = actionExistante;
            await geste.EcrireAsync("""
                UPDATE rcs.Action SET IdDossier = @dossier, IdDepot = @depot, IdInscriptionRegistre = @inscription,
                       EstSurNotification = CASE WHEN @notifiee = 1 THEN 1 ELSE EstSurNotification END
                WHERE Id = @id
                """, ct, new SqlParameter("@notifiee", Secondaire(demande.Code) && demande.Liaison.StartsWith('G')), new SqlParameter("@dossier", dossier.Id), new SqlParameter("@depot", (object?)idDepot ?? DBNull.Value),
                new SqlParameter("@inscription", idInscription), new SqlParameter("@id", idAction));
        }
        else
            idAction = await geste.InsererAsync("rcs.Action", "Id", new Dictionary<string, object?>
            {
                ["IdDossier"] = dossier.Id, ["IdDepot"] = idDepot, ["IdInscriptionRegistre"] = idInscription, ["NumeroArrivee"] = numArrivee,
                ["DateArrivee"] = arrivee.Value, ["CodeProcessus"] = demande.Code, ["EtatAction"] = "1",
                // La modification d'un secondaire que son greffe principal nous notifie (353 MB2 et 8 MD2 depuis 2025) ; sinon le processus le dit (ReglesRegistre).
                ["EstSurNotification"] = Secondaire(demande.Code) && demande.Liaison.StartsWith('G') ? true : null,
            }, ct);
        for (var i = 0; i < textes.Count; i++)
            await InsererAsync(geste, "rcs.EvenementRegistre", "Id", new Dictionary<string, object?>
            {
                ["IdAction"] = idAction, ["Ordre"] = (short)(i + 1), ["TypeEvenement"] = textes[i].Code, ["DateEffet"] = SansDate(textes[i].Code) ? null : textes[i].Effet,
                ["EstObjetDepot"] = textes[i].ObjetDepot, ["Texte"] = textes[i].Texte,
            }, ct);
        // Le texte des mentions (ULT_CMPMNTOBS.cls) se remplit au fil des écritures ; les mentions s'écrivent après elles.
        // Les arrivées, les changements de fonction, puis les départs : l'ordre des MD1 6846820 et 6310576 et de la MB1 6837921.
        var jetonAdresses = "";
        // Les commissaires aux comptes (CC, CCT, CCS) ont leur évènement et leur mention (CAC), les autres dirigeants la leur (DSTE, ASCI) : MB1 6960743.
        // Avec DSTE et ASCI, RIG v2 écrit toutes les personnes dans les deux mentions (6981500, 6984688) ; l'agent en retire à la main (« Autres évènements », texte de la mention).
        var phrases = new Dictionary<(string Mention, int Partie), string>();
        string Mention(string fonction) => Commissaire(fonction) && coches.Contains("CAC") ? "CAC" : "DSTE";
        void Phrase(string fonction, int partie, string texte) => phrases[(Mention(fonction), partie)] = phrases.GetValueOrDefault((Mention(fonction), partie), "") + texte;
        string TexteDirigeants(string mention) => string.Concat(Enumerable.Range(0, 3).Select(p => phrases.GetValueOrDefault((mention, p), "")));

        // DSTE : le départ, l'arrivée, le casier judiciaire du nouveau ; la phrase BODACC de chacun.
        var administration = new List<string>();
        var numerosCasier = new List<string>();
        // Le rang des dirigeants clos, parts ou changés de fonction : la suite des clos du dossier (100 001, 100 002...), dans l'ordre où ils y étaient (7013224, 779774) ; sa copie garde le rang qu'il avait parmi ceux de sa fonction (7002988).
        var rangsClos = new Dictionary<int, int>();
        var rangsAvant = new Dictionary<int, int>();
        if (partants.Count + changements.Count > 0)
        {
            var clos = partants.Select(p => p.Id).Concat(changements.Select(c => c.Dirigeant.Id)).ToHashSet();
            var dernier = 100_000;
            await using var r = await geste.LireAsync("SELECT Id, Ordre FROM rcs.Dirigeant WHERE IdDossier = @d ORDER BY Ordre DESC, Id DESC", ct, new SqlParameter("@d", dossier.Id));
            var ordre = new List<int>();
            while (await r.ReadAsync(ct))
            {
                var (id, rang) = (r.GetInt32(0), r.GetInt32(1));
                if (rang > dernier) dernier = rang;
                if (clos.Contains(id)) { ordre.Insert(0, id); rangsAvant[id] = rang; }
            }
            foreach (var id in ordre) rangsClos[id] = ++dernier;
        }
        // Un dirigeant qui s'en va, par départ (« P ») ou changement de fonction (« F ») : sa ligne close, à la suite des clos.
        Task CloreAsync(DirigeantInscrit d, string codeCfe) => geste.EcrireAsync(
            "UPDATE rcs.Dirigeant SET EstSupprime = 1, IdAction = @action, DateFin = @effet, ModificationCfe = @cfe, Ordre = @rang WHERE Id = @id", ct,
            new SqlParameter("@action", idAction), new SqlParameter("@effet", departs.TryGetValue(d.Id, out var sonDepart) ? sonDepart : effetPersonnes!.Value), new SqlParameter("@cfe", codeCfe), new SqlParameter("@rang", rangsClos[d.Id]), new SqlParameter("@id", d.Id));
        // Les représentants permanents qui changent : ceux qui partent se lisent sur l'ancienne ligne de leur société, ceux qui arrivent sur celle qui reste.
        async Task<string> RepresentantsDeAsync(int societe, bool partent, bool arrivent) => representants.FirstOrDefault(r => r.Societe.Id == societe) is { } r
            ? await TexteRepresentantsAsync(geste, partent ? r.Partants.Select(p => p.Qui) : [], arrivent ? r.Nouveaux : [], ct) : "";
        foreach (var p in partants)
        {
            await CloreAsync(p, "P");
            Phrase(p.Fonction, 2, await LigneDirigeantAsync(geste, p, part: true, p.Fonction, ct, await RepresentantsDeAsync(p.Id, true, true)));
            if (Publiable(p.Fonction, formeSociete)) administration.Add(await PhraseBodaccAsync(geste, p, part: true, p.Fonction, ct));
        }
        // Le rang suivant des dirigeants actifs du dossier et le numéro Infogreffe suivant, lus après les départs et les clôtures (« P », « F »).
        async Task<(int Ordre, int Infogreffe)> RangsAsync()
        {
            await using var r = await geste.LireAsync("""
                SELECT ISNULL(MAX(CASE WHEN Ordre < 100000 THEN Ordre END), 0) + 1, ISNULL(MAX(CONVERT(int, NumeroInfogreffe)), 0) + 1 FROM rcs.Dirigeant WHERE IdDossier = @d
                """, ct, new SqlParameter("@d", dossier.Id));
            await r.ReadAsync(ct);
            return (r.GetInt32(0), r.GetInt32(1));
        }
        // Le dirigeant qui change de fonction (DISS+DSTE D2606100800, dirigeants 395643 et 411942) : sa ligne close « F » (supprimée à la date
        // d'effet, rang à la suite des clos, l'action ; sa date d'effet de modification gardée), puis sa copie « Z » (la nouvelle fonction, l'ancienne,
        // rang et numéro Infogreffe suivants, la date d'effet, l'action), la même personne. Phrases : « n'est plus », « devient ».
        int? domicileLiquidateur = null;
        var copies = new Dictionary<int, int>();
        foreach (var (ancien, fonctionNouvelle, interne) in changements)
        {
            await CloreAsync(ancien, "F");
            var (suivant, infogreffeZ) = await RangsAsync();
            var idCopie = await CopierAsync(geste, "rcs.Dirigeant", "Id", ancien.Id, new Dictionary<string, object?>
            {
                ["Fonction"] = fonctionNouvelle, ["AncienneFonction"] = ancien.Fonction, ["Ordre"] = rangsAvant.TryGetValue(ancien.Id, out var sonRang) && sonRang is > 0 and < 100_000 ? sonRang : suivant,
                ["DateEntree"] = null, ["EstSupprime"] = false, ["DateFin"] = null, ["ModificationCfe"] = interne ? "X" : "Z", ["DateEffetModification"] = effetsChangement.TryGetValue(ancien.Id, out var effetPropre) ? effetPropre : effetPersonnes, ["IdAction"] = idAction,
                ["NumeroInfogreffe"] = infogreffeZ, ["CodeGreffe"] = await GreffeRecopieAsync(geste, ancien, ct),
                // Les réponses de l'ancien mandat ne suivent pas la personne (246 « Z » sur 246 dont l'ancienne ligne était de direction).
                ["EstDirection"] = false, ["EstOrganeCollegial"] = false, ["EstAssocie"] = false,
                // Ni sa situation (marié, célibataire) : vide 1 429 fois sur 1 429 depuis le 01/09/2025 (6944397).
                ["CodeSituation"] = null,
            }, ct);
            copies[ancien.Id] = idCopie;
            if (fonctionNouvelle == FonctionLiquidateur) domicileLiquidateur ??= ancien.IdAdresse;
            foreach (var (part, fonction) in new[] { (true, ancien.Fonction), (false, fonctionNouvelle) }.Where(x => x.Item1 || !interne))
            {
                Phrase(fonction, 1, await LigneDirigeantAsync(geste, ancien, part, fonction, ct, await RepresentantsDeAsync(ancien.Id, part, !part)));
                if (Publiable(fonction, formeSociete)) administration.Add(await PhraseBodaccAsync(geste, ancien, part, fonction, ct));
            }
        }
        foreach (var d in nouveaux)
        {
            var (ordre, infogreffe) = await RangsAsync();
            var domicile = await AdresseAsync(geste, "", "", d.Voie, "", d.CodePostal, d.Commune, ct, d.PaysDomicile);
            if (d.Fonction == FonctionLiquidateur) domicileLiquidateur ??= domicile;
            var idDirigeant = await NommerAsync(geste, PersonnesRcs.Physique, EtatCivil(d.Civilite, d.Nom, d.Prenoms, d.NomUsage, d.Naissance, d.Lieu, d.Departement, d.Pays, d.Nationalite, d.Piece),
                new Dictionary<string, object?>
                {
                    ["IdAdresse"] = domicile, ["IdDossier"] = dossier.Id, ["IdAction"] = idAction, ["Ordre"] = ordre, ["Fonction"] = d.Fonction,
                    ["DateEntree"] = d.SansEntree ? null : d.Entree ?? effetPersonnes, ["DateEffetModification"] = d.Effet ?? (d.SansEntree ? null : d.Entree ?? effetPersonnes), ["ModificationCfe"] = d.Interne ? "X" : "N", ["NumeroInfogreffe"] = infogreffe,
                }, ct);
            // Seulement une fonction que RIG v2 interroge (R_FONCTIONDI_SAISIE_CASIER : un gérant oui, un associé non), comme l'immatriculation.
            if (await EcrivainImmatriculation.AuCasierAsync(geste, d.Fonction, ct))
            {
                var (numero, r5) = await NumeroAsync(geste, "RCJN", jour.Year, ct);
                if (numero is null) return IssueGeste.Refuser(r5!);
                numerosCasier.Add(numero);
                await CasiersRcs.CreerAsync(geste, await CasiersRcs.DuDirigeantAsync(geste, idDirigeant, ct), new Dictionary<string, object?>
                {
                    ["IdAction"] = idAction, ["Ordre"] = (short)numerosCasier.Count, ["Sexe"] = d.Civilite.StartsWith("MR", StringComparison.Ordinal) || d.Civilite == "M." ? "M" : "F",
                    ["Patronyme"] = d.Nom, ["Prenoms"] = d.Prenoms, ["NomUsage"] = d.NomUsage ?? d.Nom,
                    ["DateNaissance"] = d.Naissance, ["LieuNaissance"] = d.Lieu,
                    ["DepartementNaissance"] = d.Departement, ["PaysNaissance"] = d.Pays, ["NomPere"] = d.Nom, ["Etat"] = "1",
                    ["Nationalite"] = d.Nationalite, ["Numero"] = numero,
                    ["CreeLe"] = geste.Maintenant, ["Registre"] = "IRC",
                }, ct);
            }
            if (d.Interne) continue;
            var fonctionEcrite = await FonctionAsync(geste, d.Fonction, ct) ?? d.Fonction;
            Phrase(d.Fonction, 0, LigneDirigeant(d.Nom, d.Prenoms, d.NomUsage ?? d.Nom, d.Prenoms.Split(' ')[0], part: false, fonctionEcrite));
            if (Publiable(d.Fonction, formeSociete)) administration.Add(BodaccV2.PhraseModificationDirigeant(d.Nom, d.Prenoms, d.NomUsage ?? d.Nom, part: false, fonctionEcrite));
        }
        // Les nouveaux dirigeants personnes morales (RDPM_1C) : comme le nouveau dirigeant personne physique (« N », entrée et effet à la date d'effet,
        // rang et numéro Infogreffe suivants, l'action), au siège de la personne morale, avec son représentant permanent (DirigeantsV2.EcrirePmAsync) ;
        // pas de casier judiciaire (une personne morale). Phrase BODACC : « <forme> <dénomination> devient <fonction> représenté(e) par … »
        // (BodaccDirigeantPM, ULT_GERBODIMR.cls:2559-2563).
        foreach (var pm in nouveauxPm)
        {
            var (ordre, infogreffe) = await RangsAsync();
            // Saisie en « correction interne », la ligne est « X » ; la mention la nomme quand même (19 arrivées sur 19 depuis le 01/09/2025 ; 6787201).
            await EcrirePmAsync(geste, pm, dossier.Id, idAction, ordre, infogreffe, pm.Interne ? "X" : "N", effetPersonnes!.Value, ct);
            Phrase(pm.Fonction, 0, LigneDirigeantPm(await DeveloppeAsync(geste, "ref.FormeJuridique", pm.Forme, ct), pm.Denomination, part: false, await FonctionAsync(geste, pm.Fonction, ct) ?? pm.Fonction,
                pm.Representant is { } rep ? await TexteRepresentantsAsync(geste, [], [rep], ct) : ""));
            if (Publiable(pm.Fonction, formeSociete)) administration.Add(PhraseNouveauPm(await FormeSimplifieeAsync(geste, pm.Forme, ct), pm.Denomination, await FonctionAsync(geste, pm.Fonction, ct) ?? pm.Fonction,
                TexteRepresentant(pm)));
        }

        // Les fonctions ajoutées (« C ») : la ligne de la personne recopiée, son DIRIGEANT_PP ou _PM aussi ; ni date d'entrée ni casier judiciaire (6982077, 7011120, 6986501).
        var ajoutees = new List<(int Source, int Ligne)>();
        foreach (var c in cumuls)
        {
            var source = c.Dirigeant ?? (await DirigeantsAsync(geste, dossier.Id, c.Actuelle, c.Nom, ct)).FirstOrDefault(x => c.Prenoms.Length == 0 || string.Equals(x.Prenoms, c.Prenoms, StringComparison.OrdinalIgnoreCase));
            if (source is null) return IssueGeste.Refuser(IssueGeste.Champ(EtapeDirigeants, ChampCumuls, $"« {c.Nom} {c.Prenoms} » n'arrive pas dans cette modification comme « {c.Actuelle} » : vérifiez ses prénoms."));
            var (suivant, infogreffeC) = await RangsAsync();
            // La pièce d'identité reste sur la première fonction (6929970), sauf saisie ici (6938787) : la même personne, une identité de plus.
            var identite = await IdentiteDirigeantAsync(geste, source.Id, ct);
            if (c.Piece is not null || await PorteUnePieceAsync(geste, identite, ct))
                identite = await PersonnesRcs.ChangerAsync(geste, identite, new Dictionary<string, object?>
                { ["TypePieceIdentite"] = c.Piece?.Type, ["DatePieceIdentite"] = c.Piece?.Date, ["NumeroPieceIdentite"] = c.Piece?.Numero }, ct, courante: c.Piece is null ? false : null);
            var ligneAjoutee = await CopierAsync(geste, "rcs.Dirigeant", "Id", source.Id, new Dictionary<string, object?>
            {
                ["IdIdentite"] = identite, ["Fonction"] = c.Fonction, ["AncienneFonction"] = null, ["Ordre"] = suivant, ["DateEntree"] = null, ["EstSupprime"] = false, ["DateFin"] = null,
                ["ModificationCfe"] = c.Interne ? "X" : "C", ["DateEffetModification"] = c.Effet, ["IdAction"] = idAction, ["NumeroInfogreffe"] = infogreffeC, ["CodeGreffe"] = await GreffeRecopieAsync(geste, source, ct),
                ["EstDirection"] = false, ["EstOrganeCollegial"] = false, ["EstAssocie"] = false,
                // Ni sa situation (marié, célibataire) : vide 1 429 fois sur 1 429 depuis le 01/09/2025 (6944397).
                ["CodeSituation"] = null,
            }, ct);
            ajoutees.Add((source.Id, ligneAjoutee));
            if (c.Fonction == FonctionLiquidateur) domicileLiquidateur ??= source.IdAdresse;
            if (c.Interne) continue;
            Phrase(c.Fonction, 0, await LigneDirigeantAsync(geste, source, part: false, c.Fonction, ct));
            if (Publiable(c.Fonction, formeSociete)) administration.Add(await PhraseBodaccAsync(geste, source, part: false, c.Fonction, ct));
        }

        // L'identité d'un dirigeant qui garde sa fonction : sa ligne « M », et une identité de plus à la même personne (PersonnesRcs) ; la phrase dit la nouvelle (TexteDirigeantPP et PM, R1CC12).
        var renommes = new Dictionary<int, DirigeantInscrit>();
        foreach (var i in identites)
        {
            var d = i.Dirigeant;
            var neuf = d with { Patronyme = i.Nom.Length > 0 ? i.Nom : d.Patronyme, Prenoms = i.Prenoms.Length > 0 ? i.Prenoms : d.Prenoms, PrenomUsage = i.Prenoms.Length > 0 ? i.Prenoms.Split(' ')[0] : d.PrenomUsage,
                NomUsage = i.Usage.Length > 0 ? i.Usage.ToUpperInvariant() : d.NomUsage, FormePm = i.Forme.Length > 0 ? i.Forme : d.FormePm };
            renommes[d.Id] = neuf;
            await MettreAJourAsync(geste, "rcs.Dirigeant", "Id", d.Id, new Dictionary<string, object?>
            {
                ["ModificationCfe"] = "M", ["DateEffetModification"] = effetPersonnes, ["IdAction"] = idAction,
                ["IdIdentite"] = await PersonnesRcs.ChangerAsync(geste, await IdentiteDirigeantAsync(geste, d.Id, ct), d.FormePm is not null
                    ? new() { ["Denomination"] = neuf.Patronyme, ["FormeJuridique"] = neuf.FormePm }
                    : new() { ["Patronyme"] = neuf.Patronyme, ["Prenoms"] = neuf.Prenoms, ["NomUsage"] = neuf.NomUsage, ["Prenom"] = neuf.PrenomUsage }, ct, courante: null),
            }, ct);
            var fonction = await FonctionAsync(geste, d.Fonction, ct) ?? d.Fonction;
            if (d.FormePm is not null)
            {
                Phrase(d.Fonction, 0, $"modification de la désignation d'un dirigeant : {Mot(fonction)}{Mot(neuf.Patronyme)}{Mot(await DeveloppeAsync(geste, "ref.FormeJuridique", neuf.FormePm!, ct))}{SansRetour(await RepresentantsDeAsync(d.Id, true, true))}\r\n");
                if (Publiable(d.Fonction, formeSociete) && neuf.Patronyme != d.Patronyme) administration.Add($"Modification de la désignation d'un dirigeant : {fonction} {neuf.Patronyme} {await FormeSimplifieeAsync(geste, neuf.FormePm!, ct)}.");
            }
            else
            {
                var usage = string.IsNullOrWhiteSpace(neuf.NomUsage) ? "" : $"nom d'usage : {Mot(neuf.NomUsage)}{Mot(neuf.PrenomUsage)}";
                Phrase(d.Fonction, 0, $"modification de la désignation d'un dirigeant : {Mot(fonction)}, nouvelle identite : {Mot(neuf.Patronyme)}{Mot(neuf.Prenoms)}{usage}\r\n");
                if (Publiable(d.Fonction, formeSociete)) administration.Add($"Modification de la désignation d'un dirigeant : {fonction}, nouvelle identité : {Mot(neuf.Patronyme)}{Mot(neuf.Prenoms)}{(string.IsNullOrWhiteSpace(neuf.NomUsage) ? "" : $"nom d'usage : {neuf.NomUsage}")}".Trim() + ".");
            }
        }

        // Une société dirigeante modifiée sans changer de nom, de forme ni de fonction : ses représentants, son siège, ou rien que RIG v2 dise (6877087).
        foreach (var d in representants.Select(r => r.Societe).Concat(personnes ? demenagements.Where(m => m.Dirigeant.FormePm is not null && !m.Interne).Select(m => m.Dirigeant) : [])
                     .Concat(revus.Where(r => r.Dirigeant.FormePm is not null && !r.Interne).Select(r => r.Dirigeant))
                     .DistinctBy(d => d.Id).Where(d => !renommes.ContainsKey(d.Id) && !copies.ContainsKey(d.Id) && partants.All(p => p.Id != d.Id)))
        {
            Phrase(d.Fonction, 0, await LigneSocieteModifieeAsync(geste, d, await RepresentantsDeAsync(d.Id, true, true), ct));
            await MettreAJourAsync(geste, "rcs.Dirigeant", "Id", d.Id, new Dictionary<string, object?> { ["ModificationCfe"] = "M", ["DateEffetModification"] = effetPersonnes, ["IdAction"] = idAction }, ct);
        }
        // Une correction interne garde la date d'effet qu'elle ne saisit pas.
        foreach (var (revu, sonEffet, interne) in revus)
        {
            var marque = new Dictionary<string, object?> { ["ModificationCfe"] = interne ? "X" : "M", ["IdAction"] = idAction };
            if (!interne || sonEffet is not null) marque["DateEffetModification"] = sonEffet ?? effetPersonnes ?? effet!.Value;
            await MettreAJourAsync(geste, "rcs.Dirigeant", "Id", revu.Id, marque, ct);
        }
        foreach (var r in representants)
        {
            await EcrireRepresentantsAsync(geste, r, copies.TryGetValue(r.Societe.Id, out var saNouvelleLigne) ? saNouvelleLigne : r.Societe.Id, ct);
            if (Publiable(r.Societe.Fonction, formeSociete) && partants.All(p => p.Id != r.Societe.Id) && await PhraseRepresentantsAsync(geste, renommes.GetValueOrDefault(r.Societe.Id) ?? r.Societe, r, ct) is { } phrase)
                // Un nom et un représentant qui changent ensemble : une seule phrase d'annonce, l'une après l'autre (6778997).
                if (renommes.ContainsKey(r.Societe.Id) && administration.FindIndex(a => a.StartsWith("Modification de la désignation d'un dirigeant : ", StringComparison.Ordinal) && a.Contains(renommes[r.Societe.Id].Patronyme, StringComparison.Ordinal)) is >= 0 and var ou)
                    administration[ou] += " " + phrase;
                else administration.Add(phrase);
        }

        // TSSEP : l'ancien siège et l'ancien établissement principal deviennent ASM et AEPM ; les nouveaux sont leurs copies à la nouvelle adresse.
        int? nouveauSiege = null;
        if (tssep && siegeActuel is not null)
        {
            var activiteSiege = new Dictionary<string, object?>();
            if (S(EtapeSiege, ChampActiviteSiege) is { Length: > 0 } activiteSaisie) activiteSiege["ActiviteDeclaree"] = activiteSaisie;
            if (S(EtapeSiege, ChampNatureSiege) is { Length: > 0 } natureSaisie) activiteSiege["NatureActivite"] = natureSaisie == Retiree ? null : natureSaisie;
            if (S(EtapeSiege, ChampNafSiege) is { Length: > 0 } nafSaisi) activiteSiege["CodeNaf"] = nafSaisi == Retiree ? null : nafSaisi.ToUpperInvariant();
            nouveauSiege = await AdresseAsync(geste, S(EtapeSiege, ChampNumeroVoie), S(EtapeSiege, ChampTypeVoie), voie, S(EtapeSiege, ChampComplement), codePostal, commune, ct, avant: S(EtapeSiege, ColonneAvantVoie));
            var absorbe = nic.Length > 0 ? (await ActifsAsync(geste, dossier.Id, ct)).FirstOrDefault(e => e.Type is not ("SPM" or "EPM") && e.Nic == nic) : null;
            foreach (var ancien in new[] { siegeActuel, principalActuel }.OfType<Etablissement>())
            {
                await FermerEtablissementAsync(geste, dossier.Id, ancien.Id, ancien.Type, idAction, "T", devenirSiege, ct,
                    // Le siège n'emploie personne : la date va au seul établissement principal (385 sur 1 816 depuis 2025, aucun siège sur 1 825).
                    precision: S(EtapeSiege, ChampPrecisionSiege), finSalaries: ancien.Type == "SPM" ? null : finSalaries);
                var remplace = new Dictionary<string, object?>(EtablissementNeuf(ancien.Type, dossier.NonCommerciale, transfere: true))
                {
                    ["IdAdresse"] = nouveauSiege, ["IdActionOuverture"] = idAction, ["Ordre"] = 1, ["TypeAdresse"] = ancien.Type,
                };
                if (ancien.Type == "SPM") Domicilier(remplace, domiciliation);
                else remplace["OrigineFonds"] = S(EtapeSiege, ChampOrigineSiege) == Retiree ? null : NulSiVide(S(EtapeSiege, ChampOrigineSiege).ToUpperInvariant()) ?? await OrigineFondsAsync(geste, ancien.Id, ct);
                // « - » : le nouveau siège n'a pas encore de NIC (38 transferts sur 874 depuis le 01/09/2025).
                if (nic.Length > 0) remplace["Nic"] = nic == Retiree ? null : nic;
                if (ancien.Type != "SPM" && S(EtapeSiege, ChampMemeActiviteSiege) is { Length: > 0 } memeActivite) remplace["EstActiviteIdentique"] = Coche(memeActivite);
                // Le siège transféré là où la société a déjà un secondaire (son NIC) prend sa place : ce secondaire est supprimé (6764130).
                // Le principal est alors ce secondaire : son activité, son enseigne, son début, ses salariés, son origine (25 transferts depuis le 01/09/2025, l'activité 22 fois).
                var repris = ancien.Type == "SPM" ? null : absorbe;
                if (repris is not null)
                {
                    remplace["EstDejaConnu"] = true;
                    if (S(EtapeSiege, ChampOrigineSiege).Length == 0) remplace["OrigineFonds"] = await OrigineFondsAsync(geste, repris.Id, ct);
                    if (S(EtapeSiege, ChampMemeActiviteSiege).Length == 0) remplace["EstActiviteIdentique"] = await ValeurEtablissementAsync(geste, repris.Id, "EstActiviteIdentique", ct);
                    remplace.TryAdd("Categorie", "SEP");
                }
                if (ancien.Type != "SPM")
                {
                    // Un mode d'exploitation jamais dit devient « D » (direct) avec l'origine du fonds, sinon il reste vide (19 et 9 fois depuis le 01/09/2025 ; 6857021, 6977565).
                    if (remplace["OrigineFonds"] is not null && NulSiVide(Lu(await ValeurEtablissementAsync(geste, repris?.Id ?? ancien.Id, "ModeExploitation", ct))) is null) remplace["ModeExploitation"] = "D";
                    // L'agent change aussi sa date de début, son enseigne ou son nom commercial en transférant (34 transferts sur 817 depuis le 01/09/2025 ; 6943835, 6915763).
                    if (debutSiege is { } sonDebut) remplace["DateDebut"] = sonDebut;
                    if (S(EtapeSiege, ChampEnseigneSiege) is { Length: > 0 } enseigne) remplace["Enseigne"] = enseigne == Retiree ? null : enseigne;
                    if (S(EtapeSiege, ChampNomCommercialSiege) is { Length: > 0 } nomCommercial) remplace["NomCommercial"] = nomCommercial == Retiree ? null : nomCommercial;
                    if (S(EtapeSiege, ChampSalariesSiege) is { Length: > 0 } salaries) (remplace["AvecSalarie"], remplace["SansSalarie"]) = (salaries == "Oui", salaries == "Non");
                }
                var modele = repris?.IdActivite ?? ancien.IdActivite;
                await CopierEtablissementAsync(geste, repris?.Id ?? ancien.Id, remplace, ancien.Type == "SPM" ? null : modele,
                    await ActiviteRecopieeAsync(geste, modele, demande.Inpi, dossier.NonCommerciale, true, activiteSiege, ct), ct, transfere: true);
            }
            if (absorbe is not null) await FermerEtablissementAsync(geste, dossier.Id, absorbe.Id, absorbe.Type, idAction, "S", null, ct);
            // L'ancien principal reste, établissement secondaire à son adresse (« C », « ES ») : son activité, son début et son NIC, sauf si l'agent en donne un autre (6986503, 6983492).
            if (devenirSiege == "SEC" && principalActuel is not null)
            {
                var reste = new Dictionary<string, object?>
                {
                    ["TypeAdresse"] = "EC", ["IdActionOuverture"] = idAction, ["Ordre"] = await RangOuvertAsync(geste, dossier.Id, ct), ["Etat"] = "C", ["Categorie"] = "ES", ["EstCommercial"] = !dossier.NonCommerciale,
                };
                if (S(EtapeSiege, ChampNicAncien) is { Length: > 0 } nicReste) reste["Nic"] = nicReste;
                await RecreerEtablissementAsync(geste, principalActuel.Id, principalActuel.IdActivite, demande.Inpi, dossier.NonCommerciale,
                    // La nature déclarée avant ne le suit pas (0 reprise sur 4 depuis juin 2025 ; 6983676).
                    new() { ["NatureActivite"] = null }, reste, ct);
            }
        }

        // CAPI : le capital de la société, modifié sur place (ou posé, si elle n'en avait pas déclaré).
        if (capi && capitalActuel.EstPm)
            await geste.EcrireAsync("UPDATE rcs.DossierMorale SET MontantCapital = @m, MonnaieCapital = @mo, EstCapitalVariable = @v, CapitalMinimum = @mi WHERE IdDossier = @d", ct,
                new SqlParameter("@m", (object?)capital ?? DBNull.Value), new SqlParameter("@mo", monnaie), new SqlParameter("@v", variable), new SqlParameter("@mi", (object?)minimum ?? DBNull.Value), new SqlParameter("@d", dossier.Id));

        // DOMID : la ligne du dirigeant modifiée sur place (« M », la nouvelle adresse, la date d'effet, l'action ; dirigeant 365654 de l'action
        // 1549633), sans historique de l'ancienne adresse ni phrase BODACC.
        int? adresseDomicile = null;
        foreach (var (quiDemenage, nd, sonEffet, interne) in demenagements)
        {
            var nouvelle = await AdresseAsync(geste, nd.Numero, nd.TypeVoie, nd.Voie, nd.Complement, nd.CodePostal, nd.Commune, ct, nd.Pays, nd.Avant);
            adresseDomicile ??= nouvelle;
            // Une personne à deux fonctions déménage une fois (6983450, 6943968).
            // La fonction qu'il prend de plus dans la même modification est écrite à sa nouvelle adresse (6854446 : associé qui déménage et devient gérant).
            foreach (var (_, ligneAjoutee) in ajoutees.Where(x => x.Source == quiDemenage.Id))
                await geste.EcrireAsync("UPDATE rcs.Dirigeant SET IdAdresse = @adresse WHERE Id = @id", ct, new SqlParameter("@adresse", nouvelle), new SqlParameter("@id", ligneAjoutee));
            // Celui qui change aussi de fonction : sa nouvelle ligne prend l'adresse, et la mention ne dit que la nouvelle (6955424, 6900970 : ULT_CMPMNTOBS.cls:2113).
            int? copie = copies.TryGetValue(quiDemenage.Id, out var saCopie) ? saCopie : null;
            var ligneAdresse = await LigneAdresseAsync(geste, (renommes.GetValueOrDefault(quiDemenage.Id) ?? quiDemenage) with { IdAdresse = copie is null ? quiDemenage.IdAdresse : null }, nouvelle, ct);
            if (!interne && !jetonAdresses.Contains(ligneAdresse, StringComparison.Ordinal)) jetonAdresses += ligneAdresse;
            if (copie is { } ligneCopie)
            {
                await geste.EcrireAsync("UPDATE rcs.Dirigeant SET IdAdresse = @adresse WHERE Id = @id", ct, new SqlParameter("@adresse", nouvelle), new SqlParameter("@id", ligneCopie));
                continue;
            }
            // Une correction interne garde la date d'effet qu'elle ne saisit pas (6994291).
            await geste.EcrireAsync($"UPDATE rcs.Dirigeant SET IdAdresse = @adresse, IdAction = @action, ModificationCfe = '{(interne ? "X" : "M")}'{(!interne || sonEffet is not null ? ", DateEffetModification = @effet" : "")} WHERE Id = @id", ct,
                new SqlParameter("@adresse", nouvelle), new SqlParameter("@action", idAction), new SqlParameter("@effet", sonEffet ?? effet!.Value),
                new SqlParameter("@id", quiDemenage.Id));
        }

        if (personnes || rangsChoisis.Count > 0) await ReclasserDirigeantsAsync(geste, dossier.Id, [.. rangsChoisis, .. nouveauxPm.Where(p => p.Rang is not null).Select(p => (p.Fonction, p.Denomination, "", p.Rang!.Value))], ct);

        // CESM : l'établissement principal fermé sur place (AEPM, supprimé à l'instant du geste, rang + 100000, fermé par l'action,
        // état CFE F, le devenir choisi ; établissement 483843 de l'action 1548406).
        if (cesm && principalActuel is not null)
        {
            await FermerEtablissementAsync(geste, dossier.Id, principalActuel.Id, principalActuel.Type, idAction, "F", devenir, ct, finSalaries: finSalaries);
        }

        // DISS : l'inscrit PM dissous (la date d'effet, la date de la formalité, le lieu de liquidation et son adresse, le journal et sa date).
        int? adresseLiquidation = null;
        var codeLieu = lieuLiquidation == LieuLiquidateur ? "L" : lieuLiquidation == LieuAutre ? "A" : lieuLiquidation.Length == 0 ? null : "S";
        if (diss && inscritPm.EstPm)
        {
            adresseLiquidation = codeLieu switch
            {
                "S" => siegeActuel?.IdAdresse,
                "L" when autreAdresse is null => domicileLiquidateur,
                _ => autreAdresse is { } al ? await AdresseAsync(geste, al.Numero, al.TypeVoie, al.Voie, al.Complement, al.CodePostal, al.Commune, ct, al.Pays, al.Avant) : null,
            };
            await geste.EcrireAsync("""
                UPDATE rcs.DossierMorale SET DateDissolution = @dissolution, DateFormaliteDissolution = @formalite, LieuLiquidation = @lieu, IdAdresseLiquidation = @adresse,
                       JournalAnnonces = @journal, DateAnnonceDissolution = @jal
                WHERE IdDossier = @d
                """, ct, new SqlParameter("@dissolution", effet!.Value), new SqlParameter("@formalite", jour), new SqlParameter("@lieu", (object?)codeLieu ?? DBNull.Value),
                new SqlParameter("@adresse", (object?)adresseLiquidation ?? DBNull.Value), new SqlParameter("@journal", (object?)NulSiVide(journal) ?? DBNull.Value), new SqlParameter("@jal", (object?)dateJal ?? DBNull.Value),
                new SqlParameter("@d", dossier.Id));
        }

        // DENO : l'inscrit PM prend la nouvelle dénomination, une identité de plus, et garde l'ancienne (INSPM_DENOMINATION_USAGE_ANC, rempli dans les 46 DENO seuls de
        // RIG_DEV, jamais égal à la nouvelle ; « ROSIN GROUPE » -> « ROSIN GROUP », action 1541932) ; la fiche entreprise du dossier prend la
        // nouvelle (ENTRP_DESIGNATION : 46 sur 46, lot44-deno.txt D1). Le sigle n'est pas touché (INSPM_SIGLE_ANC : 0 sur 46).
        if (deno && inscritDeno.EstPm)
        {
            var nom = new Dictionary<string, object?> { ["Denomination"] = nouvelleDenomination };
            await PersonnesRcs.ChangerInscritAsync(geste, dossier.Id, nom, nom, ct);
            await geste.EcrireAsync("UPDATE rcs.DossierMorale SET AncienneDenomination = @ancienne WHERE IdDossier = @d", ct,
                new SqlParameter("@ancienne", inscritDeno.Denomination), new SqlParameter("@d", dossier.Id));
        }

        await EcrireSocieteAsync(geste, dossier, idAction, societe, [.. textes.Select(t => t.Code)], effet!.Value, effetPersonnes ?? effet.Value, jour, demande.Inpi, ct);
        await EcrireEtablissementsAsync(geste, dossier, idAction, societe, effet.Value, demande.Inpi, ct);
        await EcrireFusionAsync(geste, dossier, idAction, societe, [.. textes.Select(t => t.Code)], effet.Value, ct);
        await EcrireCommercantAsync(geste, dossier, commercant, societe, code => textes.First(t => t.Code == code).Effet, jour, ct);
        if (societe.Objet.Length > 0) await RelireActiviteIdentiqueAsync(geste, dossier.Id, ct);
        nouveauSiege ??= societe.NouveauSiege;
        societe.Jeton("CAC", "[TEXTE_DIRIGEANT]", TexteDirigeants("CAC"));

        Task<string> UneLigneAsync(int? adresse) => adresse is { } a ? EcrivainImmatriculation.AdresseSurUneLigneAsync(geste, a, ct) : Task.FromResult("");
        await EcrireMentionsAsync(geste, dossier.Id, idAction, chrono, jour, textes.DistinctBy(t => t.Code).Select(t => (Code: CodeMention(t.Code), t.Effet, t.Mention, diffusions.GetValueOrDefault(t.Code)))
            .Concat(observations.Select(o => (o.Code, Effet: effet!.Value, (string?)o.Texte, (bool?)o.Diffusee))), new Dictionary<string, string>
        {
            // L'associé est introduit par « : », sans retour (« Modification relative aux associés de société civile : ») ; un dirigeant a déjà le sien.
            ["[TEXTE_DIRIGEANT]"] = TexteDirigeants("DSTE"), ["[DIRI_ADR_MOD]"] = jetonAdresses, ["[DATE_CESSATION]"] = $"{effet:dd/MM/yyyy}", ["[DATE_DISSOLUTION]"] = $"{effet:dd/MM/yyyy}",
            ["[CAPITAL_ANC]"] = capi ? await CapitalEcritAsync(geste, capitalActuel.Montant, capitalActuel.Minimum, capitalActuel.Monnaie, ct) : "", ["[CAPITAL]"] = capi ? await CapitalEcritAsync(geste, capital, minimum, monnaie, ct) : "",
            ["[ADR_SIEGE_ANC]"] = tssep ? await UneLigneAsync(siegeActuel?.IdAdresse) : "", ["[ADR_SIEGE]"] = await UneLigneAsync(nouveauSiege),
            ["[ADR_LIQUIDATION]"] = await UneLigneAsync(adresseLiquidation ?? (diss && codeLieu is null ? siegeActuel?.IdAdresse : null)), ["[JAL_DISSOLUTION]"] = diss ? await JournalEcritAsync(geste, journal, dateJal, ct) : "",
            ["[DENO_ANC]"] = inscritDeno.Denomination, ["[DENO]"] = nouvelleDenomination,
        }, ct, societe.Jetons, historiques);
        int? idActionBe = beneficiaires is null ? null : await EcrireBeneficiairesAsync(geste, dossier, demande, beneficiaires, idAction, textes.Count + 1, arrivee.Value, textes[0].Effet, jour, ct);
        if (idActionBe == idAction) idActionBe = null;

        // Le dossier : sa date de mise à jour (le jour de la validation, DSSRC_DATE_MAJ de chaque MB1 relevée) ; « en sommeil » avec sa date de
        // cessation après une CESM (état 2, même avec une dissolution : D2607200294), « dissolution » après une DISS seule (état 3 : D2606100800).
        await geste.EcrireAsync($"""
            UPDATE rcs.Dossier SET ModifieLe = @jour, DateMajInfogreffe = @jour, DateMajIntergreffe = @jour{(cesm ? ", DateCessation = @effet, DateFormaliteCessation = @jour, EtatDossier = '2'" : diss ? ", EtatDossier = CASE WHEN EtatDossier = '2' THEN '2' ELSE '3' END" : "")}
            WHERE Id = @id
            """, ct, new SqlParameter("@jour", jour), new SqlParameter("@effet", effet!.Value), new SqlParameter("@id", dossier.Id));

        var (nouveauNumero, refusNumero) = await TransformerAsync(geste, dossier, idAction, jour, ct);
        if (refusNumero is not null) return IssueGeste.Refuser(refusNumero);

        // La demande validée, son affaire, sa ligne au rapport général ; la réponse à la réclamation.
        var idAffaire = await AffaireAsync(geste, demande, ct);
        await geste.EcrireAsync($"""
            UPDATE rcs.Demande SET Etat = 'V', EstEnCours = 0, NumeroIndicatif = @gestion, Numeros = LEFT(@numeros, 128), ValideeLe = @maintenant, ModifieeLe = @maintenant WHERE Id = @id;
            {DemandesRcs.Lier("IdDossier", "@dossier")}{DemandesRcs.Lier("IdAction", "@action")}{DemandesRcs.Lier("IdActionSecondaire", "@action2", garder: true)}
            """, ct, new SqlParameter("@dossier", dossier.Id), new SqlParameter("@action", idAction), new SqlParameter("@gestion", dossier.Gestion),
            new SqlParameter("@numeros", $"{chrono}-{numDepot}"), new SqlParameter("@action2", System.Data.SqlDbType.Int) { Value = (object?)idActionBe ?? DBNull.Value }, new SqlParameter("@maintenant", geste.Maintenant), new SqlParameter("@id", demande.Id));
        await LigneRapportAsync(geste, demande.Id, "V", ct);
        if (evenementEnAttente is { } evenementRepondu)
            await ReclamationRefusV2.ReceptionAsync(geste, evenementRepondu, reception!.Value, survenus: true, ct);

        // La facture, les éditions « lot un », l'annonce BODACC.
        FacturationV2.Facturation? facture = null;
        int? idClientCree = null;
        if (facturation is not null)
        {
            (facture, idClientCree, var refusFacture) = await FacturationV2.EcrireAsync(geste, facturation, new FacturationV2.DemandeAFacturer(demande.Id, demande.Numero, idAffaire), ct);
            if (facture is null) return IssueGeste.Refuser(refusFacture!);
            // Un micro-entrepreneur ne paie rien : sa demande garde ses articles sans être dite facturée, sauf après une réclamation (22 sur 22 depuis 2025).
            if (micro && !reclamee && demande.Code == LecteurModificationCommercant.CodeCommercant) await geste.EcrireAsync("UPDATE rcs.Demande SET EstFacturee = 0 WHERE Id = @id", ct, new SqlParameter("@id", demande.Id));
        }
        // Le passage CFE (RM0), relié à l'action ; « Le mandataire » est le client facturé (ULT_COPIADRSIG.cls:154-189).
        string? comptePassage = null;
        if (passageCfe is not null)
        {
            var (ecrit, refusPassage) = await PassageCfeV2.EcrireAsync(geste, passageCfe, demande.Id, idAction, dossier.Id, dossier.Denomination,
                                                                       facture?.Facture.Client, ct);
            if (ecrit is null) return IssueGeste.Refuser(IssueGeste.Champ(PassageCfeV2.Etape, PassageCfeV2.ChampCentre, refusPassage!));
            comptePassage = ecrit;
        }
        if (demande.Etat == "N" && evenementEnAttente is { } evenementReclame && facture is not null)
            await FraisReclamationAsync(geste, evenementReclame, facture.Articles, ct);
        var editions = new List<string>();
        foreach (var (code, rang, nombre, sceau, bac, sans, libelle) in Secondaire(demande.Code) ? EditionsSecondaire(demande.Code, demande.Liaison.StartsWith('G'))
                     : EditionsValidation(enTete, beneficiaires is not null, demande.Inpi, textes.Any(t => EstRapportOffice(t.Code)), micro, demande.Code == LecteurModificationCommercant.CodeCommercant))
            if ((facture is not null || code != "FACT_3_IMP") && !Coche(S(EditionsRcsV2.Etape, sans)) && (sans != SansCertificat || depotActes))
            {
                await LignesEditionV2.AjouterAsync(geste, demande.Id, code, rang, null, sceau, ct, nombre, bac, rectoVerso: !(Secondaire(demande.Code) && code is AvisNotification or AvisSecondaire or "AINPI_1_IMP"), differe: true);
                editions.Add(libelle);
            }
        // Le principal qui arrive ici se notifie au greffe du siège, au rang 5 (6 TEPPM sur 6 depuis 2025).
        var principalArrive = Secondaire(demande.Code) && textes.Any(t => t.Code == "TEPPM");
        if (notifies > 0 || principalArrive)
        {
            var idLigne = await LignesEditionV2.AjouterAsync(geste, demande.Id, EcrivainImmatriculation.EditionNotification, (short)(principalArrive ? 5 : 9), null, "sceau-et-signature", ct, 1, "NORMAL", rectoVerso: false, differe: false);
            await EcrivainImmatriculation.NotificationGreffeAsync(geste, idLigne, ct);
            editions.Add("notification aux autres greffes");
        }
        int? idAnnonce = null;
        if (annonce is not null)
        {
            var sonSiege = nouveauSiege ?? (await ActifsAsync(geste, dossier.Id, ct)).FirstOrDefault(e => EstSiege(e.Type))?.IdAdresse;
            var (descriptif, fonds, avecCapital) = await AnnonceFondsAsync(geste, dossier, societe, descriptifs, sonSiege, ct);
            if (!capi && !dossier.Physique && (avecCapital || textes.Any(t => t.Code == "GAEAR"))) capitalPublie = await CapitalPublieAsync(geste, dossier.Id, ct);
            var achete = societe.Inscrit is { } ecrit14 && fonds is { Vente: true } ? ecrit14 : null;
            var dejaAnnonce = achete is null && societe.AvisPrealable;
            var gaec = descriptif == AnnonceGaec;
            if (gaec)
            {
                administration = [.. await GerantsAsync(geste, dossier.Id, formeSociete, ct)];
                var principal = (await ActifsAsync(geste, dossier.Id, ct)).FirstOrDefault(e => EstPrincipal(e.Type));
                societe.Publie = (await ActiviteAsync(geste, await ActiviteDossierAsync(geste, dossier.Id, ct), ct) ?? "", principal is null ? null : await ValeurEtablissementAsync(geste, principal.Id, "DateDebut", ct) as DateTime?, null);
            }
            idAnnonce = await BodaccV2.EcrireModificationAsync(geste, annonce, idAction, new BodaccV2.Modification(
                descriptif, capitalPublie.Montant, capitalPublie.Monnaie, capitalPublie.Variable,
                // Les dirigeants ne se publient qu'avec l'évènement qui les dit (6854100 : la société gérante renommée sous un TSSEP et une ASCI, rien au BODACC).
                nouveauSiege, gaec || coches.Overlaps(["DSTE", "ASSO", "CAC", "DGIE"]) ? administration : []) { Activite = achete is null ? dejaAnnonce && societe.CodeFonds is "DAAC" or "DAAP" ? null : societe.Publie.Activite : achete.Code == "ABDA" ? $"Partie d'activité concernée : {achete.Activite}" : achete.Activite,
                    DateDebut = achete is null ? societe.Publie.Debut : achete.Code == "ACHA" ? null : achete.Debut, Fonds = fonds, AdresseSiege = gaec || achete is not null && !dossier.Physique || dejaAnnonce && societe.CodeFonds is "DAAC" or "DAAP" ? sonSiege : null, NomCommercial = await NomCommercialAsync(geste, dossier.Id, ct), DateEffet = textes.Where(t => t.Code == "RACT" || t.Code == "ACHA" && achete is not null).Select(t => (DateTime?)t.Effet).FirstOrDefault(),
                    // L'adresse de l'établissement ne se publie que s'il change (TSPP).
                    Personne = dossier.Physique && await Radiation.CommercantAsync(geste, dossier.Id, ct) is { } qui ? textes.Any(t => t.Code == "TSPP") ? qui : qui with { AdresseEtablissement = 0 } : null }, ct);
        }

        var faits = new List<string>();
        if (partants.Count > 0) faits.Add($"départ de {string.Join(", ", partants.Select(p => $"{p.Patronyme} {p.Prenoms} ({p.Fonction})"))}");
        if (changements.Count > 0)
            faits.Add($"changement de fonction de {string.Join(", ", changements.Select(c => $"{c.Dirigeant.Patronyme} {c.Dirigeant.Prenoms} ({c.Dirigeant.Fonction} devient {c.Fonction})"))}");
        if (cumuls.Count > 0) faits.Add($"fonction ajoutée à {string.Join(", ", cumuls.Select(c => $"{c.Nom} {c.Prenoms}".Trim() + $" ({c.Actuelle}, aussi {c.Fonction})"))}");
        if (nouveaux.Count > 0)
            faits.Add($"arrivée de {string.Join(", ", nouveaux.Select(n => $"{n.Nom} {n.Prenoms} ({n.Fonction})"))}{(numerosCasier.Count == 0 ? "" : $", casier judiciaire à interroger : {string.Join(", ", numerosCasier)}")}");
        if (nouveauxPm.Count > 0)
            faits.Add($"arrivée de {string.Join(", ", nouveauxPm.Select(p => $"{p.Denomination} ({p.Fonction}{(p.Representant is { } r ? $", représentée par {r.Nom} {r.Prenoms}" : "")})"))}");
        foreach (var r in representants.Where(r => r.Partants.Count + r.Nouveaux.Count > 0))
            faits.Add($"représentant permanent de {r.Societe.Patronyme} ({r.Societe.Fonction}) : {string.Join(", ", r.Partants.Select(p => $"départ de {p.Qui.Nom} {p.Qui.Prenoms}").Concat(r.Nouveaux.Select(n => $"arrivée de {n.Nom} {n.Prenoms}")))}");
        foreach (var (quiDemenage, nda, _, _) in demenagements)
            faits.Add($"nouvelle adresse de {quiDemenage.Patronyme} {quiDemenage.Prenoms} ({quiDemenage.Fonction}) : " +
                      $"{string.Join(" ", new[] { nda.Numero, nda.TypeVoie, nda.Voie }.Where(m => m.Length > 0))}, {nda.CodePostal} {nda.Commune.ToUpperInvariant()}");
        if (cesm) faits.Add($"activité cessée le {effet:dd/MM/yyyy}, établissement principal fermé, dossier en sommeil");
        if (diss) faits.Add($"dissolution du {effet:dd/MM/yyyy}, liquidation {(codeLieu == "S" ? "au siège" : codeLieu == "L" ? "chez le liquidateur" : codeLieu is null ? "sans lieu" : "à l'adresse saisie")}, " +
                            (journal.Length > 0 ? $"journal {journal} du {dateJal:dd/MM/yyyy}" : "sans annonce légale"));
        if (tssep) faits.Add($"nouveau siège {string.Join(" ", new[] { S(EtapeSiege, ChampNumeroVoie), S(EtapeSiege, ChampTypeVoie), voie }.Where(m => m.Length > 0))}, {codePostal} {commune.ToUpperInvariant()}");
        if (capi) faits.Add($"capital {(capital is null ? "variable" : $"{Montant(capital.Value)} {monnaie}")}{(variable && capital is not null ? " variable" : "")}");
        if (societe.Forme.Length > 0) faits.Add($"forme juridique {societe.Forme}");
        if (societe.Etablissements.Count > 0) faits.Add($"établissement{(societe.Etablissements.Count > 1 ? "s" : "")} : {string.Join(", ", societe.Etablissements.Select(l => string.Join("+", l.Codes)))}");
        if (societe.Fusion is { } operation) faits.Add($"{(operation == "FUSI" ? "fusion" : "apport partiel d'actif")} avec {(societe.Participantes.Count == 0 ? "les sociétés nommées dans la mention" : string.Join(", ", societe.Participantes.Select(p => p.Denomination)))}");
        if (societe.NomsDomaine.Count > 0) faits.Add($"nom de domaine : {string.Join(", ", societe.NomsDomaine.Select(n => $"{n.Nom} {(n.Ajoute ? "ajouté" : "supprimé")}"))}");
        if (societe.Tupa is { } unique) faits.Add($"dissolution du {effet:dd/MM/yyyy}, patrimoine transmis à {unique.Denomination}");
        if (commercant.Domicile is { } chez) faits.Add($"nouveau domicile {string.Join(" ", new[] { chez.Numero, chez.TypeVoie, chez.Voie }.Where(m => m.Length > 0))}, {chez.CodePostal} {chez.Commune.ToUpperInvariant()}");
        if (commercant.NomUsage.Length > 0) faits.Add($"nom d'usage {(commercant.NomUsage == Retiree ? "retiré" : commercant.NomUsage)}");
        if (commercant.Patronyme.Length > 0) faits.Add($"nom de naissance {commercant.Patronyme}");
        if (commercant.Conjoint.Length > 0) faits.Add($"conjoint collaborateur : {commercant.Conjoint.ToLowerInvariant()} de {commercant.ConjointEcrit}");
        if (commercant.Cessation) faits.Add("activité cessée temporairement, dossier en sommeil");
        if (beneficiaires is not null)
            faits.Add($"bénéficiaires effectifs ({beneficiaires.Code}) : {beneficiaires.Nouveaux.Count} nouveau(x), {beneficiaires.Modifies.Count} modifié(s), {beneficiaires.Partants.Count} parti(s)" +
                      $"{(beneficiaires.Arrivee is null ? "" : $", deuxième action (arrivée {beneficiaires.Arrivee}, inscription {beneficiaires.Chrono})")}");
        if (dossier.Vers is { } vers) faits.Add($"dossier {vers.Depart} devenu {vers.Arrivee}{(nouveauNumero is null ? "" : $", nouveau numéro de gestion {FormeLigne.NumeroGestion(nouveauNumero)}")}");
        if (deno) faits.Add($"dénomination « {inscritDeno.Denomination} » devenue « {nouvelleDenomination} »");
        var message = $"Modification enregistrée dans la base du greffe : dossier {FormeLigne.NumeroGestion(dossier.Gestion)} de {dossier.Denomination}, " +
                      $"demande {demande.Numero} validée, arrivée {numArrivee}, inscription {chrono}, {(numDepot is null ? "sans dépôt d'actes" : $"dépôt {numDepot}{(actes.Count == 0 ? " sans acte saisi" : $" ({actes.Count} acte{(actes.Count > 1 ? "s" : "")} : {string.Join(", ", actes.Select(a => a.Piece))})")}")}, " +
                      $"évènement{(textes.Count > 1 ? "s" : "")} " +
                      $"{string.Join(", ", textes.Select(t => t.Code))} ({string.Join(" ; ", faits)}) ; {facture?.Message() ?? "gratuite, sans facture"} ; éditions mises dans la file : " +
                      $"{(editions.Count == 0 ? "aucune" : string.Join(", ", editions))} ; " +
                      $"{(annonce is null ? "sans annonce BODACC" : BodaccV2.Message(annonce))}" +
                      $"{(motifPublication is null ? "" : $" ({motifPublication})")}{(comptePassage is null ? "" : $" ; {comptePassage}")}. {NonRepris}";
        if (avertissements.Count > 0) message += " Attention : " + string.Join(" ", avertissements);
        return IssueGeste.Ecrit(message, [demande.Id.ToString(CultureInfo.InvariantCulture)],
        [
            new TraceGeste("dossier", $"le dossier RCS {FormeLigne.NumeroGestion(dossier.Gestion)}", dossier.Id.ToString(CultureInfo.InvariantCulture), "a modifie", null,
                new { Demande = demande.Numero, Arrivee = numArrivee, Chrono = chrono, Depot = numDepot, Evenements = textes.Select(t => t.Code).ToArray(), Cumuls = cumuls.Select(c => $"{c.Actuelle} {c.Nom} {c.Prenoms} + {c.Fonction}").ToArray(),
                      Partants = partants.Select(p => $"{p.Fonction} {p.Patronyme} {p.Prenoms}").ToArray(),
                      Changements = changements.Select(c => $"{c.Dirigeant.Fonction} {c.Dirigeant.Patronyme} {c.Dirigeant.Prenoms} -> {c.Fonction}").ToArray(),
                      Nouveaux = nouveaux.Select(n => $"{n.Fonction} {n.Nom} {n.Prenoms}").ToArray(),
                      NouveauxPm = nouveauxPm.Select(p => $"{p.Fonction} {p.Denomination}{(p.Representant is { } r ? $" représentée par {r.Nom} {r.Prenoms}" : "")}").ToArray(), NouveauSiege = nouveauSiege, Capital = capi ? capital : null,
                      Representants = representants.Select(r => $"{r.Societe.Fonction} {r.Societe.Patronyme} - {string.Join(", ", r.Partants.Select(p => $"{p.Qui.Nom} {p.Qui.Prenoms}"))} + {string.Join(", ", r.Nouveaux.Select(n => $"{n.Nom} {n.Prenoms}"))}").ToArray(),
                      Domicile = demenagements.Select(d => $"{d.Dirigeant.Fonction} {d.Dirigeant.Patronyme} {d.Dirigeant.Prenoms}").ToArray(), NouvelleAdresse = adresseDomicile,
                      Cessation = cesm ? effet : null, Dissolution = diss ? effet : null, LieuLiquidation = diss ? codeLieu : null, AdresseLiquidation = adresseLiquidation,
                      AncienneDenomination = deno ? inscritDeno.Denomination : null, NouvelleDenomination = deno ? nouvelleDenomination : null }),
            .. facture?.Traces(idClientCree) ?? [],
            .. idAnnonce is { } ida
                ? [new TraceGeste("dossier", $"l'annonce BODACC {annonce!.Type} du dossier {FormeLigne.NumeroGestion(dossier.Gestion)}", ida.ToString(CultureInfo.InvariantCulture),
                    "a cree", null, new { annonce.Type, annonce.Etat, Action = idAction })]
                : Array.Empty<TraceGeste>(),
        ]);
    }

    /// <summary>
    /// LA RÉCLAMATION, LA MISE EN ATTENTE ET LE REFUS d'une modification (voir l'en-tête, « CE QU'ÉCRIT UNE DÉCISION ») : la modification n'est
    /// pas enregistrée ; la demande passe réclamée (N), en attente (W) ou refusée (O), avec son évènement attendu, son motif, sa lettre et, pour
    /// un refus, sa facture et sa lettre recommandée.
    /// </summary>
    private static async Task<IssueGeste> DeciderAsync(GesteEnCours geste, DemandeRecue demande, DossierModifie dossier, CancellationToken ct)
    {
        // La radiation sur notification d'un autre greffe (RY) n'est jamais facturée, même refusée (46 refus sur 46 depuis 2025).
        var gratuite = demande.Code == EcrivainFormaliteOffice.Ry;
        string S(string etape, string champ) => Saisi(geste, etape, champ);
        var jour = geste.Maintenant.Date;
        var (motif, erreursMotif) = await ReclamationRefusV2.MotifAsync(geste, "EstReclamationRegistre", "EstRefusRegistre", ct, attenteAdmise: true);
        var erreurs = new List<ChampEnErreur>(erreursMotif);
        var decision = ReclamationRefusV2.Decision(geste);
        var (refus, attente) = (decision == ReclamationRefusV2.Refuser, decision == ReclamationRefusV2.Attendre);
        var etat = refus ? "O" : attente ? "W" : "N";
        DateTime? arrivee = demande.Creation?.Date ?? jour;
        if (S(EtapeDemande, ChampArrivee) is { Length: > 0 } texteArrivee)
        {
            if (Date(texteArrivee) is { } lue) arrivee = lue.Date;
            else erreurs.Add(IssueGeste.Champ(EtapeDemande, ChampArrivee, $"« {EtapeDemande} › {ChampArrivee} » : date illisible ({texteArrivee})."));
        }
        if (arrivee > jour) erreurs.Add(IssueGeste.Champ(EtapeDemande, ChampArrivee, "La date d'arrivée doit être antérieure ou égale à la date du jour."));
        var evenement = await ReclamationRefusV2.EvenementAsync(geste, demande.Id, TypeEvenementAttendu, ct);
        var reclamee = evenement is { } ev && await ReclameeAsync(geste, ev, ct);
        // La lettre d'un refus (MODELE_LI_EDITION ARECRET22, 23, 24) : même règle que l'immatriculation (EcrivainImmatriculation.DeciderAsync).
        var lettre = S(EtapeReclamation, ChampLettreRefus);
        var sansLettre = Coche(S(EditionsRcsV2.Etape, SansLettre));
        // La copie CFE de la lettre (EcrivainImmatriculation.ChampCopieCfe ; RIG_DEV depuis 2025 : 739 refus MB1 « non régularisée » en INPI la
        // portent, ARECLARET_33_IMP au rang 2, et 30 « non-conformité », ARECLARET_34_IMP) : seulement avec la lettre d'un refus.
        var copieCfe = Coche(S(EtapeReclamation, EcrivainImmatriculation.ChampCopieCfe));
        if (copieCfe && (!refus || sansLettre))
            erreurs.Add(IssueGeste.Champ(EtapeReclamation, EcrivainImmatriculation.ChampCopieCfe, refus
                ? $"La copie au CFE est celle de la lettre de refus : décochez « {SansLettre} » à l'étape « {EditionsRcsV2.Etape} », ou décochez la copie."
                : $"La copie au CFE accompagne la lettre d'un refus : décochez-la pour « {decision} »."));
        if (!refus && lettre.Length > 0)
            erreurs.Add(IssueGeste.Champ(EtapeReclamation, ChampLettreRefus, $"La lettre de refus ne sert qu'à un refus : videz-la pour « {decision} »."));
        else if (refus && !sansLettre)
        {
            if (lettre.Length == 0)
                erreurs.Add(IssueGeste.Champ(EtapeReclamation, ChampLettreRefus,
                    $"La lettre de refus est obligatoire : « {LettreNonRegularisee} », « {LettreNonConformite} » ou « {LettreDemandeClient} » (les notifications de refus de RIG v2)."));
            else if (lettre is not (LettreNonRegularisee or LettreNonConformite or LettreDemandeClient))
                erreurs.Add(IssueGeste.Champ(EtapeReclamation, ChampLettreRefus,
                    $"« {lettre} » n'est pas une lettre de refus : « {LettreNonRegularisee} », « {LettreNonConformite} » ou « {LettreDemandeClient} »."));
            else if (lettre == LettreNonRegularisee && !reclamee)
                erreurs.Add(IssueGeste.Champ(EtapeReclamation, ChampLettreRefus,
                    $"« {LettreNonRegularisee} » notifie le refus d'une demande réclamée : celle-ci ne l'a jamais été. Choisissez « {LettreNonConformite} » ou « {LettreDemandeClient} »."));
            else if (lettre == LettreNonConformite && reclamee)
                erreurs.Add(IssueGeste.Champ(EtapeReclamation, ChampLettreRefus,
                    $"« {LettreNonConformite} » notifie un refus direct, sans réclamation : cette demande a été réclamée. Choisissez « {LettreNonRegularisee} » ou « {LettreDemandeClient} »."));
        }
        DateTime? reception = null;
        if (S(EtapeReclamation, ReclamationRefusV2.ChampDateReception) is { Length: > 0 } texteReception)
        {
            if (evenement is null)
                erreurs.Add(IssueGeste.Champ(EtapeReclamation, ReclamationRefusV2.ChampDateReception,
                    "La demande n'est ni en réclamation ni en attente : la date de réception ne sert qu'à la réponse à une réclamation."));
            else if (Date(texteReception) is not { } lue || lue.Date > jour)
                erreurs.Add(IssueGeste.Champ(EtapeReclamation, ReclamationRefusV2.ChampDateReception,
                    $"« {texteReception} » n'est pas une date de réception antérieure ou égale à la date du jour."));
            else reception = lue.Date;
        }
        var client = S(FacturationV2.Etape, FacturationV2.ChampClient);
        if (refus && !gratuite && client.Length == 0)
            erreurs.Add(IssueGeste.Champ(FacturationV2.Etape, FacturationV2.ChampClient,
                "Le client à facturer est obligatoire : un refus est facturé (décision de refus, avec la réclamation qui l'a précédé)."));
        if (!refus && Facturation.Skip(2).FirstOrDefault(c => S(FacturationV2.Etape, c).Length > 0) is { } champFacture)
            erreurs.Add(IssueGeste.Champ(FacturationV2.Etape, champFacture,
                $"{(attente ? "Une mise en attente" : "Une réclamation")} n'est pas facturée à sa saisie : ses frais le sont avec le refus ou la validation qui suit. Videz ce champ."));
        if (erreurs.Count > 0) return IssueGeste.Refuser([.. erreurs]);

        // La facture du refus (REJETRCS : RCREJ après une réclamation, puis RCSMOPMR22 : RCRET), chaque titre avec sa composition.
        FacturationV2.Preparation? facturation = null;
        FacturationV2.ClientChoisi? clientLettre = null;
        if (refus && !gratuite)
        {
            // Le titre RCREJ n'a pas de composition en base (FraisReclamations) : son acte de greffe le suit, en même quantité. Le refus d'un
            // commerçant ne facture pas l'avis (le 9 de la composition de RCRET : 37 des 49 RA1 refusées depuis 2025).
            var physique = Radiation.EstPersonne(demande.Code) || dossier.Physique;
            var nomme = physique && await FormaliteOfficeV2.DossierAsync(geste, dossier.Id, ct) is { } fiche ? fiche.AvecCivilite : dossier.Denomination;
            List<FacturationV2.ArticleDemande> articles = reclamee ? [.. EcrivainImmatriculation.FraisReclamations(await EcrivainImmatriculation.NombreReclamationsAsync(geste, evenement!.Value, ct), nomme)] : [];
            articles.AddRange(demande.Code is "RA1" or "RI1" ? [new("21-RCRET", 1, reclamee ? null : nomme) { TraiterCodeTitre = false }, new("21-1", 1), new("806", 1)] : [new("21-RCRET", 1, reclamee ? null : nomme)]);
            var (preparee, refusFacturation) = await FacturationV2.PreparerAsync(geste, dossier.Entite, demande.Code, articles, arrivee!.Value, demande.Inpi, ct);
            if (preparee is null) return refusFacturation!;
            facturation = preparee;
        }
        else if (client.Length > 0)
        {
            var (lu, expedition, refusClient) = await FacturationV2.ClientsAsync(geste, dossier.Entite, demande.Code, ct);
            if (lu is null) return refusClient!;
            clientLettre = expedition ?? lu;
        }

        // ------------------------------------------------ LES ÉCRITURES (9RMJ21 « rejet attendre formalité »)
        string? numArrivee = null;
        var idAction = demande.IdAction;
        if (idAction is null)
        {
            // Un avis prealable n'a pas de numero d'arrivee au registre (0 des 250 depuis 2025).
            var (numero, refusNumero) = demande.Code == AvisPrealable.Code ? (null, null) : await NumeroAsync(geste, "RA1", arrivee!.Value.Year, ct);
            if (refusNumero is not null) return IssueGeste.Refuser(refusNumero!);
            numArrivee = numero;
            idAction = await geste.InsererAsync("rcs.Action", "Id", new Dictionary<string, object?>
            {
                ["IdDossier"] = dossier.Id, ["NumeroArrivee"] = numero, ["DateArrivee"] = arrivee.Value, ["CodeProcessus"] = demande.Code,
                ["EtatAction"] = "1",
            }, ct);
        }
        int? idExpedition = null;
        if (clientLettre is not null) idExpedition = (await FacturationV2.ClientAsync(geste, clientLettre, ct)).Id;
        await geste.EcrireAsync("UPDATE rcs.Demande SET Etat = @etat, EstEnCours = 0, IdClientExpedition = ISNULL(@expedition, IdClientExpedition) WHERE Id = @id", ct,
            new SqlParameter("@etat", etat), new SqlParameter("@expedition", System.Data.SqlDbType.Int) { Value = (object?)idExpedition ?? DBNull.Value }, new SqlParameter("@id", demande.Id));
        await DemandesRcs.LierAsync(geste, demande.Id, ct, ("IdAction", idAction), ("IdDossier", dossier.Id));
        await LigneRapportAsync(geste, demande.Id, etat, ct);
        var ecrite = await ReclamationRefusV2.EcrireAsync(geste, demande.Id, TypeEvenementAttendu, etat, motif!, reception, ct);
        FacturationV2.Facturation? facture = null;
        int? idClientCree = null;
        if (refus)
            await geste.InsererAsync("rcs.Reclamation", "Id", new Dictionary<string, object?>
            {
                ["IdDemande"] = demande.Id, ["TypeReclamation"] = TypeEvenementRetour, ["EstSurvenue"] = true, ["TransmiseLe"] = geste.Maintenant,
            }, ct);
        if (facturation is not null)
        {
            var (ecriteFacture, cree, refusFacture) = await FacturationV2.EcrireAsync(geste, facturation,
                new FacturationV2.DemandeAFacturer(demande.Id, demande.Numero, await AffaireAsync(geste, demande, ct)), ct);
            if (ecriteFacture is null) return IssueGeste.Refuser(refusFacture!);
            (facture, idClientCree) = (ecriteFacture, cree);
            await FraisReclamationAsync(geste, ecrite.IdEvenement, ecriteFacture.Articles, ct);
            await ReclamationRefusV2.FraisRefusAsync(geste, ecrite.IdEvenement, ecriteFacture.Facture.Ttc, ct);
        }

        // Les lettres « lot un », immédiates, aux rangs des MB1 de RIG_DEV (la lettre recommandée au rang 7, pas 9 comme une B1_C).
        var editions = new List<string>();
        if (!refus && !sansLettre)
        {
            await LignesEditionV2.AjouterAsync(geste, demande.Id, "ARECLAREJ_9_IMP", 1, null, "signature", ct, gratuite ? (short)2 : (short)1, rectoVerso: true);
            editions.Add("lettre de réclamation");
        }
        if (refus)
        {
            if (!sansLettre)
            {
                var (codeLettre, rangLettre) = lettre switch
                {
                    LettreNonRegularisee => ("ARECLARET_23_IMP", (short)1),
                    LettreDemandeClient => ("ARECLARET_22_IMP", (short)3),
                    _ => ("ARECLARET_24_IMP", (short)5),
                };
                await LignesEditionV2.AjouterAsync(geste, demande.Id, codeLettre, rangLettre, null, "sceau-et-signature", ct, gratuite && lettre == LettreNonRegularisee ? (short)2 : (short)1, rectoVerso: true);
                editions.Add("lettre de refus");
                if (copieCfe)
                {
                    var (codeCopie, rangCopie) = EcrivainImmatriculation.CopieCfe(lettre);
                    await LignesEditionV2.AjouterAsync(geste, demande.Id, codeCopie, rangCopie, null, "sceau-et-signature", ct, rectoVerso: true);
                    editions.Add("copie de la lettre de refus au CFE");
                }
            }
            if (facture is not null && !Coche(S(EditionsRcsV2.Etape, SansFacture)))
            {
                await LignesEditionV2.AjouterAsync(geste, demande.Id, "FACT_3_IMP", 8, null, "sceau-et-signature", ct, rectoVerso: true);
                editions.Add("facture");
            }
            // Le refus direct d'une RY part sans recommandé (37 sur 37 depuis août 2025) ; après une réclamation, avec.
            if (!sansLettre && !(gratuite && lettre != LettreNonRegularisee))
            {
                await LignesEditionV2.AjouterAsync(geste, demande.Id, "ILRARRET_1_IMP", 7, null, "sceau-et-signature", ct, bac: "SB3");
                var reference = demande.Liaison.Length > 0 ? demande.Liaison : demande.Numero;
                await geste.InsererAsync("edi.LettreRecommandee", "Id", new Dictionary<string, object?>
                {
                    ["IdAction"] = idAction, ["DateEnvoi"] = jour, ["Reference1"] = reference.Length > 15 ? reference[..15] : reference,
                    ["EstAvecAccuse"] = true, ["TauxRecommandation"] = "R1",
                }, ct);
                editions.Add("lettre recommandée avec accusé de réception");
            }
        }

        var quoi = refus ? "Refus" : attente ? "Mise en attente" : "Réclamation";
        var laquelle = gratuite || Radiation.Processus.ContainsKey(demande.Code) ? "de la radiation" : demande.Code == AvisPrealable.Code ? "de l'avis préalable" : "de la modification";
        var message = $"{quoi} {laquelle} du dossier {FormeLigne.NumeroGestion(dossier.Gestion)} de {dossier.Denomination} {(refus ? "enregistré" : "enregistrée")} " +
                      $"dans la base du greffe : demande {demande.Numero} {(refus ? "refusée" : attente ? "en attente" : "en réclamation")}" +
                      (numArrivee is null ? "" : $", arrivée {numArrivee}") + $", motif {motif!.Code} : {motif.Texte}" +
                      (facture is not null ? $" ; {facture.Message()}" : gratuite ? " ; gratuite" : " ; non facturée à sa saisie (frais facturés avec le refus ou la validation qui suit)") +
                      $" ; éditions mises dans la file : {(editions.Count == 0 ? "aucune" : string.Join(", ", editions))}." +
                      // La réponse au guichet unique : le service EDI de RIG v2 la construit des lignes d'édition posées ici
                      // (EdiInpiFormalite.GetLignesEditionAExtraire, EdiInpiFormalite.cs:47-75), comme pour l'immatriculation.
                      "";
        return IssueGeste.Ecrit(message, [demande.Id.ToString(CultureInfo.InvariantCulture)],
        [
            new TraceGeste("dossier", $"{(refus ? "le refus" : attente ? "la mise en attente" : "la réclamation")} {laquelle} du dossier {FormeLigne.NumeroGestion(dossier.Gestion)}",
                demande.Id.ToString(CultureInfo.InvariantCulture), "a modifie", null, new Dictionary<string, string>
                {
                    ["Demande"] = demande.Numero, ["État"] = etat, ["Motif"] = $"{motif.Code} : {motif.Texte}", ["Événement attendu"] = TypeEvenementAttendu,
                }),
            .. (facture?.Traces(idClientCree) ?? []),
        ]);
    }

    /// <summary>Les éditions « lot un » d'une MB1 validée (11 597 MB1 validées depuis 2025 dans RIG_DEV) : modèle, rang, exemplaires, sceau, bac,
    /// la case qui la retire, son libellé au message.</summary>
    private static IEnumerable<(string Code, short Rang, short Nombre, string Sceau, string Bac, string Sans, string Libelle)> EditionsValidation(bool beneficiairesSeuls, bool beneficiaires, bool inpi, bool rapportee, bool micro = false, bool commercant = false) =>
    [
        ("EFORMA1_1_IMP", 1, 1, "signature", "NORMAL", SansLettre, "lettre d'envoi de la formalité"),
        // Le document des bénéficiaires effectifs, avec chaque déclaration ; le Kbis, sauf pour des bénéficiaires seuls (0 sur 1 047) : trois exemplaires, quatre hors guichet unique.
        .. beneficiaires ? [("KBISXML_2_PDF", (short)2, (short)1, "sceau-et-signature", "SB", SansKbis, "document des bénéficiaires effectifs")] : Array.Empty<(string, short, short, string, string, string, string)>(),
        ("FACT_3_IMP", 2, 1, "sceau-et-signature", "NORMAL", SansFacture, "facture"),
        .. beneficiairesSeuls ? [] : new (string, short, short, string, string, string, string)[] { ("KBISXML_1_PDF", 3, (short)(micro ? 1 : inpi ? 3 : 4), "sceau-et-signature", "SB", SansKbis, "extrait Kbis") },
        ("CDAS_1_IMP", 6, 1, "sceau-et-signature", "SB", SansCertificat, "certificat de dépôt des actes"),
        // La mention d'office rapportée part à l'INPI (427 des 427 MORCA et MORAP depuis 2025).
        .. rapportee ? [("AINPI_1_IMP", (short)10, (short)1, "sceau-et-signature", "NORMAL", SansLettre, "avis à l'INPI")] : Array.Empty<(string, short, short, string, string, string, string)>(),
        // Celle d'un commerçant s'annonce aussi par lettre (25 des 28 depuis le 01/09/2025).
        .. rapportee && commercant ? [("LDAPRM_1_IMP", (short)14, (short)1, "signature", "NORMAL", SansLettre, "lettre au commerçant")] : Array.Empty<(string, short, short, string, string, string, string)>(),
    ];

    /// <summary>Les articles de la modification elle-même (RCSMOPMP22 ; RIG_DEV, demandes d'un seul évènement depuis 2025) : aucun pour des bénéficiaires seuls, sauf le dépôt ; le titre RCMPM ;
    /// l'inscription modificative 44, ou 40 pour un établissement ouvert (246 sur 246), aucune pour une rue renommée (74 sur 76, gratuite) ni pour des actes substitués seuls (4 sur 4, 6968652) ; 45 pour une forme changée ; la taxe
    /// BODACC ; le dépôt 52 ; une mention d'office rapportée a les siens (ArticlesRapportOffice).</summary>
    private static IEnumerable<FacturationV2.ArticleDemande> ArticlesModification(string[] codes, string origineFonds, bool beneficiairesSeuls, string? taxe, bool depot, bool inpi, string denomination)
    {
        if (!beneficiairesSeuls)
        {
            yield return new("21-RCMPM", 1, denomination);
            if (codes.All(Ouvertures.Contains)) yield return new("21-40", 1);
            else if (codes.Any(EstRapportOffice)) { foreach (var a in ArticlesRapportOffice(codes, inpi)) yield return a; }
            else if (!codes.All(c => c is "RUE" or "RUEDI" or "SUBRP")) yield return new("21-44", 1);
            if (codes.Any(c => c is "FORM" or "GAEAR")) yield return new("21-45", 1);
            if (FactureFonds(codes, origineFonds)) yield return new("21-55", 1);
            // Le principal venu d'un autre ressort (8 sur 8 depuis 2025).
            if (codes.Contains("TEPMH")) yield return new("21-49", 1);
            if (taxe is not null) yield return new(taxe, 1) { SansPrix = true, TauxGarde = true };
        }
        if (depot) yield return new("21-52", 1);
        // Des actes substitués à un dépôt d'avant (SUBRP) : sans dépôt nouveau, chacun paie le sien, deux d'habitude (7012615, 7020814) ; l'agent corrige la quantité au tableau.
        else if (codes.Contains("SUBRP")) yield return new("21-52", 2);
    }

    /// <summary>Les articles des bénéficiaires (FactuBE) : BEEMOD et sa composition, BEEHISTO pour une régularisation.</summary>
    private static IEnumerable<FacturationV2.ArticleDemande> ArticlesBeneficiaires(Beneficiaires? b, bool inpi, string? denomination)
    {
        if (b is null) yield break;
        // Le titre n'a pas toujours sa composition dans les tarifs : ses articles sont nommes, comme RIG v2 les facture (84-2 une modification, 44-2 une régularisation).
        if (b.Code == "BEF") { yield return new("21-BEIMM", 1, denomination) { TraiterCodeTitre = false }; yield return new("21-84-1", 1); }
        else if (b.Code == "MBEG") yield return new("21-MBEG", 1, denomination) { TraiterCodeTitre = false };
        else
        {
            yield return new(b.Code == "BEFH" ? "18-BEEHISTO" : "21-BEEMOD", 1, denomination) { TraiterCodeTitre = false };
            yield return new(b.Code == "BEFH" ? "21-44-2" : "21-84-2", 1);
            yield return inpi ? new("801", 1) : new("822", 1) { TauxGarde = true };
        }
        // Un signalement de divergence réglé : son titre, un acte 1 et la lettre, recommandée (806) ou simple (801), par relance (ULT_ADD_FACTBE.cs ; 36 demandes depuis le 15/10/2025).
        if (b.LettresSimples > 0) { yield return new("21-BEDIV", b.LettresSimples) { TraiterCodeTitre = false }; yield return new("21-1", b.LettresSimples); yield return new("801", b.LettresSimples); }
        if (b.LettresRecommandees > 0) { yield return new("21-BEDIVLR", b.LettresRecommandees) { TraiterCodeTitre = false }; yield return new("21-1", b.LettresRecommandees); yield return new("806", b.LettresRecommandees); }
    }

    /// <summary>La case que coche une modification de cette fonction : les associés d'une société civile (ASCI), ceux d'une société en nom collectif (ASSO), les commissaires aux comptes (CAC), les membres et les dirigeants d'un groupement (MGIE, DGIE), sinon les dirigeants (DSTE).</summary>
    internal static string CasePour(string fonction, string type) => type.StartsWith('C') ? fonction == "MBGI" ? ChampMgie : ChampDgie : Commissaire(fonction) ? ChampCac : fonction == "ASNC" ? ChampAsso : type.StartsWith('D') && fonction is "ASSO" or "ASCP" ? ChampAsci : ChampDste;

    /// <summary>Les évènements de « Autres évènements », et ceux d'un établissement : ce que l'écran propose.</summary>
    internal static string[] CodesAutres => [.. SansDonnee, .. Automatiques, .. Evenements.Select(e => e.Code)];
    internal static string[] CodesEtablissement => [.. EvenementsEtablissement.Keys];

    /// <summary>Un commissaire aux comptes (CC, CCT titulaire, CCS suppléant).</summary>
    private static bool Commissaire(string fonction) => fonction is "CC" or "CCT" or "CCS";

    private static async Task<string?> NomCommercialAsync(GesteEnCours geste, int dossier, CancellationToken ct)
        => (await ActifsAsync(geste, dossier, ct)).FirstOrDefault(e => EstPrincipal(e.Type)) is { } principal ? NulSiVide(Lu(await ValeurEtablissementAsync(geste, principal.Id, "NomCommercial", ct))) : null;

    /// <summary>La demande reçue de numéro <paramref name="numero"/>, verrouillée pour le geste ; null et le refus sinon.</summary>
    private static async Task<(DemandeRecue? Demande, string? Refus)> DemandeAsync(GesteEnCours geste, string numero, CancellationToken ct, bool radiation = false, bool notification = false, bool avis = false)
    {
        await using var r = await geste.LireAsync("""
            SELECT TOP (1) d.Id AS DMND_ID_DMND, d.NumeroDemande AS DMND_NUM_DEMANDE, d.Nom AS DMND_NOM, d.IdAffaire AS DMND_ID_AFFRE, d.CreeLe AS DMND_DATE_CREATION, d.Etat AS DMND_ETAT_DEMANDE, d.CodeFonction AS DMND_CODE_PROSS,
                   d.NumeroLiaison AS DMND_NUM_LIAISON, d.IdAction AS DMND_ID_ACTRC, d.IdDossier AS DMND_ID_DSRCS
            FROM rcs.DemandeLiee AS d WITH (UPDLOCK) WHERE d.NumeroDemande = @n ORDER BY d.Id DESC
            """, ct, new SqlParameter("@n", numero));
        if (!await r.ReadAsync(ct)) return (null, $"Aucune demande ne porte le numéro « {numero} » dans la base du greffe.");
        var code = FormeLigne.Texte(r, "DMND_CODE_PROSS");
        if (radiation && !Radiation.Processus.ContainsKey(code))
            return (null, $"La demande {numero} est une formalité « {code} », pas une radiation sur demande ({string.Join(", ", Radiation.Processus.Keys)}).");
        if (avis && code != AvisPrealable.Code) return (null, $"La demande {numero} est une formalité « {code} », pas un avis préalable ({AvisPrealable.Code}).");
        if (!radiation && !notification && !avis && !Processus.ContainsKey(code))
            return (null, $"La demande {numero} est une formalité « {code} », pas une modification du registre ({string.Join(", ", Processus.Keys)}).");
        var etat = FormeLigne.Texte(r, "DMND_ETAT_DEMANDE");
        if (etat is "V" or "T") return (null, $"La demande {numero} est déjà validée : {(radiation ? "le dossier est radié" : avis ? "son annonce est préparée" : "sa modification est inscrite")}.");
        if (etat == "O") return (null, $"La demande {numero} est refusée : elle ne se valide plus.");
        if (etat == "X") return (null, $"La demande {numero} est supprimée.");
        var liaison = FormeLigne.Texte(r, "DMND_NUM_LIAISON");
        int? Entier(int i) => r.IsDBNull(i) ? null : Convert.ToInt32(r.GetValue(i), CultureInfo.InvariantCulture);
        return (new DemandeRecue(r.GetInt32(0), code, FormeLigne.Texte(r, "DMND_NUM_DEMANDE"), FormeLigne.Texte(r, "DMND_NOM"), Entier(3),
                                 FormeLigne.DateDe(r, "DMND_DATE_CREATION"), liaison.StartsWith('J'), etat, liaison, Entier(8), Entier(9)), null);
    }

    /// <summary>Le dossier modifié : celui de la demande, ou le numéro de gestion saisi (qui doit être le sien si elle en porte un) ; de type B1.</summary>
    private static async Task<(DossierModifie? Dossier, string? Refus)> DossierAsync(GesteEnCours geste, DemandeRecue demande, string gestion, CancellationToken ct)
    {
        if (demande.IdDossier is null && gestion.Length == 0)
            return (null, $"La demande {demande.Numero} ne porte pas de dossier : saisissez le numéro de gestion du dossier modifié.");
        DossierModifie? dossier = null;
        await using (var r = await geste.LireAsync($"""
            SELECT TOP (1) d.Id, d.NumeroGestion, ISNULL(d.TypeRcs, ''), ISNULL(e.Denomination, '')
            FROM rcs.Dossier AS d LEFT JOIN rcs.Identite AS e ON e.Id = d.IdIdentite
            WHERE d.Genre = 'Rcs' AND {(gestion.Length > 0 ? "REPLACE(d.NumeroGestion, ' ', '') = @g" : "d.Id = @id")}
            ORDER BY d.Id
            """, ct, new SqlParameter("@g", gestion.Replace(" ", "", StringComparison.Ordinal)), new SqlParameter("@id", (object?)demande.IdDossier ?? DBNull.Value)))
            if (await r.ReadAsync(ct))
                dossier = new DossierModifie(r.GetInt32(0), FormeLigne.Texte(r, "NumeroGestion"), r.GetString(2).Trim(), r.GetString(3).Trim());
        if (dossier is null)
            return (null, gestion.Length > 0 ? DepotsRcsV2.Introuvable(gestion) : $"Le dossier {demande.IdDossier} de la demande {demande.Numero} est introuvable.");
        if (demande.IdDossier is { } porte && porte != dossier.Id)
            return (null, $"La demande {demande.Numero} porte un autre dossier : videz le numéro de gestion, ou saisissez celui de la demande.");
        if (demande.Code is EcrivainFormaliteOffice.Ry or AvisPrealable.Code) return (dossier, null);
        if (Radiation.Processus.TryGetValue(demande.Code, out var radiation))
            return radiation.Type == dossier.TypeRcs ? (dossier, null)
                : (null, $"Le dossier {FormeLigne.NumeroGestion(dossier.Gestion)} est de type « {dossier.TypeRcs} » : une {demande.Code} radie {radiation.Libelle} ({radiation.Type}).");
        var (type, libelle) = Processus[demande.Code];
        if (!type.Split(';').Contains(dossier.TypeRcs))
            return (null, $"Le dossier {FormeLigne.NumeroGestion(dossier.Gestion)} est de type « {dossier.TypeRcs} » : une {demande.Code} modifie {libelle} ({type.Replace(";", ", ", StringComparison.Ordinal)}).");
        return (dossier with { Vers = Transformations.GetValueOrDefault(demande.Code) }, null);
    }

    /// <summary>Les dirigeants actifs (non supprimés) du dossier de fonction <paramref name="fonction"/> et de patronyme, ou de dénomination pour une
    /// personne morale, <paramref name="nom"/>, sans tenir compte de la casse.</summary>
    private static async Task<List<DirigeantInscrit>> DirigeantsAsync(GesteEnCours geste, int dossier, string fonction, string nom, CancellationToken ct)
    {
        var liste = new List<DirigeantInscrit>();
        await using var r = await geste.LireAsync("""
            SELECT Id, Fonction, ISNULL(RTRIM(CASE WHEN EstPhysique = 1 THEN Patronyme ELSE Denomination END), ''), ISNULL(RTRIM(Prenoms), ''), RTRIM(NomUsage), IdAdresse, RTRIM(Prenom),
                   CASE WHEN EstPhysique = 1 THEN Civilite END, CASE WHEN EstPhysique = 0 THEN ISNULL(FormeJuridique, '') END
            FROM rcs.DirigeantNomme WHERE IdDossier = @d AND EstSupprime = 0 AND Fonction = @f AND UPPER(RTRIM(CASE WHEN EstPhysique = 1 THEN Patronyme ELSE Denomination END)) = UPPER(@n)
            ORDER BY Id
            """, ct, new SqlParameter("@d", dossier), new SqlParameter("@f", fonction), new SqlParameter("@n", nom.Trim()));
        string? Texte(int i) => r.IsDBNull(i) ? null : r.GetString(i);
        while (await r.ReadAsync(ct))
            liste.Add(new DirigeantInscrit(r.GetInt32(0), r.GetString(1), r.GetString(2), r.GetString(3), Texte(4), r.IsDBNull(5) ? null : r.GetInt32(5),
                                           Texte(6), Texte(7), Texte(8)));
        return liste;
    }

    /// <summary>La phrase BODACC d'un dirigeant inscrit qui part ou devient : une personne physique (BodaccDirigeantPP) ou morale (« SAS MIAL n'est plus gérant. »,
    /// BodaccDirigeantPM, ULT_GERBODIMR.cls:2536-2583).</summary>
    private static async Task<string> PhraseBodaccAsync(GesteEnCours geste, DirigeantInscrit d, bool part, string fonction, CancellationToken ct)
    {
        var developpe = await FonctionAsync(geste, fonction, ct) ?? fonction;
        return d.FormePm is { } forme ? BodaccV2.PhraseModificationDirigeant(await FormeSimplifieeAsync(geste, forme, ct), d.Patronyme, null, part, developpe)
                                      : BodaccV2.PhraseModificationDirigeant(d.Patronyme, d.Prenoms, d.NomUsage, part, developpe);
    }

    /// <summary>La forme juridique de la société (INSPM_FORME_JURIDIQUE_UTI) ; null si la base ne la dit pas.</summary>
    private static async Task<string?> FormeSocieteAsync(GesteEnCours geste, int dossier, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT TOP (1) RTRIM(FormeJuridique) FROM rcs.InscritMoral WHERE IdDossier = @d ORDER BY IdInscrit", ct,
            new SqlParameter("@d", dossier));
        return await r.ReadAsync(ct) && !r.IsDBNull(0) ? r.GetString(0) : null;
    }

    /// <summary>Le greffe d'un dirigeant dont la ligne se recopie : celui d'une société le suit, celui d'une personne physique non (comme RIG v2 : DRGPP_CODE_GREFFE vide sur la copie, 6968927).</summary>
    private static async Task<object?> GreffeRecopieAsync(GesteEnCours geste, DirigeantInscrit d, CancellationToken ct)
    {
        if (d.FormePm is null) return null;
        await using var r = await geste.LireAsync("SELECT CodeGreffe FROM rcs.Dirigeant WHERE Id = @i", ct, new SqlParameter("@i", d.Id));
        return await r.ReadAsync(ct) && !r.IsDBNull(0) ? r.GetString(0) : null;
    }

    /// <summary>Vrai si cette identité porte une pièce d'identité.</summary>
    private static async Task<bool> PorteUnePieceAsync(GesteEnCours geste, int identite, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT 1 FROM rcs.Identite WHERE Id = @i AND COALESCE(TypePieceIdentite, NumeroPieceIdentite) IS NOT NULL", ct, new SqlParameter("@i", identite));
        return await r.ReadAsync(ct);
    }

    /// <summary>Les dirigeants actifs du dossier, classés par fonction puis renumérotés 1, 2, 3… (rcs.FonctionDirigeant.Ordre : gérant 1, directeur général 10, associé 50) : le nouveau prend
    /// la suite de ceux de sa fonction (RIG_DEV, 2026 : 1 325 lignes « N », « C » ou « Z » sur 1 347 classées ainsi).</summary>
    private static async Task ReclasserDirigeantsAsync(GesteEnCours geste, int dossier, IReadOnlyList<(string Fonction, string Nom, string Prenoms, int Rang)> choisis, CancellationToken ct)
    {
        var lignes = new List<(int Id, string Fonction, string Nom, string Prenoms, int Rang)>();
        await using (var r = await geste.LireAsync("""
            SELECT d.Id, d.Fonction, ISNULL(RTRIM(CASE WHEN d.EstPhysique = 1 THEN d.Patronyme ELSE d.Denomination END), ''), ISNULL(RTRIM(d.Prenoms), ''), d.Ordre
            FROM rcs.DirigeantNomme AS d LEFT JOIN rcs.FonctionDirigeant AS f ON f.Code = d.Fonction
            WHERE d.IdDossier = @d AND d.EstSupprime = 0
            ORDER BY ISNULL(f.Ordre, 32000), d.Ordre, d.Id
            """, ct, new SqlParameter("@d", dossier)))
            while (await r.ReadAsync(ct)) lignes.Add((r.GetInt32(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetInt32(4)));
        foreach (var c in choisis.OrderBy(c => c.Rang))
        {
            var ou = lignes.FindLastIndex(l => l.Fonction == c.Fonction && string.Equals(l.Nom, c.Nom, StringComparison.OrdinalIgnoreCase) && (c.Prenoms.Length == 0 || string.Equals(l.Prenoms, c.Prenoms, StringComparison.OrdinalIgnoreCase)));
            if (ou < 0) continue;
            var ligne = lignes[ou];
            lignes.RemoveAt(ou);
            lignes.Insert(Math.Min(c.Rang - 1, lignes.Count), ligne);
        }
        for (var i = 0; i < lignes.Count; i++)
            if (lignes[i].Rang != i + 1) await geste.EcrireAsync("UPDATE rcs.Dirigeant SET Ordre = @r WHERE Id = @i", ct, new SqlParameter("@r", i + 1), new SqlParameter("@i", lignes[i].Id));
    }

    /// <summary>Le siège (SPM) et l'établissement principal (EPM) actifs du dossier, avec leur adresse.</summary>
    private static async Task<List<Etablissement>> EtablissementsAsync(GesteEnCours geste, int dossier, CancellationToken ct)
    {
        var liste = new List<Etablissement>();
        await using var r = await geste.LireAsync($"""
            SELECT e.Id, RTRIM(e.TypeAdresse), e.IdAdresse, ISNULL(RTRIM(a.NomVoie), ''), ISNULL(RTRIM(a.CodePostal), ''),
                   ISNULL(RTRIM(a.Localite), ''), {Import.Etablissements.ActiviteDe("e")}
            FROM rcs.Etablissement AS e LEFT JOIN rcs.Adresse AS a ON a.Id = e.IdAdresse
            WHERE e.IdDossier = @d AND e.TypeAdresse IN ('SPM', 'EPM', 'HRM', 'ESM') AND e.EstSupprime = 0
            ORDER BY e.Id
            """, ct, new SqlParameter("@d", dossier));
        while (await r.ReadAsync(ct))
            liste.Add(new Etablissement(r.GetInt32(0), r.GetString(1), r.IsDBNull(2) ? null : r.GetInt32(2), r.GetString(3), r.GetString(4), r.GetString(5),
                                        r.IsDBNull(6) ? null : r.GetInt32(6)));
        return liste;
    }

    /// <summary>Le numéro de voie de l'adresse <paramref name="id"/> (rcs.Adresse).</summary>
    private static async Task<(string Numero, bool Trouvee)> AdresseLueAsync(GesteEnCours geste, int? id, CancellationToken ct)
    {
        if (id is null) return ("", false);
        await using var r = await geste.LireAsync("SELECT ISNULL(RTRIM(NumeroVoie), '') FROM rcs.Adresse WHERE Id = @a", ct, new SqlParameter("@a", id));
        return await r.ReadAsync(ct) ? (r.GetString(0), true) : ("", false);
    }

    /// <summary>Le capital de la société du dossier : son montant, sa monnaie, s'il est variable, son minimum statutaire ; EstPm faux : le dossier n'a pas d'inscrit personne morale.</summary>
    private static async Task<(bool EstPm, decimal? Montant, string? Monnaie, bool Variable, decimal? Minimum)> CapitalAsync(GesteEnCours geste, int dossier, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT MontantCapital, MonnaieCapital, ISNULL(EstCapitalVariable, 0), CapitalMinimum FROM rcs.DossierMorale WHERE IdDossier = @d", ct, new SqlParameter("@d", dossier));
        return await r.ReadAsync(ct) ? (true, r.IsDBNull(0) ? null : r.GetDecimal(0), r.IsDBNull(1) ? null : r.GetString(1), r.GetBoolean(2), r.IsDBNull(3) ? null : r.GetDecimal(3)) : (false, null, null, false, null);
    }

    /// <summary>Le capital qu'une cessation publie (PublierCapital, ULT_GERBODIMR.cls:3046-3062) : le montant, ou le minimum statutaire d'un
    /// capital variable qui en a un ; rien sans montant.</summary>
    private static async Task<(decimal? Montant, string? Monnaie, bool Variable)> CapitalPublieAsync(GesteEnCours geste, int dossier, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT MontantCapital, MonnaieCapital, ISNULL(EstCapitalVariable, 0), CapitalMinimum FROM rcs.DossierMorale WHERE IdDossier = @d", ct,
            new SqlParameter("@d", dossier));
        if (!await r.ReadAsync(ct)) return (null, null, false);
        decimal? Lu(int i) => r.IsDBNull(i) ? null : r.GetDecimal(i);
        var variable = r.GetBoolean(2);
        var montant = variable ? Lu(3) ?? Lu(0) : Lu(0);
        return montant is null ? (null, null, false) : (montant, r.IsDBNull(1) ? null : r.GetString(1), variable);
    }

    /// <summary>Vrai si l'adresse <paramref name="idAdresse"/> est dans un autre pays de la Communauté européenne (PaysCEE, modFctBodacc.bas:
    /// 1130-1139 : ni vide ni la France, et EstCee de la table PAYS).</summary>
    private static async Task<bool> PaysCeeAsync(GesteEnCours geste, int? idAdresse, CancellationToken ct)
    {
        if (idAdresse is null) return false;
        string pays;
        await using (var r = await geste.LireAsync("SELECT ISNULL(RTRIM(Pays), '') FROM rcs.Adresse WHERE Id = @a", ct, new SqlParameter("@a", idAdresse)))
            pays = await r.ReadAsync(ct) ? r.GetString(0) : "";
        if (pays.Length == 0 || pays == "FRA" || !await DemandeClotureeV2.ColonneAsync(geste, "ref.Pays", "EstCee", ct)) return false;
        await using var p = await geste.LireAsync("SELECT CONVERT(bit, ISNULL(EstCee, 0)) FROM ref.Pays WHERE Code = @p", ct, new SqlParameter("@p", pays));
        return await p.ReadAsync(ct) && p.GetBoolean(0);
    }

    /// <summary>La date de cessation d'activité inscrite au dossier (DSSRC_DATE_CESSATION) ; null si l'activité n'a pas cessé.</summary>
    private static async Task<DateTime?> CessationAsync(GesteEnCours geste, int dossier, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT DateCessation FROM rcs.Dossier WHERE Id = @d", ct, new SqlParameter("@d", dossier));
        return await r.ReadAsync(ct) && !r.IsDBNull(0) ? r.GetDateTime(0).Date : null;
    }

    /// <summary>La date de dissolution de la société (INSPM_DATE_DISSOLUTION) ; EstPm faux : le dossier n'a pas d'inscrit personne morale.</summary>
    private static async Task<(bool EstPm, DateTime? Dissolution)> DissolutionAsync(GesteEnCours geste, int dossier, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT DateDissolution FROM rcs.DossierMorale WHERE IdDossier = @d", ct, new SqlParameter("@d", dossier));
        return await r.ReadAsync(ct) ? (true, r.IsDBNull(0) ? null : r.GetDateTime(0).Date) : (false, null);
    }

    /// <summary>La dénomination que la société déclare (INSPM_DENOMINATION_USAGE) ; EstPm faux : le dossier n'a pas d'inscrit personne morale.</summary>
    private static async Task<(bool EstPm, string Denomination)> DenominationAsync(GesteEnCours geste, int dossier, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT ISNULL(Denomination, '') FROM rcs.InscritMoral WHERE IdDossier = @d", ct, new SqlParameter("@d", dossier));
        return await r.ReadAsync(ct) ? (true, r.GetString(0)) : (false, "");
    }

    /// <summary>
    /// L'annonce que RIG v2 décide SANS l'agent, d'après l'inscrit PM du dossier (INSCRIT_PM.INSPM_BODACC_PUBLIER : 0 jamais, 1 toujours,
    /// 2 indéterminé, 3 indéterminé si associé unique, 6 selon le code évènement -- ULT_CPETIOT\modFctGenerales.bas:77-81) :
    ///   - 1 : null, la case « Sans annonce BODACC » de l'agent décide (CCSansBodacc, ULT_GERBODIMR.cls:4108-4128) ;
    ///   - 6 (associé unique dirigeant, dispensé de publication : NormeCfeV2016-02\XSD\PersonneMorale.cs:494-495) : la case est posée par
    ///     ULT_RCS_ADMIN_NET\ULT\ULTG\ULT_GESTBTNBOD.cs:41-78 -- décochée (#SANS_BODACC 0, annonce) si un évènement saisi a
    ///     CODE_EVENEMENT_RCS.R_CODEEVENEM_BODACC_ASSOCIE_UNIQUE = 1, cochée (1, pas d'annonce) sinon ; celle de l'agent ne compte pas ;
    ///   - toute autre valeur (0, 2, 3) : pas d'annonce (BodaccPublier, ULT_GERBODIMR.cls:244-251 et :355-360 ; IsPubliable :4131-4138 : seuls
    ///     1 et 6 sont publiables ; la valeur initiale aussi, la même ici puisque la V3 ne modifie pas BODACC_PUBLIER).
    /// Sans inscrit PM, sans la colonne ou à NULL (RIG_DEV n'en a pas : NOT NULL, défaut 2, INSCRIT_PM.sql:43), la case de l'agent décide. Sans
    /// la colonne R_CODEEVENEM_BODACC_ASSOCIE_UNIQUE, aucun évènement n'est publié pour un associé unique (son défaut 0, CODE_EVENEMENT_RCS.sql:106).
    /// MESURÉ dans RIG_DEV (MB1 validées depuis 2025, chef687-rigdev\lot44-bodacc6.txt, 11/12/2026) : aucun des 7 codes de la V3 n'est publié
    /// pour un associé unique (R0 : 21 autres codes le sont) ; à BODACC_PUBLIER 6, 964 demandes sur 980 sont sans annonce (R1, hors DOMID
    /// jamais publiée : CESM 78/78, CESM+DISS+DSTE 565/565, DISS+DSTE 70/70, DISS 1/1, TSSEP 132/137, CAPI 57/59, DSTE 54/62, DENO 7/8) ; les
    /// 16 autres ont une annonce que la règle n'explique pas (R4 : D2528200885, D2521001362, D2523901016, D2507601065…) ; hors 6, les 30 sans
    /// annonce sont à 1 (R2 : la case de l'agent -- CAPI 9, CESM+DISS+DSTE 2, DSTE 14, TSSEP 5).
    /// fix-ok: cause mesurée -- la V3 décidait l'annonce par la seule case de l'agent (« publie par défaut ») et ne lisait ni BODACC_PUBLIER
    /// ni R_CODEEVENEM_BODACC_ASSOCIE_UNIQUE (git grep vide le 11/12/2026) : les 565 CESM+DISS+DSTE dispensées auraient eu une annonce et la taxe 833.
    /// </summary>
    private static async Task<(bool? Publier, string? Motif)> PublicationAsync(GesteEnCours geste, int dossier, IReadOnlyList<string> codes, CancellationToken ct)
    {
        string? valeur;
        await using (var r = await geste.LireAsync("""
            SELECT TOP (1) CONVERT(varchar(3), PublicationBodacc) FROM rcs.InscritMoral WHERE IdDossier = @d ORDER BY IdInscrit
            """, ct, new SqlParameter("@d", dossier)))
            valeur = await r.ReadAsync(ct) && !r.IsDBNull(0) ? r.GetString(0) : null;
        const string Dispensee = "société dispensée de publication (associé unique dirigeant, BODACC_PUBLIER 6)";
        switch (valeur)
        {
            case null or "" or "1":
            // Un GAEC transformé paraît toujours, sauf dispensé (3 GAEAR sur 3 à 0 depuis 2024 ; 6606098).
            case "0" when codes.Contains("GAEAR"):
                return (null, null);
            case "6":
                var publies = new List<string>();
                if (codes.Count > 0 && await DemandeClotureeV2.ColonneAsync(geste, "rcs.TypeEvenementRegistre", "EstBodaccAssocieUnique", ct))
                {
                    var parametres = codes.Select((c, i) => new SqlParameter($"@c{i}", c)).ToArray();
                    await using var r = await geste.LireAsync($"""
                        SELECT RTRIM(Code) FROM rcs.TypeEvenementRegistre
                        WHERE EstBodaccAssocieUnique = 1 AND Code IN ({string.Join(", ", parametres.Select(p => p.ParameterName))})
                        """, ct, parametres);
                    while (await r.ReadAsync(ct)) publies.Add(r.GetString(0));
                }
                // Dans l'ordre de saisie (celui de l'inscription), comme le parcourt ULT_GESTBTNBOD.
                publies = [.. codes.Where(publies.Contains)];
                return publies.Count > 0
                    ? (true, $"{Dispensee}, mais {string.Join(", ", publies)} {(publies.Count > 1 ? "sont publiés" : "est publié")} pour un associé unique : " +
                             $"la case « {SansBodacc} » ne compte pas")
                    : (false, $"{Dispensee} et aucun évènement saisi ({string.Join(", ", codes)}) publié pour un associé unique");
            default:
                return (false, $"société {valeur switch
                {
                    "0" => "jamais publiée au BODACC",
                    "2" => "à la publication indéterminée",
                    "3" => "à la publication indéterminée si associé unique",
                    _ => "qui n'est pas publiable",
                }} (BODACC_PUBLIER {valeur})");
        }
    }

    /// <summary>Vrai si le journal d'annonces légales <paramref name="code"/> existe dans RIG v2 (JOURNAL_ANNONCES, R_JOURNALANN_VALEUR).</summary>
    private static async Task<bool> JournalAsync(GesteEnCours geste, string code, CancellationToken ct)
    {
        if (!await DemandeClotureeV2.TableAsync(geste, "edi.JournalAnnonces", ct)) return false;
        await using var r = await geste.LireAsync("SELECT 1 FROM edi.JournalAnnonces WHERE Code = @c", ct, new SqlParameter("@c", code));
        return await r.ReadAsync(ct);
    }

    /// <summary>Vrai si l'adresse <paramref name="idAdresse"/> (rcs.Adresse) est déjà <paramref name="a"/> : numéro, voie, code postal, commune.</summary>
    private static async Task<bool> MemeAdresseAsync(GesteEnCours geste, int? idAdresse, AdresseSaisie a, CancellationToken ct)
    {
        if (idAdresse is null) return false;
        await using var r = await geste.LireAsync("""
            SELECT ISNULL(RTRIM(NumeroVoie), ''), ISNULL(RTRIM(NomVoie), ''), ISNULL(RTRIM(CodePostal), ''), ISNULL(RTRIM(Localite), ''), ISNULL(NULLIF(RTRIM(Pays), ''), 'FRA'),
                   ISNULL(RTRIM(ComplementNumero), '') FROM rcs.Adresse WHERE Id = @a
            """, ct, new SqlParameter("@a", idAdresse));
        if (!await r.ReadAsync(ct)) return false;
        if (!Egal(r.GetString(4), a.Pays)) return false;
        static bool Egal(string x, string y) => string.Equals(x.Trim(), y.Trim(), StringComparison.OrdinalIgnoreCase);
        return Egal($"{r.GetString(0)} {r.GetString(5)}", a.Numero) && Egal(r.GetString(1), a.Voie) && Egal(r.GetString(2), a.CodePostal) && Egal(r.GetString(3), a.Commune);
    }

    /// <summary>L'occupation du nouveau siège ; null si rien n'est saisi. Un domiciliataire vaut contrat de domiciliation.</summary>
    private static Domiciliation? LireDomiciliation(Func<string, string> lire, DateTime jour, Action<string, string> rouge)
    {
        if (ChampsDomiciliation.All(c => lire(c).Length == 0)) return null;
        var (statut, nom, siren) = ((string?)null, lire(ChampDomiciliataire), lire(ChampSirenDomiciliataire).Replace(" ", "", StringComparison.Ordinal));
        if (lire(ChampStatutLocal) is { Length: > 0 } saisi && (statut = StatutsLocal.FirstOrDefault(s => string.Equals(s.Libelle, saisi, StringComparison.OrdinalIgnoreCase) || string.Equals(s.Code, saisi, StringComparison.OrdinalIgnoreCase)).Code) is null)
            rouge(ChampStatutLocal, $"« {saisi} » n'est pas une occupation du local : {string.Join(", ", StatutsLocal.Select(s => $"« {s.Libelle} »"))}.");
        var domicilie = nom.Length > 0 || siren.Length > 0 || lire(ChampDateDomiciliation).Length > 0 || lire(ChampGreffeDomiciliataire).Length > 0;
        if (domicilie && statut is not (null or "D")) rouge(ChampStatutLocal, "Un domiciliataire suppose un contrat de domiciliation : choisissez-le, ou videz le domiciliataire.");
        if ((domicilie || statut == "D") && nom.Length == 0) rouge(ChampDomiciliataire, "Un contrat de domiciliation nomme son domiciliataire.");
        if ((domicilie || statut == "D") && siren.Length == 0) rouge(ChampSirenDomiciliataire, "Le SIREN du domiciliataire est obligatoire.");
        else if (siren.Length > 0 && EcrivainImmatriculation.ControleSiren(siren) is { } faux) rouge(ChampSirenDomiciliataire, faux);
        DateTime? date = null;
        if (lire(ChampDateDomiciliation) is { Length: > 0 } texte && ((date = ListeSaisie.Date(texte)) is null || date > jour)) rouge(ChampDateDomiciliation, $"« {texte} » n'est pas une date antérieure ou égale à la date du jour.");
        return new Domiciliation(domicilie ? "D" : statut, NulSiVide(nom), NulSiVide(siren), date, NulSiVide(lire(ChampGreffeDomiciliataire)));
    }

    private static void Domicilier(Dictionary<string, object?> siege, Domiciliation? d)
    {
        if (d is null) return;
        (siege["StatutLocal"], siege["Domiciliataire"], siege["SirenDomiciliataire"], siege["DateDomiciliation"], siege["GreffeDomiciliataire"]) = (d.Statut, d.Nom, d.Siren, d.Date, d.Greffe);
    }

    /// <summary>La mention diffusable au Kbis et à l'historique selon son code (ULT_R0MOBDIFFU.cls:43-52, CODE_MENTION) ; sans la table ou le
    /// code : au Kbis non, à l'historique oui (les mentions DSTE et CAPI relevées).</summary>
    private static async Task<(bool Kbis, bool Historique)> MentionDiffusableAsync(GesteEnCours geste, string code, CancellationToken ct)
    {
        if (!await DemandeClotureeV2.ColonneAsync(geste, "rcs.TypeMention", "EstDiffusableKbis", ct)
            || !await DemandeClotureeV2.ColonneAsync(geste, "rcs.TypeMention", "EstDiffusableHistorique", ct)) return (false, true);
        await using var r = await geste.LireAsync("""
            SELECT CONVERT(bit, ISNULL(EstDiffusableKbis, 0)), CONVERT(bit, ISNULL(EstDiffusableHistorique, 1))
            FROM rcs.TypeMention WHERE Code = @c
            """, ct, new SqlParameter("@c", code));
        return await r.ReadAsync(ct) ? (r.GetBoolean(0), r.GetBoolean(1)) : (false, true);
    }

    /// <summary>Le libellé développé d'un code d'évènement RCS (R_CODEEVENEM_DEVELOPPE_EDIT, le texte de l'évènement) et son objet du dépôt
    /// (R_CODEEVENEM_OBJET_DEPOT) ; null s'il n'existe pas. Une base sans libellé développé prend le libellé d'écran.</summary>
    private static async Task<(string? Developpe, bool ObjetDepot)> CodeEvenementAsync(GesteEnCours geste, string code, CancellationToken ct)
    {
        if (!await DemandeClotureeV2.TableAsync(geste, "rcs.TypeEvenementRegistre", ct)) return (null, false);
        var colonnes = await EditionsV2.ColonnesAsync(geste, "rcs.TypeEvenementRegistre", ct);
        string C(string nom) => colonnes.Contains(nom) ? $"NULLIF(RTRIM({nom}), '')" : "NULL";
        await using var r = await geste.LireAsync($"""
            SELECT COALESCE({C("LibelleDeveloppe")}, {C("Libelle")}, Code),
                   {(colonnes.Contains("EstObjetDepot") ? "CONVERT(bit, ISNULL(EstObjetDepot, 1))" : "CONVERT(bit, 1)")}
            FROM rcs.TypeEvenementRegistre WHERE Code = @c
            """, ct, new SqlParameter("@c", code));
        return await r.ReadAsync(ct) ? (r.GetString(0).Trim(), r.GetBoolean(1)) : (null, false);
    }

    /// <summary>Le libellé développé d'une pièce (R_ABREGEPIEC_DEVELOPPE_EDIT, la description de l'acte déposé, gardé tel quel comme RIG v2), sinon
    /// son libellé d'écran, sinon son abrégé ; null si la pièce n'existe pas (ABREGE_PIECE).</summary>
    internal static async Task<string?> PieceAsync(GesteEnCours geste, string piece, CancellationToken ct) => (await TypePieceAsync(geste, piece, ct))?.Libelle;

    /// <summary>Une pièce du greffe : son libellé développé, sa forme (ORI original, EXP expédition, ECC extrait) et sa nature, celle de l'acte publié (STC5 : EXP,
    /// STC). RIG v2 les pose tous trois sur l'acte à partir de son abrégé (R_ABREGEPIEC_FORME_PIECE, _NATURE_ACTE) : l'agent ne les saisit pas.</summary>
    internal sealed record TypePiece(string Libelle, string? Forme, string? Nature);

    internal static async Task<TypePiece?> TypePieceAsync(GesteEnCours geste, string piece, CancellationToken ct)
    {
        if (!await DemandeClotureeV2.TableAsync(geste, "rcs.TypeActe", ct)) return null;
        var colonnes = await EditionsV2.ColonnesAsync(geste, "rcs.TypeActe", ct);
        string C(string nom) => colonnes.Contains(nom) ? $"NULLIF({nom}, '')" : "NULL";
        await using var r = await geste.LireAsync($"""
            SELECT COALESCE({C("LibelleDeveloppe")}, {C("Libelle")}, Code), {C("FormePiece")}, {C("NatureActe")}
            FROM rcs.TypeActe WHERE Code = @p
            """, ct, new SqlParameter("@p", piece));
        return await r.ReadAsync(ct) ? new TypePiece(r.GetString(0), r.IsDBNull(1) ? null : r.GetString(1), r.IsDBNull(2) ? null : r.GetString(2)) : null;
    }

    /// <summary>Une ligne de <paramref name="table"/> recopiée (toutes ses colonnes sauf son identifiant et celui de RIG v2, qu'une ligne neuve n'a pas), <paramref name="remplace"/> remplaçant
    /// les valeurs nommées : l'établissement transféré et son activité, comme RIG v2 les recrée à la nouvelle adresse. Rend l'id de la copie.</summary>
    private static async Task<int> CopierAsync(GesteEnCours geste, string table, string colonneId, int id, IReadOnlyDictionary<string, object?> remplace,
        CancellationToken ct)
    {
        var valeurs = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        await using (var r = await geste.LireAsync($"SELECT * FROM {table} WHERE {colonneId} = @id", ct, new SqlParameter("@id", id)))
            if (await r.ReadAsync(ct))
                for (var i = 0; i < r.FieldCount; i++)
                    if (!string.Equals(r.GetName(i), colonneId, StringComparison.OrdinalIgnoreCase) && !r.GetName(i).EndsWith("V2", StringComparison.Ordinal)) valeurs[r.GetName(i)] = r.IsDBNull(i) ? null : r.GetValue(i);
        // Une colonne que la table n'a pas, à vider : rien à faire.
        foreach (var (cle, valeur) in remplace) if (valeur is not null || valeurs.ContainsKey(cle)) valeurs[cle] = valeur;
        return await geste.InsererAsync(table, colonneId, valeurs, ct);
    }

    /// <summary>Vrai si l'évènement attendu <paramref name="evenement"/> a déjà été réclamé (un détail N).</summary>
    private static async Task<bool> ReclameeAsync(GesteEnCours geste, int evenement, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT TOP (1) 1 FROM rcs.ReclamationSuite WHERE IdReclamation = @e AND EtatDemande = 'N'", ct,
            new SqlParameter("@e", evenement));
        return await r.ReadAsync(ct);
    }

    /// <summary>Les frais de la réclamation facturée (le titre RCREJ et sa composition, jusqu'au titre suivant) : sur l'évènement attendu et son
    /// dernier détail réclamé (EcrivainImmatriculation.FraisReclamationAsync, même règle).</summary>
    private static async Task FraisReclamationAsync(GesteEnCours geste, int evenement, IReadOnlyList<FacturationV2.ArticleEcrit> articles, CancellationToken ct)
    {
        decimal frais = 0;
        var dans = false;
        foreach (var a in articles)
        {
            if (a.Code.EndsWith("-RCREJ", StringComparison.Ordinal)) dans = true;
            else if (a.Code.EndsWith("-RCRET", StringComparison.Ordinal) || a.Code.EndsWith("-RCMPM", StringComparison.Ordinal)) dans = false;
            if (dans) frais += a.Ttc;
        }
        if (frais == 0) return;
        await geste.EcrireAsync("UPDATE rcs.Reclamation SET FraisReclamation = @f WHERE Id = @e", ct,
            new SqlParameter("@f", frais), new SqlParameter("@e", evenement));
        await geste.EcrireAsync("""
            UPDATE rcs.ReclamationSuite SET FraisReclamation = @f
            WHERE Id = (SELECT MAX(Id) FROM rcs.ReclamationSuite WHERE IdReclamation = @e AND EtatDemande = 'N')
            """, ct, new SqlParameter("@f", frais), new SqlParameter("@e", evenement));
    }

    /// <summary>L'affaire de la demande ; créée et liée si elle n'en a pas (Demande.cs:493).</summary>
    private static async Task<int> AffaireAsync(GesteEnCours geste, DemandeRecue demande, CancellationToken ct)
    {
        if (demande.IdAffaire is { } existante) return existante;
        var idAffaire = await geste.InsererAsync("rcs.Affaire", "Id", new Dictionary<string, object?> { ["CreeLe"] = geste.Maintenant }, ct);
        await geste.EcrireAsync("UPDATE rcs.Demande SET IdAffaire = @a WHERE Id = @id", ct,
            new SqlParameter("@a", idAffaire), new SqlParameter("@id", demande.Id));
        return idAffaire;
    }

    /// <summary>Le numéro d'arrivée (RA1) de l'action du registre <paramref name="idAction"/> ; null si elle n'existe pas.</summary>
    private static async Task<string?> NumeroArriveeAsync(GesteEnCours geste, int idAction, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT NumeroArrivee FROM rcs.Action WHERE Id = @a", ct, new SqlParameter("@a", idAction));
        return await r.ReadAsync(ct) ? FormeLigne.Texte(r, "NumeroArrivee") : null;
    }
}
