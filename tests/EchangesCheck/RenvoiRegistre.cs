using System.Text.RegularExpressions;
using RigV3.Serveur.Socle.EcransGeneres;

// LA LISTE DE CE QUI SE RENVOIE LE SOIR (lot 29 du plan-30d57fd7), sans base : chaque écriture du serveur sur les tables de l'interconnexion des juridictions, lue dans le code, doit être dans
// docs/reconstruction/couverture-v2/ecritures-renvoyees.md avec la règle de RIG v2 (fichier:ligne) et la façon dont elle passe. Une écriture neuve, retirée ou passée à côté de la porte rougit, et la ligne à écrire est donnée.
internal static partial class BancDemat
{
    private const string RegistreRenvoi = "docs/reconstruction/couverture-v2/ecritures-renvoyees.md";

    /// <summary>Une écriture du code : sa table, son verbe, son fichier, et la façon dont elle passe.</summary>
    private sealed record Ecriture(string Table, string Verbe, string Fichier, string Passage);

    internal static void Renvoi(string racine, Action<bool, string> exiger)
    {
        var fichiers = Directory.EnumerateFiles(Path.Combine(racine, "Serveur"), "*.cs", SearchOption.AllDirectories)
            .Select(f => f.Replace('\\', '/')).Where(f => !f.Contains("/obj/", StringComparison.Ordinal) && !f.Contains("/bin/", StringComparison.Ordinal) && !f.Contains("/Import/", StringComparison.Ordinal)
                && !f.EndsWith("/RemiseAEnvoyer.cs", StringComparison.Ordinal)).ToList();
        var code = new Dictionary<Ecriture, List<int>>();
        foreach (var f in fichiers)
            foreach (var (e, ligne) in EcrituresDe(Path.GetFileName(f), File.ReadAllText(f)))
                (code.TryGetValue(e, out var l) ? l : code[e] = []).Add(ligne);
        exiger(fichiers.Count > 300 && code.Count > 80, $"renvoi : le code du serveur est lu ({fichiers.Count} fichiers, {code.Count} écritures distinctes, {code.Sum(c => c.Value.Count)} en tout)");

        var registre = new Dictionary<Ecriture, (int Nombre, string Regle, string Effet)>();
        foreach (var l in File.ReadLines(Path.Combine(racine, RegistreRenvoi)).Where(l => l.StartsWith("| ", StringComparison.Ordinal)))
        {
            var c = l.Trim().Trim('|').Split('|').Select(x => x.Trim()).ToArray();
            if (c.Length != 7 || !int.TryParse(c[3], out var n)) continue;
            if (!registre.TryAdd(new(c[0].Trim('`'), c[1], c[2], c[4]), (n, c[5], c[6]))) exiger(false, $"renvoi : la liste ne dit pas deux fois la même écriture ({c[0]} {c[1]} {c[2]} {c[4]})");
        }
        var absentes = code.Where(c => !registre.ContainsKey(c.Key)).Select(c => $"{c.Key.Fichier}:{string.Join(", ", c.Value)}  →  | {Nom(c.Key.Table)} | {c.Key.Verbe} | {c.Key.Fichier} | {c.Value.Count} | {c.Key.Passage} | <RIG v2, fichier:ligne> | <effet> |").ToList();
        exiger(absentes.Count == 0, $"renvoi : chaque écriture du code est dans {RegistreRenvoi} ({absentes.Count} absente(s))" + Detail(absentes));
        var parties = registre.Keys.Where(r => !code.ContainsKey(r)).Select(r => $"{r.Table} {r.Verbe} {r.Fichier} ({r.Passage})").ToList();
        exiger(parties.Count == 0, $"renvoi : la liste ne garde aucune écriture disparue ({parties.Count})" + Detail(parties));
        var comptes = code.Where(c => registre.TryGetValue(c.Key, out var r) && r.Nombre != c.Value.Count).Select(c => $"{c.Key.Table} {c.Key.Verbe} {c.Key.Fichier} : {registre[c.Key].Nombre} dans la liste, {c.Value.Count} dans le code ({string.Join(", ", c.Value)})").ToList();
        exiger(comptes.Count == 0, $"renvoi : le nombre de chaque écriture est juste ({comptes.Count} faux)" + Detail(comptes));
        // Une table nommée par une variable, hors de la porte : la liste dit laquelle, pas la règle de RIG v2 quand ce n'est pas une table envoyée.
        var muettes = registre.Where(r => r.Value.Effet.Length == 0 || (r.Key.Table.StartsWith('{') ? r.Value.Regle.Length == 0 : !ReferenceV2().IsMatch(r.Value.Regle))).Select(r => $"{r.Key.Table} {r.Key.Verbe} {r.Key.Fichier}").ToList();
        exiger(muettes.Count == 0, $"renvoi : chaque écriture a la règle de RIG v2, fichier et ligne ({muettes.Count} sans réponse)" + Detail(muettes));

        // Le contrôle voit ce qu'il doit voir : une écriture par la porte, une à côté, une sous un surnom, une table en variable, un ajout.
        var vues = EcrituresDe("X.cs", """
            await geste.EcrireAsync("UPDATE pcol.Audience SET Heure = @h WHERE Id = @i", ct);
            await using var cmd = new SqlCommand("UPDATE pcol.Audience SET Heure = @h WHERE Id = @i", cn);
            await using var cmd2 = new SqlCommand("UPDATE i SET Etat = 'Z' FROM pcol.Instance AS i WHERE i.Id = @i", cn);
            await using var cmd3 = new SqlCommand($"DELETE FROM {table} WHERE Id = @i", cn);
            await geste.EcrireAsync($"DELETE FROM {table} WHERE Id = @i", ct);
            await geste.InsererAsync("pcol.AppelAffaire", "Id", valeurs, ct);
            // UPDATE pcol.Audience SET Heure = 1
            """).Select(e => e.Ecriture).ToList();
        exiger(vues.SequenceEqual([new("Audience", "UPDATE", "X.cs", Porte), new("Audience", "UPDATE", "X.cs", Directe), new("Instance", "UPDATE", "X.cs", Directe), new("{table}", "DELETE", "X.cs", Directe), new("AppelAffaire", "INSERT", "X.cs", Ajout)]),
            "renvoi : le contrôle distingue la porte, l'écriture directe, le surnom, la table en variable et l'ajout" + (vues.Count == 5 ? "" : Detail([.. vues.Select(v => v.ToString())])));

        // La porte elle-même : elle lit les formes des écrans et refuse celles qu'elle ne saurait pas suivre.
        bool Lit(string sql, string table, params string[] colonnes) => RemiseAEnvoyer.Lire(sql) is [var e] && e.Table == table && e.Colonnes.SequenceEqual(colonnes);
        static bool Refuse(string sql) { try { RemiseAEnvoyer.Lire(sql); return false; } catch (InvalidOperationException) { return true; } }
        exiger(Lit("UPDATE pcol.Instance SET Etat = 'Z, WHERE', IdJuge = (SELECT TOP (1) Id FROM ref.Juge WHERE Nom = @n) WHERE Id = @i", "pcol.Instance", "Etat", "IdJuge")
            && Lit("UPDATE pcol.Audience SET pcol.Audience.Heure = CASE WHEN Heure = '' THEN @h ELSE Heure END", "pcol.Audience", "Heure")
            && Lit("DELETE FROM pcol.Partie WHERE IdInstance = @i", "pcol.Partie") && RemiseAEnvoyer.Lire("UPDATE pcol.Evenement SET TypeEvenement = 'X' WHERE Id = 1").Count == 0,
            "renvoi : la porte lit la table et les colonnes changées, et laisse les autres tables");
        exiger(Refuse("UPDATE i SET Etat = 'Z' FROM pcol.Instance AS i WHERE i.Id = @i") && Refuse("MERGE pcol.Audience AS a USING x ON x.Id = a.Id WHEN MATCHED THEN UPDATE SET Heure = 1;")
            && Refuse("UPDATE pcol.Audience SET Heure = @h OUTPUT inserted.Id WHERE Id = @i") && Refuse("DELETE a FROM pcol.AppelAffaire AS a WHERE a.Id = 1"),
            "renvoi : la porte refuse une écriture qu'elle ne saurait pas suivre (surnom, MERGE, OUTPUT)");
        exiger(RemiseAEnvoyer.Remises("pcol.Prevention").Length == 0 && RemiseAEnvoyer.Remises("pcol.DepotProcedure").Length == 0 && RemiseAEnvoyer.Remises("pcol.ProcedureCollective").Contains("EstEnvoyeeInfogreffe = 0", StringComparison.Ordinal),
            "renvoi : comme RIG v2, une prévention et un dépôt ne partent qu'à leur création ; une procédure modifiée repart aux deux");

        static string Nom(string table) => table.StartsWith('{') ? $"`{table}`" : table;
        static string Detail(IReadOnlyList<string> lignes) => string.Concat(lignes.Select(l => "\n    " + l));
    }

