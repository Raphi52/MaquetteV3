namespace RigV3Desktop.Pont.EcransGeneres;

// « RADIER », « RENOUVELER », « CORRIGER UNE INSCRIPTION » (PROC_RADINS, PROC_REN, PROC_XINS ; lot 11 du plan-9ec7f16d, 23/12/2026) : trois gestes sur une inscription d'endettement qui existe
// deja. L'agent la cherche par son numero, son debiteur ou son creancier, l'ouvre, et decide.
// SOURCE : D:\RigApplication\Source\RIG\DLL\Processus\Inscriptions\PROC_RADINS, PROC_REN et PROC_XINS ; proc_radins.md, proc_ren.md, proc_xins.md. Serveur : EcrivainRadiationInscription.cs,
// EcrivainRenouvellementInscription.cs, EcrivainCorrectionInscription.cs ; la liste et la fiche, LecteurInscriptionsExistantes.cs ; les champs des listes, au mot pres, ContenuInscriptionV2.cs.
public sealed class DomaineInscriptionsExistantes : IDomaineEcrans
{
    private static readonly ChampEcran[] Inscription =
    [
        Champ.Date("Date d'inscription"), Champ.Date("Date de péremption"), Champ.Date("Date d'effet"), Champ.Date("Date de diffusion"), Champ.Case("Par transfert"), Champ.Case("Renouvelable"),
    ];

    private static readonly ChampEcran[] Creance =
    [
        Champ.Montant("Montant total"), Champ.Texte("Monnaie"), Champ.Montant("Montant principal"), Champ.Montant("Montant des accessoires"), Champ.Texte("Taux d'intérêt"), Champ.Date("Date d'expiration"), Champ.Date("Date d'échéance"), Champ.Texte("Durée"), Champ.Case("Sauf mémoire"), Champ.Texte("Créances futures"), Champ.Case("Article 244"), Champ.Case("Dispositions particulières"), Champ.Case("Choses fongibles aliénables"), Champ.Case("Parts sociales aliénables"), Champ.Case("Action résolutoire"), Champ.Case("Pacte commissoire"), Champ.Case("Marque, brevet, dessin, modèle"),
    ];

    private static readonly ChampEcran[] Creanciers =
    [
        Champ.ListeEditable("Créanciers", "Civilité", "Nom", "Prénoms", "Nom d'usage", "Forme juridique", "SIREN", "Ville du RCS", "Adresse", "Code postal", "Ville", "Résolution", "Domicile élu"),
    ];

    private static readonly ChampEcran[] Debiteurs =
    [
        Champ.ListeEditable("Débiteurs", "SIREN", "Civilité", "Dénomination", "Désignation", "Patronyme", "Prénoms", "Adresse", "Code postal", "Ville", "Date de naissance", "Lieu de naissance", "Département de naissance", "Pays de naissance", "Nationalité", "Matricule employeur"),
    ];

    private static readonly ChampEcran[] Biens =
    [
        Champ.ListeEditable("Biens concernés", "Catégorie", "Description", "Type de bien", "Quantité", "Qualité", "Valeur", "Marque", "Numéro de série", "Immatriculation", "Gardien", "Désignation du contrat", "Autres éléments", "Prix du matériel", "Prix des marchandises", "Prix des éléments incorporels", "Prix total", "Adresse", "Code postal", "Ville", "Déplaçable", "Facture annexée", "Diminution des stocks"),
    ];

    private static readonly ChampEcran[] Parts =
    [
        Champ.ListeEditable("Parts nanties", "SIREN", "Dénomination", "Forme juridique", "Code greffe", "Nombre de parts", "Valeur nominale", "Monnaie", "Numéros des parts", "Créancier agréé", "Adresse", "Code postal", "Ville"),
    ];

    private static readonly ChampEcran[] Actes =
    [
        Champ.ListeEditable("Actes d'endettement", "Code de l'acte", "Date de l'acte", "Désignation", "Auteur", "Localisation de l'auteur", "Date d'enregistrement", "Lieu d'enregistrement", "Réponse à l'impayé", "Durée de validité"),
    ];

    private static readonly ChampEcran[] Mentions =
    [
        Champ.ListeEditable("Mentions marginales", "Type de mention", "Texte de la mention", "Date de la mention", "Ne pas éditer dans le certificat"),
    ];

    private static readonly ChampEcran[] Commentaires =
    [
        Champ.ListeEditable("Commentaires", "Commentaire", "Publiable"),
    ];

