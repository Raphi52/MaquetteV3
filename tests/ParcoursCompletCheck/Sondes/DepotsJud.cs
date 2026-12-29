using RigV3Desktop.Pont;

namespace ParcoursCompletCheck;

/// <summary>
/// « Dépôts judiciaires » (PROC_DEPOTJUD, Pont/EcranDepotsJud*.cs) : « Nouvel événement survenu » sur une instance JROP et son dépôt
/// numéroté (RIG v2 : ETP_EVENEMENT_SURVENU et OPE_DEPOT ; écriture : Serveur/Socle/EcransMain/EcritureDepotsJud.cs), joué par le pont
/// puis relu par le pont : la ligne de l'instance montre l'événement déposé, le dépôt porte le numéro de la série. Lot 8 du plan
/// « RIG v3 complet, mesuré par le banc du parcours complet » (28/11/2026).
///
/// LE JEU (identifiants 38005xx) : une instance JROP (code affaire OP38, type RP = « OP » pour la compatibilité du code) dans son
/// affaire, sans client : le dépôt s'écrit facturation décochée, comme RIG v2 le valide, et le message le dit ; le code DJ38 (avec
/// dépôt d'instance, compatible OP, catégorie S38, série JD38S « LC »). Tables et colonnes créées si absentes, aux types de RIG_DEV
/// (RigDatabase\dbo\Tables\CODE_EVE_PRO.sql, EVENEMENT_PROCEDURE.sql, DEPOT_PC.sql).
/// fix-ok: mesure le 28/11/2026 (capture lot8, donnees de dev) -- les 200 instances JROP sont « à facturer » (aucun client) ; le refus
/// « sans client » etait plus strict que RIG v2, qui valide facturation decochee (OPE_FACTU_GESTCOM.cs:947-956) : client retire du jeu.
/// </summary>
public sealed class SondeDepotsJud : ISondeEcran
{
    private const string Role = "2026R38005", CodeEvenement = "DJ38";

    public string Code => "PROC_DEPOTJUD";

