using System.Data;
using System.Globalization;
using System.Text;
using Microsoft.Data.SqlClient;

namespace RigV3.Outils.Copie;

/// <summary>
/// LA FERMETURE D'UNE COPIE REDUITE SUR SES CLES ETRANGERES (lot 18 du plan, REC-008 sur RIG_DEV entier).
///
/// Une copie reduite (--max-lignes N) prend les N premieres lignes de chaque table : une ligne y vise souvent une ligne
/// parente restee dans la source (au lot 8, un role de HABILIT_ROLE_USER_PROCESSUS visait une fonction absente, et la
/// reprise des droits s'arretait sur FK_RoleFonction_Fonction). La fermeture ajoute ces parents, de proche en proche :
///  - pendant la copie, chaque ligne ecrite est NOTEE avec ses valeurs : les colonnes qui
///    l'identifient (cle primaire, colonnes visees par une cle etrangere) et celles qui visent un parent ;
///  - puis, tour par tour, pour chaque cle etrangere entre tables copiees : les valeurs visees par les enfants copies et
///    absentes du parent copie sont relues dans la source (SELECT seul, par paquets) et la ligne parente est copiee --
///    comme les autres ; une ligne deja copiee n'est jamais reecrite (cle primaire ou colonnes visees) ;
///  - jusqu'a un tour sans ajout. La fin est garantie : chaque tour ajoute une ligne de la source ou demande une valeur
///    jamais demandee, et les deux sont en nombre fini. Une valeur absente de la source elle-meme (cle non verifiee dans
///    la source) est demandee une fois, puis laissee : la cle reste posee sans verification, comme dans la source.
/// Les valeurs se comparent comme la base les compare (blancs finaux ignores ; majuscules et accents selon le classement
/// de la colonne visee) : le parent « ABC » sert l'enfant « abc » sous un classement CI, comme la cle elle-meme.
/// Une cle qui porte une colonne calculee (non copiee telle quelle) reste hors fermeture : posee sans verification, au rapport.
///
/// L'ELARGISSEMENT (OptionsCopie.Elargir, les donnees de developpement) ajoute deux sortes de liens, nommes par leurs colonnes :
///  - un lien NON DECLARE (FACTURE.FACTU_NUM_DEMANDE -> DEMANDE.DMND_NUM_DEMANDE : aucune cle dans RIG_DEV) est ferme vers le parent
///    comme une cle ; il n'est jamais pose en cle dans la copie (la source ne le declare pas) ;
///  - un lien ENFANT (PARTIE.PRT_ID_INSTN -> INSTANCE) ramene, pour chaque ligne copiee du parent, ses lignes enfants dans la source
///    (les parties d'une instance), une seule demande par valeur ; l'enfant doit avoir une cle primaire (une ligne n'y est jamais
///    copiee deux fois). Les parents de ces enfants suivent par la fermeture.
/// </summary>
internal sealed class FermetureSurLesCles
{
    /// <summary>Une cle etrangere entre deux tables copiees, en rangs des colonnes copiees de chaque table.</summary>
    internal sealed class Lien(CleEtrangere cle, TableSql enfant, TableSql parent, int[] colonnesEnfant, int[] colonnesParent, ColonneSql[] visees,
                               ColonneSql[] colonnesEnfantSql)
    {
        public CleEtrangere Cle { get; } = cle;
        public TableSql Enfant { get; } = enfant;
        public TableSql Parent { get; } = parent;
        public int[] ColonnesEnfant { get; } = colonnesEnfant;
        public int[] ColonnesParent { get; } = colonnesParent;
        /// <summary>Les colonnes visees, dans le parent : leur type et leur classement disent comment comparer.</summary>
        public ColonneSql[] Visees { get; } = visees;
        /// <summary>Les colonnes de l'enfant qui visent le parent : celles qu'un lien enfant filtre dans la source.</summary>
        public ColonneSql[] ColonnesEnfantSql { get; } = colonnesEnfantSql;
        public string Identifiant => string.Join('|', Visees.Select(c => c.Nom));
        public string Libelle => $"{Enfant.Libelle}.{string.Join('+', ColonnesEnfantSql.Select(c => c.Nom))} -> {Parent.Libelle}";
        /// <summary>Valeurs visees par les enfants copies (cle normalisee -> valeurs source).</summary>
        public Dictionary<string, object[]> Attendues { get; } = new(StringComparer.Ordinal);
        /// <summary>Valeurs deja demandees a la source (presentes ou non) : jamais redemandees.</summary>
        public HashSet<string> Demandees { get; } = new(StringComparer.Ordinal);
    }

