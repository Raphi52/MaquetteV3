using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.Socle;

namespace RigV3.Serveur.Socle.EnvoiDocuments;

/// <summary>Une ligne de la file des courriels d'edition (soc.CourrielEnvoye, EDI-043 : DEMANDE_EDITION_EMAIL dans RIG v2).</summary>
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

/// <summary>Un courriel a preparer pour une edition. Un objet, un texte ou un expediteur vides sont ceux du modele a l'envoi.</summary>
internal sealed record CourrielAPreparer(int IdEdition, string? Type, string? Sujet, string? Corps, string? De, string? Copie, bool Html, string? A);

/// <summary>Une edition et ce que son courriel lit d'elle (edi.Edition).</summary>
internal sealed record EditionCourriel(int Id, string Libelle, string Destinataire, string Phase, string? Document, string? TypeModele, string? Adresse,
                                       string? Sujet, string? Corps);

/// <summary>
/// LA FILE DES COURRIELS D'EDITION dans la base V3 du greffe : les lignes de soc.CourrielEnvoye qui portent une edition (IdEdition). Une ligne reste
/// quand son courriel est parti ; le courriel remis a la sienne, sans edition, et edi.EditionCourriel les relie. Toutes les lectures et ecritures passent
/// par la connexion et la transaction de l'appelant.
/// </summary>
internal static class FileCourriels
{
    private const string Colonnes = "m.Id, m.IdEdition, m.TypeModele, m.Sujet, m.Corps, m.Expediteur, m.Copie, m.CorpsHtml, m.Destinataires, m.PrepareLe, m.DateEnvoi, m.Erreur, m.NombreRelances, m.RelanceLe, m.AnnuleLe";

    /// <summary>
    /// PREPARE un courriel : une ligne de plus dans la file, sans rien envoyer (DemandeEditionEmail.CreateDemandeEditionEmail). Rend son numero. La seule porte d'un geste vers soc.CourrielEnvoye :
    /// un « Verifier » s'arrete avant, sur l'edition que le geste ecrit d'abord.
    /// </summary>
    internal static async Task<int> PreparerAsync(SqlConnection cn, SqlTransaction tx, CourrielAPreparer c, DateTime maintenant, CancellationToken ct)
        => Convert.ToInt32(await ValeurAsync(cn, tx, """
            INSERT INTO soc.CourrielEnvoye (IdEdition, TypeModele, Sujet, Corps, CorpsHtml, Expediteur, Copie, Destinataires, PrepareLe) OUTPUT inserted.Id
            VALUES (@edition, @type, @sujet, @corps, @html, @de, @copie, @a, @le)
            """, ct, ("@edition", c.IdEdition), ("@type", c.Type), ("@sujet", c.Sujet), ("@corps", c.Corps), ("@html", c.Html), ("@de", c.De), ("@copie", c.Copie), ("@a", c.A), ("@le", maintenant)),
            CultureInfo.InvariantCulture);

    /// <summary>Le nombre de courriels prepares de l'edition <paramref name="idEdition"/> : une edition qui en a un ne se supprime pas.</summary>
    internal static async Task<int> NombreAsync(SqlConnection cn, SqlTransaction? tx, int idEdition, CancellationToken ct)
        => Convert.ToInt32(await ValeurAsync(cn, tx, "SELECT COUNT(*) FROM soc.CourrielEnvoye WHERE IdEdition = @id", ct, ("@id", idEdition)), CultureInfo.InvariantCulture);

    internal static LigneCourriel Lire(SqlDataReader r)
    {
        string? T(string c) => r[c] is DBNull ? null : Convert.ToString(r[c], CultureInfo.InvariantCulture);
        DateTime? D(string c) => r[c] is DBNull ? null : Convert.ToDateTime(r[c], CultureInfo.InvariantCulture);
        int? N(string c) => r[c] is DBNull ? null : Convert.ToInt32(r[c], CultureInfo.InvariantCulture);
        return new LigneCourriel(r.GetInt32(0), N("IdEdition") ?? 0, T("TypeModele")?.Trim(), T("Sujet"), T("Corps"), T("Expediteur"), T("Copie"), r["CorpsHtml"] is true, T("Destinataires"),
            D("PrepareLe") ?? DateTime.MinValue, D("DateEnvoi"), T("Erreur"), N("NombreRelances"), D("RelanceLe"), D("AnnuleLe"));
    }

