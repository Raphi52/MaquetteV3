using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.References;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// CE QUI EST INSCRIT A UN DOSSIER DU REGISTRE, A CHOISIR (lot 16 du plan-30d57fd7, 25/12/2026) : ses dirigeants actifs dans leur ordre, leurs representants permanents, ses
/// etablissements ouverts, ses beneficiaires effectifs ; et les listes de codes des champs. RIG v2 charge de meme les dirigeants du dossier et l'agent dit ce qui change pour chacun
/// (ULT_CMPMNTOBS.cls:1553, MODIF_DIRIGEANT_CFE). Commun a tout lecteur d'une Saisie du registre (IChoixEcran) ; lecture seule.
/// Les DONNEES d'un inscrit sont ce que l'ecrivain attend pour le designer (EcrivainModificationRcs) : la fonction est un code, le nom celui de la base.
/// </summary>
internal static class InscritsDuDossier
{
    internal const string Dirigeants = "dirigeants", Representants = "representants", Etablissements = "etablissements", Beneficiaires = "beneficiaires", Exterieures = "exterieures", Commercant = "commercant";

    /// <summary>Le dossier de la demande <paramref name="demande"/>, sinon celui du numero de gestion ; null s'il n'y en a pas.</summary>
    internal static async Task<(int Id, string Nom, string Type)?> DossierAsync(SqlConnection cn, string demande, string gestion, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            SELECT TOP (1) d.Id, d.NumeroGestion, ISNULL(RTRIM(e.Denomination), RTRIM(CONCAT(e.Patronyme, ' ', e.Prenoms))), ISNULL(RTRIM(d.TypeRcs), '') FROM rcs.Dossier AS d LEFT JOIN rcs.Identite AS e ON e.Id = d.IdIdentite
            WHERE d.Id = (SELECT TOP (1) IdDossier FROM rcs.DemandeLiee WHERE NumeroDemande = @n AND @n <> '' ORDER BY Id DESC)
               OR (@g <> '' AND d.Genre = 'Rcs' AND REPLACE(d.NumeroGestion, ' ', '') = @g)
            ORDER BY CASE WHEN REPLACE(d.NumeroGestion, ' ', '') = @g THEN 1 ELSE 0 END, d.Id
            """, cn);
        cmd.Parameters.AddWithValue("@n", demande);
        cmd.Parameters.AddWithValue("@g", gestion.Replace(" ", "", StringComparison.Ordinal));
        await using var r = await cmd.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? (r.GetInt32(0), $"{FormeLigne.NumeroGestion(r.GetString(1))} · {(r.IsDBNull(2) ? "" : r.GetString(2).Trim())}", r.GetString(3)) : null;
    }

    /// <summary>Rien a choisir, et pourquoi : la demande saisie n'existe pas, ou n'est liee a aucun dossier ; le dossier saisi non plus. Rien de saisi : sans motif.</summary>
    internal static async Task<ChoixEcran> SansDossierAsync(SqlConnection cn, string demande, string dossier, IReadOnlyDictionary<string, CodeAChoisir[]> listes, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("SELECT COUNT(*) FROM rcs.Demande WHERE NumeroDemande = @n", cn);
        cmd.Parameters.AddWithValue("@n", demande);
        var motif = demande.Length > 0 ? (int)(await cmd.ExecuteScalarAsync(ct))! == 0 ? $"La demande {demande} n'existe pas dans ce greffe : vérifiez son numéro." : $"La demande {demande} n'est liée à aucun dossier : ce qui est inscrit ne peut pas s'afficher."
            : dossier.Length > 0 ? $"Le dossier {dossier} n'existe pas dans ce greffe : vérifiez son numéro." : null;
        return new ChoixEcran(null, new Dictionary<string, InscritAuDossier[]>(), listes) { Motif = motif };
    }

    /// <summary>Les dirigeants actifs, au libelle de leur fonction. <paramref name="caseDe"/> : la case de l'ecran que coche une modification de cette fonction (dirigeant, associe, commissaire).</summary>
    internal static Task<InscritAuDossier[]> DirigeantsAsync(SqlConnection cn, int dossier, Func<string, string> caseDe, CancellationToken ct) => LireAsync(cn, """
        SELECT d.Fonction, COALESCE(NULLIF(RTRIM(f.LibelleDeveloppe), ''), NULLIF(RTRIM(f.Libelle), ''), d.Fonction) AS Qualite, d.EstPhysique, ISNULL(RTRIM(CASE WHEN d.EstPhysique = 1 THEN d.Patronyme ELSE d.Denomination END), '') AS Nom,
               ISNULL(RTRIM(d.Prenoms), '') AS Prenoms, ISNULL(RTRIM(d.NomUsage), '') AS Usage, d.DateNaissance, ISNULL(RTRIM(j.LibelleEdition), '') AS Forme, a.*, COALESCE(NULLIF(RTRIM(tv.LibelleDeveloppe), ''), a.TypeVoie) AS TypeVoieClair
        FROM rcs.DirigeantNomme AS d LEFT JOIN rcs.FonctionDirigeant AS f ON f.Code = d.Fonction LEFT JOIN ref.FormeJuridique AS j ON j.Code = d.FormeJuridique
        LEFT JOIN rcs.Adresse AS a ON a.Id = d.IdAdresse LEFT JOIN ref.TypeVoie AS tv ON tv.Code = a.TypeVoie
        WHERE d.IdDossier = @d AND d.EstSupprime = 0 ORDER BY d.Ordre, d.Id
        """, dossier, r =>
        {
            var (physique, nom, prenoms, usage, fonction) = (r.GetBoolean(r.GetOrdinal("EstPhysique")), T(r, "Nom"), T(r, "Prenoms"), T(r, "Usage"), T(r, "Fonction"));
            return new InscritAuDossier(Majuscule(T(r, "Qualite")), $"{nom} {prenoms}".Trim(),
                FormeLigne.Joindre(physique ? usage.Length > 0 && !string.Equals(usage, nom, StringComparison.OrdinalIgnoreCase) ? $"nom d'usage {usage}" : null : T(r, "Forme"),
                    FormeLigne.DateDe(r, "DateNaissance") is { } ne ? $"né(e) le {FormeLigne.Date(ne)}" : null, Adresse(r)),
                new Dictionary<string, string> { ["fonction"] = fonction, ["nom"] = nom, ["prenoms"] = prenoms, ["case"] = caseDe(fonction), ["personne"] = physique ? "physique" : "morale" });
        }, ct);

    /// <summary>La personne inscrite elle-meme : son nom, son nom d'usage, son domicile, son conjoint collaborateur ; ce qu'une modification de commercant remplace.</summary>
    internal static Task<InscritAuDossier[]> CommercantAsync(SqlConnection cn, int dossier, CancellationToken ct) => LireAsync(cn, """
        SELECT ISNULL(RTRIM(i.Patronyme), '') AS Nom, ISNULL(RTRIM(i.Prenoms), '') AS Prenoms, ISNULL(RTRIM(i.NomUsage), '') AS Usage, i.DateNaissance, ISNULL(p.EstConjointCollaborateur, 0) AS Conjoint, d.TypeRcs,
               a.*, COALESCE(NULLIF(RTRIM(tv.LibelleDeveloppe), ''), a.TypeVoie) AS TypeVoieClair
        FROM rcs.InscritPhysique AS i JOIN rcs.Dossier AS d ON d.Id = i.IdDossier LEFT JOIN rcs.DossierPhysique AS p ON p.IdDossier = i.IdDossier LEFT JOIN rcs.Adresse AS a ON a.Id = p.IdAdresseDomicile LEFT JOIN ref.TypeVoie AS tv ON tv.Code = a.TypeVoie
        WHERE i.IdDossier = @d ORDER BY i.IdInscrit
        """, dossier, r => new InscritAuDossier(T(r, "TypeRcs") == "AC" ? "Agent commercial" : "Commerçant", $"{T(r, "Nom")} {T(r, "Prenoms")}".Trim(),
            FormeLigne.Joindre(T(r, "Usage") is { Length: > 0 } usage ? $"nom d'usage {usage}" : null, FormeLigne.DateDe(r, "DateNaissance") is { } ne ? $"né(e) le {FormeLigne.Date(ne)}" : null,
                Adresse(r) is { Length: > 0 } domicile ? $"domicile {domicile}" : null, r.GetBoolean(r.GetOrdinal("Conjoint")) ? "conjoint collaborateur" : null),
            new Dictionary<string, string>()), ct);

    /// <summary>Les representants permanents actifs des dirigeants personnes morales.</summary>
    internal static Task<InscritAuDossier[]> RepresentantsAsync(SqlConnection cn, int dossier, Func<string, string> caseDe, CancellationToken ct) => LireAsync(cn, """
        SELECT d.Fonction, ISNULL(RTRIM(d.Denomination), '') AS Societe, ISNULL(RTRIM(COALESCE(r.Patronyme, r.Denomination)), '') AS Nom, ISNULL(RTRIM(r.Prenoms), '') AS Prenoms
        FROM rcs.RepresentantNomme AS r JOIN rcs.DirigeantNomme AS d ON d.Id = r.IdDirigeant
        WHERE d.IdDossier = @d AND d.EstSupprime = 0 AND r.EstSupprime = 0 ORDER BY d.Ordre, d.Id, r.Ordre, r.Id
        """, dossier, r => new InscritAuDossier("Représentant permanent", $"{T(r, "Nom")} {T(r, "Prenoms")}".Trim(), $"de {T(r, "Societe")}",
            new Dictionary<string, string> { ["fonction"] = T(r, "Fonction"), ["societe"] = T(r, "Societe"), ["nom"] = T(r, "Nom"), ["prenoms"] = T(r, "Prenoms"), ["qui"] = $"{T(r, "Nom")} {T(r, "Prenoms")}".Trim(), ["case"] = caseDe(T(r, "Fonction")) }), ct);

    /// <summary>Le siege, le principal et les secondaires ouverts, designes comme l'ecrivain les attend : vide, « siège », le NIC d'un secondaire, sinon sa voie.</summary>
    internal static Task<InscritAuDossier[]> EtablissementsAsync(SqlConnection cn, int dossier, CancellationToken ct) => LireAsync(cn, """
        SELECT RTRIM(e.TypeAdresse) AS Type, ISNULL(RTRIM(e.Nic), '') AS Nic, CONVERT(varchar(10), e.Ordre) AS Rang,
               CASE WHEN EXISTS (SELECT 1 FROM rcs.Etablissement AS x LEFT JOIN rcs.Adresse AS y ON y.Id = x.IdAdresse WHERE x.IdDossier = e.IdDossier AND x.Id <> e.Id AND x.EstSupprime = 0 AND x.TypeAdresse IN ('EC', 'EPAM')
                    AND (x.Nic = e.Nic OR ISNULL(e.Nic, '') = '' AND y.NomVoie = a.NomVoie)) THEN '1' ELSE '' END AS EnDouble, ISNULL(RTRIM(e.Enseigne), '') AS Enseigne, ISNULL(RTRIM(e.NomCommercial), '') AS NomCommercial,
               ISNULL((SELECT TOP (1) CONVERT(nvarchar(90), v.ActiviteDeclaree) FROM rcs.Activite AS v WHERE v.IdEtablissement = e.Id ORDER BY v.Id DESC), '') AS Activite, a.*, COALESCE(NULLIF(RTRIM(tv.LibelleDeveloppe), ''), a.TypeVoie) AS TypeVoieClair
        FROM rcs.Etablissement AS e LEFT JOIN rcs.Adresse AS a ON a.Id = e.IdAdresse LEFT JOIN ref.TypeVoie AS tv ON tv.Code = a.TypeVoie
        WHERE e.IdDossier = @d AND e.TypeAdresse IN ('SPM', 'EPM', 'EC', 'EPAM', 'EPP', 'APA', 'ESM', 'HRM', 'NQ') AND e.EstSupprime = 0
        ORDER BY CASE WHEN RTRIM(e.TypeAdresse) IN ('SPM', 'HRM') THEN 0 WHEN RTRIM(e.TypeAdresse) IN ('EPM', 'EPP', 'APA', 'ESM') THEN 1 WHEN RTRIM(e.TypeAdresse) = 'NQ' THEN 3 ELSE 2 END, e.Ordre, e.Id
        """, dossier, r =>
        {
            var (nic, type) = (T(r, "Nic"), T(r, "Type") is var t && EcrivainModificationRcs.EstSiege(t) ? "siège" : EcrivainModificationRcs.EstPrincipal(t) ? "principal" : "secondaire");
            // Le fonds qu'un avis préalable a annoncé, que la société n'exploite pas encore.
            if (T(r, "Type") == "NQ") type = "fonds annoncé";
            var sien = nic.Length > 0 && type != "fonds annoncé" ? nic : T(r, "NomVoie");
            // Un NIC ou une voie que portent plusieurs secondaires se précise du rang au dossier.
            if (T(r, "EnDouble").Length > 0) sien = $"{sien} (rang {T(r, "Rang")})";
            return new InscritAuDossier(type switch { "siège" => "Siège", "principal" => "Établissement principal", "fonds annoncé" => "Fonds annoncé", _ => "Établissement secondaire" }, Adresse(r),
                FormeLigne.Joindre(nic.Length > 0 ? $"NIC {nic}" : null, T(r, "Enseigne") is { Length: > 0 } enseigne ? $"enseigne {enseigne}" : null, T(r, "NomCommercial") is { Length: > 0 } nom ? $"nom commercial {nom}" : null,
                    T(r, "Activite") is { Length: > 0 } activite ? activite.ReplaceLineEndings(" ") : null),
                new Dictionary<string, string> { ["designation"] = type is "siège" or "principal" ? type : sien, ["genre"] = T(r, "Type") switch { "HRM" => "siège hors ressort", "ESM" => "principal d'une secondaire", _ => type } });
        }, ct);

    /// <summary>Les greffes où la société est immatriculée à titre secondaire : ce que ferme la notification d'un autre greffe (FETSN).</summary>
    internal static Task<InscritAuDossier[]> ExterieuresAsync(SqlConnection cn, int dossier, CancellationToken ct) => LireAsync(cn, """
        SELECT RTRIM(x.CodeGreffe) AS Greffe, COALESCE(NULLIF(RTRIM(g.LibelleEdition), ''), RTRIM(x.CodeGreffe)) AS Nom, ISNULL(RTRIM(x.NumeroGestion), '') AS Gestion
        FROM rcs.ImmatriculationExterieure AS x LEFT JOIN ref.Greffe AS g ON g.Code = x.CodeGreffe
        WHERE x.IdDossier = @d AND x.EstSupprimee = 0 AND x.EstAncienSiege = 0 AND x.CodeGreffe <> '' ORDER BY x.Ordre, x.Id
        """, dossier, r => new InscritAuDossier("Établissement hors ressort", $"Greffe de {T(r, "Nom")}", T(r, "Gestion") is { Length: > 0 } gestion ? $"n° {FormeLigne.NumeroGestion(gestion)}" : "",
            new Dictionary<string, string> { ["greffe"] = T(r, "Greffe") }), ct);

    internal static Task<InscritAuDossier[]> BeneficiairesAsync(SqlConnection cn, int dossier, CancellationToken ct) => LireAsync(cn, """
        SELECT ISNULL(RTRIM(b.Patronyme), '') AS Nom, ISNULL(RTRIM(b.Prenoms), '') AS Prenoms, b.PartCapital AS Capital, b.PartVotes AS Votes, b.DateNaissance
        FROM rcs.BeneficiaireNomme AS b WHERE b.IdDossier = @d AND b.EstSupprime = 0 ORDER BY b.Id
        """, dossier, r =>
        {
            var (capital, votes) = (Pourcentage(r, "Capital"), Pourcentage(r, "Votes"));
            return new InscritAuDossier("Bénéficiaire effectif", $"{T(r, "Nom")} {T(r, "Prenoms")}".Trim(),
                FormeLigne.Joindre(FormeLigne.DateDe(r, "DateNaissance") is { } ne ? $"né(e) le {FormeLigne.Date(ne)}" : null, capital.Length > 0 ? $"{capital} % du capital" : null, votes.Length > 0 ? $"{votes} % des droits de vote" : null),
                new Dictionary<string, string> { ["nom"] = T(r, "Nom"), ["prenoms"] = T(r, "Prenoms"), ["capital"] = capital, ["votes"] = votes });
        }, ct);

    /// <summary>Une liste de codes : <paramref name="sql"/> rend le code puis le libelle.</summary>
    internal static async Task<CodeAChoisir[]> CodesAsync(SqlConnection cn, string sql, CancellationToken ct)
    {
        await using var cmd = new SqlCommand(sql, cn);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        var liste = new List<CodeAChoisir>();
        while (await r.ReadAsync(ct)) liste.Add(new CodeAChoisir(r.GetString(0).Trim(), r.IsDBNull(1) ? "" : Majuscule(r.GetString(1).Trim())));
        return [.. liste.Where(c => c.Code.Length > 0)];
    }

    /// <summary>Une liste d'etat civil ou postale, du catalogue commun (ReferencesCommunes, TRA-022) : ses seules valeurs utilisables en saisie.</summary>
    internal static async Task<CodeAChoisir[]> ReferenceAsync(SqlConnection cn, string liste, CancellationToken ct)
        => [.. (await ReferencesCommunes.ListeAsync(cn, null, liste, null, avecNonSaisissables: false, ct)).Valeurs.Select(v => new CodeAChoisir(v.Code, v.Edition?.Developpe is { Length: > 0 } d ? d : v.Libelle))];

    /// <summary>Les listes communes aux formalites du registre : fonctions, formes juridiques, etat civil, pieces, greffes, activites.</summary>
    internal static async Task<Dictionary<string, CodeAChoisir[]>> ListesAsync(SqlConnection cn, CancellationToken ct) => new()
    {
        ["fonctions"] = await CodesAsync(cn, "SELECT Code, COALESCE(NULLIF(RTRIM(LibelleDeveloppe), ''), Libelle) FROM rcs.FonctionDirigeant WHERE EstActif = 1 ORDER BY 2", ct),
        ["formes"] = await CodesAsync(cn, "SELECT Code, COALESCE(NULLIF(RTRIM(LibelleDeveloppe), ''), Libelle) FROM ref.FormeJuridique WHERE EstActif = 1 ORDER BY 2", ct),
        ["actes"] = await CodesAsync(cn, "SELECT Code, COALESCE(NULLIF(RTRIM(LibelleDeveloppe), ''), Libelle) FROM rcs.TypeActe WHERE EstActif = 1 ORDER BY 2", ct),
        ["origines"] = await CodesAsync(cn, "SELECT Code, COALESCE(NULLIF(RTRIM(LibelleDeveloppe), ''), Libelle) FROM rcs.TypeOrigineFonds WHERE EstActif = 1 ORDER BY 2", ct),
        ["natures"] = await CodesAsync(cn, "SELECT Code, COALESCE(NULLIF(RTRIM(LibelleDeveloppe), ''), Libelle) FROM rcs.NatureActivite WHERE EstActif = 1 ORDER BY 1", ct),
        ["greffes"] = await CodesAsync(cn, "SELECT Code, COALESCE(NULLIF(RTRIM(Libelle), ''), Code) FROM ref.Greffe WHERE EstActif = 1 ORDER BY 2", ct),
        ["journaux"] = await CodesAsync(cn, "SELECT Code, Libelle FROM edi.JournalAnnonces WHERE EstActif = 1 ORDER BY 2", ct),
        ["pays"] = await ReferenceAsync(cn, ListesReference.Pays, ct), ["nationalites"] = await ReferenceAsync(cn, ListesReference.Nationalites, ct), ["civilites"] = await ReferenceAsync(cn, ListesReference.Civilites, ct),
        ["voies"] = await ReferenceAsync(cn, ListesReference.TypesVoie, ct), ["departements"] = await ReferenceAsync(cn, ListesReference.Departements, ct),
        ["pieces"] = [new("CNI", "Carte nationale d'identité"), new("PSP", "Passeport"), new("TSE", "Titre de séjour"), new("TIE", "Titre étranger"), new("ATN", "Acte de naissance")],
    };

    /// <summary>Les évènements de cette liste, à leur libellé.</summary>
    internal static Task<CodeAChoisir[]> EvenementsAsync(SqlConnection cn, IEnumerable<string> codes, CancellationToken ct)
        => CodesAsync(cn, $"SELECT Code, Libelle FROM rcs.TypeEvenementRegistre WHERE Code IN ({string.Join(", ", codes.Select(c => $"'{c}'"))}) ORDER BY 2", ct);

    private static async Task<InscritAuDossier[]> LireAsync(SqlConnection cn, string sql, int dossier, Func<SqlDataReader, InscritAuDossier> ligne, CancellationToken ct)
    {
        await using var cmd = new SqlCommand(sql, cn);
        cmd.Parameters.AddWithValue("@d", dossier);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        var liste = new List<InscritAuDossier>();
        while (await r.ReadAsync(ct)) liste.Add(ligne(r));
        return [.. liste];
    }

    private static string T(SqlDataReader r, string colonne) => r[colonne] is string s ? s.Trim() : "";
    private static string Majuscule(string texte) => texte.Length == 0 ? texte : char.ToUpper(texte[0], CultureInfo.GetCultureInfo("fr-FR")) + texte[1..];
    private static string Pourcentage(SqlDataReader r, string colonne) => r[colonne] is DBNull ? "" : Convert.ToDecimal(r[colonne], CultureInfo.InvariantCulture).ToString("0.##", CultureInfo.InvariantCulture);
    private static string Adresse(SqlDataReader r) => string.Join(' ', new[] { "NumeroVoie", "ComplementNumero", "TypeVoieClair", "NomVoie", "CodePostal", "Localite" }.Select(c => T(r, c)).Where(x => x.Length > 0));
}
