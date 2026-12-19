using System.Globalization;
using System.Xml;
using Microsoft.Data.SqlClient;

namespace RigV3.Serveur.Socle.Editions;

/// <summary>
/// LES DONNEES D'UNE EDITION « RIG .html », extraites par la V3 de SA base (lot 1 du plan-e9308773) : le XML « DOCUMENT / ETAPE / OPERATION / ULT »
/// que RIG v2 pose en GED avant la fusion ([FLX] de <see cref="MoteurModelesHtml"/>). RIG v2 le fait par processus : un greffon C# de
/// PROC_ProcessusEditionLot2 (EFORMA_LOT2, CDAS_LOT2…) ou le moteur C++ qui rejoue le processus en mode edition (EDIT_EPI, EDIT_DEPOT…) et
/// n'ecrit que les etapes, operations et ULT du schema XML du processus (MODELE_ETAPE_XML / MODELE_OPERATION_XML / MODELE_ULT_XML).
/// La V3 refait, processus par processus, les etapes, operations et ULT que ses modeles repris lisent ; un modele dont la V3 ne sait pas extraire
/// les donnees n'est pas fabrique (<see cref="SaitExtraire"/>) et reste a RIG v2.
/// </summary>
public static class FluxModelesHtml
{
    private delegate Task<XmlDocument?> Extracteur(SqlConnection cn, MoteurModelesHtml.Edition e, CancellationToken ct);

    /// <summary>Les processus repris, et pour chacun les modeles dont la V3 produit toutes les ULT lues (le banc tests/EditionsCheck le prouve
    /// champ par champ contre le XML de RIG v2).</summary>
    private static readonly Dictionary<string, (Extracteur Extraire, string[] Modeles)> Repris = new(StringComparer.OrdinalIgnoreCase)
    {
        ["EFORMA_LOT2"] = (FluxEditionsRcs.LettreEnvoiAsync, ["LOT2_ENVOI_FORMA_RCS"]),
        ["CDAS_LOT2"] = (FluxEditionsRcs.CertificatDepotAsync, ["LOT2_CDCA_CERTIF_DEP"]),
        ["EDIT_EPI"] = (FluxEvenementInstance.FluxAsync, ["3801_CODE_BARRE"]),
        ["EDIT_DEPOT"] = (FluxDepotPc.FluxAsync, ["3801_DEPOT_PC"]),
    };

    /// <summary>Vrai : la V3 extrait les donnees de ce modele pour ce processus.</summary>
    public static bool SaitExtraire(string processus, string modele)
        => Repris.TryGetValue(processus.Trim(), out var r) && r.Modeles.Contains(modele.Trim(), StringComparer.OrdinalIgnoreCase);

    /// <summary>Les modeles repris (le banc les parcourt).</summary>
    public static IEnumerable<(string Processus, string Modele)> ModelesRepris => Repris.SelectMany(p => p.Value.Modeles.Select(m => (p.Key, m)));

    /// <summary>Le XML de l'edition <paramref name="e"/>, lu dans la base V3 ; null si son processus n'est pas repris ou si ses entites manquent.</summary>
    public static Task<XmlDocument?> FluxAsync(SqlConnection cn, MoteurModelesHtml.Edition e, CancellationToken ct)
        => SaitExtraire(e.Processus, e.Maquette) ? Repris[e.Processus.Trim()].Extraire(cn, e, ct) : Task.FromResult<XmlDocument?>(null);

    // ------------------------------------------------------------------------------------------------------------- OUTILS COMMUNS

    internal static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");

