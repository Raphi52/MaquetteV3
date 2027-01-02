using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.Editions;

namespace RigV3.Serveur.Socle.Reglages;

/// <summary>
/// DECRIRE LE GREFFE (TRA-025, lot 5 du plan-78e3a1ea) : son tribunal, ses reglages d'edition et ses demandes en ligne, lus dans la base
/// V3 du greffe. Le tribunal au modele cible REF-002 (ref.InformationGreffe, ref.Greffe, ref.TypeGreffe : l'import a sens unique les remplit
/// depuis INFO_GREFFE, CODE_GREFFE et TYPE_GREFFE, Serveur/Import/ReglesReferentiels.cs ; lot 34), ou PARAM_EDITIONS est aussi ;
/// les demandes en ligne dans edi.EquivalenceCode et pcol.NatureAffaire. Tout est une LECTURE : RIG v2 n'a aucun ecran
/// qui ecrive PARAM_EDITIONS ni INFO_GREFFE (grep « UPDATE PARAM_EDITIONS » du depot V2 : rien) ; ces lignes se posent a l'installation du greffe.
///
/// SOURCE (ancien RIG) :
///   - LE TRIBUNAL : la ligne INFO_GREFFE (RigGreffe.ParametresInfoGreffe, RigGreffe.cs:1733), ici ref.InformationGreffe, et la ligne du greffe
///     dans CODE_GREFFE avec son TYPE_GREFFE (RigGreffe.ParamEdition._ChargerTypeGreffe, :1690-1714 : « SELECT TYPE_GREFFE.*,
///     R_CODEGREFFE_DEVELOPPE_EDIT FROM CODE_GREFFE INNER JOIN TYPE_GREFFE ... WHERE R_CODEGREFFE_VALEUR = <code du greffe> »), ici ref.Greffe et
///     ref.TypeGreffe lus par GreffeEditions.TribunalAsync : la MEME lecture que le moteur des documents, une seule source pour l'identite du
///     greffe. Les comptes et mots de passe d'INFO_GREFFE (USER_SQL, PWD_SQL, PWD_GREFFE) ne sortent jamais : l'import ne les recopie pas, et
///     <see cref="Secrete"/> les retire encore de toute lecture, comme dans un courriel (ValeursGreffe.cs, ColonneSecrete).
///   - LES REGLAGES D'EDITION : PARAM_EDITIONS, LA PREMIERE ligne (« SELECT * FROM PARAM_EDITIONS », if (rs.Read()), :1640-1642) -- celle
///     que lit le moteur des documents du lot 1, LUE PAR LUI (DonneesEdition.ParametresEditionAsync, TOP (1)), et ce que RIG v2 en compose pour
///     une maquette (:1702-1711) : type du greffe et du tribunal, « type + de nom » (TypeEtNomGreffeMin...), TypeGTC. Sans ligne, RIG v2 ne
///     charge pas non plus le type (_codeGreffe vide, :1691) : la V3 le dit dans <see cref="ReglagesEdition.Anomalie"/>.
///   - LES DEMANDES EN LIGNE : les rubriques internet du greffe, WEB_PARAMETRAGE de type TYPE_WEB (SousOPE_INTERNET.cs:23-26, la liste que
///     les Tables de reference proposent pour une nature d'affaire), par code, et les natures d'affaire qui y sont rangees
///     (NATURE_AFFAIRE.R_NATUREAFFA_TYPE_WEB).
/// </summary>
public static class DescriptionDuGreffe
{
    /// <summary>Les colonnes d'INFO_GREFFE qui ne sortent jamais : un compte SQL et des mots de passe.</summary>
    public static bool Secrete(string colonne)
        => colonne.StartsWith("PWD_", StringComparison.OrdinalIgnoreCase) || colonne.Equals("USER_SQL", StringComparison.OrdinalIgnoreCase);

    /// <summary>Les colonnes de PARAM_EDITIONS (PARAM_EDITIONS.sql) dans l'ordre de RigGreffe.ParamEdition, et leur libelle.</summary>
    public static readonly (string Colonne, string Libelle)[] ColonnesEdition =
    [
        ("Nom", "Nom"), ("NomMajuscule", "Nom en capitales"), ("DeNom", "« de » nom"), ("DeNomMajuscule", "« de » nom en capitales"),
        ("VilleEdition", "Ville"), ("VilleMajuscule", "Ville en capitales"), ("DeVille", "« de » ville"),
        ("DeVilleMajuscule", "« de » ville en capitales"), ("NomAbrege", "Abrégé"), ("NomAbregeMajuscule", "Abrégé en capitales"),
        ("AdresseComplete", "Adresse"), ("AdresseMajuscule", "Adresse en capitales"), ("AdresseEnTete", "En-tête, ligne 1"),
        ("AdresseEnTeteSuite", "En-tête, ligne 2"), ("Telephone", "Téléphone"), ("Telecopie", "Télécopie"),
        ("AdresseTribunal", "Adresse du tribunal"),
    ];

