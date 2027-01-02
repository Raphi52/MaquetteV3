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
    /// retirees puis reecrites, dans la meme transaction que les domaines lies : un ecart rend l'ancien import intact). Sans elle, il est refuse.</summary>
    public bool Refaire { get; init; }

    /// <summary>Pour les bases de dev en place (donnees-dev.ps1) : les domaines deja importes sont SAUTES au lieu d'etre refuses, et sans rien de
    /// nouveau rien n'est fait ni journalise. Un domaine importe recoit ses tables nouvelles (migre par sous-domaines), et ses tables deja importees les
    /// lignes que la V2 a en plus (<see cref="LignesEnPlace"/>) ; aucune ligne en place n'est reecrite ni retiree.</summary>
    public bool SeulementNouveaux { get; init; }

    /// <summary>Les regles ; null : celles du serveur (<see cref="DomainesImport.Decouvrir"/>).</summary>
    public IReadOnlyList<IReglesImport>? Regles { get; init; }

    /// <summary>Lignes par paquet ecrit (SqlBulkCopy).</summary>
    public int TailleLot { get; init; } = 10_000;

    /// <summary>Le suivi, une ligne par etape, sans l'heure (la console de l'outil, la sortie de donnees-dev).</summary>
    public Action<string>? Suivre { get; init; }
}

