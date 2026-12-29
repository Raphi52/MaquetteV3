using System.Data;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using System.Xml.Schema;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Import;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Supervision;

namespace RigV3.Serveur.Socle.Echanges;

// ============================================================
// L'OBSERVATOIRE STATISTIQUE DU CONSEIL NATIONAL DES GREFFES (OBS_CNG, lot 17 du plan-30d57fd7, 29/12/2026). ÉTEINT PAR DÉFAUT.
//
// La V2 : Edi\DLL\EdiMetier\EdiObsCng (2026.6.5), le 7 du mois vers 22 h 35. Par greffe et par mois (les trois derniers), un document XML : chaque chiffre est le résultat d'une requête rangée dans la table
// CNG_REQUETES du greffe, ou la somme d'autres chiffres. Puis un fichier par mois, tous greffes réunis. L'accusé du partenaire donne un code retour et les greffes rejetés.
//
// LE DOCUMENT suit le schéma XSD : la V2 écrit dans l'ordre du schéma une balise par requête du même nom. Deux exceptions lues dans EdiObsCngActiviteXml.cs sont reprises (voir RequeteDe).
//
// LES REQUÊTES sont celles de RIG v2, gardées telles quelles (v2.CNG_REQUETES) : elles lisent les tables neuves sous leurs noms d'origine (ModeleNeuf.AvecTablesCommunes), comme l'écran « Requêtes métier ».
// Une requête en échec laisse sa balise vide, comme chez RIG v2 ; la V3 le dit en plus au journal.
//
// ÉCART VOULU : l'accusé d'un fichier déjà lu n'est pas repris, et un <liste_rejets> de plusieurs greffes les rend tous (RIG v2 ne lit que le premier).
// ============================================================
public static class ObservatoireActivite
{
    public const string Code = "OBS_CNG", IdfCftParDefaut = "STCNG51S";

    private const string Informations = "informations";

    // RIG v2 tourne en français : un chiffre décimal porte une virgule.
    private static readonly CultureInfo Francais = CultureInfo.GetCultureInfo("fr-FR");

    /// <summary>La version que RIG v2 tire du nom du schéma (GetVersionXsd) ; une autre est refusée.</summary>
    internal static string Version(string schema) => Path.GetFileName(schema) switch
    {
        "activite2023.xsd" => "v2023",
        "activite2026_03.xsd" => "v2026_03",
        "activite2026_06.xsd" => "v2026_06",
        "activite2026_09.xsd" => "v2026_09",
        var nom => throw new InvalidOperationException($"{Code} : le schéma « {nom} » ne correspond à aucune version connue de l'observatoire."),
    };

