using RigV3Desktop.Pont;

namespace ParcoursCompletCheck;

/// <summary>
/// « Lettres recommandées » (PROC_RECOMMANDES, Pont/EcranRecommandes.cs), écran NEUF de la V3 (lot 8 du plan-78e3a1ea, 20/12/2026) : la saisie
/// d'une lettre et son imprimé, le bordereau, le retour, les courriers revenus NPAI. Le détail (contrôles de RIG v2, numéros NUM-017, imprimés
/// des vraies maquettes La Poste, bordereau, NPAI) est prouvé par tests/TransverseRecommandesCheck ; ici, le parcours par le pont.
///
/// LE JEU : un pli recommandé avec AR parti AUJOURD'HUI (v2.DEMANDE_EDITION 800001, LRAR_INFOS 2C08000000016, sans retour), les modalités de
/// retour de RIG_DEV (PARAM_LRAR_INFOS), les tables et colonnes créées si absentes ; la fonction RETOURLRAR donnée au rôle du banc.
/// LE GESTE : « Enregistrer le retour » du pli, réception datée d'aujourd'hui, PAR LE PONT ; jumeau refusé joué d'abord : le même pli sans
/// date ni case « Date non renseignée » -- le message de RIG v2, rien d'écrit (journal inchangé). Relu : la liste du jour, par le pont,
/// montre le pli « Reçu le » à la date saisie.
/// </summary>
// fix-ok: causes mesurees (tests.ps1 ParcoursComplet, 20/12/2026) -- la base des jeux exige DMNED_LIBELLE_DOCUMENT et des cases sans defaut (plantage
// « Cannot insert the value NULL ») ; les droits se jugent dans la base du greffe et RETOURLRAR n'est pas au catalogue des migrations (refus 'RETOURLRAR').
public sealed class SondeRecommandes : ISondeEcran
{
    private const string Numero = "2C08000000016";

    /// <summary>Les cases de DEMANDE_EDITION que RIG_DEV met a 0 par defaut, et que des jeux creent obligatoires sans defaut.</summary>
    private static readonly string[] CasesSansDefaut =
        ["DMNED_HAS_NUMLR", "DMNED_HAS_NUMLRAR", "DMNED_IS_NON_SUPPRESSIBLE", "DMNED_MASQUER_COFFRE_FORT", "DMNED_ENVOI_PAR_MAIL"];

    public string Code => EcranRecommandes.Code;

