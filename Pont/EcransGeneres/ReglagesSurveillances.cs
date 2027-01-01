namespace RigV3Desktop.Pont.EcransGeneres;

// « RÉGLAGES DES SURVEILLANCES » (RIG v2 : « Paramétrage des surveillances », PROC_SURV_PARAM ; lot 23 du plan-30d57fd7, 31/12/2026) : ce que la console, les relances, les injonctions et les radiations
// d'office lisent pour chaque surveillance. Une surveillance par ligne ; RIG v2 rangeait les mêmes réglages en deux onglets (les surveillances, puis PARAM_RAD « Paramétrage des radiations »).
// Serveur : Serveur/Socle/EcransGeneres/ReglagesSurveillances.cs. Hors de l'opération « Surveillances », qui a ses huit écrans.
public sealed class DomaineReglagesSurveillances : IDomaineEcrans
{
    public IEnumerable<DescripteurEcran> Ecrans() =>
    [
        new DescripteurEcran
        {
            Code = "PROC_SURV_PARAM", Titre = "Réglages des surveillances", Sujet = "surveillances",
            Forme = FormeEcran.Fiche, ParLot = false, Rang = 1,
            Recherche = "Rechercher une surveillance…",
            Criteres = ["Libellé"], Valider = "Enregistrer",
            Etats = [new("AFaire", "Cachée", "saisie-manuelle"), new("EnCours", "En cours", "en-attente"), new("Validee", "Dans la console", "validee")],
            Groupes = ["Surveillances Président", "Surveillances Juge Commis", "Surveillances Greffe"],
            Sections =
            [
                new("Groupe de surveillances", "Ces réglages valent pour toutes les surveillances du groupe.", true,
                    ["Groupe", Champ.Case("Groupe visible dans la console"), "Délai d'injonction", Champ.Case("Lettre au procureur par défaut")]),
                new("Surveillance", "Un champ grisé est un réglage que le greffe n'a pas : sa création relève d'Amitel.", true,
                    [Champ.Case("Visible dans son groupe"), Champ.Case("Relances désactivées"), "Articles de loi", Champ.Zone("Règles métier")]),
                new("Radiation d'office", "L'effet d'une date du dossier sur sa sélection. Un nombre d'éditions vide : aucune édition ; 0 : produite sans être imprimée.", true,
                    [
                        "Délai entre la relance et la radiation", Champ.Liste("Unité du délai", "Jours", "Mois", "Années"),
                        Effet("Date de radiation"), Effet("Date de cessation"), Effet("Date de dissolution"), Effet("Dépôt des comptes postérieur à la relance"),
                        "Délai de levée de mention avant nouvelle radiation (en jours)", Champ.Case("Ne sélectionner que les sociétés déjà relancées par défaut"),
                        "Nombre d'éditions de la MOF", "Nombre d'éditions de la ROF", "Nombre d'éditions du Kbis", "Nombre d'éditions du bordereau", Champ.Case("Envoyer les éditions au coffre-fort du procureur"),
                    ]),
            ],
            Lignes =
            [
                new("Activité réglementée", "SAGREM", "Surveillances Président", "Validee", []), new("Durée de la société expirée", "SDUREE", "Surveillances Juge Commis", "Validee", []),
                new("Commerçant décédé", "S123-124 · relances désactivées", "Surveillances Greffe", "Validee", []), new("Personne morale dissoute", "S123-136 · cachée de la console", "Surveillances Greffe", "AFaire", []),
                new("Commerçant à l'adresse inconnue", "S123-125", "Surveillances Greffe", "Validee", []), new("Dépôt des comptes annuels", "SDCA", "Surveillances Président", "Validee", []),
            ],
        },
    ];

    private static ChampEcran Effet(string libelle) => Champ.Liste(libelle, "Aucun effet", "Avertissement", "Blocage");
}
