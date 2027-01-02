namespace RigV3.Serveur.Import;

/// <summary>
/// LA COMPTABILITE DU GREFFE (lot 23 du plan-ed72ac5b, 31/12/2026). Base/migrations/FAC-004 ; modele-cible.md § 4.12. Un compte, un journal et un exercice se designent par leur code, comme
/// dans RIG v2. Les ecritures et les fournisseurs qui designent un compte disparu du plan gardent leur numero : le compte est ajoute, inactif.
/// </summary>
public static class Comptabilite
{
    public sealed record Table(string V2, string V3, string CleV2, (string V2, string V3)[] Colonnes) : CarteTable(V2, V3, CleV2, Colonnes)
    {
        public override string Schema => "fac";
    }

    public static readonly Table Compte = new("COMPTA_COMPTE", "Compte", "CCPTE_NUMERO_COMPTE",
    [
        ("CCPTE_NUMERO_COMPTE", "Code"), ("CCPTE_LIBELLE", "Libelle"), ("CCPTE_NATURE", "Nature"), ("CCPTE_CENTRALISABLE", "EstCentralisable"), ("CCPTE_POINTABLE", "EstPointable"),
        ("CCPTE_SENS_SAISIE", "SensSaisie"), ("CCPTE_ID_TVA", "IdTauxTva"), ("CCPTE_DATE_SOMMEIL", "EnSommeilLe"), ("CCPTE_ID_UTILISATEUR", "IdCompte"), ("CCPTE_DATE_MODIF", "ModifieLe"),
        ("CCPTE_BLOC_NOTES", "BlocNotes"), ("CCPTE_SOLDE_EN_BANQUE", "SoldeEnBanque"), ("CCPTE_REPORT_AUTO", "EstReportAuto"), ("CCPTE_PRIVE", "EstPrive"),
    ])
    {
        EstListe = true, Filtre = "f.EstActif = 1", Liens = ["IdTauxTva", "IdCompte"], Sommes = ["SoldeEnBanque"], Jointure = Clients.AgentConnu("CCPTE_ID_UTILISATEUR"),
        HorsListe = new([new("COMPTA_LIGNE_ECRITURE", "CLECR_NUMERO_COMPTE"), new("COMPTA_LIGNE_MODELE", "CLMOD_NUMERO_COMPTE"), new("COMPTA_FOURNISSEUR", "CFOUR_NUMERO_COMPTE_ASSOCIE", "CFOUR_NUMERO_COMPTE_ASSOCIE <> ''"),
            new("COMPTA_JOURNAL", "CJOUR_COMPTE_CONTREPARTIE", "CJOUR_COMPTE_CONTREPARTIE <> ''")]),
        Conversions = new() { ["CCPTE_ID_TVA"] = ZeroEnNull, ["CCPTE_ID_UTILISATEUR"] = LAgent, ["CCPTE_REPORT_AUTO"] = Non, ["CCPTE_PRIVE"] = Non },
    };

    public static readonly Table Journal = new("COMPTA_JOURNAL", "JournalComptable", "CJOUR_CODE_JOURNAL",
    [
        ("CJOUR_CODE_JOURNAL", "Code"), ("CJOUR_LIBELLE", "Libelle"), ("CJOUR_CODE_COMPTEUR", "CodeCompteur"), ("CJOUR_COMPTE_CONTREPARTIE", "NumeroCompteContrepartie"), ("CJOUR_NATURE", "Nature"),
        ("CJOUR_LISTE_COMPTES_INTERDITS", "ComptesInterdits"), ("CJOUR_LISTE_COMPTES_FAVORIS", "ComptesFavoris"), ("CJOUR_DATE_CREATION", "CreeLe"), ("CJOUR_DATE_SOMMEIL", "EnSommeilLe"),
        ("CJOUR_ID_UTILISATEUR", "IdCompte"),
    ])
    {
        EstListe = true, Filtre = "f.EstActif = 1", Liens = ["NumeroCompteContrepartie", "IdCompte"], Jointure = Clients.AgentConnu("CJOUR_ID_UTILISATEUR"),
        HorsListe = new([new("COMPTA_LIGNE_ECRITURE", "CLECR_CODE_JOURNAL"), new("COMPTA_LIGNE_MODELE", "CLMOD_CODE_JOURNAL")]),
        Conversions = new() { ["CJOUR_COMPTE_CONTREPARTIE"] = SansBlanc, ["CJOUR_ID_UTILISATEUR"] = LAgent },
    };

