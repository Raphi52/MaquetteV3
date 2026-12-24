namespace RigV3Desktop;

// ============================================================
// LA BARRE D'ACTIONS DE LA VUE DU DOSSIER (plan « Vue du dossier = coeur des
// actions », lot 1, 20/11/2026). La page « Visualisation du dossier » devient le
// point de depart de ce qu'un agent de greffe fait sur une affaire : jusque-la,
// facturer, ecrire un courrier, annoncer au BODACC... obligeait a revenir a
// l'accueil et a rechercher l'affaire dans chaque ecran.
//
// Chaque action est rangee sous un VERBE et vise :
//   - soit un GESTE LOCAL, joue dans la page sans changer d'ecran (afficher le
//     Kbis, l'imprimer, imprimer l'arborescence, envoyer le dossier par mail,
//     copier le numero ou le SIREN) ;
//   - soit un ECRAN, ouvert dans un onglet « pour ce dossier »
//     (Pont/PlanTravailActions.cs) : l'onglet retient l'affaire et y ramene ;
//   - soit la FAMILLE des courriers (lot 9) : la barre la remplace par un bouton par
//     modele de courrier qui vaut pour l'affaire, qui produit le courrier dans la colonne
//     du document ; aucun modele, rien. Un dossier du greffe : les modeles que le serveur
//     propose et produit en PDF (TRA-013, lot 23 du plan-78e3a1ea, Pont/PlanTravailActions.cs) ;
//     une affaire de la demonstration : ceux de Metier/CourriersDivers.cs.
//     Elle ouvrait l'ecran PROC_COURRIER_DIVERS, le CATALOGUE des modeles : un ecran
//     de parametrage, qui reste au menu de l'accueil.
//
// Un ecran n'entre ici que s'il est REELLEMENT monte par l'aiguillage
// (web/src/plan/Aiguillage.tsx) : un code qui tomberait sur « ecran a venir »
// (EcranNonMaquette) ferait une action qui n'agit pas. tests/PlanTravailCheck
// le verifie sur le fichier.
//
// La TOUCHE est une lettre, unique parmi les actions qu'un meme type d'affaire
// montre (verifie par le meme banc), ou aucune : l'action se joue alors au clic ou
// par la palette. Encaissements n'en a plus (04/12/2026, conv-2368 : son E y
// emmenait sans qu'on le veuille). Les libelles des ecrans sont ceux de leur
// onglet : ce qu'on clique est ce que l'onglet affichera.
//
// L'action FREQUENTE d'un verbe (le Kbis, les factures, le courrier) reste un bouton
// quand la barre replie ce verbe en menu (lot 6, 20/11/2026) : a 1516 px, les cinq
// verbes de 004176 etaient des menus, deux clics pour le Kbis.
// ============================================================

/// <summary>Une action de la barre du dossier.</summary>
/// <param name="Code">Identifiant neutre remonte par la page (geste « actionDossier ») :
/// jamais un code d'ecran, la page n'en porte aucun (tests/NomMetierCheck).</param>
/// <param name="Verbe">Le groupe de la barre (<see cref="ActionsDossier.Verbes"/>).</param>
/// <param name="Touche">Sa lettre au clavier ; nulle : aucun raccourci, seulement le clic ou la palette.</param>
/// <param name="Ecran">Le code de l'ecran ouvert pour ce dossier ; nul pour un geste local.</param>
/// <param name="Types">Les types d'affaire qui la montrent (Dossier.Type : RCS, JUD).</param>
/// <param name="Detail">L'infobulle : ce que fait l'action.</param>
/// <param name="Frequente">L'action que son verbe garde en bouton quand il se replie en menu.</param>
public sealed record ActionDossier(string Code, string Verbe, string Libelle, char? Touche,
                                   string? Ecran, string[] Types, string Detail, bool Frequente = false)
{
    public bool EstLocale => Ecran is null;
}

public static class ActionsDossier
{
    public const string Delivrer = "Délivrer";
    public const string Enregistrer = "Enregistrer";
    public const string Facturer = "Facturer";
    public const string Ecrire = "Écrire";
    public const string Suivre = "Suivre";

    /// <summary>L'ordre des groupes dans la barre.</summary>
    public static readonly string[] Verbes = [Delivrer, Enregistrer, Facturer, Ecrire, Suivre];

    // Les gestes LOCAUX : leur code est le nom de l'action jouee par la session.
    public const string Kbis = "kbis";
    public const string ImprimerKbis = "imprimerKbis";
    public const string ImprimerArborescence = "imprimerArborescence";
    public const string EnvoyerDossier = "envoyerDossier";
    /// <summary>Copies : jouees par la PAGE (le presse-papiers est le sien), sans aller-retour au C#.</summary>
    public const string CopierNumero = "copierNumero";
    public const string CopierSiren = "copierSiren";

