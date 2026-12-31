using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;
using static RigV3.Serveur.Socle.EcransGeneres.CreationV2;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Comptes annuels » (PROC_DCA) : « Valider le dépôt » des comptes annuels d'UN exercice -- au guichet (DCA), arrive par son flux INPI ou
/// CREFO (DCADEMAT), comptes sociaux (DCA) ou consolides (DCACO) --, ou sa RECLAMATION ou son REFUS. Mode d'emploi : EcrivainEcran.cs ; la
/// liste : LecteurComptesAnnuels.cs ; le depot commun : DepotsRcsV2.cs. Plan « RIG v3 100 % fonctionnel », lot 16, 27/11/2026 ; complete au
/// lot 5 du plan-0b5d53ce (03/12/2026 : reclamation et refus, dematerialise et ses pieces, consolide, presentation simplifiee, recherche par
/// SIREN, controles en champs rouges). Par lot : toute ligne de la grille joue ce meme geste (EcrivainEcran.cs, lot 2 du plan-0b5d53ce).
///
/// SOURCE (ancien RIG) : D:\RigApplication\Source\RIG\DLL\Processus\PROC_DCA (fiche : proc_dca.md, Detail OPE). Chemins relatifs a ce
/// dossier ; RigMetier = D:\RigApplication\Source\Outils\DLL\RigMetier.
///   SAISIES : « Dossier RCS › Numéro de gestion » ou « SIREN » (etape etpRcs, MetierTypeNumeros « Gestion=*;Siren=LAST », PROC_DCA.cs:601 :
///   le dernier dossier de ce SIREN) ; « Dossier RCS › Origine » (« Guichet », ou « Dématérialisé (INPI, CREFO) » : la demande DCADEMAT que
///   son flux a posee, PROC_DCA.cs:463-466, et sa ligne DEMAT_DCA) ; « Exercices › Date de clôture » (un exercice non depose de cette date,
///   sinon la ligne vide de la grille, PROC_DCA.cs:837, qui devient un exercice neuf) ; « Bilan confidentiel », « Résultat confidentiel »,
///   « Présentation simplifiée », « Comptes consolidés » (les cases de la grille, ExerciceDca.cs:50-55, ChoixDCACO) ; « Date d'arrivée »
///   (ultDateArrivee de OPE_ACTES, MetierObligatoire, OPE_ACTES.Designer.cs:104) ; « Malgré les avertissements » (la confirmation de la liste
///   des avertissements de RIG v2) ; l'etape « Réclamation ou refus » (ReclamationRefusV2.cs) ; la facturation (FacturationV2.cs) ; les
///   editions (EditionsRcsV2.cs). La date de depot est celle du jour (FT 14088, OPE_ACTES.cs:68-69).
///   Un DCA dematerialise : sans case cochee, les confidentialites et la presentation simplifiee sont celles de son flux, relues dans son XML comme RIG v2 (qui laisse les
///   colonnes DMTDCA_CONFIDENTIALITE... a 0) et proposees cochees a l'ecran (FluxDepotDcaV2.cs ; PROC_DCA.cs:1722-1730). Son payeur donne le client propose, ses references et
///   son courriel ; le courriel au deposant de l'INPI est prepare avec ses editions, jamais envoye d'ici (PROC_DCA.cs:1167-1200).
///   Au guichet, la demande que l'arrivee a posee pour ce dossier est REPRISE au lieu d'etre doublee (« Dossier RCS › Demande en attente » ; DemandeOuverteAsync).
///   CONTROLES, avant toute ecriture (un refus n'ecrit rien) ; chacun met SON champ en rouge (IssueGeste.Champ), les saisies obligatoires
///   toutes a la fois :
///     0. toute saisie remplie hors de celles qu'il lit refuse (SaisiesLues : jamais un depot qui ignore ce que l'agent a saisi) ; les
///        « Pièces jointes » se lisent dans le flux (DEMAT_DCA), elles ne se saisissent pas ;
///     1. le numero (ou le SIREN), la date de cloture et la date d'arrivee sont obligatoires (sans exercice coche : « Vous devez cocher la case
///        « DCA » ou « DCACO »... », ETP_EXERCICES.cs:274-277 ; la date de cloture remplace la case) ; une date d'arrivee apres le jour refuse
///        (OPE_ACTES.cs:153-157). Date d'arrivee vide : le champ rouge PROPOSE celle que RIG v2 pre-remplit (OPE_ACTES.cs:74-80) -- au guichet,
///        Arrivee.GetDateArriveeForProcessusRCS (Demande\Arrivee.cs:77-94 : la date d'arrivee du dernier DCA valide par l'agent dans la
///        journee) ; en dematerialise, la date de creation du flux qui attend (DMTDCA_DATE_CREATION) ;
///     2. le dossier RCS existe (etpRcs) -- par son numero, sinon par son SIREN ; numero et SIREN saisis doivent designer le meme dossier ; son
///        type RCS a une serie de depot de comptes (ActionRcs.AddDepotRcs, ActionRcs\ActionRcs.cs:194-218 : B1..D2 → RDC / B, A1 A2 → RD5 / K,
///        AC → RD6 / G (INPI), I1 I2 → RD7 / J (INPI)) ;
///     3. « Dématérialisé » : une demande DCADEMAT du dossier attend (qualifiee, interrompue ou reclamee) avec son flux de la meme date de
///        cloture ; « Guichet » ne valide pas une demande du flux ; une reclamation preremplie par l'analyse d'un flux (« Réclamation ou
///        refus › Flux analysé », plan-d1e0a60a lot 22) ne part que sur CE flux (FluxAnalyseAsync) ;
///     4. un exercice DEJA depose a la meme date de cloture refuse, sauf si le dernier depot de cette date etait confidentiel et que le nouveau
///        ne l'est pas, ou avait le resultat confidentiel et que le nouveau n'a ni bilan ni resultat confidentiel (ETP_EXERCICES.cs:161-180) ;
///     5. un exercice sous injonction de deposer (relance IDCA de sa diligence, Exercice.Injonction, RigMetier Depot\Exercice.cs:265-276) : a
///        la validation, son depot REGULARISE l'injonction -- retrait du role par mention ou par ordonnance dans le delai, depot hors delai
///        apres le PV de non-depot, la demande SURV_REGUL, la facture judiciaire ou les frais de la surveillance au depot, les editions
///        (ETP_EXERCICES.cs:132-137, 295-362, 548-600 ; RegularisationInjonctionV2.cs) ; une injonction sans instance, ou un reglage du
///        retrait absent, met le champ en rouge (RIG v2 s'arrete) ;
///     6. LES PIECES d'un DCA dematerialise venu de l'INPI (DematDCA.IsInpi : emetteur INPI ; ETP_EXERCICES.cs:200-268, OPE_EXERCICES.cs:295-
///        335) : le bilan toujours ; la declaration de confidentialite pour un bilan confidentiel (flux confidentiel ou simplifie), un resultat
///        confidentiel ou une presentation simplifiee ; le compte de resultat confidentiel ; le bilan simplifie. Absente : BLOQUANTE a la
///        validation si le greffe l'a regle (DCADEMAT_PJ_MANQUANTE_BLOQUANT, MANQUE_PJ_DCA_INPI_BLOQUANTE pour le bilan), sinon un avertissement ;
///        une case cochee que le flux n'a pas (bilan, resultat confidentiel, presentation simplifiee) est un avertissement, au mot pres ;
///     7. AVERTISSEMENTS (RIG v2 les liste et l'agent poursuit : ErreurValidation.eTypeErreur.Warning) : un autre exercice non depose a +/- 2 mois
///        (ETP_EXERCICES.cs:187-195), une date d'arrivee de plus de trois mois (OPE_ACTES.cs:159-163), un dossier radie, une piece non bloquante,
///        une case contraire au flux. Chacun met son champ en rouge et refuse tant que « Malgré les avertissements » n'est pas coche ;
///     8. la decision et son motif (ReclamationRefusV2.MotifAsync : motif de CODE_MOTIF ouvert au DCA en reclamation, R_CODEMOTIF_DCA_RECL, ou
///        en refus, R_CODEMOTIF_DCA_REF) ; une reclamation ne se facture pas a sa saisie (ses frais vont au depot qui la suivra :
///        RECLAMATION_REFUS_A_FACTURER) : sa facturation saisie refuse ; la reponse a une reclamation exige la date de reception
///        (ETP_RECLAM_REFUS.cs:290-303, :479-480) ;
///     9. la facturation (FacturationV2.PreparerAsync, ou ClientsAsync pour la lettre d'un refus non facture), les editions et l'annonce BODACC
///        (EditionsRcsV2.cs, BodaccV2.cs) ; 10. numerotation : un numero refuse, rien d'ecrit.
///   CE QUI S'ECRIT A LA VALIDATION (ETP_EXERCICES.cs:365-399 et 517-615 ; DossierRCS.AddDCA, RigMetier _Dossier\DossierRCS.cs:205-303) :
///     - l'exercice : neuf (numero d'ordre 1, type « 1 » pour le premier exercice du dossier sinon « 2 » -- regle 01EREXE --, etat DCA « 00 »,
///       etat info « 1 »), ou celui de la grille ; dates limites d'AGO (cloture + delai de tenue) et de depot (+ 2 mois) au dernier jour du mois,
///       depose, plus de demande de reclamation. Delai de tenue (InscritPM.GetDelaiTenueAgo, InscritPM.cs:537-539) : 6 mois pour une personne
///       physique, sinon INSPM_DELAI_TENUE_AGO si la forme juridique a ADelaiTenueAgoVariable, sinon 6 ;
///     - le depot (DepotsRcsV2.EcrireAsync) : action du registre « DCA » ou « DCADEMAT » (AddActionRcs, DossierRCS.cs:227), depot numerote lie a
///       l'exercice, saisie simplifiee, etat VAX « 0101 », confidentialites et presentation simplifiee, son DEMAT_DCA (DPTRC_ID_DMTDCA,
///       ActionRcs.cs:239) ; il ANNULE le dernier depot du meme evenement (DCA ou DCACO) de l'exercice, qui le REMPLACE ; les pieces BILA (1),
///       CONFI (2) si bilan confidentiel, CONFI (2) et RESUL (3) si resultat confidentiel, BILAS (2) et SIMPL (3) si presentation simplifiee
///       (DossierRCS.cs:243-261) ; l'evenement RCS DCA ou DCACO ; la demande validee -- neuve au guichet, celle du flux en dematerialise
///       (DMTDCA_ARCHIVAGE_ETAT « 1 », ETP_EXERCICES.cs:547-551), celle de la reclamation a laquelle il repond (date de reception sur le dernier
///       detail de son evenement attendu, motifs survenus) ;
///     - la diligence de l'exercice, s'il en a une, close regularisee : date de regularisation, etat « 9 » (ETP_EXERCICES.cs:563-567) ;
///     - LA FACTURE DU DEPOT (FacturationV2.cs, lot 3) : les articles du DCA (ArticlesAsync : FacturationDca.GetArticlesDepotDeComptes,
///       RigMetier\DCA\FacturationDca.cs:98-213 -- 21-DCADEMAT et 902 en dematerialise, sans 821 ni lettre pour une demande de l'INPI sauf
///       reglage) et les relances facturees de l'exercice (RelancesAFacturerAsync : ETP_EXERCICES.cs:526-544, marquees facturees :481-515),
///       tarifes a la date d'arrivee ; les frais de reclamation et de refus (FacturationDca.GetArticlesReclamEtRefusNonFactures,
///       FacturationDca.cs:444-477) : « Ajout frais refus » coche, les refus non factures du dossier, sinon ceux d'UN refus (ArticlesRefusAsync :
///       21-RCDCARET, 26-50, 26-51 ou 26-51-1, la lettre) ; « Ajout frais réclamation » coche, les reclamations non facturees de la demande (la
///       reponse a une reclamation), sinon celles d'UNE reclamation (ArticlesReclamationAsync : 21-RCDCAREC et sa lettre) ; une demande de
///       l'INPI n'a pas ces cases (PROC_DCA.cs:428-434) ; refus et reclamations portent le numero de la facture, case cochee ou non
///       (ETP_EXERCICES.cs:684-699) ; le client (saisi, celui du dernier DCA facture, sinon le siege), le client d'expedition,
///       l'encaissement, la facture ; ses controles refusent AVANT toute ecriture (erreurs du champ de l'etape « Facturation »).
///     - LES EDITIONS du depot (EditionsRcsV2.cs, lot 4 ; PROC_DCA._DoGenererLesEditions, PROC_DCA.cs:1050-1165 : Editions) : lettre d'envoi,
///       facture, certificat de depot (LOT2_CDCA_CERTIF_DEP_DEMAT en dematerialise, :1103-1107), lettre d'avertissement d'une cloture hors date
///       statutaire (LOT1_AMCLOT2_DEMAT pour une demande de l'INPI, :1110-1115), bordereaux (reglage DCA_IMP_BNUM), KBis ; dans la file
///       differee du reglage DCA_EDITION ; un DCA dematerialise hors INPI (CREFO) les genere SANS IMPRESSION, ils partent par EDI
///       (_GenererDemandeEdition, :1296-1302). Le TABLEAU DES EDITIONS de RIG v2 (EditionsRcsV2.ChampTableau, repasse du lot 47) : « Vérifier »
///       le pose -- document, destinataire, envoi ; le Kbis sans impression n'y est pas, comme RIG v2 (IsEditionAbsenteDuTableau) -- et
///       l'agent en retire une ligne (le bordereau du mandataire a la sienne) ou en change le destinataire (l'abrege d'un client du greffe) ;
///     - la LETTRE D'AVERTISSEMENT d'une cloture hors date statutaire : son edition, et la diligence ADCA de l'action avec sa relance du jour
///       (DossierRCS.cs:298-303) ;
///     - L'ANNONCE BODACC d'une personne morale (BodaccV2.cs ; ActionRcs.AddBodaccDCA, ActionRcs.cs:257-333), son descriptif de confidentialite
///       ou de presentation simplifiee (:327-329).
///   CE QUI S'ECRIT A LA RECLAMATION OU AU REFUS (ETP_EXERCICES.cs:365-480 ; PROC_DCA.cs:603-634, 924-1048 ; ReclamationRefusV2.cs) :
///     - l'exercice neuf s'il n'existe pas (non depose) ; en reclamation EXRCC_ID_DMND_RECLA = la demande, en refus il est vide (FT 15989) ;
///     - la demande : neuve (DCA) ou celle du flux ou de la reclamation, etat N (reclamee) ou O (refusee), plus en cours, son dossier, son nom
///       « designation (date de cloture) », ses parametres « DateCloture=...;ID_EXERCICE=... » (FT 14026) -- sans action ni depot (mesure dans
///       RIG_DEV le 03/12/2026 : 447 des 699 refus DCA depuis 2025 n'ont pas d'action, aucun n'a de depot) ;
///     - l'evenement attendu « PDCA » (PROC_DCA.cs:598), son detail N ou O et le motif (ReclamationRefusV2.EcrireAsync) ;
///     - la reclamation a facturer plus tard (lettre simple ; dematerialise « D », sauf INPI) ; le refus a facturer plus tard s'il n'est pas
///       facture (LS, LRAR, D : ETP_EXERCICES.cs:455-473) ; le flux d'un refus dematerialise, DMTDCA_ARCHIVAGE_ETAT « 0 » (:476-479) ;
///     - la FACTURE DU REFUS si le greffe facture les refus (DCA_GENERE_FACTURE_REFUS = 1 : le bouton « Facturer » enfonce, PROC_DCA.cs:144-148) :
///       _ArticlesRefus (PROC_DCA.cs:334-386 : 21-RCDCARET, 21-RCDCARET-LRAR ou 21-DCADEMATRET, 26-50 / 26-51 / 26-51-1, frais d'envoi 804, 809 ou
///       801 selon le reglage) et les relances facturees sur refus (FACTURER_RELANCE_SUR_REFUS_DCA) ; ses frais sur l'evenement attendu ;
///     - LA LETTRE : de reclamation LOT1_ARECLAREJ_6_IMP (7 en dematerialise), de refus LOT1_ARECLARET_8_IMP (GetCodeEditionRefusDca, :1210-1238 :
///       LOT1_ARECLARET_6_IMP en dematerialise CREFO, REFUS_DCA_DEMAT_DIR ou _STD -- apres une reclamation -- de l'INPI), au client d'expedition,
///       la source a la date de cloture ; la facture du refus facture (DCA_FACTURE_DCA, DCA_FACTURE_DCA_DEMAT_REFUS d'une demande de l'INPI) ;
///       immediates, sauf un refus ou une reclamation dematerialise que DCA_COURRIER_REFUS_DIFFERE met en differe ; la lettre de refus d'une
///       demande de l'INPI sans DCA_COURRIER_REFUS_INPI n'est pas imprimee (:943-948).
///   Le refus par lettre RECOMMANDEE (DCA_LRAR_REFUS = 1, EnvoiRefusLRAR, PROC_DCA.cs:172-176) : le titre 21-RCDCARET-LRAR au guichet et les
///   frais 809 (_ArticlesRefus, :346-348, :375-376), aucune file differee (:949), la facture DCA_FACTURE_DCA meme pour l'INPI (:997), le
///   refus a facturer plus tard en mode « LRAR » (ETP_EXERCICES.cs:462-466) et, au guichet, l'edition LRAR_RCS de source la demande avec
///   sa LETTRE_RECOMMANDEE (_DoAddDemandeEditionLRAR, :1008-1011, :1240-1290 ; LettreRecommandeeAsync). Les pseudo-variables DCARET_FACTURE et DATE_CLOTURE (PROC_DCA.cs:985-994) ne sont pas ecrites : RIG v2 les
///   enregistre hors de sa transaction (Sauve(null)) et RIG_DEV n'en garde aucune pour ses refus (mesure le 03/12/2026, demande 6979195).
/// Traces : famille « dossier » -- le depot (« a cree »), l'exercice (« a cree » ou « a modifie »), la reclamation ou le refus.
/// </summary>
// fix-ok: mesure le 27/11/2026 (banc-r4-rouge.log, PROC_DCA.gestes blocs 6 a 9) -- la date d'arrivee etait celle du jour, sans
// source (RIG v2 la fait saisir), et les etapes « Réclamation ou refus » et « Pièces jointes », saisissables a l'ecran, n'etaient pas
// lues : un motif de refus donnait un depot valide. Une seule cause, des saisies non lues : les controles 0 et 1 les lisent.
// fix-ok: extension, pas un correctif (lot 3, plan-0b5d53ce, 03/12/2026) -- le depot etait valide sans facture (NON REPRIS mesure dans le
// message du bloc 11 de PROC_DCA.gestes) ; la facture s'ajoute par FacturationV2.cs (controle 5, puis ecriture apres le depot).
// fix-ok: extension, pas un correctif (lot 4, plan-0b5d53ce, 03/12/2026) -- le depot ne posait ni editions ni annonce BODACC (NON REPRIS,
// mesure rouge au banc : PROC_DCA.gestes blocs 11 a 23, 21 echecs avant ce lot) ; EditionsRcsV2.cs et BodaccV2.cs les ecrivent (controle 6).
// fix-ok: extension, pas un correctif (lot 5, plan-0b5d53ce, 03/12/2026) -- la reclamation, le refus, le DCADEMAT, le DCACO, la presentation
// simplifiee et la recherche par SIREN etaient refuses ou absents (NON REPRIS de cet en-tete, blocs 8 et 10 du banc) : ils s'ecrivent ici.
// fix-ok: extension, pas un correctif (lot 5, 2e reprise, 03/12/2026) -- le refus en recommande (DCA_LRAR_REFUS) etait refuse « pas encore
// ecrite par la V3 » ; mesure au banc : PROC_DCA.gestes bloc 52 (reglage 1) rouge avant (message ?), vert apres avec LETTRE_RECOMMANDEE et LRAR_RCS.
// fix-ok: extension, pas un correctif (lot 5, 4e passage, 03/12/2026) -- le depot d'un exercice sous injonction etait refuse (controle 5,
// « que la V3 n'écrit pas encore ») : RegularisationInjonctionV2.cs l'ecrit ; banc PROC_DCA.gestes blocs 54 a 56 (ordonnance, mention, hors
// delai avec la surveillance payee au depot), jumeau refuse bloc 5 (injonction sans instance).
internal sealed class EcrivainComptesAnnuels : IEcrivainEcran
{
    internal const string NomEcran = "Comptes annuels";

