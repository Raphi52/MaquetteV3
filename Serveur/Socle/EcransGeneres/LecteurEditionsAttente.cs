using System.Data;
using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// LES EDITIONS EN ATTENTE D'UNE AFFAIRE, lues dans la file des editions de la base du greffe (v2.DEMANDE_EDITION) pour le panneau
/// Editions de la vue du dossier (contrat : Contrats/Socle/EditionsAttente.cs ; route : ModuleEditionsAttente.cs). Plan « Panneau
/// Editions : lire les vraies editions en attente de l'affaire, Valider les » (plan-8b84ee34, fil chef conv-2338), lot 1, 03/12/2026.
/// LECTURE SEULE (LectureV2). Les colonnes et les jointures de la file sont celles du detail d'un lot differe (LecteurEditionsDifferees.cs :
/// DEMANDE_EDITION, DEMANDE, GROUPE_IMPRESSION) ; les valeurs qu'une demande d'edition recoit a sa creation : EditionsV2.cs.
///
/// ============================================================ PHASES x CANAUX (RIG v2)
/// Sources : D:\RigApplication\Source (fichiers non modifies localement, git status du 03/12/2026).
///   [PH]  Outils\DLL\RigMetier\Edition\DemandeEditionPourServices.cs:17-34 (codes) et :52-86 (PhaseEditionString, les libelles).
///   [SVC] Outils\Exe\SERVICES\ServiceEdition\MainThread.cs:129-137 (le service genere les editions en C, I et G ; P et GT ignorees),
///         :162-167 (il n'imprime un groupe en P que quand toutes ses editions sont en P) ; Traitement.cs:71-83 (GetEditionsATraiter).
///   [GEN] Outils\DLL\RigEditionLot2\OutilsGeneral\OutilsGeneral.cs:75-85 (SetPhaseGenere, fin de generation : AFF_AVANT_IMPRESSION -> G,
///         sinon IMPRESSION -> P, sinon E).
///   [SAV] Outils\DLL\RigMetier\Edition\DemandeEdition.cs:1124-1141 (RequeteSauve : G sans affichage -> P ; P sans impression -> E ; en
///         E, DMNED_ENVOI_PAR_MAIL pose le batch post-edition EditionLot2EnvoieMail).
///   [MEL] Outils\Exe\Batch\EditionLot2EnvoieMail\EditionLot2EnvoieMail.cs:117-137 (le courriel part APRES l'emission, a l'adresse
///         DMNED_ADRESSE_MAIL_DESTINATAIRE lue a ce moment).
///   [CFE] DemandeEdition.cs:2666-2691 (GetListeEnvoiCoffreFort : une demande n'est deposee au coffre que quand toutes ses editions au
///         coffre sont EMISES, « x.DMNED_PHASE_TRAITEMENT.Valeur != "E" » ecarte la demande) ; Outils\Exe\Batch\
///         EditionLot2EnvoiCoffreFort\EnvoiCoffreFort.cs:76-88 (DMNED_NOM_COFFRE_FORT lu a ce moment, vide -> EZ).
///   [TRD] Edi\DLL\EdiMetier\EdiFluxTRID\TRIDEdiSortantDETD.cs:115-118 (le flux Tribunal digital ne prend que les editions EMISES depuis
///         plus d'une heure, « DMNED_PHASE_TRAITEMENT = 'E' » et DETD_ID_TDE NULL) ; la cible est la ligne DEMANDE_EDITION_TRIBUNAL_DIGITAL
///         de l'edition (DETD_ID_DMNED : DemandeEdition.cs:2936-2944 ; SIREN ou IDENUM, IsEnvoiAuTribunalPossible :304-309).
///   [GRP] Outils\DLL\RigTableauEditionLot2\TableauEditionLot2Parametre.cs:193-246 (la validation range l'edition a imprimer dans le
///         groupe d'impression de SON lot et de SON imprimante, « non deja affecte ») ; Outils\Exe\Batch\EditionLot2ImpressionGroupe\
///         EditionLot2ImpressionGroupe.cs:112-119 (exemplaires lus a l'impression : 0 ou moins -> emise sans impression) et :124-127
///         (l'imprimante est celle DU GROUPE, GPIMP_NOM_IMPRIMANTE, pas DMNED_IMPRIMANTE).
///   [ENC] Les phases « en cours » : la demande est entre les mains d'un programme qui la reecrit EN ENTIER a la fin (DemandeEdition.Sauve) --
///         un changement ecrit pendant ce temps serait perdu. IT : RigEditionLot2\Extraction\PlugIn_E.cs:105 ; GT : Outils\Exe\RIG\
///         RigAffichageDoc\Traitement.cs:61 (affichee avant impression sur un poste) ; PT : EditionLot2ImpressionGroupe.cs:680 ; CT : son
///         libelle seul (« 2 - Création en cours... »), aucun code ne la pose.
///   [ERR] Une phase en erreur (…Z) repasse a sa lettre quand ses tentatives sont remises (declencheur T_DEMANDE_EDITION_MAJ_PHASE_TRAITEMENT,
///         BaseDeDonnées\RigDatabase\dbo\Tables\DEMANDE_EDITION.sql:350-375, la reprise de la file) : l'edition attend toujours, et
///         le changement vaut a sa reprise.
///   [DIF] PROC_EDT_DIFF, detail d'un lot differe : RIG\DLL\Processus\PROC_EDT_DIFF\EDT_DIFF_LOT\OPE_LISTE_LOT.cs:53-77
///         (_TraiterEditionsCochees, parmi les sources lues [DIF] et [TAB], le seul geste qui MODIFIE une edition deja en file : cochee « annuler », DMNED_IMPRESSION
///         = false, DMNED_NUM_GROUPE vide, et une edition en P passe en E ; recochee, DMNED_IMPRESSION = true, le groupe du lot lui est
///         rendu et une edition en E repasse en P) puis :83-87 (SauvegardeFinale, demande.Sauve() de chaque edition, appelee par
///         OPE_EDT_DIFF_LOT.cs:66). Les lignes de ce detail sont celles que lit LecteurEditionsDifferees.cs.
///   [TAB] PROC_TABLEAU_LOT3, tableau d'editions d'une demande : son bouton Valider (FORM_TABLOT3.cs:192-199 -> PROC_TABLEAU_LOT3.cs:133-172)
///         passe chaque edition a DemandeEdition.SauveIEdition (DemandeEdition.cs:3902) : une edition NOUVELLE est enregistree telle
///         quelle (:3918), une edition DEJA en base n'est pas modifiee, « reprise ou édition déjà sauvée, nécessite une nouvelle
///         demandeEdition » (:3979, CreateNouvelleDemandeEdition :431). Ses controles sont OPE_TAB_LOT3._VerifierLot2 (OPE_TAB_LOT3.cs:609,
///         repris par Pont/PlanTravailEditions.cs). FORM_TABLOT3.cs:215-237 (ParametreLot2.Valider) est sous « #if CODE_LOT2 », constante
///         que PROC_TABLEAU_LOT3.csproj ne definit pas (:25 et :35, DEBUG;TRACE) : ce code n'est pas compile.
///         Consequence pour l'ecriture (lot 2) : parmi les sources lues, seul [DIF] met a jour EN PLACE une edition en attente ; le
///         tableau [TAB] en cree une nouvelle. Non etabli pour les autres ecrans de RIG v2 qui remplissent DEMANDE_EDITION (ex.
///         PROC_CLOT\...\OPE_SELECT_PC.cs, PROC_ARRIVEE.cs), non lus sur ce point.
///   fix-ok: [DIF] et [TAB] ajoutes le 03/12/2026 a la demande du controle final (PROC_EDT_DIFF et PROC_TABLEAU_LOT3 n'etaient pas cites
///         directement) ; lignes relues dans D:\RigApplication\Source, dossiers sans modification locale (git status vide).
///
///   PHASE  LIBELLE DE RIG v2 [PH]                  EN ATTENTE   IMPRESSION        IMPRIMANTE   COFFRE-FORT  COURRIEL  TRIBUNAL
///                                                               case, exemplaires et LOT                              DIGITAL
///   C      2 - Création                            oui          oui [GEN]         oui (a)      oui [CFE]    oui [SAV] oui [TRD]
///   CZ     2 - ERREUR lors de la Création !!!      oui [ERR]    oui               oui (a)      oui          oui       oui
///   I      1 - Initialisation                      oui          oui [GEN]         oui (a)      oui          oui       oui
///   IZ     1 - ERREUR en Initialisation !!!        oui [ERR]    oui               oui (a)      oui          oui       oui
///   G      3 - Génération                          oui          oui [SAV]         oui (a)      oui          oui       oui
///   GZ     3 - ERREUR lors de la Génération !!!    oui [ERR]    oui               oui (a)      oui          oui       oui
///   P      4 - Impression                          oui          oui (b)           non (c)      oui          oui       oui
///   PZ     4 - ERREUR lors de l'Impression !!!     oui [ERR]    oui (b)           non (c)      oui          oui       oui
///   CT     2 - Création en cours...                oui, en cours non [ENC]        non          non          non       non
///   IT     1 - Initialisation en cours...          oui, en cours non [ENC]        non          non          non       non
///   GT     3 - Génération en cours...              oui, en cours non [ENC]        non          non          non       non
///   PT     4 - Impression en cours...              oui, en cours non [ENC]        non          non          non       non
///   E      5 - Emise / Terminée                    NON : emise, les canaux sont deja partis ou partent ([MEL], [CFE], [TRD])
///   EZ     5 - ERREUR                              NON : emise, l'envoi post-emission a echoue (coffre sans nom, courriel)
///   autre  GQ, A, V... (aucun code de RIG v2 ne les pose ; GQ n'est lu que par l'outil RIG_Client_EditionGestionAnomaliesLOT2) : NON
///   (a) tant que l'edition n'est dans aucun groupe d'impression (DMNED_NUM_GROUPE vide) [GRP] ; groupee, elle s'imprime sur l'imprimante
///       du groupe, dans le lot du groupe : imprimante et lot sont figes.
///   (b) les exemplaires sont lus a l'impression du groupe [GRP] ; decochee, une edition prete a imprimer passe emise a l'enregistrement
///       (« P sans impression -> E », [SAV]) -- c'est le geste « annuler » du detail d'un lot differe de RIG v2 [DIF].
///   (c) une edition en P est toujours dans un groupe ([SVC] :162-167).
///
/// ============================================================ LE MODE D'ENVOI POSTAL (plan-b3a40c25, lot 3, 10/12/2026)
///   [ENV] ImpressionAttente.ModeEnvoi, « simple », « lr » ou « lrar », traduit du masque DMNED_MODE_ENVOI comme RIG v2 le lit
///         (Outils\DLL\RigMetier\Edition\DemandeEditionPourServices.cs) : les bits de TYPE_MODE_ENVOI (:89-100 : Simple 8, Suivie 16,
///         Signature 32, Recommandee 64, Coffre 128, Tribunal 256, Courriel 512, EnvoiLR 1024) ; NULL ou negatif, aucun bit
///         (_GetListeModeEnvoiChoisi :321-333, « pose problème si -1 ») ; puis _GetModeEnvoi (:203-230) : Recommandee avant Signature,
///         Suivie, EnvoiLR et Simple, sans bit poste ou sans aucun d'eux lettre simple. Recommandee = « lrar », EnvoiLR = « lr » (les
///         libelles courts LRAR et LR, GetLibelleCourtModeEnvoi :177-198), le reste « simple ». ECART nomme : Suivie et Signature, qui
///         passent avant LR, se lisent « simple » -- le panneau n'a que trois modes ; RIG_DEV n'en porte aucune (mesure du 10/12/2026 :
///         NULL, 8, 0, 64, -1, 520, 512, 576, 256, 136). Une base sans la colonne lit « simple ». Le mode ne se change pas ici : en-tete
///         d'EcrivainEditionsAttente.cs, MODE D'ENVOI.
///
/// ============================================================ LE RATTACHEMENT DE L'AFFAIRE A SES DEMANDES
/// RIG v2 : les editions d'un dossier RCS dans sa vue (PROC_VDOSSIER) sont celles des demandes du dossier, « DEMANDE INNER JOIN
/// DEMANDE_EDITION ... WHERE DMND_ID_DSRCS = <id du dossier> » (DemandeEdition.GetIEDITION_VGEDByDossierRCS, DemandeEdition.cs:3148-3157).
/// V3 : le dossier RCS est rcs.Dossier (Id = DSSRC_ID_DSRCS, Serveur/Recopie/FichesV3.cs:52, :110), trouve par les deux numeros que
/// porte une affaire de la vue du dossier (Pont/PlanTravail.cs, Dossier(Numero, Siren)) et toute ligne du tableau « Ouvrir un dossier »
/// lu dans la base (Serveur/Socle/EcransMain/LectureDossiersOuverts.cs) : le NUMERO DE GESTION (DSSRC_NUM_GESTION) ET le SIREN
/// (DSSRC_SIREN ; un dossier sans SIREN se demande avec un SIREN vide). Pas le seul numero indicatif de la demande (DMND_NUM_INDICATIF) :
/// un texte libre de 14 caracteres que RIG v2 remplit aussi du role d'une instance (Instance.CreateDemande, cite par EditionsV2.cs) ou du
/// numero d'un non-inscrit (NonInscrit.cs:895, « ni ») ; la V2 ne le lit que pour les relances des surveillances (OPE_VGED.cs:537-541).
/// UNE AFFAIRE DE DEMONSTRATION (FondsDemo de Pont/PlanTravail.cs : 004151, 004176...) n'est rattachee a rien : son couple numero + SIREN
/// n'est pas un dossier de la base, et une demande qui porterait son numero en indicatif n'est pas lue (le banc le verifie).
/// A SAVOIR (lot 3) : avec le serveur, « Ouvrir » n'ouvre aucune affaire (Pont/EcranOuvertureDossierBase.cs, SansEcritureV2) ; les
/// affaires de la vue du dossier viennent encore de la demonstration et du registre local (Metier/AffairesOuvertes.cs).
///
/// NON REPRIS (nomme) : les editions sans demande (DMNED_ID_DMND vide, les registres judiciaires d'EditionsV2.DemandeEditionAsync) et
/// celles d'une affaire judiciaire (DMND_ID_AFFRE, demandes d'une instance) -- la vue du dossier n'ouvre avec le serveur que des dossiers
/// RCS ; l'agrafage, le recto verso, l'affichage avant impression et les numeros LR/LRAR, que le panneau ne montre pas.
///
/// ============================================================ CE QU'ON PEUT AJOUTER, CE QU'ON PEUT RETIRER (plan-b3b4f134, lot 2, 05/12/2026)
/// Sources : D:\RigApplication\Source, fichiers sans modification locale (git status du 05/12/2026 : seuls RigMetier.csproj et des
/// fichiers d'autres processus le sont).
/// RETIRER une edition (son destinataire pour ce document) -- EditionAttenteLue.Supprimable, sinon le motif :
///   [SUP] Outils\DLL\RigMetier\Edition\DemandeEdition.cs:2327-2368 (IsEditionSupprimable, ses sept regles DANS CET ORDRE, la premiere
///         qui tient donne le motif) ; les messages au mot pres : :4463-4499 (CanDeleteDemandeEdition) ; l'enumeration :
///         DemandeEditionPourServices.cs:43-51. Le tableau des editions [TAB] n'offre « supprimer » que si elle rend SUPPRIMABLE
///         (TreeviewEditions.cs:1344-1355, IEditionSuppressible DemandeEdition.cs:3775-3779).
///     1 INFOGREFFE   une ligne v2.DEMAT_GEIDE_DDE_EDITION de l'edition (DematGeideDdeEdition.NbEdition, Geide\DematGeideDdeEdition.cs:25-29).
///     2 COFFRE_FORT  son document (DMNED_NUM_DOCUMENT_EDITION) n'est porte que par elle (GetDemandeEditionDicoByNumDocument :2502-2516)
///                    ET une ligne v2.DEMAT_CFEC porte ce document (CFEC_GUID_DOCUMENT, DematCFEC.cs:395-405).
///     3 MINUTE       type de document « JGTM » (casse comprise) et elle est la seule de sa source et de ce type (GetDemandeEditionDico
///                    :2519-2537 : DMNED_CODE_ENTITE_SOURCE, DMNED_VALEUR_ID_SOURCE, DMNED_TYPE_DOCUMENT).
///     4 SCANNE       son recommande (DMNED_NUM_LRAR) a une ligne v2.LRAR_INFOS au type de retour pose, autre que PAS_ENVOYE
///                    (LrarInfo.GetLrarInfoNonEnvoye, Edition\LrarInfo.cs:60-68) ; le message reprend ce type et la date de reception.
///     5 COFFRE_FORT  la case coffre cochee, ou une nature (DMNED_CODE_CFECP) ET un nom de coffre (DMNED_NOM_COFFRE_FORT).
///     6 TRIBUNAL     une ligne v2.DEMANDE_EDITION_TRIBUNAL_DIGITAL de l'edition (TribunalDigital, DemandeEdition.cs:2936-2949).
///     7 NON_SUPPRIMABLE  un courriel deja envoye (DMNED_ID_EMAIL_ENVOYE).
///     Une valeur « vide » est NULL ou '' : RIG v2 lit une chaine vide comme nulle (DBString.Valeur, Outils\DLL\RigTools\SQL\DBObject.cs:
///     158-171) et la compare a « null », ce qui ne trouve aucune ligne (:119-121).
///   PUIS LA PHASE : une edition EN COURS (CT, IT, GT, PT) ne se retire pas -- le programme qui la tient la reecrit en entier ([ENC]) ;
///   les emises (E, EZ) ne sont pas lues.
///   ECARTS NOMMES : (a) un numero de document qui n'est pas un GUID : la comparaison implicite de RIG v2 a CFEC_GUID_DOCUMENT
///   (uniqueidentifier dans RIG_DEV) echoue ; ici, il n'est depose dans aucun coffre. (b) La regle 2 lit DEMAT_CFEC UNE fois pour toutes
///   les editions candidates : CFEC_GUID_DOCUMENT n'a pas d'index dans RIG_DEV (199 271 lignes) -- en sous-requete par edition, 3,2 s pour
///   les 50 editions du dossier 657 ; en une lecture, 57 ms (mesure du 05/12/2026). (c) Une table ou une colonne qu'une regle lit, absente
///   de la base du greffe : la regle ne se verifie pas, l'edition n'est PAS supprimable et le motif nomme ce qui manque -- une suppression
///   que RIG v2 refuserait ne passe jamais faute de donnees. (d) DMNED_IS_NON_SUPPRESSIBLE : recopie par RIG v2 (DemandeEdition.cs:710,
///   :3264) mais lue ni par IsEditionSupprimable ni par le tableau [TAB] : pas lue.
/// AJOUTER -- les destinataires (EditionsAttenteLues.DestinatairesProposables) :
///   [REP] RIG\DLL\Processus\PROC_TABLEAU_LOT3\PROC_TABLEAU_LOT3_EXE\Program.cs:37-151 (_GetEditions : le programme de RIG v2 qui rouvre
///         dans le tableau les editions DEJA enregistrees d'une demande, mode reprise) : les destinataires des editions de la demande
///         (le document interne d'abord, :42-43 ; les reeditees sautees, :81-83), puis les destinataires institutionnels (:132). Le
///         choix : OPE_ChoixDestinataire.cs:215-245 (deux listes, les non institutionnels puis les institutionnels, recherche commune).
///         Les demandes lues ici : celles du dossier qui ont une edition en attente (celles que le panneau montre), toutes leurs editions.
///         Un destinataire par designation, adresse, courriel, coffre, code et valeur d'entite (RIG v2 : l'objet serialise,
///         TabLot3Destinataire.GetUniqueID, Edition\TabLot3Destinataire.cs:394-406) ; le document interne (designation vide ou
///         « Document interne », DemandeEdition.IsDocumentInterne :286-290) d'abord, puis par designation.
///   [INS] Les institutionnels comme les lit RIG v2 EN PRODUCTION (JUDICIAIRE\DestinatairesEditionsLot2.cs:2216-2235,
///         RecupDestEditLot2DestinataireInstitutionnelForInstanceOrMesure) : les ACTIFS, par type ; code d'entite « INST_ » + DTINS_TYPE,
///         valeur DTINS_CODE, cle « DESTINATAIRE_INSTITUTIONNEL_ » + DTINS_CODE ; le coffre vide tant qu'il n'a pas demarre
///         (DestinataireInstitutionnel.NomCoffre, Edition\DestinataireInstitutionnel.cs:21-28). Program.cs:45 prend les INACTIFS
///         (DTINS_ACTIF == false, programme d'essai) : pas suivi (RIG_DEV : 25 actifs sur 26, mesure du 05/12/2026).
///   NON REPRIS (nomme) : le chemin d'un processus en cours (Processus.moteur.cs:1742-1800) lit LISTE_ENTITE_DESTINATION de
///   DMNED_PARAMETRE_GENERATION (GetDestinatairesSupplementaires, DemandeEdition.cs:3401-3420) : vide sur TOUTES les editions RCS de
///   RIG_DEV (0 des 189 098 qui portent l'attribut, mesure du 05/12/2026). RIG v2 ote, par edition, les destinataires qui ont deja ce
///   document (Program.cs:143-148) : la liste est ici celle de l'affaire, l'ecran et l'ecriture ecartent le couple destinataire + document
///   deja present. Ni le Tribunal digital du destinataire, ni son libelle d'entite (colonne « Type » des non institutionnels), ni les
///   colonnes que RIG v2 masque quand le greffe n'a pas de coffre ou de Tribunal digital, ni les listes de distribution.
/// AJOUTER -- les documents (EditionsAttenteLues.DocumentsProposables) :
///   [DOC] Program.cs:135 : les parametres d'edition FUSION_RIG affiches dont l'entite source (PRMED_CODE_ENTITE_SOURCE) est celle de
///         l'edition (casse ignoree) ; ParametreEdition.cs:79-91 (GetListeParametreEditionFusionRig : PRMED_AFFICHER = 1, TYPE_GENERATION
///         de PRMED_LISTE = FUSION_RIG, par code) ; OPE_ChoixEdition.cs:30-36 et :71-84 (le code et le libelle). La fonction
///         dbo.GetParametreEdition de RIG v2 n'est pas dans la base V3 : PRMED_LISTE LIKE '%TYPE_GENERATION="FUSION_RIG"%' rend les memes
///         837 lignes dans RIG_DEV (mesure du 05/12/2026). Les sources : celles des editions des demandes lues ci-dessus. RIG v2 en
///         production (TableauDirect.cs:371, TableauEditionLot3Parametre.cs:240) ne filtre pas par source : la demande du plan (« les
///         ParametreEdition de la source ») suit [REP].
/// </summary>
internal static class LecteurEditionsAttente
{
    /// <summary>Le nombre maximal de lignes rendues (celui des ecrans generes, ModuleEcransGeneres.Plafond).</summary>
    internal const int Plafond = ModuleEcransGeneres.Plafond;

