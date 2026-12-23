using System.Data;
using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Base;

namespace RigV3.Outils.Copie;

/// <summary>Ce que demande le complement d'une copie deja faite (<see cref="CopieV2.ChercherComplementAsync"/>).</summary>
public sealed record OptionsComplement
{
    /// <summary>La base V2 source, la meme que celle de la copie. Lue en lecture seule.</summary>
    public required string Source { get; init; }
    /// <summary>Hors de ce poste : le nom de la base source, donne comme accord pour CETTE base.</summary>
    public string? Accord { get; init; }
    /// <summary>La copie en place, sur ce poste. LUE seulement : rien n'y est ecrit ici.</summary>
    public required string Copie { get; init; }
    /// <summary>La base d'attente, sur ce poste, absente ou vide : les lignes qui manquent a la copie y sont ecrites.</summary>
    public required string Attente { get; init; }
    public required ElargissementCopie Elargir { get; init; }
    /// <summary>Les cas et les liens d'<see cref="Elargir"/> (leur reference) que la copie a deja recus : un cas n'est pas rejoue, un lien ne vaut que
    /// pour les lignes ajoutees. Une grappe se rejoue toujours : ses racines changent avec ce que la copie contient.</summary>
    public IReadOnlySet<object> DejaRecus { get; init; } = new HashSet<object>();
    /// <summary>Par grappe (son nom), des racines de plus que celles lues dans la copie : celles qu'une base faite depuis elle a en plus.</summary>
    public IReadOnlyDictionary<string, IReadOnlyCollection<object>> RacinesEnPlus { get; init; } = new Dictionary<string, IReadOnlyCollection<object>>();
    public int TailleLot { get; init; } = 5000;
    public TextWriter? Journal { get; init; }
}

/// <summary>
/// LE COMPLEMENT D'UNE COPIE DEJA FAITE : les lignes que son elargissement demande aujourd'hui et qu'elle n'a pas, sans la refaire.
///
///  1. La copie en place est notee ligne a ligne dans la fermeture (Fermeture.cs) en ne relisant que ses cles et ses liens : ce qu'elle a
///     n'est jamais reecrit.
///  2. Les cas, les liens enfants, les grappes et les parents manquants se lisent dans la source comme a la premiere copie, et s'ecrivent
///     dans une BASE D'ATTENTE de meme forme : la copie elle-meme n'est pas touchee. L'appelant les y fait entrer (Outils\Repetition,
///     CompleterCopie.cs), dans une transaction.
///
/// LA COPIE EST UNE PHOTO. La source a vecu depuis : elle a donne a des lignes neuves les identifiants que la copie, et la base faite
/// depuis elle, donnent de leur cote aux leurs. Un cas et un lien enfant ne prennent donc que les lignes nees avant la photo (identite au
/// plus egale a la derniere de la copie) ; seul un parent qu'une telle ligne exige peut etre plus recent. Deux passages rendent ainsi la
/// meme chose, meme si la source a recu des lignes entre les deux. La derniere identite de la photo est celle de la table, ou la propriete
/// <see cref="ProprietePhoto"/> posee par l'appelant quand un parent plus recent l'a fait avancer.
/// </summary>
public static partial class CopieV2
{
    /// <summary>La propriete etendue d'une table de la copie : sa derniere identite le jour de la photo.</summary>
    public const string ProprietePhoto = "rigv3_photo_identite";

