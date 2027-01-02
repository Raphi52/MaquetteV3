using System.Data;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// CE QU'UN AGENT MODIFIE REPART LE SOIR, en un seul endroit (lot 29 du plan-30d57fd7, 02/01/2027). RIG v2 le fait par les déclencheurs de sa base et par ses Sauve() ; la base V3 n'a pas de déclencheur :
/// la porte d'écriture des écrans (<see cref="GesteEnCours.EcrireAsync"/>, <see cref="GesteEnCours.InsererAsync"/>) le fait pour toute écriture, d'aujourd'hui ou à venir, sans que l'écran y pense.
///
///   AUDIENCE   AudienceCabinet.Sauve (AudienceCabinet.cs:1299-1323) : un champ changé, hors le suivi de l'envoi, la remet à diffuser.
///   PROCÉDURE  T_PROCEDURE_COLLECTIVE_TOP_EXPERIAN (PROCEDURE_COLLECTIVE.sql:160-171) : une modification qui ne touche pas le suivi des deux envois la remet à envoyer aux deux.
///   AFFAIRE    Instance.Sauve (Instance.cs:3919-3923) date l'affaire si elle est envoyée ou si sa date a un jour ; T_INSTANCE_MAJ_TOP_EXPERIAN (INSTANCE.sql:141-152) la remet alors à envoyer, et à diffuser les
///              audiences de ses appels. RIG v2 enregistre ses appels, ses parties et ses décisions avec elle : les changer, c'est l'enregistrer.
///   PRÉVENTION, DÉPÔT  ils partent à leur création seulement : ni déclencheur, ni Sauve() qui les remette (Prevention.cs:2388, DepotPC.cs:245-262). <see cref="Regle.Repart"/> en décide.
///
/// Une écriture qui ne change aucune valeur ne remet rien à envoyer : une fiche ouverte et refermée ne repart pas. Une écriture dont RIG v2 n'enregistre pas l'affaire le dit par
/// <see cref="GesteEnCours.EcrireSansRenvoiAsync"/>. La liste de toutes les écritures, avec la règle de RIG v2 de chacune : docs/reconstruction/couverture-v2/ecritures-renvoyees.md, tenue par EchangesCheck --renvoi.
/// </summary>
internal static partial class RemiseAEnvoyer
{
    /// <summary>La règle d'une table envoyée.</summary>
    /// <param name="Marques">Les colonnes « déjà envoyée », remises à 0. Une écriture qui en pose une décide elle-même.</param>
    /// <param name="Suivi">Les colonnes dont le changement n'en est pas un.</param>
    /// <param name="Repart">Une modification la remet à envoyer ; non : elle ne part qu'à sa création.</param>
    /// <param name="CleAffaire">La colonne qui mène à l'affaire que RIG v2 enregistre avec cette ligne.</param>
    internal sealed record Regle(string[] Marques, string[] Suivi, bool Repart = true, string? CleAffaire = null);

    private const string Instance = "pcol.Instance";
    private const string Audience = "pcol.Audience";
    private const string Appel = "pcol.AppelAffaire";
    private const string DeLaPartie = "IdPartie";

    /// <summary>La date que RIG v2 pose à chaque enregistrement : la poser, même à la même valeur, c'est enregistrer.</summary>
    private const string Date = "ModifieeLe";

    internal static readonly IReadOnlyDictionary<string, Regle> Regles = new Dictionary<string, Regle>(StringComparer.OrdinalIgnoreCase)
    {
        [Audience] = new(["EstDiffusee"], ["DiffuseeLe"]),
        ["pcol.ProcedureCollective"] = new(["EstEnvoyeeExperian", "EstEnvoyeeInfogreffe"], []),
        [Instance] = new(["EstEnvoyeeExperian"], []),
        ["pcol.Prevention"] = new(["EstEnvoyeeExperian"], [], Repart: false),
        ["pcol.DepotProcedure"] = new(["EstEnvoyeExperian"], [], Repart: false),
        [Appel] = new([], [], CleAffaire: "IdInstance"),
        ["pcol.Partie"] = new([], [], CleAffaire: "IdInstance"),
        ["pcol.Decision"] = new([], [], CleAffaire: "IdInstance"),
        ["pcol.Representation"] = new([], [], CleAffaire: DeLaPartie),
    };

