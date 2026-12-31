namespace RigV3.Contrats.EcransMain;

// « Clôture » (PROC_CLOT, web/src/ecrans/EcranCloture.tsx), écran fait main lu dans la base du greffe (plan « RIG v3 100 %
// fonctionnel », lot 20, 27/11/2026 ; marche du lot 17). Le lecteur : Serveur/Socle/EcransMain/LectureCloture.cs.
// fix-ok: pas un correctif -- lot 22 du plan-f4fb097f (28/11/2026) : l'écart mesuré est l'en-tête « NON REPRIS » d'EcritureCloture.EnrolerAsync
// (une même audience pour toutes les PC, huissier de la grille refusé, pas de récapitulatif) ; retouches d'un même ajout (grille par
// liquidateur, huissier de la PC et du répertoire, huissier de la convocation relu).

/// <summary>L'adresse de la lecture : POST <see cref="RechercheCloture"/>, rend <see cref="AffairesClotureLues"/>.</summary>
public static class RoutesCloture
{
    public const string Affaires = "/ecrans-main/{greffe}/cloture";

    /// <summary>
    /// POST un geste (<c>RigV3.Contrats.EcransGeneres.GesteEcran</c>, Type = Agir, Ids = les PC cochées) : le mode « Courrier aux
    /// débiteurs » de RIG v2 (eModeCloture.COURRIER_DEBITEURS, OPE_SELECT_PC.cs:1761-1775) -- l'évènement survenu du réglage
    /// CLOT_EVE_PRO_INCITR sur chaque PC, sa demande et son courrier ; rend un <c>ResultatGeste</c> dont Ids = les demandes créées
    /// (422 : le refus de RIG v2). Écriture : Serveur/Socle/EcransMain/EcritureCloture.cs (lot 11 du plan du parcours complet).
    /// </summary>
    public const string CourrierDebiteurs = "/ecrans-main/{greffe}/cloture/courrier-debiteurs";

    /// <summary>La clé de la facturation dans les Valeurs du geste (« oui » : le bouton FACTURATION de RIG v2 enfoncé).</summary>
    public const string ChampFacturer = "Facturation";

    /// <summary>
    /// POST un geste (<c>GesteEcran</c>, Type = Creer, Ids = les PC cochées) : le mode « Enrôlement sur saisine d'office » de RIG v2
    /// (eModeCloture.ENROLEMENT_SUR_SAISINE_OFFICE, le mode que RIG v2 présélectionne depuis l'alerte : OPE_EXAMEN_CLOT.cs:57-59 ;
    /// traitements OPE_SELECT_PC.cs:1776-1899) -- par PC, une instance de clôture numérotée, sa demande « Enrôl sur SO », son appel à
    /// l'audience de la ligne de SON liquidateur, l'évènement de convocation et ses éditions (l'huissier de la PC, ou celui de la ligne
    /// s'il manque, en destinataire « HUI »), le 4CLO de la PC survenu ; puis le récapitulatif des enrôlements (CLOT_RECAP) dans la file.
    /// Valeurs : la GRILLE D'ENRÔLEMENT de RIG v2 (ultDGVEnrolement, OPE_SELECT_PC.cs:311-409), une ligne par liquidateur -- la clé
    /// <c>GesteEcran.Cle(liquidateur, champ)</c>, le liquidateur tel que la grille « Sélection PC » le nomme
    /// (<see cref="AffaireClotureLue.Liquidateurs"/>), et ses champs <see cref="ChampDateAudience"/>, <see cref="ChampHeureAudience"/>,
    /// <see cref="ChampClassement"/>, <see cref="ChampHeureAppel"/>, <see cref="ChampHuissier"/> ; et <see cref="ChampFacturer"/>, seul.
    /// Rend un <c>ResultatGeste</c> dont Ids = les instances créées (422 : le refus de RIG v2). Écriture :
    /// Serveur/Socle/EcransMain/EcritureCloture.cs (lots 11 et 22 du plan du parcours complet).
    /// </summary>
    public const string EnrolementSo = "/ecrans-main/{greffe}/cloture/enrolement-so";

    /// <summary>POST <see cref="RechercheCloture"/> : les instances de clôture enrôlées (<see cref="EnrolementsClotureLus"/>), l'onglet
    /// « Enrôlement / requête » de l'écran -- les colonnes de l'étape « Résultats » de RIG v2 (OPE_RESULTATS.cs:267-299).</summary>
    public const string Enrolements = "/ecrans-main/{greffe}/cloture/enrolements";

    /// <summary>
    /// POST <see cref="RechercheCloture"/> : les instances À IMPRIMER EN CONVOCATION (mode « Convocations à imprimer » de RIG v2,
    /// eModeCloture.CONVOCATIONS_TO_PRINT, OPE_RESULTATS.cs:546-600) : les instances sur requête (CLOT_CODE_AFFAIRE, CLOT_CODE_AFFAIRE_AV2006),
    /// enrôlées depuis la date de livraison (CLOT_DATE_LIV), sans évènement de convocation CLOT_EVE_PRO_CONV. Rend <see cref="EnrolementsClotureLus"/>.
    /// </summary>
    public const string ConvocationsAImprimer = "/ecrans-main/{greffe}/cloture/convocations-a-imprimer";

