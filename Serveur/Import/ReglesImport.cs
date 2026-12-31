using System.Reflection;

namespace RigV3.Serveur.Import;

/// <summary>
/// LES REGLES D'IMPORT D'UN DOMAINE (lot 3 du plan plan-ed72ac5b) : ce qu'une base RIG v2 donne a ses tables neuves, et ce qui doit
/// y etre EGAL a la V2. Toute classe concrete du serveur qui implemente cette interface est trouvee par <see cref="DomainesImport.Decouvrir"/>,
/// comme un <see cref="IModuleServeur"/> : il n'y a AUCUNE liste commune a completer. Un domaine peut etaler ses tables sur plusieurs
/// fichiers (plusieurs classes au meme <see cref="Domaine"/>) ; il lui faut un constructeur sans parametre.
/// Exemple complet : le domaine d'essai du banc tests/ImportCheck/Program.cs (DomaineEssai).
/// </summary>
public interface IReglesImport
{
    /// <summary>Le schema SQL du domaine, celui de ses tables neuves : ref, rcs, pcol, fac, edi, doc
    /// (docs/reconstruction/modele-v3/regles.md § 7).</summary>
    string Domaine { get; }

    /// <summary>Les tables neuves que ce fichier remplit. Leur ordre ne compte pas : le moteur le deduit des cles etrangeres de la base V3.</summary>
    IEnumerable<TableImport> Tables { get; }
}

/// <summary>
/// Une table neuve du modele V3 et sa source V2.
///
/// <see cref="Source"/> : un SELECT seul sur la base V2 (lu dans son instantane), dont chaque colonne porte le NOM d'une colonne de
/// <see cref="Cible"/> (alias), <c>IdV2</c> compris (regles.md § 8 : la cle V2 de la ligne ; plusieurs colonnes : leurs valeurs jointes
/// par « | »). Les conversions de valeur se font la (oui/non V2 en bit, texte en date...). Une colonne de <see cref="Liens"/> rend l'IdV2
/// de la ligne VISEE : le moteur la traduit en cle V3 par l'IdV2 de la table visee (sa cle etrangere dans la base V3). Une source qui rend
/// l'identifiant automatique de la cible (Id) y reprend l'identifiant V2, et le compteur repart apres le dernier numero que la V2 a donne.
///
/// Ce qui doit etre egal a la V2 (le CONTROLE DES ECARTS, regles.md R9 et R10), chaque fois par un SELECT sur la V2 ecrit A PART de
/// <see cref="Source"/> (une erreur de la source ne se controle pas avec elle-meme) :
///  - <see cref="Origine"/> : la carte des colonnes ; CHAQUE valeur de chaque colonne reprise, ligne par ligne ; obligatoire ;
///  - <see cref="Lignes"/> : le nombre de lignes V2 que la cible doit porter (SELECT COUNT(*)...) ; obligatoire ;
///  - <see cref="Sommes"/> : la somme de chaque montant (toute colonne decimal(19,4) de la cible doit en avoir une, sinon refus) ;
///  - <see cref="Numeros"/> : l'ensemble des numeros legaux (RCS, gestion, facture...), compares tels quels, caractere pour caractere ;
///  - <see cref="Liens"/> : les paires (IdV2 de la ligne, IdV2 de la ligne visee), relues dans la V3 par sa cle etrangere. Un lien vers sa
///    propre table, ou pris dans une boucle de tables, est pose en second passage : sa colonne doit accepter NULL.
/// Cote V3, le moteur ne compte que les lignes importees (<c>IdV2 IS NOT NULL</c>, et <c>TableV2</c> s'il y a lieu).
/// </summary>
/// <param name="Cible">La table neuve, schema compris : « ref.FormeJuridique ». Son schema est le <see cref="IReglesImport.Domaine"/>.</param>
public sealed record TableImport(string Cible, string Source, string Lignes)
{
    /// <summary>La carte : la table V2, sa cle, chaque colonne reprise (<see cref="OrigineV2"/>). Une regle sans elle est refusee.</summary>
    public OrigineV2? Origine { get; init; }

    /// <summary>L'origine de la ligne, quand la cible reunit plusieurs sources (regles.md § 8 : colonne <c>TableV2</c>, ecrite par le moteur ;
    /// une regle par source, meme cible) : le nom de la table V2, ou « TABLE:Role » quand une ligne V2 en donne plusieurs (l'adresse du siege et
    /// l'adresse postale d'un dossier). Une source de plus, declaree apres coup, s'importe seule dans la table deja remplie.</summary>
    public string? TableV2 { get; init; }

    /// <summary>La source rend l'identifiant de la cible : il est celui de la V2. Une seule source par cible peut le faire.</summary>
    internal bool ReprendIdentifiant => Origine?.Colonnes.Any(c => string.Equals(c.V3, "Id", StringComparison.OrdinalIgnoreCase)) == true;

    /// <summary>D'autres sources reunissent leurs lignes a celles-ci (<see cref="Reunion.TableV2Gardee"/>). Ajoutee a une base deja importee, une ligne de cette source peut y trouver la ligne reunie
    /// arrivee avant elle : elle la prend, au lieu d'en ecrire une seconde (<see cref="LignesEnPlace.AdopterAsync"/>).</summary>
    public bool Adopte { get; init; }