    /// <summary>
    /// Les mois demandés, au format de « MoisStatistiques » de RIG v2 (ExtraireRig) : « 3 » (les trois derniers), « 08/2012 », « 08/2012-02/2013 » ou « 01/2012;06/2012 ».
    /// </summary>
    internal static IReadOnlyList<DateTime> Mois(string demande, DateTime aujourdhui)
    {
        demande = demande.Replace(" ", "", StringComparison.Ordinal);
        if (int.TryParse(demande, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) && n != 0)
        {
            n = Math.Abs(n);
            var debut = new DateTime(aujourdhui.Year, aujourdhui.Month, 1);
            return [.. Enumerable.Range(0, n).Select(i => debut.AddMonths(i - n))];
        }
        if (demande.Contains(';', StringComparison.Ordinal)) return [.. demande.Split(';').Select(UnMois)];
        if (demande.Split('-') is not [var de, var a]) return [UnMois(demande)];
        var (premier, dernier) = (UnMois(de), UnMois(a));
        if (dernier <= premier) throw new InvalidOperationException($"{Code} : la plage de mois « {demande} » finit avant de commencer.");
        var mois = new List<DateTime>();
        for (var m = premier; m <= dernier; m = m.AddMonths(1)) mois.Add(m);
        return mois;

        static DateTime UnMois(string texte) => DateTime.TryParseExact(texte, "MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var m)
            ? m : throw new InvalidOperationException($"{Code} : « {texte} » n'est pas un mois « mm/aaaa ».");
    }

    /// <summary>« 01/2026/07022026/VersionXsd_v2023 » : le mois, le jour de l'extraction et la version du schéma. Les flux d'une même référence font un fichier.</summary>
    internal static string Reference(DateTime mois, DateTime jour, string version)
        => $"{mois.ToString("MM/yyyy", CultureInfo.InvariantCulture)}/{jour.ToString("ddMMyyyy", CultureInfo.InvariantCulture)}/VersionXsd_{version}";

    /// <summary>
    /// _ExtraireRig : un flux par mois, à l'état extrait ; en erreur d'extraction si le document contredit le schéma (son contenu est gardé). Un mois déjà extrait ce jour ne l'est pas une seconde fois ; un mois
    /// extrait un autre jour et pas encore parti est repris (RigId = aaaamm).
    /// </summary>
    internal static async Task<(int Extraits, IReadOnlyList<string> Erreurs)> ExtraireAsync(SqlConnection commune, SqlConnection baseGreffe, string greffe, IReadOnlyList<DateTime> mois, string schema,
                                                                                            Func<DateTime> maintenant, CancellationToken ct)
    {
        var (extraits, erreurs) = (0, new List<string>());
        var (version, schemas, le) = (Version(schema), AnnoncesBodacc.ChargerSchema(schema), maintenant());
        var deja = await DejaExtraitsAsync(commune, greffe, ct);
        Requetes? requetes = null;
        foreach (var m in mois)
        {
            var reference = Reference(m, le, version);
            if (deja.Contains(reference)) continue;
            requetes ??= await Requetes.LireAsync(baseGreffe, ct);
            var contenu = Document([await GreffeAsync(baseGreffe, requetes, schemas, version, greffe, m, le, erreurs, ct)]);
            var erreur = AnnoncesBodacc.Valider(contenu, schemas);
            if (erreur is not null) erreurs.Add($"{Code} : mois {m:MM/yyyy} du greffe {greffe} : {erreur}");
            await using var tx = (SqlTransaction)await commune.BeginTransactionAsync(ct);
            await FluxSortants.EcrireAsync(commune, tx, Code, greffe, m.Year * 100 + m.Month, erreur is null ? EtatsFluxSortant.Extrait : EtatsFluxSortant.ErreurExtraction, contenu, "XML", reference, erreur, le, ct);
            await tx.CommitAsync(ct);
            extraits++;
        }
        return (extraits, erreurs);
    }

    /// <summary>Les références des flux de ce greffe, quel que soit leur état.</summary>
    internal static async Task<HashSet<string>> DejaExtraitsAsync(SqlConnection commune, string greffe, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("SELECT Reference FROM edi.FluxSortant WHERE CodeEdi = @edi AND CodeGreffe = @g AND Reference IS NOT NULL", commune);
        cmd.Parameters.Add(new SqlParameter("@edi", SqlDbType.NVarChar, 20) { Value = Code });
        cmd.Parameters.Add(new SqlParameter("@g", SqlDbType.NVarChar, 20) { Value = greffe });
        var lues = new HashSet<string>(StringComparer.Ordinal);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) lues.Add(r.GetString(0));
        return lues;
    }

