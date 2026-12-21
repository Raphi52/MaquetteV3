using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.EcransGeneres;

namespace RigV3.Serveur.Socle.Impression;

/// <summary>
/// SED-006 -- DECLARER LES IMPRIMANTES DU GREFFE ET LES NOMS QUE LES DOCUMENTS UTILISENT (lot 13 du plan-78e3a1ea). Un document, un lot ou une
/// file appellent une imprimante par un NOM LOGIQUE (DMNED_IMPRIMANTE, LOT_NOM_IMPRIMANTE, GPIMP_NOM_IMPRIMANTE) ; le greffe le declare et le
/// redirige vers une imprimante PHYSIQUE (v2.IMPRIMANTE_EDITION : IMPED_NOM_LOGIQUE -> IMPED_NOM_PHYSIQUE), avec ses types de papier (les
/// etiquettes BAC_* de v2.TAG_POSTSCRIPT). Le service d'impression de la V3 (ImprimeurGroupes) n'imprime que sur un nom declare.
///
/// SOURCES (ancien RIG) : « Imprimantes du greffe » (Outils\Impression\PROC_IMP_WIN, onglet des imprimantes lot 2 : OPE_IMP_LOT2,
/// OPE_SAISIE_IMP_LOT2) et ImprimanteLot2 (RigMetier\Edition\ImprimanteLot2.cs), TagPostscript.cs. Ses regles avaient ete reprises dans l'ecran
/// genere PROC_IMP_WIN (EcrivainImprimantesGreffe, retire du menu le 03/12/2026 avec son code : git show 4beff5fb^) -- reprises ICI, partie lot 2 :
///   - DECLARER (OPE_SAISIE_IMP_LOT2.cs:185-193, ImprimanteLot2.CreateImprimanteLot2 :276-283) : le nom et l'imprimante physique obligatoires
///     (MetierObligatoire), 255 caracteres au plus (RIG_DEV) ; les trois types de papier d'office BAC_NORMAL, BAC_SECURISE, BAC_LRAR (:190-192) ;
///     IMPED_ONLY_AMITEL a 0 (le defaut de RIG v2). Un nom deja declare (la casse ignoree) n'est pas ajoute une seconde fois : c'est une
///     modification de sa redirection (la V3 n'a pas deux ecrans pour cela) ;
///   - MODIFIER : le nom est fige (MetierReadOnly), l'imprimante physique et les types changent ; des types changes : les etiquettes « BAC_ »
///     retirees puis une par type (:194-206), chaque type en majuscules sans « BAC_ », un doublon refuse (« Le type de papier '...' existe
///     déjà. », _AjouterTypePapier :148-155) ;
///   - SUPPRIMER (OPE_IMP_LOT2._Supprimer, :168-212) : ses etiquettes puis l'imprimante. RIG v2 fait choisir une imprimante de remplacement et y
///     renvoie les appels (GroupeImpression.RenommerImprimante, :398-415) ; la V3 REFUSE la suppression d'un nom encore appele par un lot ou un
///     groupe (le refus dit combien) -- comme l'ecran genere le faisait.
/// LES NOMS A DECLARER (ajout de la V3, ce que l'onglet « Imprimantes manquantes » de PROC_IMP_WIN montrait pour la base commune) : les noms
/// qu'une edition en attente, un groupe non emis ou un lot appellent sans que le greffe les declare (ni en lot 2, ni en lot 1 IMPRIMANTE_PS).
/// TRACE : famille « reglage », « a cree » / « a modifie » / « a supprime ».
/// </summary>
internal static class DeclarationsImprimantes
{
    /// <summary>Les types de papier d'une imprimante declaree (OPE_SAISIE_IMP_LOT2.cs:190-192).</summary>
    internal static readonly string[] TypesAjout = ["NORMAL", "SECURISE", "LRAR"];

    /// <summary>La longueur de IMPED_NOM_LOGIQUE et IMPED_NOM_PHYSIQUE (varchar(255) sur RIG_DEV).</summary>
    internal const int LongueurMax = 255;

    // ------------------------------------------------------------------ lecture

