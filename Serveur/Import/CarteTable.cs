using System.Text.RegularExpressions;

namespace RigV3.Serveur.Import;

/// <summary>
/// LA CARTE D'UNE TABLE V2 PASSEE AU MODELE NEUF (methode du pilote, lot 4 du plan-ed72ac5b ; commune a tous les domaines depuis le lot 5) :
/// sa table V2, sa table V3, la cle V2 de la ligne (elle devient IdV2) et ses colonnes, chacune « colonne V2 -> colonne V3 ». La source
/// de l'import en est tiree (<see cref="Regle"/>), et le code s'en sert pour lire la table neuve sous ses noms V2 quand une DONNEE les
/// nomme (champ de fusion, etiquette de courriel, SQL de RIG v2 range en base : <see cref="ColonnesSousNomsV2"/>, <see cref="TableCommuneV2"/>).
/// Chaque domaine derive la sienne (<see cref="Referentiels.Table"/>, <see cref="DiligencesRcs.Table"/>) et range ses tables dans
/// <see cref="ModeleNeuf"/>.
/// </summary>
/// <param name="V2">La table de RIG v2 (CIVILITE).</param>
/// <param name="V3">La table neuve, sans son schema (Civilite).</param>
/// <param name="CleV2">La colonne V2 de la cle de la ligne : elle devient IdV2.</param>
/// <param name="Colonnes">Chaque colonne reprise : (colonne V2, colonne V3).</param>
public abstract record CarteTable(string V2, string V3, string CleV2, (string V2, string V3)[] Colonnes)
{
    /// <summary>Le schema du domaine (« ref », « rcs »).</summary>
    public abstract string Schema { get; }

    /// <summary>Les colonnes V3 a cle etrangere vers une autre table du domaine : elles rendent la cle V2 de la ligne visee (son code, ou
    /// son identifiant), que le moteur traduit par l'IdV2 de la table visee.</summary>
    public string[] Liens { get; init; } = [];

    /// <summary>Les colonnes V2 converties a dessein (real, float -> decimal ; oui/non -> bit ; vide -> NULL) : <see cref="Conversion"/>. Sans
    /// declaration ici, une valeur qui change entre la V2 et la V3 est un ecart.</summary>
    public Dictionary<string, Conversion> Conversions { get; init; } = [];

    /// <summary>Les colonnes V2 non reprises, chacune avec sa raison (<see cref="OrigineV2.ColonnesEcartees"/>).</summary>
    public ColonneEcartee[] Ecartees { get; init; } = [];

    /// <summary>Une liste de codes a la forme unique (modele-cible.md § 2.3) : Code est sa cle primaire et l'identifiant V2 de la ligne ; ni Id, ni IdV2.</summary>
    public bool EstListe { get; init; }

    /// <summary>Les codes que d'autres tables V2 portent et que cette liste n'a pas (<see cref="OrigineV2.HorsListe"/>).</summary>
    public CodesHorsListe? HorsListe { get; init; }

    /// <summary>« ref.Civilite »</summary>
    public string Cible => $"{Schema}.{V3}";

    /// <summary>La colonne V3 d'une colonne V2 (R_CIVILITE_LIBELLE_ECRAN -> LibelleEcran) ; null si elle n'est pas reprise.</summary>
    public string? ColonneV3(string colonneV2)
        => Colonnes.FirstOrDefault(c => string.Equals(c.V2, colonneV2, StringComparison.OrdinalIgnoreCase)).V3;

    /// <summary>
    /// Les colonnes de la table neuve sous leur NOM V2 (« x.LibelleEcran AS [R_CIVILITE_LIBELLE_ECRAN], ... ») : pour une donnee qui
    /// nomme une colonne V2 (les etiquettes [ADRESSE_MAIL_JUDICIAIRE] des modeles de courriel, ValeursGreffe.cs), jamais pour une
    /// lecture qui choisit ses colonnes. <paramref name="alias"/> : l'alias de la table neuve dans la requete.
    /// </summary>
    public string ColonnesSousNomsV2(string alias)
        => string.Join(", ", (Colonnes.Any(c => c.V2 == CleV2) ? [] : new[] { $"{alias}.IdV2 AS [{CleV2}]" })
                             .Concat(Colonnes.Where(c => Conversions.GetValueOrDefault(c.V2) is not { EstCodeVise: true }).Select(c => $"{alias}.{c.V3} AS [{c.V2}]")));

    /// <summary>La table commune qui rend la table neuve sous son nom et ses colonnes V2 : « CIVILITE AS (SELECT f.Code AS [R_CIVILITE_VALEUR],
    /// ... FROM ref.Civilite AS f) ». Pour un texte SQL de RIG v2 range en donnee (requete metier, requete de surveillance) : il garde ses noms,
    /// la table neuve est lue.</summary>
    public string TableCommuneV2 => $"{V2} AS (SELECT {ColonnesSousNomsV2("f")} FROM {Cible} AS f)";