    public static async Task<Rapport> ChercherComplementAsync(OptionsComplement o, CancellationToken ct = default)
    {
        BaseJetable.ExigerServeurLocal(o.Copie);
        BaseJetable.ExigerServeurLocal(o.Attente);
        var source = PorteSource.Verifier(o.Source, o.Accord);
        var attente = new SqlConnectionStringBuilder(o.Attente);
        var rapport = new Rapport
        {
            Source = $"{source.DataSource} / {source.InitialCatalog}", Copie = $"{attente.DataSource} / {attente.InitialCatalog}",
            Debut = DateTime.Now, Accord = PorteSource.EstSurCePoste(o.Source) ? null : o.Accord,
        };
        var journal = o.Journal ?? TextWriter.Null;

        await using var src = await PorteSource.OuvrirAsync(o.Source, o.Accord, ct);
        await using var copie = await PorteSource.OuvrirAsync(o.Copie, null, ct);
        var schema = await SchemaSource.LireAsync(src, ct);
        var enPlace = await SchemaSource.LireAsync(copie, ct);
        GarderLaFormeDe(schema, enPlace, rapport);

        await CreerBaseAsync(attente, schema.Collation, ct);
        await using var cn = new SqlConnection(attente.ConnectionString);
        await cn.OpenAsync(ct);
        foreach (var s in schema.Tables.Select(t => t.Schema).Distinct(StringComparer.OrdinalIgnoreCase).Where(s => !s.Equals("dbo", StringComparison.OrdinalIgnoreCase)))
            await ExecuterAsync(cn, $"EXEC(N'CREATE SCHEMA {Ddl.Q(s).Replace("'", "''")}');", ct);
        // Une table d'attente ne se cree qu'a sa premiere ligne (860 tables, une centaine servent) ; celles que lit une grappe, tout de suite.
        var enCopie = schema.Tables.ToDictionary(t => t.Id, t => TableEnCopie.Preparer(t));
        foreach (var (t, e) in schema.Tables.Select(t => (t, enCopie[t.Id])))
        {
            e.Creer = async () =>
            {
                await ExecuterAsync(cn, Ddl.CreerTable(t), ct);
                // La cle a part des lignes (type 2, NONCLUSTERED) : rien a trier a l'ecriture, quel que soit le type de la cle (EcrireAsync, Copie.cs).
                foreach (var i in schema.Index.Where(i => i.Table == t.Id && i.Primaire)) await ExecuterAsync(cn, Ddl.CreerIndex(t, i with { Type = 2 }), ct);
            };
            if (o.Elargir.Grappes.Any(g => g.Racines.Contains(t.Libelle, StringComparison.OrdinalIgnoreCase)))
            {
                await e.Creer();
                e.Creer = null;
            }
        }
        journal.WriteLine($"formes lues : {schema.Tables.Count} tables ({(DateTime.Now - rapport.Debut).TotalSeconds:0.0} s)");

        // 1. Ce que la copie a deja.
        var fermeture = new FermetureSurLesCles(schema, enCopie.ToDictionary(e => e.Key, e => e.Value.Colonnes),
                                                LiensNommes(schema, rapport, o.Elargir.LiensNonDeclares, "non declare"), LiensNommes(schema, rapport, o.Elargir.Enfants, "enfant"));
        long notees = 0;
        foreach (var t in schema.Tables)
        {
            var rangs = fermeture.RangsNotes(t.Id);
            if (rangs.Length == 0) continue;
            var colonnes = enCopie[t.Id].Colonnes;
            await using var lecteur = await copie.LireAsync($"SELECT {string.Join(", ", rangs.Select(r => Ddl.Q(colonnes[r].Nom)))} FROM {t.Complet}", ct);
            while (lecteur.Read())
            {
                var valeurs = new object[colonnes.Count];
                for (var i = 0; i < rangs.Length; i++) valeurs[rangs[i]] = lecteur.GetValue(i);
                fermeture.Noter(t.Id, valeurs);
                notees++;
            }
        }
        // La copie est deja fermee sur ses cles, et sur les liens deja recus : leurs lignes ne se redemandent pas. Le reste vaut pour toutes ses lignes.
        var recus = o.Elargir.LiensNonDeclares.Where(o.DejaRecus.Contains).Select(l => $"non declare {l}").Concat(o.Elargir.Enfants.Where(o.DejaRecus.Contains).Select(l => $"enfant {l}")).ToHashSet();
        foreach (var l in fermeture.Liens.Where(l => schema.Cles.Contains(l.Cle) || recus.Contains(l.Cle.Nom))) fermeture.AManquer(l);
        foreach (var l in fermeture.LiensEnfants.Where(l => recus.Contains(l.Cle.Nom))) fermeture.EnfantsAChercher(l);
        journal.WriteLine($"copie en place : {notees} lignes de {schema.Tables.Count} tables deja la ({(DateTime.Now - rapport.Debut).TotalSeconds:0.0} s)");

        // 2. Ce qui lui manque, dans la base d'attente.
        var bornes = await BornesAsync(copie, ct);
        var elargir = o.Elargir with { Cas = [.. o.Elargir.Cas.Where(c => !o.DejaRecus.Contains(c))] };
        await FermerAsync(src, cn, fermeture, enCopie, schema, elargir, o.TailleLot, rapport, journal, ct,
            async (g, c) =>
            {
                var chaineCopie = new SqlConnectionStringBuilder(o.Copie);
                await using var lecture = new SqlConnection(chaineCopie.ConnectionString);
                await lecture.OpenAsync(c);
                return [.. await RacinesAsync(lecture, g, c), .. await RacinesAsync(cn, g, c), .. o.RacinesEnPlus.GetValueOrDefault(g.Nom) ?? []];
            },
            photo: t => bornes.TryGetValue(t.Libelle, out var b) ? $" AND {Ddl.Q(b.Colonne)} <= {b.Derniere.ToString(CultureInfo.InvariantCulture)}" : "");
        foreach (var t in schema.Tables.Where(t => enCopie[t.Id].Lignes > 0)) rapport.Volumes.Add((t.Libelle, enCopie[t.Id].Lignes));
        rapport.RequetesSource = src.Requetes;
        rapport.Fin = DateTime.Now;
        return rapport;
    }

