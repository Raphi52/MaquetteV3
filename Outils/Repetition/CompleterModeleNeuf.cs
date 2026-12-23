using System.Data;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Import;

namespace RigV3.Repetition;

/// <summary>
/// LE REGISTRE DU MODELE NEUF SUIT LE COMPLEMENT DE LA COPIE (lot 6 du plan-9ec7f16d, 23/12/2026). CompleterCopie.cs ajoute aux tables v2.* du jeu les cas de
/// reference ecrits depuis sa preparation ; l'import a sens unique, lui, ne passe qu'une fois par table (MoteurImport : « rien de nouveau »). Le dossier, l'entreprise ou
/// le depot d'un cas ajoute apres coup manquaient donc a rcs.*, et la V3 n'extrayait rien de lui : mesure sur le jeu commun, 7 des 12 editions « lot 1 » de
/// tests\EditionsCheck, vertes sur un jeu refait.
/// Ici, chaque ligne de la copie que sa table neuve n'a pas y est ajoutee par la regle d'import elle-meme (meme source, memes conversions, memes liens traduits par
/// IdV2). Rien n'est modifie ni retire ; une ligne dont l'identifiant est pris par une ligne nee dans la V3, ou dont un lien obligatoire manque, reste dehors, et c'est
/// dit. Le domaine rcs seul : une audience supprimee dans la V3 (pcol) reviendrait.
/// Jeu de developpement seulement (la copie et la base V3 sur le meme serveur) ; le transfert d'un greffe n'y passe jamais.
/// </summary>
internal static class CompleterModeleNeuf
{
    private const string Domaine = "rcs";

    public static async Task CompleterAsync(string copie, string baseV3, Action<string> noter, CancellationToken ct)
    {
        var importees = await JournalImport.TablesImporteesAsync(baseV3, ct);
        var regles = DomainesImport.Lire(DomainesImport.Decouvrir()).Regles.Where(r => r.Domaine == Domaine && importees.Contains(r.Table.Nom)).ToList();
        if (regles.Count == 0) return;
        var catalogue = await CatalogueImport.LireAsync(baseV3, regles.Select(r => r.Table.Cible), ct);
        foreach (var (nom, t) in await CatalogueImport.LireAsync(baseV3, [.. catalogue.Values.SelectMany(t => t.Cles).Select(k => k.Visee).Where(v => !catalogue.ContainsKey(v))], ct))
            catalogue[nom] = t;
        var v3 = SqlNom.Q(new SqlConnectionStringBuilder(baseV3).InitialCatalog);

        await using var cn = new SqlConnection(copie);
        await cn.OpenAsync(ct);
        await using var tx = (SqlTransaction)await cn.BeginTransactionAsync(ct);
        var ajoutees = new Dictionary<string, int>();
        var refusees = new Dictionary<string, string>();
        // Une ligne attend celle qu'elle vise (lien obligatoire, ou cle que la regle ne declare pas en lien) : on repasse tant qu'un passage ajoute quelque chose.
        for (var passage = 1; passage <= regles.Count; passage++)
        {
            var total = 0;
            foreach (var r in regles)
            {
                var colonnes = await ColonnesAsync(cn, tx, r.Table.Source, ct);
                tx.Save("table");
                try
                {
                    var n = await ExecuterAsync(cn, tx, Ajout(r.Table, catalogue, colonnes, v3), ct);
                    total += n;
                    refusees.Remove(r.Table.Nom);
                    if (n > 0) ajoutees[r.Table.Nom] = ajoutees.GetValueOrDefault(r.Table.Nom) + n;
                }
                catch (SqlException e)
                {
                    tx.Rollback("table");
                    refusees[r.Table.Nom] = e.Message;
                }
            }
            if (total == 0) break;
        }
        // Un lien facultatif dont la ligne visee est arrivee apres (une action et son depot se visent l'un l'autre).
        foreach (var r in regles.Where(r => ajoutees.ContainsKey(r.Table.Nom)))
            foreach (var l in r.Table.Liens.Where(l => catalogue[r.Table.Cible].Colonne(l.Colonne)!.Nulle))
                await ExecuterAsync(cn, tx, LienTardif(r.Table, l, catalogue, v3), ct);
        await tx.CommitAsync(ct);
        if (ajoutees.Count > 0) noter($"registre du modele neuf complete : {string.Join(", ", ajoutees.Select(a => $"{a.Key} +{a.Value}"))}");
        foreach (var (table, motif) in refusees) noter($"ATTENTION : {table} non complete ({motif})");
    }