    public string? Jeu => """
        IF COL_LENGTH('v2.INSTANCE', 'INSTN_ID_AFFRE') IS NULL ALTER TABLE v2.INSTANCE ADD INSTN_ID_AFFRE int NULL;
        IF COL_LENGTH('v2.INSTANCE', 'INSTN_CODE_AFFAIRE') IS NULL ALTER TABLE v2.INSTANCE ADD INSTN_CODE_AFFAIRE varchar(10) NULL;
        IF COL_LENGTH('v2.INSTANCE', 'INSTN_TYPE_INSTANCE') IS NULL ALTER TABLE v2.INSTANCE ADD INSTN_TYPE_INSTANCE varchar(2) NULL;
        IF COL_LENGTH('v2.INSTANCE', 'INSTN_DATE_ENROLEMENT') IS NULL ALTER TABLE v2.INSTANCE ADD INSTN_DATE_ENROLEMENT datetime NULL;
        IF COL_LENGTH('v2.INSTANCE', 'INSTN_NATURE_AFFAIRE') IS NULL ALTER TABLE v2.INSTANCE ADD INSTN_NATURE_AFFAIRE varchar(10) NULL;
        IF OBJECT_ID(N'v2.CODE_AFFAIRE') IS NULL CREATE TABLE v2.CODE_AFFAIRE (R_CODEAFFAIR_VALEUR varchar(10) NOT NULL PRIMARY KEY);
        IF COL_LENGTH('v2.CODE_AFFAIRE', 'R_CODEAFFAIR_LIBELLE_ECRAN') IS NULL ALTER TABLE v2.CODE_AFFAIRE ADD R_CODEAFFAIR_LIBELLE_ECRAN varchar(100) NULL;
        IF COL_LENGTH('v2.CODE_AFFAIRE', 'R_CODEAFFAIR_TYPE_NUM_ROLE') IS NULL ALTER TABLE v2.CODE_AFFAIRE ADD R_CODEAFFAIR_TYPE_NUM_ROLE varchar(5) NULL;
        IF COL_LENGTH('v2.CODE_AFFAIRE', 'R_CODEAFFAIR_TYPE_INSTANCE') IS NULL ALTER TABLE v2.CODE_AFFAIRE ADD R_CODEAFFAIR_TYPE_INSTANCE varchar(2) NULL;
        IF OBJECT_ID(N'v2.NATURE_AFFAIRE') IS NULL
            CREATE TABLE v2.NATURE_AFFAIRE (R_NATUREAFFA_VALEUR varchar(10) NOT NULL PRIMARY KEY, R_NATUREAFFA_LIBELLE_ECRAN varchar(100) NULL);
        IF OBJECT_ID(N'v2.CODE_EVE_PRO') IS NULL
            CREATE TABLE v2.CODE_EVE_PRO (R_CODEEVEPRO_VALEUR varchar(10) NOT NULL PRIMARY KEY, R_CODEEVEPRO_LIBELLE_ECRAN varchar(35) NOT NULL);
        IF COL_LENGTH('v2.CODE_EVE_PRO', 'R_CODEEVEPRO_TYPE_EVE_PRO') IS NULL ALTER TABLE v2.CODE_EVE_PRO ADD R_CODEEVEPRO_TYPE_EVE_PRO varchar(1) NULL;
        IF COL_LENGTH('v2.CODE_EVE_PRO', 'R_CODEEVEPRO_UTILISABLE_SAISIE') IS NULL ALTER TABLE v2.CODE_EVE_PRO ADD R_CODEEVEPRO_UTILISABLE_SAISIE bit NULL;
        IF COL_LENGTH('v2.CODE_EVE_PRO', 'R_CODEEVEPRO_AVEC_DEPOT') IS NULL ALTER TABLE v2.CODE_EVE_PRO ADD R_CODEEVEPRO_AVEC_DEPOT bit NULL;
        IF COL_LENGTH('v2.CODE_EVE_PRO', 'R_CODEEVEPRO_CATEGORIE_DEPOT_INS') IS NULL ALTER TABLE v2.CODE_EVE_PRO ADD R_CODEEVEPRO_CATEGORIE_DEPOT_INS varchar(3) NULL;
        IF COL_LENGTH('v2.CODE_EVE_PRO', 'R_CODEEVEPRO_COMPATIBLE_OP') IS NULL ALTER TABLE v2.CODE_EVE_PRO ADD R_CODEEVEPRO_COMPATIBLE_OP bit NOT NULL DEFAULT (0);
        IF COL_LENGTH('v2.CODE_EVE_PRO', 'R_CODEEVEPRO_AVEC_PIECE_NUMERISE_INSMES') IS NULL ALTER TABLE v2.CODE_EVE_PRO ADD R_CODEEVEPRO_AVEC_PIECE_NUMERISE_INSMES bit NOT NULL DEFAULT (0);
        IF COL_LENGTH('v2.CODE_EVE_PRO', 'R_CODEEVEPRO_NATURE_DOC_GED') IS NULL ALTER TABLE v2.CODE_EVE_PRO ADD R_CODEEVEPRO_NATURE_DOC_GED varchar(50) NULL;
        IF COL_LENGTH('v2.CODE_EVE_PRO', 'R_CODEEVEPRO_TYPE_DEPOSANT_GED') IS NULL ALTER TABLE v2.CODE_EVE_PRO ADD R_CODEEVEPRO_TYPE_DEPOSANT_GED varchar(50) NULL;
        IF COL_LENGTH('v2.CODE_EVE_PRO', 'R_CODEEVEPRO_CODE_EVE_PRO_FUTUR') IS NULL ALTER TABLE v2.CODE_EVE_PRO ADD R_CODEEVEPRO_CODE_EVE_PRO_FUTUR varchar(10) NULL;
        IF COL_LENGTH('v2.CODE_EVE_PRO', 'R_CODEEVEPRO_MOIS_DATE_FIXE') IS NULL ALTER TABLE v2.CODE_EVE_PRO ADD R_CODEEVEPRO_MOIS_DATE_FIXE tinyint NULL;
        IF COL_LENGTH('v2.CODE_EVE_PRO', 'R_CODEEVEPRO_JOURS_DATE_FIXE') IS NULL ALTER TABLE v2.CODE_EVE_PRO ADD R_CODEEVEPRO_JOURS_DATE_FIXE tinyint NULL;
        IF COL_LENGTH('v2.CODE_EVE_PRO', 'R_CODEEVEPRO_SEMAINES_DATE_FIXE') IS NULL ALTER TABLE v2.CODE_EVE_PRO ADD R_CODEEVEPRO_SEMAINES_DATE_FIXE tinyint NULL;
        IF COL_LENGTH('v2.CODE_EVE_PRO', 'R_CODEEVEPRO_MOIS_DATE_MAXI') IS NULL ALTER TABLE v2.CODE_EVE_PRO ADD R_CODEEVEPRO_MOIS_DATE_MAXI tinyint NULL;
        IF COL_LENGTH('v2.CODE_EVE_PRO', 'R_CODEEVEPRO_JOURS_DATE_MAXI') IS NULL ALTER TABLE v2.CODE_EVE_PRO ADD R_CODEEVEPRO_JOURS_DATE_MAXI tinyint NULL;
        IF COL_LENGTH('v2.CODE_EVE_PRO', 'R_CODEEVEPRO_SEMAINES_DATE_MAXI') IS NULL ALTER TABLE v2.CODE_EVE_PRO ADD R_CODEEVEPRO_SEMAINES_DATE_MAXI tinyint NULL;
        IF COL_LENGTH('v2.CODE_EVE_PRO', 'R_CODEEVEPRO_MOIS_DATE_MINI') IS NULL ALTER TABLE v2.CODE_EVE_PRO ADD R_CODEEVEPRO_MOIS_DATE_MINI tinyint NULL;
        IF COL_LENGTH('v2.CODE_EVE_PRO', 'R_CODEEVEPRO_JOURS_DATE_MINI') IS NULL ALTER TABLE v2.CODE_EVE_PRO ADD R_CODEEVEPRO_JOURS_DATE_MINI tinyint NULL;
        IF COL_LENGTH('v2.CODE_EVE_PRO', 'R_CODEEVEPRO_SEMAINES_DATE_MINI') IS NULL ALTER TABLE v2.CODE_EVE_PRO ADD R_CODEEVEPRO_SEMAINES_DATE_MINI tinyint NULL;
        IF OBJECT_ID(N'v2.EVENEMENT_PROCEDURE') IS NULL
            CREATE TABLE v2.EVENEMENT_PROCEDURE (EVNPR_ID_EVNPR int NOT NULL PRIMARY KEY, EVNPR_ID_INSTN int NULL, EVNPR_NUM_ORDRE smallint NULL,
                EVNPR_CODE_EVE_PRO varchar(10) NOT NULL, EVNPR_DATE datetime NULL, EVNPR_SURVENU bit NULL, EVNPR_DELAI_EXPIRE bit NULL);
        IF COL_LENGTH('v2.EVENEMENT_PROCEDURE', 'EVNPR_NUMERO_SOURCE') IS NULL ALTER TABLE v2.EVENEMENT_PROCEDURE ADD EVNPR_NUMERO_SOURCE varchar(36) NULL;
        IF COL_LENGTH('v2.EVENEMENT_PROCEDURE', 'EVNPR_TYPE_EVE_PRO') IS NULL ALTER TABLE v2.EVENEMENT_PROCEDURE ADD EVNPR_TYPE_EVE_PRO varchar(1) NULL;
        IF COL_LENGTH('v2.EVENEMENT_PROCEDURE', 'EVNPR_AVEC_PIECE_NUMERISE') IS NULL ALTER TABLE v2.EVENEMENT_PROCEDURE ADD EVNPR_AVEC_PIECE_NUMERISE bit NULL;
        IF COL_LENGTH('v2.EVENEMENT_PROCEDURE', 'EVNPR_NATURE_DOC_GED') IS NULL ALTER TABLE v2.EVENEMENT_PROCEDURE ADD EVNPR_NATURE_DOC_GED varchar(50) NULL;
        IF COL_LENGTH('v2.EVENEMENT_PROCEDURE', 'EVNPR_TYPE_DEPOSANT_GED') IS NULL ALTER TABLE v2.EVENEMENT_PROCEDURE ADD EVNPR_TYPE_DEPOSANT_GED varchar(50) NULL;
        IF OBJECT_ID(N'v2.DEPOT_PC') IS NULL CREATE TABLE v2.DEPOT_PC (DPTPC_ID_DPTPC int NOT NULL PRIMARY KEY, DPTPC_ID_EVNPR int NOT NULL);
        IF COL_LENGTH('v2.DEPOT_PC', 'DPTPC_NUM_DEPOT') IS NULL ALTER TABLE v2.DEPOT_PC ADD DPTPC_NUM_DEPOT varchar(15) NULL;
        IF COL_LENGTH('v2.DEPOT_PC', 'DPTPC_DATE') IS NULL ALTER TABLE v2.DEPOT_PC ADD DPTPC_DATE datetime NULL;
        IF COL_LENGTH('v2.DEPOT_PC', 'DPTPC_CATEGORIE_DEPOT') IS NULL ALTER TABLE v2.DEPOT_PC ADD DPTPC_CATEGORIE_DEPOT varchar(3) NULL;
        IF COL_LENGTH('v2.DEPOT_PC', 'DPTPC_ETAT_INFO') IS NULL ALTER TABLE v2.DEPOT_PC ADD DPTPC_ETAT_INFO varchar(1) NULL;
        IF COL_LENGTH('v2.DEPOT_PC', 'DPTPC_NUMERO_SOURCE') IS NULL ALTER TABLE v2.DEPOT_PC ADD DPTPC_NUMERO_SOURCE varchar(36) NULL;
        IF COL_LENGTH('v2.DEPOT_PC', 'DPTPC_TOP_EXPERIAN') IS NULL ALTER TABLE v2.DEPOT_PC ADD DPTPC_TOP_EXPERIAN bit NULL;
        IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = 'JD38S')
            INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut) VALUES ('JD38S', YEAR(@aujourdhui), 'LC', 4, 'DP38', 5, 1);
        IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = 'DMD')
            INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut) VALUES ('DMD', YEAR(@aujourdhui), 'LAQC', 2, 'D', 5, 1);
        IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = 'ARRD') INSERT INTO num.Compteur (Type, Annee, Jour, Structure, CodageAnnee, Lettre, TailleChrono, Debut) VALUES ('ARRD', YEAR(GETDATE()), DATEPART(dayofyear, GETDATE()), 'LAQC', 2, 'A', 5, 1);
        EXEC sp_executesql N'
        INSERT INTO v2.CODE_AFFAIRE (R_CODEAFFAIR_VALEUR, R_CODEAFFAIR_LIBELLE_ECRAN, R_CODEAFFAIR_TYPE_NUM_ROLE, R_CODEAFFAIR_TYPE_INSTANCE)
            VALUES (''OP38'', ''Requête de la sonde lot 8'', ''JROP'', ''RP'');
        INSERT INTO v2.CODE_EVE_PRO (R_CODEEVEPRO_VALEUR, R_CODEEVEPRO_LIBELLE_ECRAN, R_CODEEVEPRO_TYPE_EVE_PRO, R_CODEEVEPRO_UTILISABLE_SAISIE,
                R_CODEEVEPRO_AVEC_DEPOT, R_CODEEVEPRO_CATEGORIE_DEPOT_INS, R_CODEEVEPRO_COMPATIBLE_OP)
            VALUES (''DJ38'', ''Dépôt de requête (sonde)'', ''1'', 1, 1, ''S38'', 1);
        INSERT INTO rcs.CategorieDepot (Code, TypeNumeroDepot) VALUES (''S38'', ''JD38S'');
        INSERT INTO jeu.Affaire (Id, CreeLe) VALUES (3800511, @aujourdhui);
        INSERT INTO v2.INSTANCE (INSTN_ID_INSTN, INSTN_NUM_ROLE, INSTN_NOM_COURANT, INSTN_ID_AFFRE, INSTN_CODE_AFFAIRE, INSTN_TYPE_INSTANCE, INSTN_DATE_ENROLEMENT)
            VALUES (3800501, ''2026R38005'', ''SONDE DEPOT JUDICIAIRE'', 3800511, ''OP38'', ''RP'', @aujourdhui);
        ', N'@aujourdhui datetime', @aujourdhui;
        -- Lot 16 (le certificat de depot et les editions de l'evenement, EcritureDepotsJud.cs) : ce que les editions lisent et ecrivent,
        -- aux types de RIG_DEV (INFORMATION_SCHEMA de SQL-DEV\DEV, lu le 28/11/2026), et le parametre DEPOT_INS de RIG_DEV (sa liste).
        IF OBJECT_ID(N'v2.CEP_EDITION') IS NULL
            CREATE TABLE v2.CEP_EDITION (CEPED_ID_CEPED int NOT NULL PRIMARY KEY, CEPED_CODE_EVE_PRO varchar(10) NOT NULL, CEPED_TYPE_EP varchar(1) NOT NULL,
                CEPED_CODE_EDITION varchar(32) NOT NULL, CEPED_DESTI_MODE_ENVOI varchar(max) NULL);
        IF COL_LENGTH('v2.CEP_EDITION', 'CEPED_CONDITION') IS NULL ALTER TABLE v2.CEP_EDITION ADD CEPED_CONDITION varchar(250) NULL;
        IF COL_LENGTH('v2.CEP_EDITION', 'CEPED_AUTRE_PARAMETRE') IS NULL ALTER TABLE v2.CEP_EDITION ADD CEPED_AUTRE_PARAMETRE varchar(100) NULL;
        IF OBJECT_ID(N'v2.DESTINATAIRE_INSTITUTIONNEL') IS NULL
            CREATE TABLE v2.DESTINATAIRE_INSTITUTIONNEL (DTINS_CODE varchar(10) NOT NULL PRIMARY KEY, DTINS_LIBELLE varchar(100) NOT NULL,
                DTINS_BLOC_ADRESSE varchar(150) NULL, DTINS_TYPE varchar(10) NOT NULL, DTINS_ADRESSE_MAIL varchar(1000) NULL, DTINS_NOM_COFFRE varchar(100) NULL,
                DTINS_DATE_DEMARRAGE_COFFRE datetime NULL, DTINS_ACTIF bit NOT NULL);
        IF OBJECT_ID(N'v2.PARAMETRE_EDITION') IS NULL
            CREATE TABLE v2.PARAMETRE_EDITION (PRMED_CODE varchar(40) NOT NULL PRIMARY KEY, PRMED_LIBELLE varchar(100) NOT NULL,
                PRMED_LISTE varchar(4000) NOT NULL DEFAULT '', PRMED_TYPE_GENERATION varchar(15) NULL, PRMED_CODE_MAQUETTE varchar(40) NULL);
        IF COL_LENGTH('v2.PARAMETRE_EDITION', 'PRMED_CODE_DOCUMENT') IS NULL ALTER TABLE v2.PARAMETRE_EDITION ADD PRMED_CODE_DOCUMENT varchar(20) NULL;
        IF COL_LENGTH('v2.PARAMETRE_EDITION', 'PRMED_IMPRESSION') IS NULL ALTER TABLE v2.PARAMETRE_EDITION ADD PRMED_IMPRESSION bit NOT NULL DEFAULT (0);
        IF COL_LENGTH('v2.PARAMETRE_EDITION', 'PRMED_TYPE_GENERATION') IS NULL ALTER TABLE v2.PARAMETRE_EDITION ADD PRMED_TYPE_GENERATION varchar(15) NULL;
        IF COL_LENGTH('v2.PARAMETRE_EDITION', 'PRMED_CODE_MAQUETTE') IS NULL ALTER TABLE v2.PARAMETRE_EDITION ADD PRMED_CODE_MAQUETTE varchar(40) NULL;
        IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_CODE_ENTITE_SOURCE') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_CODE_ENTITE_SOURCE varchar(16) NULL;
        IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_VALEUR_ID_SOURCE') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_VALEUR_ID_SOURCE varchar(40) NULL;
        IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_ENVOI_AU_COFFRE') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_ENVOI_AU_COFFRE bit NULL DEFAULT (0);
        IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_PARAMETRE_GENERATION') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_PARAMETRE_GENERATION varchar(max) NULL;
        IF COL_LENGTH('v2.INSTANCE', 'INSTN_ID_PREVE') IS NULL ALTER TABLE v2.INSTANCE ADD INSTN_ID_PREVE int NULL;
        EXEC sp_executesql N'
        IF NOT EXISTS (SELECT 1 FROM v2.PARAMETRE_EDITION WHERE PRMED_CODE = ''DEPOT_INS'')
            INSERT INTO v2.PARAMETRE_EDITION (PRMED_CODE, PRMED_LIBELLE, PRMED_LISTE, PRMED_TYPE_GENERATION, PRMED_CODE_MAQUETTE)
            VALUES (''DEPOT_INS'', ''Certificat de dépot INS'', ''<PARAMETRES CODE_ENTITE_SOURCE="DEPOT_PC" CODE_MAQUETTE="3801_DEPOT_INS" CODE_PROCESSUS="EDIT_DEPOT" IMPRESSION="1" LIBELLE_DOCUMENT="Certificat de dépot INS" TYPE_GENERATION="FUSION_RIG" />'',
                    ''FUSION_RIG'', ''3801_DEPOT_INS'');
        ';
        """;

