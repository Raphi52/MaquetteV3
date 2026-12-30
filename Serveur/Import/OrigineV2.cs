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

    /// <summary>La V3 lit encore cette table dans v2 : un complement (<see cref="EstComplement"/>) en prend deja quelques colonnes (le suivi des envois d'une liste), ses lignes et ses autres colonnes y
    /// restent. Le controle des lignes et des colonnes attend la regle qui la reprendra ; ce jour-la, <see cref="ControleOrigines"/> refuse la mention restee.</summary>
    public bool EstEncoreEnV2 { get; init; }

    /// <summary>Les lignes V2 qui ne sont pas reprises, chacune avec sa raison. Elles sont inscrites a imp.Correspondance (sort « Ecartee »).</summary>
    public IReadOnlyList<LignesEcartees> Ecartees { get; init; } = [];

    /// <summary>Les lignes V2 reunies a une autre (deux lignes, une seule personne) : non ecrites, inscrites a imp.Correspondance avec la ligne V3
    /// qui les porte, et les liens qui les visaient la visent.</summary>
    public IReadOnlyList<Reunion> Reunions { get; init; } = [];

    /// <summary>D'autres regles choisissent parmi ces lignes (l'etablissement qui porte une activite que deux pointent) : elles preferent celle que la V3 porte deja (<see cref="EnPlace"/>).
    /// Une regle qui a des <see cref="Reunions"/> l'est d'office.</summary>
    public bool EstChoisie { get; init; }

    /// <summary>Les colonnes V2 qui ne sont pas reprises, chacune avec sa raison. Recomptees a chaque import, greffe par greffe : une colonne vide
    /// ici peut etre pleine ailleurs. Une colonne V2 qui porte une valeur et n'est ni reprise ni ecartee est un ecart.</summary>
    public IReadOnlyList<ColonneEcartee> ColonnesEcartees { get; init; } = [];

    /// <summary>La cible est une liste de codes, et d'autres tables V2 portent des codes que la liste n'a pas : ils s'y ajoutent.</summary>
    public CodesHorsListe? HorsListe { get; init; }

    /// <summary>Les colonnes de la cle V2.</summary>
    public IReadOnlyList<string> Cles => Cle.Split('|', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

    /// <summary>La cle V2 en SQL : la colonne, ou ses colonnes jointes par « | ». La source d'une table a cle composee l'emploie pour IdV2.</summary>
    public string ExpressionCle => Cles.Count == 1 ? SqlNom.Q(Cles[0]) : $"CONCAT({string.Join(", N'|', ", Cles.Select(SqlNom.Q))})";

    /// <summary>Ce que les conversions et les lignes ecartees lisent AILLEURS que sur leur ligne, joint une seule fois (« LEFT JOIN (SELECT ... GROUP BY ...) AS x ON x.Cle = AAA_ID ») :
    /// au plus une ligne par ligne V2, des noms de colonne que la table n'a pas. Une sous-requete dans la conversion elle-meme est recopiee par le
    /// controle a chaque emploi de la valeur : mesure au lot 17, 342 s la ou la jointure en met quelques-unes.</summary>
    public string? Jointure { get; init; }

    /// <summary>Les tables V2 dont chaque ligne se fond dans une ligne de celle-ci (une societe et son capital, un dirigeant et son etat civil), lues par <see cref="Jointure"/>.
    /// Leurs colonnes et leurs lignes sont controlees comme les siennes : une valeur ni reprise ni ecartee, ou une ligne qui ne rejoint personne, est un ecart.</summary>
    public IReadOnlyList<TableFondue> Jointes { get; init; } = [];

    /// <summary>« dbo.[CIVILITE] », et la jointure des conversions.</summary>
    public string De => $"dbo.{SqlNom.Q(Table)}{(Jointure is null ? "" : " " + Jointure)}";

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

    /// <summary>La valeur devient le code de la ligne visee, a la place de son numero V2 (<see cref="CodeDe"/>) : le nom V2 de la colonne ne la dit plus.</summary>
    public bool EstCodeVise { get; init; }

    /// <summary>Le numero V2 d'une ligne d'une liste (<paramref name="cle"/>) devient son code : la liste neuve n'a plus de numero.</summary>
    public static Conversion CodeDe(string table, string cle, string code)
        => new($"le code de {table} a la place de son numero", $"(SELECT vise.{code} FROM dbo.{table} AS vise WHERE vise.{cle} = {{0}})") { EstCodeVise = true };

    /// <summary>« L'un ou l'autre, jamais les deux » (modele-cible.md § 2.5) : la premiere de ces cles qui est remplie, precedee de sa table V2 (« NON_INSCRIT|12 »), pour un lien
    /// <see cref="LienImport.SelonLaLigne"/>. Chaque cle : une colonne V2, ou une expression sur la jointure.</summary>
    public static Conversion LUnOuLAutre(params (string Table, string Cle)[] vises)
        => new($"la ligne visee, de {string.Join(" ou de ", vises.Select(v => v.Table).Distinct())}", $"CASE {string.Join(" ", vises.Select(v => $"WHEN {v.Cle} IS NOT NULL THEN CONCAT(N'{v.Table}|', {v.Cle})"))} END");

    /// <summary>Une valeur que la regle pose elle-meme (« Nature »), sans colonne V2.</summary>
    public static Conversion Constante(string texte) => new($"« {texte} »", $"N'{texte.Replace("'", "''")}'");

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

/// <summary>
/// LES CODES HORS LISTE (lot 16 du plan-ed72ac5b, 22/12/2026). La V2 n'a aucune cle etrangere : 118 de ses 605 liens vers une liste portent un code que
/// la liste n'a pas (modele-cible.md § 3.6). Sans ce qui suit, chaque ligne qui en porte un serait rejetee, et la cle etrangere impossible. Le moteur
/// ajoute donc a la liste neuve tout code que <paramref name="Portes"/> porte et que la liste V2 n'a pas : INACTIF (jamais propose a la saisie), son
/// code pour libelle, annonce au journal avec le nombre de lignes qui le portent. Recompte a chaque import : un autre greffe a les siens.
/// </summary>
/// <param name="Portes">Les colonnes V2 que la cle etrangere tiendra, ou dont l'ecran tire le code qu'il ecrit.</param>
public sealed record CodesHorsListe(IReadOnlyList<CodePorte> Portes)
{
    /// <summary>Les codes que la V3 ecrit elle-meme et que la liste V2 n'a pas : ajoutes ACTIFS a toute base, meme si aucune ligne V2 ne les porte.</summary>
    public IReadOnlyList<CodeConnu> Connus { get; init; } = [];
}

/// <summary>Une colonne V2 qui porte un code ; <paramref name="Condition"/> (SQL V2) : sur ces lignes-la seulement (un reglage nom/valeur).</summary>
public sealed record CodePorte(string Table, string Colonne, string? Condition = null);

/// <summary>Un code que la liste V2 n'a pas, avec son libelle et pourquoi il y manque.</summary>
public sealed record CodeConnu(string Code, string Libelle, string Raison);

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

/// <summary>
/// LES LIGNES V2 QUE LA BASE V3 PORTE DEJA (lot 25 du plan-ed72ac5b, 23/12/2026), pour une regle qui CHOISIT une ligne parmi plusieurs : la fiche qui donne sa
/// personne a un SIREN, l'adresse inconnue gardee. Une base de dev recoit des lignes V2 apres un import : choisie parmi toutes, la ligne gardee pourrait
/// etre la nouvelle, et la personne deja dans la V3 y serait en double. Le choix prefere donc la ligne en place. Le moteur remplit cette table
/// (LignesEnPlace.cs) ; elle est vide au premier import, ou le choix ne depend que de la V2.
/// </summary>
public static class EnPlace
{
    public const string Table = "#EnPlace";

    /// <summary>« 0 si la V3 porte deja cette ligne, <paramref name="apres"/> sinon » : a ajouter au rang d'un choix par MIN. <paramref name="source"/> : l'etiquette de la regle.</summary>
    public static string Rang(string cible, string source, string cle, long apres)
        => $"CASE WHEN EXISTS (SELECT 1 FROM {Table} AS enp WHERE enp.TableV3 = N'{cible}' AND enp.TableV2 = N'{source}' AND enp.IdV2 = CAST({cle} AS nvarchar(400))) THEN 0 ELSE {apres} END";
}

/// <summary>Une colonne V2 non reprise et sa raison. <paramref name="Prevues"/> : la condition (SQL, « {0} ») des valeurs connues qu'on accepte de ne pas
/// reprendre ; null : la colonne doit etre vide partout, une valeur est un ecart.</summary>
public sealed record ColonneEcartee(string V2, string Raison, string? Prevues = null)
{
    /// <summary>Toute valeur est acceptee : la colonne est abandonnee quoi qu'elle porte (un secret, un nom de serveur).</summary>
    public const string Toutes = "1 = 1";
}

/// <summary>Une table V2 fondue dans une autre (<see cref="OrigineV2.Jointes"/>).</summary>
/// <param name="Lien">La condition (SQL V2) qui la rattache a la ligne qui la prend (« CPTL_ID_INSPM = INSPM_ID_INSPM »).</param>
public sealed record TableFondue(string Table, string Cle, string Lien)
{
    /// <summary>Ses colonnes non reprises, chacune avec sa raison.</summary>
    public IReadOnlyList<ColonneEcartee> Ecartees { get; init; } = [];

    /// <summary>Ses lignes qui ne rejoignent personne A DESSEIN, et pourquoi ; toute autre est un ecart.</summary>
    public LignesEcartees? Seules { get; init; }
}

/// <summary>Un nom dans du SQL, entre crochets.</summary>
internal static class SqlNom
{
    public static string Q(string nom) => "[" + nom.Replace("]", "]]") + "]";
}
