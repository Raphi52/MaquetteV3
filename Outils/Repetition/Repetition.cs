using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using RigV3.Base;
using RigV3.Outils.Copie;
using RigV3.Serveur.Recopie;

namespace RigV3.Repetition;

/// <summary>Ce que la repetition fait. Une base a repeter vient d'une SOURCE (la base V2 d'un greffe, copiee ici telle quelle
/// avant tout le reste) ou d'une COPIE deja faite sur ce poste.</summary>
public sealed record OptionsRepetition
{
    public IReadOnlyList<string> Sources { get; init; } = [];
    public IReadOnlyList<string> Copies { get; init; } = [];
    public string? GreffeEchanges { get; init; }
    /// <summary>Le dossier des gabarits REDA du greffe, repris par le transfert (OptionsTransfert.DossierGabaritsReda) ; null : non repris.</summary>
    public string? DossierGabaritsReda { get; init; }
    /// <summary>Une source hors de ce poste : son nom de base, l'accord donne pour CETTE base.</summary>
    public string? Accord { get; init; }
    public required string DossierRapport { get; init; }
    public required string DossierMigrations { get; init; }
    /// <summary>Lignes copiees par table au plus (copie reduite : une base ENTIERE en tables, pas en volume).</summary>
    public long? MaxLignes { get; init; }
    /// <summary>Copie reduite : les tables copiees en entier malgre <see cref="MaxLignes"/> (OptionsCopie.TablesEntieres).</summary>
    public IReadOnlyCollection<string>? TablesEntieres { get; init; }
    /// <summary>Copie reduite : ce qui l'elargit -- references en entier, liens, lignes enfants, cas choisis (OptionsCopie.Elargir).</summary>
    public ElargissementCopie? Elargir { get; init; }
    public int TailleLot { get; init; } = 50_000;
    /// <summary>Garder la copie et la base V3 apres la repetition (sinon supprimees : elles ne servent qu'a mesurer).</summary>
    public bool Garder { get; init; }
    public TextWriter? Sortie { get; init; }
    /// <summary>Joue sur la copie (sa chaine) AVANT le transfert ; rend ce qui est ecrit au
    /// journal. La repetition du retour (<see cref="RepetitionRetour"/>) y pose Base\v2\recopie-v2.sql : le suivi des
    /// changements doit preceder le transfert, dont l'instantane lit la version d'ou la recopie repart (PontRecopie).</summary>
    public Func<string, CancellationToken, Task<string>>? AvantTransfert { get; init; }
}

/// <summary>Les lignes rejetees d'une table, par regle (REC-008 CA02), et la regle de reprise ecrite pour elles (CA03).</summary>
public sealed record RejetsTable(string Table, string Regle, long Lignes, string Exemple, string? RepriseDesRejets);

/// <summary>Une base repetee et ses mesures (REC-008 CA02).</summary>
/// <param name="Etat">fini ; ou l'etape qui a arrete la base (copie, transfert, controle des bases, erreur).</param>
public sealed record BaseRepetee(
    string Base, string Source, string? Copie, string? BaseV3, string Etat, string? Motif,
    long? DureeCopieMs, long? DureeTransfertMs, long? DureeComparaisonMs,
    string? EtatTransfert, int? IdTransfert, long? Lignes, long? Octets, int Tables, int Provisoires,
    IReadOnlyList<RejetsTable> Rejets,
    long? RetardMaxRecopieMs, string RetardRecopie,
    int? IdComparaison, long? LignesComparees, long? Ecarts, long? Orphelins, long? SansCorrespondance)
{
    /// <summary>Copie reduite (--max-lignes) : toutes les tables, pas tout le volume. Le feu vert la refuse.</summary>
    public long? MaxLignes { get; init; }
    public IReadOnlyList<EcritureRecopie> EcrituresRecopie { get; init; } = [];
}

public sealed record RapportRepetition(DateTime Debut, DateTime Fin, string Poste, IReadOnlyList<BaseRepetee> Bases, IReadOnlyList<string> Journal)
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };
}

