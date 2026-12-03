namespace RigV3.Contrats.Socle;

// LES EDITIONS EN ATTENTE D'UNE AFFAIRE, pour le panneau Éditions du bas de la vue du dossier (web/src/plan/Editions.tsx,
// Pont/PlanTravailEditions.cs). Plan « Panneau Éditions : lire les vraies éditions en attente de l'affaire, Valider les »
// (plan-8b84ee34, fil chef conv-2338), lot 1 : la LECTURE. Le lecteur, ses sources RIG v2 et le tableau phases × canaux :
// Serveur/Socle/EcransGeneres/LecteurEditionsAttente.cs ; la route : ModuleEditionsAttente.cs (même dossier).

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
}

/// <summary>
/// Les éditions en attente de l'affaire <paramref name="Numero"/> : <paramref name="Rattachee"/> faux quand la base du greffe n'a
/// aucun dossier RCS de ce numéro de gestion et de ce SIREN (<paramref name="Motif"/> dit pourquoi, aucune ligne) ; sinon ses demandes
/// d'édition en attente (au plus le plafond du lecteur, dans l'ordre des demandes puis des destinataires) et leur total.
/// </summary>
public sealed record EditionsAttenteLues(string Numero, bool Rattachee, EditionAttenteLue[] Lignes, int Total, string? Motif);

/// <summary>
/// Une demande d'édition en attente (une ligne de v2.DEMANDE_EDITION) : son identifiant (DMNED_ID_DMNED), sa demande (id, numéro DMD,
/// code du processus), son destinataire, le libellé du document, sa phase (code et libellé de RIG v2), son lot et son groupe
/// d'impression, puis ses quatre canaux. <paramref name="EnCours"/> : le service d'édition de RIG v2 la traite en ce moment (phase
/// CT, IT, GT, PT) -- rien n'y est modifiable.
/// </summary>
public sealed record EditionAttenteLue(int Id, int? IdDemande, string NumeroDemande, string Processus, DestinataireAttente Destinataire,
                                       string Document, string Phase, string LibellePhase, bool EnCours, string Lot, string Groupe,
                                       ImpressionAttente Impression, CanalAttente CoffreFort, CanalAttente Courriel,
                                       CanalAttente TribunalDigital);

/// <summary>Le destinataire tel que la demande d'édition le porte : désignation, bloc d'adresse, type de papier.</summary>
public sealed record DestinataireAttente(string Designation, string BlocAdresse, string TypePapier);

/// <summary>
/// L'impression : cochée (DMNED_IMPRESSION), le nombre d'exemplaires (null s'il n'est pas renseigné), l'imprimante qui servira (celle
/// du groupe d'impression quand l'édition y est déjà, sinon DMNED_IMPRIMANTE). <paramref name="Modifiable"/> vaut pour la case et les
/// exemplaires ; <paramref name="ImprimanteModifiable"/> pour l'imprimante et le lot, figés dès que l'édition est dans un groupe.
/// </summary>
public sealed record ImpressionAttente(bool Coche, int? Exemplaires, string Imprimante, bool Modifiable, bool ImprimanteModifiable);

/// <summary>
/// Un canal d'envoi : coché, sa cible (le nom du coffre-fort, les adresses de courriel, le SIREN du destinataire Tribunal digital --
/// à défaut son identifiant IDENUM), sa nature (nature du document au coffre DMNED_CODE_CFECP, nature Tribunal digital ; vide pour
/// le courriel) et si un changement y est encore pris en compte par la chaîne d'édition de RIG v2.
/// </summary>
public sealed record CanalAttente(bool Coche, string Cible, string Nature, bool Modifiable);
