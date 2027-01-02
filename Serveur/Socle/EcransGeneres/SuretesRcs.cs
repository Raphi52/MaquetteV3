using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Socle.Echanges;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// LES SÛRETÉS EN ÉCRITURE (lot 28 du plan-ed72ac5b, 25/12/2026 ; RCS-013, docs/reconstruction/modele-v3/registre.md § 11) : ce que les gestes d'inscription, de mention, de radiation, de
/// renouvellement et de correction écrivent pareil. Une partie a son nom dans rcs.Identite (<see cref="PersonnesRcs"/>) ; un passage au registre est UNE ligne, là où RIG v2 en écrivait deux (la
/// mention, puis sa formalité).
/// </summary>
internal static class SuretesRcs
{
    /// <summary>La qualité d'une partie (rcs.PartieSurete.Qualite) et la nature d'un passage au registre (rcs.FormaliteSurete.Nature).</summary>
    internal const string Debiteur = "Debiteur", Creancier = "Creancier", SocieteEmettrice = "SocieteEmettrice", AutreActeur = "Autre", Inscription = "Inscription", Mention = "Mention", Radiation = "Radiation";

    /// <summary>Les parties et les parts nanties, avec leur nom.</summary>
    internal const string Parties = "rcs.PartieSureteNommee", PartsNanties = "rcs.PartsNantiesNommees";

    /// <summary>Une partie de plus, à la suite de celles de sa qualité (ou au rang <paramref name="ordre"/>) ; <paramref name="valeurs"/> : les colonnes de <see cref="Parties"/>.</summary>
    /// <param name="connue">L'identité d'une personne que la base connaît déjà (l'entreprise du débiteur) : la partie est cette personne, qui garde son nom courant.</param>
    internal static async Task<int> AjouterPartieAsync(GesteEnCours geste, int idSurete, string qualite, Dictionary<string, object?> valeurs, CancellationToken ct, int? ordre = null, int? connue = null)
        => await PersonnesRcs.AjouterRoleAsync(geste, Parties, new Dictionary<string, object?>(valeurs)
        {
            ["IdSurete"] = idSurete, ["Qualite"] = qualite, ["Ordre"] = ordre ?? await SuivantAsync(geste, "rcs.PartieSurete", $"IdSurete = @i AND Qualite = N'{qualite}'", idSurete, ct),
        }, ct, connue);

    /// <summary>Un passage au registre de plus. <paramref name="formalite"/> : le jour où le greffe la fait ; null : pas encore passée (la mention d'un renouvellement, que
    /// <see cref="ContenuInscriptionV2.AssurerFormalitesAsync"/> y passe). <paramref name="effet"/> : la date que la mention ou la radiation porte.
    /// <paramref name="aArchiver"/> : son bordereau, une fois édité, se range dans la GED du dossier (ArchivageDepotsRecus.cs).</summary>
    internal static async Task<int> AjouterFormaliteAsync(GesteEnCours geste, int idSurete, string nature, DateTime? formalite, string? registre, CancellationToken ct, DateTime? effet = null, string? texte = null,
        string? typeMention = null, bool editee = false, bool aArchiver = false)
        => await geste.InsererAsync("rcs.FormaliteSurete", "Id", new Dictionary<string, object?>
        {
            ["IdSurete"] = idSurete, ["Nature"] = nature, ["Ordre"] = await SuivantAsync(geste, "rcs.FormaliteSurete", $"IdSurete = @i AND Nature = N'{nature}'", idSurete, ct),
            ["DateFormalite"] = formalite, ["NumeroRegistre"] = registre, ["DateEffet"] = effet, ["Texte"] = texte, ["TypeMention"] = typeMention, ["EstEditee"] = editee,
            ["EtatArchivage"] = aArchiver ? ArchivageDepotsRecus.EtatAArchiver : null,
        }, ct);

    /// <inheritdoc cref="Import.Suretes.PasseInscription"/>
    internal static string PasseInscription(string f) => Import.Suretes.PasseInscription(f);

    /// <summary>Une mention ou une radiation retirée. Son acte reste à l'inscription, comme dans RIG v2 ; un acte d'avant 2023, qui n'était rattaché qu'à elle, la rejoint.</summary>
    internal static async Task RetirerFormaliteAsync(GesteEnCours geste, int idFormalite, CancellationToken ct)
    {
        await geste.EcrireAsync("""
            UPDATE rcs.ActeSurete SET IdFormalite = NULL, IdSurete = ISNULL(IdSurete, (SELECT f.IdSurete FROM rcs.FormaliteSurete AS f WHERE f.Id = @f)) WHERE IdFormalite = @f
            """, ct, new SqlParameter("@f", idFormalite));
        await geste.EcrireAsync("DELETE FROM rcs.FormaliteSurete WHERE Id = @f", ct, new SqlParameter("@f", idFormalite));
    }

