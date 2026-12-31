namespace RigV3.Serveur.Import;

/// <summary>
/// LES BANQUES, LES MODES DE PAIEMENT ET LES REGLAGES DE LA FACTURATION (lots 22 et 23 du plan-ed72ac5b, 31/12/2026). Base/migrations/FAC-001 et FAC-003 ; modele-cible.md § 4.9 et 4.10.
/// Les encaissements de RIG v2 (lot 7) designent la banque du greffe par son numero : elle le garde ; celles des expertises en recoivent un neuf. Les ecritures et les paiements du Tresor passent avec
/// les factures, au lot 7.
/// </summary>
public static class Banques
{
    public sealed record Table(string V2, string V3, string CleV2, (string V2, string V3)[] Colonnes) : CarteTable(V2, V3, CleV2, Colonnes)
    {
        public override string Schema => "fac";
    }

    public static readonly Table DuGreffe = new("BANQUE", "Banque", "BANQU_ID_BANQU",
    [
        ("BANQU_ID_BANQU", "Id"), ("BANQU_CODE", "Code"), ("BANQU_NOM", "Nom"), ("BANQU_LIGNE_ADRESSE", "LigneAdresse"), ("BANQU_SUITE_ADRESSE", "SuiteAdresse"), ("BANQU_CODE_POSTAL", "CodePostal"),
        ("BANQU_LOCALITE_POSTALE", "Localite"), ("BANQU_COMPTE", "NumeroCompte"), ("BANQU_JOURNAL", "CodeJournal"), ("BANQU_POUR_LC", "EstPourLettreCheque"), ("BANQU_LC_COMPTEUR", "CompteurLettreCheque"),
        ("BANQU_LC_MODELE", "ModeleLettreCheque"), ("BANQU_POUR_LC_NOTIF", "EstPourLettreChequeNotification"), ("BANQU_POUR_LC_FOUR", "EstPourLettreChequeFournisseur"),
    ])
    {
        EstUneSource = true, Filtre = "f.Usage = N'Greffe'", Complements = [new("", "Usage", Conversion.Constante("Greffe"))],
        Conversions = new() { ["BANQU_COMPTE"] = Conversion.VideEnNull, ["BANQU_JOURNAL"] = Conversion.VideEnNull, ["BANQU_POUR_LC"] = Non, ["BANQU_POUR_LC_NOTIF"] = Non, ["BANQU_POUR_LC_FOUR"] = Non },
    };

    public static readonly Table DesExpertises = new("BANQUE_EXPERTISE", "Banque", "BNQEX_ID_BNQEX",
    [
        ("BNQEX_CODE", "Code"), ("BNQEX_NOM", "Nom"), ("BNQEX_LIGNE_ADRESSE", "LigneAdresse"), ("BNQEX_SUITE_ADRESSE", "SuiteAdresse"), ("BNQEX_CODE_POSTAL", "CodePostal"),
        ("BNQEX_LOCALITE_POSTALE", "Localite"), ("BNQEX_POUR_LC", "EstPourLettreCheque"), ("BNQEX_LC_COMPTEUR", "CompteurLettreCheque"), ("BNQEX_LC_MODELE", "ModeleLettreCheque"), ("BNQEX_DEFAUT", "EstParDefaut"),
    ])
    {
        EstUneSource = true, Filtre = "f.Usage = N'Expertise'", Complements = [new("", "Usage", Conversion.Constante("Expertise"))],
        Conversions = new() { ["BNQEX_POUR_LC"] = Non, ["BNQEX_DEFAUT"] = Non },
    };

    public static readonly Table ModeleLettreCheque = new("CODE_LC_MODELE", "ModeleLettreCheque", "R_CODELCMODEL_VALEUR",
        [("R_CODELCMODEL_VALEUR", "Code"), ("R_CODELCMODEL_LIBELLE_ECRAN", "Libelle"), ("R_CODELCMODEL_UTILISABLE_SAISIE", "EstActif")])
    { EstListe = true, Ecartees = EcartsDeListe.Ecarter("R_CODELCMODEL_", (EcartsDeListe.AncienCode, "SYNONYME")) };

