namespace RigV3Desktop.Pont.EcransGeneres;

// « INSCRIPTIONS EN MASSE » (INS_M, processus VB6 ; lot 11 du plan-9ec7f16d, 23/12/2026) : les lots d'inscriptions que les creanciers envoient par fichier
// (credit-bail, location, reserve de propriete, securite sociale). L'agent n'y SAISIT pas l'inscription : il controle ce qu'il a recu, ligne par ligne -- quelle
// entreprise du greffe est le debiteur, accepter ou rejeter --, valide le lot dans RIG, facture et imprime les bordereaux. La saisie a la main d'un lot est
// l'autre ecran, « Inscriptions d'endettement » en mode « Par lot » (CINSM, Inscriptions.cs).
// SOURCE : D:\RigApplication\Source\RCS\Exe\InscriptionsMasse et VB6\Bin Client Serveur Local\RIG_CliSerL_Inscription. Serveur : EcrivainInscriptionsMasse.cs.
// Mise en page a lui : web/src/ecrans/EcranInscriptionsMasse.tsx (EcranGenere.tsx) ; elle parle au serveur par les gestes communs des ecrans generes.
public sealed class DomaineInscriptionsMasse : IDomaineEcrans
{
    private const string ATraiter = "AFaire", Traite = "EnCours", Valide = "Validee", Facture = "Facture", Emis = "Emis";

    public IEnumerable<DescripteurEcran> Ecrans() =>
    [
        new DescripteurEcran
        {
            Code = "PROC_INS_M", Titre = "Inscriptions en masse", Sujet = "lots d'inscriptions",
            Forme = FormeEcran.File, ContenuDuLot = "inscription",
            Recherche = "Rechercher un lot, un créancier, un débiteur, un SIREN, une facture…",
            Criteres = ["N° lot", "N° inscription", "SIREN débiteur", "Date d'arrivée à partir du", "Date d'arrivée jusqu'au", "État du lot"],
            Valider = "Valider le lot dans RIG",
            Rang = 1,
            Etats = [new(ATraiter, "À traiter", "a-traiter"), new(Traite, "Traité, à valider", "saisie-manuelle"), new(Valide, "Validé, à facturer", "validee"),
                     new(Facture, "Facturé", "en-attente"), new(Emis, "Émis", "validee")],
            Groupes = ["Lots d'inscriptions"],
            Gestes = ["Valider le lot dans RIG", "Facturer les lots", "Imprimer les bordereaux"],
            EtatsGestes = new Dictionary<string, string[]>
            {
                ["Valider le lot dans RIG"] = [Traite], ["Facturer les lots"] = [Valide], ["Imprimer les bordereaux"] = [ATraiter, Traite, Valide, Facture, Emis],
            },
            Confirmations = new Dictionary<string, string> { ["Valider le lot dans RIG"] = "Valider dans RIG maintenant : {lignes} ?" },
            // ListeTypeImpression.vb, « Impression des bordereaux » ; aucune case : le reglage du greffe (IM_EDITER_BORDEREAU).
            Parametres = [Champ.Case("Inscriptions en attente de validation dans RIG"), Champ.Case("Inscriptions validées acceptées"), Champ.Case("Inscriptions validées rejetées"),
                          Champ.Case("Inscriptions réservées")],
            Sections =
            [
                new("Lot", "Un lot vient d'un seul créancier. Toutes ses inscriptions acceptées ou rejetées, il se valide dans RIG ; validé, il ne se modifie plus et se facture.", false,
                    ["N° lot", "Créancier", "Date d'arrivée", Champ.Texte("État"), "N° facture", "Date de travail", "Date de la dernière réception", Champ.Case("Enchaîner sur le lot suivant")]),
                new("Inscriptions du lot", "Les inscriptions reçues et la décision prise sur chacune.", false, [Champ.Tableau("Inscriptions")]),
                new("Inscription reçue", "Ce que le créancier a envoyé : ni le bien, ni le montant, ni la date ne se corrigent ici (« Corriger une inscription » après la validation).", false,
                    ["N° reçu", "Type", Champ.Montant("Montant"), "Monnaie", "Date d'expiration", "Référence du contrat", Champ.Zone("Description du bien"), "N° inscription", "Adresse reçue", "Forme juridique reçue"]),
                new("Débiteur", "L'entreprise du greffe qui est le débiteur, ou une nouvelle entreprise ; son nom et son adresse s'écrivent dans l'inscription.", false,
                    ["SIREN", Champ.Texte("Civilité"), "Dénomination", "Désignation", "Patronyme", "Prénoms", "Nom d'usage", "Forme juridique", "Activité", "Entreprise retenue",
                     Champ.Case("Nouvelle entreprise"), "Adresse retenue"]),
                new("Entreprises trouvées", "Les entreprises du greffe qui ressemblent au débiteur : son SIREN d'abord, puis son nom.", false, [Champ.Tableau("Entreprises")]),
                new("Décision", "Accepter ou rejeter ; un rejet porte son motif. Le commentaire s'écrit dans l'inscription.", false,
                    [Champ.Liste("Décision", "Acceptée", "Rejetée"), Champ.Texte("Motif de rejet"), Champ.Zone("Commentaire"), "Date du commentaire", Champ.Case("Publiable")]),
                new("Listes", "Les motifs de rejet et les civilités du greffe.", false, [Champ.Tableau("Motifs de rejet"), Champ.Tableau("Civilités")]),
            ],
            // Les cellules de chaque ligne (LecteurInscriptionsMasse.cs, Valeurs) : la recherche les lit.
            Colonnes = ["N° lot", "Créancier", "Date d'arrivée", "Type", Champ.Nombre("À traiter"), Champ.Nombre("Acceptées"), Champ.Nombre("Rejetées"), "N° facture", "Traité par"],
            // Demonstration ANONYME : noms fictifs, jamais des donnees reelles.
            Lignes =
            [
                L("E9000101", "BAIL EXEMPLE", "02/03/2026", "Crédit bail", 3, 0, 0, ATraiter), L("E9000102", "LOCATION FICTIVE", "02/03/2026", "Location", 1, 1, 0, ATraiter),
                L("E9000103", "CRÉDIT DE DÉMONSTRATION", "02/03/2026", "Réserve de propriété", 1, 0, 0, ATraiter), L("E9000104", "BAIL EXEMPLE", "27/02/2026", "Crédit bail", 0, 11, 1, Traite),
                L("E9000105", "CAISSE D'ESSAI", "27/02/2026", "Sécurité sociale", 0, 1, 0, Valide), L("E9000106", "LOCATION FICTIVE", "26/02/2026", "Location", 0, 2, 0, Facture),
            ],
        },
    ];

    private static LigneEcran L(string numero, string creancier, string arrive, string type, int attente, int acceptees, int rejetees, string etat)
        => new($"{numero} · {creancier}", $"{arrive} · {type} · {attente} à traiter · {acceptees} acceptée{(acceptees > 1 ? "s" : "")} · {rejetees} rejetée{(rejetees > 1 ? "s" : "")}", "Lots d'inscriptions", etat, [])
            { Valeurs = [numero, creancier, string.Join("-", arrive.Split('/').Reverse()), type, $"{attente}", $"{acceptees}", $"{rejetees}", "", ""] };
}