    /// <summary>Le nœud « greffe » : AddActivite.</summary>
    private static async Task<XElement> GreffeAsync(SqlConnection baseGreffe, Requetes requetes, XmlSchemaSet schemas, string version, string greffe, DateTime mois, DateTime le, List<string> erreurs, CancellationToken ct)
    {
        var (ville, departement) = await LieuAsync(baseGreffe, greffe, ct);
        string? Information(string nom) => nom switch
        {
            // Fiche 399 de RIG v2 : Bourg-en-Bresse est connu du partenaire sous 0102.
            "id_greffe" => greffe == "0101" ? "0102" : greffe,
            "id_groupement" => "INT",
            "mois" => mois.ToString("MM", CultureInfo.InvariantCulture),
            "annee" => mois.ToString("yyyy", CultureInfo.InvariantCulture),
            "ville" => ville,
            "departement" => departement,
            "date_extraction" => le.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            _ => null,
        };

        var noeud = new XElement("greffe");
        var calcul = new Calcul(baseGreffe, requetes, mois, $"mois {mois:MM/yyyy} du greffe {greffe}", erreurs);
        var modele = Enfants((XmlSchemaElement)schemas.GlobalElements[new XmlQualifiedName("activite")]!).Single(e => e.QualifiedName.Name == "greffe");
        foreach (var partie in Enfants(modele))
        {
            var p = new XElement(partie.QualifiedName.Name);
            noeud.Add(p);
            foreach (var nom in Enfants(partie).Select(e => e.QualifiedName.Name))
            {
                var valeur = partie.QualifiedName.Name == Informations ? Information(nom)
                    : RequeteDe(nom, version) is { } requete && await calcul.ValeurAsync(requete, ct) is (var v, false) ? v : null;
                if (valeur is not null) p.Add(new XElement(nom, valeur));
            }
        }
        return noeud;
    }

    /// <summary>
    /// La requête d'une balise : celle de son nom, sauf deux cas d'EdiObsCngActiviteXml.cs. « radiation_office_2 » reçoit le chiffre de « ro_b_123_130 » (l. 970, 1886, 2846 et 3976) : un défaut de RIG v2,
    /// repris pour que le partenaire reçoive les mêmes chiffres. « mah_termine_accord » n'est demandé qu'à partir de la version 2026_09.
    /// </summary>
    private static string? RequeteDe(string balise, string version) => balise == "radiation_office_2" ? "ro_b_123_130" : balise == "mah_termine_accord" && version != "v2026_09" ? null : balise;

    private static IEnumerable<XmlSchemaElement> Enfants(XmlSchemaElement element)
        => element.ElementSchemaType is XmlSchemaComplexType { ContentTypeParticle: XmlSchemaGroupBase groupe } ? Feuilles(groupe) : [];

    private static IEnumerable<XmlSchemaElement> Feuilles(XmlSchemaGroupBase groupe)
        => groupe.Items.Cast<XmlSchemaObject>().SelectMany(i => i switch { XmlSchemaElement e => [e], XmlSchemaGroupBase g => Feuilles(g), _ => Enumerable.Empty<XmlSchemaElement>() });

    private static async Task<(string? Ville, string? Departement)> LieuAsync(SqlConnection baseGreffe, string greffe, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("SELECT Ville, ISNULL(Departement, LEFT(Code, 2)) FROM ref.Greffe WHERE Code = @g", baseGreffe);
        cmd.Parameters.AddWithValue("@g", greffe);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? (r.IsDBNull(0) ? null : r.GetString(0), r.GetString(1)) : throw new InvalidOperationException($"{Code} : le greffe {greffe} n'est pas dans ref.Greffe.");
    }

    /// <summary>CNG_REQUETES : par balise et par numéro, la première ligne (la V2 lit TOP(1), dans l'ordre de la table), même marquée supprimée.</summary>
    internal sealed class Requetes(Dictionary<string, (string Sql, bool EstRequete)> parBalise, Dictionary<int, string> parNumero)
    {
        internal bool Existe(string balise) => parBalise.ContainsKey(balise);
        internal (string Sql, bool EstRequete) this[string balise] => parBalise[balise];
        internal string? Balise(int numero) => parNumero.GetValueOrDefault(numero);

