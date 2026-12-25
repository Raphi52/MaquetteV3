using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;
using static RigV3.Serveur.Socle.EcransGeneres.LecteurProceduresCollectives;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Procédure collective » (PROC_MPC) : ENREGISTRER, dans sa fiche, la modification d'une PC ou d'une prevention que RIG v2 fait
/// (modes MPC et MODPR). Mode d'emploi : EcrivainEcran.cs ; la fiche : LecteurProceduresCollectives.cs. Plan « RIG v3 100 %
/// fonctionnel », lot 3, 26/11/2026 ; la modification FACTUREE ou TARIFEE d'une PC (sa demande, sa facture ou sa tarification au
/// compte de la PC, son edition Facture) : lot 30 du plan-0b5d53ce, 07/12/2026.
///
/// SOURCE (ancien RIG) : PROC_MPC (modes MPC et MODPR). La PC se modifie dans OPE_PROCEDURE_COLLECTIVE
/// (Rig_Etape_Instance\PROCEDURE_COLLECTIVE\Saisie\ETP_PROCEDURE_COLLECTIVE), sauvee par ProcedureCollective.Sauve ; la
/// prevention dans OPE_PREVENTION (Rig_Etape_Instance\PREVENTION\Saisie), sauvee par Prevention.Sauve.
///
/// CE QUI SE MODIFIE ICI, ET POURQUOI CELA SEUL :
///   - PC : la date de cessation des paiements (ultDateCessationPaiement, OPE_PROCEDURE_COLLECTIVE.cs:202) ; LA DATE D'OUVERTURE ET LE FORFAIT
///     (lot 30, 07/12/2026) : la date d'ouverture relance le calcul du forfait (abonnement OPE_PROCEDURE_COLLECTIVE.cs:141-165, MAJForfait :693-733),
///     qui peut decocher « PC facturee au forfait », la recocher d'office, ou avertir (CalculerForfait) ; la case se lit et s'ecrit ici ;
///   - PC : LES AUTRES CHAMPS DE L'ÉTAPE (lot 30, 08/12/2026 ; ChampsPcV2.cs) : les dates de sauvegarde et de rétablissement professionnel (qui relancent
///     le forfait comme l'ouverture, ForRefreshForfait :150-158) et de traitement de sortie de crise ; à tout changement de ces quatre dates, la fonction
///     des juges (MAJJuges_JCouJCT :681-691 : JC -> JCT pour une PC sauvegardée, ouverte, en solution ou en sortie de crise, JCT -> JC en rétablissement) ;
///     le nom de l'affaire, les régimes d'ouverture et courant, la catégorie juridique, le registre des métiers, la juridiction extérieure, TCS,
///     la procédure d'insolvabilité et sa modalité, le type de patrimoine EI, TAE, sa catégorie et ses observations, avec les contrôles de RIG v2
///     (listes de référence, champs obligatoires, champs visibles ou non) ;
///   - prevention : la date d'ouverture (ultDateOuverture, OPE_PREVENTION.cs:86) ; la date de cessation n'est pas un champ
///     d'OPE_PREVENTION (seulement d'OPE_PREVENTION_READONLY.cs:122) ;
///   - PC FACTUREE OU TARIFEE (hors forfait, reglage MPC_TYPE_FACTURATION_CLIENT_EN_COMPTE ou _DIVERS « F » ou « T ») : l'etape
///     Facturation de RIG v2 (ETP_FACTU_GESTCOM, PROC_MPC.cs:382-386, :474-503) : ses articles, son client (le compte de la PC),
///     et sa facture (mode « Facturer », reglage « F ») ou sa tarification sans facture (mode « Tarifer », reglage « T »).
///     Le mode est celui du reglage (OPE_FACTU_GESTCOM.cs:887-897), que l'agent peut changer dans « Mode de facturation ».
///
/// CONTROLES DE RIG v2, dans l'ordre, avant toute ecriture (un refus n'ecrit rien ; le champ fautif passe en rouge, IssueGeste.Champ) :
///   1. la PC ou la prevention existe (sinon « Procédure collective introuvable ») ;
///   2. elle n'est pas tenue par une autre demande : RIG v2 pose le verrou a la selection et n'entre pas en saisie sinon
///      (PROC_MPC.cs:141-151) ; le message est celui de RIG v2 (VerrouDemandeV2) ;
///   3. les saisies : la date, et l'etape Facturation pour une PC FACTUREE ou TARIFEE seulement. Une saisie que l'ecrivain ne lit pas
///      refuse le geste, son champ en rouge ; une facturation saisie sur une PC qui n'est pas facturee (au forfait, reglage « N »,
///      prevention : PROC_MPC.cs:482-503) refuse le geste au champ « Facturation » (ProcedureLue.PourquoiPasFacturee) ; un mode
///      autre que « Facturer » ou « Tarifer » refuse le geste au champ « Mode de facturation » ;
///   4. seul le champ ci-dessus se modifie sans facture recalculee (ProcedureLue.ChampModifiable), date lisible ou vide (le champ
///      n'est pas obligatoire) ;
///   5. DoVerifier de l'operation (erreurs bloquantes ; les avertissements de RIG v2 ne bloquent pas,
///      FrmRapportVerification.cs:117) : PC sans adresse -> « L'adresse de la PC n'est pas renseignée. Veuillez saisir au moins
///      un établissement avec une adresse. », sinon PC sans entreprise reconnue -> « L'entreprise de la PC n'a pas été reconnue. Veuillez
///      vérifier la saisie de l'entreprise ou veuillez contacter AMITEL. » (OPE_PROCEDURE_COLLECTIVE.cs:867-872) ;
///      prevention sans adresse, ou sans dossier RCS ni non-inscrit -> « L'adresse de la prévention n'est pas renseignée. Veuillez
///      saisir au moins un établissement avec une adresse. » (OPE_PREVENTION.cs:410-417) ;
///   6. une modification facturee ou tarifee sans article : « Aucun article facturé » (OPE_FACTURE_ARTICLES.cs:110), au champ
///      « Articles » ; sa facture ou sa tarification est preparee AVANT toute ecriture (FacturationV2.PreparerAsync, comme
///      DepotsPcV2.PreparerFactureAsync) : le client propose est le compte de la PC (PROC_MPC.cs:474-478), la date de reference
///      celle de la PC (DateReferenceFacturation) ; les parametres de son edition Facture (LOT2_FACTURE) sont lus avant toute ecriture.
///
/// CE QUI S'ECRIT :
///   - PC : la date ; et comme DoPreparerSauvegarde (OPE_PROCEDURE_COLLECTIVE.cs:1063-1070) puis
///     ProcedureCollective.Sauve (ProcedureCollective.cs:2959-2981) : registre des metiers vide si la PC n'y est pas inscrite,
///     juridiction exterieure vide si la PC n'est pas exterieure, etat PC recalcule (recupEtatPC, :3189-3229), type PC
///     recalcule (recupTypePC, :3236-3266), acte de saisine copie de la premiere instance de PC (type 08) s'il est vide
///     (MAJActeSaisine, :2915-2920), compteur de mises a jour + 1, date de mise a jour, etat info ramene a 1 ou 2 ;
///   - PC FACTUREE (mode « Facturer ») : la demande de code MPC validee sur la PC (DMND_CODE_PROSS « MPC », DOSSIER_DEMANDE sur le
///     sequenceur 2P, CreationV2.CreerDemandeAsync et RattacherAsync, comme DepotsPcV2.EcrireAsync), puis sa facture au compte de la PC
///     (FacturationV2.EcrireAsync : articles, facture, son tiers payeur -- celui saisi « Tiers-payeur de la facture », OPE_FACTURE_INFOS.cs:53-70,
///     ou celui de la PC par EcritureFactures.TiersPayeurPcAsync si rien n'est saisi --, encaissement, reçu s'il est demandé), puis son edition Facture (EditionsRcsV2.EcrireAsync : LOT2_FACTURE, generee maintenant, au client facture, source PROC_COLL et PRCLL_NUMERO_SOURCE ;
///     OPE_FACTU_GESTCOM.cs:1441 et :1555-1575), imprimee d'office, ou selon GRPAR_EDIT_FACT_COMPTE_PC au compte d'un client en compte (:1537-1548,
///     ImpressionFactureAsync) ; le tableau des editions de la demande (EditionsV2.DuGesteAsync) ;
///   - PC TARIFEE (mode « Tarifer ») : la demande MPC validee, puis les articles tarifés sans numéro de facture
///     (FacturationV2.TarifierAsync, comme RIG v2 : Facture.isTarife, OPE_FACTURE_MODE.cs). Aucune facture, aucune édition
///     Facture : RIG v2 n'en génère qu'en mode Facturer (OPE_FACTU_GESTCOM.cs:1441) ;
///   - TOUTE MODIFICATION A SA DEMANDE, meme sans facture ni edition, comme RIG v2 (la demande nait a la selection : PROC_MPC.cs:133-151), avec son arrivee, sa categorie, sa date de
///     validation et sa ligne du rapport (CreationV2.CreerDemandeAvecArriveeAsync ; Demande.cs:476-517). Lot 38 du plan-9ec7f16d, 25/12/2026 : remplace la decision du 07/12 (« pas de demande sans
///     facture ») ; RIG_DEV depuis 2025 : 746 demandes MPC d'une procedure n'ont ni facture ni edition ;
///   - LES LIENS de la demande aux evenement, depot et publicite de ses editions (2V, 2D, 2U : DepotsInstanceV2.LierAuxSourcesAsync) ;
///   - L'EVENEMENT AJOUTE PORTE L'AUTEUR ET LE TEXTE DE L'AGENT (ULTAuteur, ULTTBTexteEvePro : OPE_EVENEMENT.cs:245-250), sa PIECE NUMERISEE (:109-133), sa PUBLICITE JAL (DepotsPcV2.PubliciteJalAsync,
///     comme PROC_DEP ; enregistree, jamais envoyee par ce geste) et son certificat aux destinataires choisis (meme lot) ;
///   - L'INSTANCE LIEE choisie AVEC d'autres saisies est l'instance de travail : la demande porte son nom, son role et son lien 2J, comme MPC ouvert sur une instance (RIG_DEV : 369 demandes
///     depuis 2025 saisissent ainsi un evenement de la procedure) ;
///   - prevention (v2.PREVENTION) : la date ; et comme Prevention.Sauve (Prevention.cs:2393-2402) : acte de procedure copie de
///     la premiere instance s'il est vide, compteur + 1, date de mise a jour ;
///   - LES MOTS DIRECTEURS de la PC ou de la prevention, que RIG v2 regenere a la validation de l'etape (OPE_PROCEDURE_COLLECTIVE.cs:1240-1246,
///     ProcedureCollective.GenererMotDirecteur :5626-5768 ; OPE_PREVENTION.cs:523-529, Prevention.GenererMotDirecteur :2536-2694) :
///     MotsDirecteursPcV2.cs (la chaine completee, les dates reecrites -- une date vide s'ecrit NULL, comme sur RIG_DEV --, les dates
///     d'audience supprimees ; un enregistrement absent est cree). Lot 8 du plan-0b5d53ce, 04/12/2026.
///   - L'EVENEMENT SURVENU (EVENEMENT_PROCEDURE, son code et sa date, EcrireSurvenuAsync : son texte, l'evenement a venir que son code porte,
///     la renumerotation), son ANNONCE BODACC (BODACC, BDCCR_ID_EVNPR = l'evenement : EcrireAnnonceEvenementAsync), et ses EVENEMENTS A VENIR
///     (EcrireAVenirAsync), lot 30 du plan-0b5d53ce, 07/12/2026 ; sans demande, sans facture (un evenement n'a pas d'article ici) ;
///   - les NOTES (NOTE_PROCEDURE, NTPRC_ID_PRCLL ou NTPRC_ID_PREVE) : ajoutee au numero suivant, non diffusable ; modifiee ou supprimee par son n°
///     (PreparerNote, RenumeroterNotesAsync), lot 30 (NoteProcedure.Sauve, OPE_NOTE.cs) ;
///   - LES CHIFFRES ECONOMIQUES (ETP_CHIFFRES_PC, lot 30, 07/12/2026) : les 20 chiffres de l'etape (libelles et types : OPE_CHIFFRES_PC.Designer.cs:114-298),
///     saisis dans la section « Chiffres économiques » de la fiche, ecrits dans v2.CHIFFRES_PC (CHFPC_ID_PRCLL, ou CHFPC_ID_PREVE pour une prevention) :
///     seules les colonnes qui changent s'ecrivent ; une ligne se CREE a la premiere saisie (la devise EUR, les cases non saisies a faux), comme RIG v2
///     (ProcedureCollective.cs:3156 : chiffres enregistres seulement s'ils sont modifies). Un montant « 1250 » ou « 1250,5 » ; un entier « 12 » ;
///     une case « oui » ou vide. Un refus (entier ou montant illisible, hors limites) passe en rouge au champ et n'ecrit rien ;
///   - LES ÉLÉMENTS D'ACTIF (ELEMENT_ACTIF, lot 30, 07/12/2026) : un ajout (n° vide, date), la date limite d'un élément (son n°), sa suppression
///     (les suivants se renumérotent 1..n) : ElementsActifsPcV2.cs (ETP_ELEMENTS_ACTIFS, OPE_ELEMENTS_ACTIFS.cs) ;
///   - LES ORGANES (GERER_PC, ETRE_JUGE_COMM, lot 30, 07/12/2026) : un ajout « FONCTION ABRÉGÉ [MISSION] » et une fin de mission « FONCTION ABRÉGÉ »,
///     par la grille de RIG v2 (DepotsPcV2.OrganesAsync, EcrireOrganesAsync) : OrganesEtapePcV2.cs (PROC_MPC.cs:322-386 ; ETP_ORGANES_PC) ;
///   - LA DEVISE (CHFPC_MONNAIE, les chiffres, lot 30, 07/12/2026) : trois lettres au plus, sans contrôle de liste (RIG v2 ne le fait pas) ;
///   - LES ORGANES MODIFIÉS OU SUPPRIMÉS (lot 30, 07/12/2026) : la personne (son abrégé actif) et la mission d'un administrateur d'un organe déjà saisi, et sa
///     suppression (un mandataire renuméroté 1..n dans sa fonction, un juge non : OPE_MANDATAIRE_PC.cs:370-381, OPE_JUGE.cs:596-606) : OrganesEtapePcV2.cs ;
///   - LES DATES D'UN ORGANE DÉJÀ SAISI ET SA RÉOUVERTURE (lot 30, 07/12/2026) : la date de début (libre), la date de fin (une mission terminée seulement)
///     et la réouverture d'une mission terminée (fin de mission décochée ; sa date de fin reste liée, comme RIG v2 : OPE_JUGE.cs:308-317, :512-514 ;
///     OPE_MANDATAIRE_PC.cs:212-215) : OrganesEtapePcV2.cs ;
///   - L'INTERVENANT DE LA PC, depuis le répertoire (lot 30, 07/12/2026) : l'ajout (abrégé du répertoire, fonction de FONCTION_PC, rang « nombre + 1 »),
///     la fonction modifiée, la suppression avec renumérotation 1..n (OPE_INTERVENANT_PC.cs:569-606, :658 ; ProcedureCollective.cs:918, :3059-3062) :
///     IntervenantsPcV2.cs ;
///   - LES INFORMATIONS DE DIFFUSION DE LA PC (lot 30, 07/12/2026) : non diffusable, informations complémentaires (Minitel), nom du débiteur principal
///     (PRCLL_NON_DIFFUSABLE, PRCLL_DIFFUSION_MINITEL, PRCLL_NOM_DEBITEUR_PRINCIPAL ; OPE_PROCEDURE_COLLECTIVE.cs:179-205) : DiffusionPcV2.cs ;
///   - LA SUITE DE LA PC ET L'HISTORIQUE D'ÉTAT (lot 30, 08/12/2026 ; SuitePcV2.cs) : code et date de solution et de clôture, et leur « origine » (colonnes _2 ;
///     OPE_HISTO_PC.cs), qui relancent le forfait, l'état, le type et la fonction des juges ; un état ajouté ou supprimé à la main (OPE_ETAT_HISTO_PC.cs:85-124) ;
///     et, à CHAQUE sauvegarde d'une PC non extérieure, la consolidation de PC_ETAT_HISTO que fait ProcedureCollective.Sauve (MajListPcEtatHisto,
///     ProcedureCollective.cs:3038-3053, :4075-4530) ;
///   - LES ÉTABLISSEMENTS (lot 30, 08/12/2026 ; lot 48, 10/12/2026 : toute l'étape ETP_ETABLISSEMENT_PC, PC ou prévention) : les seules colonnes saisies de
///     ETABLISSEMENT_PC (UPDATE, comme EtablissementPC.Sauve, EtablissementPC.cs:248-257), l'AJOUT au rang suivant, l'effacement d'une valeur, les listes
///     de référence, l'adresse prise dans l'annuaire (rcs.Adresse) et recopiée à la PC ou à la prévention par l'établissement d'ordre 1 (UpdateAdressePC),
///     écrits AVANT la PC (son recomptage) ; les avertissements BODACC de l'activité au message (EtablissementsPcV2.cs) ;
///   - LA LISTE « AUTRE CHIFFRE » (lot 48, 10/12/2026 ; OPE_AUTRE_CHIFFRE, v2.AUTRE_CHIFFRE) : ajout, modification, suppression renumérotée (AutresChiffresPcV2.cs) ;
///   - LES SUITES EDI DE LA SUPPRESSION D'UN ÉVÈNEMENT (lot 48, 10/12/2026 ; SuitesSuppressionPcV2.cs) : EDI_MOF.EDIMOF_EP_SUPPRIME, l'édition PRCS_SUPM
///     d'une mention déjà générée, l'annulation EDI_BDF « A » (débiteurs autres compris), les notifications de suppression aux greffes extérieurs
///     (OPE_PROCEDURE_COLLECTIVE.cs:1013-1052, :1121-1172 ; ProcedureCollective.cs:6199-6240 ; OPE_PREVENTION.cs:530-568), écrites avant la suppression ;
///   - LES DIRIGEANTS (lot 48, 10/12/2026 ; ETP_DIRIGEANTS_PC, PROC_MPC.cs:329-330, PC ou prévention ; DirigeantsPcV2.cs) : le dirigeant coché réécrit en place
///     (DirigeantPC.Sauve) ou supprimé, des dirigeants ajoutés, renumérotés 1..n (ProcedureCollective.cs:3077-3086), par les contrôles du dépôt (DepotsPcV2) ;
///   - LA NOTIFICATION REÇUE D'UN AUTRE GREFFE (lot 48, 10/12/2026 ; ETP_NOTIF_JUD_INFO, PC seulement) : acceptée, la modification s'écrit et la notification
///     DEMAT_NOTIF passe « traitée par le greffe » sur la demande MPC ; refusée (motif exigé), la demande MPC est refusée et la PC ne change pas
///     (PROC_MPC.cs:517-522, :905-913 ; OPE_NOTIF_JUD_INFO.cs:150-165). Le contrôle d'après validation de RIG v2 (VerifEtapeEvementEdiMof, une alerte
///     qui ne bloque pas) et le rangement en GED des pièces jointes de la notification (_ValidationSauverGED, :176-235 : fichiers du flux EDI entrant,
///     que la V3 ne reçoit pas) ne sont pas faits ;
///   - L'INSTANCE LIÉE (lot 48, 10/12/2026) : la ligne cochée du tableau des instances de la PC ouvre sa fiche « Modifier une instance » (PROC_MJUD), où ses
///     étapes (parties, appels, décision, chef de demande, réponse du défendeur, évènements, note, coffre-fort : PROC_MPC.cs:194-306) s'écrivent par
///     EcrivainInstanceJudiciaire et EtapesInstanceV2 ; sous une demande MPC au nom et aux numéros de l'instance et de la procédure, comme RIG v2 (lot 38 du plan-9ec7f16d) ;
///   Trace : famille « affaire », « a modifie », avant et apres de la date (et de l'etat ou du type PC, et des mots directeurs, s'ils changent) ;
///   la demande et la facture (ou la tarification) s'ajoutent a la trace pour une PC facturee ou tarifee ; l'evenement et sa note ont leur trace « a cree ».
///
///   - PC : le NOMBRE D'ETABLISSEMENTS, recompte a la sauvegarde parce que l'etape « Etablissements de la procédure » de PROC_MPC
///     charge leur liste (PROC_MPC.cs:326-327 ; ProcedureCollective.cs:2971, ListeEtablissementsPC :945-951 : ceux qui ont un type
///     d'adresse) -- lot 8 du plan-0b5d53ce, 03/12/2026.
///
/// CE QUE RIG v2 N'ECRIT PAS PAR CETTE FICHE (lu dans la source, lot 8 du plan-0b5d53ce) : le NOUVEL état d'une PC (NouveauPCEtat, ProcedureCollective.cs:3021-3036)
/// n'est posé que par PROC_MPCS (OPE_PC_LIVAUD.cs, le suivi d'audience). fix-ok: cause lue le 08/12/2026 (lot 30) -- le lot 8 en concluait que cette fiche
/// n'écrit pas PC_ETAT_HISTO : faux, MajListPcEtatHisto (:3038) consolide l'historique à chaque sauvegarde, hors de ce « if » ; c'est fait ici (SuitePcV2).
/// Les mentions EDI et BDF que RIG v2 écrit à la suppression d'un évènement (OPE_PROCEDURE_COLLECTIVE.cs:1013-1052, :1121-1172 ; OPE_PREVENTION.cs:530-568) :
/// SuitesSuppressionPcV2.cs (lot 48).
/// LA MODIFICATION DATE ELLE-MEME ne pose aucune annonce BODACC (lu le 07/12/2026 : aucune occurrence de « BODACC » dans PROC_MPC, ni dans
/// ETP_FACTU_GESTCOM, ni dans OPE_PROCEDURE_COLLECTIVE.cs ni OPE_PREVENTION.cs). L'annonce se rattache a un evenement SURVENU dont le code
/// est « avec BODACC » (R_CODEEVEPRO_AVEC_BODACC, OPE_EVENEMENT.cs:579-589) : l'AJOUT d'un tel evenement, ici (CONTROLES 4 bis, ECRITURE, lot 30 du
/// 07/12/2026), pose l'annonce comme DepotsPcV2.AnnonceAsync et EcrireAnnonceEvenementAsync (PC non exterieure seulement). La colonne « BODACC »
/// de l'onglet des articles (ARTUT_MONTANT_BODACC, OPE_FACTURE_ARTICLES.cs:82-91, :200-202) est un debours lu sur l'article : elle reste vide ici.
///
/// FAIT PAR LE LOT 30b (09/12/2026, décision du chef msg-44d6bd61 : « évènements déjà saisis : modifier, supprimer, dépôt, casier, annonce d'une
/// prévention ; courrier judiciaire ») :
///   - la nouvelle date et la suppression d'un évènement déjà saisi (EvenementsSaisisPcV2.cs, OPE_EVENEMENT, ETP_EVENEMENT) ;
///   - LE DÉPÔT : celui de l'évènement survenu ajouté (son numéro, sa catégorie, sa date, son certificat DEPOT_PC ou DEPOT_PRV sur la demande de la
///     modification, le déposant de sa pièce numérisée : OPE_DEPOT.cs:174-276) ; la nouvelle date et la nouvelle catégorie du dépôt d'un évènement
///     déjà déposé (:113-117 ; la catégorie quand le code ne l'impose pas, :157-164) ;
///   - L'ANNONCE BODACC d'un évènement de PRÉVENTION (OPE_EVENEMENT.cs:582 ; DepotsPcV2.AnnonceAsync, prevention) ;
///   - LES ÉDITIONS de l'évènement survenu ajouté (DoGenererLesEditions, OPE_EVENEMENT.cs:1729-1731 : Evenement.CreateDemandeEdition, maquettes « P » du code,
///     « B » de son annonce, sur la liste de la PC ou de la prévention : EditionsEvenement.CreerPcAsync, le calcul unique du lot 20), sur la demande de la
///     modification ;
///   - LE COURRIER JUDICIAIRE (ETP_COURRIER_RECLAMATION ; CourrierJudiciairePcV2.cs) : modèle de COURRIER_JUDICIAIRE, destinataire de la liste ou
///     « AUTRE » (désignation, adresse, courriel ; l'édition part aussi par courriel : OPE_COURRIER_RECLAMATION.cs:331-361), édition ;
///   - LE CASIER JUDICIAIRE de l'évènement survenu dont le code le crée (CasierEvenementPcV2.cs ; Mentions\OPE_CASIER_JUDICIAIRE.cs, OPE_EVENEMENT.cs:606-617) :
///     proposé comme RefreshCasier (:168-245), saisi, contrôlé (obligatoires, naissance, FNIG des codes 4ECJNS, 5IG*, 5FP*), écrit avant les éditions ;
///     la suppression d'un évènement supprime ses casiers ;
///   - LE PASSAGE D'UN À VENIR EN SURVENU (« Survenu le ») OU EN EXPIRÉ (« Délai expiré », et le survenu de son code d'expiration lié à lui), traités
///     comme l'ajout d'un survenu (annonce, dépôt, casier, futur, éditions) : OPE_EVENEMENT.cs:1119-1162, :1528 ; EvenementProcedure.cs:1816-1846 ;
///   - L'ANNONCE DE SUPPRESSION d'une annonce BODACC ou d'une publicité JAL déjà envoyée : l'évènement SUPBOD ou SUPJAL du jour, l'annonce « S », ses
///     éditions ; l'annonce envoyée reste, détachée (OPE_BODACC.cs:518-547, OPE_PUBLICITE.cs:628-660) ;
///   - LA RÉÉDITION des éditions d'un survenu enregistré, et du certificat de son dépôt (« Rééditer les éditions », OPE_EVENEMENT.cs:704-705, :1263-1271).
///   Toute modification a sa demande (MPC, MODPR pour une prévention ; lot 38 du plan-9ec7f16d). Chaque geste est joué au banc (Apres/PROC_MPC.gestes, blocs 113
///   à 146), refus en rouge et jumeau accepté.
///
/// CONFIÉ À D'AUTRES LOTS PAR LE CHEF (msg-44d6bd61 du 09/12/2026 ; décision « PC » du plan) :
///   - LOT 30c (à ouvrir) : les EXTENSIONS DE LA PROCÉDURE (OPE_LIST_DEBITEURS_MULTIPLES.cs, DEBITEUR_AUTRE ; ProcedureCollective.cs:3064-3071) ; UNE DATE
///     D'ORGANE EFFACÉE (champ
///     lié, OPE_JUGE.cs:315-317 : une saisie vide la laisse en place ici) ; L'INTERVENANT HORS RÉPERTOIRE (OPE_INTERVENANT_PC.cs : recherche par
///     SIREN, saisie d'identité et d'adresse) ; LA TARIFICATION EXISTANTE DU CLIENT (OPE_FACTU_GESTCOM.cs:1010-1024) ;
///   - LOT 42 (« Instances judiciaires complètes MJUD et XAFF ») : les étapes de l'instance liée, que la fiche ouvre (lot 48 ci-dessus), et les
///     destinataires « parties, postulants, plaidants » du courrier (OPE_COURRIER_RECLAMATION.cs:160-175).
/// Les avertissements de DoVerifier (OPE_PROCEDURE_COLLECTIVE.cs:887-990) ne s'affichent pas : RIG v2 ne bloque pas dessus (FrmRapportVerification.cs:117).
/// </summary>
internal sealed class EcrivainProceduresCollectives : IEcrivainEcran
{
    /// <summary>Le nom de l'ecran au journal des gestes (le titre du descripteur) : le lecteur le relit pour l'etat.</summary>
    internal const string NomEcran = "Procedure collective";

