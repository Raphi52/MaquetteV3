namespace RigV3Desktop.Pont.EcransGeneres;

/// <summary>« Avis préalable au BODACC » (processus BOAP de RIG v2 ; lot 39 du plan-9ec7f16d, 25/12/2026) : la vente d'un fonds de commerce, annoncée avant la formalité de l'acheteur. Son geste : Serveur/Socle/EcransGeneres/EcrivainAvisPrealable.cs.</summary>
public sealed class DomaineAvisPrealable : IDomaineEcrans
{
    public IEnumerable<DescripteurEcran> Ecrans() =>
    [
        new DescripteurEcran
        {
            Code = "PROC_BOAP", Titre = "Avis préalable au BODACC", Sujet = "avis préalables",
            Forme = FormeEcran.Saisie, ParLot = false,
            Recherche = "Rechercher une demande, une dénomination, un SIREN…",
            Criteres = ["N° de la demande", "Dénomination ou SIREN"],
            Valider = "Valider l'avis",
            Rang = 1,
            Etats = [.. EtatsEcran.Trois("À traiter", "En cours", "Validé"), new EtatEcran("EnAttente", "En attente", "en-attente"), new EtatEcran("Rejetee", "Refusé", "rejetee")],
            Groupes = ["Guichet", "Guichet unique (INPI)"],
            Marches =
            [
                Marche("Demande reçue", "Vide : une demande est ouverte au nom de l'acheteur. Le numéro (D…) ne sert qu'à reprendre une demande en réclamation ou en attente.", false,
                    "N° de la demande", Champ.Date("Date d'arrivée"), "Nom de la demande"),
                Marche("Dossier RCS", "Le dossier de l'acheteur au registre du greffe, société ou commerçant.", true,
                    Champ.Requis("Numéro de gestion")),
                Marche("Fonds acheté", "Le fonds devient un établissement de l'acheteur, en attente de sa formalité.", true,
                    Champ.Liste("Qualité", "Établissement principal", "Établissement complémentaire").Requis(), "N° de voie", "Type de voie", Champ.Requis("Voie"), "Complément d'adresse", Champ.Requis("Code postal"),
                    Champ.Requis("Commune"), Champ.Zone("Activité").Requis(), Champ.Date("Début d'activité"), Champ.Case("Salariés présents")),
                Marche("Vente", "L'acte, le prix et les annonces légales, comme l'acheteur les déclare. Sans date d'entrée en jouissance, c'est le début d'activité, ou la date de l'acte. Le journal : son code (AG) ou son nom.", true,
                    Champ.Liste("Nature de l'acte", "Acte sous seing privé", "Acte authentique").Requis(), Champ.Date("Date de l'acte").Requis(), Champ.Date("Entrée en jouissance"), Champ.Montant("Prix").Requis(), "Enregistré à", Champ.Date("Enregistré le"), "Dossier d'enregistrement",
                    Champ.Zone("Oppositions").Requis(), Champ.Requis("Journal d'annonces légales"), Champ.Date("Date de parution").Requis(), Champ.Liste("Seconde parution", "Rectificatif", "Et aussi"), Champ.Date("Date de la seconde parution")),
                Marche("Ancien propriétaire", "Le vendeur : une société par sa dénomination, une personne par son nom et ses prénoms.", true,
                    Champ.Liste("Civilité", "Société", "Monsieur", "Madame").Requis(), "Dénomination", "Nom de naissance", "Prénoms", "Nom d'usage", "SIREN", "Code du greffe", "Numéro de gestion",
                    "N° de voie", "Type de voie", Champ.Requis("Voie"), "Complément d'adresse", Champ.Requis("Code postal"), Champ.Requis("Commune")),
                Marche("Annonce", "Vide, le texte est composé de la vente. « Vérifier » le pose ici : vous pouvez le corriger avant « Valider ».", false,
                    Champ.Zone("Texte de l'annonce")),
                Marche("Facturation", "L'avis est facturé au client choisi (son abrégé). « Vérifier » pose les articles ici, modifiables avant « Valider ». Sans mode de paiement, la facture reste due au compte du client.", false,
                    "Client à facturer", "À l'attention de", "Client d'expédition", Champ.Zone("Articles"), "Mode de paiement", Champ.Montant("Montant encaissé"), "N° de titre", "Banque", "Payeur"),
                Marche("Réclamation ou refus", "Décision vide : l'avis est validé. Sinon le motif est obligatoire et rien n'est annoncé : la demande passe en réclamation, en attente ou refusée, avec sa lettre. Un refus est facturé. Une demande en réclamation ou en attente se valide, ou se refuse, avec la date de réception de la réponse.", false,
                    Champ.Liste("Décision", "Réclamer", "Mettre en attente", "Refuser"), "Code du motif", Champ.Zone("Motif"), Champ.Montant("Montant manquant"), Champ.Date("Date de réception"),
                    Champ.Liste("Lettre de refus", "Réclamation non régularisée", "Non-conformité", "Demande du client"), Champ.Case("Copie de la lettre au CFE")),
                Marche("Éditions", "À la validation, la facture part dans la file des éditions ; à une réclamation ou un refus, la lettre. Cochez « Sans … » pour en retirer une.", false,
                    Champ.Case("Sans lettre d'envoi"), Champ.Case("Sans facture")),
            ],
            Lignes =
            [
                Ligne("BOULANGERIE DES ALPES", "Dossier 2026 B 00412 · en réclamation", "Guichet", "EnAttente", 0, 1, 7),
                Ligne("GARAGE BELLEDONNE", "Dossier 2025 B 02233 · avis publié le 19/03/2026", "Guichet", "Validee", 0, 1, 2, 3, 4, 5, 6),
                Ligne("MARTIN Claire", "Dossier 2026 A 00118 · avis publié le 18/03/2026", "Guichet", "Validee", 0, 1, 2, 3, 4, 5, 6),
                Ligne("ALPES MENUISERIE", "Dossier 2024 B 00531 · avis publié le 17/03/2026", "Guichet", "Validee", 0, 1, 2, 3, 4, 5, 6),
                Ligne("PHARMACIE DU PARC", "Dossier 2025 D 00077 · en attente", "Guichet", "EnAttente", 0, 1, 7),
                Ligne("CAFÉ DES HALLES", "Dossier 2019 B 01210 · refusée", "Guichet", "Rejetee", 0, 1, 7),
            ],
        },
    ];

    private static MarcheEcran Marche(string titre, string texte, bool requis, params ChampEcran[] champs) => new(titre, texte, requis, champs);
    private static LigneEcran Ligne(string nom, string precisions, string groupe, string etat, params int[] faites) => new(nom, precisions, groupe, etat, faites);
}
