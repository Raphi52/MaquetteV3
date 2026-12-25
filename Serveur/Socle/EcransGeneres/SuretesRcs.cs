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

    /// <summary>La condition SQL « cette formalité passe l'INSCRIPTION au registre » : la sienne, ou, faute de la sienne, celle de la mention faite le même jour. RIG v2 n'en écrivait
    /// alors qu'une pour les deux : 613 sur 230 891, de 2015 à 2022.</summary>
    internal static string PasseInscription(string f)
        => $"({f}.Nature = N'{Inscription}' OR {f}.Nature = N'{Mention}' AND {f}.DateFormalite = (SELECT sur.DateInscription FROM rcs.Surete AS sur WHERE sur.Id = {f}.IdSurete) " +
           $"AND NOT EXISTS (SELECT 1 FROM rcs.FormaliteSurete AS ins WHERE ins.IdSurete = {f}.IdSurete AND ins.Nature = N'{Inscription}'))";

    /// <summary>Une mention ou une radiation retirée. Son acte reste à l'inscription, comme dans RIG v2 ; un acte d'avant 2023, qui n'était rattaché qu'à elle, la rejoint.</summary>
    internal static async Task RetirerFormaliteAsync(GesteEnCours geste, int idFormalite, CancellationToken ct)
    {
        await geste.EcrireAsync("""
            UPDATE rcs.ActeSurete SET IdFormalite = NULL, IdSurete = ISNULL(IdSurete, (SELECT f.IdSurete FROM rcs.FormaliteSurete AS f WHERE f.Id = @f)) WHERE IdFormalite = @f
            """, ct, new SqlParameter("@f", idFormalite));
        await geste.EcrireAsync("DELETE FROM rcs.FormaliteSurete WHERE Id = @f", ct, new SqlParameter("@f", idFormalite));
    }

    /// <summary>L'inscription a changé aujourd'hui.</summary>
    internal static Task ToucherAsync(GesteEnCours geste, int idSurete, CancellationToken ct, bool nonRenouvelable = false)
        => geste.EcrireAsync($"UPDATE rcs.Surete SET {(nonRenouvelable ? "EstRenouvelable = 0, " : "")}ModifieeLe = @jour WHERE Id = @i", ct, new SqlParameter("@jour", geste.Maintenant.Date),
            new SqlParameter("@i", idSurete));

    /// <summary>Le rang d'une ligne neuve : le plus haut, plus un.</summary>
    internal static async Task<int> SuivantAsync(GesteEnCours geste, string table, string filtre, int id, CancellationToken ct)
    {
        await using var r = await geste.LireAsync($"SELECT ISNULL(MAX(Ordre), 0) + 1 FROM {table} WHERE {filtre}", ct, new SqlParameter("@i", id));
        return await r.ReadAsync(ct) ? Convert.ToInt32(r.GetValue(0), CultureInfo.InvariantCulture) : 1;
    }
}
