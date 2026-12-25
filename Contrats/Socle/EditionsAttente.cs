using System.Text.RegularExpressions;

namespace RigV3.Contrats.Socle;

// LES EDITIONS EN ATTENTE D'UNE AFFAIRE, pour le panneau Éditions du bas de la vue du dossier (web/src/plan/Editions.tsx,
// Pont/PlanTravailEditions.cs). Plan « Panneau Éditions : lire les vraies éditions en attente de l'affaire, Valider les »
// (plan-8b84ee34, fil chef conv-2338), lot 1 : la LECTURE. Le lecteur, ses sources RIG v2 et le tableau phases × canaux :
// Serveur/Socle/EcransGeneres/LecteurEditionsAttente.cs ; la route : ModuleEditionsAttente.cs (même dossier). Lot 2 : l'ÉCRITURE
// des changements (RoutesEditionsAttente.Enregistrer, EcrivainEditionsAttente.cs). Plan « Éditions : ajouter et supprimer un destinataire »
// (plan-b3b4f134, fil chef conv-2375), lot 2 : la lecture rend aussi les destinataires et les documents qu'on peut ajouter, et pour chaque
// édition si elle peut être retirée (DestinataireProposable, DocumentProposable, EditionAttenteLue.Supprimable). Lot 3 : l'écriture porte
// aussi les AJOUTS et les SUPPRESSIONS de destinataires (ChangementsEditionsAttente.Ajouts / Suppressions, AjoutEditionAttente).
// Plan « Panneau Éditions : proposition 5 » (plan-b3a40c25), lot 3 : le MODE D'ENVOI postal de l'impression (Simple · LR · LRAR) est lu
// (ImpressionAttente.ModeEnvoi), et ne se change pas sur une édition déjà en file (ModeEnvoiEdition.Fige, ChangementEditionAttente.ModeEnvoi).
// fix-ok: pas un correctif -- trois ajouts du lot 2 du plan-b3b4f134 (cet en-tête, EditionsAttenteLues et ses deux records, EditionAttenteLue).

/// <summary>L'adresse de la lecture des éditions en attente d'une affaire.</summary>
public static class RoutesEditionsAttente
{
    /// <summary>
    /// GET <c>?numero=&lt;numéro de gestion&gt;&amp;siren=&lt;SIREN&gt;</c> : les demandes d'édition EN ATTENTE (pas encore émises) du
    /// dossier RCS de ce numéro de gestion ET de ce SIREN dans la base du greffe (<see cref="EditionsAttenteLues"/>). Un dossier que la
    /// base ne porte pas sous ce numéro et ce SIREN -- une affaire de démonstration -- n'est rattaché à rien : 200, Rattachee = faux,
    /// aucune ligne, le motif. L'agent doit être admis dans le greffe (401 / 403 / 404 / 503 de la politique, sans repli).
    /// </summary>
    public const string Editions = "/socle/greffes/{greffe}/editions-attente";

    /// <summary>L'adresse de <see cref="Editions"/> pour l'affaire <paramref name="numero"/> au SIREN <paramref name="siren"/>
    /// (espaces admis, « 109 678 235 » comme à l'écran).</summary>
    public static string Pour(string greffe, string numero, string? siren)
        => Editions.Replace("{greffe}", Uri.EscapeDataString(greffe))
           + "?numero=" + Uri.EscapeDataString(numero) + "&siren=" + Uri.EscapeDataString(siren ?? "");

    /// <summary>
    /// POST, corps <see cref="ChangementsEditionsAttente"/> (lot 2 du plan-8b84ee34) : ENREGISTRER les changements du panneau Éditions sur
    /// des demandes d'édition en attente de l'affaire -- mise à jour des seules colonnes changées -- et, dans le même envoi (plan-b3b4f134
    /// lot 3), les destinataires AJOUTÉS (une demande d'édition créée par ajout) et RETIRÉS (sa demande d'édition supprimée)
    /// (Serveur/Socle/EcransGeneres/EcrivainEditionsAttente.cs, ses contrôles et ses sources RIG v2). Une seule transaction : rend un
    /// ResultatGeste (Contrats/EcransGeneres/GesteEcran.cs) : 200 Fait, tracé au journal des gestes (Ids : les éditions changées, créées
    /// puis retirées) ; 422 refusé, RIEN d'écrit, chaque faute dans Erreurs (Id = l'id de l'édition changée ou retirée, ou
    /// <see cref="AjoutEditionAttente.IdErreur"/> pour un ajout ; Champ = la colonne du panneau, <see cref="ColonnesEditionAttente"/>, vide
    /// pour l'édition entière) ; 403 agent inconnu de la base du greffe ; 401 / 404 / 503 comme la lecture.
    /// </summary>
    public const string Enregistrer = Editions;

