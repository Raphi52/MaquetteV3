using System.Globalization;
using System.Text.RegularExpressions;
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
        ["ACNF_1_IMP"] = new(2026, 12, 15), ["EFORMA1_3_IMP"] = new(2026, 11, 10), ["LDAS_1_IMP"] = new(2026, 12, 15), ["CDAS_1_IMP"] = new(2026, 11, 10), ["DASL_1_IMP"] = new(2026, 11, 10), ["7CNO_2_IMP"] = new(2026, 11, 10), ["7CNO_3_IMP"] = new(2026, 11, 10),
        ["7CNO_4_IMP"] = new(2026, 11, 6), ["7CNO_5_IMP"] = new(2026, 11, 6), ["CNIRC_1_IMP"] = new(2026, 12, 1),
    };

    /// <summary>Les modeles dont presque aucun document d'un poste de greffe n'est encore en GED (7CNO_4_IMP : aucun ; 7CNO_5_IMP et CNIRC_1_IMP : deux) : ceux que RIG v2 a produits pour les
    /// postes de l'equipe se tirent aussi.</summary>
    private static readonly HashSet<string> TousPostes = ["7CNO_4_IMP", "7CNO_5_IMP", "CNIRC_1_IMP"];

    /// <summary>Les modeles sous les 90 % : ce que la V3 tient deja et ne doit pas perdre, et l'ecart qui reste (editions.md les dit « partiel »).</summary>
    private static readonly Dictionary<string, (int Identiques, string Ecart)> Partiels = new()
    {
        ["7CNO_2_IMP"] = (3, "4429900 : le dossier a changé depuis ; 4438940 : RIG v2 a imprimé son certificat sans aucune donnée du dossier"),
        ["7CNO_3_IMP"] = (2, "4426002 : l'annonce au BODACC que RIG v2 n'imprime pas ; 4353628 : celle qu'il imprime hors de sa règle"),
    };

    /// <summary>RIG_DEV editait sous le greffe 3801 (Grenoble) jusqu'a l'ete 2026, sous 9995 (GTC DEV) depuis : son modele, son pied de page et sa ville changent avec lui.</summary>
    private static string GreffeDeLEpoque(DateTime creation) => creation < new DateTime(2026, 9, 1) ? "3801" : "9995";

    /// <summary>Une edition faite sous le modele de Grenoble pendant que RIG_DEV etait, un moment, sous le greffe d'essai sans adresse : 4430230 n'a pas d'adresse en pied de page, 4429980, une
    /// demi-heure plus tot sur le meme poste, l'a.</summary>
    private static readonly HashSet<int> SansAdresseDuGreffe = [4430230];

    private const string ModelesCommuns = @"\\ged2\PartageEdition$\Commun\Maquettes";

    private static async Task RequisitionsAsync(SqlConnection v3, SqlConnection v2, string sortie)
    {
        Console.WriteLine();
        Console.WriteLine("=== Documents de réquisition : éditions tirées au sort, données et document contre RIG v2");
        var demandes = Argument("--requisitions=")?.Split('=', 2)[1].Split(',').Select(x => x.Split(':')).Select(x => (Code: x[0], Nombre: x.Length > 1 ? int.Parse(x[1], CultureInfo.InvariantCulture) : TirageCommande)).ToList()
                       ?? [.. ModelesRequisition.Keys.Select(m => (m, TirageCommande))];
        var tirage = new List<(string Code, int Id)>();
        foreach (var (code, nombre) in demandes) tirage.AddRange((await TirerEditionsAsync(v2, code, nombre, ModelesRequisition.TryGetValue(code, out var avant) ? avant : null, TousPostes.Contains(code))).Select(id => (code, id)));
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

    /// <summary>Les bordereaux de depot d'une societe au siege etranger (4427185 et 4427186, dossier 162772) : RIG v2 y imprime son etablissement en France
    /// (DossierRCS.EtablissementReferent), pas son siege. La copie de dev n'a pas ses etablissements : une base jetable les porte.</summary>
    private static async Task BordereauSiegeEtrangerAsync(SqlConnection v3, SqlConnection v2)
    {
        Console.WriteLine();
        Console.WriteLine($"=== {BordereauNumerisation.Maquette} : le bordereau d'une société au siège étranger");
        await using var jetable = await BaseJetable.CreerAsync("BordereauEtranger");
        await using var cn = new SqlConnection(jetable.Connexion);
        await cn.OpenAsync();
        await RemplirRequisitionsAsync(v3, v2, cn, "4427185, 4427186");
        // La personne vient de l'inscrit (rcs.InscritMoral) ; la fiche d'identite ne sert qu'a dire que ce n'est pas une personne physique.
        await SqlAsync(cn, "CREATE TABLE rcs.Identite (Id int NULL, Patronyme nvarchar(255) NULL, Prenom nvarchar(255) NULL)");
        await SqlAsync(cn, "CREATE TABLE edi.ComptesRecus (Id int NULL, IdDemande int NULL)");
        using var word = new LecteurWord();
        foreach (var (id, type) in new[] { (4427185, "DEPOT-ACTE"), (4427186, "DEPOT-MAND") })
        {
            var demande = (int)(await ScalaireAsync(v2, $"SELECT DMNED_ID_DMND FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMNED = {id}"))!;
            var numero = (string)(await ScalaireAsync(v2, $"SELECT CONVERT(varchar(64), DMNED_NUM_DOCUMENT_EDITION) FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMNED = {id}"))!;
            var texte = string.Join('\n', word.Lire((await DocumentV2Async(v2, numero))!, ".doc") ?? []);
            var champs = (await BordereauNumerisation.BordereauxAsync(cn, demande, type, CancellationToken.None))?[0].Champs;
            static string Net(string? s) => Regex.Replace(s ?? "", @"\s+", " ").Trim();
            foreach (var c in new[] { "Adresse", "DenominationPersonne", "FormeJuridique" })
                Exiger(Net(champs?.GetValueOrDefault(c)) is { Length: > 0 } v && Net(texte).Contains(v, StringComparison.Ordinal), $"{BordereauNumerisation.Maquette} {id} ({type}) : {c} « {Net(champs?.GetValueOrDefault(c))} » est dans le document de RIG v2");
        }
    }

    /// <summary>L'acte numerise d'une commande (ACTE_1_PDF) : TOUTES les editions dont RIG v2 a encore le document (douze). L'empreinte et la taille que RIG v2 a notees de l'acte a son depot
    /// disent que le document edite EST l'acte ; la V3, l'acte range dans sa GED, rend le meme fichier par « Visualiser ». Un acte d'avant ces empreintes ne se compare que par ses pages.</summary>
    private static async Task ActesNumerisesAsync(SqlConnection v2)
    {
        Console.WriteLine();
        Console.WriteLine($"=== {ActeNumerise.Modele} : le document de RIG v2, l'acte déposé et le document de la V3");
        var ct = CancellationToken.None;
        var editions = new List<(int Id, int Acte, string Document)>();
        await using (var cmd = new SqlCommand("""
            SELECT e.DMNED_ID_DMNED, l.LGEDT_TEXTE_PARAMETRE, CONVERT(varchar(64), e.DMNED_NUM_DOCUMENT_EDITION) FROM dbo.DEMANDE_EDITION AS e JOIN dbo.LIGNE_EDITION AS l ON l.LGEDT_ID_LGEDT = e.DMNED_ID_LGEDT
            JOIN dbo.GED_RIG AS g ON g.GDRG_NUM_DOCUMENT = e.DMNED_NUM_DOCUMENT_EDITION
            WHERE e.DMNED_CODE_MAQUETTE = 'ACTE_1_PDF' AND e.DMNED_DATE_CREATION >= '20250101' AND DATALENGTH(g.GDRG_FICHIER) > 0 AND l.LGEDT_TEXTE_PARAMETRE LIKE 'idActeDepose=[0-9]%' ORDER BY e.DMNED_ID_DMNED
            """, v2) { CommandTimeout = 180 })
        await using (var r = await cmd.ExecuteReaderAsync())
            while (await r.ReadAsync()) editions.Add((r.GetInt32(0), int.Parse(r.GetString(1).Split('=', ';')[1], CultureInfo.InvariantCulture), r.GetString(2)));
        await using var jetable = await BaseJetable.CreerAsync("ActesNumerises");
        await using var cn = new SqlConnection(jetable.Connexion);
        await cn.OpenAsync();
        foreach (var schema in new[] { "v2", "rcs" }) await SqlAsync(cn, $"CREATE SCHEMA {schema}");
        var ids = string.Join(", ", editions.Select(e => e.Id));
        await RecopierAsync(v2, $"SELECT * FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMNED IN ({ids})", cn, "edi.Edition");
        await RecopierAsync(v2, $"SELECT * FROM dbo.LIGNE_EDITION WHERE LGEDT_ID_LGEDT IN (SELECT DMNED_ID_LGEDT FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMNED IN ({ids}))", cn, "edi.LigneEdition");
        await RecopierAsync(v2, "SELECT TOP (0) * FROM dbo.GED_RIG", cn, "v2.GED_RIG");
        var carte = ModeleNeuf.Tables.First(t => t.V2 == "ACTE_DEPOSE");
        await RecopierAsync(v2, $"SELECT {string.Join(", ", carte.Colonnes.Select(c => $"{c.V2} AS {c.V3}"))} FROM dbo.ACTE_DEPOSE WHERE ACTDP_ID_ACDPS IN ({string.Join(", ", editions.Select(e => e.Acte))})", cn, "rcs.ActeDepose");
        await SqlAsync(cn, "UPDATE edi.Edition SET NumeroDocument = NULL");
        Exiger((await ActeNumerise.FabricablesAsync(cn, [.. editions.Select(e => e.Id)], ct)).Count == 0, $"{ActeNumerise.Modele} : sans la pièce dans la GED, « Visualiser » ne s'offre pas");
        var (prouves, sansEmpreinte, faux) = (0, 0, 0);
        foreach (var (id, acte, document) in editions)
        {
            var docV2 = (await DocumentV2Async(v2, document))!;
            var empreinte = (await ScalaireAsync(cn, $"SELECT EmpreinteMd5 FROM rcs.ActeDepose WHERE Id = {acte}") as string)?.Trim();
            var pages = Convert.ToInt32(await ScalaireAsync(cn, $"SELECT ISNULL(NombrePages, 0) FROM rcs.ActeDepose WHERE Id = {acte}"), CultureInfo.InvariantCulture);
            var piece = (Guid)(await ScalaireAsync(cn, $"SELECT GuidDocument FROM rcs.ActeDepose WHERE Id = {acte}"))!;
            await using (var cmd = new SqlCommand("INSERT INTO v2.GED_RIG (GDRG_NUM_DOCUMENT, GDRG_GUID_VIDIGED, GDRG_BASE_VIDIGED, GDRG_EXTENSION, GDRG_NOM_FICHIER, GDRG_FICHIER, GDRG_DATE_ARCHIVAGE) VALUES (CONVERT(varchar(36), NEWID()), @g, 'DEPOT', 'pdf', @n, @f, GETDATE())", cn))
            {
                cmd.Parameters.AddWithValue("@g", piece);
                cmd.Parameters.AddWithValue("@n", $"{piece:D}.pdf");
                cmd.Parameters.Add("@f", System.Data.SqlDbType.VarBinary, -1).Value = docV2;
                await cmd.ExecuteNonQueryAsync();
            }
            var offerte = (await ActeNumerise.FabricablesAsync(cn, [id], ct)).Contains(id);
            string ecart;
            try { ecart = (await ActeNumerise.DocumentAsync(cn, id, ct))?.Contenu is not { } docV3 ? "la V3 ne le rend pas" : docV3.AsSpan().SequenceEqual(docV2) ? "" : "octets différents"; }
            catch (InvalidDataException e) { ecart = e.Message; }
            if (!offerte) ecart += " ; non offerte à Visualiser";
            using var pdf = PdfSharp.Pdf.IO.PdfReader.Open(new MemoryStream(docV2), PdfSharp.Pdf.IO.PdfDocumentOpenMode.Import);
            if (ecart.Length > 0) faux++; else if (string.IsNullOrEmpty(empreinte)) sansEmpreinte++; else prouves++;
            Console.WriteLine($"INFO  : {ActeNumerise.Modele} {id} : {(ecart.Length > 0 ? ecart : string.IsNullOrEmpty(empreinte) ? $"rendu ; RIG v2 n'a pas noté l'empreinte de cet acte ({pdf.PageCount} pages, {pages} à l'acte)" : $"identique à l'octet près, empreinte de l'acte déposé vérifiée ({docV2.Length} octets, {pdf.PageCount} pages)")}");
        }
        Exiger(faux == 0 && prouves >= 5, $"{ActeNumerise.Modele} : {prouves}/{editions.Count - sansEmpreinte} éditions égales à l'acte déposé à l'octet près, {sansEmpreinte} acte(s) sans empreinte dans RIG v2");
        // Le jumeau refuse : un autre fichier sous le numero de la piece n'est jamais delivre.
        var (premiere, premierActe, _) = editions.First(e => ScalaireAsync(cn, $"SELECT EmpreinteMd5 FROM rcs.ActeDepose WHERE Id = {e.Acte}").GetAwaiter().GetResult() is string);
        await SqlAsync(cn, $"UPDATE v2.GED_RIG SET GDRG_FICHIER = GDRG_FICHIER + 0x20 WHERE GDRG_GUID_VIDIGED = (SELECT GuidDocument FROM rcs.ActeDepose WHERE Id = {premierActe})");
        var refuse = false;
        try { await ActeNumerise.DocumentAsync(cn, premiere, ct); }
        catch (InvalidDataException) { refuse = true; }
        Exiger(refuse, $"{ActeNumerise.Modele} : un fichier qui n'est pas l'acte (empreinte différente) est refusé");
    }

    /// <summary>La base jetable : les referentiels et les reglages de la base V3, puis ce que RIG_DEV sait des editions tirees.</summary>
    private static async Task RemplirRequisitionsAsync(SqlConnection v3, SqlConnection v2, SqlConnection cn, string editions)
    {
        foreach (var schema in new[] { "v2", "ref", "rcs", "soc", "rec", "edi", "fac" }) await SqlAsync(cn, $"CREATE SCHEMA {schema}");
        foreach (var table in new[] { "ref.Civilite", "ref.TypeVoie", "ref.Pays", "ref.FormeJuridique", "ref.Greffe", "ref.TypeGreffe", "ref.InformationGreffe", "soc.Reglage", "soc.Compte", "rcs.TypeActe",
                                      "rcs.TypeEvenementRegistre", "edi.ElementFusion" })
            await RecopierAsync(v3, $"SELECT * FROM {table}", cn, table);
        await RecopierAsync(v2, ModeleNeuf.DeV2("CATEGORIE")!.SourceV2, cn, "rcs.TypeDemande");
        await RecopierAsync(v3, "SELECT * FROM v2.GED_RIG WHERE GDRG_NUM_DOCUMENT IN (SELECT NumeroDocument FROM edi.ElementFusion)", cn, "v2.GED_RIG");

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
        // Le non-inscrit d'une recherche negative (CNIRC) : le numero d'entreprise que la demande porte.
        var nonInscrits = await Cles($"SELECT n.NINSC_ID_NINSC FROM dbo.DEMANDE AS d JOIN dbo.NON_INSCRIT AS n ON n.NINSC_ID_RPRTR = d.DMND_ID_AUTRE WHERE d.DMND_ID_DMND IN ({demandes})");
        var lignes = await Cles($"SELECT DISTINCT DMNED_ID_LGEDT FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMNED IN ({editions})");
        foreach (var (table, filtre) in new[]
        {
            ("DEMANDE_EDITION", $"DMNED_ID_DMNED IN ({editions})"), ("LIGNE_EDITION", $"LGEDT_ID_DMND IN ({demandes})"),
            ("INFO_DESTINATAIRE", $"INFDS_ID_INFDS IN (SELECT LGEDT_ID_INFDS FROM dbo.LIGNE_EDITION WHERE LGEDT_ID_LGEDT IN ({lignes})) OR INFDS_ID_INFDS IN (SELECT DMNED_ID_INFDS FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMNED IN ({editions}))"),
            ("PSEUDO_VARIABLE", $"PSDVR_ID_DEMANDE IN ({demandes})"),
            ("JOURNAL_ANNONCES", "1 = 1"),
            ("BODACC", $"BDCCR_ID_BDCRC IN (SELECT ACTRC_ID_BDCRC FROM dbo.ACTION_RCS WHERE ACTRC_ID_DSRCS IN ({dossiers}))"),
            ("BODACC_RCS_XML", $"BDCRCX_ID_BDCRC IN (SELECT ACTRC_ID_BDCRC FROM dbo.ACTION_RCS WHERE ACTRC_ID_DSRCS IN ({dossiers}))"),
        })
            await RecopierAsync(v2, $"SELECT * FROM dbo.{table} WHERE {filtre}", cn, table switch { "JOURNAL_ANNONCES" => "edi.JournalAnnonces", "BODACC" => "edi.Annonce", "BODACC_RCS_XML" => "edi.AnnonceContenu", "DEMANDE_EDITION" => "edi.Edition", "LIGNE_EDITION" => "edi.LigneEdition", "INFO_DESTINATAIRE" => "edi.DestinataireEdition", "PSEUDO_VARIABLE" => "edi.VariableEdition", _ => "v2." + table });
        await RecopierAsync(v2, "SELECT FACTU_NUMERO_FACTURE AS NumeroFacture, FACTU_NUM_DEMANDE AS NumeroDemande, FACTU_ID_CLIEN AS IdClient, FACTU_REFERENCES_CLIENT AS ReferenceClient FROM dbo.FACTURE "
                              + $"WHERE FACTU_NUM_DEMANDE IN (SELECT DMND_NUM_DEMANDE FROM dbo.DEMANDE WHERE DMND_ID_DMND IN ({demandes}))", cn, "fac.Facture");
        await RecopierDemandesAsync(v2, cn, $"DMND_ID_DMND IN ({demandes})");
        var depots = $"SELECT ACTRC_ID_DPTRC FROM dbo.ACTION_RCS WHERE ACTRC_ID_DSRCS IN ({dossiers})";
        foreach (var (table, filtre) in new[]
        {
            ("DOSSIER_RCS", $"DSSRC_ID_DSRCS IN ({dossiers})"), ("ETABLISSEMENT", $"ETBLS_ID_DSRCS IN ({dossiers}) OR ETBLS_ID_NINSC IN ({nonInscrits})"), ("INSCRIT_PM", $"INSPM_ID_DSRCS IN ({dossiers})"), ("INSCRIT_PP", $"INSPP_ID_DSRCS IN ({dossiers})"),
            ("NON_INSCRIT", $"NINSC_ID_NINSC IN ({nonInscrits})"),
            ("ACTION_RCS", $"ACTRC_ID_DSRCS IN ({dossiers})"), ("DEPOT_RCS", $"DPTRC_ID_DPTRC IN ({depots})"), ("ACTE_DEPOSE", $"ACTDP_ID_DPTRC IN ({depots})"),
            ("EVENEMENT_RCS", $"EVNRC_ID_ACTRC IN (SELECT ACTRC_ID_ACTRC FROM dbo.ACTION_RCS WHERE ACTRC_ID_DSRCS IN ({dossiers}))"),
            ("EXERCICE", $"EXRCC_ID_EXRCC IN (SELECT DPTRC_ID_EXRCC FROM dbo.DEPOT_RCS WHERE DPTRC_ID_DPTRC IN ({depots}))"),
            ("INSCRIPTION_RCS", $"INSRC_ID_INSRC IN (SELECT ACTRC_ID_INSRC FROM dbo.ACTION_RCS WHERE ACTRC_ID_DSRCS IN ({dossiers}))"),
        })
        {
            var carte = ModeleNeuf.Tables.First(t => t.V2 == table);
            // Le dossier d'un non-inscrit : son numero de RIG v2 en negatif, pour ne jamais se confondre avec celui d'un dossier (l'import lui en donne un neuf).
            var colonnes = string.Join(", ", carte.Colonnes.Select(c => $"{(c.V2 == "ETBLS_ID_DSRCS" ? "ISNULL(ETBLS_ID_DSRCS, -ETBLS_ID_NINSC)" : c.V2)} AS {c.V3}")) + (table == "NON_INSCRIT" ? ", -NINSC_ID_NINSC AS IdDossier" : "");
            await RecopierAsync(v2, $"SELECT {colonnes} FROM dbo.{table} WHERE {filtre}", cn, "rcs." + carte.V3);
        }
        await RecopierAsync(v2, $"SELECT ACTVT_ID_ACTVT AS Id, -ACTVT_ID_NINSC AS IdDossier, N'Inscrit' AS Niveau FROM dbo.ACTIVITE WHERE ACTVT_ID_NINSC IN ({nonInscrits})", cn, "rcs.Activite");
        await RecopierAsync(v2, AdressesV2($"SELECT ETBLS_ID_ADRBS FROM dbo.ETABLISSEMENT WHERE ETBLS_ID_DSRCS IN ({dossiers}) OR ETBLS_ID_NINSC IN ({nonInscrits})"), cn, "rcs.Adresse");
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
        var creation = (DateTime)(await ScalaireAsync(cn, $"SELECT CreeLe FROM edi.Edition WHERE Id = {id}"))!;
        var greffe = GreffeDeLEpoque(creation);
        await SqlAsync(cn, $"UPDATE ref.InformationGreffe SET CodeGreffe = '{(SansAdresseDuGreffe.Contains(id) ? "9995" : greffe)}'");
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
