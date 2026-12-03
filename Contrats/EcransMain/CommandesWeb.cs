namespace RigV3.Contrats.EcransMain;

// « Commandes web » (PROC_COMMANDES_WEB, web/src/ecrans/EcranCommandesWeb.tsx) : les GESTES écrits dans la base du greffe, « Mettre en
// attente » et « Valider » une commande (plan « RIG v3 complet, mesuré par le banc du parcours complet », lot 7, 28/11/2026), « Rejeter »
// (lot 1 du plan « Commandes web : parité complète avec NéoRIG à jour », 03/12/2026 : RejetCommandesWeb.cs). La lecture
// est RoutesCommandesWeb.Commandes, la recherche du débiteur RoutesRequisitions.Entreprises (celle de « Réquisitions », REQUI de RIG v2) ;
// l'écriture : Serveur/Socle/EcransMain/EcritureCommandesWeb.cs, ses routes : ModuleCommandesWeb.cs.
// fix-ok: pas un correctif -- lot 1 du plan-d8defb72 ajoute la route Rejeter en trois retouches (route, en-tete, resume) ; cause de
// depart mesuree : Pont/EcranCommandesWebBase.cs refusait « Decider Rejeter » en base (SansEcriture), aucune route ne l'ecrivait.

/// <summary>Les adresses des gestes « Mettre en attente », « Valider » et « Rejeter ».</summary>
public static class RoutesTraitementCommandesWeb
{
    /// <summary>
    /// POST un geste (<c>RigV3.Contrats.EcransGeneres.GesteEcran</c>, Type = Decider, Ids = [l'identifiant de la commande]) : la
    /// commande passe « en attente » avec son motif facultatif (<see cref="ChampMotif"/>), comme
    /// TraiterCommandeWebService.MettreEnAttenteAsync de NéoRIG ; rend un <c>ResultatGeste</c> (422 : le refus).
    /// </summary>
    public const string MettreEnAttente = "/ecrans-main/{greffe}/commandes-web/mettre-en-attente";

    /// <summary>
    /// POST un geste (Type = Decider, Nom = « Valider », Ids = [l'identifiant de la commande]) : la commande est VALIDÉE sur le dossier
    /// RCS retenu au rapprochement (<see cref="ChampDossier"/>, son identifiant), comme TraiterCommandeWebService.ValiderAsync de
    /// NéoRIG, puis ses documents sont posés dans la file des éditions (<see cref="ChampTypes"/>, <see cref="ChampQuantite"/>,
    /// <see cref="ChampCertificats"/>) ; rend un <c>ResultatGeste</c> (422 : le refus), Ids = [la commande, le numéro de la demande
    /// de la validation].
    /// </summary>
    public const string Valider = "/ecrans-main/{greffe}/commandes-web/valider";

    /// <summary>
    /// POST un geste (Type = Decider, Nom = « Rejeter », Ids = [l'identifiant de la commande]) : la commande est REJETÉE avec son motif,
    /// obligatoire (<see cref="ChampMotif"/>), comme TraiterCommandeWebService.RejeterAsync de NéoRIG, puis Infogreffe en est prévenu par
    /// courriel (Serveur/Socle/EcransMain/RejetCommandesWeb.cs) ; rend un <c>ResultatGeste</c> (422 : le refus). Lot 1 du plan
    /// « Commandes web : parité complète avec NéoRIG à jour » (03/12/2026).
    /// </summary>
    public const string Rejeter = "/ecrans-main/{greffe}/commandes-web/rejeter";

    /// <summary>
    /// POST, sans corps : « Lancer l'automate », une passe de l'automate des commandes web sur ce greffe, tout de suite
    /// (Serveur/Socle/EcransMain/AutomateCommandesWeb.cs) ; rend un <c>ResultatGeste</c> dont le message en fait le bilan (422 :
    /// l'automate est éteint pour ce greffe, rien n'est fait). Lot 1 du plan « Commandes web : automate de traitement » (03/12/2026).
    /// </summary>
    public const string LancerAutomate = "/ecrans-main/{greffe}/commandes-web/lancer-automate";

    /// <summary>La clé du motif dans les Valeurs du geste.</summary>
    public const string ChampMotif = "Motif";

    /// <summary>La clé du dossier RCS retenu (son identifiant, <c>EntrepriseLue.Id</c>) dans les Valeurs de « Valider ».</summary>
    public const string ChampDossier = "Dossier";

    // CE QUE LA VALIDATION ÉDITE (lot 19 du plan « RIG v3 complet ») : le choix de l'agent, d'où le serveur compose les documents
    // (DocumentsValidation de NéoRIG). Sans aucune de ces clés, l'appelant ne décrit pas ce qu'il produit : la validation n'est pas
    // contrôlée sur ses documents et n'édite rien (TraiterCommandeWebService.ValiderAsync, paramètre « documents » nul).

    /// <summary>État d'endettement : les codes RIG (TYPE_INSCRIPTION) des types cochés, séparés par des virgules.</summary>
    public const string ChampTypes = "Types";

    /// <summary>État d'endettement : le nombre d'exemplaires de l'état.</summary>
    public const string ChampQuantite = "Quantite";

    /// <summary>Certificat de non-faillite : « NonFaillite=1;NonRcs=0;NonRsac=0 », la quantité de chaque certificat délivrable.</summary>
    public const string ChampCertificats = "Certificats";

    /// <summary>Certificat de non-faillite : « 1 » quand l'agent délivre le certificat de faillite à la place.</summary>
    public const string ChampCertificatDeFaillite = "CertificatDeFaillite";
}
