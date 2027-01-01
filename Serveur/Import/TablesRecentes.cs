using Microsoft.Data.SqlClient;

namespace RigV3.Serveur.Import;

/// <summary>
/// UNE BASE RIG v2 PLUS ANCIENNE QUE LES REGLES (lot 7 du plan-ed72ac5b, 31/12/2026). RIG v2 evolue encore : FACTURE_AVOIR et FACTURE.FACTU_TYPE_PIECE sont entres dans RIG_DEV le 21/12/2026,
/// une sauvegarde de la veille ne les a pas. Les regles qui le DISENT (<see cref="TableImport.EstRecente"/>, <see cref="TableImport.ColonnesRecentes"/>) s'y adaptent, et le journal le nomme.
/// Toute autre table ou colonne absente reste un refus (<see cref="MoteurImport"/>) : c'est une carte fausse, ou une autre base.
/// </summary>
internal static class TablesRecentes
{
    /// <summary>Les regles telles que cette base V2 peut les remplir, et ce qui lui manque.</summary>
    public static async Task<(List<RegleImport> Regles, List<string> Absences)> AdapterAsync(string connexionV2, IReadOnlyList<RegleImport> regles, CancellationToken ct)
    {
        List<string> absences = [];
        List<RegleImport> adaptees = [];
        var recentes = regles.Where(r => r.Table.Origine is not null && (r.Table.EstRecente || r.Table.ColonnesRecentes.Count > 0)).Select(r => r.Table.Origine!.Table).ToList();
        if (recentes.Count == 0) return ([.. regles], absences);
        await using var v2 = new SqlConnection(connexionV2);
        await v2.OpenAsync(ct);
        var catalogue = await CatalogueV2.LireAsync(v2, recentes, ct);
        foreach (var r in regles)
        {
            if (r.Table.Origine is not { } o || !recentes.Contains(o.Table)) { adaptees.Add(r); continue; }
            if (!catalogue.TryGetValue(o.Table, out var colonnes))
            {
                if (r.Table.EstRecente) absences.Add($"{o.Table} n'y est pas encore : {r.Table.Cible} reste vide");
                else adaptees.Add(r);
                continue;
            }
            var manquantes = r.Table.ColonnesRecentes.Where(c => !colonnes.ContainsKey(c)).ToList();
            if (manquantes.Count > 0) absences.Add($"{o.Table}.{string.Join(", ", manquantes)} n'y est pas encore : {r.Table.Cible} prend sa valeur par defaut");
            adaptees.Add(manquantes.Count > 0 ? r with { Table = r.Table.SansColonnes!(manquantes) } : r);
        }
        return (adaptees, absences);
    }
}