    /// <summary>La famille des courriers : jamais montree telle quelle, la barre la remplace par
    /// <see cref="DesCourriers"/>. Sa lettre lui est reservee : elle revient au premier modele.</summary>
    public const string Courriers = "courriers";
    /// <summary>Le code d'une action courrier : ce prefixe, puis le code du modele (« courrier:CD_NOTIF »).</summary>
    public const string PrefixeCourrier = "courrier:";

    /// <summary>Les etiquettes des parties d'une instance du greffe (TRA-014, lot 37 du plan-78e3a1ea) : <see cref="EtiquettesDesParties"/>.</summary>
    public const string EtiquettesInstance = "etiquettesInstance";

    private static readonly string[] Rcs = [DomaineGed.Rcs];
    private static readonly string[] Jud = [DomaineGed.Judiciaire];
    private static readonly string[] Tous = [DomaineGed.Rcs, DomaineGed.Judiciaire];

    public static readonly ActionDossier[] Catalogue =
    [
        // ---- Delivrer : ce qui sort du greffe vers le demandeur ----
        new(Kbis, Delivrer, "Kbis à jour", 'K', null, Tous,
            "Affiche le Kbis en vigueur dans la colonne du document", Frequente: true),
        new(ImprimerKbis, Delivrer, "Imprimer le Kbis", 'I', null, Tous,
            "Affiche le Kbis à jour et ouvre le choix de l'imprimante"),
        new(ImprimerArborescence, Delivrer, "Imprimer l'arborescence", 'P', null, Tous,
            "Imprime la liste des dossiers et des pièces de l'affaire"),
        new("requisitions", Delivrer, "Réquisitions - commande de documents", 'R', "PROC_REQUI", Rcs,
            "Commander des documents pour ce dossier (nouvel onglet)"),
        new("commandesWeb", Delivrer, "Commandes web", 'W', "PROC_COMMANDES_WEB", Rcs,
            "Traiter les commandes web reçues pour ce dossier (nouvel onglet)"),

        // ---- Enregistrer : ce qui entre au registre ou au role ----
        new("demandes", Enregistrer, "Demandes", 'D', "PROC_DEMANDE", Rcs,
            "Les demandes et formalités de ce dossier (nouvel onglet)"),
        new("depotsJudiciaires", Enregistrer, "Dépôts judiciaires", 'D', "PROC_DEPOTJUD", Jud,
            "Enregistrer un dépôt au tribunal pour cette affaire (nouvel onglet)"),
        new("bodacc", Enregistrer, "BODACC", 'B', "BODACC", Tous,
            "Les annonces BODACC de ce dossier (nouvel onglet)"),
        new("cloture", Enregistrer, "Clôture", 'O', "PROC_CLOT", Rcs,
            "Fermer une affaire terminée (nouvel onglet)"),
        new("archivage", Enregistrer, "Archivage / radiation", 'A', "PROC_ARCHIRAD", Rcs,
            "Archiver ou radier ce dossier (nouvel onglet)"),

        // ---- Facturer ----
        new("factures", Facturer, "Factures", 'F', "PROC_FACTURE", Tous,
            "Les factures de ce dossier (nouvel onglet)", Frequente: true),
        new("encaissements", Facturer, "Encaissements", null, "PROC_ENCAISS", Tous,
            "Les règlements de ce dossier (nouvel onglet)"),

        // ---- Ecrire ----
        // Un dossier RCS a aussi le sien : le courrier divers de PROC_COURRIER (COURRIER_DIV), que le serveur propose (lot 23 du
        // plan-78e3a1ea). La demonstration n'a aucun modele RCS : ses dossiers RCS n'en montrent toujours aucun.
        new(Courriers, Ecrire, "Courriers divers", 'C', null, Tous,
            "Les courriers types qui valent pour la nature de l'affaire", Frequente: true),
        new("redaction", Ecrire, "Rédaction d'une décision", 'R', "PROC_REDA", Jud,
            "Rédiger une décision pour cette affaire (nouvel onglet)"),
        new(EnvoyerDossier, Ecrire, "Envoyer le dossier par mail", 'M', null, Tous,
            "Envoie le dossier entier, toutes ses pièces, par courriel"),

        // ---- Suivre ----
        new(CopierNumero, Suivre, "Copier le n°", 'N', null, Tous,
            "Copie le numéro de l'affaire dans le presse-papiers"),
        new(CopierSiren, Suivre, "Copier le SIREN", 'S', null, Tous,
            "Copie le SIREN dans le presse-papiers"),
        new("consultationJudiciaire", Suivre, "Consultation judiciaire", 'J', "PROC_CJUD", Jud,
            "Consulter l'affaire au rôle (nouvel onglet)"),
        new("audiences", Suivre, "Audiences", 'U', "PROC_AUDIENCE", Jud,
            "Les audiences de cette affaire (nouvel onglet)"),
        new("gedJudiciaire", Suivre, "GED judiciaire", 'G', "PROC_GEDJUD", Jud,
            "Les documents judiciaires de cette affaire (nouvel onglet)"),
        new("verrous", Suivre, "Dossiers verrouillés", 'V', "PROC_VERROUS", Tous,
            "Qui tient ce dossier verrouillé (nouvel onglet)"),
        new("teletransmissions", Suivre, "Télétransmissions (EDI)", 'T', "PROC_TELETRANS", Rcs,
            "Les envois EDI de ce dossier (nouvel onglet)"),
    ];