    /// <summary>Le code processus d'un depot au guichet et d'un depot dematerialise (DMND_CODE_PROSS, ActionRcs).</summary>
    internal const string CodeProcessus = "DCA", CodeDemat = "DCADEMAT";

    /// <summary>Le type de l'evenement attendu d'une reclamation de DCA (etpReclamRefus.TypeEvenement, PROC_DCA.cs:598).</summary>
    internal const string TypeEvenementAttendu = "PDCA";

    /// <summary>Les etapes et champs du descripteur PROC_DCA (FonctionsRetrouvees.cs), au mot pres.</summary>
    internal const string EtapeDossier = "Dossier RCS", EtapeExercices = "Exercices", EtapePieces = "Pièces jointes",
                          EtapeReclamation = ReclamationRefusV2.Etape;

    internal const string ChampNumero = "Numéro de gestion", ChampSiren = "SIREN", ChampOrigine = "Origine", ChampCloture = "Date de clôture",
                          ChampBilanConfidentiel = "Bilan confidentiel", ChampResultatConfidentiel = "Résultat confidentiel",
                          ChampSimplifiee = "Présentation simplifiée", ChampConsolides = "Comptes consolidés", ChampArrivee = "Date d'arrivée",
                          ChampMalgre = "Malgré les avertissements", ChampDemande = "Demande en attente";
    internal const string ChampFrais = "Frais de réclamation";

    /// <summary>« Demande en attente » : ce qu'on y tape pour ouvrir une demande neuve malgre celle qui attend au guichet.</summary>
    internal const string DemandeNeuve = "neuve";

    /// <summary>« Réclamation ou refus › Flux analysé » (plan-d1e0a60a, lot 22) : le flux DEMAT_DCA dont l'analyse a prérempli la réclamation
    /// (« Réclamer avec ces motifs » du panneau « Analyse du dépôt », l'outil dca-reclamer de Jarvitel) ; vide, une réclamation saisie à la main.
    /// Propre au DCA : les autres procédures de l'étape « Réclamation ou refus » (ReclamationRefusV2.Saisies) ne l'ont pas.</summary>
    internal const string ChampFluxAnalyse = "Flux analysé";

    /// <summary>Les origines de la liste « Dossier RCS › Origine » (les groupes de l'ecran).</summary>
    internal const string OrigineGuichet = "Guichet", OrigineDemat = "Dématérialisé (INPI, CREFO)";

    /// <summary>Les pieces d'un DCA dematerialise (les fichiers de DEMAT_DCA), les champs de l'etape « Pièces jointes ».</summary>
    internal const string PieceBilan = "Bilan", PieceConfidentialite = "Déclaration de confidentialité", PieceResultat = "Compte de résultat confidentiel",
                          PieceSimplifie = "Bilan simplifié";

    /// <summary>Les identifiants des editions du DCA (EditionPrevue.Case). L'ecran n'a plus de case « Sans ... » (repasse du lot 47,
    /// 11/12/2026) : l'agent retire une edition du TABLEAU DES EDITIONS de RIG v2 (EditionsRcsV2.ChampTableau), une ligne par edition --
    /// le bordereau du mandataire a la sienne, distincte du bordereau de numerisation.</summary>
    internal const string SansLettreEnvoi = "Sans lettre d'envoi", SansFacture = "Sans facture", SansCertificat = "Sans certificat de dépôt",
                          SansAvertissement = "Sans lettre d'avertissement", SansBordereau = "Sans bordereau de numérisation",
                          SansBordereauMandataire = "Sans bordereau du mandataire", SansKbis = "Sans Kbis",
                          SansLettreDecision = "Sans lettre de réclamation ou de refus", SansLettreRecommandee = "Sans lettre recommandée";

    /// <summary>Le refus d'une piece saisie a la main (controle 0).</summary>
    internal const string PiecesLues = "Les pièces jointes d'un dépôt dématérialisé se lisent dans son flux INPI ou CREFO (DEMAT_DCA) : rien ne s'y saisit.";

    /// <summary>Les seules saisies que l'ecrivain lit. Toute autre saisie remplie refuse le geste (controle 0) : un champ ignore donnerait un
    /// depot qui ne dit pas ce que l'agent a saisi (mesure le 27/11/2026 : PROC_DCA.gestes bloc 10, rouge avant ce controle).</summary>
    private static readonly HashSet<string> SaisiesLues =
    [
        GesteEcran.Cle(EtapeDossier, ChampNumero), GesteEcran.Cle(EtapeDossier, ChampSiren), GesteEcran.Cle(EtapeDossier, ChampOrigine),
        GesteEcran.Cle(EtapeDossier, ChampDemande), GesteEcran.Cle(EtapeReclamation, ChampFrais), GesteEcran.Cle(EtapeReclamation, ReclamationRefusV2.ChampAutresMotifs),
        GesteEcran.Cle(EtapeExercices, ChampCloture), GesteEcran.Cle(EtapeExercices, ChampBilanConfidentiel),
        GesteEcran.Cle(EtapeExercices, ChampResultatConfidentiel), GesteEcran.Cle(EtapeExercices, ChampSimplifiee),
        GesteEcran.Cle(EtapeExercices, ChampConsolides), GesteEcran.Cle(EtapeExercices, ChampArrivee), GesteEcran.Cle(EtapeExercices, ChampMalgre),
        .. FacturationV2.Saisies, GesteEcran.Cle(FacturationV2.Etape, FacturationV2.ChampModeFacturation),
        GesteEcran.Cle(EditionsRcsV2.Etape, EditionsRcsV2.ChampTableau), .. ReclamationRefusV2.Saisies, GesteEcran.Cle(EtapeReclamation, ChampFluxAnalyse),
        GesteEcran.Cle(EtapeReclamation, ValidationRapideDca.Champ),
    ];

    internal static string SaisieNonLue(string cle) =>
        $"« {cle} » n'est pas lu par « Valider le dépôt » de la V3 : le dépôt l'ignorerait, rien n'est enregistré.";

    /// <summary>Le message des avertissements non confirmes (controle 7).</summary>
    internal const string Confirmer = "Cochez « Exercices › Malgré les avertissements » pour enregistrer quand même, comme on poursuit après la liste des avertissements de RIG v2.";

