using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.Socle;
using static RigV3.Serveur.Socle.EcransGeneres.LecteurEditionsAttente;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// ENREGISTRER LES CHANGEMENTS DU PANNEAU EDITIONS sur les demandes d'edition EN ATTENTE d'une affaire (v2.DEMANDE_EDITION de la base du
/// greffe). Plan « Panneau Editions : lire les vraies editions en attente de l'affaire, Valider les » (plan-8b84ee34, fil chef conv-2338),
/// lot 2, 03/12/2026. Route : RoutesEditionsAttente.Enregistrer (ModuleEditionsAttente.cs) ; contrat : Contrats/Socle/EditionsAttente.cs ;
/// la lecture, le tableau phases x canaux et ses sources ([PH], [SAV], [GRP], [DIF], [TAB]...) : en-tete de LecteurEditionsAttente.cs.
/// Joue dans la transaction et le journal des gestes du socle (GesteEnCours, EcrivainsEcrans.JouerAsync pour un ecran fait main), comme
/// EcrivainEditionsDifferees.cs : un refus annule tout, RIEN n'est ecrit ni trace. Plan « Editions : ajouter et supprimer un
/// destinataire » (plan-b3b4f134, fil chef conv-2375), lot 3, 05/12/2026 : le meme envoi AJOUTE et RETIRE des destinataires (plus bas).
///
/// LE GESTE DE RIG v2 REPRIS pour les CHANGEMENTS : PROC_EDT_DIFF, le seul qui modifie EN PLACE une edition deja en file parmi les sources
/// lues ([DIF], OPE_LISTE_LOT.cs:53-87) : UPDATE v2.DEMANDE_EDITION des SEULES colonnes changees. Le plan-8b84ee34 excluait toute
/// nouvelle edition (le tableau d'editions PROC_TABLEAU_LOT3, [TAB], en cree une) ; la demande du 05/12/2026 (« faut pouvoir ajouter et
/// supprimer un destinataire aussi ») LEVE cette exclusion pour l'ajout et le retrait d'un destinataire, et pour eux seuls : un
/// changement ne cree toujours ni edition, ni groupe.
///
/// CONTROLES, tous joues avant la premiere ecriture, chaque faute rendue sur sa ligne (ChampEnErreur, Id = l'edition, Champ = la colonne
/// du panneau, ColonnesEditionAttente) :
///   1. l'envoi porte au moins un changement, un ajout ou un retrait ; une edition n'y est changee qu'une fois, retiree qu'une fois, et
///      jamais changee ET retiree ;
///   2. l'affaire est rattachee : rcs.Dossier par numero de gestion ET SIREN (LecteurEditionsAttente.RequeteDossier, le meme motif) ;
///   3. l'edition existe et APPARTIENT a l'affaire : sa demande porte ce dossier (DMND_ID_DSRCS, GetIEDITION_VGEDByDossierRCS) ;
///   4. elle est ENCORE EN ATTENTE : phase de PhasesModifiables ou PhasesEnCours ; E, EZ et toute autre = emise, rien n'y change ;
///   5. le CANAL est encore modifiable dans cette phase (tableau du lot 1) : en cours (CT, IT, GT, PT) rien ; imprimante et lot figes des
///      que l'edition est dans un groupe d'impression ([GRP]) ; Tribunal digital : EditionTribunalDigital.cs (ci-dessous) ;
///   6. les regles de RIG v2, OPE_TAB_LOT3._VerifierLot2 (RIG\DLL\Processus\PROC_TABLEAU_LOT3\Processus\OPE_TAB_LOT3.cs), au mot pres, sur
///      l'etat qu'aurait l'edition apres le changement, pour le canal change :
///        - courriel coche : chaque adresse (separees par « ; »), une fois nettoyee de ses espaces et des « ; » en trop, suit RegEx.Email
///          (Outils\DLL\RigTools\TOOLS\RegEx.cs:17-19, IsMatch :61-68 ; la regle commune AdresseCourriel, Contrats/Socle/EditionsAttente.cs)
///          -- « Le courriel (x) n'est pas correct. » (:644-649) ; sans adresse, ou sans modele de courriel (DMNED_EMAIL_TYPE, celui que le
///          batch d'envoi lit : EditionLot2EnvoieMail.cs:104-110) -- les deux messages de :651-660 ; ces regles jouent quand la case, les
///          adresses OU le modele changent ;
///        - MODELE DU COURRIEL (demande du 10/12/2026, conv-2444 : le panneau n'avait aucun moyen d'en choisir un) : un modele des modeles
///          du greffe (v2.EMAIL_MODEL), comme TreeviewDestinataire.ModeleEmail de RIG v2 (PROC_TABLEAU_LOT3\Classes\TreeviewDestinataire.cs:
///          282-293, qui ignore en silence un type inconnu -- ici refuse, ModeleCourrielInconnu). Un modele reserve a Amitel s'accepte :
///          RIG v2 ne le cache que dans la liste (LecteurEditionsAttente.ModelesCourrielAsync). Change, il efface le sujet et le corps
///          (DMNED_EMAIL_SUJET, DMNED_EMAIL_CORPS) pris de l'ancien : le batch prend alors ceux du nouveau (EditionLot2EnvoieMail.cs:113-114),
///          ce que fait le detail du destinataire de RIG v2 en les recopiant (OPE_DESTINATAIRE.Modele_AfterChangementValeur, :426-436) ;
///        - impression cochee sans imprimante ni file differee -- « Vous n'avez pas sélectionné de file différée ni d'imprimante. »
///          (:698-699 ; RIG v2 refuse le meme cas en :680-683 par « L'imprimante  n'existe pas. ») ;
///        - exemplaires : plus de 0 -- « Attention, le nombre d'exemplaire d'une édition doit être positif » (:695-696) ;
///   7. une edition a imprimer, hors de tout groupe, dans une file differee (DMNED_LOT d'un lot non direct) rejoint le groupe EN COURS de
///      son lot, comme a la validation de RIG v2 (TableauEditionLot2Parametre.cs:204-232, GroupeImpression.GetGroupeImpressionEnCoursParLot,
///      GroupeImpression.cs:63-71 : phase I, sans date de fin, le plus recent) ; RIG v2 en cree un s'il n'y en a pas -- ICI refuse, rien
///      n'est insere. Un lot direct (v2.LOT.LOT_DIRECT, ou aucun lot) n'a pas de groupe : le moteur le cree (:219-224).
///
/// ECRITURE : les colonnes changees seules ; decochee, une edition prete a imprimer (P) passe emise (E) -- RequeteSauve, DemandeEdition.cs:
/// 1124-1131, et [DIF] :58-63 ; elle RESTE dans son groupe, barree, comme dans EcrivainEditionsDifferees.cs (le retrait du groupe se fait
/// a la cloture du lot, EcrivainEditionsDifferees.CloturerAsync). Trace : famille « demande », « a modifie », une par edition, avant et apres
/// des seules colonnes changees.
///
/// ============================================================ AJOUTER UN DESTINATAIRE (plan-b3b4f134 lot 3)
/// Sources : D:\RigApplication\Source, fichiers sans modification locale (git status du 05/12/2026). Ce qui se propose et ce qui se
/// retire est RELU par LecteurEditionsAttente.LireAsync dans la transaction du geste (BaseLue) : la meme liste que le panneau a montree.
///   [AJ]  RIG\DLL\Processus\PROC_TABLEAU_LOT3\Processus\TreeviewEditions.cs : « Ajouter un destinataire pour cette edition »
///         (FormChoixDestinataire_ShowModalClosed, :2221-2310) et « Ajout d'editions » (FormAjoutEdition_ShowModalClosed, :2497-2546) partent
///         de la LIGNE choisie (AjoutEditionAttente.Modele) : IEditionNouvelleEdition puis IEditionSetDestinataire. Sans document, la
///         nouvelle edition est la COPIE du modele (Outils\DLL\RigMetier\Edition\DemandeEdition.cs:4129-4140, CreateNouvelleDemandeEdition
///         :431-470 : toutes ses colonnes, date de creation, phase C ; vides : groupe, ordre du groupe, reeditee, dates de pre-generation et
///         de pre-emission, courriel envoye ; le document sauf en EMISSION_SIMPLE). Avec un document (AjoutEditionAttente.Document, un
///         DocumentProposable de la SOURCE du modele, OPE_ChoixEdition.cs), elle est celle du parametre d'edition
///         (CreateDemandeEditionWithParametreEdition :682-717, EditionsV2.RepriseParametreAsync puis EditionsV2.DemandeEditionAsync) sur la
///         demande du modele, dont elle reprend recto verso, affichage, impression, agrafage, imprimante, exemplaires, source et libelle
///         source (:4142-4151). Dans les deux cas « USER » du lot et de l'imprimante devient le compte de l'agent (:4137, :4142).
///         IEditionSetDestinataire (:4226-4350) : la fiche du destinataire (designation, bloc d'adresse, courriel, code et valeur d'entite,
///         coffre ; « Document interne » sans rien pour le document interne), le courriel remis a zero (sujet, corps, modele, case), sans
///         agrafage, sans Tribunal digital ; sans coffre, ni case coffre ni nature CFE-CP. SauveIEdition (:3902-3950) : nouvelle, enregistree
///         telle quelle ; ni coffre coche, ni nom de coffre ni nature ; agent comme utilisateur et interlocuteur.
///   CONTROLES de l'ajout, chaque faute sur l'ajout (Id = AjoutEditionAttente.IdErreur(rang)) : le destinataire est un
///         DestinatairesProposables de la lecture ; le modele une edition EN ATTENTE de l'affaire (une de ses Lignes) ; le document un
///         DocumentsProposables de sa source (casse ignoree) ; le destinataire n'a pas deja ce document -- meme demande, meme libelle, meme
///         source, meme destinataire (designation, bloc d'adresse, code et valeur d'entite ; le document interne n'en fait qu'un), parmi les
///         editions de la demande hors reeditees et celles retirees dans le meme envoi, et les ajouts precedents -- « Cette édition existe
///         déjà. » (TreeviewEditions.cs:2520, _IsEditionDejaAjoutee :2549-2560) ; puis _VerifierLot2 sur la nouvelle edition (OPE_TAB_LOT3.cs:
///         609-700) : exemplaires a 0 ou vides ramenes a 1 et papier NORMAL hors impression (:617-622), impression sans imprimante ni file
///         differee refusee (SansImprimante) -- le courriel, remis a zero, n'a rien a verifier.
///   ECRITURE : une ligne v2.DEMANDE_EDITION par ajout, des seules colonnes que la base porte ; trace « demande », « a cree ».
///   NON REPRIS (nomme) : la nouvelle edition n'est rangee dans aucun groupe d'impression -- la validation du tableau des editions
///         (PROC_TABLEAU_LOT3.cs:133-172) n'en range aucune, le service d'edition s'en charge ; le Tribunal digital du destinataire (la
///         lecture ne le porte pas, DemandeEditionTribunalDigital non cree) ; la fiche INFO_DESTINATAIRE et la ligne d'edition que
///         SauveIEdition recree (DMNED_ID_INFDS vide) ; le recommande (DMNED_NUM_LRAR vide : _CreerLRARRig, _InsertLrar) ;
///         DMNED_MODE_ENVOI, vide comme dans EditionsEvenement.cs (MODE_ENVOI_LRAR_ACTIF absent de la base du greffe) ;
///         DMNED_PARAMETRE_GENERATION d'un document (EditionsV2, NON REPRIS) ; les listes de distribution ; « Certaines éditions existent
///         déjà. » (:2308), qui IGNORE le doublon -- ici refuse, rien n'est ecrit. DMNED_LES_NUMEROS : ceux du modele, que
///         GenererLesNumeros (:1448-1494) calcule de la seule source, la meme.
///
/// ============================================================ RETIRER UN DESTINATAIRE (plan-b3b4f134 lot 3)
///   [RET] DemandeEdition.CanDeleteDemandeEdition (DemandeEdition.cs:4463-4499) puis SupprimerEdition (:4501-4531), le geste du pool des
///         editions de RIG v2 (RIG\EXE\Accueil\PROC_PoolEdition\OPE_POOL.cs:396). CONTROLES, chaque faute sur l'edition (Id) : 3 et 4 de
///         ci-dessus (une edition en cours se retire pas non plus), puis le verdict de la lecture -- EditionAttenteLue.Supprimable, sinon
///         MotifNonSupprimable, au mot pres de RIG v2 (les sept regles d'IsEditionSupprimable, en-tete de LecteurEditionsAttente.cs) ; enfin
///         une edition qui a un courriel prepare (v2.DEMANDE_EDITION_EMAIL) : DemandeEdition.Delete ne la supprime pas (:1441-1446, « On doit
///         garder la trace ») -- ici refusee, avec ce motif.
///   ECRITURE, dans l'ordre de SupprimerEdition, chaque table cherchee avant d'y ecrire (une base de banc ne les porte pas toutes) : la copie
///         de l'edition dans v2.DEMANDE_EDITION_SUPPRIMEE (DemandeEditionSupprimee.CreateDemandeEditionSupprimee, DemandeEditionSupprimee.cs:
///         25-43 : chaque DMNED_ en DMNES_, l'edition, la date et l'auteur de la suppression ; l'etat d'emission « E » s'il est vide, :4505-
///         4507) ; les reeditees qui la designent detachees (SupprimerLienDemandeReeditee :2370-2379) ; son historique et celui de ses
///         courriels (DEMANDE_EDITION_HISTO, DEMANDE_EDITION_EMAIL_HISTO, :2397-2399) ; ses impressions supplementaires (:2381-2395) ; ses
///         evenements (JOURNAL_EVENEMENT, JournalEvenement.cs:174-183, :205-207) ; puis la ligne v2.DEMANDE_EDITION. Trace « demande »,
///         « a supprime ». Le recommande (:4512-4526) : RIG v2 ne supprime que celui que GetLrarInfoNonEnvoye trouve (LrarInfo.cs:60-68,
///         type de retour pose) -- celui que la regle SCANNE refuse ; sur une edition qui se retire, rien.
///
/// ============================================================ LE TRIBUNAL DIGITAL (lot 29 du plan-9ec7f16d, 25/12/2026)
/// La case refusee par le lot 2 s'ecrit : cochee, la ligne v2.DEMANDE_EDITION_TRIBUNAL_DIGITAL nait si le destinataire a un compte au portail (l'annuaire, eteint par
/// defaut : refusee sans lui) ; decochee, elle s'en va tant que le document n'est pas parti. Sources et controles : EditionTribunalDigital.cs.
///
/// NON REPRIS (nomme) :
///   - le CHOIX du mode d'envoi postal (Simple, LR, LRAR) : refuse, ci-dessous (MODE D'ENVOI) ;
///   - le RECALCUL de DMNED_MODE_ENVOI que RIG v2 fait a chaque enregistrement d'une edition (Sauve, DemandeEdition.cs:1308 ->
///     _MAJModeEnvoi :1235-1288) quand le parametre MODE_ENVOI_LRAR_ACTIF du greffe est actif : Impression decochee, le bit postal
///     (Recommandee 64, EnvoiLR 1024 ou Simple 8) est retire, cochee sans bit postal, Simple 8 est ajoute (:1249-1267) ; les bits Coffre 128,
///     Courriel 512 et Tribunal 256 suivent les cases (:1269-1286). Le tableau du lot 2, lui, meme sans ce parametre, quand le coffre ou le
///     courriel change ou que le Tribunal digital est actif (RIG\EXE\Accueil\PROC_TABLEAU_LOT_2\OPE_TABLOT2.cs:1320-1328), appelle
///     MiseAJourModeEnvoiSaisi (DemandeEditionPourServices.cs:383-402) : il ne retire jamais le bit postal ; il pose Simple 8 sur une colonne
///     vide (NULL), puis fait suivre les bits Courriel, Coffre et Tribunal (retires seulement si la colonne n'est pas negative).
///     Ici, changer Impression, Coffre-fort ou Courriel laisse le masque tel quel : le bit postal lu reste ; seul le bit Tribunal suit sa case ;
///   - le sujet et le corps du courriel (le batch prend ceux du modele quand ils sont vides, EditionLot2EnvoieMail.cs:113-114) ;
///   - les controles de RIG v2 sur ce que le panneau ne montre pas : existence de l'imprimante et du type de papier (_IsImprimanteExists,
///     _IsTypePapierExists), document interne, avertissement non bloquant au-dela de 20 exemplaires (:692-693) ; le coffre-fort d'un
///     greffe qui n'en a pas (IEditionIsEnvoiAuCoffre, DemandeEdition.cs:3602-3607).
///
/// ============================================================ MODE D'ENVOI (plan-b3a40c25, lot 3, 10/12/2026)
/// ChangementEditionAttente.ModeEnvoi, le choix Simple · LR · LRAR du panneau : le mode que la lecture rend (ImpressionAttente.ModeEnvoi,
/// [ENV] de LecteurEditionsAttente.cs) n'est pas un changement ; un AUTRE est REFUSE sur la colonne Impression, motif ModeEnvoiEdition.Fige
/// (Contrats/Socle/EditionsAttente.cs), le meme mot pour mot sur le choix fige du panneau (Pont/PlanTravailEditions.cs). Rien n'est ecrit
/// dans DMNED_MODE_ENVOI, parce qu'y poser le masque (Recommandee 64, EnvoiLR 1024) CONTREDIT RIG v2, qu'un greffe ait ou non ses deux
/// parametres (D:\RigApplication\Source, lu le 10/12/2026) :
///   - aucun geste du tableau des editions (PROC_TABLEAU_LOT3) ne CHOISIT le mode postal d'une edition en place. Il ne fait que l'AFFICHER a
///     cote de la case Imprimer (LS, LR, LRAR), et seulement si le parametre MODE_ENVOI_LRAR_ACTIF du greffe est actif (Classes\
///     NodeCheckboxLot2.cs:303-323). Seuls l'enregistrement et le tableau du lot 2 le RECALCULENT d'apres les cases (NON REPRIS ci-dessus) :
///     ils retirent le bit postal (Impression decochee, a l'enregistrement seulement) ou posent Simple 8, jamais LR ni LRAR ;
///   - passer en LRAR, c'est CREER une autre edition : « Dupliquer l'edition », menu present seulement si TABLEAU_LRAR_ACTIF
///     (Processus\TreeviewEditions.cs:235, :1264-1268), copie l'edition (ToolStripMenuItem_AjouterEditionLRAR, :2771-2887), cherche la
///     maquette « _LRAR », pose le mode de la COPIE par IEdition.ModeEnvoi (MODE_ENVOI_LA_POSTE_LRAR 3 ou _SIMPLE 0, :57-58 et :2837 ;
///     DemandeEdition.cs:3841-3860 : 3 -> Recommandee 64, 0 -> Simple 8), et l'imprime JLRAR d'une copie en LRAR ; l'edition d'origine ne change pas ;
///   - LR (1024) n'est le choix d'aucun geste : RIG v2 le pose a la CREATION, depuis le parametre d'edition (MODE_ENVOI « LR » ou
///     PRMED_LOT_LR), si MODE_ENVOI_LRAR_ACTIF (DemandeEdition.cs:4158-4171, JUDICIAIRE\EvenementProcedure.cs:3459-3471) ; IEdition.ModeEnvoi
///     n'a aucune valeur pour LR (« Mode envoi non La poste ») ;
///   - sans MODE_ENVOI_LRAR_ACTIF, RIG v2 laisse la colonne vide a la creation (memes lignes) et _MAJModeEnvoi ne la touche pas a
///     l'enregistrement (DemandeEdition.cs:1235-1239). Ces deux parametres sont dans la table commune RIG_PARAMETRE, que la base V3 n'a pas
///     (ni RIG_DEV) : le serveur ne sait pas si le greffe les a.
/// NON REPRIS (nomme) : « Dupliquer l'edition » en LRAR (une nouvelle edition, sa maquette _LRAR, l'imprime JLRAR).
/// </summary>
// fix-ok: pas un correctif -- fichier neuf du lot 2 (plan-8b84ee34) ; ses deux retouches, a la redaction, rangent les regles d'impression
// sous le refus « imprimante figee » : une edition groupee ne recoit pas un second refus sur le meme canal. Lot 3 du plan-b3b4f134 : l'ajout
// et le retrait d'un destinataire ; sa retouche lit le code du document hors du lambda de recherche (a.Document y restait « peut-etre nul »).
internal static class EcrivainEditionsAttente
{
    /// <summary>Le nom de l'ecran au journal des gestes : le panneau Editions de la vue du dossier.</summary>
    internal const string Ecran = "Éditions de l'affaire";

