namespace RigV3.Contrats.EcransMain;

// « Commandes web » (PROC_COMMANDES_WEB, web/src/ecrans/EcranCommandesWeb.tsx) : les GESTES écrits dans la base du greffe, « Mettre en
// attente » et « Valider » une commande (plan « RIG v3 complet, mesuré par le banc du parcours complet », lot 7, 28/11/2026), « Rejeter »
// (lot 1 du plan « Commandes web : parité complète avec NéoRIG à jour », 03/12/2026 : RejetCommandesWeb.cs). La lecture
// est RoutesCommandesWeb.Commandes, la recherche du débiteur RoutesRequisitions.Entreprises (celle de « Réquisitions », REQUI de RIG v2) ;
// l'écriture : Serveur/Socle/EcransMain/EcritureCommandesWeb.cs, ses routes : ModuleCommandesWeb.cs.
// fix-ok: pas un correctif -- lot 1 du plan-d8defb72 ajoute la route Rejeter en trois retouches (route, en-tete, resume) ; cause de
// depart mesuree : Pont/EcranCommandesWebBase.cs refusait « Decider Rejeter » en base (SansEcriture), aucune route ne l'ecrivait.

/// <summary>Les adresses des gestes « Mettre en attente », « Valider », « Rejeter » et « Créer le non-inscrit ».</summary>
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
    /// POST, sans corps : « Lancer l'automate », une passe de l'automate des commandes web sur ce greffe
    /// (Serveur/Socle/EcransMain/AutomateCommandesWeb.cs). La route RÉPOND AUSSITÔT, sans attendre la passe (elle dure 0,2 s par
    /// commande : 150 commandes dépassent le délai d'attente de l'application) : elle la lance sur le serveur, où la requête ne
    /// l'annule pas, et rend <see cref="EtatAutomateLu"/> (<c>Lancee</c> : faux quand une passe était déjà en cours sur ce greffe --
    /// jamais deux à la fois). Son bilan se lit ensuite par <see cref="Automate"/>. 422 et un <c>ResultatGeste</c> : l'automate est
    /// éteint pour ce greffe, rien n'est fait. Lot 1 du plan « Commandes web : automate de traitement » (03/12/2026), rendue asynchrone
    /// au lot 2.
    /// </summary>
    public const string LancerAutomate = "/ecrans-main/{greffe}/commandes-web/lancer-automate";

    /// <summary>GET : l'état de l'automate sur ce greffe (<see cref="EtatAutomateLu"/>) -- une passe en cours, et le bilan de la
    /// dernière finie depuis le démarrage du serveur. L'écran le relit pendant la passe qu'il a lancée.</summary>
    public const string Automate = "/ecrans-main/{greffe}/commandes-web/automate";

    /// <summary>Le code du réglage du greffe qui allume l'automate (soc.Reglage) : il se lit et s'écrit par les routes des réglages du
    /// greffe (<c>RoutesGreffes.Reglage</c>), qui le montrent même sans ligne, à sa valeur par défaut. Son libellé et ce défaut sont
    /// déclarés avec les autres réglages propres à la V3 (Serveur/Socle/Greffes/ReglagesV3.cs) ; le code est ici pour que l'écran,
    /// qui ne voit que les contrats, nomme le même réglage.</summary>
    public const string ReglageAutomate = "AUTOMATE_COMMANDES_WEB";

    /// <summary>La valeur de <see cref="ReglageAutomate"/> qui allume l'automate ; toute autre valeur, ou son absence, l'éteint.</summary>
    public const string AutomateAllume = "1";

    /// <summary>La valeur que pose l'interrupteur de l'écran pour l'éteindre.</summary>
    public const string AutomateEteint = "0";

    /// <summary>La clé du motif dans les Valeurs du geste.</summary>
    public const string ChampMotif = "Motif";

    /// <summary>La clé du dossier RCS retenu (son identifiant, <c>EntrepriseLue.Id</c>) dans les Valeurs de « Valider ».</summary>
    public const string ChampDossier = "Dossier";

    /// <summary>À la place de <see cref="ChampDossier"/>, la clé du NON-INSCRIT retenu (NON_INSCRIT.NINSC_ID_NINSC, <c>EntrepriseLue.Id</c>
    /// d'une ligne <c>NonInscrit</c>) dans les Valeurs de « Valider » (CibleRattachement.NonInscrit de NéoRIG).</summary>
    public const string ChampNonInscrit = "NonInscrit";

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

    /// <summary>
    /// POST un geste (<c>GesteEcran</c>, Type = Creer, Ids = [l'identifiant de la commande]) : « Créer le non-inscrit » d'une commande sans
    /// débiteur, comme CreerNonInscritService.CreerAsync de NéoRIG -- son SIREN, sa dénomination et l'adresse de l'entreprise de son flux
    /// (<c>CommandeWebLue.AdresseEntreprise</c>, jamais la livraison). Un non-inscrit qui porte déjà ce SIREN est REPRIS, rien n'est écrit ;
    /// sinon il est créé (Serveur/Socle/EcransMain/CreationNonInscritCommandesWeb.cs). Déclenché par l'agent, après confirmation : l'automate
    /// ne crée rien. Rend un <c>ResultatGeste</c> dont les Ids se lisent par <see cref="NonInscritCree.Lire"/> ; 422 et le message de NéoRIG :
    /// le refus, rien n'est écrit. Lot 2 du plan « Commandes web : encart « Que faire ? » épuré et création du non-inscrit » (18/12/2026).
    /// </summary>
    public const string CreerNonInscrit = "/ecrans-main/{greffe}/commandes-web/creer-non-inscrit";

    /// <summary>
    /// POST <see cref="PreparationCommandesWeb"/> : ce que l'AUTOMATE FERAIT de ces commandes, SANS RIEN ÉCRIRE -- la même préparation que sa
    /// passe (Serveur/Socle/EcransMain/AutomateCommandesWeb.cs, PreparerAsync : rapprochement direct unique, choix par défaut de l'écran, règle
    /// qui ferme Valider de Metier/EscalierCommande.cs), avec à la place du rapprochement direct les dossiers que l'agent a choisis. Ne lit pas
    /// le réglage de l'automate et ne note rien au journal. Rend <see cref="CommandesPreparees"/> : quand rien ne manque, les Valeurs du geste
    /// <see cref="Valider"/> que l'agent enverra lui-même. Jarvitel (Pont/OutilsJarvitelCommandesWeb.cs) s'en sert ; lot 2 du plan « Jarvitel
    /// agit dans RIG » (18/12/2026).
    /// </summary>
    public const string Preparer = "/ecrans-main/{greffe}/commandes-web/preparer";
}

