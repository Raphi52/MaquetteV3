namespace RigV3.Serveur.Import;

/// <summary>
/// LES BANQUES DES EXPERTISES ET LES DEMANDES DE PAIEMENT AU TRESOR (lot 22 du plan-ed72ac5b, 31/12/2026). Base/migrations/FAC-001 ; modele-cible.md § 4.9. Le lot 23 ajoute la banque du greffe
/// (BANQUE) a fac.Banque ; les ecritures et les paiements du Tresor passent avec les factures, au lot 7.
/// </summary>
public static class Banques
{
    public sealed record Table(string V2, string V3, string CleV2, (string V2, string V3)[] Colonnes) : CarteTable(V2, V3, CleV2, Colonnes)
    {
        public override string Schema => "fac";
    }

    public static readonly Table DesExpertises = new("BANQUE_EXPERTISE", "Banque", "BNQEX_ID_BNQEX",
    [
        ("BNQEX_ID_BNQEX", "Id"), ("BNQEX_CODE", "Code"), ("BNQEX_NOM", "Nom"), ("BNQEX_LIGNE_ADRESSE", "LigneAdresse"), ("BNQEX_SUITE_ADRESSE", "SuiteAdresse"), ("BNQEX_CODE_POSTAL", "CodePostal"),
        ("BNQEX_LOCALITE_POSTALE", "Localite"), ("BNQEX_POUR_LC", "EstPourLettreCheque"), ("BNQEX_LC_COMPTEUR", "CompteurLettreCheque"), ("BNQEX_LC_MODELE", "ModeleLettreCheque"), ("BNQEX_DEFAUT", "EstParDefaut"),
    ])
    {
        EstUneSource = true, Filtre = "f.Usage = N'Expertise'", Complements = [new("", "Usage", Conversion.Constante("Expertise"))],
        Conversions = new() { ["BNQEX_POUR_LC"] = Non, ["BNQEX_DEFAUT"] = Non },
    };

    private static Conversion Non => new("non quand RIG v2 ne le dit pas", "ISNULL({0}, 0)");

    private static readonly Table DemandeTresor = new("TPG_DEMANDE_TRESOR", "DemandeTresor", "TPGDT_ID_TPGDT",
    [
        ("TPGDT_ID_TPGDT", "Id"), ("TPGDT_NUMERO_DEMANDE", "NumeroDemande"), ("TPGDT_ETAT", "Etat"), ("TPGDT_ID_DMND_MERE", "IdDemande"), ("TPGDT_DATE_VALIDATION", "ValideeLe"),
        ("TPGDT_ID_UTLST_VALIDATION", "IdCompteValidation"), ("TPGDT_DATE_TRANSMISSION", "TransmiseLe"), ("TPGDT_DATE_ANNULATION", "AnnuleeLe"), ("TPGDT_ID_UTLST_ANNULATION", "IdCompteAnnulation"),
        ("TPGDT_DATE_ANNUL_PAIEMENT", "PaiementAnnuleLe"), ("TPGDT_ID_UTLST_ANNUL_PAIEMENT", "IdComptePaiementAnnule"),
    ])
    { Liens = ["IdDemande", "IdCompteValidation", "IdCompteAnnulation", "IdComptePaiementAnnule"], Numeros = ["NumeroDemande"] };

    private static readonly Table LigneDemandeTresor = new("TPG_ORDONNANCE", "LigneDemandeTresor", "TPGOR_ID_TPGOR",
    [
        ("TPGOR_ID_TPGOR", "Id"), ("TPGOR_ID_TPGDT", "IdDemandeTresor"), ("TPGOR_ID_DCJDC", "IdDecision"), ("TPGOR_ID_PRCLL", "IdProcedure"), ("TPGOR_TOTAL_DEMANDE", "TotalDemande"), ("TPGOR_TOTAL_PAIEMENT", "TotalPaye"),
    ])
    { Liens = ["IdDemandeTresor", "IdDecision", "IdProcedure"], Sommes = ["TotalDemande", "TotalPaye"] };

    public static readonly Table[] Tables = [DesExpertises, DemandeTresor, LigneDemandeTresor];
}

public sealed class ReglesBanques : IReglesImport
{
    public string Domaine => "fac";

    public IEnumerable<TableImport> Tables => Banques.Tables.Select(t => t.Regle());
}

/// <summary>Les courriers proposes dans un dossier judiciaire (Base/migrations/EDI-220).</summary>
public static class CourriersJudiciaires
{
    public sealed record Table(string V2, string V3, string CleV2, (string V2, string V3)[] Colonnes) : CarteTable(V2, V3, CleV2, Colonnes)
    {
        public override string Schema => "edi";
    }

    public static readonly Table Modele = new("COURRIER_JUDICIAIRE", "CourrierJudiciaire", "COUJU_ID_COUJU",
    [
        ("COUJU_ID_COUJU", "Id"), ("COUJU_CODE", "Code"), ("COUJU_LIBELLE", "Libelle"), ("COUJU_CODE_PRMED", "ParametreEdition"), ("COUJU_WITH_DEST", "AvecDestinataire"), ("COUJU_ACTIF", "EstActif"),
        ("COUJU_TYPE_ENTITE", "TypeEntite"),
    ]);
}

public sealed class ReglesCourriersJudiciaires : IReglesImport
{
    public string Domaine => "edi";

    public IEnumerable<TableImport> Tables => [CourriersJudiciaires.Modele.Regle()];
}