    public async Task<PreuveSonde> GesteAsync(ContexteSonde c)
    {
        var date = c.Jour.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var codes = await EcranDepotsJud.CodesAsync(c.Client, c.Greffe, Role);
        if (codes.Mode != "serveur" || codes.Codes.All(x => x.Code != CodeEvenement))
            return new(false, false, $"Les codes de l'instance {Role} : {codes.Mode} « {codes.Message} », {codes.Codes.Length} code(s), {CodeEvenement} absent");
        // Lot 16 : « Editer un certificat de dépôt » coche (la case de RIG v2, OPE_DEPOT.Designer.cs:109) -- le certificat DEPOT_INS est
        // pose dans la file des editions, rattache a la demande DEPOTJUD, source DEPOT_PC = le numero source du depot, au coffre.
        var r = await EcranDepotsJud.EnregistrerAsync(c.Client, c.Greffe, Role, CodeEvenement, date, certificat: true);
        if (!r.Fait) return new(false, false, $"Déposer sur {Role} : {(r.SansEcrivain ? "démonstration" : "refusé")} « {r.Message} »");
        var vue = await EcranDepotsJud.VueAsync(c.Client, c.Greffe);
        var ligne = vue.Lignes.FirstOrDefault(l => l.Numero == Role);
        var attendu = $"Dépôt de requête (sonde) ({c.Jour:dd/MM/yyyy})";
        var depot = await c.Valeur("""
            SELECT TOP (1) d.DPTPC_NUM_DEPOT FROM v2.DEPOT_PC AS d JOIN v2.EVENEMENT_PROCEDURE AS e ON e.EVNPR_ID_EVNPR = d.DPTPC_ID_EVNPR
            WHERE e.EVNPR_ID_INSTN = 3800501 AND e.EVNPR_CODE_EVE_PRO = 'DJ38' AND d.DPTPC_CATEGORIE_DEPOT = 'S38'
            """);
        var certificat = await c.Valeur($"""
            SELECT COUNT(*) FROM v2.DEMANDE_EDITION AS de JOIN rcs.DemandeLiee AS dm ON dm.Id = de.DMNED_ID_DMND
            JOIN v2.DEPOT_PC AS d ON d.DPTPC_NUMERO_SOURCE = de.DMNED_VALEUR_ID_SOURCE
            WHERE de.DMNED_LIBELLE_DOCUMENT = N'Certificat de dépôt - {depot.Replace("'", "''", StringComparison.Ordinal)}' AND dm.CodeFonction = 'DEPOTJUD'
              AND de.DMNED_CODE_ENTITE_SOURCE = 'DEPOT_PC' AND de.DMNED_ENVOI_AU_COFFRE = 1 AND de.DMNED_PHASE_TRAITEMENT = 'C'
              AND d.DPTPC_NUM_DEPOT = N'{depot.Replace("'", "''", StringComparison.Ordinal)}'
              AND CAST(de.DMNED_PARAMETRE_GENERATION AS xml).value('(/PARAMETRES/@CODE_MAQUETTE)[1]', 'varchar(40)') = '3801_DEPOT_INS'
              AND CAST(de.DMNED_PARAMETRE_GENERATION AS xml).exist('/PARAMETRES/@LISTE_ENTITE_DESTINATION') = 1
            """);
        return vue.Mode == "serveur" && ligne?.DernierEvenement == attendu && depot.StartsWith("DP38", StringComparison.Ordinal) && r.Message.Contains(depot, StringComparison.Ordinal)
               && r.Message.Contains("sans facture", StringComparison.Ordinal)
               && r.Message.Contains($"« Certificat de dépôt - {depot} » placé dans la file des éditions", StringComparison.Ordinal) && certificat == "1"
            ? new(true, true, $"Déposer fait (« {r.Message} »), relu par le pont : dernier événement « {ligne.DernierEvenement} », dépôt {depot}, certificat relu dans la file des éditions")
            : new(true, false, $"Déposer rendu fait, mais relu {vue.Mode} « {ligne?.DernierEvenement ?? "instance absente"} » (attendu « {attendu} »), dépôt « {depot} », certificat dans la file : {certificat} (« {r.Message} »)");
    }
}