    /// <summary>La banque d'un mode est une ligne de MODE_PAIEMENT_BANQUE, dont le mode est la cle : au plus une par mode.</summary>
    public static readonly Table ModePaiement = new("MODE_PAIEMENT", "ModePaiement", "R_MODEPAIEME_VALEUR",
    [
        ("R_MODEPAIEME_VALEUR", "Code"), ("R_MODEPAIEME_LIBELLE_ECRAN", "Libelle"), ("R_MODEPAIEME_ABREGE_EDIT", "LibelleAbrege"), ("R_MODEPAIEME_SIMPLIFIE_EDIT", "LibelleEdition"),
        ("R_MODEPAIEME_DEVELOPPE_EDIT", "LibelleDeveloppe"), ("R_MODEPAIEME_UTILISABLE_SAISIE", "EstActif"), ("R_MODEPAIEME_TYPE", "TypeMode"), ("R_MODEPAIEME_REMIS_VISIBLE", "EstRemisVisible"),
        ("R_MODEPAIEME_GROUPE", "EstGroupe"),
    ])
    {
        EstListe = true, Liens = ["IdBanque"], Visees = new() { ["IdBanque"] = "BANQUE" }, HorsListe = new([new("CLIENT", "CLIEN_MODE_PAIEMENT", "CLIEN_MODE_PAIEMENT <> ''")]),
        Jointure = "LEFT JOIN dbo.MODE_PAIEMENT_BANQUE AS mbq ON mbq.MODBQ_MODE_PAIEMENT = R_MODEPAIEME_VALEUR",
        Complements = [new("", "IdBanque", new Conversion("la banque du mode (MODE_PAIEMENT_BANQUE)", "mbq.MODBQ_ID_BANQU"))],
        Ecartees = EcartsDeListe.Ecarter("R_MODEPAIEME_",
            (EcartsDeListe.AncienCode, "ISO SYNONYME AMITEL AGORA GAGI PARIS"),
            (EcartsDeListe.AideSaisie, "REC_FREQEXPERT REC_AUTH REC_STOP REC_NIV EMI_FREQEXPERT EMI_AUTH EMI_STOP"),
            (EcartsDeListe.FormeEdition, "EXHAUSTIF_EDIT"), (EcartsDeListe.Suivi, "DATE_CREATION AUTEUR_CREATION DATE_MODIF AUTEUR_MODIF")),
    };

    public static readonly Table TarifBodacc = new("CODE_TARIF_BODACC", "TarifBodacc", "R_CODETARIFB_VALEUR",
    [
        ("R_CODETARIFB_VALEUR", "Code"), ("R_CODETARIFB_LIBELLE_ECRAN", "Libelle"), ("R_CODETARIFB_ABREGE_EDIT", "LibelleAbrege"), ("R_CODETARIFB_SIMPLIFIE_EDIT", "LibelleEdition"),
        ("R_CODETARIFB_DEVELOPPE_EDIT", "LibelleDeveloppe"), ("R_CODETARIFB_UTILISABLE_SAISIE", "EstActif"), ("R_CODETARIFB_MONTANT", "Montant"), ("R_CODETARIFB_MONTANT_RECTIF", "MontantRectificatif"),
        ("R_CODETARIFB_MONNAIE", "Monnaie"),
    ])
    {
        EstListe = true, Sommes = ["Montant", "MontantRectificatif"],
        Ecartees = EcartsDeListe.Ecarter("R_CODETARIFB_",
            (EcartsDeListe.AncienCode, "ISO SYNONYME AMITEL AGORA GAGI PARIS"),
            (EcartsDeListe.AideSaisie, "REC_FREQEXPERT REC_AUTH REC_STOP REC_NIV EMI_FREQEXPERT EMI_AUTH EMI_STOP"),
            (EcartsDeListe.FormeEdition, "EXHAUSTIF_EDIT"), (EcartsDeListe.Suivi, "DATE_CREATION AUTEUR_CREATION DATE_MODIF AUTEUR_MODIF DATE_DESACTIVATION ETAT")),
    };

    public static readonly Table Reglage = new("PARAMETRE_FACTURATION", "ReglageFacturation", "PMFCT_ID_PMFCT",
        [("PMFCT_ID_PMFCT", "Id"), ("PMFCT_IDENTIFIANT", "Code"), ("PMFCT_DATE_MISE_A_JOUR", "DateEffet"), ("PMFCT_LIBELLE", "Libelle"), ("PMFCT_VALEUR", "Valeur")])
    { Conversions = new() { ["PMFCT_DATE_MISE_A_JOUR"] = Conversion.JourSeul } };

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

    public static readonly Table[] Tables = [DuGreffe, DesExpertises, ModeleLettreCheque, ModePaiement, TarifBodacc, Reglage, DemandeTresor, LigneDemandeTresor];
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