    /// <summary>L'adresse de <see cref="Enregistrer"/> pour le greffe <paramref name="greffe"/>.</summary>
    public static string EnregistrerPour(string greffe) => Enregistrer.Replace("{greffe}", Uri.EscapeDataString(greffe));
}

/// <summary>Les colonnes du panneau Éditions (web/src/plan/Editions.tsx) que nomme une erreur de l'écriture (ChampEnErreur.Champ).</summary>
public static class ColonnesEditionAttente
{
    public const string Impression = "Impression", CoffreFort = "Coffre-fort", Courriel = "Courriel", TribunalDigital = "Tribunal digital";
}

/// <summary>
/// L'ADRESSE DE COURRIEL d'une édition, jugée par la même règle à l'écran (Pont/PlanTravailEditions.cs, ErreursEditions et l'envoi)
/// et au serveur (Serveur/Socle/EcransGeneres/EcrivainEditionsAttente.cs). La règle est RegEx.Email de RIG v2
/// (RigTools\TOOLS\RegEx.cs:17-19 : une adresse simple, ou nommée « Nom &lt;adresse&gt; »), sensible à la casse comme
/// RegEx.IsMatch (:61-68), appliquée à chaque adresse séparée par « ; » comme OPE_TAB_LOT3.cs:645-647. Avant elle, l'adresse est
/// nettoyée (<see cref="Nettoyer"/>) : RIG v2 refusait « a@x.fr; b@y.fr » sur l'espace, et « a@x.fr; » sur l'adresse vide.
/// </summary>
// fix-ok: cause mesuree (conv-2444, 10/12/2026) -- l'ecran jugeait avec sa propre expression, plus large, le serveur avec celle de RIG v2
// sans nettoyage : « a@x.fr; b@y.fr » et « a@x.fr; » passaient a l'ecran puis etaient refusees a l'envoi, « Greffe <a@x.fr> » l'inverse.
public static partial class AdresseCourriel
{
    // RIG.TOOLS.RegEx._EmailSimple, tel quel.
    private const string Simple = @"([a-zA-Z0-9]+(([\.\-_+][a-zA-Z0-9]+)+)?)@(([a-zA-Z0-9]+[\.\-_])+[a-zA-Z]+)";

    [GeneratedRegex("^" + Simple + "$|^[^;<]*<" + Simple + ">$", RegexOptions.CultureInvariant)]
    private static partial Regex Email();

    /// <summary>Les adresses séparées par « ; », chacune sans ses espaces autour, sans adresse vide :
    /// « a@x.fr ; b@y.fr; » devient « a@x.fr;b@y.fr », « ; » devient « ».</summary>
    public static string Nettoyer(string? adresses)
        => string.Join(";", (adresses ?? "").Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries));

    /// <summary>La première adresse que RIG v2 refuse, une fois nettoyée (le message la cite : « Le courriel (x) n'est pas correct. ») ;
    /// null si toutes passent ou s'il n'y en a aucune.</summary>
    public static string? PremiereFausse(string? adresses)
        => Nettoyer(adresses).Split(';', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault(a => !Email().IsMatch(a));
}

/// <summary>Les changements de l'agent sur les éditions en attente de l'affaire <paramref name="Numero"/> au SIREN <paramref name="Siren"/>
/// (le rattachement de <see cref="RoutesEditionsAttente.Editions"/>) : une entrée par édition changée ; <paramref name="Ajouts"/>, les
/// destinataires ajoutés, dans l'ordre du tableau (plan-b3b4f134 lot 3) ; <paramref name="Suppressions"/>, les éditions retirées
/// (<see cref="EditionAttenteLue.Id"/>, celles que la lecture dit <see cref="EditionAttenteLue.Supprimable"/>).</summary>
public sealed record ChangementsEditionsAttente(string Numero, string? Siren, ChangementEditionAttente[] Changements,
                                                AjoutEditionAttente[]? Ajouts = null, int[]? Suppressions = null);