    /// <summary>Ce qui identifie une ligne d'une table : la cle primaire et chaque jeu de colonnes visees. <paramref name="Valeurs"/> :
    /// les valeurs source de chaque ligne presente, gardees pour les colonnes qu'un lien enfant cherche dans l'enfant (null sinon).</summary>
    private sealed record Identite(string Nom, int[] Rangs, ColonneSql[] Colonnes, HashSet<string> Presentes)
    {
        public Dictionary<string, object[]>? Valeurs { get; set; }
    }

    private readonly Dictionary<int, List<ColonneSql>> _copiees;
    private readonly Dictionary<int, List<Identite>> _identites = [];
    private readonly Dictionary<int, List<Lien>> _parEnfant = [];

    public List<Lien> Liens { get; } = [];
    /// <summary>Les liens enfants de l'elargissement : leurs lignes enfants sont cherchees dans la source.</summary>
    public List<Lien> LiensEnfants { get; } = [];
    /// <summary>Cles laissees hors fermeture (colonne calculee) : posees sans verification.</summary>
    public HashSet<string> HorsFermeture { get; } = new(StringComparer.Ordinal);

    /// <param name="colonnesCopiees">Par table copiee : ses colonnes copiees, dans l'ordre de la copie (non calculees).</param>
    /// <param name="nonDeclarees">Liens non declares dans la source, fermes vers le parent comme une cle (l'elargissement).</param>
    /// <param name="enfants">Liens dont les lignes enfants des lignes copiees du parent sont ajoutees (l'elargissement).</param>
    public FermetureSurLesCles(SchemaSource schema, Dictionary<int, List<ColonneSql>> colonnesCopiees,
                               IReadOnlyList<CleEtrangere>? nonDeclarees = null, IReadOnlyList<CleEtrangere>? enfants = null)
    {
        _copiees = colonnesCopiees;
        int[]? Rangs(int table, IEnumerable<string> noms)
        {
            var cols = _copiees[table];
            var rangs = noms.Select(n => cols.FindIndex(c => string.Equals(c.Nom, n, StringComparison.OrdinalIgnoreCase))).ToArray();
            return rangs.Any(r => r < 0) ? null : rangs;
        }
        foreach (var t in _copiees.Keys)
        {
            _identites[t] = [];
            _parEnfant[t] = [];
            var pk = schema.Index.FirstOrDefault(i => i.Table == t && i.Primaire)?.Colonnes.Where(c => !c.Inclus).Select(c => c.Colonne).ToList();
            if (pk is { Count: > 0 } && Rangs(t, pk) is { } r) AjouterIdentite(t, r);
        }
        Lien? Relier(CleEtrangere k, bool declaree)
        {
            var enfant = Rangs(k.Table, k.Colonnes.Select(c => c.Colonne));
            var parent = Rangs(k.Reference, k.Colonnes.Select(c => c.Referencee));
            var tEnfant = schema.Tables.First(t => t.Id == k.Table);
            if (enfant is null || parent is null)
            {
                // Un lien de l'elargissement nomme ses colonnes : une colonne absente ou calculee est une erreur de son auteur.
                if (!declaree) throw new InvalidOperationException($"lien {k.Nom} : une colonne est absente de la copie (inconnue ou calculee)");
                HorsFermeture.Add($"{tEnfant.Libelle}.{k.Nom}");
                return null;
            }
            return new Lien(k, tEnfant, schema.Tables.First(t => t.Id == k.Reference), enfant, parent,
                            [.. parent.Select(i => _copiees[k.Reference][i])], [.. enfant.Select(i => _copiees[k.Table][i])]);
        }
        foreach (var (k, declaree) in schema.Cles.Select(k => (k, true)).Concat((nonDeclarees ?? []).Select(k => (k, false)))
                     .Where(x => _copiees.ContainsKey(x.k.Table) && _copiees.ContainsKey(x.k.Reference)))
        {
            if (Relier(k, declaree) is not { } lien) continue;
            Liens.Add(lien);
            _parEnfant[k.Table].Add(lien);
            AjouterIdentite(k.Reference, lien.ColonnesParent);
        }
        foreach (var k in (enfants ?? []).Where(k => _copiees.ContainsKey(k.Table) && _copiees.ContainsKey(k.Reference)))
        {
            var lien = Relier(k, declaree: false)!;
            if (_identites[k.Table].Count == 0)
                throw new InvalidOperationException($"lien enfant {lien.Libelle} : {lien.Enfant.Libelle} n'a pas de cle primaire, une ligne enfant y serait copiee deux fois");
            AjouterIdentite(k.Reference, lien.ColonnesParent);
            _identites[k.Reference].First(i => string.Equals(i.Nom, lien.Identifiant, StringComparison.OrdinalIgnoreCase)).Valeurs ??= new(StringComparer.Ordinal);
            LiensEnfants.Add(lien);
        }
    }

