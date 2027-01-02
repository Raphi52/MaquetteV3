namespace RigV3Desktop.Pont.EcransGeneres;

// « REJETS SERPENT » (PROC_RSERP ; lot 28 du plan-30d57fd7, 01/01/2027). Source faisant foi : RIG v2 2026.6.6, RIG\DLL\Processus\Inscriptions\PROC_RSERP. Lecteur et écrivain : Serveur/Socle/EcransGeneres/RejetsSerpent.cs.
// Les lignes d'exemple sont fictives : la base du greffe les remplace quand le lecteur répond.
public sealed class DomaineRejetsSerpent : IDomaineEcrans
{
    private const string Identifiee = "Inscription identifiée", NonIdentifiee = "Inscription non identifiée";

    public IEnumerable<DescripteurEcran> Ecrans() =>
    [
        new DescripteurEcran
        {
            Code = "PROC_RSERP", Titre = "Rejets Serpent", Sujet = "rejets d'Experian",
            Forme = FormeEcran.File,
            Recherche = "Numéro d'inscription, SIREN, dénomination…",
            Criteres = ["Numéro d'inscription", "SIREN", "Dénomination", "Afficher aussi les rejets traités"],
            ParametresCherchent = true,
            Parametres = [Champ.Case("Afficher aussi les rejets traités"), "Inscription à corriger"],
            Valider = "Déclarer le rejet traité",
            Gestes = ["Corriger l'inscription", "Corriger une inscription du débiteur", "Déclarer le rejet traité"],
            // Un rejet déjà traité se corrige encore (_MenuRejetsOpening), il ne se déclare plus.
            EtatsGestes = new Dictionary<string, string[]>
            {
                ["Corriger l'inscription"] = ["AFaire", "Validee"], ["Corriger une inscription du débiteur"] = ["AFaire", "Validee"], ["Déclarer le rejet traité"] = ["AFaire"],
            },
            GroupesGestes = new Dictionary<string, string[]>
            {
                ["Corriger l'inscription"] = [Identifiee], ["Corriger une inscription du débiteur"] = [NonIdentifiee], ["Déclarer le rejet traité"] = [Identifiee, NonIdentifiee],
            },
            Confirmations = new Dictionary<string, string> { ["Déclarer le rejet traité"] = "Confirmez-vous que ce rejet a été traité ? {lignes}" },
            Rang = 5,
            Etats = [new("AFaire", "À traiter", "a-traiter"), new("EnCours", "En cours", "en-attente"), new("Validee", "Traité", "validee")],
            Groupes = [Identifiee, NonIdentifiee],
            Sections =
            [
                new("Ce qu'Experian a refusé", "Chaque soir, les inscriptions saisies, modifiées ou radiées partent à Experian. Ce qu'il refuse revient ici, une ligne par erreur, avec la rubrique en cause.", false,
                    ["Rubrique", "Erreur Experian", "N° d'envoi"]),
                new("Corriger", "« Corriger l'inscription » l'ouvre ; une fois corrigée, elle repart dans l'envoi suivant. Quand Experian n'a pas permis de l'identifier, « Corriger une inscription du débiteur » propose celles de ce débiteur : donnez son numéro dans « Inscription à corriger ».", false,
                    ["Inscription à corriger"]),
                new("Déclarer traité", "Le rejet quitte la liste, avec la date et votre nom. « Afficher aussi les rejets traités » le remontre.", false, ["Traité le", "Traité par"]),
            ],
            Lignes =
            [
                new("ALPHA SERVICES · inscription 26990012", "07 - Rubrique obligatoire absente · rubrique PS IQ · SIREN 900 300 001 · compte rendu du 29/12/2026 · envoi n° 412 du 28/12/2026", Identifiee, "AFaire", []),
                new("BÊTA INDUSTRIE", "12 - Code postal erroné · rubrique AA BM · SIREN 900 300 002 · compte rendu du 29/12/2026 · envoi n° 412 du 28/12/2026", NonIdentifiee, "AFaire", []),
                new("DELTA TRANSPORTS · inscription 26990015", "07 - Rubrique obligatoire absente · rubrique PS IR · SIREN 900 300 004 · compte rendu du 29/12/2026 · envoi n° 412 du 28/12/2026", Identifiee, "AFaire", []),
                new("EPSILON BOIS", "31 - Dossier refusé · rubrique AA · SIREN 900 300 005 · compte rendu du 22/12/2026 · envoi n° 408 du 21/12/2026", NonIdentifiee, "AFaire", []),
                new("ZÊTA PRESSE · inscription 26990003", "12 - Code postal erroné · rubrique AA BM · SIREN 900 300 006 · compte rendu du 15/12/2026 · envoi n° 403 du 14/12/2026 · traité le 16/12/2026 par MARTIN Léa", Identifiee, "Validee", []),
                new("GAMMA CONSEIL · inscription 26990007", "07 - Rubrique obligatoire absente · rubrique PS IQ · SIREN 900 300 003 · compte rendu du 22/12/2026 · envoi n° 408 du 21/12/2026 · traité le 23/12/2026 par MARTIN Léa", Identifiee, "Validee", []),
            ],
        },
    ];
}