/// <summary>
/// Un destinataire ajouté : <paramref name="Destinataire"/> est un <see cref="DestinataireProposable.Id"/> de la lecture ;
/// <paramref name="Modele"/> l'édition en attente de l'affaire (<see cref="EditionAttenteLue.Id"/>) sur laquelle la nouvelle est faite,
/// comme la ligne choisie dans le tableau des éditions de RIG v2 : sa demande, sa source et ses réglages d'impression ;
/// <paramref name="Document"/> un <see cref="DocumentProposable.Code"/> de la même source, ou null pour le document du modèle
/// (« Ajouter un destinataire pour cette édition »). Refusé si ce destinataire a déjà ce document.
/// </summary>
public sealed record AjoutEditionAttente(string Destinataire, int Modele, string? Document = null)
{
    /// <summary>L'Id d'une erreur sur l'ajout de rang <paramref name="rang"/> (0 = le premier de <see cref="ChangementsEditionsAttente.Ajouts"/>).</summary>
    public static string IdErreur(int rang) => "ajout:" + rang.ToString(System.Globalization.CultureInfo.InvariantCulture);
}

/// <summary>
/// Ce qui change sur l'édition <paramref name="Id"/> (<see cref="EditionAttenteLue.Id"/>) ; null = inchangé. Impression : la case et le
/// nombre d'exemplaires (plus de 0), l'imprimante et le lot (la file différée ; vide = émission directe). Coffre-fort, courriel : la case
/// et sa cible (nom du coffre, adresses séparées par « ; »). <paramref name="ModeleCourriel"/> : le modèle de courriel choisi, un
/// <see cref="ModeleCourrielEdition.Type"/> des modèles du greffe (vide : aucun). Tribunal digital : la case, et
/// <paramref name="NatureTribunal"/>, la nature du document pour le portail (une <see cref="NatureTribunalDigital.Valeur"/>) ; cochée, le serveur demande
/// d'abord à l'annuaire si le destinataire y a un compte (EditionTribunalDigital.cs). <paramref name="ModeEnvoi"/> (plan-b3a40c25 lot 3) : le
/// mode d'envoi postal, « simple », « lr » ou « lrar » ; celui que la lecture rend (<see cref="ImpressionAttente.ModeEnvoi"/>) n'est pas un
/// changement, un autre est refusé (<see cref="ModeEnvoiEdition.Fige"/>).
/// </summary>
public sealed record ChangementEditionAttente(int Id, bool? Impression = null, int? Exemplaires = null, string? Imprimante = null,
                                              string? Lot = null, bool? CoffreFort = null, string? NomCoffreFort = null, bool? Courriel = null,
                                              string? AdresseCourriel = null, bool? TribunalDigital = null, string? ModeleCourriel = null,
                                              string? ModeEnvoi = null, string? NatureTribunal = null);

/// <summary>
/// LE MODE D'ENVOI POSTAL d'une édition en attente (plan-b3a40c25 lot 3) : RIG v2 le pose à la création de l'édition et ne le change jamais
/// sur une édition déjà en file (les sources : en-tête de Serveur/Socle/EcransGeneres/EcrivainEditionsAttente.cs, MODE D'ENVOI).
/// <see cref="Fige"/> est le motif, le même mot pour mot au refus de l'écriture et sur le choix Simple · LR · LRAR figé du panneau
/// (Pont/PlanTravailEditions.cs).
/// </summary>
public static class ModeEnvoiEdition
{
    public const string Fige = "Le mode d'envoi (Simple, LR, LRAR) ne se change pas sur une édition déjà en file : "
                               + "RIG v2 le pose à la création de l'édition.";
}