    // Ce que le relevé dit d'une ligne qui n'est pas celle de sa propre table : l'affaire enregistrée (sa date reste à poser), l'affaire que l'écriture a datée, l'affaire d'une partie.
    private const string AffaireEnregistree = "affaire";
    private const string AffaireDatee = "affaire datée";
    private const string AffaireDePartie = "partie";

    /// <summary>« , Marque = 0 » pour une écriture qui change la table sans passer par la porte (le rapprochement d'entreprises) ; vide si une modification ne la fait pas repartir.</summary>
    internal static string Remises(string table) => Regles.TryGetValue(table, out var regle) && regle.Repart ? string.Concat(regle.Marques.Select(m => $", {m} = 0")) : "";

    /// <summary>Joue <paramref name="sql"/>, puis remet à envoyer ce qu'il a changé ; rend le nombre de lignes qu'il a touchées.</summary>
    internal static async Task<int> JouerAsync(GesteEnCours geste, string sql, SqlParameter[] parametres, CancellationToken ct)
    {
        var releves = new List<(int Position, string Clause)>();
        foreach (var e in Lire(sql))
            if (await ReleveAsync(geste, e, ct) is { } clause) releves.Add((e.Position, clause));
        var touchees = new List<(string Quoi, int Ligne, int? Audience)>();
        int lignes;
        await using (var cmd = new SqlCommand(Completer(sql, releves), geste.Base, geste.Transaction) { CommandTimeout = 120 })
        {
            cmd.Parameters.AddRange(parametres);
            if (releves.Count == 0) return await cmd.ExecuteNonQueryAsync(ct);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            do
                while (await r.ReadAsync(ct)) touchees.Add((r.GetString(0), r.GetInt32(1), r.IsDBNull(2) ? null : r.GetInt32(2)));
            while (await r.NextResultAsync(ct));
            await r.CloseAsync();
            lignes = r.RecordsAffected;
        }
        foreach (var t in touchees.GroupBy(t => t.Quoi))
        {
            int[] ids = [.. t.Select(x => x.Ligne).Distinct()];
            if (t.Key is AffaireEnregistree or AffaireDatee)
                await AffairesAsync(geste, ids, [.. t.Where(x => x.Audience is not null).Select(x => x.Audience!.Value).Distinct()], dater: t.Key == AffaireEnregistree, ct);
            else
            {
                var marques = Regles[t.Key].Marques;
                await ExecuterAsync(geste, ids, i => $"UPDATE {t.Key} SET {string.Join(", ", marques.Select(m => m + " = 0"))} WHERE ({string.Join(" OR ", marques.Select(m => m + " <> 0"))}) AND Id IN ({i})", ct);
            }
        }
        return lignes;
    }

    /// <summary>Une ligne de plus : l'affaire d'un appel, d'une partie ou d'une décision est enregistrée avec elle (avant elle : l'audience du nouvel appel n'est pas à rediffuser, Instance.cs:4058).</summary>
    internal static async Task AvantInsertionAsync(GesteEnCours geste, string table, IReadOnlyDictionary<string, object?> valeurs, CancellationToken ct)
    {
        if (Regles.TryGetValue(table, out var regle) && regle.CleAffaire is not null && valeurs.GetValueOrDefault("IdInstance") is int affaire) await AffairesAsync(geste, [affaire], [], dater: true, ct);
    }

    /// <summary>Une affaire naît datée (Instance.Sauve) : ce que le même geste y ajoute ensuite n'est pas une modification.</summary>
    internal static async Task<IReadOnlyDictionary<string, object?>> DaterAsync(GesteEnCours geste, string table, IReadOnlyDictionary<string, object?> valeurs, CancellationToken ct)
        => !table.Equals(Instance, StringComparison.OrdinalIgnoreCase) || valeurs.GetValueOrDefault(Date) is not (null or DBNull) || !(await geste.ColonnesAsync(table, ct)).Contains(Date)
            ? valeurs : new Dictionary<string, object?>(valeurs) { [Date] = geste.Maintenant };

