using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using RigV3.Base;
using RigV3.Outils.Copie;
using RigV3.Serveur.Import;
using RigV3.Serveur.Recopie;
using CatalogueV2 = RigV3.Serveur.Recopie.CatalogueV2;

namespace RigV3.Repetition;

/// <summary>Ce que demande le complement des deux bases en place (<see cref="CompleterCopie.CompleterAsync"/>).</summary>
public sealed record OptionsCompleter
{
    /// <summary>La base V2 d'ou la copie a ete faite (SELECT seul).</summary>
    public required string Source { get; init; }
    /// <summary>Une source hors de ce poste : son nom de base, l'accord donne pour CETTE base.</summary>
    public string? Accord { get; init; }
    /// <summary>La copie en place (tables de RIG v2), et la base V3 faite depuis elle : sur ce poste, meme serveur.</summary>
    public required string Copie { get; init; }
    public required string BaseV3 { get; init; }
    public required ElargissementCopie Elargir { get; init; }
    /// <summary>Tout chercher, meme ce que la copie a deja recu (la preuve qu'un second passage n'ajoute rien).</summary>
    public bool Forcer { get; init; }
    /// <summary>Tout jouer, controles compris, puis annuler : aucune ligne ne change, aucune sauvegarde n'est prise. Restent la borne de la photo
    /// et l'avance des compteurs d'identite, que SQL Server n'annule pas.</summary>
    public bool Essai { get; init; }
    public TextWriter? Sortie { get; init; }
}

/// <param name="Copie">Lignes ajoutees a la copie.</param>
/// <param name="V3">Lignes ajoutees a la base V3 ; 0 pour une table que porte une reprise du transfert (comptes, reglages, compteurs).</param>
/// <param name="Refusees">Lignes de la copie que la base V3 n'a pas : l'application a donne leur identifiant a une autre ligne.</param>
public sealed record LigneComplement(string Table, long Copie, long V3, long Refusees);

public sealed record BilanComplement(IReadOnlyList<LigneComplement> Tables, IReadOnlyList<string> Notes, long DureeMs, long DureeEcritureMs)
{
    public long Copie => Tables.Sum(t => t.Copie);
    public long V3 => Tables.Sum(t => t.V3);
    public long Refusees => Tables.Sum(t => t.Refusees);
}

/// <summary>
/// COMPLETER LES DEUX BASES DE DEVELOPPEMENT SANS LES REFAIRE (lot 2 du plan-000b8029, 17/12/2026). Refaire la copie coute ses preferences a
/// chaque agent (soc.Preference : onglets, grille, theme) et son serveur a chaque fil ; ici des lignes s'AJOUTENT, aucune n'est modifiee
/// ni supprimee, et un second passage n'ajoute rien.
///
///  1. Ce qui manque a la copie se lit dans la source et s'ecrit dans une base d'attente (CopieV2.ChercherComplementAsync). Les racines d'une
///     grappe se lisent aussi dans la base V3 : une demande creee dans l'application attend sur un dossier de la copie.
///  2. LES IDENTIFIANTS PRIS. La base V3 cree ses lignes a la suite des siennes : elle a donne a ses demandes des numeros que la source a,
///     depuis, donnes a d'autres. Une ligne dont l'identifiant est pris entre dans la copie, pas dans la base V3 ; elle y est notee comme un
///     rejet du transfert (rec.Rejet). Une ligne qui la vise entre avec ce lien vide, note dans rec.LienCasse (« sans equivalent dans la V3 ») :
///     garde, il la rattacherait a la ligne d'un autre. Si ce lien est obligatoire, elle est rejetee aussi. L'application cree ses dossiers, ses depots et
///     ses adresses dans les tables du modele neuf (rcs.Dossier...), que les tables encore en v2 visent par le numero V2 : un numero donne la-bas a une ligne
///     de l'application est pris de meme (lot 25 du plan-ed72ac5b, 23/12/2026) ; la ligne V2, elle, y entre sous un numero neuf (Serveur/Import/LignesEnPlace.cs).
///  3. Une sauvegarde des deux bases (BACKUP DATABASE, dossier de sauvegarde du serveur), des qu'il y a une ligne a ajouter ; jamais d'une base
///     jetable (BaseJetable.Prefixe : le jeu propre a une copie de travail), qui se refait : 42 Go de ces sauvegardes le 02/01/2027, 2,6 Go par jeu.
///  4. Une seule transaction sur les deux bases (meme serveur) : les lignes dans la copie, sans ses declencheurs, puis ses cles et
///     contraintes verifiees de nouveau ; puis dans la base V3, avec les regles du transfert (v2.X telle quelle, ou la fiche colonne par
///     colonne, traductions et correspondance comprises : CopieTelleQuelle.cs). Avant de valider, chaque table touchee est relue : les
///     lignes d'avant y sont toutes, inchangees (nombre et empreinte). Un ecart, un echec annule tout.
/// Une table que porte une reprise du transfert (comptes, reglages, compteurs) n'est completee que dans la copie : la reprise ne se rejoue pas.
/// </summary>
public static class CompleterCopie
{
    private const string Refus = "rigv3_refus";
    private const string PrefixeEmpreinte = "rigv3_elargissement_";