    /// <summary>RIG v2 range la cloture au soir (23:59:59) depuis 2024, a minuit avant : le dernier jour de l'exercice, compris, dans les deux cas.</summary>
    public static readonly Table Exercice = new("COMPTA_EXERCICE", "ExerciceComptable", "CEXER_CODE_EXERCICE",
    [
        ("CEXER_CODE_EXERCICE", "Code"), ("CEXER_LIBELLE", "Libelle"), ("CEXER_DATE_OUVERTURE", "DateOuverture"), ("CEXER_DATE_CLOTURE", "DateCloture"), ("CEXER_ETAT_COMPTABLE", "EtatComptable"),
    ])
    { EstListe = true, Conversions = new() { ["CEXER_DATE_OUVERTURE"] = Conversion.JourSeul, ["CEXER_DATE_CLOTURE"] = Conversion.JourSeul } };

    public static readonly Table Compteur = new("COMPTA_COMPTEUR", "CompteurPiece", "CCPTU_CODE_COMPTEUR|CCPTU_CODE_EXERCICE",
        [("CCPTU_CODE_COMPTEUR", "CodeCompteur"), ("CCPTU_CODE_EXERCICE", "CodeExercice"), ("CCPTU_DERNIER_CHRONO_AFFECTE", "DernierNumero")])
    { Liens = ["CodeExercice"], Conversions = new() { ["CCPTU_DERNIER_CHRONO_AFFECTE"] = Zero } };

    public static readonly Table Fournisseur = new("COMPTA_FOURNISSEUR", "Fournisseur", "CFOUR_ID_CFOUR",
        [("CFOUR_ID_CFOUR", "Id"), ("CFOUR_CODE_FOURNISSEUR", "Code"), ("CFOUR_DESIGNATION", "Designation"), ("CFOUR_NUMERO_COMPTE_ASSOCIE", "NumeroCompte")])
    {
        Liens = ["NumeroCompte", "IdAdresse"], Visees = new() { ["IdAdresse"] = "COMPTA_FOURNISSEUR" }, Conversions = new() { ["CFOUR_NUMERO_COMPTE_ASSOCIE"] = SansBlanc },
        Complements = [new("", "IdAdresse", new Conversion("son adresse, ecrite sur sa ligne (rcs.Adresse)", $"CASE WHEN {AdresseEcrite} THEN CFOUR_ID_CFOUR END"))],
    };

    private const string AdresseEcrite = "CONCAT(CFOUR_LIGNE_ADRESSE, CFOUR_SUITE_ADRESSE, CFOUR_CODE_POSTAL, CFOUR_VILLE) <> ''";

    /// <summary>L'adresse d'un fournisseur, ecrite en toutes lettres sur sa ligne. Domaine rcs : la table des adresses.</summary>
    internal static TableImport Adresses => ReglesPersonnes.AdressesEcrites("COMPTA_FOURNISSEUR", "CFOUR_ID_CFOUR", "CFOUR_LIGNE_ADRESSE", "CFOUR_SUITE_ADRESSE", "CFOUR_CODE_POSTAL", "CFOUR_VILLE", AdresseEcrite);

    public static readonly Table Ecriture = new("COMPTA_LIGNE_ECRITURE", "LigneEcriture", "CLECR_ID_LIGNE_ECRITURE",
    [
        ("CLECR_ID_LIGNE_ECRITURE", "Id"), ("CLECR_CODE_EXERCICE", "CodeExercice"), ("CLECR_CODE_JOURNAL", "CodeJournal"), ("CLECR_NUMERO_PIECE", "NumeroPiece"), ("CLECR_NUMERO_COMPTE", "NumeroCompte"),
        ("CLECR_DATE_COMPTABLE", "DateComptable"), ("CLECR_LIBELLE", "Libelle"), ("CLECR_DEBIT", "Debit"), ("CLECR_CREDIT", "Credit"), ("CLECR_REFERENCE", "Reference"), ("CLECR_MODIFIABLE", "EstModifiable"),
        ("CLECR_DATE_POINTAGE", "PointeLe"), ("CLECR_REFERENCE_POINTAGE", "ReferencePointage"), ("CLECR_DATE_ORIGINE", "DateOrigine"),
        ("CLECR_ID_CFOUR_LC", "IdFournisseur"), ("CLECR_DATE_EDITION_LC", "LettreChequeEditeeLe"), ("CLECR_DATE_CREATION", "CreeLe"), ("CLECR_DATE_DERNIERE_MODIFICATION", "ModifieLe"),
        ("CLECR_ID_UTILISATEUR", "IdCompte"),
    ])
    {
        Liens = ["CodeExercice", "CodeJournal", "NumeroCompte", "IdFournisseur", "IdCompte"], Sommes = ["Debit", "Credit"], Jointure = Clients.AgentConnu("CLECR_ID_UTILISATEUR"),
        Ecartees = EcartsDeListe.Ecarter("CLECR_", ("texte d'une ancienne declaration de TVA, qu'aucun ecran ni etat de la V3 ne lit", "TEXTE_VALIDATION_TVA")),
        Conversions = new()
        {
            ["CLECR_DATE_COMPTABLE"] = Conversion.JourSeul, ["CLECR_DATE_ORIGINE"] = Conversion.JourSeul, ["CLECR_DEBIT"] = Zero, ["CLECR_CREDIT"] = Zero, ["CLECR_ID_CFOUR_LC"] = ZeroEnNull,
            ["CLECR_ID_UTILISATEUR"] = LAgent,
        },
    };