/// <summary>
/// Les éditions en attente de l'affaire <paramref name="Numero"/> : <paramref name="Rattachee"/> faux quand la base du greffe n'a
/// aucun dossier RCS de ce numéro de gestion et de ce SIREN (<paramref name="Motif"/> dit pourquoi, aucune ligne) ; sinon ses demandes
/// d'édition en attente (au plus le plafond du lecteur, dans l'ordre des demandes puis des destinataires) et leur total.
/// <paramref name="Imprimantes"/> (affaire rattachée seulement) : les imprimantes que le tableau des éditions de RIG v2 propose et accepte
/// pour le greffe, que le panneau propose dans son menu « Ajouter une imprimante » (LecteurEditionsAttente.ImprimantesAsync, ses sources) ;
/// null d'un serveur qui ne les lit pas encore. <paramref name="CoffresForts"/> (idem) : les coffres-forts que le greffe connaît, menu
/// « Ajouter un coffre-fort » (LecteurEditionsAttente.CoffresFortsAsync). <paramref name="DestinatairesProposables"/> (idem, plan-b3b4f134
/// lot 2) : les destinataires qu'on peut AJOUTER, ceux des demandes de l'affaire puis les destinataires institutionnels, comme le choix
/// d'un destinataire du tableau des éditions de RIG v2 (LecteurEditionsAttente.DestinatairesProposablesAsync). <paramref name="DocumentsProposables"/>
/// (idem) : les documents qu'on peut leur envoyer (LecteurEditionsAttente.DocumentsProposablesAsync). <paramref name="ImprimantesEcartees"/>
/// (idem, demande du 09/12/2026) : les imprimantes du greffe que <paramref name="Imprimantes"/> ne propose pas, avec la raison, que le menu
/// montre en rouge sans les laisser choisir ; null d'un serveur qui ne les lit pas encore. <paramref name="ModelesCourriel"/> (idem, demande
/// du 10/12/2026) : les modèles de courriel que le tableau des éditions de RIG v2 propose (LecteurEditionsAttente.ModelesCourrielAsync),
/// la liste « modèle » de la colonne Courriel ; null d'un serveur qui ne les lit pas encore. <paramref name="NaturesTribunal"/> (lot 29 du
/// plan-9ec7f16d) : les natures de document du Tribunal digital, la liste de sa colonne ; null : l'annuaire n'est pas branché, la case reste figée.
/// </summary>
public sealed record EditionsAttenteLues(string Numero, bool Rattachee, EditionAttenteLue[] Lignes, int Total, string? Motif,
                                         string[]? Imprimantes = null, CoffreFortGreffe[]? CoffresForts = null,
                                         DestinataireProposable[]? DestinatairesProposables = null, DocumentProposable[]? DocumentsProposables = null,
                                         ImprimanteEcartee[]? ImprimantesEcartees = null, ModeleCourrielEdition[]? ModelesCourriel = null,
                                         NatureTribunalDigital[]? NaturesTribunal = null);

/// <summary>Une nature de document du Tribunal digital (v2.TRIBUNAL_DIGITAL_NATURE_DOC) : son code et son libellé.</summary>
public sealed record NatureTribunalDigital(string Valeur, string Libelle);

/// <summary>Destiner une édition au Tribunal digital : pourquoi la case est figée quand l'annuaire des comptes n'est pas branché (EditionsAttenteLues.NaturesTribunal null).</summary>
public static class TribunalDigitalEdition
{
    public const string SansAnnuaire = "L'annuaire du Tribunal digital n'est pas branché pour ce greffe : une édition ne peut pas y être destinée.";
}

/// <summary>Un modèle de courriel du greffe (v2.EMAIL_MODEL) : son type (EMAILMOD_TYPE, ce que l'édition porte en DMNED_EMAIL_TYPE et
/// que le batch d'envoi relit) et son libellé d'écran (EMAILMOD_LIBELLE_ECRAN, vide s'il n'en a pas).</summary>
public sealed record ModeleCourrielEdition(string Type, string Libelle);

/// <summary>Une imprimante que le greffe déclare mais que le panneau ne propose pas à cet agent : son nom et pourquoi, au mot près du
/// message affiché (désactivée, réservée aux postes Amitel : LecteurEditionsAttente.ImprimantesAsync).</summary>
public sealed record ImprimanteEcartee(string Nom, string Motif);

/// <summary>
/// Un destinataire qu'on peut ajouter, avec ce qu'il faut pour créer son édition : <paramref name="Id"/> le désigne d'une lecture à
/// l'autre (« DOCUMENT_INTERNE », « DEMANDE_EDITION_&lt;id de l'édition qui le porte&gt; », « DESTINATAIRE_INSTITUTIONNEL_&lt;DTINS_CODE&gt; ») ;
/// <paramref name="Institutionnel"/> : de v2.DESTINATAIRE_INSTITUTIONNEL (la seconde liste de RIG v2), sinon d'une demande de l'affaire ;
/// <paramref name="Type"/> : le type du destinataire institutionnel (DTINS_TYPE ; vide pour les autres) ; <paramref name="CodeEntite"/> et
/// <paramref name="ValeurId"/> : ce que l'édition portera en DMNED_CODE_ENTITE_DESTINATAIRE et DMNED_VALEUR_ID_DESTINATAIRE.
/// </summary>
public sealed record DestinataireProposable(string Id, bool Institutionnel, string Designation, string BlocAdresse, string Courriel,
                                            string NomCoffre, string Type, string CodeEntite, string ValeurId);

