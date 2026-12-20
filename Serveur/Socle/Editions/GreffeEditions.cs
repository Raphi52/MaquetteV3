using Microsoft.Data.SqlClient;

namespace RigV3.Serveur.Socle.Editions;

/// <summary>
/// CE QU'UNE EDITION PORTE DU GREFFE, lu dans la base V3 du greffe (tables reprises de RIG v2 sous le schema v2) :
///   - les parametres d'edition de RigGreffe.ParamEdition (Outils\DLL\RigTools\TOOLS\RigGreffe.cs:1515-1556 : la ligne de PARAM_EDITIONS ;
///     « | » y separe les lignes), que RIG v2 donne aux etats Crystal (EditionCreances.cs:942-946 : GreffeNom = PRMED_ADRESSE_ENTETE1,
///     GreffeAdresseComplete = PRMED_ADRESSE_MIN, GreffeVille = PRMED_VILLE_MIN, GreffeTelephone = PRMED_TELEPHONE) ;
///   - l'expediteur des recommandes (INFO_GREFFE.LRAR_* et l'adresse postale du greffe : CODE_GREFFE et TYPE_VOIE, comme les fonctions
///     dbo.GetAdresseLigneGreffe, GetCodePostalGreffe et GetLocalitePostaleGreffe de RIG_DEV que la requete du bordereau appelle).
/// </summary>
public static class GreffeEditions
{
    /// <summary>Les parametres d'edition du greffe (PARAM_EDITIONS). Les champs a plusieurs lignes sont coupes a leurs « | ».</summary>
    public sealed record Parametres(string[] AdresseMin, string[] AdresseEntete1, string VilleMin, string Telephone);

    /// <summary>L'expediteur d'un bordereau de recommandes.</summary>
    public sealed record ExpediteurLrar(string RaisonSociale, string AdresseLigne, string CodePostal, string Localite, string SiteDepot,
        string NumeroCoclico, string NumeroCompteSuivi);

