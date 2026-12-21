using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.Socle;

namespace RigV3.Serveur.Socle.EnvoiDocuments;

/// <summary>Une ligne de la file des courriels d'edition (v2.DEMANDE_EDITION_EMAIL, colonnes DMEEE_ de RIG_DEV lues le 21/12/2026).</summary>
internal sealed record LigneCourriel(int Id, int IdEdition, string? Type, string? Sujet, string? Corps, string? De, string? Copie, bool Html, string? A,
                                     DateTime Creee, DateTime? Envoyee, string? Erreur, int? Relances, DateTime? RelanceLe, DateTime? Annulee)
{
    /// <summary>L'etat de la ligne (<see cref="EtatsCourrielDocument"/>) : l'annulation prime sur l'erreur gardee en historique (OPE_POOL.GetItem).</summary>
    public string Etat => Annulee is not null ? EtatsCourrielDocument.Annule
                        : Envoyee is not null ? EtatsCourrielDocument.Envoye
                        : Erreur is not null ? EtatsCourrielDocument.Erreur
                        : EtatsCourrielDocument.AEnvoyer;

    /// <summary>La cle d'un courriel groupe : destinataires, copie, objet, texte, sans les sauts de ligne (EditionLot2EmettreMails\Mail.cs:96-97).</summary>
    public string Groupe => (A + Copie + Sujet + Corps).Replace("\n", "", StringComparison.Ordinal).Replace("\r", "", StringComparison.Ordinal);
}

/// <summary>Une edition et ce que son courriel lit d'elle (v2.DEMANDE_EDITION).</summary>
internal sealed record EditionCourriel(int Id, string Libelle, string Destinataire, string Phase, string? Document, string? TypeModele, string? Adresse,
                                       string? Sujet, string? Corps);

/// <summary>
/// LA FILE DES COURRIELS D'EDITION dans la base V3 du greffe : v2.DEMANDE_EDITION_EMAIL, la table de RIG v2 recopiee telle quelle, ou la V3
/// prepare deja ses courriels (Commandes web, EnvoisCommandesWeb.DemanderAsync). Toutes les lectures et ecritures passent par la connexion et
/// la transaction de l'appelant. Une base qui n'a pas la table, ou pas une colonne recente (DMEEE_RETRY, DMEEE_DATE_ANNULATION), se lit
/// quand meme : la colonne absente vaut null (les bases des bancs n'en portent qu'une partie).
/// </summary>
internal static class FileCourriels
{
    internal const string Table = "v2.DEMANDE_EDITION_EMAIL";

