using RigV3.Contrats.EcransGeneres;

namespace RigV3Desktop.Pont.EcransGeneres;

/// <summary>
/// L'état d'endettement d'un débiteur (ETAT_ENDETTEMENT), le registre des réquisitions (RRME) et les statistiques des nantissements (STATNANTI) de RIG v2 ; lot 8 du plan-502d009e, 30/12/2026.
/// Lecteurs : Serveur/Socle/EcransGeneres/LecteurEtatsEndettement.cs ; gestes : EcrivainEtatsEndettement.cs ; calcul et documents : Serveur/Socle/Editions/FluxEtatEndettement.cs.
/// </summary>
public sealed class DomaineEtatsEndettement : IDomaineEcrans
{
    /// <summary>La période que l'écran prend quand l'agent n'en choisit pas : le libellé le dit.</summary>
    private const string PeriodeRegistre = "Période (ce mois par défaut)", PeriodeStatistiques = "Période (cette année par défaut)";

    public IEnumerable<DescripteurEcran> Ecrans() =>
    [
        new DescripteurEcran
        {
            Code = "PROC_ETATEND", Titre = "État d'endettement", Sujet = "débiteurs",
            Forme = FormeEcran.File,
            Recherche = "Nom du débiteur, SIREN ou numéro de gestion…",
            Criteres = ["Débiteur", "SIREN", "Numéro de gestion"],
            Valider = "Éditer l'état",
            Gestes = ["Éditer l'état"],
            // Sans inscription, l'état édité est l'état néant ; une entreprise radiée a aussi le sien.
            EtatsGestes = new Dictionary<string, string[]> { ["Éditer l'état"] = ["AFaire", "EnCours", "Validee"] },
            Parametres = [Champ.Case(TypesInscription.Toutes), .. TypesInscription.Cases.Select(c => Champ.Case(c.Libelle))],
            ChoixDeLAction = new("Inscriptions à porter sur l'état", "Cet état n'est pas facturé : pour un client, passez par « Réquisitions ».", TypesInscription.Toutes, [TypesInscription.Libelle("X")!]),
            Invite = "Cherchez un débiteur par son nom, son SIREN ou son numéro de gestion.",
            Rang = 1,
            Etats = EtatsEcran.Trois("Sans inscription", "Avec inscriptions", "Radiée"),
            Groupes = ["En vigueur", "Aucune inscription en vigueur"],
            Sections = [new("État d'endettement", "L'état s'ouvre par « Visualiser » avant d'être imprimé. Sans inscription, c'est un état néant.", false, [])],
            Lignes =
            [
                Ligne("ALPES MENUISERIE", "SIREN 900 100 001 · 2019B00601 · Grenoble · 3 inscriptions", "En vigueur", "EnCours", 0),
                Ligne("BOULANGERIE DU DRAC", "SIREN 900 100 002 · 2020B00588 · Échirolles · 1 inscription", "En vigueur", "EnCours", 0),
                Ligne("CHARTREUSE BOIS", "SIREN 900 100 003 · 2018B02110 · Voiron", "Aucune inscription en vigueur", "AFaire"),
                Ligne("BELLEDONNE SERVICES", "SIREN 900 100 004 · 2021B01984 · Meylan", "Aucune inscription en vigueur", "AFaire"),
                Ligne("GARAGE DU LAC", "SIREN 900 100 005 · 2012B01950 · Vizille · radiée · 2 inscriptions", "En vigueur", "Validee", 0),
                Ligne("ISÈRE CONSEIL", "SIREN 900 100 006 · 2015B00012 · Grenoble · radiée", "Aucune inscription en vigueur", "Validee"),
            ],
        },
        new DescripteurEcran
        {
            Code = "PROC_RRME", Titre = "Registre des réquisitions", Sujet = "états délivrés",
            Forme = FormeEcran.Etat,
            Parametres = [Champ.Periode(PeriodeRegistre)],
            ParametresCherchent = true,
            Colonnes = [Champ.Date("Date"), "N° de demande", "Facture", "Client", "Débiteur", "État demandé"],
            Recherche = "Rechercher un débiteur, un client, une demande, une facture…",
            Criteres = [PeriodeRegistre],
            Valider = "Éditer le registre",
            Gestes = ["Éditer le registre"],
            Rang = 1,
            Etats = EtatsEcran.Trois("Sans facture", "À facturer", "Facturé"),
            Groupes = ["États d'endettement"],
            Sections = [new("Registre", "Un état d'endettement délivré par ligne, à la date de son édition.", false, [])],
            Lignes =
            [
                Etat("2026-03-02", "D2606100012", "F2603001", "Banque des Alpes", "ALPES MENUISERIE", "Toutes les inscriptions"),
                Etat("2026-03-02", "D2606100018", "F2603004", "Étude Martin", "BOULANGERIE DU DRAC", "Sécurité sociale, Trésor public"),
                Etat("2026-03-03", "D2606200007", "", "Document interne", "CHARTREUSE BOIS", "Toutes les inscriptions"),
                Etat("2026-03-04", "D2606300021", "F2603011", "Crédit de l'Isère", "BELLEDONNE SERVICES", "Crédit-bail"),
                Etat("2026-03-05", "D2606400003", "F2603015", "Étude Martin", "GARAGE DU LAC", "Toutes les inscriptions"),
                Etat("2026-03-06", "D2606500009", "", "Document interne", "ISÈRE CONSEIL", "Nantissement du fonds"),
            ],
        },
        new DescripteurEcran
        {
            Code = "PROC_STATNANTI", Titre = "Statistiques des nantissements", Sujet = "types d'inscription",
            Forme = FormeEcran.Etat,
            Parametres = [Champ.Periode(PeriodeStatistiques)],
            ParametresCherchent = true,
            Colonnes =
            [
                "Type d'inscription", Champ.Nombre("Inscriptions"), Champ.Nombre("Un an avant"), "Évolution", Champ.Nombre("Mentions"), Champ.Nombre("Radiations"), "Évol. des radiations",
                Champ.Nombre("Par acte privé"), Champ.Nombre("Par acte notarié"), Champ.Nombre("Par jugement"), Champ.Nombre("Par ordonnance"), Champ.Nombre("Par arrêt"), Champ.Nombre("Par autre acte"),
                Champ.Nombre("États délivrés"),
            ],
            Recherche = "Rechercher un type d'inscription…",
            Criteres = [PeriodeStatistiques],
            Valider = "Éditer les statistiques",
            Gestes = ["Éditer les statistiques"],
            Rang = 1,
            Etats = EtatsEcran.Trois("Aucune inscription", "En baisse sur un an", "Stable ou en hausse"),
            Groupes = ["Types d'inscription"],
            Sections = [new("Statistiques", "Les inscriptions, mentions et radiations de la période, comparées à la même période un an avant, et les états délivrés.", false, [])],
            Lignes =
            [
                Type("Sécurité sociale", "EnCours", "412", "450", "-8%", "12", "388", "-2%", "3", "0", "0", "0", "0", "385", "120"),
                Type("Trésor public", "Validee", "96", "90", "7%", "2", "71", "4%", "1", "0", "0", "0", "0", "70", "118"),
                Type("Crédit-bail", "Validee", "240", "240", "0%", "0", "35", "", "20", "0", "0", "0", "0", "15", "97"),
                Type("Nantissement du fonds de commerce", "EnCours", "74", "81", "-9%", "5", "52", "6%", "8", "30", "1", "0", "0", "13", "141"),
                Type("Privilège du vendeur", "Validee", "18", "11", "64%", "1", "9", "", "1", "7", "0", "0", "0", "1", "104"),
                Type("Warrant", "AFaire", "0", "1", "", "0", "0", "", "0", "0", "0", "0", "0", "0", "60"),
            ],
        },
    ];

    private static LigneEcran Ligne(string nom, string precisions, string groupe, string etat, params int[] faites) => new(nom, precisions, groupe, etat, faites);

    private static LigneEcran Etat(string date, string demande, string facture, string client, string debiteur, string article)
        => Ligne(debiteur, $"demande {demande} · {client}", "États d'endettement", facture.Length > 0 ? "Validee" : "AFaire") with { Valeurs = [date, demande, facture, client, debiteur, article] };

    private static LigneEcran Type(string type, string etat, params string[] nombres) => Ligne(type, $"{nombres[0]} inscriptions", "Types d'inscription", etat) with { Valeurs = [type, .. nombres] };
}