    /// <summary>Le code processus de la demande d'une modification facturee ou tarifee (DMND_CODE_PROSS ; la liste reconnait MPC et MODPR).</summary>
    internal const string CodeProcessus = "MPC";

    /// <summary>Le code processus de la demande d'une modification de PREVENTION (le mode MODPR de PROC_MPC) : la demande n'existe que pour porter une
    /// édition (une prévention n'est jamais facturée à la modification, PROC_MPC.cs:501-502).</summary>
    internal const string CodeProcessusPrevention = "MODPR";

    /// <summary>Les saisies de l'etape Facturation que la fiche porte : le mode, les clients, les articles, l'encaissement et le recu. Les
    /// autres saisies de RIG v2 de cette etape (« N° de titre », les frais de refus et de reclamation : ceux d'un dossier RCS ou d'un depot
    /// d'actes) passent en rouge (controle 3), jamais en silence.</summary>
    private static readonly string[] SaisiesFacturation =
    [
        GesteEcran.Cle(FacturationV2.Etape, FacturationV2.ChampModeFacturation),
        GesteEcran.Cle(FacturationV2.Etape, FacturationV2.ChampClient), GesteEcran.Cle(FacturationV2.Etape, FacturationV2.ChampExpedition),
        GesteEcran.Cle(FacturationV2.Etape, FacturationV2.ChampArticles), GesteEcran.Cle(FacturationV2.Etape, FacturationV2.ChampMode),
        GesteEcran.Cle(FacturationV2.Etape, FacturationV2.ChampMontant), GesteEcran.Cle(FacturationV2.Etape, FacturationV2.ChampBanque),
        GesteEcran.Cle(FacturationV2.Etape, FacturationV2.ChampPayeur), GesteEcran.Cle(FacturationV2.Etape, FacturationV2.ChampRecu),
        GesteEcran.Cle(FacturationV2.Etape, ChampTiersPayeurFacture),
        GesteEcran.Cle(FacturationV2.Etape, FacturationV2.ChampImpressionFacture),
    ];

    /// <summary>« Rien à facturer » (lot 38 du plan-9ec7f16d) : hors forfait, l'agent decoche la facturation dans RIG v2.</summary>
    private static readonly string ClefRienAFacturer = GesteEcran.Cle(FacturationV2.Etape, FacturationV2.ChampRienAFacturer);
    private static readonly string ClefAuteur = GesteEcran.Cle(SectionEvenements, ChampAuteurSurvenu);
    private static readonly string ClefTexte = GesteEcran.Cle(SectionEvenements, ChampTexteSurvenu);
    private static readonly string ClefDestinatairesCertificat = GesteEcran.Cle(SectionEvenements, DepotsInstanceV2.ChampDestinatairesCertificat);

    /// <summary>Ce qui accompagne l'evenement survenu du geste : son auteur, son texte, les destinataires de son certificat, sa piece et sa publicite. Sans survenu, ces saisies passent en rouge.</summary>
    private static readonly string[] SuitesSurvenu =
    [
        ClefAuteur, ClefTexte, ClefDestinatairesCertificat, GesteEcran.Cle(SectionEvenements, AutresEvenementsPcV2.Champ), GesteEcran.Cle(SectionEvenements, DepotsInstanceV2.ChampDestinatairesEditions), GesteEcran.Cle(SectionEvenements, MentionsOfficeV2.ChampTexte), GesteEcran.Cle(SectionEvenements, DepotsInstanceV2.ChampPiece), GesteEcran.Cle(SectionEvenements, DepotsInstanceV2.ChampDestinatairesPiece),
        GesteEcran.Cle(SectionEvenements, DepotsPcV2.ChampJournal), GesteEcran.Cle(SectionEvenements, DepotsPcV2.ChampTexteJal),
    ];

    private static readonly string ClefModeFacturation = GesteEcran.Cle(FacturationV2.Etape, FacturationV2.ChampModeFacturation);
    private static readonly string ClefArticles = GesteEcran.Cle(FacturationV2.Etape, FacturationV2.ChampArticles);

    /// <summary>Le tiers payeur de la FACTURE : LecteurProceduresCollectives.ChampTiersPayeurFacture, que la fiche porte en saisie.</summary>
    private static readonly string ClefTiersPayeurFacture = GesteEcran.Cle(FacturationV2.Etape, ChampTiersPayeurFacture);

    /// <summary>Les saisies de la section « Événements » (lot 30) : un évènement survenu (son code, sa date) et les évènements à venir.</summary>
    private static readonly string ClefCodeSurvenu = GesteEcran.Cle(SectionEvenements, ChampEvenementSurvenu);
    private static readonly string ClefDateSurvenu = GesteEcran.Cle(SectionEvenements, ChampDateEvenement);
    private static readonly string ClefAVenir = GesteEcran.Cle(SectionEvenements, ChampEvenementsAVenir);
    /// <summary>Le dépôt de l'évènement survenu ajouté (OPE_DEPOT, lot 30 du 09/12/2026) : sa catégorie quand le code n'en impose pas, « Sans certificat
    /// de dépôt » et le déposant de la pièce numérisée, les mêmes champs que le dépôt d'un évènement PC (DepotsPcV2, PROC_DEPPC).</summary>
    private static readonly string ClefCategorieDepot = GesteEcran.Cle(SectionEvenements, DepotsPcV2.ChampCategorie);
    private static readonly string ClefSansCertificat = GesteEcran.Cle(SectionEvenements, DepotsPcV2.ChampSansCertificat);
    private static readonly string ClefDeposant = GesteEcran.Cle(SectionEvenements, DepotsPcV2.ChampDeposant);
    private static readonly string ClefSurvenuLe = GesteEcran.Cle(SectionEvenements, EvenementsSaisisPcV2.ChampSurvenuLe);
    private static readonly string ClefExpire = GesteEcran.Cle(SectionEvenements, EvenementsSaisisPcV2.ChampExpire);
    private static readonly string ClefReediter = GesteEcran.Cle(SectionEvenements, EvenementsSaisisPcV2.ChampReediter);
    private static readonly string[] SaisiesEvenements = [ClefCodeSurvenu, ClefDateSurvenu, ClefAVenir, ClefCategorieDepot, ClefSansCertificat, ClefDeposant];

    /// <summary>Les saisies de la section « Notes » (lot 30) : une note de la PC ou de la prevention, ajoutee a la suite de ses notes, ou
    /// modifiee / supprimee par son n° (une note a la fois, comme l'instance).</summary>
    private static readonly string ClefNumNote = GesteEcran.Cle(SectionNotes, ChampNumNote);
    private static readonly string ClefDateNote = GesteEcran.Cle(SectionNotes, ChampDateNote);
    private static readonly string ClefOrigineNote = GesteEcran.Cle(SectionNotes, ChampOrigineNote);
    private static readonly string ClefTexteNote = GesteEcran.Cle(SectionNotes, ChampTexteNote);
    private static readonly string ClefSupprimerNote = GesteEcran.Cle(SectionNotes, ChampSupprimerNote);
    private static readonly string[] SaisiesNotes = [ClefNumNote, ClefDateNote, ClefOrigineNote, ClefTexteNote, ClefSupprimerNote];

    /// <summary>La notification reçue d'un autre greffe (lot 48 du 10/12/2026) : son n°, la décision, le motif du rejet.</summary>
    private static readonly string ClefNumeroNotification = GesteEcran.Cle(SectionNotification, ChampNumeroNotification),
                                   ClefDecisionNotification = GesteEcran.Cle(SectionNotification, ChampDecisionNotification),
                                   ClefMotifRejet = GesteEcran.Cle(SectionNotification, ChampMotifRejet);
    private static readonly string[] SaisiesNotification = [ClefNumeroNotification, ClefDecisionNotification, ClefMotifRejet];

    /// <summary>L'instance liée à ouvrir (lot 48 du 10/12/2026) : la ligne cochée du tableau « Instances de la procédure ».</summary>
    private static readonly string ClefInstanceAOuvrir = GesteEcran.Cle(SectionInstancesLiees, ChampInstanceAOuvrir);

    /// <summary>Là où l'agent corrige l'adresse de la PC : la « Nouvelle adresse » d'un établissement (lot 48 du 10/12/2026 : celle de l'établissement d'ordre 1
    /// devient l'adresse de la PC, UpdateAdressePC). La cellule « Établissement et chiffres › Établissement » du descripteur, que rien ne saisissait, est retirée.</summary>
    private static readonly string ClefEtablissement = GesteEcran.Cle(EtablissementsPcV2.Section, EtablissementsPcV2.ChampAdresse);

    /// <summary>Les saisies de la section « Chiffres économiques » (lot 30) : chacun des chiffres de l'étape ETP_CHIFFRES_PC, écrit dans v2.CHIFFRES_PC.</summary>
    private static readonly string[] SaisiesChiffres = [.. Chiffres.Select(c => GesteEcran.Cle(SectionChiffres, c.Libelle))];

    /// <summary>Le plus grand montant qu'une colonne money de SQL Server accepte (922 337 203 685 477,5807).</summary>
    private const decimal MontantMaximum = 922337203685477.5807m;

