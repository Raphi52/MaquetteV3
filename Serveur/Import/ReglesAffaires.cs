namespace RigV3.Serveur.Import;

/// <summary>
/// L'AFFAIRE, L'ARRIVEE ET LES PASSAGES DES AGENTS SUR UNE DEMANDE (lot 29 du plan-ed72ac5b, 28/12/2026). Base/migrations/RCS-015_affaires.sql ; explique : docs/reconstruction/modele-v3/guichet.md.
///
/// Mesure sur RIG_DEV entier le 28/12/2026 (lecture seule) : 3 290 930 affaires, dont 79 197 creees par un agent que RIG v2 a efface depuis, et 438 tenues ouvertes ; 4 541 925 arrivees, 18 sans numero,
/// 8 453 sous un numero deja pris, 1 sans moyen d'arrivee ; 5 075 726 passages, 375 017 pas encore rendus, 14 986 sans agent (des automates).
/// </summary>
public sealed class ReglesAffaires : IReglesImport
{
    public string Domaine => Registre.Schema;

    public IEnumerable<TableImport> Tables => Affaires.Tables.Select(t => t.Regle());
}

/// <summary>Les cartes de l'affaire, de l'arrivee et du passage : l'import, et le SQL de RIG v2 range en donnee, qui y retrouve leurs noms.</summary>
public static class Affaires
{
    /// <summary>L'agent sous son numero de RIG v2, pour un SQL de RIG v2 range en donnee.</summary>
    private static string AgentV2(string colonne) => $"(SELECT cpt.IdV2 FROM soc.Compte AS cpt WHERE cpt.Id = f.{colonne})";

    private static readonly Registre.Table Affaire = new("AFFAIRE", "Affaire", "AFFRE_ID_AFFRE",
    [
        ("AFFRE_ID_AFFRE", "Id"), ("AFFRE_LIBELLE", "Libelle"), ("AFFRE_NOTE_INTERNE", "NoteInterne"), ("AFFRE_ID_CLIEN", "IdClient"), ("AFFRE_ID_UTLST_CREATION", "IdCompteCreateur"),
        ("AFFRE_ID_UTLST_EN_COURS", "IdCompteEnCours"), ("AFFRE_INPI_MONTANT_TTC", "MontantInpi"), ("AFFRE_WALLI_MONTANT_TTC", "MontantPortefeuille"), ("AFFRE_DATE_CREATION", "CreeLe"),
    ])
    {
        Liens = ["IdClient", "IdCompteCreateur", "IdCompteEnCours"], Sommes = ["MontantInpi", "MontantPortefeuille"],
        Jointure = "LEFT JOIN (SELECT utl.UTLST_ID_UTLST AS Id FROM dbo.UTILISATEUR AS utl) AS createur ON createur.Id = AFFRE_ID_UTLST_CREATION " + Clients.ClientConnu("AFFRE_ID_CLIEN"),
        Conversions = new()
        {
            ["AFFRE_ID_UTLST_CREATION"] = new("l'agent, si RIG v2 l'a encore", "CASE WHEN createur.Id IS NOT NULL THEN {0} END") { Vides = "createur.Id IS NULL" },
            ["AFFRE_ID_CLIEN"] = Clients.LeClient,
        },
        Rendues = new() { ["AFFRE_ID_UTLST_CREATION"] = AgentV2("IdCompteCreateur"), ["AFFRE_ID_UTLST_EN_COURS"] = AgentV2("IdCompteEnCours") },
    };

    private static readonly Registre.Table Arrivee = new("ARRIVEE", "Arrivee", "ARRV_ID_ARRV",
    [
        ("ARRV_ID_ARRV", "Id"), ("ARRV_NUM_ARRIVEE", "NumeroArrivee"), ("ARRV_MODE_ARRIVEE", "ModeArrivee"), ("ARRV_DATEHEURE", "ArriveeLe"), ("ARRV_NOM", "Nom"),
        ("ARRV_REFERENCES", "ReferenceExpediteur"), ("ARRV_CASE_COURRIER", "CaseCourrier"), ("ARRV_PAIEMENT_JOINT", "EstPaiementJoint"),
    ])
    {
        Liens = ["ModeArrivee"], Numeros = ["NumeroArrivee"], Conversions = new() { ["ARRV_MODE_ARRIVEE"] = Conversion.VideEnNull },
    };

    private static readonly Registre.Table Passage = new("LIGNE_RAPP_GENE", "DemandePassage", "LRPGN_ID_LRPGN",
    [
        ("LRPGN_ID_LRPGN", "Id"), ("LRPGN_ID_DMND", "IdDemande"), ("LRPGN_NUM_LIGNE", "Ordre"), ("LRPGN_ID_UTLST", "IdCompte"), ("LRPGN_DATE_EFFECTIVE", "DateEffective"),
        ("LRPGN_HEURE_DEBUT_SAISIE", "DebuteLe"), ("LRPGN_HEURE_FIN", "FiniLe"), ("LRPGN_ETAT_DEMANDE_SORTIE", "EtatSortie"), ("LRPGN_SERVEUR_APPLI", "Poste"),
    ])
    {
        Liens = ["IdDemande", "IdCompte"], Conversions = new() { ["LRPGN_DATE_EFFECTIVE"] = Conversion.JourSeul, ["LRPGN_ETAT_DEMANDE_SORTIE"] = Conversion.VideEnNull },
        Rendues = new() { ["LRPGN_ID_UTLST"] = AgentV2("IdCompte"), ["LRPGN_ETAT_DEMANDE_SORTIE"] = "ISNULL(f.EtatSortie, N'')" },
    };

    /// <summary>Ce que <see cref="ModeleNeuf"/> en garde.</summary>
    public static readonly Registre.Table[] Tables = [Affaire, Arrivee, Passage];
}
