using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using RigV3.Bancs;
using RigV3.Base;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.Editions;
using RigV3Desktop.Pont;

// LE CIRCUIT DU DOCUMENT DE LA V3 (lot 5 du plan-e7d4ca9f, 21/12/2026 ; Serveur\Socle\Editions\ProductionV3.cs). Sur une COPIE ECRIVABLE de la base V3
// de dev (sauvegarde COPY_ONLY de la copie de dev, restauree sur le serveur des bancs, RIGV3_SQL : jamais d'ecriture dans la copie de dev partagee),
// trois editions que RIG v2 a produites -- une facture, un Kbis, une minute REDA -- sont remises « a generer » (DMNED_NUM_DOCUMENT_EDITION vide, phase C,
// l'etat ou le service d'edition de RIG v2 les a prises), puis :
//   1. PRODUITES par la V3 au « Visualiser » (EditionsV2.DocumentAsync, la route GET du document) ; la minute, assemblee par le Word du poste
//      (AssemblageMinuteReda, comme Visualiser) et renvoyee au serveur (ProductionV3.RangerMinuteAsync, la route POST) ;
//   2. comparees a RIG v2 sur la MEME edition de RIG_DEV : la ligne de GED_RIG (memes colonnes renseignees, meme extension, meme reference, une archive
//      ZIP d'une seule entree nommee GDRG_NOM_FICHIER, nom de meme forme -- identique pour la minute) ; le lien DMNED_NUM_DOCUMENT_EDITION =
//      GDRG_NUM_DOCUMENT ; la phase ; et rien d'autre de la demande d'edition ne bouge ;
//   3. RELUES par « Visualiser » sans refabrication : le meme document octet pour octet (le Kbis est compose a l'heure : une refabrication changerait
//      ses octets), aucune ligne de GED en plus, le lien inchange.
// L'impression et l'envoi restent simules : rien n'est imprime ni envoye.
internal static partial class Programme
{
    /// <summary>Les editions de reference produites par RIG v2 : la facture 4445880 (FACT_3_IMP, Factures.cs), le Kbis 4450386 (KBISXML_1_PDF,
    /// Kbis.cs), la minute 4431442 de la decision 449921 (JGTM, Minutes.cs).</summary>
    private static readonly (string Quoi, int Edition, Regex Nom)[] EditionsProduites =
    [
        ("facture", 4445880, new(@"^\d+_FACT_3_IMP\.pdf$")),
        ("Kbis", 4450386, new(@"^\d+_KBISXML_1_PDF\.pdf$")),
        ("minute REDA", 4431442, new(@"^\$doc_\d+_\d+\.doc$")),
    ];

    /// <summary>Les colonnes de GED_RIG que RIG v2 pose a la generation et dont la V3 pose une autre VALEUR (le producteur, l'instant, le fichier, la
    /// cle) : comparees en presence, pas en valeur.</summary>
    private static readonly HashSet<string> ValeursPropres = new(StringComparer.OrdinalIgnoreCase)
    {
        "GDRG_NUM_DOCUMENT", "GDRG_FICHIER", "GDRG_APPLICATION_ARCHIVAGE", "GDRG_LOGIN_NT_ARCHIVAGE", "GDRG_DATE_ARCHIVAGE", "GDRG_ID_GED_RIG",
        "GDRG_NOM_FICHIER",
    };

    private static async Task ProductionAsync(DonneesDev dev, SqlConnection v2, string sortie)
    {
        Console.WriteLine();
        Console.WriteLine("=== Circuit du document : production V3 rangée en GED, liée à sa demande, relue par Visualiser (lot 5 du plan-e7d4ca9f)");
        await using var copie = await CopieEcrivableAsync(dev);
        if (copie is null) return;
        try
        {
            await using var cn = new SqlConnection(copie.Value.Connexion);
            await cn.OpenAsync();
            await LiensDuJeu.DemandesDUnExtraitAsync(copie.Value.Connexion);
            foreach (var (quoi, edition, nom) in EditionsProduites) await ProduireAsync(cn, v2, quoi, edition, nom, sortie);
            await GesteMinuteRedactionAsync(cn);
        }
        finally
        {
            await copie.Value.DisposeAsync();
        }
    }