    /// <summary>Les racines d'une grappe (<see cref="GrappeCopie.Racines"/>) dans une base de la forme de la copie.</summary>
    public static async Task<IReadOnlyCollection<object>> RacinesAsync(SqlConnection cn, GrappeCopie g, CancellationToken ct)
    {
        var racines = new HashSet<object>();
        await using var cmd = new SqlCommand(g.Racines, cn) { CommandTimeout = 0 };
        await using var l = await cmd.ExecuteReaderAsync(ct);
        while (await l.ReadAsync(ct)) if (!l.IsDBNull(0)) racines.Add(l.GetValue(0));
        return racines;
    }

    /// <summary>La source peut avoir change de forme depuis la copie (une table, une colonne de plus) : seul ce que la copie a se complete.</summary>
    private static void GarderLaFormeDe(SchemaSource source, SchemaSource copie, Rapport rapport)
    {
        var enPlace = copie.Tables.ToDictionary(t => t.Libelle, StringComparer.OrdinalIgnoreCase);
        foreach (var t in source.Tables.Where(t => !enPlace.ContainsKey(t.Libelle)).ToList())
        {
            rapport.Ignores.Add($"table {t.Libelle} : absente de la copie en place, non completee");
            source.Tables.Remove(t);
        }
        foreach (var t in source.Tables)
            foreach (var c in t.Colonnes.Where(c => !enPlace[t.Libelle].Colonnes.Any(x => string.Equals(x.Nom, c.Nom, StringComparison.OrdinalIgnoreCase))).ToList())
            {
                rapport.Ignores.Add($"colonne {t.Libelle}.{c.Nom} : absente de la copie en place, non completee");
                t.Colonnes.Remove(c);
            }
    }

    /// <summary>Par table de la copie qui a une identite : sa colonne et sa derniere valeur le jour de la photo.</summary>
    private static async Task<Dictionary<string, (string Colonne, decimal Derniere)>> BornesAsync(PorteSource copie, CancellationToken ct)
        => (await copie.LignesAsync(
                "SELECT SCHEMA_NAME(t.schema_id) + '.' + t.name, ic.name, CONVERT(decimal(38,0), ISNULL(p.value, ic.last_value)) " +
                "FROM sys.identity_columns ic JOIN sys.tables t ON t.object_id = ic.object_id " +
                $"LEFT JOIN sys.extended_properties p ON p.class = 1 AND p.major_id = t.object_id AND p.minor_id = 0 AND p.name = N'{ProprietePhoto}' " +
                "WHERE t.is_ms_shipped = 0", ct))
            .Where(l => l[2] is not null)
            .ToDictionary(l => (string)l[0]!, l => ((string)l[1]!, (decimal)l[2]!), StringComparer.OrdinalIgnoreCase);
}
