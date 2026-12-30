using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;

namespace RigV3.Repetition;

/// <summary>Ce que le rejeu d'une modification demande de plus quand un FONDS change de mains, qu'une société en absorbe une autre ou change de nom de domaine (lot 14 du plan-30d57fd7, 30/12/2026) : le fonds et son ancien
/// exploitant sont resaisis comme à l'immatriculation (FondsAsync, RejouerFormalite.cs), le fonds annoncé par un avis préalable (« NQ ») redevient ouvert, les sociétés participantes et les noms de domaine quittent la copie.</summary>
internal static partial class RejouerFormalite
{
    // Des propriétés, pas des champs : RejouerModification.cs les lit en initialisant les siens.
    private static string[] DuFonds => ["DAAC", "DAAP", "DALG", "AFDC", "AFDCC", "ACHA", "RELG", "RALG", "ABDA", "ABDAC"];
    private static string[] Ouvrent => ["DAAC", "DAAP", "DALG"];
    private static string[] FondsEtSocietes => [.. DuFonds, "FUSI", "APAF", "NODOM", "GAEAR"];

    private const string SesOuverts = "SELECT {0} FROM {{ETABLISSEMENT}} WHERE ETBLS_ID_DSRCS = @s AND ETBLS_ID_ACTRC = @a", SesBranches = "(SELECT BRACT_ID_ANACT FROM {BRANCHE_ACTIVITE} WHERE BRACT_ID_ETBLS IN ({0}))";
    private static string Siens(string colonne) => De(SesOuverts, colonne);
    private static string LeursBranches => SesBranches.Replace("{0}", Siens("ETBLS_ID_ETBLS"), StringComparison.Ordinal);

    /// <summary>Le fonds des établissements que l'action a ouverts, celui de leurs branches, leur ancien exploitant, les sociétés d'une fusion et les noms de domaine de la société.</summary>
    private static Table[] TablesFonds =>
    [
        Meme("BRANCHE_ACTIVITE", $"BRACT_ID_ETBLS IN ({Siens("ETBLS_ID_ETBLS")})", "BRACT_NUM_ORDRE, BRACT_ID_ANACT"),
        Meme("MUTATION_FONDS", $"MTFND_ID_MTFND IN ({Siens("ETBLS_ID_MTFND")}) OR MTFND_ID_ANACT IN {LeursBranches}", "MTFND_DATE_ACTE, MTFND_ID_MTFND"),
        Meme("LOI_1956", $"LOI56_ID_LOI56 IN ({Siens("ETBLS_ID_LOI56")}) OR LOI56_ID_ANACT IN {LeursBranches}", "LOI56_DATE_EFFET, LOI56_ID_LOI56"),
        Meme("ENTOURAGE", $"ENTRG_ID_ETBLS IN ({Siens("ETBLS_ID_ETBLS")}) OR ENTRG_ID_ANACT IN {LeursBranches}", "ENTRG_ROLE_ENTOURAGE, ENTRG_ID_ENTRG"),
        Meme("NOMDOMAINE_PM", "NODOMPM_ID_ACTRC = @a", "NODOMPM_ETAT, NODOMPM_NOMDOMAINE"),
    ];