    /// <summary>Le nom de l'origine a imp.Correspondance.</summary>
    internal string Etiquette => TableV2 ?? Origine?.Table ?? Cible;

    /// <summary>Somme de chaque montant : (colonne de la cible, SELECT d'une valeur sur la V2).</summary>
    public IReadOnlyList<ControleColonne> Sommes { get; init; } = [];

    /// <summary>Les montants compares aussi groupe par groupe : une erreur qui en compense une autre dans la somme de la table s'y voit.</summary>
    public IReadOnlyList<ControleParGroupe> SommesParGroupe { get; init; } = [];

    /// <summary>Numeros legaux : (colonne de la cible, SELECT d'une colonne sur la V2, une ligne par numero).</summary>
    public IReadOnlyList<ControleColonne> Numeros { get; init; } = [];

    /// <summary>Liens : (colonne de cle etrangere de la cible, SELECT de deux colonnes sur la V2 : IdV2 de la ligne, IdV2 de la ligne visee).</summary>
    public IReadOnlyList<LienImport> Liens { get; init; } = [];

    /// <summary>Le nom de la regle dans les messages : la cible, et sa table V2 s'il y en a plusieurs.</summary>
    public string Nom => TableV2 is null ? Cible : $"{Cible} ({TableV2})";

    /// <summary>La table V2 est arrivee tard dans RIG v2 : une base plus ancienne ne l'a pas, et la table neuve y reste vide (<see cref="TablesRecentes"/>). Sans cette marque, une table absente est refusee.</summary>
    public bool EstRecente { get; init; }

    /// <summary>Les colonnes V2 arrivees tard dans RIG v2, et la regle sans celles qui manquent a une base plus ancienne : la colonne neuve prend alors sa valeur par defaut.</summary>
    public IReadOnlyList<string> ColonnesRecentes { get; init; } = [];

    internal Func<IReadOnlyCollection<string>, TableImport>? SansColonnes { get; init; }
}

/// <summary>Un controle sur une colonne de la cible : <paramref name="SourceV2"/> rend ce que la V2 dit qu'elle doit porter.</summary>
public sealed record ControleColonne(string Colonne, string SourceV2);

/// <summary>La somme d'un montant par groupe, dite par la carte : <paramref name="Groupe"/> le nomme (« facture »), <paramref name="GroupeV2"/> et <paramref name="GroupeV3"/> le rendent en SQL (« e » : la table neuve).</summary>
public sealed record SommeParGroupe(string Colonne, string Groupe, string GroupeV2, string GroupeV3);

/// <summary>Le meme controle, la V2 prete a lire : <paramref name="SourceV2"/> rend deux colonnes, (groupe, somme).</summary>
public sealed record ControleParGroupe(string Colonne, string Groupe, string GroupeV3, string SourceV2);

/// <summary>
/// Une colonne de cle etrangere de la cible, remplie par traduction : la source rend l'IdV2 de la ligne visee, le moteur ecrit sa cle V3.
/// Une ligne V2 dont la ligne visee n'est pas dans la V3 est REJETEE, avec son motif (la V2 n'a aucune cle etrangere : regles.md § 3).
/// </summary>
/// <param name="SourceV2">Le controle : SELECT de deux colonnes sur la V2, (IdV2 de la ligne, IdV2 de la ligne visee ou NULL).</param>
public sealed record LienImport(string Colonne, string SourceV2)
{
    /// <summary>La table V2 des lignes visees, quand la table visee en reunit plusieurs (sa colonne <c>TableV2</c>) ; <see cref="SelonLaLigne"/> : elle change d'une ligne a l'autre.</summary>
    public string? TableV2Visee { get; init; }

    /// <summary>Chaque ligne dit elle-meme quelle table V2 elle vise (un etablissement est a un dossier OU a un non-inscrit, deux tables V2 reunies dans rcs.Dossier) : la source rend
    /// « TABLE|cle » (<see cref="Conversion.LUnOuLAutre"/>), et non la cle seule.</summary>
    public const string SelonLaLigne = "*";

    internal bool EstSelonLaLigne => TableV2Visee == SelonLaLigne;
}

/// <summary>Une table neuve et le domaine qui la declare.</summary>
public sealed record RegleImport(string Domaine, TableImport Table, string Declaree);

/// <summary>La decouverte des domaines, et ce qui se juge sans base : noms, doublons, controles obligatoires.</summary>
public static class DomainesImport
{
    /// <summary>
    /// Les regles d'import des assemblages (aucun : celui du serveur), dans l'ordre du nom complet de leur classe : toute classe concrete
    /// qui implemente <see cref="IReglesImport"/>.
    /// </summary>
    public static IReadOnlyList<IReglesImport> Decouvrir(params Assembly[] assemblages)
        => [.. (assemblages.Length == 0 ? [typeof(DomainesImport).Assembly] : assemblages)
                .SelectMany(a => a.GetTypes())
                .Where(t => t is { IsClass: true, IsAbstract: false } && typeof(IReglesImport).IsAssignableFrom(t))
                .OrderBy(t => t.FullName, StringComparer.Ordinal)
                .Select(t => (IReglesImport)(Activator.CreateInstance(t, nonPublic: true)
                    ?? throw new InvalidOperationException($"Regles d'import {t.FullName} : impossible de les creer.")))];

