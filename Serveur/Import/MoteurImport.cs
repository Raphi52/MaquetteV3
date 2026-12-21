using System.Data;
using System.Diagnostics;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Recopie;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Import;

/// <param name="ConnexionV2">La base V2 du greffe (Database=RIG_&lt;GREFFE&gt;, ou la copie de dev) : l'import y prend son instantane et ne lit
/// que lui. La base V2 n'est jamais ecrite.</param>
/// <param name="ConnexionV3">Sa base V3, a jour des migrations (IMP-001 et celles des domaines). Elle peut etre sur une autre instance.</param>
public sealed record OptionsImport(string ConnexionV2, string ConnexionV3)
{
    /// <summary>Les domaines a importer (schemas : « ref », « rcs »...) ; null : tous les domaines declares.</summary>
    public IReadOnlyList<string>? Domaines { get; init; }

    /// <summary>Ne rien ecrire : comparer la V2 et les lignes deja importees de la V3, et lister les ecarts.</summary>
    public bool ControleSeul { get; init; }

    /// <summary>DEMANDE EXPLICITE : un domaine deja importe dans cette base V3 est importe de nouveau (ses lignes importees -- IdV2 renseigne --
    /// retirees puis reecrites, dans la meme transaction : un ecart rend l'ancien import intact). Sans elle, il est refuse.</summary>
    public bool Refaire { get; init; }

    /// <summary>Pour les bases de dev en place (donnees-dev.ps1) : les domaines deja importes sont SAUTES au lieu d'etre refuses, et sans
    /// domaine nouveau rien n'est fait ni journalise. Un domaine importe qui declare des tables nouvelles (migre par sous-domaines) recoit
    /// celles-la seules.</summary>
    public bool SeulementNouveaux { get; init; }

    /// <summary>Les regles ; null : celles du serveur (<see cref="DomainesImport.Decouvrir"/>).</summary>
    public IReadOnlyList<IReglesImport>? Regles { get; init; }

    /// <summary>Lignes par paquet ecrit (SqlBulkCopy).</summary>
    public int TailleLot { get; init; } = 10_000;

    /// <summary>Le suivi, une ligne par etape (la console de l'outil).</summary>
    public Action<string>? Suivre { get; init; }
}

