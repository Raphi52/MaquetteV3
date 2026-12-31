using Microsoft.Data.SqlClient;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// ECRIRE une partie d'instance (PCOL-013). Les ecrans la disent aux colonnes de la vue <c>pcol.PartieNommee</c> ; ici chaque valeur va chez elle : le nom a la personne
/// (<see cref="PersonnesRcs"/>), les avocats dans pcol.Representation, le reste dans pcol.Partie. Une partie s'efface par <c>DELETE FROM pcol.Partie</c> : ses avocats partent avec elle.
/// </summary>
internal static class Parties
{
    private const string Vue = "pcol.PartieNommee";

    /// <summary>Les codes et le SIREN : vides, ils sont absents (une cle etrangere tient la plupart).</summary>
    private static readonly string[] Codes = ["Civilite", "FormeJuridique", "Siren", "PaysNaissance", "Nationalite", "CodeGreffe", "ModePresentation", "ModeDelivrance"];

    private static readonly (string Qualite, string Avocat, string Presence)[] Representations =
        [("Postulant", "IdPostulant", "PresencePostulant"), ("Plaidant", "IdPlaidant", "PresencePlaidant")];

    /// <summary>
    /// Une partie de plus. Elle est la personne de son entreprise (<c>IdEntreprise</c>, une identite), sinon celle de la partie habituelle dont elle vient (<c>IdRepertoire</c>), sous le nom saisi ;
    /// sinon une personne a elle. Une colonne absente ou nulle garde le defaut de la table.
    /// </summary>
    public static async Task<int> AjouterAsync(GesteEnCours geste, IReadOnlyDictionary<string, object?> valeurs, CancellationToken ct)
    {
        var siennes = await SiennesAsync(geste, valeurs, ct);
        siennes["Denomination"] = siennes.GetValueOrDefault("Denomination") ?? "";
        var connue = await ConnueAsync(geste, valeurs, ct);
        var id = await PersonnesRcs.AjouterRoleAsync(geste, Vue, siennes.Where(v => v.Value is not null).ToDictionary(v => v.Key, v => v.Value), ct, connue);
        await RepresenterAsync(geste, id, valeurs, ct);
        return id;
    }

    /// <summary>Ce qui change dans une partie. Un autre nom est une identite de plus ; une autre entreprise, une autre personne sous le meme nom. Un nom inchange n'ecrit rien.</summary>
    public static async Task ChangerAsync(GesteEnCours geste, int id, IReadOnlyDictionary<string, object?> valeurs, CancellationToken ct)
    {
        var siennes = await SiennesAsync(geste, valeurs, ct);
        if (siennes.ContainsKey("Denomination")) siennes["Denomination"] ??= "";
        if (await ConnueAsync(geste, valeurs, ct) is { } connue
            && await RelancesRsurv.Scalaire(geste, $"SELECT 1 FROM pcol.Partie WHERE Id = @p AND {PersonnesRcs.MemePersonne("IdIdentite", "@c")}", ct,
                new SqlParameter("@p", id), new SqlParameter("@c", connue)) is null or DBNull)
            await PersonnesRcs.TransfererRoleAsync(geste, Vue, id, connue, ct);
        var duNom = siennes.Keys.Where(c => c == "Siren" || PersonnesRcs.SurIdentite(Vue, c)).ToList();
        if (duNom.Count > 0)
            await using (var r = await geste.LireAsync($"SELECT {string.Join(", ", duNom)} FROM {Vue} WHERE Id = @p", ct, new SqlParameter("@p", id)))
                if (await r.ReadAsync(ct))
                    foreach (var c in duNom)
                        if (Equals(r[c] is DBNull ? null : r[c], siennes[c])) siennes.Remove(c);
        await PersonnesRcs.ChangerRoleAsync(geste, Vue, id, siennes, ct);
        await RepresenterAsync(geste, id, valeurs, ct);
    }

    /// <summary>Le meme changement pour toutes les parties d'une instance qui ont cette qualite.</summary>
    public static async Task ChangerCellesAsync(GesteEnCours geste, int idInstance, string qualite, IReadOnlyDictionary<string, object?> valeurs, CancellationToken ct)
    {
        var parties = new List<int>();
        await using (var r = await geste.LireAsync("SELECT Id FROM pcol.Partie WHERE IdInstance = @i AND QualitePartie = @q ORDER BY Ordre, Id", ct,
                         new SqlParameter("@i", idInstance), new SqlParameter("@q", qualite)))
            while (await r.ReadAsync(ct)) parties.Add(r.GetInt32(0));
        foreach (var p in parties) await ChangerAsync(geste, p, valeurs, ct);
    }