    /// <summary>Ce qui part avec une inscription supprimée, dans l'ordre où cela s'efface (les lignes qui en visent d'autres d'abord) : la table, et ses lignes pour l'inscription « @i ».</summary>
    internal static readonly (string Table, string Lignes)[] Dependances =
    [
        (EtatMaritimeV2.Table, "IdSurete = @i"), (Experian, "IdSurete = @i"), ("edi.DebiteurExperian", "IdPartieSurete IN (SELECT Id FROM rcs.PartieSurete WHERE IdSurete = @i)"),
        ("rcs.CommandeEtatSurete", "IdSurete = @i OR IdPartieSurete IN (SELECT Id FROM rcs.PartieSurete WHERE IdSurete = @i)"),
        ("rcs.ActeSurete", "IdSurete = @i OR IdFormalite IN (SELECT Id FROM rcs.FormaliteSurete WHERE IdSurete = @i)"),
        ("rcs.PartsNanties", "IdBienGreve IN (SELECT Id FROM rcs.BienGreve WHERE IdSurete = @i)"),
        ("rcs.BienGreve", "IdSurete = @i"), ("rcs.Note", "IdSurete = @i"), ("rcs.FormaliteSurete", "IdSurete = @i"), ("rcs.PartieSurete", "IdSurete = @i"),
    ];

    /// <summary>Les tables dont une suppression d'inscription garde la copie (<see cref="GesteEnCours.RangerSupprimeeAsync"/>).</summary>
    internal static readonly string[] TablesSupprimees = [.. Dependances.Select(d => d.Table), "rcs.Surete"];

    /// <summary>L'inscription supprimée avec tout ce qu'elle porte (Inscription.Delete, Inscription.cs:1485-1680), copiée d'abord dans les lignes supprimées. Les demandes restent, sans elle ; l'inscription qui la
    /// renouvelait reste, sans précédente ; les adresses et le bateau restent.</summary>
    internal static async Task SupprimerAsync(GesteEnCours geste, int idSurete, CancellationToken ct)
    {
        SqlParameter Id() => new("@i", idSurete);
        await geste.EcrireAsync("DELETE FROM rcs.DemandeObjet WHERE IdSurete = @i OR IdFormaliteSurete IN (SELECT Id FROM rcs.FormaliteSurete WHERE IdSurete = @i)", ct, Id());
        await geste.EcrireAsync("UPDATE rcs.Surete SET IdSuretePrecedente = NULL WHERE IdSuretePrecedente = @i", ct, Id());
        foreach (var (table, lignes) in Dependances)
        {
            var ids = new List<int>();
            await using (var r = await geste.LireAsync($"SELECT Id FROM {table} WHERE {lignes} ORDER BY Id", ct, Id()))
                while (await r.ReadAsync(ct)) ids.Add(r.GetInt32(0));
            foreach (var id in ids) await geste.RangerSupprimeeAsync(table, id, ct);
            if (ids.Count > 0) await geste.EcrireAsync($"DELETE FROM {table} WHERE {lignes}", ct, Id());
        }
        await geste.RangerSupprimeeAsync("rcs.Surete", idSurete, ct);
        await geste.EcrireAsync("DELETE FROM rcs.Surete WHERE Id = @i", ct, Id());
    }

    /// <summary>Où en est l'envoi de l'inscription à Experian (EDI-228).</summary>
    internal const string Experian = "rcs.EnvoiExperian";

    /// <summary>L'inscription a changé aujourd'hui : elle repart chez Experian ce soir. <paramref name="peremption"/> : sa nouvelle date de péremption ; <paramref name="datee"/> : elle change, même pour aucune.</summary>
    internal static async Task ToucherAsync(GesteEnCours geste, int idSurete, CancellationToken ct, bool nonRenouvelable = false, DateTime? peremption = null, bool datee = false)
    {
        await geste.EcrireAsync($"UPDATE rcs.Surete SET {(nonRenouvelable ? "EstRenouvelable = 0, " : "")}{(datee ? "DatePeremption = @p, " : "")}ModifieeLe = @jour WHERE Id = @i", ct,
            new SqlParameter("@jour", geste.Maintenant.Date), new SqlParameter("@p", System.Data.SqlDbType.Date) { Value = (object?)peremption ?? DBNull.Value }, new SqlParameter("@i", idSurete));
        await AEnvoyerAsync(geste, idSurete, ct);
    }

    /// <summary>L'inscription part à Experian au prochain envoi (EnvoiExperian.cs), comme le déclencheur T_INSCRIPTION_MAJ_ETAT_TRANSMISSION de RIG v2 le veut d'une inscription neuve ou changée, même déjà
    /// close. « N » (jamais transmise) le reste.</summary>
    internal static Task AEnvoyerAsync(GesteEnCours geste, int idSurete, CancellationToken ct)
        => geste.EcrireAsync($"""
            UPDATE {Experian} SET Etat = N'M', ChangeLe = @le WHERE IdSurete = @i AND Etat <> N'N';
            INSERT INTO {Experian} (IdSurete, Etat, ChangeLe) SELECT @i, N'M', @le WHERE NOT EXISTS (SELECT 1 FROM {Experian} WHERE IdSurete = @i);
            """, ct, new SqlParameter("@le", geste.Maintenant), new SqlParameter("@i", idSurete));

    /// <summary>Le rang d'une ligne neuve : le plus haut, plus un.</summary>
    internal static async Task<int> SuivantAsync(GesteEnCours geste, string table, string filtre, int id, CancellationToken ct)
    {
        await using var r = await geste.LireAsync($"SELECT ISNULL(MAX(Ordre), 0) + 1 FROM {table} WHERE {filtre}", ct, new SqlParameter("@i", id));
        return await r.ReadAsync(ct) ? Convert.ToInt32(r.GetValue(0), CultureInfo.InvariantCulture) : 1;
    }
}