    /// <summary>ProcedureCollective.Sauve (ProcedureCollective.cs:2984) : elle date la procédure, son déclencheur la remet à envoyer. Pour un écran qui change ce qui lui tient (un évènement, un organe, une affaire)
    /// sans toucher à sa ligne, là où RIG v2 l'enregistre. <paramref name="condition"/> la désigne par @id.</summary>
    internal static async Task ProcedureEnregistreeAsync(GesteEnCours geste, int id, CancellationToken ct, string condition = "Id = @id")
    {
        if ((await geste.ColonnesAsync("pcol.ProcedureCollective", ct)).Contains(Date))
            await geste.EcrireAsync($"UPDATE pcol.ProcedureCollective SET {Date} = @le WHERE {condition}", ct, new SqlParameter("@le", geste.Maintenant), new SqlParameter("@id", id));
    }

    /// <summary>Le motif des états de rédaction : RIG v2 enregistre la décision seule ; Instance.UpdateCentralisation, juste après, remet l'affaire à envoyer sans ses audiences.</summary>
    internal const string DecisionSeule = "DocumentREDA.cs:462-464 : la décision seule, puis Instance.UpdateCentralisation";

    /// <summary>La procédure de l'affaire, pour <see cref="ProcedureEnregistreeAsync"/>.</summary>
    internal const string DeLAffaire = "Id = (SELECT i.IdProcedure FROM pcol.Instance AS i WHERE i.Id = @id)";