    /// <summary>Les entites de la demande par code de sequenceur (DOSSIER_DEMANDE : 2J instance, 2V evenement de procedure, 2P procedure
    /// collective…), dans l'ordre de leur pose ; c'est par elles que le moteur C++ de RIG v2 trouve les entites d'un processus d'edition
    /// (MoteurCPP.GenererFichierDonneesLot2 : AffecterIdDemande, puis le sequenceur MDPRC_SEQUENCEUR_TB).</summary>
    internal static async Task<Dictionary<string, List<string>>> DossierDemandeAsync(SqlConnection cn, int? idDemande, CancellationToken ct)
    {
        var d = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        if (idDemande is null) return d;
        await using var cmd = new SqlCommand("""
            SELECT ISNULL(DSSDM_CODE_SEQUENCEUR, ''), ISNULL(DSSDM_VALEUR_SEQUENCEUR, '') FROM v2.DOSSIER_DEMANDE WHERE DSSDM_ID_DMND = @d ORDER BY DSSDM_ID_DSSDM
            """, cn);
        cmd.Parameters.AddWithValue("@d", idDemande.Value);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            var code = r.GetString(0).Trim();
            if (!d.TryGetValue(code, out var l)) d[code] = l = [];
            l.Add(r.GetString(1).Trim());
        }
        return d;
    }

    /// <summary>La valeur d'une colonne comme le moteur C++ l'ecrit dans le XML : un booleen « 1 »/« 0 », une date « jj/mm/aaaa », sinon le texte.</summary>
    internal static string Texte(object? v) => v switch
    {
        null or DBNull => "",
        bool b => b ? "1" : "0",
        DateTime d => d.ToString("dd/MM/yyyy", Fr),
        IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
        _ => v.ToString() ?? "",
    };

    /// <summary>Une ligne lue en dictionnaire colonne → valeur (null : aucune ligne).</summary>
    internal static async Task<Dictionary<string, object?>?> LigneAsync(SqlConnection cn, string sql, CancellationToken ct, params (string Nom, object Valeur)[] p)
    {
        await using var cmd = new SqlCommand(sql, cn);
        foreach (var (nom, valeur) in p) cmd.Parameters.AddWithValue(nom, valeur);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return null;
        var ligne = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < r.FieldCount; i++) ligne[r.GetName(i)] = r.IsDBNull(i) ? null : r.GetValue(i);
        return ligne;
    }

    /// <summary>Le libelle developpe d'un code de table de reference (ULT de type E4 du moteur C++ : R_&lt;table&gt;_DEVELOPPE_EDIT), ou E... ; vide si
    /// le code est vide ou inconnu.</summary>
    internal static async Task<string> DeveloppeAsync(SqlConnection cn, string table, string prefixe, string code, CancellationToken ct, string colonne = "DEVELOPPE_EDIT")
    {
        if (string.IsNullOrEmpty(code)) return "";
        await using var cmd = new SqlCommand($"SELECT TOP (1) R_{prefixe}_{colonne} FROM v2.{table} WHERE R_{prefixe}_VALEUR = @c", cn);
        cmd.Parameters.AddWithValue("@c", code);
        return Texte(await cmd.ExecuteScalarAsync(ct));
    }

    /// <summary>Une adresse sur une ligne, comme l'ULT « Adresse Ligne » du moteur C++ (type FORMATADR, gabarit « [PRE_ADRESSE] [NUM_VOIE]
    /// [COMPLEMENT_NO] [TYPE_VOIE] [NOM_VOIE] [SUITE_ADRESSE] [BOITE_POSTALE] [CODE_POSTAL] [LOCALITE_POSTALE] [CEDEX] [DIVISION_TERRIT] [PAYS] ») :
    /// le type de voie en clair (R_TYPEVOIE_DEVELOPPE_EDIT : « HAM » → « hameau »), le pays seulement hors France, les champs vides sautes.
    /// L'adresse est celle de la base V3 (rec.Adresse, l'ADRESSE_BASE de RIG v2).</summary>
    internal static async Task<string> AdresseLigneAsync(SqlConnection cn, int id, CancellationToken ct)
    {
        var a = await LigneAsync(cn, """
            SELECT PreAdresse, NumeroVoie, ComplementNumero, TypeVoie, NomVoie, SuiteAdresse, BoitePostale, CodePostal, Localite, Cedex,
                   DivisionTerritoriale, Pays
            FROM rec.Adresse WHERE Id = @id
            """, ct, ("@id", id));
        if (a is null) return "";
        var pays = Texte(a["Pays"]).Trim();
        string[] parties =
        [
            Texte(a["PreAdresse"]), Texte(a["NumeroVoie"]), Texte(a["ComplementNumero"]),
            await DeveloppeAsync(cn, "TYPE_VOIE", "TYPEVOIE", Texte(a["TypeVoie"]).Trim(), ct), Texte(a["NomVoie"]), Texte(a["SuiteAdresse"]),
            Texte(a["BoitePostale"]), Texte(a["CodePostal"]), Texte(a["Localite"]), Texte(a["Cedex"]), Texte(a["DivisionTerritoriale"]),
            pays is "" or "FRA" ? "" : await DeveloppeAsync(cn, "PAYS", "PAYS", pays, ct),
        ];
        return string.Join(" ", parties.Select(p => p.Trim()).Where(p => p.Length > 0));
    }

    /// <summary>dbo.FirstUpper de RIG v2 : premiere lettre en majuscule, le reste en minuscules, chaque partie autour d'un « - ».</summary>
    internal static string PremiereMajuscule(string? s)
    {
        s = (s ?? "").Trim();
        var tiret = s.IndexOf('-', StringComparison.Ordinal);
        if (tiret >= 0) return PremiereMajuscule(s[..tiret]) + "-" + PremiereMajuscule(s[(tiret + 1)..]);
        return s.Length == 0 ? "" : s[..1].ToUpper(Fr) + s[1..].ToLower(Fr);
    }

    /// <summary>dbo.GetCiviliteNomPrenom de RIG v2 : « Civilite Nom Prenom », sans civilite PM ni ND.</summary>
    internal static string CiviliteNomPrenom(string? civilite, string? nom, string? prenom)
    {
        var retour = civilite is "PM" or "ND" ? "" : PremiereMajuscule(civilite) + " ";
        retour += (nom is null ? "" : nom + " ") + (prenom is null ? "" : prenom + " ");
        return retour.Trim(' ');
    }
}

