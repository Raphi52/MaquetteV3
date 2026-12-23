using System.Globalization;
using System.Xml;
using Microsoft.Data.SqlClient;
using RigV3.Base;
using RigV3.Serveur.Import;
using RigV3.Serveur.Socle.Editions;

// LES DOCUMENTS D'UNE REQUISITION FABRIQUES PAR LA V3 (lot 12 du plan-9ec7f16d, 23/12/2026 ; Serveur\Socle\Editions\DocumentsRequisition.cs, ModelesLotUn.cs).
// Des editions TIREES AU SORT parmi celles dont RIG v2 a encore le document (TirerEditionsAsync : la requete se rejoue a l'identique), leur demande, leur ligne d'edition, leur
// destinataire et leur dossier recopies de RIG_DEV dans une base jetable au modele de la V3 (les tables rcs.* par la carte de l'import, Registre.Tables). RIG v2 ne garde pas les
// donnees d'une edition « lot 1 » : chaque valeur que la V3 imprime se lit dans son document, et le document entier est egal mot a mot et image a image.
// « --requisitions » : cette section seule ; « --requisitions=ACNF_1_IMP:40 » : quarante editions de ce modele.
internal static partial class Programme
{
    private static bool SeulementRequisitions => Argument("--requisitions") is not null;

    /// <summary>Les modeles prouves ici. La date : le jour ou le greffe de developpement est passe a une maquette Word d'essai pour ce modele (ModelesLotUn.EstEssaiDocx) ; ses
    /// documents d'apres (dont « Evaluation Only. Created with Aspose.Words », 4452613) ne sont pas ceux des greffes et ne se tirent pas.</summary>
    private static readonly Dictionary<string, DateTime> ModelesRequisition = new()
    {
        ["ACNF_1_IMP"] = new(2026, 12, 15), ["EFORMA1_3_IMP"] = new(2026, 11, 10), ["LDAS_1_IMP"] = new(2026, 12, 15), ["CDAS_1_IMP"] = new(2026, 11, 10), ["7CNO_2_IMP"] = new(2026, 11, 10), ["7CNO_3_IMP"] = new(2026, 11, 10),
    };

    /// <summary>Les modeles sous les 90 % : ce que la V3 tient deja et ne doit pas perdre, et l'ecart qui reste (editions.md les dit « partiel »).</summary>
    private static readonly Dictionary<string, (int Identiques, string Ecart)> Partiels = new()
    {
        ["7CNO_2_IMP"] = (3, "4429900 : le dossier a changé depuis ; 4438940 : RIG v2 a imprimé son certificat sans aucune donnée du dossier"),
        ["7CNO_3_IMP"] = (2, "4426002 : l'annonce au BODACC que RIG v2 n'imprime pas ; 4353628 : celle qu'il imprime hors de sa règle"),
    };

    /// <summary>RIG_DEV editait sous le greffe 3801 (Grenoble) jusqu'a l'ete 2026, sous 9995 (GTC DEV) depuis : son modele, son pied de page et sa ville changent avec lui.</summary>
    private static string GreffeDeLEpoque(DateTime creation) => creation < new DateTime(2026, 9, 1) ? "3801" : "9995";

    private const string ModelesCommuns = @"\\ged2\PartageEdition$\Commun\Maquettes";

