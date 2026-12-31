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
        HorsListe = new([new("ETRE_JUGE_COMM", "ETJCM_FONCTION_PC", "ETJCM_FONCTION_PC <> ''"), new("GERER_PC", "GRRPC_FONCTION_PC", "GRRPC_FONCTION_PC <> ''"), new("INTERVENANT_PC", "INTRP_FONCTION_PC", "INTRP_FONCTION_PC <> ''"), new("AUTRE_CHIFFRE", "ACHFF_FONCTION_PC", "ACHFF_FONCTION_PC <> ''")]),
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
    ]) { Liens = ["IdDecision", "IdProcedure", "IdMagistratAncien", "IdMagistratNouveau"], Visees = new() { ["IdMagistratAncien"] = "JUGE", ["IdMagistratNouveau"] = "JUGE" } };

    internal const string AdresseAncienne = "adresse d'avant ADRESSE_BASE, que la V3 n'a jamais lue";

    private static readonly Audiences.Table DebiteurEtendu = new("DEBITEUR_AUTRE", "DebiteurEtendu", "DBTAT_ID_DBTAT",
    [
        ("DBTAT_ID_DBTAT", "Id"), ("DBTAT_ID_PRCLL", "IdProcedure"), ("DBTAT_NUM_ORDRE", "Ordre"), ("DBTAT_ID_DSRCS", "IdDossier"), ("DBTAT_ID_RPRTR", "IdIdentite"), ("DBTAT_NOM_DEBITEUR", "NomDebiteur"),
        ("DBTAT_ID_ADRBS", "IdAdresse"), ("DBTAT_DATE_EXTENSION", "DateExtension"), ("DBTAT_LIEN_PRINCIPALE", "LienProcedure"), ("DBTAT_INSCRIT_REGISTRE_METIER", "EstInscritMetiers"),
        ("DBTAT_NUM_RM", "NumeroMetiers"), ("DBTAT_DEPARTEMENT_RM", "DepartementMetiers"), ("DBTAT_RM_DEPENDANT", "DependanceMetiers"),
    ])
    {
        Liens = ["IdProcedure", "IdDossier", "IdIdentite", "IdAdresse", "LienProcedure"],
        Visees = new() { ["IdDossier"] = LienImport.SelonLaLigne, ["IdIdentite"] = "ENTREPRISE", ["IdAdresse"] = "ADRESSE_BASE" },
        Conversions = new()
        {
            ["DBTAT_ID_DSRCS"] = Conversion.LUnOuLAutre(("DOSSIER_RCS", "DBTAT_ID_DSRCS"), ("NON_INSCRIT", "DBTAT_ID_NINSC")) with { Vides = "DBTAT_ID_DSRCS IS NULL AND DBTAT_ID_NINSC IS NULL" },
            ["DBTAT_LIEN_PRINCIPALE"] = Conversion.VideEnNull,
        },
        Rendues = new()
        {
            ["DBTAT_ID_DSRCS"] = "(SELECT dos.Id FROM rcs.Dossier AS dos WHERE dos.Id = f.IdDossier AND dos.Genre = N'Rcs')",
            ["DBTAT_ID_NINSC"] = "(SELECT dos.NumeroNonInscrit FROM rcs.Dossier AS dos WHERE dos.Id = f.IdDossier)",
        },
        Ecartees = EcartsDeListe.Ecarter("DBTAT_", ("le non-inscrit est le dossier du debiteur (IdDossier)", "ID_NINSC")),
    };

    private static readonly Audiences.Table EtablissementProcedure = new("ETABLISSEMENT_PC", "EtablissementProcedure", "ETBPC_ID_ETBPC",
    [
        ("ETBPC_ID_ETBPC", "Id"), ("ETBPC_ID_PRCLL", "IdProcedure"), ("ETBPC_ID_PREVE", "IdPrevention"), ("ETBPC_ID_DBTAT", "IdDebiteurEtendu"), ("ETBPC_NUM_ORDRE", "Ordre"), ("ETBPC_ID_ADRBS", "IdAdresse"),
        ("ETBPC_TYPE_ADRESSE", "TypeAdresse"), ("ETBPC_COMMERCIAL", "EstCommercial"), ("ETBPC_DATE_DEBUT", "DateDebut"), ("ETBPC_DATE_FIN", "DateFin"), ("ETBPC_ORIGINE_FONDS", "OrigineFonds"),
        ("ETBPC_TEXTE_ORIGINE", "TexteOrigine"), ("ETBPC_MODE_EXPLOITATION", "ModeExploitation"), ("ETBPC_TEXTE_EXPLOITATION", "TexteExploitation"), ("ETBPC_ACTIVITE", "Activite"), ("ETBPC_CODE_NAF", "CodeNaf"),
        ("ETBPC_ENSEIGNE", "Enseigne"), ("ETBPC_SIGLE", "Sigle"), ("ETBPC_NOM_COMMERCIAL", "NomCommercial"), ("ETBPC_NIC", "Nic"), ("ETBPC_NB_SALARIES", "NombreSalaries"), ("ETBPC_CODE_GREFFE", "CodeGreffe"),
        ("ETBPC_NUM_GESTION_HORS_RESSORT", "NumeroGestion"),
    ])
    {
        Liens = ["IdProcedure", "IdPrevention", "IdDebiteurEtendu", "IdAdresse", "TypeAdresse", "OrigineFonds", "ModeExploitation", "CodeNaf", "CodeGreffe"],
        Visees = new() { ["IdAdresse"] = "ADRESSE_BASE" },
        Numeros = ["Nic"],
        Conversions = new()
        {
            ["ETBPC_TYPE_ADRESSE"] = Conversion.VideEnNull, ["ETBPC_ORIGINE_FONDS"] = Conversion.VideEnNull, ["ETBPC_MODE_EXPLOITATION"] = Conversion.VideEnNull, ["ETBPC_CODE_NAF"] = Conversion.VideEnNull,
            ["ETBPC_CODE_GREFFE"] = Conversion.VideEnNull,
        },
        Ecartees = EcartsDeListe.Ecarter("ETBPC_",
            ("etat de la saisie de RIG v2, qu'aucun ecran de la V3 ne lit", "ETAT_INFO"),
            ("destination et plan de licenciement, et l'adresse d'origine : vides partout dans RIG_DEV", "TEXTE_DESTI TEXTE_PLAN SALARIES_PLAN ID_ADRESSE_BASE"),
            (AdresseAncienne, "SUITE_ADRESSE_X TYPE_LIEU_X LIEU_RATTACHE_1_X LIEU_RATTACHE_2_X BOITE_POSTALE_X CEDEX_X DIVISION_TERRIT_X TYPE_LIAISON_2EMEADR_X DEUXIEME_ADRESSE_X")),
    };

    private static readonly Audiences.Table DepotProcedure = new("DEPOT_PC", "DepotProcedure", "DPTPC_ID_DPTPC",
    [
        ("DPTPC_ID_DPTPC", "Id"), ("DPTPC_ID_EVNPR", "IdEvenement"), ("DPTPC_NUM_DEPOT", "NumeroDepot"), ("DPTPC_DATE", "DateDepot"), ("DPTPC_CATEGORIE_DEPOT", "CategorieDepot"),
        ("DPTPC_NUMERO_SOURCE", "NumeroSource"), ("DPTPC_TOP_EXPERIAN", "EstEnvoyeExperian"), ("DPTPC_DATE_EXPERIAN", "EnvoyeExperianLe"),
    ])
    {
        Liens = ["IdEvenement", "CategorieDepot"], Numeros = ["NumeroDepot"], Conversions = new() { ["DPTPC_CATEGORIE_DEPOT"] = Conversion.VideEnNull },
        Ecartees = EcartsDeListe.Ecarter("DPTPC_", ("etat de la saisie de RIG v2, qu'aucun ecran de la V3 ne lit", "ETAT_INFO")),
    };

    /// <summary>Les tables que l'import reprend telles quelles, une ligne V2 pour une ligne neuve.</summary>
    public static readonly Audiences.Table[] Tables = [FonctionOrgane, TypeMission, ChangementJuge, DebiteurEtendu, EtablissementProcedure, DepotProcedure];

    // ------------------------------------------------------------------------------------------------ Ce que le code lit, sous les noms de RIG v2

    /// <summary>
    /// Un role tenu par une personne, ou deux tables de RIG v2 dans une : la carte dit ce que le code en LIT (la vue qui rend le nom a cote du role) ; l'import ecrit les tables
    /// (<see cref="ReglesOrganes"/>, <see cref="ReglesPersonnesOrganes"/>).
    /// </summary>
    /// <param name="Neuve">La table du role (« Magistrat »), quand la carte lit une vue.</param>
    public sealed record Role(string V2, string V3, string CleV2, (string V2, string V3)[] Colonnes, string Neuve) : CarteTable(V2, V3, CleV2, Colonnes)
    {
        /// <summary>Le repertoire est du registre : il sert aussi aux parties et aux creanciers.</summary>
        public override string Schema => Neuve == "Repertoire" ? "rcs" : Audiences.Schema;
    }

    private static (string, string)[] Sous(string prefixe, params (string V2, string V3)[] colonnes) => [.. colonnes.Select(c => (prefixe + c.V2, c.V3))];

    internal const string Acteur = "ActeurProcedure";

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
        ]), "OrganeProcedure"),
        Dirigeant = new("DIRIGEANT_PC", "DirigeantProcedure", "DRGPC_ID_DRGPC", Sous("DRGPC_",
        [
            ("ID_DRGPC", "Id"), ("ID_PRCLL", "IdProcedure"), ("ID_PREVE", "IdPrevention"), ("ID_DBTAT", "IdDebiteurEtendu"), ("NUM_ORDRE", "Ordre"), ("CIVILITE", "Civilite"), ("PATRONYME", "Patronyme"),
            ("PRENOMS", "Prenoms"), ("NOM_USAGE", "NomUsage"), ("DATE_NAISSANCE", "DateNaissance"), ("LIEU_NAISSANCE", "LieuNaissance"), ("DEPARTEMENT_NAISS", "DepartementNaissance"),
            ("ARROND_NAISSANCE", "ArrondissementNaissance"), ("PAYS", "PaysNaissance"), ("NATIONALITE", "Nationalite"), ("DENOMINATION", "Denomination"), ("SIGLE", "Sigle"), ("NUM_SIREN", "Siren"),
            ("ID_ADRBS", "IdAdresse"), ("FONCTION_DIRIGEANT", "FonctionDirigeant"), ("FONCTION_CLAIR", "FonctionEnClair"), ("TEXTE_REPPM", "TexteRepresentation"), ("DATE_ENTREE", "DateDebut"),
            ("DATE_FIN", "DateFin"), ("CODE_GREFFE", "CodeGreffe"), ("NUM_GESTION", "NumeroGestion"), ("TELEPHONE", "Telephone"), ("FAX", "Fax"), ("ADRESSE_MAIL", "Courriel"),
            ("CONSENT_TRANSMISS_ELECT", "EstConsentementElectronique"), ("NUMERO_SOURCE", "NumeroSource"),
        ]), Acteur),
        Entourage = new("ENTOURAGE_PC", "EntourageProcedure", "ERGPC_ID_ERGPC", Sous("ERGPC_",
        [
            ("ID_ERGPC", "Id"), ("ID_PRCLL", "IdProcedure"), ("ID_PREVE", "IdPrevention"), ("NUM_ORDRE", "Ordre"), ("CIVILITE", "Civilite"), ("PATRONYME", "Patronyme"), ("PRENOMS", "Prenoms"),
            ("NOM_USAGE", "NomUsage"), ("DENOMINATION", "Denomination"), ("NUM_SIREN", "Siren"), ("ID_ADRBS", "IdAdresse"), ("ROLE_ENTOURAGE", "RoleEntourage"), ("TELEPHONE", "Telephone"), ("FAX", "Fax"),
            ("ADRESSE_MAIL", "Courriel"), ("NUMERO_SOURCE", "NumeroSource"),
        ]), Acteur),
        Intervenant = new("INTERVENANT_PC", "IntervenantProcedure", "INTRP_ID_INTRP", Sous("INTRP_",
        [
            ("ID_INTRP", "Id"), ("ID_PRCLL", "IdProcedure"), ("NUM_ORDRE", "Ordre"), ("CIVILITE", "Civilite"), ("NOM", "Denomination"), ("COMPLEMENT_NOM", "ComplementDenomination"), ("SIREN", "Siren"),
            ("ID_ADRBS", "IdAdresse"), ("FONCTION_PC", "FonctionOrgane"), ("QUALIF_PROFESSION", "QualificationProfession"), ("ID_INTRPR", "IdRepertoire"), ("DATE_DEBUT", "DateDebut"),
            ("DATE_FIN", "DateFin"), ("TELEPHONE", "Telephone"), ("FAX", "Fax"), ("ADRESSE_MAIL", "Courriel"), ("NUMERO_SOURCE", "NumeroSource"),
        ]), Acteur),
        IntervenantHabituel = new("INTERVENANT_PC_REPER", "IntervenantHabituel", "INTRPR_ID_INTRPR", Sous("INTRPR_",
        [
            ("ID_INTRPR", "Id"), ("ABREGE", "Abrege"), ("CIVILITE", "Civilite"), ("NOM", "Denomination"), ("COMPLEMENT_NOM", "ComplementDenomination"), ("QUALIF_PROFESSION", "QualificationProfession"),
            ("ID_ADRBS", "IdAdresse"), ("ADRESSE_MAIL", "Courriel"), ("TELEPHONE", "Telephone"), ("FAX", "Fax"), ("NOM_COFFRE", "NomCoffre"), ("DATE_DEMARRAGE_COFFRE", "DateDebutCoffre"),
        ]), "Repertoire");

    public static readonly Role[] Roles = [Juge, Parquetier, Mandataire, JugeNomme, MandataireDesigne, IntervenantHabituel, Dirigeant, Entourage, Intervenant];

    private static CodePorte Porte(string table, string colonne) => new(table, colonne, $"{colonne} <> ''");

    /// <summary>Les civilites que portent les personnes de ces roles, pour la liste ref.Civilite.</summary>
    internal static readonly CodePorte[]
        Civilites = [new("JUGE", "JUG_CIVILITE", "JUG_CIVILITE <> ''"), new("PARQUETIER", "PRQTR_CIVILITE", "PRQTR_CIVILITE <> ''"), new("MANDATAIRE_PC", "MNDPC_CIVILITE", "MNDPC_CIVILITE <> ''"),
                     Porte("DIRIGEANT_PC", "DRGPC_CIVILITE"), Porte("ENTOURAGE_PC", "ERGPC_CIVILITE"), Porte("INTERVENANT_PC", "INTRP_CIVILITE"), Porte("INTERVENANT_PC_REPER", "INTRPR_CIVILITE")],
        Statuts = [new("JUGE", "JUG_STATUT", "JUG_STATUT <> ''"), new("PARQUETIER", "PRQTR_STATUT", "PRQTR_STATUT <> ''")],
        Qualifications = [new("MANDATAIRE_PC", "MNDPC_QUALIF_PROFESSION", "MNDPC_QUALIF_PROFESSION <> ''"), Porte("INTERVENANT_PC", "INTRP_QUALIF_PROFESSION"),
                          Porte("INTERVENANT_PC_REPER", "INTRPR_QUALIF_PROFESSION")],
        Pays = [Porte("DIRIGEANT_PC", "DRGPC_PAYS")], Nationalites = [Porte("DIRIGEANT_PC", "DRGPC_NATIONALITE")], Greffes = [Porte("DIRIGEANT_PC", "DRGPC_CODE_GREFFE")],
        Fonctions = [Porte("DIRIGEANT_PC", "DRGPC_FONCTION_DIRIGEANT")], RolesEntourage = [Porte("ENTOURAGE_PC", "ERGPC_ROLE_ENTOURAGE")];
}

