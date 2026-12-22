using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// LES MENTIONS D'UNE IMMATRICULATION ET LEUR TEXTE (lot 3 du plan-9ec7f16d, 22/12/2026) : chaque mention du registre (v2.MENTION_OBSERVATION) porte
/// son observation (v2.OBSERVATION_RCS), le texte par défaut de son code (v2.CODE_MENTION) dont RIG v2 remplace les jetons (VB6\Bin Ult\
/// ULT_CPETIOT\ULT_CMPMNTOBS.cls : [ADR_SIEGE] :259, [ADR_PRI] :321, [ADRESSES_AC] :306, [GREFFE_SIEGE_TRA] :495, [DATE_EFFET] :211,
/// [TEXTE_OCCULTATION] :1882). Toutes les mentions des B1_C, D1, A1_C, IAC et B2 validées depuis 2025 dans RIG_DEV en ont une.
/// </summary>
internal sealed partial class EcrivainImmatriculation
{
    // fix-ok: cause mesurée (lot 3 du plan-9ec7f16d, 22/12/2026) -- la mention était écrite sans MNTOB_ID_OBSRC : le registre de la V3 ne disait rien.
    internal const string ChampObservations = "Observations au registre", ColonneMention = "Mention", ColonneTexte = "Texte", ColonneDiffusee = "Diffusée sur l'extrait (oui ou non)";

    /// <summary>Une observation saisie par l'agent (AIRM, AAAAC, NODET, NODOM...) : son code, son texte, sa diffusion sur l'extrait.</summary>
    private sealed record Observation(string Code, string Texte, bool Diffusee);

    /// <summary>Les observations saisies : un code de CODE_MENTION, un texte (vide : celui du code, s'il n'a pas de jeton à remplacer), oui ou non.</summary>
    private static async Task<List<Observation>> LireObservationsAsync(GesteEnCours geste, string etape, string saisie, List<ChampEnErreur> erreurs, CancellationToken ct)
    {
        var observations = new List<Observation>();
        foreach (var l in ListeSaisie.Lire(saisie, etape, ChampObservations, erreurs))
        {
            void RougeLigne(string message) => erreurs.Add(IssueGeste.Champ(etape, ChampObservations, $"Ligne {l.Rang} : {message}"));
            var code = l[ColonneMention].ToUpperInvariant();
            if (code.Length == 0) { RougeLigne("saisissez le code de la mention (AIRM, AAAAC, NODET ou NODOM, par exemple)."); continue; }
            if (await TexteMentionAsync(geste, code, ct) is not { } defaut) { RougeLigne($"la mention « {code} » n'existe pas dans RIG v2 (CODE_MENTION)."); continue; }
            var texte = l[ColonneTexte].Length > 0 ? l[ColonneTexte] : defaut;
            if (l[ColonneTexte].Length == 0 && (defaut.Length == 0 || defaut.Contains('['))) { RougeLigne($"la mention « {code} » n'a pas de texte tout fait : saisissez-le."); continue; }
            var diffusee = l[ColonneDiffusee].ToLowerInvariant();
            if (diffusee is not ("" or "oui" or "non")) { RougeLigne($"« {l[ColonneDiffusee]} » : répondez oui ou non (vide : oui)."); continue; }
            observations.Add(new Observation(code, texte, diffusee != "non"));
        }
        return observations;
    }

    /// <summary>Le texte par défaut d'un code mention ; null si le code (ou la table, dans une base de banc) n'existe pas.</summary>
    private static async Task<string?> TexteMentionAsync(GesteEnCours geste, string code, CancellationToken ct)
    {
        if (!await DemandeClotureeV2.ColonneAsync(geste, "v2.CODE_MENTION", "R_CODEMENTIO_TEXTE_PAR_DEFAUT", ct)) return null;
        await using var r = await geste.LireAsync("SELECT ISNULL(R_CODEMENTIO_TEXTE_PAR_DEFAUT, '') AS Texte FROM v2.CODE_MENTION WHERE R_CODEMENTIO_VALEUR = @c", ct, new SqlParameter("@c", code));
        return await r.ReadAsync(ct) ? r.GetString(0).TrimEnd() : null;
    }