/// <summary>
/// LA REPETITION DU TRANSFERT SUR DES COPIES DES BASES (REC-008), base par base :
///  1. COPIE : la source est LUE (SELECT seul) et copiee TELLE QUELLE sur ce poste (Outils\Copie ; vrais noms, vrais documents :
///     aucune donnee n'est remplacee depuis le 01/12/2026, decision de l'utilisateur). Le journal de preparation dit, pour
///     chaque base, d'ou elle a ete lue et ou la copie a ete ecrite.
///  2. TRANSFERT (REC-001, REC-005) dans une base V3 neuve, regles PROVISOIRES pour les tables sans regle (marquees,
///     comptees) : duree, lignes, rejets par table et regle.
///  3. CONTROLE des deux bases (REC-006) : ecarts, liens orphelins, lignes sans correspondance.
///  4. MESURES et rapport consolide (JSON et Markdown) : par base, la duree du transfert, les rejets par table et motif,
///     le retard maximal de recopie, les ecarts du controle (CA02). Le feu vert du jour J se juge sur ce rapport (Feu).
/// REC-008 T04 : la simulation est reservee aux bases jetables, avant le controle des deux bases.
/// Une copie fournie est elle-meme copiee pour l'essai. Aucune simulation dans les bases gardees (dev, retour).
/// </summary>
public static class Repetition
{
    public static async Task<RapportRepetition> RepeterAsync(OptionsRepetition o, CancellationToken ct = default)
    {
        var debut = DateTime.Now;
        var journal = new List<string>();
        void Noter(string ligne)
        {
            var l = $"{DateTime.Now:HH:mm:ss} {ligne}";
            journal.Add(l);
            o.Sortie?.WriteLine(l);
        }
        Directory.CreateDirectory(o.DossierRapport);
        var serveurLocal = BaseJetable.ServeurDesBancs();
        var bases = new List<BaseRepetee>();
        var reglesServeur = ReglesTransfert.Decouvrir().Regles.ToDictionary(r => r.Table, StringComparer.OrdinalIgnoreCase);

        foreach (var (chaine, estCopie) in o.Sources.Select(s => (s, false)).Concat(o.Copies.Select(c => (c, true))))
        {
            var src = new SqlConnectionStringBuilder(chaine);
            var nomBase = src.InitialCatalog;
            var propre = new string([.. nomBase.Where(char.IsAsciiLetterOrDigit).Take(40)]);
            var essai = propre[..Math.Min(32, propre.Length)] + Guid.NewGuid().ToString("N")[..8];
            var creerCopie = !estCopie || !o.Garder;
            var etiquette = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss");
            var mesure = new MesureRecopie(o.Garder);
            string? copie = null, v3 = null;
            long? dCopie = null;
            BaseRepetee Fin(string etat, string? motif, long? dTransfert = null, RapportTransfert? rt = null, RapportComparaison? rc = null,
                            long? octets = null, IReadOnlyList<RejetsTable>? rejets = null)
                => new(nomBase, $"{src.DataSource} / {nomBase}", copie is null ? null : new SqlConnectionStringBuilder(copie).InitialCatalog,
                       v3 is null ? null : new SqlConnectionStringBuilder(v3).InitialCatalog, etat, motif,
                       dCopie, dTransfert, rc?.DureeMs, rt?.Etat, rt?.IdTransfert,
                       rt?.Tables.Where(t => t.Ecrites is not null).Sum(t => t.Lues ?? 0), octets, rt?.Tables.Count ?? 0, rt?.Provisoires ?? 0,
                       rejets ?? [], mesure.RetardMaxMs, mesure.Detail, rc?.Id, rc?.LignesComparees, rc?.Ecarts, rc?.Orphelins, rc?.SansCorrespondance)
                   { MaxLignes = o.MaxLignes, EcrituresRecopie = mesure.Ecritures };
            try
            {
                RepriseCommune.Echanges? echanges = null;
                if (o.GreffeEchanges is { } greffe)
                {
                    if (o.Sources.Count + o.Copies.Count != 1)
                        throw new InvalidOperationException("REC-016 : une seule base par greffe et par repetition.");
                    echanges = await RepriseCommune.PreparerEchangesAsync(greffe, ct);
                    Noter($"REC-016 : parametres LRAR et INPI du greffe {greffe} lus dans {echanges.Source}");
                }
                // 1. La copie, avant tout le reste.
                if (estCopie) BaseJetable.ExigerServeurLocal(chaine);
                if (creerCopie)
                {
                    copie = new SqlConnectionStringBuilder(serveurLocal) { InitialCatalog = $"rigv3_rep_{essai}_{etiquette}" }.ConnectionString;
                    Noter($"{nomBase} : source {src.DataSource} lue en lecture seule (SELECT seul) ; la copie s'ecrit telle quelle " +
                          $"dans {new SqlConnectionStringBuilder(copie).InitialCatalog} ({new SqlConnectionStringBuilder(copie).DataSource})");
                    var chrono = Stopwatch.StartNew();
                    var copiee = await CopieV2.CopierAsync(new OptionsCopie
                    {
                        Source = chaine,
                        Cible = copie,
                        Accord = o.Accord,
                        MaxLignes = o.MaxLignes,
                        TablesEntieres = o.TablesEntieres,
                        Elargir = o.Elargir,
                        FichierRapport = Path.Combine(o.DossierRapport, $"{propre}-copie.md"),
                    }, ct);
                    dCopie = chrono.ElapsedMilliseconds;
                    Noter($"{nomBase} : copie en {dCopie / 1000.0:0.0} s — {copiee.Volumes.Count} tables, {copiee.Anomalies.Count} anomalie(s)" + (copiee.Fermee
                              ? $" ; copie reduite FERMEE sur ses cles : {copiee.LiensFermes} cles suivies, {copiee.AjoutsFermeture.Sum(a => a.Lignes)} lignes parentes " +
                                $"ajoutees dans {copiee.AjoutsFermeture.Count} tables en {copiee.ToursFermeture} tours ({copiee.DureeFermetureMs / 1000.0:0.0} s), " +
                                $"{copiee.ClesVerifiees.Count} cles verifiees, {copiee.ClesNonVerifiees.Count} sans verification"
                              : "") + (copiee.Cas.Count + copiee.Enfants.Count == 0 ? ""
                              : $" ; ELARGIE : {string.Join(", ", copiee.Cas.Select(c => $"cas « {c.Nom} » +{c.Lignes}"))}" +
                                $"{(copiee.Cas.Count > 0 && copiee.Enfants.Count > 0 ? ", " : "")}{string.Join(", ", copiee.Enfants.Select(e => $"enfants {e.Lien} +{e.Lignes}"))}"));
                    if (copiee.Anomalies.Count > 0)
                    {
                        bases.Add(Fin("copie", "anomalies de la copie : " + string.Join(" ; ", copiee.Anomalies.Take(5))));
                        continue;
                    }
                }
                else copie = chaine;

                BaseJetable.ExigerServeurLocal(copie);
                if (o.AvantTransfert is { } avant) Noter($"{nomBase} : {await avant(copie, ct)}");
                if (!o.Garder) await mesure.PreparerAsync(copie, o.DossierMigrations, ct);

                // 2. Le transfert, dans une base V3 neuve.
                v3 = new SqlConnectionStringBuilder(serveurLocal) { InitialCatalog = $"rigv3_rep_{essai}_v3_{etiquette}" }.ConnectionString;
                await CreerBaseAsync(v3, ct);
                await Migrateur.AppliquerAsync(v3, o.DossierMigrations, ct: ct);
                var rt = await MoteurTransfert.TransfererAsync(new OptionsTransfert(copie, v3)
                {
                    ReglesProvisoires = true, TailleLot = o.TailleLot, Echanges = echanges, DossierGabaritsReda = o.DossierGabaritsReda,
                    Suivre = e => { if (e.Message.StartsWith("REC-016 ", StringComparison.Ordinal) || e.Message.StartsWith("SOC-064 ", StringComparison.Ordinal)) Noter(e.Message); },
                }, ct);
                Noter($"{nomBase} : transfert {rt.IdTransfert} {rt.Etat.ToUpperInvariant()} en {rt.DureeMs / 1000.0:0.0} s — {rt.Tables.Count} tables, " +
                      $"{rt.Provisoires} par une regle PROVISOIRE{(rt.Motif is null ? "" : " — " + rt.Motif)}");
                var (octets, rejets) = await MesuresAsync(v3, rt.IdTransfert, reglesServeur, ct);
                if (rt.Etat != "fini")
                {
                    bases.Add(Fin("transfert", rt.Motif, rt.DureeMs, rt, null, octets, rejets));
                    continue;
                }

                if (!o.Garder) await mesure.JouerAsync(copie, v3, ct);
                Noter($"{nomBase} : recopie — {mesure.Detail}");

                // 3. Le controle des deux bases.
                var rc = await ComparaisonBases.ComparerAsync(new OptionsComparaison(copie, v3), ct);
                Noter($"{nomBase} : controle {rc.Id} {rc.Etat.ToUpperInvariant()} en {rc.DureeMs / 1000.0:0.0} s — {rc.LignesComparees} lignes comparees, " +
                      $"{rc.Ecarts} ecarts, {rc.Orphelins} liens orphelins, {rc.SansCorrespondance} sans correspondance");
                bases.Add(Fin(rc.Etat == "fini" ? "fini" : "controle des bases", rc.Motif, rt.DureeMs, rt, rc, octets, rejets));
            }
            catch (Exception e) when (e is RefusCopie or InvalidOperationException or SqlException or IOException)
            {
                Noter($"{nomBase} : ARRET — {e.Message}");
                bases.Add(Fin("erreur", e.Message));
            }
            finally
            {
                if (!o.Garder)
                {
                    if (v3 is not null) await SupprimerAsync(v3);
                    if (copie is not null && creerCopie) await SupprimerAsync(copie);
                }
            }
        }

        var rapport = new RapportRepetition(debut, DateTime.Now, Environment.MachineName, bases, journal);
        var nom = Path.Combine(o.DossierRapport, $"repetition-{debut:yyyyMMdd-HHmmss}");
        await File.WriteAllTextAsync(nom + ".json", JsonSerializer.Serialize(rapport, RapportRepetition.Json), ct);
        await File.WriteAllTextAsync(nom + ".md", EnMarkdown(rapport), ct);
        return rapport;
    }