/// <summary>
/// LE NOM DE CEUX QUI ENTOURENT UNE PROCEDURE : une identite chacun, et sa personne. Rien de RIG v2 ne dit que deux juges, ou un juge et un parquetier, sont la meme personne : chacun la sienne. Un
/// mandataire rejoint une societe deja connue sur deux preuves ensemble, le meme SIREN valide et le meme nom (28 sur 852 en ecrivent un).
/// </summary>
public sealed class ReglesPersonnesOrganes : IReglesImport
{
    public string Domaine => "rcs";

    public IEnumerable<TableImport> Tables => [.. Magistrat("JUGE", "JUG"), .. Magistrat("PARQUETIER", "PRQTR"), Mandataires, NomsMandataires,
        .. Acteur("DIRIGEANT_PC", "DRGPC_ID_DRGPC", "DRGPC", "DENOMINATION", "PATRONYME",
            [
                .. NomsPhysiques("DRGPC"), new("DRGPC_DATE_NAISSANCE", "DateNaissance"), new("DRGPC_LIEU_NAISSANCE", "LieuNaissance"), new("DRGPC_DEPARTEMENT_NAISS", "DepartementNaissance"),
                new("DRGPC_ARROND_NAISSANCE", "ArrondissementNaissance"), new("DRGPC_PAYS", "PaysNaissance", Conversion.VideEnNull), new("DRGPC_NATIONALITE", "Nationalite", Conversion.VideEnNull),
                new("DRGPC_SIGLE", "Sigle"),
            ], "NUM_SIREN"),
        .. Acteur("ENTOURAGE_PC", "ERGPC_ID_ERGPC", "ERGPC", "DENOMINATION", "PATRONYME", NomsPhysiques("ERGPC"), "NUM_SIREN"),
        .. Acteur("INTERVENANT_PC", "INTRP_ID_INTRP", "INTRP", "NOM", null, [new("INTRP_COMPLEMENT_NOM", "ComplementDenomination")], "SIREN"),
        .. Acteur("INTERVENANT_PC_REPER", "INTRPR_ID_INTRPR", "INTRPR", "NOM", null, [new("INTRPR_COMPLEMENT_NOM", "ComplementDenomination")], null), ReglesOrganes.Habituels];