    /// <summary>
    /// La base du greffe lue : la connexion de la route GET, ou le geste qui enregistre les changements du panneau (EcrivainEditionsAttente,
    /// plan-b3b4f134 lot 3), qui relit ici ce qu'on peut ajouter et retirer DANS sa transaction -- une commande sur une connexion dont une
    /// transaction est ouverte doit la porter (SqlCommand.Transaction), ce que fait GesteEnCours.LireAsync. LECTURE SEULE dans les deux cas.
    /// </summary>
    internal readonly struct BaseLue
    {
        private readonly SqlConnection? connexion;
        private readonly GesteEnCours? geste;

        private BaseLue(SqlConnection? connexion, GesteEnCours? geste) => (this.connexion, this.geste) = (connexion, geste);

        public static implicit operator BaseLue(SqlConnection connexion) => new(connexion, null);
        public static implicit operator BaseLue(GesteEnCours geste) => new(null, geste);

        internal Task<SqlDataReader> LireAsync(string sql, CancellationToken ct, params SqlParameter[] parametres)
            => geste is { } g ? g.LireAsync(sql, ct, parametres) : LectureV2.LireAsync(connexion!, sql, ct, parametres);

        /// <summary>Une valeur seule (SELECT COUNT(*)...), null pour NULL, comme LectureV2.ValeurAsync.</summary>
        internal async Task<object?> ValeurAsync(string sql, CancellationToken ct)
        {
            await using var r = await LireAsync(sql, ct);
            return await r.ReadAsync(ct) && !r.IsDBNull(0) ? r.GetValue(0) : null;
        }
    }

