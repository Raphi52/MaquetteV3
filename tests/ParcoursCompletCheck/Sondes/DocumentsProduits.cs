using RigV3Desktop.Pont;

namespace ParcoursCompletCheck;

/// <summary>
/// « Documents produits » (PROC_DOCUMENTS_PRODUITS, Pont/EcranDocumentsProduits.cs), écran NEUF de la V3 (lot 12 du plan-78e3a1ea, 20/12/2026) :
/// suivre, rééditer, supprimer ou restaurer un document produit (SED-003), le voir et en faire pivoter les pages (SED-013). Le détail (verdict
/// de suppression de RIG v2, reprises par le moteur commun, rotation écrite dans le PDF, droit POOL_EDIT) est prouvé par tests/EditionsSuiviCheck ;
/// ici, le parcours par le pont.
///
/// LE JEU : un document produit (v2.DEMANDE_EDITION 1200001 sur une demande des jeux, document 12000000-...-001 rangé dans GED_RIG), les tables et
/// colonnes que le verdict de suppression lit créées si absentes -- une table absente rend la suppression invérifiable, donc refusée
/// (LecteurEditionsAttente, écart (c)) ; la fonction POOL_EDIT donnée aux rôles du banc dès le jeu (la lecture mesurée avant les gestes l'exige).
/// LE GESTE : « Supprimer » puis « Restaurer », PAR LE PONT ; jumeau refusé joué d'abord : pivoter la page de 45° -- le refus, rien d'écrit
/// (journal inchangé). Relu : la liste du pont montre l'édition supprimée (« Inclure les supprimées »), puis l'édition restaurée.
/// </summary>
public sealed class SondeDocumentsProduits : ISondeEcran
{
    private const string Document = "12000000-0000-0000-0000-000000000001";

    /// <summary>Les colonnes de v2.DEMANDE_EDITION que la lecture et le verdict de suppression lisent (aux types de RIG v2).</summary>
    private static readonly (string Nom, string Type)[] Colonnes =
    [
        ("DMNED_ID_DMND", "int"), ("DMNED_DESIGNATION_DESTINATAIRE", "varchar(255)"), ("DMNED_BLOC_ADRESSE_DESTINATAIRE", "varchar(800)"),
        ("DMNED_TYPE_PAPIER", "varchar(50)"), ("DMNED_LIBELLE_DOCUMENT", "varchar(255)"), ("DMNED_PHASE_TRAITEMENT", "varchar(10)"),
        ("DMNED_LOT", "varchar(255)"), ("DMNED_NUM_GROUPE", "varchar(50)"), ("DMNED_IMPRESSION", "bit"), ("DMNED_NOMBRE_EXEMPLAIRE", "int"),
        ("DMNED_IMPRIMANTE", "varchar(255)"), ("DMNED_ENVOI_AU_COFFRE", "bit"), ("DMNED_NOM_COFFRE_FORT", "varchar(255)"), ("DMNED_CODE_CFECP", "varchar(20)"),
        ("DMNED_ENVOI_PAR_MAIL", "bit"), ("DMNED_ADRESSE_MAIL_DESTINATAIRE", "varchar(500)"), ("DMNED_TRIBUNAL_DIGITAL_NATURE_DOC", "varchar(50)"),
        ("DMNED_NUM_DOCUMENT_EDITION", "varchar(50)"), ("DMNED_TYPE_DOCUMENT", "varchar(10)"), ("DMNED_CODE_ENTITE_SOURCE", "varchar(16)"),
        ("DMNED_VALEUR_ID_SOURCE", "varchar(40)"), ("DMNED_NUM_LRAR", "varchar(50)"), ("DMNED_ID_EMAIL_ENVOYE", "int"), ("DMNED_DATE_CREATION", "datetime"),
    ];