    internal const string AucunChangement = "Aucun changement : rien n'est enregistré.";

    /// <summary>OPE_TAB_LOT3.cs:698-699, au mot pres.</summary>
    internal const string SansImprimante = "Vous n'avez pas sélectionné de file différée ni d'imprimante.";

    /// <summary>OPE_TAB_LOT3.cs:695-696, au mot pres.</summary>
    internal const string ExemplairesNuls = "Attention, le nombre d'exemplaire d'une édition doit être positif";

    /// <summary>TreeviewEditions.cs:2520, au mot pres : le destinataire a deja ce document.</summary>
    internal const string DejaPresente = "Cette édition existe déjà.";

    /// <summary>OPE_TAB_LOT3.cs:647, au mot pres.</summary>
    internal static string CourrielIncorrect(string faux) => $"Le courriel ({faux}) n'est pas correct.";

    /// <summary>OPE_TAB_LOT3.cs:654-655, au mot pres (l'adresse vide est ecrite telle quelle, comme RIG v2).</summary>
    internal static string CourrielVide(string adresse)
        => $"L'envoi par courriel nécessite un courriel valide et le type de message à envoyer. Le courriel {adresse} n'est pas correct.";

    /// <summary>OPE_TAB_LOT3.cs:657-658, au mot pres.</summary>
    internal static string SansModeleCourriel(string type)
        => $"L'envoi par courriel nécessite le type de message à envoyer. Le modèle de courriel {type} n'est pas correct.";