    /// <summary>La DERNIERE ligne de courriel de chaque edition <paramref name="ids"/> (RIG v2 n'en prepare qu'une par edition ; la V3 en ajoute
    /// une a chaque nouvel envoi : la plus recente dit l'etat). <paramref name="verrouiller"/> : la ligne lue est verrouillee jusqu'a la fin de la
    /// transaction (deux agents, ou un passage de la file, n'envoient pas le meme courriel deux fois).</summary>
    internal static async Task<Dictionary<int, LigneCourriel>> DernieresAsync(SqlConnection cn, SqlTransaction? tx, IReadOnlyCollection<int> ids,
                                                                            CancellationToken ct, bool verrouiller = false)
    {
        var lignes = new Dictionary<int, LigneCourriel>();
        if (ids.Count == 0) return lignes;
        var liste = string.Join(", ", ids.Distinct().Select(i => i.ToString(CultureInfo.InvariantCulture)));
        await using var cmd = new SqlCommand($"""
            SELECT {Colonnes} FROM soc.CourrielEnvoye AS m {(verrouiller ? "WITH (UPDLOCK, ROWLOCK)" : "")}
            WHERE m.IdEdition IN ({liste})
              AND m.Id = (SELECT MAX(x.Id) FROM soc.CourrielEnvoye AS x WHERE x.IdEdition = m.IdEdition)
            """, cn, tx);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) { var l = Lire(r); lignes[l.IdEdition] = l; }
        return lignes;
    }

    /// <summary>Les lignes <paramref name="ids"/>, verrouillees jusqu'a la fin de la transaction.</summary>
    internal static async Task<List<LigneCourriel>> LignesAsync(SqlConnection cn, SqlTransaction tx, IReadOnlyCollection<int> ids, CancellationToken ct)
    {
        var lignes = new List<LigneCourriel>();
        if (ids.Count == 0) return lignes;
        await using var cmd = new SqlCommand($"""
            SELECT {Colonnes} FROM soc.CourrielEnvoye AS m WITH (UPDLOCK, ROWLOCK)
            WHERE Id IN ({string.Join(", ", ids.Select(i => i.ToString(CultureInfo.InvariantCulture)))}) ORDER BY Id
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
    internal static async Task<List<LigneCourriel>> AEnvoyerAsync(SqlConnection cn, DateTime maintenant, int plafond, CancellationToken ct)
    {
        var lignes = new List<LigneCourriel>();
        await using var cmd = new SqlCommand($"""
            SELECT TOP (@plafond) {Colonnes} FROM soc.CourrielEnvoye AS m
            INNER JOIN edi.Edition AS e ON e.Id = m.IdEdition
            WHERE m.Etat = N'AEnvoyer'
              AND m.PrepareLe < @limite AND e.Etat IN ('P', 'E')
            ORDER BY m.Id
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
    internal static async Task<int[]> RelancerEnErreurAsync(SqlConnection cn, SqlTransaction tx, DateTime maintenant, int jours, int essais,
                                                           CancellationToken ct)
    {
        var candidates = new List<LigneCourriel>();
        await using (var cmd = new SqlCommand($"""
            SELECT {Colonnes} FROM soc.CourrielEnvoye AS m WITH (UPDLOCK, ROWLOCK)
            WHERE m.IdEdition IS NOT NULL AND m.Etat = N'Echec'
              AND PrepareLe > @depuis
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
                UPDATE soc.CourrielEnvoye SET Erreur = NULL, RelanceLe = @m, NombreRelances = @n WHERE Id = @id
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
    internal static async Task<int> MemeMessageAsync(SqlConnection cn, SqlTransaction tx, LigneCourriel ligne, CancellationToken ct)
    {
        await using var cmd = new SqlCommand($"""
            SELECT COUNT(*) FROM soc.CourrielEnvoye AS m WHERE m.IdEdition IS NOT NULL AND Id <> @id AND DateEnvoi IS NULL
              AND m.AnnuleLe IS NULL
              AND ISNULL(Destinataires, '') = @to AND ISNULL(Copie, '') = @copie AND ISNULL(Sujet, '') = @sujet AND ISNULL(Corps, '') = @corps
            """, cn, tx);
        cmd.Parameters.AddWithValue("@id", ligne.Id);
        cmd.Parameters.AddWithValue("@to", ligne.A ?? "");
        cmd.Parameters.AddWithValue("@copie", ligne.Copie ?? "");
        cmd.Parameters.AddWithValue("@sujet", ligne.Sujet ?? "");
        cmd.Parameters.AddWithValue("@corps", ligne.Corps ?? "");
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct), CultureInfo.InvariantCulture);
    }

    /// <summary>Les editions <paramref name="ids"/> et ce que leur courriel lit d'elles.</summary>
    internal static async Task<Dictionary<int, EditionCourriel>> EditionsAsync(SqlConnection cn, SqlTransaction? tx, IReadOnlyCollection<int> ids, CancellationToken ct)
    {
        var editions = new Dictionary<int, EditionCourriel>();
        if (ids.Count == 0) return editions;
        await using var cmd = new SqlCommand($"""
            SELECT Id, LibelleDocument, NomDestinataire, Etat, NumeroDocument, TypeCourriel, CourrielDestinataire, SujetCourriel, CorpsCourriel
            FROM edi.Edition WHERE Id IN ({string.Join(", ", ids.Distinct().Select(i => i.ToString(CultureInfo.InvariantCulture)))})
            """, cn, tx);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            string? T(string col) => r[col] is DBNull ? null : Convert.ToString(r[col], CultureInfo.InvariantCulture)?.Trim() is { Length: > 0 } v ? v : null;
            var id = Convert.ToInt32(r["Id"], CultureInfo.InvariantCulture);
            editions[id] = new EditionCourriel(id, T("LibelleDocument") ?? $"édition {id}", T("NomDestinataire") ?? "",
                T("Etat") ?? "", T("NumeroDocument"), T("TypeCourriel"), T("CourrielDestinataire"),
                T("SujetCourriel"), T("CorpsCourriel"));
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