    private static async Task RequisitionsAsync(SqlConnection v3, SqlConnection v2, string sortie)
    {
        Console.WriteLine();
        Console.WriteLine("=== Documents de réquisition : éditions tirées au sort, données et document contre RIG v2");
        var demandes = Argument("--requisitions=")?.Split('=', 2)[1].Split(',').Select(x => x.Split(':')).Select(x => (Code: x[0], Nombre: x.Length > 1 ? int.Parse(x[1], CultureInfo.InvariantCulture) : TirageCommande)).ToList()
                       ?? [.. ModelesRequisition.Keys.Select(m => (m, TirageCommande))];
        var tirage = new List<(string Code, int Id)>();
        foreach (var (code, nombre) in demandes) tirage.AddRange((await TirerEditionsAsync(v2, code, nombre, ModelesRequisition.TryGetValue(code, out var avant) ? avant : null)).Select(id => (code, id)));
        await using var jetable = await BaseJetable.CreerAsync("DocumentsRequisition");
        await using var cn = new SqlConnection(jetable.Connexion);
        await cn.OpenAsync();
        await RemplirRequisitionsAsync(v3, v2, cn, string.Join(", ", tirage.Select(t => t.Id)));
        using var word = new LecteurWord();
        foreach (var par in tirage.GroupBy(t => t.Code))
        {
            var identiques = 0;
            foreach (var (code, id) in par)
            {
                string ecart;
                try { ecart = await UneRequisitionAsync(cn, v2, word, code, id, sortie); }
                catch (Exception ex) when (ex is SqlException or InvalidOperationException or XmlException) { ecart = ex.Message.Replace('\n', ' '); }
                if (ecart.Length == 0) identiques++;
                Console.WriteLine($"INFO  : {code} {id} : {(ecart.Length == 0 ? "identique" : ecart)}");
            }
            if (Partiels.TryGetValue(par.Key, out var partiel) && Argument("--requisitions=") is null)
                Exiger(identiques >= partiel.Identiques, $"{par.Key}, repris en partie : {identiques}/{par.Count()} éditions identiques, {partiel.Identiques} attendues ({partiel.Ecart})");
            else Exiger(identiques >= par.Count() * 0.9, $"{par.Key} : {identiques}/{par.Count()} éditions tirées au sort identiques à RIG v2");
        }
    }