/// <summary>Le XML de donnees d'une edition, tel que RIG v2 l'ecrit (« DOCUMENT LIBELLE / ETAPE LIBELLE / OPERATION LIBELLE / ULT LIBELLE VALEUR »).</summary>
public sealed class FluxXml
{
    private readonly XmlDocument _doc = new();
    private readonly XmlElement _racine;

    public FluxXml(string libelle)
    {
        _doc.AppendChild(_doc.CreateXmlDeclaration("1.0", "ISO-8859-1", null));
        _racine = _doc.CreateElement("DOCUMENT");
        _racine.SetAttribute("LIBELLE", libelle);
        _doc.AppendChild(_racine);
    }

    public XmlDocument Document => _doc;

    /// <summary>Une etape ; <paramref name="ordreXml"/> null : sans l'attribut CONSERVER_ORDRE_XML (le moteur C++ ne l'ecrit pas).</summary>
    public Noeud Etape(string libelle, bool? ordreXml = null)
    {
        var e = _doc.CreateElement("ETAPE");
        e.SetAttribute("LIBELLE", libelle);
        if (ordreXml is { } o) e.SetAttribute("CONSERVER_ORDRE_XML", o ? "1" : "0");
        _racine.AppendChild(e);
        return new Noeud(e);
    }

    public sealed class Noeud(XmlElement element)
    {
        public Noeud Operation(string libelle)
        {
            var o = element.OwnerDocument.CreateElement("OPERATION");
            o.SetAttribute("LIBELLE", libelle);
            element.AppendChild(o);
            return new Noeud(o);
        }

        public Noeud Ult(string libelle, string? valeur)
        {
            var u = element.OwnerDocument.CreateElement("ULT");
            u.SetAttribute("LIBELLE", libelle);
            u.SetAttribute("VALEUR", valeur ?? "");
            element.AppendChild(u);
            return this;
        }
    }
}