    /// <summary>Les colonnes que Partie.DupliquerPartie recopie (Partie.cs:1357-1395) et que la V3 garde : une instance nee d'une autre reprend ses parties.</summary>
    private static readonly string[] Copiees =
    [
        "IdClient", "Ordre", "IdPostulant", "IdPlaidant", "IdEntreprise", "IdRepertoire", "IdAdresse", "Abrege", "Civilite", "Denomination", "FormeJuridique", "CodeGreffe", "Siren",
        "DateNaissance", "Nationalite", "ModePresentation", "TexteAssistance", "TexteEsQualite", "Courriel", "ReferencesPartie", "PresenceJugement", "PresencePostulant", "Telephone",
        "DateActe", "PresencePlaidant", "IdDossierRcs", "NumeroNonInscrit", "AAideTotale", "AAidePartielle", "NumeroAide",
    ];

    /// <summary>Les parties a recopier d'une instance, dans leur ordre : leur qualite, et leurs valeurs pour <see cref="AjouterAsync"/>.</summary>
    /// <param name="condition">Lesquelles, sur QualitePartie.</param>
    public static async Task<List<(string Qualite, Dictionary<string, object?> Valeurs)>> ACopierAsync(GesteEnCours geste, int idInstance, string condition, CancellationToken ct)
    {
        var parties = new List<(string, Dictionary<string, object?>)>();
        await using var r = await geste.LireAsync($"SELECT QualitePartie, {string.Join(", ", Copiees)} FROM {Vue} WHERE IdInstance = @i AND ({condition}) ORDER BY Ordre, Id", ct,
            new SqlParameter("@i", idInstance));
        while (await r.ReadAsync(ct)) parties.Add((r.GetString(0), Copiees.ToDictionary(c => c, c => r[c] is DBNull ? null : r[c])));
        return parties;
    }

    private static async Task<int?> ConnueAsync(GesteEnCours geste, IReadOnlyDictionary<string, object?> valeurs, CancellationToken ct)
        => valeurs.GetValueOrDefault("IdEntreprise") is int entreprise ? entreprise
            : valeurs.GetValueOrDefault("IdRepertoire") is int repertoire
                ? await RelancesRsurv.Scalaire(geste, "SELECT IdIdentite FROM rcs.Repertoire WHERE Id = @r", ct, new SqlParameter("@r", repertoire)) as int? : null;

    /// <summary>Les valeurs que la partie et son nom portent : sans l'entreprise ni les avocats, le dossier par son numero de table.</summary>
    private static async Task<Dictionary<string, object?>> SiennesAsync(GesteEnCours geste, IReadOnlyDictionary<string, object?> valeurs, CancellationToken ct)
    {
        string[] ailleurs = ["IdEntreprise", "IdDossierRcs", "NumeroNonInscrit", .. Representations.SelectMany(q => new[] { q.Avocat, q.Presence })];
        var siennes = valeurs.Where(v => !ailleurs.Contains(v.Key)).ToDictionary(v => v.Key, v => Codes.Contains(v.Key) && v.Value is string s && string.IsNullOrWhiteSpace(s) ? null : v.Value);
        if (valeurs.ContainsKey("IdDossierRcs") || valeurs.ContainsKey("NumeroNonInscrit"))
            siennes["IdDossier"] = valeurs.GetValueOrDefault("IdDossierRcs") ?? (valeurs.GetValueOrDefault("NumeroNonInscrit") is { } nonInscrit
                ? await RelancesRsurv.Scalaire(geste, "SELECT Id FROM rcs.Dossier WHERE NumeroNonInscrit = @n", ct, new SqlParameter("@n", nonInscrit)) as int? : null);
        return siennes;
    }

    /// <summary>Ses avocats : une ligne par qualite, celle dont le numero est dit. Sans avocat, la ligne part, et l'exemplaire qu'il recevait avec elle.</summary>
    private static async Task RepresenterAsync(GesteEnCours geste, int id, IReadOnlyDictionary<string, object?> valeurs, CancellationToken ct)
    {
        foreach (var (qualite, avocat, presence) in Representations)
        {
            var exemplaire = valeurs.GetValueOrDefault(presence);
            if (valeurs.TryGetValue(avocat, out var mandataire))
                await geste.EcrireAsync(mandataire is null
                    ? "DELETE FROM pcol.Representation WHERE IdPartie = @p AND Qualite = @q"
                    : """
                      UPDATE pcol.Representation SET IdMandataire = @m WHERE IdPartie = @p AND Qualite = @q;
                      IF @@ROWCOUNT = 0 INSERT INTO pcol.Representation (IdPartie, Qualite, IdMandataire) VALUES (@p, @q, @m);
                      """, ct, new SqlParameter("@p", id), new SqlParameter("@q", qualite), new SqlParameter("@m", mandataire ?? DBNull.Value));
            if (exemplaire is not null)
                await geste.EcrireAsync("UPDATE pcol.Representation SET PresenceJugement = @e WHERE IdPartie = @p AND Qualite = @q", ct,
                    new SqlParameter("@p", id), new SqlParameter("@q", qualite), new SqlParameter("@e", exemplaire));
        }
    }
}
