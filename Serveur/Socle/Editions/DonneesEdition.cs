using System.Globalization;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Socle.EcransGeneres;

namespace RigV3.Serveur.Socle.Editions;

/// <summary>
/// CE QUE LE MOTEUR LIT DANS LA BASE DU GREFFE pour produire un document (SED-001, lot 1 du plan-78e3a1ea) : la maquette, le fichier de
/// donnees deja range, les valeurs du greffe et du destinataire. Tout est une LECTURE, dans la transaction du geste quand il y en a une.
///
/// SOURCE (ancien RIG) :
///   - la maquette : DemandeEdition.Maquette / MaquetteDoc (v2.MAQUETTE du code DMNED_CODE_MAQUETTE, son document MQTT_NUM_DOCUMENT_DOCX dans
///     GED_RIG) ; absente : « la maquette ({0}) n'existe pas » (PlugIn_G_FUSION_RIG.Generer, :41-44, evenement E4) ;
///   - le flux : DemandeEdition.FichierFlux (GED_RIG de DMNED_NUM_DOCUMENT_FLUX) ; absent : « On a pas de flux de donnees » (:70-73, E10) ;
///   - les valeurs du greffe : RigGreffe.ParamEdition (RigTools\TOOLS\RigGreffe.cs:1640-1715 : PARAM_EDITIONS, puis TYPE_GREFFE et
///     CODE_GREFFE du greffe) reprises par FusionDocx.PreparerDonneesGreffe (:467-560) avec la date de generation (parametre DATE_GENERATION,
///     sinon maintenant), le destinataire (DESIGNATION_DESTINATAIRE, ADRESSE_POSTALE_DESTINATAIRE ; « document interne » : ni l'un ni
///     l'autre) et REFERENCE_DESTINATAIRE.
/// </summary>
internal static class DonneesEdition
{
    private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");

    private static SqlCommand Commande(SqlConnection cn, SqlTransaction? tx, string sql, params SqlParameter[] p)
    {
        var cmd = new SqlCommand(sql, cn, tx);
        cmd.Parameters.AddRange(p);
        return cmd;
    }