/// <summary>
/// L'IMPORT A SENS UNIQUE D'UNE BASE RIG V2 DANS LE MODELE NEUF DE SA BASE V3 (lot 3 du plan plan-ed72ac5b, 21/12/2026). Il remplacera le
/// transfert (Serveur/Recopie/MoteurTransfert.cs, Outils/Transfert), qui recopie les tables V2 telles quelles dans le schema v2.
///
///  1. Les regles : chaque domaine les declare dans SES fichiers (<see cref="IReglesImport"/>, trouvees par reflexion) ; une faute de
///     declaration est un refus. Chaque regle dit d'ou vient chaque colonne (<see cref="OrigineV2"/>).
///  2. Le journal (imp.Import, IMP-001) est ouvert sous le verrou de la base V3 (un import a la fois). Un domaine deja importe est REFUSE,
///     sauf <see cref="OptionsImport.Refaire"/> (demande explicite) ; une base V3 qui a deja recu une autre base V2 aussi. Un domaine
///     importe qui declare depuis des tables nouvelles, ou une SOURCE de plus pour une table deja remplie (rcs.Adresse recoit les adresses de
///     plusieurs domaines), importe celles-la seules (imp.ImportTable). Une base de dev dont la copie V2 a recu des lignes depuis les recoit aussi, dans la
///     meme transaction et avant les tables qui les visent (<see cref="LignesEnPlace"/>, lot 25).
///  3. Un instantane de la base V2 (Serveur/Recopie/Instantane.cs) : tout est lu dans cet etat fige, sans bloquer la V2.
///  4. Les catalogues des deux bases jugent chaque table neuve AVANT toute ecriture : presente (sa migration jouee), une colonne IdV2 tenue par
///     un index unique (regles.md R9 ; une liste de codes n'a que son Code), un identifiant automatique (R13), une somme declaree pour chaque
///     montant decimal(19,4), chaque lien sur une vraie cle etrangere (R5), chaque colonne ecrite par la source nommee dans la carte, chaque
///     colonne V2 de la carte presente dans la V2. L'ordre des domaines et des tables vient des cles etrangeres de la V3 ; un domaine qui vise un
///     domaine ni importe ni demande est refuse. Un lien d'une table vers elle-meme, ou pris dans une boucle de tables, est mis de cote : sa
///     colonne est ecrite vide, puis remplie en SECOND PASSAGE quand toutes les lignes sont la. Des domaines en boucle s'importent ensemble.
///  5. Chaque domaine (ou groupe de domaines en boucle) dans UNE transaction : ses tables ecrites par paquets (SqlBulkCopy, contraintes
///     verifiees), l'identifiant V2 repris quand la source le rend, les liens traduits par l'IdV2 de la ligne visee -- ou de celle a laquelle
///     elle a ete reunie (imp.Correspondance) ; une ligne non ecrite est REJETEE avec son motif (au journal). Le compteur de chaque table repart
///     apres le dernier numero que la V2 a donne. Puis le CONTROLE DES ECARTS (<see cref="ControleEcarts"/>) dans la meme transaction : un ecart
///     = tout est annule, l'import REFUSE (code 1) ; aucun ecart = valide. Les domaines suivants ne sont pas tentes.
///  6. Fin : totaux et etat au journal, instantane supprime.
/// <see cref="OptionsImport.ControleSeul"/> : les etapes 1 a 4 sans les refus d'un import, puis le controle seul, sans rien ecrire.
/// Banc : tests/ImportCheck. Outil : Outils/Import (RigV3.Import).
/// </summary>
public static class MoteurImport
{
    public static async Task<RapportImport> ImporterAsync(OptionsImport o, CancellationToken ct = default)
    {
        // Sans delai par defaut, pour toutes les commandes de l'import : une vingtaine gardait les 30 s de SQL Server, et un serveur charge coupait le travail sur la
        // premiere venue (controle arrete a la lecture du catalogue, code 4, 01/01/2027 ; ImportCheck G). L'appelant arrete l'import par son jeton.
        o = o with { ConnexionV2 = SansDelai(o.ConnexionV2), ConnexionV3 = SansDelai(o.ConnexionV3) };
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
            return Rapport("Refuse", "la base V3 n'a pas les migrations IMP-001_journal-import et IMP-002_correspondance : lancer Base\\RigV3.Migrations sur elle d'abord");

        var demandes = (o.Domaines ?? declares).Select(d => d.Trim().ToLowerInvariant()).Where(d => d.Length > 0).Distinct().ToList();
        await using var verrou = await VerrouAsync(o, ct);
        if (verrou is not null)
        {
            await JournalImport.CloreLesPerdusAsync(o.ConnexionV3, ct);
            await SupprimerInstantanesPerdusAsync(o, baseV2, ct);
        }
        (regles, var absences) = await TablesRecentes.AdapterAsync(o.ConnexionV2, regles, ct);
        var importes = await JournalImport.ImportesAsync(o.ConnexionV3, ct);
        // Un domaine importe qui declare depuis des tables nouvelles (migre par sous-domaines, lot 5 du plan-ed72ac5b) n'est pas « deja
        // importe » : ses tables nouvelles seules sont importees, les autres restent telles quelles (sauf --refaire, qui les refait toutes).
        var tablesImportees = await JournalImport.TablesImporteesAsync(o.ConnexionV3, ct);
        bool Importe(string d) => importes.Any(i => i.Domaine == d);
        bool DejaImportee(RegleImport r) => Importe(r.Domaine) && tablesImportees.ContainsKey(r.Table.Nom);
        bool Complet(string d) => Importe(d) && regles.Where(r => r.Domaine == d).All(DejaImportee);
        var enPlace = regles.Where(r => DejaImportee(r) && !(o.Refaire && demandes.Contains(r.Domaine))).ToList();
        Dictionary<RegleImport, int> aCompleter = [];
        if (o.SeulementNouveaux && !o.ControleSeul && verrou is not null)
        {
            // Sur la base V2 elle-meme, sans instantane ni journal : le plus souvent il n'y a rien de nouveau.
            if (fautes.Count == 0)
            {
                await using var vivante = new SqlConnection(o.ConnexionV2);
                await vivante.OpenAsync(ct);
                await LignesEnPlace.PreparerAsync(vivante, o.ConnexionV3, enPlace, ct);
                var tables3 = await CatalogueImport.LireAsync(o.ConnexionV3, enPlace.Select(r => r.Table.Cible), ct);
                aCompleter = await LignesEnPlace.ACompleterAsync(vivante, o.ConnexionV3, enPlace.Where(r => demandes.Contains(r.Domaine)), tables3, tablesImportees, ct);
            }
            demandes = [.. demandes.Where(d => !Complet(d) || aCompleter.Keys.Any(r => r.Domaine == d))];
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
            await LignesEnPlace.PreparerAsync(lecture, o.ConnexionV3, enPlace, ct);
            apercu = await ApercuAsync(lecture, ct);
            journal.Dire("base V2", $"{baseV2} : {apercu.Tables} tables, {apercu.Lignes} lignes ; domaines declares : " +
                                    (declares.Count == 0 ? "aucun" : string.Join(", ", declares)));

            foreach (var a in absences) journal.Dire("base V2 plus ancienne", a);

            // 4. Le catalogue de la V3 : les cibles de TOUTES les regles (l'ordre entre domaines en depend), et les tables que leurs liens visent.
            var catalogue = await CatalogueImport.LireAsync(o.ConnexionV3, regles.Select(r => r.Table.Cible), ct);
            var horsRegles = catalogue.Values.SelectMany(t => t.Cles).Select(k => k.Visee).Where(v => !catalogue.ContainsKey(v)).ToList();
            foreach (var (nom, t) in await CatalogueImport.LireAsync(o.ConnexionV3, horsRegles, ct)) catalogue[nom] = t;

            // Les colonnes de la V2 que les cartes nomment (celles de toutes les regles : une ligne V2 peut etre prise par un autre domaine).
            var catalogueV2 = await CatalogueV2.LireAsync(lecture, regles.SelectMany(r => r.Table.Origine is { } o ? o.Jointes.Select(j => j.Table).Prepend(o.Table) : []), ct);

            foreach (var r in regles.Where(r => r.Table.Origine?.HorsListe is not null && catalogue.ContainsKey(r.Table.Cible) && catalogueV2.ContainsKey(r.Table.Origine.Table)))
                catalogue[r.Table.Cible] = catalogue[r.Table.Cible] with { CodesAjoutes = await CodesAjoutesV2.LireAsync(lecture, r.Table.Origine!, ct) };

            var selection = regles.Where(r => demandes.Contains(r.Domaine)
                                              && (o.Refaire || o.ControleSeul || !DejaImportee(r) || aCompleter.ContainsKey(r))).ToList();
            foreach (var d in demandes.Where(d => !o.Refaire && !o.ControleSeul && Importe(d)))
            {
                var siennes = selection.Where(r => r.Domaine == d).ToList();
                var nouvelles = siennes.Where(r => !aCompleter.ContainsKey(r)).Select(r => r.Table.Nom).ToList();
                if (nouvelles.Count > 0) journal.Dire("domaine", $"{d} deja importe : ses tables nouvelles seules ({string.Join(", ", nouvelles)})");
                if (nouvelles.Count < siennes.Count)
                    journal.Dire("complement", $"{d} : la V2 a des lignes de plus depuis l'import, elles s'ajoutent ({string.Join(", ", siennes.Where(aCompleter.ContainsKey).Select(r => $"{r.Table.Nom} +{aCompleter[r]}"))})");
            }
            refus.AddRange(Verifier(selection, catalogue, catalogueV2));
            var sources = refus.Count == 0 ? await SourcesAsync(lecture, selection, catalogue, refus, ct) : [];
            var plan = refus.Count == 0 ? Ordonner(selection, regles, catalogue, sources, o.Refaire, refus) : [];
            if (!o.ControleSeul && refus.Count == 0)
            {
                // fix-ok: cause mesuree le 29/12/2026 (lot 32) : seul le DOMAINE vise etait verifie. « ref » importe avant que ref.Motif y arrive (lot 29), « --refaire rcs »
                // passait ce controle et rejetait les 406 motifs de reclamation un par un.
                foreach (var g in ViseesManquantes(selection, regles, catalogue, tablesImportees).Where(m => importes.Any(i => i.Domaine == m.Visee.Domaine)).GroupBy(m => m.Visee.Domaine))
                    refus.Add($"le domaine {g.Key} est importe, mais pas ses tables nouvelles que vise ce passage ({string.Join(", ", g.Select(m => $"{m.De} -> {m.Visee.Table.Nom}").Distinct())}) : " +
                              $"les importer d'abord (--domaines {g.Key}, sans --refaire)");
                var domaineDe = DomaineDesCibles(regles);
                foreach (var r in plan.SelectMany(g => g.Ordre))
                    foreach (var k in catalogue[r.Table.Cible].Cles)
                        if (domaineDe.TryGetValue(k.Visee, out var e) && e != r.Domaine && !demandes.Contains(e) && !importes.Any(i => i.Domaine == e))
                            refus.Add($"le domaine {r.Domaine} vise le domaine {e} ({r.Table.Cible}.{k.Colonne} -> {k.Visee}), ni importe ni demande : importer {e} d'abord, ou ensemble (--domaines {e},{r.Domaine})");
                // Retirer des lignes que visent celles d'un domaine laisse en place : la base V3 le refuserait en plein import.
                if (o.Refaire)
                    foreach (var (r, k) in from r in regles
                                           where importes.Any(i => i.Domaine == r.Domaine) && !demandes.Contains(r.Domaine) && catalogue.ContainsKey(r.Table.Cible)
                                           from k in catalogue[r.Table.Cible].Cles
                                           where domaineDe.TryGetValue(k.Visee, out var e) && demandes.Contains(e)
                                           select (r, k))
                        refus.Add($"--refaire {domaineDe[k.Visee]} : le domaine {r.Domaine}, deja importe, le vise ({r.Table.Cible}.{k.Colonne} -> {k.Visee}) : refaire les deux ensemble (--domaines {string.Join(",", demandes.Append(r.Domaine))})");
                foreach (var d in demandes.Where(d => !o.Refaire && !o.SeulementNouveaux && Complet(d)))
                    if (importes.Last(i => i.Domaine == d) is var deja)
                        refus.Add($"le domaine {d} est deja importe dans cette base V3 (import {deja.IdImport} du {deja.Fin:yyyy-MM-dd HH:mm}, depuis {deja.BaseV2}) : " +
                                  "--refaire pour le remplacer (demande explicite)");
                foreach (var autre in importes.Select(i => i.BaseV2).Where(b => !string.Equals(b, baseV2, StringComparison.OrdinalIgnoreCase)).Distinct(StringComparer.OrdinalIgnoreCase))
                    refus.Add($"cette base V3 a deja recu la base V2 {autre} (domaines {string.Join(", ", importes.Where(i => i.BaseV2 == autre).Select(i => i.Domaine).Distinct())}) : " +
                              "une base V3 recoit un seul greffe ; repartir d'une base V3 neuve");
                if (!o.Refaire) refus.AddRange(await LignesEnPlaceAsync(lecture, o.ConnexionV3, [.. selection.Where(r => !aCompleter.ContainsKey(r))], catalogue, ct));
            }
            if (refus.Count > 0) throw new RefusImport(refus);

            // 5. Domaine par domaine (un groupe de domaines en boucle a la fois).
            string? arret = null;
            var contexte = new Contexte(o, journal, lecture, catalogue, catalogueV2, regles, tables, ecarts, rejets, [.. aCompleter.Keys], []);
            var rang = 0;
            foreach (var groupe in plan)
            {
                var suivi = new SuiviGroupe(journal, [.. groupe.Domaines.Select(d => (d, ++rang))]);
                if (arret is not null)
                {
                    domaines.AddRange(await suivi.FinirAsync("NonTente", arret, null, ct));
                    continue;
                }
                var faits = o.ControleSeul
                    ? await ControlerGroupeAsync(contexte, groupe, suivi, d => importes.Any(i => i.Domaine == d), ct)
                    : await ImporterGroupeAsync(contexte, groupe, suivi, ct);
                domaines.AddRange(faits);
                if (faits.FirstOrDefault(f => f.Etat != "Fini") is { } rate && !o.ControleSeul)
                    arret = $"non tente : le domaine {rate.Domaine} n'est pas importe ({rate.Etat})";
            }

            // Une base importee avant que ses cles soient automatiques (lots 5 et 6) : ses compteurs repartent eux aussi apres le dernier numero de la V2.
            if (!o.ControleSeul && arret is null) await RecalerEnPlaceAsync(contexte, regles.Except(plan.SelectMany(g => g.Ordre)).Where(r => tablesImportees.ContainsKey(r.Table.Nom)), ct);
            if (!o.ControleSeul && arret is null) await FiabiliserClesAsync(contexte, demandes, ct);

            var etat = domaines.Any(d => d.Etat == "Refuse") ? "Refuse" : domaines.Any(d => d.Etat == "Ecart") ? "Ecart" : "Fini";
            var motif = etat switch
            {
                "Refuse" => string.Join(" ; ", domaines.Where(d => d.Etat == "Refuse").Select(d => $"domaine {d.Domaine} : {d.Motif}")),
                "Ecart" when o.ControleSeul => $"{ecarts.Count} ecart(s) entre la V2 et la V3",
                "Ecart" => $"{ecarts.Count} ecart(s) : import refuse, rien n'est garde du domaine {string.Join(", ", domaines.Where(d => d.Etat == "Ecart").Select(d => d.Domaine))}",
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
            // La commande fautive : un message de SQL Server (« delai expire ») ne la nomme pas.
            journal.Dire("pile", $"{e.StackTrace}");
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

    /// <summary>Les tables neuves declarees qu'aucun import fini n'a remplies dans cette base V3 : un serveur de ce code y lirait du vide. Une table recente (<see cref="TableImport.EstRecente"/>)
    /// n'y est pas : absente de la base V2, elle reste vide a bon droit ; presente, elle est importee avec son domaine.</summary>
    public static async Task<IReadOnlyList<string>> JamaisImporteesAsync(string connexionV3, CancellationToken ct = default)
    {
        var importees = await JournalImport.PresentAsync(connexionV3, ct) ? await JournalImport.TablesImporteesAsync(connexionV3, ct) : [];
        return [.. DomainesImport.Lire(DomainesImport.Decouvrir()).Regles.Where(r => !r.Table.EstRecente).Select(r => r.Table.Nom).Where(n => !importees.ContainsKey(n))];
    }

    /// <summary>
    /// Les domaines deja importes auxquels il manque une table que <paramref name="domaines"/> visent : un domaine migre par sous-domaines a pu declarer depuis une
    /// liste nouvelle. Les importer (<see cref="OptionsImport.SeulementNouveaux"/>) avant de refaire ceux-ci, sinon le moteur refuse.
    /// </summary>
    public static async Task<IReadOnlyList<string>> DomainesACompleterAsync(string connexionV3, IReadOnlyCollection<string> domaines, IReadOnlyList<IReglesImport>? regles = null, CancellationToken ct = default)
    {
        var toutes = DomainesImport.Lire(regles ?? DomainesImport.Decouvrir()).Regles;
        var importees = await JournalImport.TablesImporteesAsync(connexionV3, ct);
        var importes = (await JournalImport.ImportesAsync(connexionV3, ct)).Select(i => i.Domaine).ToHashSet(StringComparer.Ordinal);
        var catalogue = await CatalogueImport.LireAsync(connexionV3, toutes.Select(r => r.Table.Cible), ct);
        // Une table nouvelle peut en viser une autre, d'un troisieme domaine.
        var vus = domaines.ToHashSet(StringComparer.Ordinal);
        while (ViseesManquantes([.. toutes.Where(r => vus.Contains(r.Domaine))], toutes, catalogue, importees).Select(m => m.Visee.Domaine).Where(importes.Contains).Distinct().ToList() is { Count: > 0 } arrivent)
            vus.UnionWith(arrivent);
        return [.. vus.Except(domaines).Order(StringComparer.Ordinal)];
    }

    /// <summary>
    /// <paramref name="domaines"/>, les domaines deja importes dont une table les vise et ceux jamais importes qu'ils visent, de proche en proche : ceux qu'un « --refaire » doit
    /// ecrire avec eux, sinon le moteur refuse.
    /// fix-ok: cause mesuree le 31/12/2026 (plan-30d57fd7, lot 23) : « fac » declare depuis la preparation du jeu (pcol.OperationMesure vise fac.Banque), tout « demandes-a-soi » s'arretait.
    /// </summary>
    public static async Task<IReadOnlyList<string>> DomainesARefaireAsync(string connexionV3, IReadOnlyCollection<string> domaines, IReadOnlyList<IReglesImport>? regles = null, CancellationToken ct = default)
    {
        var toutes = DomainesImport.Lire(regles ?? DomainesImport.Decouvrir()).Regles;
        var importes = (await JournalImport.ImportesAsync(connexionV3, ct)).Select(i => i.Domaine).ToHashSet(StringComparer.Ordinal);
        var catalogue = await CatalogueImport.LireAsync(connexionV3, toutes.Select(r => r.Table.Cible), ct);
        var domaineDe = DomaineDesCibles(toutes);
        var vises = toutes.Where(r => catalogue.ContainsKey(r.Table.Cible)).ToLookup(r => r.Domaine, r => catalogue[r.Table.Cible].Cles.Where(k => domaineDe.ContainsKey(k.Visee)).Select(k => domaineDe[k.Visee]))
                          .ToDictionary(g => g.Key, g => g.SelectMany(d => d).ToHashSet(StringComparer.Ordinal), StringComparer.Ordinal);
        var vus = domaines.ToHashSet(StringComparer.Ordinal);
        while (vises.Keys.Where(d => !vus.Contains(d) && (importes.Contains(d) ? vises[d].Overlaps(vus) : vus.Any(v => vises.TryGetValue(v, out var siens) && siens.Contains(d)))).ToList() is { Count: > 0 } arrivent)
            vus.UnionWith(arrivent);
        return [.. domaines, .. vus.Except(domaines).Order(StringComparer.Ordinal)];
    }

    /// <summary>Chaque lien de <paramref name="selection"/> vers une table qu'une regle remplit, que ce passage n'ecrit pas et qu'aucun import fini n'a remplie : ses lignes seraient toutes rejetees.</summary>
    private static IEnumerable<(string De, RegleImport Visee)> ViseesManquantes(IReadOnlyCollection<RegleImport> selection, IReadOnlyList<RegleImport> regles,
                                                                               IReadOnlyDictionary<string, TableV3> catalogue, IReadOnlyDictionary<string, long> importees)
    {
        static bool Egal(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        return from r in selection
               where catalogue.ContainsKey(r.Table.Cible)
               from l in r.Table.Liens
               from k in catalogue[r.Table.Cible].Cles.Where(k => Egal(k.Colonne, l.Colonne)).Take(1)
               from v in regles
               where Egal(v.Table.Cible, k.Visee) && (l.TableV2Visee is null || l.EstSelonLaLigne || Egal(l.TableV2Visee, v.Table.TableV2))
                     && !selection.Contains(v) && !importees.ContainsKey(v.Table.Nom)
               select ($"{r.Table.Cible}.{l.Colonne}", v);
    }

    /// <summary>L'instantane d'un import coupe (Ctrl+C, poste eteint) reste sur le serveur de la V2, qui y recopie chaque page que la V2 modifie : le journal
    /// en garde le nom, le passage suivant le supprime, verrou tenu. Un instantane qui resiste est dit et n'empeche pas l'import : il est repris au passage d'apres.</summary>
    private static async Task SupprimerInstantanesPerdusAsync(OptionsImport o, string baseV2, CancellationToken ct)
    {
        foreach (var nom in await JournalImport.InstantanesPerdusAsync(o.ConnexionV3, baseV2, ct))
            try
            {
                if (await Instantane.RattacherAsync(o.ConnexionV2, nom, ct) is not { } reste) continue;
                await reste.DisposeAsync();
                o.Suivre?.Invoke($"{"instantane",-10} {nom} supprime : un import coupe l'avait laisse");
            }
            catch (SqlException e)
            {
                o.Suivre?.Invoke($"{"instantane",-10} {nom} NON supprime ({e.Message}) : repris au prochain passage");
            }
    }

    /// <param name="ACompleter">Les regles deja importees qui recoivent les seules lignes que la V3 ne connait pas.</param>
    /// <param name="HorsControle">Par regle, les cles V2 que ce passage n'a ni ecrites ni a controler : deja la, ou ecartees parce que leur ligne a ete supprimee.</param>
    private sealed record Contexte(OptionsImport Options, JournalImport Journal, SqlConnection Lecture, Dictionary<string, TableV3> Catalogue,
                                   Dictionary<string, Dictionary<string, ColonneV2>> CatalogueV2, IReadOnlyList<RegleImport> Toutes,
                                   List<TableImportee> Tables, List<Ecart> Ecarts, List<Rejet> Rejets,
                                   HashSet<RegleImport> ACompleter, Dictionary<RegleImport, HashSet<string>> HorsControle);

    /// <summary>Des domaines importes dans une meme transaction (un seul, sauf boucle entre domaines, ou --refaire de domaines lies), leurs regles dans l'ordre d'ecriture, et les
    /// liens poses en second passage : (table neuve, colonne).</summary>
    private sealed record Groupe(IReadOnlyList<string> Domaines, List<RegleImport> Ordre, HashSet<(string Cible, string Colonne)> Differes)
    {
        public bool EstDiffere(RegleImport r, string colonne) => Differes.Contains((r.Table.Cible.ToLowerInvariant(), colonne.ToLowerInvariant()));
    }

    /// <summary>Le journal des domaines d'un groupe : meme debut, meme fin.</summary>
    private sealed class SuiviGroupe(JournalImport journal, IReadOnlyList<(string Domaine, int Rang)> domaines)
    {
        public int Rang(string domaine) => domaines.First(d => d.Domaine == domaine).Rang;

        public async Task CommencerAsync(CancellationToken ct)
        {
            foreach (var (d, rang) in domaines) await journal.DomaineAsync(d, rang, ct);
        }

        public async Task<List<DomaineImporte>> FinirAsync(string etat, string motif, IReadOnlyDictionary<string, int>? controles, CancellationToken ct,
                                                           Func<string, (string Etat, string Motif)>? parDomaine = null)
        {
            var finis = new List<DomaineImporte>();
            foreach (var (d, rang) in domaines)
            {
                var (e, m) = parDomaine?.Invoke(d) ?? (etat, motif);
                await journal.DomaineFinAsync(d, rang, e, m, ct);
                finis.Add(new DomaineImporte(d, e, m, controles?.GetValueOrDefault(d) ?? 0));
            }
            return finis;
        }
    }

    /// <summary>Ce que les catalogues des deux bases jugent seuls, avant toute ecriture (un motif par faute).</summary>
    private static List<string> Verifier(IReadOnlyList<RegleImport> selection, IReadOnlyDictionary<string, TableV3> catalogue,
                                         IReadOnlyDictionary<string, Dictionary<string, ColonneV2>> catalogueV2)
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
            if (t.Reprise is null) refus.Add($"{t.Nom} : pas de colonne IdV2 (regles.md R9 : la cle V2 de chaque ligne importee), ni de cle primaire Code (une liste de codes)");
            else if (t.AIdV2 && !t.IdV2Unique) refus.Add($"{t.Nom} : aucun index unique sur IdV2 (regles.md § 8 : UX_{t.Nom.Split('.')[1]}_IdV2)");
            if (t.CleSansIdentite)
                refus.Add($"{t.Nom}.{t.ClePrimaire} : cle primaire entiere sans IDENTITY (regles.md R13) : une ligne neuve y reprendrait le numero d'une ligne supprimee");
            refus.AddRange(VerifierOrigine(r.Table, t, catalogueV2));
            if (t.ATableV2 && r.Table.TableV2 is null) refus.Add($"{t.Nom} reunit plusieurs tables V2 (colonne TableV2) : sa regle doit nommer sa TableV2");
            if (!t.ATableV2 && r.Table.TableV2 is not null) refus.Add($"{r.Table.Nom} : TableV2 declaree, mais {t.Nom} n'a pas de colonne TableV2");
            foreach (var c in t.Colonnes.Where(c => c.EstMontant && !r.Table.Sommes.Any(s => Egal(s.Colonne, c.Nom))))
                refus.Add($"{t.Nom}.{c.Nom} : montant (decimal(19,4)) sans controle de somme (TableImport.Sommes)");
            foreach (var c in r.Table.Sommes.Select(s => s.Colonne).Concat(r.Table.Numeros.Select(n => n.Colonne)).Concat(r.Table.Liens.Select(l => l.Colonne)).Where(c => t.Colonne(c) is null))
                refus.Add($"{r.Table.Nom} : controle sur la colonne « {c} », absente de {t.Nom}");
            foreach (var l in r.Table.Liens.Where(l => t.Colonne(l.Colonne) is not null))
            {
                var cle = t.Cles.FirstOrDefault(k => Egal(k.Colonne, l.Colonne));
                if (cle is null) refus.Add($"{t.Nom}.{l.Colonne} : lien declare sans cle etrangere d'une colonne dans la base V3 (regles.md R5)");
                else if (!catalogue.TryGetValue(cle.Visee, out var visee) || visee.Reprise is null)
                    refus.Add($"{t.Nom}.{l.Colonne} : la table visee {cle.Visee} n'a pas de colonne IdV2, le lien V2 ne s'y traduit pas");
                else if (visee.ATableV2 != (l.TableV2Visee is not null))
                    refus.Add($"{t.Nom}.{l.Colonne} : {(visee.ATableV2 ? $"{visee.Nom} reunit plusieurs tables V2, le lien doit nommer sa TableV2Visee" : $"TableV2Visee declaree, mais {visee.Nom} n'a pas de colonne TableV2")}");
            }
        }
        return refus;
    }

    /// <summary>La carte d'une regle, confrontee aux deux bases : sa table V2, sa cle et chaque colonne y sont, et une reunion a une ligne V3 a nommer.</summary>
    private static IEnumerable<string> VerifierOrigine(TableImport table, TableV3 t, IReadOnlyDictionary<string, Dictionary<string, ColonneV2>> catalogueV2)
    {
        var o = table.Origine!;
        if (!catalogueV2.TryGetValue(o.Table, out var colonnes))
        {
            yield return $"{table.Nom} : la table V2 {o.Table} de sa carte n'est pas dans la base V2";
            yield break;
        }
        foreach (var c in o.Cles.Concat(o.Colonnes.Select(c => c.V2).Where(c => c.Length > 0)).Concat(o.ColonnesEcartees.Select(e => e.V2)).Where(c => !colonnes.ContainsKey(c)).Distinct())
            yield return $"{table.Nom} : la carte nomme {o.Table}.{c}, absente de la base V2";
        foreach (var c in o.Colonnes.Where(c => t.Colonne(c.V3) is null)) yield return $"{table.Nom} : la carte remplit la colonne « {c.V3} », absente de {t.Nom}";
        if (o.Reunions.Count > 0 && !t.CleEntiere) yield return $"{table.Nom} : des lignes reunies, mais {t.Nom} n'a pas de cle entiere a leur donner (imp.Correspondance)";
    }

    /// <summary>Les colonnes que rend chaque source (sans en lire une ligne), jugees contre la table neuve et contre la carte.</summary>
    private static async Task<Dictionary<RegleImport, List<string>>> SourcesAsync(SqlConnection lecture, IReadOnlyList<RegleImport> selection,
        IReadOnlyDictionary<string, TableV3> catalogue, List<string> refus, CancellationToken ct)
    {
        static bool Egal(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        var sources = new Dictionary<RegleImport, List<string>>();
        foreach (var r in selection)
        {
            var t = catalogue[r.Table.Cible];
            var o = r.Table.Origine!;
            LectureV2.ExigerLecture(r.Table.Source);
            var noms = new List<string>();
            await using (var cmd = new SqlCommand(r.Table.Source, lecture) { CommandTimeout = 0 })
            await using (var l = await cmd.ExecuteReaderAsync(CommandBehavior.SchemaOnly, ct))
                noms.AddRange(Enumerable.Range(0, l.FieldCount).Select(l.GetName));
            sources[r] = noms;
            foreach (var n in noms.Where(n => t.Colonne(n) is null)) refus.Add($"{r.Table.Nom} : la source rend la colonne « {n} », absente de {t.Nom}");
            foreach (var n in noms.GroupBy(n => n, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1)) refus.Add($"{r.Table.Nom} : la source rend {n.Count()} fois la colonne « {n.Key} »");
            foreach (var n in noms.Where(n => t.Colonne(n) is { Calculee: true })) refus.Add($"{r.Table.Nom} : la source rend « {n} », colonne calculee de {t.Nom}");
            if (!noms.Any(n => Egal(n, t.Reprise!.Nom))) refus.Add($"{r.Table.Nom} : la source ne rend pas {t.Reprise!.Nom} (regles.md R9)");
            if (r.Table.TableV2 is not null && noms.Any(n => Egal(n, "TableV2"))) refus.Add($"{r.Table.Nom} : TableV2 est ecrite par le moteur (TableImport.TableV2), pas par la source");
            foreach (var n in noms.Where(n => !Egal(n, t.Reprise!.Nom) && !Egal(n, "TableV2") && !o.Colonnes.Any(c => Egal(c.V3, n))))
                refus.Add($"{r.Table.Nom} : la source ecrit « {n} », que la carte ne nomme pas (TableImport.Origine) : sa valeur ne serait pas controlee");
            foreach (var c in o.Colonnes.Where(c => !noms.Any(n => Egal(n, c.V3)))) refus.Add($"{r.Table.Nom} : la carte dit que {c.V2} donne {c.V3}, mais la source ne rend pas {c.V3}");
            foreach (var col in t.Colonnes.Where(x => !x.Nulle && !x.Remplie && !noms.Any(n => Egal(n, x.Nom)) && !(r.Table.TableV2 is not null && Egal(x.Nom, "TableV2"))))
                refus.Add($"{r.Table.Nom} : la colonne obligatoire {t.Nom}.{col.Nom} n'est pas rendue par la source");
        }
        return sources;
    }

    private static Dictionary<string, string> DomaineDesCibles(IReadOnlyList<RegleImport> regles)
        => regles.GroupBy(r => r.Table.Cible, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First().Domaine, StringComparer.OrdinalIgnoreCase);

    /// <summary>Un lien entre deux tables ecrites dans ce passage : la colonne que la source de <paramref name="Cible"/> remplit vise <paramref name="Visee"/>.
    /// <paramref name="Differable"/> : la ligne peut attendre son lien (lien declare, colonne qui accepte NULL).</summary>
    private sealed record Arc(string Cible, string Colonne, string Visee, bool Differable);

    /// <summary>L'ordre de passage : un domaine apres ceux que ses tables visent, une table apres celles qu'elle vise (cles etrangeres de la
    /// V3) ; a egalite, par nom. Des domaines en boucle forment un seul groupe ; avec --refaire, des domaines lies aussi (leurs anciennes lignes
    /// se retirent toutes avant qu'aucune ne soit reecrite : celle qui vise avant celle qui est visee). Un lien d'une table vers elle-meme, et le lien qui ouvre une
    /// boucle de tables, sont poses en second passage ; une boucle dont tous les liens sont obligatoires est un refus nomme.</summary>
    private static List<Groupe> Ordonner(IReadOnlyList<RegleImport> selection, IReadOnlyList<RegleImport> regles, IReadOnlyDictionary<string, TableV3> catalogue,
                                         IReadOnlyDictionary<RegleImport, List<string>> sources, bool refaire, List<string> refus)
    {
        static bool Egal(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        var domaineDe = DomaineDesCibles(regles);
        var ecrites = selection.Select(r => r.Table.Cible).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var arcs = (from r in selection
                    from k in catalogue[r.Table.Cible].Cles
                    where ecrites.Contains(k.Visee) && sources[r].Any(n => Egal(n, k.Colonne))
                    let differable = r.Table.Liens.Any(l => Egal(l.Colonne, k.Colonne)) && catalogue[r.Table.Cible].Colonne(k.Colonne)!.Nulle
                    group differable by (Cible: r.Table.Cible.ToLowerInvariant(), Colonne: k.Colonne.ToLowerInvariant(), Visee: k.Visee.ToLowerInvariant()) into g
                    select new Arc(g.Key.Cible, g.Key.Colonne, g.Key.Visee, g.All(d => d))).ToList();
        foreach (var a in arcs.Where(a => a.Cible == a.Visee && !a.Differable))
            refus.Add($"{a.Cible}.{a.Colonne} vise sa propre table : a declarer en lien (TableImport.Liens), sur une colonne qui accepte NULL le temps du second passage");

        var domaines = selection.Select(r => r.Domaine).Distinct().ToList();
        var plan = new List<Groupe>();
        var voisins = arcs.Select(a => (De: domaineDe[a.Cible], Vers: domaineDe[a.Visee])).Distinct().ToList();
        if (refaire) voisins.AddRange([.. voisins.Select(v => (v.Vers, v.De))]);
        foreach (var enBoucle in Composantes(domaines, d => voisins.Where(v => v.De == d).Select(v => v.Vers)))
        {
            var siennes = selection.Where(r => enBoucle.Contains(r.Domaine)).ToList();
            var cibles = siennes.Select(r => r.Table.Cible.ToLowerInvariant()).Distinct().ToList();
            // fix-ok: cause mesuree le 25/12/2026 : les liens de TOUTES les tables vers elles-memes etaient a chaque groupe, et --refaire vide les liens d'un groupe avant de le retirer :
            // « soc », refait apres « rcs », effacait rcs.Surete.IdSuretePrecedente (13 liens) que « rcs » venait de poser et de controler.
            var differes = arcs.Where(a => a.Cible == a.Visee && cibles.Contains(a.Cible)).Select(a => (a.Cible, a.Colonne)).ToHashSet();
            var ordre = OrdonnerTables(cibles, arcs.Where(a => a.Cible != a.Visee).ToList(), differes, refus);
            // La source qui garde l'identifiant V2 passe la premiere : les autres recoivent ensuite des numeros libres.
            plan.Add(new Groupe(enBoucle, [.. ordre.SelectMany(c => siennes.Where(r => Egal(r.Table.Cible, c))
                                                    .OrderBy(r => !r.Table.ReprendIdentifiant).ThenBy(r => r.Table.TableV2, StringComparer.Ordinal))], differes));
        }
        return plan;
    }

    /// <summary>Les tables dans l'ordre de leurs liens. Une boucle s'ouvre par la table dont tous les liens dans la boucle peuvent attendre (elle existe
    /// des que les liens obligatoires ne bouclent pas entre eux) : ces liens-la vont au second passage.</summary>
    private static List<string> OrdonnerTables(IReadOnlyList<string> tables, IReadOnlyList<Arc> arcs, HashSet<(string, string)> differes, List<string> refus)
    {
        var ordre = new List<string>();
        foreach (var boucle in Composantes(tables, t => arcs.Where(a => a.Cible == t).Select(a => a.Visee)))
        {
            if (boucle.Count == 1) { ordre.Add(boucle[0]); continue; }
            List<Arc> Dedans(string t) => [.. arcs.Where(a => a.Cible == t && boucle.Contains(a.Visee))];
            var premiere = boucle.Where(t => Dedans(t).All(a => a.Differable)).OrderBy(t => Dedans(t).Count).ThenBy(t => t, StringComparer.Ordinal).FirstOrDefault();
            if (premiere is null)
            {
                refus.Add($"boucle de liens obligatoires entre {string.Join(", ", boucle)} ({string.Join(", ", boucle.SelectMany(Dedans).Where(a => !a.Differable).Select(a => $"{a.Cible}.{a.Colonne}"))}) : " +
                          "l'un d'eux doit etre declare en lien, sur une colonne qui accepte NULL");
                ordre.AddRange(boucle);
                continue;
            }
            differes.UnionWith(Dedans(premiere).Select(a => (a.Cible, a.Colonne)));
            ordre.Add(premiere);
            ordre.AddRange(OrdonnerTables([.. boucle.Where(t => t != premiere)], arcs, differes, refus));
        }
        return ordre;
    }

    /// <summary>Les noeuds groupes par boucle (deux noeuds qui se visent l'un l'autre, de proche en proche), un groupe apres ceux qu'il vise ;
    /// a egalite, par nom.</summary>
    private static List<List<string>> Composantes(IReadOnlyList<string> noeuds, Func<string, IEnumerable<string>> vise)
    {
        var directs = noeuds.ToDictionary(n => n, n => vise(n).Where(noeuds.Contains).ToHashSet(StringComparer.Ordinal), StringComparer.Ordinal);
        HashSet<string> Atteints(string n)
        {
            var vus = new HashSet<string>(StringComparer.Ordinal);
            var file = new Queue<string>(directs[n]);
            while (file.TryDequeue(out var x)) if (vus.Add(x)) foreach (var y in directs[x]) file.Enqueue(y);
            return vus;
        }
        var atteints = noeuds.ToDictionary(n => n, Atteints, StringComparer.Ordinal);
        var restants = noeuds.Order(StringComparer.Ordinal).ToList();
        var groupes = new List<List<string>>();
        while (restants.Count > 0)
        {
            // Le premier dont tout ce qu'il atteint encore l'atteint aussi : sa boucle n'attend plus personne.
            var n = restants.First(x => atteints[x].Where(restants.Contains).All(y => y == x || atteints[y].Contains(x)));
            var boucle = restants.Where(y => y == n || (atteints[n].Contains(y) && atteints[y].Contains(n))).ToList();
            groupes.Add(boucle);
            restants.RemoveAll(boucle.Contains);
        }
        return groupes;
    }

    /// <summary>Le nombre de lignes de la table : celles importees de la source de la regle, ou toutes.</summary>
    private static async Task<long> CompterAsync(SqlConnection cn, TableV3 t, string? tableV2, CancellationToken ct, bool toutes = false)
    {
        await using var cmd = new SqlCommand($"SELECT COUNT_BIG(*) FROM {t.NomSql}{(toutes ? "" : $" WHERE {t.Importees(tableV2 is not null)}")};", cn) { CommandTimeout = 0 };
        if (tableV2 is not null) cmd.Parameters.Add(new SqlParameter("@tableV2", SqlDbType.NVarChar, 128) { Value = tableV2 });
        return (long)(await cmd.ExecuteScalarAsync(ct))!;
    }

    /// <summary>Des lignes importees (cle V2 renseignee) deja la sans import fini au journal : refus, plutot que de les doubler. Et une source qui
    /// reprend ses identifiants V2 dans une table deja remplie par une autre : refus si l'un d'eux y est deja pris (les banques des expertises, passees au-dela de 1000 par FAC-003, laissent
    /// leurs numeros a celles du greffe).</summary>
    private static async Task<List<string>> LignesEnPlaceAsync(SqlConnection v2, string connexionV3, IReadOnlyList<RegleImport> selection, IReadOnlyDictionary<string, TableV3> catalogue,
                                                             CancellationToken ct)
    {
        var refus = new List<string>();
        await using var cn = new SqlConnection(connexionV3);
        await cn.OpenAsync(ct);
        foreach (var r in selection)
        {
            var t = catalogue[r.Table.Cible];
            if (await CompterAsync(cn, t, r.Table.TableV2, ct) is var n and > 0)
                refus.Add($"{r.Table.Nom} porte deja {n} ligne(s) importee(s) ({t.Reprise!.Nom} renseigne) : --refaire pour les remplacer");
            else if (r.Table.ReprendIdentifiant && await CompterAsync(cn, t, null, ct, toutes: true) is var m and > 0 && await PremierAsync(cn, t, ct) <= await DernierRepriseAsync(v2, r, t, ct))
                refus.Add($"{r.Table.Nom} reprend l'identifiant V2, mais {t.Nom} porte deja {m} ligne(s) : leurs numeros se chevaucheraient ; importer cette source la premiere (--refaire), ou lui donner des identifiants neufs");
        }
        return refus;
    }

    private static async Task<long> PremierAsync(SqlConnection cn, TableV3 t, CancellationToken ct)
    {
        await using var cmd = new SqlCommand($"SELECT CAST(MIN({SqlNom.Q(t.Identite!.Nom)}) AS bigint) FROM {t.NomSql};", cn) { CommandTimeout = 0 };
        return (long)(await cmd.ExecuteScalarAsync(ct))!;
    }

    /// <summary>Le plus grand identifiant que la source rend, ou que la V2 a donne.</summary>
    private static async Task<long> DernierRepriseAsync(SqlConnection v2, RegleImport r, TableV3 t, CancellationToken ct)
    {
        var sql = $"SELECT CAST(MAX(s.{SqlNom.Q(t.Identite!.Nom)}) AS bigint) FROM ({r.Table.Source}) AS s";
        LectureV2.ExigerLecture(sql);
        await using var cmd = new SqlCommand(sql, v2) { CommandTimeout = 0 };
        var rendu = await cmd.ExecuteScalarAsync(ct) is long n ? n : 0;
        return Math.Max(rendu, await ControleEcarts.DernierIdentifiantV2Async(v2, r.Table.Origine!, t.Identite!.Nom, ct));
    }

    /// <summary>Un groupe (un domaine, ou des domaines en boucle) : une transaction, ses tables dans l'ordre, les liens du second passage, les
    /// compteurs, puis son controle ; valide sans ecart, annule sinon.</summary>
    private static async Task<List<DomaineImporte>> ImporterGroupeAsync(Contexte c, Groupe g, SuiviGroupe suivi, CancellationToken ct)
    {
        var o = c.Options;
        await suivi.CommencerAsync(ct);
        await using var cn = new SqlConnection(o.ConnexionV3);
        await cn.OpenAsync(ct);
        await using var tx = (SqlTransaction)await cn.BeginTransactionAsync(ct);
        try
        {
            if (o.Refaire)
            {
                await ReserverAsync(c, g, cn, tx, ct);
                await RetirerAsync(c, g, cn, tx, ct);
            }
            var liens = new CacheLiens(cn, tx);
            var enAttente = new List<LienDiffere>();
            // Une liste deja importee, qu'une table nouvelle vise : les codes que cette table porte et que la liste n'a pas la completent d'abord.
            var ecrites = g.Ordre.Select(r => r.Table.Cible).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var liste in g.Ordre.SelectMany(r => c.Catalogue[r.Table.Cible].Cles).Select(k => k.Visee).Distinct(StringComparer.OrdinalIgnoreCase)
                                         .Where(v => !ecrites.Contains(v) && c.Catalogue[v].CodesAjoutes.Count > 0))
                await CodesAjoutesV2.EcrireAsync(cn, tx, c.Catalogue[liste], c.Journal, ct);
            for (var i = 0; i < g.Ordre.Count; i++)
            {
                var r = g.Ordre[i];
                // Une ligne ecartee hier peut entrer aujourd'hui (une fiche ajoutee vise son adresse) : ses lignes ecartees se reinscrivent toutes, a la fin.
                if (c.ACompleter.Contains(r)) await Correspondances.OublierAsync(cn, tx, r, ct, ecarteesSeules: true);
                var t = c.Catalogue[r.Table.Cible];
                var adoptees = r.Table.Adopte && c.ACompleter.Contains(r) ? await LignesEnPlace.AdopterAsync(c.Lecture, cn, tx, r, c.Toutes, t, ct) : [];
                var rendus = t.Nom == SocietesArrivees.Personnes && c.ACompleter.Contains(r) ? await SocietesArrivees.CederAsync(c.Lecture, cn, tx, r, t, adoptees, ct) : 0;
                if (adoptees.Count + rendus > 0)
                    c.Journal.Dire("deja la", $"{r.Table.Nom} : {adoptees.Count} ligne(s) d'une autre source deviennent les siennes{(rendus == 0 ? "" : $" ; {rendus} personne(s) d'un autre nom rendent leur SIREN")}");
                var (table, rejets, differes) = await EcrireTableAsync(c, g, cn, tx, r, liens, adoptees, ct);
                enAttente.AddRange(differes);
                if (t.Identite is not null) await RecalerAsync(c, cn, tx, r, t, ct);
                await CodesAjoutesV2.EcrireAsync(cn, tx, t, c.Journal, ct);
                c.Tables.Add(table);
                c.Rejets.AddRange(rejets);
                await c.Journal.TableAsync(table, suivi.Rang(r.Domaine), ct);
                await c.Journal.RejetsAsync(rejets, ct);
                // La table est complete (toutes ses sources) : ses lignes reunies ont leur ligne gardee, les liens qui suivent les suivront.
                if (i + 1 == g.Ordre.Count || !string.Equals(g.Ordre[i + 1].Table.Cible, r.Table.Cible, StringComparison.OrdinalIgnoreCase))
                    foreach (var x in g.Ordre.Where(x => string.Equals(x.Table.Cible, r.Table.Cible, StringComparison.OrdinalIgnoreCase)))
                        await Correspondances.ReunirAsync(c.Lecture, cn, tx, x, t, c.HorsControle.GetValueOrDefault(x), ct);
            }
            foreach (var d in enAttente)
            {
                var rejets = await PoserAsync(c, cn, tx, d, liens, ct);
                c.Rejets.AddRange(rejets);
                await c.Journal.RejetsAsync(rejets, ct);
            }
            foreach (var d in await LiensApresCoupAsync(c, g, ct))
            {
                var rejets = await PoserAsync(c, cn, tx, d, liens, ct);
                c.Rejets.AddRange(rejets);
                await c.Journal.RejetsAsync(rejets, ct);
            }
            var (ecarts, controles) = await ControleEcarts.ControlerAsync(c.Lecture, cn, tx, g.Ordre, c.Toutes, c.Catalogue, c.CatalogueV2, c.HorsControle, ct);
            if (ecarts.Count > 0)
            {
                // Dits avant l'annulation : si elle echoue, le journal porte quand meme la raison du refus.
                c.Ecarts.AddRange(ecarts);
                await c.Journal.EcartsAsync(ecarts, ct);
                await AnnulerAsync(cn, tx);
                return await suivi.FinirAsync("Ecart", $"{ecarts.Count} ecart(s) sur {controles.Values.Sum()} controle(s) : import du domaine REFUSE, ses lignes annulees", controles, ct);
            }
            foreach (var r in g.Ordre) await Correspondances.InscrireAsync(c.Lecture, cn, tx, r, c.Catalogue[r.Table.Cible], c.ACompleter.Contains(r), ct);
            await tx.CommitAsync(ct);
            return await suivi.FinirAsync("Fini", "", controles, ct,
                d => ("Fini", $"{g.Ordre.Count(r => r.Domaine == d)} table(s), {controles[d]} controle(s), aucun ecart"));
        }
        catch (RefusImport e)
        {
            await AnnulerAsync(cn, tx);
            return await suivi.FinirAsync("Refuse", "refuse, rien n'est garde du domaine : " + string.Join(" ; ", e.Motifs), null, CancellationToken.None);
        }
        catch (Exception e)
        {
            await AnnulerAsync(cn, tx);
            await suivi.FinirAsync("Interrompu", $"rien n'est garde du domaine : {e.Message}", null, CancellationToken.None);
            throw;
        }
    }

    /// <summary>
    /// Annule la transaction du groupe, sans limite de duree : SQL Server defait ligne a ligne ce que l'import a ecrit et retire, c'est long par nature.
    /// fix-ok: cause mesuree le 29/12/2026 (lot 32) : SqlTransaction.Rollback n'a que le delai de CONNEXION (15 s ; Microsoft.Data.SqlClient, SqlConnectionInternal.cs,
    /// TdsExecuteTransactionManagerRequest). Un registre de 418 000 lignes refuse pour ses ecarts finissait « Interrompu : delai expire », ses ecarts perdus.
    /// </summary>
    private static async Task AnnulerAsync(SqlConnection cn, SqlTransaction tx)
    {
        // Deja finie, ou connexion perdue : SQL Server l'annule avec la session.
        if (tx.Connection is null || cn.State != ConnectionState.Open) return;
        await using var cmd = new SqlCommand("IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;", cn, tx) { CommandTimeout = 0 };
        await cmd.ExecuteNonQueryAsync(CancellationToken.None);
    }

    /// <summary>--refaire : chaque table du groupe est prise ENTIERE avant son premier effacement, et rendue a la fin de la transaction ; les tables hors du groupe ne sont pas prises.
    /// fix-ok: cause mesuree le 02/01/2027 (plan-30d57fd7, lot 44, ImportCheck --verrous) : SQL Server ne remplace les verrous de ligne par un verrou de table qu'au-dela de 5 000 PAR
    /// INSTRUCTION. Une table effacee source par source (rcs.Identite : 36 sources, 31 de moins de 5 000 lignes) gardait donc un verrou par ligne et par index jusqu'au COMMIT. Ses lignes etaient
    /// deja intouchables pour tous les autres : la table entiere n'y ajoute que celles que l'import n'a pas encore reprises.</summary>
    private static async Task ReserverAsync(Contexte c, Groupe g, SqlConnection cn, SqlTransaction tx, CancellationToken ct)
    {
        foreach (var table in g.Ordre.Select(r => c.Catalogue[r.Table.Cible].NomSql).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            await using var cmd = new SqlCommand($"DECLARE @n int; SELECT TOP (1) @n = 1 FROM {table} WITH (TABLOCKX, HOLDLOCK);", cn, tx) { CommandTimeout = 0 };
            await cmd.ExecuteNonQueryAsync(ct);
        }
    }

    /// <summary>--refaire : les lignes importees du groupe retirees, les tables qui visent d'abord ; les liens du second passage sont vides avant
    /// (une boucle n'a pas de bon ordre de retrait). Une ligne que vise encore une ligne qui reste -- creee dans la V3, ou d'une table hors de l'import -- est
    /// gardee avec son identifiant ; <see cref="EcrireTableAsync"/> la reecrit sur place.
    /// fix-ok: cause mesuree le 22/12/2026 (imp.Import 17) : l'adresse d'un compte cree en dev tenait un pays, le DELETE arretait tout sur FK_Adresse_Pays (code 4).</summary>
    private static async Task RetirerAsync(Contexte c, Groupe g, SqlConnection cn, SqlTransaction tx, CancellationToken ct)
    {
        // Lu une fois : chaque cle etrangere, sous la forme « NOT EXISTS (une ligne qui vise celle-ci) », par table visee.
        // FORCESEEK des qu'un index commence par la cle. fix-ok: cause mesuree le 31/12/2026 (plan-30d57fd7, lot 23) : les tables qui visent viennent d'etre videes dans la meme
        // transaction ; SQL Server les croit d'une ligne et les lisait en ENTIER pour chaque ligne retiree, or leurs lignes retirees y restent jusqu'au COMMIT (une trentaine de
        // tables par identite : 511 s pour rcs.Identite (PARTIE), 263 s pour 8 421 mandataires). OPTION (HASH JOIN) sur tout le DELETE : refuse par SQL Server (erreur 8622).
        var visees = new List<(string Table, string Libre)>();
        await using (var cles = new SqlCommand("""
            SELECT CONCAT(OBJECT_SCHEMA_NAME(k.referenced_object_id), N'.', OBJECT_NAME(k.referenced_object_id)),
                   CONCAT(N' AND NOT EXISTS (SELECT 1 FROM ', QUOTENAME(OBJECT_SCHEMA_NAME(k.parent_object_id)), N'.', QUOTENAME(OBJECT_NAME(k.parent_object_id)), N' AS p', IIF(x.Ouvre = 1, N' WITH (FORCESEEK)', N''), N' WHERE ',
                          STRING_AGG(CONCAT(N'p.', QUOTENAME(COL_NAME(kc.parent_object_id, kc.parent_column_id)), N' = e.', QUOTENAME(COL_NAME(kc.referenced_object_id, kc.referenced_column_id))), N' AND '), N')')
            FROM sys.foreign_keys AS k JOIN sys.foreign_key_columns AS kc ON kc.constraint_object_id = k.object_id
            OUTER APPLY (SELECT TOP (1) 1 AS Ouvre FROM sys.indexes AS i JOIN sys.index_columns AS ic ON ic.object_id = i.object_id AND ic.index_id = i.index_id AND ic.key_ordinal = 1
                         JOIN sys.foreign_key_columns AS c1 ON c1.constraint_object_id = k.object_id AND c1.parent_column_id = ic.column_id
                         WHERE i.object_id = k.parent_object_id AND i.type IN (1, 2) AND i.is_disabled = 0
                           AND (i.has_filter = 0 OR i.filter_definition = CONCAT(N'(', QUOTENAME(COL_NAME(ic.object_id, ic.column_id)), N' IS NOT NULL)'))) AS x
            GROUP BY k.object_id, k.referenced_object_id, k.parent_object_id, x.Ouvre;
            """, cn, tx) { CommandTimeout = 0 })
        await using (var l = await cles.ExecuteReaderAsync(ct))
            while (await l.ReadAsync(ct)) visees.Add((l.GetString(0), l.GetString(1)));
        foreach (var (cible, colonne) in g.Differes)
        {
            var t = c.Catalogue[cible];
            await using var vider = new SqlCommand($"UPDATE {t.NomSql} SET {SqlNom.Q(t.Colonne(colonne)!.Nom)} = NULL WHERE {t.Importees(false)} AND {SqlNom.Q(t.Colonne(colonne)!.Nom)} IS NOT NULL;", cn, tx) { CommandTimeout = 0 };
            await vider.ExecuteNonQueryAsync(ct);
        }
        foreach (var r in Enumerable.Reverse(g.Ordre))
        {
            var t = c.Catalogue[r.Table.Cible];
            await Correspondances.OublierAsync(cn, tx, r, ct);
            var libre = string.Concat(visees.Where(v => string.Equals(v.Table, t.Nom, StringComparison.OrdinalIgnoreCase)).Select(v => v.Libre));
            await using var cmd = new SqlCommand($"DELETE e FROM {t.NomSql} AS e WHERE {(t with { CodesAjoutes = [] }).Importees(r.Table.TableV2 is not null, "e.")}{libre};", cn, tx) { CommandTimeout = 0 };
            if (r.Table.TableV2 is not null) cmd.Parameters.Add(new SqlParameter("@tableV2", SqlDbType.NVarChar, 128) { Value = r.Table.TableV2 });
            var n = await cmd.ExecuteNonQueryAsync(ct);
            var gardees = await LignesEnPlace.PorteesAsync(cn, tx, r, t, ct);
            await LignesEnPlace.PrefererAsync(c.Lecture, r, gardees, ct);
            c.Journal.Dire("refaire", $"{r.Table.Nom} : {n} ligne(s) importee(s) retiree(s) (annule avec le domaine s'il est refuse)" +
                                      (gardees.Count == 0 ? "" : $" ; {gardees.Count} gardee(s) et reecrite(s) sur place : une ligne creee dans la V3 les vise"));
        }
    }

    /// <summary>Le compteur de la table repart apres le dernier numero donne, en place ou par la V2 -- meme si la ligne qui l'a porte a ete supprimee
    /// depuis (regles.md R13). Un compteur deja plus loin n'est jamais ramene en arriere.</summary>
    private static async Task RecalerAsync(Contexte c, SqlConnection cn, SqlTransaction? tx, RegleImport r, TableV3 t, CancellationToken ct)
    {
        var id = t.Identite!;
        async Task<long> Lire(string sql)
        {
            await using var cmd = new SqlCommand(sql, cn, tx) { CommandTimeout = 0 };
            return await cmd.ExecuteScalarAsync(ct) is var v and not null and not DBNull ? Convert.ToInt64(v, System.Globalization.CultureInfo.InvariantCulture) : 0;
        }
        // Le dernier IdV2 aussi, quand la ligne a un identifiant neuf : « ISNULL(IdV2, Id) » (rcs.Dossier.NumeroNonInscrit) ne designe jamais deux lignes.
        var dernierV2 = r.Table.ReprendIdentifiant ? await ControleEcarts.DernierIdentifiantV2Async(c.Lecture, r.Table.Origine!, id.Nom, ct)
                      : t.Colonne("IdV2") is { Type: "int" } ? await Lire($"SELECT MAX(IdV2) FROM {t.NomSql};") : 0;
        var suivant = 1 + Math.Max(await Lire($"SELECT MAX({SqlNom.Q(id.Nom)}) FROM {t.NomSql};"), dernierV2);
        if (await Lire(ControleEcarts.ProchainIdentifiant(t)) >= suivant) return;
        // RESEED n : une table qui n'a jamais donne de numero donnera n, les autres n + 1 (mesure le 21/12/2026, SQL Server 2022).
        var vierge = await Lire($"SELECT CASE WHEN last_value IS NULL THEN 1 ELSE 0 END FROM sys.identity_columns WHERE object_id = OBJECT_ID(N'{t.Nom}');") == 1;
        await using var recaler = new SqlCommand($"DBCC CHECKIDENT (N'{t.Nom}', RESEED, {(vierge ? suivant : suivant - 1)}) WITH NO_INFOMSGS;", cn, tx) { CommandTimeout = 0 };
        await recaler.ExecuteNonQueryAsync(ct);
    }

    /// <summary>Le compteur de chaque table deja importee qui reprend l'identifiant V2, releve au besoin (<see cref="RecalerAsync"/>) ; aucune ligne n'est touchee.</summary>
    private static async Task RecalerEnPlaceAsync(Contexte c, IEnumerable<RegleImport> regles, CancellationToken ct)
    {
        await using var cn = new SqlConnection(c.Options.ConnexionV3);
        await cn.OpenAsync(ct);
        foreach (var r in regles.Where(r => r.Table.ReprendIdentifiant))
            if (c.Catalogue.GetValueOrDefault(r.Table.Cible) is { Identite: not null } t) await RecalerAsync(c, cn, null, r, t, ct);
    }

    /// <summary>
    /// Les cles etrangeres qu'une migration a posees SANS relire les lignes (WITH NOCHECK) : elle les pose sur une table deja importee, vers une table que ce
    /// passage vient de remplir (RCS-005 : une diligence et son action). Les lignes sont relues ici, et la cle redevient fiable (regles.md R3). Une cle qu'une ligne
    /// contredit reste comme elle est -- elle tient deja toute ecriture nouvelle -- et le journal le dit : une ligne creee en V3 avant ce passage, que la V2 n'a pas.
    /// </summary>
    private static async Task FiabiliserClesAsync(Contexte c, IEnumerable<string> domaines, CancellationToken ct)
    {
        await using var cn = new SqlConnection(c.Options.ConnexionV3);
        await cn.OpenAsync(ct);
        var cles = new List<(string Schema, string Table, string Cle)>();
        await using (var cmd = new SqlCommand("SELECT OBJECT_SCHEMA_NAME(parent_object_id), OBJECT_NAME(parent_object_id), name FROM sys.foreign_keys WHERE is_not_trusted = 1 AND is_disabled = 0 ORDER BY name;", cn))
        await using (var l = await cmd.ExecuteReaderAsync(ct))
            while (await l.ReadAsync(ct)) cles.Add((l.GetString(0), l.GetString(1), l.GetString(2)));
        foreach (var (schema, table, cle) in cles.Where(k => domaines.Contains(k.Schema, StringComparer.OrdinalIgnoreCase)))
            try
            {
                await using var relire = new SqlCommand($"ALTER TABLE {SqlNom.Q(schema)}.{SqlNom.Q(table)} WITH CHECK CHECK CONSTRAINT {SqlNom.Q(cle)};", cn) { CommandTimeout = 0 };
                await relire.ExecuteNonQueryAsync(ct);
                c.Journal.Dire("cles", $"{schema}.{table}.{cle} : lignes relues, cle fiable");
            }
            catch (SqlException e) when (e.Number == 547)
            {
                c.Journal.Dire("cles", $"{schema}.{table}.{cle} reste NON FIABLE : une ligne en place vise une ligne que la V2 n'a pas ({e.Message.Split('\n')[0].Trim()})");
            }
    }

    /// <summary>Le controle seul d'un groupe : rien n'est ecrit dans ses tables.</summary>
    private static async Task<List<DomaineImporte>> ControlerGroupeAsync(Contexte c, Groupe g, SuiviGroupe suivi, Func<string, bool> importe, CancellationToken ct)
    {
        await suivi.CommencerAsync(ct);
        await using var cn = new SqlConnection(c.Options.ConnexionV3);
        await cn.OpenAsync(ct);
        foreach (var r in g.Ordre)
        {
            var n = await CompterAsync(cn, c.Catalogue[r.Table.Cible], r.Table.TableV2, ct);
            c.Tables.Add(new TableImportee(r.Domaine, r.Table.Nom, n, n, 0, 0));
        }
        var (ecarts, controles) = await ControleEcarts.ControlerAsync(c.Lecture, cn, null, g.Ordre, c.Toutes, c.Catalogue, c.CatalogueV2, c.HorsControle, ct);
        c.Ecarts.AddRange(ecarts);
        await c.Journal.EcartsAsync(ecarts, ct);
        return await suivi.FinirAsync("Fini", "", controles, ct, d =>
        {
            var siens = ecarts.Count(e => e.Domaine == d);
            return (siens > 0 ? "Ecart" : "Fini", $"{controles[d]} controle(s), {siens} ecart(s){(importe(d) ? "" : " ; domaine jamais importe dans cette base V3")}");
        });
    }

    /// <summary>Un lien pose en second passage : les lignes ecrites, et la ligne V2 que chacune vise.</summary>
    private sealed record LienDiffere(RegleImport Regle, LienImport Lien, CleV3 Cle, List<(object IdV2, string Visee)> Paires);

    /// <summary>
    /// LES LIENS POSES APRES COUP (lot 26, 23/12/2026) : une table importee hier vise une table V2 que ce passage importe seulement (une action et son non-inscrit,
    /// rcs.Action.IdNonInscrit). La migration qui a cree la cle etrangere a vide la colonne ; les lignes importees retrouvent ici la ligne V3 que leur ligne V2 vise. Une
    /// valeur deja posee, par un agent, n'est pas touchee (<see cref="PoserAsync"/>).
    /// </summary>
    private static async Task<List<LienDiffere>> LiensApresCoupAsync(Contexte c, Groupe g, CancellationToken ct)
    {
        var arrivees = g.Ordre.Where(r => r.Table.TableV2 is not null && !c.ACompleter.Contains(r)).Select(r => (r.Table.Cible, r.Table.TableV2)).ToHashSet();
        var liens = new List<LienDiffere>();
        foreach (var r in c.Toutes.Where(r => g.Domaines.Contains(r.Domaine) && !g.Ordre.Contains(r) && c.Catalogue.ContainsKey(r.Table.Cible)))
            foreach (var l in r.Table.Liens.Where(l => l.TableV2Visee is not null))
            {
                if (c.Catalogue[r.Table.Cible].Cles.FirstOrDefault(k => string.Equals(k.Colonne, l.Colonne, StringComparison.OrdinalIgnoreCase)) is not { } cle
                    || !(l.EstSelonLaLigne ? arrivees.Any(a => a.Cible == cle.Visee) : arrivees.Contains((cle.Visee, l.TableV2Visee)))) continue;
                LectureV2.ExigerLecture(l.SourceV2);
                var paires = new List<(object, string)>();
                await using var cmd = new SqlCommand(l.SourceV2, c.Lecture) { CommandTimeout = 0 };
                await using var lecteur = await cmd.ExecuteReaderAsync(ct);
                while (await lecteur.ReadAsync(ct))
                    if (lecteur.GetValue(1) is not DBNull and var visee) paires.Add((lecteur.GetValue(0), ValeurImport.Cle(visee)!));
                if (paires.Count > 0) liens.Add(new LienDiffere(r, l, cle, paires));
            }
        return liens;
    }

    /// <summary>Le second passage : toutes les lignes sont la, chaque lien mis de cote est pose. Un lien dont la ligne visee manque laisse sa colonne
    /// vide et le dit au journal ; le controle en fait un ecart.</summary>
    private static async Task<List<Rejet>> PoserAsync(Contexte c, SqlConnection cn, SqlTransaction tx, LienDiffere d, CacheLiens liens, CancellationToken ct)
    {
        var t = c.Catalogue[d.Regle.Table.Cible];
        var carte = await liens.CarteAsync(c.Catalogue[d.Cle.Visee], d.Cle.ColonneVisee, d.Lien.TableV2Visee, ct);
        var rejets = new List<Rejet>();
        var paires = new DataTable();
        paires.Columns.Add("Ligne", typeof(object));
        paires.Columns.Add("Vise", typeof(object));
        foreach (var (idV2, visee) in d.Paires)
            if (carte.TryGetValue(visee, out var id)) paires.Rows.Add(idV2, id);
            else if (rejets.Count < JournalImport.RejetsParTable)
                rejets.Add(new Rejet(t.Nom, ValeurImport.Exacte(idV2), "ecrite sans son lien (second passage) : " + LienAbsent(d.Lien, d.Cle, visee)));
        async Task ExecuterAsync(string sql)
        {
            await using var cmd = new SqlCommand(sql, cn, tx) { CommandTimeout = 0 };
            if (d.Regle.Table.TableV2 is { } source) cmd.Parameters.Add(new SqlParameter("@tableV2", SqlDbType.NVarChar, 128) { Value = source });
            await cmd.ExecuteNonQueryAsync(ct);
        }
        var colonne = SqlNom.Q(t.Colonne(d.Lien.Colonne)!.Nom);
        // Une table temporaire du type exact des deux colonnes. Creee sans parametre : avec un parametre, elle vivrait le temps de la commande.
        await using (var creer = new SqlCommand($"SELECT TOP (0) {t.SqlReprise} AS Ligne, {colonne} AS Vise INTO #lien FROM {t.NomSql};", cn, tx)) await creer.ExecuteNonQueryAsync(ct);
        using (var bulk = new SqlBulkCopy(cn, SqlBulkCopyOptions.Default, tx) { DestinationTableName = "#lien", BulkCopyTimeout = 0 })
        {
            bulk.ColumnMappings.Add("Ligne", "Ligne");
            bulk.ColumnMappings.Add("Vise", "Vise");
            await bulk.WriteToServerAsync(paires, ct);
        }
        await ExecuterAsync($"UPDATE e SET e.{colonne} = d.Vise FROM {t.NomSql} AS e JOIN #lien AS d ON d.Ligne = e.{t.SqlReprise} WHERE e.{colonne} IS NULL AND {t.Importees(d.Regle.Table.TableV2 is not null, "e.")};");
        await using (var retirer = new SqlCommand("DROP TABLE #lien;", cn, tx)) await retirer.ExecuteNonQueryAsync(ct);
        c.Journal.Dire("liens", $"{d.Regle.Table.Nom}.{d.Lien.Colonne} : {paires.Rows.Count} lien(s) pose(s) en second passage{(rejets.Count > 0 ? $", {rejets.Count} sans ligne visee" : "")}");
        return rejets;
    }

    private static string LienAbsent(LienImport l, CleV3 cle, string visee)
        => $"lien {l.Colonne} : aucune ligne de {cle.Visee}{(l.TableV2Visee is null || l.EstSelonLaLigne ? "" : $" ({l.TableV2Visee})")} n'a l'IdV2 {visee}";

    /// <summary>
    /// Une table neuve : la source lue dans l'instantane, les liens traduits, les lignes ecrites par paquets (SqlBulkCopy, contraintes
    /// VERIFIEES : sans CheckConstraints, SQL Server marquerait les cles etrangeres non fiables, contre la regle R3). Un paquet refuse par la
    /// base est rejoue ligne a ligne, chacune sous un point de sauvegarde : les lignes refusees sont rejetees avec le message de SQL Server.
    ///
    /// Dans une base qui a vecu (<see cref="LignesEnPlace"/>) : une ligne connue est laissee telle quelle ; une ligne qu'un --refaire a gardee est reecrite sur
    /// place ; une ligne dont le numero V2 a ete donne en V3 a une autre entre sous un numero neuf, son IdV2 garde ; une ligne qui en vise une supprimee en V3
    /// n'entre pas, et le journal le dit.
    /// </summary>
    private static async Task<(TableImportee, List<Rejet>, List<LienDiffere>)> EcrireTableAsync(Contexte c, Groupe g, SqlConnection cn, SqlTransaction tx, RegleImport r,
                                                                                               CacheLiens liens, HashSet<string> adoptees, CancellationToken ct)
    {
        var chrono = Stopwatch.StartNew();
        var t = c.Catalogue[r.Table.Cible];
        LectureV2.ExigerLecture(r.Table.Source);
        // Des identifiants neufs suivent l'ordre de la V2 : une liste triee par numero reste dans le meme ordre (TemoinsCheck, 30/12/2026 : les liquidateurs d'une procedure s'inversaient).
        var ordre = t.Identite is not null && r.Table.Origine is not null && !r.Table.ReprendIdentifiant ? $" ORDER BY {t.SqlReprise}" : "";
        await using var cmd = new SqlCommand(r.Table.Source + ordre, c.Lecture) { CommandTimeout = 0 };
        await using var lecteur = await cmd.ExecuteReaderAsync(ct);
        var noms = Enumerable.Range(0, lecteur.FieldCount).Select(lecteur.GetName).ToList();
        static bool Egal(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        var colonnes = noms.Select(n => t.Colonne(n)!.Nom).ToList();
        var paquet = new DataTable();
        foreach (var col in colonnes) paquet.Columns.Add(col, typeof(object));
        if (r.Table.TableV2 is not null) paquet.Columns.Add(t.Colonne("TableV2")!.Nom, typeof(object));
        var iIdV2 = colonnes.FindIndex(n => Egal(n, t.Reprise!.Nom));
        var iId = t.Identite is { } id0 ? colonnes.FindIndex(n => Egal(n, id0.Nom)) : -1;
        var complete = c.ACompleter.Contains(r);
        var deja = complete ? await LignesEnPlace.ConnuesAsync(cn, tx, r, t, ct) : c.Options.Refaire ? await LignesEnPlace.PorteesAsync(cn, tx, r, t, ct) : [];
        if (complete) c.HorsControle[r] = deja;
        var pris = iId < 0 ? [] : await NumerosAsync(cn, tx, t, ct);
        var (gardees, neufs) = (paquet.Clone(), paquet.Clone());
        var traduits = new List<(int Index, LienImport Lien, CleV3 Cle, Dictionary<string, object> Carte)>();
        var differes = new List<(int Index, LienDiffere Lien)>();
        foreach (var l in r.Table.Liens)
        {
            var cle = t.Cles.First(k => Egal(k.Colonne, l.Colonne));
            var index = colonnes.FindIndex(n => Egal(n, l.Colonne));
            if (g.EstDiffere(r, l.Colonne)) differes.Add((index, new LienDiffere(r, l, cle, [])));
            else traduits.Add((index, l, cle, await liens.CarteAsync(c.Catalogue[cle.Visee], cle.ColonneVisee, l.TableV2Visee, ct)));
        }

        // La source rend l'identifiant automatique : la ligne garde celui de la V2 (KeepIdentity = SET IDENTITY_INSERT).
        SqlBulkCopy Ecriture(SqlBulkCopyOptions identite, Func<string, bool> ecrite)
        {
            var b = new SqlBulkCopy(cn, SqlBulkCopyOptions.CheckConstraints | SqlBulkCopyOptions.KeepNulls | identite, tx) { DestinationTableName = t.NomSql, BulkCopyTimeout = 0 };
            foreach (var n in paquet.Columns.Cast<DataColumn>().Select(col => col.ColumnName).Where(ecrite)) b.ColumnMappings.Add(n, n);
            return b;
        }
        using var bulk = Ecriture(iId >= 0 ? SqlBulkCopyOptions.KeepIdentity : SqlBulkCopyOptions.Default, _ => true);
        using var bulkNeufs = Ecriture(SqlBulkCopyOptions.Default, n => iId < 0 || !Egal(n, colonnes[iId]));

        long lues = 0, ecrites = 0, rejetees = 0, dejaLa = 0;
        var suivies = new List<string>();
        var rejets = new List<Rejet>();
        void Rejeter(object? idV2, string motif)
        {
            rejetees++;
            if (rejets.Count < JournalImport.RejetsParTable) rejets.Add(new Rejet(t.Nom, ValeurImport.Exacte(idV2), motif));
        }
        // fix-ok: mesure sur SQL Server 2022 (lot 33) -- une ecriture en bloc qui garde les numeros, refusee (cle en double), laisse IDENTITY_INSERT ouvert sur sa table :
        // la table suivante etait refusee (« already ON ») et la transaction perdue, CompleterCopieCheck.
        async Task DefaireAsync(string jalon)
        {
            tx.Rollback(jalon);
            if (iId < 0) return;
            await using var fermer = new SqlCommand($"SET IDENTITY_INSERT {t.NomSql} OFF", cn, tx);
            await fermer.ExecuteNonQueryAsync(ct);
        }
        async Task EcrireAsync(DataTable lignes, SqlBulkCopy vers)
        {
            if (lignes.Rows.Count == 0) return;
            tx.Save("paquet");
            try
            {
                await vers.WriteToServerAsync(lignes, ct);
                ecrites += lignes.Rows.Count;
            }
            catch (Exception e) when (e is SqlException or InvalidOperationException)
            {
                if (tx.Connection is null) throw;   // SQL Server a deja tout defait (interblocage, memoire) : sa raison remonte, pas « SqlTransaction est termine »
                await DefaireAsync("paquet");
                var seule = lignes.Clone();
                foreach (DataRow ligne in lignes.Rows)
                {
                    seule.Clear();
                    seule.ImportRow(ligne);
                    tx.Save("ligne");
                    try
                    {
                        await vers.WriteToServerAsync(seule, ct);
                        ecrites++;
                    }
                    catch (Exception refusee) when (refusee is SqlException or InvalidOperationException)
                    {
                        if (tx.Connection is null) throw;
                        await DefaireAsync("ligne");
                        Rejeter(ligne[iIdV2], "refusee par la base V3 : " + refusee.Message);
                    }
                }
            }
            lignes.Clear();
        }
        // Une ligne V2 dont la ligne visee a ete importee, puis supprimee dans la V3.
        async Task<bool> SuitAsync(LienImport l, CleV3 cle, string visee)
            => c.Options.SeulementNouveaux && (await liens.SupprimeesAsync(c.Catalogue[cle.Visee], l.TableV2Visee, ct)).Contains(visee);

        // Les lignes en place qui attendent une ligne fondue (LignesEnPlace.EnAttenteAsync) : par table fondue, ses colonnes et les valeurs arrivees.
        var fondues = (complete ? await LignesEnPlace.EnAttenteAsync(cn, tx, r, t, ct) : []).Select(f => (Index: f.Colonnes.Select(n => colonnes.FindIndex(c => Egal(c, n))).ToList(), f.SansElle, Arrivees: paquet.Clone())).ToList();
        if (adoptees.Count > 0) fondues.Add(([.. Enumerable.Range(0, colonnes.Count).Where(i => i != iIdV2 && i != iId && t.Colonne(colonnes[i]) is { Nulle: true })], adoptees, paquet.Clone()));
        var valeurs = new object[colonnes.Count];
        while (await lecteur.ReadAsync(ct))
        {
            lues++;
            lecteur.GetValues(valeurs);
            if (valeurs[iIdV2] is DBNull) { Rejeter(null, $"{t.Reprise!.Nom} vide : la source ne donne pas la cle V2 de la ligne"); continue; }
            var idV2 = ValeurImport.Cle(valeurs[iIdV2])!;
            if (complete && deja.Contains(idV2))
            {
                dejaLa++;
                foreach (var f in fondues.Where(f => f.SansElle.Contains(idV2) && f.Index.Any(i => valeurs[i] is not DBNull)))
                {
                    var arrivee = f.Arrivees.NewRow();
                    arrivee[iIdV2] = valeurs[iIdV2];
                    foreach (var i in f.Index) arrivee[i] = valeurs[i];
                    foreach (var (i, _, _, carte) in traduits.Where(l => f.Index.Contains(l.Index) && valeurs[l.Index] is not DBNull)) arrivee[i] = carte.GetValueOrDefault(ValeurImport.Cle(valeurs[i])!, DBNull.Value);
                    f.Arrivees.Rows.Add(arrivee);
                }
                continue;
            }
            string? motif = null;
            var suit = false;
            var vers = deja.Remove(idV2) ? gardees : iId >= 0 && valeurs[iId] is not DBNull && pris.Contains(Convert.ToInt64(valeurs[iId], System.Globalization.CultureInfo.InvariantCulture)) ? neufs : paquet;
            var ligne = vers.NewRow();
            for (var i = 0; i < valeurs.Length; i++) ligne[i] = valeurs[i];
            foreach (var (i, l, cle, carte) in traduits)
            {
                if (valeurs[i] is DBNull) continue;
                var visee = ValeurImport.Cle(valeurs[i])!;
                if (carte.TryGetValue(visee, out var id)) ligne[i] = id;
                else if (await SuitAsync(l, cle, visee)) suit = true;
                else
                {
                    motif = LienAbsent(l, cle, visee);
                    break;
                }
            }
            if (motif is not null) { Rejeter(valeurs[iIdV2], motif); continue; }
            foreach (var (i, d) in differes) suit |= valeurs[i] is not DBNull && await SuitAsync(d.Lien, d.Cle, ValeurImport.Cle(valeurs[i])!);
            if (suit) { suivies.Add(idV2); continue; }
            foreach (var (i, d) in differes)
            {
                if (valeurs[i] is DBNull) continue;
                d.Paires.Add((valeurs[iIdV2], ValeurImport.Cle(valeurs[i])!));
                ligne[i] = DBNull.Value;
            }
            if (r.Table.TableV2 is not null) ligne[colonnes.Count] = r.Table.TableV2;
            vers.Rows.Add(ligne);
            if (paquet.Rows.Count >= c.Options.TailleLot) await EcrireAsync(paquet, bulk);
        }
        ecrites += await ReecrireAsync(cn, tx, r, t, colonnes, gardees, ct);
        foreach (var f in fondues.Where(f => f.Arrivees.Rows.Count > 0))
        {
            await ReecrireAsync(cn, tx, r, t, [.. f.Index.Select(i => colonnes[i])], f.Arrivees, ct, videsSeuls: true);
            if (f.SansElle != adoptees) c.Journal.Dire("fondues", $"{r.Table.Nom} : {f.Arrivees.Rows.Count} ligne(s) deja la recoivent {string.Join(", ", f.Index.Select(i => colonnes[i]))}, arrive(s) ensuite dans la V2");
        }
        await EcrireAsync(paquet, bulk);
        if (neufs.Rows.Count > 0) c.Journal.Dire("numeros", $"{r.Table.Nom} : {neufs.Rows.Count} ligne(s) dont une ligne creee dans la V3 a pris le numero : numero neuf, cle V2 gardee dans IdV2");
        await EcrireAsync(neufs, bulkNeufs);
        if (suivies.Count > 0)
        {
            await Correspondances.EcarterAsync(cn, tx, r, suivies, LignesEnPlace.Suit, ct);
            if (!c.HorsControle.TryGetValue(r, out var hors)) c.HorsControle[r] = hors = new(StringComparer.OrdinalIgnoreCase);
            hors.UnionWith(suivies);
        }
        // Un code garde par --refaire et que la V2 n'a pas : un agent l'a cree. Il reste, comme un code hors liste, et n'est pas un ecart.
        if (!complete && !t.AIdV2 && deja.Except(t.CodesAjoutes.Select(a => a.Code), StringComparer.OrdinalIgnoreCase).ToList() is { Count: > 0 } crees)
            c.Catalogue[r.Table.Cible] = t with { CodesAjoutes = [.. t.CodesAjoutes, .. crees.Select(code => new CodeAjoute(code, code, true, "cree dans la V3, et encore vise"))] };
        return (new TableImportee(r.Domaine, r.Table.Nom, lues, ecrites, rejetees, chrono.ElapsedMilliseconds) { DejaLa = dejaLa, Ecartees = suivies.Count }, rejets, [.. differes.Select(d => d.Lien)]);
    }

    /// <summary>Les numeros en place dans la table : une ligne V2 qui reprend le sien ne le prend pas a une autre.</summary>
    private static async Task<HashSet<long>> NumerosAsync(SqlConnection cn, SqlTransaction tx, TableV3 t, CancellationToken ct)
    {
        var numeros = new HashSet<long>();
        await using var cmd = new SqlCommand($"SELECT CAST({SqlNom.Q(t.Identite!.Nom)} AS bigint) FROM {t.NomSql};", cn, tx) { CommandTimeout = 0 };
        await using var l = await cmd.ExecuteReaderAsync(ct);
        while (await l.ReadAsync(ct)) numeros.Add(l.GetInt64(0));
        return numeros;
    }

    /// <summary>Les lignes qu'un --refaire a gardees parce qu'une ligne creee dans la V3 les vise : leurs valeurs redeviennent celles de la V2, leur identifiant reste.</summary>
    /// <param name="videsSeuls">Ne remplir que ce qui est vide : ce qu'un agent a pose reste.</param>
    private static async Task<int> ReecrireAsync(SqlConnection cn, SqlTransaction tx, RegleImport r, TableV3 t, IReadOnlyList<string> colonnes, DataTable gardees, CancellationToken ct, bool videsSeuls = false)
    {
        if (gardees.Rows.Count == 0) return 0;
        var reecrites = colonnes.Where(n => n != t.Reprise!.Nom && n != t.Identite?.Nom).ToList();
        if (reecrites.Count == 0) return gardees.Rows.Count;
        async Task ExecuterAsync(string sql, bool source = false)
        {
            await using var cmd = new SqlCommand(sql, cn, tx) { CommandTimeout = 0 };
            if (source && r.Table.TableV2 is { } s) cmd.Parameters.Add(new SqlParameter("@tableV2", SqlDbType.NVarChar, 128) { Value = s });
            await cmd.ExecuteNonQueryAsync(ct);
        }
        await ExecuterAsync($"SELECT TOP (0) {t.SqlReprise}, {string.Join(", ", reecrites.Select(SqlNom.Q))} INTO #gardees FROM {t.NomSql};");
        using (var bulk = new SqlBulkCopy(cn, SqlBulkCopyOptions.KeepNulls, tx) { DestinationTableName = "#gardees", BulkCopyTimeout = 0 })
        {
            foreach (var n in reecrites.Prepend(t.Reprise!.Nom)) bulk.ColumnMappings.Add(n, n);
            await bulk.WriteToServerAsync(gardees, ct);
        }
        await ExecuterAsync($"UPDATE e SET {string.Join(", ", reecrites.Select(n => $"e.{SqlNom.Q(n)} = {(videsSeuls ? $"ISNULL(e.{SqlNom.Q(n)}, g.{SqlNom.Q(n)})" : $"g.{SqlNom.Q(n)}")}"))} FROM {t.NomSql} AS e JOIN #gardees AS g ON g.{t.SqlReprise} = e.{t.SqlReprise} " +
                            $"WHERE {(t with { CodesAjoutes = [] }).Importees(r.Table.TableV2 is not null, "e.")};", source: true);
        await ExecuterAsync("DROP TABLE #gardees;");
        return gardees.Rows.Count;
    }

    /// <summary>La traduction des liens : IdV2 d'une table visee -> sa cle V3, lue une fois par groupe dans sa transaction (les lignes ecrites
    /// par ce groupe y sont). Une ligne V2 reunie a une autre donne la ligne V3 de celle-ci (imp.Correspondance).</summary>
    private sealed class CacheLiens(SqlConnection cn, SqlTransaction tx)
    {
        private readonly Dictionary<string, Dictionary<string, object>> Cartes = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, HashSet<string>> Supprimees = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>Les lignes V2 importees que la V3 n'a plus (<see cref="LignesEnPlace.SupprimeesAsync"/>).</summary>
        public async Task<HashSet<string>> SupprimeesAsync(TableV3 visee, string? tableV2, CancellationToken ct)
            => Supprimees.TryGetValue($"{visee.Nom}|{tableV2}", out var s) ? s : Supprimees[$"{visee.Nom}|{tableV2}"] = await LignesEnPlace.SupprimeesAsync(cn, tx, visee, tableV2, ct);

        public async Task<Dictionary<string, object>> CarteAsync(TableV3 visee, string colonneVisee, string? tableV2, CancellationToken ct)
        {
            var cle = $"{visee.Nom}|{colonneVisee}|{tableV2}";
            if (Cartes.TryGetValue(cle, out var carte)) return carte;
            var selon = tableV2 == LienImport.SelonLaLigne;
            if (selon) tableV2 = null;
            string Cle(string alias, string idV2) => selon ? $"CONCAT({alias}.TableV2, N'|', {alias}.{idV2})" : $"{alias}.{idV2}";
            // Les codes ajoutes a une liste (CodesHorsListe) en sont : ils sont la pour qu'un lien les trouve.
            carte = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            var reunies = !visee.CleEntiere ? "" :
                $" UNION ALL SELECT {Cle("c", "IdV2")}, e.{SqlNom.Q(colonneVisee)} FROM imp.Correspondance AS c JOIN {visee.NomSql} AS e ON e.{SqlNom.Q(visee.ClePrimaire!)} = c.IdV3 " +
                $"WHERE c.TableV3 = @cible AND c.Sort = N'Reunie'{(tableV2 is null ? "" : " AND c.TableV2 = @tableV2")}";
            await using var cmd = new SqlCommand($"SELECT CAST({Cle("v", visee.SqlReprise)} AS nvarchar(400)), v.{SqlNom.Q(colonneVisee)} FROM {visee.NomSql} AS v WHERE {(visee with { CodesAjoutes = [] }).Importees(tableV2 is not null, "v.")}{reunies};",
                                                 cn, tx) { CommandTimeout = 0 };
            cmd.Parameters.Add(new SqlParameter("@cible", SqlDbType.NVarChar, 128) { Value = visee.Nom });
            if (tableV2 is not null) cmd.Parameters.Add(new SqlParameter("@tableV2", SqlDbType.NVarChar, 128) { Value = tableV2 });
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

    private static string SansDelai(string connexion) => new SqlConnectionStringBuilder(connexion) { CommandTimeout = 0 }.ConnectionString;

    private static async Task<Verrou?> VerrouAsync(OptionsImport o, CancellationToken ct)
    {
        var cn = new SqlConnection(new SqlConnectionStringBuilder(o.ConnexionV3) { Pooling = false }.ConnectionString);
        await cn.OpenAsync(ct);
        async Task<bool> PrendreAsync(int attente)
        {
            await using var cmd = new SqlCommand("DECLARE @r int; EXEC @r = sp_getapplock @Resource = N'rigv3-import', @LockMode = 'Exclusive', " +
                                                 $"@LockOwner = 'Session', @LockTimeout = {attente}; SELECT @r;", cn) { CommandTimeout = 0 };
            return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct)) >= 0;
        }
        if (await PrendreAsync(0)) return new Verrou(cn);
        // Deux fils qui lancent donnees-dev.ps1 : le second attend le premier, puis n'a le plus souvent plus rien a faire. Refuse, il arreterait son appelant.
        if (o.SeulementNouveaux)
        {
            o.Suivre?.Invoke($"{"attente",-10} un import tourne deja dans cette base V3 : attente de sa fin (30 min au plus)");
            if (await PrendreAsync(1_800_000)) return new Verrou(cn);
        }
        await cn.DisposeAsync();
        return null;
    }
}