    /// <summary>Les libelles des phases de RIG v2, au mot pres (PhaseEditionString, DemandeEditionPourServices.cs:52-86).</summary>
    internal static readonly IReadOnlyDictionary<string, string> Libelles = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["I"] = "1 - Initialisation", ["IT"] = "1 - Initialisation en cours...", ["IZ"] = "1 - ERREUR en Initialisation !!!",
        ["C"] = "2 - Création", ["CT"] = "2 - Création en cours...", ["CZ"] = "2 - ERREUR lors de la Création !!!",
        ["G"] = "3 - Génération", ["GT"] = "3 - Génération en cours...", ["GZ"] = "3 - ERREUR lors de la Génération !!!",
        ["P"] = "4 - Impression", ["PT"] = "4 - Impression en cours...", ["PZ"] = "4 - ERREUR lors de l'Impression !!!",
        ["E"] = "5 - Emise / Terminée", ["EZ"] = "5 - ERREUR",
    };

    /// <summary>Les phases en attente ou un changement est encore pris en compte (tableau de l'en-tete).</summary>
    internal static readonly IReadOnlySet<string> PhasesModifiables = new HashSet<string>(StringComparer.Ordinal) { "C", "CZ", "I", "IZ", "G", "GZ", "P", "PZ" };

    /// <summary>Les phases en attente mais en cours de traitement : rien n'y est modifiable ([ENC] de l'en-tete).</summary>
    internal static readonly IReadOnlySet<string> PhasesEnCours = new HashSet<string>(StringComparer.Ordinal) { "CT", "IT", "GT", "PT" };

    /// <summary>Le SIREN tel que la base l'ecrit : ses chiffres (l'ecran l'espace, « 109 678 235 »).</summary>
    internal static string Siren(string? siren) => new((siren ?? "").Where(char.IsAsciiDigit).ToArray());

    /// <summary>Le dossier RCS de l'affaire : son numero de gestion ET son SIREN (en-tete, le rattachement) ; relu par l'ecriture des
    /// changements (EcrivainEditionsAttente.cs, lot 2).</summary>
    internal const string RequeteDossier = """
        SELECT TOP (1) s.Id FROM rcs.Dossier AS s WHERE s.Genre = 'Rcs' AND s.NumeroGestion = @numero AND ISNULL(s.Siren, '') = @siren ORDER BY s.Id
        """;

    /// <summary>Les phases en attente, telles que les clauses des requetes les nomment (modifiables puis en cours, tableau de l'en-tete).</summary>
    private static readonly string PhasesEnAttenteSql =
        string.Join(", ", PhasesModifiables.Concat(PhasesEnCours).Order(StringComparer.Ordinal).Select(p => $"'{p}'"));

    /// <summary>Les tables que la lecture cherche avant d'en lire une colonne (une base qui ne les porte pas -- un banc -- n'en lit rien).</summary>
    private static readonly string[] TablesCherchees =
        ["DEMANDE_EDITION", "DEMAT_GEIDE_DDE_EDITION", "DEMAT_CFEC", "LRAR_INFOS", "DESTINATAIRE_INSTITUTIONNEL", "PARAMETRE_EDITION"];

    /// <summary>Les demandes d'edition en attente du dossier (DMND_ID_DSRCS, GetIEDITION_VGEDByDossierRCS), avec le groupe d'impression
    /// de chacune (son lot et son imprimante, [GRP]), sa ligne Tribunal digital (la premiere, DETD_ID_DMNED) et ce que lisent les regles 1,
    /// 2, 3, 4 et 7 de [SUP] que la base permet de verifier (<paramref name="regles"/> ; une regle qui ne se verifie pas lit NULL).
    /// <paramref name="filtre"/> : la clause qui choisit les editions (par defaut, celles en attente du dossier @dossier).</summary>
    private static string RequeteEditions(ReglesSuppression regles, bool avecModele, bool avecMode, string? filtre = null) => $"""
        SELECT TOP (@plafond) e.DMNED_ID_DMNED, e.DMNED_ID_DMND, d.NumeroDemande AS DMND_NUM_DEMANDE, d.CodeFonction AS DMND_CODE_PROSS,
               e.DMNED_DESIGNATION_DESTINATAIRE, e.DMNED_BLOC_ADRESSE_DESTINATAIRE, e.DMNED_TYPE_PAPIER, e.DMNED_LIBELLE_DOCUMENT,
               e.DMNED_PHASE_TRAITEMENT, e.DMNED_LOT, e.DMNED_NUM_GROUPE, g.GPIMP_NOM_LOT, g.GPIMP_NOM_IMPRIMANTE,
               e.DMNED_IMPRESSION, e.DMNED_NOMBRE_EXEMPLAIRE, e.DMNED_IMPRIMANTE, {(avecMode ? "e.DMNED_MODE_ENVOI" : "NULL AS DMNED_MODE_ENVOI")},
               e.DMNED_ENVOI_AU_COFFRE, e.DMNED_NOM_COFFRE_FORT, e.DMNED_CODE_CFECP,
               e.DMNED_ENVOI_PAR_MAIL, e.DMNED_ADRESSE_MAIL_DESTINATAIRE, {(avecModele ? "e.DMNED_EMAIL_TYPE" : "NULL AS DMNED_EMAIL_TYPE")},
               e.DMNED_TRIBUNAL_DIGITAL_NATURE_DOC, t.DETD_ID_DETD, t.DETD_SIREN, t.DETD_IDENUM_ID,
               {(regles.Infogreffe is null ? SqlInfogreffe : "NULL")} AS SupInfogreffe,
               {(regles.Depot is null ? "e.DMNED_NUM_DOCUMENT_EDITION" : "NULL")} AS SupDocument,
               {(regles.Depot is null ? SqlMemeDocument : "NULL")} AS SupMemeDocument,
               {(regles.Minute is null ? "e.DMNED_TYPE_DOCUMENT" : "NULL")} AS SupTypeDocument,
               {(regles.Minute is null ? SqlMinutes : "NULL")} AS SupMinutes,
               {(regles.Scanne is null ? "l.LRARI_NUM_LRAR" : "NULL")} AS SupLrar, {(regles.Scanne is null ? "l.LRARI_TYPE_DATE" : "NULL")} AS SupLrarType,
               {(regles.Scanne is null ? "l.LRARI_DATE_RECEPTION" : "NULL")} AS SupLrarDate,
               {(regles.Courriel is null ? "e.DMNED_ID_EMAIL_ENVOYE" : "NULL")} AS SupCourriel,
               COUNT(*) OVER () AS Total
        FROM rcs.DemandeLiee AS d
        JOIN v2.DEMANDE_EDITION AS e ON e.DMNED_ID_DMND = d.Id
        LEFT JOIN v2.GROUPE_IMPRESSION AS g ON g.GPIMP_NUM_GROUPE = e.DMNED_NUM_GROUPE
        OUTER APPLY (SELECT TOP (1) x.DETD_ID_DETD, x.DETD_SIREN, x.DETD_IDENUM_ID FROM v2.DEMANDE_EDITION_TRIBUNAL_DIGITAL AS x
                     WHERE x.DETD_ID_DMNED = e.DMNED_ID_DMNED ORDER BY x.DETD_ID_DETD) AS t
        {(regles.Scanne is null ? SqlLrar : "")}
        WHERE {filtre ?? $"d.IdDossier = @dossier AND e.DMNED_PHASE_TRAITEMENT IN ({PhasesEnAttenteSql})"}
        ORDER BY d.Id, e.DMNED_DESIGNATION_DESTINATAIRE, e.DMNED_ID_DMNED
        """;

    // Les regles de [SUP] qui lisent une autre ligne que l'edition : 1 (Infogreffe), 2 (les editions du meme document ; DEMAT_CFEC se lit
    // a part, ecart (b) de l'en-tete), 3 (les minutes de la meme source), 4 (le recommande scanne). Une valeur vide ne trouve rien (NULLIF).
    private const string SqlInfogreffe = "(SELECT COUNT(*) FROM v2.DEMAT_GEIDE_DDE_EDITION AS gi WHERE gi.GEIDEDE_ID_DMNED = e.DMNED_ID_DMNED)";
    private const string SqlMemeDocument =
        "(SELECT COUNT(*) FROM v2.DEMANDE_EDITION AS md WHERE md.DMNED_NUM_DOCUMENT_EDITION = NULLIF(e.DMNED_NUM_DOCUMENT_EDITION, ''))";
    private const string SqlMinutes =
        "CASE WHEN e.DMNED_TYPE_DOCUMENT = 'JGTM' THEN (SELECT COUNT(*) FROM v2.DEMANDE_EDITION AS mm WHERE mm.DMNED_CODE_ENTITE_SOURCE = " +
        "NULLIF(e.DMNED_CODE_ENTITE_SOURCE, '') AND mm.DMNED_VALEUR_ID_SOURCE = NULLIF(e.DMNED_VALEUR_ID_SOURCE, '') " +
        "AND mm.DMNED_TYPE_DOCUMENT = e.DMNED_TYPE_DOCUMENT) END";
    private const string SqlLrar =
        "OUTER APPLY (SELECT TOP (1) li.LRARI_NUM_LRAR, li.LRARI_TYPE_DATE, li.LRARI_DATE_RECEPTION FROM v2.LRAR_INFOS AS li " +
        "WHERE li.LRARI_NUM_LRAR = NULLIF(e.DMNED_NUM_LRAR, '') AND li.LRARI_TYPE_DATE IS NOT NULL AND li.LRARI_TYPE_DATE <> 'PAS_ENVOYE') AS l";

    /// <summary>Les editions en attente de l'affaire <paramref name="numero"/> au SIREN <paramref name="siren"/>, ce qui s'en retire, et ce
    /// qu'on peut lui ajouter ; non rattachee (aucune ligne, le motif) si la base n'a pas ce dossier RCS. <paramref name="estAmitel"/> :
    /// l'agent qui lit est un agent d'Amitel (les imprimantes et les modeles de courriel reserves a Amitel lui sont proposes,
    /// ImprimantesAsync, ModelesCourrielAsync). <paramref name="avecTribunal"/> : l'annuaire du Tribunal digital est branche, sa case se coche.</summary>
    internal static async Task<EditionsAttenteLues> LireAsync(BaseLue baseGreffe, string? numero, string? siren, CancellationToken ct,
                                                             int plafond = Plafond, bool estAmitel = false, bool avecTribunal = false)
    {
        var n = (numero ?? "").Trim();
        var s = Siren(siren);
        int? dossier = null;
        if (n.Length > 0)
        {
            await using var r = await baseGreffe.LireAsync(RequeteDossier, ct, new SqlParameter("@numero", n), new SqlParameter("@siren", s));
            if (await r.ReadAsync(ct)) dossier = r.GetInt32(0);
        }
        if (dossier is not { } id) return new EditionsAttenteLues(n, false, [], 0, MotifNonRattachee(n, s));

        var colonnes = await ColonnesAsync(baseGreffe, ct, TablesCherchees);
        var regles = Regles(colonnes);
        var lues = new List<(EditionAttenteLue Ligne, EtatSuppression Etat)>();
        var total = 0;
        await using (var r = await baseGreffe.LireAsync(RequeteEditions(regles, colonnes.Contains("DEMANDE_EDITION.DMNED_EMAIL_TYPE"),
                                                                        colonnes.Contains("DEMANDE_EDITION.DMNED_MODE_ENVOI")),
                                                        ct, new SqlParameter("@plafond", plafond), new SqlParameter("@dossier", id)))
        {
            while (await r.ReadAsync(ct))
            {
                total = Convert.ToInt32(r["Total"], CultureInfo.InvariantCulture);
                lues.Add((Ligne(r), Etat(r)));
            }
        }
        var deposes = regles.Depot is null
            ? await DeposesAuCoffreAsync(baseGreffe, lues.Select(l => l.Etat).Where(e => e.MemeDocument <= 1).Select(e => DocumentGuid(e.Document)).OfType<Guid>(), ct)
            : [];
        var editions = await EditionsDesDemandesAsync(baseGreffe, id, colonnes, ct);
        var (imprimantes, ecartees) = await ImprimantesAsync(baseGreffe, estAmitel, ct);
        return new EditionsAttenteLues(n, true, [.. lues.Select(l => AvecVerdict(l.Ligne, l.Etat, regles, deposes))], total, null,
                                       imprimantes, await CoffresFortsAsync(baseGreffe, ct),
                                       await DestinatairesProposablesAsync(baseGreffe, editions, colonnes, ct),
                                       await DocumentsProposablesAsync(baseGreffe, editions, colonnes, ct), ecartees,
                                       await ModelesCourrielAsync(baseGreffe, estAmitel, ct),
                                       avecTribunal ? await EditionTribunalDigital.NaturesAsync(baseGreffe, ct) : null);
    }

    /// <summary>
    /// SED-003 (le suivi des documents produits, lot 12 du plan-78e3a1ea, Serveur/Socle/Editions/Suivi) : le verdict [SUP] des editions
    /// <paramref name="ids"/> QUELLE QUE SOIT LEUR PHASE -- la « File des éditions » de RIG v2 supprime aussi une edition emise, avec les memes
    /// regles (PoolEdition.cs:1043-1091, IsEditionSupprimable puis les messages de CanDeleteDemandeEdition). Memes regles, meme ordre, memes
    /// motifs que le panneau (AvecVerdict). Rend, par edition trouvee, null si elle se supprime, sinon le motif.
    /// </summary>
    internal static async Task<Dictionary<int, string?>> MotifsSuppressionAsync(BaseLue baseGreffe, IReadOnlyCollection<int> ids, CancellationToken ct)
    {
        var motifs = new Dictionary<int, string?>();
        if (ids.Count == 0) return motifs;
        var colonnes = await ColonnesAsync(baseGreffe, ct, TablesCherchees);
        var regles = Regles(colonnes);
        // Des entiers, ecrits par le serveur : aucune saisie n'entre dans la clause.
        var liste = string.Join(", ", ids.Distinct().Select(i => i.ToString(CultureInfo.InvariantCulture)));
        var lues = new List<(EditionAttenteLue Ligne, EtatSuppression Etat)>();
        await using (var r = await baseGreffe.LireAsync(RequeteEditions(regles, colonnes.Contains("DEMANDE_EDITION.DMNED_EMAIL_TYPE"),
                                                                        colonnes.Contains("DEMANDE_EDITION.DMNED_MODE_ENVOI"), $"e.DMNED_ID_DMNED IN ({liste})"),
                                                        ct, new SqlParameter("@plafond", ids.Count)))
            while (await r.ReadAsync(ct)) lues.Add((Ligne(r), Etat(r)));
        var deposes = regles.Depot is null
            ? await DeposesAuCoffreAsync(baseGreffe, lues.Select(l => l.Etat).Where(e => e.MemeDocument <= 1).Select(e => DocumentGuid(e.Document)).OfType<Guid>(), ct)
            : [];
        foreach (var (ligne, etat) in lues) motifs[ligne.Id] = AvecVerdict(ligne, etat, regles, deposes).MotifNonSupprimable;
        return motifs;
    }

    /// <summary>Les colonnes que la base porte dans les tables v2.<paramref name="tables"/>, ecrites « TABLE.COLONNE » (casse ignoree) :
    /// une seule lecture pour toutes les tables cherchees.</summary>
    private static async Task<HashSet<string>> ColonnesAsync(BaseLue baseGreffe, CancellationToken ct, params string[] tables)
    {
        var colonnes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        await using var r = await baseGreffe.LireAsync($"""
            SELECT o.name AS NomTable, c.name AS NomColonne FROM sys.columns AS c JOIN sys.objects AS o ON o.object_id = c.object_id
            WHERE o.object_id IN ({string.Join(", ", tables.Select(t => $"OBJECT_ID(N'v2.{t}')"))})
            """, ct);
        while (await r.ReadAsync(ct)) colonnes.Add(r.GetString(0) + "." + r.GetString(1));
        return colonnes;
    }

    /// <summary>La table v2.<paramref name="table"/> porte toutes les <paramref name="colonnes"/> (table ou vue de la base). Une base qui
    /// ne les a pas toutes -- un banc dont les jeux creent la table avec d'autres colonnes -- n'en lit rien : un SELECT qui nomme une
    /// colonne ou une table absente echoue.</summary>
    private static async Task<bool> ColonnesPresentesAsync(BaseLue baseGreffe, CancellationToken ct, string table, params string[] colonnes)
    {
        var n = await baseGreffe.ValeurAsync($"""
            SELECT COUNT(*) FROM sys.columns AS c WHERE c.object_id = OBJECT_ID(N'v2.{table}')
              AND c.name IN ({string.Join(", ", colonnes.Select(c => $"N'{c}'"))})
            """, ct);
        return Convert.ToInt32(n, CultureInfo.InvariantCulture) == colonnes.Length;
    }

    /// <summary>Pourquoi une imprimante PostScript du greffe n'est pas proposee : RIG v2 ne lit que les ACTIVES (ImprimanteLot1.cs:32-35).</summary>
    internal const string ImprimanteDesactivee = "Désactivée dans les imprimantes du greffe : RIG ne peut pas imprimer dessus.";

    /// <summary>Pourquoi une imprimante d'edition n'est pas proposee a un agent du greffe : RIG v2 la cache a qui n'est pas d'Amitel
    /// (IMPED_ONLY_AMITEL, TreeviewEditions.cs:646).</summary>
    internal const string ImprimanteReserveeAmitel = "Réservée aux postes Amitel : elle n'est pas proposée aux agents du greffe.";

    /// <summary>
    /// Les imprimantes du greffe que le tableau des editions de RIG v2 propose et accepte, suggerees par le panneau pendant la saisie :
    /// TableauEditionLot3Parametre._ChargerImprimantes (RIG\DLL\RigAutomate\TABLEAU_parametres\TableauEditionLot3Parametre.cs:93-102),
    /// la liste que relit le controle _IsImprimanteExists (OPE_TAB_LOT3.cs:740-747) -- les imprimantes PostScript ACTIVES (IMPRIMANTE_PS,
    /// R_IMPRIMANTE_VALEUR : ImprimanteLot1.cs:32-35), puis toutes les imprimantes d'edition (IMPRIMANTE_EDITION, IMPED_NOM_LOGIQUE :
    /// ImprimanteLot2.cs:172-175). Sans doublon, la casse ignoree comme le controle (ToUpper). Une base sans ces tables (un banc) n'en a
    /// aucune : chacune se cherche avant d'etre lue (un SELECT qui nomme une table absente echoue).
    /// Et les ECARTEES, que le panneau montre en rouge avec leur raison au lieu de les taire (demande du 09/12/2026 : « faut que
    /// l'utilisateur voit son imprimante dans la liste mais en rouge avec un message qui dit pourquoi ») : les PostScript desactivees
    /// (<see cref="ImprimanteDesactivee"/>) et, pour un agent qui n'est pas d'Amitel, les imprimantes d'edition reservees a Amitel
    /// (<see cref="ImprimanteReserveeAmitel"/>). Un nom propose par l'autre table n'est pas ecarte. Une colonne d'etat absente (un banc
    /// aux tables reduites) n'ecarte rien.
    /// </summary>
    internal static async Task<(string[] Proposees, ImprimanteEcartee[] Ecartees)> ImprimantesAsync(BaseLue baseGreffe, bool estAmitel,
                                                                                                   CancellationToken ct)
    {
        var colonnes = await ColonnesAsync(baseGreffe, ct, "IMPRIMANTE_PS", "IMPRIMANTE_EDITION");
        var imprimantes = new List<string>();
        var ecartees = new List<ImprimanteEcartee>();
        async Task LireAsync(string colonneNom, string requete, Func<SqlDataReader, string?> motif)
        {
            if (!colonnes.Contains(colonneNom)) return;
            await using var r = await baseGreffe.LireAsync(requete, ct);
            while (await r.ReadAsync(ct))
            {
                if (FormeLigne.Texte(r, "Nom") is not { Length: > 0 } nom) continue;
                if (motif(r) is { } pourquoi) ecartees.Add(new(nom, pourquoi));
                else if (!imprimantes.Contains(nom, StringComparer.OrdinalIgnoreCase)) imprimantes.Add(nom);
            }
        }
        static bool Oui(SqlDataReader r, string colonne) => Convert.ToInt32(r[colonne], CultureInfo.InvariantCulture) == 1;
        var active = colonnes.Contains("IMPRIMANTE_PS.R_IMPRIMANTE_ACTIVATION") ? "CASE WHEN R_IMPRIMANTE_ACTIVATION = 1 THEN 1 ELSE 0 END" : "1";
        await LireAsync("IMPRIMANTE_PS.R_IMPRIMANTE_VALEUR",
            $"SELECT R_IMPRIMANTE_VALEUR AS Nom, {active} AS Active FROM v2.IMPRIMANTE_PS ORDER BY R_IMPRIMANTE_VALEUR",
            r => Oui(r, "Active") ? null : ImprimanteDesactivee);
        var amitel = colonnes.Contains("IMPRIMANTE_EDITION.IMPED_ONLY_AMITEL") ? "CASE WHEN IMPED_ONLY_AMITEL = 1 THEN 1 ELSE 0 END" : "0";
        await LireAsync("IMPRIMANTE_EDITION.IMPED_NOM_LOGIQUE",
            $"SELECT IMPED_NOM_LOGIQUE AS Nom, {amitel} AS Amitel FROM v2.IMPRIMANTE_EDITION ORDER BY IMPED_NOM_LOGIQUE",
            r => !estAmitel && Oui(r, "Amitel") ? ImprimanteReserveeAmitel : null);
        return ([.. imprimantes],
                [.. ecartees.Where(e => !imprimantes.Contains(e.Nom, StringComparer.OrdinalIgnoreCase)).DistinctBy(e => e.Nom, StringComparer.OrdinalIgnoreCase)]);
    }

    /// <summary>
    /// Les coffres-forts que le greffe connait, proposes par le menu « Ajouter un coffre-fort » du panneau (demande du 05/12/2026) : ceux
    /// des destinataires institutionnels (DTINS_NOM_COFFRE, titulaire DTINS_LIBELLE) et des mandataires de procedure collective
    /// (MNDPC_NOM_COFFRE, titulaire civilite nom complement), la liste que l'outil de controle des coffres de RIG v2 relit
    /// (Judiciaire\Outils\VerifCoffreFort\frmVerifCoffre.cs:240-246). Un coffre par nom (la casse ignoree), ses titulaires sans doublon ;
    /// par nom. Une table qui n'a pas ses colonnes n'en donne aucun (ColonnesPresentesAsync).
    /// </summary>
    internal static async Task<CoffreFortGreffe[]> CoffresFortsAsync(BaseLue baseGreffe, CancellationToken ct)
    {
        var coffres = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        async Task LireAsync(string table, string[] colonnes, string requete)
        {
            if (!await ColonnesPresentesAsync(baseGreffe, ct, table, colonnes)) return;
            await using var r = await baseGreffe.LireAsync(requete, ct);
            while (await r.ReadAsync(ct))
            {
                if (FormeLigne.Texte(r, "Nom") is not { Length: > 0 } nom) continue;
                if (!coffres.TryGetValue(nom, out var titulaires)) coffres[nom] = titulaires = [];
                var titulaire = string.Join(' ', FormeLigne.Texte(r, "Titulaire").Split(' ', StringSplitOptions.RemoveEmptyEntries));
                if (titulaire.Length > 0 && !titulaires.Contains(titulaire, StringComparer.OrdinalIgnoreCase)) titulaires.Add(titulaire);
            }
        }
        await LireAsync("DESTINATAIRE_INSTITUTIONNEL", ["DTINS_NOM_COFFRE", "DTINS_LIBELLE"], """
            SELECT DTINS_NOM_COFFRE AS Nom, DTINS_LIBELLE AS Titulaire FROM v2.DESTINATAIRE_INSTITUTIONNEL
            WHERE LTRIM(RTRIM(ISNULL(DTINS_NOM_COFFRE, ''))) <> '' ORDER BY DTINS_NOM_COFFRE, DTINS_LIBELLE
            """);
        await LireAsync("MANDATAIRE_PC", ["MNDPC_NOM_COFFRE", "MNDPC_CIVILITE", "MNDPC_NOM", "MNDPC_COMPLEMENT_NOM"], """
            SELECT MNDPC_NOM_COFFRE AS Nom, CONCAT(MNDPC_CIVILITE, ' ', MNDPC_NOM, ' ', MNDPC_COMPLEMENT_NOM) AS Titulaire FROM v2.MANDATAIRE_PC
            WHERE LTRIM(RTRIM(ISNULL(MNDPC_NOM_COFFRE, ''))) <> '' ORDER BY MNDPC_NOM_COFFRE, MNDPC_NOM
            """);
        return [.. coffres.OrderBy(c => c.Key, StringComparer.OrdinalIgnoreCase).Select(c => new CoffreFortGreffe(c.Key, [.. c.Value]))];
    }

    /// <summary>
    /// Les modeles de courriel que le tableau des editions de RIG v2 propose (demande du 10/12/2026, conv-2444) : la colonne « modele »
    /// (TreeviewEditions._GetMails, RIG\DLL\Processus\PROC_TABLEAU_LOT3\Processus\TreeviewEditions.cs:693-712), soit tous les modeles du
    /// greffe (TableauEditionLot3Parametre.TousModelesMailParLot, charge par EmailModel.GetAllEmailModel : EMAIL_MODEL ORDER BY EMAILMOD_TYPE,
    /// Outils\DLL\RigMetier\Mail\EmailModel.cs:54-57) sauf, pour un agent qui n'est pas d'Amitel, ceux reserves a Amitel
    /// (EMAILMOD_ONLY_AMITEL) -- le filtre de lot (_IsEditionLot) laisse tout passer, IModeleMailLot valant toujours 0 (EmailModel.cs:336-339).
    /// Le libelle d'ecran (EMAILMOD_LIBELLE_ECRAN) aide a le reconnaitre. Une base sans la table (un banc) n'en a aucun ; une colonne
    /// absente ne filtre rien.
    /// </summary>
    internal static async Task<ModeleCourrielEdition[]> ModelesCourrielAsync(BaseLue baseGreffe, bool estAmitel, CancellationToken ct)
    {
        var colonnes = await ColonnesAsync(baseGreffe, ct, "EMAIL_MODEL");
        if (!colonnes.Contains("EMAIL_MODEL.EMAILMOD_TYPE")) return [];
        var libelle = colonnes.Contains("EMAIL_MODEL.EMAILMOD_LIBELLE_ECRAN") ? "EMAILMOD_LIBELLE_ECRAN" : "NULL";
        var reserves = !estAmitel && colonnes.Contains("EMAIL_MODEL.EMAILMOD_ONLY_AMITEL") ? "WHERE ISNULL(EMAILMOD_ONLY_AMITEL, 0) = 0" : "";
        var modeles = new List<ModeleCourrielEdition>();
        await using var r = await baseGreffe.LireAsync(
            $"SELECT EMAILMOD_TYPE, {libelle} AS Libelle FROM v2.EMAIL_MODEL {reserves} ORDER BY EMAILMOD_TYPE", ct);
        while (await r.ReadAsync(ct))
            if (FormeLigne.Texte(r, "EMAILMOD_TYPE") is { Length: > 0 } type) modeles.Add(new ModeleCourrielEdition(type, FormeLigne.Texte(r, "Libelle")));
        return [.. modeles];
    }

    // ============================================================ RETIRER UNE EDITION ([SUP] de l'en-tete)

    /// <summary>Ce qui manque a la base du greffe pour verifier les regles 1, 2, 3, 4 et 7 de [SUP] (les tables et colonnes qu'elles lisent,
    /// « v2.TABLE.COLONNE ») ; null quand la regle se verifie. Les regles 5 et 6 lisent les colonnes de la lecture des editions.</summary>
    private sealed record ReglesSuppression(string? Infogreffe, string? Depot, string? Minute, string? Scanne, string? Courriel);

    private static ReglesSuppression Regles(HashSet<string> colonnes)
    {
        string? Manque(params string[] lues) => lues.Where(c => !colonnes.Contains(c)).Select(c => "v2." + c).ToArray() is { Length: > 0 } m
            ? string.Join(", ", m) : null;
        return new(Manque("DEMAT_GEIDE_DDE_EDITION.GEIDEDE_ID_DMNED"),
                   Manque("DEMANDE_EDITION.DMNED_NUM_DOCUMENT_EDITION", "DEMAT_CFEC.CFEC_GUID_DOCUMENT"),
                   Manque("DEMANDE_EDITION.DMNED_TYPE_DOCUMENT", "DEMANDE_EDITION.DMNED_CODE_ENTITE_SOURCE", "DEMANDE_EDITION.DMNED_VALEUR_ID_SOURCE"),
                   Manque("DEMANDE_EDITION.DMNED_NUM_LRAR", "LRAR_INFOS.LRARI_NUM_LRAR", "LRAR_INFOS.LRARI_TYPE_DATE", "LRAR_INFOS.LRARI_DATE_RECEPTION"),
                   Manque("DEMANDE_EDITION.DMNED_ID_EMAIL_ENVOYE"));
    }

    /// <summary>Ce que lisent les regles 1, 2, 3, 4 et 7 pour une edition (NULL de la base quand la regle ne se verifie pas).</summary>
    private sealed record EtatSuppression(int? Infogreffe, string Document, int? MemeDocument, string TypeDocument, int? Minutes, bool Scanne,
                                          string TypeRetourLrar, DateTime? ReceptionLrar, bool CourrielEnvoye);

    private static EtatSuppression Etat(SqlDataReader r)
    {
        int? Nombre(string colonne) => r[colonne] is DBNull ? null : Convert.ToInt32(r[colonne], CultureInfo.InvariantCulture);
        // Le type de document tel quel : RIG v2 le compare a « JGTM » en C#, casse comprise.
        return new EtatSuppression(Nombre("SupInfogreffe"), FormeLigne.Texte(r, "SupDocument"), Nombre("SupMemeDocument"),
                                   r["SupTypeDocument"] as string ?? "", Nombre("SupMinutes"), r["SupLrar"] is not DBNull,
                                   FormeLigne.Texte(r, "SupLrarType"), FormeLigne.DateDe(r, "SupLrarDate"), r["SupCourriel"] is not DBNull);
    }

    /// <summary>Le numero de document d'une edition, quand c'est un GUID que SQL Server convertit (ecart (a) de l'en-tete).</summary>
    private static Guid? DocumentGuid(string document)
        => Guid.TryParseExact(document, "D", out var g) || Guid.TryParseExact(document, "B", out g) ? g : null;

    /// <summary>Parmi les <paramref name="documents"/>, ceux qu'une ligne v2.DEMAT_CFEC porte (regle 2) : une seule lecture de la table pour
    /// toutes les editions (ecart (b) de l'en-tete).</summary>
    private static async Task<HashSet<Guid>> DeposesAuCoffreAsync(BaseLue baseGreffe, IEnumerable<Guid> documents, CancellationToken ct)
    {
        var deposes = new HashSet<Guid>();
        var parametres = documents.Distinct().Select((g, i) => new SqlParameter($"@g{i}", SqlDbType.UniqueIdentifier) { Value = g }).ToArray();
        if (parametres.Length == 0) return deposes;
        await using var r = await baseGreffe.LireAsync($"""
            SELECT DISTINCT cf.CFEC_GUID_DOCUMENT FROM v2.DEMAT_CFEC AS cf
            WHERE cf.CFEC_GUID_DOCUMENT IN ({string.Join(", ", parametres.Select(p => p.ParameterName))})
            """, ct, parametres);
        while (await r.ReadAsync(ct))
            if (r[0] is Guid g) deposes.Add(g);
        return deposes;
    }

    /// <summary>Les refus de RIG v2, au mot pres (CanDeleteDemandeEdition, DemandeEdition.cs:4463-4499).</summary>
    internal const string MotifInfogreffe = "Vous ne pouvez pas supprimer cette édition car elle a été centralisée sur Infogreffe.",
                          MotifCoffreFort = "Vous ne pouvez pas supprimer cette édition car elle a été déposée dans un coffre-fort.",
                          MotifMinute = "Vous ne pouvez pas supprimer la minute de cette décision car c'est la seule que vous avez éditée.",
                          MotifTribunal = "Vous ne pouvez pas supprimer cette édition car elle a été envoyé au tribunal digital.",
                          MotifCourriel = "Vous ne pouvez pas supprimer cette édition.";

    /// <summary>Le refus de la regle 4 : le type de retour et la date de reception du recommande (CanDeleteDemandeEdition, :4477-4486).</summary>
    internal static string MotifScanne(string typeRetour, DateTime? reception)
        => "Vous ne pouvez pas supprimer ce recommandé car il a été scanné : " + typeRetour + " le "
           + (reception?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) ?? "");

    /// <summary>Le refus d'une edition en cours de traitement ([ENC] de l'en-tete), sa phase dite comme RIG v2 la libelle.</summary>
    internal static string MotifEnCours(string libellePhase)
        => $"Vous ne pouvez pas supprimer cette édition : le service d'édition de RIG v2 la traite en ce moment (« {libellePhase} »).";

    /// <summary>Le refus d'une regle qui ne se verifie pas (ecart (c) de l'en-tete) : ce qu'elle refuse, ce qui manque a la base.</summary>
    internal static string MotifInverifiable(string refus, string manque)
        => $"La suppression ne se vérifie pas : RIG v2 refuse de retirer une édition {refus}, et la base du greffe n'a pas {manque}.";

    /// <summary>L'edition <paramref name="e"/> et si elle se retire : les sept regles de [SUP] dans leur ordre, la premiere qui tient (ou qui
    /// ne se verifie pas) donne le motif, puis la phase.</summary>
    private static EditionAttenteLue AvecVerdict(EditionAttenteLue e, EtatSuppression s, ReglesSuppression regles, HashSet<Guid> deposes)
    {
        string? motif =
            regles.Infogreffe is { } m1 ? MotifInverifiable("centralisée sur Infogreffe", m1)
            : s.Infogreffe > 0 ? MotifInfogreffe
            : regles.Depot is { } m2 ? MotifInverifiable("déposée dans un coffre-fort", m2)
            : s.MemeDocument <= 1 && DocumentGuid(s.Document) is { } g && deposes.Contains(g) ? MotifCoffreFort
            : regles.Minute is { } m3 ? MotifInverifiable("seule minute de sa décision", m3)
            : s.TypeDocument == "JGTM" && s.Minutes <= 1 ? MotifMinute
            : regles.Scanne is { } m4 ? MotifInverifiable("recommandée et scannée", m4)
            : s.Scanne ? MotifScanne(s.TypeRetourLrar, s.ReceptionLrar)
            : e.CoffreFort.Coche || (e.CoffreFort.Nature.Length > 0 && e.CoffreFort.Cible.Length > 0) ? MotifCoffreFort
            : e.TribunalDigital.Coche ? MotifTribunal
            : regles.Courriel is { } m7 ? MotifInverifiable("déjà envoyée par courriel", m7)
            : s.CourrielEnvoye ? MotifCourriel
            : e.EnCours ? MotifEnCours(e.LibellePhase)
            : null;
        return e with { Supprimable = motif is null, MotifNonSupprimable = motif };
    }

    // ============================================================ AJOUTER UN DESTINATAIRE, UN DOCUMENT ([REP], [INS], [DOC] de l'en-tete)

    /// <summary>Une edition d'une demande de l'affaire : son destinataire et sa source.</summary>
    private sealed record EditionDeLaDemande(int Id, string Designation, string BlocAdresse, string Courriel, string NomCoffre, string CodeEntite,
                                             string ValeurId, string Source);

    /// <summary>Toutes les editions (hors reeditees) des demandes du dossier <paramref name="dossier"/> qui ont une edition en attente, dans
    /// l'ordre des identifiants ([REP]). Une colonne que la base n'a pas se lit vide.</summary>
    private static async Task<List<EditionDeLaDemande>> EditionsDesDemandesAsync(BaseLue baseGreffe, int dossier, HashSet<string> colonnes,
                                                                              CancellationToken ct)
    {
        string C(string colonne) => colonnes.Contains("DEMANDE_EDITION." + colonne) ? $"e.{colonne}" : $"NULL AS {colonne}";
        var editions = new List<EditionDeLaDemande>();
        await using var r = await baseGreffe.LireAsync($"""
            SELECT e.DMNED_ID_DMNED, e.DMNED_DESIGNATION_DESTINATAIRE, e.DMNED_BLOC_ADRESSE_DESTINATAIRE, e.DMNED_ADRESSE_MAIL_DESTINATAIRE,
                   e.DMNED_NOM_COFFRE_FORT, {C("DMNED_CODE_ENTITE_DESTINATAIRE")}, {C("DMNED_VALEUR_ID_DESTINATAIRE")}, {C("DMNED_CODE_ENTITE_SOURCE")}
            FROM v2.DEMANDE_EDITION AS e
            WHERE e.DMNED_ID_DMND IN (SELECT x.DMNED_ID_DMND FROM rcs.DemandeLiee AS d JOIN v2.DEMANDE_EDITION AS x ON x.DMNED_ID_DMND = d.Id
                                      WHERE d.IdDossier = @dossier AND x.DMNED_PHASE_TRAITEMENT IN ({PhasesEnAttenteSql}))
              {(colonnes.Contains("DEMANDE_EDITION.DMNED_ID_DMNED_REEDITEE") ? "AND e.DMNED_ID_DMNED_REEDITEE IS NULL" : "")}
            ORDER BY e.DMNED_ID_DMNED
            """, ct, new SqlParameter("@dossier", dossier));
        while (await r.ReadAsync(ct))
        {
            string T(string colonne) => FormeLigne.Texte(r, colonne);
            editions.Add(new EditionDeLaDemande(Convert.ToInt32(r["DMNED_ID_DMNED"], CultureInfo.InvariantCulture), T("DMNED_DESIGNATION_DESTINATAIRE"),
                T("DMNED_BLOC_ADRESSE_DESTINATAIRE"), T("DMNED_ADRESSE_MAIL_DESTINATAIRE"), T("DMNED_NOM_COFFRE_FORT"),
                T("DMNED_CODE_ENTITE_DESTINATAIRE"), T("DMNED_VALEUR_ID_DESTINATAIRE"), T("DMNED_CODE_ENTITE_SOURCE")));
        }
        return editions;
    }

    /// <summary>La designation du document interne (EntiteXML.DOCUMENT_INTERNE, Outils\DLL\RigMetier\Divers\EntiteXML.cs:16) et son identifiant.</summary>
    internal const string DocumentInterne = "Document interne", IdDocumentInterne = "DOCUMENT_INTERNE";

    /// <summary>
    /// Les destinataires qu'on peut ajouter ([REP], [INS]) : ceux des <paramref name="editions"/> des demandes de l'affaire -- le document
    /// interne d'abord, puis un par designation, adresse, courriel, coffre, code et valeur d'entite, par designation -- puis les
    /// destinataires institutionnels ACTIFS, par type et libelle. Aucun sans edition lue (RIG v2 n'ouvre pas le tableau d'une demande qui
    /// n'en a pas) ; aucun institutionnel d'une table qui n'a pas ses colonnes.
    /// </summary>
    private static async Task<DestinataireProposable[]> DestinatairesProposablesAsync(BaseLue baseGreffe, IReadOnlyList<EditionDeLaDemande> editions,
                                                                                      HashSet<string> colonnes, CancellationToken ct)
    {
        if (editions.Count == 0) return [];
        var proposables = new List<DestinataireProposable> { new(IdDocumentInterne, false, DocumentInterne, "", "", "", "", "", "") };
        var source = new Dictionary<(string, string, string, string, string, string), DestinataireProposable>();
        foreach (var e in editions)
        {
            if (e.Designation.Length == 0 || e.Designation == DocumentInterne) continue;
            var cle = (e.Designation, e.BlocAdresse, e.Courriel, e.NomCoffre, e.CodeEntite, e.ValeurId);
            if (!source.ContainsKey(cle))
                source[cle] = new DestinataireProposable($"DEMANDE_EDITION_{e.Id}", false, e.Designation, e.BlocAdresse, e.Courriel, e.NomCoffre, "",
                                                        e.CodeEntite, e.ValeurId);
        }
        proposables.AddRange(source.Values.OrderBy(d => d.Designation, StringComparer.OrdinalIgnoreCase).ThenBy(d => d.Id, StringComparer.Ordinal));

        if (!new[] { "DTINS_CODE", "DTINS_LIBELLE", "DTINS_TYPE", "DTINS_ACTIF" }.All(c => colonnes.Contains("DESTINATAIRE_INSTITUTIONNEL." + c)))
            return [.. proposables];
        string C(string colonne) => colonnes.Contains("DESTINATAIRE_INSTITUTIONNEL." + colonne) ? colonne : $"NULL AS {colonne}";
        var coffre = colonnes.Contains("DESTINATAIRE_INSTITUTIONNEL.DTINS_NOM_COFFRE")
            ? colonnes.Contains("DESTINATAIRE_INSTITUTIONNEL.DTINS_DATE_DEMARRAGE_COFFRE")
                ? "CASE WHEN DTINS_DATE_DEMARRAGE_COFFRE > CAST(CAST(GETDATE() AS date) AS datetime) THEN NULL ELSE DTINS_NOM_COFFRE END"
                : "DTINS_NOM_COFFRE"
            : "NULL";
        await using var r = await baseGreffe.LireAsync($"""
            SELECT DTINS_CODE, DTINS_LIBELLE, {C("DTINS_BLOC_ADRESSE")}, DTINS_TYPE, {C("DTINS_ADRESSE_MAIL")}, {coffre} AS NomCoffre
            FROM v2.DESTINATAIRE_INSTITUTIONNEL WHERE DTINS_ACTIF = 1 ORDER BY DTINS_TYPE, DTINS_LIBELLE, DTINS_CODE
            """, ct);
        while (await r.ReadAsync(ct))
        {
            string T(string colonne) => FormeLigne.Texte(r, colonne);
            proposables.Add(new DestinataireProposable($"DESTINATAIRE_INSTITUTIONNEL_{T("DTINS_CODE")}", true, T("DTINS_LIBELLE"), T("DTINS_BLOC_ADRESSE"),
                                                       T("DTINS_ADRESSE_MAIL"), T("NomCoffre"), T("DTINS_TYPE"), "INST_" + T("DTINS_TYPE"), T("DTINS_CODE")));
        }
        return [.. proposables];
    }

    /// <summary>Les documents qu'on peut envoyer ([DOC]) : les parametres d'edition FUSION_RIG affiches dont l'entite source est celle d'une
    /// des <paramref name="editions"/> (casse ignoree ; une source vide prend ceux qui n'en ont pas), par code. Aucun d'une table qui n'a
    /// pas ses colonnes.</summary>
    private static async Task<DocumentProposable[]> DocumentsProposablesAsync(BaseLue baseGreffe, IReadOnlyList<EditionDeLaDemande> editions,
                                                                              HashSet<string> colonnes, CancellationToken ct)
    {
        var sources = editions.Select(e => e.Source.ToUpperInvariant()).Distinct(StringComparer.Ordinal).ToArray();
        if (sources.Length == 0
            || !new[] { "PRMED_CODE", "PRMED_LIBELLE", "PRMED_AFFICHER", "PRMED_LISTE", "PRMED_CODE_ENTITE_SOURCE" }.All(c => colonnes.Contains("PARAMETRE_EDITION." + c)))
            return [];
        var parametres = sources.Select((v, i) => new SqlParameter($"@s{i}", v)).ToArray();
        var documents = new List<DocumentProposable>();
        await using var r = await baseGreffe.LireAsync($"""
            SELECT p.PRMED_CODE, p.PRMED_LIBELLE, p.PRMED_CODE_ENTITE_SOURCE FROM v2.PARAMETRE_EDITION AS p
            WHERE p.PRMED_AFFICHER = 1 AND p.PRMED_LISTE LIKE '%TYPE[_]GENERATION="FUSION[_]RIG"%'
              AND UPPER(ISNULL(p.PRMED_CODE_ENTITE_SOURCE, '')) IN ({string.Join(", ", parametres.Select(p => p.ParameterName))})
            ORDER BY p.PRMED_CODE
            """, ct, parametres);
        while (await r.ReadAsync(ct))
            documents.Add(new DocumentProposable(FormeLigne.Texte(r, "PRMED_CODE"), FormeLigne.Texte(r, "PRMED_LIBELLE"), FormeLigne.Texte(r, "PRMED_CODE_ENTITE_SOURCE")));
        return [.. documents];
    }

    /// <summary>Pourquoi l'affaire <paramref name="numero"/> au SIREN <paramref name="siren"/> (ses chiffres) n'est rattachee a rien : le
    /// motif de la lecture, et le refus de l'ecriture des changements (EcrivainEditionsAttente.cs, lot 2).</summary>
    internal static string MotifNonRattachee(string numero, string siren)
        => $"Aucun dossier RCS de la base du greffe ne porte le numéro de gestion « {numero} » avec le SIREN « {siren} » : " +
           "l'affaire n'est rattachée à aucune demande d'édition.";

    // Les bits de TYPE_MODE_ENVOI que lit le mode d'envoi ([ENV], DemandeEditionPourServices.cs:89-100).
    private const int Suivie = 16, Signature = 32, Recommandee = 64, EnvoiLR = 1024;

    /// <summary>Le mode d'envoi postal du masque DMNED_MODE_ENVOI <paramref name="masque"/>, comme RIG v2 le lit ([ENV] de l'en-tete) ;
    /// relu par l'ecriture (EcrivainEditionsAttente.cs) pour dire si un mode envoye est un changement.</summary>
    internal static string ModeEnvoi(int? masque)
        => masque is not { } m || m < 0 ? "simple"
         : (m & Recommandee) != 0 ? "lrar"
         : (m & (Signature | Suivie)) != 0 ? "simple"
         : (m & EnvoiLR) != 0 ? "lr"
         : "simple";

    /// <summary>Une demande d'edition, ses canaux et ce qui y est encore modifiable (tableau de l'en-tete).</summary>
    private static EditionAttenteLue Ligne(SqlDataReader r)
    {
        string T(string colonne) => FormeLigne.Texte(r, colonne);
        bool Coche(string colonne) => r[colonne] is bool b && b;
        var phase = T("DMNED_PHASE_TRAITEMENT");
        var modifiable = PhasesModifiables.Contains(phase);
        var groupe = T("DMNED_NUM_GROUPE");
        var groupee = groupe.Length > 0;
        var imprimante = groupee && T("GPIMP_NOM_IMPRIMANTE") is { Length: > 0 } duGroupe ? duGroupe : T("DMNED_IMPRIMANTE");
        var lot = T("DMNED_LOT") is { Length: > 0 } l ? l : T("GPIMP_NOM_LOT");
        int? exemplaires = r["DMNED_NOMBRE_EXEMPLAIRE"] is DBNull ? null : Convert.ToInt32(r["DMNED_NOMBRE_EXEMPLAIRE"], CultureInfo.InvariantCulture);
        var tribunal = r["DETD_ID_DETD"] is not DBNull;
        return new EditionAttenteLue(
            Convert.ToInt32(r["DMNED_ID_DMNED"], CultureInfo.InvariantCulture),
            r["DMNED_ID_DMND"] is DBNull ? null : Convert.ToInt32(r["DMNED_ID_DMND"], CultureInfo.InvariantCulture),
            T("DMND_NUM_DEMANDE"), T("DMND_CODE_PROSS"),
            new DestinataireAttente(T("DMNED_DESIGNATION_DESTINATAIRE"), T("DMNED_BLOC_ADRESSE_DESTINATAIRE"), T("DMNED_TYPE_PAPIER")),
            T("DMNED_LIBELLE_DOCUMENT"), phase, Libelles.GetValueOrDefault(phase, phase), PhasesEnCours.Contains(phase), lot, groupe,
            new ImpressionAttente(Coche("DMNED_IMPRESSION"), exemplaires, imprimante, modifiable, modifiable && !groupee,
                                  ModeEnvoi(r["DMNED_MODE_ENVOI"] is DBNull ? null : Convert.ToInt32(r["DMNED_MODE_ENVOI"], CultureInfo.InvariantCulture))),
            new CanalAttente(Coche("DMNED_ENVOI_AU_COFFRE"), T("DMNED_NOM_COFFRE_FORT"), T("DMNED_CODE_CFECP"), modifiable),
            new CanalAttente(Coche("DMNED_ENVOI_PAR_MAIL"), T("DMNED_ADRESSE_MAIL_DESTINATAIRE"), T("DMNED_EMAIL_TYPE"), modifiable),
            new CanalAttente(tribunal, T("DETD_SIREN") is { Length: > 0 } sirenTd ? sirenTd : T("DETD_IDENUM_ID"),
                             T("DMNED_TRIBUNAL_DIGITAL_NATURE_DOC"), modifiable));
    }
}
