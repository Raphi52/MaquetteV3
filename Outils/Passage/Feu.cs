using System.Text;
using Microsoft.Data.SqlClient;
using RigV3.Base;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Import;
using RigV3.Serveur.Recopie;
using RigV3.Serveur.Socle.Chaines;
using RigV3.Serveur.Socle.Editions;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Passage;

/// <summary>Ce que dit le feu d'un greffe : ses constats (un seul faux : rouge), et ce qu'un essai laisse passer (<see cref="OptionsPassage.Essai"/>).</summary>
public sealed record Verdict(FicheGreffe? Fiche, IReadOnlyList<Constat> Constats, IReadOnlyList<string> Reserves)
{
    public bool Vert => Constats.All(c => c.Ok);
    public string Manques => string.Join(" ; ", Constats.Where(c => !c.Ok).Select(c => $"{c.Critere} : {c.Detail}"));
}

/// <summary>
/// LE FEU D'UN GREFFE (lot 8 du plan-30d57fd7, 25/12/2026) : peut-il passer a la V3, et sinon que manque-t-il. Lecture seule : rien n'est ecrit, ni dans RIG v2, ni dans
/// la V3, ni au catalogue. Tous les constats sont rendus, pas le premier faux seul : l'exploitant voit d'un coup tout ce qui reste a faire. Le passage
/// (<see cref="MoteurPassage"/>) commence par ce meme feu : un greffe rouge n'est pas touche.
/// </summary>
public static class Feu
{
    /// <summary>Les tables de RIG v2 que les reprises du socle portent (RepriseReglages, RepriseDroits, num.Reprendre), et non l'import.</summary>
    public static readonly IReadOnlySet<string> RepriseSocle = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "PARAMETRAGE", "GREFFE_PARAMETRE", "MAIL_TEMPLATE",
        "UTILISATEUR", "SERVICE", "HABILIT_ROLE_USER", "PROCESSUS_ET_FONCTIONALITE", "HABILIT_ROLE_USER_PROCESSUS", "HABILIT_UTILISATEUR_ROLE_USER",
        "UTILISATEUR_A_POUR_ROLE", "COMPOSER_HABILITATION", "EXPRESSO_MENU", "EXPRESSO_DROITS",
        "NUMERO_METIER", "NUMERO_METIER_SAVE_CDU", "NUMERO_CHRONO_MANQUANT", "GREFFE_NUMERO_LIAISON",
    };

    public static async Task<Verdict> JugerAsync(OptionsPassage o, CancellationToken ct = default)
    {
        var constats = new List<Constat>();
        var reserves = new List<string>();
        void Dire(string critere, bool ok, string detail) => constats.Add(new Constat(critere, ok, detail));
        Verdict Rendre(FicheGreffe? f) => new(f, constats, reserves);

        // Le poste d'abord : rien ne se connecte ailleurs qu'ici sans --exploitation.
        if (!o.Exploitation && !BaseJetable.EstServeurLocal(o.Commune))
        {
            Dire("catalogue", false, $"le catalogue ({new SqlConnectionStringBuilder(o.Commune).DataSource}) n'est pas sur ce poste : le passage d'un greffe se lance chez Amitel, avec --exploitation");
            return Rendre(null);
        }
        if (o.Exploitation && o.Essai)
        {
            Dire("essai", false, "--essai ne va pas avec --exploitation : un vrai greffe ne passe pas en laissant des tables derriere lui");
            return Rendre(null);
        }
        var catalogue = o.Catalogue();
        var fiche = await catalogue.LireAsync(o.CodeGreffe, ct);
        if (fiche is null)
        {
            Dire("catalogue", false, $"le greffe « {o.CodeGreffe} » n'est pas au catalogue commun");
            return Rendre(null);
        }
        if (!o.Exploitation && !BaseJetable.EstServeurLocal($"Server={fiche.Serveur}"))
        {
            Dire("catalogue", false, $"l'instance du greffe ({fiche.Serveur}) n'est pas sur ce poste : le passage d'un greffe se lance chez Amitel, avec --exploitation");
            return Rendre(fiche);
        }
        if (fiche.ArchiveLe is { } le)
        {
            Dire("catalogue", false, $"le greffe {fiche.Code} est deja passe : sa base {fiche.BaseV2} est en archive depuis le {le:yyyy-MM-dd HH:mm}");
            return Rendre(fiche);
        }
        Dire("catalogue", true, $"{fiche.Nom} ({fiche.Code}), {fiche.BaseV2} et {fiche.BaseV3} sur {fiche.Serveur}");
        Dire("fuseau", fiche.Fuseau is not null, fiche.Fuseau ?? "aucun fuseau au catalogue : l'heure du passage ne se lit pas (SOC-007 T04)");
        if (fiche.PassageLocal is { } prevu && o.PassageLocal is { } demande && prevu != demande)
            Dire("date de passage", false, $"le catalogue porte le {prevu:yyyy-MM-dd HH:mm}, pas le {demande:yyyy-MM-dd HH:mm} demande");

        await using var v3 = await OuvrirAsync(catalogue.ConnexionBase(fiche.Serveur, fiche.BaseV3), "base V3", Dire, ct);
        var enCours = v3 is not null && await BaseV3Async(v3, catalogue.ConnexionBase(fiche.Serveur, fiche.BaseV3), fiche, Dire, ct);
        await using var v2 = await OuvrirAsync(catalogue.ConnexionBase(fiche.Serveur, fiche.BaseV2), "base RIG v2", Dire, ct);
        if (v2 is not null)
        {
            await BaseV2Async(v2, fiche, enCours, Dire, ct);
            await TablesAsync(v2, o, Dire, reserves, ct);
        }
        await EntreesAsync(v2, fiche, o, Dire, reserves, ct);
        return Rendre(fiche);
    }

    private static async Task<SqlConnection?> OuvrirAsync(string chaine, string quoi, Action<string, bool, string> dire, CancellationToken ct)
    {
        // Sans pool : la mise en lecture seule de l'archive ferme les sessions, une connexion gardee au pool en serait morte.
        var cn = new SqlConnection(new SqlConnectionStringBuilder(chaine) { Pooling = false }.ConnectionString);
        try
        {
            await cn.OpenAsync(ct);
            return cn;
        }
        catch (SqlException e)
        {
            dire(quoi, false, $"{cn.Database} ne s'ouvre pas : {e.Message}");
            await cn.DisposeAsync();
            return null;
        }
    }

    /// <summary>La base V3 : a jour, jamais servie a un autre greffe ni par l'ancien transfert. Rend vrai si un passage coupe y a deja commence l'archive.</summary>
    private static async Task<bool> BaseV3Async(SqlConnection v3, string connexion, FicheGreffe fiche, Action<string, bool, string> dire, CancellationToken ct)
    {
        var attendues = Migrateur.Lire(Path.Combine(AppContext.BaseDirectory, "migrations")).Select(m => m.Id).ToList();
        var jouees = await Migrateur.JoueesAsync(connexion, ct);
        var retard = attendues.Except(jouees, StringComparer.OrdinalIgnoreCase).ToList();
        dire("base V3 a jour", retard.Count == 0, retard.Count == 0 ? $"{attendues.Count} migrations jouees" : $"{retard.Count} migration(s) a jouer (RigV3.Migrations) : {Extrait(retard)}");
        if (retard.Count > 0) return false;

        var pour = await Etapes.ValeurAsync<string>(v3, "SELECT CodeGreffe FROM soc.Certification;", ct);
        var transferts = await Etapes.ValeurAsync<int>(v3, "IF OBJECT_ID(N'rec.Transfert', N'U') IS NULL SELECT 0 ELSE EXEC (N'SELECT COUNT(*) FROM rec.Transfert');", ct);
        var autres = await Etapes.ValeurAsync<string>(v3, "SELECT STRING_AGG(b.BaseV2, N', ') FROM (SELECT DISTINCT BaseV2 FROM imp.Import WHERE Mode = N'Import' AND BaseV2 <> DB_NAME(DB_ID(@b))) b;", ct, ("@b", fiche.BaseV2));
        var motif = transferts > 0 ? $"elle a deja recu {transferts} transfert(s) de l'ancien outil : la recreer (RigV3.Migrations --creer)"
                  : pour is not null && !string.Equals(pour.Trim(), fiche.Code, StringComparison.OrdinalIgnoreCase) ? $"ses chaines signees sont celles du greffe {pour.Trim()} : une base V3 sert un seul greffe"
                  : autres is not null ? $"elle a deja recu {autres} : une base V3 sert un seul greffe" : null;
        dire("base V3 du greffe", motif is null, motif ?? (pour is null ? "neuve" : "un passage y a deja commence : il reprend"));
        return await Etapes.ValeurAsync<int>(v3, "SELECT COUNT(*) FROM soc.PassageEtape WHERE Etape = @e;", ct, ("@e", EtapesPassage.Archive)) > 0;
    }

    private static async Task BaseV2Async(SqlConnection v2, FicheGreffe fiche, bool archiveCommencee, Action<string, bool, string> dire, CancellationToken ct)
    {
        var fermee = Convert.ToInt32(await LectureV2.ValeurAsync(v2, "SELECT CASE WHEN DATABASEPROPERTYEX(DB_NAME(), 'Updateability') = N'READ_ONLY' THEN 1 ELSE 0 END", ct)) == 1;
        dire("base RIG v2 en service", !fermee || archiveCommencee, !fermee ? "ouverte en ecriture"
            : archiveCommencee ? "restee en lecture seule d'un passage coupe : il reprend" : $"{fiche.BaseV2} est en lecture seule, et ce n'est pas un passage : la rouvrir d'abord");
        var pont = Convert.ToInt32(await LectureV2.ValeurAsync(v2, "SELECT COUNT(*) FROM sys.sql_modules m JOIN sys.objects o ON o.object_id = m.object_id " +
            "WHERE o.schema_id = SCHEMA_ID(N'dbo') AND o.name IN (N'GENERER_NUMERO', N'CHERCHER_NUMERO', N'RESTITUER_NUMERO') AND m.definition LIKE N'%rigv3.%'", ct));
        dire("numerotation de RIG v2", pont == 0, pont == 0 ? "ses propres compteurs" : $"{pont} programme(s) demandent encore leurs numeros a la V3 (ancienne bascule) : la defaire d'abord");
        var droits = await Etapes.ValeurAsync<int>(v2, "SELECT CASE WHEN HAS_PERMS_BY_NAME(DB_NAME(), 'DATABASE', 'ALTER') = 1 AND (HAS_PERMS_BY_NAME(NULL, NULL, 'CREATE ANY DATABASE') = 1 OR HAS_PERMS_BY_NAME(NULL, NULL, 'ALTER ANY DATABASE') = 1) THEN 1 ELSE 0 END;", ct);
        dire("droits du compte", droits == 1, droits == 1 ? "instantane et mise en archive permis" : "ce compte ne peut pas prendre un instantane (CREATE ANY DATABASE) ou mettre la base en lecture seule (ALTER)");
    }

    /// <summary>Les tables de RIG v2 qui portent des lignes et qu'aucune regle ne porte dans la V3 : le greffe y perdrait des donnees de vue. Lu dans
    /// docs/reconstruction/modele-v3/modele-cible.tsv (qui voyage avec l'outil) et dans les regles d'import du serveur : la liste se vide d'elle-meme.</summary>
    private static async Task TablesAsync(SqlConnection v2, OptionsPassage o, Action<string, bool, string> dire, List<string> reserves, CancellationToken ct)
    {
        var (regles, fautes) = DomainesImport.Lire(DomainesImport.Decouvrir());
        if (fautes.Count > 0) { dire("regles d'import", false, string.Join(" ; ", fautes)); return; }
        var portees = regles.Where(r => r.Table.Origine is not null).SelectMany(r => r.Table.Origine!.Jointes.Select(j => j.Table).Append(r.Table.Origine.Table))
                            .Concat(RepriseSocle).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var cible = File.ReadLines(Path.Combine(AppContext.BaseDirectory, "modele-cible.tsv")).Skip(1).Select(l => l.Split('\t')).Where(c => c.Length >= 4)
                        .ToDictionary(c => c[0].Trim(), c => (Sort: c[1].Trim(), Lot: c[3].Trim()), StringComparer.OrdinalIgnoreCase);
        var oubliees = new List<(string Table, string Lot)>();
        await using (var l = await LectureV2.LireAsync(v2, "SELECT t.name, SUM(p.rows) FROM sys.tables t JOIN sys.partitions p ON p.object_id = t.object_id AND p.index_id IN (0, 1) " +
                                                           "WHERE t.schema_id = SCHEMA_ID(N'dbo') AND t.is_ms_shipped = 0 GROUP BY t.name HAVING SUM(p.rows) > 0 ORDER BY t.name", ct))
            while (await l.ReadAsync(ct))
            {
                var nom = l.GetString(0);
                if (portees.Contains(nom) || cible.TryGetValue(nom, out var c) && c.Sort == "archive") continue;
                oubliees.Add((nom, cible.TryGetValue(nom, out var d) ? $"lot {d.Lot} du plan-ed72ac5b" : "inconnue de modele-cible.tsv"));
            }
        if (oubliees.Count == 0) { dire("tables importees", true, $"chaque table remplie de RIG v2 a sa place dans la V3 ({portees.Count} portees, le reste en archive)"); return; }
        var detail = $"{oubliees.Count} table(s) remplie(s) de RIG v2 que rien n'importe encore : " +
                     string.Join(" | ", oubliees.GroupBy(t => t.Lot).OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => $"{g.Key} : {string.Join(", ", g.Select(t => t.Table))}"));
        if (o.Essai) reserves.Add($"ESSAI : {detail}");
        else dire("tables importees", false, detail);
    }

    /// <summary>Ce qui ne vient pas de la base du greffe : la base commune de RIG v2, VidiGED, les gabarits. Chacun se branche par un reglage.</summary>
    private static async Task EntreesAsync(SqlConnection? v2, FicheGreffe fiche, OptionsPassage o, Action<string, bool, string> dire, List<string> reserves, CancellationToken ct)
    {
        var distante = o.Exploitation ? null : new[] { o.Sources.Commun, o.Sources.Impression, o.Sources.Wiki }.OfType<string>().FirstOrDefault(c => !BaseJetable.EstServeurLocal(c));
        if (distante is not null) dire("base commune de RIG v2", false, $"{RepriseCommune.NomSource(distante)} n'est pas sur ce poste (--exploitation chez Amitel)");
        else
        {
            var manques = await RepriseCommune.VerifierSourceAsync(o.Sources, fiche.Code, ct);
            dire("base commune de RIG v2", manques.Count == 0, manques.Count == 0 ? $"{RepriseCommune.NomSource(o.Sources.Commun!)} : parametres d'echange du greffe et catalogue VidiGED" : string.Join(" ; ", manques));
            if (manques.Count > 0) dire("pieces numerisees", false, "les bases VidiGED du greffe sont nommees par la base commune, qui manque");
            else if (v2 is not null)
            {
                await using var commun = new SqlConnection(o.Sources.Commun);
                await commun.OpenAsync(ct);
                var (pieces, motifs, illisibles) = await ImportPiecesNumerisees.VerifierAsync(v2, commun, fiche.Code, o.Supports, ct);
                var bloque = motifs.Any(m => !m.StartsWith("support ", StringComparison.Ordinal)) || illisibles > o.PiecesIllisibles;
                dire("pieces numerisees", !bloque, bloque ? string.Join(" ; ", motifs) : $"{pieces} piece(s) numerisee(s), chaque base VidiGED s'ouvre");
                if (!bloque && illisibles > 0) reserves.Add($"{illisibles} document(s) VidiGED sur un support introuvable, acceptes (--pieces-illisibles {o.PiecesIllisibles}) : {string.Join(" ; ", motifs)}");
            }
        }
        var reda = o.GabaritsReda ?? GabaritsReda.DossierParDefaut(fiche.Code);
        var nReda = Directory.Exists(reda) ? Directory.GetFiles(reda, "$edi_*.doc").Length : 0;
        dire("gabarits REDA", nReda > 0, nReda > 0 ? $"{nReda} gabarit(s) dans {reda}" : $"aucun gabarit ($edi_*.doc) dans « {reda} » (--gabarits-reda)");
        var lotUn = o.ModelesLotUn ?? ModelesLotUn.DossierParDefaut(fiche.Code);
        var nLotUn = Directory.Exists(lotUn) ? Directory.EnumerateFiles(lotUn).Count(f => Path.GetExtension(f).ToLowerInvariant() is ".docx" or ".ht2") : 0;
        dire("modeles d'edition en lot", nLotUn > 0, nLotUn > 0 ? $"{nLotUn} modele(s) dans {lotUn}" : $"aucun modele (.docx, .ht2) dans « {lotUn} » (--modeles-lot-un)");
    }

    private static string Extrait(IReadOnlyList<string> l) => l.Count <= 12 ? string.Join(", ", l) : string.Join(", ", l.Take(12)) + $", ... (+{l.Count - 12})";

    /// <summary>Le feu en clair : une ligne par constat, le verdict a la fin.</summary>
    public static string Texte(string code, Verdict v)
    {
        var s = new StringBuilder();
        s.AppendLine($"Feu du greffe {code}{(v.Fiche is { } f ? $" {f.Nom}" : "")} :");
        foreach (var c in v.Constats) s.AppendLine($"  {(c.Ok ? "OK     " : "MANQUE ")} {c.Critere} — {c.Detail}");
        foreach (var r in v.Reserves) s.AppendLine($"  RESERVE {r}");
        s.Append(v.Vert ? "  VERT : le greffe peut passer." : $"  ROUGE : {v.Constats.Count(c => !c.Ok)} manque(s), le greffe ne passe pas.");
        return s.ToString();
    }
}