    /// <summary>La saisie du fonds de la demande, et la copie rendue à l'état d'avant pour ce qui n'est pas un établissement.</summary>
    private static async Task FondsAvantAsync(SqlConnection v2, SqlConnection v3, Func<string, Task<List<Dictionary<string, object?>>>> q, Dictionary<string, string> s, Dictionary<string, string> textes, HashSet<string> coches,
        List<Dictionary<string, object?>> nouveaux, List<Dictionary<string, object?>> anciens, List<Dictionary<string, string>> lignes, int dossier)
    {
        if (coches.FirstOrDefault(c => DuFonds.Contains(c) || c is "OETSA" or "OETSL") is { } code && lignes.FirstOrDefault(l => l["Évènements"].Split('+').Contains(code)) is { } ligne)
        {
            // L'établissement que la ligne désigne : le principal qui s'ouvre, sinon le seul que l'action a écrit.
            var sien = nouveaux.FirstOrDefault(n => T(n, "ETBLS_TYPE_ADRESSE") is "EPM" or "EPP" or "APA" or "ESM" && code is not ("OETSA" or "OETSL")) ?? nouveaux.FirstOrDefault(n => T(n, "ETBLS_TYPE_ADRESSE") == "EC") ?? [];
            var porte = new Dictionary<string, object?>(sien, StringComparer.OrdinalIgnoreCase);
            List<Dictionary<string, object?>> exploitants = [];
            if (sien.Count > 0 && code is "ABDA" or "ABDAC" && (await LireAsync(v2, "SELECT TOP (1) * FROM dbo.BRANCHE_ACTIVITE WHERE BRACT_ID_ETBLS = @e ORDER BY BRACT_ID_ANACT DESC", ("@e", sien["ETBLS_ID_ETBLS"]))).FirstOrDefault() is { } branche)
            {
                (ligne["Branche d'activité"], ligne["Début de la branche"], ligne["Origine du fonds"]) = (T(branche, "BRACT_PARTIE_ACTIVITE"), JourFr(branche["BRACT_DATE_DEBUT"]), T(branche, "BRACT_ORIGINE_FONDS"));
                porte["ETBLS_ORIGINE_FONDS"] = branche["BRACT_ORIGINE_FONDS"];
                foreach (var (colonne, table, cle) in new[] { ("ETBLS_ID_MTFND", "MUTATION_FONDS", "MTFND"), ("ETBLS_ID_LOI56", "LOI_1956", "LOI56") })
                    porte[colonne] = (await LireAsync(v2, $"SELECT {cle}_ID_{cle} AS n FROM dbo.{table} WHERE {cle}_ID_ANACT = @b", ("@b", branche["BRACT_ID_ANACT"]))).FirstOrDefault()?["n"];
                exploitants = await LireAsync(v2, "SELECT * FROM dbo.ENTOURAGE WHERE ENTRG_ID_ANACT = @b AND ENTRG_ROLE_ENTOURAGE = 'PE' ORDER BY ENTRG_ID_ENTRG", ("@b", branche["BRACT_ID_ANACT"]));
            }
            // Le précédent exploitant de la demande : une ligne de l'entourage de l'établissement, ou de sa branche ; la mutation en désigne parfois une autre, étrangère à la demande (6645848).
            if (exploitants.Count == 0 && sien.Count > 0) exploitants = await LireAsync(v2, "SELECT * FROM dbo.ENTOURAGE WHERE ENTRG_ID_ETBLS = @e AND ENTRG_ROLE_ENTOURAGE = 'PE' ORDER BY ENTRG_ID_ENTRG", ("@e", sien["ETBLS_ID_ETBLS"]));
            var annonces = anciens.Where(a => Ouvert(a) == "NQ").ToList();
            if (annonces.Count > 0 && code is not "RALG") ligne["Fonds annoncé"] = T(await AdresseAsync(v2, annonces[^1]["ETBLS_ID_ADRBS"]), "ADRBS_NOM_VOIE");
            else if ((await LireAsync(v3, "SELECT 1 AS n FROM rcs.Etablissement WHERE IdDossier = @s AND TypeAdresse = 'NQ' AND EstSupprime = 0", ("@s", dossier))).Count > 0 && code is not ("DALG" or "OETSL" or "RELG" or "RALG" or "DAAP")) ligne["Fonds annoncé"] = "-";
            if (sien.Count > 0 && ((porte["ETBLS_ID_MTFND"] ?? porte["ETBLS_ID_LOI56"]) is not null || exploitants.Count > 0 && T(porte, "ETBLS_ORIGINE_FONDS") is not ("" or "C")))
            {
                await FondsAsync(v2, s, porte, (await q("SELECT * FROM dbo.ACTION_RCS WHERE ACTRC_ID_ACTRC = @a")).Single(), exploitants);
                s["Fonds repris › Origine du fonds"] = T(porte, "ETBLS_ORIGINE_FONDS") switch
                {
                    "A" => "Achat", "AFAV" => "Achat d'un fonds artisanal", "ADJ" => "Adjudication", "ALJ" => "Achat en liquidation judiciaire", "ARJ" => "Achat dans un plan de cession", "AP" => "Apport", "APFAV" => "Apport d'un fonds artisanal",
                    "APAF" => "Apport partiel d'actif", "APF" => "Apport par fusion", "AQF" => "Acquisition par fusion", "TUP" => "Transmission universelle du patrimoine", "LG" => "Location-gérance", "GM" => "Gérance-mandat", "D" => "Donation",
                    "AFA" => "Achat d'un fonds artisanal, sans annonce", "ACL" => "Achat d'une clientèle civile", "APFA" => "Apport d'un fonds artisanal, sans annonce", "CN" => "Concession",
                    // Une location dont l'établissement garde l'origine de son propriétaire.
                    _ => porte["ETBLS_ID_MTFND"] is null ? "Location-gérance" : "Achat",
                };
            }
        }
        // Le locataire-gérant d'un fonds mis en location (MLGE), ou son successeur (MLOG).
        else if (coches.Overlaps(["MLGE", "MLOG"]))
            foreach (var n in nouveaux)
                if ((await LireAsync(v2, "SELECT TOP (1) * FROM dbo.ENTOURAGE WHERE ENTRG_ID_ETBLS = @e AND ENTRG_ROLE_ENTOURAGE = 'LG' AND ISNULL(ENTRG_SUPPRIME, 0) = 0 ORDER BY ENTRG_ID_ENTRG DESC", ("@e", n["ETBLS_ID_ETBLS"]))).FirstOrDefault() is { } locataire)
                    { await PrecedentAsync(v2, s, locataire); break; }
        if (coches.Contains("NODOM"))
        {
            var noms = new List<Dictionary<string, string>>();
            foreach (var n in await q("SELECT * FROM dbo.NOMDOMAINE_PM WHERE NODOMPM_ID_ACTRC = @a ORDER BY NODOMPM_ID_NODOMPM"))
            {
                var parti = T(n, "NODOMPM_ETAT") == "Supprime";
                noms.Add(new() { ["Nom de domaine"] = T(n, "NODOMPM_NOMDOMAINE"), ["Mouvement (ajouté ou supprimé)"] = parti ? "supprimé" : "ajouté" });
                await ExecuterSqlAsync(v3, parti ? "UPDATE rcs.NomDomaine SET Etat = 'Nouveau', IdAction = NULL WHERE Id = @i" : "DELETE FROM rcs.NomDomaine WHERE Id = @i", ("@i", n["NODOMPM_ID_NODOMPM"]));
            }
            s["Société › Noms de domaine de la société"] = Grille(noms);
        }
        if (coches.Contains("MISSI")) await ExecuterSqlAsync(v3, "UPDATE rcs.DossierMorale SET EstMission = 0, DateEffetMission = NULL WHERE IdDossier = @s", ("@s", dossier));
        if (coches.Contains("AESS")) await ExecuterSqlAsync(v3, "UPDATE rcs.DossierMorale SET EstEconomieSociale = 0 WHERE IdDossier = @s", ("@s", dossier));
        if (coches.FirstOrDefault(c => c is "FUSI" or "APAF") is { } fusion)
        {
            const string e = "Fusion, apport › ";
            s[e + (fusion == "FUSI" ? "Fusion (FUSI)" : "Apport partiel d'actif (APAF)")] = "true";
            var texte = textes.GetValueOrDefault(fusion, "");
            if (!coches.Contains("CAPI") && Regex.IsMatch(texte, "augmentation (de|du) capital", RegexOptions.IgnoreCase)) s[e + "L'opération augmente le capital"] = "true";
            var lignesFusion = await q($"SELECT * FROM dbo.ENTOURAGE JOIN dbo.INSCRIT_PM ON INSPM_ID_INSPM = ENTRG_ID_INSPM WHERE INSPM_ID_DSRCS = @s AND ENTRG_ROLE_ENTOURAGE = '{(fusion == "FUSI" ? "FU" : "APA")}' ORDER BY ENTRG_ID_ENTRG");
            // RIG v2 ne relie pas ces lignes à l'action : une société d'une fusion passée n'est pas nommée dans cette mention.
            if ((await q($"SELECT COUNT(*) AS n FROM dbo.EVENEMENT_RCS JOIN dbo.ACTION_RCS ON ACTRC_ID_ACTRC = EVNRC_ID_ACTRC WHERE ACTRC_ID_DSRCS = @s AND EVNRC_CODE_EVENEMENT_RCS = '{fusion}'")).Single()["n"] is > 1)
                lignesFusion.RemoveAll(x => !texte.Contains(T(x, "ENTRG_DENOMINATION"), StringComparison.OrdinalIgnoreCase));
            var societes = new List<Dictionary<string, string>>();
            foreach (var x in lignesFusion)
            {
                var a = x["ENTRG_ID_ADRBS"] is null ? [] : await AdresseAsync(v2, x["ENTRG_ID_ADRBS"]);
                societes.Add(new()
                {
                    ["Rôle (apporteuse ou bénéficiaire)"] = T(x, "ENTRG_TYPE_ROLE") == "B" ? "bénéficiaire" : "apporteuse", ["Dénomination"] = T(x, "ENTRG_DENOMINATION"), ["Forme juridique"] = T(x, "ENTRG_FORME_JURIDIQUE_UTI"), ["SIREN"] = T(x, "ENTRG_NUM_SIREN"),
                    ["Greffe"] = T(x, "ENTRG_CODE_GREFFE"), ["N° de gestion"] = T(x, "ENTRG_NUM_GESTION"), ["N° de voie"] = a.Count == 0 ? "" : NumeroVoie(a), ["Type de voie"] = T(a, "ADRBS_TYPE_VOIE"), ["Voie"] = T(a, "ADRBS_NOM_VOIE"),
                    ["Complément d'adresse"] = a.Count == 0 ? "" : Complement(a), ["Code postal"] = T(a, "ADRBS_CODE_POSTAL"), ["Commune"] = a.Count == 0 ? "" : CommuneDe(a),
                });
                await ExecuterSqlAsync(v3, "DELETE FROM rcs.Entourage WHERE Id = @i", ("@i", x["ENTRG_ID_ENTRG"]));
                // Son dossier à ce greffe, radié ou non le jour de la fusion : RIG v2 en a recopié la date dans l'entourage.
                if (T(x, "ENTRG_NUM_GESTION") is { Length: > 0 } gestion) await ExecuterSqlAsync(v3, """
                    IF NOT EXISTS (SELECT 1 FROM rcs.Dossier WHERE NumeroGestion = @g)
                        INSERT INTO rcs.Dossier (TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, ModifieLe, EtatDossier) SELECT TypeRcs, @g, @n, DateImmatriculation, MotifImmatriculation, ModifieLe, EtatDossier FROM rcs.Dossier WHERE Id = @s
                    UPDATE rcs.Dossier SET DateRadiation = @d, Siren = ISNULL(Siren, @n) WHERE NumeroGestion = @g
                    """, ("@s", dossier), ("@d", x["ENTRG_DATE_ENTOURAGE"] ?? DBNull.Value), ("@g", gestion), ("@n", T(x, "ENTRG_NUM_SIREN") is { Length: 9 } siren ? siren : DBNull.Value));
            }
            s[e + "Sociétés participantes"] = Grille(societes);
        }
    }
}
