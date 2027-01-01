using System.Globalization;

namespace RigV3Desktop.Pont.EcransGeneres;

// LES DEMANDES D'ORDONNANCE AU TRÉSOR DE RIG v2 (lot 25 du plan-30d57fd7, 01/01/2027). Source faisant foi : RIG v2 2026.6.6,
// RIG\DLL\Processus\PROC_ORDOTPG (droit OTPG) : OPE_NEW_CRITERES et OPE_NEW_RESULTATS (« Nouvelle demande »), OPE_SUIVI_CRITERES et OPE_SUIVI_RESULTATS
// (le suivi, le paiement, la réédition). À ne pas confondre avec les deux fenêtres VB6 de l'Expresso, écrites à part (ExpressoPc.cs) : « Ordonnances au
// Trésor » (PROC_PCORDTRESOR) et « PC demandées au Trésor » (PROC_PCTPG), qui datent les écritures sans tenir de demande.
// Lecteur : Serveur/Socle/EcransGeneres/LecteurDemandesTresor.cs ; écrivain : EcrivainDemandesTresor.cs ; documents : DocumentsDemandeTresor.cs.
// Les lignes d'exemple sont ANONYMES (noms fictifs) : la base du greffe les remplace quand le lecteur répond.
public sealed class DomaineDemandesTresor : IDomaineEcrans
{
    private const string AValider = "PC à demander au Trésor", Demandes = "Demandes au Trésor", PcDemandees = "PC des demandes";