    private static async Task<bool> TableAsync(SqlConnection cn, string table, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("SELECT CASE WHEN OBJECT_ID(@t) IS NULL THEN 0 ELSE 1 END", cn);
        cmd.Parameters.Add(new SqlParameter("@t", System.Data.SqlDbType.NVarChar, 256) { Value = table });
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct), CultureInfo.InvariantCulture) == 1;
    }

    private static string Texte(object? v) => v switch
    {
        null or DBNull => "",
        DateTime d => d.ToString(d.TimeOfDay == TimeSpan.Zero ? "dd/MM/yyyy" : "dd/MM/yyyy HH:mm", CultureInfo.GetCultureInfo("fr-FR")),
        bool b => b ? "oui" : "non",
        _ => Convert.ToString(v, CultureInfo.InvariantCulture) ?? "",
    };

    /// <summary>Les lignes d'une requete, colonne -> texte, sans les colonnes secretes.</summary>
    private static async Task<List<Dictionary<string, string>>> LignesAsync(SqlConnection cn, string sql, CancellationToken ct,
                                                                           params SqlParameter[] p)
    {
        await using var cmd = new SqlCommand(sql, cn);
        cmd.Parameters.AddRange(p);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        var lignes = new List<Dictionary<string, string>>();
        while (await r.ReadAsync(ct))
        {
            var l = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < r.FieldCount; i++)
                if (!Secrete(r.GetName(i))) l[r.GetName(i)] = Texte(r.GetValue(i));
            lignes.Add(l);
        }
        return lignes;
    }

    /// <summary>Le greffe <paramref name="code"/> decrit, lu dans sa base V3 ouverte sur <paramref name="cn"/> ; <paramref name="nomCatalogue"/>,
    /// son nom au catalogue commun, quand CODE_GREFFE ne le donne pas.</summary>
    public static async Task<DescriptionGreffe> LireAsync(SqlConnection cn, string code, string nomCatalogue, CancellationToken ct)
    {
        var manques = new List<string>();

        // ---- Le tribunal : ref.InformationGreffe (INFO_GREFFE), puis la ligne ref.Greffe du greffe et son ref.TypeGreffe (CODE_GREFFE, TYPE_GREFFE).
        var valeurs = new List<ValeurGreffe>();
        var info = await LignesAsync(cn, "SELECT * FROM ref.InformationGreffe ORDER BY Id", ct);
        if (info.Count == 0) manques.Add("ref.InformationGreffe (INFO_GREFFE) est vide dans la base du greffe : l'import des référentiels ne l'a pas remplie.");
        else
        {
            if (info.Count > 1) manques.Add($"ref.InformationGreffe (INFO_GREFFE) a {info.Count} lignes : la première est décrite.");
            valeurs.AddRange(info[0].Where(kv => kv.Key is not ("Id" or "IdV2") && ColonnesEdition.All(c => c.Colonne != kv.Key)).Select(kv => new ValeurGreffe("ref.InformationGreffe", kv.Key, kv.Key, kv.Value)));
        }

        var t = await GreffeEditions.TribunalAsync(cn, code.Length > 4 ? code[..4] : code, ct);
        if (t is null) manques.Add($"Le greffe {code} n'a pas de ligne dans ref.Greffe (CODE_GREFFE), ou pas de ref.TypeGreffe : son tribunal n'a pas de type.");
        else
            valeurs.AddRange(
            [
                new("ref.Greffe", "Code", "Code", t.Code), new("ref.Greffe", "NomGreffe", "NomGreffe", t.NomGreffe),
                new("ref.Greffe", "NomTribunal", "NomTribunal", t.NomTribunal), new("ref.Greffe", "Ville", "Ville", t.Ville),
                new("ref.Greffe", "LibelleDeveloppe", "LibelleDeveloppe", t.Developpe), new("ref.Greffe", "CodePostal", "CodePostal", t.CodePostal),
                new("ref.Greffe", "LocalitePostale", "LocalitePostale", t.LocalitePostale), new("ref.TypeGreffe", "Code", "Code", t.Type),
                new("ref.TypeGreffe", "Libelle", "Libelle", t.TypeLibelle), new("ref.TypeGreffe", "NomGreffeMinuscule", "NomGreffeMinuscule", t.NomGreffeMin),
                new("ref.TypeGreffe", "NomGreffeMajuscule", "NomGreffeMajuscule", t.NomGreffeMaj),
                new("ref.TypeGreffe", "NomTribunalMinuscule", "NomTribunalMinuscule", t.NomTribunalMin),
                new("ref.TypeGreffe", "NomTribunalMajuscule", "NomTribunalMajuscule", t.NomTribunalMaj),
            ]);
        var nom = t is { NomGreffe.Length: > 0 } ? t.NomGreffe : nomCatalogue;
        var tribunal = new TribunalGreffe(code, nom, t?.TypeLibelle ?? "", t?.NomGreffeMin ?? "", t?.NomTribunalMin ?? "", t?.Ville ?? "", [.. valeurs]);

        // ---- Les reglages d'edition : la premiere ligne de PARAM_EDITIONS, puis ce que RIG v2 en compose.
        ReglagesEdition editions;
        {
            var nombre = info.Count;
            // La ligne que lit le moteur des documents (lot 1), par SA lecture : la description ne peut pas montrer une autre ligne que
            // celle qui sort sur les documents.
            var l = await DonneesEdition.ParametresEditionAsync(cn, null, ct);
            string P(string colonne) => l.TryGetValue(colonne, out var v) ? v ?? "" : "";
            if (nombre == 0 || ColonnesEdition.All(c => P(c.Colonne).Length == 0))
                editions = new ReglagesEdition(0, [], "ref.InformationGreffe ne dit pas le nom du greffe : les documents sortent sans le nom, la ville ni l'adresse du greffe (RIG v2 de même).");
            else
            {
                var liste = ColonnesEdition.Select(c => new ValeurGreffe("ref.InformationGreffe", c.Colonne, c.Libelle, P(c.Colonne))).ToList();
                // RigGreffe.ParamEdition._ChargerTypeGreffe (:1702-1711) : « type + " " + de nom », meme sans type (un espace devant).
                string Joint(string type, string deNom) => t is null ? "" : type + " " + deNom;
                liste.AddRange(
                [
                    new("ref.TypeGreffe", "TypeGreffeMin", "Type du greffe", t?.NomGreffeMin ?? ""),
                    new("ref.TypeGreffe", "TypeTribunalMin", "Type du tribunal", t?.NomTribunalMin ?? ""),
                    new("ref.InformationGreffe", "TypeEtNomGreffeMin", "Greffe, en toutes lettres", Joint(t?.NomGreffeMin ?? "", P("DeNom"))),
                    new("ref.InformationGreffe", "TypeEtNomGreffeMaj", "Greffe, en capitales", Joint(t?.NomGreffeMaj ?? "", P("DeNomMajuscule"))),
                    new("ref.InformationGreffe", "TypeEtNomTribunalMin", "Tribunal, en toutes lettres", Joint(t?.NomTribunalMin ?? "", P("DeNom"))),
                    new("ref.InformationGreffe", "TypeEtNomTribunalMaj", "Tribunal, en capitales", Joint(t?.NomTribunalMaj ?? "", P("DeNomMajuscule"))),
                    new("ref.Greffe", "TypeGTC", "Développé des éditions", t?.Developpe ?? ""),
                ]);
                editions = new ReglagesEdition(nombre, [.. liste],
                    nombre > 1 ? $"ref.InformationGreffe a {nombre} lignes : la première sert aux documents (RIG v2 de même), les autres ne servent à rien." : null);
            }
        }

        // ---- Les demandes en ligne : les rubriques TYPE_WEB et les natures d'affaire qui s'y rangent.
        var rubriques = new List<RubriqueEnLigne>();
        {
            var natures = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            if (await TableAsync(cn, "pcol.NatureAffaire", ct))
                foreach (var n in await LignesAsync(cn, """
                    SELECT RubriqueWeb AS Rubrique, Code AS Nature FROM pcol.NatureAffaire
                    WHERE RubriqueWeb IS NOT NULL ORDER BY Code
                    """, ct))
                    (natures.TryGetValue(n["Rubrique"], out var l) ? l : natures[n["Rubrique"]] = []).Add(n["Nature"]);
            foreach (var r in await LignesAsync(cn,
                         "SELECT CodeGreffe AS Code, CodePartenaire AS Libelle FROM edi.EquivalenceCode WHERE Partenaire = N'AssignationWeb' AND Liste = N'TYPE_WEB' ORDER BY CodeGreffe", ct))
                rubriques.Add(new RubriqueEnLigne(r["Code"], r["Libelle"],
                    natures.TryGetValue(r["Code"], out var l) ? [.. l] : []));
            if (rubriques.Count == 0) manques.Add("Aucune rubrique de demande en ligne (edi.EquivalenceCode, AssignationWeb / TYPE_WEB).");
        }
        if (editions.Anomalie is { } a) manques.Add(a);

        return new DescriptionGreffe(code, tribunal, editions, [.. rubriques], [.. manques]);
    }
}