    /// <summary>La table V2 sous les noms V3 : chaque colonne V2 sous son nom V3, la cle sous IdV2 (la source de l'import, et ce que lit
    /// une requete ecrite pour la V3 quand elle part dans une base RIG v2 elle-meme : DossierDca.Sql).</summary>
    public string SourceV2 => $"SELECT {(EstListe ? "" : $"{CleV2} AS IdV2, ")}{string.Join(", ", Colonnes.Select(c => $"{Lue(c.V2)} AS {c.V3}"))} FROM dbo.{V2}";

    /// <summary>L'expression V2 d'une colonne : la colonne, ou sa conversion.</summary>
    private string Lue(string v2) => Conversions.TryGetValue(v2, out var conversion) ? conversion.Sql(v2) : v2;

    /// <summary>La regle d'import : la source, le nombre de lignes V2, un controle par lien, et l'origine de chaque colonne (chaque valeur est
    /// relue dans la colonne V2 que cette carte nomme).</summary>
    internal TableImport Regle()
        => new(Cible, SourceV2, $"SELECT COUNT(*) FROM dbo.{V2}")
        {
            Origine = new OrigineV2(V2, CleV2, [.. Colonnes.Select(c => new ColonneReprise(c.V2, c.V3, Conversions.GetValueOrDefault(c.V2)))])
                { ColonnesEcartees = Ecartees, HorsListe = HorsListe },
            Liens = [.. Liens.Select(l => new LienImport(l, $"SELECT {CleV2}, {Lue(Colonnes.First(c => c.V3 == l).V2)} FROM dbo.{V2}"))],
        };
}

/// <summary>
/// LES TABLES DE TOUS LES DOMAINES PASSES AU MODELE NEUF : ce que le code demande quand il ne sait pas de quel domaine est une table V2
/// (un SQL de RIG v2 range en donnee, une valeur codee traduite par la table qui porte le nom de sa colonne). Un domaine migre ajoute
/// ses tables a <see cref="Tables"/>.
/// </summary>
public static class ModeleNeuf
{
    /// <summary>Les tables neuves des domaines migres : referentiels (ref, lot 4), diligences et relances du RCS (rcs, lot 5), audiences et
    /// roles (pcol, lot 6).</summary>
    public static readonly IReadOnlyList<CarteTable> Tables = [.. Referentiels.Tables, .. DiligencesRcs.Tables, .. Audiences.Tables];

    /// <summary>La table neuve d'une table V2 (casse ignoree) ; null si elle n'est pas encore au modele neuf.</summary>
    public static CarteTable? DeV2(string tableV2) => Tables.FirstOrDefault(t => string.Equals(t.V2, tableV2, StringComparison.OrdinalIgnoreCase));

    /// <summary>La table d'un nom V3 sans schema (« Civilite », « Diligence ») ; null si elle n'en est pas.</summary>
    public static CarteTable? DeV3(string tableV3) => Tables.FirstOrDefault(t => string.Equals(t.V3, tableV3, StringComparison.OrdinalIgnoreCase));

    /// <summary>Les tables qu'un texte SQL de RIG v2 nomme : le nom V2 en mot entier, sans point devant (« x.PAYS » est une colonne).</summary>
    public static IReadOnlyList<CarteTable> NommeesDans(string sqlV2)
        => [.. Tables.Where(t => Regex.IsMatch(sqlV2, $@"(?<![\w.$@#]){t.V2}(?![\w$#])", RegexOptions.IgnoreCase))];

    /// <summary>
    /// Un texte SQL de RIG v2 (un SELECT seul, ou WITH ... SELECT) precede des tables communes des tables neuves qu'il nomme
    /// (<see cref="CarteTable.TableCommuneV2"/>) ; « dbo.CIVILITE » devient « CIVILITE ». Sans table neuve : le texte tel quel.
    /// </summary>
    public static string AvecTablesCommunes(string sqlV2)
    {
        var nommees = NommeesDans(sqlV2);
        if (nommees.Count == 0) return sqlV2;
        var sql = Regex.Replace(sqlV2, $@"\bdbo\.(?=(?:{string.Join("|", nommees.Select(t => t.V2))})\b)", "", RegexOptions.IgnoreCase).TrimStart();
        var communes = string.Join(",\r\n", nommees.Select(t => t.TableCommuneV2));
        return sql.StartsWith("WITH ", StringComparison.OrdinalIgnoreCase) ? $"WITH {communes},\r\n{sql[5..]}" : $"WITH {communes}\r\n{sql}";
    }
}