    /// <summary>La base jetable : les referentiels et les reglages de la base V3, puis ce que RIG_DEV sait des editions tirees.</summary>
    private static async Task RemplirRequisitionsAsync(SqlConnection v3, SqlConnection v2, SqlConnection cn, string editions)
    {
        foreach (var schema in new[] { "v2", "ref", "rcs", "soc", "rec", "edi" }) await SqlAsync(cn, $"CREATE SCHEMA {schema}");
        foreach (var table in new[] { "ref.Civilite", "ref.TypeVoie", "ref.Pays", "ref.FormeJuridique", "ref.Greffe", "ref.TypeGreffe", "ref.InformationGreffe", "soc.Reglage", "soc.Compte", "rec.TypeDemande", "rcs.TypeActe",
                                      "rcs.TypeEvenementRegistre", "v2.PARAM_EDITIONS", "v2.ELEMENT_FUSION" })
            await RecopierAsync(v3, $"SELECT * FROM {table}", cn, table);
        await RecopierAsync(v3, "SELECT * FROM rec.Correspondance WHERE TableV2 = N'CATEGORIE'", cn, "rec.Correspondance");
        await RecopierAsync(v3, "SELECT * FROM v2.GED_RIG WHERE GDRG_NUM_DOCUMENT IN (SELECT ELMFS_NUM_DOCUMENT FROM v2.ELEMENT_FUSION)", cn, "v2.GED_RIG");

        // Les cles, resolues une fois : le dossier d'une demande est le sien, a defaut celui de son action.
        async Task<string> Cles(string sql)
        {
            var l = new List<string>();
            await using var cmd = new SqlCommand(sql, v2) { CommandTimeout = 180 };
            await using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync()) if (!r.IsDBNull(0)) l.Add(r[0].ToString()!);
            return l.Count == 0 ? "-1" : string.Join(", ", l);
        }
        var demandes = await Cles($"SELECT DISTINCT DMNED_ID_DMND FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMNED IN ({editions})");
        var dossiers = await Cles($"SELECT DISTINCT ISNULL(d.DMND_ID_DSRCS, a.ACTRC_ID_DSRCS) FROM dbo.DEMANDE AS d LEFT JOIN dbo.ACTION_RCS AS a ON a.ACTRC_ID_ACTRC = d.DMND_ID_ACTRC WHERE d.DMND_ID_DMND IN ({demandes})");
        var lignes = await Cles($"SELECT DISTINCT DMNED_ID_LGEDT FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMNED IN ({editions})");
        foreach (var (table, filtre) in new[]
        {
            ("DEMANDE_EDITION", $"DMNED_ID_DMNED IN ({editions})"), ("DEMANDE", $"DMND_ID_DMND IN ({demandes})"), ("LIGNE_EDITION", $"LGEDT_ID_DMND IN ({demandes})"),
            ("INFO_DESTINATAIRE", $"INFDS_ID_INFDS IN (SELECT LGEDT_ID_INFDS FROM dbo.LIGNE_EDITION WHERE LGEDT_ID_LGEDT IN ({lignes})) OR INFDS_ID_INFDS IN (SELECT DMNED_ID_INFDS FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMNED IN ({editions}))"),
            ("PSEUDO_VARIABLE", $"PSDVR_ID_DEMANDE IN ({demandes})"), ("FACTURE", $"FACTU_NUM_DEMANDE IN (SELECT DMND_NUM_DEMANDE FROM dbo.DEMANDE WHERE DMND_ID_DMND IN ({demandes}))"),
            ("ETABLISSEMENT", $"ETBLS_ID_DSRCS IN ({dossiers})"),
            ("BODACC", $"BDCCR_ID_BDCRC IN (SELECT ACTRC_ID_BDCRC FROM dbo.ACTION_RCS WHERE ACTRC_ID_DSRCS IN ({dossiers}))"),
            ("BODACC_RCS_XML", $"BDCRCX_ID_BDCRC IN (SELECT ACTRC_ID_BDCRC FROM dbo.ACTION_RCS WHERE ACTRC_ID_DSRCS IN ({dossiers}))"),
        })
            await RecopierAsync(v2, $"SELECT * FROM dbo.{table} WHERE {filtre}", cn, "v2." + table);
        var depots = $"SELECT ACTRC_ID_DPTRC FROM dbo.ACTION_RCS WHERE ACTRC_ID_DSRCS IN ({dossiers})";
        foreach (var (table, filtre) in new[]
        {
            ("DOSSIER_RCS", $"DSSRC_ID_DSRCS IN ({dossiers})"), ("INSCRIT_PM", $"INSPM_ID_DSRCS IN ({dossiers})"), ("INSCRIT_PP", $"INSPP_ID_DSRCS IN ({dossiers})"),
            ("ACTION_RCS", $"ACTRC_ID_DSRCS IN ({dossiers})"), ("DEPOT_RCS", $"DPTRC_ID_DPTRC IN ({depots})"), ("ACTE_DEPOSE", $"ACTDP_ID_DPTRC IN ({depots})"),
            ("EVENEMENT_RCS", $"EVNRC_ID_ACTRC IN (SELECT ACTRC_ID_ACTRC FROM dbo.ACTION_RCS WHERE ACTRC_ID_DSRCS IN ({dossiers}))"),
            ("INSCRIPTION_RCS", $"INSRC_ID_INSRC IN (SELECT ACTRC_ID_INSRC FROM dbo.ACTION_RCS WHERE ACTRC_ID_DSRCS IN ({dossiers}))"),
        })
        {
            var carte = ModeleNeuf.Tables.First(t => t.V2 == table);
            await RecopierAsync(v2, $"SELECT {string.Join(", ", carte.Colonnes.Select(c => $"{c.V2} AS {c.V3}"))} FROM dbo.{table} WHERE {filtre}", cn, "rcs." + carte.V3);
        }
        await RecopierAsync(v2, AdressesV2($"SELECT ETBLS_ID_ADRBS FROM dbo.ETABLISSEMENT WHERE ETBLS_ID_DSRCS IN ({dossiers})"), cn, "rcs.Adresse");
    }

    /// <summary>Les adresses de RIG v2 au nom des colonnes de rcs.Adresse.</summary>
    private static string AdressesV2(string ids) => $"""
            SELECT ADRBS_ID_ADRBS AS Id, ADRBS_NUM_VOIE AS NumeroVoie, ADRBS_COMPLEMENT_NO AS ComplementNumero, ADRBS_TYPE_VOIE AS TypeVoie, ADRBS_NOM_VOIE AS NomVoie, ADRBS_CODE_POSTAL AS CodePostal,
                   ADRBS_LOCALITE_POSTALE AS Localite, ADRBS_PAYS AS Pays, ADRBS_PRE_ADRESSE AS PreAdresse, ADRBS_SUITE_ADRESSE AS SuiteAdresse, ADRBS_BOITE_POSTALE AS BoitePostale, ADRBS_CEDEX AS Cedex,
                   ADRBS_DIVISION_TERRIT AS DivisionTerritoriale, ADRBS_TYPE_SPECIAL AS TypeSpecial, ADRBS_VALEUR_SPECIAL AS ValeurSpecial
            FROM dbo.ADRESSE_BASE WHERE ADRBS_ID_ADRBS IN ({ids})
            """;

    private static async Task<string> UneRequisitionAsync(SqlConnection cn, SqlConnection v2, LecteurWord word, string code, int id, string sortie)
    {
        var ct = CancellationToken.None;
        if (await ModelesLotUn.EditionAsync(cn, id, ct) is not { } e) return "l'édition n'a pas de demande";
        var creation = (DateTime)(await ScalaireAsync(cn, $"SELECT DMNED_DATE_CREATION FROM v2.DEMANDE_EDITION WHERE DMNED_ID_DMNED = {id}"))!;
        var greffe = GreffeDeLEpoque(creation);
        await SqlAsync(cn, $"UPDATE ref.InformationGreffe SET CodeGreffe = '{greffe}'");
        if (await ModelesLotUn.LireAsync(ModelesLotUn.DossierParDefaut(greffe), ModelesCommuns, code, ct, creation) is not { } m) return $"aucun modèle {code} pour le greffe {greffe}";
        var docV2 = (await DocumentV2Async(v2, e.NumeroDocument!))!;
        // La date imprimee : le jour de la fabrication. Une reedition (DMNED_ID_DMNED_REEDITEE) ressort le document deja fait : sa date est celle de la premiere edition
        // (3969198 : reedition du 27/03/2025, document du 11/03) ; une edition neuve d'une ancienne commande porte la sienne (4436589 : commande du 24/03/2026, document du 07/10).
        var date = await ScalaireAsync(v2, $"SELECT o.DMNED_DATE_CREATION FROM dbo.DEMANDE_EDITION AS e JOIN dbo.DEMANDE_EDITION AS o ON o.DMNED_ID_DMNED = e.DMNED_ID_DMNED_REEDITEE WHERE e.DMNED_ID_DMNED = {id}") is DateTime premiere
            ? premiere : await DateDocumentV2Async(v2, e.NumeroDocument!);
        Console.WriteLine($"       {id} : édition du {creation:g}, document du {date:g}");
        if (await ModelesLotUn.FluxAsync(cn, e, date, ct) is not { } flux) return "la V3 n'extrait pas ses données";
        flux.Save(Path.Combine(sortie, $"{code}-{id}-v3.xml"));
        var (octets, extension) = await ModelesLotUn.FabriquerAsync(cn, m, e, flux, date, ct);
        await File.WriteAllBytesAsync(Path.Combine(sortie, $"{code}-{id}-v2{Suffixe(docV2)}"), docV2);
        await File.WriteAllBytesAsync(Path.Combine(sortie, $"{code}-{id}-v3{extension}"), octets);
        var texteV2 = word.Lire(docV2, Suffixe(docV2));
        var images = word.Images;
        var texteV3 = word.Lire(octets, extension);
        if (texteV2 is null || texteV3 is null) return "Word ne lit pas un des documents";
        await File.WriteAllLinesAsync(Path.Combine(sortie, $"{code}-{id}-v2.lu"), texteV2);
        await File.WriteAllLinesAsync(Path.Combine(sortie, $"{code}-{id}-v3.lu"), texteV3);
        var (manquent, deTrop, _) = Ecarts(texteV2.Select(SansTypographie).SelectMany(Mots), texteV3.Select(SansTypographie).SelectMany(Mots));
        return (manquent.Count + deTrop.Count == 0 ? "" : $"manquent {string.Join(", ", manquent.Take(14))} ; en trop {string.Join(", ", deTrop.Take(14))}") + (images == word.Images ? "" : $" ; images {images} V2, {word.Images} V3");
    }
}