    internal static string ModeleCourrielInconnu(string type) => $"Le modèle de courriel « {type} » n'existe pas dans les modèles du greffe.";

    internal static string PasDansLaFile(int id) => $"L'édition {id} n'est pas dans la file des éditions de la base.";

    internal static string AutreAffaire(int id, string numero) => $"L'édition {id} n'est pas une édition de l'affaire {numero} : rien n'y est modifié.";

    internal static string PlusEnAttente(string document, string phase)
        => $"L'édition « {document} » n'est plus en attente (phase « {Libelles.GetValueOrDefault(phase, phase)} ») : rien n'y est modifiable.";

    internal static string PlusEnAttenteRetrait(string document, string phase)
        => $"L'édition « {document} » n'est plus en attente (phase « {Libelles.GetValueOrDefault(phase, phase)} ») : elle ne se retire plus.";

    internal static string EnCours(string document, string phase)
        => $"L'édition « {document} » est en cours de traitement par la chaîne d'édition de RIG v2 (phase « {Libelles.GetValueOrDefault(phase, phase)} ») : "
           + "rien n'y est modifiable.";

    internal static string ImprimanteFigee(string document, string groupe)
        => $"L'édition « {document} » est déjà dans le groupe d'impression {groupe} : elle s'imprime sur l'imprimante et dans le lot du groupe, "
           + "qui ne se changent plus.";

    internal static string SansLotOuvert(string document, string lot)
        => $"Aucun lot « {lot} » ouvert dans les éditions différées : l'édition « {document} » ne peut pas y être rangée (rien n'est créé ici).";

    internal static string CourrielPrepare(string document)
        => $"RIG v2 ne retire pas l'édition « {document} » : un courriel y est préparé, et il en garde la trace.";

    internal static string DestinataireInconnu(string destinataire, string numero)
        => $"« {destinataire} » n'est pas un destinataire qu'on peut ajouter aux éditions de l'affaire {numero} : rien n'est ajouté.";

    internal static string ModeleInconnu(int id, string numero)
        => $"L'édition {id} n'est pas une édition en attente de l'affaire {numero} : aucun destinataire n'y est ajouté.";

    internal static string DocumentInconnu(string code, string source)
        => $"Le document « {code} » ne s'envoie pas depuis la source « {source} » : rien n'est ajouté.";

    /// <summary>L'edition telle que la base la porte, verrouillee jusqu'a la fin du geste (UPDLOCK) : le service d'edition de RIG v2 ne
    /// change pas sa phase entre le controle et l'ecriture.</summary>
    private const string RequeteEdition = """
        SELECT e.DMNED_ID_DMNED, d.IdDossier AS DMND_ID_DSRCS, e.DMNED_PHASE_TRAITEMENT, e.DMNED_LIBELLE_DOCUMENT, e.DMNED_DESIGNATION_DESTINATAIRE,
               e.DMNED_NUM_GROUPE, e.DMNED_LOT, g.GPIMP_NOM_LOT, g.GPIMP_NOM_IMPRIMANTE, e.DMNED_IMPRESSION, e.DMNED_NOMBRE_EXEMPLAIRE,
               e.DMNED_IMPRIMANTE, e.DMNED_ENVOI_AU_COFFRE, e.DMNED_NOM_COFFRE_FORT, e.DMNED_ENVOI_PAR_MAIL, e.DMNED_ADRESSE_MAIL_DESTINATAIRE,
               e.DMNED_EMAIL_TYPE,
               CONVERT(bit, CASE WHEN EXISTS (SELECT 1 FROM v2.DEMANDE_EDITION_TRIBUNAL_DIGITAL AS t WHERE t.DETD_ID_DMNED = e.DMNED_ID_DMNED)
                                 THEN 1 ELSE 0 END) AS TRIBUNAL
        FROM v2.DEMANDE_EDITION AS e WITH (UPDLOCK, ROWLOCK)
        LEFT JOIN rcs.DemandeLiee AS d ON d.Id = e.DMNED_ID_DMND
        LEFT JOIN v2.GROUPE_IMPRESSION AS g ON g.GPIMP_NUM_GROUPE = e.DMNED_NUM_GROUPE
        WHERE e.DMNED_ID_DMNED = @id
        """;