    /// <summary>L'empreinte de chaque element de l'elargissement (cas, lien, grappe) : elle change avec lui, et avec lui seul.</summary>
    private static Dictionary<object, string> Empreintes(ElargissementCopie e)
    {
        static string Empreinte<T>(T element) => Convert.ToHexString(SHA256.HashData([.. JsonSerializer.SerializeToUtf8Bytes(typeof(T).Name), .. JsonSerializer.SerializeToUtf8Bytes(element)]))[..24].ToLowerInvariant();
        var empreintes = new Dictionary<object, string>(ReferenceEqualityComparer.Instance);
        foreach (var l in e.LiensNonDeclares) empreintes[l] = "nd_" + Empreinte(l);   // le meme lien peut etre non declare (vers le parent) ou enfant
        foreach (var l in e.Enfants) empreintes[l] = "e_" + Empreinte(l);
        foreach (var c in e.Cas) empreintes[c] = "c_" + Empreinte(c);
        foreach (var g in e.Grappes) empreintes[g] = "g_" + Empreinte(g);
        return empreintes;
    }

    /// <summary>Les elements de l'elargissement que la copie n'a pas encore recus ; vide : il n'y a rien a chercher.</summary>
    public static async Task<IReadOnlySet<object>> NonRecusAsync(string copie, ElargissementCopie elargir, CancellationToken ct)
    {
        await using var cn = new SqlConnection(copie);
        await cn.OpenAsync(ct);
        var notees = (await LignesAsync(cn, "SELECT name FROM sys.extended_properties WHERE class = 0", ct)).Select(l => (string)l[0]).ToHashSet(StringComparer.Ordinal);
        return Empreintes(elargir).Where(e => !notees.Contains(PrefixeEmpreinte + e.Value)).Select(e => e.Key).ToHashSet(ReferenceEqualityComparer.Instance);
    }

    /// <summary>Note dans la copie qu'elle a recu cet elargissement (une copie neuve l'a par construction).</summary>
    public static async Task NoterAsync(string copie, ElargissementCopie elargir, CancellationToken ct)
    {
        BaseJetable.ExigerServeurLocal(copie);
        await using var cn = new SqlConnection(copie);
        await cn.OpenAsync(ct);
        await NoterAsync(cn, null, elargir, ct);
    }

    private static async Task NoterAsync(SqlConnection cn, SqlTransaction? tx, ElargissementCopie elargir, CancellationToken ct)
    {
        foreach (var empreinte in Empreintes(elargir).Values)
        {
            await using var cmd = new SqlCommand("IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE class = 0 AND name = @n) " +
                                                 "EXEC sys.sp_addextendedproperty @name = @n, @value = @v;", cn, tx);
            cmd.Parameters.AddWithValue("@n", PrefixeEmpreinte + empreinte);
            cmd.Parameters.AddWithValue("@v", DateTime.Now.ToString("s"));
            await cmd.ExecuteNonQueryAsync(ct);
        }
    }

    /// <summary>Une table a completer : sa forme dans la copie, sa regle de transfert, sa table V3 (null : portee par une reprise, ou non reprise).</summary>
    private sealed record Table(TableV2 V2, RegleTable Regle, string? V3, bool IdentiteV3)
    {
        public string Attente(string attente) => $"{Sql.Q(attente)}.{V2.NomSql}";
        /// <summary>Le nom V3 d'une colonne de la copie ; null : la fiche ne la reprend pas.</summary>
        public string? NomV3(string colonne)
            => Regle.Cible is not { } c ? colonne
             : string.Equals(colonne, V2.ClePrimaire[0], StringComparison.OrdinalIgnoreCase) ? c.CleV3
             : c.Colonnes.FirstOrDefault(m => string.Equals(m.V2, colonne, StringComparison.OrdinalIgnoreCase))?.V3;
    }