        internal static async Task<Requetes> LireAsync(SqlConnection baseGreffe, CancellationToken ct)
        {
            // Une seule fois par extraction : les tables de RIG v2 encore dans v2, que la requête nomme sans schéma.
            var tables = await EcrivainRequetesMetier.TablesV2Async(baseGreffe, null, ct);
            tables.ExceptWith(ModeleNeuf.NomsV2);

            var (parBalise, parNumero) = (new Dictionary<string, (string, bool)>(StringComparer.OrdinalIgnoreCase), new Dictionary<int, string>());
            await using var lire = new SqlCommand("SELECT CNGR_ELEMENT, CNGR_NUM_ORDRE, CNGR_REQUETE_SQL, CNGR_IS_REQUETE FROM v2.CNG_REQUETES WHERE CNGR_ELEMENT IS NOT NULL ORDER BY CNGR_ID_CNGR", baseGreffe);
            await using var l = await lire.ExecuteReaderAsync(ct);
            while (await l.ReadAsync(ct))
            {
                var (balise, sql, estRequete) = (l.GetString(0).TrimEnd(), l["CNGR_REQUETE_SQL"] as string ?? "", l["CNGR_IS_REQUETE"] is true);
                parBalise.TryAdd(balise, (estRequete && sql.Length > 0 ? ModeleNeuf.AvecTablesCommunes(EcrivainRequetesMetier.SchemaV2(sql, tables).Trim()) : sql, estRequete));
                if (!l.IsDBNull(1)) parNumero.TryAdd(Convert.ToInt32(l[1], CultureInfo.InvariantCulture), balise);
            }
            return new Requetes(parBalise, parNumero);
        }
    }

    /// <summary>Les chiffres d'un mois : _ResultatRequete. Un chiffre repris dans plusieurs sommes n'est calculé qu'une fois.</summary>
    private sealed class Calcul(SqlConnection baseGreffe, Requetes requetes, DateTime mois, string pour, List<string> erreurs)
    {
        private readonly Dictionary<string, (string Valeur, bool Ignoree)> connus = new(StringComparer.OrdinalIgnoreCase);
        private readonly string du = $"'{mois.ToString("dd-MM-yyyy", CultureInfo.InvariantCulture)} 00:00:00'";
        private readonly string au = $"'{mois.AddMonths(1).AddDays(-1).ToString("dd-MM-yyyy", CultureInfo.InvariantCulture)} 23:59:59'";

        /// <summary>Le chiffre d'une balise ; « Ignorée » : la requête n'existe pas, la balise ne s'écrit pas.</summary>
        internal async Task<(string Valeur, bool Ignoree)> ValeurAsync(string balise, CancellationToken ct)
        {
            if (connus.TryGetValue(balise, out var connu)) return connu;
            var (valeur, ignoree) = ("", false);
            if (!requetes.Existe(balise)) ignoree = true;
            else
                try
                {
                    var (sql, estRequete) = requetes[balise];
                    if (sql.Length > 0 && estRequete) valeur = await ExecuterAsync(sql, ct);
                    else if (sql.Length > 0)
                    {
                        // Comme RIG v2 : une somme sans aucun chiffre rend le dernier résultat, et c'est le dernier terme qui dit si la balise s'écrit.
                        int? somme = null;
                        foreach (var terme in sql.Split('+'))
                        {
                            if (requetes.Balise(int.Parse(terme, Francais)) is not { } de) { erreurs.Add($"{Code} : {pour} : « {balise} » additionne le numéro {terme}, qui n'existe pas."); continue; }
                            (valeur, ignoree) = await ValeurAsync(de, ct);
                            if (!ignoree && valeur.Length > 0) somme = unchecked((somme ?? 0) + int.Parse(valeur, Francais));
                        }
                        if (somme is { } s) valeur = s.ToString(Francais);
                    }
                }
                catch (Exception e) when (e is SqlException or FormatException or OverflowException or InvalidOperationException)
                {
                    erreurs.Add($"{Code} : {pour} : la requête « {balise} » a échoué : {e.Message}");
                }
            return connus[balise] = (valeur, ignoree);
        }

        private async Task<string> ExecuterAsync(string sql, CancellationToken ct)
        {
            sql = sql.Replace("@DateMin", du, StringComparison.Ordinal).Replace("@DateMax", au, StringComparison.Ordinal);
            LectureV2.ExigerLecture(sql);
            await using var cmd = new SqlCommand(sql, baseGreffe) { CommandTimeout = 1800 };
            await using var r = await cmd.ExecuteReaderAsync(ct);
            return await r.ReadAsync(ct) ? Texte(r.GetValue(0)) : "";
        }

