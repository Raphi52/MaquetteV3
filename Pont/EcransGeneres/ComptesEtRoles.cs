namespace RigV3Desktop.Pont.EcransGeneres;

// LES COMPTES DES AGENTS ET LEURS RÔLES (lot 26 du plan-30d57fd7, 01/01/2027). Source faisant foi : RIG v2 2026.6.6, Outils\Exe\Processus : PROC_UTILISATEUR (GESTUTIL) et PROC_ROLE (GESTROLE).
// Serveur : LecteurComptes.cs, EcrivainComptes.cs, LecteurRoles.cs, EcrivainRoles.cs ; les règles : Serveur/Socle/Comptes (ServiceComptes, ServiceRoles, PostesAgents).
// « Comptes des agents » reste dans MenuAccueil.Retires (retiré du menu le 03/12/2026 à la demande de l'utilisateur) : l'écran est prêt, et il a confirmé le 01/01/2027 qu'il reste hors du menu.
// Les lignes d'exemple sont fictives : la base du greffe les remplace quand le lecteur répond.
public sealed class DomaineComptesEtRoles : IDomaineEcrans
{
    public IEnumerable<DescripteurEcran> Ecrans() =>
    [
        new DescripteurEcran
        {
            Code = "PROC_UTILISATEUR", Titre = "Comptes des agents", Sujet = "agents",
            Forme = FormeEcran.Fiche, ParLot = false,
            Recherche = "Rechercher un agent : compte, prénom ou nom…",
            Criteres = ["Statut", "Comptes"],
            Valider = "Enregistrer", Gestes = ["Supprimer l'agent"],
            Confirmations = new Dictionary<string, string> { ["Supprimer l'agent"] = "Supprimer {lignes} ? Ses rôles partent avec lui." },
            Rang = 6,
            Etats = EtatsEcran.Trois("Sans rôle", "Désactivé", "Actif"),
            Groupes = ["Créer", "Agents du greffe", "Agents d'Amitel"],
            Sections =
            [
                Marche("Identité", "Le compte Windows s'écrit sans son domaine. Un agent désactivé n'ouvre plus RIG ; son nom reste sur ses gestes.", true,
                    Champ.Requis("Compte Windows"), Code("Civilité", "civilites").Requis(), Champ.Requis("Nom"), Champ.Requis("Prénom"), Code("Service", "services").Requis(),
                    Champ.Case("Désactivé"), Champ.Case("Agent d'Amitel"), "Dernière demande"),
                Marche("Rôles", "Ce que l'agent peut ouvrir. Sans rôle, RIG ne s'ouvre pas. Importer les rôles d'un autre agent remplace les siens à l'enregistrement.", false,
                    Code("Rôles de l'agent", "roles") with { Plusieurs = true }, Code("Importer les rôles de", "agentsARoles")),
                Marche("Postes", "Le matériel de l'agent, tenu dans sa fiche RIG v2 : il se lit et se change tant que les deux versions tournent ensemble.", false,
                    "Initiales", Code("Scanner par défaut", "scanners"), "Profil de numérisation", "Imprimante du RCS", "Imprimante du judiciaire", "Bac de sortie"),
            ],
            Lignes =
            [
                Ligne("Nouvel agent", "compte Windows, service et rôles", "Créer", "AFaire"),
                Ligne("Claire Martin", "cmartin · Registre du commerce · 6 rôles", "Agents du greffe", "Validee"),
                Ligne("Paul Bernard", "pbernard · Judiciaire · aucun rôle : RIG ne s'ouvre pas", "Agents du greffe", "AFaire"),
                Ligne("Sophie Leroy", "sleroy · Comptabilité · 3 rôles", "Agents du greffe", "Validee"),
                Ligne("Marc Petit", "mpetit · Judiciaire · 4 rôles · désactivé", "Agents du greffe", "EnCours"),
                Ligne("Assistance Amitel", "hotline · Exploitation · 12 rôles", "Agents d'Amitel", "Validee"),
            ],
        },
        new DescripteurEcran
        {
            Code = "PROC_ROLE", Titre = "Rôles et droits", Sujet = "rôles",
            Forme = FormeEcran.Fiche, ParLot = false,
            Recherche = "Rechercher un rôle…",
            Criteres = ["Écran ou fonction", "Agent"],
            Valider = "Enregistrer", Gestes = ["Supprimer le rôle"],
            Confirmations = new Dictionary<string, string> { ["Supprimer le rôle"] = "Supprimer {lignes} ? Les agents qui l'ont perdent ce qu'il ouvre." },
            Rang = 6,
            Etats = EtatsEcran.Trois("Sans agent", "Sans fonction", "Utilisé"),
            Groupes = ["Créer", "Rôles du greffe", "Rôles réservés"],
            Sections =
            [
                Marche("Rôle", "Le nom ne change plus une fois le rôle créé.", true,
                    Champ.Requis("Nom du rôle"), Champ.Requis("Libellé"), Champ.Case("Réservé à Amitel"), Champ.Case("Réservé aux administrateurs")),
                Marche("Ce que le rôle ouvre", "Les écrans et les fonctions que ce rôle donne à ses agents.", false, Code("Écrans et fonctions", "fonctions") with { Plusieurs = true }),
                Marche("Agents", "Les agents qui ont ce rôle. Le changement vaut à leur prochaine ouverture d'écran.", false, Code("Agents qui ont ce rôle", "agents") with { Plusieurs = true }),
            ],
            Lignes =
            [
                Ligne("Nouveau rôle", "ce qu'il ouvre et à qui", "Créer", "AFaire"),
                Ligne("ACCUEIL", "Accueil du public · 14 fonctions · 9 agents", "Rôles du greffe", "Validee"),
                Ligne("COMPTABILITE", "Facturation et encaissement · 38 fonctions · 3 agents", "Rôles du greffe", "Validee"),
                Ligne("STAGIAIRE", "Lecture du registre · 5 fonctions · aucun agent", "Rôles du greffe", "AFaire"),
                Ligne("ARCHIVES", "Service des archives · aucune fonction · 2 agents", "Rôles du greffe", "EnCours"),
                Ligne("EXPLOITATION", "Outils d'exploitation · 22 fonctions · 4 agents · réservé à Amitel", "Rôles réservés", "Validee"),
            ],
        },
    ];

    private static ChampEcran Code(string libelle, string liste) => Champ.Texte(libelle) with { ListeDeCodes = liste };
    private static MarcheEcran Marche(string titre, string consigne, bool obligatoire, params ChampEcran[] champs) => new(titre, consigne, obligatoire, champs);
    private static LigneEcran Ligne(string nom, string precisions, string groupe, string etat) => new(nom, precisions, groupe, etat, []);
}
