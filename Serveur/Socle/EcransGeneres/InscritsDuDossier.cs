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
    internal const string Dirigeants = "dirigeants", Representants = "representants", Etablissements = "etablissements", Beneficiaires = "beneficiaires";

    /// <summary>Le dossier de la demande <paramref name="demande"/>, sinon celui du numero de gestion ; null s'il n'y en a pas.</summary>
    internal static async Task<(int Id, string Nom, string Type)?> DossierAsync(SqlConnection cn, string demande, string gestion, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            SELECT TOP (1) d.Id, d.NumeroGestion, ISNULL(RTRIM(e.Denomination), RTRIM(CONCAT(e.Patronyme, ' ', e.Prenoms))), ISNULL(RTRIM(d.TypeRcs), '') FROM rcs.Dossier AS d LEFT JOIN rcs.Identite AS e ON e.Id = d.IdIdentite
            WHERE d.Id = (SELECT TOP (1) DMND_ID_DSRCS FROM v2.DEMANDE WHERE DMND_NUM_DEMANDE = @n AND @n <> '' ORDER BY DMND_ID_DMND DESC)
               OR (@g <> '' AND d.Genre = 'Rcs' AND REPLACE(d.NumeroGestion, ' ', '') = @g)
            ORDER BY CASE WHEN REPLACE(d.NumeroGestion, ' ', '') = @g THEN 1 ELSE 0 END, d.Id
            """, cn);
        cmd.Parameters.AddWithValue("@n", demande);
        cmd.Parameters.AddWithValue("@g", gestion.Replace(" ", "", StringComparison.Ordinal));
        await using var r = await cmd.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? (r.GetInt32(0), $"{FormeLigne.NumeroGestion(r.GetString(1))} · {(r.IsDBNull(2) ? "" : r.GetString(2).Trim())}", r.GetString(3)) : null;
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

    /// <summary>Les representants permanents actifs des dirigeants personnes morales.</summary>
    internal static Task<InscritAuDossier[]> RepresentantsAsync(SqlConnection cn, int dossier, Func<string, string> caseDe, CancellationToken ct) => LireAsync(cn, """
        SELECT d.Fonction, ISNULL(RTRIM(d.Denomination), '') AS Societe, ISNULL(RTRIM(COALESCE(r.Patronyme, r.Denomination)), '') AS Nom, ISNULL(RTRIM(r.Prenoms), '') AS Prenoms
        FROM rcs.RepresentantNomme AS r JOIN rcs.DirigeantNomme AS d ON d.Id = r.IdDirigeant
        WHERE d.IdDossier = @d AND d.EstSupprime = 0 AND r.EstSupprime = 0 ORDER BY d.Ordre, d.Id, r.Ordre, r.Id
        """, dossier, r => new InscritAuDossier("Représentant permanent", $"{T(r, "Nom")} {T(r, "Prenoms")}".Trim(), $"de {T(r, "Societe")}",
            new Dictionary<string, string> { ["fonction"] = T(r, "Fonction"), ["societe"] = T(r, "Societe"), ["nom"] = T(r, "Nom"), ["prenoms"] = T(r, "Prenoms"), ["qui"] = $"{T(r, "Nom")} {T(r, "Prenoms")}".Trim(), ["case"] = caseDe(T(r, "Fonction")) }), ct);

    /// <summary>Le siege, le principal et les secondaires ouverts, designes comme l'ecrivain les attend : vide, « siège », le NIC d'un secondaire, sinon sa voie.</summary>
    internal static Task<InscritAuDossier[]> EtablissementsAsync(SqlConnection cn, int dossier, CancellationToken ct) => LireAsync(cn, """
        SELECT RTRIM(e.TypeAdresse) AS Type, ISNULL(RTRIM(e.Nic), '') AS Nic, ISNULL(RTRIM(e.Enseigne), '') AS Enseigne, ISNULL(RTRIM(e.NomCommercial), '') AS NomCommercial,
               ISNULL((SELECT TOP (1) CONVERT(nvarchar(90), v.ActiviteDeclaree) FROM rcs.Activite AS v WHERE v.IdEtablissement = e.Id ORDER BY v.Id DESC), '') AS Activite, a.*, COALESCE(NULLIF(RTRIM(tv.LibelleDeveloppe), ''), a.TypeVoie) AS TypeVoieClair
        FROM rcs.Etablissement AS e LEFT JOIN rcs.Adresse AS a ON a.Id = e.IdAdresse LEFT JOIN ref.TypeVoie AS tv ON tv.Code = a.TypeVoie
        WHERE e.IdDossier = @d AND e.TypeAdresse IN ('SPM', 'EPM', 'EC', 'EPAM') AND e.EstSupprime = 0
        ORDER BY CASE RTRIM(e.TypeAdresse) WHEN 'SPM' THEN 0 WHEN 'EPM' THEN 1 ELSE 2 END, e.Ordre, e.Id
        """, dossier, r =>
        {
            var (type, nic) = (T(r, "Type"), T(r, "Nic"));
            return new InscritAuDossier(type switch { "SPM" => "Siège", "EPM" => "Établissement principal", _ => "Établissement secondaire" }, Adresse(r),
                FormeLigne.Joindre(nic.Length > 0 ? $"NIC {nic}" : null, T(r, "Enseigne") is { Length: > 0 } enseigne ? $"enseigne {enseigne}" : null, T(r, "NomCommercial") is { Length: > 0 } nom ? $"nom commercial {nom}" : null,
                    T(r, "Activite") is { Length: > 0 } activite ? activite.ReplaceLineEndings(" ") : null),
                new Dictionary<string, string> { ["designation"] = type switch { "SPM" => "siège", "EPM" => "principal", _ => nic.Length > 0 ? nic : T(r, "NomVoie") }, ["genre"] = type switch { "SPM" => "siège", "EPM" => "principal", _ => "secondaire" } });
        }, ct);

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
        ["journaux"] = await CodesAsync(cn, "SELECT R_JOURNALANN_VALEUR, R_JOURNALANN_LIBELLE_ECRAN FROM v2.JOURNAL_ANNONCES WHERE R_JOURNALANN_UTILISABLE_SAISIE = 1 ORDER BY 2", ct),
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