    /// <summary>Le groupe en cours d'un lot non direct (GroupeImpression.cs:63-71) ; vide si le lot est direct (v2.LOT.LOT_DIRECT) ;
    /// null s'il n'y en a pas.</summary>
    private const string RequeteGroupeDuLot = """
        SELECT CASE WHEN EXISTS (SELECT 1 FROM v2.LOT AS l WHERE UPPER(l.LOT_NOM) = UPPER(@lot) AND l.LOT_DIRECT = 1) THEN ''
                    ELSE (SELECT TOP (1) g.GPIMP_NUM_GROUPE FROM v2.GROUPE_IMPRESSION AS g
                          WHERE g.GPIMP_PHASE_TRAITEMENT = 'I' AND g.GPIMP_NOM_LOT = UPPER(@lot) AND g.GPIMP_DATE_FIN IS NULL
                          ORDER BY g.GPIMP_DATE_DEBUT DESC) END
        """;

    private sealed record Edition(int Id, int? Dossier, string Phase, string Document, string Destinataire, string Groupe, string Lot,
                                  string Imprimante, bool Impression, int? Exemplaires, bool Coffre, string NomCoffre, bool Courriel,
                                  string Adresse, string TypeCourriel, bool Tribunal);

    /// <summary>Une colonne changee : son nom dans la base, sa valeur, et ce que la trace en dit avant et apres.</summary>
    private sealed record Colonne(string Nom, object? Valeur, string Libelle, string Avant, string Apres);

    /// <summary>Une edition a creer pour un ajout : sa demande, le parametre d'edition d'un document choisi (null : la copie du modele,
    /// <paramref name="Valeurs"/> porte alors toute la ligne), son document et son destinataire tels que la trace les dit.</summary>
    private sealed record Creation(int? Demande, EditionsV2.ParametreEdition? Parametre, Dictionary<string, object?> Valeurs, string Document,
                                   string Destinataire);

