namespace RigV3.Serveur.Import;

/// <summary>
/// CEUX QUI ENTOURENT UNE PROCEDURE COLLECTIVE OU UNE PREVENTION (lot 30 du plan-ed72ac5b, 30/12/2026). Base/migrations/PCOL-004 et suivantes ; modele-cible.md § 4.7 ; mesures et decisions :
/// docs/reconstruction/modele-v3/procedures.md, « Les personnes autour de la procedure ». Ces cartes sont importees avec celles des procedures (<see cref="Procedures.Tables"/>).
/// </summary>
public static class Organes
{
    private static readonly Audiences.Table FonctionOrgane = new("FONCTION_PC", "FonctionOrgane", "R_FONCTIONPC_VALEUR",
    [
        ("R_FONCTIONPC_VALEUR", "Code"), ("R_FONCTIONPC_LIBELLE_ECRAN", "Libelle"), ("R_FONCTIONPC_ABREGE_EDIT", "LibelleAbrege"), ("R_FONCTIONPC_SIMPLIFIE_EDIT", "LibelleEdition"),
        ("R_FONCTIONPC_DEVELOPPE_EDIT", "LibelleDeveloppe"), ("R_FONCTIONPC_UTILISABLE_SAISIE", "EstActif"), ("R_FONCTIONPC_EST_ORGANE_PC", "EstOrgane"), ("R_FONCTIONPC_TYPE_FONCTION", "TypeFonction"),
        ("R_FONCTIONPC_TYPE_COFFRE_EXPERIAN", "TypeCoffre")
    ])
    {
        EstListe = true,
        HorsListe = new([new("ETRE_JUGE_COMM", "ETJCM_FONCTION_PC", "ETJCM_FONCTION_PC <> ''"), new("GERER_PC", "GRRPC_FONCTION_PC", "GRRPC_FONCTION_PC <> ''"), new("INTERVENANT_PC", "INTRP_FONCTION_PC", "INTRP_FONCTION_PC <> ''")]),
        Ecartees = EcartsDeListe.Ecarter("R_FONCTIONPC_",
            (EcartsDeListe.AncienCode, "SYNONYME ISO SYNO_AMITEL SYNO_AGORA SYNO_GAGI SYNO_PARIS SYNO_DEDAL"),
            (EcartsDeListe.Suivi, "DATE_CREATION AUTEUR_CREATION DATE_MODIF AUTEUR_MODIF DATE_DESACTIVATIO ETAT"),
            (EcartsDeListe.AideSaisie, "AIDE_LIGNE CONSIGNES TEXTES_LEGAUX"),
            (EcartsDeListe.FormeEdition, "EXHAUSTIF_EDIT GENRE NOMBRE"),
            ("la frequence des anciens envois a l'expert, vide partout dans RIG_DEV", "REC_FREQEXPERT REC_AUTH REC_STOP REC_NIV EMI_FREQEXPERT EMI_AUTH EMI_STOP")),
    };

    private static readonly Audiences.Table TypeMission = new("CODE_MISSION", "TypeMission", "R_CODEMISSIO_VALEUR",
    [
        ("R_CODEMISSIO_VALEUR", "Code"), ("R_CODEMISSIO_LIBELLE_ECRAN", "Libelle"), ("R_CODEMISSIO_ABREGE_EDIT", "LibelleAbrege"), ("R_CODEMISSIO_SIMPLIFIE_EDIT", "LibelleEdition"),
        ("R_CODEMISSIO_DEVELOPPE_EDIT", "LibelleDeveloppe"), ("R_CODEMISSIO_UTILISABLE_SAISIE", "EstActif")
    ])
    {
        EstListe = true,
        HorsListe = new([new("GERER_PC", "GRRPC_CODE_MISSION", "GRRPC_CODE_MISSION <> ''")]),
        Ecartees = EcartsDeListe.Ecarter("R_CODEMISSIO_",
            (EcartsDeListe.AncienCode, "SYNONYME ISO SYNO_AMITEL SYNO_AGORA SYNO_GAGI SYNO_PARIS"),
            (EcartsDeListe.Suivi, "DATE_CREATION AUTEUR_CREATION DATE_MODIF AUTEUR_MODIF DATE_DESACTIVATION ETAT"),
            (EcartsDeListe.AideSaisie, "AIDE_LIGNE CONSIGNES TEXTES_LEGAUX"),
            (EcartsDeListe.FormeEdition, "EXHAUSTIF_EDIT GENRE NOMBRE")),
    };