    public string Procedure => "PROC_MPC";
    public string Ecran => NomEcran;
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Enregistrer];

    /// <summary>Un refus qui met en rouge le champ « Section › Libelle » (GesteEcran.Cle) et son message.</summary>
    private static IssueGeste Rouge(string cle, string message)
        => cle.Split(" › ", 2) is [var section, var libelle]
            ? IssueGeste.Refuser(message, [IssueGeste.Champ(section, libelle, message)])
            : IssueGeste.Refuser(message);

    /// <summary>
    /// L'edition « Facture » de RIG v2 (OPE_FACTU_GESTCOM.cs:1441 : seulement en mode Facturer ; :1555-1575, GenererEditionFacture) :
    /// LOT2_FACTURE, generee maintenant (RIG_LOT_UN, d'ou « Immédiat »), au client facture, libelle source = le nom de la PC.
    /// Son impression : ImpressionFactureAsync (:1537-1548), lue sur le client facture et non sur le compte de la PC.
    /// </summary>
    private static EditionsRcsV2.EditionPrevue EditionFacture(int idDemande, ProcedureLue p, EditionsRcsV2.Destinataire? client, bool imprimer)
        => new("", "LOT2_FACTURE", idDemande, EditionsRcsV2.TypeEdition.Immediat, p.Nom, client)
        {
            // Sa source (GenererEditionFacture, OPE_FACTU_GESTCOM.cs:1555-1575) : l'entite PROC_COLL de la PC (ProcedureCollective.cs:228),
            // son numero source (PRCLL_NUMERO_SOURCE, ProcedureCollective.cs:230) et son libelle (PRCLL_NOM_AFFAIRE, NomDemande :539-544).
            // fix-ok: cause mesuree au banc du 07/12/2026 -- la source etait vide (SourceEdition(null, null)) : le controle source-PC de
            // Apres/PROC_MPC.gestes (bloc 16) tombait en ECHEC ; corrige a la source de RIG v2.
            Source = new EditionsRcsV2.SourceEdition("PROC_COLL", p.NumeroSource),
            Imprimer = imprimer,
            // Une ENTITE, au seul numero de la procedure (RIG_DEV : toutes les factures MPC).
            TypeDestinataire = "ENTITE", Colonnes = new Dictionary<string, object?> { ["DMNED_LES_NUMEROS"] = p.Numero },
        };

    /// <summary>L'impression d'office de l'edition Facture (OPE_FACTU_GESTCOM.cs:1537-1548), lue sur le client FACTURE (RIG v2 :
    /// PseudoClientSelected.ClientEnCompte, CLIEN_TYPE « C ») : un client divers est imprime d'office (:1548) ; au compte d'un client en
    /// compte, le parametre du greffe GRPAR_EDIT_FACT_COMPTE_PC decide, et absent il vaut faux (GreffeParametre null, :1537-1546).
    /// Le parametre se lit comme EcrivainOrdonnancesASigner (la reedition de facture, :2828-2849).</summary>
    private static async Task<bool> ImpressionFactureAsync(GesteEnCours geste, FacturationV2.ClientChoisi client, CancellationToken ct)
    {
        if (client.Type != "C") return true;
        return await ImprimerAuCompteAsync(geste, ct);
    }

    /// <summary>GRPAR_EDIT_FACT_COMPTE_PC : la facture portee au compte d'une procedure s'imprime-t-elle d'office ? Absent : non.</summary>
    internal static async Task<bool> ImprimerAuCompteAsync(GesteEnCours geste, CancellationToken ct)
    {
        return await RelancesRsurv.Scalaire(geste, "SELECT TOP (1) CONVERT(nvarchar(20), Valeur) FROM soc.ParametreGreffe WHERE Colonne = 'GRPAR_EDIT_FACT_COMPTE_PC'", ct)
            is string v && v.Trim() is "1" or "True" or "true";
    }

    /// <summary>La note a ecrire : ajoutee (Cible null), modifiee (Cible), ou supprimee (Supprimer). Numero = son rang dans la liste.</summary>
    private sealed record NotePrevue(NoteProcedureLue? Cible, bool Supprimer, int Numero, DateTime? Date, string Origine, string Texte,
                                     IReadOnlyList<NoteProcedureLue> Toutes);

    /// <summary>La note saisie, controlee AVANT toute ecriture (un refus n'ecrit rien). Sans n°, une note s'ajoute a la suite (NoteProcedure.Sauve,
    /// NOTE_PROCEDURE.cs:120). Avec son n°, elle se modifie (seuls les champs saisis changent) ou se supprime (« Supprimer la note », OPE_NOTE.cs:138-150).
    /// Rien a ecrire : (null, null). Un n° inconnu, une date illisible ou une note vide passent en rouge.</summary>
    private static (NotePrevue? Prevue, IssueGeste? Refus) PreparerNote(GesteEnCours geste, ProcedureLue p, IReadOnlyList<NoteProcedureLue> notes)
    {
        var numero = (geste.Valeur(SectionNotes, ChampNumNote) ?? "").Trim();
        var supprimer = geste.Valeur(SectionNotes, ChampSupprimerNote) == FormeLigne.Case(true);
        NoteProcedureLue? cible = null;
        var rang = notes.Count + 1;
        if (numero.Length > 0)
        {
            if (!int.TryParse(numero, NumberStyles.None, CultureInfo.InvariantCulture, out var k) || k < 1 || k > notes.Count)
                return (null, Rouge(ClefNumNote, $"« {ChampNumNote} » : {p.EnMots} n'a pas de note n° {numero}."));
            cible = notes[k - 1];
            rang = k;
        }
        else if (supprimer)
            return (null, Rouge(ClefNumNote, $"« {ChampNumNote} » : indiquez la note à supprimer."));
        if (supprimer) return (new(cible, true, rang, cible!.Date, cible.Origine, cible.Texte, notes), null);

        // La date saisie (vide : sans date) ; absente de la saisie, celle de la note modifiee. Illisible : en rouge.
        DateTime? date = cible?.Date;
        if (geste.Valeur(SectionNotes, ChampDateNote) is { } dateSaisie)
        {
            date = null;
            if (dateSaisie.Trim() is { Length: > 0 } t)
            {
                if (!DateTime.TryParseExact(t, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var lue))
                    return (null, Rouge(ClefDateNote, $"« {ChampDateNote} » : date illisible ({t})."));
                date = lue;
            }
        }
        var origine = geste.Valeur(SectionNotes, ChampOrigineNote) is { } o ? o.Trim() : cible?.Origine ?? "";
        var texte = geste.Valeur(SectionNotes, ChampTexteNote) is { } x ? x.Trim() : cible?.Texte ?? "";
        if (date is null && origine.Length == 0 && texte.Length == 0)
        {
            if (cible is null) return (null, null);   // une note vide ne s'ajoute pas
            return (null, Rouge(ClefTexteNote, $"« {ChampTexteNote} » : une note vide ne s'enregistre pas (pour en effacer une, cochez « {ChampSupprimerNote} »)."));
        }
        if (cible is not null && date == cible.Date && origine == cible.Origine && texte == cible.Texte) return (null, null);
        return (new(cible, false, rang, date, origine, texte, notes), null);
    }

    /// <summary>Les notes restantes reprennent 1..n dans leur ordre (OPE_NOTE.cs:121-130, ChangementNumOrdre), apres une suppression.</summary>
    private static async Task RenumeroterNotesAsync(GesteEnCours geste, IEnumerable<NoteProcedureLue> notes, CancellationToken ct)
    {
        foreach (var (note, k) in notes.Select((x, k) => (x, k)))
            await geste.EcrireAsync("""
                UPDATE v2.NOTE_PROCEDURE SET NTPRC_NUM_ORDRE = @o WHERE NTPRC_ID_NTPRC = @id AND (NTPRC_NUM_ORDRE IS NULL OR NTPRC_NUM_ORDRE <> @o)
                """, ct, new SqlParameter("@o", (short)(k + 1)), new SqlParameter("@id", note.Id));
    }

    /// <summary>Les valeurs d'une note, pour la trace du journal (date au format fiche, origine, texte).</summary>
    private static Dictionary<string, string> ValeursNote(DateTime? date, string origine, string texte) => new(StringComparer.Ordinal)
    {
        ["Date"] = date is { } d ? d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : "", ["Origine"] = origine, ["Texte"] = texte,
    };

    /// <summary>Les chiffres a ecrire : les seules colonnes qui CHANGENT (<see cref="Nouveaux"/>), et la ligne existante (<see cref="Cible"/> ; null : a creer).</summary>
    private sealed record ChiffresPrevus(ChiffresLus? Cible, IReadOnlyDictionary<string, object?> Nouveaux, IReadOnlyList<ChiffreChamp> Modifies);

    /// <summary>
    /// Les chiffres saisis, controles AVANT toute ecriture (un refus n'ecrit rien). Un entier se lit comme RIG v2 (Ult_Int) ; un montant, « 1250 » ou
    /// « 1250,5 » (une colonne money). Une case : « oui » ou vide. Une saisie absente ne change rien ; une saisie vide efface le chiffre. Null si aucun
    /// chiffre ne change : RIG v2 n'enregistre les chiffres que modifies (ProcedureCollective.cs:3156).
    /// </summary>
    private static (ChiffresPrevus? Prevus, IssueGeste? Refus) PreparerChiffres(GesteEnCours geste, ChiffresLus? actuels)
    {
        var nouveaux = new Dictionary<string, object?>(StringComparer.Ordinal);
        var modifies = new List<ChiffreChamp>();
        foreach (var c in Chiffres)
        {
            var cle = GesteEcran.Cle(SectionChiffres, c.Libelle);
            if (!geste.Demande.Valeurs.TryGetValue(cle, out var saisie)) continue;
            var texte = saisie.Trim();
            object? valeur;
            if (c.Type == TypeChiffre.Case)
            {
                if (texte.Length > 0 && texte != FormeLigne.Case(true))
                    return (null, Rouge(cle, $"« {c.Libelle} » : cochez la case, ou laissez-la vide ({texte})."));
                valeur = texte.Length > 0;
            }
            else if (texte.Length == 0) valeur = null;
            else if (c.Type == TypeChiffre.Texte)
            {
                // La devise, 3 lettres au plus (CHFPC_MONNAIE varchar(3)). RIG v2 ne vérifie pas qu'elle existe (ComboDevise, MetierValeurInexistanteErreur = false).
                if (texte.Length > 3) return (null, Rouge(cle, $"« {c.Libelle} » : 3 lettres au plus ({texte})."));
                valeur = texte;
            }
            else if (c.Type == TypeChiffre.Entier)
            {
                if (!int.TryParse(texte, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var n))
                    return (null, Rouge(cle, $"« {c.Libelle} » : un nombre entier est attendu ({texte})."));
                // L'âge est un smallint (BASE CHIFFRES_PC.cs:153) : hors de ses bornes, SQL refuserait l'écriture.
                if (c.Colonne == "CHFPC_AGE_ENTREPRISE" && n is < short.MinValue or > short.MaxValue)
                    return (null, Rouge(cle, $"« {c.Libelle} » : {texte} est hors limites (de {short.MinValue} à {short.MaxValue})."));
                valeur = n;
            }
            else
            {
                if (!decimal.TryParse(texte.Replace(',', '.'), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                        CultureInfo.InvariantCulture, out var m))
                    return (null, Rouge(cle, $"« {c.Libelle} » : un montant est attendu ({texte})."));
                if (Math.Abs(m) > MontantMaximum)
                    return (null, Rouge(cle, $"« {c.Libelle} » : {texte} est hors limites."));
                valeur = m;
            }
            if (!MemeValeur(c, valeur, actuels?.Valeurs.GetValueOrDefault(c.Colonne)))
            {
                nouveaux[c.Colonne] = valeur;
                modifies.Add(c);
            }
        }
        return modifies.Count == 0 ? (null, null) : (new ChiffresPrevus(actuels, nouveaux, modifies), null);
    }

    /// <summary>La valeur saisie est celle qui est lue : une case compare vrai et faux (vide = faux), un nombre compare sa valeur, vide compare vide.</summary>
    private static bool MemeValeur(ChiffreChamp c, object? nouvelle, object? actuelle)
    {
        if (c.Type == TypeChiffre.Case) return (nouvelle is true) == (actuelle is true);
        if (c.Type == TypeChiffre.Texte) return (nouvelle as string) == (actuelle as string);
        if (nouvelle is null || actuelle is null) return nouvelle is null && actuelle is null;
        return Convert.ToDecimal(nouvelle, CultureInfo.InvariantCulture) == Convert.ToDecimal(actuelle, CultureInfo.InvariantCulture);
    }

    /// <summary>Les valeurs d'un ensemble de chiffres, pour la trace du journal (le libellé de la fiche, la valeur lue).</summary>
    private static Dictionary<string, string> ValeursChiffres(IEnumerable<ChiffreChamp> champs, IReadOnlyDictionary<string, object?> valeurs)
        => champs.ToDictionary(c => c.Libelle, c => ChiffreAffiche(c, valeurs.GetValueOrDefault(c.Colonne)), StringComparer.Ordinal);

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        // 1. La PC ou la prevention, verrouillee en ecriture jusqu'a la fin de la transaction.
        if (geste.Demande.Ids is not [var id] || await LireProcedureAsync(geste.Base, geste.Transaction, id, ct) is not { } p)
            return IssueGeste.Refuser($"Procédure collective introuvable dans la base du greffe ({string.Join(", ", geste.Demande.Ids)}).");

        // 2. Le verrou de RIG v2, relu dans la transaction.
        if (await VerrouDemandeV2.MotifAsync(geste.Base, geste.Transaction, p.Pc ? "Procédure collective" : "Prévention",
                p.Pc ? SequenceurPc : SequenceurPrevention, p.Id.ToString(CultureInfo.InvariantCulture), ct) is { } verrou)
            return IssueGeste.Refuser(verrou);

        // 3. Les saisies : la date (le seul champ que RIG v2 laisse modifier sans facture recalculee) et l'etape Facturation (PC facturee ou
        //    tarifee seulement). Une saisie vide ne compte pas ; une saisie que l'ecrivain ne lit pas passe en rouge.
        var cleModifiable = GesteEcran.Cle(SectionProcedure, p.ChampModifiable);
        var saisies = geste.Demande.Valeurs.Where(v => v.Value.Trim().Length > 0).Select(v => v.Key).ToList();
        var cleOuverture = GesteEcran.Cle(SectionProcedure, ChampOuverture);
        var cleForfait = GesteEcran.Cle(SectionProcedure, ChampForfait);
        if (saisies.FirstOrDefault(c => c != cleModifiable && c != cleOuverture && c != cleForfait && !SaisiesFacturation.Contains(c) && !SaisiesEvenements.Contains(c)
                                        && !SaisiesNotes.Contains(c) && !SaisiesChiffres.Contains(c) && !SuitesSurvenu.Contains(c) && c != ClefRienAFacturer && c != PiecesAffaireV2.Clef
                                        && !ElementsActifsPcV2.Saisies.Contains(c) && !OrganesEtapePcV2.Saisies.Contains(c) && !IntervenantsPcV2.Saisies.Contains(c)
                                        && !DiffusionPcV2.Saisies.Contains(c) && !EtablissementsPcV2.Saisies.Contains(c) && !AutresChiffresPcV2.Saisies.Contains(c)
                                        && !ChampsPcV2.Saisies.Contains(c) && !ChampsPcV2.SaisiesDates.Contains(c) && !SuitePcV2.Saisies.Contains(c)
                                        && !EvenementsSaisisPcV2.Saisies.Contains(c) && !CourrierJudiciairePcV2.Saisies.Contains(c)
                                        && !CasierEvenementPcV2.Saisies.Contains(c) && !DirigeantsPcV2.Saisies.Contains(c)
                                        && !SaisiesNotification.Contains(c) && c != ClefInstanceAOuvrir) is { } nonLue)
            return Rouge(nonLue, nonLue == cleForfait
                ? $"« {ChampForfait} » ne concerne que les procédures collectives : {p.EnMots} n'a pas de forfait."
                // Le numéro de la PC et la cessation d'une prévention ne se modifient pas dans RIG v2 (ETP_PROCEDURE_COLLECTIVE : numéro en lecture seule ;
                // OPE_PREVENTION sans cessation) : le message le dit.
                : nonLue == GesteEcran.Cle(SectionEntite, ChampNumero) || (!p.Pc && nonLue == GesteEcran.Cle(SectionProcedure, ChampCessation))
                    ? $"« {nonLue} » ne se modifie pas sur {p.EnMots} dans RIG v2 depuis cette fiche."
                    // Tout champ que la fiche laisse saisir est lu plus haut (lot 48 du 10/12/2026 : dirigeants, notification, instance liée compris). Reste ce
                    // que la fiche montre en lecture (instance de l'entité, dates clés, mode, tableaux, ligne de facturation) ou ne porte pas : rien ne s'écrit.
                    : $"« {nonLue} » ne se saisit pas sur la fiche de {p.EnMots} : ce champ est en lecture, rien n'est enregistré.");

        // 3 a. La notification reçue d'un autre greffe (lot 48 du 10/12/2026 ; RIG v2 : ETP_NOTIF_JUD_INFO, OPE_NOTIF_JUD_INFO.cs ; PROC_MPC lancé de VNOTIF avec
        //    idDematNotif, OPE_NOTIFS_RECUES.cs:212-234). Une PC seulement : l'étape n'est chargée qu'en mode MPC (PROC_MPC.cs:375-379). REFUSÉE (DoValider →
        //    Refuser, PROC_MPC.cs:905-913) : rien de la PC ne s'écrit (PROC_MPC.cs:517-522 la remet à son état initial) ; la demande MPC est refusée (O) et la
        //    notification traitée avec son motif (RefuserNotificationAsync). ACCEPTÉE : la modification s'écrit, puis la notification est traitée et rattachée
        //    à la demande MPC, créée pour elle s'il le faut (OPE_NOTIF_JUD_INFO._ValidationSauverDematNotif, :150-165).
        EcrivainNouvellesProcedures.Notif? notifAcceptee = null;
        var numeroNotif = (geste.Valeur(SectionNotification, ChampNumeroNotification) ?? "").Trim();
        var decisionNotif = (geste.Valeur(SectionNotification, ChampDecisionNotification) ?? "").Trim();
        var motifRejet = (geste.Valeur(SectionNotification, ChampMotifRejet) ?? "").Trim();
        if (numeroNotif.Length + decisionNotif.Length + motifRejet.Length > 0)
        {
            if (!p.Pc)
                return Rouge(ClefNumeroNotification, "Une prévention ne reçoit pas de notification d'un autre greffe : RIG v2 ne la traite qu'en modification d'une PC (PROC_MPC.cs:375-379).");
            if (numeroNotif.Length == 0)
                return Rouge(ClefNumeroNotification, $"« {ChampNumeroNotification} » : saisissez le n° de la notification reçue (liste « Notifications », reçues).");
            if (!int.TryParse(numeroNotif, NumberStyles.None, CultureInfo.InvariantCulture, out var idNotif)
                || await EcrivainNouvellesProcedures.NotificationAsync(geste, idNotif, ct) is not { } notif)
                return Rouge(ClefNumeroNotification, $"Aucune notification n° « {numeroNotif} » n'attend le greffe (DEMAT_NOTIF à l'état 1, sans demande).");
            if (decisionNotif is not ("Accepter" or "Refuser"))
                return Rouge(ClefDecisionNotification, $"« {ChampDecisionNotification} » : choisissez « Accepter » ou « Refuser » la notification n° {notif.Id}.");
            if (decisionNotif == "Accepter")
            {
                if (motifRejet.Length > 0)
                    return Rouge(ClefMotifRejet, "Le motif du rejet ne sert qu'à refuser la notification : videz-le, ou choisissez « Refuser ».");
                notifAcceptee = notif;
            }
            else
            {
                if (motifRejet.Length == 0)
                    return Rouge(ClefMotifRejet, "Le motif du rejet est obligatoire pour refuser la notification.");
                if (saisies.FirstOrDefault(c => !SaisiesNotification.Contains(c)) is { } autre)
                    return Rouge(autre, $"La notification n° {notif.Id} est refusée : rien de {p.EnMots} ne s'enregistre (RIG v2 la remet à son état initial). " +
                                        $"Videz « {autre} », ou acceptez la notification.");
                return await RefuserNotificationAsync(geste, p, notif, motifRejet, ct);
            }
        }

        // 3 b. L'instance liée à ouvrir (lot 48 du 10/12/2026) : la ligne cochée du tableau « Instances de la procédure ». Ses parties, appels d'affaire, décision,
        //    chef de demande, réponse du défendeur, évènements, note et coffre-fort -- les étapes que RIG v2 montre quand MPC s'ouvre sur une instance
        //    (PROC_MPC.cs:194-306) -- se modifient dans sa fiche « Modifier une instance » (PROC_MJUD, EcrivainInstanceJudiciaire), que le geste ouvre,
        //    sur le groupe de son type de rôle (LecteurInstanceJudiciaire.GroupeDe).
        OuvertureEcran? ouverture = null;
        InstanceDeLaPc? instanceDeTravail = null;
        TraceGeste? traceOuverture = null;
        var instanceSaisie = (geste.Valeur(SectionInstancesLiees, ChampInstanceAOuvrir) ?? "").Trim();
        if (instanceSaisie.Length > 0)
        {
            var instances = await InstancesLieesAsync(geste.Base, geste.Transaction, p, ct);
            if (instances.FirstOrDefault(i => string.Equals(i.Choix, instanceSaisie, StringComparison.OrdinalIgnoreCase)) is not { } instance)
                return Rouge(ClefInstanceAOuvrir, instances.Count == 0 ? $"{p.EnMots} n'a pas d'instance liée."
                    : $"Aucune instance « {instanceSaisie} » n'est liée à {p.EnMots} : cochez-en une dans le tableau.");
            var nomInstance = instance.Nom.Length > 0 ? instance.Nom : $"Instance n° {instance.Choix}";
            var idInstance = instance.Id.ToString(CultureInfo.InvariantCulture);
            // Ouverte depuis sa procedure : la demande de sa modification sera MPC, au numero de la procedure (EcrivainInstanceJudiciaire.MarqueProcedure).
            ouverture = new OuvertureEcran("PROC_MJUD", instance.Groupe, idInstance + EcrivainInstanceJudiciaire.MarqueProcedure, nomInstance);
            instanceDeTravail = instance;
            traceOuverture = new TraceGeste("affaire", $"l'instance {instance.Choix} de {p.Numero}", idInstance, "a ouvert", null,
                new Dictionary<string, string>(StringComparer.Ordinal) { ["Écran ouvert"] = "Instance judiciaire", ["Instance"] = instance.Choix });
            if (saisies.All(c => c == ClefInstanceAOuvrir))
                return IssueGeste.OuvrirEcran($"Instance {instance.Choix} ({nomInstance}) ouverte dans l'onglet « Modifier une instance » : ses parties, appels " +
                                              "d'affaire, décision, chef de demande et réponse du défendeur s'y modifient.",
                    [$"{(p.Pc ? 'P' : 'R')}-{p.Id.ToString(CultureInfo.InvariantCulture)}"], ouverture, traceOuverture);
        }
        // 3 bis. L'ouverture et le forfait d'une PC (lot 30, famille « autres champs de la PC ») : RIG v2 recalcule le forfait a chaque changement de la
        //    date d'ouverture ou du forfait (ForRefreshForfait, OPE_PROCEDURE_COLLECTIVE.cs:667 ; MAJForfait :693-733). Tout est calcule AVANT toute ecriture ;
        //    la PC qui suit est la copie a l'etat resultant : la facturation, la tarification et l'ecriture en tiennent compte. Une prevention n'a ni forfait
        //    ni recalcul : sa date d'ouverture reste la date modifiable (ChampModifiable).
        var pAvant = p;
        var ouvertureChange = false;
        var forfaitChange = false;
        // Les dates de sauvegarde, de rétablissement professionnel et de traitement de sortie de crise (ChampsPcV2, lot 30 du 08/12/2026) : comme la date
        // d'ouverture, elles recalculent l'état et le type de la PC ; la sauvegarde et le rétablissement relancent le forfait (ForRefreshForfait,
        // OPE_PROCEDURE_COLLECTIVE.cs:150-158 : la sortie de crise n'y est pas abonnée) ; toutes les quatre changent la fonction des juges (MAJJuges_JCouJCT).
        var autresDatesChangees = new List<string>();
        // La suite de la PC ou de la prévention (lot 30 du 08/12/2026, SuitePcV2.cs ; OPE_HISTO_PC) : ses codes et dates de solution et de clôture.
        // Sur une PC, ils entrent dans le forfait, l'état, le type et la fonction des juges : la PC qui suit est à leurs valeurs nouvelles.
        SuitePcV2.SuitePrevue? suitePrevue = null;
        var forfaitRelance = false;
        var messagesForfait = new List<string>();
        if (p.Pc)
        {
            DateTime? ouvertureNouvelle = p.Ouverture;
            if (geste.Demande.Valeurs.TryGetValue(cleOuverture, out var ouvertureSaisie))
            {
                ouvertureNouvelle = null;
                if (ouvertureSaisie.Trim() is { Length: > 0 } ouvertureTexte)
                {
                    if (!DateTime.TryParseExact(ouvertureTexte, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var ouvertureLue))
                        return Rouge(cleOuverture, $"« {ChampOuverture} » : date illisible ({ouvertureTexte}).");
                    ouvertureNouvelle = ouvertureLue;
                }
            }
            var datesPc = new Dictionary<string, DateTime?>(StringComparer.Ordinal)
            {
                [ChampsPcV2.ChampSauvegarde] = p.Sauvegarde, [ChampsPcV2.ChampRetablissement] = p.RetablissementProfessionnel,
                [ChampsPcV2.ChampSortieCrise] = p.SortieDeCrise,
            };
            foreach (var libelle in datesPc.Keys.ToList())
            {
                var cleDate = GesteEcran.Cle(SectionProcedure, libelle);
                if (!geste.Demande.Valeurs.TryGetValue(cleDate, out var dateSaisie)) continue;
                DateTime? nouvelle = null;
                if (dateSaisie.Trim() is { Length: > 0 } dateTexte)
                {
                    if (!DateTime.TryParseExact(dateTexte, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dateLue))
                        return Rouge(cleDate, $"« {libelle} » : date illisible ({dateTexte}).");
                    nouvelle = dateLue;
                }
                if (nouvelle == datesPc[libelle]) continue;
                datesPc[libelle] = nouvelle;
                autresDatesChangees.Add(libelle);
                if (libelle != ChampsPcV2.ChampSortieCrise) forfaitRelance = true;
            }
            p = p with
            {
                Sauvegarde = datesPc[ChampsPcV2.ChampSauvegarde], RetablissementProfessionnel = datesPc[ChampsPcV2.ChampRetablissement],
                SortieDeCrise = datesPc[ChampsPcV2.ChampSortieCrise],
            };
            // La suite (SuitePcV2), contrôlée sur la PC à ses dates nouvelles : la solution se saisit sur une PC que la même saisie ouvre.
            var (suiteVue, refusSuite) = await SuitePcV2.PreparerAsync(geste, p with { Ouverture = ouvertureNouvelle },
                await SuitePcV2.LireAsync(geste.Base, geste.Transaction, p, ct), ct);
            if (refusSuite is not null) return refusSuite;
            if (suiteVue is { Nouvelle: var suite })
            {
                suitePrevue = suiteVue;
                p = p with
                {
                    CodeSolution = suite.CodeSolution, Solution = suite.Solution, CodeSolution2 = suite.CodeSolution2, Solution2 = suite.Solution2,
                    CodeCloture = suite.CodeCloture, Cloture = suite.Cloture,
                };
                // ForRefreshForfait (OPE_PROCEDURE_COLLECTIVE.cs:139-157) : codes de solution, code de clôture et dates de solution relancent le forfait.
                if (suiteVue.RelanceForfait) forfaitRelance = true;
            }
            var forfaitNouveau = p.AuForfait;
            if (geste.Demande.Valeurs.TryGetValue(cleForfait, out var forfaitTexte))
            {
                var ft = forfaitTexte.Trim();
                if (ft.Length > 0 && ft != FormeLigne.Case(true))
                    return Rouge(cleForfait, $"« {ChampForfait} » : cochez la case, ou laissez-la vide ({ft}).");
                forfaitNouveau = ft.Length > 0;
            }
            // Les parametres du forfait (FORFAIT_PC_LJ_NB_MOIS, FORFAIT_PC_LJ_NB_JOURS) : absents, 0 (int.TryParse rate, recupForfaitPC).
            var nbMois = int.TryParse(await CreationPcV2.ParametreAsync(geste, "FORFAIT_PC_LJ_NB_MOIS", ct), NumberStyles.Integer, CultureInfo.InvariantCulture, out var mois) ? mois : 0;
            var nbJours = int.TryParse(await CreationPcV2.ParametreAsync(geste, "FORFAIT_PC_LJ_NB_JOURS", ct), NumberStyles.Integer, CultureInfo.InvariantCulture, out var jours) ? jours : 0;
            ouvertureChange = ouvertureNouvelle != p.Ouverture;
            // RIG v2 ne recalcule le forfait qu'à un changement de la date d'ouverture ou du forfait (ForRefreshForfait, OPE_PROCEDURE_COLLECTIVE.cs:667) :
            // une sauvegarde qui ne les touche pas ne produit ni décochage, ni recochage, ni avertissement.
            if (ouvertureChange || forfaitRelance || forfaitNouveau != p.AuForfait)
            {
                var calcul = CalculerForfait(p with { Ouverture = ouvertureNouvelle }, forfaitNouveau, nbMois, nbJours);
                if (calcul.Decochee) messagesForfait.Add($"Vu les informations de la procédure, elle ne devrait pas être facturée au forfait : « {ChampForfait} » est décochée.");
                if (calcul.CocheOffice) messagesForfait.Add($"« {ChampForfait} » est cochée d'office : la procédure y est au forfait (solution LIJI ou rétablissement) et elle n'a pas de clôture.");
                if (calcul.Avertir) messagesForfait.Add("Vu les informations de la procédure, elle ne devrait pas être facturée au forfait : vérifiez votre saisie, ou décochez « " + ChampForfait + " ».");
                forfaitNouveau = calcul.Forfait;
            }
            forfaitChange = forfaitNouveau != p.AuForfait;
            p = p with { Ouverture = ouvertureNouvelle, AuForfait = forfaitNouveau };
        }
        else
        {
            // La suite d'une prévention (OPE_PREVENTION.Designer.cs:41-42) : ni forfait, ni état, ni juges.
            var (suiteVue, refusSuite) = await SuitePcV2.PreparerAsync(geste, p, await SuitePcV2.LireAsync(geste.Base, geste.Transaction, p, ct), ct);
            if (refusSuite is not null) return refusSuite;
            suitePrevue = suiteVue;
        }
        var facturees = saisies.Where(c => SaisiesFacturation.Contains(c)).ToList();
        if (facturees.Count > 0 && !p.Facturable)
            return Rouge(facturees[0], $"Cette modification n'est pas facturée : {p.PourquoiPasFacturee}. Videz l'étape Facturation.");

        // Le mode de facturation : celui que l'agent choisit, sinon celui du reglage (OPE_FACTU_GESTCOM.cs:887-897 : « F » = Facturer,
        // « T » = Tarifer), que l'etape propose et que l'agent peut changer.
        var modeSaisi = (geste.Valeur(FacturationV2.Etape, FacturationV2.ChampModeFacturation) ?? "").Trim();
        if (modeSaisi.Length > 0 && modeSaisi != FacturationV2.ModeFacturer && modeSaisi != FacturationV2.ModeTarifer)
            return Rouge(ClefModeFacturation, $"« {modeSaisi} » n'est pas un mode de facturation : « {FacturationV2.ModeFacturer} » ou « {FacturationV2.ModeTarifer} ».");
        var tarifer = modeSaisi.Length > 0 ? modeSaisi == FacturationV2.ModeTarifer : p.Tarifee;

        var avantDate = p.Pc ? p.Cessation : p.Ouverture;
        DateTime? date = avantDate;
        if (geste.Demande.Valeurs.TryGetValue(cleModifiable, out var saisie))
        {
            date = null;
            if (saisie.Trim() is { Length: > 0 } texte)
            {
                if (!DateTime.TryParseExact(texte, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d))
                    return Rouge(cleModifiable, $"« {p.ChampModifiable} » : date illisible ({texte}).");
                date = d;
            }
        }

        // 3 ter. Les établissements de la PC ou de la prévention (lot 30 du 08/12/2026 ; lot 48 du 10/12/2026 : l'ajout, l'adresse, les listes, l'effacement)
        //    (EtablissementsPcV2.cs ; RIG v2 : ETP_ETABLISSEMENT_PC, OPE_ETABLISSEMENT_PC.cs). Lus et contrôlés AVANT toute écriture : un refus n'écrit rien.
        //    Avant DoVerifier : l'adresse de l'établissement d'ordre 1 devient celle de la PC (UpdateAdressePC, :105-114), que DoVerifier exige.
        var etablissementsLus = await EtablissementsPcV2.LireAsync(geste.Base, geste.Transaction, p, ct);
        var (etablissementPrevu, refusEtablissement) = await EtablissementsPcV2.PreparerAsync(geste, p, etablissementsLus, ct);
        if (refusEtablissement is not null) return refusEtablissement;
        var avecAdresse = etablissementPrevu is { CopieAdressePc: true } adressePrevue ? adressePrevue.AvecAdresseApres : p.AvecAdresse;

        // 4. DoVerifier de l'operation (erreurs bloquantes), sur l'adresse que la PC aura après le geste.
        if (p.Pc && !avecAdresse)
            return Rouge(ClefEtablissement, "L'adresse de la PC n'est pas renseignée. Veuillez saisir au moins un établissement avec une adresse.");
        if (p.Pc && !p.AvecEntreprise)
            return Rouge(GesteEcran.Cle(SectionEntite, ChampNumero), "L'entreprise de la PC n'a pas été reconnue. Veuillez vérifier la saisie de l'entreprise ou veuillez contacter AMITEL.");
        if (!p.Pc && (!avecAdresse || !p.AvecEntreprise))
            return Rouge(ClefEtablissement, "L'adresse de la prévention n'est pas renseignée. Veuillez saisir au moins un établissement avec une adresse.");

        // 4 bis. Les evenements saisis (lot 30) : un evenement SURVENU (son code, sa date) et les evenements A VENIR (une ligne par evenement),
        //    comme RIG v2 les pose (OPE_EVENEMENT). Tout est controle AVANT toute ecriture : le code existe (CODE_EVE_PRO), la date se lit ; une
        //    annonce BODACC se prepare (DepotsPcV2.AnnonceAsync : PC non exterieure, type BODACC du code, OPE_EVENEMENT.cs:579-589), sur une
        //    prevention aussi (lot 30, 09/12/2026 : OPE_EVENEMENT.cs:582, « EntiteParente is Prevention »).
        var codeSurvenuSaisi = (geste.Valeur(SectionEvenements, ChampEvenementSurvenu) ?? "").Trim();
        var dateSurvenuSaisie = (geste.Valeur(SectionEvenements, ChampDateEvenement) ?? "").Trim();
        DepotsPcV2.CodeAvecDepot? codeSurvenu = null;
        DateTime? dateSurvenu = null;
        DepotsPcV2.AnnoncePc? annonceSurvenu = null;
        DepotPrevu? depotSurvenu = null;
        CasierEvenementPcV2.CasierPrevu? casierSurvenu = null;
        DepotsPcV2.PubliciteJal? publiciteSurvenu = null;
        DepotsInstanceV2.PiecePrevue? pieceSurvenu = null;
        IReadOnlyList<EditionsEvenementV2.Destinataire>? choisisSurvenu = null;
        MentionsOfficeV2.PcMof? pcMof = null;
        MentionsOfficeV2.Prevue? mentionSurvenu = null;
        string auteurSurvenu = "", texteSurvenu = "";

        // 4 bis bis. Un évènement DÉJÀ SAISI (lot 30 du 08/12/2026, EvenementsSaisisPcV2.cs ; RIG v2 : OPE_EVENEMENT, ETP_EVENEMENT) : sa nouvelle date
        //    (son texte, ses à venir liés recalculés avec la case), sa suppression (contrôles d'ETP_EVENEMENT.CanDelete, annonces de suppression), son passage
        //    en survenu ou en expiré, la réédition de ses éditions (lot 30b du 09/12/2026), par son n° dans le tableau. Contrôlé AVANT toute écriture ; lu
        //    avant l'ajout du survenu, dont il peut être la source (un à venir passé survenu, le survenu d'une expiration).
        var (evenementPrevu, refusEvenement) = await EvenementsSaisisPcV2.PreparerAsync(geste, p, await EvenementsSaisisPcV2.LireAsync(geste, p, ct), ct);
        if (refusEvenement is not null) return refusEvenement;

        // LE SURVENU DU GESTE, un à la fois : l'évènement saisi (code et date), l'à venir passé survenu (« Survenu le ») ou le survenu que l'expiration
        // d'un à venir crée (R_CODEEVEPRO_CODE_EVE_PRO_PC_EXPIRE, daté du jour). Chacun reçoit ce que RIG v2 donne à un survenu neuf (OPE_EVENEMENT :
        // annonce, dépôt, casier, futur, éditions) ; ses champs en rouge sont ceux que l'agent a saisis.
        var clefPassage = evenementPrevu?.SurvenuLe is not null ? ClefSurvenuLe : evenementPrevu?.Expire == true ? ClefExpire : null;
        if (clefPassage is not null && (codeSurvenuSaisi.Length > 0 || dateSurvenuSaisie.Length > 0))
            return Rouge(clefPassage, "Un évènement survenu à la fois : l'ajout d'un survenu (son code et sa date) et le passage d'un évènement à venir se " +
                                      "font en deux enregistrements.");
        string? codeSujet = null;
        DateTime? dateSujet = null;
        var (clefCodeSujet, clefDateSujet) = (ClefCodeSurvenu, ClefDateSurvenu);
        if (evenementPrevu?.SurvenuLe is { } survenuLe)
            (codeSujet, dateSujet, clefCodeSujet, clefDateSujet) = (evenementPrevu.Cible.Code, survenuLe, ClefSurvenuLe, ClefSurvenuLe);
        else if (evenementPrevu?.Expire == true && await EvenementsSaisisPcV2.CodeExpirationAsync(geste, evenementPrevu.Cible.Code, ct) is { } codeExpiration)
            (codeSujet, dateSujet, clefCodeSujet, clefDateSujet) = (codeExpiration, geste.Maintenant.Date, ClefExpire, ClefExpire);
        else if (codeSurvenuSaisi.Length > 0 || dateSurvenuSaisie.Length > 0)
        {
            if (codeSurvenuSaisi.Length == 0)
                return Rouge(ClefCodeSurvenu, "Le code de l'évènement survenu manque : saisissez-le, ou videz sa date.");
            if (dateSurvenuSaisie.Length == 0)
                return Rouge(ClefDateSurvenu, "La date de l'évènement survenu manque : saisissez-la, ou videz son code.");
            if (!DateTime.TryParseExact(dateSurvenuSaisie, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dateSaisie))
                return Rouge(ClefDateSurvenu, $"« {ChampDateEvenement} » : date illisible ({dateSurvenuSaisie}).");
            (codeSujet, dateSujet) = (codeSurvenuSaisi, dateSaisie);
        }
        if (codeSujet is not null && dateSujet is { } dateDuSujet)
        {
            var champCodeSujet = clefCodeSujet.Split(" › ")[^1];
            if (await DepotsPcV2.CodeAsync(geste, codeSujet, ct, avecDepot: false) is not { } codeLu)
                return Rouge(clefCodeSujet, DepotsPcV2.CodeNonPropose(codeSujet));
            // L'annonce d'un évènement de PRÉVENTION aussi (lot 30, 09/12/2026) : MetierBODACCVisible la retient (OPE_EVENEMENT.cs:582), sans
            // cessation ni contrôle d'extériorité (DepotsPcV2.AnnonceAsync, prevention).
            var (annonce, refusAnnonce) = await DepotsPcV2.AnnonceAsync(geste, new DepotsPcV2.Pc(p.Id, p.Numero, p.Nom, p.AuForfait, p.IdClient),
                codeLu, SectionEvenements, champCodeSujet, ct, prevention: !p.Pc);
            if (refusAnnonce is not null) return refusAnnonce;
            annonceSurvenu = annonce;
            // LE CASIER JUDICIAIRE de l'évènement (lot 30b du 09/12/2026, CasierEvenementPcV2.cs) : un code « avec casier judiciaire » sur une PC non
            // extérieure ou une prévention crée le casier de l'évènement (MetierCasierJudiciaireVisible, OPE_EVENEMENT.cs:606-617 ; GestionMentions
            // :1111-1115), proposé, saisi et contrôlé ici, avant toute écriture.
            // LA PUBLICITÉ JAL de l'évènement (MetierPubliciteVisible, OPE_EVENEMENT.cs:592-603 : R_CODEEVEPRO_AVEC_PUB_RESSORT « 1 ») : écrite par
            // OPE_PUBLICITE dans RIG v2.
            // Lot 38 du plan-9ec7f16d (25/12/2026) : elle se prepare ici, comme au depot d'un evenement (journal actif, type JAL du code, texte) ; enregistree, jamais envoyee par ce geste.
            var (publicite, refusPublicite) = await DepotsPcV2.PubliciteJalAsync(geste, new DepotsPcV2.Pc(p.Id, p.Numero, p.Nom, p.AuForfait, p.IdClient), codeLu, surPrevention: !p.Pc,
                dateDuSujet, SectionEvenements, (geste.Valeur(SectionEvenements, DepotsPcV2.ChampJournal) ?? "").Trim(), (geste.Valeur(SectionEvenements, DepotsPcV2.ChampTexteJal) ?? "").Trim(), ct);
            if (refusPublicite is not null) return refusPublicite;
            publiciteSurvenu = publicite;
            auteurSurvenu = (geste.Valeur(SectionEvenements, ChampAuteurSurvenu) ?? "").Trim();
            if (auteurSurvenu.Length > 128) return Rouge(ClefAuteur, $"« {ChampAuteurSurvenu} » : 128 caractères au plus ({auteurSurvenu.Length} saisis).");
            texteSurvenu = (geste.Valeur(SectionEvenements, ChampTexteSurvenu) ?? "").Trim();
            var (pieceLue, champPiece, refusPiece) = await DepotsInstanceV2.PieceAsync(geste, (geste.Valeur(SectionEvenements, DepotsInstanceV2.ChampPiece) ?? "").Trim(),
                (geste.Valeur(SectionEvenements, DepotsInstanceV2.ChampDestinatairesPiece) ?? "").Trim(), () => ListeDestinatairesAsync(geste, p, ct), $"de {p.EnMots}", ct);
            if (refusPiece is not null) return Rouge(GesteEcran.Cle(SectionEvenements, champPiece!), refusPiece);
            pieceSurvenu = pieceLue;
            var (choisis, refusChoix) = await DepotsInstanceV2.ChoisisAsync((geste.Valeur(SectionEvenements, DepotsInstanceV2.ChampDestinatairesEditions) ?? "").Trim(), () => ListeDestinatairesAsync(geste, p, ct), $"de {p.EnMots}");
            if (refusChoix is not null) return Rouge(GesteEcran.Cle(SectionEvenements, DepotsInstanceV2.ChampDestinatairesEditions), refusChoix);
            choisisSurvenu = choisis;
            // LE TEXTE NARRATIF, LA MENTION D'OFFICE ET L'ENVOI BANQUE DE FRANCE de l'evenement (OPE_EVENEMENT.cs:1803-1816, :1871-1955), comme le depot d'un evenement PC : poses en attente,
            // rien ne part. Mesure : 370 des 14 328 demandes MPC de RIG_DEV depuis 2025 (7CIA, 1LJ, 4PPO, 1RJSUPPRCS...). Lot 38 du plan-9ec7f16d.
            var texteMention = (geste.Valeur(SectionEvenements, MentionsOfficeV2.ChampTexte) ?? "").Trim();
            if (p.Pc)
            {
                pcMof = await MentionsOfficeV2.PcAsync(geste, p.Id, ct);
                if (pcMof is not null)
                {
                    var (mention, refusMention) = await MentionsOfficeV2.PreparerAsync(geste, pcMof, codeLu.Code, dateDuSujet, texteMention, SectionEvenements, ct);
                    if (refusMention is not null) return refusMention;
                    mentionSurvenu = mention;
                }
            }
            else if (texteMention.Length > 0)
                return Rouge(GesteEcran.Cle(SectionEvenements, MentionsOfficeV2.ChampTexte), $"Une prévention n'a pas de mention d'office : videz « {MentionsOfficeV2.ChampTexte} ».");
            if (await AvecCasierAsync(geste, p, codeLu.Code, ct))
            {
                var (casier, refusCasier) = await CasierEvenementPcV2.PreparerAsync(geste, p, codeLu.Code, ct);
                if (refusCasier is not null) return refusCasier;
                casierSurvenu = casier;
            }
            // LE DÉPÔT de l'évènement ajouté (OPE_DEPOT, lot 30 du 09/12/2026) : un code « avec dépôt PC » sur un évènement survenu neuf rend le dépôt
            // visible et obligatoire (MetierDepotVisible, OPE_EVENEMENT.cs:568-575, PC comme prévention). Sa catégorie : celle du code, sinon celle
            // que l'agent choisit (OPE_DEPOT.cs:174-183, DepotsPcV2.CategorieAsync) ; sa date : celle de l'évènement (un dépôt neuf la suit,
            // :192-193), jamais après aujourd'hui (ULTDateDepot, DateControl.InfOrEqualTodayDate, :159-160) ; son numéro : la série de sa catégorie
            // (:216-223), tiré à l'écriture ; son certificat (DEPOT_PC, DEPOT_PRV sur une prévention : :238-276, DepotsPcV2.CertificatPrevuAsync) et
            // le déposant de sa pièce numérisée (DepotsPcV2.DeposantAsync). Tout est contrôlé ici, avant toute écriture.
            if (codeLu.AvecDepot)
            {
                var (codeDepot, refusCategorie) = await DepotsPcV2.CategorieAsync(geste, codeLu, geste.Valeur(SectionEvenements, DepotsPcV2.ChampCategorie), ct);
                if (codeDepot is null) return Rouge(ClefCategorieDepot, refusCategorie!);
                if (codeDepot.SerieDepot is null)
                    return Rouge(ClefCategorieDepot, $"La catégorie de dépôt « {codeDepot.Categorie} » du code « {codeDepot.Code} » n'a pas de série de numéros dans la base du greffe.");
                if (dateDuSujet.Date > geste.Maintenant.Date)
                    return Rouge(clefDateSujet, $"Le code {codeDepot.Code} dépose l'évènement à sa date : la date du dépôt ne peut pas être postérieure à aujourd'hui ({dateDuSujet:dd/MM/yyyy}).");
                var (certificat, refusCertificat) = await DepotsPcV2.CertificatPrevuAsync(geste, SectionEvenements, codeDepot, ct,
                    p.Pc ? DepotsPcV2.ParametreCertificat : DepotsPcV2.ParametreCertificatPrevention, demande: saisies.Contains(ClefDestinatairesCertificat));
                if (refusCertificat is not null) return refusCertificat;
                // « Aucun » : l'agent retire le certificat du tableau des editions, meme celui qu'une piece numerisee impose (RIG_DEV : 75 des 106 CONVOC_LJ).
                var sansDestinataire = (geste.Valeur(SectionEvenements, DepotsInstanceV2.ChampDestinatairesCertificat) ?? "").Trim().Equals(DepotsInstanceV2.AucunDestinataire, StringComparison.OrdinalIgnoreCase);
                if (sansDestinataire) certificat = null;
                DepotsPcV2.Deposant? deposant = null;
                if ((geste.Valeur(SectionEvenements, DepotsPcV2.ChampDeposant) ?? "").Trim() is { Length: > 0 } saisieDeposant)
                {
                    // Les organes en mission sur la PC ou la prévention (GERER_PC) : ceux que la même saisie ajoute passent par OrganesEtapePcV2.
                    var (d, refusDeposant) = await DepotsPcV2.DeposantAsync(geste, p.Pc ? "PRCLL" : "PREVE", p.Id, codeDepot, saisieDeposant,
                        new DepotsPcV2.OrganesDuDepot([], []), ct);
                    if (d is null) return Rouge(ClefDeposant, refusDeposant!);
                    if (certificat is null)
                        return Rouge(ClefSansCertificat, $"Le déposant {d.Fonction} {d.Abrege} reçoit le certificat de dépôt : décochez « {DepotsPcV2.ChampSansCertificat} ».");
                    deposant = d;
                }
                IReadOnlyList<EditionsEvenementV2.Destinataire> destinataires = [];
                if ((geste.Valeur(SectionEvenements, DepotsInstanceV2.ChampDestinatairesCertificat) ?? "").Trim() is { Length: > 0 } saisieDestinataires && !sansDestinataire)
                {
                    if (certificat is null || deposant is not null)
                        return Rouge(ClefDestinatairesCertificat, certificat is null ? "Sans certificat de dépôt, personne ne le reçoit : videz ce champ."
                            : $"Le certificat va au déposant de la pièce numérisée : videz « {DepotsPcV2.ChampDeposant} », ou ce champ.");
                    var (retenus, refusDestinataires) = DepotsInstanceV2.Retenir(await ListeDestinatairesAsync(geste, p, ct), saisieDestinataires, $"de {p.EnMots}");
                    if (retenus is null) return Rouge(ClefDestinatairesCertificat, refusDestinataires!);
                    destinataires = retenus;
                }
                depotSurvenu = new DepotPrevu(codeDepot, dateDuSujet.Date, certificat, deposant, destinataires);
                codeLu = codeDepot;
            }
            else if (new[] { ClefCategorieDepot, ClefSansCertificat, ClefDeposant, ClefDestinatairesCertificat }.FirstOrDefault(saisies.Contains) is { } champDepot)
                return Rouge(champDepot, $"Le code {codeLu.Code} n'a pas de dépôt PC (R_CODEEVEPRO_AVEC_DEPOT_PC) : videz « {champDepot.Split(" › ")[^1]} ».");
            codeSurvenu = codeLu;
            dateSurvenu = dateDuSujet;
        }
        else if (SuitesSurvenu.FirstOrDefault(saisies.Contains) is { } suiteSeule)
            return Rouge(suiteSeule, $"« {suiteSeule.Split(" › ")[^1]} » suit l'ajout d'un évènement survenu : saisissez son code et sa date, ou videz ce champ.");
        else if (new[] { ClefCategorieDepot, ClefSansCertificat, ClefDeposant }.FirstOrDefault(saisies.Contains) is { } champDepotSeul)
            return Rouge(champDepotSeul, $"Le dépôt suit l'ajout d'un évènement survenu : saisissez son code et sa date, ou videz « {champDepotSeul.Split(" › ")[^1]} ».");
        // Un casier saisi sans évènement qui en crée un (OPE_CASIER_JUDICIAIRE n'existe que sur un tel évènement) : le champ en rouge.
        // fix-ok: cause mesurée au banc du 09/12/2026 (bloc 28 de Apres/PROC_MPC.gestes, refusé à tort) -- ce contrôle, inséré entre le « if » du survenu
        // et son « else if » du dépôt seul, rattachait ce dernier au casier : un dépôt saisi AVEC son évènement était refusé.
        if (casierSurvenu is null && CasierEvenementPcV2.PremierSaisi(geste) is { } champCasier)
            return Rouge(GesteEcran.Cle(CasierEvenementPcV2.Section, champCasier), $"« {champCasier} » : le casier judiciaire suit un évènement survenu dont le code " +
                         "le crée (R_CODEEVEPRO_AVEC_CASIER_JUDICIAIRE, sur une PC non extérieure ou une prévention). Saisissez cet évènement, ou videz ce champ.");
        var aVenir = new List<(DepotsPcV2.CodeAvecDepot Code, DateTime Maxi)>();
        foreach (var ligne in DepotsPcV2.Lignes(geste.Valeur(SectionEvenements, ChampEvenementsAVenir) ?? ""))
        {
            var (codeAVenir, maxi, refusAVenir) = await DepotsPcV2.LigneEvenementAsync(geste, ligne, ct);
            if (refusAVenir is not null) return Rouge(ClefAVenir, refusAVenir);
            aVenir.Add((codeAVenir!, maxi!.Value));
        }

        // 4 bis bis bis. La réédition d'un survenu enregistré (lot 30b du 09/12/2026, ULTCheckBReEditions) : le certificat de son dépôt, que la case coche
        //    (OPE_EVENEMENT.cs:1263-1271 ; OPE_DEPOT.cs:236-258), se prépare ici : son paramètre, son dépôt (un seul), son déposant.
        ReeditionPrevue? reedition = null;
        if (evenementPrevu is { Reediter: true } aReediter)
        {
            var (prevue, refusReedition) = await ReeditionAsync(geste, p, aReediter.Cible, ct);
            if (refusReedition is not null) return Rouge(ClefReediter, refusReedition);
            reedition = prevue;
        }

        // 4 bis ter. Le courrier judiciaire (lot 30 du 09/12/2026, CourrierJudiciairePcV2.cs ; RIG v2 : ETP_COURRIER_RECLAMATION) : le modèle, son
        //    paramètre d'édition et son destinataire, contrôlés ici, avant toute écriture.
        var courriersPrevus = new List<CourrierJudiciairePcV2.CourrierPrevu>();
        foreach (var ligne in CourrierJudiciairePcV2.Lignes(geste))
        {
            var (courrierPrevu, refusCourrier) = await CourrierJudiciairePcV2.PreparerAsync(geste, p, ct, ligne);
            if (refusCourrier is not null) return refusCourrier;
            if (courrierPrevu is not null) courriersPrevus.Add(courrierPrevu);
        }

        // Les autres evenements survenus du meme enregistrement (AutresEvenementsPcV2, lot 38 du plan-9ec7f16d).
        var pcDesAutres = new DepotsPcV2.Pc(p.Id, p.Numero, p.Nom, p.AuForfait, p.IdClient);
        var (autresEvenements, refusAutresEvenements) = await AutresEvenementsPcV2.PreparerAsync(geste, SectionEvenements, AutresEvenementsPcV2.Champ, pcDesAutres, !p.Pc,
            geste.Valeur(SectionEvenements, AutresEvenementsPcV2.Champ), () => ListeDestinatairesAsync(geste, p, ct), $"de {p.EnMots}", ct);
        if (autresEvenements is null) return refusAutresEvenements!;

        // 4 bis quater. Les pieces deja archivees de la procedure et de ses instances, a envoyer avec la modification (PiecesAffaireV2.cs, lot 38 du plan-9ec7f16d).
        var (pieces, refusPieces) = await PiecesAffaireV2.PreparerAsync(geste, new(null, p.Pc ? p.Id : null, p.Pc ? null : p.Id), () => ListeDestinatairesAsync(geste, p, ct), $"de {p.EnMots}", ct);
        if (pieces is null) return refusPieces!;

        // 4 ter. La note (lot 30), une a la fois, comme l'instance : sans n°, elle s'ajoute a la suite (NoteProcedure.Sauve, NOTE_PROCEDURE.cs:120) ;
        //    avec son n°, elle se modifie ou se supprime (OPE_NOTE.cs:108-150). Controlee ici, avant toute ecriture (PreparerNote).
        var notesExistantes = await NotesProcedureAsync(geste.Base, geste.Transaction, p, ct);
        var (notePrevue, refusNote) = PreparerNote(geste, p, notesExistantes);
        if (refusNote is not null) return refusNote;

        // 4 quater. Les chiffres economiques (lot 30, ETP_CHIFFRES_PC) : controles ici, avant toute ecriture ; seules les colonnes qui changent partent.
        var (chiffresPrevus, refusChiffres) = PreparerChiffres(geste, await ChiffresAsync(geste.Base, geste.Transaction, p, ct));
        // La liste « Autre chiffre » (lot 48 du 10/12/2026, AutresChiffresPcV2.cs ; OPE_AUTRE_CHIFFRE) : un autre chiffre ajouté, modifié ou supprimé.
        var autresChiffresLus = await AutresChiffresPcV2.LireAsync(geste.Base, geste.Transaction, p, ct);
        var (autreChiffrePrevu, refusAutreChiffre) = refusChiffres is null ? await AutresChiffresPcV2.PreparerAsync(geste, p, autresChiffresLus, ct) : (null, null);
        if (refusAutreChiffre is not null) return refusAutreChiffre;
        if (refusChiffres is not null) return refusChiffres;

        // 4 quater bis. Les dirigeants (lot 48 du 10/12/2026, DirigeantsPcV2.cs ; RIG v2 : ETP_DIRIGEANTS_PC) : le dirigeant coché réécrit ou supprimé, des
        //    dirigeants ajoutés. Contrôlés ici, avant toute écriture.
        var (dirigeantsPrevus, refusDirigeants) = await DirigeantsPcV2.PreparerAsync(geste, p, await DirigeantsPcV2.LireAsync(geste.Base, geste.Transaction, p, ct), ct);
        if (refusDirigeants is not null) return refusDirigeants;

        // 4 quinquies. Les éléments d'actif (lot 30) : une ligne à la fois, par son n° (ElementsActifsPcV2.cs, ETP_ELEMENTS_ACTIFS).
        var elementsLus = await ElementsActifsPcV2.LireAsync(geste.Base, geste.Transaction, p, ct);
        var (elementPrevu, refusElement) = ElementsActifsPcV2.Preparer(geste, p, elementsLus);
        if (refusElement is not null) return refusElement;

        // 4 sexies. Les organes (lot 30) : la grille de RIG v2 (DepotsPcV2.OrganesAsync) : un ajout « FONCTION ABREGE [MISSION] » par ligne, une fin
        //    de mission « FONCTION ABREGE » par ligne, controles AVANT toute ecriture. La date saisie vaut debut (ajout) et fin (fin de mission).
        DepotsPcV2.OrganesDuDepot? organesPrevus = null;
        DateTime? dateMission = null;
        var ajoutsOrganes = (geste.Valeur(OrganesEtapePcV2.Section, OrganesEtapePcV2.ChampAjouter) ?? "").Trim();
        var finsOrganes = (geste.Valeur(OrganesEtapePcV2.Section, OrganesEtapePcV2.ChampTerminer) ?? "").Trim();
        if (ajoutsOrganes.Length + finsOrganes.Length > 0)
        {
            var cleDateMission = GesteEcran.Cle(OrganesEtapePcV2.Section, OrganesEtapePcV2.ChampDate);
            var texteDateMission = (geste.Valeur(OrganesEtapePcV2.Section, OrganesEtapePcV2.ChampDate) ?? "").Trim();
            if (texteDateMission.Length == 0)
                return Rouge(cleDateMission, "« Date de la mission » : saisissez la date de la mission (son début pour un ajout, sa fin pour une fin de mission).");
            if (!DateTime.TryParseExact(texteDateMission, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dateMissionLue))
                return Rouge(cleDateMission, $"« {OrganesEtapePcV2.ChampDate} » : date illisible ({texteDateMission}).");
            var cleAjout = GesteEcran.Cle(OrganesEtapePcV2.Section, OrganesEtapePcV2.ChampAjouter);
            var (organesLus, refusOrganes, champOrganes) = await DepotsPcV2.OrganesAsync(geste, p.Pc ? "PRCLL" : "PREVE", p.Id, ajoutsOrganes, finsOrganes,
                cleAjout, GesteEcran.Cle(OrganesEtapePcV2.Section, OrganesEtapePcV2.ChampTerminer), ct);
            if (refusOrganes is not null) return Rouge(champOrganes ?? cleAjout, refusOrganes);
            organesPrevus = organesLus;
            dateMission = dateMissionLue;
        }

        // 4 sexies bis. La modification ou la suppression d'un organe déjà saisi (lot 30 du 07/12/2026) : son n° est son rang dans le tableau de la fiche
        //    (OrganesEtapePcV2.LireAsync), contrôlé AVANT toute écriture. Une ligne qui se modifie ou se supprime ne prend pas fin dans le même geste.
        var organesEtape = await OrganesEtapePcV2.LireAsync(geste.Base, geste.Transaction, p, ct);
        var (modification, refusModification) = await OrganesEtapePcV2.PreparerModificationAsync(geste, p, organesEtape, ct);
        if (refusModification is not null) return refusModification;
        if (modification is not null && organesPrevus is not null
            && organesPrevus.Fins.Any(f => f.Organe.Juge == modification.Cible.Juge && f.IdLigne == modification.Cible.Id))
            return Rouge(GesteEcran.Cle(OrganesEtapePcV2.Section, OrganesEtapePcV2.ChampTerminer),
                $"« {modification.Cible.Fonction} {modification.Cible.Abrege} » se modifie ou se supprime dans ce geste : terminez sa mission " +
                "dans un autre geste, ou retirez la modification.");

        // 4 sexies ter. L'intervenant de la PC (lot 30, 07/12/2026) : un ajout depuis le répertoire (abrégé et fonction), une fonction modifiée, ou un
        //    intervenant supprimé (IntervenantsPcV2.cs ; RIG v2 : OPE_INTERVENANT_PC.cs:569-606, :658). Lu et contrôlé AVANT toute écriture.
        var intervenantsLus = await IntervenantsPcV2.LireAsync(geste.Base, geste.Transaction, p, ct);
        var (intervenantsPrevus, refusIntervenants) = await IntervenantsPcV2.PreparerAsync(geste, p, intervenantsLus, ct);
        if (refusIntervenants is not null) return refusIntervenants;

        // 4 septies. Les informations de diffusion de la PC (lot 30) : non diffusable, informations complémentaires (Minitel), nom du débiteur principal
        //    (DiffusionPcV2.cs ; RIG v2 : OPE_PROCEDURE_COLLECTIVE.cs:179-205). Contrôlées ici ; une prévention ne les porte pas.
        var (diffusion, refusDiffusion) = DiffusionPcV2.Preparer(geste, p);
        if (refusDiffusion is not null) return refusDiffusion;

        // 4 octies. Les autres champs de l'étape PC (lot 30 du 08/12/2026) : nom de l'affaire, régimes, catégorie juridique, registre des métiers, juridiction
        //    extérieure, TCS, insolvabilité, patrimoine EI, TAE (ChampsPcV2.cs ; RIG v2 : OPE_PROCEDURE_COLLECTIVE.cs). Contrôlés ici, sur la PC à ses
        //    dates nouvelles (un régime se saisit sur une PC que la saisie ouvre) ; une prévention ne les porte pas.
        var (champsPc, refusChampsPc) = await ChampsPcV2.PreparerAsync(geste, p, await ChampsPcV2.LireAsync(geste.Base, geste.Transaction, p, ct), ct);
        if (refusChampsPc is not null) return refusChampsPc;

        // 4 nonies. L'historique d'état de la PC (lot 30 du 08/12/2026, SuitePcV2.cs ; OPE_ETAT_HISTO_PC.cs:85-124) : un état ajouté (date et état
        //    obligatoires), un état supprimé par son n° dans le tableau. Contrôlés ici ; une prévention n'en a pas.
        var (histoPrevu, refusHisto) = await SuitePcV2.PreparerHistoAsync(geste, p, await SuitePcV2.LireHistoAsync(geste.Base, geste.Transaction, p, ct), ct);
        if (refusHisto is not null) return refusHisto;

        // fix-ok: la condition « aucun champ » ne comptait pas l'intervenant préparé (banc : bloc 72 refusé « Aucun champ n'est modifié »).
        // fix-ok: ni le courrier judiciaire (lot 30 du 09/12/2026, cause mesurée au banc : Apres/PROC_MPC blocs 29 novies à undecies refusés « Aucun champ »).
        if (avantDate == date && facturees.Count == 0 && codeSurvenu is null && aVenir.Count == 0 && notePrevue is null && chiffresPrevus is null
            && elementPrevu is null && organesPrevus is null && modification is null && diffusion is null && intervenantsPrevus is null && etablissementPrevu is null
            && !ouvertureChange && !forfaitChange && autresDatesChangees.Count == 0 && champsPc is null && suitePrevue is null && histoPrevu is null
            && evenementPrevu is null && courriersPrevus.Count == 0 && pieces.Count == 0 && autresEvenements.Count == 0 && autreChiffrePrevu is null && dirigeantsPrevus is null && notifAcceptee is null)
            // fix-ok: la condition « aucun champ » ne comptait ni l'ouverture ni le forfait recalcule (banc : 1316107, « Aucun champ » sur un forfait decoche).
            return IssueGeste.Refuser($"Aucun champ n'est modifié : {p.EnMots} garde ses valeurs.");

        // 5. Une modification facturee ou tarifee porte ses articles : RIG v2 refuse une facture sans article (OPE_FACTURE_ARTICLES.cs:110).
        var articlesSaisis = (geste.Valeur(FacturationV2.Etape, FacturationV2.ChampArticles) ?? "").Trim().Length > 0;
        var rienAFacturer = geste.Valeur(FacturationV2.Etape, FacturationV2.ChampRienAFacturer) == FormeLigne.Case(true);
        if (rienAFacturer && articlesSaisis)
            return Rouge(ClefRienAFacturer, $"« {FacturationV2.ChampRienAFacturer} » est cochée et des articles sont saisis : videz l'un ou l'autre.");
        if (p.Facturable && !articlesSaisis && !rienAFacturer)
            return Rouge(ClefArticles, "Aucun article facturé : cette modification passe au compte de la PC. Saisissez ses articles, " +
                                       $"un par ligne (« 26-42 » ou « 801 x 2 »), ou cochez « {FacturationV2.ChampRienAFacturer} ».");
        var impressionSaisie = (geste.Valeur(FacturationV2.Etape, FacturationV2.ChampImpressionFacture) ?? "").Trim();
        if (impressionSaisie.Length > 0 && (impressionSaisie is not (FacturationV2.ImprimerFacture or FacturationV2.NePasImprimerFacture) || rienAFacturer || tarifer))
            return Rouge(GesteEcran.Cle(FacturationV2.Etape, FacturationV2.ChampImpressionFacture),
                $"« {FacturationV2.ChampImpressionFacture} » : « {FacturationV2.ImprimerFacture} » ou « {FacturationV2.NePasImprimerFacture} », pour une modification facturée.");

        // 5 bis. Le tiers payeur de la FACTURE, saisi comme RIG v2 (combo « Tiers-payeur », OPE_FACTURE_INFOS.cs:53-70) : un abrege de payeur
        //    PRINCIPAL du greffe (ULT_COMBO_PAYEUR.cs:16), ou « DEBITEUR » (valeur 0 du combo : la facture n'a pas de payeur). Resolu AVANT toute
        //    ecriture : un refus n'ecrit rien. Une tarification n'a pas de facture : le champ y est refuse, il ne s'y appliquerait pas.
        int? payeurFacture = null;
        var tiersSaisi = (geste.Valeur(FacturationV2.Etape, ChampTiersPayeurFacture) ?? "").Trim();
        if (tiersSaisi.Length > 0)
        {
            if (tarifer)
                return Rouge(ClefTiersPayeurFacture, "Une tarification n'a pas de facture : ce tiers payeur ne s'applique qu'à une facture. Videz-le.");
            if (tiersSaisi is "DEBITEUR" or "* DEBITEUR *") payeurFacture = 0;
            else
            {
                var principaux = new List<int>();
                await using (var r = await geste.LireAsync("SELECT TOP (2) PYEUR_ID_PYEUR FROM v2.PAYEUR WHERE PYEUR_IS_PRINCIPAL = 1 AND PYEUR_ABREGE = @a ORDER BY PYEUR_ID_PYEUR",
                                 ct, new SqlParameter("@a", tiersSaisi)))
                    while (await r.ReadAsync(ct)) principaux.Add(r.GetInt32(0));
                if (principaux.Count == 0)
                    return Rouge(ClefTiersPayeurFacture, $"« {tiersSaisi} » n'est pas un tiers payeur principal du greffe : choisissez-en un dans la liste, ou laissez vide pour celui de la PC.");
                if (principaux.Count > 1)
                    return Rouge(ClefTiersPayeurFacture, $"« {tiersSaisi} » désigne plusieurs tiers payeurs principaux du greffe : leur abrégé doit être unique.");
                payeurFacture = principaux[0];
            }
        }

        // 6. La facture (ou la tarification) preparee AVANT toute ecriture (comme DepotsPcV2.PreparerFactureAsync) : le client propose
        //    est le compte de la PC (PROC_MPC.cs:474-478), la date de reference celle de la PC (DateReferenceFacturation). Les articles sont
        //    ceux que l'agent saisit : RIG v2 n'en calcule pas pour une modification (PROC_MPC.cs:550, DoGenererLesArticles, sans effet).
        FacturationV2.Preparation? preparation = null;
        if (p.Facturable && !rienAFacturer)
        {
            var contexte = await DepotsPcV2.ContexteAsync(geste, new DepotsPcV2.Pc(p.Id, p.Numero, p.Nom, p.AuForfait, p.IdClient), ct);
            var (prepare, refusFacture) = await FacturationV2.PreparerAsync(geste, null, CodeProcessus, [], contexte.DateReference, inpi: false, ct,
                clientParDefaut: p.IdClient);
            if (prepare is null) return refusFacture!;
            preparation = prepare;
        }

        // L'edition « Facture » : ses parametres (LOT2_FACTURE) lus AVANT toute ecriture, comme le DCA (EditionsRcsV2.ParametresAsync).
        IReadOnlyDictionary<string, EditionsRcsV2.ParametreLu>? parametresFacture = null;
        if (preparation is not null && !tarifer)
        {
            var (lus, refusEdition) = await EditionsRcsV2.ParametresAsync(geste, EditionsRcsV2.Retenues(geste, [EditionFacture(0, p, null, true)]), ct);
            if (lus is null) return refusEdition!;
            parametresFacture = lus;
        }

        var parametres = new List<SqlParameter>
        {
            new("@id", p.Id), new("@maintenant", geste.Maintenant), new("@date", (object?)date ?? DBNull.Value),
        };
        var avant = new Dictionary<string, string>(StringComparer.Ordinal) { [p.ChampModifiable] = FormeLigne.DateFiche(avantDate) };
        var apres = new Dictionary<string, string>(StringComparer.Ordinal) { [p.ChampModifiable] = FormeLigne.DateFiche(date) };
        if (ouvertureChange) { avant[ChampOuverture] = FormeLigne.DateFiche(pAvant.Ouverture); apres[ChampOuverture] = FormeLigne.DateFiche(p.Ouverture); }
        if (forfaitChange) { avant[ChampForfait] = FormeLigne.Case(pAvant.AuForfait); apres[ChampForfait] = FormeLigne.Case(p.AuForfait); }
        DateTime? DatePc(ProcedureLue x, string libelle) => libelle == ChampsPcV2.ChampSauvegarde ? x.Sauvegarde
            : libelle == ChampsPcV2.ChampRetablissement ? x.RetablissementProfessionnel : x.SortieDeCrise;
        foreach (var libelle in autresDatesChangees)
        {
            avant[libelle] = FormeLigne.DateFiche(DatePc(pAvant, libelle));
            apres[libelle] = FormeLigne.DateFiche(DatePc(p, libelle));
        }
        async Task EcrireSuiteAsync(SuitePcV2.SuitePrevue suite)
        {
            await SuitePcV2.EcrireAsync(geste, p, suite, ct);
            foreach (var (libelle, valeur) in suite.Avant) avant[libelle] = valeur;
            foreach (var (libelle, valeur) in suite.Apres) apres[libelle] = valeur;
        }
        void TracerMots(MotsDirecteursV2.MotsEcrits m)
        {
            if (m.Avant == m.Apres) return;
            avant["Mots directeurs"] = m.Avant ?? "";
            apres["Mots directeurs"] = m.Apres;
        }
        // Les établissements (lot 30 ; lot 48 du 10/12/2026 : l'ajout et l'adresse recopiée), écrits AVANT la PC ou la prévention : leur sauvegarde
        // les recompte (PRCLL_NOMBRE_ETABLISSEMENT, ProcedureCollective.Sauve :3005, plus bas) et l'adresse suit celle de l'établissement d'ordre 1.
        (List<TraceGeste> Traces, string Message)? etablissementEcrit = etablissementPrevu is { } prevuEtablissement
            ? await EtablissementsPcV2.EcrireAsync(geste, p, prevuEtablissement, ct) : null;
        CreationV2.DemandeCreee? demande = null;
        // La demande de la modification (DMND_CODE_PROSS « MPC », « MODPR » pour une prévention : les deux modes de PROC_MPC), validée et rattachée
        // à la PC ou à la prévention (DOSSIER_DEMANDE 2P ou 2R), créée une seule fois : pour la facture ou la tarification, et pour une édition du
        // geste (le certificat de dépôt et les éditions d'un évènement ajouté, lot 30 du 09/12/2026), et de toute façon avant la fin (lot 38 du plan-9ec7f16d) : RIG v2 en pose toujours une.
        async Task<(CreationV2.DemandeCreee? Demande, string? Refus)> DemandeAsync()
        {
            if (demande is not null) return (demande, null);
            var (cree, refus) = await CreationV2.CreerDemandeAvecArriveeAsync(geste, p.Pc ? CodeProcessus : CodeProcessusPrevention, "V", ct);
            if (cree is null) return (null, refus);
            await CreationV2.RattacherAsync(geste, cree, p.Nom, p.Numero, p.Numero, p.Pc ? SequenceurPc : SequenceurPrevention,
                p.Id.ToString(CultureInfo.InvariantCulture), ct);
            if (instanceDeTravail is { } travail)
            {
                // L'instance de travail : son nom des parties, son role, « role repertoire » et la procedure (deux fois pour une PC, comme EcrivainInstanceJudiciaire), son lien 2J.
                var repertoire = await RelancesRsurv.Scalaire(geste, "SELECT INSTN_NUM_REP_GENERAL FROM v2.INSTANCE WHERE INSTN_ID_INSTN = @i", ct, new SqlParameter("@i", travail.Id)) as string ?? "";
                await CreationV2.RattacherAsync(geste, cree, await SauvegardeInstanceV2.NomDesPartiesAsync(geste, travail.Id, ct) ?? travail.Nom, travail.Choix,
                    $"{travail.Choix} {repertoire.Trim()} {p.Numero}{(p.Pc ? " " + p.Numero : "")}", VerrouDemandeV2.SequenceurInstance, travail.Id.ToString(CultureInfo.InvariantCulture), ct);
            }
            demande = cree;
            return (cree, null);
        }
        string? messageFacture = null;
        var tracesFacture = new List<TraceGeste>();
        if (p.Pc)
        {
            // La cessation des paiements n'entre ni dans l'etat ni dans le type : les recalculer suit RIG v2, qui les corrige a
            // chaque sauvegarde.
            var etat = EtatPc(p);
            var type = TypePc(p);
            if (etat != (p.EtatPc ?? "")) { avant["État PC"] = p.EtatPc ?? ""; apres["État PC"] = etat; }
            if (type != (p.TypePc ?? "")) { avant["Type PC"] = p.TypePc ?? ""; apres["Type PC"] = type; }
            parametres.Add(new SqlParameter("@etat", etat));
            parametres.Add(new SqlParameter("@type", type));
            parametres.Add(new SqlParameter("@ouvChange", ouvertureChange ? 1 : 0));
            parametres.Add(new SqlParameter("@ouv", (object?)p.Ouverture ?? DBNull.Value));
            parametres.Add(new SqlParameter("@forfChange", forfaitChange ? 1 : 0));
            parametres.Add(new SqlParameter("@forf", p.AuForfait));
            parametres.Add(new SqlParameter("@sauvChange", autresDatesChangees.Contains(ChampsPcV2.ChampSauvegarde) ? 1 : 0));
            parametres.Add(new SqlParameter("@sauv", (object?)p.Sauvegarde ?? DBNull.Value));
            parametres.Add(new SqlParameter("@retablChange", autresDatesChangees.Contains(ChampsPcV2.ChampRetablissement) ? 1 : 0));
            parametres.Add(new SqlParameter("@retabl", (object?)p.RetablissementProfessionnel ?? DBNull.Value));
            parametres.Add(new SqlParameter("@crisChange", autresDatesChangees.Contains(ChampsPcV2.ChampSortieCrise) ? 1 : 0));
            parametres.Add(new SqlParameter("@cris", (object?)p.SortieDeCrise ?? DBNull.Value));
            var touchees = await geste.EcrireAsync("""
                UPDATE v2.PROCEDURE_COLLECTIVE SET
                    PRCLL_DATE_CESS_PAIEMENT = @date,
                    PRCLL_DATE_OUVERTURE = CASE WHEN @ouvChange = 1 THEN @ouv ELSE PRCLL_DATE_OUVERTURE END,
                    PRCLL_DATE_SAUVEGARDE = CASE WHEN @sauvChange = 1 THEN @sauv ELSE PRCLL_DATE_SAUVEGARDE END,
                    PRCLL_DATE_RETABL_PROF = CASE WHEN @retablChange = 1 THEN @retabl ELSE PRCLL_DATE_RETABL_PROF END,
                    PRCLL_DATE_TRAITEMENT_SORTIE_CRISE = CASE WHEN @crisChange = 1 THEN @cris ELSE PRCLL_DATE_TRAITEMENT_SORTIE_CRISE END,
                    PRCLL_FORFAIT_FACTURE = CASE WHEN @forfChange = 1 THEN @forf ELSE PRCLL_FORFAIT_FACTURE END,
                    PRCLL_DEPARTEMENT_RM = CASE WHEN PRCLL_INSCRIT_REGISTRE_METIER = 1 THEN PRCLL_DEPARTEMENT_RM END,
                    PRCLL_NUM_RM = CASE WHEN PRCLL_INSCRIT_REGISTRE_METIER = 1 THEN PRCLL_NUM_RM END,
                    PRCLL_RM_DEPENDANT = CASE WHEN PRCLL_INSCRIT_REGISTRE_METIER = 1 THEN PRCLL_RM_DEPENDANT END,
                    PRCLL_JURIDICTION_EXTERIEURE = CASE WHEN PRCLL_EXTERIEUR = 1 THEN PRCLL_JURIDICTION_EXTERIEURE END,
                    PRCLL_ETAT_PC = @etat, PRCLL_TYPE_PC = @type,
                    PRCLL_COMPTEUR_MAJ = ISNULL(PRCLL_COMPTEUR_MAJ, 0) + 1, PRCLL_DATE_MAJ = @maintenant,
                    PRCLL_ETAT_INFO = CASE WHEN PRCLL_ETAT_INFO IN ('1', '2') THEN PRCLL_ETAT_INFO
                                           WHEN PRCLL_ETAT_INFO IN ('3', '4', '5', '6') THEN '2' ELSE '1' END
                WHERE PRCLL_ID_PRCLL = @id
                """, ct, [.. parametres]);
            if (touchees != 1) throw new InvalidOperationException($"PC {p.Id} : {touchees} ligne(s) mise(s) a jour au lieu d'une.");
            // ProcedureCollective.Sauve (:2971) : l'etape « Etablissements de la procédure » de PROC_MPC (PROC_MPC.cs:326-327) charge leur liste,
            // que la sauvegarde recompte (ListeEtablissementsPC, :945-951 : ceux qui ont un type d'adresse). Lot 8 du plan-0b5d53ce.
            // fix-ok: cause lue le 03/12/2026 -- un type d'adresse '' est « vide » pour la V2 (DBString : chaine vide = isNull, DBObject.cs:158-166) ;
            // le recomptage par IS NOT NULL le comptait. Banc : PROC_MPC.sql pose un etablissement sans type (bloc 10 de PROC_MPC.gestes).
            if ((await EditionsV2.ColonnesAsync(geste, "v2.ETABLISSEMENT_PC", ct)).Contains("ETBPC_TYPE_ADRESSE")
                && (await EditionsV2.ColonnesAsync(geste, "v2.PROCEDURE_COLLECTIVE", ct)).Contains("PRCLL_NOMBRE_ETABLISSEMENT"))
            {
                int? avantNombre = null, nombre = 0;
                await using (var r = await geste.LireAsync("""
                    SELECT p.PRCLL_NOMBRE_ETABLISSEMENT, (SELECT COUNT(*) FROM v2.ETABLISSEMENT_PC AS e WHERE e.ETBPC_ID_PRCLL = p.PRCLL_ID_PRCLL AND ISNULL(e.ETBPC_TYPE_ADRESSE, '') <> '')
                    FROM v2.PROCEDURE_COLLECTIVE AS p WHERE p.PRCLL_ID_PRCLL = @id
                    """, ct, new SqlParameter("@id", p.Id)))
                    if (await r.ReadAsync(ct)) { avantNombre = r.IsDBNull(0) ? null : Convert.ToInt32(r.GetValue(0), CultureInfo.InvariantCulture); nombre = r.GetInt32(1); }
                await geste.EcrireAsync("UPDATE v2.PROCEDURE_COLLECTIVE SET PRCLL_NOMBRE_ETABLISSEMENT = @n WHERE PRCLL_ID_PRCLL = @id", ct,
                    new SqlParameter("@n", (short)nombre!.Value), new SqlParameter("@id", p.Id));
                if (avantNombre != nombre)
                {
                    avant["Nombre d'établissements"] = avantNombre?.ToString(CultureInfo.InvariantCulture) ?? "";
                    apres["Nombre d'établissements"] = nombre.Value.ToString(CultureInfo.InvariantCulture);
                }
            }
            await ActeSaisineAsync(geste, p.Id, ct);
            // MAJJuges_JCouJCT (OPE_PROCEDURE_COLLECTIVE.cs:681-691), au changement d'une des quatre dates (ultDateRetablOuSauvegardeOuOuvertureOuSortieCrise) :
            // une PC sauvegardée, ouverte, en solution ou en sortie de crise a des juges-commissaires (JC -> JCT) ; sinon, en rétablissement professionnel,
            // un juge commis (JCT -> JC). Lot 30 du 08/12/2026.
            // La date de solution aussi (PRCLL_DATE_SOLUTION_AfterChangementValeur, OPE_PROCEDURE_COLLECTIVE.cs:663-665 ; SuitePcV2).
            if ((ouvertureChange || autresDatesChangees.Count > 0 || suitePrevue?.RelanceJuges == true)
                && (await EditionsV2.ColonnesAsync(geste, "v2.ETRE_JUGE_COMM", ct)).Contains("ETJCM_FONCTION_PC"))
            {
                var (de, vers) = p.Sauvegarde is not null || p.Ouverture is not null || p.Solution is not null || p.SortieDeCrise is not null ? ("JC", "JCT")
                    : p.RetablissementProfessionnel is not null ? ("JCT", "JC") : (null, null);
                if (de is not null
                    && await geste.EcrireAsync("UPDATE v2.ETRE_JUGE_COMM SET ETJCM_FONCTION_PC = @vers WHERE ETJCM_ID_PRCLL = @id AND ETJCM_FONCTION_PC = @de", ct,
                        new SqlParameter("@vers", vers), new SqlParameter("@id", p.Id), new SqlParameter("@de", de)) is var juges and > 0)
                {
                    avant["Fonction des juges"] = $"{de} ({juges})";
                    apres["Fonction des juges"] = $"{vers} ({juges})";
                }
            }
            // Les autres champs de l'étape PC (ChampsPcV2), écrits AVANT les mots directeurs, qui lisent le nom de l'affaire.
            if (champsPc is not null)
            {
                await ChampsPcV2.EcrireAsync(geste, p, champsPc, ct);
                foreach (var (libelle, valeur) in champsPc.Avant) avant[libelle] = valeur;
                foreach (var (libelle, valeur) in champsPc.Apres) apres[libelle] = valeur;
            }
            // La suite de la PC (SuitePcV2) : ses colonnes qui changent ; l'état et le type, recalculés plus haut, en tiennent déjà compte.
            if (suitePrevue is not null) await EcrireSuiteAsync(suitePrevue);
            // L'historique d'état : l'ajout et la suppression saisis, puis la consolidation de ProcedureCollective.Sauve (MajListPcEtatHisto,
            // ProcedureCollective.cs:3038-3053), sur la PC telle qu'elle vient d'être écrite (codes, dates, régime d'ouverture).
            var (histoAvant, histoApres) = await SuitePcV2.EcrireHistoAsync(geste, p, histoPrevu, ct);
            if (histoAvant != histoApres) { avant["Historique d'état"] = histoAvant; apres["Historique d'état"] = histoApres; }
            // Les mots directeurs de la PC, regeneres a la validation de l'etape (OPE_PROCEDURE_COLLECTIVE.cs:1240-1246) : MotsDirecteursPcV2.cs.
            TracerMots(await MotsDirecteursV2.GenererPcAsync(geste, p.Id, ct));
            // La modification facturee ou tarifee : sa demande MPC validee, rattachee a la PC (DOSSIER_DEMANDE 2P, comme DepotsPcV2.EcrireAsync),
            // puis sa facture au compte de la PC avec son encaissement et son recu (FacturationV2.EcrireAsync) et son edition Facture, ou sa
            // tarification sans facture (FacturationV2.TarifierAsync).
            if (preparation is not null)
            {
                var (cree, refusDemande) = await DemandeAsync();
                if (cree is null) return IssueGeste.Refuser(refusDemande!);
                var aFacturer = new FacturationV2.DemandeAFacturer(cree.Id, cree.Numero, cree.IdAffaire);
                if (tarifer)
                {
                    var (tarification, idClientTarife) = await FacturationV2.TarifierAsync(geste, preparation, aFacturer, ct);
                    messageFacture = tarification.Message();
                    tracesFacture.AddRange(tarification.Traces(idClientTarife));
                }
                else
                {
                    var (facturation, idClientCree, refusEcriture) = await FacturationV2.EcrireAsync(geste, preparation, aFacturer, ct, payeurFacture: payeurFacture);
                    if (facturation is null) return IssueGeste.Refuser(refusEcriture!);
                    messageFacture = facturation.Message();
                    tracesFacture.AddRange(facturation.Traces(idClientCree));
                    // RefClient = le numero de la procedure (OPE_FACTU_GESTCOM.cs:1048-1055 ; RIG_DEV : toutes les factures MPC).
                    if (await DemandeClotureeV2.ColonneAsync(geste, "v2.FACTURE", "FACTU_REFERENCES_CLIENT", ct))
                        await geste.EcrireAsync("UPDATE v2.FACTURE SET FACTU_REFERENCES_CLIENT = @v WHERE FACTU_NUMERO_FACTURE = @f", ct, new SqlParameter("@v", p.Numero), new SqlParameter("@f", facturation.Facture.Numero));
                    // L'edition Facture (LOT2_FACTURE), au client facture (OPE_FACTU_GESTCOM.cs:1441, :1555-1575).
                    var destinataire = await EditionsRcsV2.DestinataireAsync(geste, facturation.Facture.Client, null, ct);
                    // fix-ok: cause mesuree au banc du 07/12/2026 (Apres/PROC_MPC bloc 19, client en compte MPCCPT) : l'impression suivait le compte
                    // de la PC et non le client facture, et sans GRPAR_EDIT_FACT_COMPTE_PC ; defaut reinjecte : 1|1|Facture au lieu de 1|0|Facture.
                    var imprimer = impressionSaisie.Length > 0 ? impressionSaisie == FacturationV2.ImprimerFacture : await ImpressionFactureAsync(geste, preparation.Client, ct);
                    await EditionsRcsV2.EcrireAsync(geste, null, [EditionFacture(cree.Id, p, destinataire, imprimer)], parametresFacture!, "", ct);
                    messageFacture += ", son édition Facture dans la liste des éditions";
                }
            }
        }
        else
        {
            var touchees = await geste.EcrireAsync("""
                UPDATE v2.PREVENTION SET
                    PREVE_DATE_OUVERTURE = @date,
                    PREVE_COMPTEUR_MAJ = ISNULL(PREVE_COMPTEUR_MAJ, 0) + 1, PREVE_DATE_MAJ = @maintenant
                WHERE PREVE_ID_PREVE = @id
                """, ct, [.. parametres]);
            if (touchees != 1) throw new InvalidOperationException($"Prévention {p.Id} : {touchees} ligne(s) mise(s) a jour au lieu d'une.");
            // Prevention.Sauve (Prevention.cs:2394-2397) : la premiere instance de la prevention, par date de saisine.
            await geste.EcrireAsync("""
                UPDATE v2.PREVENTION SET
                    PREVE_CODE_ACTE_PROCE = (SELECT TOP (1) i.INSTN_CODE_ACTE_PROCE FROM v2.INSTANCE AS i WHERE i.INSTN_ID_PREVE = @id
                                             ORDER BY i.INSTN_DATE_SAISINE_GREFFE, i.INSTN_ID_INSTN),
                    PREVE_DATE_ACTE = (SELECT TOP (1) i.INSTN_DATE_ACTE FROM v2.INSTANCE AS i WHERE i.INSTN_ID_PREVE = @id
                                       ORDER BY i.INSTN_DATE_SAISINE_GREFFE, i.INSTN_ID_INSTN)
                WHERE PREVE_ID_PREVE = @id AND PREVE_CODE_ACTE_PROCE IS NULL
                  AND EXISTS (SELECT 1 FROM v2.INSTANCE AS i WHERE i.INSTN_ID_PREVE = @id)
                """, ct, new SqlParameter("@id", p.Id));
            // Les mots directeurs de la prevention, regeneres a la validation de l'etape (OPE_PREVENTION.cs:523-529) : MotsDirecteursPcV2.cs.
            if (suitePrevue is not null) await EcrireSuiteAsync(suitePrevue);
            TracerMots(await MotsDirecteursV2.GenererPreventionAsync(geste, p.Id, ct));
        }

        // Les evenements saisis (lot 30), ecrits comme RIG v2 les pose (OPE_EVENEMENT) : le survenu (EcrireSurvenuAsync : l'evenement, son texte,
        // l'evenement a venir que son code porte, la renumerotation), son annonce BODACC (BDCCR_ID_EVNPR = l'evenement, EcrireAnnonceEvenementAsync),
        // puis les a venir saisis (EcrireAVenirAsync). Le porteur : la PC (EVNPR_ID_PRCLL) ou la prevention (EVNPR_ID_PREVE).
        var porteur = p.Pc ? DepotsPcV2.PorteurPc : DepotsPcV2.PorteurPrevention;
        var tracesAjouts = new List<TraceGeste>();
        var messagesAjouts = new List<string>();
        int? idSurvenuEcrit = null;
        if (codeSurvenu is not null && dateSurvenu is { } dateEvenement)
        {
            DepotsPcV2.SurvenuEcrit survenu;
            string libelleSurvenu;
            if (evenementPrevu is { SurvenuLe: not null } passage)
            {
                // L'à venir passé survenu (lot 30b, EvenementsSaisisPcV2.PasserSurvenuAsync) : le même évènement, mis à jour, puis son futur.
                var (passe, tracePassage) = await EvenementsSaisisPcV2.PasserSurvenuAsync(geste, p, passage.Cible, codeSurvenu, dateEvenement, ct);
                survenu = passe;
                tracesAjouts.Add(tracePassage);
                libelleSurvenu = $"l'évènement n° {passage.Cible.Rang} ({codeSurvenu.Code}) survenu le {dateEvenement:dd/MM/yyyy}";
            }
            else
            {
                // Le survenu d'une expiration (lot 30b) : l'à venir marqué expiré, puis le survenu de son code d'expiration, lié à lui (EVNPR_NUMERO_SOURCE_EP_LIE).
                string? sourceExpire = null;
                if (evenementPrevu is { Expire: true } expiration)
                {
                    var (traceExpire, source) = await EvenementsSaisisPcV2.MarquerExpireAsync(geste, p, expiration.Cible, ct);
                    tracesAjouts.Add(traceExpire);
                    sourceExpire = source;
                }
                survenu = await DepotsPcV2.EcrireSurvenuAsync(geste, p.Id, codeSurvenu, dateEvenement, ct, porteur);
                if (sourceExpire is not null && (await EditionsV2.ColonnesAsync(geste, "v2.EVENEMENT_PROCEDURE", ct)).Contains("EVNPR_NUMERO_SOURCE_EP_LIE"))
                    await geste.EcrireAsync("UPDATE v2.EVENEMENT_PROCEDURE SET EVNPR_NUMERO_SOURCE_EP_LIE = @s WHERE EVNPR_ID_EVNPR = @id", ct,
                        new SqlParameter("@s", sourceExpire), new SqlParameter("@id", survenu.Id));
                tracesAjouts.Add(new TraceGeste("affaire", $"l'évènement {codeSurvenu.Code} de {p.EnMots}", survenu.Id.ToString(CultureInfo.InvariantCulture),
                    "a cree", null, new Dictionary<string, string>(StringComparer.Ordinal)
                    { ["Code"] = codeSurvenu.Code, ["Date"] = dateEvenement.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) }));
                libelleSurvenu = (evenementPrevu is { Expire: true } e ? $"l'évènement n° {e.Cible.Rang} ({e.Cible.Code}) expiré, " : "") +
                                 $"l'évènement {codeSurvenu.Code} du {dateEvenement:dd/MM/yyyy}";
            }
            idSurvenuEcrit = survenu.Id;
            await DepotsPcV2.PoserConvocationAsync(geste, survenu.Id, codeSurvenu.Code, ct);
            // L'auteur et le texte de l'agent remplacent le texte du code (OPE_EVENEMENT.cs:245-250). Lot 38 du plan-9ec7f16d.
            var colonnesEvenement = await EditionsV2.ColonnesAsync(geste, "v2.EVENEMENT_PROCEDURE", ct);
            foreach (var (colonne, valeur) in new[] { ("EVNPR_AUTEUR", auteurSurvenu), ("EVNPR_TEXTE", texteSurvenu) })
                if (valeur.Length > 0 && colonnesEvenement.Contains(colonne))
                    await geste.EcrireAsync($"UPDATE v2.EVENEMENT_PROCEDURE SET {colonne} = @v WHERE EVNPR_ID_EVNPR = @id", ct, new SqlParameter("@v", valeur), new SqlParameter("@id", survenu.Id));
            // Son dépôt (OPE_DEPOT.DoPreparationObjetsBeforeOperation, :213-226 : le numéro de la série de sa catégorie, l'année de sa date), le déposant
            // de sa pièce numérisée (EVNPR_ID_DEPOSANT_GED), puis son certificat sur la demande de la modification (DoGenererLesEditions, :238-276).
            if (depotSurvenu is not null)
            {
                var (numeroDepot, refusNumero) = await CreationV2.NumeroAsync(geste, depotSurvenu.Code.SerieDepot!, depotSurvenu.Date.Year, ct);
                if (numeroDepot is null) return IssueGeste.Refuser(refusNumero!);
                var (idDepot, sourceDepot) = await DepotsPcV2.EcrireDepotPcAsync(geste, survenu.Id, numeroDepot, depotSurvenu.Code.Categorie, depotSurvenu.Date, ct);
                if (depotSurvenu.Deposant is { } deposant) await DepotsPcV2.EcrireDeposantAsync(geste, survenu.Id, deposant, ct);
                tracesAjouts.Add(new TraceGeste("affaire", $"le dépôt {numeroDepot} de l'évènement {codeSurvenu.Code}", idDepot.ToString(CultureInfo.InvariantCulture),
                    "a cree", null, new Dictionary<string, string>(StringComparer.Ordinal)
                    { ["Numéro"] = numeroDepot, ["Catégorie"] = depotSurvenu.Code.Categorie, ["Date"] = depotSurvenu.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) }));
                libelleSurvenu += $", son dépôt n° {numeroDepot}";
                if (depotSurvenu.Certificat is { } parametreCertificat)
                {
                    var (demandeDepot, refusDemande) = await DemandeAsync();
                    if (demandeDepot is null) return IssueGeste.Refuser(refusDemande!);
                    var depotEcrit = new DepotsPcV2.DepotEcrit(survenu.Id, idDepot, numeroDepot, demandeDepot.Id, demandeDepot.Numero, demandeDepot.IdAffaire, sourceDepot,
                        survenu.IdFutur, survenu.CodeFutur, survenu.NumeroSource);
                    // Une edition par destinataire coche ; sans choix, le deposant ou le document interne.
                    var idCertificat = 0;
                    foreach (var d in depotSurvenu.Destinataires.DefaultIfEmpty())
                        idCertificat = await DepotsPcV2.EcrireCertificatAsync(geste, parametreCertificat, depotEcrit, ct, prevention: !p.Pc, depotSurvenu.Deposant,
                            d is null or { EstDocumentInterne: true } ? null : d, numeros: p.Numero);
                    tracesAjouts.Add(new TraceGeste("demande", $"le certificat de dépôt {numeroDepot}", idCertificat.ToString(CultureInfo.InvariantCulture),
                        "a cree", null, new Dictionary<string, string>(StringComparer.Ordinal) { ["Demande"] = demandeDepot.Numero }));
                    libelleSurvenu += " et son certificat de dépôt";
                }
            }
            if (annonceSurvenu is not null)
            {
                var idAnnonce = await DepotsPcV2.EcrireAnnonceEvenementAsync(geste, annonceSurvenu,
                    new DepotsPcV2.Pc(p.Id, p.Numero, p.Nom, p.AuForfait, p.IdClient), survenu.Id, dateEvenement, masse: false, ct);
                tracesAjouts.Add(new TraceGeste("demande", $"l'annonce BODACC {annonceSurvenu.Type} de l'évènement {codeSurvenu.Code}",
                    idAnnonce.ToString(CultureInfo.InvariantCulture), "a cree", null, new Dictionary<string, string>(StringComparer.Ordinal)
                    { ["Type"] = annonceSurvenu.Type, ["Tarif"] = annonceSurvenu.Tarif }));
                libelleSurvenu += $", son annonce BODACC {annonceSurvenu.Type}";
            }
            if (publiciteSurvenu is not null)
            {
                var ecritJal = new DepotsPcV2.DepotEcrit(survenu.Id, 0, "", 0, "", 0, "", survenu.IdFutur, survenu.CodeFutur, survenu.NumeroSource);
                var idPublicite = await DepotsPcV2.EcrirePubliciteJalAsync(geste, publiciteSurvenu, new DepotsPcV2.Pc(p.Id, p.Numero, p.Nom, p.AuForfait, p.IdClient), ecritJal, ct);
                tracesAjouts.Add(new TraceGeste("demande", $"la publicité JAL de l'évènement {codeSurvenu.Code}", idPublicite.ToString(CultureInfo.InvariantCulture), "a cree", null,
                    new { Type = publiciteSurvenu.TypePublicite, publiciteSurvenu.TypeJal, publiciteSurvenu.Journal, publiciteSurvenu.Texte }));
                libelleSurvenu += $", sa publicité au journal d'annonces légales ({publiciteSurvenu.Journal ?? "journal non précisé"}, à envoyer)";
            }
            if (mentionSurvenu is not null)
            {
                var (demandeMention, refusDemandeMention) = await DemandeAsync();
                if (demandeMention is null) return IssueGeste.Refuser(refusDemandeMention!);
                var mof = await MentionsOfficeV2.EcrireAsync(geste, mentionSurvenu, pcMof!, p.Id, p.Numero, survenu.Id, survenu.NumeroSource, dateEvenement, demandeMention.Id, ct);
                tracesAjouts.AddRange(MentionsOfficeV2.Traces(mof, p.Numero, codeSurvenu.Code));
                if (mof.Message() is { Length: > 0 } posees) libelleSurvenu += $", {posees}";
            }
            // Son casier judiciaire (lot 30b, CasierEvenementPcV2.cs), avant ses éditions : leurs maquettes « C » le lisent (EditionsEvenementV2).
            if (casierSurvenu is not null)
            {
                var (_, traceCasier) = await CasierEvenementPcV2.EcrireAsync(geste, casierSurvenu, survenu.Id, codeSurvenu.Code, ct);
                tracesAjouts.Add(traceCasier);
                libelleSurvenu += $", son casier judiciaire ({casierSurvenu.Nom}{(casierSurvenu.Fnig ? ", à envoyer au FNIG" : "")})";
            }
            messagesAjouts.Add(libelleSurvenu);
        }
        foreach (var (codeAVenir, maxi) in aVenir)
        {
            var idAVenir = await DepotsPcV2.EcrireAVenirAsync(geste, p.Id, codeAVenir, maxi, ct, porteur);
            tracesAjouts.Add(new TraceGeste("affaire", $"l'évènement à venir {codeAVenir.Code} de {p.EnMots}", idAVenir.ToString(CultureInfo.InvariantCulture),
                "a cree", null, new Dictionary<string, string>(StringComparer.Ordinal)
                { ["Code"] = codeAVenir.Code, ["Au plus tard le"] = maxi.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) }));
        }
        if (aVenir.Count > 0) messagesAjouts.Add($"{aVenir.Count} évènement{(aVenir.Count > 1 ? "s" : "")} à venir");
        // LES ÉDITIONS DE L'ÉVÈNEMENT SURVENU AJOUTÉ (OPE_EVENEMENT, DoGenererLesEditions :1729-1731 : un survenu pas encore enregistré, Evenement.CreateDemandeEdition ;
        // le calcul unique EditionsEvenement.CreerPcAsync, comme le dépôt d'un évènement PC), après l'écriture de son dépôt, de son annonce et des à venir que
        // ses conditions lisent ; sur la demande de la modification. Lot 30 du 09/12/2026.
        // Les éditions d'un évènement (le calcul unique du lot 20) sur la demande de la modification ; rend le refus de la demande, null sinon.
        async Task<string?> EditionsDeAsync(int idEvenement, IReadOnlyList<EditionsEvenementV2.Destinataire>? choisis = null)
        {
            var pcEditions = new DepotsPcV2.Pc(p.Id, p.Numero, p.Nom, p.AuForfait, p.IdClient);
            var contexteEditions = p.Pc ? await DepotsPcV2.ContexteAsync(geste, pcEditions, ct) : await DepotsPcV2.ContextePreventionAsync(geste, pcEditions, ct);
            string? refusDemandeEditions = null;
            var bilanEditions = await EditionsEvenement.CreerPcAsync(geste, async () =>
            {
                var (demandeEditions, refus) = await DemandeAsync();
                refusDemandeEditions = refus;
                return demandeEditions is null ? null : (demandeEditions.Id, demandeEditions.Numero);
            }, p.Id, !p.Pc, contexteEditions, idEvenement, ct, choisis);
            if (refusDemandeEditions is not null) return refusDemandeEditions;
            if (EditionsEvenement.Message([bilanEditions]) is { Length: > 0 } texteEditions) messagesAjouts.Add(texteEditions.Trim().TrimEnd('.'));
            return null;
        }
        if (idSurvenuEcrit is { } idSurvenu && await EditionsDeAsync(idSurvenu, choisisSurvenu) is { } refusEditionsSurvenu) return IssueGeste.Refuser(refusEditionsSurvenu);
        if (idSurvenuEcrit is { } idAvecPiece && pieceSurvenu is not null)
        {
            var (demandePiece, refusDemandePiece) = await DemandeAsync();
            if (demandePiece is null) return IssueGeste.Refuser(refusDemandePiece!);
            messagesAjouts.Add(await DepotsInstanceV2.EcrirePieceAsync(geste, demandePiece.Id, idAvecPiece, codeSurvenu!.Code, dateSurvenu!.Value, p.Numero, p.Pc ? "la PC" : "la prévention", pieceSurvenu, ct));
        }

        // L'évènement déjà saisi (lot 30 du 08/12/2026) : sa nouvelle date (et ses liés recalculés) ou sa suppression (et les annonces de suppression de ses
        // annonces envoyées, lot 30b), puis la renumérotation. Son passage en survenu ou en expiré s'est écrit avec le survenu du geste ; une expiration sans
        // code d'expiration ne crée pas de survenu : elle s'écrit seule.
        if (evenementPrevu is { SurvenuLe: null } prevuEvenement)
        {
            if (prevuEvenement.Expire)
            {
                if (codeSurvenu is null)
                {
                    tracesAjouts.Add((await EvenementsSaisisPcV2.MarquerExpireAsync(geste, p, prevuEvenement.Cible, ct)).Trace);
                    messagesAjouts.Add($"l'évènement n° {prevuEvenement.Cible.Rang} ({prevuEvenement.Cible.Code}) expiré");
                }
            }
            else
            {
                // Les SUITES EDI de la suppression (lot 48 du 10/12/2026, SuitesSuppressionPcV2.cs ; OPE_PROCEDURE_COLLECTIVE.cs:1013-1052, :1121-1172,
                // ProcedureCollective.cs:6199-6240, OPE_PREVENTION.cs:530-568), avant la suppression : l'édition PRCS_SUPM et les notifications de suppression
                // vont sur la demande de la modification, créée ici si rien ne l'a posée.
                var messagesSuitesSuppression = new List<string>();
                if (prevuEvenement.Suites.Count > 0)
                {
                    string? refusDemandeSuites = null;
                    var (tracesSuites, messagesSuites, avecDemande) = await SuitesSuppressionPcV2.EcrireAsync(geste, p, prevuEvenement.Suites, async () =>
                    {
                        var (demandeSuites, refus) = await DemandeAsync();
                        refusDemandeSuites = refus;
                        return demandeSuites is null ? null : (demandeSuites.Id, demandeSuites.Numero);
                    }, ct);
                    if (!avecDemande) return IssueGeste.Refuser(refusDemandeSuites!);
                    tracesAjouts.AddRange(tracesSuites);
                    messagesSuitesSuppression.AddRange(messagesSuites);
                }
                var (tracesEvenement, libelleEvenement, survenusCrees) = await EvenementsSaisisPcV2.EcrireAsync(geste, p, prevuEvenement, ct);
                tracesAjouts.AddRange(tracesEvenement);
                if (libelleEvenement.Length > 0) messagesAjouts.Add(libelleEvenement);
                messagesAjouts.AddRange(messagesSuitesSuppression);
                // Les éditions des évènements SUPBOD et SUPJAL créés (des survenus neufs : DoGenererLesEditions, OPE_EVENEMENT.cs:1729), et la réédition (lot 30b).
                foreach (var idCree in survenusCrees)
                    if (await EditionsDeAsync(idCree) is { } refusEditions) return IssueGeste.Refuser(refusEditions);
                if (reedition is not null)
                {
                    if (await EditionsDeAsync(prevuEvenement.Cible.Id) is { } refusReedition) return IssueGeste.Refuser(refusReedition);
                    if (reedition.Certificat is { } certificat)
                    {
                        var (demandeReedition, refusDemande) = await DemandeAsync();
                        if (demandeReedition is null) return IssueGeste.Refuser(refusDemande!);
                        var idCertificat = await DepotsPcV2.EcrireCertificatAsync(geste, certificat.Parametre,
                            new DepotsPcV2.DepotEcrit(prevuEvenement.Cible.Id, certificat.IdDepot, certificat.Numero, demandeReedition.Id, demandeReedition.Numero,
                                demandeReedition.IdAffaire, certificat.Source, null, null, prevuEvenement.Cible.NumeroSource ?? ""), ct, prevention: !p.Pc, certificat.Deposant, numeros: p.Numero);
                        tracesAjouts.Add(new TraceGeste("demande", $"le certificat de dépôt {certificat.Numero} (réédition)", idCertificat.ToString(CultureInfo.InvariantCulture),
                            "a cree", null, new Dictionary<string, string>(StringComparer.Ordinal) { ["Demande"] = demandeReedition.Numero }));
                    }
                    messagesAjouts.Add($"éditions de l'évènement n° {prevuEvenement.Cible.Rang} ({prevuEvenement.Cible.Code}) rééditées" +
                                       (reedition.Certificat is { } c ? $", avec le certificat de dépôt {c.Numero}" : ""));
                }
            }
        }

        // La note (lot 30), comme l'instance (EcrivainInstanceJudiciaire.EcrireNoteAsync) : ajoutee a la suite (NoteProcedure.Sauve, son numero =
        // le suivant, non diffusable), modifiee, ou supprimee avec renumerotation des suivantes (OPE_NOTE.cs:108-150). Le porteur : la PC ou la prevention.
        if (notePrevue is { } np)
        {
            var porteurNote = p.Pc ? "NTPRC_ID_PRCLL" : "NTPRC_ID_PREVE";
            var objetNote = $"la note n° {np.Numero} de {p.EnMots}";
            if (np.Supprimer)
            {
                await geste.EcrireAsync("DELETE FROM v2.NOTE_PROCEDURE WHERE NTPRC_ID_NTPRC = @id", ct, new SqlParameter("@id", np.Cible!.Id));
                // fix-ok: cause mesuree au banc du 07/12/2026 (Apres/PROC_MPC bloc 21 : la note n° 2 devait prendre le n° 1) : sans cette renumerotation
                // (OPE_NOTE.cs:121-130), la note restante gardait NTPRC_NUM_ORDRE = 2 ; defaut reinjecte : blocs 21, 23 et 24 en ECHEC (exit 1).
                await RenumeroterNotesAsync(geste, np.Toutes.Where(x => x.Id != np.Cible.Id), ct);
                tracesAjouts.Add(new TraceGeste("affaire", objetNote, np.Cible.Id.ToString(CultureInfo.InvariantCulture), "a supprime",
                    ValeursNote(np.Cible.Date, np.Cible.Origine, np.Cible.Texte), null));
                messagesAjouts.Add($"note n° {np.Numero} supprimée");
            }
            else if (np.Cible is { } cibleNote)
            {
                await geste.EcrireAsync("""
                    UPDATE v2.NOTE_PROCEDURE SET NTPRC_DATE = @d, NTPRC_ORIGINE_NOTE = @o, NTPRC_TEXTE_NOTE = @t WHERE NTPRC_ID_NTPRC = @id
                    """, ct, new SqlParameter("@d", (object?)np.Date?.Date ?? DBNull.Value), new SqlParameter("@o", np.Origine.Length == 0 ? DBNull.Value : np.Origine),
                    new SqlParameter("@t", np.Texte.Length == 0 ? DBNull.Value : np.Texte), new SqlParameter("@id", cibleNote.Id));
                tracesAjouts.Add(new TraceGeste("affaire", objetNote, cibleNote.Id.ToString(CultureInfo.InvariantCulture), "a modifie",
                    ValeursNote(cibleNote.Date, cibleNote.Origine, cibleNote.Texte), ValeursNote(np.Date, np.Origine, np.Texte)));
                messagesAjouts.Add($"note n° {np.Numero} modifiée");
            }
            else
            {
                var idNote = await geste.InsererAsync("v2.NOTE_PROCEDURE", "NTPRC_ID_NTPRC", new Dictionary<string, object?>
                {
                    [porteurNote] = p.Id, ["NTPRC_NUM_ORDRE"] = (short)np.Numero, ["NTPRC_DATE"] = np.Date?.Date,
                    ["NTPRC_ORIGINE_NOTE"] = np.Origine.Length == 0 ? null : np.Origine, ["NTPRC_TEXTE_NOTE"] = np.Texte.Length == 0 ? null : np.Texte,
                    ["NTPRC_DIFFUSABLE"] = false,
                }, ct);
                tracesAjouts.Add(new TraceGeste("affaire", objetNote, idNote.ToString(CultureInfo.InvariantCulture), "a cree", null,
                    ValeursNote(np.Date, np.Origine, np.Texte)));
                messagesAjouts.Add($"note n° {np.Numero} ajoutée");
            }
        }

        // Les chiffres (lot 30) : la ligne de v2.CHIFFRES_PC est mise a jour (seules ses colonnes qui changent), ou creee a la premiere saisie.
        // Une case est NOT NULL dans RIG_DEV (BASE CHIFFRES_PC.cs:160-181, defaut faux) : non saisie a la creation, elle vaut faux. La devise EUR
        // comme la creation de PC (EcrivainNouvellesProcedures.cs:451-455) ; RIG v2 la prend du greffe (BASE CHIFFRES_PC.cs:76).
        if (chiffresPrevus is { } cp)
        {
            var porteurChiffres = p.Pc ? "CHFPC_ID_PRCLL" : "CHFPC_ID_PREVE";
            var objetChiffres = $"les chiffres économiques de {p.EnMots}";
            var nombre = cp.Modifies.Count;
            if (cp.Cible is { } lus)
            {
                var pares = cp.Nouveaux.ToList();
                await geste.EcrireAsync($"UPDATE v2.CHIFFRES_PC SET {string.Join(", ", pares.Select((kv, i) => $"{kv.Key} = @v{i}"))} WHERE CHFPC_ID_CHFFP = @id",
                    ct, [.. pares.Select((kv, i) => new SqlParameter($"@v{i}", kv.Value ?? DBNull.Value)), new SqlParameter("@id", lus.Id)]);
                tracesAjouts.Add(new TraceGeste("affaire", objetChiffres, lus.Id.ToString(CultureInfo.InvariantCulture), "a modifie",
                    ValeursChiffres(cp.Modifies, lus.Valeurs), ValeursChiffres(cp.Modifies, cp.Nouveaux)));
            }
            else
            {
                // Une ligne créée prend la devise du greffe (ChiffresPc.Sauve, Outils\DLL\RigMetier\JUDICIAIRE\ChiffresPc.cs:235-238), jamais « EUR » en dur.
                var valeurs = new Dictionary<string, object?> { [porteurChiffres] = p.Id, ["CHFPC_MONNAIE"] = await DeviseGreffeAsync(geste, ct) };
                foreach (var c in Chiffres.Where(x => x.Type == TypeChiffre.Case)) valeurs[c.Colonne] = false;
                foreach (var (colonne, valeur) in cp.Nouveaux) valeurs[colonne] = valeur;
                var idChiffres = await geste.InsererAsync("v2.CHIFFRES_PC", "CHFPC_ID_CHFFP", valeurs, ct);
                tracesAjouts.Add(new TraceGeste("affaire", objetChiffres, idChiffres.ToString(CultureInfo.InvariantCulture), "a cree", null,
                    ValeursChiffres(cp.Modifies, cp.Nouveaux)));
            }
            messagesAjouts.Add($"chiffres économiques : {nombre} enregistré{(nombre > 1 ? "s" : "")}");
        }

        // La liste « Autre chiffre » (lot 48) : après les chiffres, dont elle reprend la ligne (créée d'abord si elle manque).
        if (autreChiffrePrevu is { } prevuAutreChiffre)
        {
            var (tracesAutreChiffre, messageAutreChiffre) = await AutresChiffresPcV2.EcrireAsync(geste, p, prevuAutreChiffre, autresChiffresLus, ct);
            tracesAjouts.AddRange(tracesAutreChiffre);
            messagesAjouts.Add(messageAutreChiffre);
        }

        // Les dirigeants (lot 48) : le dirigeant coché réécrit en place, puis les retraits et les ajouts renumérotés (DirigeantsPcV2.EcrireAsync).
        if (dirigeantsPrevus is { } prevuDirigeants)
        {
            var (tracesDirigeants, messageDirigeants) = await DirigeantsPcV2.EcrireAsync(geste, p, prevuDirigeants, ct);
            tracesAjouts.AddRange(tracesDirigeants);
            messagesAjouts.Add(messageDirigeants);
        }

        // Les éléments d'actif (lot 30) : ajouté, modifié ou supprimé, les suivants renumérotés (ElementsActifsPcV2.EcrireAsync), avec sa trace.
        if (elementPrevu is { } prevuElement)
        {
            var (tracesElement, libelleElement) = await ElementsActifsPcV2.EcrireAsync(geste, p, prevuElement, elementsLus, ct);
            tracesAjouts.AddRange(tracesElement);
            messagesAjouts.Add(libelleElement);
        }

        // Les organes modifiés ou supprimés (lot 30 du 07/12/2026), AVANT les ajouts : une suppression de mandataire renumérote les suivants de sa fonction,
        // et l'ajout suivant prend le n° qui suit (DepotsPcV2.EcrireOrganesAsync, MAX + 1).
        if (modification is { } prevuOrgane)
        {
            var (tracesModification, messageModification) = await OrganesEtapePcV2.EcrireModificationAsync(geste, p, prevuOrgane, organesEtape, ct);
            tracesAjouts.AddRange(tracesModification);
            messagesAjouts.Add(messageModification);
        }

        // L'intervenant de la PC (lot 30, 07/12/2026) : écrit après les organes, dans la transaction du geste (IntervenantsPcV2.EcrireAsync).
        if (intervenantsPrevus is { } prevuIntervenant)
        {
            var (tracesIntervenant, messageIntervenant) = await IntervenantsPcV2.EcrireAsync(geste, p, prevuIntervenant, intervenantsLus, ct);
            tracesAjouts.AddRange(tracesIntervenant);
            messagesAjouts.Add(messageIntervenant);
        }

        // Les établissements (écrits plus haut, avant la PC) : leurs traces et leur message.
        if (etablissementEcrit is { } ecritEtablissement)
        {
            tracesAjouts.AddRange(ecritEtablissement.Traces);
            messagesAjouts.Add(ecritEtablissement.Message);
        }

        // Les organes (lot 30) : les ajouts et les fins de mission, écrits comme la grille de RIG v2 (DepotsPcV2.EcrireOrganesAsync : fin de mission,
        // puis chaque organe ajouté, numéroté après ceux de sa fonction). Le message et les traces sont ceux du dépôt d'un évènement.
        if (organesPrevus is { } organesEcrits && dateMission is { } dateDeMission)
        {
            tracesAjouts.AddRange(await DepotsPcV2.EcrireOrganesAsync(geste, p.Pc ? "PRCLL" : "PREVE", p.Id, p.Numero, organesEcrits, dateDeMission, ct));
            messagesAjouts.Add(DepotsPcV2.MessageOrganes(organesEcrits));
        }

        // Les informations de diffusion de la PC (lot 30 du 07/12/2026) : seules les colonnes qui changent s'écrivent (DiffusionPcV2.EcrireAsync), avec leur trace.
        if (diffusion is { } diffusionEcrite)
        {
            await DiffusionPcV2.EcrireAsync(geste, p, diffusionEcrite, ct);
            tracesAjouts.Add(new TraceGeste("affaire", p.EnMots, $"P-{p.Id.ToString(CultureInfo.InvariantCulture)}", "a modifie",
                diffusionEcrite.Avant, diffusionEcrite.Apres));
            messagesAjouts.Add("informations de diffusion modifiées");
        }

        // Le courrier judiciaire (lot 30 du 09/12/2026, CourrierJudiciairePcV2.cs) : son édition sur la demande de la modification (RIG v2 :
        // OPE_COURRIER_RECLAMATION.DoGenererLesEditions, :231-425), créée ici si la facture ne l'a pas déjà posée.
        foreach (var courrierPrevu in courriersPrevus)
        {
            var (demandeCourrier, refusDemandeCourrier) = await DemandeAsync();
            if (demandeCourrier is null) return IssueGeste.Refuser(refusDemandeCourrier!);
            var idCourrier = await CourrierJudiciairePcV2.EcrireAsync(geste, courrierPrevu, demandeCourrier.Id, demandeCourrier.Numero, ct, p.Numero);
            tracesAjouts.Add(CourrierJudiciairePcV2.Trace(idCourrier, courrierPrevu, demandeCourrier.Numero));
            messagesAjouts.Add($"le courrier « {courrierPrevu.Modele.Libelle} » dans la liste des éditions");
        }

        if (autresEvenements.Count > 0)
        {
            var (demandeAutres, refusDemandeAutres) = await DemandeAsync();
            if (demandeAutres is null) return IssueGeste.Refuser(refusDemandeAutres!);
            var (messagesAutres, tracesAutres) = await AutresEvenementsPcV2.EcrireAsync(geste, autresEvenements, pcDesAutres, !p.Pc, demandeAutres.Id, demandeAutres.Numero, ct);
            messagesAjouts.AddRange(messagesAutres);
            tracesAjouts.AddRange(tracesAutres);
        }
        if (pieces.Count > 0)
        {
            var (demandePieces, refusDemandePieces) = await DemandeAsync();
            if (demandePieces is null) return IssueGeste.Refuser(refusDemandePieces!);
            messagesAjouts.Add(await PiecesAffaireV2.EcrireAsync(geste, demandePieces.Id, null, pieces, ct));
        }

        // La notification acceptée (lot 48) : traitée par le greffe (état 2), rattachée à la demande MPC de la modification, créée pour elle s'il le faut
        // (OPE_NOTIF_JUD_INFO._ValidationSauverDematNotif, :159-163) ; son service CFEC de RIG v2 la reprend pour sa réponse.
        if (notifAcceptee is { } acceptee)
        {
            var (demandeNotif, refusDemandeNotif) = await DemandeAsync();
            if (demandeNotif is null) return IssueGeste.Refuser(refusDemandeNotif!);
            await EcrivainNouvellesProcedures.TraiterNotificationAsync(geste, acceptee, demandeNotif.Id, null, ct);
            tracesAjouts.Add(new TraceGeste("affaire", $"la notification n° {acceptee.Id}", acceptee.Id.ToString(CultureInfo.InvariantCulture), "a modifie",
                new { Etat = "1" }, new { Etat = "2", Demande = demandeNotif.Numero }));
            messagesAjouts.Add($"notification n° {acceptee.Id} ({acceptee.Type}, siren {acceptee.Siren}) acceptée et traitée par le greffe");
        }

        // La demande, que rien ne portait encore ; puis ses liens aux entites de ses editions.
        if ((await DemandeAsync()) is { Demande: null, Refus: var refusDerniere }) return IssueGeste.Refuser(refusDerniere!);
        await DepotsInstanceV2.LierAuxSourcesAsync(geste, demande!.Id, ct);

        var idEcran = $"{(p.Pc ? 'P' : 'R')}-{p.Id.ToString(CultureInfo.InvariantCulture)}";
        // L'instance cochée avec d'autres saisies (lot 48) : la modification s'écrit, puis sa fiche « Modifier une instance » s'ouvre.
        IssueGeste.Fait Ouvrir(IssueGeste.Fait f) => ouverture is null ? f
            : f with { Ouvrir = ouverture, Traces = [.. f.Traces, traceOuverture!], Message = f.Message.TrimEnd('.') + $" ; instance {ouverture.Nom} ouverte dans l'onglet « Modifier une instance »." };
        // Les champs ecrits : la date modifiable, sauf quand seuls l'ouverture ou le forfait d'une PC changent (sa date de cessation n'est pas saisie).
        var champs = new List<string>();
        // Les autres champs de la PC qui changent (lot 30 du 08/12/2026) : les trois dates, puis ceux de ChampsPcV2.
        // La suite de la PC (SuitePcV2) et l'historique d'état saisi en font partie ; la consolidation seule de l'historique n'est qu'à la trace.
        var autresChamps = autresDatesChangees.Concat(champsPc?.Apres.Keys ?? Enumerable.Empty<string>())
            .Concat(suitePrevue?.Apres.Keys ?? Enumerable.Empty<string>()).Concat(histoPrevu is null ? [] : [SuitePcV2.SectionHisto]).ToList();
        if (!((ouvertureChange || forfaitChange || autresChamps.Count > 0) && !geste.Demande.Valeurs.ContainsKey(cleModifiable))) champs.Add(p.ChampModifiable);
        if (ouvertureChange) champs.Add(ChampOuverture);
        champs.AddRange(autresDatesChangees);
        if (forfaitChange) champs.Add(ChampForfait);
        if (champsPc is not null) champs.AddRange(champsPc.Apres.Keys);
        if (suitePrevue is not null) champs.AddRange(suitePrevue.Apres.Keys);
        if (histoPrevu is not null) champs.Add(SuitePcV2.SectionHisto);
        var message = $"{(p.Pc ? "PC" : "Prévention")} {p.Numero} enregistrée dans la base du greffe : {string.Join(" et ", champs.Select(c => $"« {c} »"))}";
        if (messagesForfait.Count > 0) message += " ; " + string.Join(" ", messagesForfait);
        var trace = new TraceGeste("affaire", p.EnMots, idEcran, "a modifie", avant, apres);
        if (messagesAjouts.Count == 0)
        {
            List<TraceGeste> traces = [trace, new TraceGeste("demande", $"la modification de {p.EnMots} - {demande.Numero}",
                demande.Id.ToString(CultureInfo.InvariantCulture), "a cree", null, new Dictionary<string, string>(StringComparer.Ordinal)
                { ["Procédure"] = p.Numero, ["Code processus"] = p.Pc ? CodeProcessus : CodeProcessusPrevention })];
            traces.AddRange(tracesFacture);
            return Ouvrir(new IssueGeste.Fait($"{message} ; {messageFacture ?? $"demande {demande.Numero} validée"}.", [.. traces], [idEcran])
            {
                Editions = await EditionsV2.DuGesteAsync(geste, [demande.Id], ct),
            });
        }
        // Avec un evenement : la trace « a modifie » ne sert que si un champ de la PC ou la facturation ont changé ; sinon la PC n'a que des evenements.
        // fix-ok: cause lue le 08/12/2026 -- seule la cessation comptait ici : une ouverture, un forfait (ou un autre champ de la PC) modifiés avec un
        // évènement, une note... perdaient leur trace « a modifie » et leur nom dans le message.
        var dateChangee = avantDate != date || ouvertureChange || forfaitChange || autresChamps.Count > 0;
        // La demande créée pour le seul certificat de dépôt (lot 30, 09/12/2026) ne change aucun champ : le message ne nomme que ceux qui changent.
        var textePc = dateChangee || messageFacture is not null ? message : $"{(p.Pc ? "PC" : "Prévention")} {p.Numero} enregistrée dans la base du greffe";
        var texteResultat = textePc + (messageFacture is null ? "" : $" ; {messageFacture}") + $" ; {string.Join(", ", messagesAjouts)}.";
        List<TraceGeste> toutes = [];
        if (dateChangee || messageFacture is not null) toutes.Add(trace);
        toutes.AddRange(tracesAjouts);
        toutes.Add(new TraceGeste("demande", $"la modification de {p.EnMots} - {demande.Numero}",
            demande.Id.ToString(CultureInfo.InvariantCulture), "a cree", null, new Dictionary<string, string>(StringComparer.Ordinal)
            { ["Procédure"] = p.Numero, ["Code processus"] = p.Pc ? CodeProcessus : CodeProcessusPrevention }));
        toutes.AddRange(tracesFacture);
        return Ouvrir(new IssueGeste.Fait(texteResultat, [.. toutes], [idEcran])
        {
            Editions = await EditionsV2.DuGesteAsync(geste, [demande.Id], ct),
        });
    }

    /// <summary>
    /// LE REFUS D'UNE NOTIFICATION REÇUE (lot 48 du 10/12/2026 ; PROC_MPC.DoValider → Refuser, PROC_MPC.cs:905-913 ; OPE_NOTIF_JUD_INFO._ValidationSauverDematNotif,
    /// :150-165) : la demande MPC refusée (O), rattachée à la PC (DOSSIER_DEMANDE 2P, comme la demande que RIG v2 pose à la sélection), son nom complété de
    /// « Notification &lt;type&gt; pour le siren &lt;siren&gt; rejeté (Référence formalitée : &lt;ref&gt;) » (255 caractères au plus, VerifieLongueurMax), la
    /// notification traitée (état 2, date, demande) avec son motif. Rien de la PC ne s'écrit. Comme EcrivainNouvellesProcedures.RefuserNotificationAsync (NPC).
    /// </summary>
    private static async Task<IssueGeste> RefuserNotificationAsync(GesteEnCours geste, ProcedureLue p, EcrivainNouvellesProcedures.Notif n, string motif,
        CancellationToken ct)
    {
        var (demande, refus) = await CreationV2.CreerDemandeAvecArriveeAsync(geste, CodeProcessus, "O", ct);
        if (demande is null) return IssueGeste.Refuser(refus!);
        await CreationV2.RattacherAsync(geste, demande, p.Nom, p.Numero, p.Numero, SequenceurPc, p.Id.ToString(CultureInfo.InvariantCulture), ct);
        var texte = $"Notification {n.Type} pour le siren {n.Siren} rejeté (Référence formalitée : {n.Reference})";
        await geste.EcrireAsync("""
            UPDATE v2.DEMANDE SET DMND_NOM = LEFT(CASE WHEN DMND_NOM IS NULL THEN @t ELSE DMND_NOM + ' - ' + @t END, 255) WHERE DMND_ID_DMND = @d
            """, ct, new SqlParameter("@t", texte), new SqlParameter("@d", demande.Id));
        await EcrivainNouvellesProcedures.TraiterNotificationAsync(geste, n, demande.Id, motif, ct);
        return IssueGeste.Ecrit($"Notification n° {n.Id} refusée : demande {demande.Numero} refusée (« {texte} »), motif « {motif} » ; {p.EnMots} n'est pas modifiée.",
            [$"P-{p.Id.ToString(CultureInfo.InvariantCulture)}"],
            new TraceGeste("affaire", $"la notification n° {n.Id}", n.Id.ToString(CultureInfo.InvariantCulture), "a modifie",
                new { Etat = "1" }, new { Etat = "2", Demande = demande.Numero, Motif = motif }),
            new TraceGeste("demande", $"la modification de {p.EnMots} - {demande.Numero}", demande.Id.ToString(CultureInfo.InvariantCulture), "a cree", null,
                new Dictionary<string, string>(StringComparer.Ordinal) { ["Procédure"] = p.Numero, ["Code processus"] = CodeProcessus, ["État"] = "O" }));
    }

    /// <summary>Le code <paramref name="code"/> crée-t-il le casier judiciaire de l'évènement sur <paramref name="p"/> (MetierCasierJudiciaireVisible,
    /// OPE_EVENEMENT.cs:606-617 : R_CODEEVEPRO_AVEC_CASIER_JUDICIAIRE, PC non extérieure ou prévention) ? Une colonne absente (un banc) : non.</summary>
    private static async Task<bool> AvecCasierAsync(GesteEnCours geste, ProcedureLue p, string code, CancellationToken ct)
    {
        if (!(await EditionsV2.ColonnesAsync(geste, "v2.CODE_EVE_PRO", ct)).Contains("R_CODEEVEPRO_AVEC_CASIER_JUDICIAIRE")) return false;
        var exterieure = p.Pc && (await EditionsV2.ColonnesAsync(geste, "v2.PROCEDURE_COLLECTIVE", ct)).Contains("PRCLL_EXTERIEUR")
            ? "AND NOT EXISTS (SELECT 1 FROM v2.PROCEDURE_COLLECTIVE AS p WHERE p.PRCLL_ID_PRCLL = @pc AND ISNULL(p.PRCLL_EXTERIEUR, 0) = 1)" : "";
        await using var r = await geste.LireAsync($"""
            SELECT 1 FROM v2.CODE_EVE_PRO AS c WHERE c.R_CODEEVEPRO_VALEUR = @c AND ISNULL(c.R_CODEEVEPRO_AVEC_CASIER_JUDICIAIRE, 0) = 1 {exterieure}
            """, ct, new SqlParameter("@c", code), new SqlParameter("@pc", p.Id));
        return await r.ReadAsync(ct);
    }

    /// <summary>Le dépôt de l'évènement survenu ajouté, contrôlé avant toute écriture : son code (catégorie et série du numéro), sa date, le paramètre
    /// de son certificat (null : sans certificat) et le déposant de sa pièce numérisée (null : le document interne). Lot 30 du 09/12/2026.</summary>
    private sealed record DepotPrevu(DepotsPcV2.CodeAvecDepot Code, DateTime Date, EditionsV2.ParametreEdition? Certificat, DepotsPcV2.Deposant? Deposant,
        IReadOnlyList<EditionsEvenementV2.Destinataire> Destinataires);

    /// <summary>La liste des destinataires de la PC ou de la prévention (le tableau des éditions de RIG v2).</summary>
    private static Task<List<EditionsEvenementV2.Destinataire>> ListeDestinatairesAsync(GesteEnCours geste, ProcedureLue p, CancellationToken ct)
        => p.Pc ? EditionsEvenementV2.ListePcAsync(geste, p.Id, ct) : EditionsEvenementV2.ListePreventionAsync(geste, p.Id, ct);

    /// <summary>La réédition d'un survenu enregistré (lot 30b du 09/12/2026) : le certificat de son dépôt (null : l'évènement n'a pas de dépôt).</summary>
    private sealed record ReeditionPrevue(CertificatReedite? Certificat);

    /// <summary>Le certificat de dépôt réédité : son paramètre, le dépôt (id, numéro, numéro source) et son déposant (null : le document interne).</summary>
    private sealed record CertificatReedite(EditionsV2.ParametreEdition Parametre, int IdDepot, string Numero, string Source, DepotsPcV2.Deposant? Deposant);

    /// <summary>
    /// LA RÉÉDITION de <paramref name="cible"/> (ULTCheckBReEditions_ChangementValeur, OPE_EVENEMENT.cs:1263-1271) : son dépôt montré (MetierDepotVisible),
    /// la case « Édition du certificat de dépôt » est cochée et verrouillée, OPE_DEPOT génère le certificat (DEPOT_PC, DEPOT_PRV sur une prévention :
    /// OPE_DEPOT.cs:236-258) au déposant de sa pièce numérisée quand il y en a un (:268-276), sinon au document interne. Rend le refus (son texte) sinon.
    /// </summary>
    private static async Task<(ReeditionPrevue? Prevue, string? Refus)> ReeditionAsync(GesteEnCours geste, ProcedureLue p, EvenementsSaisisPcV2.Evenement cible,
        CancellationToken ct)
    {
        var depots = new List<(int Id, string Numero, string Source)>();
        if ((await EditionsV2.ColonnesAsync(geste, "v2.DEPOT_PC", ct)).Contains("DPTPC_NUMERO_SOURCE"))
            await using (var r = await geste.LireAsync("SELECT DPTPC_ID_DPTPC, ISNULL(DPTPC_NUM_DEPOT, '') AS Numero, ISNULL(DPTPC_NUMERO_SOURCE, '') AS Source " +
                                                       "FROM v2.DEPOT_PC WHERE DPTPC_ID_EVNPR = @e ORDER BY DPTPC_ID_DPTPC", ct, new SqlParameter("@e", cible.Id)))
                while (await r.ReadAsync(ct)) depots.Add((r.GetInt32(0), FormeLigne.Texte(r, "Numero").Trim(), FormeLigne.Texte(r, "Source").Trim()));
        if (depots.Count == 0) return (new ReeditionPrevue(null), null);
        if (depots.Count > 1)
            return (null, $"L'évènement n° {cible.Rang} ({cible.Code}) a {depots.Count} dépôts ({string.Join(", ", depots.Select(d => d.Numero))}) : la V3 ne réédite que " +
                          "le certificat d'un évènement qui n'a qu'un dépôt. Faites-le dans RIG v2.");
        var codeParametre = p.Pc ? DepotsPcV2.ParametreCertificat : DepotsPcV2.ParametreCertificatPrevention;
        if (await EditionsV2.ParametreAsync(geste, codeParametre, ct) is not { } parametre)
            return (null, $"Le paramètre d'édition {codeParametre} (certificat de dépôt) n'existe pas dans la base du greffe : RIG v2 ne peut pas rééditer le certificat.");
        // Le déposant de la pièce numérisée (EVNPR_ID_DEPOSANT_GED, un mandataire en mission sur la procédure), s'il n'est pas « AUTRE » (:268-276).
        DepotsPcV2.Deposant? deposant = null;
        var colEv = await EditionsV2.ColonnesAsync(geste, "v2.EVENEMENT_PROCEDURE", ct);
        if (colEv.Contains("EVNPR_ID_DEPOSANT_GED") && colEv.Contains("EVNPR_TYPE_DEPOSANT_GED")
            && (await EditionsV2.ColonnesAsync(geste, "v2.GERER_PC", ct)).Contains("GRRPC_FONCTION_PC"))
        {
            var porteur = p.Pc ? "PRCLL" : "PREVE";
            var reference = (await EditionsV2.ColonnesAsync(geste, "v2.GERER_PC", ct)).Contains("GRRPC_NUMERO_INTERNE") ? "g.GRRPC_NUMERO_INTERNE" : "CAST(NULL AS varchar(40))";
            (string Fonction, int Id, string Abrege, string? Reference)? organe = null;
            await using (var r = await geste.LireAsync($"""
                SELECT TOP (1) g.GRRPC_FONCTION_PC, g.GRRPC_ID_MNDPC, ISNULL(RTRIM(m.MNDPC_ABREGE), '') AS Abrege, {reference} AS Reference
                FROM v2.EVENEMENT_PROCEDURE AS ev
                JOIN v2.GERER_PC AS g ON g.GRRPC_ID_MNDPC = ev.EVNPR_ID_DEPOSANT_GED AND g.GRRPC_ID_{porteur} = @p AND ISNULL(g.GRRPC_FIN_MISSION, 0) = 0
                JOIN v2.MANDATAIRE_PC AS m ON m.MNDPC_ID_MNDPC = g.GRRPC_ID_MNDPC
                WHERE ev.EVNPR_ID_EVNPR = @e AND ev.EVNPR_AVEC_PIECE_NUMERISE = 1 AND ISNULL(ev.EVNPR_TYPE_DEPOSANT_GED, '') <> 'AUTRE'
                ORDER BY g.GRRPC_NUM_ORDRE
                """, ct, new SqlParameter("@p", p.Id), new SqlParameter("@e", cible.Id)))
                if (await r.ReadAsync(ct))
                    organe = (FormeLigne.Texte(r, "GRRPC_FONCTION_PC").Trim(), r.GetInt32(1), FormeLigne.Texte(r, "Abrege"),
                              r["Reference"] is string s && s.Trim().Length > 0 ? s.Trim() : null);
            if (organe is { } o) deposant = await DepotsPcV2.OrganeAsync(geste, o.Fonction, o.Id, o.Abrege, o.Reference, ct);
        }
        var (idDepot, numero, source) = depots[0];
        return (new ReeditionPrevue(new CertificatReedite(parametre, idDepot, numero, source, deposant)), null);
    }

    /// <summary>La devise du greffe (ref.Greffe.Monnaie) : celle d'une ligne de chiffres créée sans devise (ChiffresPc.Sauve, :235-238).
    /// Vide si le greffe n'en a pas ou si la colonne manque, comme RIG v2.</summary>
    internal static async Task<string?> DeviseGreffeAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (await BodaccV2.CodeGreffeAsync(geste, ct) is not { } greffe) return null;
        if (!(await EditionsV2.ColonnesAsync(geste, "ref.Greffe", ct)).Contains("Monnaie")) return null;
        await using var r = await geste.LireAsync("SELECT TOP (1) Monnaie FROM ref.Greffe WHERE Code = @g", ct,
            new SqlParameter("@g", greffe));
        return await r.ReadAsync(ct) && !r.IsDBNull(0) ? r.GetString(0).Trim() : null;
    }

    /// <summary>Le resultat du recalcul du forfait : le forfait resultant, et ce que RIG v2 dit a l'agent (une case decochee, une case recochee d'office,
    /// un avertissement non bloquant).</summary>
    internal sealed record ForfaitCalcule(bool Forfait, bool Decochee, bool CocheOffice, bool Avertir);

    /// <summary>
    /// Le forfait d'une PC, recalcule comme RIG v2 le fait a chaque changement de sa date d'ouverture ou de son forfait : MAJForfait
    /// (OPE_PROCEDURE_COLLECTIVE.cs:693-733) et recupForfaitPC (ProcedureCollective.cs:3310-3352). Une PC en retablissement, ou dont une solution LIJI
    /// date d'apres 2006, est au forfait. Une liquidation (solution LJ, ouverture d'apres 2006) tombant dans les mois et jours du parametrage
    /// (FORFAIT_PC_LJ_NB_MOIS, FORFAIT_PC_LJ_NB_JOURS, 0 si absent) est au forfait ; au-dela de quatre mois, elle n'y est plus (decochee si elle y
    /// etait). Une PC sans cloture ni sauvegarde, que la regle met au forfait, est recochee d'office. Sans regle, le forfait reste celui de l'agent.
    /// </summary>
    internal static ForfaitCalcule CalculerForfait(ProcedureLue p, bool forfaitSaisi, int nbMois, int nbJours)
    {
        var debut2006 = new DateTime(2006, 1, 1);
        var isForfait = false;
        var isForfaitPossible = false;
        if (p.RetablissementProfessionnel is not null) isForfait = true;
        else if (p.CodeSolution?.StartsWith("LIJI", StringComparison.Ordinal) == true && p.Solution is { } s1 && s1 >= debut2006) isForfait = true;
        else if (p.CodeSolution2?.StartsWith("LIJI", StringComparison.Ordinal) == true && p.Solution2 is { } s2 && s2 >= debut2006) isForfait = true;

        var decochee = false;
        // recupForfaitPC (ProcedureCollective.cs:3312) : une PC sauvegardee n'est pas recalculee ; une solution LJ se lit seule (sinon la seconde).
        if (p.Sauvegarde is null && p.Ouverture is { } ouverture && ouverture >= debut2006)
        {
            var solution = p.CodeSolution?.StartsWith("LJ", StringComparison.Ordinal) == true ? p.Solution
                : p.CodeSolution2?.StartsWith("LJ", StringComparison.Ordinal) == true ? p.Solution2 : null;
            var liquidee = p.CodeSolution?.StartsWith("LJ", StringComparison.Ordinal) == true || p.CodeSolution2?.StartsWith("LJ", StringComparison.Ordinal) == true;
            if (liquidee && solution is { } date)
            {
                // Au-dela de quatre mois : hors forfait, et « PC facturée au forfait » se decoche (ProcedureCollective.cs:3327-3333).
                if (date >= ouverture.AddMonths(4)) { isForfait = false; isForfaitPossible = false; decochee = forfaitSaisi; }
                else if (date <= ouverture.AddDays(nbJours).AddMonths(nbMois)) isForfait = true;
                else isForfaitPossible = true;
            }
        }

        // MAJForfait (OPE_PROCEDURE_COLLECTIVE.cs:715-733) : une case decochee par la regle, une case recochee d'office, un avertissement.
        var forfait = forfaitSaisi;
        var cocheOffice = false;
        if (decochee) forfait = false;
        else if (isForfait && !forfait && p.CodeCloture is null) { forfait = true; cocheOffice = true; }
        var avertir = !isForfaitPossible && !isForfait && forfait;
        return new ForfaitCalcule(forfait, decochee, cocheOffice, avertir);
    }

    /// <summary>MAJActeSaisine (ProcedureCollective.cs:2915-2920) : l'acte de saisine vide de la PC = celui de sa premiere instance de type 08,
    /// par date de saisine.</summary>
    private static async Task ActeSaisineAsync(GesteEnCours geste, int idPc, CancellationToken ct)
        => await geste.EcrireAsync("""
            UPDATE v2.PROCEDURE_COLLECTIVE SET
                PRCLL_CODE_ACTE_PROCE = (SELECT TOP (1) i.INSTN_CODE_ACTE_PROCE FROM v2.INSTANCE AS i
                                         WHERE i.INSTN_ID_PRCLL = @id AND i.INSTN_TYPE_INSTANCE = '08'
                                         ORDER BY i.INSTN_DATE_SAISINE_GREFFE, i.INSTN_ID_INSTN),
                PRCLL_DATE_ACTE = (SELECT TOP (1) i.INSTN_DATE_ACTE FROM v2.INSTANCE AS i
                                   WHERE i.INSTN_ID_PRCLL = @id AND i.INSTN_TYPE_INSTANCE = '08'
                                   ORDER BY i.INSTN_DATE_SAISINE_GREFFE, i.INSTN_ID_INSTN)
            WHERE PRCLL_ID_PRCLL = @id AND PRCLL_CODE_ACTE_PROCE IS NULL
              AND EXISTS (SELECT 1 FROM v2.INSTANCE AS i WHERE i.INSTN_ID_PRCLL = @id AND i.INSTN_TYPE_INSTANCE = '08')
            """, ct, new SqlParameter("@id", idPc));

    /// <summary>
    /// Ce que ProcedureCollective.Sauve (:2959-2965) recalcule a chaque sauvegarde d'une PC, hors fiche : son etat (recupEtatPC), son type
    /// (recupTypePC) et son acte de saisine (MAJActeSaisine). Pour une sauvegarde faite par un autre geste (l'integration d'une creance,
    /// CreancesPcV2) ; la fiche, elle, les ecrit avec sa propre mise a jour pour les tracer. Une prevention n'a ni etat ni type.
    /// </summary>
    internal static async Task RecalculerAsync(GesteEnCours geste, ProcedureLue p, CancellationToken ct)
    {
        if (!p.Pc) return;
        await geste.EcrireAsync("UPDATE v2.PROCEDURE_COLLECTIVE SET PRCLL_ETAT_PC = @etat, PRCLL_TYPE_PC = @type WHERE PRCLL_ID_PRCLL = @id", ct,
            new SqlParameter("@etat", EtatPc(p)), new SqlParameter("@type", TypePc(p)), new SqlParameter("@id", p.Id));
        await ActeSaisineAsync(geste, p.Id, ct);
    }

    /// <summary>recupEtatPC (ProcedureCollective.cs:3189-3229), sur la PC lue : null = colonne NULL (isNull de RIG v2).</summary>
    internal static string EtatPc(ProcedureLue p)
    {
        var cloture = p.CodeCloture ?? "";
        var solution = p.CodeSolution ?? "";
        if (cloture is "CEP" or "FRJDB" or "FSADB") return "5";
        if (p.CodeCloture is not null && p.Cloture is not null && p.Ouverture is null && p.RetablissementProfessionnel is null
            && p.Sauvegarde is null && p.SortieDeCrise is null) return "N";
        if (p.CodeCloture is not null) return cloture == "PCINF" ? "7" : "3";
        if (solution.StartsWith("LIJ", StringComparison.Ordinal) || solution.StartsWith("LJ", StringComparison.Ordinal)
            || solution.StartsWith("ELJ", StringComparison.Ordinal) || solution.StartsWith("CS", StringComparison.Ordinal)) return "2";
        if (p.CodeSolution is not null) return "4";
        if (p.Ouverture is not null) return "1";
        if (p.SortieDeCrise is not null) return "15";
        if (p.Sauvegarde is not null) return "10";
        if (p.RetablissementProfessionnel is not null) return "14";
        // « Si tout est null, PC non ouverte » : le code solution est forcement NULL ici (les branches au-dessus l'ont pris).
        return "N";
    }

    /// <summary>recupTypePC (ProcedureCollective.cs:3236-3266), sur la PC lue.</summary>
    internal static string TypePc(ProcedureLue p)
    {
        var type = "0";
        if (p.Ouverture is { } ouverture)
            type = ouverture < new DateTime(1967, 7, 14) ? "9" : ouverture < new DateTime(1986, 1, 1) ? "6" : "1";
        else if (p.SortieDeCrise is not null) type = "15";
        else if (p.Sauvegarde is not null) type = "10";
        else if (p.RetablissementProfessionnel is not null) type = "14";
        string s1 = p.CodeSolution ?? "", s2 = p.CodeSolution2 ?? "";
        if (s1 is "LIJI" or "LIJIS" || s2 is "LIJI" or "LIJIS" or "ELJ") type = "3";
        else if (s1 is "LJ" or "LJCS" || s2 is "LJ" or "LJCS") type = "2";
        else if (s1 == "LIJIR" || s2 == "LIJIR") type = "5";
        else if (s1 is "LB" or "LBRC") type = "7";
        return type;
    }
}