    /// <summary>Joue <paramref name="demande"/> : les controles (en-tete), puis l'ecriture des changements, des ajouts et des retraits.
    /// <paramref name="annuaire"/> : les comptes du Tribunal digital (null : pas branche, sa case ne se coche pas).</summary>
    internal static async Task<IssueGeste> JouerAsync(GesteEnCours geste, ChangementsEditionsAttente demande, CancellationToken ct,
                                                       EditionTribunalDigital.Chercher? annuaire = null)
    {
        var changements = demande.Changements ?? [];
        var ajouts = demande.Ajouts ?? [];
        var suppressions = demande.Suppressions ?? [];
        if (changements.Length + ajouts.Length + suppressions.Length == 0) return IssueGeste.Refuser(AucunChangement);
        if (changements.GroupBy(c => c.Id).FirstOrDefault(g => g.Count() > 1) is { } deux)
            return IssueGeste.Refuser($"L'édition {deux.Key} est changée deux fois dans le même envoi : rien n'est enregistré.");
        if (suppressions.GroupBy(id => id).FirstOrDefault(g => g.Count() > 1) is { } deuxRetraits)
            return IssueGeste.Refuser($"L'édition {deuxRetraits.Key} est retirée deux fois dans le même envoi : rien n'est enregistré.");
        if (changements.FirstOrDefault(c => suppressions.Contains(c.Id)) is { } changeeRetiree)
            return IssueGeste.Refuser($"L'édition {changeeRetiree.Id} est changée et retirée dans le même envoi : rien n'est enregistré.");

        var numero = (demande.Numero ?? "").Trim();
        var siren = Siren(demande.Siren);
        int? dossier = null;
        if (numero.Length > 0)
            await using (var r = await geste.LireAsync(RequeteDossier, ct, new SqlParameter("@numero", numero), new SqlParameter("@siren", siren)))
                if (await r.ReadAsync(ct)) dossier = r.GetInt32(0);
        if (dossier is null) return IssueGeste.Refuser(MotifNonRattachee(numero, siren));

        var erreurs = new List<ChampEnErreur>();
        var ecritures = new List<(Edition Edition, List<Colonne> Colonnes, EditionTribunalDigital.Prevu? Tribunal)>();
        var colonnesEdition = await EditionsV2.ColonnesAsync(geste, "v2.DEMANDE_EDITION", ct);
        foreach (var c in changements)
        {
            var id = Texte(c.Id);
            void Faute(string colonne, string message) => erreurs.Add(new ChampEnErreur(colonne, message) { Id = id });

            if (await EditionAsync(geste, c.Id, ct) is not { } e) { Faute("", PasDansLaFile(c.Id)); continue; }
            if (e.Dossier != dossier) { Faute("", AutreAffaire(c.Id, numero)); continue; }
            if (PhasesEnCours.Contains(e.Phase)) { Faute("", EnCours(e.Document, e.Phase)); continue; }
            if (!PhasesModifiables.Contains(e.Phase)) { Faute("", PlusEnAttente(e.Document, e.Phase)); continue; }

            var colonnes = new List<Colonne>();
            static string OuiNon(bool b) => b ? "oui" : "non";
            static string Net(string? s) => (s ?? "").Trim();

            // IMPRESSION : la case, les exemplaires (toute phase en attente) ; l'imprimante et le lot, hors groupe seulement ([GRP]).
            var impression = c.Impression ?? e.Impression;
            if (impression != e.Impression)
            {
                colonnes.Add(new("DMNED_IMPRESSION", impression, "Impression", OuiNon(e.Impression), OuiNon(impression)));
                // RequeteSauve (DemandeEdition.cs:1129-1131) et [DIF] (OPE_LISTE_LOT.cs:61-63) : decochee, une P passe E.
                if (!impression && e.Phase == "P") colonnes.Add(new("DMNED_PHASE_TRAITEMENT", "E", "Phase", Libelles["P"], Libelles["E"]));
            }
            if (c.Exemplaires is { } n)
            {
                if (n <= 0) Faute(ColonnesEditionAttente.Impression, ExemplairesNuls);
                else if (n != e.Exemplaires)
                    colonnes.Add(new("DMNED_NOMBRE_EXEMPLAIRE", n, "Exemplaires", e.Exemplaires?.ToString(CultureInfo.InvariantCulture) ?? "",
                                     n.ToString(CultureInfo.InvariantCulture)));
            }
            var imprimante = c.Imprimante is null ? e.Imprimante : Net(c.Imprimante);
            var lot = c.Lot is null ? e.Lot : Net(c.Lot);
            var lotChange = !string.Equals(lot, e.Lot, StringComparison.OrdinalIgnoreCase);
            if ((imprimante != e.Imprimante || lotChange) && e.Groupe.Length > 0)
                Faute(ColonnesEditionAttente.Impression, ImprimanteFigee(e.Document, e.Groupe));
            else if (impression && (impression != e.Impression || imprimante != e.Imprimante || lotChange) && imprimante.Length == 0 && lot.Length == 0)
                Faute(ColonnesEditionAttente.Impression, SansImprimante);
            else
            {
                if (imprimante != e.Imprimante) colonnes.Add(new("DMNED_IMPRIMANTE", NullSiVide(imprimante), "Imprimante", e.Imprimante, imprimante));
                if (lotChange) colonnes.Add(new("DMNED_LOT", NullSiVide(lot), "Lot", e.Lot, lot));
                if (impression && e.Groupe.Length == 0 && lot.Length > 0 && (impression != e.Impression || lotChange))
                {
                    // La validation de RIG v2 range l'edition a imprimer dans le groupe en cours de son lot (en-tete, 7).
                    string? groupe;
                    await using (var r = await geste.LireAsync(RequeteGroupeDuLot, ct, new SqlParameter("@lot", lot)))
                        groupe = await r.ReadAsync(ct) && !r.IsDBNull(0) ? r.GetString(0) : null;
                    if (groupe is null) Faute(ColonnesEditionAttente.Impression, SansLotOuvert(e.Document, lot));
                    else if (groupe.Length > 0) colonnes.Add(new("DMNED_NUM_GROUPE", groupe, "Groupe d'impression", "", groupe));
                }
            }

            // MODE D'ENVOI (en-tete) : celui que la lecture rend n'est pas un changement ; un autre est refuse, rien n'est ecrit.
            if (c.ModeEnvoi is { } mode)
            {
                var masque = colonnesEdition.Contains("DMNED_MODE_ENVOI")
                             && int.TryParse(await TexteAsync(geste, "DMNED_MODE_ENVOI", e.Id, ct), NumberStyles.Integer, CultureInfo.InvariantCulture,
                                             out var lu) ? lu : (int?)null;
                if (mode != ModeEnvoi(masque)) Faute(ColonnesEditionAttente.Impression, ModeEnvoiEdition.Fige);
            }

            // COFFRE-FORT : la case et le nom du coffre.
            var coffre = c.CoffreFort ?? e.Coffre;
            if (coffre != e.Coffre) colonnes.Add(new("DMNED_ENVOI_AU_COFFRE", coffre, "Coffre-fort", OuiNon(e.Coffre), OuiNon(coffre)));
            if (c.NomCoffreFort is { } nom && Net(nom) != e.NomCoffre)
                colonnes.Add(new("DMNED_NOM_COFFRE_FORT", NullSiVide(Net(nom)), "Nom du coffre-fort", e.NomCoffre, Net(nom)));

            // COURRIEL : la case, les adresses et le modele ; les regles de :644-660 sur l'etat d'apres. L'adresse envoyee, ou celle de la
            // base quand le courriel s'allume, est nettoyee (AdresseCourriel, la regle de l'ecran) : celle que la regle juge est celle que la
            // base garde. Le modele choisi est un modele du greffe (en-tete, MODELE DU COURRIEL).
            var courriel = c.Courriel ?? e.Courriel;
            var adresse = c.AdresseCourriel is not null || (courriel && !e.Courriel) ? AdresseCourriel.Nettoyer(c.AdresseCourriel ?? e.Adresse) : e.Adresse;
            var modele = c.ModeleCourriel is null ? e.TypeCourriel : Net(c.ModeleCourriel);
            var modeleChange = !string.Equals(modele, e.TypeCourriel, StringComparison.Ordinal);
            if (courriel != e.Courriel) colonnes.Add(new("DMNED_ENVOI_PAR_MAIL", courriel, "Courriel", OuiNon(e.Courriel), OuiNon(courriel)));
            if (adresse != e.Adresse)
                colonnes.Add(new("DMNED_ADRESSE_MAIL_DESTINATAIRE", NullSiVide(adresse), "Adresse du courriel", e.Adresse, adresse));
            if (modeleChange && modele.Length > 0 && !await ModeleExisteAsync(geste, modele, ct))
                Faute(ColonnesEditionAttente.Courriel, ModeleCourrielInconnu(modele));
            else if (modeleChange)
            {
                colonnes.Add(new("DMNED_EMAIL_TYPE", NullSiVide(modele), "Modèle du courriel", e.TypeCourriel, modele));
                // Le sujet et le corps pris de l'ancien modele s'effacent : le batch d'envoi prend alors ceux du nouveau.
                foreach (var (colonne, libelle) in new[] { ("DMNED_EMAIL_SUJET", "Sujet du courriel"), ("DMNED_EMAIL_CORPS", "Corps du courriel") })
                    if (colonnesEdition.Contains(colonne) && await TexteAsync(geste, colonne, e.Id, ct) is { Length: > 0 } ancien)
                        colonnes.Add(new(colonne, null, libelle, ancien.Length > 80 ? ancien[..80] + "…" : ancien, ""));
            }
            if (courriel && (courriel != e.Courriel || adresse != e.Adresse || modeleChange))
            {
                if (AdresseCourriel.PremiereFausse(adresse) is { } faux)
                    Faute(ColonnesEditionAttente.Courriel, CourrielIncorrect(faux));
                if (adresse.Length == 0) Faute(ColonnesEditionAttente.Courriel, CourrielVide(adresse));
                else if (modele.Length == 0) Faute(ColonnesEditionAttente.Courriel, SansModeleCourriel(modele));
            }

            // TRIBUNAL DIGITAL (en-tete) : l'annuaire n'est interroge qu'une fois les autres controles de la ligne passes.
            EditionTribunalDigital.Prevu? tribunal = null;
            if ((c.TribunalDigital is { } td && td != e.Tribunal || c.NatureTribunal is not null) && erreurs.All(x => x.Id != id))
            {
                (tribunal, var refus) = await EditionTribunalDigital.ControlerAsync(geste, e.Id, e.Document, e.Tribunal, c.TribunalDigital, c.NatureTribunal, annuaire, ct);
                if (refus is not null) Faute(ColonnesEditionAttente.TribunalDigital, refus);
            }

            ecritures.Add((e, colonnes, tribunal));
        }

        // RETRAITS ([RET]) : l'edition verrouillee, de l'affaire et en attente ; le verdict de la lecture vient apres (une seule relecture).
        var retraits = new List<Edition>();
        foreach (var idRetrait in suppressions)
        {
            if (await EditionAsync(geste, idRetrait, ct) is not { } e) { erreurs.Add(IssueGeste.Ligne(Texte(idRetrait), PasDansLaFile(idRetrait))); continue; }
            if (e.Dossier != dossier) { erreurs.Add(IssueGeste.Ligne(Texte(idRetrait), AutreAffaire(idRetrait, numero))); continue; }
            if (!PhasesModifiables.Contains(e.Phase) && !PhasesEnCours.Contains(e.Phase))
            {
                erreurs.Add(IssueGeste.Ligne(Texte(idRetrait), PlusEnAttenteRetrait(e.Document, e.Phase)));
                continue;
            }
            retraits.Add(e);
        }

        // CE QUE LE PANNEAU A LU, relu dans la transaction : les editions retirables, les destinataires et les documents proposables.
        var lues = ajouts.Length + retraits.Count > 0 ? await LireAsync(geste, numero, demande.Siren, ct, int.MaxValue) : null;
        var avecCourriel =(await EditionsV2.ColonnesAsync(geste, "v2.DEMANDE_EDITION_EMAIL", ct)).Contains("DMEEE_ID_DMNED");
        foreach (var e in retraits)
        {
            var lue = lues!.Lignes.FirstOrDefault(l => l.Id == e.Id);
            if (lue is null) erreurs.Add(IssueGeste.Ligne(Texte(e.Id), PasDansLaFile(e.Id)));
            else if (!lue.Supprimable) erreurs.Add(IssueGeste.Ligne(Texte(e.Id), lue.MotifNonSupprimable ?? PasDansLaFile(e.Id)));
            else if (avecCourriel && await NombreAsync(geste, "SELECT COUNT(*) FROM v2.DEMANDE_EDITION_EMAIL WHERE DMEEE_ID_DMNED = @id", e.Id, ct) > 0)
                erreurs.Add(IssueGeste.Ligne(Texte(e.Id), CourrielPrepare(e.Document)));
        }

        // AJOUTS ([AJ]) : le destinataire, le modele et le document de la lecture ; le doublon ; puis _VerifierLot2 sur la nouvelle edition.
        var creations = new List<Creation>();
        var presents = new Dictionary<int, HashSet<string>>();
        var retirees = retraits.Select(e => e.Id).ToHashSet();
        for (var rang = 0; rang < ajouts.Length; rang++)
        {
            var a = ajouts[rang];
            var cle = AjoutEditionAttente.IdErreur(rang);
            void Faute(string colonne, string message) => erreurs.Add(new ChampEnErreur(colonne, message) { Id = cle });

            if (lues!.DestinatairesProposables?.FirstOrDefault(d => d.Id == a.Destinataire) is not { } dest)
            {
                Faute("", DestinataireInconnu(a.Destinataire, numero));
                continue;
            }
            if (lues.Lignes.All(l => l.Id != a.Modele) || await LigneAsync(geste, a.Modele, ct) is not { } modele)
            {
                Faute("", ModeleInconnu(a.Modele, numero));
                continue;
            }
            string T(string colonne) => modele.GetValueOrDefault(colonne) is { } v ? Convert.ToString(v, CultureInfo.InvariantCulture)!.Trim() : "";
            var source = T("DMNED_CODE_ENTITE_SOURCE");
            int? idDemande = modele.GetValueOrDefault("DMNED_ID_DMND") is { } dm ? Convert.ToInt32(dm, CultureInfo.InvariantCulture) : null;
            var compte = geste.Agent.CompteWindows.ToUpperInvariant();
            string SansUser(string s) => s.Replace("USER", compte, StringComparison.Ordinal);

            Dictionary<string, object?> valeurs;
            EditionsV2.ParametreEdition? parametre = null;
            var codeDocument = a.Document?.Trim();
            if (codeDocument is null)
            {
                // La copie du modele (CreateNouvelleDemandeEdition :431-470, IEditionNouvelleEdition :4134-4140).
                valeurs = new Dictionary<string, object?>(modele, StringComparer.OrdinalIgnoreCase);
                valeurs.Remove("DMNED_ID_DMNED");
                valeurs["DMNED_DATE_CREATION"] = geste.Maintenant;
                valeurs["DMNED_PHASE_TRAITEMENT"] = "C";
                foreach (var vide in new[] { "DMNED_NUM_GROUPE", "DMNED_NUM_ORDRE_GROUPE", "DMNED_ID_DMNED_REEDITEE", "DMNED_DATE_PRE_GENERATION",
                                             "DMNED_DATE_PRE_EMISSION", "DMNED_ID_EMAIL_ENVOYE", "DMNED_NUM_LRAR", "DMNED_ID_INFDS", "DMNED_ID_DETD_X",
                                             "DMNED_MODE_ENVOI" })
                    valeurs[vide] = null;
                if (T("DMNED_TYPE_GENERATION") != "EMISSION_SIMPLE") valeurs["DMNED_NUM_DOCUMENT_EDITION"] = null;
                valeurs["DMNED_LOT"] = NullSiVide(SansUser(T("DMNED_LOT")));
            }
            else
            {
                // Le parametre d'edition du document choisi, de la source du modele (OPE_ChoixEdition, [DOC] de LecteurEditionsAttente).
                if (lues.DocumentsProposables?.FirstOrDefault(d => d.Code.Equals(codeDocument, StringComparison.OrdinalIgnoreCase)
                                                                   && d.Source.Equals(source, StringComparison.OrdinalIgnoreCase)) is not { } document
                    || await EditionsV2.RepriseParametreAsync(geste, document.Code, ct) is not { } reprise
                    || await EditionsV2.ParametreAsync(geste, document.Code, ct) is not { } lu)
                {
                    Faute("", DocumentInconnu(codeDocument, source));
                    continue;
                }
                parametre = lu with { Libelle = reprise.Libelle };
                valeurs = reprise.Valeurs;
                // Ce que la ligne choisie donne a la nouvelle edition (IEditionNouvelleEdition :4142-4151).
                foreach (var colonne in new[] { "DMNED_RECTO_VERSO", "DMNED_AFF_AVANT_IMPRESSION", "DMNED_IMPRESSION", "DMNED_AGRAFAGE",
                                                "DMNED_NOMBRE_EXEMPLAIRE", "DMNED_CODE_ENTITE_SOURCE", "DMNED_VALEUR_ID_SOURCE", "DMNED_LIBELLE_SOURCE",
                                                "DMNED_LES_NUMEROS" })
                    if (modele.ContainsKey(colonne)) valeurs[colonne] = modele[colonne];
                valeurs["DMNED_ENVOI_AU_COFFRE"] = false;
                valeurs["DMNED_MODE_ENVOI"] = null;
            }
            valeurs["DMNED_IMPRIMANTE"] = NullSiVide(SansUser(T("DMNED_IMPRIMANTE")));
            PoserDestinataire(valeurs, dest, geste.Agent.CompteWindows.Length > 32 ? geste.Agent.CompteWindows[..32] : geste.Agent.CompteWindows);

            // _VerifierLot2 (OPE_TAB_LOT3.cs:617-622, :680-699) : exemplaires et papier ramenes, puis l'impression sans sortie refusee.
            var aImprimer = valeurs.GetValueOrDefault("DMNED_IMPRESSION") is true;
            if (valeurs.GetValueOrDefault("DMNED_NOMBRE_EXEMPLAIRE") is not { } nb || Convert.ToInt32(nb, CultureInfo.InvariantCulture) <= 0)
                valeurs["DMNED_NOMBRE_EXEMPLAIRE"] = (short)1;
            if (!aImprimer) valeurs["DMNED_TYPE_PAPIER"] = "NORMAL";
            static string Lu(object? v) => v is null ? "" : Convert.ToString(v, CultureInfo.InvariantCulture)!.Trim();
            if (aImprimer && Lu(valeurs.GetValueOrDefault("DMNED_IMPRIMANTE")).Length == 0 && Lu(valeurs.GetValueOrDefault("DMNED_LOT")).Length == 0)
                Faute(ColonnesEditionAttente.Impression, SansImprimante);

            // Le doublon (_IsEditionDejaAjoutee) : meme demande, meme document, meme source, meme destinataire.
            var libelle = parametre is null ? T("DMNED_LIBELLE_DOCUMENT") : parametre.Libelle;
            var doublon = string.Join('\u001f', libelle, Lu(valeurs.GetValueOrDefault("DMNED_CODE_ENTITE_SOURCE")),
                                      Lu(valeurs.GetValueOrDefault("DMNED_VALEUR_ID_SOURCE")),
                                      CleDestinataire(dest.Id == IdDocumentInterne ? "" : dest.Designation, dest.BlocAdresse, dest.CodeEntite, dest.ValeurId));
            var demandeCle = idDemande ?? 0;
            if (!presents.TryGetValue(demandeCle, out var deja))
                presents[demandeCle] = deja = await PresentesAsync(geste, idDemande, colonnesEdition, retirees, ct);
            if (!deja.Add(doublon)) Faute("", DejaPresente);

            var designation = dest.Id == IdDocumentInterne ? DocumentInterne : dest.Designation;
            creations.Add(new Creation(idDemande, parametre, valeurs, libelle.Length > 0 ? libelle : $"Édition {a.Modele}", designation));
        }

        if (erreurs.Count > 0) return IssueGeste.Refuser(erreurs.ToArray());
        var changees = ecritures.Where(x => x.Colonnes.Count > 0 || x.Tribunal is not null).ToList();
        if (changees.Count + creations.Count + retraits.Count == 0) return IssueGeste.Refuser(AucunChangement);

        var traces = new List<TraceGeste>();
        var ids = new List<string>();
        foreach (var (e, colonnes, tribunal) in changees)
        {
            var parametres = colonnes.Select((col, i) => new SqlParameter("@v" + i.ToString(CultureInfo.InvariantCulture), col.Valeur ?? DBNull.Value))
                                     .Append(new SqlParameter("@id", e.Id)).ToArray();
            var ensemble = string.Join(", ", colonnes.Select((col, i) => $"{col.Nom} = @v{i.ToString(CultureInfo.InvariantCulture)}"));
            if (colonnes.Count > 0) await geste.EcrireAsync($"UPDATE v2.DEMANDE_EDITION SET {ensemble} WHERE DMNED_ID_DMNED = @id", ct, parametres);
            if (tribunal is not null)
            {
                await EditionTribunalDigital.EcrireAsync(geste, e.Id, tribunal, colonnesEdition, ct);
                if (tribunal.Coche != e.Tribunal)
                    colonnes.Add(new("", null, "Tribunal digital", e.Tribunal ? "oui" : "non", tribunal.Coche ? $"oui ({tribunal.Compte?.Siren ?? tribunal.Compte?.Idenum})" : "non"));
                if (tribunal.Nature is { } nature) colonnes.Add(new("", null, "Nature au Tribunal digital", "", nature));
            }
            traces.Add(new TraceGeste("demande", $"l'édition « {e.Document} » pour {e.Destinataire}", Texte(e.Id), "a modifie",
                colonnes.ToDictionary(col => col.Libelle, col => col.Avant), colonnes.ToDictionary(col => col.Libelle, col => col.Apres)));
            ids.Add(Texte(e.Id));
        }
        foreach (var c in creations)
        {
            // Une colonne que la base du greffe n'a pas n'est pas ecrite (base de banc partielle), comme EditionsV2.DemandeEditionAsync.
            var id = c.Parametre is { } p
                ? await EditionsV2.DemandeEditionAsync(geste, c.Demande, p, p.Libelle, c.Valeurs.GetValueOrDefault("DMNED_CODE_ENTITE_SOURCE") as string,
                      c.Valeurs.GetValueOrDefault("DMNED_VALEUR_ID_SOURCE") as string, c.Valeurs.GetValueOrDefault("DMNED_LOT") as string,
                      c.Valeurs.GetValueOrDefault("DMNED_IMPRIMANTE") as string, ct, c.Valeurs)
                : await geste.InsererAsync("v2.DEMANDE_EDITION", "DMNED_ID_DMNED",
                      c.Valeurs.Where(v => colonnesEdition.Contains(v.Key)).ToDictionary(v => v.Key, v => v.Value), ct);
            traces.Add(new TraceGeste("demande", $"l'édition « {c.Document} » pour {c.Destinataire}", Texte(id), "a cree", null,
                new Dictionary<string, string> { ["Destinataire"] = c.Destinataire, ["Document"] = c.Document }));
            ids.Add(Texte(id));
        }
        foreach (var e in retraits)
        {
            await SupprimerAsync(geste, e.Id, colonnesEdition, ct);
            traces.Add(new TraceGeste("demande", $"l'édition « {e.Document} » pour {e.Destinataire}", Texte(e.Id), "a supprime",
                new Dictionary<string, string> { ["Destinataire"] = e.Destinataire, ["Document"] = e.Document, ["Phase"] = Libelles.GetValueOrDefault(e.Phase, e.Phase) },
                null));
            ids.Add(Texte(e.Id));
        }
        return IssueGeste.Ecrit(Message(changees.Select(x => x.Edition.Document).ToList(), creations.Count, retraits.Count), [.. ids], [.. traces]);
    }

