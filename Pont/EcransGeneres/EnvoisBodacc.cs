namespace RigV3Desktop.Pont.EcransGeneres;

// LES ENVOIS AU BODACC DU REGISTRE (lot 26 du plan-30d57fd7, 01/01/2027). Source faisant foi : RIG v2 2026.6.6, RIG\DLL\Processus\BODACC : BORENV (préparer, contrôler, régler l'envoi
// automatique), BORCOR (régénérer), TRANSBOD (transmettre), XXBORENV (supprimer). Quatre écrans de RIG v2, un seul ici : l'agent suit ses bordereaux d'un groupe à l'autre.
// Lecteur : Serveur/Socle/EcransGeneres/LecteurEnvoisBodacc.cs ; écrivain : EcrivainEnvoisBodacc.cs ; documents : Serveur/Socle/Echanges/DocumentsBodacc.cs.
// Les lignes d'exemple sont fictives : la base du greffe les remplace quand le lecteur répond.
public sealed class DomaineEnvoisBodacc : IDomaineEcrans
{
    private const string APreparer = "À préparer", Prepares = "Préparés, à transmettre", Transmis = "Transmis", Auto = "Envoi automatique";

    public IEnumerable<DescripteurEcran> Ecrans() =>
    [
        new DescripteurEcran
        {
            Code = "PROC_BORENV", Titre = "Envois au BODACC", Sujet = "bordereaux BODACC",
            Forme = FormeEcran.File,
            Recherche = "Rechercher un bordereau…",
            Criteres = ["Formalités jusqu'au", "N° de bordereau", "Type de bordereau", "Transmis entre"],
            ParametresCherchent = true,
            Parametres =
            [
                Champ.Date("Formalités jusqu'au"), "N° de bordereau",
                Champ.Liste("Type de bordereau", "Avis préalables", "A RCS urgents", "B RCS urgents", "A RCS non urgents", "B RCS modifications", "B RCS radiations", "C dépôts de comptes annuels",
                    "Rapports impôt sur les bénéfices (CBC)"),
                Champ.Periode("Transmis entre"), Champ.Liste("Envoi automatique", "Jamais", "Chaque soir", "Chaque soir, jusqu'à J-7", "Le lundi, jusqu'au jour même"),
            ],
            Valider = "Préparer les bordereaux",
            Gestes = ["Préparer les bordereaux", "Transmettre", "Régénérer", "Supprimer", "Changer l'envoi automatique"],
            GroupesGestes = new Dictionary<string, string[]>
            {
                ["Préparer les bordereaux"] = [APreparer], ["Transmettre"] = [Prepares], ["Régénérer"] = [Prepares], ["Supprimer"] = [Prepares], ["Changer l'envoi automatique"] = [Auto],
            },
            EtatsGestes = new Dictionary<string, string[]>
            {
                ["Préparer les bordereaux"] = ["AFaire"], ["Transmettre"] = ["EnCours"], ["Régénérer"] = ["EnCours"], ["Supprimer"] = ["EnCours"], ["Changer l'envoi automatique"] = ["EnAttente"],
            },
            Confirmations = new Dictionary<string, string>
            {
                ["Transmettre"] = "Transmettre {lignes} ? Le prochain envoi électronique au BODACC les prendra, ils ne pourront plus être corrigés.",
                ["Supprimer"] = "Supprimer {lignes} ? Les annonces seront reprises par la prochaine préparation.",
                ["Changer l'envoi automatique"] = "Changer l'envoi automatique de {lignes} ?",
            },
            Rang = 6,
            Etats = [.. EtatsEcran.Trois("À préparer", "À transmettre", "Transmis"), new EtatEcran("EnAttente", "Réglage", "en-attente")],
            Groupes = [APreparer, Prepares, Transmis, Auto],
            Sections =
            [
                Marche("Préparer", "Une ligne par type d'annonces à envoyer, jusqu'à la date choisie (aujourd'hui si elle est vide). Chaque type coché donne un bordereau ; les B urgents et les modifications " +
                    "cochés ensemble n'en font qu'un. Les avis sont contrôlés avant : une seule annonce en erreur, et rien n'est préparé. Une facturation à vérifier n'empêche pas de préparer.", true,
                    Champ.Date("Formalités jusqu'au")),
                Marche("Contrôler, régénérer, supprimer", "Chaque bordereau préparé a sa liste de contrôle, à ouvrir ou imprimer. Après une correction dans un dossier, « Régénérer » récrit ses avis. " +
                    "« Supprimer » rend ses annonces à la prochaine préparation.", false, "N° de bordereau", "Type de bordereau"),
                Marche("Transmettre", "Les bordereaux cochés partent avec le prochain envoi électronique. Le rapport d'envoi est édité.", false, Champ.Periode("Transmis entre")),
                Marche("Envoi automatique", "Ce que le greffe prépare et transmet seul le soir. Une annonce en erreur ou mal facturée est alors laissée de côté.", false,
                    Champ.Liste("Envoi automatique", "Jamais", "Chaque soir", "Chaque soir, jusqu'à J-7", "Le lundi, jusqu'au jour même")),
            ],
            Lignes =
            [
                new("Avis préalables", "3 annonces · du 28/12/2026 au 31/12/2026 · dernier envoi le 24/12/2026", APreparer, "AFaire", []),
                new("A RCS non urgents", "28 annonces · du 21/12/2026 au 31/12/2026 · dernier envoi le 23/12/2026 · 1 facturation à vérifier : D260001234 facturée 88,00 €, transmise 116,00 €", APreparer, "AFaire", []),
                new("Bordereau 26BB/0412", "B RCS modifications · 14 annonces · formalités jusqu'au 30/12/2026 · préparé le 30/12/2026 · demande D260001240", Prepares, "EnCours", []),
                new("Bordereau 26BB/0408", "B RCS radiations · 6 annonces · formalités jusqu'au 23/12/2026 · préparé le 23/12/2026 · transmis le 24/12/2026 · parti au BODACC · demande D260001198", Transmis, "Validee", []),
                new("Urgents : avis préalables, A et B urgents", "Chaque soir", Auto, "EnAttente", []),
                new("Non urgents : A, B et radiations", "Chaque soir, jusqu'à J-7", Auto, "EnAttente", []),
            ],
        },
    ];

    private static MarcheEcran Marche(string titre, string consigne, bool obligatoire, params ChampEcran[] champs) => new(titre, consigne, obligatoire, champs);
}