    private const string Porte = "porte", SansRenvoi = "sans renvoi", Ajout = "ajout", Directe = "directe";

    /// <summary>Les écritures d'un fichier. Celles d'une table en variable ne comptent que hors de la porte : la porte lit la table au moment d'écrire.</summary>
    private static IEnumerable<(Ecriture Ecriture, int Ligne)> EcrituresDe(string fichier, string texte)
    {
        var nu = LigneDeCommentaire().Replace(texte, m => new string(' ', m.Length));
        static string Mot(Match m) => m.Groups["verbe"].Value.Split([' ', '\r', '\n', '\t', '('])[0];
        var trouvees = new List<(int Position, string Table, string Verbe, string? Passage)>();
        foreach (Match m in EcritureDirecte().Matches(nu)) trouvees.Add((m.Index, m.Groups["table"].Success ? m.Groups["table"].Value : m.Groups["variable"].Value, Mot(m), null));
        foreach (Match m in EcritureSurnom().Matches(nu)) trouvees.Add((m.Index, m.Groups["table"].Value, Mot(m), null));
        foreach (Match m in EcritureAjout().Matches(nu)) trouvees.Add((m.Index, m.Groups["table"].Value, "INSERT", Ajout));
        foreach (var t in trouvees.OrderBy(t => t.Position))
        {
            var avant = nu[Math.Max(0, t.Position - 900)..t.Position];
            var passage = t.Passage ?? (Appel().Matches(avant).LastOrDefault()?.Value switch { { } a when a.StartsWith("EcrireSansRenvoiAsync", StringComparison.Ordinal) => SansRenvoi, { } a when a.StartsWith("EcrireAsync", StringComparison.Ordinal) => Porte, _ => Directe });
            if (t.Table.StartsWith('{') && passage == Porte) continue;
            yield return (new(t.Table, t.Verbe, fichier, passage), 1 + nu.AsSpan(0, t.Position).Count('\n'));
        }
    }

