namespace RigV3.Serveur.Import;

/// <summary>
/// D'OU VIENT UNE TABLE NEUVE (lot 15 du plan-ed72ac5b, 21/12/2026) : sa table V2, la cle de ses lignes, et chaque colonne reprise,
/// « colonne V2 -> colonne V3 ». C'est la CARTE que le controle des valeurs relit (<see cref="ControleValeurs"/>) : il va chercher la valeur
/// dans la colonne V2 nommee ici, jamais dans <see cref="TableImport.Source"/>, pour ne pas controler une erreur avec elle-meme. Obligatoire :
/// une regle sans origine, ou dont la source ecrit une colonne absente d'ici, est refusee avant toute ecriture. Ce fichier ne connait ni base ni
/// moteur : Outils/Reecriture le lie, avec les cartes des domaines.
/// </summary>
/// <param name="Table">La table de RIG v2, sans schema (CIVILITE).</param>
/// <param name="Cle">La colonne V2 de la cle de la ligne : elle devient IdV2. Plusieurs colonnes : separees par « | » (« AAA_ID|AAA_RANG »),
/// et IdV2 porte leurs valeurs dans le meme ordre, separees de meme (<see cref="ExpressionCle"/>).</param>
/// <param name="Colonnes">Chaque colonne reprise.</param>
public sealed record OrigineV2(string Table, string Cle, IReadOnlyList<ColonneReprise> Colonnes)
{
    /// <summary>La condition (SQL V2) des lignes que cette regle prend, quand une table V2 se repartit entre plusieurs tables V3 ; null : toutes.
    /// Les regles d'une meme table V2 doivent prendre chaque ligne UNE fois (<see cref="ControleOrigines"/>).</summary>
    public string? Filtre { get; init; }

    /// <summary>Cette regle prend d'AUTRES colonnes de lignes qu'une autre regle prend deja (l'adresse d'une personne, mise a part) : elle ne
    /// compte pas dans la repartition des lignes.</summary>
    public bool EstComplement { get; init; }

    /// <summary>Les lignes V2 qui ne sont pas reprises, chacune avec sa raison. Elles sont inscrites a imp.Correspondance (sort « Ecartee »).</summary>
    public IReadOnlyList<LignesEcartees> Ecartees { get; init; } = [];

    /// <summary>Les lignes V2 reunies a une autre (deux lignes, une seule personne) : non ecrites, inscrites a imp.Correspondance avec la ligne V3
    /// qui les porte, et les liens qui les visaient la visent.</summary>
    public IReadOnlyList<Reunion> Reunions { get; init; } = [];

    /// <summary>Les colonnes V2 qui ne sont pas reprises, chacune avec sa raison. Recomptees a chaque import, greffe par greffe : une colonne vide
    /// ici peut etre pleine ailleurs. Une colonne V2 qui porte une valeur et n'est ni reprise ni ecartee est un ecart.</summary>
    public IReadOnlyList<ColonneEcartee> ColonnesEcartees { get; init; } = [];

    /// <summary>Les colonnes de la cle V2.</summary>
    public IReadOnlyList<string> Cles => Cle.Split('|', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

    /// <summary>La cle V2 en SQL : la colonne, ou ses colonnes jointes par « | ». La source d'une table a cle composee l'emploie pour IdV2.</summary>
    public string ExpressionCle => Cles.Count == 1 ? SqlNom.Q(Cles[0]) : $"CONCAT({string.Join(", N'|', ", Cles.Select(SqlNom.Q))})";

    /// <summary>« dbo.[CIVILITE] »</summary>
    internal string De => $"dbo.{SqlNom.Q(Table)}";

    /// <summary>Les lignes dont cette regle repond : son filtre (une condition SQL inconnue = non). Chacune est prise, ou ecartee avec sa raison.</summary>
    internal string Visees => Filtre is null ? "1 = 1" : $"{Vraie(Filtre)} = 1";

    /// <summary>Les lignes que cette regle prend, reunies comprises : celles dont elle repond, moins ses lignes ecartees.</summary>
    public string Prises => string.Join(" AND ", new[] { Visees }.Concat(Ecartees.Select(e => $"{Vraie(e.Filtre)} = 0")));

    /// <summary>Les lignes que cette regle ECRIT : celles qu'elle prend, moins celles qui sont reunies a une autre.</summary>
    internal string Ecrites => Reunions.Count == 0 ? Prises
        : $"{Prises} AND NOT EXISTS (SELECT 1 FROM ({SourceReunions}) AS reu (IdReunie, IdGardee) WHERE reu.IdReunie = {ExpressionCle})";

    /// <summary>Les paires (IdV2 de la ligne reunie, IdV2 de la ligne gardee) de toutes les reunions.</summary>
    internal string SourceReunions => string.Join(" UNION ALL ", Reunions.Select(r => r.SourceV2));

    internal static string Vraie(string condition) => $"(CASE WHEN ({condition}) THEN 1 ELSE 0 END)";
}

/// <summary>Une colonne reprise : la colonne V2 <paramref name="V2"/> donne la colonne V3 <paramref name="V3"/>. <paramref name="Conversion"/> : la
/// conversion voulue, s'il y en a une ; sans elle, toute difference est un ecart. <paramref name="V2"/> vide : une valeur que la regle calcule
/// (« une personne morale »), que seule sa conversion dit.</summary>
public sealed record ColonneReprise(string V2, string V3, Conversion? Conversion = null);

/// <summary>
/// UNE CONVERSION VOULUE, declaree : ce qui change entre la V2 et la V3, et pourquoi. Sans declaration, une valeur changee est un ecart.
/// </summary>
/// <param name="Motif">Ce que la conversion fait, en clair (« oui/non en bit »).</param>
/// <param name="Expression">L'expression SQL (cote V2) ; « {0} » y est la colonne V2.</param>
public sealed record Conversion(string Motif, string Expression)
{
    /// <summary>La condition (SQL, « {0} ») ou une valeur V2 donne NULL a dessein ; null : jamais. Hors d'elle, une valeur que la conversion rend
    /// NULL (un oui/non ecrit autrement, une date illisible) est un ecart, pas une perte muette.</summary>
    public string? Vides { get; init; }

