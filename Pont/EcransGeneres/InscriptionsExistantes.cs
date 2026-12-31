namespace RigV3Desktop.Pont.EcransGeneres;

// « RADIER », « RENOUVELER », « CORRIGER UNE INSCRIPTION » (PROC_RADINS, PROC_REN, PROC_XINS ; lot 11 du plan-9ec7f16d, 23/12/2026) : trois gestes sur une inscription d'endettement qui existe
// deja. L'agent la choisit dans la liste des inscriptions en vigueur, ou la cherche par son numero, son debiteur ou son creancier, l'ouvre, et decide.
// OUVRIR DEJA REMPLI : OuvertureEcran(code, « Inscriptions », « I<id de rcs.Surete> », nom), des quatre ecrans (PROC_MMA compris, ModifierAffaire.cs).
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
        Champ.Montant("Montant total"), Champ.Texte("Monnaie") with { ListeDeCodes = "monnaies", Type = TypeChamp.Liste }, Champ.Montant("Montant principal"), Champ.Montant("Montant des accessoires"), Champ.Texte("Taux d'intérêt"), Champ.Date("Date d'expiration"), Champ.Date("Date d'échéance"), Champ.Texte("Durée"), Champ.Case("Sauf mémoire"), Champ.Texte("Créances futures"), Champ.Case("Article 244"), Champ.Case("Dispositions particulières"), Champ.Case("Choses fongibles aliénables"), Champ.Case("Parts sociales aliénables"), Champ.Case("Action résolutoire"), Champ.Case("Pacte commissoire"), Champ.Case("Marque, brevet, dessin, modèle"),
    ];

    private static readonly ChampEcran[] Creanciers =
    [
        Champ.ListeEditable("Créanciers", "Civilité", "Nom", "Prénoms", "Nom d'usage", "Forme juridique", "SIREN", "Ville du RCS", "Adresse", "Code postal", "Ville", "Résolution (oui)", "Domicile élu") with
        {
            ListesColonnes = new Dictionary<string, string> { ["Civilité"] = "civilites", ["Forme juridique"] = "formes", ["Ville du RCS"] = "greffes" }, ColonnesEnPlus = ["Prénoms", "Nom d'usage", "Forme juridique", "SIREN", "Ville du RCS", "Résolution (oui)"],
        },
    ];

    private static readonly ChampEcran[] Debiteurs =
    [
        Champ.ListeEditable("Débiteurs", "SIREN", "Civilité", "Dénomination", "Désignation", "Patronyme", "Prénoms", "Adresse", "Code postal", "Ville", "Date de naissance", "Lieu de naissance", "Département de naissance", "Pays de naissance", "Nationalité", "Matricule employeur") with
        {
            ListesColonnes = new Dictionary<string, string> { ["Civilité"] = "civilites", ["Pays de naissance"] = "pays", ["Nationalité"] = "nationalites" }, ColonnesEnPlus = ["Désignation", "Patronyme", "Prénoms", "Date de naissance", "Lieu de naissance", "Département de naissance", "Pays de naissance", "Nationalité", "Matricule employeur"],
        },
    ];

    private static readonly ChampEcran[] Biens =
    [
        Champ.ListeEditable("Biens concernés", "Catégorie", "Description", "Type de bien", "Quantité", "Qualité", "Valeur", "Marque", "Numéro de série", "Immatriculation", "Gardien", "Désignation du contrat", "Autres éléments", "Prix du matériel", "Prix des marchandises", "Prix des éléments incorporels", "Prix total", "Adresse", "Code postal", "Ville", "Déplaçable (oui)", "Facture annexée (oui)", "Diminution des stocks (oui)") with
        {
            ListesColonnes = new Dictionary<string, string> { ["Catégorie"] = "categoriesBien", ["Type de bien"] = "typesBien" }, ColonnesEnPlus = ["Qualité", "Marque", "Numéro de série", "Immatriculation", "Gardien", "Désignation du contrat", "Autres éléments", "Prix du matériel", "Prix des marchandises", "Prix des éléments incorporels", "Prix total", "Adresse", "Code postal", "Ville", "Déplaçable (oui)", "Facture annexée (oui)", "Diminution des stocks (oui)"],
        },
    ];

    private static readonly ChampEcran[] Parts =
    [
        Champ.ListeEditable("Parts nanties", "SIREN", "Dénomination", "Forme juridique", "Code greffe", "Nombre de parts", "Valeur nominale", "Monnaie", "Numéros des parts", "Créancier agréé (oui)", "Adresse", "Code postal", "Ville") with
        {
            ListesColonnes = new Dictionary<string, string> { ["Forme juridique"] = "formes", ["Code greffe"] = "greffes", ["Monnaie"] = "monnaies" }, ColonnesEnPlus = ["Forme juridique", "Code greffe", "Adresse", "Code postal", "Ville"],
        },
    ];

    private static readonly ChampEcran[] Actes =
    [
        Champ.ListeEditable("Actes d'endettement", "Code de l'acte", "Date de l'acte", "Désignation", "Auteur", "Localisation de l'auteur", "Date d'enregistrement", "Lieu d'enregistrement", "Réponse à l'impayé", "Durée de validité") with
        {
            ListesColonnes = new Dictionary<string, string> { ["Code de l'acte"] = "actes" }, ColonnesEnPlus = ["Localisation de l'auteur", "Date d'enregistrement", "Lieu d'enregistrement", "Réponse à l'impayé", "Durée de validité"],
        },
    ];

    /// <summary>À la correction, un acte dit la mention en marge dont il relève : son rang dans la liste des mentions (RIG v2, version 2026.6.6, OPE_MENTION_MARGINALE.cs).</summary>
    private static readonly ChampEcran[] ActesEtMention = [Actes[0] with { Colonnes = [.. Actes[0].Colonnes, "Rang de sa mention"] }];

    private static readonly ChampEcran[] Mentions =
    [
        Champ.ListeEditable("Mentions marginales", "Type de mention", "Texte de la mention", "Date de la mention", "Ne pas éditer dans le certificat (oui)") with
        {
            ListesColonnes = new Dictionary<string, string> { ["Type de mention"] = "typesMention" },
        },
    ];

    private static readonly ChampEcran[] Commentaires =
    [
        Champ.ListeEditable("Commentaires", "Commentaire", "Publiable (oui)") with { Ajouter = "Ajouter un commentaire" },
    ];

    private static readonly ChampEcran[] Acteurs =
    [
        Champ.ListeEditable("Acteurs", "Civilité", "Raison sociale", "Patronyme", "Prénoms", "Nom d'usage", "Forme juridique", "SIREN", "Ville du RCS", "Numéro de dépôt", "Date de dépôt", "Adresse", "Code postal", "Ville") with
        {
            ListesColonnes = new Dictionary<string, string> { ["Civilité"] = "civilites", ["Forme juridique"] = "formes", ["Ville du RCS"] = "greffes" }, ColonnesEnPlus = ["Patronyme", "Prénoms", "Nom d'usage", "Numéro de dépôt", "Date de dépôt"],
        },
    ];

    private static readonly ChampEcran[] Warrant =
    [
        Champ.ListeEditable("Warrant", "Qualité du débiteur", "Propriétaire avisé (oui)", "Date d'envoi du recommandé", "Date d'opposition", "Dispense à l'escompteur (oui)", "Numéro d'ordre attribué (oui)", "Acceptation de la garde (oui)", "Interdiction d'aliéner (oui)", "Par transfert (oui)", "Numéro initial", "Date initiale", "Lieu initial") with
        {
            ListesColonnes = new Dictionary<string, string> { ["Qualité du débiteur"] = "qualitesDebiteur" },
        },
    ];

    private static MarcheEcran Marche(string titre, string consigne, bool obligatoire, params ChampEcran[] champs) => new(titre, consigne, obligatoire, champs);

    internal static readonly string[] Criteres = ["Numéro d'inscription", "Débiteur", "SIREN du débiteur", "Créancier"];

    /// <summary>Les colonnes de la liste, dans l'ordre de ListeInscriptions.Ligne (LecteurInscriptionsExistantes.cs).</summary>
    internal static readonly ChampEcran[] Colonnes =
        [Champ.Texte("N° d'inscription"), Champ.Texte("Type"), Champ.Texte("Débiteur"), Champ.Texte("Créancier"), Champ.Montant("Montant"), Champ.Date("Inscrite le"), Champ.Date("Péremption")];

    internal static readonly string[] Groupes = ["Inscriptions", "Demandes"];

    /// <summary>« En vigueur », « Radiée », « Périmée » se disent d'une inscription ; les autres, d'une demande.</summary>
    internal static EtatEcran[] Etats(string fait) =>
    [
        .. EtatsEcran.Trois("En vigueur", "En cours", fait), new EtatEcran("EnAttente", "Réclamée ou en attente", "en-attente"), new EtatEcran("Rejetee", "Refusée", "rejetee"),
        new EtatEcran("Radiee", "Radiée", "rejetee"), new EtatEcran("Perimee", "Périmée", "en-attente"),
    ];

    private static LigneEcran Ligne(string numero, string type, string debiteur, string creancier, string montant, string date, string peremption, string groupe, string etat, string precisions) =>
        new(debiteur, $"Inscription {numero} · {type} · {precisions}", groupe, etat, []) { Valeurs = [numero, type, debiteur, creancier, montant, date, peremption] };

    internal static readonly LigneEcran[] Exemples =
    [
        Ligne("2026C000401", "Crédit-bail mobilier", "Alpha Services SARL", "Bailleur du Nord", "18500.00", "2026-01-12", "2031-01-12", "Inscriptions", "AFaire", "du 12/01/2026"),
        Ligne("2026N000402", "Nantissement de fonds de commerce", "Bêta Conseil SAS", "Banque des Alpes", "72000.00", "2026-01-13", "2036-01-13", "Inscriptions", "AFaire", "du 13/01/2026"),
        Ligne("2025G000403", "Gage sans dépossession", "Gamma Transports SAS", "Crédit du Centre", "33000.00", "2025-05-20", "2030-05-20", "Inscriptions", "AFaire", "du 20/05/2025"),
        Ligne("2021C000404", "Crédit-bail mobilier", "Delta Habitat SARL", "Bailleur du Nord", "9200.00", "2021-03-06", "2026-03-06", "Demandes", "Validee", "validée le 06/03/2026"),
        Ligne("2020N000405", "Nantissement de fonds de commerce", "Epsilon Import SAS", "Banque des Alpes", "41000.00", "2020-09-02", "2030-09-02", "Demandes", "EnAttente", "réclamée le 05/03/2026"),
        Ligne("2019V000406", "Privilège de vendeur", "Zêta Boulangerie SARL", "Moulins du Rhône", "15000.00", "2019-11-18", "2029-11-18", "Demandes", "Rejetee", "refusée le 09/03/2026"),
    ];

    /// <summary>La décision d'une demande sur une inscription, la même aux trois écrans qui en prennent une.</summary>
    internal static MarcheEcran Decision(string geste) =>
        Marche("Décision", $"« {geste} » enregistre tout de suite. Pour réclamer, mettre en attente ou refuser, choisissez le motif. Une demande reçue d'Infogreffe se reprend par son numéro : ses pièces, son client et sa réponse suivent. La demande part avec sa lettre et se reprend ensuite dans « Demandes », avec la date de réception de la réponse.", true,
            Champ.Liste("Décision", geste, "Réclamer", "Refuser", "Mettre en attente").Requis(), Champ.Liste("Code du motif") with { ListeDeCodes = "motifsDecision" }, Champ.Zone("Motif"), Champ.Date("Date de réception"), Champ.Case("Envoi en recommandé"),
            Champ.Texte("Demande reçue par le flux RSM"));

    internal static MarcheEcran Editions(string certificat) =>
        Marche("Éditions", "Elles sont toutes produites ; cochez celles dont vous ne voulez pas.", false,
            Champ.Case("Sans lettre d'envoi"), Champ.Case("Sans facture"), Champ.Case(certificat), Champ.Case("Sans bordereau de numérisation"), Champ.Case("Sans lettre de réclamation ou de refus"), Champ.Case("Sans lettre recommandée"));

    private static MarcheEcran[] Suite(string geste, string certificat, string regle) =>
    [
        Decision(geste),
        Marche("Facturation", $"Sans client saisi, la facture va au premier créancier de l'inscription ; les éditions suivent le client d'expédition s'il est rempli. {regle} Pour facturer autre chose, saisissez les articles, un par ligne : « code » ou « code x quantité ».", false,
            Champ.Client("Client à facturer"), Champ.Client("Client d'expédition"), "Références client", "À l'attention de", "Courriel du client", Champ.Zone("Articles"), Champ.Case("Sans frais postaux"), Champ.Case("Ne pas facturer")),
        Editions(certificat),
    ];

    private const string Listes = "« Retirer » supprime une ligne, « Ajouter une ligne » en crée une.";

    public IEnumerable<DescripteurEcran> Ecrans() =>
    [
        new DescripteurEcran
        {
            Code = "PROC_RADINS", Titre = "Radier une inscription", Sujet = "inscriptions en vigueur", Forme = FormeEcran.Fiche, Rang = 2, Valider = "Radier",
            Recherche = "Numéro d'inscription, débiteur, SIREN, créancier…", Criteres = Criteres, Etats = Etats("Radiée"), Groupes = Groupes, Colonnes = Colonnes,
            Sections =
            [
                Marche("Radiation", "Choisissez l'acte qui radie, obligatoire sauf si une demande d'Infogreffe l'apporte par ses pièces. Sans texte saisi, il se compose depuis l'acte. La radiation porte sur toute l'inscription : une mainlevée partielle se porte dans « Mentions en marge ».", true,
                    Champ.Liste("Code de l'acte") with { ListeDeCodes = "motifsRadiation" }, Champ.Date("Date de l'acte"), Champ.Texte("Auteur de l'acte"), Champ.Texte("Localisation de l'auteur"), Champ.Date("Date d'enregistrement"),
                    Champ.Texte("Lieu d'enregistrement"), Champ.Zone("Texte de la radiation"), Champ.Texte("Date de radiation")),
                .. Suite("Radier", "Sans certificat de radiation", "L'article de la radiation se calcule d'après le type et le montant de l'inscription."),
                Marche("Inscription", "", false, Inscription), Marche("Créance", "", false, Creance), Marche("Créanciers", "", false, Creanciers),
                Marche("Débiteurs", "", false, Debiteurs), Marche("Biens concernés", "", false, Biens), Marche("Mentions et commentaires", "", false, [.. Mentions, .. Commentaires]),
            ],
            Lignes = Exemples,
        },
        new DescripteurEcran
        {
            Code = "PROC_REN", Titre = "Renouveler une inscription", Sujet = "inscriptions renouvelables", Forme = FormeEcran.Fiche, Rang = 2, Valider = "Renouveler",
            Recherche = "Numéro d'inscription, débiteur, SIREN, créancier…", Criteres = Criteres, Etats = Etats("Renouvelée"), Groupes = Groupes, Colonnes = Colonnes,
            Sections =
            [
                Marche("Nouvelle inscription", "Ce que le renouvellement créera. Son numéro est attribué à l'enregistrement.", false,
                    Champ.Texte("Type"), Champ.Texte("Date d'inscription"), Champ.Texte("Nouvelle péremption"), Champ.Texte("Ancienne inscription")),
                .. Suite("Renouveler", "Sans certificat de mention en marge", "L'article du renouvellement se calcule d'après le type et le montant de l'inscription."),
                Marche("Inscription", "L'inscription à renouveler, en lecture.", false, Inscription),
                Marche("Créance", "La nouvelle inscription reprend tout de l'ancienne. Ce que vous corrigez ici, et dans les étapes suivantes, ne change que la nouvelle.", false, Creance),
                Marche("Créanciers", Listes, false, Creanciers), Marche("Débiteurs", Listes + " Un débiteur ajouté se retrouve par son SIREN.", false, Debiteurs),
                Marche("Biens concernés", Listes, false, [.. Biens, .. Parts]), Marche("Actes", Listes, false, Actes),
                Marche("Mentions et commentaires", Listes + " Seuls les commentaires publiables passent sur la nouvelle inscription.", false, [.. Mentions, .. Commentaires]),
            ],
            Lignes = Exemples,
        },
        new DescripteurEcran
        {
            Code = "PROC_XINS", Titre = "Corriger une inscription", Sujet = "inscriptions en vigueur", Forme = FormeEcran.Fiche, Rang = 2, Valider = "Corriger", ParLot = false,
            Recherche = "Numéro d'inscription, débiteur, SIREN, créancier…", Criteres = Criteres, Etats = Etats("Corrigée"), Groupes = Groupes, Colonnes = Colonnes,
            Sections =
            [
                Marche("Inscription", "Seul ce que vous changez est enregistré. Le numéro et le type ne se corrigent pas.", false, Inscription), Marche("Créance", "", false, Creance),
                Marche("Créanciers", Listes, false, Creanciers), Marche("Débiteurs", Listes + " Un débiteur ajouté se retrouve par son SIREN.", false, Debiteurs),
                Marche("Biens concernés", Listes, false, [.. Biens, .. Parts]), Marche("Actes", Listes + " Pour rattacher un acte à une mention déjà enregistrée, donnez le rang de la mention dans la liste suivante (1 pour la première).", false, ActesEtMention),
                Marche("Mentions et commentaires", Listes + " Une mention sans date prend la date de travail.", false, [.. Mentions, .. Commentaires]),
                Marche("Acteurs et warrant", Listes, false, [.. Acteurs, .. Warrant]),
                Marche("Radiation", "Une date et un texte radient l'inscription ; la case retire une radiation posée à tort.", false,
                    Champ.Date("Date de la radiation"), Champ.Zone("Texte de la radiation"), Champ.Case("Supprimer la radiation")),
                Marche("Éditions", "Un récépissé de correction part au client. La correction n'est pas facturée.", false, Champ.Case("Sans récépissé")),
                Marche("Facturation", "Le destinataire du récépissé. Sans client saisi : le premier créancier de l'inscription.", false, Champ.Client("Client à facturer"), "Références client"),
            ],
            Lignes = Exemples,
        },
    ];
}