    /// <summary>Les lignes de la source sans ligne neuve ; un lien facultatif sans cible reste vide, une ligne sans son lien obligatoire attend.</summary>
    private static string Ajout(TableImport table, Dictionary<string, TableV3> catalogue, List<string> colonnes, string v3)
    {
        var t = catalogue[table.Cible];
        var (cible, reprise) = ($"{v3}.{t.NomSql}", SqlNom.Q(t.Reprise!.Nom));
        var (valeurs, jointures, conditions) = (new List<string>(), new List<string>(), new List<string>());
        foreach (var c in colonnes)
        {
            if (table.Liens.FirstOrDefault(l => string.Equals(l.Colonne, c, StringComparison.OrdinalIgnoreCase)) is not { } lien) { valeurs.Add($"s.{SqlNom.Q(c)}"); continue; }
            var i = jointures.Count;
            jointures.Add(Visee(lien, t, catalogue, v3, $"s.{SqlNom.Q(c)}", i));
            valeurs.Add($"k{i}.Cle");
            if (!t.Colonne(c)!.Nulle) conditions.Add($"k{i}.Cle IS NOT NULL");
        }
        var noms = colonnes.Select(c => SqlNom.Q(t.Colonne(c)!.Nom)).ToList();
        var memeSource = "";
        if (table.TableV2 is { } source)
        {
            noms.Add("[TableV2]");
            valeurs.Add(Texte(source));
            memeSource = $" AND e.[TableV2] = {Texte(source)}";
        }
        conditions.Add($"NOT EXISTS (SELECT 1 FROM {cible} AS e WHERE e.{reprise} = {Comme(t.Reprise!, $"s.{reprise}")}{memeSource})");
        var garde = t.Identite is { } id && colonnes.Any(c => string.Equals(c, id.Nom, StringComparison.OrdinalIgnoreCase)) ? SqlNom.Q(id.Nom) : null;
        if (garde is not null) conditions.Add($"NOT EXISTS (SELECT 1 FROM {cible} AS e WHERE e.{garde} = s.{garde})");
        // Une ligne V2 reunie a une autre a deja sa ligne neuve (imp.Correspondance).
        conditions.Add($"NOT EXISTS (SELECT 1 FROM {v3}.imp.Correspondance AS c WHERE c.TableV3 = {Texte(t.Nom)} AND c.TableV2 = {Texte(table.Etiquette)} AND c.IdV2 = CONVERT(nvarchar(400), s.{reprise}))");
        var ajout = $"INSERT INTO {cible} ({string.Join(", ", noms)}) SELECT {string.Join(", ", valeurs)} FROM ({table.Source}) AS s {string.Join(" ", jointures)} WHERE {string.Join(" AND ", conditions)};";
        return garde is null ? ajout : $"SET IDENTITY_INSERT {cible} ON; {ajout} SET IDENTITY_INSERT {cible} OFF;";
    }

    private static string LienTardif(TableImport table, LienImport lien, Dictionary<string, TableV3> catalogue, string v3)
    {
        var t = catalogue[table.Cible];
        var (colonne, reprise) = (SqlNom.Q(t.Colonne(lien.Colonne)!.Nom), SqlNom.Q(t.Reprise!.Nom));
        return $"UPDATE e SET e.{colonne} = k0.Cle FROM {v3}.{t.NomSql} AS e JOIN ({table.Source}) AS s ON {Comme(t.Reprise!, $"s.{reprise}")} = e.{reprise} {Visee(lien, t, catalogue, v3, $"s.{colonne}", 0)} "
               + $"WHERE e.{colonne} IS NULL AND k0.Cle IS NOT NULL{(table.TableV2 is { } source ? $" AND e.[TableV2] = {Texte(source)}" : "")};";
    }

    /// <summary>La cle neuve de la ligne visee, trouvee par son identifiant V2.</summary>
    private static string Visee(LienImport lien, TableV3 t, Dictionary<string, TableV3> catalogue, string v3, string valeur, int i)
    {
        var cle = t.Cles.First(k => string.Equals(k.Colonne, lien.Colonne, StringComparison.OrdinalIgnoreCase));
        var visee = catalogue[cle.Visee];
        return $"OUTER APPLY (SELECT TOP (1) x.{SqlNom.Q(cle.ColonneVisee)} AS Cle FROM {v3}.{visee.NomSql} AS x WHERE x.{SqlNom.Q(visee.Reprise!.Nom)} = {Comme(visee.Reprise!, valeur)}"
               + $"{(lien.TableV2Visee is { } source ? $" AND x.[TableV2] = {Texte(source)}" : "")}) AS k{i}";
    }

    /// <summary>La valeur V2 dans le type de la cle neuve : comparee telle quelle, un IdV2 texte (« 12|3 ») serait converti en nombre.</summary>
    private static string Comme(ColonneV3 cle, string valeur) => cle.Type.Contains("char", StringComparison.Ordinal) ? $"CONVERT(nvarchar(400), {valeur})" : valeur;

    private static string Texte(string valeur) => $"N'{valeur.Replace("'", "''", StringComparison.Ordinal)}'";

    private static async Task<List<string>> ColonnesAsync(SqlConnection cn, SqlTransaction tx, string source, CancellationToken ct)
    {
        await using var cmd = new SqlCommand(source, cn, tx) { CommandTimeout = 0 };
        await using var l = await cmd.ExecuteReaderAsync(CommandBehavior.SchemaOnly, ct);
        return [.. Enumerable.Range(0, l.FieldCount).Select(l.GetName)];
    }

    /// <summary>Les lignes ecrites : celles de l'ajout, les SET n'en rendent pas.</summary>
    private static async Task<int> ExecuterAsync(SqlConnection cn, SqlTransaction tx, string sql, CancellationToken ct)
    {
        await using var cmd = new SqlCommand(sql, cn, tx) { CommandTimeout = 0 };
        return Math.Max(0, await cmd.ExecuteNonQueryAsync(ct));
    }
}