    private const string TablesRenvoyees = "Audience|ProcedureCollective|Instance|AppelAffaire|Partie|Decision|Representation|Prevention|DepotProcedure";

    [GeneratedRegex(@"^[ \t]*//.*$", RegexOptions.Multiline)] private static partial Regex LigneDeCommentaire();
    [GeneratedRegex(@"\b(?<verbe>UPDATE|DELETE(?:\s+TOP\s*\([^)]*\))?(?:\s+FROM)?|INSERT\s+INTO|MERGE(?:\s+INTO)?)\s+(?:\[?pcol\]?\.\[?(?<table>" + TablesRenvoyees + @")\b|(?<variable>\{[^}]+\}))")] private static partial Regex EcritureDirecte();
    [GeneratedRegex(@"\b(?<verbe>UPDATE|DELETE(?:\s+FROM)?|MERGE(?:\s+INTO)?)\s+(?<nom>\w+)\s+(?:SET|FROM|USING)\b[^;""]{0,900}?pcol\.(?<table>" + TablesRenvoyees + @")\s+(?:AS\s+)?\k<nom>\b")] private static partial Regex EcritureSurnom();
    [GeneratedRegex(@"\w*Inserer\w*Async\(\s*(?:\w+,\s*)?""pcol\.(?<table>" + TablesRenvoyees + @")""")] private static partial Regex EcritureAjout();
    [GeneratedRegex(@"EcrireSansRenvoiAsync|EcrireAsync|ExecuterAsync|GreffeAsync|AppendLine|new SqlCommand|new\(|\bstatic\b")] private static partial Regex Appel();
    /// <summary>« Fichier.cs:123 » ou « TABLE.sql:12-34 ».</summary>
    [GeneratedRegex(@"[\w ]+\.(?:cs|sql|cls|frm):\d+")] private static partial Regex ReferenceV2();
}
