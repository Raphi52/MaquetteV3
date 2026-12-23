using RigV3.Outils.Copie;

namespace RigV3.Repetition;

/// <summary>
/// LES DEMANDES DU GUICHET AVEC LEUR AFFAIRE ENTIERE (lot 7 du plan-9ec7f16d, 23/12/2026), pour les rejouer (avoir, lettre recommandee, paraphes) : les
/// demandes de l'affaire, leurs factures (celle que l'avoir annule), leurs articles, leurs reglements, le client et ses adresses, les editions et leurs
/// destinataires, les paraphes. LETTRE_RECOMMANDEE n'a pas de cle primaire (la copie la refuse) : le rejeu la lit dans la base V2. Ce que <see cref="DemandesEntieres"/> ne prend pas : il part du dossier RCS.
/// </summary>
public static partial class PreparationDonneesDev
{
    internal static CasCopie[] AffairesEntieres(IReadOnlyCollection<int> demandes)
    {
        var ids = string.Join(", ", demandes.Order());
        var affaires = $"SELECT DMND_ID_AFFRE FROM dbo.DEMANDE WHERE DMND_ID_DMND IN ({ids}) AND DMND_ID_AFFRE IS NOT NULL";
        var numeros = $"SELECT DMND_NUM_DEMANDE FROM dbo.DEMANDE WHERE DMND_ID_AFFRE IN ({affaires})";
        var clients = $"SELECT FACTU_ID_CLIEN FROM dbo.FACTURE WHERE FACTU_NUM_DEMANDE IN ({numeros}) UNION SELECT X_EXPRM_ID_CLIEN FROM dbo.EXPRIMER WHERE X_EXPRM_ID_DMND IN ({ids}) AND X_EXPRM_ID_CLIEN IS NOT NULL";
        (string Table, string Filtre)[] tables =
        [
            ("AFFAIRE", $"AFFRE_ID_AFFRE IN ({affaires})"),
            ("DEMANDE", $"DMND_ID_AFFRE IN ({affaires})"),
            ("FACTURE", $"FACTU_NUM_DEMANDE IN ({numeros})"),
            ("ARTICLE_UTILISE", $"ARTUT_ID_AFFRE IN ({affaires})"),
            ("VENTILATION", $"VENTI_ID_AFFRE IN ({affaires})"),
            ("CLIENT", $"CLIEN_ID_CLIEN IN ({clients})"),
            ("CLIENT_ADRESSE", $"CLIAD_ID_CLIEN IN ({clients})"),
            ("EXPRIMER", $"X_EXPRM_ID_DMND IN ({ids})"),
            ("LIGNE_EDITION", $"LGEDT_ID_DMND IN ({ids}) OR LGEDT_CODE_MODELE_DOC LIKE 'FACT%' AND LGEDT_ID_DMND IN (SELECT DMND_ID_DMND FROM dbo.DEMANDE WHERE DMND_ID_AFFRE IN ({affaires}))"),
            ("DEMANDE_EDITION", $"DMNED_ID_DMND IN ({ids})"),
            ("DOSSIER_DEMANDE", $"DSSDM_ID_DMND IN ({ids})"),
            ("PARAPHE", $"PRPH_ID_DMND IN ({ids})"),
            ("LISTE_PARAPHES", $"LSTPR_ID_DMND IN ({ids})"),
        ];
        return [.. tables.Select(t => new CasCopie($"affaires a rejouer : {t.Table}", t.Table, t.Filtre, 100_000))];
    }
}