/// <summary>Les commandes à préparer (leurs identifiants) et les dossiers choisis par l'agent pour certaines d'entre elles.</summary>
public sealed record PreparationCommandesWeb(int[] Commandes, RattachementCommandeWeb[]? Rattachements = null);

/// <summary>Le dossier choisi pour une commande : un dossier RCS (son identifiant, <c>EntrepriseLue.Id</c>) ou un non-inscrit.</summary>
public sealed record RattachementCommandeWeb(int Commande, int Dossier, bool NonInscrit = false);

/// <summary>Une marche de l'escalier qui ferme Valider (Débiteur ou Dossier concerné, le choix, Édition) et ce qui lui manque, mot pour mot ;
/// <paramref name="Manque"/> nul quand elle est faite.</summary>
public sealed record MarcheValider(string Nom, string? Manque);

/// <summary>
/// Une commande préparée comme l'automate la traiterait : sa famille (libellé de l'écran), le nombre de dossiers du rapprochement
/// (<paramref name="Candidats"/> : 0, 1, ou plusieurs ; 1 pour un dossier choisi), le dossier retenu (<paramref name="Dossier"/>, nul sans
/// rattachement unique), <paramref name="Choisi"/> : retenu par l'agent et non par le rapprochement direct ; les codes RIG des types cochés
/// (<paramref name="Types"/>, état d'endettement), les documents délivrés (hors lettre d'accompagnement), ceux qui partent AUSSI par mail
/// (<paramref name="Envois"/>) ; <paramref name="Manque"/> : ce qui ferme Valider, mot pour mot (nul : elle se valide), et ses
/// <paramref name="Marches"/> ; <paramref name="Valeurs"/> : quand rien ne manque, les valeurs du geste Valider.
/// </summary>
public sealed record CommandePreparee(int Commande, string Reference, string Famille, int Candidats, EntrepriseLue? Dossier, bool Choisi,
                                      string[] Types, string[] Documents, EnvoiDocument[] Envois, string? Manque, MarcheValider[] Marches,
                                      Dictionary<string, string>? Valeurs)
{
    public DecisionCommandeWebLue? Decision { get; init; }
}

