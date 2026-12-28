using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using RigV3.Base;

namespace RigV3.Serveur.Recopie;

// ============================================================
// LA REPRISE DES BASES COMMUNES DE L'ANCIEN RIG (REC-001, migration Base\migrations\REC-001_base-commune.sql ; lot 3 du plan
// « Copie de dev de RIG v3 enrichie », 29/11/2026).
//
// Sept ecrans de RIG v2 lisent des tables qui ne sont pas dans la base du greffe : COMMUN_RIG (requetes metier, journal des
// bornes, actualites, file PaperCut, controle des scans), la base du service d'impression (TRAVAIL_IMPRESSION) et la base WIKI
// du support. La migration leur donne une place dans la base V3 du greffe, au schema commun, aux colonnes de la V2. Cette
// reprise les y copie TELLES QUELLES depuis les bases V2 DESIGNEES PAR REGLAGE :
//
//   RepriseCommune:CommunV2      chaine de connexion de la base commune V2 (COMMUN_RIG)                      obligatoire
//   RepriseCommune:ImpressionV2  celle de la base du service d'impression ; absente = la base commune         facultatif
//                                (la V2 lit TRAVAIL_IMPRESSION par RigGreffe.CodeGreffeCommon, TravailImpressionBD.cs:256)
//   RepriseCommune:WikiV2        celle de la base WIKI du support (RigGreffe.CodeGreffeWiki_Exploit)          facultatif
//
// (variables d'environnement : RepriseCommune__CommunV2...). La lance : « RigV3.Transfert commun --v3 <chaine> --greffe <code> »
// (Outils\Transfert), qui lit ces reglages ; ni le transfert de nuit ni la copie de dev ne l'appellent d'eux-memes.
// Pour chaque table de commun, dans UNE transaction de la base V3 :
//   1. la table source (dbo.<NOM>) doit exister, et porter chaque colonne de la table V3 -- une table absente de la source, ou
//      une famille sans base reglee, est NOMMEE au bilan et au journal (Issue absente / non designee), la table V3 reste vide ;
//      une colonne de la V3 absente de la source est un ecart (rien n'est ecrit pour la table) ; une colonne de la source que la
//      V3 n'a pas est nommee au bilan (la V2 d'un greffe a derive) ;
//   2. ce que la V3 tenait est remplace (chaque passage repart de la V2, comme RepriseDesReglages), les identifiants de la V2
//      gardes (SqlBulkCopy KeepIdentity) ;
//   3. chaque ligne est RELUE et COMPAREE a la source, colonne par colonne, dans l'ordre de la cle (memes cles, memes valeurs,
//      binaires octet par octet). Un ecart annule la table (elle garde son etat d'avant) et se dit au bilan ;
//   4. le passage s'inscrit au journal commun.Reprise (source = serveur et base, jamais la chaine), avec le greffe de la base.
// Toutes les lignes sont reprises, tous greffes confondus : la V2 laisse un agent d'Amitel lire celles des autres greffes
// (Requetes metier, OPE_REQUETE.cs:301-303 ; Suivi d'impression, OPE_RECHERCHE.cs:58-61) ; le filtre par greffe de la V2 est
// celui des LECTURES (LectureCommune.cs). Au deploiement, le volume de TRAVAIL_IMPRESSION et de PAPERCUT de COMMUN_RIG est a
// mesurer avant de le copier dans les 40 bases.
//
// La source n'est que LUE (SELECT seuls, connexion ApplicationIntent=ReadOnly). Preuve : tests\RepriseCommuneCheck, sur des
// bases V2 d'essai du SQL Server du poste. AUCUNE preuve ne lit SQL-PROD : les tables de COMMUN_RIG qu'on reprend n'existent
// qu'en production (COMMUN_RIG de SQL-DEV\DEV n'a que des tables CIP_ / IMP_ vides, mesure du 29/11/2026).
// ============================================================

/// <summary>D'ou viennent les tables d'une famille de la base commune V2.</summary>
public enum FamilleCommune { Commun, Impression, Wiki }

/// <summary>Une table du schema commun : son nom (celui de la V2), sa famille, sa cle (ChampsID de la classe V2).</summary>
public sealed record TableCommune(string Nom, FamilleCommune Famille, string Cle);