    private static readonly Audiences.Table ChangementJuge = new("ETRE_JUGE_COMM_EN_ATTENTE", "ChangementJuge", "ETJCMA_ID_ETJCMA",
    [
        ("ETJCMA_ID_ETJCMA", "Id"), ("ETJCMA_ID_DCJDC", "IdDecision"), ("ETJCMA_ID_PRCLL", "IdProcedure"), ("ETJCMA_ID_JUG_A_REMPLACER", "IdMagistratAncien"), ("ETJCMA_ID_JUG_NOUVEAU", "IdMagistratNouveau"),
        ("ETJCMA_TYPE_CHANGEMENT_JUGE", "Nature"), ("ETJCMA_DATE_CREATION", "CreeLe"), ("ETJCMA_AUTEUR_CREATION", "CreePar"), ("ETJCMA_DATE_ORDOSIGN", "SigneLe"), ("ETJCMA_AUTEUR_ORDOSIGN", "SignePar"),
    ]) { Liens = ["IdProcedure", "IdMagistratAncien", "IdMagistratNouveau"], Visees = new() { ["IdMagistratAncien"] = "JUGE", ["IdMagistratNouveau"] = "JUGE" } };

    /// <summary>Les tables que l'import reprend telles quelles, une ligne V2 pour une ligne neuve.</summary>
    public static readonly Audiences.Table[] Tables = [FonctionOrgane, TypeMission, ChangementJuge];

    // ------------------------------------------------------------------------------------------------ Ce que le code lit, sous les noms de RIG v2

    /// <summary>
    /// Un role tenu par une personne, ou deux tables de RIG v2 dans une : la carte dit ce que le code en LIT (la vue qui rend le nom a cote du role) ; l'import ecrit les tables
    /// (<see cref="ReglesOrganes"/>, <see cref="ReglesPersonnesOrganes"/>).
    /// </summary>
    /// <param name="Neuve">La table du role (« Magistrat »), quand la carte lit une vue.</param>
    public sealed record Role(string V2, string V3, string CleV2, (string V2, string V3)[] Colonnes, string Neuve) : CarteTable(V2, V3, CleV2, Colonnes)
    {
        public override string Schema => Audiences.Schema;
    }

    private static (string, string)[] Sous(string prefixe, params (string V2, string V3)[] colonnes) => [.. colonnes.Select(c => (prefixe + c.V2, c.V3))];

