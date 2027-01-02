namespace RigV3Desktop.Pont.EcransGeneres;

// LA NOTIFICATION À UN AUTRE GREFFE, À LA MAIN (lot 32 du plan-30d57fd7, 02/01/2027) : le processus NOTIF du moteur VB6 de RIG v2 (MODELE_PROCESSUS 1254 de RIG_DEV), 9 saisies depuis 2025.
// Ce que l'écran écrit : Serveur/Socle/EcransGeneres/EcrivainNotificationManuelle.cs ; ses lignes et ses choix : LecteurNotificationManuelle.cs. Les lignes ci-dessous sont une démonstration ANONYME.
public sealed class DomaineNotificationGreffe : IDomaineEcrans
{
    public IEnumerable<DescripteurEcran> Ecrans() =>
    [
        new DescripteurEcran
        {
            Code = "PROC_NOTIF", Titre = "Notification à un autre greffe", Sujet = "notifications",
            Forme = FormeEcran.Saisie,
            Recherche = "Rechercher une entreprise, un greffe…",
            Criteres = ["Entreprise", "Greffe", "N° de facture"],
            Valider = "Notifier et facturer",
            Rang = 1,
            Etats = EtatsEcran.Trois("À reprendre", "En cours", "Notifiées"),
            Groupes = ["À reprendre", "Notifiées"],
            Marches =
            [
                Marche("Dossier RCS", "Le numéro de gestion, puis la formalité déjà inscrite à faire connaître : la liste montre celles du dossier qui se notifient.", true,
                    Champ.Requis("Numéro de gestion"), Code("Formalité à notifier", "formalites")),
                Marche("Notification", "Le greffe à prévenir et ce qu'on lui annonce. « Vérifier » propose l'évènement d'après la formalité.", true,
                    Code("Greffe à prévenir", "greffes"), Code("Qualité de ce greffe", "typesDestinataire"), Code("Type de notification", "typesNotification"),
                    Champ.Texte("Évènement annoncé") with { ListeDeCodes = "evenementsNotifies" }, Champ.Zone("Commentaire"), Champ.Case("Chèque du client à l'ordre du greffe prévenu")),
                Marche("Facturation", "« Vérifier » propose les articles du type choisi, que vous pouvez changer. Le client facturé est aussi celui à qui l'autre greffe répond.", true,
                    Champ.Requis("Client à facturer"), "Client d'expédition", Champ.Zone("Articles"), "Mode de paiement", Champ.Montant("Montant encaissé"), "N° de titre", "Banque", "Payeur"),
            ],
            Lignes =
            [
                Ligne("ALPES MENUISERIE", "dossier 2018 B 00412 · greffe de Lyon (6901) · Transfert de siège (personne morale) · formalité F26/001204 · facture 26-005511 · notifiée le 26/01/2026", "Notifiées", "Validee", 0, 1, 2),
                Ligne("TRANSPORTS DU VERCORS", "dossier 2015 B 01033 · greffe de Romans (2602) · Radiation secondaire · formalité F26/001120 · facture 26-005240 · notifiée le 22/01/2026", "Notifiées", "Validee", 0, 1, 2),
                Ligne("CHARTREUSE BOIS", "dossier 2020 B 00077 · greffe de Chambéry (7301) · Changement de dénomination · formalité F26/000934 · facture 26-004802 · notifiée le 15/01/2026", "Notifiées", "Validee", 0, 1, 2),
                Ligne("GARAGE DU LAC", "dossier 2011 A 00218 · greffe d'Annecy (7401) · Immatriculation secondaire · formalité F26/000871 · facture 26-004655 · notifiée le 13/01/2026", "Notifiées", "Validee", 0, 1, 2),
                Ligne("ISÈRE CONSEIL", "dossier 2019 B 00560 · formalité F26/001311 · saisie le 27/01/2026", "À reprendre", "EnCours", 0),
                Ligne("SCIERIE DU TRIÈVES", "dossier 2017 B 00309 · formalité F26/001342 · saisie le 28/01/2026", "À reprendre", "EnCours", 0),
            ],
        },
    ];

    private static ChampEcran Code(string libelle, string liste) => Champ.Requis(libelle) with { ListeDeCodes = liste };

    private static MarcheEcran Marche(string titre, string consigne, bool obligatoire, params ChampEcran[] champs) => new(titre, consigne, obligatoire, champs);

    private static LigneEcran Ligne(string nom, string precisions, string groupe, string etat, params int[] faites) => new(nom, precisions, groupe, etat, faites);
}