    internal static async Task<bool> TableAsync(SqlConnection cn, SqlTransaction? tx, string table, CancellationToken ct)
    {
        await using var cmd = Commande(cn, tx, "SELECT CASE WHEN OBJECT_ID(@t) IS NULL THEN 0 ELSE 1 END", new SqlParameter("@t", table));
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct), CultureInfo.InvariantCulture) == 1;
    }

    /// <summary>Le fichier du document <paramref name="numero"/> de GED_RIG, decompresse (FichierGed.Extraire) ; null s'il n'y est pas.</summary>
    internal static async Task<byte[]?> FichierGedAsync(SqlConnection cn, SqlTransaction? tx, string? numero, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(numero)) return null;
        await using var cmd = Commande(cn, tx,
            "SELECT TOP (1) GDRG_FICHIER, ISNULL(GDRG_NOM_FICHIER, '') FROM v2.GED_RIG WHERE GDRG_NUM_DOCUMENT = @n AND GDRG_FICHIER IS NOT NULL",
            new SqlParameter("@n", numero.Trim()));
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return null;
        return FichierGed.Extraire((byte[])r[0], r.GetString(1), out _);
    }

    /// <summary>La maquette .docx du code <paramref name="code"/> ; null et le motif de RIG v2 si elle manque.</summary>
    internal static async Task<(byte[]? Docx, string? Motif)> MaquetteAsync(SqlConnection cn, SqlTransaction? tx, string? code, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(code)) return (null, "L'édition n'a pas de maquette (DMNED_CODE_MAQUETTE vide).");
        string? numero = null;
        await using (var cmd = Commande(cn, tx, "SELECT TOP (1) MQTT_NUM_DOCUMENT_DOCX FROM v2.MAQUETTE WHERE MQTT_CODE_MAQUETTE = @c",
                                        new SqlParameter("@c", code.Trim())))
        await using (var r = await cmd.ExecuteReaderAsync(ct))
        {
            if (!await r.ReadAsync(ct)) return (null, $"la maquette ({code.Trim()}) n'existe pas");
            numero = r.IsDBNull(0) ? null : r.GetString(0);
        }
        var docx = await FichierGedAsync(cn, tx, numero, ct);
        if (docx is null) return (null, $"On a pas trouve la maquette ({code.Trim()}) : elle n'a pas de document Word (.docx) dans la GED du greffe.");
        if (docx.Length < 4 || docx[0] != (byte)'P' || docx[1] != (byte)'K')
            return (null, $"La maquette ({code.Trim()}) n'est pas un document Word .docx : RIG v3 ne fusionne que les maquettes .docx.");
        return (docx, null);
    }

    /// <summary>Le flux XML (element DOCUMENT) du document <paramref name="numero"/> de GED_RIG ; null s'il manque ou se lit mal.</summary>
    internal static async Task<XElement?> FluxAsync(SqlConnection cn, SqlTransaction? tx, string? numero, CancellationToken ct)
    {
        var octets = await FichierGedAsync(cn, tx, numero, ct);
        if (octets is null) return null;
        try
        {
            // Le flux se declare ISO-8859-1 (DemandeEdition.cs:780) ; XDocument suit sa declaration.
            var racine = XDocument.Load(new MemoryStream(octets)).Root;
            return racine?.Name.LocalName == "DOCUMENT" ? racine : null;
        }
        catch (System.Xml.XmlException) { return null; }
    }

    /// <summary>Les valeurs simples du greffe <paramref name="codeGreffe"/> (PreparerDonneesGreffe), avec la date de generation et le
    /// destinataire.</summary>
    internal static async Task<Dictionary<string, string>> GreffeAsync(SqlConnection cn, SqlTransaction? tx, string? codeGreffe, DateTime generation,
                                                                       string? designation, string? adresse, string? reference, CancellationToken ct)
    {
        var p = await ParametresEditionAsync(cn, tx, ct);
        string V(string colonne) => p.GetValueOrDefault(colonne) ?? "";
        var (typeGreffeMin, typeGreffeMaj, typeTribunalMin, typeTribunalMaj, typeGtc) = await TypeGreffeAsync(cn, tx, codeGreffe, ct);
        if (string.Equals(designation?.Trim(), "document interne", StringComparison.OrdinalIgnoreCase))
        {
            designation = "";
            adresse = "";
        }
        return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["NomMin"] = V("PRMED_NOM_MIN"), ["NomMaj"] = V("PRMED_NOM_MAJ"), ["De NomMin"] = V("PRMED_DE_NOM_MIN"), ["De NomMaj"] = V("PRMED_DE_NOM_MAJ"),
            ["VilleMin"] = V("PRMED_VILLE_MIN"), ["VilleMaj"] = V("PRMED_VILLE_MAJ"), ["De VilleMin"] = V("PRMED_DE_VILLE_MIN"),
            ["De VilleMaj"] = V("PRMED_DE_VILLE_MAJ"), ["AbregeMin"] = V("PRMED_ABREGE_MIN"), ["AbregeMaj"] = V("PRMED_ABREGE_MAJ"),
            ["AdresseMin"] = V("PRMED_ADRESSE_MIN"), ["AdresseMaj"] = V("PRMED_ADRESSE_MAJ"),
            ["TypeGreffeMin"] = typeGreffeMin, ["TypeGreffeMaj"] = typeGreffeMaj, ["TypeTribunalMin"] = typeTribunalMin, ["TypeTribunalMaj"] = typeTribunalMaj,
            ["TypeEtNomGreffeMin"] = Joint(typeGreffeMin, V("PRMED_DE_NOM_MIN")), ["TypeEtNomGreffeMaj"] = Joint(typeGreffeMaj, V("PRMED_DE_NOM_MAJ")),
            ["TypeEtNomTribunalMin"] = Joint(typeTribunalMin, V("PRMED_DE_NOM_MIN")), ["TypeEtNomTribunalMaj"] = Joint(typeTribunalMaj, V("PRMED_DE_NOM_MAJ")),
            ["TypeGTC"] = typeGtc,
            ["Date"] = generation.ToString("dd/MM/yyyy", Fr), ["Heure"] = generation.ToString("HH:mm", Fr), ["Personnalisation"] = "",
            ["AdresseDestinataire"] = adresse ?? "", ["DesignationDestinataire"] = designation ?? "", ["ReferenceDestinataire"] = reference ?? "",
        };

        static string Joint(string type, string deNom) => type.Length == 0 ? "" : type + " " + deNom;
    }

    /// <summary>La ligne de PARAM_EDITIONS du greffe (une seule), colonne par colonne ; vide sans table.</summary>
    internal static async Task<Dictionary<string, string?>> ParametresEditionAsync(SqlConnection cn, SqlTransaction? tx, CancellationToken ct)
    {
        var valeurs = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        if (!await TableAsync(cn, tx, "v2.PARAM_EDITIONS", ct)) return valeurs;
        await using var cmd = Commande(cn, tx, "SELECT TOP (1) * FROM v2.PARAM_EDITIONS");
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return valeurs;
        for (var i = 0; i < r.FieldCount; i++) valeurs[r.GetName(i)] = r.IsDBNull(i) ? null : Convert.ToString(r.GetValue(i), CultureInfo.InvariantCulture);
        return valeurs;
    }

    private static async Task<(string, string, string, string, string)> TypeGreffeAsync(SqlConnection cn, SqlTransaction? tx, string? codeGreffe, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(codeGreffe) || !await TableAsync(cn, tx, "v2.CODE_GREFFE", ct) || !await TableAsync(cn, tx, "v2.TYPE_GREFFE", ct))
            return ("", "", "", "", "");
        await using var cmd = Commande(cn, tx, """
            SELECT t.R_TYPEGREFFE_NOM_GREFFE_MIN, t.R_TYPEGREFFE_NOM_GREFFE_MAJ, t.R_TYPEGREFFE_NOM_TRIBUNAL_MIN, t.R_TYPEGREFFE_NOM_TRIBUNAL_MAJ,
                   c.R_CODEGREFFE_DEVELOPPE_EDIT
            FROM v2.CODE_GREFFE AS c JOIN v2.TYPE_GREFFE AS t ON t.R_TYPEGREFFE_VALEUR = c.R_CODEGREFFE_TYPE_GREFFE
            WHERE c.R_CODEGREFFE_VALEUR = @g
            """, new SqlParameter("@g", codeGreffe.Trim()));
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return ("", "", "", "", "");
        string S(int i) => r.IsDBNull(i) ? "" : r.GetString(i);
        return (S(0), S(1), S(2), S(3), S(4));
    }

    /// <summary>« 18 décembre 2026 » (la date en clair des flux de RIG v2).</summary>
    internal static string DateEnClair(DateTime d) => d.ToString("d MMMM yyyy", Fr);

    internal static string Date(DateTime? d) => d?.ToString("dd/MM/yyyy", Fr) ?? "";

    /// <summary>Un SIREN groupe par trois chiffres (« 919 084 491 »), comme les flux de RIG v2.</summary>
    internal static string Siren(string? siren)
    {
        var s = new string((siren ?? "").Where(char.IsDigit).ToArray());
        return s.Length == 9 ? $"{s[..3]} {s[3..6]} {s[6..]}" : (siren ?? "").Trim();
    }

    /// <summary>Un saut de ligne d'une valeur de la base, ecrit comme dans un flux de RIG v2 (« ;cr;;lf; »).</summary>
    internal static string Multiligne(string? valeur)
        => (valeur ?? "").Replace("\r\n", ";cr;;lf;").Replace("\n", ";cr;;lf;").Replace("\r", ";cr;;lf;");

    /// <summary>Un flux vide : l'element DOCUMENT de libelle <paramref name="libelle"/> (le code du processus).</summary>
    internal static XElement Document(string libelle) => new("DOCUMENT", new XAttribute("LIBELLE", libelle));

    /// <summary>Ajoute a <paramref name="document"/> l'ETAPE <paramref name="etape"/> avec ses operations.</summary>
    internal static XElement Etape(string etape, params XElement[] operations) => new("ETAPE", new XAttribute("LIBELLE", etape), operations);

    /// <summary>Une OPERATION et ses ULT, dans l'ordre.</summary>
    internal static XElement Operation(string operation, params (string Libelle, string? Valeur)[] ults)
        => new("OPERATION", new XAttribute("LIBELLE", operation),
               ults.Select(u => new XElement("ULT", new XAttribute("LIBELLE", u.Libelle), new XAttribute("VALEUR", u.Valeur ?? ""))));

    /// <summary>Le flux en texte, declare ISO-8859-1 comme ceux de RIG v2 (EditionsV2.FluxAsync l'ecrit ainsi dans la GED).</summary>
    internal static string Texte(XElement flux)
        => "<?xml version=\"1.0\" encoding=\"ISO-8859-1\"?>\r\n" + flux.ToString(SaveOptions.DisableFormatting);
}