    public string Procedure => "PROC_DCA";
    public string Ecran => NomEcran;
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Creer];

    /// <summary>Le refus de la meme date de cloture (ETP_EXERCICES.cs:176-177), au mot pres (sans le retour a la ligne final).</summary>
    internal static string MemeCloture(DateTime cloture) =>
        $"Il existe un exercice déposé à la même date de clôture que l'exercice non déposé clos le {cloture:dd/MM/yyyy}.";

    private sealed record ExerciceLu(int Id, DateTime Cloture, bool Depose, int? IdDiligence, int? IdReclamation);

    /// <summary>La demande DCADEMAT du flux et sa ligne DEMAT_DCA : l'origine, l'INPI, ce que le flux declare et ses fichiers.</summary>
    private sealed record DematLu(int IdDemande, int IdDemat, string Origine, bool Inpi, bool Confidentiel, bool ResultatConfidentiel, bool Simplifiee,
                                  bool Bilan, bool Declaration, bool Resultat, bool BilanSimplifie, bool Consolide, bool Illisible)
    {
        /// <summary>La cloture que le deposant a declaree, quand l'agent depose sur un AUTRE exercice ; null : la meme.</summary>
        public DateTime? AutreCloture { get; init; }
    }

    /// <summary>La demande en reclamation de l'exercice (EXRCC_ID_DMND_RECLA, etat N) : son code processus.</summary>
    private sealed record ReclameeLue(int Id, string Code);

    private static bool Coche(string valeur) => valeur is "true" or "1" or "oui" or "Oui";

    private static string Sans(string s) => s.Replace(" ", "", StringComparison.Ordinal);

    // fix-ok: cause mesuree a l'ecran (lot 35, 24/12/2026, LUMIVERT) -- un « Vérifier » refuse perdait les propositions : la case « Bilan confidentiel » restait vide sur un depot que son
    // flux declare confidentiel, et l'agent le croyait public.
    /// <summary>Le geste ; un refus rend aussi les cases que le flux coche (<see cref="GesteEnCours.Proposer"/>) : la confidentialite se voit des le premier « Vérifier ».</summary>
    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (await ValidationRapideDca.RefusAsync(geste, ct) is { } refusRapide) return refusRapide;
        var issue = await JouerSaisieAsync(geste, ct);
        if (issue is IssueGeste.Fait fait && ValidationRapideDca.Demandee(geste)) return await ValidationRapideDca.AvecLaSuivanteAsync(geste, fait, ct);
        if (issue is not IssueGeste.Refus { Propositions.Count: 0 } refus) return issue;
        string[] cases = [.. new[] { ChampBilanConfidentiel, ChampResultatConfidentiel, ChampSimplifiee, ChampConsolides }.Select(c => GesteEcran.Cle(EtapeExercices, c))];
        return refus with { Propositions = geste.Calcule.Propositions.Where(p => cases.Contains(p.Key)).ToDictionary(p => p.Key, p => p.Value) };
    }

    private async Task<IssueGeste> JouerSaisieAsync(GesteEnCours geste, CancellationToken ct)
    {
        string S(string etape, string champ) => ValidationRapideDca.Saisi(geste, etape, champ);
        ChampEnErreur E(string etape, string champ, string message) => IssueGeste.Champ(etape, champ, message);

        // 0. Les saisies non lues, les pieces saisies a la main.
        if (geste.Demande.Valeurs.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v.Value) && v.Key.StartsWith(GesteEcran.Cle(EtapePieces, ""), StringComparison.Ordinal))
            is { Key: { } piece })
            return IssueGeste.Refuser(PiecesLues, [new ChampEnErreur(piece, PiecesLues)]);
        if (geste.Demande.Valeurs.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v.Value) && !SaisiesLues.Contains(v.Key)) is { Key: { } nonLue })
            return IssueGeste.Refuser(SaisieNonLue(nonLue), [new ChampEnErreur(nonLue, SaisieNonLue(nonLue))]);
        var decision = ReclamationRefusV2.Decision(geste);
        var origine = S(EtapeDossier, ChampOrigine);
        if (origine.Length > 0 && origine is not (OrigineGuichet or OrigineDemat))
            return IssueGeste.Refuser(E(EtapeDossier, ChampOrigine, $"« {origine} » n'est pas une origine : « {OrigineGuichet} » ou « {OrigineDemat} »."));
        var demat = origine == OrigineDemat;

        // 1. Les saisies obligatoires, toutes a la fois.
        var erreurs = new List<ChampEnErreur>();
        var numero = Sans(S(EtapeDossier, ChampNumero));
        var siren = Sans(S(EtapeDossier, ChampSiren));
        if (numero.Length == 0 && siren.Length == 0) erreurs.Add(E(EtapeDossier, ChampNumero, Obligatoire($"{EtapeDossier} › {ChampNumero}")));
        DateTime? cloture = null, arrivee = null;
        if (S(EtapeExercices, ChampCloture).Length == 0) erreurs.Add(E(EtapeExercices, ChampCloture, Obligatoire($"{EtapeExercices} › {ChampCloture}")));
        else if (Date(S(EtapeExercices, ChampCloture)) is not { } c)
            erreurs.Add(E(EtapeExercices, ChampCloture, $"« {EtapeExercices} › {ChampCloture} » : date illisible ({S(EtapeExercices, ChampCloture)})."));
        else cloture = c.Date;
        if (S(EtapeExercices, ChampArrivee).Length == 0)
            erreurs.Add(E(EtapeExercices, ChampArrivee, Obligatoire($"{EtapeExercices} › {ChampArrivee}")
                                                       + (!demat && await ArriveeProposeeAsync(geste, ct) is { } proposee
                                                           ? $" RIG v2 propose le {proposee:dd/MM/yyyy}, date d'arrivée de votre dernier dépôt de comptes du jour."
                                                           : "")));
        else if (Date(S(EtapeExercices, ChampArrivee)) is not { } a)
            erreurs.Add(E(EtapeExercices, ChampArrivee, $"« {EtapeExercices} › {ChampArrivee} » : date illisible ({S(EtapeExercices, ChampArrivee)})."));
        else if (a.Date > geste.Maintenant.Date)
            erreurs.Add(E(EtapeExercices, ChampArrivee, "La date d'arrivée doit être antérieure ou égale à la date du jour."));
        else arrivee = a.Date;
        if (erreurs.Count > 0)
            return (IssueGeste.Refus)IssueGeste.Refuser([.. erreurs]) with { Propositions = await PropositionsAsync(geste, numero, siren, demat, ct) };
        var dateCloture = cloture!.Value;
        var dateArrivee = arrivee!.Value;

        // 2. Le dossier RCS (par son numero, sinon par son SIREN : le dernier) et sa serie de depot de comptes.
        DepotsRcsV2.EntiteRcs? dossier;
        if (numero.Length > 0)
        {
            dossier = await DepotsRcsV2.TrouverAsync(geste, numero, ct) is { EstDossier: true } d ? d : null;
            if (dossier is null)
                return IssueGeste.Refuser(E(EtapeDossier, ChampNumero, $"Aucun dossier RCS ne porte le numéro « {numero} » dans la base du greffe."));
            if (siren.Length > 0 && await SirenAsync(geste, dossier.Id, ct) != siren)
                return IssueGeste.Refuser(E(EtapeDossier, ChampSiren, $"Le SIREN « {siren} » n'est pas celui du dossier {FormeLigne.NumeroGestion(dossier.Numero)}."));
        }
        else
        {
            dossier = await ParSirenAsync(geste, siren, ct) is { } trouve ? await DepotsRcsV2.TrouverAsync(geste, trouve, ct) : null;
            if (dossier is not { EstDossier: true })
                return IssueGeste.Refuser(E(EtapeDossier, ChampSiren, $"Aucun dossier RCS ne porte le SIREN « {siren} » dans la base du greffe."));
        }
        // fix-ok: relu avant compilation -- « is not var (a, b, c) » ne refuse jamais (le motif var accepte tout, null compris) : le
        // type RCS sans serie aurait plante plus loin ; « is not { } » refuse bien le null de Numerotation.
        if (Numerotation(dossier.TypeRcs) is not { } numerotation)
            return IssueGeste.Refuser(E(EtapeDossier, ChampNumero,
                $"Le type RCS « {dossier.TypeRcs} » du dossier {dossier.Numero} n'a pas de numérotation de dépôt des comptes annuels dans RIG v2."));
        var (serie, categorie, inpiSerie) = numerotation;
        if (dossier.PersonnePhysique) dossier = dossier with { Designation = await DesignationPersonneAsync(geste, dossier, ct) };

        // 3. Le flux d'un DCA dematerialise ; puis, une reclamation preremplie par l'analyse d'un flux, ce flux-la seulement (FluxAnalyseAsync).
        // Le deposant s'est trompe d'exercice : l'agent choisit celui qui aurait du etre depose (OPE_ACTES.SetUltMauvaiseDateClotureDemat, OPE_ACTES.cs:211-214), et le confirme.
        // fix-ok: cause mesuree au tirage neuf du lot 35 (demande 6909088, flux au 29/02/2024, exercice au 28/02/2024) : la V3 refusait ces depots, 180 sur 15 107 depuis juin 2025.
        DematLu? flux = !demat ? null : await DematAsync(geste, dossier.Id, dateCloture, ct) ?? await DematAsync(geste, dossier.Id, null, ct);
        if (await FluxAnalyseAsync(geste, flux, dateCloture, ct) is { } autreQueLAnalyse) return autreQueLAnalyse;
        if (demat && flux is null)
            return IssueGeste.Refuser(E(EtapeDossier, ChampOrigine,
                $"Aucun dépôt dématérialisé (INPI, CREFO) n'attend pour l'exercice clos le {dateCloture:dd/MM/yyyy} du dossier {FormeLigne.NumeroGestion(dossier.Numero)}."));
        var aucuneCase = !Coche(S(EtapeExercices, ChampBilanConfidentiel)) && !Coche(S(EtapeExercices, ChampResultatConfidentiel))
                         && !Coche(S(EtapeExercices, ChampSimplifiee)) && !Coche(S(EtapeExercices, ChampConsolides));
        var bilanConfidentiel = flux is not null && aucuneCase ? flux.Confidentiel : Coche(S(EtapeExercices, ChampBilanConfidentiel));
        var resultatConfidentiel = flux is not null && aucuneCase ? flux.ResultatConfidentiel : Coche(S(EtapeExercices, ChampResultatConfidentiel));
        var simplifiee = flux is not null && aucuneCase ? flux.Simplifiee : Coche(S(EtapeExercices, ChampSimplifiee));
        var consolides = flux is not null && aucuneCase ? flux.Consolide : Coche(S(EtapeExercices, ChampConsolides));
        var evenement = consolides ? "DCACO" : "DCA";
        // RIG v2 montre les cases du flux cochees (PROC_DCA.cs:1722-1730) : « Vérifier » les coche a l'ecran, l'agent voit qu'un depot est confidentiel avant de le valider.
        if (flux is not null && aucuneCase)
            foreach (var (champ, vaut) in new[] { (ChampBilanConfidentiel, bilanConfidentiel), (ChampResultatConfidentiel, resultatConfidentiel), (ChampSimplifiee, simplifiee), (ChampConsolides, consolides) })
                if (vaut) geste.Proposer(EtapeExercices, champ, "oui");

        // Les exercices du dossier, verrouilles pour le geste.
        var exercices = new List<ExerciceLu>();
        await using (var r = await geste.LireAsync("""
            SELECT e.Id AS EXRCC_ID_EXRCC, e.DateCloture AS EXRCC_DATE_CLOTURE, CONVERT(bit, ISNULL(e.EstDepose, 0)) AS Depose, e.IdDiligence AS EXRCC_ID_DLGRC, e.IdDemandeReclamation AS EXRCC_ID_DMND_RECLA
            FROM rcs.Exercice AS e WITH (UPDLOCK) WHERE e.IdDossier = @d ORDER BY e.Id
            """, ct, new SqlParameter("@d", dossier.Id)))
            while (await r.ReadAsync(ct))
                exercices.Add(new ExerciceLu(r.GetInt32(0), r.GetDateTime(1).Date, r["Depose"] is true, Entier(r["EXRCC_ID_DLGRC"]), Entier(r["EXRCC_ID_DMND_RECLA"])));
        var cible = exercices.FirstOrDefault(e => !e.Depose && e.Cloture == dateCloture);
        // fix-ok: cause mesuree au troisieme tirage du lot 35 (demande 6654468) -- reclamee sur l'exercice que le deposant avait declare, puis deposee sur un autre : la V3 la cherchait sur
        // l'exercice depose et refusait la reponse. RIG v2 garde la demande du flux, quel que soit l'exercice (37 depots depuis juin 2025).
        var reclamee = (cible?.IdReclamation is { } idReclamee ? await ReclameeAsync(geste, idReclamee, ct) : null)
                       ?? (flux is not null ? await ReclameeAsync(geste, flux.IdDemande, ct) : null);
        var (ouverte, refusOuverte) = await DemandeOuverteAsync(geste, dossier.Id, flux is null && reclamee is null, ct);
        if (refusOuverte is not null) return IssueGeste.Refuser(E(EtapeDossier, ChampDemande, refusOuverte));
        if (ValidationRapideDca.Demandee(geste) && (flux is null || reclamee?.Id != flux.IdDemande)) return IssueGeste.Refuser(ValidationRapideDca.PasUneRegularisation);

        // 4. Un exercice deja depose a la meme date (ETP_EXERCICES.cs:161-180).
        var deposes = exercices.Where(e => e.Depose && e.Cloture == dateCloture).Select(e => e.Id).ToArray();
        if (deposes.Length > 0 && await DernierDepotAsync(geste, deposes, evenement, ct) is { } dernier
            && !((dernier.Confidentiel && !bilanConfidentiel) || (dernier.ResultatConfidentiel && !bilanConfidentiel && !resultatConfidentiel)))
            erreurs.Add(E(EtapeExercices, ChampCloture, MemeCloture(dateCloture)));

        // 5. L'injonction de deposer : a la validation, ce que le depot en regularisera (RegularisationInjonctionV2.PreparerAsync).
        RegularisationInjonctionV2.Preparation? injonction = null;
        if (decision.Length == 0 && cible?.IdDiligence is { } diligence)
        {
            var (preparee, _, refusInjonction) = await RegularisationInjonctionV2.PreparerAsync(geste, diligence, "SDCA", dateArrivee, ct);
            if (refusInjonction is not null) erreurs.Add(E(EtapeExercices, ChampCloture, refusInjonction));
            injonction = preparee;
        }

        // 6. Les pieces du flux et ses cases (ETP_EXERCICES.cs:200-268, OPE_EXERCICES.cs:295-335).
        var avertissements = new List<ChampEnErreur>();
        if (flux is not null)
        {
            var valider = decision.Length == 0;
            var bloquant = valider && await FacturationV2.ReglageAsync(geste, "DCADEMAT_PJ_MANQUANTE_BLOQUANT", ct) == "1";
            var bilanBloquant = await FacturationV2.ReglageAsync(geste, "MANQUE_PJ_DCA_INPI_BLOQUANTE", ct) == "1";
            void Piece(bool bloque, string champ, string message) => (bloque ? erreurs : avertissements).Add(E(EtapePieces, champ, message));
            if (bilanConfidentiel && !flux.Confidentiel)
                avertissements.Add(E(EtapeExercices, ChampBilanConfidentiel, "La case 'comptes confidentiels' est cochée alors que le DCADEMAT a été reçu non confidentiel. Si la déclaration de confidentialité et le bilan ont étés scannés ensemble, veuillez les imprimer et les rescanner"));
            if (resultatConfidentiel && !flux.ResultatConfidentiel)
                avertissements.Add(E(EtapeExercices, ChampResultatConfidentiel, "La case 'résultat confidentiel' est cochée alors que le DCADEMAT a été reçu sans confidentialité du résultat. Si la déclaration de confidentialité, le bilan et le compte de résultat ont étés scannés ensemble, veuillez les imprimer et les rescanner"));
            if (simplifiee && !flux.Simplifiee)
                avertissements.Add(E(EtapeExercices, ChampSimplifiee, "La case ‘présentation simplifiée’ est cochée alors que le DCADEMAT a été reçu sans présentation simplifiée. Si la présentation simplifiée, le bilan et le compte résultat ont été scannés ensemble, veuillez les imprimer et les rescanner en [procédure de numérisation non encore figée]"));
            // La V3 seule (lot 35) : un depot confidentiel publie par erreur ne se rattrape pas -- une case du flux que l'agent n'a pas gardee, ou un flux illisible, se confirme.
            if (flux.Confidentiel && !bilanConfidentiel)
                avertissements.Add(E(EtapeExercices, ChampBilanConfidentiel, "Le flux déclare des comptes confidentiels et la case « Bilan confidentiel » n'est pas cochée : le bilan serait publié"));
            if (flux.ResultatConfidentiel && !resultatConfidentiel)
                avertissements.Add(E(EtapeExercices, ChampResultatConfidentiel, "Le flux déclare un compte de résultat confidentiel et la case « Résultat confidentiel » n'est pas cochée : le résultat serait publié"));
            if (flux.Simplifiee && !simplifiee)
                avertissements.Add(E(EtapeExercices, ChampSimplifiee, "Le flux demande une présentation simplifiée et la case n'est pas cochée : le bilan entier serait publié"));
            if (flux.AutreCloture is { } declaree)
                avertissements.Add(E(EtapeExercices, ChampCloture, $"L'exercice renseigné par le déposant ({declaree:dd/MM/yyyy}) n'est pas celui que vous déposez ({dateCloture:dd/MM/yyyy}) ; s'il s'est trompé, gardez l'exercice qui aurait dû être déposé"));
            if (flux.Illisible)
                avertissements.Add(E(EtapeExercices, ChampBilanConfidentiel, "Le flux de ce dépôt est illisible : contrôlez sa confidentialité dans les pièces avant de valider"));
            if (flux.Inpi)
            {
                if (!flux.Bilan) Piece(bilanBloquant, PieceBilan, "On ne peut déposer de comptes sans bilan.");
                var declaration = (bilanConfidentiel && (flux.Confidentiel || flux.Simplifiee)) || (resultatConfidentiel && flux.ResultatConfidentiel)
                                  || (simplifiee && flux.Simplifiee);
                if (declaration && !flux.Declaration)
                    Piece(bloquant || (bilanBloquant && bilanConfidentiel), PieceConfidentialite, "Il manque la pièce jointe de déclaration de confidentialité. Validation impossible.");
                if (resultatConfidentiel && flux.ResultatConfidentiel && !flux.Resultat)
                    Piece(bloquant || bilanBloquant, PieceResultat, "Il manque la pièce jointe du Compte de Résultat confidentiel. Validation impossible.");
                if (simplifiee && flux.Simplifiee && !flux.BilanSimplifie)
                    Piece(bloquant, PieceSimplifie, "Il manque la pièce jointe du Bilan Simplifié. Validation impossible.");
            }
        }
        if (erreurs.Count > 0) return IssueGeste.Refuser(erreurs.ToArray());

        // 7. Les avertissements de RIG v2, a confirmer.
        if (await RadiationAsync(geste, dossier.Id, ct) is { } radiation)
            avertissements.Insert(0, E(EtapeDossier, ChampNumero, $"Le dossier {FormeLigne.NumeroGestion(dossier.Numero)} est radié depuis le {radiation:dd/MM/yyyy}."));
        var voisin = exercices.FirstOrDefault(e => !e.Depose && e != cible
            && ((e.Cloture < dateCloture && e.Cloture.AddDays(60) > dateCloture) || (e.Cloture > dateCloture && e.Cloture.AddDays(-60) < dateCloture)));
        if (voisin is not null)
            avertissements.Add(E(EtapeExercices, ChampCloture, $"Il existe un exercice non déposé à +/- 2 mois ({voisin.Cloture:dd/MM/yyyy})"));
        if (dateArrivee < geste.Maintenant.Date.AddMonths(-3))
            avertissements.Add(E(EtapeExercices, ChampArrivee, "Veuillez contrôler la date d'arrivée qui semble erronée."));
        var malgre = Coche(S(EtapeExercices, ChampMalgre));
        if (avertissements.Count > 0 && !malgre)
            return IssueGeste.Refuser(string.Join(" ; ", avertissements.Select(a => a.Message.TrimEnd('.'))) + ". " + Confirmer,
                                      [.. avertissements, E(EtapeExercices, ChampMalgre, Confirmer)]);

        var saisie = new Saisie(dossier, dateCloture, dateArrivee, bilanConfidentiel, resultatConfidentiel, simplifiee, evenement, serie, categorie,
                                inpiSerie, flux, cible, exercices, reclamee, avertissements)
        {
            Injonction = injonction, Ouverte = ouverte, Payeur = flux is null ? null : await FluxDepotDcaV2.PayeurAsync(geste, flux.IdDemat, ct),
        };
        return decision.Length > 0 ? await ReclamerOuRefuserAsync(geste, saisie, ct) : await ValiderAsync(geste, saisie, ct);
    }

    /// <summary>Ce que les controles ont retenu, pour la validation ou la decision.</summary>
    private sealed record Saisie(DepotsRcsV2.EntiteRcs Dossier, DateTime Cloture, DateTime Arrivee, bool BilanConfidentiel, bool ResultatConfidentiel,
                                 bool Simplifiee, string Evenement, string Serie, string Categorie, bool InpiSerie, DematLu? Flux, ExerciceLu? Cible,
                                 IReadOnlyList<ExerciceLu> Exercices, ReclameeLue? Reclamee, IReadOnlyList<ChampEnErreur> Avertissements)
    {
        public string Code => Flux is null ? CodeProcessus : CodeDemat;

        /// <summary>L'injonction de deposer que ce depot regularise (controle 5) ; null sans injonction.</summary>
        public RegularisationInjonctionV2.Preparation? Injonction { get; init; }

        /// <summary>La demande que l'arrivee a posee au guichet pour ce dossier (DemandeOuverteAsync) ; null : une demande neuve.</summary>
        public DemandeOuverte? Ouverte { get; init; }

        /// <summary>Le payeur du flux (FluxDepotDcaV2.PayeurAsync) ; null au guichet, ou un flux qui ne le dit pas.</summary>
        public FluxDepotDcaV2.Payeur? Payeur { get; init; }

        /// <summary>La demande que le geste reprend : celle du flux, de la reclamation, ou de l'arrivee ; null : une demande neuve.</summary>
        public int? IdDemandeReprise => Flux?.IdDemande ?? Reclamee?.Id ?? Ouverte?.Id;

        /// <summary>« ALPHA (31/12/2024) » : le nom de la demande (ETP_EXERCICES.cs:114, :127 ; en service au greffe depuis le 28/07/2025).</summary>
        public string NomDemande => $"{Dossier.Designation} ({Cloture:dd/MM/yyyy})";

        /// <summary>Les avertissements confirmes, repris au message de reussite.</summary>
        public string Attention => Avertissements.Count == 0 ? "" : " Attention (confirmé) : " + string.Join(" ; ", Avertissements.Select(a => a.Message.TrimEnd('.'))) + ".";
    }

    // ------------------------------------------------------------ LA VALIDATION DU DEPOT

    private async Task<IssueGeste> ValiderAsync(GesteEnCours geste, Saisie s, CancellationToken ct)
    {
        var (dossier, cloture, cible) = (s.Dossier, s.Cloture, s.Cible);
        // La reponse a une reclamation : la date de reception est obligatoire (ETP_RECLAM_REFUS.cs:290-303, :479-480).
        DateTime? reception = null;
        if (s.Reclamee is not null)
        {
            var texte = ValidationRapideDca.Saisi(geste, EtapeReclamation, ReclamationRefusV2.ChampDateReception);
            if (texte.Length == 0)
                return IssueGeste.Refuser(IssueGeste.Champ(EtapeReclamation, ReclamationRefusV2.ChampDateReception,
                    $"L'exercice clos le {cloture:dd/MM/yyyy} est en réclamation : la date de réception de la réponse est obligatoire pour valider le dépôt."));
            if (Date(texte) is not { } lue || lue.Date > geste.Maintenant.Date)
                return IssueGeste.Refuser(IssueGeste.Champ(EtapeReclamation, ReclamationRefusV2.ChampDateReception,
                    $"« {texte} » n'est pas une date de réception antérieure ou égale à la date du jour."));
            reception = lue.Date;
        }
        else if (Saisi(geste, EtapeReclamation, ReclamationRefusV2.ChampDateReception).Length > 0)
            return IssueGeste.Refuser(IssueGeste.Champ(EtapeReclamation, ReclamationRefusV2.ChampDateReception,
                $"L'exercice clos le {cloture:dd/MM/yyyy} n'est pas en réclamation : la date de réception ne sert qu'à valider la réponse à une réclamation."));
        if (Saisi(geste, EtapeReclamation, ReclamationRefusV2.ChampCodeMotif).Length > 0 || Saisi(geste, EtapeReclamation, ReclamationRefusV2.ChampMotif).Length > 0
            || Saisi(geste, EtapeReclamation, ReclamationRefusV2.ChampAutresMotifs).Length > 0)
            return IssueGeste.Refuser(IssueGeste.Champ(EtapeReclamation, ReclamationRefusV2.ChampDecision,
                "Un motif est saisi sans décision : choisissez « Réclamer » ou « Refuser », ou videz le motif pour valider le dépôt."));

        // 9. La facturation (etpFactuGestcom, DoVerifier ; PROC_DCA.DoGenererLesArticles, PROC_DCA.cs:1968-1980, tarifs a la date d'arrivee).
        var inpiDemande = s.Flux?.Inpi == true;
        var articles = await ArticlesAsync(geste, dossier, cloture, s.BilanConfidentiel || s.ResultatConfidentiel, s.Arrivee, inpiDemande, ct, s.Evenement,
                                           s.Flux is not null);
        var relances = cible?.IdDiligence is { } diligenceRelancee ? await RelancesAFacturerAsync(geste, diligenceRelancee, ct) : [];
        articles.AddRange(relances.Select(r => new FacturationV2.ArticleDemande($"21-RCSDCA{r.Ordre}", 1, $"le {r.Date:dd/MM/yyyy}")));
        // La surveillance payee au depot (SURV_NO_FACT_BY_TYPE_DEC, FT 18040) : les articles du retrait du role a la date d'arrivee.
        if (s.Injonction is { AuDepot: true } auDepot) articles.AddRange(auDepot.ArticlesAuDepot);
        // « Ajout frais refus » et « Ajout frais réclamation » (FacturationDca.GetArticlesReclamEtRefusNonFactures, FacturationDca.cs:444-477) :
        // les refus non factures du dossier, sinon les frais d'UN refus ; les reclamations non facturees de la demande, sinon celles d'UNE
        // reclamation ; une demande de l'INPI n'a pas ces cases (PROC_DCA.cs:428-434).
        var lrarRefus = await FacturationV2.ReglageAsync(geste, "DCA_LRAR_REFUS", ct) == "1";
        var (facturation, refusFacturation) = await FacturationV2.PreparerAsync(geste, dossier, s.Code, articles, s.Arrivee, inpiDemande, ct,
            fraisUnRefus: await ArticlesRefusAsync(geste, s, lrarRefus, ct), fraisUneReclamation: await ArticlesReclamationAsync(geste, s, ct),
            idDemandeEnCours: s.Flux?.IdDemande ?? s.Reclamee?.Id, casesInpi: inpiDemande, demat: s.Flux is not null,
            demandeReclamee: s.Reclamee is not null, clientPropose: await ClientDuFluxAsync(geste, s.Payeur, ct),
            clientDeLAffaire: s.Injonction is { AuDepot: true } payee ? await ClientInjonctionDca.ProposerAsync(geste, payee.IdAffaire, s.Flux?.IdDemande ?? s.Reclamee?.Id, ct) : null);
        if (facturation is null) return refusFacturation!;
        facturation = facturation with { Interlocuteur = await InterlocuteurDuFluxAsync(geste, s.Payeur, facturation.Client, facturation.Interlocuteur, apresReclamation: await DejaReclameeAsync(geste, s, ct), ct) };
        var courriel = inpiDemande ? await FluxDepotDcaV2.ModeleAsync(geste, "INPI_MODELE_EMAIL_DCA", ct) : null;
        // Le MODE du tableau de facturation (« Facturer », « Tarifer » : ULTGroupRadioModeFactu, visible au DCA, OPE_FACTU_GLOBAL.cs:234-256 ;
        // vide : « Facturer »). Tarifer : les articles sont ecrits sans facture (FacturationV2.TarifierAsync, Facture.isTarife), sans edition de
        // la facture (PROC_DCA.cs:1059 : « ne pas générer la demande d'édition si Tarifer est coché ») ; les refus et reclamations ne prennent
        // pas de numero (ETP_EXERCICES.cs:684-699, « s'il y a eu une facture »), les relances sont marquees (la demande est facturee, :483-518).
        // fix-ok: reprise Opus du lot 3 (lot 47 du plan-0b5d53ce, 11/12/2026) -- l'en-tete de FacturationV2 nommait NON REPRIS « le mode
        // « Tarifer » d'un depot RCS » ; le DCA l'offre ici, le socle (TarifierAsync, lot 16) l'ecrit.
        var modeFacturation = Saisi(geste, FacturationV2.Etape, FacturationV2.ChampModeFacturation);
        if (modeFacturation.Length > 0 && modeFacturation is not (FacturationV2.ModeFacturer or FacturationV2.ModeTarifer))
            return FacturationV2.Erreur(FacturationV2.ChampModeFacturation,
                $"« {modeFacturation} » n'est pas un mode de facturation : « {FacturationV2.ModeFacturer} » ou « {FacturationV2.ModeTarifer} ».");
        var tarifer = modeFacturation == FacturationV2.ModeTarifer;
        if (tarifer) geste.Calculer($"Mode « {FacturationV2.ModeTarifer} » : ces articles seront tarifés sans facture ni édition de la facture, facturés plus tard.");
        IEnumerable<EditionsRcsV2.EditionPrevue> SelonMode(IEnumerable<EditionsRcsV2.EditionPrevue> prevues)
            => tarifer ? prevues.Where(p => p.Case != SansFacture) : prevues;

        // Les editions et l'annonce BODACC (lot 4), lues avant toute ecriture.
        // La lettre d'avertissement retiree du tableau, c'est la case « Courrier date de clôture statutaire » decochee de RIG v2 (OPE_ACTES) : ni lettre, ni diligence.
        var avertissement = await LettreAvertissementAsync(geste, dossier, cible, s.Exercices.Count == 0, cloture, ct)
            && EditionsRcsV2.Retenues(geste, [new(SansAvertissement, inpiDemande ? "LOT1_AMCLOT2_DEMAT" : "LOT1_AMCLOT2_1_IMP", 0, EditionsRcsV2.TypeEdition.Differe, null, null)]).Any();
        var reglageEdition = await FacturationV2.ReglageAsync(geste, "DCA_EDITION", ct);
        var reglageBordereau = await FacturationV2.ReglageAsync(geste, "DCA_IMP_BNUM", ct);
        var consolides = s.Evenement == "DCACO";
        var bordereauImprimable = s.Flux is null || (s.BilanConfidentiel && !s.Flux.Confidentiel) || (s.ResultatConfidentiel && !s.Flux.ResultatConfidentiel)
                                  || (s.Simplifiee && !s.Flux.Simplifiee);
        // Le DCA dematerialise hors INPI (CREFO) : ses editions sont generees sans impression, elles partent par EDI (_GenererDemandeEdition,
        // PROC_DCA.cs:1297-1302).
        var edi = s.Flux is not null && !inpiDemande;
        var (parametres, refusEdition) = await EditionsRcsV2.ParametresAsync(geste,
            EditionsRcsV2.Retenues(geste, SelonMode(Editions(0, cloture, avertissement, reglageBordereau, null, null, inpiDemande, s.Simplifiee, consolides, bordereauImprimable, edi))),
            ct, tableau: true);
        if (parametres is null) return refusEdition!;
        // Le tableau des editions de RIG v2 (EditionsRcsV2.ChampTableau) : controle avant toute ecriture, puis propose avec ses destinataires --
        // la facture au client facture, le reste au client d'expedition (un client divers a creer porte le nom que la facture lui donnera).
        {
            var factureA = CourrielDuFlux(geste, s.Payeur, facturation.Client, await AffichageAsync(geste, facturation.Client, -1, ct));
            var envoiA = facturation.Expedition is { } e ? SansCourriel(e, await AffichageAsync(geste, e, -2, ct)) : factureA;
            if (courriel is not null && envoiA?.Courriel is { Length: > 0 } auDeposant) geste.Calculer($"Courriel « {courriel.Sujet} » préparé pour {auDeposant}, sans envoi.");
            var affichees = SelonMode(Editions(0, cloture, avertissement, reglageBordereau, factureA, envoiA, inpiDemande, s.Simplifiee, consolides, bordereauImprimable, edi)).ToList();
            if (await EditionsRcsV2.ControlerTableauAsync(geste, affichees, parametres, ct) is { } refusTableau) return refusTableau;
            EditionsRcsV2.ProposerTableau(geste, affichees, parametres, EditionsRcsV2.FileDifferee(reglageEdition, envoiA));
        }
        BodaccV2.Annonce? annonce = null;
        if (!dossier.PersonnePhysique)
        {
            var (lue, refusBodacc) = await BodaccV2.PreparerAsync(geste, dossier, s.Evenement, ct);
            if (lue is null) return IssueGeste.Refuser(refusBodacc!);
            // L'adresse du siege de l'annonce d'un DCA : celle de l'ETABLISSEMENT REFERENT (ActionRcs.AddBodaccDCA, ActionRcs.cs:343, FT 14179 :
            // DossierRCS.EtablissementReferent -- le siege, ou pour une societe etrangere ou un dossier de type 2 le premier etablissement du
            // ressort, DossierRCS.cs:868-940 ; DestinataireDossierV2.ReferentAsync). BodaccV2 garde le siege pour les autres annonces.
            // fix-ok: reprise Opus du lot 4 (lot 47 du plan-0b5d53ce, 11/12/2026) -- BodaccV2 nommait NON REPRIS « l'etablissement premier
            // du ressort d'une societe etrangere ou d'un dossier de type 2 » ; seul AddBodaccDCA le pose dans RIG v2.
            annonce = lue with { AdresseSiege = await DestinataireDossierV2.AdresseReferentAsync(geste, dossier.Id, ct) };
        }

        // L'exercice : dates limites (DossierRCS.cs:212-216, ETP_EXERCICES.cs:390-393).
        var delai = await DelaiTenueAgoAsync(geste, dossier, ct);
        var limiteAgo = DernierJour(cloture.AddMonths(delai));
        var limiteDepot = DernierJour(cloture.AddMonths(delai + 2));
        int idExercice;
        if (cible is null)
            idExercice = await geste.InsererAsync("rcs.Exercice", "Id", new Dictionary<string, object?>
            {
                ["IdDossier"] = dossier.Id, ["Ordre"] = (short)1, ["TypeExercice"] = s.Exercices.Count == 0 ? "1" : "2",
                ["DateCloture"] = cloture, ["DateLimiteAssemblee"] = limiteAgo, ["DateLimiteDepot"] = limiteDepot,
                ["EstDepose"] = true, ["EtatDca"] = "00",
            }, ct);
        else
        {
            idExercice = cible.Id;
            await geste.EcrireAsync("""
                UPDATE rcs.Exercice SET DateLimiteAssemblee = @ago, DateLimiteDepot = @depot, EstDepose = 1, IdDemandeReclamation = NULL
                WHERE Id = @id
                """, ct, new SqlParameter("@ago", limiteAgo), new SqlParameter("@depot", limiteDepot), new SqlParameter("@id", cible.Id));
        }

        // Le dernier depot du meme evenement de l'exercice, que le nouveau annule (DossierRCS.cs:224-236).
        var precedent = cible is null ? null : await DernierDepotAsync(geste, [cible.Id], s.Evenement, ct);
        var jour = geste.Maintenant.Date;
        var enPlus = new Dictionary<string, object?>
        {
            ["IdExercice"] = idExercice,
            ["EstConfidentiel"] = s.BilanConfidentiel,
            ["EstResultatConfidentiel"] = s.ResultatConfidentiel,
        };
        if (s.Simplifiee || await DemandeClotureeV2.ColonneAsync(geste, "rcs.Depot", "EstPresentationSimplifiee", ct))
            enPlus["EstPresentationSimplifiee"] = s.Simplifiee;
        if (s.Flux is not null) enPlus["IdDepotDemat"] = s.Flux.IdDemat;
        if (precedent is not null) enPlus["NumeroDepotAnnule"] = precedent.Numero;
        var pieces = new List<DepotsRcsV2.PieceDeposee> { new("BILA", 1, true) };
        if (s.BilanConfidentiel) pieces.Add(new("CONFI", 2, true));
        if (s.ResultatConfidentiel) { pieces.Add(new("CONFI", 2, true)); pieces.Add(new("RESUL", 3, false)); }
        if (s.Simplifiee) { pieces.Add(new("BILAS", 2, true)); pieces.Add(new("SIMPL", 3, true)); }

        var (depot, refus) = await DepotsRcsV2.EcrireAsync(geste, new DepotsRcsV2.DepotSaisi(s.Code, dossier, s.Arrivee, jour, s.Categorie, s.Serie,
            // « Déjà à l'INPI » (ActionRcs.cs:239-241 : if (depotRcs.IsInpiDca) envoiInpi = true) : un depot recu de l'INPI ne lui est pas renvoye.
            s.InpiSerie || inpiDemande, Gratuit: false, SaisieSimplifiee: true, s.Evenement, DateEffet: null, TexteEvenement: null, "BILA",
            DateActe: null, DescriptionActe: null)
            { DepotEnPlus = enPlus, Pieces = pieces, IdDemandeExistante = s.IdDemandeReprise, ObjetDuDepot = false, NomDemande = s.NomDemande }, ct);
        if (depot is null) return IssueGeste.Refuser(refus!);
        if (precedent is not null)
            await geste.EcrireAsync("UPDATE rcs.Depot SET NumeroDepotRemplace = @n WHERE Id = @id", ct,
                new SqlParameter("@n", depot.NumeroDepot), new SqlParameter("@id", precedent.Id));
        // La diligence close regularisee (ETP_EXERCICES.cs:563-567) ; le flux archive (:547-551) ; la reclamation repondue.
        if (cible?.IdDiligence is { } aRegulariser)
            await geste.EcrireAsync("UPDATE rcs.Diligence SET DateRegularisation = @m, EtatDiligence = '9' WHERE Id = @id", ct,
                new SqlParameter("@m", geste.Maintenant), new SqlParameter("@id", aRegulariser));
        if (s.Flux is not null)
            await geste.EcrireAsync("UPDATE v2.DEMAT_DCA SET DMTDCA_ARCHIVAGE_ETAT = '1' WHERE DMTDCA_ID_DMTDCA = @id", ct, new SqlParameter("@id", s.Flux.IdDemat));
        if (s.Reclamee is not null && reception is { } dateReception
            && await ReclamationRefusV2.EvenementAsync(geste, s.Reclamee.Id, TypeEvenementAttendu, ct) is { } evenementReclame)
            await ReclamationRefusV2.ReceptionAsync(geste, evenementReclame, dateReception, survenus: true, ct);

        // La facture du depot, preparee au controle 9. La surveillance payee au depot (FT 18040, OPE_EXERCICES.cs:383-412, 466-475) : la
        // demande passe dans l'affaire de l'injonction, dont les articles tarifes prennent le client de la facture.
        if (s.Injonction is { AuDepot: true } injonctionAuDepot && injonctionAuDepot.IdAffaire > 0)
            await geste.EcrireAsync("UPDATE rcs.Demande SET IdAffaire = @a WHERE Id = @id", ct,
                new SqlParameter("@a", injonctionAuDepot.IdAffaire), new SqlParameter("@id", depot.IdDemande));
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
                new FacturationV2.DemandeAFacturer(depot.IdDemande, numeroDemande, idAffaire), ct, s.Injonction is { AuDepot: true } i ? i.Tarifes : null);
            if (facture is null) return IssueGeste.Refuser(refusFacture!);
            idClientFacture = facture.Facture.Client;
        }
        await FluxDepotDcaV2.ExprimerAsync(geste, depot.IdDemande, idClientFacture, facturation.Interlocuteur, ct);
        // ETP_EXERCICES.cs:481-515 (ft 17596) : la demande facturee, les relances facturees sont marquees.
        foreach (var r in relances)
            await geste.EcrireAsync("UPDATE rcs.Relance SET EstFacturee = 1 WHERE Id = @id", ct, new SqlParameter("@id", r.Id));

        // Les editions : la facture au client facture, le reste au client d'expedition, dans la file du reglage DCA_EDITION.
        // Les references du client saisies a la facturation vont sur la lettre d'envoi (et le certificat, qui partage son destinataire),
        // pas sur la facture : AjouterAdresse(Cnx, clientexpe, refCli), PROC_DCA.cs:1044-1050 (FT 14860).
        var references = facturation.Interlocuteur?.References;
        var clientFacture = CourrielDuFlux(geste, s.Payeur, facturation.Client, await EditionsRcsV2.DestinataireAsync(geste, idClientFacture, null, ct));
        var expedition = facturation.Expedition?.Id is { } idExpedition && idExpedition != idClientFacture
            ? SansCourriel(facturation.Expedition, await EditionsRcsV2.DestinataireAsync(geste, idExpedition, references, ct))
            : clientFacture is null || references is null ? clientFacture : clientFacture with { References = references };
        var editions = await EditionsRcsV2.EcrireAsync(geste, dossier,
            [.. EditionsRcsV2.Retenues(geste, SelonMode(Editions(depot.IdDemande, cloture, avertissement, reglageBordereau, clientFacture, expedition, inpiDemande, s.Simplifiee, consolides,
                bordereauImprimable, edi)))],
            parametres, EditionsRcsV2.FileDifferee(reglageEdition, expedition), ct);
        var deposants = courriel is null ? [] : await FluxDepotDcaV2.PreparerCourrielAsync(geste, [.. editions.Select(e => e.Id)], courriel, ct);
        // L'annonce BODACC d'une personne morale (DossierRCS.cs:268-272) et la diligence de la lettre d'avertissement (:298-303).
        int? idAnnonce = annonce is null ? null
            : await BodaccV2.EcrireAsync(geste, annonce, idAction, cloture, BodaccV2.DescriptifDca(s.BilanConfidentiel, s.ResultatConfidentiel, s.Simplifiee), ct);
        int? idAvertissement = avertissement ? await DiligenceAvertissementAsync(geste, idAction, ct) : null;
        // La regularisation de l'injonction (controle 5), apres le depot, sa facture et ses editions (ETP_EXERCICES.cs:553-600, 343-362).
        RegularisationInjonctionV2.Ecrite? regularisation = null;
        if (s.Injonction is { } injonction)
        {
            var (ecrite, refusRegularisation) = await RegularisationInjonctionV2.EcrireAsync(geste, injonction, dossier, depot.IdDemande, s.Arrivee, ct);
            if (ecrite is null) return IssueGeste.Refuser(IssueGeste.Champ(EtapeExercices, ChampCloture, refusRegularisation!));
            regularisation = ecrite;
        }

        var objetExercice = $"l'exercice clos le {cloture:dd/MM/yyyy} du dossier {FormeLigne.NumeroGestion(dossier.Numero)}";
        var nature = s.Evenement == "DCACO" ? "Dépôt des comptes consolidés" : "Dépôt des comptes annuels";
        var message = $"{nature} {depot.NumeroDepot} enregistré dans la base du greffe pour {dossier.Designation} " +
                      $"({FormeLigne.NumeroGestion(dossier.Numero)}), exercice clos le {cloture:dd/MM/yyyy}, arrivée {depot.NumeroArrivee}" +
                      (s.Ouverte is null ? "" : $", demande {s.Ouverte.Numero} du {s.Ouverte.Creee:dd/MM/yyyy} reprise") +
                      (s.Flux is null ? "" : $", flux {s.Flux.Origine} validé") + (s.Reclamee is null ? "" : $", réponse à la réclamation reçue le {reception:dd/MM/yyyy}") +
                      $" ; {(facture is not null ? facture.Message() : tarification!.Message())} ; {EditionsRcsV2.Message(editions)}" + (annonce is null ? "" : $" ; {BodaccV2.Message(annonce)}") +
                      CourrielPrepare(deposants) + (regularisation is null ? "." : $" ; {regularisation.Message}.") + s.Attention;
        return await AvecEditionsAsync(geste, depot.IdDemande, ct, IssueGeste.Ecrit(message, [depot.IdDemande.ToString(CultureInfo.InvariantCulture)],
        [
            DepotsRcsV2.Trace(s.Evenement == "DCACO" ? "dépôt des comptes consolidés" : "dépôt des comptes annuels", depot, dossier, s.Evenement),
            new TraceGeste("dossier", objetExercice, idExercice.ToString(CultureInfo.InvariantCulture), cible is null ? "a cree" : "a modifie",
                cible is null ? null : new Dictionary<string, string> { ["Déposé"] = "non" },
                new Dictionary<string, string>
                {
                    ["Déposé"] = "oui", ["Limite d'AGO"] = limiteAgo.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture),
                    ["Limite de dépôt"] = limiteDepot.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture),
                }),
            .. facture is not null ? facture.Traces(idClientCree) : tarification!.Traces(idClientCree),
            .. EditionsRcsV2.Traces(editions),
            .. Traces(dossier, annonce, idAnnonce, idAvertissement),
            .. regularisation?.Traces ?? [],
        ]));
    }

    // fix-ok: extension, pas un correctif (lot 5, 03/12/2026) -- decision du chef : montrer les editions de la demande apres le geste ;
    // les ecritures du depot, du refus et de la reclamation sont inchangees (banc PROC_DCA vert, 40 blocs).
    /// <summary>Le geste fait, avec les editions que sa demande <paramref name="idDemande"/> a mises dans la file (le tableau des editions
    /// de RIG v2 apres la validation : ResultatGeste.Editions).</summary>
    private static async Task<IssueGeste> AvecEditionsAsync(GesteEnCours geste, int idDemande, CancellationToken ct, IssueGeste issue)
        => issue is IssueGeste.Fait fait ? fait with { Editions = await EditionsV2.DuGesteAsync(geste, [idDemande], ct) } : issue;

    // ------------------------------------------------------------ LA RECLAMATION ET LE REFUS

    private async Task<IssueGeste> ReclamerOuRefuserAsync(GesteEnCours geste, Saisie s, CancellationToken ct)
    {
        var (dossier, cloture) = (s.Dossier, s.Cloture);
        // Le MODE du tableau de facturation, comme au depot (ValiderAsync) : seul le refus FACTURE (DCA_GENERE_FACTURE_REFUS) a un tableau de
        // facturation (MetierFacture = IsFacturerRefus, PROC_DCA.cs:1691) ; « Tarifer » y ecrit les frais du refus sans facture
        // (Facture.isTarife : FacturationV2.TarifierAsync). Une reclamation, ou un refus non facture, n'a pas ce tableau : le champ est en rouge
        // avec les autres saisies de facture (ci-dessous).
        var modeFacturation = Saisi(geste, FacturationV2.Etape, FacturationV2.ChampModeFacturation);
        if (modeFacturation.Length > 0 && modeFacturation is not (FacturationV2.ModeFacturer or FacturationV2.ModeTarifer))
            return FacturationV2.Erreur(FacturationV2.ChampModeFacturation,
                $"« {modeFacturation} » n'est pas un mode de facturation : « {FacturationV2.ModeFacturer} » ou « {FacturationV2.ModeTarifer} ».");
        var tarifer = modeFacturation == FacturationV2.ModeTarifer;
        // 8. La decision, son motif ; une reclamation ne se facture pas a sa saisie.
        var (motif, erreursMotif) = await ReclamationRefusV2.MotifAsync(geste, "EstReclamationComptes", "EstRefusComptes", ct);
        if (motif is null) return IssueGeste.Refuser(erreursMotif.ToArray());
        var (autresMotifs, refusAutres) = await ReclamationRefusV2.AutresMotifsAsync(geste, "EstReclamationComptes", "EstRefusComptes", ct);
        if (refusAutres is not null) return IssueGeste.Refuser(IssueGeste.Champ(EtapeReclamation, ReclamationRefusV2.ChampAutresMotifs, refusAutres));
        var refus = ReclamationRefusV2.Decision(geste) == ReclamationRefusV2.Refuser;
        var etat = refus ? "O" : "N";
        DateTime? reception = null;
        if (Saisi(geste, EtapeReclamation, ReclamationRefusV2.ChampDateReception) is { Length: > 0 } texteReception)
        {
            if (s.Reclamee is null)
                return IssueGeste.Refuser(IssueGeste.Champ(EtapeReclamation, ReclamationRefusV2.ChampDateReception,
                    $"L'exercice clos le {cloture:dd/MM/yyyy} n'est pas en réclamation : la date de réception ne sert qu'à la réponse à une réclamation."));
            if (Date(texteReception) is not { } lue || lue.Date > geste.Maintenant.Date)
                return IssueGeste.Refuser(IssueGeste.Champ(EtapeReclamation, ReclamationRefusV2.ChampDateReception,
                    $"« {texteReception} » n'est pas une date de réception antérieure ou égale à la date du jour."));
            reception = lue.Date;
        }
        // Les frais de reclamation d'une demande de l'INPI (le champ de RIG v2, masque hors INPI).
        var (fraisInpi, refusFrais) = await FraisInpiAsync(geste, s.Flux?.Inpi == true, ct);
        if (refusFrais is not null) return IssueGeste.Refuser(IssueGeste.Champ(EtapeReclamation, ChampFrais, refusFrais));
        var facturerRefus = refus && await FacturationV2.ReglageAsync(geste, "DCA_GENERE_FACTURE_REFUS", ct) == "1";
        var saisiesFacture = new[] { FacturationV2.ChampArticles, FacturationV2.ChampMode, FacturationV2.ChampMontant, FacturationV2.ChampTitre,
                                     FacturationV2.ChampBanque, FacturationV2.ChampPayeur, FacturationV2.ChampFraisReclamation, FacturationV2.ChampFraisRefus,
                                     FacturationV2.ChampModeFacturation };
        if (!facturerRefus && saisiesFacture.FirstOrDefault(c => Saisi(geste, FacturationV2.Etape, c).Length > 0) is { } champFacture)
            return IssueGeste.Refuser(IssueGeste.Champ(FacturationV2.Etape, champFacture, refus
                ? "Le greffe ne facture pas les refus de dépôt de comptes (réglage DCA_GENERE_FACTURE_REFUS) : leurs frais sont facturés avec le dépôt suivant (« Ajout frais refus »)."
                : "Une réclamation n'est pas facturée à sa saisie : ses frais le sont avec le dépôt qui y répond (« Ajout frais réclamation »)."));
        // Le refus par lettre recommandee (EnvoiRefusLRAR, PROC_DCA.cs:172-176) : son titre et ses frais (_ArticlesRefus), son mode a facturer
        // plus tard (ETP_EXERCICES.cs:462-466) et, au guichet, l'edition LRAR_RCS et sa LETTRE_RECOMMANDEE (PROC_DCA.cs:1008-1011).
        var lrar = refus && await FacturationV2.ReglageAsync(geste, "DCA_LRAR_REFUS", ct) == "1";
        if (lrar && s.Flux is null && !await DemandeClotureeV2.TableAsync(geste, "v2.LETTRE_RECOMMANDEE", ct)
            && EditionsRcsV2.Retenues(geste, [new EditionsRcsV2.EditionPrevue(SansLettreRecommandee, "LRAR_RCS", 0, EditionsRcsV2.TypeEdition.Immediat, null, null)]).Any())
            return IssueGeste.Refuser(IssueGeste.Champ(EditionsRcsV2.Etape, EditionsRcsV2.ChampTableau,
                "La base du greffe n'a pas la table des lettres recommandées (LETTRE_RECOMMANDEE) : le refus en recommandé ne peut pas être posé. Retirez la lettre recommandée (LRAR_RCS) du tableau des éditions pour enregistrer le refus sans elle."));

        // La facture du refus (DCA_GENERE_FACTURE_REFUS), ou le client de la lettre (ClientsAsync), lus avant toute ecriture.
        var inpi = s.Flux?.Inpi == true;
        FacturationV2.Preparation? facturation = null;
        FacturationV2.ClientChoisi? client, expeditionChoisie;
        var clientDuFlux = await ClientDuFluxAsync(geste, s.Payeur, ct);
        if (facturerRefus)
        {
            // PROC_DCA.DoGenererLesArticles (PROC_DCA.cs:1785-1796) au refus : GetArticlesTous -- les relances facturees sur refus
            // (ExerciceDca.GetArticlesDepotsEtRelances, RigMetier\DCA\ExerciceDca.cs:269-282 : FACTURER_RELANCE_SUR_REFUS_DCA), puis les frais
            // des cases --, puis les frais du refus lui-meme (_ArticlesRefus).
            var articles = new List<FacturationV2.ArticleDemande>();
            if (s.Cible?.IdDiligence is { } diligence && await FacturationV2.ReglageAsync(geste, "FACTURER_RELANCE_SUR_REFUS_DCA", ct) == "1")
                articles.AddRange((await RelancesAFacturerAsync(geste, diligence, ct)).Select(r => new FacturationV2.ArticleDemande($"21-RCSDCA{r.Ordre}", 1, $"le {r.Date:dd/MM/yyyy}")));
            var fraisDuRefus = await ArticlesRefusAsync(geste, s, lrar, ct);
            var (preparee, refusFacturation) = await FacturationV2.PreparerAsync(geste, dossier, s.Code, articles, s.Arrivee, inpi, ct,
                fraisUnRefus: fraisDuRefus, fraisUneReclamation: await ArticlesReclamationAsync(geste, s, ct),
                idDemandeEnCours: s.Flux?.IdDemande ?? s.Reclamee?.Id, casesInpi: inpi, apresFrais: fraisDuRefus, demat: s.Flux is not null, clientPropose: clientDuFlux);
            if (preparee is null) return refusFacturation!;
            facturation = preparee;
            (client, expeditionChoisie) = (preparee.Client, preparee.Expedition);
        }
        else
        {
            var (lu, expe, refusClient) = await FacturationV2.ClientsAsync(geste, dossier, s.Code, ct, clientDuFlux, demat: s.Flux is not null);
            if (lu is null) return refusClient!;
            (client, expeditionChoisie) = (lu, expe);
        }
        var interlocuteur = await InterlocuteurDuFluxAsync(geste, s.Payeur, client, facturation?.Interlocuteur, apresReclamation: await DejaReclameeAsync(geste, s, ct), ct);
        if (facturation is not null) facturation = facturation with { Interlocuteur = interlocuteur };
        // Le courriel au deposant (PROC_DCA.cs:1175-1186) : une reclamation de l'INPI ; un refus, si le greffe refuse par courriel.
        var courriel = !refus ? inpi ? await FluxDepotDcaV2.ModeleAsync(geste, "INPI_MODELE_EMAIL_DCA_RECLA", ct) : null
            : await FacturationV2.ReglageAsync(geste, inpi ? "DCA_MAIL_REFUS_INPI" : "DCA_MAIL_REFUS", ct) == "1" ? await FluxDepotDcaV2.ModeleAsync(geste, "INPI_MODELE_EMAIL_DCA_REFUS", ct) : null;

        // La lettre et ses parametres d'edition (PROC_DCA.cs:938-1048), lus avant toute ecriture.
        var differe = await FacturationV2.ReglageAsync(geste, "DCA_COURRIER_REFUS_DIFFERE", ct) == "1";
        var editerReclamation = await FacturationV2.ReglageAsync(geste, "DEMAT_EDITER_COURRIER_RECLAMATION", ct) == "1";
        var courrierInpi = await FacturationV2.ReglageAsync(geste, "DCA_COURRIER_REFUS_INPI", ct) == "1";
        var lettre = refus ? await CodeLettreRefusAsync(geste, s, ct) : s.Flux is null ? "LOT1_ARECLAREJ_6_IMP" : "LOT1_ARECLAREJ_7_IMP";
        var type = refus
            ? (inpi && !courrierInpi ? EditionsRcsV2.TypeEdition.Immediat
               : !lrar && s.Flux is not null && differe ? EditionsRcsV2.TypeEdition.Differe : EditionsRcsV2.TypeEdition.Immediat)
            : (s.Flux is not null && differe && editerReclamation ? EditionsRcsV2.TypeEdition.Differe : EditionsRcsV2.TypeEdition.Immediat);
        var imprimer = !(refus && inpi && !courrierInpi);
        var factureEdition = !lrar && inpi ? "DCA_FACTURE_DCA_DEMAT_REFUS" : "DCA_FACTURE_DCA";
        var recommandee = lrar && s.Flux is null ? await LettreRecommandeeAsync(geste, dossier, ct) : null;
        IEnumerable<EditionsRcsV2.EditionPrevue> Prevues(int idDemande, string numeroDemande, EditionsRcsV2.Destinataire? clientFacture,
                                                          EditionsRcsV2.Destinataire? expedition)
        {
            // L'impression (PROC_DCA.cs:949-991) : un refus pose DMNED_IMPRESSION = imprimer sur sa lettre et sa facture (:955, :991) ; une
            // reclamation garde celle de _GenererDemandeEdition -- le parametre, sauf un DCA dematerialise hors INPI, envoye par EDI et
            // genere sans impression (:1296-1302, aucune reprise apres, :1026-1035).
            yield return new(SansLettreDecision, lettre, idDemande, type, cloture.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture), expedition)
                { Imprimer = refus ? imprimer : s.Flux is not null && !inpi ? false : null };
            // L'edition de la facture du refus, « Tarifer » compris : la branche du refus de RIG v2 ne teste que MetierFacture (PROC_DCA.cs:984),
            // a la difference du depot qui l'ecarte en « Tarifer » (TarifOuFact == "F", :1059).
            if (facturerRefus) yield return new(SansFacture, factureEdition, idDemande, type, null, clientFacture) { Imprimer = imprimer };
            // _DoAddDemandeEditionLRAR (PROC_DCA.cs:1240-1290) : l'edition LRAR_RCS (CreateDemandeEditionByParametreGeneration, sans file), de
            // source la demande, libellee de la designation du dossier, au client d'expedition ; sa lettre recommandee avec accuse de reception.
            if (recommandee is { } lr)
                yield return new(SansLettreRecommandee, "LRAR_RCS", idDemande, EditionsRcsV2.TypeEdition.Immediat, lr.Designation, expedition)
                {
                    SourceDemande = true,
                    LettreRecommandee = new Dictionary<string, object?>(lr.Colonnes) { ["LTREC_REFERENCES_3"] = Gauche(numeroDemande, 15) },
                };
        }
        var (parametres, refusEdition) = await EditionsRcsV2.ParametresAsync(geste, EditionsRcsV2.Retenues(geste, Prevues(0, "", null, null)), ct, tableau: true);
        if (parametres is null) return refusEdition!;
        // Le tableau des editions de RIG v2 (EditionsRcsV2.ChampTableau) : la lettre au client d'expedition, la facture du refus au client facture.
        {
            var factureA = CourrielDuFlux(geste, s.Payeur, client, await AffichageAsync(geste, client, -1, ct));
            var envoiA = expeditionChoisie is { } e ? await AffichageAsync(geste, e, -2, ct) : factureA;
            var affichees = Prevues(0, "", factureA, envoiA).ToList();
            if (await EditionsRcsV2.ControlerTableauAsync(geste, affichees, parametres, ct) is { } refusTableau) return refusTableau;
            EditionsRcsV2.ProposerTableau(geste, affichees, parametres,
                type == EditionsRcsV2.TypeEdition.Differe ? EditionsRcsV2.FileDifferee(await FacturationV2.ReglageAsync(geste, "DCA_EDITION", ct), envoiA) : "");
        }

        // L'exercice neuf (ETP_EXERCICES.cs:380-399), non depose.
        int idExercice;
        if (s.Cible is { } cible) idExercice = cible.Id;
        else
        {
            var delai = await DelaiTenueAgoAsync(geste, dossier, ct);
            idExercice = await geste.InsererAsync("rcs.Exercice", "Id", new Dictionary<string, object?>
            {
                ["IdDossier"] = dossier.Id, ["Ordre"] = (short)1, ["TypeExercice"] = s.Exercices.Count == 0 ? "1" : "2",
                ["DateCloture"] = cloture, ["DateLimiteAssemblee"] = DernierJour(cloture.AddMonths(delai)),
                ["DateLimiteDepot"] = DernierJour(cloture.AddMonths(delai + 2)), ["EstDepose"] = false, ["EtatDca"] = "00",
            }, ct);
        }

        // La demande : neuve, celle du flux ou celle de la reclamation ; etat N ou O, plus en cours (FT 14026 : ses parametres).
        int idDemande;
        string numeroDemande;
        int idAffaire;
        var existante = s.IdDemandeReprise;
        if (existante is { } id)
        {
            idDemande = id;
            (numeroDemande, idAffaire, _) = await DemandeAsync(geste, id, ct);
            if (idAffaire == 0 && await DepotsRcsV2.ReprendreDemandeAsync(geste, id, etat, ct) is ({ } reprise, _)) idAffaire = reprise.IdAffaire;
        }
        else
        {
            var (creee, refusDemande) = await CreerDemandeAvecArriveeAsync(geste, CodeProcessus, etat, ct); // fix-ok: lot 18 (plan-0b5d53ce) -- cause mesuree par grep : la demande DCA creee ici n'avait ni arrivee ni ligne du rapport (CreationV2.cs:386)
            if (creee is null) return IssueGeste.Refuser(refusDemande!);
            (idDemande, numeroDemande, idAffaire) = (creee.Id, creee.Numero, creee.IdAffaire);
        }
        var nom = s.NomDemande;
        await geste.EcrireAsync($"""
            UPDATE rcs.Demande SET Etat = @etat, EstEnCours = 0, Nom = LEFT(@nom, 255), NumeroIndicatif = LEFT(@indicatif, 14), EstFacturee = @facture,
                Parametre = LEFT(CONCAT(NULLIF(Parametre, '') + ';', @parametres), 4000) WHERE Id = @id;{DemandesRcs.Lier("IdDossier", "@dossier", "@id")}
            """, ct, new SqlParameter("@etat", etat), new SqlParameter("@dossier", dossier.Id), new SqlParameter("@nom", nom),
            new SqlParameter("@indicatif", dossier.Numero), new SqlParameter("@facture", facturerRefus),
            new SqlParameter("@parametres", $"DateCloture={cloture:dd/MM/yyyy};ID_EXERCICE={idExercice}"), new SqlParameter("@id", idDemande));
        await geste.EcrireAsync("UPDATE rcs.Exercice SET IdDemandeReclamation = @d WHERE Id = @e", ct,
            new SqlParameter("@d", refus ? DBNull.Value : idDemande), new SqlParameter("@e", idExercice));

        // L'evenement attendu, son detail et le motif.
        var ecrite = await ReclamationRefusV2.EcrireAsync(geste, idDemande, TypeEvenementAttendu, etat, motif, reception, ct, fraisInpi, autresMotifs);
        if (refus) await ReclamationRefusV2.RetournerAsync(geste, idDemande, geste.Maintenant, ct);

        // La facture du refus -- ou sa tarification (« Tarifer ») --, sinon le client de la lettre.
        FacturationV2.Facturation? facture = null;
        FacturationV2.Tarification? tarification = null;
        int? idClientCree = null;
        int idClient;
        if (facturation is not null && tarifer)
        {
            // Les frais du refus sur l'evenement attendu : le TTC de la facture, tarifee comme facturee (CalculerFraisRefusInpi,
            // FacturationDca.cs : demande.facture.FACTU_MONTANT_TTC, la facture de la demande quel que soit son mode).
            (tarification, idClientCree) = await FacturationV2.TarifierAsync(geste, facturation, new FacturationV2.DemandeAFacturer(idDemande, numeroDemande, idAffaire), ct);
            idClient = facturation.Client.Id ?? idClientCree!.Value;
            await ReclamationRefusV2.FraisRefusAsync(geste, ecrite.IdEvenement, tarification.Ttc, ct);
        }
        else if (facturation is not null)
        {
            var (ecrite2, cree, refusFacture) = await FacturationV2.EcrireAsync(geste, facturation, new FacturationV2.DemandeAFacturer(idDemande, numeroDemande, idAffaire), ct);
            if (ecrite2 is null) return IssueGeste.Refuser(refusFacture!);
            (facture, idClientCree, idClient) = (ecrite2, cree, ecrite2.Facture.Client);
            await ReclamationRefusV2.FraisRefusAsync(geste, ecrite.IdEvenement, ecrite2.Facture.Ttc, ct);
        }
        else
        {
            (idClient, var abregeCree) = await FacturationV2.ClientAsync(geste, client!, ct);
            if (abregeCree is not null) idClientCree = idClient;
        }
        // La reclamation ou le refus a facturer plus tard (ETP_EXERCICES.cs:404-473).
        // Un refus parti par courriel (DCA_MAIL_REFUS) ne laisse aucun frais d'envoi au depot suivant (RIG v2, fiche 2694, ETP_EXERCICES.cs:464-472).
        var parCourriel = refus && s.Flux is null && await FacturationV2.ReglageAsync(geste, "DCA_MAIL_REFUS", ct) == "1";
        var mode = s.Flux is not null ? "D" : parCourriel ? "MAIL" : lrar ? "LRAR" : "LS";
        int? aFacturer = null;
        // ETP_EXERCICES.cs:423-438 : une reclamation de l'INPI sans frais n'est pas a facturer.
        if (!refus && !(inpi && fraisInpi is null or 0))
            aFacturer = await ReclamationRefusV2.AFacturerAsync(geste, dossier, idDemande, idExercice, s.Code, "N", mode, ct);
        else if (refus && facturation is null)
            aFacturer = await ReclamationRefusV2.AFacturerAsync(geste, dossier, idDemande, idExercice, s.Code, "O", mode, ct);
        if (refus && s.Flux is not null)
            await geste.EcrireAsync("UPDATE v2.DEMAT_DCA SET DMTDCA_ARCHIVAGE_ETAT = '0' WHERE DMTDCA_ID_DMTDCA = @id", ct, new SqlParameter("@id", s.Flux.IdDemat));

        // La lettre (et la facture), au client d'expedition (la facture au client facture).
        await FluxDepotDcaV2.ExprimerAsync(geste, idDemande, idClient, interlocuteur, ct);
        var destinataireFacture = CourrielDuFlux(geste, s.Payeur, client!, await EditionsRcsV2.DestinataireAsync(geste, idClient, null, ct));
        var destinataire = expeditionChoisie?.Id is { } idExpe && idExpe != idClient ? SansCourriel(expeditionChoisie, await EditionsRcsV2.DestinataireAsync(geste, idExpe, null, ct)) : destinataireFacture;
        var editions = await EditionsRcsV2.EcrireAsync(geste, dossier, [.. EditionsRcsV2.Retenues(geste, Prevues(idDemande, numeroDemande, destinataireFacture, destinataire))],
            parametres, type == EditionsRcsV2.TypeEdition.Differe ? EditionsRcsV2.FileDifferee(await FacturationV2.ReglageAsync(geste, "DCA_EDITION", ct), destinataire) : "", ct);
        var deposants = courriel is null ? [] : await FluxDepotDcaV2.PreparerCourrielAsync(geste, [.. editions.Select(e => e.Id)], courriel, ct);

        var quoi = refus ? "Refus" : "Réclamation";
        var message = $"{quoi} du dépôt des comptes de l'exercice clos le {cloture:dd/MM/yyyy} {(refus ? "enregistré" : "enregistrée")} pour {dossier.Designation} " +
                      $"({FormeLigne.NumeroGestion(dossier.Numero)}), demande {numeroDemande}, motif {motif.Code} : {motif.Texte}" + string.Concat(autresMotifs.Select(m => $", {m.Code} : {m.Texte}")) +
                      (facture is not null ? $" ; {facture.Message()}" : tarification is not null ? $" ; {tarification.Message()}"
                       : refus ? " ; non facturé (frais à facturer avec le dépôt suivant)" : aFacturer is null ? " ; sans frais" : " ; frais à facturer avec le dépôt qui y répondra") +
                      $" ; {EditionsRcsV2.Message(editions)}{CourrielPrepare(deposants)}." + s.Attention;
        var objet = $"{(refus ? "le refus" : "la réclamation")} du dépôt des comptes de l'exercice clos le {cloture:dd/MM/yyyy} du dossier {FormeLigne.NumeroGestion(dossier.Numero)}";
        return await AvecEditionsAsync(geste, idDemande, ct, IssueGeste.Ecrit(message, [idDemande.ToString(CultureInfo.InvariantCulture)],
        [
            new TraceGeste("dossier", objet, idDemande.ToString(CultureInfo.InvariantCulture), existante is null ? "a cree" : "a modifie", null,
                new Dictionary<string, string>
                {
                    ["État"] = refus ? "Refus" : "Réclamation", ["Motif"] = $"{motif.Code} : {motif.Texte}", ["Événement attendu"] = TypeEvenementAttendu,
                    ["À facturer plus tard"] = aFacturer is null ? "non" : "oui",
                }),
            .. (facture?.Traces(idClientCree) ?? tarification?.Traces(idClientCree) ?? []),
            .. EditionsRcsV2.Traces(editions),
        ]));
    }

    /// <summary>
    /// Les frais d'UN refus (FacturationDca.GetArticlesRefus, RigMetier\DCA\FacturationDca.cs:326-382 ; PROC_DCA._ArticlesRefus, PROC_DCA.cs:
    /// 346-349) -- ceux du refus facture, et ceux qu'« Ajout frais refus » facture sans refus non facture : le titre 21-DCADEMATRET (dematerialise, FT 17224) ou 21-RCDCARET
    /// (commentaire « designation - date de cloture ») ; 26-51 si bilan ou resultat confidentiel, 26-51-1 pour une presentation simplifiee,
    /// sinon 26-50 ; les frais d'envoi : une demande de l'INPI, 801 si DCA_COURRIER_REFUS_INPI ; un refus par courriel (DCA_MAIL_REFUS), aucun ;
    /// sinon 809 pour un refus en recommande (DCA_LRAR_REFUS, <paramref name="lrar"/> : titre 21-RCDCARET-LRAR au guichet), 801 en
    /// dematerialise, 804 au guichet.
    /// </summary>
    private static async Task<List<FacturationV2.ArticleDemande>> ArticlesRefusAsync(GesteEnCours geste, Saisie s, bool lrar, CancellationToken ct)
    {
        var articles = new List<FacturationV2.ArticleDemande>
        {
            new(s.Flux is not null ? "21-DCADEMATRET" : lrar ? "21-RCDCARET-LRAR" : "21-RCDCARET", 1, $"{s.Dossier.Designation} - {s.Cloture:dd/MM/yyyy}"),
            new(s.BilanConfidentiel || s.ResultatConfidentiel ? "26-51" : s.Simplifiee ? "26-51-1" : "26-50", 1),
        };
        if (s.Flux?.Inpi == true)
        {
            if (await FacturationV2.ReglageAsync(geste, "DCA_COURRIER_REFUS_INPI", ct) == "1") articles.Add(new("801", 1));
        }
        else if (await FacturationV2.ReglageAsync(geste, "DCA_MAIL_REFUS", ct) != "1")
            articles.Add(new(lrar ? "809" : s.Flux is not null ? "801" : "804", 1));
        return articles;
    }

    /// <summary>
    /// Les frais d'UNE reclamation (FacturationDca.GetArticlesReclamation, RigMetier\DCA\FacturationDca.cs:384-415) : 21-RCDCAREC, commentaire
    /// « designation - date de cloture » ; la lettre : une demande de l'INPI, 801 si DEMAT_EDITER_COURRIER_RECLAMATION vaut 1 ; un autre DCA
    /// dematerialise, 902 ; au guichet, 801.
    /// </summary>
    private static async Task<List<FacturationV2.ArticleDemande>> ArticlesReclamationAsync(GesteEnCours geste, Saisie s, CancellationToken ct)
    {
        var articles = new List<FacturationV2.ArticleDemande> { new("21-RCDCAREC", 1, $"{s.Dossier.Designation} - {s.Cloture:dd/MM/yyyy}") };
        if (s.Flux?.Inpi == true)
        {
            if (await FacturationV2.ReglageAsync(geste, "DEMAT_EDITER_COURRIER_RECLAMATION", ct) == "1") articles.Add(new("801", 1));
        }
        else articles.Add(new(s.Flux is not null ? "902" : "801", 1));
        return articles;
    }

    /// <summary>Le destinataire d'une edition tel que le tableau des editions le montre avant l'ecriture : le client choisi
    /// (EditionsRcsV2.DestinataireAsync), ou -- client divers que la facture va creer -- son nom, sous un identifiant provisoire
    /// <paramref name="provisoire"/> (negatif : il ne sert qu'a ranger les lignes par destinataire, rien n'est ecrit).</summary>
    private static async Task<EditionsRcsV2.Destinataire?> AffichageAsync(GesteEnCours geste, FacturationV2.ClientChoisi? c, int provisoire, CancellationToken ct)
        => c is null ? null
           : c.Id is { } id ? await EditionsRcsV2.DestinataireAsync(geste, id, null, ct)
           : new EditionsRcsV2.Destinataire(provisoire, string.Join(" ", new[] { c.Nom, c.Prenom ?? "" }.Where(x => x.Length > 0)), null, null, "", false);

    /// <summary>La lettre recommandee d'un refus (_DoAddDemandeEditionLRAR, PROC_DCA.cs:1242-1276) : sa designation (celle de l'edition) et
    /// ses colonnes avant l'edition.</summary>
    private sealed record Recommandee(string Designation, IReadOnlyDictionary<string, object?> Colonnes);

    /// <summary>
    /// La LETTRE RECOMMANDEE d'un refus au guichet (_DoAddDemandeEditionLRAR, PROC_DCA.cs:1240-1290 ; LettreRecommandee.
    /// CreateAndInsertLettreRecommandee, RigMetier Edition\LettreRecommandee.cs:41-47) : lettre (LTREC_LETTRE), du jour, avec accuse de
    /// reception, taux R1 ; l'adresse de l'etablissement referent du dossier (RelancesRsurv.AdresseReferentAsync) ; le dossier ; une personne
    /// morale par sa denomination (70 caracteres), une personne physique par sa civilite, son prenom et son nom d'usage (InscritPP : la V3
    /// lit l'entreprise du dossier, rcs.Identite -- nom d'usage, sinon patronyme) ; references : le numero de gestion, l'agent (son nom,
    /// ses initiales s'il depasse 15 caracteres -- UTLST_INITIALES n'est pas repris dans soc.Compte, la V3 prend la premiere lettre du prenom
    /// et du nom), le numero de la demande (pose par Prevues). Le numero de recommande reste vide : le service d'edition le donne
    /// (DMNED_NUM_LRAR, DemandeEdition.cs:1316-1321).
    /// </summary>
    private static async Task<Recommandee> LettreRecommandeeAsync(GesteEnCours geste, DepotsRcsV2.EntiteRcs dossier, CancellationToken ct)
    {
        var (adresse, _) = await RelancesRsurv.AdresseReferentAsync(geste, dossier.Id, ct);
        var colonnes = new Dictionary<string, object?>
        {
            ["LTREC_DATE"] = geste.Maintenant.Date, ["LTREC_ID_ADRBS"] = adresse, ["LTREC_ID_DSRCS"] = dossier.Id,
            ["LTREC_REFERENCES_1"] = Gauche(dossier.Numero, 15), ["LTREC_AVEC_ACCUSE_RECEPTION"] = true, ["LTREC_TAUX_RECOMMANDATION"] = "R1",
            ["LTREC_LETTRE"] = true,
        };
        string designation;
        if (!dossier.PersonnePhysique) colonnes["LTREC_DENOMINATION"] = designation = Gauche(dossier.Designation, 70);
        else
        {
            string civilite = "", prenom = "", nom = "";
            await using (var r = await geste.LireAsync("""
                SELECT ISNULL(e.Civilite, ''), ISNULL(e.Prenom, ''), ISNULL(NULLIF(LTRIM(RTRIM(e.NomUsage)), ''), ISNULL(e.Patronyme, ''))
                FROM rcs.Dossier AS d JOIN rcs.Identite AS e ON e.Id = d.IdIdentite WHERE d.Id = @d
                """, ct, new SqlParameter("@d", dossier.Id)))
                if (await r.ReadAsync(ct)) (civilite, prenom, nom) = (r.GetString(0).Trim(), r.GetString(1).Trim(), r.GetString(2).Trim());
            colonnes["LTREC_CIVILITE"] = Gauche(civilite, 7);
            colonnes["LTREC_PRENOM"] = Gauche(prenom, 35);
            colonnes["LTREC_NOM"] = Gauche(nom, 70);
            designation = $"{civilite} {nom} {prenom}";
        }
        var agent = geste.Agent.NomAffiche.Trim();
        colonnes["LTREC_REFERENCES_2"] = agent.Length <= 15 ? agent
            : string.Concat(agent.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(m => char.ToUpperInvariant(m[0])));
        return new Recommandee(designation, colonnes);
    }

    // fix-ok: causes mesurees (lots 33 et 35 du plan-9ec7f16d, 24/12/2026, 40 depots de RIG_DEV rejoues) -- la V3 proposait le client du dernier depot au lieu du payeur du flux, sans ses
    // references ni son courriel (D7, D9), ne preparait aucun courriel (D4), et ouvrait une seconde demande quand l'arrivee en avait pose une (D8).
    /// <summary>Le client du flux, que RIG v2 propose (FluxDepotDcaV2.ClientAsync) ; null au guichet ou quand l'agent en a choisi un.</summary>
    internal static async Task<FacturationV2.ClientChoisi?> ClientDuFluxAsync(GesteEnCours geste, FluxDepotDcaV2.Payeur? payeur, CancellationToken ct)
        => payeur is not { } p || Saisi(geste, FacturationV2.Etape, FacturationV2.ChampClient).Length > 0 ? null : await FluxDepotDcaV2.ClientAsync(geste, p, ct);

    /// <summary>La demande a-t-elle deja ete reclamee ? RIG v2 ne reprend alors plus les references du paiement (5 depots sur 1 633).</summary>
    private static async Task<bool> DejaReclameeAsync(GesteEnCours geste, Saisie s, CancellationToken ct)
        => s.Flux is not null && await ReclamationRefusV2.EvenementAsync(geste, s.Flux.IdDemande, TypeEvenementAttendu, ct) is not null;

    /// <summary>Les zones « Références client » et « Courriel du client » preremplies du payeur quand il est le client facture (OPE_FACTU_RCS.cs, _CreateClientFromInfosDemat) : l'agent les
    /// voit a « Vérifier » ; non touchees, elles valent. Le courriel du flux devient celui de ce client (FDDA 17931).</summary>
    internal static async Task<FacturationV2.Interlocuteur?> InterlocuteurDuFluxAsync(GesteEnCours geste, FluxDepotDcaV2.Payeur? payeur, FacturationV2.ClientChoisi client,
        FacturationV2.Interlocuteur? saisi, bool apresReclamation, CancellationToken ct)
    {
        // « - » : l'agent ne veut aucune reference, malgre celle du paiement.
        if (saisi?.References == "-") (saisi, apresReclamation) = (saisi with { References = null }, true);
        if (payeur is not { } p || !p.Est(client)) return saisi;
        var references = saisi?.References ?? (apresReclamation ? null : p.Reference);
        if (saisi?.References is null && references is not null) geste.Proposer(FacturationV2.Etape, FacturationV2.ChampReferences, references);
        string? courriel = saisi?.Courriel;
        if (Saisi(geste, FacturationV2.Etape, FacturationV2.ChampCourriel).Length == 0 && p.Courriel is { } duFlux && client.Type != "C")
        {
            geste.Proposer(FacturationV2.Etape, FacturationV2.ChampCourriel, duFlux);
            string? actuel = null;
            if (client.Id is { } id)
                await using (var r = await geste.LireAsync("SELECT RTRIM(Email) FROM rec.Client WHERE Id = @c", ct, new SqlParameter("@c", id)))
                    if (await r.ReadAsync(ct) && !r.IsDBNull(0)) actuel = r.GetString(0);
            if (!string.Equals(actuel, duFlux, StringComparison.OrdinalIgnoreCase)) courriel = duFlux;
        }
        return references is null && saisi?.Attention is null && courriel is null ? null : new(references, saisi?.Attention, courriel);
    }

    /// <summary>Le destinataire <paramref name="d"/>, client facture, au courriel du flux : c'est a lui que RIG v2 ecrit (97 % des depots), sauf un autre client choisi qui a deja le sien,
    /// ou un courriel saisi.</summary>
    internal static EditionsRcsV2.Destinataire? CourrielDuFlux(GesteEnCours geste, FluxDepotDcaV2.Payeur? payeur, FacturationV2.ClientChoisi client, EditionsRcsV2.Destinataire? d)
        => d is not null && payeur is { Courriel: { } duFlux } p && Saisi(geste, FacturationV2.Etape, FacturationV2.ChampCourriel).Length == 0
           && (p.Est(client) || string.IsNullOrWhiteSpace(d.Courriel)) ? d with { Courriel = duFlux } : d;

    /// <summary>Un client divers choisi pour la seule EXPEDITION part sans son courriel : RIG v2 le recopie sans lui (OPE_FACTU_RCS._SetComFactureDtoCliExp, OPE_FACTU_RCS.cs:155-167 :
    /// civilite, nom, prenom, adresse). RIG_DEV, juin 2025 a mars 2026 : 318 lettres sans courriel sur 320 alors que le client en a un ; un client en compte garde le sien.</summary>
    internal static EditionsRcsV2.Destinataire? SansCourriel(FacturationV2.ClientChoisi expedition, EditionsRcsV2.Destinataire? d) => d is not null && expedition.Type == "D" ? d with { Courriel = null } : d;

    internal static string CourrielPrepare(IReadOnlyList<string> adresses)
        => adresses.Count == 0 ? "" : $" ; courriel préparé pour {string.Join(", ", adresses)}, non envoyé";

    /// <summary>
    /// Les frais de reclamation d'une demande de l'INPI (OPE_EVT_ATTENDU.DoInitZoneSaisie, OPE_EVT_ATTENDU.cs:40-64) : saisis, sinon le TTC des articles du reglage
    /// DCA_INPI_CODE_ARTICLE_RECLAM (« 21-1;801 » par defaut ; « - » : aucuns frais). Null au guichet et en CREFO : la zone n'y existe pas.
    /// </summary>
    internal static async Task<(decimal? Frais, string? Refus)> FraisInpiAsync(GesteEnCours geste, bool inpi, CancellationToken ct)
    {
        var texte = Saisi(geste, EtapeReclamation, ChampFrais);
        if (!inpi) return texte.Length == 0 ? (null, null) : (null, "Seule une demande venue de l'INPI porte des frais de réclamation : videz ce champ.");
        if (texte.Length > 0)
            return decimal.TryParse(texte.Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out var saisis) && saisis >= 0
                ? (decimal.Round(saisis, 2), null) : (null, $"« {texte} » n'est pas un montant.");
        var reglage = (await FacturationV2.ReglageAsync(geste, "DCA_INPI_CODE_ARTICLE_RECLAM", ct))?.Trim();
        if (string.IsNullOrEmpty(reglage)) reglage = "21-1;801";
        var frais = reglage == "-" ? 0m : await FacturationV2.MontantTtcAsync(geste,
            [.. reglage.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(c => new FacturationV2.ArticleDemande(c, 1))], geste.Maintenant.Date, ct);
        geste.Proposer(EtapeReclamation, ChampFrais, frais.ToString("0.00", CultureInfo.InvariantCulture));
        return (frais, null);
    }

    /// <summary>La demande DCA que l'arrivee a posee au guichet et que personne n'a encore traitee.</summary>
    private sealed record DemandeOuverte(int Id, string Numero, DateTime Creee);

    /// <summary>
    /// LA DEMANDE OUVERTE AU GUICHET que RIG v2 rouvre au lieu d'en creer une (l'agent la choisit dans la liste des demandes, PROC_DCA prend Processus.demande : ETP_EXERCICES.cs:107-112) :
    /// 4 259 des 8 855 DCA valides depuis 2025 naissent de l'arrivee. Qualifiee ou interrompue, sans depot ; une demande vide laissee par un ecran ferme (262 dans RIG_DEV : ni dossier, ni
    /// arrivee) n'en est pas une. Vide : la plus ancienne du dossier, que « Vérifier » montre ; un numero : celle-la, meme si son dossier n'est pas encore connu ; « neuve » : aucune.
    /// </summary>
    private static async Task<(DemandeOuverte? Demande, string? Refus)> DemandeOuverteAsync(GesteEnCours geste, int idDossier, bool auGuichet, CancellationToken ct)
    {
        var saisie = Sans(Saisi(geste, EtapeDossier, ChampDemande));
        if (!auGuichet)
            return saisie.Length == 0 ? (null, null) : (null, "Ce dépôt a déjà sa demande, celle de son flux ou de sa réclamation : videz ce champ.");
        if (saisie.Equals(DemandeNeuve, StringComparison.OrdinalIgnoreCase)) return (null, null);
        await using var r = await geste.LireAsync($"""
            SELECT TOP (1) d.Id AS DMND_ID_DMND, RTRIM(d.NumeroDemande), d.CreeLe AS DMND_DATE_CREATION
            FROM rcs.DemandeLiee AS d WITH (UPDLOCK) LEFT JOIN rcs.Action AS a ON a.Id = d.IdAction
            WHERE d.CodeFonction = 'DCA' AND d.Etat IN ('Q', 'I') AND a.IdDepot IS NULL
              AND {(saisie.Length > 0 ? "d.NumeroDemande = @n AND (d.IdDossier = @d OR d.IdDossier IS NULL)"
                                      : $"d.IdDossier = @d AND (d.EstArriveeSaisie = 1 OR d.IdAction IS NOT NULL OR d.Etat = 'I')")}
            ORDER BY d.Id
            """, ct, new SqlParameter("@d", idDossier), new SqlParameter("@n", saisie));
        if (!await r.ReadAsync(ct))
            return saisie.Length == 0 ? (null, null)
                : (null, $"Aucune demande de comptes annuels « {saisie} » n'attend pour ce dossier. Videz le champ, ou tapez « {DemandeNeuve} » pour en ouvrir une.");
        var trouvee = new DemandeOuverte(r.GetInt32(0), r.GetString(1), r.IsDBNull(2) ? geste.Maintenant : r.GetDateTime(2));
        if (saisie.Length == 0) geste.Proposer(EtapeDossier, ChampDemande, trouvee.Numero);
        return (trouvee, null);
    }

    /// <summary>La designation d'une personne physique (InscritPP.DesignationAvecCivilite, RigMetier Divers\Metier.cs:340-350) : civilite abregee, nom d'usage, prenom d'usage, « né(e) »
    /// et le patronyme s'il differe -- « M. LABBE Nicolas ». Sans inscrit lisible, celle du dossier.</summary>
    private static async Task<string> DesignationPersonneAsync(GesteEnCours geste, DepotsRcsV2.EntiteRcs dossier, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT TOP (1) ISNULL(cv.LibelleAbrege, ''), ISNULL(NULLIF(RTRIM(pp.NomUsage), ''), ISNULL(RTRIM(pp.Patronyme), '')), ISNULL(NULLIF(RTRIM(pp.Prenom), ''), ISNULL(pp.Prenoms, '')), ISNULL(RTRIM(pp.Patronyme), ''), ISNULL(pp.Civilite, '')
            FROM rcs.InscritPhysique AS pp LEFT JOIN ref.Civilite AS cv ON cv.Code = pp.Civilite WHERE pp.IdDossier = @d
            """, ct, new SqlParameter("@d", dossier.Id));
        if (!await r.ReadAsync(ct) || r.GetString(1).Trim() is not { Length: > 0 } nom) return dossier.Designation;
        var patronyme = r.GetString(3).Trim();
        var ne = patronyme.Length > 0 && !patronyme.Equals(nom, StringComparison.OrdinalIgnoreCase) ? $"{(r.GetString(4).Trim() is "MME" or "MLLE" ? "née" : "né")} {patronyme}" : "";
        return string.Join(" ", new[] { r.GetString(0).Trim(), nom, r.GetString(2).Trim(), ne }.Where(m => m.Length > 0));
    }

    private static string Gauche(string texte, int longueur) => texte.Length > longueur ? texte[..longueur] : texte;

    /// <summary>La lettre de refus (GetCodeEditionRefusDca, PROC_DCA.cs:1210-1238) : LOT1_ARECLARET_8_IMP au guichet ; en dematerialise, une
    /// demande de l'INPI REFUS_DCA_DEMAT_STD apres une reclamation, REFUS_DCA_DEMAT_DIR sinon ; une autre, LOT1_ARECLARET_6_IMP.</summary>
    private static async Task<string> CodeLettreRefusAsync(GesteEnCours geste, Saisie s, CancellationToken ct)
    {
        if (s.Flux is null) return "LOT1_ARECLARET_8_IMP";
        if (!s.Flux.Inpi) return "LOT1_ARECLARET_6_IMP";
        var evenement = await ReclamationRefusV2.EvenementAsync(geste, s.Flux.IdDemande, TypeEvenementAttendu, ct);
        return evenement is { } e && await ExisteAsync(geste, "SELECT 1 FROM rcs.ReclamationSuite WHERE IdReclamation = @d AND EtatDemande = 'N'", e, ct)
            ? "REFUS_DCA_DEMAT_STD" : "REFUS_DCA_DEMAT_DIR";
    }

    // ------------------------------------------------------------ LECTURES

    private static int? Entier(object valeur) => valeur is DBNull ? null : Convert.ToInt32(valeur, CultureInfo.InvariantCulture);

    /// <summary>Le numero, l'affaire et l'action d'une demande.</summary>
    private static async Task<(string Numero, int Affaire, int Action)> DemandeAsync(GesteEnCours geste, int idDemande, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT NumeroDemande AS DMND_NUM_DEMANDE, IdAffaire AS DMND_ID_AFFRE, IdAction AS DMND_ID_ACTRC FROM rcs.DemandeLiee WHERE Id = @id", ct,
            new SqlParameter("@id", idDemande));
        await r.ReadAsync(ct);
        return (r.GetString(0).Trim(), r.IsDBNull(1) ? 0 : r.GetInt32(1), r.IsDBNull(2) ? 0 : r.GetInt32(2));
    }

    /// <summary>Le SIREN du dossier (rcs.Dossier.Siren).</summary>
    private static async Task<string> SirenAsync(GesteEnCours geste, int idDossier, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT ISNULL(Siren, '') FROM rcs.Dossier WHERE Id = @d", ct, new SqlParameter("@d", idDossier));
        return await r.ReadAsync(ct) ? Sans(r.GetString(0)) : "";
    }

    /// <summary>Le numero de gestion du DERNIER dossier de ce SIREN (MetierTypeNumeros « Siren=LAST », PROC_DCA.cs:601).</summary>
    private static async Task<string?> ParSirenAsync(GesteEnCours geste, string siren, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT TOP (1) NumeroGestion FROM rcs.Dossier WHERE Genre = 'Rcs' AND REPLACE(Siren, ' ', '') = @s ORDER BY Id DESC", ct,
            new SqlParameter("@s", siren));
        return await r.ReadAsync(ct) && !r.IsDBNull(0) ? r.GetString(0) : null;
    }

    /// <summary>La date de radiation du dossier (rcs.Dossier.DateRadiation, la DSSRC_DATE_RADIATION de RIG v2) ; null s'il est actif.</summary>
    private static async Task<DateTime?> RadiationAsync(GesteEnCours geste, int idDossier, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT DateRadiation FROM rcs.Dossier WHERE Id = @d", ct, new SqlParameter("@d", idDossier));
        return await r.ReadAsync(ct) && !r.IsDBNull(0) ? r.GetDateTime(0).Date : null;
    }

    // fix-ok: extension, pas un correctif (lot 5 du plan-0b5d53ce, 03/12/2026) -- la date d'arrivee et l'exercice que RIG v2 pre-remplit
    // n'etaient que cites dans le message du champ rouge : ils sont rendus a l'ecran (ResultatGeste.Propositions), qui en remplit les champs vides.
    /// <summary>
    /// Ce que RIG v2 PRE-REMPLIT pour les champs restes vides (ResultatGeste.Propositions), quand le dossier est trouve : la date d'arrivee
    /// (OPE_ACTES.cs:74-80) -- au guichet, celle du dernier DCA du jour de l'agent (ArriveeProposeeAsync) ; en dematerialise, la date de
    /// creation du flux qui attend (DMTDCA_DATE_CREATION) ; la date de cloture de l'exercice que RIG v2 COCHE d'office dans sa grille des
    /// exercices non deposes (PROC_DCA.cs:837-850, FT 14237 : l'unique exercice non depose clos depuis moins de trois ans ; s'il y en a
    /// plusieurs, le plus recent clos depuis au moins six mois ; aucun sinon) -- en dematerialise, celle du flux qui attend (PROC_DCA.cs:1722-
    /// 1724, ExerciceDca du flux coche).
    /// </summary>
    // fix-ok: cause mesuree (lot 64, recette DCA du 12/12/2026, capture v3-04a) -- le flux INPI cree le 11/12 proposait l'arrivee du 12/12 :
    // la date du dernier depot du jour de l'agent, que RIG v2 ne prend qu'au guichet (OPE_ACTES.cs:74-80 : DematDca.DMTDCA_DATE_CREATION).
    private static async Task<Dictionary<string, string>> PropositionsAsync(GesteEnCours geste, string numero, string siren, bool demat,
                                                                           CancellationToken ct)
    {
        var propositions = new Dictionary<string, string>(StringComparer.Ordinal);
        var arriveeVide = Saisi(geste, EtapeExercices, ChampArrivee).Length == 0;
        var clotureSaisie = Saisi(geste, EtapeExercices, ChampCloture);
        if (!demat && arriveeVide && await ArriveeProposeeAsync(geste, ct) is { } arrivee)
            propositions[GesteEcran.Cle(EtapeExercices, ChampArrivee)] = arrivee.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        if (clotureSaisie.Length > 0 && !(demat && arriveeVide)) return propositions;
        var dossier = numero.Length > 0 ? await DepotsRcsV2.TrouverAsync(geste, numero, ct)
                    : siren.Length > 0 && await ParSirenAsync(geste, siren, ct) is { } trouve ? await DepotsRcsV2.TrouverAsync(geste, trouve, ct) : null;
        if (dossier is not { EstDossier: true }) return propositions;
        DateTime? cloture = null;
        if (demat)
        {
            // Le flux qui attend : celui de la date de cloture saisie, sinon le dernier.
            var clotureLue = Date(clotureSaisie)?.Date;
            // La cloture d'un flux : la colonne, sinon le JSON INPI (ClotureDuFlux) -- un flux INPI n'a pas la colonne.
            if (await DemandeClotureeV2.TableAsync(geste, "v2.DEMAT_DCA", ct))
            {
                var json = await JsonInpiAsync(geste, ct);
                await using var r = await geste.LireAsync($"""
                    SELECT m.DMTDCA_DATE_CLOTURE, m.DMTDCA_DATE_CREATION, {json} FROM rcs.DemandeLiee AS d JOIN v2.DEMAT_DCA AS m ON m.DMTDCA_ID_DMND = d.Id
                    WHERE d.IdDossier = @d AND d.CodeFonction = 'DCADEMAT' AND d.Etat IN ('Q', 'I', 'N')
                    ORDER BY d.Id DESC
                    """, ct, new SqlParameter("@d", dossier.Id));
                while (await r.ReadAsync(ct))
                {
                    if (ClotureDuFlux(r.IsDBNull(0) ? null : r.GetDateTime(0), r.IsDBNull(2) ? null : r.GetString(2)) is not { } duFlux
                        || (clotureLue is { } lue && duFlux != lue)) continue;
                    if (clotureSaisie.Length == 0) cloture = duFlux;
                    if (arriveeVide && !r.IsDBNull(1))
                        propositions[GesteEcran.Cle(EtapeExercices, ChampArrivee)] = r.GetDateTime(1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                    break;
                }
            }
        }
        else
        {
            var nonDeposes = new List<DateTime>();
            await using (var r = await geste.LireAsync("""
                SELECT DateCloture AS EXRCC_DATE_CLOTURE FROM rcs.Exercice WHERE IdDossier = @d AND EstDepose = 0 AND DateCloture IS NOT NULL
                """, ct, new SqlParameter("@d", dossier.Id)))
                while (await r.ReadAsync(ct)) nonDeposes.Add(r.GetDateTime(0).Date);
            var jour = geste.Maintenant.Date;
            var moinsDeTroisAns = nonDeposes.Where(c => c >= jour.AddYears(-3)).ToList();
            if (moinsDeTroisAns.Count == 1) cloture = moinsDeTroisAns[0];
            else if (moinsDeTroisAns.Count > 1 && nonDeposes.Where(c => c <= jour.AddMonths(-6)).OrderDescending().FirstOrDefault() is { } plusRecent
                     && plusRecent != default)
                cloture = plusRecent;
        }
        if (cloture is { } c) propositions[GesteEcran.Cle(EtapeExercices, ChampCloture)] = c.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        return propositions;
    }

    /// <summary>
    /// La date d'arrivee que RIG v2 pre-remplit (Arrivee.GetDateArriveeForProcessusRCS, Demande\Arrivee.cs:77-94) : celle du dernier DCA valide
    /// par l'agent dans la journee. RIG v2 la lit dans LIGNE_RAPP_GENE ; la V3 la lit dans la demande validee du jour (DMND_NOM_UTILISATEUR, la
    /// colonne que la V3 renseigne) et l'action de son depot. Null : aucun depot du jour.
    /// </summary>
    private static async Task<DateTime?> ArriveeProposeeAsync(GesteEnCours geste, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT TOP (1) a.DateArrivee
            FROM rcs.DemandeLiee AS d JOIN rcs.Action AS a ON a.Id = d.IdAction
            WHERE d.CodeFonction IN ('DCA', 'DCADEMAT') AND d.Etat = 'V' AND d.NomAgent = @agent
              AND d.CreeLe >= @jour AND a.DateArrivee IS NOT NULL
            ORDER BY d.Id DESC
            """, ct, new SqlParameter("@agent", geste.Agent.NomAffiche), new SqlParameter("@jour", geste.Maintenant.Date));
        return await r.ReadAsync(ct) ? r.GetDateTime(0).Date : null;
    }

    /// <summary>
    /// La demande DCADEMAT du dossier qui attend (qualifiee, interrompue, reclamee) avec son flux DEMAT_DCA de la date de cloture <paramref name="cloture"/>
    /// (DematDCA.GetDematDCAByIdDmnd, RCS\Demat\DematDCA.cs) : l'origine (DMTDCA_ORIGINE), l'INPI (DMTDCA_DEPOT_EMETTEUR « INPI », DematDCA.IsInpi,
    /// :317-324), ce que le flux declare, ses fichiers (DMTDCA_NOM_FICHIER, _DECLA_CONFI, _RESULTAT_CONFI, _PRESENTATION_SIMPLIFIEE), le type de
    /// compte (DMTDCA_TYPE_COMPTE « DCACO » : consolide).
    /// </summary>
    /// Sans date (<paramref name="cloture"/> null) : le SEUL flux du dossier qui attend, dont la cloture n'est pas celle que l'agent a choisie ; plusieurs, aucun n'est devine.
    private static async Task<DematLu?> DematAsync(GesteEnCours geste, int idDossier, DateTime? cloture, CancellationToken ct)
    {
        if (!await DemandeClotureeV2.TableAsync(geste, "v2.DEMAT_DCA", ct)) return null;
        static string Fichier(string colonne) => $"CONVERT(bit, CASE WHEN LEN(LTRIM(ISNULL(m.{colonne}, ''))) > 0 THEN 1 ELSE 0 END)";
        var json = await JsonInpiAsync(geste, ct);
        var xml = await DemandeClotureeV2.ColonneAsync(geste, "v2.DEMAT_DCA", "DMTDCA_XML", ct) ? "CONVERT(nvarchar(max), m.DMTDCA_XML)" : "CONVERT(nvarchar(max), NULL)";
        // Le flux de la cloture saisie : la colonne s'il la porte, sinon le JSON INPI (ClotureDuFlux) -- un flux sans la colonne est lu
        // ici, sa cloture comparee par le code.
        await using var r = await geste.LireAsync($"""
            SELECT d.Id, m.DMTDCA_ID_DMTDCA, ISNULL(m.DMTDCA_ORIGINE, ''), ISNULL(m.DMTDCA_DEPOT_EMETTEUR, ''),
                   CONVERT(bit, ISNULL(m.DMTDCA_CONFIDENTIALITE, 0)), CONVERT(bit, ISNULL(m.DMTDCA_RESULTAT_CONFI, 0)),
                   CONVERT(bit, ISNULL(m.DMTDCA_PRESENTATION_SIMPLIFIEE, 0)), {Fichier("DMTDCA_NOM_FICHIER")}, {Fichier("DMTDCA_NOM_FICHIER_DECLA_CONFI")},
                   {Fichier("DMTDCA_NOM_FICHIER_RESULTAT_CONFI")}, {Fichier("DMTDCA_NOM_FICHIER_PRESENTATION_SIMPLIFIEE")}, ISNULL(m.DMTDCA_TYPE_COMPTE, ''),
                   m.DMTDCA_DATE_CLOTURE, {json}, {xml}
            FROM rcs.DemandeLiee AS d JOIN v2.DEMAT_DCA AS m ON m.DMTDCA_ID_DMND = d.Id
            WHERE d.IdDossier = @d AND d.CodeFonction = 'DCADEMAT' AND d.Etat IN ('Q', 'I', 'N')
              AND (@c IS NULL OR CONVERT(date, m.DMTDCA_DATE_CLOTURE) = @c OR m.DMTDCA_DATE_CLOTURE IS NULL)
            ORDER BY d.Id DESC
            """, ct, new SqlParameter("@d", idDossier), new SqlParameter("@c", System.Data.SqlDbType.Date) { Value = (object?)cloture?.Date ?? DBNull.Value });
        DematLu? seul = null;
        while (await r.ReadAsync(ct))
        {
            var duFlux = ClotureDuFlux(r.IsDBNull(12) ? null : r.GetDateTime(12), r.IsDBNull(13) ? null : r.GetString(13));
            if (cloture is { } voulue ? duFlux != voulue.Date : duFlux is null) continue;
            if (seul is not null) return null;
            // Ce que le flux declare : RIG v2 ne remplit pas ces colonnes et relit le flux (FluxDepotDcaV2).
            var texte = r.IsDBNull(14) ? null : r.GetString(14);
            var declare = FluxDepotDcaV2.Declaree(texte, r.GetBoolean(4), r.GetBoolean(5), r.GetBoolean(6));
            seul = new DematLu(r.GetInt32(0), r.GetInt32(1), r.GetString(2).Trim(), r.GetString(3).Trim() == "INPI", declare.Bilan, declare.Resultat,
                               declare.Simplifiee, r.GetBoolean(7), r.GetBoolean(8), r.GetBoolean(9), r.GetBoolean(10), r.GetString(11).Trim() == "DCACO" || FluxDepotDcaV2.Consolides(texte),
                               Illisible: !string.IsNullOrWhiteSpace(texte) && !declare.Lu) { AutreCloture = cloture is null ? duFlux : null };
            if (cloture is not null) return seul;
        }
        return seul;
    }

    /// <summary>
    /// La date de cloture d'un flux DEMAT_DCA, comme RIG v2 (PROC_DCA.cs:1687-1688 : « if (dateCloture == null) dateCloture =
    /// FluxDca.dateCloture ») : la colonne DMTDCA_DATE_CLOTURE -- RIG v2 ne la pose que pour les anciens flux XBRL --, sinon celle du JSON
    /// INPI du flux (DMTDCA_XMLT : comptesAnnuels.dateCloture, puis dateFinExerciceComptable). La meme regle que DossierDca.Cloture() et
    /// FluxDesDossiers (le panneau « Analyse du dépôt », qui preremplit la reclamation de ce geste). Null : ni l'une ni l'autre.
    /// </summary>
    internal static DateTime? ClotureDuFlux(DateTime? colonne, string? xmlt)
        => colonne?.Date ?? AnalyseDepots.FluxInpi.Lire(xmlt) switch
        {
            { Lu: true, DateCloture: { } c } => c.Date,
            { Lu: true, DateFin: { } f } => f.Date,
            _ => null,
        };

    /// <summary>La colonne du JSON INPI a lire (DMTDCA_XMLT, convertie en texte), ou NULL si la base du greffe ne l'a pas.</summary>
    private static async Task<string> JsonInpiAsync(GesteEnCours geste, CancellationToken ct)
        => await DemandeClotureeV2.ColonneAsync(geste, "v2.DEMAT_DCA", "DMTDCA_XMLT", ct) ? "CONVERT(nvarchar(max), m.DMTDCA_XMLT)" : "CONVERT(nvarchar(max), NULL)";

    /// <summary>
    /// LA RECLAMATION PREREMPLIE PAR L'ANALYSE D'UN FLUX (plan-d1e0a60a, lot 22 ; relecture finale : la date de cloture changee APRES le
    /// preremplissage prenait le depot de la nouvelle date avec les motifs de l'ancien). « Réclamer avec ces motifs » (panneau « Analyse du
    /// dépôt ») et l'outil dca-reclamer de Jarvitel posent, avec les motifs, le flux dont l'analyse les a proposes (<see cref="ChampFluxAnalyse"/>).
    /// Le geste retrouve son flux par la date de cloture saisie (<paramref name="trouve"/>, DematAsync ; null au guichet ou sans flux de cette
    /// date) : si ce n'est pas le flux analyse, les motifs ne disent pas ce depot -- refus, en « Vérifier » comme a l'execution (rien n'est
    /// ecrit avant ce controle). Champ vide : une reclamation saisie a la main, le geste est celui d'avant. Null : rien a redire.
    /// </summary>
    private static async Task<IssueGeste?> FluxAnalyseAsync(GesteEnCours geste, DematLu? trouve, DateTime clotureSaisie, CancellationToken ct)
    {
        var texte = Sans(Saisi(geste, EtapeReclamation, ChampFluxAnalyse));
        if (texte.Length == 0) return null;
        if (!int.TryParse(texte, NumberStyles.None, CultureInfo.InvariantCulture, out var analyse) || analyse <= 0)
            return IssueGeste.Refuser(IssueGeste.Champ(EtapeReclamation, ChampFluxAnalyse,
                $"« {texte} » n'est pas un numéro de flux : le flux analysé que « Réclamer avec ces motifs » a posé, ou vide pour une réclamation saisie à la main."));
        // Le flux pris malgre une autre cloture (AutreCloture) n'est pas « le depot de cette date » : les motifs analyses restent ceux de SA cloture.
        if (trouve is { AutreCloture: not null }) trouve = null;
        if (trouve?.IdDemat == analyse) return null;

        // Le flux analyse et sa cloture, lue comme le geste la lit (la colonne, sinon le JSON INPI : ClotureDuFlux).
        string deLAnalyse;
        if (!await DemandeClotureeV2.TableAsync(geste, "v2.DEMAT_DCA", ct)) deLAnalyse = "introuvable dans la base du greffe";
        else
        {
            var json = await JsonInpiAsync(geste, ct);
            await using var r = await geste.LireAsync($"SELECT m.DMTDCA_DATE_CLOTURE, {json} FROM v2.DEMAT_DCA AS m WHERE m.DMTDCA_ID_DMTDCA = @f", ct,
                new SqlParameter("@f", analyse));
            deLAnalyse = !await r.ReadAsync(ct) ? "introuvable dans la base du greffe"
                : ClotureDuFlux(r.IsDBNull(0) ? null : r.GetDateTime(0), r.IsDBNull(1) ? null : r.GetString(1)) is { } clos
                    ? $"exercice clos le {clos:dd/MM/yyyy}" : "sans date de clôture déclarée";
        }
        var message = $"Les motifs préremplis viennent de l'analyse du flux {analyse}, {deLAnalyse} : ce n'est pas le dépôt saisi ("
                      + (trouve is null ? $"aucun dépôt dématérialisé n'attend pour l'exercice clos le {clotureSaisie:dd/MM/yyyy}"
                                        : $"l'exercice clos le {clotureSaisie:dd/MM/yyyy} est le flux {trouve.IdDemat}")
                      + "). Saisissez la date de clôture du flux analysé, ou reprenez « Réclamer avec ces motifs » sur l'analyse du dépôt saisi ; "
                      + $"pour une réclamation saisie à la main, videz « {ChampFluxAnalyse} ».";
        return IssueGeste.Refuser(message, [IssueGeste.Champ(EtapeReclamation, ChampFluxAnalyse, message), IssueGeste.Champ(EtapeExercices, ChampCloture, message)]);
    }

    /// <summary>La demande en reclamation de l'exercice (EXRCC_ID_DMND_RECLA), si elle l'est encore (etat N).</summary>
    private static async Task<ReclameeLue?> ReclameeAsync(GesteEnCours geste, int idDemande, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT CodeFonction AS DMND_CODE_PROSS FROM rcs.Demande WHERE Id = @id AND Etat = 'N'", ct,
            new SqlParameter("@id", idDemande));
        return await r.ReadAsync(ct) ? new ReclameeLue(idDemande, r.GetString(0).Trim()) : null;
    }

    /// <summary>
    /// Les editions d'un DCA valide au guichet (PROC_DCA._DoGenererLesEditions, PROC_DCA.cs:1050-1165), dans l'ordre ou RIG v2 les genere :
    /// la lettre d'envoi LOT2_ENVOI_FORMA_RCS (differee, au client d'expedition, :1050-1066) ; la facture DCA_FACTURE_DCA (differee, au client
    /// facture, :1069-1083) ; le certificat LOT2_CDCA_CERTIF_DEP de l'exercice (differe, source « date de cloture », au destinataire de la
    /// lettre d'envoi, :1085-1101) ; la lettre d'avertissement LOT1_AMCLOT2_1_IMP (differee, meme destinataire, :1119-1135) si la cloture est
    /// hors date statutaire -- la case de RIG v2, cochee d'office (:831), est ici « Sans lettre d'avertissement » ; si DCA_IMP_BNUM vaut 1, le
    /// bordereau de numerisation LOT1_CDCA_2_IMP (immediat, DEPOT-ACTE, :1140-1150) et le bordereau du mandataire BDX_MANDA_DCA (source « »,
    /// DEPOT-MAND, :1152-1155) ; le KBis LOT1_KBISXML_1_PDF (sans impression, :1159-1163). Chaque edition a sa case « Sans ... ».
    /// <paramref name="idDemande"/> 0 et destinataires nuls : la liste des parametres a controler avant toute ecriture.
    /// Une demande de l'INPI a ses variantes LOT2_ENVOI_FORMA_RCS_DEMAT, DCA_FACTURE_DCA_DEMAT, LOT2_CDCA_CERTIF_DEP_DEMAT (:1057-1105) ; le
    /// certificat d'une presentation simplifiee ou de comptes consolides a son libelle (:1091-1093, :1106) ; les bordereaux d'un DCA
    /// dematerialise ne s'impriment que si une case cochee manque a son flux (_IsBordereauNumImprimable, :1471-1483).
    /// </summary>
    internal static IEnumerable<EditionsRcsV2.EditionPrevue> Editions(int idDemande, DateTime cloture, bool avertissement, string? bordereau,
        EditionsRcsV2.Destinataire? clientFacture, EditionsRcsV2.Destinataire? expedition, bool inpi = false, bool simplifiee = false,
        bool consolides = false, bool bordereauImprimable = true, bool edi = false)
        => EditionsBrutes(idDemande, cloture, avertissement, bordereau, clientFacture, expedition, inpi, simplifiee, consolides, bordereauImprimable)
            .Select(e => edi && e.Type != EditionsRcsV2.TypeEdition.Aucune ? e with { Imprimer = false } : e);

    private static IEnumerable<EditionsRcsV2.EditionPrevue> EditionsBrutes(int idDemande, DateTime cloture, bool avertissement, string? bordereau,
        EditionsRcsV2.Destinataire? clientFacture, EditionsRcsV2.Destinataire? expedition, bool inpi, bool simplifiee, bool consolides,
        bool bordereauImprimable)
    {
        const string Envoi = "envoi";
        var dateCloture = cloture.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
        var suffixe = inpi ? "_DEMAT" : "";
        yield return new(SansLettreEnvoi, "LOT2_ENVOI_FORMA_RCS" + suffixe, idDemande, EditionsRcsV2.TypeEdition.Differe, null, expedition) { Partage = Envoi };
        yield return new(SansFacture, "DCA_FACTURE_DCA" + suffixe, idDemande, EditionsRcsV2.TypeEdition.Differe, null, clientFacture);
        yield return new(SansCertificat, "LOT2_CDCA_CERTIF_DEP" + suffixe, idDemande, EditionsRcsV2.TypeEdition.Differe, dateCloture, expedition)
        {
            Partage = Envoi,
            LibelleDocument = consolides ? "Certificat de dépôt des comptes consolidés" : simplifiee ? "Certificat de dépôt des comptes simplifié" : null,
        };
        if (avertissement)
            yield return new(SansAvertissement, inpi ? "LOT1_AMCLOT2_DEMAT" : "LOT1_AMCLOT2_1_IMP", idDemande, EditionsRcsV2.TypeEdition.Differe, null, expedition) { Partage = Envoi };
        if (bordereau == "1" && bordereauImprimable)
        {
            yield return new(SansBordereau, "LOT1_CDCA_2_IMP", idDemande, EditionsRcsV2.TypeEdition.Immediat, dateCloture, null) { TypeDocument = "DEPOT-ACTE" };
            yield return new(SansBordereauMandataire, "BDX_MANDA_DCA", idDemande, EditionsRcsV2.TypeEdition.Immediat, " ", null) { TypeDocument = "DEPOT-MAND" };
        }
        yield return new(SansKbis, "LOT1_KBISXML_1_PDF", idDemande, EditionsRcsV2.TypeEdition.Aucune, null, null);
    }

    /// <summary>
    /// La lettre d'avertissement (ExerciceDca.LettreAvertissement, PROC_DCA\Classes\ExerciceDca.cs:56 : un exercice non depose a la date
    /// de cloture EN ERREUR) -- Exercice.ErreurDateCloture (RigMetier Depot\Exercice.cs:481-509, regle UTL_9VERICLOT) : un dossier B1 ou D1
    /// dont la forme juridique de l'inscrit PM a le depot des comptes obligatoire (DcaObligatoire = 1), un exercice qui n'est
    /// pas le premier (type 1) ni en derogation de cloture, clos un autre jour que la cloture statutaire (INSPM_CLOTURE_STATUTAIRE, « jjmm »),
    /// sauf deux fins de fevrier. L'exercice neuf prend le type que la V3 lui ecrit (1 pour le premier du dossier, sinon 2).
    /// </summary>
    private static async Task<bool> LettreAvertissementAsync(GesteEnCours geste, DepotsRcsV2.EntiteRcs dossier, ExerciceLu? cible, bool premier,
        DateTime cloture, CancellationToken ct)
    {
        if (dossier.TypeRcs is not ("B1" or "D1")) return false;
        if (!await DemandeClotureeV2.ColonneAsync(geste, "ref.FormeJuridique", "DcaObligatoire", ct)) return false;
        string statutaire;
        await using (var r = await geste.LireAsync("""
            SELECT TOP (1) ISNULL(pm.ClotureStatutaire, '') AS Statutaire, ISNULL(fj.DcaObligatoire, '') AS Obligatoire
            FROM rcs.InscritMoral AS pm LEFT JOIN ref.FormeJuridique AS fj ON fj.Code = pm.FormeJuridique
            WHERE pm.IdDossier = @d ORDER BY pm.IdInscrit
            """, ct, new SqlParameter("@d", dossier.Id)))
        {
            if (!await r.ReadAsync(ct) || r.GetString(1).Trim() != "1") return false;
            statutaire = r.GetString(0).Trim();
        }
        var type = premier ? "1" : "2";
        var derogation = false;
        if (cible is not null)
        {
            var avecDerogation = await DemandeClotureeV2.ColonneAsync(geste, "rcs.Exercice", "EstClotureDerogatoire", ct);
            await using var r = await geste.LireAsync($"""
                SELECT ISNULL(TypeExercice, ''), {(avecDerogation ? "CONVERT(bit, ISNULL(EstClotureDerogatoire, 0))" : "CONVERT(bit, 0)")}
                FROM rcs.Exercice WHERE Id = @e
                """, ct, new SqlParameter("@e", cible.Id));
            if (await r.ReadAsync(ct)) { type = r.GetString(0).Trim(); derogation = r.GetBoolean(1); }
        }
        var jjmm = cloture.ToString("ddMM", CultureInfo.InvariantCulture);
        return type != "1" && !derogation && jjmm != statutaire
               && ((jjmm != "2802" && jjmm != "2902") || (statutaire != "2802" && statutaire != "2902"));
    }

    /// <summary>
    /// La diligence de la lettre d'avertissement (DossierRCS.AddDCA, RigMetier _Dossier\DossierRCS.cs:298-303), liee a l'ACTION et pas a
    /// l'exercice : origine G (greffe), nature ADCA, motif NP (non pertinent), en cours (1), premiere relance faite (2) -- ActionRcs.
    /// AddDiligenceRcs, ActionRcs.cs:384-399 ; sa relance : ordre 1, auteur 3 (greffe), intervenant 1 (inscrit RCS), lettre simple S, du
    /// jour (DiligenceRcs.AddRelanceRcs, Surveillances\DiligenceRcs.cs:33-37 ; RelanceRcs.cs:35-43). RIG_DEV (03/12/2026) : 1 749 diligences
    /// ADCA « GADCANP12 » et leur relance « 1 3 1 S » du jour. Rend la diligence.
    /// </summary>
    private static async Task<int> DiligenceAvertissementAsync(GesteEnCours geste, int idAction, CancellationToken ct)
    {
        var diligences = await EditionsV2.ColonnesAsync(geste, "rcs.Diligence", ct);
        var diligence = await geste.InsererAsync("rcs.Diligence", "Id", new Dictionary<string, object?>
        {
            ["IdActionRcs"] = idAction, ["OrigineInformation"] = "G", ["NatureDiligence"] = "ADCA", ["MotifDiligence"] = "NP",
            ["EtatDiligence"] = "1", ["EtatRelance"] = "2",
        }.Where(v => diligences.Contains(v.Key)).ToDictionary(v => v.Key, v => v.Value), ct);
        var relances = await EditionsV2.ColonnesAsync(geste, "rcs.Relance", ct);
        await geste.InsererAsync("rcs.Relance", "Id", new Dictionary<string, object?>
        {
            ["IdDiligence"] = diligence, ["NumeroOrdre"] = (short)1, ["Auteur"] = "3", ["Intervenant"] = "1",
            ["TypeRelance"] = "S", ["DateRelance"] = geste.Maintenant.Date, ["EstFacturee"] = false,
        }.Where(v => relances.Contains(v.Key)).ToDictionary(v => v.Key, v => v.Value), ct);
        return diligence;
    }

    /// <summary>Les lignes du journal de l'annonce BODACC et de la diligence de la lettre d'avertissement (famille « dossier »).</summary>
    private static IEnumerable<TraceGeste> Traces(DepotsRcsV2.EntiteRcs dossier, BodaccV2.Annonce? annonce, int? idAnnonce, int? idAvertissement)
    {
        var numero = FormeLigne.NumeroGestion(dossier.Numero);
        if (annonce is not null && idAnnonce is { } id)
            yield return new TraceGeste("dossier", $"l'annonce BODACC {annonce.Type} du dossier {numero}", id.ToString(CultureInfo.InvariantCulture),
                "a cree", null, new Dictionary<string, string> { ["Type"] = annonce.Type, ["État"] = annonce.Etat });
        if (idAvertissement is { } diligence)
            yield return new TraceGeste("dossier", $"la diligence ADCA du dossier {numero}", diligence.ToString(CultureInfo.InvariantCulture),
                "a cree", null, new Dictionary<string, string> { ["Nature"] = "ADCA", ["Relance"] = "lettre simple du jour" });
    }

    /// <summary>
    /// Les articles d'un DCA (PROC_DCA._ArticlesDepotDeComptes, PROC_DCA.cs:1393-1470 ; ExerciceDca.GetArticlesDepotsEtRelances,
    /// ExerciceDca.cs:232-253), avant correspondance tarifaire : le titre 21-DCA (commentaire « designation - date de cloture »), 21-51 si
    /// le bilan ou le resultat est confidentiel sinon 21-50 (hors types A1, A2, AC, I1, I2), le certificat 21-2, 21-67 (A1), 21-75 (AC),
    /// 21-81 (I1), la redaction de l'avis BODACC 21-141 (personne morale hors Papeete, sauf EIRL de type A), la taxe INPI 821 (hors
    /// Papeete, hors AC, I1, A1, A2, hors demande venue de l'INPI), la taxe BODACC de l'evenement DCA (personne morale :
    /// CODE_EVENEMENT_RCS.TypeBodaccPM1.CodeTarifBodacc.CodeArticle, TYPE_BODACC.cs:37-41, CODE_TARIF_BODACC.cs:43-58) et la lettre 801
    /// (demande venue de l'INPI : seulement si DCA_DEMAT_EDITER_COURRIER_VALIDATION vaut 1 ; un autre DCA dematerialise : 902 ; au guichet : 801).
    /// Un DCA dematerialise a le titre 21-DCADEMAT (:1399) ; des comptes consolides (DCACO) ne sont jamais au tarif confidentiel (:1403) et
    /// ont la taxe BODACC de leur evenement.
    /// </summary>
    internal static async Task<List<FacturationV2.ArticleDemande>> ArticlesAsync(GesteEnCours geste, DepotsRcsV2.EntiteRcs dossier, DateTime cloture,
        bool confidentiel, DateTime arrivee, bool inpiDemande, CancellationToken ct, string evenement = "DCA", bool demat = false)
    {
        var type = dossier.TypeRcs;
        var papeete = await FacturationV2.PapeeteAsync(geste, ct);
        var pm = !dossier.PersonnePhysique;
        var titre = demat ? "21-DCADEMAT" : "21-DCA";
        var codes = new List<string> { titre };
        if (type is not ("A1" or "A2" or "AC" or "I1" or "I2")) codes.Add(evenement == "DCA" && confidentiel ? "21-51" : "21-50");
        codes.Add("21-2");
        if (type == "A1") codes.Add("21-67");
        if (type == "AC") codes.Add("21-75");
        if (type == "I1") codes.Add("21-81");
        if (!(dossier.Eirl && type.StartsWith('A')) && !papeete && pm) codes.Add("21-141");
        if (!papeete && type is not ("AC" or "I1" or "A1" or "A2") && !inpiDemande) codes.Add("821");
        if (pm && await TaxeBodaccAsync(geste, evenement, ct) is { } bodacc) codes.Add(bodacc);
        if (inpiDemande) { if (await FacturationV2.ReglageAsync(geste, "DCA_DEMAT_EDITER_COURRIER_VALIDATION", ct) == "1") codes.Add("801"); }
        else codes.Add(demat ? "902" : "801");
        // Le commentaire du titre (ExerciceDca.GetArticlesDepotExercice, RigMetier\DCA\ExerciceDca.cs:337-370) : « designation - cloture »,
        // suivi de « - comptes consolidés » pour un DCACO (:360).
        var commentaire = $"{dossier.Designation} - {cloture:dd/MM/yyyy}" + (evenement == "DCACO" ? " - comptes consolidés" : "");
        return [.. codes.Select(c => new FacturationV2.ArticleDemande(c, 1, c == titre ? commentaire : null))];
    }

    /// <summary>L'article de la taxe BODACC d'un evenement RCS : son type BODACC de personne morale, le tarif en cours de ce type et, si son
    /// montant est positif, l'article du tarif (CODE_TARIF_BODACC.CodeArticle : 2 → 832, 3 → 833, 4 → 834, 5 → 830, 6 → 835).</summary>
    private static async Task<string?> TaxeBodaccAsync(GesteEnCours geste, string evenement, CancellationToken ct)
    {
        if (!await DemandeClotureeV2.ColonneAsync(geste, "rcs.TypeEvenementRegistre", "RubriqueBodaccMorale", ct)
            || !await DemandeClotureeV2.ColonneAsync(geste, "v2.TYPE_BODACC", "R_TYPEBODACC_TARIF_EN_COURS", ct)
            || !await DemandeClotureeV2.TableAsync(geste, "v2.CODE_TARIF_BODACC", ct))
            return null;
        await using var r = await geste.LireAsync("""
            SELECT TOP (1) RTRIM(t.R_CODETARIFB_VALEUR), ISNULL(t.R_CODETARIFB_MONTANT, 0)
            FROM rcs.TypeEvenementRegistre AS e JOIN v2.TYPE_BODACC AS b ON b.R_TYPEBODACC_VALEUR = e.RubriqueBodaccMorale
            JOIN v2.CODE_TARIF_BODACC AS t ON t.R_CODETARIFB_VALEUR = b.R_TYPEBODACC_TARIF_EN_COURS
            WHERE e.Code = @e
            """, ct, new SqlParameter("@e", evenement));
        if (!await r.ReadAsync(ct) || r.GetDecimal(1) <= 0) return null;
        return r.GetString(0) switch { "2" => "832", "3" => "833", "4" => "834", "5" => "830", "6" => "835", _ => null };
    }

    private sealed record RelanceFacturee(int Id, int Ordre, DateTime Date);

    /// <summary>
    /// Les relances de l'exercice a facturer avec son depot (ExerciceDca.LoadExercicesDca, ExerciceDca.cs:174-186, et
    /// GetArticlesDepotsEtRelances, :269-305 ; ETP_EXERCICES.cs:526-544) : si le greffe facture les relances (SDCA_FACTURER_RELANCE = 1),
    /// la derniere relance d'ordre 1, 2 et 3 (hors injonction IDCA pour 2 et 3) de la diligence SDCA de l'exercice, non encore facturee
    /// (RLCRC_FACTURE a 0) : articles 21-RCSDCA1, 2, 3, « le <date de la relance> ».
    /// </summary>
    private static async Task<List<RelanceFacturee>> RelancesAFacturerAsync(GesteEnCours geste, int diligence, CancellationToken ct)
    {
        var relances = new List<RelanceFacturee>();
        if (await FacturationV2.ReglageAsync(geste, "SDCA_FACTURER_RELANCE", ct) != "1"
            || !await DemandeClotureeV2.ColonneAsync(geste, "rcs.Relance", "EstFacturee", ct))
            return relances;
        await using var r = await geste.LireAsync("""
            SELECT x.Id, x.NumeroOrdre, x.DateRelance
            FROM (VALUES (1), (2), (3)) AS o (Ordre)
            CROSS APPLY (SELECT TOP (1) rr.Id, rr.NumeroOrdre, rr.DateRelance, rr.EstFacturee FROM rcs.Relance AS rr
                         JOIN rcs.Diligence AS dl ON dl.Id = rr.IdDiligence AND dl.NatureDiligence = 'SDCA'
                         WHERE rr.IdDiligence = @d AND rr.NumeroOrdre = o.Ordre AND (o.Ordre = 1 OR ISNULL(rr.TypeRelance, '') <> 'IDCA')
                         ORDER BY rr.DateRelance DESC) AS x
            WHERE x.EstFacturee = 0
            ORDER BY x.NumeroOrdre
            """, ct, new SqlParameter("@d", diligence));
        while (await r.ReadAsync(ct))
            relances.Add(new RelanceFacturee(r.GetInt32(0), Convert.ToInt32(r.GetValue(1), CultureInfo.InvariantCulture), r.GetDateTime(2)));
        return relances;
    }

    /// <summary>La serie, la categorie et l'envoi INPI d'un depot de comptes (ActionRcs.cs:194-218) ; null pour un autre type RCS.</summary>
    internal static (string Serie, string Categorie, bool Inpi)? Numerotation(string typeRcs) => typeRcs switch
    {
        "B1" or "C1" or "D1" or "B2" or "C2" or "D2" => ("RDC", "B", false),
        "A1" or "A2" => ("RD5", "K", false),
        "AC" => ("RD6", "G", true),
        "I1" or "I2" => ("RD7", "J", true),
        _ => null,
    };

    private sealed record DepotLu(int Id, string Numero, bool Confidentiel, bool ResultatConfidentiel);

    /// <summary>Le dernier depot de l'evenement <paramref name="evenement"/> (DCA ou DCACO : exercice.DernierDCA, DernierDCACO, DossierRCS.cs:
    /// 222-223) des exercices <paramref name="ids"/> (Exercice.DernierDepotEvenement, Exercice.cs:429-438) : par date de depot puis identifiant
    /// decroissants.</summary>
    private static async Task<DepotLu?> DernierDepotAsync(GesteEnCours geste, int[] ids, string evenement, CancellationToken ct)
    {
        var parametres = ids.Select((id, i) => new SqlParameter($"@e{i}", id)).ToArray();
        await using var r = await geste.LireAsync($"""
            SELECT TOP (1) p.Id AS DPTRC_ID_DPTRC, p.NumeroDepot AS DPTRC_NUM_DEPOT,
                   CONVERT(bit, ISNULL(p.EstConfidentiel, 0)) AS Confidentiel,
                   CONVERT(bit, ISNULL(p.EstResultatConfidentiel, 0)) AS Resultat
            FROM rcs.Depot AS p
            JOIN rcs.Action AS a ON a.IdDepot = p.Id
            JOIN rcs.EvenementRegistre AS ev ON ev.IdAction = a.Id AND ev.TypeEvenement = @evenement
            WHERE p.IdExercice IN ({string.Join(", ", parametres.Select(p => p.ParameterName))})
            ORDER BY p.DateDepot DESC, p.Id DESC
            """, ct, [.. parametres, new SqlParameter("@evenement", evenement)]);
        return await r.ReadAsync(ct)
            ? new DepotLu(r.GetInt32(0), FormeLigne.Texte(r, "DPTRC_NUM_DEPOT"), r["Confidentiel"] is true, r["Resultat"] is true)
            : null;
    }

    /// <summary>Le delai de tenue de l'AGO en mois (InscritPM.GetDelaiTenueAgo, InscritPM.cs:537-539 ; 6 pour une personne physique,
    /// AddDCA, DossierRCS.cs:206).</summary>
    private static async Task<int> DelaiTenueAgoAsync(GesteEnCours geste, DepotsRcsV2.EntiteRcs dossier, CancellationToken ct)
    {
        if (dossier.PersonnePhysique) return 6;
        await using var r = await geste.LireAsync("""
            SELECT TOP (1) pm.DelaiAssemblee AS INSPM_DELAI_TENUE_AGO, CONVERT(bit, ISNULL(fj.ADelaiTenueAgoVariable, 0)) AS Variable
            FROM rcs.InscritMoral AS pm LEFT JOIN ref.FormeJuridique AS fj ON fj.Code = pm.FormeJuridique
            WHERE pm.IdDossier = @d ORDER BY pm.IdInscrit
            """, ct, new SqlParameter("@d", dossier.Id));
        return await r.ReadAsync(ct) && r["Variable"] is true && r["INSPM_DELAI_TENUE_AGO"] is not DBNull
            ? Convert.ToInt32(r["INSPM_DELAI_TENUE_AGO"], CultureInfo.InvariantCulture)
            : 6;
    }

    private static async Task<bool> ExisteAsync(GesteEnCours geste, string sql, int id, CancellationToken ct)
    {
        await using var r = await geste.LireAsync(sql, ct, new SqlParameter("@d", id));
        return await r.ReadAsync(ct);
    }

    /// <summary>GetLastDayOfMonth de RIG v2 : le dernier jour du mois de <paramref name="d"/>.</summary>
    private static DateTime DernierJour(DateTime d) => new DateTime(d.Year, d.Month, 1).AddMonths(1).AddDays(-1);
}