/// <summary>Les bases V2 designees par reglage pour la reprise (chaines de connexion ; null = non designee).</summary>
public sealed record SourcesCommunes(string? Commun, string? Impression, string? Wiki)
{
    public const string ReglageCommun = "RepriseCommune:CommunV2";
    public const string ReglageImpression = "RepriseCommune:ImpressionV2";
    public const string ReglageWiki = "RepriseCommune:WikiV2";

    /// <summary>Les sources lues dans la configuration ; la base d'impression est la base commune si elle n'est pas reglee.</summary>
    public static SourcesCommunes DepuisReglages(IConfiguration configuration)
    {
        var commun = Rempli(configuration[ReglageCommun]);
        return new(commun, Rempli(configuration[ReglageImpression]) ?? commun, Rempli(configuration[ReglageWiki]));
    }

    public string? Pour(FamilleCommune f) => f switch
    {
        FamilleCommune.Commun => Commun,
        FamilleCommune.Impression => Impression,
        _ => Wiki,
    };

    /// <summary>Le reglage qui designe la base de la famille <paramref name="f"/>.</summary>
    public static string Reglage(FamilleCommune f) => f switch
    {
        FamilleCommune.Commun => ReglageCommun,
        FamilleCommune.Impression => ReglageImpression,
        _ => ReglageWiki,
    };

    private static string? Rempli(string? s) => string.IsNullOrWhiteSpace(s) ? null : s;
}

/// <summary>Ce que la reprise a fait d'une table : son issue (reprise, absente, non designee, ecart), les lignes lues dans la
/// source et ecrites dans la V3, et ce qui est a savoir (colonnes de la source non reprises, ecart, table absente).</summary>
public sealed record TableReprise(string Table, string Issue, int Lues, int Ecrites, string? Detail);

/// <summary>Le bilan d'un passage de la reprise, table par table.</summary>
public sealed record BilanRepriseCommune(IReadOnlyList<TableReprise> Tables)
{
    /// <summary>Aucune table en ecart (une table absente de la source ou non designee n'est pas un ecart : elle est nommee).</summary>
    public bool SansEcart => Tables.All(t => t.Issue != RepriseCommune.Ecart);
}

public static class RepriseCommune
{
    public const string Reprise = "reprise", Absente = "absente", NonDesignee = "non designee", Ecart = "ecart";

    /// <summary>Les tables du schema commun, dans l'ordre de la migration (aucune cle etrangere : l'ordre est libre).</summary>
    public static IReadOnlyList<TableCommune> Tables { get; } =
    [
        new("REQUETE", FamilleCommune.Commun, "REQ_ID_REQ"),
        new("REQUETE_CRITERE", FamilleCommune.Commun, "REQCRIT_ID_REQCRIT"),
        new("BORNE_LOG", FamilleCommune.Commun, "BRNLG_ID"),
        new("BORNE_LOG_PARAMETRE", FamilleCommune.Commun, "BRNLP_ID"),
        new("NEWS_RIG", FamilleCommune.Commun, "NEWSR_ID_NEWS_RIG"),
        new("NEWS_RIG_GREFFE", FamilleCommune.Commun, "NEWSR_ID_NEWSR"),
        new("TRAVAIL_IMPRESSION", FamilleCommune.Impression, "TRVIMPR_ID"),
        new("PAPERCUT", FamilleCommune.Commun, "PPC_ID_PPC"),
        new("CONTROLE_VIDIGED", FamilleCommune.Commun, "CTRVD_KEY_CTRVD"),
        new("CONTROLE_VIDIGED_EN_COURS", FamilleCommune.Commun, "CTRVE_ID_CTRVE"),
        new("WIKI_DOMAINE", FamilleCommune.Wiki, "WDOM_ID_DOMAINE"),
        new("WIKI_CATEGORIE", FamilleCommune.Wiki, "WCAT_ID_CATEGORIE"),
        new("WIKI_ARTICLE", FamilleCommune.Wiki, "WART_ID_ARTICLE"),
        new("WIKI_ARTICLE_CATEGORIE", FamilleCommune.Wiki, "WARTC_ID_CATEGORIE_ARTICLE"),
        new("WIKI_ARTICLE_FILE", FamilleCommune.Wiki, "WARTF_ID_FILE"),
        // Le catalogue des bases VidiGED (Base/migrations/REC-013_vidiged-base.sql ; lot 20 du plan-0b5d53ce) : le titre executoire
        // d'une IP y trouvait la base de l'ordonnance numerisee. Ses mots de passe restent dans RIG v2 (SOC-118, SOC-001 CA08).
        new("VIDIGED_BASE", FamilleCommune.Commun, "VIDB_ID_VIDB"),
        // Les parametres communs (Base/migrations/REC-016_rig-parametre.sql ; lot 39 du plan-0b5d53ce) : l'article et le palier d'une
        // inscription ou d'une mention en marge (Serveur/Socle/EcransGeneres/ArticlesInscriptionV2.cs).
        new("RIG_PARAMETRE", FamilleCommune.Commun, "PARAM_ID"),
    ];