    private static ColonneReprise[] NomsPhysiques(string p) => [new($"{p}_PATRONYME", "Patronyme"), new($"{p}_PRENOMS", "Prenoms"), new($"{p}_NOM_USAGE", "NomUsage")];

    /// <summary>Un dirigeant, quelqu'un de l'entourage, un intervenant : une personne par ligne. Une societe deja connue du greffe n'est rejointe que sur le meme SIREN valide et le meme nom.</summary>
    private static TableImport[] Acteur(string source, string cle, string p, string denomination, string? patronyme, ColonneReprise[] noms, string? siren)
    {
        var connus = siren is null ? [] : ReglesSuretes.MemeSociete($"SELECT x.{cle} AS Id, x.{p}_{siren} AS Siren, x.{p}_{denomination} AS Nom FROM dbo.{source} AS x");
        var nature = patronyme is null ? ReglesSuretes.SelonCivilite($"{p}_CIVILITE")
            : $"CASE WHEN {p}_CIVILITE = 'PM' OR ISNULL({p}_{patronyme}, '') = '' AND {p}_{denomination} <> '' THEN N'Morale' ELSE N'Physique' END";
        ColonneReprise[] sonSiren = siren is null ? [] : [new($"{p}_{siren}", "SirenDeclare", Conversion.VideEnNull)];
        return
        [
            ReglesSuretes.Personne(source, cle, nature, connus),
            ReglesSuretes.Identite(source, cle, [new($"{p}_CIVILITE", "Civilite", Conversion.VideEnNull), new($"{p}_{denomination}", "Denomination"), .. noms, .. sonSiren], connus),
        ];
    }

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
    private const string Adresse = Organes.AdresseAncienne, Envois = "le suivi de ses envois est dans edi.EnvoiListe (ReglesInterJuridictions)";