    /// <summary>Le message du geste : celui du lot 2 quand l'envoi ne porte que des changements, sinon ce qui a ete modifie, ajoute, retire.</summary>
    private static string Message(IReadOnlyList<string> modifiees, int ajoutees, int retirees)
    {
        if (ajoutees + retirees == 0)
            return modifiees.Count == 1 ? $"Édition « {modifiees[0]} » enregistrée." : $"{modifiees.Count} éditions enregistrées.";
        static string Nombre(int n, string quoi) => n == 1 ? $"1 édition {quoi}" : $"{n} éditions {quoi}s";
        var parties = new[] { (modifiees.Count, "modifiée"), (ajoutees, "ajoutée"), (retirees, "retirée") }
            .Where(x => x.Item1 > 0).Select(x => Nombre(x.Item1, x.Item2));
        return string.Join(", ", parties) + ".";
    }

    /// <summary>IEditionSetDestinataire (DemandeEdition.cs:4226-4350) puis SauveIEdition d'une edition nouvelle (:3902-3950), sur les valeurs
    /// <paramref name="v"/> de la nouvelle edition (en-tete, [AJ]).</summary>
    private static void PoserDestinataire(Dictionary<string, object?> v, DestinataireProposable d, string compte)
    {
        foreach (var courriel in new[] { "DMNED_EMAIL_SUJET", "DMNED_EMAIL_CORPS", "DMNED_EMAIL_TYPE" }) v[courriel] = null;
        v["DMNED_ENVOI_PAR_MAIL"] = false;
        v["DMNED_TRIBUNAL_DIGITAL_NATURE_DOC"] = null;
        if (d.Id == IdDocumentInterne)
        {
            v["DMNED_DESIGNATION_DESTINATAIRE"] = DocumentInterne;
            foreach (var vide in new[] { "DMNED_ADRESSE_MAIL_DESTINATAIRE", "DMNED_BLOC_ADRESSE_DESTINATAIRE", "DMNED_CODE_ENTITE_DESTINATAIRE",
                                         "DMNED_VALEUR_ID_DESTINATAIRE", "DMNED_NOM_COFFRE_FORT" })
                v[vide] = null;
            v["DMNED_ENVOI_AU_COFFRE"] = false;
        }
        else
        {
            v["DMNED_DESIGNATION_DESTINATAIRE"] = d.Designation;
            v["DMNED_ADRESSE_MAIL_DESTINATAIRE"] = NullSiVide(d.Courriel);
            v["DMNED_BLOC_ADRESSE_DESTINATAIRE"] = NullSiVide(d.BlocAdresse);
            v["DMNED_CODE_ENTITE_DESTINATAIRE"] = NullSiVide(d.CodeEntite);
            v["DMNED_VALEUR_ID_DESTINATAIRE"] = NullSiVide(d.ValeurId);
            v["DMNED_NOM_COFFRE_FORT"] = NullSiVide(d.NomCoffre);
            v["DMNED_AGRAFAGE"] = false;                                                          // &= memeDestinataire (:4309)
        }
        if (d.NomCoffre.Trim().Length == 0) { v["DMNED_ENVOI_AU_COFFRE"] = false; v["DMNED_CODE_CFECP"] = null; }   // :4339-4344
        // SauveIEdition : ni coffre coche, ni nom ni nature ; le courriel a la validation ; l'agent.
        if (v.GetValueOrDefault("DMNED_ENVOI_AU_COFFRE") is not true)
        {
            v["DMNED_ENVOI_AU_COFFRE"] = false;
            v["DMNED_NOM_COFFRE_FORT"] = null;
            v["DMNED_CODE_CFECP"] = null;
        }
        v["DMNED_MAIL_ENVOYE_VALIDATION"] = false;
        v["DMNED_INTERLOCUTEUR"] = compte;
        v["DMNED_UTILISATEUR"] = compte;
    }