    public static readonly Role
        Juge = new("JUGE", "Juge", "JUG_ID_JUG", Sous("JUG_",
        [
            ("ID_JUG", "Id"), ("ABREGE", "Abrege"), ("CIVILITE", "Civilite"), ("NOM", "Patronyme"), ("PRENOM", "Prenom"), ("STATUT", "Statut"), ("CHAMBRE", "Chambre"), ("SECTION", "Section"),
            ("TEXTE_LIE", "TexteLie"), ("ADRESSE_MAIL", "Courriel"), ("ACTIF", "EstActif"), ("PRESIDENCE_JURIDICTION", "PresidenceJuridiction"), ("PRESIDENCE_AUDIENCE", "PresidenceAudience"),
            ("PRESIDENCE_REFERE", "PresidenceRefere"), ("JUGE_ORDO", "JugeOrdonnances"), ("JUGE_IP", "JugeInjonctions"), ("JUGE_EXPERTISES", "JugeExpertises"), ("JUGE_RAPPORTEUR", "JugeRapporteur"),
            ("JUGE_RCS_COMMERCE", "JugeRcsCommerce"), ("JUGE_RCS_CIVIL", "JugeRcsCivil"), ("JUGE_COMMISSAIRE", "JugeCommissaire"), ("JUGE_COMMISS_SUPPLEANT", "JugeCommissaireSuppleant"),
            ("JUGE_PREVENTION", "JugePrevention"), ("ID_ADRBS", "IdAdresse"), ("TELEPHONE", "Telephone"), ("FAX", "Fax"), ("DATE_DEBUT", "DateDebut"), ("DATE_FIN", "DateFin"), ("BUREAU", "Bureau"),
            ("SIGNATURE_DEMAT_TYPE_INSTANCES", "TypesInstanceSignes"),
        ]), "Magistrat"),
        Parquetier = new("PARQUETIER", "Parquetier", "PRQTR_ID_PRQTR", Sous("PRQTR_",
        [
            ("ID_PRQTR", "Numero"), ("ABREGE", "Abrege"), ("CIVILITE", "Civilite"), ("NOM", "Patronyme"), ("PRENOM", "Prenom"), ("STATUT", "Statut"), ("TEXTE_LIE", "TexteLie"),
            ("ADRESSE_MAIL", "Courriel"), ("ACTIF", "EstActif"), ("ID_ADRBS", "IdAdresse"), ("TELEPHONE", "Telephone"), ("FAX", "Fax"),
        ]), "Magistrat"),
        Mandataire = new("MANDATAIRE_PC", "MandataireNomme", "MNDPC_ID_MNDPC", Sous("MNDPC_",
        [
            ("ID_MNDPC", "Id"), ("ID_ADRBS", "IdAdresse"), ("CIVILITE", "Civilite"), ("NOM", "Denomination"), ("COMPLEMENT_NOM", "ComplementDenomination"), ("ABREGE", "Abrege"),
            ("QUALIF_PROFESSION", "QualificationProfession"), ("ACTIF", "EstActif"), ("ADRESSE_MAIL", "Courriel"), ("TELEPHONE", "Telephone"), ("FAX", "Fax"), ("NOM_COFFRE", "NomCoffre"),
            ("DATE_DEMARRAGE_COFFRE", "DateDebutCoffre"), ("SIREN", "Siren"),
        ]), "MandataireJudiciaire"),
        JugeNomme = new("ETRE_JUGE_COMM", "JugeDesigne", "ETJCM_ID_ETJCM", Sous("ETJCM_",
        [
            ("ID_ETJCM", "Id"), ("ID_JUG", "IdMagistrat"), ("ID_PRCLL", "IdProcedure"), ("FONCTION_PC", "FonctionOrgane"), ("DATE_DEBUT", "DateDebut"), ("DATE_FIN", "DateFin"),
            ("FIN_MISSION", "EstMissionTerminee"), ("ID_PREVE", "IdPrevention"), ("NUM_ORDRE", "Ordre"),
        ]), "OrganeProcedure"),
        MandataireDesigne = new("GERER_PC", "MandataireDesigne", "GRRPC_ID_GRRPC", Sous("GRRPC_",
        [
            ("ID_GRRPC", "Id"), ("ID_MNDPC", "IdMandataireJudiciaire"), ("ID_PRCLL", "IdProcedure"), ("NUM_ORDRE", "Ordre"), ("FONCTION_PC", "FonctionOrgane"), ("CODE_MISSION", "TypeMission"),
            ("DATE_DEBUT", "DateDebut"), ("DATE_FIN", "DateFin"), ("FIN_MISSION", "EstMissionTerminee"), ("ID_PREVE", "IdPrevention"), ("NUMERO_INTERNE", "NumeroInterne"),
        ]), "OrganeProcedure");

    public static readonly Role[] Roles = [Juge, Parquetier, Mandataire, JugeNomme, MandataireDesigne];

    /// <summary>Les civilites que portent les personnes de ces roles, pour la liste ref.Civilite.</summary>
    internal static readonly CodePorte[]
        Civilites = [new("JUGE", "JUG_CIVILITE", "JUG_CIVILITE <> ''"), new("PARQUETIER", "PRQTR_CIVILITE", "PRQTR_CIVILITE <> ''"), new("MANDATAIRE_PC", "MNDPC_CIVILITE", "MNDPC_CIVILITE <> ''")],
        Statuts = [new("JUGE", "JUG_STATUT", "JUG_STATUT <> ''"), new("PARQUETIER", "PRQTR_STATUT", "PRQTR_STATUT <> ''")],
        Qualifications = [new("MANDATAIRE_PC", "MNDPC_QUALIF_PROFESSION", "MNDPC_QUALIF_PROFESSION <> ''")];
}