    private void AjouterIdentite(int table, int[] rangs)
    {
        var cols = rangs.Select(i => _copiees[table][i]).ToArray();
        var nom = string.Join('|', cols.Select(c => c.Nom));
        if (_identites[table].All(i => !string.Equals(i.Nom, nom, StringComparison.OrdinalIgnoreCase)))
            _identites[table].Add(new Identite(nom, rangs, cols, new HashSet<string>(StringComparer.Ordinal)));
    }

    /// <summary>La table a-t-elle une colonne qui identifie ses lignes (cle primaire ou colonnes visees) ? Sans elle, une ligne
    /// relue n'est pas reconnue : un cas ou un lien enfant la copierait deux fois.</summary>
    public bool Identifiee(int table) => _identites[table].Count > 0;

    /// <summary>La ligne (valeurs SOURCE) est-elle deja dans la copie, par une des colonnes qui l'identifient ?</summary>
    public bool DejaCopiee(int table, object[] valeurs)
        => _identites[table].Any(i => Normaliser(valeurs, i.Rangs, i.Colonnes) is { } k && i.Presentes.Contains(k));

    /// <summary>La ligne de cle primaire <paramref name="cle"/> (d'une colonne) est-elle dans la copie ?</summary>
    public bool Presente(int table, object cle)
        => _identites[table] is [{ Rangs.Length: 1 } pk, ..] && Normaliser([cle], [0], pk.Colonnes) is { } k && pk.Presentes.Contains(k);

    /// <summary>Les rangs des colonnes que <see cref="Noter"/> lit dans une ligne de la table : ce qui l'identifie et ce qui vise un parent.
    /// Une copie deja faite se note en ne relisant qu'elles (Complement.cs).</summary>
    public int[] RangsNotes(int table)
        => [.. _identites[table].SelectMany(i => i.Rangs).Concat(_parEnfant[table].SelectMany(l => l.ColonnesEnfant)).Distinct().Order()];

    /// <summary>Note une ligne ecrite dans la copie, par ses valeurs SOURCE.</summary>
    public void Noter(int table, object[] valeurs)
    {
        foreach (var i in _identites[table])
            if (Normaliser(valeurs, i.Rangs, i.Colonnes) is { } k && i.Presentes.Add(k) && i.Valeurs is not null)
                i.Valeurs[k] = [.. i.Rangs.Select(c => valeurs[c])];
        foreach (var l in _parEnfant[table])
            // Une cle dont une colonne est NULL n'est pas verifiee par SQL Server : elle ne demande pas de parent.
            if (Normaliser(valeurs, l.ColonnesEnfant, l.Visees) is { } k && !l.Attendues.ContainsKey(k))
                l.Attendues[k] = [.. l.ColonnesEnfant.Select(c => valeurs[c])];
    }

    /// <summary>Les valeurs visees d'un lien absentes du parent copie et jamais demandees : marquees demandees.</summary>
    public List<object[]> AManquer(Lien l)
    {
        var presentes = _identites[l.Parent.Id].First(i => string.Equals(i.Nom, l.Identifiant, StringComparison.OrdinalIgnoreCase)).Presentes;
        var manquantes = new List<object[]>();
        foreach (var (k, v) in l.Attendues)
            if (!presentes.Contains(k) && l.Demandees.Add(k)) manquantes.Add(v);
        return manquantes;
    }

    /// <summary>Lien enfant : les valeurs des lignes copiees du parent dont les enfants n'ont jamais ete demandes a la source :
    /// marquees demandees.</summary>
    public List<object[]> EnfantsAChercher(Lien l)
    {
        var valeurs = _identites[l.Parent.Id].First(i => string.Equals(i.Nom, l.Identifiant, StringComparison.OrdinalIgnoreCase)).Valeurs!;
        var aChercher = new List<object[]>();
        foreach (var (k, v) in valeurs)
            if (l.Demandees.Add(k)) aChercher.Add(v);
        return aChercher;
    }