    /// <summary>Un destinataire tel que le doublon le compare : designation, bloc d'adresse, code et valeur d'entite ; le document interne
    /// (designation vide ou « Document interne », IsDocumentInterne) n'en fait qu'un.</summary>
    private static string CleDestinataire(string designation, string bloc, string code, string valeur)
        => designation.Trim() is "" or DocumentInterne ? IdDocumentInterne : string.Join('\u001f', designation.Trim(), bloc.Trim(), code.Trim(), valeur.Trim());

    /// <summary>Les editions de la demande <paramref name="idDemande"/> (hors reeditees et hors <paramref name="retirees"/>), chacune en clef du
    /// doublon : document, source, destinataire. Une colonne que la base n'a pas se lit vide.</summary>
    private static async Task<HashSet<string>> PresentesAsync(GesteEnCours geste, int? idDemande, HashSet<string> colonnes, HashSet<int> retirees,
                                                              CancellationToken ct)
    {
        var presentes = new HashSet<string>(StringComparer.Ordinal);
        if (idDemande is null) return presentes;
        string C(string colonne) => colonnes.Contains(colonne) ? colonne : $"NULL AS {colonne}";
        await using var r = await geste.LireAsync($"""
            SELECT DMNED_ID_DMNED, DMNED_LIBELLE_DOCUMENT, {C("DMNED_CODE_ENTITE_SOURCE")}, {C("DMNED_VALEUR_ID_SOURCE")}, DMNED_DESIGNATION_DESTINATAIRE,
                   {C("DMNED_BLOC_ADRESSE_DESTINATAIRE")}, {C("DMNED_CODE_ENTITE_DESTINATAIRE")}, {C("DMNED_VALEUR_ID_DESTINATAIRE")}
            FROM v2.DEMANDE_EDITION WHERE DMNED_ID_DMND = @demande {(colonnes.Contains("DMNED_ID_DMNED_REEDITEE") ? "AND DMNED_ID_DMNED_REEDITEE IS NULL" : "")}
            """, ct, new SqlParameter("@demande", idDemande));
        while (await r.ReadAsync(ct))
        {
            if (retirees.Contains(Convert.ToInt32(r["DMNED_ID_DMNED"], CultureInfo.InvariantCulture))) continue;
            string T(string colonne) => FormeLigne.Texte(r, colonne);
            presentes.Add(string.Join('\u001f', T("DMNED_LIBELLE_DOCUMENT"), T("DMNED_CODE_ENTITE_SOURCE"), T("DMNED_VALEUR_ID_SOURCE"),
                CleDestinataire(T("DMNED_DESIGNATION_DESTINATAIRE"), T("DMNED_BLOC_ADRESSE_DESTINATAIRE"), T("DMNED_CODE_ENTITE_DESTINATAIRE"),
                                T("DMNED_VALEUR_ID_DESTINATAIRE"))));
        }
        return presentes;
    }

