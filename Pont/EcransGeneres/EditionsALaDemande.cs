namespace RigV3Desktop.Pont.EcransGeneres;

/// <summary>Les editions a la demande du registre (lot 24 du plan-9ec7f16d, 23/12/2026) : REGR, BODCP avec LBODCP, et TRCJNRET de RIG v2. Leurs gestes : Serveur/Socle/EcransGeneres/EditionsALaDemande.cs.</summary>
public sealed class DomaineEditionsALaDemande : IDomaineEcrans
{
    public IEnumerable<DescripteurEcran> Ecrans() =>
    [
        new DescripteurEcran
        {
            Code = "PROC_REGR", Titre = "Registres du RCS", Sujet = "registres",
            Forme = FormeEcran.Saisie, ParLot = false,
            Recherche = "Rechercher un registre édité, un numéro de demande…",
            Criteres = ["N° de demande", "Date d'édition"],
            Valider = "Éditer le registre",
            Rang = 1,
            Etats = EtatsEcran.Trois("À éditer", "Commencé", "Édité"),
            Groupes = ["Registre chronologique", "Registre des dépôts d'actes", "Registre des formalités certifié", "Registre des dépôts de comptes", "Registre des arrivées des formalités", "Registre général de l'endettement", "Casiers judiciaires par état", "Autre registre"],
            Marches =
            [
                new("Registre", "Le registre chronologique liste les formalités ; le registre certifié leur donne en plus un numéro de registre définitif.", true,
                    [Champ.Liste("Registre à éditer", "Registre chronologique", "Registre des dépôts d'actes", "Registre des formalités certifié", "Registre des dépôts de comptes", "Registre des arrivées des formalités",
                        "Registre général de l'endettement", "Casiers judiciaires par état").Requis()]),
                new("Étendue", "Des dates (une seule suffit pour un jour) ou des numéros. Le registre certifié commence à la fin du précédent : choisissez seulement sa date de fin. Les casiers se prennent à leur date d'envoi.", true,
                    ["Date de début", "Date de fin", "Du n°", "Au n°", Champ.Liste("État des casiers", "rejet casier (à corriger)", "à envoyer par la poste", "à envoyer CJN", "à communiquer juge", "consulter parquet", "régularisation en cours",
                        "modification en cours", "radiation en cours", "pas de casier", "terminer, à archiver")]),
            ],
            Lignes =
            [
                Ligne("registre chrono", "demande D2606500020 · édité le 06/03/2026", "Registre chronologique", "Validee", 0, 1),
                Ligne("registre des dépôts d'actes", "demande D2606500021 · édité le 06/03/2026", "Registre des dépôts d'actes", "Validee", 0, 1),
                Ligne("Registre des formalités certifié : du F26/008801 au F26/008924", "demande D2606400018 · édité le 05/03/2026", "Registre des formalités certifié", "Validee", 0, 1),
                Ligne("registre chrono", "demande D2606400012 · édité le 05/03/2026", "Registre chronologique", "Validee", 0, 1),
                Ligne("registre des dépôts d'actes", "demande D2606400013 · édité le 05/03/2026", "Registre des dépôts d'actes", "Validee", 0, 1),
                Ligne("registre chrono", "demande D2606300009 · commencé le 04/03/2026", "Registre chronologique", "EnCours", 0),
            ],
        },
        new DescripteurEcran
        {
            Code = "PROC_LISTEPC", Titre = "Registre des procédures collectives", Sujet = "registres",
            Forme = FormeEcran.Saisie, ParLot = false,
            Recherche = "Rechercher un registre édité, un numéro de demande…",
            Criteres = ["N° de demande", "Date d'édition"],
            Valider = "Éditer le registre",
            Rang = 1,
            Etats = EtatsEcran.Trois("À éditer", "Commencé", "Édité"),
            Groupes = ["Registre édité", "Registre commencé"],
            Marches =
            [
                new("Procédures", "Le registre liste les procédures qui ont un de ces événements entre les deux dates. Une seule date suffit pour un jour.", true,
                    [
                        Champ.Liste("Événements", "Tous les événements", "Clôtures", "Ouvertures en redressement ou liquidation", "Liquidations après redressement", "Ouvertures et liquidations", "Ouvertures, liquidations et plans",
                                    "Plans", "Sauvegardes", "Ouvertures et sauvegardes", "Rétablissements professionnels", "Traitements de sortie de crise").Requis(),
                        Champ.Date("Date de début").Requis(), "Date de fin",
                    ]),
                new("Juge ou mandataire", "Laissez vide pour toutes les procédures ; sinon, celles de cette personne, tant qu'elle est en mission.", false,
                    [
                        Champ.Liste("Fonction", "Juge-commissaire titulaire", "Juge-commissaire suppléant", "Administrateur judiciaire", "Mandataire ou liquidateur", "Commissaire à l'exécution du plan", "Commissaire-priseur"),
                        "Nom ou abrégé",
                    ]),
            ],
            Lignes =
            [
                Ligne("Liste des 12 procédures collectives du 25/02/2026 au 03/03/2026 - Tous", "demande D2606500030 · édité le 06/03/2026", "Registre édité", "Validee", 0, 1),
                Ligne("Liste des 4 procédures collectives du 03/03/2026 au 03/03/2026 - Clôture", "demande D2606400022 · édité le 05/03/2026", "Registre édité", "Validee", 0, 1),
                Ligne("Liste des 2 procédures collectives du 02/03/2026 au 02/03/2026 - Clôture", "demande D2606300019 · édité le 04/03/2026", "Registre édité", "Validee", 0, 1),
                Ligne("Liste des 17 procédures collectives du 18/02/2026 au 24/02/2026 - Tous", "demande D2605800031 · édité le 27/02/2026", "Registre édité", "Validee", 0, 1),
                Ligne("Liste des 6 procédures collectives du 24/02/2026 au 24/02/2026 - Clôture", "demande D2605700014 · édité le 26/02/2026", "Registre édité", "Validee", 0, 1),
                Ligne("Registre des procédures collectives", "demande D2606300011 · commencé le 04/03/2026", "Registre commencé", "EnCours", 0),
            ],
        },
        new DescripteurEcran
        {
            Code = "PROC_BODCP", Titre = "Parutions au BODACC", Sujet = "annonces parues",
            Forme = FormeEcran.File,
            Recherche = "Rechercher une entreprise, un numéro de gestion…",
            Criteres = ["Numéro de gestion", "N° de parution", "Date de parution"],
            Valider = "Éditer les certificats et leur liste",
            Gestes = ["Éditer les certificats et leur liste", "Éditer les certificats", "Éditer la liste"],
            // Un certificat deja edite se refait (BODCP au menu de RIG v2).
            EtatsGestes = new Dictionary<string, string[]>
            {
                ["Éditer les certificats"] = ["AFaire", "EnCours", "Validee"], ["Éditer la liste"] = ["AFaire", "EnCours", "Validee"],
            },
            Rang = 1,
            Etats = EtatsEcran.Trois("À éditer", "En cours", "Édités"),
            Groupes = ["Certificat à éditer", "Certificat édité"],
            Sections =
            [
                new("Certificat de parution", "Pour une vente de fonds parue : le certificat et sa lettre d'envoi, à l'adresse de la formalité d'origine.", false, []),
                new("Liste des parutions", "Les annonces cochées sur une seule liste, pour le greffe.", false, []),
            ],
            Lignes =
            [
                Ligne("ALPES MENUISERIE", "2026B00601 · BODACC n° 20260041 du 02/03/2026 · annonce 412", "Certificat à éditer", "AFaire"),
                Ligne("BOULANGERIE DU DRAC", "2026B00588 · BODACC n° 20260041 du 02/03/2026 · annonce 415", "Certificat à éditer", "AFaire"),
                Ligne("CHARTREUSE BOIS", "2025B02110 · BODACC n° 20260040 du 27/02/2026 · annonce 398", "Certificat à éditer", "AFaire"),
                Ligne("BELLEDONNE SERVICES", "2025B01984 · BODACC n° 20260039 du 26/02/2026 · annonce 377 · certificat édité le 26/02/2026", "Certificat édité", "Validee"),
                Ligne("GARAGE DU LAC", "2025B01950 · BODACC n° 20260038 du 25/02/2026 · annonce 351 · certificat édité le 25/02/2026", "Certificat édité", "Validee"),
                Ligne("ISÈRE CONSEIL", "2026NI00012 · BODACC n° 20260038 du 25/02/2026 · annonce 352 · certificat édité le 25/02/2026", "Certificat édité", "Validee"),
            ],
        },
        new DescripteurEcran
        {
            Code = "PROC_TRCJNRET", Titre = "Retours du casier judiciaire", Sujet = "casiers revenus",
            Forme = FormeEcran.File,
            Recherche = "Rechercher un numéro de casier, un patronyme…",
            Criteres = ["Numéro de casier", "Patronyme", "Date de retour"],
            Valider = "Éditer les listes",
            Gestes = ["Éditer les listes"],
            EtatsGestes = new Dictionary<string, string[]> { ["Éditer les listes"] = ["AFaire", "EnCours", "Validee"] },
            Rang = 1,
            Etats = EtatsEcran.Trois("À éditer", "En cours", "Édités"),
            Groupes = ["Casier néant", "À communiquer au juge", "Demande rejetée"],
            Sections =
            [
                new("Listes éditées", "Les réponses, les demandes rejetées et les agents commerciaux sans casier : une liste pour chacun, si elle n'est pas vide.", false, []),
            ],
            Lignes =
            [
                Ligne("DUPONT Alice Marie", "casier 2026CJ00101 · 2026A00012 · revenu le 02/03/2026", "Casier néant", "AFaire"),
                Ligne("MARTIN Paul", "casier 2026CJ00102 · 2026AC00004 · agent commercial · revenu le 02/03/2026", "Casier néant", "AFaire"),
                Ligne("BERNARD Lucie", "casier 2026CJ00103 · 2026B00410 · revenu le 02/03/2026", "À communiquer au juge", "AFaire"),
                Ligne("PETIT Jean Louis", "casier 2026CJ00104 · 2026A00009 · revenu le 02/03/2026", "Demande rejetée", "AFaire"),
                Ligne("ROBERT Claire", "casier 2026CJ00098 · 2026A00007 · revenu le 27/02/2026 · liste éditée le 27/02/2026", "Casier néant", "Validee"),
                Ligne("RICHARD Marc", "casier 2026CJ00097 · 2026B00388 · revenu le 27/02/2026 · liste éditée le 27/02/2026", "Casier néant", "Validee"),
            ],
        },
    ];

    private static LigneEcran Ligne(string nom, string precisions, string groupe, string etat, params int[] faites) => new(nom, precisions, groupe, etat, faites);
}