    public string Domaine => Audiences.Schema;

    public IEnumerable<TableImport> Tables => [Juges, Parquetiers, Mandataires, JugesNommes, MandatairesNommes, Dirigeants, Entourage, Intervenants];

    private static ColonneReprise De(string v3, string motif, string expression) => new("", v3, new Conversion(motif, expression));
    private static ColonneReprise SonNom(string cle) => De("IdIdentite", "son nom : l'identite de meme numero V2", cle);

    /// <summary>Les colonnes d'une carte, moins celles du nom, qui vont dans l'identite, et l'identifiant.</summary>
    private static IEnumerable<ColonneReprise> Propres(Organes.Role carte, params string[] videsEnNull)
        => carte.Colonnes.Where(c => c.V3 is not ("Id" or "Numero" or "Civilite" or "Patronyme" or "Prenom" or "Denomination" or "ComplementDenomination" or "Siren" or "Prenoms"
                or "NomUsage" or "DateNaissance" or "LieuNaissance" or "DepartementNaissance" or "ArrondissementNaissance" or "PaysNaissance" or "Nationalite" or "Sigle"))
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
        [new("ETJCM_ID_ETJCM", "Id"), .. Propres(Organes.JugeNomme)]), ("IdProcedure", null), ("IdPrevention", null), ("IdMagistrat", "JUGE"), ("FonctionOrgane", null));

    /// <summary>50 571 numeros sur 51 125 sont aussi ceux d'un juge nomme : un mandataire nomme en recoit un neuf. Aucune autre table de RIG v2 ne visait l'ancien.</summary>
    private static TableImport MandatairesNommes => ReglesPersonnes.Regle("pcol.OrganeProcedure", "GERER_PC", new OrigineV2("GERER_PC", "GRRPC_ID_GRRPC",
        [.. Propres(Organes.MandataireDesigne, "TypeMission")]), ("IdProcedure", null), ("IdPrevention", null), ("IdMandataireJudiciaire", null), ("FonctionOrgane", null), ("TypeMission", null));

    private static ColonneReprise Qualite(string qualite) => new("", "Qualite", Conversion.Constante(qualite));

    private const string Saisie = "etat de la saisie de RIG v2, qu'aucun ecran de la V3 ne lit", Vides = "vides partout dans RIG_DEV",
        DAvant = "SUITE_ADRESSE_X TYPE_LIEU_X LIEU_RATTACHE_2_X BOITE_POSTALE_X CEDEX_X DIVISION_TERRIT_X TYPE_LIAISON_2EMEADR_X DEUXIEME_ADRESSE_X";

    private static TableImport Dirigeants => ReglesPersonnes.Regle("pcol.ActeurProcedure", "DIRIGEANT_PC", new OrigineV2("DIRIGEANT_PC", "DRGPC_ID_DRGPC",
        [new("DRGPC_ID_DRGPC", "Id"), Qualite("Dirigeant"), SonNom("DRGPC_ID_DRGPC"), .. Propres(Organes.Dirigeant, "FonctionDirigeant", "CodeGreffe")])
        {
            ColonnesEcartees = EcartsDeListe.Ecarter("DRGPC_", (Adresse, DAvant + " LIEU_RATTACHE_1"), (Saisie, "ETAT_INFO"), (Vides, "DATE_EXPIRATION COMMENTAIRES CODE_SITUATION"),
                ("l'adresse de la fiche d'ou le dirigeant a ete recopie (1 080 sur 7 145 different de la sienne) : la V3 l'ecrivait et ne l'a jamais lue, la sienne est IdAdresse", "ID_ADRESSE_BASE")),
        },
        ("IdProcedure", null), ("IdPrevention", null), ("IdDebiteurEtendu", null), ("IdIdentite", "DIRIGEANT_PC"), ("IdAdresse", "ADRESSE_BASE"), ("FonctionDirigeant", null), ("CodeGreffe", null));

    /// <summary>Leurs numeros sont aussi ceux de dirigeants : l'entourage et les intervenants en recoivent un neuf. Aucune autre table de RIG v2 ne visait l'ancien.</summary>
    private static TableImport Entourage => ReglesPersonnes.Regle("pcol.ActeurProcedure", "ENTOURAGE_PC", new OrigineV2("ENTOURAGE_PC", "ERGPC_ID_ERGPC",
        [Qualite("Entourage"), SonNom("ERGPC_ID_ERGPC"), .. Propres(Organes.Entourage, "RoleEntourage")])
        {
            ColonnesEcartees = EcartsDeListe.Ecarter("ERGPC_", (Adresse, DAvant + " LIEU_RATTACHE_1_X ID_ADRESSE_BASE_X"), (Saisie, "ETAT_INFO"),
                (Vides, "SIGLE CODE_GREFFE NUM_GESTION TEXTE_ENTOURAGE SUPPRIM_DATE_FIN DATE_ENTOURAGE SENS_DATE_ENTOURAGE")),
        },
        ("IdProcedure", null), ("IdPrevention", null), ("IdIdentite", "ENTOURAGE_PC"), ("IdAdresse", "ADRESSE_BASE"), ("RoleEntourage", null));

    private static TableImport Intervenants => ReglesPersonnes.Regle("pcol.ActeurProcedure", "INTERVENANT_PC", new OrigineV2("INTERVENANT_PC", "INTRP_ID_INTRP",
        [Qualite("Intervenant"), SonNom("INTRP_ID_INTRP"), .. Propres(Organes.Intervenant, "FonctionOrgane", "QualificationProfession")])
        { ColonnesEcartees = EcartsDeListe.Ecarter("INTRP_", (Adresse, DAvant + " LIEU_RATTACHE_1_X ID_ADRESSE_BASE_X")) },
        ("IdProcedure", null), ("IdIdentite", "INTERVENANT_PC"), ("IdAdresse", "ADRESSE_BASE"), ("FonctionOrgane", null), ("QualificationProfession", null), ("IdRepertoire", "INTERVENANT_PC_REPER"));

    /// <summary>Le repertoire est du registre : <see cref="ReglesPersonnesOrganes"/> l'importe avec les noms.</summary>
    public static TableImport Habituels => ReglesPersonnes.Regle("rcs.Repertoire", "INTERVENANT_PC_REPER", new OrigineV2("INTERVENANT_PC_REPER", "INTRPR_ID_INTRPR",
        [new("", "Usage", Conversion.Constante("Intervenant")), SonNom("INTRPR_ID_INTRPR"), .. Propres(Organes.IntervenantHabituel, "QualificationProfession")])
        { ColonnesEcartees = EcartsDeListe.Ecarter("INTRPR_", (Adresse, "SUITE_ADRESSE_X BOITE_POSTALE_X CEDEX_X DIVISION_TERRIT_X")) },
        ("IdIdentite", "INTERVENANT_PC_REPER"), ("IdAdresse", "ADRESSE_BASE"), ("QualificationProfession", null));
}