    internal static async Task<ImprimantesDuGreffe> LireAsync(SqlConnection cn, CancellationToken ct)
    {
        var avecTags = await ExisteAsync(cn, "v2.TAG_POSTSCRIPT", ct);
        var avecPs = await ExisteAsync(cn, "v2.IMPRIMANTE_PS", ct);
        var types = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        if (avecTags)
        {
            await using var cmd = new SqlCommand("""
                SELECT TAGPS_NOM_IMPRIMANTE, SUBSTRING(UPPER(TAGPS_NOM_TAG), 5, 255) FROM v2.TAG_POSTSCRIPT
                WHERE TAGPS_NOM_TAG LIKE 'BAC[_]%' ORDER BY UPPER(TAGPS_NOM_TAG)
                """, cn);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                if (!types.TryGetValue(r.GetString(0).Trim(), out var liste)) types[r.GetString(0).Trim()] = liste = [];
                liste.Add(r.GetString(1).Trim());
            }
        }
        // Les appels : lots, groupes non emis, editions en attente (pas encore emises).
        var appels = new List<(string Nom, int Editions, int Groupes, int Lots)>();
        await using (var cmd = new SqlCommand("""
            SELECT UPPER(Nom), SUM(Editions), SUM(Groupes), SUM(Lots) FROM (
                SELECT LTRIM(RTRIM(DMNED_IMPRIMANTE)) AS Nom, 1 AS Editions, 0 AS Groupes, 0 AS Lots FROM v2.DEMANDE_EDITION
                WHERE DMNED_IMPRIMANTE IS NOT NULL AND ISNULL(DMNED_PHASE_TRAITEMENT, '') <> 'E'
                UNION ALL SELECT LTRIM(RTRIM(GPIMP_NOM_IMPRIMANTE)), 0, 1, 0 FROM v2.GROUPE_IMPRESSION
                WHERE GPIMP_NOM_IMPRIMANTE IS NOT NULL AND ISNULL(GPIMP_PHASE_TRAITEMENT, '') <> 'E'
                UNION ALL SELECT LTRIM(RTRIM(LOT_NOM_IMPRIMANTE)), 0, 0, 1 FROM v2.LOT WHERE LOT_NOM_IMPRIMANTE IS NOT NULL
            ) AS a WHERE Nom <> '' GROUP BY UPPER(Nom)
            """, cn))
        await using (var r = await cmd.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct)) appels.Add((r.GetString(0), r.GetInt32(1), r.GetInt32(2), r.GetInt32(3)));

        var imprimantes = new List<ImprimanteGreffe>();
        await using (var cmd = new SqlCommand("""
            SELECT IMPED_NOM_LOGIQUE, ISNULL(IMPED_NOM_PHYSIQUE, ''), CONVERT(bit, ISNULL(IMPED_ONLY_AMITEL, 0)) FROM v2.IMPRIMANTE_EDITION ORDER BY IMPED_NOM_LOGIQUE
            """, cn))
        await using (var r = await cmd.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct))
            {
                var nom = r.GetString(0).Trim();
                var a = appels.FirstOrDefault(x => x.Nom.Equals(nom, StringComparison.OrdinalIgnoreCase));
                imprimantes.Add(new ImprimanteGreffe(nom, r.GetString(1).Trim(), [.. types.GetValueOrDefault(nom) ?? []], r.GetBoolean(2),
                                                     a.Editions + a.Groupes + a.Lots));
            }
        var connus = new HashSet<string>(imprimantes.Select(i => i.Nom), StringComparer.OrdinalIgnoreCase);
        if (avecPs)
        {
            await using var cmd = new SqlCommand("SELECT R_IMPRIMANTE_VALEUR FROM v2.IMPRIMANTE_PS WHERE R_IMPRIMANTE_VALEUR IS NOT NULL", cn);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) connus.Add(r.GetString(0).Trim());
        }
        var aDeclarer = appels.Where(a => !connus.Contains(a.Nom)).OrderBy(a => a.Nom, StringComparer.Ordinal)
                              .Select(a => new NomADeclarer(a.Nom, a.Editions, a.Groupes, a.Lots)).ToArray();
        return new ImprimantesDuGreffe([.. imprimantes], aDeclarer);
    }

    private static async Task<bool> ExisteAsync(SqlConnection cn, string table, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("SELECT CONVERT(bit, CASE WHEN OBJECT_ID(@t) IS NULL THEN 0 ELSE 1 END)", cn);
        cmd.Parameters.AddWithValue("@t", table);
        return (bool)(await cmd.ExecuteScalarAsync(ct))!;
    }

    /// <summary>Les types de papier saisis (« normal, A3 ») : en majuscules, sans « BAC_ », dans l'ordre ; le doublon refuse.</summary>
    internal static (string[] Types, string? Refus) Types(string saisie)
    {
        var types = new List<string>();
        foreach (var brut in saisie.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var type = brut.ToUpperInvariant().Replace("BAC_", "", StringComparison.Ordinal);
            if (types.Contains(type)) return ([], $"Le type de papier '{type}' existe déjà.");
            types.Add(type);
        }
        return ([.. types], null);
    }

    // ------------------------------------------------------------------ declarer, modifier

    internal static async Task<IssueGeste> DeclarerAsync(GesteEnCours geste, RedirectionImprimante demande, CancellationToken ct)
    {
        var nom = (demande.Nom ?? "").Trim();
        var physique = (demande.Physique ?? "").Trim();
        if (nom.Length == 0) return IssueGeste.Refuser(CreationV2.Obligatoire("Nom"));
        if (physique.Length == 0) return IssueGeste.Refuser(CreationV2.Obligatoire("Redirigée vers l'imprimante physique"));
        if (nom.Length > LongueurMax) return IssueGeste.Refuser($"« Nom » : {LongueurMax} caractères au plus ({nom.Length} saisis).");
        if (physique.Length > LongueurMax)
            return IssueGeste.Refuser($"« Redirigée vers l'imprimante physique » : {LongueurMax} caractères au plus ({physique.Length} saisis).");
        string[]? types = null;
        if (demande.TypesPapier is { } saisis)
        {
            var (lus, refus) = Types(saisis);
            if (refus is not null) return IssueGeste.Refuser(refus);
            types = lus;
        }

        string? existant = null, physiqueAvant = "";
        await using (var r = await geste.LireAsync("""
            SELECT TOP (1) IMPED_NOM_LOGIQUE, ISNULL(IMPED_NOM_PHYSIQUE, '') FROM v2.IMPRIMANTE_EDITION WITH (UPDLOCK, HOLDLOCK) WHERE UPPER(IMPED_NOM_LOGIQUE) = UPPER(@n)
            """, ct, new SqlParameter("@n", nom)))
            if (await r.ReadAsync(ct)) (existant, physiqueAvant) = (r.GetString(0).Trim(), r.GetString(1).Trim());

        if (existant is null)
        {
            await geste.EcrireAsync("INSERT INTO v2.IMPRIMANTE_EDITION (IMPED_NOM_LOGIQUE, IMPED_NOM_PHYSIQUE, IMPED_ONLY_AMITEL) VALUES (@n, @p, 0)", ct,
                new SqlParameter("@n", nom), new SqlParameter("@p", physique));
            var poses = types ?? TypesAjout;
            foreach (var type in poses) await AjouterTagAsync(geste, nom, type, ct);
            return IssueGeste.Ecrit($"Imprimante « {nom} » déclarée dans le greffe, redirigée vers {physique}, types de papier {string.Join(", ", poses)}.",
                [nom], new TraceGeste("reglage", ImprimeurGroupes.Borne($"l'imprimante {nom}", 120), nom, "a cree", null,
                                      new { Nom = nom, Physique = physique, TypesPapier = string.Join(", ", poses) }));
        }

        // Le nom est fige (MetierReadOnly) : un autre nom avec une autre casse est le meme.
        var typesAvant = await TypesAsync(geste, existant, ct);
        var typesApres = types is null ? typesAvant : string.Join(", ", types.Order(StringComparer.Ordinal));
        if (physique == physiqueAvant && typesApres == typesAvant) return IssueGeste.Refuser($"Rien à enregistrer : l'imprimante « {existant} » est déjà redirigée vers {physique}.");
        if (physique != physiqueAvant)
            await geste.EcrireAsync("UPDATE v2.IMPRIMANTE_EDITION SET IMPED_NOM_PHYSIQUE = @p WHERE IMPED_NOM_LOGIQUE = @n", ct,
                new SqlParameter("@p", physique), new SqlParameter("@n", existant));
        if (types is not null && typesApres != typesAvant)
        {
            await geste.EcrireAsync("DELETE FROM v2.TAG_POSTSCRIPT WHERE TAGPS_NOM_IMPRIMANTE = @n AND TAGPS_NOM_TAG LIKE 'BAC[_]%'", ct, new SqlParameter("@n", existant));
            foreach (var type in types) await AjouterTagAsync(geste, existant, type, ct);
        }
        return IssueGeste.Ecrit($"Imprimante « {existant} » enregistrée : redirigée vers {physique}{(types is null ? "" : $", types de papier {typesApres}")}.",
            [existant], new TraceGeste("reglage", ImprimeurGroupes.Borne($"l'imprimante {existant}", 120), existant, "a modifie",
                                       new { Physique = physiqueAvant, TypesPapier = typesAvant }, new { Physique = physique, TypesPapier = typesApres }));
    }

    /// <summary>Les types de papier de l'imprimante, par nom de tag, separes par « , ».</summary>
    private static async Task<string> TypesAsync(GesteEnCours geste, string nom, CancellationToken ct)
    {
        var types = new List<string>();
        await using var r = await geste.LireAsync("""
            SELECT SUBSTRING(UPPER(TAGPS_NOM_TAG), 5, 255) FROM v2.TAG_POSTSCRIPT WHERE TAGPS_NOM_IMPRIMANTE = @n AND TAGPS_NOM_TAG LIKE 'BAC[_]%' ORDER BY UPPER(TAGPS_NOM_TAG)
            """, ct, new SqlParameter("@n", nom));
        while (await r.ReadAsync(ct)) types.Add(r.GetString(0).Trim());
        return string.Join(", ", types.Order(StringComparer.Ordinal));
    }

    /// <summary>Une etiquette de type de papier (TagPostscript.CreateTagPostscript(« BAC_ » + type, nom, « », faux)).</summary>
    private static Task<int> AjouterTagAsync(GesteEnCours geste, string nom, string type, CancellationToken ct)
        => geste.EcrireAsync("""
            INSERT INTO v2.TAG_POSTSCRIPT (TAGPS_NOM_TAG, TAGPS_NOM_IMPRIMANTE, TAGPS_CHAINE_POSTSCRIPT, TAGPS_BAC_MANUEL) VALUES (@t, @n, '', 0)
            """, ct, new SqlParameter("@t", "BAC_" + type), new SqlParameter("@n", nom));

    // ------------------------------------------------------------------ supprimer

    internal static async Task<IssueGeste> SupprimerAsync(GesteEnCours geste, NomImprimante demande, CancellationToken ct)
    {
        var saisi = (demande.Nom ?? "").Trim();
        string? nom = null, physique = "";
        await using (var r = await geste.LireAsync("""
            SELECT TOP (1) IMPED_NOM_LOGIQUE, ISNULL(IMPED_NOM_PHYSIQUE, '') FROM v2.IMPRIMANTE_EDITION WITH (UPDLOCK, HOLDLOCK) WHERE UPPER(IMPED_NOM_LOGIQUE) = UPPER(@n)
            """, ct, new SqlParameter("@n", saisi)))
            if (await r.ReadAsync(ct)) (nom, physique) = (r.GetString(0).Trim(), r.GetString(1).Trim());
        if (nom is null) return IssueGeste.Refuser($"L'imprimante « {saisi} » n'est pas déclarée dans le greffe : rien n'est supprimé.");
        var groupes = await CompterAsync(geste, "SELECT COUNT(*) FROM v2.GROUPE_IMPRESSION WHERE UPPER(GPIMP_NOM_IMPRIMANTE) = UPPER(@n)", nom, ct);
        var lots = await CompterAsync(geste, "SELECT COUNT(*) FROM v2.LOT WHERE UPPER(LOT_NOM_IMPRIMANTE) = UPPER(@n)", nom, ct);
        if (groupes + lots > 0)
            return IssueGeste.Refuser($"L'imprimante « {nom} » est encore appelée par {groupes} groupe(s) d'impression et {lots} lot(s) : RIG v2 renvoie ces appels "
                                      + "vers une imprimante de remplacement avant de la supprimer. Redirigez-la plutôt vers une autre imprimante physique. Rien n'est supprimé.");
        var etiquettes = await geste.EcrireAsync("DELETE FROM v2.TAG_POSTSCRIPT WHERE TAGPS_NOM_IMPRIMANTE = @n", ct, new SqlParameter("@n", nom));
        await geste.EcrireAsync("DELETE FROM v2.IMPRIMANTE_EDITION WHERE IMPED_NOM_LOGIQUE = @n", ct, new SqlParameter("@n", nom));
        return IssueGeste.Ecrit($"Imprimante « {nom} » supprimée du greffe, avec ses {etiquettes} étiquette(s).", [nom],
            new TraceGeste("reglage", ImprimeurGroupes.Borne($"l'imprimante {nom}", 120), nom, "a supprime", new { Nom = nom, Physique = physique }, null));
    }

    private static async Task<int> CompterAsync(GesteEnCours geste, string sql, string nom, CancellationToken ct)
    {
        await using var r = await geste.LireAsync(sql, ct, new SqlParameter("@n", nom));
        return await r.ReadAsync(ct) ? Convert.ToInt32(r.GetValue(0), CultureInfo.InvariantCulture) : 0;
    }
}