    /// <summary>L'expression, sur la colonne V2 <paramref name="colonne"/>.</summary>
    public string Sql(string colonne) => Expression.Replace("{0}", colonne, StringComparison.Ordinal);

    internal string? SqlVides(string colonne) => Vides?.Replace("{0}", colonne, StringComparison.Ordinal);

    /// <summary>Un nombre approche (real, float) dans un type exact : « decimal(38,12) » (regles.md § 1).</summary>
    public static Conversion EnType(string type) => new($"en {type}", $"CAST({{0}} AS {type})");

    /// <summary>Un oui/non ecrit en texte ou en entier (O, OUI, 1, VRAI / N, NON, 0, FAUX) en bit ; vide : NULL ; autre chose : un ecart.</summary>
    public static readonly Conversion OuiNon = new("oui/non en bit",
        "CASE WHEN UPPER(LTRIM(RTRIM(CAST({0} AS nvarchar(20))))) IN (N'O', N'OUI', N'1', N'VRAI', N'TRUE') THEN CAST(1 AS bit) " +
        "WHEN UPPER(LTRIM(RTRIM(CAST({0} AS nvarchar(20))))) IN (N'N', N'NON', N'0', N'FAUX', N'FALSE') THEN CAST(0 AS bit) END")
        { Vides = "LTRIM(RTRIM(CAST({0} AS nvarchar(20)))) = N''" };

    /// <summary>Un texte vide (ou fait de blancs) en NULL, comme RIG v2 l'ecrit lui-meme (DBObject.cs).</summary>
    public static readonly Conversion VideEnNull = new("valeur vide en NULL", "NULLIF({0}, '')") { Vides = "{0} = ''" };

    /// <summary>Le jour d'une date dont l'heure ne veut rien dire : sans cette declaration, une heure perdue est un ecart.</summary>
    public static readonly Conversion JourSeul = new("le jour, sans son heure", "CAST({0} AS date)");
}

/// <summary>Des lignes V2 non reprises : leur condition (SQL V2) et la raison.</summary>
public sealed record LignesEcartees(string Filtre, string Raison);

/// <summary>Des lignes V2 reunies a une autre : <paramref name="SourceV2"/> rend (IdV2 de la ligne reunie, IdV2 de la ligne gardee), un SELECT sans
/// ORDER BY. Personnes : jamais sur une ressemblance, seulement par un lien ecrit dans la V2, ou un SIREN valide et une identite qui ne le contredit
/// pas (modele-cible.md § 2.1).</summary>
public sealed record Reunion(string SourceV2, string Raison)
{
    /// <summary>L'etiquette (<see cref="TableImport.TableV2"/>) de la ligne gardee, quand elle vient d'une autre table V2 ; null : la meme.</summary>
    public string? TableV2Gardee { get; init; }
}

/// <summary>Une colonne V2 non reprise et sa raison. <paramref name="Prevues"/> : la condition (SQL, « {0} ») des valeurs connues qu'on accepte de ne pas
/// reprendre ; null : la colonne doit etre vide partout, une valeur est un ecart.</summary>
public sealed record ColonneEcartee(string V2, string Raison, string? Prevues = null)
{
    /// <summary>Toute valeur est acceptee : la colonne est abandonnee quoi qu'elle porte (un secret, un nom de serveur).</summary>
    public const string Toutes = "1 = 1";
}

/// <summary>Un nom dans du SQL, entre crochets.</summary>
internal static class SqlNom
{
    public static string Q(string nom) => "[" + nom.Replace("]", "]]") + "]";
}