    /// <summary>Complete les deux bases ; null : la copie a deja recu tout l'elargissement. Deux appels a la fois (deux fils qui lancent
    /// donnees-dev.ps1) : le second attend le premier, puis n'a plus rien a faire.</summary>
    public static async Task<BilanComplement?> CompleterAsync(OptionsCompleter o, CancellationToken ct = default)
    {
        BaseJetable.ExigerServeurLocal(o.Copie);
        BaseJetable.ExigerServeurLocal(o.BaseV3);
        var (copie, v3) = (new SqlConnectionStringBuilder(o.Copie), new SqlConnectionStringBuilder(o.BaseV3));
        if (!string.Equals(copie.DataSource, v3.DataSource, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("la copie et la base V3 ne sont pas sur le meme serveur : une seule transaction ne les couvre pas");
        var chrono = Stopwatch.StartNew();
        void Noter(string ligne) => o.Sortie?.WriteLine($"{DateTime.Now:HH:mm:ss} {ligne}");

        // Un verrou de session, hors du pool : un processus mort le rend.
        await using var verrou = new SqlConnection(new SqlConnectionStringBuilder(o.Copie) { Pooling = false }.ConnectionString);
        await verrou.OpenAsync(ct);
        if (Convert.ToInt32(await ValeurAsync(verrou, null, "DECLARE @r int; EXEC @r = sp_getapplock @Resource = N'rigv3-completer', @LockMode = 'Exclusive', @LockOwner = 'Session', " +
                                                            "@LockTimeout = 1800000; SELECT @r;", ct)) < 0)
            throw new InvalidOperationException("un autre complement de la copie tourne depuis plus de 30 minutes");
        var nonRecus = await NonRecusAsync(o.Copie, o.Elargir, ct);
        if (!o.Forcer && nonRecus.Count == 0) return null;

        var enPlus = new Dictionary<string, IReadOnlyCollection<object>>();
        await using (var lecture = new SqlConnection(o.BaseV3))
        {
            await lecture.OpenAsync(ct);
            // Les tables copiees telles quelles ont le meme nom et les memes colonnes dans v2 : une grappe ne cherche ses racines que dans elles.
            foreach (var g in o.Elargir.Grappes)
                enPlus[g.Nom] = await CopieV2.RacinesAsync(lecture, g with { Racines = g.Racines.Replace("dbo.", "v2.", StringComparison.OrdinalIgnoreCase) }, ct);
        }

        // Sous le verrou, une base d'attente deja la est le reste d'un passage tue en route.
        var attente = new SqlConnectionStringBuilder(o.Copie) { InitialCatalog = $"{copie.InitialCatalog}_attente" };
        await Repetition.SupprimerAsync(attente.ConnectionString);
        try
        {
            var lu = await CopieV2.ChercherComplementAsync(new OptionsComplement
            {
                Source = o.Source, Accord = o.Accord, Copie = o.Copie, Attente = attente.ConnectionString, Elargir = o.Elargir, RacinesEnPlus = enPlus, Journal = o.Sortie,
                DejaRecus = o.Forcer ? new HashSet<object>() : Empreintes(o.Elargir).Keys.Where(e => !nonRecus.Contains(e)).ToHashSet(ReferenceEqualityComparer.Instance),
            }, ct);
            Noter($"{lu.Volumes.Sum(v => v.Lignes)} lignes de {lu.Volumes.Count} tables manquent a la copie ({lu.RequetesSource} lectures de {lu.Source}, {(lu.Fin - lu.Debut).TotalSeconds:0} s)");

            // SqlClient borne la fin d'une transaction (Commit, Rollback) par ConnectTimeout. fix-ok: cause mesuree le 17/12/2026, un essai de 71 000 lignes
            // s'est arrete sur « le delai d'execution a expire » a son annulation, que le serveur finissait en plus de 30 s.
            await using var cn = new SqlConnection(new SqlConnectionStringBuilder(o.Copie) { Pooling = false, ConnectTimeout = 1800 }.ConnectionString);
            await cn.OpenAsync(ct);
            var catalogue = await CatalogueV2.LireAsync(cn, ct);
            var regles = ReglesProvisoires.Completer(ReglesTransfert.Decouvrir().Regles, catalogue).ToDictionary(r => r.Table, StringComparer.OrdinalIgnoreCase);
            var tables = new List<Table>();
            foreach (var (libelle, _) in lu.Volumes)
            {
                var t = catalogue.Tables[libelle.StartsWith("dbo.", StringComparison.OrdinalIgnoreCase) ? libelle[4..] : libelle];
                var regle = regles[t.Nom];
                // Portee par une reprise ou non reprise (table morte) : la copie seule recoit ses lignes, la V3 n'a pas sa table.
                var cible = regle.Sorte != SorteRegle.TelleQuelle ? null : $"{Sql.Q(v3.InitialCatalog)}.{regle.Cible?.NomSql ?? CopieTelleQuelle.NomV3(t)}";
                if (cible is not null && await ValeurAsync(cn, null, $"SELECT OBJECT_ID({Sql.Texte(cible)});", ct) is null)
                    throw new InvalidOperationException($"{t.Nom} : sa table {cible} n'existe pas dans la base V3");
                tables.Add(new Table(t, regle, cible, cible is not null && await ValeurAsync(cn, null,
                    $"SELECT COUNT(*) FROM {Sql.Q(v3.InitialCatalog)}.sys.identity_columns WHERE object_id = OBJECT_ID({Sql.Texte(cible)});", ct) is > 0));
            }
            await ExecuterAsync(cn, null, string.Concat(tables.Select(t => $"ALTER TABLE {t.Attente(attente.InitialCatalog)} ADD {Refus} nvarchar(300) NULL; ")), ct);
            var parNom = tables.ToDictionary(t => t.V2.Nom, StringComparer.OrdinalIgnoreCase);
            foreach (var l in o.Elargir.LiensNonDeclares)
                if (parNom.TryGetValue(l.Enfant, out var enfant) && catalogue.Tables.ContainsKey(l.Parent))
                    enfant.V2.Cles.Add(new CleEtrangereV2($"non declaree {l}", l.Enfant, l.Parent, l.ColonnesEnfant, l.ColonnesParent, false, false));
            if (tables.Count > 0 && !o.Essai)
                foreach (var nom in new[] { copie.InitialCatalog, v3.InitialCatalog }.Where(n => !n.StartsWith(BaseJetable.Prefixe, StringComparison.OrdinalIgnoreCase))) Noter($"sauvegarde de {nom} : {await SauvegarderAsync(cn, nom, ct)}");

            var ecriture = Stopwatch.StartNew();
            var bilan = await EcrireAsync(cn, catalogue, tables, attente.InitialCatalog, v3.InitialCatalog, copie.InitialCatalog, o.Essai ? null : o.Elargir, Noter, ct);
            if (o.Essai) Noter("ESSAI : tout a ete joue puis annule, aucune ligne des deux bases n'a change");
            return new BilanComplement(bilan, lu.Ignores, chrono.ElapsedMilliseconds, ecriture.ElapsedMilliseconds);
        }
        finally { await Repetition.SupprimerAsync(attente.ConnectionString); }
    }

    /// <summary>Sauvegarde une base avant de la completer ; une seule generation par base : la suivante la remplace. Rend son fichier.</summary>
    private static async Task<string> SauvegarderAsync(SqlConnection cn, string nom, CancellationToken ct)
    {
        var fichier = $"{nom}_avant_complement.bak";
        await ExecuterAsync(cn, null, $"BACKUP DATABASE {Sql.Q(nom)} TO DISK = {Sql.Texte(fichier)} WITH COPY_ONLY, COMPRESSION, INIT, CHECKSUM; " +
                                      $"RESTORE VERIFYONLY FROM DISK = {Sql.Texte(fichier)} WITH CHECKSUM;", ct);
        return $"{await ValeurAsync(cn, null, "SELECT CONVERT(nvarchar(400), SERVERPROPERTY('InstanceDefaultBackupPath'));", ct)}/{fichier} (relue)";
    }

    /// <summary>« La ligne c vise, par ce lien, une ligne que la base V3 a rejetee » (rec.Rejet), de ce passage ou d'un precedent ; ou dont l'application a donne
    /// le numero a une ligne a elle dans la table neuve (<paramref name="neuves"/>).</summary>
    private static string ViseUnRejet(CatalogueV2 catalogue, CleEtrangereV2 lien, ILookup<string, string> neuves, string v3, string copie)
    {
        var visee = catalogue.Tables[lien.TableVisee];
        var rejet = $"EXISTS (SELECT 1 FROM {Sql.Q(copie)}.{visee.NomSql} AS p JOIN {Sql.Q(v3)}.rec.Rejet AS r ON r.BaseV2 = {Sql.Texte(copie)} AND r.TableV2 = {Sql.Texte(visee.Nom)} " +
               $"AND r.IdV2 = ({Sql.Identifiant("p", visee.ClePrimaire.Select(visee.Colonne))}) COLLATE DATABASE_DEFAULT WHERE {string.Join(" AND ", lien.Colonnes.Zip(lien.ColonnesVisees, (c, v) => $"p.{Sql.Q(v)} = c.{Sql.Q(c)}"))})";
        // Seul un lien vers la cle porte un numero de ligne : une facture vise sa demande par son NUMERO (« D2430901066 »).
        var pris = lien.Colonnes.Count != 1 || !lien.ColonnesVisees.SequenceEqual(visee.ClePrimaire, StringComparer.OrdinalIgnoreCase) ? [] : neuves[visee.Nom].Select(n => $"EXISTS (SELECT 1 FROM {Sql.Q(v3)}.{n} AS n WHERE n.Id = c.{Sql.Q(lien.Colonnes[0])} AND n.IdV2 IS NULL)");
        return $"({string.Join(" OR ", pris.Prepend(rejet))})";
    }

    /// <summary>Par table V2, les tables neuves de cette base V3 ou ses lignes gardent leur numero.</summary>
    private static async Task<ILookup<string, string>> NeuvesAsync(SqlConnection cn, string v3, CancellationToken ct)
    {
        var neuves = new List<(string V2, string V3)>();
        foreach (var r in DomainesImport.Lire(DomainesImport.Decouvrir()).Regles.Select(r => r.Table).Where(t => t.Origine is { } o && o.Colonnes.Any(c => c.V3 == "Id")))
            if (await ValeurAsync(cn, null, $"SELECT OBJECT_ID({Sql.Texte($"{Sql.Q(v3)}.{r.Cible}")});", ct) is not null) neuves.Add((r.Origine!.Table, r.Cible));
        return neuves.ToLookup(n => n.V2, n => n.V3, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Les liens d'une table vers une ligne qui peut etre rejetee (sa table a une cle primaire) ; obligatoire : aucune de ses colonnes n'accepte le vide.</summary>
    private static IEnumerable<(CleEtrangereV2 Lien, bool Obligatoire)> Liens(CatalogueV2 catalogue, Table t)
        => t.V2.Cles.Where(k => catalogue.Tables[k.TableVisee].ClePrimaire.Count > 0).Select(k => (k, k.Colonnes.All(c => !t.V2.Colonne(c).AccepteNull)));

    /// <summary>Rejette de la base V3 les lignes d'attente dont l'identifiant y est pris, puis de proche en proche celles dont un lien obligatoire vise un rejet.</summary>
    private static async Task RejeterAsync(SqlConnection cn, SqlTransaction tx, CatalogueV2 catalogue, IReadOnlyList<Table> tables, ILookup<string, string> neuves, string attente, string v3, string copie, int transfert, CancellationToken ct)
    {
        async Task<int> NoterLesRejetsAsync(Table t, string condition, string motif)
        {
            var n = await ExecuterAsync(cn, tx, $"UPDATE c SET {Refus} = {Sql.Texte(motif)} FROM {t.Attente(attente)} AS c WHERE c.{Refus} IS NULL AND {condition};", ct);
            var identifiant = Sql.Identifiant("c", t.V2.ClePrimaire.Select(t.V2.Colonne));
            if (n > 0)
                await ExecuterAsync(cn, tx, $"INSERT INTO {Sql.Q(v3)}.rec.Rejet (IdTransfert, BaseV2, TableV2, IdV2, Motif, Regle) SELECT {transfert}, {Sql.Texte(copie)}, {Sql.Texte(t.V2.Nom)}, " +
                    $"{identifiant}, c.{Refus}, 'complement : identifiant pris' FROM {t.Attente(attente)} AS c WHERE c.{Refus} IS NOT NULL AND NOT EXISTS (SELECT 1 FROM {Sql.Q(v3)}.rec.Rejet AS r " +
                    $"WHERE r.BaseV2 = {Sql.Texte(copie)} AND r.TableV2 = {Sql.Texte(t.V2.Nom)} AND r.IdV2 = ({identifiant}) COLLATE DATABASE_DEFAULT);", ct);
            return n;
        }
        var avecCle = tables.Where(t => t.V3 is not null && t.V2.ClePrimaire.Count > 0).ToList();
        foreach (var t in avecCle)
            await NoterLesRejetsAsync(t, $"EXISTS (SELECT 1 FROM {t.V3} AS v WHERE {string.Join(" AND ", t.V2.ClePrimaire.Select(c => $"v.{Sql.Q(t.NomV3(c)!)} = c.{Sql.Q(c)}"))})",
                                      "identifiant donne a une autre ligne par l'application");
        int rejetees;
        do
        {
            rejetees = 0;
            foreach (var t in avecCle)
                foreach (var (lien, _) in Liens(catalogue, t).Where(l => l.Obligatoire))
                    rejetees += await NoterLesRejetsAsync(t, ViseUnRejet(catalogue, lien, neuves, v3, copie), $"lien obligatoire {string.Join(", ", lien.Colonnes)} vers une ligne rejetee de {lien.TableVisee}");
        } while (rejetees > 0);
    }

    /// <summary>Les lignes de la base d'attente, dans la copie puis, sauf les rejets, dans la base V3 : une transaction, annulee sans
    /// <paramref name="recu"/>, l'elargissement que la copie aura recu (un essai).</summary>
    private static async Task<List<LigneComplement>> EcrireAsync(SqlConnection cn, CatalogueV2 catalogue, IReadOnlyList<Table> tables, string attente,
                                                                 string v3, string copie, ElargissementCopie? recu, Action<string> noter, CancellationToken ct)
    {
        var bilan = new List<LigneComplement>();
        if (await ValeurAsync(cn, null, $"SELECT TOP (1) Id FROM {Sql.Q(v3)}.rec.Transfert WHERE BaseV2 = {Sql.Texte(copie)} AND Etat = 'fini' ORDER BY Id DESC;", ct) is not int transfert)
            throw new InvalidOperationException($"la base V3 {v3} n'a pas de transfert fini de la copie {copie}");
        var neuves = await NeuvesAsync(cn, v3, ct);
        // Les cles, contraintes et declencheurs actifs des tables a completer.
        var noms = tables.Select(t => t.V2.NomSql).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var contraintes = (await LignesAsync(cn, """
            SELECT QUOTENAME(SCHEMA_NAME(t.schema_id)) + '.' + QUOTENAME(t.name), QUOTENAME(k.name), k.is_not_trusted FROM sys.tables t JOIN
                (SELECT name, parent_object_id, is_not_trusted FROM sys.foreign_keys WHERE is_disabled = 0
                 UNION ALL SELECT name, parent_object_id, is_not_trusted FROM sys.check_constraints WHERE is_disabled = 0) k ON k.parent_object_id = t.object_id
            """, ct)).Select(l => (Table: (string)l[0], Nom: (string)l[1], Verifiee: !(bool)l[2])).Where(c => noms.Contains(c.Table)).ToList();
        var declencheurs = (await LignesAsync(cn, "SELECT QUOTENAME(SCHEMA_NAME(t.schema_id)) + '.' + QUOTENAME(t.name), QUOTENAME(g.name) FROM sys.triggers g JOIN sys.tables t ON t.object_id = g.parent_id " +
                                                  "WHERE g.is_disabled = 0", ct)).Select(l => (Table: (string)l[0], Nom: (string)l[1])).Where(d => noms.Contains(d.Table)).ToList();

        foreach (var t in tables) await GarderLaPhotoAsync(cn, t, attente, ct);
        await using var tx = (SqlTransaction)await cn.BeginTransactionAsync(ct);

        // Les declencheurs de RIG v2 ecriraient dans des lignes existantes, et des cles se visent en rond : les uns et les autres sont coupes le temps
        // de l'ecriture, puis les cles verifiees de nouveau sur toute la table. Tout est dans la transaction, rien n'en reste si elle est annulee.
        // fix-ok: une ecriture en masse (SqlBulkCopy) faisait de meme, mais la marque « non verifiee » qu'elle laisse sur les cles survit a
        // l'annulation : 243 cles et 16 contraintes de la copie de dev apres un essai, le 17/12/2026 (0 avant).
        foreach (var t in tables) await ExecuterAsync(cn, tx, $"DISABLE TRIGGER ALL ON {t.V2.NomSql}; ALTER TABLE {t.V2.NomSql} NOCHECK CONSTRAINT ALL;", ct);
        var dansLaCopie = new Dictionary<Table, long>();
        foreach (var t in tables)
        {
            var avant = await EtatAsync(cn, tx, t, t.V2.NomSql, c => c, attente, ct);
            var colonnes = string.Join(", ", t.V2.Colonnes.Where(c => !c.Calculee).Select(c => Sql.Q(c.Nom)));
            var ajout = $"INSERT INTO {t.V2.NomSql} ({colonnes}) SELECT {colonnes} FROM {t.Attente(attente)};";
            dansLaCopie[t] = await ExecuterAsync(cn, tx, t.V2.Colonnes.Any(c => c.Identite) ? $"SET IDENTITY_INSERT {t.V2.NomSql} ON; {ajout} SET IDENTITY_INSERT {t.V2.NomSql} OFF;" : ajout, ct);
            ExigerInchange(t, t.V2.NomSql, avant, await EtatAsync(cn, tx, t, t.V2.NomSql, c => c, attente, ct), dansLaCopie[t]);
        }
        noter($"{dansLaCopie.Values.Sum()} lignes ecrites dans la copie ; verification de {contraintes.Count} cles et contraintes");
        foreach (var (table, nom, verifiee) in contraintes)
            try { await ExecuterAsync(cn, tx, $"ALTER TABLE {table} WITH CHECK CHECK CONSTRAINT {nom};", ct); }
            catch (SqlException e) when (e.Number == 547 && !verifiee) { await ExecuterAsync(cn, tx, $"ALTER TABLE {table} CHECK CONSTRAINT {nom};", ct); }   // elle ne tenait deja pas
        foreach (var (table, nom) in declencheurs) await ExecuterAsync(cn, tx, $"ENABLE TRIGGER {nom} ON {table};", ct);
        if (recu is not null) await NoterAsync(cn, tx, recu, ct);
        noter("cles et contraintes verifiees ; ecriture dans la base V3");

        await RejeterAsync(cn, tx, catalogue, tables, neuves, attente, v3, copie, transfert, ct);
        foreach (var t in tables)
        {
            var refusees = Convert.ToInt64(await ValeurAsync(cn, tx, $"SELECT COUNT_BIG(*) FROM {t.Attente(attente)} WHERE {Refus} IS NOT NULL;", ct));
            long dansLaV3 = 0;
            if (t.V3 is { } cible)
            {
                var avant = await EtatAsync(cn, tx, t, cible, c => t.NomV3(c)!, attente, ct);
                dansLaV3 = await EcrireV3Async(cn, tx, catalogue, t, neuves, attente, v3, copie, transfert, ct);
                ExigerInchange(t, cible, avant, await EtatAsync(cn, tx, t, cible, c => t.NomV3(c)!, attente, ct), dansLaV3);
            }
            if (t.V3 is not null && dansLaV3 + refusees != dansLaCopie[t])
                throw new InvalidOperationException($"{t.V2.Nom} : {dansLaCopie[t]} lignes ajoutees a la copie, {dansLaV3} a la base V3 et {refusees} rejetees ; rien n'est garde");
            bilan.Add(new LigneComplement(t.V2.Nom, dansLaCopie[t], dansLaV3, refusees));
        }
        noter($"{bilan.Sum(b => b.V3)} lignes ecrites dans la base V3 ; {(recu is null ? "annulation" : "validation")}");
        if (recu is null) await tx.RollbackAsync(ct);
        else await tx.CommitAsync(ct);
        return bilan;
    }

    /// <summary>L'etat d'une table : ses lignes, et le nombre et l'empreinte (BINARY_CHECKSUM, hors text et image) de celles qui ne viennent pas de la
    /// base d'attente. Les autres sessions la lisent, mais ne l'ecrivent plus jusqu'a la fin de la transaction.</summary>
    private static async Task<(long Lignes, long Anciennes, int? Empreinte)> EtatAsync(SqlConnection cn, SqlTransaction tx, Table t, string table, Func<string, string> nom,
                                                                                      string attente, CancellationToken ct)
    {
        var neuve = t.V2.ClePrimaire.Count == 0 ? "0 = 1"
            : $"EXISTS (SELECT 1 FROM {t.Attente(attente)} AS a WHERE a.{Refus} IS NULL AND {string.Join(" AND ", t.V2.ClePrimaire.Select(c => $"a.{Sql.Q(c)} = x.{Sql.Q(nom(c))}"))})";
        var etat = (await LignesAsync(cn, $"SELECT (SELECT COUNT_BIG(*) FROM {table} WITH (TABLOCK, HOLDLOCK)), COUNT_BIG(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM {table} AS x WHERE NOT ({neuve});", ct, tx))[0];
        return ((long)etat[0], (long)etat[1], etat[2] as int?);
    }

    private static void ExigerInchange(Table t, string table, (long Lignes, long Anciennes, int? Empreinte) avant, (long Lignes, long Anciennes, int? Empreinte) apres, long ajoutees)
    {
        // Sans cle primaire, une ligne ajoutee ne se reconnait pas des autres : le compte seul fait foi.
        var changees = t.V2.ClePrimaire.Count > 0 && (avant.Anciennes, avant.Empreinte) != (apres.Anciennes, apres.Empreinte);
        if (changees || apres.Lignes != avant.Lignes + ajoutees)
            throw new InvalidOperationException($"{table} : {avant.Lignes} lignes avant, {ajoutees} ajoutees, {apres.Lignes} apres{(changees ? " ; une ligne existante a change" : "")} : rien n'est garde");
    }

    /// <summary>Un parent plus recent que la photo fait avancer l'identite de sa table dans la copie : la borne de la photo est gardee a part, sinon
    /// le passage suivant prendrait les lignes nees entre les deux (Complement.cs).
    /// fix-ok: gardee AVANT la transaction et hors d'elle. Mesure du 17/12/2026 sur la copie de dev : ecrite dans la transaction, elle
    /// disparaissait avec un essai annule alors que SQL Server, lui, n'annule pas l'avance d'une identite (DEMANDE 7079523 -> 7088082,
    /// AFFAIRE 5512792 -> 5514680, GED_RIG 9437623 -> 9439902) : la borne du passage suivant etait fausse.</summary>
    private static async Task GarderLaPhotoAsync(SqlConnection cn, Table t, string attente, CancellationToken ct)
    {
        if (t.V2.Colonnes.FirstOrDefault(c => c.Identite) is not { } identite) return;
        await ExecuterAsync(cn, null, $"""
            DECLARE @photo decimal(38, 0) = (SELECT CONVERT(decimal(38, 0), last_value) FROM sys.identity_columns WHERE object_id = OBJECT_ID({Sql.Texte(t.V2.NomSql)}));
            IF (SELECT MAX(CONVERT(decimal(38, 0), {Sql.Q(identite.Nom)})) FROM {t.Attente(attente)} ) > @photo
               AND NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE class = 1 AND major_id = OBJECT_ID({Sql.Texte(t.V2.NomSql)}) AND minor_id = 0 AND name = {Sql.Texte(CopieV2.ProprietePhoto)})
                EXEC sys.sp_addextendedproperty @name = {Sql.Texte(CopieV2.ProprietePhoto)}, @value = @photo,
                     @level0type = N'SCHEMA', @level0name = {Sql.Texte(t.V2.Schema)}, @level1type = N'TABLE', @level1name = {Sql.Texte(t.V2.NomSeul)};
            """, ct);
    }

    /// <summary>Les lignes acceptees d'une table dans sa table V3, comme le transfert les y aurait mises (CopieTelleQuelle.CopierAsync) : valeurs et
    /// identifiants gardes, colonnes calculees et traduites de la fiche, correspondance ; un lien vers un rejet est vide et note. Rend leur nombre.</summary>
    private static async Task<long> EcrireV3Async(SqlConnection cn, SqlTransaction tx, CatalogueV2 catalogue, Table t, ILookup<string, string> neuves, string attente, string v3, string copie, int transfert, CancellationToken ct)
    {
        var cible = t.Regle.Cible;
        var origine = $"FROM {t.Attente(attente)} AS c WHERE c.{Refus} IS NULL";
        // Les liens qui visent un rejet : leurs colonnes que la base V3 reprend et qui acceptent le vide.
        var vides = new List<(CleEtrangereV2 Lien, string Colonne, string Condition)>();
        foreach (var (lien, _) in Liens(catalogue, t).Where(l => !l.Obligatoire))
            if (await ValeurAsync(cn, tx, $"SELECT COUNT(*) {origine} AND {ViseUnRejet(catalogue, lien, neuves, v3, copie)};", ct) is > 0)
                vides.Add((lien, lien.Colonnes.First(c => t.V2.Colonne(c).AccepteNull), ViseUnRejet(catalogue, lien, neuves, v3, copie)));
        string Valeur(string colonne)
        {
            var conditions = vides.Where(v => string.Equals(v.Colonne, colonne, StringComparison.OrdinalIgnoreCase)).Select(v => v.Condition).ToList();
            return conditions.Count == 0 ? $"c.{Sql.Q(colonne)}" : $"CASE WHEN {string.Join(" OR ", conditions)} THEN NULL ELSE c.{Sql.Q(colonne)} END";
        }
        var colonnes = t.V2.Colonnes.Select(c => (V3: t.NomV3(c.Nom), Expression: Valeur(c.Nom))).Where(c => c.V3 is not null).ToList();
        // Une colonne calculee se calcule sur la copie completee ; ce que la base V3 tient deja pour unique le reste.
        foreach (var (nom, expression) in cible?.Calculees ?? [])
            colonnes.Add((nom, $"{cible!.TableV3}.{nom}" switch
            {
                "rec.Client.DoublonHerite" => $"CASE WHEN ({expression}) = 1 OR EXISTS (SELECT 1 FROM {t.V3} AS v WHERE v.Abrege = c.CLIEN_ABREGE AND v.DoublonHerite = 0) THEN 1 ELSE 0 END",
                "rec.Adresse.EstInconnue" => $"CASE WHEN ({expression}) = 1 AND NOT EXISTS (SELECT 1 FROM {t.V3} AS v WHERE v.EstInconnue = 1) THEN 1 ELSE 0 END",
                _ => expression,
            }));
        // La copie est la base courante : les expressions des colonnes calculees nomment ses tables (dbo.CLIENT).
        var ajout = $"INSERT INTO {t.V3} ({string.Join(", ", colonnes.Select(c => Sql.Q(c.V3!)))}) SELECT {string.Join(", ", colonnes.Select(c => c.Expression))} {origine};";
        long ecrites = await ExecuterAsync(cn, tx, t.IdentiteV3 ? $"SET IDENTITY_INSERT {t.V3} ON; {ajout} SET IDENTITY_INSERT {t.V3} OFF;" : ajout, ct);
        if (ecrites == 0 || t.V2.ClePrimaire.Count == 0) return ecrites;

        var identifiant = Sql.Identifiant("c", t.V2.ClePrimaire.Select(t.V2.Colonne));
        await ExecuterAsync(cn, tx, $"INSERT INTO {Sql.Q(v3)}.rec.Correspondance (BaseV2, TableV2, IdV2, TableV3, IdV3, IdTransfert) SELECT {Sql.Texte(copie)}, {Sql.Texte(t.V2.Nom)}, " +
                                    $"{identifiant}, {Sql.Texte(cible?.TableV3 ?? CopieTelleQuelle.NomV3Texte(t.V2))}, {identifiant}, {transfert} {origine};", ct);

        foreach (var (lien, colonne, condition) in vides)
            await ExecuterAsync(cn, tx, $"INSERT INTO {Sql.Q(v3)}.rec.LienCasse (IdTransfert, BaseV2, TableV2, IdV2, Cle, Colonnes, Valeur, TableVisee, Cause) " +
                $"SELECT {transfert}, {Sql.Texte(copie)}, {Sql.Texte(t.V2.Nom)}, {identifiant}, {Sql.Texte(lien.Nom[..Math.Min(128, lien.Nom.Length)])}, {Sql.Texte(string.Join(", ", lien.Colonnes))}, " +
                $"CONVERT(nvarchar(400), c.{Sql.Q(colonne)}), {Sql.Texte(lien.TableVisee)}, N'sans equivalent dans la V3' {origine} AND {condition};", ct);

        // Les traductions (un agent par son compte de session) se jouent sur la base V3 : une valeur sans equivalent y est videe, et notee.
        if (cible?.Colonnes.Where(m => m.Traduction is not null).ToList() is not { Count: > 0 } traduites) return ecrites;
        await cn.ChangeDatabaseAsync(v3, ct);
        foreach (var m in traduites)
        {
            var valeur = $"v.{Sql.Q(m.V3)}";
            var traduite = "(" + m.Traduction!.SqlVersV3(copie).Replace("@v", valeur, StringComparison.Ordinal) + ")";
            var lignes = $"FROM {cible.NomSql} AS v JOIN {t.Attente(attente)} AS c ON c.{Sql.Q(t.V2.ClePrimaire[0])} = v.{Sql.Q(cible.CleV3)} AND c.{Refus} IS NULL WHERE {valeur} IS NOT NULL";
            await ExecuterAsync(cn, tx, "INSERT INTO rec.LienCasse (IdTransfert, BaseV2, TableV2, IdV2, Cle, Colonnes, Valeur, TableVisee, Cause) " +
                $"SELECT {transfert}, {Sql.Texte(copie)}, {Sql.Texte(t.V2.Nom)}, {identifiant}, {Sql.Texte("traduction " + m.V2)}, {Sql.Texte(m.V2)}, CONVERT(nvarchar(400), {valeur}), " +
                $"{Sql.Texte(m.Traduction.Par)}, N'sans equivalent dans la V3' {lignes} AND {traduite} IS NULL; UPDATE v SET {Sql.Q(m.V3)} = {traduite} {lignes};", ct);
        }
        await cn.ChangeDatabaseAsync(copie, ct);
        return ecrites;
    }

    private static async Task<int> ExecuterAsync(SqlConnection cn, SqlTransaction? tx, string sql, CancellationToken ct)
    {
        if (sql.Length == 0) return 0;
        await using var cmd = new SqlCommand(sql, cn, tx) { CommandTimeout = 0 };
        return await cmd.ExecuteNonQueryAsync(ct);
    }

    private static async Task<object?> ValeurAsync(SqlConnection cn, SqlTransaction? tx, string sql, CancellationToken ct)
    {
        await using var cmd = new SqlCommand(sql, cn, tx) { CommandTimeout = 0 };
        var v = await cmd.ExecuteScalarAsync(ct);
        return v is DBNull ? null : v;
    }

    private static async Task<List<object[]>> LignesAsync(SqlConnection cn, string sql, CancellationToken ct, SqlTransaction? tx = null)
    {
        var lignes = new List<object[]>();
        await using var cmd = new SqlCommand(sql, cn, tx) { CommandTimeout = 0 };
        await using var l = await cmd.ExecuteReaderAsync(ct);
        while (await l.ReadAsync(ct)) { var v = new object[l.FieldCount]; l.GetValues(v); lignes.Add(v); }
        return lignes;
    }
}
