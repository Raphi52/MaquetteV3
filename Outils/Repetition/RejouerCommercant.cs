using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;

namespace RigV3.Repetition;

/// <summary>
/// REJOUER LA MODIFICATION D'UN COMMERCANT OU D'UN AGENT COMMERCIAL (MA1, MAC ; lot 4 du plan-30d57fd7, 26/12/2026) : ce que RejouerModification.cs ne sait pas d'une personne physique.
/// L'ancien domicile, l'ancien nom et le conjoint se relisent dans le texte des mentions de RIG v2 ; l'etat du dossier d'avant une cessation temporaire, une reprise ou une mention
/// d'office rapportee se deduit de l'evenement.
/// </summary>
internal static partial class RejouerFormalite
{
    private static async Task CommercantAvantAsync(SqlConnection v2, SqlConnection v3, Func<string, Task<List<Dictionary<string, object?>>>> q, Dictionary<string, string> s, Dictionary<string, string> textes,
        HashSet<string> coches, int dossier, DateTime effet)
    {
        const string e = "Commerçant › ";
        string Entre(string mention, string motif) => Regex.Match(textes.GetValueOrDefault(mention, ""), motif, RegexOptions.Singleline) is { Success: true } m ? m.Groups[1].Value.Trim() : "";
        var pp = (await q("SELECT * FROM dbo.INSCRIT_PP WHERE INSPP_ID_DSRCS = @s")).Single();
        // Micro-entrepreneur ce jour-la, ou non : le tarif de son annonce le dit (9 : gratuite), quoi que le dossier soit devenu depuis (6882773).
        if (await q("SELECT BDCCR_TARIF_BO_APPLIQUE AS n FROM dbo.ACTION_RCS JOIN dbo.BODACC ON BDCCR_ID_BDCRC = ACTRC_ID_BDCRC WHERE ACTRC_ID_ACTRC = @a") is [var annonceV2, ..] && T(annonceV2, "n") is "9" or "1")
            await ExecuterSqlAsync(v3, "UPDATE rcs.Dossier SET EstAutoEntrepreneur = @m WHERE Id = @s", ("@m", T(annonceV2, "n") == "9"), ("@s", dossier));
        // L'activite corrigee dans RIG v2 apres la validation : l'annonce garde celle que l'agent avait saisie (6873913, 6932793, 6966857).
        if (coches.Overlaps(["AACT", "SACT"]) && await q("""
            SELECT X.BDCRCX_ACTIVITE_DECLAREE AS annoncee, V.ACTVT_ACTIVITE_DECLAREE AS inscrite FROM dbo.ACTION_RCS JOIN dbo.BODACC_RCS_XML AS X ON X.BDCRCX_ID_BDCRC = ACTRC_ID_BDCRC
            JOIN dbo.ETABLISSEMENT ON ETBLS_ID_ACTRC = ACTRC_ID_ACTRC AND ETBLS_TYPE_ADRESSE IN ('EPP', 'AEPP') JOIN dbo.ACTIVITE AS V ON V.ACTVT_ID_ACTVT = ETBLS_ID_ACTVT WHERE ACTRC_ID_ACTRC = @a
            """) is [var publiee, ..] && T(publiee, "annoncee") is { Length: > 0 } annoncee && annoncee != T(publiee, "inscrite"))
            _activiteDAlors = (T(publiee, "inscrite"), annoncee);
        if (coches.Overlaps(["DOMI", "RUEPP"]))
        {
            var a = await AdresseAsync(v2, pp["INSPP_ID_ADRBS"]);
            (s[e + "N° de voie"], s[e + "Type de voie"], s[e + "Voie"], s[e + "Complément d'adresse"], s[e + "Code postal"], s[e + "Commune"], s[e + "Pays"], s[e + "Avant la voie (lieu-dit, bâtiment)"]) =
                (NumeroVoie(a), T(a, "ADRBS_TYPE_VOIE"), T(a, "ADRBS_NOM_VOIE"), Complement(a), T(a, "ADRBS_CODE_POSTAL"), CommuneDe(a), Pays(a), Avant(a));
            if (coches.Contains("RUEPP")) s[e + "Par décision municipale (RUEPP)"] = "true";
            var ancienne = Entre(coches.Contains("DOMI") ? "DOMIP" : "RUEPP", @"Ancienne adresse : (.*?)\s*\r?\n");
            var lue = Regex.Match(ancienne, @"^(.*?) ?(\d{5}) (.*)$");
            await ExecuterSqlAsync(v3, """
                INSERT INTO rcs.Adresse (NomVoie, CodePostal, Localite) VALUES (@v, @c, @l);
                UPDATE rcs.DossierPhysique SET IdAdresseDomicile = SCOPE_IDENTITY() WHERE IdDossier = @s
                """, ("@v", lue.Success ? lue.Groups[1].Value : ancienne), ("@c", lue.Success ? lue.Groups[2].Value : null), ("@l", lue.Success ? lue.Groups[3].Value : ""), ("@s", dossier));
        }
        Task Nommer(string colonne, string valeur) => ExecuterSqlAsync(v3, $"UPDATE rcs.Identite SET {colonne} = @v WHERE Id IN (SELECT IdIdentite FROM rcs.Dossier WHERE Id = @s UNION SELECT IdIdentite FROM rcs.DossierPhysique WHERE IdDossier = @s)",
            ("@v", valeur.Length > 0 ? valeur : null), ("@s", dossier));
        if (coches.Contains("NUSA"))
        {
            s[e + "Nouveau nom d'usage"] = T(pp, "INSPP_NOM_USAGE") is { Length: > 0 } usage ? usage : "-";
            await Nommer("NomUsage", Entre("NUSA", @"Ancien[^:]*: (.*?)\s*\r?\n"));
        }
        if (coches.Contains("NOPA"))
        {
            s[e + "Nouveau nom de naissance"] = T(pp, "INSPP_PATRONYME");
            await Nommer("Patronyme", Entre("NOPA", @"Ancien[^:]*: (.*?)\s*\r?\n"));
        }
        if (coches.Contains("COLL"))
        {
            var m = Regex.Match(textes.GetValueOrDefault("COLL", ""), @"^\s*(Ajout|Suppression|Modification)[^\n]*\n\s*(\S+)\s+([^\r\n]*)", RegexOptions.IgnoreCase);
            var geste = m.Success ? m.Groups[1].Value[..1].ToUpperInvariant() + m.Groups[1].Value[1..].ToLowerInvariant() : "";
            // Écrit par l'agent (6522766), les prénoms y précèdent le nom : « Mme <prénoms> <nom> née <nom> le... n'est plus conjoint ».
            var qui = Regex.Replace(m.Groups[3].Value, @"\s+(née?|n'est|à compter)\b.*$", "").Trim();
            var (nom, prenoms) = qui.Length > 0 && qui.Split(' ')[0].Any(char.IsLower) && Regex.Match(qui, @"^(.*?)\s+(\p{Lu}[\p{Lu}' -]+)$") is { Success: true } inverse ? (inverse.Groups[2].Value, inverse.Groups[1].Value) : Decouper(qui);
            (s[e + "Conjoint collaborateur"], s[e + "Conjoint — civilité"], s[e + "Conjoint — nom"], s[e + "Conjoint — prénoms"]) = (geste, m.Groups[2].Value.ToUpperInvariant() switch { "MONSIEUR" or "M." or "M" => "MR", "MADAME" => "MME", var autre => autre }, nom, prenoms);
            await ExecuterSqlAsync(v3, "UPDATE rcs.DossierPhysique SET EstConjointCollaborateur = @c WHERE IdDossier = @s", ("@c", geste != "Ajout"), ("@s", dossier));
        }
        if (coches.Contains("CTEM"))
        {
            s[e + "Cessation temporaire d'activité (CTEM)"] = "true";
            await ExecuterSqlAsync(v3, "UPDATE rcs.Dossier SET EtatDossier = '1', DateCessation = NULL, DateFormaliteCessation = NULL, DateRadiation = NULL WHERE Id = @s", ("@s", dossier));
        }
        // Ce qui est rapporte etait encore inscrit : la cessation, ou la radiation, d'office ; une reprise suit une cessation temporaire.
        if (coches.Overlaps(["MORCA", "RACT", "MORAP"]))
            await ExecuterSqlAsync(v3, $"UPDATE rcs.Dossier SET EtatDossier = '{(coches.Contains("MORAP") ? 5 : 2)}', DateCessation = @e, DateFormaliteCessation = @e, DateRadiation = {(coches.Contains("MORAP") ? "@e" : "NULL")} WHERE Id = @s", ("@e", effet), ("@s", dossier));
        if (coches.Contains("MORCE")) await ExecuterSqlAsync(v3, "UPDATE rcs.Dossier SET EtatDossier = '5', DateRadiation = @e WHERE Id = @s", ("@e", effet), ("@s", dossier));
    }

    /// <summary>« DUPONT DURAND Marie Claire » : le nom en capitales, puis les prenoms.</summary>
    private static (string Nom, string Prenoms) Decouper(string qui)
    {
        var mots = qui.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var n = Math.Max(1, mots.TakeWhile(m => m == m.ToUpper(CultureInfo.InvariantCulture)).Count());
        return (string.Join(' ', mots.Take(n)), string.Join(' ', mots.Skip(n)));
    }
}