    /// <summary>
    /// Reprend toutes les tables du schema commun de <paramref name="baseV3"/> (base V3 du greffe <paramref name="codeGreffe"/>)
    /// depuis <paramref name="sources"/>. Une table en ecart est annulee seule ; les autres sont reprises.
    /// </summary>
    public static async Task<BilanRepriseCommune> ReprendreAsync(SourcesCommunes sources, SqlConnection baseV3, string codeGreffe,
                                                                 string auteur, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(codeGreffe);
        ArgumentException.ThrowIfNullOrWhiteSpace(auteur);
        var bilan = new List<TableReprise>();
        foreach (var t in Tables)
        {
            var chaine = sources.Pour(t.Famille);
            TableReprise issue;
            if (chaine is null)
                issue = new(t.Nom, NonDesignee, 0, 0, $"aucune base reglee ({SourcesCommunes.Reglage(t.Famille)}) : table V3 laissee telle quelle");
            else
            {
                await using var source = new SqlConnection(new SqlConnectionStringBuilder(chaine) { ApplicationIntent = ApplicationIntent.ReadOnly }.ConnectionString);
                await source.OpenAsync(ct);
                issue = await ReprendreTableAsync(source, baseV3, t, codeGreffe, auteur, NomSource(chaine), ct);
            }
            if (issue.Issue is NonDesignee) await JournalAsync(baseV3, null, issue, null, codeGreffe, auteur, ct);
            bilan.Add(issue);
        }
        return new(bilan);
    }

    /// <summary>Les deux tables sans lesquelles un greffe ne peut pas passer : les parametres de ses echanges, et ou sont ses pieces numerisees.</summary>
    public static IReadOnlyList<string> Indispensables { get; } = ["RIG_PARAMETRE", "VIDIGED_BASE"];

    /// <summary>AVANT le passage d'un greffe (Outils/Passage), sans rien ecrire : ce qui manque a la base commune reglee pour le reprendre ; vide : rien.</summary>
    public static async Task<IReadOnlyList<string>> VerifierSourceAsync(SourcesCommunes sources, string greffe, CancellationToken ct = default)
    {
        if (sources.Commun is null) return [$"aucune base commune de RIG v2 reglee ({SourcesCommunes.ReglageCommun})"];
        try
        {
            await using var cn = new SqlConnection(new SqlConnectionStringBuilder(sources.Commun) { ApplicationIntent = ApplicationIntent.ReadOnly }.ConnectionString);
            await cn.OpenAsync(ct);
            var manques = new List<string>();
            foreach (var t in Indispensables)
                if ((await ColonnesAsync(cn, null, "dbo", t, ct)).Count == 0) manques.Add($"dbo.{t} absente de {NomSource(sources.Commun)}");
            if (manques.Count > 0) return manques;
            await LectureCommune.LireEchangesAsync(cn, greffe, source: true, null, ct);
            return [];
        }
        // Une erreur de connexion peut citer le compte : seul le numero SQL se publie.
        catch (SqlException e) { return [$"base commune de RIG v2 ({SourcesCommunes.ReglageCommun}) illisible : erreur SQL {e.Number}"]; }
        catch (Exception e) when (e is InvalidOperationException or ArgumentException) { return [e.Message]; }
    }

