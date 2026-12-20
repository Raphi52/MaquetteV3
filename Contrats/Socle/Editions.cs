namespace RigV3.Contrats.Socle;

// LE MOTEUR COMMUN DES DOCUMENTS (SED-001) ET LA PRODUCTION A LA VALIDATION (SED-002), lot 1 du plan-78e3a1ea (18/12/2026, fil chef conv-892).
// Le serveur : Serveur/Socle/Editions/MoteurEditions.cs (le seul chemin de production d'un document), ModuleEditions.cs (la route). Le panneau
// Editions de la vue du dossier (web/src/plan/Editions.tsx, Pont/PlanTravailEditions.cs) l'appelle apres « Envoyer ». Mode d'emploi pour les
// autres lots : docs/reconstruction/editions-moteur.md.

/// <summary>L'adresse de la production des documents d'un greffe.</summary>
public static class RoutesEditions
{
    /// <summary>
    /// POST, corps <see cref="DemandeProduction"/> : PRODUIRE le document de chaque edition demandee (v2.DEMANDE_EDITION) depuis la maquette
    /// Word du greffe et les donnees de l'edition -- son flux, ou celui que la V3 compose pour son entite source -- puis le ranger dans
    /// GED_RIG (DMNED_NUM_DOCUMENT_EDITION) en PDF. Rend un ResultatGeste (Contrats/EcransGeneres/GesteEcran.cs) : 200 Fait des qu'un document
    /// est produit, Editions = les documents produits (Produite, IdEdition : RoutesEcransGeneres.DocumentEdition les ouvre), Erreurs = une
    /// ligne par edition non produite (Id = son DMNED_ID_DMNED, le motif de RIG v2) ; 422 aucun document produit, rien d'ecrit ; 403 agent
    /// inconnu de la base du greffe ou sans la fonction <see cref="Fonction"/> (POOL_EDIT) ; 401 / 404 / 503 de la politique du socle.
    /// </summary>
    public const string Produire = "/socle/greffes/{greffe}/editions/produire";

    /// <summary>La fonction de RIG v2 qui ouvre la production : « Pool d'édition lot 2 » (POOL_EDIT), le processus qui gere les editions
    /// d'une demande (OPE_RESULTATS.cs:21 et :601, ouvert sur la demande choisie). Mesure sur la copie de RIG_DEV (18/12/2026) : 186 comptes
    /// la portent ; TABEDIT3 (« tableau lot3 »), qu'ouvre le moteur a la validation et non un droit, n'est donnee a aucun role.</summary>
    public const string Fonction = "POOL_EDIT";

    /// <summary>Au plus autant d'editions par appel (une validation en porte quelques-unes ; la file entiere passe par lots).</summary>
    public const int MaxParAppel = 200;

    /// <summary>L'adresse de <see cref="Produire"/> pour le greffe <paramref name="greffe"/>.</summary>
    public static string ProduirePour(string greffe) => Produire.Replace("{greffe}", Uri.EscapeDataString(greffe));
}

/// <summary>Les editions dont produire le document (<c>DMNED_ID_DMNED</c>), dans l'ordre ou l'agent les a choisies.</summary>
public sealed record DemandeProduction(int[] Ids);
