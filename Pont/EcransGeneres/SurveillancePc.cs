namespace RigV3Desktop.Pont.EcransGeneres;

/// <summary>« Échéances des procédures collectives » (SURVPC de RIG v2, lot 32 du plan-30d57fd7, 02/01/2027) : ce qui est attendu entre deux dates. Lecteur : Serveur/Socle/EcransGeneres/LecteurSurveillancePc.cs,
/// qui cherche avec ces paramètres ; « Éditer la liste » : EcrivainSurveillancePc.cs, qui relit toutes les lignes.</summary>
public sealed class DomaineSurveillancePc : IDomaineEcrans
{
    private const string Evenement = "Évènement attendu", Autre = "Autre évènement (code ou libellé)", Periode = "Période (trente jours par défaut)",
                         Fonction = "Mandataire désigné comme", Mandataire = "Mandataire (abrégé ou nom)", Cloturees = "Procédures clôturées aussi";

    public IEnumerable<DescripteurEcran> Ecrans() =>
    [
        new DescripteurEcran
        {
            Code = "PROC_SURVPC", Titre = "Échéances des procédures collectives", Sujet = "échéances",
            Forme = FormeEcran.Etat, ParametresCherchent = true,
            Parametres =
            [
                Champ.Liste(Evenement, "Fin de période d'observation", "Tous les évènements", "Examen de la clôture", "Fin de plan", "Suppression de la mention du plan", "Date limite après une injonction",
                    "Opposition à une injonction de payer", "Retour de la signification du jugement"),
                Autre, Champ.Periode(Periode),
                Champ.Liste(Fonction, "Administrateur judiciaire", "Commissaire à l'exécution du plan", "Mandataire judiciaire", "Représentant des créanciers", "Liquidateur", "Liquidateur judiciaire",
                    "Représentant, mandataire ou liquidateur"),
                Mandataire, Champ.Case(Cloturees),
            ],
            Criteres = [Evenement, Autre, Periode, Fonction, Mandataire, Cloturees],
            Colonnes = ["Numéro", "Affaire", "Évènement attendu", Champ.Date("Échéance"), "Dernière instance", Champ.Date("Audience")],
            Recherche = "Rechercher une affaire, un numéro…",
            Valider = "Éditer la liste", Gestes = ["Éditer la liste"],
            Rang = 1,
            Etats = EtatsEcran.Trois("Attendue", "En cours", "Survenue"),
            Groupes = ["Procédures collectives", "Instances", "Mesures"],
            Sections = [new("Liste", "Les évènements attendus dans la période et pas encore survenus. Sans choix : les fins de période d'observation des trente jours à venir.", false, [])],
            Lignes =
            [
                Echeance("2025RJ0112", "MENUISERIE DES ALPES", "2026-03-09", "2026F00121", "2026-03-04"), Echeance("2025RJ0118", "GARAGE DU LAC", "2026-03-12", "2026F00130", "2026-03-11"),
                Echeance("2025RJ0121", "BOULANGERIE DU DRAC", "2026-03-18", "2025F00988", "2025-12-17"), Echeance("2025RJ0125", "CHARTREUSE BOIS", "2026-03-24", "", ""),
                Echeance("2025RJ0131", "BELLEDONNE SERVICES", "2026-03-30", "2026F00142", "2026-03-25"),
                Echeance("2025RJ0134", "ATELIER DE LA ROMANCHE", "2026-04-02", "2026F00151", "2026-04-01"),
            ],
        },
    ];

    private static LigneEcran Echeance(string numero, string nom, string le, string instance, string audience)
        => new(nom, $"{numero} · date fin de période d'observation", "Procédures collectives", "AFaire", []) { Valeurs = [numero, nom, "date fin de période d'observation", le, instance, audience] };
}