/// <summary>
/// LE NOM DE CEUX QUI ENTOURENT UNE PROCEDURE : une identite chacun, et sa personne. Rien de RIG v2 ne dit que deux juges, ou un juge et un parquetier, sont la meme personne : chacun la sienne. Un
/// mandataire rejoint une societe deja connue sur deux preuves ensemble, le meme SIREN valide et le meme nom (28 sur 852 en ecrivent un).
/// </summary>
public sealed class ReglesPersonnesOrganes : IReglesImport
{
    public string Domaine => "rcs";

    public IEnumerable<TableImport> Tables => [.. Magistrat("JUGE", "JUG"), .. Magistrat("PARQUETIER", "PRQTR"), Mandataires, NomsMandataires];

    /// <summary>Un magistrat est toujours une personne physique, meme de civilite inconnue (« ND », 160 juges).</summary>
    private static TableImport[] Magistrat(string source, string p) =>
    [
        ReglesSuretes.Personne(source, $"{p}_ID_{p}", "N'Physique'", []),
        ReglesSuretes.Identite(source, $"{p}_ID_{p}", [new($"{p}_CIVILITE", "Civilite", Conversion.VideEnNull), new($"{p}_NOM", "Patronyme"), new($"{p}_PRENOM", "Prenom")], []),
    ];

    private static readonly Reunion[] Connus = ReglesSuretes.MemeSociete("SELECT x.MNDPC_ID_MNDPC AS Id, x.MNDPC_SIREN AS Siren, x.MNDPC_NOM AS Nom FROM dbo.MANDATAIRE_PC AS x");

    private static TableImport Mandataires => ReglesSuretes.Personne("MANDATAIRE_PC", "MNDPC_ID_MNDPC", ReglesSuretes.SelonCivilite("MNDPC_CIVILITE"), Connus);

    private static TableImport NomsMandataires => ReglesSuretes.Identite("MANDATAIRE_PC", "MNDPC_ID_MNDPC",
    [
        new("MNDPC_CIVILITE", "Civilite", Conversion.VideEnNull), new("MNDPC_NOM", "Denomination"), new("MNDPC_COMPLEMENT_NOM", "ComplementDenomination"),
        new("MNDPC_SIREN", "SirenDeclare", Conversion.VideEnNull),
    ], Connus);
}

/// <summary>LES ROLES : qui est juge, parquetier ou mandataire, et qui est nomme dans quelle procedure (<see cref="Organes"/>).</summary>
public sealed class ReglesOrganes : IReglesImport
{
    private const string Adresse = "adresse d'avant ADRESSE_BASE, que la V3 n'a jamais lue", Envois = "le suivi de ses envois est dans edi.EnvoiListe (ReglesInterJuridictions)";

    public string Domaine => Audiences.Schema;

    public IEnumerable<TableImport> Tables => [Juges, Parquetiers, Mandataires, JugesNommes, MandatairesNommes];

    private static ColonneReprise De(string v3, string motif, string expression) => new("", v3, new Conversion(motif, expression));
    private static ColonneReprise SonNom(string cle) => De("IdIdentite", "son nom : l'identite de meme numero V2", cle);

    /// <summary>Les colonnes d'une carte, moins celles du nom, qui vont dans l'identite, et l'identifiant.</summary>
    private static IEnumerable<ColonneReprise> Propres(Organes.Role carte, params string[] videsEnNull)
        => carte.Colonnes.Where(c => c.V3 is not ("Id" or "Numero" or "Civilite" or "Patronyme" or "Prenom" or "Denomination" or "ComplementDenomination" or "Siren"))
            .Select(c => new ColonneReprise(c.V2, c.V3, videsEnNull.Contains(c.V3) ? Conversion.VideEnNull : c.V3 == "DateDebutCoffre" ? Conversion.JourSeul : null));