    /// <summary>Les cases que RIG_DEV met a 0 par defaut, et que des jeux creent obligatoires sans defaut (Sondes/Recommandes.cs).</summary>
    private static readonly string[] CasesSansDefaut =
        ["DMNED_HAS_NUMLR", "DMNED_HAS_NUMLRAR", "DMNED_IS_NON_SUPPRESSIBLE", "DMNED_MASQUER_COFFRE_FORT", "DMNED_ENVOI_PAR_MAIL"];

    public string Code => EcranDocumentsProduits.Code;

    public string? Jeu => $"""
        -- POOL_EDIT des le jeu : la lecture de l'ecran (mesuree avant les gestes, au nom de l'agent qui a toutes les fonctions du greffe) l'exige.
        IF NOT EXISTS (SELECT 1 FROM soc.Fonction WHERE Code = 'POOL_EDIT') INSERT INTO soc.Fonction (Code, Libelle, TypeV2) VALUES ('POOL_EDIT', 'Pool d''édition lot 2', 'DLL');
        INSERT INTO soc.RoleFonction (Role, Fonction) SELECT r.Nom, 'POOL_EDIT' FROM soc.Role AS r
        WHERE NOT EXISTS (SELECT 1 FROM soc.RoleFonction AS f WHERE f.Role = r.Nom AND f.Fonction = 'POOL_EDIT');
        IF OBJECT_ID('v2.DEMANDE') IS NULL CREATE TABLE v2.DEMANDE (DMND_ID_DMND int NOT NULL PRIMARY KEY, DMND_NUM_DEMANDE varchar(11) NOT NULL);
        IF COL_LENGTH('v2.DEMANDE', 'DMND_CODE_PROSS') IS NULL ALTER TABLE v2.DEMANDE ADD DMND_CODE_PROSS varchar(20) NULL;
        IF OBJECT_ID('v2.DEMANDE_EDITION') IS NULL CREATE TABLE v2.DEMANDE_EDITION (DMNED_ID_DMNED int NOT NULL PRIMARY KEY);
        {string.Concat(Colonnes.Select(c => $"IF COL_LENGTH('v2.DEMANDE_EDITION', '{c.Nom}') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD {c.Nom} {c.Type} NULL;\n"))}
        IF OBJECT_ID('v2.GROUPE_IMPRESSION') IS NULL
            CREATE TABLE v2.GROUPE_IMPRESSION (GPIMP_NUM_GROUPE varchar(50) NOT NULL PRIMARY KEY, GPIMP_NOM_LOT varchar(255) NULL, GPIMP_NOM_IMPRIMANTE varchar(255) NULL);
        IF OBJECT_ID('v2.DEMANDE_EDITION_TRIBUNAL_DIGITAL') IS NULL
            CREATE TABLE v2.DEMANDE_EDITION_TRIBUNAL_DIGITAL (DETD_ID_DETD int IDENTITY (1, 1) NOT NULL PRIMARY KEY, DETD_ID_DMNED int NOT NULL);
        IF COL_LENGTH('v2.DEMANDE_EDITION_TRIBUNAL_DIGITAL', 'DETD_SIREN') IS NULL ALTER TABLE v2.DEMANDE_EDITION_TRIBUNAL_DIGITAL ADD DETD_SIREN varchar(9) NULL;
        IF COL_LENGTH('v2.DEMANDE_EDITION_TRIBUNAL_DIGITAL', 'DETD_IDENUM_ID') IS NULL ALTER TABLE v2.DEMANDE_EDITION_TRIBUNAL_DIGITAL ADD DETD_IDENUM_ID varchar(50) NULL;
        IF OBJECT_ID('v2.DEMAT_GEIDE_DDE_EDITION') IS NULL
            CREATE TABLE v2.DEMAT_GEIDE_DDE_EDITION (GEIDEDE_ID int IDENTITY (1, 1) NOT NULL PRIMARY KEY, GEIDEDE_ID_DMNED int NOT NULL);
        IF OBJECT_ID('v2.DEMAT_CFEC') IS NULL CREATE TABLE v2.DEMAT_CFEC (CFEC_ID int IDENTITY (1, 1) NOT NULL PRIMARY KEY);
        IF COL_LENGTH('v2.DEMAT_CFEC', 'CFEC_GUID_DOCUMENT') IS NULL ALTER TABLE v2.DEMAT_CFEC ADD CFEC_GUID_DOCUMENT uniqueidentifier NULL;
        IF OBJECT_ID('v2.LRAR_INFOS') IS NULL CREATE TABLE v2.LRAR_INFOS (LRARI_NUM_LRAR varchar(50) NOT NULL PRIMARY KEY);
        IF COL_LENGTH('v2.LRAR_INFOS', 'LRARI_TYPE_DATE') IS NULL ALTER TABLE v2.LRAR_INFOS ADD LRARI_TYPE_DATE varchar(20) NULL;
        IF COL_LENGTH('v2.LRAR_INFOS', 'LRARI_DATE_RECEPTION') IS NULL ALTER TABLE v2.LRAR_INFOS ADD LRARI_DATE_RECEPTION datetime NULL;
        IF OBJECT_ID('v2.DEMANDE_EDITION_SUPPRIMEE') IS NULL
            CREATE TABLE v2.DEMANDE_EDITION_SUPPRIMEE (DMNES_ID_DMNES int IDENTITY (1, 1) NOT NULL PRIMARY KEY, DMNES_ID_DMNED int NOT NULL,
                DMNES_ID_DMND int NULL, DMNES_PHASE_TRAITEMENT varchar(10) NOT NULL, DMNES_ETAT_EMISSION varchar(5) NOT NULL,
                DMNES_LIBELLE_DOCUMENT varchar(255) NOT NULL, DMNES_DESIGNATION_DESTINATAIRE varchar(255) NULL,
                DMNES_AUTEUR_SUPPRESSION varchar(100) NULL, DMNES_DATE_SUPPRESSION datetime NULL);
        IF COL_LENGTH('v2.DEMANDE_EDITION_SUPPRIMEE', 'DMNES_NUM_DOCUMENT_EDITION') IS NULL ALTER TABLE v2.DEMANDE_EDITION_SUPPRIMEE ADD DMNES_NUM_DOCUMENT_EDITION varchar(50) NULL;
        IF OBJECT_ID('v2.GED_RIG') IS NULL
            CREATE TABLE v2.GED_RIG (GDRG_ID_GED_RIG int IDENTITY (1, 1) NOT NULL PRIMARY KEY, GDRG_NUM_DOCUMENT varchar(50) NOT NULL,
                GDRG_EXTENSION varchar(10) NOT NULL, GDRG_FICHIER image NULL, GDRG_NOM_FICHIER varchar(255) NULL,
                GDRG_LOGIN_NT_ARCHIVAGE varchar(50) NOT NULL, GDRG_DATE_ARCHIVAGE datetime NOT NULL);
        {string.Concat(CasesSansDefaut.Select(c => $"""
        IF COL_LENGTH('v2.DEMANDE_EDITION', '{c}') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM sys.default_constraints AS d
                INNER JOIN sys.columns AS k ON k.object_id = d.parent_object_id AND k.column_id = d.parent_column_id
                WHERE d.parent_object_id = OBJECT_ID('v2.DEMANDE_EDITION') AND k.name = '{c}')
            ALTER TABLE v2.DEMANDE_EDITION ADD DEFAULT (0) FOR {c};

        """))}
        EXEC sp_executesql N'
        -- Une demande des jeux (leur v2.DEMANDE exige des colonnes que RIG_DEV remplit, DMND_ETAT_DEMANDE...) ; une seule, minimale, si aucune.
        DECLARE @demande int = (SELECT MIN(DMND_ID_DMND) FROM v2.DEMANDE);
        IF @demande IS NULL
        BEGIN
            SET @demande = 1200001;
            INSERT INTO v2.DEMANDE (DMND_ID_DMND, DMND_NUM_DEMANDE) VALUES (@demande, ''D2635312001'');
        END
        IF NOT EXISTS (SELECT 1 FROM v2.GED_RIG WHERE GDRG_NUM_DOCUMENT = ''{Document}'')
            INSERT INTO v2.GED_RIG (GDRG_NUM_DOCUMENT, GDRG_EXTENSION, GDRG_FICHIER, GDRG_NOM_FICHIER, GDRG_LOGIN_NT_ARCHIVAGE, GDRG_DATE_ARCHIVAGE)
            VALUES (''{Document}'', ''pdf'', CONVERT(varbinary(max), ''%PDF-1.4 sonde''), ''{Document}.pdf'', ''sonde'', @jour);
        IF NOT EXISTS (SELECT 1 FROM v2.DEMANDE_EDITION WHERE DMNED_NUM_DOCUMENT_EDITION = ''{Document}'')
        BEGIN
            DECLARE @id int = 1200001;
            WHILE EXISTS (SELECT 1 FROM v2.DEMANDE_EDITION WHERE DMNED_ID_DMNED = @id) SET @id += 1;
            IF COLUMNPROPERTY(OBJECT_ID(''v2.DEMANDE_EDITION''), ''DMNED_ID_DMNED'', ''IsIdentity'') = 1 SET IDENTITY_INSERT v2.DEMANDE_EDITION ON;
            INSERT INTO v2.DEMANDE_EDITION (DMNED_ID_DMNED, DMNED_ID_DMND, DMNED_DATE_CREATION, DMNED_PHASE_TRAITEMENT, DMNED_LIBELLE_DOCUMENT,
                DMNED_DESIGNATION_DESTINATAIRE, DMNED_NUM_DOCUMENT_EDITION, DMNED_IMPRESSION, DMNED_ENVOI_AU_COFFRE, DMNED_ENVOI_PAR_MAIL)
            VALUES (@id, @demande, @jour, ''E'', N''Certificat de la sonde'', N''Maître SONDE SUIVI'', ''{Document}'', 1, 0, 0);
            IF COLUMNPROPERTY(OBJECT_ID(''v2.DEMANDE_EDITION''), ''DMNED_ID_DMNED'', ''IsIdentity'') = 1 SET IDENTITY_INSERT v2.DEMANDE_EDITION OFF;
        END', N'@jour datetime', @jour = @aujourdhui;
        """;

    /// <summary>La fonction POOL_EDIT (« Pool d'édition lot 2 » de RIG v2) donnee a TOUS les roles de la base ; rend les roles qui ne l'ont pas (0).</summary>
    private const string Droit = """
        IF NOT EXISTS (SELECT 1 FROM soc.Fonction WHERE Code = 'POOL_EDIT') INSERT INTO soc.Fonction (Code, Libelle, TypeV2) VALUES ('POOL_EDIT', 'Pool d''édition lot 2', 'DLL');
        INSERT INTO soc.RoleFonction (Role, Fonction) SELECT r.Nom, 'POOL_EDIT' FROM soc.Role AS r
        WHERE NOT EXISTS (SELECT 1 FROM soc.RoleFonction AS f WHERE f.Role = r.Nom AND f.Fonction = 'POOL_EDIT');
        SELECT COUNT(*) FROM soc.Role AS r WHERE NOT EXISTS (SELECT 1 FROM soc.RoleFonction AS f WHERE f.Role = r.Nom AND f.Fonction = 'POOL_EDIT');
        """;

    public async Task<PreuveSonde> GesteAsync(ContexteSonde c)
    {
        await c.Sql(Droit);
        if (await c.Valeur("SELECT COUNT(*) FROM soc.Role AS r WHERE NOT EXISTS (SELECT 1 FROM soc.RoleFonction AS f WHERE f.Role = r.Nom AND f.Fonction = 'POOL_EDIT')") != "0"
            || await c.Commune(Droit) != "0")
            return new(false, false, "la fonction POOL_EDIT ne se donne pas aux rôles du banc (base du greffe, base commune)");
        // Le document du jeu, cherche par son numero d'edition (le critere « n° d'édition » de la liste).
        var id = await c.Valeur($"SELECT MIN(DMNED_ID_DMNED) FROM v2.DEMANDE_EDITION WHERE DMNED_NUM_DOCUMENT_EDITION = '{Document}'");
        var criteres = new CriteresDocumentsVue(id, null, null, null, null, false, true);
        var lue = await EcranDocumentsProduits.LireAsync(c.Client, c.Greffe, criteres);
        if (lue is not { Mode: EcranDocumentsProduits.Serveur } || lue.Documents.FirstOrDefault(d => !d.Supprimee) is not { } document)
            return new(false, false, $"la liste ne montre pas le document {id} du jeu : {lue.Mode} « {lue.Message} », {lue.Documents.Length} ligne(s)");
        if (document.MotifNonSupprimable is { } motif)
            return new(false, false, $"le document {document.IdEdition} ne se supprime pas : « {motif} »");

        // Jumeau refusé : une page ne pivote pas de 45° (OPE_ROTATION n'offre que 90°, -90° et 180°), rien d'écrit.
        var journalAvant = await c.Journal();
        var refuse = await EcranDocumentsProduits.AgirAsync(c.Client, c.Greffe, new GesteDocumentVue(EcranDocumentsProduits.Pivoter, document.IdEdition, Angle: 45));
        if (refuse.Fait || !refuse.Message.Contains("45°", StringComparison.Ordinal) || await c.Journal() != journalAvant)
            return new(false, false, $"jumeau : pivoter de 45° : « {refuse.Message} », journal {journalAvant} -> {await c.Journal()}");

        var supprime = await EcranDocumentsProduits.AgirAsync(c.Client, c.Greffe, new GesteDocumentVue(EcranDocumentsProduits.Supprimer, document.IdEdition));
        if (!supprime.Fait) return new(false, false, $"Supprimer le document {document.IdEdition} : refusé « {supprime.Message} »");
        var apresSuppression = await EcranDocumentsProduits.LireAsync(c.Client, c.Greffe, criteres);
        if (apresSuppression.Documents.FirstOrDefault(d => d.IdEdition == document.IdEdition) is not { Supprimee: true } supprimee)
            return new(true, false, $"supprimé (« {supprime.Message} »), mais la liste ne le montre pas parmi les supprimées");
        var restaure = await EcranDocumentsProduits.AgirAsync(c.Client, c.Greffe, new GesteDocumentVue(EcranDocumentsProduits.Restaurer, document.IdEdition));
        if (!restaure.Fait) return new(true, false, $"supprimé, mais Restaurer est refusé : « {restaure.Message} »");
        var relue = await EcranDocumentsProduits.LireAsync(c.Client, c.Greffe, criteres with { Numero = restaure.Ids.FirstOrDefault() });
        return relue.Documents.SingleOrDefault() is { Supprimee: false, Libelle: "Certificat de la sonde" } revenu && restaure.Ids.Contains(revenu.IdEdition.ToString())
            ? new(true, true, $"Document {document.IdEdition} supprimé par le pont (« {supprime.Message} », relu supprimé par {supprimee.AuteurSuppression}), " +
                              $"puis restauré (n° {revenu.IdEdition}, relu dans la liste). Refusé d'abord : pivoter de 45°, « {refuse.Message} », rien d'écrit")
            : new(true, false, $"restauré (« {restaure.Message} »), mais relu : {string.Join(", ", relue.Documents.Select(d => $"{d.IdEdition}{(d.Supprimee ? " supprimée" : "")}"))}");
    }
}