    public static async Task<Parametres> ParametresAsync(SqlConnection cn, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            SELECT TOP (1) ISNULL(PRMED_ADRESSE_MIN, ''), ISNULL(PRMED_ADRESSE_ENTETE1, ''), ISNULL(PRMED_VILLE_MIN, ''), ISNULL(PRMED_TELEPHONE, '')
            FROM v2.PARAM_EDITIONS
            """, cn);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return new Parametres([], [], "", "");
        static string[] Lignes(string s) => [.. s.Split('|').Select(l => l.Trim()).Where(l => l.Length > 0)];
        return new Parametres(Lignes(r.GetString(0)), Lignes(r.GetString(1)), r.GetString(2).Trim(), r.GetString(3).Trim());
    }

    /// <summary>Le code du greffe des editions : INFO_GREFFE.CODE_GREFFE, celui que les fonctions dbo.Get*Greffe('') de RIG v2 (requete du
    /// bordereau LRAR) et l'Expresso (GetCODE_GREFFE, pied de page des etats) prennent. Sur RIG_DEV il vaut 9995 (« Greffe du Tribunal de
    /// Commerce », ville « . », sans adresse) depuis un changement fait entre le 24/03/2026 (bordereau 4431521 : l'adresse de 3801) et le
    /// 07/10/2026 (releve 4436592 : la ville « . ») ; la copie de dev du 01/12/2026 l'a herite.</summary>
    public static async Task<string> CodeGreffeAsync(SqlConnection cn, CancellationToken ct, SqlTransaction? transaction = null)
    {
        await using var cmd = new SqlCommand("SELECT TOP (1) ISNULL(CODE_GREFFE, '') FROM v2.INFO_GREFFE", cn, transaction);
        return Convert.ToString(await cmd.ExecuteScalarAsync(ct))?.Trim() ?? "";
    }

    /// <summary>
    /// L'expediteur des recommandes : raison sociale, site de depot, numeros Coclico et de compte de suivi (INFO_GREFFE.LRAR_*), adresse postale
    /// du greffe <paramref name="codeGreffe"/> (CODE_GREFFE : n° de voie, complement, type de voie en clair, nom de voie, « BP » ; code postal ;
    /// localite), par defaut celui de <see cref="CodeGreffeAsync"/> comme RIG v2.
    /// </summary>
    public static async Task<ExpediteurLrar> ExpediteurLrarAsync(SqlConnection cn, string? codeGreffe, CancellationToken ct)
    {
        codeGreffe ??= await CodeGreffeAsync(cn, ct);
        string raison = "", site = "", coclico = "", suivi = "", ligne = "", cp = "", localite = "";
        await using (var cmd = new SqlCommand("""
            SELECT TOP (1) ISNULL(LRAR_RAISON_SOCIALE, ''), ISNULL(LRAR_SITE_DEPOT, ''), ISNULL(LRAR_NUM_COCLICO, ''), ISNULL(LRAR_NUM_CPTE_SUIVI, '')
            FROM v2.INFO_GREFFE
            """, cn))
        await using (var r = await cmd.ExecuteReaderAsync(ct))
            if (await r.ReadAsync(ct)) (raison, site, coclico, suivi) = (r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3));
        await using (var cmd = new SqlCommand("""
            SELECT ISNULL(g.R_CODEGREFFE_NUM_VOIE + ' ', '') + ISNULL(g.R_CODEGREFFE_COMPLEMENT_NO + ' ', '') + ISNULL(t.R_TYPEVOIE_LIBELLE_ECRAN + ' ', '')
                   + ISNULL(g.R_CODEGREFFE_NOM_VOIE + ' ', '') + ISNULL('BP ' + g.R_CODEGREFFE_BOITE_POSTALE, ''),
                   ISNULL(g.R_CODEGREFFE_CODE_POSTAL, ''), ISNULL(g.R_CODEGREFFE_LOCALITE_POSTALE, '')
            FROM v2.CODE_GREFFE AS g LEFT JOIN v2.TYPE_VOIE AS t ON t.R_TYPEVOIE_VALEUR = g.R_CODEGREFFE_TYPE_VOIE
            WHERE g.R_CODEGREFFE_VALEUR = @code
            """, cn))
        {
            cmd.Parameters.AddWithValue("@code", codeGreffe);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (await r.ReadAsync(ct)) (ligne, cp, localite) = (r.GetString(0), r.GetString(1), r.GetString(2));
        }
        return new ExpediteurLrar(raison.Trim(), ligne.Trim(), cp.Trim(), localite.Trim(), site.Trim(), coclico.Trim(), suivi.Trim());
    }

    /// <summary>Le haut et le pied de page des etats de l'Expresso (EmisTropPercus.GetLstParam, DllRapportCrystal\RigCrystalFactu\
    /// EmisTropPercus.cs:200-230) : GreffeNom = CODE_GREFFE.R_CODEGREFFE_NOM (sinon NOM_GREFFE), GreffeVille = R_CODEGREFFE_VILLE,
    /// GreffeAdresseComplete = les trois lignes de pied de CODE_GREFFE si le reglage EXPRESSO_TYPE_PIED_PAGE vaut « CODE_GREFFE », sinon
    /// GRPAR_GREFFE_ADR_COMPLETE (dans la V3 : soc.ParametreGreffe, SOC-003) ; le greffe : <see cref="CodeGreffeAsync"/>.</summary>
    public sealed record PiedExpresso(string Nom, string Ville, string[] Adresse);

    public static async Task<PiedExpresso> PiedExpressoAsync(SqlConnection cn, CancellationToken ct)
    {
        var code = await CodeGreffeAsync(cn, ct);
        string nom = "", ville = "", l1 = "", l2 = "", l3 = "";
        await using (var cmd = new SqlCommand("""
            SELECT ISNULL(NULLIF(R_CODEGREFFE_NOM, ''), ISNULL(R_CODEGREFFE_NOM_GREFFE, '')), ISNULL(R_CODEGREFFE_VILLE, ''),
                   ISNULL(R_CODEGREFFE_LIGNE1_PIED_PAGE_DENOMINATION, ''), ISNULL(R_CODEGREFFE_LIGNE2_PIED_PAGE_NOM_RCS_NUM_SIREN, ''),
                   ISNULL(R_CODEGREFFE_LIGNE3_PIED_PAGE_TELEPHONE_SITE_INFOGREFFE, '')
            FROM v2.CODE_GREFFE WHERE R_CODEGREFFE_VALEUR = @code
            """, cn))
        {
            cmd.Parameters.AddWithValue("@code", code);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (await r.ReadAsync(ct)) (nom, ville, l1, l2, l3) = (r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4));
        }
        string adresse;
        if (await ReglageAsync(cn, "EXPRESSO_TYPE_PIED_PAGE", ct) == "CODE_GREFFE") adresse = $"{l1}|{l2}|{l3}";
        else
        {
            await using var cmd = new SqlCommand("SELECT TOP (1) Valeur FROM soc.ParametreGreffe WHERE Colonne = 'GRPAR_GREFFE_ADR_COMPLETE'", cn);
            adresse = Convert.ToString(await cmd.ExecuteScalarAsync(ct)) ?? "";
        }
        return new PiedExpresso(nom.Trim(), ville.Trim(), [.. adresse.Split('|').Select(l => l.Trim())]);
    }

    /// <summary>Un reglage du greffe : soc.Reglage (la reprise de PARAMETRAGE), sinon v2.PARAMETRAGE ; null s'il n'existe pas.</summary>
    public static async Task<string?> ReglageAsync(SqlConnection cn, string code, CancellationToken ct)
    {
        await using (var cmd = new SqlCommand("SELECT TOP (1) Valeur FROM soc.Reglage WHERE Code = @c", cn))
        {
            cmd.Parameters.AddWithValue("@c", code);
            if (await cmd.ExecuteScalarAsync(ct) is { } v and not DBNull) return Convert.ToString(v)?.Trim();
        }
        await using (var cmd = new SqlCommand(
            "IF OBJECT_ID(N'v2.PARAMETRAGE') IS NOT NULL SELECT TOP (1) PARAM_VALEUR FROM v2.PARAMETRAGE WHERE PARAM_CODE = @c", cn))
        {
            cmd.Parameters.AddWithValue("@c", code);
            return await cmd.ExecuteScalarAsync(ct) is { } v and not DBNull ? Convert.ToString(v)?.Trim() : null;
        }
    }
}