    private static readonly ChampEcran[] Acteurs =
    [
        Champ.ListeEditable("Acteurs", "Civilité", "Raison sociale", "Patronyme", "Prénoms", "Nom d'usage", "Forme juridique", "SIREN", "Ville du RCS", "Numéro de dépôt", "Date de dépôt", "Adresse", "Code postal", "Ville"),
    ];

    private static readonly ChampEcran[] Warrant =
    [
        Champ.ListeEditable("Warrant", "Qualité du débiteur", "Propriétaire avisé", "Date d'envoi du recommandé", "Date d'opposition", "Dispense à l'escompteur", "Numéro d'ordre attribué", "Acceptation de la garde", "Interdiction d'aliéner", "Par transfert", "Numéro initial", "Date initiale", "Lieu initial"),
    ];

    private static MarcheEcran Marche(string titre, string consigne, bool obligatoire, params ChampEcran[] champs) => new(titre, consigne, obligatoire, champs);

    private static readonly string[] Criteres = ["Numéro d'inscription", "Débiteur", "SIREN du débiteur", "Créancier"];

    private static EtatEcran[] Etats(string aFaire, string fait) =>
        [.. EtatsEcran.Trois(aFaire, "En cours", fait), new EtatEcran("EnAttente", "Réclamée ou en attente", "en-attente"), new EtatEcran("Rejetee", "Refusée", "rejetee")];

    private static LigneEcran Ligne(string nom, string precisions, string groupe, string etat) => new(nom, precisions, groupe, etat, []);

    private static LigneEcran[] Exemples(string fait) =>
    [
        Ligne("Alpha Services SARL", "Inscription 2026C000401 · C · du 12/01/2026 · Bailleur du Nord", "Inscriptions", "AFaire"),
        Ligne("Bêta Conseil SAS", "Inscription 2026N000402 · N · du 13/01/2026 · Banque des Alpes", "Inscriptions", "AFaire"),
        Ligne("Gamma Transports SAS", "Inscription 2025G000403 · G · du 20/05/2025 · Crédit du Centre", "Inscriptions", "AFaire"),
        Ligne("Delta Habitat SARL", $"Inscription 2021C000404 · {fait} le 06/03/2026", "Demandes", "Validee"),
        Ligne("Epsilon Import SAS", "Inscription 2020N000405 · réclamée le 05/03/2026", "Demandes", "EnAttente"),
        Ligne("Zêta Boulangerie SARL", "Inscription 2019V000406 · refusée le 09/03/2026", "Demandes", "Rejetee"),
    ];

    private static MarcheEcran[] Decision(string geste, string certificat, string regle) =>
    [
        Marche("Décision", $"{geste} enregistre tout de suite. Réclamer, Mettre en attente ou Refuser : le code du motif est obligatoire ; la demande part avec sa lettre et se reprend ensuite dans la liste, avec la date de réception de la réponse.", true,
            Champ.Liste("Décision", geste, "Réclamer", "Refuser", "Mettre en attente").Requis(), "Code du motif", Champ.Zone("Motif"), Champ.Date("Date de réception"), Champ.Case("Envoi en recommandé")),
        Marche("Facturation", $"Le client facturé : son abrégé ; vide, le premier créancier de l'inscription. Les éditions partent au client d'expédition s'il est rempli, sinon au client facturé. {regle} Des articles saisis (« code » ou « code x quantité », une ligne par article) remplacent ce calcul.", false,
            "Client à facturer", "Client d'expédition", "Références client", "À l'attention de", "Courriel du client", Champ.Zone("Articles"), Champ.Case("Sans frais postaux"), Champ.Case("Ne pas facturer")),
        Marche("Éditions", "Produites d'office et mises dans la file des éditions ; cochez « Sans … » pour en retirer une.", false,
            Champ.Case("Sans lettre d'envoi"), Champ.Case("Sans facture"), Champ.Case(certificat), Champ.Case("Sans bordereau de numérisation"), Champ.Case("Sans lettre de réclamation ou de refus"), Champ.Case("Sans lettre recommandée")),
    ];

    private const string Listes = "Une ligne par personne ou par objet ; retirez une ligne pour la supprimer, « Ajouter une ligne » pour en créer une. Dates en jj/mm/aaaa, cases « oui » ou vides.";