    public static readonly Table Modele = new("COMPTA_MODELE", "ModeleEcriture", "CMODL_ID_CMODL",
    [
        ("CMODL_ID_CMODL", "Id"), ("CMODL_LIBELLE", "Libelle"), ("CMODL_DATE_PROCHAINE", "DateProchaine"), ("CMODL_DATE_FIN", "DateFin"), ("CMODL_PERIODE_NOMBRE", "PeriodeNombre"),
        ("CMODL_PERIODE_TYPE", "PeriodeType"),
    ])
    { Conversions = new() { ["CMODL_DATE_PROCHAINE"] = Conversion.JourSeul, ["CMODL_DATE_FIN"] = Conversion.JourSeul } };

    public static readonly Table LigneModele = new("COMPTA_LIGNE_MODELE", "LigneModeleEcriture", "CLMOD_ID_CLMOD",
    [
        ("CLMOD_ID_CLMOD", "Id"), ("CLMOD_ID_CMODL", "IdModeleEcriture"), ("CLMOD_CODE_JOURNAL", "CodeJournal"), ("CLMOD_NUMERO_COMPTE", "NumeroCompte"), ("CLMOD_LIBELLE", "Libelle"), ("CLMOD_DEBIT", "Debit"),
        ("CLMOD_CREDIT", "Credit"), ("CLMOD_REFERENCE", "Reference"), ("CLMOD_ID_CFOUR_LC", "IdFournisseur"), ("CLMOD_DATE_CREATION", "CreeLe"),
    ])
    {
        Liens = ["IdModeleEcriture", "CodeJournal", "NumeroCompte", "IdFournisseur"], Sommes = ["Debit", "Credit"], Conversions = new() { ["CLMOD_ID_CFOUR_LC"] = ZeroEnNull },
    };

    // Proprietes, pas des champs : une carte se construit avant les champs declares sous elle.
    private static Conversion ZeroEnNull => new("0 veut dire aucun", "NULLIF({0}, 0)") { Vides = "{0} = 0" };
    /// <summary>L'agent qui a touche la ligne, sans cle etrangere dans RIG v2 : 0, ou un agent retire depuis, ne designe personne. Mesure le 02/01/2027 : le compte 88000000 de RIG_DEV nomme
    /// l'agent 2, disparu, et l'import entier etait refuse.</summary>
    private static Conversion LAgent => Clients.SiConnu("agt", "l'agent, si RIG v2 l'a encore ; 0 veut dire aucun");
    private static Conversion SansBlanc => new("sans blanc autour ; vide : aucun", "NULLIF(LTRIM(RTRIM({0})), '')") { Vides = "LTRIM(RTRIM({0})) = ''" };
    private static Conversion Non => new("non quand RIG v2 ne le dit pas", "ISNULL({0}, 0)");
    private static Conversion Zero => new("0 quand RIG v2 ne le dit pas", "ISNULL({0}, 0)");

    public static readonly Table[] Tables = [Compte, Journal, Exercice, Compteur, Fournisseur, Ecriture, Modele, LigneModele];
}

public sealed class ReglesCompta : IReglesImport
{
    public string Domaine => "fac";

    public IEnumerable<TableImport> Tables => Comptabilite.Tables.Select(t => t.Regle());
}

public sealed class ReglesAdressesFournisseurs : IReglesImport
{
    public string Domaine => "rcs";

    public IEnumerable<TableImport> Tables => [Comptabilite.Adresses];
}