    public IEnumerable<DescripteurEcran> Ecrans() =>
    [
        new DescripteurEcran
        {
            Code = "PROC_ORDOTPG", Titre = "Demandes d'ordonnance au Trésor", Sujet = "demandes au Trésor",
            Forme = FormeEcran.File,
            Recherche = "Rechercher une demande, une PC, un compte…",
            Criteres = ["Vue", "N° PC", "N° de demande", "État de la demande", "Demande validée", "Paiement reçu", "Montant demandé minimum", "Montant demandé maximum",
                        "État de la procédure", "Procédure ouverte ou clôturée", "Forfait", "Mandataire", "Juge-commissaire", "Juge suppléant", "Solde minimum", "Solde maximum"],
            // Les critères typés (listes, périodes, montants) se saisissent parmi les paramètres et partent à la recherche ; ceux des gestes, le lecteur les ignore.
            ParametresCherchent = true,
            Parametres =
            [
                Champ.Liste("Vue", "Suivi des demandes", "PC des demandes", "Nouvelle demande"), "N° PC", "N° de demande",
                Champ.Liste("État de la demande", "En cours", "Transmise", "Payée", "Annulée", "Toutes"), Champ.Periode("Demande validée"), Champ.Periode("Paiement reçu"),
                Champ.Montant("Montant demandé minimum"), Champ.Montant("Montant demandé maximum"),
                Champ.Liste("État de la procédure", "Clôturées", "Ouvertes", "Toutes"), Champ.Periode("Procédure ouverte ou clôturée"), Champ.Liste("Forfait", "Oui", "Non"),
                "Mandataire", "Juge-commissaire", "Juge suppléant", Champ.Montant("Solde minimum"), Champ.Montant("Solde maximum"),
                "Greffier signataire", "Juge affecté", Champ.Date("Date prévue"), "Demande à compléter", Champ.Case("Récapitulatif détaillé"),
                "Mode de paiement", Champ.Date("Date du virement"), "Banque", "N° du titre", "Payeur", "Commentaire", Champ.Case("Clôturer les comptes"),
            ],
            Valider = "Créer la demande",
            Gestes = ["Créer la demande", "Ajouter à la demande", "Retirer de la demande", "Transmettre la demande", "Annuler la demande", "Payer", "Rééditer les documents"],
            GroupesGestes = new Dictionary<string, string[]>
            {
                ["Créer la demande"] = [AValider], ["Ajouter à la demande"] = [AValider], ["Retirer de la demande"] = [PcDemandees],
                ["Transmettre la demande"] = [Demandes], ["Annuler la demande"] = [Demandes], ["Payer"] = [Demandes, PcDemandees], ["Rééditer les documents"] = [Demandes, PcDemandees],
            },
            EtatsGestes = new Dictionary<string, string[]>
            {
                ["Créer la demande"] = ["AFaire"], ["Ajouter à la demande"] = ["AFaire"], ["Retirer de la demande"] = ["AFaire"], ["Transmettre la demande"] = ["AFaire"],
                ["Annuler la demande"] = ["AFaire"], ["Payer"] = ["EnCours"], ["Rééditer les documents"] = ["AFaire", "EnCours", "Validee"],
            },
            Confirmations = new Dictionary<string, string>
            {
                ["Créer la demande"] = "Cette opération va créer une demande d'ordonnance au trésor pour {lignes}. Confirmez-vous ?",
                ["Retirer de la demande"] = "Les ordonnances de {lignes} seront supprimées et leurs numéros réattribués. Confirmez-vous ?",
                ["Transmettre la demande"] = "{lignes} : une PC dont la décision n'est pas encore rendue ne sera plus signable dans ORDOSIGN une fois la demande transmise. Voulez-vous continuer ?",
                ["Annuler la demande"] = "{lignes} : la demande sera annulée, ses ordonnances supprimées et leurs numéros réattribués. Confirmez-vous ?",
                ["Payer"] = "Le montant reçu du Trésor pour {lignes} va être encaissé. Confirmez-vous ?",
            },
            Rang = 6,
            Etats = [.. EtatsEcran.Trois("En cours", "Transmise", "Payée"), new EtatEcran("Rejetee", "Annulée", "rejetee")],
            Groupes = [AValider, Demandes, PcDemandees],
            Sections =
            [
                Marche("Suivi des demandes", "À l'ouverture : les demandes en cours et transmises, une ligne chacune. « PC des demandes » montre les PC qu'elles portent. " +
                    "Un numéro de PC ou de demande cherche dans tous les états (« 12 » se lit 2027TPG0012, pour l'année en cours) ; une période de paiement ajoute les demandes payées.", true,
                    "Vue", "N° PC", "N° de demande", "État de la demande", Champ.Periode("Demande validée"), Champ.Periode("Paiement reçu")),
                Marche("Nouvelle demande", "Les PC dont des frais restent à demander au Trésor : compte actif, mandataire en mission, clôturées si l'état n'est pas choisi. " +
                    "« Créer la demande » crée, pour chaque PC cochée, son ordonnance au rôle et ses documents (ordonnance, code barre, placet, état des frais, récapitulatif, Chorus). " +
                    "« Ajouter à la demande » complète une demande en cours dont aucune décision n'est rendue.", true,
                    "État de la procédure", Champ.Periode("Procédure ouverte ou clôturée"), "Mandataire", "Juge-commissaire", "Greffier signataire", "Juge affecté", Champ.Date("Date prévue"),
                    "Demande à compléter"),
                Marche("Transmettre, retirer, annuler", "Une demande en cours se transmet, même si une décision n'est pas rendue. Tant qu'aucune décision n'a sa minute, une PC s'en retire et " +
                    "la demande s'annule : les ordonnances sont supprimées et leurs numéros rendus.", false, "Case à cocher"),
                Marche("Payer", "Une demande transmise se paie en entier, ou PC par PC (vue « PC des demandes » : le montant reçu se corrige sur chaque ligne). Elle passe « payée » quand le reçu " +
                    "atteint le demandé. Un paiement enregistré ne s'annule pas (logiciel certifié NF525).", false,
                    "Mode de paiement", Champ.Date("Date du virement"), Champ.Montant("Montant reçu"), Champ.Case("Clôturer les comptes")),
            ],
            SaisiesDeLigne = [Champ.Montant("Montant reçu")],
            Lignes =
            [
                Ligne("Demande 0004", $"En cours · du 12/12/2026 · 2 PC · demandé {Euros(174_514)} · reçu {Euros(0)} · solde {Euros(-174_514)}", Demandes, "AFaire"),
                Ligne("Demande 0003", $"Transmise · du 28/11/2026 · transmise le 02/12/2026 · 1 PC · demandé {Euros(87_257)} · reçu {Euros(0)} · solde {Euros(-87_257)}", Demandes, "EnCours"),
                Ligne("Demande 0002", $"Payée · du 10/10/2026 · payée le 20/11/2026 · 1 PC · demandé {Euros(54_020)} · reçu {Euros(54_020)} · solde {Euros(0)}", Demandes, "Validee"),
                Ligne("Demande 0001", $"Annulée · du 02/10/2026 · annulée le 03/10/2026 · 1 PC · demandé {Euros(54_020)} · reçu {Euros(0)} · solde {Euros(-54_020)}", Demandes, "Rejetee"),
                Ligne("PC 2026RJ0080", $"Alpha Bâtiment · demande 0004 (en cours) · demandé {Euros(87_257)} · reçu {Euros(0)}", PcDemandees, "AFaire"),
                Ligne("PC 2025RJ0310", $"Bêta Transports · demande 0003 (transmise) · demandé {Euros(87_257)} · reçu {Euros(0)}", PcDemandees, "EnCours"),
                Ligne("PC 2024RJ0118", $"Epsilon Négoce · à demander {Euros(61_240)} · solde PC {Euros(-61_240)} · clôturée le 04/11/2026 · mandataire Maître Exemple", AValider, "AFaire"),
            ],
        },
    ];

    private static MarcheEcran Marche(string titre, string consigne, bool obligatoire, params ChampEcran[] champs) =>
        new(titre, consigne, obligatoire, champs);

    private static LigneEcran Ligne(string nom, string precisions, string groupe, string etat, params int[] faites) =>
        new(nom, precisions, groupe, etat, faites);

    /// Un montant tenu en centimes entiers (125000 = 1 250,00 €), affiché comme web/src/format.ts (euros, deux décimales).
    private static string Euros(long centimes)
    {
        var signe = centimes < 0 ? "-" : "";
        var entiers = (Math.Abs(centimes) / 100).ToString("N0", CultureInfo.InvariantCulture).Replace(',', ' ');
        return $"{signe}{entiers},{Math.Abs(centimes) % 100:00} €";
    }
}
