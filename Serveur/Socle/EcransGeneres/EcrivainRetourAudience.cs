using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// Les gestes du « Retour d'audience » (PROC_RETAUD) sur les affaires cochees au role : LecteurRetourAudience.cs. Mode d'emploi :
/// EcrivainEcran.cs. Plan « RIG v3 100 % fonctionnel », lot 7, 26/11/2026.
///
/// « Marquer les décisions comme rendues » -- le menu de la grille, MarquerDecisionsRenduesContextMenu_Click
/// (OPE_LIST_APPEL_AFFAIRE.cs:2217-2279) :
///   - seulement si TOUTES les affaires cochees sont non traitees et prononcees (:2222 ; le menu est grise sinon, :1948) ;
///   - les codes plumitif « J » (jugement rendu) et « O » (ordonnance rendue) doivent exister (:2224-2226) ;
///   - par affaire : J s'il est compatible avec le type de l'instance, sinon O, sinon rien (CODE_PLUMITIF.EstCompatibleInstance,
///     CODE_PLUMITIF.cs:76-97, type traduit Instance.TypeInstanceTraduite, Instance.cs:967-983) ; APPAF_CODE_PLUMITIF = ce code,
///     APPAF_ETAT_RETOUR = « P » si le code est PRONONCE, « M » sinon (:2240-2248) ;
///   - si le code porte un evenement (R_CODEPLUMIT_CODE_EVE_PRO), un evenement de procedure SURVENU sur l'instance, date de
///     l'audience (:2253-2270 ; EvenementProcedure.CreateEvenementProcedure, EvenementProcedure.cs:1721-1757 : type du code, numero
///     source GUID, piece numerisee si le code la demande pour une instance) ; son rang = le nombre d'evenements de l'instance
///     (Instance.AddEvenementProcedure, Instance.cs:594-596).
///
/// « Renvoyer » -- le resultat d'un renvoi saisi en masse sur les affaires cochees (PROC_MJUDS, le meme resultat pour toutes ;
/// OPE_RESULTAT.cs:448-700) : « Résultat » = un code plumitif de RENVOI (R_CODEPLUMIT_RENVOI = 1, :478), utilisable en saisie et
/// compatible avec chaque instance (PROC_MJUDS.cs:600-625) ; APPAF_ETAT_RETOUR comme ci-dessus (:609-616) ; puis le PROCHAIN APPEL
/// (:655-700) : si le code dit « avec audience » (R_CODEPLUMIT_AVEC_AUDIENCE = 1) ou « avec cabinet » (0), l'audience de la
/// « Prochaine audience » (date), de la chambre du code (« = » : celle de l'audience en cours), recoit un appel d'affaire neuf :
/// type de classement du code, etat de retour « A », numero d'ordre = nombre d'appels de l'instance + 1, composition de
/// l'audience si elle n'en a qu'une (AppelAffaire.CreateAppelAffaire, AppelAffaire.cs:675-702). Puis la DECISION JUDICIAIRE
/// (ApplyModifications multi, PROC_MJUDS.cs:1186-1193) : RIG v2 n'ouvre l'etape decision que pour un code prononce, delibere ou
/// delibere repousse (displayDJ, OPE_RESULTAT.cs:472-473) -- un renvoi simple la masque et la vide (:488-497) et aucune decision ne
/// s'ecrit (GetDecisionJudiciaireSaisie, PROC_MJUDS.cs:1322-1330 : etape visible ET type saisi). Pour un code qui l'ouvre, un
/// « Type de décision » de la liste de saisie (la meme operation que la mise au point des chambres, OPE_DECISION_JUDICIAIRE_MJUDS)
/// cree, sur chaque instance dont l'appel n'a pas deja une decision deliberee (:1189), une DECISION_JUDICIAIRE neuve avec sa
/// « Date prévue » : AffectDecisionJudiciaireDirect (PROC_MJUDS.cs:1587-1593), ecrite par EcrivainMiseAuPointChambres.CreerDecisionAsync,
/// avec la MESURE du type lie au type de decision quand il en porte un (AffectDecisionJudiciaire et GetMesureSaisie,
/// PROC_MJUDS.cs:1499-1509, :1365-1373 ; R_TYPEDECISI_TYPE_MESURE_LIE, OPE_DECISION_JUDICIAIRE_MJUDS.cs:487-494), et son EDITION
/// (GenererLesDemandesEdition, PROC_MJUDS.cs:1260-1271 ; DecisionJudiciaire.CreateDemandeEdition, DecisionJudiciaire.cs:1656-1678) :
/// le reglage d'edition du type, ecrit par EcrivainMiseAuPointChambres.EditionDecisionAsync (son en-tete : L'EDITION DE LA DECISION,
/// meme liste de destinataires), sans code-barre (aucune case a l'ecran ; cachee en lot, OPE_DECISION_JUDICIAIRE_MJUDS.cs:629) ; un type sans reglage, ou
/// dont le reglage manque, n'en a pas. Elle se rattache a la demande MJUDS de l'instance et passe avant les editions des evenements
/// (:1272-1281). La decision n'a pas de juge (non saisi a l'ecran) : la regle de signature dematerialisee qui coupe l'impression
/// (JUG_SIGNATURE_DEMAT_TYPE_INSTANCES, :1265-1267) ne s'applique pas.
/// Mesure du 26/11/2026 (SQL-DEV\DEV, RIG_DEV) : aucun des 250 codes de renvoi n'y est prononce ni delibere, l'etape n'y est jamais ouverte.
/// L'EVENEMENT DU CODE au renvoi : PROC_MJUDS cree l'evenement survenu du code a la date de l'audience (OPE_RESULTAT.cs:857-908) et,
/// par lui, son evenement FUTUR lie (OPE_EVENEMENT.cs:1587-1608), puis les copie sur chaque instance (AffectEvenementProcedure,
/// PROC_MJUDS.cs:1210, :1557-1576) : les deux sont ecrits par EvenementsProcedureV2.SurvenuAsync (calcul des dates en tete de
/// EvenementsProcedureV2.cs). Mesure du 26/11/2026 (RIG_DEV) : 246 des 250 codes de renvoi portent un evenement, aucun de ces evenements n'a de code
/// futur -- sur la copie de dev, un renvoi n'ecrit donc que le survenu ; le futur se prouve au banc (PROC_RETAUD.gestes).
/// LA DEMANDE (« Renvoyer » seulement) : PROC_MJUDS cree une demande MJUDS par instance a son ouverture et la valide a la sauvegarde
/// (LockInstances, PROC_MJUDS.cs:986-1004, :760) ; les editions s'y rattachent. Elle s'ecrit comme toute demande validee d'une instance
/// (SauvegardeInstanceV2.DemandeInstanceAsync : 2J puis 2P, sinon 2R, :995-1002 ; « role repertoire », :993 ; date de validation, arrivee
/// et ligne du rapport general -- RIG_DEV, 1 647 demandes MJUDS validees en 2026, toutes avec arrivee et ligne du rapport, lot 16 du
/// plan-0b5d53ce). « Marquer » n'en cree pas.
/// LA FACTURE D'UNE AFFAIRE SEULE (plan-0b5d53ce, lot 16 ; relu sur RIG v2 au lot 55, 12/12/2026) : PROC_MJUDS ne facture PAS par
/// defaut -- MetierFacture = faux (PROC_MJUDS.cs:324), et le bouton « Facturation » n'est visible que pour une affaire seule (:325 :
/// HasSingleInstance ? Toujours : Jamais). Le moteur n'ouvre le tableau de facturation, ni ne genere les articles, que si ce bouton est
/// coche (_DoValider, Processus.moteur.cs:1311-1320 ; _AfficherTableauFacture, Processus.Tableaux.cs:112-120). D'ou, dans la V3 : sans
/// « Facturation », le renvoi d'une affaire seule s'ecrit sans facture, quels que soient les articles de l'evenement ; avec « Facturation »
/// (Facturer ou Tarifer, le choix du tableau), les articles de chaque evenement ecrit,
/// le survenu puis son futur (GenererLesArticles, PROC_MJUDS.cs:1751-1759 : EvenementProcedure.CreateArticles, le premier portant
/// Instance.CommentaireFacturation : FacturationV2.ArticlesEvenementAsync), tarifes a la saisine, pour le client saisi (« Client a
/// facturer », son abrege) ou celui que les parties donnent (Client.CreateClientInstance : FacturationV2.ClientInstanceAsync), factures
/// ou tarifes dans l'affaire de l'instance avec la demande MJUDS (FacturationV2.FacturerInstanceAsync). Mesure du 04/12/2026 sur RIG_DEV :
/// 242 demandes MJUDS portent des articles depuis 2024, toutes d'une affaire seule (aucune autre demande MJUDS dans les 3 secondes), 95
/// factures et 277 articles tarifes sans facture, aux clients en compte (C) ou divers (D) -- D2605601096 : 24-20 x 2 et 24-23, tarifes,
/// commentaire « 2025J00438 THOMAS Bruno # GARAGE YAHIAOU... ».
/// Tout se CONTROLE AVANT la premiere ecriture, comme la citation : les evenements a ecrire sont prevus (EvenementsProcedureV2.
/// PrevusAsync), leurs articles lus et tarifes pour ce client (FacturationV2.MotifFactureInstanceAsync) ; un article ni PR ni TI ou absent
/// des tarifs refuse au champ « Facturation », et un « Vérifier » annonce la facture prevue (objection du juge, 04/12/2026).
/// Facturee (mode Facturer), elle a son EDITION « Facture » comme dans le tableau de facturation (OPE_FACTU_GESTCOM.cs:1452-1548 :
/// GenererEditionFacture, :1555-1577) : reglage LOT2_FACTURE (RIG_LOT_UN, libelle « Facture »), source l'instance, les destinataires de
/// l'instance avec le client a facturer coche (ajoute s'il n'y est pas, son courriel : la facture part par courriel quand il en a un),
/// imprimee d'office (:1548), sauf facturee au compte d'une procedure collective ou d'une prevention liee (:1535-1546 :
/// GRPAR_EDIT_FACT_COMPTE_PC du greffe). EditionFactureAsync, partagee avec la facturation en masse.
///
/// LA FACTURATION EN MASSE (RIG v2, PR 1211 « FACTMASS CLIENT » du 05/10/2026 et PR 1278/1293 « RETAUD MJUDS », d'octobre 2026 ; lot 55
/// du plan-0b5d53ce) : PLUSIEURS affaires renvoyees ensemble se facturent quand le greffe l'a active (IsFacturationMasse, PROC_MJUDS.cs:
/// 147-165 : PARAMETRAGE MJUDS_FACTURATION_MASSE = « 1 », desactive par defaut ; RIG_DEV le porte a 1). La V3 traite en masse un renvoi
/// de plusieurs affaires cochees, et chacune des lignes d'un lot (GesteEcran.Lot : l'ecran les envoie une par ligne) :
///   - reglage absent ou autre que « 1 » : RIG v2 renvoie le lot sans facture (« comportement historique », :140-146) -- « Facturation »
///     saisie est refusee au champ (renvoyer l'affaire seule pour la facturer) ;
///   - active : chaque affaire est facturee a SON client, celui de l'affaire (AFFRE_ID_CLIEN, OPE_AFFAIRES_SELECTIONNEES.cs:139-144) --
///     « Client à facturer » saisi est refuse au champ ; une affaire sans client, ou dont le client n'est pas actif (statut « A »,
///     :145-150), n'est pas facturable (sa case « Facture » est decochee et grisee, :367-389) : renvoyee sans facture, le message le dit ;
///   - les articles : ceux des evenements SURVENUS seulement, un futur n'a pas encore eu lieu (GenererLesArticlesParInstance, :1049-1068),
///     a la date de reference de l'instance (CreateArticles(DateReferenceFacturation) : la saisine), le premier portant
///     Instance.CommentaireFacturation (EvenementProcedure.cs:2489-2491) ;
///   - le MODE du lot, Facturer ou Tarifer, est obligatoire des qu'il y a un article a facturer (_VerifierModeFacturationMasse,
///     :833-845 : « Mode de facturation non choisi ») -- « Facturation » en rouge ;
///   - la facture de chaque affaire (FacturerEnMasse, :1140-1225) : Facture.CreateFactureSimpleFactureOuTarife(tarife, affaire, demande
///     MJUDS de l'instance, articles, client de l'affaire, DateReferenceFacturation, references = le role, commentaire et « a
///     l'attention de » vides) -- FacturationV2.FacturerInstanceAsync. Un echec n'interrompt pas le lot : il est consigne au compte rendu
///     (:1218-1222), le renvoi reste ecrit ; la V3 le controle avant d'ecrire (MotifFactureInstanceAsync) et le dit dans le message ;
///   - l'edition de la facture, en mode Facturer, pour chaque affaire facturee (GenererLesDemandesEdition, :1795-1801 ;
///     GenererEditionFactureAffaire, :1095-1136) : celle d'une affaire seule, imprimee seulement si « Imprimer les factures » est coche
///     (OPE_FACTURATION_MASSE.cs:43-45) et jamais pour un client compte de procedure collective (CLIEN_IS_COMPTE_PC, :1131-1132).
/// NON REPRIS (nommes) : le choix affaire par affaire de la case « Facture » (une affaire facturable du lot est facturee ; une affaire a ne
/// pas facturer se renvoie seule, sans « Facturation ») ; la demande TECHNIQUE du lot, « MJUDS multi instances » (sans affaire ni numero,
/// PROC_MJUDS.cs:1474-1478) : elle ne sert qu'a « corriger le bug du client de la 1re affaire » (:143-144), que la V3 n'a pas (une demande par affaire) ;
/// les deux envois en masse de RIG_DEV du 24/03/2026 (demandes 7029165-7029200 et 7029560-7029605) n'en portent aucune.
/// LES EDITIONS de chaque evenement ecrit, le survenu puis son futur (PROC_MJUDS.cs:1273-1281) : elles se calculent par EditionsEvenementV2 (maquettes CEP_EDITION du code, destinataires, source « EP n° <rang> »), sans
/// groupage automatique (:1278), et vont dans la file des editions, instance par instance dans l'ordre des roles (:1259), pour tous les destinataires de RIG v2 :
/// parties, avocats et envois recommandes compris (lot 21 du plan-9ec7f16d, 23/12/2026 : EcrivainRetourAudience.Suites.cs, avec l'audience choisie, le calendrier, les evenements
/// ajoutes et la reponse RPVA). Rejoue contre 27 demandes de RIG_DEV (Outils\Repetition\RejouerAudience.cs) : 25 sans ecart. Une branche que EditionsEvenementV2 ne calcule pas
/// refuse le renvoi avec son nom : rien n'est enregistre a moitie.
/// LE VERROU (« Renvoyer » seulement) : PROC_MJUDS verrouille chaque instance a son ouverture (PROC_MJUDS.cs:210, LockInstances
/// :959-1034) ; une instance tenue par une autre demande est refusee aux messages de RIG v2 (:1014-1027), ceux de la mise au point
/// des chambres (EcrivainMiseAuPointChambres.RefusVerrouAsync). « Marquer » ecrit sans PROC_MJUDS, depuis la grille
/// (OPE_LIST_APPEL_AFFAIRE.cs:2217-2279) : RIG v2 n'y verrouille rien.
/// L'APPEL A VENIR : le prochain appel ne s'ajoute qu'a une instance qui n'a pas deja un appel a une audience a venir
/// (AUDNC_DATE > aujourd'hui, PROC_MJUDS.cs:1176-1182) ; les autres recoivent le resultat, sans nouvel appel.
///
/// « Saisir le résultat » (lot 2 du plan-9ec7f16d, 22/12/2026) : le MEME PROC_MJUDS pour tout autre resultat que le renvoi -- mise en delibere,
/// jugement ou ordonnance rendue, radiation... --, ou pour une decision seule sans code. Mesure du 22/12/2026 (RIG_DEV, 6 765 demandes MJUDS validees
/// depuis 2025, rapprochees de l'appel le plus proche) : 4 581 renvois (« Renvoyer ») ; 1 149 deliberes, 740 prononces et 295 sans code
/// n'avaient pas de geste dans la V3. Meme transaction que le renvoi (verrou, code, evenement et ses editions, prochain appel, demande, facture), et :
///   - un appel de classement prononce n'accepte qu'un code prononce ou delibere repousse (« PRONONCE », PROC_MJUDS.cs:602-606) ;
///   - « Type de décision » vide : celui du code pour le type d'instance (R_CODEPLUMIT_TYPE_DECISION_CX, _PC, _REF ; UpdateOperationDJ,
///     OPE_RESULTAT.cs:957-1002) ; « Prochaine audience » vide : le delai du code en semaines (R_CODEPLUMIT_DELAI_AUD_CAB, :806-812) ; « Date
///     prévue » vide : la date de ce delai, meme si l'agent choisit une autre audience (prochaineDateAppel ; RIG_DEV 2026 : 151 deliberes a
///     delai sur 164, D2608300602 prevue au 15/05 et appelee le 03/07), celle de l'audience pour un delibere prononce sur le siege
///     (:998-1001), aucune sans delai (code D : 29 sur 40) ;
///   - la decision passe par l'etape commune (EtapesInstanceV2 : zones prises du type, juge, greffier, liste du code affaire), son edition non
///     imprimee quand le juge signe en demat, son dossier 2W quand elle a une edition (RIG_DEV : D2608301498 et D2607801399 l'ont,
///     D2608300602, sans edition, non) ;
///   - un DELIBERE a rediger (R_TYPEDECISI_DECISION_AVEC_REDACTION) relie sa decision a cet appel (DELIBERER) et a l'appel du prononce (PRONONCER),
///     comme CheckGenerateREDABrouillon (PROC_MJUDS.cs:880-910 ; RIG_DEV : 206 deliberes sur 214 en 2026) ; un delibere REPOUSSE ne
///     touche pas la decision existante, son lien reste sur l'appel repousse (demandes 7020862 et 6947248).
/// NON REPRIS : le brouillon Word de la decision (GenererDocument), que « Rédaction en masse » fabrique ; la minute numerotee des instances JC
/// (EJC_GenererNumeroMinute) quand EJC_USE_ORDOSIGN vaut 0 (absent ou 1 dans RIG_DEV : sans effet).
///
/// CONTROLE COMMUN (CanDoActions, OPE_LIST_APPEL_AFFAIRE.cs:1356-1369) : sur une audience passee (IsAudiencePassee, :1343-1349),
/// « actions possibles uniquement si l'audience comporte des compositions » (:1586), quand sa chambre l'impose
/// (R_CHAMBRE_AVEC_COMPO).
///
/// CE QUE LA V3 NE REPREND PAS (nomme, rien en silence, avec la raison) :
///   - le sequenceur « 2W » que portent les demandes MJUDS des instances d'injonction de RIG_DEV, absent du code de PROC_MJUDS (seuls
///     2J, 2P et 2R, :995-1002) ;
///   - pour « Marquer », l'evenement FUTUR lie a l'evenement du code : RIG v2 le calcule en memoire (AddEvenementProcedureSurvenu,
///     IEntiteJudiciaire.cs:132-151, :144) mais ne l'enregistre pas -- seuls l'appel et l'evenement survenu sont sauves
///     (OPE_LIST_APPEL_AFFAIRE.cs:2254, :2263-2268), et EvenementProcedure.Sauve (:2218-) ne sauve pas les evenements lies. Le texte
///     de l'evenement (ConstructionTexte) non plus (EvenementsProcedureV2.cs) ;
///   - le choix d'une maquette pour un type de decision sans reglage d'edition (GetCodeMaquetteSaisi, PROC_MJUDS.cs:1343-1352) : sans
///     champ a l'ecran, aucune edition, comme RIG v2 quand rien n'est choisi (EcrivainMiseAuPointChambres, meme limite) ;
///   - l'ENVOI de la reponse RPVA aux demandes de renvoi (OPE_RESULTAT.cs:627-650) : la reponse et son historique sont ecrits, le programme d'echange est eteint.
/// Le controle des deliberes repousses et son courriel « [URGENT] RETAUD » a la hotline (OPE_RESULTAT.cs:581-612) ne concerne que les
/// codes R_CODEPLUMIT_DELIBERE_REPOUSSE : « Renvoyer » n'accepte que des codes de renvoi, et aucun code de renvoi n'en est un dans
/// RIG_DEV (copie de dev du 04/12/2026 : 0 code RENVOI = 1 et DELIBERE_REPOUSSE = 1 ; lu au lot 55, 12/12/2026) -- rien a envoyer.
/// </summary>
internal sealed partial class EcrivainRetourAudience : IEcrivainEcran
{
    public string Procedure => "PROC_RETAUD";