/// <summary>
/// L'IMPORT A SENS UNIQUE D'UNE BASE RIG V2 DANS LE MODELE NEUF DE SA BASE V3 (lot 3 du plan plan-ed72ac5b, 21/12/2026). Il remplacera le
/// transfert (Serveur/Recopie/MoteurTransfert.cs, Outils/Transfert), qui recopie les tables V2 telles quelles dans le schema v2.
///
///  1. Les regles : chaque domaine les declare dans SES fichiers (<see cref="IReglesImport"/>, trouvees par reflexion) ; une faute de
///     declaration est un refus.
///  2. Le journal (imp.Import, IMP-001) est ouvert sous le verrou de la base V3 (un import a la fois). Un domaine deja importe est REFUSE,
///     sauf <see cref="OptionsImport.Refaire"/> (demande explicite) ; une base V3 qui a deja recu une autre base V2 aussi. Un domaine
///     importe qui declare depuis des tables nouvelles (migre par sous-domaines, lot 5) importe ses tables nouvelles seules (imp.ImportTable).
///  3. Un instantane de la base V2 (Serveur/Recopie/Instantane.cs) : tout est lu dans cet etat fige, sans bloquer la V2.
///  4. Le catalogue de la base V3 juge chaque table neuve AVANT toute ecriture : presente (sa migration jouee), une colonne IdV2 tenue par un
///     index unique (regles.md R9), une somme declaree pour chaque montant decimal(19,4), chaque lien sur une vraie cle etrangere (R5).
///     L'ordre des domaines et des tables vient des cles etrangeres de la V3 ; un domaine qui vise un domaine ni importe ni demande est refuse.
///  5. Chaque domaine dans UNE transaction : ses tables ecrites par paquets (SqlBulkCopy, contraintes verifiees), les liens traduits par
///     l'IdV2 de la ligne visee ; une ligne non ecrite est REJETEE avec son motif (au journal). Puis le CONTROLE DES ECARTS
///     (<see cref="ControleEcarts"/>) dans la meme transaction : un ecart = le domaine est annule en entier, l'import REFUSE (code 1) ;
///     aucun ecart = valide. Les domaines suivants ne sont pas tentes.
///  6. Fin : totaux et etat au journal, instantane supprime.
/// <see cref="OptionsImport.ControleSeul"/> : les etapes 1 a 4 sans les refus d'un import, puis le controle seul, sans rien ecrire.
/// Banc : tests/ImportCheck. Outil : Outils/Import (RigV3.Import).
/// </summary>
public static class MoteurImport
{
    public static async Task<RapportImport> ImporterAsync(OptionsImport o, CancellationToken ct = default)
    {
        var chrono = Stopwatch.StartNew();
        var mode = o.ControleSeul ? "Controle" : "Import";
        var v2 = new SqlConnectionStringBuilder(o.ConnexionV2);
        var baseV2 = v2.InitialCatalog;
        var baseV3 = new SqlConnectionStringBuilder(o.ConnexionV3).InitialCatalog;
        if (string.IsNullOrWhiteSpace(baseV2) || string.IsNullOrWhiteSpace(baseV3))
            throw new ArgumentException("Les chaines des bases V2 et V3 doivent nommer leur base (Database=...).", nameof(o));
        var (regles, fautes) = DomainesImport.Lire(o.Regles ?? DomainesImport.Decouvrir());
        var declares = regles.Select(r => r.Domaine).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();

        JournalImport? journal = null;
        Instantane? instantane = null;
        ApercuV2? apercu = null;
        var domaines = new List<DomaineImporte>();
        var tables = new List<TableImportee>();
        var ecarts = new List<Ecart>();
        var rejets = new List<Rejet>();
        RapportImport Rapport(string etat, string? motif) => new(journal?.Id, mode, etat, motif, baseV2, baseV3, instantane?.Nom, instantane?.Le,
            chrono.ElapsedMilliseconds, declares, domaines, tables, ecarts, rejets, apercu);
        (long, long, long) Totaux() => (tables.Sum(t => t.Lues), tables.Sum(t => t.Ecrites), tables.Sum(t => t.Rejetees));

        if (!await JournalImport.PresentAsync(o.ConnexionV3, ct))
            return Rapport("Refuse", "la base V3 n'a pas la migration IMP-001_journal-import : lancer Base\\RigV3.Migrations sur elle d'abord");

        var demandes = (o.Domaines ?? declares).Select(d => d.Trim().ToLowerInvariant()).Where(d => d.Length > 0).Distinct().ToList();
        await using var verrou = await VerrouAsync(o.ConnexionV3, ct);
        if (verrou is not null) await JournalImport.CloreLesPerdusAsync(o.ConnexionV3, ct);
        var importes = await JournalImport.ImportesAsync(o.ConnexionV3, ct);
        // Un domaine importe qui declare depuis des tables nouvelles (migre par sous-domaines, lot 5 du plan-ed72ac5b) n'est pas « deja
        // importe » : ses tables nouvelles seules sont importees, les autres restent telles quelles (sauf --refaire, qui les refait toutes).
        var tablesImportees = await JournalImport.TablesImporteesAsync(o.ConnexionV3, ct);
        bool Importe(string d) => importes.Any(i => i.Domaine == d);
        bool Complet(string d) => Importe(d) && regles.Where(r => r.Domaine == d).All(r => tablesImportees.Contains(r.Table.Nom));
        if (o.SeulementNouveaux && !o.ControleSeul && verrou is not null)
        {
            demandes = [.. demandes.Where(d => !Complet(d))];
            if (demandes.Count == 0)
                return Rapport("Fini", declares.Count == 0 ? "aucun domaine declare : rien a importer"
                                                          : $"rien de nouveau : domaine(s) {string.Join(", ", declares)} deja importe(s)");
        }

        journal = await JournalImport.OuvrirAsync(o.ConnexionV3, mode, baseV2, v2.DataSource, demandes, o.Refaire, o.Suivre, ct);
        try
        {
            var refus = new List<string>();
            if (verrou is null) refus.Add("un import tourne deja dans cette base V3 (son verrou est tenu) : attendre sa fin");
            refus.AddRange(fautes.Select(f => "regle mal declaree : " + f));
            foreach (var d in demandes.Where(d => !declares.Contains(d)))
                refus.Add($"domaine inconnu : « {d} » (declares : {(declares.Count == 0 ? "aucun" : string.Join(", ", declares))})");
            if (refus.Count > 0) throw new RefusImport(refus);

            instantane = await Instantane.CreerAsync(o.ConnexionV2, ct, "import");
            await journal.InstantaneAsync(instantane.Nom, instantane.Le, ct);
            await using var lecture = new SqlConnection(instantane.Connexion);
            await lecture.OpenAsync(ct);
            apercu = await ApercuAsync(lecture, ct);
            journal.Dire("base V2", $"{baseV2} : {apercu.Tables} tables, {apercu.Lignes} lignes ; domaines declares : " +
                                    (declares.Count == 0 ? "aucun" : string.Join(", ", declares)));

            // 4. Le catalogue de la V3 : les cibles de TOUTES les regles (l'ordre entre domaines en depend), et les tables que leurs liens visent.
            var catalogue = await CatalogueImport.LireAsync(o.ConnexionV3, regles.Select(r => r.Table.Cible), ct);
            var horsRegles = catalogue.Values.SelectMany(t => t.Cles).Select(k => k.Visee).Where(v => !catalogue.ContainsKey(v)).ToList();
            foreach (var (nom, t) in await CatalogueImport.LireAsync(o.ConnexionV3, horsRegles, ct)) catalogue[nom] = t;

            var selection = regles.Where(r => demandes.Contains(r.Domaine)
                                              && (o.Refaire || o.ControleSeul || !Importe(r.Domaine) || !tablesImportees.Contains(r.Table.Nom))).ToList();
            foreach (var d in demandes.Where(d => !o.Refaire && !o.ControleSeul && Importe(d) && !Complet(d)))
                journal.Dire("domaine", $"{d} deja importe : ses tables nouvelles seules ({string.Join(", ", selection.Where(r => r.Domaine == d).Select(r => r.Table.Nom))})");
            refus.AddRange(Verifier(selection, catalogue));
            var plan = refus.Count == 0 ? Ordonner(selection, regles, catalogue, refus) : [];
            if (!o.ControleSeul && refus.Count == 0)
            {
                var domaineDe = DomaineDesCibles(regles);
                foreach (var (d, ordre) in plan)
                    foreach (var r in ordre)
                        foreach (var k in catalogue[r.Table.Cible].Cles)
                            if (domaineDe.TryGetValue(k.Visee, out var e) && e != d && !demandes.Contains(e) && !importes.Any(i => i.Domaine == e))
                                refus.Add($"le domaine {d} vise le domaine {e} ({r.Table.Cible}.{k.Colonne} -> {k.Visee}), ni importe ni demande : importer {e} d'abord, ou ensemble (--domaines {e},{d})");
                foreach (var d in demandes.Where(d => !o.Refaire && Complet(d)))
                    if (importes.Last(i => i.Domaine == d) is var deja)
                        refus.Add($"le domaine {d} est deja importe dans cette base V3 (import {deja.IdImport} du {deja.Fin:yyyy-MM-dd HH:mm}, depuis {deja.BaseV2}) : " +
                                  "--refaire pour le remplacer (demande explicite)");
                foreach (var autre in importes.Select(i => i.BaseV2).Where(b => !string.Equals(b, baseV2, StringComparison.OrdinalIgnoreCase)).Distinct(StringComparer.OrdinalIgnoreCase))
                    refus.Add($"cette base V3 a deja recu la base V2 {autre} (domaines {string.Join(", ", importes.Where(i => i.BaseV2 == autre).Select(i => i.Domaine).Distinct())}) : " +
                              "une base V3 recoit un seul greffe ; repartir d'une base V3 neuve");
                if (!o.Refaire) refus.AddRange(await LignesEnPlaceAsync(o.ConnexionV3, selection, catalogue, ct));
            }
            if (refus.Count > 0) throw new RefusImport(refus);

            // 5. Domaine par domaine.
            string? arret = null;
            var contexte = new Contexte(o, journal, lecture, catalogue, tables, ecarts, rejets);
            for (var rang = 1; rang <= plan.Count; rang++)
            {
                var (domaine, ordre) = plan[rang - 1];
                if (arret is not null)
                {
                    await journal.DomaineFinAsync(domaine, rang, "NonTente", arret, ct);
                    domaines.Add(new DomaineImporte(domaine, "NonTente", arret, 0));
                    continue;
                }
                var fait = o.ControleSeul
                    ? await ControlerDomaineAsync(contexte, domaine, rang, ordre, importes.Any(i => i.Domaine == domaine), ct)
                    : await ImporterDomaineAsync(contexte, domaine, rang, ordre, ct);
                domaines.Add(fait);
                if (fait.Etat != "Fini" && !o.ControleSeul) arret = $"non tente : le domaine {domaine} n'est pas importe ({fait.Etat})";
            }

            var etat = domaines.Any(d => d.Etat == "Refuse") ? "Refuse" : domaines.Any(d => d.Etat == "Ecart") ? "Ecart" : "Fini";
            var motif = etat switch
            {
                "Refuse" => string.Join(" ; ", domaines.Where(d => d.Etat == "Refuse").Select(d => $"domaine {d.Domaine} : {d.Motif}")),
                "Ecart" when o.ControleSeul => $"{ecarts.Count} ecart(s) entre la V2 et la V3",
                "Ecart" => $"{ecarts.Count} ecart(s) : import refuse, rien n'est garde du domaine {domaines.First(d => d.Etat == "Ecart").Domaine}",
                _ when plan.Count == 0 => declares.Count == 0 ? "aucun domaine declare" : "aucun domaine demande",
                _ => null,
            };
            await journal.TerminerAsync(etat, motif, Totaux(), ecarts.Count, chrono.ElapsedMilliseconds);
            return Rapport(etat, motif);
        }
        catch (RefusImport e)
        {
            var motif = "refuse avant toute ecriture : " + string.Join(" ; ", e.Motifs);
            await journal.TerminerAsync("Refuse", motif, Totaux(), ecarts.Count, chrono.ElapsedMilliseconds);
            return Rapport("Refuse", motif);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // Un INCIDENT (base injoignable, erreur SQL...) : la transaction du domaine en cours est annulee, les domaines deja valides restent.
            var motif = $"interrompu sur un incident : {e.GetType().Name} : {e.Message}";
            await journal.TerminerAsync("Interrompu", motif, Totaux(), ecarts.Count, chrono.ElapsedMilliseconds);
            return Rapport("Interrompu", motif);
        }
        catch (OperationCanceledException)
        {
            await journal.TerminerAsync("Interrompu", "annulation demandee", Totaux(), ecarts.Count, chrono.ElapsedMilliseconds);
            throw;
        }
        finally
        {
            if (instantane is not null) await instantane.DisposeAsync();
        }
    }

