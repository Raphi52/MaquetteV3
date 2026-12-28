using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using RigV3.Base;
using RigV3.Serveur.Import;
using RigV3.Serveur.Recopie;

namespace RigV3.Transfert;

/// <summary>La ligne de commande de l'outil (en tete de Program.cs), appelable par le banc sans processus a part.</summary>
public static class LigneDeCommande
{
    public static async Task<int> ExecuterAsync(string[] args, TextWriter sortie, CancellationToken ct = default)
    {
        Dictionary<string, string> options;
        try { options = Options(args.Skip(1)); }
        catch (ArgumentException e) { sortie.WriteLine(e.Message); return 3; }
        string? Option(string cle) => options.GetValueOrDefault(cle);
        // SOC-064 : --gabarits-reda [<dossier>] (sans dossier : celui de RIG v2 du greffe, --greffe) ; repris par le transfert.
        string? dossierReda = null;
        if (options.TryGetValue("gabarits-reda", out var reda))
        {
            if (reda.Length == 0 && Option("greffe") is not { Length: > 0 }) { sortie.WriteLine("--gabarits-reda sans dossier exige --greffe"); return 3; }
            dossierReda = reda.Length > 0 ? reda : RigV3.Serveur.Socle.Editions.GabaritsReda.DossierParDefaut(Option("greffe")!);
        }
        // EDI-106 : --modeles-lot-un [<dossier>], de meme.
        string? dossierLotUn = null;
        if (options.TryGetValue("modeles-lot-un", out var lotUn))
        {
            if (lotUn.Length == 0 && Option("greffe") is not { Length: > 0 }) { sortie.WriteLine("--modeles-lot-un sans dossier exige --greffe"); return 3; }
            dossierLotUn = lotUn.Length > 0 ? lotUn : RigV3.Serveur.Socle.Editions.ModelesLotUn.DossierParDefaut(Option("greffe")!);
        }

        RepriseCommune.Echanges? echanges = null;
        if (options.ContainsKey("echanges") && args.FirstOrDefault() is "transferer" or "commun")
        {
            try { echanges = await RepriseCommune.PreparerEchangesAsync(Option("greffe"), ct); }
            catch (InvalidOperationException e) { sortie.WriteLine($"Refuse : {e.Message}"); return 2; }
        }

        switch (args.FirstOrDefault())
        {
            case "transferer" when Option("v2") is { } v2 && Option("v3") is { } v3:
            {
                if (!options.ContainsKey("exploitation") && !(BaseJetable.EstServeurLocal(v2) && BaseJetable.EstServeurLocal(v3)))
                {
                    sortie.WriteLine($"Refuse : {new SqlConnectionStringBuilder(v2).DataSource} / {new SqlConnectionStringBuilder(v3).DataSource} n'est pas le " +
                                     "serveur de ce poste. Le transfert d'une base de greffe se lance chez Amitel, avec --exploitation.");
                    return 3;
                }
                var lot = Option("lot") is { } l ? int.Parse(l) : 50_000;
                var rapport = await MoteurTransfert.TransfererAsync(new OptionsTransfert(v2, v3)
                {
                    TailleLot = lot,
                    Echanges = echanges,
                    DossierGabaritsReda = dossierReda,
                    DossierModelesLotUn = dossierLotUn,
                    ReglesProvisoires = options.ContainsKey("provisoires"),
                    Suivre = e => sortie.WriteLine($"{e.Le:HH:mm:ss} {e.Genre,-10} {e.Message}"),
                }, ct);
                sortie.WriteLine();
                sortie.WriteLine(Texte(rapport));
                return rapport.CodeSortie;
            }
            case "rapport" when Option("v3") is not null || Option("liste") is not null:
            {
                // Le rapport du matin (REC-005 CA04) : lecture seule des bases V3 nommees, une par ligne dans --liste.
                var bases = Option("liste") is { } f
                    ? File.ReadAllLines(f).Select(x => x.Trim()).Where(x => x.Length > 0 && !x.StartsWith('#')).ToList()
                    : [Option("v3")!];
                if (!options.ContainsKey("exploitation") && bases.FirstOrDefault(b => !BaseJetable.EstServeurLocal(b)) is { } loin)
                {
                    sortie.WriteLine($"Refuse : {new SqlConnectionStringBuilder(loin).DataSource} n'est pas le serveur de ce poste (--exploitation chez Amitel).");
                    return 3;
                }
                var etats = new List<EtatTransfertBase>();
                foreach (var b in bases) etats.Add(await RapportDuMatin.LireAsync(b, ct));
                sortie.WriteLine(RapportDuMatin.Texte(etats));
                return etats.All(e => e.Etat == "termine") ? 0 : 1;
            }
            case "commun" when Option("v3") is { } v3 && Option("greffe") is { Length: > 0 } greffe:
            {
                if (echanges is not null)
                {
                    if (!BaseJetable.EstServeurLocal(v3)) { sortie.WriteLine("Refuse : la cible de la repetition doit etre locale."); return 3; }
                    await using var cible = new SqlConnection(v3);
                    await cible.OpenAsync(ct);
                    try
                    {
                        var p = await RepriseCommune.ReprendreEchangesAsync(echanges, cible, "RigV3.Transfert commun --echanges", ct);
                        sortie.WriteLine($"REC-016 {p.Table} : greffe {greffe}, {p.Lues} lues, {p.Ecrites} ecrites et comparees");
                        return 0;
                    }
                    catch (InvalidOperationException e) { sortie.WriteLine(e.Message); return 1; }
                }
                // La reprise des bases communes de la V2 (Serveur/Recopie/RepriseCommune.cs) : les bases sources sont celles des
                // REGLAGES (variables d'environnement RepriseCommune__CommunV2, __ImpressionV2, __WikiV2), pas de la ligne de commande.
                var sources = SourcesCommunes.DepuisReglages(new ConfigurationBuilder().AddEnvironmentVariables().Build());
                if (sources.Commun is null)
                {
                    sortie.WriteLine($"Refuse : aucune base commune V2 reglee ({SourcesCommunes.ReglageCommun} : variable d'environnement " +
                                     "RepriseCommune__CommunV2). Rien n'est ecrit.");
                    return 2;
                }
                if (!options.ContainsKey("exploitation")
                    && new[] { v3, sources.Commun, sources.Impression, sources.Wiki }.OfType<string>().FirstOrDefault(c => !BaseJetable.EstServeurLocal(c)) is { } loin)
                {
                    sortie.WriteLine($"Refuse : {new SqlConnectionStringBuilder(loin).DataSource} n'est pas le serveur de ce poste. " +
                                     "La reprise commune d'une base de greffe se lance chez Amitel, avec --exploitation.");
                    return 3;
                }
                await using var cn = new SqlConnection(v3);
                await cn.OpenAsync(ct);
                await using (var cmd = new SqlCommand("SELECT OBJECT_ID(N'commun.Reprise');", cn))
                    if (await cmd.ExecuteScalarAsync(ct) is null or DBNull)
                    {
                        sortie.WriteLine("Refuse : la base V3 n'a pas la migration REC-001_base-commune : lancer Base\\RigV3.Migrations sur elle d'abord.");
                        return 2;
                    }
                var bilan = await RepriseCommune.ReprendreAsync(sources, cn, greffe, "RigV3.Transfert commun", ct);
                sortie.WriteLine($"Reprise commune de {cn.Database} (greffe {greffe}) : {(bilan.SansEcart ? "SANS ECART" : "ECART")}");
                foreach (var t in bilan.Tables)
                    sortie.WriteLine($"  {t.Table,-28} {t.Issue,-13} {t.Lues,8} {t.Ecrites,8}  {t.Detail}");
                return bilan.SansEcart ? 0 : 1;
            }
            case "pieces" when Option("v3") is { } v3 && Option("greffe") is { Length: > 0 } greffe:
            {
                // Les pieces numerisees de RIG v2 copiees de sa GED (VidiGED, bases au catalogue de la base commune de RIG v2, RepriseCommune__CommunV2) dans la
                // GED de la base V3 (Serveur/Import/ImportPiecesNumerisees.cs ; lot 1 du plan-e7d4ca9f) : la V3 ne les lit plus que la.
                var communV2 = SourcesCommunes.DepuisReglages(new ConfigurationBuilder().AddEnvironmentVariables().Build()).Commun;
                if (communV2 is null)
                {
                    sortie.WriteLine("Refuse : aucune base commune V2 reglee (variable d'environnement RepriseCommune__CommunV2) : elle dit ou sont les bases de la GED. Rien n'est ecrit.");
                    return 2;
                }
                if (!options.ContainsKey("exploitation") && new[] { v3, communV2 }.FirstOrDefault(c => !BaseJetable.EstServeurLocal(c)) is { } loin)
                {
                    sortie.WriteLine($"Refuse : {new SqlConnectionStringBuilder(loin).DataSource} n'est pas le serveur de ce poste (--exploitation chez Amitel).");
                    return 3;
                }
                await using var cn = new SqlConnection(v3);
                await cn.OpenAsync(ct);
                await using var commun = new SqlConnection(new SqlConnectionStringBuilder(communV2) { ApplicationIntent = ApplicationIntent.ReadOnly }.ConnectionString);
                await commun.OpenAsync(ct);
                var bilan = await ImportPiecesNumerisees.ReprendreAsync(cn, commun, greffe, ct);
                sortie.WriteLine($"Pieces numerisees de {cn.Database} (greffe {greffe}) : {bilan.Ajoutees} copiees et relues, {bilan.DejaPresentes} deja en GED, " +
                                 $"{bilan.Absentes.Count} absentes de la GED de RIG v2, {bilan.Illisibles.Count} illisibles, {bilan.Refus.Count} refus");
                foreach (var a in bilan.Absentes) sortie.WriteLine($"  absente : {a}");
                foreach (var i in bilan.Illisibles) sortie.WriteLine($"  illisible : {i}");
                foreach (var r in bilan.Refus) sortie.WriteLine($"  REFUS : {r}");
                return bilan.SansEcart ? 0 : 1;
            }
            case "inventaire" when Option("v2") is { } v2:
            {
                var tables = Option("tables") is { } t
                    ? t.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    : ReglesTransfert.Decouvrir().Regles.Select(r => r.Table).Order(StringComparer.Ordinal).ToArray();
                await using var cn = new SqlConnection(new SqlConnectionStringBuilder(v2) { ApplicationIntent = ApplicationIntent.ReadOnly }.ConnectionString);
                await cn.OpenAsync(ct);
                var catalogue = await CatalogueV2.LireAsync(cn, ct);
                sortie.WriteLine($"// Colonnes relevees dans {cn.Database} ({cn.DataSource}) le {DateTime.Now:yyyy-MM-dd}.");
                foreach (var nom in tables)
                    sortie.WriteLine(catalogue.Tables.TryGetValue(nom, out var table)
                        ? $"(\"{table.Nom}\", [{string.Join(", ", table.Colonnes.Select(c => $"\"{c.Nom}\""))}]),"
                        : $"// {nom} : absente de {cn.Database}");
                return 0;
            }
            default:
                sortie.WriteLine("Usage : RigV3.Transfert transferer --v2 <chaine> --v3 <chaine> [--lot 50000] [--provisoires] [--exploitation] [--echanges --greffe <code>] [--gabarits-reda [<dossier>]] [--modeles-lot-un [<dossier>]]");
                sortie.WriteLine("        RigV3.Transfert rapport --v3 <chaine> | --liste <fichier> [--exploitation]");
                sortie.WriteLine("        RigV3.Transfert commun --v3 <chaine> --greffe <code> [--exploitation | --echanges]   (sources : RepriseCommune__CommunV2...)");
                sortie.WriteLine("        RigV3.Transfert pieces --v3 <chaine> --greffe <code> [--exploitation]   (pieces numerisees de RIG v2 -> GED V3)");
                sortie.WriteLine("        RigV3.Transfert inventaire --v2 <chaine> [--tables A,B]");
                return 3;
        }
    }

    /// <summary>Le rapport de fin de nuit d'une base (REC-001 T04) : lignes lues, ecrites, rejetees, duree, table par table.</summary>
    public static string Texte(RapportTransfert r)
    {
        var s = new System.Text.StringBuilder();
        s.AppendLine($"Transfert {r.IdTransfert} de {r.BaseV2} : {r.Etat.ToUpperInvariant()} en {r.DureeMs / 1000.0:0.0} s" +
                     (r.InstantaneLe is { } le ? $", etat fige du {le:yyyy-MM-dd HH:mm:ss}" : "") +
                     (r.Passage > 0 ? $", reprise {r.Passage}" : "") +
                     (r.Provisoires > 0 ? $", {r.Provisoires} tables par une regle PROVISOIRE (repetition)" : ""));
        if (r.Motif is not null) s.AppendLine("  " + r.Motif);
        if (r.Etat == "interrompu")
            s.AppendLine($"  point de reprise : {r.PointDeReprise ?? "aucune ligne ecrite"} — relancer la meme commande reprend de la (REC-005)");
        s.AppendLine($"  {"table",-32} {"regle",-12} {"lues",10} {"ecrites",10} {"rejetees",9} {"liens",6} {"ms",8}");
        foreach (var l in r.Tables)
            s.AppendLine($"  {l.TableV2,-32} {l.Regle,-12} {l.Lues,10} {(l.Ecrites?.ToString() ?? "-"),10} {(l.Rejetees?.ToString() ?? "-"),9} " +
                         $"{(l.LiensCasses?.ToString() ?? "-"),6} {l.DureeMs,8}");
        return s.ToString();
    }

    private static Dictionary<string, string> Options(IEnumerable<string> args)
    {
        var o = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var liste = args.ToList();
        for (var i = 0; i < liste.Count; i++)
        {
            if (!liste[i].StartsWith("--", StringComparison.Ordinal)) throw new ArgumentException($"option inattendue : {liste[i]}");
            var cle = liste[i][2..];
            o[cle] = i + 1 < liste.Count && !liste[i + 1].StartsWith("--", StringComparison.Ordinal) ? liste[++i] : "";
        }
        return o;
    }
}
