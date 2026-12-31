using Microsoft.Data.SqlClient;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// CE QUI RESTE À ENVOYER D'UNE HYPOTHÈQUE MARITIME (type Q) au portail des sûretés mobilières (lot 19 du plan-30d57fd7, 30/12/2026 ; EDI-219). Le geste de l'agent pose l'état,
/// Echanges/HypothequesMaritimes.cs l'envoie et le referme.
///
/// SOURCE : Inscription.IsInscriptionBlockchain (Inscription.cs:908-913), IsModifiablee, IsSupprimable et leurs messages (:2016-2190) ; OPE_NUM_INSCRIPTION.cs:204-217 ; ULT_0INSBKC, ULT_9RADREN.
/// Un greffe dont le réglage IsBlockchain n'est pas à 1 n'a pas d'état : l'inscription s'y traite comme les autres.
/// </summary>
internal static class EtatMaritimeV2
{
    internal const string Type = "Q", Table = "rcs.EnvoiHypothequeMaritime";
    internal const string Nouveau = "Nouveau", Envoye = "EnvoyeBlockchain", Modifie = "Modifie", Radie = "Radie", ModifieEtRadie = "ModifieEtRadie";

    internal const string EnTransmission = "Des données de l'inscription sont en cours de transmission au portail de consultation des suretés mobilières. Merci de réessayer plus tard.";
    private const string Incoherent = "L'inscription n'est pas accessible suite à un problème technique (Incohérence entre l'état traitement et l'UUID Blockchain). Merci de vous rapprocher d'Amitel";
    private const string Inconnu = "L'inscription n'est pas accessible suite à un problème technique (l'état traitement Blockchain contient une valeur inconnue). Merci de vous rapprocher d'Amitel";
    internal const string DateBloquee = "L'inscription n'est pas encore ajoutée dans la Blockchain. La modification de la date de radiation est bloquante. Veuillez vous rapprocher d'Amitel";

    /// <summary>L'état d'une inscription ; vide : aucune ligne.</summary>
    internal sealed record Etat(string Valeur, string? Uuid);

    /// <summary>Le greffe envoie-t-il les inscriptions de ce type au portail ?</summary>
    internal static async Task<bool> EstSuivieAsync(DemandeInscriptionV2.Lecture lire, string type, DateTime date, CancellationToken ct)
    {
        if (type != Type) return false;
        await using var r = await lire("""
            SELECT TOP (1) Valeur FROM rcs.ReglageSurete WHERE Nom = 'IsBlockchain' AND (TypeSurete = @t OR TypeSurete IS NULL) AND DateActivation <= @d
            ORDER BY CASE WHEN TypeSurete IS NULL THEN 1 ELSE 0 END, DateActivation DESC
            """, ct, new SqlParameter("@t", type), new SqlParameter("@d", date));
        return await r.ReadAsync(ct) && FormeLigne.Texte(r, "Valeur").Trim() == "1";
    }

    private static async Task<Etat> LireAsync(DemandeInscriptionV2.Lecture lire, int idSurete, CancellationToken ct)
    {
        await using var r = await lire($"SELECT Etat, Uuid FROM {Table} WHERE IdSurete = @i", ct, new SqlParameter("@i", idSurete));
        return await r.ReadAsync(ct) ? new(r.GetString(0), FormeLigne.Texte(r, "Uuid") is { Length: > 0 } uuid ? uuid : null) : new("", null);
    }

    /// <summary>Ce que l'agent veut faire de l'inscription.</summary>
    internal enum Geste
    {
        /// <summary>La corriger ou y porter une mention : possible avant son premier envoi.</summary>
        Modifier,

        /// <summary>La radier ou la renouveler : le portail doit déjà la connaître.</summary>
        Radier,

        /// <summary>La supprimer : aucun envoi ne doit être en attente.</summary>
        Supprimer,
    }

    internal static Geste DuProcessus(string processus) => processus switch
    {
        EcrivainRadiationInscription.Processus or EcrivainRenouvellementInscription.Processus => Geste.Radier,
        EcrivainSuppressionInscription.Processus => Geste.Supprimer,
        _ => Geste.Modifier,
    };