    /// <summary>Une adresse sur une ligne, comme dans les mentions de RIG v2 : « 4 Place Nelson Mandela Immeuble People Connect 38000 GRENOBLE ».</summary>
    private static async Task<string> AdresseSurUneLigneAsync(GesteEnCours geste, int id, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT a.NumeroVoie, a.ComplementNumero, ISNULL(t.Libelle, a.TypeVoie) AS LibelleVoie, a.NomVoie, a.SuiteAdresse, a.CodePostal, a.Localite
            FROM rcs.Adresse AS a LEFT JOIN ref.TypeVoie AS t ON t.Code = a.TypeVoie WHERE a.Id = @i
            """, ct, new SqlParameter("@i", id));
        if (!await r.ReadAsync(ct)) return "";
        return string.Join(" ", new[] { "NumeroVoie", "ComplementNumero", "LibelleVoie", "NomVoie", "SuiteAdresse", "CodePostal", "Localite" }
            .Select(c => FormeLigne.Texte(r, c).Trim()).Where(p => p.Length > 0));
    }

    /// <summary>Le nom du greffe dans une mention (« Greffe du Tribunal de Commerce de Vienne » : R_CODEGREFFE_SIMPLIFIE_EDIT) ; à défaut, son code.</summary>
    private static async Task<string> NomGreffeAsync(GesteEnCours geste, string code, CancellationToken ct)
    {
        if (!await DemandeClotureeV2.ColonneAsync(geste, "ref.Greffe", "LibelleEdition", ct)) return code;
        await using var r = await geste.LireAsync("SELECT LibelleEdition FROM ref.Greffe WHERE Code = @c", ct, new SqlParameter("@c", code));
        return await r.ReadAsync(ct) && FormeLigne.Texte(r, "LibelleEdition").Trim() is { Length: > 0 } nom ? nom : code;
    }

    /// <summary>
    /// Ecrit une mention et son observation. <paramref name="jetons"/> : la valeur de chaque jeton du texte par défaut (« [ADR_SIEGE] » ...) ;
    /// <paramref name="texte"/> : le texte saisi, à la place de celui du code. Une base sans ces tables n'écrit que ce qu'elle a.
    /// </summary>
    private static async Task EcrireMentionAsync(GesteEnCours geste, int idDossier, int idAction, string code, int rang, bool diffusable, string chrono, DateTime jour,
                                                 IReadOnlyDictionary<string, string>? jetons, string? texte, CancellationToken ct)
    {
        if (!await DemandeClotureeV2.TableAsync(geste, "v2.MENTION_OBSERVATION", ct)) return;
        texte ??= await TexteMentionAsync(geste, code, ct);
        foreach (var (jeton, valeur) in jetons ?? new Dictionary<string, string>()) texte = texte?.Replace(jeton, valeur, StringComparison.Ordinal);
        var colonnes = await EditionsV2.ColonnesAsync(geste, "v2.MENTION_OBSERVATION", ct);
        int? idObservation = texte is { Length: > 0 } && colonnes.Contains("MNTOB_ID_OBSRC") && await DemandeClotureeV2.TableAsync(geste, "v2.OBSERVATION_RCS", ct)
            ? await geste.InsererAsync("v2.OBSERVATION_RCS", "OBSRC_ID_OBSRC", new Dictionary<string, object?> { ["OBSRC_TEXTE_MENTION"] = texte }, ct) : null;
        await geste.InsererAsync("v2.MENTION_OBSERVATION", "MNTOB_ID_MNOBS", Present(colonnes, new Dictionary<string, object?>
        {
            ["MNTOB_ID_DSRCS"] = idDossier, ["MNTOB_ID_ACTRC"] = idAction, ["MNTOB_ID_OBSRC"] = idObservation, ["MNTOB_DIFFUSABLE"] = diffusable,
            ["MNTOB_NUM_ORDRE"] = (short)rang, ["MNTOB_DATE_MENTION"] = jour, ["MNTOB_CODE_MENTION"] = code, ["MNTOB_NUM_MENTION"] = chrono,
            ["MNTOB_ETAT_INFO"] = "1", ["MNTOB_DIFFUSABLE_HISTO"] = true, ["MNTOB_ARTICLE60_A_ENVOYER"] = true,
        }), ct);
    }

    private static string DateMention(DateTime? d) => d?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) ?? "";
}