    public string? Jeu => $"""
        IF OBJECT_ID('v2.LRAR_INFOS') IS NULL
            CREATE TABLE v2.LRAR_INFOS (LRARI_NUM_LRAR varchar(50) NOT NULL PRIMARY KEY, LRARI_DATE_RECEPTION datetime NULL, LRARI_TYPE varchar(10) NOT NULL,
                LRARI_TYPE_DATE varchar(20) NULL, LRARI_SLN_CITATION bit NOT NULL DEFAULT (0));
        IF OBJECT_ID('v2.PARAM_LRAR_INFOS') IS NULL
            CREATE TABLE v2.PARAM_LRAR_INFOS (PRMLI_CODE varchar(20) NOT NULL PRIMARY KEY, PRMLI_LIBELLE varchar(100) NULL, PRMLI_A_GERER bit NOT NULL);
        IF OBJECT_ID('v2.DEMANDE_EDITION') IS NULL CREATE TABLE v2.DEMANDE_EDITION (DMNED_ID_DMNED int NOT NULL PRIMARY KEY);
        IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_ID_DMND') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_ID_DMND int NULL;
        IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_DATE_CREATION') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_DATE_CREATION datetime NULL;
        IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_PHASE_TRAITEMENT') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_PHASE_TRAITEMENT varchar(10) NULL;
        IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_DESIGNATION_DESTINATAIRE') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_DESIGNATION_DESTINATAIRE varchar(255) NULL;
        IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_BLOC_ADRESSE_DESTINATAIRE') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_BLOC_ADRESSE_DESTINATAIRE varchar(800) NULL;
        IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_NUM_DOCUMENT_EDITION') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_NUM_DOCUMENT_EDITION varchar(50) NULL;
        IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_NUM_LRAR') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_NUM_LRAR varchar(50) NULL;
        IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_DATE_PRE_EMISSION') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_DATE_PRE_EMISSION datetime NULL;
        IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_NUM_GROUPE') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_NUM_GROUPE varchar(50) NULL;
        IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_LOT') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_LOT varchar(255) NULL;
        IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_LIBELLE_DOCUMENT') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_LIBELLE_DOCUMENT varchar(255) NULL;
        -- Les cases que d'autres jeux ont creees obligatoires SANS defaut (RIG_DEV : DEFAULT ((0))) : le defaut de RIG_DEV, pour que le pli s'insere.
        {string.Concat(CasesSansDefaut.Select(c => $"""
        IF COL_LENGTH('v2.DEMANDE_EDITION', '{c}') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM sys.default_constraints AS d
                INNER JOIN sys.columns AS k ON k.object_id = d.parent_object_id AND k.column_id = d.parent_column_id
                WHERE d.parent_object_id = OBJECT_ID('v2.DEMANDE_EDITION') AND k.name = '{c}')
            ALTER TABLE v2.DEMANDE_EDITION ADD DEFAULT (0) FOR {c};

        """))}
        EXEC sp_executesql N'
        IF NOT EXISTS (SELECT 1 FROM v2.PARAM_LRAR_INFOS WHERE PRMLI_CODE = ''RECEPTION'')
            INSERT INTO v2.PARAM_LRAR_INFOS (PRMLI_CODE, PRMLI_LIBELLE, PRMLI_A_GERER) VALUES (''RECEPTION'', N''Reçu le'', 1), (''NPAI'', N''NPAI reçu le'', 1),
                (''PAS_ENVOYE'', N''Non envoyé le'', 0);
        IF NOT EXISTS (SELECT 1 FROM v2.LRAR_INFOS WHERE LRARI_NUM_LRAR = ''{Numero}'')
            INSERT INTO v2.LRAR_INFOS (LRARI_NUM_LRAR, LRARI_TYPE, LRARI_SLN_CITATION) VALUES (''{Numero}'', ''LRAR'', 0);
        IF NOT EXISTS (SELECT 1 FROM v2.DEMANDE_EDITION WHERE DMNED_NUM_LRAR = ''{Numero}'')
        BEGIN
            DECLARE @id int = 800001;
            WHILE EXISTS (SELECT 1 FROM v2.DEMANDE_EDITION WHERE DMNED_ID_DMNED = @id) SET @id += 1;
            IF COLUMNPROPERTY(OBJECT_ID(''v2.DEMANDE_EDITION''), ''DMNED_ID_DMNED'', ''IsIdentity'') = 1 SET IDENTITY_INSERT v2.DEMANDE_EDITION ON;
            INSERT INTO v2.DEMANDE_EDITION (DMNED_ID_DMNED, DMNED_DATE_CREATION, DMNED_PHASE_TRAITEMENT, DMNED_LIBELLE_DOCUMENT, DMNED_DESIGNATION_DESTINATAIRE,
                DMNED_BLOC_ADRESSE_DESTINATAIRE, DMNED_NUM_LRAR)
            VALUES (@id, @jour, ''E'', N''Imprimé LRAR La Poste'', N''Maître SONDE RECOMMANDE'', ''8 rue de la Sonde|38000 GRENOBLE'', ''{Numero}'');
            IF COLUMNPROPERTY(OBJECT_ID(''v2.DEMANDE_EDITION''), ''DMNED_ID_DMNED'', ''IsIdentity'') = 1 SET IDENTITY_INSERT v2.DEMANDE_EDITION OFF;
        END', N'@jour datetime', @jour = @aujourdhui;
        """;

    /// <summary>La fonction RETOURLRAR (« Retour LRAR » de RIG v2, absente du catalogue des migrations) donnee a TOUS les roles de la base jetable
    /// du banc -- l'agent de la sonde a les siens, et ServiceDroits juge dans la base du greffe de l'adresse. Rend les roles qui ne l'ont pas (0).</summary>
    private const string Droit = """
        IF NOT EXISTS (SELECT 1 FROM soc.Fonction WHERE Code = 'RETOURLRAR') INSERT INTO soc.Fonction (Code, Libelle, TypeV2) VALUES ('RETOURLRAR', 'Retour LRAR', 'DLL');
        INSERT INTO soc.RoleFonction (Role, Fonction) SELECT r.Nom, 'RETOURLRAR' FROM soc.Role AS r
        WHERE NOT EXISTS (SELECT 1 FROM soc.RoleFonction AS f WHERE f.Role = r.Nom AND f.Fonction = 'RETOURLRAR');
        SELECT COUNT(*) FROM soc.Role AS r WHERE NOT EXISTS (SELECT 1 FROM soc.RoleFonction AS f WHERE f.Role = r.Nom AND f.Fonction = 'RETOURLRAR');
        """;

    public async Task<PreuveSonde> GesteAsync(ContexteSonde c)
    {
        await c.Sql(Droit);
        if (await c.Valeur("SELECT COUNT(*) FROM soc.Role AS r WHERE NOT EXISTS (SELECT 1 FROM soc.RoleFonction AS f WHERE f.Role = r.Nom AND f.Fonction = 'RETOURLRAR')") != "0"
            || await c.Commune(Droit) != "0")
            return new(false, false, "la fonction RETOURLRAR ne se donne pas aux rôles du banc (base du greffe, base commune)");
        var jour = c.Jour.ToString("yyyy-MM-dd");
        var lue = await EcranRecommandes.LireAsync(c.Client, c.Greffe, jour);
        if (lue is not { Mode: EcranRecommandes.Serveur } || lue.Lettres.FirstOrDefault(l => l.Numero == Numero) is not { Retour: null })
            return new(false, false, $"la liste du jour ne montre pas le pli {Numero} sans retour : {lue.Mode} « {lue.Message} », {lue.Lettres.Length} lettre(s)");

        // Jumeau refusé : ni date ni case « Date non renseignée » (OPE_RETOURLRAR_RECEPTION.cs:107-110), rien d'écrit.
        var journalAvant = await c.Journal();
        var refuse = await EcranRecommandes.RetourAsync(c.Client, c.Greffe, new RetourVue([Numero], "Réception", null, false));
        if (refuse.Fait || refuse.Erreurs.All(e => !e.Message.Contains("Date non renseignée", StringComparison.Ordinal)) || await c.Journal() != journalAvant)
            return new(false, false, $"jumeau : retour sans date ni case : « {refuse.Message} », journal {journalAvant} -> {await c.Journal()}");

        var fait = await EcranRecommandes.RetourAsync(c.Client, c.Greffe, new RetourVue([Numero], "Réception", jour, false));
        if (!fait.Fait) return new(false, false, $"Enregistrer le retour du pli {Numero} : refusé « {fait.Message} »");
        var relue = await EcranRecommandes.LireAsync(c.Client, c.Greffe, jour);
        return relue.Lettres.FirstOrDefault(l => l.Numero == Numero) is { Retour: "Reçu le" } l && l.DateRetour?.Date == c.Jour.Date
            ? new(true, true, $"Retour du pli {Numero} enregistré par le pont (« {fait.Message} »), relu dans la liste du jour : {l.Retour} {l.DateRetour:dd/MM/yyyy}. " +
                              $"Refusé d'abord sans date : « {refuse.Message} », rien d'écrit")
            : new(true, false, $"retour rendu fait (« {fait.Message} »), mais relu : {relue.Mode}, retour « {relue.Lettres.FirstOrDefault(x => x.Numero == Numero)?.Retour} »");
    }
}
