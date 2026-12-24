using System.Data;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Socle.EcransGeneres;

namespace RigV3.Serveur.Socle.Echanges;

/// <summary>
/// LE DEMANDEUR D'UNE COMMANDE D'INFOGREFFE ET SON ADRESSE (lot 20 du plan-9ec7f16d, 23/12/2026) : CMDWB_NOM_REQUERANT et CMDWB_ID_ADRBS, tires
/// des lignes libres de la livraison. Regles de RIG v2 (branche Development, commit 12294d4f7 du 17/11/2026), EdiTraitementCommande.cs :
/// _GetNomRequerantCommande, _GetBlocVoieLivraison, _GetVilleLivraison, _GetAdresseLivraison ; puis AdresseStandardisation.ExtraireAdresse
/// (RigMetier\ADRESSE\AdresseStandardisation.cs:694-910) et AdresseBase.CreateAdresseBaseWithError (AdresseBase.cs:68-190).
/// LE FICHIER POSTAL : RIG v2 lit MEDIA_POSTE (FIC_HEXCOM, FIC_HEXAVIA) ; la V3 le reprend (REF-112, <see cref="RigV3.Serveur.Import.FichierPostal"/>) et le lit de meme
/// (InfogreffeAdressePostale.cs). Une base qui ne l'a pas encore lit la commune dans ref.Commune et l'orthographe de la voie dans les adresses du greffe. Une adresse non conforme laisse la colonne
/// vide, comme RIG v2 : l'ecran et les editions lisent alors la livraison dans le flux.
/// </summary>
// fix-ok: ecarts mesures sur les commandes de RIG_DEV (23/12/2026) -- RIG v2 cherche le type de voie par PREFIXE de libelle ; ref.Commune ne porte qu'un
// code postal par commune, d'ou le repli par nom dans le departement ; la voie n'est orthographiee d'apres le greffe que si son type est connu.
internal static partial class AdresseCommandeInfogreffe
{
    /// <summary>L'adresse decoupee, aux colonnes de rcs.Adresse.</summary>
    internal sealed record Adresse(string Numero, string Complement, string TypeVoie, string NomVoie, string CodePostal, string Localite, string Pays,
                                   string PreAdresse, string SuiteAdresse, string CodeInsee, string Cedex = "");

    /// <summary>Le referentiel des types de voie. Un mot en designe un par son code (GetTYPE_VOIE) ou, a defaut, par le DEBUT d'un libelle, le premier de l'ordre
    /// alphabetique (GetTypeVoieByLibelleEcran, TYPE_VOIE.cs:99-116 : LIKE 'mot%') ; « le » n'en designe aucun.</summary>
    internal sealed class TypesDeVoie(IReadOnlyList<(string Code, string Libelle)> types)
    {
        internal string? Code(string mot)
        {
            if (mot.Trim().Length == 0) return null;
            var (parCode, parLibelle) = (types.FirstOrDefault(t => string.Equals(t.Code, mot, StringComparison.OrdinalIgnoreCase)).Code, (string?)null);
            if (parCode is null && !string.Equals(mot.Trim(), "le", StringComparison.OrdinalIgnoreCase))
                parLibelle = types.FirstOrDefault(t => t.Libelle.StartsWith(mot, StringComparison.OrdinalIgnoreCase)).Code;
            return parCode ?? parLibelle;
        }

        internal string? Libelle(string code) => types.FirstOrDefault(t => string.Equals(t.Code, code, StringComparison.OrdinalIgnoreCase)).Libelle;

        internal static async Task<TypesDeVoie> LireAsync(GesteEnCours geste, CancellationToken ct)
        {
            var types = new List<(string, string)>();
            await using var r = await geste.LireAsync("SELECT Code, ISNULL(Libelle, '') AS Libelle FROM ref.TypeVoie ORDER BY 2, 1", ct);
            while (await r.ReadAsync(ct)) types.Add((r.GetString(0).Trim(), r.GetString(1).Trim()));
            return new TypesDeVoie(types);
        }
    }

    // ------------------------------------------------------------------------------------------------ LE NOM DU DEMANDEUR

    /// <summary>_GetLignesLivraison : les lignes renseignees, le « | » (separateur du bloc adresse) neutralise.</summary>
    private static string[] Lignes(LivraisonInfogreffe? l)
        => l is null ? [] : [.. new[] { l.adresseLigne1, l.adresseLigne2, l.adresseLigne3, l.adresseLigne4 }.Select(x => (x ?? "").Replace("|", " ").Trim()).Where(x => x.Length > 0)];