    /// <summary>Les tables de toutes les regles, et les fautes de declaration (une par ligne ; vide : rien a redire).</summary>
    public static (IReadOnlyList<RegleImport> Regles, IReadOnlyList<string> Fautes) Lire(IEnumerable<IReglesImport> regles)
    {
        var lues = new List<RegleImport>();
        var fautes = new List<string>();
        foreach (var r in regles)
        {
            var classe = r.GetType().FullName ?? r.GetType().Name;
            var domaine = r.Domaine ?? "";
            if (!System.Text.RegularExpressions.Regex.IsMatch(domaine, "^[a-z]{2,5}$"))
                fautes.Add($"{classe} : domaine « {domaine} » refuse (le schema du domaine, 2 a 5 lettres minuscules : regles.md § 7)");
            foreach (var t in r.Tables)
            {
                var parties = t.Cible.Split('.');
                if (parties.Length != 2 || parties.Any(p => p.Length == 0))
                    fautes.Add($"{classe} : cible « {t.Cible} » refusee (attendu « schema.Table »)");
                else if (!string.Equals(parties[0], domaine, StringComparison.Ordinal))
                    fautes.Add($"{classe} : la cible {t.Cible} n'est pas dans le schema de son domaine « {domaine} » (regles.md R8)");
                if (string.IsNullOrWhiteSpace(t.Source)) fautes.Add($"{classe} : {t.Nom} sans source V2");
                if (string.IsNullOrWhiteSpace(t.Lignes)) fautes.Add($"{classe} : {t.Nom} sans controle du nombre de lignes");
                if (t.Origine is not { } o) fautes.Add($"{classe} : {t.Nom} sans origine V2 (TableImport.Origine) : ses valeurs ne seraient pas controlees");
                else
                {
                    if (o.Cles.Count == 0) fautes.Add($"{classe} : {t.Nom}, origine {o.Table} sans cle V2");
                    foreach (var c in o.Colonnes.Where(c => c.V2.Length == 0 && c.Conversion is null))
                        fautes.Add($"{classe} : {t.Nom}.{c.V3} ne nomme ni colonne V2 ni conversion : d'ou vient sa valeur ?");
                    foreach (var l in t.Liens.Where(l => !o.Colonnes.Any(c => string.Equals(c.V3, l.Colonne, StringComparison.OrdinalIgnoreCase))))
                        fautes.Add($"{classe} : le lien {t.Nom}.{l.Colonne} n'est pas dans l'origine (TableImport.Origine) : il ne serait pas controle ligne a ligne");
                    foreach (var raison in o.Ecartees.Select(e => e.Raison).Concat(o.Reunions.Select(x => x.Raison)).Concat(o.ColonnesEcartees.Select(x => x.Raison)).Where(string.IsNullOrWhiteSpace))
                        fautes.Add($"{classe} : {t.Nom}, une ligne ou une colonne non reprise sans sa raison");
                }
                foreach (var (sorte, colonnes) in new[] { ("somme", t.Sommes.Select(s => s.Colonne)), ("numeros", t.Numeros.Select(n => n.Colonne)),
                                                         ("lien", t.Liens.Select(l => l.Colonne)), ("valeurs", (t.Origine?.Colonnes ?? []).Select(c => c.V3)) })
                    foreach (var d in colonnes.GroupBy(c => c, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1))
                        fautes.Add($"{classe} : {t.Nom}, controle « {sorte} {d.Key} » declare {d.Count()} fois");
                lues.Add(new RegleImport(domaine, t, classe));
            }
        }
        foreach (var d in lues.GroupBy(l => (Cible: l.Table.Cible.ToLowerInvariant(), TableV2: l.Table.TableV2?.ToLowerInvariant())).Where(g => g.Count() > 1))
            fautes.Add($"{d.First().Table.Nom} declaree {d.Count()} fois : {string.Join(", ", d.Select(x => x.Declaree))}");
        foreach (var c in lues.GroupBy(l => l.Table.Cible, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1 && g.Any(x => x.Table.TableV2 is null)))
            fautes.Add($"{c.Key} : plusieurs regles, dont une sans TableV2 (une cible qui reunit plusieurs tables V2 les nomme toutes : regles.md § 8)");
        foreach (var c in lues.Where(l => l.Table.ReprendIdentifiant).GroupBy(l => l.Table.Cible, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1))
            fautes.Add($"{c.Key} : {string.Join(" et ", c.Select(x => x.Table.TableV2))} y reprennent toutes deux leur identifiant V2, qui se chevauchent : une seule le garde, " +
                       "les autres recoivent un identifiant neuf (regles.md § 8)");
        return (lues, fautes);
    }
}