    public IEnumerable<DescripteurEcran> Ecrans() =>
    [
        new DescripteurEcran
        {
            Code = "PROC_RADINS", Titre = "Radier une inscription", Sujet = "inscriptions à radier", Forme = FormeEcran.Fiche, Rang = 2, Valider = "Radier",
            Recherche = "Rechercher une inscription, un débiteur, un créancier…", Criteres = Criteres, Etats = Etats("À radier", "Radiée"), Groupes = ["Inscriptions", "Demandes"],
            Sections =
            [
                Marche("Radiation", "L'acte qui radie (BR : bordereau de radiation) et sa date. Texte vide : il est composé depuis l'acte. La radiation prend la date de travail des inscriptions.", true,
                    Champ.Texte("Code de l'acte").Requis(), Champ.Date("Date de l'acte"), Champ.Texte("Auteur de l'acte"), Champ.Texte("Localisation de l'auteur"), Champ.Date("Date d'enregistrement"),
                    Champ.Texte("Lieu d'enregistrement"), Champ.Zone("Texte de la radiation"), Champ.Texte("Radiée le")),
                .. Decision("Radier", "Sans certificat de radiation", "L'article de la radiation est calculé d'après le type et le montant de l'inscription, puis l'envoi des documents."),
                Marche("Inscription", "L'inscription à radier, en lecture.", false, Inscription), Marche("Créance", "", false, Creance), Marche("Créanciers", "", false, Creanciers),
                Marche("Débiteurs", "", false, Debiteurs), Marche("Biens concernés", "", false, Biens), Marche("Mentions et commentaires", "", false, [.. Mentions, .. Commentaires]),
            ],
            Lignes = Exemples("radiée"),
        },
        new DescripteurEcran
        {
            Code = "PROC_REN", Titre = "Renouveler une inscription", Sujet = "inscriptions à renouveler", Forme = FormeEcran.Fiche, Rang = 2, Valider = "Renouveler",
            Recherche = "Rechercher une inscription, un débiteur, un créancier…", Criteres = Criteres, Etats = Etats("À renouveler", "Renouvelée"), Groupes = ["Inscriptions", "Demandes"],
            Sections =
            [
                .. Decision("Renouveler", "Sans certificat de mention en marge", "L'article du renouvellement est calculé d'après le type et le montant de l'inscription, par courrier."),
                Marche("Inscription", "L'ancienne inscription, en lecture : elle sera radiée par caducité. La nouvelle prend la date de travail, la durée de son type et un numéro neuf.", false, Inscription),
                Marche("Créance", "La nouvelle inscription reprend tout ce que l'ancienne porte ; ce que vous corrigez ici ne change que la nouvelle.", false, Creance),
                Marche("Créanciers", Listes, false, Creanciers), Marche("Débiteurs", Listes + " Un débiteur ajouté se nomme par son SIREN.", false, Debiteurs),
                Marche("Biens concernés", Listes, false, [.. Biens, .. Parts]), Marche("Actes", Listes, false, Actes),
                Marche("Mentions et commentaires", Listes + " Seuls les commentaires publiables passent sur la nouvelle.", false, [.. Mentions, .. Commentaires]),
            ],
            Lignes = Exemples("renouvelée"),
        },
        new DescripteurEcran
        {
            Code = "PROC_XINS", Titre = "Corriger une inscription", Sujet = "inscriptions à corriger", Forme = FormeEcran.Fiche, Rang = 2, Valider = "Corriger", ParLot = false,
            Recherche = "Rechercher une inscription, un débiteur, un créancier…", Criteres = Criteres, Etats = Etats("À corriger", "Corrigée"), Groupes = ["Inscriptions", "Demandes"],
            Sections =
            [
                Marche("Inscription", "Seul ce que vous changez est enregistré. Le numéro et le type d'une inscription ne se corrigent pas.", false, Inscription), Marche("Créance", "", false, Creance),
                Marche("Créanciers", Listes, false, Creanciers), Marche("Débiteurs", Listes + " Un débiteur ajouté se nomme par son SIREN.", false, Debiteurs),
                Marche("Biens concernés", Listes, false, [.. Biens, .. Parts]), Marche("Actes", Listes, false, Actes),
                Marche("Mentions et commentaires", Listes + " Une mention sans date prend la date de travail.", false, [.. Mentions, .. Commentaires]),
                Marche("Acteurs et warrant", Listes, false, [.. Acteurs, .. Warrant]),
                Marche("Radiation", "Une date et un texte radient l'inscription ; la case retire une radiation posée à tort.", false,
                    Champ.Date("Date de la radiation"), Champ.Zone("Texte de la radiation"), Champ.Case("Supprimer la radiation")),
                Marche("Éditions", "Un récépissé part au client. La correction n'est pas facturée.", false, Champ.Case("Sans récépissé")),
                Marche("Facturation", "Le destinataire du récépissé : son abrégé ; vide, le premier créancier de l'inscription.", false, "Client à facturer", "Références client"),
            ],
            Lignes = Exemples("corrigée"),
        },
    ];
}