    /// <summary>_GetNbLignesNomRequerant : la premiere ligne, puis celles qui ne decrivent aucun lieu ; la derniere n'est jamais prise.</summary>
    private static int LignesDuNom(string[] lignes, string? pays, TypesDeVoie voies)
    {
        var n = 1;
        if ((pays ?? "").Trim().ToUpperInvariant() is not ("" or "FR" or "FRA")) return n;
        while (n < lignes.Length - 1 && EstPrecision(lignes[n], voies)) n++;
        return n;
    }

    /// <summary>_IsPrecisionDestinataire : sans chiffre, et sans type de voie ailleurs qu'au dernier mot (« Alexandra Fontaine » est un nom).</summary>
    private static bool EstPrecision(string ligne, TypesDeVoie voies)
    {
        if (ligne.Any(char.IsDigit)) return false;
        var mots = ligne.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return !mots.SkipLast(1).Any(m =>
        {
            var mot = m.Trim(' ', '.', '-', '\'', ',', ';', ':', '_', '&');
            return mot.Length >= 2 && mot.ToLowerInvariant() is not ("la" or "le" or "les" or "au" or "aux" or "de" or "du" or "des" or "et") && voies.Code(mot) is not null;
        });
    }

    internal static string NomDuRequerant(LivraisonInfogreffe? l, TypesDeVoie voies)
    {
        var lignes = Lignes(l);
        return lignes.Length == 0 ? "" : string.Join(" ", lignes.Take(LignesDuNom(lignes, l!.codePays, voies)));
    }

    // ------------------------------------------------------------------------------------------------ SON ADRESSE

