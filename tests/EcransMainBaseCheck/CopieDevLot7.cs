using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3Desktop;
using RigV3Desktop.Pont;

// Banc du LOT 7 du plan « copie de dev enrichie » (30/11/2026) : le TRANSFERT en comptabilité de « Comptabiliser » les factures d'une
// journée (EcritureComptabilisation.TransfererAsync, RigMetier\Facture\Comptabilisation.cs ComptabiliserFacturesJour :33-101 et
// Compta\Compta_Ligne_Ecriture.cs SauvePiece :70-150), joué par le pont (EcranComptabilisation.ValiderFacturesAsync) sur la meme base
// jetable et le meme serveur en memoire, a la fin de Program.cs. Rejoue dans l'application sur la copie de RIG_DEV (SELARL, tresorerie
// utilisee, exercice E2026 ouvert), « Comptabiliser » etait refuse a chaque journee : la V3 ne faisait pas ce transfert.
// Le greffe du banc recoit le parametrage de RIG_DEV (GREFFE_PARAMETRE, lu le 30/11/2026) : SELARL, comptes 70600003 (emoluments a 20 %),
// 70600000 (19,6 %), 44580000 (TVA en attente), 70640000 / 70650000 / 70660000 (debours BODACC, INPI, autres), 41100000 (collectif
// client), journal « L7TVA » de compteur « L7GEN ». Tables COMPTA_* aux types de RIG_DEV (INFORMATION_SCHEMA, 30/11/2026).
// Identifiants : a partir de 4 700 000 ((40 + 7) x 100 000), codes « L7C… ».
//
// LA JOURNEE DU 12/04/1972 : deux factures non comptabilisees de la demande L7C0000001.
//   L7C-F1 : 2 x 50,00 HT a 20 % + BODACC 10,00 + INPI 2,50 ; 1 x 10,00 HT a 19,6 % + autres debours 1,25  -> 145,71 TTC
//   L7C-F2 : 1 x 30,00 HT a 20 %                                                                         ->  36,00 TTC
// La piece attendue (6 lignes, equilibree a 181,71) : 41100000 au debit 181,71 « TTC facture » ; au credit 70600003 140,00 (les 19,6 %
// y vont aussi : RIG v2 compare un real lu en double a 19.6, jamais egal, EcritureComptabilisation.cs), 70640000 10,00, 70650000 2,50,
// 70660000 1,25, 44580000 27,96 (la TVA = TTC - tout le reste).
//
// L'ENTREE QUI REND LA SECTION ROUGE si l'ecriture etait fausse (vu rouge, defaut reinjecte, compte rendu du lot 7) :
//   - l'ancien refus (« doivent être transférées en comptabilité ») : le geste accepte serait refuse ;
//   - l'exercice L7E1972 « Clôturé » : sans la garde de :47, la piece serait ecrite dans un exercice ferme ; son JUMEAU « Ouvert » accepte ;
//   - le compte INPI vide avec 2,50 d'INPI : sans la garde de :73, une ligne sans compte ; son JUMEAU (compte remis) accepte.
/// <summary>Ce que Program.cs prete au banc du lot 7 du plan « copie de dev enrichie ».</summary>
internal sealed record BancCopieDevLot7(Func<string, (string Nom, object? Valeur)[], Task> ExecuterSql, Action<bool, string> Verifier,
                                        string Connexion, ClientServeur Client, string Greffe)
{
    private const string Journee = "1972-04-12";

    private Task Sql(string sql) => ExecuterSql(sql, []);

    private void Exiger(bool ok, string quoi) => Verifier(ok, quoi);

    private async Task<string> Valeur(string sql)
    {
        await using var cn = new SqlConnection(Connexion);
        await cn.OpenAsync();
        await using var cmd = new SqlCommand(sql, cn);
        return Convert.ToString(await cmd.ExecuteScalarAsync(), CultureInfo.InvariantCulture) ?? "";
    }

    /// <summary>Ce qu'un refus ne doit pas avoir touche : lignes ecrites, compteur, factures figees, demandes, journal des gestes.</summary>
    private Task<string> Etat() => Valeur("""
        SELECT CONCAT((SELECT COUNT(*) FROM v2.COMPTA_LIGNE_ECRITURE), '|',
                      (SELECT CCPTU_DERNIER_CHRONO_AFFECTE FROM v2.COMPTA_COMPTEUR WHERE CCPTU_CODE_COMPTEUR = 'L7GEN' AND CCPTU_CODE_EXERCICE = 'L7E1972'), '|',
                      (SELECT COUNT(*) FROM v2.FACTURE WHERE FACTU_NUMERO_FACTURE LIKE 'L7C-F%' AND FACTU_DATE_COMPTABILISATION IS NOT NULL), '|',
                      (SELECT COUNT(*) FROM v2.DEMANDE WHERE DMND_CODE_PROSS = 'COMPTABILISATION'), '|',
                      (SELECT COUNT(*) FROM soc.Journal))
        """);

    public async Task JouerAsync()
    {
        await Sql("""
            IF OBJECT_ID(N'v2.COMPTA_EXERCICE') IS NULL
                CREATE TABLE v2.COMPTA_EXERCICE (CEXER_CODE_EXERCICE varchar(20) NOT NULL PRIMARY KEY, CEXER_DATE_OUVERTURE datetime NOT NULL,
                    CEXER_DATE_CLOTURE datetime NULL, CEXER_ETAT_COMPTABLE varchar(30) NOT NULL);
            IF OBJECT_ID(N'v2.COMPTA_JOURNAL') IS NULL
                CREATE TABLE v2.COMPTA_JOURNAL (CJOUR_CODE_JOURNAL varchar(8) NOT NULL PRIMARY KEY, CJOUR_CODE_COMPTEUR varchar(20) NOT NULL,
                    CJOUR_DATE_SOMMEIL datetime NULL);
            IF OBJECT_ID(N'v2.COMPTA_COMPTEUR') IS NULL
                CREATE TABLE v2.COMPTA_COMPTEUR (CCPTU_CODE_COMPTEUR varchar(20) NOT NULL, CCPTU_CODE_EXERCICE varchar(20) NOT NULL,
                    CCPTU_DERNIER_CHRONO_AFFECTE bigint NULL, PRIMARY KEY (CCPTU_CODE_COMPTEUR, CCPTU_CODE_EXERCICE));
            IF OBJECT_ID(N'v2.COMPTA_LIGNE_ECRITURE') IS NULL
                CREATE TABLE v2.COMPTA_LIGNE_ECRITURE (CLECR_ID_LIGNE_ECRITURE bigint IDENTITY(1, 1) NOT NULL PRIMARY KEY,
                    CLECR_NUMERO_COMPTE varchar(17) NOT NULL, CLECR_CODE_JOURNAL varchar(8) NOT NULL, CLECR_CODE_EXERCICE varchar(20) NOT NULL,
                    CLECR_NUMERO_PIECE int NOT NULL, CLECR_LIBELLE varchar(255) NULL, CLECR_DEBIT money NULL, CLECR_CREDIT money NULL,
                    CLECR_MODIFIABLE bit NOT NULL DEFAULT (1), CLECR_REFERENCE varchar(255) NULL, CLECR_DATE_COMPTABLE datetime NOT NULL,
                    CLECR_DATE_CREATION datetime NOT NULL, CLECR_DATE_DERNIERE_MODIFICATION datetime NOT NULL, CLECR_ID_UTILISATEUR int NULL);
            IF COL_LENGTH('v2.ARTICLE_UTILISE', 'ARTUT_NUMERO_FACTURE') IS NULL ALTER TABLE v2.ARTICLE_UTILISE ADD ARTUT_NUMERO_FACTURE varchar(25) NULL;
            IF COL_LENGTH('v2.ARTICLE_UTILISE', 'ARTUT_PRIX_UHT') IS NULL ALTER TABLE v2.ARTICLE_UTILISE ADD ARTUT_PRIX_UHT money NULL;
            IF COL_LENGTH('v2.ARTICLE_UTILISE', 'ARTUT_QUANTITE') IS NULL ALTER TABLE v2.ARTICLE_UTILISE ADD ARTUT_QUANTITE smallint NULL;
            IF COL_LENGTH('v2.ARTICLE_UTILISE', 'ARTUT_TAUX_TVA') IS NULL ALTER TABLE v2.ARTICLE_UTILISE ADD ARTUT_TAUX_TVA real NULL;
            IF COL_LENGTH('v2.ARTICLE_UTILISE', 'ARTUT_MONTANT_BODACC') IS NULL ALTER TABLE v2.ARTICLE_UTILISE ADD ARTUT_MONTANT_BODACC money NULL;
            IF COL_LENGTH('v2.ARTICLE_UTILISE', 'ARTUT_MONTANT_INPI') IS NULL ALTER TABLE v2.ARTICLE_UTILISE ADD ARTUT_MONTANT_INPI money NULL;
            IF COL_LENGTH('v2.ARTICLE_UTILISE', 'ARTUT_MONTANT_AUTRE') IS NULL ALTER TABLE v2.ARTICLE_UTILISE ADD ARTUT_MONTANT_AUTRE money NULL;
            IF COL_LENGTH('v2.AFFAIRE', 'AFFRE_ID_UTLST_EN_COURS') IS NULL ALTER TABLE v2.AFFAIRE ADD AFFRE_ID_UTLST_EN_COURS int NULL;
            IF COL_LENGTH('v2.FACTURE', 'FACTU_DATE_CREATION') IS NULL ALTER TABLE v2.FACTURE ADD FACTU_DATE_CREATION datetime NULL;
            IF COL_LENGTH('v2.FACTURE', 'FACTU_MONTANT_TTC') IS NULL ALTER TABLE v2.FACTURE ADD FACTU_MONTANT_TTC money NULL;
            IF COL_LENGTH('v2.FACTURE', 'FACTU_DATE_COMPTABILISATION') IS NULL ALTER TABLE v2.FACTURE ADD FACTU_DATE_COMPTABILISATION datetime NULL;
            """);
        // Les factures des sections precedentes encore a comptabiliser sont figees le 01/01/1900 le temps de la section (une facture sans
        // demande bloquerait tout l'arbre, OPE_COMPTABILISATION.cs:186-193), puis rendues ; le parametrage du greffe est retire a la fin.
        var aRendre = await Valeur("SELECT STRING_AGG(CAST(FACTU_NUMERO_FACTURE AS varchar(max)), '|') FROM v2.FACTURE WHERE FACTU_DATE_COMPTABILISATION IS NULL");
        await Sql("""
            UPDATE v2.FACTURE SET FACTU_DATE_COMPTABILISATION = '19000101' WHERE FACTU_DATE_COMPTABILISATION IS NULL;

            INSERT INTO v2.AFFAIRE (AFFRE_ID_AFFRE, AFFRE_LIBELLE, AFFRE_DATE_CREATION) VALUES (4700001, 'L7 COMPTABILISATION', '19720412');
            INSERT INTO v2.DEMANDE (DMND_ID_DMND, DMND_NUM_DEMANDE, DMND_ETAT_DEMANDE, DMND_EN_COURS, DMND_CODE_PROSS, DMND_DATE_CREATION, DMND_ID_AFFRE)
            VALUES (4700001, 'L7C0000001', 'V', 0, 'IMM', '19720412', 4700001);
            INSERT INTO v2.FACTURE (FACTU_NUMERO_FACTURE, FACTU_NUM_DEMANDE, FACTU_DATE_CREATION, FACTU_MONTANT_TTC, FACTU_DATE_COMPTABILISATION) VALUES
                ('L7C-F1', 'L7C0000001', '19720412 09:30', 145.71, NULL), ('L7C-F2', 'L7C0000001', '19720412 17:05', 36.00, NULL);
            INSERT INTO v2.ARTICLE_UTILISE (ARTUT_ID_ARTUT, ARTUT_ID_AFFRE, ARTUT_MONTANT_TTC, ARTUT_NUMERO_FACTURE, ARTUT_PRIX_UHT, ARTUT_QUANTITE,
                                            ARTUT_TAUX_TVA, ARTUT_MONTANT_BODACC, ARTUT_MONTANT_INPI, ARTUT_MONTANT_AUTRE) VALUES
                (4700011, 4700001, 132.50, 'L7C-F1', 50.00, 2, 20, 10.00, 2.50, NULL),
                (4700012, 4700001, 13.21, 'L7C-F1', 10.00, 1, 19.6, NULL, NULL, 1.25),
                (4700013, 4700001, 36.00, 'L7C-F2', 30.00, 1, 20, NULL, NULL, NULL);

            INSERT INTO v2.COMPTA_EXERCICE (CEXER_CODE_EXERCICE, CEXER_DATE_OUVERTURE, CEXER_DATE_CLOTURE, CEXER_ETAT_COMPTABLE)
            VALUES ('L7E1972', '19720101', '19721231 23:59:59', N'Clôturé');
            INSERT INTO v2.COMPTA_JOURNAL (CJOUR_CODE_JOURNAL, CJOUR_CODE_COMPTEUR, CJOUR_DATE_SOMMEIL) VALUES ('L7TVA', 'L7GEN', NULL);
            INSERT INTO v2.COMPTA_COMPTEUR (CCPTU_CODE_COMPTEUR, CCPTU_CODE_EXERCICE, CCPTU_DERNIER_CHRONO_AFFECTE) VALUES ('L7GEN', 'L7E1972', 41);

            DELETE FROM soc.ParametreGreffe WHERE Colonne LIKE 'GRPAR_COMPTA%' OR Colonne = 'GRPAR_COMPTE_COLLECTIF_CLT';
            -- sql_variant : chaque valeur garde son type (un VALUES a plusieurs lignes les convertirait toutes au type de la premiere).
            INSERT INTO soc.ParametreGreffe (Colonne, Valeur, TypeV2) VALUES ('GRPAR_COMPTA_TRESO_USED', CAST(CAST(1 AS bit) AS sql_variant), 'bit');
            INSERT INTO soc.ParametreGreffe (Colonne, Valeur, TypeV2) SELECT c, CAST(v AS sql_variant), 'varchar' FROM (VALUES
                ('GRPAR_COMPTA_TYPE_COMPTA', 'SELARL'),
                ('GRPAR_COMPTA_EMOL_HT_20', '70600003'), ('GRPAR_COMPTA_EMOL_HT_196', '70600000'), ('GRPAR_COMPTA_EMOL_HT_186', ''),
                ('GRPAR_COMPTA_EMOL_HT_206', ''), ('GRPAR_COMPTA_TVA_ATTENTE', '44580000'), ('GRPAR_COMPTA_DEB_BODACC', '70640000'),
                ('GRPAR_COMPTA_DEB_INPI', ''), ('GRPAR_COMPTA_DEB_AUTRE_EXO', '70660000'), ('GRPAR_COMPTA_JOURNAL_ECRITURE_AUTO_TVA', 'L7TVA'),
                ('GRPAR_COMPTE_COLLECTIF_CLT', '41100000')) AS p (c, v);
            """);
        try
        {
            // 1. L'exercice qui couvre la journee est « Clôturé » : refus de RIG v2 (Comptabilisation.cs:48), rien d'ecrit.
            var avant = await Etat();
            var clos = await EcranComptabilisation.ValiderFacturesAsync(Client, Greffe, [Journee]);
            Exiger(!clos.Fait && clos.Message == "Erreur : L'exercice concerné n'est plus ouvert au 12/04/1972" && await Etat() == avant,
                $"comptabilisation, transfert : exercice L7E1972 clos -> refus de RIG v2 et rien d'ecrit (« {clos.Message} » ; {avant} -> {await Etat()})");

            // 2. Son jumeau ouvert, mais le compte INPI vide avec 2,50 d'INPI : refus de RIG v2 (:74), rien d'ecrit.
            await Sql("UPDATE v2.COMPTA_EXERCICE SET CEXER_ETAT_COMPTABLE = 'Ouvert' WHERE CEXER_CODE_EXERCICE = 'L7E1972';");
            var sansInpi = await EcranComptabilisation.ValiderFacturesAsync(Client, Greffe, [Journee]);
            Exiger(!sansInpi.Fait && sansInpi.Message == "Erreur : paramétrages manquants (compte INPI) pour le transfert en comptabilité." && await Etat() == avant,
                $"comptabilisation, transfert : compte INPI vide -> refus de RIG v2 et rien d'ecrit (« {sansInpi.Message} » ; {await Etat()})");

            // 3. Le jumeau : exercice ouvert, compte INPI pose -> la piece n°42 et les factures figees.
            await Sql("UPDATE soc.ParametreGreffe SET Valeur = CAST('70650000' AS sql_variant) WHERE Colonne = 'GRPAR_COMPTA_DEB_INPI';");
            var r = await EcranComptabilisation.ValiderFacturesAsync(Client, Greffe, [Journee]);
            var lignes = await Valeur("""
                SELECT STRING_AGG(CONCAT(CLECR_NUMERO_COMPTE, ':', CAST(CLECR_DEBIT AS decimal(12, 2)), '/', CAST(CLECR_CREDIT AS decimal(12, 2)), ':', CLECR_REFERENCE), ' ; ')
                       WITHIN GROUP (ORDER BY CLECR_ID_LIGNE_ECRITURE)
                FROM v2.COMPTA_LIGNE_ECRITURE WHERE CLECR_NUMERO_PIECE = 42 AND CLECR_CODE_JOURNAL = 'L7TVA' AND CLECR_CODE_EXERCICE = 'L7E1972'
                """);
            var attendu = "41100000:181.71/0.00:TTC facturé ; 70600003:0.00/140.00:Emoluments facturé ; 70640000:0.00/10.00:BODACC facturé ; " +
                          "70650000:0.00/2.50:INPI facturé ; 70660000:0.00/1.25:Débours facturé ; 44580000:0.00/27.96:TVA facturée";
            var entete = await Valeur("""
                SELECT CONCAT(COUNT(*), '|', COUNT(DISTINCT CLECR_LIBELLE), '|', MIN(CLECR_LIBELLE), '|', MIN(CONVERT(char(10), CLECR_DATE_COMPTABLE, 23)), '|',
                              MIN(CAST(CLECR_MODIFIABLE AS int)) + MAX(CAST(CLECR_MODIFIABLE AS int)), '|', MIN(CLECR_ID_UTILISATEUR), '|',
                              CAST(SUM(CLECR_DEBIT) - SUM(CLECR_CREDIT) AS decimal(12, 2)))
                FROM v2.COMPTA_LIGNE_ECRITURE WHERE CLECR_NUMERO_PIECE = 42 AND CLECR_CODE_JOURNAL = 'L7TVA'
                """);
            var compteur = await Valeur("SELECT CCPTU_DERNIER_CHRONO_AFFECTE FROM v2.COMPTA_COMPTEUR WHERE CCPTU_CODE_COMPTEUR = 'L7GEN' AND CCPTU_CODE_EXERCICE = 'L7E1972'");
            var figees = await Valeur("SELECT COUNT(*) FROM v2.FACTURE WHERE FACTU_NUMERO_FACTURE LIKE 'L7C-F%' AND FACTU_DATE_COMPTABILISATION IS NOT NULL");
            var trace = await Valeur("SELECT TOP (1) Apres FROM soc.Journal ORDER BY Id DESC");
            Exiger(r.Fait && lignes == attendu && entete == "6|1|Transfert auto.factures du 12/04/1972|1972-04-12|0|2700001|0.00" && compteur == "42"
                   && figees == "2" && trace.Contains("PieceComptable\":42", StringComparison.OrdinalIgnoreCase),
                $"comptabilisation, transfert : exercice ouvert et comptes poses -> piece 42 du journal L7TVA, equilibree, les 19,6 % au compte 20 % comme " +
                $"RIG v2, factures figees (« {r.Message} » ; {lignes} ; {entete} ; compteur {compteur} ; {figees} figee(s) ; journal {trace})");

            // 4. La meme journee une seconde fois : plus rien a comptabiliser, aucune seconde piece.
            var encore = await EcranComptabilisation.ValiderFacturesAsync(Client, Greffe, [Journee]);
            Exiger(!encore.Fait && await Valeur("SELECT COUNT(*) FROM v2.COMPTA_LIGNE_ECRITURE") == "6",
                $"comptabilisation, transfert : la journee deja faite -> refus, aucune seconde piece (« {encore.Message} »)");
        }
        finally
        {
            await ExecuterSql("""
                UPDATE v2.FACTURE SET FACTU_DATE_COMPTABILISATION = NULL WHERE FACTU_NUMERO_FACTURE IN (SELECT value FROM STRING_SPLIT(@liste, '|'));
                DELETE FROM soc.ParametreGreffe WHERE Colonne LIKE 'GRPAR_COMPTA%' OR Colonne = 'GRPAR_COMPTE_COLLECTIF_CLT';
                """, [("@liste", aRendre)]);
        }
    }
}