/// <summary>Un document qu'on peut envoyer : le code du paramètre d'édition (PRMED_CODE, ce que crée l'édition), son libellé et l'entité
/// source qu'il attend (PRMED_CODE_ENTITE_SOURCE, « DOSSIER_RCS »).</summary>
public sealed record DocumentProposable(string Code, string Libelle, string Source);

/// <summary>Un coffre-fort que le greffe connaît : son nom (celui que porte DMNED_NOM_COFFRE_FORT, « 3801_GRENOBLE_DDFIP ») et ses
/// <paramref name="Titulaires"/>, les destinataires qui le désignent (un coffre en sert souvent plusieurs : la DDFIP et le Trésor).</summary>
public sealed record CoffreFortGreffe(string Nom, string[] Titulaires);

/// <summary>
/// Une demande d'édition en attente (une ligne de v2.DEMANDE_EDITION) : son identifiant (DMNED_ID_DMNED), sa demande (id, numéro DMD,
/// code du processus), son destinataire, le libellé du document, sa phase (code et libellé de RIG v2), son lot et son groupe
/// d'impression, puis ses quatre canaux. <paramref name="EnCours"/> : le service d'édition de RIG v2 la traite en ce moment (phase
/// CT, IT, GT, PT) -- rien n'y est modifiable. <paramref name="Supprimable"/> (plan-b3b4f134 lot 2) : on peut la retirer (son destinataire
/// pour ce document) ; sinon <paramref name="MotifNonSupprimable"/> dit pourquoi, au mot près de RIG v2 quand c'est un refus de RIG v2
/// (DemandeEdition.IsEditionSupprimable, règles en tête de LecteurEditionsAttente.cs). Faux d'un serveur qui ne le lit pas encore.
/// </summary>
public sealed record EditionAttenteLue(int Id, int? IdDemande, string NumeroDemande, string Processus, DestinataireAttente Destinataire,
                                       string Document, string Phase, string LibellePhase, bool EnCours, string Lot, string Groupe,
                                       ImpressionAttente Impression, CanalAttente CoffreFort, CanalAttente Courriel,
                                       CanalAttente TribunalDigital, bool Supprimable = false, string? MotifNonSupprimable = null);

/// <summary>Le destinataire tel que la demande d'édition le porte : désignation, bloc d'adresse, type de papier.</summary>
public sealed record DestinataireAttente(string Designation, string BlocAdresse, string TypePapier);

/// <summary>
/// L'impression : cochée (DMNED_IMPRESSION), le nombre d'exemplaires (null s'il n'est pas renseigné), l'imprimante qui servira (celle
/// du groupe d'impression quand l'édition y est déjà, sinon DMNED_IMPRIMANTE). <paramref name="Modifiable"/> vaut pour la case et les
/// exemplaires ; <paramref name="ImprimanteModifiable"/> pour l'imprimante et le lot, figés dès que l'édition est dans un groupe.
/// <paramref name="ModeEnvoi"/> (plan-b3a40c25 lot 3) : le mode d'envoi postal, « simple », « lr » ou « lrar », traduit du masque
/// DMNED_MODE_ENVOI de RIG v2 (LecteurEditionsAttente.ModeEnvoi) ; il ne se change pas ici (<see cref="ModeEnvoiEdition.Fige"/>).
/// </summary>
public sealed record ImpressionAttente(bool Coche, int? Exemplaires, string Imprimante, bool Modifiable, bool ImprimanteModifiable,
                                       string ModeEnvoi = "simple");

/// <summary>
/// Un canal d'envoi : coché, sa cible (le nom du coffre-fort, les adresses de courriel, le SIREN du destinataire Tribunal digital --
/// à défaut son identifiant IDENUM), sa nature (nature du document au coffre DMNED_CODE_CFECP, nature Tribunal digital ; pour le
/// courriel, le type de message, son modèle DMNED_EMAIL_TYPE) et si un changement y est encore pris en compte par la chaîne d'édition
/// de RIG v2.
/// </summary>
public sealed record CanalAttente(bool Coche, string Cible, string Nature, bool Modifiable);