    [GeneratedRegex(@"\s+\d{1,2}\s*(?:ER|EME|E)?\s+ARRONDISS\w*", RegexOptions.IgnoreCase)] private static partial Regex NumeroArrondissement();
    [GeneratedRegex(@"\s+ARRONDISS\w*", RegexOptions.IgnoreCase)] private static partial Regex Arrondissement();
    [GeneratedRegex(@"\s+(?:CEDEX|CDX)\b.*$", RegexOptions.IgnoreCase)] private static partial Regex FinCedex();
    [GeneratedRegex(@"(?:BP ?|B.P ?|Boite postale ?)([0-9]+)", RegexOptions.IgnoreCase)] private static partial Regex BoitePostale();
    [GeneratedRegex(@"^(?:(?:0[1-9]|[1-8][0-9]|9[0-5])\s?\d{3}|980\d{2}|97[0-8]\d{2}|98[6-8]\d{2}|AD[1-7]00) *.*$", RegexOptions.IgnoreCase)] private static partial Regex LigneDeCodePostal();
    [GeneratedRegex(@"\s(\d{5})")] private static partial Regex CinqChiffres();
    [GeneratedRegex(@"[+;:\.]")] private static partial Regex Ponctuation();
    [GeneratedRegex(@"^([a-q])([, \.])(.*)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex ComplementDeNumero();
    [GeneratedRegex(@"[ ]{2,}")] private static partial Regex DoubleBlanc();
    [GeneratedRegex(@"[.\-',;:_&]")] private static partial Regex SignesDuType();
    [GeneratedRegex(@"[^0-9a-zA-Z]+")] private static partial Regex Special();

    /// <summary>L'adresse de la livraison, conforme a une commune du referentiel ; null sinon (la colonne reste vide).</summary>
    internal static async Task<Adresse?> DecouperAsync(GesteEnCours geste, LivraisonInfogreffe? l, TypesDeVoie voies, CancellationToken ct)
    {
        var lignes = Lignes(l);
        if (lignes.Length == 0) return null;
        var bloc = lignes.Skip(LignesDuNom(lignes, l!.codePays, voies)).ToArray();
        if (bloc.Length == 0) return null;
        var (numero, complement, type, nom, pre, suite) = Extraire(bloc, voies);

        var recue = (l.bureauDistributeur ?? "").Trim();
        var ville = FinCedex().Replace(Arrondissement().Replace(NumeroArrondissement().Replace(recue, ""), ""), "").Trim();
        var codePostal = (l.codePostal ?? "").Trim();
        // Un pays que le referentiel ignore (« RE », « NC ») vaut la France (AdresseBase.cs:109-110) : la Reunion et Noumea sont dans ses communes.
        var paysLu = await PaysAsync(geste, l.codePays, ct);
        var pays = paysLu ?? "FRA";
        // DecoupageLigneAdresse (AdresseBase.cs:1235-1295) : ni numero ni type -- « Avenue Jean Benazet - », que son tiret final a empeche de lire -- le premier mot peut etre un type de voie.
        if (numero.Length == 0 && type.Length == 0 && nom.Length > 0)
        {
            var mots = nom.Split(' ', 2);
            (complement, type) = ("", voies.Code(SignesDuType().Replace(mots[0], "")) ?? "");
            if (type.Length > 0) nom = mots.Length > 1 ? mots[1] : "";
        }
        var insee = "";
        var postal = pays == "FRA" ? await FichierPostalAsync(geste, codePostal, ville, paysLu is not null, type, nom, ct) : new LecturePostale(true);
        if (pays == "FRA" && postal.Repris)
        {
            if (postal.Ville is null) return null;
            (ville, insee, nom) = (postal.Ville, postal.Insee, postal.Voie);
        }
        else if (pays == "FRA")
        {
            if (await CommuneAsync(geste, codePostal, ville, ct) is not { } commune) return null;
            (ville, insee) = commune;
        }
        // CreateAdresseBaseWithError : sans ville, ou un numero sans voie, l'adresse est refusee.
        if (ville.Length == 0 || (nom.Length == 0 && type.Length == 0 && numero.Length + complement.Length > 0)) return null;
        // « Grande Rue » : un type de voie seul en devient le nom.
        if (nom.Length == 0 && type.Length > 0) (nom, type) = (voies.Libelle(type) ?? type, "");
        string C(string s, int n) => s.Length <= n ? s : s[..n];
        if (!postal.Repris && type.Length > 0) nom = await OrthographeAsync(geste, nom, type, codePostal, ct);
        return new Adresse(C(numero, 15), C(complement, 7), type, C(nom, 70), C(codePostal, 10), C(ville, 70), pays, C(pre, 255), C(suite, 255), insee);
    }

    /// <summary>ExtraireAdresse sur les seules lignes de voie : lues de la derniere a la premiere, le numero et la voie, la preadresse, la boite
    /// postale ; puis le type de voie en tete du nom, le plus long d'abord. La boite postale et le CEDEX sont otes de la voie et ne sont pas ranges dans
    /// l'adresse : CreateAdresseBaseWithError ne les recopie pas (AdresseBase.cs:76-88). Le flux les garde, et c'est lui que les editions lisent.</summary>
    private static (string Numero, string Complement, string Type, string Nom, string Pre, string Suite) Extraire(string[] bloc, TypesDeVoie voies)
    {
        var (numero, nom, pre) = ("", "", "");
        bool vuBp = false, vuCodePostal = false, vuNumero = false, vuNom = false, vuPre = false;
        foreach (var ligne in bloc.Reverse())
        {
            var t = ligne.Replace(",", " ");
            if (!vuBp && BoitePostale().Match(t) is { Success: true } b) { vuBp = true; t = t.Replace(b.Value, "").Trim(); }
            // Cinq chiffres dans la voie passent pour un code postal et en sont otes : « BP 58649 » et « CS 30364 » y perdent leur numero, comme dans RIG v2.
            if (!vuCodePostal && t.Trim().Length > 0)
            {
                if (LigneDeCodePostal().IsMatch(t)) (t, vuCodePostal) = ("", true);
                else if (CinqChiffres().Match(t) is { Success: true } cp) (t, vuCodePostal) = (t.Replace(cp.Groups[1].Value, "").Trim(), true);
            }
            if (!vuNumero && t.Trim() is { Length: > 0 } a && char.IsAsciiDigit(a[0]))
            {
                var m = Regex.Match(a, @"\d+-\d+") is { Success: true } plage ? plage : Regex.Match(a, @"\d+");
                numero = m.Value;
                var i = t.IndexOf(numero, StringComparison.Ordinal);
                t = t.Remove(i, numero.Length).Trim();
                if (t.Length > 0 && !vuNom) { (nom, t) = (t, ""); vuNom = true; }
                vuNumero = true;
            }
            if (!vuPre && t.Trim().Length > 0) { (pre, t) = (t.Trim(), ""); vuPre = true; }
            if (!vuNom && t.Trim().Length > 0) { nom = t.Trim(); vuNom = true; }
        }
        if (nom.Length == 0) (nom, pre) = (pre, "");
        var (complement, type, suite) = ("", "", "");
        if (nom.Length > 0)
        {
            nom = Ponctuation().Replace(DoubleBlanc().Replace(nom, " ").Trim(), "");
            if (ComplementDeNumero().Match(nom) is { Success: true } m) (complement, nom) = (m.Groups[1].Value.ToUpperInvariant(), m.Groups[3].Value);
            nom = (" " + nom).Replace(" CH ", " CHE ").Trim();
            // Le type de voie : le nom entier, puis sans son dernier mot, et ainsi de suite. Un mot qui finit par un signe (« BODIN- ») ne s'enleve pas (\b), comme RIG v2.
            var (essai, mots) = (nom, nom.Split(' '));
            for (var n = mots.Length - 1; n >= 0; n--)
            {
                if (essai.ToLowerInvariant() is not ("la" or "le" or "au" or "les") && voies.Code(essai) is { } code)
                {
                    type = code;
                    nom = (" " + nom + " ").Replace(" " + essai + " ", "").Trim();
                    break;
                }
                essai = Regex.Replace(essai, @"\b" + Regex.Escape(mots[n]) + @"\b", "").Trim();
            }
            nom = DoubleBlanc().Replace(nom, " ");
            if (nom.Length == 0) (nom, type) = (essai, "");
        }
        // Plus de 69 caracteres : les derniers mots passent dans la suite de l'adresse (l'ordre inverse est celui de RIG v2).
        if (nom.Length > 69)
        {
            suite = complement;
            do { var i = nom.LastIndexOf(' '); if (i < 0) break; suite += " " + nom[(i + 1)..]; nom = nom[..i].Trim(); } while (nom.Length >= 69);
        }
        return (numero, complement, type, nom, pre, suite);
    }

    /// <summary>_GetPaysLivraison : trois lettres telles quelles, sinon le code Infogreffe du referentiel ; absent : France ; inconnu : null.</summary>
    internal static async Task<string?> PaysAsync(GesteEnCours geste, string? recu, CancellationToken ct)
    {
        var code = (recu ?? "").Trim().ToUpperInvariant();
        if (code.Length == 0) return "FRA";
        if (code.Length == 3) return code;
        await using var r = await geste.LireAsync("SELECT TOP (1) Code FROM ref.Pays WHERE CodeInfogreffe = @c ORDER BY Code", ct, new SqlParameter("@c", code));
        return await r.ReadAsync(ct) ? r.GetString(0).Trim() : null;
    }

    /// <summary>VerifierCorrespondanceCPLocalite, bornee aux communes de ce code postal : le nom qui commence comme l'autre, puis celui qui porte tous les mots.</summary>
    private static async Task<(string Ville, string Insee)?> CommuneAsync(GesteEnCours geste, string codePostal, string ville, CancellationToken ct)
    {
        var communes = new List<(string Nom, string Insee)>();
        await using (var r = await geste.LireAsync("""
            SELECT COALESCE(NULLIF(RTRIM(LocalitePostale), ''), NomMajuscule, Nom), ISNULL(CodeInsee, '') FROM ref.Commune
            WHERE CodePostal = @cp ORDER BY EstPerime, 1
            """, ct, new SqlParameter("@cp", codePostal)))
            while (await r.ReadAsync(ct)) if (!r.IsDBNull(0)) communes.Add((r.GetString(0).Trim(), r.GetString(1).Trim()));
        var cherche = Ville(ville);
        if (cherche.Length == 0) return null;
        foreach (var c in communes.Where(c => Ville(c.Nom) == cherche)) return c;
        foreach (var c in communes.Where(c => Ville(c.Nom) is { Length: > 0 } n && (n.StartsWith(cherche, StringComparison.Ordinal) || cherche.StartsWith(n, StringComparison.Ordinal)))) return c;
        var mots = cherche.Split(' ');
        foreach (var c in communes.Where(c => Ville(c.Nom) is var n && mots.All(m => n.Contains(m, StringComparison.Ordinal)))) return c;
        // ref.Commune n'a qu'un code postal par commune (Nice 06300, Perpignan 66100) ; le fichier postal de RIG v2 les a tous, CEDEX compris : le meme nom
        // dans le meme departement est la commune, au code postal commande.
        if (codePostal.Length != 5) return null;
        await using var d = await geste.LireAsync("""
            SELECT COALESCE(NULLIF(RTRIM(LocalitePostale), ''), NomMajuscule, Nom), ISNULL(CodeInsee, '') FROM ref.Commune WHERE CodePostal LIKE @d ORDER BY EstPerime, 1
            """, ct, new SqlParameter("@d", codePostal[..2] + "%"));
        while (await d.ReadAsync(ct)) if (!d.IsDBNull(0) && Ville(d.GetString(0)) == cherche) return (d.GetString(0).Trim(), d.GetString(1).Trim());
        return null;
    }

    /// <summary>L'orthographe de la voie au greffe (« DE CREQUI » -> « de Créqui ») : celle, la plus frequente, des adresses du meme code postal et du meme type. RIG v2 la
    /// prend dans HEXAVIA (AdresseFormate.cs), d'ou viennent ces adresses. Inconnue au greffe : telle que commandee.</summary>
    private static async Task<string> OrthographeAsync(GesteEnCours geste, string nom, string type, string codePostal, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT TOP (1) NomVoie FROM rcs.Adresse
            WHERE CodePostal = @cp AND ISNULL(TypeVoie, '') = @t AND NumeroVoie IS NOT NULL AND EstInconnue = 0
              AND REPLACE(REPLACE(NomVoie, '-', ' '), '''', ' ') COLLATE French_CI_AI = REPLACE(REPLACE(@n, '-', ' '), '''', ' ') COLLATE French_CI_AI
            GROUP BY NomVoie ORDER BY COUNT(*) DESC, NomVoie
            """, ct, new SqlParameter("@cp", codePostal), new SqlParameter("@t", type), new SqlParameter("@n", nom));
        return await r.ReadAsync(ct) ? r.GetString(0).Trim() : nom;
    }

    /// <summary>AdresseStandardisation.Ville : majuscules sans accent ni signe, sans article ni CEDEX, arretee au premier nombre ; SAINT en ST.</summary>
    internal static string Ville(string ville)
    {
        var sans = new StringBuilder();
        foreach (var c in ville.ToUpperInvariant().Replace(".", "").Replace("Œ", "OE").Normalize(NormalizationForm.FormD))
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sans.Append(c);
        var mots = new List<string>();
        foreach (var mot in Special().Replace(sans.ToString(), " ").Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (mot is "CEDEX" or "CDEX" or "CDX" || mot.All(char.IsAsciiDigit)) break;
            if (mot is "DE" or "DU" or "DES" or "D" or "LE" or "LA" or "LES" or "L" or "AU" or "AUX" or "A" or "OU" or "ET" or "AVEC" or "ARR" or "FRANCE" || mot.Any(char.IsAsciiDigit)) continue;
            mots.Add(mot switch { "SAINT" => "ST", "SAINTE" => "STE", _ => mot });
        }
        return string.Join(' ', mots) is "PARIS DEFENSE" ? "NANTERRE" : string.Join(' ', mots);
    }

    /// <summary>L'adresse du referentiel du greffe, reprise si elle y est deja (sans tenir compte de la casse), creee sinon ; rend son identifiant.</summary>
    internal static async Task<int> ReprendreOuCreerAsync(GesteEnCours geste, Adresse a, CancellationToken ct)
    {
        var valeurs = new Dictionary<string, object?>
        {
            ["NumeroVoie"] = Vide(a.Numero), ["ComplementNumero"] = Vide(a.Complement), ["TypeVoie"] = Vide(a.TypeVoie), ["NomVoie"] = Vide(a.NomVoie),
            ["CodePostal"] = Vide(a.CodePostal), ["Localite"] = Vide(a.Localite), ["Pays"] = Vide(a.Pays), ["PreAdresse"] = Vide(a.PreAdresse),
            ["SuiteAdresse"] = Vide(a.SuiteAdresse), ["Cedex"] = Vide(a.Cedex),
        };
        await using (var r = await geste.LireAsync($"""
            SELECT TOP (1) Id FROM rcs.Adresse WHERE EstInconnue = 0 AND TypeSpecial IS NULL AND ValeurSpecial IS NULL AND BoitePostale IS NULL
              AND CodePostal = @CodePostal AND {string.Join(" AND ", valeurs.Keys.Where(c => c != "CodePostal").Select(c => $"ISNULL({c}, '') = ISNULL(@{c}, '')"))} ORDER BY Id
            """, ct, [.. valeurs.Select(v => new SqlParameter("@" + v.Key, SqlDbType.NVarChar, 255) { Value = v.Value ?? DBNull.Value })]))
            if (await r.ReadAsync(ct)) return r.GetInt32(0);
        valeurs["CodeInsee"] = Vide(a.CodeInsee);
        return await geste.InsererAsync("rcs.Adresse", "Id", valeurs, ct);
    }

    internal static string? Vide(string? s) => string.IsNullOrEmpty(s) ? null : s;
}
