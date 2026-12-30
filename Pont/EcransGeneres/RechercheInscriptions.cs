namespace RigV3Desktop.Pont.EcransGeneres;

// « RECHERCHER UNE INSCRIPTION » (PROC_RECHERCHE_INSCRIPTIONS ; lot 3 du plan-502d009e, 30/12/2026) : les inscriptions d'endettement en colonnes, et la fiche de l'une d'elles, en lecture seule.
// SOURCE : D:\RigApplication\Source\RIG\DLL\Processus\Inscriptions\PROC_RECHERCHE_INSCRIPTIONS (la recherche) et PROC_VINS (la fiche). Serveur : LecteurRechercheInscriptions.cs (les regles et
// les ecarts voulus) et EcrivainRechercheInscriptions.cs (les quatre boutons). Page : web/src/ecrans/formes/ResultatsEnColonnes.tsx.
public sealed class DomaineRechercheInscriptions : IDomaineEcrans
{
    public IEnumerable<DescripteurEcran> Ecrans() =>
    [
        new DescripteurEcran
        {
            Code = "PROC_RECHERCHE_INSCRIPTIONS", Titre = "Rechercher une inscription", Forme = FormeEcran.Consultation, Sujet = "inscriptions", Rang = 1,
            Recherche = "Numéro d'inscription, débiteur, SIREN, numéro de gestion ou créancier",
            Criteres = ["Numéro d'inscription", "Nom du débiteur", "SIREN du débiteur", "Numéro de gestion", "Créancier", "Type", "Date d'inscription", "État"],
            Parametres =
            [
                Champ.Texte("Numéro d'inscription"), Champ.Texte("Nom du débiteur"), Champ.Texte("SIREN du débiteur"), Champ.Texte("Numéro de gestion"), Champ.Texte("Créancier"),
                Champ.Periode("Date d'inscription"), Champ.Liste("État", "En vigueur", "Radiées", "Périmées"), Champ.Texte("Type") with { ListeDeCodes = "types" },
            ],
            Valider = "Rechercher",
            Invite = "Sans critère, la liste montre les 50 dernières inscriptions.",
            // Radiée n'est pas « tout va bien » : le vert est à l'inscription en vigueur, une radiée est éteinte (ardoise).
            Etats = [new("AFaire", "En vigueur", "validee"), new("EnCours", "Périmée", "saisie-manuelle"), new("Validee", "Radiée", "en-attente")],
            Groupes = ["Inscriptions"],
            Colonnes =
            [
                Champ.Texte("Numéro"), Champ.Texte("Type"), Champ.Date("Date"), Champ.Texte("État"), Champ.Date("Radiation"), Champ.Date("Péremption"), Champ.Montant("Montant"), Champ.Texte("Débiteur"), Champ.Texte("Créancier"),
            ],
            Gestes = ["Radier", "Renouveler", "Corriger", "Ajouter une mention"],
            Sections =
            [
                new("Inscription", "", false,
                [
                    Champ.Texte("Numéro d'inscription"), Champ.Texte("Type d'inscription"), Champ.Texte("État"), Champ.Date("Date d'inscription"), Champ.Date("Date d'effet"), Champ.Date("Date de péremption"), Champ.Date("Date de radiation"),
                    Champ.Date("Date de diffusion"), Champ.Texte("Numéro au registre"), Champ.Case("Renouvelable"), Champ.Case("Par transfert"),
                ]),
                new("Créance", "", false,
                [
                    Champ.Texte("Montant total"), Champ.Texte("Montant principal"), Champ.Texte("Montant des accessoires"), Champ.Texte("Taux d'intérêt"), Champ.Date("Date d'expiration"), Champ.Date("Date d'échéance"),
                    Champ.Texte("Durée"), Champ.Zone("Créances futures"), Champ.Zone("Clauses particulières"),
                ]),
                new("Débiteurs et créanciers", "", false, [Champ.Tableau("Débiteurs"), Champ.Tableau("Créanciers"), Champ.Tableau("Autres acteurs")]),
                new("Biens concernés", "", false, [Champ.Tableau("Biens"), Champ.Tableau("Parts nanties")]),
                new("Mentions en marge", "", false, [Champ.Tableau("Mentions"), Champ.Tableau("Commentaires")]),
                new("Radiation", "", false, [Champ.Date("Radiée le"), Champ.Zone("Texte de la radiation"), Champ.Texte("Radiation au registre")]),
                new("Renouvellements", "", false, [Champ.Tableau("Chaîne des renouvellements")]),
                new("Actes et warrant", "", false, [Champ.Tableau("Actes"), Champ.Tableau("Warrant")]),
                new("Pièces et éditions", "", false, [Champ.Tableau("Pièces"), Champ.Tableau("Éditions")]),
                new("Historique", "", false, [Champ.Tableau("Ce qui a été fait")]),
            ],
            Lignes =
            [
                L("2026C000412", "Crédit-bail", "2026-03-12", "En vigueur", "", "2031-03-12", "48500.00", "GARAGE DES TILLEULS", "BANQUE DU VAL"),
                L("2025N000087", "Nantissement du fonds de commerce", "2025-06-04", "En vigueur", "", "2035-06-04", "120000.00", "BOULANGERIE MARCHAND", "CRÉDIT DU CENTRE"),
                L("2024S001530", "Privilège de la sécurité sociale", "2024-09-20", "En vigueur", "", "2028-09-20", "9312.40", "TRANSPORTS LEFORT", "URSSAF"),
                L("2020T000218", "Privilège du Trésor", "2020-02-11", "Périmée", "", "2024-02-11", "15780.00", "SARL ATELIER BOIS", "SERVICE DES IMPÔTS"),
                L("2019C003004", "Crédit-bail", "2019-11-28", "Périmée", "", "2024-11-28", "22000.00", "IMPRIMERIE NOVA", "LOCATION PLUS"),
                L("2023S000914", "Privilège de la sécurité sociale", "2023-05-15", "Radiée", "2024-01-09", "2027-05-15", "6400.00", "CAFÉ DE LA GARE", "URSSAF"),
                L("2022N000051", "Nantissement du fonds de commerce", "2022-03-01", "Radiée", "2025-07-18", "2032-03-01", "75000.00", "HÔTEL DU PARC", "BANQUE DU VAL"),
            ],
        },
    ];

    private static LigneEcran L(string numero, string type, string date, string etat, string radiation, string peremption, string montant, string debiteur, string creancier)
        => new(debiteur, $"Inscription {numero} · {type}", "Inscriptions", etat switch { "Radiée" => "Validee", "Périmée" => "EnCours", _ => "AFaire" }, [])
        { Valeurs = [numero, type, date, etat, radiation, peremption, montant, debiteur, creancier] };
}