    public string Ecran => "Retour d'audience";

    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Decider];

    /// <summary>Les gestes du descripteur (Surveiller.cs), au mot pres.</summary>
    internal const string MarquerRendues = "Marquer les décisions comme rendues", Renvoyer = "Renvoyer", SaisirResultat = "Saisir le résultat";

    /// <summary>Les parametres du descripteur que « Renvoyer » lit.</summary>
    internal const string ParametreResultat = "Résultat", ParametreProchaine = "Prochaine audience", ParametreType = "Type de décision",
                          ParametreDatePrevue = "Date prévue", ParametreFacturation = "Facturation", ParametreClient = "Client à facturer",
                          ParametreImprimer = "Imprimer les factures", ParametreJuge = "Juge", ParametreGreffier = "Greffier", ParametrePiece = "Pièce numérisée";

    /// <summary>Les deux choix de « Facturation » : le mode du tableau de facturation de RIG v2 (facture ou tarification).</summary>
    internal const string Facturer = "Facturer", Tarifer = "Tarifer";

    /// <summary>Le reglage qui active la facturation en masse (PARAM_FACTURATION_MASSE, PROC_MJUDS.cs:154-165 : « 1 », « 0 » par defaut).</summary>
    internal const string ReglageFacturationMasse = "MJUDS_FACTURATION_MASSE";

    /// <summary>Le reglage d'edition de la facture et son libelle (OPE_FACTU_GESTCOM.cs:1562, ParametreEditionFacture : LOT2_FACTURE).</summary>
    internal const string ReglageEditionFacture = "LOT2_FACTURE", LibelleEditionFacture = "Facture";

    /// <summary>Le refus de RIG v2 quand le mode du lot n'est pas choisi (_VerifierModeFacturationMasse, PROC_MJUDS.cs:840-843).</summary>
    internal const string ModeNonChoisi = "Mode de facturation non choisi : choisissez « Tarifer » ou « Facturer » avant de valider.";

    /// <summary>Le client de l'affaire d'une instance (GetClientAffaire, OPE_AFFAIRES_SELECTIONNEES.cs:139-144) : null sans client ; Actif =
    /// statut « A » (IsClientActif, :145-150). Designation (Client.GetDesignation : l'abrege d'edition de sa civilite hors PM, son nom, son
    /// prenom), courriel et adresse par defaut : ceux de son edition de facture.</summary>
    private sealed record ClientAffaire(FacturationV2.ClientChoisi Choisi, bool Actif, string Designation, string Email, int? IdAdresse);

    /// <summary>Ce que la facturation en masse retient d'une affaire AVANT toute ecriture : son client (null : non facturable, Motif le dit),
    /// ses articles survenus et sa date de reference ; Motif : pourquoi elle n'est pas facturee.</summary>
    private sealed record FactureMasse(Appel Appel, ClientAffaire? Client, IReadOnlyList<FacturationV2.ArticleDemande> Articles, DateTime DateReference,
                                       string? Motif);

    /// <summary>Une affaire au role, telle que les gestes la lisent.</summary>
    private sealed record Appel(int Id, int IdInstance, string Role, string TypeInstance, string? CodePlumitif, string EtatRetour, bool Prononce,
                                int IdAudience, DateTime? DateAudience, string? Heure, string? Chambre, bool AvecCompo, int Compositions);

    /// <summary>Un code plumitif et ce que les gestes en lisent.</summary>
    /// <param name="OuvreDecision">Prononce, delibere ou delibere repousse : RIG v2 ouvre l'etape decision (OPE_RESULTAT.cs:472-473).</param>
    internal sealed record CodePlumitif(string Code, bool Prononce, bool Renvoi, bool OuvreDecision, string? CodeEvePro, string? AvecAudience,
                                       string? TypeClassement, string? Chambre, HashSet<string> Compatibles)
    {
        public bool Delibere { get; init; }
        public bool Repousse { get; init; }
        /// <summary>Le type de decision propose par type d'instance traduit (R_CODEPLUMIT_TYPE_DECISION_CX, _PC, _REF).</summary>
        public IReadOnlyDictionary<string, string> TypesDecision { get; init; } = new Dictionary<string, string>();
        /// <summary>Le delai de la prochaine audience, en semaines (R_CODEPLUMIT_DELAI_AUD_CAB).</summary>
        public int? Semaines { get; init; }
        /// <summary>Le type d'audience ou de cabinet que le code demande (R_CODEPLUMIT_TYPE_AUD_CAB).</summary>
        public string? TypeAudience { get; init; }
        /// <summary>Le code impose un calendrier de procedure (R_CODEPLUMIT_CALENDRIER = « 1 »).</summary>
        public bool Calendrier { get; init; }
        /// <summary>Aucun code saisi : une decision seule (« Saisir le résultat »).</summary>
        public bool Vide => Code.Length == 0;
    }

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        var d = geste.Demande;
        if (d.Ids.Length == 0) return IssueGeste.Refuser("Cochez au moins une affaire du rôle.");
        var appels = new List<Appel>();
        foreach (var id in d.Ids)
        {
            if (await LireAppelAsync(geste, id, ct) is not { } a) return IssueGeste.Refuser(IssueGeste.Ligne(id, $"L'affaire « {id} » n'est pas au rôle d'une audience de la base du greffe."));
            appels.Add(a);
        }
        // CanDoActions (OPE_LIST_APPEL_AFFAIRE.cs:1356-1369, :1586).
        foreach (var a in appels.Where(a => Passee(a, geste.Maintenant) && a.AvecCompo && a.Compositions == 0).Take(1))
            return IssueGeste.Refuser(IssueGeste.Ligne(a.Id.ToString(CultureInfo.InvariantCulture), $"Audience passée sans composition (rôle {a.Role}) : actions possibles uniquement si l'audience comporte des compositions."));
        return d.Nom switch
        {
            MarquerRendues => await MarquerAsync(geste, appels, ct),
            Renvoyer => await RenvoyerAsync(geste, appels, saisir: false, ct),
            SaisirResultat => await RenvoyerAsync(geste, appels, saisir: true, ct),
            _ => IssueGeste.Refuser($"Le geste « {d.Nom} » n'existe pas au retour d'audience de RIG v2."),
        };
    }

    // ------------------------------------------------------------------ MARQUER LES DECISIONS COMME RENDUES

    private static async Task<IssueGeste> MarquerAsync(GesteEnCours geste, List<Appel> appels, CancellationToken ct)
    {
        if (appels.FirstOrDefault(a => a.CodePlumitif is not null || !a.Prononce) is { } horsMenu)
            return IssueGeste.Refuser(IssueGeste.Ligne(horsMenu.Id.ToString(CultureInfo.InvariantCulture), $"« {MarquerRendues} » ne s'applique qu'aux prononcés non encore traités : le rôle {horsMenu.Role} "
                                      + (horsMenu.CodePlumitif is not null ? $"a déjà le résultat {horsMenu.CodePlumitif}." : "n'est pas un prononcé.")));
        var j = await LireCodeAsync(geste, "J", ct);
        var o = await LireCodeAsync(geste, "O", ct);
        if (j is null || o is null) return IssueGeste.Refuser("Les codes plumitif « J » (jugement rendu) et « O » (ordonnance rendue) ne sont pas dans la base du greffe.");
        var traces = new List<TraceGeste>();
        var ids = new List<string>();
        var ignores = new List<string>();
        var sansCode = new List<ChampEnErreur>();
        foreach (var a in appels)
        {
            var code = j.Compatibles.Contains(Traduit(a.TypeInstance)) ? j : o.Compatibles.Contains(Traduit(a.TypeInstance)) ? o : null;
            if (code is null) { ignores.Add(a.Role); sansCode.Add(IssueGeste.Ligne(a.Id.ToString(CultureInfo.InvariantCulture), $"Ni « J » ni « O » n'est compatible avec le type d'instance du rôle {a.Role}.")); continue; }
            traces.Add((await PoserResultatAsync(geste, a, code, avecFutur: false, ct)).Trace);
            ids.Add(a.Id.ToString(CultureInfo.InvariantCulture));
        }
        if (traces.Count == 0)
            return IssueGeste.Refuser($"Ni « J » ni « O » n'est compatible avec le type d'instance de : {string.Join(", ", ignores)}.", sansCode);
        var message = $"{traces.Count} décision{(traces.Count > 1 ? "s" : "")} marquée{(traces.Count > 1 ? "s" : "")} comme rendue{(traces.Count > 1 ? "s" : "")}"
                      + (ignores.Count > 0 ? $" ; sans code compatible, laissée{(ignores.Count > 1 ? "s" : "")} à traiter : {string.Join(", ", ignores)}." : ".");
        return IssueGeste.Ecrit(message, [.. ids], [.. traces]);
    }

    // ------------------------------------------------------------------ RENVOYER, SAISIR LE RESULTAT

    /// <summary>Le renvoi, ou avec <paramref name="saisir"/> tout autre resultat (voir l'en-tete, « Saisir le résultat »).</summary>
    private static async Task<IssueGeste> RenvoyerAsync(GesteEnCours geste, List<Appel> appels, bool saisir, CancellationToken ct)
    {
        string Parametre(string p) => geste.Demande.Valeurs.TryGetValue(p, out var v) ? v.Split(" · ", 2)[0].Trim() : "";
        var decisionSeule = saisir && Parametre(ParametreResultat).Length == 0;
        if (!decisionSeule && appels.FirstOrDefault(a => a.CodePlumitif is not null) is { } traite)
            return IssueGeste.Refuser(IssueGeste.Ligne(traite.Id.ToString(CultureInfo.InvariantCulture), $"Le rôle {traite.Role} a déjà le résultat {traite.CodePlumitif} : seules les affaires non traitées {(saisir ? "reçoivent un résultat" : "se renvoient")}."));
        // Le verrou des instances a l'ouverture de PROC_MJUDS (PROC_MJUDS.cs:210, :959-1034), avant toute saisie.
        if (await EcrivainMiseAuPointChambres.RefusVerrouAsync(geste, appels.Select(a => (a.Id, a.IdInstance)), ct) is { } verrou) return verrou;
        var saisi = Parametre(ParametreResultat);
        if (decisionSeule && Parametre(ParametreType).Length == 0)
            return IssueGeste.Refuser(new ChampEnErreur(ParametreResultat, $"Saisissez « {ParametreResultat} » (le code plumitif), ou un « {ParametreType} » pour une décision seule."));
        if (saisi.Length == 0 && !decisionSeule) return IssueGeste.Refuser(new ChampEnErreur(ParametreResultat, $"« {ParametreResultat} » est obligatoire : le code plumitif du renvoi."));
        if ((decisionSeule ? new CodePlumitif("", false, false, true, null, null, null, null, []) : await LireCodeAsync(geste, saisi, ct, saisieSeulement: true)) is not { } code)
            return IssueGeste.Refuser(new ChampEnErreur(ParametreResultat, $"Le code plumitif « {saisi} » n'est pas utilisable en saisie dans la base du greffe."));
        if (!saisir && !code.Renvoi) return IssueGeste.Refuser(new ChampEnErreur(ParametreResultat, $"Le code plumitif « {code.Code} » n'est pas un renvoi."));
        if (saisir && !code.Vide && !code.Prononce && !code.Repousse && appels.FirstOrDefault(a => a.Prononce) is { } prononce)
            return IssueGeste.Refuser(IssueGeste.Ligne(prononce.Id.ToString(CultureInfo.InvariantCulture),
                $"Le rôle {prononce.Role} est un prononcé : « {code.Code} » n'est ni un prononcé ni un délibéré repoussé."));
        if (!code.Vide && appels.FirstOrDefault(a => !code.Compatibles.Contains(Traduit(a.TypeInstance))) is { } incompatible)
            return IssueGeste.Refuser(IssueGeste.Ligne(incompatible.Id.ToString(CultureInfo.InvariantCulture), $"Le code plumitif « {code.Code} » n'est pas compatible avec le type d'instance du rôle {incompatible.Role}."));

        // La decision judiciaire (voir l'en-tete) : l'etape decision de RIG v2 n'existe que pour un code qui l'ouvre.
        // fix-ok: controle du lot 7 (26/11/2026) -- « Renvoyer » n'ecrivait jamais la decision que PROC_MJUDS ecrit en lot
        // (PROC_MJUDS.cs:1186-1193, :1322-1330) quand le code ouvre l'etape decision (OPE_RESULTAT.cs:472-473) ; une seule cause,
        // portee par plusieurs remplacements (en-tete, parametres, code plumitif, ecriture).
        // fix-ok: second controle du lot 7 (26/11/2026) -- « Renvoyer » sautait deux controles de PROC_MJUDS lus dans le code V2 : le
        // verrou des instances (:210, :959-1034) et l'appel deja a venir (:1176-1182) ; et la mesure liee au type de decision
        // (:1499-1509) ; une cause par remplacement (verrou, boucle d'ecriture, aides partagees avec la mise au point des chambres).
        // fix-ok: relance du lot 7 (27/11/2026) -- « Renvoyer » n'ecrivait pas l'evenement FUTUR lie que PROC_MJUDS copie avec le
        // survenu (PROC_MJUDS.cs:1557-1576) ; mesure : PROC_RETAUD.gestes, blocs R17E et R17D rouges (3 echecs) avec avecFutur: false,
        // verts avec avecFutur: true. Calcul ecrit une fois dans EvenementsProcedureV2.cs (en-tete, appel, trace).
        var saisiType = geste.Demande.Valeurs.TryGetValue(ParametreType, out var t) ? t.Trim() : "";
        var saisiDatePrevue = geste.Demande.Valeurs.TryGetValue(ParametreDatePrevue, out var dp) ? dp.Trim() : "";
        DateTime? datePrevue = null;
        string? mesureLiee = null;
        if (saisir)
        {
            saisiType = saisiType.Split(" · ", 2)[0].Trim();
            // Le type que le code propose, s'il est le meme pour toutes les affaires (MultiInstanceType, OPE_RESULTAT.cs:961-966) ; un delibere
            // repousse garde la decision existante.
            if (saisiType.Length == 0 && !code.Repousse
                && appels.Select(a => code.TypesDecision.GetValueOrDefault(Traduit(a.TypeInstance), "")).Distinct().ToList() is [{ Length: > 0 } propose])
                saisiType = propose;
        }
        if (saisiType.Length > 0)
        {
            if (!code.OuvreDecision && (!saisir || code.Renvoi))
                return IssueGeste.Refuser(new ChampEnErreur(ParametreType, $"Le code plumitif « {code.Code} » n'ouvre pas la décision judiciaire : RIG v2 ne la saisit au renvoi "
                                          + "que pour un code prononcé ou délibéré."));
            if (!await EcrivainMiseAuPointChambres.TypeDecisionSaisissableAsync(geste, saisiType, ct))
                return IssueGeste.Refuser(new ChampEnErreur(ParametreType, $"Le type de décision « {saisiType} » n'est pas utilisable en saisie dans la base du greffe."));
            if (saisiDatePrevue.Length > 0 && (datePrevue = AudiencesV2.Date(saisiDatePrevue)) is null)
                return IssueGeste.Refuser(new ChampEnErreur(ParametreDatePrevue, $"« {ParametreDatePrevue} » n'est pas une date : « {saisiDatePrevue} »."));
            mesureLiee = await EcrivainMiseAuPointChambres.MesureLieeAsync(geste, saisiType, ct);
        }
        else if (saisiDatePrevue.Length > 0)
            return IssueGeste.Refuser(new ChampEnErreur(ParametreType, $"« {ParametreDatePrevue} » se rapporte à la décision : saisissez aussi le « {ParametreType} »."));

        // Le prochain appel (OPE_RESULTAT.cs:655-700) : seulement pour un code « avec audience » (1) ou « avec cabinet » (0).
        var dateDelai = saisir && code.Semaines is { } semaines ? appels[0].DateAudience?.Date.AddDays(7 * semaines) : null;
        int? idProchaine = null;
        string? libelleProchaine = null;
        if (code.AvecAudience is "0" or "1")
        {
            var jour = AudiencesV2.Date(geste.Demande.Valeurs.TryGetValue(ParametreProchaine, out var p) ? p : null);
            if (string.IsNullOrWhiteSpace(p)) jour = dateDelai;
            if (jour is null) return IssueGeste.Refuser(new ChampEnErreur(ParametreProchaine, $"« {ParametreProchaine} » est obligatoire pour le code « {code.Code} » : la date de l'audience de renvoi."));
            if (code.TypeClassement is null) return IssueGeste.Refuser(new ChampEnErreur(ParametreResultat, $"Le code plumitif « {code.Code} » ne porte pas de type de classement pour le prochain appel."));
            var chambre = code.Chambre == "=" ? appels[0].Chambre : code.Chambre;
            var (idChoisie, libelleChoisie, refusAudience) = await AudienceDuRenvoiAsync(geste, jour.Value, code, chambre, Parametre(ParametreAudience), ct);
            if (refusAudience is not null) return IssueGeste.Refuser(refusAudience);
            (idProchaine, libelleProchaine) = (idChoisie, libelleChoisie);
        }
        else if (Parametre(ParametreAudience).Length > 0)
            return IssueGeste.Refuser(new ChampEnErreur(ParametreAudience, $"Le code « {code.Code} » n'ouvre pas de prochaine audience."));
        // Le calendrier de procedure (EcrivainRetourAudience.Suites.cs), controle avant toute ecriture.
        var calendriers = new Dictionary<int, (EtapesInstanceV2.Cible Cible, EtapesInstanceV2.Plan Plan)>();
        foreach (var a in appels)
        {
            var erreurs = new List<ChampEnErreur>();
            var prevu = await CalendrierAsync(geste, a, code, Parametre(ParametreCalendrier), Parametre(ParametrePoint), appels.Count == 1 && geste.Demande.Lot is null, erreurs, ct);
            if (erreurs.Count > 0) return IssueGeste.Refuser([.. erreurs]);
            if (prevu is { } calendrier) calendriers[a.Id] = calendrier;
        }
        if (saisir && saisiType.Length > 0)
            datePrevue ??= dateDelai ?? (code.Delibere && code.Prononce ? appels[0].DateAudience?.Date : null);
        // La decision par l'etape commune (« Saisir le résultat ») : ses controles, avant toute ecriture ; ses champs sont des parametres ici.
        async Task<EtapesInstanceV2.Plan> DecisionAsync(EtapesInstanceV2.Cible cible, List<ChampEnErreur> erreurs)
        {
            var valeurs = new Dictionary<string, string>(StringComparer.Ordinal) { [EtapesInstanceV2.ChampTypeDecision] = saisiType };
            if (datePrevue is { } prevue) valeurs[EtapesInstanceV2.ChampDatePrevue] = prevue.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            if (Parametre(ParametreJuge) is { Length: > 0 } juge) valeurs[EtapesInstanceV2.ChampJuge] = juge;
            if (Parametre(ParametreGreffier) is { Length: > 0 } greffier) valeurs[EtapesInstanceV2.ChampGreffier] = greffier;
            var plan = await EtapesInstanceV2.PreparerAsync(geste, cible, new Dictionary<string, Dictionary<string, string>> { [EtapesInstanceV2.SectionDecision] = valeurs }, erreurs, ct);
            var prefixe = GesteEcran.Cle(EtapesInstanceV2.SectionDecision, "");
            for (var k = 0; k < erreurs.Count; k++)
                if (erreurs[k].Champ.StartsWith(prefixe, StringComparison.Ordinal)) erreurs[k] = erreurs[k] with { Champ = erreurs[k].Champ[prefixe.Length..] };
            return plan;
        }
        var cibles = new Dictionary<int, EtapesInstanceV2.Cible>();
        if (saisir && saisiType.Length > 0)
            foreach (var a in appels)
            {
                var codeAffaire = await RelancesRsurv.Scalaire(geste, "SELECT INSTN_CODE_AFFAIRE FROM v2.INSTANCE WHERE INSTN_ID_INSTN = @i", ct, new SqlParameter("@i", a.IdInstance)) as string;
                cibles[a.Id] = new EtapesInstanceV2.Cible(a.IdInstance, a.Role, a.TypeInstance.Trim(), codeAffaire?.Trim() ?? "", Xaff: false);
                var erreurs = new List<ChampEnErreur>();
                await DecisionAsync(cibles[a.Id], erreurs);
                if (erreurs.Count > 0) return IssueGeste.Refuser([.. erreurs]);
            }

        // Les instances et les evenements que le renvoi ECRIRA (le survenu du code et son futur lie : EvenementsProcedureV2.PrevusAsync),
        // lus AVANT toute ecriture : le calcul de leurs editions (GenererLesDemandesEdition, PROC_MJUDS.cs:1273-1281) et les articles de
        // leur facture (GenererLesArticles, :1247-1255) se controlent ici, comme la citation (EcrivainConvocations), et un « Vérifier »
        // les joue. L'affaire dont une edition n'est pas reprise passe en rouge (une audience se traite par lot : IssueGeste.Ligne).
        // fix-ok: objection du juge (lot 16 du plan-0b5d53ce, 04/12/2026), mesuree -- ces controles venaient apres la demande, l'appel et
        // l'evenement ecrits : un « Vérifier » passait, l'envoi etait refuse ensuite, et « Facturation » restait sans rouge au Vérifier
        // (PROC_RETAUD.gestes, blocs 27, 27b, 34c et 34d : 6 echecs, code 1, avant ce changement).
        // LA PIÈCE NUMÉRISÉE de l'evenement du code et son code-barre (OPE_RESULTAT.cs:875-887 ; CreateEvenementProcedure, EvenementProcedure.cs:
        // 1746-1754) : RIG v2 cree l'evenement sur l'instance d'UNE affaire ouverte seule, avec la piece que son code demande et son
        // code-barre ; pour plusieurs affaires, sans instance, donc sans piece. L'agent garde le choix de la case (« Pièce numérisée »).
        // fix-ok: un evenement a piece etait refuse, « le code-barre n'est pas repris, faire le renvoi dans RIG v2 » : le socle sait le
        // poser (EditionsEvenementV2.CodeBarreAsync). Mesure RIG_DEV (22/12/2026, MDELIB des MJUDS depuis 10/2025) : en lot, 323 sans piece
        // et 10 avec ; seule, 65 avec piece et code-barre, 72 sans (la case de l'agent).
        var (avecPiece, pieceIllisible) = EcrivainInjonctionsDePayer.OuiNon(Parametre(ParametrePiece), appels.Count == 1 && geste.Demande.Lot is null);
        if (pieceIllisible) return IssueGeste.Refuser(new ChampEnErreur(ParametrePiece, "« Oui » ou « Non » attendu."));
        // Les evenements que l'agent ajoute a celui du code (l'etape ETP_EVENEMENT_INSTANCE_SURVENU de PROC_MJUDS, copies sur chaque instance : AffectEvenementProcedure) :
        // RIG_DEV, le renvoi DCARENVLR n'a pas d'evenement a son code, l'agent saisit DCARENLR au jour de l'envoi (7026477) ; CINJDEF avec un renvoi R (6999377).
        var saisiEvenements = geste.Demande.Valeurs.GetValueOrDefault(ParametreEvenements, "");
        var (ajoutes, refusAjoutes) = await EcrivainInjonctionsDePayer.EvenementsSaisisAsync(geste, saisiEvenements, geste.Maintenant.Date, ct);
        if (ajoutes is null) return IssueGeste.Refuser(new ChampEnErreur(ParametreEvenements, refusAjoutes!));
        var instances = new Dictionary<int, InstanceRenvoi>();
        var prevus = new Dictionary<int, IReadOnlyList<EditionsEvenementV2.Evenement>>();
        foreach (var a in appels)
        {
            if (!instances.ContainsKey(a.IdInstance)) instances[a.IdInstance] = await LireInstanceAsync(geste, a.IdInstance, ct);
            prevus[a.Id] = code.CodeEvePro is { } evePrevu
                ? await EvenementsProcedureV2.PrevusAsync(geste, evePrevu, a.DateAudience?.Date, avecFutur: true, ct)
                : [];
            foreach (var x in ajoutes) prevus[a.Id] = [.. prevus[a.Id], .. await EvenementsProcedureV2.PrevusAsync(geste, x.Code, x.Date, avecFutur: true, ct)];
            foreach (var eve in prevus[a.Id])
                if ((await EditionsEvenementAsync(geste, instances[a.IdInstance].Editions, eve, avecPiece, ct)).NonRepris is { } nonRepris)
                    return IssueGeste.Refuser(IssueGeste.Ligne(a.Id.ToString(CultureInfo.InvariantCulture), nonRepris));
        }

        // La facture (voir l'en-tete, LA FACTURE), controlee avant toute ecriture : l'affaire, le client, les articles des evenements a
        // ecrire et leur tarif.
        // fix-ok: objection du juge (lot 16, plan-0b5d53ce, 04/12/2026), mesuree -- un renvoi dont l'evenement porte un article etait refuse
        // « faire le renvoi dans RIG v2 » au motif « pas de moteur de facturation », faux (FacturationV2, lot 5) et contraire a RIG v2, qui
        // ne facture un renvoi que si l'agent coche « Facturation », pour une affaire seule (PROC_MJUDS.cs:201-202, :239 ; RIG_DEV : 242
        // demandes MJUDS avec articles depuis 2024, toutes d'une affaire seule). Refus retire, facture sur demande ajoutee.
        var saisiFacturation = geste.Demande.Valeurs.TryGetValue(ParametreFacturation, out var sf) ? sf.Trim() : "";
        var saisiClient = geste.Demande.Valeurs.TryGetValue(ParametreClient, out var sc) ? sc.Trim() : "";
        var imprimer = geste.Demande.Valeurs.TryGetValue(ParametreImprimer, out var si) && si.Trim() == "oui";
        if (saisiFacturation.Length > 0 && saisiFacturation is not (Facturer or Tarifer))
            return IssueGeste.Refuser(new ChampEnErreur(ParametreFacturation, $"« {ParametreFacturation} » vaut « {Facturer} » ou « {Tarifer} » : « {saisiFacturation} » n'en est pas un."));
        FacturationV2.ClientChoisi? clientFacture = null;
        var clientDesParties = false;
        DateTime? saisineFacture = null;
        var articlesFacture = new List<FacturationV2.ArticleDemande>();
        // fix-ok: relecture du lot 55 (plan-0b5d53ce, 12/12/2026) sur le RIG v2 du serveur -- le refus « RIG v2 ne facture un renvoi que
        // sur une seule affaire » etait faux depuis la facturation en masse (PROC_MJUDS.cs:140-165, :1140-1225 ; MJUDS_FACTURATION_MASSE = 1
        // dans RIG_DEV) : plusieurs affaires, ou une ligne d'un lot, passent par PreparerMasseAsync.
        List<FactureMasse>? masse = null;
        if (appels.Count > 1 || geste.Demande.Lot is not null)
        {
            var (prevue, refusMasse) = await PreparerMasseAsync(geste, appels, instances, prevus, saisiFacturation, saisiClient, ct);
            if (refusMasse is not null) return refusMasse;
            masse = prevue;
        }
        else if (saisiFacturation.Length > 0)
        {
            var seule = appels[0];
            var instanceFacture = instances[seule.IdInstance];
            if (instanceFacture.IdAffaire is null)
                return IssueGeste.Refuser(new ChampEnErreur(ParametreFacturation, $"L'instance du rôle {seule.Role} n'a pas d'affaire : sa facture n'a pas où s'écrire."));
            if (saisiClient.Length > 0)
            {
                var (lu, refus) = await FacturationV2.ClientSaisiAsync(geste, ParametreClient, saisiClient, ct);
                // L'erreur du client, sur le champ de CET ecran (le socle la nomme dans l'etape « Facturation » d'un depot).
                if (lu is null)
                    return refus is IssueGeste.Refus r0 && r0.Erreurs.Length > 0
                        ? IssueGeste.Refuser([.. r0.Erreurs.Select(e => e with { Champ = ParametreClient })])
                        : refus!;
                clientFacture = lu;
            }
            else
            {
                // Sans rien ecrire ici : la partie se recopie dans son client apres la premiere ecriture (plus bas).
                var (propose, _) = await FacturationV2.ClientInstanceAsync(geste, seule.IdInstance, ct, recopier: false);
                if (propose is null)
                    return IssueGeste.Refuser(new ChampEnErreur(ParametreClient, "Aucune partie de l'instance n'a d'adresse : aucun client n'est proposé, "
                                                                             + "saisir l'abrégé du client à facturer."));
                clientFacture = propose;
                clientDesParties = true;
            }
            await using (var rs = await geste.LireAsync("SELECT INSTN_DATE_SAISINE_GREFFE FROM v2.INSTANCE WHERE INSTN_ID_INSTN = @i", ct,
                                                        new SqlParameter("@i", seule.IdInstance)))
                if (await rs.ReadAsync(ct)) saisineFacture = FormeLigne.DateDe(rs, "INSTN_DATE_SAISINE_GREFFE");
            // Les articles de chaque evenement a ecrire, le commentaire « role nom courant » sur le premier de chacun
            // (EvenementProcedure.CreateArticles, :2483-2485 ; Instance.CommentaireFacturation, Instance.cs:379-387).
            var commentaire = (seule.Role + " " + instanceFacture.NomCourant).Trim();
            if (commentaire.Length > 255) commentaire = commentaire[..255];
            foreach (var eve in prevus[seule.Id])
            {
                var (lus, refusArticles) = await FacturationV2.ArticlesEvenementAsync(geste, seule.IdInstance, eve.Code, null, commentaire, ct);
                if (lus is null) return IssueGeste.Refuser(new ChampEnErreur(ParametreFacturation, refusArticles!));
                articlesFacture.AddRange(lus);
            }
            // Leur tarif a la saisine pour ce client (Instance.DateReferenceFacturation, Instance.cs:408-415) : la meme lecture que la facture.
            if (await FacturationV2.MotifFactureInstanceAsync(geste, articlesFacture, clientFacture, saisineFacture ?? geste.Maintenant.Date, ct) is { } motif)
                return IssueGeste.Refuser(new ChampEnErreur(ParametreFacturation, $"La facture ne peut pas être créée : {motif}."));
            if (articlesFacture.Count > 0)
                geste.Calculer($"{(saisiFacturation == Tarifer ? "Frais à tarifer prévus" : "Facture prévue")} pour {Destinataire(clientFacture)}, articles "
                               + string.Join(", ", articlesFacture.Select(x => x.Quantite == 1 ? x.Code : $"{x.Code} x {x.Quantite}")) + ".");
        }
        else if (saisiClient.Length > 0)
            return IssueGeste.Refuser(new ChampEnErreur(ParametreFacturation, $"« {ParametreClient} » se rapporte à la facture : choisissez aussi « {Facturer} » ou « {Tarifer} »."));

        // fix-ok: troisieme controle du lot 7 (27/11/2026) -- « Renvoyer » n'ecrivait ni la demande de PROC_MJUDS ni les editions de
        // l'evenement du code (GenererLesDemandesEdition, PROC_MJUDS.cs:1273-1281) et ne le disait pas ; mesure : PROC_RETAUD.gestes,
        // blocs 27 a 30 rouges sans la demande, les editions et le refus de la facture, verts avec.
        // La demande de chaque instance, a l'ouverture de PROC_MJUDS (LockInstances, PROC_MJUDS.cs:986-1004) : la premiere ecriture.
        var traces = new List<TraceGeste>();
        var demandes = new Dictionary<int, (int Id, string Numero, InstanceRenvoi Instance)>();
        foreach (var a in appels)
        {
            if (demandes.ContainsKey(a.IdInstance)) continue;
            var instance = instances[a.IdInstance];
            var (demande, refusDemande) = await SauvegardeInstanceV2.DemandeInstanceAsync(geste, CodeProcessus, a.IdInstance, numerosAvecProcedure: false,
                SauvegardeInstanceV2.NomDemande.NomCourant, ct);
            if (demande is null) return IssueGeste.Refuser(refusDemande!);
            demandes[a.IdInstance] = (demande.Id, demande.Numero, instance);
        }

        var ids = new List<string>();
        var decisions = 0;
        var dejaAppelees = new List<string>();
        // Rang : 0 l'edition d'une decision, 1 celle d'un evenement -- pour une instance, RIG v2 met les decisions avant les
        // evenements (GenererLesDemandesEdition, PROC_MJUDS.cs:1260-1270 puis :1272-1281).
        var editions = new List<(string Role, int Rang, int IdDemande, EditionsEvenementV2.Edition Edition)>();
        // Les evenements ecrits, dans l'ordre : leurs editions se posent apres celles de la decision, une ligne par destinataire.
        var survenus = new List<(string Role, int IdDemande, string NumeroDemande, int IdEvenement, bool Piece)>();
        var reponsesAvocats = 0;
        foreach (var a in appels)
        {
            EvenementsProcedureV2.Ecrits? evenement = null;
            if (!code.Vide)
            {
                (var trace, evenement) = await PoserResultatAsync(geste, a, code, avecFutur: true, ct, avecPiece);
                traces.Add(trace);
            }
            ids.Add(a.Id.ToString(CultureInfo.InvariantCulture));
            // Les editions de chaque evenement ecrit, le survenu et son futur (EvenementProcedureAffected, PROC_MJUDS.cs:1557-1576 ;
            // GenererLesDemandesEdition :1273-1281), calculees comme celles des evenements prevus, controlees plus haut.
            var demande = demandes[a.IdInstance];
            if (evenement is not null)
                foreach (var (id, eve) in new (int? Id, EditionsEvenementV2.Evenement Eve)[] { (evenement.IdSurvenu, evenement.Evenements[0]), (evenement.IdFutur, evenement.Evenements[^1]) })
                    if (id is { } idEve) survenus.Add((a.Role, demande.Id, demande.Numero, idEve, avecPiece && eve.AvecPieceNumerisee));
            foreach (var x in ajoutes)
            {
                var ajoute = await EvenementsProcedureV2.SurvenuAsync(geste, a.IdInstance, x.Code, x.Date, avecFutur: true, ct);
                survenus.Add((a.Role, demande.Id, demande.Numero, ajoute.IdSurvenu, avecPiece && ajoute.Evenements[0].AvecPieceNumerisee));
                if (ajoute.IdFutur is { } futur) survenus.Add((a.Role, demande.Id, demande.Numero, futur, false));
                traces.Add(new TraceGeste("affaire", $"l'événement {x.Code} du rôle {a.Role}", ajoute.IdSurvenu.ToString(CultureInfo.InvariantCulture), "a cree", null,
                    new { x.Code, Date = FormeLigne.DateFiche(x.Date), Futur = ajoute.CodeFutur }));
            }
            // Le calendrier, avant le prochain appel (PROC_MJUDS.cs:1163-1182) : son evenement de creation apres celui du code.
            if (calendriers.TryGetValue(a.Id, out var calendrier))
            {
                var pose = await EtapesInstanceV2.EcrireAsync(geste, calendrier.Cible, calendrier.Plan, ct);
                traces.AddRange(pose.Traces);
                survenus.AddRange(pose.EvenementsSurvenus.Select(id => (a.Role, demande.Id, demande.Numero, id, false)));
            }
            // Le prochain appel, sauf a une instance deja appelee a une audience a venir (PROC_MJUDS.cs:1176-1182).
            if (idProchaine is { } adnc)
            {
                if (await AppelAVenirAsync(geste, a.IdInstance, ct)) dejaAppelees.Add(a.Role);
                else traces.Add(await ProchainAppelAsync(geste, a, adnc, libelleProchaine!, code.TypeClassement!, ct));
            }
            // Pas de seconde decision sur un appel deja delibere (DecisionsJudiciairesDeliberés, PROC_MJUDS.cs:1189).
            if (saisir && saisiType.Length > 0 && await DelibereesAsync(geste, a.Id, ct) == 0)
            {
                var ecrite = await EtapesInstanceV2.EcrireAsync(geste, cibles[a.Id], await DecisionAsync(cibles[a.Id], []), ct);
                traces.AddRange(ecrite.Traces);
                decisions++;
                foreach (var (type, source, juge, typeInstance) in ecrite.DecisionsNeuves)
                    if (await EcrivainMiseAuPointChambres.EditionDecisionAsync(geste, type, source, ct) is { } edition)
                    {
                        if (await EtapesInstanceV2.SigneEnDematerialiseAsync(geste, juge, typeInstance, ct))
                        {
                            edition.Impression = false;
                            if (edition.Parametres.ContainsKey("IMPRESSION")) edition.Parametres["IMPRESSION"] = "0";
                        }
                        editions.Add((a.Role, 0, demande.Id, edition));
                        await geste.InsererAsync("v2.DOSSIER_DEMANDE", "DSSDM_ID_DSSDM", new Dictionary<string, object?>
                        {
                            ["DSSDM_ID_DMND"] = demande.Id, ["DSSDM_CODE_SEQUENCEUR"] = EtapesInstanceV2.SequenceurDecision,
                            ["DSSDM_VALEUR_SEQUENCEUR"] = ecrite.DecisionsCreees[0].ToString(CultureInfo.InvariantCulture),
                        }, ct);
                    }
                if (code.Delibere && !code.Repousse) await RelierDelibereAsync(geste, a, ecrite.DecisionsCreees[0], ct);
            }
            else if (!saisir && saisiType.Length > 0 && await DelibereesAsync(geste, a.Id, ct) == 0)
            {
                var decision = await EcrivainMiseAuPointChambres.CreerDecisionAsync(geste, a.IdInstance, a.Role, saisiType, datePrevue, mesureLiee, ct);
                traces.AddRange(decision.Traces);
                decisions++;
                // L'edition de la decision (DecisionJudiciaire.CreateDemandeEdition, PROC_MJUDS.cs:1262-1270 : sans code-barre ni
                // maquette choisie en lot), rattachee a la demande MJUDS de l'instance ; la meme que la mise au point des chambres.
                if (await EcrivainMiseAuPointChambres.EditionDecisionAsync(geste, saisiType, decision.NumeroSource, ct) is { } edition)
                    editions.Add((a.Role, 0, demande.Id, edition));
            }
            // La reponse aux demandes de renvoi des avocats, une fois le prochain appel ecrit (UpdateRPVA, PROC_MJUDS.cs:1217-1219).
            var reponses = await RepondreRenvoisAsync(geste, a, code, ct);
            reponsesAvocats += reponses.Count;
            traces.AddRange(reponses);
        }
        // La facture du tableau de facturation (une affaire seule, controlee plus haut) : les articles des evenements ecrits, dans
        // l'affaire de l'instance, avec la demande MJUDS ; tarifes a la saisine (Instance.DateReferenceFacturation, Instance.cs:408-415).
        string? compteRenduFacture = null;
        if (clientFacture is not null)
        {
            var seule = appels[0];
            var demande = demandes[seule.IdInstance];
            var idAffaire = demande.Instance.IdAffaire!.Value;
            if (articlesFacture.Count == 0) compteRenduFacture = "aucun article à facturer pour l'événement du code";
            else
            {
                // La partie recopiee dans son client existant (Client.CreateClientInstance, Client.cs:856-863), lue plus haut sans ecrire.
                if (clientDesParties) await FacturationV2.ClientInstanceAsync(geste, seule.IdInstance, ct);
                var (facture, idClientCree, motif) = await FacturationV2.FacturerInstanceAsync(geste, saisiFacturation == Tarifer, idAffaire,
                    new FacturationV2.DemandeAFacturer(demande.Id, demande.Numero, idAffaire), articlesFacture, clientFacture,
                    saisineFacture ?? geste.Maintenant.Date, seule.Role, articlesFacture[0].Commentaire ?? seule.Role, ct);
                // Ses motifs (tarif, article ni PR ni TI) sont controles avant d'ecrire (MotifFactureInstanceAsync) ; ceux de la facture
                // d'une demande (demande absente, deja facturee, sans affaire, sans article tarife) ne peuvent pas venir d'une demande
                // creee par ce geste dans l'affaire de l'instance.
                if (facture is null)
                    throw new InvalidOperationException($"Renvoi du rôle {seule.Role} : la facture contrôlée avant écriture n'est pas créée : {motif}");
                compteRenduFacture = facture.Message();
                traces.AddRange(facture.Traces(idClientCree, demande.Numero));
                // L'edition de la facture (Facturer seulement, OPE_FACTU_GESTCOM.cs:1452) : imprimee d'office, sauf au compte d'une PC ou
                // d'une prevention liee quand le greffe ne l'imprime pas (GRPAR_EDIT_FACT_COMPTE_PC, :1535-1546).
                if (facture.Facture is { } f && await ClientEditionAsync(geste, f.Client, ct) is { } client)
                {
                    var compteLie = client.Choisi.Type == "C" && (demande.Instance.IdPc is not null || demande.Instance.IdPrevention is not null);
                    var impression = !compteLie || await EditionFactureComptePcAsync(geste, ct);
                    if (await EditionFactureAsync(geste, demande.Instance, client, impression, avecCodeEntite: true, ct) is { } e)
                        editions.Add((seule.Role, 2, demande.Id, e));
                }
            }
        }
        // La facturation en masse (FacturerEnMasse, PROC_MJUDS.cs:1140-1225), dans l'ordre des roles, chaque affaire a son client.
        if (masse is not null && saisiFacturation.Length > 0)
        {
            var parties = new List<string>();
            foreach (var m in masse.OrderBy(x => x.Appel.Role, StringComparer.Ordinal))
            {
                var demande = demandes[m.Appel.IdInstance];
                if (m.Motif is not null) { parties.Add($"{m.Appel.Role} sans facture : {m.Motif}"); continue; }
                var idAffaire = demande.Instance.IdAffaire!.Value;
                var (facture, idClientCree, motif) = await FacturationV2.FacturerInstanceAsync(geste, saisiFacturation == Tarifer, idAffaire,
                    new FacturationV2.DemandeAFacturer(demande.Id, demande.Numero, idAffaire), m.Articles, m.Client!.Choisi, m.DateReference,
                    m.Appel.Role, "", ct);
                if (facture is null)
                    throw new InvalidOperationException($"Renvoi du rôle {m.Appel.Role} : la facture contrôlée avant écriture n'est pas créée : {motif}");
                parties.Add($"{m.Appel.Role} : {facture.Message()}");
                traces.AddRange(facture.Traces(idClientCree, demande.Numero));
                // GenererEditionFactureAffaire (:1095-1136) : en mode Facturer, imprimee si « Imprimer les factures », jamais au compte d'une PC.
                if (facture.Facture is not null
                    && await EditionFactureAsync(geste, demande.Instance, m.Client, imprimer && !m.Client.Choisi.ComptePc, avecCodeEntite: false, ct) is { } e)
                    editions.Add((m.Appel.Role, 2, demande.Id, e));
            }
            if (parties.Count > 0) compteRenduFacture = string.Join(" ; ", parties);
        }
        // Des frais seulement tarifes laissent la demande « non facturée » (RIG_DEV, D2605601096 et D2605601091 : articles sans facture, DMND_FACTURE = 0).
        if (compteRenduFacture is not null && saisiFacturation == Tarifer)
            foreach (var d in demandes.Values)
                await geste.EcrireAsync("UPDATE v2.DEMANDE SET DMND_FACTURE = 0 WHERE DMND_ID_DMND = @d AND DMND_FACTURE = 1", ct, new SqlParameter("@d", d.Id));
        // Les editions dans la file, instance par instance dans l'ordre des roles (InstanceModifieurs.OrderBy(INSTN_NUM_ROLE),
        // PROC_MJUDS.cs:1259), la decision avant les evenements (:1260-1281).
        // fix-ok: contrôle du lot 7 (27/11/2026) -- « Renvoyer » créait la décision sans son édition (GenererLesDemandesEdition,
        // PROC_MJUDS.cs:1260-1271) ; mesure : PROC_RETAUD.gestes, bloc commenté 31 rouge (« 2 éditions », aucune DECI_JUDICIAIRE).
        var deposees = new Dictionary<int, List<int>>();
        // Les courriers d'un evenement vont aux parties, a leurs avocats et aux institutionnels, recommandes compris, une ligne par destinataire comme le
        // tableau des editions les enregistre (EditionsEvenement.CreerAsync). DMNED_GROUPAGE_AUTOMATIQUE reste celui du reglage : PROC_MJUDS.cs:1278 le met a faux, mais le
        // tableau le remet (RIG_DEV : 1 sur les 45 editions d'origine des 20 MJUDS rejoues). Le dossier 2V : l'evenement de la derniere edition.
        var courriers = 0;
        var edites = new Dictionary<int, int>();
        async Task EvenementsDeAsync(string role)
        {
            foreach (var s in survenus.Where(s => s.Role == role).ToList())
            {
                survenus.Remove(s);
                var avant = await DerniereEditionAsync(geste, ct);
                var bilan = await EditionsEvenement.CreerAsync(geste, s.IdDemande, s.NumeroDemande, s.IdEvenement, ct, codeBarre: s.Piece);
                courriers += bilan.Editions.Count;
                if (bilan.Editions.Count == 0) continue;
                edites[s.IdDemande] = s.IdEvenement;
                if (!deposees.TryGetValue(s.IdDemande, out var liste)) deposees[s.IdDemande] = liste = [];
                await using var r = await geste.LireAsync("SELECT DMNED_ID_DMNED FROM v2.DEMANDE_EDITION WHERE DMNED_ID_DMND = @d AND DMNED_ID_DMNED > @n ORDER BY 1", ct,
                    new SqlParameter("@d", s.IdDemande), new SqlParameter("@n", avant));
                while (await r.ReadAsync(ct)) liste.Add(r.GetInt32(0));
            }
        }
        foreach (var (role, rang, idDemande, e) in editions.OrderBy(x => x.Role, StringComparer.Ordinal).ThenBy(x => x.Rang))
        {
            foreach (var avant in demandes.Values.Select(d => d.Instance.Editions.Role).Where(x => string.CompareOrdinal(x, role) < 0 || (x == role && rang > 0)).Order(StringComparer.Ordinal))
                await EvenementsDeAsync(avant);
            // Les numeros de la ligne : le role seul pour une decision (RIG_DEV, MJUDS depuis 10/2025 : 608 editions de decision « Document interne », toutes ainsi).
            if (rang == 0)
            {
                // L'edition d'une decision s'enregistre comme celle d'un evenement : une ligne par destinataire, le document interne sans autre coche.
                if (e.Destinataires.FirstOrDefault(d => d.EstDocumentInterne) is { } interne && !e.Destinataires.Any(d => d.ParDefaut == "1")) interne.ParDefaut = "1";
                foreach (var une in EditionsEvenementV2.Decouper([e]).Where(une => !EditionsEvenementV2.ImprimeInutile(une)))
                {
                    var ecrite = await EditionsEvenementV2.EcrireParDestinataireAsync(geste, idDemande, demandes.Values.First(d => d.Id == idDemande).Numero, role, une, ct);
                    if (!deposees.TryGetValue(idDemande, out var ecrites)) deposees[idDemande] = ecrites = [];
                    ecrites.Add(ecrite);
                }
                continue;
            }
            var depot = await EditionsEvenementV2.DeposerAsync(geste, idDemande, e, ct);
            if (!deposees.TryGetValue(idDemande, out var liste)) deposees[idDemande] = liste = [];
            liste.Add(depot.Id);
        }
        foreach (var reste in demandes.Values.Select(d => d.Instance.Editions.Role).Order(StringComparer.Ordinal)) await EvenementsDeAsync(reste);
        foreach (var (idDemande, idEvenement) in edites)
            await geste.InsererAsync("v2.DOSSIER_DEMANDE", "DSSDM_ID_DSSDM", new Dictionary<string, object?>
            {
                ["DSSDM_ID_DMND"] = idDemande, ["DSSDM_CODE_SEQUENCEUR"] = EcransMain.EcritureCloture.SequenceurEvenement, ["DSSDM_VALEUR_SEQUENCEUR"] = idEvenement.ToString(CultureInfo.InvariantCulture),
            }, ct);
        foreach (var (idInstance, demande) in demandes)
            traces.Add(new TraceGeste("affaire", $"la demande {demande.Numero} du rôle {demande.Instance.Editions.Role}",
                demande.Id.ToString(CultureInfo.InvariantCulture), "a cree", null,
                new { Demande = demande.Numero, Processus = CodeProcessus, Editions = deposees.GetValueOrDefault(demande.Id) ?? [] }));

        var n = appels.Count;
        var message = (!saisir ? $"{n} affaire{(n > 1 ? "s" : "")} renvoyée{(n > 1 ? "s" : "")} ({code.Code})"
                       : code.Vide ? $"{n} affaire{(n > 1 ? "s" : "")}, sans code de résultat" : $"{n} affaire{(n > 1 ? "s" : "")}, résultat {code.Code}") + (libelleProchaine is null ? "" : $" à l'{libelleProchaine}");
        if (dejaAppelees.Count > 0)
            message += $" ; sans nouvel appel, déjà appelée{(dejaAppelees.Count > 1 ? "s" : "")} à une audience à venir : {string.Join(", ", dejaAppelees)}";
        if (saisiType.Length > 0)
            message += decisions == 0 ? " ; aucune décision ajoutée (déjà délibérées)"
                : $" ; {decisions} décision{(decisions > 1 ? "s" : "")} {saisiType} créée{(decisions > 1 ? "s" : "")}"
                  + (mesureLiee is null ? "" : $" avec sa mesure {mesureLiee}")
                  + (decisions < n ? $", {n - decisions} déjà délibérée{(n - decisions > 1 ? "s" : "")}" : "");
        if (calendriers.Count > 0) message += calendriers.Count == 1 ? " ; calendrier de procédure créé" : $" ; {calendriers.Count} calendriers de procédure créés";
        var placees = editions.Count + courriers;
        if (placees > 0)
            message += placees == 1 ? " ; 1 édition placée dans la file des éditions" : $" ; {placees} éditions placées dans la file des éditions";
        if (reponsesAvocats > 0)
            message += $" ; {reponsesAvocats} demande{(reponsesAvocats > 1 ? "s" : "")} de renvoi d'avocat traitée{(reponsesAvocats > 1 ? "s" : "")} (envoi éteint)";
        if (compteRenduFacture is not null) message += " ; " + compteRenduFacture;
        return IssueGeste.Ecrit(message + ".", [.. ids], [.. traces]);
    }

    /// <summary>Relie la decision neuve d'un delibere a rediger a l'appel ou l'affaire est mise en delibere, et au dernier appel de prononce de
    /// l'instance qu'aucune autre decision ne tient (DecisionJudiciaire.CalculProchainAppelAffairePrononce, DecisionJudiciaire.cs:1804-1828).</summary>
    private static Task<int> RelierDelibereAsync(GesteEnCours geste, Appel a, int idDecision, CancellationToken ct)
        => geste.EcrireAsync("""
            UPDATE v2.DECISION_JUDICIAIRE SET DCJDC_ID_APPAF_DELIBERER = @appel, DCJDC_ID_APPAF_PRONONCER = (
                SELECT TOP (1) aa.Id FROM pcol.AppelAffaire AS aa JOIN pcol.Audience AS au ON au.Id = aa.IdAudience
                LEFT JOIN v2.TYPE_CLASSEMENT AS tc ON tc.R_TYPECLASSE_VALEUR = aa.TypeClassement
                LEFT JOIN v2.CODE_PLUMITIF AS cp ON cp.R_CODEPLUMIT_VALEUR = aa.CodePlumitif
                WHERE aa.IdInstance = @instance AND (tc.R_TYPECLASSE_PRONONCE = 1 OR cp.R_CODEPLUMIT_PRONONCE = 1)
                  AND NOT EXISTS (SELECT 1 FROM v2.DECISION_JUDICIAIRE AS dj WHERE dj.DCJDC_ID_APPAF_PRONONCER = aa.Id)
                ORDER BY au.DateAudience DESC, au.Heure DESC, aa.HeureAppel DESC)
            WHERE DCJDC_ID_DCJDC = @d AND EXISTS (SELECT 1 FROM v2.TYPE_DECISION WHERE R_TYPEDECISI_VALEUR = DCJDC_TYPE_DECISION AND R_TYPEDECISI_DECISION_AVEC_REDACTION = 1)
            """, ct, new SqlParameter("@appel", a.Id), new SqlParameter("@instance", a.IdInstance), new SqlParameter("@d", idDecision));

    /// <summary>Le code du processus du renvoi en masse (PROC_MJUDS.Designer.cs:242), celui de ses demandes.</summary>
    internal const string CodeProcessus = "MJUDS";

    /// <summary>Le client de la facture tel que le message le nomme (FacturationV2.FactureInstance.Message) : l'abrege d'un client du
    /// greffe, sinon son nom ; « le nouveau client divers » s'il est a creer.</summary>
    private static string Destinataire(FacturationV2.ClientChoisi c)
    {
        var nom = string.Join(" ", new[] { c.Civilite is "PM" or "" ? "" : c.Civilite, c.Nom, c.Prenom ?? "" }.Where(x => x.Length > 0));
        return c.Id is null ? $"le nouveau client divers {nom}" : c.Abrege.Length > 0 ? $"le client {c.Abrege}" : nom;
    }

    // ------------------------------------------------------------------ LA FACTURATION EN MASSE (voir l'en-tete)

    /// <summary>
    /// Les controles de la facturation en masse, AVANT toute ecriture (PROC_MJUDS.DoVerifier, :826-880) : le reglage, le client saisi, le
    /// mode ; puis, affaire par affaire, son client, ses articles survenus et leur tarif. Rend null sans facture a faire (reglage inactif
    /// et « Facturation » vide, ou aucun mode), le refus d'un champ sinon.
    /// </summary>
    private static async Task<(List<FactureMasse>? Masse, IssueGeste? Refus)> PreparerMasseAsync(GesteEnCours geste, List<Appel> appels,
        Dictionary<int, InstanceRenvoi> instances, Dictionary<int, IReadOnlyList<EditionsEvenementV2.Evenement>> prevus, string mode, string client,
        CancellationToken ct)
    {
        if (await FacturationV2.ReglageAsync(geste, ReglageFacturationMasse, ct) != "1")
        {
            // IsFacturationMasse faux (PROC_MJUDS.cs:147-152) : « comportement historique, sans facturation » (:142-144).
            if (mode.Length > 0 || client.Length > 0)
                return (null, IssueGeste.Refuser(new ChampEnErreur(mode.Length > 0 ? ParametreFacturation : ParametreClient,
                    $"La facturation en masse n'est pas activée pour le greffe (réglage {ReglageFacturationMasse}) : RIG v2 renvoie ces affaires "
                    + $"ensemble sans facture. Renvoyez l'affaire seule pour la facturer, ou videz « {ParametreFacturation} » et « {ParametreClient} ».")));
            return (null, null);
        }
        if (client.Length > 0)
            return (null, IssueGeste.Refuser(new ChampEnErreur(ParametreClient, "En lot, chaque affaire est facturée au client de son affaire "
                + $"(facturation en masse de RIG v2) : videz « {ParametreClient} », ou renvoyez l'affaire seule pour choisir son client.")));
        var masse = new List<FactureMasse>();
        foreach (var a in appels.GroupBy(x => x.IdInstance).Select(g => g.First()))
        {
            var instance = instances[a.IdInstance];
            DateTime reference;
            await using (var r = await geste.LireAsync("SELECT INSTN_DATE_SAISINE_GREFFE FROM v2.INSTANCE WHERE INSTN_ID_INSTN = @i", ct,
                                                       new SqlParameter("@i", a.IdInstance)))
                reference = await r.ReadAsync(ct) && FormeLigne.DateDe(r, "INSTN_DATE_SAISINE_GREFFE") is { } saisine ? saisine : geste.Maintenant.Date;
            // Les articles des evenements SURVENUS (GenererLesArticlesParInstance, :1058-1064) : le premier prevu est le survenu du code.
            var articles = new List<FacturationV2.ArticleDemande>();
            if (prevus[a.Id] is [var survenu, ..])
            {
                var commentaire = (a.Role + " " + instance.NomCourant).Trim();
                var (lus, refusArticles) = await FacturationV2.ArticlesEvenementAsync(geste, a.IdInstance, survenu.Code, reference,
                    commentaire.Length > 255 ? commentaire[..255] : commentaire, ct);
                if (lus is null) return (null, IssueGeste.Refuser(IssueGeste.Ligne(a.Id.ToString(CultureInfo.InvariantCulture), refusArticles!)));
                articles.AddRange(lus);
            }
            var clientAffaire = instance.IdAffaire is { } affaire ? await ClientAffaireAsync(geste, affaire, ct) : null;
            var motif = clientAffaire is null ? "aucun client sur l'affaire"
                : !clientAffaire.Actif ? $"le client {clientAffaire.Designation} de l'affaire n'est pas actif"
                : articles.Count == 0 ? "aucun article à facturer pour l'événement du code"
                : await FacturationV2.MotifFactureInstanceAsync(geste, articles, clientAffaire.Choisi, reference, ct) is { } tarif ? $"facture non créée ({tarif})"
                : null;
            masse.Add(new FactureMasse(a, clientAffaire, articles, reference, motif));
        }
        // Le mode du lot, obligatoire des qu'un evenement survenu porte un article (_HasArticlesAFacturer, :68-83 ; :833-845).
        if (mode.Length == 0)
            return (null, masse.Any(m => m.Articles.Count > 0) ? IssueGeste.Refuser(new ChampEnErreur(ParametreFacturation, ModeNonChoisi)) : null);
        var facturees = masse.Where(m => m.Motif is null).ToList();
        if (facturees.Count > 0)
            geste.Calculer($"{(mode == Tarifer ? "Frais à tarifer prévus" : "Factures prévues")} : "
                           + string.Join(" ; ", facturees.Select(m => $"{m.Appel.Role} pour le client {m.Client!.Designation}, articles "
                               + string.Join(", ", m.Articles.Select(x => x.Quantite == 1 ? x.Code : $"{x.Code} x {x.Quantite}")))) + ".");
        return (masse, null);
    }

    /// <summary>Le client de l'affaire (AFFRE_ID_CLIEN) ; null sans client.</summary>
    private static async Task<ClientAffaire?> ClientAffaireAsync(GesteEnCours geste, int idAffaire, CancellationToken ct)
    {
        int idClient;
        await using (var r = await geste.LireAsync("SELECT AFFRE_ID_CLIEN FROM v2.AFFAIRE WHERE AFFRE_ID_AFFRE = @a", ct, new SqlParameter("@a", idAffaire)))
        {
            if (!await r.ReadAsync(ct) || r.IsDBNull(0)) return null;
            idClient = Convert.ToInt32(r.GetValue(0), CultureInfo.InvariantCulture);
        }
        return await ClientEditionAsync(geste, idClient, ct);
    }

    /// <summary>Le client <paramref name="idClient"/> tel que sa facture et son edition le lisent (voir <see cref="ClientAffaire"/>).</summary>
    private static async Task<ClientAffaire?> ClientEditionAsync(GesteEnCours geste, int idClient, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT RTRIM(c.Abrege) AS Abrege, RTRIM(c.Type) AS Type, ISNULL(RTRIM(c.Civilite), '') AS Civilite, RTRIM(c.Nom) AS Nom, RTRIM(c.Prenom) AS Prenom,
                   ISNULL(c.Statut, 'A') AS Statut, CONVERT(bit, ISNULL(c.EstComptePc, 0)) AS ComptePc, ISNULL(RTRIM(c.Email), '') AS Email,
                   (SELECT TOP (1) ISNULL(RTRIM(cv.LibelleAbrege), '') FROM ref.Civilite AS cv WHERE cv.Code = c.Civilite) AS AbregeEdit,
                   (SELECT TOP (1) a.IdAdresse FROM rec.ClientAdresse AS a WHERE a.IdClient = c.Id AND a.ParDefaut = 1 ORDER BY a.Id) AS IdAdresse
            FROM rec.Client AS c WHERE c.Id = @c
            """, ct, new SqlParameter("@c", idClient));
        if (!await r.ReadAsync(ct)) return null;
        string? Opt(string c) => FormeLigne.Texte(r, c) is { Length: > 0 } t ? t : null;
        var civilite = FormeLigne.Texte(r, "Civilite");
        var choisi = new FacturationV2.ClientChoisi(idClient, FormeLigne.Texte(r, "Abrege"), FormeLigne.Texte(r, "Type"), civilite, FormeLigne.Texte(r, "Nom"),
                                                    Opt("Prenom"), null, r["ComptePc"] is true);
        // Client.GetDesignation (Client.cs) : l'abrege d'edition de la civilite hors PM, le nom, le prenom.
        var designation = string.Join(" ", new[] { civilite is "" or "PM" ? null : Opt("AbregeEdit") ?? civilite, choisi.Nom, choisi.Prenom }
                                               .Where(x => !string.IsNullOrEmpty(x)));
        return new ClientAffaire(choisi, FormeLigne.Texte(r, "Statut") == "A", designation, FormeLigne.Texte(r, "Email"),
                                 r["IdAdresse"] is DBNull ? null : Convert.ToInt32(r["IdAdresse"], CultureInfo.InvariantCulture));
    }

    /// <summary>GRPAR_EDIT_FACT_COMPTE_PC du greffe (OPE_FACTU_GESTCOM.cs:1537-1546) : la facture au compte d'une PC s'imprime-t-elle ?</summary>
    private static async Task<bool> EditionFactureComptePcAsync(GesteEnCours geste, CancellationToken ct)
        => await RelancesRsurv.Scalaire(geste, "SELECT TOP (1) CONVERT(nvarchar(20), Valeur) FROM soc.ParametreGreffe WHERE Colonne = 'GRPAR_EDIT_FACT_COMPTE_PC'", ct)
            is string v && v.Trim() is "1" or "True" or "true";

    /// <summary>
    /// L'edition « Facture » de l'instance (OPE_FACTU_GESTCOM.GenererEditionFacture, :1555-1577) : le reglage LOT2_FACTURE (RIG_LOT_UN,
    /// libelle « Facture », son code CFE-CP), source INSTANCE = le numero source de l'instance, libelle source = son nom ; ses destinataires
    /// (DestinatairesEditionsLot2.listeEntites sans le document interne, SetDocumentInterneVisibility(false)) avec le client a facturer
    /// COCHE -- coche s'il y est deja (meme valeur et libelle), ajoute sinon : sa designation, son courriel, l'adresse par defaut (:1452-1515 ;
    /// GenererEditionFactureAffaire, PROC_MJUDS.cs:1095-1124) ; le code d'entite CODE_ENTITE_DESTINATION du reglage pour une affaire seule
    /// (:1447), aucun en masse. Null si le reglage n'est pas dans la base (RIG v2 journalise et n'edite rien, :1559-1560).
    /// </summary>
    private static async Task<EditionsEvenementV2.Edition?> EditionFactureAsync(GesteEnCours geste, InstanceRenvoi instance, ClientAffaire client,
        bool impression, bool avecCodeEntite, CancellationToken ct)
    {
        if (await EditionsV2.ParametreAsync(geste, ReglageEditionFacture, ct) is not { } parametre) return null;
        var parametres = (await EditionsEvenementV2.ReglageEditionAsync(geste, ReglageEditionFacture, ct))?.Parametres
                         ?? new SortedDictionary<string, string>(StringComparer.Ordinal);
        var destinataires = await EditionsEvenementV2.ListeAsync(geste, instance.Editions, new EditionsEvenementV2.Acteurs(true), ct);
        var valeur = client.Choisi.Id!.Value.ToString(CultureInfo.InvariantCulture);
        if (destinataires.FirstOrDefault(d => d.Valeur == valeur && d.Libelle == client.Designation) is { } present) present.ParDefaut = "1";
        else
            destinataires.Add(new EditionsEvenementV2.Destinataire
            {
                ParDefaut = "1", Code = avecCodeEntite ? parametres.GetValueOrDefault("CODE_ENTITE_DESTINATION", "") : "", Valeur = valeur,
                Libelle = client.Designation, Email = client.Email,
                Adresse = client.IdAdresse is { } a ? await EditionsEvenement.BlocAdresseAsync(geste, a, ct) : "",
            });
        var edition = new EditionsEvenementV2.Edition
        {
            Parametres = parametres, Destinataires = destinataires, Impression = impression, TypeGeneration = "RIG_LOT_UN",
            LibelleImpose = LibelleEditionFacture, LibelleSource = instance.NomCourant, Courriel = client.Email.Length > 0 ? client.Email : null,
        };
        edition.Colonnes["DMNED_GROUPAGE_AUTOMATIQUE"] = true;
        edition.Colonnes["DMNED_CODE_CFECP"] = parametre.Cfecp;
        edition.Colonnes["DMNED_CODE_ENTITE_SOURCE"] = "INSTANCE";
        edition.Colonnes["DMNED_VALEUR_ID_SOURCE"] = instance.Editions.NumeroSource;
        return edition;
    }

    /// <summary>L'instance telle que la demande et les editions du renvoi la lisent (et celles de la mise au point des chambres,
    /// EcrivainMiseAuPointChambres.cs).</summary>
    internal sealed record InstanceRenvoi(int? IdAffaire, string NomCourant, string RepGeneral, int? IdPc, int? IdPrevention,
                                         EditionsEvenementV2.Instance Editions);

    internal static async Task<InstanceRenvoi> LireInstanceAsync(GesteEnCours geste, int idInstance, CancellationToken ct)
    {
        var exterieure = await EditionsEvenement.OppositionExterieureAsync(geste, idInstance, ct);
        await using var r = await geste.LireAsync("""
            SELECT INSTN_NUM_ROLE, INSTN_ID_AFFRE, INSTN_NOM_COURANT, INSTN_NUM_REP_GENERAL, INSTN_ID_PRCLL, INSTN_ID_PREVE, INSTN_NUMERO_SOURCE,
                   INSTN_NATURE_AFFAIRE, INSTN_NAT_AFF_PART, INSTN_CODE_ACTE_PROCE
            FROM v2.INSTANCE WHERE INSTN_ID_INSTN = @i
            """, ct, new SqlParameter("@i", idInstance));
        await r.ReadAsync(ct);
        string? Texte(string c) => FormeLigne.Texte(r, c) is { Length: > 0 } t ? t : null;
        int? Id(string c) => r[c] is DBNull ? null : Convert.ToInt32(r[c], CultureInfo.InvariantCulture);
        return new InstanceRenvoi(Id("INSTN_ID_AFFRE"), FormeLigne.Texte(r, "INSTN_NOM_COURANT"), FormeLigne.Texte(r, "INSTN_NUM_REP_GENERAL"),
            Id("INSTN_ID_PRCLL"), Id("INSTN_ID_PREVE"),
            new EditionsEvenementV2.Instance(idInstance, FormeLigne.Texte(r, "INSTN_NUM_ROLE"), Texte("INSTN_NUMERO_SOURCE"),
                                             Texte("INSTN_NATURE_AFFAIRE"), Texte("INSTN_NAT_AFF_PART"), Texte("INSTN_CODE_ACTE_PROCE"))
                { Exterieure = exterieure, PcOuPrevention = Id("INSTN_ID_PRCLL") is not null || Id("INSTN_ID_PREVE") is not null });
    }

    /// <summary>Les decisions deja deliberees de l'appel (AppelAffaire.DecisionsJudiciairesDeliberés, AppelAffaire.cs:315-322 :
    /// DCJDC_ID_APPAF_DELIBERER = l'appel).</summary>
    private static async Task<int> DelibereesAsync(GesteEnCours geste, int idAppel, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT COUNT(*) FROM v2.DECISION_JUDICIAIRE WHERE DCJDC_ID_APPAF_DELIBERER = @a", ct,
                                                  new SqlParameter("@a", idAppel));
        await r.ReadAsync(ct);
        return r.GetInt32(0);
    }

    /// <summary>L'instance a-t-elle deja un appel a une audience a venir (« AUDNC_DATE &gt; DateTime.Today », PROC_MJUDS.cs:1180 et
    /// PROC_MPCS.cs:1234) ? Le jour vient du geste (<see cref="GesteEnCours.Maintenant"/>), jamais de GETDATE().</summary>
    internal static async Task<bool> AppelAVenirAsync(GesteEnCours geste, int idInstance, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT COUNT(*) FROM pcol.AppelAffaire AS aa JOIN pcol.Audience AS a ON a.Id = aa.IdAudience
            WHERE aa.IdInstance = @i AND a.DateAudience > @aujourdhui
            """, ct, new SqlParameter("@i", idInstance), new SqlParameter("@aujourdhui", geste.Maintenant.Date));
        await r.ReadAsync(ct);
        return r.GetInt32(0) > 0;
    }

    /// <summary>Les audiences (ou cabinets) du jour, de la chambre donnee s'il y en a une : id et libelle.</summary>
    internal static async Task<List<(int Id, string Libelle)>> AudiencesDuJourAsync(GesteEnCours geste, DateTime jour, bool audience, string? chambre,
                                                                                   CancellationToken ct)
    {
        var trouvees = new List<(int, string)>();
        await using var r = await geste.LireAsync($$"""
            SELECT a.Id AS Id, {{AudiencesV2.Libelle}} AS Libelle
            FROM pcol.Audience AS a {{AudiencesV2.Jointures}}
            WHERE a.DateAudience >= @jour AND a.DateAudience < DATEADD(day, 1, @jour) AND a.EstAudience = @audience
              AND (@chambre IS NULL OR a.Chambre = @chambre)
            ORDER BY a.Heure, a.Id
            """, ct, new SqlParameter("@jour", jour), new SqlParameter("@audience", audience),
            new SqlParameter("@chambre", (object?)chambre ?? DBNull.Value));
        while (await r.ReadAsync(ct)) trouvees.Add((Convert.ToInt32(r["Id"], CultureInfo.InvariantCulture), FormeLigne.Texte(r, "Libelle")));
        return trouvees;
    }

    /// <summary>Ajoute l'appel d'affaire du renvoi (AppelAffaire.CreateAppelAffaire, AppelAffaire.cs:675-702).</summary>
    private static async Task<TraceGeste> ProchainAppelAsync(GesteEnCours geste, Appel a, int idAudience, string libelle, string typeClassement,
                                                             CancellationToken ct)
    {
        int ordre;
        int? composition = null;
        await using (var r = await geste.LireAsync("""
            SELECT (SELECT COUNT(*) FROM pcol.AppelAffaire WHERE IdInstance = @instance) AS Appels,
                   (SELECT COUNT(*) FROM v2.COMPOSITION WHERE CMPST_ID_ADNC = @audience) AS Compositions,
                   (SELECT MIN(CMPST_ID_CMAUD) FROM v2.COMPOSITION WHERE CMPST_ID_ADNC = @audience) AS Composition
            """, ct, new SqlParameter("@instance", a.IdInstance), new SqlParameter("@audience", idAudience)))
        {
            await r.ReadAsync(ct);
            ordre = Convert.ToInt32(r["Appels"], CultureInfo.InvariantCulture) + 1;
            if (Convert.ToInt32(r["Compositions"], CultureInfo.InvariantCulture) == 1) composition = Convert.ToInt32(r["Composition"], CultureInfo.InvariantCulture);
        }
        return await InsererAppelAsync(geste, a.IdInstance, a.Role, ordre, idAudience, composition, typeClassement, libelle, ct);
    }

    /// <summary>Ecrit un appel d'affaire neuf a venir, etat de retour « A » : celui du renvoi (AppelAffaire.CreateAppelAffaire) et
    /// celui de la mise au point des chambres (PROC_MPCS.cs:285-290), chacun avec son numero d'ordre et sa composition.</summary>
    internal static async Task<TraceGeste> InsererAppelAsync(GesteEnCours geste, int idInstance, string role, int ordre, int idAudience,
                                                             int? composition, string typeClassement, string libelle, CancellationToken ct)
    {
        var id = await geste.InsererAsync("pcol.AppelAffaire", "Id", new Dictionary<string, object?>
        {
            ["IdInstance"] = idInstance, ["NumeroOrdre"] = (short)ordre, ["IdAudience"] = idAudience, ["IdComposition"] = composition,
            ["TypeClassement"] = typeClassement, ["EtatRetour"] = "A",
            ["EtatPreparation"] = "0",   // DEFAULT ((0)) de RIG_DEV (APPEL_AFFAIRE.sql), que la copie de dev ne porte pas
        }, ct);
        return new TraceGeste("affaire", $"l'appel du rôle {role} à l'{libelle}", id.ToString(CultureInfo.InvariantCulture), "a cree", null,
                              new { Instance = role, Audience = libelle, TypeClassement = typeClassement, NumOrdre = ordre });
    }

    // ------------------------------------------------------------------ LE RESULTAT D'UN APPEL

    /// <summary>Pose le resultat <paramref name="code"/> sur l'appel (code plumitif, etat de retour) et l'evenement du code, date de
    /// l'audience ; avec <paramref name="avecFutur"/> (le renvoi, PROC_MJUDS), aussi son evenement futur lie (EvenementsProcedureV2).</summary>
    private static async Task<(TraceGeste Trace, EvenementsProcedureV2.Ecrits? Evenement)> PoserResultatAsync(GesteEnCours geste, Appel a,
        CodePlumitif code, bool avecFutur, CancellationToken ct, bool avecPiece = true)
    {
        var etat = code.Prononce ? "P" : "M";
        await geste.EcrireAsync("UPDATE pcol.AppelAffaire SET CodePlumitif = @code, EtatRetour = @etat WHERE Id = @id", ct,
            new SqlParameter("@code", code.Code), new SqlParameter("@etat", etat), new SqlParameter("@id", a.Id));
        EvenementsProcedureV2.Ecrits? evenement = null;
        if (code.CodeEvePro is { } eve) evenement = await EvenementsProcedureV2.SurvenuAsync(geste, a.IdInstance, eve, a.DateAudience?.Date, avecFutur, ct);
        var avecNom = !avecPiece && (await EditionsV2.ColonnesAsync(geste, "v2.EVENEMENT_PROCEDURE", ct)).Contains("EVNPR_NOM_DEPOSANT_GED");
        if (evenement is not null && !avecPiece)
            foreach (var numeroSource in evenement.Evenements.Where(e => e.AvecPieceNumerisee).Select(e => e.NumeroSource))
                await geste.EcrireAsync($"""
                    UPDATE v2.EVENEMENT_PROCEDURE SET EVNPR_AVEC_PIECE_NUMERISE = 0, EVNPR_NATURE_DOC_GED = NULL, EVNPR_TYPE_DEPOSANT_GED = NULL{(avecNom ? ", EVNPR_NOM_DEPOSANT_GED = NULL" : "")}
                    WHERE EVNPR_ID_INSTN = @i AND EVNPR_NUMERO_SOURCE = @s
                    """, ct, new SqlParameter("@i", a.IdInstance), new SqlParameter("@s", numeroSource));
        return (new TraceGeste("affaire", $"l'appel du rôle {a.Role}", a.Id.ToString(CultureInfo.InvariantCulture), "a modifie",
            new { Resultat = a.CodePlumitif, EtatRetour = a.EtatRetour },
            new { Resultat = code.Code, EtatRetour = etat, Evenement = code.CodeEvePro, IdEvenement = evenement?.IdSurvenu,
                  EvenementFutur = evenement?.CodeFutur, IdEvenementFutur = evenement?.IdFutur }), evenement);
    }

    /// <summary>Les editions qu'un evenement du renvoi ou du resultat aura (le controle d'avant l'ecriture) : tous les destinataires de l'instance, avec le
    /// code-barre de sa piece numerisee si elle est gardee.</summary>
    private static async Task<EditionsEvenementV2.Calcul> EditionsEvenementAsync(GesteEnCours geste, EditionsEvenementV2.Instance instance,
        EditionsEvenementV2.Evenement eve, bool avecPiece, CancellationToken ct)
    {
        return await EditionsEvenementV2.CalculerAsync(geste, instance, eve with { AvecPieceNumerisee = false }, "le renvoi", ct,
            new EditionsEvenementV2.Acteurs(Parties: true, CodeBarre: avecPiece && eve.AvecPieceNumerisee));
    }

    private static async Task<int> DerniereEditionAsync(GesteEnCours geste, CancellationToken ct)
        => Convert.ToInt32(await RelancesRsurv.Scalaire(geste, "SELECT ISNULL(MAX(DMNED_ID_DMNED), 0) FROM v2.DEMANDE_EDITION", ct), CultureInfo.InvariantCulture);

    // ------------------------------------------------------------------ LECTURES

    private static async Task<Appel?> LireAppelAsync(GesteEnCours geste, string id, CancellationToken ct)
    {
        if (!int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var n)) return null;
        await using var r = await geste.LireAsync("""
            SELECT aa.Id, aa.IdInstance, i.INSTN_NUM_ROLE, i.INSTN_TYPE_INSTANCE, aa.CodePlumitif, aa.EtatRetour,
                   CONVERT(bit, ISNULL(tc.R_TYPECLASSE_PRONONCE, 0)) AS Prononce, a.Id AS IdAudience, a.DateAudience, a.Heure, a.Chambre,
                   CONVERT(bit, ISNULL(ch.AComposition, 0)) AS AvecCompo,
                   (SELECT COUNT(*) FROM v2.COMPOSITION AS c WHERE c.CMPST_ID_ADNC = a.Id) AS Compositions
            FROM pcol.AppelAffaire AS aa WITH (UPDLOCK, HOLDLOCK)
            JOIN pcol.Audience AS a ON a.Id = aa.IdAudience
            JOIN v2.INSTANCE AS i ON i.INSTN_ID_INSTN = aa.IdInstance
            LEFT JOIN v2.TYPE_CLASSEMENT AS tc ON tc.R_TYPECLASSE_VALEUR = aa.TypeClassement
            LEFT JOIN pcol.Chambre AS ch ON ch.Code = a.Chambre
            WHERE aa.Id = @id
            """, ct, new SqlParameter("@id", n));
        if (!await r.ReadAsync(ct)) return null;
        string? Opt(string c) => FormeLigne.Texte(r, c) is { Length: > 0 } s ? s : null;
        return new Appel(n, Convert.ToInt32(r["IdInstance"], CultureInfo.InvariantCulture), FormeLigne.Texte(r, "INSTN_NUM_ROLE"),
            FormeLigne.Texte(r, "INSTN_TYPE_INSTANCE"), Opt("CodePlumitif"), FormeLigne.Texte(r, "EtatRetour"), r["Prononce"] is true,
            Convert.ToInt32(r["IdAudience"], CultureInfo.InvariantCulture), FormeLigne.DateDe(r, "DateAudience"), Opt("Heure"), Opt("Chambre"),
            r["AvecCompo"] is true, Convert.ToInt32(r["Compositions"], CultureInfo.InvariantCulture));
    }

    internal static async Task<CodePlumitif?> LireCodeAsync(GesteEnCours geste, string code, CancellationToken ct, bool saisieSeulement = false)
    {
        // Les zones de « Saisir le résultat », NULL sur une base (de banc) qui ne les porte pas.
        var colonnes = await RelancesRsurv.ColonnesAsync(geste, "v2.CODE_PLUMITIF", ct);
        string C(string c) => colonnes.Contains(c) ? c : $"NULL AS {c}";
        await using var r = await geste.LireAsync($"""
            SELECT {C("R_CODEPLUMIT_TYPE_DECISION_CX")}, {C("R_CODEPLUMIT_TYPE_DECISION_PC")}, {C("R_CODEPLUMIT_TYPE_DECISION_REF")}, {C("R_CODEPLUMIT_DELAI_AUD_CAB")},
                   {C("R_CODEPLUMIT_TYPE_AUD_CAB")}, {C("R_CODEPLUMIT_CALENDRIER")},
                   R_CODEPLUMIT_VALEUR, R_CODEPLUMIT_PRONONCE, R_CODEPLUMIT_RENVOI, R_CODEPLUMIT_DELIBERE, R_CODEPLUMIT_DELIBERE_REPOUSSE,
                   R_CODEPLUMIT_CODE_EVE_PRO, R_CODEPLUMIT_AVEC_AUDIENCE,
                   R_CODEPLUMIT_TYPE_CLASSEMENT, R_CODEPLUMIT_CHAMBRE, R_CODEPLUMIT_UTILISABLE_SAISIE,
                   R_CODEPLUMIT_COMPATIBLE_CX, R_CODEPLUMIT_COMPATIBLE_PC, R_CODEPLUMIT_COMPATIBLE_REF, R_CODEPLUMIT_COMPATIBLE_JC,
                   R_CODEPLUMIT_COMPATIBLE_PRV, R_CODEPLUMIT_COMPATIBLE_OP
            FROM v2.CODE_PLUMITIF WHERE R_CODEPLUMIT_VALEUR = @c
            """, ct, new SqlParameter("@c", code));
        if (!await r.ReadAsync(ct)) return null;
        if (saisieSeulement && r["R_CODEPLUMIT_UTILISABLE_SAISIE"] is not true) return null;
        string? Opt(string c) => FormeLigne.Texte(r, c) is { Length: > 0 } s ? s : null;
        // EstCompatibleInstance (CODE_PLUMITIF.cs:76-97) : IP n'est jamais compatible, un type inconnu non plus.
        var compatibles = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (type, colonne) in new[] { ("CX", "R_CODEPLUMIT_COMPATIBLE_CX"), ("PC", "R_CODEPLUMIT_COMPATIBLE_PC"), ("REF", "R_CODEPLUMIT_COMPATIBLE_REF"),
                                                ("JC", "R_CODEPLUMIT_COMPATIBLE_JC"), ("PRV", "R_CODEPLUMIT_COMPATIBLE_PRV"), ("OP", "R_CODEPLUMIT_COMPATIBLE_OP") })
            if (r[colonne] is true) compatibles.Add(type);
        var prononce = r["R_CODEPLUMIT_PRONONCE"] is true;
        return new CodePlumitif(FormeLigne.Texte(r, "R_CODEPLUMIT_VALEUR"), prononce, r["R_CODEPLUMIT_RENVOI"] is true,
            prononce || r["R_CODEPLUMIT_DELIBERE"] is true || r["R_CODEPLUMIT_DELIBERE_REPOUSSE"] is true, Opt("R_CODEPLUMIT_CODE_EVE_PRO"), Opt("R_CODEPLUMIT_AVEC_AUDIENCE"), Opt("R_CODEPLUMIT_TYPE_CLASSEMENT"), Opt("R_CODEPLUMIT_CHAMBRE"), compatibles)
        {
            TypeAudience = Opt("R_CODEPLUMIT_TYPE_AUD_CAB"), Calendrier = Convert.ToString(r["R_CODEPLUMIT_CALENDRIER"], CultureInfo.InvariantCulture)?.Trim() is "1" or "True",
            Delibere = r["R_CODEPLUMIT_DELIBERE"] is true, Repousse = r["R_CODEPLUMIT_DELIBERE_REPOUSSE"] is true,
            TypesDecision = new[] { "CX", "PC", "REF" }.Select(t => (Type: t, Decision: Opt("R_CODEPLUMIT_TYPE_DECISION_" + t))).Where(x => x.Decision is not null)
                .ToDictionary(x => x.Type, x => x.Decision!, StringComparer.Ordinal),
            Semaines = int.TryParse(Opt("R_CODEPLUMIT_DELAI_AUD_CAB"), NumberStyles.None, CultureInfo.InvariantCulture, out var semaines) ? semaines : null,
        };
    }

    /// <summary>Le type d'instance traduit (Instance.TypeInstanceTraduite, Instance.cs:967-983).</summary>
    internal static string Traduit(string typeInstance) => typeInstance switch
    {
        "07" => "CX",
        "08" => "PC",
        "09" => "REF",
        "PR" => "PRV",
        "RP" => "OP",
        _ => typeInstance,
    };

    /// <summary>L'audience est-elle passee (IsAudiencePassee, OPE_LIST_APPEL_AFFAIRE.cs:1343-1349 ; ModeAudienceCabinet,
    /// AudienceCabinet.cs:410-426) : sa date et son heure sont avant maintenant, ou elle est d'aujourd'hui ou d'avant sans heure.</summary>
    private static bool Passee(Appel a, DateTime maintenant) => Passee(a.DateAudience, a.Heure, maintenant);

    internal static bool Passee(DateTime? dateAudience, string? heureAudience, DateTime maintenant)
    {
        if (dateAudience is not { } jour) return false;
        if (heureAudience is null || !TimeSpan.TryParse(heureAudience, CultureInfo.InvariantCulture, out var heure)) return jour.Date <= maintenant.Date;
        return jour.Date.Add(heure) <= maintenant;
    }
}