    /// <summary>Les actions qu'un type d'affaire montre, dans l'ordre du catalogue.</summary>
    public static IEnumerable<ActionDossier> Pour(string type)
        => Catalogue.Where(a => a.Types.Contains(type));

    /// <summary>L'action qu'un verbe garde en BOUTON quand il se replie en menu : sa premiere
    /// action frequente ; un verbe d'une seule action, celle-la (un menu d'un item coute un clic
    /// pour rien) ; sinon aucune.</summary>
    public static ActionDossier? Principale(IReadOnlyList<ActionDossier> actionsDuVerbe)
        => actionsDuVerbe.FirstOrDefault(a => a.Frequente) ?? (actionsDuVerbe.Count == 1 ? actionsDuVerbe[0] : null);

    /// <summary>L'action de ce code, ou null.</summary>
    public static ActionDossier? DeCode(string code)
        => Catalogue.FirstOrDefault(a => a.Code == code);

    /// <summary>
    /// Les actions courrier d'une affaire, une par modele, a la place de la famille
    /// <see cref="Courriers"/>. Le premier modele prend la lettre de la famille (C), et sa
    /// place d'action frequente (<see cref="ActionDossier.Frequente"/>) ; les
    /// suivants, la premiere lettre de leur libelle qu'aucune autre action de l'affaire
    /// (<paramref name="prises"/>) ni un modele precedent ne porte, a defaut la premiere libre
    /// de l'alphabet (une affaire montre bien moins de 26 actions). Un modele que RIG V3 ne
    /// produit pas (<see cref="ModeleDeLaBarre.NonProduit"/>) le dit dans son infobulle.
    /// </summary>
    public static ActionDossier[] DesCourriers(IEnumerable<ModeleDeLaBarre> modeles, IEnumerable<char?> prises)
    {
        var famille = DeCode(Courriers)!;
        var lettres = prises.OfType<char>().ToHashSet();
        return modeles.Select((m, i) =>
        {
            var touche = $"{famille.Touche}{m.Libelle.ToUpperInvariant()}ABCDEFGHIJKLMNOPQRSTUVWXYZ"
                .First(c => char.IsAsciiLetterUpper(c) && !lettres.Contains(c));
            lettres.Add(touche);
            return new ActionDossier(PrefixeCourrier + m.Code, Ecrire, m.Libelle, touche, null, famille.Types,
                m.NonProduit is { } motif ? $"RIG V3 ne produit pas ce courrier : {motif}"
                                          : "Écrit ce courrier pour l'affaire et l'affiche dans la colonne du document",
                Frequente: i == 0 && famille.Frequente);
        }).ToArray();
    }

    /// <summary>
    /// « Étiquettes des parties » d'une instance du greffe (TRA-014, lot 37 du plan-78e3a1ea, 22/12/2026), a la suite de ses courriers : la
    /// planche d'etiquettes de RIG v2 (fonction JREG, « Editer registres et étiquettes du judiciaire », etat Crystal InstanceEtiquette sur la vue
    /// CR_SE_Etiquette : une etiquette par partie), produite par le serveur (RoutesCourriers.Etiquettes) et montree dans la colonne du document.
    /// Sa lettre : la premiere de « ETIQUETTES » qu'aucune action de l'affaire (<paramref name="prises"/>) ne porte, a defaut la premiere libre.
    /// </summary>
    public static ActionDossier EtiquettesDesParties(IEnumerable<char?> prises)
    {
        var lettres = prises.OfType<char>().ToHashSet();
        var touche = "ETIQUSABCDEFGHIJKLMNOPQRSTUVWXYZ".First(c => !lettres.Contains(c));
        return new ActionDossier(EtiquettesInstance, Ecrire, "Étiquettes des parties", touche, null, Jud,
            "Édite la planche d'étiquettes des parties de l'instance (une par partie) et l'affiche dans la colonne du document");
    }
}

/// <summary>Un modele de courrier propose par la barre : son code, son libelle, et ce qui empeche RIG V3 de le produire (null : il se produit).</summary>
public sealed record ModeleDeLaBarre(string Code, string Libelle, string? NonProduit = null);