    private static async Task<(long Octets, List<RejetsTable> Rejets)> MesuresAsync(string v3, int idTransfert, Dictionary<string, RegleTable> regles, CancellationToken ct)
    {
        await using var cn = new SqlConnection(v3);
        await cn.OpenAsync(ct);
        long octets;
        await using (var cmd = new SqlCommand("SELECT ISNULL(SUM(Octets), 0) FROM rec.TransfertTable WHERE IdTransfert = @id;", cn))
        {
            cmd.Parameters.AddWithValue("@id", idTransfert);
            octets = Convert.ToInt64(await cmd.ExecuteScalarAsync(ct));
        }
        var rejets = new List<RejetsTable>();
        await using (var cmd = new SqlCommand("SELECT TableV2, Regle, COUNT_BIG(*), MIN(Motif) FROM rec.Rejet WHERE IdTransfert = @id GROUP BY TableV2, Regle ORDER BY TableV2, Regle;", cn))
        {
            cmd.Parameters.AddWithValue("@id", idTransfert);
            await using var l = await cmd.ExecuteReaderAsync(ct);
            while (await l.ReadAsync(ct))
                rejets.Add(new RejetsTable(l.GetString(0), l.GetString(1), l.GetInt64(2), l.GetString(3),
                                           regles.TryGetValue(l.GetString(0), out var r) ? r.RepriseDesRejets : null));
        }
        return (octets, rejets);
    }

