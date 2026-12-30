namespace RigV3Desktop.Pont.EcransGeneres;

// « CREANCIERS REPERTORIES » (RIG v2 : PROC_CREANREP cree, XCREANREP modifie ; lot 6 du plan-502d009e, 30/12/2026) : les creanciers habituels, un abrege chacun. RIG v2 avait deux
// processus et une etape de choix ; ici, un seul ecran : la liste cherchable a gauche, la fiche a droite, creer et corriger au meme endroit.
// SOURCE : D:\RigApplication\Source\RIG\DLL\Processus\Inscriptions\PROC_CREANREP. Serveur : LecteurCreanciersRepertories.cs, EcrivainCreanciersRepertories.cs.
// Mise en page a lui : web/src/ecrans/EcranCreanciersRepertories.tsx (EcranGenere.tsx) ; elle parle au serveur par les gestes communs des ecrans generes.
public sealed class DomaineCreanciersRepertories : IDomaineEcrans
{
    private const string Morales = "Personnes morales", Physiques = "Personnes physiques";

    public IEnumerable<DescripteurEcran> Ecrans() =>
    [
        new DescripteurEcran
        {
            Code = "PROC_CREANREP", Titre = "Créanciers répertoriés", Sujet = "créanciers",
            Forme = FormeEcran.Referentiel, ParLot = false, Suppression = false,
            Recherche = "Nom, code abrégé, SIREN, adresse…",
            Criteres = ["État"],
            Valider = "Enregistrer",
            Rang = 1,
            Etats = [new("AFaire", "Actif", "validee"), new("EnCours", "Désactivé", "en-attente"), new("Validee", "Enregistré", "validee")],
            Groupes = [Morales, Physiques],
            Colonnes = ["Code abrégé", "Désignation", "SIREN", "Ville", Champ.Nombre("Nombre d'inscriptions"), Champ.Case("Désactivé")],
            Sections =
            [
                new("Créancier", "Le code abrégé le retrouve à la saisie d'une inscription : il est unique.", true,
                    [
                        Champ.Texte("Code abrégé").Requis(), Champ.Liste("Type de créancier", "Personne morale", "Personne physique").Requis(), Code("Civilité", "civilites").Requis(),
                        Champ.Texte("Désignation").Requis(), "Prénoms", "Nom d'usage", Code("Forme juridique", "formes"), "SIREN", Code("Ville du RCS", "greffes"),
                    ]),
                new("Adresse", "Celle que prendront les prochaines inscriptions. Les inscriptions déjà prises gardent la leur.", true,
                    [
                        Champ.Texte("Numéro"), Champ.Texte("Complément du numéro"), Code("Type de voie", "voies"), Champ.Texte("Nom de la voie").Requis(), Champ.Texte("Bâtiment, étage, service"),
                        Champ.Texte("Complément d'adresse"), Champ.Texte("Boîte postale"), Champ.Texte("Code postal"), Champ.Texte("Ville").Requis(), Champ.Texte("Cedex"), Code("Pays", "pays"),
                    ]),
                new("Désactivation", "Un créancier désactivé n'est plus proposé à la saisie ; il reste lisible sur ses inscriptions et peut être réactivé.", false, [Champ.Case("Désactivé")]),
                new("Inscriptions liées", "Les inscriptions où il est créancier, sous le nom inscrit ce jour-là.", false, [Champ.Nombre("Nombre d'inscriptions"), Champ.Tableau("Dernières inscriptions")]),
            ],
            // Demonstration ANONYME : noms fictifs, jamais des donnees reelles.
            Lignes =
            [
                L("BQALPHA", "BANQUE ALPHA", "", "PARIS", 128), L("BAILEX", "BAIL EXEMPLE", "", "LYON", 64), L("CRBETA", "CRÉDIT BETA", "", "LILLE", 31),
                L("LOCFIC", "LOCATION FICTIVE", "", "NANTES", 12), L("ANCBAIL", "ANCIEN BAILLEUR", "", "NICE", 9, desactive: true), L("LDURAND", "DURAND", "", "DIJON", 1, Physiques),
            ],
        },
    ];

    private static ChampEcran Code(string libelle, string liste) => Champ.Texte(libelle) with { ListeDeCodes = liste };

    private static LigneEcran L(string abrege, string nom, string siren, string ville, int inscriptions, string groupe = Morales, bool desactive = false)
        => new(nom, $"{abrege} · {ville} · {inscriptions} inscription{(inscriptions > 1 ? "s" : "")}", groupe, desactive ? "EnCours" : "AFaire", [])
            { Valeurs = [abrege, nom, siren, ville, $"{inscriptions}", desactive ? "oui" : ""] };
}
