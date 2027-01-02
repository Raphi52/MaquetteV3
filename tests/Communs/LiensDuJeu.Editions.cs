namespace RigV3.Bancs;

/// <summary>
/// LES FILES D'IMPRESSION ET LEURS PAQUETS, DANS UN JEU (lot 34 du plan-ed72ac5b, 01/01/2027 ; EDI-040, EDI-041) : jeu.FileEditionV2 (FILE_EDITION), jeu.LotV2 (LOT), jeu.TraitementEditionV2 (TRAITEMENT_EDITION) et
/// jeu.GroupeImpressionV2 (GROUPE_IMPRESSION), sous les noms de RIG v2, a lire comme a ecrire. Un groupe d'un lot que le jeu n'a pas pose cree ce lot, inactif ; le poser ensuite le complete.
/// jeu.ParametreEditionV2 (PARAMETRE_EDITION) : un type d'edition et ses reglages ; une valeur que le jeu ne dit pas prend celle d'un modele neuf.
/// </summary>
internal static partial class LiensDuJeu
{
    private static (string V2, string Vue)[] LesEditions =>
        [("v2.FILE_EDITION", "jeu.FileEditionV2"), ("v2.TRAITEMENT_EDITION", "jeu.TraitementEditionV2"), ("v2.GROUPE_IMPRESSION", "jeu.GroupeImpressionV2"), ("v2.LOT", "jeu.LotV2"), ("v2.PARAMETRE_EDITION", "jeu.ParametreEditionV2"),
            .. LesDemandesEdition.Select(t => ($"v2.{t.V2}", $"jeu.{t.Vue}"))];

    /// <summary>Ces vues seules, pour un banc qui ne pose aucune demande.</summary>
    public static async Task EditionsAsync(string connexion)
    {
        await ExecuterAsync(connexion, "IF SCHEMA_ID(N'jeu') IS NULL EXEC (N'CREATE SCHEMA jeu');");
        foreach (var ordre in EditionsSousNomsV2().Concat(DemandesEditionSousNomsV2()).Concat(MaquettesSousNomsV2())) await ExecuterAsync(connexion, ordre);
    }

    private static string VueEdition(string vue, string colonnes, string table, string filtre, string schema = "edi")
        => $"IF OBJECT_ID(N'{schema}.{table}') IS NOT NULL AND OBJECT_ID(N'jeu.{vue}') IS NULL EXEC (N'{Echappe($"CREATE VIEW jeu.{vue} AS SELECT {colonnes} FROM (SELECT 1 AS u) AS u LEFT JOIN {schema}.{table} AS f ON 1 = 1 WHERE {filtre}")}');";

    private static string NumeroterPuisPoser(string table, string cle, string colonnes, string valeurs, string schema = "edi") => $"""
        DECLARE @n int = (SELECT ISNULL(MAX(Id), 0) FROM {schema}.{table});
        SELECT * INTO #l{table} FROM inserted;
        UPDATE #l{table} SET @n = {cle} = @n + 1 WHERE {cle} IS NULL;
        SET IDENTITY_INSERT {schema}.{table} ON;
        INSERT INTO {schema}.{table} (Id, {colonnes}) SELECT i.{cle}, {valeurs} FROM #l{table} AS i;
        SET IDENTITY_INSERT {schema}.{table} OFF;
        """;

    private static string Corriges((string V3, string Valeur)[] colonnes) => string.Join(", ", colonnes.Select(c => $"{c.V3} = {c.Valeur}"));
    private static string Noms((string V3, string Valeur)[] colonnes) => string.Join(", ", colonnes.Select(c => c.V3));
    private static string Valeurs((string V3, string Valeur)[] colonnes) => string.Join(", ", colonnes.Select(c => c.Valeur));