    /// <summary>Les seules lignes REC-016 du greffe, figees avant le transfert, sans la chaine de connexion.</summary>
    public sealed class Echanges
    {
        internal Echanges(string greffe, string source, DataTable lignes) => (Greffe, Source, Lignes) = (greffe, source, lignes);
        public string Greffe { get; }
        public string Source { get; }
        internal DataTable Lignes { get; }
    }

    /// <summary>Sur une copie commune autorisee du poste uniquement. Aucun acces implicite a la base commune d'exploitation.</summary>
    public static async Task<Echanges> PreparerEchangesAsync(string? greffe, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(greffe) || greffe.Length > 20)
            throw new InvalidOperationException("REC-016 : --greffe doit designer un seul greffe (20 caracteres au plus).");
        var sources = SourcesCommunes.DepuisReglages(new ConfigurationBuilder().AddEnvironmentVariables().Build());
        if (sources.Commun is null || !BaseJetable.EstServeurLocal(sources.Commun))
            throw new InvalidOperationException("REC-016 : RepriseCommune__CommunV2 doit designer une copie commune locale autorisee en lecture.");
        var b = new SqlConnectionStringBuilder(sources.Commun) { ApplicationIntent = ApplicationIntent.ReadOnly };
        if (string.IsNullOrWhiteSpace(b.InitialCatalog))
            throw new InvalidOperationException("REC-016 : base source absente de RepriseCommune__CommunV2.");
        try
        {
            await using var cn = new SqlConnection(b.ConnectionString);
            await cn.OpenAsync(ct);
            var lignes = await LectureCommune.LireEchangesAsync(cn, greffe, source: true, null, ct);
            return new(greffe, NomSource(sources.Commun), lignes);
        }
        catch (SqlException e)
        {
            // Une erreur de connexion peut citer le compte. Ne publier que le numero SQL.
            throw new InvalidOperationException($"REC-016 : lecture de dbo.RIG_PARAMETRE impossible pour {greffe} (RepriseCommune__CommunV2, SQL {e.Number}).");
        }
    }

    /// <summary>Reprise ciblee : ni le catalogue VidiGED ni les autres parametres du greffe ne sont remplaces.</summary>
    public static async Task<TableReprise> ReprendreEchangesAsync(Echanges jeu, SqlConnection v3, string auteur, CancellationToken ct = default)
    {
        var table = Tables.Single(t => t.Nom == jeu.Lignes.TableName);
        var n = jeu.Lignes.Rows.Count;
        await using var tx = (SqlTransaction)await v3.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        try
        {
            await using var del = new SqlCommand($"""
                IF EXISTS (SELECT 1 FROM commun.Reprise WHERE CodeGreffe <> @g)
                    THROW 51016, 'Greffe different de la reprise', 1;
                DELETE FROM commun.RIG_PARAMETRE WHERE {LectureCommune.FiltreEchanges}
                """, v3, tx);
            del.Parameters.Add(new SqlParameter("@g", SqlDbType.NVarChar, 20) { Value = jeu.Greffe });
            await del.ExecuteNonQueryAsync(ct);
            using var copie = Copie(v3, tx, table, jeu.Lignes.Columns.Cast<DataColumn>().Select(c => c.ColumnName));
            await copie.WriteToServerAsync(jeu.Lignes, ct);
            var relues = await LectureCommune.LireEchangesAsync(v3, jeu.Greffe, source: false, tx, ct);
            if (copie.RowsCopied != n || !jeu.Lignes.AsEnumerable().SequenceEqual(relues.AsEnumerable(), DataRowComparer.Default))
                throw new InvalidOperationException($"REC-016 : ecart en relisant commun.RIG_PARAMETRE du greffe {jeu.Greffe}.");
            var detail = string.Join(", ", relues.AsEnumerable().Select(r => $"{r["PARAM_NOM"]} ({r["PARAM_ID"]})"));
            var reprise = new TableReprise(table.Nom, Reprise, n, copie.RowsCopied, detail);
            await JournalAsync(v3, tx, reprise, jeu.Source, jeu.Greffe, auteur, ct);
            await tx.CommitAsync(ct);
            return reprise;
        }
        catch (SqlException e)
        {
            throw new InvalidOperationException(e.Number == 51016
                ? $"REC-016 : la base V3 appartient a un autre greffe que {jeu.Greffe}."
                : $"REC-016 : ecriture de commun.RIG_PARAMETRE refusee pour {jeu.Greffe} (SQL {e.Number}).");
        }
    }

    private static SqlBulkCopy Copie(SqlConnection v3, SqlTransaction tx, TableCommune t, IEnumerable<string> colonnes)
    {
        var copie = new SqlBulkCopy(v3, SqlBulkCopyOptions.KeepIdentity | SqlBulkCopyOptions.KeepNulls, tx)
            { DestinationTableName = $"commun.{Sql.Q(t.Nom)}", BulkCopyTimeout = 0, EnableStreaming = true };
        foreach (var c in colonnes) copie.ColumnMappings.Add(c, c);
        return copie;
    }

    /// <summary>Le serveur et la base d'une chaine de connexion, pour le journal (jamais l'identifiant ni le mot de passe).</summary>
    public static string NomSource(string chaine)
    {
        var b = new SqlConnectionStringBuilder(chaine);
        return $"{b.DataSource}/{b.InitialCatalog}";
    }

    private static async Task<TableReprise> ReprendreTableAsync(SqlConnection source, SqlConnection v3, TableCommune t, string codeGreffe,
                                                               string auteur, string nomSource, CancellationToken ct)
    {
        var colonnesSource = await ColonnesAsync(source, null, "dbo", t.Nom, ct);
        if (colonnesSource.Count == 0)
        {
            var absente = new TableReprise(t.Nom, Absente, 0, 0, $"dbo.{t.Nom} absente de {nomSource} : table V3 laissee telle quelle");
            await JournalAsync(v3, null, absente, nomSource, codeGreffe, auteur, ct);
            return absente;
        }
        var colonnesV3 = await ColonnesAsync(v3, null, "commun", t.Nom, ct);
        var manquantes = colonnesV3.Where(c => !colonnesSource.Contains(c, StringComparer.OrdinalIgnoreCase)).ToList();
        if (manquantes.Count > 0)
        {
            var ecart = new TableReprise(t.Nom, Ecart, 0, 0, $"colonnes de commun.{t.Nom} absentes de dbo.{t.Nom} ({nomSource}) : {string.Join(", ", manquantes)}");
            await JournalAsync(v3, null, ecart, nomSource, codeGreffe, auteur, ct);
            return ecart;
        }
        var enTrop = colonnesSource.Where(c => !colonnesV3.Contains(c, StringComparer.OrdinalIgnoreCase)).ToList();
        var noteEnTrop = enTrop.Count > 0 ? $"colonnes de la source non reprises (absentes de la V3) : {string.Join(", ", enTrop)}" : null;

        var liste = string.Join(", ", colonnesV3.Select(Sql.Q));
        var selection = $"SELECT {liste} FROM dbo.{Sql.Q(t.Nom)} ORDER BY {Sql.Q(t.Cle)}";
        await using var tx = (SqlTransaction)await v3.BeginTransactionAsync(ct);
        int lues, ecrites;
        try
        {
            await using (var del = new SqlCommand($"DELETE FROM commun.{Sql.Q(t.Nom)};", v3, tx) { CommandTimeout = 0 })
                await del.ExecuteNonQueryAsync(ct);
            await using (var lecture = new SqlCommand(selection, source) { CommandTimeout = 0 })
            await using (var lecteur = await lecture.ExecuteReaderAsync(ct))
            using (var copie = Copie(v3, tx, t, colonnesV3))
            {
                await copie.WriteToServerAsync(lecteur, ct);
                ecrites = copie.RowsCopied;
            }
            await using (var compte = new SqlCommand($"SELECT COUNT(*) FROM dbo.{Sql.Q(t.Nom)}", source) { CommandTimeout = 0 })
                lues = Convert.ToInt32(await compte.ExecuteScalarAsync(ct));
            var ecarts = await ComparerAsync(source, v3, tx, t, colonnesV3, ct);
            if (lues != ecrites) ecarts.Insert(0, $"{lues} lignes dans la source, {ecrites} ecrites");
            if (ecarts.Count > 0)
            {
                await tx.RollbackAsync(ct);
                var ecart = new TableReprise(t.Nom, Ecart, lues, 0,
                    $"la copie ne relit pas la source, table remise dans son etat d'avant : {string.Join(" ; ", ecarts.Take(5))}" +
                    (ecarts.Count > 5 ? $" (et {ecarts.Count - 5} autres)" : ""));
                await JournalAsync(v3, null, ecart, nomSource, codeGreffe, auteur, ct);
                return ecart;
            }
            var reprise = new TableReprise(t.Nom, Reprise, lues, ecrites, noteEnTrop);
            await JournalAsync(v3, tx, reprise, nomSource, codeGreffe, auteur, ct);
            await tx.CommitAsync(ct);
            return reprise;
        }
        catch (Exception e) when (e is SqlException or InvalidOperationException)
        {
            // Une valeur que la table V3 ne tient pas (texte trop long, type d'une V2 qui a derive) : la table est annulee, nommee.
            // Une erreur grave a pu terminer la transaction cote serveur : elle n'a alors plus de connexion, rien a annuler.
            if (tx.Connection is not null) await tx.RollbackAsync(CancellationToken.None);
            var ecart = new TableReprise(t.Nom, Ecart, 0, 0, $"copie refusee par la base V3, table remise dans son etat d'avant : {e.Message}");
            await JournalAsync(v3, null, ecart, nomSource, codeGreffe, auteur, ct);
            return ecart;
        }
    }

    /// <summary>
    /// Compare <c>dbo.NOM</c> de <paramref name="source"/> et <c>commun.NOM</c> de <paramref name="v3"/>, ligne par ligne dans l'ordre
    /// de la cle, sur les colonnes de la V3 : rend chaque ecart (ligne manquante, en trop, valeur differente), vide si identiques.
    /// </summary>
    public static async Task<List<string>> ComparerAsync(SqlConnection source, SqlConnection v3, SqlTransaction? tx, TableCommune t,
                                                         CancellationToken ct = default)
        => await ComparerAsync(source, v3, tx, t, await ColonnesAsync(v3, tx, "commun", t.Nom, ct), ct);

    private static async Task<List<string>> ComparerAsync(SqlConnection source, SqlConnection v3, SqlTransaction? tx, TableCommune t,
                                                          IReadOnlyList<string> colonnes, CancellationToken ct)
    {
        var liste = string.Join(", ", colonnes.Select(Sql.Q));
        var ecarts = new List<string>();
        await using var cmdV2 = new SqlCommand($"SELECT {liste} FROM dbo.{Sql.Q(t.Nom)} ORDER BY {Sql.Q(t.Cle)}", source) { CommandTimeout = 0 };
        await using var cmdV3 = new SqlCommand($"SELECT {liste} FROM commun.{Sql.Q(t.Nom)} ORDER BY {Sql.Q(t.Cle)}", v3, tx) { CommandTimeout = 0 };
        await using var l2 = await cmdV2.ExecuteReaderAsync(CommandBehavior.SequentialAccess, ct);
        await using var l3 = await cmdV3.ExecuteReaderAsync(CommandBehavior.SequentialAccess, ct);
        var iCle = colonnes.Select((c, i) => (c, i)).First(x => string.Equals(x.c, t.Cle, StringComparison.OrdinalIgnoreCase)).i;
        bool a2 = await l2.ReadAsync(ct), a3 = await l3.ReadAsync(ct);
        object?[]? v2 = a2 ? Ligne(l2) : null, v3l = a3 ? Ligne(l3) : null;
        while ((v2 is not null || v3l is not null) && ecarts.Count < 50)
        {
            var cle2 = v2 is null ? (int?)null : Convert.ToInt32(v2[iCle]);
            var cle3 = v3l is null ? (int?)null : Convert.ToInt32(v3l[iCle]);
            if (cle3 is null || (cle2 is not null && cle2 < cle3))
            {
                ecarts.Add($"{t.Cle} = {cle2} : dans la source, pas dans la V3");
                v2 = await l2.ReadAsync(ct) ? Ligne(l2) : null;
                continue;
            }
            if (cle2 is null || cle3 < cle2)
            {
                ecarts.Add($"{t.Cle} = {cle3} : dans la V3, pas dans la source");
                v3l = await l3.ReadAsync(ct) ? Ligne(l3) : null;
                continue;
            }
            for (var i = 0; i < colonnes.Count; i++)
                if (!Egales(v2![i], v3l![i]))
                    ecarts.Add($"{t.Cle} = {cle2}, {colonnes[i]} : source « {Montrer(v2[i])} », V3 « {Montrer(v3l[i])} »");
            v2 = await l2.ReadAsync(ct) ? Ligne(l2) : null;
            v3l = await l3.ReadAsync(ct) ? Ligne(l3) : null;
        }
        return ecarts;
    }

    private static object?[] Ligne(SqlDataReader r)
    {
        var v = new object?[r.FieldCount];
        for (var i = 0; i < r.FieldCount; i++) v[i] = r.IsDBNull(i) ? null : r.GetValue(i);
        return v;
    }

    private static bool Egales(object? a, object? b) => (a, b) switch
    {
        (null, null) => true,
        (byte[] x, byte[] y) => x.AsSpan().SequenceEqual(y),
        (string x, string y) => string.Equals(x, y, StringComparison.Ordinal),
        // Un float de la source (RIG_PARAMETRE.PARAM_VALEUR_FLOAT) est un decimal dans commun (SOC-901_regles-modele-commun,
        // aucun float dans le modele neuf) : compare a l'echelle de la colonne V3, celle ou la copie l'a range.
        (double x, decimal y) => decimal.Round((decimal)x, y.Scale) == y,
        _ => Equals(a, b),
    };

    private static string Montrer(object? v) => v switch
    {
        null => "NULL",
        byte[] b => $"{b.Length} octets",
        DateTime d => d.ToString("yyyy-MM-dd HH:mm:ss.fff"),
        string s when s.Length > 60 => s[..60] + "…",
        _ => Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture) ?? "",
    };

    /// <summary>Les colonnes de <paramref name="schema"/>.<paramref name="table"/>, dans leur ordre ; vide si la table n'existe pas.</summary>
    private static async Task<List<string>> ColonnesAsync(SqlConnection cn, SqlTransaction? tx, string schema, string table, CancellationToken ct)
    {
        await using var cmd = new SqlCommand(
            "SELECT c.name FROM sys.columns AS c WHERE c.object_id = OBJECT_ID(QUOTENAME(@s) + N'.' + QUOTENAME(@t), N'U') ORDER BY c.column_id", cn, tx);
        cmd.Parameters.Add(new SqlParameter("@s", SqlDbType.NVarChar, 128) { Value = schema });
        cmd.Parameters.Add(new SqlParameter("@t", SqlDbType.NVarChar, 128) { Value = table });
        var noms = new List<string>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) noms.Add(r.GetString(0));
        return noms;
    }

    private static async Task JournalAsync(SqlConnection v3, SqlTransaction? tx, TableReprise t, string? source, string codeGreffe,
                                           string auteur, CancellationToken ct)
    {
        await using var cmd = new SqlCommand(
            "INSERT INTO commun.Reprise (TableV2, Source, CodeGreffe, Lues, Ecrites, Issue, Detail, Auteur) " +
            "VALUES (@t, @s, @g, @l, @e, @i, @d, @a);", v3, tx);
        cmd.Parameters.Add(new SqlParameter("@t", SqlDbType.NVarChar, 128) { Value = t.Table });
        cmd.Parameters.Add(new SqlParameter("@s", SqlDbType.NVarChar, 300) { Value = (object?)source ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@g", SqlDbType.NVarChar, 20) { Value = codeGreffe });
        cmd.Parameters.Add(new SqlParameter("@l", SqlDbType.Int) { Value = t.Lues });
        cmd.Parameters.Add(new SqlParameter("@e", SqlDbType.Int) { Value = t.Ecrites });
        cmd.Parameters.Add(new SqlParameter("@i", SqlDbType.NVarChar, 20) { Value = t.Issue });
        cmd.Parameters.Add(new SqlParameter("@d", SqlDbType.NVarChar, -1) { Value = (object?)t.Detail ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@a", SqlDbType.NVarChar, 128) { Value = auteur });
        await cmd.ExecuteNonQueryAsync(ct);
    }
}
