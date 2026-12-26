namespace RigV3Desktop.Pont.EcransGeneres;

// « SURVEILLANCES REÇUES » (INS_S, processus VB6 ; lot 6 du plan-30d57fd7, 25/12/2026) : un organisme de renseignement commercial demande par fichier a etre tenu au courant des privileges pris sur
// une entreprise. L'agent dit de quelle entreprise du greffe il s'agit, ou rejette avec un motif ; toutes decidees, le lot se valide dans RIG. Rien a facturer, rien a imprimer.
// SOURCE : D:\RigApplication\Source\RCS\Exe\Surveillance des inscriptions. Serveur : SurveillancesRecues.cs. Mise en page : celle des inscriptions en masse (EcranInscriptionsMasse.tsx).
public sealed class DomaineSurveillancesRecues : IDomaineEcrans
{
    private const string ATraiter = "AFaire", Traite = "EnCours", Valide = "Validee", Emis = "Emis";

    public IEnumerable<DescripteurEcran> Ecrans() =>
    [
        new DescripteurEcran
        {
            Code = "PROC_INS_S", Titre = "Surveillances reçues", Sujet = "lots de surveillances",
            Forme = FormeEcran.File, ContenuDuLot = "surveillance",
            Recherche = "Rechercher un lot, un organisme, une entreprise, un SIREN…",
            Criteres = ["N° lot", "SIREN", "Date d'arrivée à partir du", "Date d'arrivée jusqu'au", "État du lot"],
            Valider = "Valider le lot dans RIG",
            Rang = 1,
            Etats = [new(ATraiter, "À traiter", "a-traiter"), new(Traite, "Traité, à valider", "saisie-manuelle"), new(Valide, "Validé", "validee"), new(Emis, "Émis", "validee")],
            Groupes = ["Lots de surveillances"],
            Gestes = ["Valider le lot dans RIG"],
            EtatsGestes = new Dictionary<string, string[]> { ["Valider le lot dans RIG"] = [Traite] },
            Confirmations = new Dictionary<string, string> { ["Valider le lot dans RIG"] = "Valider dans RIG maintenant : {lignes} ?" },
            Sections =
            [
                new("Lot", "Un lot vient d'un seul organisme. Toutes ses surveillances acceptées ou rejetées, il se valide dans RIG ; validé, il ne se modifie plus.", false,
                    ["N° lot", "Créancier", "Date d'arrivée", Champ.Texte("État")]),
                new("Inscriptions du lot", "Les surveillances demandées et la décision prise sur chacune.", false, [Champ.Tableau("Inscriptions")]),
                new("Inscription reçue", "Ce que l'organisme a demandé.", false, ["N° reçu", "Type", "SIREN reçu", "Date de la demande", "Référence du client", "Adresse reçue"]),
                new("Débiteur", "L'entreprise du greffe à surveiller, ou une nouvelle entreprise.", false,
                    ["SIREN", Champ.Texte("Civilité"), "Dénomination", "Désignation", "Patronyme", "Prénoms", "Entreprise retenue", Champ.Case("Nouvelle entreprise"), "Adresse retenue"]),
                new("Entreprises trouvées", "Les entreprises du greffe qui ressemblent à celle demandée : son SIREN d'abord, puis son nom.", false, [Champ.Tableau("Entreprises")]),
                new("Décision", "Accepter ou rejeter ; un rejet porte son motif.", false, [Champ.Liste("Décision", "Acceptée", "Rejetée"), Champ.Texte("Motif de rejet")]),
                new("Listes", "Les motifs de rejet et les civilités du greffe.", false, [Champ.Tableau("Motifs de rejet"), Champ.Tableau("Civilités")]),
            ],
            // Les cellules de chaque ligne (SurveillancesRecues.cs, Valeurs) : la recherche les lit.
            Colonnes = ["N° lot", "Organisme", "Date d'arrivée", Champ.Nombre("À traiter"), Champ.Nombre("Acceptées"), Champ.Nombre("Rejetées"), "Traité par"],
            // Demonstration ANONYME : noms fictifs, jamais des donnees reelles.
            Lignes =
            [
                L("00900101", "ORGANISME EXEMPLE", "02/03/2026", 3, 0, 0, ATraiter), L("00900102", "ORGANISME EXEMPLE", "02/03/2026", 1, 1, 0, ATraiter), L("00900103", "RENSEIGNEMENT FICTIF", "27/02/2026", 0, 4, 1, Traite),
                L("00900104", "ORGANISME EXEMPLE", "26/02/2026", 0, 2, 0, Valide), L("00900105", "RENSEIGNEMENT FICTIF", "20/02/2026", 0, 3, 0, Valide), L("00900106", "ORGANISME EXEMPLE", "18/02/2026", 0, 1, 1, Emis),
            ],
        },
    ];

    private static LigneEcran L(string numero, string client, string arrive, int attente, int acceptees, int rejetees, string etat)
        => new($"{numero} · {client}", $"{arrive} · {attente} à traiter · {acceptees} acceptée{(acceptees > 1 ? "s" : "")} · {rejetees} rejetée{(rejetees > 1 ? "s" : "")}", "Lots de surveillances", etat, [])
            { Valeurs = [numero, client, string.Join("-", arrive.Split('/').Reverse()), $"{attente}", $"{acceptees}", $"{rejetees}", ""] };
}