    /// <summary>
    /// Les lectures qui ramenent les lignes de <paramref name="table"/> dont les colonnes <paramref name="filtre"/> valent une des
    /// <paramref name="valeurs"/> (les lignes parentes manquantes d'un lien, ou les lignes enfants d'un lien enfant) : un SELECT seul par
    /// paquet (au plus 2 000 parametres, la limite du serveur est 2 100), parametres au type de la colonne filtree (l'index de la source
    /// sert). <paramref name="selection"/> : ce que la copie lit de chaque colonne de la table ; <paramref name="suite"/> : ce qui s'ajoute a la condition.
    /// </summary>
    public static IEnumerable<(string Sql, SqlParameter[] Parametres)> Lectures(TableSql table, ColonneSql[] filtre, IReadOnlyList<string> selection,
                                                                               List<object[]> valeurs, string suite = "")
    {
        var select = $"SELECT {string.Join(", ", selection)} FROM {table.Complet} WITH (NOLOCK) WHERE ";
        var parPaquet = Math.Max(1, 2000 / filtre.Length);
        foreach (var paquet in valeurs.Chunk(parPaquet))
        {
            var p = new List<SqlParameter>();
            string Param(int colonne, object valeur)
            {
                var nom = $"@p{p.Count}";
                p.Add(Parametre(nom, filtre[colonne], valeur));
                return nom;
            }
            var where = filtre.Length == 1
                ? $"{Ddl.Q(filtre[0].Nom)} IN ({string.Join(", ", paquet.Select(v => Param(0, v[0])))})"
                : string.Join(" OR ", paquet.Select(v => "(" + string.Join(" AND ", filtre.Select((c, i) => $"{Ddl.Q(c.Nom)} = {Param(i, v[i])}")) + ")"));
            yield return ($"{select}({where}){suite}", [.. p]);
        }
    }

    /// <summary>Une cle lue dans la copie (entier ou texte), ecrite dans une condition de la source.</summary>
    internal static string Litteral(object v) => v switch
    {
        int or long or short or byte => Convert.ToString(v, CultureInfo.InvariantCulture)!,
        string s => $"'{s.Replace("'", "''")}'",
        _ => throw new InvalidOperationException($"racine d'un type non prevu : {v.GetType().Name}"),
    };

    private static SqlParameter Parametre(string nom, ColonneSql c, object valeur) => c.Type switch
    {
        "varchar" or "char" => new SqlParameter(nom, SqlDbType.VarChar, c.Longueur) { Value = valeur },
        "nvarchar" or "nchar" => new SqlParameter(nom, SqlDbType.NVarChar, c.Longueur < 0 ? -1 : c.Longueur / 2) { Value = valeur },
        _ => new SqlParameter(nom, valeur),
    };

    /// <summary>
    /// La valeur comparable d'un jeu de colonnes, comme SQL Server compare : blancs finaux ignores, majuscules (CI) et accents
    /// (AI) selon le classement de la colonne. Null si une colonne est NULL (la cle n'est alors pas verifiee).
    /// </summary>
    internal static string? Normaliser(object[] valeurs, int[] rangs, ColonneSql[] colonnes)
    {
        var sb = new StringBuilder();
        for (var i = 0; i < rangs.Length; i++)
        {
            var v = valeurs[rangs[i]];
            if (v is DBNull or null) return null;
            if (i > 0) sb.Append('\u001f');
            sb.Append(v switch
            {
                string s => Texte(s, colonnes[i].Collation),
                byte[] b => Convert.ToHexString(b),
                decimal d => (d / 1.000000000000000000000000000000000m).ToString(CultureInfo.InvariantCulture),
                DateTime d => d.ToString("O", CultureInfo.InvariantCulture),
                _ => Convert.ToString(v, CultureInfo.InvariantCulture),
            });
        }
        return sb.ToString();
    }

    private static string Texte(string s, string? collation)
    {
        s = s.TrimEnd(' ');
        if (collation is null) return s;
        if (collation.Contains("_AI", StringComparison.OrdinalIgnoreCase))
            s = new string([.. s.Normalize(NormalizationForm.FormD).Where(ch => CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark)]);
        return collation.Contains("_CI", StringComparison.OrdinalIgnoreCase) ? s.ToUpperInvariant() : s;
    }
}