    private static TableImport Juges => ReglesPersonnes.Regle("pcol.Magistrat", "JUGE", new OrigineV2("JUGE", "JUG_ID_JUG",
        [new("JUG_ID_JUG", "Id"), SonNom("JUG_ID_JUG"), De("EstParquet", "un juge", "CAST(0 AS bit)"), .. Propres(Organes.Juge, "Statut", "Chambre", "Section")])
        { ColonnesEcartees = EcartsDeListe.Ecarter("JUG_", (Adresse, "ADRESSE_BOITE_X SUITE_ADRESSE_X BOITE_POSTALE_X CEDEX_X DIVISION_TERRIT_X"), (Envois, "TOP_EXPERIAN DATE_EXPERIAN")) },
        ("IdIdentite", "JUGE"), ("IdAdresse", "ADRESSE_BASE"), ("Statut", null), ("Chambre", null), ("Section", null));

    /// <summary>Ses numeros et ceux des juges se suivent dans RIG_DEV, pas partout : il en recoit un neuf (regles.md § 8).</summary>
    private static TableImport Parquetiers => ReglesPersonnes.Regle("pcol.Magistrat", "PARQUETIER", new OrigineV2("PARQUETIER", "PRQTR_ID_PRQTR",
        [SonNom("PRQTR_ID_PRQTR"), De("EstParquet", "du parquet", "CAST(1 AS bit)"), .. Propres(Organes.Parquetier, "Statut")])
        { ColonnesEcartees = EcartsDeListe.Ecarter("PRQTR_", (Adresse, "ADRESSE_BOITE_X SUITE_ADRESSE_X BOITE_POSTALE_X CEDEX_X DIVISION_TERRIT_X"), (Envois, "TOP_EXPERIAN DATE_EXPERIAN")) },
        ("IdIdentite", "PARQUETIER"), ("IdAdresse", "ADRESSE_BASE"), ("Statut", null));

    private static TableImport Mandataires => ReglesPersonnes.Regle("pcol.MandataireJudiciaire", null, new OrigineV2("MANDATAIRE_PC", "MNDPC_ID_MNDPC",
        [new("MNDPC_ID_MNDPC", "Id"), SonNom("MNDPC_ID_MNDPC"), .. Propres(Organes.Mandataire, "QualificationProfession")])
        {
            ColonnesEcartees = EcartsDeListe.Ecarter("MNDPC_", (Adresse, "ADRESSE_BOITE_X SUITE_ADRESSE_X BOITE_POSTALE_X CEDEX_X DIVISION_TERRIT_X"),
                ("les cases de sa fiche dans RIG v2 (ce qu'il peut tenir), qu'aucun ecran de la V3 ne lit : sa fonction se lit la ou il est nomme", "MDJ_LIQ COP ADJ CEP MAH_CON"),
                ("cle d'un ancien coffre-fort, vide partout", "CLE_COFFRE_FORT_X")),
        },
        ("IdIdentite", "MANDATAIRE_PC"), ("IdAdresse", "ADRESSE_BASE"), ("QualificationProfession", null));

    private static TableImport JugesNommes => ReglesPersonnes.Regle("pcol.OrganeProcedure", "ETRE_JUGE_COMM", new OrigineV2("ETRE_JUGE_COMM", "ETJCM_ID_ETJCM",
        [new("ETJCM_ID_ETJCM", "Id"), .. Propres(Organes.JugeNomme)]), ("IdProcedure", null), ("IdMagistrat", "JUGE"), ("FonctionOrgane", null));

    /// <summary>50 571 numeros sur 51 125 sont aussi ceux d'un juge nomme : un mandataire nomme en recoit un neuf. Aucune autre table de RIG v2 ne visait l'ancien.</summary>
    private static TableImport MandatairesNommes => ReglesPersonnes.Regle("pcol.OrganeProcedure", "GERER_PC", new OrigineV2("GERER_PC", "GRRPC_ID_GRRPC",
        [.. Propres(Organes.MandataireDesigne, "TypeMission")]), ("IdProcedure", null), ("IdMandataireJudiciaire", null), ("FonctionOrgane", null), ("TypeMission", null));
}