        // ToString() du .NET Framework : quinze chiffres significatifs pour un float, sept pour un real.
        private static string Texte(object valeur) => valeur switch
        {
            double d => d.ToString("G15", Francais),
            float f => f.ToString("G7", Francais),
            IFormattable f => f.ToString(null, Francais),
            _ => valeur.ToString() ?? "",
        };
    }

    /// <summary>AmiSerialisation.SerializeObjet : XmlTextWriter, deux espaces, une déclaration sans encodage, UTF-8 sans marque.</summary>
    private static byte[] Document(IEnumerable<XElement> greffes)
    {
        using var ms = new MemoryStream();
        using (var w = new XmlTextWriter(ms, null) { Formatting = Formatting.Indented, Indentation = 2 })
        {
            w.WriteStartDocument();
            w.WriteStartElement("activite");
            foreach (var g in greffes) Ecrire(w, g);
            w.WriteEndElement();
        }
        return ms.ToArray();

        static void Ecrire(XmlTextWriter w, XElement e)
        {
            w.WriteStartElement(e.Name.LocalName);
            if (e.HasElements) foreach (var enfant in e.Elements()) Ecrire(w, enfant);
            else if (e.Value.Length > 0) w.WriteString(e.Value);
            w.WriteEndElement();
        }
    }

    private sealed record FluxDuMois(int Id, string Greffe, string Reference, byte[] Contenu);

