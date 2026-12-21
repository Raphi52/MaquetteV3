using Microsoft.Data.SqlClient;

namespace RigV3.Serveur.Recopie;

/// <summary>
/// LA CLE DECLAREE D'UNE TABLE SANS CLE PRIMAIRE DANS LA V2 (lot 4 du plan-e7d4ca9f, 21/12/2026). La copie telle quelle definitive
/// exige une cle (CopieTelleQuelle.Empechement : lecture par lots, point de reprise, rec.Correspondance, controle des deux bases).
/// 25 tables lues par la V3, dont LETTRAGE, LETTRE_RECOMMANDEE et VIDIGED_HISTO, n'en ont pas dans RIG_DEV : leur regle dit alors
/// QUELLES colonnes identifient une ligne (<see cref="RegleTable.CleDeclaree"/>), choisies sur RIG_DEV (colonne identite ou index
/// unique de la V2, sinon la colonne metier unique : SIREN, code), et :
///  - le catalogue de la base lue la prend pour cle primaire (<see cref="Appliquer"/>), pour le transfert comme pour le controle des
///    deux bases ; une V2 qui a maintenant une cle primaire AUTRE que celle declaree est refusee (la regle est a revoir) ;
///  - la table v2.NOM de la V3 la recoit en cle primaire, ses colonnes NOT NULL (CopieTelleQuelle.Ddl) ;
///  - AVANT toute ecriture, le transfert verifie dans l'instantane qu'aucune ligne n'a une cle vide ni en double
///    (<see cref="ControlerAsync"/>) : sinon REFUS, nommant la table et les comptes -- jamais une ligne choisie ou ecartee en silence.
/// </summary>
public static class ClesDeclarees
{
    /// <summary>Pose la cle declaree des regles sur les tables du catalogue qui n'ont pas de cle primaire. Rend les problemes (refus).</summary>
    public static List<string> Appliquer(CatalogueV2 catalogue, IEnumerable<RegleTable> regles)
    {
        var problemes = new List<string>();
        foreach (var r in regles.Where(r => r.CleDeclaree is { Count: > 0 }))
        {
            if (!catalogue.Tables.TryGetValue(r.Table, out var t)) continue;
            var cle = r.CleDeclaree!;
            var absentes = cle.Where(c => !t.Colonnes.Any(x => string.Equals(x.Nom, c, StringComparison.OrdinalIgnoreCase))).ToList();
            if (absentes.Count > 0)
            {
                problemes.Add($"{t.Nom} : colonne(s) de sa cle declaree absente(s) de la base : {string.Join(", ", absentes)}");
                continue;
            }
            if (t.ClePrimaire.Count > 0)
            {
                if (!t.ClePrimaire.SequenceEqual(cle, StringComparer.OrdinalIgnoreCase))
                    problemes.Add($"{t.Nom} : la base a une cle primaire ({string.Join(", ", t.ClePrimaire)}) autre que sa cle declaree ({string.Join(", ", cle)}) : regle a revoir");
                continue;
            }
            t.ClePrimaire.AddRange(cle.Select(c => t.Colonne(c).Nom));
            t.CleDeclaree = true;
        }
        return problemes;
    }

    /// <summary>Les lignes de la table dont la cle declaree est vide ou en double dans <paramref name="lecture"/> (l'instantane) : null si
    /// aucune, sinon le motif du refus.</summary>
    public static async Task<string?> ControlerAsync(SqlConnection lecture, TableV2 t, CancellationToken ct)
    {
        if (!t.CleDeclaree) return null;
        var cols = string.Join(", ", t.ClePrimaire.Select(Sql.Q));
        var vide = string.Join(" OR ", t.ClePrimaire.Select(c => $"{Sql.Q(c)} IS NULL"));
        await using var cmd = new SqlCommand(
            $"SELECT (SELECT COUNT_BIG(*) FROM {t.NomSql} WHERE {vide}), " +
            $"(SELECT COUNT_BIG(*) FROM (SELECT {cols} FROM {t.NomSql} WHERE NOT ({vide}) GROUP BY {cols} HAVING COUNT_BIG(*) > 1) AS d);", lecture)
        { CommandTimeout = 0 };
        await using var l = await cmd.ExecuteReaderAsync(ct);
        await l.ReadAsync(ct);
        long vides = l.GetInt64(0), doubles = l.GetInt64(1);
        return vides + doubles == 0 ? null
            : $"{t.Nom} : sa cle declaree ({string.Join(", ", t.ClePrimaire)}) n'identifie pas chaque ligne : {vides} ligne(s) a cle vide, " +
              $"{doubles} valeur(s) en double ; la regle est a revoir, aucune ligne n'est ecartee";
    }
}