    /// <summary>
    /// POST un geste (<c>GesteEcran</c>, Type = Agir, Ids = les INSTANCES cochées dans <see cref="ConvocationsAImprimer"/>) : le mode
    /// « Convocations à imprimer » de RIG v2 (OPE_RESULTATS.cs:600-700, DoPreparerTableauEditionEtClientPourFacturation) : par instance, une demande
    /// « Impr. Convocs : <nom> » (processus CLOT), l'évènement de convocation CLOT_EVE_PRO_CONV survenu à la date d'enrôlement (avec son futur lié),
    /// et ses éditions dans la file. Rend un <c>ResultatGeste</c> dont Ids = les instances (422 : le refus de RIG v2). Écriture :
    /// Serveur/Socle/EcransMain/EcritureCloture.ConvoquerRequetesAsync.
    /// </summary>
    public const string ConvocationsRequete = "/ecrans-main/{greffe}/cloture/convocations-requete";

    /// <summary>POST un geste (<c>GesteEcran</c>, Type = Agir, Ids = les PC cochées) : le mode « Liste préparatoire à l'enrôlement » de RIG v2
    /// (LISTE_PREP_ENROLEMENT, OPE_SELECT_PC.cs:2099-2170) : une édition à imprimer par liquidateur (EcritureCloture.ListePreparatoireAsync).</summary>
    public const string ListePreparatoire = "/ecrans-main/{greffe}/cloture/liste-preparatoire";

    /// <summary>
    /// POST un geste (<c>GesteEcran</c>, Type = Creer, Ids = UNE procédure collective) : le mode « Enrôlement sur requête » de RIG v2
    /// (eModeCloture.ENROLEMENT_SUR_REQUETE, 2-3 Enrolement Requete\OPE_ENROLEMENT_REQUETE.cs : une requête saisie PC par PC, chacune validée et
    /// enregistrée seule, ValidationUnitaire :540-880). Le PAR LOT de l'écran envoie un geste par PC, chacun dans sa transaction : une PC refusée
    /// n'annule pas les autres et son refus nomme ses champs (clés « <see cref="SectionRequete"/> › champ », « <see cref="SectionAudience"/> ›
    /// champ », « Facturation › Articles »). Valeurs : <see cref="ChampSaisine"/>, <see cref="ChampDateActe"/>, <see cref="ChampActe"/>,
    /// <see cref="ChampNature"/>, <see cref="ChampDemandeur"/> ; l'audience facultative (<see cref="ChampDateAudience"/>, <see cref="ChampHeureAudience"/>,
    /// <see cref="ChampClassement"/>, <see cref="ChampHeureAppel"/>) ; <see cref="ChampFacturer"/> et les articles saisis. Rend un <c>ResultatGeste</c>
    /// dont Ids = l'instance créée (422 : le refus). Écriture : Serveur/Socle/EcransMain/EcritureCloture.EnrolerRequeteAsync (lot 36 du plan-0b5d53ce).
    /// </summary>
    public const string EnrolementRequete = "/ecrans-main/{greffe}/cloture/enrolement-requete";

    /// <summary>POST un geste (<c>GesteEcran</c>, Type = Agir, Ids = les instances que le lot de requêtes vient de créer) : le récapitulatif des
    /// enrôlements (CLOT_RECAP) que RIG v2 édite à la validation globale de ses requêtes (EditionsGlobales, OPE_ENROLEMENT_REQUETE.cs:1150-1160 ;
    /// OPE_SELECT_PC.RecapitulatifSaisine, :2350-2377). Écriture : EcritureCloture.RecapitulerRequetesAsync.</summary>
    public const string RecapitulatifRequetes = "/ecrans-main/{greffe}/cloture/recapitulatif-requetes";

    /// <summary>Les sections des champs d'une requête : l'instance (OPE_INSTANCE et les parties d'OPE_ENROLEMENT_REQUETE) et son appel
    /// (OPE_APP_AFFAIRE).</summary>
    public const string SectionRequete = "Requête", SectionAudience = "Audience";

    /// <summary>Les champs de l'instance d'une requête, aux libellés de l'étape « Instance » de RIG v2 (OPE_INSTANCE.Designer.cs : DateSaisine,
    /// ultDateActe, cboCodeActeProce, cboNatureAffaire, tous obligatoires) et le bouton « Demandeur » d'OPE_ENROLEMENT_REQUETE (ultDemandeur).</summary>
    public const string ChampSaisine = "Saisine tribunal", ChampDateActe = "Date de l'acte", ChampActe = "Acte de saisine", ChampNature = "Nature affaire",
                        ChampDemandeur = "Demandeur";

    /// <summary>La procédure collective d'une requête (la recherche de PC d'OPE_ENROLEMENT_REQUETE, OperationPCRecherche) : un Id du geste qui
    /// n'est pas un identifiant est lu comme le n° de PC ; inconnue ou bloquée, ce champ est rouge.</summary>
    public const string ChampPc = "Procédure collective";