    /// <summary>Les flux extraits à la version du schéma, par référence puis par greffe (_FluxObsCngAConcatener).</summary>
    private static async Task<List<FluxDuMois>> AReunirAsync(SqlConnection commune, SqlTransaction? tx, IReadOnlyCollection<string> greffes, string version, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            SELECT Id, CodeGreffe, Reference, Flux FROM edi.FluxSortant WITH (UPDLOCK, HOLDLOCK)
            WHERE CodeEdi = @edi AND Etat = @extrait AND IdFichier IS NULL AND CodeGreffe IN (SELECT value FROM STRING_SPLIT(@greffes, ',')) AND CHARINDEX(@version, Reference) > 0
            ORDER BY Reference, CodeGreffe, Id
            """, commune, tx);
        cmd.Parameters.Add(new SqlParameter("@edi", SqlDbType.NVarChar, 20) { Value = Code });
        cmd.Parameters.AddWithValue("@extrait", EtatsFluxSortant.Extrait);
        cmd.Parameters.AddWithValue("@greffes", string.Join(',', greffes));
        cmd.Parameters.AddWithValue("@version", "VersionXsd_" + version);
        var lus = new List<FluxDuMois>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) lus.Add(new FluxDuMois(r.GetInt32(0), r.GetString(1), r.GetString(2), r["Flux"] as byte[] ?? []));
        return lus;
    }

    internal static async Task<bool> AConstruireAsync(SqlConnection commune, string greffe, string version, CancellationToken ct) => (await AReunirAsync(commune, null, [greffe], version, ct)).Count > 0;

    /// <summary>ConstruireFichier : un fichier par référence, tous greffes. Un fichier contraire au schéma est gardé en erreur et n'est pas déposé.</summary>
    internal static async Task<(IReadOnlyList<string> Noms, IReadOnlyList<string> Erreurs)> ConstruireAsync(SqlConnection commune, IReadOnlyCollection<string> greffes, string schema, string? dossier, string idfCft,
                                                                                                            Func<DateTime> maintenant, CancellationToken ct)
    {
        var (version, schemas, le) = (Version(schema), AnnoncesBodacc.ChargerSchema(schema), maintenant());
        var (noms, erreurs) = (new List<string>(), new List<string>());
        await using var tx = (SqlTransaction)await commune.BeginTransactionAsync(ct);
        foreach (var paquet in (await AReunirAsync(commune, tx, greffes, version, ct)).GroupBy(f => f.Reference))
        {
            var (noeuds, pris) = (new List<XElement>(), new List<int>());
            foreach (var flux in paquet)
                try
                {
                    noeuds.Add(XElement.Load(new MemoryStream(flux.Contenu)).Element("greffe") ?? throw new XmlException("le nœud « greffe » manque"));
                    pris.Add(flux.Id);
                }
                catch (XmlException e)
                {
                    var illisible = $"{Code} : le flux {flux.Id} du greffe {flux.Greffe} ({flux.Reference}) n'entre pas dans le fichier : {e.Message}";
                    erreurs.Add(illisible);
                    await NoterAsync("UPDATE edi.FluxSortant SET Etat = @etat, Erreur = @erreur WHERE Id = @id", flux.Id, EtatsFluxSortant.ErreurIntegration, illisible);
                }
            var contenu = Document(noeuds);
            var erreur = AnnoncesBodacc.Valider(contenu, schemas);
            var id = await FluxSortants.InscrireFichierAsync(commune, tx, Code, "XML", idfCft, le, ct);
            var nom = $"{Code}_{paquet.Key.Replace('/', '_')}.xml";
            var chemin = dossier is null || erreur is not null ? null : Path.Combine(dossier, nom);
            await FluxSortants.FinirFichierAsync(commune, tx, id, nom, contenu, chemin, pris, le, ct);
            noms.Add(nom);
            if (erreur is not null)
            {
                erreurs.Add($"{Code} : erreur de parsing du fichier XML {nom} : {erreur}");
                await NoterAsync("UPDATE edi.FichierSortant SET Etat = @etat, Erreur = @erreur WHERE Id = @id", id, EtatsFichierSortant.ErreurConstruction, erreur);
            }
            else if (chemin is not null)
            {
                Directory.CreateDirectory(dossier!);
                await File.WriteAllBytesAsync(chemin, contenu, ct);
            }
        }
        await tx.CommitAsync(ct);
        return (noms, erreurs);

        async Task NoterAsync(string sql, int id, int etat, string erreur)
        {
            await using var cmd = new SqlCommand(sql, commune, tx);
            cmd.Parameters.AddWithValue("@id", id);
            cmd.Parameters.AddWithValue("@etat", etat);
            cmd.Parameters.AddWithValue("@erreur", erreur);
            await cmd.ExecuteNonQueryAsync(ct);
        }
    }

    /// <summary>
    /// L'accusé du partenaire (EdiObsCngEdiEntrant.TraiterFichier) : un code retour positif met le fichier en erreur, chaque greffe rejeté fait un flux en erreur. Rend « pris » et ce que le journal doit dire.
    /// </summary>
    internal static async Task<(bool Pris, IReadOnlyList<string> Erreurs)> RecevoirAccuseAsync(SqlConnection commune, string nom, byte[] contenu, string? origine, DateTime le, CancellationToken ct)
    {
        await using var tx = (SqlTransaction)await commune.BeginTransactionAsync(ct);
        await using (var deja = new SqlCommand("SELECT TOP (1) Id FROM edi.FichierEntrant WITH (UPDLOCK, HOLDLOCK) WHERE CodeEdi = @edi AND HASHBYTES('SHA2_256', Contenu) = @h", commune, tx))
        {
            deja.Parameters.AddWithValue("@edi", Code);
            deja.Parameters.AddWithValue("@h", SHA256.HashData(contenu));
            if (await deja.ExecuteScalarAsync(ct) is int id) return (false, [$"{Code} : l'accusé {nom} a déjà été reçu (fichier {id}), il n'est pas repris."]);
        }
        XElement accuse;
        int retour;
        List<(string Greffe, string Reference, string Erreur)> rejets;
        try
        {
            using var lecteur = new StreamReader(new MemoryStream(contenu), Encoding.UTF8);
            accuse = XElement.Parse(await lecteur.ReadToEndAsync(ct));
            if (accuse.Name != "argreffe" || accuse.Element("coderetour") is null) throw new FormatException("ce n'est pas un accusé de l'observatoire.");
            retour = Entier(accuse.Element("coderetour")!, "code_retour");
            rejets = [.. accuse.Elements("liste_rejets").Elements("greffe").Select(g => (Entier(g, "id_greffe").ToString("0000", CultureInfo.InvariantCulture),
                $"Mois : {Entier(g, "mois")} / Année : {Entier(g, "annee")}", $"Code rejet : {Entier(g, "code_rejet")}"))];
        }
        catch (Exception e) when (e is XmlException or FormatException or OverflowException) { return (false, [$"{Code} : l'accusé {nom} est illisible : {e.Message}"]); }

        var fichier = await FluxEntrants.InscrireFichierAsync(commune, tx, Code, nom, "XML", contenu, EtatsFichierEntrant.Recu, le, origine, null, null, ct);
        var erreur = retour > 0 ? $"Code retour : {retour} \r\n{accuse.Element("coderetour")!.Element("message")?.Value}" : null;
        var erreurs = new List<string>();
        if (erreur is not null) erreurs.Add($"{Code} : accusé {nom} : {erreur}");
        foreach (var rejet in rejets)
        {
            var flux = await FluxEntrants.AjouterFluxAsync(commune, tx, fichier, Code, rejet.Greffe, "XML", null, null, rejet.Reference, le, ct);
            await FluxEntrants.ModifierFluxAsync(commune, tx, flux, EtatsFluxEntrant.ErreurIntegration, null, rejet.Erreur, ct);
            erreurs.Add($"{Code} : le partenaire a rejeté le greffe {rejet.Greffe} ({rejet.Reference}) : {rejet.Erreur}");
        }
        await FluxEntrants.FinirFichierAsync(commune, tx, fichier, erreur is null ? EtatsFichierEntrant.Traite : EtatsFichierEntrant.ErreurTraitement, erreur, le, null, null, ct);
        await tx.CommitAsync(ct);
        return (true, erreurs);

        // Un nombre absent vaut zéro, comme pour la V2.
        static int Entier(XElement parent, string nom) => parent.Element(nom) is { } e ? int.Parse(e.Value, NumberStyles.Integer, CultureInfo.InvariantCulture) : 0;
    }
}

/// <summary>
/// L'observatoire, planifié (EchangePlanifie.cs) : le jour <see cref="CleJour"/> du mois (7), les chiffres dès <see cref="CleHeure"/> (22:35), puis les fichiers quand tous les greffes actifs ont extrait, au plus tard à
/// <see cref="CleHeureFichier"/> (23:30). Des flux restés en attente partent au passage suivant. L'accusé se lit dans <see cref="CleReception"/>, dès qu'il arrive.
/// </summary>
public sealed class EchangeObservatoire(CatalogueGreffes catalogue, BaseRig commune, JournalErreurs journal, ReglagesSupervision supervision, IConfiguration configuration, TimeProvider? horloge = null)
    : EchangePlanifie(catalogue, commune, journal, supervision, configuration, CleGreffes, horloge)
{
    public const string Section = "Echanges:ObservatoireActivite", CleGreffes = Section + ":Greffes", CleJour = Section + ":Jour", CleHeure = Section + ":Heure", CleHeureFichier = Section + ":HeureFichier",
        CleMois = Section + ":Mois", CleSchema = Section + ":Schema", CleReception = Section + ":DossierReception", CleIdf = Section + ":IdfCft";
    public const string NomTraitement = "echanges-observatoire-activite", ChargeExtraire = "extraire", ChargeConstruire = "construire", ChargeAccuse = "accuse";

    public override string Nom => NomTraitement;

    private int Jour => string.IsNullOrWhiteSpace(Configuration[CleJour]) ? 7
        : int.TryParse(Configuration[CleJour], NumberStyles.None, CultureInfo.InvariantCulture, out var j) && j is >= 1 and <= 28 ? j
        : throw new InvalidOperationException($"{CleJour} = « {Configuration[CleJour]} » : un jour du mois de 1 à 28 est attendu.");

    /// <summary>Le schéma du partenaire, obligatoire : son nom dit la version, sans lui RIG v2 n'extrait rien.</summary>
    private string Schema => Dossier(CleSchema)!;

    private IReadOnlyList<DateTime> Mois(DateTime jour) => ObservatoireActivite.Mois(Configuration[CleMois] is { Length: > 0 } m ? m : "3", jour);

    private async Task<bool> ToutExtraitAsync(SqlConnection cn, string greffe, DateTime jour, CancellationToken ct)
    {
        var version = ObservatoireActivite.Version(Schema);
        var deja = await ObservatoireActivite.DejaExtraitsAsync(cn, greffe, ct);
        return Mois(jour).All(m => deja.Contains(ObservatoireActivite.Reference(m, jour, version)));
    }

    private List<string> AccusesEnAttente() => Configuration[CleReception] is { Length: > 0 } d && Directory.Exists(d)
        ? [.. Directory.EnumerateFiles(d, "*.xml").Order(StringComparer.OrdinalIgnoreCase)] : [];

    protected override async Task<IReadOnlyList<string>> DuesAsync(FicheGreffe greffe, SqlConnection cn, DateTime local, CancellationToken ct)
    {
        var (heure, heureFichier) = (Heure(CleHeure, new TimeSpan(22, 35, 0)), Heure(CleHeureFichier, new TimeSpan(23, 30, 0)));
        var dues = new List<string>();
        if (AccusesEnAttente().Count > 0) dues.Add(ChargeAccuse);
        var soiree = local.Day == Jour && local.TimeOfDay >= heure;
        if (soiree && !await ToutExtraitAsync(cn, greffe.Code, local.Date, ct)) dues.Add(ChargeExtraire);
        if (!await ObservatoireActivite.AConstruireAsync(cn, greffe.Code, ObservatoireActivite.Version(Schema), ct)) return dues;
        // Les autres greffes extraient encore : le fichier les attend jusqu'à HeureFichier, pour n'en faire qu'un.
        if (soiree && local.TimeOfDay < heureFichier)
            foreach (var actif in await ActifsAsync(ct))
                if (!await ToutExtraitAsync(cn, actif, local.Date, ct)) return dues;
        dues.Add(ChargeConstruire);
        return dues;
    }

    protected override async Task<IReadOnlyList<string>> JouerAsync(string greffe, string charge, SqlConnection cn, CancellationToken ct)
    {
        if (charge == ChargeExtraire)
        {
            await using var baseGreffe = await Catalogue.OuvrirBaseV3Async(greffe, ct);
            return (await ObservatoireActivite.ExtraireAsync(cn, baseGreffe, greffe, Mois(Maintenant()), Schema, Maintenant, ct)).Erreurs;
        }
        if (charge == ChargeConstruire)
            return (await ObservatoireActivite.ConstruireAsync(cn, await ActifsAsync(ct), Schema, Dossier(EnvoiAvisRcsBanqueDeFrance.CleDossierSortie),
                Configuration[CleIdf] is { Length: > 0 } idf ? idf : ObservatoireActivite.IdfCftParDefaut, Maintenant, ct)).Erreurs;
        if (charge != ChargeAccuse) throw ChargeInconnue(charge);
        var erreurs = new List<string>();
        foreach (var fichier in AccusesEnAttente())
        {
            byte[] contenu;
            try { contenu = await File.ReadAllBytesAsync(fichier, ct); }
            catch (IOException) { continue; }   // encore en cours d'écriture : au passage suivant
            var (pris, messages) = await ObservatoireActivite.RecevoirAccuseAsync(cn, Path.GetFileName(fichier), contenu, fichier, Maintenant(), ct);
            erreurs.AddRange(messages);
            var rangement = Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(fichier)!, pris ? TransportFichiers.DossierTraites : TransportFichiers.DossierRejetes)).FullName;
            File.Move(fichier, Path.Combine(rangement, Path.GetFileName(fichier)), overwrite: true);
        }
        return erreurs;
    }
}