    private static async Task ProduireAsync(SqlConnection cn, SqlConnection v2, string quoi, int edition, Regex formeNom, string sortie)
    {
        var prefixe = $"production {quoi} (édition {edition})";
        // RIG v2 : la demande d'edition apres son service, et sa ligne de GED.
        var ligneV2 = await LigneAsync(v2, "dbo.DEMANDE_EDITION", "DMNED_ID_DMNED", edition);
        if (ligneV2 is null || ligneV2["DMNED_NUM_DOCUMENT_EDITION"] is not string numV2) { Exiger(false, $"{prefixe} : RIG_DEV porte l'édition produite"); return; }
        var gedV2 = await LigneAsync(v2, "dbo.GED_RIG", "GDRG_NUM_DOCUMENT", numV2.Trim());
        if (gedV2 is null) { Exiger(false, $"{prefixe} : RIG_DEV porte le document {numV2} en GED"); return; }

        // La copie de dev est partielle (copie bornee, donnees-dev.json « maxLignes ») : une edition (ou sa demande) qu'elle n'a pas y est recopiee de
        // RIG_DEV, telle quelle, comme Outils\Repetition\CompleterCopie.cs le ferait.
        if (!await ImporterAsync(cn, v2, "DEMANDE_EDITION", "DMNED_ID_DMNED", edition, prefixe)) return;
        if (ligneV2["DMNED_ID_DMND"] is int demande && !await ImporterAsync(cn, v2, "DEMANDE", "DMND_ID_DMND", demande, prefixe)) return;
        // La copie : l'edition remise « a generer », comme le service d'edition de RIG v2 l'a prise.
        await Ecrire(cn, "UPDATE edi.Edition SET NumeroDocument = NULL, Etat = 'C' WHERE Id = @e", edition);
        var avant = await LigneAsync(cn, "jeu.DemandeEditionV2", "DMNED_ID_DMNED", edition);
        if (avant is null) { Exiger(false, $"{prefixe} : la base V3 porte l'édition"); return; }
        var gedAvant = await CompterGedAsync(cn);

        // 1. Produire : le « Visualiser » du serveur ; la minute, assemblee par le Word du poste puis renvoyee au serveur.
        var vue = await EditionsV2.DocumentAsync(cn, edition, DateTime.Now, CancellationToken.None);
        if (vue?.Type == PaquetMinuteReda.Type)
        {
            Exiger(await LigneAsync(cn, "jeu.DemandeEditionV2", "DMNED_ID_DMNED", edition) is { } p && p["DMNED_NUM_DOCUMENT_EDITION"] is null,
                $"{prefixe} : le paquet envoyé au poste ne range rien tant que Word ne l'a pas assemblé");
            var assemblee = await AssemblageMinuteReda.DocumentAssembleAsync(vue);
            if (assemblee.Contenu is null) { Exiger(false, $"{prefixe} : le Word du poste l'assemble ({assemblee.Motif})"); return; }
            var refusFaux = await ProductionV3.RangerMinuteAsync(cn, edition, assemblee with { Nom = "autre.doc" }, DateTime.Now, CancellationToken.None);
            Exiger(refusFaux is not null, $"{prefixe} : une minute qui ne porte pas le nom donné par le serveur est refusée ({refusFaux})");
            var refus = await ProductionV3.RangerMinuteAsync(cn, edition, assemblee, DateTime.Now, CancellationToken.None);
            Exiger(refus is null, $"{prefixe} : la minute assemblée est rangée ({refus ?? "rangée"})");
            vue = assemblee;
        }
        if (vue?.Contenu is not { Length: > 0 } produit) { Exiger(false, $"{prefixe} : la V3 produit le document ({vue?.Motif ?? "rien"})"); return; }
        await File.WriteAllBytesAsync(Path.Combine(sortie, $"production-{edition}-v3{Path.GetExtension(vue.Nom)}"), produit);

        // 2. L'etat de la base apres la production, compare a RIG v2.
        var apres = await LigneAsync(cn, "jeu.DemandeEditionV2", "DMNED_ID_DMNED", edition);
        var numV3 = apres?["DMNED_NUM_DOCUMENT_EDITION"] as string;
        Exiger(numV3 is not null && Guid.TryParseExact(numV3.Trim(), "D", out _) && numV3.Trim() == numV3.Trim().ToUpperInvariant()
               && numV3.Trim().Length == numV2.Trim().Length,
            $"{prefixe} : DMNED_NUM_DOCUMENT_EDITION reçoit un GUID de la forme de RIG v2 ({numV3} ; RIG v2 : {numV2.Trim()})");
        if (apres is null || numV3 is null) return;
        var gedV3 = await LigneAsync(cn, "v2.GED_RIG", "GDRG_NUM_DOCUMENT", numV3.Trim());
        Exiger(gedV3 is not null, $"{prefixe} : le lien DMNED_NUM_DOCUMENT_EDITION → GDRG_NUM_DOCUMENT trouve sa ligne de GED_RIG");
        if (gedV3 is null) return;
        Exiger(await CompterGedAsync(cn) == gedAvant + 1, $"{prefixe} : une seule ligne de GED_RIG ajoutée");
        Exiger(Equals(apres["DMNED_PHASE_TRAITEMENT"], ligneV2["DMNED_PHASE_TRAITEMENT"]),
            $"{prefixe} : phase « {apres["DMNED_PHASE_TRAITEMENT"]} » comme RIG v2 (« {ligneV2["DMNED_PHASE_TRAITEMENT"]} » ; SetPhaseGenere, impression simulée)");
        var bougees = avant.Keys.Where(c => c is not ("DMNED_NUM_DOCUMENT_EDITION" or "DMNED_PHASE_TRAITEMENT") && !Pareil(avant[c], apres[c])).ToList();
        Exiger(bougees.Count == 0, $"{prefixe} : rien d'autre de la demande d'édition ne bouge ({(bougees.Count == 0 ? "aucune autre colonne" : string.Join(", ", bougees))})");
        // DMNED_NB_TENTATIVES : 0 ou vide dans toutes les demandes de RIG v2 (7 026 lues le 01/01/2027), la V3 ne la reprend pas ; un compte réel resterait un écart.
        var ecartsDemande = apres.Keys.Where(c => ligneV2.ContainsKey(c) && c != "DMNED_NUM_DOCUMENT_EDITION" && !Pareil(apres[c], ligneV2[c])
            && !(c == "DMNED_NB_TENTATIVES" && apres[c] is null && Convert.ToInt32(ligneV2[c], CultureInfo.InvariantCulture) == 0)).ToList();
        Console.WriteLine($"INFO  : {prefixe} : demande d'édition V3 et RIG v2, colonnes différentes hors le numéro de document : "
                          + (ecartsDemande.Count == 0 ? "aucune" : string.Join(", ", ecartsDemande.Select(c => $"{c} (V3 « {apres[c]} », V2 « {ligneV2[c]} »)"))));
        Exiger(ecartsDemande.Count == 0, $"{prefixe} : la demande d'édition de la V3 est celle de RIG v2 après son service ({ecartsDemande.Count} écart(s))");

        var remplies2 = gedV2.Where(c => c.Value is not null).Select(c => c.Key).OrderBy(c => c, StringComparer.Ordinal).ToList();
        var remplies3 = gedV3.Where(c => c.Value is not null).Select(c => c.Key).OrderBy(c => c, StringComparer.Ordinal).ToList();
        Exiger(remplies2.SequenceEqual(remplies3), $"{prefixe} : GED_RIG, les mêmes colonnes renseignées que RIG v2 ({string.Join(", ", remplies3)}"
            + (remplies2.SequenceEqual(remplies3) ? ")" : $" ; RIG v2 : {string.Join(", ", remplies2)})"));
        var memes = remplies2.Intersect(remplies3).Where(c => !ValeursPropres.Contains(c)).ToList();
        var autres = memes.Where(c => !Pareil(gedV2[c], gedV3[c])).ToList();
        Exiger(autres.Count == 0, $"{prefixe} : GED_RIG, mêmes valeurs que RIG v2 pour {string.Join(", ", memes)}"
            + (autres.Count == 0 ? "" : $" -- écart : {string.Join(", ", autres.Select(c => $"{c} V3 « {gedV3[c]} » V2 « {gedV2[c]} »"))}"));
        var nomV2 = ((string)gedV2["GDRG_NOM_FICHIER"]!).Trim();
        var nomV3 = (gedV3["GDRG_NOM_FICHIER"] as string)?.Trim() ?? "";
        Exiger(formeNom.IsMatch(nomV2) && formeNom.IsMatch(nomV3), $"{prefixe} : GDRG_NOM_FICHIER de même forme que RIG v2 (« {nomV3} » ; RIG v2 « {nomV2} »)");
        if (quoi == "minute REDA") Exiger(nomV3 == nomV2, $"{prefixe} : la minute porte le nom de celle de RIG v2 (« {nomV3} »)");
        var zip2 = Entrees(gedV2["GDRG_FICHIER"] as byte[]);
        var zip3 = Entrees(gedV3["GDRG_FICHIER"] as byte[]);
        Exiger(zip2.Count == 1 && zip2[0].Nom == nomV2 && zip3.Count == 1 && zip3[0].Nom == nomV3,
            $"{prefixe} : GDRG_FICHIER est une archive ZIP d'une seule entrée nommée GDRG_NOM_FICHIER, comme RIG v2 (V3 : {zip3.Count} entrée(s), V2 : {zip2.Count})");
        Exiger(zip3.Count == 1 && zip3[0].Octets.AsSpan().SequenceEqual(produit), $"{prefixe} : l'archive porte le document produit, octet pour octet");
        Console.WriteLine($"INFO  : {prefixe} : producteur V3 « {gedV3["GDRG_APPLICATION_ARCHIVAGE"]} » / « {gedV3["GDRG_LOGIN_NT_ARCHIVAGE"]} » "
                          + $"(RIG v2 : « {gedV2["GDRG_APPLICATION_ARCHIVAGE"]} » / « {gedV2["GDRG_LOGIN_NT_ARCHIVAGE"]} ») ; {produit.Length} octets");

        // 3. « Visualiser » de nouveau : relu dans la GED, sans refabrication.
        var relu = await EditionsV2.DocumentAsync(cn, edition, DateTime.Now, CancellationToken.None);
        Exiger(relu?.Contenu is { } octets && octets.AsSpan().SequenceEqual(produit),
            $"{prefixe} : « Visualiser » relit le document rangé, octet pour octet ({relu?.Nom ?? relu?.Motif})");
        Exiger(relu?.Type != PaquetMinuteReda.Type, $"{prefixe} : « Visualiser » ne renvoie plus de paquet à assembler");
        Exiger(await CompterGedAsync(cn) == gedAvant + 1
               && (await LigneAsync(cn, "jeu.DemandeEditionV2", "DMNED_ID_DMNED", edition))?["DMNED_NUM_DOCUMENT_EDITION"] as string == numV3,
            $"{prefixe} : relire ne fabrique ni ne range rien de plus (GED et lien inchangés)");
        var offerte = await EditionsV2.VisualisablesAsync(cn, [new EditionGeste(quoi, "", "", "") { IdEdition = edition }], CancellationToken.None);
        Exiger(offerte.Single().Produite, $"{prefixe} : le tableau des éditions la marque produite (« Visualiser » offert)");
    }