    private static string[] EditionsSousNomsV2()
    {
        (string, string)[] file =
        [
            ("Genre", "N'File'"), ("Nom", "ISNULL(i.FLEDT_LIBELLE, '')"), ("Code", "NULLIF(i.FLEDT_NOM_RIG, '')"), ("Ordre", "i.FLEDT_NUM_ORDRE"), ("EstActive", "ISNULL(i.FLEDT_ACTIVE, 1)"),
            ("EstAutomatique", "ISNULL(i.FLEDT_IMPRESSION_AUTO, 0)"), ("HeureAutomatique", "TRY_CONVERT(time(0), i.FLEDT_HEURE_IMPRESSION_AUTO)"), ("NomImprimante", "NULLIF(i.FLEDT_IMPRIMANTE1, '')"),
        ];
        (string, string)[] lot =
        [
            ("Genre", "N'Lot'"), ("Nom", "i.LOT_NOM"), ("Ordre", "i.LOT_NUM_ORDRE"), ("EstActive", "ISNULL(i.LOT_ACTIF, 0)"), ("EstDirecte", "i.LOT_DIRECT"), ("EstVisible", "ISNULL(i.LOT_VISIBLE_EDTDIFF, 1)"),
            ("EstAutomatique", "ISNULL(i.LOT_IMPRESSION_AUTO, 0)"), ("HeureAutomatique", "CONVERT(time(0), i.LOT_HEURE_IMPRESSION_AUTO)"), ("NomImprimante", "NULLIF(i.LOT_NOM_IMPRIMANTE, '')"),
            ("CodeModeleRecapitulatif", "NULLIF(i.LOT_CODE_PARAMETRE_EDITION, '')"),
        ];
        (string, string)[] passage =
        [
            ("IdFileImpression", "i.TRTED_ID_FLEDT"), ("DebuteeLe", "i.TRTED_DATE_OUVERTURE"), ("FinieLe", "i.TRTED_DATE_CLOTURE"), ("DemandeeLe", "CASE WHEN i.TRTED_IMPRESSION = 1 THEN ISNULL(i.TRTED_DATE_IMPRESSION, GETDATE()) END"),
            ("PrevueLe", "CASE WHEN i.TRTED_IMPRESSION_AUTO = 1 THEN i.TRTED_DATE_IMPRESSION_AUTO END"), ("NomImprimante", "NULLIF(i.TRTED_IMPRIMANTE1, '')"),
            ("Etat", "CASE WHEN i.TRTED_FIN_TRANSMISSION = 1 THEN N'E' WHEN i.TRTED_EN_COURS = 1 THEN N'PT' WHEN i.TRTED_CLOTURE = 1 THEN N'P' ELSE N'I' END"),
        ];
        (string, string)[] groupe =
        [
            ("NumeroGroupe", "i.GPIMP_NUM_GROUPE"), ("IdFileImpression", "(SELECT MIN(l.Id) FROM edi.FileImpression AS l WHERE l.Genre = N'Lot' AND l.Nom = i.GPIMP_NOM_LOT OR l.Genre = N'File' AND N'File ' + l.Nom = i.GPIMP_NOM_LOT)"), ("DebuteeLe", "i.GPIMP_DATE_DEBUT"),
            ("FinieLe", "i.GPIMP_DATE_FIN"), ("NomImprimante", "NULLIF(i.GPIMP_NOM_IMPRIMANTE, '')"), ("Etat", "ISNULL(NULLIF(i.GPIMP_PHASE_TRAITEMENT, ''), N'I')"),
        ];
        (string, string)[] modele =
        [
            ("Code", "i.PRMED_CODE"), ("Libelle", "ISNULL(i.PRMED_LIBELLE, i.PRMED_CODE)"), ("Parametres", "ISNULL(i.PRMED_LISTE, N'')"), ("EstAuCatalogue", "ISNULL(i.PRMED_AFFICHER, 0)"),
            ("EntiteSource", "i.PRMED_CODE_ENTITE_SOURCE"), ("CodeProcessus", "i.PRMED_CODE_PROCESSUS"), ("CodeMaquette", "i.PRMED_CODE_MAQUETTE"), ("NomImprimante", "i.PRMED_IMPRIMANTE"),
            ("CodeDocument", "i.PRMED_CODE_DOCUMENT"), ("EstRectoVerso", "ISNULL(i.PRMED_RECTO_VERSO, 0)"), ("TypeGeneration", "i.PRMED_TYPE_GENERATION"),
            ("NombreExemplaires", "ISNULL(i.PRMED_NOMBRE_EXEMPLAIRES, 1)"), ("EstImprime", "ISNULL(i.PRMED_IMPRESSION, 1)"), ("EstAfficheAvantImpression", "ISNULL(i.PRMED_AFFICHER_AVANT_IMPRESSION, 0)"),
            ("LibelleDocument", "i.PRMED_LIBELLE_DOCUMENT"), ("EstLectureSeule", "ISNULL(i.PRMED_READ_ONLY, 0)"), ("EstAgrafe", "ISNULL(i.PRMED_AGRAFAGE, 0)"), ("TypePapier", "i.PRMED_TYPE_PAPIER"),
            ("NomFile", "i.PRMED_LOT"), ("NomFileRecommandeInternational", "i.PRMED_LOT_ILRAR"), ("NomFileRecommande", "i.PRMED_LOT_LRAR"),
            ("EstGroupeAutomatiquement", "ISNULL(i.PRMED_GROUPAGE_AUTOMATIQUE, 0)"), ("EstNonSupprimable", "ISNULL(i.PRMED_NON_SUPPRESSIBLE, 0)"), ("CodePieceCoffre", "i.PRMED_CODE_CFECP"),
            ("AvecObservation", "ISNULL(i.PRMED_HAS_OBSERVATION, 0)"), ("NatureTribunalDigital", "i.PRMED_TRIBUNAL_DIGITAL_NATURE_DOC"), ("NatureEdition", "i.PRMED_NATURE_EDITION"),
            ("NomFileSubstitution", "i.PRMED_LOT_SUBSTITUTION")
        ];
        const string lotsNommes = "INSERT INTO edi.FileImpression (Genre, Nom, EstActive) SELECT DISTINCT N'Lot', i.GPIMP_NOM_LOT, 0 FROM inserted AS i WHERE i.GPIMP_NOM_LOT <> '' AND i.GPIMP_NOM_LOT NOT LIKE 'File %' AND NOT EXISTS (SELECT 1 FROM edi.FileImpression AS l WHERE l.Genre = N'Lot' AND l.Nom = i.GPIMP_NOM_LOT);";
        return
        [
            VueEdition("FileEditionV2", """
                f.Id + 0 AS FLEDT_ID_FLEDT, CAST(f.Nom AS varchar(255)) AS FLEDT_LIBELLE, CAST(f.Code AS varchar(30)) AS FLEDT_NOM_RIG, f.Ordre AS FLEDT_NUM_ORDRE, f.EstActive AS FLEDT_ACTIVE, f.EstAutomatique AS FLEDT_IMPRESSION_AUTO,
                CONVERT(varchar(8), f.HeureAutomatique, 108) AS FLEDT_HEURE_IMPRESSION_AUTO, CAST(f.NomImprimante AS varchar(255)) AS FLEDT_IMPRIMANTE1,
                (SELECT MAX(t.Id) FROM edi.Impression AS t WHERE t.IdFileImpression = f.Id AND t.NumeroGroupe IS NULL AND t.Etat = N'I') AS FLEDT_ID_TRTED,
                CAST(0 AS bit) AS FLEDT_DEFAUT, CAST(NULL AS varchar(500)) AS FLEDT_FORMULE, CAST(NULL AS varchar(500)) AS FLEDT_DOCUMENTATION, CAST(NULL AS varchar(20)) AS FLEDT_METHODE_TRI, CAST(NULL AS varchar(20)) AS FLEDT_DEBUT2,
                CAST(NULL AS varchar(20)) AS FLEDT_DEBUT3, CAST(NULL AS varchar(255)) AS FLEDT_IMPRIMANTE2, CAST(NULL AS varchar(255)) AS FLEDT_IMPRIMANTE3, CAST(0 AS bit) AS FLEDT_REPARTIR
                """, "FileImpression", "f.Genre = N'File'"),
            Declencheur("PoserFileEditionV2", "FileEditionV2", "INSERT", NumeroterPuisPoser("FileImpression", "FLEDT_ID_FLEDT", Noms(file), Valeurs(file))),
            Declencheur("CorrigerFileEditionV2", "FileEditionV2", "UPDATE", $"UPDATE f SET {Corriges(file)} FROM edi.FileImpression AS f JOIN inserted AS i ON i.FLEDT_ID_FLEDT = f.Id;"),
            Declencheur("RetirerFileEditionV2", "FileEditionV2", "DELETE", "DELETE FROM edi.FileImpression WHERE Id IN (SELECT FLEDT_ID_FLEDT FROM deleted);"),

            VueEdition("LotV2", """
                CAST(f.Nom AS varchar(255)) AS LOT_NOM, f.Ordre AS LOT_NUM_ORDRE, f.EstActive AS LOT_ACTIF, f.EstDirecte AS LOT_DIRECT, f.EstVisible AS LOT_VISIBLE_EDTDIFF, f.EstAutomatique AS LOT_IMPRESSION_AUTO,
                CAST(f.HeureAutomatique AS datetime) AS LOT_HEURE_IMPRESSION_AUTO, CAST(f.NomImprimante AS varchar(255)) AS LOT_NOM_IMPRIMANTE, CAST(f.CodeModeleRecapitulatif AS varchar(40)) AS LOT_CODE_PARAMETRE_EDITION,
                CAST(NULL AS int) AS LOT_PERIODE_AFFICHAGE, CAST(NULL AS int) AS LOT_TAILLE_POSTSCRIPT, CAST(NULL AS bit) AS LOT_TRI_AUTO, CAST(NULL AS bit) AS LOT_IS_IMPRESSION_SUPPLEMENTAIRE_ACTIVE,
                CAST(NULL AS varchar(255)) AS LOT_IMPRIMANTE_SUPPLEMENTAIRE
                """, "FileImpression", "f.Genre = N'Lot'"),
            Declencheur("PoserLotV2", "LotV2", "INSERT", $"""
                UPDATE f SET {Corriges(lot)} FROM edi.FileImpression AS f JOIN inserted AS i ON i.LOT_NOM = f.Nom AND f.Genre = N'Lot';
                INSERT INTO edi.FileImpression ({Noms(lot)}) SELECT {Valeurs(lot)} FROM inserted AS i WHERE NOT EXISTS (SELECT 1 FROM edi.FileImpression AS l WHERE l.Genre = N'Lot' AND l.Nom = i.LOT_NOM);
                """),
            Declencheur("CorrigerLotV2", "LotV2", "UPDATE", $"UPDATE f SET {Corriges(lot)} FROM edi.FileImpression AS f JOIN inserted AS i ON i.LOT_NOM = f.Nom AND f.Genre = N'Lot';"),
            Declencheur("RetirerLotV2", "LotV2", "DELETE", "DELETE FROM edi.FileImpression WHERE Genre = N'Lot' AND Nom IN (SELECT LOT_NOM FROM deleted);"),

            VueEdition("TraitementEditionV2", """
                f.Id + 0 AS TRTED_ID_TRTED, f.IdFileImpression AS TRTED_ID_FLEDT, CAST(f.DebuteeLe AS datetime) AS TRTED_DATE_OUVERTURE, CAST(CASE WHEN f.Etat = N'I' THEN 0 ELSE 1 END AS bit) AS TRTED_CLOTURE,
                CAST(f.FinieLe AS datetime) AS TRTED_DATE_CLOTURE, CAST(IIF(f.PrevueLe IS NULL, 0, 1) AS bit) AS TRTED_IMPRESSION_AUTO, CAST(f.PrevueLe AS datetime) AS TRTED_DATE_IMPRESSION_AUTO,
                CAST(IIF(f.DemandeeLe IS NULL, 0, 1) AS bit) AS TRTED_IMPRESSION, CAST(f.DemandeeLe AS datetime) AS TRTED_DATE_IMPRESSION, CAST(IIF(f.Etat = N'E', 1, 0) AS bit) AS TRTED_FIN_TRANSMISSION,
                CAST(NULL AS datetime) AS TRTED_DATE_FIN_TRANSMISSION, CAST(IIF(f.Etat = N'PT', 1, 0) AS bit) AS TRTED_EN_COURS, CAST(f.NomImprimante AS varchar(255)) AS TRTED_IMPRIMANTE1,
                CAST(NULL AS varchar(255)) AS TRTED_IMPRIMANTE2, CAST(NULL AS varchar(255)) AS TRTED_IMPRIMANTE3, CAST(0 AS bit) AS TRTED_REPARTIR, CAST(NULL AS varchar(20)) AS TRTED_DEBUT2, CAST(NULL AS varchar(20)) AS TRTED_DEBUT3
                """, "Impression", "f.Id IS NOT NULL AND f.NumeroGroupe IS NULL"),
            Declencheur("PoserTraitementEditionV2", "TraitementEditionV2", "INSERT", NumeroterPuisPoser("Impression", "TRTED_ID_TRTED", Noms(passage), Valeurs(passage))),
            Declencheur("CorrigerTraitementEditionV2", "TraitementEditionV2", "UPDATE", $"UPDATE f SET {Corriges(passage)} FROM edi.Impression AS f JOIN inserted AS i ON i.TRTED_ID_TRTED = f.Id;"),
            Declencheur("RetirerTraitementEditionV2", "TraitementEditionV2", "DELETE", "DELETE FROM edi.Impression WHERE Id IN (SELECT TRTED_ID_TRTED FROM deleted);"),

            VueEdition("GroupeImpressionV2", """
                CAST(f.NumeroGroupe AS varchar(40)) AS GPIMP_NUM_GROUPE, CAST((SELECT IIF(l.Genre = N'File', N'File ', N'') + l.Nom FROM edi.FileImpression AS l WHERE l.Id = f.IdFileImpression) AS varchar(255)) AS GPIMP_NOM_LOT, CAST(f.DebuteeLe AS datetime) AS GPIMP_DATE_DEBUT,
                CAST(f.FinieLe AS datetime) AS GPIMP_DATE_FIN, CAST(f.NomImprimante AS varchar(255)) AS GPIMP_NOM_IMPRIMANTE, CAST(NULL AS int) AS GPIMP_NB_TENTATIVES, CAST(f.Etat AS varchar(2)) AS GPIMP_PHASE_TRAITEMENT
                """, "Impression", "f.NumeroGroupe IS NOT NULL"),
            Declencheur("PoserGroupeImpressionV2", "GroupeImpressionV2", "INSERT", $"{lotsNommes} INSERT INTO edi.Impression ({Noms(groupe)}) SELECT {Valeurs(groupe)} FROM inserted AS i;"),
            Declencheur("CorrigerGroupeImpressionV2", "GroupeImpressionV2", "UPDATE", $"{lotsNommes} UPDATE f SET {Corriges(groupe)} FROM edi.Impression AS f JOIN inserted AS i ON i.GPIMP_NUM_GROUPE = f.NumeroGroupe;"),
            Declencheur("RetirerGroupeImpressionV2", "GroupeImpressionV2", "DELETE", "DELETE FROM edi.Impression WHERE NumeroGroupe IN (SELECT GPIMP_NUM_GROUPE FROM deleted);"),

            VueEdition("ParametreEditionV2", """
                CAST(f.Code AS varchar(40)) AS PRMED_CODE, CAST(f.Libelle AS varchar(100)) AS PRMED_LIBELLE, CAST(f.Parametres AS varchar(4000)) AS PRMED_LISTE, CAST(NULL AS varchar(100)) AS PRMED_FILTRE,
                f.EstAuCatalogue AS PRMED_AFFICHER, CAST(f.EntiteSource AS varchar(16)) AS PRMED_CODE_ENTITE_SOURCE, CAST(f.CodeProcessus AS varchar(40)) AS PRMED_CODE_PROCESSUS,
                CAST(f.CodeMaquette AS varchar(40)) AS PRMED_CODE_MAQUETTE, CAST(f.NomImprimante AS varchar(50)) AS PRMED_IMPRIMANTE, CAST(f.CodeDocument AS varchar(20)) AS PRMED_CODE_DOCUMENT,
                f.EstRectoVerso AS PRMED_RECTO_VERSO, CAST(f.TypeGeneration AS varchar(15)) AS PRMED_TYPE_GENERATION, f.NombreExemplaires AS PRMED_NOMBRE_EXEMPLAIRES, f.EstImprime AS PRMED_IMPRESSION,
                f.EstAfficheAvantImpression AS PRMED_AFFICHER_AVANT_IMPRESSION, CAST(f.LibelleDocument AS varchar(300)) AS PRMED_LIBELLE_DOCUMENT, f.EstLectureSeule AS PRMED_READ_ONLY,
                f.EstAgrafe AS PRMED_AGRAFAGE, CAST(f.TypePapier AS varchar(30)) AS PRMED_TYPE_PAPIER, CAST(f.NomFile AS varchar(30)) AS PRMED_LOT,
                CAST(f.NomFileRecommandeInternational AS varchar(30)) AS PRMED_LOT_ILRAR, CAST(f.NomFileRecommande AS varchar(30)) AS PRMED_LOT_LRAR, CAST(NULL AS varchar(max)) AS PRMED_SQL,
                CAST(0 AS bit) AS PRMED_NE_PAS_GENERER, f.EstGroupeAutomatiquement AS PRMED_GROUPAGE_AUTOMATIQUE, f.EstNonSupprimable AS PRMED_NON_SUPPRESSIBLE,
                CAST(NULL AS varchar(30)) AS PRMED_NUM_GROUPE_IMPRESSION, CAST(NULL AS int) AS PRMED_TYPE_LR, CAST(f.CodePieceCoffre AS varchar(50)) AS PRMED_CODE_CFECP,
                f.AvecObservation AS PRMED_HAS_OBSERVATION, CAST(0 AS bit) AS PRMED_GARDER_EDITION_LOT1, CAST(NULL AS varchar(max)) AS PRMED_REQUETE_SQL, CAST(NULL AS varchar(30)) AS PRMED_LOT_LR,
                CAST(NULL AS varchar(30)) AS PRMED_LOT_ILR, CAST(f.NatureTribunalDigital AS varchar(50)) AS PRMED_TRIBUNAL_DIGITAL_NATURE_DOC, CAST(0 AS bit) AS PRMED_IS_PLIEUSE_INTERDIT,
                CAST(f.NatureEdition AS varchar(32)) AS PRMED_NATURE_EDITION, CAST(f.NomFileSubstitution AS varchar(30)) AS PRMED_LOT_SUBSTITUTION
                """, "ModeleEdition", "f.Id IS NOT NULL"),
            Declencheur("PoserParametreEditionV2", "ParametreEditionV2", "INSERT", $"INSERT INTO edi.ModeleEdition ({Noms(modele)}) SELECT {Valeurs(modele)} FROM inserted AS i;"),
            // Un seul reglage corrige a la fois peut changer de code : c'est lui qui le designe.
            Declencheur("CorrigerParametreEditionV2", "ParametreEditionV2", "UPDATE", $"""
                IF UPDATE(PRMED_CODE) UPDATE f SET Code = (SELECT PRMED_CODE FROM inserted) FROM edi.ModeleEdition AS f WHERE f.Code = (SELECT PRMED_CODE FROM deleted);
                UPDATE f SET {Corriges(modele)} FROM edi.ModeleEdition AS f JOIN inserted AS i ON i.PRMED_CODE = f.Code;
                """),
            Declencheur("RetirerParametreEditionV2", "ParametreEditionV2", "DELETE", "DELETE FROM edi.ModeleEdition WHERE Code IN (SELECT PRMED_CODE FROM deleted);"),
        ];
    }
}