    /// <summary>
    /// DemandeEdition.SupprimerEdition (DemandeEdition.cs:4501-4531), dans son ordre (en-tete, [RET]) : la copie dans
    /// v2.DEMANDE_EDITION_SUPPRIMEE, les reeditees detachees, l'historique, les impressions supplementaires, les evenements, puis
    /// l'edition. Chaque table est cherchee avant d'y ecrire. Joue aussi par le suivi des documents produits (SED-003, Serveur/Socle/Editions/Suivi).
    /// </summary>
    internal static async Task SupprimerAsync(GesteEnCours geste, int id, HashSet<string> colonnesEdition, CancellationToken ct)
    {
        var parametre = () => new SqlParameter("@id", id);
        var supprimee = await EditionsV2.ColonnesAsync(geste, "v2.DEMANDE_EDITION_SUPPRIMEE", ct);
        if (supprimee.Contains("DMNES_ID_DMNES") && await LigneAsync(geste, id, ct) is { } ligne)
        {
            var copie = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
            foreach (var (colonne, valeur) in ligne)
                if (colonne.StartsWith("DMNED_", StringComparison.OrdinalIgnoreCase) && supprimee.Contains("DMNES_" + colonne[6..]))
                    copie["DMNES_" + colonne[6..]] = valeur;
            copie["DMNES_ID_DMNED"] = id;
            copie.Remove("DMNES_ID_DMNES");
            if (supprimee.Contains("DMNES_DATE_SUPPRESSION")) copie["DMNES_DATE_SUPPRESSION"] = geste.Maintenant;
            if (supprimee.Contains("DMNES_AUTEUR_SUPPRESSION")) copie["DMNES_AUTEUR_SUPPRESSION"] = geste.Agent.CompteWindows;
            if (supprimee.Contains("DMNES_ETAT_EMISSION") && copie.GetValueOrDefault("DMNES_ETAT_EMISSION") is null) copie["DMNES_ETAT_EMISSION"] = "E";
            await geste.InsererAsync("v2.DEMANDE_EDITION_SUPPRIMEE", "DMNES_ID_DMNES", copie, ct);
        }
        if (colonnesEdition.Contains("DMNED_ID_DMNED_REEDITEE"))
            await geste.EcrireAsync("UPDATE v2.DEMANDE_EDITION SET DMNED_ID_DMNED_REEDITEE = NULL WHERE DMNED_ID_DMNED_REEDITEE = @id", ct, parametre());
        foreach (var (table, colonne) in new[] { ("DEMANDE_EDITION_HISTO", "DMNEH_ID_DMNED"), ("DEMANDE_EDITION_EMAIL_HISTO", "DMEEH_ID_DMNED"),
                                                 ("DEMANDE_EDITION_IMPRESSION_SUPPLEMENTAIRE", "DMNEI_ID_DMNED") })
            if ((await EditionsV2.ColonnesAsync(geste, "v2." + table, ct)).Contains(colonne))
                await geste.EcrireAsync($"DELETE FROM v2.{table} WHERE {colonne} = @id", ct, parametre());
        if ((await EditionsV2.ColonnesAsync(geste, "v2.JOURNAL_EVENEMENT", ct)) is var journal
            && new[] { "JREVT_NOM_TABLE", "JREVT_CHAMP_CLE", "JREVT_VALEUR_CLE" }.All(journal.Contains))
            await geste.EcrireAsync("""
                DELETE FROM v2.JOURNAL_EVENEMENT WHERE JREVT_NOM_TABLE = 'DEMANDE_EDITION' AND JREVT_CHAMP_CLE = 'DMNED_ID_DMNED' AND JREVT_VALEUR_CLE = @valeur
                """, ct, new SqlParameter("@valeur", Texte(id)));
        await geste.EcrireAsync("DELETE FROM v2.DEMANDE_EDITION WHERE DMNED_ID_DMNED = @id", ct, parametre());
    }

    /// <summary>L'edition <paramref name="id"/>, verrouillee ; null si la file ne la porte pas. Imprimante et lot : ceux que la lecture
    /// montre (ceux du groupe quand elle y est, LecteurEditionsAttente.Ligne), pour qu'une valeur renvoyee telle quelle ne soit pas un changement.</summary>
    private static async Task<Edition?> EditionAsync(GesteEnCours geste, int id, CancellationToken ct)
    {
        await using var r = await geste.LireAsync(RequeteEdition, ct, new SqlParameter("@id", id));
        if (!await r.ReadAsync(ct)) return null;
        string T(string colonne) => FormeLigne.Texte(r, colonne);
        bool Coche(string colonne) => r[colonne] is bool b && b;
        var groupe = T("DMNED_NUM_GROUPE");
        var document = T("DMNED_LIBELLE_DOCUMENT");
        return new Edition(id, r["DMND_ID_DSRCS"] is DBNull ? null : Convert.ToInt32(r["DMND_ID_DSRCS"], CultureInfo.InvariantCulture),
            T("DMNED_PHASE_TRAITEMENT"), document.Length > 0 ? document : $"Édition {id}", T("DMNED_DESIGNATION_DESTINATAIRE"), groupe,
            T("DMNED_LOT") is { Length: > 0 } lot ? lot : T("GPIMP_NOM_LOT"),
            groupe.Length > 0 && T("GPIMP_NOM_IMPRIMANTE") is { Length: > 0 } duGroupe ? duGroupe : T("DMNED_IMPRIMANTE"),
            Coche("DMNED_IMPRESSION"),
            r["DMNED_NOMBRE_EXEMPLAIRE"] is DBNull ? null : Convert.ToInt32(r["DMNED_NOMBRE_EXEMPLAIRE"], CultureInfo.InvariantCulture),
            Coche("DMNED_ENVOI_AU_COFFRE"), T("DMNED_NOM_COFFRE_FORT"), Coche("DMNED_ENVOI_PAR_MAIL"), T("DMNED_ADRESSE_MAIL_DESTINATAIRE"),
            T("DMNED_EMAIL_TYPE"), Coche("TRIBUNAL"));
    }

    /// <summary>Toute la ligne v2.DEMANDE_EDITION <paramref name="id"/>, colonne par colonne (NULL : null) ; null si elle n'existe pas.</summary>
    internal static async Task<Dictionary<string, object?>?> LigneAsync(GesteEnCours geste, int id, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT * FROM v2.DEMANDE_EDITION WHERE DMNED_ID_DMNED = @id", ct, new SqlParameter("@id", id));
        if (!await r.ReadAsync(ct)) return null;
        var ligne = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < r.FieldCount; i++) ligne[r.GetName(i)] = r.IsDBNull(i) ? null : r.GetValue(i);
        return ligne;
    }

    private static async Task<int> NombreAsync(GesteEnCours geste, string sql, int id, CancellationToken ct)
    {
        await using var r = await geste.LireAsync(sql, ct, new SqlParameter("@id", id));
        return await r.ReadAsync(ct) ? Convert.ToInt32(r.GetValue(0), CultureInfo.InvariantCulture) : 0;
    }

    /// <summary>Le modele <paramref name="type"/> est un des modeles de courriel du greffe (v2.EMAIL_MODEL, la liste dont RIG v2 tire le
    /// modele choisi, TreeviewDestinataire.ModeleEmail) ; une base sans la table n'en a aucun (cherchee avant : un SELECT sur une table
    /// absente echoue, et la lecture V2 n'admet qu'un SELECT seul). Aussi le canal courriel de la barre « Écrire » (CourriersDuDossier, lot 24).</summary>
    internal static async Task<bool> ModeleExisteAsync(GesteEnCours geste, string type, CancellationToken ct)
    {
        if (!(await EditionsV2.ColonnesAsync(geste, "v2.EMAIL_MODEL", ct)).Contains("EMAILMOD_TYPE")) return false;
        await using var r = await geste.LireAsync("SELECT COUNT(*) FROM v2.EMAIL_MODEL WHERE EMAILMOD_TYPE = @type", ct, new SqlParameter("@type", type));
        return await r.ReadAsync(ct) && Convert.ToInt32(r.GetValue(0), CultureInfo.InvariantCulture) > 0;
    }

    /// <summary>Le texte de la colonne <paramref name="colonne"/> (un nom de colonne de v2.DEMANDE_EDITION, jamais une saisie) de
    /// l'edition <paramref name="id"/> ; vide si NULL.</summary>
    private static async Task<string> TexteAsync(GesteEnCours geste, string colonne, int id, CancellationToken ct)
    {
        await using var r = await geste.LireAsync($"SELECT {colonne} FROM v2.DEMANDE_EDITION WHERE DMNED_ID_DMNED = @id", ct, new SqlParameter("@id", id));
        return await r.ReadAsync(ct) && !r.IsDBNull(0) ? Convert.ToString(r.GetValue(0), CultureInfo.InvariantCulture) ?? "" : "";
    }

    private static string Texte(int id) => id.ToString(CultureInfo.InvariantCulture);

    private static string? NullSiVide(string s) => s.Length == 0 ? null : s;
}