    /// <summary>Recopie de RIG_DEV la ligne <paramref name="cle"/> = <paramref name="valeur"/> de dbo.<paramref name="table"/> dans v2.<paramref name="table"/>
    /// de la copie si elle n'y est pas (les colonnes communes, l'identite comprise). Faux et un echec nomme si elle ne s'y ecrit pas.</summary>
    private static async Task<bool> ImporterAsync(SqlConnection cn, SqlConnection v2, string table, string cle, int valeur, string prefixe)
    {
        var cible = LiensDuJeu.CibleDe($"v2.{table}");
        if (await LigneAsync(cn, cible, cle, valeur) is not null) return true;
        var ligne = await LigneAsync(v2, $"dbo.{table}", cle, valeur);
        if (ligne is null) { Exiger(false, $"{prefixe} : RIG_DEV porte {table} {valeur}"); return false; }
        var colonnes = new List<string>();
        var identite = false;
        await using (var cmd = new SqlCommand("SELECT name, is_identity FROM sys.columns WHERE object_id = OBJECT_ID(@t) AND is_computed = 0", cn))
        {
            cmd.Parameters.AddWithValue("@t", cible);
            await using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync())
                if (ligne.ContainsKey(r.GetString(0))) { colonnes.Add(r.GetString(0)); identite |= r.GetBoolean(1); }
        }
        var sql = $"INSERT INTO {cible} ({string.Join(", ", colonnes)}) VALUES ({string.Join(", ", colonnes.Select((_, i) => $"@c{i}"))});";
        if (identite) sql = $"SET IDENTITY_INSERT {cible} ON; {sql} SET IDENTITY_INSERT {cible} OFF;";
        await using (var cmd = new SqlCommand(sql, cn))
        {
            for (var i = 0; i < colonnes.Count; i++) cmd.Parameters.AddWithValue($"@c{i}", ligne[colonnes[i]] ?? DBNull.Value);
            await cmd.ExecuteNonQueryAsync();
        }
        Console.WriteLine($"INFO  : {prefixe} : {table} {valeur} recopiée de RIG_DEV dans la copie écrivable ({colonnes.Count} colonnes)");
        return true;
    }

    /// <summary>Les entrees d'une archive ZIP de GED : nom et octets ; vide si ce n'en est pas une.</summary>
    private static List<(string Nom, byte[] Octets)> Entrees(byte[]? archive)
    {
        var entrees = new List<(string, byte[])>();
        if (archive is null) return entrees;
        try
        {
            using var zip = new ZipArchive(new MemoryStream(archive));
            foreach (var e in zip.Entries)
            {
                using var flux = new MemoryStream();
                using (var s = e.Open()) s.CopyTo(flux);
                entrees.Add((e.FullName, flux.ToArray()));
            }
        }
        catch (InvalidDataException) { entrees.Clear(); }
        return entrees;
    }

    private static bool Pareil(object? a, object? b) => (a, b) switch
    {
        (null, null) => true,
        (string x, string y) => x.Trim() == y.Trim(),
        (byte[] x, byte[] y) => x.AsSpan().SequenceEqual(y),
        _ => Equals(a, b),
    };

    /// <summary>La ligne de <paramref name="table"/> dont <paramref name="cle"/> vaut <paramref name="valeur"/> (colonne -> valeur, null pour NULL).</summary>
    private static async Task<Dictionary<string, object?>?> LigneAsync(SqlConnection cn, string table, string cle, object valeur)
    {
        await using var cmd = new SqlCommand($"SELECT * FROM {table} WHERE {cle} = @v", cn) { CommandTimeout = 120 };
        cmd.Parameters.AddWithValue("@v", valeur);
        await using var r = await cmd.ExecuteReaderAsync();
        if (!await r.ReadAsync()) return null;
        var ligne = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < r.FieldCount; i++) ligne[r.GetName(i)] = r.IsDBNull(i) ? null : r.GetValue(i);
        return ligne;
    }

    private static async Task<int> CompterGedAsync(SqlConnection cn)
    {
        await using var cmd = new SqlCommand("SELECT COUNT(*) FROM v2.GED_RIG", cn);
        return (int)(await cmd.ExecuteScalarAsync())!;
    }

    private static async Task Ecrire(SqlConnection cn, string sql, int edition)
    {
        await using var cmd = new SqlCommand(sql, cn);
        cmd.Parameters.AddWithValue("@e", edition);
        await cmd.ExecuteNonQueryAsync();
    }

    /// <summary>Une copie ecrivable de la base V3 de dev sur le serveur des bancs ; supprimee a la fin.</summary>
    private readonly record struct CopieEcrivable(string Serveur, string Nom) : IAsyncDisposable
    {
        public string Connexion => new SqlConnectionStringBuilder(Serveur) { InitialCatalog = Nom, ConnectTimeout = 30 }.ConnectionString;

        public async ValueTask DisposeAsync()
        {
            await using var master = new SqlConnection(new SqlConnectionStringBuilder(Serveur) { InitialCatalog = "master" }.ConnectionString);
            await master.OpenAsync();
            await BaseJetable.SupprimerAvecInstantanesAsync(master, Nom);
        }
    }

    /// <summary>
    /// Sauvegarde COPY_ONLY de la base V3 de dev (une lecture : la copie de dev n'est jamais ecrite), restauree sous un nom de base jetable
    /// (BaseJetable.Prefixe : un reste est supprime par le banc suivant) sur le serveur des bancs (RIGV3_SQL). Deux serveurs Docker differents : la
    /// sauvegarde passe d'un conteneur a l'autre par « docker cp ». Null et un echec nomme si elle ne se fait pas.
    /// </summary>
    private static async Task<CopieEcrivable?> CopieEcrivableAsync(DonneesDev dev)
    {
        var cible = BaseJetable.ServeurDesBancs();
        var source = new SqlConnectionStringBuilder(dev.Connexion) { InitialCatalog = "master", ApplicationIntent = ApplicationIntent.ReadWrite }.ConnectionString;
        var nom = $"{BaseJetable.Prefixe}EditionsProduction_{DateTime.UtcNow:yyyyMMdd_HHmmss}_{Guid.NewGuid().ToString("N")[..8]}";
        var fichier = $"/var/opt/mssql/data/{nom}.bak";
        var debut = Stopwatch.StartNew();
        try
        {
            await using (var cn = new SqlConnection(source))
            {
                await cn.OpenAsync();
                await using var cmd = new SqlCommand($"BACKUP DATABASE [{dev.BaseV3}] TO DISK = @f WITH COPY_ONLY, COMPRESSION, INIT", cn) { CommandTimeout = 1800 };
                cmd.Parameters.AddWithValue("@f", fichier);
                await cmd.ExecuteNonQueryAsync();
            }
            var portSource = Port(dev.Connexion);
            var portCible = Port(cible);
            if (portSource != portCible)
            {
                var conteneurSource = Conteneur(portSource);
                var conteneurCible = Conteneur(portCible);
                var local = Path.Combine(Path.GetTempPath(), nom + ".bak");
                try
                {
                    Docker("cp", $"{conteneurSource}:{fichier}", local);
                    Docker("exec", conteneurSource, "rm", "-f", fichier);
                    Docker("cp", local, $"{conteneurCible}:{fichier}");
                    Docker("exec", "-u", "0", conteneurCible, "chown", "mssql", fichier);
                }
                finally { File.Delete(local); }
            }
            await using (var cn = new SqlConnection(new SqlConnectionStringBuilder(cible) { InitialCatalog = "master" }.ConnectionString))
            {
                await cn.OpenAsync();
                var deplacer = new List<string>();
                await using (var liste = new SqlCommand("RESTORE FILELISTONLY FROM DISK = @f", cn) { CommandTimeout = 600 })
                {
                    liste.Parameters.AddWithValue("@f", fichier);
                    await using var r = await liste.ExecuteReaderAsync();
                    var n = 0;
                    while (await r.ReadAsync())
                    {
                        var extension = (string)r["Type"] == "L" ? "ldf" : "mdf";
                        deplacer.Add($"MOVE N'{((string)r["LogicalName"]).Replace("'", "''")}' TO N'/var/opt/mssql/data/{nom}_{n++}.{extension}'");
                    }
                }
                await using var restaurer = new SqlCommand($"RESTORE DATABASE [{nom}] FROM DISK = @f WITH {string.Join(", ", deplacer)}, RECOVERY; ALTER DATABASE [{nom}] SET DELAYED_DURABILITY = FORCED; ALTER DATABASE [{nom}] SET QUERY_STORE = OFF;", cn) { CommandTimeout = 1800 };
                restaurer.Parameters.AddWithValue("@f", fichier);
                await restaurer.ExecuteNonQueryAsync();
            }
            // Restauree, la sauvegarde (1 Go) ne sert plus : meme serveur compris, ou elle restait (12 fichiers du 21 au 23/12/2026).
            Docker("exec", Conteneur(portCible), "rm", "-f", fichier);
            Console.WriteLine($"INFO  : copie écrivable {nom} de {dev.BaseV3} sur le serveur des bancs ({portCible}), {debut.Elapsed.TotalSeconds:0} s");
            return new CopieEcrivable(cible, nom);
        }
        catch (Exception e) when (e is SqlException or InvalidOperationException or IOException)
        {
            Exiger(false, $"circuit du document : copie écrivable de la base V3 de dev sur le serveur des bancs ({e.Message})");
            return null;
        }
    }

    private static string Port(string chaine)
    {
        var source = new SqlConnectionStringBuilder(chaine).DataSource;
        var virgule = source.LastIndexOf(',');
        return virgule < 0 ? "1433" : source[(virgule + 1)..].Trim();
    }

    /// <summary>Le conteneur Docker qui publie le port SQL <paramref name="port"/> sur ce poste.</summary>
    private static string Conteneur(string port)
    {
        var lignes = Docker("ps", "--format", "{{.Names}}\t{{.Ports}}").Split('\n', StringSplitOptions.RemoveEmptyEntries);
        return lignes.Select(l => l.Split('\t')).FirstOrDefault(c => c.Length == 2 && c[1].Contains($":{port}->1433/", StringComparison.Ordinal))?[0].Trim()
               ?? throw new InvalidOperationException($"aucun conteneur Docker ne publie le port SQL {port}");
    }

    private static string Docker(params string[] arguments)
    {
        var info = new ProcessStartInfo("docker") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (var a in arguments) info.ArgumentList.Add(a);
        using var p = Process.Start(info) ?? throw new InvalidOperationException("docker ne démarre pas");
        var sortie = p.StandardOutput.ReadToEndAsync();
        var erreur = p.StandardError.ReadToEnd();
        p.WaitForExit();
        if (p.ExitCode != 0) throw new InvalidOperationException($"docker {string.Join(' ', arguments)} : {erreur.Trim()}");
        return sortie.Result;
    }
}
