using System.Data;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Recopie;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Socle.EcransMain;

/// <summary>
/// « Paramètres » (PROC_PARAMETRES) : DÉCLARER un scanner au greffe, pour que RIG le connaisse (demande du 10/12/2026 : « pareil pour
/// les scanners » -- l'étape « Déclaré » d'un scanner trouvé sur le réseau, comme celle d'une imprimante).
///
/// SOURCE (ancien RIG) : la numérisation déclare elle-même tout scanner que le poste trouve (PROC_NUM\ETP_SCANNER_\OPE_SCANNER.cs:
/// _chargerScanners puis CreateNouveauxScanners, l. 186-196) : un scanner du poste dont le nom n'est dans aucune ligne de SCANNER
/// (« SCANR_NOM.Trim() == nom ») y est inséré par Composants_\Scanner.cs:26-36, CreateScanner -- SCANR_LIBELLE = SCANR_NOM = le nom
/// (Trim), SCANR_ENABLED = false, « désactivé par défaut car insertion automatique en attendant un processus de configuration ». Le
/// nom est celui de la source TWAIN (« DR-S150 JU410922:172.20.6.218 », SCANR_ID_SCANR 54 de RIG_DEV, lu le 10/12/2026). L'écran ne
/// fait que la même insertion, sans ouvrir la numérisation ; l'activation reste un geste à part (EcritureActivationScanner).
///
/// OÙ : comme EcritureActivationScanner -- la table vit dans la base RIG v2 du greffe ET dans sa copie de la base V3 (v2.SCANNER),
/// qu'aucune règle de recopie ne relie : écriture DIRECTE dans les deux, dans UNE transaction de la connexion V3. Les deux ou rien.
/// Les trois colonnes sont écrites, SCANR_ENABLED compris : la copie V3 n'a pas le DEFAULT 0 de RIG v2 (sys.columns de la copie de
/// RIG_DEV, 10/12/2026). SCANR_ID_SCANR est une identité dans les deux : chaque base numérote sa ligne (la fiche RIG v2 de l'agent
/// prend le numéro de la base V2, EcritureScannerDefaut).
/// </summary>
public static class EcritureDeclarationScanner
{
    /// <summary>Pourquoi un agent qui n'est pas d'Amitel ne peut pas déclarer un scanner (403, ModuleParametres).</summary>
    public const string MotifReserveAmitel = "Seul un agent d'Amitel déclare un scanner au greffe depuis cet écran.";

    public const string MotifNomVide = "Aucun nom de scanner : rien n'est déclaré.";

    /// <summary>La longueur de SCANR_NOM (varchar(200) sur RIG_DEV) ; SCANR_LIBELLE en prend les 100 premiers caractères.</summary>
    public const int LongueurMax = 200, LongueurLibelle = 100;

    public const string MotifNomLong = "Nom de scanner trop long pour RIG (200 caractères au plus) : rien n'est déclaré.";

    public const string MotifSansTable = "La base de ce greffe n'a pas la liste des scanners : rien n'est déclaré.";

    public static string MotifBaseAbsente(string baseV2)
        => $"La base RIG v2 du greffe ({baseV2}) ou sa liste des scanners est introuvable : rien n'est déclaré.";

    /// <summary>Déclare <paramref name="nom"/>, désactivé, dans v2.SCANNER de <paramref name="baseGreffe"/> et dans SCANNER de <paramref name="baseV2"/>.</summary>
    public static async Task<ScannerDeclare> DeclarerAsync(SqlConnection baseGreffe, string baseV2, string nom, CancellationToken ct)
    {
        nom = (nom ?? "").Trim();
        if (nom.Length == 0) return new(false, MotifNomVide);
        if (nom.Length > LongueurMax) return new(false, MotifNomLong);
        if (await LectureV2.ValeurAsync(baseGreffe, "SELECT OBJECT_ID(N'v2.SCANNER')", ct) is null) return new(false, MotifSansTable);
        var b = Sql.Q(baseV2);
        await using (var existe = new SqlCommand($"SELECT CASE WHEN DB_ID(@base) IS NULL OR OBJECT_ID(N'{b}.dbo.SCANNER') IS NULL THEN 0 ELSE 1 END", baseGreffe))
        {
            existe.Parameters.Add(new SqlParameter("@base", SqlDbType.NVarChar, 128) { Value = baseV2 });
            if (Convert.ToInt32(await existe.ExecuteScalarAsync(ct), System.Globalization.CultureInfo.InvariantCulture) != 1)
                return new(false, MotifBaseAbsente(baseV2));
        }

        // Déjà là sous ce nom (sans les espaces, comme CreateNouveauxScanners) : rien n'est ajouté, la déclaration est faite.
        await using var transaction = (SqlTransaction)await baseGreffe.BeginTransactionAsync(ct);
        await using var declarer = new SqlCommand($"""
            IF NOT EXISTS (SELECT 1 FROM v2.SCANNER WITH (UPDLOCK, HOLDLOCK) WHERE LTRIM(RTRIM(SCANR_NOM)) = @nom)
                INSERT INTO v2.SCANNER (SCANR_LIBELLE, SCANR_NOM, SCANR_ENABLED) VALUES (@libelle, @nom, 0);
            IF NOT EXISTS (SELECT 1 FROM {b}.dbo.SCANNER WITH (UPDLOCK, HOLDLOCK) WHERE LTRIM(RTRIM(SCANR_NOM)) = @nom)
                INSERT INTO {b}.dbo.SCANNER (SCANR_LIBELLE, SCANR_NOM, SCANR_ENABLED) VALUES (@libelle, @nom, 0);
            """, baseGreffe, transaction);
        declarer.Parameters.Add(new SqlParameter("@nom", SqlDbType.VarChar, LongueurMax) { Value = nom });
        declarer.Parameters.Add(new SqlParameter("@libelle", SqlDbType.VarChar, LongueurLibelle) { Value = nom.Length > LongueurLibelle ? nom[..LongueurLibelle] : nom });
        await declarer.ExecuteNonQueryAsync(ct);
        await transaction.CommitAsync(ct);
        return new(true, null);
    }
}
