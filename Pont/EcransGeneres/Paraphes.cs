namespace RigV3Desktop.Pont.EcransGeneres;

// LE PARAPHE DES LIVRES (lot 7 du plan-9ec7f16d, 23/12/2026) : le processus PARAPH du moteur VB6 de RIG v2 (MODELE_PROCESSUS 1263 de RIG_DEV), 1 503 saisies du greffe depuis 2025.
// Ce que l'écran écrit : Serveur/Socle/EcransGeneres/EcrivainParaphes.cs ; ses lignes : LecteurParaphes.cs. Les lignes ci-dessous sont une démonstration ANONYME.
public sealed class DomaineParaphes : IDomaineEcrans
{
    public IEnumerable<DescripteurEcran> Ecrans() =>
    [
        new DescripteurEcran
        {
            Code = "PROC_PARAPH", Titre = "Paraphe des livres", Sujet = "paraphes",
            Forme = FormeEcran.Saisie,
            Recherche = "Rechercher une entreprise, un numéro de paraphe…",
            Criteres = ["Entreprise", "N° de paraphe", "N° de facture"],
            Valider = "Parapher et facturer",
            Rang = 1,
            Etats = EtatsEcran.Trois("À reprendre", "En cours", "Paraphés"),
            Groupes = ["À reprendre", "Paraphés"],
            Marches =
            [
                Marche("Entreprise", "Le n° de gestion ou le SIREN suffit : la désignation et l'adresse sont celles du registre. Pour une entreprise qui n'y est pas, saisissez-les.", true,
                    "Dossier RCS", "Désignation", "N° de voie", "Type de voie", "Voie", "Complément d'adresse", "Code postal", "Commune"),
                Marche("Livres", "Une ligne par livre à coter et parapher. Chacun reçoit son numéro de paraphe à la validation.", true,
                    Champ.ListeEditable("Livres à parapher", "Livre", "Pages", "Premier numéro", "Dernier numéro").Requis()),
                Marche("Facturation", "Un paraphe par livre, au client choisi (son abrégé). « Vérifier » propose les articles, que vous pouvez changer (un affranchissement : 804). Un client d'expédition différent reçoit les livres et une lettre d'envoi.", true,
                    Champ.Requis("Client à facturer"), "Client d'expédition", Champ.Zone("Articles"), "Mode de paiement", Champ.Montant("Montant encaissé"), "N° de titre", "Banque", "Payeur"),
                Marche("Éditions", "À la validation partent dans la file des éditions : la facture et le certificat de paraphe. Cochez « Sans … » pour en retirer un.", false,
                    Champ.Case("Sans facture"), Champ.Case("Sans certificat")),
            ],
            Lignes =
            [
                Ligne("ALPES MENUISERIE", "n° 2600123, 2600124 · registre des assemblées générales, registre des mouvements de titres · facture 26-005496 · paraphés le 26/01/2026", "Paraphés", "Validee", 0, 1, 2, 3),
                Ligne("SCI DU VERCORS", "n° 2600113 · registre des assemblées générales · facture 26-005102 · paraphés le 23/01/2026", "Paraphés", "Validee", 0, 1, 2, 3),
                Ligne("CHARTREUSE BOIS", "n° 2600110 · registre des mouvements de titres · facture 26-004988 · paraphés le 22/01/2026", "Paraphés", "Validee", 0, 1, 2, 3),
                Ligne("BELLEDONNE SERVICES", "n° 2600108, 2600109 · registre des assemblées générales, registre du conseil · facture 26-004871 · paraphés le 21/01/2026", "Paraphés", "Validee", 0, 1, 2, 3),
                Ligne("GARAGE DU LAC", "n° 2600101 · registre du personnel · facture 26-004702 · paraphés le 20/01/2026", "Paraphés", "Validee", 0, 1, 2, 3),
                Ligne("ISÈRE CONSEIL", "registre des mouvements de titres · saisis le 23/01/2026", "À reprendre", "EnCours", 0),
            ],
        },
    ];

    private static MarcheEcran Marche(string titre, string consigne, bool obligatoire, params ChampEcran[] champs) => new(titre, consigne, obligatoire, champs);

    private static LigneEcran Ligne(string nom, string precisions, string groupe, string etat, params int[] faites) => new(nom, precisions, groupe, etat, faites);
}