    /// <summary>Les colonnes de <paramref name="table"/> (vide si elle n'existe pas).</summary>
    internal static async Task<HashSet<string>> ColonnesAsync(SqlConnection cn, SqlTransaction? tx, string table, CancellationToken ct)
    {
        var colonnes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        await using var cmd = new SqlCommand("SELECT name FROM sys.columns WHERE object_id = OBJECT_ID(@t)", cn, tx);
        cmd.Parameters.AddWithValue("@t", table);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) colonnes.Add(r.GetString(0));
        return colonnes;
    }

    /// <summary>Vrai : la base porte la file (les colonnes que RIG v2 a depuis toujours).</summary>
    internal static bool Presente(HashSet<string> c)
        => c.Contains("DMEEE_ID_DMEEE") && c.Contains("DMEEE_ID_DMNED") && c.Contains("DMEEE_TO") && c.Contains("DMEEE_DATE_ENVOI")
           && c.Contains("DMEEE_ERREUR") && c.Contains("DMEEE_DATE_CREATION");

    /// <summary>La liste des colonnes lues, une colonne absente remplacee par NULL sous son nom.</summary>
    internal static string Selection(HashSet<string> c, string alias = "")
    {
        string Col(string nom) => c.Contains(nom) ? alias + nom : "NULL AS " + nom;
        return string.Join(", ", new[]
        {
            "DMEEE_ID_DMEEE", "DMEEE_ID_DMNED", "DMEEE_TYPE", "DMEEE_SUJET", "DMEEE_CORPS", "DMEEE_FROM", "DMEEE_COPY_TO", "DMEEE_CORPS_HTML", "DMEEE_TO",
            "DMEEE_DATE_CREATION", "DMEEE_DATE_ENVOI", "DMEEE_ERREUR", "DMEEE_RETRY", "DMEEE_DATE_RETRY", "DMEEE_DATE_ANNULATION",
        }.Select(Col));
    }

    internal static LigneCourriel Lire(SqlDataReader r)
    {
        string? T(string c) => r[c] is DBNull ? null : Convert.ToString(r[c], CultureInfo.InvariantCulture);
        DateTime? D(string c) => r[c] is DBNull ? null : Convert.ToDateTime(r[c], CultureInfo.InvariantCulture);
        int? N(string c) => r[c] is DBNull ? null : Convert.ToInt32(r[c], CultureInfo.InvariantCulture);
        return new LigneCourriel(Convert.ToInt32(r["DMEEE_ID_DMEEE"], CultureInfo.InvariantCulture), N("DMEEE_ID_DMNED") ?? 0, T("DMEEE_TYPE")?.Trim(),
            T("DMEEE_SUJET"), T("DMEEE_CORPS"), T("DMEEE_FROM"), T("DMEEE_COPY_TO"), r["DMEEE_CORPS_HTML"] is true, T("DMEEE_TO"),
            D("DMEEE_DATE_CREATION") ?? DateTime.MinValue, D("DMEEE_DATE_ENVOI"), T("DMEEE_ERREUR"), N("DMEEE_RETRY"), D("DMEEE_DATE_RETRY"),
            D("DMEEE_DATE_ANNULATION"));
    }

    /// <summary>La DERNIERE ligne de courriel de chaque edition <paramref name="ids"/> (RIG v2 n'en prepare qu'une par edition ; la V3 en ajoute
    /// une a chaque nouvel envoi : la plus recente dit l'etat). <paramref name="verrouiller"/> : la ligne lue est verrouillee jusqu'a la fin de la
    /// transaction (deux agents, ou un passage de la file, n'envoient pas le meme courriel deux fois).</summary>
    internal static async Task<Dictionary<int, LigneCourriel>> DernieresAsync(SqlConnection cn, SqlTransaction? tx, HashSet<string> c, IReadOnlyCollection<int> ids,
                                                                            CancellationToken ct, bool verrouiller = false)
    {
        var lignes = new Dictionary<int, LigneCourriel>();
        if (ids.Count == 0 || !Presente(c)) return lignes;
        var liste = string.Join(", ", ids.Distinct().Select(i => i.ToString(CultureInfo.InvariantCulture)));
        await using var cmd = new SqlCommand($"""
            SELECT {Selection(c, "m.")} FROM {Table} AS m {(verrouiller ? "WITH (UPDLOCK, ROWLOCK)" : "")}
            WHERE m.DMEEE_ID_DMNED IN ({liste})
              AND m.DMEEE_ID_DMEEE = (SELECT MAX(x.DMEEE_ID_DMEEE) FROM {Table} AS x WHERE x.DMEEE_ID_DMNED = m.DMEEE_ID_DMNED)
            """, cn, tx);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) { var l = Lire(r); lignes[l.IdEdition] = l; }
        return lignes;
    }

    /// <summary>Les lignes <paramref name="ids"/>, verrouillees jusqu'a la fin de la transaction.</summary>
    internal static async Task<List<LigneCourriel>> LignesAsync(SqlConnection cn, SqlTransaction tx, HashSet<string> c, IReadOnlyCollection<int> ids, CancellationToken ct)
    {
        var lignes = new List<LigneCourriel>();
        if (ids.Count == 0) return lignes;
        await using var cmd = new SqlCommand($"""
            SELECT {Selection(c)} FROM {Table} WITH (UPDLOCK, ROWLOCK)
            WHERE DMEEE_ID_DMEEE IN ({string.Join(", ", ids.Select(i => i.ToString(CultureInfo.InvariantCulture)))}) ORDER BY DMEEE_ID_DMEEE
            """, cn, tx);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) lignes.Add(Lire(r));
        return lignes;
    }

    /// <summary>
    /// LA FILE A ENVOYER, DemandeEditionEmail.GetListeEmailsNonEnvoyes (DemandeEditionEmail.cs:293-320) : au plus <paramref name="plafond"/> lignes
    /// jamais parties, sans erreur, non annulees, creees il y a plus de 5 minutes (le temps qu'une validation finisse d'ecrire ses editions),
    /// dont l'edition est prete a imprimer ou emise (phase P ou E : son document est produit). La seconde source de RIG v2, les renvois par
    /// destinataire (DEMANDE_EDITION_EMAIL_RETRY), n'est pas lue : la V3 n'en ecrit pas (docs/reconstruction/editions-envoi.md, ecarts).
    /// </summary>
    internal static async Task<List<LigneCourriel>> AEnvoyerAsync(SqlConnection cn, HashSet<string> c, DateTime maintenant, int plafond, CancellationToken ct)
    {
        var lignes = new List<LigneCourriel>();
        if (!Presente(c)) return lignes;
        await using var cmd = new SqlCommand($"""
            SELECT TOP (@plafond) {Selection(c, "m.")} FROM {Table} AS m
            INNER JOIN v2.DEMANDE_EDITION AS e ON e.DMNED_ID_DMNED = m.DMEEE_ID_DMNED
            WHERE m.DMEEE_DATE_ENVOI IS NULL AND m.DMEEE_ERREUR IS NULL {(c.Contains("DMEEE_DATE_ANNULATION") ? "AND m.DMEEE_DATE_ANNULATION IS NULL" : "")}
              AND m.DMEEE_DATE_CREATION < @limite AND e.DMNED_PHASE_TRAITEMENT IN ('P', 'E')
            ORDER BY m.DMEEE_ID_DMEEE
            """, cn);
        cmd.Parameters.AddWithValue("@plafond", plafond);
        cmd.Parameters.AddWithValue("@limite", maintenant.Add(-DelaiAvantEnvoi));
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) lignes.Add(Lire(r));
        return lignes;
    }

    /// <summary>Une ligne n'entre dans la file que creee depuis plus longtemps que ce delai (GetListeEmailsNonEnvoyes : DateTime.Now.AddMinutes(-5)).</summary>
    internal static readonly TimeSpan DelaiAvantEnvoi = TimeSpan.FromMinutes(5);

    /// <summary>Le passage de la file en prend au plus autant (EditionLot2EmettreMails\Mail.cs:95 : GetListeEmailsNonEnvoyes(codeGreffe, 500)).</summary>
    internal const int PlafondPassage = 500;

    /// <summary>
    /// LA RELANCE AUTOMATIQUE DES ENVOIS EN ECHEC, DemandeEditionEmail.NouvelEnvoiMailEnErreur (DemandeEditionEmail.cs:483-510), au debut de chaque
    /// passage (Mail.cs:75) : une ligne en erreur, jamais partie, non annulee, creee depuis moins de <paramref name="jours"/> jours
    /// (NB_JOUR_RETRY_ENVOI_MAIL) est remise en file (erreur effacee, compteur + 1, date de relance) -- au plus <paramref name="essais"/> + 1 fois
    /// par jour (NB_RETRY_ENVOI_MAIL : la V2 refuse au-dela de « RETRY > nbRetry »), une heure au moins apres la relance precedente ; un jour
    /// apres la derniere relance, le compteur repart a zero (« on tente à nouveau chaque jour »). Rend les lignes remises en file.
    /// </summary>
    internal static async Task<int[]> RelancerEnErreurAsync(SqlConnection cn, SqlTransaction tx, HashSet<string> c, DateTime maintenant, int jours, int essais,
                                                           CancellationToken ct)
    {
        var candidates = new List<LigneCourriel>();
        await using (var cmd = new SqlCommand($"""
            SELECT {Selection(c)} FROM {Table} WITH (UPDLOCK, ROWLOCK)
            WHERE DMEEE_ERREUR IS NOT NULL AND DMEEE_DATE_ENVOI IS NULL {(c.Contains("DMEEE_DATE_ANNULATION") ? "AND DMEEE_DATE_ANNULATION IS NULL" : "")}
              AND DMEEE_DATE_CREATION > @depuis
            """, cn, tx))
        {
            cmd.Parameters.AddWithValue("@depuis", maintenant.Date.AddDays(-jours));
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) candidates.Add(Lire(r));
        }
        var relancees = new List<int>();
        foreach (var l in candidates)
        {
            var derniere = l.RelanceLe ?? DateTime.MinValue;
            var compteur = maintenant - derniere >= TimeSpan.FromDays(1) ? 0 : l.Relances ?? 0;
            if (compteur > essais || maintenant - derniere < TimeSpan.FromHours(1)) continue;
            await using var maj = new SqlCommand($"""
                UPDATE {Table} SET DMEEE_ERREUR = NULL, DMEEE_DATE_RETRY = @m, DMEEE_RETRY = @n WHERE DMEEE_ID_DMEEE = @id
                """, cn, tx);
            maj.Parameters.AddWithValue("@m", maintenant);
            maj.Parameters.AddWithValue("@n", compteur + 1);
            maj.Parameters.AddWithValue("@id", l.Id);
            await maj.ExecuteNonQueryAsync(ct);
            relancees.Add(l.Id);
        }
        return [.. relancees];
    }

    /// <summary>
    /// Les AUTRES lignes encore en file qui partiraient dans le MEME courriel que <paramref name="ligne"/> (DemandeEditionEmail.GetListeMemeMessage,
    /// DemandeEditionEmail.cs:355-374) : memes destinataires, copie, objet et texte, ni parties ni annulees.
    /// </summary>
    internal static async Task<int> MemeMessageAsync(SqlConnection cn, SqlTransaction tx, HashSet<string> c, LigneCourriel ligne, CancellationToken ct)
    {
        await using var cmd = new SqlCommand($"""
            SELECT COUNT(*) FROM {Table} WHERE DMEEE_ID_DMEEE <> @id AND DMEEE_DATE_ENVOI IS NULL
              {(c.Contains("DMEEE_DATE_ANNULATION") ? "AND DMEEE_DATE_ANNULATION IS NULL" : "")}
              AND ISNULL(DMEEE_TO, '') = @to AND ISNULL(DMEEE_COPY_TO, '') = @copie AND ISNULL(DMEEE_SUJET, '') = @sujet AND ISNULL(DMEEE_CORPS, '') = @corps
            """, cn, tx);
        cmd.Parameters.AddWithValue("@id", ligne.Id);
        cmd.Parameters.AddWithValue("@to", ligne.A ?? "");
        cmd.Parameters.AddWithValue("@copie", ligne.Copie ?? "");
        cmd.Parameters.AddWithValue("@sujet", ligne.Sujet ?? "");
        cmd.Parameters.AddWithValue("@corps", ligne.Corps ?? "");
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct), CultureInfo.InvariantCulture);
    }

    /// <summary>Les editions <paramref name="ids"/> et ce que leur courriel lit d'elles (une colonne absente de la base vaut null).</summary>
    internal static async Task<Dictionary<int, EditionCourriel>> EditionsAsync(SqlConnection cn, SqlTransaction? tx, IReadOnlyCollection<int> ids, CancellationToken ct)
    {
        var editions = new Dictionary<int, EditionCourriel>();
        if (ids.Count == 0) return editions;
        var c = await ColonnesAsync(cn, tx, "v2.DEMANDE_EDITION", ct);
        if (!c.Contains("DMNED_ID_DMNED")) return editions;
        string Col(string nom) => c.Contains(nom) ? nom : "NULL AS " + nom;
        await using var cmd = new SqlCommand($"""
            SELECT DMNED_ID_DMNED, {Col("DMNED_LIBELLE_DOCUMENT")}, {Col("DMNED_DESIGNATION_DESTINATAIRE")}, {Col("DMNED_PHASE_TRAITEMENT")},
                   {Col("DMNED_NUM_DOCUMENT_EDITION")}, {Col("DMNED_EMAIL_TYPE")}, {Col("DMNED_ADRESSE_MAIL_DESTINATAIRE")}, {Col("DMNED_EMAIL_SUJET")},
                   {Col("DMNED_EMAIL_CORPS")}
            FROM v2.DEMANDE_EDITION WHERE DMNED_ID_DMNED IN ({string.Join(", ", ids.Distinct().Select(i => i.ToString(CultureInfo.InvariantCulture)))})
            """, cn, tx);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            string? T(string col) => r[col] is DBNull ? null : Convert.ToString(r[col], CultureInfo.InvariantCulture)?.Trim() is { Length: > 0 } v ? v : null;
            var id = Convert.ToInt32(r["DMNED_ID_DMNED"], CultureInfo.InvariantCulture);
            editions[id] = new EditionCourriel(id, T("DMNED_LIBELLE_DOCUMENT") ?? $"édition {id}", T("DMNED_DESIGNATION_DESTINATAIRE") ?? "",
                T("DMNED_PHASE_TRAITEMENT") ?? "", T("DMNED_NUM_DOCUMENT_EDITION"), T("DMNED_EMAIL_TYPE"), T("DMNED_ADRESSE_MAIL_DESTINATAIRE"),
                T("DMNED_EMAIL_SUJET"), T("DMNED_EMAIL_CORPS"));
        }
        return editions;
    }

    /// <summary>Une ecriture dans la transaction ; rend le nombre de lignes touchees.</summary>
    internal static async Task<int> EcrireAsync(SqlConnection cn, SqlTransaction tx, string sql, CancellationToken ct, params (string Nom, object? Valeur)[] p)
    {
        await using var cmd = new SqlCommand(sql, cn, tx);
        foreach (var (nom, valeur) in p) cmd.Parameters.AddWithValue(nom, valeur ?? DBNull.Value);
        return await cmd.ExecuteNonQueryAsync(ct);
    }

    /// <summary>Une valeur lue dans la transaction (null : aucune ligne).</summary>
    internal static async Task<object?> ValeurAsync(SqlConnection cn, SqlTransaction? tx, string sql, CancellationToken ct, params (string Nom, object? Valeur)[] p)
    {
        await using var cmd = new SqlCommand(sql, cn, tx);
        foreach (var (nom, valeur) in p) cmd.Parameters.AddWithValue(nom, valeur ?? DBNull.Value);
        var v = await cmd.ExecuteScalarAsync(ct);
        return v is DBNull ? null : v;
    }

    /// <summary>Un texte coupe a la taille de sa colonne.</summary>
    internal static string? Couper(string? texte, int taille) => texte is not null && texte.Length > taille ? texte[..taille] : texte;
}