/// <summary>Les commandes préparées, dans l'ordre demandé, et l'imprimante où leurs documents partent au courrier (nulle : la file du greffe
/// ou l'émission immédiate décide).</summary>
public sealed record CommandesPreparees(CommandePreparee[] Commandes, string? Imprimante);

/// <summary>
/// Ce que « Créer le non-inscrit » rend (NonInscritCree de NéoRIG, src\RIG.Application\Rcs\CommandesWeb\Contracts) : l'identifiant du
/// non-inscrit (NON_INSCRIT.NINSC_ID_NINSC, la clé que « Valider » attend dans <see cref="RoutesTraitementCommandesWeb.ChampNonInscrit"/>), son
/// numéro (NINSC_NUM_NON_INSCRIT), <paramref name="Repris"/> : il portait déjà ce SIREN, rien n'a été écrit ; <paramref name="PersonneMoraleSupposee"/> :
/// créé sans SIREN, il est enregistré comme personne morale, à vérifier. Porté par les Ids du <c>ResultatGeste</c> (<see cref="EnIds"/>).
/// </summary>
public sealed record NonInscritCree(int Id, string Numero, bool Repris, bool PersonneMoraleSupposee)
{
    private const string MotRepris = "repris", MotCree = "cree", MotPersonneMorale = "personne-morale-supposee";

    /// <summary>Le refus de NéoRIG sans adresse de l'entreprise (RegleCreationNonInscrit.cs:32-34) : le serveur le rend, l'écran le met en
    /// bulle sur « Créer le non-inscrit… », qu'il désactive (lot 3 du plan-0bad6f9f, Pont/EcranCommandesWebPropositions.cs).</summary>
    public const string AdresseRequise = "La commande ne porte pas d'adresse d'entreprise : le non-inscrit ne peut pas être créé.";

    // Les messages de NéoRIG après « Créer NI », au mot près (Libelles.resx:581-592, ActionsNonInscritRapprochement.MessageDeCreation
    // :182-187) : le serveur les rend (Serveur/Socle/EcransMain/CreationNonInscritCommandesWeb.cs), l'écran les dit
    // (Pont/EcranCommandesWebPropositions.cs, MessageCreation). Sans numéro : il se lit dans la ligne du dossier retenu.

    /// <summary>Rapprochement_NonInscritCree, sa première phrase : la seconde nomme « Sélectionner le NI », un bouton que la V3 n'a pas.</summary>
    public const string MessageCree = "Non-inscrit créé.";

    /// <summary>Rapprochement_NonInscritSelectionne : ce que NéoRIG dit quand le non-inscrit créé est retenu ; l'écran de la V3 le retient
    /// seul après « Créer ».</summary>
    public const string MessageCible = "Le non-inscrit créé est la cible du rattachement.";

    /// <summary>Rapprochement_NonInscritRepris, sa première phrase : un non-inscrit portait déjà ce SIREN.</summary>
    public const string MessageRepris = "Non-inscrit déjà connu pour ce SIREN : il est repris, rien n'a été créé.";

    /// <summary>Rapprochement_NonInscritCreePmSupposee : ce que NéoRIG ajoute quand le non-inscrit est créé sans SIREN (Libelles.resx:585).</summary>
    public const string PersonneMoraleSupposeeAVerifier = "Sans SIREN, le non-inscrit est enregistré comme personne morale : vérifiez ce point.";

    /// <summary>Les Ids du résultat : [identifiant, numéro, « repris » ou « cree », « personne-morale-supposee » ou vide].</summary>
    public string[] EnIds() => [Id.ToString(System.Globalization.CultureInfo.InvariantCulture), Numero, Repris ? MotRepris : MotCree,
                                PersonneMoraleSupposee ? MotPersonneMorale : ""];

    /// <summary>Le non-inscrit que les Ids d'un geste fait portent (<see cref="EnIds"/>) ; null pour un refus ou d'autres Ids.</summary>
    public static NonInscritCree? Lire(IReadOnlyList<string>? ids)
        => ids is [var id, var numero, var sorte, var pm] && sorte is MotRepris or MotCree
           && int.TryParse(id, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var n)
            ? new NonInscritCree(n, numero, sorte == MotRepris, pm == MotPersonneMorale)
            : null;
}