    /// <summary>Instance.Sauve, puis son déclencheur. <paramref name="audiences"/> : celles qu'avaient les appels changés ou retirés ; la base de RIG v2 les voit encore à cet instant.</summary>
    private static async Task AffairesAsync(GesteEnCours geste, int[] affaires, int[] audiences, bool dater, CancellationToken ct)
    {
        var colonnes = await geste.ColonnesAsync(Instance, ct);
        if (!colonnes.Contains("EstEnvoyeeExperian") || !colonnes.Contains(Date)) return;
        var remises = new List<int>();
        foreach (var lot in affaires.Chunk(1000))
        {
            // « if (TOP_EXPERIAN || (DateTime.Now - INSTN_DATE_MAJ_INFOG).Days != 0) » (Instance.cs:3921) : un jour ou plus.
            await using var cmd = new SqlCommand($"""
                DECLARE @remises TABLE (Id int);
                UPDATE {Instance} SET EstEnvoyeeExperian = 0{(dater ? $", {Date} = @maintenant" : "")} OUTPUT inserted.Id INTO @remises
                WHERE Id IN ({string.Join(", ", lot)}){(dater ? $" AND (EstEnvoyeeExperian = 1 OR {Date} IS NULL OR ABS(DATEDIFF_BIG(second, {Date}, @maintenant)) >= 86400)" : "")};
                SELECT Id FROM @remises;
                """, geste.Base, geste.Transaction) { CommandTimeout = 120 };
            cmd.Parameters.Add(new SqlParameter("@maintenant", SqlDbType.DateTime2) { Value = geste.Maintenant });
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) remises.Add(r.GetInt32(0));
        }
        if (remises.Count == 0 || !(await geste.ColonnesAsync(Audience, ct)).Contains("EstDiffusee")) return;
        if ((await geste.ColonnesAsync(Appel, ct)).Count > 0)
            await ExecuterAsync(geste, [.. remises], ids => $"UPDATE {Audience} SET EstDiffusee = 0 WHERE EstDiffusee <> 0 AND Id IN (SELECT IdAudience FROM {Appel} WHERE IdInstance IN ({ids}))", ct);
        await ExecuterAsync(geste, audiences, ids => $"UPDATE {Audience} SET EstDiffusee = 0 WHERE EstDiffusee <> 0 AND Id IN ({ids})", ct);
    }

    private static async Task ExecuterAsync(GesteEnCours geste, int[] lignes, Func<string, string> sql, CancellationToken ct)
    {
        foreach (var lot in lignes.Chunk(1000))
        {
            await using var cmd = new SqlCommand(sql(string.Join(", ", lot)), geste.Base, geste.Transaction) { CommandTimeout = 120 };
            await cmd.ExecuteNonQueryAsync(ct);
        }
    }

    // ------------------------------------------------------------------ CE QU'UNE ÉCRITURE TOUCHE

    /// <summary>Une écriture lue dans le texte : son verbe, sa table, les colonnes qu'elle pose, et où glisser une clause OUTPUT.</summary>
    internal sealed record Lue(string Verbe, string Table, string[] Colonnes, int Position);

    /// <summary>Les écritures de <paramref name="sql"/> sur une table envoyée. Une forme que la règle ne sait pas suivre est refusée : elle y échapperait.</summary>
    internal static IReadOnlyList<Lue> Lire(string sql)
    {
        if (!sql.Contains("pcol", StringComparison.OrdinalIgnoreCase)) return [];
        var nu = Muet().Replace(sql, m => new string(' ', m.Length));
        foreach (Match m in Surnom().Matches(nu))
            if (Regles.ContainsKey("pcol." + m.Groups["table"].Value)) throw Illisible("pcol." + m.Groups["table"].Value);
        var lues = new List<Lue>();
        foreach (Match m in Verbe().Matches(nu))
        {
            var table = "pcol." + m.Groups["table"].Value;
            if (!Regles.ContainsKey(table)) continue;
            var verbe = m.Groups["verbe"].Value.ToUpperInvariant();
            verbe = verbe.StartsWith("MERGE", StringComparison.Ordinal) ? "MERGE" : verbe[..6];
            var debut = m.Index + m.Length;
            var (fin, mot) = Fin(nu, debut);
            var lisible = mot != "OUTPUT" && verbe switch { "UPDATE" => m.Groups["set"].Success, "INSERT" => mot is "VALUES" or "SELECT", "DELETE" => true, _ => false };
            if (!lisible) throw Illisible(table);
            lues.Add(new(verbe, table, verbe == "UPDATE" ? Posees(nu[debut..fin]) : [], verbe == "DELETE" ? debut : fin));
        }
        return lues;
    }

    private static InvalidOperationException Illisible(string table)
        => new($"Geste refusé par le socle : l'écriture de {table} n'est pas lisible par la remise à envoyer (RemiseAEnvoyer.cs). Une ligne s'ajoute par InsererAsync, se modifie par « UPDATE {table} SET … WHERE … », sans OUTPUT, MERGE ni surnom de table.");

    /// <summary>La fin de la liste SET (ou des colonnes d'un INSERT) : le premier mot, hors parenthèses, qui ouvre la clause suivante.</summary>
    private static (int Position, string Mot) Fin(string nu, int debut)
    {
        var profondeur = 0;
        for (var i = debut; i < nu.Length; i++)
        {
            if (nu[i] == '(') profondeur++;
            else if (nu[i] == ')') profondeur--;
            else if (profondeur == 0 && nu[i] == ';') return (i, ";");
            else if (profondeur == 0 && char.IsLetter(nu[i]) && !EstMot(nu[i - 1]) && Suite().Match(nu, i) is { Success: true } s) return (i, s.Value.ToUpperInvariant());
        }
        return (nu.Length, "");
    }

    private static bool EstMot(char c) => char.IsLetterOrDigit(c) || c is '_' or '@' or '#' or '.' or '[';

    /// <summary>Les colonnes posées par une liste SET.</summary>
    private static string[] Posees(string set)
    {
        var morceaux = new List<string>();
        int profondeur = 0, debut = 0;
        for (var i = 0; i < set.Length; i++)
        {
            if (set[i] == '(') profondeur++;
            else if (set[i] == ')') profondeur--;
            else if (profondeur == 0 && set[i] == ',') { morceaux.Add(set[debut..i]); debut = i + 1; }
        }
        morceaux.Add(set[debut..]);
        return [.. morceaux.Select(m => Posee().Match(m)).Select(m => m.Success ? m.Groups["colonne"].Value
            : throw new InvalidOperationException($"Geste refusé par le socle : la liste « {set.Trim()} » n'est pas lisible par la remise à envoyer (RemiseAEnvoyer.cs)."))];
    }

    /// <summary>La clause OUTPUT qui note les lignes et dit si elles ont changé ; null si l'écriture ne remet rien à envoyer.</summary>
    private static async Task<string?> ReleveAsync(GesteEnCours geste, Lue e, CancellationToken ct)
    {
        var regle = Regles[e.Table];
        if (!regle.Repart || e.Colonnes.Intersect(regle.Marques, StringComparer.OrdinalIgnoreCase).Any()) return null;
        var presentes = await geste.ColonnesAsync(e.Table, ct);
        if (regle.CleAffaire is null && (e.Verbe != "UPDATE" || !regle.Marques.All(presentes.Contains))) return null;
        var cle = regle.CleAffaire ?? "Id";
        if (!presentes.Contains(cle)) return null;
        var datee = regle.CleAffaire is null && e.Colonnes.Contains(Date, StringComparer.OrdinalIgnoreCase);
        // Une valeur changée : autre, ou vide d'un seul côté ; la somme voit aussi une casse ou un accent, que « <> » confond.
        var change = e.Verbe != "UPDATE" || datee ? "1 = 1" : string.Join(" OR ", e.Colonnes.Except(regle.Suivi, StringComparer.OrdinalIgnoreCase).Select(c =>
            $"inserted.{c} <> deleted.{c} OR IIF(inserted.{c} IS NULL, 1, 0) <> IIF(deleted.{c} IS NULL, 1, 0) OR BINARY_CHECKSUM(inserted.{c}) <> BINARY_CHECKSUM(deleted.{c})").DefaultIfEmpty("1 = 0"));
        var quoi = regle.CleAffaire is not null ? cle == DeLaPartie ? AffaireDePartie : AffaireEnregistree
            : e.Table.Equals(Instance, StringComparison.OrdinalIgnoreCase) ? datee ? AffaireDatee : AffaireEnregistree : e.Table;
        var audience = e.Table.Equals(Appel, StringComparison.OrdinalIgnoreCase) && e.Verbe != "INSERT" && presentes.Contains("IdAudience") ? "deleted.IdAudience" : "NULL";
        return $" OUTPUT N'{quoi}', {(e.Verbe == "INSERT" ? "inserted" : "deleted")}.{cle}, {audience}, CASE WHEN {change} THEN 1 ELSE 0 END INTO @remiseAEnvoyer ";
    }

    private static string Completer(string sql, List<(int Position, string Clause)> releves)
    {
        if (releves.Count == 0) return sql;
        var texte = new System.Text.StringBuilder(sql);
        foreach (var (position, clause) in releves.OrderByDescending(r => r.Position)) texte.Insert(position, clause);
        var lues = releves.Any(r => r.Clause.Contains($"N'{AffaireDePartie}'", StringComparison.Ordinal))
            ? $"SELECT CASE WHEN r.Quoi = N'{AffaireDePartie}' THEN N'{AffaireEnregistree}' ELSE r.Quoi END AS Quoi, CASE WHEN r.Quoi = N'{AffaireDePartie}' THEN (SELECT p.IdInstance FROM pcol.Partie AS p WHERE p.Id = r.Ligne) ELSE r.Ligne END AS Ligne, r.Audience FROM @remiseAEnvoyer AS r WHERE r.Change = 1"
            : "SELECT Quoi, Ligne, Audience FROM @remiseAEnvoyer WHERE Change = 1";
        return $"""
            DECLARE @remiseAEnvoyer TABLE (Quoi nvarchar(60), Ligne int, Audience int, Change bit);
            {texte}
            ;SELECT DISTINCT l.Quoi, l.Ligne, l.Audience FROM ({lues}) AS l WHERE l.Ligne IS NOT NULL;
            """;
    }

    /// <summary>Ce qui n'est pas de l'ordre : commentaires et textes.</summary>
    [GeneratedRegex(@"--[^\r\n]*|/\*.*?\*/|'(?:[^']|'')*'", RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex Muet();

    [GeneratedRegex(@"\b(?<verbe>UPDATE|DELETE(?:\s+FROM)?|INSERT\s+INTO|MERGE(?:\s+INTO)?)\s+\[?pcol\]?\.\[?(?<table>\w+)\]?(?<set>\s+SET\b)?", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Verbe();

    /// <summary>« UPDATE i SET … FROM pcol.Instance AS i » : la table écrite ne se lit que plus loin.</summary>
    [GeneratedRegex(@"\b(?:UPDATE|DELETE(?:\s+FROM)?|MERGE(?:\s+INTO)?)\s+\[?(?<nom>\w+)\]?\s+(?:SET|FROM|USING)\b[^;]*?\[?pcol\]?\.\[?(?<table>\w+)\]?\s+(?:AS\s+)?\[?\k<nom>\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Surnom();

    [GeneratedRegex(@"\G(?:FROM|WHERE|OUTPUT|OPTION|VALUES|SELECT|UPDATE|DELETE|INSERT|MERGE|IF|DECLARE|WITH)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Suite();

    [GeneratedRegex(@"^\s*(?:\[?\w+\]?\.)*\[?(?<colonne>\w+)\]?\s*[-+]?=", RegexOptions.CultureInvariant)]
    private static partial Regex Posee();
}