    /// <summary>Les champs de la ligne du liquidateur dans la grille d'enrôlement de RIG v2 (colDateAudience, colHeureAudience,
    /// colTypeClassement, colHeureAppel : OPE_SELECT_PC.cs:345-397).</summary>
    public const string ChampDateAudience = "Date d'audience", ChampHeureAudience = "Heure d'audience", ChampClassement = "Type de classement",
                        ChampHeureAppel = "Heure d'appel";

    /// <summary>Le champ « Huissier si vide dans la liste du haut » de la ligne du liquidateur (colHuissier, OPE_SELECT_PC.cs:399-407 ;
    /// le nom que donne le message de RIG v2, :1717) : l'identifiant d'un huissier du répertoire (<see cref="HuissierRepertorie"/>), pris
    /// pour les PC du liquidateur qui n'en ont pas (:1926-1934).</summary>
    public const string ChampHuissier = "Huissier si vide dans la liste du haut";
}

/// <summary>
/// Les dates de la recherche de RIG v2 (ultDateDeb, ultDateFin d'OPE_SELECT_PC) : la limite de l'examen de clôture entre
/// <paramref name="Du"/> et <paramref name="Au"/>, ou avant <paramref name="Au"/> sans <paramref name="Du"/> ; sans
/// <paramref name="Au"/>, aucune borne (RIG v2 grise alors la recherche).
/// </summary>
public sealed record RechercheCloture(DateOnly? Du, DateOnly? Au);

/// <summary>
/// Une procédure collective à examiner pour la clôture (grille « Sélection PC » de RIG v2) : son numéro, le nom de l'affaire,
/// le dossier RCS, la limite de l'examen (l'évènement 4CLO futur), « au forfait » (PRCLL_FORFAIT_FACTURE : jamais facturée)
/// et ses liquidateurs en mission ; <paramref name="DernierCourrier"/>, la date du dernier évènement du courrier aux débiteurs
/// (réglage CLOT_EVE_PRO_INCITR : la colonne « Dernier courrier envoyé » de RIG v2, OPE_SELECT_PC.cs:678-682), null sans courrier ;
/// <paramref name="Huissier"/>, le premier huissier de la PC (colHuissier, :641-664 : INTERVENANT_PC « HUI »), vide sans huissier ;
/// <paramref name="Juges"/>, ses juges-commissaires en mission puis leurs suppléants (colonne « Juges commissaires »), vide sans juge.
/// </summary>
public sealed record AffaireClotureLue(int Id, string NumPc, string NomAffaire, string Dossier, DateTime? LimiteExamen,
                                       bool AuForfait, string Liquidateurs, DateTime? DernierCourrier = null, string Huissier = "",
                                       string[]? Juges = null);

/// <summary>Les procédures trouvées (au plus le plafond), par numéro de PC, et leur total ; <paramref name="Huissiers"/>, la liste du
/// champ « Huissier si vide dans la liste du haut » de la grille d'enrôlement.</summary>
public sealed record AffairesClotureLues(AffaireClotureLue[] Lignes, int Total, HuissierRepertorie[]? Huissiers = null);

/// <summary>Un huissier du répertoire du greffe (INTERVENANT_PC_REPER de profession « HUI » : la liste de colHuissier,
/// OPE_SELECT_PC.cs:407) : son identifiant et son nom de destinataire (IntervenantPCReper.NomDestinataire, IntervenantPCReper.cs:48-62).</summary>
public sealed record HuissierRepertorie(int Id, string Nom);

/// <summary>
/// Une instance de clôture enrôlée (étape « Résultats » de RIG v2, OPE_RESULTATS.cs:267-299) : son n° de rôle et de répertoire, la PC,
/// le premier demandeur et le premier défendeur (« [n] » devant s'il y en a plusieurs, :278), l'acte de saisine (son libellé), la date
/// d'enrôlement, l'audience de son premier appel (date, heure, chambre) et son type de classement et heure d'appel ; la date du dernier
/// évènement de convocation de l'instance (<paramref name="Convocation"/>, son code) ; la date à laquelle le 4CLO de la PC est survenu ;
/// <paramref name="HuissierConvocation"/>, l'huissier à qui une édition de cette convocation est adressée (destinataire « HUI »), vide sinon.
/// </summary>
public sealed record EnrolementClotureLu(int IdInstance, string NumRole, string NumRepGeneral, int IdPc, string NumPc, string Demandeur,
                                         string Defendeur, string ActeSaisine, DateTime? Enrolement, DateTime? Audience, string HeureAudience,
                                         string Chambre, string TypeClassement, string HeureAppel, string Convocation, DateTime? DateConvocation,
                                         DateTime? ExamenSurvenu, string HuissierConvocation = "");

/// <summary>Les instances de clôture enrôlées (au plus le plafond), les plus récentes d'abord, et leur total.</summary>
public sealed record EnrolementsClotureLus(EnrolementClotureLu[] Lignes, int Total);