    /// <summary>Pourquoi l'inscription ne se traite pas maintenant, aux mots de RIG v2 ; null : elle se traite.</summary>
    internal static async Task<string?> RefusAsync(DemandeInscriptionV2.Lecture lire, DemandeInscriptionV2.Inscription i, Geste geste, CancellationToken ct)
    {
        if (!await EstSuivieAsync(lire, i.Type, i.Date, ct)) return null;
        var refus = Refus(await LireAsync(lire, i.Id, ct), geste);
        return refus is not null && geste == Geste.Supprimer ? $"L'inscription ne peut pas être supprimé - {refus}" : refus;
    }

    internal static string? Refus(Etat e, Geste geste) => (e.Valeur, e.Uuid is not null) switch
    {
        (Nouveau, true) => Incoherent,
        (Nouveau, false) => geste == Geste.Radier ? EnTransmission : null,
        (Envoye, false) => EnTransmission,
        (Envoye, true) => null,
        (Modifie or Radie or ModifieEtRadie, false) => Incoherent,
        (Modifie or Radie or ModifieEtRadie, true) => geste == Geste.Supprimer ? EnTransmission : null,
        _ => Inconnu,
    };

    /// <summary>Une inscription neuve, saisie ou née d'un renouvellement : à créer au portail.</summary>
    internal static async Task NouvelleAsync(GesteEnCours geste, int idSurete, string type, DateTime date, CancellationToken ct)
    {
        if (await EstSuivieAsync(geste.LireAsync, type, date, ct))
            await geste.InsererAsync(Table, "Id", new Dictionary<string, object?> { ["IdSurete"] = idSurete, ["Etat"] = Nouveau, ["TraiteLe"] = geste.Maintenant }, ct);
    }

    /// <summary>L'inscription radiée (RAD_INS) : une modification en attente part avec la radiation.</summary>
    internal static Task RadieeAsync(GesteEnCours geste, DemandeInscriptionV2.Inscription i, CancellationToken ct)
        => PasserAsync(geste, i, e => e is Modifie or ModifieEtRadie ? ModifieEtRadie : Radie, ct);

    /// <summary>L'ancienne inscription d'un renouvellement : sa mention et sa radiation partent ensemble.</summary>
    internal static Task RenouveleeAsync(GesteEnCours geste, DemandeInscriptionV2.Inscription i, CancellationToken ct) => PasserAsync(geste, i, _ => ModifieEtRadie, ct);

    /// <summary>Une mention ou une correction ; <paramref name="radiation"/> : la date de radiation a changé avec elle. Avant le premier envoi, l'inscription partira telle qu'elle est.</summary>
    internal static Task ModifieeAsync(GesteEnCours geste, DemandeInscriptionV2.Inscription i, CancellationToken ct, bool radiation = false)
        => PasserAsync(geste, i, e => e == Nouveau ? null : radiation || e is Radie or ModifieEtRadie ? ModifieEtRadie : Modifie, ct);

    /// <summary>La correction qui touche la date de radiation d'une inscription que le portail ne connaît pas encore (XINS) : refusée.</summary>
    internal static async Task<bool> RadiationBloqueeAsync(GesteEnCours geste, DemandeInscriptionV2.Inscription i, CancellationToken ct)
        => await EstSuivieAsync(geste.LireAsync, i.Type, i.Date, ct) && await LireAsync(geste.LireAsync, i.Id, ct) is { Uuid: null };

    private static async Task PasserAsync(GesteEnCours geste, DemandeInscriptionV2.Inscription i, Func<string, string?> suivant, CancellationToken ct)
    {
        if (!await EstSuivieAsync(geste.LireAsync, i.Type, i.Date, ct)) return;
        var avant = await LireAsync(geste.LireAsync, i.Id, ct);
        if (suivant(avant.Valeur) is not { } apres) return;
        await geste.EcrireAsync($"UPDATE {Table} SET Etat = @e, TraiteLe = @d WHERE IdSurete = @i", ct,
            new SqlParameter("@e", apres), new SqlParameter("@d", geste.Maintenant), new SqlParameter("@i", i.Id));
    }
}
