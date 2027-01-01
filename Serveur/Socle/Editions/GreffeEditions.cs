using Microsoft.Data.SqlClient;

namespace RigV3.Serveur.Socle.Editions;

/// <summary>
/// CE QU'UNE EDITION PORTE DU GREFFE, lu dans la base V3 du greffe : PARAM_EDITIONS sous le schema v2 (reprise telle quelle), l'identite du greffe
/// au modele cible REF-002 (ref.InformationGreffe, ref.Greffe, ref.TypeGreffe, ref.TypeVoie, que l'import a sens unique remplit depuis INFO_GREFFE,
/// CODE_GREFFE, TYPE_GREFFE et TYPE_VOIE : Serveur/Import/ReglesReferentiels.cs). UNE SEULE SOURCE pour l'identite du greffe : le moteur des
/// documents (DonneesEdition), les modeles HTML (MoteurModelesHtml) et la description du greffe (Reglages/DescriptionGreffe.cs) la lisent ICI.
///   - les parametres d'edition de RigGreffe.ParamEdition (Outils\DLL\RigTools\TOOLS\RigGreffe.cs:1515-1556 : la ligne de PARAM_EDITIONS ;
///     « | » y separe les lignes), que RIG v2 donne aux etats Crystal (EditionCreances.cs:942-946 : GreffeNom = PRMED_ADRESSE_ENTETE1,
///     GreffeAdresseComplete = PRMED_ADRESSE_MIN, GreffeVille = PRMED_VILLE_MIN, GreffeTelephone = PRMED_TELEPHONE) ;
///   - le tribunal du greffe : sa ligne ref.Greffe et son ref.TypeGreffe (<see cref="TribunalAsync"/>) ;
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
        await using var cmd = new SqlCommand("SELECT TOP (1) CodeGreffe FROM ref.InformationGreffe", cn, transaction);
        return Convert.ToString(await cmd.ExecuteScalarAsync(ct))?.Trim() ?? "";
    }

    /// <summary>Le greffe <paramref name="Code"/> et le type de son tribunal (colonnes V2 entre parentheses, ReglesReferentiels.cs).</summary>
    /// <param name="NomGreffe">ref.Greffe.NomGreffe (R_CODEGREFFE_NOM_GREFFE) : « GREFFE DU TRIBUNAL DE COMMERCE DE ... ».</param>
    /// <param name="Developpe">ref.Greffe.LibelleDeveloppe (R_CODEGREFFE_DEVELOPPE_EDIT) : le TypeGTC des maquettes.</param>
    /// <param name="Type">ref.TypeGreffe.Code (R_TYPEGREFFE_VALEUR) ; <paramref name="TypeLibelle"/> : son Libelle (R_TYPEGREFFE_LIBELLE_ECRAN).</param>
    /// <param name="NomGreffeMin">ref.TypeGreffe.NomGreffeMinuscule (R_TYPEGREFFE_NOM_GREFFE_MIN) : « greffe du tribunal de commerce » ; de meme
    /// NomGreffeMajuscule, NomTribunalMinuscule, NomTribunalMajuscule.</param>
    public sealed record Tribunal(string Code, string NomGreffe, string NomTribunal, string Ville, string CodePostal, string LocalitePostale,
        string Developpe, string Type, string TypeLibelle, string NomGreffeMin, string NomGreffeMaj, string NomTribunalMin, string NomTribunalMaj);

    /// <summary>
    /// LE TRIBUNAL DU GREFFE <paramref name="codeGreffe"/> : sa ligne ref.Greffe et son ref.TypeGreffe, comme RigGreffe.ParamEdition._ChargerTypeGreffe
    /// (RigGreffe.cs:1685-1714, Release/2026.6.2 : « SELECT TYPE_GREFFE.*, R_CODEGREFFE_DEVELOPPE_EDIT FROM CODE_GREFFE INNER JOIN TYPE_GREFFE ... WHERE
    /// R_CODEGREFFE_VALEUR = » le code du greffe) ; null sans code, sans ligne ou sans type (jointure interne, comme RIG v2). Une valeur vide rend « ».
    /// </summary>
    public static async Task<Tribunal?> TribunalAsync(SqlConnection cn, string? codeGreffe, CancellationToken ct, SqlTransaction? transaction = null)
    {
        if (string.IsNullOrWhiteSpace(codeGreffe)) return null;
        await using var cmd = new SqlCommand("""
            SELECT g.Code, ISNULL(g.NomGreffe, N''), ISNULL(g.NomTribunal, N''), ISNULL(g.Ville, N''), ISNULL(g.CodePostal, N''),
                   ISNULL(g.LocalitePostale, N''), ISNULL(g.LibelleDeveloppe, N''), t.Code, ISNULL(t.Libelle, N''), ISNULL(t.NomGreffeMinuscule, N''),
                   ISNULL(t.NomGreffeMajuscule, N''), ISNULL(t.NomTribunalMinuscule, N''), ISNULL(t.NomTribunalMajuscule, N'')
            FROM ref.Greffe AS g JOIN ref.TypeGreffe AS t ON t.Code = g.TypeGreffe
            WHERE g.Code = @code
            """, cn, transaction);
        cmd.Parameters.AddWithValue("@code", codeGreffe.Trim());
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return null;
        return new Tribunal(r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4), r.GetString(5), r.GetString(6),
                            r.GetString(7), r.GetString(8), r.GetString(9), r.GetString(10), r.GetString(11), r.GetString(12));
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
            SELECT TOP (1) ISNULL(LrarRaisonSociale, N''), ISNULL(LrarSiteDepot, N''), ISNULL(LrarNumeroCoclico, N''), ISNULL(LrarNumeroCompteSuivi, N'')
            FROM ref.InformationGreffe
            """, cn))
        await using (var r = await cmd.ExecuteReaderAsync(ct))
            if (await r.ReadAsync(ct)) (raison, site, coclico, suivi) = (r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3));
        await using (var cmd = new SqlCommand("""
            SELECT ISNULL(g.NumeroVoie + ' ', '') + ISNULL(g.ComplementNumero + ' ', '') + ISNULL(t.Libelle + ' ', '')
                   + ISNULL(g.NomVoie + ' ', '') + ISNULL('BP ' + g.BoitePostale, ''),
                   ISNULL(g.CodePostal, ''), ISNULL(g.LocalitePostale, '')
            FROM ref.Greffe AS g LEFT JOIN ref.TypeVoie AS t ON t.Code = g.TypeVoie
            WHERE g.Code = @code
            """, cn))
        {
            cmd.Parameters.AddWithValue("@code", codeGreffe);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (await r.ReadAsync(ct)) (ligne, cp, localite) = (r.GetString(0), r.GetString(1), r.GetString(2));
        }
        return new ExpediteurLrar(raison.Trim(), ligne.Trim(), cp.Trim(), localite.Trim(), site.Trim(), coclico.Trim(), suivi.Trim());
    }

    /// <summary>Le haut et le pied de page des etats de l'Expresso (EmisTropPercus.GetLstParam, DllRapportCrystal\RigCrystalFactu\
    /// EmisTropPercus.cs:200-230) : GreffeNom = CODE_GREFFE.Nom (sinon NOM_GREFFE), GreffeVille = Ville,
    /// GreffeAdresseComplete = les trois lignes de pied de CODE_GREFFE si le reglage EXPRESSO_TYPE_PIED_PAGE vaut « CODE_GREFFE », sinon
    /// GRPAR_GREFFE_ADR_COMPLETE (dans la V3 : soc.ParametreGreffe, SOC-003) ; le greffe : <see cref="CodeGreffeAsync"/>.</summary>
    public sealed record PiedExpresso(string Nom, string Ville, string[] Adresse)
    {
        /// <summary>Les lignes du pied de page : l'adresse complete porte deja le nom du greffe en tete (les deux reglages de Grenoble), imprimer Nom en plus le doublait et poussait la
        /// derniere ligne sur le numero de page (17 releves GPC et 11 demandes OTPG de RIG_DEV relus, 01/01/2027). Sans adresse, le nom seul.</summary>
        public IReadOnlyList<string> Lignes => Adresse.Any(l => l.Length > 0) ? [.. Adresse.Where(l => l.Length > 0)] : [Nom];
    }

    public static async Task<PiedExpresso> PiedExpressoAsync(SqlConnection cn, CancellationToken ct, SqlTransaction? tx = null)
    {
        var code = await CodeGreffeAsync(cn, ct, tx);
        string nom = "", ville = "", l1 = "", l2 = "", l3 = "";
        await using (var cmd = new SqlCommand("""
            SELECT ISNULL(NULLIF(Nom, ''), ISNULL(NomGreffe, '')), ISNULL(Ville, ''),
                   ISNULL(PiedPageLigne1, ''), ISNULL(PiedPageLigne2, ''),
                   ISNULL(PiedPageLigne3, '')
            FROM ref.Greffe WHERE Code = @code
            """, cn, tx))
        {
            cmd.Parameters.AddWithValue("@code", code);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (await r.ReadAsync(ct)) (nom, ville, l1, l2, l3) = (r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4));
        }
        string adresse;
        if (await ReglageAsync(cn, "EXPRESSO_TYPE_PIED_PAGE", tx, ct) == "CODE_GREFFE") adresse = $"{l1}|{l2}|{l3}";
        else
        {
            await using var cmd = new SqlCommand("SELECT TOP (1) Valeur FROM soc.ParametreGreffe WHERE Colonne = 'GRPAR_GREFFE_ADR_COMPLETE'", cn, tx);
            adresse = Convert.ToString(await cmd.ExecuteScalarAsync(ct)) ?? "";
        }
        return new PiedExpresso(nom.Trim(), ville.Trim(), [.. adresse.Split('|').Select(l => l.Trim())]);
    }

    /// <summary>Un reglage du greffe : soc.Reglage (la reprise de PARAMETRAGE) ; null s'il n'existe pas.</summary>
    public static Task<string?> ReglageAsync(SqlConnection cn, string code, CancellationToken ct) => ReglageAsync(cn, code, null, ct);

    /// <summary>Le meme, dans la transaction <paramref name="tx"/> d'un geste.</summary>
    public static async Task<string?> ReglageAsync(SqlConnection cn, string code, SqlTransaction? tx, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("SELECT TOP (1) Valeur FROM soc.Reglage WHERE Code = @c", cn, tx);
        cmd.Parameters.AddWithValue("@c", code);
        return await cmd.ExecuteScalarAsync(ct) is { } v and not DBNull ? Convert.ToString(v)?.Trim() : null;
    }
}
