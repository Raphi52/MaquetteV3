using System.Data;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Socle.EcransMain;

/// <summary>
/// « Paramètres » (PROC_PARAMETRES) : DÉCLARER une imprimante au greffe, pour que RIG la connaisse et la propose dans le panneau des
/// éditions (demande du 10/12/2026 : l'étape « Déclaré » d'une imprimante trouvée sur le réseau, « oui fais ça » pour son bouton).
///
/// SOURCE (ancien RIG) : la console « Gestion des imprimantes » (RIG\Source\CPP\MMC\RIG_MMC_GestionImprimate), page des imprimantes
/// d'édition : GestionImprimante.cpp:207-233, CreationReqInsert, « insert into imprimante_edition (imped_nom_logique,
/// imped_nom_physique) », le nom physique étant une imprimante du serveur d'édition (sa file Windows, RemplirCombo). Sur RIG_DEV
/// (SQL-DEV\DEV, lu le 10/12/2026) la plieuse voisine y est ainsi : « Amitel Plieuse12 » / « Amitel Plieuse12 », IMPED_ONLY_AMITEL
/// à 0 (sa valeur par défaut) -- donc proposée à tous les agents (LecteurEditionsAttente.ImprimantesAsync). La console est un outil
/// d'exploitation d'Amitel : la route est réservée aux agents d'Amitel, comme l'activation d'un scanner (ModuleParametres).
///
/// OÙ : comme EcritureActivationScanner -- dans la base V3 du greffe SEULE (edi.Imprimante, que l'écran lit) ; RIG v2 n'en reçoit
/// rien (import à sens unique, lot 35 du plan-ed72ac5b). Une imprimante déjà là (même nom, la casse ignorée comme RIG v2) n'est
/// pas ajoutée une seconde fois : la déclarer à nouveau ne change rien et répond « déclarée ». IMPED_ONLY_AMITEL est écrit à 0 : la
/// console s'en remet au défaut de RIG v2 (0), que la COPIE V3 de la table n'a pas -- sans lui, l'insertion y échoue sur la colonne
/// NOT NULL (mesuré au premier clic réel, serveur de dev du 10/12/2026).
/// </summary>
public static class EcritureDeclarationImprimante
{
    /// <summary>Pourquoi un agent qui n'est pas d'Amitel ne peut pas déclarer une imprimante (403, ModuleParametres).</summary>
    public const string MotifReserveAmitel = "Seul un agent d'Amitel déclare une imprimante au greffe, comme dans « Gestion des imprimantes » de RIG v2.";

    public const string MotifNomVide = "Aucun nom de file Windows : rien n'est déclaré.";

    /// <summary>La longueur de IMPED_NOM_LOGIQUE et IMPED_NOM_PHYSIQUE (varchar(255) sur RIG_DEV).</summary>
    public const int LongueurMax = 255;

    public const string MotifNomLong = "Nom de file trop long pour RIG (255 caractères au plus) : rien n'est déclaré.";

    /// <summary>Déclare <paramref name="nom"/> dans edi.Imprimante de <paramref name="baseGreffe"/>, la base V3 du greffe.</summary>
    public static async Task<ImprimanteDeclaree> DeclarerAsync(SqlConnection baseGreffe, string nom, CancellationToken ct)
    {
        nom = (nom ?? "").Trim();
        if (nom.Length == 0) return new(false, MotifNomVide);
        if (nom.Length > LongueurMax) return new(false, MotifNomLong);

        // La transaction tient le verrou de la lecture jusqu'à l'insertion : deux déclarations simultanées n'en font qu'une ligne.
        await using var transaction = (SqlTransaction)await baseGreffe.BeginTransactionAsync(ct);
        await using var declarer = new SqlCommand("""
            IF NOT EXISTS (SELECT 1 FROM edi.Imprimante WITH (UPDLOCK, HOLDLOCK) WHERE Genre = N'Edition' AND UPPER(Nom) = UPPER(@nom))
                INSERT INTO edi.Imprimante (Genre, Nom, NomPhysique) VALUES (N'Edition', @nom, @nom);
            """, baseGreffe, transaction);
        declarer.Parameters.Add(new SqlParameter("@nom", SqlDbType.NVarChar, LongueurMax) { Value = nom });
        await declarer.ExecuteNonQueryAsync(ct);
        await transaction.CommitAsync(ct);
        return new(true, null);
    }
}
