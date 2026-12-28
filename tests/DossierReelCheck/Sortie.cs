using System.Text.Json;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;
using RigV3Desktop;
using RigV3Desktop.Pont;

// « IMPRIMER » ET « ENVOYER PAR MAIL » DEPUIS LA PAGE D'UN DOSSIER DU GREFFE (24/12/2026, conv-3132) : ce que la fenêtre propose, ce qui part au serveur, ce que la page
// dit de sa réponse (Pont/DossierDuGreffeSortie.cs). Le faux serveur garde chaque demande reçue. Ce que le vrai en fait : tests/SortiePiecesCheck ; la fenêtre
// elle-même : web/src/plan/SortiePieces.test.tsx.
//
// CE QUI REND CE BANC ROUGE : une pièce du ruban qui n'est pas celle envoyée au serveur ; une pièce sans fichier qui part quand même ; un refus qui ferme la fenêtre ou
// perd la saisie ; la fenêtre simulée de la démonstration sur un vrai dossier.
internal static partial class Programme
{
    private static void JouerLaSortie()
    {
        const string Numero = "2022B00004";
        AffairesOuvertes.Oublier();
        var serveur = new ServeurDePieces { EnPanne = false };
        var client = new ClientServeur(new Uri("http://faux-serveur/"), serveur);
        var plan = new SessionPlanTravail(null, null) { BaseDuGreffe = () => (client, Greffe) };
        plan.Initialiser();
        void Agir(string geste, object? valeur = null) => plan.Agir(geste, Valeur(valeur));
        void Attendre() => plan.SortieDesPieces.GetAwaiter().GetResult();
        DossierVue D() => plan.Vue().Dossier!;
        SortiePiecesVue? Fenetre() => plan.Vue().SortiePieces;
        string Id(string libelle)
        {
            static IEnumerable<LigneArbreVue> Tout(LigneArbreVue l) => l.Enfants.SelectMany(Tout).Prepend(l);
            // Le classeur ne rend que ce qui est ouvert.
            Agir("arbreDeplier");
            Agir("arbreRubriques", new { domaine = D().Arbre.Enfants[0].Id, ouvrir = true });
            return Tout(D().Arbre).First(l => l.Texte == libelle).Id;
        }
        void Ouvrir(string piece)
        {
            Agir("historiqueOuvrir", Id(piece));
            plan.LectureDuDocument.GetAwaiter().GetResult();
        }
        JsonElement Recu(string route) => serveur.Sorties.Last(s => s.Route == RoutesEcransMain.Pour(route, Greffe)).Demande;
        static string[] Pieces(JsonElement d) => [.. d.GetProperty("pieces").EnumerateArray().Select(p => $"{p.GetProperty("libelle").GetString()}:{p.GetProperty("edition")}")];

        // ---- Le ruban : une pièce qui a un fichier sort, les autres disent pourquoi non.
        Agir("ouvrirNumero", Numero);
        plan.LectureDuDossier.GetAwaiter().GetResult();
        Ouvrir("Facture du dépôt");
        Exiger(D().Ruban is { SurElement: true, Element: { Titre: "Facture du dépôt", Refus: { Imprimer: null, EnvoiMail: null } } } && D().Apercu!.Apercu!.Refus is { Imprimer: null, EnvoiMail: null },
            "une pièce de la base du greffe : « Imprimer » et « Envoyer par mail » s'ouvrent, dans le ruban et au-dessus du document");

        // ---- Imprimer : les imprimantes du greffe, celle de l'agent choisie d'avance, sa pièce et elle seule.
        AccueilEtat.MemoriserImprimante("production");
        Agir("elementAgir", "imprimer");
        Exiger(Fenetre() is { Etat: "saisie", Imprimantes.Length: 2, Mail: false } or { Etat: "lecture" } && plan.Vue() is { Impression: null, EnvoiMail: null }, "la fenêtre du greffe s'ouvre, pas celle de la démonstration");
        Attendre();
        Exiger(Fenetre() is { Etat: "saisie", Titre: "Facture du dépôt", Pieces: 1, SansFichier: 0, Imprimante: "" or "Production", Simulee: true }, $"elle dit que l'impression est simulée et propose les imprimantes du greffe ({string.Join(", ", Fenetre()?.Imprimantes ?? [])})");
        Agir("sortieImprimante", "Production");
        Agir("sortieExemplaires", "3");
        serveur.Sortie = new(false, "L'imprimante « Production » n'est redirigée vers aucune imprimante physique : rien n'est envoyé.");
        Agir("sortieLancer");
        Attendre();
        Exiger(Fenetre() is { Etat: "saisie", Pret: true, Exemplaires: 3 } refusee && refusee.Message.Contains("aucune imprimante physique", StringComparison.Ordinal), $"refusé : la fenêtre reste, avec la raison et la saisie (« {Fenetre()?.Message} »)");
        serveur.Sortie = new(true, "« Facture du dépôt » : imprimé sur « Production », 1 page.");
        Agir("sortieLancer");
        Attendre();
        var recu = Recu(RoutesSortiePieces.Imprimer);
        Exiger(Pieces(recu).SequenceEqual(["Facture du dépôt:100"]) && recu.GetProperty("imprimante").GetString() == "Production" && recu.GetProperty("exemplaires").GetInt32() == 3
               && recu.GetProperty("objet").GetString() == "Facture du dépôt (2022B00004)" && !recu.GetProperty("affaire").GetBoolean(), $"le serveur reçoit cette pièce, l'imprimante et trois exemplaires ({recu})");
        Exiger(Fenetre() is null && D().Apercu!.Apercu!.Message == serveur.Sortie.Message, "imprimé : la fenêtre se ferme et la phrase passe sous le document");
        Agir("elementAgir", "imprimer");
        Attendre();
        Exiger(Fenetre() is { Imprimante: "Production", Exemplaires: 1 }, "la fois d'après, l'imprimante de l'agent est déjà choisie, un exemplaire");
        Agir("sortieFermer");

        // ---- Une rubrique : ses pièces qui ont un fichier, et combien n'en ont pas.
        Agir("arbreRubrique", Id("Dépôts des comptes annuels"));
        Agir("elementAgir", "imprimer");
        Attendre();
        Exiger(Fenetre() is { Titre: "Dépôts des comptes annuels", Pieces: 3, SansFichier: 1 }, $"une rubrique : trois pièces sortent, une reste de côté ({Fenetre()?.Pieces} et {Fenetre()?.SansFichier})");
        serveur.Sortie = new(true, "3 pièces imprimées. Une pièce n'est pas sortie.") { Avertissement = true };
        Agir("sortieLancer");
        Attendre();
        Exiger(Pieces(Recu(RoutesSortiePieces.Imprimer)).SequenceEqual(["Facture du dépôt:100", "Certificat de dépôt des comptes:101", "Lettre en panne:103"]) && Fenetre() is { Etat: "fait", Pret: false } faite && faite.Message == serveur.Sortie.Message,
            "elles partent ensemble, dans l'ordre de l'arbre ; ce qui n'est pas sorti reste écrit dans la fenêtre");
        Agir("sortieFermer");

        // ---- Envoyer : le modèle, son texte, ce que l'agent y change ; un document confidentiel demande son accord.
        Ouvrir("Facture du dépôt");
        Agir("elementAgir", "envoyer");
        Attendre();
        Exiger(Fenetre() is { Mail: true, Etat: "saisie", Pret: false, Modele: "", Confidentiel: false, Modeles.Length: 2 }, "le mail : les modèles du greffe, aucun choisi à la place de l'agent");
        Agir("sortieDestinataires", "maitre@etude.example");
        Agir("sortieModele", "PIECE");
        Exiger(Fenetre() is { Sujet: "Votre pièce", Corps: "Bonjour,\nvoici Facture du dépôt.", TexteFige: false, Pret: true }, "le modèle choisi apporte son objet et son texte, ses variables remplies ou retirées");
        Agir("sortieSujet", "Votre facture");
        Agir("sortieFermer");
        Agir("elementAgir", "envoyer");
        Attendre();
        Exiger(Fenetre() is { Destinataires: "maitre@etude.example", Modele: "PIECE", Sujet: "Votre facture", Corps: "Bonjour,\nvoici Facture du dépôt.", Reprise: not null }, "fermée sans envoyer, la saisie revient");
        serveur.Sortie = new(true, "La pièce est partie par courriel à maitre@etude.example.");
        Agir("sortieLancer");
        Attendre();
        recu = Recu(RoutesSortiePieces.Envoyer);
        Exiger(Pieces(recu).SequenceEqual(["Facture du dépôt:100"]) && recu.GetProperty("destinataires").GetString() == "maitre@etude.example" && recu.GetProperty("modele").GetString() == "PIECE"
               && recu.GetProperty("sujet").GetString() == "Votre facture" && recu.GetProperty("corps").GetString() == ""
               && recu.GetProperty("numero").GetString() is { Length: > 0 } && recu.GetProperty("nom").GetString() is { Length: > 0 }, $"le serveur reçoit la pièce, le destinataire, l'objet changé ; le texte inchangé reste celui du modèle ({recu})");
        Exiger(Fenetre() is null && D().Apercu!.Apercu!.Message == serveur.Sortie.Message, "parti : la fenêtre se ferme, la page le dit");
        Agir("elementAgir", "envoyer");
        Attendre();
        Exiger(Fenetre() is { Destinataires: "", Reprise: null }, "parti, la saisie ne revient plus");
        Agir("sortieFermer");
        Ouvrir("Lettre en panne");
        Agir("elementAgir", "envoyer");
        Attendre();
        Agir("sortieDestinataires", "a@b.example");
        Agir("sortieModele", "HTML");
        Exiger(Fenetre() is { Confidentiel: true, Accepte: false, Pret: false, TexteFige: true }, "une pièce confidentielle : rien ne part sans l'accord de l'agent ; le texte d'un modèle mis en forme se lit seulement");
        Agir("sortieConfidentiel");
        Exiger(Fenetre() is { Accepte: true, Pret: true }, "l'accord donné, « Envoyer » s'ouvre");
        Agir("sortieRepartir");
        Agir("sortieFermer");

        // ---- Sans le droit de RIG v2, la fenêtre le dit et ne propose rien.
        serveur.SortieInterdite = true;
        Agir("elementAgir", "imprimer");
        Attendre();
        Exiger(Fenetre() is { Etat: "ferme", Pret: false } interdite && interdite.Message.Contains("VGED", StringComparison.Ordinal), $"un agent sans la fonction : la raison, rien à lancer (« {Fenetre()?.Message} »)");

        // ---- La fenêtre suit son dossier : un autre ouvert, elle n'est plus là.
        Agir("fermerDossier");
        Exiger(Fenetre() is null, "le dossier fermé, sa fenêtre aussi");
        plan.DisposeAsync().AsTask().GetAwaiter().GetResult();
        AffairesOuvertes.Oublier();
    }
}