    private static async Task CreerBaseAsync(string chaine, CancellationToken ct)
    {
        BaseJetable.ExigerServeurLocal(chaine);
        var nom = new SqlConnectionStringBuilder(chaine).InitialCatalog;
        await using var cn = new SqlConnection(new SqlConnectionStringBuilder(chaine) { InitialCatalog = "master" }.ConnectionString);
        await cn.OpenAsync(ct);
        await using var cmd = new SqlCommand($"CREATE DATABASE [{nom.Replace("]", "]]")}] COLLATE {BaseJetable.Collation};", cn);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    /// <summary>Supprime une base de la repetition (sur ce poste seulement) et ce qui reste de ses instantanes.</summary>
    internal static async Task SupprimerAsync(string chaine)
    {
        BaseJetable.ExigerServeurLocal(chaine);
        var nom = new SqlConnectionStringBuilder(chaine).InitialCatalog;
        using (var c = new SqlConnection(chaine)) SqlConnection.ClearPool(c);
        await using var cn = new SqlConnection(new SqlConnectionStringBuilder(chaine) { InitialCatalog = "master" }.ConnectionString);
        await cn.OpenAsync();
        await BaseJetable.SupprimerAvecInstantanesAsync(cn, nom);
    }

    public static string EnMarkdown(RapportRepetition r)
    {
        var s = new StringBuilder();
        s.AppendLine($"# Répétition du transfert — {r.Debut:yyyy-MM-dd HH:mm} → {r.Fin:HH:mm} ({r.Poste})").AppendLine();
        s.AppendLine($"{r.Bases.Count(b => b.Etat == "fini")} base(s) répétée(s) jusqu'au bout sur {r.Bases.Count}. Feu vert du jour J : `RigV3.Repetition feu`.").AppendLine();
        s.AppendLine("| Base | État | Copie | Transfert | Lignes | Tables (provisoires) | Rejets | Retard de recopie | Contrôle : écarts / orphelins / sans corresp. |");
        s.AppendLine("|---|---|---|---|---|---|---|---|---|");
        foreach (var b in r.Bases)
            s.AppendLine($"| {b.Base} | {b.Etat} | {Ms(b.DureeCopieMs)} | {Ms(b.DureeTransfertMs)} | {b.Lignes?.ToString() ?? "—"} | " +
                         $"{b.Tables} ({b.Provisoires}) | {b.Rejets.Sum(x => x.Lignes)} | {(b.RetardMaxRecopieMs is { } rr ? $"{rr} ms" : "non mesuré")} | " +
                         $"{b.Ecarts?.ToString() ?? "—"} / {b.Orphelins?.ToString() ?? "—"} / {b.SansCorrespondance?.ToString() ?? "—"} |");
        foreach (var b in r.Bases)
        {
            s.AppendLine().AppendLine($"## {b.Base}").AppendLine();
            s.AppendLine($"- Source : {b.Source} ; copie : {b.Copie ?? "—"} ; base V3 : {b.BaseV3 ?? "—"}");
            if (b.Motif is not null) s.AppendLine($"- Arrêt : {b.Motif}");
            s.AppendLine($"- Durées : copie {Ms(b.DureeCopieMs)}, transfert {Ms(b.DureeTransfertMs)}, " +
                         $"contrôle des bases {Ms(b.DureeComparaisonMs)} ; {b.Octets?.ToString() ?? "—"} octets écrits");
            s.AppendLine($"- Retard maximal de recopie : {(b.RetardMaxRecopieMs is { } rr ? $"{rr} ms" : b.RetardRecopie)}");
            foreach (var e in b.EcrituresRecopie)
                s.AppendLine($"- CLIENT {e.Sens} : validation +{e.Validation:c}, visible +{e.Visibilite:c}, retard {e.RetardMs} ms");
            foreach (var x in b.Rejets)
                s.AppendLine($"- Rejets {x.Table} ({x.Regle}) : {x.Lignes} ligne(s), ex. « {x.Exemple} » ; règle de reprise : {x.RepriseDesRejets ?? "AUCUNE ÉCRITE"}");
        }
        s.AppendLine().AppendLine("## Journal de préparation").AppendLine();
        foreach (var l in r.Journal) s.AppendLine($"- {l}");
        return s.ToString();
    }

    private static string Ms(long? ms) => ms is { } v ? $"{v / 1000.0:0.0} s" : "—";
}
