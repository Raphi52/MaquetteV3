using RigV3.Serveur.Import;

namespace RigV3.Bancs;

/// <summary>
/// UNE COMMANDE WEB, DANS UN JEU (lot 24 du plan-ed72ac5b, 01/01/2027 ; EDI-025) : jeu.CommandeWebV2, aux colonnes de COMMANDE_WEB, a lire comme a ecrire. Sans numero, elle prend le suivant ; ce qu'elle ne
/// dit pas et que la table exige vaut le 1er janvier 2026, un exemplaire, le greffe 3801. L'agent y est son numero V2 ; une correction ne le change pas.
/// </summary>
internal static partial class LiensDuJeu
{
    // Dans l'ordre de RIG v2, pour qui copie une ligne entiere.
    private static readonly string[] ColonnesCommandeWeb =
    [
        "ID_CMDWB", "ID_DMND", "ID_FLUENT", "CODE_GREFFE", "ORIGINE", "REFERENCE_COMMANDE", "NUMERO_SUIVI", "DATE_COMMANDE", "TYPE_MEDIA", "FAMILLE", "TYPE_PRODUIT", "NB_EXEMPLAIRES", "COMMENTAIRE", "SITE_LOCAL",
        "SIREN", "DENOMINATION", "FLUX", "ETAT", "MOTIF", "DATE_TRAITEMENT", "ID_UTLST", "DATE_CREATION", "DATE_MODIFICATION", "NOM_REQUERANT", "ID_ADRBS", "DATE_REPONSE_EDI", "ID_ADRBS_CORRIGEE",
    ];

    private static IEnumerable<string> CommandesWebSousNomsV2()
    {
        var noms = CommandesDuWeb.Commande.NomsV3;
        string[] ecrites = [.. ColonnesCommandeWeb.Select(c => "CMDWB_" + c).Where(c => noms.ContainsKey(c) && c != "CMDWB_ID_CMDWB")];
        string Lue(string c) => c switch
        {
            "ID_CMDWB" => "f.Id + 0", "SITE_LOCAL" => "CAST(CASE WHEN f.Origine = N'SL' THEN 1 ELSE 0 END AS bit)", "ID_UTLST" => "(SELECT k.IdV2 FROM soc.Compte AS k WHERE k.Id = f.IdCompte)",
            _ => $"f.{noms["CMDWB_" + c]}",
        };
        string Posee(string c) => c switch
        {
            "CMDWB_CODE_GREFFE" => $"ISNULL(l.{c}, N'3801')", "CMDWB_NUMERO_SUIVI" => $"ISNULL(l.{c}, CONCAT(N'', l.CMDWB_ID_CMDWB))", "CMDWB_REFERENCE_COMMANDE" or "CMDWB_TYPE_PRODUIT" => $"ISNULL(l.{c}, N'')", "CMDWB_NB_EXEMPLAIRES" => $"ISNULL(l.{c}, 1)",
            "CMDWB_DATE_COMMANDE" or "CMDWB_DATE_CREATION" or "CMDWB_DATE_MODIFICATION" => $"ISNULL(l.{c}, '20260101')", "CMDWB_ID_UTLST" => $"(SELECT MIN(k.Id) FROM soc.Compte AS k WHERE k.IdV2 = l.{c})",
            _ => $"l.{c}",
        };
        return
        [
            $"IF OBJECT_ID(N'edi.CommandeWeb') IS NOT NULL AND OBJECT_ID(N'jeu.CommandeWebV2') IS NULL EXEC (N'{Echappe($"CREATE VIEW jeu.CommandeWebV2 AS SELECT {string.Join(", ", ColonnesCommandeWeb.Select(c => $"{Lue(c)} AS CMDWB_{c}"))} FROM (SELECT 1 AS u) AS u LEFT JOIN edi.CommandeWeb AS f ON 1 = 1 WHERE f.Id IS NOT NULL")}');",
            Declencheur("PoserCommandeWebV2", "CommandeWebV2", "INSERT", $"""
                SELECT * INTO #c FROM inserted;
                DECLARE @n int = ISNULL(CAST(IDENT_CURRENT(N'edi.CommandeWeb') AS int), 0) - CASE WHEN EXISTS (SELECT 1 FROM edi.CommandeWeb) THEN 0 ELSE 1 END;
                UPDATE #c SET @n = CMDWB_ID_CMDWB = @n + 1 WHERE CMDWB_ID_CMDWB IS NULL;
                SET IDENTITY_INSERT edi.CommandeWeb ON;
                INSERT INTO edi.CommandeWeb (Id, {string.Join(", ", ecrites.Select(c => noms[c]))}) SELECT l.CMDWB_ID_CMDWB, {string.Join(", ", ecrites.Select(Posee))} FROM #c AS l;
                SET IDENTITY_INSERT edi.CommandeWeb OFF;
                """),
            Declencheur("CorrigerCommandeWebV2", "CommandeWebV2", "UPDATE", $"UPDATE t SET {string.Join(", ", ecrites.Where(c => c != "CMDWB_ID_UTLST").Select(c => $"{noms[c]} = l.{c}"))} FROM edi.CommandeWeb AS t JOIN inserted AS l ON l.CMDWB_ID_CMDWB = t.Id;"),
            Declencheur("RetirerCommandeWebV2", "CommandeWebV2", "DELETE", "DELETE FROM edi.CommandeWeb WHERE Id IN (SELECT CMDWB_ID_CMDWB FROM deleted);"),
        ];
    }
}