    private sealed record Contexte(OptionsImport Options, JournalImport Journal, SqlConnection Lecture, Dictionary<string, TableV3> Catalogue,
                                   List<TableImportee> Tables, List<Ecart> Ecarts, List<Rejet> Rejets);

    /// <summary>Ce que le catalogue de la V3 juge seul, avant toute ecriture (un motif par faute).</summary>
    private static List<string> Verifier(IReadOnlyList<RegleImport> selection, IReadOnlyDictionary<string, TableV3> catalogue)
    {
        var refus = new List<string>();
        static bool Egal(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        foreach (var r in selection)
        {
            if (!catalogue.TryGetValue(r.Table.Cible, out var t))
            {
                refus.Add($"{r.Table.Nom} : table absente de la base V3 (sa migration n'y est pas jouee)");
                continue;
            }
            if (!t.AIdV2) refus.Add($"{t.Nom} : pas de colonne IdV2 (regles.md R9 : la cle V2 de chaque ligne importee)");
            else if (!t.IdV2Unique) refus.Add($"{t.Nom} : aucun index unique sur IdV2 (regles.md § 8 : UX_{t.Nom.Split('.')[1]}_IdV2)");
            if (t.ATableV2 && r.Table.TableV2 is null) refus.Add($"{t.Nom} reunit plusieurs tables V2 (colonne TableV2) : sa regle doit nommer sa TableV2");
            if (!t.ATableV2 && r.Table.TableV2 is not null) refus.Add($"{r.Table.Nom} : TableV2 declaree, mais {t.Nom} n'a pas de colonne TableV2");
            foreach (var c in t.Colonnes.Where(c => c.EstMontant && !r.Table.Sommes.Any(s => Egal(s.Colonne, c.Nom))))
                refus.Add($"{t.Nom}.{c.Nom} : montant (decimal(19,4)) sans controle de somme (TableImport.Sommes)");
            foreach (var c in r.Table.Sommes.Select(s => s.Colonne).Concat(r.Table.Numeros.Select(n => n.Colonne)).Concat(r.Table.Liens.Select(l => l.Colonne))
                                .Concat(r.Table.Jours.Select(j => j.Colonne)).Where(c => t.Colonne(c) is null))
                refus.Add($"{r.Table.Nom} : controle sur la colonne « {c} », absente de {t.Nom}");
            foreach (var j in r.Table.Jours.Select(j => t.Colonne(j.Colonne)).OfType<ColonneV3>().Where(c => c.Type is not ("date" or "datetime2")))
                refus.Add($"{t.Nom}.{j.Nom} : controle de jour sur une colonne {j.Type} (attendu date ou datetime2 : regles.md § 1)");
            foreach (var l in r.Table.Liens.Where(l => t.Colonne(l.Colonne) is not null))
            {
                var cle = t.Cles.FirstOrDefault(k => Egal(k.Colonne, l.Colonne));
                if (cle is null) refus.Add($"{t.Nom}.{l.Colonne} : lien declare sans cle etrangere d'une colonne dans la base V3 (regles.md R5)");
                else if (Egal(cle.Visee, t.Nom))
                    refus.Add($"{t.Nom}.{l.Colonne} : lien sur sa propre table, que le moteur n'ecrit pas encore (a ajouter avec le premier domaine qui en a besoin)");
                else if (!catalogue.TryGetValue(cle.Visee, out var visee) || !visee.AIdV2)
                    refus.Add($"{t.Nom}.{l.Colonne} : la table visee {cle.Visee} n'a pas de colonne IdV2, le lien V2 ne s'y traduit pas");
                else if (visee.ATableV2 != (l.TableV2Visee is not null))
                    refus.Add($"{t.Nom}.{l.Colonne} : {(visee.ATableV2 ? $"{visee.Nom} reunit plusieurs tables V2, le lien doit nommer sa TableV2Visee" : $"TableV2Visee declaree, mais {visee.Nom} n'a pas de colonne TableV2")}");
            }
        }
        return refus;
    }

    private static Dictionary<string, string> DomaineDesCibles(IReadOnlyList<RegleImport> regles)
        => regles.GroupBy(r => r.Table.Cible, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First().Domaine, StringComparer.OrdinalIgnoreCase);

    /// <summary>L'ordre de passage : un domaine apres ceux que ses tables visent, une table apres celles qu'elle vise (cles etrangeres de la
    /// V3) ; a egalite, par nom. Un cycle (entre domaines, ou entre tables d'un domaine) est un refus nomme.</summary>
    private static List<(string Domaine, List<RegleImport> Ordre)> Ordonner(IReadOnlyList<RegleImport> selection, IReadOnlyList<RegleImport> regles,
                                                                            IReadOnlyDictionary<string, TableV3> catalogue, List<string> refus)
    {
        var domaineDe = DomaineDesCibles(regles);
        IEnumerable<string> Vise(string cible) => catalogue[cible].Cles.Select(k => k.Visee)
            .Where(v => domaineDe.ContainsKey(v) && !string.Equals(v, cible, StringComparison.OrdinalIgnoreCase));
        var choisis = selection.Select(r => r.Domaine).Distinct().ToList();
        var ordreDomaines = Trier(choisis,
            d => selection.Where(r => r.Domaine == d).SelectMany(r => Vise(r.Table.Cible)).Select(v => domaineDe[v]).Where(e => e != d && choisis.Contains(e)),
            StringComparer.Ordinal, out var cycleDomaines);
        if (cycleDomaines.Count > 0) refus.Add($"cycle de cles etrangeres entre les domaines {string.Join(", ", cycleDomaines)} : aucun ordre d'import possible");

        var plan = new List<(string, List<RegleImport>)>();
        foreach (var d in ordreDomaines)
        {
            var siennes = selection.Where(r => r.Domaine == d).ToList();
            var cibles = siennes.Select(r => r.Table.Cible).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var ordre = Trier(cibles, c => Vise(c).Where(v => cibles.Contains(v, StringComparer.OrdinalIgnoreCase)), StringComparer.OrdinalIgnoreCase, out var cycle);
            if (cycle.Count > 0) refus.Add($"domaine {d} : cycle de cles etrangeres entre {string.Join(", ", cycle)}, que le moteur n'ecrit pas encore");
            plan.Add((d, [.. ordre.SelectMany(c => siennes.Where(r => string.Equals(r.Table.Cible, c, StringComparison.OrdinalIgnoreCase))
                                                          .OrderBy(r => r.Table.TableV2, StringComparer.Ordinal))]));
        }
        return plan;
    }

    /// <summary>Tri topologique (Kahn), ex aequo par nom ; <paramref name="cycle"/> : les noeuds qui restent pris dans un cycle.</summary>
    private static List<string> Trier(IReadOnlyList<string> noeuds, Func<string, IEnumerable<string>> vise, StringComparer comparaison, out List<string> cycle)
    {
        var attend = noeuds.ToDictionary(n => n, n => vise(n).ToHashSet(comparaison), comparaison);
        var ordre = new List<string>();
        while (attend.Count > 0)
        {
            var prets = attend.Where(a => a.Value.Count == 0).Select(a => a.Key).Order(StringComparer.Ordinal).ToList();
            if (prets.Count == 0) break;
            foreach (var p in prets)
            {
                ordre.Add(p);
                attend.Remove(p);
                foreach (var a in attend.Values) a.Remove(p);
            }
        }
        cycle = [.. attend.Keys.Order(StringComparer.Ordinal)];
        return ordre;
    }

    /// <summary>Des lignes importees (IdV2 renseigne) deja la sans import fini au journal : refus, plutot que de les doubler.</summary>
    private static async Task<List<string>> LignesEnPlaceAsync(string connexionV3, IReadOnlyList<RegleImport> selection, IReadOnlyDictionary<string, TableV3> catalogue,
                                                             CancellationToken ct)
    {
        var refus = new List<string>();
        await using var cn = new SqlConnection(connexionV3);
        await cn.OpenAsync(ct);
        foreach (var r in selection)
        {
            var t = catalogue[r.Table.Cible];
            await using var cmd = new SqlCommand($"SELECT COUNT_BIG(*) FROM {t.NomSql} WHERE IdV2 IS NOT NULL{(r.Table.TableV2 is null ? "" : " AND TableV2 = @t")};", cn) { CommandTimeout = 0 };
            if (r.Table.TableV2 is not null) cmd.Parameters.Add(new SqlParameter("@t", SqlDbType.NVarChar, 128) { Value = r.Table.TableV2 });
            if ((long)(await cmd.ExecuteScalarAsync(ct))! is var n and > 0)
                refus.Add($"{r.Table.Nom} porte deja {n} ligne(s) importee(s) (IdV2 renseigne) : --refaire pour les remplacer");
        }
        return refus;
    }

    /// <summary>Un domaine : une transaction, ses tables dans l'ordre, puis son controle ; valide sans ecart, annule sinon.</summary>
    private static async Task<DomaineImporte> ImporterDomaineAsync(Contexte c, string domaine, int rang, List<RegleImport> ordre, CancellationToken ct)
    {
        var o = c.Options;
        await c.Journal.DomaineAsync(domaine, rang, ct);
        await using var cn = new SqlConnection(o.ConnexionV3);
        await cn.OpenAsync(ct);
        await using var tx = (SqlTransaction)await cn.BeginTransactionAsync(ct);
        try
        {
            if (o.Refaire)
                foreach (var r in Enumerable.Reverse(ordre))
                {
                    var t = c.Catalogue[r.Table.Cible];
                    await using var cmd = new SqlCommand($"DELETE FROM {t.NomSql} WHERE IdV2 IS NOT NULL{(r.Table.TableV2 is null ? "" : " AND TableV2 = @t")};", cn, tx) { CommandTimeout = 0 };
                    if (r.Table.TableV2 is not null) cmd.Parameters.Add(new SqlParameter("@t", SqlDbType.NVarChar, 128) { Value = r.Table.TableV2 });
                    var n = await cmd.ExecuteNonQueryAsync(ct);
                    c.Journal.Dire("refaire", $"{r.Table.Nom} : {n} ligne(s) importee(s) retiree(s) (annule avec le domaine s'il est refuse)");
                }
            var liens = new CacheLiens(cn, tx);
            foreach (var r in ordre)
            {
                var (table, rejets) = await EcrireTableAsync(c, cn, tx, domaine, r, liens, ct);
                c.Tables.Add(table);
                c.Rejets.AddRange(rejets);
                await c.Journal.TableAsync(table, rang, ct);
                await c.Journal.RejetsAsync(rejets, ct);
            }
            var (ecarts, controles) = await ControleEcarts.ControlerAsync(c.Lecture, cn, tx, domaine, ordre, c.Catalogue, ct);
            if (ecarts.Count > 0)
            {
                await tx.RollbackAsync(ct);
                c.Ecarts.AddRange(ecarts);
                await c.Journal.EcartsAsync(ecarts, ct);
                var motif = $"{ecarts.Count} ecart(s) sur {controles} controle(s) : import du domaine REFUSE, ses lignes annulees";
                await c.Journal.DomaineFinAsync(domaine, rang, "Ecart", motif, ct);
                return new DomaineImporte(domaine, "Ecart", motif, controles);
            }
            await tx.CommitAsync(ct);
            var fini = $"{ordre.Count} table(s), {controles} controle(s), aucun ecart";
            await c.Journal.DomaineFinAsync(domaine, rang, "Fini", fini, ct);
            return new DomaineImporte(domaine, "Fini", fini, controles);
        }
        catch (RefusImport e)
        {
            if (tx.Connection is not null) await tx.RollbackAsync(CancellationToken.None);
            var motif = "refuse, rien n'est garde du domaine : " + string.Join(" ; ", e.Motifs);
            await c.Journal.DomaineFinAsync(domaine, rang, "Refuse", motif, CancellationToken.None);
            return new DomaineImporte(domaine, "Refuse", motif, 0);
        }
        catch (Exception e)
        {
            if (tx.Connection is not null) await tx.RollbackAsync(CancellationToken.None);
            await c.Journal.DomaineFinAsync(domaine, rang, "Interrompu", $"rien n'est garde du domaine : {e.Message}", CancellationToken.None);
            throw;
        }
    }

    /// <summary>Le controle seul d'un domaine : rien n'est ecrit dans ses tables.</summary>
    private static async Task<DomaineImporte> ControlerDomaineAsync(Contexte c, string domaine, int rang, List<RegleImport> ordre, bool importe, CancellationToken ct)
    {
        await c.Journal.DomaineAsync(domaine, rang, ct);
        await using var cn = new SqlConnection(c.Options.ConnexionV3);
        await cn.OpenAsync(ct);
        foreach (var r in ordre)
        {
            var t = c.Catalogue[r.Table.Cible];
            await using var cmd = new SqlCommand($"SELECT COUNT_BIG(*) FROM {t.NomSql} WHERE IdV2 IS NOT NULL{(r.Table.TableV2 is null ? "" : " AND TableV2 = @t")};", cn) { CommandTimeout = 0 };
            if (r.Table.TableV2 is not null) cmd.Parameters.Add(new SqlParameter("@t", SqlDbType.NVarChar, 128) { Value = r.Table.TableV2 });
            var n = (long)(await cmd.ExecuteScalarAsync(ct))!;
            c.Tables.Add(new TableImportee(domaine, r.Table.Nom, n, n, 0, 0));
        }
        var (ecarts, controles) = await ControleEcarts.ControlerAsync(c.Lecture, cn, null, domaine, ordre, c.Catalogue, ct);
        c.Ecarts.AddRange(ecarts);
        await c.Journal.EcartsAsync(ecarts, ct);
        var etat = ecarts.Count > 0 ? "Ecart" : "Fini";
        var motif = $"{controles} controle(s), {ecarts.Count} ecart(s){(importe ? "" : " ; domaine jamais importe dans cette base V3")}";
        await c.Journal.DomaineFinAsync(domaine, rang, etat, motif, ct);
        return new DomaineImporte(domaine, etat, motif, controles);
    }

    /// <summary>
    /// Une table neuve : la source lue dans l'instantane, les liens traduits, les lignes ecrites par paquets (SqlBulkCopy, contraintes
    /// VERIFIEES : sans CheckConstraints, SQL Server marquerait les cles etrangeres non fiables, contre la regle R3). Un paquet refuse par la
    /// base est rejoue ligne a ligne, chacune sous un point de sauvegarde : les lignes refusees sont rejetees avec le message de SQL Server.
    /// </summary>
    private static async Task<(TableImportee, List<Rejet>)> EcrireTableAsync(Contexte c, SqlConnection cn, SqlTransaction tx, string domaine, RegleImport r,
                                                                             CacheLiens liens, CancellationToken ct)
    {
        var chrono = Stopwatch.StartNew();
        var t = c.Catalogue[r.Table.Cible];
        LectureV2.ExigerLecture(r.Table.Source);
        await using var cmd = new SqlCommand(r.Table.Source, c.Lecture) { CommandTimeout = 0 };
        await using var lecteur = await cmd.ExecuteReaderAsync(ct);
        var noms = Enumerable.Range(0, lecteur.FieldCount).Select(lecteur.GetName).ToList();
        var refus = new List<string>();
        static bool Egal(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        foreach (var n in noms.Where(n => t.Colonne(n) is null)) refus.Add($"{r.Table.Nom} : la source rend la colonne « {n} », absente de {t.Nom}");
        foreach (var n in noms.GroupBy(n => n, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1)) refus.Add($"{r.Table.Nom} : la source rend {n.Count()} fois la colonne « {n.Key} »");
        foreach (var n in noms.Where(n => t.Colonne(n) is { Calculee: true })) refus.Add($"{r.Table.Nom} : la source rend « {n} », colonne calculee ou identite de {t.Nom}");
        if (!noms.Any(n => Egal(n, "IdV2"))) refus.Add($"{r.Table.Nom} : la source ne rend pas IdV2 (regles.md R9)");
        if (r.Table.TableV2 is not null && noms.Any(n => Egal(n, "TableV2"))) refus.Add($"{r.Table.Nom} : TableV2 est ecrite par le moteur (TableImport.TableV2), pas par la source");
        foreach (var col in t.Colonnes.Where(x => !x.Nulle && !x.Remplie && !noms.Any(n => Egal(n, x.Nom)) && !(r.Table.TableV2 is not null && Egal(x.Nom, "TableV2"))))
            refus.Add($"{r.Table.Nom} : la colonne obligatoire {t.Nom}.{col.Nom} n'est pas rendue par la source");
        foreach (var l in r.Table.Liens.Where(l => !noms.Any(n => Egal(n, l.Colonne)))) refus.Add($"{r.Table.Nom} : le lien {l.Colonne} n'est pas rendu par la source");
        if (refus.Count > 0) throw new RefusImport(refus);

        var colonnes = noms.Select(n => t.Colonne(n)!.Nom).ToList();
        var paquet = new DataTable();
        foreach (var col in colonnes) paquet.Columns.Add(col, typeof(object));
        if (r.Table.TableV2 is not null) paquet.Columns.Add(t.Colonne("TableV2")!.Nom, typeof(object));
        var iIdV2 = colonnes.FindIndex(n => Egal(n, "IdV2"));
        var traduits = new List<(int Index, LienImport Lien, CleV3 Cle, Dictionary<string, object> Carte)>();
        foreach (var l in r.Table.Liens)
        {
            var cle = t.Cles.First(k => Egal(k.Colonne, l.Colonne));
            traduits.Add((colonnes.FindIndex(n => Egal(n, l.Colonne)), l, cle,
                          await liens.CarteAsync(c.Catalogue[cle.Visee], cle.ColonneVisee, l.TableV2Visee, ct)));
        }

        using var bulk = new SqlBulkCopy(cn, SqlBulkCopyOptions.CheckConstraints | SqlBulkCopyOptions.KeepNulls, tx)
        {
            DestinationTableName = t.NomSql, BulkCopyTimeout = 0,
        };
        foreach (DataColumn col in paquet.Columns) bulk.ColumnMappings.Add(col.ColumnName, col.ColumnName);

        long lues = 0, ecrites = 0, rejetees = 0;
        var rejets = new List<Rejet>();
        void Rejeter(object? idV2, string motif)
        {
            rejetees++;
            if (rejets.Count < JournalImport.RejetsParTable) rejets.Add(new Rejet(t.Nom, ValeurImport.Exacte(idV2), motif));
        }
        async Task EcrireAsync()
        {
            if (paquet.Rows.Count == 0) return;
            tx.Save("paquet");
            try
            {
                await bulk.WriteToServerAsync(paquet, ct);
                ecrites += paquet.Rows.Count;
            }
            catch (Exception e) when (e is SqlException or InvalidOperationException)
            {
                tx.Rollback("paquet");
                var seule = paquet.Clone();
                foreach (DataRow ligne in paquet.Rows)
                {
                    seule.Clear();
                    seule.ImportRow(ligne);
                    tx.Save("ligne");
                    try
                    {
                        await bulk.WriteToServerAsync(seule, ct);
                        ecrites++;
                    }
                    catch (Exception refusee) when (refusee is SqlException or InvalidOperationException)
                    {
                        tx.Rollback("ligne");
                        Rejeter(ligne[iIdV2], "refusee par la base V3 : " + refusee.Message);
                    }
                }
            }
            paquet.Clear();
        }

        var valeurs = new object[colonnes.Count];
        while (await lecteur.ReadAsync(ct))
        {
            lues++;
            lecteur.GetValues(valeurs);
            if (valeurs[iIdV2] is DBNull) { Rejeter(null, "IdV2 vide : la source ne donne pas la cle V2 de la ligne"); continue; }
            string? motif = null;
            var ligne = paquet.NewRow();
            for (var i = 0; i < valeurs.Length; i++) ligne[i] = valeurs[i];
            foreach (var (i, l, cle, carte) in traduits)
            {
                if (valeurs[i] is DBNull) continue;
                var visee = ValeurImport.Cle(valeurs[i])!;
                if (carte.TryGetValue(visee, out var id)) ligne[i] = id;
                else
                {
                    motif = $"lien {l.Colonne} : aucune ligne de {cle.Visee}{(l.TableV2Visee is null ? "" : $" ({l.TableV2Visee})")} n'a l'IdV2 {visee}";
                    break;
                }
            }
            if (motif is not null) { Rejeter(valeurs[iIdV2], motif); continue; }
            if (r.Table.TableV2 is not null) ligne[colonnes.Count] = r.Table.TableV2;
            paquet.Rows.Add(ligne);
            if (paquet.Rows.Count >= c.Options.TailleLot) await EcrireAsync();
        }
        await EcrireAsync();
        return (new TableImportee(domaine, r.Table.Nom, lues, ecrites, rejetees, chrono.ElapsedMilliseconds), rejets);
    }

    /// <summary>La traduction des liens : IdV2 d'une table visee -> sa cle V3, lue une fois par domaine dans sa transaction (les lignes
    /// ecrites par ce domaine y sont).</summary>
    private sealed class CacheLiens(SqlConnection cn, SqlTransaction tx)
    {
        private readonly Dictionary<string, Dictionary<string, object>> Cartes = new(StringComparer.OrdinalIgnoreCase);

        public async Task<Dictionary<string, object>> CarteAsync(TableV3 visee, string colonneVisee, string? tableV2, CancellationToken ct)
        {
            var cle = $"{visee.Nom}|{colonneVisee}|{tableV2}";
            if (Cartes.TryGetValue(cle, out var carte)) return carte;
            carte = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            await using var cmd = new SqlCommand($"SELECT IdV2, {TableV3.Q(colonneVisee)} FROM {visee.NomSql} WHERE IdV2 IS NOT NULL{(tableV2 is null ? "" : " AND TableV2 = @t")};",
                                                 cn, tx) { CommandTimeout = 0 };
            if (tableV2 is not null) cmd.Parameters.Add(new SqlParameter("@t", SqlDbType.NVarChar, 128) { Value = tableV2 });
            await using var l = await cmd.ExecuteReaderAsync(ct);
            while (await l.ReadAsync(ct)) carte[ValeurImport.Cle(l.GetValue(0))!] = l.GetValue(1);
            return Cartes[cle] = carte;
        }
    }

    private static async Task<ApercuV2> ApercuAsync(SqlConnection lecture, CancellationToken ct)
    {
        const string sql = "SELECT COUNT(*), ISNULL(SUM(p.Lignes), 0) FROM sys.tables t " +
                           "LEFT JOIN (SELECT object_id, SUM(rows) AS Lignes FROM sys.partitions WHERE index_id IN (0, 1) GROUP BY object_id) p " +
                           "ON p.object_id = t.object_id WHERE t.is_ms_shipped = 0";
        LectureV2.ExigerLecture(sql);
        await using var cmd = new SqlCommand(sql, lecture);
        await using var l = await cmd.ExecuteReaderAsync(ct);
        await l.ReadAsync(ct);
        return new ApercuV2(l.GetInt32(0), l.GetInt64(1));
    }

    /// <summary>Le verrou d'un import dans une base V3 : verrou applicatif de SESSION sur une connexion a part, hors du pool (il tombe avec
    /// le processus). Null s'il est deja tenu.</summary>
    private sealed class Verrou(SqlConnection cn) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            try
            {
                await using var cmd = new SqlCommand("EXEC sp_releaseapplock @Resource = N'rigv3-import', @LockOwner = 'Session';", cn);
                await cmd.ExecuteNonQueryAsync();
            }
            finally { await cn.DisposeAsync(); }
        }
    }

    private static async Task<Verrou?> VerrouAsync(string connexionV3, CancellationToken ct)
    {
        var cn = new SqlConnection(new SqlConnectionStringBuilder(connexionV3) { Pooling = false }.ConnectionString);
        await cn.OpenAsync(ct);
        await using var cmd = new SqlCommand("DECLARE @r int; EXEC @r = sp_getapplock @Resource = N'rigv3-import', @LockMode = 'Exclusive', " +
                                             "@LockOwner = 'Session', @LockTimeout = 0; SELECT @r;", cn);
        if (Convert.ToInt32(await cmd.ExecuteScalarAsync(ct)) >= 0) return new Verrou(cn);
        await cn.DisposeAsync();
        return null;
    }
}
