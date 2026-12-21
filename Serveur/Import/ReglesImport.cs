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
/// de la ligne VISEE : le moteur la traduit en cle V3 par l'IdV2 de la table visee (sa cle etrangere dans la base V3).
///
/// Ce qui doit etre egal a la V2 (le CONTROLE DES ECARTS, regles.md R9 et R10), chaque fois par un SELECT sur la V2 ecrit A PART de
/// <see cref="Source"/> (une erreur de la source ne se controle pas avec elle-meme) :
///  - <see cref="Lignes"/> : le nombre de lignes V2 que la cible doit porter (SELECT COUNT(*)...) ; obligatoire ;
///  - <see cref="Sommes"/> : la somme de chaque montant (toute colonne decimal(19,4) de la cible doit en avoir une, sinon refus) ;
///  - <see cref="Numeros"/> : l'ensemble des numeros legaux (RCS, gestion, facture...), compares tels quels, caractere pour caractere ;
///  - <see cref="Liens"/> : les paires (IdV2 de la ligne, IdV2 de la ligne visee), relues dans la V3 par sa cle etrangere.
/// Cote V3, le moteur ne compte que les lignes importees (<c>IdV2 IS NOT NULL</c>, et <c>TableV2</c> s'il y a lieu).
/// </summary>
/// <param name="Cible">La table neuve, schema compris : « ref.FormeJuridique ». Son schema est le <see cref="IReglesImport.Domaine"/>.</param>
public sealed record TableImport(string Cible, string Source, string Lignes)
{
    /// <summary>La table V2 d'origine, quand la cible en reunit plusieurs (regles.md § 8 : colonne <c>TableV2</c>, ecrite par le moteur ;
    /// une regle par table V2, meme cible).</summary>
    public string? TableV2 { get; init; }

    /// <summary>Somme de chaque montant : (colonne de la cible, SELECT d'une valeur sur la V2).</summary>
    public IReadOnlyList<ControleColonne> Sommes { get; init; } = [];

    /// <summary>Numeros legaux : (colonne de la cible, SELECT d'une colonne sur la V2, une ligne par numero).</summary>
    public IReadOnlyList<ControleColonne> Numeros { get; init; } = [];

    /// <summary>Liens : (colonne de cle etrangere de la cible, SELECT de deux colonnes sur la V2 : IdV2 de la ligne, IdV2 de la ligne visee).</summary>
    public IReadOnlyList<LienImport> Liens { get; init; } = [];

    /// <summary>
    /// Jours (le jour d'une audience, d'un jugement, d'un evenement) : (colonne de date de la cible, SELECT de deux colonnes sur la V2 : IdV2
    /// de la ligne, sa date). Chaque ligne est relue : la date V3 doit etre celle de la V2, au jour pres et SANS heure perdue -- une date V2
    /// qui porte une heure ne se compare egale qu'a un instant V3 qui la garde (datetime2), jamais a un jour (date) qui l'aurait tronquee.
    /// </summary>
    public IReadOnlyList<ControleColonne> Jours { get; init; } = [];

    /// <summary>Le nom de la regle dans les messages : la cible, et sa table V2 s'il y en a plusieurs.</summary>
    public string Nom => TableV2 is null ? Cible : $"{Cible} ({TableV2})";
}

/// <summary>Un controle sur une colonne de la cible : <paramref name="SourceV2"/> rend ce que la V2 dit qu'elle doit porter.</summary>
public sealed record ControleColonne(string Colonne, string SourceV2);

/// <summary>
/// Une colonne de cle etrangere de la cible, remplie par traduction : la source rend l'IdV2 de la ligne visee, le moteur ecrit sa cle V3.
/// Une ligne V2 dont la ligne visee n'est pas dans la V3 est REJETEE, avec son motif (la V2 n'a aucune cle etrangere : regles.md § 3).
/// </summary>
/// <param name="SourceV2">Le controle : SELECT de deux colonnes sur la V2, (IdV2 de la ligne, IdV2 de la ligne visee ou NULL).</param>
public sealed record LienImport(string Colonne, string SourceV2)
{
    /// <summary>La table V2 des lignes visees, quand la table visee en reunit plusieurs (sa colonne <c>TableV2</c>).</summary>
    public string? TableV2Visee { get; init; }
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
                foreach (var (sorte, colonnes) in new[] { ("somme", t.Sommes.Select(s => s.Colonne)), ("numeros", t.Numeros.Select(n => n.Colonne)),
                                                         ("lien", t.Liens.Select(l => l.Colonne)), ("jours", t.Jours.Select(j => j.Colonne)) })
                    foreach (var d in colonnes.GroupBy(c => c, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1))
                        fautes.Add($"{classe} : {t.Nom}, controle « {sorte} {d.Key} » declare {d.Count()} fois");
                lues.Add(new RegleImport(domaine, t, classe));
            }
        }
        foreach (var d in lues.GroupBy(l => (Cible: l.Table.Cible.ToLowerInvariant(), TableV2: l.Table.TableV2?.ToLowerInvariant())).Where(g => g.Count() > 1))
            fautes.Add($"{d.First().Table.Nom} declaree {d.Count()} fois : {string.Join(", ", d.Select(x => x.Declaree))}");
        foreach (var c in lues.GroupBy(l => l.Table.Cible, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1 && g.Any(x => x.Table.TableV2 is null)))
            fautes.Add($"{c.Key} : plusieurs regles, dont une sans TableV2 (une cible qui reunit plusieurs tables V2 les nomme toutes : regles.md § 8)");
        return (lues, fautes);
    }
}
